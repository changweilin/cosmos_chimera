using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Planet;
using NUnit.Framework;
using Unity.Mathematics;

namespace Cosmimera.WorldGen.Tests
{
    public sealed class ScatterPlannerTests
    {
        private static readonly PlanetConfig Planet = new PlanetConfig(640f, float3.zero);

        private static float Hills(float3 d) => 3f * math.sin(d.x * 40f) * math.cos(d.z * 35f);

        private static ScatterPlanner Planner(string type = "verdant_planet", System.Func<float3, bool> isClear = null) =>
            new ScatterPlanner(Planet, 12345, type, Hills, d => d.y < -0.9f, isClear);

        private static ulong Fold(ulong h, ulong v) => (h ^ v) * 1099511628211ul;

        private static ulong Digest(ScatterPlanner p, float3 up, bool understory = false)
        {
            var cells = new HashSet<long>();
            p.CollectCells(up, 90f, cells);
            var keys = new List<long>(cells);
            keys.Sort();
            ulong h = 14695981039346656037ul;
            foreach (long k in keys)
            {
                if (p.IsUnderstoryKey(k) != understory || !p.TryGetItem(k, out ScatterItem it)) continue;
                h = Fold(h, (ulong)k);
                h = Fold(h, (ulong)it.KindIndex);
                h = Fold(h, math.asuint(it.Direction.x));
                h = Fold(h, math.asuint(it.Direction.y));
                h = Fold(h, math.asuint(it.Direction.z));
                h = Fold(h, math.asuint(it.SizeM));
                h = Fold(h, math.asuint(it.YawDeg));
            }

            return h;
        }

        [Test]
        public void Repeated_scans_after_cross_face_evictions_match_fresh_cell_sets()
        {
            var planner = Planner();
            var expected = new HashSet<long>();
            var actual = new HashSet<long>();
            float3 corner = math.normalize(new float3(1, 1, 1));
            planner.CollectCells(corner, 90f, expected);
            planner.CollectCells(-corner, 520f, actual);
            Assert.That(actual.Count, Is.GreaterThan(8191));
            planner.CollectCells(corner, 90f, actual);
            Assert.That(actual.SetEquals(expected), Is.True);
        }

        [Test]
        public void Same_inputs_give_the_same_items_in_any_order()
        {
            float3 up = math.normalize(new float3(1, 1, 1));
            ScatterPlanner a = Planner(), b = Planner();
            var cells = new HashSet<long>();
            a.CollectCells(up, 90f, cells);
            var keys = new List<long>(cells);
            keys.Sort((x, y) => y.CompareTo(x));
            foreach (long k in keys) b.TryGetItem(k, out _);
            Assert.That(Digest(b, up), Is.EqualTo(Digest(a, up)));
            Assert.That(Digest(b, up, true), Is.EqualTo(Digest(a, up, true)));
            Assert.That(Digest(a, up), Is.EqualTo(Digest(a, up)), "cached answers equal fresh ones");
        }

        // Snapshot (testing.md): update only with a ScatterPlanner.GeneratorVersion change.
        [Test]
        public void Snapshot_seed_12345()
        {
            // Version 8 (P3-25-S1/S2): plantations filter direct landform trees/logs to the stand's single species & age,
            // and Log BlockRadiusM raised from 0.3S to 0.4S to match ScatterField's CapsuleCollider half-length.
            // Version 7 (緯度×海拔 flora): five climate trees joined the canopy catalog and four plants the understory,
            // and the landform tables list them, so both digests were re-pinned.
            // Version 6 (P3-19): weak trees become snags, so the canopy digest was re-pinned; understory unchanged.
            // Version 5 (P3-24 a): granite_tor joined the canopy catalog, shifting every understory kind index by one,
            // so the understory digest was re-pinned; the canopy digest is version 4's (no geology map → same items).
            // Version 10 opts in at world setup. Both legacy digests must stay identical.
            Assert.That(ScatterPlanner.GeneratorVersion, Is.EqualTo(10), "new version: re-pin the digests below");
            float3 up = math.normalize(new float3(1, 1, 1));
            Assert.That(Digest(Planner(), up, true), Is.EqualTo(UnderstoryDigest));
            Assert.That(Digest(Planner(), up), Is.EqualTo(SnapshotDigest));
        }

        private static ScatterPlanner PerPoint(System.Func<float3, float> chanceAt) =>
            new ScatterPlanner(Planet, 12345, "verdant_planet", Hills, d => d.y < -0.9f, null, chanceAt);

        [Test]
        public void A_uniform_per_point_density_equals_the_constant_planner()
        {
            float3 up = math.normalize(new float3(1, 1, 1));
            ScatterPlanner p = PerPoint(_ => 0.55f);
            Assert.That(Digest(p, up), Is.EqualTo(SnapshotDigest));
            Assert.That(Digest(p, up, true), Is.EqualTo(UnderstoryDigest));
        }

