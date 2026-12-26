using System.Collections;
using System.Collections.Generic;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.Planet;
using NUnit.Framework;
using Unity.Mathematics;
using Cosmimera.Core.Contracts;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;

namespace Cosmimera.Bootstrap.Tests
{
    // Visual proof for planet-world.md#海浪: the same beach and sea cliff under a calm breeze and under a gale; and for
    // vision.md#美術投資 第 3 項: refraction and caustics over shallows, shore and deep water, per planet water colour,
    // and with / without the depth and opaque textures (the Steam Deck path).
    public sealed class SeaCaptureTests
    {
        private const float Radius = 8000f;
        private readonly List<Object> _owned = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (Object o in _owned) Object.Destroy(o);
            _owned.Clear();
            SeaWaves.Clear();
            Shader.SetGlobalVector("_CosmiPlanet", Vector4.zero);
            Shader.SetGlobalColor("_CosmiSkyHorizon", Color.clear);
            Shader.SetGlobalColor("_CosmiSkyZenith", Color.clear);
            Shader.SetGlobalColor("_CosmiSunColor", Color.clear);
            Shader.SetGlobalVector("_CosmiUnderwater", Vector4.zero);
        }

        [Test]
        public void Shore_scan_bounds_queries_and_replaces_spots_atomically_on_reversal()
        {
            var planet = new PlanetConfig(Radius, float3.zero);
            var stage = new GameObject("shore scan");
            _owned.Add(stage);
            var spray = new SeaSprayView(stage.transform);
            var sea = new SeaWaves();
            int queries = 0;
            bool cliff = true;
            float Ground(float3 d)
            {
                queries++;
                return cliff && math.abs(d.x * Radius) > 1f ? -3f : 3f;
            }
            void Step(float x)
            {
                float3 up = math.normalize(new float3(x, Radius, 0f));
                float3 player = planet.ToWorld(up, 0f);
                float3 wind = PlanetFrame.FromUp(up).East;
                sea.Step(player, up, wind, 0.1f, 0f, 0.016f);
                queries = 0;
                spray.Tick(0.016f, planet, player, wind, sea, Ground, 0f);
                Assert.That(queries, Is.LessThanOrEqualTo(57));
            }
            try
            {
                for (int i = 0; i < 6; i++) Step(0);
                Assert.That(spray.SpotCount, Is.EqualTo(12));
                cliff = false;
                Step(10);
                for (int i = 0; i < 4; i++) Step(0);
                Assert.That(spray.SpotCount, Is.EqualTo(12));
                Step(0);
                Assert.That(spray.SpotCount, Is.Zero);
                Step(0);
                Assert.That(queries, Is.EqualTo(57));
            }
            finally
            {
                spray.Dispose();
            }
        }

        [Test]
        public void Refraction_needs_both_the_depth_and_the_opaque_texture()
        {
            var camera = new GameObject("refract-camera").AddComponent<Camera>();
            _owned.Add(camera.gameObject);
            var data = camera.gameObject.AddComponent<UniversalAdditionalCameraData>();
            data.requiresDepthOption = CameraOverrideOption.On;
            data.requiresColorOption = CameraOverrideOption.On;
            Assert.That(WaterSurface.CanRefract(camera), Is.True);
            data.requiresColorOption = CameraOverrideOption.Off;
            Assert.That(WaterSurface.CanRefract(camera), Is.False, "no opaque copy: nothing to bend");
            data.requiresColorOption = CameraOverrideOption.On;
            data.requiresDepthOption = CameraOverrideOption.Off;
            Assert.That(WaterSurface.CanRefract(camera), Is.False, "no depth (Steam Deck): no water thickness to bend by");
        }

        [Test]
        public void Refraction_check_rejects_a_missing_camera()
        {
            Assert.Throws<ContractException>(() => WaterSurface.CanRefract(null));
        }

