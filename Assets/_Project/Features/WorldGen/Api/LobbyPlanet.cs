using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using Unity.Mathematics;

namespace Cosmimera.WorldGen
{
    /// <summary>Required companion gatekeeper battle before entering each numbered settlement on the lobby planet.</summary>
    /// <remarks>
    /// REQ: docs/design/lobby-meta.md#地球大廳.
    /// Pre: none. Post: defined gatekeeper role. Side effects: none.
    /// </remarks>
    public enum LobbyGatekeeper
    {
        None = 0,
        Friend = 1,
        Rival = 2,
    }

    /// <summary>One race entry and its permille share in a Mother Planet settlement's population.</summary>
    /// <remarks>
    /// REQ: docs/design/lobby-meta.md#母星球-9-座聚落、守關對戰與一週目主線動線.
    /// Pre: race defined; permille in (0, 1000].
    /// Post: immutable; Race and Permille equal the constructor arguments.
    /// Side effects: none.
    /// </remarks>
    public readonly struct LobbyRaceShare
    {
        /// <summary>Creates a race share entry.</summary>
        /// <remarks>
        /// Pre: race defined; permille in (0, 1000].
        /// Post: Race == race; Permille == permille.
        /// Side effects: none.
        /// </remarks>
        public LobbyRaceShare(NpcRace race, int permille)
        {
            Contract.Requires(Enum.IsDefined(typeof(NpcRace), race), "race must be defined");
            Contract.Requires(permille > 0 && permille <= 1000, "permille must be in (0, 1000]");
            Race = race;
            Permille = permille;
        }

        /// <summary>Resident race.</summary>
        /// <remarks>Pre: none. Post: defined NpcRace. Side effects: none.</remarks>
        public NpcRace Race { get; }

        /// <summary>Target population share in permille (out of 1000).</summary>
        /// <remarks>Pre: none. Post: in (0, 1000]. Side effects: none.</remarks>
        public int Permille { get; }
    }

