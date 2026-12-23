using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Cosmimera.GameData;
using Cosmimera.Planet;
using Unity.Mathematics;

namespace Cosmimera.WorldGen
{
    /// <summary>People a settlement can be home to (種族).</summary>
    /// <remarks>
    /// REQ: docs/design/characters.md#路人-npc (種族).
    /// Pre: none. Post: stable values (they are hashed and seed the appearance streams); append only. Side effects: none.
    /// </remarks>
    public enum NpcRace
    {
        Human = 0,
        Elf = 1,
        Dwarf = 2,
        Goblin = 3,
        Orc = 4,
        /// <summary>鳥人: feathered, winged, beaked.</summary>
        Avian = 5,
        /// <summary>魚人: finned and scaled, at home on coasts and riverbanks.</summary>
        Merfolk = 6,
        Lizardfolk = 7,
        /// <summary>龍人: horned, scaled, with a heavy tail and vestigial wings.</summary>
        Dragonkin = 8,
        Zombie = 9,
        Skeleton = 10,
        Werewolf = 11,
        Vampire = 12,
        Angel = 13,
        Demon = 14,
        /// <summary>猴人: furred, long-armed and long-tailed; the fruit-mountain troops of the eastern tales.</summary>
        Simian = 15,
        /// <summary>天狗: black-feathered mountain folk with a crow's beak or a long red nose, and folded wings.</summary>
        Tengu = 16,
        /// <summary>牛頭: horned, broad-muzzled ox-headed folk. Imagery of a folk-religion figure: sensitivity review.</summary>
        Oxhead = 17,
        /// <summary>馬面: long-faced, maned horse-headed folk. Imagery of a folk-religion figure: sensitivity review.</summary>
        Horseface = 18,
        /// <summary>蝦兵: shelled shrimp folk with a rostrum, long feelers and a tail fan.</summary>
        Shrimpfolk = 19,
        /// <summary>蟹將: broad crab folk under a carapace, eyes on stalks, one great pincer.</summary>
        Crabfolk = 20,
        /// <summary>星裔: slender, hairless star-born people with a large cranium and wide dark eyes (sci-fi).</summary>
        Starborn = 21,
        /// <summary>螳人: chitinous insect folk with compound eyes, mandibles, feelers and forearm blades (sci-fi).</summary>
        Mantid = 22,
        /// <summary>仿生人: a humanlike machine under synthetic skin, seams and a lit temple (robot).</summary>
        Android = 23,
        /// <summary>機械人: a plated machine body on its own chassis, brass, industrial, sleek or scrap (robot).</summary>
        Automaton = 24,
    }

    /// <summary>What a resident does for a living (職業); how it is dressed for it depends on the era, which the presentation owns.</summary>
    /// <remarks>Pre: none. Post: stable values; append only. Side effects: none.</remarks>
    public enum NpcRole
    {
        /// <summary>Children, and adults without a trade.</summary>
        None = 0,
        Farmer = 1,
        /// <summary>Hunters and gatherers.</summary>
        Forager = 2,
        Fisher = 3,
        Miner = 4,
        Artisan = 5,
        Merchant = 6,
        Guard = 7,
        Scholar = 8,
        Cleric = 9,
        Healer = 10,
        Laborer = 11,
        Performer = 12,
        /// <summary>Chiefs, mayors, nobles.</summary>
        Leader = 13,
    }

    /// <summary>Settlement duty assigned to an NPC from its <see cref="NpcRole"/>; governs in-town wandering.</summary>
    /// <remarks>REQ: docs/design/characters.md#職業與聚落職務. Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum NpcDuty
    {
        IdlePlay = 0,
        FieldTending = 1,
        CatchSorting = 2,
        NetMending = 3,
        OreSorting = 4,
        WorkshopCraft = 5,
        MarketHawking = 6,
        TownPatrol = 7,
        ArchiveStudy = 8,
        ShrineBlessing = 9,
        HerbTriage = 10,
        CargoHauling = 11,
        StreetBusking = 12,
        CivicInspect = 13,
    }

    /// <summary>Bounded in-settlement wander parameters for one <see cref="NpcDuty"/>.</summary>
    /// <remarks>
    /// REQ: docs/design/characters.md#職業與聚落職務.
    /// Pre: built through constructor. Post: Mode is bounded (never UnboundedRandom); RadiusMm &gt; 0. Side effects: none.
    /// </remarks>
    public readonly struct NpcDutySpec
    {
        /// <summary>Creates an NPC duty specification.</summary>
        /// <remarks>
        /// Pre: duty defined; mode != UnboundedRandom; radiusMm &gt; 0.
        /// Post: properties return arguments. Side effects: none.
        /// </remarks>
        public NpcDutySpec(NpcDuty duty, WanderMode mode, int radiusMm, WanderDistribution speedPermille,
            WanderDistribution moveMs, WanderDistribution pauseMs)
        {
            Contract.Requires(Enum.IsDefined(typeof(NpcDuty), duty), "duty must be defined");
            Contract.Requires(mode != WanderMode.UnboundedRandom, "NPC duty must use a bounded wander mode");
            Contract.Requires(radiusMm > 0, "radiusMm must be > 0");
            Duty = duty;
            Mode = mode;
            RadiusMm = radiusMm;
            SpeedPermille = speedPermille;
            MoveMs = moveMs;
            PauseMs = pauseMs;
        }

        /// <summary>Duty enum.</summary>
        /// <remarks>Pre: none. Post: defined. Side effects: none.</remarks>
        public NpcDuty Duty { get; }

        /// <summary>Bounded wander pattern.</summary>
        /// <remarks>Pre: none. Post: Shuttle, Loop or BoundedRandom. Side effects: none.</remarks>
        public WanderMode Mode { get; }

        /// <summary>Activity radius around the home spot (mm).</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public int RadiusMm { get; }

        /// <summary>Speed distribution in permille of base NPC walk speed.</summary>
        /// <remarks>Pre: none. Post: valid distribution. Side effects: none.</remarks>
        public WanderDistribution SpeedPermille { get; }

        /// <summary>Move budget per leg (ms).</summary>
        /// <remarks>Pre: none. Post: valid distribution. Side effects: none.</remarks>
        public WanderDistribution MoveMs { get; }

        /// <summary>Pause duration between legs (ms).</summary>
        /// <remarks>Pre: none. Post: valid distribution. Side effects: none.</remarks>
        public WanderDistribution PauseMs { get; }
    }

