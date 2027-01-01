using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using Cosmimera.Core.Contracts;

namespace Cosmimera.Bootstrap.Demo
{
    public enum PropModularStream
    {
        TrackA_Modular = 0,          // Machine, Furniture, Lamp
        Parametric_Vessel = 1,       // Vessel, Items_v3
        StaticPool_Grammar = 2,      // Device, Soft, Document
    }

    public readonly struct PropTintPalette
    {
        public readonly Color Body;
        public readonly Color Accent;
        public readonly Color Glow;
        public readonly float GlowStrength;

        public PropTintPalette(Color body, Color accent, Color glow, float glowStrength = 1.4f)
        {
            Body = body;
            Accent = accent;
            Glow = glow;
            GlowStrength = glowStrength;
        }
    }

    /// <summary>
    /// AG-05 3-stream modular assembler for props, furniture, vessels, lamps, machines, and items.
    /// Enforces Q-A28 glow whitelist, PA-23 terrain sink rules, EndSlot damage policy, and -Z/+Z alignment.
    /// </summary>
    public static class PropModularKit
    {
        public const float DefaultSinkM = 0.02f;
        public const float GroundedSinkM = 0.025f;
        public const float FlatSinkM = 0.01f;
        public const float FlatPropHeightM = 0.14f;
        public const float GlowMaterialStrength = 1.4f;
        public const float DamageDropThreshold = 0.5f;

        public static readonly Quaternion MinusZToPlusZCorrection = Quaternion.Euler(0f, 180f, 0f);

        private static readonly int BaseColorFactorId = Shader.PropertyToID("baseColorFactor");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int LegacyColorId = Shader.PropertyToID("_Color");
        private static readonly int GlowId = Shader.PropertyToID("_Glow");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        [ThreadStatic]
        private static MaterialPropertyBlock _sharedPropertyBlock;

        /// <summary>Returns true for ObjectMeshes/SettlementPropView (-Z native), false for ItemMeshes/Items_v3 (+Z native).</summary>
        public static bool ShouldFlipMinusZToPlusZ(string familyOrStream)
        {
            if (string.IsNullOrWhiteSpace(familyOrStream)) return true;
            string f = familyOrStream.Trim();
            return !(string.Equals(f, "Items", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(f, "Items_v3", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(f, "ItemMeshes", StringComparison.OrdinalIgnoreCase));
        }

        private static readonly HashSet<string> FireHearthKinds = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Forge", "Kiln", "Still", "Stove",
        };

        public static PropModularStream StreamForFamily(string familyName)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(familyName), "familyName must be non-empty");
            string f = familyName.Trim();
            if (f.Equals("Machine", StringComparison.OrdinalIgnoreCase)
                || f.Equals("Furniture", StringComparison.OrdinalIgnoreCase)
                || f.Equals("Lamp", StringComparison.OrdinalIgnoreCase))
                return PropModularStream.TrackA_Modular;
            if (f.Equals("Vessel", StringComparison.OrdinalIgnoreCase)
                || f.Equals("Items", StringComparison.OrdinalIgnoreCase))
                return PropModularStream.Parametric_Vessel;
            return PropModularStream.StaticPool_Grammar;
        }

