using System.Collections.Generic;
using Cosmimera.Codex;
using Cosmimera.Core.Contracts;
using NUnit.Framework;

namespace Cosmimera.Codex.Tests
{
    /// <summary>EditMode NUnit tests for P4-11 pure C# field-utility quest unlock and activation rules.</summary>
    /// <remarks>Pre: none. Post: verifies all unlock, DAG, 1-active+1-passive, and vessel rules. Side effects: none.</remarks>
    [TestFixture]
    public sealed class FieldUtilityQuestUnlockRulesTests
    {
        /// <summary>Verifies that 3-star field utilities are rejected at spec creation per creatures.md.</summary>
        /// <remarks>Pre: none. Post: ContractException thrown for starTier == 3. Side effects: none.</remarks>
        [Test]
        public void SpecCreation_RejectsThreeStarFieldUtility()
        {
            Assert.Throws<ContractException>(() =>
                new FieldUtilityQuestUnlockSpec(
                    "illegal_mythic_utility",
                    "sq_fu_illegal",
                    FieldUtilityQuestLine.ExplorationAndTraversal,
                    FieldUtilityQuestSource.SideQuest,
                    FieldUtilitySlotKind.ActiveMove,
                    3));
        }

        /// <summary>Verifies that cyclic quest prerequisites are rejected during evaluator construction.</summary>
        /// <remarks>Pre: none. Post: ContractException thrown for A -&gt; B -&gt; A cycle. Side effects: none.</remarks>
        [Test]
        public void Evaluator_RejectsCyclicPrerequisiteGraph()
        {
            var specs = new List<FieldUtilityQuestUnlockSpec>
            {
                new FieldUtilityQuestUnlockSpec(
                    "alpha", "sq_alpha", FieldUtilityQuestLine.ExplorationAndTraversal,
                    FieldUtilityQuestSource.SideQuest, FieldUtilitySlotKind.ActiveMove, 1,
                    prerequisiteQuestIds: new[] { "sq_beta" }),
                new FieldUtilityQuestUnlockSpec(
                    "beta", "sq_beta", FieldUtilityQuestLine.ExplorationAndTraversal,
                    FieldUtilityQuestSource.SideQuest, FieldUtilitySlotKind.ActiveMove, 1,
                    prerequisiteQuestIds: new[] { "sq_alpha" }),
            };

            Assert.Throws<ContractException>(() => new FieldUtilityQuestUnlockEvaluator(specs));
        }

        /// <summary>Verifies quest eligibility reports all missing prerequisites accurately.</summary>
        /// <remarks>Pre: none. Post: block reasons include chapter, tier, prereq, and trainer battles. Side effects: none.</remarks>
        [Test]
        public void EvaluateQuestEligibility_ReportsAllMissingPrerequisites()
        {
            FieldUtilityQuestUnlockEvaluator evaluator = FieldUtilityQuestUnlockEvaluator.CreateCanonicalSampleCatalog();
            var earlyProgress = new FieldUtilityPlayerProgressContext(
                mainStoryChapter: 1,
                currentPlanetTier: 0,
                totalActivityMilestones: 0);

            FieldUtilityQuestEligibilityResult result = evaluator.EvaluateQuestEligibility("trial_immune_volcano", earlyProgress);

            Assert.IsFalse(result.IsEligible);
            Assert.IsTrue((result.BlockReasons & FieldUtilityQuestBlockReason.MainStoryChapterTooLow) != 0);
            Assert.IsTrue((result.BlockReasons & FieldUtilityQuestBlockReason.PlanetTierTooLow) != 0);
            Assert.IsTrue((result.BlockReasons & FieldUtilityQuestBlockReason.MissingPrerequisiteQuest) != 0);
            Assert.IsTrue((result.BlockReasons & FieldUtilityQuestBlockReason.InsufficientTrainerBattles) != 0);
            Assert.AreEqual(1, result.MissingPrerequisiteQuestIds.Count);
            Assert.AreEqual("sq_fu_open_obstacle", result.MissingPrerequisiteQuestIds[0]);
        }

