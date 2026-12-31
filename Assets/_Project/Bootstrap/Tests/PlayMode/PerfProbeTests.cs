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
using Cosmimera.Lobby;
using Cosmimera.Planet;
using Cosmimera.WorldGen;
using NUnit.Framework;
using Unity.Mathematics;
using Unity.Profiling;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;

namespace Cosmimera.Bootstrap.Tests
{
    // Not a pass/fail gate: it writes Logs/perf-<planet>.txt so the next slimming item is chosen from measured memory and
    // frame time instead of file sizes. Editor numbers include the Editor itself, so compare categories and runs, not
    // absolute totals against a device budget.
    public sealed class PerfProbeTests
    {
        private const string Copy = "Assets/_Project/Data/Copy/";
        private const int SampleFrames = 300;

        private static readonly (ProfilerCategory category, string counter)[] Counters =
        {
            (ProfilerCategory.Memory, "Total Used Memory"),
            (ProfilerCategory.Memory, "Total Reserved Memory"),
            (ProfilerCategory.Memory, "GC Used Memory"),
            (ProfilerCategory.Memory, "Gfx Used Memory"),
            (ProfilerCategory.Memory, "Mesh Memory"),
            (ProfilerCategory.Memory, "Texture Memory"),
            (ProfilerCategory.Memory, "Audio Used Memory"),
            (ProfilerCategory.Render, "Batches Count"),
            (ProfilerCategory.Render, "SetPass Calls Count"),
            (ProfilerCategory.Render, "Triangles Count"),
            (ProfilerCategory.Render, "Vertices Count"),
        };

        private static T Load<T>(string path) where T : Object
        {
            var a = AssetDatabase.LoadAssetAtPath<T>(path);
            Assert.That(a, Is.Not.Null, path);
            return a;
        }

