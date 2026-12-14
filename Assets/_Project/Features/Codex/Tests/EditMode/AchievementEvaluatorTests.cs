using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using NUnit.Framework;

namespace Cosmimera.Codex.Tests
{
    public sealed class AchievementEvaluatorTests
    {
        [Test]
        public void Evaluate_orders_deterministically_by_display_order_then_id_and_computes_permille()
        {
            var definitions = new[]
            {
                new AchievementDefinition(
                    "ach_combat_50_wins",
                    "ACH_COMBAT_50_WINS",
                    AchievementCategory.Combat,
                    AchievementTier.Silver,
                    false,
                    20,
                    "STAT_BATTLES_WON",
                    AchievementRuleSpec.MetricThreshold(AchievementMetricKeys.BattlesWon, 50)),
                new AchievementDefinition(
                    "ach_story_first_steps",
                    "ACH_STORY_FIRST_STEPS",
                    AchievementCategory.Story,
                    AchievementTier.Bronze,
                    false,
                    1,
                    null,
                    AchievementRuleSpec.StoryEventAll(new[] { "beginner_quest_complete" })),
                new AchievementDefinition(
                    "ach_capture_first",
                    "ACH_CAPTURE_FIRST",
                    AchievementCategory.Capture,
                    AchievementTier.Bronze,
                    false,
                    20,
                    "STAT_CREATURES_CAPTURED",
                    AchievementRuleSpec.MetricThreshold(AchievementMetricKeys.CreaturesCapturedTotal, 1)),
            };

            var metrics = new Dictionary<string, int>
            {
                [AchievementMetricKeys.BattlesWon] = 25,
                [AchievementMetricKeys.CreaturesCapturedTotal] = 0,
            };

            var snapshot = new AchievementProgressSnapshot(
                saveFormatVersion: 29,
                metrics: metrics,
                completedStoryEvents: new[] { "beginner_quest_complete" });

            AchievementEvaluationResult result = AchievementEvaluator.Evaluate(definitions, snapshot);

            Assert.That(result.TotalCount, Is.EqualTo(3));
            Assert.That(result.UnlockedCount, Is.EqualTo(1));
            Assert.That(result.CompletionPermille, Is.EqualTo(333));

            Assert.That(result.AllEntries[0].Id, Is.EqualTo("ach_story_first_steps"));
            Assert.That(result.AllEntries[1].Id, Is.EqualTo("ach_capture_first"));
            Assert.That(result.AllEntries[2].Id, Is.EqualTo("ach_combat_50_wins"));

            Assert.That(result.UnlockedEntries.Count, Is.EqualTo(1));
            Assert.That(result.NewlyUnlockedEntries.Count, Is.EqualTo(1));
            Assert.That(result.NewlyUnlockedEntries[0].SteamApiName, Is.EqualTo("ACH_STORY_FIRST_STEPS"));
            Assert.That(result.NewlyUnlockedEntries[0].ProgressPermille, Is.EqualTo(1000));

            Assert.That(result.InProgressEntries.Count, Is.EqualTo(1));
            Assert.That(result.InProgressEntries[0].Id, Is.EqualTo("ach_combat_50_wins"));
            Assert.That(result.InProgressEntries[0].CurrentValue, Is.EqualTo(25));
            Assert.That(result.InProgressEntries[0].TargetValue, Is.EqualTo(50));
            Assert.That(result.InProgressEntries[0].ProgressPermille, Is.EqualTo(500));

            Assert.That(result.LockedEntries.Count, Is.EqualTo(1));
            Assert.That(result.LockedEntries[0].Id, Is.EqualTo("ach_capture_first"));
            Assert.That(result.LockedEntries[0].ProgressPermille, Is.EqualTo(0));
        }

        [Test]
        public void Evaluate_is_monotonic_for_previously_unlocked_achievements()
        {
            var def = new AchievementDefinition(
                "ach_homestead_first",
                "ACH_HOMESTEAD_FIRST",
                AchievementCategory.Homestead,
                AchievementTier.Bronze,
                false,
                1,
                "STAT_HOMESTEADS_LIBERATED",
                AchievementRuleSpec.MetricThreshold(AchievementMetricKeys.HomesteadsLiberated, 1));

            var snapshot = new AchievementProgressSnapshot(
                saveFormatVersion: 29,
                metrics: new Dictionary<string, int> { [AchievementMetricKeys.HomesteadsLiberated] = 0 },
                previouslyUnlockedIds: new[] { "ach_homestead_first" });

            AchievementEvaluationEntry entry = AchievementEvaluator.EvaluateSingle(def, snapshot);

            Assert.That(entry.Status, Is.EqualTo(AchievementStatus.Unlocked));
            Assert.That(entry.NewlyUnlocked, Is.False);
            Assert.That(entry.ProgressPermille, Is.EqualTo(1000));
            Assert.That(entry.CurrentValue, Is.EqualTo(1));
        }

