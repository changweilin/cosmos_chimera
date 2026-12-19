using NUnit.Framework;

namespace Cosmimera.Lobby.Tests
{
    public sealed class SilentCanopyRulesTests
    {
        private static StoryProgressSnapshot MakeSnapshot(
            bool rivalQuestDone = false,
            bool ngPlusUnlocked = false,
            params string[] events)
        {
            return new StoryProgressSnapshot(
                tutorialDone: true,
                foodQuestDone: false,
                migratoryReturnDone: false,
                cradleFriendDuelDone: false,
                weaponQuestDone: false,
                armorQuestDone: false,
                rivalQuestDone: rivalQuestDone,
                ngPlusUnlocked: ngPlusUnlocked,
                completedTrialsCount: 0,
                firstLoopPolarMythic: null,
                completedEvents: events);
        }

        [Test]
        public void IsCanopyPlanet_matches_mother_and_cradle_only()
        {
            Assert.That(SilentCanopyRules.IsCanopyPlanet(true, "verdant_planet", false), Is.True);
            Assert.That(SilentCanopyRules.IsCanopyPlanet(false, SilentCanopyRules.CradlePlanetTypeId, false), Is.True);
            Assert.That(SilentCanopyRules.IsCanopyPlanet(false, "verdant_planet", false), Is.False);
            Assert.That(SilentCanopyRules.IsCanopyPlanet(false, null, false), Is.False);
            Assert.That(SilentCanopyRules.IsCanopyPlanet(true, "verdant_planet", true), Is.False);
            Assert.That(SilentCanopyRules.IsCanopyPlanet(false, SilentCanopyRules.CradlePlanetTypeId, true), Is.False);
        }

        [Test]
        public void IsCanopyActive_dissipates_after_ch07_finale_or_veil_shattered()
        {
            Assert.That(SilentCanopyRules.IsCanopyActive(true, "verdant_planet", false, null), Is.True);
            Assert.That(SilentCanopyRules.IsCanopyActive(true, "verdant_planet", false, MakeSnapshot()), Is.True);
            Assert.That(SilentCanopyRules.IsCanopyActive(false, SilentCanopyRules.CradlePlanetTypeId, false, MakeSnapshot()), Is.True);

            // Random planet / Homestead never show canopy.
            Assert.That(SilentCanopyRules.IsCanopyActive(false, "lava_planet", false, MakeSnapshot()), Is.False);
            Assert.That(SilentCanopyRules.IsCanopyActive(false, SilentCanopyRules.CradlePlanetTypeId, true, MakeSnapshot()), Is.False);

            // Any Ch.07 completion signal dissipates the canopy permanently.
            Assert.That(SilentCanopyRules.IsCanopyActive(true, "verdant_planet", false,
                MakeSnapshot(rivalQuestDone: true)), Is.False);
            Assert.That(SilentCanopyRules.IsCanopyActive(true, "verdant_planet", false,
                MakeSnapshot(ngPlusUnlocked: true)), Is.False);
            Assert.That(SilentCanopyRules.IsCanopyActive(true, "verdant_planet", false,
                MakeSnapshot(events: new[] { BlackHoleMainStoryArcRules.EventPalacePhase3Finale })), Is.False);
            Assert.That(SilentCanopyRules.IsCanopyActive(false, SilentCanopyRules.CradlePlanetTypeId, false,
                MakeSnapshot(events: new[] { StoryFlags.Ch07S05VeilShattered })), Is.False);
        }

        [Test]
        public void EvaluateTargetStrength_suppresses_indoors()
        {
            Assert.That(SilentCanopyRules.EvaluateTargetStrength(true, false), Is.EqualTo(1f));
            Assert.That(SilentCanopyRules.EvaluateTargetStrength(true, true), Is.EqualTo(0f));
            Assert.That(SilentCanopyRules.EvaluateTargetStrength(false, false), Is.EqualTo(0f));
            Assert.That(SilentCanopyRules.EvaluateTargetStrength(false, true), Is.EqualTo(0f));
        }
    }
}
