using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;


namespace Cosmimera.Bootstrap.Demo
{
    // REQ: docs/design/settlement-structures.md#城牆 — walls block the character segment by segment and break the same
    // way. One mesh per walled settlement keeps a city's hundred segments to one draw; a broken segment's vertices are
    // folded onto their centre, so the rest of the ring stays as built.
    public sealed partial class SettlementView
    {
        private sealed class WallRing
        {
            public Mesh Mesh;
            public Vector3[] Vertices;
            public int First;
            public int[][] BySegment;
            public Mesh AccentMesh;
            public Vector3[] AccentVertices;
            public int[][] AccentBySegment;
        }


        // PA-23: Clash Royale heroic wall warm-crown / cool-indigo-base hierarchy & torch/banner accents.
        private static readonly Color CoolWallBaseAo = new Color(0.68f, 0.66f, 0.88f, 1f);
        private static readonly Color WarmWallCrown = new Color(1.09f, 1.04f, 0.92f, 1f);
        private static readonly Color CoolWallWeathering = new Color(0.24f, 0.22f, 0.38f, 1f);
        private static readonly Color HeroicTorchAmber = new Color(1f, 0.76f, 0.36f, 1f);
        private static readonly Color WarmCapLift = new Color(1f, 0.96f, 0.86f, 1f);


        private readonly List<GameObject> _wallSegments = new List<GameObject>();
        private readonly List<WallRing> _wallRings = new List<WallRing>();
        private int[] _wallRingOf = Array.Empty<int>();


        /// <summary>One collider root per RunLayout.Walls entry, in that order (null once broken).</summary>
        /// <remarks>Pre: none. Post: Count == layout.Walls.Count after Configure. Side effects: none.</remarks>
        public IReadOnlyList<GameObject> WallSegments => _wallSegments;


        private void BuildWalls(RunLayout layout)
        {
            IReadOnlyList<RunWall> walls = layout.Walls;
            _wallRingOf = new int[walls.Count];
            var gates = new List<RunGate>();
            for (int first = 0; first < walls.Count;)
            {
                int s = walls[first].Settlement;
                int end = first;
                while (end < walls.Count && walls[end].Settlement == s) end++;


                gates.Clear();
                foreach (RunGate gate in layout.Gates)
                {
                    if (gate.Settlement == s) gates.Add(gate);
                }


                RunSettlement settlement = layout.Settlements[s];
                ArchPlanetStyle settlementStyle = _settlementStyles[s];
                ArchEra era = ArchitectureMeshes.SettlementEra(settlementStyle, settlement.Kind);
                float3 origin = _config.ToWorld(settlement.Center, _groundAltitude(settlement.Center));
                Mesh mesh = ArchitectureMeshes.BuildWalls(_config, walls, first, end, gates, _groundAltitude, origin, settlementStyle.Era);
                _meshes.Add(mesh);
                var ring = new WallRing { Mesh = mesh, First = first, BySegment = SegmentVertices(mesh, end - first) };
                ring.Vertices = mesh.vertices;
                // PA-23: Bake warm-sunlit battlement/tower crowns and cool purple-indigo footing AO before MarkDynamic.
                ApplyWallMiniatureShading(mesh, ring, settlement.Center);
                // UV1 only carried the segment tags; the scenery shader would read it as wind and sway the stones.
                mesh.SetUVs(1, Array.Empty<Vector2>());
                mesh.MarkDynamic();
                int ringIndex = _wallRings.Count;
                _wallRings.Add(ring);


                var root = new GameObject("Walls_" + s + "_" + walls[first].Kind);
                root.transform.SetParent(transform, false);
                root.transform.position = (Vector3)origin;
                root.AddComponent<MeshFilter>().sharedMesh = mesh;
                Material[] materials = WallMaterialsFor(walls[first].Kind, era, s);
                MeshRenderer wallRenderer = root.AddComponent<MeshRenderer>();
                wallRenderer.sharedMaterials = materials;
                wallRenderer.shadowCastingMode = ShadowCastingMode.On;
                wallRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                wallRenderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;


                // PA-23: Batched heroic gatehouse pennants & warm watchtower torch sconces sharing existing materials.
                BuildWallAccents(walls, first, end, origin, s, ring, root.transform, materials);


                for (int i = first; i < end; i++)
                {
                    _wallRingOf[i] = ringIndex;
                    _wallSegments.Add(SegmentCollider(root.transform, walls[i], i, materials[ArchitectureMeshes.WallSubMesh]));
                }


                first = end;
            }
        }


