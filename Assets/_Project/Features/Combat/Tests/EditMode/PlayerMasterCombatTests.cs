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

        private CreatureDef MakeCreature(string id, int hp, int speed, int atk, MoveDef sig, TraitDef trait, Element elem = Element.Fire, int mastery = 20, Habit habit = Habit.Tolerant)
        {
            var c = ScriptableObject.CreateInstance<CreatureDef>();
            _created.Add(c);
            c.SetId(id);
            TestWild.WithHabit(c, habit).Set("line_" + id, CreatureStage.Juvenile, CreatureSizeClass.M, AiStyle.Hold, null, null, 0,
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
            // Z-A post-cast cooldown starts on windup resolution; a second cast during windup is still rejected.
            Assert.That(enc.PlayerMoveCooldownRemainingMs(u.Id, 0, 1000), Is.EqualTo(0));
            Assert.That(enc.TryPlayerCast(0, foe.Id, pos, new float3(1f, 0f, 0f), 1000), Is.False);

            Assert.That(vitals.TryRoll(1100), Is.EqualTo(RollResult.Ok));
            enc.Tick(1150, 50, pos, Free, u.Id);

            Assert.That(enc.PlayerMoveCooldownRemainingMs(u.Id, 0, 1150), Is.EqualTo(0),
                "rolling during windup must cancel windup without starting cooldown");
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
                enc.SetPlayerBlockHeld(holdBlock, 100);
                enc.Tick(100, 50, playerPos, Free, follower.Id);
                castAccepted = enc.TryPlayerCast(0, foe.Id, playerPos, fwd, 100);
                int playerDamage = 0;
                for (long t = 150; t <= 350; t += 50)
                {
                    enc.Tick(t, 50, playerPos, Free, follower.Id);
                    for (int i = 0; i < enc.Events.Count; i++)
                    {
                        EncounterEvent ev = enc.Events[i];
                        if (ev.Kind == EncounterEventKind.Hit && ev.SourceId == Encounter.PlayerCharacterId)
                        {
                            playerDamage += ev.Amount;
                        }
                    }
                }

                stillBlocking = enc.IsPlayerBlocking;
                return playerDamage;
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

            // Press block at t = 0 and resolve hits at t = 300 (> 180 ms press-to-parry window) so hits are normal blocks.
            enc.SetPlayerBlockHeld(true, 0);
            enc.Tick(250, 50, playerPos, Free, follower.Id);
            Assert.That(enc.PlayerWeaponAnimGroup, Is.EqualTo(WeaponAnimGroup.Sword1H));
            Assert.That(enc.TryPlayerCast(0, foe.Id, playerPos, new float3(1f, 0f, 0f), 250), Is.True);
            Assert.That(enc.LastPlayerCastAnimGroup, Is.EqualTo(WeaponAnimGroup.Sword1H));
            Assert.That(enc.LastPlayerCastWasGuardAttack, Is.True);

            // Repeated blocked hits fill stance gauge (40% MaxHP) without KO'ing through the shield -> GuardBroken cancels windup.
            EncounterUnit crusher = enc.AddWildT(foeDef, null, foeDir, 10);
            Assert.That(crusher.Combatant.BeginCast(0, crusher.Moves[0], 300, out CastContext crushCtx), Is.EqualTo(CastResult.Accepted));
            for (int i = 0; i < 6 && !enc.IsPlayerGuardBroken(300); i++)
            {
                enc.HitPlayerMaster(crusher.Id, 0, crushCtx, 300);
            }
            Assert.That(vitals.IsDowned, Is.False);
            Assert.That(enc.IsPlayerGuardBroken(300), Is.True);
            Assert.That(enc.PlayerMoveCooldownRemainingMs(follower.Id, 0, 300), Is.EqualTo(0));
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

        [Test]
        public void Player_master_press_to_parry_negates_damage_stance_and_ailment_even_vs_plus_move()
        {
            var burnMove = ScriptableObject.CreateInstance<MoveDef>();
            _created.Add(burnMove);
            burnMove.SetId("pm_parry_burn");
            burnMove.Set(Element.Fire, MoveKind.Both, 80,
                new EffectDef(EffectType.ApplyAilment, false, default, 0, 0, 1, false, Ailment.Burn, 120),
                0, 0, 1000, 100, RangeClass.Melee, MoveShape.Front, 4000, MoveMovement.None, BurstOrigin.Caster);
            CreatureDef pDef = MakeCreature("pm_parry_p", 200, 100, 100, burnMove, null, Element.Metal, 20);
            CreatureDef foeDef = MakeCreature("pm_parry_foe", 200, 100, 120, burnMove, null, Element.Fire, 20);

            var enc = new Encounter(_planet, _balance, new FlatSurface(), 303UL);
            var vitals = new PlayerVitals(_balance.Player);
            enc.AttachPlayer(vitals, 100, 100);
            float3 dir = math.normalize(new float3(0f, 1f, 0f));
            float3 pos = _planet.ToWorld(dir, 0f);
            EncounterUnit follower = enc.AddCreature(EncounterSide.Player, pDef, null, dir, 10);
            enc.Field(follower.Id, dir, false, 0);
            enc.SetPlayerMasterMode(true);
            EncounterUnit foe = enc.AddWildT(foeDef, null, math.normalize(new float3(0.002f, 1f, 0f)), 10);
            Assert.That(foe.Combatant.BeginCast(0, foe.Moves[0], 1000, WorldGen.WeatherProfiles.Clear, foe.Combatant.Cooldowns,
                out CastContext plusCtx, isPlusMove: true, plusTuning: _balance.PlusMove), Is.EqualTo(CastResult.Accepted));

            int hpBefore = vitals.Hp;
            enc.SetPlayerBlockHeld(true, 1000);
            enc.Tick(1100, 50, pos, Free, follower.Id);
            enc.HitPlayerMaster(foe.Id, 0, plusCtx, 1100);

            Assert.That(vitals.Hp, Is.EqualTo(hpBefore), "GD-02: press-to-parry negates damage even vs Plus Move");
            Assert.That(enc.PlayerStanceFraction, Is.Zero, "GD-02: press-to-parry adds 0 stance");
            Assert.That(enc.PlayerCombatant.Ailments.Gauge(Ailment.Burn), Is.Zero, "GD-02: press-to-parry adds 0 ailment buildup");
            Assert.That(foe.Combatant.Hp, Is.LessThan(foe.Combatant.MaxHp), "GD-02: press-to-parry still reflects");
        }

        [Test]
        public void Aoe_overlapping_player_and_selected_creature_resolves_once_while_unselected_resolves_independently()
        {
            var debuff = new EffectDef(EffectType.ResistMod, false, Element.Fire, -15, 0, 3);
            var burst = ScriptableObject.CreateInstance<MoveDef>();
            _created.Add(burst);
            burst.SetId("aoe_burst_debuff");
            burst.Set(Element.Fire, MoveKind.Both, 40, debuff, 5000, 0, 500, 100, RangeClass.Melee, MoveShape.Burst,
                8000, MoveMovement.None, BurstOrigin.Caster);

            var ailmentMove = ScriptableObject.CreateInstance<MoveDef>();
            _created.Add(ailmentMove);
            ailmentMove.SetId("aoe_burst_burn");
            ailmentMove.Set(Element.Fire, MoveKind.Both, 25,
                new EffectDef(EffectType.ApplyAilment, false, default, 0, 0, 1, false, Ailment.Burn, 120),
                0, 0, 500, 100, RangeClass.Melee, MoveShape.Burst, 8000, MoveMovement.None, BurstOrigin.Caster);

            MoveDef allyMove = MakeMove("p_tap", Element.Metal, 10, 60000);
            CreatureDef pDef = MakeCreature("aoe_p", 200, 100, 100, allyMove, null, Element.Metal, 20);
            CreatureDef foeDef = MakeCreature("aoe_foe", 500, 100, 100, burst, null, Element.Fire, 20);

            var enc = new Encounter(_planet, _balance, new FlatSurface(), 401UL);
            var vitals = new PlayerVitals(_balance.Player);
            enc.AttachPlayer(vitals, 100, 100);
            float3 dir = math.normalize(new float3(0f, 1f, 0f));
            float3 pos = _planet.ToWorld(dir, 0f);
            EncounterUnit f1 = enc.AddCreature(EncounterSide.Player, pDef, null, dir, 15);
            EncounterUnit f2 = enc.AddCreature(EncounterSide.Player, pDef, null, dir, 15);
            enc.Field(f1.Id, dir, false, 0);
            enc.Field(f2.Id, dir, false, 0);
            enc.SetPlayerHpPool(new[] { f1.Id, f2.Id });
            enc.SetPlayerMasterMode(true);

            EncounterUnit foe = enc.AddWildT(foeDef, ailmentMove, math.normalize(new float3(0.001f, 1f, 0f)), 15);
            foe.Combatant.Book.SetEquipmentEffects(new[]
            {
                new EffectSpec(EffectType.AccuracyMod, false, default, 100, 0, 1),
                new EffectSpec(EffectType.CritRateMod, false, default, -100, 0, 1),
            });
            enc.Provoke(foe.Id);

            // Place all units and player right on top of each other so both f1, f2, and player are in the 8m burst.
            enc.Tick(50, 50, pos, Free, f1.Id);
            Assert.That(enc.ActivePlayerMoveSetUnitId, Is.EqualTo(f1.Id));

            // Compare damage of a single ReceiveHostile against f1's actual HP loss.
            int f1HpBefore = f1.Combatant.Hp;
            int f2HpBefore = f2.Combatant.Hp;
            Pcg32 rngBefore = enc.RngForTests;

            // Force foe to cast burst (slot 0) via Tick AI.
            bool castSeen = false;
            for (long t = 100; t <= 1000 && !castSeen; t += 50)
            {
                rngBefore = enc.RngForTests;
                enc.Tick(t, 50, pos, Free, f1.Id);
                for (int i = 0; i < enc.Events.Count; i++)
                {
                    if (enc.Events[i].Kind == EncounterEventKind.Hit && enc.Events[i].SourceId == foe.Id)
                    {
                        castSeen = true;
                        break;
                    }
                }
            }

            Assert.That(castSeen, Is.True, "foe must resolve its burst AoE");
            int hitsFromFoe = 0;
            int playerHits = 0;
            int f1UnitHits = 0;
            int f2UnitHits = 0;
            for (int i = 0; i < enc.Events.Count; i++)
            {
                EncounterEvent ev = enc.Events[i];
                if (ev.Kind == EncounterEventKind.Hit && ev.SourceId == foe.Id)
                {
                    hitsFromFoe++;
                    if (ev.TargetId == Encounter.PlayerCharacterId) playerHits++;
                    if (ev.TargetId == f1.Id) f1UnitHits++;
                    if (ev.TargetId == f2.Id) f2UnitHits++;
                }
            }

            // Only 2 Hit resolutions (f2 + (player, f1) once), not 3!
            Assert.That(hitsFromFoe, Is.EqualTo(2));
            Assert.That(playerHits, Is.EqualTo(1));
            Assert.That(f1UnitHits, Is.EqualTo(0));
            Assert.That(f2UnitHits, Is.EqualTo(1));

            // Exact RNG oracle: 2 targets with 100% hit and 0% crit draw exactly 2 NextUInt(1000) calls.
            Pcg32 expectedAfterTwo = rngBefore;
            expectedAfterTwo.NextUInt(1000);
            expectedAfterTwo.NextUInt(1000);
            Assert.That(enc.RngForTests, Is.EqualTo(expectedAfterTwo), "RNG must draw once for (player, f1) and once for f2");

            int f1Loss = f1HpBefore - f1.Combatant.Hp;
            int f2Loss = f2HpBefore - f2.Combatant.Hp;
            Assert.That(f1Loss, Is.GreaterThan(0));
            Assert.That(f1Loss, Is.EqualTo(f2Loss), "f1 takes damage once (same as f2), not twice");

            long nowMs = 1000;
            for (int i = 0; i < enc.Events.Count; i++) { _ = enc.Events[i]; }
            Assert.That(f1.Combatant.Book.StacksOf("aoe_burst_debuff", 0, nowMs), Is.EqualTo(1),
                "debuff must stack once, not twice");
            Assert.That(enc.PlayerCombatant.Book.StacksOf("aoe_burst_debuff", 0, nowMs), Is.EqualTo(1));
            Assert.That(f2.Combatant.Book.StacksOf("aoe_burst_debuff", 0, nowMs), Is.EqualTo(1));
        }

        [Test]
        public void Aoe_overlapping_player_and_selected_respects_player_roll_iframes_and_block()
        {
            var debuff = new EffectDef(EffectType.ApplyAilment, false, default, 0, 0, 1, false, Ailment.Burn, 150);
            var burst = ScriptableObject.CreateInstance<MoveDef>();
            _created.Add(burst);
            burst.SetId("aoe_iframe_burst");
            burst.Set(Element.Fire, MoveKind.Both, 60, debuff, 0, 0, 500, 100, RangeClass.Melee, MoveShape.Burst,
                8000, MoveMovement.None, BurstOrigin.Caster);

            MoveDef allyMove = MakeMove("p_tap2", Element.Metal, 10, 60000);
            CreatureDef pDef = MakeCreature("iframe_p", 200, 100, 100, allyMove, null);
            CreatureDef foeDef = MakeCreature("iframe_foe", 500, 100, 100, burst, null, habit: Habit.Avoidant);

            // Case 1: rolling player i-frames protect the (player, selected) pair with zero RNG draws and PerfectDodge.
            {
                var enc = new Encounter(_planet, _balance, new FlatSurface(), 402UL);
                var vitals = new PlayerVitals(_balance.Player);
                enc.AttachPlayer(vitals, 100, 100);
                float3 dir = math.normalize(new float3(0f, 1f, 0f));
                float3 pos = _planet.ToWorld(dir, 0f);
                EncounterUnit f1 = enc.AddCreature(EncounterSide.Player, pDef, null, dir, 15);
                enc.Field(f1.Id, dir, false, 0);
                enc.SetPlayerHpPool(new[] { f1.Id });
                enc.SetPlayerMasterMode(true);

                EncounterUnit foe = enc.AddWildT(foeDef, null, math.normalize(new float3(0.001f, 1f, 0f)), 15);
                enc.Tick(50, 50, pos, Free, f1.Id);
                enc.Provoke(foe.Id);

                Assert.That(vitals.TryRoll(100), Is.EqualTo(RollResult.Ok));
                f1.Combatant.Cooldowns.Start(0, 0, 60000);
                int hpBefore = f1.Combatant.Hp;
                Pcg32 rngBefore = enc.RngForTests;
                enc.Tick(100, 50, pos, Free, f1.Id);

                Assert.That(f1.Combatant.Hp, Is.EqualTo(hpBefore), "rolling i-frames prevent AoE damage to selected beast");
                Assert.That(f1.Combatant.Ailments.IsActive(Ailment.Burn, 100), Is.False);
                Assert.That(enc.RngForTests, Is.EqualTo(rngBefore), "invulnerable player+selected consumes zero RNG draws");
                bool sawPerfectDodge = false;
                for (int i = 0; i < enc.Events.Count; i++)
                {
                    if (enc.Events[i].Kind == EncounterEventKind.PerfectDodge &&
                        enc.Events[i].TargetId == Encounter.PlayerCharacterId)
                    {
                        sawPerfectDodge = true;
                    }
                }
                Assert.That(sawPerfectDodge, Is.True);
            }

            // Case 2: blocking player mitigates the single AoE hit (no unblocked secondary hit on f1).
            {
                var enc = new Encounter(_planet, _balance, new FlatSurface(), 403UL);
                var vitals = new PlayerVitals(_balance.Player);
                enc.AttachPlayer(vitals, 100, 100);
                float3 dir = math.normalize(new float3(0f, 1f, 0f));
                float3 pos = _planet.ToWorld(dir, 0f);
                EncounterUnit f1 = enc.AddCreature(EncounterSide.Player, pDef, null, dir, 15);
                enc.Field(f1.Id, dir, false, 0);
                enc.SetPlayerHpPool(new[] { f1.Id });
                enc.SetPlayerMasterMode(true);
                var shieldLoadout = new WeaponLoadout(0, default, default, 0, 0, hasShield: true);
                enc.SetPlayerEquipment(new[] { new EffectSpec(EffectType.EvasionModPercent, false, default, -100, 0, 1) },
                    shieldLoadout);

                EncounterUnit foe = enc.AddWildT(foeDef, null, math.normalize(new float3(0.001f, 1f, 0f)), 15);
                foe.Combatant.Book.SetEquipmentEffects(new[]
                {
                    new EffectSpec(EffectType.AccuracyMod, false, default, 100, 0, 1),
                    new EffectSpec(EffectType.CritRateMod, false, default, -100, 0, 1),
                });
                enc.Tick(50, 50, pos, Free, f1.Id);
                enc.Provoke(foe.Id);

                enc.SetPlayerBlockHeld(true, 100);
                int hpBefore = f1.Combatant.Hp;
                enc.Tick(100, 50, pos, Free, f1.Id);

                int hitCount = 0;
                int blockedCount = 0;
                int blockedDamage = 0;
                for (int i = 0; i < enc.Events.Count; i++)
                {
                    if (enc.Events[i].Kind == EncounterEventKind.Hit && enc.Events[i].SourceId == foe.Id) hitCount++;
                    if (enc.Events[i].Kind == EncounterEventKind.Blocked && enc.Events[i].TargetId == Encounter.PlayerCharacterId)
                    {
                        blockedCount++;
                        blockedDamage = enc.Events[i].Amount;
                    }
                }

                Assert.That(hitCount, Is.EqualTo(1));
                Assert.That(blockedCount, Is.EqualTo(1));
                Assert.That(hpBefore - f1.Combatant.Hp, Is.EqualTo(blockedDamage));
            }
        }

        [Test]
        public void Ground_field_overlapping_player_and_selected_resolves_once_per_tick()
        {
            var fieldMove = ScriptableObject.CreateInstance<MoveDef>();
            _created.Add(fieldMove);
            fieldMove.SetId("aoe_field_test");
            fieldMove.Set(Element.Fire, MoveKind.Damage, 30, null, 0, 2500, 10000, 100, RangeClass.Mid, MoveShape.Field,
                12000, MoveMovement.None, BurstOrigin.Caster);

            MoveDef allyMove = MakeMove("p_tap3", Element.Metal, 10, 60000);
            CreatureDef pDef = MakeCreature("fld_p", 200, 100, 100, allyMove, null);
            CreatureDef foeDef = MakeCreature("fld_foe", 500, 100, 100, fieldMove, null);

            var enc = new Encounter(_planet, _balance, new FlatSurface(), 404UL);
            var vitals = new PlayerVitals(_balance.Player);
            enc.AttachPlayer(vitals, 100, 100);
            float3 dir = math.normalize(new float3(0f, 1f, 0f));
            float3 pos = _planet.ToWorld(dir, 0f);
            EncounterUnit f1 = enc.AddCreature(EncounterSide.Player, pDef, null, dir, 15);
            enc.Field(f1.Id, dir, false, 0);
            enc.SetPlayerHpPool(new[] { f1.Id });
            enc.SetPlayerMasterMode(true);

            EncounterUnit foe = enc.AddWildT(foeDef, null, math.normalize(new float3(0.001f, 1f, 0f)), 15);
            foe.Combatant.Book.SetEquipmentEffects(new[]
            {
                new EffectSpec(EffectType.AccuracyMod, false, default, 100, 0, 1),
                new EffectSpec(EffectType.CritRateMod, false, default, -100, 0, 1),
            });
            enc.Provoke(foe.Id);
            enc.Tick(50, 50, pos, Free, f1.Id);

            int hitEvents = 0;
            for (int i = 0; i < enc.Events.Count; i++)
            {
                if (enc.Events[i].Kind == EncounterEventKind.Hit && enc.Events[i].SourceId == foe.Id) hitEvents++;
            }

            Assert.That(hitEvents, Is.EqualTo(1), "ground field placement tick hits (player, f1) once");

            // Advance to next field tick (placed at 50 ms -> next tick at 1050 ms) while both still stand inside the field.
            int totalHitsAfter = 0;
            for (long t = 100; t <= 1100; t += 50)
            {
                enc.Tick(t, 50, pos, Free, f1.Id);
                for (int i = 0; i < enc.Events.Count; i++)
                {
                    if (enc.Events[i].Kind == EncounterEventKind.Hit && enc.Events[i].SourceId == foe.Id) totalHitsAfter++;
                }
            }

            Assert.That(totalHitsAfter, Is.EqualTo(1), "second field tick also hits (player, f1) once");
        }

        [Test]
        public void Player_status_and_ailments_follow_selected_creature_and_change_on_switch()
        {
            var debuffDef = new EffectDef(EffectType.MoveSpeedModPercent, false, default, -25, 0, 2);
            var debuffMove = ScriptableObject.CreateInstance<MoveDef>();
            _created.Add(debuffMove);
            debuffMove.SetId("status_debuff_move");
            debuffMove.Set(Element.Fire, MoveKind.Both, 10, debuffDef, 8000, 0, 500, 100, RangeClass.Melee, MoveShape.Front,
                5000, MoveMovement.None, BurstOrigin.Caster);

            var burnMove = new CastMove("status_burn_move", Element.Fire, MoveKind.Both, 10, 100, 500, true,
                new EffectSpec(EffectType.ApplyAilment, false, default, 0, 0, 1, false, Ailment.Burn, 150), 0);

            MoveDef allyMove = MakeMove("p_status_tap", Element.Metal, 10, 60000);
            CreatureDef d1 = MakeCreature("st_d1", 300, 100, 100, allyMove, null);
            CreatureDef d2 = MakeCreature("st_d2", 300, 120, 110, allyMove, null);

            var enc = new Encounter(_planet, _balance, new FlatSurface(), 405UL);
            var vitals = new PlayerVitals(_balance.Player);
            enc.AttachPlayer(vitals, 100, 100);
            float3 dir = math.normalize(new float3(0f, 1f, 0f));
            float3 pos = _planet.ToWorld(dir, 0f);
            EncounterUnit f1 = enc.AddCreature(EncounterSide.Player, d1, null, dir, 15);
            EncounterUnit f2 = enc.AddCreature(EncounterSide.Player, d2, null, dir, 15);
            enc.Field(f1.Id, dir, false, 0);
            enc.Field(f2.Id, dir, false, 0);
            enc.SetPlayerHpPool(new[] { f1.Id, f2.Id });
            // Player 7-slot equipment grants +20% move speed that must persist across switches.
            enc.SetPlayerEquipment(new[] { new EffectSpec(EffectType.MoveSpeedModPercent, false, default, 20, 0, 1) }, default);
            enc.SetPlayerMasterMode(true);

            var attacker = new Combatant(_balance.Stats, _balance.Effects, new CreatureStats(500, 100, 100, 100, 50, 50),
                new int[10], new int[10], new EffectBook(), 2);
            attacker.Book.SetEquipmentEffects(new[] { new EffectSpec(EffectType.AccuracyMod, false, default, 100, 0, 1) });
            var rng = new Pcg32(77UL, 'S');

            // 1. Direct hit on f1 immediately reflects on PlayerCombatant.
            Assert.That(attacker.BeginCast(0, CastMove.FromDef(debuffMove), 100, out CastContext debuffCtx), Is.EqualTo(CastResult.Accepted));
            f1.Combatant.ReceiveHostile(debuffCtx, true, ref rng, 100);
            Assert.That(enc.PlayerCombatant.Book.StacksOf("status_debuff_move", 0, 100), Is.EqualTo(1));

            // 2. Direct hit on player (HitPlayerMaster) immediately reflects on f1.
            EncounterUnit wild = enc.AddWildT(MakeCreature("st_wild", 500, 100, 100, allyMove, null), null, dir, 15);
            Assert.That(attacker.BeginCast(1, burnMove, 120, out CastContext burnCtx), Is.EqualTo(CastResult.Accepted));
            enc.HitPlayerMaster(wild.Id, 1, burnCtx, 120);
            Assert.That(f1.Combatant.Ailments.IsActive(Ailment.Burn, 120), Is.True, "ailment landed on player reflects on f1");
            Assert.That(enc.PlayerCombatant.Ailments.IsActive(Ailment.Burn, 120), Is.True);

            // Give f2 a distinct buff + Water soaked ailment.
            f2.Combatant.Book.Apply("f2_haste", 0, new EffectSpec(EffectType.MoveSpeedModPercent, false, default, 40, 0, 1), 8000, 120);
            f2.Combatant.Ailments.ApplyBuildup(Ailment.Soaked, 150, 100, 0, false, false, 1000, 1000, 100, 100, LevelCurve.PpmOne, f2.Combatant.MaxHp, 120);

            // 3. Switch to f2: player status switches to f2's status while keeping player's +20% gear speed.
            Assert.That(enc.TrySwitchPlayerMoveSet(f2.Id, 200), Is.True);
            Assert.That(enc.PlayerCombatant.Book.StacksOf("status_debuff_move", 0, 200), Is.Zero);
            Assert.That(enc.PlayerCombatant.Book.StacksOf("f2_haste", 0, 200), Is.EqualTo(1));
            Assert.That(enc.PlayerCombatant.Ailments.IsActive(Ailment.Burn, 200), Is.False);
            Assert.That(enc.PlayerCombatant.Ailments.IsActive(Ailment.Soaked, 200), Is.True);
            // f1 retains its own status while off-selected.
            Assert.That(f1.Combatant.Book.StacksOf("status_debuff_move", 0, 200), Is.EqualTo(1));
            Assert.That(f1.Combatant.Ailments.IsActive(Ailment.Burn, 200), Is.True);

            var totals = new ModifierTotals();
            enc.PlayerCombatant.Book.Collect(200, enc.PlayerCombatant.Hp, enc.PlayerCombatant.MaxHp, totals);
            Assert.That(totals.MoveSpeedPercent, Is.EqualTo(20 + 40), "player gear + f2 buff both apply");

            // 4. Switch back after 2s lockout: player status returns to f1's status.
            enc.Tick(2250, 50, pos, Free, f2.Id);
            Assert.That(enc.TrySwitchPlayerMoveSet(f1.Id, 2250), Is.True);
            Assert.That(enc.PlayerCombatant.Book.StacksOf("status_debuff_move", 0, 2250), Is.EqualTo(1));
            Assert.That(enc.PlayerCombatant.Book.StacksOf("f2_haste", 0, 2250), Is.Zero);
            Assert.That(enc.PlayerCombatant.Ailments.IsActive(Ailment.Burn, 2250), Is.True);
            Assert.That(enc.PlayerCombatant.Ailments.IsActive(Ailment.Soaked, 2250), Is.False);

            // 5. Forced switch on f1 faint immediately syncs player status back to f2.
            KnockOutUnit(enc, f1.Id, 2300);
            enc.Tick(2350, 50, pos, Free, f1.Id);
            Assert.That(enc.ActivePlayerMoveSetUnitId, Is.EqualTo(f2.Id));
            Assert.That(enc.PlayerCombatant.Book.StacksOf("f2_haste", 0, 2350), Is.EqualTo(1));
            Assert.That(enc.PlayerCombatant.Ailments.IsActive(Ailment.Soaked, 2350), Is.True);
        }

        [Test]
        public void Frozen_follows_selected_creature_and_NotifyPlayerRolled_updates_burn_and_sunder()
        {
            MoveDef allyMove = MakeMove("p_frz_tap", Element.Metal, 10, 1000);
            CreatureDef d1 = MakeCreature("frz_d1", 300, 100, 100, allyMove, null);
            CreatureDef d2 = MakeCreature("frz_d2", 300, 100, 100, allyMove, null);

            var enc = new Encounter(_planet, _balance, new FlatSurface(), 406UL);
            var vitals = new PlayerVitals(_balance.Player);
            enc.AttachPlayer(vitals, 100, 100);
            float3 dir = math.normalize(new float3(0f, 1f, 0f));
            float3 pos = _planet.ToWorld(dir, 0f);
            EncounterUnit f1 = enc.AddCreature(EncounterSide.Player, d1, null, dir, 15);
            EncounterUnit f2 = enc.AddCreature(EncounterSide.Player, d2, null, dir, 15);
            enc.Field(f1.Id, dir, false, 0);
            enc.Field(f2.Id, dir, false, 0);
            enc.SetPlayerHpPool(new[] { f1.Id, f2.Id });
            enc.SetPlayerMasterMode(true);

            MoveDef wildMove = MakeMove("w_frz_tap", Element.Water, 10, 1000);
            wildMove.SetWindup(5000);
            EncounterUnit wild = enc.AddWildT(MakeCreature("frz_w", 500, 100, 100, wildMove, null), null,
                math.normalize(new float3(0.002f, 1f, 0f)), 15);
            enc.Provoke(wild.Id);

            // Freeze f1 -> player cannot cast or block.
            f1.Combatant.Ailments.ApplyBuildup(Ailment.Frostbite, 150, 100, 0, false, false, 1000, 1000, 100, 100, LevelCurve.PpmOne, f1.Combatant.MaxHp, 100);
            enc.SetPlayerBlockHeld(true, 100);
            enc.Tick(100, 50, pos, Free, f1.Id);
            Assert.That(enc.PlayerCombatant.Ailments.IsFrozen(100), Is.True);
            Assert.That(enc.IsPlayerBlocking, Is.False);
            Assert.That(enc.TryPlayerCast(0, wild.Id, pos, new float3(1f, 0f, 0f), 100), Is.False);

            // Switch to unfrozen f2 -> player can block and cast immediately.
            Assert.That(enc.TrySwitchPlayerMoveSet(f2.Id, 150), Is.True);
            enc.Tick(150, 50, pos, Free, f2.Id);
            Assert.That(enc.PlayerCombatant.Ailments.IsFrozen(150), Is.False);
            Assert.That(enc.IsPlayerBlocking, Is.True);
            enc.SetPlayerBlockHeld(false, 200);
            enc.Tick(200, 50, pos, Free, f2.Id);
            Assert.That(enc.TryPlayerCast(0, wild.Id, pos, new float3(1f, 0f, 0f), 200), Is.True);

            // NotifyPlayerRolled contracts & effects: Burn shortened by 2s and Sunder triggers laceration damage.
            Assert.Throws<ContractException>(() => enc.NotifyPlayerRolled(150));
            f2.Combatant.Ailments.ApplyBuildup(Ailment.Burn, 150, 100, 0, false, false, 1000, 1000, 100, 100, LevelCurve.PpmOne, f2.Combatant.MaxHp, 200);
            f2.Combatant.Ailments.ApplyBuildup(Ailment.Sunder, 150, 100, 0, false, false, 1000, 1000, 100, 100, LevelCurve.PpmOne, f2.Combatant.MaxHp, 200);
            int hpBeforeSunder = f2.Combatant.Hp;
            // Base burn duration 6000 ms -> after 3 rolls (3 x 2000 ms) at 200 ms, burn expires immediately.
            enc.NotifyPlayerRolled(200);
            Assert.That(f2.Combatant.Hp, Is.LessThan(hpBeforeSunder), "Sunder laceration damages selected beast on roll");
            enc.NotifyPlayerRolled(200);
            enc.NotifyPlayerRolled(200);
            Assert.That(f2.Combatant.Ailments.IsActive(Ailment.Burn, 200), Is.False, "3 rolls extinguish 6s Burn");
        }

        [Test]
        public void Element_mastery_floor_on_active_follower_syncs_and_updates_on_switch()
        {
            MoveDef m1 = MakeMove("m_flr1", Element.Water, 20, 500);
            MoveDef m2 = MakeMove("m_flr2", Element.Water, 20, 500);
            CreatureDef d1 = MakeCreature("c_flr1", 500, 100, 100, m1, null, Element.Fire, 20);
            CreatureDef d2 = MakeCreature("c_flr2", 500, 100, 100, m2, null, Element.Fire, 20);

            var enc = new Encounter(_planet, _balance, new FlatSurface(), 407UL);
            enc.AttachPlayer(new PlayerVitals(_balance.Player), 100, 100);
            float3 dir = math.normalize(new float3(0f, 1f, 0f));
            EncounterUnit f1 = enc.AddCreature(EncounterSide.Player, d1, null, dir, 15);
            EncounterUnit f2 = enc.AddCreature(EncounterSide.Player, d2, null, dir, 15);
            f1.Combatant.SetElementMasteryFloor(Element.Water, true);
            enc.Field(f1.Id, dir, false, 0);
            enc.Field(f2.Id, dir, false, 0);
            enc.SetPlayerHpPool(new[] { f1.Id, f2.Id });
            enc.SetPlayerMasterMode(true);

            Assert.That(enc.PlayerCombatant.EffectiveMasteryPercent(Element.Water, 0), Is.EqualTo(100));
            Assert.That(enc.TrySwitchPlayerMoveSet(f2.Id, 100), Is.True);
            Assert.That(enc.PlayerCombatant.EffectiveMasteryPercent(Element.Water, 100), Is.LessThan(100));
        }

        [Test]
        public void RestoreUnitHp_sets_persistent_hp_including_zero_and_enforces_contracts()
        {
            MoveDef m = MakeMove("m_rhp", Element.Fire, 20, 500);
            CreatureDef d = MakeCreature("c_rhp", 500, 100, 100, m, null);
            var enc = new Encounter(_planet, _balance, new FlatSurface(), 408UL);
            var vitals = new PlayerVitals(_balance.Player);
            enc.AttachPlayer(vitals, 100, 100);
            float3 dir = math.normalize(new float3(0f, 1f, 0f));

            EncounterUnit f1 = enc.AddCreature(EncounterSide.Player, d, null, dir, 15);
            EncounterUnit f2 = enc.AddCreature(EncounterSide.Player, d, null, dir, 15);
            EncounterUnit wild = enc.AddWildT(d, null, dir, 15);
            enc.SetPlayerHpPool(new[] { f1.Id, f2.Id });
            enc.SetPlayerMasterMode(true);

            int maxHp = f1.Combatant.MaxHp;
            enc.RestoreUnitHp(f1.Id, maxHp / 2);
            enc.RestoreUnitHp(f2.Id, 0);

            Assert.That(f1.Combatant.Hp, Is.EqualTo(maxHp / 2));
            Assert.That(f2.Combatant.Hp, Is.Zero);
            Assert.That(f2.Combatant.IsFainted, Is.True);
            Assert.That(vitals.Hp, Is.EqualTo(maxHp / 2));
            Assert.That(vitals.MaxHp, Is.EqualTo(maxHp * 2));

            // Preconditions: wild side, negative/over-max HP, and fielded unit throw ContractException.
            Assert.Throws<ContractException>(() => enc.RestoreUnitHp(wild.Id, 1));
            Assert.Throws<ContractException>(() => enc.RestoreUnitHp(f1.Id, -1));
            Assert.Throws<ContractException>(() => enc.RestoreUnitHp(f1.Id, maxHp + 1));

            enc.Field(f1.Id, dir, false, 0);
            Assert.Throws<ContractException>(() => enc.RestoreUnitHp(f1.Id, 10));
        }
    }
}
