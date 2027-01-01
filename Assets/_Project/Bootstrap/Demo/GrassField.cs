using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Cosmimera.Lobby;
using Cosmimera.Planet;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using Unity.Profiling;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// P1-09 (D0) / P1-12: GPU-instanced grass and flower meadows streamed around the player and bent by the wind field
    /// (Cosmimera/ToonGrass).
    /// REQ: vision.md (風場驅動草、GPU instancing 大量草叢; 美術投資 第 1 項 草海密度 ×10、花海); planet-tech.md (everything is
    /// laid out on the cube-sphere).
    /// </summary>
    /// <remarks>
    /// Pre: Configure once. Post: which clumps exist depends only on (seed, cell), never on the path walked: cells are
    /// fixed squares of the cube-sphere grid, so grass does not swim or reshuffle as it streams. Clumps stand on the
    /// same ground function the terrain mesh uses and never in the sea, on sand, cliffs, snow, roads or buildings.
    /// Presentation only: grass has no collider and no rule-layer meaning.
    /// Two rings: every cell within <see cref="RadiusM"/> grows its base clumps (some swapped for flower clumps inside
    /// a meadow); cells within <see cref="NearM"/> also grow a dense near layer, which is where the ×10 blade density
    /// is spent, because only there can the eye tell blades apart. The near layer of a cell is generated once from its
    /// own stream, so it too is identical whenever the cell comes back into reach.
    /// Why cells + batches instead of one compute buffer: the instance set changes only when a cell streams or the
    /// near ring moves (every <c>RefreshMoveM</c>), so the per-frame cost is the draw calls alone.
    /// Side effects: draws with Graphics.RenderMeshInstanced every frame; owns its meshes and materials; writes the
    /// _CosmiPlayer, _CosmiMeadow and _CosmiBloom globals.
    /// </remarks>
    [DefaultExecutionOrder(10)] // RunSession marks simulation frames before streaming.
    public sealed class GrassField : MonoBehaviour
    {
        /// <summary>Distance (m) from the focus within which grass is streamed in.</summary>
        /// <remarks>Pre: none. Post: constant; just inside the R=320 eye-height horizon (33 m). Side effects: none.</remarks>
        public const float RadiusM = 30f;

        /// <summary>Distance (m) from the focus within which the dense near layer grows.</summary>
        /// <remarks>Pre: none. Post: constant, &lt; RadiusM. Side effects: none.</remarks>
        public const float NearM = 14f;

        private const float CellM = 4f;
        private const int ClumpsPerSide = 5;
        private const int ClumpsPerCell = ClumpsPerSide * ClumpsPerSide;
        private const int BladesPerClump = 12;
        // Near layer: 12² clumps of 14 blades per 4 m cell on top of the base 5² × 12; wider blades preserve coverage.
        private const int NearPerSide = 12;
        private const int NearPerCell = NearPerSide * NearPerSide;
        private const int NearBlades = 14;
        private const int NearGrid = 5; // ground samples per cell side for the near layer (1 m, the finest terrain spacing)
        private const int NearCellsPerFrame = 4;
        private const int BatchSize = 1023; // Graphics.RenderMeshInstanced's per-call limit
        private const int CellsPerFrame = 10;
        private const float RefreshMoveM = 2f;
        // Sand reaches ~1.5 m (CosmiBiome.hlsl); starting just inside it gives a ragged beach-grass edge.
        private const float MinAltitudeM = 1.1f;
        private const float MaxSlopeRise = 0.3f; // rise/run across a cell: steeper ground is drawn as rock
        // Inside a full-strength meadow this share of base clumps grows as flowers.
        private const float FlowerShare = 0.65f;
        private const ulong Stream = 0x62A55ul;
        private const ulong NearStream = 0x6E4Aul;
        private static readonly int PlayerId = Shader.PropertyToID("_CosmiPlayer");
        private static readonly int BendersId = Shader.PropertyToID("_CosmiBenders");
        private static readonly int BenderVelId = Shader.PropertyToID("_CosmiBenderVel");
        private static readonly int BenderCountId = Shader.PropertyToID("_CosmiBenderCount");
        private const int MaxBenders = 8;
        private static readonly int MeadowId = Shader.PropertyToID("_CosmiMeadow");
        private static readonly int BloomId = Shader.PropertyToID("_CosmiBloom");
        private static readonly int FadeId = Shader.PropertyToID("_GrassFade");
        private static readonly ProfilerMarker BuildPendingMarker = new ProfilerMarker("GrassField.BuildPending");
        private static readonly ProfilerMarker BuildCellMarker = new ProfilerMarker("GrassField.BuildCell");
        private static readonly ProfilerMarker BuildNearMarker = new ProfilerMarker("GrassField.BuildNear");
        private static readonly ProfilerMarker RebatchMarker = new ProfilerMarker("GrassField.Rebatch");

        /// <summary>One moving actor that parts nearby grass and understory (V23).</summary>
        internal struct GrassBender
        {
            public float3 Position;
            public float RadiusM;
        }

        private struct BenderState
        {
            public float3 WakePos;
            public float3 PrevPos;
            public float3 SmoothVel;
            public float RadiusM;
            public float BendStrength;
            public bool Active;
        }

        // UV2.x -7 and -8 belong to rigid litter. Keep those slots free.
        internal enum Cover : byte { Clover, Fern, Rush, Rosette, Fescue, ShadeBush, Thorn, Shard }

        internal static Cover CoverFor(string terrain) => terrain switch
        {
            "forest" or "karst" or "cavern_outer" or "eternal_night" => Cover.Fern,
            "river_valley" or "swamp" or "archipelago" or "fjord" => Cover.Rush,
            "mountain" or "tundra" or "moraine" or "granite_domes" or "slate_cliffs" => Cover.Rosette,
            "plateau" or "canyon" or "rift_valley" or "volcano" or "volcano_foothills" or "basalt_terrace" or "eternal_day" => Cover.Fescue,
            _ => Cover.Clover,
        };

        private sealed class Cell
        {
            public readonly Matrix4x4[] Grass = new Matrix4x4[ClumpsPerCell];
            public readonly Matrix4x4[] Flowers = new Matrix4x4[ClumpsPerCell];
            public readonly Matrix4x4[] Near = new Matrix4x4[NearPerCell];
            public readonly Cover[] Species = new Cover[NearPerCell];
            public readonly Matrix4x4[] Twigs = new Matrix4x4[4];
            public readonly Matrix4x4[] Moss = new Matrix4x4[4];
            public int GrassCount;
            public int FlowerCount;
            public int NearCount;
            public int CoverCount;
            public int TwigCount;
            public int DebrisMask;
            public int MossCount;
            public readonly float[] Heights = new float[NearGrid * NearGrid];
            public float3 GradientU, GradientV;
            public bool NearBuilt;
            public float3 Centre;
            public float HighestRootM;
        }

        // Instance matrices split into RenderMeshInstanced-sized arrays; arrays are kept and reused across rebuilds.
        private sealed class Batches
        {
            private readonly List<Matrix4x4[]> _arrays = new List<Matrix4x4[]>();
            public int Total;

            public void Clear() => Total = 0;

            public void Add(in Matrix4x4 m)
            {
                int b = Total / BatchSize;
                if (b == _arrays.Count) _arrays.Add(new Matrix4x4[BatchSize]);
                _arrays[b][Total % BatchSize] = m;
                Total++;
            }

            internal void AddRange(Matrix4x4[] source, int count)
            {
                int start = 0;
                while (start < count)
                {
                    int batch = Total / BatchSize;
                    int offset = Total % BatchSize;
                    int length = math.min(count - start, BatchSize - offset);
                    if (batch == _arrays.Count) _arrays.Add(new Matrix4x4[BatchSize]);
                    System.Array.Copy(source, start, _arrays[batch], offset, length);
                    start += length;
                    Total += length;
                }
            }

            internal void AddInRange(Matrix4x4[] source, int count, float3 focus, float reachSq, int stride = 1)
            {
                for (int i = 0; i < count; i += stride)
                    if (InRange(source[i], focus, reachSq)) Add(source[i]);
            }

            public void Draw(in RenderParams renderParams, Mesh mesh)
            {
                for (int b = 0; b * BatchSize < Total; b++)
                {
                    Graphics.RenderMeshInstanced(renderParams, mesh, 0, _arrays[b], math.min(BatchSize, Total - b * BatchSize));
                }
            }
        }

        private PlanetConfig _config;
        private ulong _seed;
        private Func<float3, float> _groundAltitude;
        private Func<float3, bool> _isClear;
        private Func<float3, string> _terrainId;
        internal bool ExcludeBarrenTemplates { get; set; }
        private Func<float3> _focus;
        internal Camera ViewCamera { private get; set; }
        private float _viewAltitude = float.MinValue;
        private Material _material;
        private bool _usesGrassRange;
        private Material _nearMaterial;
        private float _density;
        private float _maxAltitudeM;
        private float _maxLat;
        private float _meadow;
        private int _cellsPerFace;
        private Mesh _mesh;
        private Mesh _nearMesh;
        private Mesh _flowerMesh;
        private RenderParams _renderParams;
        private RenderParams _nearParams;
        private readonly Dictionary<long, Cell> _cells = new Dictionary<long, Cell>();
        private readonly HashSet<long> _wanted = new HashSet<long>();
        private readonly List<long> _pendingBase = new List<long>();
        private readonly List<long> _pendingNear = new List<long>();
        private readonly List<long> _scratch = new List<long>();
        private readonly Stack<Cell> _pool = new Stack<Cell>();
        // Generated turf is fixed for the lifetime of this field. Retain a bounded trail
        // for reversals without including off-screen cells in the draw batches.
        private const int TrailCapacity = 256;
        private readonly Queue<(long key, Cell cell)> _trail = new Queue<(long, Cell)>(TrailCapacity);
        internal ScatterField Scatter { get; set; }
        internal int DeferBuildFrame { get; set; } = -1;
        private readonly System.Diagnostics.Stopwatch _buildWatch = new System.Diagnostics.Stopwatch();
        private readonly Batches _grassBatches = new Batches();
        private readonly Batches _flowerBatches = new Batches();
        private readonly Batches _nearBatches = new Batches();
        private readonly Mesh[] _coverMeshes = new Mesh[(int)Cover.Shard + 1];
        private readonly Batches[] _coverBatches = new Batches[(int)Cover.Shard + 1];
        private bool _mineralFlora;
        private Mesh _litterTwigMesh;
        private Mesh _debrisMesh;
        private readonly Batches _debrisBatches = new Batches();
        private Mesh _rockMossMesh;
        private readonly Batches _litterTwigBatches = new Batches();
        private readonly Batches _rockMossBatches = new Batches();
        private readonly List<(Cover species, Matrix4x4 root)> _shelfPlants = new();
        private readonly List<(bool moss, Matrix4x4 root)> _shelfLitter = new();
        private readonly List<Material> _plantedShelves = new();
        private readonly BenderState[] _benderStates = new BenderState[MaxBenders];
        private readonly Vector4[] _benderPosBuf = new Vector4[MaxBenders];
        private readonly Vector4[] _benderVelBuf = new Vector4[MaxBenders];
        private int _benderCount;
        private float _nearFadeM = NearM;
        private int _nearBladeStride = 1;
        private bool _drawMicroLitter = true;
        private PerformancePreset _preset = PerformancePreset.Desktop60;
        internal int CoverCount { get; private set; }
        internal int LitterCount { get; private set; }

        /// <summary>Currently active presentation-only performance preset (V34).</summary>
        /// <remarks>Pre: none. Post: matches last ApplyPerformancePreset call (default Desktop60). Side effects: none.</remarks>
        public PerformancePreset ActivePreset => _preset;

        /// <summary>Adjusts presentation-only near fade, blade stride, and micro-litter without altering cell/rule distribution (V34).</summary>
        /// <remarks>
        /// Pre: preset defined.
        /// Post: updates near ring fade, stride and micro-litter toggle; _cells, cell keys, MeadowAt and _isClear untouched.
        /// Side effects: updates _nearMaterial _GrassFade when configured and marks batches dirty.
        /// </remarks>
        public void ApplyPerformancePreset(PerformancePreset preset)
        {
            _preset = preset;
            switch (preset)
            {
                case PerformancePreset.SteamDeck800p:
                    _nearFadeM = 11.5f;
                    _nearBladeStride = 1;
                    _drawMicroLitter = false;
                    break;
                case PerformancePreset.LowSpec:
                    _nearFadeM = 9f;
                    _nearBladeStride = 2;
                    _drawMicroLitter = false;
                    break;
                default:
                    _nearFadeM = NearM;
                    _nearBladeStride = 1;
                    _drawMicroLitter = true;
                    break;
            }

            if (_nearMaterial != null)
            {
                _nearMaterial.SetFloat(FadeId, _nearFadeM);
                foreach (Material shelf in _plantedShelves) shelf.SetFloat(FadeId, _nearFadeM);
                _lastFocus = new float3(float.NaN);
            }

            _dirty = true;
        }

        /// <summary>Updates the bounded list of actors (player, follower, creatures) that part grass with damped rebound (V23).</summary>
        internal void SetBenders(IReadOnlyList<GrassBender> actors)
        {
            float dt = math.clamp(Time.deltaTime, 0.001f, 0.1f);
            int inCount = actors != null ? math.min(actors.Count, MaxBenders) : 0;
            for (int i = 0; i < inCount; i++)
            {
                GrassBender a = actors[i];
                ref BenderState s = ref _benderStates[i];
                // A reused slot or teleport must not sweep a wake across unrelated vegetation.
                if (!s.Active || math.distancesq(s.PrevPos, a.Position) > 25f)
                {
                    s.WakePos = a.Position;
                    s.PrevPos = a.Position;
                    s.SmoothVel = float3.zero;
                    s.BendStrength = 1f;
                    s.Active = true;
                }
                else
                {
                    float3 rawVel = (a.Position - s.PrevPos) / dt;
                    float3 up = _config.ToDirection(a.Position);
                    rawVel -= up * math.dot(rawVel, up);
                    float speed = math.length(rawVel);
                    float3 horizDir = speed > 0.05f ? rawVel / speed : float3.zero;
                    s.SmoothVel = math.lerp(s.SmoothVel, horizDir * math.min(speed * 0.25f, 1.5f), math.saturate(dt * 8f));
                    s.WakePos = math.lerp(s.WakePos, a.Position, math.saturate(dt * 10f));
                    s.PrevPos = a.Position;
                    s.BendStrength = math.lerp(s.BendStrength, math.clamp(0.75f + speed * 0.12f, 0.75f, 1.5f), math.saturate(dt * 6f));
                }

                s.RadiusM = math.max(0.25f, a.RadiusM);
            }

            // Rebound trailing inactive benders smoothly to zero strength before dropping them.
            int activeOut = 0;
            for (int i = 0; i < MaxBenders; i++)
            {
                if (i >= inCount && _benderStates[i].Active)
                {
                    _benderStates[i].BendStrength *= math.exp(-dt * 4.5f);
                    _benderStates[i].SmoothVel *= math.exp(-dt * 6f);
                    if (_benderStates[i].BendStrength < 0.03f)
                    {
                        _benderStates[i].Active = false;
                        _benderStates[i].BendStrength = 0f;
                    }
                }

                if (!_benderStates[i].Active) continue;
                _benderPosBuf[activeOut] = new Vector4(_benderStates[i].WakePos.x, _benderStates[i].WakePos.y,
                    _benderStates[i].WakePos.z, _benderStates[i].RadiusM);
                _benderVelBuf[activeOut] = new Vector4(_benderStates[i].SmoothVel.x, _benderStates[i].SmoothVel.y,
                    _benderStates[i].SmoothVel.z, _benderStates[i].BendStrength);
                activeOut++;
            }

            _benderCount = activeOut;
        }
#if UNITY_EDITOR
        internal Cover? IsolatedCoverForTests { get; set; }
#endif
#if UNITY_EDITOR || UNITY_INCLUDE_TESTS
        internal int BuiltCellCountForTests => _cells.Count;
        internal double BuildMsForTests { get; private set; }
        internal int NearQueueForTests => _pendingNear.Count;
        internal int WantedCellCountForTests => _wanted.Count;
        internal float3 LastFocusForTests => _lastFocus;

        internal int PendingBaseCellCountForTests
        {
            get
            {
                int n = 0;
                foreach (long key in _wanted)
                    if (!_cells.ContainsKey(key)) n++;
                return n;
            }
        }

        internal int PendingNearCellCountForTests
        {
            get
            {
                int n = 0;
                foreach (Cell cell in _cells.Values)
                    if (!cell.NearBuilt && InNearRing(cell)) n++;
                return n;
            }
        }

        internal void CopyCellCentresForTests(List<(float3 centre, bool nearBuilt, int grassCount, int nearCount)> dst)
        {
            dst.Clear();
            foreach (Cell cell in _cells.Values)
                dst.Add((cell.Centre, cell.NearBuilt, cell.GrassCount, cell.NearCount));
        }

        internal IEnumerable<Matrix4x4> TwigsForTests()
        {
            if (!_drawMicroLitter) yield break;
            foreach (Cell cell in _cells.Values)
            {
                if (!cell.NearBuilt || !InNearRing(cell)) continue;
                for (int i = 0; i < cell.TwigCount; i++) yield return cell.Twigs[i];
            }
        }

        internal IEnumerable<Matrix4x4> RootsForTests()
        {
            foreach (var plant in _shelfPlants)
                if (ShelfInRange(plant.root)) yield return plant.root;
            foreach (Cell cell in _cells.Values)
            {
                for (int i = 0; i < cell.GrassCount; i++) yield return cell.Grass[i];
                for (int i = 0; i < cell.FlowerCount; i++) yield return cell.Flowers[i];
                if (!cell.NearBuilt || !InNearRing(cell)) continue;
                for (int i = 0; i < cell.NearCount; i++) yield return cell.Near[i];
                for (int i = 0; i < cell.CoverCount; i++) yield return cell.Near[NearPerCell - 1 - i];
            }
        }
#endif
        private float3 _lastFocus = new float3(float.NaN);
        private bool _dirty;
        private bool _pendingBuild;
#if COSMI_PERF
        internal double BuildTotalMs { get; private set; }
        internal double BuildPeakMs { get; private set; }
        internal int BuildFrames { get; private set; }
#endif
        private bool _configured;

        /// <summary>Number of grass and flower clumps currently drawn (both rings). For tests and diagnostics.</summary>
        /// <remarks>Pre: none. Post: ≥ 0. Side effects: none.</remarks>
        public int InstanceCount { get; private set; }

        /// <summary>Number of flower clumps currently drawn. For tests and diagnostics.</summary>
        /// <remarks>Pre: none. Post: 0 ≤ FlowerCount ≤ InstanceCount; 0 when the meadow strength is 0. Side effects: none.</remarks>
        public int FlowerCount { get; private set; }

        /// <summary>Number of near-layer clumps currently drawn. For tests and diagnostics.</summary>
        /// <remarks>Pre: none. Post: 0 ≤ NearCount ≤ InstanceCount. Side effects: none.</remarks>
        public int NearCount { get; private set; }

        /// <summary>Starts growing grass (and meadows, when <paramref name="meadow"/> &gt; 0) around <paramref name="focus"/>.</summary>
        /// <remarks>
        /// Pre: groundAltitude, focus, material non-null; material uses an instancing shader with enableInstancing;
        ///      isClear may be null (nothing to avoid) and must be deterministic; density in [0, 1];
        ///      maxAltitudeM > 0 (grass stops below it: the snow line); maxLat in (0, 1] (|sin latitude| of the polar cap);
        ///      meadow in [0, 1]; blooms has exactly 4 colours when meadow > 0 (ignored otherwise).
        ///      Optional terrainId samples four corners per near cell and checks each potential flower clump.
        /// Post: Update streams cells in and out and draws them; nothing grows when density == 0; no flowers when
        ///       meadow == 0; this component owns material and destroys it with itself.
        /// Side effects: allocates the clump meshes and a copy of material for the near layer; sets the meadow globals.
        /// </remarks>
        public void Configure(in PlanetConfig config, ulong seed, Func<float3, float> groundAltitude, Func<float3, bool> isClear,
            Func<float3> focus, Material material, float density, float maxAltitudeM, float maxLat, float meadow = 0f,
            Color[] blooms = null, Func<float3, string> terrainId = null)
        {
            Contract.Requires(groundAltitude != null && focus != null && material != null,
                "groundAltitude, focus and material are required");
            Contract.Requires(density >= 0f && density <= 1f && maxAltitudeM > 0f && maxLat > 0f && maxLat <= 1f,
                "density in [0,1]; maxAltitudeM > 0; maxLat in (0,1]");
            Contract.Requires(meadow >= 0f && meadow <= 1f && (meadow == 0f || (blooms != null && blooms.Length == 4)),
                "meadow in [0,1]; four bloom colours when meadow > 0");
            Contract.Requires(!_configured, "GrassField.Configure called twice");
            _config = config;
            _seed = seed;
            _groundAltitude = groundAltitude;
            _isClear = isClear;
            _terrainId = terrainId;
            _focus = focus;
            _material = material;
            _usesGrassRange = material.shader.name == "Cosmimera/ToonGrass";
            _mineralFlora = material.HasProperty("_HabitatLight") && material.GetColor("_HabitatLight").a > 0f;
            _density = density;
            _maxAltitudeM = maxAltitudeM;
            _maxLat = maxLat;
            _meadow = meadow;
            _cellsPerFace = math.max(1, (int)math.round(config.Radius * math.PI * 0.5f / CellM));
            // Reserve the trail at load time so the first sprint doesn't allocate a
            // matrix buffer per departing cell. Cube-sphere keys are non-negative.
            if (density > 0f)
                for (int i = 0; i < TrailCapacity; i++) _trail.Enqueue((-1, new Cell()));
            _mesh = BuildClumpMesh(BladesPerClump, 0, 0.42f, 0xC1A5Ful, "GrassClump", simpleBlades: true, widthScale: 1.25f);
            _nearMesh = BuildClumpMesh(NearBlades, 0, 0.3f, 0xC1A5Eul, "GrassClumpNear", simpleBlades: false, widthScale: 1.25f);
            _flowerMesh = BuildClumpMesh(10, 7, 0.4f, 0xF10Eul, "FlowerClump");
            for (int i = 0; i < _coverMeshes.Length; i++)
            {
                _coverMeshes[i] = BuildCoverMesh((Cover)i);
                _coverBatches[i] = new Batches();
            }
            _litterTwigMesh = BuildLitterTwigMesh();
            _debrisMesh = BuildLitterTwigMesh(true);
            _rockMossMesh = BuildRockMossMesh();
            // The near layer shrinks to nothing at its own edge, so the ring boundary never shows as a line.
            _nearMaterial = new Material(material);
            _nearMaterial.SetFloat(FadeId, _nearFadeM);
            _renderParams = new RenderParams(material)
            {
                shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off,
                receiveShadows = true,
            };
            _nearParams = new RenderParams(_nearMaterial)
            {
                shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off,
                receiveShadows = true,
            };
            Shader.SetGlobalVector(MeadowId, new Vector4(meadow, 0f, 0f, 0f));
            if (meadow > 0f)
            {
                var colours = new Vector4[4];
                for (int k = 0; k < 4; k++) colours[k] = blooms[k];
                Shader.SetGlobalVectorArray(BloomId, colours);
            }

            _configured = true;
        }

        private void Update()
        {
#if UNITY_EDITOR || UNITY_INCLUDE_TESTS
            BuildMsForTests = 0;
#endif
            if (!_configured || _density <= 0f)
            {
                return;
            }

            float3 focus = _focus();
            Shader.SetGlobalVector(PlayerId, new Vector4(focus.x, focus.y, focus.z, 0.9f));
            Shader.SetGlobalFloat(BenderCountId, _benderCount);
            if (_benderCount > 0)
            {
                Shader.SetGlobalVectorArray(BendersId, _benderPosBuf);
                Shader.SetGlobalVectorArray(BenderVelId, _benderVelBuf);
            }
            float altitude = ViewCamera != null ? _config.Altitude(ViewCamera.transform.position) : float.MinValue;
            bool moved = !math.all(math.isfinite(_lastFocus)) || math.distance(focus, _lastFocus) > RefreshMoveM;
            if (moved || math.abs(altitude - _viewAltitude) > RefreshMoveM)
            {
                _viewAltitude = altitude;
                if (moved)
                {
                    _lastFocus = focus;
                    CollectWanted(_config.ToDirection(focus));
                    RestoreTrail();
                    DropStale();
                }
                QueuePending();
                _pendingBuild = _pendingBase.Count > 0 || _pendingNear.Count > 0;
                _dirty = true; // the near ring moved with the focus
            }

            if (_pendingBuild)
            {
                // A sprint can queue more than twenty cells without being a cold landing.
                bool filling = _pendingBase.Count > _cells.Count;
                // Scatter runs first. Keep a cold mesh upload off the grass synthesis frame.
                bool coldMesh = Scatter != null && Scatter.MeshBuildFrame == Time.frameCount;
                if (filling || (DeferBuildFrame != Time.frameCount && (!coldMesh || _pendingBase.Count > CellsPerFrame)))
                    BuildPending(filling);
            }
            if (_dirty)
            {
                Rebatch();
            }

            var bounds = new Bounds((Vector3)focus, Vector3.one * (2f * (RadiusM + CellM * 2f)));
            _renderParams.worldBounds = bounds;
            _nearParams.worldBounds = bounds;
#if UNITY_EDITOR
            if (IsolatedCoverForTests.HasValue)
            {
                foreach (Batches batch in _coverBatches)
                    batch.Draw(_nearParams, _coverMeshes[(int)IsolatedCoverForTests.Value]);
                return;
            }
#endif
            _grassBatches.Draw(_renderParams, _mesh);
            _flowerBatches.Draw(_renderParams, _flowerMesh);
            _nearBatches.Draw(_nearParams, _nearMesh);
            for (int i = 0; i < _coverMeshes.Length; i++)
                _coverBatches[i].Draw(_nearParams, _coverMeshes[i]);
            if (_drawMicroLitter)
            {
                _litterTwigBatches.Draw(_nearParams, _litterTwigMesh);
                _debrisBatches.Draw(_nearParams, _debrisMesh);
                _rockMossBatches.Draw(_nearParams, _rockMossMesh);
            }
        }

        // Samples the tangent plane at half-cell spacing and keeps the grid cell under each sample: every cell that
        // touches the disc is hit at least once, with no cube-face edge cases to enumerate.
        private void CollectWanted(float3 up)
        {
            _wanted.Clear();
            PlanetFrame frame = PlanetFrame.FromUp(up);
            float reach = RadiusM + CellM;
            float step = CellM * 0.5f;
            int n = (int)math.ceil(reach / step);
            for (int y = -n; y <= n; y++)
            {
                for (int x = -n; x <= n; x++)
                {
                    float px = x * step;
                    float py = y * step;
                    if (px * px + py * py > reach * reach)
                    {
                        continue;
                    }

                    float3 dir = up + (frame.East * px + frame.North * py) / _config.Radius;
                    CubeFace face = CubeSphere.DirectionToFace(dir, out float u, out float v);
                    int i = math.clamp((int)((u + 1f) * 0.5f * _cellsPerFace), 0, _cellsPerFace - 1);
                    int j = math.clamp((int)((v + 1f) * 0.5f * _cellsPerFace), 0, _cellsPerFace - 1);
                    _wanted.Add(((long)face * _cellsPerFace + j) * _cellsPerFace + i);
                }
            }
        }

        private void DropStale()
        {
            _scratch.Clear();
            foreach (long key in _cells.Keys)
            {
                if (!_wanted.Contains(key))
                {
                    _scratch.Add(key);
                }
            }

            foreach (long key in _scratch)
            {
                if (_trail.Count == TrailCapacity) _pool.Push(_trail.Dequeue().cell);
                _trail.Enqueue((key, _cells[key]));
                _cells.Remove(key);
                _dirty = true;
            }
        }

        // Restore hits before evicting anything. Requeue misses in age order so holes
        // from an earlier reversal never consume capacity or evict a wanted cell.
        private void RestoreTrail()
        {
            for (int remaining = _trail.Count; remaining > 0; remaining--)
            {
                var slot = _trail.Dequeue();
                if (slot.key >= 0 && _wanted.Contains(slot.key)) _cells.Add(slot.key, slot.cell);
                else _trail.Enqueue(slot);
            }
        }

        private void QueuePending()
        {
            _pendingBase.Clear();
            foreach (long key in _wanted)
            {
                if (!_cells.ContainsKey(key)) _pendingBase.Add(key);
            }

            // On landing the hash set spans the whole disc. Pop the inner cells first,
            // using chord distance so a cube-face seam cannot split the near ring.
            if (_pendingBase.Count > _cells.Count)
            {
                float3 focus = _config.ToDirection(_lastFocus);
                float reach = (_nearFadeM + CellM) / _config.Radius;
                int outer = 0;
                for (int i = 0; i < _pendingBase.Count; i++)
                {
                    long key = _pendingBase[i];
                    Corner(key, out CubeFace face, out float u, out float v, out float span);
                    float3 centre = CubeSphere.FaceToDirection(face, u + span * 0.5f, v + span * 0.5f);
                    if (math.distancesq(focus, centre) <= reach * reach) continue;
                    _pendingBase[i] = _pendingBase[outer];
                    _pendingBase[outer++] = key;
                }
            }

            _pendingNear.Clear();
            foreach (KeyValuePair<long, Cell> pair in _cells)
            {
                if (!pair.Value.NearBuilt && InNearRing(pair.Value)) _pendingNear.Add(pair.Key);
            }
        }

        // A few cells per frame: the base and near layers share 25 ground samples plus boundary checks;
        // building the whole disc at once (~250 cells) would hitch on landing.
        private void BuildPending(bool filling)
        {
            using var _ = BuildPendingMarker.Auto();
            // Share the frame with scatter and terrain at a moving frontier, retain fast initial fill.
            bool frontier = _pendingBase.Count <= CellsPerFrame;
            // Reserve time for visible roots before spending the whole slice on the outer disc.
            double baseMs = filling ? 3.8 : _pendingNear.Count > 0 ? 1.15 : frontier ? 1.65 : 2.6;
            double totalMs = filling ? 5.0 : frontier ? 1.85 : 2.65;
            int budget = filling ? CellsPerFrame : math.clamp((_pendingBase.Count + 1) / 2, 3, 7);
            int built = 0;
            _buildWatch.Restart();
            while (built < budget && _pendingBase.Count > 0 && (!filling || _pendingNear.Count < NearCellsPerFrame))
            {
                int lastIdx = _pendingBase.Count - 1;
                long key = _pendingBase[lastIdx];
                _pendingBase.RemoveAt(lastIdx);
                if (_cells.ContainsKey(key) || !_wanted.Contains(key)) continue;

                Cell cell = _pool.Count > 0 ? _pool.Pop() : new Cell();
                BuildCell(key, cell);
                _cells[key] = cell;
                if (!cell.NearBuilt && InNearRing(cell)) _pendingNear.Add(key);
                _dirty = true;
                built++;
                if (_buildWatch.Elapsed.TotalMilliseconds >= baseMs) break;
            }

            int near = 0;
            while (near < NearCellsPerFrame && _pendingNear.Count > 0 && _buildWatch.Elapsed.TotalMilliseconds < totalMs)
            {
                int lastIdx = _pendingNear.Count - 1;
                // QueuePending refreshes every two metres. At speed, hash order can repeatedly
                // leave the same foreground cell behind newer cells on the fade boundary.
                if (!filling && lastIdx >= NearCellsPerFrame)
                {
                    int closest = lastIdx;
                    float best = math.distancesq(_cells[_pendingNear[closest]].Centre, _lastFocus);
                    for (int i = 0; i < lastIdx; i++)
                    {
                        float d = math.distancesq(_cells[_pendingNear[i]].Centre, _lastFocus);
                        if (d >= best) continue;
                        closest = i;
                        best = d;
                    }
                    (_pendingNear[closest], _pendingNear[lastIdx]) = (_pendingNear[lastIdx], _pendingNear[closest]);
                }
                long key = _pendingNear[lastIdx];
                _pendingNear.RemoveAt(lastIdx);
                if (!_cells.TryGetValue(key, out Cell cell) || cell.NearBuilt || !InNearRing(cell)) continue;

                BuildNear(key, cell);
                _dirty = true;
                near++;
            }

#if UNITY_EDITOR || UNITY_INCLUDE_TESTS
            BuildMsForTests = _buildWatch.Elapsed.TotalMilliseconds;
#endif
#if COSMI_PERF
            double elapsed = _buildWatch.Elapsed.TotalMilliseconds;
            BuildTotalMs += elapsed;
            BuildPeakMs = math.max(BuildPeakMs, elapsed);
            BuildFrames++;
#endif
            _pendingBuild = _pendingBase.Count > 0 || _pendingNear.Count > 0;
        }

        // ToonGrass fades by camera distance. Radial separation bounds that distance from below,
        // even across cube faces. Keep one cell of headroom for descent and refresh latency.
        private bool InNearRing(Cell cell) =>
            _viewAltitude - cell.HighestRootM <= _nearFadeM + CellM &&
            math.distance(cell.Centre, _lastFocus) <= _nearFadeM + CellM;

        private void Corner(long key, out CubeFace face, out float u0, out float v0, out float span)
        {
            int n = _cellsPerFace;
            face = (CubeFace)(int)(key / ((long)n * n));
            int rem = (int)(key % ((long)n * n));
            int j = rem / n;
            int i = rem % n;
            u0 = -1f + 2f * i / n;
            v0 = -1f + 2f * j / n;
            span = 2f / n;
        }

        private void BuildCell(long key, Cell cell)
        {
            using var _ = BuildCellMarker.Auto();
            cell.GrassCount = 0;
            cell.FlowerCount = 0;
            cell.NearCount = 0;
            cell.CoverCount = 0;
            cell.TwigCount = 0;
            cell.MossCount = 0;
            cell.NearBuilt = false;
            Corner(key, out CubeFace face, out float u0, out float v0, out float span);

            // Both rings share one metre-scale height grid. Cube-face axes need not be orthogonal
            // or four metres long, especially near an edge. Use their dual basis for rise per metre.
            const int last = NearGrid - 1;
            float3 up = CubeSphere.FaceToDirection(face, u0 + span * 0.5f, v0 + span * 0.5f);
            float minAlt = float.MaxValue;
            float maxAlt = float.MinValue;
            bool allFinite = true;
            for (int gy = 0; gy <= last; gy++)
                for (int gx = 0; gx <= last; gx++)
                {
                    float h = _groundAltitude(CubeSphere.FaceToDirection(face, u0 + span * gx / last, v0 + span * gy / last));
                    cell.Heights[gy * NearGrid + gx] = h;
                    if (!math.isfinite(h)) allFinite = false;
                    if (h < minAlt) minAlt = h;
                    if (h > maxAlt) maxAlt = h;
                }
            float height = cell.Heights[cell.Heights.Length / 2];
            if (!allFinite || height <= -_config.Radius || height > PlanetConfig.MaxSupportedRadius ||
                maxAlt < MinAltitudeM - 0.3f || minAlt > _maxAltitudeM + 0.3f)
            {
                // Bilinear interpolation stays within [minAlt, maxAlt], so no base or near clump can pass the altitude gate.
                cell.Centre = _config.ToWorld(up, 0f);
                cell.HighestRootM = float.NegativeInfinity;
                cell.NearBuilt = true;
                return;
            }
            cell.Centre = _config.ToWorld(up, height);
            // Shore/snow boundary samples can be re-evaluated outside the interpolated range.
            cell.HighestRootM = minAlt < MinAltitudeM + 0.3f || maxAlt > _maxAltitudeM - 0.3f ? _maxAltitudeM : maxAlt;
            float uc = u0 + span * 0.5f;
            float vc = v0 + span * 0.5f;
            float3 u = CubeSphere.FaceToDirection(face, u0 + span, vc) - CubeSphere.FaceToDirection(face, u0, vc);
            float3 v = CubeSphere.FaceToDirection(face, uc, v0 + span) - CubeSphere.FaceToDirection(face, uc, v0);
            float denom = (_config.Radius + height) * math.dot(u, math.cross(v, up));
            if (!math.isfinite(denom) || math.abs(denom) <= 1e-6f)
            {
                cell.NearBuilt = true;
                return;
            }

            float factor = last / denom;
            cell.GradientU = math.cross(v, up) * factor;
            cell.GradientV = math.cross(up, u) * factor;

            // A per-cell stream: the same cell regrows identically after streaming out and back in.
            var rng = new Pcg32(_seed ^ Stream, (ulong)key);
            for (int cy = 0; cy < ClumpsPerSide; cy++)
            {
                for (int cx = 0; cx < ClumpsPerSide; cx++)
                {
                    float jx = rng.NextFloat();
                    float jy = rng.NextFloat();
                    float keep = rng.NextFloat();
                    float yaw = rng.NextFloat() * 360f;
                    float scale = 0.75f + rng.NextFloat() * 0.6f;
                    float floral = rng.NextFloat();
                    if (keep > _density)
                    {
                        continue;
                    }

                    float fx = (cx + jx) / ClumpsPerSide, fy = (cy + jy) / ClumpsPerSide;
                    float3 dir = CubeSphere.FaceToDirection(face, u0 + span * fx, v0 + span * fy);
                    if (!Ground(cell, dir, fx, fy, out float altitude, out float3 slope, out string terrain)) continue;

                    // PA-01 v2 (P2): Symmetric 3D spherical meadow wave (pole-safe) modulates clump height organically (+0% instances).
                    float waveA = math.sin(dir.x * 135f + math.cos(dir.z * 135f + dir.y * 95f) * 2.1f);
                    float waveB = math.cos(dir.y * 120f - dir.x * 80f + dir.z * 65f);
                    float wave = 0.86f + 0.28f * (0.5f + 0.35f * waveA + 0.15f * waveB);
                    Matrix4x4 m = Place(dir, altitude, yaw, scale * wave * SlopeCoverScale(dir * _config.Radius, slope), slope);
                    float flowers = _meadow > 0f ? MeadowAt(_config, dir, _meadow) * FlowerShare : 0f;
                    if (floral < flowers && floral < flowers * FlowerExposure(terrain, dir * _config.Radius))
                    {
                        cell.Flowers[cell.FlowerCount++] = m;
                    }
                    else
                    {
                        cell.Grass[cell.GrassCount++] = m;
                    }
                }
            }
        }

        private bool Ground(Cell cell, float3 dir, float fx, float fy, out float altitude, out float3 slope, out string terrain)
        {
            terrain = null;
            const int last = NearGrid - 1;
            float x = fx * last, y = fy * last;
            int ix = math.min((int)x, last - 1), iy = math.min((int)y, last - 1);
            int p = iy * NearGrid + ix;
            float a = cell.Heights[p], b = cell.Heights[p + 1];
            float c = cell.Heights[p + NearGrid], d = cell.Heights[p + NearGrid + 1];
            float tx = x - ix, ty = y - iy;
            altitude = math.lerp(math.lerp(a, b, tx), math.lerp(c, d, tx), ty);
            slope = cell.GradientU * math.lerp(b - a, d - c, ty) + cell.GradientV * math.lerp(c - a, d - b, tx);
            if (!math.isfinite(altitude) || !math.all(math.isfinite(slope)) || math.lengthsq(slope) > MaxSlopeRise * MaxSlopeRise) return false;
            if (math.abs(dir.y) > _maxLat) return false;
            // P3-44: Glacier and ice_field surfaces stay strictly vegetation-free on every planet.
            if (_terrainId != null)
            {
                terrain = _terrainId(dir);
                if (terrain is "ice_field" or "glacier") return false;
                if (ExcludeBarrenTemplates && terrain is ("cirque" or "desert")) return false;
            }
            if (altitude < MinAltitudeM + 0.3f || altitude > _maxAltitudeM - 0.3f)
                altitude = _groundAltitude(dir);
            if (!math.isfinite(altitude) || altitude < MinAltitudeM || altitude > _maxAltitudeM) return false;
            return _isClear == null || _isClear(dir);
        }

        private static float Glade(float3 p) => math.smoothstep(0.60f, 0.82f, Noise(p * 0.062f + 41f));

        internal static float FlowerExposure(string terrain, float3 p) =>
            FlowerExposure(terrain, terrain is "forest" or "karst" ? Glade(p) : 0f);

        private static float FlowerExposure(string terrain, float glade) => terrain switch
        {
            "desert" or "ice_field" or "cirque" or "glacier" => 0f,
            "cavern_outer" or "cave" or "volcano" or "volcano_foothills" or "basalt_terrace" => 0f,
            "eternal_night" => 0.18f,
            "forest" or "karst" => 0.08f + 0.92f * glade,
            _ => 1f,
        };

        internal static Cover Accent(Cover habitat, bool mineral, float colony, float floral)
        {
            if (mineral && colony > 0.36f && floral < 0.16f) return Cover.Shard;
            if (habitat == Cover.Fescue && colony > 0.48f && floral < 0.10f) return Cover.Thorn;
            return habitat;
        }

        internal static float Colony(string terrain, float altitude, float lee, float patch) => terrain switch
        {
            "swamp" or "archipelago" or "fjord" => patch * (1f - math.smoothstep(1.6f, 5.5f, altitude)),
            "river_valley" => patch,
            "mountain" or "moraine" or "tundra" => patch * (0.42f + 0.58f * lee),
            "canyon" or "plateau" or "rift_valley" or "eternal_day" => patch * (0.28f + 0.72f * lee),
            "granite_domes" or "slate_cliffs" or "volcano" or "volcano_foothills" or "basalt_terrace"
                => math.smoothstep(0.52f, 0.86f, patch) * (0.35f + 0.65f * lee),
            _ => 0f,
        };

        private void BuildNear(long key, Cell cell)
        {
            using var scope = BuildNearMarker.Auto();
            cell.NearBuilt = true;
            cell.DebrisMask = 0;
            cell.NearCount = 0;
            cell.CoverCount = 0;
            cell.TwigCount = 0;
            cell.MossCount = 0;
            // V13: Sample terrain only at the 4 cell corners (4 queries/cell) to feather biome/forest edges seamlessly.
            Corner(key, out CubeFace face, out float u0, out float v0, out float span);
            string c00 = _terrainId?.Invoke(CubeSphere.FaceToDirection(face, u0, v0));
            string c10 = _terrainId?.Invoke(CubeSphere.FaceToDirection(face, u0 + span, v0));
            string c01 = _terrainId?.Invoke(CubeSphere.FaceToDirection(face, u0, v0 + span));
            string c11 = _terrainId?.Invoke(CubeSphere.FaceToDirection(face, u0 + span, v0 + span));
            bool mixedCorners = c00 != c10 || c00 != c01 || c00 != c11;
            // Permanent growth and fallen wood follow the seed's prevailing wind, independent of stream-in time.
            float3 centre = _config.ToDirection(cell.Centre);
            int heading = WindField.PrevailingHeadingTenths(_seed, _config.Radius, centre, 0);
            float3 wind = WindField.Tangent(centre, heading);
            var rng = new Pcg32(_seed ^ NearStream, (ulong)key);
            for (int cy = 0; cy < NearPerSide; cy++)
            {
                for (int cx = 0; cx < NearPerSide; cx++)
                {
                    float fx = (cx + rng.NextFloat()) / NearPerSide;
                    float fy = (cy + rng.NextFloat()) / NearPerSide;
                    float keep = rng.NextFloat();
                    float yaw = rng.NextFloat() * 360f;
                    float scale = 0.7f + rng.NextFloat() * 0.5f;
                    float floral = rng.NextFloat();
                    if (keep > _density)
                    {
                        continue;
                    }

                    float3 dir = CubeSphere.FaceToDirection(face, u0 + span * fx, v0 + span * fy);
                    if (!Ground(cell, dir, fx, fy, out float altitude, out float3 slope, out _)) continue;

                    string terrain = c00;
                    if (mixedCorners)
                    {
                        // Smooth planet-anchored edge feathering eliminates square 4 m grid seams.
                        float edgeNoise = (Noise(dir * (_config.Radius * 0.25f) + 9.3f) - 0.5f) * 0.65f;
                        // Pin weights at shared edges. Reuse independent uniform samples without advancing the stream.
                        float bx = fx + edgeNoise * fx * (1f - fx);
                        float by = fy - edgeNoise * fy * (1f - fy);
                        bool east = yaw / 360f < bx;
                        bool north = keep < by * _density;
                        terrain = north ? (east ? c11 : c01) : (east ? c10 : c00);
                    }
                    scale *= SlopeCoverScale(dir * _config.Radius, slope);
                    Cover habitat = CoverFor(terrain);

                    // Replace some tall blades and fill part of the open meadow with short plants.
                    // Pack from opposite ends: at most one plant per sample, no second matrix array.
                    float3 p = dir * _config.Radius;
                    float glade = habitat == Cover.Fern ? Glade(p) : 0f;
                    float meadow = _meadow > 0f ? MeadowAt(_config, dir, _meadow) * FlowerExposure(terrain, glade) : 0f;
                    if (floral < 0.21f * meadow) continue;
                    // V13: Continuous glade (~16 m) & colony (~6 m) noise fields mix Fern, ShadeBush, Clover & sunlit openings.
                    float colony = 0f;
                    if (habitat == Cover.Fern)
                    {
                        colony = math.smoothstep(0.30f, 0.66f, Noise(dir * (_config.Radius * 0.17f) + 17f)) * (1f - glade);
                    }
                    else if (habitat != Cover.Clover || _mineralFlora)
                    {
                        float patch = math.smoothstep(0.34f, 0.68f, Noise(p * 0.28f + 73f));
                        float lee = math.smoothstep(-0.18f, 0.18f, -math.dot(wind, slope));
                        colony = _mineralFlora && habitat == Cover.Clover ? patch : Colony(terrain, altitude, lee, patch);
                        if (habitat == Cover.Rush)
                        {
                            if (terrain == "fjord" && altitude > 3f + patch) habitat = Cover.Rosette;
                            else if (colony < 0.18f) habitat = Cover.Clover;
                        }
                        if (habitat == Cover.Rosette) scale *= 0.64f + 0.39f * lee;
                        if (habitat == Cover.Fescue && keep > _density * (0.42f + colony * 0.58f)) continue;
                    }
                    // Exchange tall grass for denser fern colonies without filling sunlit glades.
                    float understory = terrain is "forest" or "karst" ? 0.19f * colony : 0f;
                    if (floral < 0.19f + 0.41f * meadow + 0.27f * colony + understory)
                    {
                        Cover species = Accent(habitat, _mineralFlora || terrain == "eternal_night", colony, floral);
                        if (species == Cover.Fern)
                        {
                            if (glade > 0.35f || floral < 0.21f * meadow + 0.13f * (1f - colony))
                                species = Cover.Clover;
                            else if (colony > 0.68f && floral > 0.30f + understory * 0.6f)
                                species = Cover.ShadeBush;
                        }
                        cell.Species[cell.CoverCount] = species;
                        cell.Near[NearPerCell - 1 - cell.CoverCount++] = Place(dir, altitude, yaw, scale * (1f + 0.18f * colony), slope);
                    }
                    else
                        cell.Near[cell.NearCount++] = Place(dir, altitude, yaw, scale, slope);
                }
            }

            // V14: Sparse 3D micro-litter (twigs/curled leaves & root/rock moss tufts) lifted slightly above painted litter.
            var litterRng = new Pcg32(_seed ^ 0x1177E2ul, (ulong)key);
            int litterCount = 2 + (int)litterRng.NextUInt(3);
            for (int l = 0; l < litterCount; l++)
            {
                float fx = litterRng.NextFloat();
                float fy = litterRng.NextFloat();
                float yaw = litterRng.NextFloat() * 360f;
                float scale = 0.78f + litterRng.NextFloat() * 0.48f;
                bool moss = (l & 1) == 1;
                float3 dir = CubeSphere.FaceToDirection(face, u0 + span * fx, v0 + span * fy);
                if (!Ground(cell, dir, fx, fy, out float altitude, out float3 slope, out _)) continue;
                string terrain = fy < 0.5f ? (fx < 0.5f ? c00 : c10) : (fx < 0.5f ? c01 : c11);
                bool bank = terrain is "swamp" or "archipelago" or "river_valley";
                bool dry = CoverFor(terrain) == Cover.Fescue;
                if (!moss && (bank || dry))
                {
                    if (bank && altitude > 3.8f && terrain != "river_valley") continue;
                    if (dry && math.dot(wind, slope) > 0.04f) continue;
                    yaw = -heading * 0.1f + (yaw - 180f) * 0.17f;
                    scale *= bank ? 1.65f : 1.16f;
                }
                bool isDebris = !moss && (bank || dry || terrain is "moraine" or "granite_domes" or "slate_cliffs");
                float lift = isDebris ? 0.036f : 0.044f;
                Matrix4x4 m = Place(dir, altitude + lift, yaw, scale, slope);
                if (moss)
                {
                    if (cell.MossCount < cell.Moss.Length) cell.Moss[cell.MossCount++] = m;
                }
                else if (cell.TwigCount < cell.Twigs.Length)
                {
                    if (isDebris) cell.DebrisMask |= 1 << cell.TwigCount;
                    cell.Twigs[cell.TwigCount++] = m;
                }
            }
        }

        // Match the radial channels in CosmiBiome. Thin both clump layers toward the slope cutoff,
        // retaining taller sheltered patches without resampling cells or changing the litter footprint.
        internal static float SlopeCoverScale(float3 plan, float3 slope)
        {
            float riseSq = math.lengthsq(slope);
            const float onsetSq = 0.15f * 0.15f;
            if (riseSq <= onsetSq) return 1f;
            float exposure = math.smoothstep(onsetSq, MaxSlopeRise * MaxSlopeRise, riseSq);
            float rib = Noise(plan * 0.084f + 13f);
            return 1f - exposure * math.lerp(0.16f, 0.54f, math.smoothstep(0.26f, 0.58f, rib));
        }

        private Matrix4x4 Place(float3 dir, float altitude, float yaw, float scale, float3 slope)
        {
            PlanetFrame frame = PlanetFrame.FromUp(dir);
            float3 world = _config.ToWorld(dir, altitude - 0.04f); // roots slightly buried: no gap on slopes
            // Local +Y is the planet's up at the root (LookRotation), so the yaw axis below is local, not world.
            Quaternion rotation = Quaternion.LookRotation((Vector3)frame.North, (Vector3)frame.Up) *
                                  Quaternion.AngleAxis(yaw, Vector3.up);
            Matrix4x4 matrix = Matrix4x4.TRS((Vector3)world, rotation, Vector3.one * scale);
            // Shear the footprint onto the slope while stems and wind still follow radial up.
            Vector4 vertical = matrix.GetColumn(1) / scale;
            matrix.SetColumn(0, matrix.GetColumn(0) + vertical * Vector3.Dot((Vector3)slope, matrix.GetColumn(0)));
            matrix.SetColumn(2, matrix.GetColumn(2) + vertical * Vector3.Dot((Vector3)slope, matrix.GetColumn(2)));
            return matrix;
        }

        // Probe only this formation once at construction. Neighbouring plates can bury a lower lip.
        internal Matrix4x4 PlantShelf(MeshCollider rock, ulong stream)
        {
            var rng = new Pcg32(_seed ^ 0x51E1FUL, stream);
            Transform frame = rock.transform;
            float scale = frame.lossyScale.y;
            // One object-space contact per colony. Empty rows must never darken bare shelves.
            Matrix4x4 contacts = Matrix4x4.zero;
            for (int i = 0; i < 20; i++)
            {
                if (rng.NextFloat() > _density) continue;
                float2 patch = (i / 5) switch
                {
                    0 => new float2(5.9f, -4.3f),
                    1 => new float2(1.7f, -5.1f),
                    2 => new float2(-3.1f, -6.1f),
                    _ => new float2(5.4f, 4.5f),
                };
                int colony = i / 5;
                Vector4 centre = contacts.GetRow(colony);
                bool first = centre.w == 0f;
                if (!first) patch = new float2(centre.x, centre.z);
                float x = patch.x + (rng.NextFloat() - 0.5f) * (first ? 1.1f : 0.46f);
                float z = patch.y + (rng.NextFloat() - 0.5f) * (first ? 0.65f : 0.38f);
                if (!first)
                {
                    // Fan out along the seam. The last pair reaches towards the open rim.
                    int slot = i % 5;
                    float along = (slot % 2 == 0 ? 1f : -1f) * (slot < 3 ? 0.54f : 0.31f);
                    x += along;
                    z += math.sign(patch.y) * (slot < 3 ? -0.09f : 0.39f) + along * (centre.x * 0.047f);
                }
                var ray = new Ray(frame.TransformPoint(x, 16f, z), -frame.up);
                if (!rock.Raycast(ray, out RaycastHit hit, 12f * scale)) continue;
                float3 dir = _config.ToDirection(hit.point);
                float altitude = _config.Altitude(hit.point);
                float facing = math.dot(dir, (float3)hit.normal);
                if (facing < 0.78f || math.abs(dir.y) > _maxLat || altitude > _maxAltitudeM ||
                    altitude < MinAltitudeM || (_isClear != null && !_isClear(dir))) continue;
                string terrain = _terrainId?.Invoke(dir);
                if (terrain is "ice_field" or "glacier" or "cirque" or "desert" or "volcano" or
                    "volcano_foothills" or "basalt_terrace" or "rift_valley" or "cavern_outer") continue;
                float3 slope = dir - (float3)hit.normal / facing;
                Vector3 local = frame.InverseTransformPoint(hit.point);
                // Probe towards the backing wall once at build time. Keep companions on
                // the same ledge instead of spreading a single colony across a drop.
                if (!first && math.abs(local.y - centre.y) > 0.62f) continue;
                var inward = new Ray(hit.point + frame.up * (0.29f * scale), -math.sign(z) * frame.forward);
                bool sheltered = rock.Raycast(inward, out _, 0.94f * scale);
                if (first) contacts.SetRow(colony, new Vector4(local.x, local.y, local.z, 1f));
                // Keep the tall fronds in the pocket and low rosettes on the exposed edge.
                Cover species = first ? Cover.Fern : (i % 5) switch
                {
                    1 => Cover.ShadeBush,
                    2 when sheltered => Cover.Fern,
                    2 => Cover.Fescue,
                    3 when sheltered => Cover.ShadeBush,
                    _ => Cover.Rosette,
                };
                float size = (1.65f + rng.NextFloat() * 0.69f) * scale * (sheltered ? 1.18f : 1f);
                if (first) size *= sheltered ? 1.48f : 1.28f;
                else if (species == Cover.ShadeBush) size *= 0.72f;
                else if (species == Cover.Rosette) size *= 0.63f;
                float yaw = rng.NextFloat() * 360f;
                var plant = Place(dir, altitude, yaw, size, slope);
                // Exposed crowns spread close to the stone. Keep root shear and wind axes intact.
                float crown = sheltered ? 1.08f : math.lerp(0.65f, 0.91f, math.smoothstep(0.78f, 1f, facing));
                plant.SetColumn(1, plant.GetColumn(1) * crown);
                _shelfPlants.Add((species, plant));
                if (first || sheltered || i % 5 == 4)
                {
                    bool moss = first || sheltered;
                    float spread = (moss ? 2.35f : 1.45f) * scale;
                    _shelfLitter.Add((moss, Place(dir, altitude + 0.04f, yaw, spread, slope)));
                }
            }
            _dirty = true;
            return contacts;
        }

        internal Material ShelfMaterial(Material stone, Matrix4x4 contacts)
        {
            var material = new Material(stone);
            material.SetMatrix("_ShelfRoots", contacts);
            material.SetFloat(FadeId, _nearFadeM);
            _plantedShelves.Add(material);
            return material;
        }

        private bool ShelfInRange(in Matrix4x4 matrix)
        {
            float reach = _nearFadeM + CellM;
            return InRange(matrix, _lastFocus, reach * reach);
        }

        // CosmiGrassRange uses max(eye distance, focus distance). Keep the entire movement
        // budget until the next rebatch so no clump can enter its fade before it is submitted.
        private static bool InRange(in Matrix4x4 root, float3 focus, float reachSq)
        {
            float x = root.m03 - focus.x;
            float y = root.m13 - focus.y;
            float z = root.m23 - focus.z;
            return x * x + y * y + z * z <= reachSq;
        }

        private void Rebatch()
        {
            using var _ = RebatchMarker.Auto();
            _dirty = false;
            _grassBatches.Clear();
            _flowerBatches.Clear();
            _nearBatches.Clear();
            foreach (Batches batch in _coverBatches) batch.Clear();
            _litterTwigBatches.Clear();
            _debrisBatches.Clear();
            _rockMossBatches.Clear();
            CoverCount = 0;
            LitterCount = 0;
            float baseReach = _usesGrassRange
                ? _material.GetFloat(FadeId) + RefreshMoveM + 0.01f : float.PositiveInfinity;
            float nearReach = _usesGrassRange ? _nearFadeM + RefreshMoveM + 0.01f : float.PositiveInfinity;
            float baseSq = baseReach * baseReach;
            float nearSq = nearReach * nearReach;
            foreach (Cell cell in _cells.Values)
            {
                // Bulk copy interior cells. Only the fringe needs individual range checks.
                float distance = math.distance(cell.Centre, _lastFocus);
                if (distance + CellM < baseReach)
                {
                    _grassBatches.AddRange(cell.Grass, cell.GrassCount);
                    _flowerBatches.AddRange(cell.Flowers, cell.FlowerCount);
                }
                else
                {
                    _grassBatches.AddInRange(cell.Grass, cell.GrassCount, _lastFocus, baseSq);
                    _flowerBatches.AddInRange(cell.Flowers, cell.FlowerCount, _lastFocus, baseSq);
                }
                if (cell.NearBuilt && InNearRing(cell))
                {
                    bool interior = distance + CellM < nearReach;
                    if (_nearBladeStride == 1 && interior)
                        _nearBatches.AddRange(cell.Near, cell.NearCount);
                    else
                        _nearBatches.AddInRange(cell.Near, cell.NearCount, _lastFocus, nearSq, _nearBladeStride);
                    for (int k = 0; k < cell.CoverCount; k++)
                    {
                        ref readonly var root = ref cell.Near[NearPerCell - 1 - k];
                        if (!interior && !InRange(root, _lastFocus, nearSq)) continue;
                        _coverBatches[(int)cell.Species[k]].Add(root);
                        CoverCount++;
                    }
                    if (_drawMicroLitter)
                    {
                        for (int k = 0; k < cell.TwigCount; k++)
                        {
                            var batch = (cell.DebrisMask & (1 << k)) != 0 ? _debrisBatches : _litterTwigBatches;
                            batch.Add(cell.Twigs[k]);
                        }
                        for (int k = 0; k < cell.MossCount; k++) _rockMossBatches.Add(cell.Moss[k]);
                        LitterCount += cell.TwigCount + cell.MossCount;
                    }
                }
            }

            foreach (var plant in _shelfPlants)
            {
                if (!ShelfInRange(plant.root)) continue;
                _coverBatches[(int)plant.species].Add(plant.root);
                CoverCount++;
            }
            if (_drawMicroLitter)
            {
                foreach (var litter in _shelfLitter)
                {
                    if (!ShelfInRange(litter.root)) continue;
                    (litter.moss ? _rockMossBatches : _debrisBatches).Add(litter.root);
                    LitterCount++;
                }
            }
            FlowerCount = _flowerBatches.Total;
            NearCount = _nearBatches.Total + CoverCount;
            InstanceCount = _grassBatches.Total + FlowerCount + NearCount;
        }

        private void OnDestroy()
        {
            if (_mesh != null) Destroy(_mesh);
            if (_nearMesh != null) Destroy(_nearMesh);
            if (_flowerMesh != null) Destroy(_flowerMesh);
            foreach (Mesh mesh in _coverMeshes)
                if (mesh != null) Destroy(mesh);
            if (_litterTwigMesh != null) Destroy(_litterTwigMesh);
            if (_debrisMesh != null) Destroy(_debrisMesh);
            if (_rockMossMesh != null) Destroy(_rockMossMesh);
            if (_material != null) Destroy(_material);
            if (_nearMaterial != null) Destroy(_nearMaterial);
            foreach (Material shelf in _plantedShelves) Destroy(shelf);
            if (_configured)
            {
                Shader.SetGlobalVector(PlayerId, Vector4.zero);
                Shader.SetGlobalFloat(BenderCountId, 0f);
                Shader.SetGlobalVector(MeadowId, Vector4.zero);
            }
        }

        /// <summary>Flower meadow strength at <paramref name="direction"/>: the mask the terrain shader tints with.</summary>
        /// <remarks>
        /// Pre: config valid; direction non-zero; strength in [0, 1].
        /// Post: in [0, strength]; equals CosmiMeadow in CosmiBiome.hlsl up to float rounding (the mask is a smooth ramp,
        ///       so rounding moves a meadow's edge by millimetres); depends only on the arguments.
        /// Side effects: none.
        /// </remarks>
        internal static float MeadowAt(in PlanetConfig config, float3 direction, float strength)
        {
            float3 plan = config.Center + math.normalize(direction) * config.Radius;
            float n = Noise(plan * 0.012f) * 0.75f + Noise(plan * 0.07f + 31f) * 0.25f;
            return math.smoothstep(0.5f, 0.62f, n) * strength;
        }

        // Mirrors CosmiHash / CosmiNoise (CosmiAtmosphere.hlsl).
        private static float Hash(float3 p)
        {
            p = math.frac(p * 0.1031f);
            p += math.dot(p, p.zyx + 31.32f);
            return math.frac((p.x + p.y) * p.z);
        }

        private static float Noise(float3 p)
        {
            float3 i = math.floor(p);
            float3 f = math.frac(p);
            f = f * f * (3f - 2f * f);
            float a = math.lerp(math.lerp(Hash(i), Hash(i + new float3(1, 0, 0)), f.x),
                math.lerp(Hash(i + new float3(0, 1, 0)), Hash(i + new float3(1, 1, 0)), f.x), f.y);
            float b = math.lerp(math.lerp(Hash(i + new float3(0, 0, 1)), Hash(i + new float3(1, 0, 1)), f.x),
                math.lerp(Hash(i + new float3(0, 1, 1)), Hash(i + new float3(1, 1, 1)), f.x), f.y);
            return math.lerp(a, b, f.z);
        }

        // UV2.x < 0 selects the understorey palette. Height, not a per-leaf fraction, drives
        // bending so paired leaflets stay attached to their rachis.
        internal static Mesh BuildCoverMesh(Cover kind)
        {
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var marks = new List<Vector2>();
            var indices = new List<int>();
            var rng = new Pcg32(0x5EEDul, NearStream + (ulong)kind);
            float phase = 0f;

            void Point(Vector3 p, float light)
            {
                vertices.Add(p);
                uvs.Add(new Vector2(phase, math.saturate(p.y * 2f)));
                marks.Add(new Vector2((kind >= Cover.Thorn ? -3f : -1f) - (int)kind, light));
            }

            // Rounded leaflets with two raised lobes and a shallow notch at the outer edge.
            // The shared stem tip closes each fan and keeps all three leaflets attached.
            void CloverLeaf(Vector3 joint, int stemTip, Vector3 ray, float length)
            {
                Vector3 across = new Vector3(-ray.z, 0, ray.x) * (0.069f * length);
                Vector3 axis = ray * (0.14f * length);
                int centre = vertices.Count;
                Point(joint + axis * 0.56f + new Vector3(0, 0.012f, 0), 0.47f);
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    int first = vertices.Count;
                    Vector3 side = across * sign;
                    Point(joint + axis * 0.55f + side + new Vector3(0, 0.029f, 0), 0.64f);
                    Point(joint + axis * 0.88f + side * 0.84f + new Vector3(0, 0.035f, 0), 0.95f);
                    Point(joint + axis + side * 0.39f + new Vector3(0, 0.028f, 0), 0.79f);
                    indices.Add(centre); indices.Add(stemTip); indices.Add(first);
                    indices.Add(centre); indices.Add(first); indices.Add(first + 1);
                    indices.Add(centre); indices.Add(first + 1); indices.Add(first + 2);
                }
                int notch = vertices.Count;
                Point(joint + axis * 0.88f + new Vector3(0, 0.017f, 0), 0.57f);
                indices.Add(centre); indices.Add(centre + 3); indices.Add(notch);
                indices.Add(centre); indices.Add(centre + 6); indices.Add(notch);
            }

            void Leaf(Vector3 start, Vector3 end, Vector3 side, float arch, float shoulder, int joint = -1)
            {
                Vector3 mid = Vector3.Lerp(start, end, shoulder) + new Vector3(0f, arch, 0f);
                if (joint < 0)
                {
                    joint = vertices.Count;
                    Point(start, 0.12f);
                }
                int v = vertices.Count;
                Point(mid - side, 0.42f);
                Point(mid + new Vector3(0f, side.magnitude * 0.26f, 0f), 1f);
                Point(mid + side, 0.63f);
                Point(end, 0.88f);
                for (int j = 0; j < 2; j++)
                {
                    indices.Add(joint); indices.Add(v + j); indices.Add(v + j + 1);
                    indices.Add(v + 3); indices.Add(v + j + 1); indices.Add(v + j);
                }
            }

            int shoots = kind switch { Cover.Clover => 3, Cover.Fern => 2, Cover.Rosette => 9, Cover.ShadeBush => 5,
                Cover.Thorn => 7, Cover.Shard => 6, _ => 11 };
            for (int i = 0; i < shoots; i++)
            {
                float angle = i * 2.399963f + rng.NextFloat() * 0.32f;
                var axis = new Vector3(math.cos(angle), 0f, math.sin(angle));
                var side = new Vector3(-axis.z, 0f, axis.x);
                phase = rng.NextFloat();
                float length = 0.76f + rng.NextFloat() * 0.44f;
                if (kind == Cover.Thorn)
                {
                    Vector3 fork = (axis * 0.15f + new Vector3(0, 0.14f, 0)) * length;
                    Leaf(Vector3.zero, fork, side * 0.016f, 0.02f, 0.4f);
                    int joint = vertices.Count - 1;
                    for (int sign = -1; sign <= 1; sign += 2)
                        Leaf(fork, fork + axis * 0.093f + side * (0.087f * sign) + new Vector3(0, 0.11f * length, 0),
                            side * 0.041f, 0.034f, 0.34f, joint);
                }
                else if (kind == Cover.Shard)
                {
                    Vector3 tip = (axis * (0.06f + i * 0.036f) + new Vector3(0, 0.46f - 0.052f * i, 0)) * length;
                    Leaf(Vector3.zero, tip, side * 0.054f, 0.012f, 0.74f);
                    Leaf(Vector3.zero, tip, axis * 0.039f, 0.012f, 0.74f);
                }
                else if (kind == Cover.ShadeBush)
                {
                    // V13: Low broad-leaved forest shade shrub with arched overlapping foliage fans.
                    float rise = 0.15f + 0.26f * (i & 1) + 0.08f * phase;
                    Vector3 tip = (axis * (0.45f - 0.42f * rise) + new Vector3(0f, rise, 0f)) * length;
                    Leaf(Vector3.zero, tip, side * (0.095f * length), 0.105f * length, 0.46f + 0.64f * rise);
                }
                else if (kind == Cover.Clover)
                {
                    Vector3 root = axis * 0.132f;
                    Vector3 joint = root + axis * 0.038f + new Vector3(0, 0.15f * length, 0);
                    Leaf(root, joint, side * 0.007f, 0f, 0.5f);
                    int stemTip = vertices.Count - 1;
                    for (int j = -1; j <= 1; j++)
                    {
                        Vector3 ray = axis * math.cos(j * 2.0944f) + side * math.sin(j * 2.0944f);
                        CloverLeaf(joint, stemTip, ray, 0.94f + phase * 0.13f);
                    }
                }
                else if (kind == Cover.Fern)
                {
                    Vector3 tip = (axis * 0.31f + new Vector3(0, 0.21f + 0.12f * phase, 0)) * length;
                    // Each joint is an actual spine vertex. Nonlinear wind would otherwise pull
                    // the pinnae off a stem interpolated only between its ends.
                    int spine = vertices.Count;
                    for (int j = 0; j <= 5; j++)
                    {
                        float t = j == 5 ? 1f : j * 0.19f;
                        Vector3 joint = tip * t + new Vector3(0, 0.29f * length * t * (1f - t), 0);
                        Point(joint, 0.74f);
                        Point(joint + side * (0.014f - t * 0.01f), 0.4f);
                        if (j == 0) continue;
                        int v = spine + (j - 1) * 2;
                        indices.Add(v); indices.Add(v + 1); indices.Add(v + 2);
                        indices.Add(v + 1); indices.Add(v + 3); indices.Add(v + 2);
                    }
                    for (int j = 1; j <= 4; j++)
                    {
                        Vector3 joint = vertices[spine + j * 2];
                        for (int sign = -1; sign <= 1; sign += 2)
                            Leaf(joint, joint + tip * 0.19f + side * (sign * (0.158f - j * 0.023f)),
                                (axis - side * (sign * 0.4f)) * (0.036f - j * 0.003f), 0.016f, 0.44f, spine + j * 2);
                    }
                }
                else if (kind == Cover.Rosette)
                {
                    float inner = i / 8f;
                    Leaf(Vector3.zero, axis * (0.24f - 0.16f * inner) + new Vector3(0, 0.09f + 0.14f * inner, 0),
                        side * (0.069f * length), 0.028f, 0.62f);
                }
                else
                {
                    bool rush = kind == Cover.Rush;
                    Vector3 root = axis * (0.035f + phase * 0.057f);
                    Leaf(root, root + (axis * (rush ? 0.13f : 0.22f) + new Vector3(0, rush ? 0.39f : 0.17f, 0)) * length,
                        side * (rush ? 0.029f : 0.022f), rush ? 0.056f : 0.091f, 0.44f);
                    if (rush && i % 4 == 0)
                    {
                        Vector3 joint = root + axis * 0.04f + new Vector3(0, 0.46f * length, 0);
                        Leaf(root, joint, side * 0.009f, 0f, 0.5f);
                        Leaf(joint, joint + new Vector3(0, 0.14f, 0), side * 0.026f, 0f, 0.45f, vertices.Count - 1);
                    }
                }
            }

            return ClumpMesh(kind.ToString(), vertices, uvs, marks, indices);
        }

        // V14: Lightweight rigid 3D fallen twig + curled leaf micro-litter (zero wind, zero colliders).
        internal static Mesh BuildLitterTwigMesh(bool debris = false)
        {
            var v = new List<Vector3>();
            var uv = new List<Vector2>();
            var marks = new List<Vector2>();
            var idx = new List<int>();
            void P(Vector3 p, float shade, float toneSeed)
            {
                v.Add(p);
                uv.Add(new Vector2(toneSeed, 0f));
                marks.Add(new Vector2(debris ? -11f : -7f, shade));
            }
            // Main forked stick resting flat on ground with subtle relief camber.
            float endY = debris ? -0.016f : -0.006f;
            float midY = debris ? 0.018f : 0.024f;
            P(new Vector3(-0.18f, endY, -0.02f), 0.32f, 0.15f);
            P(new Vector3(-0.18f, endY, 0.02f), 0.32f, 0.15f);
            P(new Vector3(0.02f, midY, -0.015f), 0.78f, 0.15f);
            P(new Vector3(0.02f, midY, 0.015f), 0.78f, 0.15f);
            P(new Vector3(0.19f, debris ? endY : 0.004f, -0.008f), 0.55f, 0.15f);
            P(new Vector3(0.19f, debris ? endY : 0.004f, 0.008f), 0.55f, 0.15f);
            idx.AddRange(new[] { 0, 2, 1, 1, 2, 3, 2, 4, 3, 3, 4, 5 });
            // Side twig fork.
            int f = v.Count;
            P(new Vector3(0.0f, debris ? 0.012f : 0.018f, 0.0f), 0.62f, 0.28f);
            P(new Vector3(0.03f, debris ? 0.012f : 0.018f, 0.01f), 0.62f, 0.28f);
            P(new Vector3(0.12f, debris ? 0.026f : 0.038f, 0.11f), 0.88f, 0.28f);
            idx.AddRange(new[] { f, f + 2, f + 1 });
            if (debris)
            {
                for (int i = 0; i < 3; i++)
                {
                    int b = v.Count;
                    Vector3 centre = new Vector3(i * 0.10f - 0.09f, -0.022f, i == 1 ? 0.11f : -0.08f);
                    float r = 0.063f - i * 0.012f;
                    P(centre - Vector3.right * r, 0.42f, 1f);
                    P(centre + Vector3.forward * r, 0.87f, 1f);
                    P(centre + Vector3.right * r, 0.67f, 1f);
                    P(centre - Vector3.forward * r, 0.31f, 1f);
                    P(centre + new Vector3(0.01f, r, 0), 1f, 1f);
                    for (int j = 0; j < 4; j++) idx.AddRange(new[] { b + j, b + (j + 1) % 4, b + 4 });
                }
                return ClumpMesh("DriftAndGravel", v, uv, marks, idx);
            }
            // Curled dry leaf resting beside the twig.
            int l = v.Count;
            P(new Vector3(-0.08f, -0.005f, 0.09f), 0.45f, 0.78f);
            P(new Vector3(-0.01f, 0.023f, 0.13f), 0.96f, 0.78f);
            P(new Vector3(-0.05f, 0.009f, 0.17f), 0.82f, 0.78f);
            P(new Vector3(0.07f, 0.034f, 0.18f), 0.64f, 0.78f);
            P(new Vector3(0.02f, -0.003f, 0.09f), 0.38f, 0.78f);
            idx.AddRange(new[] { l, l + 1, l + 2, l + 2, l + 1, l + 3,
                l + 3, l + 1, l + 4, l + 4, l + 1, l });
            return ClumpMesh("LitterTwig", v, uv, marks, idx);
        }

        // V14: Lightweight rigid 3D mossy pillow tuft for boulder/root crevices (zero wind, zero colliders).
        internal static Mesh BuildRockMossMesh()
        {
            var v = new List<Vector3>();
            var uv = new List<Vector2>();
            var marks = new List<Vector2>();
            var idx = new List<int>();
            void P(Vector3 p, float shade)
            {
                v.Add(p);
                uv.Add(new Vector2(0.4f, 0f));
                marks.Add(new Vector2(-8f, shade));
            }
            const int sides = 6;
            P(new Vector3(0f, 0.072f, 0f), 1.0f);
            for (int i = 0; i < sides; i++)
            {
                float a = i * math.PI * 2f / sides;
                float r = 0.16f + 0.03f * (i & 1);
                P(new Vector3(math.cos(a) * r, -0.015f, math.sin(a) * r), 0.35f + 0.12f * (i & 1));
            }
            for (int i = 0; i < sides; i++)
            {
                int next = (i + 1) % sides;
                idx.Add(0);
                idx.Add(1 + next);
                idx.Add(1 + i);
            }
            return ClumpMesh("RockMoss", v, uv, marks, idx);
        }

        // UV2.x labels blades (0), ear stems (0.25), petals (1) and seed heads (2). All vertices on a head share
        // the stem tip's bend weight and phase so gusts cannot tear the joint apart.
        // Fixed stream: every clump of a kind shares this mesh.
        internal static Mesh BuildClumpMesh(int blades, int flowers, float spread, ulong state, string name,
            bool simpleBlades = false, float widthScale = 1f)
        {
            var rng = new Pcg32(state, Stream);
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var marks = new List<Vector2>();
            var indices = new List<int>();
            for (int b = 0; b < blades; b++)
            {
                float angle = rng.NextFloat() * 2f * math.PI;
                float radius = math.sqrt(rng.NextFloat()) * spread;
                var root = new Vector3(math.cos(angle) * radius, 0f, math.sin(angle) * radius);
                float facing = rng.NextFloat() * 2f * math.PI;
                var side = new Vector3(math.cos(facing), 0f, math.sin(facing));
                var lean = new Vector3(-side.z, 0f, side.x) * (0.04f + rng.NextFloat() * 0.1f);
                float height = 0.18f + rng.NextFloat() * 0.2f;
                float width = (0.016f + rng.NextFloat() * 0.012f) * widthScale;
                float random = rng.NextFloat();
                if (simpleBlades && b < 2)
                {
                    Vector3 tip = Blade(vertices, uvs, marks, indices, root, side, lean, height + 0.15f, 0.009f, random, earStem: true);
                    // Two-tier tapered seed spikelet (7 verts, 6 tris) rooted at exact tip with shared phase.
                    int v = vertices.Count;
                    Vector3 across = new Vector3(-side.z, 0f, side.x);
                    Vector3 axis = lean * 0.42f + new Vector3(0f, 0.15f, 0f);
                    Vector3 tier1 = tip + axis * 0.34f;
                    Vector3 tier2 = tip + axis * 0.68f;
                    vertices.Add(tip);
                    vertices.Add(tier1 - side * 0.024f);
                    vertices.Add(tier1 + across * 0.015f);
                    vertices.Add(tier1 + side * 0.024f);
                    vertices.Add(tier2 - side * 0.014f);
                    vertices.Add(tier2 + side * 0.014f);
                    vertices.Add(tip + axis);
                    float[] ridges = { 0f, 0f, 1f, 0f, 0.4f, 0.4f, 1f };
                    for (int k = 0; k < 7; k++)
                    {
                        uvs.Add(new Vector2(random, 1f));
                        marks.Add(new Vector2(2f, ridges[k]));
                    }
                    indices.AddRange(new[]
                    {
                        v, v + 1, v + 2, v, v + 2, v + 3,
                        v + 1, v + 4, v + 2, v + 2, v + 4, v + 5,
                        v + 2, v + 5, v + 3, v + 4, v + 6, v + 5,
                    });
                }
                else
                {
                    // Retain the arched silhouette on tall blades. Short understory blades need only one triangle.
                    bool shortBlade = !simpleBlades && height < 0.32f;
                    if (shortBlade)
                    {
                        lean += root * 0.36f;
                        width *= 1.14f;
                        height *= 0.96f;
                    }
                    Blade(vertices, uvs, marks, indices, root, side, lean, height, width, random, simpleBlades || shortBlade);
                }
            }

            for (int f = 0; f < flowers; f++)
            {
                float angle = rng.NextFloat() * 2f * math.PI;
                float radius = math.sqrt(rng.NextFloat()) * spread * 0.8f;
                var root = new Vector3(math.cos(angle) * radius, 0f, math.sin(angle) * radius);
                float facing = rng.NextFloat() * 2f * math.PI;
                var side = new Vector3(math.cos(facing), 0f, math.sin(facing));
                var lean = new Vector3(-side.z, 0f, side.x) * (0.02f + rng.NextFloat() * 0.05f);
                // Taller than the blades (≤ 0.38): the blossoms must sit on top of the sward, not inside it.
                float height = 0.36f + rng.NextFloat() * 0.18f;
                float random = rng.NextFloat();
                Vector3 head = Blade(vertices, uvs, marks, indices, root, side, lean, height, 0.007f, random);
                // V12: 4 distinct flower archetypes with compact 3-sepal green calyx (marks.y == -0.5f) sharing stem tip & phase.
                int shape = f % 4;
                int petals = shape == 0 ? 5 : shape == 1 ? 6 : shape == 2 ? 4 : 4;
                int points = shape == 1 ? petals * 2 : petals * 3;
                float cup = shape == 0 ? 0.42f : shape == 1 ? 0.12f : shape == 2 ? -0.26f : 0.22f;
                float petal = (shape == 1 ? 0.068f : 0.056f) + rng.NextFloat() * 0.026f;
                float turn = rng.NextFloat() * 2f * math.PI;
                var tilt = new Vector3(rng.NextFloat() - 0.5f, 0f, rng.NextFloat() - 0.5f) * 0.6f;

                int centre = vertices.Count;
                vertices.Add(head);
                uvs.Add(new Vector2(random, 1f));
                marks.Add(new Vector2(1f, 1f)); // y = 1: the blossom's heart
                for (int k = 0; k < points; k++)
                {
                    float a = turn + k * 2f * math.PI / points;
                    float r = shape == 1
                        ? petal * ((k & 1) == 0 ? 1.0f : 0.40f)
                        : petal * (k % 3 == 0 ? 0.46f : k % 3 == 1 ? 1.0f : 0.88f);
                    var rim = new Vector3(math.cos(a) * r, 0f, math.sin(a) * r);
                    rim.y = Vector3.Dot(rim, tilt) + r * cup;
                    vertices.Add(head + rim);
                    uvs.Add(new Vector2(random, 1f));
                    marks.Add(new Vector2(1f, (shape == 1 ? (k & 1) == 1 : k % 3 == 0) ? 0.34f : 0f));
                }

                for (int k = 0; k < points; k++)
                {
                    indices.Add(centre);
                    indices.Add(centre + 1 + k);
                    indices.Add(centre + 1 + (k + 1) % points);
                }

                // 3-sepal green calyx cupping directly beneath the blossom head (exact shared UV/phase).
                int calyxBase = vertices.Count;
                vertices.Add(head + new Vector3(0f, -0.012f, 0f));
                uvs.Add(new Vector2(random, 1f));
                marks.Add(new Vector2(1f, -0.5f));
                float sepalY = -0.001f + math.max(0f, cup * 0.14f * petal);
                for (int s = 0; s < 3; s++)
                {
                    float a = turn + s * (2f * math.PI / 3f);
                    var sepal = new Vector3(math.cos(a) * petal * 0.44f, sepalY, math.sin(a) * petal * 0.44f);
                    vertices.Add(head + sepal);
                    uvs.Add(new Vector2(random, 1f));
                    marks.Add(new Vector2(1f, -0.5f));
                }
                for (int s = 0; s < 3; s++)
                {
                    indices.Add(calyxBase);
                    indices.Add(calyxBase + 1 + (s + 1) % 3);
                    indices.Add(calyxBase + 1 + s);
                }
            }

            return ClumpMesh(name, vertices, uvs, marks, indices);
        }

        private static Mesh ClumpMesh(string name, List<Vector3> vertices, List<Vector2> uvs, List<Vector2> marks,
            List<int> indices)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            // Always written: a mesh without UV1 does not read 0 there on every platform, and stray values paint blades as petals.
            mesh.SetUVs(1, marks);
            mesh.SetTriangles(indices, 0);
            mesh.bounds = new Bounds(new Vector3(0f, 0.5f, 0f), new Vector3(2f, 2f, 2f)); // room for wind bend
            if (Application.isPlaying) mesh.UploadMeshData(true);
            return mesh;
        }

        private static Vector3 Blade(List<Vector3> vertices, List<Vector2> uvs, List<Vector2> marks, List<int> indices,
            Vector3 root, Vector3 side, Vector3 lean, float height, float width, float random, bool simple = false, bool earStem = false)
        {
            int v = vertices.Count;
            if (simple)
            {
                vertices.Add(root - side * width);
                vertices.Add(root + side * width);
                vertices.Add(root + lean + new Vector3(0f, height, 0f));
                uvs.Add(new Vector2(random, 0f));
                uvs.Add(new Vector2(random, 0f));
                uvs.Add(new Vector2(random, 1f));
                for (int k = 0; k < 3; k++) marks.Add(Vector2.zero);
                indices.Add(v);
                indices.Add(v + 2);
                indices.Add(v + 1);
                return vertices[v + 2];
            }

            vertices.Add(root - side * width);
            vertices.Add(root + side * width);
            // PA-01 v2 (P2): Quadratic arch + outward splay using the exact same 5-vertex topology (+0% verts).
            Vector3 splay = new Vector3(root.x, 0f, root.z) * 0.36f;
            Vector3 twist = new Vector3(-side.z, 0f, side.x) * ((random - 0.5f) * 0.94f);
            Vector3 edge = (side + twist) * (width * 0.68f);
            Vector3 mid = root + (lean + splay) * 0.28f + new Vector3(0f, height * 0.56f, 0f);
            vertices.Add(mid - edge);
            vertices.Add(mid + edge);
            vertices.Add(root + lean + splay + new Vector3(0f, height * 0.96f, 0f));
            uvs.Add(new Vector2(random, 0f));
            uvs.Add(new Vector2(random, 0f));
            uvs.Add(new Vector2(random, 0.5f));
            uvs.Add(new Vector2(random, 0.5f));
            uvs.Add(new Vector2(random, 1f));
            // UV1.x = 0.25 keeps blade shading but inherits the ear's winter scale.
            float stem = earStem ? 0.25f : 0f;
            marks.Add(new Vector2(stem, 0f));
            marks.Add(new Vector2(stem, 0f));
            marks.Add(new Vector2(stem, -1f));
            marks.Add(new Vector2(stem, 1f));
            marks.Add(new Vector2(stem, 0f));
            indices.Add(v);
            indices.Add(v + 2);
            indices.Add(v + 1);
            indices.Add(v + 1);
            indices.Add(v + 2);
            indices.Add(v + 3);
            indices.Add(v + 2);
            indices.Add(v + 4);
            indices.Add(v + 3);
            return vertices[v + 4];
        }
    }
}