    /// <summary>Fixed cultural, architectural, era and populace profile for one numbered Mother Planet settlement.</summary>
    /// <remarks>
    /// REQ: docs/design/lobby-meta.md#母星球-9-座聚落、守關對戰與一週目主線動線.
    /// Pre: built through constructor with valid settlementIndex (0..8), eras, mix weights, and raceShares summing to 1000.
    /// Post: immutable culture descriptor.
    /// Side effects: none.
    /// </remarks>
    public readonly struct LobbySettlementCulture
    {
        /// <summary>Creates a Mother Planet settlement culture profile.</summary>
        /// <remarks>
        /// Pre: settlementIndex in [0, 8]; primaryTraditionPlanetId and secondaryRegionPlanetId non-empty;
        ///      primaryEra and secondaryEra defined; if tertiaryRegionPlanetId != null then tertiaryEra.HasValue and defined;
        ///      mixWeight in [0, 1]; tertiaryShare in [0, 0.5]; raceShares non-null, non-empty, summing to 1000.
        /// Post: properties equal constructor arguments.
        /// Side effects: none.
        /// </remarks>
        public LobbySettlementCulture(
            int settlementIndex,
            string primaryTraditionPlanetId,
            string secondaryRegionPlanetId,
            string tertiaryRegionPlanetId,
            WorldEra primaryEra,
            WorldEra secondaryEra,
            WorldEra? tertiaryEra,
            float mixWeight,
            float tertiaryShare,
            IReadOnlyList<LobbyRaceShare> raceShares)
        {
            Contract.Requires(settlementIndex >= 0 && settlementIndex < 9, "settlementIndex must be within 0..8");
            Contract.Requires(!string.IsNullOrEmpty(primaryTraditionPlanetId), "primaryTraditionPlanetId required");
            Contract.Requires(!string.IsNullOrEmpty(secondaryRegionPlanetId), "secondaryRegionPlanetId required");
            Contract.Requires(Enum.IsDefined(typeof(WorldEra), primaryEra), "primaryEra must be defined");
            Contract.Requires(Enum.IsDefined(typeof(WorldEra), secondaryEra), "secondaryEra must be defined");
            Contract.Requires(tertiaryRegionPlanetId == null || (tertiaryEra.HasValue && Enum.IsDefined(typeof(WorldEra), tertiaryEra.Value)),
                "tertiaryEra must be defined when tertiaryRegionPlanetId is set");
            Contract.Requires(mixWeight >= 0f && mixWeight <= 1f, "mixWeight must be in [0, 1]");
            Contract.Requires(tertiaryShare >= 0f && tertiaryShare <= 0.5f, "tertiaryShare must be in [0, 0.5]");
            Contract.Requires(raceShares != null && raceShares.Count > 0, "raceShares must be non-empty");
            int sum = 0;
            for (int i = 0; i < raceShares.Count; i++)
            {
                sum += raceShares[i].Permille;
            }
            Contract.Requires(sum == 1000, "raceShares permilles must sum to 1000");

            SettlementIndex = settlementIndex;
            PrimaryTraditionPlanetId = primaryTraditionPlanetId;
            SecondaryRegionPlanetId = secondaryRegionPlanetId;
            TertiaryRegionPlanetId = tertiaryRegionPlanetId;
            PrimaryEra = primaryEra;
            SecondaryEra = secondaryEra;
            TertiaryEra = tertiaryEra;
            MixWeight = mixWeight;
            TertiaryShare = tertiaryShare;
            RaceShares = raceShares;
        }

        /// <summary>Zero-based Mother Planet settlement index (0..8).</summary>
        /// <remarks>Pre: none. Post: in [0, 8]. Side effects: none.</remarks>
        public int SettlementIndex { get; }

        /// <summary>Planet type id providing the settlement's primary architectural/costume tradition.</summary>
        /// <remarks>Pre: none. Post: non-empty. Side effects: none.</remarks>
        public string PrimaryTraditionPlanetId { get; }

        /// <summary>Planet type id providing the settlement's secondary architectural/costume style.</summary>
        /// <remarks>Pre: none. Post: non-empty. Side effects: none.</remarks>
        public string SecondaryRegionPlanetId { get; }

        /// <summary>Optional planet type id providing the settlement's tertiary style (null when unused).</summary>
        /// <remarks>Pre: none. Post: null or non-empty. Side effects: none.</remarks>
        public string TertiaryRegionPlanetId { get; }

        /// <summary>Primary cultural timeline era of the settlement.</summary>
        /// <remarks>Pre: none. Post: defined WorldEra. Side effects: none.</remarks>
        public WorldEra PrimaryEra { get; }

        /// <summary>Secondary cultural timeline era blended into the settlement.</summary>
        /// <remarks>Pre: none. Post: defined WorldEra. Side effects: none.</remarks>
        public WorldEra SecondaryEra { get; }

        /// <summary>Optional tertiary cultural timeline era (non-null when <see cref="TertiaryRegionPlanetId"/> is set).</summary>
        /// <remarks>Pre: none. Post: null or defined WorldEra. Side effects: none.</remarks>
        public WorldEra? TertiaryEra { get; }

        /// <summary>Mean blend weight toward secondary/tertiary styles in [0, 1].</summary>
        /// <remarks>Pre: none. Post: in [0, 1]. Side effects: none.</remarks>
        public float MixWeight { get; }

        /// <summary>Share of borrowed traits drawn from the tertiary style instead of the secondary in [0, 0.5].</summary>
        /// <remarks>Pre: none. Post: in [0, 0.5]. Side effects: none.</remarks>
        public float TertiaryShare { get; }

        /// <summary>Ordered target race distribution summing to 1000 permille.</summary>
        /// <remarks>Pre: none. Post: non-empty list summing to 1000. Side effects: none.</remarks>
        public IReadOnlyList<LobbyRaceShare> RaceShares { get; }
    }

    /// <summary>
    /// Immutable constants and rules describing the fixed single-player lobby planet (mother planet, R = 2560 m).
    /// REQ: docs/design/lobby-meta.md#地球大廳.
    /// </summary>
    /// <remarks>
    /// Pre: none. Post: constants only; every derived dimension flows from <see cref="RadiusM"/>.
    /// Side effects: none.
    /// </remarks>
    public static class LobbyPlanet
    {
        /// <summary>Sea-level radius of the fixed lobby planet (m) — 2× Supergiant (82.4 km²).</summary>
        /// <remarks>Pre: none. Post: constant 2560 m within PlanetConfig.MaxSupportedRadius. Side effects: none.</remarks>
        public const float RadiusM = 2560f;

