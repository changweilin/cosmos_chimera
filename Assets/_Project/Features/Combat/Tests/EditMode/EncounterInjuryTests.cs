using System.Collections.Generic;
using System.IO;
using Cosmimera.GameData;
using Cosmimera.Planet;
using Cosmimera.WorldGen;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Combat.Tests
{
    // REQ: docs/design/planet-world.md#自然生物 — injured wild units start at −20 % HP; nothing else does.
    public sealed class EncounterInjuryTests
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
            TestWild.WithHabit(c, Habit.Tolerant).Set("line_" + id, CreatureStage.Juvenile, CreatureSizeClass.M, AiStyle.Charge,
                null, null, 0, new List<EvolutionMaterial>(), new int[10],
                new List<ElementValue> { new ElementValue(Element.Fire, 15) },
                new CreatureStats(78, 25, 25, 25, 25, 25), m, null, "{}", false);
            return c;
        }

        private static float3 AtMeters(float meters)
        {
            float a = meters / R;
            return math.normalize(new float3(math.sin(a), math.cos(a), 0f));
        }

        private static WildIndividual Injured(ulong key = 0)
            => TestWild.Individual(Habit.Tolerant, key).WithLook(new IndividualLook(1000, 0, InjuryMarks.Scar));

        private static int ExpectedInjuredHp(int maxHp)
            => System.Math.Max(1, (int)((long)maxHp * WildIndividual.InjuredStartHpPermille / 1000));

        [Test]
        public void Injured_wild_unit_starts_at_80_percent_hp_with_unchanged_max()
        {
            var e = new Encounter(_planet, _balance, new FlatSurface(), 1);
            CreatureDef def = Creature("w");
            EncounterUnit healthy = e.AddWild(def, null, AtMeters(0f), 20, TestWild.Individual(Habit.Tolerant, 1));
            EncounterUnit injured = e.AddWild(def, null, AtMeters(30f), 20, Injured(2));

            Assert.That(healthy.Combatant.Hp, Is.EqualTo(healthy.Combatant.MaxHp));
            Assert.That(injured.Combatant.MaxHp, Is.EqualTo(healthy.Combatant.MaxHp), "the injury lowers HP, not MaxHp");
            Assert.That(injured.Combatant.Hp, Is.EqualTo(ExpectedInjuredHp(injured.Combatant.MaxHp)));
            Assert.That(injured.Combatant.Hp, Is.LessThan(injured.Combatant.MaxHp));
        }

        [Test]
        public void Injured_wild_unit_in_a_confrontation_also_starts_wounded()
        {
            var e = new Encounter(_planet, _balance, new FlatSurface(), 1);
            int conf = e.RegisterConfrontation(ConfrontationKind.SameNiche, AtMeters(0f));
            EncounterUnit u = e.AddWildInConfrontation(Creature("c"), null, AtMeters(2f), 20, Injured(), conf, 0, 0);
            Assert.That(u.Combatant.Hp, Is.EqualTo(ExpectedInjuredHp(u.Combatant.MaxHp)));
        }

        [Test]
        public void Boss_never_starts_wounded_even_with_marked_individual()
        {
            var e = new Encounter(_planet, _balance, new FlatSurface(), 1);
            EncounterUnit boss = e.AddBoss(Creature("b"), null, AtMeters(0f), 20, Injured());
            Assert.That(boss.Combatant.Hp, Is.EqualTo(boss.Combatant.MaxHp));
        }

        [Test]
        public void Player_creature_starts_at_full_hp()
        {
            var e = new Encounter(_planet, _balance, new FlatSurface(), 1);
            EncounterUnit ally = e.AddCreature(EncounterSide.Player, Creature("p"), null, AtMeters(0f), 20);
            Assert.That(ally.Combatant.Hp, Is.EqualTo(ally.Combatant.MaxHp));
        }

        [Test]
        public void Level_change_keeps_the_injury_deficit()
        {
            var e = new Encounter(_planet, _balance, new FlatSurface(), 1);
            EncounterUnit u = e.AddWild(Creature("l"), null, AtMeters(0f), 10, Injured());
            int deficit = u.Combatant.MaxHp - u.Combatant.Hp;
            e.SetLevel(u.Id, 30);
            Assert.That(u.Combatant.MaxHp - u.Combatant.Hp, Is.EqualTo(deficit));
        }
    }
}