        // PA-23: Warm-cold height/normal hierarchy for walls, towers, gates, and battlements (preserves weathering alpha).
        private static void ApplyWallMiniatureShading(Mesh mesh, WallRing ring, float3 upDir)
        {
            if (mesh == null || !mesh.isReadable) return;
            Vector3[] verts = ring.Vertices;
            Vector3[] norms = mesh.normals;
            if (verts == null || verts.Length == 0 || norms == null || norms.Length != verts.Length) return;


            Color[] cols = mesh.colors;
            if (cols == null || cols.Length != verts.Length)
            {
                cols = new Color[verts.Length];
                for (int i = 0; i < cols.Length; i++) cols[i] = Color.white;
            }


            var up = new Vector3(upDir.x, upDir.y, upDir.z).normalized;
            var shaded = new bool[verts.Length];


            // Shade per segment using each segment's local height along planet up so slopes keep crisp footing AO.
            for (int seg = 0; seg < ring.BySegment.Length; seg++)
            {
                int[] segVerts = ring.BySegment[seg];
                if (segVerts == null || segVerts.Length == 0) continue;


                float minH = float.MaxValue;
                float maxH = float.MinValue;
                for (int i = 0; i < segVerts.Length; i++)
                {
                    float h = Vector3.Dot(verts[segVerts[i]], up);
                    if (h < minH) minH = h;
                    if (h > maxH) maxH = h;
                }


                float invSpan = 1f / math.max(0.35f, maxH - minH);
                for (int i = 0; i < segVerts.Length; i++)
                {
                    int v = segVerts[i];
                    if (shaded[v]) continue;
                    shaded[v] = true;


                    float hNorm = math.saturate((Vector3.Dot(verts[v], up) - minH) * invSpan);
                    float nUp = Vector3.Dot(norms[v], up);
                    cols[v] = ShadeWallVertex(cols[v], hNorm, nUp);
                }
            }


            // Shade any shared gatehouse/tower vertices not tagged to a breakable segment.
            float ringMinH = float.MaxValue;
            float ringMaxH = float.MinValue;
            for (int v = 0; v < verts.Length; v++)
            {
                if (shaded[v]) continue;
                float h = Vector3.Dot(verts[v], up);
                if (h < ringMinH) ringMinH = h;
                if (h > ringMaxH) ringMaxH = h;
            }


            if (ringMaxH > ringMinH)
            {
                float invRingSpan = 1f / math.max(0.5f, ringMaxH - ringMinH);
                for (int v = 0; v < verts.Length; v++)
                {
                    if (shaded[v]) continue;
                    float hNorm = math.saturate((Vector3.Dot(verts[v], up) - ringMinH) * invRingSpan);
                    float nUp = Vector3.Dot(norms[v], up);
                    cols[v] = ShadeWallVertex(cols[v], hNorm, nUp);
                }
            }


            // Extra warm rim on battlement/tower caps (RoofSubMesh) and heroic torch warmth on GlowSubMesh.
            if (mesh.subMeshCount > ArchitectureMeshes.RoofSubMesh)
            {
                int[] capTris = mesh.GetTriangles(ArchitectureMeshes.RoofSubMesh);
                var touched = new bool[verts.Length];
                for (int i = 0; i < capTris.Length; i++)
                {
                    int v = capTris[i];
                    if (touched[v]) continue;
                    touched[v] = true;
                    Color c = cols[v];
                    cols[v] = new Color(
                        math.saturate(c.r * 1.05f),
                        math.saturate(c.g * 1.02f),
                        math.saturate(c.b * 0.96f),
                        c.a);
                }
            }


            if (mesh.subMeshCount > ArchitectureMeshes.GlowSubMesh)
            {
                int[] glowTris = mesh.GetTriangles(ArchitectureMeshes.GlowSubMesh);
                var touched = new bool[verts.Length];
                for (int i = 0; i < glowTris.Length; i++)
                {
                    int v = glowTris[i];
                    if (touched[v]) continue;
                    touched[v] = true;
                    Color c = cols[v];
                    cols[v] = new Color(
                        math.saturate(c.r * 1.10f),
                        math.saturate(c.g * 1.03f),
                        math.saturate(c.b * 0.90f),
                        c.a);
                }
            }


            mesh.colors = cols;
        }


