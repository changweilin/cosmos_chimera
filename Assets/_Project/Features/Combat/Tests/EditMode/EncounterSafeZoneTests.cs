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
    // REQ: docs/design/planet-world.md#聚落安全區 — wilds cannot chase into settlements, and player/creatures take
    // no wild or environmental damage inside them (while trainer battles and PvP still proceed).
    public sealed class EncounterSafeZoneTests
    {
        private sealed class FlatSurface : IEncounterSurface
        {
            public float GroundAltitude(float3 direction) => 0f;

            public bool IsSea(float3 direction) => false;

            public bool IsBlocked(float3 direction, float clearanceM) => false;
        }

        private sealed class ListIndex : IDestructibleIndex
        {
            public readonly List<DestructibleCandidate> Items = new List<DestructibleCandidate>();

            public float MaxHitRadiusM => 1f;

            public void Query(float3 worldPoint, float radiusM, List<DestructibleCandidate> into)
            {
                foreach (DestructibleCandidate c in Items)
                {
                    if (math.distance(c.Center, worldPoint) <= radiusM) into.Add(c);
                }
            }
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

        private static bool InSettlement(float3 dir, float clearanceM) =>
            math.distance(math.normalize(dir), At(0f)) * R <= 15f + clearanceM;

        private MoveDef RangedBurst(string id)
        {
            var m = ScriptableObject.CreateInstance<MoveDef>();
            _created.Add(m);
            m.SetId(id);
            m.Set(Element.Fire, MoveKind.Damage, 60, null, 0, 0, 500, 100, RangeClass.Long, MoveShape.Burst, 18000,
                MoveMovement.None, BurstOrigin.Target);
            return m;
        }

        private CreatureDef Creature(string id, Habit habit, MoveDef move = null)
        {
            var c = ScriptableObject.CreateInstance<CreatureDef>();
            _created.Add(c);
            c.SetId(id);
            TestWild.WithHabit(c, habit).Set("line_" + id, CreatureStage.Juvenile, CreatureSizeClass.M, AiStyle.Charge,
                null, null, 0, new List<EvolutionMaterial>(), new int[10],
                new List<ElementValue> { new ElementValue(Element.Fire, 15) },
                new CreatureStats(78, 35, 35, 25, 25, 25), move ?? RangedBurst("burst_" + id), null, "{}", false);
            return c;
        }

        [Test]
        public void Follower_waits_at_a_closed_route_and_resumes_when_it_reopens()
        {
            var e = new Encounter(_planet, _balance, new FlatSurface(), 5);
            bool closed = true;
            e.SetRouteWaypoint((from, to) => closed ? from : to);
            e.AttachPlayer(new PlayerVitals(new PlayerVitalsConfig(1000, 600, 400, 800)), 100, 100);
            EncounterUnit ally = e.AddCreature(EncounterSide.Player, Creature("follower", Habit.Tolerant), null, At(0f), 10);
            e.Field(ally.Id, At(0f), false, 0);
            float3 start = ally.Position;
            for (long t = Dt; t <= 1000; t += Dt) e.Tick(t, Dt, Feet(25f), Free, ally.Id);
            Assert.That(ally.Position, Is.EqualTo(start));
            closed = false;
            for (long t = 1000 + Dt; t <= 2000; t += Dt) e.Tick(t, Dt, Feet(25f), Free, ally.Id);
            Assert.That(math.distance(start, ally.Position), Is.GreaterThan(1f));
        }

        [Test]
        public void Party_creatures_head_for_the_route_waypoint_and_wilds_do_not()
        {
            // REQ: settlement-structures.md#城牆 — a follower aims at the gate a waypoint gives, not straight at the player.
            float3 gate = math.normalize(new float3(0f, math.cos(30f / R), math.sin(30f / R)));
            float AllySideways(bool routed)
            {
                var e = new Encounter(_planet, _balance, new FlatSurface(), 5);
                if (routed) e.SetRouteWaypoint((from, to) => gate);
                var vitals = new PlayerVitals(new PlayerVitalsConfig(1000, 600, 400, 800));
                e.AttachPlayer(vitals, 100, 100);
                EncounterUnit ally = e.AddCreature(EncounterSide.Player, Creature("follower", Habit.Tolerant), null, At(0f), 10);
                e.Field(ally.Id, At(0f), false, 0);
                for (long t = 50; t <= 1500; t += Dt)
                {
                    e.Tick(t, Dt, Feet(25f), Free, ally.Id);
                }

                return math.normalize(ally.Position).z * R;
            }

            Assert.That(AllySideways(false), Is.EqualTo(0f).Within(0.5f), "straight at the player");
            Assert.That(AllySideways(true), Is.GreaterThan(2f), "off toward the gate");
        }

        [Test]
        public void Engaged_wild_disengages_when_player_and_creature_enter_settlement()
        {
            var e = new Encounter(_planet, _balance, new FlatSurface(), 11);
            e.SetSettlementCheck(InSettlement);
            var vitals = new PlayerVitals(new PlayerVitalsConfig(1000, 600, 400, 800));
            e.AttachPlayer(vitals, 100, 100);

            EncounterUnit wild = e.AddWildT(Creature("wolf", Habit.Aggressive), null, At(26f), 10);
            EncounterUnit ally = e.AddCreature(EncounterSide.Player, Creature("buddy", Habit.Tolerant), null, At(22f), 10);
            e.Field(ally.Id, At(22f), false, 0);

            // Step outside settlement within wild territory (20 m) -> wild engages.
            e.Tick(50, Dt, Feet(22f), Free, ally.Id);
            Assert.That(wild.Engaged, Is.True);
            int playerHpBeforeRetreat = vitals.Hp;
            int allyHpBeforeRetreat = ally.Combatant.Hp;

            // Retreat inside the settlement (distance from wild ~21 m < DisengageRadiusM 40 m).
            e.Unfield(ally.Id);
            e.Field(ally.Id, At(5f), false, 50);
            float wildDistBefore = math.distance(wild.Position, At(0f) * R);
            e.Tick(100, Dt, Feet(5f), Free, ally.Id);
            Assert.That(wild.Engaged, Is.False, "retreating into settlement must immediately disengage wilds");
            Assert.That(InSettlement(wild.Position, wild.CollisionRadiusM), Is.False, "wild must stay outside settlement");

            // Subsequent ticks keep the wild disengaged and outside, dealing no further damage inside.
            for (long t = 150; t <= 1000; t += Dt)
            {
                e.Tick(t, Dt, Feet(5f), Free, ally.Id);
                Assert.That(wild.Engaged, Is.False);
                Assert.That(InSettlement(wild.Position, wild.CollisionRadiusM), Is.False);
            }

            Assert.That(vitals.Hp, Is.EqualTo(playerHpBeforeRetreat));
            Assert.That(ally.Combatant.Hp, Is.EqualTo(allyHpBeforeRetreat));
            Assert.That(wildDistBefore, Is.GreaterThan(0f));
        }

        [Test]
        public void Wild_outside_settlement_neither_aggros_nor_damages_inside_party()
        {
            var e = new Encounter(_planet, _balance, new FlatSurface(), 12);
            e.SetSettlementCheck(InSettlement);
            var vitals = new PlayerVitals(new PlayerVitalsConfig(1000, 600, 400, 800));
            e.AttachPlayer(vitals, 100, 100);

            EncounterUnit wild = e.AddWildT(Creature("apex", Habit.Dominant), null, At(18f), 15);
            EncounterUnit ally = e.AddCreature(EncounterSide.Player, Creature("ally", Habit.Tolerant), null, At(12f), 10);
            e.Field(ally.Id, At(12f), false, 0);

            for (long t = 50; t <= 2000; t += Dt)
            {
                e.Tick(t, Dt, Feet(10f), Free, ally.Id);
                Assert.That(wild.Engaged, Is.False);
            }

            Assert.That(vitals.Hp, Is.EqualTo(vitals.MaxHp));
            Assert.That(ally.Combatant.Hp, Is.EqualTo(ally.Combatant.MaxHp));

            // Even if provoked while the party is inside, wild AI cannot target or damage them inside the safe zone.
            e.Provoke(wild.Id);
            for (long t = 2050; t <= 3000; t += Dt)
            {
                e.Tick(t, Dt, Feet(10f), Free, ally.Id);
                Assert.That(wild.Engaged, Is.False);
            }

            Assert.That(vitals.Hp, Is.EqualTo(vitals.MaxHp));
            Assert.That(ally.Combatant.Hp, Is.EqualTo(ally.Combatant.MaxHp));
        }

        [Test]
        public void Lightning_deal_no_damage_inside_settlement()
        {
            var e = new Encounter(_planet, _balance, new FlatSurface(), 7);
            e.SetSettlementCheck(InSettlement);
            var vitals = new PlayerVitals(new PlayerVitalsConfig(1000, 600, 400, 800));
            e.AttachPlayer(vitals, 100, 100);
            e.AttachLightning(11UL, _ => 0, _ => At(0f), 1f, (d, t) => new int2(1000, 1000));

            EncounterUnit ally = e.AddCreature(EncounterSide.Player, Creature("ally", Habit.Tolerant), null, At(0f), 10);
            e.Field(ally.Id, At(0f), false, 0);

            bool landed = false;
            for (long now = Dt; now <= 6_000; now += Dt)
            {
                e.Tick(now, Dt, Feet(0f), Free, ally.Id);
                if (e.LandedStrikes.Count > 0) landed = true;
            }

            Assert.That(landed, Is.True, "lightning must land during test window");
            Assert.That(vitals.Hp, Is.EqualTo(vitals.MaxHp));
            Assert.That(ally.Combatant.Hp, Is.EqualTo(ally.Combatant.MaxHp));
        }

        [Test]
        public void Fire_and_blast_deal_no_damage_inside_settlement()
        {
            var none = new int[10];
            var kerosene = new Substance("kerosene", Element.Fire, Flammability.Blast, false, Brittleness.Never, 500, 800, 300, none);
            var wood = new Substance("wood", Element.Wood, Flammability.Slow, false, Brittleness.Never, 900, 900, 1000, none);
            var stone = new Substance("stone", Element.Earth, Flammability.None, false, Brittleness.Frozen, 900, 2500, 2000, none);
            Substance S(string id, Element el) => new Substance(id, el, Flammability.None, false, Brittleness.Never, 500, 900, 300, none);
            var ground = new[] { S("metal", Element.Metal), wood, S("pectin", Element.Water), S("charcoal", Element.Fire), stone,
                S("ice", Element.Ice), S("cloth", Element.Wind), S("chip", Element.Thunder), null, null };
            var buildings = new Composition[EnvMaterials.BuildingMaterialCount];
            for (int i = 0; i < buildings.Length; i++) buildings[i] = Composition.Of(stone);
            var env = new EnvMaterials(100, 250, 150, 5000, 200, 150, 200, new VolumeChance(1000, 0, 1000),
                new VolumeChance(0, 0, 0), 30, 500, buildings, ground, stone);

            var e = new Encounter(_planet, _balance, new FlatSurface(), 7);
            e.SetSettlementCheck(InSettlement);
            var vitals = new PlayerVitals(new PlayerVitalsConfig(1000, 600, 400, 800));
            e.AttachPlayer(vitals, 100, 100);
            var index = new ListIndex();
            var table = new DestructibleTable(env);
            e.AttachDestructibles(table, index, d => false);
            e.SetFireEnvironment(5, (d, t) => int2.zero, (d, t) => 0);

            var c = new DestructibleCandidate(1L, _planet.ToWorld(At(1f), 0.5f), 0.5f, Composition.Of(kerosene), 100_000);
            var w = new DestructibleCandidate(2L, _planet.ToWorld(At(2f), 0.5f), 0.5f, Composition.Of(wood), 100_000);
            index.Items.Add(c);
            index.Items.Add(w);
            table.Ignite(table.Register(w.Id, w.Composition, w.VolumeL, w.Center), 0);

            EncounterUnit ally = e.AddCreature(EncounterSide.Player, Creature("ally", Habit.Tolerant), null, At(1.5f), 10);
            e.Field(ally.Id, At(1.5f), false, 0);

            bool blasted = false;
            for (long now = Dt; now <= 4_000; now += Dt)
            {
                e.Tick(now, Dt, Feet(1.5f), Free, ally.Id);
                foreach (ObjectEvent oe in e.ObjectEvents)
                {
                    if ((oe.Reactions & ObjectReaction.Blasted) != 0) blasted = true;
                }
            }

            Assert.That(blasted, Is.True, "kerosene must blast during test");
            Assert.That(vitals.Hp, Is.EqualTo(vitals.MaxHp));
            Assert.That(ally.Combatant.Hp, Is.EqualTo(ally.Combatant.MaxHp));
        }

        [Test]
        public void Quake_cracks_bombs_and_lava_deal_no_damage_or_launch_inside_settlement()
        {
            const ulong seed = 21UL;
            var e = new Encounter(_planet, _balance, new FlatSurface(), 7);
            e.SetSettlementCheck(InSettlement);
            var vitals = new PlayerVitals(new PlayerVitalsConfig(1000, 600, 400, 800));
            e.AttachPlayer(vitals, 100, 100);
            e.AttachQuakes(seed, _ => 0, _ => At(0f), 10f, true, _ => true);

            EncounterUnit ally = e.AddCreature(EncounterSide.Player, Creature("ally", Habit.Tolerant), null, At(0f), 10);
            e.Field(ally.Id, At(0f), false, 0);

            QuakeSchedule.Timing(seed, 0, 0, true, out long start, out _, out _);
            e.Tick(start - 500, Dt, Feet(0f), Free, ally.Id);
            Assert.That(e.Quakes.Count, Is.EqualTo(1));
            Quake q = e.Quakes[0];
            float3 crackPos = _planet.ToWorld(q.Cracks[0].Center, 0f);
            e.Unfield(ally.Id);
            e.Field(ally.Id, q.Cracks[0].Center, false, start - 500);

            for (long now = start - 500 + Dt; now <= q.EruptEndMs + 1000; now += Dt)
            {
                e.Tick(now, Dt, crackPos, Free, ally.Id);
                Assert.That(e.PlayerLaunchDirection, Is.EqualTo(float3.zero));
            }

            Assert.That(vitals.Hp, Is.EqualTo(vitals.MaxHp));
            Assert.That(ally.Combatant.Hp, Is.EqualTo(ally.Combatant.MaxHp));
        }

        [Test]
        public void Trainer_battle_inside_settlement_still_deals_damage()
        {
            var e = new Encounter(_planet, _balance, new FlatSurface(), 13);
            e.SetSettlementCheck(InSettlement);
            var vitals = new PlayerVitals(new PlayerVitalsConfig(1000, 600, 400, 800));
            e.AttachPlayer(vitals, 100, 100);

            int trainerId = e.RegisterTrainer();
            EncounterUnit foe = e.AddTrainerCreature(Creature("rival_mon", Habit.Tolerant), null, At(2f), 15, trainerId, 0);
            EncounterUnit ally = e.AddCreature(EncounterSide.Player, Creature("ally", Habit.Tolerant), null, At(0f), 5);
            e.Field(ally.Id, At(0f), false, 0);
            Assert.That(e.StartTrainerBattle(trainerId), Is.True);

            for (long now = Dt; now <= 3_000 && ally.Combatant.Hp == ally.Combatant.MaxHp; now += Dt)
            {
                e.Tick(now, Dt, Feet(0f), new AiCommand(AiCommandKind.Follow, CombatAi.NoTarget), ally.Id);
            }

            Assert.That(ally.Combatant.Hp, Is.LessThan(ally.Combatant.MaxHp),
                "scripted trainer duels must still deal damage inside settlements");
            Assert.That(foe.IsActive, Is.True);
        }
    }
}
