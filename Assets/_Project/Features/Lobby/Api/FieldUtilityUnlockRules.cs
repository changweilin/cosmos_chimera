using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;

namespace Cosmimera.Lobby
{
    /// <summary>
    /// Pure C# rules mapping all 80 <see cref="FieldUtility"/> skills to unlock and enhancement progression (GD-04):
    /// <list type="bullet">
    /// <item>46 base traversal/life utilities: usable immediately upon holding a creature with that utility; bound side quests unlock mastery enhancements and bonus recipes.</item>
    /// <item>10 terrain immunities (<c>Immune*</c>): gated by completing the matching terrain trial.</item>
    /// <item>24 crafting skills across 8 categories (<c>Craft*</c>): unlocked via Mother Planet settlements (#1–#6) or claiming a Homestead (all 8).</item>
    /// </list>
    /// REQ: docs/design/creatures.md#嚴格1主1被, docs/design/field-utilities.md, docs/design/crafting.md#製造擴充 (P4-11, GD-04).
    /// </summary>
    /// <remarks>
    /// Pre: defined <see cref="FieldUtility"/> values and non-null <see cref="StoryProgressSnapshot"/>.
    /// Post: deterministic out-of-combat unlock and enhancement gating; combat moves/traits remain usable regardless of unlock state.
    /// Side effects: none (pure).
    /// </remarks>
    public static class FieldUtilityUnlockRules
    {
        /// <summary>Total number of non-None field utilities (46 base + 10 trial immunities + 24 crafting).</summary>
        /// <remarks>Pre: none. Post: constant 80. Side effects: none.</remarks>
        public const int TotalFieldUtilities = 80;

        /// <summary>Total number of side-quest enhancement tracks (matches <see cref="SideQuestCatalog.All"/> count).</summary>
        /// <remarks>Pre: none. Post: constant 60. Side effects: none.</remarks>
        public const int TotalSideQuestEnhancements = 60;

        private static readonly Dictionary<FieldUtility, SideQuestSpec> SideQuestByUtility;

        private static readonly Dictionary<FieldUtility, string> TrialIdByUtility =
            new Dictionary<FieldUtility, string>
            {
                { FieldUtility.ImmuneLaboratory, "laboratory" },
                { FieldUtility.ImmuneRainforest, "rainforest" },
                { FieldUtility.ImmuneDeepSea, "deep_sea" },
                { FieldUtility.ImmuneVolcano, "volcano" },
                { FieldUtility.ImmuneCave, "cave" },
                { FieldUtility.ImmuneIceCap, "ice_cap" },
                { FieldUtility.ImmuneTower, "tower" },
                { FieldUtility.ImmuneSpace, "space" },
                { FieldUtility.ImmuneLabyrinth, "labyrinth" },
                { FieldUtility.ImmuneTemple, "temple" },
            };

        private static readonly FieldUtility[] AllCraftingUtilities =
        {
            FieldUtility.CraftSmeltFire, FieldUtility.CraftSmeltMetal, FieldUtility.CraftSmeltThunder,
            FieldUtility.CraftWeaveWood, FieldUtility.CraftWeaveWind, FieldUtility.CraftWeaveShadow,
            FieldUtility.CraftTailorWood, FieldUtility.CraftTailorShadow, FieldUtility.CraftTailorLight,
            FieldUtility.CraftSmithMetal, FieldUtility.CraftSmithFire, FieldUtility.CraftSmithEarth,
            FieldUtility.CraftCarpentryWood, FieldUtility.CraftCarpentryEarth, FieldUtility.CraftCarpentryWind,
            FieldUtility.CraftJewelcraftLight, FieldUtility.CraftJewelcraftEarth, FieldUtility.CraftJewelcraftIce,
            FieldUtility.CraftDyeWood, FieldUtility.CraftDyeWater, FieldUtility.CraftDyeLight,
            FieldUtility.CraftEnchantLight, FieldUtility.CraftEnchantFire, FieldUtility.CraftEnchantShadow,
        };

