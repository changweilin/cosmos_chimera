using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Planet;
using Unity.Mathematics;

namespace Cosmimera.WorldGen
{
    /// <summary>The four main-story Black Hole Party strongholds with ADR-0011 independent indoor scenes (P3-41).</summary>
    /// <remarks>
    /// REQ: docs/story/world_maps/WORLD_MAP_ATLAS.md, docs/story/world_maps/regions/region_01_north_polar_and_fjord.md,
    ///      docs/story/world_maps/regions/region_02_temperate_highland_and_wind.md,
    ///      docs/story/world_maps/regions/region_03_equatorial_rift_and_port.md.
    /// Pre: none. Post: stable enum values 0..3. Side effects: none.
    /// </remarks>
    public enum BlackHoleStrongholdKind
    {
        /// <summary>[X] 靜默轉播窖前哨分窖 near #2 (anchor index 1, terrain "cave", Baiye Cang battle 1).</summary>
        SilentRelayCellar = 0,

        /// <summary>[X] 千鈞壓印場 outskirts of #3 (anchor index 2, terrain "laboratory", Barba Ngu battle 3).</summary>
        ThousandTonPressYard = 1,

        /// <summary>[X] 墨潮封存庫 library side door of #3 (anchor index 2, terrain "laboratory", Evelyn Kovacs battle 4).</summary>
        InkTideArchiveVault = 2,

        /// <summary>[X] 赤焰號角堡 outskirts of #7 (anchor index 6, terrain "tower", Sara Moretti battle 5).</summary>
        CrimsonHornBastion = 3,
    }

    /// <summary>Deterministic 1x3 room-grid specification for a Black Hole stronghold interior (ADR-0011).</summary>
    /// <remarks>
    /// Pre: produced by <see cref="StoryStrongholdsPlanner.BuildStrongholdLayout"/>.
    /// Post: immutable; Layout holds 3 connected rooms (Entry -> Guard -> Boss).
    /// Side effects: none.
    /// </remarks>
    public sealed class BlackHoleStrongholdSpec
    {
        internal BlackHoleStrongholdSpec(
            BlackHoleStrongholdKind kind,
            int anchorSettlementIndex,
            string terrainId,
            RoomDungeon layout)
        {
            Kind = kind;
            AnchorSettlementIndex = anchorSettlementIndex;
            TerrainId = terrainId;
            Layout = layout;
        }

        /// <summary>Stronghold identifier.</summary>
        /// <remarks>Pre: none. Post: defined <see cref="BlackHoleStrongholdKind"/>. Side effects: none.</remarks>
        public BlackHoleStrongholdKind Kind { get; }

        /// <summary>Zero-based Mother Planet settlement index anchoring this stronghold portal (0..8).</summary>
        /// <remarks>Pre: none. Post: 1, 2, or 6. Side effects: none.</remarks>
        public int AnchorSettlementIndex { get; }

        /// <summary>Dungeon visual/dressing terrain id ("cave", "laboratory", or "tower").</summary>
        /// <remarks>Pre: none. Post: non-empty canonical terrain id. Side effects: none.</remarks>
        public string TerrainId { get; }

        /// <summary>Underlying 1x3 linear room grid compatible with <see cref="RoomDungeonGeometry.Build"/>.</summary>
        /// <remarks>Pre: none. Post: non-null; 3 connected rooms. Side effects: none.</remarks>
        public RoomDungeon Layout { get; }

        /// <summary>Room index of the arrival/exit chamber.</summary>
        /// <remarks>Pre: none. Post: == 0. Side effects: none.</remarks>
        public int EntryRoomIndex => 0;

        /// <summary>Room index of the mid-corridor guard chamber.</summary>
        /// <remarks>Pre: none. Post: == 1. Side effects: none.</remarks>
        public int GuardRoomIndex => 1;

        /// <summary>Room index of the leader boss chamber.</summary>
        /// <remarks>Pre: none. Post: == 2. Side effects: none.</remarks>
        public int BossRoomIndex => 2;
    }

