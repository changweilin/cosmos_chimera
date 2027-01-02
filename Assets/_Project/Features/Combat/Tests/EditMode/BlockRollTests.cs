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
    // REQ: docs/design/combat.md#格擋 (Q-C56) and #完美閃避 (Q-C55: the main creature rolls).
    public sealed class BlockRollTests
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
            foreach (Object o in _created) Object.DestroyImmediate(o);
            _created.Clear();
        }

        private MoveDef Move(string id, int power, int cooldownMs, int windupMs, int rangeMm = 4000,
            MoveShape shape = MoveShape.Front)
        {
            var m = ScriptableObject.CreateInstance<MoveDef>();
            _created.Add(m);
            m.SetId(id);
            m.Set(Element.Fire, MoveKind.Damage, power, null, 0, 0, cooldownMs, 100, RangeClass.Melee, shape, rangeMm,
                MoveMovement.None, BurstOrigin.Caster);
            m.SetWindup(windupMs);
            return m;
        }

        private CreatureDef Creature(string id, MoveDef move, int agi = 25)
        {
            var c = ScriptableObject.CreateInstance<CreatureDef>();
            _created.Add(c);
            c.SetId(id);
            TestWild.WithHabit(c, Habit.Tolerant).Set("line_" + id, CreatureStage.Juvenile, CreatureSizeClass.M, AiStyle.Hold, null, null, 0,
                new List<EvolutionMaterial>(), new int[10], new List<ElementValue> { new ElementValue(Element.Fire, 15) },
                new CreatureStats(200, agi, 25, 25, 25, 25), move, null, "{}", false);
            return c;
        }

        // The defender's own move cannot reach (0.1 m), so it never draws from the combat stream and two runs that differ
        // only in blocking consume the same rolls.
        private Encounter Arena(int wildPower, int wildCooldownMs, int wildWindupMs, out EncounterUnit mine,
            out EncounterUnit wild, ulong seed = 7, int blockReductionMod = 0, MoveShape wildShape = MoveShape.Front)
        {
            var e = new Encounter(_planet, _balance, new FlatSurface(), seed);
            mine = e.AddCreature(EncounterSide.Player, Creature("m", Move("tap", 1, 600000, 0, 100), 1), null, AtMeters(0f), 30);
            if (blockReductionMod != 0)
            {
                mine.Combatant.Book.SetEquipmentEffects(new[]
                    { new EffectSpec(EffectType.BlockReductionMod, false, default, blockReductionMod, 0, 1) });
            }

            wild = e.AddWildT(Creature("w", Move("bite", wildPower, wildCooldownMs, wildWindupMs, 4000, wildShape)), null,
                AtMeters(1.5f), 30);
            e.Field(mine.Id, AtMeters(0f), false, 0);
            return e;
        }

        private float3 Feet => _planet.ToWorld(AtMeters(-30f), 0f);

        private static float3 AtMeters(float meters)
        {
            float a = meters / R;
            return math.normalize(new float3(math.sin(a), math.cos(a), 0f));
        }

        private static bool Has(Encounter e, EncounterEventKind kind, int source, int target = int.MinValue)
        {
            foreach (EncounterEvent ev in e.Events)
            {
                if (ev.Kind == kind && ev.SourceId == source && (target == int.MinValue || ev.TargetId == target)) return true;
            }

            return false;
        }

        private static int Amount(Encounter e, EncounterEventKind kind, int source, int target)
        {
            foreach (EncounterEvent ev in e.Events)
            {
                if (ev.Kind == kind && ev.SourceId == source && ev.TargetId == target) return ev.Amount;
            }

            return -1;
        }

        private int FirstHitDamage(bool hold, bool shield = false, int blockReductionMod = 0)
        {
            Encounter e = Arena(40, 1000, 0, out EncounterUnit mine, out EncounterUnit wild, 7, blockReductionMod);
            if (shield) mine.Combatant.SetWeapons(new WeaponLoadout(0, default, default, 0, 0, true));
            // Hold block from t = -300 so by the time the wild strikes (t >= 50) the press-to-parry window has elapsed.
            if (hold)
            {
                e.SetBlockHeld(mine.Id, true, -300);
            }

            for (long t = Dt; t <= 5000; t += Dt)
            {
                e.Tick(t, Dt, Feet, Free, mine.Id);
                int dmg = Amount(e, EncounterEventKind.Hit, wild.Id, mine.Id);
                if (dmg < 0) continue;
                Assert.That(Has(e, EncounterEventKind.Blocked, wild.Id, mine.Id), Is.EqualTo(hold));
                Assert.That(Has(e, EncounterEventKind.PerfectBlock, wild.Id, mine.Id), Is.False);
                return dmg;
            }

            Assert.Fail("wild never hit");
            return -1;
        }

        [Test]
        public void A_held_block_keeps_65_percent_of_the_damage()
        {
            int open = FirstHitDamage(false);
            int blocked = FirstHitDamage(true);
            Assert.That(open, Is.GreaterThan(1));
            int expected = (open * (1000 - _balance.Block.BasePermille) + 500) / 1000;
            Assert.That(blocked, Is.EqualTo(expected));
        }

        [Test]
        public void A_shield_raises_the_block_to_shield_permille_and_does_nothing_unblocked()
        {
            int open = FirstHitDamage(false);
            Assert.That(FirstHitDamage(false, true), Is.EqualTo(open), "a shield only matters while blocking");
            int expected = (open * (1000 - _balance.Block.ShieldPermille) + 500) / 1000;
            Assert.That(FirstHitDamage(true, true), Is.EqualTo(expected));
            Assert.That(_balance.Block.ShieldPermille, Is.GreaterThan(_balance.Block.BasePermille));
            Assert.Throws<ContractException>(() => new BlockTuning(350, 400, 2000, 250, 1500, 150, 500, 25, 349));
        }

        [Test]
        public void A_blocking_main_never_casts_and_its_windup_is_cancelled()
        {
            var e = new Encounter(_planet, _balance, new FlatSurface(), 3);
            EncounterUnit mine = e.AddCreature(EncounterSide.Player, Creature("m", Move("slow", 5, 5000, 600)), null, AtMeters(0f), 30);
            EncounterUnit wild = e.AddWildT(Creature("w", Move("nip", 1, 600000, 0, 100)), null,
                AtMeters(1.5f), 30);
            e.Field(mine.Id, AtMeters(0f), false, 0);
            long t = Dt;
            for (; t <= 3000 && mine.WindupSlot == EncounterUnit.NoWindup; t += Dt) e.Tick(t, Dt, Feet, Free, mine.Id);
            Assert.That(mine.WindupSlot, Is.EqualTo(0), "mine started a windup");

            e.SetBlockHeld(mine.Id, true, t);
            e.Tick(t, Dt, Feet, Free, mine.Id);
            Assert.That(mine.IsBlocking, Is.True);
            Assert.That(Has(e, EncounterEventKind.Interrupted, mine.Id), Is.True);
            Assert.That(mine.WindupSlot, Is.EqualTo(EncounterUnit.NoWindup));
            for (t += Dt; t <= 12000; t += Dt)
            {
                e.Tick(t, Dt, Feet, Free, mine.Id);
                Assert.That(Has(e, EncounterEventKind.Cast, mine.Id), Is.False, "cast while blocking at " + t);
            }

            Assert.That(wild.Combatant.Hp, Is.EqualTo(wild.Combatant.MaxHp));
        }

        [Test]
        public void A_support_blocks_automatically_while_a_wild_windup_targets_it()
        {
            var e = new Encounter(_planet, _balance, new FlatSurface(), 5);
            // The main stays unfielded so the wild's only target is the support.
            EncounterUnit main = e.AddCreature(EncounterSide.Player, Creature("main", Move("tap0", 1, 600000, 0, 100)), null,
                AtMeters(-60f), 30);
            EncounterUnit support = e.AddCreature(EncounterSide.Player, Creature("s", Move("tap", 1, 600000, 0, 100), 1), null,
                AtMeters(0f), 30);
            EncounterUnit wild = e.AddWildT(Creature("w", Move("bite", 40, 2000, 300)), null,
                AtMeters(1.5f), 30);
            e.Field(support.Id, AtMeters(0f), false, 0);

            bool sawWindup = false;
            for (long t = Dt; t <= 6000; t += Dt)
            {
                bool wasTargeted = wild.WindupSlot != EncounterUnit.NoWindup;
                e.Tick(t, Dt, Feet, Free, main.Id);
                if (wasTargeted)
                {
                    sawWindup = true;
                    Assert.That(support.IsBlocking, Is.True, "support blocks during the wild windup at " + t);
                }
                else if (wild.WindupSlot == EncounterUnit.NoWindup)
                {
                    Assert.That(support.IsBlocking, Is.False, "no windup, no block at " + t);
                }

                if (Has(e, EncounterEventKind.Hit, wild.Id, support.Id))
                {
                    Assert.That(Has(e, EncounterEventKind.Blocked, wild.Id, support.Id), Is.True);
                    Assert.That(Has(e, EncounterEventKind.PerfectBlock, wild.Id, support.Id), Is.False, "a support is never perfect");
                    return;
                }
            }

            Assert.That(sawWindup, Is.True);
            Assert.Fail("wild never hit the support");
        }

        [TestCase(SupportMode.FreeAllOut)]
        [TestCase(SupportMode.FocusAllOut)]
        public void An_all_out_support_never_blocks(SupportMode mode)
        {
            var e = new Encounter(_planet, _balance, new FlatSurface(), 5);
            EncounterUnit main = e.AddCreature(EncounterSide.Player, Creature("main", Move("tap0", 1, 600000, 0, 100)), null,
                AtMeters(-60f), 30);
            EncounterUnit support = e.AddCreature(EncounterSide.Player, Creature("s", Move("tap", 1, 600000, 0, 100), 1), null,
                AtMeters(0f), 30);
            EncounterUnit wild = e.AddWildT(Creature("w", Move("bite", 40, 2000, 300)), null,
                AtMeters(1.5f), 30);
            e.Field(support.Id, AtMeters(0f), false, 0);
            e.SetSupportMode(mode);

            for (long t = Dt; t <= 6000; t += Dt)
            {
                e.Tick(t, Dt, Feet, Free, main.Id);
                Assert.That(support.IsBlocking, Is.False, "all-out at " + t);
                if (Has(e, EncounterEventKind.Hit, wild.Id, support.Id))
                {
                    Assert.That(Has(e, EncounterEventKind.Blocked, wild.Id, support.Id), Is.False);
                    return;
                }
            }

            Assert.Fail("wild never hit the support");
        }

        // Main at 0 m locked on a wild behind it (-3 m); a second wild sits next to the support (+3.5 m).
        private EncounterUnit SupportTargetAfterOneTick(SupportMode mode, out EncounterUnit nearSupport, out EncounterUnit nearMain)
        {
            var e = new Encounter(_planet, _balance, new FlatSurface(), 5);
            EncounterUnit main = e.AddCreature(EncounterSide.Player, Creature("main", Move("tap0", 1, 600000, 0, 100)), null,
                AtMeters(0f), 30);
            EncounterUnit support = e.AddCreature(EncounterSide.Player, Creature("s", Move("tap", 1, 600000, 0, 100)), null,
                AtMeters(2f), 30);
            nearSupport = e.AddWildT(Creature("a", Move("nip", 1, 600000, 0, 100)), null, AtMeters(3.5f), 30);
            nearMain = e.AddWildT(Creature("b", Move("nip", 1, 600000, 0, 100)), null, AtMeters(-3f), 30);
            e.Field(main.Id, AtMeters(0f), false, 0);
            e.Field(support.Id, AtMeters(2f), false, 0);
            e.SetSupportMode(mode);
            Assert.That(e.SupportMode, Is.EqualTo(mode));
            e.Tick(Dt, Dt, Feet, new AiCommand(AiCommandKind.Focus, nearMain.Id), main.Id);
            Assume.That(main.TargetId, Is.EqualTo(nearMain.Id));
            return support;
        }

        [TestCase(SupportMode.Free)]
        [TestCase(SupportMode.FreeAllOut)]
        public void A_free_support_picks_its_nearest_enemy(SupportMode mode)
        {
            EncounterUnit support = SupportTargetAfterOneTick(mode, out EncounterUnit nearSupport, out _);
            Assert.That(support.TargetId, Is.EqualTo(nearSupport.Id));
        }

        [TestCase(SupportMode.Focus)]
        [TestCase(SupportMode.FocusAllOut)]
        public void A_focus_support_takes_the_mains_target(SupportMode mode)
        {
            EncounterUnit support = SupportTargetAfterOneTick(mode, out _, out EncounterUnit nearMain);
            Assert.That(support.TargetId, Is.EqualTo(nearMain.Id));
        }

        [Test]
        public void Support_mode_defaults_to_free_and_rejects_undefined_values()
        {
            var e = new Encounter(_planet, _balance, new FlatSurface(), 5);
            Assert.That(e.SupportMode, Is.EqualTo(SupportMode.Free));
            Assert.Throws<ContractException>(() => e.SetSupportMode((SupportMode)4));
        }

        // Waits for the wild's 300 ms windup to start, then presses block `pressBeforeHitMs` before it lands (GD-02).
        private Encounter PressBeforeHit(int pressBeforeHitMs, out bool perfect, out bool blocked)
        {
            return PressBeforeHit(pressBeforeHitMs, out perfect, out blocked, out _, out _);
        }

        private Encounter PressBeforeHit(int pressBeforeHitMs, out bool perfect, out bool blocked, out EncounterUnit mine,
            out EncounterUnit wild, int blockReductionMod = 0, ShieldTrait? shield = null, MoveShape wildShape = MoveShape.Front,
            int wildPower = 40)
        {
            Encounter e = Arena(wildPower, 2000, 300, out mine, out wild, 7, blockReductionMod, wildShape);
            if (shield.HasValue) mine.Combatant.SetWeapons(ShieldOnly(shield.Value));
            long hitAt = -1;
            for (long t = Dt; t <= 8000; t += Dt)
            {
                if (hitAt > 0 && t == hitAt - pressBeforeHitMs) e.SetBlockHeld(mine.Id, true, t);
                e.Tick(t, Dt, Feet, Free, mine.Id);
                if (hitAt < 0 && Has(e, EncounterEventKind.Cast, wild.Id)) hitAt = wild.WindupEndsAtMs;
                if (!Has(e, EncounterEventKind.Hit, wild.Id, mine.Id)) continue;
                Assert.That(t, Is.EqualTo(hitAt));
                perfect = Has(e, EncounterEventKind.PerfectBlock, wild.Id, mine.Id);
                blocked = Has(e, EncounterEventKind.Blocked, wild.Id, mine.Id);
                return e;
            }

            Assert.Fail("wild never hit");
            perfect = blocked = false;
            return e;
        }

        [Test]
        public void Pressing_within_the_window_is_a_perfect_block_with_zero_damage_and_zero_stance()
        {
            PressBeforeHit(150, out bool perfect, out bool blocked, out EncounterUnit mine, out _);
            Assert.That(perfect, Is.True);
            Assert.That(blocked, Is.True);
            Assert.That(mine.Combatant.Hp, Is.EqualTo(mine.Combatant.MaxHp), "GD-02: perfect block takes 0 damage");
            Assert.That(mine.StanceGaugeMilli, Is.Zero, "GD-02: perfect block adds 0 stance");
        }

        [Test]
        public void A_perfect_block_reflects_damage_that_fills_the_attackers_stagger_gauge()
        {
            Encounter e = PressBeforeHit(150, out bool perfect, out _, out EncounterUnit mine,
                out EncounterUnit wild);
            Assert.That(perfect, Is.True);
            int reflected = Amount(e, EncounterEventKind.Reflected, mine.Id, wild.Id);
            Assert.That(reflected, Is.GreaterThan(0));
            Assert.That(wild.Combatant.MaxHp - wild.Combatant.Hp, Is.EqualTo(reflected));
            Assert.That(wild.StaggerGaugeMilli, Is.EqualTo(reflected * 1000L));
            int taken = Amount(e, EncounterEventKind.Hit, wild.Id, mine.Id);
            Assert.That(taken, Is.Zero, "GD-02: perfect block negates all incoming damage");
        }

        [Test]
        public void Armor_block_reduction_adds_to_the_block_value()
        {
            int open = FirstHitDamage(false);
            int blocked = FirstHitDamage(true, false, 20);
            int expected = (open * (1000 - _balance.Block.BasePermille - 200) + 500) / 1000;
            Assert.That(blocked, Is.EqualTo(expected));
        }

        [Test]
        public void A_block_value_over_100_percent_takes_no_damage()
        {
            Assert.That(FirstHitDamage(true, true, 40), Is.Zero, "shield 75 % + 40 points saturates at 100 %");
        }

        [Test]
        public void Block_value_over_100_percent_raises_the_perfect_block_reflect()
        {
            Encounter plain = PressBeforeHit(150, out _, out _, out EncounterUnit m0,
                out EncounterUnit w0);
            int baseReflect = Amount(plain, EncounterEventKind.Reflected, m0.Id, w0.Id);
            // 35 % base + 90 points = 125 %: the extra 25 points double the 25 % reflect.
            Encounter boosted = PressBeforeHit(150, out bool perfect, out _,
                out EncounterUnit m1, out EncounterUnit w1, 90);
            Assert.That(perfect, Is.True);
            Assert.That(Amount(boosted, EncounterEventKind.Hit, w1.Id, m1.Id), Is.Zero);
            int reflected = Amount(boosted, EncounterEventKind.Reflected, m1.Id, w1.Id);
            Assert.That(baseReflect, Is.GreaterThan(0));
            Assert.That(reflected, Is.InRange(baseReflect * 2 - 1, baseReflect * 2 + 1));
        }

        [Test]
        public void An_early_press_outside_the_window_is_a_normal_block_with_no_reflect()
        {
            Encounter e = PressBeforeHit(_balance.Block.PerfectWindowMs + 20, out bool perfect, out bool blocked,
                out EncounterUnit mine, out EncounterUnit wild);
            Assert.That(perfect, Is.False);
            Assert.That(blocked, Is.True);
            Assert.That(Has(e, EncounterEventKind.Reflected, mine.Id, wild.Id), Is.False);
            Assert.That(wild.Combatant.Hp, Is.EqualTo(wild.Combatant.MaxHp));
            Assert.That(mine.StanceGaugeMilli, Is.GreaterThan(0L), "normal block accumulates stance");
        }

        [Test]
        public void Rapid_block_spam_respects_perfect_cooldown_and_successful_parry_resets_it()
        {
            Encounter e = Arena(40, 2000, 300, out EncounterUnit mine, out EncounterUnit wild);
            Assert.That(_balance.Block.PerfectCooldownMs, Is.EqualTo(450));
            // First press at t=100 arms parry window and sets readyAt = 100 + 450 = 550.
            e.SetBlockHeld(mine.Id, true, 100);
            e.SetBlockHeld(mine.Id, false, 150);
            // Second press at t=300 (before 550) must NOT arm a perfect window.
            e.SetBlockHeld(mine.Id, true, 300);
            Assert.That(mine.BlockPressedAtMs, Is.LessThan(0L), "whiff cooldown prevents parry spam");
            e.SetBlockHeld(mine.Id, false, 350);
            // Press after cooldown expires at t=550 arms again.
            e.SetBlockHeld(mine.Id, true, 550);
            Assert.That(mine.BlockPressedAtMs, Is.EqualTo(550L), "parry re-arms after cooldown");

            // Successful parry resets cooldown immediately so consecutive hits can be parried.
            Encounter e2 = Arena(40, 2000, 300, out EncounterUnit m2, out EncounterUnit w2);
            long hitAt = -1;
            bool parried = false;
            for (long t = Dt; t <= 8000; t += Dt)
            {
                if (hitAt >= 0 && t == hitAt - 50)
                {
                    e2.SetBlockHeld(m2.Id, true, t);
                }
                e2.Tick(t, Dt, Feet, Free, m2.Id);
                if (hitAt < 0 && Has(e2, EncounterEventKind.Cast, w2.Id)) hitAt = w2.WindupEndsAtMs;
                if (Has(e2, EncounterEventKind.PerfectBlock, w2.Id, m2.Id))
                {
                    parried = true;
                    Assert.That(m2.ParryReadyAtMs, Is.LessThanOrEqualTo(t), "successful parry resets whiff cooldown");
                    break;
                }
            }
            Assert.That(parried, Is.True);
        }

        [Test]
        public void Pressing_after_the_hit_misses_the_block()
        {
            Encounter e = Arena(40, 2000, 300, out EncounterUnit mine, out EncounterUnit wild);
            long hitAt = -1;
            for (long t = Dt; t <= 8000; t += Dt)
            {
                e.Tick(t, Dt, Feet, Free, mine.Id);
                if (hitAt < 0 && Has(e, EncounterEventKind.Cast, wild.Id)) hitAt = wild.WindupEndsAtMs;
                if (!Has(e, EncounterEventKind.Hit, wild.Id, mine.Id)) continue;
                Assert.That(Has(e, EncounterEventKind.PerfectBlock, wild.Id, mine.Id), Is.False);
                Assert.That(Has(e, EncounterEventKind.Blocked, wild.Id, mine.Id), Is.False);
                return;
            }

            Assert.Fail("wild never hit");
        }

        [Test]
        public void A_full_stance_gauge_breaks_the_guard()
        {
            Encounter e = Arena(400, 500, 0, out EncounterUnit mine, out EncounterUnit wild);
            e.SetBlockHeld(mine.Id, true, -300);
            int capacity = _balance.Block.CapacityHp(mine.Combatant.MaxHp);
            for (long t = Dt; t <= 20000; t += Dt)
            {
                e.Tick(t, Dt, Feet, Free, mine.Id);
                Assert.That(mine.Combatant.IsFainted, Is.False, "stance (40 %) must fill before 65 % blocked hits faint it");
                if (!Has(e, EncounterEventKind.GuardBroken, wild.Id, mine.Id))
                {
                    Assert.That(mine.StanceGauge, Is.LessThan(capacity));
                    continue;
                }

                Assert.That(mine.IsGuardBroken(t), Is.True);
                Assert.That(mine.IsBlocking, Is.False);
                Assert.That(mine.StanceGauge, Is.Zero);
                long until = mine.GuardBrokenUntilMs;
                Assert.That(until, Is.EqualTo(t + _balance.Block.GuardBreakMs));
                float3 at = mine.Position;
                e.Remove(wild.Id);
                e.Tick(t + Dt, Dt, Feet, Free, mine.Id);
                Assert.That(mine.IsBlocking, Is.False, "no block while broken, key still held");
                Assert.That(math.distance(at, mine.Position), Is.LessThan(1e-4f), "no movement while broken");
                return;
            }

            Assert.Fail("guard never broke");
        }

        [Test]
        public void Stance_recovers_only_after_the_regen_delay_without_blocking()
        {
            Encounter e = Arena(40, 1000, 0, out EncounterUnit mine, out EncounterUnit wild);
            e.SetBlockHeld(mine.Id, true, -300);
            long t = Dt;
            for (; t <= 5000 && mine.StanceGauge == 0; t += Dt) e.Tick(t, Dt, Feet, Free, mine.Id);
            Assert.That(mine.StanceGauge, Is.GreaterThan(0));

            e.Remove(wild.Id);
            e.SetBlockHeld(mine.Id, false, t);
            int filled = mine.StanceGauge;
            long lastBlockingTick = t - Dt;
            for (; t < lastBlockingTick + _balance.Block.StanceRegenDelayMs; t += Dt) e.Tick(t, Dt, Feet, Free, mine.Id);
            Assert.That(mine.StanceGauge, Is.EqualTo(filled), "no recovery inside the delay");
            for (long end = t + 10000; t <= end; t += Dt) e.Tick(t, Dt, Feet, Free, mine.Id);
            Assert.That(mine.StanceGauge, Is.Zero);
        }

        // Rolls `rollBeforeHitMs` before the wild's 300 ms windup lands.
        private Encounter RollBeforeHit(int rollBeforeHitMs, out EncounterUnit mine, out EncounterUnit wild, out long hitAt)
        {
            Encounter e = Arena(40, 2000, 300, out mine, out wild);
            hitAt = -1;
            for (long t = Dt; t <= 8000; t += Dt)
            {
                if (hitAt > 0 && t == hitAt - rollBeforeHitMs) Assert.That(e.TryRoll(mine.Id, t, float3.zero), Is.True);
                e.Tick(t, Dt, Feet, Free, mine.Id);
                if (hitAt < 0 && Has(e, EncounterEventKind.Cast, wild.Id)) hitAt = wild.WindupEndsAtMs;
                if (hitAt > 0 && t == hitAt) return e;
            }

            Assert.Fail("wild never cast");
            return e;
        }

        [Test]
        public void A_roll_just_before_the_hit_is_a_perfect_dodge_that_staggers_the_attacker()
        {
            Encounter e = RollBeforeHit(100, out EncounterUnit mine, out EncounterUnit wild, out long hitAt);
            Assert.That(Has(e, EncounterEventKind.Miss, wild.Id, mine.Id), Is.True);
            Assert.That(mine.Combatant.Hp, Is.EqualTo(mine.Combatant.MaxHp));
            Assert.That(Has(e, EncounterEventKind.PerfectDodge, wild.Id, mine.Id), Is.True);
            Assert.That(Has(e, EncounterEventKind.Staggered, mine.Id, wild.Id), Is.True);
            Assert.That(wild.IsStaggered(hitAt), Is.True);
        }

        [Test]
        public void An_early_roll_still_has_i_frames_but_no_perfect_dodge()
        {
            int early = _balance.CreatureRoll.PerfectDodgeMs + Dt;
            Assume.That(early, Is.LessThan(_balance.CreatureRoll.InvulnerableMs));
            Encounter e = RollBeforeHit(early, out EncounterUnit mine, out EncounterUnit wild, out long hitAt);
            Assert.That(Has(e, EncounterEventKind.Miss, wild.Id, mine.Id), Is.True);
            Assert.That(Has(e, EncounterEventKind.PerfectDodge, wild.Id, mine.Id), Is.False);
            Assert.That(wild.IsStaggered(hitAt), Is.False);
        }

        [Test]
        public void Rolls_respect_the_cooldown()
        {
            Encounter e = Arena(1, 600000, 0, out EncounterUnit mine, out _);
            Assert.That(e.TryRoll(mine.Id, 100, float3.zero), Is.True);
            Assert.That(e.TryRoll(mine.Id, 100 + _balance.CreatureRoll.CooldownMs - 1, float3.zero), Is.False);
            Assert.That(e.TryRoll(mine.Id, 100 + _balance.CreatureRoll.CooldownMs, float3.zero), Is.True);
            Assert.That(mine.RollStartedAtMs, Is.EqualTo(100 + _balance.CreatureRoll.CooldownMs));
        }

        [Test]
        public void Rolling_out_of_a_windup_cancels_it_and_refunds_the_cooldown()
        {
            var e = new Encounter(_planet, _balance, new FlatSurface(), 3);
            EncounterUnit mine = e.AddCreature(EncounterSide.Player, Creature("m", Move("slow", 5, 5000, 600)), null, AtMeters(0f), 30);
            e.AddWildT(Creature("w", Move("nip", 1, 600000, 0, 100)), null, AtMeters(1.5f), 30);
            e.Field(mine.Id, AtMeters(0f), false, 0);
            long t = Dt;
            for (; t <= 3000 && mine.WindupSlot == EncounterUnit.NoWindup; t += Dt) e.Tick(t, Dt, Feet, Free, mine.Id);
            Assume.That(mine.WindupSlot, Is.EqualTo(0));

            Assert.That(e.TryRoll(mine.Id, t, float3.zero), Is.True);
            e.Tick(t, Dt, Feet, Free, mine.Id);
            Assert.That(Has(e, EncounterEventKind.Interrupted, mine.Id), Is.True);
            Assert.That(mine.WindupSlot, Is.EqualTo(EncounterUnit.NoWindup));
            Assert.That(mine.Combatant.Cooldowns.IsReady(0, t), Is.True, "cooldown refunded");
        }

        [Test]
        public void A_roll_travels_its_height_scaled_distance_in_the_given_direction()
        {
            Encounter e = Arena(1, 600000, 0, out EncounterUnit mine, out EncounterUnit wild);
            e.Remove(wild.Id);
            float3 start = mine.Position;
            float3 up = _planet.ToDirection(start);
            float3 west = -PlanetFrame.FromUp(up).East;
            Assert.That(e.TryRoll(mine.Id, 100, west), Is.True);
            int duration = _balance.CreatureRoll.DurationMs;
            long t = 100 + Dt;
            for (; t < 100 + duration / 2; t += Dt) e.Tick(t, Dt, Feet, Free, mine.Id);
            float expected = 2f * mine.CollisionRadiusM * _balance.CreatureRoll.DistanceHeightPermille / 1000f;
            float half = math.distance(start, mine.Position);
            Assert.That(half, Is.GreaterThan(0.2f * expected).And.LessThan(0.8f * expected), "constant speed, not a jump");
            for (; t <= 100 + duration; t += Dt) e.Tick(t, Dt, Feet, Free, mine.Id);
            Assert.That(math.distance(start, mine.Position), Is.EqualTo(expected).Within(0.02f));
            Assert.That(math.dot(math.normalize(mine.Position - start), west), Is.GreaterThan(0.99f));
        }

        [Test]
        public void A_roll_with_no_direction_goes_backwards()
        {
            Encounter e = Arena(1, 600000, 0, out EncounterUnit mine, out EncounterUnit wild);
            e.Remove(wild.Id);
            float3 start = mine.Position;
            float3 forward = mine.Forward;
            Assert.That(e.TryRoll(mine.Id, 100, float3.zero), Is.True);
            for (long t = 100 + Dt; t <= 100 + _balance.CreatureRoll.DurationMs; t += Dt) e.Tick(t, Dt, Feet, Free, mine.Id);
            Assert.That(math.dot(math.normalize(mine.Position - start), forward), Is.LessThan(-0.99f));
        }

        [Test]
        public void An_unfielded_unit_cannot_roll()
        {
            Encounter e = Arena(1, 600000, 0, out EncounterUnit mine, out _);
            e.Unfield(mine.Id);
            Assert.That(e.TryRoll(mine.Id, 100, float3.zero), Is.False);
        }

        [Test]
        public void Wild_units_cannot_block_or_roll()
        {
            Encounter e = Arena(1, 600000, 0, out _, out EncounterUnit wild);
            Assert.Throws<ContractException>(() => e.SetBlockHeld(wild.Id, true, 0));
            Assert.Throws<ContractException>(() => e.TryRoll(wild.Id, 0, float3.zero));
            EncounterUnit mine = e.Units[0];
            Assert.Throws<ContractException>(() => e.TryRoll(mine.Id, 0, new float3(float.NaN, 0f, 0f)));
        }

        [Test]
        public void Tuning_rejects_out_of_range_values()
        {
            Assert.Throws<ContractException>(() => new BlockTuning(1001, 400, 2000, 250, 1500, 150, 500, 25, 750));
            Assert.Throws<ContractException>(() => new BlockTuning(350, 0, 2000, 250, 1500, 150, 500, 25, 750));
            Assert.Throws<ContractException>(() => new BlockTuning(350, 400, 2000, 250, 0, 150, 500, 25, 750));
            Assert.Throws<ContractException>(() => new BlockTuning(350, 400, 2000, 250, 1500, 150, 500, -1, 750));
            Assert.Throws<ContractException>(() => new BlockTuning(350, 400, 2000, 250, 1500, 150, 500, 25, 750, 0));
            Assert.Throws<ContractException>(() => new BlockTuning(350, 400, 2000, 250, 1500, 150, 500, 25, 750, 1001));
            Assert.Throws<ContractException>(() => new BlockTuning(350, 400, 2000, 250, 1500, 150, 500, 25, 750, 500, -1));
            Assert.Throws<ContractException>(() => new BlockTuning(350, 400, 2000, 250, 1500, 150, 500, 25, 750, 500, 10, 1001));
            Assert.Throws<ContractException>(() => new BlockTuning(350, 400, 2000, 250, 1500, 150, 500, 25, 750, 500, 10, 100, 0));
            Assert.Throws<ContractException>(() => new BlockTuning(350, 400, 2000, 250, 1500, 150, 500, 25, 750, 500, 10, 100, 181));
            Assert.Throws<ContractException>(() =>
                new BlockTuning(350, 400, 2000, 250, 1500, 150, 500, 25, 750, 500, 10, 100, 60, 751));
            Assert.Throws<ContractException>(() =>
                new BlockTuning(350, 400, 2000, 250, 1500, 150, 500, 25, 750, 500, 10, 100, 60, -1, 349));
            Assert.Throws<ContractException>(() =>
                new BlockTuning(350, 400, 2000, 250, 1500, 150, 500, 25, 750, 500, 10, 100, 60, -1, -1, 0));
            Assert.Throws<ContractException>(() =>
                new BlockTuning(350, 400, 2000, 250, 1500, 150, 500, 25, 750).ShieldPermilleFor((ShieldTrait)9));
            Assert.Throws<ContractException>(() => new CreatureRollTuning(600, 400, 800, 401, 1500));
            Assert.Throws<ContractException>(() => new CreatureRollTuning(600, 601, 800, 150, 1500));
            Assert.Throws<ContractException>(() => new CreatureRollTuning(600, 400, 599, 150, 1500));
            Assert.Throws<ContractException>(() => new CreatureRollTuning(600, 400, 800, 150, 10001));
            Assert.Throws<ContractException>(() => new BlockTuning(350, 400, 2000, 250, 1500, 150, 500, 25, 750).CapacityHp(0));
        }

        [Test]
        public void Direct_control_sword_and_shield_guard_attack_keeps_windup_and_deals_half_damage()
        {
            int RunDirect(in WeaponLoadout loadout, bool holdBlock, out bool castAccepted, out bool stayedBlocking)
            {
                var e = new Encounter(_planet, _balance, new FlatSurface(), 19);
                EncounterUnit mine = e.AddCreature(EncounterSide.Player, Creature("m", Move("slash", 80, 2000, 200, 4000), 30),
                    null, AtMeters(0f), 30);
                EncounterUnit wild = e.AddWildT(Creature("w", Move("nap", 1, 600000, 0, 100)), null, AtMeters(1.5f), 30);
                e.Field(mine.Id, AtMeters(0f), false, 0);
                mine.Combatant.SetWeapons(loadout);
                e.SetDirectControl(true);
                e.SetBlockHeld(mine.Id, holdBlock, Dt);
                e.Tick(Dt, Dt, Feet, Free, mine.Id);
                castAccepted = e.TryDirectCast(mine.Id, 0, wild.Id, Dt);
                int before = wild.Combatant.Hp;
                for (long t = Dt * 2; t <= Dt * 8; t += Dt)
                {
                    e.Tick(t, Dt, Feet, Free, mine.Id);
                }

                stayedBlocking = mine.IsBlocking;
                return before - wild.Combatant.Hp;
            }

            var sword = new WeaponProfile(Element.Fire, 0, 1000, 1000, WeaponRange.Melee, WeaponPolarity.Balanced,
                default, WeaponAnimGroup.Sword1H);
            var fist = new WeaponProfile(Element.Fire, 0, 780, 1260, WeaponRange.Melee, WeaponPolarity.Balanced,
                default, WeaponAnimGroup.UnarmedFist);

            var swordShield = new WeaponLoadout(1, sword, default, 0, 0, true);
            int fullDamage = RunDirect(swordShield, holdBlock: false, out bool normalOk, out _);
            Assert.That(normalOk, Is.True);
            Assert.That(fullDamage, Is.GreaterThan(5));

            int guardDamage = RunDirect(swordShield, holdBlock: true, out bool guardOk, out bool stillBlocking);
            Assert.That(guardOk, Is.True);
            Assert.That(stillBlocking, Is.True);
            int expectedHalf = (fullDamage * _balance.Block.GuardAttackDamagePermille + 500) / 1000;
            Assert.That(guardDamage, Is.InRange(expectedHalf - 1, expectedHalf + 1));

            RunDirect(new WeaponLoadout(1, fist, default, 0, 0, true), holdBlock: true, out bool fistOk, out _);
            Assert.That(fistOk, Is.False);
            RunDirect(default, holdBlock: true, out bool unarmedOk, out _);
            Assert.That(unarmedOk, Is.False);
        }

        // ---------------------------------------------------------------- special shields (combat.md#格擋, Q-A41)

        private static WeaponLoadout ShieldOnly(ShieldTrait trait) =>
            new WeaponLoadout(0, default, default, 0, 0, true, false, trait);

        private static readonly float3 TowardWild = new float3(1f, 0f, 0f);

        // Direct control fixes the main's facing (toward the wild at +x, or away) and holds block until the first hit.
        private Encounter DirectHeldBlockHit(ShieldTrait trait, float3 facing, out EncounterUnit mine, out EncounterUnit wild)
        {
            Encounter e = Arena(40, 1000, 0, out mine, out wild);
            mine.Combatant.SetWeapons(ShieldOnly(trait));
            e.SetDirectControl(true);
            e.SetBlockHeld(mine.Id, true, -300);
            for (long t = Dt; t <= 5000; t += Dt)
            {
                e.SetDirectInput(float3.zero, facing, wild.Id);
                e.Tick(t, Dt, Feet, Free, mine.Id);
                if (Has(e, EncounterEventKind.Hit, wild.Id, mine.Id)) return e;
            }

            Assert.Fail("wild never hit");
            return e;
        }

        [Test]
        public void A_spiked_shield_returns_damage_on_every_blocked_hit()
        {
            Encounter plain = DirectHeldBlockHit(ShieldTrait.None, TowardWild, out EncounterUnit m0, out EncounterUnit w0);
            Assert.That(Has(plain, EncounterEventKind.Reflected, m0.Id, w0.Id), Is.False, "an ordinary held block returns nothing");
            Encounter spiked = DirectHeldBlockHit(ShieldTrait.Thorns, TowardWild, out EncounterUnit m1, out EncounterUnit w1);
            int thorns = Amount(spiked, EncounterEventKind.Reflected, m1.Id, w1.Id);
            Assert.That(thorns, Is.GreaterThan(0));
            Assert.That(w1.Combatant.MaxHp - w1.Combatant.Hp, Is.EqualTo(thorns));
            Assert.That(Amount(spiked, EncounterEventKind.Hit, w1.Id, m1.Id),
                Is.GreaterThanOrEqualTo(Amount(plain, EncounterEventKind.Hit, w0.Id, m0.Id)),
                "a spiked shield never blocks more than an ordinary one");
        }

        [Test]
        public void A_spiked_shield_adds_thorns_to_the_perfect_block_reflect()
        {
            // Use power 120 so thorns_percent is not truncated to 0 after SM-19 Fire element_damage_permille tuning (760).
            Encounter plain = PressBeforeHit(150, out _, out _, out EncounterUnit m0,
                out EncounterUnit w0, 0, ShieldTrait.None, MoveShape.Front, wildPower: 120);
            Encounter spiked = PressBeforeHit(150, out bool perfect, out _, out EncounterUnit m1,
                out EncounterUnit w1, 0, ShieldTrait.Thorns, MoveShape.Front, wildPower: 120);
            Assert.That(perfect, Is.True);
            Assert.That(Amount(spiked, EncounterEventKind.Reflected, m1.Id, w1.Id),
                Is.GreaterThan(Amount(plain, EncounterEventKind.Reflected, m0.Id, w0.Id)));
        }

        [Test]
        public void A_mirror_shield_returns_a_perfectly_blocked_projectile_in_full()
        {
            Encounter plain = PressBeforeHit(150, out _, out _, out EncounterUnit m0,
                out EncounterUnit w0, 0, ShieldTrait.None, MoveShape.Line);
            Encounter mirror = PressBeforeHit(150, out bool perfect, out _, out EncounterUnit m1,
                out EncounterUnit w1, 0, ShieldTrait.Mirror, MoveShape.Line);
            Assert.That(perfect, Is.True);
            int baseReflect = Amount(plain, EncounterEventKind.Reflected, m0.Id, w0.Id);
            int mirrored = Amount(mirror, EncounterEventKind.Reflected, m1.Id, w1.Id);
            Assert.That(baseReflect, Is.GreaterThan(0));
            int ratio = _balance.Block.MirrorReflectPercent / _balance.Block.ReflectPercent;
            Assert.That(mirrored, Is.InRange(baseReflect * ratio - ratio, baseReflect * ratio + ratio));
        }

        [Test]
        public void A_mirror_shield_reflects_a_melee_blow_like_any_shield()
        {
            Encounter plain = PressBeforeHit(150, out _, out _, out EncounterUnit m0,
                out EncounterUnit w0, 0, ShieldTrait.None);
            Encounter mirror = PressBeforeHit(150, out _, out _, out EncounterUnit m1,
                out EncounterUnit w1, 0, ShieldTrait.Mirror);
            Assert.That(Amount(mirror, EncounterEventKind.Reflected, m1.Id, w1.Id),
                Is.EqualTo(Amount(plain, EncounterEventKind.Reflected, m0.Id, w0.Id)));
        }

        [Test]
        public void A_planted_pavise_stops_frontal_hits_but_not_hits_from_behind()
        {
            Encounter front = DirectHeldBlockHit(ShieldTrait.Planted, TowardWild, out EncounterUnit m0, out EncounterUnit w0);
            Assert.That(Has(front, EncounterEventKind.Blocked, w0.Id, m0.Id), Is.True);
            Assert.That(Amount(front, EncounterEventKind.Hit, w0.Id, m0.Id), Is.Zero);
            Assert.That(m0.StanceGaugeMilli, Is.GreaterThan(0L), "the stance gauge still fills, so a pavise can break");

            Encounter plain = DirectHeldBlockHit(ShieldTrait.None, -TowardWild, out EncounterUnit m1, out EncounterUnit w1);
            Encounter back = DirectHeldBlockHit(ShieldTrait.Planted, -TowardWild, out EncounterUnit m2, out EncounterUnit w2);
            int shieldDamage = Amount(plain, EncounterEventKind.Hit, w1.Id, m1.Id);
            Assert.That(shieldDamage, Is.GreaterThan(0));
            Assert.That(Amount(back, EncounterEventKind.Hit, w2.Id, m2.Id), Is.GreaterThanOrEqualTo(shieldDamage),
                "outside its front a pavise blocks no more than an ordinary shield");
        }

        [Test]
        public void A_planted_pavise_roots_its_holder_while_blocking()
        {
            float3 Moved(ShieldTrait trait)
            {
                Encounter e = Arena(1, 600000, 0, out EncounterUnit mine, out EncounterUnit wild);
                mine.Combatant.SetWeapons(ShieldOnly(trait));
                e.SetDirectControl(true);
                e.SetBlockHeld(mine.Id, true, 0);
                float3 start = mine.Position;
                for (long t = Dt; t <= 1000; t += Dt)
                {
                    e.SetDirectInput(-TowardWild, -TowardWild, wild.Id);
                    e.Tick(t, Dt, Feet, Free, mine.Id);
                }

                Assert.That(mine.IsBlocking, Is.True);
                return mine.Position - start;
            }

            Assert.That(math.length(Moved(ShieldTrait.None)), Is.GreaterThan(0.01f), "an ordinary shield walks at half speed");
            Assert.That(math.length(Moved(ShieldTrait.Planted)), Is.LessThan(1e-4f));
        }

        [TestCase(ShieldTrait.None)]
        [TestCase(ShieldTrait.Thorns)]
        [TestCase(ShieldTrait.Mirror)]
        [TestCase(ShieldTrait.Planted)]
        public void A_special_shield_blocks_no_more_than_an_ordinary_one(ShieldTrait trait)
        {
            BlockTuning b = _balance.Block;
            Assert.That(b.ShieldPermilleFor(trait), Is.InRange(b.BasePermille, b.ShieldPermille));
            var unset = new BlockTuning(350, 400, 2000, 250, 1500, 150, 500, 25, 750);
            Assert.That(unset.ShieldPermilleFor(trait), Is.EqualTo(750), "an unset special value falls back to shield_permille");
        }

        [Test]
        public void Shipped_special_shields_pay_for_their_mechanic_with_a_lower_block()
        {
            BlockTuning b = _balance.Block;
            Assert.That(b.ShieldPermilleFor(ShieldTrait.Thorns), Is.LessThan(b.ShieldPermille));
            Assert.That(b.ShieldPermilleFor(ShieldTrait.Mirror), Is.LessThan(b.ShieldPermille));
            Assert.That(b.ShieldPermilleFor(ShieldTrait.Planted), Is.LessThan(b.ShieldPermille));
        }

        [Test]
        public void A_shield_trait_requires_a_shield()
        {
            Assert.Throws<ContractException>(() => new WeaponLoadout(0, default, default, 0, 0, false, false, ShieldTrait.Thorns));
            Assert.Throws<ContractException>(() => new WeaponLoadout(0, default, default, 0, 0, true, false, (ShieldTrait)9));
            Assert.That(new WeaponLoadout(0, default, default, 0, 0, true).ShieldTrait, Is.EqualTo(ShieldTrait.None));
        }

        [Test]
        public void Sundered_unit_takes_laceration_damage_per_2m_moved_and_faints_without_casting()
        {
            var e = new Encounter(_planet, _balance, new FlatSurface(), 11);
            EncounterUnit mine = e.AddCreature(EncounterSide.Player, Creature("m", Move("tap", 10, 1000, 0, 100), agi: 60),
                null, AtMeters(0f), 30);
            EncounterUnit wild = e.AddWildT(Creature("w", Move("bite", 1, 600000, 0, 100), agi: 1),
                null, AtMeters(12f), 30);
            e.Field(mine.Id, AtMeters(0f), false, 0);

            mine.Combatant.Ailments.ApplyBuildup(Ailment.Sunder, 100, 100, 0, false, false,
                1000, 1000, 100, 100, LevelCurve.PpmOne, mine.Combatant.MaxHp, 0);
            int hpBefore = mine.Combatant.Hp;
            bool sawHit = false;

            e.SetDirectControl(true);
            for (long t = Dt; t <= 1000; t += Dt)
            {
                e.SetDirectInput(TowardWild, TowardWild, wild.Id);
                e.Tick(t, Dt, Feet, Free, mine.Id);
                foreach (EncounterEvent ev in e.Events)
                {
                    if (ev.Kind == EncounterEventKind.Hit && ev.TargetId == mine.Id && ev.Amount > 0)
                    {
                        sawHit = true;
                    }
                }
            }

            Assert.That(sawHit, Is.True, "moving >= 2 m while Sundered must deal laceration damage");
            Assert.That(mine.Combatant.Hp, Is.LessThan(hpBefore));

            // Reduce HP to 1 and verify moving past 2 m faints cleanly without resolving windup.
            mine.Combatant.ApplyDirectDamage(mine.Combatant.Hp - 1, 1050);
            bool sawFaint = false;
            bool sawCastOrHitByMine = false;
            for (long t = 1050 + Dt; t <= 2000; t += Dt)
            {
                if (mine.IsActive)
                {
                    e.SetDirectInput(TowardWild, TowardWild, wild.Id);
                }

                e.Tick(t, Dt, Feet, Free, mine.Id);
                foreach (EncounterEvent ev in e.Events)
                {
                    if (ev.Kind == EncounterEventKind.Faint && ev.TargetId == mine.Id)
                    {
                        sawFaint = true;
                    }

                    if (ev.Kind == EncounterEventKind.Cast && ev.SourceId == mine.Id)
                    {
                        sawCastOrHitByMine = true;
                    }
                }
            }

            Assert.That(sawFaint, Is.True, "Sunder move damage should faint a 1 HP unit");
            Assert.That(mine.IsActive, Is.False);
            Assert.That(sawCastOrHitByMine, Is.False);
        }
    }
}