        [UnityTest]
        public IEnumerator Capture_refraction_and_caustics()
        {
            if (System.Environment.GetEnvironmentVariable("COSMIMERA_CAPTURE") != "1")
            {
                Assert.Ignore("visual proof only: set COSMIMERA_CAPTURE=1 and run without -nographics");
            }

            var planet = new PlanetConfig(Radius, new float3(0f, -Radius, 0f));
            GameObject stage = BuildStage(out Camera camera, deepDropOff: true);
            var water = stage.AddComponent<WaterSurface>();
            water.Configure(planet, PlanetLook.WaterMaterial(Shader.Find("Cosmimera/ToonWater"), "verdant_planet", planet, 30f), 400f);
            _owned.Add(water.Root);
            Renderer waterRenderer = water.Root.GetComponent<Renderer>();
            Material verdant = waterRenderer.sharedMaterial;
            var sea = new SeaWaves();
            var spray = new SeaSprayView(stage.transform);
            UniversalAdditionalCameraData data = camera.GetUniversalAdditionalCameraData();
            float3 player = new float3(-4f, 0f, 0f);
            float3 downwind = math.normalize(new float3(-1f, 0f, 0.35f));
            float3 up = planet.ToDirection(player);
            System.Func<float3, float> ground = d => Ground(planet.ToWorld(d, 0f));
            string dir = System.IO.Path.Combine(Application.dataPath, "..", "Logs");
            var shots = new[]
            {
                ("shallows", new Vector3(3f, 2.6f, -6f), new Vector3(15f, -1.2f, 4f)),
                ("shore", new Vector3(-12f, 3.2f, -6f), new Vector3(3f, -0.2f, 3f)),
                ("deep", new Vector3(48f, 7f, -12f), new Vector3(68f, -4f, 6f)),
            };
            // "" = PC asset; -norefract = depth but no opaque copy (PC before P1-13); -nodepth = the Steam Deck asset.
            var modes = new[]
            {
                ("", CameraOverrideOption.On, CameraOverrideOption.On),
                ("-norefract", CameraOverrideOption.On, CameraOverrideOption.Off),
                ("-nodepth", CameraOverrideOption.Off, CameraOverrideOption.Off),
            };
            try
            {
                yield return Run(sea, spray, planet, player, up, downwind, ground, 0.3f, 0f, 40);
                foreach ((string suffix, CameraOverrideOption depth, CameraOverrideOption color) in modes)
                {
                    data.requiresDepthOption = depth;
                    data.requiresColorOption = color;
                    foreach ((string name, Vector3 at, Vector3 look) in shots)
                    {
                        camera.transform.position = at;
                        camera.transform.LookAt(look);
                        ShootLit(camera, System.IO.Path.Combine(dir, "sea-" + name + suffix + ".png"));
                    }
                }

                data.requiresDepthOption = CameraOverrideOption.On;
                data.requiresColorOption = CameraOverrideOption.On;
                camera.transform.position = shots[0].Item2;
                camera.transform.LookAt(shots[0].Item3);
                foreach (string id in new[] { "verdant_planet", "ice_crystal_planet", "storm_planet", "mineral_planet", "twilight_planet" })
                {
                    Material m = PlanetLook.WaterMaterial(Shader.Find("Cosmimera/ToonWater"), id, planet, 30f);
                    _owned.Add(m);
                    waterRenderer.sharedMaterial = m;
                    ShootLit(camera, System.IO.Path.Combine(dir, "sea-water-" + id.Replace("_planet", "") + ".png"));
                }

                // Gale over the same shallows: the caustic web widens and dims, the bed sways harder.
                waterRenderer.sharedMaterial = verdant;
                yield return Run(sea, spray, planet, player, up, downwind, ground, 0.92f, 0.6f, 60);
                ShootLit(camera, System.IO.Path.Combine(dir, "sea-shallows-gale.png"));
            }
            finally
            {
                waterRenderer.sharedMaterial = verdant; // WaterSurface destroys the material it was configured with
                spray.Dispose();
            }
        }

        // Pinned right before each shot: a run left alive by an earlier failing test keeps rewriting these globals
        // every frame (its own sea radius, its own time of day) and can switch the caustics off.
        private static void ShootLit(Camera camera, string path)
        {
            Shader.SetGlobalVector("_CosmiPlanet", new Vector4(0f, -Radius, 0f, Radius));
            Shader.SetGlobalVector("_CosmiUnderwater", new Vector4(0f, 0f, Radius + PlanetLook.SeaLevelM, 0f));
            Shader.SetGlobalColor("_CosmiSunColor", new Color(1f, 0.96f, 0.88f, 1f));
            Shader.SetGlobalVector("_CosmiCloud", Vector4.zero);
            ScatterFieldTests.Shoot(camera, path);
        }

