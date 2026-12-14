using System;
using Cosmimera.Core.Audio;
using NUnit.Framework;

namespace Cosmimera.Core.Tests
{
    public sealed class AudioRoutingRulesTests
    {
        private static readonly string[] AllCanonicalBgmIds =
        {
            "bgm_town",
            "bgm_village",
            "bgm_forest",
            "bgm_rainforest",
            "bgm_mountain",
            "bgm_grassland",
            "bgm_desert",
            "bgm_icefield",
            "bgm_swamp",
            "bgm_beach",
            "bgm_ruins",
            "bgm_canyon",
            "bgm_space",
            "bgm_cave",
            "bgm_labyrinth",
            "bgm_deep_sea",
            "bgm_volcano",
            "bgm_tower",
            "bgm_laboratory",
            "bgm_ice_cap",
            "bgm_temple",
            "bgm_boss_asteroid",
            "bgm_boss_dwarf_planet",
            "bgm_boss_planet",
            "bgm_boss_supergiant"
        };

        private static readonly string[] AllMythicLineIds =
        {
            "line_mythic_wind_pterosaur",
            "line_mythic_wood_sauropod",
            "line_mythic_fire_tyrannosaur",
            "line_mythic_earth_triceratops",
            "line_mythic_thunder_garuda",
            "line_mythic_water_kunpeng"
        };

        [Test]
        public void IsKnownBgmTrackId_AcceptsAll25CanonicalTracks_AndRejectsInvalid()
        {
            Assert.AreEqual(25, AllCanonicalBgmIds.Length);
            foreach (string id in AllCanonicalBgmIds)
            {
                Assert.IsTrue(AudioRoutingRules.IsKnownBgmTrackId(id), $"Expected known BGM ID: {id}");
            }

            Assert.IsFalse(AudioRoutingRules.IsKnownBgmTrackId(null));
            Assert.IsFalse(AudioRoutingRules.IsKnownBgmTrackId(string.Empty));
            Assert.IsFalse(AudioRoutingRules.IsKnownBgmTrackId("bgm_nonexistent"));
            Assert.IsFalse(AudioRoutingRules.IsKnownBgmTrackId("BGM_TOWN"));
        }

        [Test]
        public void IsKnownMythicLineId_AcceptsAll6Sm13MythicLines_AndRejectsInvalid()
        {
            Assert.AreEqual(6, AllMythicLineIds.Length);
            foreach (string lineId in AllMythicLineIds)
            {
                Assert.IsTrue(AudioRoutingRules.IsKnownMythicLineId(lineId), $"Expected known mythic line: {lineId}");
            }

            Assert.IsFalse(AudioRoutingRules.IsKnownMythicLineId(null));
            Assert.IsFalse(AudioRoutingRules.IsKnownMythicLineId("line_fire_runepanda"));
        }

        [Test]
        public void Evaluate_Exploration_UsesSceneTrackAndDefaultDucking()
        {
            var ctx = new AudioRoutingContext(AudioGameState.Exploration, "bgm_forest");
            AudioRoutingDecision decision = AudioRoutingRules.Evaluate(ctx);

            Assert.AreEqual("bgm_forest", decision.TargetBgmTrackId);
            Assert.AreEqual(AudioGameState.Exploration, decision.EffectiveState);
            Assert.IsFalse(decision.IsBossPriority);
            Assert.IsFalse(decision.IsMythicPriority);
            Assert.AreEqual(0, decision.Ducking.GetBusMillibels(AudioBus.Master));
            Assert.AreEqual(-200, decision.Ducking.GetBusMillibels(AudioBus.Bgm));
            Assert.AreEqual(0, decision.Ducking.GetBusMillibels(AudioBus.Sfx));
            Assert.AreEqual(-100, decision.Ducking.GetBusMillibels(AudioBus.Ambient));
            Assert.AreEqual(0, decision.Ducking.GetBusMillibels(AudioBus.Ui));
            Assert.AreEqual(0, decision.Ducking.GetBusMillibels(AudioBus.Voice));
            Assert.AreEqual(AudioRoutingRules.OpenLowPassCutoffHz, decision.Ducking.LowPassCutoffHz);
            Assert.AreEqual(1200, decision.Ducking.CrossfadeMs);
        }

        [Test]
        public void Evaluate_Exploration_FallsBackToTownWhenTrackUnknown()
        {
            var ctx = new AudioRoutingContext(AudioGameState.Exploration, "bgm_invalid_zone");
            AudioRoutingDecision decision = AudioRoutingRules.Evaluate(ctx);

            Assert.AreEqual(AudioRoutingRules.DefaultExplorationTrackId, decision.TargetBgmTrackId);
        }

