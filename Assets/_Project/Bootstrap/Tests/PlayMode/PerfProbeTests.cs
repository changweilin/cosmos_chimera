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

            var frames = new List<float>(SampleFrames);
            for (int i = 0; i < SampleFrames; i++)
            {
                foreach (Camera cam in cameras)
                {
                    if (cam != null && cam.isActiveAndEnabled) cam.Render();
                }

                yield return null;
                frames.Add(Time.unscaledDeltaTime * 1000f);
            }

            rendered = $"cameras rendered {cameras.Length} into 1920x1080";

            frames.Sort();
            var report = new StringBuilder();
            report.AppendLine($"planet {planet} · seed 2026 · R 640 · landing {landing:F1} s · {rendered}");
            report.AppendLine($"frame ms over {SampleFrames}: median {frames[SampleFrames / 2]:F2} · p95 {frames[SampleFrames * 95 / 100]:F2} · max {frames[SampleFrames - 1]:F2}");
            report.AppendLine($"managed heap growth {(Profiler.GetMonoUsedSizeLong() - gcBefore) / 1e6:F1} MB");
            for (int i = 0; i < Counters.Length; i++)
            {
                long v = recorders[i].Valid ? recorders[i].LastValue : -1;
                bool bytes = Counters[i].category == ProfilerCategory.Memory;
                report.AppendLine($"{Counters[i].counter}: {(v < 0 ? "n/a" : bytes ? $"{v / 1e6:F1} MB" : v.ToString())}");
                recorders[i].Dispose();
            }

            AppendLargest<Mesh>(report, "meshes");
            AppendLargest<Texture>(report, "textures");
            AppendLargest<AudioClip>(report, "audio clips");

            string dir = Path.Combine(Directory.GetCurrentDirectory(), "Logs");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, $"perf-{planet}.txt"), report.ToString(), new UTF8Encoding(false));
            Debug.Log(report.ToString());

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
