using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using NUnit.Framework;
using Unity.Mathematics;

namespace Cosmimera.WorldGen.Tests
{
    // REQ: docs/design/planet-world.md#星球類型, docs/roadmap/phase-3.md (P3-04).
    public sealed class PlanetBiomeTests
    {
        private static readonly float3 Equator = new float3(1f, 0f, 0f);
        private static readonly float3 MidLat = math.normalize(new float3(1f, 0.5f, 0f));
        private static readonly float3 Pole = new float3(0f, 1f, 0f);

        [Test]
        public void Climate_catalog_covers_six_core_and_ten_total_planet_types()
        {
            Assert.That(PlanetBiome.CorePlanetTypeIds.Count, Is.EqualTo(6));
            Assert.That(PlanetBiome.AllPlanetTypeIds.Count, Is.EqualTo(10));

            var unique = new HashSet<string>(StringComparer.Ordinal);
            foreach (string id in PlanetBiome.AllPlanetTypeIds)
            {
                Assert.That(unique.Add(id), Is.True, id);
                PlanetBiomeClimate c = PlanetBiome.ClimateFor(id);
                Assert.That(c.PlanetTypeId, Is.EqualTo(id));
                Assert.That(c.BaseTemperature, Is.InRange(0f, 1f), id);
                Assert.That(c.BaseMoisture, Is.InRange(0f, 1f), id);
                Assert.That(c.SnowLine, Is.GreaterThan(0f), id);
                Assert.That(c.PolarLat, Is.GreaterThan(0f).And.LessThanOrEqualTo(1f), id);
                Assert.That(c.MoistureBias, Is.InRange(-1f, 1f), id);
            }

            Assert.That(PlanetBiome.ClimateFor(null).PlanetTypeId, Is.EqualTo("verdant_planet"));
            Assert.That(PlanetBiome.ClimateFor("unknown_planet").PlanetTypeId, Is.EqualTo("verdant_planet"));
        }

        [Test]
        public void Classify_responds_to_latitude_elevation_moisture_and_planet_type()
        {
            BiomeSample tropWet = PlanetBiome.Classify(Equator, 0.2f, 0.72f, "verdant_planet");
            BiomeSample tempWet = PlanetBiome.Classify(MidLat, 0.2f, 0.72f, "verdant_planet");
            BiomeSample dryLow = PlanetBiome.Classify(Equator, 0.2f, 0.15f, "verdant_planet");
            BiomeSample alpine = PlanetBiome.Classify(Equator, 0.90f, 0.65f, "verdant_planet");
            BiomeSample polar = PlanetBiome.Classify(Pole, 0.2f, 0.50f, "verdant_planet");
            BiomeSample sea = PlanetBiome.Classify(Equator, -0.2f, 0.50f, "verdant_planet");

            Assert.That(tropWet.Zone, Is.EqualTo(BiomeZone.TropicalForest));
            Assert.That(tempWet.Zone, Is.EqualTo(BiomeZone.TemperateForest));
            Assert.That(dryLow.Zone, Is.EqualTo(BiomeZone.Desert));
            Assert.That(alpine.Zone, Is.EqualTo(BiomeZone.AlpineSnow));
            Assert.That(polar.Zone, Is.EqualTo(BiomeZone.Tundra));
            Assert.That(sea.Zone, Is.EqualTo(BiomeZone.Ocean));

            Assert.That(PlanetBiome.Classify(Equator, -0.2f, 0.1f, "lava_planet").Zone, Is.EqualTo(BiomeZone.MoltenSea));
            Assert.That(PlanetBiome.Classify(Equator, 0.2f, 0.1f, "lava_planet").Zone, Is.EqualTo(BiomeZone.VolcanicWaste));
            Assert.That(PlanetBiome.Classify(Equator, -0.2f, 0.5f, "ice_crystal_planet").Zone, Is.EqualTo(BiomeZone.FrozenSea));
            Assert.That(PlanetBiome.Classify(Equator, 0.2f, 0.5f, "ice_crystal_planet").Zone, Is.EqualTo(BiomeZone.Tundra));
            Assert.That(PlanetBiome.Classify(Equator, 0.5f, 0.5f, "ice_crystal_planet").Zone, Is.EqualTo(BiomeZone.Glacier));
            Assert.That(PlanetBiome.Classify(Equator, 0.55f, 0.6f, "storm_planet").Zone, Is.EqualTo(BiomeZone.StormHighland));
            Assert.That(PlanetBiome.Classify(Equator, 0.5f, 0.4f, "mineral_planet").Zone, Is.EqualTo(BiomeZone.CrystalCanyon));
            Assert.That(PlanetBiome.Classify(Equator, 0.2f, 0.5f, "twilight_planet").Zone, Is.EqualTo(BiomeZone.TwilightGrove));
            Assert.That(PlanetBiome.Classify(Equator, 0.2f, 0.6f, "ocean_planet").Zone, Is.EqualTo(BiomeZone.CoralArchipelago));
            Assert.That(PlanetBiome.Classify(Equator, 0.2f, 0.9f, "ocean_planet").Zone, Is.EqualTo(BiomeZone.Swamp));
            Assert.That(PlanetBiome.Classify(Equator, 0.2f, 0.5f, "gale_planet").Zone, Is.EqualTo(BiomeZone.WindSteppe));
            Assert.That(PlanetBiome.Classify(Equator, 0.2f, 0.2f, "gale_planet").Zone, Is.EqualTo(BiomeZone.Desert));
            Assert.That(PlanetBiome.Classify(Equator, 0.2f, 0.6f, "radiant_planet").Zone, Is.EqualTo(BiomeZone.SunlitMeadow));
            Assert.That(PlanetBiome.Classify(Equator, 0.2f, 0.3f, "radiant_planet").Zone, Is.EqualTo(BiomeZone.Savanna));
            Assert.That(PlanetBiome.Classify(Equator, 0.2f, 0.3f, "metal_planet").Zone, Is.EqualTo(BiomeZone.AlloyCrag));
        }

