using System;
using Unity.Mathematics;
using UnityEngine;
using Cosmimera.Core.Contracts;

namespace Cosmimera.Bootstrap.Demo
{
    public enum VehicleSourceAxis
    {
        UnityPlusZForward = 0,
        PlusXForwardYUp = 1,   // objects_vehicle_v8 FBX & livery_v3 Fleet.bytes
        MinusZForwardYUp = 2,  // livery_v3 exported FBX
    }

    public readonly struct VehicleLiverySpec
    {
        public readonly Color BaseTint;
        public readonly Color WeatherColor;
        public readonly float WeatherStrength;
        public readonly Texture2D CoatTile;
        public readonly bool AllowBeaconGlow;
        public readonly Color GlowColor;
        public readonly float GlowStrength;

        public VehicleLiverySpec(
            Color baseTint,
            Color weatherColor,
            float weatherStrength = 0f,
            Texture2D coatTile = null,
            bool allowBeaconGlow = false,
            Color glowColor = default,
            float glowStrength = 0f)
        {
            BaseTint = baseTint;
            WeatherColor = weatherColor;
            WeatherStrength = weatherStrength;
            CoatTile = coatTile;
            AllowBeaconGlow = allowBeaconGlow;
            GlowColor = glowColor;
            GlowStrength = glowStrength;
        }
    }

    /// <summary>
    /// AG-04 Track B modular assembler for vehicles and fleet craft.
    /// Reconciles F8 Hero Core, v8 5-slot sockets (body/running/power/rack/top),
    /// livery_v3 460-tile MPB coat binding, and Q-A28 default zero-glow policy.
    /// </summary>
    public static class VehicleModularKit
    {
        public const int StandardLod0TriBudget = 4000;
        public const float DamageDropThreshold = 0.5f;
        public const float GroundContactToleranceM = 0.01f;
        public const int EndSlotIndex = 4; // top / culture

        public static readonly Vector3 CartDraftSocket = new Vector3(2.12f, 0.52f, 0f);
        public static readonly Vector3 SledDraftSocket = new Vector3(1.68f, 0.46f, 0f);
        // Unity +Z forward equivalents of the raw +X draft sockets above:
        public static readonly Vector3 CartDraftSocketUnity = new Vector3(0f, 0.52f, 2.12f);
        public static readonly Vector3 SledDraftSocketUnity = new Vector3(0f, 0.46f, 1.68f);

        private static readonly int BaseColorFactorId = Shader.PropertyToID("baseColorFactor");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int LegacyColorId = Shader.PropertyToID("_Color");
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int WeatherColorId = Shader.PropertyToID("_WeatherColor");
        private static readonly int WeatherStrengthId = Shader.PropertyToID("_WeatherStrength");
        private static readonly int GlowStrengthId = Shader.PropertyToID("_GlowStrength");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly int GlowId = Shader.PropertyToID("_Glow");

        [ThreadStatic]
        private static MaterialPropertyBlock _sharedPropertyBlock;

        public static Quaternion AxisCorrectionFor(VehicleSourceAxis sourceAxis)
        {
            switch (sourceAxis)
            {
                case VehicleSourceAxis.PlusXForwardYUp:
                    return Quaternion.Euler(0f, -90f, 0f);
                case VehicleSourceAxis.MinusZForwardYUp:
                    return Quaternion.Euler(0f, 180f, 0f);
                default:
                    return Quaternion.identity;
            }
        }

        public static string NormalizeDomainSlug(string domain)
        {
            if (string.IsNullOrWhiteSpace(domain))
                return "Land";
            string trimmed = domain.Trim();
            if (trimmed.Equals("Air", StringComparison.OrdinalIgnoreCase))
                return "Sky";
            return trimmed;
        }

        public static string CoatTileKey(int era, int paint, int number, int style)
        {
            Contract.Requires(number >= 1 && number <= 4, "ink number must be 1..4");
            Contract.Requires(style >= 0 && style <= 4, "pattern style must be 0..4");
            int paletteIdx = paint < 0 ? (8 + era) : paint;
            int coatIdx = paletteIdx * 4 + (number - 1);
            return $"Tiles/coat_{coatIdx}_{style}";
        }

        public static bool ShouldDropEndSlot(float damage01, float roll01)
        {
            Contract.Requires(math.isfinite(damage01) && math.isfinite(roll01), "inputs must be finite");
            if (damage01 < DamageDropThreshold)
                return false;
            float dropChance = math.saturate((damage01 - DamageDropThreshold) / (1f - DamageDropThreshold));
            return roll01 < dropChance;
        }

