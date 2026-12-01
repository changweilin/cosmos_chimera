using System.Collections.Generic;
using Unity.Mathematics;

namespace Cosmimera.WorldGen
{
    /// <summary>Road class; decides width and whether the road is part of the main route.</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum RoadClass
    {
        /// <summary>Main road along RunPlan.MainRoute (landing → boss).</summary>
        Main = 0,
        /// <summary>Branch trail connecting an off-route region to the network.</summary>
        Trail = 1,
        /// <summary>Extra trail between Gabriel neighbours that closes a cycle of ≤ 4 roads (vehicle loop routes).</summary>
        Loop = 2,
    }

    /// <summary>Settlement kind; decides which building kinds it holds.</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum SettlementKind
    {
        /// <summary>Tribe starting town (部落; Asteroid+).</summary>
        Tribe = 0,
        /// <summary>Small starting town (小鎮; Moon / Dwarf Planet+).</summary>
        Town = 1,
        /// <summary>City starting town (都市; Planet+).</summary>
        City = 2,
        /// <summary>City-state starting town (城邦; Supergiant).</summary>
        CityState = 3,
        /// <summary>Inhabited cluster on a main-route region (村落).</summary>
        Village = 4,
        /// <summary>Abandoned cluster on an off-route region (聚落遺跡).</summary>
        Ruins = 5,
        /// <summary>Pillar ring around the boss spawn (BOSS 巢穴).</summary>
        Lair = 6,
        /// <summary>Smaller island settlement across water (島嶼聚落; Planet+).</summary>
        IslandSettlement = 7,
        /// <summary>Smaller tribe perched on a sky island below stratosphere (空島部落; Planet+).</summary>
        SkyTribe = 8,
        /// <summary>Smaller underwater settlement anchored on deep seabed (深海城市; Planet+).</summary>
        DeepSeaCity = 9,
    }

    /// <summary>Vertical or aquatic domain of a settlement, governing traversal and return rules.</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum SettlementDomain
    {
        /// <summary>Mainland surface terrain (starting towns always use this domain).</summary>
        Land = 0,
        /// <summary>Sea-separated island terrain reachable across water via Swim or Dive.</summary>
        Island = 1,
        /// <summary>Floating sky island at or below stratosphere height (1.0 R), reachable via Fly or Levitate.</summary>
        SkyIsland = 2,
        /// <summary>Deep-sea floor (> 1 m depth), reachable via Dive.</summary>
        DeepSea = 3,
    }

    /// <summary>Building kind (rule-layer footprint only; art is chosen by the presentation layer).</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum BuildingKind
    {
        /// <summary>Small one-storey tent.</summary>
        Tent = 0,
        /// <summary>Dwelling.</summary>
        House = 1,
        /// <summary>Large communal hall.</summary>
        Hall = 2,
        /// <summary>Narrow multi-storey tower.</summary>
        Tower = 3,
        /// <summary>Free-standing pillar.</summary>
        Pillar = 4,
        /// <summary>Factory (settlement-structures.md#工廠): one per City / CityState, 30 % of Ruins; 20 × 14 m, 2 storeys.</summary>
        Factory = 5,
    }

    /// <summary>Kind of settlement wall (settlement-structures.md#城牆); decides thickness and the drawn look.</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum WallKind
    {
        /// <summary>City-state stone wall, 1.5 m thick.</summary>
        Stone = 0,
        /// <summary>Town palisade, 0.4 m thick.</summary>
        Palisade = 1,
        /// <summary>Village hedge fence, 0.2 m thick.</summary>
        Hedge = 2,
        /// <summary>Broken stone wall of a ruin, 1.5 m thick, with gaps and uneven heights.</summary>
        Ruin = 3,
    }

