#if UNITY_EDITOR || COSMI_PERF
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Cosmimera.Combat;
using Cosmimera.Creatures;
using Cosmimera.GameData;
using Cosmimera.Lobby;
using Cosmimera.Planet;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace Cosmimera.Bootstrap.Demo
{
    internal sealed class VegetationPlayerProbe : MonoBehaviour
    {
        [SerializeField] private Object[] _assets;
        private const string Copy = "Assets/_Project/Data/Copy/";
        private const string Shaders = "Assets/_Project/Art/Shaders/";
        private static long FindNoonMsForV02(float3 dir)
        {
            long bestMs = 0;
            int bestElev = int.MinValue;
            for (int step = 0; step < 48; step++)
            {
                long t = (long)step * SolarClock.DayLengthMs / 48;
                int elev = SolarClock.SunElevationPermille(dir, t);
                if (elev > bestElev)
                {
                    bestElev = elev;
                    bestMs = t;
                }
            }

            return bestMs;
        }
#if UNITY_EDITOR
        /// <summary>Build the isolated Windows vegetation probe in batch mode.</summary>
        /// <remarks>Pre: Windows Editor in batch mode. Post: Mono Player under Builds/V39.
        /// Side effects: creates a temporary scene and restores the project scripting backend.</remarks>
        public static void Build()
        {
            if (!Application.isBatchMode) throw new System.InvalidOperationException("Requires batch mode");
            var scene = UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene);
            var probe = new GameObject("Vegetation Probe").AddComponent<VegetationPlayerProbe>();
            probe._assets = new[]
            {
                UnityEditor.AssetDatabase.LoadMainAssetAtPath("Assets/_Project/Data/GameDatabase.asset"),
                UnityEditor.AssetDatabase.LoadMainAssetAtPath(Copy + "balance.json"),
                UnityEditor.AssetDatabase.LoadMainAssetAtPath(Copy + "strings.json"),
                UnityEditor.AssetDatabase.LoadMainAssetAtPath(Copy + "names.json"),
                UnityEditor.AssetDatabase.LoadMainAssetAtPath(Copy + "affixes.json"),
                UnityEditor.AssetDatabase.LoadMainAssetAtPath(Copy + "region-themes.json"),
                UnityEditor.AssetDatabase.LoadMainAssetAtPath(Copy + "quest-templates.json"),
                UnityEditor.AssetDatabase.LoadMainAssetAtPath(Copy + "boss-epithets.json"),
                UnityEditor.AssetDatabase.LoadMainAssetAtPath("Assets/_Project/Settings/Input/InputSystem_Actions.inputactions"),
                UnityEditor.AssetDatabase.LoadMainAssetAtPath("Assets/_Project/Bootstrap/SandboxTerrain.mat"),
                UnityEditor.AssetDatabase.LoadMainAssetAtPath(Copy + "env-materials.json"),
                UnityEditor.AssetDatabase.LoadMainAssetAtPath(Shaders + "ToonTerrain.shader"),
                UnityEditor.AssetDatabase.LoadMainAssetAtPath(Shaders + "ToonOutlined.shader"),
                UnityEditor.AssetDatabase.LoadMainAssetAtPath(Shaders + "Stars.shader"),
                UnityEditor.AssetDatabase.LoadMainAssetAtPath(Shaders + "ToonSky.shader"),
                UnityEditor.AssetDatabase.LoadMainAssetAtPath(Shaders + "ToonGrass.shader"),
                UnityEditor.AssetDatabase.LoadMainAssetAtPath(Shaders + "ToonWater.shader"),
                UnityEditor.AssetDatabase.LoadMainAssetAtPath(Shaders + "ToonScenery.shader"),
                Shader.Find("Universal Render Pipeline/Unlit"),
                Shader.Find("Universal Render Pipeline/Lit"),
            };
            if (probe._assets.Any(asset => !asset)) throw new System.InvalidOperationException("Missing probe input");
            string path = UnityEditor.AssetDatabase.GenerateUniqueAssetPath("Assets/VegetationProbe.unity");
            var target = UnityEditor.Build.NamedBuildTarget.Standalone;
            var backend = UnityEditor.PlayerSettings.GetScriptingBackend(target);
            try
            {
                if (!UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene, path)) throw new IOException(path);
                UnityEditor.PlayerSettings.SetScriptingBackend(target, UnityEditor.ScriptingImplementation.Mono2x);
                var result = UnityEditor.BuildPipeline.BuildPlayer(new UnityEditor.BuildPlayerOptions
                {
                    scenes = new[] { path },
                    target = UnityEditor.BuildTarget.StandaloneWindows64,
                    locationPathName = "Builds/V39/Probe.exe",
                    extraScriptingDefines = new[] { "COSMI_PERF" },
                });
                if (result.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
                    throw new System.InvalidOperationException("Probe build failed");
            }
            finally
            {
                UnityEditor.PlayerSettings.SetScriptingBackend(target, backend);
                UnityEditor.AssetDatabase.DeleteAsset(path);
                UnityEditor.AssetDatabase.SaveAssets();
            }
        }
#endif
        private void OnEnable() => Application.logMessageReceived += FailOnError;
        private void OnDisable() => Application.logMessageReceived -= FailOnError;

        private static void FailOnError(string message, string trace, LogType type)
        {
            if (type == LogType.Exception || type == LogType.Error || type == LogType.Assert) Application.Quit(1);
        }

        private IEnumerator Start()
        {
            Application.runInBackground = true;
            var mon = gameObject.AddComponent<RuntimePerformanceMonitor>();
            const PerformancePreset preset = PerformancePreset.Desktop60;
            mon.ApplyPreset(preset);
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            yield return null;
            if (Screen.width != 1920 || Screen.height != 1080 || QualitySettings.names[QualitySettings.GetQualityLevel()] != "PC")
                throw new System.InvalidOperationException("Expected PC 1080p");
            Debug.Log($"Probe {SystemInfo.graphicsDeviceName} {Screen.width}x{Screen.height}");
            const float RadiusM = 640f;
            const CreatureStage Stage = CreatureStage.Adult;

            var db = (GameDatabase)_assets[0];
            var wild = new List<CreatureDef>();
            var party = new List<CreatureDef>();
            PlanetTypeDef type = null;
            foreach (GameDef d in db.All)
            {
                if (d is CreatureDef c) (c.LineId.StartsWith("starter_") ? party : wild).Add(c);
                else if (d is PlanetTypeDef t && t.Id == "verdant_planet") type = t;
            }
            party.RemoveAll(c => c.Stage != CreatureStage.Adult);
            string balanceJson = ((TextAsset)_assets[1]).text;
            Progression progression = Progression.FromJson(balanceJson);
            var copy = new DemoCopy("zh-TW", ((TextAsset)_assets[2]).text, ((TextAsset)_assets[3]).text,
                ((TextAsset)_assets[4]).text, ((TextAsset)_assets[5]).text,
                ((TextAsset)_assets[6]).text, ((TextAsset)_assets[7]).text);
            var config = new PlanetConfig(RadiusM, float3.zero);

            ulong forestSeed = 0;
            float3 forestDir = default, forestRight = default;
            for (ulong s = 1; s <= 80 && forestSeed == 0; s++)
            {
                using PlanetTemplates t = TemplatePlanner.Build(config, s, type.TerrainTags, BossDraw.SizeFor(Stage));
                for (int i = 0; i < t.StampIds.Count; i++)
                {
                    TemplateStamp st = t.View.Stamp(i);
                    if (LandformSynth.KindOf(t.StampIds[i]) == "forest" && math.abs(st.Center.y) < 0.5f && !t.View.IsSea(st.Center))
                    {
                        forestSeed = s; forestDir = st.Center; forestRight = st.Right; break;
                    }
                }
            }
            ulong meadowSeed = 0;
            float3 meadowDir = default, meadowRight = default;
            for (ulong s = 1; s <= 60 && meadowSeed == 0; s++)
            {
                using PlanetTemplates t = TemplatePlanner.Build(config, s, type.TerrainTags, BossDraw.SizeFor(Stage));
                for (int i = 0; i < t.View.Count && meadowSeed == 0; i++)
                {
                    TemplateStamp st = t.View.Stamp(i);
                    for (int gy = -12; gy <= 12 && meadowSeed == 0; gy += 2)
                    {
                        for (int gx = -12; gx <= 12 && meadowSeed == 0; gx += 2)
                        {
                            float3 d = math.normalize(st.Center + (st.Right * gx + st.Up * gy) * (st.TanHalf * 0.55f / 12f));
                            if (t.View.IsSea(d) || t.View.River(d) > 0f || t.View.Apply(d, 0f) < 3f) continue;
                            if (GrassField.MeadowAt(config, d, 1f) > 0.9f)
                            {
                                meadowSeed = s; meadowDir = d; meadowRight = st.Right;
                            }
                        }
                    }
                }
            }
            (string name, ulong seed, Season season, float3 dir, float3 right, bool storm, bool glide)[] routes =
            {
                ("dense_forest", forestSeed, Season.Summer, forestDir, forestRight, false, false),
                ("flower_meadow", meadowSeed, Season.Spring, meadowDir, meadowRight, false, false),
                ("storm_forest", forestSeed, Season.Autumn, forestDir, forestRight, true, false),
                ("high_altitude_glide", forestSeed, Season.Summer, forestDir, forestRight, false, true),
            };
            if (forestSeed == 0 || meadowSeed == 0) throw new System.InvalidOperationException("Missing benchmark biome");
            var csv = new StringBuilder("route,frame,ms,rain,threadBytes,driveMs,toRenderMs\n");
            foreach (var route in routes)
            {
                var session = new GameObject($"RunV39_{preset}_{route.name}").AddComponent<RunSession>();
                session.Configure(copy, CombatBalance.FromJson(balanceJson),
                    (InputActionAsset)_assets[8],
                    (Material)_assets[9],
                    new RunSetup
                    {
                        PlanetType = type, Seed = route.seed, Season = route.season, Radius = RadiusM, BossStage = Stage,
                        Party = party, PartyIds = Enumerable.Range(1, party.Count).ToList(),
                        PartyExp = Enumerable.Repeat(progression.XpThreshold(progression.StarterLevel), party.Count).ToList(),
                        Progression = progression, Materials = MaterialDrops.FromJson(balanceJson),
                        EnvMaterials = EnvMaterials.FromJson(((TextAsset)_assets[10]).text),
                    }, wild, _ => { }, (Shader)_assets[11],
                    (Shader)_assets[12], (Shader)_assets[13],
                    new SceneryShaders((Shader)_assets[14], (Shader)_assets[15],
                        (Shader)_assets[16], (Shader)_assets[17]));

                float deadline = Time.realtimeSinceStartup + 60f;
                while (!session.StartedForTests && Time.realtimeSinceStartup < deadline) yield return null;
                if (!session.StartedForTests) throw new System.TimeoutException();
                session.ApplyPerformancePreset(preset);
                session.SuspendCameraForTests();

                float3 cur = session.DirectionForTests(session.PlayerPositionForTests);
                for (int h = 0; h < 8 && math.dot(cur, route.dir) < 0.9999f; h++)
                {
                    float angle = math.acos(math.clamp(math.dot(cur, route.dir), -1f, 1f));
                    if (angle <= math.radians(40f)) cur = route.dir;
                    else
                    {
                        float3 axis = math.cross(cur, route.dir);
                        if (math.lengthsq(axis) < 1e-6f) axis = math.cross(cur, math.abs(cur.y) < 0.9f ? new float3(0, 1, 0) : new float3(1, 0, 0));
                        cur = math.normalize(math.mul(quaternion.AxisAngle(math.normalize(axis), math.radians(40f)), cur));
                    }
                    session.PlaceCharacterForTests(cur);
                    yield return new WaitForFixedUpdate();
                    yield return new WaitForFixedUpdate();
                }

                if (route.storm)
                {
                    var vals = new int[WeatherField.AttrCount];
                    vals[(int)WeatherAttr.Wind] = 1000;
                    vals[(int)WeatherAttr.Rain] = 900;
                    vals[(int)WeatherAttr.Clouds] = 1000;
                    session.PreviewClimateForTests(WeatherDynamics.Resolve(vals), new[] { 420, 0, 0, 0 });
                    session.SummonForCapture(WeatherKind.Thunderstorm);
                }
                else
                {
                    session.PreviewClimateForTests(WeatherDynamics.Resolve(new int[WeatherField.AttrCount]), new int[4]);
                }

                float3 tangent = math.normalize(route.right - math.dot(route.right, route.dir) * route.dir);
                session.SetSimulationTimeForTests(FindNoonMsForV02(route.dir));
                if (route.glide) { session.PlaceCharacterForTests(route.dir, 14f); session.AimGroundForTests(tangent, 14f, 9f); }
                else session.AimGroundForTests(tangent, 12f, 5f);
                deadline = Time.realtimeSinceStartup + 25f;
                while (!session.TerrainSettledForTests && Time.realtimeSinceStartup < deadline) yield return null;
                if (!session.TerrainSettledForTests) throw new System.TimeoutException();
                for (int i = 0; i < 60; i++) yield return null;
                var front = new int[WeatherField.AttrCount];
                front[(int)WeatherAttr.Clouds] = 1000;
                front[(int)WeatherAttr.Rain] = 950;
                front[(int)WeatherAttr.Wind] = 760;
                var rain = WeatherDynamics.Resolve(front);
                var clear = WeatherDynamics.Resolve(new int[WeatherField.AttrCount]);
                var wet = new[] { 650, 0, 0, 0 };
                var dry = new[] { 350, 0, 0, 0 };
                var ms = new float[120];
                var rainLevel = new float[120];
                var bytes = new long[120];
                bool transit = route.name == "dense_forest";
                int renders = 0;
                var drive = new double[120];
                var render = new double[120];
                var timer = new System.Diagnostics.Stopwatch();
                void Count(ScriptableRenderContext context, Camera camera)
                {
                    if (renders < render.Length) render[renders] = timer.Elapsed.TotalMilliseconds;
                    renders++;
                }
                RenderPipelineManager.beginCameraRendering += Count;
                long check = System.GC.GetAllocatedBytesForCurrentThread();
                System.GC.KeepAlive(new byte[64]);
                long previous = System.GC.GetAllocatedBytesForCurrentThread();
                bool validCounter = previous > check;
                for (int i = 0; i < 120; i++)
                {
                    timer.Restart();
                    if (transit)
                    {
                        if (i == 10) session.PreviewClimateForTests(rain, wet, blend: true);
                        if (i == 72) session.PreviewClimateForTests(clear, dry, blend: true);
                        float dist = i < 60 ? i * 0.8f : (120 - i) * 0.8f;
                        float3 pdir = math.normalize(route.dir + tangent * (dist / RadiusM));
                        session.PlaceCharacterForTests(pdir, 1.0f);
                        session.AimGroundForTests(tangent, 12f, 5f);
                    }
                    else if (route.glide)
                    {
                        session.PlaceCharacterForTests(math.normalize(route.dir + tangent * (i * 0.333f / RadiusM)), 14f);
                        session.AimGroundForTests(tangent, 14f, 9f);
                    }
                    drive[i] = timer.Elapsed.TotalMilliseconds;
                    yield return null;
                    ms[i] = Time.unscaledDeltaTime * 1000f;
                    rainLevel[i] = Shader.GetGlobalVector("_CosmiWeatherActive").x;
                    long now = System.GC.GetAllocatedBytesForCurrentThread();
                    bytes[i] = validCounter ? now - previous : -1;
                    previous = now;
                }
                RenderPipelineManager.beginCameraRendering -= Count;
                if (renders != 120 || (transit && rainLevel.Max() <= rainLevel[119]))
                    throw new System.InvalidOperationException($"Invalid route {route.name}, renders {renders}");
                for (int i = 0; i < 120; i++)
                    csv.AppendLine(System.FormattableString.Invariant($"{route.name},{i},{ms[i]:F4},{rainLevel[i]:F3},{bytes[i]},{drive[i]:F3},{render[i]:F3}"));
                File.WriteAllText("frames.csv", csv.ToString());
                Debug.Log($"Completed {route.name}");
                Destroy(session.gameObject);
                yield return null;
                yield return null;
            }
            Application.Quit();
        }
    }
}
#endif