        /// <summary>Fixed deterministic seed of the single-player lobby planet.</summary>
        /// <remarks>Pre: none. Post: constant non-zero seed. Side effects: none.</remarks>
        public const ulong Seed = 20261121UL;

        /// <summary>Default planet type id used for the lobby planet's climate, sky and vegetation palette.</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const string PlanetTypeId = "verdant_planet";

        /// <summary>Angular half-extent (rad) of each of the 24 landform stamps (≈ 717 m half-width at R = 2560 m).</summary>
        /// <remarks>Pre: none. Post: constant in (0, 0.6]. Side effects: none.</remarks>
        public const float StampHalfAngleRad = 0.28f;

        /// <summary>
        /// Fixed ordered roster of the 9 major settlements (#1..#9) on the lobby planet:
        /// #1 Town (landing) → #2 Tribe (food) → #3 City (5 trials) → #4 Town (migratory return) →
        /// #5 CityState (weapons) → #6 Town (armor) → #7 City (3 trials) → #8 Tribe (north pole eternal day, light trial) →
        /// #9 Tribe (south pole eternal night, shadow trial &amp; rival finale).
        /// </summary>
        /// <remarks>
        /// Pre: none. Post: length 9 (3 Towns, 3 Tribes, 2 Cities, 1 CityState); index 0 is the landing Town (#1).
        /// Side effects: none.
        /// </remarks>
        public static readonly IReadOnlyList<SettlementKind> SettlementRoster = new[]
        {
            SettlementKind.Town,      // #1 1號小鎮
            SettlementKind.Tribe,     // #2 2號部落
            SettlementKind.City,      // #3 3號城市
            SettlementKind.Town,      // #4 4號小鎮
            SettlementKind.CityState, // #5 5號城邦
            SettlementKind.Town,      // #6 6號小鎮
            SettlementKind.City,      // #7 7號城市
            SettlementKind.Tribe,     // #8 8號部落（北極永晝）
            SettlementKind.Tribe,     // #9 9號部落（南極永夜）
        };

