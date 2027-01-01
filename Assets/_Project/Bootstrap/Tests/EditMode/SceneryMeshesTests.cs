using System;
using System.Collections.Generic;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.Core.Contracts;
using NUnit.Framework;
using UnityEngine;

namespace Cosmimera.Bootstrap.Tests
{
    // REQ: vision.md#畫風與沉浸感; planet-world.md (7. 散佈) — props are built in code, identically on every client.
    public sealed class SceneryMeshesTests
    {
        private readonly List<Mesh> _meshes = new List<Mesh>();

        [TestCase(8.4f, 3.8f)]
        [TestCase(10.6f, 4.7f)]
        public void Spring_cave_keeps_a_shaded_recess_in_one_draw(float width, float height)
        {
            Mesh mesh = LandformFeatureView.CaveRock(width, height);
            _meshes.Add(mesh);
            Assert.That(mesh.subMeshCount, Is.EqualTo(1));
            Vector3[] vertices = mesh.vertices;
            Color[] colors = mesh.colors;
            int[] triangles = mesh.triangles;
            Assert.That(triangles.Length / 3, Is.InRange(1, 400));
            float throat = 1f, lip = 0f;
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3 p = vertices[i];
                if (Mathf.Abs(p.x) > width * 0.25f) continue;
                if (p.z < -1f && p.y < height) throat = Mathf.Min(throat, colors[i].grayscale);
                if (p.z > 1f && p.y >= height) lip = Mathf.Max(lip, colors[i].grayscale);
            }
            Assert.That(lip, Is.GreaterThan(throat * 4f));
            for (int i = 0; i < triangles.Length; i += 3)
            {
                Vector3 a = vertices[triangles[i]];
                Vector3 ab = vertices[triangles[i + 1]] - a;
                Vector3 ac = vertices[triangles[i + 2]] - a;
                Assert.That(Vector3.Cross(ab, ac).sqrMagnitude, Is.GreaterThan(1e-10f));
            }
        }

        [Test]
        public void Formations_repeat_and_retain_distinct_profiles()
        {
            foreach (SceneryMeshes.Formation kind in Enum.GetValues(typeof(SceneryMeshes.Formation)))
            {
                Mesh mesh = SceneryMeshes.BuildFormation(kind, 42);
                _meshes.Add(mesh);
                Mesh copy = SceneryMeshes.BuildFormation(kind, 42);
                _meshes.Add(copy);
                CollectionAssert.AreEqual(mesh.vertices, copy.vertices);
                CollectionAssert.AreEqual(mesh.triangles, copy.triangles);
                Assert.That(mesh.bounds.min.y, Is.LessThan(0f));
                Assert.That(mesh.bounds.max.y, Is.GreaterThan(kind == SceneryMeshes.Formation.Range ? 20f : 7f));
                Assert.That(mesh.bounds.size.x, Is.GreaterThan(12f));
            }
        }

        [Test]
        public void Fractured_formations_stay_within_the_previous_single_mesh_budgets()
        {
            foreach (SceneryMeshes.Formation kind in Enum.GetValues(typeof(SceneryMeshes.Formation)))
            {
                int budget = kind == SceneryMeshes.Formation.Range ? 12096 :
                    kind == SceneryMeshes.Formation.Shelf ? 3648 : 6730;
                Mesh mesh = SceneryMeshes.BuildFormation(kind, 42);
                _meshes.Add(mesh);
                Assert.That(mesh.subMeshCount, Is.EqualTo(1));
                int[] indices = mesh.triangles;
                Assert.That(indices.Length / 3, Is.LessThanOrEqualTo(budget), kind.ToString());
                Assert.That(mesh.vertexCount, Is.LessThan(indices.Length / 3), $"{kind} lost shared contour vertices");
                Vector3[] v = mesh.vertices;
                Vector3[] normals = mesh.normals;
                int flatFaces = 0;
                for (int i = 0; i < indices.Length; i += 3)
                {
                    Vector3 a = v[indices[i]], b = v[indices[i + 1]], c = v[indices[i + 2]];
                    if (!(Vector3.Cross(b - a, c - a).sqrMagnitude > 1e-12f))
                        Assert.Fail($"{kind} has a degenerate triangle at {i / 3}");
                    Vector3 n = normals[indices[i]];
                    if (n == normals[indices[i + 1]] && n == normals[indices[i + 2]]) flatFaces++;
                }
                Assert.That(flatFaces, Is.LessThan(indices.Length / 6), $"{kind} is predominantly flat shaded");
                foreach (Vector3 n in normals)
                    if (!(Mathf.Abs(n.sqrMagnitude - 1f) < 0.002f)) Assert.Fail($"{kind} invalid normal {n}");
                Debug.Log($"{kind} triangles={indices.Length / 3}, vertices={v.Length}");
            }
        }

