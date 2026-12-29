using System;
using System.Collections.Generic;
using Cosmimera.Combat;
using Cosmimera.Core.Contracts;
using Cosmimera.Planet;
using Unity.Mathematics;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// Presentation of destructible object elemental reactions: translucent crystalline ice shells on frozen objects,
    /// shatter shard explosions, melt steam, conducted sparks, gust rings, water splashes, prism flashes, and shadow pulses.
    /// REQ: docs/design/elemental-interactions.md#4, docs/design/destructibles.md#物質反應.
    /// </summary>
    /// <remarks>
    /// Pre: parent non-null on main thread.
    /// Post: pooled objects and particle emitters never allocate per frame; <see cref="Dispose"/> destroys all assets.
    /// Side effects: creates pooled GameObjects, Materials, and ParticleSystems.
    /// </remarks>
    internal sealed class ObjectReactionView : IDisposable
    {
        private const int MaxFrozenShells = 16;
        private const int MaxSparkObjects = 12;

        private sealed class ShellSlot
        {
            public long ObjectId = -1;
            public float3 Center;
            public float RadiusM;
            public long ExpiresAtMs;
            public long BornAtMs;
            public GameObject Go;
            public Material Mat;
        }

        private sealed class SparkSlot
        {
            public long ObjectId = -1;
            public float3 Center;
            public float ExpiresAt;
            public GameObject Go;
            public ParticleSystem Ps;
        }

        private readonly Transform _root;
        private readonly Shader _unlitShader;
        private readonly Material _moteMat;
        private readonly List<ShellSlot> _shells = new List<ShellSlot>(MaxFrozenShells);
        private readonly List<SparkSlot> _sparks = new List<SparkSlot>(MaxSparkObjects);
        private readonly ParticleSystem _shatterBurst;
        private readonly ParticleSystem _steamBurst;
        private readonly ParticleSystem _soilBurst;
        private readonly ParticleSystem _splashBurst;
        private readonly ParticleSystem _gustBurst;
        private readonly ParticleSystem _prismBurst;
        private readonly ParticleSystem _shadowBurst;
        private float _clock;
        private bool _disposed;

        /// <summary>Creates the object reaction VFX pool under <paramref name="parent"/>.</summary>
        /// <remarks>Pre: parent non-null on main thread. Post: pools ready. Side effects: allocates GameObjects and materials.</remarks>
        internal ObjectReactionView(Transform parent)
        {
            Contract.Requires(parent != null, "parent required");
            _root = new GameObject("ObjectReactions").transform;
            _root.SetParent(parent, false);
            _unlitShader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            Shader mote = Resources.Load<Shader>("WeatherMote") ?? _unlitShader;
            _moteMat = new Material(mote);

            _shatterBurst = CreateBurst("ShatterBurst", new Color(0.75f, 0.96f, 1f, 0.95f), 0.22f, 7f, 0.55f, 24);
            _steamBurst = CreateBurst("MeltSteamBurst", new Color(0.92f, 0.97f, 1f, 0.72f), 0.75f, 2.4f, 1.3f, 20);
            _soilBurst = CreateBurst("SoilBurst", new Color(0.46f, 0.28f, 0.14f, 0.94f), 0.23f, 3f, 0.55f, 18);
            _splashBurst = CreateBurst("WaterSplashBurst", new Color(0.32f, 0.72f, 1f, 0.85f), 0.18f, 4.5f, 0.55f, 18);
            _gustBurst = CreateBurst("GustWindBurst", new Color(0.72f, 0.98f, 0.8f, 0.7f), 0.34f, 6.5f, 0.45f, 18);
            _prismBurst = CreateBurst("PrismLightBurst", new Color(1f, 0.96f, 0.62f, 0.95f), 0.28f, 5.5f, 0.42f, 16);
            _shadowBurst = CreateBurst("ShadowDimBurst", new Color(0.36f, 0.2f, 0.58f, 0.85f), 0.35f, 3.2f, 0.6f, 16);
            for (int i = 0; i < 2; i++)
            {
                _shells.Add(CreateShell(i));
                ParticleSystem ps = CreateBurst("ConductSpark_" + i,
                    new Color(1f, 0.94f, 0.35f, 0.95f), 0.14f, 3.8f, 0.35f, 32);
                var emission = ps.emission;
                emission.rateOverTime = 24f;
                ps.gameObject.SetActive(false);
                _sparks.Add(new SparkSlot { Go = ps.gameObject, Ps = ps });
            }
        }

        /// <summary>Triggers presentation VFX for an <see cref="ObjectReaction"/> at <paramref name="center"/>.</summary>
        /// <remarks>
        /// Pre: planet valid; hitRadiusM &gt; 0; nowMs &gt;= 0.
        /// Post: frozen shells, spark emitters, or one-shot bursts spawned for each flag present in <paramref name="reactions"/>.
        /// Side effects: updates pooled transforms and particle emissions.
        /// </remarks>
        internal void Emit(long objectId, ObjectReaction reactions, float3 center, float hitRadiusM, in PlanetConfig planet,
            int freezeDurationMs, long nowMs)
        {
            if (_disposed || reactions == ObjectReaction.None)
            {
                return;
            }

            Contract.Requires(planet.IsValid, "planet must be valid");
            Contract.Requires(hitRadiusM > 0f, "hitRadiusM must be > 0");
            float3 up = planet.ToDirection(center);
            Quaternion orient = Quaternion.LookRotation((Vector3)up);

            if ((reactions & ObjectReaction.Froze) != 0)
            {
                AssignFrozenShell(objectId, center, hitRadiusM, nowMs, nowMs + math.max(500, freezeDurationMs));
            }

            if ((reactions & ObjectReaction.Shattered) != 0)
            {
                ClearFrozenShell(objectId);
                EmitBurst(_shatterBurst, center, orient, 24);
            }

            if ((reactions & ObjectReaction.Melted) != 0 || (reactions & ObjectReaction.Extinguished) != 0)
            {
                ClearFrozenShell(objectId);
                EmitBurst(_steamBurst, center, orient, 14);
            }

            if ((reactions & ObjectReaction.Conducted) != 0)
            {
                AssignConductSparks(objectId, center, up);
            }

            if ((reactions & ObjectReaction.Gust) != 0)
            {
                EmitBurst(_gustBurst, center, orient, 16);
            }

            if ((reactions & (ObjectReaction.MudCoated | ObjectReaction.Buried)) != 0)
            {
                EmitBurst(_soilBurst, center, orient, 16);
            }

            if ((reactions & ObjectReaction.Wetted) != 0)
            {
                EmitBurst(_splashBurst, center, orient, 14);
            }

            if ((reactions & ObjectReaction.Refracted) != 0)
            {
                EmitBurst(_prismBurst, center, orient, 14);
            }

            if ((reactions & ObjectReaction.ShadowDimmed) != 0)
            {
                EmitBurst(_shadowBurst, center, orient, 14);
            }
        }

        /// <summary>Updates active frozen ice shells and spark pools.</summary>
        /// <remarks>Pre: planet valid; nowMs &gt;= 0; dt &gt;= 0. Post: expired slots hidden. Side effects: updates transforms/materials.</remarks>
        internal void Update(in PlanetConfig planet, long nowMs, float dt)
        {
            if (_disposed)
            {
                return;
            }

            Contract.Requires(dt >= 0f && nowMs >= 0, "dt and nowMs must be >= 0");
            _clock += dt;

            for (int i = 0; i < _shells.Count; i++)
            {
                ShellSlot s = _shells[i];
                if (s.ObjectId < 0)
                {
                    continue;
                }

                if (nowMs >= s.ExpiresAtMs)
                {
                    s.ObjectId = -1;
                    s.Go.SetActive(false);
                    continue;
                }

                float age = math.max(0f, (nowMs - s.BornAtMs) / 1000f);
                float pop = math.clamp(age / 0.16f, 0.25f, 1f);
                long rem = math.max(0L, s.ExpiresAtMs - nowMs);
                float fade = rem < 1000L ? math.clamp(rem / 1000f, 0.2f, 1f) : 1f;
                float3 up = planet.ToDirection(s.Center);
                float3 north = PlanetFrame.FromUp(up).North;
                s.Go.transform.SetPositionAndRotation((Vector3)s.Center, quaternion.LookRotationSafe(north, up));
                float d = s.RadiusM * 2.15f * pop;
                s.Go.transform.localScale = new Vector3(d, d * 1.15f, d);
                SetMatColor(s.Mat, new Color(0.66f, 0.92f, 1f, 0.42f * fade));
            }

            for (int i = 0; i < _sparks.Count; i++)
            {
                SparkSlot sp = _sparks[i];
                if (sp.ObjectId < 0)
                {
                    continue;
                }

                if (_clock >= sp.ExpiresAt)
                {
                    sp.ObjectId = -1;
                    sp.Ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                    sp.Go.SetActive(false);
                }
            }
        }

        /// <summary>Destroys all pooled GameObjects and owned materials.</summary>
        /// <remarks>Pre: main thread. Post: disposed. Side effects: Unity Destroy calls.</remarks>
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            for (int i = 0; i < _shells.Count; i++)
            {
                if (_shells[i].Go != null) Object.Destroy(_shells[i].Go);
                if (_shells[i].Mat != null) Object.Destroy(_shells[i].Mat);
            }

            _shells.Clear();
            for (int i = 0; i < _sparks.Count; i++)
            {
                if (_sparks[i].Go != null) Object.Destroy(_sparks[i].Go);
            }

            _sparks.Clear();
            if (_moteMat != null) Object.Destroy(_moteMat);
            if (_root != null) Object.Destroy(_root.gameObject);
        }

        private void ClearFrozenShell(long objectId)
        {
            for (int i = 0; i < _shells.Count; i++)
            {
                if (_shells[i].ObjectId == objectId)
                {
                    _shells[i].ObjectId = -1;
                    _shells[i].Go.SetActive(false);
                }
            }
        }

        private void AssignFrozenShell(long objectId, float3 center, float radiusM, long bornAtMs, long expiresAtMs)
        {
            ShellSlot target = null;
            for (int i = 0; i < _shells.Count; i++)
            {
                if (_shells[i].ObjectId == objectId)
                {
                    target = _shells[i];
                    break;
                }

                if (target == null && _shells[i].ObjectId < 0)
                {
                    target = _shells[i];
                }
            }

            if (target == null)
            {
                if (_shells.Count < MaxFrozenShells)
                {
                    target = CreateShell(_shells.Count);
                    _shells.Add(target);
                }
                else
                {
                    target = _shells[0];
                }
            }

            target.ObjectId = objectId;
            target.Center = center;
            target.RadiusM = math.max(0.45f, radiusM);
            target.BornAtMs = bornAtMs;
            target.ExpiresAtMs = expiresAtMs;
            target.Go.SetActive(true);
        }

        private void AssignConductSparks(long objectId, float3 center, float3 up)
        {
            SparkSlot target = null;
            for (int i = 0; i < _sparks.Count; i++)
            {
                if (_sparks[i].ObjectId == objectId || _sparks[i].ObjectId < 0)
                {
                    target = _sparks[i];
                    break;
                }
            }

            if (target == null)
            {
                if (_sparks.Count < MaxSparkObjects)
                {
                    ParticleSystem ps = CreateBurst("ConductSpark_" + _sparks.Count,
                        new Color(1f, 0.94f, 0.35f, 0.95f), 0.14f, 3.8f, 0.35f, 32);
                    ps.transform.SetParent(_root, false);
                    var emission = ps.emission;
                    emission.rateOverTime = 24f;
                    target = new SparkSlot { Go = ps.gameObject, Ps = ps };
                    _sparks.Add(target);
                }
                else
                {
                    target = _sparks[0];
                }
            }

            target.ObjectId = objectId;
            target.Center = center;
            target.ExpiresAt = _clock + 0.85f;
            target.Go.transform.SetPositionAndRotation((Vector3)center, Quaternion.LookRotation((Vector3)up));
            target.Go.SetActive(true);
            target.Ps.Play(true);
        }

        private ShellSlot CreateShell(int index)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "FrozenObjectShell_" + index;
            go.transform.SetParent(_root, false);
            Collider col = go.GetComponent<Collider>();
            if (col != null) Object.Destroy(col);

            Material mat = _unlitShader != null ? new Material(_unlitShader) : new Material(Shader.Find("Standard"));
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_SrcBlend"))
            {
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            }

            if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 0);
            mat.renderQueue = 3000;
            SetMatColor(mat, new Color(0.66f, 0.92f, 1f, 0.42f));
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            go.SetActive(false);
            return new ShellSlot { Go = go, Mat = mat };
        }

        private ParticleSystem CreateBurst(string name, Color color, float size, float speed, float life, int max)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_root, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = max;
            main.startColor = color;
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.6f, size);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.45f, speed);
            main.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.65f, life);
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.45f;
            var fade = ps.colorOverLifetime;
            fade.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.12f), new GradientAlphaKey(0f, 1f) });
            fade.color = g;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = _moteMat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return ps;
        }

        private static void EmitBurst(ParticleSystem ps, float3 pos, Quaternion rot, int count)
        {
            if (ps == null) return;
            ps.transform.SetPositionAndRotation((Vector3)pos, rot);
            ps.Emit(count);
        }

        private static void SetMatColor(Material mat, Color color)
        {
            if (mat == null) return;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            else if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
        }
    }
}
