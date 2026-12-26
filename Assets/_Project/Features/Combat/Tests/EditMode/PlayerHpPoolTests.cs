using System.Collections.Generic;
using System.IO;
using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Cosmimera.GameData;
using Cosmimera.Planet;
using Cosmimera.WorldGen;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Combat.Tests
{
    public sealed class PlayerHpPoolTests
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
                    if (math.distance(c.Center, worldPoint) <= radiusM)
                    {
                        into.Add(c);
                    }
                }
            }
        }

        private const float R = 640f;
        private const int Dt = 50;
        private static readonly AiCommand Free = new AiCommand(AiCommandKind.Free, CombatAi.NoTarget);
        private static readonly int[] None = new int[10];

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

        private float3 Dir(float alongM, float sideM = 0f) =>
            math.normalize(new float3(math.sin(alongM / R), math.cos(alongM / R), sideM / R));

        private MoveDef MakeMove(string id, Element elem, int power, int cooldownMs, int selfCostHpPercent = 0)
        {
            var m = ScriptableObject.CreateInstance<MoveDef>();
            _created.Add(m);
            m.SetId(id);
            m.Set(elem, MoveKind.Damage, power, null, 0, 0, cooldownMs, 100, RangeClass.Melee, MoveShape.Front, 5000,
                MoveMovement.None, BurstOrigin.Caster);
            if (selfCostHpPercent > 0)
            {
                m.SetExtended(100, selfCostHpPercent, new List<EffectDef>(), 0);
            }

            return m;
        }

        private CreatureDef MakeCreature(string id, int hp, int speed, int atk, MoveDef sig, Habit habit = Habit.Tolerant, AiStyle aiStyle = AiStyle.Hold, TraitDef trait = null)
        {
            var c = ScriptableObject.CreateInstance<CreatureDef>();
            _created.Add(c);
            c.SetId(id);
            TestWild.WithHabit(c, habit).Set("line_" + id, CreatureStage.Juvenile, CreatureSizeClass.M, aiStyle, null, null, 0,
                new List<EvolutionMaterial>(), new int[10], new List<ElementValue> { new ElementValue(Element.Fire, 20) },
                new CreatureStats(hp, speed, atk, atk, 50, 50), sig, trait, "{}", false);
            return c;
        }

        private static EnvMaterials MakeEnvMaterials()
        {
            Substance S(string id, Element e) => new Substance(id, e, Flammability.None, false, Brittleness.Never, 500, 900, 300, None);
            var stone = new Substance("stone", Element.Earth, Flammability.None, false, Brittleness.Frozen, 900, 2500, 2000, None);
            var wood = new Substance("wood", Element.Wood, Flammability.Slow, false, Brittleness.Never, 900, 900, 1000, None);
            var ground = new[] { S("metal", Element.Metal), wood, S("pectin", Element.Water), S("charcoal", Element.Fire), stone,
                S("ice", Element.Ice), S("cloth", Element.Wind), S("chip", Element.Thunder), null, null };
            var buildings = new Composition[EnvMaterials.BuildingMaterialCount];
            for (int i = 0; i < buildings.Length; i++) buildings[i] = Composition.Of(stone);
            return new EnvMaterials(100, 250, 150, 5000, 200, 150, 200, new VolumeChance(1000, 0, 1000),
                new VolumeChance(0, 0, 0), 30, 500, buildings, ground, stone);
        }

        [Test]
        public void Pooled_vitals_sum_pool_creatures_including_reserves()
        {
            var enc = new Encounter(_planet, _balance, new FlatSurface(), 11);
            MoveDef m = MakeMove("m", Element.Fire, 100, 1000);
            EncounterUnit u0 = enc.AddCreature(EncounterSide.Player, MakeCreature("c0", 120, 100, 100, m), null, Dir(0f), 10);
            EncounterUnit u1 = enc.AddCreature(EncounterSide.Player, MakeCreature("c1", 180, 100, 100, m), null, Dir(1f), 12);
            EncounterUnit u2 = enc.AddCreature(EncounterSide.Player, MakeCreature("c2", 240, 100, 100, m), null, Dir(2f), 15);
            EncounterUnit uOut = enc.AddCreature(EncounterSide.Player, MakeCreature("c3", 300, 100, 100, m), null, Dir(3f), 20);
            enc.Field(u0.Id, Dir(0f), false, 0);
            enc.Field(u1.Id, Dir(1f), false, 0);

            var vitals = new PlayerVitals(_balance.Player);
            enc.AttachPlayer(vitals, 100, 100);
            enc.SetPlayerHpPool(new[] { u0.Id, u1.Id, u2.Id });

            int expected = u0.Combatant.MaxHp + u1.Combatant.MaxHp + u2.Combatant.MaxHp;
            Assert.That(vitals.IsHpPooled, Is.True);
            Assert.That(vitals.MaxHp, Is.EqualTo(expected));
            Assert.That(vitals.Hp, Is.EqualTo(expected));
            Assert.That(uOut.Combatant.MaxHp, Is.GreaterThan(0));
            Assert.That(vitals.MaxHp, Is.Not.EqualTo(expected + uOut.Combatant.MaxHp));
        }

        [Test]
        public void Direct_hit_on_pool_creature_reduces_player_hp()
        {
            var enc = new Encounter(_planet, _balance, new FlatSurface(), 12);
            MoveDef m = MakeMove("m", Element.Fire, 100, 1000);
            EncounterUnit u0 = enc.AddCreature(EncounterSide.Player, MakeCreature("c0", 150, 100, 100, m), null, Dir(0f), 10);
            EncounterUnit u1 = enc.AddCreature(EncounterSide.Player, MakeCreature("c1", 150, 100, 100, m), null, Dir(1f), 10);
            enc.Field(u0.Id, Dir(0f), false, 0);

            var vitals = new PlayerVitals(_balance.Player);
            enc.AttachPlayer(vitals, 100, 100);
            enc.SetPlayerHpPool(new[] { u0.Id, u1.Id });

            int before = vitals.Hp;
            int dealt = u0.Combatant.ApplyDirectDamage(25, 100);
            Assert.That(dealt, Is.EqualTo(25));
            Assert.That(vitals.Hp, Is.EqualTo(before - 25));
        }

        [Test]
        public void ApplyDamage_and_wild_tick_attack_damage_only_selected_unit()
        {
            var enc = new Encounter(_planet, _balance, new FlatSurface(), 13);
            MoveDef m = MakeMove("m", Element.Fire, 120, 500);
            EncounterUnit u0 = enc.AddCreature(EncounterSide.Player, MakeCreature("c0", 200, 100, 100, m), null, Dir(-50f), 15);
            EncounterUnit u1 = enc.AddCreature(EncounterSide.Player, MakeCreature("c1", 200, 100, 100, m), null, Dir(-52f), 15);
            EncounterUnit u2 = enc.AddCreature(EncounterSide.Player, MakeCreature("c2", 200, 100, 100, m), null, Dir(-54f), 15);
            enc.Field(u0.Id, Dir(-50f), false, 0);
            enc.Field(u1.Id, Dir(-52f), false, 0);

            EncounterUnit wild = enc.AddWildT(MakeCreature("wild", 300, 150, 140, m, Habit.Dominant, AiStyle.Charge),
                null, Dir(0f), 20);

            var vitals = new PlayerVitals(_balance.Player);
            enc.AttachPlayer(vitals, 100, 100);
            enc.SetPlayerHpPool(new[] { u0.Id, u1.Id, u2.Id });
            Assert.That(enc.PlayerSelectedUnitId, Is.EqualTo(u0.Id));

            int dealtDirect = vitals.ApplyDamage(15, 50);
            Assert.That(dealtDirect, Is.EqualTo(15));
            Assert.That(u0.Combatant.Hp, Is.EqualTo(u0.Combatant.MaxHp - 15));
            Assert.That(u1.Combatant.Hp, Is.EqualTo(u1.Combatant.MaxHp));
            Assert.That(u2.Combatant.Hp, Is.EqualTo(u2.Combatant.MaxHp));

            int hpBeforeWild = u0.Combatant.Hp;
            bool hitPlayer = false;
            for (long t = 100; t <= 4000 && !hitPlayer; t += Dt)
            {
                enc.Tick(t, Dt, _planet.ToWorld(Dir(2f), 0f), Free, CombatAi.NoTarget);
                for (int i = 0; i < enc.Events.Count; i++)
                {
                    if (enc.Events[i].Kind == EncounterEventKind.Hit &&
                        enc.Events[i].SourceId == wild.Id &&
                        enc.Events[i].TargetId == Encounter.PlayerCharacterId &&
                        enc.Events[i].Amount > 0)
                    {
                        hitPlayer = true;
                        break;
                    }
                }
            }

            Assert.That(hitPlayer, Is.True, "wild charger must land a hit on the player");
            Assert.That(u0.Combatant.Hp, Is.LessThan(hpBeforeWild));
            Assert.That(u1.Combatant.Hp, Is.EqualTo(u1.Combatant.MaxHp));
            Assert.That(u2.Combatant.Hp, Is.EqualTo(u2.Combatant.MaxHp));
            Assert.That(vitals.Hp, Is.EqualTo(u0.Combatant.Hp + u1.Combatant.Hp + u2.Combatant.Hp));
        }

        [Test]
        public void Overflow_damage_is_discarded_and_selection_advances_fielded_first()
        {
            var enc = new Encounter(_planet, _balance, new FlatSurface(), 14);
            MoveDef m = MakeMove("m", Element.Fire, 100, 1000);
            EncounterUnit u0 = enc.AddCreature(EncounterSide.Player, MakeCreature("c0", 100, 100, 100, m), null, Dir(0f), 10);
            EncounterUnit u1 = enc.AddCreature(EncounterSide.Player, MakeCreature("c1", 100, 100, 100, m), null, Dir(1f), 10);
            EncounterUnit u2 = enc.AddCreature(EncounterSide.Player, MakeCreature("c2", 100, 100, 100, m), null, Dir(2f), 10);
            enc.Field(u0.Id, Dir(0f), false, 0);
            enc.Field(u1.Id, Dir(1f), false, 0);

            var vitals = new PlayerVitals(_balance.Player);
            enc.AttachPlayer(vitals, 100, 100);
            enc.SetPlayerHpPool(new[] { u0.Id, u1.Id, u2.Id });

            vitals.ApplyDamage(u0.Combatant.MaxHp - 10, 10);
            Assert.That(u0.Combatant.Hp, Is.EqualTo(10));

            int dealt = vitals.ApplyDamage(100, 20);
            Assert.That(dealt, Is.EqualTo(10));
            Assert.That(u0.Combatant.Hp, Is.EqualTo(0));
            Assert.That(u1.Combatant.Hp, Is.EqualTo(u1.Combatant.MaxHp));
            Assert.That(u2.Combatant.Hp, Is.EqualTo(u2.Combatant.MaxHp));
            Assert.That(vitals.IsDowned, Is.False);
            Assert.That(enc.PlayerSelectedUnitId, Is.EqualTo(u1.Id), "fielded u1 is selected before reserve u2");

            int faintEvents = 0;
            for (int i = 0; i < enc.Events.Count; i++)
            {
                if (enc.Events[i].Kind == EncounterEventKind.Faint && enc.Events[i].TargetId == u0.Id)
                {
                    faintEvents++;
                }

                Assert.That(enc.Events[i].Kind, Is.Not.EqualTo(EncounterEventKind.PlayerDowned));
            }

            Assert.That(faintEvents, Is.EqualTo(1));

            vitals.ApplyDamage(u1.Combatant.MaxHp, 30);
            Assert.That(u1.Combatant.IsFainted, Is.True);
            Assert.That(enc.PlayerSelectedUnitId, Is.EqualTo(u2.Id), "falls back to living unfielded reserve");
        }

        [Test]
        public void PlayerDowned_fires_only_when_entire_pool_faints()
        {
            var enc = new Encounter(_planet, _balance, new FlatSurface(), 15);
            MoveDef m = MakeMove("m", Element.Fire, 200, 200);
            EncounterUnit u0 = enc.AddCreature(EncounterSide.Player, MakeCreature("c0", 100, 100, 100, m), null, Dir(-60f), 10);
            EncounterUnit u1 = enc.AddCreature(EncounterSide.Player, MakeCreature("c1", 100, 100, 100, m), null, Dir(-62f), 10);
            enc.Field(u0.Id, Dir(-60f), false, 0);

            EncounterUnit wild = enc.AddWildT(MakeCreature("wild", 300, 150, 200, m, Habit.Dominant, AiStyle.Charge),
                null, Dir(0f), 25);

            var vitals = new PlayerVitals(_balance.Player);
            enc.AttachPlayer(vitals, 50, 50);
            enc.SetPlayerHpPool(new[] { u0.Id, u1.Id });

            // Leave both units low so the wild hits faint u0 first, then u1.
            vitals.ApplyDamage(u0.Combatant.MaxHp - 1, 10);
            u1.Combatant.ApplyDirectDamage(u1.Combatant.MaxHp - 1, 10);

            int faints = 0;
            int downed = 0;
            for (long t = 50; t <= 5000 && downed == 0; t += Dt)
            {
                enc.Tick(t, Dt, _planet.ToWorld(Dir(2f), 0f), Free, CombatAi.NoTarget);
                for (int i = 0; i < enc.Events.Count; i++)
                {
                    if (enc.Events[i].Kind == EncounterEventKind.Faint) faints++;
                    if (enc.Events[i].Kind == EncounterEventKind.PlayerDowned) downed++;
                }

                if (u0.Combatant.IsFainted && !u1.Combatant.IsFainted)
                {
                    Assert.That(vitals.IsDowned, Is.False);
                    Assert.That(downed, Is.EqualTo(0));
                }
            }

            Assert.That(u0.Combatant.IsFainted, Is.True);
            Assert.That(u1.Combatant.IsFainted, Is.True);
            Assert.That(vitals.Hp, Is.EqualTo(0));
            Assert.That(vitals.IsDowned, Is.True);
            Assert.That(faints, Is.EqualTo(2));
            Assert.That(downed, Is.EqualTo(1));
        }

        [Test]
        public void Master_mode_routes_hits_and_self_cost_to_active_source_and_keeps_pooled_max_hp()
        {
            var enc = new Encounter(_planet, _balance, new FlatSurface(), 16);
            MoveDef costMove = MakeMove("cost", Element.Fire, 100, 1000, selfCostHpPercent: 20);
            MoveDef enemyMove = MakeMove("hit", Element.Fire, 150, 500);
            EncounterUnit u0 = enc.AddCreature(EncounterSide.Player, MakeCreature("c0", 120, 100, 100, costMove), null, Dir(0f), 15);
            EncounterUnit u1 = enc.AddCreature(EncounterSide.Player, MakeCreature("c1", 180, 100, 100, costMove), null, Dir(1f), 15);
            EncounterUnit u2 = enc.AddCreature(EncounterSide.Player, MakeCreature("c2", 200, 100, 100, costMove), null, Dir(2f), 15);
            enc.Field(u0.Id, Dir(0f), false, 0);
            enc.Field(u1.Id, Dir(1f), false, 0);

            var vitals = new PlayerVitals(_balance.Player);
            enc.AttachPlayer(vitals, 100, 100);
            enc.SetPlayerHpPool(new[] { u0.Id, u1.Id, u2.Id });
            int pooledMax = vitals.MaxHp;

            enc.SetPlayerMasterMode(true);
            Assert.That(vitals.MaxHp, Is.EqualTo(pooledMax), "SetPlayerMasterMode must not overwrite pooled MaxHp");

            Assert.That(enc.TrySwitchPlayerMoveSet(u1.Id, 100), Is.True);
            Assert.That(enc.PlayerSelectedUnitId, Is.EqualTo(u1.Id));

            EncounterUnit wild = enc.AddWildT(MakeCreature("w", 300, 100, 140, enemyMove), null, Dir(2f), 15);
            int u1BeforeCast = u1.Combatant.Hp;
            int expectedCost = EffectMath.HealAmount(u1.Combatant.MaxHp, 20);
            Assert.That(enc.TryPlayerCast(0, wild.Id, _planet.ToWorld(Dir(0f), 0f), new float3(1f, 0f, 0f), 150), Is.True);
            Assert.That(u1.Combatant.Hp, Is.EqualTo(u1BeforeCast - expectedCost));
            Assert.That(u0.Combatant.Hp, Is.EqualTo(u0.Combatant.MaxHp));

            var attacker = new Combatant(_balance.Stats, _balance.Effects, new CreatureStats(100, 100, 80, 80, 50, 50),
                new int[10], new int[10], new EffectBook(), 1);
            var castMove = new CastMove("hit", Element.Fire, MoveKind.Damage, 20, 100, 500, false, default, 0);
            Assert.That(attacker.BeginCast(0, castMove, 200, out CastContext ctx), Is.EqualTo(CastResult.Accepted));
            int u1BeforeHit = u1.Combatant.Hp;
            enc.HitPlayerMaster(wild.Id, 0, ctx, 200);
            Assert.That(u1.Combatant.Hp, Is.LessThan(u1BeforeHit));
            Assert.That(u1.Combatant.IsFainted, Is.False);
            Assert.That(u0.Combatant.Hp, Is.EqualTo(u0.Combatant.MaxHp));

            enc.Tick(250, Dt, _planet.ToWorld(Dir(-50f), 0f), Free, CombatAi.NoTarget);
            enc.Unfield(u0.Id);
            Assert.That(vitals.MaxHp, Is.EqualTo(pooledMax), "Unfield in master mode must keep full pool MaxHp");
        }

        [Test]
        public void Equipment_hp_bonus_applies_per_pool_unit_survives_rescale_and_clears_on_removal()
        {
            var enc = new Encounter(_planet, _balance, new FlatSurface(), 17);
            MoveDef m = MakeMove("m", Element.Fire, 100, 1000);
            EncounterUnit u0 = enc.AddCreature(EncounterSide.Player, MakeCreature("c0", 120, 100, 100, m), null, Dir(0f), 10);
            EncounterUnit u1 = enc.AddCreature(EncounterSide.Player, MakeCreature("c1", 150, 100, 100, m), null, Dir(1f), 10);
            EncounterUnit u2 = enc.AddCreature(EncounterSide.Player, MakeCreature("c2", 180, 100, 100, m), null, Dir(2f), 10);

            int raw0 = u0.Combatant.MaxHp;
            int raw1 = u1.Combatant.MaxHp;
            int raw2 = u2.Combatant.MaxHp;

            var vitals = new PlayerVitals(_balance.Player);
            enc.AttachPlayer(vitals, 100, 100);
            enc.SetPlayerEquipment(new EffectSpec[0], default, hpBonusPercent: 20, flatHp: 10);
            enc.SetPlayerHpPool(new[] { u0.Id, u1.Id });

            CreatureStats scaled0 = u0.Def.Stats.AtLevel(10);
            int expected0 = (int)((long)_balance.Stats.MaxHpFromPoints(scaled0.Hp + 10, _balance.Tuning.HpBaseFlat, LevelCurve.Ppm(10)) * 120L / 100L);
            Assert.That(u0.Combatant.MaxHp, Is.EqualTo(expected0));
            Assert.That(u0.Combatant.MaxHp, Is.GreaterThan(raw0));
            Assert.That(u1.Combatant.MaxHp, Is.GreaterThan(raw1));
            Assert.That(u2.Combatant.MaxHp, Is.EqualTo(raw2));
            Assert.That(vitals.MaxHp, Is.EqualTo(u0.Combatant.MaxHp + u1.Combatant.MaxHp));

            enc.SetLevel(u0.Id, 20);
            CreatureStats scaled20 = u0.Def.Stats.AtLevel(20);
            int expected0Lv20 = (int)((long)_balance.Stats.MaxHpFromPoints(scaled20.Hp + 10, _balance.Tuning.HpBaseFlat, LevelCurve.Ppm(20)) * 120L / 100L);
            Assert.That(u0.Combatant.MaxHp, Is.EqualTo(expected0Lv20));

            // Replace pool without u0: gear HP bonus is cleared from u0 and applied to u2.
            enc.SetPlayerHpPool(new[] { u1.Id, u2.Id });
            Assert.That(u0.Combatant.MaxHp, Is.EqualTo(_balance.Stats.MaxHpFromPoints(scaled20.Hp, _balance.Tuning.HpBaseFlat, LevelCurve.Ppm(20))));
            Assert.That(u2.Combatant.MaxHp, Is.GreaterThan(raw2));
        }

        [Test]
        public void Heal_targets_selected_unit_and_Revive_restores_entire_pool()
        {
            var enc = new Encounter(_planet, _balance, new FlatSurface(), 18);
            MoveDef m = MakeMove("m", Element.Fire, 100, 1000);
            EncounterUnit u0 = enc.AddCreature(EncounterSide.Player, MakeCreature("c0", 120, 100, 100, m), null, Dir(0f), 15);
            EncounterUnit u1 = enc.AddCreature(EncounterSide.Player, MakeCreature("c1", 120, 100, 100, m), null, Dir(1f), 15);
            enc.Field(u0.Id, Dir(0f), false, 0);

            var vitals = new PlayerVitals(_balance.Player);
            enc.AttachPlayer(vitals, 100, 100);
            enc.SetPlayerHpPool(new[] { u0.Id, u1.Id });

            vitals.ApplyDamage(120, 10);
            u1.Combatant.ApplyDirectDamage(40, 10);
            int u1DamagedHp = u1.Combatant.Hp;

            int healed = vitals.Heal(15, 20);
            Assert.That(healed, Is.EqualTo(15));
            Assert.That(u0.Combatant.Hp, Is.EqualTo(u0.Combatant.MaxHp - 105));
            Assert.That(u1.Combatant.Hp, Is.EqualTo(u1DamagedHp));

            int pctHealed = vitals.HealPercent(25, 30);
            Assert.That(pctHealed, Is.EqualTo(EffectMath.HealAmount(u0.Combatant.MaxHp, 25)));
            Assert.That(u1.Combatant.Hp, Is.EqualTo(u1DamagedHp));

            vitals.ApplyDamage(u0.Combatant.Hp, 40);
            Assert.That(u0.Combatant.IsFainted, Is.True);
            vitals.Revive(50);
            Assert.That(u0.Combatant.Hp, Is.EqualTo(u0.Combatant.MaxHp));
            Assert.That(u1.Combatant.Hp, Is.EqualTo(u1.Combatant.MaxHp));
            Assert.That(vitals.Hp, Is.EqualTo(vitals.MaxHp));
            Assert.That(vitals.IsDowned, Is.False);
        }

        [Test]
        public void Terrain_tick_bills_the_shared_owner_once_even_during_door_grace()
        {
            var enc = new Encounter(_planet, _balance, new FlatSurface(), 19);
            MoveDef move = MakeMove("m", Element.Fire, 100, 1000);
            var owner = enc.AddCreature(EncounterSide.Player, MakeCreature("owner", 250, 100, 100, move), null, Dir(0f), 50);
            enc.Field(owner.Id, Dir(0f), false, 0);
            var vitals = new PlayerVitals(_balance.Player);
            enc.AttachPlayer(vitals, 100, 100);
            enc.SetPlayerHpPool(new[] { owner.Id });
            Assert.That(AdvancedTerrainHazardRules.TryGetSpec("volcano", out var hazard), Is.True);
            enc.SetActiveAdvancedTerrainHazard(hazard);
            Assert.Throws<ContractException>(() => enc.BeginTerrainDoorGrace(-1));
            long period = hazard.TickIntervalSec * 1000L;
            float3 position = _planet.ToWorld(Dir(0f), 0f);
            int before = vitals.Hp;
            enc.Tick(period - Dt, Dt, position, Free, owner.Id);
            enc.BeginTerrainDoorGrace(period - Dt);
            enc.Tick(period, Dt, position, Free, owner.Id);
            int hits = 0;
            foreach (var hit in enc.Events)
            {
                if (hit.Kind != EncounterEventKind.WeatherHazard) continue;
                Assert.That(hit.TargetId, Is.EqualTo(owner.Id));
                Assert.That(hit.Amount, Is.Positive);
                Assert.That(before - vitals.Hp, Is.EqualTo(hit.Amount));
                hits++;
            }
            Assert.That(hits, Is.EqualTo(1));
            enc.SetActiveAdvancedTerrainHazard(null);
            enc.Tick(2 * period, Dt, position, Free, owner.Id);
            foreach (var hit in enc.Events)
                Assert.That(hit.Kind, Is.Not.EqualTo(EncounterEventKind.WeatherHazard));
        }

        [Test]
        public void Environment_permille_damage_uses_selected_unit_max_hp()
        {
            var enc = new Encounter(_planet, _balance, new FlatSurface(), 19);
            MoveDef m = MakeMove("m", Element.Fire, 100, 1000);
            EncounterUnit u0 = enc.AddCreature(EncounterSide.Player, MakeCreature("c0", 100, 100, 100, m), null, Dir(-80f), 5);
            EncounterUnit u1 = enc.AddCreature(EncounterSide.Player, MakeCreature("c1", 250, 100, 100, m), null, Dir(-82f), 50);
            enc.Field(u0.Id, Dir(-80f), false, 0);

            var vitals = new PlayerVitals(_balance.Player);
            enc.AttachPlayer(vitals, 100, 100);
            enc.SetPlayerHpPool(new[] { u0.Id, u1.Id });

            var index = new ListIndex();
            var table = new DestructibleTable(MakeEnvMaterials());
            enc.AttachDestructibles(table, index, _ => false);
            enc.SetFireEnvironment(5, (_, _) => int2.zero, (_, _) => 0);

            var plant = new Substance("plant", Element.Wood, Flammability.Fast, false, Brittleness.Never, 500, 400, 300, None);
            var kerosene = new Substance("kerosene", Element.Fire, Flammability.Blast, false, Brittleness.Never, 500, 800, 300, None);
            var cPlant = new DestructibleCandidate(1, _planet.ToWorld(Dir(0f), 0.5f), 0.5f, Composition.Of(plant), 100_000);
            var cDrum = new DestructibleCandidate(2, _planet.ToWorld(Dir(2f), 0.5f), 0.5f, Composition.Of(kerosene), 100_000);
            index.Items.Add(cPlant);
            index.Items.Add(cDrum);
            table.Ignite(table.Register(cPlant.Id, cPlant.Composition, cPlant.VolumeL, cPlant.Center), 0);

            int expectedBlast = math.max(1, (int)(((long)u0.Combatant.MaxHp * FireRules.BlastPermilleOfMaxHp + 500) / 1000));
            int scorchedAmount = -1;
            float3 playerPos = _planet.ToWorld(Dir(3.5f), 0f);
            for (long t = Dt; t <= 6_000; t += Dt)
            {
                enc.Tick(t, Dt, playerPos, Free, CombatAi.NoTarget);
                for (int i = 0; i < enc.Events.Count; i++)
                {
                    if (enc.Events[i].Kind == EncounterEventKind.Scorched &&
                        enc.Events[i].TargetId == Encounter.PlayerCharacterId)
                    {
                        scorchedAmount = enc.Events[i].Amount;
                    }
                }

                if (scorchedAmount >= 0)
                {
                    break;
                }
            }

            Assert.That(scorchedAmount, Is.EqualTo(expectedBlast),
                "environmental blast permille must scale by selected unit MaxHp, not pool sum");
        }

        [Test]
        public void SetPlayerHpPool_and_pooled_vitals_enforce_contracts()
        {
            var enc = new Encounter(_planet, _balance, new FlatSurface(), 20);
            MoveDef m = MakeMove("m", Element.Fire, 100, 1000);
            EncounterUnit u0 = enc.AddCreature(EncounterSide.Player, MakeCreature("c0", 100, 100, 100, m), null, Dir(0f), 10);
            EncounterUnit wild = enc.AddWildT(MakeCreature("w", 100, 100, 100, m), null, Dir(20f), 10);

            Assert.Throws<ContractException>(() => enc.SetPlayerHpPool(new[] { u0.Id }));

            var vitals = new PlayerVitals(_balance.Player);
            enc.AttachPlayer(vitals, 100, 100);

            Assert.Throws<ContractException>(() => enc.SetPlayerHpPool(null));
            Assert.Throws<ContractException>(() => enc.SetPlayerHpPool(new int[0]));
            Assert.Throws<ContractException>(() => enc.SetPlayerHpPool(new[] { u0.Id, u0.Id }));
            Assert.Throws<ContractException>(() => enc.SetPlayerHpPool(new[] { wild.Id }));

            enc.SetPlayerHpPool(new[] { u0.Id });
            Assert.Throws<ContractException>(() => vitals.SetDynamicMaxHp(500, 10));
            Assert.Throws<ContractException>(() => vitals.SyncHp(50, 10));
        }

        [Test]
        public void Pooled_damage_notifies_selected_unit_on_hp_cross_below_trait()
        {
            var enc = new Encounter(_planet, _balance, new FlatSurface(), 21);
            var vitals = new PlayerVitals(_balance.Player);
            enc.AttachPlayer(vitals, 100, 100);

            MoveDef m = MakeMove("m_cross", Element.Fire, 20, 1000);
            var trait = ScriptableObject.CreateInstance<TraitDef>();
            _created.Add(trait);
            trait.SetId("t_cross_50");
            trait.Set(new TriggerDef(TriggerType.OnHpCrossBelow, false, Element.Fire, 50, 5000),
                new List<EffectDef> { new EffectDef(EffectType.MasteryMod, false, Element.Fire, 25, 0, 1) });

            CreatureDef c0 = MakeCreature("c_cross", 200, 100, 100, m, trait: trait);
            EncounterUnit u0 = enc.AddCreature(EncounterSide.Player, c0, null, Dir(0f), 10);
            enc.SetPlayerHpPool(new[] { u0.Id });

            int baseMastery = u0.Combatant.EffectiveMasteryPercent(Element.Fire, 100);
            int drop = u0.Combatant.MaxHp / 2 + 1;
            vitals.ApplyDamage(drop, 100);

            Assert.That(u0.Combatant.IsFainted, Is.False);
            Assert.That(u0.Combatant.EffectiveMasteryPercent(Element.Fire, 100), Is.EqualTo(baseMastery + 25),
                "pooled player damage crossing below 50% must fire the selected unit's on_hp_cross_below trait");
        }

        [Test]
        public void Non_master_pooled_aoe_overlapping_player_and_selected_hits_once_and_syncs_status()
        {
            var enc = new Encounter(_planet, _balance, new FlatSurface(), 22);
            var vitals = new PlayerVitals(_balance.Player);
            enc.AttachPlayer(vitals, 100, 100);

            var debuff = new EffectDef(EffectType.ResistMod, false, Element.Fire, -10, 0, 3);
            var burst = ScriptableObject.CreateInstance<MoveDef>();
            _created.Add(burst);
            burst.SetId("pool_aoe_burst");
            burst.Set(Element.Fire, MoveKind.Both, 40, debuff, 5000, 0, 500, 100, RangeClass.Melee, MoveShape.Burst,
                8000, MoveMovement.None, BurstOrigin.Caster);

            MoveDef allyMove = MakeMove("pool_tap", Element.Metal, 10, 60000);
            CreatureDef pDef = MakeCreature("pool_c", 200, 100, 100, allyMove);
            EncounterUnit u0 = enc.AddCreature(EncounterSide.Player, pDef, null, Dir(0f), 15);
            EncounterUnit u1 = enc.AddCreature(EncounterSide.Player, pDef, null, Dir(20f), 15);
            enc.Field(u0.Id, Dir(0f), false, 0);
            enc.SetPlayerHpPool(new[] { u0.Id, u1.Id });

            EncounterUnit wild = enc.AddWildT(MakeCreature("pool_w", 400, 100, 100, burst, Habit.Avoidant), null, Dir(1f), 15);
            wild.Combatant.Book.SetEquipmentEffects(new[]
            {
                new EffectSpec(EffectType.AccuracyMod, false, default, 100, 0, 1),
                new EffectSpec(EffectType.CritRateMod, false, default, -100, 0, 1),
            });

            float3 pos = _planet.ToWorld(Dir(0f), 0f);
            enc.Tick(50, Dt, pos, Free, u0.Id);
            enc.Provoke(wild.Id);
            u0.Combatant.Cooldowns.Start(0, 0, 60000);
            int hpBefore = u0.Combatant.Hp;
            Pcg32 rngBefore = enc.RngForTests;
            enc.Tick(100, Dt, pos, Free, u0.Id);

            int hitsFromWild = 0;
            int u0Hits = 0;
            int playerHits = 0;
            for (int i = 0; i < enc.Events.Count; i++)
            {
                if (enc.Events[i].Kind == EncounterEventKind.Hit && enc.Events[i].SourceId == wild.Id)
                {
                    hitsFromWild++;
                    if (enc.Events[i].TargetId == u0.Id) u0Hits++;
                    if (enc.Events[i].TargetId == Encounter.PlayerCharacterId) playerHits++;
                }
            }

            Assert.That(hitsFromWild, Is.EqualTo(1));
            Assert.That(u0Hits, Is.EqualTo(1));
            Assert.That(playerHits, Is.EqualTo(0));
            Pcg32 expectedRng = rngBefore;
            expectedRng.NextUInt(1000);
            Assert.That(enc.RngForTests, Is.EqualTo(expectedRng), "non-master pooled AoE must draw RNG once");
            Assert.That(u0.Combatant.Hp, Is.LessThan(hpBefore));
            Assert.That(u0.Combatant.Book.StacksOf("pool_aoe_burst", 0, 100), Is.EqualTo(1));
            Assert.That(enc.PlayerCombatant.Book.StacksOf("pool_aoe_burst", 0, 100), Is.EqualTo(1));
        }

        [Test]
        public void Environmental_blast_overlapping_player_and_selected_damages_once()
        {
            var enc = new Encounter(_planet, _balance, new FlatSurface(), 23);
            MoveDef m = MakeMove("m_env", Element.Fire, 100, 1000);
            EncounterUnit u0 = enc.AddCreature(EncounterSide.Player, MakeCreature("c0", 150, 100, 100, m), null, Dir(3.5f), 10);
            EncounterUnit u1 = enc.AddCreature(EncounterSide.Player, MakeCreature("c1", 250, 100, 100, m), null, Dir(-80f), 10);
            enc.Field(u0.Id, Dir(3.5f), false, 0);

            var vitals = new PlayerVitals(_balance.Player);
            enc.AttachPlayer(vitals, 100, 100);
            enc.SetPlayerHpPool(new[] { u0.Id, u1.Id });

            var index = new ListIndex();
            var table = new DestructibleTable(MakeEnvMaterials());
            enc.AttachDestructibles(table, index, _ => false);
            enc.SetFireEnvironment(5, (_, _) => int2.zero, (_, _) => 0);

            var plant = new Substance("plant", Element.Wood, Flammability.Fast, false, Brittleness.Never, 500, 400, 300, None);
            var kerosene = new Substance("kerosene", Element.Fire, Flammability.Blast, false, Brittleness.Never, 500, 800, 300, None);
            var cPlant = new DestructibleCandidate(1, _planet.ToWorld(Dir(0f), 0.5f), 0.5f, Composition.Of(plant), 100_000);
            var cDrum = new DestructibleCandidate(2, _planet.ToWorld(Dir(2f), 0.5f), 0.5f, Composition.Of(kerosene), 100_000);
            index.Items.Add(cPlant);
            index.Items.Add(cDrum);
            table.Ignite(table.Register(cPlant.Id, cPlant.Composition, cPlant.VolumeL, cPlant.Center), 0);

            int hpBefore = u0.Combatant.Hp;
            int expectedBlast = math.max(1, (int)(((long)u0.Combatant.MaxHp * FireRules.BlastPermilleOfMaxHp + 500) / 1000));
            int scorchedCount = 0;
            float3 playerPos = _planet.ToWorld(Dir(3.5f), 0f);
            for (long t = Dt; t <= 6_000 && scorchedCount == 0; t += Dt)
            {
                enc.Tick(t, Dt, playerPos, Free, CombatAi.NoTarget);
                for (int i = 0; i < enc.Events.Count; i++)
                {
                    if (enc.Events[i].Kind == EncounterEventKind.Scorched)
                    {
                        scorchedCount++;
                    }
                }
            }

            Assert.That(scorchedCount, Is.EqualTo(1), "overlapping blast must scorch (player, selected) once");
            Assert.That(hpBefore - u0.Combatant.Hp, Is.EqualTo(expectedBlast));
        }
    }
}
