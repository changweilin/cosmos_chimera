using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.Core.Contracts;
using Cosmimera.WorldGen;
using NUnit.Framework;
using UnityEngine;

namespace Cosmimera.Bootstrap.Tests
{
    // REQ: docs/design/everyday-objects.md — everyday objects are sampled from the settlement style axes plus a function
    // slot and an occasional anachronism, identically on every client.
    public sealed class ObjectLooksTests
    {
        private const string SnapshotPath = "_Project/Bootstrap/Tests/Snapshots/object-looks-v3.txt";
        private const int Seeds = 400;

        private static ArchMix Mixed() =>
            new ArchMix(ArchRegion.Storm, ArchEra.Industrial, 0.5f, 0.6f, 0.4f).WithTertiary(ArchRegion.Twilight, ArchEra.Future, 0.3f);

        private static IEnumerable<TestCaseData> EveryFunction()
        {
            foreach (ObjectFunction fn in Enum.GetValues(typeof(ObjectFunction))) yield return new TestCaseData(fn).SetName($"Fn_{fn}");
        }

        [Test]
        public void Catalogue_rows_follow_enum_order_and_are_about_a_hundred()
        {
            Array values = Enum.GetValues(typeof(ObjectFunction));
            Assert.That(ObjectCatalog.Count, Is.EqualTo(values.Length));
            Assert.That(ObjectCatalog.Count, Is.InRange(95, 120));
            foreach (ObjectFunction fn in values)
            {
                ObjectEntry e = ObjectCatalog.Get(fn);
                Assert.That(e.Function, Is.EqualTo(fn));
                Assert.That(e.Uses, Is.Not.EqualTo(ObjectUse.None), fn.ToString());
            }
        }

        [Test]
        public void Every_role_has_at_least_two_carried_props()
        {
            foreach (NpcRole role in Enum.GetValues(typeof(NpcRole)))
            {
                IReadOnlyList<ObjectFunction> list = ObjectCatalog.CarriedBy(role);
                Assert.That(list.Count, Is.GreaterThanOrEqualTo(2), role.ToString());
                foreach (ObjectFunction fn in list) Assert.That(ObjectCatalog.Get(fn).Uses & ObjectUse.Carried, Is.EqualTo(ObjectUse.Carried));
            }
        }

        [Test]
        public void Every_site_is_stocked_with_placeable_objects()
        {
            foreach (ObjectSite site in Enum.GetValues(typeof(ObjectSite)))
            {
                IReadOnlyList<ObjectFunction> list = ObjectCatalog.StockFor(site);
                Assert.That(list.Count, Is.GreaterThanOrEqualTo(3), site.ToString());
                ObjectUse need = site == ObjectSite.Dungeon ? ObjectUse.Dungeon : ObjectUse.Scene;
                foreach (ObjectFunction fn in list) Assert.That(ObjectCatalog.Get(fn).Uses & need, Is.EqualTo(need), $"{site}/{fn}");
            }
        }

        [Test]
        public void Catalogue_lookups_reject_undefined_values()
        {
            Assert.Throws<ContractException>(() => ObjectCatalog.Get((ObjectFunction)999));
            Assert.Throws<ContractException>(() => ObjectCatalog.SlotCount((ObjectFamily)99));
            Assert.Throws<ContractException>(() => ObjectCatalog.CarriedBy((NpcRole)99));
            Assert.Throws<ContractException>(() => ObjectCatalog.StockFor((ObjectSite)99));
            Assert.Throws<ContractException>(() => ObjectLooks.TechRank((ArchEra)99));
            Assert.Throws<ContractException>(() =>
                ObjectLooks.Sample(ObjectFunction.Hoe, (ArchRegion)99, ArchEra.Agrarian, ArchMix.Pure(ArchRegion.Verdant, ArchEra.Agrarian), 1));
        }

        [TestCaseSource(nameof(EveryFunction))]
        public void Same_inputs_sample_the_same_look(ObjectFunction fn)
        {
            ArchMix mix = Mixed();
            for (ulong seed = 1; seed <= 20; seed++)
            {
                string a = Line(ObjectLooks.Sample(fn, ArchRegion.Verdant, ArchEra.Agrarian, mix, seed));
                string b = Line(ObjectLooks.Sample(fn, ArchRegion.Verdant, ArchEra.Agrarian, mix, seed));
                Assert.That(b, Is.EqualTo(a));
            }
        }

