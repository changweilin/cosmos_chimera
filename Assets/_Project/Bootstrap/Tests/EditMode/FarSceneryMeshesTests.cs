using System;
using System.Collections.Generic;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.Core.Contracts;
using NUnit.Framework;
using UnityEngine;

namespace Cosmimera.Bootstrap.Tests
{
    // REQ: vision.md#美術投資 第 5 項 (P1-15) — far silhouettes are cheap, closed toward the viewer and sized like the item.
    public sealed class FarSceneryMeshesTests
    {
        [TestCase(false)]
        [TestCase(true)]
        public void Far_leaves_match_material_space_and_keep_spring_blossoms_local(bool linear)
        {
            var green = new Color(0.36f, 0.66f, 0.24f);
            var pink = new Color(0.89f, 0.56f, 0.68f);
            Color body = green, top = pink;
            ScatterField.FarLeafColors(ref body, ref top, false, linear);
            Assert.That(body, Is.EqualTo(linear ? green.linear : green));
            Assert.That(top, Is.EqualTo(linear ? pink.linear : pink));

            body = green;
            top = pink;
            ScatterField.FarLeafColors(ref body, ref top, true, linear);
            Assert.That(body, Is.EqualTo(linear ? green.linear : green));
            Assert.That(top.g, Is.GreaterThan(top.r));
            Assert.That(top.r, Is.GreaterThan(body.r));
            Assert.That(top.b, Is.LessThan(top.g));
        }

        private static IEnumerable<FarShape> Shapes()
        {
            foreach (FarShape shape in Enum.GetValues(typeof(FarShape)))
            {
                if (shape != FarShape.None) yield return shape;
            }
        }

        private static void Append(FarShape shape, List<Vector3> v, List<Vector3> n, List<Color32> c, List<Vector3> a,
            List<int> t, Vector3 origin, Quaternion rotation, float size) =>
            FarSceneryMeshes.Append(shape, v, n, c, a, t, origin, rotation, Vector3.one * size, Color.green, Color.red, Color.blue);

        [TestCase(FarShape.Broadleaf)]
        [TestCase(FarShape.Umbrella)]
        [TestCase(FarShape.Willow)]
        public void Spreading_crowns_have_staggered_shoulders_with_shared_normals(FarShape shape)
        {
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var indices = new List<int>();
            Append(shape, vertices, normals, new List<Color32>(), new List<Vector3>(),
                indices, Vector3.zero, Quaternion.identity, 1f);
            var heights = new HashSet<int>();
            for (int i = 0; i < vertices.Count; i++)
            {
                if (vertices[i].y < 0.6f || normals[i].y <= 0f || normals[i].y >= 0.99f) continue;
                if (indices.FindAll(index => index == i).Count >= 3)
                    heights.Add(Mathf.RoundToInt(vertices[i].y * 100f));
            }
            Assert.That(heights.Count, Is.GreaterThanOrEqualTo(5));
        }

        [TestCaseSource(nameof(Shapes))]
        public void Leaf_gaps_never_cut_wood_or_cross_a_triangle(FarShape shape)
        {
            var paint = FarSceneryMeshes.CrownPaint(shape);
            if (shape is not (FarShape.Broadleaf or FarShape.Umbrella or FarShape.Willow))
            {
                Assert.That(paint, Is.Null);
                return;
            }
            var vertices = new List<Vector3>();
            var indices = new List<int>();
            Append(shape, vertices, new List<Vector3>(), new List<Color32>(), new List<Vector3>(),
                indices, Vector3.zero, Quaternion.identity, 1f);
            Assert.That(paint.Count, Is.EqualTo(vertices.Count));
            Assert.That(paint[vertices.FindIndex(p => p.y < 0.01f)], Is.Zero);
            Assert.That(paint[vertices.FindIndex(p => p.y > 0.9f)], Is.Positive);
            for (int i = 0; i < indices.Count; i += 3)
            {
                bool wood = paint[indices[i]] == 0;
                Assert.That(paint[indices[i + 1]] == 0, Is.EqualTo(wood));
                Assert.That(paint[indices[i + 2]] == 0, Is.EqualTo(wood));
            }
        }

