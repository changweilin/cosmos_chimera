#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.Combat;
using Cosmimera.Creatures;
using Cosmimera.GameData;
using Cosmimera.Planet;
using Cosmimera.WorldGen;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

namespace Cosmimera.Bootstrap.Tests
{
    // V09/V10/V15/V16/V17/V18 representative-forest proof captures.
    // Gated behind COSMIMERA_CAPTURE=1 (requires GPU; never pass -nographics).
    public sealed class RepresentativeForestCaptureTests
    {
        private const string Copy = "Assets/_Project/Data/Copy/";
        private const string Shaders = "Assets/_Project/Art/Shaders/";
        private const float RadiusM = 640f;
        private static int Samples => UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline
            is UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset pipeline ? pipeline.msaaSampleCount : 1;
        private const CreatureStage Stage = CreatureStage.Adult;

        private static T Load<T>(string path) where T : Object
        {
            var a = AssetDatabase.LoadAssetAtPath<T>(path);
            Assert.That(a, Is.Not.Null, path);
            return a;
        }

        private static string OutputDir()
        {
            string env = System.Environment.GetEnvironmentVariable("COSMIMERA_CAPTURE_DIR");
            string dir = string.IsNullOrWhiteSpace(env)
                ? Path.Combine(Application.dataPath, "..", "Logs", "V09-V18", "forest")
                : Path.IsPathRooted(env) ? env : Path.Combine(Application.dataPath, "..", env);
            Directory.CreateDirectory(dir);
            return dir;
        }

        private static void Shoot(Camera cam, string path)
        {
            const int w = 1280, h = 720;
            var rt = new RenderTexture(w, h, 24) { antiAliasing = Samples };
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            RenderTexture prevRt = cam.targetTexture;
            RenderTexture prevActive = RenderTexture.active;
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            cam.targetTexture = prevRt;
            RenderTexture.active = prevActive;
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            Object.DestroyImmediate(rt);
        }

        private static IEnumerator Frames(int n)
        {
            for (int i = 0; i < n; i++) yield return null;
        }

        private static IEnumerator MoveAndSettle(RunSession session, float3 target, int extraFrames)
        {
            float3 cur = session.DirectionForTests(session.PlayerPositionForTests);
            for (int h = 0; h < 8; h++)
            {
                float angle = math.acos(math.clamp(math.dot(cur, target), -1f, 1f));
                if (angle <= math.radians(40f)) cur = target;
                else
                {
                    float3 axis = math.cross(cur, target);
                    if (math.lengthsq(axis) < 1e-6f)
                        axis = math.cross(cur, math.abs(cur.y) < 0.9f ? new float3(0f, 1f, 0f) : new float3(1f, 0f, 0f));
                    cur = math.normalize(math.mul(quaternion.AxisAngle(math.normalize(axis), math.radians(40f)), cur));
                }

                session.PlaceCharacterForTests(cur);
                yield return new WaitForFixedUpdate();
                yield return new WaitForFixedUpdate();
                if (math.dot(cur, target) > 0.9999f) break;
            }

            float deadline = Time.realtimeSinceStartup + 30f;
            yield return Frames(10);
            while (!session.TerrainSettledForTests && Time.realtimeSinceStartup < deadline) yield return null;
            yield return Frames(extraFrames);
            session.PlaceCharacterForTests(target, 0f);
        }

