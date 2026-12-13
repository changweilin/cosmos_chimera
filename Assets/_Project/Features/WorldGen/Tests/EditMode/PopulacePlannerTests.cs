using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using Cosmimera.Planet;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.WorldGen.Tests
{
    public sealed class PopulacePlannerTests
    {
        // Pinned discrete digest of seed 12345 on the SettlementPlannerTests fixture, neutral temper, isStandable null
        // (PopulacePlanner v1).
        private const ulong SnapshotSeed12345V2 = 779921664237015050UL;

        // v3: ten more races (Simian … Automaton) and the era tech tier. Derived outside the Editor by running this
        // fixture's Make(12345) against the compiled WorldGen (the same harness reproduces the v2 pin above).
        private const ulong SnapshotSeed12345V3 = 8962639623588896654UL;

        // v5: scale-matched settlement caps, smaller households, round-robin distribution, and 2.2 m spacing.
        private const ulong SnapshotSeed12345V5 = 16930393040411613690UL;
        private const ulong SnapshotSeed12345V5Era = 7380979635076464351UL;

        private static readonly string[] PlanetTypes =
        {
            "verdant_planet", "lava_planet", "ice_crystal_planet", "storm_planet", "mineral_planet", "twilight_planet",
            "ocean_planet", "gale_planet", "radiant_planet", "metal_planet",
        };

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

        private (PlanetConfig planet, RunPlan plan, RunLayout layout, RunPopulace people) Make(ulong seed, float radius = 640f,
            string planetType = "verdant_planet", PopulaceTemper temper = default, System.Func<float3, bool> isStandable = null)
        {
            var type = ScriptableObject.CreateInstance<PlanetTypeDef>();
            _created.Add(type);
            type.SetId(planetType);
            type.Set(new List<string> { "forest", "river_valley" }, new List<Element> { Element.Wood, Element.Water });
            var planet = new PlanetConfig(radius, float3.zero);
            RunPlan plan = RunPlanner.Generate(planet, seed, type, CreatureStage.Adult, _pool, _vocab, null);
            RunLayout layout = SettlementPlanner.Generate(planet, plan, null);
            return (planet, plan, layout, PopulacePlanner.Generate(planet, plan, layout, temper, isStandable));
        }

        [Test]
        public void Every_inhabited_settlement_gets_a_profile_and_ruins_and_lairs_get_none()
        {
            for (ulong seed = 0; seed < 20; seed++)
            {
                var (_, _, layout, people) = Make(seed);
                var expected = new List<int>();
                foreach (RunSettlement s in layout.Settlements)
                {
                    if (s.Kind != SettlementKind.Ruins && s.Kind != SettlementKind.Lair)
                    {
                        expected.Add(s.Index);
                    }
                }

                Assert.That(people.Settlements.Count, Is.EqualTo(expected.Count));
                int next = 0;
                for (int i = 0; i < expected.Count; i++)
                {
                    SettlementPopulace p = people.Settlements[i];
                    Assert.That(p.Settlement, Is.EqualTo(expected[i]));
                    Assert.That(p.SecondaryRace, Is.Not.EqualTo(p.PrimaryRace));
                    Assert.That(p.SecondarySharePermille, Is.InRange(0, 480));
                    Assert.That(p.MinoritySharePermille, Is.InRange(0, 250));
                    Assert.That(p.MeanAgePermille, Is.InRange(200, 650));
                    Assert.That(p.MeanHealthPermille, Is.InRange(300, 950));
                    Assert.That(p.FirstResident, Is.EqualTo(next));
                    Assert.That(p.ResidentCount, Is.InRange(0, PopulacePlanner.MaxResidentsFor(layout.Settlements[p.Settlement].Kind)));
                    next += p.ResidentCount;
                }

                Assert.That(next, Is.EqualTo(people.Residents.Count));
                Assert.That(people.SecondaryRace, Is.Not.EqualTo(people.PrimaryRace));
            }
        }

        [Test]
        public void Every_resident_keeps_its_field_contracts()
        {
            int total = 0;
            for (ulong seed = 0; seed < 20; seed++)
            {
                var (_, _, layout, people) = Make(seed);
                foreach (SettlementPopulace p in people.Settlements)
                {
                    for (int i = p.FirstResident; i < p.FirstResident + p.ResidentCount; i++)
                    {
                        RunResident r = people.Residents[i];
                        total++;
                        Assert.That(r.Settlement, Is.EqualTo(p.Settlement));
                        Assert.That(layout.Buildings[r.Building].Settlement, Is.EqualTo(p.Settlement));
                        Assert.That(System.Enum.IsDefined(typeof(NpcRace), r.Race) && (int)r.Race < PopulacePlanner.RaceCount);
                        Assert.That(System.Enum.IsDefined(typeof(NpcRole), r.Role) && (int)r.Role < PopulacePlanner.RoleCount);
                        Assert.That(r.AgePermille, Is.InRange(40, 980));
                        Assert.That(r.LifeStage, Is.EqualTo(PopulacePlanner.StageFor(r.AgePermille)));
                        Assert.That(r.AgeYears, Is.EqualTo(math.max(1, r.AgePermille * PopulacePlanner.LifespanYears(r.Race) / 1000)));
                        Assert.That(r.HealthPermille, Is.InRange(50, 1000));
                        Assert.That(r.StatureZMilli, Is.InRange(-3464, 3464));
                        Assert.That(r.BulkZMilli, Is.InRange(-3464, 3464));
                        Assert.That(r.StyleZMilli, Is.InRange(-3464, 3464));
                        Assert.That(math.length(r.Direction), Is.EqualTo(1f).Within(1e-4f));
                        Assert.That(math.length(r.Facing), Is.EqualTo(1f).Within(1e-4f));
                        Assert.That(math.abs(math.dot(r.Facing, r.Direction)), Is.LessThan(1e-3f));
                        if (r.LifeStage == NpcLifeStage.Child)
                        {
                            Assert.That(r.Role, Is.EqualTo(NpcRole.None));
                        }
                    }
                }
            }

            Assert.That(total, Is.GreaterThan(200), "the fixture must actually produce people");
        }

        [Test]
        public void Residents_stand_outside_buildings_apart_from_each_other_and_block_bodies()
        {
            for (ulong seed = 0; seed < 12; seed++)
            {
                var (planet, _, layout, people) = Make(seed);
                var clearance = new LayoutClearance(planet, layout, 0f);
                for (int i = 0; i < people.Residents.Count; i++)
                {
                    RunResident r = people.Residents[i];
                    Assert.That(clearance.IsInsideBuilding(r.Direction, PopulacePlanner.BodyRadiusM), Is.False);
                    Assert.That(people.IsBlocked(r.Direction, 0f), Is.True);
                    for (int k = i + 1; k < people.Residents.Count; k++)
                    {
                        if (people.Residents[k].Settlement == r.Settlement)
                        {
                            Assert.That(math.distance(people.Residents[k].Direction, r.Direction) * planet.Radius,
                                Is.GreaterThanOrEqualTo(2.19f));
                        }
                    }
                }

                if (people.Residents.Count > 0)
                {
                    Assert.That(people.IsBlocked(-people.Residents[0].Direction, 5f), Is.False);
                }
            }
        }

        [Test]
        public void Unstandable_ground_is_never_used()
        {
            var (_, _, _, people) = Make(3, isStandable: d => d.y > 0f);
            foreach (RunResident r in people.Residents)
            {
                Assert.That(r.Direction.y, Is.GreaterThan(0f));
            }

            Assert.That(Make(3, isStandable: _ => false).people.Residents.Count, Is.Zero);
        }

        [Test]
        public void Where_people_can_stand_never_changes_who_they_are()
        {
            RunPopulace all = Make(5).people, half = Make(5, isStandable: d => d.y > 0f).people;
            var bySeed = new Dictionary<ulong, RunResident>();
            foreach (RunResident r in all.Residents)
            {
                bySeed[r.Seed] = r;
            }

            Assert.That(half.Residents.Count, Is.LessThanOrEqualTo(all.Residents.Count));
            foreach (RunResident r in half.Residents)
            {
                Assert.That(bySeed.TryGetValue(r.Seed, out RunResident same), Is.True);
                Assert.That((same.Race, same.Role, same.Sex, same.AgePermille, same.HealthPermille, same.Building),
                    Is.EqualTo((r.Race, r.Role, r.Sex, r.AgePermille, r.HealthPermille, r.Building)));
            }
        }

        [Test]
        public void A_settlement_is_mostly_its_primary_race_with_a_visible_minority()
        {
            int primary = 0, secondary = 0, total = 0;
            for (ulong seed = 0; seed < 60; seed++)
            {
                RunPopulace people = Make(seed, planetType: PlanetTypes[seed % 6]).people;
                foreach (SettlementPopulace p in people.Settlements)
                {
                    for (int i = p.FirstResident; i < p.FirstResident + p.ResidentCount; i++)
                    {
                        NpcRace race = people.Residents[i].Race;
                        total++;
                        primary += race == p.PrimaryRace ? 1 : 0;
                        secondary += race == p.SecondaryRace ? 1 : 0;
                    }
                }
            }

            Assert.That(primary, Is.GreaterThan(total / 2));
            Assert.That(secondary, Is.GreaterThan(total / 10));
            Assert.That(total - primary - secondary, Is.GreaterThan(0), "strangers of a third race turn up");
        }

        [Test]
        public void Age_and_health_cluster_around_the_settlement_mean_with_rare_outliers()
        {
            int near = 0, far = 0, total = 0;
            long healthGap = 0;
            for (ulong seed = 0; seed < 60; seed++)
            {
                RunPopulace people = Make(seed).people;
                foreach (SettlementPopulace p in people.Settlements)
                {
                    for (int i = p.FirstResident; i < p.FirstResident + p.ResidentCount; i++)
                    {
                        RunResident r = people.Residents[i];
                        int off = math.abs(r.AgePermille - p.MeanAgePermille);
                        total++;
                        near += off <= 170 ? 1 : 0;
                        far += off > 340 ? 1 : 0;
                        healthGap += r.HealthPermille - p.MeanHealthPermille;
                    }
                }
            }

            // A normal keeps ≈ 68 % within one σ and ≈ 5 % beyond two; a uniform over the same range would not.
            Assert.That(near, Is.InRange(total * 58 / 100, total * 78 / 100));
            Assert.That(far, Is.InRange(1, total * 10 / 100));
            Assert.That(healthGap / total, Is.InRange(-80, 20), "age wears health down a little, never up");
        }

        [Test]
        public void Every_race_and_role_and_life_stage_appears_across_seeds()
        {
            var races = new HashSet<NpcRace>();
            var roles = new HashSet<NpcRole>();
            var stages = new HashSet<NpcLifeStage>();
            var planetPrimaries = new HashSet<NpcRace>();
            for (ulong seed = 0; seed < 240; seed++)
            {
                RunPopulace people = Make(seed, planetType: PlanetTypes[seed % 6]).people;
                planetPrimaries.Add(people.PrimaryRace);
                foreach (RunResident r in people.Residents)
                {
                    races.Add(r.Race);
                    roles.Add(r.Role);
                    stages.Add(r.LifeStage);
                }
            }

            Assert.That(races.Count, Is.EqualTo(PopulacePlanner.RaceCount));
            Assert.That(roles.Count, Is.EqualTo(PopulacePlanner.RoleCount));
            Assert.That(stages.Count, Is.EqualTo(5));
            Assert.That(planetPrimaries.Count, Is.GreaterThanOrEqualTo(10), "planets differ in who built them");
        }

        [Test]
        public void Textile_varies_within_a_town_and_across_planets()
        {
            int lowest = 1000, highest = 0, widestTown = 0;
            for (ulong seed = 0; seed < 32; seed++)
            {
                RunPopulace people = Make(seed).people;
                foreach (SettlementPopulace town in people.Settlements)
                {
                    if (town.ResidentCount < 2) continue;
                    int min = 1000, max = 0;
                    for (int i = town.FirstResident; i < town.FirstResident + town.ResidentCount; i++)
                    {
                        int textile = people.Residents[i].TextilePermille;
                        Assert.That(textile, Is.InRange(0, 1000));
                        min = math.min(min, textile);
                        max = math.max(max, textile);
                    }

                    widestTown = math.max(widestTown, max - min);
                    lowest = math.min(lowest, min);
                    highest = math.max(highest, max);
                }
            }

            Assert.That(widestTown, Is.InRange(100, 360));
            Assert.That(highest - lowest, Is.GreaterThan(700));
        }

        [Test]
        public void Planet_type_favours_its_own_peoples()
        {
            int[] lava = PopulacePlanner.RaceWeights("lava_planet"), plain = PopulacePlanner.RaceWeights(null);
            Assert.That(lava.Length, Is.EqualTo(PopulacePlanner.RaceCount));
            Assert.That(lava[(int)NpcRace.Dragonkin], Is.GreaterThan(plain[(int)NpcRace.Dragonkin]));
            Assert.That(lava[(int)NpcRace.Human], Is.EqualTo(plain[(int)NpcRace.Human]));
            foreach (string type in PlanetTypes)
            {
                Assert.That(PopulacePlanner.RaceWeights(type), Has.All.GreaterThan(0));
            }
        }

        [Test]
        public void The_era_temper_shifts_settlement_means()
        {
            RunPopulace plain = Make(9).people, harsh = Make(9, temper: new PopulaceTemper(-60, -150)).people;
            Assert.That(harsh.Settlements.Count, Is.EqualTo(plain.Settlements.Count));
            for (int i = 0; i < plain.Settlements.Count; i++)
            {
                Assert.That(harsh.Settlements[i].MeanHealthPermille, Is.LessThan(plain.Settlements[i].MeanHealthPermille));
                Assert.That(harsh.Settlements[i].MeanAgePermille, Is.LessThanOrEqualTo(plain.Settlements[i].MeanAgePermille));
                Assert.That(harsh.Settlements[i].PrimaryRace, Is.EqualTo(plain.Settlements[i].PrimaryRace));
            }
        }

        [Test]
        public void Life_stages_ascend_with_age()
        {
            NpcLifeStage last = NpcLifeStage.Child;
            for (int age = 0; age <= 1000; age++)
            {
                NpcLifeStage stage = PopulacePlanner.StageFor(age);
                Assert.That(stage, Is.GreaterThanOrEqualTo(last));
                last = stage;
            }

            Assert.That(PopulacePlanner.StageFor(0), Is.EqualTo(NpcLifeStage.Child));
            Assert.That(last, Is.EqualTo(NpcLifeStage.Elder));
            Assert.That(PopulacePlanner.LifespanYears(NpcRace.Elf), Is.GreaterThan(PopulacePlanner.LifespanYears(NpcRace.Human)));
        }

        [Test]
        public void Same_inputs_give_the_same_populace()
        {
            for (ulong seed = 0; seed < 30; seed++)
            {
                RunPopulace a = Make(seed).people, b = Make(seed).people;
                Assert.That(PopulacePlanner.Hash(a), Is.EqualTo(PopulacePlanner.Hash(b)));
                Assert.That(a.Residents.Count, Is.EqualTo(b.Residents.Count));
                for (int i = 0; i < a.Residents.Count; i++)
                {
                    Assert.That(math.distance(a.Residents[i].Direction, b.Residents[i].Direction), Is.Zero);
                    Assert.That(math.distance(a.Residents[i].Facing, b.Residents[i].Facing), Is.Zero);
                }
            }

            Assert.That(PopulacePlanner.Hash(Make(1).people), Is.Not.EqualTo(PopulacePlanner.Hash(Make(2).people)));
        }

        [Test]
        public void Contract_violations_throw()
        {
            var (planet, plan, layout, people) = Make(1);
            Assert.Throws<ContractException>(() => PopulacePlanner.Generate(default, plan, layout, default, null));
            Assert.Throws<ContractException>(() => PopulacePlanner.Generate(planet, null, layout, default, null));
            Assert.Throws<ContractException>(() => PopulacePlanner.Generate(planet, plan, null, default, null));
            Assert.Throws<ContractException>(() => PopulacePlanner.Hash(null));
            Assert.Throws<ContractException>(() => PopulacePlanner.StageFor(-1));
            Assert.Throws<ContractException>(() => PopulacePlanner.StageFor(1001));
            Assert.Throws<ContractException>(() => PopulacePlanner.LifespanYears((NpcRace)99));
            Assert.Throws<ContractException>(() => new PopulaceTemper(201, 0));
            Assert.Throws<ContractException>(() => new PopulaceTemper(0, -201));
            Assert.Throws<ContractException>(() => people.IsBlocked(float3.zero, 0f));
            Assert.Throws<ContractException>(() => people.IsBlocked(new float3(0f, 1f, 0f), -1f));
            Assert.Throws<ContractException>(() => people.Step(-1, 50));
            Assert.Throws<ContractException>(() => people.Step(0, 0));
            Assert.Throws<ContractException>(() => people.Step(0, 1001));
            Assert.Throws<ContractException>(() => people.CurrentDirection(-1));
            Assert.Throws<ContractException>(() => people.CurrentFacing(people.Residents.Count));
            Assert.Throws<ContractException>(() => PopulacePlanner.DutyFor((NpcRole)99));
            Assert.Throws<ContractException>(() => PopulacePlanner.DutySpecFor((NpcDuty)99));
            Assert.Throws<ContractException>(() => PopulacePlanner.MaxResidentsFor((SettlementKind)99));
        }

        [Test]
        public void Settlement_population_scales_with_settlement_kind_without_overcrowding()
        {
            Assert.That(PopulacePlanner.MaxResidentsFor(SettlementKind.Ruins), Is.Zero);
            Assert.That(PopulacePlanner.MaxResidentsFor(SettlementKind.Lair), Is.Zero);
            Assert.That(PopulacePlanner.MaxResidentsFor(SettlementKind.SkyTribe),
                Is.EqualTo(PopulacePlanner.MaxResidentsFor(SettlementKind.IslandSettlement)));
            Assert.That(PopulacePlanner.MaxResidentsFor(SettlementKind.SkyTribe),
                Is.LessThan(PopulacePlanner.MaxResidentsFor(SettlementKind.Tribe)));
            Assert.That(PopulacePlanner.MaxResidentsFor(SettlementKind.Tribe),
                Is.LessThan(PopulacePlanner.MaxResidentsFor(SettlementKind.Village)));
            Assert.That(PopulacePlanner.MaxResidentsFor(SettlementKind.Village),
                Is.LessThanOrEqualTo(PopulacePlanner.MaxResidentsFor(SettlementKind.DeepSeaCity)));
            Assert.That(PopulacePlanner.MaxResidentsFor(SettlementKind.DeepSeaCity),
                Is.LessThan(PopulacePlanner.MaxResidentsFor(SettlementKind.Town)));
            Assert.That(PopulacePlanner.MaxResidentsFor(SettlementKind.Town),
                Is.LessThan(PopulacePlanner.MaxResidentsFor(SettlementKind.City)));
            Assert.That(PopulacePlanner.MaxResidentsFor(SettlementKind.City),
                Is.LessThan(PopulacePlanner.MaxResidentsFor(SettlementKind.CityState)));
            Assert.That(PopulacePlanner.MaxResidentsFor(SettlementKind.CityState),
                Is.EqualTo(PopulacePlanner.MaxPerSettlement));

            var counts = new Dictionary<SettlementKind, (int total, int settlements)>();
            foreach (float r in new[] { 320f, 1280f })
            {
                for (ulong seed = 0; seed < 40; seed++)
                {
                    var (_, _, layout, people) = Make(seed, radius: r);
                    foreach (SettlementPopulace sp in people.Settlements)
                    {
                        SettlementKind kind = layout.Settlements[sp.Settlement].Kind;
                        Assert.That(sp.ResidentCount, Is.InRange(0, PopulacePlanner.MaxResidentsFor(kind)),
                            $"radius {r} seed {seed} {kind}");
                        counts.TryGetValue(kind, out var c);
                        counts[kind] = (c.total + sp.ResidentCount, c.settlements + 1);
                    }
                }
            }

            float Avg(SettlementKind k) => (float)counts[k].total / counts[k].settlements;
            Assert.That(counts.ContainsKey(SettlementKind.Tribe), Is.True);
            Assert.That(counts.ContainsKey(SettlementKind.Town), Is.True);
            Assert.That(counts.ContainsKey(SettlementKind.City), Is.True);
            Assert.That(counts.ContainsKey(SettlementKind.CityState), Is.True);
            Assert.That(Avg(SettlementKind.Tribe), Is.LessThan(Avg(SettlementKind.Town)));
            Assert.That(Avg(SettlementKind.Town), Is.LessThan(Avg(SettlementKind.City)));
            Assert.That(Avg(SettlementKind.City), Is.LessThan(Avg(SettlementKind.CityState)));
        }

        [Test]
        public void Residents_receive_role_duties_and_step_strictly_inside_their_settlement()
        {
            var (planet, _, layout, people) = Make(7);
            var clearance = new LayoutClearance(planet, layout, 0f);
            Assert.That(people.StepVersion, Is.Zero);
            Assert.That(people.Residents.Count, Is.GreaterThan(0));

            for (int i = 0; i < people.Residents.Count; i++)
            {
                RunResident r = people.Residents[i];
                NpcDutySpec spec = PopulacePlanner.DutySpecFor(r.Duty);
                Assert.That(r.Duty, Is.EqualTo(PopulacePlanner.DutyFor(r.Role)));
                Assert.That(r.WanderMode, Is.EqualTo(spec.Mode));
                Assert.That(r.SpeedPermilleMean, Is.InRange(spec.SpeedPermille.Min, spec.SpeedPermille.Max));
                Assert.That(r.MoveMsMean, Is.InRange(spec.MoveMs.Min, spec.MoveMs.Max));
                Assert.That(r.PauseMsMean, Is.InRange(spec.PauseMs.Min, spec.PauseMs.Max));
                Assert.That(clearance.IsContainedInSettlement(r.Settlement, r.Direction, PopulacePlanner.BodyRadiusM), Is.True);
            }

            long now = 0;
            const int dt = 100;
            for (int step = 0; step < 250; step++)
            {
                now += dt;
                people.Step(now, dt);
            }

            Assert.That(people.StepVersion, Is.EqualTo(250));
            int moved = 0;
            for (int i = 0; i < people.Residents.Count; i++)
            {
                RunResident r = people.Residents[i];
                float3 live = people.CurrentDirection(i);
                Assert.That(clearance.IsInsideBuilding(live, PopulacePlanner.BodyRadiusM), Is.False, $"resident {i} inside building");
                Assert.That(clearance.IsContainedInSettlement(r.Settlement, live, PopulacePlanner.BodyRadiusM), Is.True,
                    $"resident {i} stepped outside settlement {r.Settlement}");
                Assert.That(people.IsBlocked(live, 0f), Is.True);
                if (math.distance(live, r.Direction) * planet.Radius > 0.1f)
                {
                    moved++;
                }
            }

            Assert.That(moved, Is.GreaterThan(0), "at least some NPCs wander inside town over 25 s");
        }

        [Test]
        public void Snapshot_seed_12345_is_pinned()
        {
            Assert.That(PopulacePlanner.GeneratorVersion, Is.EqualTo(5), "bump the pin with the version");
            ulong h = PopulacePlanner.Hash(Make(12345).people);
            Assert.That(h, Is.EqualTo(SnapshotSeed12345V5), "actual " + h);
            ulong e = PopulacePlanner.Hash(Make(12345, planetType: "lava_planet",
                temper: new PopulaceTemper(0, 0, WorldEra.AgeOfSail)).people);
            Assert.That(e, Is.EqualTo(SnapshotSeed12345V5Era), "actual " + e);
        }

        [Test]
        public void Every_planet_type_and_era_puts_its_main_race_above_humans_and_every_other_people()
        {
            foreach (string type in PlanetTypes)
            {
                for (int i = 0; i < WorldEras.Count; i++)
                {
                    var era = (WorldEra)i;
                    NpcRace? main = PopulacePlanner.MainRace(type, WorldEras.Group(era));
                    Assert.That(main, Is.Not.Null, type);
                    Assert.That(main, Is.Not.EqualTo(NpcRace.Human), type);
                    int[] w = PopulacePlanner.RaceWeights(type, era);
                    int top = w[(int)main.Value];
                    Assert.That(top, Is.GreaterThanOrEqualTo(w[(int)NpcRace.Human]), $"{type} {era}");
                    for (int r = 1; r < PopulacePlanner.RaceCount; r++)
                    {
                        if (r != (int)main.Value)
                        {
                            Assert.That(w[r], Is.LessThan(top), $"{type} {era} {(NpcRace)r} vs {main}");
                        }
                    }
                }
            }
        }

        [Test]
        public void Era_weights_are_the_tier_weights_with_only_the_main_race_raised()
        {
            foreach (string type in PlanetTypes)
            {
                for (int i = 0; i < WorldEras.Count; i++)
                {
                    var era = (WorldEra)i;
                    int[] tier = PopulacePlanner.RaceWeights(type, WorldEras.TechTier(era));
                    int[] w = PopulacePlanner.RaceWeights(type, era);
                    int main = (int)PopulacePlanner.MainRace(type, WorldEras.Group(era)).Value;
                    for (int r = 0; r < PopulacePlanner.RaceCount; r++)
                    {
                        Assert.That(w[r], r == main ? Is.GreaterThan(tier[r]) : Is.EqualTo(tier[r]), $"{type} {era} {(NpcRace)r}");
                    }
                }
            }

            Assert.That(PopulacePlanner.RaceWeights(null, WorldEra.SpaceOpera), Is.EqualTo(PopulacePlanner.RaceWeights(null, 2)));
            Assert.That(PopulacePlanner.MainRace(null, 0), Is.Null);
            Assert.That(PopulacePlanner.MainRace("unknown_planet", 2), Is.Null);
        }

        [Test]
        public void Era_groups_and_tiers_follow_the_timeline()
        {
            Assert.That(WorldEras.Count, Is.EqualTo(System.Enum.GetValues(typeof(WorldEra)).Length));
            Assert.That(WorldEras.Count, Is.EqualTo(WorldEras.GroupCount * 5));
            Assert.That(WorldEras.Group(WorldEra.MythicDawn), Is.Zero);
            Assert.That(WorldEras.Group(WorldEra.MedievalHighFantasy), Is.Zero);
            Assert.That(WorldEras.Group(WorldEra.AgeOfSail), Is.EqualTo(1));
            Assert.That(WorldEras.Group(WorldEra.CrystalCyber), Is.EqualTo(1));
            Assert.That(WorldEras.Group(WorldEra.Solarpunk), Is.EqualTo(2));
            Assert.That(WorldEras.Group(WorldEra.VoidAscension), Is.EqualTo(2));
            Assert.That(WorldEras.TechTier(WorldEra.AgeOfSail), Is.Zero);
            Assert.That(WorldEras.TechTier(WorldEra.AetherSteam), Is.EqualTo(1));
            Assert.That(WorldEras.TechTier(WorldEra.ElectricNeon), Is.EqualTo(1));
            Assert.That(WorldEras.TechTier(WorldEra.CrystalCyber), Is.EqualTo(2));
            Assert.That(WorldEras.TechTier(WorldEra.PostApocalypse), Is.EqualTo(2));
            for (int i = 1; i < WorldEras.Count; i++)
            {
                Assert.That(WorldEras.TechTier((WorldEra)i), Is.GreaterThanOrEqualTo(WorldEras.TechTier((WorldEra)(i - 1))));
            }

            var temper = new PopulaceTemper(10, -20, WorldEra.DieselIron);
            Assert.That(temper.Era, Is.EqualTo(WorldEra.DieselIron));
            Assert.That(temper.TechTier, Is.EqualTo(1));
            Assert.That(new PopulaceTemper(10, -20, 1).Era, Is.Null);
        }

        [Test]
        public void Era_contract_violations_throw()
        {
            Assert.Throws<ContractException>(() => WorldEras.Group((WorldEra)15));
            Assert.Throws<ContractException>(() => WorldEras.TechTier((WorldEra)(-1)));
            Assert.Throws<ContractException>(() => PopulacePlanner.RaceWeights("lava_planet", (WorldEra)99));
            Assert.Throws<ContractException>(() => PopulacePlanner.MainRace("lava_planet", -1));
            Assert.Throws<ContractException>(() => PopulacePlanner.MainRace("lava_planet", WorldEras.GroupCount));
            Assert.Throws<ContractException>(() => new PopulaceTemper(0, 300, WorldEra.Solarpunk));
        }

        [Test]
        public void Technology_raises_the_odds_of_sci_fi_peoples_and_robots_and_only_theirs()
        {
            NpcRace[] machineAge = { NpcRace.Starborn, NpcRace.Mantid, NpcRace.Android, NpcRace.Automaton };
            foreach (string type in PlanetTypes)
            {
                int[] t0 = PopulacePlanner.RaceWeights(type, 0), t1 = PopulacePlanner.RaceWeights(type, 1),
                    t2 = PopulacePlanner.RaceWeights(type, 2);
                Assert.That(t0, Is.EqualTo(PopulacePlanner.RaceWeights(type)));
                Assert.That(t1, Has.All.GreaterThan(0));
                Assert.That(t2, Has.All.GreaterThan(0));
                Assert.That(t1[(int)NpcRace.Automaton], Is.GreaterThan(t0[(int)NpcRace.Automaton]));
                foreach (NpcRace race in machineAge)
                {
                    Assert.That(t2[(int)race], Is.GreaterThan(t0[(int)race]), $"{type} {race}");
                }

                for (int i = 0; i < PopulacePlanner.RaceCount; i++)
                {
                    if (System.Array.IndexOf(machineAge, (NpcRace)i) < 0)
                    {
                        Assert.That(t2[i], Is.EqualTo(t0[i]), $"{type} {(NpcRace)i} is not a machine-age people");
                    }
                }
            }
        }

        [Test]
        public void A_spacefaring_era_peoples_more_robots_than_a_primal_one()
        {
            int primal = 0, future = 0, primalAll = 0, futureAll = 0;
            for (ulong seed = 0; seed < 24; seed++)
            {
                foreach (RunResident r in Make(seed, temper: new PopulaceTemper(0, 0, 0)).people.Residents)
                {
                    primalAll++;
                    primal += r.Race == NpcRace.Android || r.Race == NpcRace.Automaton ? 1 : 0;
                }

                foreach (RunResident r in Make(seed, temper: new PopulaceTemper(0, 0, 2)).people.Residents)
                {
                    futureAll++;
                    future += r.Race == NpcRace.Android || r.Race == NpcRace.Automaton ? 1 : 0;
                }
            }

            Assert.That(future * (long)primalAll, Is.GreaterThan(2L * primal * futureAll));
        }

        [Test]
        public void New_peoples_have_a_lifespan_and_the_tables_cover_every_race()
        {
            Assert.That(System.Enum.GetValues(typeof(NpcRace)).Length, Is.EqualTo(PopulacePlanner.RaceCount));
            foreach (NpcRace race in System.Enum.GetValues(typeof(NpcRace)))
            {
                Assert.That(PopulacePlanner.LifespanYears(race), Is.GreaterThan(0));
            }

            Assert.That(PopulacePlanner.RaceWeights(null).Length, Is.EqualTo(PopulacePlanner.RaceCount));
        }

        [Test]
        public void Tech_tier_contract_violations_throw()
        {
            Assert.Throws<ContractException>(() => PopulacePlanner.RaceWeights("lava_planet", -1));
            Assert.Throws<ContractException>(() => PopulacePlanner.RaceWeights("lava_planet", PopulaceTemper.MaxTechTier + 1));
            Assert.Throws<ContractException>(() => new PopulaceTemper(0, 0, -1));
            Assert.Throws<ContractException>(() => new PopulaceTemper(0, 0, PopulaceTemper.MaxTechTier + 1));
            Assert.That(new PopulaceTemper(10, 20).TechTier, Is.Zero);
            Assert.That(new PopulaceTemper(10, 20, 2).TechTier, Is.EqualTo(2));
        }

        [Test]
        public void Planet_plus_non_mainland_settlements_receive_valid_residents()
        {
            var type = ScriptableObject.CreateInstance<PlanetTypeDef>();
            _created.Add(type);
            type.SetId("verdant_planet");
            type.Set(new List<string> { "forest", "river_valley" }, new List<Element> { Element.Wood, Element.Water });
            var bigPlanet = new PlanetConfig(960f, float3.zero);
            System.Func<float3, bool> archipelagic = d => d.y > 0.35f || d.y < -0.75f;
            RunPlan plan = RunPlanner.Generate(bigPlanet, 7, type, CreatureStage.Adult, _pool, _vocab, archipelagic);
            RunLayout layout = SettlementPlanner.Generate(bigPlanet, plan, archipelagic);
            RunPopulace populace = PopulacePlanner.Generate(bigPlanet, plan, layout, default, archipelagic);
            var clearance = new LayoutClearance(bigPlanet, layout, 0f);

            int nonMainlandProfiles = 0;
            foreach (SettlementPopulace sp in populace.Settlements)
            {
                SettlementKind kind = layout.Settlements[sp.Settlement].Kind;
                if (kind == SettlementKind.SkyTribe || kind == SettlementKind.DeepSeaCity || kind == SettlementKind.IslandSettlement)
                {
                    nonMainlandProfiles++;
                    Assert.That(sp.ResidentCount, Is.GreaterThan(0), $"non-mainland settlement {kind} should have residents");
                }
            }

            Assert.That(nonMainlandProfiles, Is.GreaterThan(0));
            foreach (RunResident r in populace.Residents)
            {
                Assert.That(clearance.IsInsideSettlementBuildings(r.Settlement, r.Direction, PopulacePlanner.BodyRadiusM), Is.False);
                Assert.That(clearance.IsContainedInSettlement(r.Settlement, r.Direction, PopulacePlanner.BodyRadiusM), Is.True);
            }
        }

        [Test]
        public void Populace_and_trainers_never_spawn_inside_or_walk_through_buildings_even_with_large_steps()
        {
            var type = ScriptableObject.CreateInstance<PlanetTypeDef>();
            _created.Add(type);
            type.SetId("verdant_planet");
            type.Set(new List<string> { "forest", "river_valley" }, new List<Element> { Element.Wood, Element.Water });
            var planet = new PlanetConfig(LobbyPlanet.RadiusM, float3.zero);
            PlanetHeight height = PlanetHeight.ForPlanet(planet, LobbyPlanet.Seed);
            using PlanetTemplates templates = LobbyPlanetPlanner.BuildTemplates(planet);
            TemplateView view = templates.View;
            System.Func<float3, float> ground = d => templates.Sample(height, d);
            System.Func<float3, bool> isLand = d => !view.IsSea(d) && view.River(d) <= 0.05f &&
                                                    ground(d) >= LobbyPlanetPlanner.MinDryAltitudeM;

            RunPlan plan = LobbyPlanetPlanner.BuildPlan(planet, type, _pool, _vocab, isLand);
            RunLayout layout = LobbyPlanetPlanner.BuildLayout(planet, plan, isLand, ground);
            RunPopulace people = PopulacePlanner.Generate(planet, plan, layout, default, isLand);
            RunTrainers trainers = TrainerPlanner.Generate(planet, plan, layout, _pool, _ => "forest", isLand, 12, 20);
            var clearance = new LayoutClearance(planet, layout, 0f);

            var prevResident = new float3[people.Residents.Count];
            for (int i = 0; i < prevResident.Length; i++)
            {
                prevResident[i] = people.CurrentDirection(i);
                Assert.That(clearance.IsInsideBuilding(prevResident[i], PopulacePlanner.BodyRadiusM), Is.False,
                    $"resident {i} spawned inside building");
                Assert.That(isLand(prevResident[i]), Is.True, $"resident {i} spawned in water");
            }

            var prevTrainer = new float3[trainers.Trainers.Count];
            for (int i = 0; i < prevTrainer.Length; i++)
            {
                prevTrainer[i] = trainers.CurrentDirection(i);
                Assert.That(clearance.IsInsideBuilding(prevTrainer[i], PopulacePlanner.BodyRadiusM), Is.False,
                    $"trainer {i} spawned inside building");
                Assert.That(clearance.IsInsideSettlement(prevTrainer[i], PopulacePlanner.BodyRadiusM), Is.False,
                    $"trainer {i} spawned inside settlement");
                Assert.That(isLand(prevTrainer[i]), Is.True, $"trainer {i} spawned in water");
            }

            long now = 0;
            int[] dts = { 100, 250, 500 };
            for (int step = 0; step < 300; step++)
            {
                int dt = dts[step % dts.Length];
                now += dt;
                people.Step(now, dt);
                trainers.Step(now, dt);

                for (int i = 0; i < prevResident.Length; i++)
                {
                    float3 curr = people.CurrentDirection(i);
                    float3 a = prevResident[i];
                    for (int k = 1; k <= 4; k++)
                    {
                        float3 sample = math.normalize(math.lerp(a, curr, k * 0.25f));
                        Assert.That(clearance.IsInsideBuilding(sample, PopulacePlanner.BodyRadiusM), Is.False,
                            $"resident {i} crossed building at step {step}");
                        Assert.That(isLand(sample), Is.True, $"resident {i} stepped in water at step {step}");
                    }

                    prevResident[i] = curr;
                }

                for (int i = 0; i < prevTrainer.Length; i++)
                {
                    float3 curr = trainers.CurrentDirection(i);
                    float3 a = prevTrainer[i];
                    for (int k = 1; k <= 4; k++)
                    {
                        float3 sample = math.normalize(math.lerp(a, curr, k * 0.25f));
                        Assert.That(clearance.IsInsideBuilding(sample, PopulacePlanner.BodyRadiusM), Is.False,
                            $"trainer {i} crossed building at step {step}");
                        Assert.That(clearance.IsInsideSettlement(sample, PopulacePlanner.BodyRadiusM), Is.False,
                            $"trainer {i} entered settlement at step {step}");
                        Assert.That(isLand(sample), Is.True, $"trainer {i} stepped in water at step {step}");
                    }

                    prevTrainer[i] = curr;
                }
            }
        }

        [Test]
        public void TriggerFlee_marks_resident_fleeing_and_expires_after_duration()
        {
            RunPopulace people = Make(12345UL).people;
            Assert.That(people.Residents.Count, Is.GreaterThan(0));

            int idx = 0;
            float3 threat = people.CurrentDirection(idx);
            Assert.That(people.IsFleeing(idx, 1000), Is.False);

            people.TriggerFlee(idx, threat, 1000);
            Assert.That(people.IsFleeing(idx, 1000), Is.True);
            Assert.That(people.IsFleeing(idx, 1000 + RunPopulace.FleeDurationMs - 1), Is.True);
            Assert.That(people.IsFleeing(idx, 1000 + RunPopulace.FleeDurationMs), Is.False);

            for (long t = 1050; t <= 3000; t += 50)
            {
                people.Step(t, 50);
            }

            Assert.That(math.length(people.CurrentDirection(idx)), Is.EqualTo(1f).Within(1e-4f));
            Assert.Throws<ContractException>(() => people.TriggerFlee(-1, threat, 1000));
            Assert.Throws<ContractException>(() => people.TriggerFlee(idx, float3.zero, 1000));
            Assert.Throws<ContractException>(() => people.TriggerFlee(idx, threat, -1));
            Assert.Throws<ContractException>(() => people.IsFleeing(-1, 1000));
        }
    }
}
