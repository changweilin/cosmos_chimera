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
    public sealed partial class RunSession
    {
        internal PlanetRig ProbeRig => _rig;
        internal bool ProbeGlide;
        internal bool ProbeEnded => _ended;
    }

    internal sealed class VegetationPlayerProbe : MonoBehaviour
    {
        [SerializeField] private CharacterModelTable _models;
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
        /// <remarks>Pre: Windows Editor in batch mode. Post: Mono Player under Builds/V41.
        /// Side effects: creates a temporary scene and restores the project scripting backend.</remarks>
        public static void Build()
        {
            if (!Application.isBatchMode) throw new System.InvalidOperationException("Requires batch mode");
            var scene = UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene);
            var probe = new GameObject("Vegetation Probe").AddComponent<VegetationPlayerProbe>();
            probe._models = UnityEditor.AssetDatabase.LoadAssetAtPath<CharacterModelTable>(CharacterModelTableBuilder.TableAssetPath);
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
                    locationPathName = "Builds/V41/Probe.exe",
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
            string mode = System.Environment.GetEnvironmentVariable("COSMI_INPUT");
            bool input = mode == "1" || mode == "manual";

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
                        if (input)
                        {
                            // The centre of a forest stamp can be a river channel.
                            if (!TryForestPath(t.View, i, RadiusM, out forestDir, out forestRight)) continue;
                            forestSeed = s;
                            break;
                        }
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
                ("storm_run", forestSeed, Season.Autumn, forestDir, forestRight, true, false),
                ("high_altitude_glide", forestSeed, Season.Summer, forestDir, forestRight, false, true),
            };
            if (forestSeed == 0 || meadowSeed == 0) throw new System.InvalidOperationException("Missing benchmark biome");
            const string id = "chr_amemori_sumiha";
            var prefab = _models.FindPrefab(id);
            if (!prefab) throw new System.InvalidOperationException(id);
            int cycles = 1;
            string requested = System.Environment.GetEnvironmentVariable("COSMI_CYCLES");
            if (requested != null && (!int.TryParse(requested, out cycles) || cycles < 1 || cycles > 1200))
                throw new System.ArgumentOutOfRangeException("COSMI_CYCLES");
            int samples = cycles * 120;
            int weatherPeriod = cycles >= 4 && cycles % 4 == 0 ? 480 : 120;
            int clearing = weatherPeriod == 480 ? 220 : 72;
            var csv = new StringBuilder("route,frame,ms,rain,threadBytes,driveMs,toRenderMs,state,gliding,handAngle\n");
            foreach (var route in routes)
            {
                if (input && route.name != "storm_run") continue;
                if (cycles > 1 && route.name == "flower_meadow") continue;
                var session = new GameObject($"RunV40_{preset}_{route.name}").AddComponent<RunSession>();
                session.ProbeGlide = input || route.glide;
                session.Configure(copy, CombatBalance.FromJson(balanceJson),
                    (InputActionAsset)_assets[8],
                    (Material)_assets[9],
                    new RunSetup
                    {
                        CharacterModelPrefab = prefab, PlayerCharacterId = id, CharacterModels = _models,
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
                if (!input) session.SuspendCameraForTests();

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
                // The fixed-route solar clock also disables the Cinemachine brain.
                if (!input) session.SetSimulationTimeForTests(FindNoonMsForV02(route.dir));
                if (route.glide) { session.PlaceCharacterForTests(route.dir, 14f); session.AimGroundForTests(tangent, 14f, 9f); }
                else if (!input) session.AimGroundForTests(tangent, 12f, 5f);
                deadline = Time.realtimeSinceStartup + 25f;
                while (!session.TerrainSettledForTests && Time.realtimeSinceStartup < deadline) yield return null;
                if (!session.TerrainSettledForTests) throw new System.TimeoutException();
                for (int i = 0; i < 60; i++) yield return null;
                var character = session.ProbeRig.Character;
                var animator = character.GetComponentInChildren<Animator>();
                if (!animator || !animator.isHuman || !animator.runtimeAnimatorController ||
                    !character.GetComponentInChildren<SkinnedMeshRenderer>())
                    throw new System.InvalidOperationException("Missing animated player");
                var hand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
                if (input)
                {
                    yield return Drive(session, animator, samples, mode == "manual", tangent);
                    Application.Quit();
                    yield break;
                }
                bool transit = route.name == "dense_forest";
                bool run = transit || route.name == "storm_run";
                if (route.glide && !character.TryToggleGlide()) throw new System.InvalidOperationException("Cannot deploy glider");
                // Frame-stepped placement clears motor velocity. Keep the full humanoid graph
                // on the route's authored clip, including the airborne state used by the glider.
                string motion = route.glide ? "Jump" : run ? "Run" : "Idle";
                int expected = Animator.StringToHash(motion);
                int state = Animator.StringToHash("Base Layer." + motion);
                if (!animator.HasState(0, state)) throw new System.InvalidOperationException(motion);
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                void Animate()
                {
                    animator.ResetTrigger("Defeated");
                    animator.SetBool("IsGrounded", !route.glide);
                    animator.SetFloat("Speed", run ? 48f : 0f);
                    animator.Play(state, 0);
                }
                animator.Play(state, 0, 0f);
                for (int i = 0; i < 60; i++)
                {
                    if (route.glide) session.PlaceCharacterForTests(route.dir, 14f);
                    Animate();
                    yield return null;
                }
                var angles = new float[samples];
                var front = new int[WeatherField.AttrCount];
                front[(int)WeatherAttr.Clouds] = 1000;
                front[(int)WeatherAttr.Rain] = 950;
                front[(int)WeatherAttr.Wind] = 760;
                var rain = WeatherDynamics.Resolve(front);
                var clear = WeatherDynamics.Resolve(new int[WeatherField.AttrCount]);
                var wet = new[] { 650, 0, 0, 0 };
                var dry = new[] { 350, 0, 0, 0 };
                var ms = new float[samples];
                var rainLevel = new float[samples];
                var bytes = new long[samples];

                int renders = 0;
                var drive = new double[samples];
                var render = new double[samples];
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
                for (int i = 0; i < samples; i++)
                {
                    timer.Restart();
                    int phase = i % 120;
                    Animate();
                    if (run)
                    {
                        if (transit && i % weatherPeriod == 10) session.PreviewClimateForTests(rain, wet, blend: true);
                        if (transit && i % weatherPeriod == clearing) session.PreviewClimateForTests(clear, dry, blend: true);
                        float dist = phase < 60 ? phase * 0.8f : (120 - phase) * 0.8f;
                        float3 pdir = math.normalize(route.dir + tangent * (dist / RadiusM));
                        session.PlaceCharacterForTests(pdir, 1.0f);
                        session.AimGroundForTests(tangent, 12f, 5f);
                    }
                    else if (route.glide)
                    {
                        session.PlaceCharacterForTests(math.normalize(route.dir + tangent * ((i / 120 % 2 == 0 ? phase : 120 - phase) * 0.333f / RadiusM)), 14f);
                        session.AimGroundForTests(tangent, 14f, 9f);
                    }
                    drive[i] = timer.Elapsed.TotalMilliseconds;
                    yield return null;
                    if (session.ProbeEnded || character.IsGliding != route.glide || Shader.GetGlobalFloat("_CosmiPoolPoseValid") < 0.5f)
                        throw new System.InvalidOperationException($"Invalid pose/glide {route.name} {i}");
                    int observed = animator.GetCurrentAnimatorStateInfo(0).shortNameHash;
                    if (observed != expected)
                        throw new System.InvalidOperationException($"Expected {motion}, observed {observed} on frame {i}");
                    angles[i] = Quaternion.Angle(hand.rotation, character.transform.rotation);
                    ms[i] = Time.unscaledDeltaTime * 1000f;
                    rainLevel[i] = Shader.GetGlobalVector("_CosmiWeatherActive").x;
                    long now = System.GC.GetAllocatedBytesForCurrentThread();
                    bytes[i] = validCounter ? now - previous : -1;
                    previous = now;
                }
                RenderPipelineManager.beginCameraRendering -= Count;
                if (transit)
                {
                    for (int i = 0; i < samples; i += weatherPeriod)
                        if (rainLevel[i + clearing - 1] <= rainLevel[i + 10] ||
                            rainLevel[i + clearing - 1] <= rainLevel[i + weatherPeriod - 1] ||
                            (weatherPeriod == 480 && rainLevel[i + weatherPeriod - 1] > 0.01f))
                            throw new System.InvalidOperationException($"Missing weather transition at {i}");
                }
                if (renders != samples || (run && angles.Max() - angles.Min() < 1f))
                    throw new System.InvalidOperationException($"Invalid route {route.name}, renders {renders}");
                for (int i = 0; i < samples; i++)
                    csv.AppendLine(System.FormattableString.Invariant($"{route.name},{i},{ms[i]:F4},{rainLevel[i]:F3},{bytes[i]},{drive[i]:F3},{render[i]:F3},{motion},{route.glide},{angles[i]:F2}"));
                File.WriteAllText("frames.csv", csv.ToString());
                Debug.Log($"Completed {route.name}");
                Destroy(session.gameObject);
                yield return null;
                yield return null;
            }
            Application.Quit();
        }

        private static bool TryForestPath(TemplateView view, int index, float radius, out float3 start, out float3 heading)
        {
            TemplateStamp stamp = view.Stamp(index);
            heading = stamp.Right;
            for (int offset = -36; offset <= 36; offset += 12)
            {
                float3 centre = stamp.Center + stamp.Up * (offset / radius);
                for (int x = -20; x <= 20; x += 2)
                {
                    float3 d = math.normalize(centre + heading * (x / radius));
                    if (!view.TryGetStamp(d, out int id, out float weight) || id != index || weight < 0.9f ||
                        view.IsSea(d) || view.River(d) > 0f) break;
                    if (x == 20)
                    {
                        start = math.normalize(centre - heading * (18f / radius));
                        return true;
                    }
                }
            }
            start = default;
            return false;
        }

        private struct Sample
        {
            internal float Ms, Rain, Speed, Distance;
            internal int State, Next, Keys;
            internal bool Ground, Glide, Focus;
        }

        private static IEnumerator Drive(RunSession session, Animator animator, int count, bool manual, Vector3 heading)
        {
            var keyboard = manual ? Keyboard.current : InputSystem.AddDevice<Keyboard>();
            if (keyboard == null) throw new System.InvalidOperationException("Keyboard required");
            if (!manual) InputSystem.QueueStateEvent(keyboard, new UnityEngine.InputSystem.LowLevel.KeyboardState());
            for (int i = 0; i < 60; i++) yield return null;
            var character = session.ProbeRig.Character;
            var frames = new Sample[count];
            var front = new int[WeatherField.AttrCount];
            front[(int)WeatherAttr.Rain] = 900;
            front[(int)WeatherAttr.Clouds] = front[(int)WeatherAttr.Wind] = 1000;
            var storm = WeatherDynamics.Resolve(front);
            var clear = WeatherDynamics.Resolve(new int[WeatherField.AttrCount]);
            var wet = new[] { 420, 0, 0, 0 };
            var dry = new int[4];
            float elapsed = 0;
            int lastKeys = -1, lastWeather = 0;
            Vector3 origin = character.transform.position;
            bool capture = System.Environment.GetEnvironmentVariable("COSMI_PROOF") == "1";
            bool capturedRun = false, capturedGlide = false;
            for (int i = 0; i < count; i++)
            {
                int weather = (int)(elapsed / 12f) % 2;
                if (weather != lastWeather)
                    session.PreviewClimateForTests(weather == 0 ? storm : clear, weather == 0 ? wet : dry, blend: true);
                lastWeather = weather;
                float leg = elapsed % 6f;
                // Correct wind drift through WASD only. Keep the motor, collisions and follow camera live.
                Vector3 target = (int)(elapsed / 6f) % 2 == 0 ? origin + heading * 36f : origin;
                Vector3 delta = Vector3.ProjectOnPlane(target - character.transform.position, character.transform.up);
                Vector3 forward = session.ProbeRig.CameraRig.Heading;
                float z = Vector3.Dot(delta, forward);
                float x = Vector3.Dot(delta, Vector3.Cross(character.transform.up, forward));
                int keys = 0;
                if (leg < 5.4f && delta.sqrMagnitude > 1f)
                {
                    if (Mathf.Abs(z) > 0.42f * Mathf.Abs(x)) keys |= z > 0 ? 1 : 2;
                    if (Mathf.Abs(x) > 0.42f * Mathf.Abs(z)) keys |= x > 0 ? 16 : 32;
                    if (leg >= 0.65f) keys |= 4;
                }
                if (elapsed % 24f >= 12f && (leg is >= 1.5f and < 1.58f or >= 1.82f and < 1.9f))
                    keys |= 8;
                if (manual)
                {
                    keys = (keyboard.wKey.isPressed ? 1 : 0) | (keyboard.sKey.isPressed ? 2 : 0) |
                        (keyboard.dKey.isPressed ? 16 : 0) | (keyboard.aKey.isPressed ? 32 : 0) |
                        (keyboard.leftShiftKey.isPressed ? 4 : 0) | (keyboard.spaceKey.isPressed ? 8 : 0);
                }
                else if (keys != lastKeys)
                {
                    var state = new UnityEngine.InputSystem.LowLevel.KeyboardState();
                    state.Set(Key.W, (keys & 1) != 0);
                    state.Set(Key.S, (keys & 2) != 0);
                    state.Set(Key.D, (keys & 16) != 0);
                    state.Set(Key.A, (keys & 32) != 0);
                    state.Set(Key.LeftShift, (keys & 4) != 0);
                    state.Set(Key.Space, (keys & 8) != 0);
                    InputSystem.QueueStateEvent(keyboard, state);
                    lastKeys = keys;
                }
                yield return null;
                if (session.ProbeEnded) throw new System.InvalidOperationException($"Run ended at {i}");
                if (Vector3.Distance(session.CameraPositionForTests, character.transform.position) > 12f)
                    throw new System.InvalidOperationException($"Camera lost character at {i}");
                elapsed += Time.unscaledDeltaTime;
                frames[i] = new Sample
                {
                    Ms = Time.unscaledDeltaTime * 1000f, Rain = Shader.GetGlobalVector("_CosmiWeatherActive").x,
                    Speed = character.PlanarSpeed,
                    Distance = Vector3.Distance(origin, character.transform.position), Keys = keys,
                    State = animator.GetCurrentAnimatorStateInfo(0).shortNameHash,
                    Next = animator.GetNextAnimatorStateInfo(0).shortNameHash,
                    Ground = character.IsGrounded, Glide = character.IsGliding, Focus = Application.isFocused,
                };
                if (capture && !capturedRun && frames[i].Speed > 6f && elapsed > 2f)
                {
                    ScreenCapture.CaptureScreenshot("run.png");
                    capturedRun = true;
                }
                if (capture && !capturedGlide && frames[i].Glide && leg > 2.2f)
                {
                    ScreenCapture.CaptureScreenshot("glide.png");
                    capturedGlide = true;
                }
            }
            if (!manual) InputSystem.RemoveDevice(keyboard);
            var csv = new StringBuilder("ms,rain,speed,distance,keys,state,next,ground,glide,focus\n");
            foreach (Sample f in frames)
                csv.AppendLine(System.FormattableString.Invariant($"{f.Ms:F4},{f.Rain:F3},{f.Speed:F3},{f.Distance:F3},{f.Keys},{f.State},{f.Next},{f.Ground},{f.Glide},{f.Focus}"));
            File.WriteAllText("input.csv", csv.ToString());
            if (!manual && elapsed >= 24f)
            {
                int defeated = Animator.StringToHash("Defeated");
                if (frames.Any(f => f.State == defeated || f.Next == defeated) ||
                    !frames.Any(f => f.Rain < 0.01f) || !frames.Any(f => f.Rain > 0.5f && f.Speed > 5.5f && f.Ground) ||
                    !frames.Any(f => f.Glide && f.State == Animator.StringToHash("Jump")) ||
                    !frames.Any(f => f.Speed == 0f && f.State == Animator.StringToHash("Idle")) ||
                    !frames.Any(f => f.Speed > 5.5f && f.State == Animator.StringToHash("Run")))
                    throw new System.InvalidOperationException("Missing input coverage or unexpected defeat");
            }
        }
    }
}
#endif
