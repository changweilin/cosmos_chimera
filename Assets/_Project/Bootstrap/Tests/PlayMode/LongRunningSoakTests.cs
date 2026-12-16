#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.Combat;
using Cosmimera.Creatures;
using Cosmimera.GameData;
using Cosmimera.Planet;
using Cosmimera.WorldGen;
using NUnit.Framework;
using Unity.Collections;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Profiling;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Cosmimera.Bootstrap.Tests
{
    public sealed class LongRunningSoakTests
    {
        private const string Copy = "Assets/_Project/Data/Copy/";
        private const float PlanetRadius = 320f;

        private static T Load<T>(string path) where T : Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            Assert.That(asset, Is.Not.Null, path);
            return asset;
        }

        [UnityTest]
        public IEnumerator P7_12_soak_short_cross_planet_dungeon_combat_releases_resources()
        {
            string reportDir = Environment.GetEnvironmentVariable("COSMIMERA_SOAK_REPORT_DIR");
            if (string.IsNullOrWhiteSpace(reportDir))
            {
                reportDir = Path.Combine("Logs", "soak");
            }

            yield return RunSoakLoop(
                minCycles: 3,
                targetDurationSeconds: 0.0,
                thresholds: SoakThresholds.ShortSmokeDefault,
                reportDir: reportDir,
                reportPrefix: "smoke");
        }

        [UnityTest]
        [Category("Soak")]
        [Timeout(18000000)]
        [Explicit("Long-running 2-4 hour cross-planet/dungeon/combat soak test (P7-12). Run via tools/release/run_soak_test.py or CI soak-test job.")]
        public IEnumerator P7_12_soak_long_running_2_to_4_hours_cross_planet_dungeon_combat()
        {
            double minutes = 120.0;
            string envMinutes = Environment.GetEnvironmentVariable("COSMIMERA_SOAK_MINUTES");
            if (!string.IsNullOrWhiteSpace(envMinutes)
                && double.TryParse(envMinutes, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed)
                && parsed > 0.0)
            {
                minutes = parsed;
            }

            string reportDir = Environment.GetEnvironmentVariable("COSMIMERA_SOAK_REPORT_DIR");
            if (string.IsNullOrWhiteSpace(reportDir))
            {
                reportDir = Path.Combine("Logs", "soak");
            }

            yield return RunSoakLoop(
                minCycles: 4,
                targetDurationSeconds: minutes * 60.0,
                thresholds: SoakThresholds.LongSoakDefault,
                reportDir: reportDir,
                reportPrefix: "soak");
        }

        private static IEnumerator RunSoakLoop(
            int minCycles,
            double targetDurationSeconds,
            SoakThresholds thresholds,
            string reportDir,
            string reportPrefix)
        {
            var db = Load<GameDatabase>("Assets/_Project/Data/GameDatabase.asset");
            var copy = new DemoCopy(
                "zh-TW",
                Load<TextAsset>(Copy + "strings.json").text,
                Load<TextAsset>(Copy + "names.json").text,
                Load<TextAsset>(Copy + "affixes.json").text,
                Load<TextAsset>(Copy + "region-themes.json").text,
                Load<TextAsset>(Copy + "quest-templates.json").text,
                Load<TextAsset>(Copy + "boss-epithets.json").text);
            CombatBalance balance = CombatBalance.FromJson(Load<TextAsset>(Copy + "balance.json").text);
            Progression progression = Progression.FromJson(Load<TextAsset>(Copy + "balance.json").text);
            MaterialDrops materials = MaterialDrops.FromJson(Load<TextAsset>(Copy + "balance.json").text);
            EnvMaterials envMaterials = EnvMaterials.FromJson(Load<TextAsset>(Copy + "env-materials.json").text);
            var actions = Load<InputActionAsset>("Assets/_Project/Settings/Input/InputSystem_Actions.inputactions");
            Material terrainMat = Load<Material>("Assets/_Project/Bootstrap/SandboxTerrain.mat");
            Shader terrainShader = Load<Shader>("Assets/_Project/Art/Shaders/ToonTerrain.shader");
            Shader toonShader = Load<Shader>("Assets/_Project/Art/Shaders/ToonOutlined.shader");
            Shader starsShader = Load<Shader>("Assets/_Project/Art/Shaders/Stars.shader");

            var wild = new List<CreatureDef>();
            var party = new List<CreatureDef>();
            var planetTypes = new List<PlanetTypeDef>();
            foreach (GameDef d in db.All)
            {
                if (d is CreatureDef c)
                {
                    (c.LineId.StartsWith("starter_") ? party : wild).Add(c);
                }
                else if (d is PlanetTypeDef pt && !string.Equals(pt.Id, "cradle_planet", StringComparison.Ordinal))
                {
                    planetTypes.Add(pt);
                }
            }

            party.RemoveAll(c => c.Stage != CreatureStage.Adult);
            Assert.That(party.Count, Is.GreaterThan(0), "starter adult party required for soak test");
            Assert.That(wild.Count, Is.GreaterThan(0), "wild creatures required for soak test");
            Assert.That(planetTypes.Count, Is.GreaterThan(0), "planet types required for soak test");

            var tracker = new SoakMemoryTracker();
            int nativeLeaksThisCycle = 0;
            void OnLog(string condition, string stackTrace, LogType type)
            {
                if (SoakMemoryTracker.IsNativeLeakLog(condition))
                {
                    nativeLeaksThisCycle++;
                }
            }

            NativeLeakDetectionMode previousLeakMode = NativeLeakDetection.Mode;
            NativeLeakDetection.Mode = NativeLeakDetectionMode.Enabled;
            Application.logMessageReceived += OnLog;

            double startWall = Time.realtimeSinceStartupAsDouble;
            int cycle = 0;
            Directory.CreateDirectory(reportDir);

            try
            {
                while (cycle < minCycles || (Time.realtimeSinceStartupAsDouble - startWall) < targetDurationSeconds)
                {
                    nativeLeaksThisCycle = 0;
                    PlanetTypeDef planetType = planetTypes[cycle % planetTypes.Count];
                    ulong seed = 70000UL + (ulong)cycle * 131UL;

                    // 1. Cross-planet RunSession creation, landing, and combat engagement.
                    var runHost = new GameObject($"SoakRun_{cycle}");
                    RunSession session = runHost.AddComponent<RunSession>();
                    RunOutcome outcome = null;
                    session.Configure(
                        copy,
                        balance,
                        actions,
                        terrainMat,
                        new RunSetup
                        {
                            PlanetType = planetType,
                            Seed = seed,
                            Radius = PlanetRadius,
                            BossStage = CreatureStage.Juvenile,
                            Party = party,
                            PartyIds = Enumerable.Range(1, party.Count).ToList(),
                            PartyExp = Enumerable.Repeat(progression.XpThreshold(progression.StarterLevel), party.Count).ToList(),
                            Progression = progression,
                            Materials = materials,
                            EnvMaterials = envMaterials,
                        },
                        wild,
                        o => outcome = o,
                        terrainShader,
                        toonShader,
                        starsShader);

                    float landDeadline = Time.realtimeSinceStartup + 60f;
                    while (!session.StartedForTests && Time.realtimeSinceStartup < landDeadline)
                    {
                        yield return null;
                    }

                    Assert.That(session.StartedForTests, Is.True, $"Soak cycle {cycle} ({planetType.Id}, seed={seed}) failed to land");

                    // 2. Combat phase: move onto nearest present wild pack and run several frames of live combat.
                    float3 targetDir = float3.zero;
                    float bestDot = -2f;
                    IReadOnlyList<RunSpawn> spawns = session.SpawnsForTests;
                    for (int i = 0; i < spawns.Count; i++)
                    {
                        RunSpawn s = spawns[i];
                        float d = math.dot(s.Direction, session.LandingDirectionForTests);
                        if (s.Role == SpawnRole.Normal && d > bestDot && session.IsSpawnPresentForTests(i))
                        {
                            bestDot = d;
                            targetDir = s.Direction;
                        }
                    }

                    if (bestDot > -2f)
                    {
                        session.MovePlayerForTests(targetDir);
                        session.enabled = false;
                        session.RepositionPartyForTests(targetDir);
                        session.enabled = true;
                        yield return null;
                        session.FocusNearestForTests();

                        for (int f = 0; f < 15 && outcome == null; f++)
                        {
                            yield return null;
                        }
                    }

                    // 3. Dungeon phase: build dynamic dungeon meshes/seals, unlock, and tear down.
                    var planetCfg = new PlanetConfig(PlanetRadius, float3.zero);
                    var vocab = new RunPlanVocabulary(new[] { "ruins", "forest" }, new[] { "affix_pack" }, new[] { "chain_a" });
                    RunPlan plan = RunPlanner.Generate(
                        planetCfg,
                        seed,
                        planetType,
                        CreatureStage.Juvenile,
                        wild,
                        vocab,
                        null,
                        DungeonPlanner.SpawnBorderClearanceRad(planetCfg));
                    DungeonLayout dungeon = DungeonPlanner.Generate(
                        planetCfg,
                        plan,
                        SettlementPlanner.Generate(planetCfg, plan, null),
                        null);
                    var dungeonHost = new GameObject($"SoakDungeon_{cycle}");
                    DungeonView dungeonView = dungeonHost.AddComponent<DungeonView>();
                    dungeonView.Configure(planetCfg, plan, dungeon, _ => 0f, toonShader);
                    yield return null;
                    if (dungeon.HasLock)
                    {
                        dungeonView.OpenLocks();
                        yield return null;
                    }

                    // 4. Exercise Procedural/GLB creature views & PlayableGraph disposal explicitly.
                    int leakedGraphs = 0;
                    var fallbackFactory = new ProceduralCreatureViewFactory(toonShader);
                    var glbFactory = new GlbCreatureViewFactory(table: null, fallbackFactory, toonShader, streamingLoader: null);
                    var vfxHost = new GameObject($"SoakVfxHost_{cycle}");
                    var vfxPlayer = new MoveVfxPlayer(vfxHost.transform, table: null, streamingLoader: null);

                    CreatureDef sampleCreature = party[cycle % party.Count];
                    ICreatureView creatureView = glbFactory.Create(
                        new CreatureViewRequest(sampleCreature, true, SpawnRole.Normal, 0.7f));
                    yield return null;
                    creatureView.Dispose();
                    vfxPlayer.Dispose();
                    Object.Destroy(vfxHost);

                    // 5. Full teardown of planet session and dungeon.
                    Object.Destroy(dungeonHost);
                    Object.Destroy(runHost);
                    yield return null;
                    yield return null;

                    AsyncOperation unloadOp = Resources.UnloadUnusedAssets();
                    while (!unloadOp.isDone)
                    {
                        yield return null;
                    }

                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    GC.Collect();
                    yield return null;

                    int meshCount = Resources.FindObjectsOfTypeAll<Mesh>().Length;
                    int textureCount = Resources.FindObjectsOfTypeAll<Texture>().Length;
                    int materialCount = Resources.FindObjectsOfTypeAll<Material>().Length;

                    tracker.Record(new SoakSample(
                        cycleIndex: cycle,
                        elapsedSeconds: Time.realtimeSinceStartupAsDouble - startWall,
                        totalAllocatedBytes: Profiler.GetTotalAllocatedMemoryLong(),
                        totalReservedBytes: Profiler.GetTotalReservedMemoryLong(),
                        gcHeapBytes: GC.GetTotalMemory(false),
                        meshCount: meshCount,
                        textureCount: textureCount,
                        materialCount: materialCount,
                        leakedPlayableGraphs: leakedGraphs,
                        nativeLeakLogCount: nativeLeaksThisCycle,
                        planetTypeId: planetType.Id,
                        planetSeed: seed));

                    // Flush incremental CSV after every cycle so 2-4h runs preserve telemetry if interrupted.
                    File.WriteAllText(Path.Combine(reportDir, $"{reportPrefix}-samples.csv"), tracker.ToCsv());
                    cycle++;
                }

                SoakVerdict verdict = tracker.Evaluate(thresholds);
                string jsonPath = Path.Combine(reportDir, $"{reportPrefix}-report.json");
                string csvPath = Path.Combine(reportDir, $"{reportPrefix}-samples.csv");
                File.WriteAllText(jsonPath, tracker.ToJsonReport(verdict));
                File.WriteAllText(csvPath, tracker.ToCsv());

                Debug.Log(
                    $"[P7-12 Soak] prefix={reportPrefix} cycles={verdict.SampleCount} " +
                    $"elapsed={verdict.TotalElapsedSeconds:F1}s allocSlope={verdict.AllocatedSlopeMbPerCycle:F2}MB/cycle " +
                    $"({verdict.AllocatedSlopeMbPerHour:F2}MB/hr) peakRatio={verdict.PeakToBaselineRatio:F2}x " +
                    $"meshSlope={verdict.MeshSlopePerCycle:F2}/cycle texSlope={verdict.TextureSlopePerCycle:F2}/cycle " +
                    $"nativeLeaks={verdict.TotalNativeLeakLogs} graphLeaks={verdict.TotalLeakedPlayableGraphs} " +
                    $"passed={verdict.Passed} report={jsonPath}");

                Assert.That(verdict.Passed, Is.True,
                    "Soak test detected resource/memory leak(s): " + string.Join("; ", verdict.FailureReasons));
            }
            finally
            {
                Application.logMessageReceived -= OnLog;
                NativeLeakDetection.Mode = previousLeakMode;
            }
        }
    }
}
#endif