        [Test]
        public void Ocean_filter_preserves_dry_draws_and_submerged_rock()
        {
            int forest = ScatterBiomes.BiomeOf("forest");
            ScatterPlanner Plan(float? sea) =>
                new ScatterPlanner(Planet, 12345, "verdant_planet", _ => -1f, _ => false, null, _ => 1f,
                    (_, _) => forest, (_, _) => Geology.Native, null, seaLevelM: sea);
            Assert.Throws<ContractException>(() => Plan(float.NaN));
            var dry = Plan(null);
            float3 up = new float3(1, 0, 0);
            Assert.AreEqual(Digest(dry, up), Digest(Plan(-1.1f), up));
            Assert.AreEqual(Digest(dry, up, true), Digest(Plan(-1.1f), up, true));
            var cells = new HashSet<long>();
            dry.CollectCells(up, 90f, cells);
            foreach (float sea in new[] { -1f, 0f })
            {
                var wet = Plan(sea);
                int trees = 0, rocks = 0;
                foreach (long key in cells)
                {
                    if (!dry.TryGetItem(key, out var original)) continue;
                    bool kept = wet.TryGetItem(key, out var item);
                    if (original.Shape == ScatterShape.Tree)
                    {
                        trees++;
                        Assert.IsFalse(kept);
                    }
                    if (original.Shape == ScatterShape.Rock)
                    {
                        rocks++;
                        Assert.IsTrue(kept);
                        Assert.AreEqual(original.Direction, item.Direction);
                    }
                }
                Assert.Positive(trees);
                Assert.Positive(rocks);
            }
        }

        [Test]
        public void River_filter_clears_both_vegetation_layers_and_preserves_rocks_and_dry_draws()
        {
            int forest = ScatterBiomes.BiomeOf("forest");
            ScatterPlanner Plan(System.Func<float3, float> coverage) =>
                new ScatterPlanner(Planet, 12345, "verdant_planet", _ => 3f, null, null, _ => 1f,
                    (_, _) => forest, (_, _) => Geology.Native, null, riverCoverage: coverage);
            var dry = Plan(null);
            var wet = Plan(_ => 1f);
            var bank = Plan(_ => 0.15f);
            var cells = new HashSet<long>();
            float3 up = new float3(1, 0, 0);
            dry.CollectCells(up, 130f, cells);
            int trees = 0, retained = 0, under = 0, rocks = 0;
            foreach (long key in cells)
            {
                if (wet.TryGetItem(key, out ScatterItem w))
                {
                    Assert.That(w.Shape, Is.EqualTo(ScatterShape.Rock));
                    Assert.That(dry.TryGetItem(key, out ScatterItem original), Is.True);
                    Assert.That(w.Direction, Is.EqualTo(original.Direction));
                    rocks++;
                }
                if (!dry.TryGetItem(key, out ScatterItem d)) continue;
                if (dry.IsUnderstoryKey(key)) under++;
                if (d.Shape != ScatterShape.Tree) continue;
                trees++;
                if (bank.TryGetItem(key, out _)) retained++;
            }

            Assert.That(rocks, Is.Positive);
            Assert.That(under, Is.Positive);
            Assert.That(retained, Is.InRange(1, trees - 1));
            var clear = Plan(_ => 0f);
            Assert.That(Digest(clear, up), Is.EqualTo(Digest(dry, up)));
            Assert.That(Digest(clear, up, true), Is.EqualTo(Digest(dry, up, true)));
            Assert.Throws<ContractException>(() => Digest(Plan(_ => float.NaN), up));
        }

        [Test]
        public void Wild_groves_open_gaps_and_fill_dense_patches_without_moving_survivors()
        {
            int forest = ScatterBiomes.BiomeOf("forest");
            ScatterPlanner Plan(bool grouped) =>
                new ScatterPlanner(Planet, 12345, "verdant_planet", _ => 3f, null, null, _ => 0.52f,
                    (_, _) => forest, (_, _) => Geology.Native, null, groupWildTrees: grouped);
            var uniform = Plan(false);
            var grouped = Plan(true);
            int gained = 0, lost = 0;
            for (long key = 0; key < 6L * uniform.CellsPerFace * uniform.CellsPerFace; key += 17)
            {
                bool before = uniform.TryGetItem(key, out ScatterItem a);
                bool after = grouped.TryGetItem(key, out ScatterItem b);
                if (before && after)
                {
                    Assert.That(b.Direction, Is.EqualTo(a.Direction));
                    Assert.That(b.KindIndex, Is.EqualTo(a.KindIndex));
                }
                if (before == after) continue;
                Assert.That(grouped.ForestTypeOfCell(key), Is.Not.EqualTo(ForestType.Plantation));
                ScatterItem changed = after ? b : a;
                Assert.That(changed.Shape, Is.EqualTo(ScatterShape.Tree));
                float cover = ScatterBiomes.GroveDensity(changed.Direction);
                if (after)
                {
                    Assert.That(cover, Is.GreaterThan(0.6f));
                    gained++;
                }
                else
                {
                    Assert.That(cover, Is.LessThan(0.63f));
                    lost++;
                }
            }
            Assert.That(gained, Is.Positive);
            Assert.That(lost, Is.Positive);
        }

        [Test]
        public void Per_point_density_only_removes_or_keeps_canopy_items()
        {
            // Bare west, full east: the east must match a planner that is full everywhere, item for item.
            ScatterPlanner split = PerPoint(d => d.x > 0f ? 1f : 0f);
            var full = new ScatterPlanner(Planet, 12345, "verdant_planet", Hills, d => d.y < -0.9f, null, 1f);
            int kept = 0, removed = 0;
            for (long k = 0; k < 6L * full.CellsPerFace * full.CellsPerFace; k += 11)
            {
                bool inFull = full.TryGetItem(k, out ScatterItem f);
                bool inSplit = split.TryGetItem(k, out ScatterItem s);
                if (!inFull)
                {
                    Assert.That(inSplit, Is.False);
                    continue;
                }

                Assert.That(inSplit, Is.EqualTo(f.Direction.x > 0f));
                if (!inSplit)
                {
                    removed++;
                    continue;
                }

                kept++;
                Assert.That(s.Direction, Is.EqualTo(f.Direction));
                Assert.That(s.KindIndex, Is.EqualTo(f.KindIndex));
                Assert.That(s.SizeM, Is.EqualTo(f.SizeM));
                Assert.That(s.YawDeg, Is.EqualTo(f.YawDeg));
            }

            Assert.That(kept, Is.GreaterThan(100));
            Assert.That(removed, Is.GreaterThan(100));
        }

