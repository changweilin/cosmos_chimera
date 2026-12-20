using System.Collections;
using System.IO;
using Cosmimera.Bootstrap.Demo;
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

        [UnityTest]
        public IEnumerator SeaIcebergView_builds_colliders_syncs_and_disposes_all_variants()
        {
            var root = new GameObject("IcebergTestRoot");
            var planet = new PlanetConfig(640f, float3.zero);
            float3 up = new float3(0f, 1f, 0f);
            float3 east = new float3(1f, 0f, 0f);
            float3 far = new float3(0f, -1f, 0f);

            var icebergs = new[]
            {
                new SeaIceberg(0, up, 5f, 4.5f, 6f, 0.2f, 0),
                new SeaIceberg(1, math.normalize(up + east * 0.04f), 7f, 3.2f, 5f, 1.1f, 1),
                new SeaIceberg(2, math.normalize(up - east * 0.04f), 6f, 5.4f, 6.5f, 2.4f, 2),
                new SeaIceberg(3, far, 6f, 4f, 5f, 0f, 0),
            };
            var layout = new SeaIcebergLayout(icebergs, 42UL);
            var view = new SeaIcebergView(root.transform, layout, planet);
            Assert.That(view.IcebergCount, Is.EqualTo(4));

            CapsuleCollider[] colliders = root.GetComponentsInChildren<CapsuleCollider>(true);
            Assert.That(colliders.Length, Is.EqualTo(4));
            for (int i = 0; i < colliders.Length; i++)
            {
                Assert.That(colliders[i].radius, Is.GreaterThan(0f));
                Assert.That(Vector3.Dot(colliders[i].transform.up, (Vector3)icebergs[i].Center), Is.GreaterThan(0.999f));
            }

            view.Sync(planet, planet.ToWorld(up, PlanetLook.SeaLevelM), 1.5f);
            yield return null;

            Transform container = root.transform.Find("SeaIcebergs");
            Assert.That(container, Is.Not.Null);
            Assert.That(container.GetChild(0).gameObject.activeSelf, Is.True);
            Assert.That(container.GetChild(3).gameObject.activeSelf, Is.False, "antipode iceberg must be culled");

            view.Dispose();
            yield return null;
            Assert.That(root.transform.Find("SeaIcebergs"), Is.Null);
            Object.Destroy(root);
        }

        [UnityTest]
        public IEnumerator Capture_polar_sea_icebergs_when_requested()
        {
            if (System.Environment.GetEnvironmentVariable("COSMIMERA_CAPTURE") != "1")
            {
                Assert.Ignore("visual proof only: set COSMIMERA_CAPTURE=1 and run without -nographics");
            }

            const float radius = 640f;
            var planet = new PlanetConfig(radius, new float3(0f, -radius, 0f));
            float3 up = new float3(0f, 1f, 0f);
            float3 east = new float3(1f, 0f, 0f);
            float3 north = new float3(0f, 0f, 1f);

            var stage = new GameObject("IcebergCaptureStage");
            try
            {
                var sun = new GameObject("Sun").AddComponent<Light>();
                sun.transform.SetParent(stage.transform, false);
                sun.type = LightType.Directional;
                sun.intensity = 1.25f;
                sun.color = new Color(0.96f, 0.98f, 1.0f);
                sun.transform.rotation = Quaternion.Euler(28f, -35f, 0f);
                RenderSettings.ambientLight = new Color(0.60f, 0.76f, 0.92f) * 0.65f;

                var water = stage.AddComponent<WaterSurface>();
                Shader waterShader = Shader.Find("Cosmimera/ToonWater");
                Material waterMat = waterShader != null
                    ? PlanetLook.WaterMaterial(waterShader, "ice_crystal_planet", planet, 30f)
                    : new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"))
                    {
                        color = new Color(0.14f, 0.42f, 0.64f)
                    };
                water.Configure(planet, waterMat, 300f);

                var icebergs = new[]
                {
                    new SeaIceberg(0, math.normalize(up - east * 0.025f), 5.2f, 6.2f, 7f, 0.3f, 0),
                    new SeaIceberg(1, math.normalize(up + north * 0.01f), 7.5f, 3.0f, 5f, 0.9f, 1),
                    new SeaIceberg(2, math.normalize(up + east * 0.028f), 6.0f, 5.8f, 6.5f, 1.8f, 2),
                };
                var layout = new SeaIcebergLayout(icebergs, 7UL);
                var view = new SeaIcebergView(stage.transform, layout, planet);
                try
                {
                    view.Sync(planet, planet.ToWorld(up, PlanetLook.SeaLevelM), 0.8f);
                    var camera = new GameObject("Camera").AddComponent<Camera>();
                    camera.transform.SetParent(stage.transform, false);
                    camera.clearFlags = CameraClearFlags.SolidColor;
                    camera.backgroundColor = new Color(0.62f, 0.78f, 0.92f);
                    camera.fieldOfView = 45f;
                    camera.farClipPlane = 800f;
                    float3 camPos = planet.ToWorld(up, PlanetLook.SeaLevelM + 10f) - north * 42f;
                    float3 target = planet.ToWorld(up, PlanetLook.SeaLevelM + 2.2f);
                    camera.transform.position = new Vector3(camPos.x, camPos.y, camPos.z);
                    camera.transform.LookAt(new Vector3(target.x, target.y, target.z), new Vector3(up.x, up.y, up.z));

                    yield return null;
                    string path = Path.Combine(Application.dataPath, "..", "Logs", "iceberg-polar-sea.png");
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    ScatterFieldTests.Shoot(camera, path);
                    Assert.That(File.Exists(path) && new FileInfo(path).Length > 1024, Is.True, $"Empty capture: {path}");
                }
                finally
                {
                    view.Dispose();
                    Object.Destroy(waterMat);
                }
            }
            finally
            {
                Object.Destroy(stage);
            }

            yield return null;
        }
    }
}
