using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using NUnit.Framework;

namespace Cosmimera.Creatures.Tests
{
    public sealed class PartnerLoadoutTests
    {
        private static readonly OwnedCreature MainA = Make.Creature(1, "sun_juvenile");
        private static readonly OwnedCreature MainB = Make.Creature(2, "moon_juvenile");

        private FakeRelationGraph _graph;
        private FakeStages _stages;
        private PartnerLoadout _loadout;

        [SetUp]
        public void SetUp()
        {
            _graph = new FakeRelationGraph();
            _stages = new FakeStages();
            for (int i = 10; i < 20; i++)
            {
                _graph.Relate("sun_juvenile", "sub_" + i).Relate("moon_juvenile", "sub_" + i);
            }

            _loadout = new PartnerLoadout(new[] { 1, 2 });
        }

        private static OwnedCreature Sub(int id, VesselKind vessel = VesselKind.GlassBead) => Make.Creature(id, "sub_" + id, vessel);

        [Test]
        public void Assign_up_to_four_then_full()
        {
            for (int i = 10; i < 14; i++)
            {
                Assert.AreEqual(PartnerResult.Ok, _loadout.TryAssign(MainA, Sub(i), _graph, _stages));
            }

            Assert.AreEqual(PartnerResult.MainFull, _loadout.TryAssign(MainA, Sub(14), _graph, _stages));
            CollectionAssert.AreEqual(new[] { 10, 11, 12, 13 }, _loadout.SubsOf(1));
            Assert.AreEqual(PartnerResult.Ok, _loadout.TryAssign(MainB, Sub(14), _graph, _stages), "the limit is per main");
        }

        [Test]
        public void Sub_stage_must_not_exceed_main_stage_for_every_vessel()
        {
            foreach (VesselKind vessel in new[] { VesselKind.TalismanCard, VesselKind.GlassBead, VesselKind.MagicCube })
            {
                SetUp();
                _stages.Set("sub_10", CreatureStage.Adolescent).Set("sub_11", CreatureStage.Adult);

                Assert.AreEqual(PartnerResult.SubStageAboveMain, _loadout.TryAssign(MainA, Sub(10, vessel), _graph, _stages), vessel.ToString());
                Assert.AreEqual(PartnerResult.SubStageAboveMain, _loadout.TryAssign(MainA, Sub(11, vessel), _graph, _stages), vessel.ToString());
                Assert.AreEqual(PartnerResult.Ok, _loadout.TryAssign(MainA, Sub(12, vessel), _graph, _stages), "same stage is allowed");
                CollectionAssert.AreEqual(new[] { 12 }, _loadout.SubsOf(1), "refusals leave state unchanged");
                Assert.IsFalse(_loadout.TryGetMainOf(10, out _));
            }
        }

        [Test]
        public void Lower_stage_sub_serves_higher_stage_main()
        {
            _stages.Set("sun_juvenile", CreatureStage.Adult).Set("sub_10", CreatureStage.Juvenile).Set("sub_11", CreatureStage.Adolescent);

            Assert.AreEqual(PartnerResult.Ok, _loadout.TryAssign(MainA, Sub(10), _graph, _stages));
            Assert.AreEqual(PartnerResult.Ok, _loadout.TryAssign(MainA, Sub(11), _graph, _stages));
        }

        [Test]
        public void Stage_is_checked_after_relation()
        {
            _stages.Set("stranger", CreatureStage.Adult);

            Assert.AreEqual(PartnerResult.NoRelation, _loadout.TryAssign(MainA, Make.Creature(30, "stranger"), _graph, _stages));
        }

        private static int[] UniformArray(int value)
        {
            var arr = new int[SpeciesInfo.ElementCount];
            for (int i = 0; i < arr.Length; i++) arr[i] = value;
            return arr;
        }

