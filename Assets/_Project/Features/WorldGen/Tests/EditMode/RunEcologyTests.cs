using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Cosmimera.GameData;
using Cosmimera.Planet;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.WorldGen.Tests
{
    // REQ: docs/design/creature-ecology.md (P3-31; Q-C62 competitive exclusion).
    public sealed class RunEcologyTests
    {
        // Pinned digest of RunEcology.Hash for seed 12345 on the fixture below; update only with a
        // RunEcology.GeneratorVersion bump (testing.md).
        private const ulong SnapshotSeed12345V4 = 13164999376809776213UL;

        private const float Radius = 640f;
        private readonly List<Object> _created = new List<Object>();
        private PlanetTypeDef _type;
        private List<CreatureDef> _pool;
        private RunPlanVocabulary _vocab;
        private NicheDef _shared;
        private NicheDef _forestOnly;

        [SetUp]
        public void SetUp()
        {
            _type = ScriptableObject.CreateInstance<PlanetTypeDef>();
            _created.Add(_type);
            _type.SetId("verdant_planet");
            _type.Set(new List<string> { "forest", "river_valley" }, new List<Element> { Element.Wood, Element.Water });
            // Every line shares one wide niche: lots of same-niche, different-line conflicts to resolve.
            _shared = Niche("niche_shared", WanderMode.BoundedRandom, 12000, new[] { "grassland", "forest" },
                new HabitWeight(Habit.Vigilant, 3), new HabitWeight(Habit.Territorial, 1));
            _forestOnly = Niche("niche_forest", WanderMode.Loop, 9000, new[] { "forest" }, new HabitWeight(Habit.Tolerant, 1));
            _pool = new List<CreatureDef>();
            foreach (string line in new[] { "wood", "fire", "water" })
            {
                for (int stage = 0; stage < 3; stage++)
                {
                    Element e = line == "wood" ? Element.Wood : line == "fire" ? Element.Fire : Element.Water;
                    _pool.Add(Form(line + "_" + stage, line, (CreatureStage)stage, e,
                        new NicheCandidate(_shared, 2), new NicheCandidate(_forestOnly, 1)));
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

        private NicheDef Niche(string id, WanderMode mode, int radiusMm, string[] habitats, params HabitWeight[] habits)
        {
            NicheDef n = ScriptableObject.CreateInstance<NicheDef>();
            _created.Add(n);
            n.SetId(id);
            bool unbounded = mode == WanderMode.UnboundedRandom;
            n.Set(id, new List<string>(habitats), new List<HabitWeight>(habits), mode, unbounded ? 0 : radiusMm,
                unbounded ? radiusMm : 0, new WanderDistribution(300, 40, 50, 50, 900),
                new WanderDistribution(5000, 1000, 1500, 500, 60000), new WanderDistribution(5000, 1200, 2000, 250, 60000));
            n.SetDiels(new List<DielWeight>
            {
                new DielWeight(DielActivity.Diurnal, 2), new DielWeight(DielActivity.Nocturnal, 1),
                new DielWeight(DielActivity.Cathemeral, 1),
            });
            return n;
        }

        private CreatureDef Form(string id, string line, CreatureStage stage, Element e, params NicheCandidate[] niches)
        {
            var c = ScriptableObject.CreateInstance<CreatureDef>();
            _created.Add(c);
            c.SetId(id);
            c.Set(line, stage, CreatureSizeClass.M, AiStyle.Charge, new List<NicheCandidate>(niches), null, 0,
                new List<EvolutionMaterial>(), new int[10], new List<ElementValue> { new ElementValue(e, 15) },
                new CreatureStats(78, 25, 25, 25, 25, 25), null, null, "{}", false);
            return c;
        }

        // Northern hemisphere is forest, southern grassland: the habitat filter has something to bite on.
        private static string Habitat(float3 d) => d.y >= 0f ? "forest" : "grassland";

        private RunPlan Ecology(ulong seed)
        {
            RunPlan raw = RunPlanner.Generate(new PlanetConfig(Radius, float3.zero), seed, _type, CreatureStage.Adult, _pool,
                _vocab, null);
            return RunEcology.Apply(raw, _pool, Radius, Habitat, null);
        }

        [Test]
        public void BoundedNormal_stays_in_bounds_and_is_exact_at_zero_sd()
        {
            var rng = new Pcg32(1, 2);
            Assert.That(BoundedNormal.Sample(ref rng, 500, 0, 1, 1000), Is.EqualTo(500));
            Assert.That(BoundedNormal.Sample(ref rng, 5000, 0, 1, 1000), Is.EqualTo(1000), "clamped");
            for (int i = 0; i < 2000; i++)
            {
                Assert.That(BoundedNormal.Sample(ref rng, 300, 400, 50, 900), Is.InRange(50, 900));
            }

            Assert.Throws<ContractException>(() => BoundedNormal.Sample(ref rng, 0, -1, 0, 1));
            Assert.Throws<ContractException>(() => BoundedNormal.Sample(ref rng, 0, 1, 2, 1));
        }

        [Test]
        public void BoundedNormal_consumes_twelve_draws_whatever_the_sd()
        {
            var a = new Pcg32(9, 9);
            var b = new Pcg32(9, 9);
            BoundedNormal.Sample(ref a, 10, 0, 1, 100);
            for (int i = 0; i < 12; i++)
            {
                b.NextUInt();
            }

            Assert.That(a.NextUInt(), Is.EqualTo(b.NextUInt()));
        }

        [Test]
        public void BoundedNormal_mean_and_spread_are_roughly_right()
        {
            var rng = new Pcg32(3, 4);
            const int n = 20000;
            double sum = 0, sq = 0;
            for (int i = 0; i < n; i++)
            {
                int v = BoundedNormal.Sample(ref rng, 10000, 1000, 0, 20000);
                sum += v;
                sq += (double)v * v;
            }

            double mean = sum / n;
            double sd = System.Math.Sqrt(sq / n - mean * mean);
            Assert.That(mean, Is.EqualTo(10000).Within(30));
            Assert.That(sd, Is.EqualTo(1000).Within(40));
        }

        [Test]
        public void Draw_respects_the_habitat_filter_and_the_allowed_habits()
        {
            CreatureDef form = _pool[0];
            for (ulong k = 0; k < 300; k++)
            {
                WildIndividual g = WildIndividual.Draw(form, "grassland", k);
                Assert.That(g.Niche, Is.SameAs(_shared), "the forest-only niche is filtered out in grassland");
                Assert.That(g.Habit, Is.EqualTo(Habit.Vigilant).Or.EqualTo(Habit.Territorial));
                Assert.That(g.SpeedPermilleMean, Is.InRange(50, 900));
                Assert.That(g.StreamKey, Is.EqualTo(k));
            }

            int forest = 0;
            for (ulong k = 0; k < 3000; k++)
            {
                if (WildIndividual.Draw(form, "forest", k).Niche == _forestOnly)
                {
                    forest++;
                }
            }

            Assert.That(forest, Is.InRange(850, 1150), "weights 2:1 → about a third");
        }

        [Test]
        public void Draw_is_deterministic_and_fails_loudly_without_candidates()
        {
            WildIndividual a = WildIndividual.Draw(_pool[3], "forest", 77);
            WildIndividual b = WildIndividual.Draw(_pool[3], "forest", 77);
            Assert.That((a.Niche, a.Habit, a.SpeedPermilleMean, a.MoveMsMean, a.PauseMsMean),
                Is.EqualTo((b.Niche, b.Habit, b.SpeedPermilleMean, b.MoveMsMean, b.PauseMsMean)));
            Assert.Throws<ContractException>(() => WildIndividual.Draw(_pool[3], "glacier", 1));
            Assert.Throws<ContractException>(() => WildIndividual.Draw(null, "forest", 1));
            Assert.Throws<ContractException>(() =>
                _ = new WildIndividual(_forestOnly, Habit.Dominant, DielActivity.Cathemeral, 300, 5000, 5000, 0), "habit outside the niche");
            Assert.Throws<ContractException>(() =>
                _ = new WildIndividual(_forestOnly, Habit.Tolerant, DielActivity.Cathemeral, 9999, 5000, 5000, 0), "mean outside the distribution");
        }

        // REQ: creature-ecology.md#晝夜活動性 — the draw reads its own stream after niche, habit and means.
        [Test]
        public void Diel_is_drawn_from_the_niche_set_on_its_own_stream()
        {
            CreatureDef fire = Form("diel_fire", "diel_fire", CreatureStage.Adult, Element.Fire, new NicheCandidate(_shared, 1));
            CreatureDef shadow = Form("diel_shadow", "diel_shadow", CreatureStage.Adult, Element.Shadow,
                new NicheCandidate(_shared, 1));
            for (ulong k = 0; k < 200; k++)
            {
                WildIndividual a = WildIndividual.Draw(fire, "forest", k);
                WildIndividual b = WildIndividual.Draw(shadow, "forest", k);
                Assert.That(a.Diel, Is.EqualTo(WildIndividual.Draw(fire, "forest", k).Diel), "deterministic");
                Assert.That(a.Diel, Is.Not.EqualTo(DielActivity.Crepuscular), "outside the niche set never drawn");
                // The element only reweights the diel draw, so everything drawn before it is untouched.
                Assert.That((a.Niche, a.Habit, a.SpeedPermilleMean, a.MoveMsMean, a.PauseMsMean),
                    Is.EqualTo((b.Niche, b.Habit, b.SpeedPermilleMean, b.MoveMsMean, b.PauseMsMean)));
            }
        }

        [Test]
        public void Shadow_triples_nocturnal_and_light_triples_diurnal()
        {
            // _shared: diurnal 2, nocturnal 1, cathemeral 1 → nocturnal 1/4 plain, 3/6 shadow; diurnal 2/4 plain, 6/8 light.
            CreatureDef fire = Form("w_fire", "w_fire", CreatureStage.Adult, Element.Fire, new NicheCandidate(_shared, 1));
            CreatureDef shadow = Form("w_shadow", "w_shadow", CreatureStage.Adult, Element.Shadow, new NicheCandidate(_shared, 1));
            CreatureDef light = Form("w_light", "w_light", CreatureStage.Adult, Element.Light, new NicheCandidate(_shared, 1));
            const int n = 4000;
            int fireNight = 0, shadowNight = 0, fireDay = 0, lightDay = 0;
            for (ulong k = 0; k < n; k++)
            {
                fireNight += WildIndividual.Draw(fire, "forest", k).Diel == DielActivity.Nocturnal ? 1 : 0;
                fireDay += WildIndividual.Draw(fire, "forest", k).Diel == DielActivity.Diurnal ? 1 : 0;
                shadowNight += WildIndividual.Draw(shadow, "forest", k).Diel == DielActivity.Nocturnal ? 1 : 0;
                lightDay += WildIndividual.Draw(light, "forest", k).Diel == DielActivity.Diurnal ? 1 : 0;
            }

            Assert.That(fireNight / (float)n, Is.EqualTo(0.25f).Within(0.03f));
            Assert.That(shadowNight / (float)n, Is.EqualTo(0.5f).Within(0.03f));
            Assert.That(fireDay / (float)n, Is.EqualTo(0.5f).Within(0.03f));
            Assert.That(lightDay / (float)n, Is.EqualTo(0.75f).Within(0.03f));
            Assert.That(WildIndividual.DielWeightFor(new DielWeight(DielActivity.Nocturnal, 2), Element.Light), Is.EqualTo(2));
        }

        [Test]
        public void Diel_fails_loudly_without_weights_and_rejects_values_outside_the_set()
        {
            NicheDef bare = ScriptableObject.CreateInstance<NicheDef>();
            _created.Add(bare);
            bare.SetId("niche_bare");
            bare.Set("niche_bare", new List<string> { "forest" }, new List<HabitWeight> { new HabitWeight(Habit.Tolerant, 1) },
                WanderMode.BoundedRandom, 9000, 0, new WanderDistribution(300, 0, 0, 50, 900),
                new WanderDistribution(5000, 0, 0, 500, 60000), new WanderDistribution(5000, 0, 0, 250, 60000));
            CreatureDef form = Form("bare", "bare", CreatureStage.Adult, Element.Fire, new NicheCandidate(bare, 1));
            Assert.Throws<ContractException>(() => WildIndividual.Draw(form, "forest", 1), "no default diel");
            Assert.Throws<ContractException>(() =>
                _ = new WildIndividual(_forestOnly, Habit.Tolerant, DielActivity.Crepuscular, 300, 5000, 5000, 0));
        }

        // REQ: creature-ecology.md#晝夜活動性 — "defeat N" counts the whole run: the step is sized against every
        // non-boss spawn of its element (hidden ones included; the player may wait for their phase), never against
        // those active in one phase, and ecology (which draws the diel) leaves the quest untouched.
        [Test]
        public void DefeatWild_is_sized_against_the_whole_run_total()
        {
            for (ulong seed = 0; seed < 20; seed++)
            {
                RunPlan p = Ecology(seed);
                foreach (RunQuestStep step in p.Quest)
                {
                    if (step.Kind != QuestStepKind.DefeatWild)
                    {
                        continue;
                    }

                    int total = 0;
                    foreach (RunSpawn s in p.Spawns)
                    {
                        CreatureDef def = _pool.Find(c => c.Id == s.CreatureId);
                        total += s.Role != SpawnRole.Boss && RunPlanner.MainElement(def) == step.Element ? 1 : 0;
                    }

                    Assert.That(total, Is.GreaterThanOrEqualTo(step.Count), $"seed {seed}");
                }
            }
        }

        [Test]
        public void KeyFor_separates_nearby_keys_and_seeds()
        {
            Assert.That(WildIndividual.KeyFor(1, 0), Is.Not.EqualTo(WildIndividual.KeyFor(1, 1)));
            Assert.That(WildIndividual.KeyFor(1, 0), Is.Not.EqualTo(WildIndividual.KeyFor(2, 0)));
            Assert.That(WildIndividual.KeyFor(5, 9), Is.EqualTo(WildIndividual.KeyFor(5, 9)));
        }

        [Test]
        public void Explicit_quest_targets_relocate_in_ring_order_or_report_a_conflict()
        {
            var raw = RunPlanner.Generate(new PlanetConfig(Radius, float3.zero), 12345, _type,
                CreatureStage.Adult, _pool, _vocab, null);
            int boss = raw.Quest[raw.Quest.Count - 1].TargetSpawn;
            float3 origin = raw.Spawns[boss].Direction;
            var requirements = new Dictionary<int, QuestRequirement>
            {
                [boss] = new QuestRequirement("spring", requiresWater: true, requiresFlora: true),
            };
            SurfaceResources Site(float3 p) => math.distance(p, origin) > 0.01f
                ? SurfaceResources.LiquidWater | SurfaceResources.Flora : SurfaceResources.Flora;
            RunPlan Generate() => RunEcology.Apply(raw, _pool, Radius, Habitat, null,
                requirements: requirements, resourcesAt: Site);
            var moved = Generate();
            Assert.That(moved.Quest[moved.Quest.Count - 1].TargetSpawn, Is.EqualTo(boss));
            Assert.That(moved.Spawns[boss].CreatureId, Is.EqualTo(raw.Spawns[boss].CreatureId));
            Assert.That(Site(moved.Spawns[boss].Direction) & SurfaceResources.LiquidWater, Is.Not.EqualTo(SurfaceResources.None));
            Assert.That(RunEcology.Hash(moved), Is.EqualTo(RunEcology.Hash(Generate())));
            Assert.Throws<ContractException>(() => RunEcology.Apply(raw, _pool, Radius, Habitat, null, requirements: requirements));
            var conflict = Assert.Throws<ContractException>(() => RunEcology.Apply(raw, _pool, Radius, Habitat, null,
                requirements: requirements, resourcesAt: _ => SurfaceResources.Flora));
            StringAssert.Contains("spring", conflict.Message);
            requirements[-1] = new QuestRequirement("orphan");
            Assert.Throws<ContractException>(() => Generate());
        }

        [Test]
        public void Same_niche_different_species_never_share_an_activity_area()
        {
            for (ulong seed = 0; seed < 40; seed++)
            {
                RunPlan p = Ecology(seed);
                for (int i = 0; i < p.Spawns.Count; i++)
                {
                    RunSpawn a = p.Spawns[i];
                    Assert.That(a.Individual, Is.Not.Null);
                    Assert.That(a.Individual.Niche.Allows(Habitat(a.Direction)), Is.True, $"seed {seed} spawn {i}: habitat");
                    for (int j = 0; j < i; j++)
                    {
                        RunSpawn b = p.Spawns[j];
                        if (a.Individual.Niche != b.Individual.Niche || LineOf(a) == LineOf(b))
                        {
                            continue;
                        }

                        if (a.ConfrontationId >= 0 || b.ConfrontationId >= 0)
                        {
                            continue;
                        }

                        float arc = math.acos(math.clamp(math.dot(a.Direction, b.Direction), -1f, 1f)) * Radius;
                        float limit = (a.Individual.Niche.ActivityRadiusMm + b.Individual.Niche.ActivityRadiusMm) * 0.001f;
                        Assert.That(arc, Is.GreaterThanOrEqualTo(limit - 1e-2f), $"seed {seed}: spawns {j} and {i} overlap");
                    }
                }
            }
        }

        [Test]
        public void Apply_keeps_everything_but_ecology_and_moved_directions()
        {
            RunPlan raw = RunPlanner.Generate(new PlanetConfig(Radius, float3.zero), 5, _type, CreatureStage.Adult, _pool, _vocab, null);
            RunPlan eco = RunEcology.Apply(raw, _pool, Radius, Habitat, null);
            Assert.That(eco.Spawns.Count, Is.GreaterThanOrEqualTo(raw.Spawns.Count));
            int moved = 0;
            for (int i = 0; i < raw.Spawns.Count; i++)
            {
                Assert.That(eco.Spawns[i].CreatureId, Is.EqualTo(raw.Spawns[i].CreatureId));
                Assert.That(eco.Spawns[i].Role, Is.EqualTo(raw.Spawns[i].Role));
                Assert.That(eco.Spawns[i].Region, Is.EqualTo(raw.Spawns[i].Region));
                Assert.That(eco.Spawns[i].Group, Is.EqualTo(raw.Spawns[i].Group));
                moved += math.any(eco.Spawns[i].Direction != raw.Spawns[i].Direction) ? 1 : 0;
            }

            Assert.That(moved, Is.GreaterThan(0), "packs mix lines within 5 m, so some same-niche members must move");
            Assert.That(eco.Quest, Is.EqualTo(raw.Quest));
            Assert.That(raw.Spawns[0].Individual, Is.Null, "the input plan is not mutated");
        }

        [Test]
        public void Apply_is_deterministic_and_pinned()
        {
            ulong a = RunEcology.Hash(Ecology(12345));
            Assert.That(RunEcology.Hash(Ecology(12345)), Is.EqualTo(a));
            Assert.That(RunEcology.Hash(Ecology(12346)), Is.Not.EqualTo(a));
            Assert.That(RunEcology.GeneratorVersion, Is.EqualTo(4));
            Assert.That(a, Is.EqualTo(SnapshotSeed12345V4), "re-pin only with a RunEcology.GeneratorVersion bump");
        }

        // REQ: planet-world.md#自然生物 — every spawn carries its look from its own stream; bosses and elites never injured.
        [Test]
        public void Apply_draws_each_look_on_its_own_stream_and_never_injures_bosses_or_elites()
        {
            int injured = 0, normal = 0, exempt = 0;
            for (ulong seed = 1; seed <= 40; seed++)
            {
                RunPlan eco = Ecology(seed);
                for (int i = 0; i < eco.Spawns.Count; i++)
                {
                    RunSpawn s = eco.Spawns[i];
                    WildIndividual ind = s.Individual;
                    bool eligible = s.Role == SpawnRole.Normal;
                    Assert.That(ind.Look, Is.EqualTo(WildIndividual.DrawLook(ind.StreamKey, eligible)));
                    if (eligible)
                    {
                        normal++;
                        injured += ind.Injured ? 1 : 0;
                    }
                    else
                    {
                        exempt++;
                        Assert.That(ind.Injured, Is.False, s.Role + " must never be injured");
                    }
                }
            }

            Assert.That(exempt, Is.GreaterThan(0), "fixture must contain bosses/elites");
            Assert.That(injured, Is.GreaterThan(0));
            Assert.That(injured, Is.LessThan(normal * 25 / 100), "injury stays a minority (12 %)");
        }

        [Test]
        public void Apply_look_does_not_shift_niche_habit_means_or_diel()
        {
            RunPlan raw = RunPlanner.Generate(new PlanetConfig(Radius, float3.zero), 7, _type, CreatureStage.Adult, _pool, _vocab, null);
            RunPlan eco = RunEcology.Apply(raw, _pool, Radius, Habitat, null);
            for (int i = 0; i < raw.Spawns.Count; i++)
            {
                WildIndividual got = eco.Spawns[i].Individual;
                WildIndividual plain = WildIndividual.Draw(_pool.Find(c => c.Id == raw.Spawns[i].CreatureId),
                    Habitat(raw.Spawns[i].Direction), WildIndividual.KeyFor(raw.Seed, (ulong)i));
                Assert.That(got.Niche, Is.SameAs(plain.Niche));
                Assert.That(got.Habit, Is.EqualTo(plain.Habit));
                Assert.That(got.Diel, Is.EqualTo(plain.Diel));
                Assert.That(got.SpeedPermilleMean, Is.EqualTo(plain.SpeedPermilleMean));
                Assert.That(got.MoveMsMean, Is.EqualTo(plain.MoveMsMean));
                Assert.That(got.PauseMsMean, Is.EqualTo(plain.PauseMsMean));
                Assert.That(got.StreamKey, Is.EqualTo(plain.StreamKey));
            }
        }

        [Test]
        public void Apply_preconditions()
        {
            RunPlan raw = RunPlanner.Generate(new PlanetConfig(Radius, float3.zero), 5, _type, CreatureStage.Adult, _pool, _vocab, null);
            Assert.Throws<ContractException>(() => RunEcology.Apply(null, _pool, Radius, Habitat, null));
            Assert.Throws<ContractException>(() => RunEcology.Apply(raw, _pool, 0f, Habitat, null));
            Assert.Throws<ContractException>(() => RunEcology.Apply(raw, _pool, Radius, null, null));
            Assert.Throws<ContractException>(() => RunEcology.Apply(raw, _pool, Radius, d => "glacier", null),
                "a habitat no candidate allows is a data error");
        }

        [Test]
        public void Apply_keeps_non_boss_wild_spawns_and_confrontations_outside_inhabited_settlements()
        {
            var planet = new PlanetConfig(Radius, float3.zero);
            for (ulong seed = 0; seed < 8; seed++)
            {
                RunPlan raw = RunPlanner.Generate(planet, seed, _type, CreatureStage.Adult, _pool, _vocab, null);
                RunLayout layout = SettlementPlanner.Generate(planet, raw, null);
                var clearance = new LayoutClearance(planet, layout, 0f);
                RunPlan eco = RunEcology.Apply(raw, _pool, Radius, Habitat, null, clearance.IsInsideSettlement);
                for (int i = 0; i < eco.Spawns.Count; i++)
                {
                    RunSpawn s = eco.Spawns[i];
                    if (s.Role == SpawnRole.Boss)
                    {
                        continue;
                    }

                    Assert.That(clearance.IsInsideSettlement(s.Direction, 1f), Is.False,
                        $"seed {seed} non-boss wild spawn {i} ({s.Role}) ended up inside settlement");
                }

                for (int c = 0; c < eco.Confrontations.Count; c++)
                {
                    Assert.That(clearance.IsInsideSettlement(eco.Confrontations[c].Center, 1f), Is.False,
                        $"seed {seed} confrontation {c} inside settlement");
                }
            }
        }

        private string LineOf(RunSpawn s) => _pool.Find(c => c.Id == s.CreatureId).LineId;
    }
}
