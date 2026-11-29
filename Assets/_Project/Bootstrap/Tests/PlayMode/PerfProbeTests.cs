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
using NUnit.Framework;
using Unity.Profiling;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Profiling;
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
            [Values("verdant_planet", "ocean_planet")] string planet)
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
            var session = new GameObject("Run").AddComponent<RunSession>();
            session.Configure(copy, balance, actions,
                Load<Material>("Assets/_Project/Bootstrap/SandboxTerrain.mat"),
                new RunSetup
                {
                    PlanetType = type, Seed = 2026, Radius = 640f, BossStage = CreatureStage.Adolescent, Party = party,
                    PartyIds = Enumerable.Range(1, party.Count).ToList(),
                    PartyExp = Enumerable.Repeat(progression.XpThreshold(progression.StarterLevel), party.Count).ToList(),
                    Progression = progression, Materials = MaterialDrops.FromJson(Load<TextAsset>(Copy + "balance.json").text),
                    EnvMaterials = EnvMaterials.FromJson(Load<TextAsset>(Copy + "env-materials.json").text),
                }, wild, _ => { }, Load<Shader>("Assets/_Project/Art/Shaders/ToonTerrain.shader"),
                Load<Shader>("Assets/_Project/Art/Shaders/ToonOutlined.shader"), Load<Shader>("Assets/_Project/Art/Shaders/Stars.shader"));

            string rendered;
            float started = Time.realtimeSinceStartup;
            float deadline = started + 60f;
            while (!session.StartedForTests && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(session.StartedForTests, Is.True, "landed within 60 s");
            float landing = Time.realtimeSinceStartup - started;

            // Batchmode PlayMode draws nothing on its own (batches 0), so meshes are never uploaded and GPU, mesh and batch
            // counters miss the real cost. Render the run's cameras into an offscreen 1080p target every sampled frame.
            var target = new RenderTexture(1920, 1080, 24) { name = "PerfProbeTarget" };
            Camera[] cameras = Camera.allCameras;
            var previous = new RenderTexture[cameras.Length];
            for (int c = 0; c < cameras.Length; c++)
            {
                previous[c] = cameras[c].targetTexture;
                cameras[c].targetTexture = target;
            }

            var gcAlloc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", SampleFrames);
            var frames = new List<float>(SampleFrames);
            // Profile the sampled frames to a binary log so the slowest one can be broken down by marker afterwards.
            string rawPath = Path.Combine(Directory.GetCurrentDirectory(), "Logs", $"perf-{planet}.raw");
            Directory.CreateDirectory(Path.GetDirectoryName(rawPath));
            Profiler.logFile = Path.ChangeExtension(rawPath, null);
            Profiler.enableBinaryLog = true;
            Profiler.enabled = true;
            for (int i = 0; i < SampleFrames; i++)
            {
                foreach (Camera cam in cameras)
                {
                    if (cam != null && cam.isActiveAndEnabled) cam.Render();
                }

                yield return null;
                frames.Add(Time.unscaledDeltaTime * 1000f);
            }

            Profiler.enabled = false;
            Profiler.enableBinaryLog = false;
            Profiler.logFile = "";
            rendered = $"cameras rendered {cameras.Length} into 1920x1080";
            long allocated = 0, allocMax = 0;
            for (int i = 0; i < gcAlloc.Count; i++)
            {
                long a = gcAlloc.GetSample(i).Value;
                allocated += a;
                allocMax = System.Math.Max(allocMax, a);
            }

            int allocFrames = gcAlloc.Count;
            gcAlloc.Dispose();

            frames.Sort();
            var report = new StringBuilder();
            report.AppendLine($"planet {planet} · seed 2026 · R 640 · landing {landing:F1} s · {rendered}");
            report.AppendLine($"frame ms over {SampleFrames}: median {frames[SampleFrames / 2]:F2} · p95 {frames[SampleFrames * 95 / 100]:F2} · max {frames[SampleFrames - 1]:F2}");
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

            string dir = Path.Combine(Directory.GetCurrentDirectory(), "Logs");
            Directory.CreateDirectory(dir);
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
            Object.Destroy(shot);

            for (int c = 0; c < cameras.Length; c++)
            {
                if (cameras[c] != null) cameras[c].targetTexture = previous[c];
            }

            target.Release();
            Object.Destroy(target);
            Object.Destroy(session.gameObject);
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
    }
}
#endif