        [Test]
        public void Sub_element_must_be_strictly_less_than_twice_main_resist_for_every_vessel()
        {
            int[] mainResist = UniformArray(100);
            mainResist[(int)Element.Fire] = 50; // 2x = 100
            int[] mainMastery = UniformArray(0);

            int[] subEqMastery = UniformArray(0);
            subEqMastery[(int)Element.Fire] = 100; // == 2 * 50 -> refused

            int[] subGtMastery = UniformArray(0);
            subGtMastery[(int)Element.Fire] = 125; // > 2 * 62 -> refused

            int[] mainTightResist = UniformArray(100);
            mainTightResist[(int)Element.Fire] = 63; // 2x = 126
            int[] subPassMastery = UniformArray(0);
            subPassMastery[(int)Element.Fire] = 125; // 125 < 126 -> Ok

            foreach (VesselKind vessel in new[] { VesselKind.TalismanCard, VesselKind.GlassBead, VesselKind.MagicCube })
            {
                SetUp();
                _stages.SetStats("sun_juvenile", mainResist, mainMastery);
                _stages.SetStats("sub_10", UniformArray(100), subEqMastery);
                _stages.SetStats("sub_11", UniformArray(100), subGtMastery);
                _stages.SetStats("sub_12", UniformArray(100), subPassMastery);

                Assert.AreEqual(PartnerResult.SubElementExceedsMainResist,
                    _loadout.TryAssign(MainA, Sub(10, vessel), _graph, _stages), vessel + " == 2x boundary");
                Assert.AreEqual(PartnerResult.SubElementExceedsMainResist,
                    _loadout.TryAssign(MainA, Sub(11, vessel), _graph, _stages), vessel + " > 2x");
                Assert.IsEmpty(_loadout.SubsOf(1), "refusals leave state unchanged");
                Assert.IsFalse(_loadout.TryGetMainOf(10, out _));

                _stages.SetStats("sun_juvenile", mainTightResist, mainMastery);
                Assert.AreEqual(PartnerResult.Ok,
                    _loadout.TryAssign(MainA, Sub(12, vessel), _graph, _stages), vessel + " 125 < 126 passes");
                CollectionAssert.AreEqual(new[] { 12 }, _loadout.SubsOf(1));
            }
        }

        [Test]
        public void Element_resist_check_precedence_and_overflow_safety()
        {
            int[] mainResist = UniformArray(100);
            mainResist[(int)Element.Water] = 25;
            int[] subBadMastery = UniformArray(0);
            subBadMastery[(int)Element.Water] = 50;

            _stages.SetStats("sun_juvenile", mainResist, UniformArray(0));
            _stages.SetStats("stranger", UniformArray(100), subBadMastery);
            _stages.Set("sub_10", CreatureStage.Adult);
            _stages.SetStats("sub_10", UniformArray(100), subBadMastery);

            Assert.AreEqual(PartnerResult.NoRelation,
                _loadout.TryAssign(MainA, Make.Creature(30, "stranger"), _graph, _stages),
                "NoRelation wins over SubElementExceedsMainResist");
            Assert.AreEqual(PartnerResult.SubStageAboveMain,
                _loadout.TryAssign(MainA, Sub(10), _graph, _stages),
                "SubStageAboveMain wins over SubElementExceedsMainResist");

            int[] zeroResist = UniformArray(0);
            int[] negResist = UniformArray(-10);
            int[] bigResist = UniformArray(int.MaxValue);
            int[] zeroMastery = UniformArray(0);
            int[] bigMastery = UniformArray(int.MaxValue);

            var mainZero = new SpeciesInfo("m0", "mm", "mt", CreatureStage.Adult, FieldUtility.None, zeroResist, zeroMastery);
            var mainNeg = new SpeciesInfo("mn", "mm", "mt", CreatureStage.Adult, FieldUtility.None, negResist, zeroMastery);
            var mainMax = new SpeciesInfo("mx", "mm", "mt", CreatureStage.Adult, FieldUtility.None, bigResist, zeroMastery);
            var subZero = new SpeciesInfo("s0", "sm", "st", CreatureStage.Juvenile, FieldUtility.None, zeroResist, zeroMastery);
            var subMax = new SpeciesInfo("sx", "sm", "st", CreatureStage.Juvenile, FieldUtility.None, zeroResist, bigMastery);

            Assert.IsFalse(PartnerLoadout.MeetsElementResistRule(mainZero, subZero), "0 < 0*2 is false");
            Assert.IsFalse(PartnerLoadout.MeetsElementResistRule(mainNeg, subZero), "0 < -20 is false");
            Assert.IsTrue(PartnerLoadout.MeetsElementResistRule(mainMax, subMax), "int.MaxValue < 2*int.MaxValue without overflow");
        }