        [TestCase(FarShape.Broadleaf)]
        [TestCase(FarShape.Umbrella)]
        [TestCase(FarShape.Willow)]
        public void Crown_highlights_turn_gradually_across_the_upper_ring(FarShape shape)
        {
            for (uint variant = 0; variant < 4; variant++)
            {
                var normals = new List<Vector3>();
                var indices = new List<int>();
                FarSceneryMeshes.Append(shape, new List<Vector3>(), normals, new List<Color32>(), new List<Vector3>(),
                    indices, Vector3.zero, Quaternion.identity, Vector3.one, Color.green, Color.red, Color.blue, variant);
                int shoulders = 0;
                for (int i = 0; i < indices.Count; i += 3)
                {
                    Vector3 a = normals[indices[i]], b = normals[indices[i + 1]], c = normals[indices[i + 2]];
                    if (Mathf.Min(a.y, b.y, c.y) < 0.5f) continue;
                    Assert.That(Mathf.Max(Vector3.Angle(a, b), Vector3.Angle(b, c), Vector3.Angle(c, a)), Is.LessThan(55f));
                    shoulders++;
                }
                Assert.That(shoulders, Is.GreaterThanOrEqualTo(12));
            }
        }

        [TestCase(FarShape.Broadleaf)]
        [TestCase(FarShape.Umbrella)]
        public void Crown_variants_change_relative_peak_heights_at_fixed_mesh_cost(FarShape shape)
        {
            var profiles = new HashSet<int>();
            for (uint variant = 0; variant < 4; variant++)
            {
                var vertices = new List<Vector3>();
                var normals = new List<Vector3>();
                var indices = new List<int>();
                FarSceneryMeshes.Append(shape, vertices, normals, new List<Color32>(), new List<Vector3>(),
                    indices, Vector3.zero, Quaternion.identity, Vector3.one, Color.green, Color.red, Color.blue, variant);
                Assert.That(vertices.Count, Is.EqualTo(FarSceneryMeshes.VertexCount(shape)));
                Assert.That(indices.Count, Is.LessThanOrEqualTo(60 * 3));
                var peaks = new List<float>();
                for (int i = 0; i < vertices.Count; i++)
                    if (normals[i].y > 0.99f) peaks.Add(vertices[i].y);
                Assert.That(peaks.Count, Is.EqualTo(3));
                peaks.Sort();
                profiles.Add(Mathf.RoundToInt(20f * peaks[1] / peaks[2]));
            }
            Assert.That(profiles.Count, Is.GreaterThanOrEqualTo(3));
        }

        [TestCase(FarShape.Broadleaf)]
        [TestCase(FarShape.Birch)]
        public void Far_canopy_has_a_lower_bough_opposite_the_leader(FarShape shape)
        {
            var vertices = new List<Vector3>();
            Append(shape, vertices, new List<Vector3>(), new List<Color32>(), new List<Vector3>(),
                new List<int>(), Vector3.zero, Quaternion.identity, 1f);
            Vector3 leader = vertices.Find(p => p.y > 0.99f);
            Assert.That(vertices.Exists(p => p.y > 0.69f && p.y < 0.8f && p.x * leader.x < 0f), Is.True);
        }

