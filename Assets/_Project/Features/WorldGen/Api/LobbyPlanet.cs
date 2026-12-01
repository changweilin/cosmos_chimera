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
