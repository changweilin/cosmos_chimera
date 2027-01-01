using System.Collections;
using System.Collections.Generic;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.Core.Contracts;
using Cosmimera.Planet;
using Cosmimera.WorldGen;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;

namespace Cosmimera.Bootstrap.Tests
{
    // REQ: vision.md#畫風與沉浸感; roadmap P1-08 (sky), P1-09 (grass), P3-04 (liquid surface).
    public sealed class SceneryTests
    {
        private const float Radius = 320f;
        private readonly List<GameObject> _roots = new List<GameObject>();

        private GrassField Grass(System.Func<float3, float> altitude, System.Func<float3, bool> isClear, float density,
            float3 up, ulong seed = 12345, float meadow = 0f, System.Func<float3, string> terrain = null,
            System.Func<float3> focus = null)
        {
            var root = new GameObject("grass-test");
            _roots.Add(root);
            var config = new PlanetConfig(Radius, float3.zero);
            Shader shader = Shader.Find("Cosmimera/ToonGrass");
            Assert.That(shader, Is.Not.Null);
            GrassField field = root.AddComponent<GrassField>();
            field.Configure(config, seed, altitude, isClear, focus ?? (() => config.ToWorld(up, 0f)),
                PlanetLook.GrassMaterial(shader, "verdant_planet", config, 30f, GrassField.RadiusM), density, 20f, 0.9f,
                meadow, meadow > 0f ? new[] { Color.yellow, Color.white, Color.magenta, Color.blue } : null, terrain);
            return field;
        }

        [UnityTest]
        public IEnumerator Shelf_plants_follow_the_collider_and_leave_the_near_batch_at_distance()
        {
            var go = new GameObject("shelf-test");
            _roots.Add(go);
            float3 up = new float3(0, 0, 1);
            float3 focus = up * Radius;
            go.transform.SetPositionAndRotation(focus, Quaternion.Euler(90, 0, 0));
            Mesh mesh = SceneryMeshes.BuildFormation(SceneryMeshes.Formation.Shelf, 42);
            try
            {
                var rock = go.AddComponent<MeshCollider>();
                rock.sharedMesh = mesh;
                // No ordinary meadow roots at sea level.
                var field = Grass(_ => 0f, _ => true, 1f, up, terrain: _ => "slate_cliffs", focus: () => focus);
                var ice = Grass(_ => 0f, _ => true, 1f, up, terrain: _ => "glacier");
                Matrix4x4 contacts = field.PlantShelf(rock, 1);
                Assert.That(ice.PlantShelf(rock, 1), Is.EqualTo(Matrix4x4.zero));
                Assert.That(contacts, Is.Not.EqualTo(Matrix4x4.zero));
                for (int i = 0; i < 4; i++)
                {
                    Vector4 contact = contacts.GetRow(i);
                    if (contact.w == 0f) continue;
                    Vector3 point = go.transform.TransformPoint(contact);
                    Assert.IsTrue(rock.Raycast(new Ray(point + go.transform.up, -go.transform.up), out var surface, 2f));
                    Assert.That(surface.distance, Is.EqualTo(1f).Within(0.01f));
                }
                var stone = new Material(Shader.Find("Cosmimera/ToonScenery"));
                Material shelf = field.ShelfMaterial(stone, contacts);
                Object.Destroy(stone);
                Assert.That(shelf.GetMatrix("_ShelfRoots"), Is.EqualTo(contacts));
                field.ApplyPerformancePreset(Cosmimera.Lobby.PerformancePreset.LowSpec);
                Assert.That(shelf.GetFloat("_GrassFade"), Is.EqualTo(9f));
                yield return null;
                Assert.That(field.LitterCount, Is.Zero);
                field.ApplyPerformancePreset(Cosmimera.Lobby.PerformancePreset.Desktop60);
                Assert.That(shelf.GetFloat("_GrassFade"), Is.EqualTo(GrassField.NearM));
                yield return null;
                Assert.That(ice.CoverCount, Is.Zero);
                Assert.That(ice.LitterCount, Is.Zero);
                Assert.That(field.CoverCount, Is.InRange(1, 20));
                Assert.That(field.LitterCount, Is.InRange(1, field.CoverCount));
                int count = 0;
                foreach (Matrix4x4 matrix in field.RootsForTests())
                {
                    Vector3 root = matrix.GetColumn(3);
                    Vector3 radial = root.normalized;
                    Assert.IsTrue(rock.Raycast(new Ray(root + radial * 0.15f, -radial), out var hit, 0.2f));
                    Assert.That(hit.distance, Is.EqualTo(0.11f).Within(0.01f));
                    count++;
                }
                Assert.That(count, Is.EqualTo(field.CoverCount));
                focus += up * 40f;
                yield return null;
                Assert.That(field.CoverCount, Is.Zero);
                Assert.That(field.LitterCount, Is.Zero);
            }
            finally
            {
                Object.Destroy(mesh);
            }
        }

        private static IEnumerator Settle()
        {
            // The disc holds ~250 cells and streams 10 per frame.
            for (int i = 0; i < 60; i++)
            {
                yield return null;
            }
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            foreach (GameObject root in _roots) Object.Destroy(root);
            _roots.Clear();
            yield return null;
        }

        [UnityTest]
        public IEnumerator V23_benders_ignore_radial_motion_reset_on_teleport_and_decay_on_exit()
        {
            var up = new float3(1f, 0f, 0f);
            GrassField field = Grass(_ => 5f, null, 1f, up);
            var actors = new List<GrassField.GrassBender>();
            for (int i = 0; i < 9; i++)
                actors.Add(new GrassField.GrassBender { Position = up * Radius + new float3(0f, i, 0f), RadiusM = 1f });
            field.SetBenders(actors);
            yield return null;
            Assert.That(Shader.GetGlobalFloat("_CosmiBenderCount"), Is.EqualTo(8f));
            actors[0] = new GrassField.GrassBender { Position = up * (Radius + 1f), RadiusM = 1f };
            actors[1] = new GrassField.GrassBender { Position = up * Radius + new float3(0f, 12f, 0f), RadiusM = 1f };
            field.SetBenders(actors);
            yield return null;
            Assert.That(Shader.GetGlobalVectorArray("_CosmiBenderVel")[0].x, Is.Zero);
            Assert.That(Shader.GetGlobalVectorArray("_CosmiBenders")[1].y, Is.EqualTo(12f));
            field.SetBenders(null);
            yield return null;
            Assert.That(Shader.GetGlobalVectorArray("_CosmiBenderVel")[1].w, Is.InRange(0.01f, 0.999f));
            for (int i = 0; i < 900; i++) field.SetBenders(null);
            yield return null;
            Assert.That(Shader.GetGlobalFloat("_CosmiBenderCount"), Is.Zero);
        }

