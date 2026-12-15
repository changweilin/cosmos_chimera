using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Cosmimera.EditorTools
{
    /// <summary>
    /// Builds chunked AssetBundles for on-demand creature GLB and move VFX streaming, plus the
    /// core <see cref="ShaderVariantCollection"/> used by <c>AssetStreamingRuntime</c> (P7-08).
    /// </summary>
    /// <remarks>
    /// Pre: editor only; run after <c>AssetStreamingCatalogBuilder.Build</c>.
    /// Post: writes LZ4 chunk-based bundles to <see cref="OutputDirectory"/> and saves <see cref="CoreVariantsPath"/>.
    /// Side effects: creates/overwrites files in <c>Assets/StreamingAssets/AssetBundles/</c> and <see cref="CoreVariantsPath"/>.
    /// </remarks>
    public static class AssetBundleBuilder
    {
        public const string OutputDirectory = "Assets/StreamingAssets/AssetBundles";
        public const string CoreVariantsPath = "Assets/_Project/Bootstrap/Demo/CosmimeraCoreShaders.shadervariants";

        private static readonly string[] CoreShaderPaths =
        {
            "Assets/_Project/Art/Shaders/ToonTerrain.shader",
            "Assets/_Project/Art/Shaders/ToonScenery.shader",
            "Assets/_Project/Art/Shaders/ToonOutlined.shader",
            "Assets/_Project/Art/Shaders/ToonWater.shader",
            "Assets/_Project/Art/Shaders/ToonGrass.shader",
            "Assets/_Project/Art/Shaders/ToonSky.shader",
            "Assets/_Project/Art/Shaders/Stars.shader",
        };

        /// <summary>Builds <see cref="CoreVariantsPath"/> containing forward-base variants of all 7 custom shaders.</summary>
        /// <remarks>Pre: editor only. Post: ShaderVariantCollection saved at <see cref="CoreVariantsPath"/>. Side effects: writes asset.</remarks>
        [MenuItem("COSMIMERA/Build Core Shader Variant Collection")]
        public static ShaderVariantCollection BuildCoreShaderVariantCollection()
        {
            var svc = AssetDatabase.LoadAssetAtPath<ShaderVariantCollection>(CoreVariantsPath);
            if (svc == null)
            {
                svc = new ShaderVariantCollection();
                AssetDatabase.CreateAsset(svc, CoreVariantsPath);
            }
            else
            {
                svc.Clear();
            }

            int added = 0;
            for (int i = 0; i < CoreShaderPaths.Length; i++)
            {
                Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(CoreShaderPaths[i]);
                if (shader == null)
                {
                    Debug.LogWarning($"[AssetBundleBuilder] Missing core shader at {CoreShaderPaths[i]}");
                    continue;
                }

                // Register default UniversalForward variant (PassType.ScriptableRenderPipeline) for progressive warmup.
                var baseVariant = new ShaderVariantCollection.ShaderVariant
                {
                    shader = shader,
                    passType = PassType.ScriptableRenderPipeline,
                    keywords = Array.Empty<string>(),
                };
                if (svc.Add(baseVariant)) added++;
            }

            EditorUtility.SetDirty(svc);
            AssetDatabase.SaveAssets();
            Debug.Log($"[AssetBundleBuilder] Built {CoreVariantsPath} ({svc.shaderCount} shaders, {svc.variantCount} variants, added={added}).");
            return svc;
        }

        /// <summary>Builds a fast representative subset of AssetBundles (6 creature lines + 6 move VFX) for PlayMode real-machine benchmarking.</summary>
        /// <remarks>Pre: editor only. Post: bundles written to <see cref="OutputDirectory"/>. Side effects: writes AssetBundle files.</remarks>
        [MenuItem("COSMIMERA/Build Streaming AssetBundles (Benchmark Subset)")]
        public static void BuildBenchmarkSubset()
        {
            BuildFromCatalog(maxCreatureLines: 6, maxMoveVfx: 6);
        }

        /// <summary>Builds the full catalog of chunked AssetBundles (all 145 creature lines + all 269 move VFX).</summary>
        /// <remarks>Pre: editor only. Post: all catalog bundles written to <see cref="OutputDirectory"/>. Side effects: writes AssetBundle files.</remarks>
        [MenuItem("COSMIMERA/Build Streaming AssetBundles (Full Catalog)")]
        public static void BuildAll()
        {
            BuildFromCatalog(maxCreatureLines: int.MaxValue, maxMoveVfx: int.MaxValue);
        }

        /// <summary>Batchmode entry for core shader variants + benchmark subset bundles.</summary>
        /// <remarks>Pre: batchmode. Post: exits 0 on success, 1 on failure. Side effects: writes assets and exits Editor.</remarks>
        public static void BuildBenchmarkSubsetBatch()
        {
            try
            {
                BuildCoreShaderVariantCollection();
                BuildBenchmarkSubset();
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        private static void BuildFromCatalog(int maxCreatureLines, int maxMoveVfx)
        {
            // Read AssetStreamingCatalog via SerializedObject so Assembly-CSharp-Editor stays decoupled from Cosmimera.Bootstrap asmdef.
            UnityEngine.Object catalogObj = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(
                "Assets/_Project/Bootstrap/Demo/AssetStreamingCatalog.asset");
            if (catalogObj == null)
            {
                throw new InvalidOperationException(
                    "AssetStreamingCatalog.asset not found. Run COSMIMERA/Build Streaming Asset Catalog first.");
            }

            var so = new SerializedObject(catalogObj);
            var bundles = new Dictionary<string, List<string>>(StringComparer.Ordinal);

            SerializedProperty creaturesProp = so.FindProperty("creatures");
            var includedLines = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < creaturesProp.arraySize; i++)
            {
                SerializedProperty el = creaturesProp.GetArrayElementAtIndex(i);
                string lineId = el.FindPropertyRelative("lineId").stringValue;
                string assetPath = el.FindPropertyRelative("assetPath").stringValue;
                string bundleName = el.FindPropertyRelative("bundleName").stringValue;
                if (string.IsNullOrEmpty(lineId) || string.IsNullOrEmpty(assetPath) || string.IsNullOrEmpty(bundleName))
                {
                    continue;
                }

                if (!includedLines.Contains(lineId) && includedLines.Count >= maxCreatureLines)
                {
                    continue;
                }

                includedLines.Add(lineId);
                if (!bundles.TryGetValue(bundleName, out List<string> list))
                {
                    list = new List<string>(4);
                    bundles[bundleName] = list;
                }
                list.Add(assetPath);
            }

            SerializedProperty movesProp = so.FindProperty("moveVfx");
            int includedMoves = 0;
            for (int i = 0; i < movesProp.arraySize && includedMoves < maxMoveVfx; i++)
            {
                SerializedProperty el = movesProp.GetArrayElementAtIndex(i);
                string assetPath = el.FindPropertyRelative("assetPath").stringValue;
                string bundleName = el.FindPropertyRelative("bundleName").stringValue;
                if (string.IsNullOrEmpty(assetPath) || string.IsNullOrEmpty(bundleName)) continue;

                includedMoves++;
                if (!bundles.TryGetValue(bundleName, out List<string> list))
                {
                    list = new List<string>(1);
                    bundles[bundleName] = list;
                }
                list.Add(assetPath);
            }

            var buildMap = new AssetBundleBuild[bundles.Count];
            int idx = 0;
            foreach (KeyValuePair<string, List<string>> kv in bundles)
            {
                buildMap[idx++] = new AssetBundleBuild
                {
                    assetBundleName = kv.Key,
                    assetNames = kv.Value.ToArray(),
                };
            }

            Directory.CreateDirectory(OutputDirectory);
            // LZ4 chunk-based compression enables fast random-access streaming without decompressing the entire bundle.
            AssetBundleManifest manifest = BuildPipeline.BuildAssetBundles(
                OutputDirectory,
                buildMap,
                BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.StrictMode,
                EditorUserBuildSettings.activeBuildTarget);

            if (manifest == null)
            {
                throw new InvalidOperationException("BuildPipeline.BuildAssetBundles returned null manifest.");
            }

            Debug.Log($"[AssetBundleBuilder] Built {buildMap.Length} LZ4 AssetBundles ({includedLines.Count} creature lines, {includedMoves} move VFX) into {OutputDirectory}.");
        }
    }
}