        public static bool CanEmitGlow(string groupName, string functionName)
        {
            if (!string.IsNullOrWhiteSpace(groupName))
            {
                if (groupName.Equals("Light", StringComparison.OrdinalIgnoreCase)
                    || groupName.Equals("Lamp", StringComparison.OrdinalIgnoreCase)
                    || groupName.Equals("Device", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return !string.IsNullOrWhiteSpace(functionName) && FireHearthKinds.Contains(functionName.Trim());
        }

        public static float ComputeGlowFactor(string groupName, string functionName, float damage01)
        {
            Contract.Requires(math.isfinite(damage01), "damage01 must be finite");
            if (!CanEmitGlow(groupName, functionName))
                return 0f;
            return math.max(0f, 1f - 0.80f * math.saturate(damage01));
        }

        public static float ComputeSinkM(float propHeightM, bool isGroundedHeavy)
        {
            Contract.Requires(math.isfinite(propHeightM) && propHeightM >= 0f, "propHeightM must be non-negative");
            if (propHeightM < FlatPropHeightM)
                return FlatSinkM;
            return isGroundedHeavy ? GroundedSinkM : DefaultSinkM;
        }

        public static int EndSlotForFamily(string familyName)
        {
            if (string.IsNullOrWhiteSpace(familyName))
                return -1;
            string f = familyName.Trim();
            if (f.Equals("Lamp", StringComparison.OrdinalIgnoreCase)) return -1; // Never dropped
            if (f.Equals("Vessel", StringComparison.OrdinalIgnoreCase) || f.Equals("Soft", StringComparison.OrdinalIgnoreCase) || f.Equals("Figure", StringComparison.OrdinalIgnoreCase)) return 2;
            if (f.Equals("Document", StringComparison.OrdinalIgnoreCase) || f.Equals("Furniture", StringComparison.OrdinalIgnoreCase) || f.Equals("Hafted", StringComparison.OrdinalIgnoreCase)) return 3;
            if (f.Equals("Device", StringComparison.OrdinalIgnoreCase) || f.Equals("Machine", StringComparison.OrdinalIgnoreCase) || f.Equals("Vehicle", StringComparison.OrdinalIgnoreCase)) return 4;
            return -1;
        }

        public static bool TryAssembleProp(
            IAssetMeshProvider assetOverrides,
            string propKey,
            string groupName,
            string functionName,
            string regionHint,
            string eraHint,
            float propHeightM,
            float damage01,
            bool flipMinusZToPlusZ,
            in PropTintPalette palette,
            Transform parent,
            out GameObject root,
            out GameObject lod1Root)
        {
            root = null;
            lod1Root = null;
            if (assetOverrides == null || string.IsNullOrWhiteSpace(propKey) || parent == null)
                return false;

            if (!assetOverrides.TryResolve(AssetDomain.Settlements, propKey, regionHint, eraHint, 0, out var ov) || ov.prefab == null)
                return false;

            root = UnityEngine.Object.Instantiate(ov.prefab, parent, false);
            root.name = "ModularProp_" + propKey;
            StripColliders(root);
            float scale = (ov.naturalHeightM > 0.001f && propHeightM > 0.001f)
                ? propHeightM / ov.naturalHeightM
                : 1f;
            root.transform.localScale *= scale;
            float sink = ComputeSinkM(propHeightM, isGroundedHeavy: propHeightM >= 1.0f);
            root.transform.localPosition = new Vector3(0f, -ov.naturalMinY * scale - sink, 0f);
            if (flipMinusZToPlusZ)
                root.transform.localRotation = MinusZToPlusZCorrection;

            ApplyPaletteAndGlow(root, groupName, functionName, damage01, palette);

            if (assetOverrides.TryResolve(AssetDomain.Settlements, propKey, regionHint, eraHint, 1, out var ovLod1) && ovLod1.prefab != null)
            {
                lod1Root = UnityEngine.Object.Instantiate(ovLod1.prefab, parent, false);
                lod1Root.name = propKey + "_LOD1";
                StripColliders(lod1Root);
                lod1Root.transform.localScale = root.transform.localScale;
                lod1Root.transform.localPosition = root.transform.localPosition;
                lod1Root.transform.localRotation = root.transform.localRotation;
                lod1Root.SetActive(false);
                ApplyPaletteAndGlow(lod1Root, groupName, functionName, damage01, palette);
            }

            return true;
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

        public static void ApplyPaletteAndGlow(GameObject target, string groupName, string functionName, float damage01, in PropTintPalette palette)
        {
            if (target == null)
                return;

            float glowFactor = ComputeGlowFactor(groupName, functionName, damage01);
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
                    bool isGlowSub = i == 1 || matName.IndexOf("glow", StringComparison.OrdinalIgnoreCase) >= 0;

                    Color tint = isGlowSub ? palette.Glow : (matName.IndexOf("accent", StringComparison.OrdinalIgnoreCase) >= 0 ? palette.Accent : palette.Body);
                    Color orig = ReadBaseColor(mat);
                    Color effectiveTint = new Color(orig.r * tint.r, orig.g * tint.g, orig.b * tint.b, orig.a);
                    if (mat.HasProperty(BaseColorFactorId)) block.SetColor(BaseColorFactorId, effectiveTint);
                    if (mat.HasProperty(BaseColorId)) block.SetColor(BaseColorId, effectiveTint);
                    if (mat.HasProperty(LegacyColorId)) block.SetColor(LegacyColorId, effectiveTint);

                    float effective = isGlowSub ? (palette.GlowStrength * glowFactor) : 0f;
                    if (mat.HasProperty(GlowId)) block.SetFloat(GlowId, effective);
                    if (mat.HasProperty(EmissionColorId)) block.SetColor(EmissionColorId, effective > 0f ? palette.Glow * effective : Color.black);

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