        [TestCaseSource(nameof(EveryFunction))]
        public void Ranges_and_anachronism_rules_hold_over_many_seeds(ObjectFunction fn)
        {
            ArchMix mix = Mixed();
            int slots = ObjectCatalog.SlotCount(ObjectCatalog.Get(fn).Family);
            for (ulong seed = 0; seed < Seeds; seed++)
            {
                ObjectLookSpec s = ObjectLooks.Sample(fn, ArchRegion.Verdant, ArchEra.Agrarian, mix, seed);
                Assert.That(s.PartVariants.Count, Is.EqualTo(slots));
                foreach (int v in s.PartVariants) Assert.That(v, Is.InRange(0, ObjectLooks.VariantsPerSlot - 1));
                Assert.That(s.Size, Is.InRange(0.75f, 1.25f));
                Assert.That(s.Proportion, Is.InRange(0.65f, 1.35f));
                Assert.That(s.Roundness, Is.InRange(0f, 1f));
                Assert.That(s.Ornament, Is.InRange(0f, 1f));
                Assert.That(s.HueShift, Is.InRange(-0.105f, 0.105f));
                Assert.That(s.ValueShift, Is.InRange(-0.21f, 0.21f));
                Assert.That(s.Age, Is.InRange(0f, 1f));
                Assert.That(s.Damage, Is.InRange(0f, 1f));
                Assert.That(s.Glow, Is.InRange(0f, 1f));
                switch (s.Anachronism)
                {
                    case Anachronism.None:
                    case Anachronism.Import:
                        Assert.That(s.FormEra, Is.EqualTo(s.Parts.Era));
                        break;
                    case Anachronism.Relic:
                        Assert.That(s.Parts.Era, Is.EqualTo(ArchEra.Ancient));
                        Assert.That(s.FormEra, Is.EqualTo(ArchEra.Ancient));
                        break;
                    case Anachronism.Retrofit:
                        Assert.That(ObjectLooks.TechRank(s.FormEra), Is.GreaterThan(ObjectLooks.TechRank(s.Parts.Era)));
                        break;
                }
            }
        }

        [Test]
        public void About_one_in_ten_objects_is_anachronistic_and_every_kind_occurs()
        {
            ArchMix mix = ArchMix.Pure(ArchRegion.Lava, ArchEra.Agrarian);
            var counts = new int[4];
            const int n = 5000;
            for (ulong seed = 0; seed < n; seed++)
                counts[(int)ObjectLooks.Sample(ObjectFunction.GameConsole, ArchRegion.Lava, ArchEra.Agrarian, mix, seed).Anachronism]++;
            float share = (n - counts[0]) / (float)n;
            Assert.That(share, Is.InRange(0.07f, 0.13f));
            for (int k = 1; k < 4; k++) Assert.That(counts[k], Is.GreaterThan(0), ((Anachronism)k).ToString());
        }

        [Test]
        public void Ancient_sources_never_roll_an_anachronism()
        {
            ArchMix mix = ArchMix.Pure(ArchRegion.Crystal, ArchEra.Ancient);
            for (ulong seed = 0; seed < Seeds; seed++)
            {
                ObjectLookSpec s = ObjectLooks.Sample(ObjectFunction.Terminal, ArchRegion.Crystal, ArchEra.Ancient, mix, seed);
                Assert.That(s.Anachronism, Is.EqualTo(Anachronism.None));
                Assert.That(s.FormEra, Is.EqualTo(ArchEra.Ancient));
            }
        }

        [Test]
        public void Top_tier_looks_cannot_retrofit()
        {
            ArchMix mix = ArchMix.Pure(ArchRegion.Storm, ArchEra.Future);
            for (ulong seed = 0; seed < 3000; seed++)
                Assert.That(ObjectLooks.Sample(ObjectFunction.Radio, ArchRegion.Storm, ArchEra.Future, mix, seed).Anachronism,
                    Is.Not.EqualTo(Anachronism.Retrofit));
        }

        [Test]
        public void Pure_new_source_stays_new_unless_relic_or_import()
        {
            // Not ArchMix.Pure: that carries the era's default wear.
            var mix = new ArchMix(ArchRegion.Ice, ArchEra.Mercantile, 0f, 0f, 0f);
            for (ulong seed = 0; seed < Seeds; seed++)
            {
                ObjectLookSpec s = ObjectLooks.Sample(ObjectFunction.Book, ArchRegion.Ice, ArchEra.Mercantile, mix, seed);
                if (s.Anachronism == Anachronism.None || s.Anachronism == Anachronism.Retrofit)
                {
                    Assert.That(s.Age, Is.Zero);
                    Assert.That(s.Damage, Is.Zero);
                    Assert.That(s.Palette, Is.EqualTo(new GearStyle(ArchRegion.Ice, ArchEra.Mercantile)));
                }
            }
        }

        [Test]
        public void Low_tech_non_light_objects_do_not_glow_but_lights_do()
        {
            ArchMix mix = ArchMix.Pure(ArchRegion.Verdant, ArchEra.Primal);
            for (ulong seed = 0; seed < Seeds; seed++)
            {
                ObjectLookSpec barrel = ObjectLooks.Sample(ObjectFunction.Barrel, ArchRegion.Verdant, ArchEra.Ancient, ArchMix.Pure(ArchRegion.Verdant, ArchEra.Ancient), seed);
                Assert.That(barrel.Glow, Is.Zero);
                ObjectLookSpec hoe = ObjectLooks.Sample(ObjectFunction.Hoe, ArchRegion.Verdant, ArchEra.Primal, mix, seed);
                Assert.That(hoe.Glow, Is.Zero);
                ObjectLookSpec torch = ObjectLooks.Sample(ObjectFunction.Torch, ArchRegion.Verdant, ArchEra.Primal, mix, seed);
                Assert.That(torch.Glow, Is.GreaterThan(0f));
            }
        }