        /// <summary>
        /// Fixed ordered cultural profiles for the 9 Mother Planet settlements (#1..#9), referencing distinct
        /// real-world regions and historical/futuristic eras with #7 serving as the interstellar freeport.
        /// </summary>
        /// <remarks>
        /// REQ: docs/design/lobby-meta.md#母星球-9-座聚落、守關對戰與一週目主線動線.
        /// Pre: none. Post: length 9; SettlementIndex == i for each entry i in 0..8; RaceShares sum to 1000.
        /// Side effects: none.
        /// </remarks>
        public static readonly IReadOnlyList<LobbySettlementCulture> SettlementCultures = new[]
        {
            // #1 1號小鎮：東亞・江戶末期～明治初海港宿場
            new LobbySettlementCulture(0, "twilight_planet", "verdant_planet", "storm_planet",
                WorldEra.AgeOfSail, WorldEra.ClassicalEmpire, WorldEra.AetherSteam, 0.30f, 0.15f,
                new[]
                {
                    new LobbyRaceShare(NpcRace.Human, 800),
                    new LobbyRaceShare(NpcRace.Merfolk, 120),
                    new LobbyRaceShare(NpcRace.Shrimpfolk, 80),
                }),
            // #2 2號部落：北美洲・太平洋西北岸原住民峽灣木構部落（當代融合）
            new LobbySettlementCulture(1, "ice_crystal_planet", "storm_planet", "verdant_planet",
                WorldEra.StoneTotem, WorldEra.BronzeHeroic, WorldEra.ClassicalEmpire, 0.25f, 0.12f,
                new[]
                {
                    new LobbyRaceShare(NpcRace.Human, 750),
                    new LobbyRaceShare(NpcRace.Werewolf, 150),
                    new LobbyRaceShare(NpcRace.Avian, 100),
                }),
            // #3 3號城市：南美洲・安地斯高地古都（印加庫斯科×銀礦商都）
            new LobbySettlementCulture(2, "lava_planet", "storm_planet", "mineral_planet",
                WorldEra.ClassicalEmpire, WorldEra.AgeOfSail, WorldEra.BronzeHeroic, 0.35f, 0.20f,
                new[]
                {
                    new LobbyRaceShare(NpcRace.Human, 700),
                    new LobbyRaceShare(NpcRace.Dwarf, 100),
                    new LobbyRaceShare(NpcRace.Elf, 80),
                    new LobbyRaceShare(NpcRace.Lizardfolk, 60),
                    new LobbyRaceShare(NpcRace.Avian, 60),
                }),
            // #4 4號小鎮：大洋洲／東南亞・大航海星象風帆台地
            new LobbySettlementCulture(3, "ocean_planet", "twilight_planet", "verdant_planet",
                WorldEra.AgeOfSail, WorldEra.Solarpunk, WorldEra.ClassicalEmpire, 0.30f, 0.15f,
                new[]
                {
                    new LobbyRaceShare(NpcRace.Human, 700),
                    new LobbyRaceShare(NpcRace.Avian, 180),
                    new LobbyRaceShare(NpcRace.Simian, 120),
                }),
            // #5 5號城邦：歐洲・19世紀工業革命／維多利亞重工鑄造城邦
            new LobbySettlementCulture(4, "verdant_planet", "lava_planet", "mineral_planet",
                WorldEra.AetherSteam, WorldEra.DieselIron, WorldEra.AgeOfSail, 0.35f, 0.22f,
                new[]
                {
                    new LobbyRaceShare(NpcRace.Human, 550),
                    new LobbyRaceShare(NpcRace.Dwarf, 200),
                    new LobbyRaceShare(NpcRace.Goblin, 130),
                    new LobbyRaceShare(NpcRace.Automaton, 120),
                }),
            // #6 6號小鎮：南亞・古典～前工業染織花園市鎮
            new LobbySettlementCulture(5, "radiant_planet", "verdant_planet", "twilight_planet",
                WorldEra.MedievalHighFantasy, WorldEra.AgeOfSail, WorldEra.ClassicalEmpire, 0.30f, 0.15f,
                new[]
                {
                    new LobbyRaceShare(NpcRace.Human, 750),
                    new LobbyRaceShare(NpcRace.Elf, 100),
                    new LobbyRaceShare(NpcRace.Angel, 80),
                    new LobbyRaceShare(NpcRace.Simian, 70),
                }),
            // #7 7號城市（星際城市）：高原藏族版沙漠星際自由港 ＋ 東京富士美學 ＋ 新加坡濱海灣盛況（50% 非人類類人族群）
            new LobbySettlementCulture(6, "metal_planet", "mineral_planet", "twilight_planet",
                WorldEra.SpaceOpera, WorldEra.NearOrbit, WorldEra.Solarpunk, 0.38f, 0.25f,
                new[]
                {
                    new LobbyRaceShare(NpcRace.Human, 500),
                    new LobbyRaceShare(NpcRace.Starborn, 150),
                    new LobbyRaceShare(NpcRace.Android, 150),
                    new LobbyRaceShare(NpcRace.Elf, 80),
                    new LobbyRaceShare(NpcRace.Angel, 60),
                    new LobbyRaceShare(NpcRace.Vampire, 60),
                }),
            // #8 8號部落：極地／北歐・維京～近代白夜海岸漁港
            new LobbySettlementCulture(7, "storm_planet", "ice_crystal_planet", "twilight_planet",
                WorldEra.BronzeHeroic, WorldEra.MedievalHighFantasy, WorldEra.StoneTotem, 0.40f, 0.15f,
                new[]
                {
                    new LobbyRaceShare(NpcRace.Human, 650),
                    new LobbyRaceShare(NpcRace.Werewolf, 150),
                    new LobbyRaceShare(NpcRace.Merfolk, 120),
                    new LobbyRaceShare(NpcRace.Angel, 80),
                }),
            // #9 9號部落：非洲高地・遠古巨石／星夜觀象部落
            new LobbySettlementCulture(8, "gale_planet", "lava_planet", "mineral_planet",
                WorldEra.MythicDawn, WorldEra.BronzeHeroic, WorldEra.StoneTotem, 0.35f, 0.15f,
                new[]
                {
                    new LobbyRaceShare(NpcRace.Human, 650),
                    new LobbyRaceShare(NpcRace.Tengu, 130),
                    new LobbyRaceShare(NpcRace.Oxhead, 80),
                    new LobbyRaceShare(NpcRace.Horseface, 70),
                    new LobbyRaceShare(NpcRace.Vampire, 70),
                }),
        };

