using System;
using System.Collections.Generic;
using System.Diagnostics;
using Cosmimera.Combat;
using Cosmimera.Core.Contracts;
using Cosmimera.Crafting;
using Cosmimera.Creatures;
using Cosmimera.GameData;
using NUnit.Framework;

namespace Cosmimera.Save.Tests
{
    public sealed class PlayerAutoLoadoutTests
    {
        private sealed class FakeRelations : IRelationGraph
        {
            private readonly HashSet<(string, string)> _edges = new HashSet<(string, string)>();

            public void Connect(string a, string b)
            {
                _edges.Add((a, b));
                _edges.Add((b, a));
            }

            public bool AreRelated(string a, string b) => _edges.Contains((a, b));
        }

        private sealed class FakeSpecies : ISpeciesLookup
        {
            private readonly Dictionary<string, SpeciesInfo> _map = new Dictionary<string, SpeciesInfo>(StringComparer.Ordinal);

            public void Add(string id, CreatureStage stage, FieldUtility utility = FieldUtility.None)
            {
                _map[id] = new SpeciesInfo(id, "m_" + id, "t_" + id, stage, utility);
            }

            public void Add(string id, CreatureStage stage, int[] resist, int[] mastery, FieldUtility utility = FieldUtility.None)
            {
                _map[id] = new SpeciesInfo(id, "m_" + id, "t_" + id, stage, utility, resist, mastery);
            }

            public bool TryGet(string speciesId, out SpeciesInfo info) => _map.TryGetValue(speciesId, out info);
        }

