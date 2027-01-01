using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using Cosmimera.Core.Contracts;

namespace Cosmimera.Bootstrap.Demo
{
    public enum SettlementModularCategory
    {
        Building = 0,
        WorkshopSlot = 1,
        DungeonWall = 2,
        WonderOptIn = 3,
    }

    public readonly struct SettlementTintPalette
    {
        public readonly Color WallOrBody;
        public readonly Color Roof;
        public readonly Color Trim;
        public readonly Color Glow;
        public readonly float GlowStrength;

        public SettlementTintPalette(Color wallOrBody, Color roof, Color trim, Color glow, float glowStrength = 1.4f)
        {
            WallOrBody = wallOrBody;
            Roof = roof;
            Trim = trim;
            Glow = glow;
            GlowStrength = glowStrength;
        }
    }

    /// <summary>
    /// AG-02 Track A modular assembler for settlements, A7 workshop functional slots,
    /// 15-era roof trims, and dungeon walls. Follows LandmarkModularKit.cs fallback contract.
    /// </summary>
    public static class SettlementModularKit
    {
        public const float StoreyHeightM = 3.0f;
        public const float MaxOverhangM = 2.2f;
        public const float WallSinkM = -0.30f;
        public const float HallDoorWidthM = 1.8f;
        public const float HallDoorHeightM = 2.4f;
        public const float FactoryLoadingDoorWidthM = 3.0f;
        public const float FactoryLoadingDoorHeightM = 2.6f;
        public const float DungeonPropWallMarginM = 3.8f;
        public const int SteamDeckLod0TriBudget = 4800;

        public static readonly Quaternion A7ObjectForwardCorrection = Quaternion.Euler(0f, 180f, 0f);

        private static readonly int BaseColorFactorId = Shader.PropertyToID("baseColorFactor");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int LegacyColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissiveFactorId = Shader.PropertyToID("emissiveFactor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly int GlowId = Shader.PropertyToID("_Glow");

        [ThreadStatic]
        private static MaterialPropertyBlock _sharedPropertyBlock;

        private static readonly Dictionary<string, string> DungeonBiomeAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "laboratory", "metal_laboratory" }, { "dungeon_wall_laboratory", "metal_laboratory" },
            { "deep_sea", "water_deep_sea" }, { "dungeon_wall_deep_sea", "water_deep_sea" },
            { "cave", "earth_cave" }, { "dungeon_wall_cave", "earth_cave" },
            { "tower", "thunder_tower" }, { "dungeon_wall_tower", "thunder_tower" },
            { "space", "wind_space" }, { "dungeon_wall_space", "wind_space" },
            { "temple", "light_temple" }, { "dungeon_wall_temple", "light_temple" },
            { "rainforest", "wood_rainforest" }, { "dungeon_wall_rainforest", "wood_rainforest" },
            { "volcano", "fire_volcano" }, { "dungeon_wall_volcano", "fire_volcano" },
            { "ice_cap", "ice_cap" }, { "dungeon_wall_ice_cap", "ice_cap" },
            { "labyrinth", "shadow_labyrinth" }, { "dungeon_wall_labyrinth", "shadow_labyrinth" },
        };

        /// <summary>Bridges DungeonDressing bare terrainId, spec dungeon_wall_* keys, and element-prefixed AssetOverrideTable keys.</summary>
        public static string NormalizeDungeonBiomeKey(string key)
        {
            if (string.IsNullOrWhiteSpace(key)) return string.Empty;
            string k = key.Trim();
            return DungeonBiomeAliases.TryGetValue(k, out string mapped) ? mapped : k;
        }