        [TestCase(0.41f, 0.15f, 0.35f, SceneryMeshes.WillowBoughSegments)]
        [TestCase(0.26f, -0.38f, 0.18f, SceneryMeshes.WillowTwigSegments)]
        public void Winter_willow_bends_gradually_over_the_crest(float reach, float lift, float rise, int segments)
        {
            var end = new Vector3(reach, lift, 0f);
            Vector3 previous = Vector3.zero;
            Vector3 incoming = Vector3.zero;
            for (int i = 1; i <= segments; i++)
            {
                Vector3 current = SceneryMeshes.WillowArch(Vector3.zero, end, rise, i / (float)segments);
                Vector3 outgoing = current - previous;
                if (i == 1) Assert.That(outgoing.y, Is.Positive);
                else Assert.That(Vector3.Angle(incoming, outgoing), Is.LessThan(30f));
                incoming = outgoing;
                previous = current;
            }
            Assert.That(incoming.y, Is.Negative);
            Assert.That(Vector3.Distance(previous, end), Is.LessThan(1e-5f));
        }

        [Test]
        public void Winter_willow_keeps_its_crest_and_hanging_tips_across_lods()
        {
            var far = new List<Vector3>();
            Append(FarShape.BareWillow, far, new List<Vector3>(), new List<Color32>(), new List<Vector3>(),
                new List<int>(), Vector3.zero, Quaternion.identity, 1f);
            var bounds = new Bounds(Vector3.zero, Vector3.zero);
            foreach (Vector3 p in far) bounds.Encapsulate(p);
            bool Hanging(Vector3 p) => p.y < 0.34f && p.x * p.x + p.z * p.z > 0.30f * 0.30f;
            Assert.That(far.Exists(Hanging));
            for (int variant = 0; variant < 3; variant++)
            {
                Mesh near = SceneryMeshes.BuildBare(SceneryArchetype.Willow, variant);
                try
                {
                    // Mesh.bounds includes wind padding. Compare the rest silhouettes themselves.
                    Vector3[] vertices = near.vertices;
                    var silhouette = new Bounds(Vector3.zero, Vector3.zero);
                    foreach (Vector3 vertex in vertices) silhouette.Encapsulate(vertex);
                    Assert.That(Array.Exists(vertices, Hanging));
                    Assert.That(silhouette.max.y, Is.EqualTo(bounds.max.y).Within(0.08f));
                    Assert.That(silhouette.size.x, Is.EqualTo(bounds.size.x).Within(0.13f));
                    Assert.That(silhouette.size.z, Is.EqualTo(bounds.size.z).Within(0.13f));
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(near);
                }
            }
        }

        [TestCase(SceneryArchetype.Broadleaf)]
        [TestCase(SceneryArchetype.Birch)]
        [TestCase(SceneryArchetype.Umbrella)]
        public void Leafy_trees_leave_open_trunks_between_ground_fans(SceneryArchetype kind)
        {
            int previous = -1;
            for (int pattern = 0; pattern < 4; pattern++)
            {
                Mesh mesh = SceneryMeshes.Build(kind, pattern, includeUnderstory: true);
                try
                {
                    Vector3[] vertices = mesh.vertices;
                    int roots = Array.FindAll(mesh.GetTriangles(1), i => vertices[i].y < 0f).Length;
                    if (pattern == 0) Assert.That(roots, Is.Zero);
                    Assert.That(roots, Is.GreaterThan(previous));
                    previous = roots;
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(mesh);
                }
            }
        }

        [TestCase(SceneryArchetype.Broadleaf)]
        [TestCase(SceneryArchetype.Birch)]
        [TestCase(SceneryArchetype.Umbrella)]
        public void Dense_understory_adds_rooted_shoots_without_extra_materials(SceneryArchetype kind)
        {
            for (int pattern = 0; pattern < 4; pattern++)
            {
                Mesh open = SceneryMeshes.Build(kind, pattern, includeUnderstory: false);
                Mesh grove = SceneryMeshes.Build(kind, pattern, includeUnderstory: true);
                try
                {
                    Assert.That(grove.subMeshCount, Is.EqualTo(open.subMeshCount));
                    int wood = (int)grove.GetIndexCount(0) - (int)open.GetIndexCount(0);
                    Assert.That(wood > 0, Is.EqualTo(pattern >= 2));
                    if (pattern < 2) continue;
                    Vector3[] vertices = grove.vertices;
                    int[] indices = grove.GetTriangles(0);
                    Assert.That(Array.Exists(indices[^wood..], i => vertices[i].y < 0f));
                    // A tall inner fork and a lower, spreading arm bridge the gap below the main crown.
                    Assert.That(Array.Exists(indices[^wood..], i => vertices[i].y > 0.5f));
                    Assert.That(Array.Exists(indices[^wood..], i =>
                        vertices[i].y > 0.32f && vertices[i].y < 0.49f &&
                        new Vector2(vertices[i].x, vertices[i].z).sqrMagnitude > 0.55f * 0.55f));
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(open);
                    UnityEngine.Object.DestroyImmediate(grove);
                }
            }
        }

