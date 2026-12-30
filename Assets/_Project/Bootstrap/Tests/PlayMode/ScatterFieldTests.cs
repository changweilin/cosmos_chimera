using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.Planet;
using Cosmimera.WorldGen;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.TestTools;

namespace Cosmimera.Bootstrap.Tests
{
    public sealed class ScatterFieldTests
    {
        private readonly List<GameObject> _roots = new List<GameObject>();
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private const string GrassRoot = "Scatter_TallGrass";

        [TestCase(2)]
        [TestCase(42)]
        [TestCase(103)]
        public void Shelf_has_a_solid_lip_above_a_clear_passage(int seed)
        {
            var go = new GameObject("Shelf");
            Mesh mesh = SceneryMeshes.BuildFormation(SceneryMeshes.Formation.Shelf, (ulong)seed);
            try
            {
                MeshCollider rock = go.AddComponent<MeshCollider>();
                rock.sharedMesh = mesh;
                Assert.That(mesh.triangles.Length / 3, Is.LessThanOrEqualTo(3840));
                Assert.IsFalse(rock.Raycast(new Ray(new Vector3(7, 2.9f, -10), Vector3.forward), out _, 20f));
                Assert.IsTrue(rock.Raycast(new Ray(new Vector3(8, 0, -2), Vector3.up), out var bottom, 12f));
                Assert.IsTrue(rock.Raycast(new Ray(new Vector3(8, 16, -2), Vector3.down), out var top, 12f));
                Assert.That(bottom.point.y, Is.GreaterThan(FloraRocksModularKit.RockShelfMinClearHeightM));
                Assert.That(top.point.y - bottom.point.y, Is.GreaterThan(1f));
            }
            finally
            {
                Object.Destroy(go);
                Object.Destroy(mesh);
            }
        }

        [Test]
        public void Arch_collision_leaves_a_walkable_opening_under_solid_stone()
        {
            var go = new GameObject("Arch");
            Mesh mesh = SceneryMeshes.BuildFormation(SceneryMeshes.Formation.Arch, 42);
            try
            {
                MeshCollider rock = go.AddComponent<MeshCollider>();
                rock.sharedMesh = mesh;
                for (int x = -1; x <= 1; x++)
                {
                    Assert.IsFalse(rock.Raycast(new Ray(new Vector3(x, 2f, -10f), Vector3.forward), out _, 20f));
                    Assert.IsTrue(rock.Raycast(new Ray(new Vector3(x, 2f, 0f), Vector3.up), out _, 10f));
                }
            }
            finally
            {
                Object.Destroy(go);
                Object.Destroy(mesh);
            }
        }

        // REQ: destructibles.md#碰撞 — grass, ferns, reeds and flower patches never block (ScatterItem.Blocks).
        private static bool IsSoft(string rootName) =>
            rootName == GrassRoot || rootName == "Scatter_Fern" || rootName == "Scatter_Reed" || rootName == "Scatter_Flowers";

        // Roots whose first material must not sway: rock, crystal and stiff-bodied plants.
        private static bool IsStill(string rootName) =>
            rootName == "Scatter_Rock" || rootName == "Scatter_Crystal" || rootName == "Scatter_Log" ||
            rootName == "Scatter_Cactus" || rootName == "Scatter_Mushroom" || rootName == "Scatter_Spire" ||
            rootName == "Scatter_OreVein";

        private ScatterField Field(float radius, float3 centre, float3 up, System.Func<float3, bool> isClear = null)
        {
            var root = new GameObject("scatter-test");
            _roots.Add(root);
            ScatterField field = root.AddComponent<ScatterField>();
            field.enabled = false;
            var config = new PlanetConfig(radius, centre);
            Shader shader = Shader.Find("Cosmimera/ToonOutlined");
            Assert.That(shader, Is.Not.Null);
            field.Configure(config, 12345, "verdant_planet", _ => 0f, null, () => config.ToWorld(up, 0f), shader, isClear);
            return field;
        }

        private static T Get<T>(ScatterField field, string name) => (T)typeof(ScatterField).GetField(name, Private).GetValue(field);

        private static void Call(ScatterField field, string method, object argument) =>
            typeof(ScatterField).GetMethod(method, Private).Invoke(field, new[] { argument });

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            foreach (GameObject root in _roots) Object.Destroy(root);
            _roots.Clear();
            yield return null;
        }

        [Test]
        public void Forest_floor_separates_tree_and_rock_contacts_and_clears_removed_stands()
        {
            var floor = new ForestFloor(Season.Autumn);
            var config = new PlanetConfig(640f, new float3(43, -21, 120));
            float3 focus = config.ToWorld(math.normalize(new float3(1, 1, -1)), 4f);
            try
            {
                floor.Add(1, focus, ScatterShape.Tree, 6f, false);
                floor.Add(2, focus, ScatterShape.Rock, 2f, false);
                floor.Refresh(focus, config);
                var mask = (Texture2D)Shader.GetGlobalTexture("_CosmiForestFloor");
                Color centre = mask.GetPixelBilinear(0.5f, 0.5f);
                Assert.That(centre.r, Is.GreaterThan(0.9f));
                Assert.That(centre.g, Is.GreaterThan(0.9f));
                Color fringe = mask.GetPixelBilinear(0.54f, 0.5f);
                Assert.That(fringe.r, Is.Zero);
                Assert.That(fringe.g, Is.Positive);
                floor.Remove(1);
                floor.Refresh(focus, config);
                Assert.That(mask.GetPixelBilinear(0.5f, 0.5f).g, Is.Zero);
                Assert.That(mask.GetPixelBilinear(0.5f, 0.5f).r, Is.Positive);
                floor.Remove(2);
                floor.Refresh(focus, config);
                Assert.That(mask.GetPixelBilinear(0.5f, 0.5f).r, Is.Zero);
                foreach (var shape in new[] { ScatterShape.OreVein, ScatterShape.Crystal })
                {
                    floor.Add(3, focus, shape, 2f, false);
                    floor.Refresh(focus, config);
                    Assert.That(mask.GetPixelBilinear(0.5f, 0.5f).r, Is.Positive);
                    Assert.That(floor.SampleCanopyAt(focus), Is.Zero);
                    floor.Remove(3);
                    floor.Refresh(focus, config);
                    Assert.That(mask.GetPixelBilinear(0.5f, 0.5f).r, Is.Zero);
                }
            }
            finally
            {
                floor.Release();
            }
            Assert.That(Shader.GetGlobalVector("_CosmiFloorOrigin").w, Is.Zero);
        }

        [Test]
        public void Forest_floor_profiles_crossing_the_three_metre_boundary()
        {
            var floor = new ForestFloor(Season.Summer);
            var config = new PlanetConfig(640f, float3.zero);
            float3 focus = config.ToWorld(new float3(0, 0, 1), 4f);
            float3 step = new float3(1, 0, 0);
            try
            {
                for (int x = -5; x <= 5; x++)
                    for (int y = -5; y <= 5; y++)
                        floor.Add(x * 11 + y, focus + new float3(x * 4, y * 4, 0), ScatterShape.Tree, 5f, false);
                floor.Refresh(focus, config);
                for (int i = 0; i < 60; i++) floor.Refresh(focus, config);
                Assert.That(floor.UploadCount, Is.EqualTo(1));
                float3 sample = focus - step * 16f;
                float Mask()
                {
                    Vector4 centre = Shader.GetGlobalVector("_CosmiFloorFocus");
                    Assert.That(centre.w, Is.Positive);
                    float d2 = math.distancesq(sample, new float3(centre.x, centre.y, centre.z));
                    return SampleFloorAt(sample).g * (1f - math.smoothstep(256f, 576f, d2));
                }
                floor.Refresh(focus + step * 2.99f, config);
                float before = Mask();
                floor.Refresh(focus + step * 3.01f, config);
                float jump = math.abs(Mask() - before);
                var watch = System.Diagnostics.Stopwatch.StartNew();
                for (int i = 0; i < 100; i++) floor.Refresh(focus + step * (i % 2 * 3.01f), config);
                watch.Stop();
                Debug.Log($"V05 idle=1 crossingDelta={jump:F5} uploads={floor.UploadCount} refreshMs={watch.Elapsed.TotalMilliseconds / 100:F4}");
                Assert.That(floor.UploadCount, Is.EqualTo(102));
                Assert.That(jump, Is.LessThan(0.01f));
                floor.Add(0, focus, ScatterShape.Tree, 5f, false);
                floor.Add(500, focus + step * 40f, ScatterShape.Tree, 5f, false);
                floor.Refresh(focus + step * 3.01f, config);
                Assert.That(floor.UploadCount, Is.EqualTo(102));
            }
            finally { floor.Release(); }
        }