        [Test]
        public void Evaluate_handles_story_any_mythic_all_mythic_count_codex_all_and_compound_rules()
        {
            var definitions = new[]
            {
                new AchievementDefinition(
                    "ach_story_polar_awakening",
                    "ACH_STORY_POLAR_AWAKENING",
                    AchievementCategory.Story,
                    AchievementTier.Silver,
                    true,
                    1,
                    null,
                    AchievementRuleSpec.StoryEventAny(new[]
                    {
                        "polar_mythic_thunder_awakened",
                        "polar_mythic_shadow_awakened",
                    })),
                new AchievementDefinition(
                    "ach_mythic_four_winds",
                    "ACH_MYTHIC_FOUR_WINDS",
                    AchievementCategory.Mythic,
                    AchievementTier.Gold,
                    false,
                    2,
                    null,
                    AchievementRuleSpec.MythicCapturedAll(new[] { "wind", "forest", "fire", "mountain" })),
                new AchievementDefinition(
                    "ach_mythic_first",
                    "ACH_MYTHIC_FIRST",
                    AchievementCategory.Mythic,
                    AchievementTier.Silver,
                    false,
                    3,
                    "STAT_MYTHICS_CAPTURED",
                    AchievementRuleSpec.MythicCapturedCount(1)),
                new AchievementDefinition(
                    "ach_codex_specific",
                    "ACH_CODEX_SPECIFIC",
                    AchievementCategory.Codex,
                    AchievementTier.Bronze,
                    false,
                    4,
                    null,
                    AchievementRuleSpec.CodexEntriesAll(new[] { "cre_starter_a", "cre_starter_b" })),
                new AchievementDefinition(
                    "ach_craft_master_artisan",
                    "ACH_CRAFT_MASTER_ARTISAN",
                    AchievementCategory.Crafting,
                    AchievementTier.Gold,
                    false,
                    5,
                    null,
                    AchievementRuleSpec.CompoundAll(new[]
                    {
                        AchievementRuleSpec.MetricThreshold(AchievementMetricKeys.ItemsCraftedTotal, 50),
                        AchievementRuleSpec.MetricThreshold(AchievementMetricKeys.DishesCookedTotal, 30),
                    })),
            };

            var codex = new CodexProgress();
            codex.Record(CodexEvent.Capture, "cre_starter_a");
            codex.Record(CodexEvent.Encounter, "cre_starter_b");
            AchievementProgressSnapshot.ExtractCodexCounts(
                codex,
                out int creaturesBasic,
                out int creaturesComplete,
                out int charactersComplete,
                out int skillsComplete,
                out IReadOnlyList<string> completedCodexIds);

            Assert.That(creaturesBasic, Is.EqualTo(2));
            Assert.That(creaturesComplete, Is.EqualTo(1));
            Assert.That(charactersComplete, Is.EqualTo(0));
            Assert.That(skillsComplete, Is.EqualTo(0));

            var snapshot = new AchievementProgressSnapshot(
                saveFormatVersion: 29,
                metrics: new Dictionary<string, int>
                {
                    [AchievementMetricKeys.ItemsCraftedTotal] = 55,
                    [AchievementMetricKeys.DishesCookedTotal] = 12,
                },
                completedStoryEvents: new[] { "polar_mythic_shadow_awakened" },
                capturedMythicIds: new[] { "wind", "fire" },
                completedCodexIds: completedCodexIds);

            AchievementEvaluationResult result = AchievementEvaluator.Evaluate(definitions, snapshot);

            Assert.That(result.AllEntries[0].Status, Is.EqualTo(AchievementStatus.Unlocked));
            Assert.That(result.AllEntries[1].Status, Is.EqualTo(AchievementStatus.InProgress));
            Assert.That(result.AllEntries[1].CurrentValue, Is.EqualTo(2));
            Assert.That(result.AllEntries[1].TargetValue, Is.EqualTo(4));
            Assert.That(result.AllEntries[1].ProgressPermille, Is.EqualTo(500));

            Assert.That(result.AllEntries[2].Status, Is.EqualTo(AchievementStatus.Unlocked));

            Assert.That(result.AllEntries[3].Status, Is.EqualTo(AchievementStatus.InProgress));
            Assert.That(result.AllEntries[3].CurrentValue, Is.EqualTo(1));
            Assert.That(result.AllEntries[3].TargetValue, Is.EqualTo(2));

            Assert.That(result.AllEntries[4].Status, Is.EqualTo(AchievementStatus.InProgress));
            Assert.That(result.AllEntries[4].CurrentValue, Is.EqualTo(1));
            Assert.That(result.AllEntries[4].TargetValue, Is.EqualTo(2));
            Assert.That(result.AllEntries[4].ProgressPermille, Is.EqualTo(500));
        }

        [Test]
        public void Evaluate_is_repeatably_deterministic_and_enforces_contracts()
        {
            var def = new AchievementDefinition(
                "ach_story_first_trial",
                "ACH_STORY_FIRST_TRIAL",
                AchievementCategory.Story,
                AchievementTier.Bronze,
                false,
                1,
                "STAT_TRIALS_COMPLETED",
                AchievementRuleSpec.MetricThreshold(AchievementMetricKeys.TrialsCompleted, 1));

            var snapshot = new AchievementProgressSnapshot(
                saveFormatVersion: 29,
                metrics: new Dictionary<string, int> { [AchievementMetricKeys.TrialsCompleted] = 3 });

            AchievementEvaluationResult r1 = AchievementEvaluator.Evaluate(new[] { def }, snapshot);
            AchievementEvaluationResult r2 = AchievementEvaluator.Evaluate(new[] { def }, snapshot);

            Assert.That(r1.UnlockedCount, Is.EqualTo(r2.UnlockedCount));
            Assert.That(r1.CompletionPermille, Is.EqualTo(r2.CompletionPermille));
            Assert.That(r1.AllEntries[0].CurrentValue, Is.EqualTo(1));

            Assert.Throws<ContractException>(() => AchievementEvaluator.Evaluate(new[] { def, def }, snapshot));
            Assert.Throws<ContractException>(() => AchievementRuleSpec.MetricThreshold(" ", 1));
            Assert.Throws<ContractException>(() => AchievementRuleSpec.MetricThreshold("trials_completed", 0));
            Assert.Throws<ContractException>(() => new AchievementProgressSnapshot(0));
        }
    }
}
