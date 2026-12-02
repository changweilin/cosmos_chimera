using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Creatures;
using Cosmimera.GameData;
using NUnit.Framework;

namespace Cosmimera.Save.Tests
{
    public sealed class FieldCarriedRosterTests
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

            public void Add(string id, CreatureStage stage)
            {
                _map[id] = new SpeciesInfo(id, "m_" + id, "t_" + id, stage, FieldUtility.None);
            }

            public void Add(string id, CreatureStage stage, int[] resist, int[] mastery)
            {
                _map[id] = new SpeciesInfo(id, "m_" + id, "t_" + id, stage, FieldUtility.None, resist, mastery);
            }

            public bool TryGet(string speciesId, out SpeciesInfo info) => _map.TryGetValue(speciesId, out info);
        }

        private static (LobbySave Save, FakeRelations Relations, FakeSpecies Species) BuildSave(int totalOwned = 32)
        {
            var save = new LobbySave();
            var rel = new FakeRelations();
            var sp = new FakeSpecies();
            sp.Add("adult_a", CreatureStage.Adult);
            sp.Add("juv_b", CreatureStage.Juvenile);
            sp.Add("adult_unrelated", CreatureStage.Adult);
            rel.Connect("adult_a", "juv_b");

            for (int i = 0; i < 6; i++)
            {
                save.Add("adult_a", VesselKind.TalismanCard, 0);
            }

            for (int i = 6; i < totalOwned - 1; i++)
            {
                save.Add("juv_b", VesselKind.GlassBead, 0);
            }

            save.Add("adult_unrelated", VesselKind.MagicCube, 0);
            return (save, rel, sp);
        }

        [Test]
        public void CapacityFor_scales_with_unlocked_partner_slots_up_to_6x5()
        {
            Assert.That(FieldCarriedRoster.CapacityFor(0), Is.EqualTo(6));
            Assert.That(FieldCarriedRoster.CapacityFor(1), Is.EqualTo(12));
            Assert.That(FieldCarriedRoster.CapacityFor(2), Is.EqualTo(18));
            Assert.That(FieldCarriedRoster.CapacityFor(3), Is.EqualTo(24));
            Assert.That(FieldCarriedRoster.CapacityFor(4), Is.EqualTo(30));

            Assert.Throws<ContractException>(() => FieldCarriedRoster.CapacityFor(-1));
            Assert.Throws<ContractException>(() => FieldCarriedRoster.CapacityFor(5));
        }

        [Test]
        public void FromLoadout_collects_up_to_30_carried_creatures_and_rejects_box_presets()
        {
            (LobbySave save, _, _) = BuildSave(34);
            // Party has 1..6 (6 mains), assign 4 subs per main = 24 subs -> 30 total carried; 31..34 stay in Box.
            save.SetParty(new[] { 1, 2, 3, 4, 5, 6 });
            var pairs = new List<PartnerPair>();
            int nextSub = 7;
            for (int m = 1; m <= 6; m++)
            {
                for (int s = 0; s < 4; s++)
                {
                    pairs.Add(new PartnerPair(m, nextSub++));
                }
            }
            save.SetPartners(pairs);

            FieldCarriedRoster roster = FieldCarriedRoster.FromLoadout(save, unlockedSubsPerMain: 4);
            Assert.That(roster.Capacity, Is.EqualTo(30));
            Assert.That(roster.Count, Is.EqualTo(30));
            Assert.That(roster.TryInclude(31), Is.False);
            Assert.That(roster.Contains(31), Is.False);

            Assert.That(roster.IsLoadoutWithinCarried(new[] { 1, 2 }, new[] { new PartnerPair(1, 7) }), Is.True);
            Assert.That(roster.IsLoadoutWithinCarried(new[] { 1, 31 }, Array.Empty<PartnerPair>()), Is.False);
            Assert.That(roster.IsLoadoutWithinCarried(new[] { 1 }, new[] { new PartnerPair(1, 31) }), Is.False);

            // Save preset containing #31 (in Box), then restore carried party and confirm preset check rejects it.
            save.SetPartners(Array.Empty<PartnerPair>());
            save.SetParty(new[] { 1, 31 });
            save.SavePreset(0, "WithBox");
            Assert.That(roster.IsPresetWithinCarried(save.GetPreset(0)), Is.False);

            save.SetParty(new[] { 1, 2 });
            save.SavePreset(1, "CarriedOnly");
            Assert.That(roster.IsPresetWithinCarried(save.GetPreset(1)), Is.True);
        }

        [Test]
        public void TryDemoteMainToPartner_allows_0_hp_main_to_become_partner_outside_combat()
        {
            (LobbySave save, FakeRelations rel, FakeSpecies sp) = BuildSave(12);
            // Main #1 (adult_a, alive), Main #2 (juv_b -> let's use #7 juv_b as main #2 at 0 HP), plus sub #8 on #7.
            save.SetParty(new[] { 1, 7 });
            save.SetPartners(new[] { new PartnerPair(7, 8) });
            var carried = new[] { 1, 7, 8 };
            var fainted = new[] { 7 }; // #7 has 0 HP

            FieldLoadoutOpResult res = FieldLoadoutRules.TryDemoteMainToPartner(
                save,
                mainToDemoteId: 7,
                targetMainId: 1,
                rel,
                sp,
                unlockedSubsPerMain: 4,
                inCombat: false,
                carriedIds: carried,
                faintedIds: fainted);

            Assert.That(res, Is.EqualTo(FieldLoadoutOpResult.Ok));
            Assert.That(save.Party, Is.EqualTo(new[] { 1 }));
            Assert.That(save.Partners.Count, Is.EqualTo(1));
            Assert.That(save.Partners[0].MainInstanceId, Is.EqualTo(1));
            Assert.That(save.Partners[0].SubInstanceId, Is.EqualTo(7));
        }

        [Test]
        public void Guards_prevent_combat_edits_box_access_and_wiping_4_slot_battle_pool()
        {
            (LobbySave save, FakeRelations rel, FakeSpecies sp) = BuildSave(34);
            // Party: #1 (alive, battle slot 1), #2 (0 HP, slot 2), #3 (0 HP, slot 3), #4 (0 HP, slot 4), #5 (alive, bench slot 5).
            save.SetParty(new[] { 1, 2, 3, 4, 5 });
            var carried = new[] { 1, 2, 3, 4, 5, 7, 34 };
            var fainted = new[] { 2, 3, 4 };

            // Cannot edit during combat
            Assert.That(FieldLoadoutRules.TryReorderParty(save, 0, 4, inCombat: true, fainted),
                Is.EqualTo(FieldLoadoutOpResult.InCombat));

            // Swapping #1 (alive) with #2 (fainted) keeps alive #1 in slot #2 (still in #1..#4) -> Ok
            Assert.That(FieldLoadoutRules.TryReorderParty(save, 0, 1, inCombat: false, fainted),
                Is.EqualTo(FieldLoadoutOpResult.Ok));

            // Swapping alive #1 (now at index 1) with fainted? No, #5 at index 4 is alive; make #5 fainted too:
            var faintedWithBench = new[] { 2, 3, 4, 5 };
            // Moving only alive main #1 (index 1) out to bench index 4 would leave slots #1..#4 all fainted -> refused!
            Assert.That(FieldLoadoutRules.TryReorderParty(save, 1, 4, inCombat: false, faintedWithBench),
                Is.EqualTo(FieldLoadoutOpResult.NoAliveBattleMain));

            // Removing only alive main #1 would leave #2,#3,#4,#5 (all fainted) in battle pool -> refused!
            Assert.That(FieldLoadoutRules.TryRemoveFromParty(save, 1, inCombat: false, faintedWithBench),
                Is.EqualTo(FieldLoadoutOpResult.NoAliveBattleMain));

            // Demoting only alive main #1 would also wipe battle pool -> refused!
            Assert.That(FieldLoadoutRules.TryDemoteMainToPartner(save, 1, 2, rel, sp, 4, false, carried, faintedWithBench),
                Is.EqualTo(FieldLoadoutOpResult.NoAliveBattleMain));

            // Wilderness refuses box creature #30 not in carriedIds
            Assert.That(FieldLoadoutRules.TryPromoteCarriedToParty(save, 30, inCombat: false, carried),
                Is.EqualTo(FieldLoadoutOpResult.NotCarried));

            // Promoting carried reserve #7 succeeds, and equipping #7 (0 HP) as sub of #1 works
            Assert.That(FieldLoadoutRules.TryPromoteCarriedToParty(save, 7, inCombat: false, carried),
                Is.EqualTo(FieldLoadoutOpResult.Ok));
            Assert.That(save.Party, Is.EqualTo(new[] { 2, 1, 3, 4, 5, 7 }));

            Assert.That(FieldLoadoutRules.TryRemoveFromParty(save, 7, inCombat: false, faintedWithBench),
                Is.EqualTo(FieldLoadoutOpResult.Ok));
            Assert.That(FieldLoadoutRules.TryEquipPartner(save, 1, 7, rel, sp, 4, inCombat: false, carried),
                Is.EqualTo(FieldLoadoutOpResult.Ok));

            // NoRelation and SubStageAboveMain are refused cleanly without mutating save
            string before = save.ToJson();
            Assert.That(FieldLoadoutRules.TryEquipPartner(save, 1, 34, rel, sp, 4, inCombat: false, carried),
                Is.EqualTo(FieldLoadoutOpResult.NoRelation));
            Assert.That(save.ToJson(), Is.EqualTo(before));
        }

        [Test]
        public void TryEquipPartner_and_TryDemoteMainToPartner_refuse_sub_element_exceeding_twice_main_resist()
        {
            var save = new LobbySave();
            var rel = new FakeRelations();
            var sp = new FakeSpecies();
            var weakFire = new[] { 100, 100, 100, 50, 100, 100, 100, 100, 100, 100 };
            var neutral = new[] { 100, 100, 100, 100, 100, 100, 100, 100, 100, 100 };
            var fireMax = new[] { 0, 0, 0, 100, 0, 0, 0, 0, 0, 0 }; // 100 >= 50 * 2
            var zeroMastery = new int[10];

            sp.Add("main_weak_fire", CreatureStage.Adult, weakFire, zeroMastery);
            sp.Add("sub_fire_100", CreatureStage.Juvenile, neutral, fireMax);
            rel.Connect("main_weak_fire", "sub_fire_100");

            save.Add("main_weak_fire", VesselKind.TalismanCard, 0); // #1
            save.Add("sub_fire_100", VesselKind.GlassBead, 0);    // #2
            save.SetParty(new[] { 1, 2 });
            var carried = new[] { 1, 2 };

            string beforeDemote = save.ToJson();
            Assert.That(FieldLoadoutRules.TryDemoteMainToPartner(
                    save, mainToDemoteId: 2, targetMainId: 1, rel, sp, unlockedSubsPerMain: 4,
                    inCombat: false, carriedIds: carried, faintedIds: new[] { 2 }),
                Is.EqualTo(FieldLoadoutOpResult.SubElementExceedsMainResist));
            Assert.That(save.ToJson(), Is.EqualTo(beforeDemote));

            save.SetParty(new[] { 1 });
            string beforeEquip = save.ToJson();
            Assert.That(FieldLoadoutRules.TryEquipPartner(
                    save, mainId: 1, subId: 2, rel, sp, unlockedSubsPerMain: 4, inCombat: false, carriedIds: carried),
                Is.EqualTo(FieldLoadoutOpResult.SubElementExceedsMainResist));
            Assert.That(save.ToJson(), Is.EqualTo(beforeEquip));
        }
    }
}
