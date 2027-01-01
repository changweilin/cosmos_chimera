using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Cosmimera.Planet;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;


namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>Draws the settlement props (P1-19e): containers by the doors, tools leaning on the walls.</summary>
    /// <remarks>
    /// REQ: docs/design/everyday-objects.md#擺設點, Q-A17. Each blocking prop root (all but WallLean) carries a box collider on its rule-layer
    /// body (the character stops where creatures do) and is the object a hit shoves or shatters; WallLean props have
    /// no collider. Everything is built at once, like SettlementView: a run holds at most a few hundred props.
    /// Pre: Configure once. Post: see Configure. Side effects: creates GameObjects, meshes and materials and destroys
    /// them with this component.
    /// </remarks>
    public sealed class SettlementPropView : MonoBehaviour
    {
        // Feet sink a little so no sliver of sky shows under them on the terrain's interpolated triangles.
        private const float SinkM = 0.02f;
        // PA-23: Grounded tabletop seating for upright props vs. strict flat-object proportion preservation (< 14 cm).
        private const float GroundedSinkM = 0.025f;
        private const float FlatSinkM = 0.01f;
        private const float FlatPropHeightM = 0.14f;
        private const int YawJitterDeg = 20;


        // PA-23: Clash Royale miniature-sculpture warm-sunlit crown vs. cool indigo-violet contact AO palette.
        private static readonly Color CoolContactAo = new Color(0.72f, 0.70f, 0.89f, 1f);
        private static readonly Color WarmSunCrown = new Color(1.09f, 1.04f, 0.93f, 1f);
        private static readonly Color CoolUnderhangAo = new Color(0.76f, 0.74f, 0.90f, 1f);
        private static readonly Color WarmRimTint = new Color(1.04f, 0.99f, 0.90f, 1f);
        private static readonly Color CoolShadowTint = new Color(0.76f, 0.75f, 0.92f, 1f);


        // PA-23: Cached shader property IDs & zero-GC reusable scratch buffers + MaterialPropertyBlock.
        private static readonly int ShadowColorId = Shader.PropertyToID("_ShadowColor");
        private static readonly int RimColorId = Shader.PropertyToID("_RimColor");
        private static readonly int TintColorId = Shader.PropertyToID("_TintColor");
        [ThreadStatic] private static List<Vector3> s_verts;
        [ThreadStatic] private static List<Vector3> s_norms;
        [ThreadStatic] private static List<Color> s_cols;
        private static MaterialPropertyBlock s_mpb;


        private readonly List<GameObject> _roots = new List<GameObject>();
        private readonly List<Mesh> _meshes = new List<Mesh>();
        private Material[] _materials;


        /// <summary>Prop roots in RunProps order.</summary>
        /// <remarks>Pre: none. Post: one per prop after Configure (a shattered one becomes null). Side effects: none.</remarks>
        public IReadOnlyList<GameObject> Roots => _roots;


        /// <summary>Builds every prop.</summary>
        /// <remarks>
        /// Pre: config valid; placed from SettlementProps.Fill with this kit; groundAltitude, kit and sceneryShader
        ///      (Cosmimera/ToonScenery) non-null; called once.
        /// Post: Roots.Count == placed.Count; each root stands on the ground at its prop's direction, +Y the local up,
        ///       its front out of the wall (a lamp: toward its road); blocking roots hold one BoxCollider as wide as the drawn object and as tall.
        /// Side effects: creates GameObjects, meshes and two materials; calls groundAltitude.
        /// </remarks>
        internal void Configure(in PlanetConfig config, IReadOnlyList<SettlementProps.Placed> placed,
            Func<float3, float> groundAltitude, ObjectKitTable kit, Shader sceneryShader,
            IAssetMeshProvider assetOverrides = null, string regionHint = null, string eraHint = null)
        {
            Contract.Requires(config.IsValid, "config must be valid");
            Contract.Requires(placed != null && groundAltitude != null && kit != null && sceneryShader != null,
                "placed, groundAltitude, kit and sceneryShader are required");
            Contract.Requires(_materials == null, "Configure must be called once");
            _materials = ObjectMeshes.CreateMaterials(sceneryShader);
            // PA-08-03: Enable GPU instancing across all settlement props sharing kit materials.
            for (int i = 0; i < _materials.Length; i++)
            {
                if (_materials[i] != null) _materials[i].enableInstancing = true;
            }


            // PA-23: Probe optional shader properties once outside the loop (zero per-prop overhead, GPU Instancing safe).
            Material primaryMat = _materials.Length > 0 ? _materials[0] : null;
            bool hasShadowProp = primaryMat != null && primaryMat.HasProperty(ShadowColorId);
            bool hasRimProp = primaryMat != null && primaryMat.HasProperty(RimColorId);
            bool hasTintProp = primaryMat != null && primaryMat.HasProperty(TintColorId);
            if (hasShadowProp)
            {
                primaryMat.SetColor(ShadowColorId, Color.Lerp(primaryMat.GetColor(ShadowColorId), CoolShadowTint, 0.25f));
            }
            if (hasRimProp)
            {
                primaryMat.SetColor(RimColorId, Color.Lerp(primaryMat.GetColor(RimColorId), WarmRimTint, 0.22f));
            }


            bool useMpb = hasShadowProp || hasRimProp || hasTintProp;
            MaterialPropertyBlock mpb = useMpb ? (s_mpb ??= new MaterialPropertyBlock()) : null;


            foreach (SettlementProps.Placed p in placed)
            {
                RunProp prop = p.Prop;
                bool floor = RunProps.Blocks(prop.Stance);
                var root = new GameObject("Prop_" + prop.Site + "_" + p.Look.Function);
                root.transform.SetParent(transform, false);
                // PA-23: Keep flat props (< 14 cm) flush with minimal sink; seat upright miniature props firmly.
                float sinkM = p.HeightM < FlatPropHeightM
                    ? FlatSinkM
                    : (prop.Stance == PropStance.WallLean ? SinkM : GroundedSinkM);
                float3 world = config.ToWorld(prop.Direction, groundAltitude(prop.Direction) - sinkM);
                // Kits face −Z; the 180° turn puts their front out of the wall.
                // Containers turn freely; furniture and lamps keep their front to the street.
                Quaternion turn = prop.Stance switch
                {
                    PropStance.Floor => Quaternion.Euler(0f, 180f + YawOf(prop.Seed), 0f),
                    PropStance.WallLean => Quaternion.Euler(-SettlementProps.LeanTiltDeg, 0f, 0f) * Quaternion.Euler(0f, 180f, 0f),
                    _ => Quaternion.Euler(0f, 180f, 0f),
                };
                root.transform.SetPositionAndRotation((Vector3)world,
                    Quaternion.LookRotation((Vector3)prop.Facing, (Vector3)prop.Direction) * turn);


                GameObject modRoot = null;
                GameObject modLod1 = null;
                bool assembledModular = assetOverrides != null && PropModularKit.TryAssembleProp(
                    assetOverrides,
                    "props." + p.Look.Function,
                    p.Look.Function.ToString(),
                    p.Look.Function.ToString(),
                    regionHint,
                    eraHint,
                    p.HeightM,
                    0f,
                    flipMinusZToPlusZ: false,
                    new PropTintPalette(Color.white, Color.white, Color.white, PropModularKit.GlowMaterialStrength),
                    root.transform,
                    out modRoot,
                    out modLod1);
                if (assembledModular)
                {
                    // SettlementPropView already seats root by sinkM; avoid double-sinking.
                    if (modRoot != null) modRoot.transform.localPosition = Vector3.zero;
                    if (modLod1 != null)
                    {
                        if (Application.isPlaying) Destroy(modLod1);
                        else DestroyImmediate(modLod1);
                    }
                }
                else if (ObjectMeshes.TryBuild(p.Look, kit, out Mesh mesh))
                {
                    // PA-23: Bake grounded cool-indigo contact AO, warm sunlit crown, and 6-12 m rim clarity before upload.
                    ApplyMiniaturePropShading(mesh, p.HeightM, p.Scale, prop.Stance, prop.Seed);
                    if (Application.isPlaying && mesh.isReadable)
                    {
                        mesh.UploadMeshData(true);
                    }
                    _meshes.Add(mesh);
                    var body = new GameObject("Mesh");
                    body.transform.SetParent(root.transform, false);
                    body.transform.localScale = Vector3.one * p.Scale;
                    body.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var mr = body.AddComponent<MeshRenderer>();
                    mr.sharedMaterials = _materials;
                    mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
                    mr.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
                    // PA-08-03: Tiny tabletop props (< 0.35 m) and thin WallLean tools skip shadow-caster pass.
                    if (p.HeightM < 0.35f || prop.Stance == PropStance.WallLean)
                    {
                        mr.shadowCastingMode = ShadowCastingMode.Off;
                        mr.lightProbeUsage = LightProbeUsage.Off;
                    }


                    // PA-23: Zero-GC cached MPB applies stance-calibrated warm/cool tint when supported by the shader.
                    if (useMpb)
                    {
                        ApplyPropMpb(mr, mpb, prop.Stance, prop.Seed, hasShadowProp, hasRimProp, hasTintProp);
                    }
                }


                if (floor)
                {
                    var box = root.AddComponent<BoxCollider>();
                    box.center = new Vector3(0f, 0.5f * p.HeightM, 0f);
                    box.size = new Vector3(2f * p.HalfExtentM, p.HeightM, 2f * p.HalfExtentM);
                }


                _roots.Add(root);
            }
        }


        // PA-23: Zero-GC vertex-color grounding AO + warm sunlit top + deterministic Pcg32 micro-variation.
        private static void ApplyMiniaturePropShading(Mesh mesh, float scaledHeightM, float scale, PropStance stance, ulong seed)
        {
            if (mesh == null || !mesh.isReadable) return;


            var verts = s_verts ??= new List<Vector3>(128);
            var norms = s_norms ??= new List<Vector3>(128);
            var cols = s_cols ??= new List<Color>(128);
            verts.Clear();
            norms.Clear();
            cols.Clear();


            mesh.GetVertices(verts);
            int count = verts.Count;
            if (count == 0) return;


            mesh.GetNormals(norms);
            mesh.GetColors(cols);
            bool hasNorms = norms.Count == count;
            if (cols.Count != count)
            {
                cols.Clear();
                for (int i = 0; i < count; i++) cols.Add(Color.white);
            }


            var rng = new Pcg32(seed, 'P');
            float warmShift = (rng.NextInt(0, 1000) * 0.001f - 0.5f) * 0.07f;
            Color microTint = new Color(1f + warmShift, 1f + warmShift * 0.35f, 1f - warmShift * 0.85f, 1f);


            bool isFlat = scaledHeightM < FlatPropHeightM;
            bool isWallLean = stance == PropStance.WallLean;
            float localHeight = math.max(0.05f, scaledHeightM / math.max(1e-3f, scale));
            float invH = 1f / localHeight;


            for (int i = 0; i < count; i++)
            {
                Color c = cols[i];
                float yNorm = math.saturate(verts[i].y * invH);
                float ny = hasNorms ? norms[i].y : (yNorm > 0.6f ? 0.8f : 0f);
                Color tint = microTint;


                if (isFlat)
                {
                    // Flat-object proportion fidelity: crisp warm top & gentle cool edge contrast without muddying.
                    if (ny > 0.25f)
                    {
                        tint = Color.Lerp(tint, WarmSunCrown, 0.14f);
                    }
                    else
                    {
                        tint = Color.Lerp(tint, CoolContactAo, 0.16f);
                    }
                }
                else
                {
                    // Strong tabletop miniature contact AO at the base (even when real shadow casting is culled).
                    if (yNorm < 0.28f)
                    {
                        float baseT = 1f - yNorm / 0.28f;
                        float aoWeight = isWallLean ? 0.22f : 0.34f;
                        tint = Color.Lerp(tint, CoolContactAo, baseT * aoWeight);
                    }


                    // Warm sunlit crown & 6-12 m silhouette rim lift.
                    if (yNorm > 0.48f && ny > 0.18f)
                    {
                        float topT = math.saturate((yNorm - 0.48f) / 0.52f) * math.saturate((ny - 0.18f) / 0.82f);
                        tint = Color.Lerp(tint, WarmSunCrown, topT * 0.26f);
                    }
                    else if (yNorm > 0.62f && math.abs(ny) < 0.35f)
                    {
                        // Subtle upper-edge silhouette crispness for top-down readability.
                        tint = new Color(tint.r * 1.04f, tint.g * 1.02f, tint.b * 0.98f, 1f);
                    }
                    else if (ny < -0.22f)
                    {
                        float underT = math.saturate((-ny - 0.22f) / 0.78f);
                        tint = Color.Lerp(tint, CoolUnderhangAo, underT * 0.22f);
                    }


                    // Wall-leaning tools sit in the building's cool ambient bounce.
                    if (isWallLean)
                    {
                        tint = Color.Lerp(tint, CoolShadowTint, 0.10f);
                    }
                }


                cols[i] = new Color(
                    math.saturate(c.r * tint.r),
                    math.saturate(c.g * tint.g),
                    math.saturate(c.b * tint.b),
                    c.a);
            }


            mesh.SetColors(cols);
        }


        private static void ApplyPropMpb(MeshRenderer mr, MaterialPropertyBlock mpb, PropStance stance, ulong seed,
            bool hasShadowProp, bool hasRimProp, bool hasTintProp)
        {
            mpb.Clear();
            bool sunlitHero = stance == PropStance.Post || stance == PropStance.Furniture || stance == PropStance.Machine;
            var rng = new Pcg32(seed, 'M');
            float jitter = (rng.NextInt(0, 1000) * 0.001f - 0.5f) * 0.04f;


            if (hasShadowProp)
            {
                Color shadow = stance == PropStance.WallLean
                    ? new Color(0.70f, 0.69f, 0.88f, 1f)
                    : CoolShadowTint;
                mpb.SetColor(ShadowColorId, shadow);
            }


            if (hasRimProp)
            {
                Color rim = sunlitHero
                    ? new Color(1.06f, 1.01f, 0.90f, 1f)
                    : WarmRimTint;
                mpb.SetColor(RimColorId, rim);
            }


            if (hasTintProp)
            {
                Color tint = sunlitHero
                    ? new Color(1.03f + jitter, 1.01f, 0.97f - jitter, 1f)
                    : new Color(0.98f + jitter, 0.98f, 1.01f - jitter, 1f);
                mpb.SetColor(TintColorId, tint);
            }


            mr.SetPropertyBlock(mpb);
        }


        /// <summary>The drawn root of prop <paramref name="index"/>, or null when it was never drawn or is gone.</summary>
        /// <remarks>Pre: none. Post: null for an index outside Roots. Side effects: none.</remarks>
        public GameObject Root(int index) => index >= 0 && index < _roots.Count ? _roots[index] : null;


        // Containers set down by hand never line up with the wall.
        private static float YawOf(ulong seed) => (int)((seed >> 20) % (2 * YawJitterDeg + 1)) - YawJitterDeg;


        private void OnDestroy()
        {
            foreach (Mesh m in _meshes)
            {
                if (m != null) Destroy(m);
            }


            if (_materials == null) return;
            foreach (Material m in _materials)
            {
                if (m != null) Destroy(m);
            }
        }
    }
}