using System;
using Cosmimera.Core.Contracts;
using Cosmimera.Planet;
using Unity.Mathematics;
using UnityEngine;
using Object = UnityEngine.Object;


namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// Spray off the wind sea (P1-13, planet-world.md#海浪): spindrift torn off the crests and blown downwind once the
    /// wind is strong, and bursts thrown up where a swell hits a steep shore (cliff or rock face at the waterline).
    /// </summary>
    /// <remarks>
    /// Presentation only. Bursts fire when the longest swell's crest reaches each shore spot, from the same
    /// <see cref="SeaWaves"/> the water shader draws, so the spray goes up as the visible wave arrives.
    /// </remarks>
    internal sealed class SeaSprayView
    {
        private const int MaxSpots = 12;
        private const int Bearings = 24;
        private const float SampleStepM = 3f;
        private const float SampleReachM = 42f;
        // A drop of more than this over one 3 m step at the waterline is a face the swell slams into, not a beach.
        private const float CliffDropM = 1.2f;
        private const float RescanMovedM = 8f;
        private const float SpindriftReachM = 35f;


        // PA-23: Clash Royale / Supercell crisp miniature-sculpture foam palette (warm crest + clear seafoam cyan + cool base shadow).
        private static readonly Color FoamIvory = new Color(1.00f, 0.99f, 0.92f, 0.96f);
        private static readonly Color FoamCyan = new Color(0.76f, 0.98f, 1.00f, 0.92f);
        private static readonly Color FoamShadowBlue = new Color(0.46f, 0.78f, 0.98f, 0.86f);
        private static readonly Color CrestSparkle = new Color(1.00f, 1.00f, 0.95f, 1.00f);
        private static readonly Color SpindriftCrest = new Color(1.00f, 0.99f, 0.94f, 0.72f);
        private static readonly Color SpindriftAqua = new Color(0.74f, 0.96f, 1.00f, 0.62f);


        private readonly Transform _root;
        private readonly Material _mote;
        private readonly ParticleSystem _spindrift;
        private readonly ParticleSystem _burst;
        private readonly float3[] _spots = new float3[MaxSpots];
        private readonly float3[] _seaward = new float3[MaxSpots];
        private readonly float[] _lastCrest = new float[MaxSpots];
        private Pcg32Rng _rng;
        private int _spotCount;
        private float3 _scannedAt;
        private readonly float3[] _pendingSpots = new float3[MaxSpots];
        private readonly float3[] _pendingSeaward = new float3[MaxSpots];
        private int _bearing = Bearings;
        private int _pendingCount;
        private float _startAltitude;
        private bool _scanned;
        private float _spindriftDebt;
        private float3 _lastBurstForceUp;
        private bool _hasBurstForce;
        private float3 _lastSpindriftForceUp;
        private bool _hasSpindriftForce;


        /// <summary>Shore spots found by the last scan (for tests).</summary>
        /// <remarks>Pre: none. Post: in [0, 12]. Side effects: none.</remarks>
        internal int SpotCount => _spotCount;


        /// <summary>Creates the two emitters under <paramref name="parent"/>.</summary>
        /// <remarks>Pre: parent non-null. Post: nothing emitted. Side effects: GameObjects and one material.</remarks>
        internal SeaSprayView(Transform parent)
        {
            Contract.Requires(parent != null, "parent required");
            _rng = new Pcg32Rng(0x5EA5_9A23_CA5C_1E01UL, 0xD1B5_4A32_D192_ED03UL);
            _root = new GameObject("Sea spray").transform;
            _root.SetParent(parent, false);
            _mote = new Material(Resources.Load<Shader>("WeatherMote"));
            _spindrift = Emitter("Spindrift", 400, 1.35f, new Color(0.92f, 0.98f, 1f, 0.66f), 0.22f, 0.84f, false);
            _burst = Emitter("Shore burst", 600, 1.65f, new Color(0.98f, 0.99f, 1f, 0.92f), 0.32f, 1.24f, true);
        }


        /// <summary>Releases the material.</summary>
        /// <remarks>Pre: none. Post: material destroyed. Side effects: destroys an asset.</remarks>
        internal void Dispose() => Object.Destroy(_mote);


        /// <summary>Emits this frame's spray around <paramref name="player"/>.</summary>
        /// <remarks>
        /// Pre: waves stepped this frame; downwind unit tangent at the player; groundAltitude non-null; dt ≥ 0.
        /// Post: moving 8 m starts a six-frame shore scan; spindrift only from effective wind 0.45.
        /// Side effects: particle state; up to 57 groundAltitude samples per frame for shore detection.
        /// </remarks>
        internal void Tick(float dt, in PlanetConfig planet, float3 player, float3 downwind, SeaWaves waves,
            Func<float3, float> groundAltitude, float seaLevelM)
        {
            Contract.Requires(waves != null && groundAltitude != null && dt >= 0f, "waves and groundAltitude required; dt >= 0");
            float3 up = planet.ToDirection(player);
            float travel = math.distance(player, _scannedAt);
            if (!_scanned || travel > SampleReachM || (_bearing == Bearings && travel > RescanMovedM))
            {
                if (travel > SampleReachM) _spotCount = 0;
                _scannedAt = player;
                _startAltitude = groundAltitude(up);
                _bearing = _pendingCount = 0;
                _scanned = true;
            }
            if (_bearing < Bearings) Scan(planet, planet.ToDirection(_scannedAt), groundAltitude, seaLevelM);


            float sea = waves.Sea;
            if ((_spotCount > 0 || _burst.particleCount > 0) &&
                (!_hasBurstForce || math.distancesq(up, _lastBurstForceUp) > 1e-10f))
            {
                // Spray falls toward this planet's centre, not world -Y; over a few dozen metres one local up is exact enough.
                SetForce(_burst, -up * 9.81f);
                _lastBurstForceUp = up;
                _hasBurstForce = true;
            }


            if ((sea > 0.45f || _spindrift.particleCount > 0) &&
                (!_hasSpindriftForce || math.distancesq(up, _lastSpindriftForceUp) > 1e-10f))
            {
                SetForce(_spindrift, -up * 2.5f);
                _lastSpindriftForceUp = up;
                _hasSpindriftForce = true;
            }


            float height = SeaWaves.HeightM(sea);
            for (int i = 0; i < _spotCount; i++)
            {
                waves.Crest(_spots[i], out float crest);
                // Fire once per swell, on the rising edge as the crest reaches the face.
                if (_lastCrest[i] < 0.85f && crest >= 0.85f && sea > 0.08f) Burst(i, up, downwind, sea, height);
                _lastCrest[i] = crest;
            }


            Spindrift(dt, planet, up, downwind, waves, groundAltitude, seaLevelM, sea);
        }


        private void Scan(in PlanetConfig planet, float3 up, Func<float3, float> groundAltitude, float seaLevelM)
        {
            // Keep the previous shore active until all rays from the same origin are ready.
            PlanetFrame frame = PlanetFrame.FromUp(up);
            int end = math.min(Bearings, _bearing + 4);
            for (; _bearing < end && _pendingCount < MaxSpots; _bearing++)
            {
                float angle = 2f * math.PI * _bearing / Bearings;
                float3 heading = frame.East * math.cos(angle) + frame.North * math.sin(angle);
                float previous = _startAltitude;
                for (float r = SampleStepM; r <= SampleReachM; r += SampleStepM)
                {
                    float3 direction = math.normalize(up * planet.Radius + heading * r);
                    float ground = groundAltitude(direction);
                    // A step from dry ground into water (either way along the ray) that drops steeply.
                    bool crossing = (previous > seaLevelM + 0.2f) != (ground > seaLevelM + 0.2f);
                    if (crossing && math.abs(previous - ground) > CliffDropM)
                    {
                        bool outwardIsSea = ground < previous;
                        float3 seaDir = outwardIsSea ? direction : math.normalize(up * planet.Radius + heading * (r - SampleStepM));
                        _pendingSpots[_pendingCount] = planet.ToWorld(seaDir, seaLevelM);
                        _pendingSeaward[_pendingCount++] = outwardIsSea ? heading : -heading;
                        break;
                    }


                    previous = ground;
                }
            }
            if (_bearing < Bearings && _pendingCount < MaxSpots) return;
            _bearing = Bearings;
            _spotCount = _pendingCount;
            Array.Copy(_pendingSpots, _spots, _spotCount);
            Array.Copy(_pendingSeaward, _seaward, _spotCount);
            Array.Fill(_lastCrest, 1f);
        }


        private void Burst(int spot, float3 up, float3 downwind, float sea, float height)
        {
            int count = 18 + (int)(70f * sea);
            float3 at = _spots[spot];
            float3 back = -_seaward[spot];
            float3 lateral = math.cross(up, back);
            float sizeScale = 0.6f + height;
            var emit = new ParticleSystem.EmitParams();
            for (int n = 0; n < count; n++)
            {
                // PA-23: Three-tier sculpted burst (52% chunky foam clumps, 26% cool-blue base shadow, 22% lively crest starlight).
                float tier = _rng.NextFloat();
                float baseRise = (3.2f + 8.4f * height) * _rng.Range(0.55f, 1.0f);
                if (tier < 0.22f)
                {
                    // Wave-crest starlight / crisp flying droplets pitched high in a buoyant upward arc.
                    float3 side = lateral * _rng.Range(-1.35f, 1.35f);
                    float3 v = up * (baseRise * 1.26f) + back * _rng.Range(0.5f, 2.4f) + side
                        + downwind * (1.2f + 5.2f * sea) * _rng.NextFloat();
                    emit.position = at + side * 0.65f + up * _rng.Range(0.18f, 0.55f);
                    emit.velocity = v;
                    emit.startSize = _rng.Range(0.16f, 0.38f) * sizeScale;
                    emit.startLifetime = _rng.Range(0.50f, 0.95f);
                    emit.startColor = CrestSparkle;
                }
                else if (tier < 0.48f)
                {
                    // Cool-blue base shadow clumps anchoring the lower splash silhouette.
                    float3 side = lateral * _rng.Range(-1.55f, 1.55f);
                    float3 v = up * (baseRise * 0.72f) + back * _rng.Range(0.25f, 1.75f) + side
                        + downwind * (0.8f + 3.8f * sea) * _rng.NextFloat();
                    emit.position = at + side * 0.85f + up * _rng.Range(0f, 0.22f);
                    emit.velocity = v;
                    emit.startSize = _rng.Range(0.42f, 1.05f) * sizeScale;
                    emit.startLifetime = _rng.Range(0.85f, 1.35f);
                    emit.startColor = FoamShadowBlue;
                }
                else
                {
                    // Sculpted warm-ivory & seafoam-cyan main wave clumps thrown in a lively arc.
                    float3 side = lateral * _rng.Range(-1.45f, 1.45f);
                    float3 v = up * (baseRise * 1.04f) + back * _rng.Range(0.35f, 2.25f) + side
                        + downwind * (1f + 5f * sea) * _rng.NextFloat();
                    emit.position = at + side * 0.75f + up * _rng.Range(0.05f, 0.42f);
                    emit.velocity = v;
                    emit.startSize = _rng.Range(0.36f, 1.18f) * sizeScale;
                    emit.startLifetime = _rng.Range(0.95f, 1.55f);
                    emit.startColor = Color.Lerp(FoamIvory, FoamCyan, _rng.NextFloat() * 0.65f);
                }


                _burst.Emit(emit, 1);
            }
        }


        private void Spindrift(float dt, in PlanetConfig planet, float3 up, float3 downwind, SeaWaves waves,
            Func<float3, float> groundAltitude, float seaLevelM, float sea)
        {
            float rate = 140f * math.smoothstep(0.45f, 0.9f, sea);
            _spindriftDebt += rate * dt;
            if (_spindriftDebt < 1f) return;
            int tries = math.min((int)_spindriftDebt, 12);
            _spindriftDebt -= tries;
            float3 across = math.cross(up, downwind);
            var emit = new ParticleSystem.EmitParams();
            for (int n = 0; n < tries; n++)
            {
                float2 offset = _rng.InsideUnitCircle() * SpindriftReachM;
                float3 direction = math.normalize(up * planet.Radius + downwind * offset.x + across * offset.y);
                if (groundAltitude(direction) > seaLevelM - 0.5f) continue;
                float3 point = planet.ToWorld(direction, seaLevelM);
                float h = waves.Crest(point, out float crest);
                // Only crests lose their tops to the wind.
                if (crest < 0.6f) continue;
                bool isCrestSparkle = _rng.NextFloat() < 0.30f;
                emit.position = point + up * (h + (isCrestSparkle ? 0.16f : 0.10f));
                emit.velocity = downwind * (4.2f + 9.2f * sea) * _rng.Range(0.65f, 1.0f)
                    + up * (isCrestSparkle ? _rng.Range(1.2f, 2.8f) : _rng.Range(0.75f, 2.2f));
                emit.startSize = isCrestSparkle ? _rng.Range(0.16f, 0.42f) : _rng.Range(0.28f, 0.84f);
                emit.startLifetime = isCrestSparkle ? _rng.Range(0.55f, 0.95f) : _rng.Range(0.80f, 1.35f);
                emit.startColor = isCrestSparkle ? SpindriftCrest : SpindriftAqua;
                _spindrift.Emit(emit, 1);
            }
        }


        private static void SetForce(ParticleSystem ps, float3 f)
        {
            var force = ps.forceOverLifetime;
            force.x = new ParticleSystem.MinMaxCurve(f.x);
            force.y = new ParticleSystem.MinMaxCurve(f.y);
            force.z = new ParticleSystem.MinMaxCurve(f.z);
        }


        private ParticleSystem Emitter(string name, int max, float life, Color color, float minSize, float maxSize, bool isBurst)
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
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, 2f * Mathf.PI);
            main.gravityModifier = 0f;
            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;
            var force = ps.forceOverLifetime;
            force.enabled = true;
            force.space = ParticleSystemSimulationSpace.World;
            var drag = ps.limitVelocityOverLifetime;
            drag.enabled = true;
            drag.drag = isBurst ? 0.52f : 0.68f;
            var spin = ps.rotationOverLifetime;
            spin.enabled = true;
            spin.z = isBurst
                ? new ParticleSystem.MinMaxCurve(-2.2f, 2.2f)
                : new ParticleSystem.MinMaxCurve(-1.4f, 1.4f);
            var grow = ps.sizeOverLifetime;
            grow.enabled = true;
            // PA-23: Snappy Supercell pop-in, sculpted silhouette hold, and clean shrink-out (no muddy haze bloat).
            grow.size = new ParticleSystem.MinMaxCurve(1f, isBurst
                ? new AnimationCurve(
                    new Keyframe(0.00f, 0.35f),
                    new Keyframe(0.10f, 1.18f),
                    new Keyframe(0.54f, 0.94f),
                    new Keyframe(0.84f, 0.42f),
                    new Keyframe(1.00f, 0.08f))
                : new AnimationCurve(
                    new Keyframe(0.00f, 0.30f),
                    new Keyframe(0.14f, 1.05f),
                    new Keyframe(0.58f, 0.80f),
                    new Keyframe(1.00f, 0.10f)));
            var fade = ps.colorOverLifetime;
            fade.enabled = true;
            var g = new Gradient();
            // PA-04 + PA-23: Warm sunlit crest ivory -> clear seafoam cyan -> sky cerulean -> cool cobalt shadow fade.
            g.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1.00f, 0.99f, 0.92f), 0.00f),
                    new GradientColorKey(new Color(0.76f, 0.98f, 1.00f), 0.22f),
                    new GradientColorKey(new Color(0.48f, 0.84f, 0.99f), 0.64f),
                    new GradientColorKey(new Color(0.26f, 0.56f, 0.88f), 1.00f)
                },
                new[]
                {
                    new GradientAlphaKey(0.00f, 0.00f),
                    new GradientAlphaKey(1.00f, 0.06f),
                    new GradientAlphaKey(0.92f, 0.48f),
                    new GradientAlphaKey(0.45f, 0.80f),
                    new GradientAlphaKey(0.00f, 1.00f)
                });
            fade.color = g;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = _mote;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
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


            internal float2 InsideUnitCircle()
            {
                float angle = NextFloat() * (2f * math.PI);
                float radius = math.sqrt(NextFloat());
                return new float2(math.cos(angle) * radius, math.sin(angle) * radius);
            }
        }
    }
}
