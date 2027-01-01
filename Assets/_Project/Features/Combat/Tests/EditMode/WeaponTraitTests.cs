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
    // REQ: docs/design/crafting.md#武器數值模型 (Q-A42) — unconventional weapons trade base multiplier for one mechanic.
    public sealed class WeaponTraitTests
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

        private MoveDef Move(string id, int power, int cooldownMs, int rangeMm)
        {
            var m = ScriptableObject.CreateInstance<MoveDef>();
            _created.Add(m);
            m.SetId(id);
            m.Set(Element.Fire, MoveKind.Damage, power, null, 0, 0, cooldownMs, 100, RangeClass.Melee, MoveShape.Front, rangeMm,
                MoveMovement.None, BurstOrigin.Caster);
            m.SetWindup(0);
            return m;
        }

        private CreatureDef Creature(string id, MoveDef move, int agi = 25)
        {
            var c = ScriptableObject.CreateInstance<CreatureDef>();
            _created.Add(c);
            c.SetId(id);
            TestWild.WithHabit(c, Habit.Tolerant).Set("line_" + id, CreatureStage.Juvenile, CreatureSizeClass.M, AiStyle.Hold, null,
                null, 0, new List<EvolutionMaterial>(), new int[10], new List<ElementValue> { new ElementValue(Element.Fire, 15) },
                new CreatureStats(200, agi, 25, 25, 25, 25), move, null, "{}", false);
            return c;
        }

        private static float3 AtMeters(float meters)
        {
            float a = meters / R;
            return math.normalize(new float3(math.sin(a), math.cos(a), 0f));
        }

        private float3 Feet => _planet.ToWorld(AtMeters(-30f), 0f);

        private static int Amount(Encounter e, EncounterEventKind kind, int source, int target)
        {
            foreach (EncounterEvent ev in e.Events)
            {
                if (ev.Kind == kind && ev.SourceId == source && ev.TargetId == target) return ev.Amount;
            }

            return -1;
        }

        private static WeaponProfile Hand(WeaponTrait trait, WeaponRange range = WeaponRange.Melee) =>
            new WeaponProfile(Element.Fire, 0, 1000, 1000, range, WeaponPolarity.Balanced, default, WeaponAnimGroup.Sword1H, trait);

        private static WeaponLoadout Held(WeaponTrait trait) => new WeaponLoadout(1, Hand(trait), default, 0, 0, false);

        // The wild holds the weapon under test and hits the main (whose own move cannot reach). Returns the encounter at the
        // tick of the first hit; the main optionally blocks with an ordinary shield.
        private Encounter FirstHit(WeaponTrait trait, bool block, out EncounterUnit mine, out EncounterUnit wild, out long at,
            CombatBalance balance = null, float wildAtM = 1.5f)
        {
            var e = new Encounter(_planet, balance ?? _balance, new FlatSurface(), 7);
            mine = e.AddCreature(EncounterSide.Player, Creature("m", Move("tap", 1, 600000, 100), 1), null, AtMeters(0f), 30);
            wild = e.AddWildT(Creature("w", Move("bite", 40, 1000, 4000)), null, AtMeters(wildAtM), 30);
            wild.Combatant.SetWeapons(Held(trait));
            if (block) mine.Combatant.SetWeapons(new WeaponLoadout(0, default, default, 0, 0, true));
            e.Field(mine.Id, AtMeters(0f), false, 0);
            // Hold block from t = -300 so by the time the wild strikes (t >= 50) it is a normal held block, not a parry.
            e.SetBlockHeld(mine.Id, block, block ? -300 : 0);
            for (long t = Dt; t <= 5000; t += Dt)
            {
                e.Tick(t, Dt, Feet, Free, mine.Id);
                if (Amount(e, EncounterEventKind.Hit, wild.Id, mine.Id) >= 0)
                {
                    at = t;
                    return e;
                }
            }

            Assert.Fail("wild never hit");
            at = -1;
            return e;
        }

        private int FirstHitDamage(WeaponTrait trait, bool block)
        {
            Encounter e = FirstHit(trait, block, out EncounterUnit mine, out EncounterUnit wild, out _);
            return Amount(e, EncounterEventKind.Hit, wild.Id, mine.Id);
        }

        private float Gap(EncounterUnit a, EncounterUnit b) =>
            math.length(math.normalize(a.Position) - math.normalize(b.Position)) * R;

        // ---------------------------------------------------------------- tuning

        [Test]
        public void Tuning_rejects_out_of_range_values()
        {
            Assert.DoesNotThrow(() => new WeaponTraitTuning(25, 8, 4000, 5, 50, 30, 15, 40, 1500));
            Assert.Throws<ContractException>(() => new WeaponTraitTuning(101, 8, 4000, 5, 50, 30, 15, 40, 1500));
            Assert.Throws<ContractException>(() => new WeaponTraitTuning(25, 0, 4000, 5, 50, 30, 15, 40, 1500));
            Assert.Throws<ContractException>(() => new WeaponTraitTuning(25, 8, 999, 5, 50, 30, 15, 40, 1500));
            Assert.Throws<ContractException>(() => new WeaponTraitTuning(25, 8, 4000, 0, 50, 30, 15, 40, 1500));
            Assert.Throws<ContractException>(() => new WeaponTraitTuning(25, 8, 4000, 5, -1, 30, 15, 40, 1500));
            Assert.Throws<ContractException>(() => new WeaponTraitTuning(25, 8, 4000, 5, 50, 1001, 15, 40, 1500));
            Assert.Throws<ContractException>(() => new WeaponTraitTuning(25, 8, 4000, 5, 50, 30, 101, 40, 1500));
            Assert.Throws<ContractException>(() => new WeaponTraitTuning(25, 8, 4000, 5, 50, 30, 15, -1, 1500));
            Assert.Throws<ContractException>(() => new WeaponTraitTuning(25, 8, 4000, 5, 50, 30, 15, 40, 20001));
            Assert.Throws<ContractException>(() =>
                new WeaponProfile(Element.Fire, 0, 1000, 1000, WeaponRange.Melee, WeaponPolarity.Balanced, default,
                    WeaponAnimGroup.Sword1H, (WeaponTrait)99));
        }

        // ---------------------------------------------------------------- bleed (sickle / scythe)

        [Test]
        public void Bleed_stacks_add_up_to_the_cap_and_end_together()
        {
            var book = new AilmentBook();
            book.AddBleed(5, 4000, 2, 1000);
            book.AddBleed(7, 4000, 2, 1500);
            book.AddBleed(100, 4000, 2, 1800);
            Assert.That(book.BleedStacks, Is.EqualTo(2), "a hit at the cap only restarts the timer");

            // Ticks every second from the first stack while the latest stack's 4 s run (until 5800).
            int total = 0;
            for (long t = 1800; t <= 7000; t += 100)
            {
                total += book.Step(t, 1000, 100, 100, 100, 25, 25).BleedDamage;
            }

            Assert.That(total, Is.EqualTo(4 * 12), "ticks at 2000..5000, each 5 + 7");
            Assert.That(book.BleedStacks, Is.Zero);
        }

        [Test]
        public void Bleed_restarts_after_it_ran_out_and_clears_with_the_book()
        {
            var book = new AilmentBook();
            book.AddBleed(5, 1000, 3, 0);
            book.Step(2000, 1000, 100, 100, 100, 25, 25);
            book.AddBleed(9, 1000, 3, 3000);
            Assert.That(book.BleedStacks, Is.EqualTo(1));
            Assert.That(book.Step(4000, 1000, 100, 100, 100, 25, 25).BleedDamage, Is.EqualTo(9), "the old stack is gone");
            book.AddBleed(9, 1000, 3, 4500);
            book.Clear();
            Assert.That(book.BleedStacks, Is.Zero);
        }

        [Test]
        public void Bleed_rejects_invalid_arguments()
        {
            var book = new AilmentBook();
            Assert.Throws<ContractException>(() => book.AddBleed(0, 4000, 5, 0));
            Assert.Throws<ContractException>(() => book.AddBleed(5, 999, 5, 0));
            Assert.Throws<ContractException>(() => book.AddBleed(5, 4000, 0, 0));
            book.AddBleed(5, 4000, 5, 1000);
            Assert.Throws<ContractException>(() => book.AddBleed(5, 4000, 5, 999));
        }

        [Test]
        public void A_bleed_weapon_hit_adds_a_stack_that_ticks_its_share_of_the_hit()
        {
            string json = File.ReadAllText(BalanceFixture.RepoPath("Data", "balance.json"));
            Assert.That(json, Does.Contain("\"bleed_chance_percent\": " + _balance.WeaponTraits.BleedChancePercent));
            CombatBalance sure = CombatBalance.FromJson(json.Replace(
                "\"bleed_chance_percent\": " + _balance.WeaponTraits.BleedChancePercent, "\"bleed_chance_percent\": 100"));
            Encounter e = FirstHit(WeaponTrait.Bleed, false, out EncounterUnit mine, out EncounterUnit wild, out long at, sure);
            int hit = Amount(e, EncounterEventKind.Hit, wild.Id, mine.Id);
            Assert.That(mine.Combatant.Ailments.BleedStacks, Is.EqualTo(1));

            int tick = -1;
            for (long t = at + Dt; t <= at + 1000 && tick < 0; t += Dt)
            {
                e.Tick(t, Dt, Feet, Free, mine.Id);
                tick = Amount(e, EncounterEventKind.Hit, mine.Id, mine.Id);
            }

            Assert.That(tick, Is.EqualTo(math.max(1, hit * sure.WeaponTraits.BleedTickPercent / 100)));
        }

        [Test]
        public void An_ordinary_weapon_never_bleeds()
        {
            FirstHit(WeaponTrait.None, false, out EncounterUnit mine, out _, out _);
            Assert.That(mine.Combatant.Ailments.BleedStacks, Is.Zero);
        }

        // ---------------------------------------------------------------- flail

        [Test]
        public void A_flail_lowers_the_block_value_it_meets()
        {
            Assert.That(FirstHitDamage(WeaponTrait.BlockPierce, true), Is.GreaterThan(FirstHitDamage(WeaponTrait.None, true)));
            Assert.That(FirstHitDamage(WeaponTrait.BlockPierce, false), Is.EqualTo(FirstHitDamage(WeaponTrait.None, false)),
                "an unblocked hit is unchanged");
        }

        // ---------------------------------------------------------------- sling

        [Test]
        public void A_sling_fills_the_stagger_gauge_faster_without_more_damage()
        {
            Encounter plain = FirstHit(WeaponTrait.None, false, out EncounterUnit m0, out EncounterUnit w0, out long t0);
            Encounter sling = FirstHit(WeaponTrait.StaggerBoost, false, out EncounterUnit m1, out EncounterUnit w1, out long t1);
            Assert.That(Amount(sling, EncounterEventKind.Hit, w1.Id, m1.Id), Is.EqualTo(Amount(plain, EncounterEventKind.Hit, w0.Id, m0.Id)));
            Assert.That(m1.StaggerGaugeMilli > m0.StaggerGaugeMilli || m1.IsStaggered(t1), Is.True);
        }

        // ---------------------------------------------------------------- harpoon gun

        [Test]
        public void A_harpoon_pulls_its_target_toward_the_caster_but_not_through_it()
        {
            // From 1.5 m the pair closes to contact (0.7 + 0.7 m) before the bite lands, leaving the pull no room; from
            // 2.5 m the bite lands ~1 m short of contact and the 1.5 m pull must stop at it. The bite is too light to
            // knock back, so the plain hit leaves the gap where it landed.
            FirstHit(WeaponTrait.None, false, out EncounterUnit m0, out EncounterUnit w0, out _, wildAtM: 2.5f);
            FirstHit(WeaponTrait.Pull, false, out EncounterUnit m1, out EncounterUnit w1, out _, wildAtM: 2.5f);
            Assert.That(Gap(m1, w1), Is.LessThan(Gap(m0, w0)));
            Assert.That(Gap(m1, w1), Is.GreaterThanOrEqualTo(m1.CollisionRadiusM + w1.CollisionRadiusM - 0.01f));
        }

        // ---------------------------------------------------------------- blowgun / war banner (cast context)

        private static int[] Uniform(int value)
        {
            var t = new int[10];
            for (int i = 0; i < 10; i++) t[i] = value;
            return t;
        }

        // Accuracy +100 so an effect move always lands; neutral 100 mastery and resist keep buildup at its base value.
        private static Combatant Holder()
        {
            var sure = new EffectBook("acc", new TriggerSpec(TriggerType.Always, false, default, 0, 0),
                new[] { new EffectSpec(EffectType.AccuracyMod, false, default, 100, 0, 1) });
            return new Combatant(new DerivedStats(BalanceFixture.Coefficients()), BalanceFixture.EffectConfig(),
                BalanceFixture.Core(100, 30), Uniform(100), Uniform(100), sure, 2);
        }

        private CastContext CastWith(WeaponTrait trait, bool tuning, RangeClass range = RangeClass.Melee)
        {
            Combatant c = Holder();
            c.SetWeapons(Held(trait));
            var move = new CastMove("m", Element.Fire, MoveKind.Damage, 10, 100, 1000, false, default, 0, Polarity.Yang, range);
            Assert.That(c.BeginCast(0, move, 0, WeatherProfiles.Clear, new MoveCooldowns(2), out CastContext ctx, 1000, false,
                tuning ? _balance.WeaponTraits : null), Is.EqualTo(CastResult.Accepted));
            return ctx;
        }

        [Test]
        public void A_blowgun_cast_carries_raised_ailment_buildup()
        {
            CastContext ctx = CastWith(WeaponTrait.AilmentBoost, true);
            Assert.That(ctx.WeaponTrait, Is.EqualTo(WeaponTrait.AilmentBoost));
            Assert.That(ctx.AilmentBuildupPermille, Is.EqualTo(1000 + _balance.WeaponTraits.AilmentBuildupBonusPercent * 10));
            Assert.That(CastWith(WeaponTrait.AilmentBoost, false).AilmentBuildupPermille, Is.EqualTo(1000));
            Assert.That(CastWith(WeaponTrait.AilmentBoost, true, RangeClass.Long).WeaponTrait, Is.EqualTo(WeaponTrait.AilmentBoost),
                "GD-02 soft synergy: mismatched range still retains the weapon trait");
            Assert.That(default(CastContext).AilmentBuildupPermille, Is.EqualTo(1000));
        }

        [Test]
        public void A_raised_buildup_fills_the_ailment_gauge_faster()
        {
            int Gauge(WeaponTrait trait)
            {
                Combatant attacker = Holder();
                attacker.SetWeapons(Held(trait));
                var effect = new EffectSpec(EffectType.ApplyAilment, false, default, 0, 0, 1, false, Ailment.Toxin, 20);
                var move = new CastMove("m", Element.Wood, MoveKind.Effect, 0, 100, 1000, true, effect, 0, Polarity.Yang,
                    RangeClass.Melee);
                attacker.BeginCast(0, move, 0, WeatherProfiles.Clear, new MoveCooldowns(2), out CastContext ctx, 1000, false,
                    _balance.WeaponTraits);
                Combatant target = Holder();
                var rng = new Pcg32(1, 1);
                target.ReceiveHostile(ctx, true, ref rng, 0);
                return target.Ailments.Gauge(Ailment.Toxin);
            }

            Assert.That(Gauge(WeaponTrait.AilmentBoost), Is.GreaterThan(Gauge(WeaponTrait.None)));
        }

        [Test]
        public void A_banner_cast_strengthens_the_buffs_it_gives()
        {
            CastContext ctx = CastWith(WeaponTrait.BuffBoost, true);
            Assert.That(ctx.BuffBonusPercent, Is.EqualTo(_balance.WeaponTraits.BuffBonusPercent));
            Assert.That(CastWith(WeaponTrait.None, true).BuffBonusPercent, Is.Zero);

            var plus = new EffectSpec(EffectType.MasteryMod, false, Element.Fire, 10, 0, 1);
            var cd = new EffectSpec(EffectType.CdModPercent, true, default, -20, 0, 1);
            Assert.That(CastContext.BoostBuff(plus, 30).Delta, Is.EqualTo(13));
            Assert.That(CastContext.BoostBuff(cd, 30).Delta, Is.EqualTo(-26), "the sign is kept");
            Assert.That(CastContext.BoostBuff(new EffectSpec(EffectType.MasteryMod, false, Element.Fire, 90, 0, 1), 30).Delta,
                Is.EqualTo(100), "stays inside the effect delta range");
            Assert.That(CastContext.BoostBuff(plus, 0).Delta, Is.EqualTo(10));
            var heal = new EffectSpec(EffectType.HealPercentMaxHp, false, default, 0, 20, 1);
            Assert.That(CastContext.BoostBuff(heal, 30).Percent, Is.EqualTo(20), "a heal is not a buff");
        }
    }
}
