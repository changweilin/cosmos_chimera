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
    /// Pooled per-unit visual animations for all 10 elemental status ailments (aura rings, flickering flames,
    /// electric sparks, toxin spores, light halos, shadow eclipse rings) and solid ice-block freeze encasement.
    /// REQ: docs/design/elemental-interactions.md#4, docs/design/status-ailments.md#2.
    /// </summary>
    /// <remarks>
    /// Pre: parent non-null on main thread.
    /// Post: zero per-frame allocations; pools up to MaxUnitSlots; <see cref="Dispose"/> destroys all objects/materials.
    /// Side effects: creates pooled GameObjects, Materials, and ParticleSystems.
    /// </remarks>
    internal sealed class AilmentVfxView : IDisposable
    {
        private const int MaxUnitSlots = 20;

        private sealed class UnitSlot
        {
            public int UnitId = int.MinValue;
            public GameObject Root;
            public GameObject IceBlock;
            public Material IceMat;
            public GameObject AuraRing;
            public Material AuraMat;
            public ParticleSystem Motes;
            public bool WasFrozen;
            public Ailment PrimaryAilment;
            public float FreezeAnimAge;
        }

        private readonly Transform _root;
        private readonly Shader _unlitShader;
        private readonly Material _moteMat;
        private readonly Mesh _crystalIceMesh;
        private readonly Mesh _auraRingMesh;
        private readonly List<UnitSlot> _slots = new List<UnitSlot>(MaxUnitSlots);
        private readonly ParticleSystem _freezeShatter;
        private readonly HashSet<int> _seenIds = new HashSet<int>();
        private float _clock;
        private bool _disposed;

        /// <summary>Creates the ailment VFX pool under <paramref name="parent"/>.</summary>
        /// <remarks>Pre: parent non-null on main thread. Post: pool initialized. Side effects: allocates assets.</remarks>
        internal AilmentVfxView(Transform parent)
        {
            Contract.Requires(parent != null, "parent required");
            _root = new GameObject("AilmentVfx").transform;
            _root.SetParent(parent, false);
            _unlitShader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            Shader mote = Resources.Load<Shader>("WeatherMote") ?? _unlitShader;
            _moteMat = new Material(mote);
            _crystalIceMesh = BuildCrystalIceMesh();
            _auraRingMesh = BuildAuraRingMesh();

            var shatterGo = new GameObject("UnitFreezeShatter");
            shatterGo.transform.SetParent(_root, false);
            _freezeShatter = shatterGo.AddComponent<ParticleSystem>();
            _freezeShatter.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = _freezeShatter.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 96;
            main.startColor = new Color(0.75f, 0.96f, 1f, 0.95f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.14f, 0.28f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(3f, 6.5f);
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.6f);
            var shape = _freezeShatter.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.5f;
            var sr = shatterGo.GetComponent<ParticleSystemRenderer>();
            sr.sharedMaterial = _moteMat;
            sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        /// <summary>Synchronizes ailment VFX and ice blocks for all active units in <paramref name="units"/>.</summary>
        /// <remarks>
        /// Pre: units non-null; planet valid; nowMs &gt;= 0; dt &gt;= 0.
        /// Post: active ailments and freeze blocks rendered aligned to local planet up; inactive slots hidden.
        /// Side effects: updates pooled transforms, materials, and particle systems.
        /// </remarks>
        internal void Sync(IReadOnlyList<EncounterUnit> units, in PlanetConfig planet, long nowMs, float dt)
        {
            if (_disposed)
            {
                return;
            }

            Contract.Requires(units != null, "units required");
            Contract.Requires(planet.IsValid, "planet must be valid");
            Contract.Requires(nowMs >= 0 && dt >= 0f, "nowMs and dt must be >= 0");

            _clock += dt;
            _seenIds.Clear();

            for (int i = 0; i < units.Count; i++)
            {
                EncounterUnit u = units[i];
                if (!u.IsActive || (!u.Fielded && u.Side == EncounterSide.Player))
                {
                    continue;
                }

                bool frozen = u.Combatant.Ailments.IsFrozen(nowMs);
                bool hasAny = frozen || TryGetPrimaryAilment(u.Combatant.Ailments, nowMs, out Ailment primary);
                if (!hasAny)
                {
                    continue;
                }

                if (!frozen)
                {
                    TryGetPrimaryAilment(u.Combatant.Ailments, nowMs, out primary);
                }
                else
                {
                    primary = Ailment.Frostbite;
                }

                _seenIds.Add(u.Id);
                UnitSlot slot = GetOrClaimSlot(u.Id);
                if (slot == null)
                {
                    continue;
                }

                float3 up = planet.ToDirection(u.Position);
                float3 north = PlanetFrame.FromUp(up).North;
                slot.Root.transform.SetPositionAndRotation((Vector3)u.Position, quaternion.LookRotationSafe(north, up));

                // Ice block encasement animation.
                if (frozen)
                {
                    if (!slot.WasFrozen)
                    {
                        slot.FreezeAnimAge = 0f;
                    }

                    slot.FreezeAnimAge += dt;
                    float pop = math.clamp(slot.FreezeAnimAge / 0.15f, 0.35f, 1f);
                    float d = u.BodyRadiusM * 2.25f * pop;
                    slot.IceBlock.transform.localScale = new Vector3(d, d * 1.15f, d);
                    slot.IceBlock.transform.localRotation = Quaternion.Euler(8f * math.sin(_clock * 3f), _clock * 12f, 0f);
                    if (!slot.IceBlock.activeSelf)
                    {
                        slot.IceBlock.SetActive(true);
                    }
                }
                else
                {
                    if (slot.WasFrozen)
                    {
                        _freezeShatter.transform.SetPositionAndRotation((Vector3)u.Position, Quaternion.LookRotation((Vector3)up));
                        _freezeShatter.Emit(20);
                    }

                    if (slot.IceBlock.activeSelf)
                    {
                        slot.IceBlock.SetActive(false);
                    }
                }

                slot.WasFrozen = frozen;

                // Per-ailment color, ring spin/pulse, and rising motes.
                Color col = ColorForAilment(primary);
                if (slot.PrimaryAilment != primary || !slot.Motes.isEmitting)
                {
                    slot.PrimaryAilment = primary;
                    ConfigureMotes(slot.Motes, primary, col, u.BodyRadiusM);
                }

                float ringScale = u.BodyRadiusM * 2.4f * (1f + 0.08f * math.sin(_clock * 6f));
                float spinSpeed = primary == Ailment.Turbulent ? 220f : primary == Ailment.Dazzle ? 120f : 55f;
                slot.AuraRing.transform.localScale = new Vector3(ringScale, 0.05f, ringScale);
                slot.AuraRing.transform.localRotation = Quaternion.Euler(0f, _clock * spinSpeed, 0f);
                slot.AuraRing.transform.localPosition = primary == Ailment.Dazzle
                    ? new Vector3(0f, u.BodyRadiusM * 1.4f, 0f)
                    : new Vector3(0f, -u.BodyRadiusM * 0.75f, 0f);
                SetColor(slot.AuraMat, new Color(col.r, col.g, col.b, 0.45f + 0.15f * math.sin(_clock * 7f)));
            }

            // Release slots whose unit no longer has an active ailment.
            for (int i = 0; i < _slots.Count; i++)
            {
                UnitSlot slot = _slots[i];
                if (slot.UnitId != int.MinValue && !_seenIds.Contains(slot.UnitId))
                {
                    if (slot.WasFrozen)
                    {
                        _freezeShatter.transform.position = slot.Root.transform.position;
                        _freezeShatter.Emit(18);
                    }

                    slot.UnitId = int.MinValue;
                    slot.WasFrozen = false;
                    slot.Motes.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                    slot.Root.SetActive(false);
                }
            }
        }

        /// <summary>Destroys all pooled GameObjects and materials created by this view.</summary>
        /// <remarks>Pre: main thread. Post: disposed; subsequent calls are no-ops. Side effects: Unity Destroy calls.</remarks>
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            for (int i = 0; i < _slots.Count; i++)
            {
                if (_slots[i].Root != null) Object.Destroy(_slots[i].Root);
                if (_slots[i].IceMat != null) Object.Destroy(_slots[i].IceMat);
                if (_slots[i].AuraMat != null) Object.Destroy(_slots[i].AuraMat);
            }

            _slots.Clear();
            if (_crystalIceMesh != null) Object.Destroy(_crystalIceMesh);
            if (_auraRingMesh != null) Object.Destroy(_auraRingMesh);
            if (_moteMat != null) Object.Destroy(_moteMat);
            if (_root != null) Object.Destroy(_root.gameObject);
        }

        private UnitSlot GetOrClaimSlot(int unitId)
        {
            UnitSlot free = null;
            for (int i = 0; i < _slots.Count; i++)
            {
                if (_slots[i].UnitId == unitId)
                {
                    return _slots[i];
                }

                if (free == null && _slots[i].UnitId == int.MinValue)
                {
                    free = _slots[i];
                }
            }

            if (free == null)
            {
                if (_slots.Count >= MaxUnitSlots)
                {
                    return null;
                }

                free = CreateSlot(_slots.Count);
                _slots.Add(free);
            }

            free.UnitId = unitId;
            free.WasFrozen = false;
            free.FreezeAnimAge = 0f;
            free.Root.SetActive(true);
            return free;
        }

        private UnitSlot CreateSlot(int index)
        {
            var root = new GameObject("AilmentUnit_" + index);
            root.transform.SetParent(_root, false);

            // PA-18: Shared faceted hexagonal ice crystal encasement (replaces raw Cube primitive, zero extra Collider alloc/destroy).
            var ice = new GameObject("FreezeBlock");
            ice.transform.SetParent(root.transform, false);
            ice.AddComponent<MeshFilter>().sharedMesh = _crystalIceMesh;
            Material iceMat = CreateTranslucentMat(new Color(0.68f, 0.94f, 1f, 0.50f));
            var iceMr = ice.AddComponent<MeshRenderer>();
            iceMr.sharedMaterial = iceMat;
            iceMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ice.SetActive(false);

            // PA-18: Shared hollow gradient aura ring (replaces solid Cylinder primitive, cleaner silhouette & fewer tris).
            var ring = new GameObject("AuraRing");
            ring.transform.SetParent(root.transform, false);
            ring.AddComponent<MeshFilter>().sharedMesh = _auraRingMesh;
            Material auraMat = CreateTranslucentMat(new Color(1f, 1f, 1f, 0.48f));
            var ringMr = ring.AddComponent<MeshRenderer>();
            ringMr.sharedMaterial = auraMat;
            ringMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            var motesGo = new GameObject("AilmentMotes");
            motesGo.transform.SetParent(root.transform, false);
            var ps = motesGo.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.maxParticles = 40;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.6f;
            var fade = ps.colorOverLifetime;
            fade.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.95f, 0.2f), new GradientAlphaKey(0f, 1f) });
            fade.color = g;
            var pr = motesGo.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = _moteMat;
            pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            root.SetActive(false);
            return new UnitSlot
            {
                Root = root,
                IceBlock = ice,
                IceMat = iceMat,
                AuraRing = ring,
                AuraMat = auraMat,
                Motes = ps,
            };
        }

        private static void ConfigureMotes(ParticleSystem ps, Ailment ailment, Color col, float radiusM)
        {
            var main = ps.main;
            main.startColor = col;
            main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.18f);
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.9f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 0.8f);
            var shape = ps.shape;
            shape.radius = math.max(0.35f, radiusM);
            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.Local;
            if (ailment == Ailment.Soaked || ailment == Ailment.Weighted)
            {
                vel.y = new ParticleSystem.MinMaxCurve(-2.2f, -1.0f);
                vel.orbitalY = 0f;
            }
            else if (ailment == Ailment.Turbulent || ailment == Ailment.Frostbite)
            {
                vel.y = new ParticleSystem.MinMaxCurve(0.6f, 1.5f);
                vel.orbitalY = 5f;
            }
            else
            {
                vel.y = new ParticleSystem.MinMaxCurve(1.0f, 2.2f);
                vel.orbitalY = ailment == Ailment.Shock || ailment == Ailment.Eclipse ? 3.5f : 0.8f;
            }

            vel.x = new ParticleSystem.MinMaxCurve(0f, 0f);
            vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);
            vel.orbitalX = 0f;
            vel.orbitalZ = 0f;
            var emission = ps.emission;
            emission.rateOverTime = ailment == Ailment.Burn || ailment == Ailment.Shock ? 24f : 14f;
            if (!ps.isEmitting)
            {
                ps.Play(true);
            }
        }

        private static bool TryGetPrimaryAilment(AilmentBook book, long nowMs, out Ailment primary)
        {
            // Priority order highlights high-visibility combat ailments first.
            if (book.IsActive(Ailment.Burn, nowMs)) { primary = Ailment.Burn; return true; }
            if (book.IsActive(Ailment.Shock, nowMs)) { primary = Ailment.Shock; return true; }
            if (book.IsActive(Ailment.Frostbite, nowMs)) { primary = Ailment.Frostbite; return true; }
            if (book.IsActive(Ailment.Toxin, nowMs)) { primary = Ailment.Toxin; return true; }
            if (book.IsActive(Ailment.Dazzle, nowMs)) { primary = Ailment.Dazzle; return true; }
            if (book.IsActive(Ailment.Eclipse, nowMs)) { primary = Ailment.Eclipse; return true; }
            if (book.IsActive(Ailment.Turbulent, nowMs)) { primary = Ailment.Turbulent; return true; }
            if (book.IsActive(Ailment.Sunder, nowMs)) { primary = Ailment.Sunder; return true; }
            if (book.IsActive(Ailment.Weighted, nowMs)) { primary = Ailment.Weighted; return true; }
            if (book.IsActive(Ailment.Soaked, nowMs)) { primary = Ailment.Soaked; return true; }
            primary = default;
            return false;
        }

        private static Color ColorForAilment(Ailment ailment) => ailment switch
        {
            Ailment.Sunder => new Color(0.92f, 0.36f, 0.32f, 1f),
            Ailment.Toxin => new Color(0.58f, 0.28f, 0.85f, 1f),
            Ailment.Soaked => new Color(0.25f, 0.65f, 1f, 1f),
            Ailment.Burn => new Color(1f, 0.42f, 0.1f, 1f),
            Ailment.Weighted => new Color(0.68f, 0.48f, 0.22f, 1f),
            Ailment.Frostbite => new Color(0.6f, 0.94f, 1f, 1f),
            Ailment.Turbulent => new Color(0.52f, 0.95f, 0.68f, 1f),
            Ailment.Shock => new Color(1f, 0.92f, 0.24f, 1f),
            Ailment.Dazzle => new Color(1f, 0.98f, 0.65f, 1f),
            Ailment.Eclipse => new Color(0.45f, 0.24f, 0.68f, 1f),
            _ => Color.white,
        };

        private Material CreateTranslucentMat(Color color)
        {
            var mat = _unlitShader != null ? new Material(_unlitShader) : new Material(Shader.Find("Standard"));
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_SrcBlend"))
            {
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            }

            if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 0);
            mat.renderQueue = 3000;
            SetColor(mat, color);
            return mat;
        }

        private static void SetColor(Material mat, Color color)
        {
            if (mat == null) return;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            else if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
        }

        // PA-18: Tapered 6-sided ice crystal prism with frost-white crown bevel & deep glacial base, shared across all slots.
        private static Mesh BuildCrystalIceMesh()
        {
            const int sides = 6;
            const float midR = 0.54f;
            const float crownR = 0.30f;
            const float footR = 0.44f;
            var mesh = new Mesh { name = "AilmentCrystalIce" };
            var verts = new Vector3[sides * 6 + 2];
            int apex = sides * 6;
            int baseCenter = apex + 1;
            verts[apex] = new Vector3(0f, 0.62f, 0f);
            verts[baseCenter] = new Vector3(0f, -0.50f, 0f);

            var tris = new int[sides * 18];
            var colors = new Color[verts.Length];
            colors[apex] = new Color(1.00f, 1.00f, 1.00f, 1f);
            colors[baseCenter] = new Color(0.54f, 0.78f, 0.98f, 1f);

            int t = 0;
            for (int i = 0; i < sides; i++)
            {
                float a0 = i * (2f * Mathf.PI / sides);
                float a1 = (i + 1) * (2f * Mathf.PI / sides);
                float c0 = Mathf.Cos(a0), s0 = Mathf.Sin(a0);
                float c1 = Mathf.Cos(a1), s1 = Mathf.Sin(a1);
                float facet = (i & 1) == 0 ? 1.0f : 0.90f;

                int vBase = i * 6;
                verts[vBase + 0] = new Vector3(c0 * crownR, 0.42f, s0 * crownR);
                verts[vBase + 1] = new Vector3(c1 * crownR, 0.42f, s1 * crownR);
                verts[vBase + 2] = new Vector3(c0 * midR, 0.08f, s0 * midR);
                verts[vBase + 3] = new Vector3(c1 * midR, 0.08f, s1 * midR);
                verts[vBase + 4] = new Vector3(c0 * footR, -0.50f, s0 * footR);
                verts[vBase + 5] = new Vector3(c1 * footR, -0.50f, s1 * footR);

                colors[vBase + 0] = new Color(0.96f * facet, 1.00f, 1.00f, 1f);
                colors[vBase + 1] = new Color(0.96f * facet, 1.00f, 1.00f, 1f);
                colors[vBase + 2] = new Color(0.80f * facet, 0.95f * facet, 1.00f, 1f);
                colors[vBase + 3] = new Color(0.80f * facet, 0.95f * facet, 1.00f, 1f);
                colors[vBase + 4] = new Color(0.58f * facet, 0.80f * facet, 0.98f, 1f);
                colors[vBase + 5] = new Color(0.58f * facet, 0.80f * facet, 0.98f, 1f);

                tris[t++] = apex; tris[t++] = vBase + 1; tris[t++] = vBase + 0;
                tris[t++] = vBase + 0; tris[t++] = vBase + 1; tris[t++] = vBase + 2;
                tris[t++] = vBase + 1; tris[t++] = vBase + 3; tris[t++] = vBase + 2;
                tris[t++] = vBase + 2; tris[t++] = vBase + 3; tris[t++] = vBase + 4;
                tris[t++] = vBase + 3; tris[t++] = vBase + 5; tris[t++] = vBase + 4;
                tris[t++] = baseCenter; tris[t++] = vBase + 4; tris[t++] = vBase + 5;
            }

            mesh.vertices = verts;
            mesh.colors = colors;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            if (Application.isPlaying)
            {
                mesh.UploadMeshData(true);
            }

            return mesh;
        }

        // PA-18: Hollow 16-segment aura ring with bright inner energy rim and soft outer edge, shared across all slots.
        private static Mesh BuildAuraRingMesh()
        {
            const int segs = 16;
            const float innerR = 0.35f;
            const float outerR = 0.50f;
            var mesh = new Mesh { name = "AilmentAuraRing" };
            var verts = new Vector3[segs * 2];
            var colors = new Color[verts.Length];
            var tris = new int[segs * 6];

            for (int i = 0; i < segs; i++)
            {
                float a = i * (2f * Mathf.PI / segs);
                float c = Mathf.Cos(a), s = Mathf.Sin(a);
                verts[i * 2 + 0] = new Vector3(c * innerR, 0.25f, s * innerR);
                verts[i * 2 + 1] = new Vector3(c * outerR, -0.25f, s * outerR);
                colors[i * 2 + 0] = new Color(1f, 1f, 1f, 0.95f);
                colors[i * 2 + 1] = new Color(0.85f, 0.92f, 1f, 0.28f);

                int next = (i + 1) % segs;
                int t = i * 6;
                tris[t + 0] = i * 2 + 0;
                tris[t + 1] = next * 2 + 0;
                tris[t + 2] = i * 2 + 1;
                tris[t + 3] = next * 2 + 0;
                tris[t + 4] = next * 2 + 1;
                tris[t + 5] = i * 2 + 1;
            }

            mesh.vertices = verts;
            mesh.colors = colors;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            if (Application.isPlaying)
            {
                mesh.UploadMeshData(true);
            }

            return mesh;
        }
    }
}