        [Test]
        public void Evaluate_Dialogue_PrioritizesVoiceAndDucksBgmSfxAmbient()
        {
            var ctx = new AudioRoutingContext(AudioGameState.Dialogue, "bgm_village");
            AudioRoutingDecision decision = AudioRoutingRules.Evaluate(ctx);

            Assert.AreEqual("bgm_village", decision.TargetBgmTrackId);
            Assert.AreEqual(0, decision.Ducking.VoiceMb);
            Assert.AreEqual(-900, decision.Ducking.BgmMb);
            Assert.AreEqual(-1200, decision.Ducking.SfxMb);
            Assert.AreEqual(-800, decision.Ducking.AmbientMb);
            Assert.AreEqual(0, decision.Ducking.UiMb);
            Assert.AreEqual(300, decision.Ducking.CrossfadeMs);
        }

        [Test]
        public void Evaluate_NormalCombat_RetainsSceneOrFallsBackToGrassland()
        {
            var validCtx = new AudioRoutingContext(AudioGameState.NormalCombat, "bgm_volcano");
            AudioRoutingDecision validDecision = AudioRoutingRules.Evaluate(validCtx);
            Assert.AreEqual("bgm_volcano", validDecision.TargetBgmTrackId);
            Assert.AreEqual(0, validDecision.Ducking.SfxMb);
            Assert.AreEqual(-200, validDecision.Ducking.BgmMb);
            Assert.AreEqual(-600, validDecision.Ducking.AmbientMb);
            Assert.IsFalse(validDecision.IsBossPriority);

            var fallbackCtx = new AudioRoutingContext(AudioGameState.NormalCombat, string.Empty);
            Assert.AreEqual(AudioRoutingRules.DefaultCombatTrackId, AudioRoutingRules.Evaluate(fallbackCtx).TargetBgmTrackId);
        }

        [TestCase(BossScaleTier.Asteroid, false, "bgm_boss_asteroid")]
        [TestCase(BossScaleTier.Asteroid, true, "bgm_boss_dwarf_planet")]
        [TestCase(BossScaleTier.DwarfPlanet, false, "bgm_boss_dwarf_planet")]
        [TestCase(BossScaleTier.DwarfPlanet, true, "bgm_boss_planet")]
        [TestCase(BossScaleTier.Planet, false, "bgm_boss_planet")]
        [TestCase(BossScaleTier.Planet, true, "bgm_boss_supergiant")]
        [TestCase(BossScaleTier.Supergiant, false, "bgm_boss_supergiant")]
        [TestCase(BossScaleTier.Supergiant, true, "bgm_boss_supergiant")]
        [TestCase(BossScaleTier.None, false, "bgm_boss_planet")]
        [TestCase(BossScaleTier.None, true, "bgm_boss_supergiant")]
        public void Evaluate_Boss_RoutesByScaleTierAndEnrageEscalation(
            BossScaleTier tier,
            bool isEnraged,
            string expectedTrackId)
        {
            var ctx = new AudioRoutingContext(AudioGameState.Boss, "bgm_ruins", tier, string.Empty, isEnraged);
            AudioRoutingDecision decision = AudioRoutingRules.Evaluate(ctx);

            Assert.AreEqual(expectedTrackId, decision.TargetBgmTrackId);
            Assert.IsTrue(decision.IsBossPriority);
            Assert.IsFalse(decision.IsMythicPriority);
            Assert.AreEqual(0, decision.Ducking.BgmMb);
            Assert.AreEqual(0, decision.Ducking.SfxMb);
            Assert.AreEqual(-900, decision.Ducking.AmbientMb);
        }

        [Test]
        public void Evaluate_Mythic_RoutesAllSixSm13LinesToSupergiantWithPeakDucking()
        {
            foreach (string lineId in AllMythicLineIds)
            {
                var ctx = new AudioRoutingContext(
                    AudioGameState.Mythic,
                    "bgm_temple",
                    BossScaleTier.Supergiant,
                    lineId,
                    isEnraged: false);
                AudioRoutingDecision decision = AudioRoutingRules.Evaluate(ctx);

                Assert.AreEqual(AudioRoutingRules.BossSupergiantTrackId, decision.TargetBgmTrackId, lineId);
                Assert.IsTrue(decision.IsBossPriority);
                Assert.IsTrue(decision.IsMythicPriority);
                Assert.AreEqual(0, decision.Ducking.BgmMb);
                Assert.AreEqual(-1000, decision.Ducking.AmbientMb);
                Assert.AreEqual(350, decision.Ducking.CrossfadeMs);
            }
        }

