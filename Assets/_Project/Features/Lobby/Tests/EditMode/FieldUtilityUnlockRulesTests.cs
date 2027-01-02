using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using NUnit.Framework;

namespace Cosmimera.Lobby.Tests
{
    public sealed class FieldUtilityUnlockRulesTests
    {
        private static StoryProgressSnapshot EmptyProgress() => new StoryProgressSnapshot(
            tutorialDone: false,
            foodQuestDone: false,
            migratoryReturnDone: false,
            cradleFriendDuelDone: false,
            weaponQuestDone: false,
            armorQuestDone: false,
            rivalQuestDone: false,
            ngPlusUnlocked: false,
            completedTrialsCount: 0,
            firstLoopPolarMythic: null);

        [Test]
        public void Fresh_progress_unlocks_46_base_utilities_and_zero_trials_or_crafting()
        {
            StoryProgressSnapshot snap = EmptyProgress();
            // GD-04: 46 base traversal/life utilities are usable immediately; 10 trials + 24 crafting start locked.
            Assert.That(FieldUtilityUnlockRules.CountUnlocked(snap), Is.EqualTo(46));
            Assert.That(FieldUtilityUnlockRules.CountEnhanced(snap), Is.EqualTo(0));
            Assert.That(FieldUtilityUnlockRules.IsUnlocked(FieldUtility.None, snap), Is.False);
            Assert.That(FieldUtilityUnlockRules.IsUnlocked(FieldUtility.Swim, snap), Is.True);
            Assert.That(FieldUtilityUnlockRules.IsUnlocked(FieldUtility.Dive, snap), Is.True);
            Assert.That(FieldUtilityUnlockRules.IsUnlocked(FieldUtility.ImmuneVolcano, snap), Is.False);
            Assert.That(FieldUtilityUnlockRules.IsUnlocked(FieldUtility.CraftSmeltFire, snap), Is.False);
            Assert.That(FieldUtilityUnlockRules.IsEnhanced(FieldUtility.Swim, snap), Is.False);
        }

        [Test]
        public void Settlements_progressively_unlock_crafting_and_homestead_unlocks_all_8_categories()
        {
            var afterTutorial = new StoryProgressSnapshot(
                true, false, false, false, false, false, false, false, 0, null);
            Assert.That(FieldUtilityUnlockRules.IsUnlocked(FieldUtility.CraftSmeltFire, afterTutorial), Is.True);
            Assert.That(FieldUtilityUnlockRules.IsUnlocked(FieldUtility.CraftCarpentryWood, afterTutorial), Is.True);
            Assert.That(FieldUtilityUnlockRules.IsUnlocked(FieldUtility.CraftWeaveWood, afterTutorial), Is.False);
            Assert.That(FieldUtilityUnlockRules.IsUnlocked(FieldUtility.CraftSmithMetal, afterTutorial), Is.False);

            var afterFood = new StoryProgressSnapshot(
                true, true, false, false, false, false, false, false, 0, null);
            Assert.That(FieldUtilityUnlockRules.IsUnlocked(FieldUtility.CraftWeaveWood, afterFood), Is.True);
            Assert.That(FieldUtilityUnlockRules.IsUnlocked(FieldUtility.CraftDyeWater, afterFood), Is.True);
            Assert.That(FieldUtilityUnlockRules.IsUnlocked(FieldUtility.CraftEnchantLight, afterFood), Is.False);

            var afterMigratory = new StoryProgressSnapshot(
                true, true, true, false, false, false, false, false, 0, null);
            Assert.That(FieldUtilityUnlockRules.IsUnlocked(FieldUtility.CraftJewelcraftLight, afterMigratory), Is.True);
            Assert.That(FieldUtilityUnlockRules.IsUnlocked(FieldUtility.CraftEnchantShadow, afterMigratory), Is.True);
            Assert.That(FieldUtilityUnlockRules.IsUnlocked(FieldUtility.CraftSmithMetal, afterMigratory), Is.False);

            var afterWeaponArmor = new StoryProgressSnapshot(
                true, true, true, false, true, true, false, false, 0, null);
            Assert.That(FieldUtilityUnlockRules.IsUnlocked(FieldUtility.CraftSmithMetal, afterWeaponArmor), Is.True);
            Assert.That(FieldUtilityUnlockRules.IsUnlocked(FieldUtility.CraftTailorLight, afterWeaponArmor), Is.True);
            Assert.That(FieldUtilityUnlockRules.CollectSettlementCraftUtilities(afterWeaponArmor).Count, Is.EqualTo(24));

            // Homestead unlocks all 24 crafting skills regardless of story flags.
            HashSet<FieldUtility> homeCraft = FieldUtilityUnlockRules.CollectSettlementCraftUtilities(EmptyProgress(), hasHomestead: true);
            Assert.That(homeCraft.Count, Is.EqualTo(24));
            Assert.That(FieldUtilityUnlockRules.IsUnlocked(FieldUtility.CraftTailorLight, EmptyProgress(), hasHomestead: true), Is.True);
        }

