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
    public sealed class FarScenery : MonoBehaviour
    {
        /// <summary>Canopy cells along one edge of a tile (≈ 80 m).</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const int TileCells = 8;


        /// <summary>Largest far radius (m) worth drawing: past it a tree is a few fogged pixels.</summary>
        /// <remarks>Pre: none. Post: constant &gt; ScatterField.RadiusM. Side effects: none.</remarks>
        public const float MaxRadiusM = 260f;


        /// <summary>Tile meshes built per frame: spreads the first fill over about half a second.</summary>
        /// <remarks>Pre: none. Post: constant ≥ 1. Side effects: none.</remarks>
        public const int TilesPerFrame = 2;


        // Keep the original audit band for comparisons. Its upper edge also starts the haze gradient.
        private const float FadeInEndM = ScatterField.RadiusM + 6f;
        private const float FadeInStartM = ScatterField.RadiusM - 18f;
        private const float FadeOutM = 40f;
        private const float RefreshMoveM = 10f;


        // PA-24: Clash Royale / Supercell stylized atmospheric perspective baked into vertex colours (zero extra shader pass / VRAM).
        // Cool blue-purple distant mountain/canopy silhouettes paired with warm golden sunlit ridge highlights.
        private static readonly Color DistantCoolSilhouette = new Color(0.46f, 0.54f, 0.78f);
        private static readonly Color SunlitRidgeGold = new Color(1.00f, 0.87f, 0.62f);
        private const float AerialBodyBlendBase = 0.18f;
        private const float AerialBodyBlendSpan = 0.10f;
        private const float AerialAccentBlendBase = 0.12f;
        private const float AerialAccentBlendSpan = 0.08f;
        private const float SunlitTopBlendBase = 0.14f;
        private const float SunlitTopBlendSpan = 0.10f;
        private const float VertexCoolBaseMax = 0.24f;
        private const float VertexWarmRidgeMax = 0.26f;
        private const float AltitudeHighlightSpanM = 36f;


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
                if (!tile.Built) continue;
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
                    n += t.Built ? 1 : 0;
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
            // Half a tile's diagonal on the ground: a face spans a quarter great circle over CellsPerFace cells, and
            // the cube-sphere warp stretches a cell by at most ~1.3 near a face centre.
            float cellM = config.Radius * math.PI * 0.5f / _cellsPerFace;
            _tileReachM = TileCells * cellM * 0.7071f * 1.3f;
            // White base and no accent: every colour comes from the baked vertex colours.
            _material = PlanetLook.SceneryMaterial(sceneryShader, Color.white, Color.white, 0f, 0f, 0f, 0f);
            _material.enableInstancing = true;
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


            if (_pending.Count == 0)
            {
                return;
            }


            // Nearest first: the tiles just past the near field are the ones on screen.
            float3 up = _config.ToDirection(focus);
            // Spread small frontier updates across frames while retaining the landing budget.
            int budget = _pending.Count <= TilesPerFrame ? 1 : TilesPerFrame;
            _tileWatch.Restart();
            for (int n = 0; n < budget && _pending.Count > 0; n++)
            {
                int best = 0;
                float bestDot = -2f;
                for (int i = 0; i < _pending.Count; i++)
                {
                    float d = math.dot(TileCentre(_pending[i]), up);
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
                if (n > 0 && _tileWatch.Elapsed.TotalMilliseconds >= 4.0)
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
            int count = 6 * _tilesPerFace * _tilesPerFace;
            _stale.Clear();
            foreach (int id in _tiles.Keys)
            {
                if (math.distance(TileCentre(id), up) > chord)
                {
                    _stale.Add(id);
                }
            }


            foreach (int id in _stale)
            {
                DestroyTile(_tiles[id]);
                _tiles.Remove(id);
                _pending.Remove(id);
            }


            for (int id = 0; id < count; id++)
            {
                if (!_tiles.ContainsKey(id) && math.distance(TileCentre(id), up) <= chord)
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
                        continue;
                    }


                    // Same placement as ScatterField.BuildCell: sunk 0.1 m, local +Y = the planet's up there.
                    float3 world = _config.ToWorld(item.Direction, item.AltitudeM - 0.1f);
                    PlanetFrame frame = PlanetFrame.FromUp(item.Direction);
                    Quaternion rotation = Quaternion.LookRotation((Vector3)frame.North, (Vector3)frame.Up) *
                                          Quaternion.AngleAxis(item.YawDeg, Vector3.up);


                    // PA-24: Deterministic high-low staggered skyline rhythm (uniform scale) + atmospheric depth band.
                    uint h = HashCellKey(key);
                    float rhythmScale = SkylineRhythmScale(h);
                    bool tree = item.Shape == ScatterShape.Tree;
                    float scaledSize = tree ? item.SizeM : item.SizeM * rhythmScale;
                    float width = tree ? item.SizeM * ScatterField.VisualGirth(item) : scaledSize;
                    float depthBand = ((h >> 8) & 0xFFu) * (1f / 255f);
                    float altBand = math.saturate(item.AltitudeM / AltitudeHighlightSpanM);


                    float bodyCool = AerialBodyBlendBase + depthBand * AerialBodyBlendSpan;
                    float accentCool = AerialAccentBlendBase + depthBand * AerialAccentBlendSpan;
                    float topWarm = SunlitTopBlendBase + altBand * SunlitTopBlendSpan;


                    Color farBody = Color.Lerp(body, DistantCoolSilhouette, bodyCool);
                    Color farAccent = Color.Lerp(accent, DistantCoolSilhouette, accentCool);
                    Color farTop = Color.Lerp(top, SunlitRidgeGold, topWarm);


                    int startVert = _vertices.Count;
                    FarSceneryMeshes.Append(shape, _vertices, _normals, _colors, _anchors, _triangles,
                        new Vector3(world.x, world.y, world.z), rotation, new Vector3(width, scaledSize, width), farBody, farAccent, farTop);
                    BakeAtmosphericRidgeGradient(startVert, _vertices.Count, world, frame, scaledSize, altBand);
                    var maskUv = new Vector2((i + 0.5f) / n, (face * n + j + 0.5f) / (6f * n));
                    for (int v = startVert; v < _vertices.Count; v++) _slots.Add(maskUv);
                    if (_field.HasNearModel(key) && _maskPixels[key] == 0)
                    {
                        _maskPixels[key] = 255;
                        _maskDirty = true;
                    }
#if UNITY_EDITOR || UNITY_INCLUDE_TESTS
                    tile.ItemsForTests.Add((key, world, scaledSize, shape));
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


            tile.Go.SetActive(true);
            tile.Mesh.Clear();
            tile.Mesh.SetVertices(_vertices);
            tile.Mesh.SetNormals(_normals);
            tile.Mesh.SetColors(_colors);
            tile.Mesh.SetUVs(1, _slots);
            tile.Mesh.SetUVs(2, _anchors);
            tile.Mesh.SetTriangles(_triangles, 0);
            tile.Mesh.RecalculateBounds();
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


        // PA-24: Bakes a painterly two-tone aerial gradient directly into existing Color32 vertex colours:
        // cool blue-purple mist anchoring the lower silhouette base and warm golden sunlit highlights on upper ridges.
        private void BakeAtmosphericRidgeGradient(int startVert, int endVert, float3 worldRoot, in PlanetFrame frame,
            float scaledSize, float altBand)
        {
            float3 east = math.normalizesafe(math.cross(frame.Up, frame.North), new float3(1f, 0f, 0f));
            float3 sunDir = math.normalize(frame.Up * 0.62f + frame.North * 0.48f + east * 0.62f);
            float invHeight = 1f / math.max(0.25f, scaledSize * 1.15f);
            float warmBoost = 0.85f + altBand * 0.15f;


            for (int v = startVert; v < endVert; v++)
            {
                Vector3 pos = _vertices[v];
                Vector3 nrm = _normals[v];
                float localH = math.dot(new float3(pos.x, pos.y, pos.z) - worldRoot, frame.Up);
                float h01 = math.saturate(localH * invHeight);
                float sunDot = math.saturate(math.dot(new float3(nrm.x, nrm.y, nrm.z), sunDir));


                float baseMask = (1f - h01) * (1f - h01) * (0.55f + 0.45f * (1f - sunDot));
                float ridgeMask = h01 * h01 * (0.35f + 0.65f * sunDot) * warmBoost;


                Color c = _colors[v];
                Color shaded = Color.Lerp(c, DistantCoolSilhouette, baseMask * VertexCoolBaseMax);
                shaded = Color.Lerp(shaded, SunlitRidgeGold, ridgeMask * VertexWarmRidgeMax);
                shaded.a = c.a;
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
            if (_maskPixels != null && key >= 0 && key < _maskPixels.Length && _maskPixels[key] != 0)
            {
                _maskPixels[key] = 0;
                _maskDirty = true;
            }

            int id = TileIndex(key, out _);
            if (_tiles.TryGetValue(id, out Tile tile) && tile.Built)
            {
                tile.Built = false;
                _pending.Add(id);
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
