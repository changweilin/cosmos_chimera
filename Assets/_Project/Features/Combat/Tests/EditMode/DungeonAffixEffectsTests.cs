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
    public sealed class DungeonAffixEffectsTests
    {
        private sealed class FlatSurface : IEncounterSurface
        {
            public float GroundAltitude(float3 direction) => 0f;
            public bool IsSea(float3 direction) => false;
            public bool IsBlocked(float3 direction, float clearanceM) => false;
        }

        private readonly List<Object> _created = new List<Object>();
        private CombatBalance _balance;
        private PlanetConfig _planet;

        [SetUp]
        public void SetUp()
        {
            _planet = new PlanetConfig(640f, float3.zero);
            _balance = CombatBalance.FromJson(File.ReadAllText(BalanceFixture.RepoPath("Data", "balance.json")));
        }

        [TearDown]
        public void TearDown()
        {
            foreach (Object o in _created)
            {
                if (o != null) Object.DestroyImmediate(o);
            }

            _created.Clear();
        }

        private CreatureDef MakeCreature(string id)
        {
            var m = ScriptableObject.CreateInstance<MoveDef>();
            _created.Add(m);
            m.SetId("bite_" + id);
            m.Set(Element.Fire, MoveKind.Damage, 40, null, 0, 0, 1500, 100, RangeClass.Melee, MoveShape.Front, 2000,
                MoveMovement.None, BurstOrigin.Caster);
            var c = ScriptableObject.CreateInstance<CreatureDef>();
            _created.Add(c);
            c.SetId(id);
            c.Set("line_" + id, CreatureStage.Adolescent, CreatureSizeClass.M, AiStyle.Charge, null, null, 0,
                new List<EvolutionMaterial>(), new int[10],
                new List<ElementValue> { new ElementValue(Element.Fire, 20) },
                new CreatureStats(90, 30, 30, 30, 30, 30), m, null, "{}", false);
            return c;
        }

        [Test]
        public void Every_elemental_surge_and_generic_affix_resolves()
        {
            string[] all =
            {
                "affix_metal_surge", "affix_wood_surge", "affix_water_surge", "affix_fire_surge",
                "affix_earth_surge", "affix_ice_surge", "affix_wind_surge", "affix_thunder_surge",
                "affix_light_surge", "affix_shadow_surge",
                "affix_frenzy", "affix_pack", "affix_fog", "affix_bounty",
            };

            foreach (string id in all)
            {
                Assert.That(DungeonAffixEffects.TryResolve(id, out EffectSpec spec), Is.True, id);
                Assert.That(spec.IsInstant, Is.False, id);
                Assert.That(spec.MaxStacks, Is.GreaterThanOrEqualTo(1), id);
            }

            Assert.That(DungeonAffixEffects.TryResolve("affix_unknown", out _), Is.False);
            Assert.That(DungeonAffixEffects.TryResolve(null, out _), Is.False);
            Assert.That(DungeonAffixEffects.HasBounty(new[] { "affix_frenzy", "affix_bounty" }), Is.True);
            Assert.That(DungeonAffixEffects.HasBounty(new[] { "affix_frenzy" }), Is.False);
            Assert.Throws<ContractException>(() => DungeonAffixEffects.EffectsFor(null));
            Assert.Throws<ContractException>(() => DungeonAffixEffects.HasBounty(null));
        }

        [Test]
        public void Encounter_ApplyDungeonAffixes_installs_modifiers_on_elite_and_rejects_boss()
        {
            var encounter = new Encounter(_planet, _balance, new FlatSurface(), 11);
            CreatureDef def = MakeCreature("affix_test_mon");
            WildIndividual ind = TestWild.Individual(Habit.Tolerant, 42UL);

            EncounterUnit elite = encounter.AddElite(def, null, new float3(0f, 1f, 0f), 10, ind);
            int applied = encounter.ApplyDungeonAffixes(elite.Id, new[] { "affix_frenzy", "affix_fire_surge", "affix_fog" });
            Assert.That(applied, Is.EqualTo(3));

            var totals = new ModifierTotals();
            elite.Combatant.Book.Collect(0, elite.Combatant.Hp, elite.Combatant.MaxHp, totals);
            Assert.That(totals.MoveSpeedPercent, Is.EqualTo(DungeonAffixEffects.FrenzyMoveSpeedPercent));
            Assert.That(totals.CdPercent(Element.Fire), Is.EqualTo(DungeonAffixEffects.SurgeCdModPercent));
            Assert.That(totals.EvasionPercent, Is.EqualTo(DungeonAffixEffects.FogEvasionPercent));

            EncounterUnit boss = encounter.AddBoss(def, null, new float3(0f, 0f, 1f), 15, ind);
            Assert.Throws<ContractException>(() => encounter.ApplyDungeonAffixes(boss.Id, new[] { "affix_frenzy" }));
            Assert.Throws<ContractException>(() => encounter.ApplyDungeonAffixes(-1, new[] { "affix_frenzy" }));
            Assert.Throws<ContractException>(() => encounter.ApplyDungeonAffixes(elite.Id, null));
        }
    }
}
