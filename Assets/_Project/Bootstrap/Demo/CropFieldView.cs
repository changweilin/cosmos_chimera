using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Cosmimera.Planet;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;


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
        private readonly Dictionary<(CropKind, int), Mesh> _meshes = new Dictionary<(CropKind, int), Mesh>();
        private Material[] _materials;
        private readonly ModularScenery _modular = new();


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
            Shader sceneryShader, IAssetMeshProvider assetOverrides = null)
        {
            Contract.Requires(config.IsValid, "config must be valid");
            Contract.Requires(fields != null && groundAltitude != null && sceneryShader != null,
                "fields, groundAltitude and sceneryShader are required");
            Contract.Requires(_materials == null, "Configure must be called once");
            _materials = ObjectMeshes.CreateMaterials(sceneryShader);
            // PA-20: Enable GPU instancing on shared crop materials with zero extra shader passes or VRAM.
            for (int m = 0; m < _materials.Length; m++)
            {
                if (_materials[m] != null) _materials[m].enableInstancing = true;
            }


            Material[] bodyMaterials = { _materials[ObjectMeshes.BodySubmesh] };
            var points = new List<float3>();
            for (int f = 0; f < fields.Count; f++)
            {
                RunCropField field = fields[f];
                var fieldRoot = new GameObject("CropField_" + f + "_" + field.Kind);
                fieldRoot.transform.SetParent(transform, false);
                _fields.Add(fieldRoot);
                _fieldCenters.Add(config.ToWorld(field.Direction, groundAltitude(field.Direction)));
                AssetOverrideEntry ov = default;
                bool hasOverride = assetOverrides != null &&
                    assetOverrides.TryResolve(AssetDomain.Crops, CropOverrideKey(field.Kind),
                        AssetOverrideTable.AnyHint, AssetOverrideTable.AnyHint, 0, out ov) &&
                    ov.prefab != null;
                // Fields never advance growth stages. Keep the multi-stage prefab for interactive crops.
                Transform mature = hasOverride ? ov.prefab.transform.Find("Stage_Mature") : null;
                Transform distantStage = hasOverride && assetOverrides.TryResolve(AssetDomain.Crops,
                    CropOverrideKey(field.Kind), AssetOverrideTable.AnyHint, AssetOverrideTable.AnyHint, 1, out var far)
                    && far.prefab != null ? far.prefab.transform.Find("Stage_Mature") : null;
                bool singleStage = mature != null && distantStage != null && ov.prefab.transform.childCount == 4
                    && ov.prefab.transform.localScale.Equals(Vector3.one) && mature.localPosition.Equals(Vector3.zero)
                    && mature.localRotation.Equals(Quaternion.identity) && mature.localScale.Equals(Vector3.one)
                    && ov.prefab.transform.Find("Stage_Seed") && ov.prefab.transform.Find("Stage_Growing")
                    && ov.prefab.transform.Find("Stage_Harvest");
                float cropHeight = CropFields.HeightM(field.Kind);
                bool orchard = field.Form == CropForm.Orchard;
                int variantCount = CropMeshes.VariantCount(field.Kind);
                points.Clear();
                CropFields.Plants(field, config.Radius, points);
                for (int i = 0; i < points.Count; i++)
                {
                    float3 d = points[i];
                    var root = new GameObject("Plant_" + i);
                    root.transform.SetParent(fieldRoot.transform, false);
                    float3 world = config.ToWorld(d, groundAltitude(d) - SinkM);
                    float3 facing = math.normalize(field.Facing - d * math.dot(field.Facing, d));
                    uint h = Hash((uint)(f * 131 + i));
                    bool rowCrop = field.Kind == CropKind.Tea || field.Kind == CropKind.Grape;
                    float yaw = orchard || !rowCrop
                        ? (h % 360u)
                        : ((h & 1u) == 0 ? 0f : 180f) + ((((h >> 8) & 0xFFu) / 255f) - 0.5f) * 14f;
                    root.transform.SetPositionAndRotation((Vector3)world,
                        Quaternion.LookRotation((Vector3)facing, (Vector3)d) * Quaternion.Euler(0f, yaw, 0f));

                    float sy = 0.88f + (((h >> 12) & 0xFFu) / 255f) * 0.26f;
                    float sw = 0.86f + (((h >> 20) & 0xFFu) / 255f) * 0.28f;
                    float tiltX = ((((h >> 4) & 0xFFu) / 255f) - 0.5f) * 8f;
                    float tiltZ = ((((h >> 16) & 0xFFu) / 255f) - 0.5f) * 8f;

                    if (hasOverride)
                    {
                        GameObject cropGo;
                        if (singleStage)
                        {
                            cropGo = Instantiate(mature.gameObject, root.transform, false);
                            cropGo.name = "ModularCrop_" + CropOverrideKey(field.Kind);
                        }
                        else
                        {
                            FloraRocksModularKit.TryAssembleCrop(assetOverrides, CropOverrideKey(field.Kind), "Stage_Mature",
                                AssetOverrideTable.AnyHint, AssetOverrideTable.AnyHint, false, 0f,
                                new FloraRocksTintPalette(Color.white, Color.white, Color.white, Color.black),
                                root.transform, out cropGo);
                        }
                        if (cropGo != null)
                        {
                            float scale = ov.naturalHeightM > 0.001f ? (cropHeight * sy) / ov.naturalHeightM : 1f;
                            float maxR = CropFields.PlantSpacingM * 0.42f;
                            if (ov.naturalRadiusM > 0.001f && scale > maxR / ov.naturalRadiusM)
                            {
                                scale = maxR / ov.naturalRadiusM;
                            }

                            cropGo.transform.localScale *= scale;
                            cropGo.transform.localPosition = new Vector3(0f, -ov.naturalMinY * scale, 0f);
                            cropGo.transform.localRotation = Quaternion.Euler(tiltX, 0f, tiltZ);
                            if (distantStage != null)
                            {
                                var distant = Instantiate(distantStage.gameObject, root.transform, false);
                                _modular.Bind(cropGo, distant, sceneryShader, cropLod1NoShadows: !orchard);
                            }
                            else
                            {
                                _modular.BindLegacy(cropGo, null, sceneryShader, Color.white,
                                    new Color(0.95f, 0.90f, 0.72f), orchard ? 0.03f : 0.048f, 0.15f, 0f, 0f, 0,
                                    castShadows: orchard);
                            }
                        }
                        else
                        {
                            GameObject inst = AssetOverrideTable.InstantiateVisual(ov, root.transform, "Mesh", cropHeight * sy,
                                CropFields.PlantSpacingM * 0.42f, "Stage_Mature");
                            inst.transform.localRotation = Quaternion.Euler(tiltX, 0f, tiltZ);
                        }
                    }
                    else
                    {
                        int variant = (int)(h % (uint)variantCount);
                        var body = new GameObject("Mesh");
                        body.transform.SetParent(root.transform, false);
                        body.transform.localRotation = Quaternion.Euler(tiltX, 0f, tiltZ);
                        body.transform.localScale = new Vector3(sw, sy, sw);
                        body.AddComponent<MeshFilter>().sharedMesh = MeshFor(field.Kind, variant);
                        MeshRenderer renderer = body.AddComponent<MeshRenderer>();
                        renderer.sharedMaterials = bodyMaterials;
                        // PA-20: Strip probe & motion-vector overhead on repeated static crop renderers.
                        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                        renderer.lightProbeUsage = LightProbeUsage.Off;
                        renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
                        if (!orchard) renderer.shadowCastingMode = ShadowCastingMode.Off;
                    }
                    if (orchard)
                    {
                        var trunk = root.AddComponent<CapsuleCollider>();
                        trunk.radius = 0.5f;
                        trunk.height = cropHeight;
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


        private static string CropOverrideKey(CropKind kind) => kind switch
        {
            CropKind.Rice => "crop_golden_rice",
            CropKind.Wheat => "crop_star_wheat",
            CropKind.SugarCane => "crop_astral_bean",
            CropKind.Maize => "crop_sun_melon",
            CropKind.Tobacco => "crop_ember_pepper",
            CropKind.Tea => "crop_gale_tea",
            CropKind.Cacao => "crop_umbra_shroom",
            CropKind.Coffee => "crop_basalt_tuber",
            CropKind.Camphor => "crop_crystal_lotus",
            CropKind.Grape => "crop_frost_berry",
            CropKind.Apple => "crop_volt_citrus",
            CropKind.Olive => "crop_lunar_radish",
            _ => string.Empty,
        };

        private Mesh MeshFor(CropKind kind, int variant)
        {
            var key = (kind, variant);
            if (_meshes.TryGetValue(key, out Mesh mesh) && mesh != null) return mesh;
            mesh = CropMeshes.Build(kind, variant);
            _meshes[key] = mesh;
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
            _modular.Release();
            foreach (Mesh m in _meshes.Values)
            {
                if (m != null) Destroy(m);
            }
            _meshes.Clear();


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
            private const int MaxRingSides = 8;


            public readonly List<Vector3> V = new List<Vector3>();
            public readonly List<Vector3> N = new List<Vector3>();
            public readonly List<Color> C = new List<Color>();
            public readonly List<int> T = new List<int>();


            private readonly Vector3[] _ring0 = new Vector3[MaxRingSides];
            private readonly Vector3[] _ring1 = new Vector3[MaxRingSides];
            private readonly Vector3[] _ring2 = new Vector3[MaxRingSides];
            private readonly Vector3[] _ring3 = new Vector3[MaxRingSides];


            // PA-03 (P1) + PA-20: Zero-cost per-vertex cel shading with warm bevel highlight & cool bottom contact AO.
            private static Color ShadeVertex(Color col, Vector3 wp, Vector3 wn, float bevelWarm)
            {
                float rootAo = 1f - (1f - math.smoothstep(0.0f, 0.24f, wp.y)) * 0.18f;
                float top = math.smoothstep(0.35f, 0.95f, wn.y);
                float under = math.smoothstep(-0.35f, -0.95f, wn.y);
                float bevel = bevelWarm * math.smoothstep(0.15f, 0.85f, wn.y);
                float k = rootAo * (1f + top * 0.08f + bevel * 0.07f - under * 0.16f);
                float cool = math.saturate((1f - rootAo) * 3f + under * 1.15f);
                float warm = top + bevel * 1.1f;
                return new Color(
                    math.min(col.r * k * (1f - cool * 0.045f + warm * 0.038f), 1.25f),
                    math.min(col.g * k * (1f - cool * 0.015f + warm * 0.022f), 1.25f),
                    math.min(col.b * k * (1f + cool * 0.055f - warm * 0.032f), 1.25f),
                    col.a);
            }


            private void AddQuad(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 outwardHint, Color col, float bevelWarm)
            {
                Vector3 cross = Vector3.Cross(p1 - p0, p2 - p0);
                if (cross.sqrMagnitude < 1e-10f) cross = Vector3.Cross(p2 - p0, p3 - p0);
                bool flip = Vector3.Dot(cross, outwardHint) < 0f;
                Vector3 wn = (flip ? -cross : cross).normalized;
                int start = V.Count;
                V.Add(p0); N.Add(wn); C.Add(ShadeVertex(col, p0, wn, bevelWarm));
                V.Add(p1); N.Add(wn); C.Add(ShadeVertex(col, p1, wn, bevelWarm));
                V.Add(p2); N.Add(wn); C.Add(ShadeVertex(col, p2, wn, bevelWarm));
                V.Add(p3); N.Add(wn); C.Add(ShadeVertex(col, p3, wn, bevelWarm));
                if (!flip)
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


            private void AddCap(Vector3[] ring, int count, Vector3 outwardNormal, Color col, float bevelWarm)
            {
                if (count < 3) return;
                int start = V.Count;
                for (int i = 0; i < count; i++)
                {
                    Vector3 wp = ring[i];
                    V.Add(wp);
                    N.Add(outwardNormal);
                    C.Add(ShadeVertex(col, wp, outwardNormal, bevelWarm));
                }


                bool flip = Vector3.Dot(Vector3.Cross(ring[1] - ring[0], ring[2] - ring[0]), outwardNormal) < 0f;
                for (int i = 1; i < count - 1; i++)
                {
                    if (!flip)
                    {
                        T.Add(start); T.Add(start + i); T.Add(start + i + 1);
                    }
                    else
                    {
                        T.Add(start); T.Add(start + i + 1); T.Add(start + i);
                    }
                }
            }


            private void AddRingStrip(Vector3[] upper, Vector3[] lower, int count, Vector3 center, Color col, float bevelWarm)
            {
                for (int i = 0; i < count; i++)
                {
                    int next = (i + 1) % count;
                    Vector3 mid = 0.25f * (upper[i] + upper[next] + lower[next] + lower[i]);
                    AddQuad(upper[i], upper[next], lower[next], lower[i], mid - center, col, bevelWarm);
                }
            }


            private static void FillRectRing(Vector3[] dst, Vector3 c, Quaternion q, float rx, float ry, float rz)
            {
                dst[0] = c + q * new Vector3(-rx, ry, -rz);
                dst[1] = c + q * new Vector3(-rx, ry, rz);
                dst[2] = c + q * new Vector3(rx, ry, rz);
                dst[3] = c + q * new Vector3(rx, ry, -rz);
            }


            private static void FillPolyRing(Vector3[] dst, int sides, Vector3 c, Quaternion q, float rx, float ry, float rz)
            {
                float step = (2f * math.PI) / sides;
                float phase = 0.5f * step;
                for (int i = 0; i < sides; i++)
                {
                    float a = phase + i * step;
                    dst[i] = c + q * new Vector3(math.cos(a) * rx, ry, math.sin(a) * rz);
                }
            }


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
                        Vector3 wp = c + q * p;
                        Vector3 wn = q * n;
                        V.Add(wp);
                        N.Add(wn);
                        C.Add(ShadeVertex(col, wp, wn, 0f));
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


            // PA-20: 1st-order chamfered box (beveled top & bottom crowns) for sculpted hedges, leaves & beams.
            public void BevelBox(Vector3 c, Vector3 h, float yaw, Color col, float bevel = 0.26f)
            {
                float b = math.clamp(bevel, 0.08f, 0.45f);
                float by = h.y * b;
                float insetX = math.min(h.x * 0.35f, by * 0.9f);
                float insetZ = math.min(h.z * 0.35f, by * 0.9f);
                Quaternion q = Quaternion.Euler(0f, yaw, 0f);


                FillRectRing(_ring0, c, q, h.x - insetX, h.y, h.z - insetZ);
                FillRectRing(_ring1, c, q, h.x, h.y - by, h.z);
                FillRectRing(_ring2, c, q, h.x, -h.y + by, h.z);
                FillRectRing(_ring3, c, q, h.x - insetX, -h.y, h.z - insetZ);


                AddCap(_ring0, 4, Vector3.up, col, 0f);
                AddRingStrip(_ring0, _ring1, 4, c, col, 1f);
                AddRingStrip(_ring1, _ring2, 4, c, col, 0f);
                AddRingStrip(_ring2, _ring3, 4, c, col, 0f);
                AddCap(_ring3, 4, Vector3.down, col, 0f);
            }


            // PA-20: 1st-order chamfered polygonal crown/pod (3-ring chunky canopy when bevel < 0.45, 2-ring plump pod otherwise).
            public void BevelCrown(Vector3 c, Vector3 h, float yaw, Color col, int sides = 8, float bevel = 0.30f)
            {
                int n = math.clamp(sides, 4, MaxRingSides);
                float b = math.clamp(bevel, 0.10f, 0.50f);
                float capScale = 1f - b * 0.85f;
                Quaternion q = Quaternion.Euler(0f, yaw, 0f);


                if (b < 0.45f)
                {
                    float midY = h.y * (1f - 2f * b);
                    FillPolyRing(_ring0, n, c, q, h.x * capScale, h.y, h.z * capScale);
                    FillPolyRing(_ring1, n, c, q, h.x, midY, h.z);
                    FillPolyRing(_ring2, n, c, q, h.x, -midY, h.z);
                    FillPolyRing(_ring3, n, c, q, h.x * capScale, -h.y, h.z * capScale);


                    AddCap(_ring0, n, Vector3.up, col, 0f);
                    AddRingStrip(_ring0, _ring1, n, c, col, 1f);
                    AddRingStrip(_ring1, _ring2, n, c, col, 0f);
                    AddRingStrip(_ring2, _ring3, n, c, col, 0f);
                    AddCap(_ring3, n, Vector3.down, col, 0f);
                }
                else
                {
                    FillPolyRing(_ring0, n, c, q, h.x * capScale, h.y, h.z * capScale);
                    FillPolyRing(_ring1, n, c, q, h.x, 0f, h.z);
                    FillPolyRing(_ring2, n, c, q, h.x * capScale, -h.y, h.z * capScale);


                    AddCap(_ring0, n, Vector3.up, col, 0f);
                    AddRingStrip(_ring0, _ring1, n, c, col, 1f);
                    AddRingStrip(_ring1, _ring2, n, c, col, 0f);
                    AddCap(_ring2, n, Vector3.down, col, 0f);
                }
            }


            // PA-20: Tapered polygonal trunk/stem/post grounded at baseCenter.y and rising to baseCenter.y + height.
            public void TaperedTrunk(Vector3 baseCenter, float height, float baseRadius, float topRadius, float yaw, Color col,
                int sides = 6, bool capTop = true)
            {
                int n = math.clamp(sides, 4, MaxRingSides);
                Quaternion q = Quaternion.Euler(0f, yaw, 0f);
                Vector3 center = new Vector3(baseCenter.x, baseCenter.y + 0.5f * height, baseCenter.z);


                FillPolyRing(_ring0, n, baseCenter, q, topRadius, height, topRadius);
                FillPolyRing(_ring1, n, baseCenter, q, baseRadius, 0f, baseRadius);


                float bevelWarm = topRadius < baseRadius ? 0.35f : 0f;
                AddRingStrip(_ring0, _ring1, n, center, col, bevelWarm);
                if (capTop) AddCap(_ring0, n, Vector3.up, col, 0f);
            }

            // Tapered polygonal branch oriented from start to end.
            public void AngledBranch(Vector3 start, Vector3 end, float r0, float r1, Color col, int sides = 5)
            {
                Vector3 axis = end - start;
                float len = axis.magnitude;
                if (len < 1e-4f) return;
                int n = math.clamp(sides, 4, MaxRingSides);
                Vector3 dir = axis / len;
                Quaternion q = Quaternion.FromToRotation(Vector3.up, dir);
                Vector3 center = 0.5f * (start + end);

                FillPolyRing(_ring0, n, start, q, r1, len, r1);
                FillPolyRing(_ring1, n, start, q, r0, 0f, r0);

                AddRingStrip(_ring0, _ring1, n, center, col, 0.25f);
                AddCap(_ring0, n, dir, col, 0f);
            }


            // Double-sided tapered lanceolate leaf blade with cambered mid-shoulders and outward-blended canopy normals.
            public void LeafBlade(Vector3 root, float yawRad, float length, float pitchRad, float widthRatio, float rollRad,
                Color col, Vector3 canopyCenter)
            {
                if (length < 1e-4f) return;
                float cp = math.cos(pitchRad);
                Vector3 dir = new Vector3(math.cos(yawRad) * cp, math.sin(pitchRad), math.sin(yawRad) * cp);
                Vector3 side = new Vector3(-math.sin(yawRad), 0f, math.cos(yawRad));
                if (math.abs(rollRad) > 1e-4f)
                {
                    side = Quaternion.AngleAxis(rollRad * (180f / math.PI), dir) * side;
                }

                Vector3 faceN = Vector3.Cross(side, dir).normalized;
                float halfW = length * widthRatio * 0.5f;
                float camber = length * 0.14f;
                Vector3 midA = root + dir * (length * 0.34f) + faceN * camber;
                Vector3 midB = root + dir * (length * 0.68f) + faceN * (camber * 0.65f);
                Vector3 tip = root + dir * length - new Vector3(0f, length * 0.06f, 0f);

                Vector3 lA = midA - side * halfW;
                Vector3 rA = midA + side * halfW;
                Vector3 lB = midB - side * (halfW * 0.68f);
                Vector3 rB = midB + side * (halfW * 0.68f);

                Vector3 center = 0.5f * (root + tip);
                Vector3 canopyDir = center - canopyCenter;
                canopyDir = canopyDir.sqrMagnitude > 1e-6f ? canopyDir.normalized : Vector3.up;

                Color cRoot = new Color(col.r * 0.80f, col.g * 0.84f, math.min(1f, col.b * 0.90f), col.a);
                Color cMid = col;
                Color cTip = new Color(math.min(1f, col.r * 1.12f + 0.03f), math.min(1f, col.g * 1.10f + 0.02f), math.min(1f, col.b * 0.96f), col.a);

                for (int face = 0; face < 2; face++)
                {
                    Vector3 rawN = face == 0 ? faceN : -faceN;
                    Vector3 wn = Vector3.Lerp(rawN, canopyDir, 0.58f).normalized;
                    bool flip = Vector3.Dot(Vector3.Cross(lA - root, rA - root), rawN) < 0f;
                    int s = V.Count;
                    V.Add(root); N.Add(wn); C.Add(ShadeVertex(cRoot, root, wn, 0f));
                    V.Add(lA); N.Add(wn); C.Add(ShadeVertex(cMid, lA, wn, 0.25f));
                    V.Add(rA); N.Add(wn); C.Add(ShadeVertex(cMid, rA, wn, 0.25f));
                    V.Add(lB); N.Add(wn); C.Add(ShadeVertex(cMid, lB, wn, 0.45f));
                    V.Add(rB); N.Add(wn); C.Add(ShadeVertex(cMid, rB, wn, 0.45f));
                    V.Add(tip); N.Add(wn); C.Add(ShadeVertex(cTip, tip, wn, 0.65f));
                    if (!flip)
                    {
                        T.Add(s); T.Add(s + 1); T.Add(s + 2);
                        T.Add(s + 1); T.Add(s + 3); T.Add(s + 2);
                        T.Add(s + 2); T.Add(s + 3); T.Add(s + 4);
                        T.Add(s + 3); T.Add(s + 5); T.Add(s + 4);
                    }
                    else
                    {
                        T.Add(s); T.Add(s + 2); T.Add(s + 1);
                        T.Add(s + 1); T.Add(s + 2); T.Add(s + 3);
                        T.Add(s + 2); T.Add(s + 4); T.Add(s + 3);
                        T.Add(s + 3); T.Add(s + 4); T.Add(s + 5);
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
                if (Application.isPlaying) mesh.UploadMeshData(true);
                return mesh;
            }
        }


        private static Color Hex(int rgb) => new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, 1f);


        // Deterministic jitter in [−1, 1).
        private static float J(int i, int salt) =>
            ((uint)((i * 73856093) ^ (salt * 19349663)) * 2654435761u >> 8) / (float)(1 << 23) - 1f;


        private static float S(ref Pcg32 rng) => rng.NextFloat() * 2f - 1f;

        /// <summary>Number of distinct deterministic variants built for <paramref name="kind"/>.</summary>
        public static int VariantCount(CropKind kind) => kind switch
        {
            CropKind.Apple or CropKind.Olive or CropKind.Coffee or CropKind.Cacao or CropKind.Camphor
                or CropKind.Tea or CropKind.Grape => 6,
            _ => 4,
        };

        /// <summary>The mesh of variant <paramref name="variant"/> of <paramref name="kind"/>.</summary>
        /// <remarks>
        /// Pre: kind defined. Post: one submesh in vertex colour; a grassland patch fills about a 4 × 4 m cell, an orchard
        /// tree stands CropFields.HeightM tall. Side effects: allocates a Mesh.
        /// </remarks>
        public static Mesh Build(CropKind kind, int variant = 0)
        {
            var b = new Builder();
            var rng = new Pcg32(0xC209F1EDul ^ ((ulong)kind << 32), (ulong)variant);
            float h = CropFields.HeightM(kind) * (0.90f + rng.NextFloat() * 0.22f);
            switch (kind)
            {
                case CropKind.Rice: Stalks(b, 36, h, 0.03f, Hex(0x7fbf4a), Hex(0xc8c060), 0.12f, ref rng); break;
                case CropKind.Wheat: Stalks(b, 36, h, 0.03f, Hex(0xc9a640), Hex(0xe8c860), 0.16f, ref rng); break;
                case CropKind.SugarCane: Stalks(b, 12, h, 0.07f, Hex(0x6f9a3a), Hex(0x4f8a2a), 0.3f, ref rng); break;
                case CropKind.Maize: Maize(b, h, ref rng); break;
                case CropKind.Tobacco: Tobacco(b, h, ref rng); break;
                case CropKind.Tea: Bushes(b, h, ref rng); break;
                case CropKind.Grape: Trellis(b, h, ref rng); break;
                default: Tree(b, kind, h, ref rng); break;
            }


            return b.Finish("Crop_" + kind + "_" + variant);
        }


        private static void Stalks(Builder b, int n, float h, float thick, Color stem, Color top, float topM, ref Pcg32 rng)
        {
            int side = (int)math.round(math.sqrt(n));
            float step = CropFields.PlantSpacingM / side;
            for (int i = 0; i < side * side; i++)
            {
                float x = -0.5f * CropFields.PlantSpacingM + step * (i % side + 0.5f) + 0.42f * step * S(ref rng);
                float z = -0.5f * CropFields.PlantSpacingM + step * (i / side + 0.5f) + 0.42f * step * S(ref rng);
                float hi = h * (0.78f + rng.NextFloat() * 0.32f);
                b.TaperedTrunk(new Vector3(x, 0f, z), hi, thick * 1.18f, thick * 0.72f, 360f * rng.NextFloat(), stem, sides: 4);
                b.BevelCrown(new Vector3(x, hi - 0.5f * topM, z), new Vector3(thick * 2.1f, 0.5f * topM, thick * 2.1f),
                    360f * rng.NextFloat(), top, sides: 4, bevel: 0.48f);
            }
        }


        private static void Maize(Builder b, float h, ref Pcg32 rng)
        {
            Stalks(b, 9, h, 0.05f, Hex(0x5f9a3a), Hex(0xd8c070), 0.25f, ref rng);
            for (int i = 0; i < 9; i++)
            {
                float step = CropFields.PlantSpacingM / 3f;
                float x = -0.5f * CropFields.PlantSpacingM + step * (i % 3 + 0.5f) + 0.38f * step * S(ref rng);
                float z = -0.5f * CropFields.PlantSpacingM + step * (i / 3 + 0.5f) + 0.38f * step * S(ref rng);
                b.BevelCrown(new Vector3(x + 0.1f, (0.48f + rng.NextFloat() * 0.18f) * h, z), new Vector3(0.065f, 0.16f, 0.065f), 0f, Hex(0xf0c838),
                    sides: 5, bevel: 0.48f);
                b.BevelBox(new Vector3(x, (0.34f + rng.NextFloat() * 0.16f) * h, z), new Vector3(0.45f, 0.025f, 0.08f), 180f * rng.NextFloat(), Hex(0x4f8a2a),
                    bevel: 0.32f);
            }
        }


        private static void Tobacco(Builder b, float h, ref Pcg32 rng)
        {
            for (int i = 0; i < 6; i++)
            {
                float x = -1.2f + 1.2f * (i % 3) + 0.28f * S(ref rng);
                float z = (i < 3 ? -0.9f : 0.9f) + 0.18f * S(ref rng);
                float hi = h * (0.85f + rng.NextFloat() * 0.26f);
                b.TaperedTrunk(new Vector3(x, 0f, z), hi, 0.062f, 0.038f, 0f, Hex(0x5f8a3a), sides: 4);
                for (int k = 0; k < 3; k++)
                {
                    float y = hi * (0.28f + 0.22f * k);
                    b.BevelBox(new Vector3(x, y, z), new Vector3(0.5f - 0.1f * k, 0.025f, 0.22f),
                        60f * k + 45f * S(ref rng), Hex(0x6faa48), bevel: 0.30f);
                }


                b.BevelCrown(new Vector3(x, hi, z), new Vector3(0.085f, 0.06f, 0.085f), 0f, Hex(0xe8a0b8),
                    sides: 5, bevel: 0.48f);
            }
        }


        private static void Bushes(Builder b, float h, ref Pcg32 rng)
        {
            Color stem = Hex(0x523c28);
            Color leafDeep = Hex(0x285b2c);
            Color leafMid = Hex(0x3f8436);
            Color leafSun = Hex(0x63ad4a);
            for (int i = 0; i < 2; i++)
            {
                float z = (i == 0 ? -0.9f : 0.9f) + 0.10f * S(ref rng);
                Vector3 center = new Vector3(0f, 0.45f * h, z);
                int stemCount = 4 + (int)rng.NextUInt(3);
                for (int s = 0; s < stemCount; s++)
                {
                    float x = math.lerp(-1.45f, 1.45f, s / math.max(1f, stemCount - 1f)) + 0.12f * S(ref rng);
                    b.AngledBranch(new Vector3(x, 0f, z), new Vector3(x + 0.12f * S(ref rng), h * (0.58f + rng.NextFloat() * 0.20f), z + 0.10f * S(ref rng)),
                        0.05f, 0.025f, stem, sides: 4);
                }

                int leafCount = 48 + (int)rng.NextUInt(18);
                for (int k = 0; k < leafCount; k++)
                {
                    float x = -1.65f + 3.3f * (k / math.max(1f, leafCount - 1f)) + 0.18f * S(ref rng);
                    float u = rng.NextFloat();
                    float y = h * (0.16f + 0.76f * u);
                    float dz = 0.40f * S(ref rng);
                    float yaw = math.atan2(dz, 0.15f * S(ref rng)) + S(ref rng) * 1.4f;
                    float pitch = 0.08f + 0.58f * u + 0.30f * S(ref rng);
                    float len = 0.28f + 0.18f * rng.NextFloat();
                    Color col = u > 0.68f ? leafSun : u < 0.34f ? leafDeep : leafMid;
                    b.LeafBlade(new Vector3(x, y, z + dz), yaw, len, pitch, 0.56f, 0.60f * S(ref rng), col, center);
                }
            }
        }


        private static void Trellis(Builder b, float h, ref Pcg32 rng)
        {
            Color post = Hex(0x7a5a3a), vineDeep = Hex(0x3a6f28), vineMid = Hex(0x529238), vineSun = Hex(0x6eae48), grape = Hex(0x5a2a6a);
            b.TaperedTrunk(new Vector3(-1.6f, 0f, 0f), h, 0.062f, 0.045f, 0f, post, sides: 4);
            b.TaperedTrunk(new Vector3(1.6f, 0f, 0f), h, 0.062f, 0.045f, 0f, post, sides: 4);
            b.BevelBox(new Vector3(0f, h * 0.95f, 0f), new Vector3(1.8f, 0.03f, 0.03f), 0f, post, bevel: 0.22f);
            b.BevelBox(new Vector3(0f, h * 0.56f, 0f), new Vector3(1.75f, 0.025f, 0.025f), 0f, post, bevel: 0.22f);
            float phase = rng.NextFloat() * 6.28f;
            for (int w = 0; w < 2; w++)
            {
                float wy = w == 0 ? h * 0.56f : h * 0.92f;
                Vector3 prev = new Vector3(-1.6f, wy - 0.05f, 0f);
                for (int s = 1; s <= 6; s++)
                {
                    float x = math.lerp(-1.6f, 1.6f, s / 6f);
                    Vector3 next = new Vector3(x, wy + 0.06f * math.sin(s * 1.4f + w + phase), 0.05f * math.cos(s * 1.7f + phase));
                    b.AngledBranch(prev, next, 0.032f, 0.024f, post, sides: 4);
                    prev = next;
                }
            }

            Vector3 canopyCenter = new Vector3(0f, h * 0.68f, 0f);
            int leafCount = 42 + (int)rng.NextUInt(16);
            for (int k = 0; k < leafCount; k++)
            {
                float x = -1.72f + 3.44f * (k / math.max(1f, leafCount - 1f)) + 0.16f * S(ref rng);
                float u = rng.NextFloat();
                float y = h * (0.40f + 0.54f * u);
                float sideZ = (k & 1) == 0 ? 1f : -1f;
                float z = sideZ * (0.04f + 0.18f * rng.NextFloat());
                float yaw = (sideZ > 0f ? 0.5f * math.PI : -0.5f * math.PI) + 0.95f * S(ref rng);
                float pitch = -0.35f + 0.68f * u + 0.25f * S(ref rng);
                Color col = u > 0.68f ? vineSun : u < 0.30f ? vineDeep : vineMid;
                b.LeafBlade(new Vector3(x, y, z), yaw, 0.26f + 0.14f * rng.NextFloat(), pitch, 0.62f,
                    0.55f * S(ref rng), col, canopyCenter);
            }

            int bunches = 5 + (int)rng.NextUInt(5);
            for (int i = 0; i < bunches; i++)
            {
                float gx = math.lerp(-1.5f, 1.5f, rng.NextFloat());
                b.BevelCrown(new Vector3(gx, (0.28f + rng.NextFloat() * 0.10f) * h, 0.26f * (i % 2 == 0 ? 1f : -1f)),
                    new Vector3(0.095f, 0.14f, 0.095f), 0f, grape, sides: 6, bevel: 0.48f);
            }
        }


        private static void Tree(Builder b, CropKind kind, float h, ref Pcg32 rng)
        {
            Color trunk = Hex(0x6a4a30);
            Color trunkDark = new Color(trunk.r * 0.80f, trunk.g * 0.78f, trunk.b * 0.76f, 1f);
            Color leaf = kind switch
            {
                CropKind.Olive => Hex(0x8a9a68),
                CropKind.Camphor => Hex(0x3a7a38),
                CropKind.Coffee => Hex(0x2f6a32),
                CropKind.Cacao => Hex(0x4a7a2a),
                _ => Hex(0x4f9a3a),
            };
            Color leafDeep = new Color(leaf.r * 0.72f, leaf.g * 0.78f, math.min(1f, leaf.b * 0.90f), 1f);
            Color leafSun = new Color(math.min(1f, leaf.r * 1.18f + 0.04f), math.min(1f, leaf.g * 1.15f + 0.04f), math.min(1f, leaf.b * 0.96f), 1f);
            Color fruit = kind switch
            {
                CropKind.Apple => Hex(0xd83a30),
                CropKind.Olive => Hex(0x3a4a28),
                CropKind.Coffee => Hex(0xb02a2a),
                CropKind.Cacao => Hex(0xd8902a),
                _ => leaf,
            };

            float trunkH = (kind == CropKind.Coffee ? 0.28f : 0.36f + rng.NextFloat() * 0.10f) * h;
            float crown = (kind == CropKind.Camphor ? 2.2f : kind == CropKind.Coffee ? 0.9f : 1.5f) * (0.86f + rng.NextFloat() * 0.28f);
            float canopyH = h - trunkH;
            Vector3 canopyCenter = new Vector3(0f, trunkH + canopyH * 0.50f, 0f);

            float leanX = 0.22f * S(ref rng);
            float leanZ = 0.22f * S(ref rng);
            b.TaperedTrunk(Vector3.zero, trunkH * 0.22f, 0.32f + rng.NextFloat() * 0.06f, 0.22f, rng.NextFloat() * 360f, trunkDark, sides: 7, capTop: false);
            b.AngledBranch(new Vector3(0f, trunkH * 0.16f, 0f), new Vector3(leanX, trunkH * 0.96f, leanZ), 0.22f, 0.12f, trunk, sides: 7);

            int boughs = 4 + (int)rng.NextUInt(4);
            var outerTips = new Vector3[boughs];
            var leafNodes = new List<(Vector3 pos, float radius, int tier)>(20);
            float turn = rng.NextFloat() * math.PI * 2f;
            for (int i = 0; i < boughs; i++)
            {
                float a = turn + i * (2f * math.PI / boughs) + 0.42f * S(ref rng);
                float baseY = trunkH * (0.62f + rng.NextFloat() * 0.30f);
                float reach = crown * (0.44f + rng.NextFloat() * 0.26f);
                float tipY = trunkH + canopyH * (0.28f + rng.NextFloat() * 0.28f);
                var start = new Vector3(leanX * 0.8f + math.cos(a) * 0.05f, baseY, leanZ * 0.8f + math.sin(a) * 0.05f);
                var tip = new Vector3(math.cos(a) * reach, tipY, math.sin(a) * reach);
                b.AngledBranch(start, tip, 0.095f, 0.046f, i % 2 == 0 ? trunk : trunkDark, sides: 5);
                outerTips[i] = tip;
                leafNodes.Add((tip, crown * 0.34f, 0));

                int twigs = 2 + (int)rng.NextUInt(2);
                for (int t = 0; t < twigs; t++)
                {
                    float ta = a + (t - (twigs - 1) * 0.5f) * 0.72f + 0.26f * S(ref rng);
                    float tFrac = 0.42f + 0.42f * (t / math.max(1f, twigs - 1f));
                    Vector3 tStart = Vector3.Lerp(start, tip, tFrac);
                    float tReach = crown * (0.24f + rng.NextFloat() * 0.16f);
                    Vector3 tEnd = tStart + new Vector3(math.cos(ta) * tReach, canopyH * (0.10f + rng.NextFloat() * 0.20f), math.sin(ta) * tReach);
                    b.AngledBranch(tStart, tEnd, 0.042f, 0.018f, trunkDark, sides: 4);
                    leafNodes.Add((tEnd, crown * 0.28f, t == twigs - 1 ? 1 : 0));
                }
            }

            int leaders = 2 + (int)rng.NextUInt(3);
            for (int i = 0; i < leaders; i++)
            {
                float a = turn + i * (2f * math.PI / leaders) + 0.55f + 0.35f * S(ref rng);
                float r = i == 0 ? crown * (0.06f + rng.NextFloat() * 0.12f) : crown * (0.20f + rng.NextFloat() * 0.16f);
                float y = trunkH + canopyH * (i == 0 ? 0.78f + rng.NextFloat() * 0.14f : 0.64f + rng.NextFloat() * 0.18f);
                Vector3 topTip = new Vector3(math.cos(a) * r, y, math.sin(a) * r);
                b.AngledBranch(new Vector3(leanX, trunkH * 0.86f, leanZ), topTip, 0.055f, 0.020f, trunk, sides: 4);
                leafNodes.Add((topTip, crown * (i == 0 ? 0.32f : 0.27f), 2));
            }

            for (int n = 0; n < leafNodes.Count; n++)
            {
                (Vector3 nodePos, float nodeR, int tier) = leafNodes[n];
                int blades = tier == 2 ? 14 : tier == 1 ? 10 : 11;
                float gapAngle = S(ref rng) * math.PI;
                for (int j = 0; j < blades; j++)
                {
                    float fy = 1f - 2f * ((j + 0.5f) / blades);
                    float a = gapAngle + j * 2.3999632f + 0.35f * S(ref rng);
                    float hr = math.sqrt(math.max(0f, 1f - fy * fy));
                    float reach = nodeR * (0.28f + 0.68f * rng.NextFloat());
                    Vector3 root = nodePos + new Vector3(math.cos(a) * hr * reach, fy * nodeR * 0.44f, math.sin(a) * hr * reach);
                    float pitch = fy * 0.50f - 0.12f + 0.32f * S(ref rng);
                    float length = crown * (0.26f + 0.16f * rng.NextFloat());
                    float roll = 0.80f * S(ref rng);
                    float heightT = math.saturate((root.y - trunkH) / math.max(0.1f, canopyH));
                    Color col = (tier == 2 || heightT > 0.68f) ? leafSun : (heightT < 0.34f || fy < -0.35f) ? leafDeep : leaf;
                    b.LeafBlade(root, a + 0.36f * S(ref rng), length, pitch, 0.54f, roll, col, canopyCenter);
                }
            }

            if (fruit == leaf) return;
            int fruits = 8 + (int)rng.NextUInt(5);
            for (int i = 0; i < fruits; i++)
            {
                Vector3 at;
                Vector3 fruitH;
                float a = i * 2.4f + rng.NextFloat() * 0.5f;
                if (kind == CropKind.Cacao)
                {
                    float t = 0.28f + 0.065f * i;
                    float trunkR = math.lerp(0.22f, 0.12f, math.saturate(t));
                    at = new Vector3(leanX * t + (trunkR + 0.045f) * math.cos(a), trunkH * t, leanZ * t + (trunkR + 0.045f) * math.sin(a));
                    fruitH = new Vector3(0.10f, 0.14f, 0.10f);
                }
                else
                {
                    Vector3 tip = outerTips[i % boughs];
                    float sideA = a + i * 0.9f;
                    at = tip + new Vector3(math.cos(sideA) * crown * 0.26f, canopyH * (0.04f + 0.12f * ((i / boughs) & 1)), math.sin(sideA) * crown * 0.26f);
                    fruitH = Vector3.one * 0.095f;
                }

                b.BevelCrown(at, fruitH, a * (180f / math.PI), fruit, sides: 5, bevel: 0.48f);
            }
        }
    }
}