        private static Color ShadeWallVertex(Color c, float hNorm, float nUp)
        {
            Color tint = Color.white;
            if (hNorm < 0.30f)
            {
                float footT = 1f - hNorm / 0.30f;
                tint = Color.Lerp(tint, CoolWallBaseAo, footT * 0.34f);
            }


            if (hNorm > 0.68f && nUp > 0.18f)
            {
                float crownT = math.saturate((hNorm - 0.68f) / 0.32f) * math.saturate((nUp - 0.18f) / 0.82f);
                tint = Color.Lerp(tint, WarmWallCrown, crownT * 0.24f);
            }
            else if (nUp < -0.15f)
            {
                float underT = math.saturate((-nUp - 0.15f) / 0.85f);
                tint = Color.Lerp(tint, CoolWallBaseAo, underT * 0.24f);
            }


            return new Color(
                math.saturate(c.r * tint.r),
                math.saturate(c.g * tint.g),
                math.saturate(c.b * tint.b),
                c.a);
        }


        // PA-23: Batched heraldic pennants & warm torch sconces at gate-flank piers and bastion corners (0 new materials).
        private void BuildWallAccents(IReadOnlyList<RunWall> walls, int first, int end, float3 origin, int settlementIndex,
            WallRing ring, Transform parent, Material[] materials)
        {
            int count = end - first;
            if (count <= 0) return;


            float joinEps = 0.35f / math.max(1f, _config.Radius);
            float joinEpsSq = joinEps * joinEps;


            var verts = new List<Vector3>(count * 24);
            var cols = new List<Color>(count * 24);
            var trimTris = new List<int>(count * 36);
            var glowTris = new List<int>(count * 18);
            var segLists = new List<int>[count];
            for (int k = 0; k < count; k++) segLists[k] = new List<int>();


            bool HasNeighbor(int selfIdx, float3 endPt)
            {
                for (int j = first; j < end; j++)
                {
                    if (j == selfIdx) continue;
                    RunWall other = walls[j];
                    if (math.distancesq(endPt, other.A) <= joinEpsSq || math.distancesq(endPt, other.B) <= joinEpsSq)
                    {
                        return true;
                    }
                }
                return false;
            }


            ulong settlementSeed = _seed ^ ((ulong)(settlementIndex + 1) * 0x9E3779B97F4A7C15ul);
            for (int k = 0; k < count; k++)
            {
                int wallIdx = first + k;
                RunWall w = walls[wallIdx];
                bool openA = !HasNeighbor(wallIdx, w.A);
                bool openB = !HasNeighbor(wallIdx, w.B);
                bool bastionCorner = !openA && (k & 3) == 0;
                if (!openA && !openB && !bastionCorner) continue;


                var rng = new Pcg32(settlementSeed, (ulong)(0x5700 + k));
                float3 along = math.normalize(w.B - w.A);


                if (openA)
                {
                    int vStart = verts.Count;
                    float3 dirA = w.A;
                    float3 crownA = _config.ToWorld(dirA, _groundAltitude(dirA) + w.HeightM) - origin;
                    float3 outwardA = math.normalize(math.cross(dirA, along));
                    EmitGatePennantAndTorch(verts, cols, trimTris, glowTris, crownA, dirA, along, outwardA, true, ref rng);
                    for (int v = vStart; v < verts.Count; v++) segLists[k].Add(v);
                }


                if (openB)
                {
                    int vStart = verts.Count;
                    float3 dirB = w.B;
                    float3 crownB = _config.ToWorld(dirB, _groundAltitude(dirB) + w.HeightM) - origin;
                    float3 outwardB = math.normalize(math.cross(dirB, along));
                    EmitGatePennantAndTorch(verts, cols, trimTris, glowTris, crownB, dirB, -along, outwardB, true, ref rng);
                    for (int v = vStart; v < verts.Count; v++) segLists[k].Add(v);
                }


                if (bastionCorner)
                {
                    int vStart = verts.Count;
                    float3 dirC = w.A;
                    float3 crownC = _config.ToWorld(dirC, _groundAltitude(dirC) + w.HeightM) - origin;
                    float3 outwardC = math.normalize(math.cross(dirC, along));
                    bool addPennant = (k & 7) == 0;
                    EmitGatePennantAndTorch(verts, cols, trimTris, glowTris, crownC, dirC, along, outwardC, addPennant, ref rng);
                    for (int v = vStart; v < verts.Count; v++) segLists[k].Add(v);
                }
            }


            if (verts.Count == 0) return;


            var accentMesh = new Mesh { name = "WallAccents" };
            accentMesh.SetVertices(verts);
            accentMesh.SetColors(cols);
            accentMesh.subMeshCount = 2;
            accentMesh.SetTriangles(trimTris, 0);
            accentMesh.SetTriangles(glowTris, 1);
            accentMesh.RecalculateNormals();
            accentMesh.RecalculateBounds();
            accentMesh.MarkDynamic();
            _meshes.Add(accentMesh);


            ring.AccentMesh = accentMesh;
            ring.AccentVertices = accentMesh.vertices;
            ring.AccentBySegment = new int[count][];
            for (int k = 0; k < count; k++) ring.AccentBySegment[k] = segLists[k].ToArray();


            var accentGo = new GameObject("WallAccents");
            accentGo.transform.SetParent(parent, false);
            accentGo.AddComponent<MeshFilter>().sharedMesh = accentMesh;
            var accentRenderer = accentGo.AddComponent<MeshRenderer>();
            accentRenderer.sharedMaterials = new[]
            {
                materials[ArchitectureMeshes.TrimSubMesh],
                materials[ArchitectureMeshes.GlowSubMesh],
            };
            accentRenderer.shadowCastingMode = ShadowCastingMode.Off;
            accentRenderer.lightProbeUsage = LightProbeUsage.Off;
            accentRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            accentRenderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        }


