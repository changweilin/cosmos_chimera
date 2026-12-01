using System.Collections.Generic;
using System.IO;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using Cosmimera.Planet;
using Cosmimera.WorldGen;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Combat.Tests
{
    // REQ: docs/design/creature-ecology.md#晝夜活動性 — hide / return-home of wild units.
    public sealed class EncounterWildPresenceTests
    {
        private sealed class FlatSurface : IEncounterSurface
        {
            public float GroundAltitude(float3 direction) => 0f;

            public bool IsSea(float3 direction) => false;

            public bool IsBlocked(float3 direction, float clearanceM) => false;
        }

        private const float R = 640f;
        private const int Dt = 50;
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
            foreach (Object o in _created)
            {
                Object.DestroyImmediate(o);
            }

            _created.Clear();
        }

        private CreatureDef Creature(string id)
        {
            var m = ScriptableObject.CreateInstance<MoveDef>();
            _created.Add(m);
            m.SetId("bite_" + id);
            m.Set(Element.Fire, MoveKind.Damage, 40, null, 0, 0, 1500, 100, RangeClass.Melee, MoveShape.Front, 2000,
                MoveMovement.None, BurstOrigin.Caster);
            var c = ScriptableObject.CreateInstance<CreatureDef>();
            _created.Add(c);
            c.SetId(id);
            TestWild.WithHabit(c, Habit.Tolerant).Set("line_" + id, CreatureStage.Juvenile, CreatureSizeClass.M,
                AiStyle.Charge, null, null, 0, new List<EvolutionMaterial>(), new int[10],
                new List<ElementValue> { new ElementValue(Element.Fire, 15) }, new CreatureStats(78, 25, 25, 25, 25, 25), m,
                null, "{}", false);
            return c;
        }

        private static float3 AtMeters(float meters)
        {
            float a = meters / R;
            return math.normalize(new float3(math.sin(a), math.cos(a), 0f));
        }

        private float3 FarPlayer => _planet.ToWorld(AtMeters(300f), 0f);

        private (Encounter, EncounterUnit) Lone()
        {
            var e = new Encounter(_planet, _balance, new FlatSurface(), 1);
            EncounterUnit wild = e.AddWildT(Creature("w"), null, AtMeters(0f), 10);
            return (e, wild);
        }

        [Test]
        public void Hide_takes_the_unit_off_the_map_and_return_puts_it_at_home()
        {
            (Encounter e, EncounterUnit wild) = Lone();
            float3 home = wild.Home;
            long now = 1000;
            for (int i = 0; i < 200; i++, now += Dt)
            {
                e.Tick(now, Dt, FarPlayer, Free, CombatAi.NoTarget);
            }

            Assert.That(math.distance(wild.Position, home), Is.GreaterThan(0.5f), "fixture: it wandered off home first");
            e.Hide(wild.Id);
            Assert.That(wild.IsHidden, Is.True);
            Assert.That(wild.IsActive, Is.False, "not targetable while hidden");
            float3 hiddenAt = wild.Position;
            for (int i = 0; i < 100; i++, now += Dt)
            {
                e.Tick(now, Dt, FarPlayer, Free, CombatAi.NoTarget);
            }

            Assert.That(wild.Position, Is.EqualTo(hiddenAt), "a hidden unit does not wander");
            Assert.That(e.IsInCombat(wild.Id), Is.False);

            e.ReturnHome(wild.Id);
            Assert.That(wild.IsHidden, Is.False);
            Assert.That(wild.IsActive, Is.True);
            Assert.That(wild.Position, Is.EqualTo(home));
            for (int i = 0; i < 200; i++, now += Dt)
            {
                e.Tick(now, Dt, FarPlayer, Free, CombatAi.NoTarget);
            }

            Assert.That(math.distance(wild.Position, home), Is.GreaterThan(0f), "it wanders again after returning");
        }

        [Test]
        public void A_fighting_unit_cannot_hide()
        {
            (Encounter e, EncounterUnit wild) = Lone();
            e.Provoke(wild.Id);
            Assert.That(e.IsInCombat(wild.Id), Is.True);
            Assert.Throws<ContractException>(() => e.Hide(wild.Id));
            Assert.That(wild.IsHidden, Is.False);
        }

        [Test]
        public void Preconditions()
        {
            var e = new Encounter(_planet, _balance, new FlatSurface(), 1);
            EncounterUnit boss = e.AddBossT(Creature("b"), null, AtMeters(0f), 10);
            EncounterUnit wild = e.AddWildT(Creature("w"), null, AtMeters(40f), 10);
            Assert.Throws<ContractException>(() => e.Hide(boss.Id), "a boss is always present");
            Assert.Throws<ContractException>(() => e.ReturnHome(wild.Id), "only a hidden unit returns");
            e.Hide(wild.Id);
            Assert.Throws<ContractException>(() => e.Hide(wild.Id), "already hidden");
            Assert.Throws<ContractException>(() => e.Restore(wild.Id), "hidden units come back through ReturnHome");
        }
    }
}