    /// <summary>One straight wall segment between two ring vertices; blocks and breaks on its own.</summary>
    /// <remarks>Pre: produced by SettlementPlanner. Post: immutable. Side effects: none.</remarks>
    public readonly struct RunWall
    {
        internal RunWall(int settlement, WallKind kind, float3 a, float3 b, float heightM, float thicknessM)
        {
            Settlement = settlement;
            Kind = kind;
            A = a;
            B = b;
            HeightM = heightM;
            ThicknessM = thicknessM;
        }

        /// <summary>Index of the walled settlement in RunLayout.Settlements.</summary>
        /// <remarks>Pre: none. Post: valid index. Side effects: none.</remarks>
        public int Settlement { get; }

        /// <summary>Wall kind.</summary>
        /// <remarks>Pre: none. Post: defined. Side effects: none.</remarks>
        public WallKind Kind { get; }

        /// <summary>Segment start (unit direction), on the settlement's wall ring.</summary>
        /// <remarks>Pre: none. Post: unit length. Side effects: none.</remarks>
        public float3 A { get; }

        /// <summary>Segment end (unit direction), on the ring, counter-clockwise from A seen from outside the planet.</summary>
        /// <remarks>Pre: none. Post: unit length; A != B. Side effects: none.</remarks>
        public float3 B { get; }

        /// <summary>Height above the ground (m), a multiple of 0.01 m.</summary>
        /// <remarks>Pre: none. Post: Stone 3–10, Palisade 3–4.5, Hedge 3, Ruin ≥ 0.9. Side effects: none.</remarks>
        public float HeightM { get; }

        /// <summary>Thickness (m) across the ring.</summary>
        /// <remarks>Pre: none. Post: Stone/Ruin 1.5, Palisade 0.4, Hedge 0.2. Side effects: none.</remarks>
        public float ThicknessM { get; }
    }

    /// <summary>A gate: where a road crosses a settlement wall the ring is left open (or, with no road at the ring, toward the nearest one).</summary>
    /// <remarks>Pre: produced by SettlementPlanner. Post: immutable. Side effects: none.</remarks>
    public readonly struct RunGate
    {
        internal RunGate(int settlement, float3 direction, float3 along, float widthM)
        {
            Settlement = settlement;
            Direction = direction;
            Along = along;
            WidthM = widthM;
        }

        /// <summary>Index of the walled settlement in RunLayout.Settlements.</summary>
        /// <remarks>Pre: none. Post: valid index. Side effects: none.</remarks>
        public int Settlement { get; }

        /// <summary>Centre of the opening (unit direction), on the ring.</summary>
        /// <remarks>Pre: none. Post: unit length. Side effects: none.</remarks>
        public float3 Direction { get; }

        /// <summary>Unit tangent along the ring at Direction (the opening runs across the road).</summary>
        /// <remarks>Pre: none. Post: unit length; ⟂ Direction. Side effects: none.</remarks>
        public float3 Along { get; }

        /// <summary>Clear width of the opening along the ring (m); no wall segment reaches into it.</summary>
        /// <remarks>Pre: none. Post: ≥ road width + 3 m. Side effects: none.</remarks>
        public float WidthM { get; }
    }

    /// <summary>One road: a polyline on the unit sphere between two region sites.</summary>
    /// <remarks>Pre: produced by SettlementPlanner. Post: immutable. Side effects: none.</remarks>
    public sealed class RunRoad
    {
        internal RunRoad(RoadClass roadClass, int fromRegion, int toRegion, float widthM, float3[] points, bool[] bridge)
        {
            Class = roadClass;
            FromRegion = fromRegion;
            ToRegion = toRegion;
            WidthM = widthM;
            Points = points;
            Bridge = bridge;
        }

        /// <summary>Road class.</summary>
        /// <remarks>Pre: none. Post: defined. Side effects: none.</remarks>
        public RoadClass Class { get; }

        /// <summary>Region the road starts at (nearer the landing in graph hops).</summary>
        /// <remarks>Pre: none. Post: valid region index. Side effects: none.</remarks>
        public int FromRegion { get; }

        /// <summary>Region the road ends at; a Gabriel neighbor of FromRegion.</summary>
        /// <remarks>Pre: none. Post: valid region index != FromRegion. Side effects: none.</remarks>
        public int ToRegion { get; }

