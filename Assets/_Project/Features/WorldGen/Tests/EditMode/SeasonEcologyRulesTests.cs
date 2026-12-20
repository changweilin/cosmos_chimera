using Cosmimera.Core.Random;
using NUnit.Framework;

namespace Cosmimera.WorldGen.Tests
{
    public sealed class SeasonEcologyRulesTests
    {
        [Test]
        public void Every_season_and_neutral_profile_has_weather_weights_summing_to_1000_permille()
        {
            Season?[] seasons = { Season.Spring, Season.Summer, Season.Autumn, Season.Winter, null };

            foreach (Season? season in seasons)
            {
                SeasonEcologyProfile profile = SeasonEcologyRules.GetProfile(season);
                Assert.That(profile.Season, Is.EqualTo(season));
                Assert.That(profile.WeatherWeights.TotalWeightPermille, Is.EqualTo(SeasonEcologyRules.PermilleBase));

                int sum = 0;
                for (int w = 0; w < SeasonWeatherWeights.BaseWeatherCount; w++)
                {
                    int weight = profile.WeatherWeights.GetWeightPermille((WeatherKind)w);
                    Assert.That(weight, Is.GreaterThanOrEqualTo(0));
                    sum += weight;
                }

                Assert.That(sum, Is.EqualTo(SeasonEcologyRules.PermilleBase));
                Assert.That(profile.WeatherWeights.GetWeightPermille(WeatherKind.SolarFlare), Is.EqualTo(0));
            }
        }

        [Test]
        public void Seasonal_weather_draw_is_deterministic_for_same_seed_planet_and_day()
        {
            for (int day = 0; day < 30; day++)
            {
                WeatherKind first = SeasonEcologyRules.DrawSeasonalWeather(123456789UL, "verdant_planet", day);
                WeatherKind second = SeasonEcologyRules.DrawSeasonalWeather(123456789UL, "verdant_planet", day);

                Assert.That(first, Is.EqualTo(second));
                Assert.That((int)first, Is.InRange(0, SeasonWeatherWeights.BaseWeatherCount - 1));
            }
        }

        [Test]
        public void Vegetated_planets_use_seasonal_profiles_and_barren_planets_use_neutral_profile()
        {
            SeasonEcologyProfile verdant = SeasonEcologyRules.ResolveForPlanet(42UL, "verdant_planet");
            Assert.That(verdant.Season, Is.EqualTo(Seasons.For(42UL)));

            foreach (string barren in new[] { "lava_planet", "ice_crystal_planet", "metal_planet", null })
            {
                SeasonEcologyProfile profile = SeasonEcologyRules.ResolveForPlanet(42UL, barren);
                Assert.That(profile.Season, Is.Null, barren ?? "null");
                Assert.That(profile.GetSpeciesMultiplierPermille(EcologySpeciesGroup.FloraWood), Is.EqualTo(SeasonEcologyRules.PermilleBase));
                Assert.That(profile.GetGatherableYieldPermille(GatherableCategory.WildBerry), Is.EqualTo(SeasonEcologyRules.PermilleBase));
            }
        }