        [TestCase("metal_planet")]
        [TestCase("lava_planet")]
        [TestCase("ice_crystal_planet")]
        public void Seasonless_swards_hold_their_palette(string planet)
        {
            var config = new PlanetConfig(Radius, float3.zero);
            Shader shader = Shader.Find("Cosmimera/ToonGrass");
            Shader terrainShader = Shader.Find("Cosmimera/ToonTerrain");
            Material a = PlanetLook.GrassMaterial(shader, planet, config, 30f, 30f, Season.Spring);
            Material b = PlanetLook.GrassMaterial(shader, planet, config, 30f, 30f, Season.Winter);
            Material ta = PlanetLook.TerrainMaterial(terrainShader, planet, config, 30f, Season.Spring);
            Material tb = PlanetLook.TerrainMaterial(terrainShader, planet, config, 30f, Season.Winter);
            try
            {
                Assert.That(a.GetColor("_Low"), Is.EqualTo(b.GetColor("_Low")));
                Assert.That(a.GetVector("_GrassSeason"), Is.EqualTo(b.GetVector("_GrassSeason")));
                Assert.That(a.GetColor("_HabitatLight").a, Is.InRange(0f, 0.05f));
                Assert.That(ta.GetColor("_Low"), Is.EqualTo(tb.GetColor("_Low")));
                Assert.That(ta.GetColor("_Mid"), Is.EqualTo(tb.GetColor("_Mid")));
                Assert.That(PlanetLook.Meadow(planet, Season.Spring, out _),
                    Is.EqualTo(PlanetLook.Meadow(planet, Season.Winter, out _)));
            }
            finally
            {
                Object.Destroy(a);
                Object.Destroy(b);
                Object.Destroy(ta);
                Object.Destroy(tb);
            }
        }

        [Test]
        public void Volcanic_particles_persist_across_weather_and_stop_outside_the_biome()
        {
            var root = new GameObject("weather-test");
            _roots.Add(root);
            var view = new LocalWeatherView(root.transform);
            try
            {
                var frame = PlanetFrame.FromUp(new float3(1f, 0f, 0f));
                var rainy = new int[WeatherField.AttrCount];
                rainy[(int)WeatherAttr.Rain] = 1000;
                rainy[(int)WeatherAttr.Clouds] = 1000;
                WeatherState raining = WeatherDynamics.Resolve(rainy);
                WeatherState clear = WeatherDynamics.Resolve(new int[WeatherField.AttrCount]);
                view.Apply(Vector3.right * Radius, frame, raining, true, frame.North, 0f, false, false);
                Transform layers = root.transform.Find("Local weather");
                var ash = layers.Find("Volcanic ash").GetComponent<ParticleSystem>();
                var embers = layers.Find("Rising embers").GetComponent<ParticleSystem>();
                var rain = layers.Find("Rain").GetComponent<ParticleSystem>();
                Assert.That(ash.isEmitting && embers.isEmitting && rain.isEmitting);
                Assert.That(Vector3.Dot(embers.transform.forward, Vector3.right), Is.Positive);
                Assert.That(Vector3.Dot(ash.transform.forward, Vector3.right), Is.Negative);
                view.Apply(Vector3.right * Radius, frame, clear, true, frame.North, 0f, false, false);
                Assert.That(ash.isEmitting && embers.isEmitting && !rain.isEmitting);
                view.Apply(Vector3.right * Radius, frame, clear, false, frame.North, 0f, false, false);
                Assert.That(ash.isEmitting || embers.isEmitting, Is.False);
            }
            finally
            {
                view.Dispose();
            }
        }

        [Test]
        public void Sand_tracks_reversing_wind_and_gusts_lift_it_without_raising_emission()
        {
            var root = new GameObject("dust-test");
            _roots.Add(root);
            var view = new LocalWeatherView(root.transform);
            try
            {
                var frame = PlanetFrame.FromUp(new float3(1f, 0f, 0f));
                var attrs = new int[WeatherField.AttrCount];
                attrs[(int)WeatherAttr.Sand] = attrs[(int)WeatherAttr.Wind] = 1000;
                var storm = WeatherDynamics.Resolve(attrs);
                var dust = root.transform.Find("Local weather/Windblown dust").GetComponent<ParticleSystem>();
                view.Apply(Vector3.right * Radius, frame, storm, false, frame.East, 0f, false, false);
                Assert.That(dust.isEmitting);
                Assert.That(Vector3.Dot(dust.transform.forward, (Vector3)frame.East), Is.Positive);
                float descent = Vector3.Dot(dust.transform.forward, (Vector3)frame.Up);
                float rate = dust.emission.rateOverTime.constant;
                view.Apply(Vector3.right * Radius, frame, storm, false, -frame.East, 1f, false, false);
                Assert.That(Vector3.Dot(dust.transform.forward, (Vector3)frame.East), Is.Negative);
                Assert.That(Vector3.Dot(dust.transform.forward, (Vector3)frame.Up), Is.GreaterThan(descent).And.LessThan(0f));
                Assert.That(dust.emission.rateOverTime.constant, Is.EqualTo(rate));
                attrs[(int)WeatherAttr.Sand] = 0;
                view.Apply(Vector3.right * Radius, frame, WeatherDynamics.Resolve(attrs), false, frame.East, 1f, false, false);
                Assert.That(dust.isEmitting, Is.False);
            }
            finally
            {
                view.Dispose();
            }
        }

        [Test]
        public void Storm_debris_flies_downwind_only_in_a_strong_wind()
        {
            var root = new GameObject("debris-test");
            _roots.Add(root);
            var view = new LocalWeatherView(root.transform);
            try
            {
                var frame = PlanetFrame.FromUp(new float3(1f, 0f, 0f));
                var gale = new int[WeatherField.AttrCount];
                gale[(int)WeatherAttr.Wind] = 1000;
                WeatherState windy = WeatherDynamics.Resolve(gale);
                WeatherState calm = WeatherDynamics.Resolve(new int[WeatherField.AttrCount]);
                Transform layers = root.transform.Find("Local weather");
                var leaves = layers.Find("Storm leaves").GetComponent<ParticleSystem>();
                var wreckage = layers.Find("Storm wreckage").GetComponent<ParticleSystem>();
                view.Apply(Vector3.right * Radius, frame, windy, false, frame.North, 1f, true, false);
                Assert.That(leaves.isEmitting && !wreckage.isEmitting);
                Assert.That(Vector3.Dot(leaves.transform.forward, (Vector3)frame.North), Is.GreaterThan(0.9f));
                view.Apply(Vector3.right * Radius, frame, windy, false, frame.East, 1f, true, true);
                Assert.That(wreckage.isEmitting);
                Assert.That(Vector3.Dot(leaves.transform.forward, (Vector3)frame.East), Is.GreaterThan(0.9f));
                view.Apply(Vector3.right * Radius, frame, calm, false, frame.East, 0f, true, true);
                Assert.That(leaves.isEmitting || wreckage.isEmitting, Is.False);
            }
            finally
            {
                view.Dispose();
            }
        }