        [UnityTest]
        [Timeout(1800000)]
        public IEnumerator Capture_representative_forest_lineup_and_lighting_when_requested()
        {
            if (System.Environment.GetEnvironmentVariable("COSMIMERA_CAPTURE") != "1")
                Assert.Ignore("visual proof only: set COSMIMERA_CAPTURE=1 and run without -nographics");

            string dir = OutputDir();
            var manifest = new List<string>();
            void Record(string name) => manifest.Add(name);

            // ---- Stage A: Isolated V09 (age/bark/moss) & V10 (Broadleaf + Birch silhouette/negative space) ----
            var stage = new GameObject("ForestProofStage");
            try
            {
                Shader scenery = Load<Shader>(Shaders + "ToonScenery.shader");
                GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
                ground.transform.SetParent(stage.transform, false);
                ground.transform.localScale = new Vector3(12f, 1f, 12f);
                ground.GetComponent<Renderer>().sharedMaterial =
                    PlanetLook.SceneryMaterial(scenery, new Color(0.28f, 0.44f, 0.22f), Color.white, 0f, 0f, 0f, 0f);

                var sun = new GameObject("sun").AddComponent<Light>();
                sun.transform.SetParent(stage.transform, false);
                sun.type = LightType.Directional;
                sun.shadows = LightShadows.Soft;
                sun.intensity = 1.25f;
                sun.color = new Color(1f, 0.95f, 0.85f);
                sun.transform.rotation = Quaternion.Euler(36f, -35f, 0f);
                RenderSettings.ambientLight = new Color(0.55f, 0.72f, 0.88f) * 0.55f;
                RenderSettings.fog = false;

                var cam = new GameObject("cam").AddComponent<Camera>();
                cam.transform.SetParent(stage.transform, false);
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.56f, 0.76f, 0.94f);
                cam.fieldOfView = 42f;
                cam.nearClipPlane = 0.1f;
                cam.farClipPlane = 200f;

                Color barkBase = new Color(0.42f, 0.29f, 0.17f);
                Color leafBase = new Color(0.25f, 0.50f, 0.21f);
                Color leafTop = new Color(0.61f, 0.75f, 0.29f);
                Color mossAccent = Color.Lerp(barkBase * 0.72f, leafBase * 0.78f, 0.50f);
                var baseBarkPal = new ScatterField.Palette(barkBase, barkBase, mossAccent, 0f, 0f);

                // V09: Sapling (age 150) / Mature (age 500) / Ancient (age 900) side-by-side
                Mesh broadleafMesh = SceneryMeshes.Build(SceneryArchetype.Broadleaf, 0);
                Mesh birchMesh = SceneryMeshes.Build(SceneryArchetype.Birch, 0);
                int[] ages = { 150, 500, 900 };
                var v09Group = new GameObject("V09");
                v09Group.transform.SetParent(stage.transform, false);
                for (int i = 0; i < ages.Length; i++)
                {
                    var p = ScatterField.AgedBark(baseBarkPal, ages[i]);
                    float girth = ScatterField.TreeVisualGirthFactor(ages[i], 800);
                    float size = 5.5f + i * 0.6f;
                    var go = new GameObject($"Age_{ages[i]}");
                    go.transform.SetParent(v09Group.transform, false);
                    go.transform.localPosition = new Vector3((i - 1) * 5.2f, -0.05f, 0f);
                    go.transform.localScale = new Vector3(size * girth, size, size * girth);
                    go.AddComponent<MeshFilter>().sharedMesh = broadleafMesh;
                    go.AddComponent<MeshRenderer>().sharedMaterials = new[]
                    {
                        PlanetLook.SceneryMaterial(scenery, p.Color, p.Top, 0.85f, 0.06f, 0f, 0f),
                        PlanetLook.SceneryMaterial(scenery, leafBase, leafTop, 0.85f, 0.06f, 0.55f, 0f),
                    };
                }

                yield return Frames(2);
                cam.transform.position = new Vector3(0f, 2.2f, -11.5f);
                cam.transform.LookAt(new Vector3(0f, 2.6f, 0f));
                Shoot(cam, Path.Combine(dir, "v09-ages-wide.png"));
                Record("v09-ages-wide.png");

                cam.transform.position = new Vector3(0.4f, 1.35f, -5.2f);
                cam.transform.LookAt(new Vector3(0f, 1.15f, 0f));
                Shoot(cam, Path.Combine(dir, "v09-ages-bark-closeup.png"));
                Record("v09-ages-bark-closeup.png");

                // Rotated view verifying no junction seam & stable bark grain
                v09Group.transform.rotation = Quaternion.Euler(0f, 125f, 0f);
                yield return Frames(2);
                cam.transform.position = new Vector3(0.4f, 2.4f, -7.2f);
                cam.transform.LookAt(new Vector3(0f, 2.3f, 0f));
                Shoot(cam, Path.Combine(dir, "v09-ages-rotated.png"));
                Record("v09-ages-rotated.png");

                // V10: Broadleaf & Birch front, upward, top-down, and backlit
                v09Group.SetActive(false);
                var v10Group = new GameObject("V10");
                v10Group.transform.SetParent(stage.transform, false);
                void SpawnHero(string name, Mesh mesh, Vector3 pos, Color bk, Color bkTop, Color lf, Color lfTop)
                {
                    var go = new GameObject(name);
                    go.transform.SetParent(v10Group.transform, false);
                    go.transform.localPosition = pos;
                    go.transform.localScale = Vector3.one * 6f;
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    go.AddComponent<MeshRenderer>().sharedMaterials = new[]
                    {
                        PlanetLook.SceneryMaterial(scenery, bk, bkTop, 0.85f, 0.06f, 0f, 0f),
                        PlanetLook.SceneryMaterial(scenery, lf, lfTop, 0.85f, 0.06f, 0.55f, 0f),
                    };
                }

                SpawnHero("HeroBroadleaf", broadleafMesh, new Vector3(-3.0f, -0.05f, 0f), barkBase, mossAccent, leafBase, leafTop);
                SpawnHero("HeroBirch", birchMesh, new Vector3(3.0f, -0.05f, 0f),
                    Color.Lerp(barkBase, new Color(0.91f, 0.89f, 0.85f), 0.8f), barkBase,
                    Color.Lerp(leafBase, new Color(0.56f, 0.75f, 0.29f), 0.3f),
                    Color.Lerp(leafTop, new Color(0.85f, 0.88f, 0.44f), 0.3f));

                yield return Frames(2);
                cam.transform.position = new Vector3(0f, 3.6f, -12.5f);
                cam.transform.LookAt(new Vector3(0f, 3.4f, 0f));
                Shoot(cam, Path.Combine(dir, "v10-front.png"));
                Record("v10-front.png");

                cam.transform.position = new Vector3(0f, 0.9f, -5.8f);
                cam.transform.LookAt(new Vector3(0f, 4.6f, 0f));
                Shoot(cam, Path.Combine(dir, "v10-upward.png"));
                Record("v10-upward.png");

                cam.transform.position = new Vector3(0f, 13.5f, -4.5f);
                cam.transform.LookAt(new Vector3(0f, 3.0f, 0f));
                Shoot(cam, Path.Combine(dir, "v10-topdown.png"));
                Record("v10-topdown.png");

                sun.transform.rotation = Quaternion.Euler(22f, 170f, 0f);
                yield return Frames(2);
                cam.transform.position = new Vector3(0f, 3.2f, -11.5f);
                cam.transform.LookAt(new Vector3(0f, 3.7f, 0f));
                Shoot(cam, Path.Combine(dir, "v10-backlit.png"));
                Record("v10-backlit.png");

                Object.DestroyImmediate(broadleafMesh);
                Object.DestroyImmediate(birchMesh);
            }
            finally
            {
                Object.DestroyImmediate(stage);
            }

