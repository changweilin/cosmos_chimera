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
    /// <summary>
    /// Visual proof for P3-35 (wind direction, gusts &amp; storm debris) and P3-38 (wind field v2 vortices).
    /// Writes Logs/wind-gale-debris.png and Logs/wind-vortices.png when COSMIMERA_CAPTURE=1.
    /// </summary>
    public sealed class WindCaptureTests
    {
        [UnityTest]
        public IEnumerator Capture_wind_debris_and_vortices_when_requested()
        {
            if (System.Environment.GetEnvironmentVariable("COSMIMERA_CAPTURE") != "1")
            {
                Assert.Ignore("visual proof only: set COSMIMERA_CAPTURE=1 and run without -nographics");
            }

            const float radius = 640f;
            var planet = new PlanetConfig(radius, new float3(0f, -radius, 0f));
            float3 up = new float3(0f, 1f, 0f);
            PlanetFrame frame = PlanetFrame.FromUp(up);

            var stage = new GameObject("WindCaptureStage");
            var weatherView = new LocalWeatherView(stage.transform);
            var vortexView = new VortexView(stage.transform);
            Material groundMat = null;

            try
            {
                GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
                ground.transform.SetParent(stage.transform, false);
                ground.transform.localScale = Vector3.one * 20f;
                Shader scenery = Shader.Find("Cosmimera/ToonScenery");
                groundMat = scenery != null
                    ? PlanetLook.SceneryMaterial(scenery, new Color(0.42f, 0.58f, 0.30f), Color.white, 0f, 0f, 0f, 0f)
                    : new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"))
                    {
                        color = new Color(0.42f, 0.58f, 0.30f)
                    };
                ground.GetComponent<Renderer>().sharedMaterial = groundMat;

                var sun = new GameObject("Sun").AddComponent<Light>();
                sun.transform.SetParent(stage.transform, false);
                sun.type = LightType.Directional;
                sun.intensity = 1.15f;
                sun.color = new Color(0.96f, 0.97f, 1.0f);
                sun.transform.rotation = Quaternion.Euler(36f, -35f, 0f);
                RenderSettings.ambientLight = new Color(0.55f, 0.65f, 0.78f) * 0.7f;

                var camera = new GameObject("Camera").AddComponent<Camera>();
                camera.transform.SetParent(stage.transform, false);
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.46f, 0.56f, 0.68f);
                camera.fieldOfView = 50f;
                camera.farClipPlane = 400f;

                string outDir = Path.Combine(Application.dataPath, "..", "Logs");
                Directory.CreateDirectory(outDir);

                // Shot 1: Storm gale debris (leaves, twigs, wreckage, rain streaks, and windblown dust).
                int[] vec = new int[WeatherField.AttrCount];
                vec[(int)WeatherAttr.Clouds] = 920;
                vec[(int)WeatherAttr.Wind] = 985;
                vec[(int)WeatherAttr.Rain] = 880;
                vec[(int)WeatherAttr.Sand] = 850;
                WeatherState gale = WeatherDynamics.Resolve(vec);

                camera.transform.position = new Vector3(0f, 4.5f, -18f);
                camera.transform.LookAt(new Vector3(0f, 2.2f, 0f), (Vector3)frame.Up);

                Vector3 playerPos = Vector3.zero;
                float3 windDir = frame.East;
                for (int f = 0; f < 45; f++)
                {
                    weatherView.Apply(playerPos, frame, gale, false, windDir, 0.95f, true, true);
                    yield return new WaitForSeconds(0.05f);
                }

                string debrisPath = Path.Combine(outDir, "wind-gale-debris.png");
                ScatterFieldTests.Shoot(camera, debrisPath);
                Assert.That(File.Exists(debrisPath) && new FileInfo(debrisPath).Length > 1024, Is.True, $"Empty capture: {debrisPath}");

                // Shot 2: Wind field v2 vortices (DustDevil, Tornado, Eddy) lined up side-by-side.
                int[] calmVec = new int[WeatherField.AttrCount];
                weatherView.Apply(playerPos, frame, WeatherDynamics.Resolve(calmVec), false, windDir, 0f, false, false);

                // Place DustDevil, Tornado, and Eddy side-by-side along world +X, viewed from -Z.
                float3 camRight = new float3(1f, 0f, 0f);
                float3 leftDir = math.normalize(up - camRight * (16f / radius));
                float3 centerDir = up;
                float3 rightDir = math.normalize(up + camRight * (16f / radius));

                var vortices = new[]
                {
                    new WindVortex(VortexKind.DustDevil, leftDir, 2.2f, 5.5f, 1, 850, 120),
                    new WindVortex(VortexKind.Tornado, centerDir, 3.6f, 9.0f, -1, 1000, 220),
                    new WindVortex(VortexKind.Eddy, rightDir, 2.6f, 6.0f, 1, 800, 80),
                };

                camera.backgroundColor = new Color(0.56f, 0.68f, 0.80f);
                camera.transform.position = new Vector3(0f, 9f, -44f);
                camera.transform.LookAt(new Vector3(0f, 8f, 0f), (Vector3)frame.Up);

                for (int f = 0; f < 55; f++)
                {
                    vortexView.Sync(vortices, planet, playerPos, _ => 0f);
                    yield return new WaitForSeconds(0.05f);
                }

                Transform vortexRoot = stage.transform.Find("Wind vortices");
                ParticleSystem[] vps = vortexRoot.GetComponentsInChildren<ParticleSystem>(true);
                int liveParticles = 0;
                for (int i = 0; i < vps.Length; i++)
                {
                    liveParticles += vps[i].particleCount;
                }

                MeshRenderer[] funnelRenderers = vortexRoot.GetComponentsInChildren<MeshRenderer>(true);
                int activeFunnels = 0;
                for (int i = 0; i < funnelRenderers.Length; i++)
                {
                    if (funnelRenderers[i].enabled) activeFunnels++;
                }

                Assert.That(liveParticles, Is.GreaterThan(0), "VortexView must emit live particles for DustDevil/Tornado/Eddy");
                Assert.That(activeFunnels, Is.GreaterThanOrEqualTo(6), "Expected outer+inner helical funnel renderers for all 3 vortices");

                string vortexPath = Path.Combine(outDir, "wind-vortices.png");
                ScatterFieldTests.Shoot(camera, vortexPath);
                Assert.That(File.Exists(vortexPath) && new FileInfo(vortexPath).Length > 1024, Is.True, $"Empty capture: {vortexPath}");
            }
            finally
            {
                vortexView.Dispose();
                weatherView.Dispose();
                if (groundMat != null) Object.Destroy(groundMat);
                Object.Destroy(stage);
            }

            yield return null;
        }
    }
}
