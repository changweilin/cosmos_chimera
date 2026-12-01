using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using NUnit.Framework;

namespace Cosmimera.Lobby.Tests
{
    public sealed class MythicStoryRulesTests
    {
        private static StoryProgressSnapshot Progress(
            bool ngPlus = false,
            MythicBeastId? firstPolar = null,
            IEnumerable<string> captured = null,
            IReadOnlyList<RoamingMythicState> roamers = null)
        {
            return new StoryProgressSnapshot(
                true, true, true, true, true, true, ngPlus, ngPlus,
                10, firstPolar, null, null, captured, roamers);
        }

        [Test]
        public void Polar_mythic_assignment_and_boss_teams_match_design()
        {
            Assert.That(MythicStoryRules.PolarMythicForSettlement(7), Is.EqualTo(MythicBeastId.Thunder));
            Assert.That(MythicStoryRules.PolarMythicForSettlement(8), Is.EqualTo(MythicBeastId.Shadow));

            CollectionAssert.AreEqual(
                new[] { MythicBeastId.Thunder, MythicBeastId.Wind, MythicBeastId.Fire },
                MythicStoryRules.BossTeamForPolarMythic(MythicBeastId.Thunder));
            CollectionAssert.AreEqual(
                new[] { MythicBeastId.Shadow, MythicBeastId.Mountain, MythicBeastId.Forest },
                MythicStoryRules.BossTeamForPolarMythic(MythicBeastId.Shadow));

            CollectionAssert.AreEqual(
                new[] { MythicBeastId.Wind, MythicBeastId.Fire },
                MythicStoryRules.RoamingPairForPolarMythic(MythicBeastId.Thunder));
            CollectionAssert.AreEqual(
                new[] { MythicBeastId.Mountain, MythicBeastId.Forest },
                MythicStoryRules.RoamingPairForPolarMythic(MythicBeastId.Shadow));
        }

        [Test]
        public void Loop1_allows_whichever_pole_is_reached_first_and_locks_the_other_until_ng_plus()
        {
            // Fresh loop 1: both poles eligible before either is triggered.
            StoryProgressSnapshot fresh = Progress();
            StoryEncounterPlan p8 = MythicStoryRules.EvaluatePolarMythicTrigger(7, fresh, "洛恩", "雨森澄羽");
            StoryEncounterPlan p9 = MythicStoryRules.EvaluatePolarMythicTrigger(8, fresh, "洛恩", "雨森澄羽");
            Assert.That(p8.Kind, Is.EqualTo(StoryEncounterKind.PolarMythic));
            Assert.That(p8.PrimaryMythic, Is.EqualTo(MythicBeastId.Thunder));
            Assert.That(p8.BossTeam.Count, Is.EqualTo(3));
            Assert.That(p9.Kind, Is.EqualTo(StoryEncounterKind.PolarMythic));
            Assert.That(p9.PrimaryMythic, Is.EqualTo(MythicBeastId.Shadow));
            Assert.That(p9.BossTeam.Count, Is.EqualTo(3));

            // Player reached #8 (Thunder) first in loop 1 → #9 (Shadow) blocked until NG+.
            StoryProgressSnapshot loop1Thunder = Progress(
                ngPlus: false,
                firstPolar: MythicBeastId.Thunder,
                captured: new[] { "thunder" });
            Assert.That(MythicStoryRules.EvaluatePolarMythicTrigger(7, loop1Thunder, "洛恩", "雨森澄羽").Kind,
                Is.EqualTo(StoryEncounterKind.None));
            Assert.That(MythicStoryRules.EvaluatePolarMythicTrigger(8, loop1Thunder, "洛恩", "雨森澄羽").Kind,
                Is.EqualTo(StoryEncounterKind.None));

            // In NG+, visiting #9 (Shadow) triggers Shadow + Mountain + Forest.
            StoryProgressSnapshot ngpAfterThunder = Progress(
                ngPlus: true,
                firstPolar: MythicBeastId.Thunder,
                captured: new[] { "thunder" });
            StoryEncounterPlan ngpShadow = MythicStoryRules.EvaluatePolarMythicTrigger(8, ngpAfterThunder, "洛恩", "雨森澄羽");
            Assert.That(ngpShadow.Kind, Is.EqualTo(StoryEncounterKind.PolarMythic));
            Assert.That(ngpShadow.PrimaryMythic, Is.EqualTo(MythicBeastId.Shadow));

            // Symmetric case: player reached #9 (Shadow) first in loop 1 → #8 (Thunder) blocked until NG+.
            StoryProgressSnapshot loop1Shadow = Progress(
                ngPlus: false,
                firstPolar: MythicBeastId.Shadow,
                captured: new[] { "shadow" });
            Assert.That(MythicStoryRules.EvaluatePolarMythicTrigger(7, loop1Shadow, "洛恩", "雨森澄羽").Kind,
                Is.EqualTo(StoryEncounterKind.None));

            StoryProgressSnapshot ngpAfterShadow = Progress(
                ngPlus: true,
                firstPolar: MythicBeastId.Shadow,
                captured: new[] { "shadow" });
            StoryEncounterPlan ngpThunder = MythicStoryRules.EvaluatePolarMythicTrigger(7, ngpAfterShadow, "洛恩", "雨森澄羽");
            Assert.That(ngpThunder.Kind, Is.EqualTo(StoryEncounterKind.PolarMythic));
            Assert.That(ngpThunder.PrimaryMythic, Is.EqualTo(MythicBeastId.Thunder));
        }

