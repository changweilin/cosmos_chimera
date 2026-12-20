using Cosmimera.Core.Contracts;
using Cosmimera.Planet;
using Cosmimera.WorldGen;
using NUnit.Framework;
using Unity.Mathematics;

namespace Cosmimera.WorldGen.Tests
{
    public sealed class SeaIcebergPlannerTests
    {
        private static readonly PlanetConfig Planet640 = new PlanetConfig(640f, float3.zero);
        private static readonly PlanetConfig Planet1280 = new PlanetConfig(1280f, float3.zero);

        [Test]
        public void Plan_is_deterministic_for_identical_inputs()
        {
            SeaIcebergLayout a = SeaIcebergPlanner.Plan(Planet640, 20261220UL, "ice_crystal_planet", _ => 14f, (_, _) => false);
            SeaIcebergLayout b = SeaIcebergPlanner.Plan(Planet640, 20261220UL, "ice_crystal_planet", _ => 14f, (_, _) => false);

            Assert.That(a.Icebergs.Count, Is.GreaterThan(0));
            Assert.That(a.Hash, Is.EqualTo(b.Hash));
            Assert.That(a.Icebergs.Count, Is.EqualTo(b.Icebergs.Count));
            for (int i = 0; i < a.Icebergs.Count; i++)
            {
                Assert.That(a.Icebergs[i].Id, Is.EqualTo(i));
                Assert.That(a.Icebergs[i].Center, Is.EqualTo(b.Icebergs[i].Center));
                Assert.That(a.Icebergs[i].RadiusM, Is.EqualTo(b.Icebergs[i].RadiusM));
                Assert.That(a.Icebergs[i].CrownHeightM, Is.EqualTo(b.Icebergs[i].CrownHeightM));
                Assert.That(a.Icebergs[i].KeelDepthM, Is.EqualTo(b.Icebergs[i].KeelDepthM));
                Assert.That(a.Icebergs[i].YawRad, Is.EqualTo(b.Icebergs[i].YawRad));
                Assert.That(a.Icebergs[i].Variant, Is.EqualTo(b.Icebergs[i].Variant));
            }
        }

        [Test]
        public void Non_ice_ocean_planets_restrict_icebergs_to_polar_belts()
        {
            foreach (string planetType in new[] { "verdant_planet", "ocean_planet" })
            {
                SeaIcebergLayout layout = SeaIcebergPlanner.Plan(Planet1280, 77UL, planetType, _ => 18f, (_, _) => false);
                Assert.That(layout.Icebergs.Count, Is.GreaterThan(0), planetType);
                for (int i = 0; i < layout.Icebergs.Count; i++)
                {
                    Assert.That(
                        math.abs(layout.Icebergs[i].Center.y),
                        Is.GreaterThan(TemplatePlanner.ColdBandY),
                        $"{planetType} iceberg {i} escaped polar belt");
                }
            }
        }

        [Test]
        public void Ice_crystal_planet_allows_icebergs_across_all_latitudes()
        {
            SeaIcebergLayout layout = SeaIcebergPlanner.Plan(Planet1280, 99UL, "ice_crystal_planet", _ => 16f, (_, _) => false);
            Assert.That(layout.Icebergs.Count, Is.GreaterThan(10));
            bool foundNonPolar = false;
            for (int i = 0; i < layout.Icebergs.Count; i++)
            {
                if (math.abs(layout.Icebergs[i].Center.y) <= TemplatePlanner.ColdBandY)
                {
                    foundNonPolar = true;
                    break;
                }
            }

            Assert.That(foundNonPolar, Is.True, "ice_crystal_planet should place icebergs outside polar belts");
        }

        [TestCase("lava_planet")]
        [TestCase("cradle_planet")]
        public void Excluded_planet_types_return_empty_layout(string planetType)
        {
            SeaIcebergLayout layout = SeaIcebergPlanner.Plan(Planet640, 1UL, planetType, _ => 20f, (_, _) => false);
            Assert.That(layout.Icebergs.Count, Is.EqualTo(0));
            Assert.That(layout, Is.SameAs(SeaIcebergLayout.Empty));
        }