        [TestCase(FarShape.BareBroadleaf)]
        [TestCase(FarShape.BareBirch)]
        public void Winter_trees_have_spreading_limbs_below_the_upper_forks(FarShape shape)
        {
            var vertices = new List<Vector3>();
            Append(shape, vertices, new List<Vector3>(), new List<Color32>(), new List<Vector3>(),
                new List<int>(), Vector3.zero, Quaternion.identity, 1f);
            var tips = new HashSet<Vector3>(vertices.FindAll(p => p.y > 0.5f && p.y < 0.8f
                && p.x * p.x + p.z * p.z > 0.014f));
            Assert.That(tips.Count, Is.GreaterThanOrEqualTo(2));
        }

        [TestCaseSource(nameof(Shapes))]
        public void A_shape_is_a_small_unit_sized_outward_facing_mesh(FarShape shape)
        {
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var c = new List<Color32>();
            var a = new List<Vector3>();
            var t = new List<int>();
            Append(shape, v, n, c, a, t, Vector3.zero, Quaternion.identity, 1f);
            Assert.That(v.Count, Is.EqualTo(FarSceneryMeshes.VertexCount(shape)));
            Assert.That(n.Count, Is.EqualTo(v.Count));
            Assert.That(c.Count, Is.EqualTo(v.Count));
            Assert.That(a.Count, Is.EqualTo(v.Count));
            Assert.That(t.Count % 3, Is.EqualTo(0));
            Assert.That(t.Count / 3, Is.InRange(5, 60), "a silhouette, not a model");
            float top = float.MinValue, bottom = float.MaxValue, reach = 0f;
            for (int i = 0; i < v.Count; i++)
            {
                top = Mathf.Max(top, v[i].y);
                bottom = Mathf.Min(bottom, v[i].y);
                reach = Mathf.Max(reach, new Vector2(v[i].x, v[i].z).magnitude);
                Assert.That(n[i].magnitude, Is.EqualTo(1f).Within(1e-3f));
                Assert.That(c[i].a, Is.EqualTo(255), "alpha 255 = no accent mask in ToonScenery");
            }

            Assert.That(bottom, Is.LessThanOrEqualTo(0.001f), "stands on (or in) the ground");
            Assert.That(top, Is.InRange(0.5f, 1.001f));
            Assert.That(reach, Is.InRange(0.05f, 0.55f));
            if (shape is FarShape.Snag or FarShape.BareBroadleaf or FarShape.BareBirch or FarShape.BareWillow)
                Assert.That(new HashSet<Vector3>(v.FindAll(p => p.x * p.x + p.z * p.z > 0.014f)).Count, Is.GreaterThanOrEqualTo(3));
            for (int k = 0; k < t.Count; k += 3)
            {
                Assert.That(t[k], Is.InRange(0, v.Count - 1));
                Vector3 p0 = v[t[k]], p1 = v[t[k + 1]], p2 = v[t[k + 2]];
                Vector3 face = Vector3.Cross(p1 - p0, p2 - p0);
                Assert.That(face.magnitude, Is.GreaterThan(1e-6f), "no degenerate triangle");
                // Unity's front face is clockwise: its normal must point away from the shape's own axis.
                Vector3 centre = (p0 + p1 + p2) / 3f;
                // Each crown lobe has its own axis. Its inner faces point towards the trunk.
                if (shape is FarShape.Broadleaf or FarShape.Umbrella or FarShape.Willow)
                {
                    Vector3 localNormal = n[t[k]] + n[t[k + 1]] + n[t[k + 2]];
                    Assert.That(Vector3.Dot(face.normalized, localNormal.normalized), Is.Positive, shape + " triangle " + k / 3);
                    continue;
                }
                // A fork's tip is off-axis. Its two base vertices define the outward direction.
                if (shape is FarShape.Snag or FarShape.BareBroadleaf or FarShape.BareBirch or FarShape.BareWillow)
                {
                    if (p1.x * p1.x + p1.z * p1.z > 0.014f || p2.x * p2.x + p2.z * p2.z > 0.014f)
                        continue;
                }
                Vector3 outward = new Vector3(centre.x, 0f, centre.z);
                if (outward.magnitude > 0.02f)
                {
                    Assert.That(Vector3.Dot(face.normalized, outward.normalized), Is.GreaterThan(-0.2f), shape + " triangle " + k / 3);
                }
            }
        }