        [Test]
        public void Per_point_density_contract_violations_throw()
        {
            Assert.Throws<ContractException>(() =>
                new ScatterPlanner(Planet, 1, null, Hills, null, null, (System.Func<float3, float>)null));
            ScatterPlanner bad = PerPoint(_ => 1.5f);
            Assert.Throws<ContractException>(() =>
            {
                for (long k = 0; k < 50; k++) bad.TryGetItem(k, out _);
            });
        }

        private const ulong SnapshotDigest = 10931489910376922669ul;
        private const ulong UnderstoryDigest = 153095783664297808ul;

        [Test]
        public void Understory_kinds_follow_their_altitude_band_and_keep_off_the_canopy()
        {
            // Swells of ±12 m around the 7.68 m highland line, gentle enough to pass the slope test.
            float Terraces(float3 d) => 12f * math.sin(d.x * 9f);
            foreach (string type in new[] { "verdant_planet", "storm_planet", "twilight_planet" })
            {
                var p = new ScatterPlanner(Planet, 777, type, Terraces, null, null);
                var seen = new HashSet<string>();
                var near = new List<ScatterItem>();
                int checkedForCanopy = 0;
                for (long k = 6L * p.CellsPerFace * p.CellsPerFace; k < p.KeyCount; k += 5)
                {
                    if (!p.TryGetItem(k, out ScatterItem it)) continue;
                    Assert.That(it.KindIndex, Is.GreaterThanOrEqualTo(p.CanopyKindCount));
                    ScatterKind kind = p.Kinds[it.KindIndex];
                    seen.Add(kind.Id);
                    bool highland = it.AltitudeM >= ScatterPlanner.HighlandFractionOfRadius * Planet.Radius;
                    Assert.That(kind.Habitat, Is.Not.EqualTo(highland ? ScatterHabitat.Lowland : ScatterHabitat.Highland));
                    Assert.That(it.SizeM, Is.InRange(kind.MinSizeM, kind.MaxSizeM));
                    bool soft = it.Shape == ScatterShape.TallGrass || it.Shape == ScatterShape.Fern ||
                                it.Shape == ScatterShape.Reed || it.Shape == ScatterShape.Flowers;
                    Assert.That(it.Blocks, Is.EqualTo(!soft));
                    Assert.That(it.VolumeL, Is.GreaterThanOrEqualTo(1));
                    if (checkedForCanopy++ % 20 != 0) continue;
                    near.Clear();
                    p.Query(it.Direction, 3f, near);
                    foreach (ScatterItem other in near)
                    {
                        if (p.IsUnderstoryKey(other.CellKey)) continue;
                        Assert.That(math.distance(it.Direction, other.Direction) * Planet.Radius,
                            Is.GreaterThan(it.BlockRadiusM + other.BlockRadiusM), "nothing grows out of a trunk or rock");
                    }
                }

                Assert.That(seen.Count, Is.GreaterThanOrEqualTo(2), type + ": more than one understory species");
            }

            // The verdant planet's own landform is forest: ferns everywhere, cane clumps on the highland.
            var forest = new ScatterPlanner(Planet, 777, "verdant_planet", Terraces, null, null);
            var ids = new HashSet<string>();
            for (long k = 6L * forest.CellsPerFace * forest.CellsPerFace; k < forest.KeyCount; k += 5)
            {
                if (forest.TryGetItem(k, out ScatterItem it)) ids.Add(forest.Kinds[it.KindIndex].Id);
            }

            Assert.That(ids, Is.SupersetOf(new[] { "fern", "shrub", "bamboo" }));
            Assert.That(ids, Has.No.Member("reed"), "reeds belong to river valleys and swamps");
        }

        [Test]
        public void Every_planner_uses_the_species_catalog_and_the_same_key_space()
        {
            foreach (string type in new[] { "verdant_planet", "lava_planet", "ice_crystal_planet", "storm_planet",
                         "mineral_planet", "twilight_planet", null, "no_such_planet" })
            {
                var p = new ScatterPlanner(Planet, 1, type, Hills, null, null);
                Assert.That(p.Kinds, Is.SameAs(ScatterBiomes.KindsFor(type)));
                Assert.That(p.Kinds.Count, Is.EqualTo(ScatterBiomes.Species.Count));
                Assert.That(p.CanopyKindCount, Is.EqualTo(ScatterBiomes.CanopySpeciesCount));
                Assert.That(p.KeyCount, Is.EqualTo(6L * p.CellsPerFace * p.CellsPerFace +
                                                    6L * p.UnderstoryCellsPerFace * p.UnderstoryCellsPerFace));
            }
        }

        private static Dictionary<string, int> CanopyCensus(ScatterPlanner p, System.Func<ScatterItem, bool> where = null)
        {
            var census = new Dictionary<string, int>();
            for (long k = 0; k < 6L * p.CellsPerFace * p.CellsPerFace; k += 3)
            {
                if (!p.TryGetItem(k, out ScatterItem it) || (where != null && !where(it))) continue;
                string id = p.Kinds[it.KindIndex].Id;
                census[id] = census.TryGetValue(id, out int n) ? n + 1 : 1;
            }

            return census;
        }

