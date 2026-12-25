using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Cosmimera.Planet;
using Unity.Mathematics;
using UnityEngine;


namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// D0 night sky (P1-08 星空): a star shell that fades in when the local sun sets and turns with the sun.
    /// REQ: docs/roadmap/phase-1.md P1-08; vision.md (遠景靠天空維持開闊感).
    /// PA-24: Upgraded to Clash Royale / anime jewel-sparkle 4-class spectral contrast, diagonal Milky Way core
    /// structure, and 4-tier magnitude/size hierarchy with zero extra draw calls, VRAM, or runtime GC.
    /// </summary>
    /// <remarks>
    /// Pre: Configure once. Post: the star layout depends only on the seed; the shell is centred on the camera every
    /// frame (stars at infinity, no parallax) and visible only where the sun is below the local horizon.
    /// Why not a skybox: Unity skyboxes assume world +Y is up, which is false on the sphere (see AtmosphereDriver).
    /// Why rotate with the sun: the demo spins the sun about the pole instead of spinning the planet, so the stars must
    /// share that rotation or they would appear fixed to the ground while the sun moves.
    /// Side effects: creates one root GameObject ("Stars") with a mesh and a material instance; destroys them with itself.
    /// </remarks>
    public sealed class StarField : MonoBehaviour
    {
        /// <summary>Number of star quads in the shell.</summary>
        public const int StarCount = 1200;


        // Fraction of the far plane: inside it so the shell is never clipped, far enough that terrain occludes it.
        private const float ShellFraction = 0.9f;
        private const ulong Stream = 0x57A25ul;
        private static readonly int VisibilityId = Shader.PropertyToID("_Visibility");


        // PA-24: Tilted Milky Way plane normal (approx. 35 deg) and luminous galactic core direction inside the plane.
        private static readonly float3 GalacticNormal = math.normalize(new float3(0.57f, 0.82f, 0f));
        private static readonly float3 GalacticCoreDir = math.normalize(new float3(0.82f, -0.57f, 0.42f));


        private Camera _camera;
        private Light _sun;
        private PlanetConfig _planet;
        private Quaternion _sunStart;
        private Transform _shell;
        private MeshRenderer _shellRenderer;
        private Material _material;
        private Mesh _mesh;
        private float _visibility;
#if UNITY_EDITOR || UNITY_INCLUDE_TESTS
        internal static bool KeepMeshReadableForTests;
#endif


        /// <summary>Current star opacity in [0, 1] (0 in daylight). For tests and debugging.</summary>
        /// <remarks>Pre: none. Post: 0 &lt;= result &lt;= 1. Side effects: none.</remarks>
        public float Visibility => _visibility;


        /// <summary>The star shell's transform (null before Configure). For tests.</summary>
        /// <remarks>Pre: none. Post: after Configure, non-null until this component is destroyed. Side effects: none.</remarks>
        public Transform Shell => _shell;


        /// <summary>Builds the shell and starts following <paramref name="camera"/>.</summary>
        /// <remarks>
        /// Pre: camera, sun, shader non-null; called once.
        /// Post: a "Stars" renderer exists with <see cref="StarCount"/> quads.
        /// Side effects: allocates a mesh and a material.
        /// </remarks>
        public void Configure(Camera camera, Light sun, in PlanetConfig planet, ulong seed, Shader shader)
        {
            Contract.Requires(camera != null && sun != null && shader != null, "camera, sun and shader required");
            Contract.Requires(_shell == null, "StarField.Configure called twice");
            _camera = camera;
            _sun = sun;
            _planet = planet;
            _sunStart = sun.transform.rotation;
            _mesh = BuildMesh(seed);
            _material = new Material(shader);
            // Not parented under this component: ScatterField treats every child of the run object as a scatter root.
            var go = new GameObject("Stars");
            go.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = _material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            _shellRenderer = r;
            _shell = go.transform;
        }


        private void LateUpdate()
        {
            if (_shell == null)
            {
                return;
            }


            float3 cam = _camera.transform.position;
            _shell.SetPositionAndRotation(cam, _sun.transform.rotation * Quaternion.Inverse(_sunStart));
            _shell.localScale = Vector3.one * (_camera.farClipPlane * ShellFraction);
            if (math.distance(cam, _planet.Center) < _planet.Radius * 0.5f)
            {
                return; // same guard as AtmosphereDriver: no local up before the camera is placed
            }


            float3 up = _planet.ToDirection(cam);
            float e = math.dot(up, -(float3)_sun.transform.forward); // sin(sun elevation)
            // Stars appear through civil dusk (e from +0.1 down to -0.15), matching AtmosphereDriver's night ramp.
            _visibility = math.saturate((0.1f - e) / 0.25f);
            // PA-07-03: Cached property ID + skip daytime 1,200-quad submission when stars are invisible.
            _material.SetFloat(VisibilityId, _visibility);
            if (_shellRenderer != null)
            {
                bool show = _visibility > 0.001f;
                if (_shellRenderer.enabled != show)
                {
                    _shellRenderer.enabled = show;
                }
            }
        }


        private void OnEnable()
        {
            UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering += OnBeginCamera;
        }


        private void OnDisable()
        {
            UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
        }


        // FENCE: Cinemachine moves the camera later in LateUpdate than this component, so the LateUpdate placement
        //   lags one frame (~5 cm at walking speed, measured in RunSessionSmokeTests) and stars would swim. Re-pinning
        //   just before the camera renders removes the lag. · Verify: delete this, walk at night, watch stars jitter.
        //   · Ref: docs/roadmap/log/phase-1.md P1-08 handoff 2026-11-09.
        private void OnBeginCamera(UnityEngine.Rendering.ScriptableRenderContext context, Camera camera)
        {
            if (_shell != null && camera == _camera)
            {
                _shell.position = camera.transform.position;
            }
        }


        private void OnDestroy()
        {
            if (_shell != null)
            {
                Destroy(_shell.gameObject);
            }


            Destroy(_mesh);
            Destroy(_material);
        }


        private static Mesh BuildMesh(ulong seed)
        {
            var rng = new Pcg32(seed, Stream);
            var vertices = new Vector3[StarCount * 4];
            var colors = new Color[StarCount * 4];
            var uvs = new Vector2[StarCount * 4];
            var indices = new int[StarCount * 6];
            for (int s = 0; s < StarCount; s++)
            {
                // Uniform on the unit sphere (Archimedes: uniform z and longitude).
                float z = rng.NextFloat() * 2f - 1f;
                float phi = rng.NextFloat() * 2f * math.PI;
                float rxy = math.sqrt(math.max(0f, 1f - z * z));
                var dir = new float3(rxy * math.cos(phi), rxy * math.sin(phi), z);
                float3 helper = math.abs(dir.y) < 0.9f ? new float3(0f, 1f, 0f) : new float3(1f, 0f, 0f);
                float3 t1 = math.normalize(math.cross(dir, helper));
                float3 t2 = math.cross(dir, t1);


                // PA-24: Diagonal Milky Way veil + concentrated galactic core glow (smoothstep falloff).
                float planeDist = math.abs(math.dot(dir, GalacticNormal));
                float bandRaw = math.saturate(1f - planeDist / 0.30f);
                float band = bandRaw * bandRaw * (3f - 2f * bandRaw);
                float coreRaw = math.saturate(1f - planeDist / 0.13f);
                float coreAzimuth = math.saturate(0.5f + 0.5f * math.dot(dir, GalacticCoreDir));
                float core = coreRaw * coreRaw * (0.45f + 0.55f * coreAzimuth * coreAzimuth);


                // PA-24: 4-tier jewel magnitude & size hierarchy (micro stardust -> field -> constellation -> hero beacons).
                float u = rng.NextFloat();
                float tint = rng.NextFloat();
                float facetAngle = rng.NextFloat() * (0.5f * math.PI);


                float b;
                float size;
                float heroFactor = 0f;
                if (u >= 0.95f)
                {
                    // Tier 4: Hero jewel beacons (top 5%) — crisp 45-deg diamond facet orientation & radiant presence.
                    float tierT = (u - 0.95f) / 0.05f;
                    b = 0.88f + 0.12f * tierT;
                    size = 0.0046f + 0.0022f * tierT;
                    heroFactor = 1f;
                    facetAngle = 0.25f * math.PI;
                }
                else if (u >= 0.80f)
                {
                    // Tier 3: Bright constellation stars (15%) — clear landmark cadence across the dome.
                    float tierT = (u - 0.80f) / 0.15f;
                    b = 0.56f + 0.28f * tierT;
                    size = 0.0030f + 0.0014f * tierT;
                    heroFactor = 0.45f * tierT;
                }
                else if (u >= 0.42f)
                {
                    // Tier 2: Mid-field crystalline stars (38%).
                    float tierT = (u - 0.42f) / 0.38f;
                    b = 0.26f + 0.26f * tierT;
                    size = 0.0019f + 0.0009f * tierT + 0.0003f * band;
                }
                else
                {
                    // Tier 1: Fine stardust & Milky Way powder (42%) — delicate outside, shimmering inside core.
                    float tierT = u / 0.42f;
                    b = 0.14f + 0.14f * tierT + 0.24f * core;
                    size = 0.0011f + 0.0007f * tierT + 0.0004f * core;
                }


                // Rotate tangent basis deterministically for faceted sparkle variation without adding geometry.
                float cosA = math.cos(facetAngle);
                float sinA = math.sin(facetAngle);
                float3 rt1 = t1 * cosA + t2 * sinA;
                float3 rt2 = -t1 * sinA + t2 * cosA;


                // PA-24: High-contrast 4-class jewel spectral palette (Sky-Cyan, Warm Gold, Pink-Violet, Diamond White).
                float lum = math.saturate(b * (1f + 0.24f * band + 0.30f * core) + 0.08f * heroFactor);
                Color spec;
                if (tint < 0.30f)
                {
                    // Class 1: Sky-cyan / sapphire jewel — deeper electric cyan on hero stars and galactic core.
                    float boost = math.saturate(0.5f * heroFactor + 0.6f * core);
                    spec = new Color(
                        math.lerp(0.60f, 0.48f, boost),
                        math.lerp(0.86f, 0.92f, boost),
                        1.00f,
                        1f);
                }
                else if (tint < 0.58f)
                {
                    // Class 2: Warm royal gold — radiant Clash Royale champagne-amber on hero beacons & core.
                    float boost = math.saturate(0.6f * heroFactor + 0.5f * core);
                    spec = new Color(
                        1.00f,
                        math.lerp(0.90f, 0.84f, boost),
                        math.lerp(0.62f, 0.42f, boost),
                        1f);
                }
                else if (tint < 0.80f)
                {
                    // Class 3: Pink-violet amethyst — shifts toward vivid sakura-magenta inside the Milky Way core.
                    float boost = math.saturate(0.55f * heroFactor + 0.7f * core);
                    spec = new Color(
                        math.lerp(0.94f, 1.00f, boost),
                        math.lerp(0.74f, 0.64f, boost),
                        math.lerp(1.00f, 0.94f, boost),
                        1f);
                }
                else
                {
                    // Class 4: Crisp diamond prism white with cool aqua-pearl veil in the diagonal Milky Way band.
                    spec = new Color(
                        0.97f - 0.08f * band,
                        0.98f - 0.01f * band,
                        1.00f,
                        1f);
                }


                var c = new Color(lum * spec.r, lum * spec.g, lum * spec.b, 1f);


                int v = s * 4;
                vertices[v] = (Vector3)(dir + (-rt1 - rt2) * size);
                vertices[v + 1] = (Vector3)(dir + (rt1 - rt2) * size);
                vertices[v + 2] = (Vector3)(dir + (rt1 + rt2) * size);
                vertices[v + 3] = (Vector3)(dir + (-rt1 + rt2) * size);
                uvs[v] = new Vector2(-1f, -1f);
                uvs[v + 1] = new Vector2(1f, -1f);
                uvs[v + 2] = new Vector2(1f, 1f);
                uvs[v + 3] = new Vector2(-1f, 1f);
                colors[v] = colors[v + 1] = colors[v + 2] = colors[v + 3] = c;
                int i = s * 6;
                indices[i] = v;
                indices[i + 1] = v + 1;
                indices[i + 2] = v + 2;
                indices[i + 3] = v;
                indices[i + 4] = v + 2;
                indices[i + 5] = v + 3;
            }


            var mesh = new Mesh { name = "StarShell" };
            mesh.vertices = vertices;
            mesh.colors = colors;
            mesh.uv = uvs;
            mesh.triangles = indices;
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 2.2f);
            if (Application.isPlaying
#if UNITY_EDITOR || UNITY_INCLUDE_TESTS
                && !KeepMeshReadableForTests
#endif
               )
            {
                mesh.UploadMeshData(true);
            }
            return mesh;
        }
    }
}