        [Test]
        public void Seasonal_profiles_reflect_distinct_weather_species_and_gatherable_ecology_biases()
        {
            SeasonEcologyProfile spring = SeasonEcologyRules.GetProfile(Season.Spring);
            SeasonEcologyProfile summer = SeasonEcologyRules.GetProfile(Season.Summer);
            SeasonEcologyProfile autumn = SeasonEcologyRules.GetProfile(Season.Autumn);
            SeasonEcologyProfile winter = SeasonEcologyRules.GetProfile(Season.Winter);

            Assert.That(winter.WeatherWeights.GetWeightPermille(WeatherKind.Heatwave), Is.EqualTo(0));
            Assert.That(winter.WeatherWeights.GetWeightPermille(WeatherKind.Blizzard), Is.GreaterThan(spring.WeatherWeights.GetWeightPermille(WeatherKind.Blizzard)));
            Assert.That(spring.GetSpeciesMultiplierPermille(EcologySpeciesGroup.FloraWood), Is.GreaterThan(winter.GetSpeciesMultiplierPermille(EcologySpeciesGroup.FloraWood)));
            Assert.That(winter.GetSpeciesMultiplierPermille(EcologySpeciesGroup.FrostCryo), Is.GreaterThan(summer.GetSpeciesMultiplierPermille(EcologySpeciesGroup.FrostCryo)));
            Assert.That(summer.GetSpeciesMultiplierPermille(EcologySpeciesGroup.EmberThermal), Is.GreaterThan(winter.GetSpeciesMultiplierPermille(EcologySpeciesGroup.EmberThermal)));
            Assert.That(autumn.GetGatherableYieldPermille(GatherableCategory.MushroomAndFungi), Is.GreaterThan(summer.GetGatherableYieldPermille(GatherableCategory.MushroomAndFungi)));
            Assert.That(winter.GetGatherableYieldPermille(GatherableCategory.MineralAndOre), Is.GreaterThan(winter.GetGatherableYieldPermille(GatherableCategory.WildBerry)));
        }

        [Test]
        public void Seasonal_weather_weights_obey_planet_world_exclusion_table()
        {
            SeasonEcologyProfile spring = SeasonEcologyRules.GetProfile(Season.Spring);
            SeasonEcologyProfile summer = SeasonEcologyRules.GetProfile(Season.Summer);
            SeasonEcologyProfile autumn = SeasonEcologyRules.GetProfile(Season.Autumn);
            SeasonEcologyProfile winter = SeasonEcologyRules.GetProfile(Season.Winter);

            Assert.That(spring.WeatherWeights.GetWeightPermille(WeatherKind.Blizzard), Is.EqualTo(0));
            Assert.That(spring.WeatherWeights.GetWeightPermille(WeatherKind.Heatwave), Is.EqualTo(0));
            Assert.That(summer.WeatherWeights.GetWeightPermille(WeatherKind.Blizzard), Is.EqualTo(0));
            Assert.That(autumn.WeatherWeights.GetWeightPermille(WeatherKind.Heatwave), Is.EqualTo(0));
            Assert.That(winter.WeatherWeights.GetWeightPermille(WeatherKind.Heatwave), Is.EqualTo(0));
            Assert.That(winter.WeatherWeights.GetWeightPermille(WeatherKind.Thunderstorm), Is.EqualTo(0));
        }

        [Test]
        public void Species_spawn_weight_and_gatherable_yield_scaling_are_deterministic_and_non_negative()
        {
            Assert.That(SeasonEcologyRules.ComputeSpeciesSpawnWeight(0, Season.Winter, EcologySpeciesGroup.FloraWood), Is.EqualTo(0));
            Assert.That(SeasonEcologyRules.ComputeSpeciesSpawnWeight(100, Season.Winter, EcologySpeciesGroup.FrostCryo), Is.EqualTo(150));
            Assert.That(SeasonEcologyRules.ComputeSpeciesSpawnWeight(100, Season.Spring, EcologySpeciesGroup.FloraWood), Is.EqualTo(140));

            var rngA = new Pcg32(777UL, SeasonEcologyRules.StreamId);
            var rngB = new Pcg32(777UL, SeasonEcologyRules.StreamId);
            for (int i = 0; i < 40; i++)
            {
                int yieldA = SeasonEcologyRules.ComputeAdjustedYieldCount(3, Season.Spring, GatherableCategory.HerbAndLeaf, ref rngA);
                int yieldB = SeasonEcologyRules.ComputeAdjustedYieldCount(3, Season.Spring, GatherableCategory.HerbAndLeaf, ref rngB);
                Assert.That(yieldA, Is.EqualTo(yieldB));
                Assert.That(yieldA, Is.InRange(4, 5));
            }
        }
    }
}
