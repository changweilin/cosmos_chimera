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
using Unity.Profiling;

namespace Cosmimera.Bootstrap.Demo
{
    public sealed partial class RunSession
    {
        internal PlanetRig ProbeRig => _rig;
        internal bool ProbeGlide;
        internal IReadOnlyList<EncounterEvent> ProbeEvents => _encounter.Events;

        internal int StageOpponent(float3 direction)
        {
            // Use a local copy of a real wild encounter. Keep the source spawn in its home region.
            // Ensure the staged individual is active in the current day phase so StepWildPresence
            // does not hide it before the first engagement tick.
            DayPhase phase = _weather.PhaseAt(direction, _nowMs);
            WildInfo fallbackInfo = default;
            EncounterUnit fallbackSource = null;
            foreach (var pair in _wild)
            {
                var source = _encounter.Units[pair.Key];
                if (RoleOf(pair.Value) != SpawnRole.Normal || source.Individual?.Habit != Habit.Aggressive || source.Combatant.IsFainted)
                    continue;
                if (fallbackSource == null)
                {
                    fallbackSource = source;
                    fallbackInfo = pair.Value;
                }
                if (!WildPresence.IsActive(source.Individual.Diel, phase)) continue;
                var opponent = _encounter.AddWild(source.Def, null, direction, source.Level, source.Individual);
                _wild[opponent.Id] = new WildInfo { Spawn = pair.Value.Spawn, Level = source.Level };
                CreateView(opponent, SpawnRole.Normal);
                Debug.Log($"Opponent {opponent.Id} {source.Def.Id} diel={source.Individual.Diel} phase={phase} distance={math.distance(opponent.Position, PlayerPosition())}");
                return opponent.Id;
            }
            if (fallbackSource != null)
            {
                var srcInd = fallbackSource.Individual;
                var ind = new WildIndividual(srcInd.Niche, srcInd.Habit, DielActivity.Cathemeral,
                    srcInd.SpeedPermilleMean, srcInd.MoveMsMean, srcInd.PauseMsMean, srcInd.StreamKey, srcInd.Look);
                var opponent = _encounter.AddWild(fallbackSource.Def, null, direction, fallbackSource.Level, ind);
                _wild[opponent.Id] = new WildInfo { Spawn = fallbackInfo.Spawn, Level = fallbackSource.Level };
                CreateView(opponent, SpawnRole.Normal);
                Debug.Log($"Opponent {opponent.Id} {fallbackSource.Def.Id} diel={ind.Diel} phase={phase} (fallback from {srcInd.Diel}) distance={math.distance(opponent.Position, PlayerPosition())}");
                return opponent.Id;
            }
            throw new System.InvalidOperationException("No aggressive spawn");
        }
        internal bool ProbeEnded => _ended;
        internal float ProbeGroundAltitude(float3 dir) => _surface != null ? _surface.GroundAltitude(dir) : 0f;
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
            bool prevTimingStats = UnityEditor.PlayerSettings.enableFrameTimingStats;
            bool devBuild = System.Environment.GetEnvironmentVariable("COSMI_PROBE_DEV") == "1";
            string outputPath = devBuild ? "Builds/V41/ProbeDev.exe" : "Builds/V41/Probe.exe";
            try
            {
                if (!UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene, path)) throw new IOException(path);
                UnityEditor.PlayerSettings.SetScriptingBackend(target, UnityEditor.ScriptingImplementation.Mono2x);
                UnityEditor.PlayerSettings.enableFrameTimingStats = true;
                var result = UnityEditor.BuildPipeline.BuildPlayer(new UnityEditor.BuildPlayerOptions
                {
                    scenes = new[] { path },
                    target = UnityEditor.BuildTarget.StandaloneWindows64,
                    locationPathName = outputPath,
                    options = devBuild ? UnityEditor.BuildOptions.Development : UnityEditor.BuildOptions.None,
                    extraScriptingDefines = new[] { "COSMI_PERF" },
                });
                if (result.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
                    throw new System.InvalidOperationException("Probe build failed");
            }
            finally
            {
                UnityEditor.PlayerSettings.enableFrameTimingStats = prevTimingStats;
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
            string presetEnv = System.Environment.GetEnvironmentVariable("COSMI_PRESET");
            PerformancePreset preset = presetEnv == "SteamDeck800p"
                ? PerformancePreset.SteamDeck800p
                : PerformancePreset.Desktop60;
            mon.ApplyPreset(preset);
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            yield return null;
            if (preset == PerformancePreset.SteamDeck800p)
            {
                if (Screen.width != 1280 || Screen.height != 800 || QualitySettings.names[QualitySettings.GetQualityLevel()] != "SteamDeck")
                    throw new System.InvalidOperationException($"Expected SteamDeck 1280x800, got {Screen.width}x{Screen.height} {QualitySettings.names[QualitySettings.GetQualityLevel()]}");
            }
            else if (Screen.width != 1920 || Screen.height != 1080 || QualitySettings.names[QualitySettings.GetQualityLevel()] != "PC")
            {
                throw new System.InvalidOperationException($"Expected PC 1080p, got {Screen.width}x{Screen.height} {QualitySettings.names[QualitySettings.GetQualityLevel()]}");
            }
            Debug.Log($"Probe {preset} {SystemInfo.graphicsDeviceName} {Screen.width}x{Screen.height}");
            const float RadiusM = 640f;
            const CreatureStage Stage = CreatureStage.Adult;

            var db = (GameDatabase)_assets[0];
            string grassPlanet = System.Environment.GetEnvironmentVariable("COSMI_GRASSLAND_PLANET");
            bool grassland = !string.IsNullOrEmpty(grassPlanet);
            string bedrock = System.Environment.GetEnvironmentVariable("COSMI_BEDROCK");
            string planetId = bedrock switch
            {
                "Shelf" => "twilight_planet",
                "Range" => "storm_planet",
                null => grassland ? grassPlanet : "verdant_planet",
                _ => throw new System.ArgumentException("COSMI_BEDROCK must be Shelf or Range")
            };
            var wild = new List<CreatureDef>();
            var party = new List<CreatureDef>();
            PlanetTypeDef type = null;
            foreach (GameDef d in db.All)
            {
                if (d is CreatureDef c) (c.LineId.StartsWith("starter_") ? party : wild).Add(c);
                else if (d is PlanetTypeDef t && t.Id == planetId) type = t;
            }
            if (type == null) throw new System.ArgumentException($"Unknown planet: {planetId}");
            party.RemoveAll(c => c.Stage != CreatureStage.Adult);
            string balanceJson = ((TextAsset)_assets[1]).text;
            Progression progression = Progression.FromJson(balanceJson);
            var copy = new DemoCopy("zh-TW", ((TextAsset)_assets[2]).text, ((TextAsset)_assets[3]).text,
                ((TextAsset)_assets[4]).text, ((TextAsset)_assets[5]).text,
                ((TextAsset)_assets[6]).text, ((TextAsset)_assets[7]).text);
            var config = new PlanetConfig(RadiusM, float3.zero);
            string mode = System.Environment.GetEnvironmentVariable("COSMI_INPUT");
            bool input = mode == "1" || mode == "manual";
            bool v42 = System.Environment.GetEnvironmentVariable("COSMI_V42") == "1";
            if (bedrock != null && (grassland || input || v42))
                throw new System.ArgumentException("Bedrock requires a dedicated camera route");
            if (grassland && (!input || v42))
                throw new System.ArgumentException("COSMI_GRASSLAND_PLANET requires COSMI_INPUT=1 or manual without COSMI_V42");

            int cycles = 1;
            string requested = System.Environment.GetEnvironmentVariable("COSMI_CYCLES");
            if (requested != null && (!int.TryParse(requested, out cycles) || cycles < 1 || cycles > 1200))
                throw new System.ArgumentOutOfRangeException("COSMI_CYCLES");
            int samples = cycles * 120;
            const string id = "chr_amemori_sumiha";
            var prefab = _models.FindPrefab(id);
            if (!prefab) throw new System.InvalidOperationException(id);

            if (v42)
            {
                yield return RunV42(preset, config, type, party, wild, progression, balanceJson, copy, prefab, id, RadiusM, Stage, samples);
                Application.Quit();
                yield break;
            }

            string kind = grassland ? "grassland" : "forest";
            int routeStamp = -1;
            ulong routeSeed = bedrock == "Shelf" ? 2UL : bedrock == "Range" ? 1UL : 0UL;
            float3 routeDir = default, routeRight = default;
            for (ulong s = 1; s <= 80 && routeSeed == 0; s++)
            {
                using PlanetTemplates t = TemplatePlanner.Build(config, s, type.TerrainTags, BossDraw.SizeFor(Stage));
                for (int i = 0; i < t.StampIds.Count; i++)
                {
                    TemplateStamp st = t.View.Stamp(i);
                    if (LandformSynth.KindOf(t.StampIds[i]) == kind &&
                        (grassland || (math.abs(st.Center.y) < 0.5f && !t.View.IsSea(st.Center))))
                    {
                        if (input)
                        {
                            // A stamp's centre can be a river channel.
                            if (!TryDryPath(t.View, i, RadiusM, out routeDir, out routeRight)) continue;
                            routeStamp = i;
                            routeSeed = s;
                            break;
                        }
                        routeSeed = s; routeDir = st.Center; routeRight = st.Right; break;
                    }
                }
            }
            ulong meadowSeed = 0;
            float3 meadowDir = default, meadowRight = default;
            for (ulong s = 1; bedrock == null && !input && s <= 60 && meadowSeed == 0; s++)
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
            (string name, ulong seed, Season? season, float3 dir, float3 right, bool storm, bool glide)[] routes =
            {
                ("dense_forest", routeSeed, Season.Summer, routeDir, routeRight, false, false),
                ("flower_meadow", meadowSeed, Season.Spring, meadowDir, meadowRight, false, false),
                ("storm_forest", routeSeed, Season.Autumn, routeDir, routeRight, true, false),
                ("storm_run", routeSeed, Season.Autumn, routeDir, routeRight, true, false),
                ("high_altitude_glide", routeSeed, Season.Summer, routeDir, routeRight, false, true),
            };
            if (bedrock != null)
                routes = new[] { (bedrock, routeSeed, Seasons.ForPlanet(routeSeed, planetId), float3.zero, float3.zero, false, false) };
            if (routeSeed == 0 || (bedrock == null && !input && meadowSeed == 0))
                throw new System.InvalidOperationException($"Missing benchmark biome for {planetId} ({kind})");
            int weatherPeriod = cycles >= 4 && cycles % 4 == 0 ? 480 : 120;
            int clearing = weatherPeriod == 480 ? 220 : 72;
            var csv = new StringBuilder(FrameCsvHeader);
            foreach (var planned in routes)
            {
                var route = planned;
                if (input && route.name != "storm_run") continue;
                if (cycles > 1 && route.name == "flower_meadow") continue;
                var session = new GameObject($"RunV40_{preset}_{route.name}").AddComponent<RunSession>();
                session.ProbeGlide = input || route.glide;
                double landingStart = Time.realtimeSinceStartupAsDouble;
                session.Configure(copy, CombatBalance.FromJson(balanceJson),
                    (InputActionAsset)_assets[8],
                    (Material)_assets[9],
                    new RunSetup
                    {
                        CharacterModelPrefab = prefab, PlayerCharacterId = id, CharacterModels = _models,
                        PlanetType = type, Seed = route.seed, Radius = RadiusM, BossStage = Stage,
                        Season = grassland ? Seasons.ForPlanet(route.seed, planetId) : route.season,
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

                Transform rock = null;
                if (bedrock != null)
                {
                    rock = FindFirstObjectByType<PlanetTerrain>().transform.Find("Bedrock_" + bedrock);
                    if (!rock) throw new System.InvalidOperationException("Missing " + bedrock);
                    route.dir = math.normalize((float3)(rock.position - rock.forward * 14f));
                }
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
                    if (input) session.ProbeRig.CameraRig.ResetOrbit();
                    yield return new WaitForFixedUpdate();
                    yield return new WaitForFixedUpdate();
                }

                if (bedrock != null)
                {
                    yield return MeasureBedrock(session, rock, bedrock, samples);
                    Application.Quit();
                    yield break;
                }
                // Staged cross-planet jumps otherwise leave companions fighting at the landing site.
                if (grassland)
                {
                    session.enabled = false;
                    try
                    {
                        session.RepositionPartyForTests(route.dir);
                    }
                    finally
                    {
                        session.enabled = true;
                    }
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
#if COSMI_PERF
                var turf = session.GrassFieldForTests;
                string loading = turf ? $"Grass loading {route.name} frames={turf.BuildFrames} totalMs={turf.BuildTotalMs:F3} peakMs={turf.BuildPeakMs:F3} flowers={turf.FlowerCount} cover={turf.CoverCount}" : null;
                var scatter = session.ScatterFieldForTests;
                var meshBuilds = new bool[samples];
                var glideTrace = route.glide && System.Environment.GetEnvironmentVariable("COSMI_GPU_TRACE") == "1"
                    ? new (GpuTraceSample dwm, FrameTiming timing, bool focused)[samples] : null;
#endif
                var character = session.ProbeRig.Character;
                var animator = character.GetComponentInChildren<Animator>();
                if (!animator || !animator.isHuman || !animator.runtimeAnimatorController ||
                    !character.GetComponentInChildren<SkinnedMeshRenderer>())
                    throw new System.InvalidOperationException("Missing animated player");
                var hand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
                if (input)
                {
                    if (grassland)
                    {
                        if (LandformSynth.KindOf(session.TemplatesForTests.StampIds[routeStamp]) != kind)
                            throw new System.InvalidOperationException("Grassland route does not match live terrain");
                        foreach (int allyId in session.ActiveUnitsForTests)
                        {
                            var ally = session.UnitForTests(allyId);
                            if (!ally.Fielded || math.distance(ally.Position, session.PlayerPositionForTests) > Encounter.DisengageRadiusM)
                                throw new System.InvalidOperationException($"Party unit {allyId} missing from grassland start");
                        }
                        var grass = session.GrassFieldForTests;
                        Debug.Log($"Grassland {planetId} seed={routeSeed} stamp={routeStamp} clumps={(grass ? grass.InstanceCount : 0)} season={session.PlanetSeason}");
                    }
                    Debug.Log($"Ready ms={(Time.realtimeSinceStartupAsDouble - landingStart) * 1000:F1}");
                    yield return Drive(session, animator, samples, mode == "manual", tangent, grassland ? routeStamp : -1);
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
                var gc0 = new int[samples];
                var heapDelta = new long[samples];
                var cpuMs = new double[samples];
                var gpuMs = new double[samples];
                var presentWaitMs = new double[samples];
                var timings = new FrameTiming[1];

                int renders = 0;
                int endRenders = 0;
                var drive = new double[samples];
                var renderStart = new double[samples];
                var renderDur = new double[samples];
                var timer = new System.Diagnostics.Stopwatch();
                void CountBegin(ScriptableRenderContext context, Camera camera)
                {
                    if (renders < renderStart.Length) renderStart[renders] = timer.Elapsed.TotalMilliseconds;
                    renders++;
                }
                void CountEnd(ScriptableRenderContext context, Camera camera)
                {
                    if (endRenders < renderDur.Length) renderDur[endRenders] = timer.Elapsed.TotalMilliseconds - renderStart[endRenders];
                    endRenders++;
                }
                RenderPipelineManager.beginCameraRendering += CountBegin;
                RenderPipelineManager.endCameraRendering += CountEnd;
                using var devProf = new DevProfilers(samples);
                long check = System.GC.GetAllocatedBytesForCurrentThread();
                System.GC.KeepAlive(new byte[64]);
                long previous = System.GC.GetAllocatedBytesForCurrentThread();
                bool validCounter = previous > check;
                int prevGc0 = System.GC.CollectionCount(0);
                long prevHeap = System.GC.GetTotalMemory(false);
#if COSMI_PERF
                int firstFrame = Time.frameCount;
#endif
                for (int i = 0; i < samples; i++)
                {
                    FrameTimingManager.CaptureFrameTimings();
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
#if COSMI_PERF
                    // unscaledDeltaTime after the yield describes the frame we are about to render.
                    meshBuilds[i] = scatter && scatter.MeshBuildFrame == Time.frameCount;
#endif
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
                    int curGc0 = System.GC.CollectionCount(0);
                    gc0[i] = curGc0 - prevGc0;
                    prevGc0 = curGc0;
                    long curHeap = System.GC.GetTotalMemory(false);
                    heapDelta[i] = curHeap - prevHeap;
                    prevHeap = curHeap;
                    if (FrameTimingManager.GetLatestTimings(1, timings) > 0)
                    {
                        cpuMs[i] = timings[0].cpuFrameTime;
                        gpuMs[i] = timings[0].gpuFrameTime;
                        presentWaitMs[i] = timings[0].cpuMainThreadPresentWaitTime;
#if COSMI_PERF
                        if (glideTrace != null) glideTrace[i].timing = timings[0];
#endif
                    }
#if COSMI_PERF
                    if (glideTrace != null)
                    {
                        glideTrace[i].focused = Application.isFocused;
                        glideTrace[i].dwm.QpcNow = System.Diagnostics.Stopwatch.GetTimestamp();
                        CaptureDwmTiming(ref glideTrace[i].dwm);
                    }
#endif
                    devProf.Record(i);
                }
                RenderPipelineManager.beginCameraRendering -= CountBegin;
                RenderPipelineManager.endCameraRendering -= CountEnd;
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
                {
                    double postMs = ms[i] - renderStart[i] - renderDur[i];
                    csv.Append(System.FormattableString.Invariant($"{route.name},{i},{ms[i]:F4},{rainLevel[i]:F3},{bytes[i]},{drive[i]:F3},{renderStart[i]:F3},{renderDur[i]:F3},{postMs:F3},{cpuMs[i]:F3},{gpuMs[i]:F3},{presentWaitMs[i]:F3},{gc0[i]},{heapDelta[i]},{motion},{route.glide},{angles[i]:F2}"));
                    devProf.AppendCsv(csv, i);
                    csv.AppendLine();
                }
                File.WriteAllText("frames.csv", csv.ToString());
#if COSMI_PERF
                if (scatter)
                {
                    var builds = new StringBuilder("frame,shape,variant,ms\n");
                    foreach (var build in scatter.MeshTimings)
                        builds.AppendLine(System.FormattableString.Invariant($"{build.frame - firstFrame},{build.shape},{build.variant},{build.ms:F3}"));
                    File.WriteAllText(route.name + "-meshes.csv", builds.ToString());
                }
                if (loading != null)
                    Debug.Log($"{loading} endFrames={turf.BuildFrames} endTotalMs={turf.BuildTotalMs:F3} endFlowers={turf.FlowerCount} endCover={turf.CoverCount}");
                if (glideTrace != null)
                {
                    var trace = new StringBuilder("frame,focused,qpcNow,qpcFreq,vblank,period,refresh,dropped,frameStart,presentCalled,complete,mainMs,renderThreadMs\n");
                    for (int i = 0; i < samples; i++)
                    {
                        var (d, t, focused) = glideTrace[i];
                        trace.AppendLine(System.FormattableString.Invariant($"{i},{focused},{d.QpcNow},{System.Diagnostics.Stopwatch.Frequency},{d.DwmQpcVBlank},{d.DwmQpcPeriod},{d.DwmRefresh},{d.DwmDropped},{t.frameStartTimestamp},{t.cpuTimePresentCalled},{t.cpuTimeFrameComplete},{t.cpuMainThreadFrameTime:F3},{t.cpuRenderThreadFrameTime:F3}"));
                    }
                    File.WriteAllText("glide-trace.csv", trace.ToString());
                }
                for (int i = 0; i < samples; i++)
                    if (ms[i] > 16.67f)
                        Debug.Log($"Slow frame {route.name} index={i} ms={ms[i]:F3} meshBuild={meshBuilds[i]}");
#endif
                Debug.Log($"Completed {route.name}");
                Destroy(session.gameObject);
                yield return null;
                yield return null;
            }
            Application.Quit();
        }

        private static bool TryDryPath(TemplateView view, int index, float radius, out float3 start, out float3 heading)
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

        private struct GpuTraceSample
        {
            internal long QpcNow;
            internal double MainThreadMs, RenderThreadMs;
            internal uint SyncInterval;
            internal ulong FrameStartTs, FirstSubmitTs, PresentCalledTs, FrameCompleteTs;
            internal ulong DwmQpcVBlank, DwmQpcCompose, DwmQpcPeriod, DwmRefresh, DwmDisplayed, DwmDropped;
        }

#if UNITY_STANDALONE_WIN
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, Pack = 1)]
        private struct UnsignedRatio
        {
            public uint uiNumerator;
            public uint uiDenominator;
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, Pack = 1)]
        private struct DwmTimingInfo
        {
            public uint cbSize;
            public UnsignedRatio rateRefresh;
            public ulong qpcRefreshPeriod;
            public UnsignedRatio rateCompose;
            public ulong qpcVBlank;
            public ulong cRefresh;
            public uint cDXRefresh;
            public ulong qpcCompose;
            public ulong cFrame;
            public uint cDXPresent;
            public ulong cRefreshFrame;
            public ulong cFrameSubmitted;
            public uint cDXPresentSubmitted;
            public ulong cFrameConfirmed;
            public uint cDXPresentConfirmed;
            public ulong cRefreshConfirmed;
            public uint cDXRefreshConfirmed;
            public ulong cFramesLate;
            public uint cFramesOutstanding;
            public ulong cFrameDisplayed;
            public ulong qpcFrameDisplayed;
            public ulong cRefreshFrameDisplayed;
            public ulong cFrameComplete;
            public ulong qpcFrameComplete;
            public ulong cFramePending;
            public ulong qpcFramePending;
            public ulong cFramesDisplayed;
            public ulong cFramesComplete;
            public ulong cFramesPending;
            public ulong cFramesAvailable;
            public ulong cFramesDropped;
            public ulong cFramesMissed;
            public ulong cRefreshNextDisplayed;
            public ulong cRefreshNextPresented;
            public ulong cRefreshesDisplayed;
            public ulong cRefreshesPresented;
            public ulong cRefreshStarted;
            public ulong cPixelsReceived;
            public ulong cPixelsDrawn;
            public ulong cBuffersEmpty;
        }

