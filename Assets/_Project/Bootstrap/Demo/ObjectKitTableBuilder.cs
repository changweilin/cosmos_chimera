#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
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

        private const string DamagedSuffix = "_dmg";

        /// <summary>Rebuilds the table from the manifest, enabling read/write on every kit FBX first.</summary>
        /// <remarks>
        /// Pre: editor; object-kit.json and the local (untracked) kit FBX present (forge generator 3+: one FBX per function and set, meshes named
        /// "&lt;Era&gt;_&lt;slot&gt;_v&lt;k&gt;" / "&lt;Era&gt;_&lt;slot&gt;_dmg").
        /// Post: one entry per delivered (function, era, region or shared, slot, variant) mesh, its geometry copied unchanged
        /// into the set blob under Resources/ObjectKit (Q-A45); throws when an FBX lacks a listed slot variant.
        /// Side effects: may reimport kit FBX files (read/write on; tangents, animation, cameras, lights, blend shapes off),
        /// writes TableAssetPath and, per ObjectKitTable.SetCount set, its chunked geometry file and part index.
        /// </remarks>
        [MenuItem("COSMIMERA/Build Object Kit Table")]
        public static void Build()
        {
            string manifestPath = Path.Combine(Application.dataPath, "_Project/Art/Objects/object-kit.json");
            if (!File.Exists(manifestPath)) throw new FileNotFoundException("run forge tools/object-kit/build.py", manifestPath);
            JObject manifest = JObject.Parse(File.ReadAllText(manifestPath));

            var parts = new List<ObjectKitPart>();
            // Packed set files: one deflate stream per (function, era) chunk, so the runtime inflates only what it uses.
            var sets = new MemoryStream[ObjectKitTable.SetCount];
            var chunks = new List<ObjectKitChunk>[ObjectKitTable.SetCount];
            for (int i = 0; i < sets.Length; i++)
            {
                sets[i] = new MemoryStream();
                chunks[i] = new List<ObjectKitChunk>();
            }

            long raw = 0;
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
                    parts.AddRange(ReadChunk(function, archEra, null, asset, slots, sets[0], chunks[0], ref raw));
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
                            int set = ObjectKitTable.SetOf(archRegion);
                            parts.AddRange(ReadChunk(function, archEra, archRegion, asset, slots, sets[set], chunks[set], ref raw));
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

            var indexLengths = new int[sets.Length];
            var bySet = new List<ObjectKitPart>[sets.Length];
            for (int set = 0; set < bySet.Length; set++) bySet[set] = new List<ObjectKitPart>();
            foreach (ObjectKitPart part in parts) bySet[part.Set].Add(part);
            string folder = $"{KitDirectory}/Resources/{ObjectKitTable.SetFolder}";
            Directory.CreateDirectory(folder);
            long packed = 0;
            for (int set = 0; set < sets.Length; set++)
            {
                string path = $"{KitDirectory}/Resources/{ObjectKitTable.SetResource(set)}.bytes";
                File.WriteAllBytes(path, sets[set].ToArray());
                packed += sets[set].Length;

                byte[] index = ObjectKitPart.WriteIndex(bySet[set], chunks[set]);
                indexLengths[set] = index.Length;
                string indexPath = $"{KitDirectory}/Resources/{ObjectKitTable.IndexResource(set)}.bytes";
                using (FileStream file = File.Create(indexPath))
                using (var deflate = new DeflateStream(file, System.IO.Compression.CompressionLevel.Optimal))
                    deflate.Write(index, 0, index.Length);
                packed += new FileInfo(indexPath).Length;
            }

            AssetDatabase.Refresh();
            table.Replace(indexLengths);
            EditorUtility.SetDirty(table);
            AssetDatabase.SaveAssets();
            Debug.Log($"[ObjectKitTableBuilder] {parts.Count} parts → {TableAssetPath}; geometry {raw / 1e6:F1} MB, deflated with indexes {packed / 1e6:F1} MB");
        }

        // The assembler reads vertices, normals, colour masks and submeshes on the CPU, which needs read/write meshes.
        // Kit meshes are never rendered or animated themselves, so tangents (16 B per vertex over ~126k meshes), cameras,
        // lights, blend shapes and rigs are dropped at import: the assembled meshes come out identical. Materials stay,
        // because Read takes the slot material names from them.
        private static void EnsureReadable(string asset)
        {
            // The kit FBX are a local, untracked cache (.gitignore); a fresh clone has only the committed blobs.
            if (!File.Exists(asset)) throw new FileNotFoundException("kit FBX are local only: run forge tools/object-kit/build.py", asset);
            var importer = AssetImporter.GetAtPath(asset) as ModelImporter;
            if (importer == null) throw new InvalidOperationException($"{asset} is not an imported model");
            if (Configure(importer)) importer.SaveAndReimport();
        }

        // Returns whether anything changed.
        private static bool Configure(ModelImporter importer)
        {
            if (importer.isReadable && importer.importTangents == ModelImporterTangents.None && !importer.importAnimation
                && !importer.importCameras && !importer.importLights && !importer.importBlendShapes
                && importer.animationType == ModelImporterAnimationType.None) return false;
            importer.isReadable = true;
            importer.importTangents = ModelImporterTangents.None;
            importer.importAnimation = false;
            importer.importCameras = false;
            importer.importLights = false;
            importer.importBlendShapes = false;
            importer.animationType = ModelImporterAnimationType.None;
            return true;
        }

        // Kit FBX are a local cache with no committed .meta, so every fresh delivery imports with defaults; setting the
        // kit options before the first import saves EnsureReadable a second full reimport of ~700 MB.
        private sealed class KitImport : AssetPostprocessor
        {
            private void OnPreprocessModel()
            {
                if (!assetPath.StartsWith(KitDirectory + "/", StringComparison.Ordinal)) return;
                if (assetImporter is ModelImporter importer) Configure(importer);
            }
        }

        private static List<ObjectKitPart> ReadChunk(ObjectFunction function, ArchEra era, ArchRegion? region, string asset,
            List<string> slots, MemoryStream packedSet, List<ObjectKitChunk> chunks, ref long raw)
        {
            var chunk = new MemoryStream();
            List<ObjectKitPart> parts = Read(function, era, region, asset, slots, chunk, chunks.Count);
            int offset = checked((int)packedSet.Length);
            using (var deflate = new DeflateStream(packedSet, System.IO.Compression.CompressionLevel.Optimal, true))
            {
                chunk.Position = 0;
                chunk.CopyTo(deflate);
            }

            chunks.Add(new ObjectKitChunk(offset, checked((int)packedSet.Length - offset), checked((int)chunk.Length)));
            raw += chunk.Length;
            return parts;
        }

        private static List<ObjectKitPart> Read(ObjectFunction function, ArchEra era, ArchRegion? region, string asset,
            List<string> slots, MemoryStream set, int chunk)
        {
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(asset);
            if (root == null) throw new InvalidOperationException($"{asset} not imported");
            // One file holds every era (fewer files, faster reimport); this era's meshes carry its name as a prefix.
            string prefix = era + "_";
            var found = new Dictionary<string, ObjectKitPart>();
            foreach (MeshFilter filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                string full = filter.sharedMesh != null ? filter.sharedMesh.name : filter.name;
                if (!full.StartsWith(prefix, StringComparison.Ordinal)) continue;
                string name = full.Substring(prefix.Length);
                // Q-A43: "<slot>_dmg" is the slot's one broken base shape.
                bool damaged = name.EndsWith(DamagedSuffix, StringComparison.Ordinal);
                int variant = 0;
                int cut = damaged ? name.Length - DamagedSuffix.Length : name.LastIndexOf("_v", StringComparison.Ordinal);
                if (cut < 0 || (!damaged && !int.TryParse(name.Substring(cut + 2), out variant))) continue;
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
                found[name] = WritePart(function, era, region, slot, variant, filter.sharedMesh, toObject, materials, damaged, set, chunk);
            }

            var parts = new List<ObjectKitPart>();

            for (int s = 0; s < slots.Count; s++)
            {
                for (int v = 0; v < ObjectLooks.VariantsPerSlot; v++)
                {
                    string key = $"{slots[s]}_v{v}";
                    if (!found.TryGetValue(key, out ObjectKitPart part)) throw new InvalidOperationException($"{asset} lacks {prefix}{key}");
                    parts.Add(part);
                }

                string broken = slots[s] + DamagedSuffix;
                if (!found.TryGetValue(broken, out ObjectKitPart damagedPart)) throw new InvalidOperationException($"{asset} lacks {prefix}{broken}");
                parts.Add(damagedPart);
            }

            return parts;
        }

        // Copies the imported mesh's arrays verbatim, so the assembler reads the same floats as from the Mesh; the layout is
        // documented on ObjectKitPart. Variants an FBX carries but the manifest does not list still take blob space; the forge
        // only exports listed ones.
        private static ObjectKitPart WritePart(ObjectFunction function, ArchEra era, ArchRegion? region, int slot, int variant,
            Mesh mesh, Matrix4x4 toObject, string[] materials, bool damaged, MemoryStream set, int chunk)
        {
            int offset = checked((int)set.Length);
            int n = mesh.vertexCount;
            var pos = new List<Vector3>(n);
            var nrm = new List<Vector3>(n);
            var col = new List<Color>(n);
            mesh.GetVertices(pos);
            mesh.GetNormals(nrm);
            mesh.GetColors(col);
            if (nrm.Count != 0 && nrm.Count != n) throw new InvalidOperationException($"{mesh.name}: {nrm.Count} normals for {n} vertices");
            if (col.Count != 0 && col.Count != n) throw new InvalidOperationException($"{mesh.name}: {col.Count} colours for {n} vertices");

            Write(set, MemoryMarshal.AsBytes(pos.ToArray().AsSpan()));
            if (nrm.Count == n && n > 0) Write(set, MemoryMarshal.AsBytes(nrm.ToArray().AsSpan()));
            ObjectKitColours colours = col.Count == 0 ? ObjectKitColours.None : ExactInBytes(col) ? ObjectKitColours.Bytes : ObjectKitColours.Floats;
            if (colours == ObjectKitColours.Bytes)
            {
                var packed = new Color32[n];
                for (int i = 0; i < n; i++) packed[i] = col[i];
                Write(set, MemoryMarshal.AsBytes(packed.AsSpan()));
            }
            else if (colours == ObjectKitColours.Floats)
            {
                Write(set, MemoryMarshal.AsBytes(col.ToArray().AsSpan()));
            }

            var counts = new int[mesh.subMeshCount];
            var tri = new List<int>();
            for (int sub = 0; sub < counts.Length; sub++)
            {
                mesh.GetTriangles(tri, sub);
                counts[sub] = tri.Count;
                if (ObjectKitPart.IndexSize(n) == 2)
                {
                    var narrow = new ushort[tri.Count];
                    for (int i = 0; i < narrow.Length; i++) narrow[i] = checked((ushort)tri[i]);
                    Write(set, MemoryMarshal.AsBytes(narrow.AsSpan()));
                }
                else
                {
                    Write(set, MemoryMarshal.AsBytes(tri.ToArray().AsSpan()));
                }
            }

            return new ObjectKitPart(function, era, region, slot, variant, toObject, materials, damaged, offset, n,
                nrm.Count == n && n > 0, colours, counts, chunk);
        }

        // Bytes only when Color32 → Color gives back the identical float, so the assembled vertex colours stay bit-equal.
        private static bool ExactInBytes(List<Color> colours)
        {
            // Component-wise: Color's == is approximate.
            foreach (Color c in colours)
            {
                Color back = (Color32)c;
                if (back.r != c.r || back.g != c.g || back.b != c.b || back.a != c.a) return false;
            }

            return true;
        }

        private static void Write(MemoryStream set, ReadOnlySpan<byte> bytes)
        {
            set.Write(bytes);
            int pad = ObjectKitPart.Align4(bytes.Length) - bytes.Length;
            for (int i = 0; i < pad; i++) set.WriteByte(0);
        }
    }
}
#endif