        private static CraftCatalog TestCatalog()
        {
            const string itemsJson = "[" +
                "{\"id\":\"sword_a\",\"category\":\"equipment\",\"sources\":[],\"utility\":\"none\",\"quantity\":1,\"season\":\"all\"," +
                "\"equipment\":{\"kind\":\"one_handed\",\"target\":\"both\",\"player\":{\"max_hp_percent\":0,\"move_speed_percent\":0,\"roll_cooldown_percent\":0},\"creature_effects\":[{\"type\":\"crit_rate_mod\",\"params\":{\"delta\":5}}]," +
                "\"weapon\":{\"element\":\"metal\",\"element_mastery\":15,\"power_permille\":1000,\"speed_permille\":1000,\"weapon_type\":\"sword_1h\"}}}," +
                "{\"id\":\"axe_a\",\"category\":\"equipment\",\"sources\":[],\"utility\":\"none\",\"quantity\":1,\"season\":\"all\"," +
                "\"equipment\":{\"kind\":\"one_handed\",\"target\":\"both\",\"player\":{\"max_hp_percent\":0,\"move_speed_percent\":0,\"roll_cooldown_percent\":0},\"creature_effects\":[]," +
                "\"weapon\":{\"element\":\"fire\",\"element_mastery\":15,\"power_permille\":1130,\"speed_permille\":900,\"weapon_type\":\"axe_1h\"}}}," +
                "{\"id\":\"greatsword_a\",\"category\":\"equipment\",\"sources\":[],\"utility\":\"none\",\"quantity\":1,\"season\":\"all\"," +
                "\"equipment\":{\"kind\":\"two_handed\",\"target\":\"both\",\"player\":{\"max_hp_percent\":0,\"move_speed_percent\":0,\"roll_cooldown_percent\":0},\"creature_effects\":[{\"type\":\"crit_damage_mod\",\"params\":{\"delta\":20}}]," +
                "\"weapon\":{\"element\":\"metal\",\"element_mastery\":30,\"power_permille\":1200,\"speed_permille\":850,\"weapon_type\":\"greatsword\"}}}," +
                "{\"id\":\"shield_a\",\"category\":\"equipment\",\"sources\":[],\"utility\":\"none\",\"quantity\":1,\"season\":\"all\"," +
                "\"equipment\":{\"kind\":\"shield\",\"target\":\"both\",\"shield_type\":\"spiked\",\"player\":{\"max_hp_percent\":5,\"move_speed_percent\":0,\"roll_cooldown_percent\":0},\"creature_effects\":[{\"type\":\"block_reduction_mod\",\"params\":{\"delta\":5}}]}}" + "," +
                "{\"id\":\"helm_a\",\"category\":\"equipment\",\"sources\":[],\"utility\":\"none\",\"quantity\":1,\"season\":\"all\"," +
                "\"equipment\":{\"kind\":\"head\",\"target\":\"both\",\"player\":{\"max_hp_percent\":2,\"move_speed_percent\":0,\"roll_cooldown_percent\":0},\"creature_effects\":[]}}," +
                "{\"id\":\"upper_a\",\"category\":\"equipment\",\"sources\":[],\"utility\":\"none\",\"quantity\":1,\"season\":\"all\"," +
                "\"equipment\":{\"kind\":\"upper\",\"target\":\"both\",\"player\":{\"max_hp_percent\":4,\"move_speed_percent\":0,\"roll_cooldown_percent\":0},\"creature_effects\":[]}}," +
                "{\"id\":\"hands_a\",\"category\":\"equipment\",\"sources\":[],\"utility\":\"none\",\"quantity\":1,\"season\":\"all\"," +
                "\"equipment\":{\"kind\":\"hands\",\"target\":\"both\",\"player\":{\"max_hp_percent\":2,\"move_speed_percent\":0,\"roll_cooldown_percent\":0},\"creature_effects\":[]}}," +
                "{\"id\":\"lower_a\",\"category\":\"equipment\",\"sources\":[],\"utility\":\"none\",\"quantity\":1,\"season\":\"all\"," +
                "\"equipment\":{\"kind\":\"lower\",\"target\":\"both\",\"player\":{\"max_hp_percent\":2,\"move_speed_percent\":0,\"roll_cooldown_percent\":0},\"creature_effects\":[]}}," +
                "{\"id\":\"ring_a\",\"category\":\"equipment\",\"sources\":[],\"utility\":\"none\",\"quantity\":1,\"season\":\"all\"," +
                "\"equipment\":{\"kind\":\"accessory\",\"target\":\"both\",\"player\":{\"max_hp_percent\":0,\"move_speed_percent\":0,\"roll_cooldown_percent\":-5},\"creature_effects\":[{\"type\":\"cd_mod_percent\",\"params\":{\"delta\":-5,\"element\":\"any\"}}]}}" +
                "]";
            return new CraftCatalog(itemsJson, "[]");
        }

        private static Dictionary<string, int> CountAllItems(LobbySave save)
        {
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (CraftStack st in save.CraftStock.Snapshot())
            {
                counts.TryGetValue(st.Id, out int cur);
                counts[st.Id] = cur + st.Quantity;
            }
            foreach (EquippedItem eq in save.Equipment.Snapshot())
            {
                if (eq.Owner != 0) continue;
                counts.TryGetValue(eq.Item, out int cur);
                counts[eq.Item] = cur + 1;
            }
            return counts;
        }

        private static void Stock(LobbySave save, string id, int qty = 1) =>
            Assert.That(save.CraftStock.TryExchange(Array.Empty<CraftStack>(), new[] { new CraftStack(id, qty) }), Is.True);