        /// <summary>Paved width in metres.</summary>
        /// <remarks>Pre: none. Post: > 0. Side effects: none.</remarks>
        public float WidthM { get; }

        /// <summary>Polyline vertices (unit directions); first = FromRegion site, last = ToRegion site.</summary>
        /// <remarks>Pre: none. Post: >= 2 entries, unit length, consecutive ≤ ~8 m apart at the plan's radius. Side effects: none.</remarks>
        public IReadOnlyList<float3> Points { get; }

        /// <summary>Per vertex: true where the vertex is over sea (the presentation draws a bridge or pier).</summary>
        /// <remarks>Pre: none. Post: Count == Points.Count. Side effects: none.</remarks>
        public IReadOnlyList<bool> Bridge { get; }
    }

    /// <summary>One building footprint.</summary>
    /// <remarks>Pre: produced by SettlementPlanner. Post: immutable. Side effects: none.</remarks>
    public readonly struct RunBuilding
    {
        internal RunBuilding(int settlement, BuildingKind kind, float3 direction, float3 facing, float widthM, float depthM,
            int storeys)
        {
            Settlement = settlement;
            Kind = kind;
            Direction = direction;
            Facing = facing;
            WidthM = widthM;
            DepthM = depthM;
            Storeys = storeys;
        }

        /// <summary>Index of the owning settlement in RunLayout.Settlements.</summary>
        /// <remarks>Pre: none. Post: valid index. Side effects: none.</remarks>
        public int Settlement { get; }

        /// <summary>Building kind.</summary>
        /// <remarks>Pre: none. Post: defined. Side effects: none.</remarks>
        public BuildingKind Kind { get; }

        /// <summary>Footprint centre (unit direction).</summary>
        /// <remarks>Pre: none. Post: unit length. Side effects: none.</remarks>
        public float3 Direction { get; }

        /// <summary>Unit tangent the entrance faces (toward the road, or the lair centre for pillars).</summary>
        /// <remarks>Pre: none. Post: unit length; |dot(Facing, Direction)| &lt; 1e-3. Side effects: none.</remarks>
        public float3 Facing { get; }

        /// <summary>Footprint width across Facing (m).</summary>
        /// <remarks>Pre: none. Post: > 0. Side effects: none.</remarks>
        public float WidthM { get; }

        /// <summary>Footprint depth along Facing (m).</summary>
        /// <remarks>Pre: none. Post: > 0. Side effects: none.</remarks>
        public float DepthM { get; }

        /// <summary>Number of storeys.</summary>
        /// <remarks>Pre: none. Post: >= 1. Side effects: none.</remarks>
        public int Storeys { get; }
    }

    /// <summary>A cluster of buildings belonging to one region.</summary>
    /// <remarks>Pre: produced by SettlementPlanner. Post: immutable. Side effects: none.</remarks>
    public sealed class RunSettlement
    {
        internal RunSettlement(
            int index,
            int region,
            SettlementKind kind,
            float3 center,
            int firstBuilding,
            int buildingCount,
            SettlementDomain domain = SettlementDomain.Land,
            float altitudeM = 0f)
        {
            Index = index;
            Region = region;
            Kind = kind;
            Center = center;
            FirstBuilding = firstBuilding;
            BuildingCount = buildingCount;
            Domain = domain;
            AltitudeM = altitudeM;
        }

        /// <summary>Index in RunLayout.Settlements.</summary>
        /// <remarks>Pre: none. Post: >= 0. Side effects: none.</remarks>
        public int Index { get; }

        /// <summary>Region the settlement serves.</summary>
        /// <remarks>Pre: none. Post: valid region index. Side effects: none.</remarks>
        public int Region { get; }

        /// <summary>Settlement kind.</summary>
        /// <remarks>Pre: none. Post: defined. Side effects: none.</remarks>
        public SettlementKind Kind { get; }

        /// <summary>Anchor point (unit direction) the buildings are laid out around.</summary>
        /// <remarks>Pre: none. Post: unit length. Side effects: none.</remarks>
        public float3 Center { get; }