        private static void EmitGatePennantAndTorch(List<Vector3> verts, List<Color> cols, List<int> trimTris, List<int> glowTris,
            float3 crown, float3 up, float3 along, float3 outward, bool withPennant, ref Pcg32 rng)
        {
            float flutter = (rng.NextInt(0, 1000) * 0.001f - 0.5f) * 0.24f;
            float flameScale = 0.92f + rng.NextInt(0, 200) * 0.001f;


            // Warm torch brazier pedestal & glowing flame crystal perched at the wall parapet edge.
            float3 torchBase = crown + outward * 0.14f;
            EmitAccentBox(verts, cols, trimTris, torchBase, up, along, outward, 0.11f, 0.28f,
                new Color(0.76f, 0.74f, 0.88f, 1f), new Color(1.02f, 0.98f, 0.92f, 1f));
            EmitAccentFlame(verts, cols, glowTris, torchBase + up * 0.28f, up, along, outward, 0.14f, 0.34f * flameScale);


            if (!withPennant) return;


            // Heroic tapered heraldic banner standard on a slender staff slightly behind the torch.
            float3 poleBase = crown - outward * 0.08f + along * 0.12f;
            EmitAccentBox(verts, cols, trimTris, poleBase, up, along, outward, 0.045f, 1.35f,
                new Color(0.78f, 0.76f, 0.90f, 1f), new Color(1.06f, 1.02f, 0.94f, 1f));


            float3 flagDir = math.normalize(outward + along * (0.35f + flutter));
            float3 topRoot = poleBase + up * 1.32f;
            float3 botRoot = poleBase + up * 0.78f;
            float3 tip = poleBase + up * 1.08f + flagDir * 0.68f;
            Color topCol = new Color(1.08f, 1.03f, 0.93f, 1f);
            Color botCol = new Color(0.84f, 0.80f, 0.92f, 1f);
            Color tipCol = new Color(1.06f, 1.00f, 0.90f, 1f);


            // Double-sided crisp pennant triangle for 360-degree top-down readability.
            int a = verts.Count;
            verts.Add((Vector3)topRoot); cols.Add(topCol);
            verts.Add((Vector3)botRoot); cols.Add(botCol);
            verts.Add((Vector3)tip); cols.Add(tipCol);
            trimTris.Add(a); trimTris.Add(a + 1); trimTris.Add(a + 2);


            int b = verts.Count;
            verts.Add((Vector3)topRoot); cols.Add(topCol);
            verts.Add((Vector3)tip); cols.Add(tipCol);
            verts.Add((Vector3)botRoot); cols.Add(botCol);
            trimTris.Add(b); trimTris.Add(b + 1); trimTris.Add(b + 2);
        }


