#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>Builds <see cref="ObjectKitTable"/> from the forge part kits listed in object-kit.json.</summary>
    /// <remarks>
    /// REQ: docs/decisions/ADR-0016-forge-procedural-part-kits.md. Run after every forge delivery:
    /// <c>-executeMethod Cosmimera.Bootstrap.Demo.ObjectKitTableBuilder.Build</c>.
    /// </remarks>
    public static class ObjectKitTableBuilder
    {
        /// <summary>Folder the forge delivers into.</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const string KitDirectory = "Assets/_Project/Art/Objects";

        /// <summary>Where the generated table lives.</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const string TableAssetPath = KitDirectory + "/Resources/" + ObjectKitTable.ResourceName + ".asset";

        /// <summary>Rebuilds the table from the manifest, enabling read/write on every kit FBX first.</summary>
        /// <remarks>
        /// Pre: editor; object-kit.json present.
        /// Post: one entry per delivered (function, era, region or shared, slot, variant) mesh; throws when an FBX lacks a listed slot variant.
        /// Side effects: may reimport kit FBX files (isReadable), writes TableAssetPath.
        /// </remarks>
        [MenuItem("COSMIMERA/Build Object Kit Table")]
        public static void Build()
        {
            string manifestPath = Path.Combine(Application.dataPath, "_Project/Art/Objects/object-kit.json");
            if (!File.Exists(manifestPath)) throw new FileNotFoundException("run forge tools/object-kit/build.py", manifestPath);
            JObject manifest = JObject.Parse(File.ReadAllText(manifestPath));

            var parts = new List<ObjectKitPart>();
            foreach (JProperty fn in ((JObject)manifest["functions"]).Properties())
            {
                var function = (ObjectFunction)Enum.Parse(typeof(ObjectFunction), fn.Name);
                var slots = new List<string>();
                foreach (JToken s in fn.Value["slots"]) slots.Add((string)s);
                foreach (JProperty era in ((JObject)fn.Value["eras"]).Properties())
                {
                    var archEra = (ArchEra)Enum.Parse(typeof(ArchEra), era.Name);
                    string asset = $"{KitDirectory}/{(string)era.Value["file"]}";
                    EnsureReadable(asset);
                    parts.AddRange(Read(function, archEra, null, asset, slots));
                }

                // REQ: everyday-objects.md#四星球形體 — the four newer planets' own forms, delivered per function in batches.
                if (fn.Value["regions"] is JObject regions)
                {
                    foreach (JProperty region in regions.Properties())
                    {
                        var archRegion = (ArchRegion)Enum.Parse(typeof(ArchRegion), region.Name);
                        foreach (JProperty era in ((JObject)region.Value).Properties())
                        {
                            var archEra = (ArchEra)Enum.Parse(typeof(ArchEra), era.Name);
                            string asset = $"{KitDirectory}/{(string)era.Value["file"]}";
                            EnsureReadable(asset);
                            parts.AddRange(Read(function, archEra, archRegion, asset, slots));
                        }
                    }
                }
            }

            var table = AssetDatabase.LoadAssetAtPath<ObjectKitTable>(TableAssetPath);
            if (table == null)
            {
                table = ScriptableObject.CreateInstance<ObjectKitTable>();
                AssetDatabase.CreateAsset(table, TableAssetPath);
            }

            table.Replace(parts);
            EditorUtility.SetDirty(table);
            AssetDatabase.SaveAssets();
            Debug.Log($"[ObjectKitTableBuilder] {parts.Count} parts → {TableAssetPath}");
        }

        // The assembler reads vertices, colour masks and submeshes on the CPU, which needs read/write meshes.
        private static void EnsureReadable(string asset)
        {
            var importer = AssetImporter.GetAtPath(asset) as ModelImporter;
            if (importer == null) throw new InvalidOperationException($"{asset} is not an imported model");
            if (importer.isReadable) return;
            importer.isReadable = true;
            importer.SaveAndReimport();
        }

        private static IEnumerable<ObjectKitPart> Read(ObjectFunction function, ArchEra era, ArchRegion? region, string asset,
            List<string> slots)
        {
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(asset);
            if (root == null) throw new InvalidOperationException($"{asset} not imported");
            var found = new Dictionary<string, ObjectKitPart>();
            foreach (MeshFilter filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                string name = filter.sharedMesh != null ? filter.sharedMesh.name : filter.name;
                int cut = name.LastIndexOf("_v", StringComparison.Ordinal);
                if (cut < 0 || !int.TryParse(name.Substring(cut + 2), out int variant)) continue;
                int slot = slots.IndexOf(name.Substring(0, cut));
                if (slot < 0 || variant < 0 || variant >= ObjectLooks.VariantsPerSlot) continue;

                Material[] shared = filter.GetComponent<MeshRenderer>().sharedMaterials;
                var materials = new string[filter.sharedMesh.subMeshCount];
                for (int i = 0; i < materials.Length; i++)
                {
                    string m = i < shared.Length && shared[i] != null ? shared[i].name : "";
                    materials[i] = m.StartsWith("m_", StringComparison.Ordinal) ? m.Substring(2) : m;
                }

                // The whole chain up to and including the asset root: the importer may put the Blender Z-up → Unity
                // Y-up conversion on the root itself, and the root of an imported model always sits at the origin.
                Matrix4x4 toObject = filter.transform.localToWorldMatrix;
                found[name] = new ObjectKitPart(function, era, region, slot, variant, filter.sharedMesh, toObject, materials);
            }

            for (int s = 0; s < slots.Count; s++)
            {
                for (int v = 0; v < ObjectLooks.VariantsPerSlot; v++)
                {
                    string key = $"{slots[s]}_v{v}";
                    if (!found.TryGetValue(key, out ObjectKitPart part)) throw new InvalidOperationException($"{asset} lacks {key}");
                    yield return part;
                }
            }
        }
    }
}
#endif