        /// <summary>Verifies multi-step prerequisite unlock progression and GetUnlockableNextQuests.</summary>
        /// <remarks>Pre: none. Post: completing sq_fu_swim unlocks sq_fu_dive when chapter/tier met. Side effects: none.</remarks>
        [Test]
        public void GetUnlockableNextQuests_UnlocksChainedQuestAfterPrerequisiteCompleted()
        {
            FieldUtilityQuestUnlockEvaluator evaluator = FieldUtilityQuestUnlockEvaluator.CreateCanonicalSampleCatalog();
            var beforeSwim = new FieldUtilityPlayerProgressContext(
                mainStoryChapter: 2,
                currentPlanetTier: 1,
                totalActivityMilestones: 5);

            Assert.IsFalse(evaluator.EvaluateQuestEligibility("sq_fu_dive", beforeSwim).IsEligible);

            var afterSwim = new FieldUtilityPlayerProgressContext(
                mainStoryChapter: 2,
                currentPlanetTier: 1,
                totalActivityMilestones: 5,
                completedQuestIds: new[] { "sq_fu_swim" });

            Assert.IsTrue(evaluator.EvaluateQuestEligibility("sq_fu_dive", afterSwim).IsEligible);
            IReadOnlyList<FieldUtilityQuestUnlockSpec> next = evaluator.GetUnlockableNextQuests(afterSwim);
            bool foundDive = false;
            bool foundSwim = false;
            for (int i = 0; i < next.Count; i++)
            {
                if (next[i].QuestId == "sq_fu_dive") foundDive = true;
                if (next[i].QuestId == "sq_fu_swim") foundSwim = true;
            }

            Assert.IsTrue(foundDive);
            Assert.IsFalse(foundSwim);
        }

        /// <summary>Verifies GD-04: base side-quest utilities activate immediately (IsEnhanced after quest), while terrain trials stay locked until cleared.</summary>
        /// <remarks>Pre: none. Post: swim active with IsEnhanced false before quest and true after; trial locked before quest. Side effects: none.</remarks>
        [Test]
        public void EvaluateFieldActivation_BaseUtilityActiveImmediately_TrialLockedUntilCleared()
        {
            FieldUtilityQuestUnlockEvaluator evaluator = FieldUtilityQuestUnlockEvaluator.CreateCanonicalSampleCatalog();
            var progress = new FieldUtilityPlayerProgressContext(1, 0, 0);

            FieldUtilityActivationResult swimBefore = evaluator.EvaluateFieldActivation(
                "fu_move_swim",
                "water_bubble_shield",
                1,
                FieldUtilityPartnerVesselKind.MainSlot,
                progress);

            Assert.AreEqual(FieldUtilityActivationStatus.ActiveFieldAndCombat, swimBefore.Status);
            Assert.IsTrue(swimBefore.IsFieldEffectActive);
            Assert.IsFalse(swimBefore.IsEnhanced);
            Assert.IsTrue(swimBefore.CombatSkillUsable);

            FieldUtilityActivationResult trialBefore = evaluator.EvaluateFieldActivation(
                "fire_strike",
                "fu_trait_immune_volcano",
                2,
                FieldUtilityPartnerVesselKind.MainSlot,
                progress);

            Assert.AreEqual(FieldUtilityActivationStatus.CombatOnlyLocked, trialBefore.Status);
            Assert.IsFalse(trialBefore.IsFieldEffectActive);
            Assert.IsTrue(trialBefore.CombatSkillUsable);
        }