    /// <summary>Surface entrance portal placement for a Black Hole stronghold on the Mother Planet.</summary>
    /// <remarks>
    /// Pre: produced by <see cref="StoryStrongholdsPlanner.PlanMotherPlanet"/>.
    /// Post: immutable; PortalDirection and PortalFacing are orthonormal unit vectors.
    /// Side effects: none.
    /// </remarks>
    public readonly struct StoryStrongholdPortalSite
    {
        internal StoryStrongholdPortalSite(
            BlackHoleStrongholdKind kind,
            int anchorSettlementIndex,
            float3 portalDirection,
            float3 portalFacing,
            float footprintRadiusM)
        {
            Kind = kind;
            AnchorSettlementIndex = anchorSettlementIndex;
            PortalDirection = portalDirection;
            PortalFacing = portalFacing;
            FootprintRadiusM = footprintRadiusM;
        }

        /// <summary>Stronghold kind.</summary>
        /// <remarks>Pre: none. Post: defined <see cref="BlackHoleStrongholdKind"/>. Side effects: none.</remarks>
        public BlackHoleStrongholdKind Kind { get; }

        /// <summary>Zero-based settlement index (0..8) that anchors this portal.</summary>
        /// <remarks>Pre: none. Post: 1, 2, or 6. Side effects: none.</remarks>
        public int AnchorSettlementIndex { get; }

        /// <summary>Unit sphere direction of the portal entrance.</summary>
        /// <remarks>Pre: none. Post: unit length. Side effects: none.</remarks>
        public float3 PortalDirection { get; }

        /// <summary>Unit tangent direction the portal faces.</summary>
        /// <remarks>Pre: none. Post: unit length and orthogonal to <see cref="PortalDirection"/>. Side effects: none.</remarks>
        public float3 PortalFacing { get; }

        /// <summary>Surface clearance radius (m) occupied by the portal structure.</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public float FootprintRadiusM { get; }
    }

    /// <summary>Placement descriptor for #3's Bronze Star-Charter Plaza (青銅星憲廣場).</summary>
    /// <remarks>
    /// Pre: produced by <see cref="StoryStrongholdsPlanner.PlanMotherPlanet"/>.
    /// Post: immutable; ThreeOathBeaconDirections holds 3 unit directions 120 deg apart at 5.2 m from center.
    /// Side effects: none.
    /// </remarks>
    public readonly struct BronzeCharterPlazaSite
    {
        internal BronzeCharterPlazaSite(
            int settlementIndex,
            float3 centerDirection,
            float3 facing,
            float plazaRadiusM,
            float astrolabeRadiusM,
            float3[] threeOathBeaconDirections)
        {
            SettlementIndex = settlementIndex;
            CenterDirection = centerDirection;
            Facing = facing;
            PlazaRadiusM = plazaRadiusM;
            AstrolabeRadiusM = astrolabeRadiusM;
            ThreeOathBeaconDirections = Array.AsReadOnly(threeOathBeaconDirections);
        }

        /// <summary>Mother Planet settlement index of #3 Andes Highland Ancient Capital.</summary>
        /// <remarks>Pre: none. Post: == 2. Side effects: none.</remarks>
        public int SettlementIndex { get; }

        /// <summary>Unit sphere direction at the center of the plaza.</summary>
        /// <remarks>Pre: none. Post: unit length. Side effects: none.</remarks>
        public float3 CenterDirection { get; }

        /// <summary>Unit tangent facing direction of the plaza monument.</summary>
        /// <remarks>Pre: none. Post: unit length and orthogonal to <see cref="CenterDirection"/>. Side effects: none.</remarks>
        public float3 Facing { get; }

        /// <summary>Radius (m) of the bronze plaza floor dais.</summary>
        /// <remarks>Pre: none. Post: == 11.0f. Side effects: none.</remarks>
        public float PlazaRadiusM { get; }

        /// <summary>Radius (m) of the sky astrolabe ring awakened after the Ch.07 finale.</summary>
        /// <remarks>Pre: none. Post: == 7.5f. Side effects: none.</remarks>
        public float AstrolabeRadiusM { get; }

        /// <summary>Three unit sphere directions for the Star-Sail Three Oaths bronze beacons.</summary>
        /// <remarks>Pre: none. Post: Count == 3; each unit length. Side effects: none.</remarks>
        public IReadOnlyList<float3> ThreeOathBeaconDirections { get; }
    }

