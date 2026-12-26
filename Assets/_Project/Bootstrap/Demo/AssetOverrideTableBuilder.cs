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
    /// Builds <see cref="AssetOverrideTable"/> at <see cref="TableAssetPath"/> by indexing imported GLB assets
    /// under <c>Assets/_Project/Art/WorldProps/</c> using <c>procedural_override_contract.json</c> plus delivered
    /// LOD1 siblings and expanded flora/rock archetypes (P1-16).
    /// </summary>
    /// <remarks>Pre: editor only. Post: AssetOverrideTable.asset updated. Side effects: refreshes assets and writes table asset.</remarks>
    public static class AssetOverrideTableBuilder
    {
        public const string WorldPropsDirectory = "Assets/_Project/Art/WorldProps";
        public const string ContractPath = "Assets/_Project/Art/WorldProps/procedural_override_contract.json";
        public const string TableAssetPath = "Assets/_Project/Bootstrap/Demo/AssetOverrideTable.asset";

        // Expanded flora_rocks GLBs delivered after PROC-02 contract snapshot, mapped to SceneryArchetype names.
        private static readonly (string FileName, string Key, string RegionHint)[] ExtraFloraRocks =
        {
            ("flora_alpine_cushion.glb", "Cushion", AssetOverrideTable.AnyHint),
            ("flora_desert_cactus.glb", "Cactus", AssetOverrideTable.AnyHint),
            ("flora_desert_succulent.glb", "Succulent", AssetOverrideTable.AnyHint),
            ("flora_flower_patch.glb", "FlowerPatch", AssetOverrideTable.AnyHint),
            ("flora_giant_mushroom.glb", "Mushroom", AssetOverrideTable.AnyHint),
            ("flora_marsh_reed.glb", "Reed", AssetOverrideTable.AnyHint),
            ("flora_plume_grass.glb", "PlumeGrass", AssetOverrideTable.AnyHint),
            ("flora_woodland_fern.glb", "Fern", AssetOverrideTable.AnyHint),
            ("rock_cobble_pile.glb", "Cobbles", AssetOverrideTable.AnyHint),
            ("rock_crystal_cluster.glb", "CrystalCluster", AssetOverrideTable.AnyHint),
            ("rock_fluted_karst.glb", "Fluted", AssetOverrideTable.AnyHint),
            ("rock_granite_tor.glb", "Tor", AssetOverrideTable.AnyHint),
            ("rock_hex_columns.glb", "Columns", AssetOverrideTable.AnyHint),
            ("rock_mineral_outcrop.glb", "Outcrop", AssetOverrideTable.AnyHint),
            ("rock_sandstone_ledge.glb", "Ledge", AssetOverrideTable.AnyHint),
            ("rock_slate_slabs.glb", "Slabs", AssetOverrideTable.AnyHint),
            ("tree_alpine_krummholz.glb", "Krummholz", AssetOverrideTable.AnyHint),
            ("tree_coastal_mangrove.glb", "Mangrove", AssetOverrideTable.AnyHint),
            ("tree_coastal_palm.glb", "Palm", AssetOverrideTable.AnyHint),
            ("tree_dead_snag.glb", "Snag", AssetOverrideTable.AnyHint),
            ("tree_fallen_log.glb", "Log", AssetOverrideTable.AnyHint),
            ("tree_savanna_umbrella.glb", "Umbrella", AssetOverrideTable.AnyHint),
            ("tree_silver_birch.glb", "Birch", AssetOverrideTable.AnyHint),
            ("tree_slender_cypress.glb", "Cypress", AssetOverrideTable.AnyHint),
            ("tree_swamp_cypress.glb", "SwampTree", AssetOverrideTable.AnyHint),
            ("tree_tall_pine.glb", "Pine", AssetOverrideTable.AnyHint),
        };

        /// <summary>Scans WorldProps GLB assets and writes <see cref="TableAssetPath"/>.</summary>
        /// <remarks>Pre: editor only. Post: AssetOverrideTable.asset created/updated and saved. Side effects: writes asset.</remarks>
        [MenuItem("COSMIMERA/Build Asset Override Table")]
        public static AssetOverrideTable Build()
        {
            var entries = new List<AssetOverrideEntry>();
            var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (File.Exists(ContractPath))
            {
                JObject root = JObject.Parse(File.ReadAllText(ContractPath));
                if (root["overrides"] is JArray overrides)
                {
                    foreach (JToken token in overrides)
                    {
                        string domainStr = token["domain"]?.ToString();
                        string relPath = token["glb_path"]?.ToString();
                        string enumKey = token["enum_key"]?.ToString();
                        string regionHint = token["region_hint"]?.ToString();
                        string eraHint = token["era_hint"]?.ToString();

                        // PROC-02 contract placed era hints ("Ancient", "Steampunk") in region_hint for Stargate and SkyshipWreck.
                        string normalizedRegion = NormalizeEnumKey(regionHint);
                        bool isEraHintInRegion =
                            (!string.IsNullOrEmpty(regionHint) &&
                             regionHint.StartsWith("ArchEra.", StringComparison.OrdinalIgnoreCase)) ||
                            (!string.Equals(normalizedRegion, AssetOverrideTable.AnyHint, StringComparison.OrdinalIgnoreCase) &&
                             !Enum.TryParse(normalizedRegion, true, out ArchRegion _) &&
                             Enum.TryParse(normalizedRegion, true, out ArchEra _));
                        if (isEraHintInRegion)
                        {
                            if (string.IsNullOrEmpty(eraHint) ||
                                string.Equals(eraHint, AssetOverrideTable.AnyHint, StringComparison.OrdinalIgnoreCase))
                            {
                                eraHint = normalizedRegion;
                            }

                            regionHint = AssetOverrideTable.AnyHint;
                        }

                        if (!TryParseDomain(domainStr, out AssetDomain domain) || string.IsNullOrEmpty(relPath) ||
                            string.IsNullOrEmpty(enumKey))
                        {
                            continue;
                        }

                        string key = NormalizeEnumKey(enumKey);
                        // PROC-02 contract used "Crystal" for rock_ore_crystal_vein.glb; enum name is CrystalCluster.
                        if (domain == AssetDomain.FloraRocks && string.Equals(key, "Crystal", StringComparison.OrdinalIgnoreCase))
                        {
                            key = "CrystalCluster";
                        }

                        string assetPath = ResolveAssetPath(relPath);
                        TryAddWithLod1(entries, seenPaths, domain, key, regionHint, eraHint, assetPath);
                    }
                }
            }

            foreach ((string fileName, string key, string regionHint) extra in ExtraFloraRocks)
            {
                string assetPath = $"{WorldPropsDirectory}/flora_rocks/{extra.fileName}";
                TryAddWithLod1(entries, seenPaths, AssetDomain.FloraRocks, extra.key, extra.regionHint,
                    AssetOverrideTable.AnyHint, assetPath);
            }

            var table = AssetDatabase.LoadAssetAtPath<AssetOverrideTable>(TableAssetPath);
            if (table == null)
            {
                table = ScriptableObject.CreateInstance<AssetOverrideTable>();
                table.SetEntries(entries);
                AssetDatabase.CreateAsset(table, TableAssetPath);
            }
            else
            {
                table.SetEntries(entries);
                EditorUtility.SetDirty(table);
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[AssetOverrideTableBuilder] Updated {TableAssetPath} ({entries.Count} overrides).");
            return table;
        }

        /// <summary>Batchmode entry: <c>-executeMethod Cosmimera.Bootstrap.Demo.AssetOverrideTableBuilder.BuildBatch</c>.</summary>
        /// <remarks>Pre: batchmode. Post: table built and Editor exits 0 on success or 1 on error. Side effects: writes asset and exits Editor.</remarks>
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

        private static void TryAddWithLod1(
            List<AssetOverrideEntry> entries,
            HashSet<string> seenPaths,
            AssetDomain domain,
            string key,
            string regionHint,
            string eraHint,
            string lod0Path)
        {
            TryAddEntry(entries, seenPaths, domain, key, regionHint, eraHint, 0, lod0Path);

            if (lod0Path.EndsWith(".glb", StringComparison.OrdinalIgnoreCase))
            {
                string lod1Path = lod0Path.Substring(0, lod0Path.Length - 4) + "_lod1.glb";
                if (File.Exists(lod1Path))
                {
                    TryAddEntry(entries, seenPaths, domain, key, regionHint, eraHint, 1, lod1Path);
                }
            }
        }

        internal static bool HasEmbeddedGlbImages(string assetPath)
        {
            if (string.IsNullOrEmpty(assetPath) ||
                !assetPath.EndsWith(".glb", StringComparison.OrdinalIgnoreCase) ||
                !File.Exists(assetPath))
            {
                return false;
            }

            try
            {
                using var stream = File.OpenRead(assetPath);
                if (stream.Length < 20)
                {
                    return false;
                }

                using var reader = new BinaryReader(stream);
                uint magic = reader.ReadUInt32();
                reader.ReadUInt32(); // version
                reader.ReadUInt32(); // total length
                uint chunkLength = reader.ReadUInt32();
                uint chunkType = reader.ReadUInt32();
                if (magic != 0x46546C67u || chunkType != 0x4E4F534Au || chunkLength == 0u ||
                    20L + chunkLength > stream.Length)
                {
                    return false;
                }

                byte[] jsonBytes = reader.ReadBytes((int)chunkLength);
                JObject root = JObject.Parse(System.Text.Encoding.UTF8.GetString(jsonBytes));
                return root["images"] is JArray images && images.Count > 0;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static readonly HashSet<string> SolidBlobCanopyGlbNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            // FloraRocks trees (5) + solid-blob flowering bushes (2)
            "tree_temperate_oak.glb",
            "tree_pine_snow.glb",
            "tree_rainforest_banyan.glb",
            "tree_crystal_willow.glb",
            "tree_desert_baobab.glb",
            "bush_flowering_cluster.glb",
            "bush_flowering_cluster_lod1.glb",
            // Landmarks world tree (2)
            "landmark_world_banyan_pillar.glb",
            "landmark_world_banyan_pillar_lod1.glb",
            // Crops blobby tree/bush props (4)
            "crop_volt_citrus.glb",
            "crop_ember_pepper.glb",
            "crop_frost_berry.glb",
            "crop_gale_tea.glb",
        };

        internal static bool IsSolidBlobCanopyGlb(string assetPath)
        {
            if (string.IsNullOrEmpty(assetPath))
            {
                return false;
            }

            return SolidBlobCanopyGlbNames.Contains(Path.GetFileName(assetPath));
        }

        private static void TryAddEntry(
            List<AssetOverrideEntry> entries,
            HashSet<string> seenPaths,
            AssetDomain domain,
            string key,
            string regionHint,
            string eraHint,
            int lodLevel,
            string assetPath)
        {
            if (string.IsNullOrEmpty(assetPath) || !File.Exists(assetPath) || !seenPaths.Add(assetPath))
            {
                return;
            }

            if (HasEmbeddedGlbImages(assetPath) || IsSolidBlobCanopyGlb(assetPath))
            {
                return;
            }

            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            if (prefab == null)
            {
                return;
            }

            MeasureBounds(prefab, out float heightM, out float radiusM, out float minY);
            entries.Add(new AssetOverrideEntry(
                domain,
                key,
                NormalizeEnumKey(regionHint),
                NormalizeEnumKey(eraHint),
                lodLevel,
                prefab,
                heightM,
                radiusM,
                minY));
        }

        private static string ResolveAssetPath(string contractPath)
        {
            string clean = contractPath.Replace('\\', '/').TrimStart('/');
            if (clean.StartsWith("world_props/", StringComparison.OrdinalIgnoreCase))
            {
                clean = clean.Substring("world_props/".Length);
            }

            return $"{WorldPropsDirectory}/{clean}";
        }

        private static string NormalizeEnumKey(string raw)
        {
            if (string.IsNullOrEmpty(raw))
            {
                return AssetOverrideTable.AnyHint;
            }

            int dot = raw.LastIndexOf('.');
            return dot >= 0 && dot + 1 < raw.Length ? raw.Substring(dot + 1).Trim() : raw.Trim();
        }

        private static bool TryParseDomain(string domainStr, out AssetDomain domain)
        {
            switch (domainStr?.ToLowerInvariant())
            {
                case "flora_rocks": domain = AssetDomain.FloraRocks; return true;
                case "dungeon_walls": domain = AssetDomain.DungeonWalls; return true;
                case "landmarks": domain = AssetDomain.Landmarks; return true;
                case "gear": domain = AssetDomain.Gear; return true;
                case "crops": domain = AssetDomain.Crops; return true;
                case "settlements": domain = AssetDomain.Settlements; return true;
                default: domain = default; return false;
            }
        }

        private static void MeasureBounds(GameObject prefab, out float heightM, out float radiusM, out float minY)
        {
            GameObject instance = UnityEngine.Object.Instantiate(prefab);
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
                    EncapsulateLocalMesh(smr.transform, instance.transform, smr.sharedMesh.bounds, ref hasBounds, ref combined);
                }

                if (hasBounds)
                {
                    heightM = Mathf.Max(0f, combined.size.y);
                    float rx = Mathf.Max(Mathf.Abs(combined.min.x), Mathf.Abs(combined.max.x));
                    float rz = Mathf.Max(Mathf.Abs(combined.min.z), Mathf.Abs(combined.max.z));
                    radiusM = Mathf.Sqrt(rx * rx + rz * rz);
                    minY = combined.min.y;
                }
                else
                {
                    heightM = 0f;
                    radiusM = 0f;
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
    }
}
#endif
