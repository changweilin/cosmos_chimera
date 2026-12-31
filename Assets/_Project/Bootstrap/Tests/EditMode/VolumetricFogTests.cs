using Cosmimera.Bootstrap.Demo;
using Cosmimera.Core.Contracts;
using Cosmimera.WorldGen;
using NUnit.Framework;
using UnityEngine;

namespace Cosmimera.Bootstrap.Tests
{
    // P1-14 (vision.md#美術投資 第 4 項): quality tiers for the Deck floor, and the weather → fog medium mapping.
    public sealed class VolumetricFogTests
    {
        [Test]
        public void Crystal_dust_retains_near_ground_contrast_at_full_strength()
        {
            FogMedium dust = FogMedium.FromStrengths(0f, 0f, 0f, 0f, 0f, WeatherKind.CrystalDust, 1f);
            float transmission = Mathf.Exp(-10f * (dust.DensityPerM - FogMedium.Clear.DensityPerM));
            Assert.That(transmission, Is.InRange(0.9f, 0.999f));
        }

        [Test]
        public void Off_tier_draws_no_shafts()
        {
            VolumetricQuality q = VolumetricQuality.For(VolumetricTier.Off);
            Assert.That(q.Shafts, Is.False);
            Assert.That(q.Steps, Is.Zero);
            Assert.That(q.MaxDistanceM, Is.Zero);
        }

        [Test]
        public void Deck_tier_costs_at_most_an_eighth_of_pc_and_stops_at_its_shadow_distance()
        {
            VolumetricQuality deck = VolumetricQuality.For(VolumetricTier.Deck);
            VolumetricQuality pc = VolumetricQuality.For(VolumetricTier.Pc);
            float deckSamples = deck.Steps / (float)(deck.Downsample * deck.Downsample);
            float pcSamples = pc.Steps / (float)(pc.Downsample * pc.Downsample);
            Assert.That(deck.Shafts && pc.Shafts, Is.True);
            Assert.That(deckSamples, Is.LessThanOrEqualTo(pcSamples / 8f));
            Assert.That(deck.MaxDistanceM, Is.EqualTo(60f), "ProjectBaseline DeckShadowDistance");
            Assert.That(pc.MaxDistanceM, Is.EqualTo(150f), "ProjectBaseline PcShadowDistance");
            Assert.That(pc.Steps, Is.InRange(1, 32), "VolumetricShafts.shader COSMI_MAX_SHAFT_STEPS");
            Assert.That(deck.Steps, Is.InRange(1, 32));
        }

        [Test]
        public void Undefined_tier_is_rejected()
        {
            Assert.Throws<ContractException>(() => VolumetricQuality.For((VolumetricTier)99));
        }

        [TestCase("PC", VolumetricTier.Pc)]
        [TestCase("SteamDeck", VolumetricTier.Deck)]
        [TestCase("Ultra", VolumetricTier.Deck)]
        [TestCase(null, VolumetricTier.Deck)]
        public void Quality_level_picks_the_tier(string level, VolumetricTier expected)
        {
            Assert.That(VolumetricQuality.TierForQualityLevel(level), Is.EqualTo(expected));
        }

        [Test]
        public void No_weather_is_clear_air()
        {
            FogMedium m = FogMedium.FromStrengths(0f, 0f, 0f, 0f, 0f, WeatherKind.Clear, 0f);
            FogMedium clear = FogMedium.Clear;
            Assert.That(m.DensityPerM, Is.EqualTo(clear.DensityPerM).Within(1e-7f));
            Assert.That(m.ScaleHeightM, Is.EqualTo(clear.ScaleHeightM).Within(1e-4f));
            Assert.That(m.TintWeight, Is.Zero);
            Assert.That(m.SkyVeil, Is.Zero);
            Assert.That(m.ShaftStrength, Is.EqualTo(1f));
        }

