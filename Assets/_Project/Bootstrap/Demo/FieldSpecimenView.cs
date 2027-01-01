using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;


namespace Cosmimera.Bootstrap.Demo
{
    internal sealed class FieldSpecimenView : MonoBehaviour
    {
        // PA-23-01: Clash Royale / Supercell miniature sculpture lighting palette (warm sun top + cool indigo contact shadow).
        private static readonly Color WarmSunTopTint = new Color(1.10f, 1.05f, 0.92f, 1f);
        private static readonly Color CoolIndigoContactTint = new Color(0.58f, 0.61f, 0.80f, 1f);
        private static readonly Color CoolSkyUndersideTint = new Color(0.68f, 0.70f, 0.88f, 1f);
        private static readonly Color PlinthTopColor = new Color(0.96f, 0.92f, 0.84f, 1f);
        private static readonly Color PlinthBevelColor = new Color(0.84f, 0.82f, 0.86f, 1f);
        private static readonly Color PlinthBaseShadowColor = new Color(0.52f, 0.54f, 0.72f, 1f);


        private IReadOnlyList<FieldSpecimen> _items;
        private GameObject[] _roots;
        private readonly Dictionary<int, GameObject> _tracks = new Dictionary<int, GameObject>();
        private readonly List<Mesh> _meshes = new List<Mesh>();
        private readonly List<(Transform root, Transform part, Vector3 axis, float speed, bool wing, int phase)> _motion
            = new List<(Transform, Transform, Vector3, float, bool, int)>();
        private readonly List<BoxCollider> _movingSolidColliders = new List<BoxCollider>();
        private Material _material;
        private Material[] _objectMaterials;
        private Mesh _plinthMesh;
        private bool _initialized;