        [Test]
        public void FindInvalidPairs_with_species_detects_relation_stage_and_element_resist_violations()
        {
            _stages.Set("sun_juvenile", CreatureStage.Adult);
            _stages.SetStats("sun_juvenile", UniformArray(100), UniformArray(0));
            _stages.SetStats("sub_10", UniformArray(100), UniformArray(100));
            _stages.SetStats("sub_11", UniformArray(100), UniformArray(100));
            _stages.SetStats("sub_12", UniformArray(100), UniformArray(100));

            _loadout.TryAssign(MainA, Sub(10), _graph, _stages);
            _loadout.TryAssign(MainA, Sub(11), _graph, _stages);
            _loadout.TryAssign(MainA, Sub(12), _graph, _stages);

            // Evolve main to a form with low fire resist (40 => 2x = 80 < sub_10's 100), break relation on sub_11,
            // and evolve sub_12 above main stage.
            int[] weakFire = UniformArray(100);
            weakFire[(int)Element.Fire] = 40;
            _stages.Set("main_evolved", CreatureStage.Adolescent).SetStats("main_evolved", weakFire, UniformArray(0));

            int[] fireMastery = UniformArray(0);
            fireMastery[(int)Element.Fire] = 100;
            _stages.SetStats("sub_10_fire", UniformArray(100), fireMastery);
            _stages.Set("sub_12_adult", CreatureStage.Adult);

            _graph.Relate("main_evolved", "sub_10_fire");
            _graph.Relate("main_evolved", "sub_12_adult");

            var species = new Dictionary<int, string>
            {
                [1] = "main_evolved",
                [10] = "sub_10_fire",
                [11] = "sub_11",
                [12] = "sub_12_adult",
            };

            IReadOnlyList<PartnerPair> invalid = _loadout.FindInvalidPairs(_graph, _stages, Make.SpeciesOf(species));
            Assert.AreEqual(3, invalid.Count);
            Assert.AreEqual(10, invalid[0].SubInstanceId);
            Assert.AreEqual(11, invalid[1].SubInstanceId);
            Assert.AreEqual(12, invalid[2].SubInstanceId);
            Assert.AreEqual(3, _loadout.SubsOf(1).Count, "nothing is auto-removed");

            var sparseLookup = new FakeSpeciesLookup().Add("sub_10_fire", "m", "t");
            Assert.Throws<ContractException>(() => _loadout.FindInvalidPairs(null, _stages, Make.SpeciesOf(species)));
            Assert.Throws<ContractException>(() => _loadout.FindInvalidPairs(_graph, null, Make.SpeciesOf(species)));
            Assert.Throws<ContractException>(() => _loadout.FindInvalidPairs(_graph, _stages, null));
            Assert.Throws<ContractException>(() => _loadout.FindInvalidPairs(_graph, sparseLookup, Make.SpeciesOf(species)));
        }

        [Test]
        public void Unknown_species_in_stage_check_is_a_contract_violation()
        {
            var lookup = new FakeSpeciesLookup().Add("sub_10", "m", "t");

            Assert.Throws<ContractException>(() => _loadout.TryAssign(MainA, Sub(10), _graph, lookup), "main species missing");
            Assert.Throws<ContractException>(() => _loadout.TryAssign(MainA, Sub(10), _graph, null));
        }

        [Test]
        public void One_creature_serves_one_main_q_c10()
        {
            _loadout.TryAssign(MainA, Sub(10), _graph, _stages);

            Assert.AreEqual(PartnerResult.AlreadySubOfAnotherMain, _loadout.TryAssign(MainB, Sub(10), _graph, _stages));
            Assert.AreEqual(PartnerResult.AlreadyAssignedToThisMain, _loadout.TryAssign(MainA, Sub(10), _graph, _stages));
            Assert.IsTrue(_loadout.TryGetMainOf(10, out int main));
            Assert.AreEqual(1, main);
        }

        [Test]
        public void A_main_is_never_a_sub()
        {
            Assert.AreEqual(PartnerResult.SubIsAMain, _loadout.TryAssign(MainA, MainB, _graph, _stages));
            Assert.AreEqual(PartnerResult.SubIsAMain, _loadout.TryAssign(MainA, MainA, _graph, _stages));
        }

