using System;
using Cosmimera.Core.Contracts;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;


namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>How much of the volumetric fog the GPU budget allows (P1-14; vision.md#範圍 Steam Deck is the floor).</summary>
    /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
    public enum VolumetricTier
    {
        /// <summary>Height fog only (per pixel, no extra pass); an unshadowed glow toward the sun stands in for shafts.</summary>
        Off = 0,
        /// <summary>Shafts at quarter resolution, few steps, to the Deck's 60 m shadow distance.</summary>
        Deck = 1,
        /// <summary>Shafts at half resolution, more steps, to the PC's 150 m shadow distance.</summary>
        Pc = 2,
    }


    /// <summary>Light-shaft pass budget of one <see cref="VolumetricTier"/>.</summary>
    /// <remarks>Pre: built by <see cref="For"/>. Post: immutable. Side effects: none.</remarks>
    public readonly struct VolumetricQuality
    {
        private VolumetricQuality(bool shafts, int downsample, int steps, float maxDistanceM)
        {
            Shafts = shafts;
            Downsample = downsample;
            Steps = steps;
            MaxDistanceM = maxDistanceM;
        }


        /// <summary>Whether the shaft pass runs at all.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public bool Shafts { get; }


        /// <summary>Screen size divisor of the march texture.</summary>
        /// <remarks>Pre: none. Post: ≥ 1. Side effects: none.</remarks>
        public int Downsample { get; }


        /// <summary>Samples along each view ray.</summary>
        /// <remarks>Pre: none. Post: in [0, 32] (VolumetricShafts.shader COSMI_MAX_SHAFT_STEPS); 0 iff !Shafts. Side effects: none.</remarks>
        public int Steps { get; }


        /// <summary>How far along the view ray shafts are marched (m).</summary>
        /// <remarks>Pre: none. Post: ≥ 0; 0 iff !Shafts. Side effects: none.</remarks>
        public float MaxDistanceM { get; }


        /// <summary>The budget of <paramref name="tier"/>.</summary>
        /// <remarks>
        /// Pre: tier is a defined value.
        /// Post: Off has no shafts; Deck and Pc march to their quality level's shadow distance (ProjectBaseline:
        ///       60 m / 150 m, beyond which nothing casts a shaft); Deck costs at most 1/8 of Pc's samples per frame.
        /// Side effects: none.
        /// </remarks>
        public static VolumetricQuality For(VolumetricTier tier)
        {
            switch (tier)
            {
                case VolumetricTier.Off: return new VolumetricQuality(false, 1, 0, 0f);
                case VolumetricTier.Deck: return new VolumetricQuality(true, 4, 12, 60f);
                case VolumetricTier.Pc: return new VolumetricQuality(true, 2, 24, 150f);
                default:
                    Contract.Requires(false, "unknown volumetric tier " + tier);
                    return default;
            }
        }


        /// <summary>Default tier for a quality level name (ProjectSettings/QualitySettings, ProjectBaseline).</summary>
        /// <remarks>Pre: none. Post: "PC" → Pc; anything else (SteamDeck, unknown) → Deck, the performance floor. Side effects: none.</remarks>
        public static VolumetricTier TierForQualityLevel(string qualityName) =>
            qualityName == "PC" ? VolumetricTier.Pc : VolumetricTier.Deck;
    }


    /// <summary>The air the height fog and the light shafts are drawn in: how thick, how low-lying, what colour.</summary>
    /// <remarks>
    /// REQ: vision.md#美術投資 第 4 項; weather.md#生效 (only effective strengths change it).
    /// PA-24: Supercell / Clash Royale stylized aerial perspective — luminous sunlit cloud-top warmth paired with
    /// crisp cool periwinkle-violet distance separation, avoiding muddy gray haze.
    /// Pre: built by the factories. Post: immutable. Side effects: none.
    /// </remarks>
    public readonly struct FogMedium
    {
        // Clear air: thin enough that a 150 m view down a valley loses about a fifth of its contrast, so the layering
        // reads without hiding anything the rules let the player see.
        private const float ClearDensity = 0.0015f;
        private const float ClearScaleHeightM = 22f;
        private const float ClearAnisotropy = 0.55f;


        private FogMedium(float density, float scaleHeightM, Color tint, float tintWeight, float anisotropy, float skyVeil,
            float shafts)
        {
            DensityPerM = density;
            ScaleHeightM = scaleHeightM;
            Tint = tint;
            TintWeight = tintWeight;
            Anisotropy = anisotropy;
            SkyVeil = skyVeil;
            ShaftStrength = shafts;
        }


        /// <summary>Extinction at altitude 0 (1/m); it thins by e every <see cref="ScaleHeightM"/> above.</summary>
        /// <remarks>Pre: none. Post: ≥ 0. Side effects: none.</remarks>
        public float DensityPerM { get; }


        /// <summary>Altitude over which the medium thins by a factor e (m).</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public float ScaleHeightM { get; }


        /// <summary>Albedo of the medium where it is not plain air (sand, ash, spores); alpha unused.</summary>
        /// <remarks>Pre: none. Post: components in [0, 1]. Side effects: none.</remarks>
        public Color Tint { get; }


        /// <summary>Share of the medium that takes <see cref="Tint"/> instead of the sky's own fog colour.</summary>
        /// <remarks>Pre: none. Post: in [0, 1]. Side effects: none.</remarks>
        public float TintWeight { get; }


        /// <summary>Henyey–Greenstein g: how strongly the medium glows toward the sun.</summary>
        /// <remarks>Pre: none. Post: in [0, 0.9]. Side effects: none.</remarks>
        public float Anisotropy { get; }


        /// <summary>How far the horizon (sky band and distance fog) turns to the medium's tint.</summary>
        /// <remarks>Pre: none. Post: in [0, 1]; 0 in clear air. Side effects: none.</remarks>
        public float SkyVeil { get; }


        /// <summary>Multiplier on the sunlight the shafts scatter.</summary>
        /// <remarks>Pre: none. Post: ≥ 0; 0 indoors. Side effects: none.</remarks>
        public float ShaftStrength { get; }


        /// <summary>Clear outdoor air.</summary>
        /// <remarks>Pre: none. Post: TintWeight == 0, SkyVeil == 0, ShaftStrength == 1. Side effects: none.</remarks>
        public static FogMedium Clear => new FogMedium(ClearDensity, ClearScaleHeightM, Color.white, 0f, ClearAnisotropy, 0f, 1f);


        /// <summary>No medium: indoor dungeons and anything else with its own atmosphere.</summary>
        /// <remarks>Pre: none. Post: DensityPerM == 0 and ShaftStrength == 0. Side effects: none.</remarks>
        public static FogMedium None => new FogMedium(0f, ClearScaleHeightM, Color.white, 0f, ClearAnisotropy, 0f, 0f);


        /// <summary>The medium for the local weather (rule-layer effective strengths).</summary>
        /// <remarks>
        /// REQ: weather.md#生效 — below the 75 threshold a dimension is 0 here too, so the screen never shows weather
        /// the rules do not count. Pre: none (null-free struct).
        /// Post: as <see cref="FromStrengths"/> of the state's effective strengths. Side effects: none.
        /// </remarks>
        public static FogMedium FromWeather(in WeatherState state) =>
            FromStrengths(state.FogPermille / 1000f, state.RainPermille / 1000f, state.SnowPermille / 1000f,
                state.SandPermille / 1000f, state.AshPermille / 1000f, state.Exotic, state.ExoticStrengthPermille / 1000f);


        /// <summary>The medium for given effective weather strengths.</summary>
        /// <remarks>
        /// Pre: every strength in [0, 1].
        /// Post: all zero → <see cref="Clear"/>; density never below clear air and grows with every strength; fog,
        ///       spores, salt spray and miasma lie low (scale height ≤ clear air's), dust, sand and ash stand taller;
        ///       plain fog, rain and snow keep the sky's colour, the others pull toward their own tint.
        /// Side effects: none.
        /// </remarks>
        public static FogMedium FromStrengths(float fog, float rain, float snow, float sand, float ash, WeatherKind exotic,
            float exoticStrength)
        {
            Contract.Requires(In01(fog) && In01(rain) && In01(snow) && In01(sand) && In01(ash) && In01(exoticStrength),
                "strengths in [0,1]");
            var mix = new Mix();
            mix.Add(ClearDensity, ClearScaleHeightM, ClearAnisotropy, default, false);
            // Fog sits in the valleys; the dense layer is what makes ridges stand out of it at dawn.
            mix.Add(0.045f * fog, 9f, 0.62f, default, false);
            // PA-07-04 + PA-24: Supercell stylized atmospheric albedos — crisp periwinkle-blue aerial depth,
            // sunlit honey-gold sand, smoky royal-violet ash, and luminous exotic media (zero muddy gray haze).
            mix.Add(0.010f * rain, 60f, 0.44f, new Color(0.54f, 0.68f, 0.90f), true);
            mix.Add(0.018f * snow, 40f, 0.34f, new Color(0.95f, 0.98f, 1f), false);
            mix.Add(0.040f * sand, 30f, 0.72f, new Color(0.96f, 0.75f, 0.44f), true);
            mix.Add(0.035f * ash, 45f, 0.52f, new Color(0.48f, 0.42f, 0.52f), true);
            switch (exotic)
            {
                case WeatherKind.SporeHaze: mix.Add(0.030f * exoticStrength, 14f, 0.62f, new Color(0.70f, 0.92f, 0.46f), true); break;
                case WeatherKind.SaltSpray: mix.Add(0.015f * exoticStrength, 12f, 0.58f, new Color(0.82f, 0.95f, 1f), true); break;
                case WeatherKind.RadDust: mix.Add(0.020f * exoticStrength, 30f, 0.62f, new Color(0.74f, 0.88f, 0.34f), true); break;
                case WeatherKind.CrystalDust: mix.Add(0.015f * exoticStrength, 30f, 0.78f, new Color(0.86f, 0.78f, 1f), true); break;
                case WeatherKind.DiamondDust: mix.Add(0.012f * exoticStrength, 30f, 0.86f, new Color(0.90f, 0.97f, 1f), true); break;
                case WeatherKind.Miasma: mix.Add(0.035f * exoticStrength, 10f, 0.38f, new Color(0.42f, 0.24f, 0.60f), true); break;
            }


            return mix.Build();
        }


        private static bool In01(float v) => v >= 0f && v <= 1f;


        // Density-weighted blend: whichever ingredient makes up most of the air decides how high it reaches, how it
        // scatters and what colour it is.
        private struct Mix
        {
            private float _density, _height, _aniso, _tinted, _r, _g, _b;


            public void Add(float density, float scaleHeightM, float anisotropy, Color tint, bool tinted)
            {
                if (density <= 0f) return;
                _density += density;
                _height += density * scaleHeightM;
                _aniso += density * anisotropy;
                if (!tinted) return;
                _tinted += density;
                _r += density * tint.r;
                _g += density * tint.g;
                _b += density * tint.b;
            }


            public FogMedium Build()
            {
                float tintWeight = _density > 0f ? _tinted / _density : 0f;
                Color tint = _tinted > 0f ? new Color(_r / _tinted, _g / _tinted, _b / _tinted) : Color.white;
                // The sky band veils once the weather adds about as much as a light fog (0.035/m) on top of clear air.
                float veil = math.saturate((_density - ClearDensity) / 0.035f) * 0.85f * tintWeight;
                return new FogMedium(_density, _height / _density, tint, tintWeight, math.min(_aniso / _density, 0.9f), veil, 1f);
            }
        }
    }


    /// <summary>
    /// Publishes the fog medium to the scenery shaders and injects the light-shaft pass (P1-14) for one camera.
    /// </summary>
    /// <remarks>
    /// The pass is enqueued from beginCameraRendering instead of being a renderer feature on the URP assets, so it
    /// exists only while a planet is driven (no cost in the lobby menus) and needs no edits to the renderer assets.
    /// Underwater it stands down: the dive has its own shafts (UnderwaterView, P3-23).
    /// </remarks>
    internal sealed class VolumetricAtmosphere : IDisposable
    {
        private static readonly int VolFogId = Shader.PropertyToID("_CosmiVolFog");
        private static readonly int VolTintId = Shader.PropertyToID("_CosmiVolTint");
        private static readonly int VolShaftId = Shader.PropertyToID("_CosmiVolShaft");
        private static readonly int ShaftTexelId = Shader.PropertyToID("_ShaftTexel");
        private static readonly Vector4 IdentityScaleBias = new Vector4(1f, 1f, 0f, 0f);


        // PA-24: Supercell warm sunlit cloud-top & cool purple-blue aerial perspective anchors.
        private static readonly Color AerialCoolAnchor = new Color(0.76f, 0.82f, 1.00f, 1f);
        private static readonly Color SunlitWarmAnchor = new Color(1.06f, 1.00f, 0.90f, 1f);
        private const float HorizonHuePreserve = 0.38f;
        private const float ChromaLift = 1.08f;


        private readonly Camera _camera;
        private readonly UniversalAdditionalCameraData _cameraData;
        private readonly Material _material;
        private readonly ShaftPass _pass;
        private VolumetricQuality _quality;
        private bool _drawShafts;


        /// <summary>Starts publishing for <paramref name="camera"/>.</summary>
        /// <remarks>
        /// Pre: camera non-null; tier defined. Post: nothing is drawn until <see cref="Publish"/>.
        /// Side effects: one material; subscribes to RenderPipelineManager.beginCameraRendering until Dispose.
        /// </remarks>
        internal VolumetricAtmosphere(Camera camera, VolumetricTier tier)
        {
            Contract.Requires(camera != null, "camera required");
            _camera = camera;
            _cameraData = camera.GetUniversalAdditionalCameraData();
            _material = CoreUtils.CreateEngineMaterial(Resources.Load<Shader>("VolumetricShafts"));
            _pass = new ShaftPass(_material);
            Tier = tier;
            RenderPipelineManager.beginCameraRendering += OnBeginCamera;
        }


        /// <summary>The budget in use.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: setting it changes the pass from the next frame.</remarks>
        internal VolumetricTier Tier
        {
            get => _tier;
            set
            {
                _tier = value;
                _quality = VolumetricQuality.For(value);
            }
        }


        private VolumetricTier _tier;


        /// <summary>Whether the shaft pass was armed by the last <see cref="Publish"/>.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        internal bool DrawingShafts => _drawShafts;


        /// <summary>Toon bands for the shafts (0 = soft gradient), so the screenshot review can compare both.</summary>
        /// <remarks>Pre: value ≥ 0. Post: none. Side effects: applied at the next Publish.</remarks>
        internal float ShaftBands { get; set; }


        /// <summary>The horizon colour once the medium veils it (sandstorm, ash fall: the sky band takes their tint).</summary>
        /// <remarks>
        /// Pre: none. Post: == horizon when medium.SkyVeil == 0; alpha 1. Side effects: none.
        /// </remarks>
        internal static Color VeiledHorizon(in FogMedium medium, Color horizon)
        {
            Color lit = MediumColor(medium, horizon);
            Color c = Color.Lerp(horizon, lit, medium.SkyVeil);
            c.a = 1f;
            return c;
        }


        // The tint is an albedo: lit by the sky, so a dust storm at night is dark brown, not glowing ochre.
        // PA-07-04 + PA-24: Preserve 38% of the sky horizon's warm/cool hue and apply a Supercell warm-sunlit /
        // cool-periwinkle aerial split with gentle chroma lift so distant layers stay crisp instead of muddy gray.
        private static Color MediumColor(in FogMedium medium, Color horizon)
        {
            float lum = math.max(0.2126f * horizon.r + 0.7152f * horizon.g + 0.0722f * horizon.b, 0.02f);
            float light = lum * 1.16f;
            float hr = math.lerp(1f, horizon.r / lum, HorizonHuePreserve);
            float hg = math.lerp(1f, horizon.g / lum, HorizonHuePreserve);
            float hb = math.lerp(1f, horizon.b / lum, HorizonHuePreserve);


            float r = medium.Tint.r * light * hr;
            float g = medium.Tint.g * light * hg;
            float b = medium.Tint.b * light * hb;


            // Dim/twilight horizons lean into crisp cool purple-blue aerial perspective; bright daylight lifts warm sunlit tops.
            float coolWeight = (1f - math.saturate(lum * 1.15f)) * 0.18f;
            float warmWeight = math.smoothstep(0.32f, 0.85f, lum) * 0.14f;
            float ar = math.lerp(1f, AerialCoolAnchor.r, coolWeight) * math.lerp(1f, SunlitWarmAnchor.r, warmWeight);
            float ag = math.lerp(1f, AerialCoolAnchor.g, coolWeight) * math.lerp(1f, SunlitWarmAnchor.g, warmWeight);
            float ab = math.lerp(1f, AerialCoolAnchor.b, coolWeight) * math.lerp(1f, SunlitWarmAnchor.b, warmWeight);
            r *= ar;
            g *= ag;
            b *= ab;


            // Gentle anti-gray chroma expansion around perceptual luminance to preserve foreground/background depth separation.
            float outLum = 0.2126f * r + 0.7152f * g + 0.0722f * b;
            r = math.saturate(outLum + (r - outLum) * ChromaLift);
            g = math.saturate(outLum + (g - outLum) * ChromaLift);
            b = math.saturate(outLum + (b - outLum) * ChromaLift);
            return new Color(r, g, b, 1f);
        }


        /// <summary>Writes this frame's medium for the shaders and arms or disarms the shaft pass.</summary>
        /// <remarks>
        /// Pre: daylight in [0, 1].
        /// Post: underwater, or with a zero-density medium, the height fog and shafts are off; shafts also off at
        ///       night (daylight &lt; 0.01), on tier Off and for ShaftStrength 0, where the shaders' analytic glow
        ///       toward the sun takes over.
        /// Side effects: the _CosmiVolFog/_CosmiVolTint/_CosmiVolShaft globals.
        /// </remarks>
        internal void Publish(in FogMedium medium, Color horizon, float daylight, bool underwater)
        {
            Contract.Requires(daylight >= 0f && daylight <= 1f, "daylight in [0,1]");
            bool air = !underwater && medium.DensityPerM > 0f;
            _drawShafts = air && _quality.Shafts && medium.ShaftStrength > 0f && daylight >= 0.01f;
            Shader.SetGlobalVector(VolFogId, air
                ? new Vector4(medium.DensityPerM, medium.ScaleHeightM, _drawShafts ? 0f : 1f, medium.Anisotropy)
                : Vector4.zero);
            Color tint = MediumColor(medium, horizon);
            Shader.SetGlobalVector(VolTintId, new Vector4(tint.r, tint.g, tint.b, medium.TintWeight));
            // PA-24: Smooth dawn/dusk shaft fade-in plus subtle golden-hour cloud-top glow boost (exact 1.0x at daylight == 1).
            float shaftEnvelope = math.smoothstep(0.01f, 0.12f, daylight)
                * (1f + 0.14f * math.sin(math.saturate(daylight) * math.PI));
            Shader.SetGlobalVector(VolShaftId, _drawShafts
                ? new Vector4(ShaftGain * medium.ShaftStrength * shaftEnvelope, _quality.MaxDistanceM, _quality.Steps, ShaftBands)
                : Vector4.zero);
        }


        // Clear air is thin (0.0015/m): this lifts its shafts to visible without blowing out the ones in real fog,
        // where the medium itself is 30× denser and the extinction caps what reaches the eye.
        private const float ShaftGain = 2f;


        /// <summary>Stops drawing and clears the globals.</summary>
        /// <remarks>Pre: none. Post: no pass is enqueued again; the shaders see no medium. Side effects: destroys the material.</remarks>
        public void Dispose()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
            Shader.SetGlobalVector(VolFogId, Vector4.zero);
            Shader.SetGlobalVector(VolTintId, Vector4.zero);
            Shader.SetGlobalVector(VolShaftId, Vector4.zero);
            CoreUtils.Destroy(_material);
        }


        private void OnBeginCamera(ScriptableRenderContext context, Camera camera)
        {
            if (!_drawShafts || camera != _camera || _material == null) return;
            UniversalAdditionalCameraData data = _cameraData != null ? _cameraData : camera.GetUniversalAdditionalCameraData();
            if (data == null || data.scriptableRenderer == null) return;
            _pass.Downsample = _quality.Downsample;
            data.scriptableRenderer.EnqueuePass(_pass);
        }


        private sealed class ShaftPass : ScriptableRenderPass
        {
            private readonly Material _material;


            internal int Downsample = 2;


            private sealed class MarchData
            {
                internal Material Material;
            }


            private sealed class CompositeData
            {
                internal Material Material;
                internal TextureHandle Source;
            }


            internal ShaftPass(Material material)
            {
                _material = material;
                // After transparents so the water and particles are already in the frame the shafts are added over;
                // before post so bloom picks up their brightest part.
                renderPassEvent = RenderPassEvent.AfterRenderingTransparents;
                ConfigureInput(ScriptableRenderPassInput.Depth);
                requiresIntermediateTexture = true;
            }


            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                UniversalResourceData resources = frameData.Get<UniversalResourceData>();
                UniversalCameraData camera = frameData.Get<UniversalCameraData>();
                if (resources.isActiveTargetBackBuffer || !resources.cameraDepthTexture.IsValid()) return;


                RenderTextureDescriptor desc = camera.cameraTargetDescriptor;
                desc.width = math.max(1, desc.width / Downsample);
                desc.height = math.max(1, desc.height / Downsample);
                desc.depthStencilFormat = GraphicsFormat.None;
                desc.msaaSamples = 1;
                // R = scatter, G = linear eye depth for bilateral upsampling (prevents shafts piercing silhouettes).
                desc.graphicsFormat = GraphicsFormat.R16G16_SFloat;
                TextureHandle march = UniversalRenderer.CreateRenderGraphTexture(renderGraph, desc, "_CosmiShafts", false,
                    FilterMode.Bilinear);
                _material.SetVector(ShaftTexelId, new Vector4(1f / desc.width, 1f / desc.height, 0f, 0f));


                using (IRasterRenderGraphBuilder builder = renderGraph.AddRasterRenderPass("Cosmi light shafts march",
                           out MarchData data))
                {
                    data.Material = _material;
                    builder.UseTexture(resources.cameraDepthTexture);
                    if (resources.mainShadowsTexture.IsValid()) builder.UseTexture(resources.mainShadowsTexture);
                    builder.SetRenderAttachment(march, 0, AccessFlags.WriteAll);
                    builder.SetRenderFunc(static (MarchData d, RasterGraphContext ctx) =>
                        Blitter.BlitTexture(ctx.cmd, IdentityScaleBias, d.Material, 0));
                }


                using (IRasterRenderGraphBuilder builder = renderGraph.AddRasterRenderPass("Cosmi light shafts composite",
                           out CompositeData data))
                {
                    data.Material = _material;
                    data.Source = march;
                    builder.UseTexture(march);
                    builder.UseTexture(resources.cameraDepthTexture);
                    builder.SetRenderAttachment(resources.activeColorTexture, 0, AccessFlags.ReadWrite);
                    builder.SetRenderFunc(static (CompositeData d, RasterGraphContext ctx) =>
                        Blitter.BlitTexture(ctx.cmd, d.Source, IdentityScaleBias, d.Material, 1));
                }
            }
        }
    }
}