        // kit null (or without the form's delivery) keeps the procedural FieldMeshes body.
        internal void Configure(IReadOnlyList<FieldSpecimen> items, Shader shader, ObjectKitTable kit = null,
            IAssetMeshProvider assetOverrides = null, string regionHint = null, string eraHint = null)
        {
            _items = items;
            _material = PlanetLook.SceneryMaterial(shader, Color.white, Color.white, 0, 0, 0, 0);
            if (_material != null) _material.enableInstancing = true;
            _roots = new GameObject[items.Count];
            for (int i = 0; i < items.Count; i++)
            {
                var item = items[i];
                var root = new GameObject(item.Form.ToString());
                root.transform.SetParent(transform, false);
                _roots[i] = root;
                if (item.Form >= FieldForm.Wagon && item.Form <= FieldForm.Balloon && assetOverrides != null)
                {
                    GameObject modRoot = null;
                    GameObject modLod1 = null;
                    if (VehicleModularKit.TryAssembleVehicle(
                        assetOverrides,
                        item.Form.ToString(),
                        VehicleSourceAxis.PlusXForwardYUp,
                        regionHint,
                        eraHint,
                        math.saturate(item.Damage * 0.001f),
                        0.5f,
                        new VehicleLiverySpec(Color.white, Color.clear),
                        root.transform,
                        out modRoot,
                        out modLod1))
                    {
                        if (modLod1 != null)
                        {
                            if (Application.isPlaying) Destroy(modLod1);
                            else DestroyImmediate(modLod1);
                        }

                        Collider[] cols = modRoot.GetComponentsInChildren<Collider>(true);
                        for (int c = 0; c < cols.Length; c++)
                        {
                            if (Application.isPlaying) Destroy(cols[c]);
                            else DestroyImmediate(cols[c]);
                        }

                        Bounds modBounds = ComputeLocalBounds(root.transform, modRoot);
                        if (item.Drafted)
                        {
                            var beast = new GameObject("DraftBeast");
                            beast.transform.SetParent(root.transform, false);
                            Mesh beastMesh = new FieldMeshes(item).BuildDraftBeast();
                            ApplyMiniatureSculptureGrading(beastMesh, true, DeterministicHash((uint)item.Style, (uint)item.Form) ^ 0x9E37u);
                            Draw(beast, beastMesh);
                            modBounds.Encapsulate(beastMesh.bounds.min);
                            modBounds.Encapsulate(beastMesh.bounds.max);
                        }
                        if (item.Form == FieldForm.MineCart) Track(i, item);
                        root.transform.localScale = Vector3.one * item.Scale;
                        if (item.Solid)
                        {
                            var collider = root.AddComponent<BoxCollider>();
                            collider.center = modBounds.center;
                            collider.size = modBounds.size;
                            if (item.Form >= FieldForm.Wagon && item.Form <= FieldForm.SteamCar)
                            {
                                _movingSolidColliders.Add(collider);
                            }
                        }
                        continue;
                    }
                }
                if (kit != null && TryKit(root, item, kit, shader)) continue;
                bool airborne = item.Form == FieldForm.Balloon || item.Form == FieldForm.Heron;
                uint sculptureHash = DeterministicHash((uint)item.Style, (uint)item.Form);
                var builder = new FieldMeshes(item);
                Mesh body = builder.Build(true);
                ApplyMiniatureSculptureGrading(body, !airborne, sculptureHash);
                Draw(root, body);
                Bounds bounds = body.bounds;
                if (item.Solid && item.Form <= FieldForm.Hoist)
                {
                    AttachChamferedPlinth(root, bounds);
                }
                if (item.Form == FieldForm.WindPump)
                {
                    Mesh rotor = new FieldMeshes(item).BuildMovingPart();
                    ApplyMiniatureSculptureGrading(rotor, false, sculptureHash ^ 0x51A3u);
                    Attach(root, root.transform, rotor, builder.RotorPivot, Vector3.forward, 65f, false, item.Style, ref bounds);
                }
                if (item.Form == FieldForm.Heron)
                    for (int side = -1; side <= 1; side += 2)
                    {
                        Mesh wingMesh = new FieldMeshes(item).BuildMovingPart(side);
                        ApplyMiniatureSculptureGrading(wingMesh, false, sculptureHash ^ (uint)(side + 3));
                        Attach(root, root.transform, wingMesh, new Vector3(side * 0.16f, 0.43f, 0),
                            Vector3.forward, side * 25f, true, item.Style, ref bounds);
                    }
                if (item.Form == FieldForm.Wagon || item.Form == FieldForm.MineCart || item.Form == FieldForm.SteamCar)
                {
                    Mesh wheel = new FieldMeshes(item).BuildMovingPart();
                    ApplyMiniatureSculptureGrading(wheel, true, sculptureHash ^ 0x7C21u);
                    for (int side = -1; side <= 1; side += 2)
                        for (int axle = -1; axle <= 1; axle += 2)
                            Attach(root, root.transform, wheel, new Vector3(side * 0.6496f, 0.35f, axle * 0.73f), Vector3.right, 340f / item.Scale,
                                false, item.Style, ref bounds);
                }
                if (item.Form == FieldForm.MineCart) Track(i, item);
                root.transform.localScale = Vector3.one * item.Scale;
                if (item.Solid)
                {
                    var collider = root.AddComponent<BoxCollider>();
                    collider.center = bounds.center;
                    collider.size = bounds.size;
                    if (item.Form >= FieldForm.Wagon && item.Form <= FieldForm.SteamCar)
                    {
                        _movingSolidColliders.Add(collider);
                    }
                }
            }
            Sync(0);
        }


        /// <summary>The everyday-object function a field vehicle or machine is drawn with; false for animals.</summary>
        /// <remarks>REQ: everyday-objects.md#交通工具併入. Pre: none. Post: pure. Side effects: none.</remarks>
        internal static bool KitFunctionOf(FieldForm form, out ObjectFunction function)
        {
            function = form switch
            {
                FieldForm.WindPump => ObjectFunction.WindPump,
                FieldForm.Hoist => ObjectFunction.Crane,
                FieldForm.Wagon => ObjectFunction.Cart,
                FieldForm.Sled => ObjectFunction.Sled,
                FieldForm.MineCart => ObjectFunction.Minecart,
                FieldForm.SteamCar => ObjectFunction.SteamCar,
                FieldForm.Skiff => ObjectFunction.Boat,
                FieldForm.Balloon => ObjectFunction.Airship,
                _ => default,
            };
            return form < FieldForm.Hare;
        }


