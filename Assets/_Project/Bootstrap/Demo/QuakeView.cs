using System;
using System.Collections.Generic;
using Cosmimera.Combat;
using Cosmimera.Core.Contracts;
using Cosmimera.Planet;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;
using Object = UnityEngine.Object;


namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// Presentation of rule-layer quakes (P3-22, planet-world.md#地震噴發): foreshock dust and shake, glowing cracks,
    /// lava fountains and smoke through the eruption, lava that spreads beside each crack and cools to black rock,
    /// and volcanic bombs arcing onto their warning circles.
    /// </summary>
    /// <remarks>
    /// Reads Encounter.Quakes / PendingBombs; never writes rule state. The terrain is not deformed: cracks and rock
    /// are ribbons laid on the ground. Black rock stays until the player leaves the quake's region.
    /// </remarks>
    internal sealed class QuakeView
    {
        private const int RibbonPoints = 44;
        private const int BranchPoints = 12;
        private const int RibbonCols = 6;
        private const int RingPoints = 36;
        private const int MaxBombs = 16;
        private const float BombArcM = 12f;


        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int LegacyColorId = Shader.PropertyToID("_Color");


        private struct Vent
        {
            public float3 WorldPos;
            public float3 Up;
            public float3 East;
            public float3 North;
            public float NextBurstAt;
            public float BurstUntil;
            public float PeakSpeed;
            public float SpreadDeg;
            public float TiltEast;
            public float TiltNorth;
            public int LightIndex;
        }


        private sealed class Scar
        {
            public int Region;
            public long Key;
            public Quake Quake;
            public System.Random Rng;
            public readonly List<GameObject> Objects = new List<GameObject>();
            public readonly List<Material> Materials = new List<Material>();
            public readonly List<ParticleSystem> Jets = new List<ParticleSystem>();
            public readonly List<ParticleSystem> Smoke = new List<ParticleSystem>();
            public readonly List<ParticleSystem> MagmaBlobs = new List<ParticleSystem>();
            public readonly List<ParticleSystem> MagmaSparks = new List<ParticleSystem>();
            public readonly List<Vent> Vents = new List<Vent>();
            public readonly List<Light> Glows = new List<Light>();
            public bool Opened;
        }


        private readonly Transform _root;
        private readonly Material _lavaTemplate;
        private readonly Material _fireMote;
        private readonly Material _smokeMote;
        private readonly Material _ringMat;
        private readonly Material _bombMat;
        private readonly Material _magmaMat;
        private readonly Mesh _bombMesh;
        private readonly Mesh _magmaBlobMesh;
        private readonly int _bombColorPropId;
        private readonly MaterialPropertyBlock _bombMpb = new MaterialPropertyBlock();
        private readonly List<Scar> _scars = new List<Scar>();
        private readonly List<float3> _lastVentWorlds = new List<float3>(8);
        private readonly List<float3> _lastVentUps = new List<float3>(8);
        private readonly ParticleSystem _dust;
        private readonly ParticleSystem _trail;
        private readonly LineRenderer[] _rings = new LineRenderer[MaxBombs];
        private readonly Transform[] _balls = new Transform[MaxBombs];
        private readonly MeshRenderer[] _ballRenderers = new MeshRenderer[MaxBombs];
        private readonly float3[] _bombRingDir = new float3[MaxBombs];
        private readonly float3[] _bombFromDir = new float3[MaxBombs];
        private readonly float3[] _bombFromWorld = new float3[MaxBombs];
        private readonly float3[] _bombToWorld = new float3[MaxBombs];
        private readonly bool[] _bombCached = new bool[MaxBombs];
        private readonly List<Vector3> _ribbonVerts = new List<Vector3>(1024);
        private readonly List<Vector2> _ribbonUvs = new List<Vector2>(1024);
        private readonly List<Color> _ribbonColors = new List<Color>(1024);
        private readonly List<int> _ribbonTris = new List<int>(4096);
        private readonly float2[] _centerline = new float2[RibbonPoints];
        private readonly float2[] _branchline = new float2[BranchPoints];
        private float _clock;


        /// <summary>Number of quakes with something drawn (for tests).</summary>
        /// <remarks>Pre: none. Post: ≥ 0. Side effects: none.</remarks>
        internal int ScarCount => _scars.Count;


        /// <summary>Creates the pools under <paramref name="parent"/>.</summary>
        /// <remarks>Pre: parent non-null. Post: nothing drawn. Side effects: GameObjects and materials.</remarks>
        internal QuakeView(Transform parent)
        {
            Contract.Requires(parent != null, "parent required");
            _root = new GameObject("Quakes").transform;
            _root.SetParent(parent, false);
            _lavaTemplate = new Material(Resources.Load<Shader>("LavaFlow"));
            _fireMote = new Material(Resources.Load<Shader>("FireMote"));
            _smokeMote = new Material(Resources.Load<Shader>("WeatherMote"));
            _ringMat = new Material(Resources.Load<Shader>("LightningBolt"));
            _bombMat = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { color = new Color(1f, 0.55f, 0.15f), enableInstancing = true };
            _bombColorPropId = _bombMat.HasProperty(BaseColorId) ? BaseColorId : LegacyColorId;
            _bombMesh = BuildVolcanicBombMesh();
            _magmaBlobMesh = BuildMagmaBlobMesh();
            Shader debrisShader = Resources.Load<Shader>("DebrisMote");
            if (debrisShader != null)
            {
                _magmaMat = new Material(debrisShader) { enableInstancing = true };
                _magmaMat.SetColor("_BaseColor", new Color(1f, 0.85f, 0.55f, 1f));
                _magmaMat.SetFloat("_Emissive", 1.65f);
            }
            else
            {
                _magmaMat = new Material(Shader.Find("Universal Render Pipeline/Unlit"))
                {
                    color = new Color(1f, 0.55f, 0.12f, 1f),
                    enableInstancing = true,
                };
            }
            _dust = Emitter("Foreshock dust", _root, _smokeMote, 300, 2.4f, new Color(0.55f, 0.48f, 0.4f, 0.5f), 0.4f, 1.4f,
                new Color(1f, 0.94f, 0.84f), new Color(0.72f, 0.72f, 0.78f));
            _trail = Emitter("Bomb trails", _root, _smokeMote, 400, 2.2f, new Color(0.22f, 0.17f, 0.15f, 0.72f), 0.5f, 1.2f,
                new Color(1f, 0.76f, 0.52f), new Color(0.52f, 0.55f, 0.64f));
            for (int i = 0; i < MaxBombs; i++)
            {
                var go = new GameObject("Bomb ring " + i);
                go.transform.SetParent(_root, false);
                LineRenderer ring = go.AddComponent<LineRenderer>();
                ring.sharedMaterial = _ringMat;
                ring.useWorldSpace = true;
                ring.loop = true;
                ring.positionCount = RingPoints;
                ring.alignment = LineAlignment.View;
                // PA-21: Crisp 1-tier angular corners for sculpted Clash Royale impact telegraph rings.
                ring.numCornerVertices = 0;
                ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                ring.receiveShadows = false;
                ring.enabled = false;
                _rings[i] = ring;


                // PA-21: Shared 1-tier beveled volcanic basalt boulder mesh (14V/24T vs 515V/768T Sphere).
                var ball = new GameObject("Bomb " + i);
                ball.transform.SetParent(_root, false);
                ball.transform.localScale = Vector3.one * 0.95f;
                ball.AddComponent<MeshFilter>().sharedMesh = _bombMesh;
                var br = ball.AddComponent<MeshRenderer>();
                br.sharedMaterial = _bombMat;
                br.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                br.receiveShadows = false;
                ball.SetActive(false);
                _balls[i] = ball.transform;
                _ballRenderers[i] = br;
            }
        }


        /// <summary>Releases materials (GameObjects go with the parent).</summary>
        /// <remarks>Pre: none. Post: materials destroyed. Side effects: destroys assets.</remarks>
        internal void Dispose()
        {
            foreach (Scar s in _scars) Clear(s);
            _scars.Clear();
            Object.Destroy(_lavaTemplate);
            Object.Destroy(_fireMote);
            Object.Destroy(_smokeMote);
            Object.Destroy(_ringMat);
            Object.Destroy(_bombMat);
            Object.Destroy(_magmaMat);
            Object.Destroy(_bombMesh);
            Object.Destroy(_magmaBlobMesh);
        }


        /// <summary>Draws the quakes and bombs for this frame and returns the camera shake they cause.</summary>
        /// <remarks>
        /// Pre: quakes and bombs from the same Encounter tick; groundAltitude maps a unit direction to metres above the
        ///      radius; dt ≥ 0; darkness in [0, 1] (1 = night); playerRegion is the player's region now.
        /// Post: one scar per quake the player has seen start; scars of other regions are removed once their lava has
        ///       cooled. Returns shake in metres (0 when no quake is near).
        /// Side effects: GameObjects, meshes, particles, lights.
        /// </remarks>
        internal float Sync(IReadOnlyList<Quake> quakes, IReadOnlyList<VolcanicBomb> bombs, in PlanetConfig planet,
            Func<float3, float> groundAltitude, long nowMs, float3 player, int playerRegion, float darkness, float dt, VolcanicBomb? craterBomb = null)
        {
            Contract.Requires(quakes != null && bombs != null && groundAltitude != null && dt >= 0f, "inputs required; dt >= 0");
            _clock += dt;
            float3 up = planet.ToDirection(player);
            float shake = 0f;
            for (int qi = 0; qi < quakes.Count; qi++)
            {
                Quake q = quakes[qi];
                if (nowMs < q.StartMs) continue;
                long key = q.Region * 1_000_000_000L + q.Window;
                Scar scar = Find(key);
                if (scar == null)
                {
                    scar = new Scar { Region = q.Region, Key = key, Quake = q };
                    _scars.Add(scar);
                }


                scar.Quake = q;
            }


            for (int i = _scars.Count - 1; i >= 0; i--)
            {
                Scar s = _scars[i];
                Quake q = s.Quake;
                if (s.Region != playerRegion && nowMs > q.CoolEndMs)
                {
                    Clear(s);
                    _scars.RemoveAt(i);
                    continue;
                }


                float near = math.saturate(1f - NearestM(q, up, planet.Radius) / 160f);
                if (nowMs < q.CrackMs)
                {
                    // Foreshock: builds from a tremor to a heave just before the ground splits.
                    float build = (nowMs - q.StartMs) / (float)QuakeSchedule.ForeshockMs;
                    shake = math.max(shake, near * math.lerp(0.015f, 0.09f, build * build));
                    Dust(planet, player, up, near * (0.3f + build), dt);
                    continue;
                }


                if (!s.Opened)
                {
                    Open(s, planet, groundAltitude);
                    if (nowMs - q.CrackMs < 600) shake = math.max(shake, near * 0.22f);
                }


                bool erupting = nowMs < q.EruptEndMs;
                if (erupting) shake = math.max(shake, near * (nowMs - q.CrackMs < 600 ? 0.22f : 0.035f));
                Animate(s, nowMs, erupting, darkness, planet, up);
            }


            DrawBombs(bombs, planet, groundAltitude, nowMs, craterBomb);
            return shake;
        }


        private Scar Find(long key)
        {
            foreach (Scar s in _scars) if (s.Key == key) return s;
            return null;
        }


        private static float NearestM(Quake q, float3 up, float radius)
        {
            float best = float.MaxValue;
            foreach (QuakeCrack c in q.Cracks) best = math.min(best, Encounter.CrackDistanceM(c, up, radius));
            return best;
        }


        private void Open(Scar s, in PlanetConfig planet, Func<float3, float> groundAltitude)
        {
            s.Opened = true;
            s.Rng = new System.Random(unchecked((int)(s.Key * 197 + 17)));
            int index = 0;
            foreach (QuakeCrack crack in s.Quake.Cracks)
            {
                // Presentation-only jitter: a stable per-crack seed so the zigzag does not shimmer between frames.
                int lightIdx = index;
                var random = new System.Random(unchecked((int)(s.Key * 31 + index++)));
                Material lava = new Material(_lavaTemplate);
                lava.SetFloat("_Seed", (float)random.NextDouble() * 100f);
                s.Materials.Add(lava);
                var go = new GameObject("Lava ribbon");
                go.transform.SetParent(_root, false);
                go.AddComponent<MeshFilter>().sharedMesh = Ribbon(crack, planet, groundAltitude, random);
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = lava;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                s.Objects.Add(go);


                float3 mid = planet.ToWorld(crack.Center, groundAltitude(crack.Center));
                Quaternion along = Quaternion.LookRotation((Vector3)crack.Along, (Vector3)crack.Center);
                ParticleSystem jet = Emitter("Lava fountain", _root, _fireMote, 500, 1.8f, new Color(1f, 0.64f, 0.18f, 0.95f), 0.4f, 1.3f,
                    new Color(1f, 0.96f, 0.66f), new Color(0.45f, 0.12f, 0.08f));
                Place(jet, mid, along, crack.LengthM);
                var jm = jet.main;
                jm.startSpeed = new ParticleSystem.MinMaxCurve(9f, 20f);
                // Streaks, not motes: a fountain of molten rock reads by its arcs.
                var streak = jet.GetComponent<ParticleSystemRenderer>();
                streak.renderMode = ParticleSystemRenderMode.Stretch;
                streak.velocityScale = 0.12f;
                streak.lengthScale = 1f;
                SetForce(jet, -crack.Center * 9.81f);
                var jetEmission = jet.emission;
                jetEmission.enabled = true;
                jetEmission.rateOverTime = 4f * crack.LengthM;
                ParticleSystem smoke = Emitter("Eruption smoke", _root, _smokeMote, 300, 7f, new Color(0.18f, 0.15f, 0.15f, 0.75f), 2f, 5f,
                    new Color(1f, 0.72f, 0.48f), new Color(0.56f, 0.60f, 0.70f));
                Place(smoke, mid, along, crack.LengthM);
                var sm = smoke.main;
                sm.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 4f);
                SetForce(smoke, crack.Center * 0.6f);
                var smokeEmission = smoke.emission;
                smokeEmission.enabled = true;
                smokeEmission.rateOverTime = 1.2f * crack.LengthM;
                s.Jets.Add(jet);
                s.Smoke.Add(smoke);
                s.Objects.Add(jet.gameObject);
                s.Objects.Add(smoke.gameObject);


                // Randomized geyser magma pools (3D glowing chunks + high-velocity bright arcs).
                ParticleSystem blobs = Emitter("Magma blobs", _root, _magmaMat, 320, 2.2f, Color.white, 0.42f, 1.05f,
                    new Color(1f, 0.92f, 0.45f), new Color(1f, 0.28f, 0.04f));
                Place(blobs, mid, along, crack.LengthM);
                var bm = blobs.main;
                bm.startRotation3D = true;
                bm.startRotationX = new ParticleSystem.MinMaxCurve(0f, 2f * math.PI);
                bm.startRotationY = new ParticleSystem.MinMaxCurve(0f, 2f * math.PI);
                bm.startRotationZ = new ParticleSystem.MinMaxCurve(0f, 2f * math.PI);
                bm.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.92f, 0.45f), new Color(1f, 0.28f, 0.04f));
                var bSpin = blobs.rotationOverLifetime;
                bSpin.enabled = true;
                bSpin.separateAxes = true;
                bSpin.x = new ParticleSystem.MinMaxCurve(-6f, 6f);
                bSpin.y = new ParticleSystem.MinMaxCurve(-5f, 5f);
                bSpin.z = new ParticleSystem.MinMaxCurve(-6f, 6f);
                var bGrow = blobs.sizeOverLifetime;
                bGrow.enabled = true;
                bGrow.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                    new Keyframe(0f, 0.35f), new Keyframe(0.28f, 1.0f), new Keyframe(1f, 0.25f)));
                SetForce(blobs, -crack.Center * 13.5f);
                var bRen = blobs.GetComponent<ParticleSystemRenderer>();
                bRen.renderMode = ParticleSystemRenderMode.Mesh;
                bRen.mesh = _magmaBlobMesh;
                bRen.alignment = ParticleSystemRenderSpace.Local;
                bRen.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                bRen.receiveShadows = false;
                s.MagmaBlobs.Add(blobs);
                s.Objects.Add(blobs.gameObject);

                ParticleSystem sparks = Emitter("Magma geyser sparks", _root, _fireMote, 480, 1.6f, new Color(1f, 0.72f, 0.22f, 1f), 0.35f, 1.05f,
                    new Color(1f, 0.98f, 0.74f), new Color(0.95f, 0.26f, 0.04f));
                Place(sparks, mid, along, crack.LengthM);
                SetForce(sparks, -crack.Center * 13f);
                var spRen = sparks.GetComponent<ParticleSystemRenderer>();
                spRen.renderMode = ParticleSystemRenderMode.Stretch;
                spRen.velocityScale = 0.16f;
                spRen.lengthScale = 1.4f;
                s.MagmaSparks.Add(sparks);
                s.Objects.Add(sparks.gameObject);

                // Register 3-5 randomized magma vents captured while building the fissure ribbon.
                for (int vi = 0; vi < _lastVentWorlds.Count; vi++)
                {
                    float3 vUp = _lastVentUps[vi];
                    PlanetFrame vf = PlanetFrame.FromUp(vUp);
                    float immediate = vi < 2 ? (float)s.Rng.NextDouble() * 0.4f : 0.4f + (float)s.Rng.NextDouble() * 1.8f;
                    s.Vents.Add(new Vent
                    {
                        WorldPos = _lastVentWorlds[vi] + vUp * 0.25f,
                        Up = vUp,
                        East = vf.East,
                        North = vf.North,
                        NextBurstAt = _clock + immediate,
                        BurstUntil = -1f,
                        PeakSpeed = 15f + (float)s.Rng.NextDouble() * 12f,
                        SpreadDeg = 12f + (float)s.Rng.NextDouble() * 14f,
                        LightIndex = lightIdx,
                    });
                }


                var light = new GameObject("Lava glow").AddComponent<Light>();
                light.transform.SetParent(_root, false);
                light.transform.position = (Vector3)(mid + crack.Center * 2f);
                light.type = LightType.Point;
                light.color = new Color(1f, 0.45f, 0.15f);
                light.range = 6f + crack.LengthM * 0.6f;
                light.shadows = LightShadows.None;
                s.Glows.Add(light);
                s.Objects.Add(light.gameObject);
            }
        }


        private void Animate(Scar s, long nowMs, bool erupting, float darkness, in PlanetConfig planet, float3 up)
        {
            Quake q = s.Quake;
            float spread = erupting
                ? math.lerp(0.2f, 1f, math.saturate((nowMs - q.CrackMs) / (float)(q.EruptEndMs - q.CrackMs)))
                : 1f;
            float heat = erupting ? 1f : math.saturate(1f - (nowMs - q.EruptEndMs) / (float)QuakeSchedule.LavaCoolMs);
            foreach (Material m in s.Materials)
            {
                m.SetFloat("_Spread", spread);
                m.SetFloat("_Heat", heat);
            }


            foreach (ParticleSystem jet in s.Jets)
            {
                var e = jet.emission;
                e.enabled = erupting;
            }


            foreach (ParticleSystem smoke in s.Smoke)
            {
                // Steam keeps rising off the cooling flow, thinning as it goes black.
                var e = smoke.emission;
                e.rateMultiplier = erupting ? 1f : heat * 0.4f;
            }


            float burstBoost = 0f;
            if (erupting && s.Rng != null && s.MagmaBlobs.Count > 0)
            {
                var emit = new ParticleSystem.EmitParams();
                for (int vi = 0; vi < s.Vents.Count; vi++)
                {
                    Vent v = s.Vents[vi];
                    if (_clock >= v.NextBurstAt)
                    {
                        float dur = 0.45f + (float)s.Rng.NextDouble() * 0.70f;
                        v.BurstUntil = _clock + dur;
                        v.NextBurstAt = v.BurstUntil + 0.55f + (float)s.Rng.NextDouble() * 1.45f;
                        v.PeakSpeed = 15f + (float)s.Rng.NextDouble() * 12f;
                        v.SpreadDeg = 12f + (float)s.Rng.NextDouble() * 14f;
                        v.TiltEast = ((float)s.Rng.NextDouble() - 0.5f) * 0.30f;
                        v.TiltNorth = ((float)s.Rng.NextDouble() - 0.5f) * 0.30f;
                        s.Vents[vi] = v;
                    }

                    if (_clock > v.BurstUntil) continue;
                    burstBoost = 0.55f;
                    int ci = math.clamp(v.LightIndex, 0, s.MagmaBlobs.Count - 1);
                    ParticleSystem blobs = s.MagmaBlobs[ci];
                    ParticleSystem sparks = s.MagmaSparks[ci];
                    ParticleSystem smoke = s.Smoke[ci];
                    float spreadTan = math.tan(math.radians(v.SpreadDeg));

                    int blobCount = 3 + s.Rng.Next(5);
                    for (int k = 0; k < blobCount; k++)
                    {
                        float a = (float)s.Rng.NextDouble() * 2f * math.PI;
                        float r = (float)s.Rng.NextDouble() * spreadTan;
                        float3 dir = math.normalize(v.Up + v.East * (v.TiltEast + math.cos(a) * r) + v.North * (v.TiltNorth + math.sin(a) * r));
                        emit.position = v.WorldPos + (v.East * math.cos(a) + v.North * math.sin(a)) * ((float)s.Rng.NextDouble() * 0.6f);
                        emit.velocity = dir * (v.PeakSpeed * (0.58f + 0.42f * (float)s.Rng.NextDouble()));
                        emit.startSize = 0.42f + 0.63f * (float)s.Rng.NextDouble();
                        emit.startColor = Color.Lerp(new Color(1f, 0.92f, 0.45f, 1f), new Color(1f, 0.28f, 0.04f, 1f), (float)s.Rng.NextDouble());
                        blobs.Emit(emit, 1);
                    }

                    int sparkCount = 6 + s.Rng.Next(7);
                    for (int k = 0; k < sparkCount; k++)
                    {
                        float a = (float)s.Rng.NextDouble() * 2f * math.PI;
                        float r = (float)s.Rng.NextDouble() * spreadTan * 1.15f;
                        float3 dir = math.normalize(v.Up + v.East * (v.TiltEast + math.cos(a) * r) + v.North * (v.TiltNorth + math.sin(a) * r));
                        emit.position = v.WorldPos;
                        emit.velocity = dir * (v.PeakSpeed * (0.70f + 0.45f * (float)s.Rng.NextDouble()));
                        emit.startSize = 0.35f + 0.70f * (float)s.Rng.NextDouble();
                        emit.startColor = Color.Lerp(new Color(1f, 0.96f, 0.68f, 1f), new Color(1f, 0.45f, 0.08f, 1f), (float)s.Rng.NextDouble());
                        sparks.Emit(emit, 1);
                    }

                    int smokeCount = 1 + s.Rng.Next(2);
                    for (int k = 0; k < smokeCount; k++)
                    {
                        emit.position = v.WorldPos + v.Up * 0.6f;
                        emit.velocity = v.Up * (3.5f + 3.0f * (float)s.Rng.NextDouble())
                            + (v.East * ((float)s.Rng.NextDouble() - 0.5f) + v.North * ((float)s.Rng.NextDouble() - 0.5f)) * 2.2f;
                        emit.startSize = 1.6f + 1.8f * (float)s.Rng.NextDouble();
                        emit.startColor = new Color(0.18f, 0.14f, 0.14f, 0.72f);
                        smoke.Emit(emit, 1);
                    }
                }
            }


            foreach (Light glow in s.Glows)
            {
                // Bright pools only where the scene is dark: by day a toon-shaded point light reads as a hard disc.
                float flicker = 0.85f + 0.15f * math.sin(_clock * 13f + glow.range);
                glow.intensity = heat * (0.4f + 2.6f * darkness + burstBoost) * flicker;
                glow.enabled = heat > 0.02f;
            }
        }


        private Mesh Ribbon(in QuakeCrack crack, in PlanetConfig planet, Func<float3, float> groundAltitude, System.Random random)
        {
            // PA-21: 6-column 1-tier beveled volcanic rock upheaval flanking a recessed white-hot molten core.
            float3 across = math.normalize(math.cross(crack.Center, crack.Along));
            float halfWidth = QuakeSchedule.LavaHalfWidthM;
            _ribbonVerts.Clear();
            _ribbonUvs.Clear();
            _ribbonColors.Clear();
            _ribbonTris.Clear();

            // Piecewise-fractured main fissure centerline: 4-6 random kink nodes (endpoints anchored) + tectonic jag.
            int kinks = 4 + random.Next(3);
            var kinkT = new float[kinks + 2];
            var kinkOff = new float[kinks + 2];
            kinkT[0] = 0f;
            kinkOff[0] = 0f;
            kinkT[kinks + 1] = 1f;
            kinkOff[kinks + 1] = 0f;
            float sign = random.Next(2) == 0 ? 1f : -1f;
            float maxAmp = 2.6f + (float)random.NextDouble() * 1.6f;
            for (int k = 1; k <= kinks; k++)
            {
                float baseT = math.lerp(0.10f, 0.90f, (k - 0.5f) / kinks);
                float span = 0.80f / kinks;
                kinkT[k] = math.clamp(baseT + ((float)random.NextDouble() - 0.5f) * span * 0.45f, kinkT[k - 1] + 0.04f, 0.94f);
                float env = math.sin(kinkT[k] * math.PI);
                kinkOff[k] = sign * env * maxAmp * (0.55f + 0.45f * (float)random.NextDouble());
                sign = -sign;
            }

            int seg = 0;
            for (int i = 0; i < RibbonPoints; i++)
            {
                float t = i / (float)(RibbonPoints - 1);
                while (seg < kinks && t > kinkT[seg + 1]) seg++;
                float u = math.saturate((t - kinkT[seg]) / math.max(1e-4f, kinkT[seg + 1] - kinkT[seg]));
                float baseOff = math.lerp(kinkOff[seg], kinkOff[seg + 1], u);
                float jag = (i == 0 || i == RibbonPoints - 1) ? 0f : ((float)random.NextDouble() - 0.5f) * (0.90f + 0.80f * (float)random.NextDouble());
                float alongM = (t - 0.5f) * crack.LengthM;
                _centerline[i] = new float2(alongM, baseOff + jag);
            }

            AppendFractureStrip(_centerline, RibbonPoints, crack, planet, groundAltitude, across, halfWidth, random);

            // Two short jagged secondary fracture branches off interior points (acute angles, merged into same mesh).
            int[] branchRoots =
            {
                Mathf.Clamp((int)(RibbonPoints * (0.28f + 0.14f * (float)random.NextDouble())), 4, RibbonPoints - 5),
                Mathf.Clamp((int)(RibbonPoints * (0.56f + 0.16f * (float)random.NextDouble())), 4, RibbonPoints - 5),
            };
            float branchSide = random.Next(2) == 0 ? 1f : -1f;
            for (int b = 0; b < branchRoots.Length; b++)
            {
                int rootIdx = branchRoots[b];
                float2 origin = _centerline[rootIdx];
                float branchLen = crack.LengthM * (0.22f + 0.14f * (float)random.NextDouble());
                float dirAlongSign = (b == 0 ? 1f : -1f) * (random.Next(2) == 0 ? 1f : -1f);
                float angleRad = math.radians(28f + 20f * (float)random.NextDouble());
                var bDir = new float2(math.cos(angleRad) * dirAlongSign, math.sin(angleRad) * branchSide);
                var bPerp = new float2(-bDir.y, bDir.x);
                float bWander = 0f;
                for (int i = 0; i < BranchPoints; i++)
                {
                    float t = i / (float)(BranchPoints - 1);
                    if (i > 0 && i < BranchPoints - 1)
                    {
                        bWander = math.clamp(bWander + ((float)random.NextDouble() - 0.5f) * 1.15f, -1.6f, 1.6f);
                    }
                    else
                    {
                        bWander = 0f;
                    }
                    _branchline[i] = origin + bDir * (t * branchLen) + bPerp * bWander;
                }

                float bHalfWidth = halfWidth * (0.45f + 0.20f * (float)random.NextDouble());
                AppendFractureStrip(_branchline, BranchPoints, crack, planet, groundAltitude, across, bHalfWidth, random);
                branchSide = -branchSide;
            }

            // Record 3-5 randomized vent mouths along the main centerline and branch roots.
            _lastVentWorlds.Clear();
            _lastVentUps.Clear();
            int ventCount = 3 + random.Next(3);
            for (int v = 0; v < ventCount; v++)
            {
                float2 lp;
                if (v < branchRoots.Length)
                {
                    lp = _centerline[branchRoots[v]];
                }
                else
                {
                    int idx = Mathf.Clamp(3 + random.Next(RibbonPoints - 6), 2, RibbonPoints - 3);
                    lp = _centerline[idx];
                }

                float3 vd = math.normalize(crack.Center + (crack.Along * lp.x + across * lp.y) / planet.Radius);
                _lastVentUps.Add(vd);
                _lastVentWorlds.Add(planet.ToWorld(vd, groundAltitude(vd)));
            }

            var mesh = new Mesh { name = "LavaRibbon" };
            mesh.SetVertices(_ribbonVerts);
            mesh.SetColors(_ribbonColors);
            mesh.SetUVs(0, _ribbonUvs);
            mesh.SetTriangles(_ribbonTris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            if (Application.isPlaying)
            {
                mesh.UploadMeshData(true);
            }
            return mesh;
        }

        private void AppendFractureStrip(float2[] points, int count, in QuakeCrack crack, in PlanetConfig planet,
            Func<float3, float> groundAltitude, float3 across, float halfWidth, System.Random random)
        {
            var basaltSkirt = new Color(0.11f, 0.13f, 0.19f, 1f);
            var basaltRidge = new Color(0.24f, 0.27f, 0.36f, 1f);
            var moltenCore = new Color(1.00f, 0.94f, 0.72f, 1f);
            int baseVertex = _ribbonVerts.Count;

            for (int i = 0; i < count; i++)
            {
                float t = i / (float)(count - 1);
                float2 pPrev = points[math.max(0, i - 1)];
                float2 pNext = points[math.min(count - 1, i + 1)];
                float2 tan2 = pNext - pPrev;
                float len2 = math.length(tan2);
                tan2 = len2 > 1e-4f ? tan2 / len2 : new float2(1f, 0f);
                var perp2 = new float2(-tan2.y, tan2.x);

                float taper = math.sqrt(math.max(0.05f, 1f - math.pow(math.abs(2f * t - 1f), 3f)));
                float endPinch = (i == 0 || i == count - 1) ? 0f : taper;
                float leftSlabH = 0.04f + endPinch * (0.30f + 0.22f * (float)random.NextDouble());
                float rightSlabH = 0.04f + endPinch * (0.30f + 0.22f * (float)random.NextDouble());
                float wL = halfWidth * taper * (0.65f + 0.70f * (float)random.NextDouble());
                float wR = halfWidth * taper * (0.65f + 0.70f * (float)random.NextDouble());

                float2 c = points[i];
                AddRibbonVertex(c - perp2 * (wL * 1.12f), crack, planet, groundAltitude, across, 0.04f, t, 0.00f, basaltSkirt);
                AddRibbonVertex(c - perp2 * (wL * 0.78f), crack, planet, groundAltitude, across, leftSlabH, t, 0.18f, basaltRidge);
                AddRibbonVertex(c - perp2 * (wL * 0.36f), crack, planet, groundAltitude, across, 0.10f, t, 0.36f, moltenCore);
                AddRibbonVertex(c + perp2 * (wR * 0.36f), crack, planet, groundAltitude, across, 0.10f, t, 0.64f, moltenCore);
                AddRibbonVertex(c + perp2 * (wR * 0.78f), crack, planet, groundAltitude, across, rightSlabH, t, 0.82f, basaltRidge);
                AddRibbonVertex(c + perp2 * (wR * 1.12f), crack, planet, groundAltitude, across, 0.04f, t, 1.00f, basaltSkirt);
            }

            for (int i = 0; i < count - 1; i++)
            {
                int rowA = baseVertex + i * RibbonCols;
                int rowB = rowA + RibbonCols;
                for (int c = 0; c < RibbonCols - 1; c++)
                {
                    int a = rowA + c;
                    int b = rowB + c;
                    _ribbonTris.Add(a);
                    _ribbonTris.Add(b);
                    _ribbonTris.Add(a + 1);
                    _ribbonTris.Add(a + 1);
                    _ribbonTris.Add(b);
                    _ribbonTris.Add(b + 1);
                }
            }
        }

        private void AddRibbonVertex(float2 local, in QuakeCrack crack, in PlanetConfig planet, Func<float3, float> groundAltitude,
            float3 across, float liftM, float u, float v, Color color)
        {
            float3 d = math.normalize(crack.Center + (crack.Along * local.x + across * local.y) / planet.Radius);
            _ribbonVerts.Add(planet.ToWorld(d, groundAltitude(d) + liftM));
            _ribbonUvs.Add(new Vector2(u, v));
            _ribbonColors.Add(color);
        }


        private static Mesh BuildMagmaBlobMesh()
        {
            // 14-vertex irregular teardrop/lava-splatter chunk with bright molten vertex tint.
            var mesh = new Mesh { name = "MagmaBlobChunk" };
            mesh.vertices = new[]
            {
                new Vector3( 0.02f,  0.66f,  0.00f),
                new Vector3( 0.42f,  0.22f,  0.04f),
                new Vector3( 0.20f,  0.24f,  0.38f),
                new Vector3(-0.24f,  0.18f,  0.35f),
                new Vector3(-0.44f,  0.26f, -0.04f),
                new Vector3(-0.18f,  0.22f, -0.39f),
                new Vector3( 0.26f,  0.18f, -0.34f),
                new Vector3( 0.34f, -0.18f,  0.06f),
                new Vector3( 0.14f, -0.24f,  0.32f),
                new Vector3(-0.22f, -0.20f,  0.28f),
                new Vector3(-0.34f, -0.22f, -0.06f),
                new Vector3(-0.14f, -0.18f, -0.30f),
                new Vector3( 0.22f, -0.22f, -0.26f),
                new Vector3(-0.04f, -0.46f,  0.02f),
            };
            // ParticleSystemRenderer reads mesh colors as UNorm8 (Color32), not Float32 (Color).
            mesh.colors32 = new[]
            {
                new Color32(255, 245, 184, 255),
                new Color32(255, 194,  61, 255),
                new Color32(255, 158,  36, 255),
                new Color32(255, 214,  82, 255),
                new Color32(245, 122,  26, 255),
                new Color32(255, 184,  51, 255),
                new Color32(250, 143,  31, 255),
                new Color32(235,  92,  20, 255),
                new Color32(255, 138,  31, 255),
                new Color32(224,  77,  15, 255),
                new Color32(242, 107,  20, 255),
                new Color32(230,  87,  18, 255),
                new Color32(245, 117,  26, 255),
                new Color32(191,  46,  10, 255),
            };
            mesh.triangles = new[]
            {
                0, 2, 1,   0, 3, 2,   0, 4, 3,   0, 5, 4,   0, 6, 5,   0, 1, 6,
                1, 2, 8,   1, 8, 7,   2, 3, 9,   2, 9, 8,   3, 4, 10,  3, 10, 9,
                4, 5, 11,  4, 11, 10, 5, 6, 12,  5, 12, 11, 6, 1, 7,   6, 7, 12,
                13, 7, 8,  13, 8, 9,  13, 9, 10, 13, 10, 11, 13, 11, 12, 13, 12, 7,
            };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            if (Application.isPlaying)
            {
                mesh.UploadMeshData(true);
            }
            return mesh;
        }


        private static Mesh BuildVolcanicBombMesh()
        {
            // PA-21: 14-vertex, 24-triangle 1-tier beveled volcanic basalt boulder with white-hot molten core facets.
            var mesh = new Mesh { name = "VolcanicBombBoulder" };
            mesh.vertices = new[]
            {
                new Vector3( 0.04f,  0.54f,  0.03f), // 0 top molten crown
                new Vector3( 0.48f,  0.28f,  0.06f), // 1 upper bevel
                new Vector3( 0.24f,  0.32f,  0.45f), // 2
                new Vector3(-0.30f,  0.26f,  0.42f), // 3
                new Vector3(-0.50f,  0.22f, -0.08f), // 4
                new Vector3(-0.20f,  0.30f, -0.46f), // 5
                new Vector3( 0.32f,  0.24f, -0.38f), // 6
                new Vector3( 0.46f, -0.22f,  0.10f), // 7 lower bevel
                new Vector3( 0.20f, -0.28f,  0.44f), // 8
                new Vector3(-0.34f, -0.24f,  0.38f), // 9
                new Vector3(-0.48f, -0.26f, -0.12f), // 10
                new Vector3(-0.18f, -0.22f, -0.44f), // 11
                new Vector3( 0.34f, -0.26f, -0.34f), // 12
                new Vector3(-0.04f, -0.52f, -0.03f), // 13 bottom basalt keel
            };
            mesh.colors = new[]
            {
                new Color(1.00f, 0.97f, 0.80f, 1f), // white-hot magma crown
                new Color(0.98f, 0.68f, 0.24f, 1f),
                new Color(0.24f, 0.22f, 0.28f, 1f), // cool dark basalt crust facet
                new Color(1.00f, 0.80f, 0.34f, 1f),
                new Color(0.20f, 0.20f, 0.26f, 1f),
                new Color(0.96f, 0.62f, 0.20f, 1f),
                new Color(0.22f, 0.21f, 0.27f, 1f),
                new Color(0.18f, 0.19f, 0.25f, 1f), // cool dark basalt belt
                new Color(0.92f, 0.50f, 0.16f, 1f),
                new Color(0.16f, 0.17f, 0.24f, 1f),
                new Color(0.88f, 0.44f, 0.14f, 1f),
                new Color(0.17f, 0.18f, 0.24f, 1f),
                new Color(0.20f, 0.20f, 0.27f, 1f),
                new Color(0.12f, 0.13f, 0.19f, 1f), // deep basalt shadow keel
            };
            mesh.triangles = new[]
            {
                0, 2, 1,   0, 3, 2,   0, 4, 3,   0, 5, 4,   0, 6, 5,   0, 1, 6,
                1, 2, 8,   1, 8, 7,   2, 3, 9,   2, 9, 8,   3, 4, 10,  3, 10, 9,
                4, 5, 11,  4, 11, 10, 5, 6, 12,  5, 12, 11, 6, 1, 7,   6, 7, 12,
                13, 7, 8,  13, 8, 9,  13, 9, 10, 13, 10, 11, 13, 11, 12, 13, 12, 7,
            };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            if (Application.isPlaying)
            {
                mesh.UploadMeshData(true);
            }
            return mesh;
        }


        private void Dust(in PlanetConfig planet, float3 player, float3 up, float amount, float dt)
        {
            if (amount <= 0f) return;
            SetForce(_dust, -up * 2f);
            int count = (int)math.ceil(amount * 60f * dt);
            PlanetFrame frame = PlanetFrame.FromUp(up);
            var emit = new ParticleSystem.EmitParams();
            for (int i = 0; i < count; i++)
            {
                float2 o = UnityEngine.Random.insideUnitCircle * 14f;
                emit.position = player + frame.East * o.x + frame.North * o.y + up * UnityEngine.Random.Range(0f, 0.6f);
                emit.velocity = up * UnityEngine.Random.Range(0.8f, 2.4f) + (float3)(UnityEngine.Random.insideUnitSphere * 0.6f);
                _dust.Emit(emit, 1);
            }
        }


        private void DrawBombs(IReadOnlyList<VolcanicBomb> bombs, in PlanetConfig planet, Func<float3, float> groundAltitude, long nowMs, VolcanicBomb? craterBomb)
        {
            var emit = new ParticleSystem.EmitParams();
            for (int i = 0; i < MaxBombs; i++)
            {
                bool on = i < bombs.Count + (craterBomb.HasValue ? 1 : 0);
                _rings[i].enabled = on;
                _balls[i].gameObject.SetActive(on);
                if (!on)
                {
                    _bombCached[i] = false;
                    continue;
                }


                VolcanicBomb b = craterBomb.HasValue ? (i == 0 ? craterBomb.Value : bombs[i - 1]) : bombs[i];
                if (!_bombCached[i] ||
                    math.distancesq(_bombRingDir[i], b.Direction) > 1e-12f ||
                    math.distancesq(_bombFromDir[i], b.From) > 1e-12f)
                {
                    _bombCached[i] = true;
                    _bombRingDir[i] = b.Direction;
                    _bombFromDir[i] = b.From;
                    _bombFromWorld[i] = planet.ToWorld(b.From, groundAltitude(b.From) + 0.5f);
                    _bombToWorld[i] = planet.ToWorld(b.Direction, groundAltitude(b.Direction) + 0.3f);
                    PlanetFrame frame = PlanetFrame.FromUp(b.Direction);
                    for (int k = 0; k < RingPoints; k++)
                    {
                        float a = k * (2f * math.PI / RingPoints);
                        // PA-21: 12-point faceted volcanic crest modulation for crisp impact silhouette readability.
                        float crest = (k % 3 == 0) ? 1.07f : 0.96f;
                        float3 d = math.normalize(b.Direction + (frame.East * math.cos(a) + frame.North * math.sin(a)) * (QuakeSchedule.BombRadiusM * crest / planet.Radius));
                        _rings[i].SetPosition(k, planet.ToWorld(d, groundAltitude(d) + 0.16f));
                    }
                }


                float p = math.saturate(1f - (b.LandsAtMs - nowMs) / (float)QuakeSchedule.BombWarningMs);
                float3 lift = b.Direction * (4f * p * (1f - p) * BombArcM);
                float3 at = math.lerp(_bombFromWorld[i], _bombToWorld[i], p) + lift;
                _balls[i].position = at;
                // PA-21: Chunky boulder tumble + MPB molten incandescence ramp (preserves GPU Instancing).
                float spinAngle = (_clock * 210f + i * 53f);
                _balls[i].rotation = Quaternion.Euler(spinAngle, spinAngle * 0.72f, spinAngle * 0.41f);
                Color bombHue = Color.Lerp(new Color(0.95f, 0.42f, 0.12f, 1f), new Color(1.00f, 0.92f, 0.64f, 1f), p * p);
                _bombMpb.SetColor(_bombColorPropId, bombHue);
                _ballRenderers[i].SetPropertyBlock(_bombMpb);


                emit.position = at;
                emit.velocity = b.Direction * 0.3f;
                _trail.Emit(emit, 1);


                // Hotter and faster as the bomb comes down, like the lightning rings, but in fire colours.
                float pulse = 0.55f + 0.45f * math.sin(_clock * math.lerp(8f, 30f, p));
                // PA-06-05 + PA-21: Progressive telegraph hue (ember red -> incandescent gold -> white-hot impact flash).
                float impactFlash = math.saturate((p - 0.85f) / 0.15f);
                var baseColor = new Color(1f, math.lerp(0.28f, 0.74f, p), math.lerp(0.08f, 0.20f, p), math.lerp(0.36f, 0.98f, p) * pulse);
                var color = Color.Lerp(baseColor, new Color(1f, 0.96f, 0.78f, 1f), impactFlash * 0.75f);
                _rings[i].startColor = color;
                _rings[i].endColor = color;
                _rings[i].widthMultiplier = math.lerp(0.18f, 0.36f, p);
            }
        }


        private static void Clear(Scar s)
        {
            foreach (GameObject go in s.Objects)
            {
                MeshFilter f = go != null ? go.GetComponent<MeshFilter>() : null;
                if (f != null) Object.Destroy(f.sharedMesh);
                if (go != null) Object.Destroy(go);
            }


            foreach (Material m in s.Materials) Object.Destroy(m);
            s.Objects.Clear();
            s.Materials.Clear();
            s.Jets.Clear();
            s.Smoke.Clear();
            s.MagmaBlobs.Clear();
            s.MagmaSparks.Clear();
            s.Vents.Clear();
            s.Glows.Clear();
        }


        private static void Place(ParticleSystem ps, float3 at, Quaternion rotation, float lengthM)
        {
            ps.transform.position = at;
            ps.transform.rotation = rotation;
            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            // A box emits along its own +z; turned −90° about x that is the transform's up (out of the ground), and
            // its y (now running along the crack) and z (now vertical) are the crack's length and a thin slab.
            shape.rotation = new Vector3(-90f, 0f, 0f);
            shape.scale = new Vector3(2.6f, lengthM * 0.85f, 0.1f);
            var main = ps.main;
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, 2f * math.PI);
        }


        private static void SetForce(ParticleSystem ps, float3 f)
        {
            var force = ps.forceOverLifetime;
            force.enabled = true;
            force.space = ParticleSystemSimulationSpace.World;
            force.x = new ParticleSystem.MinMaxCurve(f.x);
            force.y = new ParticleSystem.MinMaxCurve(f.y);
            force.z = new ParticleSystem.MinMaxCurve(f.z);
        }


        private static ParticleSystem Emitter(string name, Transform parent, Material material, int max, float life, Color color,
            float minSize, float maxSize, Color? startTint = null, Color? endTint = null)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = max;
            main.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.6f, life);
            main.startColor = color;
            main.startSize = new ParticleSystem.MinMaxCurve(minSize, maxSize);
            main.startSpeed = 0f;
            main.gravityModifier = 0f;
            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;
            var grow = ps.sizeOverLifetime;
            grow.enabled = true;
            grow.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.8f, 1f, 1.8f));
            var fade = ps.colorOverLifetime;
            fade.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(startTint ?? Color.white, 0f), new GradientColorKey(endTint ?? Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.1f), new GradientAlphaKey(0.7f, 0.6f), new GradientAlphaKey(0f, 1f) });
            fade.color = g;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            ps.Play();
            return ps;
        }
    }
}