        private GameObject BuildStage(out Camera camera, bool deepDropOff = false)
        {
            var stage = new GameObject("sea-stage");
            _owned.Add(stage);
            Material sand = PlanetLook.SceneryMaterial(Shader.Find("Cosmimera/ToonScenery"),
                deepDropOff ? Color.white : new Color(0.86f, 0.8f, 0.6f), Color.white, 0f, 0f, 0f, 0f);
            Material rock = PlanetLook.SceneryMaterial(Shader.Find("Cosmimera/ToonScenery"), new Color(0.45f, 0.42f, 0.4f), Color.white, 0f, 0f, 0f, 0f);
            _owned.Add(sand);
            _owned.Add(rock);
            if (deepDropOff)
            {
                Mesh seabedMesh = BuildContinuousSeabedMesh();
                _owned.Add(seabedMesh);
                var beach = new GameObject("seabed");
                beach.transform.SetParent(stage.transform, false);
                beach.AddComponent<MeshFilter>().sharedMesh = seabedMesh;
                beach.AddComponent<MeshRenderer>().sharedMaterial = sand;
            }
            else
            {
                GameObject beach = GameObject.CreatePrimitive(PrimitiveType.Plane);
                beach.transform.SetParent(stage.transform, false);
                beach.transform.localScale = new Vector3(12f, 1f, 12f);
                beach.transform.position = new Vector3(0f, -0.12f, 0f);
                beach.transform.rotation = Quaternion.Euler(0f, 0f, -math.degrees(math.atan(0.08f)));
                beach.GetComponent<Renderer>().sharedMaterial = sand;
            }
            GameObject cliff = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cliff.transform.SetParent(stage.transform, false);
            cliff.transform.position = new Vector3(-12f, 1f, 25f);
            cliff.transform.localScale = new Vector3(56f, 14f, 6f);
            cliff.GetComponent<Renderer>().sharedMaterial = rock;

            var sun = new GameObject("sun").AddComponent<Light>();
            sun.transform.SetParent(stage.transform, false);
            sun.type = LightType.Directional;
            sun.intensity = 1.1f;
            sun.transform.rotation = Quaternion.Euler(35f, 60f, 0f);
            RenderSettings.ambientLight = new Color(0.5f, 0.6f, 0.7f);
            Shader.SetGlobalVector("_CosmiPlanet", new Vector4(0f, -Radius, 0f, Radius));
            Shader.SetGlobalColor("_CosmiSkyHorizon", new Color(0.72f, 0.84f, 0.93f, 1f));
            Shader.SetGlobalColor("_CosmiSkyZenith", new Color(0.25f, 0.45f, 0.8f, 1f));

            camera = new GameObject("camera").AddComponent<Camera>();
            camera.transform.SetParent(stage.transform, false);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.72f, 0.84f, 0.93f);
            camera.fieldOfView = 55f;
            camera.farClipPlane = 1000f;
            return stage;
        }

        private static Mesh BuildContinuousSeabedMesh()
        {
            const int cols = 96;
            const int rows = 64;
            const float xMin = -60f, xMax = 420f;
            const float zMin = -260f, zMax = 260f;
            var shallowColor = new Color(0.86f, 0.8f, 0.6f, 1f);
            var deepColor = new Color(0.62f, 0.58f, 0.46f, 1f);

            var vertices = new Vector3[(cols + 1) * (rows + 1)];
            var colors = new Color[vertices.Length];
            var indices = new int[cols * rows * 6];
            for (int r = 0; r <= rows; r++)
            {
                float z = math.lerp(zMin, zMax, r / (float)rows);
                for (int c = 0; c <= cols; c++)
                {
                    float x = math.lerp(xMin, xMax, c / (float)cols);
                    float beachY = -0.12f - x * 0.08f;
                    float y = beachY;
                    float tintT = 0f;
                    if (x > 48f)
                    {
                        float contourX = x + 14f * math.sin(z * 0.035f) + 6f * math.cos(z * 0.082f + 1.1f);
                        float t = math.smoothstep(48f, 125f, contourX);
                        y = math.lerp(beachY, -14.0f, t) + t * (0.45f * math.sin(x * 0.05f + z * 0.04f));
                        if (x > 50f)
                        {
                            y = math.min(y, -4.0f);
                        }
                        tintT = t;
                    }

                    int idx = r * (cols + 1) + c;
                    float sag = (x * x + z * z) / (2f * Radius) * math.smoothstep(20f, 60f, x);
                    vertices[idx] = new Vector3(x, y - sag, z);
                    colors[idx] = Color.Lerp(shallowColor, deepColor, tintT);
                }
            }

            int k = 0;
            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < cols; c++)
                {
                    int i0 = r * (cols + 1) + c;
                    int i1 = i0 + 1;
                    int i2 = i0 + cols + 1;
                    int i3 = i2 + 1;
                    indices[k++] = i0;
                    indices[k++] = i2;
                    indices[k++] = i1;
                    indices[k++] = i1;
                    indices[k++] = i2;
                    indices[k++] = i3;
                }
            }

            var mesh = new Mesh { name = "ContinuousSeabed" };
            mesh.vertices = vertices;
            mesh.colors = colors;
            mesh.triangles = indices;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        // Beach rising toward −x out of a sea at +x, and a sea cliff wall along z ≈ 25.
        private static float Ground(float3 local)
        {
            if (local.z > 22f && local.z < 28f && local.x < 16f) return 6f;
            return -0.12f - local.x * 0.08f;
        }

        [UnityTest]
        public IEnumerator Capture_calm_and_gale_seas()
        {
            if (System.Environment.GetEnvironmentVariable("COSMIMERA_CAPTURE") != "1")
            {
                Assert.Ignore("visual proof only: set COSMIMERA_CAPTURE=1 and run without -nographics");
            }

            var planet = new PlanetConfig(Radius, new float3(0f, -Radius, 0f));
            GameObject stage = BuildStage(out Camera camera);
            var water = stage.AddComponent<WaterSurface>();
            water.Configure(planet, PlanetLook.WaterMaterial(Shader.Find("Cosmimera/ToonWater"), "verdant_planet", planet, 30f), 400f);
            _owned.Add(water.Root);
            var sea = new SeaWaves();
            var spray = new SeaSprayView(stage.transform);
            camera.transform.position = new Vector3(-16f, 8f, -14f);
            camera.transform.LookAt(new Vector3(14f, 0f, 12f));
            float3 player = new float3(-8f, 0f, -2f);
            float3 downwind = math.normalize(new float3(-1f, 0f, 0.35f));
            float3 up = planet.ToDirection(player);
            System.Func<float3, float> ground = d => Ground(planet.ToWorld(d, 0f));
            string dir = System.IO.Path.Combine(Application.dataPath, "..", "Logs");
            try
            {
                yield return Run(sea, spray, planet, player, up, downwind, ground, 0.15f, 0f, 40);
                ScatterFieldTests.Shoot(camera, System.IO.Path.Combine(dir, "sea-calm.png"));
                yield return Run(sea, spray, planet, player, up, downwind, ground, 0.92f, 0.6f, 90);
                ScatterFieldTests.Shoot(camera, System.IO.Path.Combine(dir, "sea-gale.png"));
                camera.transform.position = new Vector3(-6f, 4f, 4f);
                camera.transform.LookAt(new Vector3(14f, 1f, 22f));
                yield return Run(sea, spray, planet, player, up, downwind, ground, 0.92f, 0.6f, 30);
                ScatterFieldTests.Shoot(camera, System.IO.Path.Combine(dir, "sea-gale-cliff.png"));
                Assert.That(spray.SpotCount, Is.GreaterThan(0), "the cliff at the waterline should be found as a spray spot");
            }
            finally
            {
                spray.Dispose();
            }
        }

        private static IEnumerator Run(SeaWaves sea, SeaSprayView spray, PlanetConfig planet, float3 player, float3 up,
            float3 downwind, System.Func<float3, float> ground, float wind, float gust, int frames)
        {
            float3 seaPoint = planet.ToWorld(up, PlanetLook.SeaLevelM);
            // Batchmode frames run unthrottled: wait real time so the swells and spray actually move.
            for (int i = 0; i < frames; i++)
            {
                sea.Step(seaPoint, up, downwind, wind, gust, 0.05f);
                sea.Publish(gust);
                spray.Tick(0.05f, planet, player, downwind, sea, ground, PlanetLook.SeaLevelM);
                yield return new WaitForSeconds(0.05f);
            }
        }
    }
}
