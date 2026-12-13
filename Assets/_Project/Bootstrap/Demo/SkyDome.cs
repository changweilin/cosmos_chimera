using Cosmimera.Core.Contracts;
using Cosmimera.Planet;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;


namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// PA-24 three-stop stylized sky gradient (zenith, mid-sky, horizon) plus sun/moon glow tint.
    /// Designed for Clash Royale / Japanese cartoon tabletop clarity across all times of day.
    /// </summary>
    /// <remarks>Pre: constructed via factory or constructor. Post: immutable. Side effects: none.</remarks>
    public readonly struct SkyGradientPalette
    {
        public SkyGradientPalette(Color zenith, Color midSky, Color horizon, Color sunGlow)
        {
            Zenith = zenith;
            MidSky = midSky;
            Horizon = horizon;
            SunGlow = sunGlow;
        }


        /// <summary>Top-of-dome zenith color.</summary>
        public Color Zenith { get; }


        /// <summary>Mid-altitude transition color bridging zenith and horizon without muddy desaturation.</summary>
        public Color MidSky { get; }


        /// <summary>Horizon rim color grounding the miniature stage silhouette.</summary>
        public Color Horizon { get; }


        /// <summary>Key celestial disc / halo tint (sun by day/twilight, moon at night).</summary>
        public Color SunGlow { get; }


        /// <summary>Linearly interpolates all three sky stops and the celestial glow.</summary>
        /// <remarks>Pre: none. Post: channels interpolated with clamped t in [0, 1]. Side effects: none.</remarks>
        public static SkyGradientPalette Lerp(in SkyGradientPalette a, in SkyGradientPalette b, float t)
        {
            float k = math.saturate(t);
            return new SkyGradientPalette(
                Color.Lerp(a.Zenith, b.Zenith, k),
                Color.Lerp(a.MidSky, b.MidSky, k),
                Color.Lerp(a.Horizon, b.Horizon, k),
                Color.Lerp(a.SunGlow, b.SunGlow, k));
        }
    }


    /// <summary>
    /// P1-08 (D0): the daytime sky — gradient, sun and clouds drawn by Cosmimera/ToonSky behind everything else.
    /// REQ: vision.md (天空：日夜循環；遠景靠大氣與天空). Colours come from AtmosphereDriver's shader globals,
    /// refined by PA-24's three-stop high-saturation Clash Royale / anime tabletop sky palette.
    /// </summary>
    /// <remarks>
    /// Pre: Configure once; an AtmosphereDriver is running (without it the sky renders black: the globals are zero).
    /// Post: one "Sky" renderer exists until this component is destroyed; the shader keeps it centred on whichever
    /// camera renders it. When AtmosphereDriver globals are active, PA-24 purifies zenith/mid/horizon chroma per frame
    /// with zero extra shader passes, zero VRAM overhead, and zero GC allocations.
    /// Side effects: creates one root GameObject with a mesh and a material instance; destroys them with itself.
    /// </remarks>
    public sealed class SkyDome : MonoBehaviour
    {
        private static readonly int SkyZenithId = Shader.PropertyToID("_CosmiSkyZenith");
        private static readonly int SkyMidId = Shader.PropertyToID("_CosmiSkyMid");
        private static readonly int SkyHorizonId = Shader.PropertyToID("_CosmiSkyHorizon");
        private static readonly int SunColorId = Shader.PropertyToID("_CosmiSunColor");


        // PA-24: High-saturation 3-stop Clash Royale / Japanese cartoon fantasy sky presets (zero muddy gray).
        // Day: crisp azure zenith -> bright cerulean mid-sky -> warm cream-ivory horizon.
        private static readonly SkyGradientPalette DayPalette = new SkyGradientPalette(
            new Color(0.13f, 0.52f, 0.96f, 1f),
            new Color(0.40f, 0.78f, 0.99f, 1f),
            new Color(0.98f, 0.94f, 0.81f, 1f),
            new Color(1.00f, 0.97f, 0.86f, 1f));


        // Sunrise: luminous cobalt zenith -> coral-rose mid-sky -> warm honey-cream horizon.
        private static readonly SkyGradientPalette SunrisePalette = new SkyGradientPalette(
            new Color(0.22f, 0.46f, 0.88f, 1f),
            new Color(0.98f, 0.60f, 0.58f, 1f),
            new Color(1.00f, 0.84f, 0.54f, 1f),
            new Color(1.00f, 0.90f, 0.64f, 1f));


        // Sunset: dramatic royal-violet zenith -> vivid pink-magenta mid-sky -> radiant golden-tangerine horizon.
        private static readonly SkyGradientPalette SunsetPalette = new SkyGradientPalette(
            new Color(0.24f, 0.18f, 0.60f, 1f),
            new Color(0.90f, 0.36f, 0.56f, 1f),
            new Color(1.00f, 0.58f, 0.22f, 1f),
            new Color(1.00f, 0.72f, 0.32f, 1f));


        // Deep Night: cool royal-indigo zenith -> sapphire cobalt mid-sky -> luminous periwinkle-mist horizon.
        private static readonly SkyGradientPalette NightPalette = new SkyGradientPalette(
            new Color(0.05f, 0.09f, 0.28f, 1f),
            new Color(0.09f, 0.17f, 0.44f, 1f),
            new Color(0.17f, 0.29f, 0.58f, 1f),
            new Color(0.74f, 0.86f, 1.00f, 1f));


        private const float StylizedBlendWeight = 0.45f;
        private const float HorizonMidInfusion = 0.18f;
        private const float ZenithChromaBoost = 1.14f;
        private const float HorizonChromaBoost = 1.12f;
        private const float SunChromaBoost = 1.08f;


        private GameObject _root;
        private Mesh _mesh;
        private Material _material;
        private PlanetConfig _planet;
        private SkyGradientPalette _currentPalette = DayPalette;
        private Color _lastGradedZenith;
        private Color _lastGradedHorizon;
        private float _prevSunElevation;
        private bool _hasPrevElevation;
        private bool _isRising;
        private bool _hasGraded;


        /// <summary>The sky renderer's object (null before Configure). For tests.</summary>
        /// <remarks>Pre: none. Post: after Configure, non-null until this component is destroyed. Side effects: none.</remarks>
        public GameObject Root => _root;


        /// <summary>Most recently evaluated PA-24 three-stop stylized sky palette. For tests and inspection.</summary>
        /// <remarks>Pre: none. Post: immutable palette snapshot. Side effects: none.</remarks>
        public SkyGradientPalette CurrentPalette => _currentPalette;


        /// <summary>Builds the dome.</summary>
        /// <remarks>
        /// Pre: shader (Cosmimera/ToonSky) non-null; called once.
        /// Post: the renderer is never frustum-culled anywhere around <paramref name="planet"/>.
        /// Side effects: allocates a mesh, a material and a GameObject.
        /// </remarks>
        public void Configure(in PlanetConfig planet, Shader shader)
        {
            Contract.Requires(shader != null, "shader required");
            Contract.Requires(_root == null, "SkyDome.Configure called twice");
            _planet = planet;
            _material = new Material(shader);
            _mesh = BuildBox(4f * (planet.Radius + math.cmax(math.abs(planet.Center))));
            // Not parented under this component: ScatterField treats every child of the run object as a scatter root.
            _root = new GameObject("Sky");
            _root.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var r = _root.AddComponent<MeshRenderer>();
            r.sharedMaterial = _material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            // PA-07-02: Disable unused probe & motion-vector evaluation on the infinite sky dome.
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        }


        /// <summary>
        /// Evaluates the PA-24 three-stop stylized sky palette for a given sun elevation sin(angle) in [-1, 1].
        /// </summary>
        /// <remarks>
        /// Pre: none. Post: deterministic C1-continuous palette transitioning across Deep Night, Sunrise/Sunset, and Day.
        /// Side effects: none (zero GC).
        /// </remarks>
        public static SkyGradientPalette EvaluatePalette(float sunElevation, bool isRising = false)
        {
            SkyGradientPalette twilight = isRising ? SunrisePalette : SunsetPalette;
            if (sunElevation < 0f)
            {
                float t = SmoothStep(-0.22f, 0f, sunElevation);
                return SkyGradientPalette.Lerp(NightPalette, twilight, t);
            }


            float dayT = SmoothStep(0f, 0.28f, sunElevation);
            return SkyGradientPalette.Lerp(twilight, DayPalette, dayT);
        }


        /// <summary>
        /// Blends a source sky color toward a stylized target and lifts perceptual chroma to prevent muddy grays.
        /// </summary>
        /// <remarks>Pre: none. Post: RGB channels clamped to [0, 1], alpha preserved from source. Side effects: none.</remarks>
        public static Color EnhanceStylizedChroma(Color source, Color target, float blendWeight, float chromaBoost)
        {
            Color blended = Color.Lerp(source, target, math.saturate(blendWeight));
            float luma = 0.2126f * blended.r + 0.7152f * blended.g + 0.0722f * blended.b;
            float r = math.saturate(luma + (blended.r - luma) * chromaBoost);
            float g = math.saturate(luma + (blended.g - luma) * chromaBoost);
            float b = math.saturate(luma + (blended.b - luma) * chromaBoost);
            return new Color(r, g, b, source.a);
        }


        private void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += OnBeginCamera;
        }


        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
        }


        private void OnBeginCamera(ScriptableRenderContext context, Camera camera)
        {
            if (_root == null || _material == null || camera == null)
            {
                return;
            }


            Color srcZenith = Shader.GetGlobalColor(SkyZenithId);
            Color srcHorizon = Shader.GetGlobalColor(SkyHorizonId);
            // Preserve contract: when AtmosphereDriver has not written globals, sky stays untouched (black).
            if (srcZenith.maxColorComponent <= 0.0001f && srcHorizon.maxColorComponent <= 0.0001f)
            {
                return;
            }


            // Avoid compounding across multiple cameras or repeated frames without fresh AtmosphereDriver writes.
            if (_hasGraded && ColorClose(srcZenith, _lastGradedZenith) && ColorClose(srcHorizon, _lastGradedHorizon))
            {
                return;
            }


            // Preserve DungeonAtmosphere interior fog: when zenith == horizon == mood.Fog, outdoorWeight fades to 0.
            float skyDelta = math.abs(srcZenith.r - srcHorizon.r)
                           + math.abs(srcZenith.g - srcHorizon.g)
                           + math.abs(srcZenith.b - srcHorizon.b);
            float outdoorWeight = math.saturate(skyDelta * 5f);
            if (outdoorWeight <= 0.001f)
            {
                return;
            }


            float sunElevation = ComputeSunElevation(camera, srcZenith);
            if (_hasPrevElevation)
            {
                float deltaE = sunElevation - _prevSunElevation;
                if (deltaE > 0.0002f)
                {
                    _isRising = true;
                }
                else if (deltaE < -0.0002f)
                {
                    _isRising = false;
                }
            }


            _prevSunElevation = sunElevation;
            _hasPrevElevation = true;


            SkyGradientPalette palette = EvaluatePalette(sunElevation, _isRising);
            _currentPalette = palette;


            float w = StylizedBlendWeight * outdoorWeight;
            Color zenith = EnhanceStylizedChroma(srcZenith, palette.Zenith, w, ZenithChromaBoost);
            Color horizonTarget = Color.Lerp(palette.Horizon, palette.MidSky, HorizonMidInfusion);
            Color horizon = EnhanceStylizedChroma(srcHorizon, horizonTarget, w, HorizonChromaBoost);
            Color mid = Color.Lerp(Color.Lerp(srcHorizon, srcZenith, 0.45f), palette.MidSky, math.saturate(w * 1.35f));


            Shader.SetGlobalColor(SkyZenithId, zenith);
            Shader.SetGlobalColor(SkyMidId, mid);
            Shader.SetGlobalColor(SkyHorizonId, horizon);
            _material.SetColor(SkyMidId, mid);


            Color srcSun = Shader.GetGlobalColor(SunColorId);
            if (srcSun.maxColorComponent > 0.0001f)
            {
                Color sun = EnhanceStylizedChroma(srcSun, palette.SunGlow, w * 0.75f, SunChromaBoost);
                Shader.SetGlobalColor(SunColorId, sun);
            }


            _lastGradedZenith = zenith;
            _lastGradedHorizon = horizon;
            _hasGraded = true;
        }


        private float ComputeSunElevation(Camera camera, Color srcZenith)
        {
            Light sun = RenderSettings.sun;
            if (sun != null)
            {
                float3 sunDir = -(float3)sun.transform.forward;
                float3 cam = camera.transform.position;
                if (_planet.Radius > 0f && math.distance(cam, _planet.Center) >= _planet.Radius * 0.5f)
                {
                    float3 up = _planet.ToDirection(cam);
                    return math.dot(up, sunDir);
                }


                return sunDir.y;
            }


            return math.clamp(srcZenith.grayscale * 2.2f - 0.35f, -0.5f, 0.8f);
        }


        private void OnDestroy()
        {
            if (_root != null)
            {
                Destroy(_root);
            }


            Destroy(_mesh);
            Destroy(_material);
        }


        private static float SmoothStep(float edge0, float edge1, float x)
        {
            float t = math.saturate((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }


        private static bool ColorClose(Color a, Color b)
        {
            return math.abs(a.r - b.r) <= 0.0001f
                && math.abs(a.g - b.g) <= 0.0001f
                && math.abs(a.b - b.b) <= 0.0001f;
        }


        // A unit box is enough: the fragment shader only uses each pixel's direction from the camera.
        private static Mesh BuildBox(float boundsExtent)
        {
            var vertices = new Vector3[8];
            for (int k = 0; k < 8; k++)
            {
                vertices[k] = new Vector3((k & 1) == 0 ? -1f : 1f, (k & 2) == 0 ? -1f : 1f, (k & 4) == 0 ? -1f : 1f);
            }


            var mesh = new Mesh { name = "SkyBox" };
            mesh.vertices = vertices;
            mesh.triangles = new[]
            {
                0, 2, 1, 1, 2, 3, 4, 5, 6, 5, 7, 6, 0, 1, 4, 1, 5, 4,
                2, 6, 3, 3, 6, 7, 0, 4, 2, 2, 4, 6, 1, 3, 5, 3, 7, 5,
            };
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * boundsExtent);
            if (Application.isPlaying)
            {
                mesh.UploadMeshData(true);
            }
            return mesh;
        }
    }
}