#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// Builds <see cref="MoveVfxTable"/> inside <c>Assets/_Project/Bootstrap/Demo/</c>
    /// by indexing imported move VFX <c>*_vfx.fbx</c> bundles under <c>Assets/_Project/Art/VFX/</c>.
    /// </summary>
    /// <remarks>Pre: editor only. Post: MoveVfxTable.asset updated. Side effects: configures VFX FBX importers and saves table asset.</remarks>
    public static class MoveVfxTableBuilder
    {
        public const string VfxDirectory = "Assets/_Project/Art/VFX";
        public const string TableAssetPath = "Assets/_Project/Bootstrap/Demo/MoveVfxTable.asset";

        /// <summary>Scans move VFX folders and updates <see cref="TableAssetPath"/>.</summary>
        /// <remarks>Pre: editor only. Post: MoveVfxTable.asset created/updated and saved. Side effects: may reimport VFX FBX files and saves asset.</remarks>
        [MenuItem("COSMIMERA/Build Move VFX Table")]
        public static MoveVfxTable Build()
        {
            var entries = new List<MoveVfxEntry>();
            if (Directory.Exists(VfxDirectory))
            {
                AssetDatabase.Refresh();
                string[] elementDirs = Directory.GetDirectories(VfxDirectory);
                Array.Sort(elementDirs, StringComparer.Ordinal);
                foreach (string elementDir in elementDirs)
                {
                    string elementName = Path.GetFileName(elementDir);
                    if (string.IsNullOrEmpty(elementName) ||
                        elementName.StartsWith(".", StringComparison.Ordinal) ||
                        string.Equals(elementName, "Passives", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    string[] moveDirs = Directory.GetDirectories(elementDir);
                    Array.Sort(moveDirs, StringComparer.Ordinal);
                    foreach (string moveDir in moveDirs)
                    {
                        string moveId = Path.GetFileName(moveDir);
                        if (string.IsNullOrEmpty(moveId) || moveId.StartsWith(".", StringComparison.Ordinal))
                        {
                            continue;
                        }

                        string normDir = moveDir.Replace('\\', '/');
                        string fbxPath = FindVfxFbx(normDir, moveId);
                        if (string.IsNullOrEmpty(fbxPath))
                        {
                            continue;
                        }

                        ConfigureFbxImporter(fbxPath);

                        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
                        if (prefab == null)
                        {
                            continue;
                        }

                        AnimationClip clip = LoadFirstClip(fbxPath);
                        ReadSpec(normDir, moveId, clip,
                            out float durationSec, out float baseRangeM, out string archetype,
                            out float xs, out float s, out float m, out float l, out float xl, out float player);

                        entries.Add(new MoveVfxEntry(
                            moveId, prefab, clip, durationSec, baseRangeM, archetype,
                            xs, s, m, l, xl, player));
                    }
                }
            }

            var table = AssetDatabase.LoadAssetAtPath<MoveVfxTable>(TableAssetPath);
            if (table == null)
            {
                table = ScriptableObject.CreateInstance<MoveVfxTable>();
                table.SetEntries(entries);
                AssetDatabase.CreateAsset(table, TableAssetPath);
            }
            else
            {
                table.SetEntries(entries);
                EditorUtility.SetDirty(table);
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[MoveVfxTableBuilder] Updated {TableAssetPath} ({entries.Count} moves).");
            return table;
        }

        /// <summary>Batchmode entry: <c>-executeMethod Cosmimera.Bootstrap.Demo.MoveVfxTableBuilder.BuildBatch</c>.</summary>
        /// <remarks>Pre: batchmode. Post: table built and Editor exits 0 on success or 1 on error. Side effects: modifies assets and exits Editor.</remarks>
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

        private static string FindVfxFbx(string moveDir, string moveId)
        {
            string preferred = $"{moveDir}/{moveId}_vfx.fbx";
            if (File.Exists(preferred))
            {
                return preferred;
            }

            string[] allFbx = Directory.GetFiles(moveDir, "*.fbx", SearchOption.TopDirectoryOnly);
            Array.Sort(allFbx, StringComparer.Ordinal);
            return allFbx.Length > 0 ? allFbx[0].Replace('\\', '/') : null;
        }

        private static void ConfigureFbxImporter(string fbxPath)
        {
            if (!(AssetImporter.GetAtPath(fbxPath) is ModelImporter importer))
            {
                return;
            }

            bool changed = false;
            if (importer.animationType != ModelImporterAnimationType.Generic)
            {
                importer.animationType = ModelImporterAnimationType.Generic;
                changed = true;
            }

            if (!importer.importAnimation)
            {
                importer.importAnimation = true;
                changed = true;
            }

            if (importer.importCameras)
            {
                importer.importCameras = false;
                changed = true;
            }

            if (importer.importLights)
            {
                importer.importLights = false;
                changed = true;
            }

            if (importer.addCollider)
            {
                importer.addCollider = false;
                changed = true;
            }

            if (importer.materialImportMode != ModelImporterMaterialImportMode.ImportStandard)
            {
                importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
                changed = true;
            }

            ModelImporterClipAnimation[] clips = importer.clipAnimations;
            if (clips == null || clips.Length == 0)
            {
                clips = importer.defaultClipAnimations;
                if (clips != null && clips.Length > 0)
                {
                    changed = true;
                }
            }

            if (clips != null)
            {
                for (int i = 0; i < clips.Length; i++)
                {
                    if (clips[i].loopTime)
                    {
                        clips[i].loopTime = false;
                        changed = true;
                    }
                }

                if (changed)
                {
                    importer.clipAnimations = clips;
                }
            }

            if (changed)
            {
                importer.SaveAndReimport();
            }
        }

        private static AnimationClip LoadFirstClip(string fbxPath)
        {
            UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
            for (int i = 0; i < assets.Length; i++)
            {
                if (assets[i] is AnimationClip clip && !clip.name.StartsWith("__preview__", StringComparison.Ordinal))
                {
                    return clip;
                }
            }

            return null;
        }

        private static void ReadSpec(
            string moveDir, string moveId, AnimationClip clip,
            out float durationSec, out float baseRangeM, out string archetype,
            out float xs, out float s, out float m, out float l, out float xl, out float player)
        {
            durationSec = clip != null && clip.length > 0.05f ? clip.length : 1.8f;
            baseRangeM = 3.6f;
            archetype = string.Empty;
            player = 0.65f;
            xs = 0.8f;
            s = 0.9f;
            m = 1.0f;
            l = 1.15f;
            xl = 1.35f;

            string specPath = $"{moveDir}/{moveId}_spec.json";
            if (!File.Exists(specPath))
            {
                return;
            }

            JObject spec = JObject.Parse(File.ReadAllText(specPath));
            archetype = spec.Value<string>("archetype") ?? spec.Value<string>("shape") ?? string.Empty;

            JToken gameplay = spec["gameplay"];
            if (gameplay != null)
            {
                float? range = gameplay.Value<float?>("base_range_m");
                if (range.HasValue && range.Value > 0f)
                {
                    baseRangeM = range.Value;
                }
            }

            JToken geometry = spec["geometry"];
            if (geometry != null)
            {
                float? dur = geometry.Value<float?>("duration_sec");
                if (dur.HasValue && dur.Value > 0.05f)
                {
                    durationSec = dur.Value;
                }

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
    }
}
#endif