        [Test]
        public void Fires_keep_their_slot_while_burning_and_leave_scorched_ground()
        {
            var root = new GameObject("fire-test");
            _roots.Add(root);
            var view = new FireView(root.transform);
            try
            {
                var planet = new PlanetConfig(Radius, float3.zero);
                var up = new float3(1f, 0f, 0f);
                float3 downwind = PlanetFrame.FromUp(up).North;
                var burning = new List<FireView.Burning>
                {
                    new FireView.Burning { Id = 5, Center = up * (Radius + 1f), RadiusM = 1f, Kind = Cosmimera.Combat.FireKind.Crown },
                    new FireView.Burning { Id = 6, Center = up * (Radius + 0.3f) + new float3(0f, 3f, 0f), RadiusM = 0.6f,
                        Kind = Cosmimera.Combat.FireKind.Grass },
                };
                view.Sync(burning, planet, downwind, 0.5f, 1f, 0.05f);
                Transform fires = root.transform.Find("Fires");
                int active = 0;
                foreach (Transform t in fires)
                {
                    if (t.gameObject.activeSelf && t.name.StartsWith("Fire ")) active++;
                }

                Assert.That(active, Is.EqualTo(2));
                Transform first = null;
                foreach (Transform t in fires)
                {
                    if (t.gameObject.activeSelf && t.name.StartsWith("Fire ") && Vector3.Distance(t.position, (Vector3)(up * (Radius + 1f))) < 0.01f) first = t;
                }

                Assert.That(first, Is.Not.Null);
                var flame = first.Find("Flames").GetComponent<ParticleSystem>();
                float width = flame.shape.scale.y;
                Assert.That(flame.shape.position.y, Is.LessThan(0f));
                burning.RemoveAt(1);
                view.Sync(burning, planet, downwind, 0.5f, 1f, 0.05f);
                Assert.That(Vector3.Distance(first.position, (Vector3)(up * (Radius + 1f))), Is.LessThan(0.01f), "same slot kept");
                Assert.That(first.Find("Flames").GetComponent<ParticleSystem>().isEmitting, Is.True);
                view.Sync(burning, planet, downwind, 0.5f, 1f, 1.2f);
                Assert.That(flame.shape.scale.y, Is.GreaterThan(width));
                Assert.That(flame.shape.position.y, Is.EqualTo(0f).Within(0.001f));
                view.Blast(up * Radius, up);
                view.Scorch(up * Radius, up, 1f, Cosmimera.Combat.FireKind.Crown);
                Assert.That(fires.Find("Scorch"), Is.Not.Null);
            }
            finally
            {
                view.Dispose();
            }
        }

        [Test]
        public void Lightning_flashes_only_in_a_thunderstorm()
        {
            var root = new GameObject("lightning-test");
            _roots.Add(root);
            var view = new LightningView(root.transform, 7);
            try
            {
                var planet = new PlanetConfig(Radius, float3.zero);
                var up = new float3(1f, 0f, 0f);
                float peak = 0f;
                for (int i = 0; i < 600; i++)
                {
                    view.Tick(0.05f, planet, up, 0f, _ => 0f);
                    peak = math.max(peak, view.Flash);
                }

                Assert.That(peak, Is.Zero);
                for (int i = 0; i < 1200; i++)
                {
                    view.Tick(0.05f, planet, up, 1f, _ => 0f);
                    peak = math.max(peak, view.Flash);
                }

                Assert.That(peak, Is.GreaterThan(0.2f));
            }
            finally
            {
                view.Dispose();
            }
        }

        [UnityTest]
        public IEnumerator V13_V14_forest_edge_and_litter_rebuild_identically_after_streaming_out()
        {
            var start = new float3(0f, 0f, Radius);
            float3 focus = start;
            int queries = 0;
            int groundChecks = 0;
            // On flat, ice-free ground every per-plant ice check reaches isClear.
            var field = Grass(_ => 5f, _ => { groundChecks++; return true; }, 1f, math.normalize(start), terrain: d =>
            {
                queries++;
                return d.x > 0.003f ? "forest" : "plain";
            }, focus: () => focus);
            yield return Settle();
            var cells = new List<(float3, bool, int, int)>();
            field.CopyCellCentresForTests(cells);
            Assert.That(groundChecks, Is.Positive);
            Assert.That(queries - groundChecks, Is.EqualTo(4 * cells.FindAll(c => c.Item2).Count));
            var roots = new HashSet<Matrix4x4>(field.RootsForTests());
            var twigs = new List<Matrix4x4>(field.TwigsForTests());
            Assert.That(twigs, Is.Not.Empty);
            int cover = field.CoverCount;
            focus = new float3(Radius, 0f, 0f);
            yield return Settle();
            focus = start;
            yield return Settle();
            Assert.That(field.CoverCount, Is.EqualTo(cover));
            Assert.That(roots.SetEquals(field.RootsForTests()), Is.True);
            CollectionAssert.AreEquivalent(twigs, field.TwigsForTests());
        }

        [UnityTest]
        public IEnumerator Grass_grows_on_open_meadow_and_regrows_identically_for_the_same_seed()
        {
            var up = math.normalize(new float3(0.3f, 0.2f, 0.9f));
            GrassField a = Grass(_ => 5f, null, 1f, up);
            GrassField b = Grass(_ => 5f, null, 1f, up);
            GrassField other = Grass(_ => 5f, null, 0.5f, up, 999);
            yield return Settle();
            Assert.That(a.InstanceCount, Is.GreaterThan(1000), "a 30 m disc of meadow is thousands of clumps");
            int generated = 0, inner = 0;
            foreach (Matrix4x4 root in a.RootsForTests())
            {
                generated++;
                if (math.distance((float3)(Vector3)root.GetColumn(3), up * Radius) <= GrassField.NearM) inner++;
            }
            Assert.That(a.InstanceCount, Is.InRange(inner, generated - 1), "retain the inner ring and cull faded fringe roots");
            Assert.That(b.InstanceCount, Is.EqualTo(a.InstanceCount), "same seed, same place: same grass");
            Assert.That(a.CoverCount, Is.InRange(1, a.NearCount - 1));
            Assert.That(b.CoverCount, Is.EqualTo(a.CoverCount));
            Assert.That(other.InstanceCount, Is.LessThan(a.InstanceCount), "density thins the field");
            Assert.That(other.InstanceCount, Is.GreaterThan(0));
        }

        [UnityTest]
        public IEnumerator Landing_builds_near_grass_before_the_outer_disc_even_on_a_face_seam()
        {
            float3 up = math.normalize(new float3(1f, 0f, 1f));
            var field = Grass(_ => 5f, null, 1f, up);
            for (int i = 0; i < 5 && field.NearCount == 0; i++) yield return null;
            Assert.That(field.NearCount, Is.Positive);
            Assert.That(field.PendingBaseCellCountForTests, Is.Positive);
            yield return Settle();
            Assert.That(field.PendingNearCellCountForTests, Is.Zero);
            Assert.That(field.PendingBaseCellCountForTests, Is.Zero);
        }

        [UnityTest]
        public IEnumerator Forest_colonies_replace_grass_and_barren_templates_stay_clear()
        {
            var up = new float3(0f, 0f, 1f);
            var forest = Grass(_ => 5f, null, 1f, up, terrain: _ => "forest");
            var plain = Grass(_ => 5f, null, 1f, up, terrain: _ => "plain");
            var barren = Grass(_ => 5f, null, 1f, up, terrain: d => d.x < 0f ? "desert" : "cirque");
            barren.ExcludeBarrenTemplates = true;
            yield return Settle();
            Assert.That(forest.CoverCount, Is.GreaterThan(plain.CoverCount));
            Assert.That(forest.InstanceCount, Is.EqualTo(plain.InstanceCount));
            Assert.That(barren.InstanceCount, Is.Zero);
        }

        [UnityTest]
        public IEnumerator Grass_reuses_the_recent_trail_on_reversal_without_drawing_stale_cells()
        {
            var up = new float3(1f, 0f, 0f);
            float3 focus = up * Radius;
            int samples = 0;
            GrassField field = Grass(_ => { samples++; return 5f; }, null, 1f, up, focus: () => focus);
            yield return Settle();
            int initial = field.InstanceCount;
            int before = samples;
            focus = math.normalize(new float3(Radius, 0f, 12f)) * Radius;
            yield return Settle();
            Assert.That(samples, Is.GreaterThan(before));
            samples = 0;
            focus = up * Radius;
            yield return null;
            Assert.That(field.PendingBaseCellCountForTests, Is.Zero);
            Assert.That(field.BuiltCellCountForTests, Is.EqualTo(field.WantedCellCountForTests));
            Assert.That(field.InstanceCount, Is.EqualTo(initial));
            Assert.That(samples, Is.Zero);
            // Repeated hits must not leave holes that shorten the retained trail.
            for (int i = 0; i < 12; i++)
            {
                focus = i % 2 == 0 ? math.normalize(new float3(Radius, 0f, 12f)) * Radius : up * Radius;
                yield return null;
                Assert.That(field.PendingBaseCellCountForTests, Is.Zero);
                Assert.That(field.BuiltCellCountForTests, Is.EqualTo(field.WantedCellCountForTests));
                Assert.That(samples, Is.Zero);
            }
        }

