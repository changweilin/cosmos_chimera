#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using Cosmimera.GameData;
using Cosmimera.Lobby;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// Scans the full <c>Assets/_Project/Art/Creatures/</c> (both nested and flat layouts) and
    /// <c>Assets/_Project/Art/VFX/</c> (<c>Moves/</c> + legacy element subfolders) directories to build
    /// the reference-free <see cref="AssetStreamingCatalog"/> (P7-08).
    /// </summary>
    /// <remarks>
    /// Pre: editor only.
    /// Post: <see cref="CatalogAssetPath"/> updated with all discovered creature GLBs and move VFX FBXs.
    /// Side effects: creates/updates <see cref="CatalogAssetPath"/> on disk.
    /// </remarks>
    public static class AssetStreamingCatalogBuilder
    {
        public const string CatalogAssetPath = "Assets/_Project/Bootstrap/Demo/AssetStreamingCatalog.asset";
        private const string CreaturesDirectory = "Assets/_Project/Art/Creatures";
        private const string VfxDirectory = "Assets/_Project/Art/VFX";

        /// <summary>Builds and saves <see cref="CatalogAssetPath"/> from all art folders.</summary>
        /// <remarks>Pre: editor only. Post: non-null catalog saved to disk. Side effects: saves AssetDatabase.</remarks>
        [MenuItem("COSMIMERA/Build Streaming Asset Catalog")]
        public static AssetStreamingCatalog Build()
        {
            var creatures = new List<CreatureStreamRecord>(600);
            var seenCreatures = new HashSet<(string, CreatureStage)>();

            if (Directory.Exists(CreaturesDirectory))
            {
                string[] lineDirs = Directory.GetDirectories(CreaturesDirectory);
                Array.Sort(lineDirs, StringComparer.Ordinal);
                for (int d = 0; d < lineDirs.Length; d++)
                {
                    string folderName = Path.GetFileName(lineDirs[d]);
                    if (string.IsNullOrEmpty(folderName) || folderName.StartsWith(".", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    string canonicalLineId = AssetBundlePartitioner.CanonicalCreatureLineId(folderName);
                    string bundleName = AssetBundlePartitioner.BundleNameForCreatureLine(canonicalLineId);
                    CollectCreatureDirectory(lineDirs[d], canonicalLineId, bundleName, seenCreatures, creatures);
                }
            }

            var moves = new List<MoveVfxStreamRecord>(300);
            var seenMoves = new HashSet<string>(StringComparer.Ordinal);

            if (Directory.Exists(VfxDirectory))
            {
                // Scan Moves/ first (full catalog), then legacy element folders (light/shadow/thunder) for any unique entries.
                string movesRoot = $"{VfxDirectory}/Moves";
                if (Directory.Exists(movesRoot))
                {
                    CollectMoveVfxFolder(movesRoot, seenMoves, moves);
                }

                string[] subDirs = Directory.GetDirectories(VfxDirectory);
                Array.Sort(subDirs, StringComparer.Ordinal);
                for (int i = 0; i < subDirs.Length; i++)
                {
                    string name = Path.GetFileName(subDirs[i]);
                    if (string.IsNullOrEmpty(name) ||
                        name.StartsWith(".", StringComparison.Ordinal) ||
                        string.Equals(name, "Moves", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(name, "Passives", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    CollectMoveVfxFolder(subDirs[i], seenMoves, moves);
                }
            }

            var catalog = AssetDatabase.LoadAssetAtPath<AssetStreamingCatalog>(CatalogAssetPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<AssetStreamingCatalog>();
                catalog.SetRecords(creatures, moves);
                AssetDatabase.CreateAsset(catalog, CatalogAssetPath);
            }
            else
            {
                catalog.SetRecords(creatures, moves);
                EditorUtility.SetDirty(catalog);
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[AssetStreamingCatalogBuilder] Updated {CatalogAssetPath}: {creatures.Count} creature GLBs ({catalog.GetCreatureLineIds().Count} lines), {moves.Count} move VFX FBXs.");
            return catalog;
        }

        /// <summary>Batchmode entry: <c>-executeMethod Cosmimera.Bootstrap.Demo.AssetStreamingCatalogBuilder.BuildBatch</c>.</summary>
        /// <remarks>Pre: batchmode. Post: exits 0 on success, 1 on failure. Side effects: saves catalog and exits Editor.</remarks>
        public static void BuildBatch()
        {
            try
            {
                Build();
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        private static void CollectCreatureDirectory(
            string lineDir,
            string canonicalLineId,
            string bundleName,
            HashSet<(string, CreatureStage)> seen,
            List<CreatureStreamRecord> output)
        {
            // 0. Preferred style05 layout: <lineDir>/style05/*_form<1..4>_style<digits>.glb (falls back to nested/flat).
            string style05Dir = $"{lineDir.Replace('\\', '/')}/style05";
            if (Directory.Exists(style05Dir))
            {
                string[] styleGlbs = Directory.GetFiles(style05Dir, "*.glb", SearchOption.TopDirectoryOnly);
                Array.Sort(styleGlbs, StringComparer.Ordinal);
                for (int i = 0; i < styleGlbs.Length; i++)
                {
                    string fileName = Path.GetFileName(styleGlbs[i]);
                    if (!AssetBundlePartitioner.TryParseStageFromGlbFileName(fileName, out int stageIdx)) continue;
                    var stage = (CreatureStage)stageIdx;
                    AddCreatureRecord(canonicalLineId, stage, styleGlbs[i].Replace('\\', '/'), bundleName, seen, output);
                }
            }

            // 1. Nested layout: <lineDir>/<stage>/Model/*.glb
            string[] stageDirs = Directory.GetDirectories(lineDir);
            Array.Sort(stageDirs, StringComparer.Ordinal);
            for (int i = 0; i < stageDirs.Length; i++)
            {
                string stageName = Path.GetFileName(stageDirs[i]);
                if (!TryParseStageFolder(stageName, out CreatureStage stage)) continue;

                string modelDir = $"{stageDirs[i].Replace('\\', '/')}/Model";
                if (!Directory.Exists(modelDir)) continue;

                string[] glbs = Directory.GetFiles(modelDir, "*.glb", SearchOption.TopDirectoryOnly);
                Array.Sort(glbs, StringComparer.Ordinal);
                if (glbs.Length == 0) continue;

                AddCreatureRecord(canonicalLineId, stage, glbs[0].Replace('\\', '/'), bundleName, seen, output);
            }

            // 2. Flat layout: <lineDir>/*_form<1..4>.glb
            string[] flatGlbs = Directory.GetFiles(lineDir, "*.glb", SearchOption.TopDirectoryOnly);
            Array.Sort(flatGlbs, StringComparer.Ordinal);
            for (int i = 0; i < flatGlbs.Length; i++)
            {
                string fileName = Path.GetFileName(flatGlbs[i]);
                if (!AssetBundlePartitioner.TryParseStageFromGlbFileName(fileName, out int stageIdx)) continue;
                var stage = (CreatureStage)stageIdx;
                AddCreatureRecord(canonicalLineId, stage, flatGlbs[i].Replace('\\', '/'), bundleName, seen, output);
            }
        }

        private static void AddCreatureRecord(
            string lineId,
            CreatureStage stage,
            string glbPath,
            string bundleName,
            HashSet<(string, CreatureStage)> seen,
            List<CreatureStreamRecord> output)
        {
            if (!seen.Add((lineId, stage))) return;

            long fileBytes = File.Exists(glbPath) ? new FileInfo(glbPath).Length : 0L;
            // Estimate runtime GPU+CPU footprint (~2.5x compressed GLB size) for residency budgeting.
            long estimatedBytes = Math.Max(256L * 1024L, (long)(fileBytes * 2.5));
            output.Add(new CreatureStreamRecord(
                lineId,
                stage,
                glbPath,
                bundleName,
                estimatedBytes,
                naturalHeightM: 1.0f,
                naturalMinY: 0.0f));
        }

        private static void CollectMoveVfxFolder(
            string rootDir,
            HashSet<string> seen,
            List<MoveVfxStreamRecord> output)
        {
            string[] moveDirs = Directory.GetDirectories(rootDir);
            Array.Sort(moveDirs, StringComparer.Ordinal);
            for (int i = 0; i < moveDirs.Length; i++)
            {
                string moveId = Path.GetFileName(moveDirs[i]);
                if (string.IsNullOrEmpty(moveId) || moveId.StartsWith(".", StringComparison.Ordinal)) continue;
                if (seen.Contains(moveId)) continue;

                string normDir = moveDirs[i].Replace('\\', '/');
                string fbxPath = FindVfxFbx(normDir, moveId);
                if (string.IsNullOrEmpty(fbxPath)) continue;

                seen.Add(moveId);
                long fileBytes = File.Exists(fbxPath) ? new FileInfo(fbxPath).Length : 0L;
                long estimatedBytes = Math.Max(128L * 1024L, (long)(fileBytes * 2.0));
                ReadSpec(normDir, moveId,
                    out float durationSec, out float baseRangeM, out string archetype,
                    out float xs, out float s, out float m, out float l, out float xl, out float player);

                output.Add(new MoveVfxStreamRecord(
                    moveId,
                    fbxPath,
                    AssetBundlePartitioner.BundleNameForMoveVfx(moveId),
                    estimatedBytes,
                    durationSec,
                    baseRangeM,
                    archetype,
                    xs, s, m, l, xl, player));
            }
        }

        private static string FindVfxFbx(string moveDir, string moveId)
        {
            string preferred = $"{moveDir}/{moveId}_vfx.fbx";
            if (File.Exists(preferred)) return preferred;

            string[] allFbx = Directory.GetFiles(moveDir, "*.fbx", SearchOption.TopDirectoryOnly);
            Array.Sort(allFbx, StringComparer.Ordinal);
            return allFbx.Length > 0 ? allFbx[0].Replace('\\', '/') : null;
        }

        private static void ReadSpec(
            string moveDir,
            string moveId,
            out float durationSec,
            out float baseRangeM,
            out string archetype,
            out float xs,
            out float s,
            out float m,
            out float l,
            out float xl,
            out float player)
        {
            durationSec = 1.8f;
            baseRangeM = 3.6f;
            archetype = string.Empty;
            player = 0.65f;
            xs = 0.8f;
            s = 0.9f;
            m = 1.0f;
            l = 1.15f;
            xl = 1.35f;

            string specPath = $"{moveDir}/{moveId}_spec.json";
            if (!File.Exists(specPath)) return;

            JObject spec = JObject.Parse(File.ReadAllText(specPath));
            archetype = spec.Value<string>("archetype") ?? spec.Value<string>("shape") ?? string.Empty;

            JToken gameplay = spec["gameplay"];
            if (gameplay != null)
            {
                float? range = gameplay.Value<float?>("base_range_m");
                if (range.HasValue && range.Value > 0f) baseRangeM = range.Value;
            }

            JToken geometry = spec["geometry"];
            if (geometry != null)
            {
                float? dur = geometry.Value<float?>("duration_sec");
                if (dur.HasValue && dur.Value > 0.05f) durationSec = dur.Value;

                JToken scales = geometry["carrier_scale"];
                if (scales != null)
                {
                    player = scales.Value<float?>("player_scale") ?? player;
                    xs = scales.Value<float?>("XS") ?? xs;
                    s = scales.Value<float?>("S") ?? s;
                    m = scales.Value<float?>("M") ?? m;
                    l = scales.Value<float?>("L") ?? l;
                    xl = scales.Value<float?>("XL") ?? xl;
                }
            }
        }

        private static bool TryParseStageFolder(string folderName, out CreatureStage stage)
        {
            switch (folderName.ToLowerInvariant())
            {
                case "juvenile": stage = CreatureStage.Juvenile; return true;
                case "adolescent": stage = CreatureStage.Adolescent; return true;
                case "adult": stage = CreatureStage.Adult; return true;
                case "overload": stage = CreatureStage.Overload; return true;
                default: stage = default; return false;
            }
        }
    }
}
#endif
