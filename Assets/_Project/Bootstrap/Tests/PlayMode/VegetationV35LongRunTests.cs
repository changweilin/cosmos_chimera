#if UNITY_EDITOR
using System;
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
using Cosmimera.Save;
using Cosmimera.WorldGen;
using NUnit.Framework;
using Unity.Collections;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Cosmimera.Bootstrap.Tests
{
    public sealed class VegetationV35LongRunTests
    {
        private const string Copy = "Assets/_Project/Data/Copy/";
        private const string Shaders = "Assets/_Project/Art/Shaders/";
        private const float RadiusM = 320f;
        private readonly List<GameObject> _created = new List<GameObject>();

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            for (int i = 0; i < _created.Count; i++)
            {
                if (_created[i] != null) Object.Destroy(_created[i]);
            }
            _created.Clear();
            yield return null;
            yield return null;
        }

        private static T Load<T>(string path) where T : Object
        {
            var a = AssetDatabase.LoadAssetAtPath<T>(path);
            Assert.That(a, Is.Not.Null, path);
            return a;
        }

        private static string OutputDir()
        {
            string env = Environment.GetEnvironmentVariable("COSMIMERA_V35_DIR");
            string dir = string.IsNullOrWhiteSpace(env)
                ? Path.Combine(Directory.GetCurrentDirectory(), "Logs", "V35", "final")
                : Path.IsPathRooted(env) ? env : Path.Combine(Directory.GetCurrentDirectory(), env);
            Directory.CreateDirectory(dir);
            return dir;
        }

        private static bool IsFinite(Vector3 v) =>
            float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z);

        private static void LoadFixtures(
            out DemoCopy copy,
            out string balanceJson,
            out Progression progression,
            out InputActionAsset actions,
            out Material terrainMat,
            out SceneryShaders scenery,
            out List<CreatureDef> party,
            out List<CreatureDef> wild,
            out List<PlanetTypeDef> planets)
        {
            var db = Load<GameDatabase>("Assets/_Project/Data/GameDatabase.asset");
            balanceJson = Load<TextAsset>(Copy + "balance.json").text;
            progression = Progression.FromJson(balanceJson);
            copy = new DemoCopy("zh-TW", Load<TextAsset>(Copy + "strings.json").text, Load<TextAsset>(Copy + "names.json").text,
                Load<TextAsset>(Copy + "affixes.json").text, Load<TextAsset>(Copy + "region-themes.json").text,
                Load<TextAsset>(Copy + "quest-templates.json").text, Load<TextAsset>(Copy + "boss-epithets.json").text);
            actions = Load<InputActionAsset>("Assets/_Project/Settings/Input/InputSystem_Actions.inputactions");
            terrainMat = Load<Material>("Assets/_Project/Bootstrap/SandboxTerrain.mat");
            scenery = new SceneryShaders(Load<Shader>(Shaders + "ToonSky.shader"), Load<Shader>(Shaders + "ToonGrass.shader"),
                Load<Shader>(Shaders + "ToonWater.shader"), Load<Shader>(Shaders + "ToonScenery.shader"));

            party = new List<CreatureDef>();
            wild = new List<CreatureDef>();
            planets = new List<PlanetTypeDef>();
            foreach (GameDef d in db.All)
            {
                if (d is CreatureDef c) (c.LineId.StartsWith("starter_") ? party : wild).Add(c);
                else if (d is PlanetTypeDef pt && !string.Equals(pt.Id, "cradle_planet", StringComparison.Ordinal)) planets.Add(pt);
            }
            party.RemoveAll(c => c.Stage != CreatureStage.Adult);
        }

        private RunSession SpawnRun(
            string name,
            PlanetTypeDef type,
            ulong seed,
            Season? season,
            RunCheckpointSave checkpoint,
            DemoCopy copy,
            string balanceJson,
            Progression progression,
            InputActionAsset actions,
            Material terrainMat,
            SceneryShaders scenery,
            List<CreatureDef> party,
            List<CreatureDef> wild)
        {
            var go = new GameObject(name);
            _created.Add(go);
            var s = go.AddComponent<RunSession>();
            s.Configure(copy, CombatBalance.FromJson(balanceJson), actions, terrainMat,
                new RunSetup
                {
                    PlanetType = type,
                    Seed = seed,
                    Season = season,
                    Radius = RadiusM,
                    BossStage = CreatureStage.Juvenile,
                    Party = party,
                    PartyIds = Enumerable.Range(1, party.Count).ToList(),
                    PartyExp = Enumerable.Repeat(progression.XpThreshold(progression.StarterLevel), party.Count).ToList(),
                    Progression = progression,
                    Materials = MaterialDrops.FromJson(balanceJson),
                    EnvMaterials = EnvMaterials.FromJson(Load<TextAsset>(Copy + "env-materials.json").text),
                    ResumeCheckpoint = checkpoint,
                }, wild, _ => { }, Load<Shader>(Shaders + "ToonTerrain.shader"),
                Load<Shader>(Shaders + "ToonOutlined.shader"), Load<Shader>(Shaders + "Stars.shader"), scenery);
            return s;
        }

        [UnityTest]
        [Timeout(600000)]
        public IEnumerator V35_cross_face_poles_orbit_teleport_and_recycled_cells()
        {
            // 1. Direct V06-M1 cell recycling regression on GrassField.
            float3 up = math.normalize(new float3(0f, 1f, 0.2f));
            var config = new PlanetConfig(RadiusM, float3.zero);
            bool underwaterMode = false;
            var grassGo = new GameObject("V06M1_GrassRecycle");
            _created.Add(grassGo);
            GrassField isolated = grassGo.AddComponent<GrassField>();
            isolated.Configure(
                config,
                12345UL,
                _ => underwaterMode ? -5f : 4f,
                null,
                () => config.ToWorld(up, 0f),
                PlanetLook.GrassMaterial(Shader.Find("Cosmimera/ToonGrass"), "verdant_planet", config, 30f, GrassField.RadiusM),
                1f,
                20f,
                0.98f,
                0.5f,
                new[] { Color.yellow, Color.white, Color.magenta, Color.blue },
                _ => "forest");
            for (int f = 0; f < 45; f++) yield return null;
            Assert.That(isolated.CoverCount, Is.GreaterThan(0), "expected forest cover before recycling");
            Assert.That(isolated.LitterCount, Is.GreaterThan(0), "expected litter before recycling");

            // Move antipodally to drop and pool all built cells, switch terrain underwater, and return so pooled cells hit early-return.
            float3 anti = -up;
            var focusField = typeof(GrassField).GetField("_focus", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            focusField.SetValue(isolated, (Func<float3>)(() => config.ToWorld(anti, 0f)));
            underwaterMode = true;
            for (int f = 0; f < 10; f++) yield return null;
            focusField.SetValue(isolated, (Func<float3>)(() => config.ToWorld(up, 0f)));
            for (int f = 0; f < 45; f++) yield return null;

            Assert.That(isolated.CoverCount, Is.EqualTo(0), "V06-M1 regression: recycled underwater cell leaked CoverCount");
            Assert.That(isolated.LitterCount, Is.EqualTo(0), "V06-M1 regression: recycled underwater cell leaked LitterCount");
            int leakedRoots = 0;
            foreach (Matrix4x4 _ in isolated.RootsForTests()) leakedRoots++;
            Assert.That(leakedRoots, Is.EqualTo(0), "V06-M1 regression: recycled underwater cell leaked RootsForTests");
            Object.Destroy(grassGo);
            yield return null;

            // 2. Live cross-face seams, poles, high-speed meridian orbit, and antipodal teleport.
            LoadFixtures(out var copy, out var balanceJson, out var progression, out var actions, out var terrainMat,
                out var scenery, out var party, out var wild, out var planets);
            PlanetTypeDef verdant = planets.First(p => p.Id == "verdant_planet");
            RunSession session = SpawnRun("RunV35_Nav", verdant, 42001UL, Season.Summer, null, copy, balanceJson, progression,
                actions, terrainMat, scenery, party, wild);
            try
            {
                float deadline = Time.realtimeSinceStartup + 60f;
                while (!session.StartedForTests && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(session.StartedForTests, Is.True);
                session.SuspendCameraForTests();

                var waypoints = new List<float3>
                {
                    math.normalize(new float3(1f, 0f, 1f)),   // PosX <-> PosZ seam
                    math.normalize(new float3(1f, 1f, 0f)),   // PosX <-> PosY seam
                    math.normalize(new float3(1f, 1f, 1f)),   // Tri-face corner
                    new float3(0f, 1f, 0f),                   // North pole
                    new float3(0f, -1f, 0f),                  // South pole
                    math.normalize(new float3(-1f, -1f, -1f)),// Antipodal teleport
                };
                // Rapid 36-step meridian orbit.
                for (int i = 0; i < 36; i++)
                {
                    float a = i * (math.PI * 2f / 36f);
                    waypoints.Add(new float3(math.cos(a), math.sin(a), 0f));
                }

                GrassField grass = session.GetComponent<GrassField>();
                ScatterField scatter = session.GetComponent<ScatterField>();
                FarScenery far = session.GetComponent<FarScenery>();

                for (int i = 0; i < waypoints.Count; i++)
                {
                    session.TeleportCharacterForTests(waypoints[i], 1.5f);
                    yield return null;
                    yield return null;
                    Assert.That(IsFinite((Vector3)session.PlayerPositionForTests), Is.True, $"non-finite player pos at step {i}");
                    if (grass != null)
                    {
                        Assert.That(grass.BuiltCellCountForTests, Is.LessThan(800), $"unbounded grass cells at step {i}");
                    }
                    if (scatter != null)
                    {
                        Assert.That(scatter.LiveCount, Is.LessThan(3000), $"unbounded scatter at step {i}");
                    }
                    if (far != null)
                    {
                        Assert.That(far.BuiltTileCount, Is.LessThan(200), $"unbounded far tiles at step {i}");
                    }
                }
            }
            finally
            {
                if (session != null) Object.Destroy(session.gameObject);
            }
            yield return null;
            yield return null;
        }

        [UnityTest]
        [Timeout(600000)]
        public IEnumerator V35_indoor_outdoor_destructibles_and_particles()
        {
            LoadFixtures(out var copy, out var balanceJson, out var progression, out var actions, out var terrainMat,
                out var scenery, out var party, out var wild, out var planets);
            PlanetTypeDef verdant = planets.First(p => p.Id == "verdant_planet");
            RunSession session = SpawnRun("RunV35_Indoor", verdant, 42002UL, Season.Autumn, null, copy, balanceJson, progression,
                actions, terrainMat, scenery, party, wild);
            try
            {
                float deadline = Time.realtimeSinceStartup + 60f;
                while (!session.StartedForTests && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(session.StartedForTests, Is.True);
                session.SuspendCameraForTests();

                var vals = new int[WeatherField.AttrCount];
                vals[(int)WeatherAttr.Wind] = 1000;
                vals[(int)WeatherAttr.Rain] = 900;
                vals[(int)WeatherAttr.Clouds] = 1000;
                session.PreviewClimateForTests(WeatherDynamics.Resolve(vals), new[] { 420, 0, 0, 0 });
                session.UpdateEnvironmentForTests();
                for (int f = 0; f < 10; f++) yield return null;

                LocalWeatherView weather = session.WeatherViewForTests;
                Assert.That(weather, Is.Not.Null);
                Assert.That(weather.AnyEmittingForTests(), Is.True, "expected active storm emission outdoors");

                // Destroy a live scatter item and add duplicate scorch marks for its id.
                ScatterField scatter = session.GetComponent<ScatterField>();
                FireView fire = session.FireViewForTests;
                var liveItems = new List<(long key, float3 pos, ScatterShape shape, float size)>();
                scatter.CopyLiveItemsForTests(liveItems);
                long removedKey = -1;
                float3 removedDir = session.LandingDirectionForTests;
                for (int i = 0; i < liveItems.Count; i++)
                {
                    if (liveItems[i].shape == ScatterShape.Tree || liveItems[i].shape == ScatterShape.Rock)
                    {
                        removedKey = liveItems[i].key;
                        removedDir = math.normalize(liveItems[i].pos);
                        scatter.Remove(removedKey);
                        if (fire != null)
                        {
                            fire.Scorch(liveItems[i].pos, removedDir, 1.2f, FireKind.Crown, removedKey);
                            fire.Scorch(liveItems[i].pos, removedDir, 1.2f, FireKind.Crown, removedKey);
                            Assert.That(fire.ScarCountForTests, Is.EqualTo(1), "scorch scar must deduplicate by objectId");
                        }
                        break;
                    }
                }

                // Enter interior: floor mask cleared, all weather particles cleared, fog density 0.
                session.SetInteriorStateForTests(true);
                yield return null;
                yield return null;
                Assert.That(Shader.GetGlobalTexture("_CosmiForestFloor"), Is.Null, "stale ForestFloor mask indoors");
                Assert.That(Shader.GetGlobalVector("_CosmiFloorOrigin"), Is.EqualTo(Vector4.zero), "stale _CosmiFloorOrigin indoors");
                Assert.That(weather.AnyEmittingForTests(), Is.False, "weather particles still emitting indoors");
                Assert.That(weather.ActiveParticleCountForTests(), Is.EqualTo(0), "weather particle residue indoors");
                Assert.That(session.AtmosphereForTests.FogMediumForTests.DensityPerM, Is.EqualTo(0f), "fog density must be 0 indoors");

                // Exit interior, travel >120 m away and return: removed item must remain gone (no ghost tree).
                session.SetInteriorStateForTests(false);
                float3 farDir = math.normalize(math.cross(removedDir, math.abs(removedDir.y) < 0.9f ? new float3(0, 1, 0) : new float3(1, 0, 0)));
                session.TeleportCharacterForTests(math.normalize(removedDir + farDir * 0.6f), 1.5f);
                for (int f = 0; f < 10; f++) yield return null;
                session.TeleportCharacterForTests(removedDir, 1.5f);
                for (int f = 0; f < 10; f++) yield return null;

                Assert.That(Shader.GetGlobalTexture("_CosmiForestFloor"), Is.Not.Null, "ForestFloor failed to restore outdoors");
                if (removedKey >= 0)
                {
                    scatter.CopyLiveItemsForTests(liveItems);
                    bool resurrected = liveItems.Any(it => it.key == removedKey);
                    Assert.That(resurrected, Is.False, "removed scatter item reappeared after leaving and returning");
                }
            }
            finally
            {
                if (session != null)
                {
                    session.PreviewClimateForTests(null);
                    Object.Destroy(session.gameObject);
                }
            }
            yield return null;
            yield return null;
        }

        [UnityTest]
        [Timeout(900000)]
        public IEnumerator V35_planet_switch_save_load_memory_and_reproducibility()
        {
            LoadFixtures(out var copy, out var balanceJson, out var progression, out var actions, out var terrainMat,
                out var scenery, out var party, out var wild, out var planets);

            string[] planetOrder = { "verdant_planet", "lava_planet", "ice_crystal_planet", "twilight_planet" };
            var tracker = new SoakMemoryTracker();
            int nativeLeaksThisCycle = 0;
            void OnLog(string condition, string stackTrace, LogType type)
            {
                if (SoakMemoryTracker.IsNativeLeakLog(condition)) nativeLeaksThisCycle++;
            }

            NativeLeakDetectionMode prevLeakMode = NativeLeakDetection.Mode;
            NativeLeakDetection.Mode = NativeLeakDetectionMode.Enabled;
            Application.logMessageReceived += OnLog;
            int prevQuality = QualitySettings.GetQualityLevel();
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            float prevScale = urp != null ? urp.renderScale : 1f;
            float prevShadow = urp != null ? urp.shadowDistance : 80f;
            int prevLights = urp != null ? urp.maxAdditionalLightsCount : 4;

            string outDir = OutputDir();
            double startWall = Time.realtimeSinceStartupAsDouble;

            try
            {
                for (int cycle = 0; cycle < planetOrder.Length; cycle++)
                {
                    nativeLeaksThisCycle = 0;
                    PlanetTypeDef pt = planets.FirstOrDefault(p => p.Id == planetOrder[cycle]) ?? planets[cycle % planets.Count];
                    ulong seed = 91000UL + (ulong)cycle * 17UL;

                    RunSession s = SpawnRun($"RunV35_Cycle_{cycle}", pt, seed, null, null, copy, balanceJson, progression,
                        actions, terrainMat, scenery, party, wild);
                    float deadline = Time.realtimeSinceStartup + 60f;
                    while (!s.StartedForTests && Time.realtimeSinceStartup < deadline) yield return null;
                    Assert.That(s.StartedForTests, Is.True, $"cycle {cycle} ({pt.Id}) failed to land");
                    for (int f = 0; f < 10; f++) yield return null;

                    Object.Destroy(s.gameObject);
                    yield return null;
                    yield return null;
                    AsyncOperation unloadOp = Resources.UnloadUnusedAssets();
                    while (!unloadOp.isDone) yield return null;
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    GC.Collect();
                    yield return null;

                    tracker.Record(new SoakSample(
                        cycleIndex: cycle,
                        elapsedSeconds: Time.realtimeSinceStartupAsDouble - startWall,
                        totalAllocatedBytes: Profiler.GetTotalAllocatedMemoryLong(),
                        totalReservedBytes: Profiler.GetTotalReservedMemoryLong(),
                        gcHeapBytes: GC.GetTotalMemory(false),
                        meshCount: Resources.FindObjectsOfTypeAll<Mesh>().Length,
                        textureCount: Resources.FindObjectsOfTypeAll<Texture>().Length,
                        materialCount: Resources.FindObjectsOfTypeAll<Material>().Length,
                        leakedPlayableGraphs: 0,
                        nativeLeakLogCount: nativeLeaksThisCycle,
                        planetTypeId: pt.Id,
                        planetSeed: seed));
                }

                SoakVerdict verdict = tracker.Evaluate(SoakThresholds.ShortSmokeDefault);
                File.WriteAllText(Path.Combine(outDir, "v35-samples.csv"), tracker.ToCsv(), new UTF8Encoding(false));

                // Save / Load checkpoint round-trip across a fresh RunSession (within 25 deg of landing to respect ViewOrbit's <=90 deg step contract; >90 deg resume logged in tech-debt.md).
                PlanetTypeDef verdant = planets.First(p => p.Id == "verdant_planet");
                var cpConfig = new PlanetConfig(RadiusM, float3.zero);
                var cpVocab = new RunPlanVocabulary(new[] { "ruins", "forest" }, new[] { "affix_pack" }, new[] { "chain_a" });
                RunPlan cpPlan = RunPlanner.Generate(cpConfig, 555123UL, verdant, CreatureStage.Juvenile, wild, cpVocab, null,
                    DungeonPlanner.SpawnBorderClearanceRad(cpConfig));
                float3 landing = cpPlan.LandingDirection;
                PlanetFrame landingFrame = PlanetFrame.FromUp(landing);
                float3 targetDir = math.normalize(landing + landingFrame.East * 0.25f);
                var cp = new RunCheckpointSave(SaveWorldKind.RandomPlanet, SaveCheckpointKind.RandomPreSurfaceBoss,
                    555123UL, verdant.Id, PlanetSize.Asteroid, CreatureStage.Juvenile,
                    targetDir.x, targetDir.y, targetDir.z,
                    discoveredSettlements: new[] { 0 }, surfaceBossDefeated: false, dungeonBossDefeated: false);
                var save = new LobbySave();
                save.SetCheckpoint(cp);
                string json = save.ToJson();
                LobbySave reloaded = LobbySave.FromJson(json, progression, _ => CreatureStage.Juvenile);
                Assert.That(reloaded.ActiveCheckpoint, Is.Not.Null);
                Assert.That(reloaded.ActiveCheckpoint.PlanetSeed, Is.EqualTo(555123UL));

                RunSession restored = SpawnRun("RunV35_Restored", verdant, reloaded.ActiveCheckpoint.PlanetSeed, null,
                    reloaded.ActiveCheckpoint, copy, balanceJson, progression, actions, terrainMat, scenery, party, wild);
                float restoreDeadline = Time.realtimeSinceStartup + 60f;
                while (!restored.StartedForTests && Time.realtimeSinceStartup < restoreDeadline) yield return null;
                Assert.That(restored.StartedForTests, Is.True);
                float3 restoredDir = restored.DirectionForTests(restored.PlayerPositionForTests);
                Assert.That(math.dot(restoredDir, targetDir), Is.GreaterThan(0.99f), "checkpoint restore dir mismatch");
                Object.Destroy(restored.gameObject);
                yield return null;

                // Cross-preset rule snapshot reproducibility.
                var monGo = new GameObject("V35PerfMon");
                _created.Add(monGo);
                var mon = monGo.AddComponent<RuntimePerformanceMonitor>();
                ulong hashPc = 0, hashDeck = 0, hashLow = 0;
                try
                {
                    mon.ApplyPreset(PerformancePreset.Desktop60);
                    hashPc = ComputeSnapshotHash(verdant, wild, 20261221UL, RadiusM);
                    mon.ApplyPreset(PerformancePreset.SteamDeck800p);
                    hashDeck = ComputeSnapshotHash(verdant, wild, 20261221UL, RadiusM);
                    mon.ApplyPreset(PerformancePreset.LowSpec);
                    hashLow = ComputeSnapshotHash(verdant, wild, 20261221UL, RadiusM);
                }
                finally
                {
                    Object.Destroy(monGo);
                }
                Assert.That(hashDeck, Is.EqualTo(hashPc), "SteamDeck800p rule snapshot diverged from Desktop60");
                Assert.That(hashLow, Is.EqualTo(hashPc), "LowSpec rule snapshot diverged from Desktop60");

                var md = new StringBuilder();
                md.AppendLine("# V35 Long-Running Vegetation Regression Report");
                md.AppendLine();
                md.AppendLine($"- Cycles: `{verdict.SampleCount}` (`{string.Join(", ", planetOrder)}`)");
                md.AppendLine($"- Alloc slope: `{verdict.AllocatedSlopeMbPerCycle:F2} MB/cycle` · Peak ratio: `{verdict.PeakToBaselineRatio:F2}x`");
                md.AppendLine($"- Mesh slope: `{verdict.MeshSlopePerCycle:F2}/cycle` · Texture slope: `{verdict.TextureSlopePerCycle:F2}/cycle`");
                md.AppendLine($"- Native leak logs observed: `{verdict.TotalNativeLeakLogs}`");
                md.AppendLine($"- Cross-preset rule snapshot hash: `0x{hashPc:x16}` (PC == Deck == LowSpec)");
                md.AppendLine($"- Verdict passed: `{verdict.Passed}`");
                if (verdict.FailureReasons.Count > 0)
                {
                    md.AppendLine("- Reasons: " + string.Join("; ", verdict.FailureReasons));
                }
                File.WriteAllText(Path.Combine(outDir, "v35-report.md"), md.ToString(), new UTF8Encoding(false));

                // Assert zero unbounded resource growth (note: V01-V04-M1 persistent Unity shutdown logs are tracked in tech-debt.md).
                Assert.That(verdict.MeshSlopePerCycle, Is.LessThanOrEqualTo(SoakThresholds.ShortSmokeDefault.MaxMeshGrowthPerCycle));
                Assert.That(verdict.TextureSlopePerCycle, Is.LessThanOrEqualTo(SoakThresholds.ShortSmokeDefault.MaxTextureGrowthPerCycle));
                Assert.That(verdict.PeakToBaselineRatio, Is.LessThanOrEqualTo(SoakThresholds.ShortSmokeDefault.MaxPeakToBaselineRatio));
            }
            finally
            {
                Application.logMessageReceived -= OnLog;
                NativeLeakDetection.Mode = prevLeakMode;
                if (QualitySettings.GetQualityLevel() != prevQuality)
                {
                    QualitySettings.SetQualityLevel(prevQuality, applyExpensiveChanges: true);
                }
                if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset activeUrp)
                {
                    activeUrp.renderScale = prevScale;
                    activeUrp.shadowDistance = prevShadow;
                    activeUrp.maxAdditionalLightsCount = prevLights;
                }
            }
        }

        private static ulong ComputeSnapshotHash(PlanetTypeDef planetType, IReadOnlyList<CreatureDef> wild, ulong seed, float radiusM)
        {
            var config = new PlanetConfig(radiusM, float3.zero);
            var vocab = new RunPlanVocabulary(new[] { "ruins", "forest" }, new[] { "affix_pack" }, new[] { "chain_a" });
            RunPlan plan = RunPlanner.Generate(config, seed, planetType, CreatureStage.Juvenile, wild, vocab, null,
                DungeonPlanner.SpawnBorderClearanceRad(config));
            RunLayout layout = SettlementPlanner.Generate(config, plan, null);
            DungeonLayout dungeon = DungeonPlanner.Generate(config, plan, layout, null);
            var scatter = new ScatterPlanner(config, seed, planetType.Id, _ => 4f, null, null);
            ulong h = 14695981039346656037UL;
            void Mix(long v) => h = (h ^ (ulong)v) * 1099511628211UL;
            Mix(plan.Regions.Count);
            Mix(plan.Spawns.Count);
            Mix(layout.Settlements.Count);
            Mix(layout.Roads.Count);
            Mix(layout.Buildings.Count);
            Mix(dungeon.Rooms.Count);
            var cells = new HashSet<long>();
            scatter.CollectCells(plan.LandingDirection, 60f, cells);
            Mix(cells.Count);
            return h;
        }
    }
}
#endif
