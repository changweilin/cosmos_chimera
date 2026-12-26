using System;
using System.Collections.Generic;
using System.IO;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.Combat;
using Cosmimera.Core.Contracts;
using Cosmimera.Planet;
using Cosmimera.WorldGen;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Tests
{
    // REQ: planet-world.md#地城文化 (牆腳物件可破壞), everyday-objects.md#地城擺設 (Q-A19).
    public sealed class DungeonPropsTests
    {
        private static readonly string[] Affixes = { "elite_swift", "elite_shielded", "elite_frenzy", "elite_aura" };

        [Test]
        public void Space_route_advances_by_open_doors_from_atmosphere_to_orbit()
        {
            for (ulong seed = 1; seed <= 16; seed++)
            {
                var dungeon = RoomDungeonPlanner.Generate(seed, "space", Cosmimera.GameData.PlanetSize.Supergiant, Affixes);
                var stages = SpaceRoute.Build(dungeon);
                Assert.AreEqual(SpaceStage.HighAltitude, stages[dungeon.EntranceRoom]);
                Assert.Contains(SpaceStage.RotatingCabin, stages);
                Assert.AreEqual(SpaceStage.Orbit, stages[dungeon.GuardRoom]);
                Assert.AreEqual(SpaceStage.Arena, stages[dungeon.BossRoom]);
                for (int room = 0; room < stages.Length; room++)
                {
                    for (int side = 1; side <= 8; side <<= 1)
                    {
                        int next = dungeon.Neighbour(room, side);
                        if (next >= 0) Assert.LessOrEqual(Math.Abs((int)stages[next] - (int)stages[room]), 1);
                    }
                }
            }
        }

        private static RoomDungeonGeometry GeometryFor(AdvancedTerrainSpec spec, ulong seed)
        {
            float3 anchor = math.normalize(new float3(0.2f, 1f, 0.1f));
            if (spec.Form == AdvancedDungeonForm.SurfaceMaze)
            {
                RoomDungeon maze = RoomDungeonPlanner.GenerateSurfaceMaze(seed, spec.Id, spec.MinSize, Affixes, 20f);
                return RoomDungeonGeometry.Build(maze, RadiusFor(maze), anchor, 20f);
            }

            RoomDungeon d = RoomDungeonPlanner.Generate(seed, spec.Id, spec.MinSize, Affixes);
            return RoomDungeonGeometry.Build(d, RadiusFor(d), anchor);
        }

        private static float RadiusFor(RoomDungeon d) => math.max(640f, d.CellSizeM * (math.max(d.Width, d.Height) + 3));

        private static DungeonCulture CultureFor(string terrainId, ulong seed) =>
            DungeonCulture.For(ArchitectureMeshes.PlanetStyleFor("storm_planet", seed), terrainId, seed);

        private static ObjectKitTable Kit => ObjectKitTable.Shared;

        private static float SegmentDistance(float2 p, float2 a, float2 b)
        {
            float2 ab = b - a;
            float t = math.saturate(math.dot(p - a, ab) / math.max(math.lengthsq(ab), 1e-6f));
            return math.distance(p, a + ab * t);
        }

        // PlayMode releases CPU vertex data after upload (PA-17).
        [TestCase("temple")]
        [TestCase("deep_sea")]
        public void Same_dungeon_gives_the_same_walls_and_lamp(string terrain)
        {
            Assert.That(AdvancedTerrains.TryGet(terrain, out AdvancedTerrainSpec spec), Is.True);
            RoomDungeonGeometry g = GeometryFor(spec, 5);
            var config = new PlanetConfig(g.Radius, float3.zero);
            var culture = DungeonCulture.For(ArchitectureMeshes.PlanetStyleFor("twilight_planet", 7), terrain, 7);
            var owned = new List<Mesh>();
            List<Mesh> Build()
            {
                var meshes = DungeonDressing.BuildWalls(g, terrain, culture, config, _ => 0f, config.ToWorld(g.Anchor, 0f));
                owned.AddRange(meshes);
                var lamp = DungeonDressing.BuildLamp(terrain, out _);
                owned.Add(lamp);
                meshes.Add(lamp);
                return meshes;
            }

            try
            {
                var a = Build();
                var b = Build();
                Assert.That(a.Count, Is.GreaterThan(1));
                Assert.That(b.Count, Is.EqualTo(a.Count));
                for (int i = 0; i < a.Count; i++)
                    Assert.That(b[i].vertices, Is.EqualTo(a[i].vertices));
            }
            finally
            {
                foreach (Mesh mesh in owned) UnityEngine.Object.DestroyImmediate(mesh);
            }
        }

        [Test]
        public void Same_dungeon_and_culture_give_the_same_props()
        {
            foreach (AdvancedTerrainSpec spec in AdvancedTerrains.All)
            {
                RoomDungeonGeometry g = GeometryFor(spec, 3);
                DungeonCulture k = CultureFor(spec.Id, 5);
                List<DungeonProp> a = DungeonDressing.PlanProps(g, spec.Id, k, Kit);
                List<DungeonProp> b = DungeonDressing.PlanProps(g, spec.Id, k, Kit);
                Assert.That(b.Count, Is.EqualTo(a.Count), spec.Id);
                for (int i = 0; i < a.Count; i++)
                {
                    Assert.That(b[i].Kind, Is.EqualTo(a[i].Kind));
                    Assert.That(b[i].Local, Is.EqualTo(a[i].Local));
                    Assert.That(b[i].Yaw, Is.EqualTo(a[i].Yaw));
                    Assert.That(b[i].Scale, Is.EqualTo(a[i].Scale));
                    Assert.That(b[i].Look?.Function, Is.EqualTo(a[i].Look?.Function));
                    Assert.That(b[i].Look?.PartVariants, Is.EqualTo(a[i].Look?.PartVariants));
                }
            }
        }

        [Test]
        public void Every_prop_stands_in_a_room_clear_of_every_wall()
        {
            int total = 0;
            foreach (AdvancedTerrainSpec spec in AdvancedTerrains.All)
            {
                for (ulong seed = 1; seed <= 6; seed++)
                {
                    RoomDungeonGeometry g = GeometryFor(spec, seed);
                    foreach (DungeonProp p in DungeonDressing.PlanProps(g, spec.Id, CultureFor(spec.Id, seed), Kit))
                    {
                        total++;
                        float radius = p.RadiusM;
                        Assert.That(g.RoomAt(g.LocalToDirection(p.Local)), Is.GreaterThanOrEqualTo(0), spec.Id);
                        foreach (WallRun run in g.WallRuns)
                        {
                            Assert.That(SegmentDistance(p.Local, run.From, run.To),
                                Is.GreaterThanOrEqualTo(DungeonDressing.PanelFootHalfM + radius), spec.Id);
                        }

                        Assert.That(math.abs(math.distance(p.Local, g.ArenaCenterLocal) - g.ArenaRadiusM),
                            Is.GreaterThanOrEqualTo(DungeonDressing.PanelFootHalfM + radius), spec.Id);
                        Assert.That(math.length(p.Facing), Is.EqualTo(1f).Within(1e-4f));
                        Assert.That(p.Scale, p.Kind == DungeonPropKind.Rubble ? Is.InRange(0.85f, 1.15f) : Is.InRange(0.05f, 1f));
                    }
                }
            }

            Assert.That(total, Is.GreaterThan(100), "the cultures above must stand props somewhere");
        }

        [Test]
        public void Every_prop_has_a_body_a_known_substance_and_a_name()
        {
            EnvMaterials env = EnvMaterials.FromJson(File.ReadAllText(Path.Combine(Application.dataPath, "..",
                "Data", "_incoming", "p3-12-env-materials-draft-01", "env-materials", "env-materials.json")));
            string strings = File.ReadAllText(Path.Combine(Application.dataPath, "_Project", "Data", "Copy", "strings.json"));
            var seen = new HashSet<DungeonPropKind>();
            foreach (AdvancedTerrainSpec spec in AdvancedTerrains.All)
            {
                RoomDungeonGeometry g = GeometryFor(spec, 2);
                foreach (DungeonProp p in DungeonDressing.PlanProps(g, spec.Id, CultureFor(spec.Id, 9), Kit))
                {
                    seen.Add(p.Kind);
                    Assert.That(p.RadiusM, Is.GreaterThan(0f), spec.Id);
                    Assert.That(p.HeightM, Is.GreaterThan(0f), spec.Id);
                    Assert.That(p.VolumeL, Is.GreaterThan(0), spec.Id);
                    Assert.That(env.TryGetSubstance(p.Substance, out _), Is.True, p.Kind + " " + p.Substance);
                    Assert.That(strings, Does.Contain("\"" + p.NameKey + "\""), p.NameKey);
                }
            }

            Assert.That(seen, Is.EquivalentTo(new[] { DungeonPropKind.Object, DungeonPropKind.Rubble }));
        }

        [Test]
        public void Objects_come_from_the_dungeon_stock_dressed_in_their_wall_era()
        {
            var eras = new HashSet<ArchEra>();
            int offEra = 0;
            foreach (AdvancedTerrainSpec spec in AdvancedTerrains.All)
            {
                for (ulong seed = 1; seed <= 6; seed++)
                {
                    DungeonCulture k = CultureFor(spec.Id, seed);
                    foreach (DungeonProp p in DungeonDressing.PlanProps(GeometryFor(spec, seed), spec.Id, k, Kit))
                    {
                        if (p.Kind != DungeonPropKind.Object) continue;
                        Assert.That(p.Look, Is.Not.Null);
                        Assert.That(ObjectCatalog.StockFor(ObjectSite.Dungeon), Does.Contain(p.Look.Function));
                        Assert.That(ObjectCatalog.Get(p.Look.Function).Family, Is.EqualTo(ObjectFamily.Vessel));
                        Assert.That(Kit.HasEveryEra(p.Look.Function), Is.True);
                        // Only an import repaints the palette in a foreign era; every other look keeps its wall's era.
                        if (p.Look.Anachronism != Anachronism.Import)
                        {
                            Assert.That(p.Look.Palette.Era == k.Era || p.Look.Palette.Era == k.AccentEra, Is.True, spec.Id);
                        }

                        Assert.That(p.RadiusM, Is.EqualTo(DungeonDressing.ObjectRadiusM));
                        eras.Add(p.Look.Palette.Era);
                        if (p.Look.FormEra != p.Look.Palette.Era) offEra++;
                    }
                }
            }

            Assert.That(eras.Count, Is.GreaterThan(2), "several builder eras dress the stock");
            Assert.That(offEra, Is.GreaterThan(0), "Q-A19: some are another era's form in the wall era's dress");
        }

        [Test]
        public void Without_kits_only_rubble_stands()
        {
            foreach (AdvancedTerrainSpec spec in AdvancedTerrains.All)
            {
                foreach (DungeonProp p in DungeonDressing.PlanProps(GeometryFor(spec, 4), spec.Id, CultureFor(spec.Id, 4), null))
                {
                    Assert.That(p.Kind, Is.EqualTo(DungeonPropKind.Rubble), spec.Id);
                }
            }
        }

        [Test]
        public void Null_arguments_are_rejected()
        {
            Assert.Throws<ContractException>(() => DungeonDressing.PlanProps(null, "temple", default, Kit));
            AdvancedTerrains.TryGet("temple", out AdvancedTerrainSpec spec);
            RoomDungeonGeometry g = GeometryFor(spec, 1);
            Assert.Throws<ContractException>(() => DungeonDressing.PlanProps(g, null, default, Kit));
        }
    }
}