        [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
        private static extern int DwmGetCompositionTimingInfo(System.IntPtr hwnd, ref DwmTimingInfo pTimingInfo);

        private static readonly uint DwmTimingInfoSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<DwmTimingInfo>();

        private static void CaptureDwmTiming(ref GpuTraceSample sample)
        {
            var info = new DwmTimingInfo { cbSize = DwmTimingInfoSize };
            if (DwmGetCompositionTimingInfo(System.IntPtr.Zero, ref info) == 0)
            {
                sample.DwmQpcVBlank = info.qpcVBlank;
                sample.DwmQpcCompose = info.qpcCompose;
                sample.DwmQpcPeriod = info.qpcRefreshPeriod;
                sample.DwmRefresh = info.cRefresh;
                sample.DwmDisplayed = info.cFramesDisplayed;
                sample.DwmDropped = info.cFramesDropped;
            }
        }
#else
        private static void CaptureDwmTiming(ref GpuTraceSample sample) { }
#endif

        private struct Sample
        {
            internal float Ms, Rain, Speed, Distance;
            internal double ToRenderMs, RenderMs, PostRenderMs, CpuMs, GpuMs, PresentWaitMs;
            internal int State, Next, Keys, Gc0;
            internal long HeapDelta;
            internal bool Ground, Glide, Focus;
        }

        private const string BaseFrameCsvHeader = "route,frame,ms,rain,threadBytes,driveMs,toRenderMs,renderMs,postRenderMs,cpuMs,gpuMs,presentWaitMs,gc0,heapDeltaBytes,state,gliding,handAngle";
        private const string BaseInputCsvHeader = "ms,rain,speed,distance,keys,state,next,ground,glide,focus,toRenderMs,renderMs,postRenderMs,cpuMs,gpuMs,presentWaitMs,gc0,heapDeltaBytes";
#if DEVELOPMENT_BUILD
        private const string DevCsvSuffix = ",gcAllocBytes,gcCollectMs,simMs,grassBuildMs,grassRebatchMs,scatterDrainMs,scatterLateMs,farUpdateMs,floorRefreshMs,physicsMs,behUpdMs,lateUpdMs,meshForMs,grassCellMs,inputMs,animEndMs,canvasMs";
        private const string FrameCsvHeader = BaseFrameCsvHeader + DevCsvSuffix + "\n";
        private const string InputCsvHeader = BaseInputCsvHeader + DevCsvSuffix + "\n";

        private sealed class DevProfilers : System.IDisposable
        {
            private readonly ProfilerRecorder _gcAlloc, _gcCollect, _sim, _grassBuild, _grassRebatch, _scatterDrain, _scatterLate, _farUpdate, _floorRefresh, _physics;
            private readonly ProfilerRecorder _behUpd, _lateUpd, _meshFor, _grassCell, _input, _animEnd, _canvas;
            private readonly long[] _bAlloc;
            private readonly double[] _bCollect, _bSim, _bGrassBuild, _bGrassRebatch, _bScatterDrain, _bScatterLate, _bFarUpdate, _bFloorRefresh, _bPhysics;
            private readonly double[] _bBehUpd, _bLateUpd, _bMeshFor, _bGrassCell, _bInput, _bAnimEnd, _bCanvas;

            internal DevProfilers(int count)
            {
                _gcAlloc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
                _gcCollect = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC.Collect");
                _sim = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "RunSession.Simulation");
                _grassBuild = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "GrassField.BuildPending");
                _grassRebatch = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "GrassField.Rebatch");
                _scatterDrain = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "ScatterField.DrainPending");
                _scatterLate = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "ScatterField.LateUpdate");
                _farUpdate = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "FarScenery.Update");
                _floorRefresh = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "ForestFloor.Refresh");
                _physics = ProfilerRecorder.StartNew(ProfilerCategory.Physics, "FixedUpdate.PhysicsFixedUpdate");
                _behUpd = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "BehaviourUpdate");
                _lateUpd = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "LateBehaviourUpdate");
                _meshFor = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "ScatterField.MeshFor");
                _grassCell = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "GrassField.BuildCell");
                _input = ProfilerRecorder.StartNew(ProfilerCategory.Input, "InputSystem.Update");
                _animEnd = ProfilerRecorder.StartNew(ProfilerCategory.Animation, "PreLateUpdate.DirectorUpdateAnimationEnd");
                _canvas = ProfilerRecorder.StartNew(ProfilerCategory.Gui, "PostLateUpdate.PlayerUpdateCanvases");
                _bAlloc = new long[count];
                _bCollect = new double[count];
                _bSim = new double[count];
                _bGrassBuild = new double[count];
                _bGrassRebatch = new double[count];
                _bScatterDrain = new double[count];
                _bScatterLate = new double[count];
                _bFarUpdate = new double[count];
                _bFloorRefresh = new double[count];
                _bPhysics = new double[count];
                _bBehUpd = new double[count];
                _bLateUpd = new double[count];
                _bMeshFor = new double[count];
                _bGrassCell = new double[count];
                _bInput = new double[count];
                _bAnimEnd = new double[count];
                _bCanvas = new double[count];
            }

            internal void Record(int i)
            {
                _bAlloc[i] = _gcAlloc.LastValue;
                _bCollect[i] = _gcCollect.LastValue * 1e-6;
                _bSim[i] = _sim.LastValue * 1e-6;
                _bGrassBuild[i] = _grassBuild.LastValue * 1e-6;
                _bGrassRebatch[i] = _grassRebatch.LastValue * 1e-6;
                _bScatterDrain[i] = _scatterDrain.LastValue * 1e-6;
                _bScatterLate[i] = _scatterLate.LastValue * 1e-6;
                _bFarUpdate[i] = _farUpdate.LastValue * 1e-6;
                _bFloorRefresh[i] = _floorRefresh.LastValue * 1e-6;
                _bPhysics[i] = _physics.LastValue * 1e-6;
                _bBehUpd[i] = _behUpd.LastValue * 1e-6;
                _bLateUpd[i] = _lateUpd.LastValue * 1e-6;
                _bMeshFor[i] = _meshFor.LastValue * 1e-6;
                _bGrassCell[i] = _grassCell.LastValue * 1e-6;
                _bInput[i] = _input.LastValue * 1e-6;
                _bAnimEnd[i] = _animEnd.LastValue * 1e-6;
                _bCanvas[i] = _canvas.LastValue * 1e-6;
            }

            internal void AppendCsv(StringBuilder sb, int i)
            {
                sb.Append(System.FormattableString.Invariant($",{_bAlloc[i]},{_bCollect[i]:F3},{_bSim[i]:F3},{_bGrassBuild[i]:F3},{_bGrassRebatch[i]:F3},{_bScatterDrain[i]:F3},{_bScatterLate[i]:F3},{_bFarUpdate[i]:F3},{_bFloorRefresh[i]:F3},{_bPhysics[i]:F3},{_bBehUpd[i]:F3},{_bLateUpd[i]:F3},{_bMeshFor[i]:F3},{_bGrassCell[i]:F3},{_bInput[i]:F3},{_bAnimEnd[i]:F3},{_bCanvas[i]:F3}"));
            }

            public void Dispose()
            {
                _gcAlloc.Dispose();
                _gcCollect.Dispose();
                _sim.Dispose();
                _grassBuild.Dispose();
                _grassRebatch.Dispose();
                _scatterDrain.Dispose();
                _scatterLate.Dispose();
                _farUpdate.Dispose();
                _floorRefresh.Dispose();
                _physics.Dispose();
                _behUpd.Dispose();
                _lateUpd.Dispose();
                _meshFor.Dispose();
                _grassCell.Dispose();
                _input.Dispose();
                _animEnd.Dispose();
                _canvas.Dispose();
            }
        }
