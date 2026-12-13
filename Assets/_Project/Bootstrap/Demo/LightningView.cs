using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Planet;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;


namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// Presentation-only thunderstorm lightning around the player: cloud flashes, forked cloud-to-ground bolts with
    /// restrikes, a sky/ambient flash and thunder shake that arrives after the sound's travel time.
    /// </summary>
    /// <remarks>
    /// Strikes here do no damage and touch no rule state (Q-W47 decides whether thunderstorms get rule-layer
    /// strikes), so a local System.Random is enough; clients may see different bolts.
    /// </remarks>
    internal sealed class LightningView
    {
        private const int Branches = 4;
        private const float SpeedOfSoundMps = 343f;
        private const float CloudBaseM = 150f;
        private const float NearestM = 45f;
        private const float FarthestM = 420f;
        private const float ShakeReachM = 160f;
        private const float BranchSeconds = 0.12f;
        private const float PulseDecayS = 0.05f;
        private const float AmbientGroundM = 160f;
        private const int RingPoints = 24;
        private const int CoreRingPoints = 12;
        private const int MaxRings = 6;
        private static readonly float WarningRadiusM = Cosmimera.WorldGen.LightningSchedule.WarningRadiusM;


        // PA-22: Cached Supercell cartoon tapered bolt profiles (zero per-strike AnimationCurve GC allocation).
        private static readonly AnimationCurve TrunkHaloCurve = new AnimationCurve(
            new Keyframe(0f, 1.05f), new Keyframe(0.35f, 0.88f), new Keyframe(0.75f, 0.64f), new Keyframe(1f, 0.42f));
        private static readonly AnimationCurve TrunkCoreCurve = new AnimationCurve(
            new Keyframe(0f, 1.00f), new Keyframe(0.45f, 0.82f), new Keyframe(1f, 0.36f));
        private static readonly AnimationCurve BranchHaloCurve = new AnimationCurve(
            new Keyframe(0f, 0.95f), new Keyframe(0.55f, 0.60f), new Keyframe(1f, 0.18f));
        private static readonly AnimationCurve BranchCoreCurve = new AnimationCurve(
            new Keyframe(0f, 0.90f), new Keyframe(0.55f, 0.52f), new Keyframe(1f, 0.14f));


        private readonly System.Random _random;
        private readonly Material _material;
        private readonly Transform _root;
        private readonly LineRenderer _trunk;
        private readonly LineRenderer _trunkCore;
        private readonly LineRenderer[] _branches = new LineRenderer[Branches];
        private readonly LineRenderer[] _branchCores = new LineRenderer[Branches];
        private readonly LineRenderer[] _rings = new LineRenderer[MaxRings];
        private readonly LineRenderer[] _ringCores = new LineRenderer[MaxRings];
        private readonly Mesh _impactShardMesh;
        private readonly Transform _impactTransform;
        private readonly MeshRenderer _impactRenderer;
        private readonly List<Vector3> _points = new List<Vector3>(32);
        private readonly List<Vector3> _scratch = new List<Vector3>(16);
        private readonly float[] _pulseAt = new float[4];
        private readonly float[] _pulseAmp = new float[4];
        private readonly float3[] _ringCenters = new float3[MaxRings];
        private readonly bool[] _ringHasPos = new bool[MaxRings];
        private readonly List<(float at, float meters)> _thunder = new List<(float, float)>();


        private float _clock;
        private float _nextStrike = -1f;
        private float _strikeAt = -100f;
        private int _pulses;
        private bool _ground;
        private float _strength;
        private float _impactBaseScale = 1f;


        /// <summary>Current flash, 0..1, for the sky and ambient light.</summary>
        /// <remarks>Pre: none. Post: 0 between strikes. Side effects: none.</remarks>
        internal float Flash { get; private set; }


        /// <summary>Creates the bolt renderers under <paramref name="parent"/>.</summary>
        /// <remarks>Pre: parent non-null. Post: nothing drawn until Tick sees thunder. Side effects: GameObjects, one material.</remarks>
        internal LightningView(Transform parent, int seed)
        {
            Contract.Requires(parent != null, "parent required");
            _random = new System.Random(seed);
            _material = new Material(Resources.Load<Shader>("LightningBolt"));
            _root = new GameObject("Lightning").transform;
            _root.SetParent(parent, false);
            _trunk = Line("Bolt");
            _trunkCore = Line("Bolt Core");
            for (int i = 0; i < Branches; i++)
            {
                _branches[i] = Line("Branch " + i);
                _branchCores[i] = Line("Branch Core " + i);
            }


            for (int i = 0; i < MaxRings; i++)
            {
                _rings[i] = Line("Warning ring " + i);
                _rings[i].loop = true;
                _rings[i].positionCount = RingPoints;
                _ringCores[i] = Line("Warning ring core " + i);
                _ringCores[i].loop = true;
                _ringCores[i].positionCount = CoreRingPoints;
            }


            // PA-22: 3D faceted diamond/triangular-prism strike burst mesh sharing the single LightningBolt material.
            _impactShardMesh = BuildImpactShardMesh();
            var impactGo = new GameObject("Strike Shards");
            impactGo.transform.SetParent(_root, false);
            _impactTransform = impactGo.transform;
            impactGo.AddComponent<MeshFilter>().sharedMesh = _impactShardMesh;
            _impactRenderer = impactGo.AddComponent<MeshRenderer>();
            _impactRenderer.sharedMaterial = _material;
            _impactRenderer.shadowCastingMode = ShadowCastingMode.Off;
            _impactRenderer.receiveShadows = false;
            _impactRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            _impactRenderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            _impactRenderer.enabled = false;
        }


        /// <summary>Destroys the material and static impact shard mesh (GameObjects go with the parent).</summary>
        /// <remarks>Pre: none. Post: material and mesh released. Side effects: destroys assets.</remarks>
        internal void Dispose()
        {
            Object.Destroy(_material);
            if (_impactShardMesh != null)
            {
                Object.Destroy(_impactShardMesh);
            }
        }


        private LineRenderer Line(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_root, false);
            var line = go.AddComponent<LineRenderer>();
            line.sharedMaterial = _material;
            line.useWorldSpace = true;
            line.alignment = LineAlignment.View;
            line.textureMode = LineTextureMode.Stretch;
            // PA-22: Razor-sharp cartoon mitered bends and chisel ends (Supercell angular lightning look).
            line.numCornerVertices = 0;
            line.numCapVertices = 0;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.reflectionProbeUsage = ReflectionProbeUsage.Off;
            line.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            line.enabled = false;
            return line;
        }


        /// <summary>Advances the storm by <paramref name="dt"/> and redraws the current bolt.</summary>
        /// <remarks>
        /// Pre: dt ≥ 0; thunder in [0, 1] (effective strength, weather.md#生效); groundAltitude maps a unit direction to
        ///      metres above the planet radius.
        /// Post: Flash in [0, 1]; returns the camera shake (metres) of thunder whose sound reached the player this tick.
        /// Side effects: LineRenderer positions and visibility; internal timers.
        /// </remarks>
        internal float Tick(float dt, in PlanetConfig planet, float3 playerDirection, float thunder, Func<float3, float> groundAltitude)
        {
            Contract.Requires(dt >= 0f && thunder >= 0f && thunder <= 1f && groundAltitude != null, "invalid lightning tick");
            _clock += dt;
            if (thunder > 0.02f)
            {
                // Mean gap shrinks from ~16 s at the threshold to ~2 s in a full storm; exponential gaps read as natural.
                float mean = math.lerp(16f, 2.2f, thunder);
                if (_nextStrike < 0f) _nextStrike = _clock + Gap(mean) * 0.5f;
                if (_clock >= _nextStrike)
                {
                    Strike(planet, playerDirection, thunder, groundAltitude);
                    _nextStrike = _clock + Gap(mean);
                }
            }
            else
            {
                _nextStrike = -1f;
            }


            Draw();
            float shake = 0f;
            for (int i = _thunder.Count - 1; i >= 0; i--)
            {
                if (_clock < _thunder[i].at) continue;
                shake = math.max(shake, _thunder[i].meters);
                _thunder.RemoveAt(i);
            }


            return shake;
        }


        private float Gap(float mean) => -mean * math.log(math.max(1e-4f, 1f - (float)_random.NextDouble()));


        private float Next() => (float)_random.NextDouble();


        private void Strike(in PlanetConfig planet, float3 playerDirection, float thunder, Func<float3, float> groundAltitude)
        {
            // sqrt spreads strikes evenly over the ring's area, so close strikes stay rare.
            float distance = NearestM + (FarthestM - NearestM) * math.sqrt(Next());
            float azimuth = Next() * 2f * math.PI;
            PlanetFrame frame = PlanetFrame.FromUp(playerDirection);
            float3 tangent = frame.North * math.cos(azimuth) + frame.East * math.sin(azimuth);
            float arc = distance / planet.Radius;
            float3 direction = math.normalize(playerDirection * math.cos(arc) + tangent * math.sin(arc));
            // Stronger storms ground more often; cloud-to-cloud flashes dominate weak ones (as in real storms). Close
            // ground strikes belong to the rule layer (weather.md#落雷), which warns first; ambient ones stay far.
            bool ground = distance >= AmbientGroundM && Next() < 0.25f + 0.35f * thunder;
            Fire(planet, direction, tangent, distance, ground, groundAltitude);
        }


        /// <summary>Draws a rule-layer strike's bolt onto <paramref name="direction"/> (the warning circle's centre).</summary>
        /// <remarks>
        /// Pre: direction and playerDirection unit; groundAltitude as in Tick.
        /// Post: a ground bolt with full flash is drawn there; its thunder shake is queued by distance.
        /// Side effects: LineRenderer positions; internal timers.
        /// </remarks>
        internal void StrikeAt(in PlanetConfig planet, float3 direction, float3 playerDirection, Func<float3, float> groundAltitude)
        {
            Contract.Requires(groundAltitude != null, "groundAltitude required");
            float distance = math.distance(direction, playerDirection) * planet.Radius;
            float3 tangent = direction - playerDirection * math.dot(direction, playerDirection);
            tangent = math.lengthsq(tangent) > 1e-10f ? math.normalize(tangent) : PlanetFrame.FromUp(playerDirection).North;
            Fire(planet, direction, tangent, distance, true, groundAltitude);
        }


        /// <summary>Shows a warning ring for each pending rule-layer strike.</summary>
        /// <remarks>
        /// Pre: directions unit; progress values in [0, 1] (1 = about to land); count ≤ the pool size is drawn.
        /// Post: rings beyond count are hidden. Side effects: LineRenderer positions and colours.
        /// </remarks>
        internal void ShowWarnings(in PlanetConfig planet, IReadOnlyList<float3> directions, IReadOnlyList<float> progress,
            Func<float3, float> groundAltitude)
        {
            Contract.Requires(directions != null && progress != null && groundAltitude != null, "inputs required");
            for (int i = 0; i < _rings.Length; i++)
            {
                LineRenderer ring = _rings[i];
                LineRenderer coreRing = _ringCores[i];
                if (i >= directions.Count)
                {
                    ring.enabled = false;
                    coreRing.enabled = false;
                    _ringHasPos[i] = false;
                    continue;
                }


                float3 center = directions[i];
                if (!_ringHasPos[i] || math.distancesq(_ringCenters[i], center) > 1e-12f)
                {
                    _ringCenters[i] = center;
                    _ringHasPos[i] = true;
                    PlanetFrame frame = PlanetFrame.FromUp(center);
                    // PA-22: Outer jagged 24-point electric zigzag halo ring + inner crisp 12-sided faceted core ring.
                    for (int k = 0; k < RingPoints; k++)
                    {
                        float a = k * (2f * math.PI / RingPoints);
                        float zig = (k & 1) == 0 ? 1.09f : 0.94f;
                        float3 tangent = frame.East * math.cos(a) + frame.North * math.sin(a);
                        float3 d = math.normalize(center + tangent * (WarningRadiusM * zig / planet.Radius));
                        ring.SetPosition(k, planet.Center + d * (planet.Radius + groundAltitude(d) + 0.14f));
                    }


                    for (int k = 0; k < CoreRingPoints; k++)
                    {
                        float a = k * (2f * math.PI / CoreRingPoints);
                        float3 tangent = frame.East * math.cos(a) + frame.North * math.sin(a);
                        float3 d = math.normalize(center + tangent * (WarningRadiusM * 0.85f / planet.Radius));
                        coreRing.SetPosition(k, planet.Center + d * (planet.Radius + groundAltitude(d) + 0.16f));
                    }
                }


                // Brightens and pulses faster as the strike nears, so the last half second reads as "move now".
                float t = math.saturate(progress[i]);
                float pulse = 0.55f + 0.45f * math.sin(_clock * math.lerp(8f, 30f, t));
                // PA-02 v2 + PA-22: Outer electric arc shifts amber -> saturated blue-violet plasma; inner core burns white-cyan.
                float hot = math.smoothstep(0.55f, 1f, t);
                Color outerCol = Color.Lerp(new Color(1f, 0.80f, 0.24f, 1f), new Color(0.54f, 0.74f, 1f, 1f), hot);
                Color outerTail = Color.Lerp(new Color(1f, 0.92f, 0.52f, 1f), new Color(0.68f, 0.52f, 1f, 1f), hot);
                Color innerCol = Color.Lerp(new Color(1f, 0.96f, 0.78f, 1f), new Color(0.96f, 0.99f, 1f, 1f), hot);
                float alpha = math.lerp(0.30f, 0.96f, t) * pulse;
                ring.startColor = new Color(outerCol.r, outerCol.g, outerCol.b, alpha);
                ring.endColor = new Color(outerTail.r, outerTail.g, outerTail.b, alpha * 0.88f);
                ring.widthMultiplier = math.lerp(0.14f, 0.34f, t) * (0.85f + 0.30f * pulse);
                ring.enabled = true;


                coreRing.startColor = new Color(innerCol.r, innerCol.g, innerCol.b, math.saturate(alpha * 1.1f));
                coreRing.endColor = new Color(innerCol.r, innerCol.g, innerCol.b, alpha * 0.95f);
                coreRing.widthMultiplier = math.lerp(0.06f, 0.14f, t) * (0.90f + 0.25f * pulse);
                coreRing.enabled = true;
            }
        }


        private void Fire(in PlanetConfig planet, float3 direction, float3 tangent, float distance, bool ground,
            Func<float3, float> groundAltitude)
        {
            _ground = ground;
            _strength = (_ground ? 1f : 0.55f) * math.lerp(1f, 0.35f, math.saturate((distance - NearestM) / (FarthestM - NearestM)));
            _strikeAt = _clock;
            _pulses = 1 + _random.Next(0, 4);
            _pulseAt[0] = 0f;
            _pulseAmp[0] = 1f;
            for (int i = 1; i < _pulses; i++)
            {
                _pulseAt[i] = _pulseAt[i - 1] + 0.05f + 0.1f * Next();
                _pulseAmp[i] = 0.45f + 0.5f * Next();
            }


            if (_ground)
            {
                float3 foot = planet.Center + direction * (planet.Radius + groundAltitude(direction));
                float3 lean = math.normalize(tangent * (Next() - 0.5f) + math.cross(direction, tangent) * (Next() - 0.5f) + 1e-3f);
                float3 top = foot + direction * CloudBaseM + lean * (CloudBaseM * 0.35f * Next());
                // PA-22: Sharper 4-level Supercell cartoon angular zigzag trunk + paired inner white-hot core.
                BuildBolt(top, foot, 4, 0.16f, _points);
                float trunkW = 1.55f + distance * 0.0085f;
                SetLine(_trunk, _points, trunkW, TrunkHaloCurve);
                SetLine(_trunkCore, _points, trunkW * 0.38f, TrunkCoreCurve);
                for (int i = 0; i < Branches; i++)
                {
                    int maxFrom = math.max(2, (int)(_points.Count * 0.72f));
                    int from = _random.Next(1, maxFrom);
                    float3 start = _points[from];
                    float length = math.distance(top, foot) * (0.18f + 0.22f * Next());
                    float3 side = math.normalize(math.cross(direction, tangent) * (Next() - 0.5f) + tangent * (Next() - 0.5f) + 1e-3f);
                    float3 end = start - direction * length * 0.7f + side * length * 0.7f;
                    BuildBolt(start, end, 3, 0.20f, _scratch);
                    float branchW = 0.60f + distance * 0.0038f;
                    SetLine(_branches[i], _scratch, branchW, BranchHaloCurve);
                    SetLine(_branchCores[i], _scratch, branchW * 0.38f, BranchCoreCurve);
                }


                // Orient 3D faceted diamond/prism impact shard crown at ground strike point.
                _impactTransform.SetPositionAndRotation((Vector3)(foot + direction * 0.1f),
                    Quaternion.LookRotation((Vector3)tangent, (Vector3)direction) * Quaternion.Euler(0f, Next() * 360f, 0f));
                _impactBaseScale = 1.15f + distance * 0.0045f;


                if (distance < ShakeReachM)
                {
                    // REQ: Q-W52 ② — the rumble arrives with the sound, not the light (343 m/s).
                    _thunder.Add((_clock + distance / SpeedOfSoundMps, 0.16f * (1f - distance / ShakeReachM)));
                }
            }
        }


        private void BuildBolt(float3 from, float3 to, int levels, float roughness, List<Vector3> output)
        {
            output.Clear();
            output.Add(from);
            output.Add(to);
            float3 axis = math.normalize(to - from);
            float3 u = math.normalize(math.cross(axis, math.abs(axis.y) < 0.9f ? new float3(0f, 1f, 0f) : new float3(1f, 0f, 0f)));
            float3 v = math.cross(axis, u);
            float amplitude = math.distance(from, to) * roughness;
            float sign = Next() < 0.5f ? -1f : 1f;
            for (int level = 0; level < levels; level++)
            {
                for (int i = output.Count - 1; i > 0; i--)
                {
                    float3 mid = ((float3)output[i - 1] + (float3)output[i]) * 0.5f;
                    // PA-22: Alternating lateral kick bias on coarse levels yields iconic Supercell sharp Z-bolt elbows.
                    float kickU = level < 2
                        ? sign * (0.35f + 0.65f * Next())
                        : (Next() - 0.5f) * 2f;
                    float kickV = (Next() - 0.5f) * 1.6f;
                    mid += (u * kickU + v * kickV) * amplitude;
                    sign = -sign;
                    output.Insert(i, mid);
                }


                amplitude *= 0.56f;
            }
        }


        private static void SetLine(LineRenderer line, List<Vector3> points, float width, AnimationCurve curve)
        {
            line.positionCount = points.Count;
            for (int i = 0; i < points.Count; i++) line.SetPosition(i, points[i]);
            line.widthCurve = curve;
            line.widthMultiplier = width;
        }


        private void Draw()
        {
            float t = _clock - _strikeAt;
            float envelope = 0f;
            for (int i = 0; i < _pulses; i++)
            {
                if (t >= _pulseAt[i]) envelope = math.max(envelope, _pulseAmp[i] * math.exp(-(t - _pulseAt[i]) / PulseDecayS));
            }


            Flash = math.saturate(envelope * _strength);
            bool bolt = _ground && envelope > 0.08f;
            PaintHalo(_trunk, bolt, envelope);
            PaintCore(_trunkCore, bolt, envelope);
            bool branchOn = bolt && t < BranchSeconds;
            for (int i = 0; i < Branches; i++)
            {
                PaintHalo(_branches[i], branchOn, envelope * 0.82f);
                PaintCore(_branchCores[i], branchOn, envelope * 0.82f);
            }


            _impactRenderer.enabled = bolt;
            if (bolt)
            {
                float pop = math.saturate(envelope);
                float radial = _impactBaseScale * (0.45f + 0.85f * math.sqrt(pop));
                float vertical = _impactBaseScale * (0.35f + 1.05f * pop);
                _impactTransform.localScale = new Vector3(radial, vertical, radial);
            }
        }


        // PA-02 v2 + PA-22: Outer electric arc halo holds rich saturated electric blue-violet afterglow.
        private static void PaintHalo(LineRenderer line, bool on, float alpha)
        {
            line.enabled = on;
            if (!on) return;
            float a = math.saturate(alpha);
            float hot = math.smoothstep(0.45f, 0.96f, a);
            Color head = Color.Lerp(new Color(0.38f, 0.54f, 1f, a * 0.92f), new Color(0.76f, 0.92f, 1f, a), hot);
            Color tail = Color.Lerp(new Color(0.56f, 0.36f, 1f, a * 0.82f), new Color(0.60f, 0.72f, 1f, a * 0.92f), hot);
            line.startColor = head;
            line.endColor = tail;
        }


        // PA-22: High-contrast incandescent white-hot lightning core snaps bright at peak and decays tighter than the halo.
        private static void PaintCore(LineRenderer line, bool on, float alpha)
        {
            float a = math.saturate(alpha);
            bool coreOn = on && a > 0.16f;
            line.enabled = coreOn;
            if (!coreOn) return;
            float coreAlpha = math.pow(a, 1.35f);
            float hot = math.smoothstep(0.28f, 0.85f, a);
            Color head = Color.Lerp(new Color(0.84f, 0.96f, 1f, coreAlpha), new Color(1f, 1f, 1f, coreAlpha), hot);
            Color tail = Color.Lerp(new Color(0.68f, 0.88f, 1f, coreAlpha * 0.9f), new Color(0.94f, 0.99f, 1f, coreAlpha), hot);
            line.startColor = head;
            line.endColor = tail;
        }


        // PA-22: Builds a static 3D diamond-core + 6 radial triangular-prism lightning impact shards mesh (UploadMeshData(true)).
        private static Mesh BuildImpactShardMesh()
        {
            var verts = new List<Vector3>(140);
            var norms = new List<Vector3>(140);
            var cols = new List<Color>(140);
            var tris = new List<int>(140);


            Color whiteCore = new Color(1f, 1f, 1f, 1f);
            Color cyanMid = new Color(0.76f, 0.94f, 1f, 0.95f);
            Color violetTip = new Color(0.52f, 0.42f, 1f, 0.78f);


            // Central 4-sided 3D diamond spike core.
            float coreR = 0.72f;
            float midY = 1.15f;
            float topY = 4.20f;
            Vector3 bot = new Vector3(0f, 0.02f, 0f);
            Vector3 top = new Vector3(0f, topY, 0f);
            var ring = new Vector3[4];
            for (int k = 0; k < 4; k++)
            {
                float a = k * (math.PI * 0.5f);
                ring[k] = new Vector3(math.cos(a) * coreR, midY, math.sin(a) * coreR);
            }


            for (int k = 0; k < 4; k++)
            {
                int n = (k + 1) & 3;
                AddFacetTri(verts, norms, cols, tris, bot, ring[k], ring[n], whiteCore, cyanMid, cyanMid);
                AddFacetTri(verts, norms, cols, tris, ring[k], top, ring[n], cyanMid, whiteCore, cyanMid);
            }


            // 6 radial 3D triangular-prism jagged electric arc shards bursting from the strike point.
            const int shards = 6;
            for (int s = 0; s < shards; s++)
            {
                float a = s * (2f * math.PI / shards) + 0.25f;
                float tilt = (s & 1) == 0 ? 0.58f : 0.92f;
                float len = (s & 1) == 0 ? 3.2f : 2.3f;
                Vector3 dir = new Vector3(math.cos(a), tilt, math.sin(a)).normalized;
                Vector3 side = Vector3.Cross(Vector3.up, dir).normalized;
                Vector3 up = Vector3.Cross(dir, side).normalized;
                Vector3 root = new Vector3(math.cos(a) * 0.35f, 0.12f, math.sin(a) * 0.35f);
                Vector3 tip = root + dir * len;
                float r = 0.30f;
                var b = new Vector3[3];
                for (int k = 0; k < 3; k++)
                {
                    float t = k * (2f * math.PI / 3f);
                    b[k] = root + (side * math.cos(t) + up * math.sin(t)) * r;
                }


                for (int k = 0; k < 3; k++)
                {
                    int n = (k + 1) % 3;
                    AddFacetTri(verts, norms, cols, tris, b[k], b[n], tip, whiteCore, cyanMid, violetTip);
                }
            }


            var mesh = new Mesh { name = "Lightning_ImpactShards" };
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


        private static void AddFacetTri(List<Vector3> verts, List<Vector3> norms, List<Color> cols, List<int> tris,
            Vector3 a, Vector3 b, Vector3 c, Color ca, Color cb, Color cc)
        {
            Vector3 n = Vector3.Cross(b - a, c - a).normalized;
            int idx = verts.Count;
            verts.Add(a);
            verts.Add(b);
            verts.Add(c);
            norms.Add(n);
            norms.Add(n);
            norms.Add(n);
            cols.Add(ca);
            cols.Add(cb);
            cols.Add(cc);
            tris.Add(idx);
            tris.Add(idx + 1);
            tris.Add(idx + 2);
        }
    }
}