            // ---- Stage B: Live Planet Forest (V15, V16, V17, V18) ----
            var db = Load<GameDatabase>("Assets/_Project/Data/GameDatabase.asset");
            var wild = new List<CreatureDef>();
            var party = new List<CreatureDef>();
            PlanetTypeDef type = null;
            foreach (GameDef d in db.All)
            {
                if (d is CreatureDef c) (c.LineId.StartsWith("starter_") ? party : wild).Add(c);
                else if (d is PlanetTypeDef t && t.Id == "verdant_planet") type = t;
            }
            Assert.That(type, Is.Not.Null);
            party.RemoveAll(c => c.Stage != CreatureStage.Adult);
            string balanceJson = Load<TextAsset>(Copy + "balance.json").text;
            Progression progression = Progression.FromJson(balanceJson);
            var copy = new DemoCopy("zh-TW", Load<TextAsset>(Copy + "strings.json").text, Load<TextAsset>(Copy + "names.json").text,
                Load<TextAsset>(Copy + "affixes.json").text, Load<TextAsset>(Copy + "region-themes.json").text,
                Load<TextAsset>(Copy + "quest-templates.json").text, Load<TextAsset>(Copy + "boss-epithets.json").text);
            var config = new PlanetConfig(RadiusM, float3.zero);
            Assert.That(SeasonCaptureTests.FindForestStamp(config, type, out ulong seed, out float3 forestDir, out float3 toward, out _),
                Is.True, "no temperate forest stamp in 80 seeds");

