#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using Cosmimera.WorldGen;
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
        /// <summary>Root directory containing split-stream modular landmark GLB kits.</summary>
        /// <remarks>Pre: none. Post: constant asset path. Side effects: none.</remarks>
        public const string ModularLandmarksDirectory = "Assets/_Project/Art/WorldProps/landmarks_modular";
        public const string ContractPath = "Assets/_Project/Art/WorldProps/procedural_override_contract.json";
        public const string TableAssetPath = "Assets/_Project/Bootstrap/Demo/AssetOverrideTable.asset";

        // Split-stream + modular landmark kits (Track A: Base/Mid/Crown; Track B: Core + Attachments).
        private static readonly (string Folder, string Key, bool IsTrackA, string[] AttFiles)[] ModularLandmarks =
        {
            ("landmark_star_observatory",      "Observatory",     true,  Array.Empty<string>()),
            ("landmark_ancient_stargates",     "Stargate",        true,  Array.Empty<string>()),
            ("landmark_sun_temple_altar",      "SunAltar",        true,  Array.Empty<string>()),
            ("landmark_glacial_citadel_spire", "Spire",           true,  Array.Empty<string>()),
            ("landmark_leyline_obelisk",       "Obelisk",         true,  Array.Empty<string>()),
            ("landmark_space_elevator",        "SpaceElevator",   true,  Array.Empty<string>()),
            ("landmark_world_banyan_pillar",   "WorldTreePillar", false, new[] { "spirit_lantern_pillar", "root_shrine_stone", "glow_blossom_cluster" }),
            ("landmark_skyship_wreckage",      "SkyshipWreck",    false, new[] { "crater_debris_rock", "aether_crystal_shard", "copper_vent_beacon" }),
            ("landmark_outpost_campfire_arch", "OutpostArch",     false, new[] { "faction_banner_pole", "brazier_totem", "rune_cairn_stakes" }),
            ("landmark_volcanic_crater",       "VolcanicCrater",  false, new[] { "lava_vent_chimney", "obsidian_monolith", "magma_brazier_pylon" }),
            ("landmark_abyss_trench_mouth",    "AbyssTrench",     false, new[] { "coral_arch_cluster", "pearl_beacon_pillar", "tide_rune_buoy" }),
        };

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

            IndexModularLandmarks(entries, seenPaths);
            IndexVehicles(entries, seenPaths);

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

        private static void IndexModularLandmarks(List<AssetOverrideEntry> entries, HashSet<string> seenPaths)
        {
            string modRoot = $"{ModularLandmarksDirectory}/modules";
            if (!Directory.Exists(modRoot))
            {
                return;
            }

            foreach ((string folder, string key, bool isTrackA, string[] attFiles) item in ModularLandmarks)
            {
                string dir = $"{modRoot}/{item.folder}";
                if (item.isTrackA)
                {
                    TryAddWithLod1(entries, seenPaths, AssetDomain.Landmarks, item.key + "_Base",
                        AssetOverrideTable.AnyHint, AssetOverrideTable.AnyHint, $"{dir}/{item.folder}_base.glb");
                    TryAddWithLod1(entries, seenPaths, AssetDomain.Landmarks, item.key + "_Mid",
                        AssetOverrideTable.AnyHint, AssetOverrideTable.AnyHint, $"{dir}/{item.folder}_mid.glb");
                    TryAddWithLod1(entries, seenPaths, AssetDomain.Landmarks, item.key + "_Crown",
                        AssetOverrideTable.AnyHint, AssetOverrideTable.AnyHint, $"{dir}/{item.folder}_crown.glb");
                }
                else
                {
                    string corePath = $"{dir}/{item.folder}_core.glb";
                    TryAddWithLod1(entries, seenPaths, AssetDomain.Landmarks, item.key + "_Core",
                        AssetOverrideTable.AnyHint, AssetOverrideTable.AnyHint, corePath);
                    for (int i = 0; i < item.attFiles.Length; i++)
                    {
                        TryAddWithLod1(entries, seenPaths, AssetDomain.Landmarks, $"{item.key}_Att{i}",
                            AssetOverrideTable.AnyHint, AssetOverrideTable.AnyHint,
                            $"{dir}/{item.folder}_att_{item.attFiles[i]}.glb");
                    }
                }
            }

            string eraDir = $"{modRoot}/shared_era_parts";
            if (Directory.Exists(eraDir))
            {
                string[] eraFiles = Directory.GetFiles(eraDir, "era_*_ornament.glb");
                Array.Sort(eraFiles, StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < eraFiles.Length; i++)
                {
                    string assetPath = eraFiles[i].Replace('\\', '/');
                    string fileName = Path.GetFileName(assetPath);
                    if (!TryParseEraOrnamentFileName(fileName, out string eraHint))
                    {
                        Debug.LogWarning($"[AssetOverrideTableBuilder] Skipping unrecognized era ornament filename: {fileName}");
                        continue;
                    }

                    TryAddWithLod1(entries, seenPaths, AssetDomain.Landmarks, "EraOrnament",
                        AssetOverrideTable.AnyHint, eraHint, assetPath);
                }
            }
        }

        private static void IndexVehicles(List<AssetOverrideEntry> entries, HashSet<string> seenPaths)
        {
            string vehRoot = $"{WorldPropsDirectory}/vehicles";
            if (!Directory.Exists(vehRoot))
            {
                return;
            }

            string[] glbFiles = Directory.GetFiles(vehRoot, "*.glb", SearchOption.AllDirectories);
            Array.Sort(glbFiles, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < glbFiles.Length; i++)
            {
                string assetPath = glbFiles[i].Replace('\\', '/');
                string stem = Path.GetFileNameWithoutExtension(assetPath);
                if (stem.EndsWith("_lod1", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string key = stem.EndsWith("_lod0", StringComparison.OrdinalIgnoreCase)
                    ? stem.Substring(0, stem.Length - 5)
                    : stem;
                TryAddWithLod1(entries, seenPaths, AssetDomain.Vehicles, key,
                    AssetOverrideTable.AnyHint, AssetOverrideTable.AnyHint, assetPath);
            }
        }

        // Forge 15-era ornament slugs mapped explicitly to WorldEra + ArchitectureMeshes.EraLook(WorldEra).
        // Note: zip numbers 14_void_string and 15_post_apoc are reversed relative to WorldEra (13=PostApocalypse, 14=VoidAscension).
        private static readonly (string Slug, string EraHint)[] ForgeEraOrnamentHints =
        {
            ("01_mythic",        "MythicDawn/Primal/Ancient"),
            ("02_stone",         "StoneTotem/Primal"),
            ("03_bronze",        "BronzeHeroic/Agrarian"),
            ("04_feudal",        "ClassicalEmpire/Agrarian"),
            ("05_medieval",      "MedievalHighFantasy/Mercantile"),
            ("06_nautical",      "AgeOfSail/Mercantile"),
            ("07_aether_steam",  "AetherSteam/Steampunk"),
            ("08_diesel",        "DieselIron/Industrial"),
            ("09_neon_electric", "ElectricNeon/Industrial"),
            ("10_crystal_cyber", "CrystalCyber/Future"),
            ("11_solarpunk",     "Solarpunk/Future"),
            ("12_near_future",   "NearOrbit/Future"),
            ("13_space_opera",   "SpaceOpera/Future"),
            ("14_void_string",   "VoidAscension/Future"),
            ("15_post_apoc",     "PostApocalypse/Wasteland"),
        };

        internal static bool TryParseEraOrnamentFileName(string fileName, out string eraHint)
        {
            eraHint = null;
            if (string.IsNullOrEmpty(fileName))
            {
                return false;
            }

            string baseName = Path.GetFileName(fileName);
            const string prefix = "era_";
            const string suffix = "_ornament.glb";
            if (!baseName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ||
                !baseName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) ||
                baseName.Length <= prefix.Length + suffix.Length)
            {
                return false;
            }

            string token = baseName.Substring(prefix.Length, baseName.Length - prefix.Length - suffix.Length);
            for (int i = 0; i < ForgeEraOrnamentHints.Length; i++)
            {
                if (string.Equals(token, ForgeEraOrnamentHints[i].Slug, StringComparison.OrdinalIgnoreCase))
                {
                    eraHint = ForgeEraOrnamentHints[i].EraHint;
                    return true;
                }
            }

            if (!int.TryParse(token, out _))
            {
                if (Enum.TryParse(token, true, out ArchEra archEra) && Enum.IsDefined(typeof(ArchEra), archEra))
                {
                    eraHint = archEra.ToString();
                    return true;
                }

                if (Enum.TryParse(token, true, out WorldEra worldEra) && Enum.IsDefined(typeof(WorldEra), worldEra))
                {
                    eraHint = $"{worldEra}/{ArchitectureMeshes.EraLook(worldEra)}";
                    return true;
                }
            }

            return false;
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
            // Landmarks world tree (2 + modular core)
            "landmark_world_banyan_pillar.glb",
            "landmark_world_banyan_pillar_lod1.glb",
            "landmark_world_banyan_pillar_core.glb",
            "landmark_world_banyan_pillar_core_lod1.glb",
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
                case "vehicles": domain = AssetDomain.Vehicles; return true;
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