        private static Color SampleFloorAt(float3 worldPos)
        {
            var mask = (Texture2D)Shader.GetGlobalTexture("_CosmiForestFloor");
            Assert.That(mask, Is.Not.Null, "_CosmiForestFloor should be bound");
            Vector4 origin = Shader.GetGlobalVector("_CosmiFloorOrigin");
            Vector4 east = Shader.GetGlobalVector("_CosmiFloorEast");
            Vector4 north = Shader.GetGlobalVector("_CosmiFloorNorth");
            float3 delta = worldPos - new float3(origin.x, origin.y, origin.z);
            float u = math.dot(delta, new float3(east.x, east.y, east.z)) + 0.5f;
            float v = math.dot(delta, new float3(north.x, north.y, north.z)) + 0.5f;
            return mask.GetPixelBilinear(u, v);
        }

        [Test]
        public void Forest_floor_skips_small_moves_and_recenters_cleanly_past_threshold()
        {
            var floor = new ForestFloor(Season.Summer);
            var config = new PlanetConfig(640f, new float3(10f, -5f, 30f));
            float3 up = math.normalize(new float3(0.4f, 0.9f, -0.2f));
            PlanetFrame frame = PlanetFrame.FromUp(up);
            float3 focus = config.ToWorld(up, 2f);
            float3 treePos = focus + frame.East * 6f;
            try
            {
                floor.Add(1, treePos, ScatterShape.Tree, 6f, false);
                floor.Refresh(focus, config);
                Assert.That(floor.UploadCount, Is.EqualTo(1));
                Assert.That(SampleFloorAt(treePos).r, Is.GreaterThan(0.9f));

                // Sub-3 m move with no stand changes must not re-upload.
                floor.Refresh(focus + frame.North * 2.5f, config);
                Assert.That(floor.UploadCount, Is.EqualTo(1));

                // Move > 3 m: re-centers and keeps peak contact at exact shader UV.
                float3 moved = focus + frame.East * 5f;
                floor.Refresh(moved, config);
                Assert.That(floor.UploadCount, Is.EqualTo(2));
                Vector4 origin = Shader.GetGlobalVector("_CosmiFloorOrigin");
                Assert.That(Vector3.Distance(new Vector3(origin.x, origin.y, origin.z), (Vector3)moved), Is.LessThan(0.01f));
                Assert.That(SampleFloorAt(treePos).r, Is.GreaterThan(0.9f));
                Assert.That(SampleFloorAt(treePos).g, Is.GreaterThan(0.9f));
            }
            finally
            {
                floor.Release();
            }
        }

        [Test]
        public void Forest_floor_keeps_peak_contact_without_drift_on_steep_slopes()
        {
            var floor = new ForestFloor(Season.Spring);
            var config = new PlanetConfig(640f, float3.zero);
            float3 up = math.normalize(new float3(0.2f, 0.95f, 0.1f));
            PlanetFrame frame = PlanetFrame.FromUp(up);
            float3 focus = config.ToWorld(up, 0f);
            float3 highTree = config.ToWorld(math.normalize(up + frame.East * (10f / 640f)), 8f);
            float3 lowTree = config.ToWorld(math.normalize(up - frame.East * (10f / 640f)), -8f);
            try
            {
                floor.Add(1, highTree, ScatterShape.Tree, 6f, false);
                floor.Add(2, lowTree, ScatterShape.Tree, 6f, false);
                floor.Refresh(focus, config);
                Assert.That(SampleFloorAt(highTree).r, Is.GreaterThan(0.9f), "up-slope contact peak");
                Assert.That(SampleFloorAt(lowTree).r, Is.GreaterThan(0.9f), "down-slope contact peak");
                Assert.That(SampleFloorAt(focus).r, Is.Zero, "mid-slope between trees stays clear");
            }
            finally
            {
                floor.Release();
            }
        }

        [UnityTest]
        public IEnumerator Forest_floor_clears_removed_and_detached_trees_on_live_scatter_field()
        {
            float3 up = math.normalize(new float3(0f, 1f, 0.2f));
            var config = new PlanetConfig(640f, float3.zero);
            var planner = new Cosmimera.WorldGen.ScatterPlanner(config, 12345, "verdant_planet", _ => 0f, null, null,
                _ => 0.8f, (d, roll) => ScatterBiomes.BiomeOf("forest"));
            var destroyed = new HashSet<long>();
            var root = new GameObject("floor-live-test");
            _roots.Add(root);
            ScatterField field = root.AddComponent<ScatterField>();
            field.Configure(config, planner, "verdant_planet", () => config.ToWorld(up, 0f),
                Shader.Find("Cosmimera/ToonOutlined"), destroyed.Contains);
            yield return null;
            yield return null;

            var items = new List<(long key, float3 pos, ScatterShape shape, float size)>();
            field.CopyLiveItemsForTests(items);
            var trees = items.FindAll(i => i.shape == ScatterShape.Tree && math.distance(i.pos, config.ToWorld(up, 0f)) < 20f);
            Assert.That(trees.Count, Is.GreaterThanOrEqualTo(2), "need two trees near focus to test Remove and Detach");

            var removed = trees[0];
            var detached = trees[1];
            int standsBefore = field.ForestFloorStandCountForTests;
            Assert.That(SampleFloorAt(removed.pos).r, Is.GreaterThan(0.5f));
            Assert.That(SampleFloorAt(detached.pos).r, Is.GreaterThan(0.5f));

            destroyed.Add(removed.key);
            field.Remove(removed.key);
            GameObject detachedGo = field.Detach(detached.key);
            if (detachedGo != null) _roots.Add(detachedGo);
            yield return null;
            yield return null;

            Assert.That(field.ForestFloorStandCountForTests, Is.EqualTo(standsBefore - 2));
            // Verify no surviving overlapping stand masks the cleared spot.
            bool removedCovered = items.Exists(i => i.key != removed.key && i.key != detached.key &&
                math.distance(i.pos, removed.pos) < math.max(1f, i.size * 0.7f));
            bool detachedCovered = items.Exists(i => i.key != removed.key && i.key != detached.key &&
                math.distance(i.pos, detached.pos) < math.max(1f, i.size * 0.7f));
            if (!removedCovered) Assert.That(SampleFloorAt(removed.pos).r, Is.Zero, "removed tree shadow cleared");
            if (!detachedCovered) Assert.That(SampleFloorAt(detached.pos).r, Is.Zero, "detached tree shadow cleared");
        }

        [UnityTest]
        public IEnumerator Forest_floor_survives_overlapping_planet_switch_and_disable_reenable()
        {
            float3 upA = math.normalize(new float3(0.3f, 0.9f, 0.2f));
            float3 upB = math.normalize(new float3(-0.4f, 0.8f, -0.3f));
            ScatterField fieldA = Field(640f, float3.zero, upA);
            fieldA.enabled = true;
            yield return null;
            yield return null;
            Texture texA = Shader.GetGlobalTexture("_CosmiForestFloor");
            Assert.That(texA, Is.Not.Null);
            Assert.That(Shader.GetGlobalVector("_CosmiFloorOrigin").w, Is.GreaterThan(0f));

            // Disable -> release globals; re-enable -> re-stamp live stands.
            int stands = fieldA.ForestFloorStandCountForTests;
            Assert.That(stands, Is.GreaterThan(0));
            fieldA.enabled = false;
            Assert.That(Shader.GetGlobalVector("_CosmiFloorOrigin").w, Is.Zero);
            Assert.That(Shader.GetGlobalTexture("_CosmiForestFloor"), Is.Null);
            fieldA.enabled = true;
            yield return null;
            yield return null;
            Assert.That(Shader.GetGlobalVector("_CosmiFloorOrigin").w, Is.GreaterThan(0f));
            Assert.That(Shader.GetGlobalTexture("_CosmiForestFloor"), Is.Not.Null);
            Assert.That(fieldA.ForestFloorStandCountForTests, Is.EqualTo(stands));

            // Overlapping planet switch: destroying A must not clear B's globals.
            ScatterField fieldB = Field(640f, new float3(2000f, 0f, 0f), upB);
            fieldB.enabled = true;
            yield return null;
            yield return null;
            Texture texB = Shader.GetGlobalTexture("_CosmiForestFloor");
            Assert.That(texB, Is.Not.Null);
            Assert.That(texB, Is.Not.SameAs(texA));

            Object.Destroy(fieldA.gameObject);
            yield return null;
            Assert.That(Shader.GetGlobalVector("_CosmiFloorOrigin").w, Is.GreaterThan(0f));
            Assert.That(Shader.GetGlobalTexture("_CosmiForestFloor"), Is.SameAs(texB));

            // Disabling B then destroying it must leave no leaked global residue.
            fieldB.enabled = false;
            Object.Destroy(fieldB.gameObject);
            yield return null;
            Assert.That(Shader.GetGlobalVector("_CosmiFloorOrigin").w, Is.Zero);
            Assert.That(Shader.GetGlobalTexture("_CosmiForestFloor"), Is.Null);
        }

