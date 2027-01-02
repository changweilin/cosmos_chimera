using System;
using Cosmimera.Core.Contracts;
using Cosmimera.Creatures;
using Cosmimera.WorldGen;

namespace Cosmimera.Lobby
{
    /// <summary>Fast-travel capability tier unlocked by main-story progress or field utility.</summary>
    /// <remarks>Pre: none. Post: ordered enum (0 &lt; 1 &lt; 2). Side effects: none.</remarks>
    public enum FastTravelTier
    {
        Locked = 0,
        SettlementToSettlement = 1,
        WildernessAndCrossPlanet = 2,
    }

    /// <summary>Reason why a fast-travel or cross-planet teleport request was denied.</summary>
    /// <remarks>Pre: none. Post: None indicates allowed; other values describe the blocking condition. Side effects: none.</remarks>
    public enum FastTravelRefusal
    {
        None = 0,
        Locked = 1,
        RequiresSettlement = 2,
        InCombat = 3,
        InTrainerBattle = 4,
        InIndoorDungeon = 5,
        BeginnerQuestLocked = 6,
        TargetNotDiscovered = 7,
        RequiresDive = 8,
        AlreadyOnTargetPlanet = 9,
    }

    /// <summary>
    /// Pure rules governing early Mother Planet settlement-to-settlement fast travel (#2 Tribe) and
    /// Tier 2 "Migratory Return" upgrade (#4 Town: wilderness recall + Mother Planet ↔ Cradle Moon travel).
    /// REQ: docs/design/lobby-meta.md#母星球, docs/design/field-utilities.md#水域與垂直空間通行 (GD-06).
    /// </summary>
    /// <remarks>
    /// Pre: non-null progress snapshot and defined enums.
    /// Post: deterministic tier and refusal evaluations.
    /// Side effects: none (pure).
    /// </remarks>
    public static class FastTravelRules
    {
        /// <summary>Computes the player's currently unlocked fast-travel tier.</summary>
        /// <remarks>
        /// Pre: progress != null.
        /// Post: WildernessAndCrossPlanet when MigratoryReturnDone or modifiers.CanReturnVillage;
        ///       SettlementToSettlement when hasReachedSettlement2, gatekeeper #2 defeated, or FoodQuestDone;
        ///       otherwise Locked.
        /// Side effects: none.
        /// </remarks>
        public static FastTravelTier UnlockedTier(
            StoryProgressSnapshot progress,
            in TeamUtilityModifiers modifiers,
            bool hasReachedSettlement2 = false)
        {
            Contract.Requires(progress != null, "progress must be non-null");

            if (progress.MigratoryReturnDone || modifiers.CanReturnVillage)
            {
                return FastTravelTier.WildernessAndCrossPlanet;
            }

            if (hasReachedSettlement2 || progress.HasDefeatedGatekeeper(1) || progress.FoodQuestDone)
            {
                return FastTravelTier.SettlementToSettlement;
            }

            return FastTravelTier.Locked;
        }

        /// <summary>Evaluates whether the player may teleport to a settlement on the current planet.</summary>
        /// <remarks>
        /// Pre: tier and targetDomain are defined enum values.
        /// Post: returns FastTravelRefusal.None iff every precondition is met; otherwise returns the primary refusal reason.
        /// Side effects: none.
        /// </remarks>
        public static FastTravelRefusal CanTeleportToSettlement(
            FastTravelTier tier,
            bool inSafeZone,
            bool inCombat,
            bool inTrainerBattle,
            bool inIndoorDungeon,
            bool isBeginnerQuest,
            SettlementDomain targetDomain,
            bool isTargetDiscovered,
            bool canDive)
        {
            Contract.Requires(Enum.IsDefined(typeof(FastTravelTier), tier), "tier must be defined");
            Contract.Requires(Enum.IsDefined(typeof(SettlementDomain), targetDomain), "targetDomain must be defined");

            if (isBeginnerQuest) return FastTravelRefusal.BeginnerQuestLocked;
            if (tier == FastTravelTier.Locked) return FastTravelRefusal.Locked;
            if (inCombat) return FastTravelRefusal.InCombat;
            if (inTrainerBattle) return FastTravelRefusal.InTrainerBattle;
            if (inIndoorDungeon) return FastTravelRefusal.InIndoorDungeon;
            if (tier == FastTravelTier.SettlementToSettlement && !inSafeZone) return FastTravelRefusal.RequiresSettlement;
            if (!isTargetDiscovered) return FastTravelRefusal.TargetNotDiscovered;
            if (targetDomain == SettlementDomain.DeepSea && !canDive) return FastTravelRefusal.RequiresDive;
            return FastTravelRefusal.None;
        }

        /// <summary>Evaluates whether the player may travel between Mother Planet and Cradle Moon.</summary>
        /// <remarks>
        /// Pre: tier is a defined enum value.
        /// Post: returns FastTravelRefusal.None iff Tier 2 is unlocked, tutorial is done, not locked/in battle/indoor,
        ///       and not already on the destination celestial body.
        /// Side effects: none.
        /// </remarks>
        public static FastTravelRefusal CanTravelCrossPlanet(
            FastTravelTier tier,
            bool tutorialDone,
            bool inCombat,
            bool inTrainerBattle,
            bool inIndoorDungeon,
            bool isBeginnerQuest,
            bool alreadyOnTargetPlanet)
        {
            Contract.Requires(Enum.IsDefined(typeof(FastTravelTier), tier), "tier must be defined");

            if (isBeginnerQuest || !tutorialDone) return FastTravelRefusal.BeginnerQuestLocked;
            if (tier < FastTravelTier.WildernessAndCrossPlanet) return FastTravelRefusal.Locked;
            if (inCombat) return FastTravelRefusal.InCombat;
            if (inTrainerBattle) return FastTravelRefusal.InTrainerBattle;
            if (inIndoorDungeon) return FastTravelRefusal.InIndoorDungeon;
            if (alreadyOnTargetPlanet) return FastTravelRefusal.AlreadyOnTargetPlanet;
            return FastTravelRefusal.None;
        }
    }
}
