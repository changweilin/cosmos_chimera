using Cosmimera.Core.Contracts;
using Cosmimera.Planet;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;


namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// Diving visuals (P3-23, planet-world.md 潛水視覺): the splash and screen change when the camera crosses the
    /// surface, a tinted and vignetted view underwater, rising bubbles, drifting motes and slanting light shafts.
    /// Fog, light and the surface seen from below are driven elsewhere (AtmosphereDriver.SetUnderwater, ToonWater).
    /// </summary>
    /// <remarks>Presentation only: nothing here feeds the dive rules (FieldUtilityRules / SphericalCharacter).</remarks>
    internal sealed class UnderwaterView
    {
        private const float WaterIndex = 1.33f;
        private const float BreathIntervalS = 3.4f;


        private static readonly int UnderwaterId = Shader.PropertyToID("_CosmiUnderwater");


        // PA-23: High-saturation Clash Royale / Supercell underwater depth palette (crystal shallow turquoise -> Caribbean cerulean -> royal sapphire).
        private static readonly Color ShallowFilterColor = new Color(0.56f, 0.98f, 0.96f);
        private static readonly Color MidFilterColor = new Color(0.30f, 0.80f, 0.98f);
        private static readonly Color DeepFilterColor = new Color(0.16f, 0.40f, 0.88f);
        private static readonly Color ShallowVignetteColor = new Color(0.02f, 0.16f, 0.28f);
        private static readonly Color DeepVignetteColor = new Color(0.01f, 0.05f, 0.18f);
        private static readonly Color HeroBubbleColor = new Color(0.98f, 1.00f, 1.00f, 0.92f);
        private static readonly Color MicroBubbleColor = new Color(0.74f, 0.97f, 1.00f, 0.82f);
        private static readonly Color SunlitCausticMote = new Color(1.00f, 0.99f, 0.84f, 0.62f);
        private static readonly Color DeepAquaMote = new Color(0.46f, 0.88f, 1.00f, 0.44f);
        private static readonly Color SplashFoamColor = new Color(1.00f, 0.99f, 0.94f, 0.94f);
        private static readonly Color SplashAquaColor = new Color(0.70f, 0.96f, 1.00f, 0.86f);


        private readonly Transform _root;
        private readonly Material _bubbleMat;
        private readonly Material _moteMat;
        private readonly Material _shaftMat;
        private readonly VolumeProfile _profile;
        private readonly Volume _volume;
        private readonly LensDistortion _lens;
        private readonly ColorAdjustments _grade;
        private readonly Vignette _vignette;
        private readonly ParticleSystem _bubbles;
        private readonly ParticleSystem _motes;
        private readonly ParticleSystem _shafts;
        private readonly ParticleSystem _splash;
        private Pcg32Rng _rng;
        private bool _submerged;
        private bool _started;
        private float _weight;
        private float _pulse;
        private float _breath;
        private float _moteDebt;
        private float _shaftDebt;
        private Vector4 _lastUnderwaterVec;
        private bool _hasUnderwaterVec;
        private float3 _lastForceUp;
        private bool _hasForce;


        /// <summary>Whether the camera was under the surface at the last tick.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        internal bool Submerged => _submerged;


        /// <summary>Screen-effect weight 0..1 (eases in and out over a few frames).</summary>
        /// <remarks>Pre: none. Post: in [0, 1]. Side effects: none.</remarks>
        internal float Weight => _weight;


        /// <summary>Creates the emitters and the underwater post-process volume under <paramref name="parent"/>.</summary>
        /// <remarks>
        /// Pre: parent non-null. Post: nothing visible until a tick finds the camera under water.
        /// Side effects: GameObjects, three materials, one volume profile.
        /// </remarks>
        internal UnderwaterView(Transform parent)
        {
            Contract.Requires(parent != null, "parent required");
            _rng = new Pcg32Rng(0x0D1E_9A23_B0B1_E501UL, 0x94D0_49BB_1331_11EBUL);
            _root = new GameObject("Underwater").transform;
            _root.SetParent(parent, false);
            _bubbleMat = new Material(Resources.Load<Shader>("Bubble"));
            _moteMat = new Material(Resources.Load<Shader>("WeatherMote"));
            _shaftMat = new Material(Resources.Load<Shader>("LightShaft"));


            _profile = ScriptableObject.CreateInstance<VolumeProfile>();
            _grade = _profile.Add<ColorAdjustments>(true);
            _grade.colorFilter.Override(ShallowFilterColor);
            // PA-23: Vibrant high-saturation cartoon clarity instead of muddy negative saturation.
            _grade.saturation.Override(14f);
            _grade.contrast.Override(10f);
            _vignette = _profile.Add<Vignette>(true);
            _vignette.intensity.Override(0.26f);
            _vignette.smoothness.Override(0.58f);
            _vignette.color.Override(ShallowVignetteColor);
            _lens = _profile.Add<LensDistortion>(true);
            _lens.intensity.Override(0f);
            var volumeGo = new GameObject("Underwater volume");
            volumeGo.transform.SetParent(_root, false);
            _volume = volumeGo.AddComponent<Volume>();
            _volume.isGlobal = true;
            // Above the run's own grading volume, so the water tint is not undone by it.
            _volume.priority = 10f;
            _volume.weight = 0f;
            _volume.sharedProfile = _profile;


            _bubbles = Emitter("Bubbles", _bubbleMat, 300, 4f, new Color(0.88f, 0.98f, 1f, 0.88f), 0.045f, 0.18f,
                BuildBubbleCurve(), BuildBubbleGradient());
            var wobble = _bubbles.noise;
            wobble.enabled = true;
            wobble.strength = 0.65f;
            wobble.frequency = 1.25f;


            _motes = Emitter("Motes", _moteMat, 400, 8.5f, new Color(0.86f, 0.98f, 0.94f, 0.52f), 0.03f, 0.095f,
                BuildCausticPulseCurve(), BuildCausticMoteGradient());
            var drift = _motes.noise;
            drift.enabled = true;
            drift.strength = 0.16f;
            drift.frequency = 0.34f;


            _shafts = Emitter("Light shafts", _shaftMat, 60, 8f, new Color(0.86f, 0.98f, 1f, 0.78f), 1.05f, 2.35f,
                BuildShaftCurve(), BuildShaftGradient());
            var stretch = _shafts.GetComponent<ParticleSystemRenderer>();
            stretch.renderMode = ParticleSystemRenderMode.Stretch;
            stretch.lengthScale = 9.5f;
            stretch.velocityScale = 0f;


            _splash = Emitter("Surface splash", _moteMat, 200, 1.05f, SplashFoamColor, 0.08f, 0.32f,
                BuildSplashCurve(), BuildSplashGradient());
        }


        /// <summary>Releases the materials and the volume profile.</summary>
        /// <remarks>Pre: none. Post: assets destroyed; the underwater global cleared. Side effects: destroys assets.</remarks>
        internal void Dispose()
        {
            Object.Destroy(_bubbleMat);
            Object.Destroy(_moteMat);
            Object.Destroy(_shaftMat);
            Object.Destroy(_profile);
            Shader.SetGlobalVector(UnderwaterId, Vector4.zero);
        }


        /// <summary>Draws this frame's diving effects.</summary>
        /// <remarks>
        /// Pre: camera non-null; dt ≥ 0; daylight in [0, 1]; toSun unit; seaRadiusM = planet radius + sea level, or 0
        ///      where there is no water sea (indoors, lava): then nothing is drawn and caustics are off.
        /// Post: Submerged == cameraDepthM > 0 (with a sea); crossing the surface either way splashes and pulses the
        ///       lens once; shafts only by day and shallower than 30 m.
        /// Side effects: particle state, the volume's weight, the _CosmiUnderwater global.
        /// </remarks>
        internal void Tick(float dt, in PlanetConfig planet, Transform camera, float3 player, float cameraDepthM,
            float seaRadiusM, float3 toSun, float daylight)
        {
            Contract.Requires(camera != null && dt >= 0f && daylight >= 0f && daylight <= 1f, "camera required; dt >= 0; daylight in [0,1]");
            bool submerged = seaRadiusM > 0f && cameraDepthM > 0f;
            float3 eye = camera.position;
            float3 up = planet.ToDirection(eye);
            if (_started && submerged != _submerged && seaRadiusM > 0f) Cross(planet, camera, up, submerged);
            _started = true;
            _submerged = submerged;
            var underwaterVec = new Vector4(submerged ? 1f : 0f, math.max(0f, cameraDepthM), seaRadiusM, 0f);
            if (!_hasUnderwaterVec || underwaterVec != _lastUnderwaterVec)
            {
                _lastUnderwaterVec = underwaterVec;
                _hasUnderwaterVec = true;
                Shader.SetGlobalVector(UnderwaterId, underwaterVec);
            }


            if (!submerged && _weight <= 1e-5f && _pulse <= 0f)
            {
                if (_weight != 0f)
                {
                    _weight = 0f;
                    _volume.weight = 0f;
                }


                if (_lens.intensity.value != 0f)
                {
                    _lens.intensity.value = 0f;
                }


                bool anyParticles = _bubbles.particleCount > 0 || _motes.particleCount > 0 || _splash.particleCount > 0;
                if (anyParticles && (!_hasForce || math.distancesq(up, _lastForceUp) > 1e-10f))
                {
                    SyncForces(up);
                }


                return;
            }


            _weight = math.lerp(_weight, submerged ? 1f : 0f, math.saturate(dt * 9f));
            _pulse = math.max(0f, _pulse - dt * 2.2f);
            _volume.weight = _weight;
            // A wobble as water closes over the lens (or runs off it), easing out.
            _lens.intensity.value = -0.45f * _pulse * math.sin(_pulse * 18f);
            float deep = math.pow(math.saturate(cameraDepthM / 35f), 0.85f);
            // PA-04 + PA-23: Vibrant shallow turquoise -> Caribbean cerulean -> deep royal sapphire clarity.
            _grade.colorFilter.value = deep < 0.45f
                ? Color.Lerp(ShallowFilterColor, MidFilterColor, deep / 0.45f)
                : Color.Lerp(MidFilterColor, DeepFilterColor, (deep - 0.45f) / 0.55f);
            _grade.saturation.value = math.lerp(14f, 4f, deep);
            _grade.contrast.value = math.lerp(10f, 14f, deep);
            _vignette.intensity.value = math.lerp(0.26f, 0.44f, deep);
            _vignette.color.value = Color.Lerp(ShallowVignetteColor, DeepVignetteColor, deep);
            if (!_hasForce || math.distancesq(up, _lastForceUp) > 1e-10f)
            {
                SyncForces(up);
            }


            if (!submerged) return;


            _breath -= dt;
            if (_breath <= 0f)
            {
                _breath = BreathIntervalS * _rng.Range(0.8f, 1.2f);
                EmitBubbleCluster(player + up * 1.6f, up * 0.65f, 6 + _rng.RangeInt(0, 6), 0.16f, 0.58f);
            }


            _moteDebt += dt * 40f;
            float causticBright = math.saturate(daylight * (1f - deep * 0.72f));
            var emit = new ParticleSystem.EmitParams();
            while (_moteDebt >= 1f)
            {
                _moteDebt -= 1f;
                bool isCausticGlint = _rng.NextFloat() < (0.28f + 0.32f * causticBright);
                emit.position = eye + _rng.InsideUnitSphere() * 10f;
                emit.velocity = up * _rng.Range(-0.03f, 0.06f);
                emit.startSize = isCausticGlint ? _rng.Range(0.055f, 0.105f) : _rng.Range(0.025f, 0.060f);
                emit.startColor = isCausticGlint
                    ? Color.Lerp(DeepAquaMote, SunlitCausticMote, 0.35f + 0.65f * causticBright)
                    : DeepAquaMote;
                _motes.Emit(emit, 1);
            }


            float3 down = Refracted(-toSun, up);
            float shaftRate = math.lengthsq(down) > 0f ? 5f * math.saturate((daylight - 0.15f) / 0.5f) * (1f - math.saturate(cameraDepthM / 30f)) : 0f;
            _shaftDebt += dt * shaftRate;
            if (_shaftDebt >= 1f)
            {
                float surfaceAbove = math.max(0f, cameraDepthM) - 0.6f;
                PlanetFrame frame = PlanetFrame.FromUp(up);
                var shaftEmit = new ParticleSystem.EmitParams();
                while (_shaftDebt >= 1f)
                {
                    _shaftDebt -= 1f;
                    float2 spot = _rng.InsideUnitCircle() * 12f;
                    // Centred a few metres down the ray, so the beam spans from just under the surface into the depth.
                    shaftEmit.position = eye + up * surfaceAbove + frame.East * spot.x + frame.North * spot.y + down * 6f;
                    // Shafts hang along the refracted sun ray; the tiny speed only orients the stretched billboard.
                    shaftEmit.velocity = down * 0.02f;
                    _shafts.Emit(shaftEmit, 1);
                }
            }
        }


        // Splash on the surface above the camera, and a cloud of bubbles across the view on the way in.
        private void Cross(in PlanetConfig planet, Transform camera, float3 up, bool goingDown)
        {
            if (!_hasForce || math.distancesq(up, _lastForceUp) > 1e-10f)
            {
                SyncForces(up);
            }


            _pulse = 1f;
            float3 eye = camera.position;
            float3 surface = eye + up * (goingDown ? 0.4f : -0.2f);
            EmitSplashCluster(surface, up * 3.3f, 50, 1.55f, 2.4f);
            if (!goingDown) return;
            float3 ahead = (float3)camera.forward * 1.2f;
            EmitBubbleCluster(eye + ahead - up * 0.3f, up * 1.25f, 70, 0.7f, 1.15f);
        }


        private void SyncForces(float3 up)
        {
            SetForce(_bubbles, up * 1.6f);
            SetForce(_motes, float3.zero);
            SetForce(_splash, -up * 9.81f);
            _lastForceUp = up;
            _hasForce = true;
        }


        private void EmitBubbleCluster(float3 at, float3 velocity, int count, float spread, float jitter)
        {
            var emit = new ParticleSystem.EmitParams();
            for (int i = 0; i < count; i++)
            {
                // PA-23: Sculpted bubble cluster — 25% crisp hero pearl bubbles + 75% lively aqua satellite pearls.
                bool isHero = (i % 4) == 0;
                emit.position = at + _rng.InsideUnitSphere() * (isHero ? spread * 0.65f : spread);
                emit.velocity = velocity * _rng.Range(isHero ? 0.85f : 0.58f, isHero ? 1.25f : 1.15f)
                    + _rng.InsideUnitSphere() * jitter;
                emit.startSize = isHero ? _rng.Range(0.12f, 0.20f) : _rng.Range(0.04f, 0.10f);
                emit.startColor = isHero ? HeroBubbleColor : MicroBubbleColor;
                _bubbles.Emit(emit, 1);
            }
        }


        private void EmitSplashCluster(float3 at, float3 velocity, int count, float spread, float jitter)
        {
            var emit = new ParticleSystem.EmitParams();
            for (int i = 0; i < count; i++)
            {
                bool isFoamCrest = _rng.NextFloat() < 0.58f;
                emit.position = at + _rng.InsideUnitSphere() * spread;
                emit.velocity = velocity * _rng.Range(0.62f, 1.24f) + _rng.InsideUnitSphere() * jitter;
                emit.startSize = isFoamCrest ? _rng.Range(0.11f, 0.30f) : _rng.Range(0.07f, 0.22f);
                emit.startColor = isFoamCrest ? SplashFoamColor : SplashAquaColor;
                _splash.Emit(emit, 1);
            }
        }


        // Snell refraction of a downward ray through a flat surface; zero when the sun is below the horizon.
        private static float3 Refracted(float3 incident, float3 up)
        {
            float cosIn = -math.dot(up, incident);
            if (cosIn <= 0.02f) return float3.zero;
            float eta = 1f / WaterIndex;
            float k = 1f - eta * eta * (1f - cosIn * cosIn);
            return math.normalize(eta * incident + (eta * cosIn - math.sqrt(k)) * up);
        }


        private static void SetForce(ParticleSystem ps, float3 f)
        {
            var force = ps.forceOverLifetime;
            force.x = new ParticleSystem.MinMaxCurve(f.x);
            force.y = new ParticleSystem.MinMaxCurve(f.y);
            force.z = new ParticleSystem.MinMaxCurve(f.z);
        }


        private static AnimationCurve BuildBubbleCurve() => new AnimationCurve(
            new Keyframe(0.00f, 0.35f),
            new Keyframe(0.14f, 1.12f),
            new Keyframe(0.45f, 0.92f),
            new Keyframe(0.74f, 1.08f),
            new Keyframe(1.00f, 0.14f));


        private static AnimationCurve BuildCausticPulseCurve() => new AnimationCurve(
            new Keyframe(0.00f, 0.12f),
            new Keyframe(0.20f, 1.08f),
            new Keyframe(0.48f, 0.58f),
            new Keyframe(0.76f, 1.14f),
            new Keyframe(1.00f, 0.00f));


        private static AnimationCurve BuildShaftCurve() => new AnimationCurve(
            new Keyframe(0.00f, 0.72f),
            new Keyframe(0.35f, 1.08f),
            new Keyframe(0.72f, 0.94f),
            new Keyframe(1.00f, 0.65f));


        private static AnimationCurve BuildSplashCurve() => new AnimationCurve(
            new Keyframe(0.00f, 0.35f),
            new Keyframe(0.12f, 1.16f),
            new Keyframe(0.58f, 0.86f),
            new Keyframe(1.00f, 0.08f));


        private static Gradient BuildBubbleGradient()
        {
            var g = new Gradient();
            g.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(0.98f, 1.00f, 1.00f), 0.00f),
                    new GradientColorKey(new Color(0.74f, 0.96f, 1.00f), 0.52f),
                    new GradientColorKey(new Color(0.42f, 0.78f, 1.00f), 1.00f)
                },
                new[]
                {
                    new GradientAlphaKey(0.00f, 0.00f),
                    new GradientAlphaKey(1.00f, 0.10f),
                    new GradientAlphaKey(0.92f, 0.75f),
                    new GradientAlphaKey(0.00f, 1.00f)
                });
            return g;
        }


        private static Gradient BuildCausticMoteGradient()
        {
            var g = new Gradient();
            // PA-04 + PA-23: Crisp sunlit caustic aqua-gold glint -> turquoise mid -> sapphire deep fade.
            g.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1.00f, 0.98f, 0.84f), 0.00f),
                    new GradientColorKey(new Color(0.56f, 0.98f, 0.96f), 0.45f),
                    new GradientColorKey(new Color(0.24f, 0.66f, 0.96f), 1.00f)
                },
                new[]
                {
                    new GradientAlphaKey(0.00f, 0.00f),
                    new GradientAlphaKey(1.00f, 0.14f),
                    new GradientAlphaKey(0.90f, 0.72f),
                    new GradientAlphaKey(0.00f, 1.00f)
                });
            return g;
        }


        private static Gradient BuildShaftGradient()
        {
            var g = new Gradient();
            g.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1.00f, 0.99f, 0.86f), 0.00f),
                    new GradientColorKey(new Color(0.62f, 0.96f, 1.00f), 0.50f),
                    new GradientColorKey(new Color(0.26f, 0.68f, 0.96f), 1.00f)
                },
                new[]
                {
                    new GradientAlphaKey(0.00f, 0.00f),
                    new GradientAlphaKey(0.95f, 0.18f),
                    new GradientAlphaKey(0.85f, 0.68f),
                    new GradientAlphaKey(0.00f, 1.00f)
                });
            return g;
        }


        private static Gradient BuildSplashGradient()
        {
            var g = new Gradient();
            g.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1.00f, 0.99f, 0.92f), 0.00f),
                    new GradientColorKey(new Color(0.76f, 0.98f, 1.00f), 0.32f),
                    new GradientColorKey(new Color(0.32f, 0.64f, 0.94f), 1.00f)
                },
                new[]
                {
                    new GradientAlphaKey(0.00f, 0.00f),
                    new GradientAlphaKey(1.00f, 0.08f),
                    new GradientAlphaKey(0.84f, 0.56f),
                    new GradientAlphaKey(0.00f, 1.00f)
                });
            return g;
        }


        private ParticleSystem Emitter(string name, Material material, int max, float life, Color color,
            float minSize, float maxSize, AnimationCurve sizeCurve, Gradient colorGradient)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_root, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = max;
            main.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.6f, life);
            main.startColor = color;
            main.startSize = new ParticleSystem.MinMaxCurve(minSize, maxSize);
            main.gravityModifier = 0f;
            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;
            var force = ps.forceOverLifetime;
            force.enabled = true;
            force.space = ParticleSystemSimulationSpace.World;
            var sizeOverLife = ps.sizeOverLifetime;
            sizeOverLife.enabled = true;
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);
            var fade = ps.colorOverLifetime;
            fade.enabled = true;
            fade.color = colorGradient;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            ps.Play();
            return ps;
        }


        private struct Pcg32Rng
        {
            private ulong _state;
            private readonly ulong _inc;


            internal Pcg32Rng(ulong seed, ulong stream)
            {
                _inc = (stream << 1) | 1UL;
                _state = 0UL;
                NextUInt();
                _state += seed;
                NextUInt();
            }


            internal uint NextUInt()
            {
                ulong old = _state;
                _state = old * 6364136223846793005UL + _inc;
                uint xorshifted = (uint)(((old >> 18) ^ old) >> 27);
                int rot = (int)(old >> 59);
                return (xorshifted >> rot) | (xorshifted << ((-rot) & 31));
            }


            internal float NextFloat() => (NextUInt() >> 8) * (1f / 16777216f);


            internal float Range(float min, float max) => min + (max - min) * NextFloat();


            internal int RangeInt(int minInclusive, int maxExclusive) =>
                minInclusive + (int)(NextUInt() % (uint)(maxExclusive - minInclusive));


            internal float2 InsideUnitCircle()
            {
                float angle = NextFloat() * (2f * math.PI);
                float radius = math.sqrt(NextFloat());
                return new float2(math.cos(angle) * radius, math.sin(angle) * radius);
            }


            internal float3 InsideUnitSphere()
            {
                float u = NextFloat();
                float z = NextFloat() * 2f - 1f;
                float phi = NextFloat() * (2f * math.PI);
                float r = math.pow(u, 1f / 3f);
                float xy = math.sqrt(math.max(0f, 1f - z * z));
                return new float3(r * xy * math.cos(phi), r * xy * math.sin(phi), r * z);
            }
        }
    }
}