        private static readonly Dictionary<string, string> EraNameToOrnamentSlug = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "MythicDawn", "01_mythic" },
            { "StoneTotem", "02_stone" },
            { "BronzeHeroic", "03_bronze" },
            { "ClassicalEmpire", "04_classical" },
            { "MedievalHighFantasy", "05_feudal" },
            { "AgeOfSail", "06_nautical" },
            { "AetherSteam", "07_aether_steam" },
            { "DieselIron", "08_diesel" },
            { "ElectricNeon", "09_electric_neon" },
            { "CrystalCyber", "10_crystal_cyber" },
            { "Solarpunk", "11_solarpunk" },
            { "NearOrbit", "12_near_orbit" },
            { "SpaceOpera", "13_space_opera" },
            // Explicit Era 13/14 parity mapping (prevents WorldEra vs Forge/Fleet_v4 index inversion)
            { "VoidAscension", "14_void_string" },
            { "VoidSuperstring", "14_void_string" },
            { "PostApocalypse", "15_post_apoc" },
        };

        public static bool TryResolveEraOrnamentSlug(string eraName, out string slug)
        {
            slug = null;
            if (string.IsNullOrWhiteSpace(eraName))
                return false;
            return EraNameToOrnamentSlug.TryGetValue(eraName.Trim(), out slug);
        }

        public static bool IsInEntranceClearanceZone(float localX, float localZ, float doorCenterX, float doorWidthM, float clearanceDepthM = MaxOverhangM)
        {
            Contract.Requires(math.isfinite(localX) && math.isfinite(localZ), "Coordinates must be finite");
            Contract.Requires(doorWidthM > 0f && clearanceDepthM > 0f, "Door dimensions must be positive");
            return localZ >= 0f
                && localZ <= clearanceDepthM
                && math.abs(localX - doorCenterX) < (doorWidthM * 0.5f + 0.25f);
        }

        public static bool IsValidOverhang(float overhangM)
        {
            Contract.Requires(math.isfinite(overhangM), "overhangM must be finite");
            return overhangM >= 0f && overhangM <= MaxOverhangM;
        }

        public static bool IsValidDungeonPropMargin(float distanceFromWallCenterM)
        {
            Contract.Requires(math.isfinite(distanceFromWallCenterM), "distance must be finite");
            return distanceFromWallCenterM >= DungeonPropWallMarginM;
        }

        public static bool TryAssembleBuilding(
            IAssetMeshProvider assetOverrides,
            string settlementKey,
            string regionHint,
            string eraName,
            in SettlementTintPalette palette,
            Transform parent,
            out GameObject root,
            out GameObject lod1Root,
            float targetHeightM = 0f,
            float maxFootprintRadiusM = 0f)
        {
            root = null;
            lod1Root = null;
            if (assetOverrides == null || string.IsNullOrWhiteSpace(settlementKey) || parent == null)
                return false;

            if (!assetOverrides.TryResolve(AssetDomain.Settlements, settlementKey, regionHint, eraName, 0, out var ov) || ov.prefab == null)
                return false;

            root = UnityEngine.Object.Instantiate(ov.prefab, parent, false);
            root.name = "ModularSettlement_" + settlementKey;
            StripColliders(root);
            ApplyNormalizedScale(root, ov, targetHeightM, maxFootprintRadiusM);
            ApplyPaletteTint(root, palette);

            // Attach shared 15-era roof ornament if socket_building_fx exists and ornament resolves.
            Transform fxSocket = root.transform.Find("socket_building_fx");
            if (fxSocket != null && TryResolveEraOrnamentSlug(eraName, out string slug))
            {
                if (assetOverrides.TryResolve(AssetDomain.Landmarks, "EraOrnament", AssetOverrideTable.AnyHint, eraName, 0, out var ovOrn) && ovOrn.prefab != null)
                {
                    var ornGo = UnityEngine.Object.Instantiate(ovOrn.prefab, fxSocket, false);
                    ornGo.name = "EraOrnament_" + slug;
                    StripColliders(ornGo);
                    ApplyPaletteTint(ornGo, palette);
                }
            }

            if (assetOverrides.TryResolve(AssetDomain.Settlements, settlementKey, regionHint, eraName, 1, out var ovLod1) && ovLod1.prefab != null)
            {
                lod1Root = UnityEngine.Object.Instantiate(ovLod1.prefab, parent, false);
                lod1Root.name = settlementKey + "_LOD1";
                StripColliders(lod1Root);
                lod1Root.transform.localScale = root.transform.localScale;
                lod1Root.transform.localPosition = root.transform.localPosition;
                lod1Root.transform.localRotation = root.transform.localRotation;
                lod1Root.SetActive(false);
                ApplyPaletteTint(lod1Root, palette);
            }

            return true;
        }

        private static void ApplyNormalizedScale(GameObject target, in AssetOverrideEntry entry, float targetHeightM, float maxFootprintRadiusM)
        {
            if (target == null || targetHeightM <= 0.001f || entry.naturalHeightM <= 0.001f)
                return;

            float scale = targetHeightM / entry.naturalHeightM;
            if (maxFootprintRadiusM > 0.001f && entry.naturalRadiusM > 0.001f)
            {
                float maxScaleByRadius = maxFootprintRadiusM / entry.naturalRadiusM;
                if (scale > maxScaleByRadius)
                    scale = maxScaleByRadius;
            }

            target.transform.localScale *= scale;
            target.transform.localPosition = new Vector3(0f, -entry.naturalMinY * scale, 0f);
        }

        private static void StripColliders(GameObject target)
        {
            if (target == null) return;
            var colliders = target.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colliders.Length; i++)
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(colliders[i]);
                else UnityEngine.Object.DestroyImmediate(colliders[i]);
            }
        }

        /// <summary>
        /// Places an A7 atelier/workshop prop into a building functional slot,
        /// automatically applying Euler(0, 180, 0) to align native -Z A7 assets to +Z settlement space.
        /// </summary>
        public static bool TryAssembleWorkshopSlot(
            IAssetMeshProvider assetOverrides,
            string a7PropKey,
            string regionHint,
            string eraName,
            in SettlementTintPalette palette,
            Transform slotTransform,
            out GameObject propRoot)
        {
            propRoot = null;
            if (assetOverrides == null || string.IsNullOrWhiteSpace(a7PropKey) || slotTransform == null)
                return false;

            if (!assetOverrides.TryResolve(AssetDomain.Settlements, a7PropKey, regionHint, eraName, 0, out var ov) || ov.prefab == null)
                return false;

            propRoot = UnityEngine.Object.Instantiate(ov.prefab, slotTransform, false);
            propRoot.name = "AtelierSlot_" + a7PropKey;
            propRoot.transform.localRotation = A7ObjectForwardCorrection;
            ApplyPaletteTint(propRoot, palette);
            return true;
        }

        public static bool TryAssembleDungeonWall(
            IAssetMeshProvider assetOverrides,
            string dungeonWallKey,
            string regionHint,
            string eraName,
            in SettlementTintPalette palette,
            Transform parent,
            out GameObject wallRoot)
        {
            wallRoot = null;
            if (assetOverrides == null || string.IsNullOrWhiteSpace(dungeonWallKey) || parent == null)
                return false;

            string resolvedKey = NormalizeDungeonBiomeKey(dungeonWallKey);
            if ((!assetOverrides.TryResolve(AssetDomain.DungeonWalls, resolvedKey, regionHint, eraName, 0, out var ov) || ov.prefab == null) &&
                (!assetOverrides.TryResolve(AssetDomain.DungeonWalls, dungeonWallKey, regionHint, eraName, 0, out ov) || ov.prefab == null))
                return false;

            wallRoot = UnityEngine.Object.Instantiate(ov.prefab, parent, false);
            wallRoot.name = "ModularDungeonWall_" + dungeonWallKey;
            ApplyPaletteTint(wallRoot, palette);
            return true;
        }

        public static void ApplyPaletteTint(GameObject target, in SettlementTintPalette palette)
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
                    bool isGlow = matName.IndexOf("glow", StringComparison.OrdinalIgnoreCase) >= 0
                        || matName.IndexOf("emissive", StringComparison.OrdinalIgnoreCase) >= 0
                        || matName.IndexOf("lamp", StringComparison.OrdinalIgnoreCase) >= 0;

                    Color tint;
                    if (isGlow)
                        tint = palette.Glow;
                    else if (matName.IndexOf("roof", StringComparison.OrdinalIgnoreCase) >= 0)
                        tint = palette.Roof;
                    else if (matName.IndexOf("trim", StringComparison.OrdinalIgnoreCase) >= 0
                        || matName.IndexOf("metal", StringComparison.OrdinalIgnoreCase) >= 0
                        || matName.IndexOf("brass", StringComparison.OrdinalIgnoreCase) >= 0)
                        tint = palette.Trim;
                    else
                        tint = palette.WallOrBody;

                    Color orig = ReadBaseColor(mat);
                    Color effectiveTint = new Color(orig.r * tint.r, orig.g * tint.g, orig.b * tint.b, orig.a);

                    if (mat.HasProperty(BaseColorFactorId)) block.SetColor(BaseColorFactorId, effectiveTint);
                    if (mat.HasProperty(BaseColorId)) block.SetColor(BaseColorId, effectiveTint);
                    if (mat.HasProperty(LegacyColorId)) block.SetColor(LegacyColorId, effectiveTint);

                    if (isGlow && palette.GlowStrength > 0f)
                    {
                        Color glow = palette.Glow * palette.GlowStrength;
                        if (mat.HasProperty(EmissiveFactorId)) block.SetColor(EmissiveFactorId, glow);
                        if (mat.HasProperty(EmissionColorId)) block.SetColor(EmissionColorId, glow);
                        if (mat.HasProperty(GlowId)) block.SetFloat(GlowId, Mathf.Clamp(palette.GlowStrength, 0f, 2f));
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
    }
}