        private static ScatterPlanner WithBiome(string landform, ulong seed = 12345) =>
            new ScatterPlanner(Planet, seed, "verdant_planet", Hills, null, null, _ => 0.7f,
                (d, roll) => ScatterBiomes.BiomeOf(landform));

        // REQ: planet-world.md#散佈 (Q-W15) — the landform under a point decides what grows there.
        [Test]
        public void Species_follow_the_landform_under_each_point()
        {
            int desert = ScatterBiomes.BiomeOf("desert"), forest = ScatterBiomes.BiomeOf("forest");
            var p = new ScatterPlanner(Planet, 12345, "verdant_planet", Hills, null, null, _ => 0.7f,
                (d, roll) => d.x > 0f ? forest : desert);
            Dictionary<string, int> east = CanopyCensus(p, it => it.Direction.x > 0.05f);
            Dictionary<string, int> west = CanopyCensus(p, it => it.Direction.x < -0.05f);
            Assert.That(east.ContainsKey("cactus"), Is.False);
            Assert.That(east["broadleaf"] + east["conifer"], Is.GreaterThan(200));
            Assert.That(west.ContainsKey("broadleaf") || west.ContainsKey("conifer"), Is.False, "no forest in the desert");
            Assert.That(west["cactus"], Is.GreaterThan(50));
            Assert.That(west["sandstone"], Is.GreaterThan(50));
        }

        [Test]
        public void Minerals_stones_and_cold_ground_species_appear_in_their_landforms()
        {
            Dictionary<string, int> canyon = CanopyCensus(WithBiome("canyon"));
            Assert.That(canyon.Keys, Is.SupersetOf(new[] { "sandstone", "stone_spire", "ore_copper", "ore_gold", "coal_seam", "gem_geode" }));
            Dictionary<string, int> cavern = CanopyCensus(WithBiome("cave"));
            Assert.That(cavern.Keys, Is.SupersetOf(new[] { "stone_spire", "limestone", "marble", "ore_silver", "gem_geode", "giant_mushroom" }));
            Dictionary<string, int> rift = CanopyCensus(WithBiome("rift_valley"));
            Assert.That(rift.Keys, Is.SupersetOf(new[] { "basalt", "basalt_column", "ore_iron", "oil_shale" }));
            Dictionary<string, int> ice = CanopyCensus(WithBiome("ice_field"));
            Assert.That(ice.Keys, Is.SupersetOf(new[] { "ice_spire", "moraine" }));
            Assert.That(ice.ContainsKey("broadleaf"), Is.False);
            Dictionary<string, int> swamp = CanopyCensus(WithBiome("swamp"));
            Assert.That(swamp.Keys, Is.SupersetOf(new[] { "swamp_tree", "log", "snag" }));
        }

        [Test]
        public void Weakest_living_trees_stand_dead_outside_plantations()
        {
            ScatterPlanner p = WithBiome("forest");
            int n = p.CellsPerFace;
            int living = 0, ailing = 0, plantationWeak = 0;
            var healthByType = new Dictionary<ForestType, List<int>>();
            for (long k = 0; k < 6L * n * n; k++)
            {
                if (!p.TryGetItem(k, out ScatterItem it)) continue;
                Assert.That(it.Age, Is.InRange(0, 1000));
                Assert.That(it.Health, Is.InRange(0, 1000));
                ScatterKind kind = p.Kinds[it.KindIndex];
                if (kind.Shape != ScatterShape.Tree) continue;
                ForestType type = p.ForestTypeOfCell(k);
                if (kind.Id == "snag")
                {
                    Assert.That(it.Health, Is.EqualTo(0));
                    continue;
                }

                living++;
                if (it.Health <= ScatterPlanner.DeadHealth)
                {
                    Assert.That(type, Is.EqualTo(ForestType.Plantation), "only tended stands keep weak trees alive");
                    plantationWeak++;
                }

                if (it.Health < 600) ailing++;
                if (!healthByType.TryGetValue(type, out List<int> list)) healthByType[type] = list = new List<int>();
                list.Add(it.Health);
            }

            Assert.That(living, Is.GreaterThan(1000));
            Assert.That(ailing, Is.GreaterThan(0), "some living trees look unwell");
            static double Mean(List<int> xs) { double s = 0; foreach (int x in xs) s += x; return s / xs.Count; }
            Assert.That(Mean(healthByType[ForestType.Secondary]), Is.LessThan(Mean(healthByType[ForestType.Mixed]) - 40));
        }