        [Test]
        public void Icebergs_respect_min_depth_blocked_zones_and_non_overlap_gap()
        {
            float3 blockedCenter = new float3(0f, 1f, 0f);
            SeaIcebergLayout layout = SeaIcebergPlanner.Plan(
                Planet640,
                555UL,
                "ice_crystal_planet",
                d => d.x >= 0f ? 12f : SeaIcebergPlanner.MinDepthM - 0.1f,
                (d, r) => math.acos(math.clamp(math.dot(d, blockedCenter), -1f, 1f)) * Planet640.Radius < 40f + r);

            Assert.That(layout.Icebergs.Count, Is.GreaterThan(0));
            for (int i = 0; i < layout.Icebergs.Count; i++)
            {
                SeaIceberg a = layout.Icebergs[i];
                Assert.That(a.Center.x, Is.GreaterThanOrEqualTo(0f), "shallow half must stay empty");
                float distBlocked = math.acos(math.clamp(math.dot(a.Center, blockedCenter), -1f, 1f)) * Planet640.Radius;
                Assert.That(distBlocked, Is.GreaterThanOrEqualTo(40f + a.RadiusM + 6f - 0.01f));
                Assert.That(a.KeelDepthM, Is.GreaterThanOrEqualTo(1.5f));
                Assert.That(a.KeelDepthM, Is.LessThanOrEqualTo(12f * 0.75f + 0.01f));
                Assert.That(a.Variant, Is.InRange(0, SeaIcebergPlanner.VariantCount - 1));

                for (int j = i + 1; j < layout.Icebergs.Count; j++)
                {
                    SeaIceberg b = layout.Icebergs[j];
                    float distM = math.acos(math.clamp(math.dot(a.Center, b.Center), -1f, 1f)) * Planet640.Radius;
                    Assert.That(distM, Is.GreaterThanOrEqualTo(a.RadiusM + b.RadiusM + SeaIcebergPlanner.FeatureGapM - 0.01f));
                }
            }
        }

        [Test]
        public void Overlaps_matches_great_circle_radius_boundary()
        {
            float3 north = new float3(0f, 1f, 0f);
            var ib = new SeaIceberg(0, north, 5f, 4f, 5f, 0f, 0);
            var layout = new SeaIcebergLayout(new[] { ib }, 1UL);

            Assert.That(layout.Overlaps(north, 640f), Is.True);
            float insideAngle = 4.9f / 640f;
            float outsideAngle = 5.2f / 640f;
            float3 inside = math.normalize(new float3(math.sin(insideAngle), math.cos(insideAngle), 0f));
            float3 outside = math.normalize(new float3(math.sin(outsideAngle), math.cos(outsideAngle), 0f));

            Assert.That(layout.Overlaps(inside, 640f), Is.True);
            Assert.That(layout.Overlaps(outside, 640f), Is.False);
            Assert.That(layout.Overlaps(outside, 640f, 1f), Is.True);
        }

        [Test]
        public void Contract_preconditions_reject_invalid_arguments()
        {
            float3 up = new float3(0f, 1f, 0f);
            Assert.Throws<ContractException>(() => new SeaIceberg(-1, up, 5f, 3f, 4f, 0f, 0));
            Assert.Throws<ContractException>(() => new SeaIceberg(0, new float3(0f, 2f, 0f), 5f, 3f, 4f, 0f, 0));
            Assert.Throws<ContractException>(() => new SeaIceberg(0, up, 0f, 3f, 4f, 0f, 0));
            Assert.Throws<ContractException>(() => new SeaIceberg(0, up, 5f, 0f, 4f, 0f, 0));
            Assert.Throws<ContractException>(() => new SeaIceberg(0, up, 5f, 3f, -1f, 0f, 0));
            Assert.Throws<ContractException>(() => new SeaIceberg(0, up, 5f, 3f, 4f, float.NaN, 0));
            Assert.Throws<ContractException>(() => new SeaIceberg(0, up, 5f, 3f, 4f, 0f, -1));

            Assert.Throws<ContractException>(() => new SeaIcebergLayout(null, 0UL));
            Assert.Throws<ContractException>(() => SeaIcebergLayout.Empty.Overlaps(new float3(0f, 5f, 0f), 640f));
            Assert.Throws<ContractException>(() => SeaIcebergLayout.Empty.Overlaps(up, 0f));
            Assert.Throws<ContractException>(() => SeaIcebergLayout.Empty.Overlaps(up, 640f, -0.5f));

            Assert.Throws<ContractException>(() => SeaIcebergPlanner.Plan(default, 1UL, "ocean_planet", _ => 10f, (_, _) => false));
            Assert.Throws<ContractException>(() => SeaIcebergPlanner.Plan(Planet640, 1UL, "ocean_planet", null, (_, _) => false));
            Assert.Throws<ContractException>(() => SeaIcebergPlanner.Plan(Planet640, 1UL, "ocean_planet", _ => 10f, null));
        }
    }
}
