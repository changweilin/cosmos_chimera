using System.Collections.Generic;
using System.IO;
using Cosmimera.Combat;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using Cosmimera.Planet;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Combat.Tests
{
    // REQ: docs/design/combat.md#角色追隨者與雙打, docs/design/combat.md#交戰上限 (P2-24).
    public sealed class DualCharacterFollowerTests
    {
        private sealed class FlatSurface : IEncounterSurface
        {
            public float GroundAltitude(float3 direction) => 0f;
            public bool IsSea(float3 direction) => false;
            public bool IsBlocked(float3 direction, float clearanceM) => false;
        }

        private const float R = 640f;
        private readonly List<Object> _created = new List<Object>();
        private PlanetConfig _planet;
        private CombatBalance _balance;
        private static readonly AiCommand Free = new AiCommand(AiCommandKind.Free, CombatAi.NoTarget);

        [SetUp]
        public void SetUp()
        {
            _planet = new PlanetConfig(R, float3.zero);
            _balance = CombatBalance.FromJson(File.ReadAllText(BalanceFixture.RepoPath("Data", "balance.json")));
        }

        [TearDown]
        public void TearDown()
        {
            foreach (Object o in _created) Object.DestroyImmediate(o);
            _created.Clear();
        }

        private MoveDef MakeMove(string id, Element elem, int power, int cooldownMs)
        {
            var m = ScriptableObject.CreateInstance<MoveDef>();
            _created.Add(m);
            m.SetId(id);
            m.Set(elem, MoveKind.Damage, power, null, 0, 0, cooldownMs, 100, RangeClass.Melee, MoveShape.Front, 5000,
                MoveMovement.None, BurstOrigin.Caster);
            return m;
        }

        private TraitDef MakeTrait(string id, Element elem)
        {
            var t = ScriptableObject.CreateInstance<TraitDef>();
            _created.Add(t);
            t.SetId(id);
            t.Set(new TriggerDef(TriggerType.Always, false, elem, 0, 0),
                new List<EffectDef> { new EffectDef(EffectType.MasteryMod, false, elem, 10, 0, 1) });
            return t;
        }

        private CreatureDef MakeCreature(string id, int hp, MoveDef sig, TraitDef trait, Habit habit = Habit.Aggressive)
        {
            var c = ScriptableObject.CreateInstance<CreatureDef>();
            _created.Add(c);
            c.SetId(id);
            TestWild.WithHabit(c, habit).Set("line_" + id, CreatureStage.Juvenile, CreatureSizeClass.M, AiStyle.Hold,
                null, null, 0, new List<EvolutionMaterial>(), new int[10],
                new List<ElementValue> { new ElementValue(Element.Fire, 20) },
                new CreatureStats(hp, 50, 80, 80, 50, 50), sig, trait, "{}", false);
            return c;
        }

        private Encounter MakeEncounter()
        {
            var enc = new Encounter(_planet, _balance, new FlatSurface(), 42UL);
            enc.AttachPlayer(new PlayerVitals(_balance.Player), 100, 100);
            return enc;
        }

        [Test]
        public void Wild_engage_cap_enforces_1v1_before_double_unlock_and_2v2_in_double_mode()
        {
            MoveDef move = MakeMove("m_hit", Element.Fire, 10, 1000);
            TraitDef trait = MakeTrait("t_fire", Element.Fire);
            CreatureDef pDef = MakeCreature("p1", 200, move, trait);
            CreatureDef wDef = MakeCreature("w1", 200, move, trait, Habit.Aggressive);

            Encounter enc = MakeEncounter();
            float3 north = new float3(0f, 1f, 0f);
            EncounterUnit p1 = enc.AddCreature(EncounterSide.Player, pDef, null, north, 10);
            enc.Field(p1.Id, north, false, 0);
            enc.ConfigureSingleCharacterFormation(new[] { p1.Id }, p1.Id);
            Assert.That(enc.WildEngageCap, Is.EqualTo(1));
            Assert.That(enc.IsDoubleBattleMode, Is.False);

            // Two aggressive wilds within aggro range: only 1 engages in 1v1 mode, the 2nd waits.
            float3 nearA = math.normalize(new float3(5f / R, 1f, 0f));
            float3 nearB = math.normalize(new float3(-6f / R, 1f, 0f));
            EncounterUnit w1 = enc.AddWildT(wDef, null, nearA, 10);
            EncounterUnit w2 = enc.AddWildT(wDef, null, nearB, 10);

            enc.Tick(100, 50, _planet.ToWorld(north, 0f), Free, p1.Id);
            Assert.That(w1.Engaged, Is.True);
            Assert.That(w2.Engaged, Is.False);
            Assert.That(w2.WantsEngage, Is.True);

            // Switching cap to 2v2 allows the waiting 2nd wild to engage immediately on next tick.
            enc.SetWildEngageCap(2);
            Assert.That(enc.IsDoubleBattleMode, Is.True);
            enc.Tick(200, 50, _planet.ToWorld(north, 0f), Free, p1.Id);
            Assert.That(w2.Engaged, Is.True);

            Assert.Throws<ContractException>(() => enc.SetWildEngageCap(0));
            Assert.Throws<ContractException>(() => enc.SetWildEngageCap(3));
        }

        [Test]
        public void Dual_character_follower_has_independent_hp_and_switches_lead_in_exploration_and_combat()
        {
            MoveDef move = MakeMove("m_hit", Element.Fire, 10, 1000);
            TraitDef trait = MakeTrait("t_fire", Element.Fire);
            CreatureDef c1 = MakeCreature("c1", 200, move, trait);
            CreatureDef c2 = MakeCreature("c2", 320, move, trait);

            Encounter enc = MakeEncounter();
            float3 north = new float3(0f, 1f, 0f);
            float3 beside = math.normalize(new float3(2f / R, 1f, 0f));
            EncounterUnit u1 = enc.AddCreature(EncounterSide.Player, c1, null, north, 10);
            EncounterUnit u2 = enc.AddCreature(EncounterSide.Player, c2, null, beside, 10);
            enc.Field(u1.Id, north, false, 0);
            enc.Field(u2.Id, beside, false, 0);
            enc.SetPlayerHpPool(new[] { u1.Id, u2.Id });
            enc.ConfigureCharacterFollower("chr_roen", isNativeLoadout: true, new[] { u1.Id, u2.Id }, u1.Id, u2.Id);

            Assert.That(enc.HasCharacterFollower, Is.True);
            Assert.That(enc.FollowerCharacterId, Is.EqualTo("chr_roen"));
            Assert.That(enc.FollowerIsNativeLoadout, Is.True);
            Assert.That(enc.ActiveLeadRole, Is.EqualTo(DualLeadRole.Primary));
            Assert.That(enc.LeadCharacterMaxHp, Is.EqualTo(u1.Combatant.MaxHp));
            Assert.That(enc.FollowerCharacterMaxHp, Is.EqualTo(u2.Combatant.MaxHp));
            Assert.That(enc.LeadCharacterMaxHp, Is.Not.EqualTo(enc.FollowerCharacterMaxHp));

            // Exploration lead switch works with zero cooldown.
            Assert.That(enc.TrySwitchLeadCharacter(100), Is.True);
            Assert.That(enc.ActiveLeadRole, Is.EqualTo(DualLeadRole.Follower));
            Assert.That(enc.CurrentLeadUnitId, Is.EqualTo(u2.Id));
            Assert.That(enc.CurrentAiFollowerUnitId, Is.EqualTo(u1.Id));
            Assert.That(enc.LeadCharacterMaxHp, Is.EqualTo(u2.Combatant.MaxHp));
            Assert.That(enc.FollowerCharacterMaxHp, Is.EqualTo(u1.Combatant.MaxHp));
            Assert.That(enc.TrySwitchLeadCharacter(150), Is.True);
            Assert.That(enc.ActiveLeadRole, Is.EqualTo(DualLeadRole.Primary));

            // Enter combat: voluntary switch obeys 2s cooldown, forced switch bypasses it.
            CreatureDef wDef = MakeCreature("w1", 200, move, trait, Habit.Aggressive);
            float3 nearW = math.normalize(new float3(4f / R, 1f, 0f));
            EncounterUnit w = enc.AddWildT(wDef, null, nearW, 10);
            enc.Tick(200, 50, _planet.ToWorld(north, 0f), Free, u1.Id);
            Assert.That(w.Engaged, Is.True);

            Assert.That(enc.TrySwitchLeadCharacter(300), Is.True);
            Assert.That(enc.TrySwitchLeadCharacter(500), Is.False); // within 2000ms lockout
            Assert.That(enc.LeadSwitchCooldownRemainingMs(500), Is.GreaterThan(0));
            Assert.That(enc.TrySwitchLeadCharacter(500, forced: true), Is.True);
            Assert.That(enc.TrySwitchLeadCharacter(2500), Is.True); // after lockout
        }

        [Test]
        public void Fainted_lead_and_follower_auto_relay_through_4_combo_pool_then_force_switch_and_wipe()
        {
            MoveDef move = MakeMove("m_hit", Element.Fire, 10, 1000);
            TraitDef trait = MakeTrait("t_fire", Element.Fire);
            CreatureDef def = MakeCreature("c", 150, move, trait);

            Encounter enc = MakeEncounter();
            float3 north = new float3(0f, 1f, 0f);
            float3 beside = math.normalize(new float3(2f / R, 1f, 0f));
            EncounterUnit u1 = enc.AddCreature(EncounterSide.Player, def, null, north, 10);
            EncounterUnit u2 = enc.AddCreature(EncounterSide.Player, def, null, beside, 10);
            EncounterUnit u3 = enc.AddCreature(EncounterSide.Player, def, null, north, 10);
            EncounterUnit u4 = enc.AddCreature(EncounterSide.Player, def, null, north, 10);
            enc.Field(u1.Id, north, false, 0);
            enc.Field(u2.Id, beside, false, 0);
            enc.ConfigureCharacterFollower("chr_roen", isNativeLoadout: false,
                new[] { u1.Id, u2.Id, u3.Id, u4.Id }, u1.Id, u2.Id);

            Assert.That(enc.DualAliveReserveCount, Is.EqualTo(2));
            Assert.That(enc.IsDualPartyWipedOut, Is.False);

            // 1. Primary (u1) faints -> auto-relays to reserve u3.
            u1.Combatant.SyncHpExternal(0, u1.Combatant.MaxHp);
            enc.AdvanceCharacterFollower(100);
            Assert.That(enc.PrimaryCharacterUnitId, Is.EqualTo(u3.Id));
            Assert.That(enc.FollowerCharacterUnitId, Is.EqualTo(u2.Id));
            Assert.That(enc.DualAliveReserveCount, Is.EqualTo(1));

            // 2. Follower (u2) faints -> auto-relays to reserve u4.
            u2.Combatant.SyncHpExternal(0, u2.Combatant.MaxHp);
            enc.AdvanceCharacterFollower(200);
            Assert.That(enc.PrimaryCharacterUnitId, Is.EqualTo(u3.Id));
            Assert.That(enc.FollowerCharacterUnitId, Is.EqualTo(u4.Id));
            Assert.That(enc.DualAliveReserveCount, Is.EqualTo(0));

            // 3. Primary (u3) faints with 0 reserves left -> forced lead switch to surviving Follower (u4).
            u3.Combatant.SyncHpExternal(0, u3.Combatant.MaxHp);
            enc.AdvanceCharacterFollower(300);
            Assert.That(enc.ActiveLeadRole, Is.EqualTo(DualLeadRole.Follower));
            Assert.That(enc.CurrentLeadUnitId, Is.EqualTo(u4.Id));
            Assert.That(enc.IsDualPartyWipedOut, Is.False);

            // 4. Last combo (u4) faints -> full party wipe.
            u4.Combatant.SyncHpExternal(0, u4.Combatant.MaxHp);
            enc.AdvanceCharacterFollower(400);
            Assert.That(enc.IsDualPartyWipedOut, Is.True);
        }

        [Test]
        public void Configure_dual_formation_checks_preconditions()
        {
            MoveDef move = MakeMove("m_hit", Element.Fire, 10, 1000);
            TraitDef trait = MakeTrait("t_fire", Element.Fire);
            CreatureDef def = MakeCreature("c", 150, move, trait);

            Encounter enc = MakeEncounter();
            float3 north = new float3(0f, 1f, 0f);
            EncounterUnit u1 = enc.AddCreature(EncounterSide.Player, def, null, north, 10);
            EncounterUnit u2 = enc.AddCreature(EncounterSide.Player, def, null, north, 10);
            EncounterUnit u3 = enc.AddCreature(EncounterSide.Player, def, null, north, 10);
            EncounterUnit u4 = enc.AddCreature(EncounterSide.Player, def, null, north, 10);
            EncounterUnit u5 = enc.AddCreature(EncounterSide.Player, def, null, north, 10);

            Assert.Throws<ContractException>(() =>
                enc.ConfigureCharacterFollower("", true, new[] { u1.Id, u2.Id }, u1.Id, u2.Id));
            Assert.Throws<ContractException>(() =>
                enc.ConfigureCharacterFollower("chr_roen", true, new[] { u1.Id }, u1.Id, u1.Id));
            Assert.Throws<ContractException>(() =>
                enc.ConfigureCharacterFollower("chr_roen", true, new[] { u1.Id, u2.Id }, u1.Id, u1.Id));
            Assert.Throws<ContractException>(() =>
                enc.ConfigureCharacterFollower("chr_roen", true, new[] { u1.Id, u2.Id, u3.Id, u4.Id, u5.Id }, u1.Id, u2.Id));
        }
    }
}