        [Test]
        public void Forest_stands_decide_the_trees()
        {
            ScatterPlanner p = WithBiome("forest");
            int n = p.CellsPerFace;
            var perType = new Dictionary<ForestType, Dictionary<string, int>>();
            var plantationSizes = new List<float>();
            int sameAsNeighbour = 0, pairs = 0;
            for (long k = 0; k < 6L * n * n; k++)
            {
                ForestType type = p.ForestTypeOfCell(k);
                Assert.That(p.ForestTypeOfCell(k), Is.EqualTo(type));
                if (k % n < n - 1)
                {
                    pairs++;
                    if (p.ForestTypeOfCell(k + 1) == type) sameAsNeighbour++;
                }

                if (!p.TryGetItem(k, out ScatterItem it)) continue;
                ScatterKind kind = p.Kinds[it.KindIndex];
                if (kind.Shape != ScatterShape.Tree && kind.Shape != ScatterShape.Log) continue;
                if (!perType.TryGetValue(type, out Dictionary<string, int> census)) perType[type] = census = new Dictionary<string, int>();
                census[kind.Id] = census.TryGetValue(kind.Id, out int c) ? c + 1 : 1;
                float t = (it.SizeM - kind.MinSizeM) / (kind.MaxSizeM - kind.MinSizeM);
                if (type == ForestType.Plantation && kind.Shape == ScatterShape.Tree) plantationSizes.Add(t);
                if (type == ForestType.Secondary && (kind.Id == "broadleaf" || kind.Id == "conifer"))
                    Assert.That(t, Is.LessThanOrEqualTo(0.451f), "regrowth is young");
                // A tropical stand has no conifers (|y| < 0.3 is the tropical band; highland mixes them in only for 闊葉林).
                if (math.abs(it.Direction.y) < 0.25f && type != ForestType.Broadleaf && type != ForestType.Mixed &&
                    type != ForestType.Plantation && type != ForestType.Secondary)
                    Assert.Fail("tropical stands are never conifer forest");
            }

            Assert.That(sameAsNeighbour, Is.GreaterThan(pairs * 0.6), "cells group into stands");
            Assert.That(perType.Keys, Is.EquivalentTo(new[]
            {
                ForestType.Broadleaf, ForestType.Conifer, ForestType.Mixed, ForestType.Plantation, ForestType.Secondary,
            }));
            Assert.That(perType[ForestType.Conifer].ContainsKey("broadleaf"), Is.False);
            Assert.That(perType[ForestType.Mixed].Keys, Is.SupersetOf(new[] { "broadleaf", "conifer" }));
            // REQ: P3-25-S1 — plantations filter direct landform logs/snags too: zero deadwood or fallen logs.
            Assert.That(perType[ForestType.Plantation].ContainsKey("snag"), Is.False, "a plantation grows no deadwood");
            Assert.That(perType[ForestType.Plantation].ContainsKey("log"), Is.False, "a plantation has no fallen logs");
            Assert.That(perType[ForestType.Secondary].Keys, Is.SupersetOf(new[] { "snag", "log" }));
            foreach (float t in plantationSizes) Assert.That(t, Is.InRange(0.449f, 0.601f), "one age class");
            Assert.That(plantationSizes.Count, Is.GreaterThan(100));
        }

        [Test]
        public void Plantation_filters_landform_umbrella_and_log_and_log_block_radius_matches_collider()
        {
            // P3-25-S1: grassland directly lists umbrella trees outside TreeSlot; plantations must replace them.
            ScatterPlanner grass = WithBiome("grassland");
            int gn = grass.CellsPerFace;
            int plantationTrees = 0;
            for (long k = 0; k < 6L * gn * gn; k++)
            {
                if (grass.ForestTypeOfCell(k) != ForestType.Plantation) continue;
                if (!grass.TryGetItem(k, out ScatterItem it)) continue;
                ScatterKind kind = grass.Kinds[it.KindIndex];
                Assert.That(kind.Id, Is.Not.EqualTo("umbrella"), "plantation must not keep direct landform umbrella trees");
                Assert.That(kind.Id, Is.Not.EqualTo("snag"), "plantation must not have snags");
                Assert.That(kind.Shape, Is.Not.EqualTo(ScatterShape.Log), "plantation must not have fallen logs");
                if (kind.Shape == ScatterShape.Tree)
                {
                    float t = (it.SizeM - kind.MinSizeM) / (kind.MaxSizeM - kind.MinSizeM);
                    Assert.That(t, Is.InRange(0.449f, 0.601f), "plantation trees share one age class");
                    plantationTrees++;
                }
            }

            Assert.That(plantationTrees, Is.GreaterThan(50));

            // P3-25-S2: Log BlockRadiusM must match ScatterField's CapsuleCollider major-axis half-length (0.4 * SizeM).
            ScatterPlanner forest = WithBiome("forest");
            int fn = forest.CellsPerFace;
            int logsChecked = 0;
            for (long k = 0; k < 6L * fn * fn; k++)
            {
                if (!forest.TryGetItem(k, out ScatterItem it)) continue;
                if (it.Shape != ScatterShape.Log) continue;
                Assert.That(it.BlockRadiusM, Is.EqualTo(it.SizeM * 0.4f).Within(1e-5f));
                logsChecked++;
                if (logsChecked >= 20) break;
            }

            Assert.That(logsChecked, Is.GreaterThan(0));
        }

