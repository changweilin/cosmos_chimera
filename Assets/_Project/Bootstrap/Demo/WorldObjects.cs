using System;
using System.Collections.Generic;
using Cosmimera.Combat;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using Cosmimera.Planet;
using Cosmimera.WorldGen;
using Unity.Mathematics;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// Joins terrain scatter, settlement buildings and moving field objects to the combat rule layer: the destructible lookup moves hit, and the
    /// blocking test creatures obey. REQ: docs/design/destructibles.md (碰撞, 狀態保留, 實作分層), ADR-0009.
    /// </summary>
    /// <remarks>
    /// Ids: a scatter item is its cell key (≥ 0, below ScatterPlanner.KeyCount); building i is <see cref="BuildingIdBase"/> + i. Treasure and field objects use separate higher ranges. All are
    /// derived from the generation result, so every peer and every LOD rebuild agrees.
    /// Pre: built once per run on the host. Post: see members. Side effects: caches scatter cells (inside the planner).
    /// </remarks>
    public sealed class WorldObjects : IDestructibleIndex
    {
        /// <summary>First building id; far above any scatter cell key (KeyCount &lt; 2^34 for R ≤ 1e5 m).</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const long BuildingIdBase = 1L << 40;

        /// <summary>First treasure-chest id (Q-W3); above all building ids.</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const long TreasureIdBase = 1L << 41;

        internal const long FieldIdBase = 1L << 42;

        /// <summary>First dungeon-prop id (planet-world.md#地城文化); above every field object id.</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const long DungeonPropIdBase = 1L << 43;

        /// <summary>First settlement-prop id (everyday-objects.md#擺設點); above every dungeon prop id.</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const long SettlementPropIdBase = 1L << 44;

        /// <summary>Whether <paramref name="id"/> names a dungeon wall-foot prop.</summary>
        /// <remarks>Pre: none. Post: true iff DungeonPropIdBase ≤ id &lt; SettlementPropIdBase. Side effects: none.</remarks>
        public static bool IsDungeonProp(long id) => id >= DungeonPropIdBase && id < SettlementPropIdBase;

        /// <summary>First wall-segment id (settlement-structures.md#城牆); above every settlement prop id.</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const long WallIdBase = 1L << 45;

        /// <summary>Whether <paramref name="id"/> names a settlement prop (RunProps index = id − SettlementPropIdBase).</summary>
        /// <remarks>Pre: none. Post: true iff SettlementPropIdBase ≤ id &lt; WallIdBase. Side effects: none.</remarks>
        public static bool IsSettlementProp(long id) => id >= SettlementPropIdBase && id < WallIdBase;

        /// <summary>Whether <paramref name="id"/> names a wall segment (RunLayout.Walls index = id − WallIdBase).</summary>
        /// <remarks>Pre: none. Post: true iff WallIdBase ≤ id &lt; CropIdBase. Side effects: none.</remarks>
        public static bool IsWall(long id) => id >= WallIdBase && id < CropIdBase;

        /// <summary>First crop-plant id (planet-world.md#作物田); above every wall id.</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const long CropIdBase = 1L << 46;

        /// <summary>Whether <paramref name="id"/> names a crop plant: a grassland patch or an orchard tree.</summary>
        /// <remarks>Pre: none. Post: true iff id ≥ CropIdBase. Side effects: none.</remarks>
        public static bool IsCrop(long id) => id >= CropIdBase;

        /// <summary>Rule-layer body of one dungeon prop.</summary>
        /// <remarks>Pre: none. Post: immutable. Side effects: none.</remarks>
        internal readonly struct PropBody
        {
            public PropBody(float3 direction, float baseAltitudeM, float radiusM, float heightM, string substanceId,
                int volumeL, bool interior, string nameKey)
            {
                Direction = direction;
                BaseAltitudeM = baseAltitudeM;
                RadiusM = radiusM;
                HeightM = heightM;
                SubstanceId = substanceId;
                VolumeL = volumeL;
                Interior = interior;
                NameKey = nameKey;
            }

            public float3 Direction { get; }
            public float BaseAltitudeM { get; }
            public float RadiusM { get; }
            public float HeightM { get; }
            public string SubstanceId { get; }
            public int VolumeL { get; }

            /// <summary>Stands in the indoor dungeon (there only while the party is inside), not on the planet surface.</summary>
            public bool Interior { get; }

            public string NameKey { get; }
        }

        // One set of rule-layer props split into clusters (a dungeon; each settlement), each with a bounding cap, so a
        // query far from every cluster costs one test per cluster.
        private sealed class PropGroup
        {
            public PropGroup(long idBase)
            {
                IdBase = idBase;
            }

            public long IdBase { get; }
            public IReadOnlyList<PropBody> Bodies = Array.Empty<PropBody>();
            public Composition[] Composition = Array.Empty<Composition>();
            public int[] ClusterStart = { 0 };
            public float3[] Anchor = Array.Empty<float3>();
            public float[] ReachM = Array.Empty<float>();
            public IReadOnlyList<bool> Solid;
        }

        private readonly PropGroup _dungeonProps = new PropGroup(DungeonPropIdBase);
        private readonly PropGroup _settlementProps = new PropGroup(SettlementPropIdBase);
        private readonly PropGroup _walls = new PropGroup(WallIdBase);
        private readonly PropGroup _crops = new PropGroup(CropIdBase);
        private int[] _cropPlantField = Array.Empty<int>();
        private bool[] _cropBlocks = Array.Empty<bool>();

        /// <summary>
        /// While true the party is in the indoor dungeon (ADR-0011): only interior props exist; the planet surface
        /// objects at the same world points are not there.
        /// </summary>
        /// <remarks>Pre: none. Post: Query, IsBlocked and the grass/foliage/gathering tests follow it. Side effects: none.</remarks>
        internal bool InsideDungeon { get; set; }

        /// <summary>Registers the trial dungeon's wall-foot props as destructibles with ids DungeonPropIdBase + index.</summary>
        /// <remarks>
        /// REQ: planet-world.md#地城文化 (牆腳物件可破壞).
        /// Pre: props non-null, every substance id in env-materials, radius and height &gt; 0.
        /// Post: Query/TryGet/IsBlocked/NameKey answer for them, replacing any earlier dungeon's (the lobby re-enters
        ///       trials). Side effects: allocates.
        /// </remarks>
        internal void AttachDungeonProps(IReadOnlyList<PropBody> props)
        {
            Contract.Requires(props != null, "props required");
            Attach(_dungeonProps, props, new[] { 0, props.Count }, null);
        }

        /// <summary>Registers settlement props as destructibles with ids SettlementPropIdBase + RunProps index.</summary>
        /// <remarks>
        /// REQ: everyday-objects.md#擺設點, Q-A17 (阻擋＋可破壞).
        /// Pre: one body per RunProps entry, in that order; settlementOf[i] is entry i's settlement, non-decreasing;
        ///      solid[i] is true for Floor entries (WallLean ones are drawn only: never hit, never blocking); substances
        ///      in env-materials; called at most once per run.
        /// Post: Query/TryGet/IsBlocked/NameKey answer for the solid entries. Side effects: allocates.
        /// </remarks>
        internal void AttachSettlementProps(IReadOnlyList<PropBody> props, IReadOnlyList<int> settlementOf,
            IReadOnlyList<bool> solid)
        {
            Contract.Requires(props != null && settlementOf != null && solid != null &&
                settlementOf.Count == props.Count && solid.Count == props.Count, "one settlement and stance per prop");
            Contract.Requires(_settlementProps.Bodies.Count == 0, "settlement props attach once per run");
            var starts = new List<int> { 0 };
            for (int i = 1; i < props.Count; i++)
            {
                Contract.Requires(settlementOf[i] >= settlementOf[i - 1], "props grouped by settlement");
                if (settlementOf[i] != settlementOf[i - 1]) starts.Add(i);
            }

            starts.Add(props.Count);
            Attach(_settlementProps, props, starts.ToArray(), solid);
        }

        /// <summary>Registers the layout's wall segments as destructibles with ids WallIdBase + RunLayout.Walls index.</summary>
        /// <remarks>
        /// REQ: settlement-structures.md#城牆 (逐段打壞、擋角色與宙獸) and its material table (Q-W55).
        /// Pre: called at most once per run, after construction (materials follow the era given there).
        /// Post: every segment blocks creatures (a disc of half its length round its midpoint) and can be hit until
        ///       destroyed; Query/TryGet/IsBlocked/NameKey answer for them. Side effects: allocates; calls the ground.
        /// </remarks>
        internal void AttachWalls()
        {
            Contract.Requires(_walls.Bodies.Count == 0, "walls attach once per run");
            IReadOnlyList<RunWall> walls = _layout.Walls;
            var bodies = new PropBody[walls.Count];
            var starts = new List<int> { 0 };
            for (int i = 0; i < walls.Count; i++)
            {
                RunWall w = walls[i];
                if (i > 0 && walls[i - 1].Settlement != w.Settlement) starts.Add(i);
                float3 mid = math.normalize(w.A + w.B);
                float length = math.distance(w.A, w.B) * _planet.Radius;
                long volumeL = (long)math.round(length * w.HeightM * w.ThicknessM * 1000f);
                bodies[i] = new PropBody(mid, _groundAltitude(mid), math.max(0.5f * length, 0.5f * w.ThicknessM), w.HeightM,
                    WallSubstance(w.Kind, _era, i), (int)math.max(1L, volumeL), false, "ui.object.wall");
            }

            starts.Add(walls.Count);
            Attach(_walls, bodies, starts.ToArray(), null);
        }

        internal bool IsWallDestroyed(int index) => _table.IsDestroyed(WallIdBase + index);

        // REQ: settlement-structures.md#城牆 — a mixed wall alternates its materials segment by segment, so breaking
        // along it yields each material's element in turn. Ruins stand from the Ancient era: stone.
        internal static string WallSubstance(WallKind kind, ArchEra era, int index)
        {
            switch (kind)
            {
                case WallKind.Hedge:
                    return (index & 1) == 0 ? "plant" : "wood";
                case WallKind.Palisade:
                    return "wood";
                case WallKind.Ruin:
                    return "stone";
            }

            switch (era)
            {
                case ArchEra.Industrial:
                case ArchEra.Steampunk:
                case ArchEra.Wasteland:
                    return (index & 1) == 0 ? "stone" : "metal";
                case ArchEra.Future:
                    return (index % 3) switch { 0 => "metal", 1 => "glass", _ => "fiber" };
                default:
                    return "stone";
            }
        }

        private void Attach(PropGroup group, IReadOnlyList<PropBody> props, int[] clusterStart, IReadOnlyList<bool> solid)
        {
            group.Bodies = props;
            group.Solid = solid;
            group.Composition = new Composition[props.Count];
            for (int i = 0; i < props.Count; i++)
            {
                PropBody p = props[i];
                Contract.Requires(p.RadiusM > 0f && p.HeightM > 0f, "prop radius and height must be > 0");
                bool hasSub = _env.TryGetSubstance(p.SubstanceId, out Substance sub);
                Contract.Requires(hasSub,
                    "prop substance " + p.SubstanceId + " missing from env-materials");
                group.Composition[i] = Composition.Of(sub);
                MaxHitRadiusM = math.max(MaxHitRadiusM, p.RadiusM);
            }

            int clusters = clusterStart.Length - 1;
            group.ClusterStart = clusterStart;
            group.Anchor = new float3[clusters];
            group.ReachM = new float[clusters];
            for (int c = 0; c < clusters; c++)
            {
                group.ReachM[c] = -1f;
                if (clusterStart[c + 1] == clusterStart[c]) continue;
                float3 sum = float3.zero;
                for (int i = clusterStart[c]; i < clusterStart[c + 1]; i++) sum += props[i].Direction;
                group.Anchor[c] = math.normalize(sum);
                for (int i = clusterStart[c]; i < clusterStart[c + 1]; i++)
                {
                    group.ReachM[c] = math.max(group.ReachM[c],
                        math.distance(group.Anchor[c], props[i].Direction) * _planet.Radius + props[i].RadiusM);
                }
            }
        }

        internal bool IsPropDestroyed(int index) => _table.IsDestroyed(DungeonPropIdBase + index);

        internal bool IsSettlementPropDestroyed(int index) => _table.IsDestroyed(SettlementPropIdBase + index);

        private static bool Solid(PropGroup group, int i) => group.Solid == null || group.Solid[i];

        private DestructibleCandidate PropCandidate(PropGroup group, int i)
        {
            PropBody p = group.Bodies[i];
            return new DestructibleCandidate(group.IdBase + i,
                _planet.ToWorld(p.Direction, p.BaseAltitudeM + 0.5f * p.HeightM), p.RadiusM, group.Composition[i], p.VolumeL);
        }

        private void QueryProps(PropGroup group, float3 worldPoint, float3 up, float radiusM, List<DestructibleCandidate> into)
        {
            for (int c = 0; c < group.ReachM.Length; c++)
            {
                if (group.ReachM[c] < 0f || math.distance(up, group.Anchor[c]) * _planet.Radius > group.ReachM[c] + radiusM)
                {
                    continue;
                }

                for (int i = group.ClusterStart[c]; i < group.ClusterStart[c + 1]; i++)
                {
                    if (group.Bodies[i].Interior != InsideDungeon || !Solid(group, i) || _table.IsDestroyed(group.IdBase + i))
                    {
                        continue;
                    }

                    DestructibleCandidate cand = PropCandidate(group, i);
                    if (math.distance(worldPoint, cand.Center) <= radiusM + cand.HitRadiusM)
                    {
                        into.Add(cand);
                    }
                }
            }
        }

        /// <summary>Whether a body of radius <paramref name="clearanceM"/> overlaps an intact dungeon prop on the given side.</summary>
        /// <remarks>
        /// REQ: destructibles.md#碰撞 — a whole prop blocks creatures as its collider blocks the character.
        /// Pre: direction finite and non-zero; clearanceM finite and ≥ 0. Post: deterministic for a given destroyed set.
        /// Side effects: none.
        /// </remarks>
        internal bool IsBlockedByDungeonProps(float3 direction, float clearanceM, bool interior) =>
            IsBlockedByProps(_dungeonProps, math.normalize(direction), clearanceM, interior);

        private bool IsBlockedByProps(PropGroup group, float3 up, float clearanceM, bool interior)
        {
            float invRadius = 1f / _planet.Radius;
            for (int c = 0; c < group.ReachM.Length; c++)
            {
                if (group.ReachM[c] < 0f)
                {
                    continue;
                }

                float bound = (group.ReachM[c] + clearanceM) * invRadius;
                if (math.distancesq(up, group.Anchor[c]) > bound * bound)
                {
                    continue;
                }

                for (int i = group.ClusterStart[c]; i < group.ClusterStart[c + 1]; i++)
                {
                    PropBody p = group.Bodies[i];
                    if (p.Interior == interior && Solid(group, i))
                    {
                        float r = (p.RadiusM + clearanceM) * invRadius;
                        if (math.distancesq(up, p.Direction) <= r * r &&
                            !_table.IsDestroyed(group.IdBase + i))
                        {
                            return true;
                        }
                    }
                }
            }

            return false;
        }

        private const float FieldGridCellM = 24f;
        private IReadOnlyList<FieldSpecimen> _field = Array.Empty<FieldSpecimen>();
        private Composition[] _fieldComposition = Array.Empty<Composition>();
        private readonly Dictionary<int3, List<int>> _fieldGrid = new Dictionary<int3, List<int>>();
        private float _fieldMaxRadiusM;

        internal void AttachField(IReadOnlyList<FieldSpecimen> field)
        {
            _field = field;
            _fieldGrid.Clear();
            _fieldMaxRadiusM = 0f;
            float cellScale = _planet.Radius / FieldGridCellM;
            _fieldComposition = new Composition[field.Count];
            for (int i = 0; i < field.Count; i++)
            {
                var item = field[i];
                MaxHitRadiusM = math.max(MaxHitRadiusM, item.Radius);
                if (item.Solid)
                {
                    _fieldMaxRadiusM = math.max(_fieldMaxRadiusM, item.Radius);
                    int3 cell = (int3)math.floor(item.Direction * cellScale);
                    if (!_fieldGrid.TryGetValue(cell, out List<int> bucket))
                    {
                        bucket = new List<int>(4);
                        _fieldGrid[cell] = bucket;
                    }

                    bucket.Add(i);
                }

                string material = item.Animal ? "fiber" : item.Form == FieldForm.SteamCar || item.Form == FieldForm.MineCart ? "metal" : "wood";
                if (!_env.TryGetSubstance(material, out Substance sub)) throw new InvalidOperationException("Missing field substance " + material);
                _fieldComposition[i] = Composition.Of(sub);
            }
        }

        internal void StepField(long nowMs)
        {
            for (int i = 0; i < _field.Count; i++)
            {
                if (_table.IsDestroyed(FieldIdBase + i)) continue;
                _field[i].Step(nowMs);
                int slot = _table.IndexOf(FieldIdBase + i);
                if (slot >= 0) _table.MoveCenter(slot, _field[i].Center);
            }
        }

        private DestructibleCandidate FieldCandidate(int i)
        {
            var item = _field[i];
            return new DestructibleCandidate(FieldIdBase + i, item.Center, item.Radius, _fieldComposition[i],
                (int)((item.Animal ? 24 : 410) * item.Scale * item.Scale * item.Scale));
        }

        private const float StoreyM = 3f; // SettlementView.StoreyM: HP and drop odds follow the drawn volume
        private const float TreasureHitRadiusM = 0.9f;
        private const int TreasureVolumeL = 800;

        private readonly PlanetConfig _planet;
        private readonly ScatterPlanner _scatter;
        private readonly RunLayout _layout;
        private readonly RunPlan _plan;
        private readonly LayoutClearance _clearance;
        private readonly Func<float3, float> _groundAltitude;
        private readonly EnvMaterials _env;
        private readonly DestructibleTable _table;
        private readonly Func<long, bool> _isTableDestroyed;
        private readonly Composition[] _kindComposition;
        private readonly bool[] _kindMineral;
        private readonly int _geodeKind;
        private readonly string[] _kindNameKey;
        private readonly float _maxBuildingHitM;
        private readonly float _maxGrassCoverM;
        private readonly List<ScatterItem> _items = new List<ScatterItem>(16);
        private readonly List<int> _treasureRegions = new List<int>();
        private readonly ArchEra _era;

        /// <summary>Creates the bridge.</summary>
        /// <remarks>
        /// Pre: every argument non-null and from the same run (groundAltitude = the terrain the scatter planner uses);
        ///      every scatter kind's substance id exists in env; era is the planet's main era (it picks a factory's
        ///      material mix; a layout without factories may leave the default).
        /// Post: Query and IsBlocked answer for this run; MaxHitRadiusM covers every scatter item and building.
        /// Side effects: allocates.
        /// </remarks>
        public WorldObjects(in PlanetConfig planet, ScatterPlanner scatter, RunLayout layout, LayoutClearance clearance,
            Func<float3, float> groundAltitude, EnvMaterials env, DestructibleTable table,
            DungeonLayout dungeon = null, RunPlan plan = null, ArchEra era = ArchEra.Industrial)
        {
            Contract.Requires(scatter != null && layout != null && clearance != null && groundAltitude != null &&
                env != null && table != null, "every argument is required");
            Contract.Requires(dungeon == null || plan != null, "plan is required when dungeon is provided");
            _groundAltitude = groundAltitude;
            _planet = planet;
            _scatter = scatter;
            _layout = layout;
            _plan = plan;
            _era = era;
            _clearance = clearance;
            _env = env;
            _table = table;
            _isTableDestroyed = _table.IsDestroyed;
            _kindComposition = new Composition[scatter.Kinds.Count];
            _kindMineral = new bool[scatter.Kinds.Count];
            _geodeKind = -1;
            _kindNameKey = new string[scatter.Kinds.Count];
            float maxScatter = 0f;
            for (int k = 0; k < _kindComposition.Length; k++)
            {
                ScatterKind kind = scatter.Kinds[k];
                bool hasSub = env.TryGetSubstance(kind.SubstanceId, out Substance sub);
                Contract.Requires(hasSub,
                    "scatter substance " + kind.SubstanceId + " missing from env-materials");
                _kindComposition[k] = Composition.Of(sub);
                // REQ: planet-world.md#礦物 — every ore-vein-shaped kind (ores, coal, oil shale, geodes) is a mineral.
                _kindMineral[k] = kind.Shape == ScatterShape.OreVein;
                if (kind.Id == MineralGems.GeodeKind) _geodeKind = k;
                _kindNameKey[k] = "ui.object." + kind.Id;
                maxScatter = math.max(maxScatter, HitRadius(kind.Shape, kind.MaxSizeM));
                if (kind.Shape == ScatterShape.TallGrass)
                {
                    _maxGrassCoverM = math.max(_maxGrassCoverM, HitRadius(kind.Shape, kind.MaxSizeM));
                }
            }

            foreach (RunBuilding b in layout.Buildings)
            {
                _maxBuildingHitM = math.max(_maxBuildingHitM, BuildingHitRadius(b));
            }

            if (dungeon != null)
            {
                for (int r = 0; r < dungeon.Rooms.Count; r++)
                {
                    if (dungeon.Rooms[r] == RoomRole.Treasure)
                    {
                        _treasureRegions.Add(r);
                    }
                }
            }

            MaxHitRadiusM = math.max(maxScatter, math.max(_maxBuildingHitM, math.max(TreasureHitRadiusM, 0.1f)));
            AttachCrops();
        }

        // Grassland patch hit radius: a 4 m grid of 2.3 m discs leaves no gap a body could stand in uncovered.
        private const float CropPatchRadiusM = 2.3f;
        private const float OrchardTrunkRadiusM = 0.5f;

        /// <summary>Tree-cover reach: a tree this close to an intruder can screen it (planet-world.md#地貌行動影響).</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const float TreeCoverReachM = 3f;

        // Slack beyond the trunk's collision radius: the canopy is wider than the trunk.
        private const float TreeCoverSlackM = 0.6f;

        // REQ: planet-world.md#作物田 (Q-W68) — one destructible per grid cell: grassland patches never block, orchard
        // trees block like scatter trees. Ids follow RunLayout.CropFields order, row-major within a field; one cluster
        // per field, so cluster index == field index.
        private void AttachCrops()
        {
            IReadOnlyList<RunCropField> fields = _layout.CropFields;
            var bodies = new List<PropBody>();
            var plantField = new List<int>();
            var blocks = new List<bool>();
            var starts = new List<int> { 0 };
            var points = new List<float3>();
            for (int f = 0; f < fields.Count; f++)
            {
                RunCropField field = fields[f];
                bool orchard = field.Form == CropForm.Orchard;
                float height = CropFields.HeightM(field.Kind);
                points.Clear();
                CropFields.Plants(field, _planet.Radius, points);
                foreach (float3 d in points)
                {
                    float r = orchard ? OrchardTrunkRadiusM : CropPatchRadiusM;
                    int volumeL = orchard
                        ? (int)(60f * height)
                        : (int)(CropFields.PlantSpacingM * CropFields.PlantSpacingM * height * 40f);
                    bodies.Add(new PropBody(d, _groundAltitude(d), r, height, orchard ? "wood" : "plant", volumeL, false,
                        "ui.object.crop_" + CropKey(field.Kind)));
                    plantField.Add(f);
                    blocks.Add(orchard);
                }

                starts.Add(bodies.Count);
            }

            _cropPlantField = plantField.ToArray();
            _cropBlocks = blocks.ToArray();
            Attach(_crops, bodies, starts.ToArray(), null);
        }

        /// <summary>Snake-case key of <paramref name="kind"/> (ui.object.crop_*, crop ingredient lookup).</summary>
        /// <remarks>Pre: kind defined. Post: lower snake case of the enum name. Side effects: none.</remarks>
        internal static string CropKey(CropKind kind) => kind switch
        {
            CropKind.SugarCane => "sugar_cane",
            _ => kind.ToString().ToLowerInvariant(),
        };

        /// <summary>Number of crop plants registered for this run.</summary>
        internal int CropPlantCount => _cropPlantField.Length;

        /// <summary>Crop field index of plant <paramref name="id"/>, or −1 when id is not a crop plant of this run.</summary>
        /// <remarks>Pre: none. Post: −1 or a RunLayout.CropFields index. Side effects: none.</remarks>
        internal int CropFieldOf(long id)
        {
            if (!IsCrop(id)) return -1;
            long i = id - CropIdBase;
            return i < _cropPlantField.Length ? _cropPlantField[i] : -1;
        }

        /// <summary>The crop field with an intact plant nearest <paramref name="direction"/> within <paramref name="reachM"/>.</summary>
        /// <remarks>
        /// REQ: planet-world.md#作物田 (Q-W71 站在田邊收成).
        /// Pre: direction unit and finite; reachM ≥ 0. Post: −1 when none (or inside the dungeon). Side effects: none.
        /// </remarks>
        internal int NearestCropField(float3 direction, float reachM)
        {
            if (InsideDungeon) return -1;
            int best = -1;
            float bestM = float.PositiveInfinity;
            for (int c = 0; c < _crops.ReachM.Length; c++)
            {
                if (_crops.ReachM[c] < 0f ||
                    math.distance(direction, _crops.Anchor[c]) * _planet.Radius > _crops.ReachM[c] + reachM)
                    continue;
                for (int i = _crops.ClusterStart[c]; i < _crops.ClusterStart[c + 1]; i++)
                {
                    PropBody p = _crops.Bodies[i];
                    float m = math.distance(direction, p.Direction) * _planet.Radius - p.RadiusM;
                    if (m <= reachM && m < bestM && !_table.IsDestroyed(CropIdBase + i))
                    {
                        bestM = m;
                        best = c;
                    }
                }
            }

            return best;
        }

        /// <summary>Whether an intact tree stands between <paramref name="observer"/> and <paramref name="intruder"/>, close to the intruder.</summary>
        /// <remarks>
        /// REQ: planet-world.md#地貌行動影響 (樹後隱蔽; 數值暫定).
        /// Pre: both world points finite and off the planet centre.
        /// Post: true iff some intact scatter tree or orchard tree has its trunk within TreeCoverReachM of the intruder,
        ///       between the two along the sight line, and within its block radius + 0.6 m of that line; false inside the
        ///       dungeon. Side effects: caches scatter cells and reuses the query buffer.
        /// </remarks>
        public bool HasTreeCover(float3 observer, float3 intruder)
        {
            Contract.Requires(math.all(math.isfinite(observer)) && math.all(math.isfinite(intruder)) &&
                math.lengthsq(observer - _planet.Center) > 0f && math.lengthsq(intruder - _planet.Center) > 0f,
                "points must be finite and off-centre");
            if (InsideDungeon) return false;
            float3 o = _planet.ToDirection(observer) * _planet.Radius;
            float3 up = _planet.ToDirection(intruder);
            float3 t = up * _planet.Radius;
            float sightM = math.distance(o, t);
            if (sightM <= 1e-3f) return false;

            _items.Clear();
            _scatter.Query(up, TreeCoverReachM + _scatter.MaxBlockRadiusM, _items);
            foreach (ScatterItem it in _items)
            {
                if (it.Shape != ScatterShape.Tree || _table.IsDestroyed(it.CellKey)) continue;
                if (Screens(o, t, sightM, it.Direction * _planet.Radius, it.BlockRadiusM)) return true;
            }

            for (int c = 0; c < _crops.ReachM.Length; c++)
            {
                if (_crops.ReachM[c] < 0f ||
                    math.distance(up, _crops.Anchor[c]) * _planet.Radius > _crops.ReachM[c] + TreeCoverReachM)
                    continue;
                for (int i = _crops.ClusterStart[c]; i < _crops.ClusterStart[c + 1]; i++)
                {
                    if (!_cropBlocks[i] || _table.IsDestroyed(CropIdBase + i)) continue;
                    if (Screens(o, t, sightM, _crops.Bodies[i].Direction * _planet.Radius, _crops.Bodies[i].RadiusM))
                        return true;
                }
            }

            return false;
        }

        // Points on the sphere surface: at ≤ 40 m sight lines the chord sags < 1 mm below the ground on R ≥ 320 m.
        private static bool Screens(float3 observer, float3 intruder, float sightM, float3 trunk, float trunkRadiusM)
        {
            if (math.distance(trunk, intruder) > TreeCoverReachM) return false;
            float3 dir = (intruder - observer) / sightM;
            float along = math.dot(trunk - observer, dir);
            if (along <= 0f || along >= sightM) return false;
            float lateral = math.length(trunk - observer - dir * along);
            return lateral <= trunkRadiusM + TreeCoverSlackM;
        }

        /// <inheritdoc />
        public float MaxHitRadiusM { get; private set; }

        /// <summary>Whether <paramref name="id"/> names a building.</summary>
        /// <remarks>Pre: none. Post: true iff BuildingIdBase ≤ id &lt; TreasureIdBase. Side effects: none.</remarks>
        public static bool IsBuilding(long id) => id >= BuildingIdBase && id < TreasureIdBase;

        /// <summary>Whether <paramref name="id"/> names a treasure chest (Q-W3).</summary>
        /// <remarks>Pre: none. Post: true iff TreasureIdBase ≤ id &lt; FieldIdBase. Side effects: none.</remarks>
        public static bool IsTreasure(long id) => id >= TreasureIdBase && id < FieldIdBase;

        private Func<ScatterItem, bool> _isIntactFoliage;
        private Func<ScatterItem, bool> _isIntactGrassCover;
        private float3 _grassProbeDir;

        private bool IsIntactFoliage(ScatterItem item) =>
            IsFoliage(item.Shape) && !_table.IsDestroyed(item.CellKey);

        private bool IsIntactGrassCover(ScatterItem item) =>
            item.Shape == ScatterShape.TallGrass && !_table.IsDestroyed(item.CellKey) &&
            math.distance(_grassProbeDir, item.Direction) * _planet.Radius <= HitRadius(item.Shape, item.SizeM);

        internal bool HasFoliage(float3 direction, float reachM)
        {
            if (InsideDungeon) return false;
            return _scatter.AnyInRadius(direction, reachM, _isIntactFoliage ??= IsIntactFoliage);
        }

        // The scatter kind id gathering uses as the node's source; buildings and chests are not gathering nodes.
        internal bool TryGetGatherSource(long id, out string source)
        {
            source = null;
            if (id < 0 || id >= _scatter.KeyCount || !_scatter.TryGetItem(id, out ScatterItem item)) return false;
            source = _scatter.Kinds[item.KindIndex].Id;
            return true;
        }

        internal void QueryGathering(float3 direction, float reachM, List<GatheringNode> nodes)
        {
            nodes.Clear();
            if (InsideDungeon) return;
            _items.Clear();
            _scatter.Query(direction, reachM, _items);
            foreach (ScatterItem item in _items)
            {
                if (_table.IsDestroyed(item.CellKey) ||
                    math.distance(direction, item.Direction) * _planet.Radius > reachM) continue;
                nodes.Add(new GatheringNode(item.CellKey, _scatter.Kinds[item.KindIndex].Id));
            }
            nodes.Sort((a, b) => a.Id.CompareTo(b.Id));
        }

        /// <summary>Whether intact tall grass or a grassland crop covers a ground direction.</summary>
        /// <remarks>
        /// REQ: docs/design/destructibles.md#碰撞, planet-world.md#作物田.
        /// Pre: direction unit length and finite.
        /// Post: true iff direction is inside an intact tall-grass item's or grassland crop patch's hit-radius footprint;
        ///       does not register objects.
        /// Side effects: caches scatter cells and reuses the query buffer.
        /// </remarks>
        public bool HasGrassCover(float3 direction)
        {
            Contract.Requires(math.all(math.isfinite(direction)) && math.abs(math.lengthsq(direction) - 1f) <= 2e-3f,
                "direction must be finite and unit length");
            if (InsideDungeon)
            {
                return false;
            }

            _grassProbeDir = direction;
            if (_scatter.AnyInRadius(direction, _maxGrassCoverM, _isIntactGrassCover ??= IsIntactGrassCover))
            {
                return true;
            }

            // REQ: planet-world.md#作物田 (Q-W68) — a grassland crop hides like tall grass.
            for (int c = 0; c < _crops.ReachM.Length; c++)
            {
                if (_crops.ReachM[c] < 0f || math.distance(direction, _crops.Anchor[c]) * _planet.Radius > _crops.ReachM[c])
                    continue;
                for (int i = _crops.ClusterStart[c]; i < _crops.ClusterStart[c + 1]; i++)
                {
                    if (_cropBlocks[i] || _table.IsDestroyed(CropIdBase + i)) continue;
                    if (math.distance(direction, _crops.Bodies[i].Direction) * _planet.Radius <= _crops.Bodies[i].RadiusM)
                        return true;
                }
            }

            return false;
        }

        /// <inheritdoc />
        public void Query(float3 worldPoint, float radiusM, List<DestructibleCandidate> into)
        {
            Contract.Requires(into != null && math.all(math.isfinite(worldPoint)), "into non-null, worldPoint finite");
            Contract.Requires(math.isfinite(radiusM) && radiusM >= 0f, "radiusM must be finite and >= 0");
            float3 up = _planet.ToDirection(worldPoint);
            QueryProps(_dungeonProps, worldPoint, up, radiusM, into);
            QueryProps(_settlementProps, worldPoint, up, radiusM, into);
            QueryProps(_walls, worldPoint, up, radiusM, into);
            if (!InsideDungeon) QueryProps(_crops, worldPoint, up, radiusM, into);
            // REQ: ADR-0011 — inside the indoor dungeon nothing of the planet surface stands at these world points.
            if (InsideDungeon)
            {
                return;
            }

            _items.Clear();
            _scatter.Query(up, radiusM, _items);
            foreach (ScatterItem it in _items)
            {
                into.Add(ScatterCandidate(it));
            }

            for (int i = 0; i < _layout.Buildings.Count; i++)
            {
                RunBuilding b = _layout.Buildings[i];
                if (math.distance(up, b.Direction) * _planet.Radius > radiusM + _maxBuildingHitM)
                {
                    continue;
                }

                DestructibleCandidate candidate = BuildingCandidate(i);
                if (math.distance(worldPoint, candidate.Center) <= radiusM + candidate.HitRadiusM)
                {
                    into.Add(candidate);
                }
            }

            for (int i = 0; i < _treasureRegions.Count; i++)
            {
                int r = _treasureRegions[i];
                float3 dir = _plan.Regions[r].Center;
                if (math.distance(up, dir) * _planet.Radius <= radiusM + TreasureHitRadiusM)
                {
                    into.Add(TreasureCandidate(r));
                }
            }

            for (int i = 0; i < _field.Count; i++)
            {
                var item = _field[i];
                if (math.distance(item.Center, worldPoint) <= radiusM + item.Radius && !_table.IsDestroyed(FieldIdBase + i))
                    into.Add(FieldCandidate(i));
            }
        }

        /// <summary>The candidate Query would report for <paramref name="id"/>, if that object exists in this run.</summary>
        /// <remarks>
        /// Pre: none. Post: true iff id belongs to a generated building, scatter item, chest, field object or dungeon prop (destroyed ones included);
        ///      the candidate equals Query's for that id. Side effects: may cache the scatter cell.
        /// </remarks>
        public bool TryGet(long id, out DestructibleCandidate candidate)
        {
            if (IsCrop(id) || IsWall(id) || IsSettlementProp(id) || IsDungeonProp(id))
            {
                PropGroup group = IsCrop(id) ? _crops : IsWall(id) ? _walls : IsSettlementProp(id) ? _settlementProps : _dungeonProps;
                long i = id - group.IdBase;
                bool ok = i < group.Bodies.Count && Solid(group, (int)i);
                candidate = ok ? PropCandidate(group, (int)i) : default;
                return ok;
            }

            if (id >= FieldIdBase)
            {
                long i = id - FieldIdBase;
                candidate = i < _field.Count ? FieldCandidate((int)i) : default;
                return i < _field.Count;
            }
            if (IsTreasure(id))
            {
                int region = (int)(id - TreasureIdBase);
                bool ok = _treasureRegions.Contains(region);
                candidate = ok ? TreasureCandidate(region) : default;
                return ok;
            }

            if (IsBuilding(id))
            {
                long index = id - BuildingIdBase;
                bool ok = index < _layout.Buildings.Count;
                candidate = ok ? BuildingCandidate((int)index) : default;
                return ok;
            }

            if (id >= 0 && id < _scatter.KeyCount &&
                _scatter.TryGetItem(id, out ScatterItem it))
            {
                candidate = ScatterCandidate(it);
                return true;
            }

            candidate = default;
            return false;
        }

        private DestructibleCandidate ScatterCandidate(in ScatterItem it) =>
            new DestructibleCandidate(it.CellKey, _planet.ToWorld(it.Direction, it.AltitudeM + HitHeight(it.Shape, it.SizeM)),
                HitRadius(it.Shape, it.SizeM), _kindComposition[it.KindIndex], it.VolumeL,
                _kindMineral[it.KindIndex], GemElementOf(it));

        // Null without a plan (headless tests): the geode's jewel then follows its crystal substance as before P3-27.
        private Element? GemElementOf(in ScatterItem it) =>
            it.KindIndex == _geodeKind && _plan != null
                ? MineralGems.ElementFor(_plan.Seed, it.CellKey, _plan.Elements)
                : (Element?)null;

        private DestructibleCandidate TreasureCandidate(int region)
        {
            float3 dir = _plan.Regions[region].Center;
            return new DestructibleCandidate(TreasureIdBase + region,
                _planet.ToWorld(dir, _groundAltitude(dir) + 0.6f),
                TreasureHitRadiusM, _env.Building(BuildingMaterial.House), TreasureVolumeL);
        }

        private DestructibleCandidate BuildingCandidate(int i)
        {
            RunBuilding b = _layout.Buildings[i];
            RunSettlement s = _layout.Settlements[b.Settlement];
            float baseAlt = s.Domain == SettlementDomain.SkyIsland ? s.AltitudeM : _groundAltitude(b.Direction);
            float storeyH = b.Storeys * StoreyM;
            long volumeL = (long)math.round(b.WidthM * b.DepthM * storeyH * 1000f);
            return new DestructibleCandidate(BuildingIdBase + i,
                _planet.ToWorld(b.Direction, baseAlt + storeyH * 0.5f),
                BuildingHitRadius(b), _env.Building(MaterialOf(i)), (int)math.min(volumeL, int.MaxValue));
        }

        /// <summary>Whether a body of radius <paramref name="clearanceM"/> at <paramref name="direction"/> overlaps an intact building, tree, shrub, cane clump, rock or crystal.</summary>
        /// <remarks>
        /// REQ: destructibles.md#碰撞 — whole trees/shrubs/rocks block creatures (trunk/body radius), destroyed ones and
        /// grass do not.
        /// Pre: direction finite and non-zero; clearanceM finite and ≥ 0.
        /// Post: deterministic for a given input and destroyed set. Side effects: caches scatter cells.
        /// </remarks>
        public bool IsBlocked(float3 direction, float clearanceM)
        {
            if (_clearance.IsInsideBuilding(direction, clearanceM))
            {
                return true;
            }

            float3 up = math.normalize(direction);
            if (IsBlockedByProps(_dungeonProps, up, clearanceM, false) ||
                IsBlockedByProps(_settlementProps, up, clearanceM, false) ||
                IsBlockedByProps(_walls, up, clearanceM, false) || IsBlockedByOrchard(up, clearanceM))
            {
                return true;
            }

            float invRadius = 1f / _planet.Radius;
            if (_fieldGrid.Count > 0)
            {
                float cellScale = _planet.Radius / FieldGridCellM;
                float searchR = (clearanceM + _fieldMaxRadiusM) * invRadius + 1e-5f;
                int3 lo = (int3)math.floor((up - searchR) * cellScale);
                int3 hi = (int3)math.floor((up + searchR) * cellScale);
                for (int z = lo.z; z <= hi.z; z++)
                {
                    for (int y = lo.y; y <= hi.y; y++)
                    {
                        for (int x = lo.x; x <= hi.x; x++)
                        {
                            if (!_fieldGrid.TryGetValue(new int3(x, y, z), out List<int> bucket))
                            {
                                continue;
                            }

                            for (int b = 0; b < bucket.Count; b++)
                            {
                                int i = bucket[b];
                                var item = _field[i];
                                float r = (clearanceM + item.Radius) * invRadius;
                                if (math.distancesq(up, item.Direction) <= r * r &&
                                    !_table.IsDestroyed(FieldIdBase + i))
                                {
                                    return true;
                                }
                            }
                        }
                    }
                }
            }

            if (_scatter.IsBlocked(up, clearanceM, _isTableDestroyed))
            {
                return true;
            }

            float treasureR = (TreasureHitRadiusM + clearanceM) * invRadius;
            float treasureRSq = treasureR * treasureR;
            for (int i = 0; i < _treasureRegions.Count; i++)
            {
                int r = _treasureRegions[i];
                if (math.distancesq(up, _plan.Regions[r].Center) <= treasureRSq &&
                    !_table.IsDestroyed(TreasureIdBase + r))
                {
                    return true;
                }
            }

            return false;
        }

        private bool IsBlockedByOrchard(float3 up, float clearanceM)
        {
            if (InsideDungeon) return false;
            float invRadius = 1f / _planet.Radius;
            for (int c = 0; c < _crops.ReachM.Length; c++)
            {
                if (_crops.ReachM[c] < 0f)
                    continue;
                float bound = (_crops.ReachM[c] + clearanceM) * invRadius;
                if (math.distancesq(up, _crops.Anchor[c]) > bound * bound)
                    continue;
                for (int i = _crops.ClusterStart[c]; i < _crops.ClusterStart[c + 1]; i++)
                {
                    if (_cropBlocks[i])
                    {
                        float r = (_crops.Bodies[i].RadiusM + clearanceM) * invRadius;
                        if (math.distancesq(up, _crops.Bodies[i].Direction) <= r * r &&
                            !_table.IsDestroyed(CropIdBase + i)) return true;
                    }
                }
            }

            return false;
        }

        /// <summary>UI copy key naming what <paramref name="candidate"/> is (target HUD line).</summary>
        /// <remarks>
        /// Pre: candidate came from this instance's Query.
        /// Post: ui.object.building, ui.object.&lt;species id&gt; for scatter, or the field object category.
        /// Side effects: caches scatter cells; allocates nothing beyond Query's own caching.
        /// </remarks>
        public string NameKey(in DestructibleCandidate candidate)
        {
            if (IsCrop(candidate.Id))
            {
                return _crops.Bodies[(int)(candidate.Id - CropIdBase)].NameKey;
            }

            if (IsWall(candidate.Id))
            {
                return _walls.Bodies[(int)(candidate.Id - WallIdBase)].NameKey;
            }

            if (IsSettlementProp(candidate.Id))
            {
                return _settlementProps.Bodies[(int)(candidate.Id - SettlementPropIdBase)].NameKey;
            }

            if (IsDungeonProp(candidate.Id))
            {
                return _dungeonProps.Bodies[(int)(candidate.Id - DungeonPropIdBase)].NameKey;
            }

            if (candidate.Id >= FieldIdBase)
            {
                var item = _field[(int)(candidate.Id - FieldIdBase)];
                return item.Animal ? "ui.object.fauna" : item.Form <= FieldForm.Hoist ? "ui.object.machine" : "ui.object.vehicle";
            }
            if (IsBuilding(candidate.Id) || IsTreasure(candidate.Id))
            {
                return "ui.object.building";
            }

            _items.Clear();
            _scatter.Query(_planet.ToDirection(candidate.Center), 1f, _items);
            foreach (ScatterItem it in _items)
            {
                if (it.CellKey == candidate.Id)
                {
                    return _kindNameKey[it.KindIndex];
                }
            }

            Contract.Requires(false, "candidate " + candidate.Id + " is not a scatter item of this run");
            return "ui.object.tree";
        }

        /// <summary>Whether a hit can knock object <paramref name="id"/> loose before it is destroyed.</summary>
        /// <remarks>
        /// Grass is rooted and has no body to roll: it only bends until it is destroyed (and has no collider to wake).
        /// Pre: none. Post: field objects and non-blocking scatter cannot be shoved; dungeon and settlement props can. Side effects: may cache the scatter cell.
        /// </remarks>
        public bool CanBeShoved(long id) =>
            IsDungeonProp(id) || IsSettlementProp(id) || id < FieldIdBase && (id < 0 || id >= _scatter.KeyCount || !_scatter.TryGetItem(id, out ScatterItem it) || it.Blocks);

        /// <summary>Applies a destruction to generation-side state: a destroyed building stops blocking.</summary>
        /// <remarks>
        /// Pre: id was reported destroyed by the encounter. Post: IsBlocked ignores it (scatter reads the table directly).
        /// Side effects: mutates the layout clearance index.
        /// </remarks>
        public void OnDestroyed(long id)
        {
            if (IsBuilding(id))
            {
                _clearance.RemoveBuilding((int)(id - BuildingIdBase));
            }
        }

        private BuildingMaterial MaterialOf(int index)
        {
            RunBuilding b = _layout.Buildings[index];
            // REQ: destructibles.md#建築的組成 — a factory's mix follows its era; a ruined one is the late mix.
            if (b.Kind == BuildingKind.Factory)
            {
                bool ruined = _layout.Settlements[b.Settlement].Kind == SettlementKind.Ruins;
                bool early = _era == ArchEra.Primal || _era == ArchEra.Agrarian || _era == ArchEra.Mercantile;
                return !ruined && early ? BuildingMaterial.FactoryEarly : BuildingMaterial.Factory;
            }

            if (_layout.Settlements[b.Settlement].Kind == SettlementKind.Ruins)
            {
                return BuildingMaterial.RuinWall;
            }

            return b.Kind switch
            {
                BuildingKind.Tent => BuildingMaterial.Tent,
                BuildingKind.House => BuildingMaterial.House,
                BuildingKind.Hall => BuildingMaterial.Hall,
                BuildingKind.Tower => BuildingMaterial.Tower,
                _ => BuildingMaterial.Pillar,
            };
        }

        private static float BuildingHitRadius(RunBuilding b) => 0.5f * math.max(b.WidthM, b.DepthM);

        // Hit spheres follow ScatterField's placeholder silhouettes: a tree is hit through its crown as well as its trunk.
        private static float HitRadius(ScatterShape shape, float size) => shape switch
        {
            ScatterShape.Tree => size * 0.3f,
            ScatterShape.Rock => size * 0.45f,
            ScatterShape.Shrub => size * 0.45f,
            ScatterShape.Bamboo => size * 0.3f,
            ScatterShape.TallGrass => size * 0.35f,
            ScatterShape.Log => size * 0.4f,
            ScatterShape.Mushroom => size * 0.3f,
            ScatterShape.OreVein => size * 0.42f,
            ScatterShape.Fern => size * 0.4f,
            ScatterShape.Flowers => size * 0.45f,
            _ => size * 0.25f,
        };

        // Living plants a creature can forage in (Food gathering); deadwood, cacti and mushrooms are not foliage.
        private static bool IsFoliage(ScatterShape shape) =>
            shape == ScatterShape.Tree || shape == ScatterShape.Shrub || shape == ScatterShape.Bamboo ||
            shape == ScatterShape.TallGrass || shape == ScatterShape.Fern || shape == ScatterShape.Reed ||
            shape == ScatterShape.Flowers;

        private static float HitHeight(ScatterShape shape, float size) => shape switch
        {
            ScatterShape.Tree => size * 0.5f,
            ScatterShape.Rock => size * 0.25f,
            ScatterShape.Shrub => size * 0.35f,
            ScatterShape.TallGrass => size * 0.4f,
            ScatterShape.Log => size * 0.12f,
            ScatterShape.OreVein => size * 0.3f,
            ScatterShape.Fern => size * 0.2f,
            ScatterShape.Flowers => size * 0.12f,
            _ => size * 0.5f,
        };
    }
}