        [TestCase(FarShape.Broadleaf)]
        [TestCase(FarShape.Willow)]
        [TestCase(FarShape.Conifer)]
        [TestCase(FarShape.Cypress)]
        [TestCase(FarShape.Birch)]
        [TestCase(FarShape.Palm)]
        [TestCase(FarShape.Umbrella)]
        [TestCase(FarShape.Snag)]
        public void Tree_silhouette_dimensions_track_near_variants(FarShape shape)
        {
            var vertices = new List<Vector3>();
            Append(shape, vertices, new List<Vector3>(), new List<Color32>(), new List<Vector3>(),
                new List<int>(), Vector3.zero, Quaternion.identity, 1f);
            var far = new Bounds(vertices[0], Vector3.zero);
            foreach (Vector3 v in vertices) far.Encapsulate(v);
            var kind = (SceneryArchetype)Enum.Parse(typeof(SceneryArchetype), shape.ToString());
            int count = SceneryMeshes.VariantCount(kind);
            Vector2 mean = Vector2.zero;
            for (int i = 0; i < count; i++)
            {
                Mesh mesh = SceneryMeshes.Build(kind, i);
                mesh.RecalculateBounds();
                Bounds near = mesh.bounds;
                UnityEngine.Object.DestroyImmediate(mesh);
                mean += new Vector2((near.size.x + near.size.z) * 0.5f, near.max.y) / count;
            }
            float width = (far.size.x + far.size.z) * 0.5f;
            Debug.Log($"V07 {shape} near={mean.x:F3}x{mean.y:F3} far={width:F3}x{far.max.y:F3}");
            Assert.That(far.max.y / mean.y, Is.InRange(0.92f, 1.08f), shape.ToString());
            Assert.That(width / mean.x, Is.InRange(0.85f, 1.15f), shape.ToString());
        }

        [TestCase(FarShape.Conifer)]
        [TestCase(FarShape.Broadleaf)]
        [TestCase(FarShape.Cypress)]
        [TestCase(FarShape.Birch)]
        public void Crown_tips_are_warmer_than_sheltered_foliage(FarShape shape)
        {
            var vertices = new List<Vector3>();
            var colors = new List<Color32>();
            FarSceneryMeshes.Append(shape, vertices, new List<Vector3>(), colors, new List<Vector3>(),
                new List<int>(), Vector3.zero, Quaternion.identity, Vector3.one, Color.gray, Color.black, Color.gray);
            int coolest = 255, warmest = -255;
            for (int i = 0; i < vertices.Count; i++)
            {
                Color32 c = colors[i];
                if (c.g < 50) continue; // Ignore the black trunk.
                if (vertices[i].y < 0.65f) coolest = Math.Min(coolest, c.r - c.b);
                if (vertices[i].y > 0.8f) warmest = Math.Max(warmest, c.r - c.b);
            }
            Assert.That(coolest, Is.Negative);
            Assert.That(warmest, Is.Positive);
        }

