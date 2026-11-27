using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using Cosmimera.Planet;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.WorldGen.Tests
{
    // REQ: docs/design/everyday-objects.md#擺設點, Q-A17 (規則層佈點＋阻擋), Q-A18 (容器落地、柄具靠牆).
    public sealed class PropPlannerTests
    {
        // Pinned digest of seed 12345 on the PopulacePlannerTests fixture, every spot stocked (PropPlanner v3: furniture
        // corners and street lamps, Q-A29; home doorsteps and workshop machines, Q-A31). PENDING: re-pin from the first
        // Unity run (the failure message prints it).
        private const ulong SnapshotSeed12345V3 = 0UL;

        private readonly List<Object> _created = new List<Object>();
        private List<CreatureDef> _pool;
        private RunPlanVocabulary _vocab;

        [SetUp]
        public void SetUp()
        {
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

        private (PlanetConfig planet, RunLayout layout, RunPopulace people) Make(ulong seed)
        {
            var type = ScriptableObject.CreateInstance<PlanetTypeDef>();
            _created.Add(type);
            type.SetId("verdant_planet");
            type.Set(new List<string> { "forest", "river_valley" }, new List<Element> { Element.Wood, Element.Water });
            var planet = new PlanetConfig(640f, float3.zero);
            RunPlan plan = RunPlanner.Generate(planet, seed, type, CreatureStage.Adult, _pool, _vocab, null);
            RunLayout layout = SettlementPlanner.Generate(planet, plan, null);
            return (planet, layout, PopulacePlanner.Generate(planet, plan, layout, default, null));
        }

        private static bool All(PropSite site, PropStance stance) => true;

        [Test]
        public void Same_inputs_place_the_same_props()
        {
            (PlanetConfig planet, RunLayout layout, RunPopulace people) = Make(12345);
            RunProps a = PropPlanner.Generate(planet, layout, people, 12345, All, null);
            RunProps b = PropPlanner.Generate(planet, layout, people, 12345, All, null);
            Assert.That(a.Props.Count, Is.GreaterThan(0));
            Assert.That(Digest(b), Is.EqualTo(Digest(a)));
            Assert.That(RunProps.GeneratorVersion, Is.EqualTo(3), "re-pin the digest with GeneratorVersion");
            Assert.That(Digest(a), Is.EqualTo(SnapshotSeed12345V3), "bump RunProps.GeneratorVersion when this changes");
        }

        [Test]
        public void Props_hug_their_building_front_clear_of_roads_walls_doors_residents_and_each_other()
        {
            for (ulong seed = 1; seed <= 6; seed++)
            {
                (PlanetConfig planet, RunLayout layout, RunPopulace people) = Make(seed);
                RunProps props = PropPlanner.Generate(planet, layout, people, seed, All, null);
                var clearance = new LayoutClearance(planet, layout, 0f);
                for (int i = 0; i < props.Props.Count; i++)
                {
                    RunProp p = props.Props[i];
                    RunSettlement s = layout.Settlements[p.Settlement];
                    Assert.That(LayoutClearance.IsInhabited(s.Kind), Is.True);
                    Assert.That(s.Domain == SettlementDomain.Land || s.Domain == SettlementDomain.Island, Is.True);
                    Assert.That(clearance.IsOnRoad(p.Direction, p.RadiusM), Is.False, $"seed {seed} prop {i} on a road");
                    if (RunProps.Blocks(p.Stance))
                    {
                        Assert.That(clearance.IsInsideBuilding(p.Direction, p.RadiusM * 0.99f), Is.False);
                    }

                    if (p.Stance != PropStance.Post && p.Stance != PropStance.Machine)
                    {
                        RunBuilding b = layout.Buildings[p.Building];
                        Assert.That(b.Settlement, Is.EqualTo(p.Settlement));
                        Assert.That(b.Kind, Is.Not.EqualTo(BuildingKind.Pillar));

                        // In front of its own wall, beside the doorway.
                        float3 across = math.normalize(math.cross(b.Direction, b.Facing));
                        float3 offset = (p.Direction - b.Direction) * planet.Radius;
                        float forward = math.dot(offset, b.Facing);
                        float lateral = math.abs(math.dot(offset, across));
                        Assert.That(forward, Is.InRange(0.5f * b.DepthM, 0.5f * b.DepthM + 1.2f));
                        Assert.That(lateral - p.RadiusM, Is.GreaterThanOrEqualTo(0.7f), "doorway kept clear");
                        Assert.That(math.dot(p.Facing, b.Facing), Is.GreaterThan(0.99f));
                    }

                    foreach (RunResident r in people.Residents)
                    {
                        Assert.That(math.distance(r.Direction, p.Direction) * planet.Radius,
                            Is.GreaterThan(p.RadiusM + PopulacePlanner.BodyRadiusM));
                    }

                    for (int j = 0; j < i; j++)
                    {
                        RunProp q = props.Props[j];
                        Assert.That(math.distance(q.Direction, p.Direction) * planet.Radius,
                            Is.GreaterThan(p.RadiusM + q.RadiusM));
                        Assert.That(q.Settlement, Is.LessThanOrEqualTo(p.Settlement), "grouped by settlement");
                    }
                }
            }
        }

        // REQ: everyday-objects.md#佈點 (Q-A29) — lamps only beside settlement roads, facing them; furniture takes a corner.
        [Test]
        public void Street_lamps_stand_beside_settlement_roads_and_furniture_takes_a_corner()
        {
            int lamps = 0, furniture = 0;
            for (ulong seed = 1; seed <= 6; seed++)
            {
                (PlanetConfig planet, RunLayout layout, RunPopulace people) = Make(seed);
                RunProps props = PropPlanner.Generate(planet, layout, people, seed, All, null);
                var clearance = new LayoutClearance(planet, layout, 0f);
                foreach (RunProp p in props.Props)
                {
                    if (p.Stance == PropStance.Furniture)
                    {
                        furniture++;
                        Assert.That(p.RadiusM, Is.EqualTo(PropPlanner.FurnitureRadiusM));
                        Assert.That(p.Site, Is.Not.EqualTo(PropSite.Street));
                    }

                    if (p.Stance != PropStance.Post) continue;
                    lamps++;
                    Assert.That(p.Building, Is.EqualTo(-1));
                    Assert.That(p.Site, Is.EqualTo(PropSite.Street));
                    float3 ahead = math.normalize(p.Direction + p.Facing * (1.2f / planet.Radius));
                    Assert.That(clearance.IsOnRoad(ahead, 0f), Is.True, "a lamp faces its road");
                }

                RunProps dark = PropPlanner.Generate(planet, layout, people, seed, (_, stance) => stance != PropStance.Post, null);
                foreach (RunProp p in dark.Props) Assert.That(p.Stance, Is.Not.EqualTo(PropStance.Post));
            }

            Assert.That(lamps, Is.GreaterThan(0));
            Assert.That(furniture, Is.GreaterThan(0));
        }

        // REQ: everyday-objects.md#佈點 (Q-A31) — doorstep goods at lived-in houses; one machine beside an artisan's house.
        [Test]
        public void Homes_get_doorstep_goods_and_artisans_a_machine_beside_the_house()
        {
            int homes = 0, machines = 0;
            for (ulong seed = 1; seed <= 6; seed++)
            {
                (PlanetConfig planet, RunLayout layout, RunPopulace people) = Make(seed);
                var lived = new HashSet<int>();
                var artisans = new HashSet<int>();
                foreach (RunResident r in people.Residents)
                {
                    lived.Add(r.Building);
                    if (r.Role == NpcRole.Artisan) artisans.Add(r.Building);
                }

                RunProps props = PropPlanner.Generate(planet, layout, people, seed, All, null);
                var machinesAt = new HashSet<int>();
                foreach (RunProp p in props.Props)
                {
                    if (p.Site == PropSite.Home)
                    {
                        homes++;
                        Assert.That(p.Stance, Is.EqualTo(PropStance.Floor));
                        Assert.That(lived, Does.Contain(p.Building));
                    }

                    if (p.Stance != PropStance.Machine) continue;
                    machines++;
                    Assert.That(p.Site, Is.EqualTo(PropSite.Workshop));
                    Assert.That(p.RadiusM, Is.EqualTo(PropPlanner.MachineRadiusM));
                    Assert.That(artisans, Does.Contain(p.Building));
                    Assert.That(machinesAt.Add(p.Building), Is.True, "one machine per building");

                    // Out of a side wall: facing across the building, standing past its half width.
                    RunBuilding b = layout.Buildings[p.Building];
                    float3 across = math.normalize(math.cross(b.Direction, b.Facing));
                    float3 offset = (p.Direction - b.Direction) * planet.Radius;
                    Assert.That(math.abs(math.dot(p.Facing, across)), Is.GreaterThan(0.99f));
                    Assert.That(math.abs(math.dot(offset, across)), Is.GreaterThan(0.5f * b.WidthM + p.RadiusM));
                }

                RunProps none = PropPlanner.Generate(planet, layout, people, seed, (site, stance) => stance != PropStance.Machine && site != PropSite.Home, null);
                foreach (RunProp p in none.Props)
                {
                    Assert.That(p.Stance, Is.Not.EqualTo(PropStance.Machine));
                    Assert.That(p.Site, Is.Not.EqualTo(PropSite.Home));
                }
            }

            Assert.That(homes, Is.GreaterThan(0));
            Assert.That(machines, Is.GreaterThan(0));
        }

        [Test]
        public void Only_stocked_spots_are_placed()
        {
            (PlanetConfig planet, RunLayout layout, RunPopulace people) = Make(3);
            Assert.That(PropPlanner.Generate(planet, layout, people, 3, (_, _) => false, null).Props, Is.Empty);
            RunProps floors = PropPlanner.Generate(planet, layout, people, 3, (_, stance) => stance == PropStance.Floor, null);
            Assert.That(floors.Props.Count, Is.GreaterThan(0));
            foreach (RunProp p in floors.Props)
            {
                Assert.That(p.Stance, Is.EqualTo(PropStance.Floor));
                Assert.That(p.Site, Is.Not.EqualTo(PropSite.Workshop));
            }
        }

        [Test]
        public void Unstandable_ground_gets_no_props()
        {
            (PlanetConfig planet, RunLayout layout, RunPopulace people) = Make(4);
            Assert.That(PropPlanner.Generate(planet, layout, people, 4, All, _ => false).Props, Is.Empty);
        }

        [Test]
        public void Residents_walk_round_floor_props()
        {
            (PlanetConfig planet, RunLayout layout, RunPopulace people) = Make(5);
            RunProps props = PropPlanner.Generate(planet, layout, people, 5, All, null);
            people.AttachProps(props);
            for (int step = 1; step <= 600; step++)
            {
                people.Step(step * 100L, 100);
                for (int i = 0; i < people.Residents.Count; i++)
                {
                    int s = people.Residents[i].Settlement;
                    Assert.That(props.IsBlocked(s, people.CurrentDirection(i), PopulacePlanner.BodyRadiusM * 0.9f), Is.False,
                        $"resident {i} walked into a prop at step {step}");
                }
            }
        }

        [Test]
        public void Blocking_is_per_settlement_and_floor_only()
        {
            (PlanetConfig planet, RunLayout layout, RunPopulace people) = Make(6);
            RunProps props = PropPlanner.Generate(planet, layout, people, 6, All, null);
            foreach (RunProp p in props.Props)
            {
                Assert.That(props.IsBlocked(p.Settlement, p.Direction, 0f), Is.EqualTo(RunProps.Blocks(p.Stance)));
                Assert.That(props.IsBlocked(p.Settlement + 1, p.Direction, 0f), Is.False, "other settlements' props only");
            }

            Assert.That(props.IsBlocked(10_000, new float3(0, 1, 0), 0f), Is.False);
        }

        [Test]
        public void Contract_violations_throw()
        {
            (PlanetConfig planet, RunLayout layout, RunPopulace people) = Make(7);
            Assert.Throws<ContractException>(() => PropPlanner.Generate(planet, null, people, 7, All, null));
            Assert.Throws<ContractException>(() => PropPlanner.Generate(planet, layout, null, 7, All, null));
            Assert.Throws<ContractException>(() => PropPlanner.Generate(planet, layout, people, 7, null, null));
            RunProps props = PropPlanner.Generate(planet, layout, people, 7, All, null);
            Assert.Throws<ContractException>(() => props.IsBlocked(-1, new float3(0, 1, 0), 0f));
            Assert.Throws<ContractException>(() => props.IsBlocked(0, float3.zero, 0f));
            Assert.Throws<ContractException>(() => props.IsBlocked(0, new float3(0, 1, 0), -1f));
            Assert.Throws<ContractException>(() => people.AttachProps(null));
            people.AttachProps(props);
            Assert.Throws<ContractException>(() => people.AttachProps(props));
            (_, _, RunPopulace stepped) = Make(8);
            stepped.Step(100, 100);
            Assert.Throws<ContractException>(() => stepped.AttachProps(RunProps.Empty(640f)));
        }

        private static ulong Digest(RunProps props)
        {
            ulong h = 1469598103934665603UL;
            foreach (RunProp p in props.Props)
            {
                foreach (long v in new long[]
                         {
                             p.Settlement, p.Building, (long)p.Site, (long)p.Stance, (long)(p.Seed & 0xFFFFFFFF), (long)(p.Seed >> 32),
                             (long)math.round(p.Direction.x * 1e5f), (long)math.round(p.Direction.y * 1e5f),
                             (long)math.round(p.Direction.z * 1e5f),
                         })
                {
                    h = (h ^ (ulong)v) * 1099511628211UL;
                }
            }

            return h;
        }
    }
}
