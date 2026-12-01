using System.Collections.Generic;
using System.Threading.Tasks;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using Cosmimera.Planet;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.WorldGen.Tests
{
    public sealed class DungeonPlannerTests
    {
        // Pinned discrete digest of seed 12345 at R = 640 on this fixture, isLand null (DungeonPlanner v1, SettlementPlanner v3:
        // its loop roads add gates, so the digest moved without a DungeonPlanner change).
        private const ulong SnapshotSeed12345V1 = 7404800088664272562UL;

        private const int FloodRows = 500;
        private const int FloodCols = 1000;
        private static readonly float[] Radii = { 320f, 640f, 960f };
        private static readonly float3[] FloodDirs = BuildFloodDirs(FloodRows, FloodCols);
        private readonly List<Object> _created = new List<Object>();
        private readonly Dictionary<(float Radius, ulong Seed), World> _landCache = new Dictionary<(float, ulong), World>();
        private PlanetTypeDef _type;
        private List<CreatureDef> _pool;
        private RunPlanVocabulary _vocab;

        [OneTimeSetUp]
        public void OneTimeSetUp()
        {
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

        [OneTimeTearDown]
        public void OneTimeTearDown()
        {
            _landCache.Clear();
            foreach (Object o in _created)
            {
                Object.DestroyImmediate(o);
            }

            _created.Clear();
        }

        private sealed class World
        {
            public PlanetConfig Planet;
            public RunPlan Plan;
            public RunLayout Layout;
            public DungeonLayout Dungeon;
        }

        private World Build(ulong seed, float radius, System.Func<float3, bool> isLand = null)
        {
            var planet = new PlanetConfig(radius, float3.zero);
            RunPlan plan = RunPlanner.Generate(planet, seed, _type, CreatureStage.Adult, _pool, _vocab, null,
                DungeonPlanner.SpawnBorderClearanceRad(planet));
            RunLayout layout = SettlementPlanner.Generate(planet, plan, null);
            return new World { Planet = planet, Plan = plan, Layout = layout, Dungeon = DungeonPlanner.Generate(planet, plan, layout, isLand) };
        }

        private World GetLand(ulong seed, float radius)
        {
            var key = (radius, seed);
            if (!_landCache.TryGetValue(key, out World world))
            {
                world = Build(seed, radius);
                _landCache.Add(key, world);
            }

            return world;
        }

        private static float3 BossSpawn(RunPlan plan)
        {
            foreach (RunSpawn s in plan.Spawns)
            {
                if (s.Role == SpawnRole.Boss)
                {
                    return s.Direction;
                }
            }

            return plan.LandingDirection;
        }

        [Test]
        public void Every_room_is_reachable_from_the_landing_room()
        {
            foreach (float radius in Radii)
            {
                for (ulong seed = 0; seed < 300; seed++)
                {
                    World w = GetLand(seed, radius);
                    int n = w.Plan.Regions.Count;
                    var seen = new bool[n];
                    var stack = new Stack<int>();
                    seen[w.Plan.LandingRegion] = true;
                    stack.Push(w.Plan.LandingRegion);
                    int count = 1;
                    while (stack.Count > 0)
                    {
                        int a = stack.Pop();
                        for (int b = 0; b < n; b++)
                        {
                            if (!seen[b] && w.Dungeon.IsConnected(a, b))
                            {
                                seen[b] = true;
                                count++;
                                stack.Push(b);
                            }
                        }
                    }

                    if (count != n)
                    {
                        Assert.Fail($"R {radius} seed {seed}: reached {count}/{n}");
                    }
                }
            }
        }

        [Test]
        public void Lock_is_the_quest_elite_and_the_arena_gate_lies_on_the_boss_road()
        {
            foreach (float radius in Radii)
            {
                int locked = 0;
                for (ulong seed = 0; seed < 300; seed++)
                {
                    World w = GetLand(seed, radius);
                    float3 boss = BossSpawn(w.Plan);
                    if (!(math.distance(w.Dungeon.ArenaCenter, boss) < 1e-6f))
                    {
                        Assert.Fail($"R {radius} seed {seed}");
                    }

                    if (w.Dungeon.HasLock != (w.Dungeon.KeySpawn >= 0))
                    {
                        Assert.Fail($"R {radius} seed {seed}: HasLock mismatch");
                    }

                    if (!w.Dungeon.HasLock)
                    {
                        continue;
                    }

                    locked++;
                    RunSpawn key = w.Plan.Spawns[w.Dungeon.KeySpawn];
                    if (key.Role != SpawnRole.Elite)
                    {
                        Assert.Fail($"R {radius} seed {seed}: key is {key.Role}");
                    }

                    float keepOut = (DungeonPlanner.ArenaRadiusM + 12f) / radius;
                    if (!(math.distance(key.Direction, boss) > keepOut * 0.99f))
                    {
                        Assert.Fail($"R {radius} seed {seed}: key inside the arena");
                    }

                    if (!(math.distance(w.Plan.LandingDirection, boss) > keepOut * 0.99f))
                    {
                        Assert.Fail($"R {radius} seed {seed}");
                    }

                    if (!(math.abs(math.distance(w.Dungeon.ArenaGate, boss) * radius - DungeonPlanner.ArenaRadiusM) <= 0.1f))
                    {
                        Assert.Fail($"R {radius} seed {seed}: gate not on the arena wall");
                    }

                    RunRoad bossRoad = null;
                    foreach (RunRoad road in w.Layout.Roads)
                    {
                        if (road.ToRegion == w.Plan.BossRegion)
                        {
                            bossRoad = road;
                        }
                    }

                    float nearest = float.MaxValue;
                    foreach (float3 p in bossRoad.Points)
                    {
                        nearest = math.min(nearest, math.distance(p, w.Dungeon.ArenaGate) * radius);
                    }

                    if (!(nearest < 4.5f))
                    {
                        Assert.Fail($"R {radius} seed {seed}: gate off the boss road");
                    }
                }

                Assert.That(locked, Is.GreaterThan(290), $"R {radius}: all-land planets should practically always have a lock");
            }
        }

        [Test]
        public void Rooms_have_one_landing_one_boss_and_treasure_only_in_dead_ends()
        {
            foreach (float radius in Radii)
            {
                for (ulong seed = 0; seed < 300; seed++)
                {
                    World w = GetLand(seed, radius);
                    int n = w.Plan.Regions.Count;
                    int landings = 0, bosses = 0, treasures = 0;
                    for (int r = 0; r < n; r++)
                    {
                        RoomRole role = w.Dungeon.Rooms[r];
                        landings += role == RoomRole.Landing ? 1 : 0;
                        bosses += role == RoomRole.Boss ? 1 : 0;
                        int degree = 0;
                        for (int b = 0; b < n; b++)
                        {
                            bool conn = w.Dungeon.IsConnected(r, b);
                            degree += conn ? 1 : 0;
                            if (conn != w.Dungeon.IsConnected(b, r))
                            {
                                Assert.Fail($"R {radius} seed {seed}: IsConnected asymmetric");
                            }

                            bool openBorder = w.Dungeon.IsOpenBorder(r, b);
                            if (openBorder != w.Dungeon.IsOpenBorder(b, r))
                            {
                                Assert.Fail($"R {radius} seed {seed}: IsOpenBorder asymmetric");
                            }

                            if (openBorder && !conn)
                            {
                                Assert.Fail("open borders are connections");
                            }
                        }

                        if (role == RoomRole.Treasure)
                        {
                            treasures++;
                            if (degree != 1)
                            {
                                Assert.Fail($"R {radius} seed {seed}: treasure room {r} is not a dead end");
                            }
                        }
                    }

                    if (landings != 1 || bosses != 1 ||
                        w.Dungeon.Rooms[w.Plan.LandingRegion] != RoomRole.Landing ||
                        w.Dungeon.Rooms[w.Plan.BossRegion] != RoomRole.Boss ||
                        treasures < 1)
                    {
                        Assert.Fail($"R {radius} seed {seed}: room role invariant failed");
                    }
                }
            }
        }

        [Test]
        public void Shortcuts_close_loops_between_unconnected_neighbours()
        {
            int withLoop = 0;
            for (ulong seed = 0; seed < 300; seed++)
            {
                World w = GetLand(seed, 640f);
                int shortcuts = 0;
                var pairs = new HashSet<long>();
                foreach (DungeonGate g in w.Dungeon.Gates)
                {
                    Assert.That(g.RegionA, Is.LessThan(g.RegionB), $"seed {seed}");
                    if (g.Road >= 0)
                    {
                        Assert.That(g.Road, Is.LessThan(w.Layout.Roads.Count));
                        pairs.Add(((long)g.RegionA << 32) | (uint)g.RegionB);
                    }
                }

                foreach (DungeonGate g in w.Dungeon.Gates)
                {
                    if (g.Road >= 0)
                    {
                        continue;
                    }

                    shortcuts++;
                    Assert.That(w.Plan.Regions[g.RegionA].Neighbors, Does.Contain(g.RegionB), $"seed {seed}");
                    // The road gates already connect every room, so a gate on any other pair closes a loop.
                    Assert.That(pairs.Add(((long)g.RegionA << 32) | (uint)g.RegionB), Is.True, $"seed {seed}: duplicate connection");
                }

                withLoop += shortcuts > 0 ? 1 : 0;
            }

            // A planet has none only when every free neighbour pair touches a protected dead end or a three-room corner.
            Assert.That(withLoop, Is.GreaterThan(240), "most planets have at least one loop");
        }

        [Test]
        public void Openness_varies_per_planet_and_opens_the_layout()
        {
            int min = 100, max = 0;
            long lowLinks = 0, lowCount = 0, highLinks = 0, highCount = 0;
            for (ulong seed = 0; seed < 300; seed++)
            {
                World w = GetLand(seed, 640f);
                int o = w.Dungeon.OpennessPercent;
                Assert.That(o, Is.InRange(0, 100));
                min = math.min(min, o);
                max = math.max(max, o);
                int n = w.Plan.Regions.Count;
                int links = 0;
                for (int a = 0; a < n; a++)
                {
                    for (int b = a + 1; b < n; b++)
                    {
                        links += (w.Dungeon.IsConnected(a, b) ? 1 : 0) + (w.Dungeon.IsOpenBorder(a, b) ? 1 : 0);
                    }
                }

                if (o < 30)
                {
                    lowLinks += links;
                    lowCount++;
                }
                else if (o > 70)
                {
                    highLinks += links;
                    highCount++;
                }

                Assert.That(w.Dungeon.PassInnerM, Is.EqualTo(5f + 4f * o / 100f).Within(1e-4f));
                Assert.That(w.Dungeon.PassOuterM, Is.GreaterThan(w.Dungeon.PassInnerM));
            }

            Assert.That(min, Is.LessThan(10));
            Assert.That(max, Is.GreaterThan(90));
            Assert.That((double)highLinks / highCount, Is.GreaterThan((double)lowLinks / lowCount), "open planets have more links");
        }

        [Test]
        public void Every_road_is_walkable_through_the_walls_once_the_lock_is_open()
        {
            foreach (float radius in Radii)
            {
                for (ulong seed = 0; seed < 300; seed++)
                {
                    World w = GetLand(seed, radius);
                    using PlanetWalls walls = DungeonPlanner.BuildWalls(w.Planet, w.Plan, w.Dungeon);
                    WallView view = walls.View;
                    float body = 1f / radius;
                    foreach (RunRoad road in w.Layout.Roads)
                    {
                        bool pluggedSomewhere = false;
                        for (int i = 0; i < road.Points.Count; i++)
                        {
                            if (view.IsBlocked(road.Points[i], body, false))
                            {
                                Assert.Fail($"R {radius} seed {seed}: road {road.FromRegion}->{road.ToRegion} vertex {i} is inside a wall");
                            }

                            pluggedSomewhere |= view.IsBlocked(road.Points[i], body, true);
                        }

                        bool bossRoad = road.ToRegion == w.Plan.BossRegion;
                        if (pluggedSomewhere != (bossRoad && w.Dungeon.HasLock))
                        {
                            Assert.Fail($"R {radius} seed {seed}: road {road.FromRegion}->{road.ToRegion} and the closed lock");
                        }
                    }
                }
            }
        }

        [Test]
        public void Spawns_and_landing_stand_clear_of_the_walls()
        {
            foreach (float radius in Radii)
            {
                for (ulong seed = 0; seed < 100; seed++)
                {
                    World w = GetLand(seed, radius);
                    using PlanetWalls walls = DungeonPlanner.BuildWalls(w.Planet, w.Plan, w.Dungeon);
                    WallView view = walls.View;
                    float clearance = DungeonPlanner.SpawnBorderClearanceRad(w.Planet);
                    if (!(view.BorderDistance(w.Plan.LandingDirection) > clearance))
                    {
                        Assert.Fail($"R {radius} seed {seed}: landing border distance");
                    }

                    if (view.IsBlocked(w.Plan.LandingDirection, 2f / radius, true))
                    {
                        Assert.Fail($"R {radius} seed {seed}: landing blocked");
                    }

                    foreach (RunSpawn s in w.Plan.Spawns)
                    {
                        if (!(view.BorderDistance(s.Direction) > clearance))
                        {
                            Assert.Fail($"R {radius} seed {seed}: spawn border distance");
                        }
                    }
                }
            }
        }

        // Ground truth for "實體牆": flood the sphere itself (not the room graph) on a ~2 m grid.
        [Test]
        public void Flooding_the_surface_reaches_every_room_but_the_boss_only_after_the_lock_opens()
        {
            const float Radius = 320f;
            int total = FloodRows * FloodCols;
            var blockedOpen = new bool[total];
            var blockedClosed = new bool[total];
            var closed = new bool[total];
            var opened = new bool[total];
            var queue = new int[total];
            float gateBoundSq = (DungeonPlanner.ArenaRadiusM / Radius) * (DungeonPlanner.ArenaRadiusM / Radius);
            int checkedPlanets = 0;
            for (ulong seed = 0; seed < 12; seed++)
            {
                World w = GetLand(seed, Radius);
                using PlanetWalls walls = DungeonPlanner.BuildWalls(w.Planet, w.Plan, w.Dungeon);
                WallView view = walls.View;
                float3 boss = BossSpawn(w.Plan);
                bool hasLock = w.Dungeon.HasLock;
                float3 arenaGate = w.Dungeon.ArenaGate;
                // Parallelize across the 500k surface cells; locksClosed only differs near the arena gate plug.
                Parallel.For(0, total, i =>
                {
                    float3 dir = FloodDirs[i];
                    bool openBlk = view.IsBlocked(dir, 0f, false);
                    blockedOpen[i] = openBlk;
                    blockedClosed[i] = openBlk || (hasLock && math.distancesq(dir, arenaGate) <= gateBoundSq && view.IsBlocked(dir, 0f, true));
                });

                FloodGrid(blockedClosed, w.Plan.LandingDirection, closed, queue);
                FloodGrid(blockedOpen, w.Plan.LandingDirection, opened, queue);
                if (!opened[Cell(boss, FloodRows, FloodCols)])
                {
                    Assert.Fail($"seed {seed}: boss unreachable with the lock open");
                }

                for (int r = 0; r < w.Plan.Regions.Count; r++)
                {
                    if (r != w.Plan.BossRegion && !closed[Cell(w.Plan.Regions[r].Center, FloodRows, FloodCols)])
                    {
                        Assert.Fail($"seed {seed}: room {r} walled off");
                    }
                }

                if (hasLock)
                {
                    checkedPlanets++;
                    if (closed[Cell(boss, FloodRows, FloodCols)])
                    {
                        Assert.Fail($"seed {seed}: boss reachable past the closed lock");
                    }
                }
            }

            Assert.That(checkedPlanets, Is.GreaterThan(8));
        }

        private static float3[] BuildFloodDirs(int rows, int cols)
        {
            var dirs = new float3[rows * cols];
            for (int row = 0; row < rows; row++)
            {
                float lat = ((row + 0.5f) / rows - 0.5f) * math.PI;
                float cosLat = math.cos(lat);
                float sinLat = math.sin(lat);
                for (int col = 0; col < cols; col++)
                {
                    float lon = ((col + 0.5f) / cols - 0.5f) * 2f * math.PI;
                    dirs[row * cols + col] = new float3(cosLat * math.cos(lon), sinLat, cosLat * math.sin(lon));
                }
            }

            return dirs;
        }

        private static int Cell(float3 d, int rows, int cols)
        {
            float lat = math.asin(math.clamp(d.y, -1f, 1f));
            float lon = math.atan2(d.z, d.x);
            int row = math.clamp((int)((lat / math.PI + 0.5f) * rows), 0, rows - 1);
            int col = ((int)((lon / (2f * math.PI) + 0.5f) * cols) % cols + cols) % cols;
            return row * cols + col;
        }

        private static void FloodGrid(bool[] blocked, float3 start, bool[] seen, int[] queue)
        {
            int total = FloodRows * FloodCols;
            System.Array.Clear(seen, 0, total);
            int head = 0;
            int tail = 0;
            int s = Cell(start, FloodRows, FloodCols);
            seen[s] = true;
            queue[tail++] = s;
            while (head < tail)
            {
                int c = queue[head++];
                int row = c / FloodCols;
                int col = c % FloodCols;
                Visit(row, (col + 1) % FloodCols);
                Visit(row, (col + FloodCols - 1) % FloodCols);
                if (row + 1 < FloodRows)
                {
                    Visit(row + 1, col);
                }

                if (row > 0)
                {
                    Visit(row - 1, col);
                }
            }

            void Visit(int row, int col)
            {
                int i = row * FloodCols + col;
                if (!seen[i] && !blocked[i])
                {
                    seen[i] = true;
                    queue[tail++] = i;
                }
            }
        }

        [Test]
        public void Same_inputs_give_the_same_dungeon()
        {
            World a = Build(777, 640f);
            World b = Build(777, 640f);
            Assert.That(DungeonPlanner.Hash(a.Dungeon), Is.EqualTo(DungeonPlanner.Hash(b.Dungeon)));
            for (int g = 0; g < a.Dungeon.Gates.Count; g++)
            {
                Assert.That(math.all(a.Dungeon.Gates[g].Center == b.Dungeon.Gates[g].Center), Is.True);
            }

            Assert.That(math.all(a.Dungeon.ArenaGate == b.Dungeon.ArenaGate), Is.True);
            Assert.That(DungeonPlanner.Hash(Build(778, 640f).Dungeon), Is.Not.EqualTo(DungeonPlanner.Hash(a.Dungeon)));
        }

        [Test]
        public void Snapshot_seed_12345()
        {
            Assert.That(DungeonPlanner.GeneratorVersion, Is.EqualTo(1), "update the snapshot when the version changes");
            Assert.That(DungeonPlanner.Hash(Build(12345, 640f).Dungeon), Is.EqualTo(SnapshotSeed12345V1));
        }

        [Test]
        public void Shortcuts_keep_off_the_sea_and_road_gates_do_not_depend_on_it()
        {
            for (ulong seed = 0; seed < 50; seed++)
            {
                World land = GetLand(seed, 640f);
                World sea = Build(seed, 640f, _ => false);
                int roadGates = 0;
                foreach (DungeonGate g in sea.Dungeon.Gates)
                {
                    Assert.That(g.Road, Is.GreaterThanOrEqualTo(0), $"seed {seed}: shortcut on the sea");
                    roadGates++;
                }

                int landRoadGates = 0;
                foreach (DungeonGate g in land.Dungeon.Gates)
                {
                    landRoadGates += g.Road >= 0 ? 1 : 0;
                }

                Assert.That(roadGates, Is.EqualTo(landRoadGates), $"seed {seed}");
                Assert.That(sea.Dungeon.OpennessPercent, Is.EqualTo(land.Dungeon.OpennessPercent), $"seed {seed}");
            }
        }

        [Test]
        public void Preconditions_are_checked()
        {
            World w = GetLand(1, 640f);
            Assert.Throws<ContractException>(() => DungeonPlanner.Generate(default, w.Plan, w.Layout, null));
            Assert.Throws<ContractException>(() => DungeonPlanner.Generate(w.Planet, null, w.Layout, null));
            Assert.Throws<ContractException>(() => DungeonPlanner.Generate(w.Planet, w.Plan, null, null));
            Assert.Throws<ContractException>(() => DungeonPlanner.BuildWalls(default, w.Plan, w.Dungeon));
            Assert.Throws<ContractException>(() => DungeonPlanner.BuildWalls(w.Planet, null, w.Dungeon));
            Assert.Throws<ContractException>(() => DungeonPlanner.BuildWalls(w.Planet, w.Plan, null));
            Assert.Throws<ContractException>(() => DungeonPlanner.Hash(null));
            Assert.Throws<ContractException>(() => DungeonPlanner.SpawnBorderClearanceRad(default));
        }

        [Test]
        public void Border_clearance_zero_leaves_the_run_plan_unchanged_and_out_of_range_is_rejected()
        {
            var planet = new PlanetConfig(640f, float3.zero);
            RunPlan plain = RunPlanner.Generate(planet, 42, _type, CreatureStage.Adult, _pool, _vocab, null);
            RunPlan zero = RunPlanner.Generate(planet, 42, _type, CreatureStage.Adult, _pool, _vocab, null, 0f);
            Assert.That(RunPlanner.Hash(zero), Is.EqualTo(RunPlanner.Hash(plain)));
            Assert.Throws<ContractException>(() => RunPlanner.Generate(planet, 42, _type, CreatureStage.Adult, _pool, _vocab, null, -0.01f));
            Assert.Throws<ContractException>(() => RunPlanner.Generate(planet, 42, _type, CreatureStage.Adult, _pool, _vocab, null, 0.11f));
        }
    }
}
