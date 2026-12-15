#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using Cosmimera.GameData;
using UnityEditor;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// Builds <see cref="CreatureModelTable"/> inside <c>Assets/_Project/Bootstrap/Demo/</c>
    /// by indexing imported creature <c>.glb</c> assets under <c>Assets/_Project/Art/Creatures/</c>.
    /// </summary>
    /// <remarks>Pre: editor only. Post: CreatureModelTable.asset updated. Side effects: ensures Mecanim GLB import and writes table asset.</remarks>
    public static class CreatureModelTableBuilder
    {
        public const string CreaturesDirectory = "Assets/_Project/Art/Creatures";
        public const string TableAssetPath = "Assets/_Project/Bootstrap/Demo/CreatureModelTable.asset";

        /// <summary>Scans creature GLB folders and updates <see cref="TableAssetPath"/>.</summary>
        /// <remarks>Pre: editor only. Post: CreatureModelTable.asset created/updated and saved. Side effects: may reimport GLBs to Mecanim and saves asset.</remarks>
        [MenuItem("COSMIMERA/Build Creature Model Table")]
        public static CreatureModelTable Build()
        {
            var entries = new List<CreatureModelEntry>();
            if (Directory.Exists(CreaturesDirectory))
            {
                AssetDatabase.Refresh();
                string[] lineDirs = Directory.GetDirectories(CreaturesDirectory);
                Array.Sort(lineDirs, StringComparer.Ordinal);
                foreach (string lineDir in lineDirs)
                {
                    string lineId = Path.GetFileName(lineDir);
                    if (string.IsNullOrEmpty(lineId) || lineId.StartsWith(".", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    string[] stageDirs = Directory.GetDirectories(lineDir);
                    Array.Sort(stageDirs, StringComparer.Ordinal);
                    foreach (string stageDir in stageDirs)
                    {
                        string stageName = Path.GetFileName(stageDir);
                        if (!TryParseStage(stageName, out CreatureStage stage))
                        {
                            continue;
                        }

                        string modelDir = $"{stageDir.Replace('\\', '/')}/Model";
                        if (!Directory.Exists(modelDir))
                        {
                            continue;
                        }

                        string[] glbs = Directory.GetFiles(modelDir, "*.glb", SearchOption.TopDirectoryOnly);
                        Array.Sort(glbs, StringComparer.Ordinal);
                        if (glbs.Length == 0)
                        {
                            continue;
                        }

                        string glbPath = glbs[0].Replace('\\', '/');
                        EnsureGltfMecanim(glbPath);

                        GameObject modelPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(glbPath);
                        if (modelPrefab == null)
                        {
                            continue;
                        }

                        LoadClips(glbPath,
                            out AnimationClip idle, out AnimationClip walk, out AnimationClip run,
                            out AnimationClip crouch, out AnimationClip jump, out AnimationClip attack,
                            out AnimationClip cast, out AnimationClip guard, out AnimationClip roll,
                            out AnimationClip down);
                        MeasureBounds(modelPrefab, out float heightM, out float minY);

                        entries.Add(new CreatureModelEntry(
                            lineId, stage, modelPrefab,
                            idle, walk, run, crouch, jump, attack, cast, guard, roll, down,
                            heightM, minY));
                    }
                }
            }

            var table = AssetDatabase.LoadAssetAtPath<CreatureModelTable>(TableAssetPath);
            if (table == null)
            {
                table = ScriptableObject.CreateInstance<CreatureModelTable>();
                table.SetEntries(entries);
                AssetDatabase.CreateAsset(table, TableAssetPath);
            }
            else
            {
                table.SetEntries(entries);
                EditorUtility.SetDirty(table);
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[CreatureModelTableBuilder] Updated {TableAssetPath} ({entries.Count} models).");
            return table;
        }

        /// <summary>Batchmode entry: <c>-executeMethod Cosmimera.Bootstrap.Demo.CreatureModelTableBuilder.BuildBatch</c>.</summary>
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

        private static void EnsureGltfMecanim(string glbPath)
        {
            AssetImporter importer = AssetImporter.GetAtPath(glbPath);
            if (importer == null)
            {
                return;
            }

            // glTFast defaults to Legacy Animation; PlayableGraph + Animator requires Mecanim clips.
            var so = new SerializedObject(importer);
            SerializedProperty animProp = so.FindProperty("importSettings.animationMethod");
            if (animProp == null || animProp.propertyType != SerializedPropertyType.Enum)
            {
                return;
            }

            int mecanimIndex = Array.IndexOf(animProp.enumNames, "Mecanim");
            if (mecanimIndex >= 0 && animProp.enumValueIndex != mecanimIndex)
            {
                animProp.enumValueIndex = mecanimIndex;
                so.ApplyModifiedPropertiesWithoutUndo();
                importer.SaveAndReimport();
            }
        }

        private static void LoadClips(
            string glbPath,
            out AnimationClip idle, out AnimationClip walk, out AnimationClip run,
            out AnimationClip crouch, out AnimationClip jump, out AnimationClip attack,
            out AnimationClip cast, out AnimationClip guard, out AnimationClip roll,
            out AnimationClip down)
        {
            idle = walk = run = crouch = jump = attack = cast = guard = roll = down = null;
            UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath(glbPath);
            for (int i = 0; i < assets.Length; i++)
            {
                if (!(assets[i] is AnimationClip clip) || clip.legacy ||
                    clip.name.StartsWith("__preview__", StringComparison.Ordinal))
                {
                    continue;
                }

                string key = CreatureAnimTable.ResolveClipSlotKey(clip.name);
                switch (key)
                {
                    case "idle": idle ??= clip; break;
                    case "walk": walk ??= clip; break;
                    case "run": run ??= clip; break;
                    case "crouch": crouch ??= clip; break;
                    case "jump": jump ??= clip; break;
                    case "attack": attack ??= clip; break;
                    case "cast": cast ??= clip; break;
                    case "guard": guard ??= clip; break;
                    case "roll": roll ??= clip; break;
                    case "down": down ??= clip; break;
                }
            }
        }

        private static void MeasureBounds(GameObject modelPrefab, out float heightM, out float minY)
        {
            GameObject instance = UnityEngine.Object.Instantiate(modelPrefab);
            try
            {
                instance.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                instance.transform.localScale = Vector3.one;

                bool hasBounds = false;
                Bounds combined = default;

                foreach (MeshFilter mf in instance.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (mf.sharedMesh == null) continue;
                    EncapsulateLocalMesh(mf.transform, instance.transform, mf.sharedMesh.bounds, ref hasBounds, ref combined);
                }

                foreach (SkinnedMeshRenderer smr in instance.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    if (smr.sharedMesh == null) continue;
                    // sharedMesh.bounds is already in the SkinnedMeshRenderer's local transform space.
                    EncapsulateLocalMesh(smr.transform, instance.transform, smr.sharedMesh.bounds, ref hasBounds, ref combined);
                }

                if (hasBounds)
                {
                    heightM = Mathf.Max(0f, combined.size.y);
                    minY = combined.min.y;
                }
                else
                {
                    heightM = 0f;
                    minY = 0f;
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(instance);
            }
        }

        private static void EncapsulateLocalMesh(Transform child, Transform root, Bounds localBounds,
            ref bool hasBounds, ref Bounds combined)
        {
            Matrix4x4 m = root.worldToLocalMatrix * child.localToWorldMatrix;
            Vector3 c = localBounds.center;
            Vector3 e = localBounds.extents;
            for (int sx = -1; sx <= 1; sx += 2)
            for (int sy = -1; sy <= 1; sy += 2)
            for (int sz = -1; sz <= 1; sz += 2)
            {
                Vector3 pt = m.MultiplyPoint3x4(c + new Vector3(e.x * sx, e.y * sy, e.z * sz));
                if (!hasBounds)
                {
                    combined = new Bounds(pt, Vector3.zero);
                    hasBounds = true;
                }
                else
                {
                    combined.Encapsulate(pt);
                }
            }
        }

        private static bool TryParseStage(string folderName, out CreatureStage stage)
        {
            switch (folderName.ToLowerInvariant())
            {
                case "juvenile":
                    stage = CreatureStage.Juvenile;
                    return true;
                case "adolescent":
                    stage = CreatureStage.Adolescent;
                    return true;
                case "adult":
                    stage = CreatureStage.Adult;
                    return true;
                case "overload":
                    stage = CreatureStage.Overload;
                    return true;
                default:
                    stage = default;
                    return false;
            }
        }
    }
}
#endif
