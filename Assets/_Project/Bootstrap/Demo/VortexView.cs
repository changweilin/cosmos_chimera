using System;
using System.Collections.Generic;
using Cosmimera.Planet;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;


namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// Presentation of the small wind vortices near the player (weather.md#風向): a spinning dust column for each dust
    /// devil, a tall widening funnel of dust and cloud for each tornado, and a loose ring of leaves for each eddy.
    /// Cyclones are drawn by the sky and cloud shaders, not here.
    /// </summary>
    /// <remarks>
    /// Pre: Sync from the main thread once per tick. Post: at most <see cref="Pool"/> columns, nearest first.
    /// Side effects: creates and owns particle systems under its root; Dispose destroys the material.
    /// </remarks>
    internal sealed class VortexView
    {
        internal const int Pool = 4;
        private const int BandSegments = 12;


        private readonly Transform _root;
        private readonly Material _material;
        private readonly Mesh _cycloneBandMesh;
        private readonly ParticleSystem[] _columns = new ParticleSystem[Pool];
        private readonly Transform[] _lowerBands = new Transform[Pool];
        private readonly Transform[] _upperBands = new Transform[Pool];
        private readonly VortexKind[] _kinds = new VortexKind[Pool];
        private readonly List<int> _order = new List<int>();
        private readonly float3[] _centers = new float3[WindField.MaxVortices * 4];


        internal VortexView(Transform parent)
        {
            _material = new Material(Resources.Load<Shader>("WeatherMote")) { enableInstancing = true };
            _cycloneBandMesh = BuildCycloneBandMesh();
            _root = new GameObject("Wind vortices").transform;
            _root.SetParent(parent, false);
            for (int i = 0; i < Pool; i++)
            {
                _columns[i] = Column(i);
                _lowerBands[i] = CreateBand(_columns[i].transform, "CycloneBandLower");
                _upperBands[i] = CreateBand(_columns[i].transform, "CycloneBandUpper");
            }
        }


        internal void Dispose()
        {
            UnityEngine.Object.Destroy(_material);
            UnityEngine.Object.Destroy(_cycloneBandMesh);
        }


        /// <summary>Places a column on each nearest dust devil, tornado or eddy within reach.</summary>
        /// <remarks>
        /// Pre: vortices from WeatherService.VorticesAround; ground gives altitude (m) of a direction.
        /// Post: columns beyond the live vortices stop emitting. Side effects: particle transforms and emission.
        /// </remarks>
        internal void Sync(IReadOnlyList<WindVortex> vortices, in PlanetConfig planet, Vector3 player,
            Func<float3, float> ground)
        {
            _order.Clear();
            float3 p = player;
            for (int i = 0; i < vortices.Count && i < _centers.Length; i++)
            {
                if (vortices[i].Kind == VortexKind.Cyclone || vortices[i].PeakPermille < 60) continue;
                _centers[i] = planet.ToWorld(vortices[i].Center, 0f);
                _order.Add(i);
            }


            // Nearest first: insertion sort over a handful of entries, no comparer allocation.
            for (int a = 1; a < _order.Count; a++)
            {
                int key = _order[a];
                float d = math.distancesq(_centers[key], p);
                int b = a - 1;
                while (b >= 0 && math.distancesq(_centers[_order[b]], p) > d)
                {
                    _order[b + 1] = _order[b];
                    b--;
                }


                _order[b + 1] = key;
            }


            for (int slot = 0; slot < Pool; slot++)
            {
                ParticleSystem ps = _columns[slot];
                if (slot >= _order.Count)
                {
                    if (ps.isEmitting) ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                    _lowerBands[slot].gameObject.SetActive(false);
                    _upperBands[slot].gameObject.SetActive(false);
                    continue;
                }


                WindVortex v = vortices[_order[slot]];
                float3 up = v.Center;
                float3 foot = planet.ToWorld(up, ground(up));
                PlanetFrame frame = PlanetFrame.FromUp(up);
                ps.transform.SetPositionAndRotation(foot, Quaternion.LookRotation(frame.North, frame.Up));
                if (_kinds[slot] != v.Kind || !ps.isEmitting) Shape(ps, v.Kind);
                _kinds[slot] = v.Kind;
                Drive(ps, v);
                DriveBands(_lowerBands[slot], _upperBands[slot], v, slot);
                if (!ps.isEmitting) ps.Play(true);
            }
        }


        private ParticleSystem Column(int index)
        {
            var go = new GameObject("Vortex " + index);
            go.transform.SetParent(_root, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            // Local space: particles orbit the column's own axis (the planet's up where it stands) and follow it as it drifts.
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.maxParticles = 420;
            main.startSpeed = 0f;
            var fade = ps.colorOverLifetime;
            fade.enabled = true;
            var opacity = new Gradient();
            // PA-04 + PA-21: Sunlit wind-sheen core -> crisp cyan-white mid-swirl -> high-contrast cool cyan rim.
            opacity.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1.00f, 0.98f, 0.90f), 0f),
                    new GradientColorKey(new Color(0.84f, 0.95f, 0.99f), 0.50f),
                    new GradientColorKey(new Color(0.24f, 0.58f, 0.76f), 1f)
                },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.14f),
                    new GradientAlphaKey(0.76f, 0.68f), new GradientAlphaKey(0f, 1f) });
            fade.color = opacity;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            // Circle emits in its local XY plane; turn it flat onto the ground (local XZ).
            shape.rotation = new Vector3(90f, 0f, 0f);
            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.Local;
            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.4f;
            noise.frequency = 0.5f;
            var psr = go.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = _material;
            psr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            psr.receiveShadows = false;
            return ps;
        }


        private Transform CreateBand(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = _cycloneBandMesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _material;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            go.SetActive(false);
            return go.transform;
        }


        private static Mesh BuildCycloneBandMesh()
        {
            // PA-21: 48-vertex, 96-triangle chunky 1-tier beveled cartoon cyclone ribbon ring.
            // Uses WeatherMote center UV (0.5, 0.5) so vertex colors drive warm sunlit core + cool cyan dark rim
            // with zero extra Shader Passes and zero extra VRAM.
            const int profilePts = 4;
            int vertCount = BandSegments * profilePts;
            var verts = new Vector3[vertCount];
            var colors = new Color[vertCount];
            var uvs = new Vector2[vertCount];
            var tris = new int[BandSegments * profilePts * 6];


            // Diamond 1-tier beveled cross-section (radial offset, vertical offset)
            var dr = new[] { 0.00f, 0.22f, 0.00f, -0.16f };
            var dy = new[] { 0.28f, 0.04f, -0.22f, 0.02f };
            var profileColors = new[]
            {
                new Color(1.00f, 0.97f, 0.88f, 0.92f), // warm sunlit wind-sheen core ridge
                new Color(0.84f, 0.96f, 1.00f, 0.86f), // crisp sunlit-cyan outer bevel edge
                new Color(0.14f, 0.36f, 0.54f, 0.42f), // deep cool cyan-indigo trailing keel
                new Color(0.22f, 0.56f, 0.74f, 0.78f), // high-contrast cool cyan inner rim
            };


            var centerUv = new Vector2(0.5f, 0.5f);
            for (int s = 0; s < BandSegments; s++)
            {
                float a = s * (2f * math.PI / BandSegments);
                float ca = math.cos(a);
                float sa = math.sin(a);
                float rBase = 1.0f + 0.14f * math.cos(a * 2f);
                float yBase = 0.22f * math.sin(a * 2f);
                for (int p = 0; p < profilePts; p++)
                {
                    int idx = s * profilePts + p;
                    float r = rBase + dr[p];
                    verts[idx] = new Vector3(ca * r, yBase + dy[p], sa * r);
                    colors[idx] = profileColors[p];
                    uvs[idx] = centerUv;
                }
            }


            int k = 0;
            for (int s = 0; s < BandSegments; s++)
            {
                int sn = (s + 1) % BandSegments;
                for (int p = 0; p < profilePts; p++)
                {
                    int pn = (p + 1) % profilePts;
                    int i0 = s * profilePts + p;
                    int i1 = sn * profilePts + p;
                    int i2 = sn * profilePts + pn;
                    int i3 = s * profilePts + pn;
                    tris[k++] = i0;
                    tris[k++] = i1;
                    tris[k++] = i2;
                    tris[k++] = i0;
                    tris[k++] = i2;
                    tris[k++] = i3;
                }
            }


            var mesh = new Mesh
            {
                name = "SculptedCycloneBand",
                vertices = verts,
                colors = colors,
                uv = uvs,
                triangles = tris,
            };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            if (Application.isPlaying)
            {
                mesh.UploadMeshData(true);
            }
            return mesh;
        }


        private static void DriveBands(Transform lower, Transform upper, in WindVortex v, int slot)
        {
            float peak = math.saturate(v.PeakPermille / 1000f);
            float t = Time.time;
            float phase = slot * 90f;
            float spinDeg = v.Spin * t * 180f;


            lower.gameObject.SetActive(true);
            switch (v.Kind)
            {
                case VortexKind.Tornado:
                {
                    upper.gameObject.SetActive(true);
                    float rLow = math.max(0.8f, v.CoreM * 0.95f);
                    float rHigh = math.max(1.5f, v.CoreM * 1.85f);
                    lower.localPosition = new Vector3(0f, 2.2f + 0.35f * math.sin(t * 3.1f + slot), 0f);
                    lower.localRotation = Quaternion.Euler(7f, spinDeg * (1.25f + 0.6f * peak) + phase, -5f);
                    lower.localScale = new Vector3(rLow, 1.35f + 0.45f * peak, rLow);


                    upper.localPosition = new Vector3(0f, 7.5f + 0.65f * math.cos(t * 2.4f + slot), 0f);
                    upper.localRotation = Quaternion.Euler(-8f, spinDeg * (0.95f + 0.5f * peak) + phase + 120f, 6f);
                    upper.localScale = new Vector3(rHigh, 1.85f + 0.65f * peak, rHigh);
                    break;
                }
                case VortexKind.DustDevil:
                {
                    upper.gameObject.SetActive(true);
                    float rLow = math.max(0.45f, v.CoreM * 0.85f);
                    float rHigh = math.max(0.75f, v.CoreM * 1.25f);
                    lower.localPosition = new Vector3(0f, 0.9f + 0.2f * math.sin(t * 4.5f + slot), 0f);
                    lower.localRotation = Quaternion.Euler(5f, spinDeg * (2.1f + 1.1f * peak) + phase, -4f);
                    lower.localScale = new Vector3(rLow, 0.72f + 0.28f * peak, rLow);


                    upper.localPosition = new Vector3(0f, 2.8f + 0.3f * math.cos(t * 3.7f + slot), 0f);
                    upper.localRotation = Quaternion.Euler(-6f, spinDeg * (1.65f + 0.9f * peak) + phase + 140f, 5f);
                    upper.localScale = new Vector3(rHigh, 0.95f + 0.35f * peak, rHigh);
                    break;
                }
                default:
                {
                    // Eddy: single crisp low-skimming sculpted breeze ring.
                    upper.gameObject.SetActive(false);
                    float rEddy = math.max(0.55f, v.CoreM * 1.35f);
                    lower.localPosition = new Vector3(0f, 0.35f + 0.08f * math.sin(t * 2.8f + slot), 0f);
                    lower.localRotation = Quaternion.Euler(3f, spinDeg * 0.75f + phase, -3f);
                    lower.localScale = new Vector3(rEddy, 0.36f + 0.14f * peak, rEddy);
                    break;
                }
            }
        }


        // Kind-specific look; called when a slot changes kind so the pool can serve any mix.
        private static void Shape(ParticleSystem ps, VortexKind kind)
        {
            var main = ps.main;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            switch (kind)
            {
                case VortexKind.Tornado:
                    main.startLifetime = new ParticleSystem.MinMaxCurve(3.5f, 5f);
                    main.startSize = new ParticleSystem.MinMaxCurve(1.2f, 2.6f);
                    main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.42f, 0.42f, 0.44f, 0.75f),
                        new Color(0.62f, 0.56f, 0.48f, 0.7f));
                    // Narrow at the ground, wide where it meets the cloud base: the funnel.
                    size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 2.6f));
                    break;
                case VortexKind.DustDevil:
                    main.startLifetime = new ParticleSystem.MinMaxCurve(1.6f, 2.6f);
                    main.startSize = new ParticleSystem.MinMaxCurve(0.25f, 0.6f);
                    main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.78f, 0.66f, 0.46f, 0.55f),
                        new Color(0.66f, 0.56f, 0.4f, 0.45f));
                    size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.7f, 1f, 1.8f));
                    break;
                default:
                    // Eddy: a few leaves and seeds wheeling low over the ground.
                    main.startLifetime = new ParticleSystem.MinMaxCurve(2.5f, 4f);
                    main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.16f);
                    main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.42f, 0.56f, 0.24f, 0.9f),
                        new Color(0.7f, 0.56f, 0.26f, 0.9f));
                    size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Constant(0f, 1f, 1f));
                    break;
            }
        }


        private static void Drive(ParticleSystem ps, in WindVortex v)
        {
            float peak = v.PeakPermille / 1000f;
            var shape = ps.shape;
            var vel = ps.velocityOverLifetime;
            var emission = ps.emission;
            // Orbit speed (rad/s) so the core wall turns at a speed that reads at a glance; sign = spin.
            float spin = v.Spin;
            switch (v.Kind)
            {
                case VortexKind.Tornado:
                    shape.radius = v.CoreM * 0.8f;
                    vel.orbitalY = spin * (2.4f + 1.6f * peak);
                    vel.radial = new ParticleSystem.MinMaxCurve(0.6f, 1.6f);
                    vel.y = new ParticleSystem.MinMaxCurve(6f, 10f);
                    emission.rateOverTime = 70f * peak;
                    break;
                case VortexKind.DustDevil:
                    shape.radius = v.CoreM;
                    vel.orbitalY = spin * (4f + 3f * peak);
                    vel.radial = new ParticleSystem.MinMaxCurve(-0.15f, 0.2f);
                    vel.y = new ParticleSystem.MinMaxCurve(2f, 4.5f);
                    emission.rateOverTime = 55f * peak;
                    break;
                default:
                    shape.radius = v.CoreM * 1.6f;
                    vel.orbitalY = spin * 0.9f;
                    vel.radial = new ParticleSystem.MinMaxCurve(-0.2f, 0.05f);
                    vel.y = new ParticleSystem.MinMaxCurve(0.1f, 0.6f);
                    emission.rateOverTime = 14f * peak;
                    break;
            }


            // Unused curve modes must match the active one (Unity rejects mixed modes on velocityOverLifetime).
            vel.x = new ParticleSystem.MinMaxCurve(0f, 0f);
            vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);
            vel.orbitalX = 0f;
            vel.orbitalZ = 0f;
        }
    }
}