        [Test]
        public void All_80_utilities_unlock_and_all_60_side_quests_enhance()
        {
            var allSideQuests = new List<string>(SideQuestCatalog.All.Count);
            foreach (SideQuestSpec spec in SideQuestCatalog.All)
            {
                allSideQuests.Add(spec.Id);
            }

            string[] allTrials =
            {
                "laboratory", "rainforest", "deep_sea", "volcano", "cave",
                "ice_cap", "tower", "space", "labyrinth", "temple",
            };

            var full = new StoryProgressSnapshot(
                tutorialDone: true,
                foodQuestDone: true,
                migratoryReturnDone: true,
                cradleFriendDuelDone: true,
                weaponQuestDone: true,
                armorQuestDone: true,
                rivalQuestDone: true,
                ngPlusUnlocked: true,
                completedTrialsCount: 10,
                firstLoopPolarMythic: null,
                completedTrials: allTrials,
                completedSideQuests: allSideQuests);

            Assert.That(FieldUtilityUnlockRules.CountUnlocked(full), Is.EqualTo(FieldUtilityUnlockRules.TotalFieldUtilities));
            Assert.That(FieldUtilityUnlockRules.CountEnhanced(full), Is.EqualTo(FieldUtilityUnlockRules.TotalSideQuestEnhancements));

            foreach (FieldUtility u in Enum.GetValues(typeof(FieldUtility)))
            {
                if (u == FieldUtility.None) continue;
                Assert.That(FieldUtilityUnlockRules.IsUnlocked(u, full), Is.True, $"Expected {u} unlocked");
                Assert.That(FieldUtilityUnlockRules.UnlockRequirementLabel(u), Is.Not.Empty);
            }
        }

        [Test]
        public void Completing_side_quest_enhances_only_bound_utility()
        {
            var swimEnhanced = new StoryProgressSnapshot(
                tutorialDone: false,
                foodQuestDone: false,
                migratoryReturnDone: false,
                cradleFriendDuelDone: false,
                weaponQuestDone: false,
                armorQuestDone: false,
                rivalQuestDone: false,
                ngPlusUnlocked: false,
                completedTrialsCount: 0,
                firstLoopPolarMythic: null,
                completedSideQuests: new[] { "side_swim" });

            Assert.That(FieldUtilityUnlockRules.IsEnhanced(FieldUtility.Swim, swimEnhanced), Is.True);
            Assert.That(FieldUtilityUnlockRules.IsEnhanced(FieldUtility.Dive, swimEnhanced), Is.False);
            Assert.That(FieldUtilityUnlockRules.EnhancementRewardLabel(FieldUtility.Swim), Is.Not.Empty);

            HashSet<FieldUtility> enhanced = FieldUtilityUnlockRules.FilterEnhanced(
                new[] { FieldUtility.Swim, FieldUtility.Dive, FieldUtility.None },
                swimEnhanced);
            Assert.That(enhanced, Is.EquivalentTo(new[] { FieldUtility.Swim }));

            HashSet<FieldUtility> filtered = FieldUtilityUnlockRules.FilterUnlocked(
                new[] { FieldUtility.CookFire, FieldUtility.Swim, FieldUtility.ImmuneVolcano, FieldUtility.CraftSmithMetal, FieldUtility.None },
                swimEnhanced);
            Assert.That(filtered, Is.EquivalentTo(new[] { FieldUtility.CookFire, FieldUtility.Swim }));
        }

        [Test]
        public void Preconditions_throw_ContractException_on_invalid_arguments()
        {
            Assert.Throws<ContractException>(() => FieldUtilityUnlockRules.IsUnlocked(FieldUtility.Swim, null));
            Assert.Throws<ContractException>(() => FieldUtilityUnlockRules.IsUnlocked((FieldUtility)999, EmptyProgress()));
            Assert.Throws<ContractException>(() => FieldUtilityUnlockRules.FilterUnlocked(null, EmptyProgress()));
            Assert.Throws<ContractException>(() => FieldUtilityUnlockRules.UnlockRequirementLabel(FieldUtility.None));
            Assert.Throws<ContractException>(() => FieldUtilityUnlockRules.IsEnhanced(FieldUtility.Swim, null));
            Assert.Throws<ContractException>(() => FieldUtilityUnlockRules.FilterEnhanced(null, EmptyProgress()));
            Assert.Throws<ContractException>(() => FieldUtilityUnlockRules.CountEnhanced(null));
            Assert.Throws<ContractException>(() => FieldUtilityUnlockRules.CollectSettlementCraftUtilities(null));
            Assert.Throws<ContractException>(() => FieldUtilityUnlockRules.EnhancementRewardLabel(FieldUtility.None));
        }
    }
}