    /// <summary>Where a resident is in its people's lifespan.</summary>
    /// <remarks>Pre: none. Post: stable, ascending with age. Side effects: none.</remarks>
    public enum NpcLifeStage
    {
        Child = 0,
        Youth = 1,
        Adult = 2,
        MiddleAged = 3,
        Elder = 4,
    }

    /// <summary>Body frame a resident is drawn on.</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum NpcSex
    {
        Male = 0,
        Female = 1,
    }

    /// <summary>
    /// How the planet's era shifts the age and health its settlements average. The era is a presentation axis
    /// (ArchitectureMeshes.PlanetStyleFor), so the caller translates it into these numbers.
    /// </summary>
    /// <remarks>Pre: built by the constructor. Post: immutable. Side effects: none.</remarks>
    public readonly struct PopulaceTemper
    {
        /// <summary>Describes a pre-machine era's pull on age and health (TechTier 0).</summary>
        /// <remarks>Pre: both in [−200, 200] (permille). Post: properties return the arguments; TechTier == 0. Side effects: none.</remarks>
        public PopulaceTemper(int ageShiftPermille, int healthShiftPermille) : this(ageShiftPermille, healthShiftPermille, 0)
        {
        }

        /// <summary>Describes an era's pull on age and health and how far its technology reaches.</summary>
        /// <remarks>
        /// REQ: characters.md#路人-npc (科幻種族與機器人依時代).
        /// Pre: both shifts in [−200, 200] (permille); techTier in [0, MaxTechTier].
        /// Post: properties return the arguments. Side effects: none.
        /// </remarks>
        public PopulaceTemper(int ageShiftPermille, int healthShiftPermille, int techTier)
        {
            Contract.Requires(techTier >= 0 && techTier <= MaxTechTier, "techTier must be in [0, MaxTechTier]");
            Contract.Requires(ageShiftPermille >= -200 && ageShiftPermille <= 200 && healthShiftPermille >= -200 &&
                              healthShiftPermille <= 200, "shifts must be in [-200, 200]");
            AgeShiftPermille = ageShiftPermille;
            HealthShiftPermille = healthShiftPermille;
            TechTier = techTier;
            Era = null;
        }

        /// <summary>Describes an era's pull on age and health; the era also sets the tech tier and the era group's peoples.</summary>
        /// <remarks>
        /// REQ: characters.md#路人-npc (覆蓋規則：星球類型 × 時代組).
        /// Pre: both shifts in [−200, 200] (permille); era defined.
        /// Post: Era == era; TechTier == WorldEras.TechTier(era). Side effects: none.
        /// </remarks>
        public PopulaceTemper(int ageShiftPermille, int healthShiftPermille, WorldEra era)
            : this(ageShiftPermille, healthShiftPermille, WorldEras.TechTier(era))
        {
            Era = era;
        }

        /// <summary>The planet's era, or null when the caller gave only a tech tier (no era group favours).</summary>
        /// <remarks>Pre: none. Post: null or defined; when set, TechTier == WorldEras.TechTier(Era). Side effects: none.</remarks>
        public WorldEra? Era { get; }

        /// <summary>Highest technology tier: 0 before machines, 1 the age of steam and factories, 2 spacefaring.</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const int MaxTechTier = 2;

        /// <summary>How far the era's technology reaches; raises the odds of sci-fi peoples and robots.</summary>
        /// <remarks>Pre: none. Post: in [0, MaxTechTier]. Side effects: none.</remarks>
        public int TechTier { get; }

        /// <summary>Added to every settlement's mean age (permille of lifespan).</summary>
        /// <remarks>Pre: none. Post: in [−200, 200]. Side effects: none.</remarks>
        public int AgeShiftPermille { get; }

        /// <summary>Added to every settlement's mean health (permille).</summary>
        /// <remarks>Pre: none. Post: in [−200, 200]. Side effects: none.</remarks>
        public int HealthShiftPermille { get; }
    }