        /// <summary>The kit look of a field vehicle or machine: the road's culture and mix, its own wear and damage.</summary>
        /// <remarks>
        /// REQ: everyday-objects.md#交通工具併入 — age and damage come from ObjectLookSpec, seeded by the specimen's own
        /// draws so every client samples the same look. Pre: KitFunctionOf(item.Form). Post: deterministic. Side effects: none.
        /// </remarks>
        internal static ObjectLookSpec KitLookOf(FieldSpecimen item)
        {
            KitFunctionOf(item.Form, out ObjectFunction function);
            ulong seed = ((ulong)(uint)item.Style << 32) ^ ((ulong)(uint)item.Duty << 12) ^ (ulong)(uint)item.Age ^ ((ulong)item.Form << 52);
            return ObjectLooks.Sample(function, item.Region, item.Era, item.Mix, seed);
        }


        // Static on purpose (Q-A27): the kit fuses wheels and rotors into their slots, so nothing turns. The draft beast is
        // still P3-17's own mesh, at the specimen's scale.
        private bool TryKit(GameObject root, FieldSpecimen item, ObjectKitTable kit, Shader shader)
        {
            if (!KitFunctionOf(item.Form, out _)) return false;
            if (!ObjectMeshes.TryBuild(KitLookOf(item), kit, out Mesh mesh)) return false;
            bool airborne = item.Form == FieldForm.Balloon;
            uint sculptureHash = DeterministicHash((uint)item.Style, (uint)item.Form);
            ApplyMiniatureSculptureGrading(mesh, !airborne, sculptureHash);
            if (Application.isPlaying && mesh.isReadable)
            {
                mesh.UploadMeshData(true);
            }
            _meshes.Add(mesh);
            if (_objectMaterials == null)
            {
                _objectMaterials = ObjectMeshes.CreateMaterials(shader);
                for (int m = 0; m < _objectMaterials.Length; m++)
                {
                    if (_objectMaterials[m] != null) _objectMaterials[m].enableInstancing = true;
                }
            }
            var body = new GameObject("Kit");
            body.transform.SetParent(root.transform, false);
            // Vehicles travel along the kit's +X (root +Z is Facing); machines face the kit's −Z, turned toward the road.
            Quaternion turn = item.Form <= FieldForm.Hoist ? Quaternion.Euler(0f, 180f, 0f) : Quaternion.Euler(0f, -90f, 0f);
            body.transform.localRotation = turn;
            body.AddComponent<MeshFilter>().sharedMesh = mesh;
            var kitRenderer = body.AddComponent<MeshRenderer>();
            kitRenderer.sharedMaterials = _objectMaterials;
            kitRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            Bounds bounds = Rotated(mesh.bounds, turn);
            if (item.Solid && item.Form <= FieldForm.Hoist)
            {
                AttachChamferedPlinth(root, bounds);
            }
            if (item.Drafted)
            {
                var beast = new GameObject("DraftBeast");
                beast.transform.SetParent(root.transform, false);
                beast.transform.localScale = Vector3.one * item.Scale;
                Mesh beastMesh = new FieldMeshes(item).BuildDraftBeast();
                ApplyMiniatureSculptureGrading(beastMesh, true, sculptureHash ^ 0x9E37u);
                Draw(beast, beastMesh);
                bounds.Encapsulate(beastMesh.bounds.min * item.Scale);
                bounds.Encapsulate(beastMesh.bounds.max * item.Scale);
            }


            if (item.Form == FieldForm.MineCart) Track(System.Array.IndexOf(_roots, root), item);
            if (item.Solid)
            {
                var collider = root.AddComponent<BoxCollider>();
                collider.center = bounds.center;
                collider.size = bounds.size;
                if (item.Form >= FieldForm.Wagon && item.Form <= FieldForm.SteamCar)
                {
                    _movingSolidColliders.Add(collider);
                }
            }


            return true;
        }


