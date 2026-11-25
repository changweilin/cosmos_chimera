using System;
using System.Collections.Generic;
using System.Linq;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.Core.Random;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Cosmimera.EditorTools
{
    /// <summary>Bakes the skin mark maps of one NPC base in its own face UV (docs/design/npc-uma-looks.md#臉部痕跡).</summary>
    /// <remarks>
    /// Every mark a resident may carry is painted once per base, at full strength, in two maps the skin shader reads
    /// (ToonOutlined _FACE_MARKS); a resident only sets strengths and which spot sites show. So marks follow the UV and
    /// therefore the DNA blend shapes, and no texture is made per resident. Marks are placed from the base's own eyes and
    /// lips, so they land on each race's face.
    /// </remarks>
    public static class NpcFaceMarkMaps
    {
        const int Size = 1024;
        const int Sites = NpcFaceMarks.MoleSites + NpcFaceMarks.AcneSites;

        /// <summary>Bakes the two maps of base <paramref name="id"/> and turns the marks on in its skin material.</summary>
        /// <remarks>
        /// Pre: <paramref name="fbxPath"/> is the base FBX (readable, skin renderer named <paramref name="id"/>, sclera or iris
        /// renderers named "_l"/"_r", a "mouth" renderer); <paramref name="skin"/> is its race's skin material on
        /// Cosmimera/ToonOutlined; folder {RacesDir}/{id} exists.
        /// Post: {id}_marks.asset (R blush, G dark circles, B eye-bag crease, A crow's feet) and {id}_spots.asset (R freckles,
        /// G spot site id / 31 of the nearest site, B site cover) exist, linear, no mips; the skin material samples them
        /// with _FACE_MARKS on. Side effects: creates two assets, edits the material. Throws when a landmark is missing.
        /// </remarks>
        public static void Bake(string id, string fbxPath, Material skin)
        {
            var go = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath));
            go.hideFlags = HideFlags.HideAndDontSave;
            try
            {
                var renderers = go.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                var body = renderers.FirstOrDefault(r => r.name == id) ?? throw new InvalidOperationException($"{id}: no skin renderer named {id}");
                var face = Face.Measure(id, renderers, body);
                var marks = new Color[Size * Size];
                var spots = new Color[Size * Size];
                var written = new bool[Size * Size];
                Raster(body, face, marks, spots, written);
                Dilate(marks, spots, written, 4);
                string dir = $"{NpcUmaRaces.RacesDir}/{id}";
                var marksTex = Save(marks, $"{id}_marks", $"{dir}/{id}_marks.asset");
                var spotsTex = Save(spots, $"{id}_spots", $"{dir}/{id}_spots.asset");
                skin.SetFloat("_FaceMarks", 1f);
                skin.EnableKeyword("_FACE_MARKS");
                skin.SetTexture("_MarkMap", marksTex);
                skin.SetTexture("_SpotMap", spotsTex);
                EditorUtility.SetDirty(skin);
                Debug.Log($"[NpcFaceMarkMaps] {id} eyes={face.EyeGap:0.000}m eye={face.Rx:0.000}x{face.Ry:0.000}m mouth={face.MouthDrop:0.000}m " +
                          $"texels={written.Count(w => w)}");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        // The face frame of a base: origin between the eyes, x to the resident's left-to-right, y up, z out of the face.
        sealed class Face
        {
            public Vector3 Origin, Right, Up = Vector3.up, Forward;
            public float EyeGap, Rx, Ry, MouthDrop;
            public readonly float[] EyeY = new float[2];
            public readonly Vector2[] Site = new Vector2[Sites];
            public readonly float[] SiteR = new float[Sites];
            public readonly List<(Vector2 at, float r)> Freckles = new List<(Vector2, float)>();

            public static Face Measure(string id, SkinnedMeshRenderer[] renderers, SkinnedMeshRenderer body)
            {
                Vector3[] Points(SkinnedMeshRenderer r) => r.sharedMesh.vertices.Select(r.transform.TransformPoint).ToArray();
                SkinnedMeshRenderer Find(string name) => renderers.FirstOrDefault(r => r.name == name);
                var eyeL = Find("sclera_l") ?? Find("iris_l") ?? throw new InvalidOperationException($"{id}: no sclera_l or iris_l");
                var eyeR = Find("sclera_r") ?? Find("iris_r") ?? throw new InvalidOperationException($"{id}: no sclera_r or iris_r");
                var mouth = Find("mouth") ?? throw new InvalidOperationException($"{id}: no mouth");
                var l = Points(eyeL);
                var r = Points(eyeR);
                Vector3 cl = Centre(l), cr = Centre(r);
                // Which renderer is "_l" depends on the rig's handedness; the frame only needs them ordered by x.
                if (cl.x > cr.x)
                    (l, r, cl, cr) = (r, l, cr, cl);
                var head = HeadPoints(body);
                Vector3 skull = Centre(head);
                var f = new Face { Origin = (cl + cr) * 0.5f };
                Vector3 fwd = f.Origin - skull;
                fwd.y = 0f;
                f.Forward = fwd.normalized;
                f.Right = Vector3.Cross(f.Up, f.Forward).normalized;
                // Right must point from the first eye to the second whatever way the face looks.
                if (Vector3.Dot(cr - cl, f.Right) < 0f)
                    f.Right = -f.Right;
                f.EyeGap = Vector3.Distance(cl, cr);
                f.Rx = 0.5f * Mathf.Max(Extent(l, f.Right), Extent(r, f.Right));
                f.Ry = 0.5f * Mathf.Max(Extent(l, f.Up), Extent(r, f.Up));
                f.EyeY[0] = f.Local(cl).y;
                f.EyeY[1] = f.Local(cr).y;
                f.MouthDrop = -f.Local(Centre(Points(mouth))).y;
                if (f.MouthDrop <= 0f)
                    throw new InvalidOperationException($"{id}: mouth not below the eyes");
                f.PlaceSites();
                return f;
            }

            static Vector3 Centre(IReadOnlyCollection<Vector3> pts) => pts.Aggregate(Vector3.zero, (a, b) => a + b) / pts.Count;

            static float Extent(Vector3[] pts, Vector3 axis) => pts.Max(p => Vector3.Dot(p, axis)) - pts.Min(p => Vector3.Dot(p, axis));

            static Vector3[] HeadPoints(SkinnedMeshRenderer body)
            {
                int head = Array.FindIndex(body.bones, b => b != null && b.name == "head");
                var w = body.sharedMesh.boneWeights;
                var v = body.sharedMesh.vertices;
                return Enumerable.Range(0, v.Length).Where(i => OnHead(w, i, head)).Select(i => body.transform.TransformPoint(v[i])).ToArray();
            }

            public Vector3 Local(Vector3 p)
            {
                Vector3 o = p - Origin;
                return new Vector3(Vector3.Dot(o, Right), Vector3.Dot(o, Up), Vector3.Dot(o, Forward));
            }

            // Sites are in face units: x by the eye gap E, y by the eye-to-lips drop F (up positive). Moles sit where
            // a single mark is remembered (cheek, above the lip, chin, brow, under an eye); acne gathers in the oily
            // zones (forehead, cheeks, chin). The layout is fixed per base, so a resident's site bits mean the same
            // place on every race. Stream fixed, so every bake of a base paints the same sites.
            void PlaceSites()
            {
                float e = EyeGap, d = MouthDrop;
                Vector2[] moles =
                {
                    new Vector2(-0.62f, -0.45f), new Vector2(0.68f, -0.6f), new Vector2(0.22f, -0.9f), new Vector2(-0.25f, -0.88f),
                    new Vector2(0.2f, -1.35f), new Vector2(-0.15f, 0.55f), new Vector2(0.62f, 0.22f), new Vector2(-0.95f, -0.15f),
                    new Vector2(0.85f, -1.05f), new Vector2(-0.6f, -1.15f), new Vector2(0.17f, -0.45f), new Vector2(0.45f, -0.28f),
                };
                for (int i = 0; i < NpcFaceMarks.MoleSites; i++)
                {
                    Site[i] = new Vector2(moles[i].x * e, moles[i].y * d);
                    SiteR[i] = 0.032f * e;
                }

                (Vector2 at, Vector2 spread, int n)[] zones =
                {
                    (new Vector2(0f, 0.5f), new Vector2(0.45f, 0.14f), 6),
                    (new Vector2(-0.55f, -0.55f), new Vector2(0.2f, 0.18f), 5),
                    (new Vector2(0.55f, -0.55f), new Vector2(0.2f, 0.18f), 5),
                    (new Vector2(0f, -1.3f), new Vector2(0.22f, 0.1f), 4),
                };
                var rng = new Pcg32(0x4E50434Dul, 0x41434E45ul);
                int k = NpcFaceMarks.MoleSites;
                foreach (var (at, spread, n) in zones)
                {
                    for (int placed = 0, tries = 0; placed < n; tries++)
                    {
                        if (tries > 4000)
                            throw new InvalidOperationException("acne sites do not fit their zone");
                        var p = new Vector2((at.x + spread.x * (2f * rng.NextFloat() - 1f)) * e, (at.y + spread.y * (2f * rng.NextFloat() - 1f)) * d);
                        float r = 0.034f * e;
                        // A face short from eyes to lips squeezes its zones: the spacing gives way before the count does,
                        // down to spots just touching (their ids must still not share a texel).
                        float spacing = Mathf.Max(1.05f, 1.5f - 0.1f * (tries / 400));
                        bool clear = true;
                        for (int j = 0; j < k && clear; j++)
                            clear = Vector2.Distance(p, Site[j]) > spacing * (r + SiteR[j]);
                        if (!clear)
                            continue;
                        Site[k] = p;
                        SiteR[k] = r;
                        k++;
                        placed++;
                    }
                }

                // Freckles: a band across the nose and upper cheeks, denser at its middle.
                for (int tries = 0; tries < 4000 && Freckles.Count < 120; tries++)
                {
                    var p = new Vector2((2f * rng.NextFloat() - 1f) * 1.1f * e, (-0.32f + 0.32f * (2f * rng.NextFloat() - 1f)) * d);
                    float density = Mathf.Exp(-Sq(p.x / (0.75f * e)) - Sq((p.y + 0.32f * d) / (0.2f * d)));
                    if (rng.NextFloat() > density)
                        continue;
                    float r = Mathf.Lerp(0.014f, 0.024f, rng.NextFloat()) * e;
                    if (Freckles.Any(f => Vector2.Distance(f.at, p) < 1.6f * (f.r + r)))
                        continue;
                    Freckles.Add((p, r));
                }
            }

            // The four soft layers and the spot fields at one point of the skin.
            public (Color marks, Color spots) Sample(Vector3 world, Vector3 normal)
            {
                Vector3 q = Local(world);
                float facing = Vector3.Dot(normal, Forward);
                float front = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.15f, 0.45f, facing));
                float side = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.25f, 0.15f, facing));
                // Behind the eyes' plane by more than the face is deep, the point is not on the face.
                if (q.z < -0.9f * EyeGap)
                    return (Color.clear, Color.clear);
                float blush = 0f, circles = 0f, bags = 0f, crows = 0f;
                for (int s = 0; s < 2; s++)
                {
                    float sign = s == 0 ? -1f : 1f;
                    float dx = sign * (q.x - sign * 0.5f * EyeGap);
                    float dy = q.y - EyeY[s];
                    blush = Mathf.Max(blush, Mathf.Exp(-Sq((dx - 0.05f * EyeGap) / (0.4f * EyeGap)) - Sq((dy + 0.55f * MouthDrop) / (0.22f * MouthDrop))));
                    circles = Mathf.Max(circles, Mathf.Exp(-Sq(dx / (0.9f * Rx)) - Sq((dy + 1.3f * Ry) / (0.32f * Ry))));
                    float crease = -1.6f * Ry + 0.35f * Ry * Sq(dx / Rx);
                    bags = Mathf.Max(bags, (1f - Smooth(0.05f * Ry, 0.11f * Ry, Mathf.Abs(dy - crease))) * (1f - Smooth(0.55f * Rx, 0.9f * Rx, Mathf.Abs(dx))));
                    var corner = new Vector2(1.1f * Rx, 0.05f * Ry);
                    foreach (float deg in new[] { 20f, -6f, -32f })
                    {
                        float a = deg * Mathf.Deg2Rad;
                        var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                        var rel = new Vector2(dx, dy) - corner;
                        float t = Mathf.Clamp01(Vector2.Dot(rel, dir) / (0.55f * Rx));
                        float dist = (rel - dir * (t * 0.55f * Rx)).magnitude;
                        float w = 0.09f * Ry * (1f - 0.6f * t);
                        crows = Mathf.Max(crows, 1f - Smooth(0.55f * w, w, dist));
                    }
                }

                var xy = new Vector2(q.x, q.y);
                float freckle = 0f;
                foreach (var (at, r) in Freckles)
                {
                    float d = Vector2.Distance(xy, at);
                    if (d < r)
                        freckle = Mathf.Max(freckle, 1f - Smooth(0.7f * r, r, d));
                }

                int nearest = 0;
                float best = float.MaxValue;
                for (int i = 0; i < Sites; i++)
                {
                    float d = Vector2.Distance(xy, Site[i]);
                    if (d < best)
                        (nearest, best) = (i, d);
                }
                float r0 = SiteR[nearest];
                // Moles are crisp; acne is a soft raised spot.
                float cover = nearest < NpcFaceMarks.MoleSites ? 1f - Smooth(0.8f * r0, r0, best) : 1f - Smooth(0.55f * r0, r0, best);
                return (new Color(blush * front, circles * front, bags * front, crows * side),
                    new Color(freckle * front, nearest / 31f, cover * front, 0f));
            }
        }

        static bool OnHead(BoneWeight[] w, int i, int head)
        {
            if (head < 0 || i >= w.Length)
                return false;
            var b = w[i];
            float s = (b.boneIndex0 == head ? b.weight0 : 0f) + (b.boneIndex1 == head ? b.weight1 : 0f) +
                      (b.boneIndex2 == head ? b.weight2 : 0f) + (b.boneIndex3 == head ? b.weight3 : 0f);
            return s >= 0.5f;
        }

        // Each head triangle is filled in UV space with the fields at its interpolated point and normal.
        static void Raster(SkinnedMeshRenderer body, Face face, Color[] marks, Color[] spots, bool[] written)
        {
            var mesh = body.sharedMesh;
            var uv = mesh.uv;
            if (uv.Length != mesh.vertexCount)
                throw new InvalidOperationException($"{body.name}: skin has no UV0");
            var pos = mesh.vertices.Select(body.transform.TransformPoint).ToArray();
            var nrm = mesh.normals.Select(n => body.transform.TransformDirection(n).normalized).ToArray();
            int head = Array.FindIndex(body.bones, b => b != null && b.name == "head");
            var w = mesh.boneWeights;
            var tris = mesh.triangles;
            for (int t = 0; t + 2 < tris.Length; t += 3)
            {
                int a = tris[t], b = tris[t + 1], c = tris[t + 2];
                if (!OnHead(w, a, head) && !OnHead(w, b, head) && !OnHead(w, c, head))
                    continue;
                Vector2 pa = uv[a] * Size, pb = uv[b] * Size, pc = uv[c] * Size;
                float area = Cross(pb - pa, pc - pa);
                if (Mathf.Abs(area) < 1e-8f)
                    continue;
                int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(pa.x, Mathf.Min(pb.x, pc.x))));
                int x1 = Mathf.Min(Size - 1, Mathf.CeilToInt(Mathf.Max(pa.x, Mathf.Max(pb.x, pc.x))));
                int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(pa.y, Mathf.Min(pb.y, pc.y))));
                int y1 = Mathf.Min(Size - 1, Mathf.CeilToInt(Mathf.Max(pa.y, Mathf.Max(pb.y, pc.y))));
                for (int y = y0; y <= y1; y++)
                {
                    for (int x = x0; x <= x1; x++)
                    {
                        var p = new Vector2(x + 0.5f, y + 0.5f);
                        float u = Cross(pc - pb, p - pb) / area, v = Cross(pa - pc, p - pc) / area, k = 1f - u - v;
                        if (u < 0f || v < 0f || k < 0f)
                            continue;
                        Vector3 world = pos[a] * u + pos[b] * v + pos[c] * k;
                        Vector3 normal = (nrm[a] * u + nrm[b] * v + nrm[c] * k).normalized;
                        var (m, s) = face.Sample(world, normal);
                        int i = y * Size + x;
                        marks[i] = m;
                        spots[i] = s;
                        written[i] = true;
                    }
                }
            }
        }

        // Bilinear filtering at a UV seam reads texels outside the island: copy each edge texel outward a few times.
        static void Dilate(Color[] marks, Color[] spots, bool[] written, int passes)
        {
            for (int pass = 0; pass < passes; pass++)
            {
                var grown = new List<(int at, int from)>();
                for (int y = 0; y < Size; y++)
                {
                    for (int x = 0; x < Size; x++)
                    {
                        int i = y * Size + x;
                        if (written[i])
                            continue;
                        for (int k = 0; k < 4; k++)
                        {
                            int nx = x + (k == 0 ? 1 : k == 1 ? -1 : 0), ny = y + (k == 2 ? 1 : k == 3 ? -1 : 0);
                            if (nx < 0 || ny < 0 || nx >= Size || ny >= Size || !written[ny * Size + nx])
                                continue;
                            grown.Add((i, ny * Size + nx));
                            break;
                        }
                    }
                }
                foreach (var (at, from) in grown)
                {
                    marks[at] = marks[from];
                    spots[at] = spots[from];
                    written[at] = true;
                }
            }
        }

        static Texture2D Save(Color[] pixels, string name, string path)
        {
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false, true)
            {
                name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear,
            };
            tex.SetPixels(pixels);
            tex.Apply();
            AssetDatabase.CreateAsset(tex, path);
            return tex;
        }

        static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

        static float Sq(float x) => x * x;

        static float Smooth(float a, float b, float x) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, x));
    }
}