    /// <summary>Per-settlement override for era age/health shifts and exact target race composition.</summary>
    /// <remarks>
    /// REQ: docs/design/lobby-meta.md#母星球-9-座聚落、守關對戰與一週目主線動線.
    /// Pre: ageShiftPermille and healthShiftPermille in [−200, 200]; raceShares non-null, non-empty, permilles sum to 1000.
    /// Post: immutable override descriptor consumed by <see cref="PopulacePlanner.Generate"/>.
    /// Side effects: none.
    /// </remarks>
    public readonly struct PopulaceSettlementOverride
    {
        /// <summary>Creates a per-settlement populace override.</summary>
        /// <remarks>
        /// Pre: ageShiftPermille and healthShiftPermille in [−200, 200]; raceShares non-null, non-empty, summing to 1000.
        /// Post: properties equal constructor arguments.
        /// Side effects: none.
        /// </remarks>
        public PopulaceSettlementOverride(int ageShiftPermille, int healthShiftPermille, IReadOnlyList<LobbyRaceShare> raceShares)
        {
            Contract.Requires(ageShiftPermille >= -200 && ageShiftPermille <= 200 &&
                              healthShiftPermille >= -200 && healthShiftPermille <= 200, "shifts must be in [-200, 200]");
            Contract.Requires(raceShares != null && raceShares.Count > 0, "raceShares must be non-empty");
            int sum = 0;
            for (int i = 0; i < raceShares.Count; i++)
            {
                sum += raceShares[i].Permille;
            }

            Contract.Requires(sum == 1000, "raceShares permilles must sum to 1000");
            AgeShiftPermille = ageShiftPermille;
            HealthShiftPermille = healthShiftPermille;
            RaceShares = raceShares;
        }

        /// <summary>Added to this settlement's mean age (permille of lifespan).</summary>
        /// <remarks>Pre: none. Post: in [−200, 200]. Side effects: none.</remarks>
        public int AgeShiftPermille { get; }

        /// <summary>Added to this settlement's mean health (permille).</summary>
        /// <remarks>Pre: none. Post: in [−200, 200]. Side effects: none.</remarks>
        public int HealthShiftPermille { get; }

        /// <summary>Target race composition for this settlement, summing to 1000 permille.</summary>
        /// <remarks>Pre: none. Post: non-empty list summing to 1000. Side effects: none.</remarks>
        public IReadOnlyList<LobbyRaceShare> RaceShares { get; }
    }

    /// <summary>One resident: who it is and where it stands.</summary>
    /// <remarks>
    /// Pre: produced by PopulacePlanner. Post: immutable.
    /// The *ZMilli fields are bounded standard-normal draws × 1000 (|z| ≤ 3464): the presentation scales them into
    /// height, girth and how far the outfit strays toward the settlement's secondary style, so most residents sit near
    /// their settlement's mean and a few stand out.
    /// Side effects: none.
    /// </remarks>
    public readonly struct RunResident
    {
        internal RunResident(int settlement, int building, NpcRace race, NpcRole role, NpcSex sex, int agePermille,
            int ageYears, NpcLifeStage stage, int healthPermille, int statureZMilli, int bulkZMilli, int styleZMilli, int textilePermille,
            ulong seed, float3 direction, float3 facing, NpcDuty duty, WanderMode wanderMode, int wanderRadiusMm,
            int speedPermilleMean, int moveMsMean, int pauseMsMean)
        {
            Settlement = settlement;
            Building = building;
            Race = race;
            Role = role;
            Sex = sex;
            AgePermille = agePermille;
            AgeYears = ageYears;
            LifeStage = stage;
            HealthPermille = healthPermille;
            StatureZMilli = statureZMilli;
            BulkZMilli = bulkZMilli;
            TextilePermille = textilePermille;
            StyleZMilli = styleZMilli;
            Seed = seed;
            Direction = direction;
            Facing = facing;
            Duty = duty;
            WanderMode = wanderMode;
            WanderRadiusMm = wanderRadiusMm;
            SpeedPermilleMean = speedPermilleMean;
            MoveMsMean = moveMsMean;
            PauseMsMean = pauseMsMean;
        }

        /// <summary>Index of the settlement in RunLayout.Settlements.</summary>
        /// <remarks>Pre: none. Post: valid index of an inhabited settlement. Side effects: none.</remarks>
        public int Settlement { get; }

        /// <summary>Index in RunLayout.Buildings of the building the resident stands in front of.</summary>
        /// <remarks>Pre: none. Post: valid index; that building belongs to Settlement. Side effects: none.</remarks>
        public int Building { get; }

        /// <summary>Race.</summary>
        /// <remarks>Pre: none. Post: defined. Side effects: none.</remarks>
        public NpcRace Race { get; }

        /// <summary>Trade.</summary>
        /// <remarks>Pre: none. Post: defined; None for every Child. Side effects: none.</remarks>
        public NpcRole Role { get; }

        /// <summary>Body frame.</summary>
        /// <remarks>Pre: none. Post: defined. Side effects: none.</remarks>
        public NpcSex Sex { get; }

        /// <summary>Age as a share of the race's lifespan.</summary>
        /// <remarks>Pre: none. Post: in [40, 980]. Side effects: none.</remarks>
        public int AgePermille { get; }

        /// <summary>Age in years (the undead count the years they lived).</summary>
        /// <remarks>Pre: none. Post: ≥ 1; AgePermille × PopulacePlanner.LifespanYears(Race) / 1000, rounded down, at least 1. Side effects: none.</remarks>
        public int AgeYears { get; }

        /// <summary>Life stage AgePermille falls in.</summary>
        /// <remarks>Pre: none. Post: == PopulacePlanner.StageFor(AgePermille). Side effects: none.</remarks>
        public NpcLifeStage LifeStage { get; }

        /// <summary>Health: 1000 = hale, low = stooped, bandaged, leaning on a cane. Appearance only (characters.md#路人-npc).</summary>
        /// <remarks>Pre: none. Post: in [50, 1000]. Side effects: none.</remarks>
        public int HealthPermille { get; }

        /// <summary>Height relative to the race's usual, standard deviations × 1000.</summary>
        /// <remarks>Pre: none. Post: in [−3464, 3464]. Side effects: none.</remarks>
        public int StatureZMilli { get; }

        /// <summary>Girth relative to the race's usual, standard deviations × 1000.</summary>
        /// <remarks>Pre: none. Post: in [−3464, 3464]. Side effects: none.</remarks>
        public int BulkZMilli { get; }

        /// <summary>How far the outfit strays from the settlement's mean style mix, standard deviations × 1000.</summary>
        /// <remarks>Pre: none. Post: in [−3464, 3464]. Side effects: none.</remarks>
        public int StyleZMilli { get; }

        /// <summary>Local textile tradition, from narrow workaday hems to broad contrasting borders.</summary>
        /// <remarks>Pre: none. Post: in [0, 1000]. Side effects: none.</remarks>
        public int TextilePermille { get; }

        /// <summary>Seed of everything else the presentation varies (hair, colours, pose, which garments are borrowed).</summary>
        /// <remarks>Pre: none. Post: as generated; differs between residents of one run with overwhelming probability. Side effects: none.</remarks>
        public ulong Seed { get; }

        /// <summary>Where the resident stands (unit direction).</summary>
        /// <remarks>Pre: none. Post: unit length; outside every building footprint. Side effects: none.</remarks>
        public float3 Direction { get; }

        /// <summary>Unit tangent the resident faces.</summary>
        /// <remarks>Pre: none. Post: unit length; |dot(Facing, Direction)| &lt; 1e-3. Side effects: none.</remarks>
        public float3 Facing { get; }

        /// <summary>Settlement duty derived from <see cref="Role"/>.</summary>
        /// <remarks>Pre: none. Post: defined; matches PopulacePlanner.DutyFor(Role). Side effects: none.</remarks>
        public NpcDuty Duty { get; }

        /// <summary>Bounded wander mode inside the settlement.</summary>
        /// <remarks>Pre: none. Post: Shuttle, Loop or BoundedRandom. Side effects: none.</remarks>
        public WanderMode WanderMode { get; }

        /// <summary>Activity radius around <see cref="Direction"/> (mm).</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public int WanderRadiusMm { get; }

        /// <summary>Individual mean walk speed (permille of base walk speed).</summary>
        /// <remarks>Pre: none. Post: within the duty distribution [Min, Max]. Side effects: none.</remarks>
        public int SpeedPermilleMean { get; }

        /// <summary>Individual mean move budget per leg (ms).</summary>
        /// <remarks>Pre: none. Post: within the duty distribution [Min, Max]. Side effects: none.</remarks>
        public int MoveMsMean { get; }

        /// <summary>Individual mean pause duration between legs (ms).</summary>
        /// <remarks>Pre: none. Post: within the duty distribution [Min, Max]. Side effects: none.</remarks>
        public int PauseMsMean { get; }
    }

