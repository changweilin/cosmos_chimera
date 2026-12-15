#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.GameData;
using Cosmimera.Lobby;
using Cosmimera.WorldGen;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Cosmimera.Bootstrap.Tests.PlayMode
{
    public sealed class AssetStreamingBenchmarkTests
    {
        private static CreatureDef MakeCreatureDef(string id, string lineId, CreatureStage stage)
        {
            var def = ScriptableObject.CreateInstance<CreatureDef>();
            var so = new SerializedObject(def);
            so.FindProperty("id").stringValue = id;
            so.FindProperty("lineId").stringValue = lineId;
            so.FindProperty("stage").enumValueIndex = (int)stage;
            so.FindProperty("sizeClass").enumValueIndex = (int)CreatureSizeClass.M;
            so.ApplyModifiedPropertiesWithoutUndo();
            return def;
        }

        [UnityTest]
        public IEnumerator P7_08_shader_warmup_and_chunked_bundle_streaming_lru_benchmark()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<AssetStreamingCatalog>(
                AssetStreamingCatalogBuilder.CatalogAssetPath);
            var variants = AssetDatabase.LoadAssetAtPath<ShaderVariantCollection>(
                "Assets/_Project/Bootstrap/Demo/CosmimeraCoreShaders.shadervariants");
            Shader toon = AssetDatabase.LoadAssetAtPath<Shader>("Assets/_Project/Art/Shaders/ToonOutlined.shader");

            Assert.That(catalog, Is.Not.Null);
            Assert.That(variants, Is.Not.Null);

            // 1. Progressive shader warmup measurement under SteamDeck800p preset.
            var runtime = new AssetStreamingRuntime(PerformancePreset.SteamDeck800p, variants);
            int guardFrames = 0;
            while (!runtime.WarmupComplete && guardFrames < 60)
            {
                runtime.StepShaderWarmup(4f);
                guardFrames++;
                yield return null;
            }

            Assert.That(runtime.WarmupComplete, Is.True, "Shader warmup should finish well within 60 frames");
            Assert.That(runtime.WarmedShaderCount, Is.EqualTo(ShaderWarmupPolicy.CoreShaderNames.Length));

            // 2. Chunked AssetBundle streaming + LRU eviction measurement.
            string bundleDir = Path.Combine(Application.streamingAssetsPath, "AssetBundles");
            bool hasBuiltBundles = Directory.Exists(bundleDir) &&
                                   Directory.GetFiles(bundleDir, "*.bundle", SearchOption.AllDirectories).Length > 0;

            // Use a tight cap (2 creature lines, 2 move VFX) to force deterministic LRU bundle eviction during the benchmark.
            runtime.Tracker.SetBudget(new AssetResidencyBudget(
                maxCreatureModels: 2,
                maxMoveVfx: 2,
                maxCharacterModels: 4,
                maxBgmClips: 2,
                maxWorldProps: 8,
                softMemoryBudgetBytes: 128L * 1024 * 1024));

            var loader = new OnDemandAssetLoader(
                catalog,
                runtime,
                bundleDir,
                allowEditorAssetDatabaseFallback: !hasBuiltBundles);

            var fallback = new ProceduralCreatureViewFactory(toon);
            var glbFactory = new GlbCreatureViewFactory(table: null, fallback, toon, loader);
            var vfxHost = new GameObject("StreamingVfxHost");
            var vfxPlayer = new MoveVfxPlayer(vfxHost.transform, table: null, loader);
            var createdDefs = new List<CreatureDef>();

            long memBefore = Profiler.GetTotalAllocatedMemoryLong();
            long memPeak = memBefore;

            try
            {
                // Pick the first 6 distinct creature lines from the catalog (matches BuildBenchmarkSubset).
                var testLines = new List<string>(6);
                for (int i = 0; i < catalog.Creatures.Count && testLines.Count < 6; i++)
                {
                    string lid = catalog.Creatures[i].lineId;
                    if (!testLines.Contains(lid)) testLines.Add(lid);
                }

                Assert.That(testLines.Count, Is.EqualTo(6));

                // Pin the first line as "active party"; stream and dispose all 6 lines through GlbCreatureViewFactory.
                for (int i = 0; i < testLines.Count; i++)
                {
                    string lineId = testLines[i];
                    CreatureDef def = MakeCreatureDef(lineId + "_j", lineId, CreatureStage.Juvenile);
                    createdDefs.Add(def);

                    bool isParty = i == 0;
                    ICreatureView view = glbFactory.Create(new CreatureViewRequest(def, isParty, SpawnRole.Normal, 0.7f));
                    Assert.That(view is IAnimatedCreatureView, Is.True, $"Streamed GLB expected for {lineId}");
                    yield return null;

                    long currentMem = Profiler.GetTotalAllocatedMemoryLong();
                    if (currentMem > memPeak) memPeak = currentMem;

                    view.Dispose();
                    yield return null;
                }

                // Stream 6 move VFX through MoveVfxPlayer.
                int movesToTest = Math.Min(6, catalog.MoveVfx.Count);
                for (int i = 0; i < movesToTest; i++)
                {
                    string moveId = catalog.MoveVfx[i].moveId;
                    bool played = vfxPlayer.TryPlay(
                        moveId,
                        float3.zero,
                        new float3(0f, 0f, 1f),
                        new float3(0f, 1f, 0f),
                        CreatureSizeClass.M);
                    Assert.That(played, Is.True, $"Streamed Move VFX expected for {moveId}");
                    vfxPlayer.Update(0.5f);
                    yield return null;
                }

                vfxPlayer.Dispose();
                yield return null;

                // Assert LRU evicted unpinned entries beyond the cap of 2.
                Assert.That(loader.TotalEvictedCount, Is.GreaterThan(0), "LRU should evict unpinned bundles over cap");
                if (hasBuiltBundles)
                {
                    Assert.That(loader.BundleLoadCount, Is.GreaterThanOrEqualTo(6), "Should load real LZ4 AssetBundles");
                    Assert.That(loader.EditorFallbackLoadCount, Is.EqualTo(0), "Bundle mode must not fall back to AssetDatabase");
                }

                // Planet transition: keep only testLines[0] pinned; evict all other resident entries.
                int transitionEvicted = loader.TransitionPlanetScope(
                    new HashSet<string> { testLines[0] },
                    keepPinnedMoveIds: null,
                    keepPinnedCharacterIds: null,
                    triggerUnityUnload: true);
                yield return null;

                Assert.That(runtime.Tracker.IsResident(StreamAssetDomain.CreatureModel, testLines[0]), Is.True,
                    "Pinned party line must stay resident across planet transition");
                Assert.That(runtime.Tracker.CountInDomain(StreamAssetDomain.CreatureModel), Is.EqualTo(1));
                Assert.That(runtime.Tracker.CountInDomain(StreamAssetDomain.MoveVfx), Is.EqualTo(0));

                long memAfter = Profiler.GetTotalAllocatedMemoryLong();
                Debug.Log(
                    $"[P7-08 Benchmark] mode={(hasBuiltBundles ? "AssetBundle-LZ4" : "EditorFallback")} " +
                    $"warmup={runtime.WarmupElapsedMs:F2}ms (steps={runtime.WarmupSteps}, maxStep={runtime.MaxWarmupStepMs:F2}ms, shaders={runtime.WarmedShaderCount}/7) | " +
                    $"coldLoads={loader.BundleLoadCount + loader.EditorFallbackLoadCount} totalColdMs={loader.TotalColdLoadMs:F2}ms avgColdMs={(loader.TotalColdLoadMs / Math.Max(1, loader.BundleLoadCount + loader.EditorFallbackLoadCount)):F2}ms | " +
                    $"evicted={loader.TotalEvictedCount} (transition={transitionEvicted}) loadedBundles={loader.LoadedBundleCount} | " +
                    $"memBefore={memBefore / (1024f * 1024f):F1}MB peak={memPeak / (1024f * 1024f):F1}MB afterTransition={memAfter / (1024f * 1024f):F1}MB");
            }
            finally
            {
                vfxPlayer.Dispose();
                loader.Dispose();
                for (int i = 0; i < createdDefs.Count; i++) Object.Destroy(createdDefs[i]);
                Object.Destroy(vfxHost);
            }
        }
    }
}
#endif
