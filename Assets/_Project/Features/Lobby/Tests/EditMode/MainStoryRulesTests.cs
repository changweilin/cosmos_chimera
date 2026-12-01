using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using NUnit.Framework;

namespace Cosmimera.Lobby.Tests
{
    public sealed class MainStoryRulesTests
    {
        private static StoryProgressSnapshot EmptyProgress(
            bool tutorialDone = true,
            bool foodDone = false,
            bool migratoryDone = false,
            bool cradleDuelDone = false,
            bool weaponDone = false,
            bool armorDone = false,
            bool rivalDone = false,
            bool ngPlus = false,
            int trials = 0,
            MythicBeastId? firstPolar = null,
            IEnumerable<int> defeatedGatekeepers = null,
            IEnumerable<string> capturedMythics = null)
        {
            return new StoryProgressSnapshot(
                tutorialDone, foodDone, migratoryDone, cradleDuelDone,
                weaponDone, armorDone, rivalDone, ngPlus,
                trials, firstPolar, defeatedGatekeepers, null, capturedMythics, null);
        }

        [Test]
        public void EvaluateSettlementEncounter_returns_none_for_town1_and_expected_roles_for_2_to_9()
        {
            StoryProgressSnapshot progress = EmptyProgress();

            StoryEncounterPlan town1 = MainStoryRules.EvaluateSettlementEncounter(0, progress, "洛恩", "雨森澄羽");
            Assert.That(town1.Kind, Is.EqualTo(StoryEncounterKind.None));

            int[] friendIndices = { 1, 3, 5, 7 }; // #2, #4, #6, #8
            foreach (int idx in friendIndices)
            {
                StoryEncounterPlan plan = MainStoryRules.EvaluateSettlementEncounter(idx, progress, "洛恩", "雨森澄羽");
                Assert.That(plan.Kind, Is.EqualTo(StoryEncounterKind.FriendWelcome), $"settlement #{idx + 1}");
                Assert.That(plan.IsOutpostOutsideGate, Is.False);
                Assert.That(plan.HealsTeamBeforeBattle, Is.True);
                Assert.That(plan.Dialogue.Count, Is.GreaterThanOrEqualTo(1));
                Assert.That(plan.Choices.Count, Is.EqualTo(2));
                Assert.That(plan.Choices[0].Kind, Is.EqualTo(StoryChoiceKind.FightNow));
                Assert.That(plan.Choices[1].Kind, Is.EqualTo(StoryChoiceKind.PrepareFirst));
            }

            int[] rivalIndices = { 2, 4, 6, 8 }; // #3, #5, #7, #9
            foreach (int idx in rivalIndices)
            {
                StoryEncounterPlan plan = MainStoryRules.EvaluateSettlementEncounter(idx, progress, "洛恩", "雨森澄羽");
                Assert.That(plan.Kind, Is.EqualTo(StoryEncounterKind.RivalOutpost), $"settlement #{idx + 1}");
                Assert.That(plan.IsOutpostOutsideGate, Is.True);
                Assert.That(plan.HealsTeamBeforeBattle, Is.True);
                Assert.That(plan.Dialogue.Count, Is.GreaterThanOrEqualTo(1));
                Assert.That(plan.Choices.Count, Is.EqualTo(2));
            }
        }

        [Test]
        public void EvaluateSettlementEncounter_returns_none_once_gatekeeper_is_defeated()
        {
            StoryProgressSnapshot progress = EmptyProgress(defeatedGatekeepers: new[] { 1, 8 });
            Assert.That(MainStoryRules.EvaluateSettlementEncounter(1, progress, "洛恩", "雨森澄羽").Kind,
                Is.EqualTo(StoryEncounterKind.None));
            Assert.That(MainStoryRules.EvaluateSettlementEncounter(8, progress, "洛恩", "雨森澄羽").Kind,
                Is.EqualTo(StoryEncounterKind.None));
            Assert.That(MainStoryRules.EvaluateSettlementEncounter(7, progress, "洛恩", "雨森澄羽").Kind,
                Is.EqualTo(StoryEncounterKind.FriendWelcome));
        }