        private static (LobbySave Save, FakeRelations Relations, FakeSpecies Species) BuildRichSave()
        {
            var save = new LobbySave();
            var relations = new FakeRelations();
            var species = new FakeSpecies();

            species.Add("main_adult", CreatureStage.Adult);
            species.Add("main_adol", CreatureStage.Adolescent);
            species.Add("sub_juv", CreatureStage.Juvenile);
            species.Add("sub_adol", CreatureStage.Adolescent);

            var affixW = new CreatureAffix(CreatureAffixCategory.Weapon, 2, null,
                new[] { new CreatureAffixEffect(EffectType.CritRateMod, false, default, 6) });
            var affixA = new CreatureAffix(CreatureAffixCategory.Armor, 3, null,
                new[] { new CreatureAffixEffect(EffectType.EvasionModPercent, false, default, 12) });

            for (int i = 0; i < 4; i++)
            {
                save.Add("main_adult", VesselKind.TalismanCard, 0, "n", Habit.Tolerant, null, null, i == 0 ? affixW : null);
            }
            for (int i = 0; i < 4; i++)
            {
                save.Add("main_adol", VesselKind.GlassBead, 0, "n", Habit.Tolerant, null, null, i == 0 ? affixA : null);
            }
            for (int i = 0; i < 4; i++)
            {
                save.Add("sub_juv", VesselKind.MagicCube, 0, "n", Habit.Tolerant, null, null, i == 0 ? affixW : null);
                save.Add("sub_adol", VesselKind.TalismanCard, 0);
            }

            relations.Connect("main_adult", "sub_juv");
            relations.Connect("main_adult", "sub_adol");
            relations.Connect("main_adol", "sub_juv");
            relations.Connect("main_adol", "sub_adol");

            Stock(save, "sword_a", 2);
            Stock(save, "axe_a", 1);
            Stock(save, "greatsword_a", 1);
            Stock(save, "shield_a", 1);
            Stock(save, "helm_a", 1);
            Stock(save, "upper_a", 1);
            Stock(save, "hands_a", 1);
            Stock(save, "lower_a", 1);
            Stock(save, "ring_a", 1);

            return (save, relations, species);
        }

        [Test]
        public void TryApply_conserves_items_enforces_rules_and_is_deterministic()
        {
            (LobbySave saveA, FakeRelations rel, FakeSpecies sp) = BuildRichSave();
            LobbySave saveB = saveA.Clone();
            CraftCatalog catalog = TestCatalog();
            Dictionary<string, int> beforeCounts = CountAllItems(saveA);

            PlayerAutoLoadoutResult resA = PlayerAutoLoadoutRules.TryApply(
                saveA, 12345UL, catalog, rel, sp, unlockedSubsPerMain: 3, PlayerAutoLoadoutOptions.Full);
            PlayerAutoLoadoutResult resB = PlayerAutoLoadoutRules.TryApply(
                saveB, 12345UL, catalog, rel, sp, unlockedSubsPerMain: 3, PlayerAutoLoadoutOptions.Full);

            Assert.That(resA.Applied, Is.True);
            Assert.That(resB.Applied, Is.True);
            Assert.That(saveA.ToJson(), Is.EqualTo(saveB.ToJson()));
            Assert.That(CountAllItems(saveA), Is.EqualTo(beforeCounts));

            // Verify PartnerLoadout rules pass on the resulting party/partners
            var partnerCheck = new PartnerLoadout(saveA.Party, 3);
            foreach (PartnerPair pair in saveA.Partners)
            {
                Assert.That(partnerCheck.TryAssign(saveA.Get(pair.MainInstanceId), saveA.Get(pair.SubInstanceId), rel, sp),
                    Is.EqualTo(PartnerResult.Ok));
            }

            // Verify EquipmentRules.Collect accepts resulting gear with valid hands
            EquipmentModifiers mods = EquipmentRules.Collect(
                0, saveA.Equipment.Snapshot(), catalog, EquipmentRules.PlayerGrips, new GripTuning(35, 25));
            Assert.That(mods.HandsValid, Is.True);
            Assert.That(resA.EquippedItems.Count, Is.GreaterThanOrEqualTo(6));
        }

