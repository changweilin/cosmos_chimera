using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using Cosmimera.WorldGen;
using NUnit.Framework;

namespace Cosmimera.Combat.Tests
{
    public sealed class AdvancedTerrainHazardTests
    {
        [TestCase(false, false, true)]
        [TestCase(true, false, false)]
        [TestCase(false, true, false)]
        public void Ice_traction_survives_exposure_waivers(bool immune, bool guided, bool exposed)
        {
            var utilities = immune ? new[] { FieldUtility.ImmuneIceCap } : Array.Empty<FieldUtility>();
            Assert.That(AdvancedTerrainHazardRules.TryResolveActiveHazard("ice_cap", utilities, guided,
                out _, out bool slippery), Is.EqualTo(exposed));
            Assert.That(slippery, Is.True);
            Assert.That(AdvancedTerrainHazardRules.TryResolveActiveHazard("grassland", utilities, guided,
                out _, out slippery), Is.False);
            Assert.That(slippery, Is.False);
        }

        [Test]
        public void All_ten_advanced_terrains_and_aliases_resolve_to_matching_immunity_and_hazard()
        {
            foreach (AdvancedTerrainSpec spec in AdvancedTerrains.All)
            {
                Assert.IsTrue(AdvancedTerrainHazardRules.TryGetSpec(spec.Id, out AdvancedTerrainHazardSpec h),
                    $"missing hazard spec for {spec.Id}");
                Assert.AreEqual(spec.Id, h.TerrainId);
                Assert.AreEqual(spec.Element, h.Element);
                Assert.AreEqual(spec.Immunity, h.ImmunityUtility);

                // Without immunity and without trial waiver -> hazard applies.
                Assert.IsTrue(AdvancedTerrainHazardRules.TryResolveActiveHazard(spec.Id, Array.Empty<FieldUtility>(), false, out AdvancedTerrainHazardSpec active));
                Assert.AreEqual(spec.Id, active.TerrainId);

                // With matching immunity -> hazard negated.
                Assert.IsFalse(AdvancedTerrainHazardRules.TryResolveActiveHazard(spec.Id, new[] { spec.Immunity }, false, out _));

                // With trial waiver -> hazard negated.
                Assert.IsFalse(AdvancedTerrainHazardRules.TryResolveActiveHazard(spec.Id, Array.Empty<FieldUtility>(), true, out _));

                foreach (string alias in spec.Aliases)
                {
                    Assert.IsTrue(AdvancedTerrainHazardRules.TryResolveActiveHazard(alias, Array.Empty<FieldUtility>(), false, out AdvancedTerrainHazardSpec aliasActive));
                    Assert.AreEqual(spec.Id, aliasActive.TerrainId);
                    Assert.IsFalse(AdvancedTerrainHazardRules.TryResolveActiveHazard(alias, new[] { spec.Immunity }, false, out _));
                }
            }
        }

        [Test]
        public void Mismatched_immunity_does_not_protect_and_general_terrains_have_no_hazard()
        {
            var onlyVolcano = new HashSet<FieldUtility> { FieldUtility.ImmuneVolcano };
            Assert.IsTrue(AdvancedTerrainHazardRules.TryResolveActiveHazard("ice_cap", onlyVolcano, false, out AdvancedTerrainHazardSpec iceHazard));
            Assert.AreEqual(Ailment.Frostbite, iceHazard.PrimaryAilment);
            Assert.IsTrue(iceHazard.SlipperyGround);

            Assert.IsFalse(AdvancedTerrainHazardRules.TryResolveActiveHazard("grassland", Array.Empty<FieldUtility>(), false, out _));
            Assert.IsFalse(AdvancedTerrainHazardRules.TryResolveActiveHazard(null, Array.Empty<FieldUtility>(), false, out _));
            Assert.Throws<ContractException>(() =>
                AdvancedTerrainHazardRules.TryResolveActiveHazard("volcano", null, false, out _));
        }

        [Test]
        public void WeatherWard_halves_weather_roll_cooldown_penalty_on_PlayerVitals()
        {
            var vitalsNoWard = new PlayerVitals(new PlayerVitalsConfig(100, 600, 400, 1000));
            WeatherProfile blizzard = WeatherProfiles.For(WeatherKind.Blizzard);
            Assert.Greater(blizzard.PlayerRollCooldownMultiplier, 1f);

            int unwardedMs = (int)System.Math.Ceiling(1000 * blizzard.PlayerRollCooldownMultiplier);
            int wardedMs = (int)System.Math.Ceiling(1000 * (1d + (blizzard.PlayerRollCooldownMultiplier - 1d) * 0.5d));
            Assert.Less(wardedMs, unwardedMs);

            Assert.AreEqual(RollResult.Ok, vitalsNoWard.TryRoll(0, blizzard, 0, hasWeatherWard: false));
            Assert.AreEqual(RollResult.OnCooldown, vitalsNoWard.TryRoll(wardedMs, blizzard, 0, hasWeatherWard: false));
            Assert.AreEqual(RollResult.Ok, vitalsNoWard.TryRoll(unwardedMs, blizzard, 0, hasWeatherWard: false));

            var vitalsWarded = new PlayerVitals(new PlayerVitalsConfig(100, 600, 400, 1000));
            Assert.AreEqual(RollResult.Ok, vitalsWarded.TryRoll(0, blizzard, 0, hasWeatherWard: true));
            Assert.AreEqual(RollResult.OnCooldown, vitalsWarded.TryRoll(wardedMs - 1, blizzard, 0, hasWeatherWard: true));
            Assert.AreEqual(RollResult.Ok, vitalsWarded.TryRoll(wardedMs, blizzard, 0, hasWeatherWard: true));
        }
    }
}