        [Test]
        public void Biome_tables_pick_only_their_layer_and_forest_types_follow_the_climate()
        {
            for (int b = 0; b < ScatterBiomes.BiomeIds.Count; b++)
            {
                Assert.That(ScatterBiomes.BiomeOf(ScatterBiomes.BiomeIds[b]), Is.EqualTo(b));
                Assert.That(ScatterBiomes.UnderstoryChance(b), Is.GreaterThan(0f).And.LessThanOrEqualTo(ScatterBiomes.MaxUnderstoryChance));
                bool slot = false;
                for (uint roll = 0; roll < 400; roll++)
                {
                    int canopy = ScatterBiomes.PickCanopy(b, roll * 2654435761u);
                    slot |= canopy == ScatterBiomes.TreeSlot;
                    if (canopy != ScatterBiomes.TreeSlot) Assert.That(canopy, Is.InRange(0, ScatterBiomes.CanopySpeciesCount - 1));
                    foreach (bool highland in new[] { false, true })
                    {
                        int under = ScatterBiomes.PickUnderstory(b, roll * 2654435761u, highland);
                        Assert.That(under, Is.InRange(ScatterBiomes.CanopySpeciesCount, ScatterBiomes.Species.Count - 1));
                        Assert.That(ScatterBiomes.Species[under].Habitat,
                            Is.Not.EqualTo(highland ? ScatterHabitat.Lowland : ScatterHabitat.Highland));
                    }
                }

                Assert.That(slot, Is.EqualTo(ScatterBiomes.HasTrees(b)), ScatterBiomes.BiomeIds[b]);
            }

            var seen = new HashSet<ForestType>();
            for (uint h = 0; h < 100; h++)
            {
                Assert.That(ScatterBiomes.ForestTypeFor(h, ForestClimate.Tropical), Is.Not.EqualTo(ForestType.Conifer));
                seen.Add(ScatterBiomes.ForestTypeFor(h, ForestClimate.Temperate));
                int tree = ScatterBiomes.PickTree(ForestType.Plantation, false, 0x100u, h, out float lo, out float hi);
                Assert.That(ScatterBiomes.Species[tree].Id, Is.EqualTo("broadleaf"), "one species per plantation stand");
                Assert.That(lo, Is.LessThan(hi));
                Assert.That(ScatterBiomes.DensityBoost((ForestType)(h % 5)), Is.InRange(1f, ScatterBiomes.MaxDensityBoost));
            }

            Assert.That(seen.Count, Is.EqualTo(5), "every forest type occurs in the temperate band");
            Assert.That(ScatterBiomes.BiomeOf("volcano"), Is.EqualTo(ScatterBiomes.BiomeOf("volcano_foothills")));
            Assert.That(ScatterBiomes.BiomeOf(null), Is.EqualTo(ScatterBiomes.BiomeOf("grassland")));
            Assert.That(ScatterBiomes.Species[ScatterBiomes.IndexOf("ore_gold")].SubstanceId, Is.EqualTo("metal"));
        }

        [Test]
        public void Items_respect_sea_clearance_and_kind_table()
        {
            ScatterPlanner p = Planner(isClear: d => d.x > 0f);
            int found = 0;
            for (long k = 0; k < 6L * p.CellsPerFace * p.CellsPerFace; k += 37)
            {
                if (!p.TryGetItem(k, out ScatterItem it)) continue;
                found++;
                Assert.That(it.Direction.x, Is.GreaterThan(0f));
                Assert.That(it.Direction.y, Is.GreaterThanOrEqualTo(-0.9f));
                ScatterKind kind = p.Kinds[it.KindIndex];
                Assert.That(it.Shape, Is.EqualTo(kind.Shape));
                Assert.That(it.SubstanceId, Is.EqualTo(kind.SubstanceId));
                Assert.That(it.SizeM, Is.InRange(kind.MinSizeM, kind.MaxSizeM));
                Assert.That(it.BlockRadiusM, Is.GreaterThan(0f).And.LessThanOrEqualTo(p.MaxBlockRadiusM));
                Assert.That(it.VolumeL, Is.GreaterThanOrEqualTo(1));
            }

            Assert.That(found, Is.GreaterThan(100));
        }

        [Test]
        public void Query_returns_items_within_radius_sorted_by_key()
        {
            ScatterPlanner p = Planner();
            float3 up = math.normalize(new float3(0.3f, 1f, -0.2f));
            var near = new List<ScatterItem>();
            p.Query(up * 5f, 40f, near);
            Assert.That(near.Count, Is.GreaterThan(0));
            for (int i = 0; i < near.Count; i++)
            {
                Assert.That(math.distance(up, near[i].Direction) * Planet.Radius, Is.LessThanOrEqualTo(40f));
                if (i > 0) Assert.That(near[i].CellKey, Is.GreaterThan(near[i - 1].CellKey));
            }

            // Exhaustive oracle: every item within 40 m is found.
            var cells = new HashSet<long>();
            p.CollectCells(up, 60f, cells);
            int expected = 0;
            foreach (long k in cells)
            {
                if (p.TryGetItem(k, out ScatterItem it) && math.distance(up, it.Direction) * Planet.Radius <= 40f) expected++;
            }

            Assert.That(near.Count, Is.EqualTo(expected));
        }

        [Test]
        public void Ice_planet_crystals_are_ice_and_unknown_types_fall_back()
        {
            int crystal = ScatterBiomes.IndexOf("crystal");
            Assert.That(ScatterBiomes.KindsFor("ice_crystal_planet")[crystal].SubstanceId, Is.EqualTo("ice"));
            Assert.That(ScatterBiomes.KindsFor("verdant_planet")[crystal].SubstanceId, Is.EqualTo("crystal"));
            Assert.That(ScatterBiomes.KindsFor("no_such_planet"), Is.SameAs(ScatterBiomes.KindsFor("verdant_planet")));
            Assert.That(ScatterBiomes.KindsFor(null), Is.SameAs(ScatterBiomes.KindsFor("verdant_planet")));
        }