            var session = new GameObject("RunForestProof").AddComponent<RunSession>();
            session.Configure(copy, CombatBalance.FromJson(balanceJson),
                Load<InputActionAsset>("Assets/_Project/Settings/Input/InputSystem_Actions.inputactions"),
                Load<Material>("Assets/_Project/Bootstrap/SandboxTerrain.mat"),
                new RunSetup
                {
                    PlanetType = type, Seed = seed, Season = Season.Summer, Radius = RadiusM, BossStage = Stage, Party = party,
                    PartyIds = Enumerable.Range(1, party.Count).ToList(),
                    PartyExp = Enumerable.Repeat(progression.XpThreshold(progression.StarterLevel), party.Count).ToList(),
                    Progression = progression, Materials = MaterialDrops.FromJson(balanceJson),
                    EnvMaterials = EnvMaterials.FromJson(Load<TextAsset>(Copy + "env-materials.json").text),
                }, wild, _ => { }, Load<Shader>(Shaders + "ToonTerrain.shader"), Load<Shader>(Shaders + "ToonOutlined.shader"),
                Load<Shader>(Shaders + "Stars.shader"),
                new SceneryShaders(Load<Shader>(Shaders + "ToonSky.shader"), Load<Shader>(Shaders + "ToonGrass.shader"),
                    Load<Shader>(Shaders + "ToonWater.shader"), Load<Shader>(Shaders + "ToonScenery.shader")));

