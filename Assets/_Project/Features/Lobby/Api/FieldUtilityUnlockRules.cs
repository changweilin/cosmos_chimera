using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;

namespace Cosmimera.Lobby
{
    /// <summary>
    /// Pure C# rules mapping all 80 <see cref="FieldUtility"/> skills to their unlocking quest
    /// (60 side quests from <see cref="SideQuestCatalog"/> + 10 terrain trials + 10 main-story milestones).
    /// REQ: docs/design/creatures.md#嚴格1主1被, docs/design/field-utility-side-quests.md (P4-11).
    /// </summary>
    /// <remarks>
    /// Pre: defined <see cref="FieldUtility"/> values and non-null <see cref="StoryProgressSnapshot"/>.
    /// Post: deterministic out-of-combat unlock gating; combat moves/traits remain usable regardless of unlock state.
    /// Side effects: none (pure).
    /// </remarks>
    public static class FieldUtilityUnlockRules
    {
        /// <summary>Total number of non-None field utilities gated by quests (60 side + 10 trial + 10 main story).</summary>
        /// <remarks>Pre: none. Post: constant 80. Side effects: none.</remarks>
        public const int TotalFieldUtilities = 80;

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

        static FieldUtilityUnlockRules()
        {
            IReadOnlyList<SideQuestSpec> all = SideQuestCatalog.All;
            SideQuestByUtility = new Dictionary<FieldUtility, SideQuestSpec>(all.Count);
            for (int i = 0; i < all.Count; i++)
            {
                SideQuestByUtility[all[i].Utility] = all[i];
            }
        }

        /// <summary>Checks whether <paramref name="utility"/>'s out-of-combat effect is unlocked under <paramref name="progress"/>.</summary>
        /// <remarks>
        /// Pre: utility is a defined <see cref="FieldUtility"/>; progress != null.
        /// Post: false for <see cref="FieldUtility.None"/>; true iff the bound main-story milestone, terrain trial, or side quest is completed.
        /// Side effects: none.
        /// </remarks>
        public static bool IsUnlocked(FieldUtility utility, StoryProgressSnapshot progress)
        {
            Contract.Requires(Enum.IsDefined(typeof(FieldUtility), utility), "utility must be a defined FieldUtility");
            Contract.Requires(progress != null, "progress must be non-null");

            if (utility == FieldUtility.None)
            {
                return false;
            }

            if (SideQuestByUtility.TryGetValue(utility, out SideQuestSpec sideQuest))
            {
                return progress.HasCompletedSideQuest(sideQuest.Id);
            }

            if (TrialIdByUtility.TryGetValue(utility, out string trialId))
            {
                return progress.HasTrialBadge(trialId);
            }

            return utility switch
            {
                FieldUtility.DropRateUp => progress.TutorialDone,
                FieldUtility.MagnetPickupDouble => progress.TutorialDone,
                FieldUtility.Fishing => progress.FoodQuestDone,
                FieldUtility.ForageBerries => progress.FoodQuestDone,
                FieldUtility.CookFire => progress.FoodQuestDone,
                FieldUtility.FreezePrep => progress.FoodQuestDone,
                FieldUtility.ReturnVillage => progress.MigratoryReturnDone,
                FieldUtility.CraftSmeltThunder => progress.WeaponQuestDone,
                FieldUtility.CraftWeaveShadow => progress.ArmorQuestDone,
                FieldUtility.CraftTailorLight => progress.ArmorQuestDone,
                _ => false,
            };
        }

        /// <summary>Filters <paramref name="utilities"/> down to those unlocked for out-of-combat use under <paramref name="progress"/>.</summary>
        /// <remarks>
        /// Pre: utilities != null; progress != null.
        /// Post: returned set contains only unlocked non-None utilities.
        /// Side effects: allocates returned HashSet.
        /// </remarks>
        public static HashSet<FieldUtility> FilterUnlocked(
            IEnumerable<FieldUtility> utilities,
            StoryProgressSnapshot progress)
        {
            Contract.Requires(utilities != null, "utilities must be non-null");
            Contract.Requires(progress != null, "progress must be non-null");

            var unlocked = new HashSet<FieldUtility>();
            foreach (FieldUtility u in utilities)
            {
                if (u != FieldUtility.None && IsUnlocked(u, progress))
                {
                    unlocked.Add(u);
                }
            }

            return unlocked;
        }

        /// <summary>Counts how many of the 80 field utilities are unlocked under <paramref name="progress"/>.</summary>
        /// <remarks>Pre: progress != null. Post: returns integer in 0..80. Side effects: none.</remarks>
        public static int CountUnlocked(StoryProgressSnapshot progress)
        {
            Contract.Requires(progress != null, "progress must be non-null");

            int count = 0;
            foreach (FieldUtility u in Enum.GetValues(typeof(FieldUtility)))
            {
                if (u != FieldUtility.None && IsUnlocked(u, progress))
                {
                    count++;
                }
            }

            return count;
        }

        /// <summary>Returns the human-readable unlock requirement label for a locked <paramref name="utility"/>.</summary>
        /// <remarks>Pre: utility is a defined non-None FieldUtility. Post: non-empty label. Side effects: none.</remarks>
        public static string UnlockRequirementLabel(FieldUtility utility)
        {
            Contract.Requires(Enum.IsDefined(typeof(FieldUtility), utility) && utility != FieldUtility.None,
                "utility must be a defined non-None FieldUtility");

            if (SideQuestByUtility.TryGetValue(utility, out SideQuestSpec sideQuest))
            {
                return $"支線任務：{sideQuest.Title}（聚落 #{sideQuest.PreferredSettlementIndex + 1} · {sideQuest.GiverName}）";
            }

            if (TrialIdByUtility.TryGetValue(utility, out string trialId))
            {
                return $"進階地形試煉：{trialId}";
            }

            return utility switch
            {
                FieldUtility.DropRateUp or FieldUtility.MagnetPickupDouble => "主線：新手任務（1 號小鎮）",
                FieldUtility.Fishing or FieldUtility.ForageBerries or FieldUtility.CookFire or FieldUtility.FreezePrep => "主線：食物系列主線（2 號部落）",
                FieldUtility.ReturnVillage => "主線：候鳥歸途與返鄉搖籃星（4 號小鎮）",
                FieldUtility.CraftSmeltThunder => "主線：武器製造主線（5 號城邦）",
                FieldUtility.CraftWeaveShadow or FieldUtility.CraftTailorLight => "主線：防具製造主線（6 號小鎮）",
                _ => "主線或支線任務解鎖",
            };
        }

        /// <summary>Looks up the side quest spec unlocking <paramref name="utility"/>, if it is one of the 60 side-quest utilities.</summary>
        /// <remarks>Pre: utility is defined. Post: true iff utility is unlocked by a side quest. Side effects: none.</remarks>
        public static bool TryGetSideQuest(FieldUtility utility, out SideQuestSpec spec)
        {
            Contract.Requires(Enum.IsDefined(typeof(FieldUtility), utility), "utility must be a defined FieldUtility");
            return SideQuestByUtility.TryGetValue(utility, out spec);
        }
    }
}