    /// <summary>The make-up of one settlement's population: residents are drawn around these means.</summary>
    /// <remarks>Pre: produced by PopulacePlanner. Post: immutable. Side effects: none.</remarks>
    public readonly struct SettlementPopulace
    {
        internal SettlementPopulace(int settlement, NpcRace primary, NpcRace secondary, int secondaryPermille,
            int minorityPermille, int meanAgePermille, int meanHealthPermille, int firstResident, int residentCount)
        {
            Settlement = settlement;
            PrimaryRace = primary;
            SecondaryRace = secondary;
            SecondarySharePermille = secondaryPermille;
            MinoritySharePermille = minorityPermille;
            MeanAgePermille = meanAgePermille;
            MeanHealthPermille = meanHealthPermille;
            FirstResident = firstResident;
            ResidentCount = residentCount;
        }

        /// <summary>Index in RunLayout.Settlements.</summary>
        /// <remarks>Pre: none. Post: valid index; never Ruins or Lair. Side effects: none.</remarks>
        public int Settlement { get; }

        /// <summary>Race most residents belong to.</summary>
        /// <remarks>Pre: none. Post: defined. Side effects: none.</remarks>
        public NpcRace PrimaryRace { get; }

        /// <summary>Second most common race.</summary>
        /// <remarks>Pre: none. Post: defined, != PrimaryRace. Side effects: none.</remarks>
        public NpcRace SecondaryRace { get; }

        /// <summary>Expected share of SecondaryRace.</summary>
        /// <remarks>Pre: none. Post: in [0, 480]. Side effects: none.</remarks>
        public int SecondarySharePermille { get; }

        /// <summary>Expected share of residents of any other race (travellers, settlers).</summary>
        /// <remarks>Pre: none. Post: in [0, 250]; SecondarySharePermille + MinoritySharePermille ≤ 730. Side effects: none.</remarks>
        public int MinoritySharePermille { get; }

        /// <summary>Mean age the residents were drawn around, as a share of lifespan.</summary>
        /// <remarks>Pre: none. Post: in [200, 650]. Side effects: none.</remarks>
        public int MeanAgePermille { get; }

        /// <summary>Mean health the residents were drawn around.</summary>
        /// <remarks>Pre: none. Post: in [300, 950]. Side effects: none.</remarks>
        public int MeanHealthPermille { get; }

        /// <summary>First index of this settlement's residents in RunPopulace.Residents.</summary>
        /// <remarks>Pre: none. Post: ≥ 0. Side effects: none.</remarks>
        public int FirstResident { get; }

        /// <summary>Number of residents (a settlement with no building on land has none).</summary>
        /// <remarks>Pre: none. Post: ≥ 0. Side effects: none.</remarks>
        public int ResidentCount { get; }
    }

    /// <summary>Everyone who lives on the planet of one run.</summary>
    /// <remarks>
    /// Pre: produced by <see cref="PopulacePlanner.Generate"/>. Post: identity fields are immutable; same inputs → same
    ///      populace and same deterministic wander steps via <see cref="Step"/> inside each resident's settlement.
    /// Side effects: Step updates live resident directions/facings.
    /// </remarks>
    public sealed class RunPopulace
    {
        /// <summary>Clearance kept between walking residents and any building wall or porch mesh (m).</summary>
        /// <remarks>Pre: none. Post: constant &gt; PopulacePlanner.BodyRadiusM. Side effects: none.</remarks>
        public const float WallClearanceM = PopulacePlanner.BodyRadiusM + 0.2f;

        private const float BaseWalkSpeedMs = 3.2f;
        private const float ArriveM = 0.25f;
        private const float SegmentSampleStepM = 0.35f;
        private const int WaypointRetries = 12;
        private const long Unscheduled = long.MinValue;