        public static bool TryAssembleVehicle(
            IAssetMeshProvider assetOverrides,
            string vehicleKey,
            VehicleSourceAxis sourceAxis,
            string regionHint,
            string eraHint,
            float damage01,
            float damageRoll01,
            in VehicleLiverySpec livery,
            Transform parent,
            out GameObject root,
            out GameObject lod1Root)
        {
            root = null;
            lod1Root = null;
            if (assetOverrides == null || string.IsNullOrWhiteSpace(vehicleKey) || parent == null)
                return false;

            Quaternion axisFix = AxisCorrectionFor(sourceAxis);
            bool dropTop = ShouldDropEndSlot(damage01, damageRoll01);

            // Track B: prefer Hero Core (_Body) + modular sockets (_Running/_Power/_Rack/_Top); fall back to single hero key.
            if (assetOverrides.TryResolve(AssetDomain.Vehicles, vehicleKey + "_Body", regionHint, eraHint, 0, out var ovBody) && ovBody.prefab != null)
            {
                root = new GameObject("ModularVehicle_" + vehicleKey);
                root.transform.SetParent(parent, false);
                root.transform.localRotation = axisFix;

                var bodyGo = UnityEngine.Object.Instantiate(ovBody.prefab, root.transform, false);
                bodyGo.name = vehicleKey + "_Body";

                TryAttachSocketPart(assetOverrides, vehicleKey + "_Running", regionHint, eraHint, root.transform);
                TryAttachSocketPart(assetOverrides, vehicleKey + "_Power", regionHint, eraHint, root.transform);
                TryAttachSocketPart(assetOverrides, vehicleKey + "_Rack", regionHint, eraHint, root.transform);
                if (!dropTop)
                    TryAttachSocketPart(assetOverrides, vehicleKey + "_Top", regionHint, eraHint, root.transform);

                ApplyLiveryAndGlowPolicy(root, livery);
                TryAttachLod1(assetOverrides, vehicleKey, regionHint, eraHint, livery, parent, root.transform.localPosition, axisFix, out lod1Root);
                return true;
            }

            if (assetOverrides.TryResolve(AssetDomain.Vehicles, vehicleKey, regionHint, eraHint, 0, out var ovHero) && ovHero.prefab != null)
            {
                root = UnityEngine.Object.Instantiate(ovHero.prefab, parent, false);
                root.name = "ModularVehicle_" + vehicleKey;
                root.transform.localRotation = axisFix;
                ApplyLiveryAndGlowPolicy(root, livery);
                TryAttachLod1(assetOverrides, vehicleKey, regionHint, eraHint, livery, parent, root.transform.localPosition, axisFix, out lod1Root);
                return true;
            }

            return false;
        }

        public static void ApplyLiveryAndGlowPolicy(GameObject target, in VehicleLiverySpec livery)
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
                    bool nameHasEnamel = matName.IndexOf("enamel", StringComparison.OrdinalIgnoreCase) >= 0;
                    bool nameHasGlow = matName.IndexOf("glow", StringComparison.OrdinalIgnoreCase) >= 0;
                    bool nameHasBody = matName.IndexOf("body", StringComparison.OrdinalIgnoreCase) >= 0;
                    bool isEnamel = nameHasEnamel || (!nameHasGlow && !nameHasBody && mats.Length >= 3 && i == 2);
                    bool isGlow = !isEnamel && (nameHasGlow || (!nameHasBody && mats.Length >= 3 && i == 1));

                    Color orig = ReadBaseColor(mat);
                    Color effectiveTint = new Color(orig.r * livery.BaseTint.r, orig.g * livery.BaseTint.g, orig.b * livery.BaseTint.b, orig.a);
                    if (mat.HasProperty(BaseColorFactorId)) block.SetColor(BaseColorFactorId, effectiveTint);
                    if (mat.HasProperty(BaseColorId)) block.SetColor(BaseColorId, effectiveTint);
                    if (mat.HasProperty(LegacyColorId)) block.SetColor(LegacyColorId, effectiveTint);
                    if (mat.HasProperty(WeatherColorId)) block.SetColor(WeatherColorId, livery.WeatherColor);
                    if (mat.HasProperty(WeatherStrengthId)) block.SetFloat(WeatherStrengthId, livery.WeatherStrength);

                    if (isEnamel && livery.CoatTile != null)
                    {
                        if (mat.HasProperty(MainTexId)) block.SetTexture(MainTexId, livery.CoatTile);
                        if (mat.HasProperty(BaseMapId)) block.SetTexture(BaseMapId, livery.CoatTile);
                    }

                    // Enforce Q-A28 default zero-glow on vehicles unless explicitly exempted.
                    float effectiveGlow = (isGlow && livery.AllowBeaconGlow) ? livery.GlowStrength : 0f;
                    if (mat.HasProperty(GlowId)) block.SetFloat(GlowId, Mathf.Clamp(effectiveGlow, 0f, 2f));
                    if (mat.HasProperty(GlowStrengthId)) block.SetFloat(GlowStrengthId, effectiveGlow);
                    if (mat.HasProperty(EmissionColorId)) block.SetColor(EmissionColorId, effectiveGlow > 0f ? livery.GlowColor * effectiveGlow : Color.black);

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

        private static void TryAttachSocketPart(IAssetMeshProvider provider, string partKey, string regionHint, string eraHint, Transform parent)
        {
            if (provider.TryResolve(AssetDomain.Vehicles, partKey, regionHint, eraHint, 0, out var ov) && ov.prefab != null)
            {
                var go = UnityEngine.Object.Instantiate(ov.prefab, parent, false);
                go.name = partKey;
            }
        }

        private static void TryAttachLod1(
            IAssetMeshProvider provider,
            string key,
            string regionHint,
            string eraHint,
            in VehicleLiverySpec livery,
            Transform parent,
            Vector3 localPos,
            Quaternion axisFix,
            out GameObject lod1Root)
        {
            lod1Root = null;
            if (provider.TryResolve(AssetDomain.Vehicles, key, regionHint, eraHint, 1, out var ovLod1) && ovLod1.prefab != null)
            {
                lod1Root = UnityEngine.Object.Instantiate(ovLod1.prefab, parent, false);
                lod1Root.name = key + "_LOD1";
                lod1Root.transform.localPosition = localPos;
                lod1Root.transform.localRotation = axisFix;
                lod1Root.SetActive(false);
                ApplyLiveryAndGlowPolicy(lod1Root, livery);
            }
        }
    }
}
