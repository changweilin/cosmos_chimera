using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using Cosmimera.Core.Contracts;

namespace Cosmimera.Bootstrap.Demo
{
    public enum FloraRocksModularStream
    {
        StreamA_GpuInstancing = 0,
        StreamB_TrunkLeafCardTree = 1,
        StreamC_TriplanarRockLandform = 2,
        StreamD_CropOrGatherable = 3,
    }

    public readonly struct FloraRocksTintPalette
    {
        public readonly Color BaseTint;
        public readonly Color FoliageTint;
        public readonly Color AccentTint;
        public readonly Color EmissiveTint;
        public readonly float EmissiveStrength;

        public FloraRocksTintPalette(Color baseTint, Color foliageTint, Color accentTint, Color emissiveTint, float emissiveStrength = 0f)
        {
            BaseTint = baseTint;
            FoliageTint = foliageTint;
            AccentTint = accentTint;
            EmissiveTint = emissiveTint;
            EmissiveStrength = emissiveStrength;
        }
    }

    /// <summary>
    /// AG-01 hybrid modular assembler for flora, rocks, landforms, and crops.
    /// Mirrors LandmarkModularKit.cs fallback contract: returns false with zero side effects
    /// whenever assetOverrides is null, key is empty, or required modules are absent,
    /// allowing callers (GrassField, CropFieldView, ForestFloor, LandformFeatureView)
    /// to fall back seamlessly to procedural meshes.
    /// </summary>
    public static class FloraRocksModularKit
    {
        public const float DefaultSlopeSinkM = 0.05f;
        public const float RockShelfMinClearHeightM = 2.9f;
        public const float OrchardColliderRadiusM = 0.5f;
        public const int MaxInstancedBatchSize = 1023;
        public const float ForestFloorTreeRootFactor = 0.21f;
        public const float ForestFloorTreeCrownFactor = 0.62f;
        public const float ForestFloorTreeBareCrownFactor = 0.40f;
        public const float ForestFloorRockRootFactor = 0.68f;
        public const float ForestFloorCrystalRootFactor = 0.84f;
        public const float ForestFloorMinRadiusM = 0.36f;

        private static readonly int BaseColorFactorId = Shader.PropertyToID("baseColorFactor");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int LegacyColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissiveFactorId = Shader.PropertyToID("emissiveFactor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly int GlowId = Shader.PropertyToID("_Glow");

        [ThreadStatic]
        private static MaterialPropertyBlock _sharedPropertyBlock;

        private static readonly Dictionary<string, string> ArchetypeAliasToModularKey = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "Broadleaf", "flora_tree_broadleaf" },
            { "Willow", "flora_tree_willow" },
            { "Pine", "flora_tree_pine" },
            { "Boulder", "rock_boulder" },
            { "Tor", "rock_tor" },
            { "Ledge", "rock_ledge" },
            { "Columns", "rock_columns" },
        };

        /// <summary>Maps PascalCase SceneryArchetype names (e.g. Broadleaf, Tor) to snake_case modular keys when needed.</summary>
        public static string NormalizeFloraRockKey(string key)
        {
            if (string.IsNullOrWhiteSpace(key)) return string.Empty;
            return ArchetypeAliasToModularKey.TryGetValue(key.Trim(), out string mapped) ? mapped : key.Trim();
        }