        [UnityTest]
        public IEnumerator Glide_skips_faded_grass_and_restores_it_when_only_the_camera_descends()
        {
            var up = new float3(1f, 0f, 0f);
            GrassField field = Grass(_ => 5f, null, 1f, up);
            var camera = new GameObject("glide-camera").AddComponent<Camera>();
            _roots.Add(camera.gameObject);
            camera.enabled = false;
            camera.transform.position = up * (Radius + 30f);
            field.ViewCamera = camera;
            yield return Settle();
            int baseCount = field.InstanceCount;
            Assert.That(baseCount, Is.Positive);
            Assert.That(field.NearCount, Is.Zero);

            camera.transform.position = up * (Radius + 8f);
            yield return Settle();
            Assert.That(field.NearCount, Is.Positive);
            Assert.That(field.InstanceCount - field.NearCount, Is.EqualTo(baseCount));

            camera.transform.position = up * (Radius + 30f);
            yield return null;
            Assert.That(field.InstanceCount, Is.EqualTo(baseCount));
        }

        [UnityTest]
        public IEnumerator Near_ring_is_dense_and_meadows_grow_flowers_only_inside_the_mask()
        {
            // REQ: vision.md#美術投資 第 1 項 — grass density ×10 near the player and flower meadows (P1-12).
            var config = new PlanetConfig(Radius, float3.zero);
            float3 inMeadow = default, offMeadow = default;
            bool foundIn = false, foundOff = false;
            for (int k = 0; k < 4000 && !(foundIn && foundOff); k++)
            {
                float3 d = math.normalize(new float3(math.sin(k * 1.7f), math.sin(k * 0.37f) * 0.6f, math.cos(k * 1.7f)));
                // In: the middle 20 m of the disc is full meadow. Off: nothing anywhere out to the 34 m streaming reach.
                float lo = 1f, hi = 0f;
                PlanetFrame f = PlanetFrame.FromUp(d);
                for (int ring = 0; ring <= 6; ring++)
                {
                    for (int b = 0; b < 16; b++)
                    {
                        float a = b * math.PI / 8f;
                        float m = GrassField.MeadowAt(config, d + (f.East * math.cos(a) + f.North * math.sin(a)) * (ring * 6f / Radius), 1f);
                        if (ring * 6f <= 20f) lo = math.min(lo, m);
                        hi = math.max(hi, m);
                    }
                }

                if (!foundIn && lo > 0.8f) { inMeadow = d; foundIn = true; }
                if (!foundOff && hi <= 0f) { offMeadow = d; foundOff = true; }
            }

            Assert.That(foundIn && foundOff, Is.True, "the meadow mask has full patches and gaps");
            int queries = 0, checks = 0;
            GrassField meadow = Grass(_ => 5f, _ => { checks++; return true; }, 1f, inMeadow, meadow: 1f,
                terrain: _ => { queries++; return "plain"; });
            GrassField plain = Grass(_ => 5f, null, 1f, offMeadow, meadow: 1f);
            GrassField none = Grass(_ => 5f, null, 1f, inMeadow);
            GrassField cave = Grass(_ => 5f, null, 1f, inMeadow, meadow: 1f, terrain: _ => "cavern_outer");
            for (int i = 0; i < 40; i++) yield return null; // near layer builds 4 cells a frame after the base disc
            yield return Settle();
            var cells = new List<(float3, bool, int, int)>();
            meadow.CopyCellCentresForTests(cells);
            Assert.That(queries - checks, Is.EqualTo(4 * cells.FindAll(c => c.Item2).Count),
                "only the four near-cell corners need additional terrain samples");
            Assert.That(meadow.FlowerCount, Is.GreaterThan(meadow.InstanceCount / 10),
                "about two thirds of the base clumps in a full meadow are flowers (the near ring is grass only)");
            Assert.That(plain.FlowerCount, Is.Zero, "no flowers outside the mask");
            Assert.That(none.FlowerCount, Is.Zero, "meadow strength 0: no flowers");
            Assert.That(cave.FlowerCount, Is.Zero);
            Assert.That(cave.CoverCount, Is.Positive);
            Assert.That(none.NearCount, Is.GreaterThan(none.InstanceCount / 2),
                "the 14 m near ring holds most of the clumps: that is where the ×10 density goes");
        }

        [UnityTest]
        public IEnumerator Grass_footprints_follow_a_slope_across_a_face_seam_and_respect_clearance()
        {
            float3 seam = math.normalize(new float3(1, 0, 1));
            float Height(float3 d) => 8f + 0.24f * Radius * d.y;
            GrassField field = Grass(Height, d => math.abs(d.y * Radius) > 1f, 1f, seam);
            yield return Settle();
            int left = 0, right = 0;
            float highest = float.MinValue;
            foreach (Matrix4x4 m in field.RootsForTests())
            {
                float3 root = (Vector3)m.GetColumn(3);
                float3 dir = math.normalize(root);
                if (math.distance(dir, seam) * Radius > 12f) continue;
                Assert.That(math.abs(dir.y * Radius), Is.GreaterThan(0.999f));
                if (dir.x > dir.z) left++;
                else right++;
                for (int i = 0; i < 8; i++)
                {
                    math.sincos(i * math.PI / 4, out float sin, out float cos);
                    float3 p = m.MultiplyPoint3x4(new Vector3(cos * 0.42f, 0, sin * 0.42f));
                    highest = math.max(highest, math.length(p) - Radius - Height(math.normalize(p)));
                }
            }
            Assert.That(math.min(left, right), Is.GreaterThan(100));
            Debug.Log($"V06 seam left={left} right={right} highestRootM={highest:F4}");
            Assert.That(highest, Is.InRange(-0.05f, 0f));
        }