        [Test]
        public void Evaluate_Underwater_ForcesDeepSeaAndEngagesLowPassFilter()
        {
            var ctx = new AudioRoutingContext(AudioGameState.Underwater, "bgm_beach");
            AudioRoutingDecision decision = AudioRoutingRules.Evaluate(ctx);

            Assert.AreEqual(AudioRoutingRules.UnderwaterTrackId, decision.TargetBgmTrackId);
            Assert.AreEqual(AudioRoutingRules.UnderwaterLowPassCutoffHz, decision.Ducking.LowPassCutoffHz);
            Assert.AreEqual(-300, decision.Ducking.BgmMb);
            Assert.AreEqual(-400, decision.Ducking.SfxMb);
            Assert.AreEqual(0, decision.Ducking.AmbientMb);
            Assert.AreEqual(-600, decision.Ducking.VoiceMb);
        }

        [Test]
        public void ResolveDucking_UnderwaterOverride_AppliesLowPassToCombatAndPreservesPause()
        {
            BusDuckingProfile submergedCombat = AudioRoutingRules.ResolveDucking(
                AudioGameState.NormalCombat,
                isUnderwaterOverride: true);
            Assert.AreEqual(AudioRoutingRules.UnderwaterLowPassCutoffHz, submergedCombat.LowPassCutoffHz);
            Assert.AreEqual(-300, submergedCombat.BgmMb);
            Assert.AreEqual(-400, submergedCombat.SfxMb);
            Assert.AreEqual(-600, submergedCombat.VoiceMb);

            BusDuckingProfile pausedNormal = AudioRoutingRules.ResolveDucking(AudioGameState.Paused, false);
            BusDuckingProfile pausedSubmerged = AudioRoutingRules.ResolveDucking(AudioGameState.Paused, true);
            Assert.AreEqual(pausedNormal, pausedSubmerged);
            Assert.AreEqual(AudioRoutingRules.PausedLowPassCutoffHz, pausedNormal.LowPassCutoffHz);
            Assert.AreEqual(0, pausedNormal.UiMb);
            Assert.AreEqual(-1200, pausedNormal.BgmMb);
            Assert.AreEqual(-1800, pausedNormal.SfxMb);
            Assert.AreEqual(-2000, pausedNormal.AmbientMb);
        }

        [Test]
        public void Evaluate_IsStrictlyDeterministicAcrossRepeatedCalls()
        {
            var ctx = new AudioRoutingContext(
                AudioGameState.Boss,
                "bgm_cave",
                BossScaleTier.DwarfPlanet,
                string.Empty,
                isEnraged: true,
                isUnderwaterOverride: true);

            AudioRoutingDecision first = AudioRoutingRules.Evaluate(ctx);
            AudioRoutingDecision second = AudioRoutingRules.Evaluate(ctx);

            Assert.AreEqual(first, second);
            Assert.AreEqual(first.GetHashCode(), second.GetHashCode());
        }

        [Test]
        public void GetElementSfxSlotId_GeneratesAll30CanonicalElementSlots()
        {
            string[] phases = { "windup", "impact", "sustain" };
            int count = 0;
            foreach (AudioElement element in Enum.GetValues(typeof(AudioElement)))
            {
                string expectedElem = element.ToString().ToLowerInvariant();
                foreach (string phase in phases)
                {
                    string slotId = AudioRoutingRules.GetElementSfxSlotId(element, phase);
                    Assert.AreEqual($"sfx_elem_{expectedElem}_{phase}", slotId);
                    count++;
                }
            }

            Assert.AreEqual(30, count);
            Assert.Throws<ArgumentException>(() => AudioRoutingRules.GetElementSfxSlotId(AudioElement.Fire, "release"));
        }

        [Test]
        public void ClampMillibels_ClampsToValidMixerRange()
        {
            Assert.AreEqual(AudioRoutingRules.MinBusMillibels, AudioRoutingRules.ClampMillibels(-12000));
            Assert.AreEqual(AudioRoutingRules.MaxBusMillibels, AudioRoutingRules.ClampMillibels(500));
            Assert.AreEqual(-450, AudioRoutingRules.ClampMillibels(-450));
        }
    }
}