        /// <summary>First index of this settlement's buildings in RunLayout.Buildings.</summary>
        /// <remarks>Pre: none. Post: >= 0. Side effects: none.</remarks>
        public int FirstBuilding { get; }

        /// <summary>Number of buildings (lots on sea are dropped for surface settlements, so it may be 0).</summary>
        /// <remarks>Pre: none. Post: >= 0; Buildings[FirstBuilding .. +BuildingCount) belong here. Side effects: none.</remarks>
        public int BuildingCount { get; }

        /// <summary>Vertical/aquatic domain where this settlement exists.</summary>
        /// <remarks>Pre: none. Post: defined <see cref="SettlementDomain"/>; index 0 starting town is always Land. Side effects: none.</remarks>
        public SettlementDomain Domain { get; }

        /// <summary>Settlement vertical datum offset in meters (> 0 for SkyIsland deck, &lt; 0 nominal depth for DeepSea, 0 for ground).</summary>
        /// <remarks>Pre: none. Post: finite float in meters. Side effects: none.</remarks>
        public float AltitudeM { get; }
    }

    /// <summary>Roads and settlements of one planet run, generated from a RunPlan.</summary>
    /// <remarks>
    /// Pre: produced by <see cref="SettlementPlanner.Generate"/>. Post: immutable; same inputs → same layout.
    /// Side effects: none.
    /// </remarks>
    public sealed class RunLayout
    {
        internal RunLayout(RunRoad[] roads, RunSettlement[] settlements, RunBuilding[] buildings, RunWall[] walls = null,
            RunGate[] gates = null, RunCropField[] cropFields = null)
        {
            Roads = roads;
            Settlements = settlements;
            Buildings = buildings;
            Walls = walls ?? System.Array.Empty<RunWall>();
            Gates = gates ?? System.Array.Empty<RunGate>();
            CropFields = cropFields ?? System.Array.Empty<RunCropField>();
        }

        /// <summary>Main roads in route order, then trails in ascending ToRegion order, then loop roads.</summary>
        /// <remarks>
        /// Pre: none. Post: the non-Loop roads (Count − loops == regions − 1) form a spanning tree of the region graph;
        /// 0–2 Loop roads follow, each closing a cycle of ≤ 4 roads. Side effects: none.
        /// </remarks>
        public IReadOnlyList<RunRoad> Roads { get; }

        /// <summary>Settlements: starting town, villages in route order, lair, then ruins in region order.</summary>
        /// <remarks>Pre: none. Post: Settlements[i].Index == i. Side effects: none.</remarks>
        public IReadOnlyList<RunSettlement> Settlements { get; }

        /// <summary>All building footprints, grouped by settlement in settlement order.</summary>
        /// <remarks>Pre: none. Post: every entry's Settlement is valid. Side effects: none.</remarks>
        public IReadOnlyList<RunBuilding> Buildings { get; }

        /// <summary>Wall segments of the walled settlements (CityState, Town, Village, Ruins on land), in settlement order, ring order within one.</summary>
        /// <remarks>
        /// Pre: none. Post: every entry's Settlement is valid; segments of one settlement lie on one ring enclosing all
        ///      its buildings and never reach into one of its Gates. Side effects: none.
        /// </remarks>
        public IReadOnlyList<RunWall> Walls { get; }

        /// <summary>Gates in settlement order, ring order within one: one per road crossing of a ring (overlapping ones merged).</summary>
        /// <remarks>
        /// Pre: none. Post: every entry's Settlement is valid; every walled settlement except Ruins has at least one (a ring
        ///      no road reaches gets one facing the nearest road, Q-W63). Side effects: none.
        /// </remarks>
        public IReadOnlyList<RunGate> Gates { get; }

        /// <summary>Crop fields: each inhabited land settlement's in settlement order, then the wild ones (P3-21).</summary>
        /// <remarks>
        /// Pre: none. Post: every field lies on land outside its settlement's wall ring, clear of every road, building and
        ///      other field. Side effects: none.
        /// </remarks>
        public IReadOnlyList<RunCropField> CropFields { get; }
    }
}