        [UnityTest]
        public IEnumerator Grass_footprints_follow_slope_across_axis_swap_seam_and_tri_corner()
        {
            // (1) PosX<->PosY axis-swap seam at (1, 1, 0)
            float3 swapSeam = math.normalize(new float3(1f, 1f, 0f));
            float SwapHeight(float3 d) => 8f + 0.24f * Radius * d.z;
            GrassField swapField = Grass(SwapHeight, null, 1f, swapSeam);

            // (2) 120-degree tri-corner at (1, 1, 1) spanning PosX, PosY, PosZ
            float3 triCorner = math.normalize(new float3(1f, 1f, 1f));
            float TriHeight(float3 d) => 8f + 0.24f * Radius * (d.x - d.z) * 0.70710678f;
            GrassField triField = Grass(TriHeight, null, 1f, triCorner);

            // (3) Degenerate height functions must return 0 instances without throwing or producing NaN slopes
            GrassField nanField = Grass(_ => float.NaN, null, 1f, swapSeam);
            GrassField negRadiusField = Grass(_ => -Radius, null, 1f, swapSeam);

            yield return Settle();

            int sideX = 0, sideY = 0;
            float swapHighest = float.MinValue;
            foreach (Matrix4x4 m in swapField.RootsForTests())
            {
                float3 root = (Vector3)m.GetColumn(3);
                float3 dir = math.normalize(root);
                if (math.distance(dir, swapSeam) * Radius > 12f) continue;
                if (dir.x > dir.y) sideX++;
                else sideY++;
                for (int i = 0; i < 8; i++)
                {
                    math.sincos(i * math.PI / 4f, out float sin, out float cos);
                    float3 p = m.MultiplyPoint3x4(new Vector3(cos * 0.42f, 0f, sin * 0.42f));
                    swapHighest = math.max(swapHighest, math.length(p) - Radius - SwapHeight(math.normalize(p)));
                }
            }

            Assert.That(math.min(sideX, sideY), Is.GreaterThan(100));
            Assert.That(swapHighest, Is.InRange(-0.05f, 0f));

            int faceX = 0, faceY = 0, faceZ = 0;
            float triHighest = float.MinValue;
            foreach (Matrix4x4 m in triField.RootsForTests())
            {
                float3 root = (Vector3)m.GetColumn(3);
                float3 dir = math.normalize(root);
                if (math.distance(dir, triCorner) * Radius > 12f) continue;
                CubeFace face = CubeSphere.DirectionToFace(dir, out _, out _);
                if (face == CubeFace.PosX) faceX++;
                else if (face == CubeFace.PosY) faceY++;
                else if (face == CubeFace.PosZ) faceZ++;
                for (int i = 0; i < 8; i++)
                {
                    math.sincos(i * math.PI / 4f, out float sin, out float cos);
                    float3 p = m.MultiplyPoint3x4(new Vector3(cos * 0.42f, 0f, sin * 0.42f));
                    triHighest = math.max(triHighest, math.length(p) - Radius - TriHeight(math.normalize(p)));
                }
            }

            Assert.That(faceX, Is.GreaterThan(30));
            Assert.That(faceY, Is.GreaterThan(30));
            Assert.That(faceZ, Is.GreaterThan(30));
            Assert.That(triHighest, Is.InRange(-0.05f, 0f));
            Debug.Log($"V06 swap X={sideX} Y={sideY} highest={swapHighest:F4}; tri X={faceX} Y={faceY} Z={faceZ} highest={triHighest:F4}");

            Assert.That(nanField.InstanceCount, Is.Zero);
            Assert.That(negRadiusField.InstanceCount, Is.Zero);
        }

        [UnityTest]
        public IEnumerator Grass_keeps_off_sea_sand_snow_cliffs_poles_and_cleared_ground()
        {
            var up = math.normalize(new float3(0.3f, 0.2f, 0.9f));
            GrassField sea = Grass(_ => -3f, null, 1f, up);
            GrassField sand = Grass(_ => 0.5f, null, 1f, up);
            GrassField snow = Grass(_ => 25f, null, 1f, up);                    // above maxAltitudeM = 20
            GrassField cliff = Grass(d => d.x * Radius * 0.6f + 100f, null, 1f, up); // rise/run ≈ 0.6 everywhere near `up`
            GrassField road = Grass(_ => 5f, _ => false, 1f, up);
            GrassField pole = Grass(_ => 5f, null, 1f, new float3(0f, 1f, 0f)); // |sin lat| > 0.9 within 30 m of the pole
            GrassField barren = Grass(_ => 5f, null, 0f, up);
            yield return Settle();
            Assert.That(sea.InstanceCount, Is.Zero);
            Assert.That(sand.InstanceCount, Is.Zero);
            Assert.That(snow.InstanceCount, Is.Zero);
            Assert.That(cliff.InstanceCount, Is.Zero);
            Assert.That(road.InstanceCount, Is.Zero);
            Assert.That(pole.InstanceCount, Is.Zero);
            Assert.That(barren.InstanceCount, Is.Zero);
        }

        [Test]
        public void Grass_configure_rejects_missing_inputs_and_out_of_range_density()
        {
            var config = new PlanetConfig(Radius, float3.zero);
            var root = new GameObject("grass-contract");
            _roots.Add(root);
            GrassField field = root.AddComponent<GrassField>();
            Material material = PlanetLook.GrassMaterial(Shader.Find("Cosmimera/ToonGrass"), null, config, 30f, 30f);
            try
            {
                Assert.Throws<ContractException>(() => field.Configure(config, 1, null, null, () => float3.zero, material, 1f, 20f, 0.9f));
                Assert.Throws<ContractException>(() => field.Configure(config, 1, _ => 0f, null, null, material, 1f, 20f, 0.9f));
                Assert.Throws<ContractException>(() => field.Configure(config, 1, _ => 0f, null, () => float3.zero, null, 1f, 20f, 0.9f));
                Assert.Throws<ContractException>(() => field.Configure(config, 1, _ => 0f, null, () => float3.zero, material, 1.5f, 20f, 0.9f));
                Assert.Throws<ContractException>(() => field.Configure(config, 1, _ => 0f, null, () => float3.zero, material, 1f, 0f, 0.9f));
                Assert.Throws<ContractException>(() => field.Configure(config, 1, _ => 0f, null, () => float3.zero, material, 1f, 20f, 0f));
            }
            finally
            {
                Object.Destroy(material);
            }
        }

        [UnityTest]
        public IEnumerator Sky_and_water_build_one_renderer_each_and_remove_it_with_themselves()
        {
            var config = new PlanetConfig(Radius, float3.zero);
            var root = new GameObject("scenery-test");
            _roots.Add(root);
            SkyDome sky = root.AddComponent<SkyDome>();
            sky.Configure(config, Shader.Find("Cosmimera/ToonSky"));
            WaterSurface water = root.AddComponent<WaterSurface>();
            water.Configure(config, PlanetLook.WaterMaterial(Shader.Find("Cosmimera/ToonWater"), "lava_planet", config, 30f), 300f);
            Assert.Throws<ContractException>(() => sky.Configure(config, Shader.Find("Cosmimera/ToonSky")), "Configure is once-only");
            GameObject skyRoot = sky.Root;
            GameObject waterRoot = water.Root;
            Material skyMaterial = skyRoot.GetComponent<MeshRenderer>().sharedMaterial;
            Assert.That(skyMaterial.shader.name, Is.EqualTo("Cosmimera/ToonSky"));
            Assert.That(skyMaterial.renderQueue, Is.EqualTo((int)RenderQueue.GeometryLast),
                "Clouds should depth-test against opaque foliage before transparent water and stars.");
            Material waterMaterial = waterRoot.GetComponent<MeshRenderer>().sharedMaterial;
            Assert.That(waterMaterial.GetFloat("_WaterGlow"), Is.EqualTo(1f), "lava worlds get a molten surface");
            Assert.That(waterMaterial.GetFloat("_SeaLevel"), Is.EqualTo(PlanetLook.SeaLevelM));
            // Both are placed by their vertex shaders, so their bounds must cover the whole planet or they get culled.
            Assert.That(waterRoot.GetComponent<MeshRenderer>().bounds.Contains(new Vector3(0f, -Radius, 0f)));
            Assert.That(skyRoot.GetComponent<MeshRenderer>().bounds.Contains(new Vector3(Radius, 0f, 0f)));

            Object.Destroy(root);
            _roots.Clear();
            yield return null;
            Assert.That(skyRoot == null && waterRoot == null, "roots live outside the component's hierarchy and must not leak");
        }