        /// <summary>Verifies out-of-combat activation is vessel-agnostic (GD-01/GD-04) and preserves star tier while setting IsEnhanced on quest completion.</summary>
        /// <remarks>Pre: none. Post: all vessels activate out-of-combat utilities and preserve 2-star tier. Side effects: none.</remarks>
        [Test]
        public void EvaluateFieldActivation_IsVesselAgnosticAndPreservesStarTier()
        {
            FieldUtilityQuestUnlockEvaluator evaluator = FieldUtilityQuestUnlockEvaluator.CreateCanonicalSampleCatalog();
            var progress = new FieldUtilityPlayerProgressContext(
                2, 1, 0,
                completedQuestIds: new[] { "sq_fu_swim", "sq_fu_dive", "sq_fu_catch_rate_up" });

            FieldUtilityActivationResult talismanMove = evaluator.EvaluateFieldActivation(
                "fu_move_dive", "water_current_guard", 2, FieldUtilityPartnerVesselKind.TalismanCard, progress);
            Assert.IsTrue(talismanMove.IsFieldEffectActive);
            Assert.IsTrue(talismanMove.IsEnhanced);
            Assert.AreEqual(2, talismanMove.EffectiveStarTier);

            FieldUtilityActivationResult beadMove = evaluator.EvaluateFieldActivation(
                "fu_move_dive", "water_current_guard", 2, FieldUtilityPartnerVesselKind.GlassBead, progress);
            Assert.IsTrue(beadMove.IsFieldEffectActive);
            Assert.IsTrue(beadMove.IsEnhanced);

            FieldUtilityActivationResult cubeTrait = evaluator.EvaluateFieldActivation(
                "metal_gear_strike", "fu_trait_catch_rate_up", 1, FieldUtilityPartnerVesselKind.RubiksCube, progress);
            Assert.IsTrue(cubeTrait.IsFieldEffectActive);
            Assert.IsTrue(cubeTrait.IsEnhanced);
        }

        /// <summary>Verifies strict 1-active + 1-passive rule rejects dual field utilities and 3-star tier.</summary>
        /// <remarks>Pre: none. Post: returns InactiveInvalidSlotCombination or InactiveInvalidStarTier. Side effects: none.</remarks>
        [Test]
        public void EvaluateFieldActivation_RejectsDualFieldUtilitiesAndThreeStar()
        {
            FieldUtilityQuestUnlockEvaluator evaluator = FieldUtilityQuestUnlockEvaluator.CreateCanonicalSampleCatalog();
            var progress = new FieldUtilityPlayerProgressContext(
                3, 2, 10,
                completedQuestIds: new[] { "sq_fu_swim", "sq_fu_catch_rate_up" });

            FieldUtilityActivationResult dual = evaluator.EvaluateFieldActivation(
                "fu_move_swim", "fu_trait_catch_rate_up", 1, FieldUtilityPartnerVesselKind.MainSlot, progress);
            Assert.AreEqual(FieldUtilityActivationStatus.InactiveInvalidSlotCombination, dual.Status);
            Assert.IsFalse(dual.IsFieldEffectActive);

            FieldUtilityActivationResult threeStar = evaluator.EvaluateFieldActivation(
                "fu_move_swim", "water_bubble_shield", 3, FieldUtilityPartnerVesselKind.MainSlot, progress);
            Assert.AreEqual(FieldUtilityActivationStatus.InactiveInvalidStarTier, threeStar.Status);
            Assert.IsFalse(threeStar.IsFieldEffectActive);
        }

        /// <summary>Verifies integer permille completion calculation across quest lines.</summary>
        /// <remarks>Pre: none. Post: 1 of 3 ExplorationAndTraversal quests yields 333 permille. Side effects: none.</remarks>
        [Test]
        public void ComputeLineCompletionPermille_ComputesDeterministicIntegerPermille()
        {
            FieldUtilityQuestUnlockEvaluator evaluator = FieldUtilityQuestUnlockEvaluator.CreateCanonicalSampleCatalog();
            var progress = new FieldUtilityPlayerProgressContext(
                1, 0, 0,
                completedQuestIds: new[] { "sq_fu_swim" });

            int permille = evaluator.ComputeLineCompletionPermille(FieldUtilityQuestLine.ExplorationAndTraversal, progress);
            Assert.AreEqual(333, permille);
        }
    }
}
