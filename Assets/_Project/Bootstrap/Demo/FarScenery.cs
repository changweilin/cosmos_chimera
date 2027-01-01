using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Planet;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;


namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// Far scenery layer (P1-15): keeps the silhouettes of trees, large rocks, spires and crystals on screen from the
    /// edge of <see cref="ScatterField"/>'s near field out into the fog.
    /// REQ: vision.md#美術投資 第 5 項 (遠景 LOD／impostor); phase-1.md P1-15 (90 m 外仍看得到樹與建築輪廓 —
    /// buildings are already drawn planet-wide by SettlementView).
    /// </summary>
    /// <remarks>
    /// The canopy grid is cut into tiles of <see cref="TileCells"/>² cells; each tile near enough becomes one merged
    /// mesh of <see cref="FarSceneryMeshes"/> silhouettes with the item colours baked into vertices, so the whole
    /// layer is a few dozen draw calls. Each tile masks the slots occupied by live near models.
    /// It draws exactly the items the rule layer places (same seed → same skyline on every client) but is not itself
    /// part of the reproducibility contract: nothing here blocks, breaks or is hit.
    /// Pre: Configure once, main thread. Post: at most <see cref="TilesPerFrame"/> tile meshes are built per frame.
    /// Side effects: creates/destroys GameObjects under this component; owns its material and meshes; writes the
    /// _CosmiFarFocus shader global (zeroed on destroy).
    /// </remarks>
    [DefaultExecutionOrder(20)] // Upload the near mask after ScatterField has updated.
    public sealed class FarScenery : MonoBehaviour
    {
        /// <summary>Canopy cells along one edge of a tile (≈ 60 m).</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const int TileCells = 6;


        /// <summary>Largest far radius (m) worth drawing: past it a tree is a few fogged pixels.</summary>
        /// <remarks>Pre: none. Post: constant &gt; ScatterField.RadiusM. Side effects: none.</remarks>
        public const float MaxRadiusM = 260f;


        /// <summary>Maximum tile meshes built per frame during the initial fill.</summary>
        /// <remarks>Pre: none. Post: constant ≥ 1. Side effects: none.</remarks>
        public const int TilesPerFrame = 2;


        // Keep the original audit band for comparisons. Its upper edge also starts the haze gradient.
        private const float FadeInEndM = ScatterField.RadiusM + 6f;
        private const float FadeInStartM = ScatterField.RadiusM - 18f;
        private const float FadeOutM = 40f;
        private const float RefreshMoveM = 10f;


        // V20: Neutral value-only shading anchors so far silhouettes inherit live sky/fog from CosmiAtmosphere
        // across day, dusk, night, and every planet palette without hardcoded blue/gold daytime tinting.
        private const float VertexBaseGroundFactor = 0.88f;
        private const float VertexRidgeLiftFactor = 1.06f;


        // PA-24: Uniform 3-tier skyline cadence (Hero Peak / Mid Ridge / Low Companion) preserving flat ratio fidelity.
        private const float SkylineHeroScale = 1.14f;
        private const float SkylineMidScale = 1.00f;
        private const float SkylineLowScale = 0.86f;


        private static readonly int FarFocusId = Shader.PropertyToID("_CosmiFarFocus");
        private static readonly int FarFadeId = Shader.PropertyToID("_FarFade");
        private static readonly int FarMaskId = Shader.PropertyToID("_CosmiFarMask");
        private static readonly ProfilerMarker UpdateMarker = new ProfilerMarker("FarScenery.Update");
        private static readonly ProfilerMarker BuildTileMarker = new ProfilerMarker("FarScenery.BuildTile");
        private static readonly ProfilerMarker LateUpdateMarker = new ProfilerMarker("FarScenery.LateUpdate");


        private sealed class Tile
        {
            public GameObject Go;
            public MeshFilter Filter;
            public Mesh Mesh;
            public MeshRenderer Renderer;
            public bool Built;
            public bool Parked;
            // Each 6x6 tile has one bit per cell. Parked tiles still receive near-model changes.
            public ulong Occupied;
            public ulong Masked;
#if UNITY_EDITOR || UNITY_INCLUDE_TESTS
            public readonly List<(long key, float3 world, float scaledSize, FarShape shape)> ItemsForTests = new();
#endif
        }


        private PlanetConfig _config;
        private ScatterField _field;
        private Func<float3> _focus;
        private Material _material;
        private float _radiusM;
        private int _cellsPerFace;
        private int _tilesPerFace;
        private float3[] _tileCentres;
        private float _tileReachM;
        private readonly Dictionary<int, Tile> _tiles = new Dictionary<int, Tile>();
        private readonly List<int> _pending = new List<int>();
        private readonly List<int> _stale = new List<int>();
        private readonly List<Vector3> _vertices = new List<Vector3>();
        private readonly List<Vector3> _normals = new List<Vector3>();
        private readonly List<Color32> _colors = new List<Color32>();
        private readonly List<Vector3> _anchors = new List<Vector3>();
        private readonly List<Vector2> _slots = new();
        private readonly List<int> _triangles = new List<int>();
        private readonly System.Diagnostics.Stopwatch _tileWatch = new System.Diagnostics.Stopwatch();
        private byte[] _maskPixels;
        private Texture2D _maskTex;
        private bool _maskDirty;
        private float3 _lastFocus = new float3(float.NaN);
        private bool _configured;

#if UNITY_EDITOR || UNITY_INCLUDE_TESTS
        internal bool KeepMeshReadableForTests { get; set; }
        internal float RadiusMForTests => _radiusM;
        internal float3 LastFocusForTests => _lastFocus;
        internal Vector4 FarFadeForTests => _material != null ? _material.GetVector(FarFadeId) : Vector4.zero;

        internal void CopyBuiltTileItemsForTests(List<(long key, float3 world, float scaledSize, FarShape shape)> dst)
        {
            dst.Clear();
            foreach (Tile tile in _tiles.Values)
            {
                if (!tile.Built || tile.Parked) continue;
                for (int i = 0; i < tile.ItemsForTests.Count; i++) dst.Add(tile.ItemsForTests[i]);
            }
        }
#endif


        /// <summary>Number of tiles whose mesh is built, for tests and diagnostics.</summary>
        /// <remarks>Pre: none. Post: ≥ 0. Side effects: none.</remarks>
        public int BuiltTileCount
        {
            get
            {
                int n = 0;
                foreach (Tile t in _tiles.Values)
                {
                    n += t.Built && !t.Parked ? 1 : 0;
                }


                return n;
            }
        }


        /// <summary>Number of tiles waiting for their mesh.</summary>
        /// <remarks>Pre: none. Post: ≥ 0; 0 once the layer has caught up with the focus. Side effects: none.</remarks>
        public int PendingTileCount => _pending.Count;


        /// <summary>Starts drawing the far silhouettes of <paramref name="field"/>'s items around <paramref name="focus"/>.</summary>
        /// <remarks>
        /// Pre: config is the planner's planet; field is configured with planner and outlives this component;
        ///      focus non-null; sceneryShader is Cosmimera/ToonScenery; radiusM finite and &gt; ScatterField.RadiusM + 46
        ///      (room for both fades).
        /// Post: Update streams tiles whose ground lies within radiusM of the focus. Side effects: allocates a Material;
        ///       subscribes to field.ItemGone and field.NearVisibilityChanged.
        /// </remarks>
        public void Configure(in PlanetConfig config, ScatterField field, ScatterPlanner planner, Func<float3> focus,
            Shader sceneryShader, float radiusM)
        {
            Contract.Requires(field != null && planner != null && focus != null && sceneryShader != null,
                "field, planner, focus and shader are required");
            Contract.Requires(math.isfinite(radiusM) && radiusM > FadeInEndM + FadeOutM, "radiusM must leave room for both fades");
            _config = config;
            _field = field;
            _focus = focus;
            _radiusM = radiusM;
            _cellsPerFace = planner.CellsPerFace;
            _tilesPerFace = (_cellsPerFace + TileCells - 1) / TileCells;
            _tileCentres = new float3[6 * _tilesPerFace * _tilesPerFace];
            for (int id = 0; id < _tileCentres.Length; id++) _tileCentres[id] = TileCentre(id);
            // Half a tile's diagonal on the ground: a face spans a quarter great circle over CellsPerFace cells, and
            // the cube-sphere warp stretches a cell by at most ~1.3 near a face centre.
            float cellM = config.Radius * math.PI * 0.5f / _cellsPerFace;
            _tileReachM = TileCells * cellM * 0.7071f * 1.3f;
            // White base and no accent: every colour comes from the baked vertex colours.
            _material = PlanetLook.SceneryMaterial(sceneryShader, Color.white, Color.white, 0f, 0f, 0f, 0f);
            _material.enableInstancing = true;
            _material.SetFloat("_AlphaToMask", 1f);
            _material.SetVector(FarFadeId, new Vector4(FadeInStartM, FadeInEndM, radiusM - FadeOutM, radiusM));
            _maskPixels = new byte[6 * _cellsPerFace * _cellsPerFace];
            _maskTex = new Texture2D(_cellsPerFace, 6 * _cellsPerFace, TextureFormat.R8, false, true)
                { name = "FarSceneryMask", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point };
            _maskTex.SetPixelData(_maskPixels, 0);
            _maskTex.Apply(false, false);
            Shader.SetGlobalTexture(FarMaskId, _maskTex);
            _maskDirty = false;
            _field.ItemGone += OnItemGone;
            _field.NearVisibilityChanged += SetNear;
            _configured = true;
        }


        private void Update()
        {
            using var _ = UpdateMarker.Auto();
            if (!_configured)
            {
                return;
            }


            float3 focus = _focus();
            Shader.SetGlobalVector(FarFocusId, new Vector4(focus.x, focus.y, focus.z, 1f));
            if (!math.all(math.isfinite(_lastFocus)) || math.distance(focus, _lastFocus) > RefreshMoveM)
            {
                _lastFocus = focus;
                Refresh(_config.ToDirection(focus));
            }


            // Keep the landing queue draining even when near meshes are still cold.
            if (_pending.Count == 0 || (_pending.Count <= TilesPerFrame &&
                (_field.MeshBuildFrame == Time.frameCount || _field.DeferBuildFrame == Time.frameCount)))
            {
                return;
            }


            // Nearest first: the tiles just past the near field are the ones on screen.
            float3 up = _config.ToDirection(focus);
            // Spread small frontier updates across frames while retaining the landing budget.
            int budget = _pending.Count <= 16 ? 1 : TilesPerFrame;
            _tileWatch.Restart();
            for (int n = 0; n < budget && _pending.Count > 0; n++)
            {
                int best = 0;
                float bestDot = -2f;
                for (int i = 0; i < _pending.Count; i++)
                {
                    float d = math.dot(_tileCentres[_pending[i]], up);
                    if (d > bestDot)
                    {
                        bestDot = d;
                        best = i;
                    }
                }


                int id = _pending[best];
                _pending[best] = _pending[_pending.Count - 1];
                _pending.RemoveAt(_pending.Count - 1);
                BuildTile(id);
                if (_tileWatch.Elapsed.TotalMilliseconds >= 4.0)
                {
                    break;
                }
            }
        }


        private float3 TileCentre(int id)
        {
            int face = id / (_tilesPerFace * _tilesPerFace);
            int rem = id % (_tilesPerFace * _tilesPerFace);
            float u = math.min(1f, -1f + 2f * ((rem % _tilesPerFace) * TileCells + TileCells * 0.5f) / _cellsPerFace);
            float v = math.min(1f, -1f + 2f * ((rem / _tilesPerFace) * TileCells + TileCells * 0.5f) / _cellsPerFace);
            return CubeSphere.FaceToDirection((CubeFace)face, u, v);
        }


        private void Refresh(float3 up)
        {
            float reach = (_radiusM + _tileReachM) / _config.Radius;
            // Chord length on the unit sphere for that arc; the whole planet once the arc passes the antipode.
            float chord = reach >= math.PI ? 2.1f : 2f * math.sin(reach * 0.5f);
            // Hold two refresh steps of completed meshes for reversals without extending draw distance.
            float retain = chord + 2f * RefreshMoveM / _config.Radius;
            int count = 6 * _tilesPerFace * _tilesPerFace;
            _stale.Clear();
            foreach (var pair in _tiles)
            {
                float distance = math.distance(_tileCentres[pair.Key], up);
                Tile tile = pair.Value;
                bool outside = distance > chord;
                if (outside && (!tile.Built || distance > retain))
                {
                    _stale.Add(pair.Key);
                    continue;
                }
                if (tile.Parked == outside) continue;
                tile.Parked = outside;
                if (tile.Renderer != null) tile.Renderer.enabled = !outside;
            }


            foreach (int id in _stale)
            {
                DestroyTile(_tiles[id]);
                _tiles.Remove(id);
                _pending.Remove(id);
            }


            for (int id = 0; id < count; id++)
            {
                if (!_tiles.ContainsKey(id) && math.distance(_tileCentres[id], up) <= chord)
                {
                    _tiles.Add(id, new Tile());
                    _pending.Add(id);
                }
            }
        }


        private void BuildTile(int id)
        {
            using var _ = BuildTileMarker.Auto();
            Tile tile = _tiles[id];
            tile.Built = true;
            tile.Occupied = tile.Masked = 0;
#if UNITY_EDITOR || UNITY_INCLUDE_TESTS
            tile.ItemsForTests.Clear();
#endif
            _vertices.Clear();
            _normals.Clear();
            _colors.Clear();
            _anchors.Clear();
            _slots.Clear();
            _triangles.Clear();
            int n = _cellsPerFace;
            int face = id / (_tilesPerFace * _tilesPerFace);
            int rem = id % (_tilesPerFace * _tilesPerFace);
            int i0 = (rem % _tilesPerFace) * TileCells;
            int j0 = (rem / _tilesPerFace) * TileCells;
            for (int j = j0; j < math.min(n, j0 + TileCells); j++)
            {
                for (int i = i0; i < math.min(n, i0 + TileCells); i++)
                {
                    long key = ((long)face * n + j) * n + i;
                    if (!_field.TryGetFarItem(key, out ScatterItem item, out FarShape shape, out Color body, out Color accent,
                            out Color top))
                    {
                        // V26: Clear the mask slot only after rebuilding the tile without the destroyed item (zero ghost flash).
                        if (_maskPixels[key] != 0)
                        {
                            _maskPixels[key] = 0;
                            _maskDirty = true;
                        }
                        continue;
                    }


                    // Same placement as ScatterField.BuildCell: sunk 0.1 m, local +Y = the planet's up there.
                    float3 world = _config.ToWorld(item.Direction, item.AltitudeM - 0.1f);
                    PlanetFrame frame = PlanetFrame.FromUp(item.Direction);
                    Quaternion rotation = Quaternion.LookRotation((Vector3)frame.North, (Vector3)frame.Up) *
                                          Quaternion.AngleAxis(item.YawDeg, Vector3.up);


                    // PA-24: Deterministic high-low staggered skyline rhythm (uniform scale).
                    uint h = HashCellKey(key);
                    Vector3 scale = item.Shape == ScatterShape.Tree
                        ? ScatterField.VisualTreeScale(item)
                        : Vector3.one * (item.SizeM * SkylineRhythmScale(h));

                    // V20: Keep authored planet palette colours intact so CosmiAtmosphere applies unified live sky fog.
                    int startVert = _vertices.Count;
                    FarSceneryMeshes.Append(shape, _vertices, _normals, _colors, _anchors, _triangles,
                        new Vector3(world.x, world.y, world.z), rotation, scale, body, accent, top, h);
                    BakeNeutralRidgeValue(startVert, _vertices.Count, world, frame, scale.y, FarSceneryMeshes.CrownPaint(shape));
                    ulong bit = 1UL << ((j - j0) * TileCells + i - i0);
                    tile.Occupied |= bit;
                    var maskUv = new Vector2((i + 0.5f) / n, (face * n + j + 0.5f) / (6f * n));
                    for (int v = startVert; v < _vertices.Count; v++) _slots.Add(maskUv);
                    if (_field.HasNearModel(key) && _maskPixels[key] == 0)
                    {
                        _maskPixels[key] = 255;
                        _maskDirty = true;
                    }
                    if (_maskPixels[key] != 0) tile.Masked |= bit;
#if UNITY_EDITOR || UNITY_INCLUDE_TESTS
                    tile.ItemsForTests.Add((key, world, scale.y, shape));
#endif
                }
            }


            if (_vertices.Count == 0)
            {
                if (tile.Go != null)
                {
                    tile.Go.SetActive(false);
                }


                return;
            }


            if (tile.Go == null)
            {
                tile.Go = new GameObject("FarTile_" + id);
                tile.Go.transform.SetParent(transform, false);
                // Vertices are in world space: the tile must not inherit a transform.
                tile.Go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                tile.Mesh = new Mesh { name = "FarTile_" + id, indexFormat = IndexFormat.UInt32 };
                tile.Filter = tile.Go.AddComponent<MeshFilter>();
                tile.Filter.sharedMesh = tile.Mesh;
                MeshRenderer renderer = tile.Go.AddComponent<MeshRenderer>();
                tile.Renderer = renderer;
                renderer.sharedMaterial = _material;
                // Past the shadow distance anyway; casting, receiving or probe sampling would waste GPU passes per tile.
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.lightProbeUsage = LightProbeUsage.Off;
                renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            }
            else if (tile.Mesh == null || !tile.Mesh.isReadable)
            {
                // PA-24: Safely recreate mesh on rare OnItemGone rebuild after runtime UploadMeshData(true).
                if (tile.Mesh != null)
                {
                    Destroy(tile.Mesh);
                }


                tile.Mesh = new Mesh { name = "FarTile_" + id, indexFormat = IndexFormat.UInt32 };
                tile.Filter.sharedMesh = tile.Mesh;
            }


            tile.Renderer.forceRenderingOff = (tile.Occupied & ~tile.Masked) == 0;
            tile.Go.SetActive(true);
            tile.Mesh.Clear();
            tile.Mesh.SetVertices(_vertices);
            tile.Mesh.SetNormals(_normals);
            tile.Mesh.SetColors(_colors);
            tile.Mesh.SetUVs(1, _slots);
            tile.Mesh.SetUVs(2, _anchors);
            tile.Mesh.SetTriangles(_triangles, 0);
            // PA-24: Drop CPU-side tile mesh buffers at runtime while preserving EditMode test readability.
            if (Application.isPlaying && tile.Mesh.isReadable
#if UNITY_EDITOR || UNITY_INCLUDE_TESTS
                && !KeepMeshReadableForTests
#endif
               )
            {
                tile.Mesh.UploadMeshData(true);
            }
        }


        // PA-24: Deterministic integer mix for zero-allocation skyline cadence and atmospheric depth layering.
        private static uint HashCellKey(long key)
        {
            ulong z = (ulong)key + 0x9E3779B97F4A7C15UL;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return (uint)(z ^ (z >> 31));
        }


        // PA-24: 3-tier skyline rhythm (22% Hero Peak / 50% Mid Ridge / 28% Low Companion) for clear silhouette step-downs.
        private static float SkylineRhythmScale(uint hash)
        {
            uint bucket = hash % 100u;
            if (bucket < 22u)
            {
                return SkylineHeroScale;
            }


            if (bucket < 72u)
            {
                return SkylineMidScale;
            }


            return SkylineLowScale;
        }


        // V20: Neutral vertical value grounding (no hardcoded daytime blue/gold bake) so night and alien skies stay true.
        private void BakeNeutralRidgeValue(int startVert, int endVert, float3 worldRoot, in PlanetFrame frame, float scaledSize,
            IReadOnlyList<byte> crownPaint)
        {
            float invHeight = 1f / math.max(0.25f, scaledSize * 1.15f);
            for (int v = startVert; v < endVert; v++)
            {
                Vector3 pos = _vertices[v];
                float localH = math.dot(new float3(pos.x, pos.y, pos.z) - worldRoot, frame.Up);
                float h01 = math.saturate(localH * invHeight);
                float val = math.lerp(VertexBaseGroundFactor, VertexRidgeLiftFactor, h01);
                Color c = _colors[v];
                // Far tiles have baked colours. Reuse their unused accent channel for the canopy mask.
                if (crownPaint != null && crownPaint[v - startVert] != 0) c.a = 0f;
                Color shaded = new Color(Mathf.Clamp01(c.r * val), Mathf.Clamp01(c.g * val), Mathf.Clamp01(c.b * val), c.a);
                _colors[v] = (Color32)shaded;
            }
        }


        private void LateUpdate()
        {
            using var _ = LateUpdateMarker.Auto();
            if (!_maskDirty || _maskTex == null)
            {
                return;
            }

            _maskDirty = false;
            _maskTex.SetPixelData(_maskPixels, 0);
            _maskTex.Apply(false, false);
            Shader.SetGlobalTexture(FarMaskId, _maskTex);
        }

        private void SetNear(long key, bool visible)
        {
            if (_maskPixels == null || key < 0 || key >= _maskPixels.Length)
            {
                return;
            }

            byte val = visible ? (byte)255 : (byte)0;
            if (_maskPixels[key] != val)
            {
                _maskPixels[key] = val;
                _maskDirty = true;
                int id = TileIndex(key, out int slot);
                if (_tiles.TryGetValue(id, out Tile tile) && tile.Renderer != null)
                {
                    ulong bit = 1UL << slot;
                    if (visible) tile.Masked |= bit;
                    else tile.Masked &= ~bit;
                    // The shader would collapse every triangle to its anchor. Avoid submitting it.
                    tile.Renderer.forceRenderingOff = (tile.Occupied & ~tile.Masked) == 0;
                }
            }
        }

        private int TileIndex(long key, out int slot)
        {
            int n = _cellsPerFace;
            slot = 0;
            if (key < 0 || key >= 6L * n * n)
            {
                return -1; // understory cells have no silhouettes
            }


            int face = (int)(key / ((long)n * n));
            int rem = (int)(key % ((long)n * n));
            slot = rem / n % TileCells * TileCells + rem % n % TileCells;
            return (face * _tilesPerFace + rem / n / TileCells) * _tilesPerFace + rem % n / TileCells;
        }

        private void OnItemGone(long key)
        {
            // V26: Keep the slot masked while its tile rebuilds so destroyed trees never flash back for a frame.
            SetNear(key, true);

            int id = TileIndex(key, out _);
            if (_tiles.TryGetValue(id, out Tile tile) && tile.Built)
            {
                if (tile.Parked)
                {
                    DestroyTile(tile);
                    _tiles.Remove(id);
                    return;
                }
                tile.Built = false;
                if (!_pending.Contains(id)) _pending.Add(id);
            }
        }


        private static void DestroyTile(Tile tile)
        {
            if (tile.Mesh != null)
            {
                Destroy(tile.Mesh);
            }


            if (tile.Go != null)
            {
                Destroy(tile.Go);
            }
        }


        private void OnDestroy()
        {
            if (_field != null)
            {
                _field.ItemGone -= OnItemGone;
                _field.NearVisibilityChanged -= SetNear;
            }


            foreach (Tile tile in _tiles.Values)
            {
                DestroyTile(tile);
            }


            _tiles.Clear();
            if (_material != null)
            {
                Destroy(_material);
            }


            if (_maskTex != null)
            {
                if (Shader.GetGlobalTexture(FarMaskId) == _maskTex)
                {
                    Shader.SetGlobalTexture(FarMaskId, null);
                }

                Destroy(_maskTex);
                _maskTex = null;
            }


            Shader.SetGlobalVector(FarFocusId, Vector4.zero);
        }
    }
}
