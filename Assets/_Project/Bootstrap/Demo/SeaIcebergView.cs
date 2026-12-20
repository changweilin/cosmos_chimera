using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Planet;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// Presentation of floating sea icebergs planned by <see cref="SeaIcebergPlanner"/> (P3-28).
    /// Builds 3 faceted glacier silhouettes (spire, tabular floe, twin ridge) with snow crowns and submerged blue keels.
    /// </summary>
    /// <remarks>Pure presentation: reads <see cref="SeaIcebergLayout"/>; never mutates rule state.</remarks>
    internal sealed class SeaIcebergView
    {
        private const float CullRadiusM = 240f;
        private const float BobAmplitudeM = 0.14f;
        private const float BobFrequencyRad = 0.85f;

        private sealed class Entry
        {
            public SeaIceberg Iceberg;
            public GameObject Root;
            public float3 BasePos;
            public float Phase;
        }

        private readonly Transform _root;
        private readonly List<Entry> _entries = new List<Entry>();
        private readonly List<Mesh> _meshes = new List<Mesh>();
        private readonly Material _material;

        /// <summary>Number of instantiated iceberg roots (for tests).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        internal int IcebergCount => _entries.Count;

        /// <summary>Creates procedural iceberg meshes, colliders, and materials under <paramref name="parent"/>.</summary>
        /// <remarks>
        /// Pre: parent != null; layout != null; planet.IsValid.
        /// Post: one upright colliding GameObject per iceberg positioned at sea level.
        /// Side effects: creates GameObjects, meshes, and one shared material.
        /// </remarks>
        internal SeaIcebergView(
            Transform parent,
            SeaIcebergLayout layout,
            in PlanetConfig planet,
            Shader sceneryShader = null,
            Shader toonShader = null)
        {
            Contract.Requires(parent != null && layout != null, "parent and layout are required");
            Contract.Requires(planet.IsValid, "planet must be valid");

            _root = new GameObject("SeaIcebergs").transform;
            _root.SetParent(parent, false);

            Shader propsShader = sceneryShader ?? Shader.Find("Cosmimera/ToonScenery");
            if (propsShader != null)
            {
                _material = PlanetLook.SceneryMaterial(
                    propsShader,
                    Color.white,
                    new Color(0.55f, 0.86f, 1.0f),
                    0.12f,
                    0f,
                    0.18f,
                    0f);
            }
            else
            {
                Shader fallback = toonShader
                    ?? Shader.Find("Cosmimera/ToonOutlined")
                    ?? Shader.Find("Universal Render Pipeline/Lit")
                    ?? Shader.Find("Standard");
                _material = new Material(fallback) { enableInstancing = true, color = new Color(0.84f, 0.94f, 1.0f) };
            }

            IReadOnlyList<SeaIceberg> icebergs = layout.Icebergs;
            for (int i = 0; i < icebergs.Count; i++)
            {
                _entries.Add(BuildEntry(icebergs[i], planet));
            }
        }

        /// <summary>Updates distance culling and subtle vertical bobbing without allocating.</summary>
        /// <remarks>
        /// Pre: planet.IsValid.
        /// Post: icebergs beyond <see cref="CullRadiusM"/> are deactivated; visible icebergs bob ±0.14 m around sea level.
        /// Side effects: updates GameObject active states and transforms.
        /// </remarks>
        internal void Sync(in PlanetConfig planet, float3 playerPos, float timeSec)
        {
            float3 playerDir = planet.ToDirection(playerPos);
            float minDot = math.cos(CullRadiusM / planet.Radius);

            int count = _entries.Count;
            for (int i = 0; i < count; i++)
            {
                Entry e = _entries[i];
                bool visible = math.dot(e.Iceberg.Center, playerDir) >= minDot;
                if (e.Root.activeSelf != visible)
                {
                    e.Root.SetActive(visible);
                }

                if (!visible) continue;

                float bob = math.sin(timeSec * BobFrequencyRad + e.Phase) * BobAmplitudeM;
                float3 pos = e.BasePos + e.Iceberg.Center * bob;
                e.Root.transform.position = new Vector3(pos.x, pos.y, pos.z);
            }
        }

        /// <summary>Destroys all owned meshes, materials, and root GameObject.</summary>
        /// <remarks>Pre: none. Post: resources released. Side effects: destroys Unity objects.</remarks>
        internal void Dispose()
        {
            for (int i = 0; i < _meshes.Count; i++)
            {
                if (_meshes[i] != null) Object.Destroy(_meshes[i]);
            }

            _meshes.Clear();
            _entries.Clear();
            if (_material != null) Object.Destroy(_material);
            if (_root != null) Object.Destroy(_root.gameObject);
        }

        private Entry BuildEntry(in SeaIceberg ib, in PlanetConfig planet)
        {
            float3 basePos = planet.ToWorld(ib.Center, PlanetLook.SeaLevelM);
            PlanetFrame frame = PlanetFrame.FromUp(ib.Center);
            Quaternion rot = Quaternion.LookRotation((Vector3)frame.North, (Vector3)frame.Up)
                             * Quaternion.Euler(0f, math.degrees(ib.YawRad), 0f);

            var go = new GameObject("Iceberg_" + ib.Variant + "_" + ib.Id);
            go.transform.SetParent(_root, false);
            go.transform.SetPositionAndRotation(new Vector3(basePos.x, basePos.y, basePos.z), rot);

            Mesh mesh = BuildIcebergMesh(ib);
            if (Application.isPlaying)
            {
                mesh.UploadMeshData(true);
            }

            _meshes.Add(mesh);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _material;
            mr.lightProbeUsage = LightProbeUsage.Off;
            mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            mr.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;

            var collider = go.AddComponent<CapsuleCollider>();
            collider.direction = 1;
            collider.radius = ib.RadiusM * 0.92f;
            collider.height = math.max(collider.radius * 2f, ib.CrownHeightM + ib.KeelDepthM);
            collider.center = new Vector3(0f, (ib.CrownHeightM - ib.KeelDepthM) * 0.5f, 0f);

            return new Entry
            {
                Iceberg = ib,
                Root = go,
                BasePos = basePos,
                Phase = (ib.Id * 1.6180339f) % (2f * math.PI),
            };
        }

        private static Mesh BuildIcebergMesh(in SeaIceberg ib)
        {
            const int sides = 8;
            int variant = ib.Variant % SeaIcebergPlanner.VariantCount;
            float r = ib.RadiusM;
            float crown = ib.CrownHeightM;
            float keel = ib.KeelDepthM;

            var verts = new List<Vector3>(sides * 18);
            var norms = new List<Vector3>(sides * 18);
            var cols = new List<Color>(sides * 18);
            var tris = new List<int>(sides * 18);

            Color snowCrown = new Color(0.96f, 0.99f, 1.00f, 1f);
            Color iceUpper = new Color(0.78f, 0.93f, 1.00f, 1f);
            Color waterLine = new Color(0.46f, 0.80f, 0.96f, 1f);
            Color deepKeel = new Color(0.14f, 0.44f, 0.66f, 1f);

            Vector3[] rim = new Vector3[sides];
            Vector3[] upper = new Vector3[sides];
            Vector3[] lower = new Vector3[sides];
            float upperScale = variant == 1 ? 0.86f : (variant == 2 ? 0.68f : 0.52f);
            float upperY = variant == 1 ? crown * 0.84f : (variant == 2 ? crown * 0.58f : crown * 0.56f);

            for (int i = 0; i < sides; i++)
            {
                float a = i * (2f * math.PI / sides);
                float jitter = 0.82f + 0.18f * math.sin(a * 3f + ib.Id * 1.3f + variant * 1.7f);
                float c = math.cos(a);
                float s = math.sin(a);
                float ri = r * jitter;
                rim[i] = new Vector3(c * ri, 0.12f, s * ri);
                upper[i] = new Vector3(
                    c * ri * upperScale,
                    upperY * (variant == 1 ? (0.94f + 0.08f * math.cos(a * 2f)) : (0.85f + 0.25f * math.sin(a * 2f + ib.Id))),
                    s * ri * upperScale);
                lower[i] = new Vector3(c * ri * 0.62f, -keel * 0.55f, s * ri * 0.62f);
            }

            Vector3 keelTip = new Vector3(0f, -keel, 0f);

            for (int i = 0; i < sides; i++)
            {
                int next = (i + 1) % sides;
                // Submerged keel cone + lower skirt.
                AddTri(verts, norms, cols, tris, lower[i], lower[next], keelTip, waterLine, waterLine, deepKeel);
                AddQuad(verts, norms, cols, tris, rim[i], rim[next], lower[next], lower[i], waterLine, waterLine, deepKeel);
                // Above-water glacier walls.
                AddQuad(verts, norms, cols, tris, upper[i], upper[next], rim[next], rim[i], iceUpper, iceUpper, waterLine);
            }

            if (variant == 0)
            {
                // Spire crown.
                Vector3 peak = new Vector3(r * 0.08f, crown, -r * 0.05f);
                for (int i = 0; i < sides; i++)
                {
                    int next = (i + 1) % sides;
                    AddTri(verts, norms, cols, tris, upper[next], upper[i], peak, iceUpper, iceUpper, snowCrown);
                }
            }
            else if (variant == 1)
            {
                // Flat tabular floe plateau.
                Vector3 center = new Vector3(0f, crown * 0.90f, 0f);
                for (int i = 0; i < sides; i++)
                {
                    int next = (i + 1) % sides;
                    AddTri(verts, norms, cols, tris, upper[next], upper[i], center, snowCrown, snowCrown, snowCrown);
                }
            }
            else
            {
                // Twin-ridge glacier crest.
                Vector3 ridgeA = new Vector3(-r * 0.24f, crown * 0.98f, 0f);
                Vector3 ridgeB = new Vector3(r * 0.26f, crown * 0.78f, r * 0.08f);
                for (int i = 0; i < sides; i++)
                {
                    int next = (i + 1) % sides;
                    Vector3 apex = (upper[i].x + upper[next].x) <= 0f ? ridgeA : ridgeB;
                    AddTri(verts, norms, cols, tris, upper[next], upper[i], apex, iceUpper, iceUpper, snowCrown);
                }
            }

            var mesh = new Mesh { name = "SeaIceberg_" + variant + "_" + ib.Id };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetColors(cols);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void AddTri(
            List<Vector3> verts,
            List<Vector3> norms,
            List<Color> cols,
            List<int> tris,
            Vector3 a,
            Vector3 b,
            Vector3 c,
            Color ca,
            Color cb,
            Color cc)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            float mag = n.magnitude;
            n = mag > 1e-5f ? n / mag : Vector3.forward;

            int idx = verts.Count;
            verts.Add(a); verts.Add(b); verts.Add(c);
            norms.Add(n); norms.Add(n); norms.Add(n);
            cols.Add(ca); cols.Add(cb); cols.Add(cc);
            tris.Add(idx); tris.Add(idx + 1); tris.Add(idx + 2);
        }

        private static void AddQuad(
            List<Vector3> verts,
            List<Vector3> norms,
            List<Color> cols,
            List<int> tris,
            Vector3 a,
            Vector3 b,
            Vector3 c,
            Vector3 d,
            Color ca,
            Color cb,
            Color cc)
        {
            AddTri(verts, norms, cols, tris, a, c, b, ca, cc, cb);
            AddTri(verts, norms, cols, tris, a, d, c, ca, cc, cc);
        }
    }
}