        // PA-23-01: Deterministic Clash Royale miniature sculpture vertex grading (warm sun top-light + cool indigo contact shadow + bevel catchlight).
        private static void ApplyMiniatureSculptureGrading(Mesh mesh, bool grounded, uint seedHash)
        {
            if (mesh == null || !mesh.isReadable) return;
            int count = mesh.vertexCount;
            if (count == 0) return;


            Vector3[] verts = mesh.vertices;
            Vector3[] norms = mesh.normals;
            if (norms == null || norms.Length != count)
            {
                mesh.RecalculateNormals();
                norms = mesh.normals;
            }


            Color[] colors = mesh.colors;
            bool hadColors = colors != null && colors.Length == count;
            if (!hadColors)
            {
                colors = new Color[count];
                for (int i = 0; i < count; i++) colors[i] = Color.white;
            }


            Bounds b = mesh.bounds;
            float minY = b.min.y;
            float invH = 1f / math.max(b.size.y, 1e-4f);
            // Subtle deterministic warmth micro-variation (±2.5%) per specimen without breaking Pcg32 determinism.
            float warmthShift = ((seedHash & 0xFFu) / 255f - 0.5f) * 0.05f;
            Color shadowTint = grounded ? CoolIndigoContactTint : CoolSkyUndersideTint;


            for (int i = 0; i < count; i++)
            {
                Color c = colors[i];
                float alpha = c.a;
                float h = math.saturate((verts[i].y - minY) * invH);
                float ny = norms[i].y;


                // Warm sunlit crown & top-facing sculpted planes.
                float topFace = math.smoothstep(0.25f, 0.90f, ny);
                float crownLift = topFace * (0.42f + 0.58f * h);


                // Crisp 1-step bevel catchlight on oblique chamfer facets.
                float absNy = math.abs(ny);
                float bevelCatch = (absNy > 0.22f && absNy < 0.76f && ny > 0f) ? 0.05f : 0f;


                // Cool indigo contact shadow at base and downward-facing crevices.
                float baseContact = grounded ? (1f - math.smoothstep(0.0f, 0.28f, h)) : (1f - math.smoothstep(0.0f, 0.22f, h)) * 0.45f;
                float underFace = math.smoothstep(-0.08f, -0.78f, ny);
                float shadowWeight = math.saturate(baseContact * 0.65f + underFace * 0.48f);


                Color graded = c;
                if (crownLift > 0.001f)
                {
                    Color sunMul = new Color(
                        WarmSunTopTint.r + warmthShift,
                        WarmSunTopTint.g + warmthShift * 0.5f,
                        WarmSunTopTint.b - warmthShift * 0.5f,
                        1f);
                    graded.r = math.lerp(graded.r, graded.r * sunMul.r, crownLift * 0.72f);
                    graded.g = math.lerp(graded.g, graded.g * sunMul.g, crownLift * 0.72f);
                    graded.b = math.lerp(graded.b, graded.b * sunMul.b, crownLift * 0.72f);
                }


                if (bevelCatch > 0f)
                {
                    graded.r += bevelCatch * 0.95f;
                    graded.g += bevelCatch * 0.90f;
                    graded.b += bevelCatch * 0.78f;
                }


                if (shadowWeight > 0.001f)
                {
                    graded.r = math.lerp(graded.r, graded.r * shadowTint.r, shadowWeight * 0.78f);
                    graded.g = math.lerp(graded.g, graded.g * shadowTint.g, shadowWeight * 0.78f);
                    graded.b = math.lerp(graded.b, graded.b * shadowTint.b, shadowWeight * 0.78f);
                }


                graded.r = math.saturate(graded.r);
                graded.g = math.saturate(graded.g);
                graded.b = math.saturate(graded.b);
                graded.a = alpha;
                colors[i] = graded;
            }


            mesh.SetColors(colors);
        }


        // PA-23-01: Shared cached 1-step chamfered octagonal miniature plinth/crown rim (strictly within specimen footprint).
        private void AttachChamferedPlinth(GameObject root, Bounds bounds)
        {
            float rx = math.max(bounds.extents.x * 0.94f, 0.14f);
            float rz = math.max(bounds.extents.z * 0.94f, 0.14f);
            Mesh plinthMesh = GetOrCreatePlinthMesh();
            var plinth = new GameObject("MiniaturePlinth");
            plinth.transform.SetParent(root.transform, false);
            plinth.transform.localPosition = new Vector3(bounds.center.x, bounds.min.y - 0.015f, bounds.center.z);
            plinth.transform.localScale = new Vector3(rx, 0.10f, rz);
            var mr = Draw(plinth, plinthMesh);
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.lightProbeUsage = LightProbeUsage.Off;
            mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }


        private Mesh GetOrCreatePlinthMesh()
        {
            if (_plinthMesh != null) return _plinthMesh;


            const int sides = 8;
            // 3 flat-shaded bands around 8 sides: lower skirt (0..0.62), 1-step chamfer bevel (0.62..1.0), top crown ring.
            var verts = new List<Vector3>(sides * 12);
            var norms = new List<Vector3>(sides * 12);
            var cols = new List<Color>(sides * 12);
            var tris = new List<int>(sides * 18);


            const float rBottom = 1.00f;
            const float rMid = 0.96f;
            const float rTop = 0.80f;
            const float yMid = 0.62f;


            for (int i = 0; i < sides; i++)
            {
                float a0 = (i + 0.5f) * (2f * math.PI / sides);
                float a1 = (i + 1.5f) * (2f * math.PI / sides);
                float c0 = math.cos(a0), s0 = math.sin(a0);
                float c1 = math.cos(a1), s1 = math.sin(a1);


                Vector3 b0 = new Vector3(c0 * rBottom, 0f, s0 * rBottom);
                Vector3 b1 = new Vector3(c1 * rBottom, 0f, s1 * rBottom);
                Vector3 m0 = new Vector3(c0 * rMid, yMid, s0 * rMid);
                Vector3 m1 = new Vector3(c1 * rMid, yMid, s1 * rMid);
                Vector3 t0 = new Vector3(c0 * rTop, 1f, s0 * rTop);
                Vector3 t1 = new Vector3(c1 * rTop, 1f, s1 * rTop);


                AddQuad(verts, norms, cols, tris, b0, b1, m1, m0, PlinthBaseShadowColor, PlinthBevelColor);
                AddQuad(verts, norms, cols, tris, m0, m1, t1, t0, PlinthBevelColor, PlinthTopColor);


                // Top cap wedge
                int idx = verts.Count;
                verts.Add(new Vector3(0f, 1f, 0f));
                verts.Add(t0);
                verts.Add(t1);
                norms.Add(Vector3.up);
                norms.Add(Vector3.up);
                norms.Add(Vector3.up);
                cols.Add(PlinthTopColor);
                cols.Add(PlinthTopColor);
                cols.Add(PlinthTopColor);
                tris.Add(idx);
                tris.Add(idx + 2);
                tris.Add(idx + 1);
            }


            var mesh = new Mesh { name = "FieldSpecimen_ChamferedPlinth" };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetColors(cols);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            if (Application.isPlaying)
            {
                mesh.UploadMeshData(true);
            }


            _plinthMesh = mesh;
            _meshes.Add(mesh);
            return mesh;
        }


        private static void AddQuad(List<Vector3> verts, List<Vector3> norms, List<Color> cols, List<int> tris,
            Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Color bottomCol, Color topCol)
        {
            Vector3 n = Vector3.Cross(p3 - p0, p1 - p0).normalized;
            int idx = verts.Count;
            verts.Add(p0);
            verts.Add(p1);
            verts.Add(p2);
            verts.Add(p3);
            norms.Add(n);
            norms.Add(n);
            norms.Add(n);
            norms.Add(n);
            cols.Add(bottomCol);
            cols.Add(bottomCol);
            cols.Add(topCol);
            cols.Add(topCol);
            tris.Add(idx);
            tris.Add(idx + 2);
            tris.Add(idx + 1);
            tris.Add(idx);
            tris.Add(idx + 3);
            tris.Add(idx + 2);
        }


        private static uint DeterministicHash(uint a, uint b)
        {
            uint h = a * 0x9E3779B1u ^ (b + 0x85EBCA77u);
            h ^= h >> 15;
            h *= 0x2C1B3C6Du;
            h ^= h >> 12;
            return h;
        }