        [Test]
        public void Append_places_scales_and_colours_the_item()
        {
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var c = new List<Color32>();
            var a = new List<Vector3>();
            var t = new List<int>();
            var origin = new Vector3(100f, -20f, 7f);
            Append(FarShape.Boulder, v, n, c, a, t, Vector3.zero, Quaternion.identity, 1f);
            int first = v.Count;
            int firstTriangle = t.Count;
            Append(FarShape.Broadleaf, v, n, c, a, t, origin, Quaternion.Euler(0f, 0f, 90f), 6f);
            Assert.That(v.Count, Is.EqualTo(first + FarSceneryMeshes.VertexCount(FarShape.Broadleaf)));
            bool trunk = false, crown = false, sunlit = false;
            for (int i = first; i < v.Count; i++)
            {
                Assert.That(a[i], Is.EqualTo(origin));
                // Rotated 90° about Z: the tree's height now runs along −X.
                Vector3 local = v[i] - origin;
                Assert.That(local.x, Is.InRange(-6.01f, 0.01f));
                Assert.That(Mathf.Abs(local.y), Is.LessThan(6f * 0.45f));
                trunk |= c[i].r > 150 && c[i].g < 80;
                crown |= c[i].g > 0;
                sunlit |= c[i].b > 100;
            }

            Assert.That(trunk, Is.True, "trunk takes the accent colour");
            Assert.That(crown, Is.True, "crown takes the body colour");
            Assert.That(sunlit, Is.True, "upward faces shade toward the top colour");
            for (int k = firstTriangle; k < t.Count; k++)
            {
                Assert.That(t[k], Is.InRange(first, v.Count - 1), "indices are offset past the earlier item");
            }
        }

        [Test]
        public void Contract_violations_throw()
        {
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var c = new List<Color32>();
            var a = new List<Vector3>();
            var t = new List<int>();
            Assert.Throws<ContractException>(() => FarSceneryMeshes.VertexCount(FarShape.None));
            Assert.Throws<ContractException>(() => Append(FarShape.None, v, n, c, a, t, Vector3.zero, Quaternion.identity, 1f));
            Assert.Throws<ContractException>(() => Append(FarShape.Spire, v, n, c, a, null, Vector3.zero, Quaternion.identity, 1f));
            Assert.Throws<ContractException>(() => Append(FarShape.Spire, v, n, c, a, t, Vector3.zero, Quaternion.identity, 0f));
            n.Add(Vector3.up);
            Assert.Throws<ContractException>(() => Append(FarShape.Spire, v, n, c, a, t, Vector3.zero, Quaternion.identity, 1f));
        }

        [Test]
        public void V11_bare_far_shapes_differ_from_snag_and_each_other()
        {
            List<Vector3> GetVerts(FarShape s)
            {
                var v = new List<Vector3>();
                Append(s, v, new List<Vector3>(), new List<Color32>(), new List<Vector3>(),
                    new List<int>(), Vector3.zero, Quaternion.identity, 1f);
                return v;
            }
            var snag = GetVerts(FarShape.Snag);
            var broad = GetVerts(FarShape.BareBroadleaf);
            var birch = GetVerts(FarShape.BareBirch);
            var willow = GetVerts(FarShape.BareWillow);
            Assert.That(broad, Is.Not.EqualTo(snag));
            Assert.That(birch, Is.Not.EqualTo(snag));
            Assert.That(willow, Is.Not.EqualTo(snag));
            Assert.That(broad, Is.Not.EqualTo(birch));
            Assert.That(broad, Is.Not.EqualTo(willow));
            Assert.That(birch, Is.Not.EqualTo(willow));
        }
    }
}
