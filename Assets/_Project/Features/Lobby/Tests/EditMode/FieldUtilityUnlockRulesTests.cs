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
        public void Fresh_progress_unlocks_zero_of_80_field_utilities()
        {
            StoryProgressSnapshot snap = EmptyProgress();
            Assert.That(FieldUtilityUnlockRules.CountUnlocked(snap), Is.EqualTo(0));
            Assert.That(FieldUtilityUnlockRules.IsUnlocked(FieldUtility.None, snap), Is.False);
        }

        [Test]
        public void All_80_field_utilities_unlock_when_main_trials_and_side_quests_complete()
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

            foreach (FieldUtility u in Enum.GetValues(typeof(FieldUtility)))
            {
                if (u == FieldUtility.None) continue;
                Assert.That(FieldUtilityUnlockRules.IsUnlocked(u, full), Is.True, $"Expected {u} unlocked");
                Assert.That(FieldUtilityUnlockRules.UnlockRequirementLabel(u), Is.Not.Empty);
            }
        }

        [Test]
        public void Completing_single_side_quest_or_main_milestone_unlocks_only_bound_utilities()
        {
            var foodOnly = new StoryProgressSnapshot(
                tutorialDone: false,
                foodQuestDone: true,
                migratoryReturnDone: false,
                cradleFriendDuelDone: false,
                weaponQuestDone: false,
                armorQuestDone: false,
                rivalQuestDone: false,
                ngPlusUnlocked: false,
                completedTrialsCount: 0,
                firstLoopPolarMythic: null,
                completedSideQuests: new[] { "side_swim" });

            Assert.That(FieldUtilityUnlockRules.IsUnlocked(FieldUtility.CookFire, foodOnly), Is.True);
            Assert.That(FieldUtilityUnlockRules.IsUnlocked(FieldUtility.Fishing, foodOnly), Is.True);
            Assert.That(FieldUtilityUnlockRules.IsUnlocked(FieldUtility.Swim, foodOnly), Is.True);
            Assert.That(FieldUtilityUnlockRules.IsUnlocked(FieldUtility.Dive, foodOnly), Is.False);
            Assert.That(FieldUtilityUnlockRules.IsUnlocked(FieldUtility.ImmuneVolcano, foodOnly), Is.False);

            HashSet<FieldUtility> filtered = FieldUtilityUnlockRules.FilterUnlocked(
                new[] { FieldUtility.CookFire, FieldUtility.Swim, FieldUtility.Dive, FieldUtility.None },
                foodOnly);
            Assert.That(filtered, Is.EquivalentTo(new[] { FieldUtility.CookFire, FieldUtility.Swim }));
        }

        [Test]
        public void Preconditions_throw_ContractException_on_invalid_arguments()
        {
            Assert.Throws<ContractException>(() => FieldUtilityUnlockRules.IsUnlocked(FieldUtility.Swim, null));
            Assert.Throws<ContractException>(() => FieldUtilityUnlockRules.IsUnlocked((FieldUtility)999, EmptyProgress()));
            Assert.Throws<ContractException>(() => FieldUtilityUnlockRules.FilterUnlocked(null, EmptyProgress()));
            Assert.Throws<ContractException>(() => FieldUtilityUnlockRules.UnlockRequirementLabel(FieldUtility.None));
        }
    }
}