        [Test]
        public void Every_weather_thickens_the_air()
        {
            float clear = FogMedium.Clear.DensityPerM;
            for (int i = 0; i < 5; i++)
            {
                float[] s = new float[5];
                s[i] = 1f;
                FogMedium m = FogMedium.FromStrengths(s[0], s[1], s[2], s[3], s[4], WeatherKind.Clear, 0f);
                Assert.That(m.DensityPerM, Is.GreaterThan(clear), $"dimension {i}");
                Assert.That(m.ScaleHeightM, Is.GreaterThan(0f));
                Assert.That(m.Anisotropy, Is.InRange(0f, 0.9f));
                Assert.That(m.SkyVeil, Is.InRange(0f, 1f));
            }

            Assert.That(FogMedium.FromStrengths(1f, 0f, 0f, 0f, 0f, WeatherKind.Clear, 0f).DensityPerM,
                Is.GreaterThan(FogMedium.FromStrengths(0.5f, 0f, 0f, 0f, 0f, WeatherKind.Clear, 0f).DensityPerM));
        }

        [Test]
        public void Fog_lies_low_and_keeps_the_sky_colour_while_sand_stands_tall_and_tints()
        {
            FogMedium fog = FogMedium.FromStrengths(1f, 0f, 0f, 0f, 0f, WeatherKind.Clear, 0f);
            FogMedium sand = FogMedium.FromStrengths(0f, 0f, 0f, 1f, 0f, WeatherKind.Clear, 0f);
            Assert.That(fog.ScaleHeightM, Is.LessThan(FogMedium.Clear.ScaleHeightM));
            Assert.That(fog.TintWeight, Is.Zero);
            Assert.That(fog.SkyVeil, Is.Zero);
            Assert.That(sand.ScaleHeightM, Is.GreaterThan(fog.ScaleHeightM));
            Assert.That(sand.TintWeight, Is.GreaterThan(0.9f));
            Assert.That(sand.SkyVeil, Is.GreaterThan(0.5f));
            Assert.That(sand.Tint.r, Is.GreaterThan(sand.Tint.b), "ochre");
        }

        [TestCase(WeatherKind.SporeHaze)]
        [TestCase(WeatherKind.SaltSpray)]
        [TestCase(WeatherKind.RadDust)]
        [TestCase(WeatherKind.CrystalDust)]
        [TestCase(WeatherKind.DiamondDust)]
        [TestCase(WeatherKind.Miasma)]
        public void Airborne_exotics_tint_the_medium(WeatherKind exotic)
        {
            FogMedium m = FogMedium.FromStrengths(0f, 0f, 0f, 0f, 0f, exotic, 1f);
            Assert.That(m.DensityPerM, Is.GreaterThan(FogMedium.Clear.DensityPerM));
            Assert.That(m.TintWeight, Is.GreaterThan(0.5f));
        }

        [Test]
        public void An_exotic_at_zero_strength_changes_nothing()
        {
            FogMedium m = FogMedium.FromStrengths(0f, 0f, 0f, 0f, 0f, WeatherKind.Miasma, 0f);
            Assert.That(m.DensityPerM, Is.EqualTo(FogMedium.Clear.DensityPerM).Within(1e-7f));
        }

        [TestCase(-0.1f)]
        [TestCase(1.1f)]
        [TestCase(float.NaN)]
        public void Strengths_outside_0_1_are_rejected(float bad)
        {
            Assert.Throws<ContractException>(() => FogMedium.FromStrengths(bad, 0f, 0f, 0f, 0f, WeatherKind.Clear, 0f));
            Assert.Throws<ContractException>(() => FogMedium.FromStrengths(0f, 0f, 0f, 0f, 0f, WeatherKind.Fog, bad));
        }

        [Test]
        public void Indoors_has_no_medium()
        {
            Assert.That(FogMedium.None.DensityPerM, Is.Zero);
            Assert.That(FogMedium.None.ShaftStrength, Is.Zero);
        }

        [Test]
        public void Clear_air_leaves_the_horizon_alone_and_a_sandstorm_veils_it()
        {
            var horizon = new Color(0.55f, 0.75f, 0.95f, 1f);
            Color clear = VolumetricAtmosphere.VeiledHorizon(FogMedium.Clear, horizon);
            Assert.That(clear, Is.EqualTo(horizon));
            Color sand = VolumetricAtmosphere.VeiledHorizon(FogMedium.FromStrengths(0f, 0f, 0f, 1f, 0f, WeatherKind.Clear, 0f), horizon);
            Assert.That(sand.r - sand.b, Is.GreaterThan(horizon.r - horizon.b), "pulled toward ochre");
            Assert.That(sand.a, Is.EqualTo(1f));
        }
    }
}