    /// <summary>Category of narrative prop placed inside each of the 9 Mother Planet settlements.</summary>
    /// <remarks>Pre: none. Post: stable values 0..1. Side effects: none.</remarks>
    public enum SettlementStoryPropKind
    {
        /// <summary>[!] Black Hole Party blockade / surveillance / checkpoint fixture.</summary>
        BlockadeProp = 0,

        /// <summary>[?] Civilian resistance hidden point / secret mark / refuge.</summary>
        CivilHiddenPoint = 1,
    }

    /// <summary>Placement descriptor for one settlement blockade prop or civil hidden point (P3-41).</summary>
    /// <remarks>
    /// Pre: produced by <see cref="StoryStrongholdsPlanner.PlanMotherPlanet"/>.
    /// Post: immutable; Direction and Facing are orthonormal unit vectors.
    /// Side effects: none.
    /// </remarks>
    public readonly struct SettlementStoryPropSite
    {
        internal SettlementStoryPropSite(
            int settlementIndex,
            SettlementStoryPropKind kind,
            string propId,
            float3 direction,
            float3 facing,
            float footprintRadiusM)
        {
            SettlementIndex = settlementIndex;
            Kind = kind;
            PropId = propId;
            Direction = direction;
            Facing = facing;
            FootprintRadiusM = footprintRadiusM;
        }

        /// <summary>Zero-based Mother Planet settlement index (0..8).</summary>
        /// <remarks>Pre: none. Post: in 0..8. Side effects: none.</remarks>
        public int SettlementIndex { get; }

        /// <summary>Whether this site is a Black Hole blockade prop or civil hidden point.</summary>
        /// <remarks>Pre: none. Post: defined <see cref="SettlementStoryPropKind"/>. Side effects: none.</remarks>
        public SettlementStoryPropKind Kind { get; }

        /// <summary>Unique snake_case identifier matching L2 settlement map lore.</summary>
        /// <remarks>Pre: none. Post: non-empty unique identifier. Side effects: none.</remarks>
        public string PropId { get; }

        /// <summary>Unit sphere direction of the prop on the surface.</summary>
        /// <remarks>Pre: none. Post: unit length. Side effects: none.</remarks>
        public float3 Direction { get; }

        /// <summary>Unit tangent facing direction of the prop.</summary>
        /// <remarks>Pre: none. Post: unit length and orthogonal to <see cref="Direction"/>. Side effects: none.</remarks>
        public float3 Facing { get; }

        /// <summary>Footprint radius (m) of the prop.</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public float FootprintRadiusM { get; }
    }

    /// <summary>Complete immutable plan for the Mother Planet's remaining P3-41 story geography.</summary>
    /// <remarks>
    /// Pre: produced by <see cref="StoryStrongholdsPlanner.PlanMotherPlanet"/>.
    /// Post: immutable; Strongholds.Count == 4, BlockadeProps.Count == 9, CivilHiddenPoints.Count == 9.
    /// Side effects: none.
    /// </remarks>
    public sealed class MotherPlanetStoryPlan
    {
        internal MotherPlanetStoryPlan(
            StoryStrongholdPortalSite[] strongholds,
            BronzeCharterPlazaSite bronzeCharterPlaza,
            SettlementStoryPropSite[] blockadeProps,
            SettlementStoryPropSite[] civilHiddenPoints)
        {
            Strongholds = Array.AsReadOnly(strongholds);
            BronzeCharterPlaza = bronzeCharterPlaza;
            BlockadeProps = Array.AsReadOnly(blockadeProps);
            CivilHiddenPoints = Array.AsReadOnly(civilHiddenPoints);
        }

        /// <summary>All four Black Hole stronghold surface portals.</summary>
        /// <remarks>Pre: none. Post: Count == 4 in enum order 0..3. Side effects: none.</remarks>
        public IReadOnlyList<StoryStrongholdPortalSite> Strongholds { get; }

        /// <summary>#3 Bronze Star-Charter Plaza (青銅星憲廣場).</summary>
        /// <remarks>Pre: none. Post: SettlementIndex == 2. Side effects: none.</remarks>
        public BronzeCharterPlazaSite BronzeCharterPlaza { get; }