        [Test]
        public void Roaming_beasts_move_deterministically_across_mother_and_cradle_and_keep_hp_and_status_on_flee()
        {
            const ulong seed = 20261121UL;
            List<RoamingMythicState> a = MythicStoryRules.CreateReleasedRoamers(MythicBeastId.Thunder, seed, 32, 12);
            List<RoamingMythicState> b = MythicStoryRules.CreateReleasedRoamers(MythicBeastId.Thunder, seed, 32, 12);

            Assert.That(a.Count, Is.EqualTo(2));
            Assert.That(a[0].Beast, Is.EqualTo(MythicBeastId.Wind));
            Assert.That(a[1].Beast, Is.EqualTo(MythicBeastId.Fire));
            Assert.That(a[0].HpPermille, Is.EqualTo(1000));
            Assert.That(a[0].RegionIndex, Is.EqualTo(b[0].RegionIndex));
            Assert.That(a[0].Planet, Is.EqualTo(b[0].Planet));

            List<RoamingMythicState> moved = MythicStoryRules.AdvanceRoaming(a, seed, 1, 32, 12);
            Assert.That(moved.Count, Is.EqualTo(2));
            for (int i = 0; i < 2; i++)
            {
                if (moved[i].Planet == a[i].Planet)
                {
                    Assert.That(moved[i].RegionIndex, Is.Not.EqualTo(a[i].RegionIndex));
                }
            }

            // Gold/Silver flee: damaged HP & status persist and beast relocates immediately.
            RoamingMythicState fled = MythicStoryRules.ApplyFleeOutcome(
                moved[0], 340, "burn", seed, 2, 32, 12);
            Assert.That(fled.Beast, Is.EqualTo(moved[0].Beast));
            Assert.That(fled.HpPermille, Is.EqualTo(340));
            Assert.That(fled.StatusAilmentId, Is.EqualTo("burn"));
            if (fled.Planet == moved[0].Planet)
            {
                Assert.That(fled.RegionIndex, Is.Not.EqualTo(moved[0].RegionIndex));
            }

            List<RoamingMythicState> found = MythicStoryRules.FindRoamingInRegion(
                new[] { fled }, fled.Planet, fled.RegionIndex);
            Assert.That(found.Count, Is.EqualTo(1));
            Assert.That(found[0].Beast, Is.EqualTo(fled.Beast));
        }

