using System.Collections.Generic;
using NUnit.Framework;

namespace Cosmimera.Codex.Tests
{
    public sealed class FieldUtilityUnlockAndCodexRulesTests
    {
        [Test]
        public void Unlock_evaluation_enforces_prerequisite_quest_tier_and_life_skill_milestones()
        {
            var tracker = new FieldUtilityUnlockTracker();
            var codex = new CodexProgress();

            var swimRule = new FieldUtilityUnlockRule(
                "swim",
                "quest_swim",
                FieldUtilityQuestLine.ExplorationAndTraversal,
                requiredPrerequisiteUtilityId: null,
                minPlanetTier: 0,
                minCookedDishes: 0,
                minForgedItems: 0,
                minGatheredResources: 2,
                codexSkillId: "fu_move_swim");

            var diveRule = new FieldUtilityUnlockRule(
                "dive",
                "quest_dive",
                FieldUtilityQuestLine.ExplorationAndTraversal,
                requiredPrerequisiteUtilityId: "swim",
                minPlanetTier: 1,
                minCookedDishes: 1,
                minForgedItems: 1,
                minGatheredResources: 5,
                codexSkillId: "fu_move_dive");

            // Missing prerequisite blocks dive first.
            Assert.That(tracker.EvaluateUnlock(diveRule, 1).FailureReason, Is.EqualTo(FieldUtilityUnlockFailure.MissingPrerequisiteUtility));

            // Missing quest blocks swim.
            Assert.That(tracker.EvaluateUnlock(swimRule, 0).FailureReason, Is.EqualTo(FieldUtilityUnlockFailure.QuestNotCompleted));
            tracker.MarkQuestCompleted("quest_swim");

            // Missing gathering milestone blocks swim.
            Assert.That(tracker.EvaluateUnlock(swimRule, 0).FailureReason, Is.EqualTo(FieldUtilityUnlockFailure.InsufficientGatheringMilestones));
            tracker.RecordActivity(LifeSkillActivityKind.Gathering, "sea_kelp", 2);

            Assert.That(tracker.TryUnlockAndSyncCodex(swimRule, 0, codex, out FieldUtilityUnlockEvaluation swimEval), Is.True);
            Assert.That(swimEval.CanUnlock, Is.True);
            Assert.That(tracker.IsUtilityUnlocked("swim"), Is.True);
            Assert.That(codex.Get(CodexKind.Skill, "fu_move_swim"), Is.EqualTo(CodexLevel.Complete));

            // Duplicate unlock is refused idempotently.
            Assert.That(tracker.TryUnlockAndSyncCodex(swimRule, 0, codex, out FieldUtilityUnlockEvaluation dupEval), Is.False);
            Assert.That(dupEval.FailureReason, Is.EqualTo(FieldUtilityUnlockFailure.AlreadyUnlocked));

            // Now progress dive through quest, planet tier, cooking, forging, and gathering gates.
            tracker.MarkQuestCompleted("quest_dive");
            Assert.That(tracker.EvaluateUnlock(diveRule, 0).FailureReason, Is.EqualTo(FieldUtilityUnlockFailure.InsufficientPlanetTier));
            Assert.That(tracker.EvaluateUnlock(diveRule, 1).FailureReason, Is.EqualTo(FieldUtilityUnlockFailure.InsufficientCookingMilestones));

            tracker.RecordActivity(LifeSkillActivityKind.Cooking, "kelp_broth", 1);
            Assert.That(tracker.EvaluateUnlock(diveRule, 1).FailureReason, Is.EqualTo(FieldUtilityUnlockFailure.InsufficientCraftingMilestones));

            tracker.RecordActivity(LifeSkillActivityKind.Forging, "dive_fin", 1);
            Assert.That(tracker.EvaluateUnlock(diveRule, 1).FailureReason, Is.EqualTo(FieldUtilityUnlockFailure.InsufficientGatheringMilestones));

            tracker.RecordActivity(LifeSkillActivityKind.Gathering, "pearl_shell", 3);
            Assert.That(tracker.TryUnlockAndSyncCodex(diveRule, 1, codex, out FieldUtilityUnlockEvaluation diveEval), Is.True);
            Assert.That(diveEval.FailureReason, Is.EqualTo(FieldUtilityUnlockFailure.None));
            Assert.That(codex.Get(CodexKind.Skill, "fu_move_dive"), Is.EqualTo(CodexLevel.Complete));
        }