        [TestCase(1f, 1f, 0f)]
        [TestCase(1f, 1f, 1f)]
        [TestCase(0.01f, 1f, 0f)]
        public void Forest_floor_stamps_across_cube_face_seams_corners_and_poles(float x, float y, float z)
        {
            float3 up = math.normalize(new float3(x, y, z));
            var config = new PlanetConfig(640f, float3.zero);
            var planner = new Cosmimera.WorldGen.ScatterPlanner(config, 12345, "verdant_planet", _ => 0f, null, null,
                _ => 0.8f, (d, roll) => ScatterBiomes.BiomeOf("forest"));
            var root = new GameObject($"floor-seam-{x}-{y}-{z}");
            _roots.Add(root);
            ScatterField field = root.AddComponent<ScatterField>();
            field.enabled = false;
            field.Configure(config, planner, "verdant_planet", () => config.ToWorld(up, 0f),
                Shader.Find("Cosmimera/ToonOutlined"), null);
            Call(field, "Refresh", config.ToWorld(up, 0f));
            field.SendMessage("LateUpdate");

            var items = new List<(long key, float3 pos, ScatterShape shape, float size)>();
            field.CopyLiveItemsForTests(items);
            int checkedTrees = 0;
            float3 focus = config.ToWorld(up, 0f);
            foreach (var item in items)
            {
                if (item.shape != ScatterShape.Tree || math.distance(item.pos, focus) > 18f) continue;
                Assert.That(SampleFloorAt(item.pos).r, Is.GreaterThan(0.5f), $"tree {item.key} at seam ({x},{y},{z})");
                checkedTrees++;
            }

            Assert.That(checkedTrees, Is.GreaterThan(0), $"expected trees near ({x},{y},{z})");
        }

#if UNITY_EDITOR
        [UnityTest]
        [Timeout(180000)]
        public IEnumerator Forest_floor_tracks_run_session_enable_disable_and_destroy()
        {
            const string Copy = "Assets/_Project/Data/Copy/";
            const string Shaders = "Assets/_Project/Art/Shaders/";
            var db = UnityEditor.AssetDatabase.LoadAssetAtPath<Cosmimera.GameData.GameDatabase>("Assets/_Project/Data/GameDatabase.asset");
            var wild = new List<Cosmimera.GameData.CreatureDef>();
            var party = new List<Cosmimera.GameData.CreatureDef>();
            Cosmimera.GameData.PlanetTypeDef type = null;
            foreach (Cosmimera.GameData.GameDef d in db.All)
            {
                if (d is Cosmimera.GameData.CreatureDef c) (c.LineId.StartsWith("starter_") ? party : wild).Add(c);
                else if (d is Cosmimera.GameData.PlanetTypeDef t && t.Id == "verdant_planet") type = t;
            }
            party.RemoveAll(c => c.Stage != Cosmimera.GameData.CreatureStage.Adult);
            string balanceJson = UnityEditor.AssetDatabase.LoadAssetAtPath<TextAsset>(Copy + "balance.json").text;
            var progression = Cosmimera.Creatures.Progression.FromJson(balanceJson);
            var copy = new DemoCopy("zh-TW",
                UnityEditor.AssetDatabase.LoadAssetAtPath<TextAsset>(Copy + "strings.json").text,
                UnityEditor.AssetDatabase.LoadAssetAtPath<TextAsset>(Copy + "names.json").text,
                UnityEditor.AssetDatabase.LoadAssetAtPath<TextAsset>(Copy + "affixes.json").text,
                UnityEditor.AssetDatabase.LoadAssetAtPath<TextAsset>(Copy + "region-themes.json").text,
                UnityEditor.AssetDatabase.LoadAssetAtPath<TextAsset>(Copy + "quest-templates.json").text,
                UnityEditor.AssetDatabase.LoadAssetAtPath<TextAsset>(Copy + "boss-epithets.json").text);

            var session = new GameObject("RunFloorLifecycle").AddComponent<RunSession>();
            _roots.Add(session.gameObject);
            session.Configure(copy, Cosmimera.Combat.CombatBalance.FromJson(balanceJson),
                UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.InputSystem.InputActionAsset>("Assets/_Project/Settings/Input/InputSystem_Actions.inputactions"),
                UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Bootstrap/SandboxTerrain.mat"),
                new RunSetup
                {
                    PlanetType = type, Seed = 2026, Season = Season.Summer, Radius = 640f, BossStage = Cosmimera.GameData.CreatureStage.Adult,
                    Party = party, PartyIds = System.Linq.Enumerable.ToList(System.Linq.Enumerable.Range(1, party.Count)),
                    PartyExp = System.Linq.Enumerable.ToList(System.Linq.Enumerable.Repeat(progression.XpThreshold(progression.StarterLevel), party.Count)),
                    Progression = progression,
                    Materials = Cosmimera.Creatures.MaterialDrops.FromJson(balanceJson),
                    EnvMaterials = Cosmimera.Combat.EnvMaterials.FromJson(UnityEditor.AssetDatabase.LoadAssetAtPath<TextAsset>(Copy + "env-materials.json").text),
                }, wild, _ => { },
                UnityEditor.AssetDatabase.LoadAssetAtPath<Shader>(Shaders + "ToonTerrain.shader"),
                UnityEditor.AssetDatabase.LoadAssetAtPath<Shader>(Shaders + "ToonOutlined.shader"),
                UnityEditor.AssetDatabase.LoadAssetAtPath<Shader>(Shaders + "Stars.shader"),
                new SceneryShaders(
                    UnityEditor.AssetDatabase.LoadAssetAtPath<Shader>(Shaders + "ToonSky.shader"),
                    UnityEditor.AssetDatabase.LoadAssetAtPath<Shader>(Shaders + "ToonGrass.shader"),
                    UnityEditor.AssetDatabase.LoadAssetAtPath<Shader>(Shaders + "ToonWater.shader"),
                    UnityEditor.AssetDatabase.LoadAssetAtPath<Shader>(Shaders + "ToonScenery.shader")));
            float deadline = Time.realtimeSinceStartup + 60f;
            while (!session.StartedForTests && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(session.StartedForTests, Is.True);
            yield return null;
            yield return null;

            ScatterField scatter = session.GetComponent<ScatterField>();
            Assert.That(scatter, Is.Not.Null);
            Assert.That(Shader.GetGlobalVector("_CosmiFloorOrigin").w, Is.GreaterThan(0f));
            scatter.enabled = false;
            Assert.That(Shader.GetGlobalVector("_CosmiFloorOrigin").w, Is.Zero);
            scatter.enabled = true;
            yield return null;
            yield return null;
            Assert.That(Shader.GetGlobalVector("_CosmiFloorOrigin").w, Is.GreaterThan(0f));

            Object.Destroy(session.gameObject);
            _roots.Remove(session.gameObject);
            yield return null;
            Assert.That(Shader.GetGlobalVector("_CosmiFloorOrigin").w, Is.Zero);
            Assert.That(Shader.GetGlobalTexture("_CosmiForestFloor"), Is.Null);
        }
#endif

        [TestCase(320f)]
        [TestCase(640f)]
        [TestCase(1280f)]
        public void All_cell_centres_in_cap_and_legacy_sampled_cells_are_enumerated_at_every_seam_and_corner(float radius)
        {
            ScatterField field = Field(radius, float3.zero, new float3(1, 0, 0));
            int n = Get<int>(field, "_cellsPerFace");
            for (int f = 0; f < 6; f++)
            {
                for (int edge = 0; edge < 4; edge++)
                {
                    foreach (float along in new[] { -1f, -0.37f, 0f, 0.63f, 1f })
                    {
                        float u = edge < 2 ? (edge == 0 ? -1f : 1f) : along;
                        float v = edge < 2 ? along : (edge == 2 ? -1f : 1f);
                        float3 up = CubeSphere.FaceToDirection((CubeFace)f, u, v);
                        Call(field, "CollectCells", up);
                        HashSet<long> wanted = Get<HashSet<long>>(field, "_wanted");
                        // Exhaustive six-face oracle is independent of the production projection/range bounds.
                        double limit = System.Math.Cos(90.0 / radius);
                        for (int g = 0; g < 6; g++)
                        {
                            for (int j = 0; j < n; j++)
                            {
                                for (int i = 0; i < n; i++)
                                {
                                    float3 d = CubeSphere.FaceToDirection((CubeFace)g, -1f + 2f * (i + 0.5f) / n,
                                        -1f + 2f * (j + 0.5f) / n);
                                    if (math.dot(up, d) >= limit)
                                        Assert.That(wanted.Contains(((long)g * n + j) * n + i), Is.True,
                                            $"R={radius} face={f} edge={edge} along={along}: missing {g}/{i}/{j}");
                                }
                            }
                        }

                        foreach (long key in LegacyKeys(up, radius, n))
                            Assert.That(wanted.Contains(key), Is.True, "previously visible cell must stay visible");
                        Assert.That(wanted.Count, Is.LessThan(6 * n * n), "must remain a local stream");
                    }
                }
            }
        }

        [Test]
        public void Blocked_ground_only_removes_items_and_leaves_the_rest_unchanged()
        {
            float3 up = math.normalize(new float3(0f, 1f, 0.2f));
            ScatterField open = Field(640f, float3.zero, up);
            ScatterField blocked = Field(640f, float3.zero, up, d => d.x > 0f);
            float3 focus = new PlanetConfig(640f, float3.zero).ToWorld(up, 0f);
            Call(open, "Refresh", focus);
            Call(blocked, "Refresh", focus);
            SortedDictionary<long, string> all = Snapshot(open);
            SortedDictionary<long, string> kept = Snapshot(blocked);
            int removed = 0;
            int survived = 0;
            foreach (var pair in Get<Dictionary<long, List<GameObject>>>(open, "_live"))
            {
                foreach (GameObject root in pair.Value)
                {
                    if (root.transform.position.x > 0f) survived++;
                    else removed++;
                }
            }

            Assert.That(removed, Is.GreaterThan(0), "fixture must straddle the blocked half");
            Assert.That(survived, Is.GreaterThan(0), "fixture must straddle the blocked half");
            Assert.That(blocked.LiveCount, Is.EqualTo(survived));
            foreach (var pair in kept)
            {
                if (pair.Value.Length > 0) Assert.That(all[pair.Key], Is.EqualTo(pair.Value), $"cell {pair.Key}");
            }
        }

        [UnityTest]
        public IEnumerator A_removed_item_is_gone_and_never_streams_back()
        {
            float3 up = math.normalize(new float3(0f, 1f, 0.2f));
            var config = new PlanetConfig(640f, float3.zero);
            var planner = new Cosmimera.WorldGen.ScatterPlanner(config, 12345, "verdant_planet", _ => 0f, null, null);
            var destroyed = new HashSet<long>();
            var root = new GameObject("scatter-remove-test");
            _roots.Add(root);
            ScatterField field = root.AddComponent<ScatterField>();
            field.enabled = false;
            field.Configure(config, planner, "verdant_planet", () => config.ToWorld(up, 0f),
                Shader.Find("Cosmimera/ToonOutlined"), destroyed.Contains);
            Call(field, "Refresh", config.ToWorld(up, 0f));
            yield return null;
            long key = -1;
            foreach (var pair in Get<Dictionary<long, List<GameObject>>>(field, "_live"))
            {
                if (pair.Value.Count > 0 && !IsSoft(pair.Value[0].name)) { key = pair.Key; break; }
            }

            Assert.That(key, Is.GreaterThanOrEqualTo(0));
            GameObject item = Get<Dictionary<long, List<GameObject>>>(field, "_live")[key][0];
            Assert.That(item.GetComponentsInChildren<Collider>().Length, Is.EqualTo(1), "only the trunk/body collides");
            int before = field.LiveCount;
            destroyed.Add(key);
            field.Remove(key);
            yield return null;
            Assert.That(item == null, Is.True);
            Assert.That(field.LiveCount, Is.EqualTo(before - 1));
            Call(field, "Refresh", config.ToWorld(-up, 0f));
            Call(field, "Refresh", config.ToWorld(up, 0f));
            Assert.That(field.LiveCount, Is.EqualTo(before - 1), "a destroyed item never streams back");
        }

#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator Baked_willow_survives_run_teardown_and_does_not_replace_winter_meshes()
        {
            var host = new GameObject("baked-canopy");
            _roots.Add(host);
            var bank = host.AddComponent<SceneryMeshBank>();
            const SceneryArchetype willow = SceneryArchetype.Willow;
            bank.Bake(willow);
            try
            {
                var field = Field(640f, float3.zero, new float3(0, 0, 1));
                var lookup = typeof(ScatterField).GetMethod("MeshForVariant", Private);
                var foliage = bank.Lookup(willow, 6);
                Assert.That(lookup.Invoke(field, new object[] { willow, 6, false }), Is.SameAs(foliage));
                Assert.That(Get<Dictionary<int, Mesh>>(field, "_meshes"), Is.Empty);
                var winter = (Mesh)lookup.Invoke(field, new object[] { willow, 6, true });
                Assert.That(winter.subMeshCount, Is.EqualTo(1));
                Object.Destroy(field.gameObject);
                yield return null;
                yield return null;
                Assert.That(foliage != null, Is.True);
                Assert.That(winter == null, Is.True);
            }
            finally
            {
                for (int i = 0; i < SceneryMeshes.VariantCount(willow); i++) Object.Destroy(bank.Lookup(willow, i));
            }
        }
#endif

        [UnityTest]
        public IEnumerator Landing_canopy_warms_at_most_one_mesh_per_frame_without_spawning_extra_objects()
        {
            var config = new PlanetConfig(640f, float3.zero);
            float3 focus = config.ToWorld(math.normalize(new float3(0f, 1f, 0.2f)), 0f);
            var root = new GameObject("landing-canopy");
            _roots.Add(root);
            var field = root.AddComponent<ScatterField>();
            field.Configure(config, 12345, "verdant_planet", _ => 0f, null, () => focus,
                Shader.Find("Cosmimera/ToonOutlined"), null, Shader.Find("Cosmimera/ToonScenery"));
            yield return null;

            var queue = Get<Queue<long>>(field, "_warmCanopy");
            var meshes = Get<Dictionary<int, Mesh>>(field, "_meshes");
            int live = field.LiveCount;
            int children = root.transform.childCount;
            int initial = meshes.Count;
            Assert.That(queue.Count, Is.Positive);
            while (queue.Count > 0)
            {
                int pending = queue.Count;
                int before = meshes.Count;
                yield return null;
                Assert.That(queue.Count, Is.LessThan(pending));
                Assert.That(meshes.Count - before, Is.InRange(0, 1));
                Assert.That(field.LiveCount, Is.EqualTo(live));
                Assert.That(root.transform.childCount, Is.EqualTo(children));
            }
            Assert.That(meshes.Count, Is.GreaterThan(initial));
        }

        [UnityTest]
        public IEnumerator Local_prewarm_skips_wanted_cells_and_warms_only_active_archetype_variants()
        {
            var config = new PlanetConfig(640f, float3.zero);
            float3 focus = config.ToWorld(math.normalize(new float3(0f, 1f, 0.2f)), 0f);
            var root = new GameObject("local-prewarm-variants");
            _roots.Add(root);
            var field = root.AddComponent<ScatterField>();
            field.Configure(config, 12345, "verdant_planet", _ => 0f, null, () => focus,
                Shader.Find("Cosmimera/ToonOutlined"), null, Shader.Find("Cosmimera/ToonScenery"));
            yield return null;

            var wanted = Get<HashSet<long>>(field, "_wanted");
            var warmCanopy = Get<Queue<long>>(field, "_warmCanopy");
            var warmVariants = Get<Queue<(SceneryArchetype archetype, int variant, bool bare)>>(field, "_warmVariants");
            var meshes = Get<Dictionary<int, Mesh>>(field, "_meshes");
            int live = field.LiveCount;
            int children = root.transform.childCount;

            Assert.That(warmCanopy.Count, Is.Positive);
            foreach (long key in warmCanopy)
            {
                Assert.That(wanted.Contains(key), Is.False, "outer-ring warm queue must exclude already-wanted live cells");
            }

            while (warmCanopy.Count > 0)
            {
                int before = meshes.Count;
                yield return null;
                Assert.That(meshes.Count - before, Is.InRange(0, 1));
                Assert.That(field.LiveCount, Is.EqualTo(live));
                Assert.That(root.transform.childCount, Is.EqualTo(children));
            }

            Assert.That(warmVariants.Count, Is.Positive, "expected missing variants of active local archetypes to be queued");
            int variantDrains = 0;
            while (warmVariants.Count > 0 && variantDrains < 64)
            {
                int before = meshes.Count;
                yield return null;
                Assert.That(meshes.Count - before, Is.InRange(0, 1));
                Assert.That(field.LiveCount, Is.EqualTo(live));
                Assert.That(root.transform.childCount, Is.EqualTo(children));
                variantDrains++;
            }

            Assert.That(warmVariants.Count, Is.Zero, "queued variants should drain cleanly");
            for (int v = 0; v < SceneryMeshes.VariantCount(SceneryArchetype.Baobab); v++)
            {
                Assert.That(meshes.ContainsKey((int)SceneryArchetype.Baobab * 32 + v), Is.False, "must not warm unused Baobab biome");
                Assert.That(meshes.ContainsKey((int)SceneryArchetype.Cactus * 32 + v), Is.False, "must not warm unused Cactus biome");
            }
        }

        [UnityTest]
        public IEnumerator Scenery_shader_draws_wind_ready_meshes_and_keeps_one_collider_per_item()
        {
            float3 up = math.normalize(new float3(0f, 1f, 0.2f));
            var config = new PlanetConfig(640f, float3.zero);
            var root = new GameObject("scatter-scenery-test");
            _roots.Add(root);
            ScatterField field = root.AddComponent<ScatterField>();
            field.enabled = false;
            Shader scenery = Shader.Find("Cosmimera/ToonScenery");
            Assert.That(scenery, Is.Not.Null);
            Assert.That(scenery.isSupported, Is.True, "ToonScenery must compile");
            field.Configure(config, 12345, "verdant_planet", _ => 0f, null, () => config.ToWorld(up, 0f),
                Shader.Find("Cosmimera/ToonOutlined"), null, scenery);
            Call(field, "Refresh", config.ToWorld(up, 0f));
            yield return null;
            int trees = 0, rocks = 0, grass = 0;
            foreach (var pair in Get<Dictionary<long, List<GameObject>>>(field, "_live"))
            {
                foreach (GameObject item in pair.Value)
                {
                    // REQ: destructibles.md#碰撞 — grass never blocks the character; everything else has one body.
                    if (item.name == GrassRoot) grass++;
                    Assert.That(item.GetComponentsInChildren<Collider>().Length, Is.EqualTo(IsSoft(item.name) ? 0 : 1), item.name);
                    MeshRenderer renderer = item.GetComponentInChildren<MeshRenderer>();
                    Mesh mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                    Assert.That(renderer.sharedMaterials.Length, Is.EqualTo(mesh.subMeshCount), "one material per sub-mesh");
                    foreach (Material m in renderer.sharedMaterials) Assert.That(m.shader, Is.SameAs(scenery));
                    if (item.name == "Scatter_Tree") trees++;
                    if (item.name == "Scatter_Rock") rocks++;
                    Assert.That(renderer.sharedMaterials[0].GetFloat("_Sway") > 0f, Is.EqualTo(!IsStill(item.name)),
                        item.name + ": plants sway, rocks and stiff bodies do not");
                }
            }

            Assert.That(trees, Is.GreaterThan(0));
            Assert.That(rocks, Is.GreaterThan(0));
            Assert.That(grass, Is.GreaterThan(0), "flat ground is lowland: tall grass grows there");
            Assert.That(Get<Dictionary<int, Mesh>>(field, "_meshes").Count, Is.LessThan(trees + rocks), "meshes are shared");
        }

        [UnityTest]
        public IEnumerator Seasons_recolour_the_same_items_and_never_change_what_blocks()
        {
            // REQ: planet-world.md#季節 — the season is appearance here: items and colliders are the same in all four.
            float3 up = math.normalize(new float3(0f, 1f, 0.2f));
            var config = new PlanetConfig(640f, float3.zero);
            Shader scenery = Shader.Find("Cosmimera/ToonScenery");
            Assert.That(scenery, Is.Not.Null);
            int items = -1, colliders = -1;
            var palettes = new List<HashSet<Color>>();
            foreach (Cosmimera.WorldGen.Season season in System.Enum.GetValues(typeof(Cosmimera.WorldGen.Season)))
            {
                var root = new GameObject("scatter-season-" + season);
                _roots.Add(root);
                ScatterField field = root.AddComponent<ScatterField>();
                field.enabled = false;
                field.Configure(config, 12345, "verdant_planet", _ => 0f, null, () => config.ToWorld(up, 0f),
                    Shader.Find("Cosmimera/ToonOutlined"), null, scenery, season);
                Call(field, "Refresh", config.ToWorld(up, 0f));
                yield return null;
                int n = 0, c = 0;
                var colours = new HashSet<Color>();
                foreach (var pair in Get<Dictionary<long, List<GameObject>>>(field, "_live"))
                {
                    foreach (GameObject item in pair.Value)
                    {
                        n++;
                        c += item.GetComponentsInChildren<Collider>().Length;
                        MeshRenderer renderer = item.GetComponentInChildren<MeshRenderer>();
                        Assert.That(renderer.sharedMaterials.Length,
                            Is.EqualTo(renderer.GetComponent<MeshFilter>().sharedMesh.subMeshCount), season + " " + item.name);
                        foreach (Material m in renderer.sharedMaterials)
                        {
                            colours.Add(m.GetColor("_BaseColor"));
                            colours.Add(m.GetColor("_Accent"));
                        }
                    }
                }

                Assert.That(n, Is.GreaterThan(0));
                if (items < 0)
                {
                    items = n;
                    colliders = c;
                }

                Assert.That(n, Is.EqualTo(items), season + ": same items in every season");
                Assert.That(c, Is.EqualTo(colliders), season + ": same colliders in every season");
                foreach (HashSet<Color> other in palettes)
                {
                    Assert.That(colours.SetEquals(other), Is.False, season + " must not look like another season");
                }

                palettes.Add(colours);
                Object.Destroy(root);
                yield return null;
            }

            var bad = new GameObject("scatter-season-bad");
            _roots.Add(bad);
            ScatterField invalid = bad.AddComponent<ScatterField>();
            invalid.enabled = false;
            Assert.Throws<Cosmimera.Core.Contracts.ContractException>(() => invalid.Configure(config, 12345, "verdant_planet",
                _ => 0f, null, () => config.ToWorld(up, 0f), Shader.Find("Cosmimera/ToonOutlined"), null, scenery,
                (Cosmimera.WorldGen.Season)7));
        }

        [UnityTest]
        public IEnumerator Capture_scenery_lineup_when_requested()
        {
            if (System.Environment.GetEnvironmentVariable("COSMIMERA_CAPTURE") != "1")
            {
                Assert.Ignore("visual proof only: set COSMIMERA_CAPTURE=1 and run without -nographics");
            }

            var stage = new GameObject("scenery-lineup");
            _roots.Add(stage);
            Shader scenery = Shader.Find("Cosmimera/ToonScenery");
            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.transform.SetParent(stage.transform, false);
            ground.transform.localPosition = new Vector3(0f, 0f, 680f);
            ground.transform.localScale = new Vector3(40f, 1f, 150f);
            ground.GetComponent<Renderer>().sharedMaterial =
                PlanetLook.SceneryMaterial(scenery, new Color(0.43f, 0.69f, 0.29f), Color.white, 0f, 0f, 0f, 0f);
            var sun = new GameObject("sun").AddComponent<Light>();
            sun.transform.SetParent(stage.transform, false);
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;
            sun.intensity = 1.2f;
            sun.color = new Color(1f, 0.96f, 0.88f);
            sun.transform.rotation = Quaternion.Euler(42f, -35f, 0f);
            RenderSettings.ambientLight = new Color(0.55f, 0.78f, 0.94f) * 0.6f;

            (SceneryArchetype archetype, float size, Color color, Color accent, Color top, float glow)[] rows =
            {
                (SceneryArchetype.Broadleaf, 6f, Hex(0x3F7F36), Hex(0x6B4A2B), Hex(0x9CBF4A), 0f),
                (SceneryArchetype.Conifer, 6f, Hex(0x3F7F36), Hex(0x6B4A2B), Hex(0x9CBF4A), 0f),
                (SceneryArchetype.Umbrella, 6f, Hex(0x8A6AC8), Hex(0x3E3050), Hex(0xD0A8F0), 0f),
                (SceneryArchetype.Boulder, 2.2f, Hex(0x6E6A62), Hex(0x6E6A62), Hex(0x5E8A3A), 0f),
                (SceneryArchetype.CrystalCluster, 3.5f, Hex(0xFF8A1E), Hex(0xFF8A1E), Hex(0xFFE08A), 0.9f),
                (SceneryArchetype.Shrub, 1.6f, Hex(0x4C8A3A), Hex(0x5A4630), Hex(0xA8C858), 0f),
                (SceneryArchetype.CaneClump, 2.6f, Hex(0x6FA03C), Hex(0x9DB45A), Hex(0xC4D878), 0f),
                (SceneryArchetype.PlumeGrass, 2f, Hex(0x7FA04A), Hex(0x7FA04A), Hex(0xEFE6CF), 0f),
                // From here on: accent = sub-mesh 0's colour, color = sub-mesh 1's (or the only one's), top = its accent.
                (SceneryArchetype.Snag, 5f, Hex(0x827062), Hex(0x827062), Hex(0x6B4A2B), 0f),
                (SceneryArchetype.Log, 3.5f, Hex(0x60432A), Hex(0x60432A), Hex(0x5E8A3A), 0f),
                (SceneryArchetype.SwampTree, 6f, Hex(0x436D38), Hex(0x563B22), Hex(0x9BB95C), 0f),
                (SceneryArchetype.Cactus, 3f, Hex(0xF06A9A), Hex(0x478440), Hex(0xFFE070), 0f),
                (SceneryArchetype.Mushroom, 4f, Hex(0xC8402A), Hex(0xD5C6AA), Hex(0xF8F0E0), 0f),
                (SceneryArchetype.Spire, 5f, Hex(0xADA795), Hex(0xADA795), Hex(0x5E8A3A), 0f),
                (SceneryArchetype.Columns, 4f, Hex(0x48474B), Hex(0x48474B), Hex(0x5E8A3A), 0f),
                (SceneryArchetype.Outcrop, 1.8f, Hex(0xFFC830), Hex(0x938979), Hex(0xFFF2A0), 0.15f),
                (SceneryArchetype.Fern, 1.2f, Hex(0x458438), Hex(0x458438), Hex(0x9CBF4A), 0f),
                (SceneryArchetype.Reed, 2f, Hex(0x6A4A2A), Hex(0x789E4F), Hex(0x9A7A4A), 0f),
                (SceneryArchetype.FlowerPatch, 1.2f, Hex(0xF06A9A), Hex(0x4C8A3A), Hex(0xFFE070), 0f),
                (SceneryArchetype.Birch, 6f, Hex(0x5E9A40), Hex(0xD8D4C8), Hex(0xB8D068), 0f),
                (SceneryArchetype.Willow, 6f, Hex(0x5A8E40), Hex(0x5A4030), Hex(0xB0C878), 0f),
                (SceneryArchetype.Pine, 6f, Hex(0x2E5A3C), Hex(0x7A4E34), Hex(0x6F9A7A), 0f),
                (SceneryArchetype.Palm, 6f, Hex(0x4C8A38), Hex(0x8A7A60), Hex(0xB8B060), 0f),
                (SceneryArchetype.Tor, 2.6f, Hex(0xA8A49C), Hex(0xA8A49C), Hex(0x5E8A3A), 0f),
                (SceneryArchetype.Slabs, 1.8f, Hex(0x5A6068), Hex(0x5A6068), Hex(0x5E8A3A), 0f),
                (SceneryArchetype.Ledge, 2f, Hex(0xC8926A), Hex(0xC8926A), Hex(0x5E8A3A), 0f),
                (SceneryArchetype.Cobbles, 1.8f, Hex(0x8A8C90), Hex(0x8A8C90), Hex(0x5E8A3A), 0f),
                (SceneryArchetype.Fluted, 2f, Hex(0xC8C4B4), Hex(0xC8C4B4), Hex(0x5E8A3A), 0f),
                (SceneryArchetype.Baobab, 6f, Hex(0x5A8A3A), Hex(0x9A8470), Hex(0xB8C068), 0f),
                (SceneryArchetype.TreeFern, 4f, Hex(0x3F8A3A), Hex(0x4A3428), Hex(0xA8D870), 0f),
                (SceneryArchetype.Krummholz, 2.6f, Hex(0x2A4A38), Hex(0x6A5A50), Hex(0x7A9A70), 0f),
                (SceneryArchetype.Cypress, 6f, Hex(0x284A30), Hex(0x6B4A2B), Hex(0x5A8A50), 0f),
                (SceneryArchetype.Mangrove, 5f, Hex(0x2F6A3A), Hex(0x5A4A3A), Hex(0x8AB060), 0f),
                (SceneryArchetype.Succulent, 1.2f, Hex(0xF0A020), Hex(0x6A9A8A), Hex(0xFFE070), 0f),
                (SceneryArchetype.Cushion, 1f, Hex(0xE070B0), Hex(0x5A8A3A), Hex(0xFFB0D8), 0f),
            };
            for (int r = 0; r < rows.Length; r++)
            {
                var row = rows[r];
                bool tree = row.archetype <= SceneryArchetype.Conifer || row.archetype == SceneryArchetype.Shrub;
                for (int v = 0; v < 3; v++)
                {
                    var go = new GameObject(row.archetype + "_" + v);
                    go.transform.SetParent(stage.transform, false);
                    go.transform.localPosition = new Vector3((v - 1) * 8f, 0f, r * 40f);
                    go.transform.localScale = Vector3.one * row.size;
                    Mesh built = SceneryMeshes.Build(row.archetype, v);
                    go.AddComponent<MeshFilter>().sharedMesh = built;
                    bool sways = row.archetype != SceneryArchetype.Log && row.archetype != SceneryArchetype.Cactus &&
                                 row.archetype != SceneryArchetype.Mushroom && row.archetype != SceneryArchetype.Spire &&
                                 row.archetype != SceneryArchetype.Columns && row.archetype != SceneryArchetype.Outcrop &&
                                 row.archetype != SceneryArchetype.Cushion;
                    go.AddComponent<MeshRenderer>().sharedMaterials = row.archetype >= SceneryArchetype.Snag
                        ? built.subMeshCount == 2
                            ? new[]
                            {
                                PlanetLook.SceneryMaterial(scenery, row.accent, row.accent * 0.72f, 0.8f, sways ? 0.06f : 0f, 0f, 0f),
                                PlanetLook.SceneryMaterial(scenery, row.color, row.top, 0.85f, sways ? 0.1f : 0f, 0.5f, row.glow),
                            }
                            : new[] { PlanetLook.SceneryMaterial(scenery, row.color, row.top, 0.8f, sways ? 0.1f : 0f, 0f, row.glow) }
                        : row.archetype == SceneryArchetype.CaneClump
                        ? new[]
                        {
                            PlanetLook.SceneryMaterial(scenery, row.accent, row.accent * 0.6f, 0.7f, 0.1f, 0.2f, 0f),
                            PlanetLook.SceneryMaterial(scenery, row.color, row.top, 0.85f, 0.06f, 0.55f, 0f),
                        }
                        : row.archetype == SceneryArchetype.PlumeGrass
                        ? new[]
                        {
                            PlanetLook.SceneryMaterial(scenery, row.color, Color.Lerp(row.color, row.top, 0.6f), 0.8f, 0.16f, 0.6f, 0f),
                            PlanetLook.SceneryMaterial(scenery, row.top, Color.white, 0.5f, 0.16f, 0.8f, 0f),
                        }
                        : tree
                        ? new[]
                        {
                            PlanetLook.SceneryMaterial(scenery, row.accent, row.accent * 0.72f, 0.8f, 0.06f, 0f, 0f),
                            PlanetLook.SceneryMaterial(scenery, row.color, row.top, 0.85f, 0.06f, 0.55f, 0f),
                        }
                        : new[] { PlanetLook.SceneryMaterial(scenery, row.color, row.top, 0.8f, 0f, 0f, row.glow) };
                }
            }

            var camera = new GameObject("camera").AddComponent<Camera>();
            camera.transform.SetParent(stage.transform, false);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.55f, 0.78f, 0.94f);
            camera.fieldOfView = 40f;
#if UNITY_EDITOR
            string dir = MeadowCaptureTests.OutputDir();
#else
            string dir = System.IO.Path.Combine(Application.dataPath, "..", "Logs");
#endif
            yield return null;
            for (int r = 0; r < rows.Length; r++)
            {
                float back = rows[r].size * 3.2f + 6f;
                camera.transform.position = new Vector3(2f, rows[r].size * 0.9f, r * 40f - back);
                camera.transform.LookAt(new Vector3(0f, rows[r].size * 0.45f, r * 40f));
                // Let URP refresh visibility after moving between distant rows.
                yield return null;
                Shoot(camera, System.IO.Path.Combine(dir, "scenery-" + rows[r].archetype + ".png"));
            }
        }

