using System.Collections;
using Cosmimera.Planet;
using Cosmimera.WorldGen;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.TestTools;

namespace Cosmimera.Bootstrap.Tests
{
    public sealed class GeothermalAndUnderwaterViewTests
    {
        [UnityTest]
        public IEnumerator GeothermalView_builds_syncs_and_disposes_all_seven_kinds()
        {
            var root = new GameObject("GeoTestRoot");
            var planet = new PlanetConfig(640f, float3.zero);
            float3 up = new float3(0f, 1f, 0f);
            float3 east = new float3(1f, 0f, 0f);
            var features = new[]
            {
                new GeothermalFeature(0, GeothermalKind.LavaFlow, up, east, 2.5f, 18f, 0, 0),
                new GeothermalFeature(1, GeothermalKind.AshPlain, math.normalize(up + east * 0.04f), east, 10f, 0f, 0, 0),
                new GeothermalFeature(2, GeothermalKind.MudVolcano, math.normalize(up - east * 0.04f), east, 4f, 0f, 0, 0),
                new GeothermalFeature(3, GeothermalKind.Geyser, math.normalize(up + new float3(0f, 0f, 0.04f)), east, 2.5f, 0f, 0, 0),
                new GeothermalFeature(4, GeothermalKind.SulfurVent, math.normalize(up - new float3(0f, 0f, 0.04f)), east, 5f, 0f, 0, 0),
                new GeothermalFeature(5, GeothermalKind.HotSpring, math.normalize(up + east * 0.08f), east, 4.5f, 0f, 0, 0),
                new GeothermalFeature(6, GeothermalKind.GasVent, math.normalize(up - east * 0.08f), east, 3.5f, 0f, 0, 0),
            };
            var layout = new GeothermalLayout(features, 1UL);
            var view = new Demo.GeothermalView(root.transform, layout, planet, _ => 0f);
            Assert.That(view.FeatureCount, Is.EqualTo(7));

            view.Sync(planet, planet.ToWorld(up, 0f), 12_500L, (_, __) => false);
            yield return null;

            view.Dispose();
            Object.Destroy(root);
        }

        [UnityTest]
        public IEnumerator UnderwaterFeaturesView_builds_syncs_and_disposes_all_five_kinds()
        {
            var root = new GameObject("UwTestRoot");
            var planet = new PlanetConfig(640f, float3.zero);
            float3 up = new float3(0f, 1f, 0f);
            float3 east = new float3(1f, 0f, 0f);
            var features = new[]
            {
                new UnderwaterFeature(0, UnderwaterFeatureKind.CoralReef, up, 8f, 5f, 0, WorldEra.AgeOfSail, 0),
                new UnderwaterFeature(1, UnderwaterFeatureKind.DeepSeaVent, math.normalize(up + east * 0.04f), 4f, 12f, 0, WorldEra.AgeOfSail, 0),
                new UnderwaterFeature(2, UnderwaterFeatureKind.WhaleFall, math.normalize(up - east * 0.04f), 7f, 10f, 0, WorldEra.AgeOfSail, 0),
                new UnderwaterFeature(3, UnderwaterFeatureKind.Shipwreck, math.normalize(up + new float3(0f, 0f, 0.04f)), 8f, 9f, 0, WorldEra.MedievalHighFantasy, 0),
                new UnderwaterFeature(4, UnderwaterFeatureKind.KelpForest, math.normalize(up - new float3(0f, 0f, 0.04f)), 9f, 6f, 0, WorldEra.AgeOfSail, 0),
            };
            var layout = new UnderwaterLayout(features, 1UL);
            var view = new Demo.UnderwaterFeaturesView(root.transform, layout, planet, _ => -8f);
            Assert.That(view.FeatureCount, Is.EqualTo(5));

            view.Sync(planet, planet.ToWorld(up, -6f), 12_500L);
            yield return null;

            view.Dispose();
            Object.Destroy(root);
        }
    }
}