        [Test]
        public void Unknown_main_and_missing_relation_are_refused()
        {
            Assert.AreEqual(PartnerResult.UnknownMain, _loadout.TryAssign(Make.Creature(3, "x"), Sub(10), _graph, _stages));
            Assert.AreEqual(PartnerResult.NoRelation, _loadout.TryAssign(MainA, Make.Creature(30, "stranger"), _graph, _stages));
            Assert.IsEmpty(_loadout.SubsOf(1));
        }

        [Test]
        public void Rejection_order_is_as_documented()
        {
            for (int i = 10; i < 14; i++)
            {
                _loadout.TryAssign(MainA, Sub(i), _graph, _stages);
            }

            Assert.AreEqual(PartnerResult.AlreadyAssignedToThisMain, _loadout.TryAssign(MainA, Sub(10), _graph, _stages),
                "already-assigned wins over full");
            int calls = _graph.Calls;
            Assert.AreEqual(PartnerResult.MainFull, _loadout.TryAssign(MainA, Make.Creature(40, "stranger"), _graph, _stages),
                "full wins over no relation");
            Assert.AreEqual(calls, _graph.Calls, "relations are consulted last");
            Assert.AreEqual(PartnerResult.UnknownMain, _loadout.TryAssign(Make.Creature(99, "x"), MainB, _graph, _stages),
                "unknown main wins over sub-is-a-main");
        }

        [Test]
        public void Unassign_frees_the_creature()
        {
            _loadout.TryAssign(MainA, Sub(10), _graph, _stages);
            _loadout.TryAssign(MainA, Sub(11), _graph, _stages);

            Assert.AreEqual(PartnerResult.Ok, _loadout.Unassign(10));
            Assert.AreEqual(PartnerResult.NotAssigned, _loadout.Unassign(10));
            CollectionAssert.AreEqual(new[] { 11 }, _loadout.SubsOf(1));
            Assert.IsFalse(_loadout.TryGetMainOf(10, out _));
            Assert.AreEqual(PartnerResult.Ok, _loadout.TryAssign(MainB, Sub(10), _graph, _stages));
        }

        [Test]
        public void Evolution_can_invalidate_a_pair_without_removing_it()
        {
            _loadout.TryAssign(MainA, Sub(10), _graph, _stages);
            _loadout.TryAssign(MainA, Sub(11), _graph, _stages);
            var species = new Dictionary<int, string> { [1] = "sun_adolescent", [10] = "sub_10", [11] = "sub_11" };
            _graph.Relate("sun_adolescent", "sub_11");

            IReadOnlyList<PartnerPair> invalid = _loadout.FindInvalidPairs(_graph, Make.SpeciesOf(species));

            Assert.AreEqual(1, invalid.Count);
            Assert.AreEqual(1, invalid[0].MainInstanceId);
            Assert.AreEqual(10, invalid[0].SubInstanceId);
            Assert.AreEqual(2, _loadout.SubsOf(1).Count, "nothing is auto-removed");
        }

        [Test]
        public void Each_vessel_provides_one_thing()
        {
            _loadout.TryAssign(MainA, Sub(10, VesselKind.TalismanCard), _graph, _stages);
            _loadout.TryAssign(MainA, Sub(11, VesselKind.GlassBead), _graph, _stages);
            _loadout.TryAssign(MainA, Sub(12, VesselKind.MagicCube), _graph, _stages);
            var lookup = new FakeSpeciesLookup().Add("sub_10", "move_10", "trait_10").Add("sub_11", "move_11", "trait_11");
            var byId = new Dictionary<int, OwnedCreature>
            {
                [10] = Sub(10, VesselKind.TalismanCard), [11] = Sub(11, VesselKind.GlassBead), [12] = Sub(12, VesselKind.MagicCube),
            };

            IReadOnlyList<Provision> p = _loadout.ResolveProvisions(1, "sun_juvenile", id => byId[id], lookup);

            Assert.AreEqual(3, p.Count);
            Assert.AreEqual(ProvisionKind.Move, p[0].Kind);
            Assert.AreEqual("move_10", p[0].Id);
            Assert.AreEqual(ProvisionKind.Trait, p[1].Kind);
            Assert.AreEqual("trait_11", p[1].Id);
            Assert.AreEqual(ProvisionKind.Overload, p[2].Kind);
            Assert.AreEqual("sun_juvenile", p[2].Id, "magic cube unlocks the main's own overload; sub species not needed");
            Assert.AreEqual(12, p[2].SourceInstanceId);
        }