        [Test]
        public void Talus_straddles_the_sampled_ground_on_both_sides_of_the_shelf()
        {
            // Tag each ground sample with a distinct translation to isolate its vertices
            // even when adjacent stones overlap. The main shelf must stay fixed.
            const SceneryMeshes.Formation shelf = SceneryMeshes.Formation.Shelf;
            static float Ground(float x, float z) => x * 0.18f - z * 0.13f;
            int samples = 0;
            Mesh mesh = SceneryMeshes.BuildFormation(shelf, 42, Ground);
            Mesh tagged = SceneryMeshes.BuildFormation(shelf, 42, (x, z) => Ground(x, z) + ++samples);
            _meshes.Add(mesh);
            _meshes.Add(tagged);
            Assert.That(samples, Is.InRange(10, 12));
            Vector3[] vertices = mesh.vertices, shifted = tagged.vertices;
            var buried = new bool[samples + 1];
            var exposed = new bool[samples + 1];
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3 p = vertices[i];
                int sample = Mathf.RoundToInt(shifted[i].y - p.y);
                float h = p.y - Ground(p.x, p.z);
                buried[sample] |= h < -0.05f;
                exposed[sample] |= h > 0.05f;
            }
            for (int i = 1; i <= samples; i++)
                Assert.That(buried[i] && exposed[i], Is.True, $"ground sample {i}");
        }

        [Test]
        public void Talus_tracks_local_ground_without_lifting_the_ridge()
        {
            var flat = SceneryMeshes.BuildFormation(SceneryMeshes.Formation.Range, 42);
            var slope = SceneryMeshes.BuildFormation(SceneryMeshes.Formation.Range, 42, (x, z) => x * 0.2f);
            _meshes.Add(flat);
            _meshes.Add(slope);
            Assert.That(slope.bounds.max.y, Is.EqualTo(flat.bounds.max.y));
            var a = flat.vertices;
            var b = slope.vertices;
            Assert.That(a.Length, Is.EqualTo(b.Length));
            bool raised = false, lowered = false;
            for (int i = 0; i < a.Length; i++)
            {
                raised |= b[i].y > a[i].y + 1f;
                lowered |= b[i].y < a[i].y - 1f;
            }
            Assert.That(raised && lowered, Is.True);
        }

        private static IEnumerable<TestCaseData> Every()
        {
            foreach (SceneryArchetype archetype in Enum.GetValues(typeof(SceneryArchetype)))
            {
                for (int v = 0; v < SceneryMeshes.VariantCount(archetype); v++)
                {
                    yield return new TestCaseData(archetype, v).SetName($"{archetype}_{v}");
                }
            }
        }

        private Mesh Build(SceneryArchetype archetype, int variant)
        {
            Mesh mesh = SceneryMeshes.Build(archetype, variant);
            _meshes.Add(mesh);
            return mesh;
        }

        [Test]
        public void Basalt_has_a_chipped_cap_and_exposed_bevels()
        {
            for (int v = 0; v < SceneryMeshes.VariantCount(SceneryArchetype.Columns); v++)
            {
                Mesh mesh = Build(SceneryArchetype.Columns, v);
                Vector3[] points = mesh.vertices;
                Color[] colors = mesh.colors;
                var cap = new HashSet<Vector3>();
                var rim = new HashSet<Vector3>();
                for (int i = 0; i < points.Length; i++)
                {
                    // Isolate the tallest prism above the surrounding steps, excluding its centre fan.
                    Vector3 p = points[i];
                    float radialSq = p.x * p.x + p.z * p.z;
                    if (p.y < 0.7f || radialSq < 0.001f || radialSq > 0.0073f) continue;
                    if (colors[i].a < 0.5f) cap.Add(p);
                    else rim.Add(p);
                }

                Assert.That(cap.Count, Is.EqualTo(6));
                Assert.That(cap.IsSubsetOf(rim), Is.True, "cover and bare rim meet without cracks");
                float min = float.MaxValue, max = 0f;
                float low = float.MaxValue, high = 0f;
                foreach (Vector3 p in cap)
                {
                    float radius = new Vector2(p.x, p.z).magnitude;
                    min = Mathf.Min(min, radius);
                    max = Mathf.Max(max, radius);
                    low = Mathf.Min(low, p.y);
                    high = Mathf.Max(high, p.y);
                }

                Assert.That(min, Is.LessThan(max * 0.85f), "one corner has broken back");
                Assert.That(high - low, Is.GreaterThan(0.00001f), "cap dips across the prism");
            }
        }

        [TearDown]
        public void TearDown()
        {
            foreach (Mesh mesh in _meshes) UnityEngine.Object.DestroyImmediate(mesh);
            _meshes.Clear();
        }

        [TestCase("grassland", "Clover")]
        [TestCase("forest", "Fern")]
        [TestCase("swamp", "Rush")]
        [TestCase("mountain", "Rosette")]
        [TestCase("plateau", "Fescue")]
        [TestCase("canyon", "Thorn")]
        [TestCase("eternal_night", "Shard")]
        public void Groundcover_has_stable_folded_leaves_with_rooted_wind_weights(string terrain, string expected)
        {
            var kind = GrassField.Accent(GrassField.CoverFor(terrain), terrain == "eternal_night",
                terrain == "plateau" ? 0f : 1f, 0.05f);
            Assert.That(kind.ToString(), Is.EqualTo(expected));
            Mesh a = GrassField.BuildCoverMesh(kind);
            Mesh b = GrassField.BuildCoverMesh(kind);
            _meshes.Add(a);
            _meshes.Add(b);
            Vector3[] points = a.vertices;
            Vector2[] weights = a.uv;
            Vector2[] marks = a.uv2;
            Assert.That(points, Is.EqualTo(b.vertices));
            Assert.That(weights, Is.EqualTo(b.uv));
            Assert.That(points.Length, Is.InRange(1, 100));
            bool rooted = false;
            for (int i = 0; i < points.Length; i++)
            {
                Assert.That(a.bounds.Contains(points[i]), Is.True);
                Assert.That(marks[i].x, Is.EqualTo(kind switch
                {
                    GrassField.Cover.Thorn => -9f, GrassField.Cover.Shard => -10f, _ => -1f - (int)kind,
                }));
                Assert.That(weights[i].y, Is.EqualTo(Mathf.Clamp01(points[i].y * 2f)));
                rooted |= weights[i].y == 0f;
            }
            Assert.That(rooted, Is.True);
            int[] triangles = a.triangles;
            for (int k = 0; k < triangles.Length; k += 3)
            {
                Vector3 p = points[triangles[k]];
                Vector3 normal = Vector3.Cross(points[triangles[k + 1]] - p, points[triangles[k + 2]] - p);
                Assert.That(normal.sqrMagnitude, Is.GreaterThan(1e-12f));
            }
        }

        [Test]
        public void Habitat_bands_respect_water_shelter_and_dark_ground()
        {
            foreach (string terrain in new[] { "swamp", "fjord", "archipelago" })
            {
                Assert.That(GrassField.Colony(terrain, 1.4f, 0f, 1f), Is.GreaterThan(0.8f));
                Assert.That(GrassField.Colony(terrain, 6f, 0f, 1f), Is.Zero);
            }
            Assert.That(GrassField.Colony("river_valley", 30f, 0f, 1f), Is.Positive);
            Assert.That(GrassField.CoverFor("volcano"), Is.EqualTo(GrassField.Cover.Fescue));
            foreach (string terrain in new[] { "mountain", "tundra", "moraine", "canyon", "rift_valley", "plateau",
                "eternal_day", "granite_domes", "slate_cliffs", "basalt_terrace", "volcano", "volcano_foothills" })
            {
                float windward = GrassField.Colony(terrain, 8f, 0f, 1f);
                Assert.That(GrassField.Colony(terrain, 8f, 1f, 1f), Is.GreaterThan(windward), terrain);
                Assert.That(GrassField.Colony(terrain, 8f, 1f, 0f), Is.Zero, terrain);
            }
            foreach (string terrain in new[] { "cavern_outer", "basalt_terrace", "volcano", "volcano_foothills" })
                Assert.That(GrassField.FlowerExposure(terrain, default), Is.Zero, terrain);
            Assert.That(GrassField.FlowerExposure("eternal_night", default), Is.InRange(0.01f, 0.3f));
            Assert.That(GrassField.FlowerExposure("grassland", default), Is.EqualTo(1f));
        }

        [Test]
        public void Gravel_is_rigid_and_buried_at_each_base()
        {
            Mesh mesh = GrassField.BuildLitterTwigMesh(true);
            _meshes.Add(mesh);
            foreach (Vector2 uv in mesh.uv) Assert.That(uv.y, Is.Zero);
            foreach (Vector2 uv in mesh.uv2) Assert.That(uv.x, Is.EqualTo(-11f));
            Vector3[] v = mesh.vertices;
            int endCount = 0;
            foreach (Vector3 p in v)
            {
                if (Mathf.Abs(p.x) > 0.17f)
                {
                    Assert.That(p.y, Is.Negative, $"driftwood stick endpoint not buried: {p}");
                    endCount++;
                }
            }
            Assert.That(endCount, Is.EqualTo(4));
            int[] idx = mesh.triangles;
            for (int j = 0; j < idx.Length; j += 3)
            {
                Vector3 a = v[idx[j]], b = v[idx[j + 1]], c = v[idx[j + 2]];
                Assert.That(Vector3.Cross(b - a, c - a).sqrMagnitude, Is.GreaterThan(1e-12f));
                if (mesh.uv[idx[j]].x == 1f) Assert.That(a.y, Is.Negative);
            }
        }

        [TestCase(14, 0, 0xC1A5E)]
        [TestCase(10, 7, 0xF10E)]
        public void Short_blades_reduce_vertices_without_degenerate_faces(int blades, int flowers, int seed)
        {
            Mesh mesh = GrassField.BuildClumpMesh(blades, flowers, flowers == 0 ? 0.3f : 0.4f, (ulong)seed, "budget");
            _meshes.Add(mesh);
            int oldVertices = blades * 5;
            for (int i = 0; i < flowers; i++) oldVertices += 6 + (4 + i % 3) * 4;
            Debug.Log($"V08 flowers={flowers} vertices={oldVertices}->{mesh.vertexCount}");
            Assert.That(mesh.vertexCount, Is.LessThan(oldVertices));
            int[] t = mesh.triangles;
            Vector3[] v = mesh.vertices;
            for (int i = 0; i < t.Length; i += 3)
                Assert.That(Vector3.Cross(v[t[i+1]] - v[t[i]], v[t[i+2]] - v[t[i]]).sqrMagnitude, Is.Positive);
        }

        [TestCase(12, 0, true, 2)]
        [TestCase(10, 7, false, 7)]
        [TestCase(14, 0, false, 0)]
        public void Grass_heads_share_the_stem_tip_and_wind_phase(int blades, int flowers, bool simple, int heads)
        {
            Mesh mesh = GrassField.BuildClumpMesh(blades, flowers, 0.4f, 123ul, "test", simple);
            _meshes.Add(mesh);
            Vector3[] points = mesh.vertices;
            Vector2[] wind = mesh.uv;
            Vector2[] marks = mesh.uv2;
            var tips = new HashSet<(Vector3, Vector2, bool)>();
            var phases = new HashSet<float>();
            for (int i = 0; i < points.Length; i++)
            {
                if (marks[i].x < 0.5f)
                {
                    if (wind[i].y == 1f) tips.Add((points[i], wind[i], marks[i].x == 0.25f));
                    continue;
                }

                Assert.That(wind[i].y, Is.EqualTo(1f));
                if (phases.Add(wind[i].x))
                    Assert.That(tips.Contains((points[i], wind[i], marks[i].x > 1.5f)), Is.True, $"detached winter head at {i}");
            }

            Assert.That(phases.Count, Is.EqualTo(heads));
        }

        [TestCaseSource(nameof(Every))]
        public void Every_variant_builds_deterministically_and_keeps_every_mesh_contract(SceneryArchetype archetype, int variant)
        {
            Mesh a = Build(archetype, variant);
            Mesh b = Build(archetype, variant);
            Vector3[] vertices = a.vertices;
            Vector3[] normals = a.normals;
            Color[] colors = a.colors;
            Assert.That(b.vertices, Is.EqualTo(vertices));
            Assert.That(b.normals, Is.EqualTo(normals));
            Assert.That(b.colors, Is.EqualTo(colors));
            Assert.That(b.triangles, Is.EqualTo(a.triangles));

            var wind = new List<Vector2>();
            a.GetUVs(1, wind);
            Assert.That(vertices.Length, Is.GreaterThan(0).And.LessThan(65536), "fits a 16-bit index buffer");
            Assert.That(normals.Length, Is.EqualTo(vertices.Length));
            Assert.That(colors.Length, Is.EqualTo(vertices.Length));
            Assert.That(wind.Count, Is.EqualTo(vertices.Length));
            bool plant = Sways(archetype);
            int subMeshCount = a.subMeshCount;
            Assert.That(subMeshCount, Is.EqualTo(SubMeshes(archetype)), "see SceneryMeshes.Build");
            float maxSway = 0f;
            float minY = float.MaxValue, maxY = float.MinValue, reach = 0f;
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3 v = vertices[i];
                Assert.That(float.IsFinite(v.x + v.y + v.z), Is.True, $"vertex {i}");
                Assert.That(normals[i].magnitude, Is.EqualTo(1f).Within(1e-3f), $"normal {i}");
                Assert.That(colors[i].a, Is.InRange(0f, 1f), $"accent mask {i}");
                Assert.That(wind[i].x, Is.GreaterThanOrEqualTo(0f), $"sway weight {i}");
                Assert.That(wind[i].y, Is.InRange(0f, 1f), $"flutter phase {i}");
                maxSway = Mathf.Max(maxSway, wind[i].x);
                minY = Mathf.Min(minY, v.y);
                maxY = Mathf.Max(maxY, v.y);
                reach = Mathf.Max(reach, new Vector2(v.x, v.z).magnitude);
            }

            Assert.That(maxSway > 0f, Is.EqualTo(plant), "only plants move in the wind");

            // ScatterItem.BlockRadiusM / VolumeL assume a prop of size 1 is about 1 m: the mesh must not outgrow that.
            Assert.That(minY, Is.LessThan(0f), "a skirt below y = 0 hides the base on slopes");
            Assert.That(minY, Is.GreaterThan(-0.4f));
            Assert.That(maxY, Is.InRange(0.35f, 1.25f));
            Assert.That(reach, Is.InRange(0.15f, 0.95f));

            // A back-facing triangle is culled and leaves a hole. Every piece is convex-ish around its own centre, so
            // measured against the whole mesh's centre nearly all faces must still look outward.
            int agree = 0, total = 0;
            for (int s = 0; s < subMeshCount; s++)
            {
                int[] triangles = a.GetTriangles(s);
                for (int t = 0; t < triangles.Length; t += 3)
                {
                    Vector3 v0 = vertices[triangles[t]], v1 = vertices[triangles[t + 1]], v2 = vertices[triangles[t + 2]];
                    Vector3 face = Vector3.Cross(v1 - v0, v2 - v0);
                    if (face.sqrMagnitude < 1e-12f)
                    {
                        continue;
                    }

                    total++;
                    if (Vector3.Dot(face, normals[triangles[t]]) > 0f)
                    {
                        agree++;
                    }
                }
            }

            Assert.That(total, Is.GreaterThan(20));
            Assert.That(agree, Is.GreaterThanOrEqualTo(total * 0.80f), "winding agrees with the shading normal");
        }

        // Rocks, crystals and stiff-bodied plants (log, cactus, mushroom) stand still in the wind.
        private static bool Sways(SceneryArchetype archetype) => archetype switch
        {
            SceneryArchetype.Boulder or SceneryArchetype.CrystalCluster or SceneryArchetype.Log or SceneryArchetype.Cactus or
                SceneryArchetype.Mushroom or SceneryArchetype.Spire or SceneryArchetype.Columns or SceneryArchetype.Outcrop or
                SceneryArchetype.Tor or SceneryArchetype.Slabs or SceneryArchetype.Ledge or SceneryArchetype.Cobbles or
                SceneryArchetype.Fluted or SceneryArchetype.Cushion => false,
            _ => true,
        };

        private static int SubMeshes(SceneryArchetype archetype) => archetype switch
        {
            SceneryArchetype.Boulder or SceneryArchetype.CrystalCluster or SceneryArchetype.Snag or SceneryArchetype.Log or
                SceneryArchetype.Spire or SceneryArchetype.Columns or SceneryArchetype.Fern or SceneryArchetype.Tor or
                SceneryArchetype.Slabs or SceneryArchetype.Ledge or SceneryArchetype.Cobbles or SceneryArchetype.Fluted => 1,
            _ => 2,
        };

        [Test]
        public void Variants_of_an_archetype_differ()
        {
            foreach (SceneryArchetype archetype in Enum.GetValues(typeof(SceneryArchetype)))
            {
                Mesh a = Build(archetype, 0);
                Mesh b = Build(archetype, 1);
                Assert.That(b.vertices, Is.Not.EqualTo(a.vertices), archetype.ToString());
            }
        }

        [Test]
        public void Out_of_range_variant_violates_the_contract()
        {
            Assert.Throws<ContractException>(() => SceneryMeshes.Build(SceneryArchetype.Boulder, -1));
            Assert.Throws<ContractException>(() =>
                SceneryMeshes.Build(SceneryArchetype.Boulder, SceneryMeshes.VariantCount(SceneryArchetype.Boulder)));
        }

        [TestCase(SceneryArchetype.Broadleaf)]
        [TestCase(SceneryArchetype.Birch)]
        [TestCase(SceneryArchetype.Willow)]
        public void Leaf_outline_coordinates_survive_welding_without_clipping_wood(SceneryArchetype archetype)
        {
            Mesh mesh = Build(archetype, 0);
            Vector2[] leaf = mesh.uv4;
            Assert.That(leaf.Length, Is.EqualTo(mesh.vertexCount));
            foreach (int v in mesh.GetTriangles(0)) Assert.That(leaf[v], Is.EqualTo(Vector2.zero));
            int[] triangles = mesh.GetTriangles(1);
            int blades = 0;
            for (int i = 0; i < triangles.Length; i += 3)
            {
                bool clipped = leaf[triangles[i]].y >= 1f;
                for (int k = 1; k < 3; k++)
                    Assert.That(leaf[triangles[i + k]].y >= 1f, Is.EqualTo(clipped));
                if (clipped) blades++;
            }
            Assert.That(blades, Is.Positive);
        }

        [TestCase(SceneryArchetype.Broadleaf)]
        [TestCase(SceneryArchetype.Birch)]
        public void V09_V10_tree_bark_shows_root_moss_gradient_and_crown_depth_alpha(SceneryArchetype archetype)
        {
            Mesh mesh = Build(archetype, 0);
            Vector3[] verts = mesh.vertices;
            Color[] colors = mesh.colors;
            int[] woodTris = mesh.GetTriangles(0);
            int[] leafTris = mesh.GetTriangles(1);

            float rootAlphaSum = 0f;
            int rootAlphaCount = 0;
            float upperAlphaSum = 0f;
            int upperAlphaCount = 0;
            foreach (int idx in woodTris)
            {
                float y = verts[idx].y;
                if (y <= 0.10f)
                {
                    rootAlphaSum += colors[idx].a;
                    rootAlphaCount++;
                }
                else if (y >= 0.35f && y <= 0.65f)
                {
                    upperAlphaSum += colors[idx].a;
                    upperAlphaCount++;
                }
            }

            Assert.That(rootAlphaCount, Is.GreaterThan(0));
            Assert.That(upperAlphaCount, Is.GreaterThan(0));
            Assert.That(rootAlphaSum / rootAlphaCount, Is.LessThan(upperAlphaSum / upperAlphaCount),
                "root flare should carry stronger accent mask (moss / lenticel transition) than upper trunk");

            float minLeafAlpha = 1f, maxLeafAlpha = 0f;
            foreach (int idx in leafTris)
            {
                float a = colors[idx].a;
                if (a < minLeafAlpha) minLeafAlpha = a;
                if (a > maxLeafAlpha) maxLeafAlpha = a;
            }

            Assert.That(minLeafAlpha, Is.LessThan(0.65f), "outer/upper crown tips encode lower alpha for translucency & accent");
            Assert.That(maxLeafAlpha, Is.GreaterThan(0.75f), "inner crown encodes higher alpha for core depth");
            Debug.Log($"V09/V10 {archetype}_0 verts={verts.Length} woodTris={woodTris.Length / 3} leafTris={leafTris.Length / 3} " +
                      $"leafA=[{minLeafAlpha:F2},{maxLeafAlpha:F2}]");
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Broadleaf_variants_differ_in_silhouette_even_after_rescaling(bool bare)
        {
            const SceneryArchetype tree = SceneryArchetype.Broadleaf;
            float narrowest = float.MaxValue;
            float widest = 0f;
            for (int v = 0; v < SceneryMeshes.VariantCount(tree); v++)
            {
                Mesh mesh = bare ? SceneryMeshes.BuildBare(tree, v) : SceneryMeshes.Build(tree, v);
                _meshes.Add(mesh);
                float radius = 0f;
                float height = 0f;
                foreach (Vector3 p in mesh.vertices)
                {
                    height = Mathf.Max(height, p.y);
                    if (p.y > 0.35f) radius = Mathf.Max(radius, new Vector2(p.x, p.z).magnitude);
                }
                Assert.That(height, Is.Positive);
                narrowest = Mathf.Min(narrowest, radius / height);
                widest = Mathf.Max(widest, radius / height);
            }
            Assert.That(widest, Is.GreaterThan(narrowest * 1.2f));
        }

        [TestCase(SceneryArchetype.Broadleaf)]
        [TestCase(SceneryArchetype.Birch)]
        [TestCase(SceneryArchetype.Willow)]
        [TestCase(SceneryArchetype.Umbrella)]
        public void V11_V21_bare_winter_skeletons_are_distinct_rooted_and_single_submesh(SceneryArchetype archetype)
        {
            Mesh bare = SceneryMeshes.BuildBare(archetype, 0);
            Mesh snag = SceneryMeshes.Build(SceneryArchetype.Snag, 0);
            _meshes.Add(bare);
            _meshes.Add(snag);
            Assert.That(bare.subMeshCount, Is.EqualTo(1));
            Assert.That(bare.vertexCount, Is.GreaterThan(0).And.LessThan(65536));
            Assert.That(bare.vertices, Is.Not.EqualTo(snag.vertices), $"{archetype} bare must differ from dead snag");

            var wind = new List<Vector2>();
            bare.GetUVs(1, wind);
            Vector3[] verts = bare.vertices;
            float minY = float.MaxValue, maxY = float.MinValue;
            for (int i = 0; i < verts.Length; i++)
            {
                if (verts[i].y <= 0f) Assert.That(wind[i].x, Is.EqualTo(0f), $"{archetype} root vertex must stay locked");
                minY = Mathf.Min(minY, verts[i].y);
                maxY = Mathf.Max(maxY, verts[i].y);
            }
            Assert.That(minY, Is.LessThan(0f));
            Assert.That(maxY, Is.InRange(0.72f, 1.15f));
        }

        [Test]
        public void V12_flowers_include_green_calyx_and_two_tier_seed_ears()
        {
            Mesh flower = GrassField.BuildClumpMesh(10, 7, 0.4f, 0xF10Eul, "v12_flower");
            Mesh grass = GrassField.BuildClumpMesh(12, 0, 0.42f, 0xC1A5Ful, "v12_grass", simpleBlades: true);
            _meshes.Add(flower);
            _meshes.Add(grass);

            var marks = new List<Vector2>();
            flower.GetUVs(1, marks);
            int calyxVerts = 0;
            foreach (Vector2 m in marks)
                if (m.x > 0.5f && m.x < 1.5f && m.y < -0.1f) calyxVerts++;
            Assert.That(calyxVerts, Is.EqualTo(7 * 4), "each of the 7 flowers carries a 4-vertex 3-sepal calyx");

            grass.GetUVs(1, marks);
            int earVerts = 0;
            foreach (Vector2 m in marks)
                if (m.x > 1.5f) earVerts++;
            Assert.That(earVerts, Is.EqualTo(2 * 7), "each of the 2 seed ears is a 7-vertex 2-tier spikelet");
        }

        [Test]
        public void V13_V14_shade_bush_and_micro_litter_meshes_meet_contracts()
        {
            Mesh bush = GrassField.BuildCoverMesh(GrassField.Cover.ShadeBush);
            Mesh twig = GrassField.BuildLitterTwigMesh();
            Mesh moss = GrassField.BuildRockMossMesh();
            _meshes.Add(bush);
            _meshes.Add(twig);
            _meshes.Add(moss);

            Assert.That(bush.vertexCount, Is.InRange(1, 100));
            Assert.That(twig.vertexCount, Is.InRange(1, 32));
            Assert.That(moss.vertexCount, Is.InRange(1, 32));

            var marks = new List<Vector2>();
            twig.GetUVs(1, marks);
            Assert.That(marks[0].x, Is.EqualTo(-7f));
            moss.GetUVs(1, marks);
            Assert.That(marks[0].x, Is.EqualTo(-8f));
            var uvs = new List<Vector2>();
            twig.GetUVs(0, uvs);
            foreach (Vector2 u in uvs) Assert.That(u.y, Is.Zero, "micro-litter twigs are rigid");
            moss.GetUVs(0, uvs);
            foreach (Vector2 u in uvs) Assert.That(u.y, Is.Zero, "rock moss tufts are rigid");
        }

        [Test]
        public void V41_cold_mesh_1_digest_and_benchmark()
        {
            const ulong FnvOffset = 14695981039346656037ul;
            const ulong FnvPrime = 1099511628211ul;
            static void Mix(ref ulong h, int v)
            {
                unchecked
                {
                    h ^= (uint)v;
                    h *= FnvPrime;
                }
            }
            static ulong HashMesh(Mesh m)
            {
                ulong h = FnvOffset;
                Mix(ref h, m.vertexCount);
                Mix(ref h, m.subMeshCount);
                Vector3[] verts = m.vertices;
                Vector3[] norms = m.normals;
                Color[] cols = m.colors;
                var uv1 = new List<Vector2>(verts.Length);
                var uv4 = new List<Vector2>(verts.Length);
                m.GetUVs(1, uv1);
                m.GetUVs(3, uv4);
                Mix(ref h, uv1.Count);
                Mix(ref h, uv4.Count);
                for (int i = 0; i < verts.Length; i++)
                {
                    Mix(ref h, BitConverter.SingleToInt32Bits(verts[i].x));
                    Mix(ref h, BitConverter.SingleToInt32Bits(verts[i].y));
                    Mix(ref h, BitConverter.SingleToInt32Bits(verts[i].z));
                    Mix(ref h, BitConverter.SingleToInt32Bits(norms[i].x));
                    Mix(ref h, BitConverter.SingleToInt32Bits(norms[i].y));
                    Mix(ref h, BitConverter.SingleToInt32Bits(norms[i].z));
                    Mix(ref h, BitConverter.SingleToInt32Bits(cols[i].r));
                    Mix(ref h, BitConverter.SingleToInt32Bits(cols[i].g));
                    Mix(ref h, BitConverter.SingleToInt32Bits(cols[i].b));
                    Mix(ref h, BitConverter.SingleToInt32Bits(cols[i].a));
                    if (i < uv1.Count)
                    {
                        Mix(ref h, BitConverter.SingleToInt32Bits(uv1[i].x));
                        Mix(ref h, BitConverter.SingleToInt32Bits(uv1[i].y));
                    }
                    if (i < uv4.Count)
                    {
                        Mix(ref h, BitConverter.SingleToInt32Bits(uv4[i].x));
                        Mix(ref h, BitConverter.SingleToInt32Bits(uv4[i].y));
                    }
                }
                for (int s = 0; s < m.subMeshCount; s++)
                {
                    int[] tris = m.GetTriangles(s);
                    Mix(ref h, tris.Length);
                    for (int t = 0; t < tris.Length; t++) Mix(ref h, tris[t]);
                }
                return h;
            }

            ulong totalBuild = FnvOffset;
            foreach (SceneryArchetype arch in Enum.GetValues(typeof(SceneryArchetype)))
            {
                for (int v = 0; v < SceneryMeshes.VariantCount(arch); v++)
                {
                    Mesh m = Build(arch, v);
                    ulong mh = HashMesh(m);
                    unchecked { totalBuild = (totalBuild ^ mh) * FnvPrime; }
                }
            }

            ulong totalBare = FnvOffset;
            foreach (SceneryArchetype arch in new[] { SceneryArchetype.Broadleaf, SceneryArchetype.Birch, SceneryArchetype.Willow, SceneryArchetype.Umbrella })
            {
                for (int v = 0; v < SceneryMeshes.VariantCount(arch); v++)
                {
                    Mesh m = SceneryMeshes.BuildBare(arch, v);
                    _meshes.Add(m);
                    ulong mh = HashMesh(m);
                    unchecked { totalBare = (totalBare ^ mh) * FnvPrime; }
                }
            }

            ulong totalForm = FnvOffset;
            foreach (SceneryMeshes.Formation f in Enum.GetValues(typeof(SceneryMeshes.Formation)))
            {
                Mesh m = SceneryMeshes.BuildFormation(f, 42);
                _meshes.Add(m);
                ulong mh = HashMesh(m);
                unchecked { totalForm = (totalForm ^ mh) * FnvPrime; }
            }

            var bench = new[]
            {
                SceneryArchetype.Willow, SceneryArchetype.Pine, SceneryArchetype.Broadleaf,
                SceneryArchetype.Birch, SceneryArchetype.Conifer, SceneryArchetype.Tor,
                SceneryArchetype.TreeFern, SceneryArchetype.CaneClump, SceneryArchetype.PlumeGrass,
            };
            var sw = new System.Diagnostics.Stopwatch();
            var sb = new System.Text.StringBuilder();
            sb.Append($"V41-COLD-MESH-1 build={totalBuild:X16} bare={totalBare:X16} form={totalForm:X16}");
            foreach (SceneryArchetype arch in bench)
            {
                Mesh warm = Build(arch, 0);
                _ = warm;
                long b0 = GC.GetAllocatedBytesForCurrentThread();
                sw.Restart();
                Mesh m = Build(arch, 0);
                sw.Stop();
                long alloc = GC.GetAllocatedBytesForCurrentThread() - b0;
                sb.Append($" | {arch}:ms={sw.Elapsed.TotalMilliseconds:F2},B={alloc},v={m.vertexCount}");
            }
            Debug.Log(sb.ToString());
            Assert.That(totalBuild, Is.EqualTo(0xA70F4DC54FC2F819ul), "SceneryMeshes.Build digest must remain bit-identical");
            Assert.That(totalBare, Is.EqualTo(0xE3E2A13D4D89F84Eul), "SceneryMeshes.BuildBare digest must remain bit-identical");
            Assert.That(SceneryMeshes.FormationGeneratorVersion, Is.EqualTo(5));
            Assert.That(totalForm, Is.EqualTo(0x2A1A6EBD4C54CDCCul), "Weathered formation v5 digest must remain bit-identical");
        }
    }
}
