using NUnit.Framework;

namespace Cosmimera.WorldGen.Tests
{
    public sealed class SeasonTests
    {
        [Test]
        public void The_same_seed_always_gives_the_same_defined_season()
        {
            for (ulong seed = 0; seed < 500; seed++)
            {
                Season a = Seasons.For(seed);
                Assert.That(a, Is.EqualTo(Seasons.For(seed)));
                Assert.That((int)a, Is.InRange(0, Seasons.Count - 1));
            }

            Assert.That((int)Seasons.For(ulong.MaxValue), Is.InRange(0, Seasons.Count - 1));
        }

        [Test]
        public void Every_season_occurs_about_equally_often_over_seeds()
        {
            const int Seeds = 4000;
            var counts = new int[Seasons.Count];
            for (ulong seed = 1; seed <= Seeds; seed++)
            {
                counts[(int)Seasons.For(seed)]++;
            }

            // Invariant, not a balance pin: an equal draw puts each season near 25 %; 20–30 % is > 7 σ wide.
            foreach (int n in counts)
            {
                Assert.That(n, Is.InRange(Seeds / 5, Seeds * 3 / 10));
            }
        }

        // REQ: planet-world.md#季節、#十星球 — only planets with vegetation draw a season.
        [Test]
        public void Vegetated_planet_types_have_seasons_and_barren_ones_do_not()
        {
            foreach (string id in new[]
                     {
                         "verdant_planet", "storm_planet", "twilight_planet", "mineral_planet", "ocean_planet", "gale_planet",
                         "radiant_planet",
                     })
            {
                Assert.That(Seasons.ForPlanet(7, id), Is.EqualTo(Seasons.For(7)), id);
            }

            foreach (string id in new[] { "lava_planet", "ice_crystal_planet", "metal_planet", null })
            {
                Assert.That(Seasons.ForPlanet(7, id), Is.Null, id ?? "null");
            }
        }

        // REQ: planet-world.md#十星球 — the four newer planet types have their own home terrain and weather base.
        [Test]
        public void Newer_planet_types_have_their_own_home_terrain_and_weather_base()
        {
            Assert.That(TerrainProfiles.ForPlanetType("ocean_planet").Id, Is.EqualTo("archipelago"));
            Assert.That(TerrainProfiles.ForPlanetType("gale_planet").Id, Is.EqualTo("desert"));
            Assert.That(TerrainProfiles.ForPlanetType("radiant_planet").Id, Is.EqualTo("eternal_day"));
            Assert.That(TerrainProfiles.ForPlanetType("metal_planet").Id, Is.EqualTo("mountain"));
            int[] other = WeatherTables.PlanetBase("unknown_planet");
            var seen = new System.Collections.Generic.HashSet<string>();
            foreach (string id in new[]
                     {
                         "verdant_planet", "lava_planet", "ice_crystal_planet", "storm_planet", "mineral_planet",
                         "twilight_planet", "ocean_planet", "gale_planet", "radiant_planet", "metal_planet",
                     })
            {
                int[] b = WeatherTables.PlanetBase(id);
                Assert.That(b, Is.Not.SameAs(other), id);
                Assert.That(b.Length, Is.EqualTo(WeatherTables.BaseCount), id);
                Assert.That(b, Has.All.InRange(0, 100), id);
                Assert.That(seen.Add(string.Join(",", b)), Is.True, id + " shares a base with another planet");
            }
        }

        [Test]
        public void Season_values_are_stable()
        {
            // Peers and saved runs compare the numeric value.
            Assert.That((int)Season.Spring, Is.EqualTo(0));
            Assert.That((int)Season.Summer, Is.EqualTo(1));
            Assert.That((int)Season.Autumn, Is.EqualTo(2));
            Assert.That((int)Season.Winter, Is.EqualTo(3));
            Assert.That(Seasons.Count, Is.EqualTo(4));
        }
    }
}