        /// <summary>Returns the fixed cultural profile for Mother Planet settlement <paramref name="settlementIndex"/> (0..8).</summary>
        /// <remarks>
        /// Pre: 0 &lt;= settlementIndex &lt; SettlementCultures.Count (9).
        /// Post: result.SettlementIndex == settlementIndex.
        /// Side effects: none.
        /// </remarks>
        public static LobbySettlementCulture CultureForSettlement(int settlementIndex)
        {
            Contract.Requires(settlementIndex >= 0 && settlementIndex < SettlementCultures.Count,
                "settlementIndex must be within 0..8");
            return SettlementCultures[settlementIndex];
        }

        /// <summary>Returns the companion gatekeeper battle required before entering settlement <paramref name="settlementIndex"/> (0..8).</summary>
        /// <remarks>
        /// Pre: 0 &lt;= settlementIndex &lt; SettlementRoster.Count (9).
        /// Post: index 0 (#1 Town) → None (rival battle already took place in beginner quest);
        ///       indices 1/3/5/7 (#2/#4/#6/#8) → Friend; indices 2/4/6/8 (#3/#5/#7/#9) → Rival.
        /// Side effects: none.
        /// </remarks>
        public static LobbyGatekeeper GatekeeperForSettlement(int settlementIndex)
        {
            Contract.Requires(settlementIndex >= 0 && settlementIndex < SettlementRoster.Count,
                "settlementIndex must be within 0..8");
            if (settlementIndex == 0)
            {
                return LobbyGatekeeper.None;
            }

            return (settlementIndex % 2) == 1 ? LobbyGatekeeper.Friend : LobbyGatekeeper.Rival;
        }

        /// <summary>Returns the 0-based hub settlement index around which <paramref name="terrainId"/> is placed on the lobby planet.</summary>
        /// <remarks>
        /// Pre: terrainId is a canonical or alias id in <see cref="AdvancedTerrains"/>.
        /// Post: 2 (#3 City) for metal/wood/water/fire/earth; 6 (#7 City) for ice/thunder/wind;
        ///       7 (#8 Tribe, North Pole) for light (temple); 8 (#9 Tribe, South Pole) for shadow (labyrinth).
        /// Side effects: none.
        /// </remarks>
        public static int HubSettlementIndexForTerrain(string terrainId)
        {
            Contract.Requires(!string.IsNullOrEmpty(terrainId), "terrainId must be non-empty");
            bool known = AdvancedTerrains.TryGet(terrainId, out AdvancedTerrainSpec spec);
            Contract.Requires(known, "unknown advanced terrain: " + terrainId);
            switch (spec.Id)
            {
                case "laboratory":
                case "rainforest":
                case "deep_sea":
                case "volcano":
                case "cave":
                    return 2; // #3 3號城市
                case "ice_cap":
                case "tower":
                case "space":
                    return 6; // #7 7號城市
                case "temple":
                    return 7; // #8 8號部落（北極永晝・光神廟）
                case "labyrinth":
                    return 8; // #9 9號部落（南極永夜・影迷宮）
                default:
                    throw new ArgumentOutOfRangeException(nameof(terrainId), spec.Id, "unmapped advanced terrain hub");
            }
        }

        /// <summary>Fixed wild BOSS level on Cradle Moon after returning via Migratory Return.</summary>
        /// <remarks>Pre: none. Post: constant 10. Side effects: none.</remarks>
        public const int CradleWildBossLevel = 10;