        private static Bounds Rotated(Bounds b, Quaternion q)
        {
            var result = new Bounds(q * b.center, Vector3.zero);
            for (int k = 0; k < 8; k++)
            {
                Vector3 corner = b.center + Vector3.Scale(b.extents, new Vector3((k & 1) == 0 ? -1 : 1, (k & 2) == 0 ? -1 : 1, (k & 4) == 0 ? -1 : 1));
                result.Encapsulate(q * corner);
            }


            return result;
        }


        private MeshRenderer Draw(GameObject root, Mesh mesh)
        {
            if (Application.isPlaying && mesh != null && mesh.isReadable)
            {
                mesh.UploadMeshData(true);
            }
            if (mesh != null && !_meshes.Contains(mesh)) _meshes.Add(mesh);
            root.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = root.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _material;
            mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return mr;
        }


        private void Attach(GameObject root, Transform owner, Mesh mesh, Vector3 pivot, Vector3 axis, float speed, bool wing, int phase, ref Bounds bounds)
        {
            var part = new GameObject(wing ? "Wing" : "Rotor");
            part.transform.SetParent(root.transform, false);
            part.transform.localPosition = pivot;
            Draw(part, mesh);
            _motion.Add((owner, part.transform, axis, speed, wing, phase));
            bounds.Encapsulate(pivot + mesh.bounds.min);
            bounds.Encapsulate(pivot + mesh.bounds.max);
        }


        // Rails are scenery, not part of the destructible cart: they outlive it and never block (spec: carts block, track does not).
        private void Track(int index, FieldSpecimen item)
        {
            Mesh mesh = new FieldMeshes(item).BuildTrack(out float3 origin);
            var track = new GameObject("Track");
            track.transform.SetParent(transform, false);
            track.transform.SetPositionAndRotation((Vector3)origin, Quaternion.identity);
            var tr = Draw(track, mesh);
            // PA-08-04: Ground-flush minecart rails skip shadow-caster pass.
            tr.shadowCastingMode = ShadowCastingMode.Off;
            _tracks[index] = track;
        }


        internal GameObject Root(int index) => _roots[index];
        internal GameObject TrackOf(int index) => _tracks.TryGetValue(index, out var track) ? track : null;


        /// <summary>
        /// Slides <paramref name="bodyTransform"/> laterally along the planet tangent plane if a moving solid vehicle
        /// overlaps <paramref name="bodyCollider"/> (P3-17: vehicles never trap the player or creatures).
        /// </summary>
        /// <remarks>
        /// Pre: bodyTransform and bodyCollider non-null; called after Sync.
        /// Post: returns true iff at least one vehicle overlap was resolved; body is moved only along the local sphere tangent.
        /// Side effects: may adjust bodyTransform.position and its Rigidbody position (if present).
        /// </remarks>
        internal bool ResolveBodyOverlap(Transform bodyTransform, Collider bodyCollider)
        {
            if (bodyTransform == null || bodyCollider == null || _movingSolidColliders.Count == 0)
            {
                return false;
            }

            bool moved = false;
            Vector3 bodyPos = bodyTransform.position;
            Quaternion bodyRot = bodyTransform.rotation;
            for (int i = 0; i < _movingSolidColliders.Count; i++)
            {
                BoxCollider col = _movingSolidColliders[i];
                if (col == null || !col.enabled || !col.gameObject.activeInHierarchy)
                {
                    continue;
                }

                Transform ct = col.transform;
                if ((ct.position - bodyPos).sqrMagnitude > 144f)
                {
                    continue;
                }

                if (Physics.ComputePenetration(bodyCollider, bodyPos, bodyRot,
                    col, ct.position, ct.rotation, out Vector3 sepDir, out float sepDist) && sepDist > 0.001f)
                {
                    Vector3 up = bodyPos.sqrMagnitude > 1e-6f ? bodyPos.normalized : ct.up;
                    Vector3 tangent = sepDir - Vector3.Dot(sepDir, up) * up;
                    if (tangent.sqrMagnitude < 1e-4f)
                    {
                        tangent = Vector3.Cross(up, ct.forward);
                    }

                    if (tangent.sqrMagnitude > 1e-6f)
                    {
                        bodyPos += tangent.normalized * (sepDist + 0.06f);
                        moved = true;
                    }
                }
            }

            if (moved)
            {
                bodyTransform.position = bodyPos;
                Rigidbody rb = bodyTransform.GetComponent<Rigidbody>();
                if (rb != null && !rb.isKinematic)
                {
                    rb.position = bodyPos;
                }
            }

            return moved;
        }


