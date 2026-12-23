using System.Collections;
using System.Collections.Generic;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.Combat;
using Cosmimera.Planet;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.TestTools;

namespace Cosmimera.Bootstrap.Tests
{
    // Visual proof for destructibles.md#延燒 and weather.md#落雷: the six fire looks, a blast, scorch marks and a bolt.
    public sealed class FireCaptureTests
    {
        private readonly List<GameObject> _roots = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _roots) Object.Destroy(go);
            _roots.Clear();
        }

        [UnityTest]
        public IEnumerator Capture_fire_kinds_and_a_lightning_bolt()
        {
            string capture = System.Environment.GetEnvironmentVariable("COSMIMERA_CAPTURE");
            if (capture != "1" && capture != "elements")
            {
                Assert.Ignore("visual proof only: set COSMIMERA_CAPTURE=1 and run without -nographics");
            }

            // A huge planet centred far below makes the stage locally flat with +Y as up.
            const float radius = 8000f;
            var planet = new PlanetConfig(radius, new float3(0f, -radius, 0f));
            var stage = new GameObject("fire-lineup");
            _roots.Add(stage);
            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.transform.SetParent(stage.transform, false);
            ground.transform.localScale = Vector3.one * 20f;
            ground.GetComponent<Renderer>().sharedMaterial =
                PlanetLook.SceneryMaterial(Shader.Find("Cosmimera/ToonScenery"), new Color(0.43f, 0.6f, 0.29f), Color.white, 0f, 0f, 0f, 0f);
            var sun = new GameObject("sun").AddComponent<Light>();
            sun.transform.SetParent(stage.transform, false);
            sun.type = LightType.Directional;
            sun.transform.rotation = Quaternion.Euler(40f, -30f, 0f);

            var grass = PlanetLook.GrassMaterial(Shader.Find("Cosmimera/ToonGrass"), "verdant_planet", planet, 30f, 60f);
            var clump = GrassField.BuildClumpMesh(28, 0, 0.38f, 0xC1A5Eul, "Firelight grass");
            for (int x = -5; x <= 5; x++)
            for (int z = 1; z <= 5; z++)
            {
                var tuft = new GameObject("Grass");
                tuft.transform.SetParent(stage.transform, false);
                tuft.transform.localPosition = new Vector3(-18f + x * 0.54f, 0f, -z * 0.5f);
                tuft.AddComponent<MeshFilter>().sharedMesh = clump;
                tuft.AddComponent<MeshRenderer>().sharedMaterial = grass;
            }
            var fires = new FireView(stage.transform);
            var lightning = new LightningView(stage.transform, 3);
            try
            {
                FireKind[] kinds = { FireKind.Grass, FireKind.Crown, FireKind.Structure, FireKind.Electrical, FireKind.Lava };
                var burning = new List<FireView.Burning>();
                for (int i = 0; i < kinds.Length; i++)
                {
                    float height = kinds[i] == FireKind.Grass ? 0.3f : kinds[i] == FireKind.Crown ? 3f : 1.5f;
                    burning.Add(new FireView.Burning
                    {
                        Id = i, Center = new float3((i - 2) * 9f, height, 0f), RadiusM = kinds[i] == FireKind.Grass ? 1.2f : 1.5f,
                        Kind = kinds[i],
                    });
                }

                float3 up = new float3(0f, 1f, 0f);
                fires.Scorch(new float3(-18f, 0f, 8f), up, 1.5f, FireKind.Crown);
                fires.Scorch(new float3(-12f, 0f, 8f), up, 1.2f, FireKind.Grass);
                var camera = new GameObject("camera").AddComponent<Camera>();
                camera.transform.SetParent(stage.transform, false);
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.fieldOfView = 45f;
                camera.transform.position = new Vector3(0f, 9f, -30f);
                camera.transform.LookAt(new Vector3(0f, 2f, 0f));
                string dir = System.IO.Path.Combine(Application.dataPath, "..", "Logs");

                if (capture == "elements")
                {
                    dir = System.IO.Path.Combine(dir, "front-fire");
                    System.IO.Directory.CreateDirectory(dir);
                    camera.backgroundColor = new Color(0.09f, 0.14f, 0.21f);
                }

                // Batchmode frames run unthrottled: wait real time so the particles actually build up.
                for (int frame = 0; frame < 60; frame++)
                {
                    fires.Sync(burning, planet, new float3(1f, 0f, 0f), 0.4f, 0f, 0.05f);
                    if (capture == "elements" && (frame == 4 || frame == 12 || frame == 24))
                        ScatterFieldTests.Shoot(camera, System.IO.Path.Combine(dir, $"spread-{frame}.png"));
                    if (frame == 56) fires.Blast(new float3(20f, 0.5f, 6f), up);
                    yield return new WaitForSeconds(0.05f);
                }

                var lamps = stage.GetComponentsInChildren<Light>();
                var glow = System.Array.Find(lamps, lamp => lamp.type == LightType.Point && lamp.enabled);
                Assert.That(glow, Is.Not.Null);
                float dayGlow = glow.intensity;
                Assert.That(dayGlow, Is.Positive);
                sun.intensity = 1.1f;
                RenderSettings.ambientLight = new Color(0.5f, 0.6f, 0.7f);
                camera.backgroundColor = new Color(0.55f, 0.75f, 0.92f);
                ScatterFieldTests.Shoot(camera, System.IO.Path.Combine(dir, "fire-kinds-day.png"));
                fires.Sync(burning, planet, new float3(1f, 0f, 0f), 0.4f, 1f, 0.05f);
                Assert.That(glow.intensity, Is.GreaterThan(dayGlow));
                sun.intensity = 0.05f;
                RenderSettings.ambientLight = new Color(0.05f, 0.06f, 0.1f);
                camera.backgroundColor = new Color(0.03f, 0.04f, 0.08f);
                ScatterFieldTests.Shoot(camera, System.IO.Path.Combine(dir, "fire-kinds-night.png"));

                if (capture == "elements")
                {
                    Vector3 eye = camera.transform.position;
                    camera.transform.position = new Vector3(-18f, 1.2f, -4f);
                    camera.transform.LookAt(new Vector3(-18f, 0.35f, -1f));
                    ScatterFieldTests.Shoot(camera, System.IO.Path.Combine(dir, "grass-lit.png"));
                    foreach (var lamp in lamps)
                        if (lamp.type == LightType.Point) lamp.enabled = false;
                    ScatterFieldTests.Shoot(camera, System.IO.Path.Combine(dir, "grass-unlit.png"));
                    foreach (var lamp in lamps)
                        if (lamp.type == LightType.Point) lamp.enabled = true;
                    camera.transform.position = eye;
                }

                // A bolt 60 m out, seen from the same spot at night.
                float3 playerDirection = planet.ToDirection(new float3(0f, 0f, -30f));
                float3 strike = planet.ToDirection(new float3(10f, 0f, 30f));
                lightning.StrikeAt(planet, strike, playerDirection, d => 0f);
                lightning.Tick(0.01f, planet, playerDirection, 0f, d => 0f);
                camera.transform.LookAt(new Vector3(10f, 40f, 30f));
                yield return null;
                ScatterFieldTests.Shoot(camera, System.IO.Path.Combine(dir, "lightning-strike-night.png"));
            }
            finally
            {
                Object.Destroy(grass);
                Object.Destroy(clump);
                fires.Dispose();
                lightning.Dispose();
            }
        }
    }
}