            float deadline = Time.realtimeSinceStartup + 60f;
            while (!session.StartedForTests && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(session.StartedForTests, Is.True);
            session.SuspendCameraForTests();
            foreach (Behaviour b in Object.FindObjectsByType<Behaviour>(FindObjectsSortMode.None))
            {
                if (b.GetType().Name == "CinemachineBrain") b.enabled = false;
            }

            session.CaptureSamplesForTests = Samples;
            long noonMs = SeasonCaptureTests.FindNoonMs(forestDir);
            WeatherState clear = WeatherDynamics.Resolve(new int[WeatherField.AttrCount]);
            session.SetSimulationTimeForTests(noonMs);
            session.PreviewClimateForTests(clear, new int[4]);
            yield return MoveAndSettle(session, forestDir, 45);
            RenderSettings.fogStartDistance = 120f;
            RenderSettings.fogEndDistance = 700f;

            var tree = session.GetComponent<ScatterField>().GetComponentsInChildren<MeshFilter>()
                .Where(m => m.transform.parent.name == "Scatter_Tree")
                .OrderBy(m => Vector3.SqrMagnitude(m.transform.position - (Vector3)session.PlayerPositionForTests))
                .First();

            // Helper to set sun elevation relative to player up
            long FindSunMs(float targetElevDeg, bool rising)
            {
                float3 up = session.DirectionForTests(session.PlayerPositionForTests);
                float target = math.sin(math.radians(targetElevDeg));
                long bestMs = noonMs;
                float bestScore = float.MaxValue;
                for (int i = 0; i < 720; i++)
                {
                    float a = i * (2f * math.PI / 720f);
                    float e = up.x * math.cos(a) + up.z * math.sin(a);
                    float r = -up.x * math.sin(a) + up.z * math.cos(a);
                    if (rising && r <= 0f) continue;
                    if (!rising && r >= 0f) continue;
                    float score = math.abs(e - target);
                    if (score < bestScore)
                    {
                        bestScore = score;
                        bestMs = (long)(a / (2.0 * math.PI) * SolarClock.DayLengthMs);
                    }
                }
                return bestMs;
            }

            IEnumerator PinSun(long targetMs)
            {
                // Keep the same season and gameplay state across lighting comparisons.
                session.AtmosphereForTests.SolarTimeForTests = targetMs;
                yield return null; // AtmosphereDriver publishes the pinned angle in LateUpdate.
                Vector3 renderedSun = Shader.GetGlobalVector("_CosmiSunDir");
                Assert.That(Vector3.Dot(renderedSun, (Vector3)SolarClock.SunDirection(targetMs)),
                    Is.GreaterThan(0.999f), "Capture sky must follow the requested solar time");
            }

            // V15: Front-lit, backlit, overcast, moonlit
            long morning = FindSunMs(22f, true);
            Vector3 fixedForward = -(Vector3)SolarClock.SunDirection(morning);
            session.PoseBacklitTreeForTests(tree.transform, fixedForward);
            yield return PinSun(FindSunMs(22f, false));
            yield return Frames(5);
            session.CaptureBacklitTreeForTests(Path.Combine(dir, "v15-frontlit.png"), tree.transform, fixedForward);
            Record("v15-frontlit.png");
            yield return PinSun(morning);
            yield return Frames(5);
            session.CaptureBacklitTreeForTests(Path.Combine(dir, "v15-backlit.png"), tree.transform, fixedForward);
            Record("v15-backlit.png");

            var overcastAttrs = new int[WeatherField.AttrCount];
            overcastAttrs[(int)WeatherAttr.Clouds] = 1000;
            overcastAttrs[(int)WeatherAttr.Fog] = 350;
            session.PreviewClimateForTests(WeatherDynamics.Resolve(overcastAttrs), new int[4]);
            yield return Frames(5);
            session.CaptureBacklitTreeForTests(Path.Combine(dir, "v15-overcast.png"), tree.transform, fixedForward);
            Record("v15-overcast.png");

            session.PreviewClimateForTests(clear, new int[4]);
            yield return PinSun(FindSunMs(-40f, false));
            yield return Frames(5);
            session.CaptureBacklitTreeForTests(Path.Combine(dir, "v15-moonlit.png"), tree.transform, fixedForward);
            Record("v15-moonlit.png");

            // V16: Root contact shadow under Soft vs Off shadows
            yield return PinSun(noonMs);
            Light dirLight = Object.FindObjectsByType<Light>(FindObjectsSortMode.None)
                .FirstOrDefault(l => l.type == LightType.Directional);
            Assert.That(dirLight, Is.Not.Null);
            Vector3 up = tree.transform.parent.up;
            Vector3 floor = tree.transform.parent.position;
            Vector3 eye = floor + Vector3.ProjectOnPlane(fixedForward, up).normalized * 3.4f + up * 1.4f;
            Vector3 focus = floor + up * 0.3f;
            var originalShadows = dirLight.shadows;
            foreach (var (quality, label) in new[] { (LightShadows.Soft, "soft"), (LightShadows.Hard, "hard"), (LightShadows.None, "noshadow") })
            {
                dirLight.shadows = quality;
                yield return Frames(4);
                string file = $"v16-{label}-roots.png";
                session.CapturePoseForTests(Path.Combine(dir, file), Vector3.Lerp(floor, eye, 0.65f) + up * 0.55f, focus, up);
                Record(file);
            }
            dirLight.shadows = originalShadows;

            // V17: Fixed-camera dapple sequence over time (4 frames) + night control
            yield return PinSun(morning);
            var breeze = new int[WeatherField.AttrCount];
            breeze[(int)WeatherAttr.Wind] = 550;
            session.PreviewClimateForTests(WeatherDynamics.Resolve(breeze), new int[4]);
            for (int f = 0; f < 4; f++)
            {
                yield return new WaitForSeconds(0.55f);
                yield return Frames(2);
                string file = $"v17-dapple-{f:00}.png";
                session.CapturePoseForTests(Path.Combine(dir, file), eye, focus, up);
                Record(file);
            }

            yield return PinSun(FindSunMs(-45f, false));
            yield return Frames(4);
            Assert.That(Shader.GetGlobalColor("_CosmiSunDisc").a, Is.LessThan(0.05f));
            session.CapturePoseForTests(Path.Combine(dir, "v17-night-control.png"), eye, focus, up);
            Record("v17-night-control.png");
            session.PreviewClimateForTests(clear, new int[4]);

            // V18: Volumetric forest dawn / noon / rain-fog / night / Off vs Pc
            AtmosphereDriver atmo = session.AtmosphereForTests;
            long dawnMs = FindSunMs(10f, true);
            atmo.VolumetricTier = VolumetricTier.Pc;
            yield return PinSun(dawnMs);
            yield return new WaitForSeconds(0.35f);
            yield return Frames(4);
            session.CaptureGroundForTests(Path.Combine(dir, "v18-dawn-pc.png"), toward, 16f, 5.5f);
            Record("v18-dawn-pc.png");

            atmo.VolumetricTier = VolumetricTier.Off;
            yield return Frames(4);
            session.CaptureGroundForTests(Path.Combine(dir, "v18-dawn-off.png"), toward, 16f, 5.5f);
            Record("v18-dawn-off.png");

            atmo.VolumetricTier = VolumetricTier.Pc;
            yield return PinSun(noonMs);
            yield return new WaitForSeconds(0.35f);
            yield return Frames(4);
            session.CaptureGroundForTests(Path.Combine(dir, "v18-noon-pc.png"), toward, 16f, 5.5f);
            Record("v18-noon-pc.png");

            session.FogMediumForTests = FogMedium.FromStrengths(0.7f, 0.8f, 0f, 0f, 0f, WeatherKind.Clear, 0f);
            yield return new WaitForSeconds(0.35f);
            yield return Frames(4);
            session.CaptureGroundForTests(Path.Combine(dir, "v18-rainfog-pc.png"), toward, 16f, 5.5f);
            Record("v18-rainfog-pc.png");

            session.FogMediumForTests = null;
            yield return PinSun(FindSunMs(-40f, false));
            yield return new WaitForSeconds(0.35f);
            yield return Frames(4);
            session.CaptureGroundForTests(Path.Combine(dir, "v18-night-pc.png"), toward, 16f, 5.5f);
            Record("v18-night-pc.png");

            var sb = new StringBuilder();
            sb.AppendLine("<!doctype html><html lang=\"zh-Hant\"><head><meta charset=\"utf-8\"><title>V09-V18 Forest Proof</title>");
            sb.AppendLine("<style>body{font-family:system-ui,sans-serif;background:#111;color:#eee;margin:20px}.grid{display:grid;grid-template-columns:repeat(auto-fill,minmax(360px,1fr));gap:12px}figure{margin:0;background:#1c1c1e;border:1px solid #333;border-radius:8px;padding:8px}img{width:100%;border-radius:4px}figcaption{font-size:12px;margin-top:6px}</style></head><body>");
            sb.AppendLine($"<h1>V09–V18 Representative Forest Proofs</h1><p>seed={seed} · verdant_planet · R={RadiusM} m · MSAA {Samples}×</p><div class=\"grid\">");
            foreach (string file in manifest)
                sb.AppendLine($"<figure><a href=\"{file}\"><img src=\"{file}\" loading=\"lazy\"></a><figcaption>{file}</figcaption></figure>");
            sb.AppendLine("</div></body></html>");
            File.WriteAllText(Path.Combine(dir, "index.html"), sb.ToString(), new UTF8Encoding(false));

            session.PreviewClimateForTests(null);
            Object.Destroy(session.gameObject);
            yield return null;
        }
    }
}
#endif