        /// <summary>Nine Black Hole blockade props, one per Mother Planet settlement (indices 0..8).</summary>
        /// <remarks>Pre: none. Post: Count == 9. Side effects: none.</remarks>
        public IReadOnlyList<SettlementStoryPropSite> BlockadeProps { get; }

        /// <summary>Nine civilian resistance hidden points, one per Mother Planet settlement (indices 0..8).</summary>
        /// <remarks>Pre: none. Post: Count == 9. Side effects: none.</remarks>
        public IReadOnlyList<SettlementStoryPropSite> CivilHiddenPoints { get; }

        /// <summary>Returns the portal site for the specified stronghold kind.</summary>
        /// <remarks>
        /// Pre: <paramref name="kind"/> is a defined <see cref="BlackHoleStrongholdKind"/>.
        /// Post: returns matching <see cref="StoryStrongholdPortalSite"/>.
        /// Side effects: none.
        /// </remarks>
        public StoryStrongholdPortalSite GetStronghold(BlackHoleStrongholdKind kind)
        {
            Contract.Requires(Enum.IsDefined(typeof(BlackHoleStrongholdKind), kind), "kind must be defined");
            return Strongholds[(int)kind];
        }
    }

    /// <summary>
    /// Pure C# deterministic planner for the Mother Planet's 4 Black Hole strongholds,
    /// #3 Bronze Star-Charter Plaza, and 9x2 settlement blockade/civil hidden props (P3-41).
    /// Preserves <c>LobbyPlanetPlanner</c> topology untouched; interiors use ADR-0011 room dungeons.
    /// </summary>
    /// <remarks>
    /// REQ: docs/story/world_maps/WORLD_MAP_ATLAS.md, docs/decisions/ADR-0011-interior-dungeon-sphere.md.
    /// Pre: per method. Post: deterministic, zero UnityEngine or Lobby dependency. Side effects: none.
    /// </remarks>
    public static class StoryStrongholdsPlanner
    {
        /// <summary>Default surface exit clearance (m) outside a stronghold portal mouth.</summary>
        /// <remarks>Pre: none. Post: constant 5f. Side effects: none.</remarks>
        public const float SurfaceExitOffsetM = 5f;

        /// <summary>Minimum tangent separation (m) between the two strongholds anchored at #3.</summary>
        /// <remarks>Pre: none. Post: constant 16f. Side effects: none.</remarks>
        public const float DualStrongholdMinSeparationM = 16f;

        /// <summary>Minimum tangent separation (m) between a settlement's blockade prop and civil hidden point.</summary>
        /// <remarks>Pre: none. Post: constant 8f. Side effects: none.</remarks>
        public const float PropPairMinSeparationM = 8f;

        /// <summary>Completed terrain trials required before opening the Ink-Tide Archive Vault in Loop 1.</summary>
        /// <remarks>Pre: none. Post: constant 5. Side effects: none.</remarks>
        public const int InkVaultRequiredTrials = 5;

        /// <summary>Number of Mother Planet settlements receiving story props.</summary>
        /// <remarks>Pre: none. Post: constant 9. Side effects: none.</remarks>
        public const int MotherSettlementCount = 9;

        /// <summary>Bronze Star-Charter Plaza floor dais radius (m).</summary>
        /// <remarks>Pre: none. Post: constant 11f. Side effects: none.</remarks>
        public const float CharterPlazaRadiusM = 11.0f;

        /// <summary>Bronze Star-Charter Plaza sky astrolabe ring radius (m).</summary>
        /// <remarks>Pre: none. Post: constant 7.5f. Side effects: none.</remarks>
        public const float CharterAstrolabeRadiusM = 7.5f;

        /// <summary>Radial distance (m) from #3 center to each of the 3 Star-Sail Oath beacons.</summary>
        /// <remarks>Pre: none. Post: constant 5.2f. Side effects: none.</remarks>
        public const float OathBeaconRingRadiusM = 5.2f;

        private const float StrongholdFootprintM = 4.5f;
        private const float PropFootprintM = 2.5f;

        private static readonly float[] StrongholdRadiiM = { 30f, 38f, 46f };
        private static readonly float[] StrongholdFanDeg = { 0f, 20f, -20f, 40f, -40f, 60f, -60f, 80f, -80f, 100f, -100f, 120f, -120f };