        [Test]
        public void Provision_preconditions()
        {
            var lookup = new FakeSpeciesLookup();
            Assert.Throws<ContractException>(() => Provision.Resolve(Sub(10, VesselKind.TalismanCard), "m", lookup), "unknown species");
            Assert.Throws<ContractException>(() => Provision.Resolve(default, "m", lookup));
            Assert.Throws<ContractException>(() => Provision.Resolve(Sub(10), "", lookup));
            Assert.Throws<ContractException>(() => Provision.Resolve(Sub(10), "m", null));
            Assert.Throws<ContractException>(() => new Provision((ProvisionKind)7, "x", 1));
            Assert.Throws<ContractException>(() => new Provision(ProvisionKind.Move, "", 1));
            Assert.Throws<ContractException>(() => new Provision(ProvisionKind.Move, "x", 0));
        }

        [Test]
        public void UnlockedSubsPerMain_caps_assignments_at_current_tier()
        {
            var zero = new PartnerLoadout(new[] { 1 }, 0);
            Assert.AreEqual(0, zero.UnlockedSubsPerMain);
            Assert.AreEqual(PartnerResult.MainFull, zero.TryAssign(MainA, Sub(10), _graph, _stages));

            var two = new PartnerLoadout(new[] { 1 }, 2);
            Assert.AreEqual(2, two.UnlockedSubsPerMain);
            Assert.AreEqual(PartnerResult.Ok, two.TryAssign(MainA, Sub(10), _graph, _stages));
            Assert.AreEqual(PartnerResult.Ok, two.TryAssign(MainA, Sub(11), _graph, _stages));
            Assert.AreEqual(PartnerResult.MainFull, two.TryAssign(MainA, Sub(12), _graph, _stages));
        }

        [Test]
        public void Loadout_preconditions()
        {
            Assert.Throws<ContractException>(() => new PartnerLoadout(null));
            Assert.Throws<ContractException>(() => new PartnerLoadout(new int[0]));
            Assert.Throws<ContractException>(() => new PartnerLoadout(new[] { 1, 2, 3, 4, 5, 6, 7 }));
            Assert.Throws<ContractException>(() => new PartnerLoadout(new[] { 1, 1 }));
            Assert.Throws<ContractException>(() => new PartnerLoadout(new[] { 0 }));
            Assert.Throws<ContractException>(() => new PartnerLoadout(new[] { 1 }, -1));
            Assert.Throws<ContractException>(() => new PartnerLoadout(new[] { 1 }, PartnerLoadout.MaxSubsPerMain + 1));
            Assert.Throws<ContractException>(() => _loadout.SubsOf(5));
            Assert.Throws<ContractException>(() => _loadout.TryAssign(default, Sub(10), _graph, _stages));
            Assert.Throws<ContractException>(() => _loadout.TryAssign(MainA, default, _graph, _stages));
            Assert.Throws<ContractException>(() => _loadout.TryAssign(MainA, Sub(10), null, _stages));
            Assert.Throws<ContractException>(() => _loadout.Unassign(0));
            Assert.Throws<ContractException>(() => _loadout.FindInvalidPairs(null, id => "x"));
            Assert.Throws<ContractException>(() => _loadout.FindInvalidPairs(_graph, null));
            Assert.Throws<ContractException>(() => _loadout.ResolveProvisions(5, "m", id => Sub(id), new FakeSpeciesLookup()));
            Assert.Throws<ContractException>(() => _loadout.ResolveProvisions(1, "m", null, new FakeSpeciesLookup()));
        }

        [Test]
        public void Exposed_lists_are_read_only()
        {
            Assert.IsInstanceOf<System.Collections.ObjectModel.ReadOnlyCollection<int>>(_loadout.Mains);
            Assert.IsInstanceOf<System.Collections.ObjectModel.ReadOnlyCollection<int>>(_loadout.SubsOf(1));
        }