        private static readonly float2[] SlideTurns =
        {
            new float2(0.70710678f, 0.70710678f), new float2(0f, 1f), new float2(-0.70710678f, 0.70710678f),
        };

        private struct ResidentWander
        {
            public float3[] Route;
            public int RouteIndex;
            public int RouteStep;
            public float3 Target;
            public bool HasTarget;
            public long ResumeMs;
            public long LegRemainingMs;
            public int LegSpeedPermille;
            public int SlideSide;
            public Pcg32 Rng;
            public long FleeUntilMs;
            public float3 FleeFromDir;
        }

        /// <summary>Duration a resident flees after a nearby combat hit (ms, P3-18).</summary>
        /// <remarks>Pre: none. Post: constant == 5000. Side effects: none.</remarks>
        public const int FleeDurationMs = 5000;

        /// <summary>Flee speed in permille of base walk speed (P3-18).</summary>
        /// <remarks>Pre: none. Post: constant == 1650. Side effects: none.</remarks>
        public const int FleeSpeedPermille = 1650;

        private enum MoveResult
        {
            Moving,
            Arrived,
            Blocked,
        }

        private readonly float _radius;
        private readonly RunResident[] _residents;
        private readonly LayoutClearance _clearance;
        private readonly Func<float3, bool> _isStandable;
        private readonly float3[] _currentDirections;
        private readonly float3[] _currentFacings;
        private readonly ResidentWander[] _wander;
        private readonly float3[] _settlementAnchors;
        private readonly float[] _settlementMaxReach;
        private long _lastStepMs = long.MinValue;
        private RunProps _props;

        internal RunPopulace(NpcRace primary, NpcRace secondary, SettlementPopulace[] settlements, RunResident[] residents,
            float radius, LayoutClearance clearance, Func<float3, bool> isStandable)
        {
            PrimaryRace = primary;
            SecondaryRace = secondary;
            Settlements = settlements;
            Residents = residents;
            _residents = residents;
            _radius = radius;
            _clearance = clearance;
            _isStandable = isStandable;
            _currentDirections = new float3[residents.Length];
            _currentFacings = new float3[residents.Length];
            _wander = new ResidentWander[residents.Length];
            _settlementAnchors = new float3[settlements.Length];
            _settlementMaxReach = new float[settlements.Length];
            for (int i = 0; i < residents.Length; i++)
            {
                _currentDirections[i] = residents[i].Direction;
                _currentFacings[i] = residents[i].Facing;
                _wander[i] = new ResidentWander
                {
                    RouteStep = 1,
                    ResumeMs = Unscheduled,
                    SlideSide = 1,
                    Rng = new Pcg32(residents[i].Seed, 'W'),
                };
            }

            RebuildSettlementBounds();
        }

        private void RebuildSettlementBounds()
        {
            for (int s = 0; s < Settlements.Count; s++)
            {
                SettlementPopulace sp = Settlements[s];
                int count = sp.ResidentCount;
                if (count <= 0)
                {
                    _settlementAnchors[s] = float3.zero;
                    _settlementMaxReach[s] = -1f;
                    continue;
                }

                int first = sp.FirstResident;
                float3 anchor = _currentDirections[first];
                float maxDistSq = 0f;
                for (int i = first + 1; i < first + count; i++)
                {
                    float dSq = math.distancesq(anchor, _currentDirections[i]);
                    if (dSq > maxDistSq) maxDistSq = dSq;
                }

                _settlementAnchors[s] = anchor;
                _settlementMaxReach[s] = math.sqrt(maxDistSq) + 1e-5f;
            }
        }

        /// <summary>Race most of the planet's settlements are built by.</summary>
        /// <remarks>Pre: none. Post: defined. Side effects: none.</remarks>
        public NpcRace PrimaryRace { get; }

        /// <summary>The planet's usual second race.</summary>
        /// <remarks>Pre: none. Post: defined, != PrimaryRace. Side effects: none.</remarks>
        public NpcRace SecondaryRace { get; }

        /// <summary>One entry per inhabited settlement (everything but Ruins and Lair), in RunLayout order.</summary>
        /// <remarks>Pre: none. Post: ascending Settlement. Side effects: none.</remarks>
        public IReadOnlyList<SettlementPopulace> Settlements { get; }

        /// <summary>All residents, grouped by settlement in Settlements order.</summary>
        /// <remarks>Pre: none. Post: Residents[FirstResident .. +ResidentCount) belong to that settlement. Side effects: none.</remarks>
        public IReadOnlyList<RunResident> Residents { get; }

        /// <summary>Makes residents walk round the settlement props' footprints.</summary>
        /// <remarks>
        /// REQ: everyday-objects.md#擺設點 — props stand at the doors residents step out of.
        /// Pre: props non-null and planned from this populace; called at most once, before the first Step.
        /// Post: Step keeps every resident clear of every Floor prop footprint (destroyed ones too, like destroyed
        ///       buildings). Side effects: stores props.
        /// </remarks>
        public void AttachProps(RunProps props)
        {
            Contract.Requires(props != null, "props must not be null");
            Contract.Requires(_props == null && _lastStepMs == long.MinValue, "attach once, before the first Step");
            _props = props;
        }

        /// <summary>Monotonic count of <see cref="Step"/> calls completed; views check this to avoid redundant updates.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int StepVersion { get; private set; }

        /// <summary>Live unit direction of resident <paramref name="residentIndex"/> (equals <see cref="RunResident.Direction"/> before stepping).</summary>
        /// <remarks>Pre: 0 &lt;= residentIndex &lt; Residents.Count. Post: unit length. Side effects: none.</remarks>
        public float3 CurrentDirection(int residentIndex)
        {
            Contract.Requires(residentIndex >= 0 && residentIndex < _residents.Length, "residentIndex out of range");
            return _currentDirections[residentIndex];
        }