        [Test]
        public void Scenery_rules_are_in_range_for_every_planet_type_and_barren_worlds_grow_no_grass()
        {
            var ids = new List<string>(PlanetBiome.AllPlanetTypeIds) { null, "unknown" };
            foreach (string id in ids)
            {
                (float grass, float snowLine, float polarLat, float cloud, float wind) = PlanetLook.Scenery(id);
                Assert.That(grass, Is.InRange(0f, 1f), id);
                Assert.That(cloud, Is.InRange(0f, 1f), id);
                Assert.That(wind, Is.GreaterThanOrEqualTo(0f), id);
                Assert.That(snowLine, Is.GreaterThan(0f), id);
                Assert.That(polarLat, Is.InRange(0f, 1f), id);
            }

            Assert.That(PlanetLook.Scenery("lava_planet").grassDensity, Is.Zero);
            Assert.That(PlanetLook.Scenery("ice_crystal_planet").grassDensity, Is.Zero);
            Assert.That(PlanetLook.Scenery(null), Is.EqualTo(PlanetLook.Scenery("verdant_planet")), "unknown ids read as verdant");
        }

        [Test]
        public void Weather_rejects_out_of_range_values()
        {
            var root = new GameObject("weather-test");
            _roots.Add(root);
            AtmosphereDriver driver = root.AddComponent<AtmosphereDriver>();
            Assert.DoesNotThrow(() => driver.SetWeather(0f, 0f));
            Assert.DoesNotThrow(() => driver.SetWeather(1f, 3f));
            Assert.Throws<ContractException>(() => driver.SetWeather(1.1f, 1f));
            Assert.Throws<ContractException>(() => driver.SetWeather(-0.1f, 1f));
            Assert.Throws<ContractException>(() => driver.SetWeather(0.5f, -1f));
        }

        [UnityTest]
        public IEnumerator Destroying_the_atmosphere_restores_clear_weather_visibility()
        {
            float oldStart = RenderSettings.fogStartDistance, oldEnd = RenderSettings.fogEndDistance;
            bool oldFog = RenderSettings.fog;
            FogMode oldMode = RenderSettings.fogMode;
            var root = new GameObject("weather-lifecycle");
            _roots.Add(root);
            AtmosphereDriver driver = root.AddComponent<AtmosphereDriver>();
            driver.Configure(root.AddComponent<Camera>(), root.AddComponent<Light>(), new PlanetConfig(Radius, float3.zero),
                new float3(0, 1, 0), PlanetLook.Sky("verdant_planet"), 600f, 1.7f);
            float clearStart = RenderSettings.fogStartDistance, clearEnd = RenderSettings.fogEndDistance;
            driver.SetVisibilityRadius(18f);
            yield return null;
            Object.Destroy(root);
            yield return null;
            try
            {
                Assert.That(driver == null, Is.True);
                Assert.That(RenderSettings.fogStartDistance, Is.EqualTo(clearStart), "weather does not leak out of the run");
                Assert.That(RenderSettings.fogEndDistance, Is.EqualTo(clearEnd));
            }
            finally
            {
                RenderSettings.fogStartDistance = oldStart;
                RenderSettings.fogEndDistance = oldEnd;
                RenderSettings.fog = oldFog;
                RenderSettings.fogMode = oldMode;
            }
        }

        [UnityTest]
        public IEnumerator Day_night_cycle_starfield_and_moon_handoff_transition_smoothly_including_lobby_planet()
        {
            bool oldFog = RenderSettings.fog;
            FogMode oldMode = RenderSettings.fogMode;
            float oldStart = RenderSettings.fogStartDistance, oldEnd = RenderSettings.fogEndDistance;
            Color oldFogColor = RenderSettings.fogColor, oldAmbient = RenderSettings.ambientLight;
            Light oldSun = RenderSettings.sun;

            var root = new GameObject("day-night-test");
            _roots.Add(root);
            var secondRoot = new GameObject("starfield-copy");
            _roots.Add(secondRoot);
            Transform starShell = null, secondShell = null;
            GameObject skyRoot = null;
            try
            {
                var config = new PlanetConfig(Radius, float3.zero);
                Camera cam = root.AddComponent<Camera>();
                cam.transform.position = new Vector3(Radius + 2f, 0f, 0f);
                cam.farClipPlane = 1000f;
                Light sun = new GameObject("Sun").AddComponent<Light>();
                sun.transform.SetParent(root.transform, false);
                sun.type = LightType.Directional;

                Shader skyShader = Shader.Find("Cosmimera/ToonSky");
                Shader starShader = Shader.Find("Cosmimera/Stars");
                Assert.That(skyShader, Is.Not.Null);
                Assert.That(starShader, Is.Not.Null);

                AtmosphereDriver driver = root.AddComponent<AtmosphereDriver>();
                driver.Configure(cam, sun, config, new float3(0f, 1f, 0f), PlanetLook.Sky(LobbyPlanet.PlanetTypeId), 600f, 1.7f);
                SkyDome sky = root.AddComponent<SkyDome>();
                sky.Configure(config, skyShader);
                skyRoot = sky.Root;

                StarField stars = root.AddComponent<StarField>();
                Assert.Throws<ContractException>(() => stars.Configure(null, sun, config, LobbyPlanet.Seed, starShader));
                bool prevReadable = StarField.KeepMeshReadableForTests;
                StarField.KeepMeshReadableForTests = true;
                try
                {
                    stars.Configure(cam, sun, config, LobbyPlanet.Seed, starShader);
                    Assert.Throws<ContractException>(() => stars.Configure(cam, sun, config, LobbyPlanet.Seed, starShader));
                    starShell = stars.Shell;
                    Assert.That(starShell, Is.Not.Null);

                    // Same seed produces an identical starfield mesh across lobby and run planets.
                    StarField second = secondRoot.AddComponent<StarField>();
                    second.Configure(cam, sun, config, LobbyPlanet.Seed, starShader);
                    secondShell = second.Shell;
                    Mesh meshA = starShell.GetComponent<MeshFilter>().sharedMesh;
                    Mesh meshB = secondShell.GetComponent<MeshFilter>().sharedMesh;
                    Assert.That(meshA.vertexCount, Is.EqualTo(StarField.StarCount * 4));
                    Assert.That(meshB.vertices, Is.EqualTo(meshA.vertices));
                    Assert.That(meshB.colors, Is.EqualTo(meshA.colors));
                }
                finally
                {
                    StarField.KeepMeshReadableForTests = prevReadable;
                }
                Object.Destroy(secondRoot);
                _roots.Remove(secondRoot);
                yield return null;

                driver.SetSkyBody(SkyBody.CradleMoon, default);
                MeshRenderer starRenderer = starShell.GetComponent<MeshRenderer>();
                float noonLuma = 0f, midnightLuma = 0f;
                Color prevFog = default;
                bool hasPrevFog = false;

                for (int step = 0; step < 24; step++)
                {
                    driver.SolarTimeForTests = step * 25_000L;
                    yield return null;
                    yield return null;

                    Assert.That(stars.Visibility, Is.InRange(0f, 1f), $"step {step}");
                    Color horizon = Shader.GetGlobalColor("_CosmiSkyHorizon");
                    Color zenith = Shader.GetGlobalColor("_CosmiSkyZenith");
                    Color sunCol = Shader.GetGlobalColor("_CosmiSunColor");
                    Assert.That(float.IsNaN(horizon.r) || float.IsNaN(horizon.g) || float.IsNaN(horizon.b), Is.False, $"horizon NaN step {step}");
                    Assert.That(float.IsNaN(zenith.r) || float.IsNaN(zenith.g) || float.IsNaN(zenith.b), Is.False, $"zenith NaN step {step}");
                    Assert.That(float.IsNaN(sunCol.r) || float.IsNaN(sunCol.g) || float.IsNaN(sunCol.b), Is.False, $"sunCol NaN step {step}");

                    Color fog = RenderSettings.fogColor;
                    if (hasPrevFog)
                    {
                        float delta = Mathf.Max(Mathf.Abs(fog.r - prevFog.r),
                            Mathf.Max(Mathf.Abs(fog.g - prevFog.g), Mathf.Abs(fog.b - prevFog.b)));
                        Assert.That(delta, Is.LessThan(0.55f), $"fog jump at step {step}");
                    }

                    prevFog = fog;
                    hasPrevFog = true;

                    if (step == 0)
                    {
                        noonLuma = horizon.grayscale;
                        Assert.That(stars.Visibility, Is.EqualTo(0f).Within(1e-4f));
                        Assert.That(starRenderer.enabled, Is.False);
                        Assert.That(sun.enabled, Is.True);
                        Assert.That(RenderSettings.sun, Is.EqualTo(sun));
                    }
                    else if (step == 12)
                    {
                        midnightLuma = horizon.grayscale;
                        Assert.That(stars.Visibility, Is.EqualTo(1f).Within(1e-4f));
                        Assert.That(starRenderer.enabled, Is.True);
                        if (driver.MoonLight > 0f)
                        {
                            Assert.That(RenderSettings.sun, Is.Not.EqualTo(sun));
                            Assert.That(sun.enabled, Is.False);
                        }
                    }
                }

                Assert.That(noonLuma, Is.GreaterThan(midnightLuma));

                Object.Destroy(root);
                _roots.Remove(root);
                yield return null;
                Assert.That(starShell == null, Is.True);
                Assert.That(skyRoot == null, Is.True);
                Assert.That(Shader.GetGlobalVector("_CosmiPlanet"), Is.EqualTo(Vector4.zero));
                Assert.That(Shader.GetGlobalColor("_CosmiSkyHorizon"), Is.EqualTo(Color.clear));
                Assert.That(Shader.GetGlobalVector("_CosmiMoon"), Is.EqualTo(Vector4.zero));
            }
            finally
            {
                RenderSettings.fog = oldFog;
                RenderSettings.fogMode = oldMode;
                RenderSettings.fogStartDistance = oldStart;
                RenderSettings.fogEndDistance = oldEnd;
                RenderSettings.fogColor = oldFogColor;
                RenderSettings.ambientLight = oldAmbient;
                RenderSettings.sun = oldSun;
            }
        }

