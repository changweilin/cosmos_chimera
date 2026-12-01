using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using Cosmimera.Planet;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.WorldGen.Tests
{
    public sealed class SettlementPlannerTests
    {
        // Pinned discrete digest of seed 12345 on the RunPlannerTests fixture, isLand null (SettlementPlanner v11: v10 walls,
        // factories and gates plus crop fields, planet-world.md#作物田).
        private const ulong SnapshotSeed12345V11 = 11606166391934522617UL;

        private const float Radius = 640f;
        private readonly List<Object> _created = new List<Object>();
        private PlanetTypeDef _type;
        private List<CreatureDef> _pool;
        private RunPlanVocabulary _vocab;
        private PlanetConfig _planet;

        [SetUp]
        public void SetUp()
        {
            _planet = new PlanetConfig(Radius, float3.zero);
            _type = ScriptableObject.CreateInstance<PlanetTypeDef>();
            _created.Add(_type);
            _type.SetId("verdant_planet");
            _type.Set(new List<string> { "forest", "river_valley" }, new List<Element> { Element.Wood, Element.Water });
            _pool = new List<CreatureDef>();
            foreach (string line in new[] { "wood", "fire", "water" })
            {
                for (int stage = 0; stage < 3; stage++)
                {
                    var c = ScriptableObject.CreateInstance<CreatureDef>();
                    _created.Add(c);
                    c.SetId(line + "_" + stage);
                    Element e = line == "wood" ? Element.Wood : line == "fire" ? Element.Fire : Element.Water;
                    c.Set(line, (CreatureStage)stage, CreatureSizeClass.M, AiStyle.Charge, null, null, 0,
                        new List<EvolutionMaterial>(), new int[10], new List<ElementValue> { new ElementValue(e, 15) },
                        new CreatureStats(78, 25, 25, 25, 25, 25), null, null, "{}", false);
                    _pool.Add(c);
                }
            }

            _vocab = new RunPlanVocabulary(
                new[] { "ruins", "forest", "riverbank", "highland", "coast", "crater", "ice_shelf", "canyon" },
                new[] { "affix_frenzy", "affix_pack", "affix_fog", "affix_bounty" },
                new[] { "chain_a", "chain_b", "chain_c" });
        }

        [TearDown]
        public void TearDown()
        {
            foreach (Object o in _created)
            {
                Object.DestroyImmediate(o);
            }

            _created.Clear();
        }

        private RunPlan Plan(ulong seed, System.Func<float3, bool> isLand = null) =>
            RunPlanner.Generate(_planet, seed, _type, CreatureStage.Adult, _pool, _vocab, isLand);

        private static long EdgeKey(int a, int b) => ((long)math.min(a, b) << 32) | (uint)math.max(a, b);

        [Test]
        public void Roads_form_a_spanning_tree_with_main_roads_on_the_route()
        {
            for (ulong seed = 0; seed < 200; seed++)
            {
                RunPlan plan = Plan(seed);
                RunLayout layout = SettlementPlanner.Generate(_planet, plan, null);
                int loops = 0;
                foreach (RunRoad road in layout.Roads)
                {
                    if (road.Class == RoadClass.Loop) loops++;
                }

                Assert.That(layout.Roads.Count - loops, Is.EqualTo(plan.Regions.Count - 1), $"seed {seed}");
                Assert.That(loops, Is.InRange(0, 2), $"seed {seed}");
                var parent = new int[plan.Regions.Count];
                for (int i = 0; i < parent.Length; i++)
                {
                    parent[i] = i;
                }

                int Find(int x) => parent[x] == x ? x : parent[x] = Find(parent[x]);
                int main = 0;
                foreach (RunRoad road in layout.Roads)
                {
                    CollectionAssert.Contains(plan.Regions[road.FromRegion].Neighbors, road.ToRegion, $"seed {seed}");
                    if (road.Class == RoadClass.Loop)
                    {
                        continue;
                    }

                    int ra = Find(road.FromRegion), rb = Find(road.ToRegion);
                    Assert.That(ra, Is.Not.EqualTo(rb), $"seed {seed}: road closes a cycle");
                    parent[ra] = rb;
                    if (road.Class == RoadClass.Main)
                    {
                        Assert.That(plan.MainRoute[main], Is.EqualTo(road.FromRegion), $"seed {seed}");
                        Assert.That(plan.MainRoute[main + 1], Is.EqualTo(road.ToRegion), $"seed {seed}");
                        Assert.That(road.WidthM, Is.EqualTo(SettlementPlanner.MainWidthM));
                        main++;
                    }
                    else
                    {
                        CollectionAssert.DoesNotContain(plan.MainRoute, road.ToRegion, $"seed {seed}");
                        Assert.That(plan.Regions[road.FromRegion].Hops, Is.EqualTo(plan.Regions[road.ToRegion].Hops - 1));
                        Assert.That(road.WidthM, Is.EqualTo(SettlementPlanner.TrailWidthM));
                    }
                }

                Assert.That(main, Is.EqualTo(plan.MainRoute.Count - 1), $"seed {seed}");
            }
        }

        [Test]
        public void Loop_roads_close_short_cycles_and_appear_on_most_planets()
        {
            int withLoops = 0;
            for (ulong seed = 0; seed < 200; seed++)
            {
                RunPlan plan = Plan(seed);
                RunLayout layout = SettlementPlanner.Generate(_planet, plan, null);
                var adjacent = new System.Collections.Generic.List<int>[plan.Regions.Count];
                for (int r = 0; r < adjacent.Length; r++) adjacent[r] = new System.Collections.Generic.List<int>();
                var joined = new System.Collections.Generic.HashSet<long>();
                bool any = false;
                foreach (RunRoad road in layout.Roads)
                {
                    Assert.That(joined.Add(EdgeKey(road.FromRegion, road.ToRegion)), Is.True, $"seed {seed}: duplicate road");
                    if (road.Class == RoadClass.Loop)
                    {
                        any = true;
                        Assert.That(road.FromRegion, Is.LessThan(road.ToRegion));
                        Assert.That(road.WidthM, Is.EqualTo(SettlementPlanner.TrailWidthM));
                        Assert.That(TreeHops(adjacent, road.FromRegion, road.ToRegion), Is.InRange(2, 3), $"seed {seed}");
                        int boss = plan.MainRoute[plan.MainRoute.Count - 1];
                        Assert.That(road.FromRegion != boss && road.ToRegion != boss, Is.True, $"seed {seed}: loop at the boss");
                        Assert.That(adjacent[road.FromRegion].Count >= 2 && adjacent[road.ToRegion].Count >= 2, Is.True,
                            $"seed {seed}: loop erases a dead end");
                        continue;
                    }

                    adjacent[road.FromRegion].Add(road.ToRegion);
                    adjacent[road.ToRegion].Add(road.FromRegion);
                }

                if (any) withLoops++;
            }

            Assert.That(withLoops, Is.GreaterThan(100));
        }

        private static int TreeHops(System.Collections.Generic.List<int>[] adjacent, int from, int to)
        {
            var depth = new int[adjacent.Length];
            for (int i = 0; i < depth.Length; i++) depth[i] = -1;
            var queue = new System.Collections.Generic.Queue<int>();
            depth[from] = 0;
            queue.Enqueue(from);
            while (queue.Count > 0)
            {
                int at = queue.Dequeue();
                foreach (int n in adjacent[at])
                {
                    if (depth[n] >= 0) continue;
                    depth[n] = depth[at] + 1;
                    queue.Enqueue(n);
                }
            }

            return depth[to];
        }

        [Test]
        public void Road_polylines_are_unit_dense_and_end_on_the_sites()
        {
            RunPlan plan = Plan(7);
            RunLayout layout = SettlementPlanner.Generate(_planet, plan, null);
            foreach (RunRoad road in layout.Roads)
            {
                Assert.That(road.Points.Count, Is.GreaterThanOrEqualTo(3));
                Assert.That(road.Bridge.Count, Is.EqualTo(road.Points.Count));
                Assert.That(road.Points[0], Is.EqualTo(plan.Regions[road.FromRegion].Center));
                Assert.That(road.Points[road.Points.Count - 1], Is.EqualTo(plan.Regions[road.ToRegion].Center));
                for (int i = 0; i < road.Points.Count; i++)
                {
                    Assert.That(math.length(road.Points[i]), Is.EqualTo(1f).Within(1e-4f));
                    Assert.That(road.Bridge[i], Is.False, "no land predicate → no bridges");
                    if (i > 0)
                    {
                        Assert.That(math.distance(road.Points[i - 1], road.Points[i]) * Radius, Is.LessThanOrEqualTo(8f));
                    }
                }
            }
        }

        [Test]
        public void Settlements_cover_landing_route_and_boss()
        {
            SettlementKind[] allowed = SettlementPlanner.AllowedTownKinds(PlanetSize.Moon);
            for (ulong seed = 0; seed < 100; seed++)
            {
                RunPlan plan = Plan(seed);
                RunLayout layout = SettlementPlanner.Generate(_planet, plan, null);
                CollectionAssert.Contains(allowed, layout.Settlements[0].Kind, $"seed {seed}");
                Assert.That(layout.Settlements[0].Region, Is.EqualTo(plan.LandingRegion));
                Assert.That(math.distance(layout.Settlements[0].Center, plan.LandingDirection), Is.LessThan(1e-5f));
                int villages = 0, lairs = 0;
                for (int i = 0; i < layout.Settlements.Count; i++)
                {
                    RunSettlement s = layout.Settlements[i];
                    Assert.That(s.Index, Is.EqualTo(i));
                    if (s.Kind == SettlementKind.Village)
                    {
                        Assert.That(s.Region, Is.EqualTo(plan.MainRoute[1 + villages]), $"seed {seed}");
                        Assert.That(s.BuildingCount, Is.InRange(3, 6));
                        villages++;
                    }
                    else if (s.Kind == SettlementKind.Lair)
                    {
                        Assert.That(s.Region, Is.EqualTo(plan.BossRegion));
                        Assert.That(s.BuildingCount, Is.EqualTo(6));
                        lairs++;
                    }
                    else if (s.Kind == SettlementKind.Ruins)
                    {
                        CollectionAssert.DoesNotContain(plan.MainRoute, s.Region);
                    }
                }

                Assert.That(villages, Is.EqualTo(plan.MainRoute.Count - 2), $"seed {seed}");
                Assert.That(lairs, Is.EqualTo(1), $"seed {seed}");
            }
        }

        [Test]
        public void Buildings_face_along_the_surface_and_do_not_overlap_within_a_settlement()
        {
            for (ulong seed = 0; seed < 50; seed++)
            {
                RunLayout layout = SettlementPlanner.Generate(_planet, Plan(seed), null);
                foreach (RunSettlement s in layout.Settlements)
                {
                    for (int i = s.FirstBuilding; i < s.FirstBuilding + s.BuildingCount; i++)
                    {
                        RunBuilding a = layout.Buildings[i];
                        Assert.That(a.Settlement, Is.EqualTo(s.Index));
                        Assert.That(math.length(a.Direction), Is.EqualTo(1f).Within(1e-4f));
                        Assert.That(math.length(a.Facing), Is.EqualTo(1f).Within(1e-4f));
                        Assert.That(math.abs(math.dot(a.Facing, a.Direction)), Is.LessThan(1e-3f));
                        Assert.That(a.Storeys, Is.GreaterThanOrEqualTo(1));
                        for (int j = s.FirstBuilding; j < i; j++)
                        {
                            RunBuilding b = layout.Buildings[j];
                            // Footprints are boxes; their inscribed circles must not intersect (a conservative check).
                            float gap = math.distance(a.Direction, b.Direction) * Radius;
                            Assert.That(gap, Is.GreaterThan(0.5f * (math.min(a.WidthM, a.DepthM) + math.min(b.WidthM, b.DepthM))),
                                $"seed {seed} settlement {s.Index}");
                        }
                    }
                }
            }
        }

        [Test]
        public void Land_predicate_drops_sea_lots_and_flags_bridges_without_shifting_the_rest()
        {
            // Sea = one hemisphere minus a polar land cap, so RunPlanner always finds land.
            System.Func<float3, bool> isLand = d => d.x > 0f || d.y > 0.9f;
            RunPlan plan = Plan(11, isLand);
            RunLayout dry = SettlementPlanner.Generate(_planet, plan, null);
            RunLayout wet = SettlementPlanner.Generate(_planet, plan, isLand);
            Assert.That(wet.Roads.Count, Is.EqualTo(dry.Roads.Count));
            Assert.That(wet.Settlements.Count, Is.EqualTo(dry.Settlements.Count), "the stream does not depend on land");
            int bridges = 0;
            for (int r = 0; r < wet.Roads.Count; r++)
            {
                CollectionAssert.AreEqual(dry.Roads[r].Points, wet.Roads[r].Points);
                for (int i = 0; i < wet.Roads[r].Points.Count; i++)
                {
                    Assert.That(wet.Roads[r].Bridge[i], Is.EqualTo(!isLand(wet.Roads[r].Points[i])));
                    bridges += wet.Roads[r].Bridge[i] ? 1 : 0;
                }
            }

            foreach (RunBuilding b in wet.Buildings)
            {
                Assert.That(isLand(b.Direction), Is.True);
            }

            Assert.That(wet.Buildings.Count, Is.LessThanOrEqualTo(dry.Buildings.Count));
            Assert.That(bridges, Is.GreaterThan(0), "half the planet is sea, some road must cross it");
        }

        // A ridge system ~60 m across: steep enough that a straight road climbs hard.
        private static float Ridges(float3 d) => 12f * math.sin(d.x * 70f) * math.cos(d.z * 55f) + 6f * math.sin(d.y * 90f);

        private static float WorstGrade(RunRoad road, System.Func<float3, float> ground)
        {
            float worst = 0f;
            for (int i = 1; i < road.Points.Count; i++)
            {
                float run = math.distance(road.Points[i - 1], road.Points[i]) * Radius;
                worst += math.abs(ground(road.Points[i]) - ground(road.Points[i - 1])) / math.max(run, 1e-3f);
            }

            return worst / (road.Points.Count - 1);
        }

        private static float RidgesWithFlatSites(RunPlan plan, float3 d)
        {
            float minDistM = math.distance(d, plan.LandingDirection) * Radius;
            for (int i = 0; i < plan.Regions.Count; i++)
            {
                minDistM = math.min(minDistM, math.distance(d, plan.Regions[i].Center) * Radius);
            }

            return math.smoothstep(35f, 70f, minDistM) * Ridges(d);
        }

        [Test]
        public void Null_ground_equals_the_three_argument_layout()
        {
            RunPlan plan = Plan(42);
            Assert.That(SettlementPlanner.Hash(SettlementPlanner.Generate(_planet, plan, null, null)),
                Is.EqualTo(SettlementPlanner.Hash(SettlementPlanner.Generate(_planet, plan, null))));
        }

        [Test]
        public void Terrain_following_roads_keep_ends_and_settlements_and_climb_less()
        {
            RunPlan plan = Plan(42);
            System.Func<float3, float> ground = d => RidgesWithFlatSites(plan, d);
            RunLayout flat = SettlementPlanner.Generate(_planet, plan, null);
            RunLayout bent = SettlementPlanner.Generate(_planet, plan, null, ground);
            Assert.That(bent.Roads.Count, Is.EqualTo(flat.Roads.Count));
            Assert.That(bent.Buildings.Count, Is.EqualTo(flat.Buildings.Count));
            for (int b = 0; b < flat.Buildings.Count; b++)
            {
                Assert.That(bent.Buildings[b].Direction, Is.EqualTo(flat.Buildings[b].Direction));
            }

            float before = 0f, after = 0f;
            for (int r = 0; r < flat.Roads.Count; r++)
            {
                RunRoad a = flat.Roads[r], b = bent.Roads[r];
                Assert.That(b.Points.Count, Is.EqualTo(a.Points.Count));
                Assert.That(b.Points[0], Is.EqualTo(a.Points[0]));
                Assert.That(b.Points[b.Points.Count - 1], Is.EqualTo(a.Points[a.Points.Count - 1]));
                float span = math.distance(a.Points[0], a.Points[a.Points.Count - 1]) * Radius;
                for (int i = 0; i < a.Points.Count; i++)
                {
                    Assert.That(math.length(b.Points[i]), Is.EqualTo(1f).Within(1e-4f));
                    Assert.That(math.distance(a.Points[i], b.Points[i]) * Radius,
                        Is.LessThanOrEqualTo(math.min(36f, 0.18f * span) + 0.5f), $"road {r} vertex {i}");
                }

                before += WorstGrade(a, ground);
                after += WorstGrade(b, ground);
            }

            Assert.That(after, Is.LessThan(before), "relaxed roads must climb less on average");
            Assert.That(SettlementPlanner.Hash(SettlementPlanner.Generate(_planet, plan, null, ground)),
                Is.EqualTo(SettlementPlanner.Hash(bent)), "same inputs, same roads");
        }

        [Test]
        public void Slope_helpers_enforce_contracts_and_8_percent_boundary()
        {
            float3 up = new float3(0f, 1f, 0f);
            float3 north = new float3(0f, 0f, 1f);
            Assert.Throws<ContractException>(() => SettlementPlanner.MaxSlopeAt(float3.zero, Radius, 3f, null));
            Assert.Throws<ContractException>(() => SettlementPlanner.MaxSlopeAt(up, 0f, 3f, null));
            Assert.Throws<ContractException>(() => SettlementPlanner.MaxSlopeAt(up, Radius, 0f, null));
            Assert.Throws<ContractException>(() => SettlementPlanner.IsFlatSite(float3.zero, Radius, 12f, null));
            Assert.Throws<ContractException>(() => SettlementPlanner.IsFlatSite(up, 0f, 12f, null));
            Assert.Throws<ContractException>(() => SettlementPlanner.IsFlatSite(up, Radius, 0f, null));
            Assert.Throws<ContractException>(() => SettlementPlanner.IsFlatSite(up, Radius, 12f, null, -0.01f));
            Assert.Throws<ContractException>(() => SettlementPlanner.IsFlatFootprint(float3.zero, north, 4f, 4f, Radius, null));
            Assert.Throws<ContractException>(() => SettlementPlanner.IsFlatFootprint(up, up, 4f, 4f, Radius, null));
            Assert.Throws<ContractException>(() => SettlementPlanner.IsFlatFootprint(up, north, 0f, 4f, Radius, null));
            Assert.Throws<ContractException>(() => SettlementPlanner.IsFlatFootprint(up, north, 4f, 4f, 0f, null));
            Assert.Throws<ContractException>(() => SettlementPlanner.IsFlatFootprint(up, north, 4f, 4f, Radius, null, -0.01f));

            System.Func<float3, float> Ramp(float grade) => d => d.x * Radius * grade;
            Assert.That(SettlementPlanner.MaxSlopeAt(up, Radius, 3f, Ramp(0.079f)), Is.LessThanOrEqualTo(SettlementPlanner.MaxSettlementSlope));
            Assert.That(SettlementPlanner.IsFlatSite(up, Radius, 12f, Ramp(0.079f)), Is.True);
            Assert.That(SettlementPlanner.IsFlatFootprint(up, north, 7f, 6f, Radius, Ramp(0.079f)), Is.True);

            Assert.That(SettlementPlanner.MaxSlopeAt(up, Radius, 3f, Ramp(0.081f)), Is.GreaterThan(SettlementPlanner.MaxSettlementSlope));
            Assert.That(SettlementPlanner.IsFlatSite(up, Radius, 12f, Ramp(0.081f)), Is.False);
            Assert.That(SettlementPlanner.IsFlatFootprint(up, north, 7f, 6f, Radius, Ramp(0.081f)), Is.False);
        }

        [Test]
        public void Settlements_relocate_off_steep_slopes_onto_8_percent_plateaus()
        {
            RunPlan plan = Plan(19);
            float3 rawStart = plan.LandingDirection;
            PlanetFrame frame = PlanetFrame.FromUp(rawStart);
            float3 plateau = math.normalize(rawStart * Radius + frame.East * 48f);

            // Steep 25% slope everywhere except a flat 36 m plateau shifted 48 m east of LandingDirection.
            float Ground(float3 d)
            {
                float distToPlateau = math.distance(d, plateau) * Radius;
                float steep = (d.x + d.y + d.z) * Radius * 0.25f;
                return math.smoothstep(32f, 48f, distToPlateau) * steep;
            }

            RunLayout layout = SettlementPlanner.Generate(_planet, plan, null, Ground);
            RunSettlement start = layout.Settlements[0];
            Assert.That(math.distance(start.Center, rawStart) * Radius, Is.GreaterThan(15f),
                "starting town must relocate off the steep landing slope");
            Assert.That(SettlementPlanner.IsFlatSite(start.Center, Radius, 12f, Ground, SettlementPlanner.MaxSettlementSlope), Is.True);
            Assert.That(start.BuildingCount, Is.GreaterThan(0));
            for (int b = start.FirstBuilding; b < start.FirstBuilding + start.BuildingCount; b++)
            {
                RunBuilding bld = layout.Buildings[b];
                Assert.That(SettlementPlanner.IsFlatFootprint(bld.Direction, bld.Facing, bld.WidthM, bld.DepthM,
                    Radius, Ground, SettlementPlanner.MaxSettlementSlope), Is.True, $"building {b} exceeded 8% slope");
            }

            // First main road starts at the relocated town anchor.
            Assert.That(math.distance(layout.Roads[0].Points[0], start.Center), Is.LessThan(1e-4f));
        }

        [Test]
        public void Same_inputs_give_the_same_layout()
        {
            RunPlan plan = Plan(42);
            Assert.That(SettlementPlanner.Hash(SettlementPlanner.Generate(_planet, plan, null)),
                Is.EqualTo(SettlementPlanner.Hash(SettlementPlanner.Generate(_planet, plan, null))));
            Assert.That(SettlementPlanner.Hash(SettlementPlanner.Generate(_planet, plan, null)),
                Is.Not.EqualTo(SettlementPlanner.Hash(SettlementPlanner.Generate(_planet, Plan(43), null))));
        }

        [TestCase(PlanetSize.Asteroid, 320f, new[] { SettlementKind.Tribe })]
        [TestCase(PlanetSize.Moon, 640f, new[] { SettlementKind.Tribe, SettlementKind.Town })]
        [TestCase(PlanetSize.Planet, 960f, new[] { SettlementKind.Tribe, SettlementKind.Town, SettlementKind.City })]
        [TestCase(PlanetSize.Supergiant, 1280f, new[] { SettlementKind.Tribe, SettlementKind.Town, SettlementKind.City, SettlementKind.CityState })]
        public void Starting_town_kind_matches_planet_size(PlanetSize size, float radius, SettlementKind[] expected)
        {
            CollectionAssert.AreEqual(expected, SettlementPlanner.AllowedTownKinds(size));
            var planet = new PlanetConfig(radius, float3.zero);
            var seen = new HashSet<SettlementKind>();
            for (ulong seed = 0; seed < 60; seed++)
            {
                RunPlan plan = RunPlanner.Generate(planet, seed, _type, CreatureStage.Adult, _pool, _vocab, null);
                RunLayout layout = SettlementPlanner.Generate(planet, plan, null);
                RunSettlement start = layout.Settlements[0];
                Assert.That(start.Region, Is.EqualTo(plan.LandingRegion));
                Assert.That(math.distance(start.Center, plan.LandingDirection), Is.LessThan(1e-5f));
                CollectionAssert.Contains(expected, start.Kind, $"size {size} seed {seed}");
                seen.Add(start.Kind);
            }

            Assert.That(seen.Count, Is.EqualTo(expected.Length), $"size {size} should produce all allowed town kinds");
        }

        [Test]
        public void Contract_violations_throw()
        {
            RunPlan plan = Plan(1);
            Assert.Throws<ContractException>(() => SettlementPlanner.Generate(default, plan, null));
            Assert.Throws<ContractException>(() => SettlementPlanner.Generate(_planet, null, null));
            Assert.Throws<ContractException>(() => SettlementPlanner.Hash(null));
            Assert.Throws<System.ArgumentOutOfRangeException>(() => SettlementPlanner.AllowedTownKinds((PlanetSize)99));
        }

        [Test]
        public void Non_mainland_settlements_only_spawn_on_planet_plus_and_start_stays_on_land()
        {
            // Continent around (0,1,0), ocean midband, and an island cap near (0,-1,0).
            System.Func<float3, bool> archipelagic = d => d.y > 0.35f || d.y < -0.75f;
            foreach (float smallRadius in new[] { 320f, 640f })
            {
                var p = new PlanetConfig(smallRadius, float3.zero);
                RunPlan plan = RunPlanner.Generate(p, 7, _type, CreatureStage.Adult, _pool, _vocab, archipelagic);
                RunLayout layout = SettlementPlanner.Generate(p, plan, archipelagic);
                Assert.That(layout.Settlements[0].Domain, Is.EqualTo(SettlementDomain.Land));
                foreach (RunSettlement s in layout.Settlements)
                {
                    Assert.That(s.Domain, Is.EqualTo(SettlementDomain.Land), $"radius {smallRadius}");
                    Assert.That(s.Kind, Is.Not.EqualTo(SettlementKind.SkyTribe));
                    Assert.That(s.Kind, Is.Not.EqualTo(SettlementKind.DeepSeaCity));
                    Assert.That(s.Kind, Is.Not.EqualTo(SettlementKind.IslandSettlement));
                }
            }

            foreach (float bigRadius in new[] { 960f, 1280f })
            {
                var p = new PlanetConfig(bigRadius, float3.zero);
                bool sawSky = false, sawDeep = false, sawIsland = false;
                for (ulong seed = 0; seed < 12 && (!sawSky || !sawDeep || !sawIsland); seed++)
                {
                    RunPlan plan = RunPlanner.Generate(p, seed, _type, CreatureStage.Adult, _pool, _vocab, archipelagic);
                    RunLayout layout = SettlementPlanner.Generate(p, plan, archipelagic);
                    Assert.That(layout.Settlements[0].Domain, Is.EqualTo(SettlementDomain.Land));
                    foreach (RunSettlement s in layout.Settlements)
                    {
                        if (s.Kind == SettlementKind.SkyTribe)
                        {
                            sawSky = true;
                            Assert.That(s.Domain, Is.EqualTo(SettlementDomain.SkyIsland));
                            Assert.That(s.AltitudeM, Is.InRange(1f, bigRadius));
                            Assert.That(s.BuildingCount, Is.InRange(2, 3));
                        }
                        else if (s.Kind == SettlementKind.DeepSeaCity)
                        {
                            sawDeep = true;
                            Assert.That(s.Domain, Is.EqualTo(SettlementDomain.DeepSea));
                            Assert.That(s.AltitudeM, Is.LessThan(-1f));
                            Assert.That(s.BuildingCount, Is.InRange(1, 4));
                            for (int b = s.FirstBuilding; b < s.FirstBuilding + s.BuildingCount; b++)
                            {
                                Assert.That(archipelagic(layout.Buildings[b].Direction), Is.False);
                            }
                        }
                        else if (s.Kind == SettlementKind.IslandSettlement)
                        {
                            sawIsland = true;
                            Assert.That(s.Domain, Is.EqualTo(SettlementDomain.Island));
                            Assert.That(s.BuildingCount, Is.InRange(1, 3));
                            for (int b = s.FirstBuilding; b < s.FirstBuilding + s.BuildingCount; b++)
                            {
                                Assert.That(archipelagic(layout.Buildings[b].Direction), Is.True);
                            }
                        }
                    }
                }

                Assert.That(sawSky, Is.True, $"radius {bigRadius} should place a SkyTribe");
                Assert.That(sawDeep, Is.True, $"radius {bigRadius} should place a DeepSeaCity");
                Assert.That(sawIsland, Is.True, $"radius {bigRadius} should place an IslandSettlement");
            }
        }

        private RunPlan BigPlan(ulong seed, out PlanetConfig planet)
        {
            planet = new PlanetConfig(1280f, float3.zero);
            return RunPlanner.Generate(planet, seed, _type, CreatureStage.Adult, _pool, _vocab, null);
        }

        // Synthetic coast (a southern sea with a wavy shore) and rolling ground of ±5 % R, so walls, gates and factories
        // are also exercised where lots relocate, roads bend round slopes and rings reach the water.
        private static bool TerrainLand(float3 d) => d.y > -0.35f + 0.08f * math.sin(9f * d.x);

        private static System.Func<float3, float> TerrainGround(float radius) =>
            d => 0.05f * radius * math.sin(6f * d.x + 1f) * math.cos(5f * d.z) + 0.01f * radius * math.sin(23f * d.y);

        private RunLayout BigLayout(ulong seed, bool terrain, out PlanetConfig planet)
        {
            planet = new PlanetConfig(1280f, float3.zero);
            System.Func<float3, bool> isLand = terrain ? TerrainLand : (System.Func<float3, bool>)null;
            RunPlan plan = RunPlanner.Generate(planet, seed, _type, CreatureStage.Adult, _pool, _vocab, isLand);
            return SettlementPlanner.Generate(planet, plan, isLand, terrain ? TerrainGround(planet.Radius) : null);
        }

        private static float SegmentDistanceM(float3 p, float3 a, float3 b, float radius)
        {
            float3 ab = b - a;
            float t = math.saturate(math.dot(p - a, ab) / math.max(math.lengthsq(ab), 1e-12f));
            return math.distance(p, a + ab * t) * radius;
        }

        [Test]
        public void Walls_ring_the_walled_settlements_outside_every_building()
        {
            for (ulong seed = 0; seed < 12; seed++)
            {
                RunPlan plan = BigPlan(seed, out PlanetConfig planet);
                RunLayout layout = SettlementPlanner.Generate(planet, plan, null);
                var walled = new HashSet<int>();
                foreach (RunWall w in layout.Walls)
                {
                    RunSettlement s = layout.Settlements[w.Settlement];
                    Assert.That(SettlementPlanner.TryWallKind(s.Kind, out WallKind kind), Is.True, $"seed {seed}: {s.Kind} has no wall");
                    Assert.That(w.Kind, Is.EqualTo(kind));
                    Assert.That(s.Domain, Is.EqualTo(SettlementDomain.Land));
                    Assert.That(w.ThicknessM, Is.EqualTo(SettlementPlanner.WallThicknessM(kind)));
                    Assert.That(math.length(w.A), Is.EqualTo(1f).Within(1e-4f));
                    Assert.That(math.distance(w.A, w.B) * planet.Radius, Is.InRange(0.3f, 2.2f), "short segments");
                    switch (kind)
                    {
                        case WallKind.Stone: Assert.That(w.HeightM, Is.InRange(3f, 10f)); break;
                        case WallKind.Palisade: Assert.That(w.HeightM, Is.InRange(3f, 4.5f)); break;
                        case WallKind.Hedge: Assert.That(w.HeightM, Is.EqualTo(3f).Within(1e-4f)); break;
                        default: Assert.That(w.HeightM, Is.InRange(0.9f, 10f)); break;
                    }

                    walled.Add(w.Settlement);
                    for (int i = s.FirstBuilding; i < s.FirstBuilding + s.BuildingCount; i++)
                    {
                        RunBuilding b = layout.Buildings[i];
                        float halfDiagonal = 0.5f * math.sqrt(b.WidthM * b.WidthM + b.DepthM * b.DepthM);
                        Assert.That(SegmentDistanceM(b.Direction, w.A, w.B, planet.Radius),
                            Is.GreaterThan(halfDiagonal + SettlementPlanner.WallClearM - 0.5f), $"seed {seed}: wall through a building");
                    }
                }

                foreach (RunSettlement s in layout.Settlements)
                {
                    bool expect = s.Domain == SettlementDomain.Land && s.BuildingCount > 0 &&
                                  SettlementPlanner.TryWallKind(s.Kind, out _);
                    Assert.That(walled.Contains(s.Index), Is.EqualTo(expect), $"seed {seed}: {s.Kind} #{s.Index}");
                }
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Every_road_leaves_a_walled_settlement_through_a_gate(bool terrain)
        {
            for (ulong seed = 0; seed < 6; seed++)
            {
                RunLayout layout = BigLayout(seed, terrain, out PlanetConfig planet);
                Assert.That(layout.Gates.Count, Is.GreaterThan(0), $"seed {seed}");
                foreach (RunGate g in layout.Gates)
                {
                    Assert.That(math.abs(math.dot(g.Along, g.Direction)), Is.LessThan(1e-3f));
                    Assert.That(g.WidthM, Is.GreaterThanOrEqualTo(SettlementPlanner.TrailWidthM + 2f * SettlementPlanner.GateMarginM - 0.05f));
                }

                // Walk each road in 1 m steps: no wall segment may stand on the paved width.
                foreach (RunRoad road in layout.Roads)
                {
                    for (int i = 0; i + 1 < road.Points.Count; i++)
                    {
                        int steps = math.max(1, (int)math.ceil(math.distance(road.Points[i], road.Points[i + 1]) * planet.Radius));
                        for (int k = 0; k < steps; k++)
                        {
                            float3 p = math.normalize(math.lerp(road.Points[i], road.Points[i + 1], k / (float)steps));
                            foreach (RunWall w in layout.Walls)
                            {
                                if (math.distance(p, w.A) * planet.Radius > 6f) continue;
                                Assert.That(SegmentDistanceM(p, w.A, w.B, planet.Radius),
                                    Is.GreaterThan(road.WidthM * 0.5f + w.ThicknessM * 0.5f),
                                    $"seed {seed}: {w.Kind} wall of #{w.Settlement} across a road");
                            }
                        }
                    }
                }
            }
        }

        [Test]
        public void Ruin_walls_are_broken_and_kept_walls_are_whole()
        {
            int ruins = 0;
            for (ulong seed = 0; seed < 20; seed++)
            {
                RunPlan plan = BigPlan(seed, out PlanetConfig planet);
                RunLayout layout = SettlementPlanner.Generate(planet, plan, null);
                var segments = new Dictionary<int, int>();
                var heights = new Dictionary<int, HashSet<float>>();
                var ring = new Dictionary<int, float>();
                foreach (RunWall w in layout.Walls)
                {
                    segments[w.Settlement] = segments.TryGetValue(w.Settlement, out int n) ? n + 1 : 1;
                    if (!heights.TryGetValue(w.Settlement, out HashSet<float> set)) heights[w.Settlement] = set = new HashSet<float>();
                    set.Add(w.HeightM);
                    float d = math.distance(layout.Settlements[w.Settlement].Center, w.A) * planet.Radius;
                    ring[w.Settlement] = ring.TryGetValue(w.Settlement, out float r) ? math.max(r, d) : d;
                }

                foreach (KeyValuePair<int, int> kv in segments)
                {
                    RunSettlement s = layout.Settlements[kv.Key];
                    SettlementPlanner.TryWallKind(s.Kind, out WallKind kind);
                    int full = (int)math.ceil(2f * math.PI * ring[kv.Key] / SettlementPlanner.WallSegmentM(kind));
                    if (kind == WallKind.Ruin)
                    {
                        ruins++;
                        Assert.That(heights[kv.Key].Count, Is.GreaterThan(1), $"seed {seed}: ruin heights vary per segment");
                        // Gaps take at least 10 % of the ring.
                        Assert.That(kv.Value, Is.LessThanOrEqualTo(full * 0.92f), $"seed {seed}");
                    }
                    else
                    {
                        Assert.That(heights[kv.Key].Count, Is.EqualTo(1), $"seed {seed}: one height per {kind}");
                        Assert.That(kv.Value, Is.GreaterThan(full * 0.5f), $"seed {seed}: {kind} only opens at its gates");
                    }
                }
            }

            Assert.That(ruins, Is.GreaterThan(5));
        }

        [Test]
        public void Cities_and_some_ruins_hold_one_factory_and_nothing_else_does()
        {
            int cityFactories = 0, cities = 0, ruinFactories = 0, ruins = 0;
            for (ulong seed = 0; seed < 40; seed++)
            {
                RunPlan plan = BigPlan(seed, out PlanetConfig planet);
                RunLayout layout = SettlementPlanner.Generate(planet, plan, null);
                foreach (RunSettlement s in layout.Settlements)
                {
                    int factories = 0;
                    for (int i = s.FirstBuilding; i < s.FirstBuilding + s.BuildingCount; i++)
                    {
                        RunBuilding b = layout.Buildings[i];
                        if (b.Kind != BuildingKind.Factory) continue;
                        factories++;
                        Assert.That(b.WidthM, Is.EqualTo(20f));
                        Assert.That(b.DepthM, Is.EqualTo(14f));
                        Assert.That(b.Storeys, Is.EqualTo(2));
                    }

                    Assert.That(factories, Is.LessThanOrEqualTo(1), $"seed {seed}");
                    if (s.Kind == SettlementKind.City || s.Kind == SettlementKind.CityState)
                    {
                        cities++;
                        cityFactories += factories;
                    }
                    else if (s.Kind == SettlementKind.Ruins)
                    {
                        ruins++;
                        ruinFactories += factories;
                    }
                    else
                    {
                        Assert.That(factories, Is.Zero, $"seed {seed}: factory in a {s.Kind}");
                    }
                }
            }

            Assert.That(cities, Is.GreaterThan(5));
            Assert.That(cityFactories, Is.EqualTo(cities), "with no land or ground test every city finds a lot");
            Assert.That(ruinFactories, Is.InRange(ruins / 8, ruins / 2), "about 30 % of ruins");
        }

        // REQ: RunGate.WidthM Post; review P3-14-O2 (a road grazing the ring from outside opened a 1.99 m gap, terrain seed 5).
        [Test]
        public void A_gate_is_at_least_as_wide_as_its_road_plus_margins()
        {
            int gates = 0;
            foreach (bool terrain in new[] { false, true })
            {
                for (ulong seed = 0; seed < 12; seed++)
                {
                    RunLayout layout = BigLayout(seed, terrain, out PlanetConfig planet);
                    foreach (RunGate g in layout.Gates)
                    {
                        gates++;
                        foreach (RunRoad road in layout.Roads)
                        {
                            foreach (float3 p in road.Points)
                            {
                                if (math.distance(p, g.Direction) * planet.Radius > road.WidthM * 0.5f + SettlementPlanner.GateMarginM) continue;
                                Assert.That(g.WidthM, Is.GreaterThanOrEqualTo(road.WidthM + 2f * SettlementPlanner.GateMarginM - 0.01f),
                                    $"terrain {terrain} seed {seed}: gate of #{g.Settlement} for a {road.WidthM} m road");
                                break;
                            }
                        }
                    }
                }
            }

            Assert.That(gates, Is.GreaterThan(50));
        }

        // REQ: settlement-structures.md#工廠; review P3-14-O1 (the lot search only kept off its own road axis).
        [Test]
        public void Factories_keep_off_every_road()
        {
            int factories = 0;
            foreach (bool terrain in new[] { false, true })
            {
                for (ulong seed = 0; seed < 40; seed++)
                {
                    RunLayout layout = BigLayout(seed, terrain, out PlanetConfig planet);
                    foreach (RunBuilding b in layout.Buildings)
                    {
                        if (b.Kind != BuildingKind.Factory) continue;
                        factories++;
                        float3 up = math.normalize(b.Direction);
                        float3 fwd = math.normalize(b.Facing - up * math.dot(b.Facing, up));
                        float3 across = math.normalize(math.cross(up, fwd));
                        foreach (RunRoad road in layout.Roads)
                        {
                            for (int i = 0; i + 1 < road.Points.Count; i++)
                            {
                                if (math.distance(road.Points[i], up) * planet.Radius > 40f) continue;
                                int steps = math.max(1, (int)math.ceil(math.distance(road.Points[i], road.Points[i + 1]) * planet.Radius * 2f));
                                for (int k = 0; k <= steps; k++)
                                {
                                    float3 rel = (math.normalize(math.lerp(road.Points[i], road.Points[i + 1], k / (float)steps)) - up) * planet.Radius;
                                    bool inside = math.abs(math.dot(rel, across)) < b.WidthM * 0.5f + road.WidthM * 0.5f &&
                                                  math.abs(math.dot(rel, fwd)) < b.DepthM * 0.5f + road.WidthM * 0.5f;
                                    Assert.That(inside, Is.False, $"terrain {terrain} seed {seed}: factory of #{b.Settlement} on a {road.Class} road");
                                }
                            }
                        }
                    }
                }
            }

            Assert.That(factories, Is.GreaterThan(100));
        }

        [Test]
        public void Walls_and_factories_repeat_for_the_same_seed()
        {
            RunPlan plan = BigPlan(9, out PlanetConfig planet);
            RunLayout a = SettlementPlanner.Generate(planet, plan, null);
            RunLayout b = SettlementPlanner.Generate(planet, plan, null);
            Assert.That(b.Walls.Count, Is.EqualTo(a.Walls.Count));
            Assert.That(b.Gates.Count, Is.EqualTo(a.Gates.Count));
            for (int i = 0; i < a.Walls.Count; i++)
            {
                Assert.That(b.Walls[i].A, Is.EqualTo(a.Walls[i].A));
                Assert.That(b.Walls[i].HeightM, Is.EqualTo(a.Walls[i].HeightM));
            }

            Assert.That(SettlementPlanner.Hash(b), Is.EqualTo(SettlementPlanner.Hash(a)));
        }

        // REQ: settlement-structures.md#城牆 (Q-W63) — seed 3's city-state #0 is reached by no road and was sealed in v7.
        [TestCase(false)]
        [TestCase(true)]
        public void Every_walled_settlement_but_a_ruin_has_a_gate(bool terrain)
        {
            for (ulong seed = 0; seed < 12; seed++)
            {
                RunLayout layout = BigLayout(seed, terrain, out PlanetConfig planet);
                var walled = new HashSet<int>();
                var gated = new HashSet<int>();
                foreach (RunWall w in layout.Walls)
                {
                    if (w.Kind != WallKind.Ruin) walled.Add(w.Settlement);
                }

                foreach (RunGate g in layout.Gates)
                {
                    gated.Add(g.Settlement);
                    Assert.That(g.WidthM, Is.GreaterThanOrEqualTo(SettlementPlanner.TrailWidthM + 2f * SettlementPlanner.GateMarginM - 0.01f),
                        $"seed {seed}: gate of #{g.Settlement} narrower than a trail's");
                }

                foreach (int s in walled)
                {
                    Assert.That(gated.Contains(s), Is.True, $"seed {seed}: walled #{s} ({layout.Settlements[s].Kind}) has no gate");
                }
            }
        }

        [Test]
        public void Walkers_come_and_go_through_the_gates_without_touching_a_wall()
        {
            int walks = 0;
            for (ulong seed = 0; seed < 6; seed++)
            {
                RunPlan plan = BigPlan(seed, out PlanetConfig planet);
                RunLayout layout = SettlementPlanner.Generate(planet, plan, null);
                var routes = new WallRoutes(planet, layout);
                foreach (RunSettlement s in layout.Settlements)
                {
                    var walls = new List<RunWall>();
                    float ring = 0f;
                    foreach (RunWall w in layout.Walls)
                    {
                        if (w.Settlement != s.Index || w.Kind == WallKind.Ruin) continue;
                        walls.Add(w);
                        ring = math.max(ring, math.distance(s.Center, w.A) * planet.Radius);
                    }

                    if (walls.Count == 0) continue;
                    float3 e1 = math.normalize(math.cross(s.Center, new float3(0f, 0f, 1f)));
                    float3 e2 = math.cross(s.Center, e1);
                    for (int k = 0; k < 4; k++)
                    {
                        float a = k * 1.571f + seed;
                        float3 outside = math.normalize(s.Center + (e1 * math.cos(a) + e2 * math.sin(a)) * ((ring + 12f) / planet.Radius));
                        foreach ((float3 from, float3 to) in new[] { (outside, s.Center), (s.Center, outside) })
                        {
                            walks++;
                            float3 p = from;
                            int steps = 0;
                            while (math.distance(p, to) * planet.Radius > 1f)
                            {
                                Assert.That(++steps, Is.LessThan(4000), $"seed {seed}: walker lost round {s.Kind} #{s.Index}");
                                float3 aim = routes.Via(p, to);
                                p = math.normalize(p + math.normalize(aim - p * math.dot(aim, p)) * (0.3f / planet.Radius));
                                foreach (RunWall w in walls)
                                {
                                    float wallM = SegmentDistanceM(p, w.A, w.B, planet.Radius);
                                    if (wallM > w.ThicknessM * 0.5f + 0.4f) continue;
                                    var gates = new List<string>();
                                    foreach (RunGate g in layout.Gates)
                                    {
                                        if (g.Settlement == s.Index) gates.Add($"{math.distance(p, g.Direction) * planet.Radius:F1}m/w{g.WidthM:F1}");
                                    }

                                    Assert.Fail($"seed {seed}: walker through the {w.Kind} wall of #{s.Index} ({s.Kind}): {wallM:F2} m, " +
                                                $"{(from.Equals(s.Center) ? "out" : "in")}bound k {k} step {steps}, " +
                                                $"from centre {math.distance(p, s.Center) * planet.Radius:F2} of ring {ring:F1}, " +
                                                $"aim from centre {math.distance(routes.Via(p, to), s.Center) * planet.Radius:F2}, gates [{string.Join(", ", gates)}]");
                                }
                            }
                        }
                    }
                }
            }

            Assert.That(walks, Is.GreaterThan(20));
        }

        [Test]
        public void Wall_routes_leave_a_clear_way_alone_and_check_their_inputs()
        {
            RunPlan plan = BigPlan(3, out PlanetConfig planet);
            RunLayout layout = SettlementPlanner.Generate(planet, plan, null);
            var routes = new WallRoutes(planet, layout);
            Assert.That(layout.Walls.Count, Is.GreaterThan(0));
            float3 c = layout.Settlements[layout.Walls[0].Settlement].Center;
            float3 step = math.normalize(c + math.normalize(math.cross(c, new float3(0f, 0f, 1f))) * (2f / planet.Radius));
            Assert.That(routes.Via(c, step), Is.EqualTo(step), "both ends inside one ring: straight on");
            Assert.Throws<ContractException>(() => routes.Via(float3.zero, c));
            Assert.Throws<ContractException>(() => new WallRoutes(planet, null));
        }

        // REQ: planet-world.md#作物田 (P3-21, Q-W69).
        [Test]
        public void Crop_fields_lie_on_land_outside_their_town_and_clear_of_roads_buildings_and_each_other()
        {
            int settled = 0, wild = 0;
            for (ulong seed = 0; seed < 8; seed++)
            {
                foreach (bool terrain in new[] { false, true })
                {
                    RunLayout layout = BigLayout(seed, terrain, out PlanetConfig planet);
                    var clearance = new LayoutClearance(planet, layout, 0f);
                    var perSettlement = new Dictionary<int, int>();
                    int wildHere = 0;
                    var plants = new List<float3>();
                    for (int i = 0; i < layout.CropFields.Count; i++)
                    {
                        RunCropField f = layout.CropFields[i];
                        float halfDiag = 0.5f * f.SizeM * math.SQRT2;
                        Assert.That(f.SizeM, Is.EqualTo(CropFields.SizeOf(f.Form)));
                        Assert.That(math.abs(math.dot(f.Facing, f.Direction)), Is.LessThan(1e-3f));
                        Assert.That(clearance.IsOnCropField(f.Direction, 0f) && !clearance.IsClear(f.Direction), Is.True,
                            "scatter keeps out of fields");
                        if (f.Settlement >= 0)
                        {
                            RunSettlement s = layout.Settlements[f.Settlement];
                            Assert.That(LayoutClearance.IsInhabited(s.Kind) && s.Domain == SettlementDomain.Land, Is.True);
                            perSettlement[f.Settlement] = perSettlement.TryGetValue(f.Settlement, out int n) ? n + 1 : 1;
                            foreach (RunWall w in layout.Walls)
                            {
                                if (w.Settlement != f.Settlement) continue;
                                Assert.That(SegmentDistanceM(f.Direction, w.A, w.B, planet.Radius), Is.GreaterThan(halfDiag),
                                    $"seed {seed}: field {i} reaches into its wall ring");
                            }
                        }
                        else
                        {
                            wildHere++;
                        }

                        plants.Clear();
                        CropFields.Plants(f, planet.Radius, plants);
                        foreach (float3 p in plants)
                        {
                            Assert.That(clearance.IsOnRoad(p, 0f), Is.False, $"seed {seed}: field {i} on a road");
                            Assert.That(clearance.IsInsideBuilding(p, 0f), Is.False, $"seed {seed}: field {i} in a building");
                            if (terrain) Assert.That(TerrainLand(p), Is.True, $"seed {seed}: field {i} in the sea");
                            for (int j = 0; j < layout.CropFields.Count; j++)
                            {
                                if (j != i) Assert.That(CropFields.Contains(layout.CropFields[j], p, planet.Radius, 0f), Is.False,
                                    $"seed {seed}: fields {i} and {j} overlap");
                            }
                        }
                    }

                    foreach (KeyValuePair<int, int> kv in perSettlement)
                    {
                        Assert.That(kv.Value, Is.LessThanOrEqualTo(SettlementPlanner.CropFieldCount(layout.Settlements[kv.Key].Kind)));
                    }

                    Assert.That(wildHere, Is.LessThanOrEqualTo(10));
                    settled += perSettlement.Count;
                    wild += wildHere;
                }
            }

            Assert.That(settled, Is.GreaterThan(8), "settlements get fields");
            Assert.That(wild, Is.GreaterThan(8), "the wild gets terraces and orchards");
        }

        [Test]
        public void Crop_fields_are_reproducible_and_drawn_on_their_own_stream()
        {
            RunLayout a = BigLayout(5, true, out _), b = BigLayout(5, true, out _);
            Assert.That(SettlementPlanner.Hash(b), Is.EqualTo(SettlementPlanner.Hash(a)));
            Assert.That(b.CropFields.Count, Is.EqualTo(a.CropFields.Count));
            for (int i = 0; i < a.CropFields.Count; i++)
            {
                Assert.That(b.CropFields[i].Direction, Is.EqualTo(a.CropFields[i].Direction));
                Assert.That(b.CropFields[i].Kind, Is.EqualTo(a.CropFields[i].Kind));
            }

            Assert.That(SettlementPlanner.CropFieldCount(SettlementKind.Village), Is.LessThan(SettlementPlanner.CropFieldCount(SettlementKind.City)));
            Assert.That(SettlementPlanner.CropFieldCount(SettlementKind.Ruins) + SettlementPlanner.CropFieldCount(SettlementKind.Lair), Is.Zero);
        }

        [Test]
        public void Terrain_following_parallel_roads_are_bit_identical_across_runs()
        {
            RunLayout a = BigLayout(5, true, out _);
            RunLayout b = BigLayout(5, true, out _);
            Assert.That(b.Roads.Count, Is.EqualTo(a.Roads.Count));
            int parallelRoads = 0;
            for (int r = 0; r < a.Roads.Count; r++)
            {
                RunRoad ra = a.Roads[r];
                RunRoad rb = b.Roads[r];
                Assert.That(rb.Points.Count, Is.EqualTo(ra.Points.Count));
                if (ra.Points.Count >= 32)
                {
                    parallelRoads++;
                }

                for (int i = 0; i < ra.Points.Count; i++)
                {
                    Assert.That(rb.Bridge[i], Is.EqualTo(ra.Bridge[i]));
                    Assert.That(math.all(math.asuint(rb.Points[i]) == math.asuint(ra.Points[i])), Is.True,
                        $"road {r} vertex {i} diverged");
                }
            }

            Assert.That(parallelRoads, Is.GreaterThan(0), "expected at least one road >= 32 vertices to hit Parallel.For");
        }

        [Test]
        public void Snapshot_seed_12345_is_pinned()
        {
            // Version 12 only changed the terrain-following road relaxation (groundAltitude != null); without a ground
            // function the v11 digest holds.
            Assert.That(SettlementPlanner.GeneratorVersion, Is.EqualTo(12), "bump the pin with the version");
            ulong h = SettlementPlanner.Hash(SettlementPlanner.Generate(_planet, Plan(12345), null));
            Assert.That(h, Is.EqualTo(SnapshotSeed12345V11), "actual " + h);
        }
    }
}
