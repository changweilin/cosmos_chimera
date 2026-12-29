using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>Split-stream assembly track for dungeon entrance and planet wonder landmarks.</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum LandmarkModularTrack
    {
        /// <summary>Architectural wonders: watertight Base/Mid/Crown kitbash + era crown ornament + radial pylons.</summary>
        TrackA_ArchitecturalModular = 0,

        /// <summary>Organic or wreckage wonders: preserved hero core GLB + grounded radial attachment kit.</summary>
        TrackB_OrganicCorePlusAttachments = 1,
    }

    /// <summary>
    /// Split-stream + modular runtime assembler for <see cref="LandmarkView"/>.
    /// Supports both full split GLB modules under <c>Assets/_Project/Art/WorldProps/landmarks_modular/</c>
    /// and immediate hybrid assembly over existing hero GLBs under <c>Assets/_Project/Art/WorldProps/landmarks/</c>.
    /// </summary>
    /// <remarks>
    /// Pre: main thread (creates Unity GameObjects, meshes and materials).
    /// Post: deterministic for identical (overrideKey, spec, landmark, seed); zero colliders on visual children;
    ///       front +Z dungeon entrance corridor kept clear; all owned meshes/materials appended for caller disposal.
    /// Side effects: allocates child GameObjects under parent and optional accent meshes/materials.
    /// </remarks>
    public static class LandmarkModularKit
    {
        private const ulong RngSalt = 0x4C4D4B54UL;
        private const float PylonFootDepth = -0.6f;

        private static readonly int BaseColorFactorId = Shader.PropertyToID("baseColorFactor");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissiveFactorId = Shader.PropertyToID("emissiveFactor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly int GlowId = Shader.PropertyToID("_Glow");

        [ThreadStatic]
        private static MaterialPropertyBlock _sharedPropertyBlock;

        private readonly struct EraStyle
        {
            public readonly Color Stone;
            public readonly Color Metal;
            public readonly Color Accent;
            public readonly Color Glow;

            public EraStyle(Color stone, Color metal, Color accent, Color glow)
            {
                Stone = stone;
                Metal = metal;
                Accent = accent;
                Glow = glow;
            }
        }

        private readonly struct RegionStyle
        {
            public readonly Color Tint;
            public readonly Color Foliage;

            public RegionStyle(Color tint, Color foliage)
            {
                Tint = tint;
                Foliage = foliage;
            }
        }

        /// <summary>Returns the split-stream track for <paramref name="kind"/>.</summary>
        /// <remarks>Pre: kind defined. Post: TrackA for architectural, TrackB for organic/wreckage. Side effects: none.</remarks>
        public static LandmarkModularTrack TrackFor(LandmarkKind kind)
        {
            Contract.Requires(Enum.IsDefined(typeof(LandmarkKind), kind), "kind must be defined");
            return kind switch
            {
                LandmarkKind.Tower => LandmarkModularTrack.TrackA_ArchitecturalModular,
                LandmarkKind.Temple => LandmarkModularTrack.TrackA_ArchitecturalModular,
                LandmarkKind.SpaceElevator => LandmarkModularTrack.TrackA_ArchitecturalModular,
                LandmarkKind.SpaceStation => LandmarkModularTrack.TrackA_ArchitecturalModular,
                LandmarkKind.MineShaft => LandmarkModularTrack.TrackA_ArchitecturalModular,
                LandmarkKind.DungeonGate => LandmarkModularTrack.TrackA_ArchitecturalModular,
                LandmarkKind.ComputeCenter => LandmarkModularTrack.TrackA_ArchitecturalModular,
                LandmarkKind.IceCastle => LandmarkModularTrack.TrackA_ArchitecturalModular,
                LandmarkKind.GiantTree => LandmarkModularTrack.TrackB_OrganicCorePlusAttachments,
                LandmarkKind.Labyrinth => LandmarkModularTrack.TrackB_OrganicCorePlusAttachments,
                LandmarkKind.SkyIsland => LandmarkModularTrack.TrackB_OrganicCorePlusAttachments,
                LandmarkKind.Crater => LandmarkModularTrack.TrackB_OrganicCorePlusAttachments,
                LandmarkKind.TrenchMouth => LandmarkModularTrack.TrackB_OrganicCorePlusAttachments,
                _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unhandled LandmarkKind"),
            };
        }

        /// <summary>Returns true if angle <paramref name="angleRad"/> lies inside the reserved front +Z entrance corridor.</summary>
        /// <remarks>Pre: angleRad finite. Post: pure corridor guard for radial pylons and attachments. Side effects: none.</remarks>
        public static bool IsInEntranceCorridor(float angleRad, bool isTrackA)
        {
            Contract.Requires(math.isfinite(angleRad), "angleRad must be finite");
            float sinA = math.sin(angleRad);
            float absCosA = math.abs(math.cos(angleRad));
            return isTrackA
                ? sinA > 0.82f && absCosA < 0.52f
                : sinA > 0.80f && absCosA < 0.55f;
        }

        /// <summary>
        /// Attempts to build a split-stream modular landmark visual under <paramref name="parent"/>.
        /// Returns false if <paramref name="assetOverrides"/> is null or neither split modules nor a hero override GLB
        /// are registered for <paramref name="overrideKey"/>.
        /// </summary>
        /// <remarks>
        /// Pre: assetOverrides may be null (returns false); parent, detailList, ownedMeshes and ownedMaterials non-null;
        ///      bodyHeightM finite and &gt; 0; altitudeM and highAltitudeShadowCullM finite.
        /// Post: returns true iff a visual hierarchy was assembled; all detail renderers added to detailList;
        ///       crownRoot receives the Track A EraCrown GameObject (parented directly to parent, excluded from detailList)
        ///       so callers keep it visible at far LOD and drive survey feedback, or null otherwise;
        ///       midLodRoot receives an inactive LOD1 hierarchy (parented directly to parent, shadows disabled,
        ///       excluded from detailList) when lodLevel = 1 overrides exist, or null otherwise;
        ///       zero colliders remain on visual children.
        /// Side effects: instantiates prefabs and procedural accent meshes under parent.
        /// </remarks>
        public static bool TryAssemble(
            IAssetMeshProvider assetOverrides,
            string overrideKey,
            in LandmarkSpec spec,
            bool isSolid,
            float altitudeM,
            ulong landmarkSeed,
            float bodyHeightM,
            float highAltitudeShadowCullM,
            Shader shader,
            Shader sceneryShader,
            Transform parent,
            List<Renderer> detailList,
            List<Mesh> ownedMeshes,
            List<Material> ownedMaterials,
            out GameObject crownRoot,
            out GameObject midLodRoot,
            WorldEra? worldEra = null)
        {
            crownRoot = null;
            midLodRoot = null;
            Contract.Requires(parent != null, "parent must be non-null");
            Contract.Requires(detailList != null && ownedMeshes != null && ownedMaterials != null, "output lists required");
            Contract.Requires(math.isfinite(bodyHeightM) && bodyHeightM > 0f, "bodyHeightM must be finite and > 0");
            Contract.Requires(math.isfinite(altitudeM), "altitudeM must be finite");
            Contract.Requires(math.isfinite(highAltitudeShadowCullM), "highAltitudeShadowCullM must be finite");

            if (assetOverrides == null || string.IsNullOrEmpty(overrideKey))
            {
                return false;
            }

            string regionStr = spec.Region.ToString();
            string eraStr = spec.Era.ToString();
            ulong stream = ((ulong)spec.Kind << 16) | ((ulong)spec.Era << 8) | (ulong)spec.Region;
            var rng = new Pcg32(landmarkSeed ^ RngSalt, stream);
            LandmarkModularTrack track = TrackFor(spec.Kind);
            EraStyle eraStyle = EraStyleFor(spec.Era);
            RegionStyle regionStyle = RegionStyleFor(spec.Region);
            bool cullShadows = !isSolid && altitudeM >= highAltitudeShadowCullM;
            MaterialPropertyBlock mpb = _sharedPropertyBlock ?? (_sharedPropertyBlock = new MaterialPropertyBlock());
            mpb.Clear();

            if (track == LandmarkModularTrack.TrackA_ArchitecturalModular)
            {
                return TryAssembleTrackA(assetOverrides, overrideKey, regionStr, eraStr, worldEra, spec, isSolid, ref rng,
                    bodyHeightM, eraStyle, regionStyle, cullShadows, shader, sceneryShader, parent,
                    detailList, ownedMeshes, ownedMaterials, mpb, out crownRoot, out midLodRoot);
            }

            return TryAssembleTrackB(assetOverrides, overrideKey, regionStr, eraStr, spec, isSolid, ref rng,
                bodyHeightM, eraStyle, regionStyle, cullShadows, shader, sceneryShader, parent,
                detailList, ownedMeshes, ownedMaterials, mpb, out midLodRoot);
        }

        private static bool TryAssembleTrackA(
            IAssetMeshProvider assetOverrides,
            string overrideKey,
            string regionStr,
            string eraStr,
            WorldEra? worldEra,
            in LandmarkSpec spec,
            bool isSolid,
            ref Pcg32 rng,
            float bodyHeightM,
            in EraStyle eraStyle,
            in RegionStyle regionStyle,
            bool cullShadows,
            Shader shader,
            Shader sceneryShader,
            Transform parent,
            List<Renderer> detailList,
            List<Mesh> ownedMeshes,
            List<Material> ownedMaterials,
            MaterialPropertyBlock mpb,
            out GameObject crownRoot,
            out GameObject midLodRoot)
        {
            crownRoot = null;
            midLodRoot = null;
            AssetOverrideEntry ovBase = default;
            AssetOverrideEntry ovMid = default;
            AssetOverrideEntry ovCrown = default;

            bool hasSplit =
                assetOverrides.TryResolve(AssetDomain.Landmarks, overrideKey + "_Base", regionStr, eraStr, 0, out ovBase) &&
                ovBase.prefab != null &&
                assetOverrides.TryResolve(AssetDomain.Landmarks, overrideKey + "_Mid", regionStr, eraStr, 0, out ovMid) &&
                ovMid.prefab != null &&
                assetOverrides.TryResolve(AssetDomain.Landmarks, overrideKey + "_Crown", regionStr, eraStr, 0, out ovCrown) &&
                ovCrown.prefab != null;

            AssetOverrideEntry ovHero = default;
            if (!hasSplit &&
                (!assetOverrides.TryResolve(AssetDomain.Landmarks, overrideKey, regionStr, eraStr, 0, out ovHero) ||
                 ovHero.prefab == null))
            {
                return false;
            }

            float xzScale = 0.94f + 0.12f * rng.NextFloat();
            float midScaleY = 0.92f + 0.18f * rng.NextFloat();
            float crownRotDeg = rng.NextUInt(4) * 90f;
            int pylonCount = rng.NextUInt(3) switch { 0 => 4, 1 => 6, _ => 8 };
            // Divide before scaling X/Z so the assembled silhouette never protrudes past the CapsuleCollider footprint.
            float maxUnscaledR = spec.FootprintRadiusM > 0f ? spec.FootprintRadiusM / xzScale : 0f;

            var modelRoot = new GameObject("Model");
            modelRoot.transform.SetParent(parent, false);
            float actualTopY;

            if (hasSplit)
            {
                // Connected-component exports share a common (0,0,0) origin with overlapping Y bounds (e.g. Base/Mid/Crown).
                bool isSharedOrigin = ovMid.naturalMinY > 0.05f && ovCrown.naturalMinY > ovMid.naturalMinY;
                float baseTargetH = 0f;
                float midTargetH = 0f;
                float crownTargetH = 0f;

                if (isSharedOrigin)
                {
                    actualTopY = AssembleSharedOriginSplit(ovBase, ovMid, ovCrown, modelRoot.transform,
                        bodyHeightM, maxUnscaledR, xzScale, midScaleY, crownRotDeg);
                }
                else
                {
                    float fullNaturalH = math.max(0.01f, ovBase.naturalHeightM + ovMid.naturalHeightM + ovCrown.naturalHeightM);
                    baseTargetH = math.max(0.5f, bodyHeightM * (ovBase.naturalHeightM / fullNaturalH));
                    midTargetH = math.max(0.5f, bodyHeightM * (ovMid.naturalHeightM / fullNaturalH) * midScaleY);
                    crownTargetH = math.max(0.5f, bodyHeightM * (ovCrown.naturalHeightM / fullNaturalH));

                    float cursorY = 0f;
                    cursorY = StackSplitPart(ovBase, modelRoot.transform, "Part_Base", baseTargetH, maxUnscaledR, xzScale, 0f, cursorY);
                    cursorY = StackSplitPart(ovMid, modelRoot.transform, "Part_Mid", midTargetH, maxUnscaledR, xzScale, 0f, cursorY);
                    cursorY = StackSplitPart(ovCrown, modelRoot.transform, "Part_Crown", crownTargetH, maxUnscaledR, xzScale, crownRotDeg, cursorY);
                    actualTopY = cursorY;
                }

                AssetOverrideEntry ovBaseLod1 = default;
                AssetOverrideEntry ovMidLod1 = default;
                AssetOverrideEntry ovCrownLod1 = default;
                bool hasSplitLod1 =
                    assetOverrides.TryResolve(AssetDomain.Landmarks, overrideKey + "_Base", regionStr, eraStr, 1, out ovBaseLod1) &&
                    ovBaseLod1.prefab != null &&
                    assetOverrides.TryResolve(AssetDomain.Landmarks, overrideKey + "_Mid", regionStr, eraStr, 1, out ovMidLod1) &&
                    ovMidLod1.prefab != null &&
                    assetOverrides.TryResolve(AssetDomain.Landmarks, overrideKey + "_Crown", regionStr, eraStr, 1, out ovCrownLod1) &&
                    ovCrownLod1.prefab != null;
                if (hasSplitLod1)
                {
                    var midRoot = new GameObject("MidLod");
                    midRoot.transform.SetParent(parent, false);
                    if (isSharedOrigin)
                    {
                        AssembleSharedOriginSplit(ovBaseLod1, ovMidLod1, ovCrownLod1, midRoot.transform,
                            bodyHeightM, maxUnscaledR, xzScale, midScaleY, crownRotDeg);
                    }
                    else
                    {
                        float lod1Y = 0f;
                        lod1Y = StackSplitPart(ovBaseLod1, midRoot.transform, "Part_Base", baseTargetH, maxUnscaledR, xzScale, 0f, lod1Y);
                        lod1Y = StackSplitPart(ovMidLod1, midRoot.transform, "Part_Mid", midTargetH, maxUnscaledR, xzScale, 0f, lod1Y);
                        StackSplitPart(ovCrownLod1, midRoot.transform, "Part_Crown", crownTargetH, maxUnscaledR, xzScale, crownRotDeg, lod1Y);
                    }

                    ApplyPaletteTint(midRoot, eraStyle, regionStyle, 0.42f, mpb);
                    DisableShadowCasting(midRoot);
                    midRoot.SetActive(false);
                    midLodRoot = midRoot;
                }
                else if (assetOverrides.TryResolve(AssetDomain.Landmarks, overrideKey, regionStr, eraStr, 1, out AssetOverrideEntry ovHeroLod1) &&
                         ovHeroLod1.prefab != null)
                {
                    // Reuse existing single-mesh _lod1.glb in Mid band when split modules have no dedicated LOD1.
                    var midRoot = new GameObject("MidLod");
                    midRoot.transform.SetParent(parent, false);
                    GameObject goHeroLod1 = AssetOverrideTable.InstantiateVisual(ovHeroLod1, midRoot.transform, "Hero_Core",
                        math.max(0.5f, actualTopY), maxUnscaledR);
                    Vector3 scaledLod1 = Vector3.Scale(goHeroLod1.transform.localScale, new Vector3(xzScale, 1f, xzScale));
                    goHeroLod1.transform.localScale = scaledLod1;
                    goHeroLod1.transform.localPosition = new Vector3(0f, -ovHeroLod1.naturalMinY * scaledLod1.y, 0f);
                    ApplyPaletteTint(midRoot, eraStyle, regionStyle, 0.42f, mpb);
                    DisableShadowCasting(midRoot);
                    midRoot.SetActive(false);
                    midLodRoot = midRoot;
                }
            }
            else
            {
                GameObject goHero = AssetOverrideTable.InstantiateVisual(ovHero, modelRoot.transform, "Hero_Core",
                    bodyHeightM, maxUnscaledR);
                float yMul = 0.94f + 0.14f * rng.NextFloat();
                Vector3 scaled = Vector3.Scale(goHero.transform.localScale, new Vector3(xzScale, yMul, xzScale));
                goHero.transform.localScale = scaled;
                goHero.transform.localPosition = new Vector3(0f, -ovHero.naturalMinY * scaled.y, 0f);
                actualTopY = (ovHero.naturalHeightM > 0.001f ? ovHero.naturalHeightM : bodyHeightM) * scaled.y;

                if (assetOverrides.TryResolve(AssetDomain.Landmarks, overrideKey, regionStr, eraStr, 1, out AssetOverrideEntry ovHeroLod1) &&
                    ovHeroLod1.prefab != null)
                {
                    var midRoot = new GameObject("MidLod");
                    midRoot.transform.SetParent(parent, false);
                    GameObject goHeroLod1 = AssetOverrideTable.InstantiateVisual(ovHeroLod1, midRoot.transform, "Hero_Core",
                        bodyHeightM, maxUnscaledR);
                    Vector3 scaledLod1 = Vector3.Scale(goHeroLod1.transform.localScale, new Vector3(xzScale, yMul, xzScale));
                    goHeroLod1.transform.localScale = scaledLod1;
                    goHeroLod1.transform.localPosition = new Vector3(0f, -ovHeroLod1.naturalMinY * scaledLod1.y, 0f);
                    ApplyPaletteTint(midRoot, eraStyle, regionStyle, 0.42f, mpb);
                    DisableShadowCasting(midRoot);
                    midRoot.SetActive(false);
                    midLodRoot = midRoot;
                }
            }

            ApplyPaletteTint(modelRoot, eraStyle, regionStyle, 0.42f, mpb);

            // Parent EraCrown directly to landmark root so Far LOD keeps it visible and SetSurveyed can scale it.
            uint ornamentPickHash = rng.NextUInt();
            AssetOverrideEntry ovOrn = default;
            bool hasOrn = worldEra.HasValue &&
                          assetOverrides.TryResolveVariant(AssetDomain.Landmarks, "EraOrnament",
                              AssetOverrideTable.AnyHint, worldEra.Value.ToString(), 0, ornamentPickHash, out ovOrn) &&
                          ovOrn.prefab != null;
            if (!hasOrn)
            {
                hasOrn = assetOverrides.TryResolveVariant(AssetDomain.Landmarks, "EraOrnament",
                             AssetOverrideTable.AnyHint, eraStr, 0, ornamentPickHash, out ovOrn) &&
                         ovOrn.prefab != null;
            }

            if (hasOrn)
            {
                float ornH = math.clamp(spec.FootprintRadiusM * 0.42f, 1.4f, 4.0f);
                GameObject orn = AssetOverrideTable.InstantiateVisual(ovOrn, parent, "EraCrown", ornH, 0f);
                orn.transform.localPosition = new Vector3(0f, actualTopY * 0.96f + orn.transform.localPosition.y, 0f);
                ApplyPaletteTint(orn, eraStyle, regionStyle, 0.35f, mpb);
                if (cullShadows)
                {
                    DisableShadowCasting(orn);
                }

                crownRoot = orn;
            }
            else
            {
                crownRoot = AttachProceduralEraCrown(parent, actualTopY * 0.96f,
                    math.clamp(spec.FootprintRadiusM * 0.24f, 0.8f, 2.2f), eraStyle, shader, sceneryShader,
                    ownedMeshes, ownedMaterials);
            }

            // Radial perimeter pylons (front +Z corridor always clear, contained inside FootprintRadiusM).
            if (isSolid && spec.FootprintRadiusM >= 2.5f)
            {
                float pylonH = math.clamp(bodyHeightM * 0.18f, 1.8f, 3.6f);
                float pylonXZ = pylonH * 0.24f;
                float pylonHalfDiag = pylonXZ * 0.71f;
                float pylonRadius = math.max(0f, spec.FootprintRadiusM - pylonHalfDiag);
                if (pylonRadius >= 1.5f)
                {
                    AttachRadialPylons(modelRoot.transform, pylonCount, pylonRadius, pylonXZ, pylonH, eraStyle,
                        shader, sceneryShader, ownedMeshes, ownedMaterials);
                }
            }

            CollectRenderers(modelRoot, cullShadows, detailList);
            return true;
        }

        private static float AssembleSharedOriginSplit(
            in AssetOverrideEntry ovBase,
            in AssetOverrideEntry ovMid,
            in AssetOverrideEntry ovCrown,
            Transform parent,
            float bodyHeightM,
            float maxUnscaledR,
            float xzScale,
            float midScaleY,
            float crownRotDeg)
        {
            float baseMaxY = ovBase.naturalMinY + ovBase.naturalHeightM;
            float midMaxY = ovMid.naturalMinY + ovMid.naturalHeightM;
            float crownMaxY = ovCrown.naturalMinY + ovCrown.naturalHeightM;
            float combinedMinY = math.min(ovBase.naturalMinY, math.min(ovMid.naturalMinY, ovCrown.naturalMinY));
            float combinedMaxY = math.max(baseMaxY, math.max(midMaxY, crownMaxY));
            float combinedH = math.max(0.01f, combinedMaxY - combinedMinY);
            float combinedR = math.max(ovBase.naturalRadiusM, math.max(ovMid.naturalRadiusM, ovCrown.naturalRadiusM));

            float baseScale = bodyHeightM / combinedH;
            if (maxUnscaledR > 0f && combinedR > 0.001f)
            {
                float maxScaleByRadius = maxUnscaledR / combinedR;
                if (baseScale > maxScaleByRadius)
                {
                    baseScale = maxScaleByRadius;
                }
            }

            float dyCrown = ovMid.naturalHeightM * (midScaleY - 1f) * baseScale;
            float groundOffsetY = -combinedMinY * baseScale;

            GameObject goBase = AssetOverrideTable.InstantiateVisual(ovBase, parent, "Part_Base", 1f, 0f);
            goBase.transform.localScale = new Vector3(baseScale * xzScale, baseScale, baseScale * xzScale);
            goBase.transform.localPosition = new Vector3(0f, groundOffsetY, 0f);

            GameObject goMid = AssetOverrideTable.InstantiateVisual(ovMid, parent, "Part_Mid", 1f, 0f);
            goMid.transform.localScale = new Vector3(baseScale * xzScale, baseScale * midScaleY, baseScale * xzScale);
            // Keep Mid's bottom anchored at its authored overlap height inside Base as midScaleY varies.
            goMid.transform.localPosition = new Vector3(0f, baseScale * (ovMid.naturalMinY * (1f - midScaleY) - combinedMinY), 0f);

            GameObject goCrown = AssetOverrideTable.InstantiateVisual(ovCrown, parent, "Part_Crown", 1f, 0f);
            goCrown.transform.localScale = new Vector3(baseScale * xzScale, baseScale, baseScale * xzScale);
            goCrown.transform.localPosition = new Vector3(0f, groundOffsetY + dyCrown, 0f);
            if (crownRotDeg != 0f)
            {
                goCrown.transform.localRotation = Quaternion.Euler(0f, crownRotDeg, 0f);
            }

            return (combinedMaxY - combinedMinY) * baseScale + dyCrown;
        }

        private static float StackSplitPart(
            in AssetOverrideEntry entry,
            Transform parent,
            string name,
            float targetHeightM,
            float maxUnscaledR,
            float xzScale,
            float rotYDeg,
            float cursorY)
        {
            GameObject go = AssetOverrideTable.InstantiateVisual(entry, parent, name, targetHeightM, maxUnscaledR);
            Vector3 scale = go.transform.localScale;
            go.transform.localScale = new Vector3(scale.x * xzScale, scale.y, scale.z * xzScale);
            // Preserve InstantiateVisual's (-naturalMinY * scale.y) grounding offset so seams meet exactly.
            go.transform.localPosition = new Vector3(0f, cursorY + go.transform.localPosition.y, 0f);
            if (rotYDeg != 0f)
            {
                go.transform.localRotation = Quaternion.Euler(0f, rotYDeg, 0f);
            }

            float actualH = entry.naturalHeightM > 0.001f ? entry.naturalHeightM * scale.y : targetHeightM;
            return cursorY + actualH;
        }

        private static bool TryAssembleTrackB(
            IAssetMeshProvider assetOverrides,
            string overrideKey,
            string regionStr,
            string eraStr,
            in LandmarkSpec spec,
            bool isSolid,
            ref Pcg32 rng,
            float bodyHeightM,
            in EraStyle eraStyle,
            in RegionStyle regionStyle,
            bool cullShadows,
            Shader shader,
            Shader sceneryShader,
            Transform parent,
            List<Renderer> detailList,
            List<Mesh> ownedMeshes,
            List<Material> ownedMaterials,
            MaterialPropertyBlock mpb,
            out GameObject midLodRoot)
        {
            midLodRoot = null;
            AssetOverrideEntry ovCore = default;
            bool usedCoreKey = assetOverrides.TryResolve(AssetDomain.Landmarks, overrideKey + "_Core", regionStr, eraStr, 0, out ovCore) &&
                               ovCore.prefab != null;
            if (!usedCoreKey &&
                (!assetOverrides.TryResolve(AssetDomain.Landmarks, overrideKey, regionStr, eraStr, 0, out ovCore) ||
                 ovCore.prefab == null))
            {
                return false;
            }

            var modelRoot = new GameObject("Model");
            modelRoot.transform.SetParent(parent, false);

            // Preserve handcrafted organic/wreckage core silhouette 100% intact.
            AssetOverrideTable.InstantiateVisual(ovCore, modelRoot.transform, "Hero_Core", bodyHeightM, spec.FootprintRadiusM);
            ApplyPaletteTint(modelRoot, eraStyle, regionStyle, 0.38f, mpb);

            string lod1Key = usedCoreKey ? overrideKey + "_Core" : overrideKey;
            AssetOverrideEntry ovCoreLod1 = default;
            bool hasLod1 = assetOverrides.TryResolve(AssetDomain.Landmarks, lod1Key, regionStr, eraStr, 1, out ovCoreLod1) &&
                           ovCoreLod1.prefab != null;
            if (!hasLod1 && usedCoreKey)
            {
                hasLod1 = assetOverrides.TryResolve(AssetDomain.Landmarks, overrideKey, regionStr, eraStr, 1, out ovCoreLod1) &&
                          ovCoreLod1.prefab != null;
            }

            if (hasLod1)
            {
                var midRoot = new GameObject("MidLod");
                midRoot.transform.SetParent(parent, false);
                AssetOverrideTable.InstantiateVisual(ovCoreLod1, midRoot.transform, "Hero_Core", bodyHeightM, spec.FootprintRadiusM);
                ApplyPaletteTint(midRoot, eraStyle, regionStyle, 0.38f, mpb);
                DisableShadowCasting(midRoot);
                midRoot.SetActive(false);
                midLodRoot = midRoot;
            }

            // Radial grounded attachments around perimeter (front +Z entrance corridor kept clear, contained inside FootprintRadiusM).
            var attEntries = new List<AssetOverrideEntry>(3);
            for (int a = 0; a < 3; a++)
            {
                if (assetOverrides.TryResolve(AssetDomain.Landmarks, $"{overrideKey}_Att{a}", AssetOverrideTable.AnyHint,
                        AssetOverrideTable.AnyHint, 0, out AssetOverrideEntry ovAtt) && ovAtt.prefab != null)
                {
                    attEntries.Add(ovAtt);
                }
            }

            const int slots = 6;
            float attMaxR = math.max(0.5f, spec.FootprintRadiusM * 0.22f);
            float ringR = math.max(0f, spec.FootprintRadiusM - attMaxR);
            float attTargetH = math.clamp(bodyHeightM * 0.22f, 2.0f, 4.2f);
            if (isSolid && spec.FootprintRadiusM >= 2.5f && ringR >= 1.5f)
            {
                Material sharedAccentMat = null;
                Mesh sharedAccentMesh = null;
                if (attEntries.Count == 0)
                {
                    sharedAccentMat = CreateAccentMaterial(eraStyle.Accent, 0.25f, shader, sceneryShader, ownedMaterials);
                    if (sharedAccentMat != null)
                    {
                        sharedAccentMesh = BuildPylonMesh("Modular_TrackBAccent");
                        ownedMeshes.Add(sharedAccentMesh);
                    }
                }

                for (int k = 0; k < slots; k++)
                {
                    float ang = (2f * math.PI * k / slots) + 0.35f;
                    if (IsInEntranceCorridor(ang, false))
                    {
                        continue;
                    }

                    float sc = 0.88f + 0.28f * rng.NextFloat();
                    Vector3 pos = new Vector3(ringR * math.cos(ang), 0f, ringR * math.sin(ang));
                    Quaternion rot = Quaternion.Euler(0f, (-ang + math.PI * 0.5f) * Mathf.Rad2Deg, 0f);

                    if (attEntries.Count > 0)
                    {
                        int pick = (int)rng.NextUInt((uint)attEntries.Count);
                        GameObject attGo = AssetOverrideTable.InstantiateVisual(attEntries[pick], modelRoot.transform,
                            $"Att_{k}", attTargetH * sc, attMaxR);
                        attGo.transform.localPosition = new Vector3(pos.x, attGo.transform.localPosition.y, pos.z);
                        attGo.transform.localRotation = rot;
                        ApplyPaletteTint(attGo, eraStyle, regionStyle, 0.32f, mpb);
                    }
                    else if (sharedAccentMat != null && sharedAccentMesh != null)
                    {
                        float h = attTargetH * sc;
                        float xz = math.min(h * 0.28f, attMaxR * 1.4f);
                        AttachProceduralAccent(modelRoot.transform, $"Att_{k}", pos, rot, xz, h,
                            sharedAccentMesh, sharedAccentMat);
                    }
                }
            }

            CollectRenderers(modelRoot, cullShadows, detailList);
            return true;
        }

        private static void ApplyPaletteTint(
            GameObject target,
            in EraStyle era,
            in RegionStyle region,
            float strength,
            MaterialPropertyBlock block)
        {
            Renderer[] renderers = target.GetComponentsInChildren<Renderer>(true);
            for (int r = 0; r < renderers.Length; r++)
            {
                Renderer rend = renderers[r];
                Material[] mats = rend.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    Material mat = mats[i];
                    if (mat == null)
                    {
                        continue;
                    }

                    string n = mat.name.ToLowerInvariant();
                    Color orig = ReadBaseColor(mat);
                    bool isGlow = n.Contains("glow") || n.Contains("flame") || n.Contains("emissive") ||
                                  n.Contains("lens") || n.Contains("ember");

                    Color tinted;
                    if (isGlow)
                    {
                        tinted = Color.Lerp(orig, era.Glow, strength * 0.85f);
                    }
                    else if (n.Contains("foliage") || n.Contains("moss") || n.Contains("leaf") || n.Contains("coral"))
                    {
                        tinted = Color.Lerp(orig, region.Foliage, strength * 0.85f);
                    }
                    else if (n.Contains("banner") || n.Contains("sail") || n.Contains("ribbon") || n.Contains("royal") ||
                             n.Contains("turquoise"))
                    {
                        tinted = Color.Lerp(orig, era.Accent, strength * 0.80f);
                    }
                    else if (n.Contains("bronze") || n.Contains("brass") || n.Contains("gold") || n.Contains("steel") ||
                             n.Contains("silver") || n.Contains("copper") || n.Contains("iron"))
                    {
                        tinted = Color.Lerp(orig, era.Metal, strength * 0.60f);
                    }
                    else
                    {
                        Color stoneTarget = new Color(
                            math.saturate(era.Stone.r * region.Tint.r),
                            math.saturate(era.Stone.g * region.Tint.g),
                            math.saturate(era.Stone.b * region.Tint.b), 1f);
                        tinted = Color.Lerp(orig, stoneTarget, strength * 0.45f);
                    }

                    tinted.a = orig.a;
                    rend.GetPropertyBlock(block, i);
                    WriteBaseColor(mat, block, tinted);
                    if (n.Contains("glow") || n.Contains("flame") || n.Contains("emissive"))
                    {
                        WriteEmissiveColor(mat, block, era.Glow);
                    }

                    rend.SetPropertyBlock(block, i);
                }
            }
        }

        private static Color ReadBaseColor(Material mat)
        {
            if (mat.HasProperty(BaseColorFactorId))
            {
                return mat.GetColor(BaseColorFactorId);
            }

            if (mat.HasProperty(BaseColorId))
            {
                return mat.GetColor(BaseColorId);
            }

            if (mat.HasProperty(ColorId))
            {
                return mat.GetColor(ColorId);
            }

            return Color.white;
        }

        private static void WriteBaseColor(Material mat, MaterialPropertyBlock block, Color color)
        {
            if (mat.HasProperty(BaseColorFactorId))
            {
                block.SetColor(BaseColorFactorId, color);
            }

            if (mat.HasProperty(BaseColorId))
            {
                block.SetColor(BaseColorId, color);
            }

            if (mat.HasProperty(ColorId))
            {
                block.SetColor(ColorId, color);
            }
        }

        private static void WriteEmissiveColor(Material mat, MaterialPropertyBlock block, Color color)
        {
            if (mat.HasProperty(EmissiveFactorId))
            {
                block.SetColor(EmissiveFactorId, color);
            }

            if (mat.HasProperty(EmissionColorId))
            {
                block.SetColor(EmissionColorId, color);
            }

            if (mat.HasProperty(GlowId))
            {
                float lum = Mathf.Clamp(0.2126f * color.r + 0.7152f * color.g + 0.0722f * color.b, 0.25f, 2f);
                block.SetFloat(GlowId, lum);
            }
        }

        private static GameObject AttachProceduralEraCrown(Transform parent, float yPos, float scale, in EraStyle era,
            Shader shader, Shader sceneryShader, List<Mesh> ownedMeshes, List<Material> ownedMaterials)
        {
            Material mat = CreateAccentMaterial(era.Glow, 1.25f, shader, sceneryShader, ownedMaterials);
            if (mat == null) return null;
            Mesh mesh = BuildDiamondMesh("Modular_EraCrown");
            ownedMeshes.Add(mesh);

            var go = new GameObject("EraCrown");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, yPos, 0f);
            go.transform.localScale = new Vector3(scale, scale * 1.45f, scale);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            ConfigureAccentRenderer(mr);
            return go;
        }

        private static void AttachRadialPylons(Transform parent, int count, float radius, float xzSize, float height,
            in EraStyle era, Shader shader, Shader sceneryShader, List<Mesh> ownedMeshes, List<Material> ownedMaterials)
        {
            Material mat = CreateAccentMaterial(era.Metal, 0.15f, shader, sceneryShader, ownedMaterials);
            if (mat == null) return;
            Mesh mesh = BuildPylonMesh("Modular_Pylon");
            ownedMeshes.Add(mesh);

            for (int k = 0; k < count; k++)
            {
                float ang = (2f * math.PI * k / count) + (math.PI / count);
                if (IsInEntranceCorridor(ang, true))
                {
                    continue;
                }

                var go = new GameObject($"Pylon_{k}");
                go.transform.SetParent(parent, false);
                go.transform.localPosition = new Vector3(radius * math.cos(ang), 0f, radius * math.sin(ang));
                go.transform.localRotation = Quaternion.Euler(0f, -ang * Mathf.Rad2Deg, 0f);
                go.transform.localScale = new Vector3(xzSize, height, xzSize);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                MeshRenderer mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                ConfigureAccentRenderer(mr);
            }
        }

        private static void AttachProceduralAccent(Transform parent, string name, Vector3 pos, Quaternion rot,
            float xzSize, float height, Mesh sharedMesh, Material sharedMat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = new Vector3(xzSize, height, xzSize);
            go.AddComponent<MeshFilter>().sharedMesh = sharedMesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = sharedMat;
            ConfigureAccentRenderer(mr);
        }

        private static Material CreateAccentMaterial(Color color, float glowStrength, Shader shader, Shader sceneryShader,
            List<Material> ownedMaterials)
        {
            Material mat = sceneryShader != null
                ? PlanetLook.SceneryMaterial(sceneryShader, color, Color.white, 0f, 0f, 0f, glowStrength)
                : (shader != null ? PlanetLook.CreatureMaterial(shader, color, 0.03f) : null);
            if (mat != null)
            {
                mat.enableInstancing = true;
                ownedMaterials.Add(mat);
            }

            return mat;
        }

        private static void ConfigureAccentRenderer(MeshRenderer mr)
        {
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = LightProbeUsage.Off;
            mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            mr.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        }

        private static void DisableShadowCasting(GameObject root)
        {
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                renderers[i].shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        private static void CollectRenderers(GameObject root, bool cullShadows, List<Renderer> detailList)
        {
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (cullShadows)
                {
                    r.shadowCastingMode = ShadowCastingMode.Off;
                }

                detailList.Add(r);
            }
        }

        private static Mesh BuildDiamondMesh(string name)
        {
            Vector3 bottom = new Vector3(0f, 0f, 0f);
            Vector3 top = new Vector3(0f, 1.0f, 0f);
            Vector3[] ring =
            {
                new Vector3(0.5f, 0.45f, 0f),
                new Vector3(0f, 0.45f, 0.5f),
                new Vector3(-0.5f, 0.45f, 0f),
                new Vector3(0f, 0.45f, -0.5f),
            };
            Vector3 center = new Vector3(0f, 0.45f, 0f);

            Color cLow = new Color(0.84f, 0.80f, 0.78f, 1f);
            Color cMid = new Color(0.96f, 0.94f, 0.92f, 1f);
            Color cTop = Color.white;

            var verts = new List<Vector3>(24);
            var norms = new List<Vector3>(24);
            var cols = new List<Color>(24);
            var tris = new List<int>(24);

            for (int i = 0; i < 4; i++)
            {
                Vector3 a = ring[i];
                Vector3 b = ring[(i + 1) & 3];
                AddFlatTri(verts, norms, cols, tris, bottom, a, b, cLow, cMid, cMid, center);
                AddFlatTri(verts, norms, cols, tris, top, b, a, cTop, cMid, cMid, center);
            }

            return FinalizeFlatMesh(name, verts, norms, cols, tris);
        }

        private static Mesh BuildPylonMesh(string name)
        {
            // Underground footing skirt (y = PylonFootDepth..0) prevents floating edges on spherical slopes.
            Vector3[] foot =
            {
                new Vector3(-0.5f, PylonFootDepth, -0.5f),
                new Vector3(0.5f, PylonFootDepth, -0.5f),
                new Vector3(0.5f, PylonFootDepth, 0.5f),
                new Vector3(-0.5f, PylonFootDepth, 0.5f),
            };
            Vector3[] baseRing =
            {
                new Vector3(-0.5f, 0f, -0.5f),
                new Vector3(0.5f, 0f, -0.5f),
                new Vector3(0.5f, 0f, 0.5f),
                new Vector3(-0.5f, 0f, 0.5f),
            };
            Vector3[] topRing =
            {
                new Vector3(-0.28f, 0.78f, -0.28f),
                new Vector3(0.28f, 0.78f, -0.28f),
                new Vector3(0.28f, 0.78f, 0.28f),
                new Vector3(-0.28f, 0.78f, 0.28f),
            };
            Vector3 apex = new Vector3(0f, 1.0f, 0f);
            Vector3 center = new Vector3(0f, 0.2f, 0f);

            Color cFoot = new Color(0.62f, 0.62f, 0.68f, 1f);
            Color cBase = new Color(0.76f, 0.76f, 0.80f, 1f);
            Color cTop = new Color(0.94f, 0.94f, 0.96f, 1f);
            Color cApex = Color.white;

            var verts = new List<Vector3>(44);
            var norms = new List<Vector3>(44);
            var cols = new List<Color>(44);
            var tris = new List<int>(60);

            for (int i = 0; i < 4; i++)
            {
                int next = (i + 1) & 3;
                AddFlatQuad(verts, norms, cols, tris, foot[i], baseRing[i], baseRing[next], foot[next],
                    cFoot, cBase, cBase, cFoot, center);
                AddFlatQuad(verts, norms, cols, tris, baseRing[i], topRing[i], topRing[next], baseRing[next],
                    cBase, cTop, cTop, cBase, center);
                AddFlatTri(verts, norms, cols, tris, topRing[i], apex, topRing[next], cTop, cApex, cTop, center);
            }

            return FinalizeFlatMesh(name, verts, norms, cols, tris);
        }

        private static void AddFlatTri(
            List<Vector3> verts,
            List<Vector3> norms,
            List<Color> cols,
            List<int> tris,
            Vector3 p0,
            Vector3 p1,
            Vector3 p2,
            Color c0,
            Color c1,
            Color c2,
            Vector3 center)
        {
            Vector3 centroid = (p0 + p1 + p2) * (1f / 3f);
            Vector3 n = Vector3.Cross(p1 - p0, p2 - p0).normalized;
            if (Vector3.Dot(n, centroid - center) < 0f)
            {
                (p1, p2) = (p2, p1);
                (c1, c2) = (c2, c1);
                n = -n;
            }

            int idx = verts.Count;
            verts.Add(p0);
            verts.Add(p1);
            verts.Add(p2);
            norms.Add(n);
            norms.Add(n);
            norms.Add(n);
            cols.Add(c0);
            cols.Add(c1);
            cols.Add(c2);
            tris.Add(idx);
            tris.Add(idx + 1);
            tris.Add(idx + 2);
        }

        private static void AddFlatQuad(
            List<Vector3> verts,
            List<Vector3> norms,
            List<Color> cols,
            List<int> tris,
            Vector3 p0,
            Vector3 p1,
            Vector3 p2,
            Vector3 p3,
            Color c0,
            Color c1,
            Color c2,
            Color c3,
            Vector3 center)
        {
            Vector3 centroid = (p0 + p1 + p2 + p3) * 0.25f;
            Vector3 n = Vector3.Cross(p1 - p0, p2 - p0).normalized;
            if (Vector3.Dot(n, centroid - center) < 0f)
            {
                (p1, p3) = (p3, p1);
                (c1, c3) = (c3, c1);
                n = -n;
            }

            int idx = verts.Count;
            verts.Add(p0);
            verts.Add(p1);
            verts.Add(p2);
            verts.Add(p3);
            norms.Add(n);
            norms.Add(n);
            norms.Add(n);
            norms.Add(n);
            cols.Add(c0);
            cols.Add(c1);
            cols.Add(c2);
            cols.Add(c3);
            tris.Add(idx);
            tris.Add(idx + 1);
            tris.Add(idx + 2);
            tris.Add(idx);
            tris.Add(idx + 2);
            tris.Add(idx + 3);
        }

        private static Mesh FinalizeFlatMesh(string name, List<Vector3> verts, List<Vector3> norms,
            List<Color> cols, List<int> tris)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetColors(cols);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            if (Application.isPlaying)
            {
                mesh.UploadMeshData(true);
            }

            return mesh;
        }

        private static EraStyle EraStyleFor(ArchEra era) => era switch
        {
            ArchEra.Primal => new EraStyle(new Color(0.68f, 0.62f, 0.54f), new Color(0.58f, 0.46f, 0.34f), new Color(0.76f, 0.58f, 0.36f), new Color(1.00f, 0.58f, 0.20f)),
            ArchEra.Agrarian => new EraStyle(new Color(0.76f, 0.70f, 0.58f), new Color(0.76f, 0.58f, 0.30f), new Color(0.32f, 0.72f, 0.46f), new Color(0.96f, 0.74f, 0.26f)),
            ArchEra.Mercantile => new EraStyle(new Color(0.78f, 0.74f, 0.66f), new Color(0.84f, 0.66f, 0.30f), new Color(0.24f, 0.54f, 0.78f), new Color(0.98f, 0.78f, 0.30f)),
            ArchEra.Industrial => new EraStyle(new Color(0.48f, 0.50f, 0.52f), new Color(0.66f, 0.56f, 0.42f), new Color(0.86f, 0.48f, 0.18f), new Color(1.00f, 0.54f, 0.16f)),
            ArchEra.Ancient => new EraStyle(new Color(0.90f, 0.85f, 0.74f), new Color(0.96f, 0.80f, 0.34f), new Color(0.32f, 0.90f, 0.94f), new Color(1.00f, 0.84f, 0.36f)),
            ArchEra.Steampunk => new EraStyle(new Color(0.60f, 0.56f, 0.52f), new Color(0.88f, 0.60f, 0.26f), new Color(0.26f, 0.82f, 0.78f), new Color(0.35f, 0.95f, 0.88f)),
            ArchEra.Future => new EraStyle(new Color(0.84f, 0.86f, 0.92f), new Color(0.78f, 0.82f, 0.92f), new Color(0.36f, 0.66f, 0.98f), new Color(0.42f, 0.92f, 1.00f)),
            ArchEra.Wasteland => new EraStyle(new Color(0.56f, 0.48f, 0.40f), new Color(0.62f, 0.40f, 0.28f), new Color(0.84f, 0.56f, 0.24f), new Color(1.00f, 0.46f, 0.18f)),
            _ => new EraStyle(Color.white, new Color(0.85f, 0.70f, 0.30f), new Color(0.35f, 0.85f, 0.90f), new Color(1.00f, 0.80f, 0.30f)),
        };

        private static RegionStyle RegionStyleFor(ArchRegion region) => region switch
        {
            ArchRegion.Verdant => new RegionStyle(new Color(1.00f, 1.02f, 0.98f), new Color(0.30f, 0.72f, 0.38f)),
            ArchRegion.Lava => new RegionStyle(new Color(1.04f, 0.88f, 0.82f), new Color(0.82f, 0.36f, 0.22f)),
            ArchRegion.Ice => new RegionStyle(new Color(0.90f, 0.98f, 1.08f), new Color(0.48f, 0.82f, 0.94f)),
            ArchRegion.Storm => new RegionStyle(new Color(0.90f, 0.94f, 1.02f), new Color(0.34f, 0.64f, 0.76f)),
            ArchRegion.Crystal => new RegionStyle(new Color(1.04f, 0.98f, 0.90f), new Color(0.84f, 0.68f, 0.32f)),
            ArchRegion.Twilight => new RegionStyle(new Color(0.88f, 0.86f, 0.98f), new Color(0.56f, 0.44f, 0.82f)),
            ArchRegion.Ocean => new RegionStyle(new Color(0.86f, 0.96f, 1.04f), new Color(0.24f, 0.76f, 0.78f)),
            ArchRegion.Gale => new RegionStyle(new Color(1.06f, 0.96f, 0.86f), new Color(0.88f, 0.56f, 0.26f)),
            ArchRegion.Radiant => new RegionStyle(new Color(1.08f, 1.00f, 0.88f), new Color(0.94f, 0.60f, 0.70f)),
            ArchRegion.Metropolis => new RegionStyle(new Color(0.94f, 0.96f, 1.02f), new Color(0.40f, 0.78f, 0.86f)),
            _ => new RegionStyle(Color.white, new Color(0.32f, 0.72f, 0.40f)),
        };
    }
}
