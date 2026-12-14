using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Planet;
using NUnit.Framework;
using Unity.Mathematics;

namespace Cosmimera.WorldGen.Tests
{
    public sealed class GeothermalPlannerTests
    {
        private static readonly float3 Landing = new float3(0f, 1f, 0f);

        [Test]
        public void Plan_is_deterministic_for_same_seed_and_changes_for_different_seed()
        {
            var planet = new PlanetConfig(640f, float3.zero);

            GeothermalLayout a1 = GeothermalPlanner.Plan(planet, 101UL, Landing, true, _ => false, (_, __) => false, _ => true, _ => 0);
            GeothermalLayout a2 = GeothermalPlanner.Plan(planet, 101UL, Landing, true, _ => false, (_, __) => false, _ => true, _ => 0);
            GeothermalLayout b = GeothermalPlanner.Plan(planet, 202UL, Landing, true, _ => false, (_, __) => false, _ => true, _ => 0);

            Assert.That(a1.Features.Count, Is.GreaterThanOrEqualTo(14));
            Assert.That(a1.Hash, Is.EqualTo(a2.Hash));
            Assert.That(a1.Features.Count, Is.EqualTo(a2.Features.Count));
            for (int i = 0; i < a1.Features.Count; i++)
            {
                Assert.That(a1.Features[i].Kind, Is.EqualTo(a2.Features[i].Kind));
                Assert.That(a1.Features[i].PhaseOffsetMs, Is.EqualTo(a2.Features[i].PhaseOffsetMs));
                Assert.That(math.distance(a1.Features[i].Center, a2.Features[i].Center), Is.LessThan(1e-6f));
            }

            Assert.That(a1.Hash, Is.Not.EqualTo(b.Hash));
        }

        [Test]
        public void Lava_planet_places_all_seven_kinds_and_respects_exclusions()
        {
            var planet = new PlanetConfig(640f, float3.zero);
            float3 seaHemisphere = new float3(0f, -1f, 0f);
            float3 blockedSpot = new float3(1f, 0f, 0f);

            GeothermalLayout layout = GeothermalPlanner.Plan(
                planet,
                777UL,
                Landing,
                lavaPlanet: true,
                isSea: d => math.dot(d, seaHemisphere) > 0.7f,
                isBlocked: (d, r) => math.acos(math.clamp(math.dot(d, blockedSpot), -1f, 1f)) * planet.Radius < 40f + r,
                isVolcanicTerrain: _ => true,
                regionAt: _ => 0);

            var seen = new HashSet<GeothermalKind>();
            for (int i = 0; i < layout.Features.Count; i++)
            {
                GeothermalFeature f = layout.Features[i];
                seen.Add(f.Kind);
                Assert.That(math.dot(f.Center, seaHemisphere), Is.LessThanOrEqualTo(0.7f));
                float landingDist = math.acos(math.clamp(math.dot(f.Center, Landing), -1f, 1f)) * planet.Radius;
                Assert.That(landingDist, Is.GreaterThanOrEqualTo(28f));
                for (int j = i + 1; j < layout.Features.Count; j++)
                {
                    float dist = math.acos(math.clamp(math.dot(f.Center, layout.Features[j].Center), -1f, 1f)) * planet.Radius;
                    Assert.That(dist, Is.GreaterThan(f.RadiusM + layout.Features[j].RadiusM));
                }
            }

            Assert.That(seen.Count, Is.EqualTo(7), "All seven geothermal kinds should appear on a lava planet");
        }

        [Test]
        public void PhaseAt_matches_mud_volcano_and_geyser_cycles()
        {
            var mud = new GeothermalFeature(0, GeothermalKind.MudVolcano, new float3(0, 1, 0), new float3(1, 0, 0), 4f, 0f, 0, 0);
            Assert.That(GeothermalRules.PhaseAt(mud, 0, out _), Is.EqualTo(GeothermalPhase.Dormant));
            Assert.That(GeothermalRules.PhaseAt(mud, 9_500, out _), Is.EqualTo(GeothermalPhase.Warning));
            Assert.That(GeothermalRules.PhaseAt(mud, 11_000, out long c0), Is.EqualTo(GeothermalPhase.Erupting));
            Assert.That(c0, Is.EqualTo(0L));
            Assert.That(GeothermalRules.PhaseAt(mud, 12_000, out long c1), Is.EqualTo(GeothermalPhase.Dormant));
            Assert.That(c1, Is.EqualTo(1L));

            var geyser = new GeothermalFeature(1, GeothermalKind.Geyser, new float3(0, 1, 0), new float3(1, 0, 0), 2.5f, 0f, 0, 0);
            Assert.That(GeothermalRules.PhaseAt(geyser, 9_999, out _), Is.EqualTo(GeothermalPhase.Dormant));
            Assert.That(GeothermalRules.PhaseAt(geyser, 10_000, out _), Is.EqualTo(GeothermalPhase.Warning));
            Assert.That(GeothermalRules.PhaseAt(geyser, 12_000, out _), Is.EqualTo(GeothermalPhase.Erupting));
            Assert.That(GeothermalRules.PhaseAt(geyser, 15_000, out long gc1), Is.EqualTo(GeothermalPhase.Dormant));
            Assert.That(gc1, Is.EqualTo(1L));
        }

        [Test]
        public void Preconditions_reject_invalid_inputs()
        {
            var planet = new PlanetConfig(640f, float3.zero);
            Assert.Throws<ContractException>(() =>
                GeothermalPlanner.Plan(planet, 1UL, float3.zero, true, _ => false, (_, __) => false, _ => true, _ => 0));
            Assert.Throws<ContractException>(() =>
                GeothermalPlanner.Plan(planet, 1UL, Landing, true, null, (_, __) => false, _ => true, _ => 0));
            var f = new GeothermalFeature(0, GeothermalKind.Geyser, new float3(0, 1, 0), new float3(1, 0, 0), 2.5f, 0f, 0, 0);
            Assert.Throws<ContractException>(() => GeothermalRules.PhaseAt(f, -1L, out _));
        }
    }
}