        [Test]
        public void IsBlocked_matches_query_and_honors_destroyed_filter()
        {
            ScatterPlanner cold = Planner();
            ScatterPlanner warm = Planner();
            float3 sampleCenter = math.normalize(new float3(1, 1, 1));
            var items = new List<ScatterItem>();
            cold.Query(sampleCenter, 60f, items);
            Assert.That(items.Count, Is.GreaterThan(0));

            ScatterItem? blocking = null;
            ScatterItem? nonBlocking = null;
            foreach (ScatterItem it in items)
            {
                if (it.Blocks && blocking == null) blocking = it;
                if (!it.Blocks && nonBlocking == null) nonBlocking = it;
            }

            Assert.That(blocking.HasValue, Is.True, "expected at least one blocking item");
            ScatterItem blocker = blocking.Value;
            Assert.That(warm.IsBlocked(blocker.Direction, 0.25f), Is.True, "cold hit");
            Assert.That(warm.IsBlocked(blocker.Direction, 0.25f), Is.True, "warm hit");
            Assert.That(cold.IsBlocked(blocker.Direction, 0.25f, key => key == blocker.CellKey),
                Is.EqualTo(QueryBlocked(cold, blocker.Direction, 0.25f, key => key == blocker.CellKey)));

            // Destroy every item that overlaps blocker's position: IsBlocked must report false.
            var allNear = new List<ScatterItem>();
            cold.Query(blocker.Direction, 0.25f + cold.MaxBlockRadiusM, allNear);
            var destroyed = new HashSet<long>();
            foreach (ScatterItem it in allNear) destroyed.Add(it.CellKey);
            Assert.That(cold.IsBlocked(blocker.Direction, 0.25f, destroyed.Contains), Is.False);
            Assert.That(warm.IsBlocked(blocker.Direction, 0.25f, destroyed.Contains), Is.False);

            if (nonBlocking.HasValue)
            {
                float3 nb = nonBlocking.Value.Direction;
                Assert.That(cold.IsBlocked(nb, 0.05f), Is.EqualTo(QueryBlocked(cold, nb, 0.05f, null)));
            }

            float3[] probes =
            {
                math.normalize(new float3(1f, 1f, 0f)),
                math.normalize(new float3(1f, 1f, 1f)),
                math.normalize(new float3(0f, 1f, 0f)),
                math.normalize(new float3(-0.7f, 0.2f, 0.6f)),
            };
            foreach (float3 dir in probes)
            {
                for (int step = 0; step < 6; step++)
                {
                    float3 probe = math.normalize(dir + new float3(step * 0.013f, -step * 0.007f, step * 0.005f));
                    foreach (float clr in new[] { 0f, 0.35f, 1.5f })
                    {
                        bool expected = QueryBlocked(cold, probe, clr, null);
                        Assert.That(cold.IsBlocked(probe, clr), Is.EqualTo(expected), $"cold {probe} clr={clr}");
                        Assert.That(warm.IsBlocked(probe, clr), Is.EqualTo(expected), $"warm {probe} clr={clr}");
                    }
                }
            }

            Assert.Throws<ContractException>(() => cold.IsBlocked(float3.zero, 0.5f));
            Assert.Throws<ContractException>(() => cold.IsBlocked(new float3(float.NaN, 1f, 0f), 0.5f));
            Assert.Throws<ContractException>(() => cold.IsBlocked(new float3(0f, 1f, 0f), -0.1f));
            Assert.Throws<ContractException>(() => cold.IsBlocked(new float3(0f, 1f, 0f), float.PositiveInfinity));
        }

        private static bool QueryBlocked(ScatterPlanner p, float3 direction, float clearanceM, System.Func<long, bool> isDestroyed)
        {
            float3 up = math.normalize(direction);
            var near = new List<ScatterItem>();
            p.Query(up, clearanceM + p.MaxBlockRadiusM, near);
            foreach (ScatterItem it in near)
            {
                if (it.Blocks && math.distance(up, it.Direction) * Planet.Radius <= it.BlockRadiusM + clearanceM &&
                    (isDestroyed == null || !isDestroyed(it.CellKey)))
                {
                    return true;
                }
            }

            return false;
        }

        [Test]
        public void IsBlocked_matches_Query_across_faces_edges_and_corners()
        {
            var probes = new List<float3>();
            // All 8 tri-corners
            for (int sx = -1; sx <= 1; sx += 2)
            {
                for (int sy = -1; sy <= 1; sy += 2)
                {
                    for (int sz = -1; sz <= 1; sz += 2)
                    {
                        probes.Add(math.normalize(new float3(sx, sy, sz)));
                    }
                }
            }

            // Cube-face edges and mid-edges
            float[] edgeCoords = { -1f, -0.5f, 0f, 0.5f, 1f };
            foreach (float a in edgeCoords)
            {
                probes.Add(math.normalize(new float3(1f, a, 0f)));
                probes.Add(math.normalize(new float3(-1f, a, 0f)));
                probes.Add(math.normalize(new float3(a, 1f, 0f)));
                probes.Add(math.normalize(new float3(a, -1f, 0f)));
                probes.Add(math.normalize(new float3(a, 0f, 1f)));
                probes.Add(math.normalize(new float3(a, 0f, -1f)));
            }

            // Deterministic unit vectors across the sphere
            var rng = new Cosmimera.Core.Random.Pcg32(98765UL, 1UL);
            for (int i = 0; i < 160; i++)
            {
                float z = rng.NextFloat() * 2f - 1f;
                float phi = rng.NextFloat() * 2f * math.PI;
                float rxy = math.sqrt(math.max(0f, 1f - z * z));
                probes.Add(math.normalize(new float3(rxy * math.cos(phi), z, rxy * math.sin(phi))));
            }

            float[] clearances = { 0.2f, 0.6f, 1.5f, 3.0f };
            var buf = new List<ScatterItem>();
            foreach (ScatterPlanner p in new[]
            {
                Planner("verdant_planet"),
                new ScatterPlanner(Planet, 54321UL, "desert_planet", Hills, d => d.y < -0.9f, null),
            })
            {
                for (int i = 0; i < probes.Count; i++)
                {
                    float3 dir = probes[i];
                    foreach (float c in clearances)
                    {
                        bool expected = false;
                        buf.Clear();
                        p.Query(dir, c + p.MaxBlockRadiusM, buf);
                        for (int b = 0; b < buf.Count; b++)
                        {
                            ScatterItem it = buf[b];
                            if (!it.Blocks) continue;
                            float r = (it.BlockRadiusM + c) / Planet.Radius;
                            if (math.distancesq(dir, it.Direction) <= r * r)
                            {
                                expected = true;
                                break;
                            }
                        }

                        Assert.That(p.IsBlocked(dir, c), Is.EqualTo(expected), $"probe[{i}]={dir} clr={c}");
                    }
                }
            }
        }