        private static readonly float[] BlockadeRadiiM = { 14f, 20f, 26f };
        private static readonly float[] HiddenRadiiM = { 15f, 21f, 27f };
        private static readonly float[] PropFanDeg = { 0f, 25f, -25f, 50f, -50f, 75f, -75f };

        private static readonly string[] BlockadePropIds =
        {
            "bh_s1_coast_checkpoint",
            "bh_s2_no_fishing_patrol",
            "bh_s3_defaced_starwall",
            "bh_s4_locked_telescope",
            "bh_s5_arms_control_furnace",
            "bh_s6_pattern_inspection_alley",
            "bh_s7_surveillance_pylons",
            "bh_s8_zero_light_curfew",
            "bh_s9_dome_shadow_monolith",
        };

        private static readonly string[] CivilHiddenPointIds =
        {
            "civ_s1_petrel_star_mark",
            "civ_s2_whalebone_compass",
            "civ_s3_study_star_archive",
            "civ_s4_bird_loft_cipher",
            "civ_s5_slag_secret_forge",
            "civ_s6_star_embroidered_loom",
            "civ_s7_smuggler_black_market",
            "civ_s8_seal_oil_ice_refuge",
            "civ_s9_megalith_star_hearth",
        };

        /// <summary>Builds the deterministic 1x3 room layout for a Black Hole stronghold interior scene.</summary>
        /// <remarks>
        /// Pre: <paramref name="kind"/> is a defined <see cref="BlackHoleStrongholdKind"/>.
        /// Post: non-null spec with 3 connected rooms (Entrance -> Guard -> Boss) using <see cref="AdvancedTerrains.IndoorGridStyle"/>.
        /// Side effects: allocates <see cref="BlackHoleStrongholdSpec"/> and <see cref="RoomDungeon"/>.
        /// </remarks>
        public static BlackHoleStrongholdSpec BuildStrongholdLayout(BlackHoleStrongholdKind kind)
        {
            Contract.Requires(Enum.IsDefined(typeof(BlackHoleStrongholdKind), kind), "kind must be defined");

            (int anchor, string terrainId, string prefix) = kind switch
            {
                BlackHoleStrongholdKind.SilentRelayCellar => (1, "cave", "bh_relay_cellar"),
                BlackHoleStrongholdKind.ThousandTonPressYard => (2, "laboratory", "bh_press_yard"),
                BlackHoleStrongholdKind.InkTideArchiveVault => (2, "laboratory", "bh_ink_vault"),
                BlackHoleStrongholdKind.CrimsonHornBastion => (6, "tower", "bh_crimson_bastion"),
                _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "unsupported stronghold kind"),
            };

            const int width = 1;
            const int height = 3;
            var rooms = new[]
            {
                new DungeonRoom(0, 0, DungeonRoomRole.Entrance, RoomDungeon.North,
                    RoomShape.DeadEnd, 0, prefix + "_entry", Array.Empty<string>()),
                new DungeonRoom(0, 1, DungeonRoomRole.Guard, RoomDungeon.South | RoomDungeon.North,
                    RoomShape.Straight, 0, prefix + "_guard", Array.Empty<string>()),
                new DungeonRoom(0, 2, DungeonRoomRole.Boss, RoomDungeon.South,
                    RoomShape.DeadEnd, 2, prefix + "_boss", Array.Empty<string>()),
            };

            var cellToRoom = new[] { 0, 1, 2 };
            var dungeon = new RoomDungeon(terrainId, width, height, rooms, cellToRoom,
                entrance: 0, guard: 1, boss: 2, style: AdvancedTerrains.IndoorGridStyle);
            return new BlackHoleStrongholdSpec(kind, anchor, terrainId, dungeon);
        }