        [Test]
        public void SampleMoisture_and_Evaluate_are_deterministic_and_within_bounds()
        {
            float m1 = PlanetBiome.SampleMoisture(42UL, MidLat, "verdant_planet");
            float m2 = PlanetBiome.SampleMoisture(42UL, MidLat, "verdant_planet");
            float mDiffSeed = PlanetBiome.SampleMoisture(99UL, MidLat, "verdant_planet");
            float mArid = PlanetBiome.SampleMoisture(42UL, MidLat, "lava_planet");
            float mHumid = PlanetBiome.SampleMoisture(42UL, MidLat, "storm_planet");

            Assert.That(m1, Is.EqualTo(m2));
            Assert.That(m1, Is.InRange(0f, 1f));
            Assert.That(mDiffSeed, Is.Not.EqualTo(m1));
            Assert.That(mHumid, Is.GreaterThan(mArid));

            BiomeSample eval = PlanetBiome.Evaluate(42UL, MidLat, 0.25f, "verdant_planet");
            BiomeSample manual = PlanetBiome.Classify(MidLat, 0.25f, m1, "verdant_planet");
            Assert.That(eval.Zone, Is.EqualTo(manual.Zone));
            Assert.That(eval.Moisture, Is.EqualTo(manual.Moisture));
            Assert.That(eval.Temperature, Is.EqualTo(manual.Temperature));
            Assert.That(eval.TerrainProfileId, Is.EqualTo(manual.TerrainProfileId));
        }

        [Test]
        public void Preconditions_reject_invalid_inputs()
        {
            Assert.Throws<ContractException>(() => PlanetBiome.SampleMoisture(1UL, float3.zero, "verdant_planet"));
            Assert.Throws<ContractException>(() => PlanetBiome.SampleMoisture(1UL, new float3(float.NaN, 1f, 0f), "verdant_planet"));
            Assert.Throws<ContractException>(() => PlanetBiome.Classify(float3.zero, 0.2f, 0.5f, "verdant_planet"));
            Assert.Throws<ContractException>(() => PlanetBiome.Classify(Equator, float.NaN, 0.5f, "verdant_planet"));
            Assert.Throws<ContractException>(() => PlanetBiome.Classify(Equator, float.PositiveInfinity, 0.5f, "verdant_planet"));
            Assert.Throws<ContractException>(() => PlanetBiome.Classify(Equator, 0.2f, -0.01f, "verdant_planet"));
            Assert.Throws<ContractException>(() => PlanetBiome.Classify(Equator, 0.2f, 1.01f, "verdant_planet"));
            Assert.Throws<ContractException>(() => PlanetBiome.Classify(Equator, 0.2f, float.NaN, "verdant_planet"));
        }

        [Test]
        public void Ten_planet_types_have_distinct_biome_distributions_and_valid_non_dungeon_profiles()
        {
            const int samples = 128;
            const float golden = 2.399963229728653f;
            var signatures = new List<string>(PlanetBiome.AllPlanetTypeIds.Count);

            foreach (string id in PlanetBiome.AllPlanetTypeIds)
            {
                var counts = new SortedDictionary<BiomeZone, int>();
                for (int i = 0; i < samples; i++)
                {
                    float y = 1f - (i / (float)(samples - 1)) * 2f;
                    float r = math.sqrt(math.max(0f, 1f - y * y));
                    float theta = golden * i;
                    float3 dir = new float3(math.cos(theta) * r, y, math.sin(theta) * r);
                    float elev = ((i % 7) - 1) * 0.16f; // spans sea (-0.16), shore (0.0), lowland, highland, alpine (0.80)

                    BiomeSample s = PlanetBiome.Evaluate(1234UL, dir, elev, id);
                    Assert.That(s.Latitude, Is.InRange(0f, 1f), id);
                    Assert.That(s.Temperature, Is.InRange(0f, 1f), id);
                    Assert.That(s.Moisture, Is.InRange(0f, 1f), id);
                    Assert.That(string.IsNullOrEmpty(s.TerrainProfileId), Is.False, id);
                    Assert.That(TerrainProfiles.IsAdvancedDungeon(s.TerrainProfileId), Is.False, $"{id} -> {s.TerrainProfileId}");

                    counts.TryGetValue(s.Zone, out int cur);
                    counts[s.Zone] = cur + 1;
                }

                string sig = string.Join(",", counts);
                Assert.That(signatures, Does.Not.Contain(sig), $"planet {id} collided with another planet biome distribution");
                signatures.Add(sig);
            }
        }
    }
}