        static FieldUtilityUnlockRules()
        {
            IReadOnlyList<SideQuestSpec> all = SideQuestCatalog.All;
            SideQuestByUtility = new Dictionary<FieldUtility, SideQuestSpec>(all.Count);
            for (int i = 0; i < all.Count; i++)
            {
                SideQuestByUtility[all[i].Utility] = all[i];
            }
        }

        /// <summary>True when <paramref name="utility"/> is one of the 10 advanced terrain immunity traits.</summary>
        /// <remarks>Pre: utility is defined. Post: bool. Side effects: none.</remarks>
        public static bool IsTerrainImmunity(FieldUtility utility)
        {
            Contract.Requires(Enum.IsDefined(typeof(FieldUtility), utility), "utility must be a defined FieldUtility");
            return TrialIdByUtility.ContainsKey(utility);
        }

        /// <summary>True when <paramref name="utility"/> is one of the 24 crafting utilities across 8 categories.</summary>
        /// <remarks>Pre: utility is defined. Post: bool. Side effects: none.</remarks>
        public static bool IsCraftingUtility(FieldUtility utility)
        {
            Contract.Requires(Enum.IsDefined(typeof(FieldUtility), utility), "utility must be a defined FieldUtility");
            switch (utility)
            {
                case FieldUtility.CraftSmeltFire:
                case FieldUtility.CraftSmeltMetal:
                case FieldUtility.CraftSmeltThunder:
                case FieldUtility.CraftWeaveWood:
                case FieldUtility.CraftWeaveWind:
                case FieldUtility.CraftWeaveShadow:
                case FieldUtility.CraftTailorWood:
                case FieldUtility.CraftTailorShadow:
                case FieldUtility.CraftTailorLight:
                case FieldUtility.CraftSmithMetal:
                case FieldUtility.CraftSmithFire:
                case FieldUtility.CraftSmithEarth:
                case FieldUtility.CraftCarpentryWood:
                case FieldUtility.CraftCarpentryEarth:
                case FieldUtility.CraftCarpentryWind:
                case FieldUtility.CraftJewelcraftLight:
                case FieldUtility.CraftJewelcraftEarth:
                case FieldUtility.CraftJewelcraftIce:
                case FieldUtility.CraftDyeWood:
                case FieldUtility.CraftDyeWater:
                case FieldUtility.CraftDyeLight:
                case FieldUtility.CraftEnchantLight:
                case FieldUtility.CraftEnchantFire:
                case FieldUtility.CraftEnchantShadow:
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>
        /// Checks whether crafting utility <paramref name="utility"/> is unlocked by Mother Planet settlements
        /// (#1 Smelt/Carpentry, #2 Weave/Dye, #3–#4 Jewelcraft/Enchant, #5 Smith, #6 Tailor) or claiming a Homestead (all 8).
        /// </summary>
        /// <remarks>
        /// Pre: utility is defined; progress != null.
        /// Post: false for non-crafting utilities; true iff Homestead claimed or the bound settlement milestone is reached.
        /// Side effects: none.
        /// </remarks>
        public static bool IsSettlementCraftUnlocked(
            FieldUtility utility,
            StoryProgressSnapshot progress,
            bool hasHomestead = false)
        {
            Contract.Requires(Enum.IsDefined(typeof(FieldUtility), utility), "utility must be a defined FieldUtility");
            Contract.Requires(progress != null, "progress must be non-null");

            if (!IsCraftingUtility(utility))
            {
                return false;
            }

            if (hasHomestead)
            {
                return true;
            }

            switch (utility)
            {
                case FieldUtility.CraftSmeltFire:
                case FieldUtility.CraftSmeltMetal:
                case FieldUtility.CraftSmeltThunder:
                case FieldUtility.CraftCarpentryWood:
                case FieldUtility.CraftCarpentryEarth:
                case FieldUtility.CraftCarpentryWind:
                    return progress.TutorialDone;

                case FieldUtility.CraftWeaveWood:
                case FieldUtility.CraftWeaveWind:
                case FieldUtility.CraftWeaveShadow:
                case FieldUtility.CraftDyeWood:
                case FieldUtility.CraftDyeWater:
                case FieldUtility.CraftDyeLight:
                    return progress.FoodQuestDone || progress.HasDefeatedGatekeeper(1);

                case FieldUtility.CraftJewelcraftLight:
                case FieldUtility.CraftJewelcraftEarth:
                case FieldUtility.CraftJewelcraftIce:
                case FieldUtility.CraftEnchantLight:
                case FieldUtility.CraftEnchantFire:
                case FieldUtility.CraftEnchantShadow:
                    return progress.MigratoryReturnDone || progress.HasDefeatedGatekeeper(2) || progress.HasDefeatedGatekeeper(3);

                case FieldUtility.CraftSmithMetal:
                case FieldUtility.CraftSmithFire:
                case FieldUtility.CraftSmithEarth:
                    return progress.WeaponQuestDone || progress.HasDefeatedGatekeeper(4);

                case FieldUtility.CraftTailorWood:
                case FieldUtility.CraftTailorShadow:
                case FieldUtility.CraftTailorLight:
                    return progress.ArmorQuestDone || progress.HasDefeatedGatekeeper(5);

                default:
                    return false;
            }
        }

        /// <summary>Collects all crafting utilities currently unlocked via Mother Planet settlements or Homestead.</summary>
        /// <remarks>
        /// Pre: progress != null.
        /// Post: returned set contains only crafting utilities whose settlement/Homestead requirement is met.
        /// Side effects: allocates returned HashSet.
        /// </remarks>
        public static HashSet<FieldUtility> CollectSettlementCraftUtilities(
            StoryProgressSnapshot progress,
            bool hasHomestead = false)
        {
            Contract.Requires(progress != null, "progress must be non-null");

            var unlocked = new HashSet<FieldUtility>();
            for (int i = 0; i < AllCraftingUtilities.Length; i++)
            {
                FieldUtility u = AllCraftingUtilities[i];
                if (IsSettlementCraftUnlocked(u, progress, hasHomestead))
                {
                    unlocked.Add(u);
                }
            }

            return unlocked;
        }

        /// <summary>Checks whether <paramref name="utility"/>'s out-of-combat effect is unlocked under <paramref name="progress"/>.</summary>
        /// <remarks>
        /// Pre: utility is a defined <see cref="FieldUtility"/>; progress != null.
        /// Post: false for <see cref="FieldUtility.None"/>; terrain immunities require trial badges;
        ///       crafting utilities require settlement/Homestead unlock; all other 46 base traversal/life utilities return true immediately.
        /// Side effects: none.
        /// </remarks>
        public static bool IsUnlocked(FieldUtility utility, StoryProgressSnapshot progress) =>
            IsUnlocked(utility, progress, hasHomestead: false);

        /// <summary>Checks whether <paramref name="utility"/>'s out-of-combat effect is unlocked under <paramref name="progress"/> and <paramref name="hasHomestead"/>.</summary>
        /// <remarks>
        /// Pre: utility is a defined <see cref="FieldUtility"/>; progress != null.
        /// Post: false for <see cref="FieldUtility.None"/>; terrain immunities require trial badges;
        ///       crafting utilities require settlement/Homestead unlock; all other 46 base traversal/life utilities return true immediately.
        /// Side effects: none.
        /// </remarks>
        public static bool IsUnlocked(FieldUtility utility, StoryProgressSnapshot progress, bool hasHomestead)
        {
            Contract.Requires(Enum.IsDefined(typeof(FieldUtility), utility), "utility must be a defined FieldUtility");
            Contract.Requires(progress != null, "progress must be non-null");

            if (utility == FieldUtility.None)
            {
                return false;
            }

            if (TrialIdByUtility.TryGetValue(utility, out string trialId))
            {
                return progress.HasTrialBadge(trialId);
            }

            if (IsCraftingUtility(utility))
            {
                return IsSettlementCraftUnlocked(utility, progress, hasHomestead);
            }

            // GD-04: base traversal/life utilities are usable immediately upon owning a creature with the skill.
            return true;
        }

        /// <summary>Checks whether <paramref name="utility"/>'s side-quest mastery enhancement and bonus recipes are unlocked.</summary>
        /// <remarks>
        /// Pre: utility is defined; progress != null.
        /// Post: true iff utility has a bound side quest and that quest is completed in <paramref name="progress"/>.
        /// Side effects: none.
        /// </remarks>
        public static bool IsEnhanced(FieldUtility utility, StoryProgressSnapshot progress)
        {
            Contract.Requires(Enum.IsDefined(typeof(FieldUtility), utility), "utility must be a defined FieldUtility");
            Contract.Requires(progress != null, "progress must be non-null");
            return SideQuestByUtility.TryGetValue(utility, out SideQuestSpec sideQuest) &&
                   progress.HasCompletedSideQuest(sideQuest.Id);
        }

        /// <summary>Filters <paramref name="utilities"/> down to those whose side-quest enhancements are completed.</summary>
        /// <remarks>
        /// Pre: utilities != null; progress != null.
        /// Post: returned set contains only enhanced non-None utilities.
        /// Side effects: allocates returned HashSet.
        /// </remarks>
        public static HashSet<FieldUtility> FilterEnhanced(
            IEnumerable<FieldUtility> utilities,
            StoryProgressSnapshot progress)
        {
            Contract.Requires(utilities != null, "utilities must be non-null");
            Contract.Requires(progress != null, "progress must be non-null");

            var enhanced = new HashSet<FieldUtility>();
            foreach (FieldUtility u in utilities)
            {
                if (u != FieldUtility.None && IsEnhanced(u, progress))
                {
                    enhanced.Add(u);
                }
            }

            return enhanced;
        }

        /// <summary>Counts how many of the 60 side-quest utility enhancements are completed under <paramref name="progress"/>.</summary>
        /// <remarks>Pre: progress != null. Post: returns integer in 0..60. Side effects: none.</remarks>
        public static int CountEnhanced(StoryProgressSnapshot progress)
        {
            Contract.Requires(progress != null, "progress must be non-null");

            int count = 0;
            foreach (KeyValuePair<FieldUtility, SideQuestSpec> kv in SideQuestByUtility)
            {
                if (progress.HasCompletedSideQuest(kv.Value.Id))
                {
                    count++;
                }
            }

            return count;
        }

        /// <summary>Filters <paramref name="utilities"/> down to those unlocked for out-of-combat use under <paramref name="progress"/>.</summary>
        /// <remarks>
        /// Pre: utilities != null; progress != null.
        /// Post: returned set contains only unlocked non-None utilities.
        /// Side effects: allocates returned HashSet.
        /// </remarks>
        public static HashSet<FieldUtility> FilterUnlocked(
            IEnumerable<FieldUtility> utilities,
            StoryProgressSnapshot progress) =>
            FilterUnlocked(utilities, progress, hasHomestead: false);

        /// <summary>Filters <paramref name="utilities"/> down to those unlocked for out-of-combat use under <paramref name="progress"/> and <paramref name="hasHomestead"/>.</summary>
        /// <remarks>
        /// Pre: utilities != null; progress != null.
        /// Post: returned set contains only unlocked non-None utilities.
        /// Side effects: allocates returned HashSet.
        /// </remarks>
        public static HashSet<FieldUtility> FilterUnlocked(
            IEnumerable<FieldUtility> utilities,
            StoryProgressSnapshot progress,
            bool hasHomestead)
        {
            Contract.Requires(utilities != null, "utilities must be non-null");
            Contract.Requires(progress != null, "progress must be non-null");

            var unlocked = new HashSet<FieldUtility>();
            foreach (FieldUtility u in utilities)
            {
                if (u != FieldUtility.None && IsUnlocked(u, progress, hasHomestead))
                {
                    unlocked.Add(u);
                }
            }

            return unlocked;
        }

        /// <summary>Counts how many of the 80 field utilities are unlocked under <paramref name="progress"/> and optional <paramref name="hasHomestead"/>.</summary>
        /// <remarks>Pre: progress != null. Post: returns integer in 0..80. Side effects: none.</remarks>
        public static int CountUnlocked(StoryProgressSnapshot progress, bool hasHomestead = false)
        {
            Contract.Requires(progress != null, "progress must be non-null");

            int count = 0;
            foreach (FieldUtility u in Enum.GetValues(typeof(FieldUtility)))
            {
                if (u != FieldUtility.None && IsUnlocked(u, progress, hasHomestead))
                {
                    count++;
                }
            }

            return count;
        }

        /// <summary>Returns the human-readable unlock requirement label for <paramref name="utility"/>.</summary>
        /// <remarks>Pre: utility is a defined non-None FieldUtility. Post: non-empty label. Side effects: none.</remarks>
        public static string UnlockRequirementLabel(FieldUtility utility)
        {
            Contract.Requires(Enum.IsDefined(typeof(FieldUtility), utility) && utility != FieldUtility.None,
                "utility must be a defined non-None FieldUtility");

            if (TrialIdByUtility.TryGetValue(utility, out string trialId))
            {
                return $"進階地形試煉：{trialId}";
            }

            if (IsCraftingUtility(utility))
            {
                return utility switch
                {
                    FieldUtility.CraftSmeltFire or FieldUtility.CraftSmeltMetal or FieldUtility.CraftSmeltThunder
                        or FieldUtility.CraftCarpentryWood or FieldUtility.CraftCarpentryEarth or FieldUtility.CraftCarpentryWind
                        => "聚落解鎖：1 號小鎮（新手任務）或家園工坊",
                    FieldUtility.CraftWeaveWood or FieldUtility.CraftWeaveWind or FieldUtility.CraftWeaveShadow
                        or FieldUtility.CraftDyeWood or FieldUtility.CraftDyeWater or FieldUtility.CraftDyeLight
                        => "聚落解鎖：2 號部落（食物主線）或家園工坊",
                    FieldUtility.CraftJewelcraftLight or FieldUtility.CraftJewelcraftEarth or FieldUtility.CraftJewelcraftIce
                        or FieldUtility.CraftEnchantLight or FieldUtility.CraftEnchantFire or FieldUtility.CraftEnchantShadow
                        => "聚落解鎖：3／4 號聚落（候鳥歸途）或家園工坊",
                    FieldUtility.CraftSmithMetal or FieldUtility.CraftSmithFire or FieldUtility.CraftSmithEarth
                        => "聚落解鎖：5 號城邦（武器主線）或家園工坊",
                    FieldUtility.CraftTailorWood or FieldUtility.CraftTailorShadow or FieldUtility.CraftTailorLight
                        => "聚落解鎖：6 號小鎮（防具主線）或家園工坊",
                    _ => "聚落或家園工坊解鎖",
                };
            }

            return "持有即用（完成對應支線解鎖強化與專屬配方）";
        }

        /// <summary>Returns the human-readable side-quest enhancement/recipe reward label for <paramref name="utility"/>, or empty if none.</summary>
        /// <remarks>Pre: utility is a defined non-None FieldUtility. Post: non-empty string if bound to a side quest, else empty. Side effects: none.</remarks>
        public static string EnhancementRewardLabel(FieldUtility utility)
        {
            Contract.Requires(Enum.IsDefined(typeof(FieldUtility), utility) && utility != FieldUtility.None,
                "utility must be a defined non-None FieldUtility");

            if (!SideQuestByUtility.TryGetValue(utility, out SideQuestSpec sideQuest))
            {
                return string.Empty;
            }

            return $"強化與專屬配方：{sideQuest.Title}（聚落 #{sideQuest.PreferredSettlementIndex + 1} · {sideQuest.GiverName}）";
        }

        /// <summary>Looks up the side quest spec unlocking enhancements for <paramref name="utility"/>, if it is one of the 60 side-quest utilities.</summary>
        /// <remarks>Pre: utility is defined. Post: true iff utility has a bound side quest. Side effects: none.</remarks>
        public static bool TryGetSideQuest(FieldUtility utility, out SideQuestSpec spec)
        {
            Contract.Requires(Enum.IsDefined(typeof(FieldUtility), utility), "utility must be a defined FieldUtility");
            return SideQuestByUtility.TryGetValue(utility, out spec);
        }
    }
}