        /// <summary>Plans all 4 Black Hole stronghold portals, #3 Bronze Star-Charter Plaza, and 9x2 settlement story props.</summary>
        /// <remarks>
        /// Pre: <paramref name="settlementCenters"/> is non-null with at least 9 finite non-zero directions;
        ///      <paramref name="planetRadius"/> is finite and &gt;= 100 m.
        /// Post: Strongholds.Count == 4 with #3's two strongholds separated by &gt;= DualStrongholdMinSeparationM;
        ///       BronzeCharterPlaza centered at settlement 2 with 3 beacons at OathBeaconRingRadiusM;
        ///       BlockadeProps.Count == 9 and CivilHiddenPoints.Count == 9 with per-settlement separation &gt;= PropPairMinSeparationM.
        /// Side effects: invokes <paramref name="isClear"/> if provided; allocates <see cref="MotherPlanetStoryPlan"/>.
        /// </remarks>
        public static MotherPlanetStoryPlan PlanMotherPlanet(
            IReadOnlyList<float3> settlementCenters,
            float planetRadius,
            Func<float3, bool> isClear = null)
        {
            Contract.Requires(settlementCenters != null && settlementCenters.Count >= MotherSettlementCount,
                "settlementCenters must contain at least 9 entries");
            Contract.Requires(math.isfinite(planetRadius) && planetRadius >= 100f,
                "planetRadius must be finite and >= 100");

            var centers = new float3[MotherSettlementCount];
            for (int i = 0; i < MotherSettlementCount; i++)
            {
                float3 raw = settlementCenters[i];
                Contract.Requires(math.all(math.isfinite(raw)) && math.lengthsq(raw) > 0f,
                    "settlement center must be finite and non-zero");
                centers[i] = math.normalize(raw);
            }

            // 1. Place 4 Black Hole stronghold portals along distinct directional sectors.
            var strongholds = new StoryStrongholdPortalSite[4];
            strongholds[0] = PlaceStronghold(BlackHoleStrongholdKind.SilentRelayCellar, 1, centers[1], planetRadius, 90f, isClear, null);
            strongholds[1] = PlaceStronghold(BlackHoleStrongholdKind.ThousandTonPressYard, 2, centers[2], planetRadius, 45f, isClear, null);
            strongholds[2] = PlaceStronghold(BlackHoleStrongholdKind.InkTideArchiveVault, 2, centers[2], planetRadius, 225f, isClear, strongholds[1].PortalDirection);
            strongholds[3] = PlaceStronghold(BlackHoleStrongholdKind.CrimsonHornBastion, 6, centers[6], planetRadius, 135f, isClear, null);

            // 2. #3 Bronze Star-Charter Plaza at settlement index 2 with 3 Star-Sail Oath beacons.
            float3 s3Center = centers[2];
            PlanetFrame s3Frame = PlanetFrame.FromUp(s3Center);
            var oathBeacons = new float3[3];
            for (int i = 0; i < 3; i++)
            {
                float rad = math.radians(i * 120f);
                float3 tangent = s3Frame.North * math.cos(rad) + s3Frame.East * math.sin(rad);
                oathBeacons[i] = StepTangent(s3Center, tangent, OathBeaconRingRadiusM, planetRadius);
            }

            var bronzePlaza = new BronzeCharterPlazaSite(
                settlementIndex: 2,
                centerDirection: s3Center,
                facing: -s3Frame.North,
                plazaRadiusM: CharterPlazaRadiusM,
                astrolabeRadiusM: CharterAstrolabeRadiusM,
                threeOathBeaconDirections: oathBeacons);

            // 3. Place 9 Blockade Props (north/approach arc) and 9 Civil Hidden Points (east/back-alley arc).
            var blockades = new SettlementStoryPropSite[MotherSettlementCount];
            var hiddenPoints = new SettlementStoryPropSite[MotherSettlementCount];
            for (int i = 0; i < MotherSettlementCount; i++)
            {
                float3 center = centers[i];
                PlanetFrame frame = PlanetFrame.FromUp(center);

                float3 blockadeDir = ProbeSector(center, frame.North, frame.East, planetRadius,
                    BlockadeRadiiM, PropFanDeg, isClear, float3.zero, 0f);
                float3 blockadeFacing = TangentToward(blockadeDir, center, -frame.North);
                blockades[i] = new SettlementStoryPropSite(
                    i,
                    SettlementStoryPropKind.BlockadeProp,
                    BlockadePropIds[i],
                    blockadeDir,
                    blockadeFacing,
                    PropFootprintM);

                // Opposite-quadrant fallback ensures >= PropPairMinSeparationM even if isClear always rejects.
                float3 hiddenDir = ProbeSector(center, frame.East, -frame.North, planetRadius,
                    HiddenRadiiM, PropFanDeg, isClear, blockadeDir, PropPairMinSeparationM);
                if (ArcDistanceM(hiddenDir, blockadeDir, planetRadius) < PropPairMinSeparationM)
                {
                    hiddenDir = StepTangent(center, -frame.North, HiddenRadiiM[0], planetRadius);
                }

                float3 hiddenFacing = TangentToward(hiddenDir, center, -frame.East);
                hiddenPoints[i] = new SettlementStoryPropSite(
                    i,
                    SettlementStoryPropKind.CivilHiddenPoint,
                    CivilHiddenPointIds[i],
                    hiddenDir,
                    hiddenFacing,
                    PropFootprintM);
            }

            return new MotherPlanetStoryPlan(strongholds, bronzePlaza, blockades, hiddenPoints);
        }

