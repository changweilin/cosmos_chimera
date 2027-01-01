using System;
using Cosmimera.Core.Contracts;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    public enum GearModularCategory
    {
        HeldWeapon = 0,
        HeldShieldOrFocus = 1,
        HaftedTool = 2,
        ActionOrFieldTool = 3,
    }

    public readonly struct GearTintPalette
    {
        public readonly Color Body;
        public readonly Color Metal;
        public readonly Color Grip;
        public readonly Color Accent;
        public readonly Color Glow;
        public readonly float GlowStrength;

        public GearTintPalette(Color body, Color metal, Color grip, Color accent, Color glow, float glowStrength = 1.4f)
        {
            Body = body;
            Metal = metal;
            Grip = grip;
            Accent = accent;
            Glow = glow;
            GlowStrength = glowStrength;
        }
    }

    /// <summary>
    /// AG-03 Track A modular assembler for weapons, shields, hafted tools, and field/action tools.
    /// Mirrors LandmarkModularKit.cs fallback contract and delegates all race-specific stow/clearance
    /// hooks directly to <see cref="GearNpcFitting"/> (single source of truth across all 25 NpcRaces).
    /// </summary>
    public static class GearModularKit
    {
        public const float BaseHeightM = 1.72f;
        public const float MinUniformScale = 0.72f;
        public const float MaxUniformScale = 1.32f;
        public const float GripOriginToleranceM = 0.01f;
        public const float DefaultBackStowMultiplier = 1.24f;
        public const float CarapaceBackStowMultiplier = 1.58f;

        public static readonly Quaternion PlusZToObjectFrontCorrection = Quaternion.Euler(0f, 180f, 0f);

        private static readonly int BaseColorFactorId = Shader.PropertyToID("baseColorFactor");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int LegacyColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissiveFactorId = Shader.PropertyToID("emissiveFactor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly int GlowId = Shader.PropertyToID("_Glow");

        [ThreadStatic]
        private static MaterialPropertyBlock _sharedPropertyBlock;

        // Name-based guard ONLY (never integer index — Gear_v14 uses i=22/23 vs GearLooks.cs 28/29).
        private static readonly System.Collections.Generic.HashSet<string> GearV14PlusZForwardWeapons =
            new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "Blowgun", "HarpoonGun",
            };

        public static float ComputeUniformScale(float raceHeightM, float raceBulk)
        {
            Contract.Requires(math.isfinite(raceHeightM) && raceHeightM > 0f, "raceHeightM must be positive");
            Contract.Requires(math.isfinite(raceBulk) && raceBulk > 0f, "raceBulk must be positive");
            float hRatio = math.clamp(raceHeightM / BaseHeightM, 0.65f, 1.35f);
            float bulkDamp = math.lerp(1f, math.sqrt(math.max(0.35f, raceBulk)), 0.28f);
            return math.clamp(hRatio * bulkDamp, MinUniformScale, MaxUniformScale);
        }

        public static bool ShouldStowAtHip(NpcRace race) => GearNpcFitting.HasWings(race);

        public static bool ShouldStowAtHip(string raceName)
        {
            return TryParseRace(raceName, out NpcRace race) && GearNpcFitting.HasWings(race);
        }

        public static float BackStowMultiplierForRace(NpcRace race)
        {
            return GearNpcFitting.HasCarapace(race) ? CarapaceBackStowMultiplier : DefaultBackStowMultiplier;
        }

        public static float BackStowMultiplierForRace(string raceName)
        {
            return (TryParseRace(raceName, out NpcRace race) && GearNpcFitting.HasCarapace(race))
                ? CarapaceBackStowMultiplier
                : DefaultBackStowMultiplier;
        }

        public static bool HasPincerClearancePad(NpcRace race) => GearNpcFitting.HasPincers(race);

        public static bool HasPincerClearancePad(string raceName)
        {
            return TryParseRace(raceName, out NpcRace race) && GearNpcFitting.HasPincers(race);
        }

        public static Quaternion ResolveForwardCorrection(string gearKindName, bool isGearV14Source)
        {
            if (isGearV14Source && !string.IsNullOrWhiteSpace(gearKindName) &&
                GearV14PlusZForwardWeapons.Contains(gearKindName.Trim()))
            {
                return PlusZToObjectFrontCorrection;
            }
            return Quaternion.identity;
        }

        public static Quaternion ResolveForwardCorrection(GearKind kind, bool isGearV14Source)
        {
            return ResolveForwardCorrection(kind.ToString(), isGearV14Source);
        }

        private static bool TryParseRace(string raceName, out NpcRace race)
        {
            race = default;
            return !string.IsNullOrWhiteSpace(raceName) &&
                   Enum.TryParse(raceName.Trim(), ignoreCase: true, out race) &&
                   Enum.IsDefined(typeof(NpcRace), race);
        }

        public static bool TryAssembleHeldGear(
            IAssetMeshProvider assetOverrides,
            string overrideKey,
            string gearKindName,
            bool isGearV14Source,
            string regionHint,
            string eraHint,
            in GearTintPalette palette,
            Transform mountSocket,
            out GameObject root,
            out GameObject lod1Root)
        {
            root = null;
            lod1Root = null;
            if (assetOverrides == null || string.IsNullOrWhiteSpace(overrideKey) || mountSocket == null)
                return false;

            Quaternion axisFix = ResolveForwardCorrection(gearKindName, isGearV14Source);

            bool hasGrip = assetOverrides.TryResolve(AssetDomain.Gear, overrideKey + "_Grip", regionHint, eraHint, 0, out var ovGrip);
            bool hasGuard = assetOverrides.TryResolve(AssetDomain.Gear, overrideKey + "_Guard", regionHint, eraHint, 0, out var ovGuard);
            bool hasHead = assetOverrides.TryResolve(AssetDomain.Gear, overrideKey + "_Head", regionHint, eraHint, 0, out var ovHead);
            if (hasGrip && hasGuard && hasHead && ovGrip.prefab != null && ovGuard.prefab != null && ovHead.prefab != null)
            {
                root = new GameObject("ModularGear_" + overrideKey);
                root.transform.SetParent(mountSocket, false);
                root.transform.localRotation = axisFix;

                var gripGo = UnityEngine.Object.Instantiate(ovGrip.prefab, root.transform, false);
                gripGo.name = overrideKey + "_Grip";
                Transform guardAnchor = Cosmimera.Gear17.GearFit.Find(gripGo.transform,"socket_guard") ?? root.transform;
                var guardGo = UnityEngine.Object.Instantiate(ovGuard.prefab, guardAnchor, false);
                guardGo.name = overrideKey + "_Guard";
                if (!Cosmimera.Gear17.GearFit.Snap(guardGo.transform, guardAnchor,
                    Cosmimera.Gear17.GearFit.Find(guardGo.transform, "plug_guard")))
                {
                    root.SetActive(false);
                    UnityEngine.Object.Destroy(root);
                    root = null;
                    return false;
                }
                Transform headAnchor = Cosmimera.Gear17.GearFit.Find(guardGo.transform,"socket_head") ?? root.transform;
                var headGo = UnityEngine.Object.Instantiate(ovHead.prefab, headAnchor, false);
                headGo.name = overrideKey + "_Head";
                if (!Cosmimera.Gear17.GearFit.Snap(headGo.transform, headAnchor,
                    Cosmimera.Gear17.GearFit.Find(headGo.transform, "plug_head")))
                {
                    root.SetActive(false);
                    UnityEngine.Object.Destroy(root);
                    root = null;
                    return false;
                }

                ApplyPaletteTint(root, palette);
                TryAttachLod1(assetOverrides, overrideKey, regionHint, eraHint, palette, mountSocket, root.transform.localPosition, root.transform.localRotation, out lod1Root);
                return true;
            }

            if (assetOverrides.TryResolve(AssetDomain.Gear, overrideKey, regionHint, eraHint, 0, out var ovHero) && ovHero.prefab != null)
            {
                root = UnityEngine.Object.Instantiate(ovHero.prefab, mountSocket, false);
                root.name = "ModularGear_" + overrideKey;
                root.transform.localRotation = axisFix;
                ApplyPaletteTint(root, palette);
                TryAttachLod1(assetOverrides, overrideKey, regionHint, eraHint, palette, mountSocket, root.transform.localPosition, root.transform.localRotation, out lod1Root);
                return true;
            }

            return false;
        }

        public static void ApplyPaletteTint(GameObject target, in GearTintPalette palette)
        {
            if (target == null)
                return;

            var renderers = target.GetComponentsInChildren<Renderer>(true);
            var block = _sharedPropertyBlock ?? (_sharedPropertyBlock = new MaterialPropertyBlock());
            for (int r = 0; r < renderers.Length; r++)
            {
                var rend = renderers[r];
                var mats = rend.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    var mat = mats[i];
                    if (mat == null)
                        continue;

                    block.Clear();
                    rend.GetPropertyBlock(block, i);
                    string matName = mat.name ?? string.Empty;
                    bool isGlow = matName.IndexOf("glow", StringComparison.OrdinalIgnoreCase) >= 0
                        || matName.IndexOf("emissive", StringComparison.OrdinalIgnoreCase) >= 0
                        || matName.IndexOf("gem", StringComparison.OrdinalIgnoreCase) >= 0;

                    Color tint;
                    if (isGlow) tint = palette.Glow;
                    else if (matName.IndexOf("grip", StringComparison.OrdinalIgnoreCase) >= 0 || matName.IndexOf("wrap", StringComparison.OrdinalIgnoreCase) >= 0) tint = palette.Grip;
                    else if (matName.IndexOf("metal", StringComparison.OrdinalIgnoreCase) >= 0 || matName.IndexOf("blade", StringComparison.OrdinalIgnoreCase) >= 0 || matName.IndexOf("steel", StringComparison.OrdinalIgnoreCase) >= 0) tint = palette.Metal;
                    else if (matName.IndexOf("accent", StringComparison.OrdinalIgnoreCase) >= 0 || matName.IndexOf("fit", StringComparison.OrdinalIgnoreCase) >= 0) tint = palette.Accent;
                    else tint = palette.Body;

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

        private static void TryAttachLod1(
            IAssetMeshProvider assetOverrides,
            string key,
            string regionHint,
            string eraHint,
            in GearTintPalette palette,
            Transform parent,
            Vector3 localPos,
            Quaternion localRot,
            out GameObject lod1Root)
        {
            lod1Root = null;
            if (assetOverrides.TryResolve(AssetDomain.Gear, key, regionHint, eraHint, 1, out var ovLod1) && ovLod1.prefab != null)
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