        [Test]
        public void Duplicate_glass_bead_trait_is_explicitly_refused_by_conflict_aware_TryAssign()
        {
            var lookup = new FakeSpeciesLookup()
                .Add("sun_juvenile", "m_main", "t_main")
                .Add("moon_juvenile", "m_moon", "t_moon")
                .Add("sub_10", "m_10", "shared_passive")
                .Add("sub_11", "m_11", "shared_passive")
                .Add("sub_12", "m_12", "distinct_passive");
            var byId = new Dictionary<int, OwnedCreature>
            {
                [10] = Sub(10, VesselKind.GlassBead),
                [11] = Sub(11, VesselKind.GlassBead),
                [12] = Sub(12, VesselKind.GlassBead),
                [13] = Make.Creature(13, "sub_11", VesselKind.TalismanCard),
            };
            _graph.Relate("sun_juvenile", "sub_11");

            Assert.AreEqual(PartnerResult.Ok, _loadout.TryAssign(MainA, byId[10], _graph, lookup, id => byId[id]));
            Assert.AreEqual(PartnerResult.DuplicateSubTrait, _loadout.TryAssign(MainA, byId[11], _graph, lookup, id => byId[id]),
                "second GlassBead sub with identical trait must be explicitly refused");
            CollectionAssert.AreEqual(new[] { 10 }, _loadout.SubsOf(1), "refusal must leave state unchanged");
            Assert.IsFalse(_loadout.TryGetMainOf(11, out _));

            // Different trait on same main, same trait via non-GlassBead vessel, and same trait on another main are all allowed.
            Assert.AreEqual(PartnerResult.Ok, _loadout.TryAssign(MainA, byId[12], _graph, lookup, id => byId[id]));
            Assert.AreEqual(PartnerResult.Ok, _loadout.TryAssign(MainA, byId[13], _graph, lookup, id => byId[id]),
                "TalismanCard provides a move, not a passive trait");
            Assert.AreEqual(PartnerResult.Ok, _loadout.TryAssign(MainB, byId[11], _graph, lookup, id => byId[id]),
                "duplicate-trait conflict is scoped per main");
        }

        [Test]
        public void Legacy_duplicate_sub_traits_are_reported_and_deduplicated_never_silently_ignored()
        {
            var lookup = new FakeSpeciesLookup()
                .Add("sun_juvenile", "m_main", "t_main")
                .Add("sub_10", "m_10", "shared_passive")
                .Add("sub_11", "m_11", "shared_passive")
                .Add("sub_12", "m_12", "other_passive");
            var byId = new Dictionary<int, OwnedCreature>
            {
                [10] = Sub(10, VesselKind.GlassBead),
                [11] = Sub(11, VesselKind.GlassBead),
                [12] = Sub(12, VesselKind.GlassBead),
            };

            // Simulate a legacy loadout assigned via the 4-argument overload (or loaded from an older save).
            Assert.AreEqual(PartnerResult.Ok, _loadout.TryAssign(MainA, byId[10], _graph, lookup));
            Assert.AreEqual(PartnerResult.Ok, _loadout.TryAssign(MainA, byId[11], _graph, lookup));
            Assert.AreEqual(PartnerResult.Ok, _loadout.TryAssign(MainA, byId[12], _graph, lookup));

            IReadOnlyList<DuplicateTraitConflict> conflicts = _loadout.FindDuplicateTraitConflicts(1, id => byId[id], lookup);
            Assert.AreEqual(1, conflicts.Count);
            Assert.AreEqual(1, conflicts[0].MainInstanceId);
            Assert.AreEqual("shared_passive", conflicts[0].TraitId);
            Assert.AreEqual(10, conflicts[0].PrimarySubInstanceId);
            Assert.AreEqual(11, conflicts[0].DuplicateSubInstanceId);

            IReadOnlyList<Provision> active = _loadout.ResolveProvisions(
                1, "sun_juvenile", id => byId[id], lookup, out IReadOnlyList<DuplicateTraitConflict> reported);
            Assert.AreEqual(2, active.Count, "active provisions keep first sub per trait id");
            Assert.AreEqual(10, active[0].SourceInstanceId);
            Assert.AreEqual("shared_passive", active[0].Id);
            Assert.AreEqual(12, active[1].SourceInstanceId);
            Assert.AreEqual("other_passive", active[1].Id);
            Assert.AreEqual(1, reported.Count);
            Assert.AreEqual(11, reported[0].DuplicateSubInstanceId);
        }
    }
}
