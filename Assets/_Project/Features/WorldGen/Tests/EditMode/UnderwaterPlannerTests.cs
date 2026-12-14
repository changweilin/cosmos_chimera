using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Planet;
using NUnit.Framework;
using Unity.Mathematics;

namespace Cosmimera.WorldGen.Tests
{
    public sealed class UnderwaterPlannerTests
    {
        [Test]
        public void Plan_is_deterministic_and_respects_depth_and_era_rules()
        {
            var planet = new PlanetConfig(960f, float3.zero);
            // Smooth depth gradient from 0 m (south) to 18 m (north) so shallow & deep bands both exist.
            float DepthAt(float3 d) => math.max(0f, (d.y + 0.2f) * 15f);

            UnderwaterLayout a = UnderwaterPlanner.Plan(planet, 303UL, "ocean_planet", WorldEra.MedievalHighFantasy, DepthAt, (_, __) => false, _ => 0);
            UnderwaterLayout b = UnderwaterPlanner.Plan(planet, 303UL, "ocean_planet", WorldEra.MedievalHighFantasy, DepthAt, (_, __) => false, _ => 0);

            Assert.That(a.Hash, Is.EqualTo(b.Hash));
            Assert.That(a.Features.Count, Is.EqualTo(b.Features.Count));
            Assert.That(a.Features.Count, Is.GreaterThan(0));

            int whales = 0;
            int wrecks = 0;
            var kinds = new HashSet<UnderwaterFeatureKind>();
            for (int i = 0; i < a.Features.Count; i++)
            {
                UnderwaterFeature f = a.Features[i];
                kinds.Add(f.Kind);
                Assert.That(f.DepthM, Is.GreaterThan(UnderwaterRules.FeatureMinDepthM));
                if (f.Kind == UnderwaterFeatureKind.CoralReef) Assert.That(f.DepthM, Is.LessThanOrEqualTo(12f));
                if (f.Kind == UnderwaterFeatureKind.KelpForest) Assert.That(f.DepthM, Is.LessThanOrEqualTo(10f));
                if (f.Kind == UnderwaterFeatureKind.WhaleFall) { whales++; Assert.That(f.DepthM, Is.GreaterThan(6f)); }
                if (f.Kind == UnderwaterFeatureKind.Shipwreck) { wrecks++; Assert.That(f.Era, Is.EqualTo(WorldEra.MedievalHighFantasy)); }

                for (int j = i + 1; j < a.Features.Count; j++)
                {
                    float dist = math.acos(math.clamp(math.dot(f.Center, a.Features[j].Center), -1f, 1f)) * planet.Radius;
                    Assert.That(dist, Is.GreaterThan(f.RadiusM + a.Features[j].RadiusM));
                }
            }

            Assert.That(kinds.Count, Is.EqualTo(5), "All 5 underwater seafloor feature kinds should appear on an ocean planet");
            Assert.That(whales, Is.InRange(1, 2));
            Assert.That(wrecks, Is.InRange(1, 3));
        }

        [Test]
        public void Kelp_and_vent_queries_and_vent_phase_work()
        {
            float3 kelpDir = new float3(0f, 1f, 0f);
            float3 ventDir = new float3(1f, 0f, 0f);
            var layout = new UnderwaterLayout(new[]
            {
                new UnderwaterFeature(0, UnderwaterFeatureKind.KelpForest, kelpDir, 8f, 5f, 0, WorldEra.AgeOfSail, 0),
                new UnderwaterFeature(1, UnderwaterFeatureKind.DeepSeaVent, ventDir, 4f, 12f, 0, WorldEra.AgeOfSail, 0),
            }, 1UL);

            Assert.That(layout.IsInKelpForest(kelpDir, 640f), Is.True);
            Assert.That(layout.IsInKelpForest(ventDir, 640f), Is.False);
            Assert.That(layout.IsInVentBubbleColumn(ventDir, 640f), Is.True);
            Assert.That(layout.IsInVentBubbleColumn(kelpDir, 640f), Is.False);

            UnderwaterFeature vent = layout.Features[1];
            Assert.That(UnderwaterRules.VentPhaseAt(vent, 5_000, out _), Is.EqualTo(GeothermalPhase.Dormant));
            Assert.That(UnderwaterRules.VentPhaseAt(vent, 10_500, out _), Is.EqualTo(GeothermalPhase.Warning));
            Assert.That(UnderwaterRules.VentPhaseAt(vent, 12_500, out _), Is.EqualTo(GeothermalPhase.Erupting));
        }

        [Test]
        public void Preconditions_reject_null_arguments()
        {
            var planet = new PlanetConfig(640f, float3.zero);
            Assert.Throws<ContractException>(() =>
                UnderwaterPlanner.Plan(planet, 1UL, "ocean_planet", WorldEra.AgeOfSail, null, (_, __) => false, _ => 0));
            Assert.Throws<ContractException>(() =>
                UnderwaterPlanner.Plan(planet, 1UL, "ocean_planet", WorldEra.AgeOfSail, _ => 5f, null, _ => 0));
        }
    }
}
