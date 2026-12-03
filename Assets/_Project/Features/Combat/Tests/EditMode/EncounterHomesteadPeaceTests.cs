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
    public sealed class EncounterHomesteadPeaceTests
    {
        private sealed class FlatSurface : IEncounterSurface
        {
            public float GroundAltitude(float3 direction) => 0f;
            public bool IsSea(float3 direction) => false;
            public bool IsBlocked(float3 direction, float clearanceM) => false;
        }

        private const float R = 640f;
        private const int Dt = 50;
        private static readonly AiCommand Free = new AiCommand(AiCommandKind.Free, CombatAi.NoTarget);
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

        private static float3 At(float alongM) =>
            math.normalize(new float3(math.sin(alongM / R), math.cos(alongM / R), 0f));

        private float3 Feet(float alongM) => _planet.ToWorld(At(alongM), 0f);

        private CreatureDef AggressiveCreature(string id)
        {
            var move = ScriptableObject.CreateInstance<MoveDef>();
            _created.Add(move);
            move.SetId("burst_" + id);
            move.Set(Element.Fire, MoveKind.Damage, 60, null, 0, 0, 500, 100, RangeClass.Long, MoveShape.Burst, 18000,
                MoveMovement.None, BurstOrigin.Target);

            var c = ScriptableObject.CreateInstance<CreatureDef>();
            _created.Add(c);
            c.SetId(id);
            TestWild.WithHabit(c, Habit.Aggressive).Set("line_" + id, CreatureStage.Juvenile, CreatureSizeClass.M, AiStyle.Charge,
                null, null, 0, new List<EvolutionMaterial>(), new int[10],
                new List<ElementValue> { new ElementValue(Element.Fire, 15) },
                new CreatureStats(78, 35, 35, 25, 25, 25), move, null, "{}", false);
            return c;
        }

        [Test]
        public void Suppressing_proactive_aggro_stops_wild_proximity_attacks_but_allows_provoke_and_restores_when_cleared()
        {
            var e = new Encounter(_planet, _balance, new FlatSurface(), 77);
            var vitals = new PlayerVitals(new PlayerVitalsConfig(1000, 600, 400, 800));
            e.AttachPlayer(vitals, 100, 100);

            EncounterUnit wild = e.AddWildT(AggressiveCreature("wolf"), null, At(4f), 10);
            EncounterUnit ally = e.AddCreature(EncounterSide.Player, AggressiveCreature("ally"), null, At(0f), 10);
            e.Field(ally.Id, At(0f), false, 0);

            // Guardian BOSS stationed -> suppress proactive aggro.
            e.SetWildProactiveAggroSuppressed(true);
            Assert.That(e.WildProactiveAggroSuppressed, Is.True);

            for (long t = 50; t <= 1000; t += Dt)
            {
                e.Tick(t, Dt, Feet(0f), Free, ally.Id);
            }
            Assert.That(wild.Engaged, Is.False, "Aggressive wild within 4 m must not proactively aggro while suppressed");

            // Manual Provoke still starts combat even while peaceful.
            e.Provoke(wild.Id);
            e.Tick(1050, Dt, Feet(0f), Free, ally.Id);
            Assert.That(wild.Engaged, Is.True, "Manually provoked wild must still engage");

            // Reset with second wild and withdraw Guardian BOSS -> proactive aggro immediately returns.
            EncounterUnit wild2 = e.AddWildT(AggressiveCreature("wolf2"), null, At(5f), 10);
            e.SetWildProactiveAggroSuppressed(false);
            Assert.That(e.WildProactiveAggroSuppressed, Is.False);
            e.Tick(1100, Dt, Feet(0f), Free, ally.Id);
            Assert.That(wild2.Engaged, Is.True, "Restoring aggro must let nearby aggressive wilds engage");
        }
    }
}