        /// <summary>Live unit tangent facing of resident <paramref name="residentIndex"/>.</summary>
        /// <remarks>Pre: 0 &lt;= residentIndex &lt; Residents.Count. Post: unit length, tangent to CurrentDirection. Side effects: none.</remarks>
        public float3 CurrentFacing(int residentIndex)
        {
            Contract.Requires(residentIndex >= 0 && residentIndex < _residents.Length, "residentIndex out of range");
            return _currentFacings[residentIndex];
        }

        /// <summary>
        /// Advances every resident along its <see cref="NpcDuty"/> within its settlement boundary.
        /// REQ: docs/design/characters.md#職業與聚落職務 — NPCs never leave their inhabited settlement.
        /// </summary>
        /// <remarks>
        /// Pre: nowMs &gt;= 0 and strictly greater than previous Step's nowMs; 0 &lt; dtMs &lt;= 1000.
        /// Post: CurrentDirection(i) stays on standable ground, outside building footprints, within WanderRadiusMm of
        ///       home, and strictly contained in resident i's settlement; StepVersion increments by 1.
        /// Side effects: updates live resident directions, facings and per-resident wander RNG streams.
        /// </remarks>
        public void Step(long nowMs, int dtMs)
        {
            Contract.Requires(nowMs >= 0 && nowMs > _lastStepMs, "nowMs must be >= 0 and strictly increasing");
            Contract.Requires(dtMs > 0 && dtMs <= 1000, "dtMs must be 1..1000");
            _lastStepMs = nowMs;

            for (int i = 0; i < _residents.Length; i++)
            {
                StepResident(i, nowMs, dtMs);
            }

            RebuildSettlementBounds();
            StepVersion++;
        }