        private static void EmitAccentBox(List<Vector3> verts, List<Color> cols, List<int> tris,
            float3 foot, float3 up, float3 axisA, float3 axisB, float half, float height, Color footCol, Color headCol)
        {
            float3 p0 = foot - axisA * half - axisB * half;
            float3 p1 = foot + axisA * half - axisB * half;
            float3 p2 = foot + axisA * half + axisB * half;
            float3 p3 = foot - axisA * half + axisB * half;
            float3 q0 = p0 + up * height;
            float3 q1 = p1 + up * height;
            float3 q2 = p2 + up * height;
            float3 q3 = p3 + up * height;


            void Quad(float3 a, float3 b, float3 c, float3 d, Color ca, Color cb, Color cc, Color cd)
            {
                int i = verts.Count;
                verts.Add((Vector3)a); cols.Add(ca);
                verts.Add((Vector3)b); cols.Add(cb);
                verts.Add((Vector3)c); cols.Add(cc);
                verts.Add((Vector3)d); cols.Add(cd);
                tris.Add(i); tris.Add(i + 1); tris.Add(i + 2);
                tris.Add(i); tris.Add(i + 2); tris.Add(i + 3);
            }


            Quad(p0, p1, q1, q0, footCol, footCol, headCol, headCol);
            Quad(p1, p2, q2, q1, footCol, footCol, headCol, headCol);
            Quad(p2, p3, q3, q2, footCol, footCol, headCol, headCol);
            Quad(p3, p0, q0, q3, footCol, footCol, headCol, headCol);
            Quad(q0, q1, q2, q3, headCol, headCol, headCol, headCol);
        }


        private static void EmitAccentFlame(List<Vector3> verts, List<Color> cols, List<int> glowTris,
            float3 basePos, float3 up, float3 axisA, float3 axisB, float half, float height)
        {
            float3 p0 = basePos - axisA * half - axisB * half;
            float3 p1 = basePos + axisA * half - axisB * half;
            float3 p2 = basePos + axisA * half + axisB * half;
            float3 p3 = basePos - axisA * half + axisB * half;
            float3 apex = basePos + up * height;
            Color baseCol = new Color(1.02f, 0.92f, 0.78f, 1f);
            Color tipCol = new Color(1.12f, 1.06f, 0.92f, 1f);


            void Tri(float3 a, float3 b, float3 c)
            {
                int i = verts.Count;
                verts.Add((Vector3)a); cols.Add(baseCol);
                verts.Add((Vector3)b); cols.Add(baseCol);
                verts.Add((Vector3)c); cols.Add(tipCol);
                glowTris.Add(i); glowTris.Add(i + 1); glowTris.Add(i + 2);
            }


            Tri(p0, p1, apex);
            Tri(p1, p2, apex);
            Tri(p2, p3, apex);
            Tri(p3, p0, apex);
        }


        private static int[][] SegmentVertices(Mesh mesh, int segments)
        {
            var tags = new List<Vector2>();
            mesh.GetUVs(1, tags);
            var lists = new List<int>[segments];
            for (int k = 0; k < segments; k++) lists[k] = new List<int>();
            for (int v = 0; v < tags.Count; v++)
            {
                int k = (int)math.round(tags[v].x) - 1;
                if (k >= 0 && k < segments) lists[k].Add(v);
            }


            var result = new int[segments][];
            for (int k = 0; k < segments; k++) result[k] = lists[k].ToArray();
            return result;
        }


        private GameObject SegmentCollider(Transform parent, in RunWall w, int index, Material debris)
        {
            float3 mid = math.normalize(w.A + w.B);
            float3 along = math.normalize(w.B - w.A);
            float length = math.distance(w.A, w.B) * _config.Radius;
            float3 foot = _config.ToWorld(mid, _groundAltitude(mid));
            var go = new GameObject("Wall_" + index);
            go.transform.SetParent(parent, true);
            go.transform.SetPositionAndRotation((Vector3)foot, Quaternion.LookRotation((Vector3)along, (Vector3)mid));
            // The rule layer's body: the segment's own length, thickness and height, from just below the ground.
            var box = go.AddComponent<BoxCollider>();
            box.size = new Vector3(w.ThicknessM, w.HeightM + WallFootM, length);
            box.center = new Vector3(0f, 0.5f * (w.HeightM - WallFootM), 0f);
            // Never drawn: only names the colour the debris takes when the segment shatters (ObjectPhysics.Shatter).
            var tint = go.AddComponent<MeshRenderer>();
            tint.sharedMaterial = debris;
            tint.enabled = false;
            return go;
        }


        private const float WallFootM = 0.3f;