        [UnityTest]
        public IEnumerator Volumetric_atmosphere_switches_tiers_and_disarms_at_night_indoors_and_underwater()
        {
            bool oldFog = RenderSettings.fog;
            FogMode oldMode = RenderSettings.fogMode;
            float oldStart = RenderSettings.fogStartDistance, oldEnd = RenderSettings.fogEndDistance;
            Color oldFogColor = RenderSettings.fogColor, oldAmbient = RenderSettings.ambientLight;
            Light oldSun = RenderSettings.sun;

            var root = new GameObject("volumetric-lifecycle");
            _roots.Add(root);
            try
            {
                var config = new PlanetConfig(Radius, float3.zero);
                Camera cam = root.AddComponent<Camera>();
                cam.transform.position = new Vector3(Radius + 2f, 0f, 0f);
                Light sun = new GameObject("Sun").AddComponent<Light>();
                sun.transform.SetParent(root.transform, false);
                sun.type = LightType.Directional;

                AtmosphereDriver driver = root.AddComponent<AtmosphereDriver>();
                driver.Configure(cam, sun, config, new float3(0f, 1f, 0f), PlanetLook.Sky("verdant_planet"), 600f, 1.7f);
                driver.SolarTimeForTests = 0L;

                driver.VolumetricTier = VolumetricTier.Pc;
                yield return null;
                yield return null;
                Assert.That(driver.DrawingShafts, Is.True);
                Vector4 pcShaft = Shader.GetGlobalVector("_CosmiVolShaft");
                Vector4 pcFog = Shader.GetGlobalVector("_CosmiVolFog");
                Assert.That(pcShaft.y, Is.EqualTo(150f));
                Assert.That(pcShaft.z, Is.EqualTo(24f));
                Assert.That(pcFog.x, Is.GreaterThan(0f));
                Assert.That(pcFog.z, Is.EqualTo(0f), "analytic glow off while shaft pass draws");

                Assert.Throws<ContractException>(() => driver.ShaftBands = -1f);
                driver.ShaftBands = 3f;
                yield return null;
                yield return null;
                Assert.That(Shader.GetGlobalVector("_CosmiVolShaft").w, Is.EqualTo(3f));
                driver.ShaftBands = 0f;

                driver.VolumetricTier = VolumetricTier.Deck;
                yield return null;
                yield return null;
                Assert.That(driver.DrawingShafts, Is.True);
                Vector4 deckShaft = Shader.GetGlobalVector("_CosmiVolShaft");
                Assert.That(deckShaft.y, Is.EqualTo(60f));
                Assert.That(deckShaft.z, Is.EqualTo(12f));

                driver.VolumetricTier = VolumetricTier.Off;
                yield return null;
                yield return null;
                Assert.That(driver.DrawingShafts, Is.False);
                Assert.That(Shader.GetGlobalVector("_CosmiVolShaft"), Is.EqualTo(Vector4.zero));
                Assert.That(Shader.GetGlobalVector("_CosmiVolFog").z, Is.EqualTo(1f), "analytic glow replaces shaft pass");

                driver.VolumetricTier = VolumetricTier.Pc;
                driver.SetFogMedium(FogMedium.FromStrengths(0f, 0f, 0f, 1f, 0f, WeatherKind.Clear, 0f));
                yield return null;
                yield return null;
                Assert.That(Shader.GetGlobalVector("_CosmiVolFog").x, Is.GreaterThan(FogMedium.Clear.DensityPerM));
                Assert.That(Shader.GetGlobalVector("_CosmiVolTint").w, Is.GreaterThan(0.9f));

                driver.SetFogMedium(FogMedium.None);
                yield return null;
                yield return null;
                Assert.That(driver.DrawingShafts, Is.False);
                Assert.That(Shader.GetGlobalVector("_CosmiVolFog"), Is.EqualTo(Vector4.zero));
                Assert.That(Shader.GetGlobalVector("_CosmiVolShaft"), Is.EqualTo(Vector4.zero));

                driver.SetFogMedium(FogMedium.Clear);
                driver.SetUnderwater(5f, Color.cyan, Color.blue);
                yield return null;
                yield return null;
                Assert.That(driver.DrawingShafts, Is.False);
                Assert.That(Shader.GetGlobalVector("_CosmiVolFog"), Is.EqualTo(Vector4.zero));
                Assert.That(Shader.GetGlobalVector("_CosmiVolShaft"), Is.EqualTo(Vector4.zero));

                driver.SetUnderwater(0f, Color.cyan, Color.blue);
                yield return null;
                yield return null;
                Assert.That(driver.DrawingShafts, Is.True);

                driver.SolarTimeForTests = 300_000L;
                yield return null;
                yield return null;
                Assert.That(driver.DrawingShafts, Is.False);
                Assert.That(Shader.GetGlobalVector("_CosmiVolShaft"), Is.EqualTo(Vector4.zero));

                Object.Destroy(root);
                _roots.Remove(root);
                yield return null;
                Assert.That(Shader.GetGlobalVector("_CosmiVolFog"), Is.EqualTo(Vector4.zero));
                Assert.That(Shader.GetGlobalVector("_CosmiVolTint"), Is.EqualTo(Vector4.zero));
                Assert.That(Shader.GetGlobalVector("_CosmiVolShaft"), Is.EqualTo(Vector4.zero));
            }
            finally
            {
                RenderSettings.fog = oldFog;
                RenderSettings.fogMode = oldMode;
                RenderSettings.fogStartDistance = oldStart;
                RenderSettings.fogEndDistance = oldEnd;
                RenderSettings.fogColor = oldFogColor;
                RenderSettings.ambientLight = oldAmbient;
                RenderSettings.sun = oldSun;
            }
        }

