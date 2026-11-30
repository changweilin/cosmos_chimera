using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Planet;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>Draws the crop fields (P3-21): grassland patches and orchard trees on the rule layer's plant grid.</summary>
    /// <remarks>
    /// REQ: docs/design/planet-world.md#作物田. One root per rule-layer plant, in WorldObjects crop-id order, so a hit
    /// shatters the plant it struck; orchard roots carry a capsule on the trunk (the character stops where creatures
    /// do), grassland roots none (草原型不擋路). Twelve shared meshes, one per crop; a field farther than CullM from the
    /// player is switched off as a whole.
    /// Pre: Configure once. Post: see Configure. Side effects: creates GameObjects, meshes and materials and destroys
    /// them with this component.
    /// </remarks>
    public sealed class CropFieldView : MonoBehaviour
    {
        private const float SinkM = 0.05f;
        private const float CullM = 220f;

        private readonly List<GameObject> _plants = new List<GameObject>();
        private readonly List<GameObject> _fields = new List<GameObject>();
        private readonly List<float3> _fieldCenters = new List<float3>();
        private readonly Mesh[] _meshes = new Mesh[CropFields.KindCount];
        private Material[] _materials;

        /// <summary>Plant roots in WorldObjects crop-id order (id − CropIdBase).</summary>
        /// <remarks>Pre: none. Post: one per plant after Configure. Side effects: none.</remarks>
        public IReadOnlyList<GameObject> Plants => _plants;

        /// <summary>Builds every field.</summary>
        /// <remarks>
        /// Pre: config valid and the planet the layout was planned on; fields, groundAltitude and sceneryShader
        ///      (Cosmimera/ToonScenery) non-null; called once.
        /// Post: Plants.Count == Σ PlantsPerSide² over fields, each root on the ground at its plant's direction, +Y the
        ///       local up; orchard roots hold one CapsuleCollider of the trunk.
        /// Side effects: creates GameObjects, up to twelve meshes and two materials; calls groundAltitude.
        /// </remarks>
        internal void Configure(in PlanetConfig config, IReadOnlyList<RunCropField> fields, Func<float3, float> groundAltitude,
            Shader sceneryShader)
        {
            Contract.Requires(config.IsValid, "config must be valid");
            Contract.Requires(fields != null && groundAltitude != null && sceneryShader != null,
                "fields, groundAltitude and sceneryShader are required");
            Contract.Requires(_materials == null, "Configure must be called once");
            _materials = ObjectMeshes.CreateMaterials(sceneryShader);
            var points = new List<float3>();
            for (int f = 0; f < fields.Count; f++)
            {
                RunCropField field = fields[f];
                var fieldRoot = new GameObject("CropField_" + f + "_" + field.Kind);
                fieldRoot.transform.SetParent(transform, false);
                _fields.Add(fieldRoot);
                _fieldCenters.Add(config.ToWorld(field.Direction, groundAltitude(field.Direction)));
                Mesh mesh = MeshFor(field.Kind);
                bool orchard = field.Form == CropForm.Orchard;
                points.Clear();
                CropFields.Plants(field, config.Radius, points);
                for (int i = 0; i < points.Count; i++)
                {
                    float3 d = points[i];
                    var root = new GameObject("Plant_" + i);
                    root.transform.SetParent(fieldRoot.transform, false);
                    float3 world = config.ToWorld(d, groundAltitude(d) - SinkM);
                    float3 facing = math.normalize(field.Facing - d * math.dot(field.Facing, d));
                    // Orchard trees turn a little each so the rows do not read as one stamped tree.
                    float yaw = orchard ? (Hash((uint)(f * 131 + i)) % 360u) : 0f;
                    root.transform.SetPositionAndRotation((Vector3)world,
                        Quaternion.LookRotation((Vector3)facing, (Vector3)d) * Quaternion.Euler(0f, yaw, 0f));
                    var body = new GameObject("Mesh");
                    body.transform.SetParent(root.transform, false);
                    body.AddComponent<MeshFilter>().sharedMesh = mesh;
                    body.AddComponent<MeshRenderer>().sharedMaterials = new[] { _materials[ObjectMeshes.BodySubmesh] };
                    if (orchard)
                    {
                        var trunk = root.AddComponent<CapsuleCollider>();
                        trunk.radius = 0.5f;
                        trunk.height = CropFields.HeightM(field.Kind);
                        trunk.center = new Vector3(0f, 0.5f * trunk.height, 0f);
                    }

                    _plants.Add(root);
                }
            }
        }

        /// <summary>The drawn root of plant <paramref name="index"/> (id − CropIdBase), or null.</summary>
        /// <remarks>Pre: none. Post: null outside Plants or once removed. Side effects: none.</remarks>
        public GameObject Root(int index) => index >= 0 && index < _plants.Count ? _plants[index] : null;

        /// <summary>Hides plant <paramref name="index"/> for good (it was destroyed).</summary>
        /// <remarks>Pre: none. Post: Root(index) is null. Side effects: deactivates and forgets the root.</remarks>
        public void Remove(int index)
        {
            GameObject root = Root(index);
            if (root == null) return;
            root.SetActive(false);
            _plants[index] = null;
        }

        /// <summary>Switches fields on within CullM of <paramref name="player"/> and off beyond.</summary>
        /// <remarks>Pre: player finite. Post: each field root active iff within CullM. Side effects: toggles GameObjects.</remarks>
        public void Sync(float3 player)
        {
            for (int f = 0; f < _fields.Count; f++)
            {
                bool near = math.distancesq(player, _fieldCenters[f]) <= CullM * CullM;
                if (_fields[f].activeSelf != near) _fields[f].SetActive(near);
            }
        }

        private Mesh MeshFor(CropKind kind)
        {
            Mesh mesh = _meshes[(int)kind];
            if (mesh != null) return mesh;
            mesh = CropMeshes.Build(kind);
            _meshes[(int)kind] = mesh;
            return mesh;
        }

        private static uint Hash(uint x)
        {
            x ^= x >> 16;
            x *= 0x7feb352dU;
            x ^= x >> 15;
            x *= 0x846ca68bU;
            x ^= x >> 16;
            return x;
        }

        private void OnDestroy()
        {
            foreach (Mesh m in _meshes)
            {
                if (m != null) Destroy(m);
            }

            if (_materials == null) return;
            foreach (Material m in _materials)
            {
                if (m != null) Destroy(m);
            }
        }
    }

    /// <summary>Low-poly crop meshes in vertex colour (toon scenery), one per crop, origin on the ground at the plant centre.</summary>
    /// <remarks>Pure: same kind → same mesh. Side effects: Build allocates a Mesh (the caller owns it).</remarks>
    internal static class CropMeshes
    {
        private sealed class Builder
        {
            public readonly List<Vector3> V = new List<Vector3>();
            public readonly List<Vector3> N = new List<Vector3>();
            public readonly List<Color> C = new List<Color>();
            public readonly List<int> T = new List<int>();

            // Axis-aligned box turned by yaw (degrees) about +Y, bottom face at c.y − h.y.
            public void Box(Vector3 c, Vector3 h, float yaw, Color col)
            {
                Quaternion q = Quaternion.Euler(0f, yaw, 0f);
                for (int face = 0; face < 6; face++)
                {
                    int axis = face >> 1;
                    float sign = (face & 1) == 0 ? 1f : -1f;
                    Vector3 n = Vector3.zero;
                    n[axis] = sign;
                    Vector3 u = Vector3.zero, w = Vector3.zero;
                    u[(axis + 1) % 3] = 1f;
                    w[(axis + 2) % 3] = 1f;
                    int start = V.Count;
                    for (int k = 0; k < 4; k++)
                    {
                        float su = (k == 1 || k == 2) ? 1f : -1f;
                        float sw = k >= 2 ? 1f : -1f;
                        Vector3 p = Vector3.Scale(n + u * su + w * sw, h);
                        V.Add(c + q * p);
                        N.Add(q * n);
                        C.Add(col);
                    }

                    // u × w = +axis, so the quad runs counter-clockwise seen from +axis: Unity (left-handed, clockwise
                    // front faces) sees that as clockwise from outside on the +axis face; the −axis face needs it reversed.
                    if (sign > 0f)
                    {
                        T.Add(start); T.Add(start + 1); T.Add(start + 2);
                        T.Add(start); T.Add(start + 2); T.Add(start + 3);
                    }
                    else
                    {
                        T.Add(start); T.Add(start + 2); T.Add(start + 1);
                        T.Add(start); T.Add(start + 3); T.Add(start + 2);
                    }
                }
            }

            public Mesh Finish(string name)
            {
                var mesh = new Mesh { name = name };
                mesh.SetVertices(V);
                mesh.SetNormals(N);
                mesh.SetColors(C);
                mesh.SetTriangles(T, 0);
                mesh.RecalculateBounds();
                return mesh;
            }
        }

        private static Color Hex(int rgb) => new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, 1f);

        // Deterministic jitter in [−1, 1).
        private static float J(int i, int salt) =>
            ((uint)((i * 73856093) ^ (salt * 19349663)) * 2654435761u >> 8) / (float)(1 << 23) - 1f;

        /// <summary>The mesh of one plant of <paramref name="kind"/>.</summary>
        /// <remarks>
        /// Pre: kind defined. Post: one submesh in vertex colour; a grassland patch fills about a 4 × 4 m cell, an orchard
        /// tree stands CropFields.HeightM tall. Side effects: allocates a Mesh.
        /// </remarks>
        public static Mesh Build(CropKind kind)
        {
            var b = new Builder();
            float h = CropFields.HeightM(kind);
            switch (kind)
            {
                case CropKind.Rice: Stalks(b, 36, h, 0.03f, Hex(0x7fbf4a), Hex(0xc8c060), 0.12f); break;
                case CropKind.Wheat: Stalks(b, 36, h, 0.03f, Hex(0xc9a640), Hex(0xe8c860), 0.16f); break;
                case CropKind.SugarCane: Stalks(b, 12, h, 0.07f, Hex(0x6f9a3a), Hex(0x4f8a2a), 0.3f); break;
                case CropKind.Maize: Maize(b, h); break;
                case CropKind.Tobacco: Tobacco(b, h); break;
                case CropKind.Tea: Bushes(b, h); break;
                case CropKind.Grape: Trellis(b, h); break;
                default: Tree(b, kind, h); break;
            }

            return b.Finish("Crop_" + kind);
        }

        private static void Stalks(Builder b, int n, float h, float thick, Color stem, Color top, float topM)
        {
            int side = (int)math.round(math.sqrt(n));
            float step = CropFields.PlantSpacingM / side;
            for (int i = 0; i < side * side; i++)
            {
                float x = -0.5f * CropFields.PlantSpacingM + step * (i % side + 0.5f) + 0.3f * step * J(i, 1);
                float z = -0.5f * CropFields.PlantSpacingM + step * (i / side + 0.5f) + 0.3f * step * J(i, 2);
                float hi = h * (0.85f + 0.15f * J(i, 3));
                b.Box(new Vector3(x, 0.5f * hi, z), new Vector3(thick, 0.5f * hi, thick), 45f * J(i, 4), stem);
                b.Box(new Vector3(x, hi - 0.5f * topM, z), new Vector3(thick * 2f, 0.5f * topM, thick * 2f), 45f * J(i, 5), top);
            }
        }

        private static void Maize(Builder b, float h)
        {
            Stalks(b, 9, h, 0.05f, Hex(0x5f9a3a), Hex(0xd8c070), 0.25f);
            for (int i = 0; i < 9; i++)
            {
                float step = CropFields.PlantSpacingM / 3f;
                float x = -0.5f * CropFields.PlantSpacingM + step * (i % 3 + 0.5f) + 0.3f * step * J(i, 1);
                float z = -0.5f * CropFields.PlantSpacingM + step * (i / 3 + 0.5f) + 0.3f * step * J(i, 2);
                b.Box(new Vector3(x + 0.1f, 0.55f * h, z), new Vector3(0.06f, 0.16f, 0.06f), 0f, Hex(0xf0c838));
                b.Box(new Vector3(x, 0.4f * h, z), new Vector3(0.45f, 0.02f, 0.08f), 60f * J(i, 6), Hex(0x4f8a2a));
            }
        }

        private static void Tobacco(Builder b, float h)
        {
            for (int i = 0; i < 6; i++)
            {
                float x = -1.2f + 1.2f * (i % 3) + 0.2f * J(i, 1);
                float z = i < 3 ? -0.9f : 0.9f;
                b.Box(new Vector3(x, 0.5f * h, z), new Vector3(0.05f, 0.5f * h, 0.05f), 0f, Hex(0x5f8a3a));
                for (int k = 0; k < 3; k++)
                {
                    float y = h * (0.3f + 0.22f * k);
                    b.Box(new Vector3(x, y, z), new Vector3(0.5f - 0.1f * k, 0.02f, 0.22f), 60f * k + 30f * J(i, k), Hex(0x6faa48));
                }

                b.Box(new Vector3(x, h, z), new Vector3(0.08f, 0.06f, 0.08f), 0f, Hex(0xe8a0b8));
            }
        }

        private static void Bushes(Builder b, float h)
        {
            for (int i = 0; i < 2; i++)
            {
                float z = i == 0 ? -0.9f : 0.9f;
                b.Box(new Vector3(0f, 0.45f * h, z), new Vector3(1.8f, 0.45f * h, 0.55f), 0f, Hex(0x2f6a30));
                b.Box(new Vector3(0f, 0.92f * h, z), new Vector3(1.7f, 0.08f * h, 0.45f), 0f, Hex(0x4f9a40));
            }
        }

        private static void Trellis(Builder b, float h)
        {
            Color post = Hex(0x7a5a3a), vine = Hex(0x4f8a34), grape = Hex(0x5a2a6a);
            b.Box(new Vector3(-1.6f, 0.5f * h, 0f), new Vector3(0.05f, 0.5f * h, 0.05f), 0f, post);
            b.Box(new Vector3(1.6f, 0.5f * h, 0f), new Vector3(0.05f, 0.5f * h, 0.05f), 0f, post);
            b.Box(new Vector3(0f, 0.6f * h, 0f), new Vector3(1.9f, 0.32f * h, 0.25f), 0f, vine);
            b.Box(new Vector3(0f, h * 0.95f, 0f), new Vector3(1.8f, 0.03f, 0.03f), 0f, post);
            for (int i = 0; i < 7; i++)
            {
                b.Box(new Vector3(-1.5f + 0.5f * i, 0.32f * h, 0.27f * (i % 2 == 0 ? 1f : -1f)),
                    new Vector3(0.09f, 0.14f, 0.09f), 0f, grape);
            }
        }

        private static void Tree(Builder b, CropKind kind, float h)
        {
            Color trunk = Hex(0x6a4a30);
            Color leaf = kind switch
            {
                CropKind.Olive => Hex(0x8a9a68),
                CropKind.Camphor => Hex(0x3a7a38),
                CropKind.Coffee => Hex(0x2f6a32),
                CropKind.Cacao => Hex(0x4a7a2a),
                _ => Hex(0x4f9a3a),
            };
            Color fruit = kind switch
            {
                CropKind.Apple => Hex(0xd83a30),
                CropKind.Olive => Hex(0x3a4a28),
                CropKind.Coffee => Hex(0xb02a2a),
                CropKind.Cacao => Hex(0xd8902a),
                _ => leaf,
            };
            float trunkH = kind == CropKind.Coffee ? 0.3f * h : 0.4f * h;
            float crown = kind == CropKind.Camphor ? 2.2f : kind == CropKind.Coffee ? 0.9f : 1.5f;
            b.Box(new Vector3(0f, 0.5f * trunkH, 0f), new Vector3(0.18f, 0.5f * trunkH, 0.18f), 0f, trunk);
            float canopyH = h - trunkH;
            b.Box(new Vector3(0f, trunkH + 0.45f * canopyH, 0f), new Vector3(crown, 0.45f * canopyH, crown), 0f, leaf);
            b.Box(new Vector3(0f, trunkH + 0.75f * canopyH, 0f), new Vector3(0.75f * crown, 0.25f * canopyH, 0.75f * crown), 45f, leaf);
            if (fruit == leaf) return;
            for (int i = 0; i < 10; i++)
            {
                float a = i * 2.4f;
                float r = crown * 1.02f;
                // Cacao pods hang on the trunk; the other fruits stud the canopy.
                Vector3 at = kind == CropKind.Cacao
                    ? new Vector3(0.22f * math.cos(a), trunkH * (0.3f + 0.07f * i), 0.22f * math.sin(a))
                    : new Vector3(r * math.cos(a), trunkH + canopyH * (0.2f + 0.06f * i), r * math.sin(a));
                b.Box(at, Vector3.one * (kind == CropKind.Cacao ? 0.12f : 0.09f), 0f, fruit);
            }
        }
    }
}
