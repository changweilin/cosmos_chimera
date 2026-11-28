using System.Collections.Generic;
using System.IO;
using Cosmimera.Combat;
using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Cosmimera.GameData;
using Cosmimera.Planet;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Combat.Tests
{
    public sealed class PlayerMasterCombatTests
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

        private TraitDef MakeTrait(string id, Element elem, int masteryBonus)
        {
            var t = ScriptableObject.CreateInstance<TraitDef>();
            _created.Add(t);
            t.SetId(id);
            t.Set(new TriggerDef(TriggerType.Always, false, elem, 0, 0),
                new List<EffectDef> { new EffectDef(EffectType.MasteryMod, false, elem, masteryBonus, 0, 1) });
            return t;
        }

        private CreatureDef MakeCreature(string id, int hp, int speed, int atk, MoveDef sig, TraitDef trait, Element elem = Element.Fire, int mastery = 20)
        {
            var c = ScriptableObject.CreateInstance<CreatureDef>();
            _created.Add(c);
            c.SetId(id);
            TestWild.WithHabit(c, Habit.Tolerant).Set("line_" + id, CreatureStage.Juvenile, CreatureSizeClass.M, AiStyle.Hold, null, null, 0,
                new List<EvolutionMaterial>(), new int[10], new List<ElementValue> { new ElementValue(elem, mastery) },
                new CreatureStats(hp, speed, atk, atk, 50, 50), sig, trait, "{}", false);
            return c;
        }

        private void KnockOutUnit(Encounter enc, int targetId, long nowMs)
        {
            MoveDef nukeMove = MakeMove("nuke_" + _created.Count, Element.Metal, DamageModel.MaxPower, 100);
            CreatureDef nukeDef = MakeCreature("nuker_" + _created.Count, 500, 100, 10000, nukeMove, null, Element.Metal, 100);
            var mastery = new int[10];
            for (int i = 0; i < mastery.Length; i++) mastery[i] = DamageModel.MaxMasteryPercent;
            var attacker = new Combatant(_balance.Stats, _balance.Effects, new CreatureStats(500, 100, 10000, 10000, 50, 50),
                mastery, new int[10], new EffectBook(), 1);
            var castMove = new CastMove(nukeDef.SignatureMove.Id, Element.Metal, MoveKind.Damage, DamageModel.MaxPower, 100, 0, false, default, 0);
            Assert.That(attacker.BeginCast(0, castMove, nowMs, out CastContext ctx), Is.EqualTo(CastResult.Accepted));
            var rng = new Pcg32(42UL, 'K');
            EncounterUnit target = enc.Units[targetId];
            for (int i = 0; i < 64 && !target.Combatant.IsFainted; i++)
            {
                target.Combatant.ReceiveHostile(ctx, true, ref rng, nowMs);
            }

            Assert.That(target.Combatant.IsFainted, Is.True);
        }

        [Test]
        public void Player_master_max_hp_sums_fielded_followers_plus_gear_and_scales_on_deploy_and_faint()
        {
            MoveDef m1 = MakeMove("m1", Element.Fire, 20, 1000);
            CreatureDef d1 = MakeCreature("d1", 100, 80, 90, m1, null);
            CreatureDef d2 = MakeCreature("d2", 150, 110, 120, m1, null);

            var enc = new Encounter(_planet, _balance, new FlatSurface(), 101UL);
            var vitals = new PlayerVitals(_balance.Player);
            enc.AttachPlayer(vitals, 100, 100);
            enc.SetPlayerEquipment(System.Array.Empty<EffectSpec>(), default, hpBonusPercent: 10);

            float3 dir = math.normalize(new float3(0f, 1f, 0f));
            EncounterUnit f1 = enc.AddCreature(EncounterSide.Player, d1, null, dir, 10);
            EncounterUnit f2 = enc.AddCreature(EncounterSide.Player, d2, null, dir, 10);
            enc.Field(f1.Id, dir, false, 1000);
            enc.SetPlayerMasterMode(true);

            int hpOne = MasterStanceController.ComputeAggregatedMaxHp(new[] { f1.Combatant.MaxHp }, 0, 10);
            Assert.That(vitals.MaxHp, Is.EqualTo(hpOne));
            Assert.That(vitals.Hp, Is.EqualTo(hpOne));

            // Deploy second follower: MaxHP jumps to sum of both followers (+10% gear) proportionally.
            enc.Field(f2.Id, dir, false, 1000);
            enc.Tick(1050, 50, _planet.ToWorld(dir, 0f), Free, f1.Id);
            int hpTwo = MasterStanceController.ComputeAggregatedMaxHp(new[] { f1.Combatant.MaxHp, f2.Combatant.MaxHp }, 0, 10);
            Assert.That(vitals.MaxHp, Is.EqualTo(hpTwo));
            Assert.That(vitals.Hp, Is.EqualTo(hpTwo));

            // Faint f2: MaxHP reverts to single follower sum.
            KnockOutUnit(enc, f2.Id, 1050);
            enc.Tick(1100, 50, _planet.ToWorld(dir, 0f), Free, f1.Id);
            Assert.That(vitals.MaxHp, Is.EqualTo(hpOne));
        }

        [Test]
        public void Player_master_switches_stats_trait_and_moveset_with_2s_lockout_and_cd_freeze()
        {
            MoveDef m1 = MakeMove("m_fire", Element.Fire, 25, 5000);
            MoveDef m2 = MakeMove("m_water", Element.Water, 30, 3000);
            TraitDef t1 = MakeTrait("t_fire", Element.Fire, 25);
            TraitDef t2 = MakeTrait("t_water", Element.Water, 35);
            CreatureDef d1 = MakeCreature("d_fire", 120, 70, 80, m1, t1, Element.Fire, 20);
            CreatureDef d2 = MakeCreature("d_water", 140, 130, 150, m2, t2, Element.Water, 30);

            var enc = new Encounter(_planet, _balance, new FlatSurface(), 102UL);
            var vitals = new PlayerVitals(_balance.Player);
            enc.AttachPlayer(vitals, 100, 100);

            float3 playerDir = math.normalize(new float3(0f, 1f, 0f));
            float3 playerPos = _planet.ToWorld(playerDir, 0f);
            float3 fwd = new float3(1f, 0f, 0f);
            EncounterUnit f1 = enc.AddCreature(EncounterSide.Player, d1, null, playerDir, 10);
            EncounterUnit f2 = enc.AddCreature(EncounterSide.Player, d2, null, playerDir, 10);
            enc.Field(f1.Id, playerDir, false, 1000);
            enc.Field(f2.Id, playerDir, false, 1000);

            float3 wildDir = math.normalize(new float3(0.005f, 1f, 0f));
            EncounterUnit wild = enc.AddWildT(d1, null, wildDir, 10);
            enc.Provoke(wild.Id);

            enc.SetPlayerMasterMode(true);
            enc.Tick(1050, 50, playerPos, Free, f1.Id);
            Assert.That(enc.ActivePlayerMoveSetUnitId, Is.EqualTo(f1.Id));
            Assert.That(enc.PlayerCombatant.Core.Speed, Is.EqualTo(f1.Combatant.Core.Speed));
            Assert.That(enc.PlayerCombatant.EffectiveMasteryPercent(Element.Fire, 1050),
                Is.EqualTo(20 + 25), "active trait from f1 applies to player combatant");

            // Cast f1 move 0: record speed-adjusted initial CD, then verify freeze/resume.
            Assert.That(enc.TryPlayerCast(0, wild.Id, playerPos, fwd, 1050), Is.True);
            long initialCd = enc.PlayerMoveCooldownRemainingMs(f1.Id, 0, 1050);
            Assert.That(initialCd, Is.GreaterThan(2000L));

            // Switch to f2: activates 2000 ms switch lockout & freezes f1 cooldown.
            Assert.That(enc.TrySwitchPlayerMoveSet(f2.Id, 1050), Is.True);
            Assert.That(enc.ActivePlayerMoveSetUnitId, Is.EqualTo(f2.Id));
            Assert.That(enc.PlayerCombatant.Core.Speed, Is.EqualTo(f2.Combatant.Core.Speed));
            Assert.That(enc.PlayerCombatant.EffectiveMasteryPercent(Element.Water, 1050), Is.EqualTo(30 + 35));
            Assert.That(enc.PlayerMoveSetSwitchRemainingMs(1050), Is.EqualTo(2000));

            // Attempt immediate switch back before 2000 ms: refused.
            Assert.That(enc.TrySwitchPlayerMoveSet(f1.Id, 1050), Is.False);
            enc.Tick(2050, 50, playerPos, Free, f2.Id);
            Assert.That(enc.PlayerMoveSetSwitchRemainingMs(2050), Is.EqualTo(1000));
            Assert.That(enc.PlayerMoveCooldownRemainingMs(f1.Id, 0, 2050), Is.EqualTo(initialCd),
                "f1 cooldown stays frozen while switched out");

            // At 3050 ms (2000 ms elapsed): lockout expires, switch back to f1 succeeds and unfreezes CD at initialCd.
            enc.Tick(3050, 50, playerPos, Free, f2.Id);
            Assert.That(enc.PlayerMoveSetSwitchRemainingMs(3050), Is.Zero);
            Assert.That(enc.TrySwitchPlayerMoveSet(f1.Id, 3050), Is.True);
            Assert.That(enc.PlayerMoveCooldownRemainingMs(f1.Id, 0, 3050), Is.EqualTo(initialCd));
            Assert.That(enc.PlayerMoveCooldownRemainingMs(f1.Id, 0, 4050), Is.EqualTo(initialCd - 1000L));
        }

        [Test]
        public void Active_follower_faint_forces_moveset_switch_bypassing_2s_lockout_and_0_hp_downs_player()
        {
            MoveDef m1 = MakeMove("m1", Element.Fire, 20, 1000);
            CreatureDef d1 = MakeCreature("d1", 100, 90, 90, m1, null);
            CreatureDef d2 = MakeCreature("d2", 120, 120, 120, m1, null);

            var enc = new Encounter(_planet, _balance, new FlatSurface(), 103UL);
            var vitals = new PlayerVitals(_balance.Player);
            enc.AttachPlayer(vitals, 100, 100);

            float3 playerDir = math.normalize(new float3(0f, 1f, 0f));
            float3 playerPos = _planet.ToWorld(playerDir, 0f);
            EncounterUnit f1 = enc.AddCreature(EncounterSide.Player, d1, null, playerDir, 10);
            EncounterUnit f2 = enc.AddCreature(EncounterSide.Player, d2, null, playerDir, 10);
            enc.Field(f1.Id, playerDir, false, 1000);
            enc.Field(f2.Id, playerDir, false, 1000);
            enc.SetPlayerMasterMode(true);

            // Switch to f2 to trigger 2000 ms voluntary lockout, then faint f2 immediately (at 1050 ms).
            Assert.That(enc.TrySwitchPlayerMoveSet(f2.Id, 1000), Is.True);
            Assert.That(enc.PlayerMoveSetSwitchRemainingMs(1050), Is.GreaterThan(0));

            KnockOutUnit(enc, f2.Id, 1050);
            enc.Tick(1100, 50, playerPos, Free, f2.Id);

            Assert.That(enc.ActivePlayerMoveSetUnitId, Is.EqualTo(f1.Id), "forced switch bypasses 2s lockout on follower death");
            bool sawForcedSwitch = false;
            foreach (EncounterEvent ev in enc.Events)
            {
                if (ev.Kind == EncounterEventKind.MoveSetSwitched && ev.SourceId == Encounter.PlayerCharacterId && ev.TargetId == f1.Id && ev.Slot == 1)
                {
                    sawForcedSwitch = true;
                }
            }
            Assert.That(sawForcedSwitch, Is.True);

            // Direct lethal strike onto player master downs the player.
            EncounterUnit attacker = enc.AddWildT(MakeCreature("boss_hitter", 200, 100, 10000, m1, null), null, playerDir, 50);
            enc.Provoke(attacker.Id);
            var hitMove = new CastMove("lethal_hit", Element.Fire, MoveKind.Damage, DamageModel.MaxPower, 100, 0, false, default, 0);
            Assert.That(attacker.Combatant.BeginCast(0, hitMove, 2000, out CastContext ctx), Is.EqualTo(CastResult.Accepted));
            for (int i = 0; i < 16 && !vitals.IsDowned; i++)
            {
                enc.HitPlayerMaster(attacker.Id, 0, ctx, 2000 + i);
            }
            Assert.That(vitals.IsDowned, Is.True);
        }

        [Test]
        public void Boss_master_sums_boss_base_and_concurrent_or_relay_followers_with_cd_freeze()
        {
            MoveDef mBoss = MakeMove("m_boss", Element.Fire, 25, 4000);
            MoveDef mFollow = MakeMove("m_follow", Element.Wood, 20, 3000);
            CreatureDef dBoss = MakeCreature("boss_master", 200, 100, 120, mBoss, null, Element.Fire, 20);
            CreatureDef dF0 = MakeCreature("boss_f0", 100, 90, 80, mFollow, null, Element.Wood, 15);
            CreatureDef dF1 = MakeCreature("boss_f1", 150, 110, 95, mFollow, null, Element.Wood, 20);

            var enc = new Encounter(_planet, _balance, new FlatSurface(), 104UL);
            float3 bossDir = math.normalize(new float3(0f, 1f, 0f));
            EncounterUnit boss = enc.AddBossT(dBoss, null, bossDir, 10);
            int baseBossMaxHp = boss.Combatant.MaxHp;

            EncounterUnit f0 = enc.AddBossFollower(boss.Id, dF0, null, null, bossDir, 10, TestWild.For(dF0, 11UL), waveOrder: 0);
            EncounterUnit f1 = enc.AddBossFollower(boss.Id, dF1, null, null, bossDir, 10, TestWild.For(dF1, 12UL), waveOrder: 1);

            Assert.That(f0.Fielded, Is.True, "waveOrder 0 starts fielded");
            Assert.That(f1.Fielded, Is.False, "waveOrder >= 1 starts in reserve relay");
            Assert.That(boss.Combatant.MaxHp, Is.EqualTo(baseBossMaxHp + f0.Combatant.MaxHp));

            // Switch BOSS master to f0 stance -> 2s lockout starts and f0 stats apply.
            Assert.That(enc.TrySwitchMasterMoveSet(boss.Id, f0.Id, 1000), Is.True);
            Assert.That(enc.MasterMoveSetSwitchRemainingMs(boss.Id, 1000), Is.EqualTo(2000));
            Assert.That(boss.Combatant.Core.Speed, Is.EqualTo(f0.Combatant.Core.Speed));
            Assert.That(enc.TrySwitchMasterMoveSet(boss.Id, boss.Id, 1000), Is.False, "2s lockout prevents instant switch back");

            // Knock out concurrent follower f0: relay follower f1 deploys automatically and MaxHP updates.
            KnockOutUnit(enc, f0.Id, 1000);
            enc.Tick(1050, 50, _planet.ToWorld(bossDir, 0f), Free, CombatAi.NoTarget);

            Assert.That(f1.Fielded, Is.True, "next relay wave deploys when active follower faints");
            Assert.That(boss.Combatant.MaxHp, Is.EqualTo(baseBossMaxHp + f1.Combatant.MaxHp));
            Assert.That(boss.MasterStance.ActiveSourceUnitId, Is.Not.EqualTo(f0.Id), "forced switch moves off fainted follower");
        }

        [Test]
        public void Trainer_master_mirrors_player_master_with_followers_and_switch_freeze()
        {
            MoveDef m1 = MakeMove("tm1", Element.Earth, 20, 4000);
            MoveDef m2 = MakeMove("tm2", Element.Thunder, 25, 3000);
            CreatureDef trainerAvatar = MakeCreature("trainer_avatar", 100, 100, 100, m1, null);
            CreatureDef d0 = MakeCreature("tf0", 120, 85, 95, m1, null);
            CreatureDef d1 = MakeCreature("tf1", 160, 140, 130, m2, null);

            var enc = new Encounter(_planet, _balance, new FlatSurface(), 105UL);
            float3 playerDir = math.normalize(new float3(0f, 1f, 0f));
            float3 playerPos = _planet.ToWorld(playerDir, 0f);
            float3 foeDir = math.normalize(new float3(0.004f, 1f, 0f));
            EncounterUnit pUnit = enc.AddCreature(EncounterSide.Player, trainerAvatar, null, playerDir, 10);
            enc.Field(pUnit.Id, playerDir, false, 1000);

            int tid = enc.RegisterTrainer();
            EncounterUnit master = enc.AddTrainerMaster(tid, trainerAvatar, foeDir, 10);
            EncounterUnit c0 = enc.AddTrainerCreature(d0, null, foeDir, 10, tid, 0);
            EncounterUnit c1 = enc.AddTrainerCreature(d1, null, foeDir, 10, tid, 1);

            Assert.That(enc.StartTrainerBattle(tid), Is.True);
            Assert.That(master.Fielded, Is.True);
            Assert.That(master.Combatant.MaxHp, Is.EqualTo(c0.Combatant.MaxHp + c1.Combatant.MaxHp),
                "trainer master MaxHP sums fielded followers");

            Assert.That(enc.TrySwitchMasterMoveSet(master.Id, c1.Id, 1000), Is.True);
            Assert.That(enc.MasterMoveSetSwitchRemainingMs(master.Id, 1000), Is.EqualTo(2000));
            Assert.That(master.Combatant.Core.Speed, Is.EqualTo(c1.Combatant.Core.Speed));
            Assert.That(enc.TrySwitchMasterMoveSet(master.Id, c0.Id, 1000), Is.False, "2s lockout prevents instant switch back");

            // Knock out active follower c1: master forcibly switches back to c0 bypassing 2s lockout.
            KnockOutUnit(enc, c1.Id, 1000);
            enc.Tick(1050, 50, playerPos, Free, pUnit.Id);

            Assert.That(master.Combatant.MaxHp, Is.EqualTo(c0.Combatant.MaxHp));
            Assert.That(master.Combatant.Core.Speed, Is.EqualTo(c0.Combatant.Core.Speed));
        }

        [Test]
        public void Player_master_perfect_dodge_emits_event_and_staggers_attacker_within_window_only()
        {
            MoveDef m = MakeMove("pd_m", Element.Fire, 30, 1000);
            CreatureDef d = MakeCreature("pd_c", 100, 100, 100, m, null);
            CreatureDef foeDef = MakeCreature("pd_foe", 150, 100, 100, m, null);

            var enc = new Encounter(_planet, _balance, new FlatSurface(), 106UL);
            var vitals = new PlayerVitals(_balance.Player);
            enc.AttachPlayer(vitals, 100, 100);
            float3 dir = math.normalize(new float3(0f, 1f, 0f));
            EncounterUnit u = enc.AddCreature(EncounterSide.Player, d, null, dir, 10);
            enc.Field(u.Id, dir, false, 0);
            enc.SetPlayerMasterMode(true);

            EncounterUnit foe = enc.AddWildT(foeDef, null, math.normalize(new float3(0.002f, 1f, 0f)), 10);
            Assert.That(foe.Combatant.BeginCast(0, foe.Moves[0], 1000, out CastContext ctx), Is.EqualTo(CastResult.Accepted));

            int windowMs = _balance.CreatureRoll.PerfectDodgeMs;
            Assert.That(vitals.TryRoll(1000), Is.EqualTo(RollResult.Ok));
            Assert.That(vitals.IsPerfectDodge(1000, windowMs), Is.True);
            Assert.That(vitals.IsPerfectDodge(1000 + windowMs - 1, windowMs), Is.True);
            Assert.That(vitals.IsPerfectDodge(1000 + windowMs, windowMs), Is.False);
            Assert.Throws<ContractException>(() => vitals.IsPerfectDodge(1000, -1));

            int hpBefore = vitals.Hp;
            enc.HitPlayerMaster(foe.Id, 0, ctx, 1000 + windowMs - 10);
            Assert.That(vitals.Hp, Is.EqualTo(hpBefore));
            Assert.That(foe.IsStaggered(1000 + windowMs - 10), Is.True, "perfect dodge must stagger the attacker");
            bool sawPerfectDodge = false;
            for (int i = 0; i < enc.Events.Count; i++)
            {
                if (enc.Events[i].Kind == EncounterEventKind.PerfectDodge &&
                    enc.Events[i].SourceId == foe.Id &&
                    enc.Events[i].TargetId == Encounter.PlayerCharacterId)
                {
                    sawPerfectDodge = true;
                }
            }
            Assert.That(sawPerfectDodge, Is.True);

            // Outside the perfect-dodge window but still inside roll i-frames: no damage, no stagger, no PerfectDodge.
            EncounterUnit foe2 = enc.AddWildT(foeDef, null, math.normalize(new float3(-0.002f, 1f, 0f)), 10);
            Assert.That(foe2.Combatant.BeginCast(0, foe2.Moves[0], 1000, out CastContext ctx2), Is.EqualTo(CastResult.Accepted));
            long lateRollMs = 1000 + windowMs + 50;
            Assert.That(vitals.IsInvulnerable(lateRollMs), Is.True);
            enc.HitPlayerMaster(foe2.Id, 0, ctx2, lateRollMs);
            Assert.That(vitals.Hp, Is.EqualTo(hpBefore));
            Assert.That(foe2.IsStaggered(lateRollMs), Is.False, "late i-frame dodge must not stagger attacker");
        }

        [Test]
        public void Player_master_roll_cancels_active_windup_and_refunds_cooldown()
        {
            MoveDef m = MakeMove("wu_m", Element.Fire, 30, 4000);
            m.SetWindup(500);
            CreatureDef d = MakeCreature("wu_c", 100, 100, 100, m, null);
            CreatureDef foeDef = MakeCreature("wu_foe", 150, 100, 100, m, null);

            var enc = new Encounter(_planet, _balance, new FlatSurface(), 107UL);
            var vitals = new PlayerVitals(_balance.Player);
            enc.AttachPlayer(vitals, 100, 100);
            float3 dir = math.normalize(new float3(0f, 1f, 0f));
            float3 pos = _planet.ToWorld(dir, 0f);
            EncounterUnit u = enc.AddCreature(EncounterSide.Player, d, null, dir, 10);
            enc.Field(u.Id, dir, false, 0);
            enc.SetPlayerMasterMode(true);
            EncounterUnit foe = enc.AddWildT(foeDef, null, math.normalize(new float3(0.002f, 1f, 0f)), 10);

            Assert.That(enc.TryPlayerCast(0, foe.Id, pos, new float3(1f, 0f, 0f), 1000), Is.True);
            Assert.That(enc.PlayerMoveCooldownRemainingMs(u.Id, 0, 1000), Is.GreaterThan(0));

            Assert.That(vitals.TryRoll(1100), Is.EqualTo(RollResult.Ok));
            enc.Tick(1150, 50, pos, Free, u.Id);

            Assert.That(enc.PlayerMoveCooldownRemainingMs(u.Id, 0, 1150), Is.EqualTo(0),
                "rolling during windup must cancel windup and refund cooldown");
            bool sawInterrupted = false;
            for (int i = 0; i < enc.Events.Count; i++)
            {
                if (enc.Events[i].Kind == EncounterEventKind.Interrupted &&
                    enc.Events[i].SourceId == Encounter.PlayerCharacterId)
                {
                    sawInterrupted = true;
                }
            }
            Assert.That(sawInterrupted, Is.True);
        }

        [Test]
        public void Trainer_master_refreshes_max_hp_on_inactive_follower_faint_and_switches_when_active_on_cd()
        {
            MoveDef m1 = MakeMove("tms1", Element.Earth, 20, 4000);
            MoveDef m2 = MakeMove("tms2", Element.Thunder, 25, 3000);
            CreatureDef trainerAvatar = MakeCreature("trainer_av2", 100, 100, 100, m1, null);
            CreatureDef d0 = MakeCreature("tfs0", 120, 85, 95, m1, null);
            CreatureDef d1 = MakeCreature("tfs1", 160, 140, 130, m2, null);

            var enc = new Encounter(_planet, _balance, new FlatSurface(), 108UL);
            float3 playerDir = math.normalize(new float3(0f, 1f, 0f));
            float3 playerPos = _planet.ToWorld(playerDir, 0f);
            float3 foeDir = math.normalize(new float3(0.004f, 1f, 0f));
            EncounterUnit pUnit = enc.AddCreature(EncounterSide.Player, trainerAvatar, null, playerDir, 10);
            enc.Field(pUnit.Id, playerDir, false, 1000);

            int tid = enc.RegisterTrainer();
            EncounterUnit master = enc.AddTrainerMaster(tid, trainerAvatar, foeDir, 10);
            EncounterUnit c0 = enc.AddTrainerCreature(d0, null, foeDir, 10, tid, 0);
            EncounterUnit c1 = enc.AddTrainerCreature(d1, null, foeDir, 10, tid, 1);

            Assert.That(enc.StartTrainerBattle(tid), Is.True);
            Assert.That(master.MasterStance.ActiveSourceUnitId, Is.EqualTo(c0.Id));

            // Put active source c0's move on cooldown while c1 has a ready move: trainer master voluntarily switches to c1.
            master.MasterStance.GetCooldowns(c0.Id).Start(0, 1000, 4000);
            enc.Tick(1050, 50, playerPos, Free, pUnit.Id);
            Assert.That(master.MasterStance.ActiveSourceUnitId, Is.EqualTo(c1.Id),
                "trainer master should voluntarily switch to alternate follower with ready move");

            // Knock out inactive follower c0 (no reserve left): master MaxHP must still drop to c1's MaxHP.
            KnockOutUnit(enc, c0.Id, 1100);
            enc.Tick(1150, 50, playerPos, Free, pUnit.Id);
            Assert.That(master.Combatant.MaxHp, Is.EqualTo(c1.Combatant.MaxHp),
                "trainer master MaxHP must refresh even when a non-active follower faints with no reserves left");
        }

        [Test]
        public void Sword_and_shield_can_attack_while_blocking_at_half_damage_while_others_cannot()
        {
            MoveDef swing = MakeMove("ga_swing", Element.Metal, 100, 1000);
            swing.SetWindup(200);
            MoveDef tap = MakeMove("ga_tap", Element.Metal, 10, 60000);
            CreatureDef pDef = MakeCreature("ga_p", 200, 100, 120, swing, null, Element.Metal, 20);
            CreatureDef foeDef = MakeCreature("ga_foe", 500, 100, 100, tap, null, Element.Metal, 0);

            float3 playerDir = math.normalize(new float3(0f, 1f, 0f));
            float3 playerPos = _planet.ToWorld(playerDir, 0f);
            float3 foeDir = math.normalize(new float3(0.002f, 1f, 0f));
            var fwd = new float3(1f, 0f, 0f);

            int CastAndMeasureDamage(in WeaponLoadout loadout, bool holdBlock, out bool castAccepted, out bool stillBlocking)
            {
                var enc = new Encounter(_planet, _balance, new FlatSurface(), 301UL);
                var vitals = new PlayerVitals(_balance.Player);
                enc.AttachPlayer(vitals, 100, 100);
                EncounterUnit follower = enc.AddCreature(EncounterSide.Player, pDef, null, playerDir, 10);
                enc.Field(follower.Id, playerDir, false, 0);
                enc.SetPlayerMasterMode(true);
                // Zero crit rate keeps damage deterministic across blocked vs unblocked runs.
                enc.SetPlayerEquipment(
                    new[] { new EffectSpec(EffectType.CritRateMod, false, default, -100, 0, 1) },
                    loadout);
                EncounterUnit foe = enc.AddWildT(foeDef, null, foeDir, 10);
                int hpBefore = foe.Combatant.Hp;
                enc.SetPlayerBlockHeld(holdBlock, 100);
                enc.Tick(100, 50, playerPos, Free, follower.Id);
                castAccepted = enc.TryPlayerCast(0, foe.Id, playerPos, fwd, 100);
                for (long t = 150; t <= 350; t += 50)
                {
                    enc.Tick(t, 50, playerPos, Free, follower.Id);
                }

                stillBlocking = enc.IsPlayerBlocking;
                return hpBefore - foe.Combatant.Hp;
            }

            var sword = new WeaponProfile(Element.Metal, 0, 1000, 1000, WeaponRange.Melee, WeaponPolarity.Balanced,
                default, WeaponAnimGroup.Sword1H);
            var fist = new WeaponProfile(Element.Metal, 0, 780, 1260, WeaponRange.Melee, WeaponPolarity.Balanced,
                default, WeaponAnimGroup.UnarmedFist);
            var axe = new WeaponProfile(Element.Metal, 0, 1130, 900, WeaponRange.Melee, WeaponPolarity.Balanced,
                default, WeaponAnimGroup.Axe1H);

            var swordShield = new WeaponLoadout(1, sword, default, 0, 0, true);
            int fullDamage = CastAndMeasureDamage(swordShield, holdBlock: false, out bool normalAccepted, out _);
            Assert.That(normalAccepted, Is.True);
            Assert.That(fullDamage, Is.GreaterThan(10));

            int guardDamage = CastAndMeasureDamage(swordShield, holdBlock: true, out bool guardAccepted, out bool blockingAfter);
            Assert.That(guardAccepted, Is.True, "sword+shield must allow attacking while blocking");
            Assert.That(blockingAfter, Is.True, "blocking stance remains up while guard-attacking");
            int expectedHalf = (fullDamage * _balance.Block.GuardAttackDamagePermille + 500) / 1000;
            Assert.That(guardDamage, Is.InRange(expectedHalf - 1, expectedHalf + 1));

            // Non-sword or unshielded loadouts cannot attack while blocking.
            CastAndMeasureDamage(new WeaponLoadout(1, fist, default, 0, 0, true), holdBlock: true, out bool fistGuard, out _);
            Assert.That(fistGuard, Is.False);
            CastAndMeasureDamage(new WeaponLoadout(1, axe, default, 0, 0, true), holdBlock: true, out bool axeGuard, out _);
            Assert.That(axeGuard, Is.False);
            CastAndMeasureDamage(new WeaponLoadout(1, sword, default, 0, 0, false), holdBlock: true, out bool noShieldGuard, out _);
            Assert.That(noShieldGuard, Is.False);
        }

        [Test]
        public void Sword_and_shield_guard_attack_cancels_on_guard_break_and_sets_anim_group_state()
        {
            MoveDef swing = MakeMove("gba_swing", Element.Metal, 50, 2000);
            swing.SetWindup(400);
            MoveDef crush = MakeMove("gba_crush", Element.Fire, 1000, 60000);
            crush.SetWindup(1000);
            CreatureDef pDef = MakeCreature("gba_p", 100, 100, 100, swing, null, Element.Metal, 20);
            CreatureDef foeDef = MakeCreature("gba_foe", 500, 100, 120, crush, null, Element.Fire, 20);

            var enc = new Encounter(_planet, _balance, new FlatSurface(), 302UL);
            var vitals = new PlayerVitals(_balance.Player);
            enc.AttachPlayer(vitals, 100, 100);
            float3 playerDir = math.normalize(new float3(0f, 1f, 0f));
            float3 playerPos = _planet.ToWorld(playerDir, 0f);
            float3 foeDir = math.normalize(new float3(0.002f, 1f, 0f));
            EncounterUnit follower = enc.AddCreature(EncounterSide.Player, pDef, null, playerDir, 10);
            enc.Field(follower.Id, playerDir, false, 0);
            enc.SetPlayerMasterMode(true);
            var sword = new WeaponProfile(Element.Metal, 0, 1000, 1000, WeaponRange.Melee, WeaponPolarity.Balanced,
                default, WeaponAnimGroup.Sword1H);
            enc.SetPlayerEquipment(System.Array.Empty<EffectSpec>(), new WeaponLoadout(1, sword, default, 0, 0, true));
            EncounterUnit foe = enc.AddWildT(foeDef, null, foeDir, 10);

            enc.SetPlayerBlockHeld(true, 100);
            enc.Tick(100, 50, playerPos, Free, follower.Id);
            Assert.That(enc.PlayerWeaponAnimGroup, Is.EqualTo(WeaponAnimGroup.Sword1H));
            Assert.That(enc.TryPlayerCast(0, foe.Id, playerPos, new float3(1f, 0f, 0f), 100), Is.True);
            Assert.That(enc.LastPlayerCastAnimGroup, Is.EqualTo(WeaponAnimGroup.Sword1H));
            Assert.That(enc.LastPlayerCastWasGuardAttack, Is.True);

            // Repeated blocked hits fill stance gauge (40% MaxHP) without KO'ing through the shield -> GuardBroken cancels windup.
            EncounterUnit crusher = enc.AddWildT(foeDef, null, foeDir, 10);
            Assert.That(crusher.Combatant.BeginCast(0, crusher.Moves[0], 150, out CastContext crushCtx), Is.EqualTo(CastResult.Accepted));
            for (int i = 0; i < 6 && !enc.IsPlayerGuardBroken(150); i++)
            {
                enc.HitPlayerMaster(crusher.Id, 0, crushCtx, 150);
            }
            Assert.That(vitals.IsDowned, Is.False);
            Assert.That(enc.IsPlayerGuardBroken(150), Is.True);
            Assert.That(enc.PlayerMoveCooldownRemainingMs(follower.Id, 0, 150), Is.EqualTo(0));
            bool interrupted = false;
            for (int i = 0; i < enc.Events.Count; i++)
            {
                if (enc.Events[i].Kind == EncounterEventKind.Interrupted &&
                    enc.Events[i].SourceId == Encounter.PlayerCharacterId)
                {
                    interrupted = true;
                }
            }
            Assert.That(interrupted, Is.True);
        }
    }
}
