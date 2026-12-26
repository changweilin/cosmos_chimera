using System;
using System.Collections.Generic;
using Cosmimera.Combat;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using Cosmimera.Planet;
using Unity.Mathematics;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// Presentation of BotW environmental chemistry (ice bridges on water, grass-fire/wind updrafts, water puddles,
    /// steam clouds, thunder conduction arcs, light prism refraction beams, reaction bursts, solar flare dazzle)
    /// and the PLA field trainer 28 m battle boundary ring. Never mutates rule state.
    /// REQ: docs/design/elemental-interactions.md#1, #4; docs/design/destructibles.md#進階元素環境互動.
    /// </summary>
    /// <remarks>
    /// Pre: parent non-null; created on main thread.
    /// Post: pools all objects without per-frame heap allocations; <see cref="Dispose"/> destroys all objects/meshes/materials.
    /// Side effects: allocates pooled GameObjects, Meshes, Materials, ParticleSystems, and LineRenderers.
    /// </remarks>
    internal sealed class ChemistryView : IDisposable
    {
        private const int MaxBridges = 16;
        private const int MaxUpdrafts = 16;
        private const int MaxPuddles = 16;
        private const int MaxSteams = 12;
        private const int MaxArcs = 24;
        private const int MaxBeams = 16;
        private const int MaxBursts = 16;

        private sealed class DiscSlot
        {
            public GameObject Go;
            public Material Mat;
            public ParticleSystem Mist;
            public long SeenAtMs = -1;
            public float3 LastDir;
        }

        private sealed class SteamSlot
        {
            public GameObject Go;
            public ParticleSystem Ps;
        }

        private sealed class BeamSlot
        {
            public GameObject Go;
            public LineRenderer Line;
            public Material Mat;
            public float Age;
            public float Duration;
            public Color BaseColor;
            public bool Active;
        }

        private sealed class BurstSlot
        {
            public GameObject Go;
            public Material Mat;
            public ParticleSystem Ps;
            public float Age;
            public float Duration;
            public float MaxDiameter;
            public Color BaseColor;
            public bool Active;
        }

        private readonly Transform _root;
        private readonly Shader _unlitShader;
        private readonly Shader _boltShader;
        private readonly Shader _surfaceShader;
        private readonly Material _moteMat;
        private readonly Mesh _hexMesh;
        private readonly List<DiscSlot> _iceBridges = new List<DiscSlot>(MaxBridges);
        private readonly List<DiscSlot> _updrafts = new List<DiscSlot>(MaxUpdrafts);
        private readonly List<DiscSlot> _puddles = new List<DiscSlot>(MaxPuddles);
        private readonly List<SteamSlot> _steams = new List<SteamSlot>(MaxSteams);
        private readonly List<BeamSlot> _arcs = new List<BeamSlot>(MaxArcs);
        private readonly List<BeamSlot> _refractionBeams = new List<BeamSlot>(MaxBeams);
        private readonly List<BurstSlot> _bursts = new List<BurstSlot>(MaxBursts);
        private readonly Vector3[] _linePositions = new Vector3[7];
        private readonly DiscSlot _battleRing;
        private readonly DiscSlot _flareOverlay;
        private long _lastArcEmittedMs = -1;
        private long _lastBeamEmittedMs = -1;
        private long _lastBurstEmittedMs = -1;
        private float _clock;
        private bool _disposed;

        /// <summary>Creates pooled visuals for chemistry and trainer battle rings under <paramref name="parent"/>.</summary>
        /// <remarks>Pre: parent non-null on main thread. Post: pooled root created, nothing shown. Side effects: GameObjects and Materials.</remarks>
        internal ChemistryView(Transform parent)
        {
            Contract.Requires(parent != null, "parent required");
            _root = new GameObject("ChemistryViews").transform;
            _root.SetParent(parent, false);
            _unlitShader = Shader.Find("Universal Render Pipeline/Unlit")
                ?? Shader.Find("Sprites/Default")
                ?? Shader.Find("Standard");
            _surfaceShader = Resources.Load<Shader>("ElementSurface");
            _boltShader = Resources.Load<Shader>("LightningBolt") ?? _unlitShader;
            Shader mote = Resources.Load<Shader>("WeatherMote") ?? _unlitShader;
            _moteMat = CreateTranslucentMat(mote, Color.white);
            _hexMesh = BuildHexPrismMesh();
            _battleRing = CreateDisc("TrainerBattleRing", new Color(0.95f, 0.34f, 0.24f, 0.24f), withCollider: false);
            _flareOverlay = CreateOverlayQuad("SolarFlareOverlay", new Color(1f, 0.88f, 0.45f, 0f));
        }

        /// <summary>Synchronizes ice bridges, grass-fire updraft columns, and the active trainer battle ring.</summary>
        /// <remarks>
        /// Pre: bridges, updrafts, groundAltitudeAt non-null; planet valid; nowMs &gt;= 0; dt &gt;= 0.
        /// Post: active items positioned using spherical local up (never Vector3.up); expired/inactive items hidden.
        /// Side effects: updates pooled transform/material states.
        /// </remarks>
        internal void Sync(
            IReadOnlyList<IceBridge> bridges,
            IReadOnlyList<UpdraftZone> updrafts,
            in BattleRing battleRing,
            in PlanetConfig planet,
            Func<float3, float> groundAltitudeAt,
            long nowMs,
            float dt)
        {
            Sync(bridges, updrafts, null, null, null, null, null,
                in battleRing, in planet, groundAltitudeAt, float3.zero, false, nowMs, dt);
        }

        /// <summary>Synchronizes all active environmental chemistry elements, transient arcs/beams/bursts, and battle ring.</summary>
        /// <remarks>
        /// Pre: bridges, updrafts, groundAltitudeAt non-null; optional lists may be null; planet valid; nowMs &gt;= 0; dt &gt;= 0.
        /// Post: active items aligned to local planet normal; newly emitted arcs/beams/bursts animated without per-frame allocations.
        /// Side effects: updates pooled GameObjects, Materials, ParticleSystems, and LineRenderers.
        /// </remarks>
        internal void Sync(
            IReadOnlyList<IceBridge> bridges,
            IReadOnlyList<UpdraftZone> updrafts,
            IReadOnlyList<WaterPuddle> puddles,
            IReadOnlyList<SteamCloud> steamClouds,
            IReadOnlyList<ConductionArc> conductionArcs,
            IReadOnlyList<RefractionBeam> refractionBeams,
            IReadOnlyList<ReactionBurstPoint> bursts,
            in BattleRing battleRing,
            in PlanetConfig planet,
            Func<float3, float> groundAltitudeAt,
            float3 downwind,
            bool solarFlareFlashing,
            long nowMs,
            float dt,
            IReadOnlyList<MudPatch> mud = null)
        {
            Contract.Requires(bridges != null && updrafts != null && groundAltitudeAt != null,
                "bridges, updrafts, and groundAltitudeAt required");
            Contract.Requires(planet.IsValid, "planet must be valid");
            Contract.Requires(nowMs >= 0 && dt >= 0f, "nowMs and dt must be non-negative");
            if (_disposed)
            {
                return;
            }

            _clock += dt;

            SyncIceBridges(bridges, in planet, nowMs);
            SyncUpdrafts(updrafts, in planet, groundAltitudeAt, nowMs);
            SyncPuddles(puddles, mud, in planet, groundAltitudeAt, nowMs);
            SyncSteamClouds(steamClouds, in planet, groundAltitudeAt, downwind, nowMs);
            SyncConductionArcs(conductionArcs, dt);
            SyncRefractionBeams(refractionBeams, dt);
            SyncReactionBursts(bursts, in planet, dt);
            SyncBattleRing(in battleRing, in planet, groundAltitudeAt);
            SyncSolarFlareOverlay(solarFlareFlashing);
        }

        /// <summary>Destroys all pooled GameObjects, meshes, and materials created by this view.</summary>
        /// <remarks>Pre: main thread. Post: disposed; subsequent calls are no-ops. Side effects: Unity Destroy calls.</remarks>
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            DestroySlotList(_iceBridges);
            DestroySlotList(_updrafts);
            DestroySlotList(_puddles);

            for (int i = 0; i < _steams.Count; i++)
            {
                if (_steams[i].Go != null) Object.Destroy(_steams[i].Go);
            }
            _steams.Clear();

            DestroyBeams(_arcs);
            DestroyBeams(_refractionBeams);

            for (int i = 0; i < _bursts.Count; i++)
            {
                if (_bursts[i].Go != null) Object.Destroy(_bursts[i].Go);
                if (_bursts[i].Mat != null) Object.Destroy(_bursts[i].Mat);
            }
            _bursts.Clear();

            if (_battleRing.Go != null) Object.Destroy(_battleRing.Go);
            if (_battleRing.Mat != null) Object.Destroy(_battleRing.Mat);
            if (_flareOverlay.Go != null) Object.Destroy(_flareOverlay.Go);
            if (_flareOverlay.Mat != null) Object.Destroy(_flareOverlay.Mat);
            if (_moteMat != null) Object.Destroy(_moteMat);
            if (_hexMesh != null) Object.Destroy(_hexMesh);
            if (_root != null) Object.Destroy(_root.gameObject);
        }

        private void SyncIceBridges(IReadOnlyList<IceBridge> bridges, in PlanetConfig planet, long nowMs)
        {
            int count = math.min(bridges.Count, MaxBridges);
            while (_iceBridges.Count < count)
            {
                _iceBridges.Add(CreateHexIceBridge("IceBridge_" + _iceBridges.Count));
            }

            for (int i = 0; i < _iceBridges.Count; i++)
            {
                DiscSlot slot = _iceBridges[i];
                if (i >= count)
                {
                    if (slot.Go.activeSelf)
                    {
                        slot.Go.SetActive(false);
                        slot.SeenAtMs = -1;
                    }
                    continue;
                }

                IceBridge b = bridges[i];
                if (slot.SeenAtMs < 0 || math.lengthsq(slot.LastDir - b.CenterDirection) > 1e-4f)
                {
                    slot.SeenAtMs = nowMs;
                    slot.LastDir = b.CenterDirection;
                }

                float ageS = math.max(0f, (nowMs - slot.SeenAtMs) * 0.001f);
                float pop = math.clamp(ageS / 0.16f, 0.2f, 1f);
                long remMs = math.max(0L, b.ExpiresAtMs - nowMs);
                float melt = remMs < 2000L ? math.clamp(remMs / 2000f, 0.25f, 1f) : 1f;
                float3 up = b.CenterDirection;
                float3 north = PlanetFrame.FromUp(up).North;
                // Top of hex slab (half-height 0.15f) sits flush at SeaLevelM for walkable probe.
                slot.Go.transform.SetPositionAndRotation(
                    (Vector3)planet.ToWorld(up, PlanetLook.SeaLevelM - 0.15f),
                    quaternion.LookRotationSafe(north, up));
                float d = b.RadiusM * 2f * pop;
                slot.Go.transform.localScale = new Vector3(d, 0.15f * math.lerp(0.65f, 1f, melt), d);
                SetColor(slot.Mat, new Color(0.68f, 0.94f, 1f, 0.88f * melt));
                if (!slot.Go.activeSelf)
                {
                    slot.Go.SetActive(true);
                }
            }
        }

        private void SyncUpdrafts(IReadOnlyList<UpdraftZone> updrafts, in PlanetConfig planet, Func<float3, float> groundAltitudeAt, long nowMs)
        {
            int count = math.min(updrafts.Count, MaxUpdrafts);
            while (_updrafts.Count < count)
            {
                _updrafts.Add(CreateUpdraftSlot("UpdraftZone_" + _updrafts.Count));
            }

            for (int i = 0; i < _updrafts.Count; i++)
            {
                DiscSlot slot = _updrafts[i];
                if (i >= count)
                {
                    if (slot.Go.activeSelf)
                    {
                        if (slot.Mist != null) slot.Mist.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                        slot.Go.SetActive(false);
                    }
                    continue;
                }

                UpdraftZone u = updrafts[i];
                float3 up = u.CenterDirection;
                float3 north = PlanetFrame.FromUp(up).North;
                float groundAlt = groundAltitudeAt(up);
                float pulse = 0.88f + 0.12f * math.sin(_clock * 6f + i);
                slot.Go.transform.SetPositionAndRotation(
                    (Vector3)planet.ToWorld(up, groundAlt + 2.4f),
                    quaternion.LookRotationSafe(north, up));
                float d = u.RadiusM * 1.4f;
                slot.Go.transform.localScale = new Vector3(d, 2.4f * pulse, d);
                long remMs = math.max(0L, u.ExpiresAtMs - nowMs);
                float fade = remMs < 1000L ? math.clamp(remMs / 1000f, 0.25f, 1f) : 1f;
                SetColor(slot.Mat, new Color(0.76f, 0.98f, 0.88f, 0.20f * fade));
                if (!slot.Go.activeSelf)
                {
                    slot.Go.SetActive(true);
                }
                if (slot.Mist != null && !slot.Mist.isEmitting)
                {
                    slot.Mist.Play();
                }
            }
        }

        private void SyncPuddles(IReadOnlyList<WaterPuddle> puddles, IReadOnlyList<MudPatch> mud, in PlanetConfig planet, Func<float3, float> groundAltitudeAt, long nowMs)
        {
            int waterCount = math.min(puddles?.Count ?? 0, MaxPuddles);
            int count = waterCount + math.min(mud?.Count ?? 0, MaxPuddles);
            while (_puddles.Count < count)
            {
                _puddles.Add(CreateDisc("WaterPuddle_" + _puddles.Count, new Color(0.22f, 0.68f, 0.98f, 0.56f), withCollider: false, shader: _surfaceShader));
            }

            for (int i = 0; i < _puddles.Count; i++)
            {
                DiscSlot slot = _puddles[i];
                if (i >= count)
                {
                    if (slot.Go.activeSelf) slot.Go.SetActive(false);
                    continue;
                }

                bool isMud = i >= waterCount;
                MudPatch patch = isMud ? mud[i - waterCount] : default;
                WaterPuddle p = isMud ? patch.Footprint : puddles[i];
                float3 up = p.CenterDirection;
                float3 north = PlanetFrame.FromUp(up).North;
                float groundAlt = groundAltitudeAt(up);
                float ripple = isMud ? 1f : 1f + 0.04f * math.sin(_clock * 5f + i * 1.3f);
                slot.Go.transform.SetPositionAndRotation(
                    (Vector3)planet.ToWorld(up, groundAlt + 0.04f),
                    quaternion.LookRotationSafe(north, up));
                float d = p.RadiusM * 2f * ripple;
                slot.Go.transform.localScale = new Vector3(d, 0.025f, d);
                long remMs = math.max(0L, (isMud ? patch.ExpiresAtMs : p.ExpiresAtMs) - nowMs);
                float fade = remMs < 1500L ? math.clamp(remMs / 1500f, 0.2f, 1f) : 1f;
                Color color = !isMud ? new Color(0.22f, 0.68f, 0.98f, 0.56f) :
                    patch.Frozen ? new Color(0.60f, 0.68f, 0.72f, 0.90f) : new Color(0.38f, 0.21f, 0.10f, 0.86f);
                color.a *= fade;
                SetColor(slot.Mat, color);
                if (!slot.Go.activeSelf) slot.Go.SetActive(true);
            }
        }

        private void SyncSteamClouds(IReadOnlyList<SteamCloud> steamClouds, in PlanetConfig planet, Func<float3, float> groundAltitudeAt, float3 downwind, long nowMs)
        {
            int count = steamClouds != null ? math.min(steamClouds.Count, MaxSteams) : 0;
            while (_steams.Count < count)
            {
                _steams.Add(CreateSteamSlot("SteamCloud_" + _steams.Count));
            }

            float3 windDir = math.lengthsq(downwind) > 1e-4f ? math.normalize(downwind) : float3.zero;
            for (int i = 0; i < _steams.Count; i++)
            {
                SteamSlot slot = _steams[i];
                if (i >= count)
                {
                    if (slot.Go.activeSelf)
                    {
                        // Expired steam no longer obscures targets. Let the last wisps fade in world space.
                        if (slot.Ps.isEmitting) slot.Ps.Stop(false, ParticleSystemStopBehavior.StopEmitting);
                        if (slot.Ps.particleCount == 0) slot.Go.SetActive(false);
                    }
                    continue;
                }

                SteamCloud sc = steamClouds[i];
                float3 up = sc.CenterDirection;
                float3 fwd = math.lengthsq(windDir) > 0.1f && math.abs(math.dot(windDir, up)) < 0.95f
                    ? math.normalize(windDir - up * math.dot(windDir, up))
                    : PlanetFrame.FromUp(up).North;
                float groundAlt = groundAltitudeAt(up);
                slot.Go.transform.SetPositionAndRotation(
                    (Vector3)planet.ToWorld(up, groundAlt + 0.6f),
                    quaternion.LookRotationSafe(fwd, up));
                var shape = slot.Ps.shape;
                shape.radius = math.max(0.8f, sc.RadiusM * 0.72f);
                long remMs = math.max(0L, sc.ExpiresAtMs - nowMs);
                var em = slot.Ps.emission;
                em.rateOverTime = 28f * math.smoothstep(0f, 1600f, remMs);
                var velocity = slot.Ps.velocityOverLifetime;
                velocity.z = math.lengthsq(windDir) > 0.1f ? 0.85f : 0f;
                if (!slot.Go.activeSelf) slot.Go.SetActive(true);
                if (!slot.Ps.isEmitting) slot.Ps.Play();
            }
        }

        private void SyncConductionArcs(IReadOnlyList<ConductionArc> arcs, float dt)
        {
            long newest = _lastArcEmittedMs;
            if (arcs != null)
            {
                for (int i = 0; i < arcs.Count; i++)
                {
                    ConductionArc a = arcs[i];
                    if (a.EmittedAtMs <= _lastArcEmittedMs) continue;
                    if (a.EmittedAtMs > newest) newest = a.EmittedAtMs;
                    SpawnArc(a.From, a.To, a.Hop);
                }
            }
            _lastArcEmittedMs = newest;

            for (int i = 0; i < _arcs.Count; i++)
            {
                BeamSlot b = _arcs[i];
                if (!b.Active) continue;
                b.Age += dt;
                if (b.Age >= b.Duration)
                {
                    b.Active = false;
                    b.Go.SetActive(false);
                    continue;
                }
                float alpha = 1f - (b.Age / b.Duration);
                Color c = b.BaseColor;
                c.a = b.BaseColor.a * alpha;
                SetColor(b.Mat, c);
            }
        }

        private void SyncRefractionBeams(IReadOnlyList<RefractionBeam> beams, float dt)
        {
            long newest = _lastBeamEmittedMs;
            if (beams != null)
            {
                for (int i = 0; i < beams.Count; i++)
                {
                    RefractionBeam r = beams[i];
                    if (r.EmittedAtMs <= _lastBeamEmittedMs) continue;
                    if (r.EmittedAtMs > newest) newest = r.EmittedAtMs;
                    SpawnRefractionBeam(r.From, r.To, PlaceholderCreatureViewFactory.ColorOf(r.Element));
                }
            }
            _lastBeamEmittedMs = newest;

            for (int i = 0; i < _refractionBeams.Count; i++)
            {
                BeamSlot b = _refractionBeams[i];
                if (!b.Active) continue;
                b.Age += dt;
                if (b.Age >= b.Duration)
                {
                    b.Active = false;
                    b.Go.SetActive(false);
                    continue;
                }
                float alpha = 1f - (b.Age / b.Duration);
                Color c = b.BaseColor;
                c.a = b.BaseColor.a * alpha;
                SetColor(b.Mat, c);
            }
        }

        private void SyncReactionBursts(IReadOnlyList<ReactionBurstPoint> bursts, in PlanetConfig planet, float dt)
        {
            long newest = _lastBurstEmittedMs;
            if (bursts != null)
            {
                for (int i = 0; i < bursts.Count; i++)
                {
                    ReactionBurstPoint bp = bursts[i];
                    if (bp.EmittedAtMs <= _lastBurstEmittedMs) continue;
                    if (bp.EmittedAtMs > newest) newest = bp.EmittedAtMs;
                    SpawnBurst(bp, in planet);
                }
            }
            _lastBurstEmittedMs = newest;

            for (int i = 0; i < _bursts.Count; i++)
            {
                BurstSlot s = _bursts[i];
                if (!s.Active) continue;
                s.Age += dt;
                if (s.Age >= s.Duration)
                {
                    s.Active = false;
                    s.Go.SetActive(false);
                    continue;
                }
                float k = s.Age / s.Duration;
                float d = math.lerp(0.35f, s.MaxDiameter, k);
                s.Go.transform.localScale = new Vector3(d, 0.08f, d);
                Color c = s.BaseColor;
                c.a = s.BaseColor.a * (1f - k);
                SetColor(s.Mat, c);
            }
        }

        private void SyncBattleRing(in BattleRing battleRing, in PlanetConfig planet, Func<float3, float> groundAltitudeAt)
        {
            if (battleRing.IsActive)
            {
                float3 up = battleRing.CenterDirection;
                float3 north = PlanetFrame.FromUp(up).North;
                float groundAlt = groundAltitudeAt(up);
                _battleRing.Go.transform.SetPositionAndRotation(
                    (Vector3)planet.ToWorld(up, groundAlt + 0.08f),
                    quaternion.LookRotationSafe(north, up));
                float d = battleRing.RadiusM * 2f;
                _battleRing.Go.transform.localScale = new Vector3(d, 0.06f, d);
                if (!_battleRing.Go.activeSelf)
                {
                    _battleRing.Go.SetActive(true);
                }
            }
            else if (_battleRing.Go.activeSelf)
            {
                _battleRing.Go.SetActive(false);
            }
        }

        private void SyncSolarFlareOverlay(bool active)
        {
            if (_flareOverlay.Go == null) return;
            Camera cam = active ? Camera.main : null;
            if (!active || cam == null)
            {
                if (_flareOverlay.Go.activeSelf) _flareOverlay.Go.SetActive(false);
                return;
            }

            Transform ct = cam.transform;
            _flareOverlay.Go.transform.SetPositionAndRotation(ct.position + ct.forward * 0.6f, ct.rotation);
            float a = 0.16f + 0.10f * math.sin(_clock * 9f);
            SetColor(_flareOverlay.Mat, new Color(1f, 0.90f, 0.48f, a));
            if (!_flareOverlay.Go.activeSelf) _flareOverlay.Go.SetActive(true);
        }

        private void SpawnArc(float3 from, float3 to, int hop)
        {
            BeamSlot slot = AcquireBeamSlot(_arcs, MaxArcs, "ConductionArc", 7, 0.11f, _boltShader);
            Vector3 a = (Vector3)from;
            Vector3 b = (Vector3)to;
            Vector3 diff = b - a;
            Vector3 dir = diff.sqrMagnitude > 1e-6f ? diff.normalized : Vector3.forward;
            Vector3 up = a.sqrMagnitude > 1e-6f ? a.normalized : Vector3.up;
            Vector3 side = Vector3.Cross(dir, up);
            if (side.sqrMagnitude < 1e-6f) side = Vector3.right;
            else side.Normalize();

            int count = _linePositions.Length;
            uint seed = (uint)(math.hash(from) ^ (uint)(hop * 7919) ^ (uint)(_clock * 100f));
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / (count - 1);
                Vector3 p = Vector3.Lerp(a, b, t);
                if (i > 0 && i < count - 1)
                {
                    seed = seed * 1664525u + 1013904223u;
                    float j1 = ((seed & 0xFF) / 127.5f - 1f) * 0.45f;
                    float j2 = (((seed >> 8) & 0xFF) / 127.5f - 1f) * 0.25f;
                    p += side * j1 + up * (0.15f + j2);
                }
                _linePositions[i] = p;
            }

            slot.Line.positionCount = count;
            slot.Line.SetPositions(_linePositions);
            Color col = new Color(0.96f, 0.94f, 0.35f, 0.95f);
            slot.BaseColor = col;
            slot.Duration = 0.28f;
            slot.Age = 0f;
            slot.Active = true;
            SetColor(slot.Mat, col);
            slot.Go.SetActive(true);
        }

        private void SpawnRefractionBeam(float3 from, float3 to, Color color)
        {
            BeamSlot slot = AcquireBeamSlot(_refractionBeams, MaxBeams, "RefractionBeam", 2, 0.16f, _unlitShader);
            slot.Line.positionCount = 2;
            slot.Line.SetPosition(0, (Vector3)from);
            slot.Line.SetPosition(1, (Vector3)to);
            Color col = new Color(color.r, color.g, color.b, 0.92f);
            slot.BaseColor = col;
            slot.Duration = 0.36f;
            slot.Age = 0f;
            slot.Active = true;
            SetColor(slot.Mat, col);
            slot.Go.SetActive(true);
        }

        private void SpawnBurst(in ReactionBurstPoint bp, in PlanetConfig planet)
        {
            BurstSlot slot = null;
            for (int i = 0; i < _bursts.Count; i++)
            {
                if (!_bursts[i].Active) { slot = _bursts[i]; break; }
            }
            if (slot == null)
            {
                if (_bursts.Count < MaxBursts)
                {
                    var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    go.name = "ReactionBurst_" + _bursts.Count;
                    go.transform.SetParent(_root, false);
                    Collider cylCol = go.GetComponent<Collider>();
                    if (cylCol != null) Object.Destroy(cylCol);
                    Material mat = CreateTranslucentMat(_unlitShader, Color.white);
                    var br = go.GetComponent<Renderer>();
                    br.sharedMaterial = mat;
                    br.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    br.receiveShadows = false;

                    var psGo = new GameObject("BurstMotes");
                    psGo.transform.SetParent(go.transform, false);
                    var ps = psGo.AddComponent<ParticleSystem>();
                    ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    var main = ps.main;
                    main.playOnAwake = false;
                    main.simulationSpace = ParticleSystemSimulationSpace.World;
                    main.maxParticles = 48;
                    main.startSize = new ParticleSystem.MinMaxCurve(0.14f, 0.28f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 5.2f);
                    main.startLifetime = new ParticleSystem.MinMaxCurve(0.32f, 0.55f);
                    var shape = ps.shape;
                    shape.shapeType = ParticleSystemShapeType.Sphere;
                    shape.radius = 0.4f;
                    // PA-06-03: White-hot impact core -> elemental tint -> crisp shrink-out.
                    var colLife = ps.colorOverLifetime;
                    colLife.enabled = true;
                    var bg = new Gradient();
                    bg.SetKeys(
                        new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.92f, 0.96f, 1f), 0.35f), new GradientColorKey(new Color(0.76f, 0.82f, 0.96f), 1f) },
                        new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.85f, 0.4f), new GradientAlphaKey(0f, 1f) });
                    colLife.color = bg;
                    var szLife = ps.sizeOverLifetime;
                    szLife.enabled = true;
                    szLife.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.55f), new Keyframe(0.22f, 1.15f), new Keyframe(1f, 0.15f)));
                    var sr = psGo.GetComponent<ParticleSystemRenderer>();
                    sr.sharedMaterial = _moteMat;
                    sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    sr.receiveShadows = false;

                    slot = new BurstSlot { Go = go, Mat = mat, Ps = ps };
                    _bursts.Add(slot);
                }
                else
                {
                    slot = _bursts[0];
                }
            }

            float3 up = planet.ToDirection(bp.Position);
            float3 north = PlanetFrame.FromUp(up).North;
            Color col = PlaceholderCreatureViewFactory.ColorOf(bp.Element);
            col.a = 0.58f;
            slot.Go.transform.SetPositionAndRotation((Vector3)(bp.Position + up * 0.12f), quaternion.LookRotationSafe(north, up));
            slot.Go.transform.localScale = new Vector3(0.4f, 0.08f, 0.4f);
            slot.BaseColor = col;
            slot.MaxDiameter = math.max(1.5f, bp.RadiusM * 2f);
            slot.Duration = 0.52f;
            slot.Age = 0f;
            slot.Active = true;
            SetColor(slot.Mat, col);
            var pmain = slot.Ps.main;
            pmain.startColor = new Color(col.r, col.g, col.b, 0.95f);
            slot.Go.SetActive(true);
            slot.Ps.Emit(16);
        }

        private BeamSlot AcquireBeamSlot(List<BeamSlot> list, int max, string prefix, int maxPositions, float width, Shader shader)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (!list[i].Active) return list[i];
            }
            if (list.Count < max)
            {
                var go = new GameObject(prefix + "_" + list.Count);
                go.transform.SetParent(_root, false);
                var lr = go.AddComponent<LineRenderer>();
                lr.useWorldSpace = true;
                lr.positionCount = maxPositions;
                // PA-06-03: Tapered anime energy beam width + luminous core-to-cool-tail gradient.
                lr.widthCurve = new AnimationCurve(
                    new Keyframe(0f, 0.85f),
                    new Keyframe(0.25f, 1.0f),
                    new Keyframe(1f, 0.45f));
                lr.widthMultiplier = width;
                var lg = new Gradient();
                lg.SetKeys(
                    new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.95f, 0.98f, 1f), 0.45f), new GradientColorKey(new Color(0.78f, 0.88f, 1f), 1f) },
                    new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(0.65f, 1f) });
                lr.colorGradient = lg;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                lr.receiveShadows = false;
                Material mat = CreateTranslucentMat(shader, Color.white);
                lr.sharedMaterial = mat;
                go.SetActive(false);
                var created = new BeamSlot { Go = go, Line = lr, Mat = mat };
                list.Add(created);
                return created;
            }
            return list[0];
        }

        private DiscSlot CreateHexIceBridge(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_root, false);
            go.AddComponent<MeshFilter>().sharedMesh = _hexMesh;
            Material mat = CreateTranslucentMat(_surfaceShader, new Color(0.68f, 0.94f, 1f, 0.88f));
            mat.EnableKeyword("_ICE");
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            // Keep convex MeshCollider so SphericalCharacter.ProbeGround walks across frozen water cleanly.
            var mc = go.AddComponent<MeshCollider>();
            mc.sharedMesh = _hexMesh;
            mc.convex = true;
            go.SetActive(false);
            return new DiscSlot { Go = go, Mat = mat };
        }

        private DiscSlot CreateUpdraftSlot(string name)
        {
            DiscSlot slot = CreateDisc(name, new Color(0.76f, 0.98f, 0.88f, 0.22f), withCollider: false, shader: _surfaceShader);
            slot.Mat.EnableKeyword("_UPDRAFT");
            slot.Mat.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
            var psGo = new GameObject("HelicalMist");
            psGo.transform.SetParent(slot.Go.transform, false);
            psGo.transform.localPosition = new Vector3(0f, -0.8f, 0f);
            psGo.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            var ps = psGo.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.maxParticles = 36;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.3f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.22f);
            // The circle emits radially. Its local Z points along the updraft after rotation.
            main.startSpeed = 0f;
            main.startColor = new Color(0.8f, 1f, 0.92f, 0.72f);
            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.Local;
            vel.z = 1.55f;
            vel.orbitalZ = 2.6f;
            var em = ps.emission;
            em.rateOverTime = 24f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = 0.45f;
            // PA-06-03: Soft fade-in/out wind mist with slender rising taper.
            var uCol = ps.colorOverLifetime;
            uCol.enabled = true;
            var ug = new Gradient();
            ug.SetKeys(
                new[] { new GradientColorKey(new Color(0.92f, 1f, 0.96f), 0f), new GradientColorKey(new Color(0.74f, 0.94f, 0.98f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.9f, 0.2f), new GradientAlphaKey(0.7f, 0.72f), new GradientAlphaKey(0f, 1f) });
            uCol.color = ug;
            var uSz = ps.sizeOverLifetime;
            uSz.enabled = true;
            uSz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.5f), new Keyframe(0.35f, 1.0f), new Keyframe(1f, 0.35f)));
            var sr = psGo.GetComponent<ParticleSystemRenderer>();
            sr.sharedMaterial = _moteMat;
            sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            sr.receiveShadows = false;
            slot.Mist = ps;
            return slot;
        }

        private SteamSlot CreateSteamSlot(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_root, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 48;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.1f, 1.9f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.92f, 1.55f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.14f, 0.48f);
            var velocity = ps.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.Local;
            velocity.y = 1.1f;
            var curl = ps.noise;
            curl.enabled = true;
            curl.quality = ParticleSystemNoiseQuality.Low;
            curl.strength = 0.36f;
            curl.frequency = 0.8f;
            curl.scrollSpeed = 0.45f;
            main.startColor = new Color(0.98f, 0.99f, 1f, 0.42f);
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 1.4f;
            shape.scale = new Vector3(1f, 0.18f, 1f);
            var em = ps.emission;
            em.rateOverTime = 24f;
            // PA-06-03: Warm-white steam puff expanding into cool translucent mist.
            var sCol = ps.colorOverLifetime;
            sCol.enabled = true;
            var sg = new Gradient();
            sg.SetKeys(
                new[] { new GradientColorKey(new Color(1f, 0.99f, 0.97f), 0f), new GradientColorKey(new Color(0.84f, 0.90f, 0.97f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.85f, 0.18f), new GradientAlphaKey(0.55f, 0.68f), new GradientAlphaKey(0f, 1f) });
            sCol.color = sg;
            var sSz = ps.sizeOverLifetime;
            sSz.enabled = true;
            sSz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.52f, 1f, 1.95f));
            var sr = go.GetComponent<ParticleSystemRenderer>();
            sr.sharedMaterial = _moteMat;
            sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            sr.receiveShadows = false;
            var profile = new MaterialPropertyBlock();
            profile.SetFloat("_Precipitation", -1f);
            sr.SetPropertyBlock(profile);
            go.SetActive(false);
            return new SteamSlot { Go = go, Ps = ps };
        }

        private DiscSlot CreateOverlayQuad(string name, Color color)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = name;
            go.transform.SetParent(_root, false);
            go.transform.localScale = new Vector3(4f, 4f, 1f);
            Collider col = go.GetComponent<Collider>();
            if (col != null) Object.Destroy(col);
            Material mat = CreateTranslucentMat(_unlitShader, color);
            var orr = go.GetComponent<Renderer>();
            orr.sharedMaterial = mat;
            orr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            orr.receiveShadows = false;
            go.SetActive(false);
            return new DiscSlot { Go = go, Mat = mat };
        }

        private DiscSlot CreateDisc(string name, Color color, bool withCollider, Shader shader = null)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.transform.SetParent(_root, false);
            if (!withCollider)
            {
                Collider col = go.GetComponent<Collider>();
                if (col != null)
                {
                    Object.Destroy(col);
                }
            }

            Material mat = CreateTranslucentMat(shader ?? _unlitShader, color);
            var dr = go.GetComponent<Renderer>();
            dr.sharedMaterial = mat;
            dr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            dr.receiveShadows = false;
            go.SetActive(false);
            return new DiscSlot { Go = go, Mat = mat };
        }

        private static Material CreateTranslucentMat(Shader shader, Color color)
        {
            Material mat = shader != null ? new Material(shader) : new Material(Shader.Find("Standard"));
            if (mat.HasProperty("_Surface"))
            {
                mat.SetFloat("_Surface", 1f);
            }

            if (mat.HasProperty("_SrcBlend"))
            {
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            }

            if (mat.HasProperty("_ZWrite"))
            {
                mat.SetInt("_ZWrite", 0);
            }

            mat.renderQueue = 3000;
            SetColor(mat, color);
            return mat;
        }

        private static Mesh BuildHexPrismMesh()
        {
            const int sides = 6;
            const float radius = 0.5f;
            const float crownRadius = 0.42f;
            const float shoulderY = 0.68f;
            var mesh = new Mesh { name = "HexIceSlab" };
            // PA-18 (stacked on PA-06-03): 6-vertex-per-side chamfered ice slab (frost top -> bright bevel rim -> glacial side -> deep ice base).
            var verts = new Vector3[sides * 6 + 2];
            int topCenter = sides * 6;
            int botCenter = topCenter + 1;
            verts[topCenter] = new Vector3(0f, 1f, 0f);
            verts[botCenter] = new Vector3(0f, -1f, 0f);

            var tris = new int[sides * 18];
            int t = 0;
            for (int i = 0; i < sides; i++)
            {
                float a0 = i * (2f * Mathf.PI / sides);
                float a1 = (i + 1) * (2f * Mathf.PI / sides);
                float c0 = Mathf.Cos(a0), s0 = Mathf.Sin(a0);
                float c1 = Mathf.Cos(a1), s1 = Mathf.Sin(a1);
                Vector3 p0Top = new Vector3(c0 * crownRadius, 1f, s0 * crownRadius);
                Vector3 p1Top = new Vector3(c1 * crownRadius, 1f, s1 * crownRadius);
                Vector3 p0Sh = new Vector3(c0 * radius, shoulderY, s0 * radius);
                Vector3 p1Sh = new Vector3(c1 * radius, shoulderY, s1 * radius);
                Vector3 p0Bot = new Vector3(c0 * radius, -1f, s0 * radius);
                Vector3 p1Bot = new Vector3(c1 * radius, -1f, s1 * radius);

                int vBase = i * 6;
                verts[vBase + 0] = p0Top;
                verts[vBase + 1] = p1Top;
                verts[vBase + 2] = p0Sh;
                verts[vBase + 3] = p1Sh;
                verts[vBase + 4] = p0Bot;
                verts[vBase + 5] = p1Bot;

                // Top face
                tris[t++] = topCenter;
                tris[t++] = vBase + 1;
                tris[t++] = vBase + 0;
                // Chamfered crystal rim
                tris[t++] = vBase + 0;
                tris[t++] = vBase + 1;
                tris[t++] = vBase + 2;
                tris[t++] = vBase + 1;
                tris[t++] = vBase + 3;
                tris[t++] = vBase + 2;
                // Side wall
                tris[t++] = vBase + 2;
                tris[t++] = vBase + 3;
                tris[t++] = vBase + 4;
                tris[t++] = vBase + 3;
                tris[t++] = vBase + 5;
                tris[t++] = vBase + 4;
                // Bottom face
                tris[t++] = botCenter;
                tris[t++] = vBase + 4;
                tris[t++] = vBase + 5;
            }

            // Note: intentionally left readable because CreateHexIceBridge binds _hexMesh lazily to convex MeshColliders.
            var colors = new Color[verts.Length];
            colors[topCenter] = new Color(1.00f, 1.00f, 1.00f, 1f);
            colors[botCenter] = new Color(0.56f, 0.72f, 0.92f, 1f);
            for (int i = 0; i < sides; i++)
            {
                int vBase = i * 6;
                float facet = (i & 1) == 0 ? 1.0f : 0.93f;
                colors[vBase + 0] = new Color(0.98f * facet, 1.00f, 1.00f, 1f);
                colors[vBase + 1] = new Color(0.98f * facet, 1.00f, 1.00f, 1f);
                colors[vBase + 2] = new Color(0.86f * facet, 0.96f * facet, 1.00f, 1f);
                colors[vBase + 3] = new Color(0.86f * facet, 0.96f * facet, 1.00f, 1f);
                colors[vBase + 4] = new Color(0.58f * facet, 0.76f * facet, 0.95f, 1f);
                colors[vBase + 5] = new Color(0.58f * facet, 0.76f * facet, 0.95f, 1f);
            }

            mesh.vertices = verts;
            mesh.colors = colors;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void SetColor(Material mat, Color color)
        {
            if (mat == null) return;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            else if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
        }

        private static void DestroySlotList(List<DiscSlot> list)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Go != null) Object.Destroy(list[i].Go);
                if (list[i].Mat != null) Object.Destroy(list[i].Mat);
            }

            list.Clear();
        }

        private static void DestroyBeams(List<BeamSlot> list)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Go != null) Object.Destroy(list[i].Go);
                if (list[i].Mat != null) Object.Destroy(list[i].Mat);
            }

            list.Clear();
        }
    }
}