        [UnityTest]
        public IEnumerator P1_20_grade_volume_and_fxaa_follow_planet_time_weather_and_quality()
        {
            bool oldFog = RenderSettings.fog;
            FogMode oldMode = RenderSettings.fogMode;
            float oldStart = RenderSettings.fogStartDistance, oldEnd = RenderSettings.fogEndDistance;
            Color oldFogColor = RenderSettings.fogColor, oldAmbient = RenderSettings.ambientLight;
            Light oldSun = RenderSettings.sun;
            ShadingStyle oldStyle = ToonStyle.Current;

            var root = new GameObject("p1-20-grade-volume");
            _roots.Add(root);
            var twilightRoot = new GameObject("p1-20-twilight-grade");
            _roots.Add(twilightRoot);
            try
            {
                var config = new PlanetConfig(Radius, float3.zero);
                Camera cam = root.AddComponent<Camera>();
                cam.transform.position = new Vector3(Radius + 2f, 0f, 0f);
                Light sun = new GameObject("Sun").AddComponent<Light>();
                sun.transform.SetParent(root.transform, false);
                sun.type = LightType.Directional;

                ToonStyle.Apply(ShadingStyle.Cel);
                AtmosphereDriver driver = root.AddComponent<AtmosphereDriver>();
                driver.Configure(cam, sun, config, new float3(0f, 1f, 0f), PlanetLook.Sky("verdant_planet"), 600f, 1.7f);

                Transform gradeTf = root.transform.Find("GradeVolume");
                Assert.That(gradeTf, Is.Not.Null);
                Volume vol = gradeTf.GetComponent<Volume>();
                Assert.That(vol, Is.Not.Null);
                Assert.That(vol.isGlobal, Is.True);
                Assert.That(vol.priority, Is.EqualTo(10f));
                Assert.That(vol.sharedProfile.TryGet(out ColorAdjustments adjust), Is.True);
                Assert.That(vol.sharedProfile.TryGet(out WhiteBalance white), Is.True);
                Assert.That(vol.sharedProfile.TryGet(out SplitToning split), Is.True);

                string quality = QualitySettings.names[QualitySettings.GetQualityLevel()];
                UniversalAdditionalCameraData camData = cam.GetUniversalAdditionalCameraData();
                Assert.That(camData.antialiasing, Is.EqualTo(CameraAntialiasing.For(quality)));

                // Noon (angle 0 -> sun along +X, camera at +X).
                driver.SolarTimeForTests = 0L;
                driver.SetStorm(0f, 0f);
                yield return null;
                yield return null;
                float noonTemp = white.temperature.value;
                float noonSat = adjust.saturation.value;

                // Dusk (~1/4 day -> sun near horizon).
                driver.SolarTimeForTests = 138_000L;
                yield return null;
                yield return null;
                float duskTemp = white.temperature.value;
                Color verdantHighlights = split.highlights.value;
                Color verdantShadows = split.shadows.value;

                // Midnight (half day -> sun along -X).
                driver.SolarTimeForTests = 300_000L;
                yield return null;
                yield return null;
                float nightTemp = white.temperature.value;
                Assert.That(duskTemp, Is.GreaterThan(noonTemp));
                Assert.That(duskTemp, Is.GreaterThan(nightTemp));
                Assert.That(nightTemp, Is.LessThan(noonTemp));

                // Storm desaturates once AtmosphereDriver smooths _stormDark.
                driver.SolarTimeForTests = 0L;
                driver.SetStorm(1f, 0f);
                for (int i = 0; i < 40; i++) yield return null;
                Assert.That(adjust.saturation.value, Is.LessThan(noonSat));

                // Rain and distant silhouettes share the horizon colour. The cloud tops should flash harder.
                Color horizon = RenderSettings.fogColor;
                Color zenith = Shader.GetGlobalColor("_CosmiSkyZenith");
                driver.SetStorm(1f, 1f);
                yield return null;
                float fogRise = RenderSettings.fogColor.grayscale - horizon.grayscale;
                float skyRise = Shader.GetGlobalColor("_CosmiSkyZenith").grayscale - zenith.grayscale;
                Assert.That(fogRise, Is.Positive.And.LessThan(skyRise));
                driver.SetStorm(1f, 0f);
                yield return null;
                Assert.That(RenderSettings.fogColor.grayscale, Is.LessThan(horizon.grayscale + fogRise * 0.1f));

                // Watercolor zeroes the grade.
                ToonStyle.Apply(ShadingStyle.Watercolor);
                yield return null;
                yield return null;
                Assert.That(adjust.saturation.value, Is.Zero);
                Assert.That(adjust.contrast.value, Is.Zero);
                Assert.That(white.temperature.value, Is.Zero);

                // Twilight planet carries distinct split-toning tints at dusk.
                ToonStyle.Apply(ShadingStyle.Cel);
                Camera tCam = twilightRoot.AddComponent<Camera>();
                tCam.transform.position = new Vector3(Radius + 2f, 0f, 0f);
                Light tSun = new GameObject("TwilightSun").AddComponent<Light>();
                tSun.transform.SetParent(twilightRoot.transform, false);
                tSun.type = LightType.Directional;
                AtmosphereDriver tDriver = twilightRoot.AddComponent<AtmosphereDriver>();
                tDriver.Configure(tCam, tSun, config, new float3(0f, 1f, 0f), PlanetLook.Sky("twilight_planet"), 600f, 1.7f);
                tDriver.SolarTimeForTests = 138_000L;
                yield return null;
                yield return null;
                Volume tVol = twilightRoot.transform.Find("GradeVolume").GetComponent<Volume>();
                Assert.That(tVol.sharedProfile.TryGet(out SplitToning tSplit), Is.True);
                Assert.That(tSplit.highlights.value, Is.Not.EqualTo(verdantHighlights));
                Assert.That(tSplit.shadows.value, Is.Not.EqualTo(verdantShadows));

                Object.Destroy(root);
                _roots.Remove(root);
                Object.Destroy(twilightRoot);
                _roots.Remove(twilightRoot);
                yield return null;
                Assert.That(gradeTf == null, Is.True);
            }
            finally
            {
                ToonStyle.Apply(oldStyle);
                RenderSettings.fog = oldFog;
                RenderSettings.fogMode = oldMode;
                RenderSettings.fogStartDistance = oldStart;
                RenderSettings.fogEndDistance = oldEnd;
                RenderSettings.fogColor = oldFogColor;
                RenderSettings.ambientLight = oldAmbient;
                RenderSettings.sun = oldSun;
            }
        }
    }
}
