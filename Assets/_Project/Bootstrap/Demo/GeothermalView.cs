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
    /// Presentation of the seven volcanic/geothermal surface features (P3-22, planet-world.md#火山地熱):
    /// ground-hugging ribbons/discs and particles, culled beyond <see cref="CullRadiusM"/>.
    /// </summary>
    /// <remarks>
    /// Pure presentation: reads <see cref="GeothermalLayout"/> and <see cref="Encounter.GeothermalBlasts"/>;
    /// never modifies rule state.
    /// </remarks>
    internal sealed class GeothermalView
    {
        private const float CullRadiusM = 200f;
        private const int DiscSegments = 20;
        private const int StripSegments = 12;

        private sealed class Entry
        {
            public GeothermalFeature Feature;
            public GameObject Root;
            public Mesh Mesh;
            public ParticleSystem Particles;
            public Material Material;
        }

        private readonly Transform _root;
        private readonly List<Entry> _entries = new List<Entry>();
        private readonly Material _lavaMat;
        private readonly Material _ashMat;
        private readonly Material _mudMat;
        private readonly Material _geyserMat;
        private readonly Material _sulfurMat;
        private readonly Material _springMat;
        private readonly Material _gasMat;
        private readonly Material _moteMat;
        private readonly Material _fireMoteMat;

        /// <summary>Number of geothermal features instantiated (for tests).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        internal int FeatureCount => _entries.Count;

        /// <summary>Builds visual patches and emitters for <paramref name="layout"/> under <paramref name="parent"/>.</summary>
        /// <remarks>
        /// Pre: parent != null; layout != null; planet.IsValid; groundAltitude != null.
        /// Post: one visual entry per feature; materials owned by this view.
        /// Side effects: creates GameObjects, meshes, materials, and particle systems.
        /// </remarks>
        internal GeothermalView(Transform parent, GeothermalLayout layout, in PlanetConfig planet, Func<float3, float> groundAltitude)
        {
            Contract.Requires(parent != null && layout != null && groundAltitude != null, "parent, layout, groundAltitude required");
            Contract.Requires(planet.IsValid, "planet must be valid");

            _root = new GameObject("GeothermalFeatures").transform;
            _root.SetParent(parent, false);

            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
            Shader lavaShader = Resources.Load<Shader>("LavaFlow") ?? unlit;
            Shader moteShader = Resources.Load<Shader>("WeatherMote") ?? unlit;
            Shader fireMoteShader = Resources.Load<Shader>("FireMote") ?? moteShader;

            _lavaMat = new Material(lavaShader) { color = new Color(1.0f, 0.34f, 0.06f, 0.96f) };
            _ashMat = new Material(unlit) { color = new Color(0.24f, 0.22f, 0.21f, 0.85f) };
            _mudMat = new Material(unlit) { color = new Color(0.36f, 0.28f, 0.20f, 0.92f) };
            _geyserMat = new Material(unlit) { color = new Color(0.68f, 0.72f, 0.70f, 0.90f) };
            _sulfurMat = new Material(unlit) { color = new Color(0.76f, 0.78f, 0.16f, 0.82f) };
            _springMat = new Material(unlit) { color = new Color(0.18f, 0.78f, 0.86f, 0.88f) };
            _gasMat = new Material(unlit) { color = new Color(0.56f, 0.76f, 0.50f, 0.55f) };
            _moteMat = new Material(moteShader);
            _fireMoteMat = new Material(fireMoteShader);

            IReadOnlyList<GeothermalFeature> features = layout.Features;
            for (int i = 0; i < features.Count; i++)
            {
                _entries.Add(BuildEntry(features[i], planet, groundAltitude));
            }
        }

        /// <summary>Updates culling and periodic eruption / recharge visuals for this frame.</summary>
        /// <remarks>
        /// Pre: planet.IsValid; nowMs &gt;= 0.
        /// Post: entries beyond CullRadiusM are inactive; periodic vents emit particles in Warning/Erupting phases.
        /// Side effects: toggles GameObject active state and emits particles.
        /// </remarks>
        internal void Sync(in PlanetConfig planet, float3 playerPos, long nowMs, Func<int, long, bool> isGasRecharging)
        {
            float3 playerDir = planet.ToDirection(playerPos);
            float cullAngle = CullRadiusM / planet.Radius;
            float minDot = math.cos(cullAngle);

            for (int i = 0; i < _entries.Count; i++)
            {
                Entry e = _entries[i];
                bool visible = math.dot(e.Feature.Center, playerDir) >= minDot;
                if (e.Root.activeSelf != visible) e.Root.SetActive(visible);
                if (!visible || e.Particles == null) continue;

                GeothermalKind kind = e.Feature.Kind;
                if (kind == GeothermalKind.MudVolcano || kind == GeothermalKind.Geyser)
                {
                    GeothermalPhase phase = GeothermalRules.PhaseAt(e.Feature, nowMs, out _);
                    var emission = e.Particles.emission;
                    emission.rateOverTime = phase == GeothermalPhase.Erupting ? 38f
                        : phase == GeothermalPhase.Warning ? 14f : 2f;
                }
                else if (kind == GeothermalKind.GasVent && isGasRecharging != null)
                {
                    bool cooling = isGasRecharging(e.Feature.Id, nowMs);
                    var emission = e.Particles.emission;
                    emission.rateOverTime = cooling ? 0f : 8f;
                }
            }
        }

        /// <summary>Destroys owned materials and procedural meshes.</summary>
        /// <remarks>Pre: none. Post: resources released. Side effects: destroys Unity assets.</remarks>
        internal void Dispose()
        {
            for (int i = 0; i < _entries.Count; i++)
            {
                if (_entries[i].Mesh != null) Object.Destroy(_entries[i].Mesh);
            }

            _entries.Clear();
            Object.Destroy(_lavaMat);
            Object.Destroy(_ashMat);
            Object.Destroy(_mudMat);
            Object.Destroy(_geyserMat);
            Object.Destroy(_sulfurMat);
            Object.Destroy(_springMat);
            Object.Destroy(_gasMat);
            Object.Destroy(_moteMat);
            Object.Destroy(_fireMoteMat);
        }

        private Entry BuildEntry(in GeothermalFeature f, in PlanetConfig planet, Func<float3, float> groundAltitude)
        {
            var go = new GameObject("Geo_" + f.Kind + "_" + f.Id);
            go.transform.SetParent(_root, false);

            Mesh mesh = f.Kind == GeothermalKind.LavaFlow
                ? BuildStripMesh(f, planet, groundAltitude)
                : BuildDiscMesh(f, planet, groundAltitude);

            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = MaterialFor(f.Kind);
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;

            ParticleSystem ps = BuildEmitter(go.transform, f, planet, groundAltitude);
            return new Entry { Feature = f, Root = go, Mesh = mesh, Particles = ps, Material = mr.sharedMaterial };
        }

        private Material MaterialFor(GeothermalKind kind) => kind switch
        {
            GeothermalKind.LavaFlow => _lavaMat,
            GeothermalKind.AshPlain => _ashMat,
            GeothermalKind.MudVolcano => _mudMat,
            GeothermalKind.Geyser => _geyserMat,
            GeothermalKind.SulfurVent => _sulfurMat,
            GeothermalKind.HotSpring => _springMat,
            GeothermalKind.GasVent => _gasMat,
            _ => _ashMat,
        };

        private static Mesh BuildStripMesh(in GeothermalFeature f, in PlanetConfig planet, Func<float3, float> groundAltitude)
        {
            float3 across = math.normalize(math.cross(f.Center, f.Along));
            int cols = 2;
            var verts = new Vector3[(StripSegments + 1) * cols];
            var uvs = new Vector2[verts.Length];
            var tris = new int[StripSegments * 6];
            float halfLen = f.LengthM * 0.5f;
            float halfW = f.RadiusM;

            for (int i = 0; i <= StripSegments; i++)
            {
                float t = i / (float)StripSegments;
                float alongM = math.lerp(-halfLen, halfLen, t);
                for (int c = 0; c < cols; c++)
                {
                    float sideM = c == 0 ? -halfW : halfW;
                    float3 dir = math.normalize(f.Center + (f.Along * alongM + across * sideM) / planet.Radius);
                    float alt = groundAltitude(dir) + 0.08f;
                    int idx = i * cols + c;
                    verts[idx] = planet.ToWorld(dir, alt);
                    uvs[idx] = new Vector2(c, t * 4f);
                }

                if (i < StripSegments)
                {
                    int b = i * 6;
                    int r0 = i * cols;
                    int r1 = (i + 1) * cols;
                    tris[b] = r0; tris[b + 1] = r1; tris[b + 2] = r0 + 1;
                    tris[b + 3] = r0 + 1; tris[b + 4] = r1; tris[b + 5] = r1 + 1;
                }
            }

            var mesh = new Mesh { name = "LavaStrip_" + f.Id };
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh BuildDiscMesh(in GeothermalFeature f, in PlanetConfig planet, Func<float3, float> groundAltitude)
        {
            PlanetFrame frame = PlanetFrame.FromUp(f.Center);
            var verts = new Vector3[DiscSegments + 1];
            var uvs = new Vector2[verts.Length];
            var tris = new int[DiscSegments * 3];

            verts[0] = planet.ToWorld(f.Center, groundAltitude(f.Center) + 0.07f);
            uvs[0] = new Vector2(0.5f, 0.5f);

            for (int i = 0; i < DiscSegments; i++)
            {
                float a = i * (2f * math.PI / DiscSegments);
                float3 tangent = frame.East * math.cos(a) + frame.North * math.sin(a);
                float arc = f.RadiusM / planet.Radius;
                float3 dir = math.normalize(f.Center * math.cos(arc) + tangent * math.sin(arc));
                verts[i + 1] = planet.ToWorld(dir, groundAltitude(dir) + 0.07f);
                uvs[i + 1] = new Vector2(0.5f + 0.5f * math.cos(a), 0.5f + 0.5f * math.sin(a));

                int b = i * 3;
                tris[b] = 0;
                tris[b + 1] = i + 1;
                tris[b + 2] = (i + 1) % DiscSegments + 1;
            }

            var mesh = new Mesh { name = "GeoDisc_" + f.Kind + "_" + f.Id };
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private ParticleSystem BuildEmitter(Transform parent, in GeothermalFeature f, in PlanetConfig planet, Func<float3, float> groundAltitude)
        {
            if (f.Kind == GeothermalKind.AshPlain) return null;

            var go = new GameObject("Particles");
            go.transform.SetParent(parent, false);
            go.transform.position = planet.ToWorld(f.Center, groundAltitude(f.Center) + 0.25f);
            go.transform.rotation = Quaternion.FromToRotation(Vector3.up, (Vector3)f.Center);

            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 64;

            var emission = ps.emission;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = math.min(f.RadiusM * 0.7f, 3f);

            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = f.Kind == GeothermalKind.LavaFlow ? _fireMoteMat : _moteMat;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            switch (f.Kind)
            {
                case GeothermalKind.LavaFlow:
                    main.startColor = new Color(1f, 0.52f, 0.14f, 0.85f);
                    main.startSpeed = 1.6f;
                    main.startSize = 0.28f;
                    main.startLifetime = 1.2f;
                    emission.rateOverTime = 8f;
                    break;
                case GeothermalKind.MudVolcano:
                    main.startColor = new Color(0.42f, 0.34f, 0.24f, 0.85f);
                    main.startSpeed = 3.5f;
                    main.startSize = 0.45f;
                    main.startLifetime = 1.4f;
                    emission.rateOverTime = 3f;
                    break;
                case GeothermalKind.Geyser:
                    main.startColor = new Color(0.92f, 0.96f, 1.0f, 0.82f);
                    main.startSpeed = 7.5f;
                    main.startSize = 0.55f;
                    main.startLifetime = 1.6f;
                    emission.rateOverTime = 2f;
                    break;
                case GeothermalKind.SulfurVent:
                    main.startColor = new Color(0.84f, 0.86f, 0.20f, 0.55f);
                    main.startSpeed = 1.2f;
                    main.startSize = 0.75f;
                    main.startLifetime = 2.6f;
                    emission.rateOverTime = 10f;
                    break;
                case GeothermalKind.HotSpring:
                    main.startColor = new Color(0.88f, 0.98f, 1.0f, 0.42f);
                    main.startSpeed = 0.9f;
                    main.startSize = 0.65f;
                    main.startLifetime = 2.4f;
                    emission.rateOverTime = 8f;
                    break;
                case GeothermalKind.GasVent:
                    main.startColor = new Color(0.60f, 0.84f, 0.52f, 0.35f);
                    main.startSpeed = 1.4f;
                    main.startSize = 0.55f;
                    main.startLifetime = 1.8f;
                    emission.rateOverTime = 8f;
                    break;
            }

            return ps;
        }
    }
}