        internal void Sync(long nowMs) => Sync(nowMs, float3.zero, float.PositiveInfinity);


        internal void Sync(long nowMs, float3 focus, float motionCullM)
        {
            bool cullMotion = float.IsFinite(motionCullM);
            float motionCullSq = motionCullM * motionCullM;
            var focusV = new Vector3(focus.x, focus.y, focus.z);
            foreach (var m in _motion)
            {
                if (!m.part) continue;
                if (cullMotion && (m.root.position - focusV).sqrMagnitude > motionCullSq) continue;
                float angle = m.wing ? m.speed * math.sin((nowMs % 1000) * (2f * math.PI / 1000f) + m.phase) :
                    (float)((nowMs * 0.001 * m.speed + m.phase) % 360.0);
                m.part.localRotation = Quaternion.AngleAxis(angle, m.axis);
            }
            for (int i = 0; i < _items.Count; i++)
            {
                if (!_roots[i]) continue;
                var item = _items[i];
                if (_initialized && item.Form <= FieldForm.Hoist) continue;
                float phase = (nowMs % 4000) * (math.PI / 2000f) + item.Style;
                float bob = item.Form == FieldForm.Hare ? 0.12f * math.abs(math.sin(phase * 3)) :
                    item.Form == FieldForm.Heron || item.Form == FieldForm.Balloon ? 0.08f * math.sin(phase) : 0f;
                Quaternion rot = Quaternion.LookRotation(item.Facing, item.Direction);
                // PA-08-04: Subtle organic anime pitch/roll motion on hopping wildlife and buoyant balloons.
                if (item.Form == FieldForm.Hare)
                {
                    rot *= Quaternion.Euler(-7f * math.sin(phase * 6f), 0f, 0f);
                }
                else if (item.Form == FieldForm.Heron || item.Form == FieldForm.Balloon)
                {
                    rot *= Quaternion.Euler(3.5f * math.cos(phase), 0f, 4.5f * math.sin(phase * 0.5f));
                }
                _roots[i].transform.SetPositionAndRotation((Vector3)(item.Position + item.Direction * bob), rot);
            }
            _initialized = true;
        }


        private static Bounds ComputeLocalBounds(Transform root, GameObject child)
        {
            bool hasBounds = false;
            Bounds combined = default;
            if (child != null)
            {
                Renderer[] renderers = child.GetComponentsInChildren<Renderer>(true);
                for (int r = 0; r < renderers.Length; r++)
                {
                    Renderer rend = renderers[r];
                    Bounds b = rend.bounds;
                    Vector3 c = b.center;
                    Vector3 e = b.extents;
                    for (int sx = -1; sx <= 1; sx += 2)
                    for (int sy = -1; sy <= 1; sy += 2)
                    for (int sz = -1; sz <= 1; sz += 2)
                    {
                        Vector3 localPt = root.InverseTransformPoint(c + new Vector3(e.x * sx, e.y * sy, e.z * sz));
                        if (!hasBounds)
                        {
                            combined = new Bounds(localPt, Vector3.zero);
                            hasBounds = true;
                        }
                        else
                        {
                            combined.Encapsulate(localPt);
                        }
                    }
                }
            }
            return hasBounds ? combined : new Bounds(new Vector3(0f, 0.8f, 0f), new Vector3(1.6f, 1.6f, 2.8f));
        }

        private void OnDestroy()
        {
            if (_meshes != null) foreach (var mesh in _meshes) if (mesh) Destroy(mesh);
            if (_material) Destroy(_material);
            if (_objectMaterials != null) foreach (var m in _objectMaterials) if (m) Destroy(m);
        }
    }
}