        [Test]
        public void ComputeCodexStatistics_aggregates_utilities_activity_milestones_and_codex_skill_counts()
        {
            var tracker = new FieldUtilityUnlockTracker();
            var codex = new CodexProgress();

            // Record one Basic skill seen before unlocking any utility.
            codex.Record(CodexEvent.SkillSeen, "fu_move_fly");

            tracker.RecordActivity(LifeSkillActivityKind.Cooking, "berry_stew", 3);
            tracker.RecordActivity(LifeSkillActivityKind.Cooking, "star_soup", 2);
            tracker.RecordActivity(LifeSkillActivityKind.Forging, "iron_pick", 15);
            tracker.RecordActivity(LifeSkillActivityKind.Gathering, "wild_berry", 20);
            tracker.RecordActivity(LifeSkillActivityKind.Gathering, "glow_shroom", 10);

            var rule = new FieldUtilityUnlockRule("cast_net", "quest_cast_net", FieldUtilityQuestLine.GatheringAndSupply, null, 0, 1, 0, 3, "fu_move_cast_net");
            tracker.MarkQuestCompleted("quest_cast_net");
            Assert.That(tracker.TryUnlockAndSyncCodex(rule, 0, codex, out _), Is.True);

            CodexLifeSkillStatistics stats = tracker.ComputeCodexStatistics(codex);

            Assert.That(stats.UnlockedFieldUtilitiesCount, Is.EqualTo(1));
            Assert.That(stats.TotalCookedDishes, Is.EqualTo(5));
            Assert.That(stats.UniqueRecipesCookedCount, Is.EqualTo(2));
            Assert.That(stats.CookingMilestoneTier, Is.EqualTo(2));

            Assert.That(stats.TotalForgedItems, Is.EqualTo(15));
            Assert.That(stats.UniqueBlueprintsForgedCount, Is.EqualTo(1));
            Assert.That(stats.ForgingMilestoneTier, Is.EqualTo(3));

            Assert.That(stats.TotalGatheredResources, Is.EqualTo(30));
            Assert.That(stats.UniqueGatherablesCollectedCount, Is.EqualTo(2));
            Assert.That(stats.GatheringMilestoneTier, Is.EqualTo(4));

            Assert.That(stats.CodexSkillsBasicCount, Is.EqualTo(1));
            Assert.That(stats.CodexSkillsCompleteCount, Is.EqualTo(1));
        }

        [Test]
        public void Unlocked_utilities_are_returned_in_deterministic_ordinal_order_and_default_catalog_is_valid()
        {
            var tracker = new FieldUtilityUnlockTracker();
            IReadOnlyList<FieldUtilityUnlockRule> catalog = FieldUtilityUnlockTracker.BuildDefaultCatalogRules();

            Assert.That(catalog.Count, Is.GreaterThanOrEqualTo(8));
            tracker.RecordActivity(LifeSkillActivityKind.Cooking, "soup", 10);
            tracker.RecordActivity(LifeSkillActivityKind.Forging, "blade", 10);
            tracker.RecordActivity(LifeSkillActivityKind.Gathering, "herb", 10);

            foreach (FieldUtilityUnlockRule rule in catalog)
            {
                tracker.MarkQuestCompleted(rule.QuestId);
            }

            // Unlock swim and open_obstacle in reverse order to verify ordinal sorting.
            Assert.That(tracker.TryUnlockAndSyncCodex(catalog[1], 2, null, out _), Is.True); // swim
            Assert.That(tracker.TryUnlockAndSyncCodex(catalog[0], 2, null, out _), Is.True); // open_obstacle

            IReadOnlyList<string> sorted = tracker.GetUnlockedUtilitiesSorted();
            Assert.That(sorted, Is.EqualTo(new[] { "open_obstacle", "swim" }));
            Assert.That(FieldUtilityUnlockTracker.ComputeMilestoneTier(0), Is.EqualTo(0));
            Assert.That(FieldUtilityUnlockTracker.ComputeMilestoneTier(1), Is.EqualTo(1));
            Assert.That(FieldUtilityUnlockTracker.ComputeMilestoneTier(5), Is.EqualTo(2));
            Assert.That(FieldUtilityUnlockTracker.ComputeMilestoneTier(15), Is.EqualTo(3));
            Assert.That(FieldUtilityUnlockTracker.ComputeMilestoneTier(30), Is.EqualTo(4));
        }
    }
}