        [Test]
        public void TryApply_produces_all_three_grips_across_seeds_and_respects_prefer_affixed()
        {
            (LobbySave baseSave, FakeRelations rel, FakeSpecies sp) = BuildRichSave();
            CraftCatalog catalog = TestCatalog();
            var grips = new HashSet<GripMode>();

            for (ulong s = 1; s <= 40; s++)
            {
                LobbySave copy = baseSave.Clone();
                PlayerAutoLoadoutResult res = PlayerAutoLoadoutRules.TryApply(
                    copy, s * 997UL, catalog, rel, sp, 2, PlayerAutoLoadoutOptions.EquipmentOnly);
                Assert.That(res.Applied, Is.True);
                if (res.ActiveGrip.HasValue) grips.Add(res.ActiveGrip.Value);
            }

            Assert.That(grips.Count, Is.EqualTo(3), "expected TwoHanded, DualWield, and OneHandShield across seeds");

            LobbySave affixedSave = baseSave.Clone();
            PlayerAutoLoadoutResult affixedRes = PlayerAutoLoadoutRules.TryApply(
                affixedSave, 888UL, catalog, rel, sp, 2, PlayerAutoLoadoutOptions.FullPreferAffixed);
            Assert.That(affixedRes.Applied, Is.True);
            Assert.That(affixedRes.MainAffixCount + affixedRes.PartnerAffixCount, Is.GreaterThanOrEqualTo(2));
        }

        [Test]
        public void Targeted_options_preserve_untouched_sections_and_handle_huge_stacks_quickly()
        {
            (LobbySave save, FakeRelations rel, FakeSpecies sp) = BuildRichSave();
            CraftCatalog catalog = TestCatalog();
            Assert.That(save.CraftStock.TryExchange(Array.Empty<CraftStack>(), new[] { new CraftStack("sword_a", 1_000_000) }), Is.True);

            var initialParty = new List<int>(save.Party);
            PlayerAutoLoadoutResult gearOnly = PlayerAutoLoadoutRules.TryApply(
                save, 55UL, catalog, rel, sp, 2, PlayerAutoLoadoutOptions.EquipmentOnly);
            Assert.That(gearOnly.Applied, Is.True);
            Assert.That(save.Party, Is.EqualTo(initialParty));

            var sw = Stopwatch.StartNew();
            PlayerAutoLoadoutResult partyOnly = PlayerAutoLoadoutRules.TryApply(
                save, 77UL, catalog, rel, sp, 2, PlayerAutoLoadoutOptions.PartyAndPartnersOnly);
            sw.Stop();

            Assert.That(partyOnly.Applied, Is.True);
            Assert.That(sw.ElapsedMilliseconds, Is.LessThan(500));
        }

        [Test]
        public void Empty_roster_and_preconditions_behave_safely()
        {
            var empty = new LobbySave();
            CraftCatalog catalog = TestCatalog();
            var rel = new FakeRelations();
            var sp = new FakeSpecies();

            PlayerAutoLoadoutResult noop = PlayerAutoLoadoutRules.TryApply(
                empty, 1UL, catalog, rel, sp, 0, PlayerAutoLoadoutOptions.Full);
            Assert.That(noop.Applied, Is.False);

            Assert.Throws<ContractException>(() => new PlayerAutoLoadoutOptions(true, true, true, false, 7));
            Assert.Throws<ContractException>(() => PlayerAutoLoadoutRules.TryApply(null, 1UL, catalog, rel, sp, 0, PlayerAutoLoadoutOptions.Full));
            Assert.Throws<ContractException>(() => PlayerAutoLoadoutRules.TryApply(empty, 1UL, null, rel, sp, 0, PlayerAutoLoadoutOptions.Full));
            Assert.Throws<ContractException>(() => PlayerAutoLoadoutRules.TryApply(empty, 1UL, catalog, null, sp, 0, PlayerAutoLoadoutOptions.Full));
            Assert.Throws<ContractException>(() => PlayerAutoLoadoutRules.TryApply(empty, 1UL, catalog, rel, null, 0, PlayerAutoLoadoutOptions.Full));
            Assert.Throws<ContractException>(() => PlayerAutoLoadoutRules.TryApply(empty, 1UL, catalog, rel, sp, 5, PlayerAutoLoadoutOptions.Full));
        }