        [Test]
        public void Art_of_war_unlocks_only_after_all_six_base_mythics_are_captured()
        {
            StoryProgressSnapshot fiveOnly = Progress(
                ngPlus: true,
                firstPolar: MythicBeastId.Thunder,
                captured: new[] { "wind", "forest", "fire", "mountain", "thunder" });
            Assert.That(MythicStoryRules.HasAllSixBaseMythics(fiveOnly), Is.False);
            Assert.That(MythicStoryRules.CanTriggerArtOfWar(fiveOnly), Is.False);
            Assert.That(MythicStoryRules.EvaluateArtOfWarTrigger(fiveOnly).Kind, Is.EqualTo(StoryEncounterKind.None));

            StoryProgressSnapshot allSix = Progress(
                ngPlus: true,
                firstPolar: MythicBeastId.Thunder,
                captured: new[] { "wind", "forest", "fire", "mountain", "thunder", "shadow" });
            Assert.That(MythicStoryRules.HasAllSixBaseMythics(allSix), Is.True);
            Assert.That(MythicStoryRules.CanTriggerArtOfWar(allSix), Is.True);
            StoryEncounterPlan plan = MythicStoryRules.EvaluateArtOfWarTrigger(allSix);
            Assert.That(plan.Kind, Is.EqualTo(StoryEncounterKind.ArtOfWar));
            Assert.That(plan.PrimaryMythic, Is.EqualTo(MythicBeastId.ArtOfWar));

            StoryProgressSnapshot allSeven = Progress(
                ngPlus: true,
                firstPolar: MythicBeastId.Thunder,
                captured: new[] { "wind", "forest", "fire", "mountain", "thunder", "shadow", "art_of_war" });
            Assert.That(MythicStoryRules.CanTriggerArtOfWar(allSeven), Is.False);
        }

        [Test]
        public void Invalid_preconditions_throw_contract_exception()
        {
            StoryProgressSnapshot snap = Progress();
            Assert.Throws<ContractException>(() => MythicStoryRules.PolarMythicForSettlement(6));
            Assert.Throws<ContractException>(() => MythicStoryRules.BossTeamForPolarMythic(MythicBeastId.Wind));
            Assert.Throws<ContractException>(() => MythicStoryRules.RoamingPairForPolarMythic(MythicBeastId.ArtOfWar));
            Assert.Throws<ContractException>(() => MythicStoryRules.HasAllSixBaseMythics(null));
            Assert.Throws<ContractException>(() => MythicStoryRules.EvaluatePolarMythicTrigger(0, snap, "a", "b"));
            Assert.Throws<ContractException>(() => MythicStoryRules.EvaluatePolarMythicTrigger(7, null, "a", "b"));
            Assert.Throws<ContractException>(() => MythicStoryRules.CreateReleasedRoamers(MythicBeastId.Fire, 1, 32, 12));
            Assert.Throws<ContractException>(() => MythicStoryRules.CreateReleasedRoamers(MythicBeastId.Thunder, 1, 0, 12));
            Assert.Throws<ContractException>(() => MythicStoryRules.AdvanceRoaming(null, 1, 0, 32, 12));
            Assert.Throws<ContractException>(() => MythicStoryRules.AdvanceRoaming(new RoamingMythicState[0], 1, -1, 32, 12));
            var sample = new RoamingMythicState(MythicBeastId.Wind, StoryPlanetId.MotherPlanet, 0, 500, string.Empty);
            Assert.Throws<ContractException>(() => MythicStoryRules.ApplyFleeOutcome(sample, 0, "", 1, 0, 32, 12));
            Assert.Throws<ContractException>(() => MythicStoryRules.FindRoamingInRegion(null, StoryPlanetId.MotherPlanet, 0));
            Assert.Throws<ContractException>(() => MythicStoryRules.CanTriggerArtOfWar(null));
            Assert.Throws<ContractException>(() => MythicStoryRules.EvaluateArtOfWarTrigger(null));
        }
    }
}