        [Test]
        public void AnyInRadius_matches_Query_across_faces_edges_and_corners()
        {
            ScatterPlanner p = Planner();
            var buf = new List<ScatterItem>();
            float3[] probes =
            {
                new float3(1f, 0f, 0f),
                math.normalize(new float3(1f, 1f, 0f)),
                math.normalize(new float3(1f, 1f, 1f)),
                math.normalize(new float3(-0.3f, 0.7f, -0.6f)),
            };
            float[] radii = { 0f, 2f, 12f, 30f };
            foreach (float3 dir in probes)
            {
                foreach (float r in radii)
                {
                    buf.Clear();
                    p.Query(dir, r, buf);
                    bool anyTree = buf.Exists(it => it.Shape == ScatterShape.Tree);
                    bool anyGrass = buf.Exists(it => it.Shape == ScatterShape.TallGrass);
                    Assert.That(p.AnyInRadius(dir, r, it => it.Shape == ScatterShape.Tree), Is.EqualTo(anyTree), $"tree {dir} r={r}");
                    Assert.That(p.AnyInRadius(dir, r, it => it.Shape == ScatterShape.TallGrass), Is.EqualTo(anyGrass), $"grass {dir} r={r}");
                }
            }
        }

        [Test]
        public void Contract_violations_throw()
        {
            Assert.Throws<ContractException>(() => new ScatterPlanner(default, 1, null, Hills, null, null));
            Assert.Throws<ContractException>(() => new ScatterPlanner(Planet, 1, null, null, null, null));
            ScatterPlanner p = Planner();
            Assert.Throws<ContractException>(() => p.TryGetItem(-1, out _));
            Assert.Throws<ContractException>(() => p.TryGetItem(p.KeyCount, out _));
            Assert.Throws<ContractException>(() => p.CollectCells(new float3(0, 1, 0), 1f, null));
            Assert.Throws<ContractException>(() => p.CollectCells(new float3(0, 1, 0), -1f, new HashSet<long>()));
            Assert.Throws<ContractException>(() => p.Query(float3.zero, 1f, new List<ScatterItem>()));
            Assert.Throws<ContractException>(() => p.Query(new float3(0, 1, 0), 1f, null));
            Assert.Throws<ContractException>(() => p.AnyInRadius(float3.zero, 1f, _ => true));
            Assert.Throws<ContractException>(() => p.AnyInRadius(new float3(0, 1, 0), -1f, _ => true));
            Assert.Throws<ContractException>(() => p.AnyInRadius(new float3(0, 1, 0), float.NaN, _ => true));
            Assert.Throws<ContractException>(() => p.AnyInRadius(new float3(0, 1, 0), 1f, null));
            Assert.Throws<ContractException>(() => new ScatterKind(ScatterShape.Rock, 2f, 1f, 1, "stone"));
            Assert.Throws<ContractException>(() => new ScatterKind(ScatterShape.Rock, 1f, 2f, 0, "stone"));
            Assert.Throws<ContractException>(() => new ScatterKind(ScatterShape.Rock, 1f, 2f, 1, ""));
            Assert.Throws<ContractException>(() => new ScatterKind("", ScatterShape.Rock, 1f, 2f, "stone"));
            Assert.Throws<ContractException>(() => new ScatterPlanner(Planet, 1, null, Hills, null, null, _ => 0.5f, null));
            Assert.Throws<ContractException>(() => p.ForestTypeOfCell(6L * p.CellsPerFace * p.CellsPerFace));
            Assert.Throws<ContractException>(() => ScatterBiomes.IndexOf("no_such_species"));
            Assert.Throws<ContractException>(() => ScatterBiomes.PickCanopy(-1, 0u));
            Assert.Throws<ContractException>(() => ScatterBiomes.PickUnderstory(ScatterBiomes.BiomeIds.Count, 0u, false));
            Assert.Throws<ContractException>(() => ScatterBiomes.HasTrees(-1));
            Assert.Throws<ContractException>(() => ScatterBiomes.UnderstoryChance(-1));
            var badBiome = new ScatterPlanner(Planet, 1, null, Hills, null, null, _ => 1f, (d, roll) => 999);
            Assert.Throws<ContractException>(() =>
            {
                for (long k = 0; k < 50; k++) badBiome.TryGetItem(k, out _);
            });
        }
    }
}