        // REQ: everyday-objects.md 發光 (Q-A28) — a Future or Ancient machine, vehicle or desk is not lit just for its era.
        [Test]
        public void Only_lights_fires_and_screens_glow_even_in_future_and_ancient_forms()
        {
            foreach (ArchEra era in new[] { ArchEra.Future, ArchEra.Ancient })
            {
                ArchMix pure = ArchMix.Pure(ArchRegion.Crystal, era);
                for (ulong seed = 0; seed < Seeds; seed++)
                {
                    Assert.That(ObjectLooks.Sample(ObjectFunction.Generator, ArchRegion.Crystal, era, pure, seed).Glow, Is.Zero, era + " machine");
                    Assert.That(ObjectLooks.Sample(ObjectFunction.Airship, ArchRegion.Crystal, era, pure, seed).Glow, Is.Zero, era + " vehicle");
                    Assert.That(ObjectLooks.Sample(ObjectFunction.GameConsole, ArchRegion.Crystal, era, pure, seed).Glow, Is.GreaterThan(0f), era + " screen");
                    Assert.That(ObjectLooks.Sample(ObjectFunction.Stove, ArchRegion.Crystal, era, pure, seed).Glow, Is.GreaterThan(0f), era + " hearth");
                }
            }
        }

        [Test]
        public void Hearth_fires_glow_in_every_era()
        {
            ArchMix mix = ArchMix.Pure(ArchRegion.Verdant, ArchEra.Primal);
            for (ulong seed = 0; seed < Seeds; seed++)
            {
                foreach (ObjectFunction fn in new[] { ObjectFunction.Forge, ObjectFunction.Kiln, ObjectFunction.Still, ObjectFunction.Stove })
                {
                    ObjectLookSpec s = ObjectLooks.Sample(fn, ArchRegion.Verdant, ArchEra.Primal, mix, seed);
                    Assert.That(s.Glow, Is.GreaterThan(0f), fn.ToString());
                }

                ObjectLookSpec pot = ObjectLooks.Sample(ObjectFunction.Pot, ArchRegion.Verdant, ArchEra.Primal, mix, seed);
                Assert.That(pot.Glow, Is.Zero);
            }
        }

        [Test]
        public void Different_seeds_vary_the_look()
        {
            ArchMix mix = Mixed();
            var lines = new HashSet<string>();
            for (ulong seed = 0; seed < 50; seed++) lines.Add(Line(ObjectLooks.Sample(ObjectFunction.Lantern, ArchRegion.Twilight, ArchEra.Steampunk, mix, seed)));
            Assert.That(lines.Count, Is.EqualTo(50));
        }

        [Test]
        public void Snapshot_matches_generator_version()
        {
            Assert.That(ObjectLooks.GeneratorVersion, Is.EqualTo(3), "bump the snapshot file name with GeneratorVersion");
            ArchMix mix = Mixed();
            var actual = new List<string>();
            foreach (ObjectFunction fn in Enum.GetValues(typeof(ObjectFunction)))
            {
                for (ulong seed = 1; seed <= 3; seed++)
                    actual.Add(Line(ObjectLooks.Sample(fn, ArchRegion.Crystal, ArchEra.Mercantile, mix, seed * 7919)));
            }

            string path = Path.Combine(Application.dataPath, SnapshotPath);
            if (!File.Exists(path))
            {
                string dump = Path.Combine(Application.dataPath, "../Logs/object-looks-v3.actual.txt");
                File.WriteAllLines(dump, actual);
                Assert.Fail($"snapshot missing; actual written to {dump}");
            }

            Assert.That(actual, Is.EqualTo(File.ReadAllLines(path)));
        }

        // Quantised so the snapshot pins the sampling order without depending on float formatting.
        private static string Line(ObjectLookSpec s)
        {
            static string Q(float v) => Mathf.RoundToInt(v * 1000f).ToString(CultureInfo.InvariantCulture);
            static string I(int v) => v.ToString(CultureInfo.InvariantCulture);
            return string.Join(",", new[]
            {
                I((int)s.Function), I((int)s.FormEra), I((int)s.Anachronism),
                I((int)s.Palette.Region), I((int)s.Palette.Era), I((int)s.Motif.Region), I((int)s.Motif.Era),
                I((int)s.Parts.Region), I((int)s.Parts.Era), string.Join("", s.PartVariants),
                Q(s.Size), Q(s.Proportion), Q(s.Roundness), Q(s.Ornament), Q(s.HueShift), Q(s.ValueShift),
                Q(s.Age), Q(s.Damage), Q(s.Glow),
            });
        }
    }
}
