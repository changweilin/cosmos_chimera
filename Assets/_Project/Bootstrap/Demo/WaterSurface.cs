using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Cosmimera.Planet;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;


namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// The planet's liquid surface (P3-04): a polar disc mesh that Cosmimera/ToonWater wraps onto the sphere under
    /// the camera at altitude <see cref="PlanetLook.SeaLevelM"/>. Presentation only; the sea rule is PlanetTemplates.
    /// </summary>
    /// <remarks>
    /// Pre: Configure once. Post: one "Water" renderer exists until this component is destroyed.
    /// Why the shader places the vertices: see ToonWater.shader (chord sag on a whole-planet mesh).
    /// Side effects: creates one root GameObject with a mesh; destroys both (and the material it was given) with itself.
    /// </remarks>
    public sealed class WaterSurface : MonoBehaviour
    {
        private const int Rings = 72;
        private const int Sectors = 96;
        // Ring spacing grows e⁵ ≈ 150× from the centre to the rim: ~3 m rings underfoot, coarse ones in the fog.
        private const float RingGrowth = 5f;
        private static readonly int RefractId = Shader.PropertyToID("_CosmiRefract");


        // PA-24: Clash Royale / Zelda stylized crystal-clear ocean calibration targets (zero extra Shader Passes / VRAM / GC).
        private static readonly Color StylizedShallowTurquoise = new Color(0.08f, 0.84f, 0.78f, 1f);
        private static readonly Color StylizedMidCerulean = new Color(0.06f, 0.58f, 0.92f, 1f);
        private static readonly Color StylizedDeepRoyalSapphire = new Color(0.06f, 0.22f, 0.64f, 1f);
        private static readonly Color StylizedSunCrestGlint = new Color(1.00f, 0.95f, 0.76f, 1f);
        private static readonly Color StylizedCrispShoreFoam = new Color(0.96f, 0.99f, 1.00f, 1f);


        private static readonly int ShallowColorId = Shader.PropertyToID("_ShallowColor");
        private static readonly int ShallowTintId = Shader.PropertyToID("_ShallowTint");
        private static readonly int NearColorId = Shader.PropertyToID("_NearColor");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int WaterColorId = Shader.PropertyToID("_WaterColor");
        private static readonly int MidColorId = Shader.PropertyToID("_MidColor");
        private static readonly int DeepColorId = Shader.PropertyToID("_DeepColor");
        private static readonly int DeepTintId = Shader.PropertyToID("_DeepTint");
        private static readonly int FarColorId = Shader.PropertyToID("_FarColor");
        private static readonly int SpecColorId = Shader.PropertyToID("_SpecColor");
        private static readonly int SpecularColorId = Shader.PropertyToID("_SpecularColor");
        private static readonly int HighlightColorId = Shader.PropertyToID("_HighlightColor");
        private static readonly int CrestColorId = Shader.PropertyToID("_CrestColor");
        private static readonly int SunGlintColorId = Shader.PropertyToID("_SunGlintColor");
        private static readonly int FoamColorId = Shader.PropertyToID("_FoamColor");
        private static readonly int ShoreColorId = Shader.PropertyToID("_ShoreColor");
        private static readonly int ShoreFoamColorId = Shader.PropertyToID("_ShoreFoamColor");
        private static readonly int FoamWidthId = Shader.PropertyToID("_FoamWidth");
        private static readonly int FoamDistanceId = Shader.PropertyToID("_FoamDistance");
        private static readonly int ShoreFoamWidthId = Shader.PropertyToID("_ShoreFoamWidth");
        private static readonly int FoamContrastId = Shader.PropertyToID("_FoamContrast");
        private static readonly int FoamCutoffId = Shader.PropertyToID("_FoamCutoff");
        private static readonly int FoamSharpnessId = Shader.PropertyToID("_FoamSharpness");
        private static readonly int DepthRangeId = Shader.PropertyToID("_DepthRange");
        private static readonly int DepthMaxId = Shader.PropertyToID("_DepthMax");
        private static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");
        private static readonly int SpecPowerId = Shader.PropertyToID("_SpecPower");
        private static readonly int GlintStrengthId = Shader.PropertyToID("_GlintStrength");
        private static readonly int FresnelStrengthId = Shader.PropertyToID("_FresnelStrength");


        private GameObject _root;
        private Mesh _mesh;
        private Texture3D _noise;
        private Material _material;


        /// <summary>The water renderer's object (null before Configure). For tests.</summary>
        /// <remarks>Pre: none. Post: after Configure, non-null until this component is destroyed. Side effects: none.</remarks>
        public GameObject Root => _root;


        /// <summary>Builds the surface out to <paramref name="reachM"/> along the ground from the camera.</summary>
        /// <remarks>
        /// Pre: material (Cosmimera/ToonWater, from PlanetLook.WaterMaterial) non-null; reachM > 0; called once.
        /// Post: the renderer is never frustum-culled (its real position is decided in the vertex shader); this
        ///       component owns material. Side effects: allocates a mesh and a GameObject.
        /// </remarks>
        public void Configure(in PlanetConfig planet, Material material, float reachM)
        {
            Contract.Requires(material != null && reachM > 0f, "material required; reach > 0");
            Contract.Requires(_root == null, "WaterSurface.Configure called twice");
            _material = material;
            // PA-24: Calibrate owned ToonWater material once for crystal-clear turquoise-to-sapphire toon ocean contrast.
            ApplyStylizedWaterLook(_material);
            // Past a quarter of the way round, the disc would wrap behind the planet for nothing.
            _mesh = BuildMesh(math.min(reachM, planet.Radius * math.PI * 0.5f), planet);
            // Not parented under this component: ScatterField treats every child of the run object as a scatter root.
            _root = new GameObject("Water");
            _root.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var r = _root.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            // One 256 KiB lattice per ocean. Keep it on the renderer across water palette swaps.
            const int side = 64;
            _noise = new Texture3D(side, side, side, TextureFormat.R8, false)
            {
                name = "WaterNoise", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear
            };
            var rng = new Pcg32(0x57415645UL, 1);
            var pixels = _noise.GetPixelData<byte>(0);
            for (int i = 0; i < pixels.Length; i++) pixels[i] = (byte)(rng.NextUInt() >> 24);
            _noise.Apply(false, true);
            var properties = new MaterialPropertyBlock();
            properties.SetTexture("_WaterNoise", _noise);
            r.SetPropertyBlock(properties);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            // PA-07-01: Trim probe & motion-vector overhead on the shader-placed ocean sheet.
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        }


        /// <summary>Whether ToonWater can refract for this camera (P1-13): it gets both the depth and the opaque texture.</summary>
        /// <remarks>
        /// Pre: camera non-null. Post: false without a URP asset; otherwise the camera's own overrides, falling back to
        ///      the asset's (the Steam Deck asset has neither, so the Deck draws the unbent translucent sheet).
        /// Side effects: none (does not add a UniversalAdditionalCameraData).
        /// </remarks>
        public static bool CanRefract(Camera camera)
        {
            Contract.Requires(camera != null, "camera required");
            UniversalRenderPipelineAsset asset = UniversalRenderPipeline.asset;
            if (asset == null)
            {
                return false;
            }


            if (camera.TryGetComponent(out UniversalAdditionalCameraData data))
            {
                return data.requiresDepthTexture && data.requiresColorTexture;
            }


            return asset.supportsCameraDepthTexture && asset.supportsCameraOpaqueTexture;
        }


        private void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += OnBeginCamera;
        }


        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
            Shader.SetGlobalFloat(RefractId, 0f);
        }


        // Per camera, not per frame: the scene view, a capture camera and the game camera may differ in textures.
        private static void OnBeginCamera(ScriptableRenderContext context, Camera camera)
        {
            Shader.SetGlobalFloat(RefractId, CanRefract(camera) ? 1f : 0f);
        }


        private void OnDestroy()
        {
            if (_root != null)
            {
                Destroy(_root);
            }


            Destroy(_mesh);
            Destroy(_noise);
            Destroy(_material);
        }


        private static void ApplyStylizedWaterLook(Material material)
        {
            // Deepen shallow turquoise -> mid cerulean -> deep royal sapphire gradient while preserving alpha/refraction.
            CalibrateWaterColor(material, ShallowColorId, StylizedShallowTurquoise, 0.52f, 1.18f, 1.06f, 0.68f, 0.92f);
            CalibrateWaterColor(material, ShallowTintId, StylizedShallowTurquoise, 0.52f, 1.18f, 1.06f, 0.68f, 0.92f);
            CalibrateWaterColor(material, NearColorId, StylizedShallowTurquoise, 0.48f, 1.16f, 1.05f, 0.64f, 0.92f);


            CalibrateWaterColor(material, BaseColorId, StylizedMidCerulean, 0.44f, 1.16f, 1.04f, 0.66f, 0.94f);
            CalibrateWaterColor(material, ColorId, StylizedMidCerulean, 0.44f, 1.16f, 1.04f, 0.66f, 0.94f);
            CalibrateWaterColor(material, WaterColorId, StylizedMidCerulean, 0.46f, 1.16f, 1.04f, 0.66f, 0.94f);
            CalibrateWaterColor(material, MidColorId, StylizedMidCerulean, 0.48f, 1.16f, 1.04f, 0.66f, 0.94f);


            CalibrateWaterColor(material, DeepColorId, StylizedDeepRoyalSapphire, 0.56f, 1.22f, 0.98f, 0.72f, 0.94f);
            CalibrateWaterColor(material, DeepTintId, StylizedDeepRoyalSapphire, 0.56f, 1.22f, 0.98f, 0.72f, 0.94f);
            CalibrateWaterColor(material, FarColorId, StylizedDeepRoyalSapphire, 0.50f, 1.20f, 0.98f, 0.70f, 0.94f);


            // Warm-sun wave crest glint and crisp high-contrast shoreline foam.
            CalibrateWaterColor(material, SpecColorId, StylizedSunCrestGlint, 0.54f, 1.10f, 1.06f, 0.14f, 0.36f);
            CalibrateWaterColor(material, SpecularColorId, StylizedSunCrestGlint, 0.54f, 1.10f, 1.06f, 0.14f, 0.36f);
            CalibrateWaterColor(material, HighlightColorId, StylizedSunCrestGlint, 0.54f, 1.10f, 1.06f, 0.14f, 0.36f);
            CalibrateWaterColor(material, CrestColorId, StylizedSunCrestGlint, 0.54f, 1.10f, 1.06f, 0.14f, 0.36f);
            CalibrateWaterColor(material, SunGlintColorId, StylizedSunCrestGlint, 0.54f, 1.10f, 1.06f, 0.14f, 0.36f);


            CalibrateWaterColor(material, FoamColorId, StylizedCrispShoreFoam, 0.62f, 0.90f, 1.06f, 0.02f, 0.14f);
            CalibrateWaterColor(material, ShoreColorId, StylizedCrispShoreFoam, 0.62f, 0.90f, 1.06f, 0.02f, 0.14f);
            CalibrateWaterColor(material, ShoreFoamColorId, StylizedCrispShoreFoam, 0.62f, 0.90f, 1.06f, 0.02f, 0.14f);


            // Crisp shoreline foam edge, deeper optical gradient, and stylized wave crest sparkle.
            CalibrateWaterFloat(material, FoamWidthId, 1.18f, 0.25f, 3.20f);
            CalibrateWaterFloat(material, FoamDistanceId, 1.18f, 0.25f, 3.20f);
            CalibrateWaterFloat(material, ShoreFoamWidthId, 1.18f, 0.25f, 3.20f);
            CalibrateWaterFloat(material, FoamContrastId, 1.28f, 0.65f, 2.50f);
            CalibrateWaterFloat(material, FoamCutoffId, 0.92f, 0.35f, 0.85f);
            CalibrateWaterFloat(material, FoamSharpnessId, 1.26f, 0.60f, 4.00f);
            CalibrateWaterFloat(material, DepthRangeId, 1.15f, 3.00f, 28.00f);
            CalibrateWaterFloat(material, DepthMaxId, 1.15f, 3.00f, 28.00f);
            CalibrateWaterFloat(material, SmoothnessId, 1.14f, 0.55f, 0.94f);
            CalibrateWaterFloat(material, SpecPowerId, 1.18f, 16.0f, 128.0f);
            CalibrateWaterFloat(material, GlintStrengthId, 1.22f, 0.35f, 1.80f);
            CalibrateWaterFloat(material, FresnelStrengthId, 1.16f, 0.20f, 1.20f);
        }


        private static void CalibrateWaterColor(Material material, int propertyId, Color target, float blend,
            float satScale, float valScale, float minSat, float maxSat)
        {
            if (!material.HasProperty(propertyId))
            {
                return;
            }


            Color current = material.GetColor(propertyId);
            Color mixed = Color.Lerp(current, target, blend);
            Color.RGBToHSV(mixed, out float h, out float s, out float v);
            if (s > 0.01f)
            {
                s = math.clamp(s * satScale, minSat, maxSat);
            }


            v = math.clamp(v * valScale, 0.16f, 1.00f);
            Color calibrated = Color.HSVToRGB(h, s, v);
            calibrated.a = current.a;
            material.SetColor(propertyId, calibrated);
        }


        private static void CalibrateWaterFloat(Material material, int propertyId, float scale, float minVal, float maxVal)
        {
            if (!material.HasProperty(propertyId))
            {
                return;
            }


            float current = material.GetFloat(propertyId);
            if (!math.isfinite(current))
            {
                return;
            }


            material.SetFloat(propertyId, math.clamp(current * scale, minVal, maxVal));
        }


        private static Mesh BuildMesh(float reachM, in PlanetConfig planet)
        {
            var vertices = new Vector3[1 + Rings * Sectors];
            var uvs = new Vector2[vertices.Length];
            var indices = new int[(Sectors + (Rings - 1) * Sectors * 2) * 3];
            uvs[0] = Vector2.zero;
            float norm = math.exp(RingGrowth) - 1f;
            for (int ring = 0; ring < Rings; ring++)
            {
                float distance = reachM * (math.exp(RingGrowth * (ring + 1) / Rings) - 1f) / norm;
                for (int s = 0; s < Sectors; s++)
                {
                    uvs[1 + ring * Sectors + s] = new Vector2(distance, 2f * math.PI * s / Sectors);
                }
            }


            int t = 0;
            for (int s = 0; s < Sectors; s++)
            {
                indices[t++] = 0;
                indices[t++] = 1 + s;
                indices[t++] = 1 + (s + 1) % Sectors;
            }


            for (int ring = 0; ring < Rings - 1; ring++)
            {
                int inner = 1 + ring * Sectors;
                int outer = inner + Sectors;
                for (int s = 0; s < Sectors; s++)
                {
                    int next = (s + 1) % Sectors;
                    indices[t++] = inner + s;
                    indices[t++] = outer + s;
                    indices[t++] = outer + next;
                    indices[t++] = inner + s;
                    indices[t++] = outer + next;
                    indices[t++] = inner + next;
                }
            }


            var mesh = new Mesh { name = "WaterDisc" };
            mesh.vertices = vertices; // all zero: the shader places them from uv (distance, bearing)
            mesh.uv = uvs;
            mesh.triangles = indices;
            float extent = 4f * (planet.Radius + math.cmax(math.abs(planet.Center)));
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * extent);
            if (Application.isPlaying)
            {
                mesh.UploadMeshData(true);
            }
            return mesh;
        }
    }
}