        [Test]
        public void EvaluateCradleFriendDuel_triggers_only_after_migratory_return_and_before_duel_done()
        {
            Assert.That(MainStoryRules.EvaluateCradleFriendDuel(EmptyProgress(migratoryDone: false), "洛恩").Kind,
                Is.EqualTo(StoryEncounterKind.None));

            StoryEncounterPlan ready = MainStoryRules.EvaluateCradleFriendDuel(
                EmptyProgress(migratoryDone: true, cradleDuelDone: false), "洛恩");
            Assert.That(ready.Kind, Is.EqualTo(StoryEncounterKind.CradleFriendDuel));
            Assert.That(ready.HealsTeamBeforeBattle, Is.True);
            Assert.That(ready.Dialogue.Count, Is.EqualTo(1));

            Assert.That(MainStoryRules.EvaluateCradleFriendDuel(
                EmptyProgress(migratoryDone: true, cradleDuelDone: true), "洛恩").Kind,
                Is.EqualTo(StoryEncounterKind.None));
        }

        [Test]
        public void EvaluateRivalFinale_triggers_only_when_all_10_trials_done_and_rival_quest_not_done()
        {
            Assert.That(MainStoryRules.EvaluateRivalFinale(EmptyProgress(trials: 9), "雨森澄羽").Kind,
                Is.EqualTo(StoryEncounterKind.None));

            StoryEncounterPlan finale = MainStoryRules.EvaluateRivalFinale(
                EmptyProgress(trials: 10, rivalDone: false), "雨森澄羽");
            Assert.That(finale.Kind, Is.EqualTo(StoryEncounterKind.RivalFinale));
            Assert.That(finale.HealsTeamBeforeBattle, Is.True);

            Assert.That(MainStoryRules.EvaluateRivalFinale(
                EmptyProgress(trials: 10, rivalDone: true), "雨森澄羽").Kind,
                Is.EqualTo(StoryEncounterKind.None));
        }

        [Test]
        public void BuildStoryTracks_reflects_progression_and_mythic_unlocks()
        {
            StoryProgressSnapshot mid = EmptyProgress(
                tutorialDone: true,
                foodDone: true,
                migratoryDone: true,
                cradleDuelDone: true,
                trials: 6);
            List<StoryTrackStatus> midTracks = MainStoryRules.BuildStoryTracks(mid);
            Assert.That(midTracks.Count, Is.EqualTo(10));
            Assert.That(midTracks[0].Completed, Is.True); // food
            Assert.That(midTracks[1].Completed, Is.True); // 5 lower trials
            Assert.That(midTracks[2].Completed, Is.True); // migratory return + cradle duel
            Assert.That(midTracks[9].Unlocked, Is.False); // art of war locked

            StoryProgressSnapshot endgame = EmptyProgress(
                tutorialDone: true,
                foodDone: true,
                migratoryDone: true,
                cradleDuelDone: true,
                weaponDone: true,
                armorDone: true,
                rivalDone: true,
                ngPlus: true,
                trials: 10,
                firstPolar: MythicBeastId.Thunder,
                capturedMythics: new[] { "wind", "forest", "fire", "mountain", "thunder", "shadow", "art_of_war" });
            List<StoryTrackStatus> endTracks = MainStoryRules.BuildStoryTracks(endgame);
            foreach (StoryTrackStatus track in endTracks)
            {
                Assert.That(track.Unlocked, Is.True, track.Id);
                Assert.That(track.Completed, Is.True, track.Id);
            }
        }

        [Test]
        public void Invalid_preconditions_throw_contract_exception()
        {
            StoryProgressSnapshot progress = EmptyProgress();
            Assert.Throws<ContractException>(() => MainStoryRules.EvaluateSettlementEncounter(-1, progress, "a", "b"));
            Assert.Throws<ContractException>(() => MainStoryRules.EvaluateSettlementEncounter(9, progress, "a", "b"));
            Assert.Throws<ContractException>(() => MainStoryRules.EvaluateSettlementEncounter(0, null, "a", "b"));
            Assert.Throws<ContractException>(() => MainStoryRules.EvaluateCradleFriendDuel(null, "a"));
            Assert.Throws<ContractException>(() => MainStoryRules.EvaluateRivalFinale(null, "b"));
            Assert.Throws<ContractException>(() => MainStoryRules.BuildStoryTracks(null));
        }
    }
}