#else
        private const string RenderColumns = ",drawCalls,shadowCasters,triangles\n";
        private const string FrameCsvHeader = BaseFrameCsvHeader + RenderColumns;
        private const string InputCsvHeader = BaseInputCsvHeader + RenderColumns;

        private readonly struct DevProfilers : System.IDisposable
        {
            private readonly ProfilerRecorder _draws, _casters, _triangles;
            private readonly (long draws, long casters, long triangles)[] _samples;

            internal DevProfilers(int count)
            {
                _samples = new (long, long, long)[count];
                _draws = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
                _casters = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Shadow Casters Count");
                _triangles = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            }

            internal void Record(int i) => _samples[i] = (_draws.LastValue, _casters.LastValue, _triangles.LastValue);

            internal void AppendCsv(StringBuilder sb, int i)
            {
                var sample = _samples[i];
                sb.Append(',').Append(sample.draws).Append(',').Append(sample.casters).Append(',').Append(sample.triangles);
            }

            /// <summary>Release frame counters.</summary>
            /// <remarks>Pre: constructed. Post: recording stopped. Side effects: releases profiler handles.</remarks>
            public void Dispose()
            {
                _draws.Dispose();
                _casters.Dispose();
                _triangles.Dispose();
            }
        }
#endif

        private static IEnumerator MeasureBedrock(RunSession session, Transform rock, string kind, int count)
        {
            float3 centre = rock.position, forward = rock.forward;
            bool near = kind == "Shelf";
            float3 up = math.normalize(near ? centre : centre - forward * 14f);
            float3 right = math.cross(up, forward);
            if (near) session.PlaceCharacterForTests(math.normalize(centre + right * 3f - forward * 9f), 8f);
            float3 eye = near ? centre + right * 13f - forward * 12f + up * 6f
                : centre - forward * 78f + up * 12f + right * 21f;
            float3 look = near ? centre + right * 4f - forward * 4f + up * 8f
                : centre + up * 11.7f + right * 8f;
            var camera = session.StormCameraForTests;
            camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(look - eye, up));
            session.SyncSkyForTests();
            var timing = new FrameTiming[1];
            var frames = new FrameTiming[count];
            float deadline = Time.realtimeSinceStartup + 60f;
            for (int i = 0; i < 180 || !session.TerrainSettledForTests; i++)
            {
                if (Time.realtimeSinceStartup > deadline) throw new System.TimeoutException("Bedrock warmup");
                FrameTimingManager.CaptureFrameTimings();
                yield return null;
            }
            int valid = 0;
            for (int i = 0; i < count * 2 && valid < count; i++)
            {
                FrameTimingManager.CaptureFrameTimings();
                yield return null;
                if (FrameTimingManager.GetLatestTimings(1, timing) == 0 || !(timing[0].gpuFrameTime > 0)) continue;
                if (valid > 0 && timing[0].frameStartTimestamp <= frames[valid - 1].frameStartTimestamp) continue;
                frames[valid++] = timing[0];
            }
            bool visible = rock.GetComponent<MeshRenderer>().isVisible;
            float drift = math.distance(eye, camera.transform.position);
            if (valid != count || session.ProbeEnded || !camera.enabled || !visible || drift > 0.01f)
                throw new System.InvalidOperationException($"{kind} GPU {valid}/{count}, ended={session.ProbeEnded}, visible={visible}, drift={drift}");
            var csv = new StringBuilder("timestamp,gpuMs,cpuMs\n");
            foreach (var f in frames)
                csv.AppendLine(System.FormattableString.Invariant($"{f.frameStartTimestamp},{f.gpuFrameTime:F6},{f.cpuFrameTime:F6}"));
            File.WriteAllText(kind + ".csv", csv.ToString());
            session.CapturePoseForTests(kind + ".png", eye, look, up);
            Debug.Log($"Completed {kind} v{SceneryMeshes.FormationGeneratorVersion} {valid} GPU frames");
        }

        private static IEnumerator Drive(RunSession session, Animator animator, int count, bool manual, Vector3 heading, int grassStamp)
        {
            var keyboard = manual ? Keyboard.current : InputSystem.AddDevice<Keyboard>();
            if (keyboard == null) throw new System.InvalidOperationException("Keyboard required");
            if (!manual) InputSystem.QueueStateEvent(keyboard, new UnityEngine.InputSystem.LowLevel.KeyboardState());
            for (int i = 0; i < 60; i++) yield return null;
            var character = session.ProbeRig.Character;
            bool combat = System.Environment.GetEnvironmentVariable("COSMI_COMBAT") == "1";
            if (combat && (manual || grassStamp < 0))
                throw new System.ArgumentException("COSMI_COMBAT requires an automated grassland run");
            int opponent = combat ? session.StageOpponent(math.normalize((float3)(character.transform.position + heading * 4f))) : -1;
            int cast = -1, hit = -1;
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
            bool gpuTrace = System.Environment.GetEnvironmentVariable("COSMI_GPU_TRACE") == "1";
            var gpuSamples = gpuTrace ? new GpuTraceSample[count] : null;
            bool capturedRun = false, capturedGlide = false;
            var timer = new System.Diagnostics.Stopwatch();
            var timings = new FrameTiming[1];
            double curToRender = 0, curRenderDur = 0;
            void CountBegin(ScriptableRenderContext context, Camera camera) => curToRender = timer.Elapsed.TotalMilliseconds;
            void CountEnd(ScriptableRenderContext context, Camera camera) => curRenderDur = timer.Elapsed.TotalMilliseconds - curToRender;
            RenderPipelineManager.beginCameraRendering += CountBegin;
            RenderPipelineManager.endCameraRendering += CountEnd;
            using var devProf = new DevProfilers(count);
            int prevGc0 = System.GC.CollectionCount(0);
            long prevHeap = System.GC.GetTotalMemory(false);
            var sampleStart = System.DateTime.UtcNow;
            for (int i = 0; i < count; i++)
            {
                FrameTimingManager.CaptureFrameTimings();
                timer.Restart();
                curToRender = 0;
                curRenderDur = 0;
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
                if (combat) keys = 0;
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
                if (combat)
                {
                    var events = session.ProbeEvents;
                    for (int j = 0; j < events.Count; j++)
                    {
                        var ev = events[j];
                        if (ev.SourceId != opponent && ev.TargetId != opponent) continue;
                        if (cast < 0 && ev.Kind == EncounterEventKind.Cast) cast = i;
                        if (hit < 0 && ev.Kind == EncounterEventKind.Hit) hit = i;
                    }
                }
                if (session.ProbeEnded) throw new System.InvalidOperationException($"Run ended at {i}");
                if (grassStamp >= 0 &&
                    (!session.TemplatesForTests.View.TryGetStamp(session.DirectionForTests(session.PlayerPositionForTests),
                        out int stamp, out float weight) || stamp != grassStamp || weight < 0.9f))
                    throw new System.InvalidOperationException($"Left grassland at frame {i}");
                if (Vector3.Distance(session.CameraPositionForTests, character.transform.position) > 12f)
                    throw new System.InvalidOperationException($"Camera lost character at {i}");
                float frameMs = Time.unscaledDeltaTime * 1000f;
                elapsed += Time.unscaledDeltaTime;
                int curGc0 = System.GC.CollectionCount(0);
                int gc0Delta = curGc0 - prevGc0;
                prevGc0 = curGc0;
                long curHeap = System.GC.GetTotalMemory(false);
                long heapDelta = curHeap - prevHeap;
                prevHeap = curHeap;
                double cpuMs = 0, gpuMs = 0, presentWaitMs = 0;
                if (FrameTimingManager.GetLatestTimings(1, timings) > 0)
                {
                    cpuMs = timings[0].cpuFrameTime;
                    gpuMs = timings[0].gpuFrameTime;
                    presentWaitMs = timings[0].cpuMainThreadPresentWaitTime;
                    if (gpuSamples != null)
                    {
                        gpuSamples[i].MainThreadMs = timings[0].cpuMainThreadFrameTime;
                        gpuSamples[i].RenderThreadMs = timings[0].cpuRenderThreadFrameTime;
                        gpuSamples[i].SyncInterval = timings[0].syncInterval;
                        gpuSamples[i].FrameStartTs = timings[0].frameStartTimestamp;
                        gpuSamples[i].FirstSubmitTs = timings[0].firstSubmitTimestamp;
                        gpuSamples[i].PresentCalledTs = timings[0].cpuTimePresentCalled;
                        gpuSamples[i].FrameCompleteTs = timings[0].cpuTimeFrameComplete;
                    }
                }
                if (gpuSamples != null)
                {
                    gpuSamples[i].QpcNow = System.Diagnostics.Stopwatch.GetTimestamp();
                    CaptureDwmTiming(ref gpuSamples[i]);
                }
                devProf.Record(i);
                frames[i] = new Sample
                {
                    Ms = frameMs, Rain = Shader.GetGlobalVector("_CosmiWeatherActive").x,
                    Speed = character.PlanarSpeed,
                    Distance = Vector3.Distance(origin, character.transform.position), Keys = keys,
                    State = animator.GetCurrentAnimatorStateInfo(0).shortNameHash,
                    Next = animator.GetNextAnimatorStateInfo(0).shortNameHash,
                    Ground = character.IsGrounded, Glide = character.IsGliding, Focus = Application.isFocused,
                    ToRenderMs = curToRender, RenderMs = curRenderDur, PostRenderMs = frameMs - curToRender - curRenderDur,
                    CpuMs = cpuMs, GpuMs = gpuMs, PresentWaitMs = presentWaitMs,
                    Gc0 = gc0Delta, HeapDelta = heapDelta,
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
            RenderPipelineManager.beginCameraRendering -= CountBegin;
            RenderPipelineManager.endCameraRendering -= CountEnd;
            Debug.Log($"Sampling {sampleStart.ToLocalTime():yyyy/MM/dd HH:mm:ss.fff}");
            if (combat) Debug.Log($"Combat cast={cast} hit={hit}");
            if (!manual) InputSystem.RemoveDevice(keyboard);
            var csv = new StringBuilder(InputCsvHeader);
            for (int i = 0; i < frames.Length; i++)
            {
                Sample f = frames[i];
                csv.Append(System.FormattableString.Invariant($"{f.Ms:F4},{f.Rain:F3},{f.Speed:F3},{f.Distance:F3},{f.Keys},{f.State},{f.Next},{f.Ground},{f.Glide},{f.Focus},{f.ToRenderMs:F3},{f.RenderMs:F3},{f.PostRenderMs:F3},{f.CpuMs:F3},{f.GpuMs:F3},{f.PresentWaitMs:F3},{f.Gc0},{f.HeapDelta}"));
                devProf.AppendCsv(csv, i);
                csv.AppendLine();
            }
            File.WriteAllText("input.csv", csv.ToString());
            if (gpuSamples != null)
            {
                var gcsv = new StringBuilder("frame,qpcNow,qpcFreq,ms,cpuMs,gpuMs,mainThreadMs,renderThreadMs,presentWaitMs,syncInterval,frameStartTs,firstSubmitTs,presentCalledTs,frameCompleteTs,dwmQpcVBlank,dwmQpcCompose,dwmQpcPeriod,dwmRefresh,dwmDisplayed,dwmDropped\n");
                long qpcFreq = System.Diagnostics.Stopwatch.Frequency;
                for (int i = 0; i < frames.Length; i++)
                {
                    Sample f = frames[i];
                    GpuTraceSample g = gpuSamples[i];
                    gcsv.Append(System.FormattableString.Invariant($"{i},{g.QpcNow},{qpcFreq},{f.Ms:F4},{f.CpuMs:F3},{f.GpuMs:F3},{g.MainThreadMs:F3},{g.RenderThreadMs:F3},{f.PresentWaitMs:F3},{g.SyncInterval},{g.FrameStartTs},{g.FirstSubmitTs},{g.PresentCalledTs},{g.FrameCompleteTs},{g.DwmQpcVBlank},{g.DwmQpcCompose},{g.DwmQpcPeriod},{g.DwmRefresh},{g.DwmDisplayed},{g.DwmDropped}\n"));
                }
                File.WriteAllText("gpu-trace.csv", gcsv.ToString());
            }
            if (combat && (cast < 0 || hit < 0))
                throw new System.InvalidOperationException("Missing close-range cast or hit");
            if (!manual && !combat && elapsed >= 24f)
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

        private IEnumerator RunV42(
            PerformancePreset preset, PlanetConfig config, PlanetTypeDef type,
            List<CreatureDef> party, List<CreatureDef> wild, Progression progression,
            string balanceJson, DemoCopy copy, GameObject prefab, string charId,
            float radiusM, CreatureStage stage, int samples)
        {
            ulong coastSeed = 0;
            float3 shoreDir = default, seaTangent = default;
            for (ulong s = 1; s <= 80 && coastSeed == 0; s++)
            {
                using PlanetTemplates t = TemplatePlanner.Build(config, s, type.TerrainTags, BossDraw.SizeFor(stage));
                for (int i = 0; i < t.StampIds.Count && coastSeed == 0; i++)
                {
                    if (LandformSynth.KindOf(t.StampIds[i]) != "forest") continue;
                    TemplateStamp st = t.View.Stamp(i);
                    for (int gy = -10; gy <= 10 && coastSeed == 0; gy += 2)
                    {
                        for (int gx = -10; gx <= 10 && coastSeed == 0; gx += 2)
                        {
                            float3 d = math.normalize(st.Center + (st.Right * gx + st.Up * gy) * (st.TanHalf * 0.6f / 10f));
                            if (t.View.IsSea(d) || t.View.River(d) > 0f) continue;
                            float alt = t.View.Apply(d, 0f);
                            if (alt < PlanetLook.SeaLevelM + 0.25f || alt > PlanetLook.SeaLevelM + 3.0f) continue;
                            for (int a = 0; a < 8; a++)
                            {
                                float ang = a * (math.PI * 0.25f);
                                float3 h = math.normalize(st.Right * math.cos(ang) + st.Up * math.sin(ang));
                                h = math.normalize(h - math.dot(h, d) * d);
                                float3 nearSea = math.normalize(d + h * (10f / radiusM));
                                float3 midSea = math.normalize(d + h * (16f / radiusM));
                                if (t.View.IsSea(nearSea) && t.View.IsSea(midSea))
                                {
                                    coastSeed = s; shoreDir = d; seaTangent = h; break;
                                }
                            }
                        }
                    }
                }
            }
            if (coastSeed == 0)
            {
                for (ulong s = 1; s <= 80 && coastSeed == 0; s++)
                {
                    using PlanetTemplates t = TemplatePlanner.Build(config, s, type.TerrainTags, BossDraw.SizeFor(stage));
                    for (int i = 0; i < t.View.Count && coastSeed == 0; i++)
                    {
                        TemplateStamp st = t.View.Stamp(i);
                        for (int gy = -10; gy <= 10 && coastSeed == 0; gy += 2)
                        {
                            for (int gx = -10; gx <= 10 && coastSeed == 0; gx += 2)
                            {
                                float3 d = math.normalize(st.Center + (st.Right * gx + st.Up * gy) * (st.TanHalf * 0.65f / 10f));
                                if (t.View.IsSea(d) || t.View.River(d) > 0f) continue;
                                float alt = t.View.Apply(d, 0f);
                                if (alt < PlanetLook.SeaLevelM + 0.25f || alt > PlanetLook.SeaLevelM + 3.0f) continue;
                                for (int a = 0; a < 8; a++)
                                {
                                    float ang = a * (math.PI * 0.25f);
                                    float3 h = math.normalize(st.Right * math.cos(ang) + st.Up * math.sin(ang));
                                    h = math.normalize(h - math.dot(h, d) * d);
                                    if (t.View.IsSea(math.normalize(d + h * (10f / radiusM))) &&
                                        t.View.IsSea(math.normalize(d + h * (16f / radiusM))))
                                    {
                                        coastSeed = s; shoreDir = d; seaTangent = h; break;
                                    }
                                }
                            }
                        }
                    }
                }
            }
            if (coastSeed == 0) throw new System.InvalidOperationException("Missing coastal forest biome for V42");
            bool proof = System.Environment.GetEnvironmentVariable("COSMI_PROOF") == "1";
            (string name, int clouds, int rain, int snow, int wind, bool thunderstorm, bool withElements)[] routes =
            {
                ("v42_cloudy_elements", 460, 0, 0, 400, false, true),
                ("v42_rain_elements", 915, 950, 0, 760, true, true),
                ("v42_snow_elements", 915, 0, 950, 550, false, true),
                ("v42_rain_sky_only", 915, 950, 0, 760, true, false),
            };
            var csv = new StringBuilder(FrameCsvHeader);
            foreach (var route in routes)
            {
                var session = new GameObject($"RunV42_{preset}_{route.name}").AddComponent<RunSession>();
                session.Configure(copy, CombatBalance.FromJson(balanceJson),
                    (InputActionAsset)_assets[8],
                    (Material)_assets[9],
                    new RunSetup
                    {
                        CharacterModelPrefab = prefab, PlayerCharacterId = charId, CharacterModels = _models,
                        PlanetType = type, Seed = coastSeed, Season = Season.Summer, Radius = radiusM, BossStage = stage,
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
                for (int h = 0; h < 8 && math.dot(cur, shoreDir) < 0.9999f; h++)
                {
                    float angle = math.acos(math.clamp(math.dot(cur, shoreDir), -1f, 1f));
                    if (angle <= math.radians(40f)) cur = shoreDir;
                    else
                    {
                        float3 axis = math.cross(cur, shoreDir);
                        if (math.lengthsq(axis) < 1e-6f) axis = math.cross(cur, math.abs(cur.y) < 0.9f ? new float3(0, 1, 0) : new float3(1, 0, 0));
                        cur = math.normalize(math.mul(quaternion.AxisAngle(math.normalize(axis), math.radians(40f)), cur));
                    }
                    session.PlaceCharacterForTests(cur);
                    session.ProbeRig.CameraRig.ResetOrbit();
                    yield return new WaitForFixedUpdate();
                    yield return new WaitForFixedUpdate();
                }

                var vals = new int[WeatherField.AttrCount];
                vals[(int)WeatherAttr.Clouds] = route.clouds;
                vals[(int)WeatherAttr.Rain] = route.rain;
                vals[(int)WeatherAttr.Snow] = route.snow;
                vals[(int)WeatherAttr.Wind] = route.wind;
                int[] cover = route.rain > 0 ? new[] { 420, 0, 0, 0 } : route.snow > 0 ? new[] { 0, 420, 0, 0 } : new int[4];
                session.PreviewClimateForTests(WeatherDynamics.Resolve(vals), cover);
                if (route.thunderstorm) session.SummonForCapture(WeatherKind.Thunderstorm);
                session.SetSimulationTimeForTests(FindNoonMsForV02(shoreDir));

                float3 lateral = math.normalize(math.cross(shoreDir, seaTangent));
                float3 camDir = math.normalize(shoreDir - seaTangent * (7f / radiusM));
                float3 lookDir = math.normalize(shoreDir + seaTangent * (12f / radiusM));
                float shoreAlt = session.ProbeGroundAltitude(shoreDir);
                float3 camPos = config.ToWorld(camDir, math.max(shoreAlt, PlanetLook.SeaLevelM) + 4.4f);
                float3 lookPos = config.ToWorld(lookDir, PlanetLook.SeaLevelM + 2.4f);
                Camera cam = session.ProbeRig.Camera;
                cam.transform.SetPositionAndRotation(camPos, Quaternion.LookRotation(lookPos - camPos, shoreDir));

                deadline = Time.realtimeSinceStartup + 25f;
                while (!session.TerrainSettledForTests && Time.realtimeSinceStartup < deadline) yield return null;
                if (!session.TerrainSettledForTests) throw new System.TimeoutException();

                ChemistryEngine chem = null;
                ChemistryView chemView = null;
                if (route.withElements)
                {
                    chem = new ChemistryEngine();
                    long exp = 600_000L;
                    // 3 ice bridges over visible water, 3 puddles and 3 updrafts on the shore bank.
                    chem.TryFreezeWater(in config, math.normalize(shoreDir + seaTangent * (12f / radiusM) - lateral * (4.2f / radiusM)), 2.5f, exp);
                    chem.TryFreezeWater(in config, math.normalize(shoreDir + seaTangent * (14f / radiusM)), 2.7f, exp);
                    chem.TryFreezeWater(in config, math.normalize(shoreDir + seaTangent * (12f / radiusM) + lateral * (4.2f / radiusM)), 2.5f, exp);
                    chem.TrySpawnPuddle(in config, math.normalize(shoreDir + seaTangent * (2.5f / radiusM) - lateral * (3.8f / radiusM)), 2.3f, exp);
                    chem.TrySpawnPuddle(in config, math.normalize(shoreDir + seaTangent * (3.5f / radiusM)), 2.6f, exp);
                    chem.TrySpawnPuddle(in config, math.normalize(shoreDir + seaTangent * (2.5f / radiusM) + lateral * (3.8f / radiusM)), 2.3f, exp);
                    chem.RefreshUpdraft(1L, math.normalize(shoreDir + seaTangent * (6f / radiusM) - lateral * (5.2f / radiusM)), 2.8f, exp);
                    chem.RefreshUpdraft(2L, math.normalize(shoreDir + seaTangent * (7f / radiusM) + lateral * (0.2f / radiusM)), 3.0f, exp);
                    chem.RefreshUpdraft(3L, math.normalize(shoreDir + seaTangent * (6f / radiusM) + lateral * (5.2f / radiusM)), 2.8f, exp);
                    chemView = new ChemistryView(session.transform);
                }

                try
                {
                    BattleRing ring = default;
                    System.Func<float3, float> altFn = session.ProbeGroundAltitude;
                    for (int i = 0; i < 60; i++)
                    {
                        cam.transform.SetPositionAndRotation(camPos, Quaternion.LookRotation(lookPos - camPos, shoreDir));
                        if (chemView != null)
                            chemView.Sync(chem.ActiveIceBridges, chem.ActiveUpdrafts, chem.ActiveWaterPuddles,
                                chem.ActiveSteamClouds, chem.ActiveConductionArcs, chem.ActiveRefractionBeams,
                                chem.ActiveReactionBursts, in ring, in config, altFn, seaTangent, false, 100L + i * 16L, 0.016f);
                        yield return null;
                    }

                    var ms = new float[samples];
                    var rainLevel = new float[samples];
                    var gc0 = new int[samples];
                    var heapDelta = new long[samples];
                    var drive = new double[samples];
                    var renderStart = new double[samples];
                    var renderDur = new double[samples];
                    var cpuMs = new double[samples];
                    var gpuMs = new double[samples];
                    var presentWaitMs = new double[samples];
                    var timings = new FrameTiming[1];
                    int renders = 0, endRenders = 0;
                    var timer = new System.Diagnostics.Stopwatch();
                    void CountBegin(ScriptableRenderContext context, Camera camera)
                    {
                        if (renders < renderStart.Length) renderStart[renders] = timer.Elapsed.TotalMilliseconds;
                        renders++;
                    }
                    void CountEnd(ScriptableRenderContext context, Camera camera)
                    {
                        if (endRenders < renderDur.Length) renderDur[endRenders] = timer.Elapsed.TotalMilliseconds - renderStart[endRenders];
                        endRenders++;
                    }
                    RenderPipelineManager.beginCameraRendering += CountBegin;
                    RenderPipelineManager.endCameraRendering += CountEnd;
                    using var devProf = new DevProfilers(samples);
                    int prevGc0 = System.GC.CollectionCount(0);
                    long prevHeap = System.GC.GetTotalMemory(false);
                    for (int i = 0; i < samples; i++)
                    {
                        FrameTimingManager.CaptureFrameTimings();
                        timer.Restart();
                        cam.transform.SetPositionAndRotation(camPos, Quaternion.LookRotation(lookPos - camPos, shoreDir));
                        if (chemView != null)
                            chemView.Sync(chem.ActiveIceBridges, chem.ActiveUpdrafts, chem.ActiveWaterPuddles,
                                chem.ActiveSteamClouds, chem.ActiveConductionArcs, chem.ActiveRefractionBeams,
                                chem.ActiveReactionBursts, in ring, in config, altFn, seaTangent, false, 1000L + i * 16L, 0.016f);
                        drive[i] = timer.Elapsed.TotalMilliseconds;
                        yield return null;
                        ms[i] = Time.unscaledDeltaTime * 1000f;
                        rainLevel[i] = Shader.GetGlobalVector("_CosmiWeatherActive").x;
                        int curGc0 = System.GC.CollectionCount(0);
                        gc0[i] = curGc0 - prevGc0;
                        prevGc0 = curGc0;
                        long curHeap = System.GC.GetTotalMemory(false);
                        heapDelta[i] = curHeap - prevHeap;
                        prevHeap = curHeap;
                        if (FrameTimingManager.GetLatestTimings(1, timings) > 0)
                        {
                            cpuMs[i] = timings[0].cpuFrameTime;
                            gpuMs[i] = timings[0].gpuFrameTime;
                            presentWaitMs[i] = timings[0].cpuMainThreadPresentWaitTime;
                        }
                        devProf.Record(i);
                    }
                    RenderPipelineManager.beginCameraRendering -= CountBegin;
                    RenderPipelineManager.endCameraRendering -= CountEnd;
                    if (renders != samples) throw new System.InvalidOperationException($"Invalid V42 route {route.name}, renders {renders}");
                    if (proof)
                    {
                        // Screenshot outside timing loop.
                        yield return new WaitForEndOfFrame();
                        ScreenCapture.CaptureScreenshot($"v42-{route.name}.png");
                        yield return null;
                        yield return null;
                    }
                    for (int i = 0; i < samples; i++)
                    {
                        double postMs = ms[i] - renderStart[i] - renderDur[i];
                        csv.Append(System.FormattableString.Invariant($"{route.name},{i},{ms[i]:F4},{rainLevel[i]:F3},-1,{drive[i]:F3},{renderStart[i]:F3},{renderDur[i]:F3},{postMs:F3},{cpuMs[i]:F3},{gpuMs[i]:F3},{presentWaitMs[i]:F3},{gc0[i]},{heapDelta[i]},Idle,False,0.00"));
                        devProf.AppendCsv(csv, i);
                        csv.AppendLine();
                    }
                    File.WriteAllText("v42-frames.csv", csv.ToString());
                    Debug.Log($"Completed {route.name} seed={coastSeed}");
                }
                finally
                {
                    chemView?.Dispose();
                    Destroy(session.gameObject);
                }
                yield return null;
                yield return null;
            }
        }
    }
}
#endif