        private static readonly HashSet<string> GrassFreeTerrains = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "ice_field",
            "glacier",
        };

        private static readonly HashSet<string> SolidBlobBlockedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "solid_blob_tree",
            "sphere_canopy",
            "landmark_world_banyan_pillar_core",
        };

        public static FloraRocksModularStream StreamForKey(string overrideKey)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(overrideKey), "overrideKey must be non-empty");
            if (overrideKey.StartsWith("flora_tree_", StringComparison.OrdinalIgnoreCase))
                return FloraRocksModularStream.StreamB_TrunkLeafCardTree;
            if (overrideKey.StartsWith("rock_", StringComparison.OrdinalIgnoreCase)
                || overrideKey.StartsWith("landform_", StringComparison.OrdinalIgnoreCase))
                return FloraRocksModularStream.StreamC_TriplanarRockLandform;
            if (overrideKey.StartsWith("crop_", StringComparison.OrdinalIgnoreCase)
                || overrideKey.StartsWith("gather_", StringComparison.OrdinalIgnoreCase))
                return FloraRocksModularStream.StreamD_CropOrGatherable;
            return FloraRocksModularStream.StreamA_GpuInstancing;
        }

        public static bool IsGrassAllowedOnTerrain(string terrainId)
        {
            if (string.IsNullOrWhiteSpace(terrainId))
                return true;
            return !GrassFreeTerrains.Contains(terrainId);
        }

        public static bool IsSolidBlobCanopyKey(string overrideKey)
        {
            if (string.IsNullOrWhiteSpace(overrideKey))
                return false;
            if (SolidBlobBlockedKeys.Contains(overrideKey))
                return true;
            return overrideKey.IndexOf("blob_canopy", StringComparison.OrdinalIgnoreCase) >= 0
                || overrideKey.IndexOf("sphere_tree", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static bool IsValidRockShelfClearance(float clearHeightM)
        {
            Contract.Requires(math.isfinite(clearHeightM), "clearHeightM must be finite");
            return clearHeightM >= RockShelfMinClearHeightM;
        }

        public static float ComputeForestFloorFootprint(FloraRocksModularStream stream, float sizeM, bool isBareTree = false, bool isCrystal = false)
        {
            Contract.Requires(math.isfinite(sizeM) && sizeM >= 0f, "sizeM must be finite and non-negative");
            float raw;
            switch (stream)
            {
                case FloraRocksModularStream.StreamB_TrunkLeafCardTree:
                    raw = sizeM * (isBareTree ? ForestFloorTreeBareCrownFactor : ForestFloorTreeCrownFactor);
                    break;
                case FloraRocksModularStream.StreamC_TriplanarRockLandform:
                    raw = sizeM * (isCrystal ? ForestFloorCrystalRootFactor : ForestFloorRockRootFactor);
                    break;
                default:
                    raw = sizeM * ForestFloorTreeRootFactor;
                    break;
            }
            return math.max(ForestFloorMinRadiusM, raw);
        }

        public static bool TryAssembleTree(
            IAssetMeshProvider assetOverrides,
            string overrideKey,
            string regionHint,
            string eraHint,
            in FloraRocksTintPalette palette,
            Transform parent,
            out GameObject root,
            out GameObject lod1Root)
        {
            root = null;
            lod1Root = null;
            if (assetOverrides == null || string.IsNullOrWhiteSpace(overrideKey) || parent == null)
                return false;
            if (IsSolidBlobCanopyKey(overrideKey))
                return false;

            // Prefer modular Trunk + Canopy split; fall back to single VP-P1-16 hero key.
            bool hasTrunk = assetOverrides.TryResolve(AssetDomain.FloraRocks, overrideKey + "_Trunk", regionHint, eraHint, 0, out var ovTrunk);
            bool hasCanopy = assetOverrides.TryResolve(AssetDomain.FloraRocks, overrideKey + "_Canopy", regionHint, eraHint, 0, out var ovCanopy);
            if (hasTrunk && hasCanopy && ovTrunk.prefab != null && ovCanopy.prefab != null)
            {
                root = new GameObject("ModularTree_" + overrideKey);
                root.transform.SetParent(parent, false);
                root.transform.localPosition = new Vector3(0f, -DefaultSlopeSinkM, 0f);

                var trunkGo = UnityEngine.Object.Instantiate(ovTrunk.prefab, root.transform, false);
                trunkGo.name = overrideKey + "_Trunk";
                var canopyGo = UnityEngine.Object.Instantiate(ovCanopy.prefab, root.transform, false);
                canopyGo.name = overrideKey + "_Canopy";

                ApplyPaletteTint(root, palette);
                if (assetOverrides.TryResolve(AssetDomain.FloraRocks, overrideKey + "_Trunk", regionHint, eraHint, 1, out var trunkFar) &&
                    assetOverrides.TryResolve(AssetDomain.FloraRocks, overrideKey + "_Canopy", regionHint, eraHint, 1, out var canopyFar) &&
                    trunkFar.prefab != null && canopyFar.prefab != null)
                {
                    lod1Root = new GameObject(overrideKey + "_LOD1");
                    lod1Root.SetActive(false);
                    lod1Root.transform.SetParent(parent, false);
                    lod1Root.transform.localPosition = root.transform.localPosition;
                    UnityEngine.Object.Instantiate(trunkFar.prefab, lod1Root.transform, false);
                    UnityEngine.Object.Instantiate(canopyFar.prefab, lod1Root.transform, false);
                    ApplyPaletteTint(lod1Root, palette);
                }
                return true;
            }

            if (assetOverrides.TryResolve(AssetDomain.FloraRocks, overrideKey, regionHint, eraHint, 0, out var ovHero) && ovHero.prefab != null)
            {
                root = UnityEngine.Object.Instantiate(ovHero.prefab, parent, false);
                root.name = "ModularTree_" + overrideKey;
                root.transform.localPosition = new Vector3(0f, -DefaultSlopeSinkM, 0f);
                ApplyPaletteTint(root, palette);
                TryAttachLod1(assetOverrides, AssetDomain.FloraRocks, overrideKey, regionHint, eraHint, palette, parent, root.transform.localPosition, root.transform.localRotation, out lod1Root);
                return true;
            }

            return false;
        }

        public static bool TryAssembleRockOrLandform(
            IAssetMeshProvider assetOverrides,
            string overrideKey,
            string regionHint,
            string eraHint,
            in FloraRocksTintPalette palette,
            Transform parent,
            out GameObject root,
            out GameObject lod1Root)
        {
            root = null;
            lod1Root = null;
            if (assetOverrides == null || string.IsNullOrWhiteSpace(overrideKey) || parent == null)
                return false;

            if (!assetOverrides.TryResolve(AssetDomain.FloraRocks, overrideKey, regionHint, eraHint, 0, out var ov) || ov.prefab == null)
                return false;

            root = UnityEngine.Object.Instantiate(ov.prefab, parent, false);
            root.name = "ModularRock_" + overrideKey;
            ApplyPaletteTint(root, palette);
            TryAttachLod1(assetOverrides, AssetDomain.FloraRocks, overrideKey, regionHint, eraHint, palette, parent, root.transform.localPosition, root.transform.localRotation, out lod1Root);
            return true;
        }

        /// <summary>Alias matching modular_flora_rocks_spec.json / README.md for landform assembly.</summary>
        public static bool TryAssembleLandform(
            IAssetMeshProvider assetOverrides,
            string overrideKey,
            string regionHint,
            string eraHint,
            in FloraRocksTintPalette palette,
            Transform parent,
            out GameObject root,
            out GameObject lod1Root)
        {
            return TryAssembleRockOrLandform(assetOverrides, NormalizeFloraRockKey(overrideKey), regionHint, eraHint, palette, parent, out root, out lod1Root);
        }

        public static bool TryAssembleCrop(
            IAssetMeshProvider assetOverrides,
            string cropOverrideKey,
            string stageNodeName,
            string regionHint,
            string eraHint,
            bool isOrchard,
            float orchardHeightM,
            in FloraRocksTintPalette palette,
            Transform parent,
            out GameObject root)
        {
            root = null;
            if (assetOverrides == null || string.IsNullOrWhiteSpace(cropOverrideKey) || parent == null)
                return false;

            string targetStage = string.IsNullOrWhiteSpace(stageNodeName) ? "Stage_Mature" : stageNodeName;
            if (!assetOverrides.TryResolve(AssetDomain.Crops, cropOverrideKey, regionHint, eraHint, 0, out var ov) || ov.prefab == null)
                return false;

            root = UnityEngine.Object.Instantiate(ov.prefab, parent, false);
            root.name = "ModularCrop_" + cropOverrideKey;
            // Crop GLBs already bake -0.0555m root burial and CropFieldView applies SinkM; avoid double-sinking.
            root.transform.localPosition = Vector3.zero;

            // Toggle growth stage child if multi-stage prefab is present.
            Transform stageTransform = root.transform.Find(targetStage);
            if (stageTransform != null)
            {
                for (int i = 0; i < root.transform.childCount; i++)
                {
                    Transform child = root.transform.GetChild(i);
                    if (child.name.StartsWith("Stage_", StringComparison.Ordinal))
                        child.gameObject.SetActive(child == stageTransform);
                }
            }

            if (isOrchard && orchardHeightM > 0f && root.GetComponent<Collider>() == null)
            {
                var cap = root.AddComponent<CapsuleCollider>();
                cap.radius = OrchardColliderRadiusM;
                cap.height = orchardHeightM;
                cap.center = new Vector3(0f, 0.5f * orchardHeightM, 0f);
            }

            ApplyPaletteTint(root, palette);
            return true;
        }

        public static void ApplyPaletteTint(GameObject target, in FloraRocksTintPalette palette)
        {
            if (target == null)
                return;

            var renderers = target.GetComponentsInChildren<Renderer>(true);
            MaterialPropertyBlock block = _sharedPropertyBlock ?? (_sharedPropertyBlock = new MaterialPropertyBlock());
            block.Clear();
            for (int r = 0; r < renderers.Length; r++)
            {
                var rend = renderers[r];
                var mats = rend.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    var mat = mats[i];
                    if (mat == null)
                        continue;

                    rend.GetPropertyBlock(block, i);
                    string matName = mat.name ?? string.Empty;
                    Color tint = ResolveColorForMaterialName(matName, palette, out bool isEmissive);
                    Color orig = ReadBaseColor(mat);
                    Color effectiveTint = new Color(orig.r * tint.r, orig.g * tint.g, orig.b * tint.b, orig.a);

                    if (mat.HasProperty(BaseColorFactorId)) block.SetColor(BaseColorFactorId, effectiveTint);
                    if (mat.HasProperty(BaseColorId)) block.SetColor(BaseColorId, effectiveTint);
                    if (mat.HasProperty(LegacyColorId)) block.SetColor(LegacyColorId, effectiveTint);

                    if (isEmissive && palette.EmissiveStrength > 0f)
                    {
                        Color glow = palette.EmissiveTint * palette.EmissiveStrength;
                        if (mat.HasProperty(EmissiveFactorId)) block.SetColor(EmissiveFactorId, glow);
                        if (mat.HasProperty(EmissionColorId)) block.SetColor(EmissionColorId, glow);
                        if (mat.HasProperty(GlowId)) block.SetFloat(GlowId, Mathf.Clamp(palette.EmissiveStrength, 0f, 2f));
                    }

                    rend.SetPropertyBlock(block, i);
                }
            }
        }

        private static Color ReadBaseColor(Material mat)
        {
            if (mat.HasProperty(BaseColorFactorId)) return mat.GetColor(BaseColorFactorId);
            if (mat.HasProperty(BaseColorId)) return mat.GetColor(BaseColorId);
            if (mat.HasProperty(LegacyColorId)) return mat.GetColor(LegacyColorId);
            return Color.white;
        }

        private static Color ResolveColorForMaterialName(string matName, in FloraRocksTintPalette palette, out bool isEmissive)
        {
            isEmissive = matName.IndexOf("glow", StringComparison.OrdinalIgnoreCase) >= 0
                || matName.IndexOf("crystal", StringComparison.OrdinalIgnoreCase) >= 0
                || matName.IndexOf("emissive", StringComparison.OrdinalIgnoreCase) >= 0;
            if (isEmissive)
                return palette.EmissiveTint;
            if (matName.IndexOf("leaf", StringComparison.OrdinalIgnoreCase) >= 0
                || matName.IndexOf("foliage", StringComparison.OrdinalIgnoreCase) >= 0
                || matName.IndexOf("canopy", StringComparison.OrdinalIgnoreCase) >= 0
                || matName.IndexOf("moss", StringComparison.OrdinalIgnoreCase) >= 0)
                return palette.FoliageTint;
            if (matName.IndexOf("flower", StringComparison.OrdinalIgnoreCase) >= 0
                || matName.IndexOf("berry", StringComparison.OrdinalIgnoreCase) >= 0
                || matName.IndexOf("accent", StringComparison.OrdinalIgnoreCase) >= 0)
                return palette.AccentTint;
            return palette.BaseTint;
        }

        private static void TryAttachLod1(
            IAssetMeshProvider assetOverrides,
            AssetDomain domain,
            string key,
            string regionHint,
            string eraHint,
            in FloraRocksTintPalette palette,
            Transform parent,
            Vector3 localPos,
            Quaternion localRot,
            out GameObject lod1Root)
        {
            lod1Root = null;
            if (assetOverrides.TryResolve(domain, key, regionHint, eraHint, 1, out var ovLod1) && ovLod1.prefab != null)
            {
                lod1Root = UnityEngine.Object.Instantiate(ovLod1.prefab, parent, false);
                lod1Root.name = key + "_LOD1";
                lod1Root.transform.localPosition = localPos;
                lod1Root.transform.localRotation = localRot;
                lod1Root.SetActive(false);
                ApplyPaletteTint(lod1Root, palette);
            }
        }
    }
}