        /// <summary>Evaluates whether the specified Black Hole stronghold portal is unlocked for entry.</summary>
        /// <remarks>
        /// Pre: <paramref name="kind"/> is defined; <paramref name="completedTrialsCount"/> &gt;= 0.
        /// Post: SilentRelayCellar requires tutorialDone; ThousandTonPressYard requires probe1Done;
        ///       InkTideArchiveVault requires completedTrialsCount &gt;= 5; CrimsonHornBastion requires migratoryReturnDone;
        ///       ngPlusUnlocked unlocks all four.
        /// Side effects: none.
        /// </remarks>
        public static bool CanEnterStronghold(
            BlackHoleStrongholdKind kind,
            bool tutorialDone,
            bool probe1Done,
            int completedTrialsCount,
            bool migratoryReturnDone,
            bool ngPlusUnlocked)
        {
            Contract.Requires(Enum.IsDefined(typeof(BlackHoleStrongholdKind), kind), "kind must be defined");
            Contract.Requires(completedTrialsCount >= 0, "completedTrialsCount must be >= 0");

            if (ngPlusUnlocked)
            {
                return true;
            }

            return kind switch
            {
                BlackHoleStrongholdKind.SilentRelayCellar => tutorialDone,
                BlackHoleStrongholdKind.ThousandTonPressYard => probe1Done,
                BlackHoleStrongholdKind.InkTideArchiveVault => completedTrialsCount >= InkVaultRequiredTrials,
                BlackHoleStrongholdKind.CrimsonHornBastion => migratoryReturnDone,
                _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "unsupported stronghold kind"),
            };
        }

        /// <summary>Whether Black Hole blockade props remain actively enforced in settlements.</summary>
        /// <remarks>Pre: none. Post: equals <paramref name="silentCanopyActive"/>. Side effects: none.</remarks>
        public static bool IsBlockadeEnforced(bool silentCanopyActive) => silentCanopyActive;

        /// <summary>Whether the #3 Bronze Star-Charter Plaza sky astrolabe has awakened.</summary>
        /// <remarks>Pre: none. Post: true iff rivalQuestDone or ngPlusUnlocked. Side effects: none.</remarks>
        public static bool IsCharterAstrolabeAwakened(bool rivalQuestDone, bool ngPlusUnlocked) =>
            rivalQuestDone || ngPlusUnlocked;

        /// <summary>Computes the unit surface exit direction stepped outward from a stronghold portal.</summary>
        /// <remarks>
        /// Pre: <paramref name="portalDir"/> and <paramref name="portalFacing"/> are finite and non-zero;
        ///      <paramref name="planetRadius"/> is finite and &gt; 0; <paramref name="offsetM"/> is finite and &gt;= 0.
        /// Post: unit vector stepped by <paramref name="offsetM"/> along the tangent projection of <paramref name="portalFacing"/>.
        /// Side effects: none.
        /// </remarks>
        public static float3 ComputeSurfaceExitDirection(
            float3 portalDir,
            float3 portalFacing,
            float planetRadius,
            float offsetM = SurfaceExitOffsetM)
        {
            Contract.Requires(math.all(math.isfinite(portalDir)) && math.lengthsq(portalDir) > 0f,
                "portalDir must be finite and non-zero");
            Contract.Requires(math.all(math.isfinite(portalFacing)) && math.lengthsq(portalFacing) > 0f,
                "portalFacing must be finite and non-zero");
            Contract.Requires(math.isfinite(planetRadius) && planetRadius > 0f, "planetRadius must be finite and > 0");
            Contract.Requires(math.isfinite(offsetM) && offsetM >= 0f, "offsetM must be finite and >= 0");

            float3 up = math.normalize(portalDir);
            float3 tangent = portalFacing - up * math.dot(portalFacing, up);
            if (math.lengthsq(tangent) <= 1e-8f)
            {
                tangent = PlanetFrame.FromUp(up).East;
            }
            else
            {
                tangent = math.normalize(tangent);
            }

            return StepTangent(up, tangent, offsetM, planetRadius);
        }

        private static StoryStrongholdPortalSite PlaceStronghold(
            BlackHoleStrongholdKind kind,
            int anchorSettlementIndex,
            float3 center,
            float planetRadius,
            float sectorAzimuthDeg,
            Func<float3, bool> isClear,
            float3? avoidDir)
        {
            PlanetFrame frame = PlanetFrame.FromUp(center);
            float rad = math.radians(sectorAzimuthDeg);
            float3 baseDir = math.normalize(frame.North * math.cos(rad) + frame.East * math.sin(rad));
            float3 sideDir = math.normalize(-frame.North * math.sin(rad) + frame.East * math.cos(rad));

            float3 portalDir = ProbeSector(
                center,
                baseDir,
                sideDir,
                planetRadius,
                StrongholdRadiiM,
                StrongholdFanDeg,
                isClear,
                avoidDir ?? float3.zero,
                avoidDir.HasValue ? DualStrongholdMinSeparationM : 0f);

            if (avoidDir.HasValue && ArcDistanceM(portalDir, avoidDir.Value, planetRadius) < DualStrongholdMinSeparationM)
            {
                float3 opposite = TangentToward(center, avoidDir.Value, baseDir);
                portalDir = StepTangent(center, -opposite, StrongholdRadiiM[0], planetRadius);
            }

            float3 facing = TangentToward(portalDir, center, -baseDir);
            return new StoryStrongholdPortalSite(kind, anchorSettlementIndex, portalDir, facing, StrongholdFootprintM);
        }

        private static float3 ProbeSector(
            float3 center,
            float3 baseDir,
            float3 sideDir,
            float planetRadius,
            float[] radiiM,
            float[] fanDeg,
            Func<float3, bool> isClear,
            float3 avoidDir,
            float minAvoidDistM)
        {
            float3 fallback = StepTangent(center, baseDir, radiiM[0], planetRadius);
            if (isClear == null && minAvoidDistM <= 0f)
            {
                return fallback;
            }

            for (int r = 0; r < radiiM.Length; r++)
            {
                float distM = radiiM[r];
                for (int a = 0; a < fanDeg.Length; a++)
                {
                    float rad = math.radians(fanDeg[a]);
                    float3 tangent = math.normalize(baseDir * math.cos(rad) + sideDir * math.sin(rad));
                    float3 candidate = StepTangent(center, tangent, distM, planetRadius);
                    if (minAvoidDistM > 0f && ArcDistanceM(candidate, avoidDir, planetRadius) < minAvoidDistM)
                    {
                        continue;
                    }

                    if (isClear == null || isClear(candidate))
                    {
                        return candidate;
                    }
                }
            }

            return fallback;
        }

        private static float ArcDistanceM(float3 a, float3 b, float radius)
        {
            return math.acos(math.clamp(math.dot(a, b), -1f, 1f)) * radius;
        }

        private static float3 StepTangent(float3 up, float3 unitTangent, float distanceM, float planetRadius)
        {
            float angle = distanceM / planetRadius;
            return math.normalize(up * math.cos(angle) + unitTangent * math.sin(angle));
        }

        private static float3 TangentToward(float3 fromDir, float3 toDir, float3 fallback)
        {
            float3 proj = toDir - fromDir * math.dot(toDir, fromDir);
            if (math.lengthsq(proj) > 1e-8f)
            {
                return math.normalize(proj);
            }

            float3 fbProj = fallback - fromDir * math.dot(fallback, fromDir);
            return math.lengthsq(fbProj) > 1e-8f ? math.normalize(fbProj) : PlanetFrame.FromUp(fromDir).North;
        }
    }
}