        private static Color Hex(int rgb) =>
            new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f);

        internal static void Shoot(Camera camera, string path)
        {
            var rt = new RenderTexture(1280, 720, 24);
            var texture = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            RenderTexture previous = RenderTexture.active;
            try
            {
                camera.targetTexture = rt;
                camera.Render();
                RenderTexture.active = rt;
                texture.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
                texture.Apply();
                System.IO.File.WriteAllBytes(path, texture.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = null;
                RenderTexture.active = previous;
                Object.Destroy(texture);
                Object.Destroy(rt);
            }
        }

        private static HashSet<long> LegacyKeys(float3 up, float radius, int n)
        {
            var keys = new HashSet<long>();
            PlanetFrame frame = PlanetFrame.FromUp(up);
            for (int a = -18; a <= 18; a++)
            {
                for (int b = -18; b <= 18; b++)
                {
                    if ((a * a + b * b) * 25 > 90 * 90) continue;
                    float3 d = math.normalize(up * radius + frame.East * (a * 5f) + frame.North * (b * 5f));
                    CubeFace face = CubeSphere.DirectionToFace(d, out float u, out float v);
                    int i = math.clamp((int)((u + 1f) * 0.5f * n), 0, n - 1);
                    int j = math.clamp((int)((v + 1f) * 0.5f * n), 0, n - 1);
                    keys.Add(((long)(int)face * n + j) * n + i);
                }
            }

            return keys;
        }

        [UnityTest]
        public IEnumerator Same_seed_repeats_objects_after_streaming_and_preserves_legacy_cell_results()
        {
            float3 up = math.normalize(new float3(1, -1, 1));
            var config = new PlanetConfig(640f, new float3(23, -57, 109));
            ScatterField first = Field(config.Radius, config.Center, up);
            ScatterField second = Field(config.Radius, config.Center, up);
            Call(first, "Refresh", config.ToWorld(up, 0f));
            // Build only the formerly found keys on a separate instance, in reverse order. Enumeration order
            // must not perturb per-cell RNG, and added cells must not alter any previously visible object.
            int n = Get<int>(first, "_cellsPerFace");
            var legacy = new List<long>(LegacyKeys(up, config.Radius, n));
            legacy.Sort((a, b) => b.CompareTo(a));
            foreach (long key in legacy) Call(second, "BuildCell", key);
            AssertSame(Get<Dictionary<long, List<GameObject>>>(second, "_live"), Get<Dictionary<long, List<GameObject>>>(first, "_live"));
            Call(second, "Refresh", config.ToWorld(up, 0f));
            Assert.That(first.LiveCount, Is.GreaterThan(0));
            var before = Snapshot(first);
            Assert.That(Snapshot(second), Is.EqualTo(before));
            Call(second, "Refresh", config.ToWorld(-up, 0f));
            yield return null;
            Call(second, "Refresh", config.ToWorld(up, 0f));
            Assert.That(Snapshot(second), Is.EqualTo(before));
        }

        private static void AssertSame(Dictionary<long, List<GameObject>> expected, Dictionary<long, List<GameObject>> actual)
        {
            foreach (var pair in expected)
            {
                Assert.That(actual.ContainsKey(pair.Key), Is.True);
                Assert.That(Describe(actual[pair.Key]), Is.EqualTo(Describe(pair.Value)), $"cell {pair.Key}");
            }
        }

        private static SortedDictionary<long, string> Snapshot(ScatterField field)
        {
            var result = new SortedDictionary<long, string>();
            foreach (var pair in Get<Dictionary<long, List<GameObject>>>(field, "_live")) result[pair.Key] = Describe(pair.Value);
            return result;
        }

        private static string Describe(List<GameObject> roots)
        {
            var values = new List<string>();
            foreach (GameObject root in roots)
            {
                foreach (Transform t in root.GetComponentsInChildren<Transform>())
                {
                    values.Add(t.name + t.localPosition.ToString("R") + t.localRotation.ToString("R") + t.localScale.ToString("R"));
                    if (t.TryGetComponent(out Renderer renderer)) values.Add(renderer.sharedMaterial.GetColor("_BaseColor").ToString("R"));
                }
            }

            return string.Join(";", values);
        }

        [UnityTest]
        public IEnumerator V11_V25_winter_keeps_species_distinct_and_seasonless_planets_unchanged()
        {
            float3 up = math.normalize(new float3(0f, 1f, 0.2f));
            var config = new PlanetConfig(640f, float3.zero);
            Shader scenery = Shader.Find("Cosmimera/ToonScenery");
            var planner = new ScatterPlanner(config, 12345, "verdant_planet", _ => 0f, null, null,
                _ => 0.8f, (d, roll) => ScatterBiomes.BiomeOf("forest"));
            var root = new GameObject("v11-winter-forest");
            _roots.Add(root);
            ScatterField winter = root.AddComponent<ScatterField>();
            winter.enabled = false;
            winter.Configure(config, planner, "verdant_planet", () => config.ToWorld(up, 0f),
                Shader.Find("Cosmimera/ToonOutlined"), null, scenery, Season.Winter);
            Call(winter, "Refresh", config.ToWorld(up, 0f));
            yield return null;

            var bareNames = new HashSet<string>();
            foreach (var pair in Get<Dictionary<long, List<GameObject>>>(winter, "_live"))
            {
                foreach (GameObject go in pair.Value)
                {
                    if (go.name != "Scatter_Tree") continue;
                    Mesh m = go.GetComponentInChildren<MeshFilter>().sharedMesh;
                    if (m.name.StartsWith("Scenery_Bare_")) bareNames.Add(m.name.Split('_')[2]);
                }
            }
            Assert.That(bareNames.Count, Is.GreaterThanOrEqualTo(2), "winter forest must show distinct bare species skeletons");

            // Seasonless planet (metal_planet) must keep identical materials across Spring and Winter.
            var matSets = new List<HashSet<Color>>();
            foreach (Season s in new[] { Season.Spring, Season.Winter })
            {
                var r2 = new GameObject("v25-metal-" + s);
                _roots.Add(r2);
                ScatterField sf = r2.AddComponent<ScatterField>();
                sf.enabled = false;
                sf.Configure(config, 42, "metal_planet", _ => 0f, null, () => config.ToWorld(up, 0f),
                    Shader.Find("Cosmimera/ToonOutlined"), null, scenery, s);
                Call(sf, "Refresh", config.ToWorld(up, 0f));
                yield return null;
                var cols = new HashSet<Color>();
                foreach (var pair in Get<Dictionary<long, List<GameObject>>>(sf, "_live"))
                    foreach (GameObject go in pair.Value)
                        foreach (Material m in go.GetComponentInChildren<MeshRenderer>().sharedMaterials)
                            cols.Add(m.GetColor("_BaseColor"));
                matSets.Add(cols);
            }
            Assert.That(matSets[0].SetEquals(matSets[1]), Is.True, "seasonless metal_planet must ignore season shifts");
        }

        [Test]
        public void V22_V24_ambient_leaves_petals_drips_and_snow_shake_gate_cleanly()
        {
            var root = new GameObject("v22-v24-weather");
            _roots.Add(root);
            var view = new LocalWeatherView(root.transform);
            try
            {
                var frame = PlanetFrame.FromUp(new float3(0f, 1f, 0f));
                WeatherState calm = WeatherDynamics.Resolve(new int[WeatherField.AttrCount]);
                Transform layers = root.transform.Find("Local weather");
                var ambLeaves = layers.Find("Ambient leaves").GetComponent<ParticleSystem>();
                var ambPetals = layers.Find("Ambient petals").GetComponent<ParticleSystem>();
                var drips = layers.Find("Canopy drips").GetComponent<ParticleSystem>();
                var snowShake = layers.Find("Canopy snow shake").GetComponent<ParticleSystem>();

                // Calm autumn forest with canopy & meadow: ambient leaves and petals emit.
                view.Apply(Vector3.zero, frame, calm, false, frame.East, 0.1f, true, false,
                    false, false, 0.8f, 0.6f, 0f, 0f, Season.Autumn, null);
                Assert.That(ambLeaves.isEmitting, Is.True);
                Assert.That(ambPetals.isEmitting, Is.True);
                Assert.That(drips.isEmitting, Is.False);
                Assert.That(ambLeaves.GetComponent<ParticleSystemRenderer>().mesh,
                    Is.Not.SameAs(ambPetals.GetComponent<ParticleSystemRenderer>().mesh));
                Assert.That(ambPetals.collision.enabled, Is.True);
                Assert.That(Vector3.Dot(ambPetals.transform.forward, frame.Up), Is.LessThan(-0.99f));
                Assert.That(Vector3.Dot(ambPetals.transform.right, frame.East), Is.GreaterThan(0.99f));
                Assert.That(ambPetals.velocityOverLifetime.x.constant, Is.Positive);

                // Post-rain canopy drip & snow shake.
                view.Apply(Vector3.zero, frame, calm, false, frame.East, 0.7f, true, false,
                    false, false, 0.8f, 0f, 0.5f, 0.6f, Season.Winter, null);
                Assert.That(ambLeaves.isEmitting, Is.False, "no ambient green leaves in winter");
                Assert.That(drips.isEmitting, Is.True, "post-rain canopy drips remain active");
                Assert.That(snowShake.isEmitting, Is.True, "gusty snow-covered canopy sheds snow puffs");
                Assert.That(LocalWeatherView.SnowShake(0.6f, 0f, 1f), Is.Positive);
                Assert.That(LocalWeatherView.SnowShake(0f, 1f, 1f), Is.Zero);
                Assert.That(LocalWeatherView.SnowShake(0.6f, 0f, 0f), Is.Zero);

                // Indoor clears every layer immediately.
                view.Apply(Vector3.zero, frame, calm, false, frame.East, 0.7f, true, false,
                    true, false, 0.8f, 0.6f, 0.5f, 0.6f, Season.Autumn, null);
                Assert.That(ambLeaves.isEmitting || ambPetals.isEmitting || drips.isEmitting || snowShake.isEmitting, Is.False);

                var burst = layers.Find("Tree debris burst").GetComponent<ParticleSystem>();
                var steps = layers.Find("Footstep leaves").GetComponent<ParticleSystem>();
                view.EmitTreeBurst(Vector3.zero, frame.Up, true, Season.Autumn);
                Assert.That(burst.particleCount, Is.Zero, "late destruction events must respect shelter");

                var gale = new int[WeatherField.AttrCount];
                gale[(int)WeatherAttr.Wind] = 1000;
                view.Apply(Vector3.zero, frame, WeatherDynamics.Resolve(gale), false, frame.East, 1f, false, false,
                    false, false, 0f, 0f, 0f, 0f, Season.Autumn, null, -2f);
                Assert.That(layers.Find("Storm leaves").GetComponent<ParticleSystem>().isEmitting, Is.False);
                Assert.That(ambLeaves.collision.GetPlane(0).localPosition.y, Is.EqualTo(-2f));
                view.EmitTreeBurst(Vector3.zero, frame.Up, false, Season.Winter);
                view.EmitStepLeaves(Vector3.zero, frame.Up, frame.East, Season.Winter);
                Assert.That(burst.particleCount, Is.Positive);
                Assert.That(steps.particleCount, Is.Positive);
                Assert.That(steps.shape.scale, Is.EqualTo(Vector3.one));
                Assert.That(burst.shape.scale, Is.EqualTo(Vector3.one));
                Assert.That(steps.main.startColor.colorMin, Is.EqualTo(burst.main.startColor.colorMin));

                // Underwater clears every layer immediately.
                view.Apply(Vector3.zero, frame, calm, false, frame.East, 0.7f, true, false,
                    false, true, 0.8f, 0.6f, 0.5f, 0.6f, Season.Autumn, null);
                Assert.That(burst.particleCount + steps.particleCount, Is.Zero);
                Assert.That(ambLeaves.isEmitting || ambPetals.isEmitting || drips.isEmitting || snowShake.isEmitting, Is.False);
            }
            finally
            {
                view.Dispose();
            }
        }

        [UnityTest]
        public IEnumerator V26_removed_tree_stays_gone_without_isDestroyed_and_scorch_deduplicates()
        {
            float3 up = math.normalize(new float3(0f, 1f, 0.2f));
            var config = new PlanetConfig(640f, float3.zero);
            var root = new GameObject("v26-ghost-test");
            _roots.Add(root);
            ScatterField field = root.AddComponent<ScatterField>();
            field.enabled = false;
            field.Configure(config, 12345, "verdant_planet", _ => 0f, null, () => config.ToWorld(up, 0f),
                Shader.Find("Cosmimera/ToonOutlined"), null, Shader.Find("Cosmimera/ToonScenery"));
            Call(field, "Refresh", config.ToWorld(up, 0f));
            yield return null;

            long treeKey = -1;
            foreach (var pair in Get<Dictionary<long, List<GameObject>>>(field, "_live"))
            {
                if (pair.Value.Count > 0 && pair.Value[0].name == "Scatter_Tree") { treeKey = pair.Key; break; }
            }
            Assert.That(treeKey, Is.GreaterThanOrEqualTo(0));
            field.Remove(treeKey);
            Call(field, "Refresh", config.ToWorld(-up, 0f));
            Call(field, "Refresh", config.ToWorld(up, 0f));
            Assert.That(field.HasNearModel(treeKey), Is.False, "removed tree must never respawn as a ghost");
            Assert.That(field.TryGetFarItem(treeKey, out _, out _, out _, out _, out _), Is.False);

            var fireView = new FireView(root.transform);
            try
            {
                fireView.Scorch(config.ToWorld(up, 0f), up, 1.5f, Cosmimera.Combat.FireKind.Crown, treeKey);
                fireView.Scorch(config.ToWorld(up, 0f), up, 1.5f, Cosmimera.Combat.FireKind.Crown, treeKey);
                int scars = 0;
                foreach (Transform t in root.transform.Find("Fires"))
                    if (t.name == "Scorch") scars++;
                Assert.That(scars, Is.EqualTo(1), "duplicate scorch marks for the same object id must be skipped");
                Assert.That(Shader.GetGlobalFloat("_CosmiScorchCount"), Is.EqualTo(1f));
                var stump = root.transform.Find("Fires/Scorch/CharredTrunk");
                Assert.That(stump.GetComponent<MeshRenderer>().sharedMaterial.shader, Is.EqualTo(Shader.Find("Cosmimera/ToonScenery")));
                Assert.That(stump.GetComponent<Collider>(), Is.Null);
                Assert.That(Vector3.Dot(stump.up, up), Is.GreaterThan(0.99f));
                fireView.Sync(System.Array.Empty<FireView.Burning>(), config, PlanetFrame.FromUp(up).East, 0f, 0f, 241f);
                yield return null;
                Assert.That(stump == null, Is.True);
                Assert.That(Shader.GetGlobalFloat("_CosmiScorchCount"), Is.Zero);
                Assert.That(field.HasNearModel(treeKey), Is.False);
            }
            finally
            {
                fireView.Dispose();
            }
            Assert.That(Shader.GetGlobalFloat("_CosmiScorchCount"), Is.Zero);
        }
    }
}