        [UnityTest]
        public IEnumerator Report_memory_and_frame_time_of_a_landed_run_when_requested(
            [Values("lava_planet", "ice_crystal_planet", "storm_planet", "twilight_planet", "gale_planet", "mineral_planet", "metal_planet", "ocean_planet", "radiant_planet", "verdant_planet")] string planet)
        {
            if (System.Environment.GetEnvironmentVariable("COSMIMERA_PERF") != "1")
                Assert.Ignore("measurement only: set COSMIMERA_PERF=1 and run without -nographics");

            var db = Load<GameDatabase>("Assets/_Project/Data/GameDatabase.asset");
            var copy = new DemoCopy("zh-TW", Load<TextAsset>(Copy + "strings.json").text, Load<TextAsset>(Copy + "names.json").text,
                Load<TextAsset>(Copy + "affixes.json").text, Load<TextAsset>(Copy + "region-themes.json").text,
                Load<TextAsset>(Copy + "quest-templates.json").text, Load<TextAsset>(Copy + "boss-epithets.json").text);
            CombatBalance balance = CombatBalance.FromJson(Load<TextAsset>(Copy + "balance.json").text);
            Progression progression = Progression.FromJson(Load<TextAsset>(Copy + "balance.json").text);
            var actions = Load<InputActionAsset>("Assets/_Project/Settings/Input/InputSystem_Actions.inputactions");
            var wild = new List<CreatureDef>();
            var party = new List<CreatureDef>();
            PlanetTypeDef type = null;
            foreach (GameDef d in db.All)
            {
                if (d is CreatureDef c) (c.LineId.StartsWith("starter_") ? party : wild).Add(c);
                else if (d is PlanetTypeDef t && t.Id == planet) type = t;
            }

            if (type == null) Assert.Ignore($"no planet type {planet}");
            party.RemoveAll(c => c.Stage != CreatureStage.Adult);

            var recorders = Counters.Select(c => ProfilerRecorder.StartNew(c.category, c.counter)).ToArray();
            long gcBefore = Profiler.GetMonoUsedSizeLong();
            const float radiusM = 640f;
            var session = new GameObject("Run").AddComponent<RunSession>();
            session.Configure(copy, balance, actions,
                Load<Material>("Assets/_Project/Bootstrap/SandboxTerrain.mat"),
                new RunSetup
                {
                    PlanetType = type, Seed = 2026, Radius = radiusM, BossStage = CreatureStage.Adolescent, Party = party,
                    PartyIds = Enumerable.Range(1, party.Count).ToList(),
                    PartyExp = Enumerable.Repeat(progression.XpThreshold(progression.StarterLevel), party.Count).ToList(),
                    Progression = progression, Materials = MaterialDrops.FromJson(Load<TextAsset>(Copy + "balance.json").text),
                    EnvMaterials = EnvMaterials.FromJson(Load<TextAsset>(Copy + "env-materials.json").text),
                }, wild, _ => { }, Load<Shader>("Assets/_Project/Art/Shaders/ToonTerrain.shader"),
                Load<Shader>("Assets/_Project/Art/Shaders/ToonOutlined.shader"), Load<Shader>("Assets/_Project/Art/Shaders/Stars.shader"),
                new SceneryShaders(Load<Shader>("Assets/_Project/Art/Shaders/ToonSky.shader"),
                    Load<Shader>("Assets/_Project/Art/Shaders/ToonGrass.shader"),
                    Load<Shader>("Assets/_Project/Art/Shaders/ToonWater.shader"),
                    Load<Shader>("Assets/_Project/Art/Shaders/ToonScenery.shader")));

            string rendered;
            float started = Time.realtimeSinceStartup;
            float deadline = started + 60f;
            while (!session.StartedForTests && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(session.StartedForTests, Is.True, "landed within 60 s");
            float landing = Time.realtimeSinceStartup - started;

            // Batchmode PlayMode draws nothing on its own (batches 0), so meshes are never uploaded and GPU, mesh and batch
            // counters miss the real cost. Render the run's cameras into an offscreen 1080p target every sampled frame.
            bool extreme = System.Environment.GetEnvironmentVariable("COSMIMERA_EXTREME_MOTION") == "1";
            var target = new RenderTexture(1920, 1080, 24) { name = "PerfProbeTarget" };
            if (extreme && GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset pipeline)
                target.antiAliasing = pipeline.msaaSampleCount;
            Camera[] cameras = Camera.allCameras;
            Assert.That(cameras.Length, Is.EqualTo(1), "landed benchmark requires an isolated game camera");
            var previous = new RenderTexture[cameras.Length];
            for (int c = 0; c < cameras.Length; c++)
            {
                previous[c] = cameras[c].targetTexture;
                cameras[c].targetTexture = target;
            }

            SeaWaves waves = null;
            bool motion = extreme || System.Environment.GetEnvironmentVariable("COSMIMERA_PLANET_MOTION") == "1";
            float3 origin = session.DirectionForTests(session.PlayerPositionForTests);
            float3 north = PlanetFrame.FromUp(origin).North;
            void Traverse(float t)
            {
                session.PlaceCharacterForTests(math.normalize(origin + north * (60f * t / radiusM)), 2f + 12f * t);
                session.AimGroundForTests(north, 6f + 10f * t, 2f + 5f * t);
            }
            if (motion)
            {
                session.ApplyPerformancePreset(PerformancePreset.Desktop60);
                session.SuspendCameraForTests();
                if (extreme)
                {
                    var attrs = new int[WeatherField.AttrCount];
                    attrs[(int)WeatherAttr.Wind] = 900;
                    attrs[(int)WeatherAttr.Clouds] = planet == "radiant_planet" ? 300 : 1000;
                    attrs[planet switch
                    {
                        "lava_planet" => (int)WeatherKind.VolcanicAsh,
                        "ice_crystal_planet" => (int)WeatherAttr.Snow,
                        "storm_planet" => (int)WeatherAttr.Thunder,
                        "twilight_planet" => (int)WeatherAttr.Fog,
                        "gale_planet" => (int)WeatherAttr.Sand,
                        "mineral_planet" => (int)WeatherKind.CrystalDust,
                        "ocean_planet" => (int)WeatherKind.SaltSpray,
                        "radiant_planet" => (int)WeatherAttr.Heat,
                        "metal_planet" or "verdant_planet" => (int)WeatherAttr.Rain,
                        _ => throw new System.ArgumentOutOfRangeException(nameof(planet))
                    }] = 1000;
                    if (planet == "storm_planet") attrs[(int)WeatherAttr.Rain] = 950;
                    session.PreviewClimateForTests(WeatherDynamics.Resolve(attrs), new int[4]);
                }
                session.SyncSkyForTests();
                Traverse(0f);
            }
            else if (planet == "ocean_planet")
            {
                session.SyncSkyForTests();
                float3 up = session.DirectionForTests(session.PlayerPositionForTests);
                var frame = PlanetFrame.FromUp(up);
                float3 shore = default;
                for (int m = 8; m <= 160 && math.lengthsq(shore) == 0f; m += 4)
                for (int j = 0; j < 32; j++)
                {
                    float a = j * math.PI / 16f;
                    float3 d = math.normalize(up + (frame.North * math.cos(a) + frame.East * math.sin(a)) * (m / 640f));
                    if (session.SurfaceHeightForTests(d) >= PlanetLook.SeaLevelM - 2f) continue;
                    shore = d;
                    break;
                }
                Assert.That(math.lengthsq(shore), Is.GreaterThan(0.9f));
                float3 ahead = math.normalize(shore * math.dot(shore, up) - up);
                float3 point = shore * (640f + PlanetLook.SeaLevelM);
                cameras[0].transform.SetPositionAndRotation(point + shore * 5f, Quaternion.LookRotation(ahead - shore * 0.38f, shore));
                waves = new SeaWaves();
                waves.Step(point, shore, ahead, 0.6f, 0f, 0f);
                if (System.Environment.GetEnvironmentVariable("COSMIMERA_HIDE_WATER") == "1")
                    GameObject.Find("Water").GetComponent<MeshRenderer>().enabled = false;
            }
            // A target texture schedules an automatic URP render even in batch mode.
            for (int i = 0; i < 90; i++) yield return null;
            Vector3 startEye = session.CameraPositionForTests;
            int submissions = 0;
            void CountSubmission(ScriptableRenderContext context, Camera cam)
            {
                if (cam.targetTexture != target) return;
                waves?.Publish(0f);
                submissions++;
            }
            using var gcAlloc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
            long allocated = 0, allocMax = 0;
            int allocFrames = 0;
            var frames = new List<float>(SampleFrames);
            GrassField grass = session.GrassFieldForTests;
            var buildMs = new List<double>(SampleFrames);
            int maxNearQueue = 0;
            // Profile the sampled frames to a binary log so the slowest one can be broken down by marker afterwards.
            string rawPath = Path.Combine(Directory.GetCurrentDirectory(), "Logs", $"perf-{planet}.raw");
            Directory.CreateDirectory(Path.GetDirectoryName(rawPath));
            Profiler.logFile = Path.ChangeExtension(rawPath, null);
            Profiler.enableBinaryLog = true;
            Profiler.enabled = true;
            try
            {
                // Keep profiler startup in the raw trace but outside the traversal timing.
                if (motion)
                    for (int i = 0; i < 5; i++) yield return null;
                RenderPipelineManager.beginCameraRendering += CountSubmission;
                for (int i = 0; i < SampleFrames; i++)
                {
                    if (extreme) Traverse(Mathf.PingPong(i + 1, 60f) / 60f);
                    else if (motion) Traverse(i / (SampleFrames - 1f));
                    yield return null;
                    frames.Add(Time.unscaledDeltaTime * 1000f);
                    if (gcAlloc.Valid)
                    {
                        long bytes = gcAlloc.LastValue;
                        allocated += bytes;
                        allocMax = System.Math.Max(allocMax, bytes);
                        allocFrames++;
                    }
                    if (extreme && grass != null)
                    {
                        buildMs.Add(grass.BuildMsForTests);
                        maxNearQueue = math.max(maxNearQueue, grass.NearQueueForTests);
                    }
                }
            }
            finally
            {
                RenderPipelineManager.beginCameraRendering -= CountSubmission;
                Profiler.enabled = false;
                Profiler.enableBinaryLog = false;
                Profiler.logFile = "";
            }
            float travel = Vector3.Distance(startEye, session.CameraPositionForTests);
            rendered = $"{submissions} submissions into 1920x1080 · {1000f * SampleFrames / frames.Sum():F2} fps";
            if (motion) rendered += $" · camera travel {travel:F1} m";

            int peak = frames.IndexOf(frames.Max());
            frames.Sort();
            var report = new StringBuilder();
            report.AppendLine($"planet {planet} · seed 2026 · R 640 · landing {landing:F1} s · {rendered}");
            report.AppendLine($"frame ms over {SampleFrames}: median {frames[SampleFrames / 2]:F2} · p95 {frames[SampleFrames * 95 / 100]:F2} · max {frames[SampleFrames - 1]:F2}");
            report.AppendLine($"extreme {extreme} · MSAA {target.antiAliasing} · peak index {peak} · over 60 Hz {frames.Count(ms => ms > 1000f / 60f)}");
            if (buildMs.Count > 0)
            {
                buildMs.Sort();
                report.AppendLine($"grass p95 {buildMs[SampleFrames * 95 / 100]:F2} · max {buildMs.Last():F2} · peak near queue {maxNearQueue}");
            }
            report.AppendLine($"GC allocated per frame over {allocFrames}: mean {allocated / (double)System.Math.Max(1, allocFrames) / 1e3:F1} KB · max {allocMax / 1e3:F1} KB");
            // Uncollected garbage made the raw growth swing by ~100 MB between runs; the live figure is the one to compare.
            report.AppendLine($"managed heap growth {(Profiler.GetMonoUsedSizeLong() - gcBefore) / 1e6:F1} MB raw");
            System.GC.Collect();
            System.GC.WaitForPendingFinalizers();
            System.GC.Collect();
            report.AppendLine($"managed heap growth {(Profiler.GetMonoUsedSizeLong() - gcBefore) / 1e6:F1} MB live (after a full collect)");
            for (int i = 0; i < Counters.Length; i++)
            {
                long v = recorders[i].Valid ? recorders[i].LastValue : -1;
                bool bytes = Counters[i].category == ProfilerCategory.Memory;
                report.AppendLine($"{Counters[i].counter}: {(v < 0 ? "n/a" : bytes ? $"{v / 1e6:F1} MB" : v.ToString())}");
                recorders[i].Dispose();
            }

            AppendMaterials(report);
            AppendVisible(report);
            AppendTerrain(report);
            AppendLargest<Mesh>(report, "meshes");
            AppendLargest<Texture>(report, "textures");
            AppendLargest<AudioClip>(report, "audio clips");

            string dir = PerfOutputDir();
            File.WriteAllText(Path.Combine(dir, $"perf-{planet}.txt"), report.ToString(), new UTF8Encoding(false));
            Debug.Log(report.ToString());
            File.WriteAllText(Path.Combine(dir, $"perf-{planet}-meshes.txt"), MeshDigest(), new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(dir, $"perf-{planet}-spike.txt"), SlowestFrame(rawPath), new UTF8Encoding(false));

            // The last rendered frame, so a rendering change can be compared before and after on the same seed.
            RenderTexture.active = target;
            var shot = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            shot.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            RenderTexture.active = null;
            File.WriteAllBytes(Path.Combine(dir, $"perf-{planet}.png"), shot.EncodeToPNG());
            // Keep synchronous readback and encoding outside the timed outbound pass.
            if (motion && System.Environment.GetEnvironmentVariable("COSMIMERA_SKIP_MOTION_CAPTURE") != "1")
            {
                var trace = new StringBuilder("frame,fogEndM,densityPerM,shaftStrength,sunIntensity\n");
                for (int i = 0; i <= 60; i++)
                {
                    Traverse(1f - i / 60f);
                    yield return null;
                    FogMedium air = session.AtmosphereForTests.FogMediumForTests;
                    Light sun = RenderSettings.sun;
                    trace.AppendLine(System.FormattableString.Invariant(
                        $"{i},{RenderSettings.fogEndDistance},{air.DensityPerM},{air.ShaftStrength},{(sun != null ? sun.intensity : float.NaN)}"));
                    RenderTexture.active = target;
                    shot.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                    RenderTexture.active = null;
                    File.WriteAllBytes(Path.Combine(dir, $"{planet}-{i:D2}.jpg"), shot.EncodeToJPG(94));
                }
                File.WriteAllText(Path.Combine(dir, $"{planet}-motion.csv"), trace.ToString());
            }
            Object.Destroy(shot);

            for (int c = 0; c < cameras.Length; c++)
            {
                if (cameras[c] != null) cameras[c].targetTexture = previous[c];
            }

            target.Release();
            Object.Destroy(target);
            Object.Destroy(session.gameObject);
            Assert.That(submissions, Is.EqualTo(SampleFrames * cameras.Length));
            if (motion) Assert.That(travel, Is.GreaterThan(45f), "camera must follow the 60 m route");
        }

        // Loads the profiler log of the sampled frames and lists, for the slowest main-thread frame, every marker taking
        // ≥ 2 % of it (inclusive time) with its GC allocation, indented by depth.
        private static string SlowestFrame(string rawPath)
        {
            var report = new StringBuilder();
            if (!File.Exists(rawPath)) return $"no profiler log at {rawPath}\n";
            if (!UnityEditorInternal.ProfilerDriver.LoadProfile(rawPath, false)) return $"could not load {rawPath}\n";
            int first = UnityEditorInternal.ProfilerDriver.firstFrameIndex, last = UnityEditorInternal.ProfilerDriver.lastFrameIndex;
            int slowest = -1;
            float slowestMs = -1f;
            var frameMs = new List<(int frame, float ms)>();
            for (int f = first; f <= last; f++)
            {
                using (var view = UnityEditorInternal.ProfilerDriver.GetHierarchyFrameDataView(f, 0,
                           UnityEditor.Profiling.HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName,
                           UnityEditor.Profiling.HierarchyFrameDataView.columnTotalTime, false))
                {
                    if (!view.valid) continue;
                    float ms = view.frameTimeMs;
                    frameMs.Add((f, ms));
                    if (ms > slowestMs) { slowestMs = ms; slowest = f; }
                }
            }

            report.AppendLine($"frames {first}..{last}; slowest {slowest} at {slowestMs:F1} ms; next slowest: "
                + string.Join(", ", frameMs.OrderByDescending(x => x.ms).Skip(1).Take(5).Select(x => $"{x.frame} {x.ms:F1}")));
            if (slowest < 0) return report.ToString();
            Breakdown(report, slowest, slowestMs);
            // The first frames carry one-off warm-up (Editor JIT, render graph compile, the probe's new target); the slowest
            // frame after them is the one a player would feel repeatedly.
            (int frame, float ms) steady = frameMs.Where(x => x.frame > first + 5).OrderByDescending(x => x.ms).FirstOrDefault();
            if (steady.ms > 0f)
            {
                report.AppendLine($"-- slowest after warm-up: frame {steady.frame} at {steady.ms:F1} ms");
                Breakdown(report, steady.frame, steady.ms);
            }

            UnityEditorInternal.ProfilerDriver.ClearAllFrames();
            return report.ToString();
        }

        // Loads a cold-phase profiler binary log and breaks down frame 0, frame 1, and the slowest frame >= 2.
        private static string ColdSpikeBreakdown(string rawPath)
        {
            var report = new StringBuilder();
            if (!File.Exists(rawPath)) return $"no profiler log at {rawPath}\n";
            if (!UnityEditorInternal.ProfilerDriver.LoadProfile(rawPath, false)) return $"could not load {rawPath}\n";
            int first = UnityEditorInternal.ProfilerDriver.firstFrameIndex;
            int last = UnityEditorInternal.ProfilerDriver.lastFrameIndex;
            var frameMs = new List<(int frame, float ms)>();
            for (int f = first; f <= last; f++)
            {
                using (var view = UnityEditorInternal.ProfilerDriver.GetHierarchyFrameDataView(f, 0,
                           UnityEditor.Profiling.HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName,
                           UnityEditor.Profiling.HierarchyFrameDataView.columnTotalTime, false))
                {
                    if (!view.valid) continue;
                    frameMs.Add((f, view.frameTimeMs));
                }
            }

            report.AppendLine($"frames {first}..{last}; top 6: "
                + string.Join(", ", frameMs.OrderByDescending(x => x.ms).Take(6).Select(x => $"f{x.frame - first}({x.frame})={x.ms:F1}ms")));
            if (frameMs.Count > 0)
            {
                var f0 = frameMs[0];
                report.AppendLine($"-- cold frame 0 (profiler {f0.frame}): {f0.ms:F1} ms");
                Breakdown(report, f0.frame, f0.ms);
            }
            if (frameMs.Count > 1)
            {
                var f1 = frameMs[1];
                report.AppendLine($"-- cold frame 1 (profiler {f1.frame}): {f1.ms:F1} ms");
                Breakdown(report, f1.frame, f1.ms);
            }
            if (frameMs.Count > 2)
            {
                var stream = frameMs.Skip(2).OrderByDescending(x => x.ms).First();
                report.AppendLine($"-- slowest cold streaming frame >=2 (f{stream.frame - first}, profiler {stream.frame}): {stream.ms:F1} ms");
                Breakdown(report, stream.frame, stream.ms);
            }

            UnityEditorInternal.ProfilerDriver.ClearAllFrames();
            return report.ToString();
        }

        // Markers taking ≥ 2 % of the frame or allocating ≥ 64 KB, indented by depth.
        private static void Breakdown(StringBuilder report, int frame, float frameMs)
        {
            using (var view = UnityEditorInternal.ProfilerDriver.GetHierarchyFrameDataView(frame, 0,
                       UnityEditor.Profiling.HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName,
                       UnityEditor.Profiling.HierarchyFrameDataView.columnTotalTime, false))
            {
                var children = new List<int>();
                void Walk(int id, int depth)
                {
                    children.Clear();
                    view.GetItemChildren(id, children);
                    foreach (int c in children.ToArray())
                    {
                        float ms = view.GetItemColumnDataAsFloat(c, UnityEditor.Profiling.HierarchyFrameDataView.columnTotalTime);
                        float gc = view.GetItemColumnDataAsFloat(c, UnityEditor.Profiling.HierarchyFrameDataView.columnGcMemory);
                        if (ms < frameMs * 0.02f && gc < 64e3f) continue;
                        report.AppendLine($"{new string(' ', depth * 2)}{ms,8:F1} ms {gc / 1e3,9:F0} KB  {view.GetItemName(c)}");
                        if (depth < 16) Walk(c, depth + 1);
                    }
                }

                Walk(view.GetRootItemID(), 0);
            }
        }

        // Terrain leaves are unnamed meshes under PlanetTerrain; pooled (inactive) leaves keep their last geometry, so the
        // split tells whether the "(unnamed)" mesh group is the shown surface or idle pool.
        private static void AppendTerrain(StringBuilder report)
        {
            foreach (Cosmimera.Planet.PlanetTerrain terrain in Object.FindObjectsByType<Cosmimera.Planet.PlanetTerrain>(FindObjectsSortMode.None))
            {
                int shown = 0, pooled = 0, colliders = 0;
                long shownBytes = 0, pooledBytes = 0, vertices = 0, indices = 0;
                foreach (MeshFilter f in terrain.GetComponentsInChildren<MeshFilter>(true))
                {
                    Mesh m = f.sharedMesh;
                    if (m == null) continue;
                    long size = Profiler.GetRuntimeMemorySizeLong(m);
                    if (f.gameObject.activeSelf)
                    {
                        shown++;
                        shownBytes += size;
                        vertices += m.vertexCount;
                        for (int sub = 0; sub < m.subMeshCount; sub++) indices += m.GetIndexCount(sub);
                    }
                    else
                    {
                        pooled++;
                        pooledBytes += size;
                    }

                    var c = f.GetComponent<MeshCollider>();
                    if (c != null && c.enabled && c.sharedMesh != null) colliders++;
                }

                int stride = shown > 0 ? terrain.GetComponentInChildren<MeshFilter>().sharedMesh.GetVertexBufferStride(0) : 0;
                report.AppendLine($"-- terrain leaves: shown {shown} ({shownBytes / 1e6:F1} MB, {vertices / System.Math.Max(1, shown)} verts / {indices / System.Math.Max(1, shown)} indices each, stride {stride} B), pooled {pooled} ({pooledBytes / 1e6:F1} MB), colliders {colliders}");
            }
        }

        // Materials in use by renderers and how many are exact copies of another (same shader, keywords, queue and every
        // property value): copies cost SetPass calls and batching without changing a pixel.
        private static void AppendMaterials(StringBuilder report)
        {
            Dictionary<string, List<Material>> groups = GroupMaterials(out HashSet<Material> used);
            report.AppendLine($"-- materials: {used.Count} in use, {groups.Count} distinct");
            foreach (List<Material> g in groups.Values.Where(g => g.Count > 1).OrderByDescending(g => g.Count).Take(15))
                report.AppendLine($"   ×{g.Count,-5} {g[0].shader.name} · {g[0].name}");
        }

        // Renderers the last frame drew, by top-level scene group: where the batches come from. Sub-meshes × materials
        // approximate draws per pass; "shadow" counts the ones that also enter the shadow map.
        private static void AppendVisible(StringBuilder report)
        {
            var groups = new Dictionary<string, (int renderers, int draws, int shadow)>();
            foreach (Renderer r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (!r.enabled || !r.isVisible) continue;
                Transform t = r.transform;
                while (t.parent != null && t.parent.parent != null) t = t.parent;
                string key = System.Text.RegularExpressions.Regex.Replace(t.name, @"[_\s-]*\d+$", "") + " / "
                    + System.Text.RegularExpressions.Regex.Replace(r.name, @"[_\s-]*\d+$", "");
                groups.TryGetValue(key, out (int renderers, int draws, int shadow) g);
                int draws = r.sharedMaterials.Length;
                groups[key] = (g.renderers + 1, g.draws + draws,
                    g.shadow + (r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off ? draws : 0));
            }

            report.AppendLine($"-- visible renderers: {groups.Values.Sum(g => g.renderers)}, draws ~{groups.Values.Sum(g => g.draws)}, shadow draws ~{groups.Values.Sum(g => g.shadow)}; top 20");
            foreach (KeyValuePair<string, (int renderers, int draws, int shadow)> g in groups.OrderByDescending(x => x.Value.draws).Take(20))
                report.AppendLine($"   {g.Value.draws,6} draws {g.Value.shadow,6} shadow ×{g.Value.renderers,-5} {g.Key}");
        }

        private static Dictionary<string, List<Material>> GroupMaterials(out HashSet<Material> used)
        {
            used = new HashSet<Material>();
            foreach (Renderer r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (!r.enabled) continue;
                foreach (Material m in r.sharedMaterials)
                    if (m != null) used.Add(m);
            }

            var groups = new Dictionary<string, List<Material>>();
            foreach (Material m in used)
            {
                var sig = new StringBuilder(m.shader.name).Append('|').Append(m.renderQueue).Append('|');
                foreach (string k in m.shaderKeywords.OrderBy(k => k)) sig.Append(k).Append(',');
                Shader sh = m.shader;
                for (int i = 0; i < sh.GetPropertyCount(); i++)
                {
                    int id = sh.GetPropertyNameId(i);
                    sig.Append('|');
                    switch (sh.GetPropertyType(i))
                    {
                        case UnityEngine.Rendering.ShaderPropertyType.Color: sig.Append(m.GetColor(id).ToString("R")); break;
                        case UnityEngine.Rendering.ShaderPropertyType.Vector: sig.Append(m.GetVector(id).ToString("R")); break;
                        case UnityEngine.Rendering.ShaderPropertyType.Float:
                        case UnityEngine.Rendering.ShaderPropertyType.Range: sig.Append(m.GetFloat(id).ToString("R")); break;
                        case UnityEngine.Rendering.ShaderPropertyType.Texture: sig.Append(m.GetTexture(id) != null ? m.GetTexture(id).GetInstanceID() : 0); break;
                        case UnityEngine.Rendering.ShaderPropertyType.Int: sig.Append(m.GetInteger(id)); break;
                    }
                }

                string key = sig.ToString();
                if (!groups.TryGetValue(key, out List<Material> list)) groups[key] = list = new List<Material>();
                list.Add(m);
            }

            return groups;
        }

        // Bit-level fingerprint of every generated mesh except terrain leaves (their set depends on streaming timing),
        // so a change meant to be invisible (welding, allocation work) can be proven identical across two runs.
        private static string MeshDigest()
        {
            var digests = new List<string>();
            var v3 = new List<Vector3>();
            var v4 = new List<Vector4>();
            var colors = new List<Color>();
            var indices = new List<int>();
            foreach (Mesh m in Resources.FindObjectsOfTypeAll<Mesh>())
            {
                if (EditorUtility.IsPersistent(m) || string.IsNullOrEmpty(m.name) || !m.isReadable) continue;
                ulong h = 14695981039346656037ul;
                void Mix(int x)
                {
                    h = (h ^ (uint)x) * 1099511628211ul;
                }

                m.GetVertices(v3);
                foreach (Vector3 a in v3) { Mix(System.BitConverter.SingleToInt32Bits(a.x)); Mix(System.BitConverter.SingleToInt32Bits(a.y)); Mix(System.BitConverter.SingleToInt32Bits(a.z)); }
                m.GetNormals(v3);
                foreach (Vector3 a in v3) { Mix(System.BitConverter.SingleToInt32Bits(a.x)); Mix(System.BitConverter.SingleToInt32Bits(a.y)); Mix(System.BitConverter.SingleToInt32Bits(a.z)); }
                m.GetColors(colors);
                foreach (Color c in colors) { Mix(System.BitConverter.SingleToInt32Bits(c.r)); Mix(System.BitConverter.SingleToInt32Bits(c.g)); Mix(System.BitConverter.SingleToInt32Bits(c.b)); Mix(System.BitConverter.SingleToInt32Bits(c.a)); }
                for (int channel = 0; channel < 2; channel++)
                {
                    m.GetUVs(channel, v4);
                    foreach (Vector4 a in v4) { Mix(System.BitConverter.SingleToInt32Bits(a.x)); Mix(System.BitConverter.SingleToInt32Bits(a.y)); Mix(System.BitConverter.SingleToInt32Bits(a.z)); Mix(System.BitConverter.SingleToInt32Bits(a.w)); }
                }

                for (int sub = 0; sub < m.subMeshCount; sub++)
                {
                    m.GetIndices(indices, sub);
                    Mix(-1 - sub);
                    foreach (int i in indices) Mix(i);
                }

                digests.Add($"{h:x16} {m.vertexCount,7} {m.name}");
            }

            digests.Sort(System.StringComparer.Ordinal);
            return string.Join("\n", digests) + "\n";
        }

        // Grouped by name with trailing digits and "(Clone)" stripped, so 2 000 "Tree_17" meshes read as one line.
        private static void AppendLargest<T>(StringBuilder report, string label) where T : Object
        {
            var groups = new Dictionary<string, (int count, long bytes)>();
            long total = 0;
            foreach (T o in Resources.FindObjectsOfTypeAll<T>())
            {
                if (EditorUtility.IsPersistent(o) && AssetDatabase.GetAssetPath(o).StartsWith("Packages/")) continue;
                long size = Profiler.GetRuntimeMemorySizeLong(o);
                string key = System.Text.RegularExpressions.Regex.Replace(o.name.Replace("(Clone)", ""), @"[_\s-]*\d+$", "");
                if (key.Length == 0) key = "(unnamed)";
                groups.TryGetValue(key, out (int count, long bytes) g);
                groups[key] = (g.count + 1, g.bytes + size);
                total += size;
            }

            report.AppendLine($"-- {label}: {total / 1e6:F1} MB, top 15");
            foreach (KeyValuePair<string, (int count, long bytes)> g in groups.OrderByDescending(x => x.Value.bytes).Take(15))
                report.AppendLine($"   {g.Value.bytes / 1e6,8:F1} MB  ×{g.Value.count,-6} {g.Key}");
        }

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

        private static string PerfOutputDir()
        {
            string env = System.Environment.GetEnvironmentVariable("COSMIMERA_PERF_DIR");
            string dir = string.IsNullOrWhiteSpace(env)
                ? Path.Combine(Directory.GetCurrentDirectory(), "Logs")
                : Path.IsPathRooted(env) ? env : Path.Combine(Directory.GetCurrentDirectory(), env);
            Directory.CreateDirectory(dir);
            return dir;
        }

        [System.Serializable]
        private sealed class PhaseMetrics
        {
            public string phase;
            public int frames;
            public float medianMs;
            public float p95Ms;
            public float maxMs;
            public float monitorAvgFps;
            public float monitorP95Ms;
            public int monitorGen0;
            public float mainThreadMeanMs;
            public float mainThreadP95Ms;
            public float renderThreadMeanMs;
            public float renderThreadP95Ms;
            public float frameTimingCpuMs;
            public float frameTimingGpuMs;
            public int batches;
            public int setPass;
            public int triangles;
            public int vertices;
            public float totalUsedMb;
            public float gcUsedMb;
            public float gfxUsedMb;
            public float meshMb;
            public float textureMb;
            public float gcAllocMeanKb;
            public float gcAllocMaxKb;
            public float liveHeapDeltaMb;
            public int grassClumps;
            public int grassNearClumps;
            public int grassFlowerClumps;
            public int grassCoverInstances;
            public int grassEstimatedBlades;
            public int scatterLive;
            public int floorUploads;
            public int farTiles;
        }

        [System.Serializable]
        private sealed class ScenarioMetrics
        {
            public string scenario;
            public string seed;
            public string season;
            public string screenshot;
            public PhaseMetrics cold;
            public PhaseMetrics warm;
        }

        [System.Serializable]
        private sealed class V02BaselineReport
        {
            public string unityVersion;
            public string gpu;
            public int vramMb;
            public string cpu;
            public int cpuCores;
            public int ramMb;
            public string os;
            public string resolution;
            public string qualityName;
            public string preset;
            public float renderScale;
            public float shadowDistanceM;
            public string note;
            public List<ScenarioMetrics> scenarios = new List<ScenarioMetrics>();
        }

        [UnityTest]
        [Timeout(1800000)]
        public IEnumerator Measure_vegetation_pc_baseline_when_requested()
        {
            if (System.Environment.GetEnvironmentVariable("COSMIMERA_PERF") != "1")
                Assert.Ignore("measurement only: set COSMIMERA_PERF=1 and run without -nographics");

            const string Shaders = "Assets/_Project/Art/Shaders/";
            const float RadiusM = 640f;
            const CreatureStage Stage = CreatureStage.Adult;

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
            Assert.That(forestSeed, Is.Not.EqualTo(0UL));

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
            Assert.That(meadowSeed, Is.Not.EqualTo(0UL));

            string outDir = PerfOutputDir();
            var frames = new StringBuilder("scenario,phase,frame,ms,grassCells,scatterPending,farPending,floorUploads\n");
            var coldSpikes = new StringBuilder();
            var monitorGo = new GameObject("V02PerfMonitor");
            var monitor = monitorGo.AddComponent<RuntimePerformanceMonitor>();
            monitor.ApplyPreset(PerformancePreset.Desktop60);
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;

            var report = new V02BaselineReport
            {
                unityVersion = Application.unityVersion,
                gpu = SystemInfo.graphicsDeviceName,
                vramMb = SystemInfo.graphicsMemorySize,
                cpu = SystemInfo.processorType,
                cpuCores = SystemInfo.processorCount,
                ramMb = SystemInfo.systemMemorySize,
                os = SystemInfo.operatingSystem,
                resolution = "1920x1080",
                qualityName = QualitySettings.names[QualitySettings.GetQualityLevel()],
                preset = monitor.ActivePreset.ToString(),
                renderScale = urp != null ? urp.renderScale : 1f,
                shadowDistanceM = urp != null ? urp.shadowDistance : 0f,
                note = "Editor GPU batchmode on local PC. Cold = first 30 probe frames after landing. Warm = 180 frames after settling. Glide = 14 m above terrain, 0.333 m/frame. Steam Deck 800p unmeasured.",
            };

            (string name, ulong seed, Season season, float3 dir, float3 right, bool storm, bool glide)[] specs =
            {
                ("dense_forest", forestSeed, Season.Summer, forestDir, forestRight, false, false),
                ("flower_meadow", meadowSeed, Season.Spring, meadowDir, meadowRight, false, false),
                ("storm_forest", forestSeed, Season.Autumn, forestDir, forestRight, true, false),
                ("high_altitude_glide", forestSeed, Season.Summer, forestDir, forestRight, false, true),
            };

            var target = new RenderTexture(1920, 1080, 24) { name = "V02PerfTarget" };
            var timings = new FrameTiming[4];
            try
            {
                foreach (var spec in specs)
                {
                    long gcBefore = Profiler.GetMonoUsedSizeLong();
                    var session = new GameObject($"RunV02_{spec.name}").AddComponent<RunSession>();
                    session.Configure(copy, CombatBalance.FromJson(balanceJson),
                        Load<InputActionAsset>("Assets/_Project/Settings/Input/InputSystem_Actions.inputactions"),
                        Load<Material>("Assets/_Project/Bootstrap/SandboxTerrain.mat"),
                        new RunSetup
                        {
                            PlanetType = type, Seed = spec.seed, Season = spec.season, Radius = RadiusM, BossStage = Stage,
                            Party = party, PartyIds = Enumerable.Range(1, party.Count).ToList(),
                            PartyExp = Enumerable.Repeat(progression.XpThreshold(progression.StarterLevel), party.Count).ToList(),
                            Progression = progression, Materials = MaterialDrops.FromJson(balanceJson),
                            EnvMaterials = EnvMaterials.FromJson(Load<TextAsset>(Copy + "env-materials.json").text),
                        }, wild, _ => { }, Load<Shader>(Shaders + "ToonTerrain.shader"),
                        Load<Shader>(Shaders + "ToonOutlined.shader"), Load<Shader>(Shaders + "Stars.shader"),
                        new SceneryShaders(Load<Shader>(Shaders + "ToonSky.shader"), Load<Shader>(Shaders + "ToonGrass.shader"),
                            Load<Shader>(Shaders + "ToonWater.shader"), Load<Shader>(Shaders + "ToonScenery.shader")));

                    float deadline = Time.realtimeSinceStartup + 60f;
                    while (!session.StartedForTests && Time.realtimeSinceStartup < deadline) yield return null;
                    Assert.That(session.StartedForTests, Is.True);
                    session.SuspendCameraForTests();

                    float3 cur = session.DirectionForTests(session.PlayerPositionForTests);
                    for (int h = 0; h < 8 && math.dot(cur, spec.dir) < 0.9999f; h++)
                    {
                        float angle = math.acos(math.clamp(math.dot(cur, spec.dir), -1f, 1f));
                        if (angle <= math.radians(40f)) cur = spec.dir;
                        else
                        {
                            float3 axis = math.cross(cur, spec.dir);
                            if (math.lengthsq(axis) < 1e-6f) axis = math.cross(cur, math.abs(cur.y) < 0.9f ? new float3(0, 1, 0) : new float3(1, 0, 0));
                            cur = math.normalize(math.mul(quaternion.AxisAngle(math.normalize(axis), math.radians(40f)), cur));
                        }
                        session.PlaceCharacterForTests(cur);
                        yield return new WaitForFixedUpdate();
                        yield return new WaitForFixedUpdate();
                    }

                    if (spec.storm)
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

                    float3 tangent = math.normalize(spec.right - math.dot(spec.right, spec.dir) * spec.dir);
                    long noonMs = FindNoonMsForV02(spec.dir);
                    session.SetSimulationTimeForTests(noonMs);
                    void StageGlide(int frame)
                    {
                        float3 gdir = math.normalize(spec.dir + tangent * (frame * 0.333f / RadiusM));
                        session.PlaceCharacterForTests(gdir, 14f);
                        session.AimGroundForTests(tangent, 14f, 9f);
                    }
                    if (spec.glide) StageGlide(0);
                    else session.AimGroundForTests(tangent, 12f, 5f);

                    Camera[] cameras = Camera.allCameras;
                    var prev = new RenderTexture[cameras.Length];
                    for (int c = 0; c < cameras.Length; c++)
                    {
                        prev[c] = cameras[c].targetTexture;
                        cameras[c].targetTexture = target;
                    }

                    PhaseMetrics SamplePhase(string phaseName, int count, List<float> frameMs, List<float> mainMs,
                        List<float> renderMs, long gcAllocTotal, long gcAllocMax, int gcCount, float cpuSum, float gpuSum, int timingCount,
                        ProfilerRecorder[] phaseRecorders)
                    {
                        frameMs.Sort();
                        mainMs.Sort();
                        renderMs.Sort();
                        var grass = session.GetComponent<GrassField>();
                        var scatter = session.GetComponent<ScatterField>();
                        var far = session.GetComponent<FarScenery>();
                        int clumps = grass != null ? grass.InstanceCount : 0;
                        int near = grass != null ? grass.NearCount : 0;
                        int flowers = grass != null ? grass.FlowerCount : 0;
                        int cover = grass != null ? grass.CoverCount : 0;
                        int baseGrass = math.max(0, clumps - near - flowers);
                        int estBlades = baseGrass * 12 + flowers * 10 + math.max(0, near - cover) * 14;
                        long ReadIdx(int idx) => phaseRecorders[idx].Valid ? phaseRecorders[idx].LastValue : -1;
                        long totalUsed = ReadIdx(0), gcUsed = ReadIdx(2), gfxUsed = ReadIdx(3), meshB = ReadIdx(4), texB = ReadIdx(5);
                        int batches = (int)ReadIdx(7), setPass = (int)ReadIdx(8), tris = (int)ReadIdx(9), verts = (int)ReadIdx(10);
                        System.GC.Collect();
                        System.GC.WaitForPendingFinalizers();
                        System.GC.Collect();
                        float liveDelta = (Profiler.GetMonoUsedSizeLong() - gcBefore) / 1e6f;

                        return new PhaseMetrics
                        {
                            phase = phaseName,
                            frames = count,
                            medianMs = frameMs.Count > 0 ? frameMs[frameMs.Count / 2] : 0f,
                            p95Ms = frameMs.Count > 0 ? frameMs[math.min(frameMs.Count - 1, frameMs.Count * 95 / 100)] : 0f,
                            maxMs = frameMs.Count > 0 ? frameMs[frameMs.Count - 1] : 0f,
                            monitorAvgFps = monitor.AverageFps,
                            monitorP95Ms = monitor.P95FrameMs,
                            monitorGen0 = monitor.Gen0Collections,
                            mainThreadMeanMs = mainMs.Count > 0 ? mainMs.Average() : 0f,
                            mainThreadP95Ms = mainMs.Count > 0 ? mainMs[math.min(mainMs.Count - 1, mainMs.Count * 95 / 100)] : 0f,
                            renderThreadMeanMs = renderMs.Count > 0 ? renderMs.Average() : 0f,
                            renderThreadP95Ms = renderMs.Count > 0 ? renderMs[math.min(renderMs.Count - 1, renderMs.Count * 95 / 100)] : 0f,
                            frameTimingCpuMs = timingCount > 0 ? cpuSum / timingCount : 0f,
                            frameTimingGpuMs = timingCount > 0 ? gpuSum / timingCount : 0f,
                            batches = batches,
                            setPass = setPass,
                            triangles = tris,
                            vertices = verts,
                            totalUsedMb = totalUsed >= 0 ? totalUsed / 1e6f : -1f,
                            gcUsedMb = gcUsed >= 0 ? gcUsed / 1e6f : -1f,
                            gfxUsedMb = gfxUsed >= 0 ? gfxUsed / 1e6f : -1f,
                            meshMb = meshB >= 0 ? meshB / 1e6f : -1f,
                            textureMb = texB >= 0 ? texB / 1e6f : -1f,
                            gcAllocMeanKb = gcAllocTotal / (double)math.max(1, gcCount) / 1e3 > 0 ? (float)(gcAllocTotal / (double)math.max(1, gcCount) / 1e3) : 0f,
                            gcAllocMaxKb = gcAllocMax / 1e3f,
                            liveHeapDeltaMb = liveDelta,
                            grassClumps = clumps,
                            grassNearClumps = near,
                            grassFlowerClumps = flowers,
                            grassCoverInstances = cover,
                            grassEstimatedBlades = estBlades,
                            scatterLive = scatter != null ? scatter.LiveCount : 0,
                            floorUploads = scatter != null ? scatter.ForestFloorUploadCountForTests : 0,
                            farTiles = far != null ? far.BuiltTileCount : 0,
                        };
                    }

                    IEnumerator RunPhase(string phaseName, int count, System.Action<PhaseMetrics> done)
                    {
                        var grass = session.GetComponent<GrassField>();
                        var scatter = session.GetComponent<ScatterField>();
                        var far = session.GetComponent<FarScenery>();
                        var streaming = new (int cells, int scatter, int far, int uploads)[count];
                        var frameMs = new List<float>(count);
                        var mainMs = new List<float>(count);
                        var renderMs = new List<float>(count);
                        bool captureColdProfile = phaseName == "cold";
                        string rawPath = captureColdProfile
                            ? Path.Combine(outDir, $"_tmp-v08-cold-{spec.name}.raw")
                            : null;
                        if (captureColdProfile)
                        {
                            Profiler.logFile = Path.ChangeExtension(rawPath, null);
                            Profiler.enableBinaryLog = true;
                            Profiler.enabled = true;
                        }
                        var phaseRecorders = Counters.Select(c => ProfilerRecorder.StartNew(c.category, c.counter)).ToArray();
                        using var mainRec = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread", count);
                        using var renderRec = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Render Thread", count);
                        using var gcRec = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", count);
                        float cpuSum = 0f, gpuSum = 0f;
                        int timingCount = 0;
                        monitor.ResetCounters();
                        try
                        {
                            for (int i = 0; i < count; i++)
                            {
                                if (spec.glide) StageGlide(i + 1);
                                FrameTimingManager.CaptureFrameTimings();
                                foreach (Camera cam in cameras)
                                    if (cam != null && cam.isActiveAndEnabled) cam.Render();
                                yield return null;
                                frameMs.Add(Time.unscaledDeltaTime * 1000f);
                                streaming[i] = (grass.BuiltCellCountForTests, scatter.PendingCellCountForTests,
                                    far.PendingTileCount, scatter.ForestFloorUploadCountForTests);
                                if (mainRec.Count > 0) mainMs.Add(mainRec.LastValue * 1e-6f);
                                if (renderRec.Count > 0) renderMs.Add(renderRec.LastValue * 1e-6f);
                                uint n = FrameTimingManager.GetLatestTimings((uint)timings.Length, timings);
                                if (n > 0)
                                {
                                    cpuSum += (float)timings[0].cpuFrameTime;
                                    gpuSum += (float)timings[0].gpuFrameTime;
                                    timingCount++;
                                }
                            }
                        }
                        finally
                        {
                            if (captureColdProfile)
                            {
                                Profiler.enabled = false;
                                Profiler.enableBinaryLog = false;
                                Profiler.logFile = "";
                            }
                        }

                        if (captureColdProfile)
                        {
                            coldSpikes.AppendLine($"=== {spec.name} (seed {spec.seed}, {spec.season}) ===");
                            coldSpikes.Append(ColdSpikeBreakdown(rawPath));
                            if (File.Exists(rawPath)) File.Delete(rawPath);
                        }

                        long gcSum = 0, gcMax = 0;
                        for (int i = 0; i < gcRec.Count; i++)
                        {
                            long v = gcRec.GetSample(i).Value;
                            gcSum += v;
                            gcMax = System.Math.Max(gcMax, v);
                        }
                        try
                        {
                            // Format only after sampling. SamplePhase sorts the frame list in place.
                            for (int i = 0; i < count; i++)
                            {
                                var s = streaming[i];
                                frames.AppendLine(System.FormattableString.Invariant(
                                    $"{spec.name},{phaseName},{i},{frameMs[i]:F3},{s.cells},{s.scatter},{s.far},{s.uploads}"));
                            }
                            done(SamplePhase(phaseName, count, frameMs, mainMs, renderMs, gcSum, gcMax, gcRec.Count, cpuSum, gpuSum, timingCount, phaseRecorders));
                        }
                        finally
                        {
                            foreach (ProfilerRecorder rec in phaseRecorders) rec.Dispose();
                        }
                    }

                    PhaseMetrics cold = null, warm = null;
                    yield return RunPhase("cold", 30, m => cold = m);

                    if (spec.glide) StageGlide(0);
                    float settleDeadline = Time.realtimeSinceStartup + 30f;
                    while (!session.TerrainSettledForTests && Time.realtimeSinceStartup < settleDeadline) yield return null;
                    for (int f = 0; f < 60; f++)
                    {
                        if (spec.glide) StageGlide(0);
                        foreach (Camera cam in cameras)
                            if (cam != null && cam.isActiveAndEnabled) cam.Render();
                        yield return null;
                    }
                    yield return RunPhase("warm", 180, m => warm = m);

                    string png = $"v02-{spec.name}.png";
                    RenderTexture.active = target;
                    var shot = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
                    shot.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                    RenderTexture.active = null;
                    File.WriteAllBytes(Path.Combine(outDir, png), shot.EncodeToPNG());
                    Object.Destroy(shot);

                    for (int c = 0; c < cameras.Length; c++)
                        if (cameras[c] != null) cameras[c].targetTexture = prev[c];

                    report.scenarios.Add(new ScenarioMetrics
                    {
                        scenario = spec.name,
                        seed = spec.seed.ToString(),
                        season = spec.season.ToString(),
                        screenshot = png,
                        cold = cold,
                        warm = warm,
                    });

                    session.PreviewClimateForTests(null);
                    Object.Destroy(session.gameObject);
                    yield return null;
                    yield return null;
                }
            }
            finally
            {
                target.Release();
                Object.Destroy(target);
                Object.Destroy(monitorGo);
            }

            File.WriteAllText(Path.Combine(outDir, "v02-baseline.json"), JsonUtility.ToJson(report, true), new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(outDir, "v08-frames.csv"), frames.ToString(), new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(outDir, "v08-cold-spikes.txt"), coldSpikes.ToString(), new UTF8Encoding(false));
            var md = new StringBuilder();
            md.AppendLine("# V02 PC Vegetation Performance Baseline");
            md.AppendLine();
            md.AppendLine($"- Unity: `{report.unityVersion}` · Resolution: `{report.resolution}` · Quality: `{report.qualityName}` (`{report.preset}`, renderScale `{report.renderScale:F2}`, shadowDist `{report.shadowDistanceM:F0} m`)");
            md.AppendLine($"- Hardware: GPU `{report.gpu}` ({report.vramMb} MB) · CPU `{report.cpu}` ({report.cpuCores} cores) · RAM `{report.ramMb} MB` · OS `{report.os}`");
            md.AppendLine($"- Note: {report.note}");
            md.AppendLine();
            md.AppendLine("| Scenario | Phase | Median ms | p95 ms | Max ms | Main / Render ms | GPU ms | Batches | SetPass | Tris | Clumps / Near / Flowers / Cover | Est. Blades | Scatter / FarTiles / FloorUploads | GC mean KB (max) |");
            md.AppendLine("|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---|---:|---|---|");
            foreach (var s in report.scenarios)
            {
                foreach (var p in new[] { s.cold, s.warm })
                {
                    string gpuStr = p.frameTimingGpuMs > 0.001f ? $"{p.frameTimingGpuMs:F2}" : "n/a";
                    md.AppendLine($"| `{s.scenario}` | {p.phase} ({p.frames}f) | {p.medianMs:F2} | {p.p95Ms:F2} | {p.maxMs:F2} | {p.mainThreadMeanMs:F2} / {p.renderThreadMeanMs:F2} | {gpuStr} | {p.batches} | {p.setPass} | {p.triangles} | {p.grassClumps} / {p.grassNearClumps} / {p.grassFlowerClumps} / {p.grassCoverInstances} | {p.grassEstimatedBlades} | {p.scatterLive} / {p.farTiles} / {p.floorUploads} | {p.gcAllocMeanKb:F1} ({p.gcAllocMaxKb:F1}) |");
                }
            }
            File.WriteAllText(Path.Combine(outDir, "v02-baseline.md"), md.ToString(), new UTF8Encoding(false));
        }

        [UnityTest]
        [Timeout(600000)]
        public IEnumerator V34_quality_tier_switching_preserves_world_distribution_and_colliders()
        {
            const string Shaders = "Assets/_Project/Art/Shaders/";
            const float RadiusM = 320f;
            var db = Load<GameDatabase>("Assets/_Project/Data/GameDatabase.asset");
            var wild = new List<CreatureDef>();
            var party = new List<CreatureDef>();
            PlanetTypeDef type = null;
            foreach (GameDef d in db.All)
            {
                if (d is CreatureDef c) (c.LineId.StartsWith("starter_") ? party : wild).Add(c);
                else if (d is PlanetTypeDef t && t.Id == "verdant_planet") type = t;
            }
            party.RemoveAll(c => c.Stage != CreatureStage.Adult);
            string balanceJson = Load<TextAsset>(Copy + "balance.json").text;
            Progression progression = Progression.FromJson(balanceJson);
            var copy = new DemoCopy("zh-TW", Load<TextAsset>(Copy + "strings.json").text, Load<TextAsset>(Copy + "names.json").text,
                Load<TextAsset>(Copy + "affixes.json").text, Load<TextAsset>(Copy + "region-themes.json").text,
                Load<TextAsset>(Copy + "quest-templates.json").text, Load<TextAsset>(Copy + "boss-epithets.json").text);

            int prevQuality = QualitySettings.GetQualityLevel();
            int prevTargetFps = Application.targetFrameRate;
            var prevUrp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            var urpSnapshot = new Dictionary<UniversalRenderPipelineAsset, (float scale, float shadow, int lights)>();
            if (prevUrp != null) urpSnapshot[prevUrp] = (prevUrp.renderScale, prevUrp.shadowDistance, prevUrp.maxAdditionalLightsCount);

            var monGo = new GameObject("V34SwitchMon");
            var mon = monGo.AddComponent<RuntimePerformanceMonitor>();
            var session = new GameObject("RunV34_Switch").AddComponent<RunSession>();
            try
            {
                session.Configure(copy, CombatBalance.FromJson(balanceJson),
                    Load<InputActionAsset>("Assets/_Project/Settings/Input/InputSystem_Actions.inputactions"),
                    Load<Material>("Assets/_Project/Bootstrap/SandboxTerrain.mat"),
                    new RunSetup
                    {
                        PlanetType = type, Seed = 2026UL, Season = Season.Summer, Radius = RadiusM, BossStage = CreatureStage.Juvenile,
                        Party = party, PartyIds = Enumerable.Range(1, party.Count).ToList(),
                        PartyExp = Enumerable.Repeat(progression.XpThreshold(progression.StarterLevel), party.Count).ToList(),
                        Progression = progression, Materials = MaterialDrops.FromJson(balanceJson),
                        EnvMaterials = EnvMaterials.FromJson(Load<TextAsset>(Copy + "env-materials.json").text),
                    }, wild, _ => { }, Load<Shader>(Shaders + "ToonTerrain.shader"),
                    Load<Shader>(Shaders + "ToonOutlined.shader"), Load<Shader>(Shaders + "Stars.shader"),
                    new SceneryShaders(Load<Shader>(Shaders + "ToonSky.shader"), Load<Shader>(Shaders + "ToonGrass.shader"),
                        Load<Shader>(Shaders + "ToonWater.shader"), Load<Shader>(Shaders + "ToonScenery.shader")));

                float deadline = Time.realtimeSinceStartup + 60f;
                while (!session.StartedForTests && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(session.StartedForTests, Is.True);
                for (int f = 0; f < 40; f++) yield return null;

                GrassField grass = session.GetComponent<GrassField>();
                ScatterField scatter = session.GetComponent<ScatterField>();
                AtmosphereDriver atmo = session.AtmosphereForTests;
                LocalWeatherView weather = session.WeatherViewForTests;

                void SnapshotUrp()
                {
                    if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset cur && !urpSnapshot.ContainsKey(cur))
                        urpSnapshot[cur] = (cur.renderScale, cur.shadowDistance, cur.maxAdditionalLightsCount);
                }

                // Desktop60 baseline
                mon.ApplyPreset(PerformancePreset.Desktop60);
                SnapshotUrp();
                session.ApplyPerformancePreset(PerformancePreset.Desktop60);
                yield return null;
                yield return null;
                // Do not mistake cells built during a quality switch for a distribution change.
                if (grass != null)
                {
                    deadline = Time.realtimeSinceStartup + 10f;
                    while ((grass.PendingBaseCellCountForTests > 0 || grass.PendingNearCellCountForTests > 0)
                        && Time.realtimeSinceStartup < deadline) yield return null;
                    Assert.That(grass.PendingBaseCellCountForTests, Is.Zero);
                    Assert.That(grass.PendingNearCellCountForTests, Is.Zero);
                }
                int baseScatter = scatter.LiveCount;
                var baseItems = new List<(long key, float3 pos, ScatterShape shape, float size)>();
                scatter.CopyLiveItemsForTests(baseItems);
                var blocks = scatter.GetComponentsInChildren<Collider>();
                Assert.That(blocks, Is.Not.Empty);
                void AssertWorldUnchanged(PerformancePreset preset)
                {
                    var items = new List<(long key, float3 pos, ScatterShape shape, float size)>();
                    scatter.CopyLiveItemsForTests(items);
                    Assert.That(scatter.LiveCount, Is.EqualTo(baseScatter), $"{preset} altered scatter count");
                    Assert.That(items.OrderBy(x => x.key), Is.EqualTo(baseItems.OrderBy(x => x.key)), $"{preset} altered scatter");
                    Assert.That(scatter.GetComponentsInChildren<Collider>(), Is.EquivalentTo(blocks), $"{preset} replaced colliders");
                    Assert.That(blocks.All(c => c.enabled), Is.True, $"{preset} disabled colliders");
                }
                int baseGrassCells = grass != null ? grass.BuiltCellCountForTests : 0;
                int baseFlowers = grass != null ? grass.FlowerCount : 0;
                int pcLitter = grass != null ? grass.LitterCount : 0;
                int pcNear = grass != null ? grass.NearCount : 0;
                Assert.That(atmo.VolumetricTier, Is.EqualTo(VolumetricTier.Pc));
                Assert.That(weather.AmbientParticleScale, Is.EqualTo(1f).Within(1e-3f));

                // SteamDeck800p
                mon.ApplyPreset(PerformancePreset.SteamDeck800p);
                SnapshotUrp();
                session.ApplyPerformancePreset(PerformancePreset.SteamDeck800p);
                yield return null;
                yield return null;
                AssertWorldUnchanged(PerformancePreset.SteamDeck800p);
                if (grass != null)
                {
                    Assert.That(grass.BuiltCellCountForTests, Is.EqualTo(baseGrassCells));
                    Assert.That(grass.FlowerCount, Is.EqualTo(baseFlowers));
                    Assert.That(grass.LitterCount, Is.EqualTo(0), "SteamDeck800p should hide 3D micro-litter");
                }
                Assert.That(atmo.VolumetricTier, Is.EqualTo(VolumetricTier.Deck));
                Assert.That(weather.AmbientParticleScale, Is.LessThan(1f));

                // LowSpec
                mon.ApplyPreset(PerformancePreset.LowSpec);
                SnapshotUrp();
                session.ApplyPerformancePreset(PerformancePreset.LowSpec);
                yield return null;
                yield return null;
                AssertWorldUnchanged(PerformancePreset.LowSpec);
                if (grass != null)
                {
                    Assert.That(grass.BuiltCellCountForTests, Is.EqualTo(baseGrassCells));
                    Assert.That(grass.FlowerCount, Is.EqualTo(baseFlowers));
                    Assert.That(grass.LitterCount, Is.EqualTo(0));
                    Assert.That(grass.NearCount, Is.LessThanOrEqualTo(pcNear));
                }
                Assert.That(atmo.VolumetricTier, Is.EqualTo(VolumetricTier.Off));
                Assert.That(weather.AmbientParticleScale, Is.LessThan(0.55f));

                // Restore Desktop60
                mon.ApplyPreset(PerformancePreset.Desktop60);
                session.ApplyPerformancePreset(PerformancePreset.Desktop60);
                yield return null;
                AssertWorldUnchanged(PerformancePreset.Desktop60);
                if (grass != null) Assert.That(grass.LitterCount, Is.EqualTo(pcLitter));
            }
            finally
            {
                Object.Destroy(session.gameObject);
                Object.Destroy(monGo);
                if (QualitySettings.GetQualityLevel() != prevQuality)
                    QualitySettings.SetQualityLevel(prevQuality, applyExpensiveChanges: true);
                Application.targetFrameRate = prevTargetFps;
                foreach (var kv in urpSnapshot)
                {
                    if (kv.Key == null) continue;
                    kv.Key.renderScale = kv.Value.scale;
                    kv.Key.shadowDistance = kv.Value.shadow;
                    kv.Key.maxAdditionalLightsCount = kv.Value.lights;
                }
            }
        }

        [System.Serializable]
        private sealed class V34TierRow
        {
            public string tier;
            public string resolution;
            public string qualityLevel;
            public string volumetric;
            public string scenario;
            public float coldP95Ms;
            public float warmMedianMs;
            public float warmP95Ms;
            public int over60FpsBudget;
            public int warmCameraSubmissions;
            public int batches;
            public int setPass;
            public int tris;
            public int grassNear;
            public int grassLitter;
            public float gcAllocMeanKb;
        }

        [System.Serializable]
        private sealed class V34Report
        {
            public string gpu;
            public string cpu;
            public double warmupTotalMs;
            public double warmupMaxStepMs;
            public int warmedShaders;
            public float firstMoveCastMs;
            public string firstMoveId;
            public List<V34TierRow> rows = new List<V34TierRow>();
            public List<V34TierRow> v10m1Isolation = new List<V34TierRow>();
        }

        [UnityTest]
        [Timeout(1800000)]
        public IEnumerator Measure_vegetation_quality_tiers_when_requested()
        {
            if (System.Environment.GetEnvironmentVariable("COSMIMERA_PERF") != "1")
                Assert.Ignore("measurement only: set COSMIMERA_PERF=1 and run without -nographics");

            const string Shaders = "Assets/_Project/Art/Shaders/";
            const float RadiusM = 640f;
            const CreatureStage Stage = CreatureStage.Adult;

            var db = Load<GameDatabase>("Assets/_Project/Data/GameDatabase.asset");
            var wild = new List<CreatureDef>();
            var party = new List<CreatureDef>();
            PlanetTypeDef type = null;
            foreach (GameDef d in db.All)
            {
                if (d is CreatureDef c) (c.LineId.StartsWith("starter_") ? party : wild).Add(c);
                else if (d is PlanetTypeDef t && t.Id == "verdant_planet") type = t;
            }
            party.RemoveAll(c => c.Stage != CreatureStage.Adult);
            string balanceJson = Load<TextAsset>(Copy + "balance.json").text;
            Progression progression = Progression.FromJson(balanceJson);
            var copy = new DemoCopy("zh-TW", Load<TextAsset>(Copy + "strings.json").text, Load<TextAsset>(Copy + "names.json").text,
                Load<TextAsset>(Copy + "affixes.json").text, Load<TextAsset>(Copy + "region-themes.json").text,
                Load<TextAsset>(Copy + "quest-templates.json").text, Load<TextAsset>(Copy + "boss-epithets.json").text);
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

            string outDir = PerfOutputDir();
            var report = new V34Report
            {
                gpu = SystemInfo.graphicsDeviceName,
                cpu = SystemInfo.processorType,
            };

            // 1. Progressive shader warmup measurement.
            var variants = AssetDatabase.LoadAssetAtPath<ShaderVariantCollection>(
                "Assets/_Project/Bootstrap/Demo/CosmimeraCoreShaders.shadervariants");
            var streaming = new AssetStreamingRuntime(PerformancePreset.Desktop60, variants);
            int guard = 0;
            while (!streaming.WarmupComplete && guard++ < 60)
            {
                streaming.StepShaderWarmup(4f);
                yield return null;
            }
            report.warmupTotalMs = streaming.WarmupElapsedMs;
            report.warmupMaxStepMs = streaming.MaxWarmupStepMs;
            report.warmedShaders = streaming.WarmedShaderCount;

            int prevQuality = QualitySettings.GetQualityLevel();
            int prevTargetFps = Application.targetFrameRate;
            var urpSnapshot = new Dictionary<UniversalRenderPipelineAsset, (float scale, float shadow, int lights)>();
            void SnapshotUrp()
            {
                if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset cur && !urpSnapshot.ContainsKey(cur))
                    urpSnapshot[cur] = (cur.renderScale, cur.shadowDistance, cur.maxAdditionalLightsCount);
            }
            SnapshotUrp();

            var monGo = new GameObject("V34PerfMon");
            var mon = monGo.AddComponent<RuntimePerformanceMonitor>();
            var transitCsv = new StringBuilder("phase,frame,ms,grassCells,scatterPending,floorUploads,rain,wet,simulationMs,grassBuildMs,scatterDrainMs,farTileMs,floorRefreshMs,meshForMs\n");
            var vfxHost = new GameObject("V34FirstCastVfx");
            var vfxTable = AssetDatabase.LoadAssetAtPath<MoveVfxTable>("Assets/_Project/Bootstrap/Demo/MoveVfxTable.asset");
            var vfxPlayer = new MoveVfxPlayer(vfxHost.transform, vfxTable);

            try
            {
                (PerformancePreset preset, int w, int h)[] tiers =
                {
                    (PerformancePreset.Desktop60, 1920, 1080),
                    (PerformancePreset.SteamDeck800p, 1280, 800),
                    (PerformancePreset.LowSpec, 1280, 720),
                };

                (string name, ulong seed, Season season, float3 dir, float3 right, bool storm, bool glide)[] routes =
                {
                    ("dense_forest", forestSeed, Season.Summer, forestDir, forestRight, false, false),
                    ("flower_meadow", meadowSeed, Season.Spring, meadowDir, meadowRight, false, false),
                    ("storm_forest", forestSeed, Season.Autumn, forestDir, forestRight, true, false),
                    ("high_altitude_glide", forestSeed, Season.Summer, forestDir, forestRight, false, true),
                };

                bool firstCastMeasured = false;
                foreach (var tier in tiers)
                {
                    mon.ApplyPreset(tier.preset);
                    string expectedQuality = tier.preset == PerformancePreset.Desktop60 ? "PC" : "SteamDeck";
                    Assert.That(QualitySettings.names[QualitySettings.GetQualityLevel()], Is.EqualTo(expectedQuality),
                        $"quality level failed to switch for {tier.preset}");
                    Application.targetFrameRate = -1;
                    SnapshotUrp();
                    var target = new RenderTexture(tier.w, tier.h, 24) { name = $"V34Target_{tier.preset}" };
                    try
                    {
                        foreach (var route in routes)
                        {
                            var session = new GameObject($"RunV34_{tier.preset}_{route.name}").AddComponent<RunSession>();
                            session.Configure(copy, CombatBalance.FromJson(balanceJson),
                                Load<InputActionAsset>("Assets/_Project/Settings/Input/InputSystem_Actions.inputactions"),
                                Load<Material>("Assets/_Project/Bootstrap/SandboxTerrain.mat"),
                                new RunSetup
                                {
                                    PlanetType = type, Seed = route.seed, Season = route.season, Radius = RadiusM, BossStage = Stage,
                                    Party = party, PartyIds = Enumerable.Range(1, party.Count).ToList(),
                                    PartyExp = Enumerable.Repeat(progression.XpThreshold(progression.StarterLevel), party.Count).ToList(),
                                    Progression = progression, Materials = MaterialDrops.FromJson(balanceJson),
                                    EnvMaterials = EnvMaterials.FromJson(Load<TextAsset>(Copy + "env-materials.json").text),
                                }, wild, _ => { }, Load<Shader>(Shaders + "ToonTerrain.shader"),
                                Load<Shader>(Shaders + "ToonOutlined.shader"), Load<Shader>(Shaders + "Stars.shader"),
                                new SceneryShaders(Load<Shader>(Shaders + "ToonSky.shader"), Load<Shader>(Shaders + "ToonGrass.shader"),
                                    Load<Shader>(Shaders + "ToonWater.shader"), Load<Shader>(Shaders + "ToonScenery.shader")));

                            float deadline = Time.realtimeSinceStartup + 60f;
                            while (!session.StartedForTests && Time.realtimeSinceStartup < deadline) yield return null;
                            Assert.That(session.StartedForTests, Is.True);
                            session.ApplyPerformancePreset(tier.preset);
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

                            Camera[] cameras = Camera.allCameras;
                            var prev = new RenderTexture[cameras.Length];
                            for (int c = 0; c < cameras.Length; c++)
                            {
                                prev[c] = cameras[c].targetTexture;
                                cameras[c].targetTexture = target;
                            }

                            // Cold 30 frames
                            var coldMs = new List<float>(30);
                            for (int i = 0; i < 30; i++)
                            {
                                yield return null;
                                coldMs.Add(Time.unscaledDeltaTime * 1000f);
                            }
                            coldMs.Sort();

                            // Settle & Warm 120 frames
                            float settleDeadline = Time.realtimeSinceStartup + 25f;
                            while (!session.TerrainSettledForTests && Time.realtimeSinceStartup < settleDeadline) yield return null;
                            for (int i = 0; i < 30; i++) yield return null;

                            // Active cameras render automatically into the target. A manual Render here
                            // would double the GPU workload and invalidate the frame budget comparison.
                            int submissions = 0;
                            void CountSubmission(ScriptableRenderContext context, Camera camera)
                            {
                                if (camera.targetTexture == target) submissions++;
                            }
                            using var batchRec = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count");
                            using var setPassRec = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
                            using var trisRec = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
                            using var gcRec = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 120);
                            using var scatterDrainRec = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "ScatterField.DrainPending");
                            using var scatterLateRec = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "ScatterField.LateUpdate");
                            using var floorRefreshRec = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "ForestFloor.Refresh");
                            using var grassBuildRec = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "GrassField.BuildPending");
                            using var grassRebatchRec = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "GrassField.Rebatch");
                            using var farUpdateRec = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "FarScenery.Update");
                            using var farTileRec = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "FarScenery.BuildTile");
                            using var meshForRec = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "ScatterField.MeshFor");
                            using var simulationRec = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "RunSession.Simulation");
                            static double RecMs(ProfilerRecorder r) => r.Valid ? r.LastValue / 1e6 : -1.0;
                            PlanetTerrain planetTerrain = route.glide ? Object.FindFirstObjectByType<PlanetTerrain>() : null;
                            var glideDiag = route.glide
                                ? new StringBuilder("frame,ms,scatterDrainMs,scatterLateMs,floorRefreshMs,grassBuildMs,grassRebatchMs,farUpdateMs,farTileMs,meshForMs,terrainMs,gcKb,simulationMs\n")
                                : null;
                            var warmMs = new List<float>(120);
                            RenderPipelineManager.beginCameraRendering += CountSubmission;
                            try
                            {
                                for (int i = 0; i < 120; i++)
                                {
                                    if (route.glide)
                                    {
                                        float3 gdir = math.normalize(route.dir + tangent * (i * 0.333f / RadiusM));
                                        session.PlaceCharacterForTests(gdir, 14f);
                                        session.AimGroundForTests(tangent, 14f, 9f);
                                    }
                                    yield return null;
                                    float frameMs = Time.unscaledDeltaTime * 1000f;
                                    warmMs.Add(frameMs);
                                    if (glideDiag != null)
                                    {
                                        double gcFrameKb = gcRec.Valid ? gcRec.LastValue / 1e3 : -1.0;
                                        double terrainMs = planetTerrain != null ? planetTerrain.LastFrameMs : -1.0;
                                        glideDiag.AppendLine(System.FormattableString.Invariant(
                                            $"{i},{frameMs:F4},{RecMs(scatterDrainRec):F3},{RecMs(scatterLateRec):F3},{RecMs(floorRefreshRec):F3},{RecMs(grassBuildRec):F3},{RecMs(grassRebatchRec):F3},{RecMs(farUpdateRec):F3},{RecMs(farTileRec):F3},{RecMs(meshForRec):F3},{terrainMs:F3},{gcFrameKb:F1},{RecMs(simulationRec):F3}"));
                                    }
                                }
                            }
                            finally
                            {
                                RenderPipelineManager.beginCameraRendering -= CountSubmission;
                            }
                            Assert.That(submissions, Is.EqualTo(warmMs.Count), "Expected one URP camera render per measured frame");
                            if (glideDiag != null)
                            {
                                File.WriteAllText(Path.Combine(outDir, $"v34-{tier.preset}-glide.csv"), glideDiag.ToString());
                            }
                            warmMs.Sort();
                            long gcSum = 0;
                            for (int i = 0; i < gcRec.Count; i++) gcSum += gcRec.GetSample(i).Value;
                            var grass = session.GetComponent<GrassField>();
                            report.rows.Add(new V34TierRow
                            {
                                tier = tier.preset.ToString(),
                                resolution = $"{tier.w}x{tier.h}",
                                qualityLevel = QualitySettings.names[QualitySettings.GetQualityLevel()],
                                volumetric = session.AtmosphereForTests.VolumetricTier.ToString(),
                                scenario = route.name,
                                coldP95Ms = coldMs[coldMs.Count * 95 / 100],
                                warmMedianMs = warmMs[warmMs.Count / 2],
                                warmP95Ms = warmMs[warmMs.Count * 95 / 100],
                                warmCameraSubmissions = submissions,
                                over60FpsBudget = warmMs.Count(ms => ms > 1000f / 60f),
                                batches = batchRec.Valid ? (int)batchRec.LastValue : -1,
                                setPass = setPassRec.Valid ? (int)setPassRec.LastValue : -1,
                                tris = trisRec.Valid ? (int)trisRec.LastValue : -1,
                                grassNear = grass != null ? grass.NearCount : 0,
                                grassLitter = grass != null ? grass.LitterCount : 0,
                                gcAllocMeanKb = gcRec.Count > 0 ? (float)(gcSum / (double)gcRec.Count / 1e3) : 0f,
                            });

                            void SaveTarget(string name)
                            {
                                var previous = RenderTexture.active;
                                RenderTexture.active = target;
                                var shot = new Texture2D(tier.w, tier.h, TextureFormat.RGB24, false);
                                shot.ReadPixels(new Rect(0, 0, tier.w, tier.h), 0, 0);
                                RenderTexture.active = previous;
                                File.WriteAllBytes(Path.Combine(outDir, name), shot.EncodeToPNG());
                                Object.Destroy(shot);
                            }
                            if (route.name == "dense_forest" || route.name == "flower_meadow")
                                SaveTarget($"v34-{tier.preset}-{route.name}.png");

                            // First move cast & forest entry/exit transit once on Desktop60 dense_forest.
                            if (!firstCastMeasured && tier.preset == PerformancePreset.Desktop60 && route.name == "dense_forest")
                            {
                                firstCastMeasured = true;
                                string moveId = vfxTable != null && vfxTable.Entries.Count > 0 ? vfxTable.Entries[0].moveId : "";
                                Assert.That(moveId, Is.Not.Null.And.Not.Empty);
                                // Keep synchronous PNG readback and encoding out of the first transit frame.
                                yield return null;
                                var sw = System.Diagnostics.Stopwatch.StartNew();
                                bool played = vfxPlayer.TryPlay(moveId, session.PlayerPositionForTests, tangent, route.dir, CreatureSizeClass.M);
                                yield return null;
                                sw.Stop();
                                Assert.That(played, Is.True, moveId);
                                report.firstMoveId = moveId;
                                report.firstMoveCastMs = (float)sw.Elapsed.TotalMilliseconds;
                                yield return null;

                                var scatter = session.GetComponent<ScatterField>();
                                var front = new int[WeatherField.AttrCount];
                                front[(int)WeatherAttr.Clouds] = 1000;
                                front[(int)WeatherAttr.Rain] = 950;
                                front[(int)WeatherAttr.Wind] = 760;
                                var rain = WeatherDynamics.Resolve(front);
                                var clear = WeatherDynamics.Resolve(new int[WeatherField.AttrCount]);
                                float peakRain = 0f;
                                float liveRain = 0f;
                                for (int i = 0; i < 120; i++)
                                {
                                    if (i == 10) session.PreviewClimateForTests(rain, new[] { 650, 0, 0, 0 }, blend: true);
                                    if (i == 72) session.PreviewClimateForTests(clear, new[] { 350, 0, 0, 0 }, blend: true);
                                    float dist = i < 60 ? i * 0.8f : (120 - i) * 0.8f;
                                    float3 pdir = math.normalize(route.dir + tangent * (dist / RadiusM));
                                    session.PlaceCharacterForTests(pdir, 1.0f);
                                    session.AimGroundForTests(tangent, 12f, 5f);
                                    yield return null;
                                    liveRain = Shader.GetGlobalVector("_CosmiWeatherActive").x;
                                    peakRain = math.max(peakRain, liveRain);
                                    float wet = Shader.GetGlobalVector("_CosmiSceneryWeather").y;
                                    transitCsv.AppendLine(System.FormattableString.Invariant(
                                        $"{(i < 60 ? "exit" : "enter")},{i},{Time.unscaledDeltaTime * 1000f:F3},{(grass != null ? grass.BuiltCellCountForTests : 0)},{(scatter != null ? scatter.PendingCellCountForTests : 0)},{(scatter != null ? scatter.ForestFloorUploadCountForTests : 0)},{liveRain:F3},{wet:F3},{RecMs(simulationRec):F3},{RecMs(grassBuildRec):F3},{RecMs(scatterDrainRec):F3},{RecMs(farTileRec):F3},{RecMs(floorRefreshRec):F3},{RecMs(meshForRec):F3}"));
                                }
                                Assert.That(peakRain, Is.GreaterThan(0f));
                                Assert.That(liveRain, Is.LessThan(peakRain));
                                session.PreviewClimateForTests(clear, new[] { 1000, 0, 0, 0 });
                                yield return new WaitForSeconds(0.6f);
                                session.AimGroundForTests(tangent, 8f, 3.6f);
                                yield return null;
                                SaveTarget("v34-forest-after-rain.png");
                            }

                            // V10-M1 isolation probe on flower_meadow at 1080p under Desktop60.
                            if (tier.preset == PerformancePreset.Desktop60 && route.name == "flower_meadow")
                            {
                                (string label, string quality, float shadow, PerformancePreset gPreset)[] probes =
                                {
                                    ("pc_4x_msaa_shadow80", "PC", 80f, PerformancePreset.Desktop60),
                                    ("pc_4x_msaa_shadow32", "PC", 32f, PerformancePreset.Desktop60),
                                    ("pc_4x_msaa_low_stride", "PC", 80f, PerformancePreset.LowSpec),
                                    ("pc_1x_msaa_scale1", "SteamDeck", 80f, PerformancePreset.Desktop60),
                                };
                                foreach (var p in probes)
                                {
                                    string[] qNames = QualitySettings.names;
                                    for (int qi = 0; qi < qNames.Length; qi++)
                                    {
                                        if (qNames[qi] == p.quality && QualitySettings.GetQualityLevel() != qi)
                                            QualitySettings.SetQualityLevel(qi, applyExpensiveChanges: true);
                                    }
                                    SnapshotUrp();
                                    if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset activeUrp)
                                    {
                                        activeUrp.renderScale = 1f;
                                        activeUrp.shadowDistance = p.shadow;
                                    }
                                    session.ApplyPerformancePreset(p.gPreset);
                                    Application.targetFrameRate = -1;
                                    Assert.That(QualitySettings.names[QualitySettings.GetQualityLevel()], Is.EqualTo(p.quality),
                                        $"isolation probe quality mismatch for {p.label}");
                                    for (int w = 0; w < 15; w++)
                                    {
                                        yield return null;
                                    }
                                    var pm = new List<float>(90);
                                    using var tRec = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
                                    using var sRec = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
                                    using var bRec = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count");
                                    for (int w = 0; w < 90; w++)
                                    {
                                        yield return null;
                                        pm.Add(Time.unscaledDeltaTime * 1000f);
                                    }
                                    pm.Sort();
                                    report.v10m1Isolation.Add(new V34TierRow
                                    {
                                        tier = p.label,
                                        resolution = "1920x1080",
                                        qualityLevel = QualitySettings.names[QualitySettings.GetQualityLevel()],
                                        volumetric = session.AtmosphereForTests.VolumetricTier.ToString(),
                                        scenario = "flower_meadow",
                                        warmMedianMs = pm[pm.Count / 2],
                                        warmP95Ms = pm[pm.Count * 95 / 100],
                                        batches = bRec.Valid ? (int)bRec.LastValue : -1,
                                        setPass = sRec.Valid ? (int)sRec.LastValue : -1,
                                        tris = tRec.Valid ? (int)tRec.LastValue : -1,
                                        grassNear = grass != null ? grass.NearCount : 0,
                                        grassLitter = grass != null ? grass.LitterCount : 0,
                                    });
                                }
                                mon.ApplyPreset(PerformancePreset.Desktop60);
                                Application.targetFrameRate = -1;
                                session.ApplyPerformancePreset(PerformancePreset.Desktop60);
                            }

                            for (int c = 0; c < cameras.Length; c++)
                                if (cameras[c] != null) cameras[c].targetTexture = prev[c];
                            session.PreviewClimateForTests(null);
                            Object.Destroy(session.gameObject);
                            yield return null;
                            yield return null;
                        }
                    }
                    finally
                    {
                        target.Release();
                        Object.Destroy(target);
                    }
                }
            }
            finally
            {
                vfxPlayer.Dispose();
                Object.Destroy(vfxHost);
                Object.Destroy(monGo);
                if (QualitySettings.GetQualityLevel() != prevQuality)
                    QualitySettings.SetQualityLevel(prevQuality, applyExpensiveChanges: true);
                Application.targetFrameRate = prevTargetFps;
                foreach (var kv in urpSnapshot)
                {
                    if (kv.Key == null) continue;
                    kv.Key.renderScale = kv.Value.scale;
                    kv.Key.shadowDistance = kv.Value.shadow;
                    kv.Key.maxAdditionalLightsCount = kv.Value.lights;
                }
            }

            File.WriteAllText(Path.Combine(outDir, "v34-tiers.json"), JsonUtility.ToJson(report, true), new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(outDir, "v34-forest-transit.csv"), transitCsv.ToString(), new UTF8Encoding(false));
            var md = new StringBuilder();
            md.AppendLine("# V34 Quality Tier Comparison & V10-M1 Isolation");
            md.AppendLine("One automatic URP camera render per warm frame. First cast includes the wait for the next frame.");
            md.AppendLine();
            md.AppendLine($"- GPU: `{report.gpu}` · CPU: `{report.cpu}`");
            md.AppendLine($"- Progressive shader warmup: `{report.warmupTotalMs:F2} ms` (max step `{report.warmupMaxStepMs:F2} ms`, shaders `{report.warmedShaders}/{ShaderWarmupPolicy.CoreShaderNames.Length}`)");
            md.AppendLine($"- First move cast (`{report.firstMoveId}`): `{report.firstMoveCastMs:F2} ms`");
            md.AppendLine();
            md.AppendLine("## Tier Matrix");
            md.AppendLine("| Tier | Res | Quality / Vol | Scenario | Cold p95 | Warm Med | Warm p95 | >16.67 ms / 120 | Batches | SetPass | Tris | Near / Litter | GC KB |");
            md.AppendLine("|---|---|---|---|---:|---:|---:|---:|---:|---:|---:|---|---:|");
            foreach (var r in report.rows)
                md.AppendLine($"| `{r.tier}` | {r.resolution} | {r.qualityLevel} / {r.volumetric} | `{r.scenario}` | {r.coldP95Ms:F2} | {r.warmMedianMs:F2} | {r.warmP95Ms:F2} | {r.over60FpsBudget} | {r.batches} | {r.setPass} | {r.tris} | {r.grassNear} / {r.grassLitter} | {r.gcAllocMeanKb:F1} |");
            md.AppendLine();
            md.AppendLine("## V10-M1 Isolation Probe (`flower_meadow` 1920x1080)");
            md.AppendLine("| Probe | Quality / Vol | Warm Med | Warm p95 | Batches | SetPass | Tris | Near / Litter |");
            md.AppendLine("|---|---|---:|---:|---:|---:|---:|---|");
            foreach (var r in report.v10m1Isolation)
                md.AppendLine($"| `{r.tier}` | {r.qualityLevel} / {r.volumetric} | {r.warmMedianMs:F2} | {r.warmP95Ms:F2} | {r.batches} | {r.setPass} | {r.tris} | {r.grassNear} / {r.grassLitter} |");
            File.WriteAllText(Path.Combine(outDir, "v34-tiers.md"), md.ToString(), new UTF8Encoding(false));
        }
    }
}
#endif