        /// <summary>True when a body of radius <paramref name="clearanceM"/> centred at <paramref name="direction"/> would overlap a resident.</summary>
        /// <remarks>
        /// REQ: characters.md#路人-npc (規則層實體，有碰撞).
        /// Pre: direction finite and non-zero (normalized internally); clearanceM finite and ≥ 0.
        /// Post: true iff some resident stands within clearanceM + PopulacePlanner.BodyRadiusM (chord distance at the
        ///       planet's radius). Side effects: none.
        /// </remarks>
        public bool IsBlocked(float3 direction, float clearanceM)
        {
            Contract.Requires(math.all(math.isfinite(direction)) && math.lengthsq(direction) > 0f,
                "direction must be finite and non-zero");
            Contract.Requires(math.isfinite(clearanceM) && clearanceM >= 0f, "clearanceM must be finite and >= 0");
            float3 d = math.normalize(direction);
            float reach = (clearanceM + PopulacePlanner.BodyRadiusM) / _radius;
            float reachSq = reach * reach;
            for (int s = 0; s < Settlements.Count; s++)
            {
                float maxReach = _settlementMaxReach[s];
                if (maxReach < 0f)
                {
                    continue;
                }

                float bound = maxReach + reach;
                if (math.distancesq(_settlementAnchors[s], d) > bound * bound)
                {
                    continue;
                }

                SettlementPopulace sp = Settlements[s];
                int end = sp.FirstResident + sp.ResidentCount;
                for (int i = sp.FirstResident; i < end; i++)
                {
                    if (math.distancesq(_currentDirections[i], d) < reachSq)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>Triggers a resident to flee away from <paramref name="threatDirection"/> for <see cref="FleeDurationMs"/> (P3-18, characters.md#路人-npc).</summary>
        /// <remarks>
        /// Pre: 0 &lt;= index &lt; Residents.Count; threatDirection finite and non-zero; nowMs &gt;= 0.
        /// Post: <see cref="IsFleeing"/> is true until nowMs + FleeDurationMs; resident abandons any active wander target.
        /// Side effects: mutates resident flee state.
        /// </remarks>
        public void TriggerFlee(int index, float3 threatDirection, long nowMs)
        {
            Contract.Requires(index >= 0 && index < _residents.Length, "resident index out of range");
            Contract.Requires(math.all(math.isfinite(threatDirection)) && math.lengthsq(threatDirection) > 0f,
                "threatDirection must be finite and non-zero");
            Contract.Requires(nowMs >= 0, "nowMs must be >= 0");
            ref ResidentWander w = ref _wander[index];
            w.FleeFromDir = math.normalize(threatDirection);
            w.FleeUntilMs = nowMs + FleeDurationMs;
            w.HasTarget = false;
        }

        /// <summary>Whether resident <paramref name="index"/> is currently fleeing at <paramref name="nowMs"/> (P3-18).</summary>
        /// <remarks>Pre: 0 &lt;= index &lt; Residents.Count; nowMs &gt;= 0. Post: pure. Side effects: none.</remarks>
        public bool IsFleeing(int index, long nowMs)
        {
            Contract.Requires(index >= 0 && index < _residents.Length, "resident index out of range");
            Contract.Requires(nowMs >= 0, "nowMs must be >= 0");
            return nowMs < _wander[index].FleeUntilMs;
        }

        private void StepResident(int index, long nowMs, int dtMs)
        {
            RunResident r = _residents[index];
            if (_clearance == null || _clearance.SettlementRadiusM(r.Settlement) <= 0f)
            {
                return;
            }

            NpcDutySpec spec = PopulacePlanner.DutySpecFor(r.Duty);
            float capM = r.WanderRadiusMm * 0.001f;
            ref ResidentWander w = ref _wander[index];
            if (nowMs < w.FleeUntilMs)
            {
                float3 up = _currentDirections[index];
                float3 away = Tangent(up, up - w.FleeFromDir, _currentFacings[index]);
                float arc = 10f / _radius;
                float3 fleeTarget = math.normalize(up * math.cos(arc) + away * math.sin(arc));
                Steer(index, r.Settlement, fleeTarget, FleeSpeedPermille, dtMs);
                return;
            }
            if ((spec.Mode == WanderMode.Shuttle || spec.Mode == WanderMode.Loop) && w.Route == null)
            {
                BuildRoute(index, in r, capM);
            }

            if (!w.HasTarget)
            {
                if (w.ResumeMs == Unscheduled)
                {
                    w.ResumeMs = nowMs + DrawPause(ref w.Rng, in r, in spec);
                    return;
                }

                if (nowMs < w.ResumeMs)
                {
                    return;
                }

                if (!TryPickTarget(index, in r, in spec, capM))
                {
                    w.ResumeMs = nowMs + DrawPause(ref w.Rng, in r, in spec);
                    return;
                }

                w.LegSpeedPermille = BoundedNormal.Sample(ref w.Rng, r.SpeedPermilleMean, spec.SpeedPermille.ActionSd,
                    spec.SpeedPermille.Min, spec.SpeedPermille.Max);
                w.LegRemainingMs = BoundedNormal.Sample(ref w.Rng, r.MoveMsMean, spec.MoveMs.ActionSd, spec.MoveMs.Min,
                    spec.MoveMs.Max);
                w.HasTarget = true;
            }

            float3 beforeDir = _currentDirections[index];
            float3 beforeFacing = _currentFacings[index];
            MoveResult res = Steer(index, r.Settlement, w.Target, w.LegSpeedPermille, dtMs);
            if (res != MoveResult.Blocked && ArcM(r.Direction, _currentDirections[index], _radius) > capM + ArriveM)
            {
                _currentDirections[index] = beforeDir;
                _currentFacings[index] = beforeFacing;
                res = MoveResult.Blocked;
            }

            w.LegRemainingMs -= dtMs;
            if (res == MoveResult.Arrived)
            {
                if (spec.Mode == WanderMode.Shuttle || spec.Mode == WanderMode.Loop)
                {
                    AdvanceRoute(ref w, spec.Mode);
                }

                w.HasTarget = false;
                w.ResumeMs = nowMs + DrawPause(ref w.Rng, in r, in spec);
            }
            else if (res == MoveResult.Blocked || w.LegRemainingMs <= 0)
            {
                if (res == MoveResult.Blocked && (spec.Mode == WanderMode.Shuttle || spec.Mode == WanderMode.Loop))
                {
                    AdvanceRoute(ref w, spec.Mode);
                }

                w.HasTarget = false;
                w.ResumeMs = nowMs + DrawPause(ref w.Rng, in r, in spec);
            }
        }

        private void BuildRoute(int index, in RunResident r, float capM)
        {
            ref ResidentWander w = ref _wander[index];
            var points = new List<float3>(3) { r.Direction };
            float3 prev = r.Direction;
            NpcDutySpec spec = PopulacePlanner.DutySpecFor(r.Duty);
            for (int k = 0; k < 2; k++)
            {
                if (TryPointInSettlement(ref w.Rng, r.Settlement, r.Direction, prev, capM, out float3 p))
                {
                    if (spec.Mode == WanderMode.Loop && k == 1 && !IsSegmentClear(r.Settlement, p, r.Direction))
                    {
                        continue;
                    }

                    points.Add(p);
                    prev = p;
                }
            }

            w.Route = points.ToArray();
            w.RouteIndex = (int)w.Rng.NextUInt((uint)w.Route.Length);
            w.RouteStep = w.Rng.NextUInt(2) == 0 ? 1 : -1;
        }

        private static void AdvanceRoute(ref ResidentWander w, WanderMode mode)
        {
            int n = w.Route.Length;
            if (n < 2)
            {
                return;
            }

            if (mode == WanderMode.Loop)
            {
                w.RouteIndex = (w.RouteIndex + w.RouteStep + n) % n;
                return;
            }

            int next = w.RouteIndex + w.RouteStep;
            if (next < 0 || next >= n)
            {
                w.RouteStep = -w.RouteStep;
                next = w.RouteIndex + w.RouteStep;
            }

            w.RouteIndex = next;
        }

        private bool TryPickTarget(int index, in RunResident r, in NpcDutySpec spec, float capM)
        {
            ref ResidentWander w = ref _wander[index];
            if (spec.Mode == WanderMode.Shuttle || spec.Mode == WanderMode.Loop)
            {
                if (w.Route == null || w.Route.Length < 2)
                {
                    return false;
                }

                w.Target = w.Route[w.RouteIndex];
                return true;
            }

            if (TryPointInSettlement(ref w.Rng, r.Settlement, r.Direction, _currentDirections[index], capM, out float3 target))
            {
                w.Target = target;
                return true;
            }

            return false;
        }

        private bool TryPointInSettlement(ref Pcg32 rng, int settlement, float3 center, float3 from, float radiusM,
            out float3 target)
        {
            for (int i = 0; i < WaypointRetries; i++)
            {
                target = WanderPoint(ref rng, center, radiusM);
                if (IsSegmentClear(settlement, from, target))
                {
                    return true;
                }
            }

            target = default;
            return false;
        }

        /// <summary>True when every sample along the great-circle arc from <paramref name="from"/> to <paramref name="to"/> clears walls and settlement bounds.</summary>
        /// <remarks>
        /// Pre: from and to finite and non-zero; settlement in [0, layout.Settlements.Count).
        /// Post: true iff sampled points along from → to (spaced ≤ 0.35 m, endpoints inclusive) stay on standable ground,
        ///       outside every building footprint by <see cref="WallClearanceM"/>, and inside <paramref name="settlement"/>.
        /// Side effects: invokes isStandable if configured.
        /// </remarks>
        public bool IsSegmentClear(int settlement, float3 from, float3 to)
        {
            Contract.Requires(math.all(math.isfinite(from)) && math.lengthsq(from) > 0f, "from must be finite and non-zero");
            Contract.Requires(math.all(math.isfinite(to)) && math.lengthsq(to) > 0f, "to must be finite and non-zero");
            if (_clearance == null || _clearance.SettlementRadiusM(settlement) <= 0f)
            {
                return false;
            }

            float3 a = math.normalize(from);
            float3 b = math.normalize(to);
            float distM = ArcM(a, b, _radius);
            int samples = math.max(1, (int)math.ceil(distM / SegmentSampleStepM));
            for (int s = 1; s <= samples; s++)
            {
                float t = (float)s / samples;
                float3 sum = math.lerp(a, b, t);
                float3 p = math.lengthsq(sum) > 1e-8f ? math.normalize(sum) : b;
                if (!IsPointClear(settlement, p))
                {
                    return false;
                }
            }

            return true;
        }

        private bool IsPointClear(int settlement, float3 p)
        {
            if (_isStandable != null && !_isStandable(p))
            {
                return false;
            }

            return !_clearance.IsInsideBuilding(p, WallClearanceM) &&
                   !_clearance.IsInsideSettlementBuildings(settlement, p, WallClearanceM) &&
                   (_props == null || !_props.IsBlocked(settlement, p, PopulacePlanner.BodyRadiusM)) &&
                   _clearance.IsContainedInSettlement(settlement, p, PopulacePlanner.BodyRadiusM);
        }

        private MoveResult Steer(int index, int settlement, float3 dest, int speedPermille, int dtMs)
        {
            float3 up = _currentDirections[index];
            float angle = math.acos(math.clamp(math.dot(up, dest), -1f, 1f));
            if (angle * _radius <= ArriveM)
            {
                return MoveResult.Arrived;
            }

            float speedMs = BaseWalkSpeedMs * (speedPermille / 1000f);
            float step = math.min(angle, speedMs * dtMs * 0.001f / _radius);
            float3 heading = Tangent(up, dest - up, _currentFacings[index]);
            float3 next = math.normalize(up * math.cos(step) + heading * math.sin(step));
            if (!CanStepTo(settlement, up, next))
            {
                if (!TrySlide(index, settlement, up, step, ref heading, ref next))
                {
                    return MoveResult.Blocked;
                }

                _currentDirections[index] = next;
                _currentFacings[index] = Tangent(next, heading, _currentFacings[index]);
                float left = math.acos(math.clamp(math.dot(next, dest), -1f, 1f));
                return left * _radius <= ArriveM ? MoveResult.Arrived : MoveResult.Moving;
            }

            _currentDirections[index] = next;
            _currentFacings[index] = Tangent(next, heading, _currentFacings[index]);
            return (angle - step) * _radius <= ArriveM ? MoveResult.Arrived : MoveResult.Moving;
        }

        private bool TrySlide(int index, int settlement, float3 up, float step, ref float3 heading, ref float3 next)
        {
            float3 left = math.cross(up, heading);
            ref ResidentWander w = ref _wander[index];
            for (int k = 0; k < 2; k++)
            {
                int sideSign = k == 0 ? w.SlideSide : -w.SlideSide;
                foreach (float2 turn in SlideTurns)
                {
                    float3 h = heading * turn.x + left * (turn.y * sideSign);
                    float3 n = math.normalize(up * math.cos(step) + h * math.sin(step));
                    if (CanStepTo(settlement, up, n))
                    {
                        heading = h;
                        next = n;
                        w.SlideSide = sideSign;
                        return true;
                    }
                }
            }

            return false;
        }

        private bool CanStepTo(int settlement, float3 from, float3 to)
        {
            float3 a = math.normalize(from);
            float3 b = math.normalize(to);
            if (!IsPointClear(settlement, a))
            {
                // If an edge-case resident spawned inside the extended WallClearanceM band, only block entering deeper.
                if (_isStandable != null && !_isStandable(b))
                {
                    return false;
                }

                if (_clearance.IsInsideBuilding(b, PopulacePlanner.BodyRadiusM) ||
                    _clearance.IsInsideSettlementBuildings(settlement, b, PopulacePlanner.BodyRadiusM))
                {
                    return false;
                }

                return _clearance.IsContainedInSettlement(settlement, b, PopulacePlanner.BodyRadiusM);
            }

            return IsSegmentClear(settlement, a, b);
        }

        private static int DrawPause(ref Pcg32 rng, in RunResident r, in NpcDutySpec spec) =>
            BoundedNormal.Sample(ref rng, r.PauseMsMean, spec.PauseMs.ActionSd, spec.PauseMs.Min, spec.PauseMs.Max);

        private float3 WanderPoint(ref Pcg32 rng, float3 center, float radiusM)
        {
            float theta = rng.NextFloat() * 2f * math.PI;
            float arc = radiusM * math.sqrt(rng.NextFloat()) / _radius;
            PlanetFrame f = PlanetFrame.FromUp(center);
            float3 heading = f.East * math.cos(theta) + f.North * math.sin(theta);
            return math.normalize(center * math.cos(arc) + heading * math.sin(arc));
        }

        private static float ArcM(float3 a, float3 b, float radius) =>
            math.atan2(math.length(math.cross(a, b)), math.dot(a, b)) * radius;

        private static float3 Tangent(float3 up, float3 v, float3 fallback)
        {
            float3 t = v - math.dot(v, up) * up;
            float len = math.length(t);
            if (len > 1e-6f)
            {
                return t / len;
            }

            t = fallback - math.dot(fallback, up) * up;
            len = math.length(t);
            return len > 1e-6f ? t / len : PlanetFrame.FromUp(up).North;
        }
    }
}