        [Test]
        public void Wilderness_roll_stays_within_carried_subset_and_routes_0_hp_creatures_to_partners()
        {
            (LobbySave save, FakeRelations rel, FakeSpecies sp) = BuildRichSave();
            CraftCatalog catalog = TestCatalog();

            // Carried subset: 2 alive adult mains (#1, #2) + 2 fainted 0 HP subs (#9, #13) + 1 fainted main (#3).
            // All other owned creatures are in the Box and must never appear in party or partners.
            var carried = new HashSet<int> { 1, 2, 3, 9, 13 };
            var fainted = new HashSet<int> { 3, 9, 13 };

            PlayerAutoLoadoutResult res = PlayerAutoLoadoutRules.TryApply(
                save,
                777UL,
                catalog,
                rel,
                sp,
                unlockedSubsPerMain: 4,
                PlayerAutoLoadoutOptions.PartyAndPartnersOnly,
                carried,
                fainted);

            Assert.That(res.Applied, Is.True);
            foreach (int mainId in res.PartyIds)
            {
                Assert.That(carried.Contains(mainId), Is.True, "must only pick carried creatures");
                Assert.That(fainted.Contains(mainId), Is.False, "alive carried creatures must fill main slots before 0 HP ones");
            }
            Assert.That(res.PartyIds, Is.EquivalentTo(new[] { 1, 2 }));

            // Fainted carried creatures (#3, #9, #13) remain eligible as sub-partners!
            Assert.That(res.PartnerPairs.Count, Is.GreaterThanOrEqualTo(1));
            foreach (PartnerPair pair in res.PartnerPairs)
            {
                Assert.That(carried.Contains(pair.MainInstanceId), Is.True);
                Assert.That(carried.Contains(pair.SubInstanceId), Is.True);
            }
        }

        [Test]
        public void RandomizePartners_skips_related_subs_whose_mastery_reaches_twice_main_resist()
        {
            var save = new LobbySave();
            var rel = new FakeRelations();
            var sp = new FakeSpecies();
            CraftCatalog catalog = TestCatalog();

            var weakWater = new[] { 100, 100, 50, 100, 100, 100, 100, 100, 100, 100 }; // Water resist 50 -> 2x = 100
            var neutral = new[] { 100, 100, 100, 100, 100, 100, 100, 100, 100, 100 };
            var water100 = new[] { 0, 0, 100, 0, 0, 0, 0, 0, 0, 0 }; // 100 >= 50 * 2 -> invalid
            var water99 = new[] { 0, 0, 99, 0, 0, 0, 0, 0, 0, 0 };   // 99 < 50 * 2 -> valid
            var zeroMastery = new int[10];

            sp.Add("main_w", CreatureStage.Adult, weakWater, zeroMastery);
            sp.Add("sub_bad", CreatureStage.Juvenile, neutral, water100);
            sp.Add("sub_ok", CreatureStage.Juvenile, neutral, water99);
            rel.Connect("main_w", "sub_bad");
            rel.Connect("main_w", "sub_ok");

            save.Add("main_w", VesselKind.TalismanCard, 0); // #1
            save.Add("sub_bad", VesselKind.GlassBead, 0);  // #2
            save.Add("sub_ok", VesselKind.GlassBead, 0);   // #3
            save.SetParty(new[] { 1 });

            var options = new PlayerAutoLoadoutOptions(randomizeParty: false, randomizePartners: true, randomizeEquipment: false);
            for (ulong seed = 1; seed <= 10; seed++)
            {
                PlayerAutoLoadoutResult res = PlayerAutoLoadoutRules.TryApply(save, seed, catalog, rel, sp, 4, options);
                Assert.That(res.Applied, Is.True);
                Assert.That(res.PartnerPairs.Count, Is.EqualTo(1));
                Assert.That(res.PartnerPairs[0].SubInstanceId, Is.EqualTo(3));
            }
        }
    }
}
