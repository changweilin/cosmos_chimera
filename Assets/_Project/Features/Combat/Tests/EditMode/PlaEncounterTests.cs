using System.Collections.Generic;
using System.IO;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using Cosmimera.Planet;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Combat.Tests
{
    public sealed class PlaEncounterTests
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

        private MoveDef MakeMove(string id, int power = 30)
        {
            var m = ScriptableObject.CreateInstance<MoveDef>();
            _created.Add(m);
            m.SetId(id);
            m.Set(Element.Fire, MoveKind.Damage, power, null, 0, 0, 2000, 100, RangeClass.Melee, MoveShape.Front, 4000,
                MoveMovement.None, default);
            return m;
        }

        private CreatureDef MakeCreature(string id, Habit habit, MoveDef move = null)
        {
            var c = ScriptableObject.CreateInstance<CreatureDef>();
            _created.Add(c);
            c.SetId(id);
            TestWild.WithHabit(c, habit).Set("line_" + id, CreatureStage.Adult, CreatureSizeClass.M, AiStyle.Charge, null, null, 0,
                new List<EvolutionMaterial>(), new int[10], new List<ElementValue> { new ElementValue(Element.Fire, 100) },
                new CreatureStats(100, 100, 100, 100, 100, 100), move ?? MakeMove("m_" + id), null, "{}", false);
            return c;
        }

        private static float3 AtMeters(float meters)
        {
            float a = meters / R;
            return math.normalize(new float3(math.sin(a), math.cos(a), 0f));
        }

        private float3 Feet(float meters) => _planet.ToWorld(AtMeters(meters), 0f);

        [Test]
        public void Three_stage_alert_ramps_under_crouch_stealth_and_decays_when_leaving()
        {
            var e = new Encounter(_planet, _balance, new FlatSurface(), 11UL);
            // Tolerant territory is 8 m; outer band is 12 m. With crouch inside 6 m, gauge ramps up gradually.
            EncounterUnit wild = e.AddWildT(MakeCreature("w", Habit.Tolerant), null, AtMeters(0f), 20);
            e.SetPlayerCrouching(true);

            long t = 0;
            bool sawSuspicious = false;
            for (int step = 0; step < 30 && wild.AlertState != AlertState.Alerted; step++)
            {
                t += 200;
                e.Tick(t, 200, Feet(5f), Free, CombatAi.NoTarget);
                if (wild.AlertState == AlertState.Suspicious)
                {
                    sawSuspicious = true;
                }
            }

            Assert.That(sawSuspicious, Is.True, "crouch approach must pass through Suspicious (?) before Alerted (!)");
            Assert.That(wild.AlertState, Is.EqualTo(AlertState.Alerted));
            Assert.That(wild.Engaged, Is.True);

            // Disengage far away and verify alert decays/resets back to Unaware.
            t += 200;
            e.Tick(t, 200, Feet(50f), Free, CombatAi.NoTarget);
            Assert.That(wild.Engaged, Is.False);
            Assert.That(wild.AlertState, Is.EqualTo(AlertState.Unaware));
        }

        [Test]
        public void Backstrike_from_behind_unaware_target_guarantees_crit_and_applies_tiered_stagger()
        {
            MoveDef m = MakeMove("bs", 20);
            CreatureDef allyDef = MakeCreature("a", Habit.Tolerant, m);
            CreatureDef wildDef = MakeCreature("w", Habit.Tolerant, m);
            CreatureDef eliteDef = MakeCreature("el", Habit.Tolerant, m);
            CreatureDef bossDef = MakeCreature("bo", Habit.Tolerant, m);

            // Wild: forward is North (+Z); place player behind at -Z (AtMeters along X=0, negative Z).
            var e = new Encounter(_planet, _balance, new FlatSurface(), 21UL);
            var vitals = new PlayerVitals(_balance.Player);
            e.AttachPlayer(vitals, 100, 100);
            e.SetPlayerCrouching(true);

            float3 origin = AtMeters(0f);
            EncounterUnit wild = e.AddWildT(wildDef, null, origin, 20);
            EncounterUnit elite = e.AddElite(eliteDef, null, AtMeters(40f), 20, TestWild.Individual(Habit.Tolerant));
            EncounterUnit boss = e.AddBossT(bossDef, null, AtMeters(80f), 20);

            // Distinct sizes: Wild 1.0x, Elite 1.25x, Boss 1.5x.
            Assert.That(elite.BodyRadiusM, Is.EqualTo(wild.BodyRadiusM * 1.25f).Within(1e-4f));
            Assert.That(boss.BodyRadiusM, Is.EqualTo(wild.BodyRadiusM * 1.5f).Within(1e-4f));
            Assert.That(elite.IsElite, Is.True);
            Assert.That(elite.IsBoss, Is.False);

            // Place player 1.5 m behind wild (-wild.Forward).
            EncounterUnit ally = e.AddCreature(EncounterSide.Player, allyDef, null, origin, 20);
            e.Field(ally.Id, origin, false, 0);
            e.SetPlayerMasterMode(true);
            float3 behindWild = wild.Position - wild.Forward * 1.5f;
            Assert.That(AlertRules.IsBackstrikeAngle(_planet, wild.Position, wild.Forward, behindWild, 60), Is.True);
            Assert.That(AlertRules.IsBackstrikeAngle(_planet, wild.Position, wild.Forward, wild.Position + wild.Forward * 1.5f, 60), Is.False);

            Assert.That(e.TryPlayerCast(0, wild.Id, behindWild, wild.Forward, 100), Is.True);
            bool sawBackstrike = false;
            foreach (EncounterEvent ev in e.Events)
            {
                if (ev.Kind == EncounterEventKind.Backstrike && ev.TargetId == wild.Id) sawBackstrike = true;
            }
            Assert.That(sawBackstrike, Is.True);
            Assert.That(wild.IsStaggered(100), Is.True);
            Assert.That(wild.StaggeredUntilMs, Is.EqualTo(100 + _balance.Stagger.DurationMs));

            // Backstrike Elite -> 50% stagger duration.
            float3 behindElite = elite.Position - elite.Forward * 1.5f;
            Assert.That(e.TryPlayerCast(0, elite.Id, behindElite, elite.Forward, 5000), Is.True);
            Assert.That(elite.IsStaggered(5000), Is.True);
            Assert.That(elite.StaggeredUntilMs, Is.EqualTo(5000 + _balance.Stagger.DurationMs / 2));

            // Backstrike Boss -> 50% stagger gauge buildup (not staggered immediately).
            float3 behindBoss = boss.Position - boss.Forward * 1.5f;
            Assert.That(e.TryPlayerCast(0, boss.Id, behindBoss, boss.Forward, 10000), Is.True);
            Assert.That(boss.IsStaggered(10000), Is.False);
            Assert.That(e.UnitStaggerFraction(boss.Id, 10000), Is.GreaterThanOrEqualTo(0.49f));
        }

        [Test]
        public void Trainer_alert_and_battle_ring_activate_and_clear_with_battle()
        {
            MoveDef m = MakeMove("tm", 20);
            CreatureDef d = MakeCreature("td", Habit.Tolerant, m);
            var e = new Encounter(_planet, _balance, new FlatSurface(), 31UL);
            var vitals = new PlayerVitals(_balance.Player);
            e.AttachPlayer(vitals, 100, 100);
            EncounterUnit mine = e.AddCreature(EncounterSide.Player, d, null, AtMeters(0f), 20);
            e.Field(mine.Id, AtMeters(0f), false, 0);

            int tid = e.RegisterTrainer();
            EncounterUnit tr = e.AddTrainerCreature(d, null, AtMeters(10f), 20, tid, 0);
            float3 trainerPos = tr.Position;
            // AtMeters(m) advances along +X from (0,1,0), so facing Feet(4f) from 10 m means -X.
            float3 trainerFwd = -new float3(1f, 0f, 0f);

            // Step alert with exposed player inside outer range.
            AlertState st = e.StepTrainerAlert(tid, trainerPos, trainerFwd, Feet(4f), 8000, 500);
            Assert.That(st, Is.EqualTo(AlertState.Suspicious));

            Assert.That(e.ActiveBattleRing.IsActive, Is.False);
            Assert.That(e.StartTrainerBattle(tid), Is.True);
            Assert.That(e.ActiveBattleRing.IsActive, Is.True);
            Assert.That(e.ActiveBattleRing.RadiusM, Is.EqualTo(_balance.StealthEncounter.BattleRingRadiusM));
            Assert.That(e.ActiveBattleRing.Contains(_planet, Feet(5f)), Is.True);
            Assert.That(e.ActiveBattleRing.Contains(_planet, Feet(100f)), Is.False);

            e.CancelTrainerBattle(tid, 0);
            Assert.That(e.ActiveBattleRing.IsActive, Is.False);
        }

        [Test]
        public void AlertRules_and_BattleRing_enforce_contracts()
        {
            Assert.Throws<ContractException>(() => AlertRules.StateFor(-1, _balance.StealthEncounter));
            Assert.Throws<ContractException>(() => AlertRules.IsInsideVisionCone(_planet, float3.zero, float3.zero, float3.zero, 0));
            Assert.Throws<ContractException>(() => AlertRules.IsBackstrikeAngle(_planet, float3.zero, float3.zero, float3.zero, 181));
            Assert.Throws<ContractException>(() => new BattleRing(float3.zero, 10f));
            Assert.Throws<ContractException>(() => new BattleRing(AtMeters(0f), 0f));
        }
    }
}