        /// <summary>Folds wall segment <paramref name="index"/> away (it was broken) and drops its collider root.</summary>
        /// <remarks>
        /// Pre: Configure ran; 0 &lt;= index &lt; WallSegments.Count. Post: the segment draws nothing; WallSegments[index]
        ///      is null; the rest of its ring is unchanged. Idempotent. Side effects: re-uploads one ring's vertices;
        ///      destroys the collider root if still present.
        /// </remarks>
        public void RemoveWall(int index)
        {
            Contract.Requires(index >= 0 && index < _wallSegments.Count, "index out of range");
            if (_wallSegments[index] != null)
            {
                Destroy(_wallSegments[index]);
                _wallSegments[index] = null;
            }


            WallRing ring = _wallRings[_wallRingOf[index]];
            int seg = index - ring.First;
            int[] verts = ring.BySegment[seg];
            if (verts.Length > 0)
            {
                Vector3 centre = Vector3.zero;
                foreach (int v in verts) centre += ring.Vertices[v];
                centre /= verts.Length;
                foreach (int v in verts) ring.Vertices[v] = centre;
                ring.Mesh.SetVertices(ring.Vertices);
            }


            // PA-23: Collapse any attached pennants/torches on the broken segment so nothing floats.
            if (ring.AccentMesh != null && ring.AccentBySegment != null && seg >= 0 && seg < ring.AccentBySegment.Length)
            {
                int[] accentVerts = ring.AccentBySegment[seg];
                if (accentVerts != null && accentVerts.Length > 0)
                {
                    Vector3 aCentre = Vector3.zero;
                    foreach (int v in accentVerts) aCentre += ring.AccentVertices[v];
                    aCentre /= accentVerts.Length;
                    foreach (int v in accentVerts) ring.AccentVertices[v] = aCentre;
                    ring.AccentMesh.SetVertices(ring.AccentVertices);
                }
            }
        }


        private Material[] WallMaterialsFor(WallKind kind, ArchEra era, int settlement)
        {
            ArchPlanetStyle settlementStyle = _settlementStyles[settlement];
            ArchPalette p = ArchitectureMeshes.PaletteFor(settlementStyle.Tradition, era, BuildingKind.Tower, _mixes[settlement]);
            (Color body, Color cap, Color trim, Color glow) = ArchitectureMeshes.WallColors(kind, p);
            // PA-23: Heroic warm-cold tonal hierarchy across wall stone, sunlit caps, heraldic trims, and warm torches.
            Color coolWeather = Color.Lerp(p.Weathering, CoolWallWeathering, 0.22f);
            float weatherStrength = math.max(p.WeatheringStrength, 0.24f);
            Color sunlitCap = Color.Lerp(cap, WarmCapLift, 0.10f);
            Color capShadow = Color.Lerp(cap, CoolWallWeathering, 0.30f);
            Color heroicTrim = HeraldicAccent(trim);
            Color warmTorch = Color.Lerp(glow, HeroicTorchAmber, 0.26f);


            var set = new Material[ArchitectureMeshes.SubMeshCount];
            if (_sceneryShader != null)
            {
                set[ArchitectureMeshes.WallSubMesh] =
                    Own(PlanetLook.SceneryMaterial(_sceneryShader, body, coolWeather, weatherStrength, 0f, 0f, 0f));
                set[ArchitectureMeshes.RoofSubMesh] =
                    Own(PlanetLook.SceneryMaterial(_sceneryShader, sunlitCap, capShadow, 0.18f, 0f, 0f, 0f));
                set[ArchitectureMeshes.TrimSubMesh] =
                    Own(PlanetLook.SceneryMaterial(_sceneryShader, heroicTrim, heroicTrim, 0f, 0f, 0f, 0f));
                set[ArchitectureMeshes.GlowSubMesh] =
                    Own(PlanetLook.SceneryMaterial(_sceneryShader, warmTorch, warmTorch, 0f, 0f, 0f, 1.35f));
            }
            else
            {
                set[ArchitectureMeshes.WallSubMesh] = MaterialFor(body, 0.03f);
                set[ArchitectureMeshes.RoofSubMesh] = MaterialFor(sunlitCap, 0.03f);
                set[ArchitectureMeshes.TrimSubMesh] = MaterialFor(heroicTrim, 0.03f);
                set[ArchitectureMeshes.GlowSubMesh] = MaterialFor(warmTorch, 0.03f);
            }


            return set;
        }


        // PA-23: Gently boosts warm heraldic saturation on wall trims & pennants so faction silhouettes pop at 6-12 m.
        private static Color HeraldicAccent(Color c)
        {
            Color.RGBToHSV(c, out float h, out float s, out float v);
            s = math.saturate(s * 1.18f + 0.05f);
            v = math.saturate(v * 1.06f);
            Color boosted = Color.HSVToRGB(h, s, v);
            return new Color(boosted.r, boosted.g, boosted.b, c.a);
        }
    }
}