        /// <summary>Fixed wild and dungeon BOSS level for each planet tier on the Mother Planet and Cradle Moon.</summary>
        /// <remarks>
        /// REQ: docs/design/lobby-meta.md#地球大廳.
        /// Pre: size is a defined PlanetSize (Asteroid..Supergiant).
        /// Post: Asteroid → 14, Moon → 28, Planet → 48, Supergiant → 68.
        /// Side effects: none.
        /// </remarks>
        public static int BossLevelForSize(PlanetSize size)
        {
            Contract.Requires(Enum.IsDefined(typeof(PlanetSize), size), "size must be defined");
            return size switch
            {
                PlanetSize.Asteroid => 14,
                PlanetSize.Moon => 28,
                PlanetSize.Planet => 48,
                PlanetSize.Supergiant => 68,
                _ => throw new ArgumentOutOfRangeException(nameof(size), size, "unsupported planet size"),
            };
        }
    }

    /// <summary>One fixed tiered wild BOSS lair on the Mother Planet (LobbyPlanet).</summary>
    /// <remarks>
    /// REQ: docs/design/lobby-meta.md#地球大廳.
    /// Pre: produced by <see cref="LobbyPlanetPlanner.BuildWildBosses"/>. Post: immutable. Side effects: none.
    /// </remarks>
    public readonly struct LobbyWildBossSpec
    {
        internal LobbyWildBossSpec(int index, int region, int hubSettlementIndex, PlanetSize tierSize,
            CreatureStage stage, bool overloaded, int level, bool isDoubleBattle, float3 direction,
            string creatureId, string buddyCreatureId)
        {
            Index = index;
            Region = region;
            HubSettlementIndex = hubSettlementIndex;
            TierSize = tierSize;
            Stage = stage;
            Overloaded = overloaded;
            Level = level;
            IsDoubleBattle = isDoubleBattle;
            Direction = direction;
            CreatureId = creatureId;
            BuddyCreatureId = buddyCreatureId;
        }

        /// <summary>Zero-based tier index (0 = Asteroid/Juvenile .. 3 = Supergiant/Overload).</summary>
        /// <remarks>Pre: none. Post: 0..3. Side effects: none.</remarks>
        public int Index { get; }

        /// <summary>Region index holding this BOSS lair.</summary>
        /// <remarks>Pre: none. Post: valid region index. Side effects: none.</remarks>
        public int Region { get; }

        /// <summary>Associated ecological-ring hub settlement index (0..7).</summary>
        /// <remarks>Pre: none. Post: 0..7. Side effects: none.</remarks>
        public int HubSettlementIndex { get; }

        /// <summary>Planet tier determining loadout, BGM and capture-tier curve.</summary>
        /// <remarks>Pre: none. Post: defined PlanetSize. Side effects: none.</remarks>
        public PlanetSize TierSize { get; }

        /// <summary>Form stage of the BOSS (Juvenile, Adolescent or Adult).</summary>
        /// <remarks>Pre: none. Post: defined CreatureStage. Side effects: none.</remarks>
        public CreatureStage Stage { get; }

        /// <summary>True when the BOSS fights in Overload state (Tier 3 / Supergiant ring).</summary>
        /// <remarks>Pre: none. Post: true only for TierSize == Supergiant. Side effects: none.</remarks>
        public bool Overloaded { get; }

        /// <summary>Fixed wild BOSS level for this ring.</summary>
        /// <remarks>Pre: none. Post: BossLevelForSize(TierSize). Side effects: none.</remarks>
        public int Level { get; }

        /// <summary>True when this lair spawns a 2-unit double battle (2-choose-1 capture).</summary>
        /// <remarks>Pre: none. Post: true iff TierSize &gt;= PlanetSize.Planet. Side effects: none.</remarks>
        public bool IsDoubleBattle { get; }

        /// <summary>Unit sphere direction of the BOSS spawn point (dry land outside settlements).</summary>
        /// <remarks>Pre: none. Post: unit length. Side effects: none.</remarks>
        public float3 Direction { get; }

        /// <summary>Primary BOSS creature form id.</summary>
        /// <remarks>Pre: none. Post: non-empty id from the wild pool. Side effects: none.</remarks>
        public string CreatureId { get; }

        /// <summary>Partner BOSS creature form id when <see cref="IsDoubleBattle"/> is true; null otherwise.</summary>
        /// <remarks>Pre: none. Post: non-empty when IsDoubleBattle is true, else null. Side effects: none.</remarks>
        public string BuddyCreatureId { get; }
    }
}
