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
    public sealed class ZaMoveModeTests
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

        private MoveDef MakeMove(string id, Element elem, MoveKind kind, int power, int cooldownMs, int windupMs,
            MoveShape shape = MoveShape.Front, int baseRangeMm = 4000, MoveMovement movement = MoveMovement.None,
            EffectDef effect = null, int durationMs = 0)
        {
            var m = ScriptableObject.CreateInstance<MoveDef>();
            _created.Add(m);
            m.SetId(id);
            m.Set(elem, kind, power, effect, durationMs, 0, cooldownMs, 100,
                shape == MoveShape.Field ? RangeClass.Mid : RangeClass.Melee, shape, baseRangeMm,
                movement, shape == MoveShape.Burst ? BurstOrigin.Caster : default);
            m.SetWindup(windupMs);
            return m;
        }

        private CreatureDef MakeCreature(string id, MoveDef move, int[] resistOverride = null, bool canOverload = false)
        {
            var c = ScriptableObject.CreateInstance<CreatureDef>();
            _created.Add(c);
            c.SetId(id);
            int[] res = resistOverride ?? new int[10];
            if (resistOverride == null)
            {
                for (int i = 0; i < 10; i++) res[i] = 100;
            }

            CreatureDef ovForm = null;
            if (canOverload)
            {
                ovForm = ScriptableObject.CreateInstance<CreatureDef>();
                _created.Add(ovForm);
                ovForm.SetId(id + "_ov");
                ovForm.Set("line_" + id, CreatureStage.Overload, CreatureSizeClass.M, AiStyle.Charge, null, null, 0,
                    new List<EvolutionMaterial>(), res, new List<ElementValue> { new ElementValue(Element.Fire, 100) },
                    new CreatureStats(100, 100, 100, 100, 100, 100), move, null, "{}", false);
            }

            TestWild.WithHabit(c, Habit.Tolerant).Set("line_" + id, canOverload ? CreatureStage.Adult : CreatureStage.Juvenile,
                CreatureSizeClass.M, AiStyle.Charge, null, ovForm, 0,
                new List<EvolutionMaterial>(), res, new List<ElementValue> { new ElementValue(Element.Fire, 100) },
                new CreatureStats(100, 0, 100, 100, 100, 100), move, null, "{}", false);
            return c;
        }

        private static float3 AtMeters(float meters)
        {
            float a = meters / R;
            return math.normalize(new float3(math.sin(a), math.cos(a), 0f));
        }

        private static CastMove MakeCastMove(string id, Element elem, MoveKind kind, int power, int cooldownMs,
            EffectSpec effect = default, int durationMs = 0)
        {
            return new CastMove(id, elem, kind, power, 100, cooldownMs, kind != MoveKind.Damage, effect, durationMs);
        }

        [Test]
        public void OverloadGauge_enforces_contracts_and_segment_consumption()
        {
            Assert.Throws<ContractException>(() => new OverloadGauge(0, 1));
            Assert.Throws<ContractException>(() => new OverloadGauge(100, 101));

            var g = new OverloadGauge(1000, 250);
            Assert.Throws<ContractException>(() => g.Add(-1));
            Assert.That(g.TryConsumeSegment(), Is.False);

            g.Add(300);
            Assert.That(g.Current, Is.EqualTo(300));
            Assert.That(g.AvailableSegments, Is.EqualTo(1));
            Assert.That(g.TryConsumeSegment(), Is.True);
            Assert.That(g.Current, Is.EqualTo(50));
            Assert.That(g.TryConsumeSegment(), Is.False);

            g.Add(5000);
            Assert.That(g.IsFull, Is.True);
            Assert.That(g.Current, Is.EqualTo(1000));

            g.Reset();
            Assert.That(g.Current, Is.EqualTo(0));
        }

        [Test]
        public void Post_cast_cooldown_starts_at_windup_resolution_and_instant_starts_immediately()
        {
            MoveDef windupMove = MakeMove("wu", Element.Fire, MoveKind.Damage, 20, 4000, 400);
            MoveDef instantMove = MakeMove("inst", Element.Fire, MoveKind.Damage, 20, 4000, 0);
            CreatureDef d = MakeCreature("pm", windupMove);
            CreatureDef dInst = MakeCreature("pi", instantMove);
            CreatureDef foeDef = MakeCreature("foe", instantMove);

            var enc = new Encounter(_planet, _balance, new FlatSurface(), 7UL);
            var vitals = new PlayerVitals(_balance.Player);
            enc.AttachPlayer(vitals, 100, 100);
            float3 pos = _planet.ToWorld(AtMeters(0f), 0f);
            EncounterUnit u = enc.AddCreature(EncounterSide.Player, d, null, AtMeters(0f), 50);
            EncounterUnit uInst = enc.AddCreature(EncounterSide.Player, dInst, null, AtMeters(0f), 50);
            enc.Field(u.Id, AtMeters(0f), false, 0);
            enc.SetPlayerMasterMode(true);
            EncounterUnit foe = enc.AddWildT(foeDef, null, AtMeters(1.5f), 50);

            Assert.That(enc.TryPlayerCast(0, foe.Id, pos, new float3(1f, 0f, 0f), 1000), Is.True);
            Assert.That(enc.PlayerMoveCooldownRemainingMs(u.Id, 0, 1000), Is.EqualTo(0), "CD must not start during windup");
            Assert.That(enc.PlayerMoveCooldownRemainingMs(u.Id, 0, 1350), Is.EqualTo(0));

            // Resolution happens at 1400 ms (1000 + 400 windup).
            enc.Tick(1400, 50, pos, Free, u.Id);
            Assert.That(enc.PlayerMoveCooldownRemainingMs(u.Id, 0, 1400), Is.EqualTo(4000), "CD starts at resolution");

            // Instant move (windup_ms == 0) starts CD immediately.
            Assert.That(enc.TryDirectCast(uInst.Id, 0, foe.Id, 1400), Is.False, "unfielded cannot direct cast");
            enc.Field(uInst.Id, AtMeters(0f), false, 1400);
            Assert.That(enc.TryDirectCast(uInst.Id, 0, foe.Id, 1400), Is.True);
            Assert.That(uInst.Combatant.Cooldowns.RemainingMs(0, 1400), Is.EqualTo(4000));
        }

        [Test]
        public void PlusMove_boosts_damage_weakness_block_pierce_duration_heal_and_ailment_buildup()
        {
            PlusMoveTuning pm = _balance.PlusMove;
            var book = new EffectBook();
            var neutralRes = new int[10];
            var weakRes = new int[10];
            for (int i = 0; i < 10; i++)
            {
                neutralRes[i] = 100;
                weakRes[i] = 50; // weakness (< 100)
            }

            var mastery = new int[10];
            for (int i = 0; i < 10; i++) mastery[i] = 100;
            var core = new CreatureStats(100, 0, 100, 100, 100, 100);

            var attacker = new Combatant(_balance.Stats, _balance.Effects, core, mastery, neutralRes, new EffectBook(), 2);
            var targetNeutral = new Combatant(_balance.Stats, _balance.Effects, core, mastery, neutralRes, book, 1);
            var targetWeak = new Combatant(_balance.Stats, _balance.Effects, core, mastery, weakRes, new EffectBook(), 1);

            var timedEff = new EffectSpec(EffectType.MasteryMod, false, Element.Fire, -10, 0, 1);
            var castDmgEff = MakeCastMove("m1", Element.Fire, MoveKind.Both, 100, 2000, timedEff, 4000);
            var rng1 = new Pcg32(11, 22);
            var rng2 = new Pcg32(11, 22);

            Assert.That(attacker.BeginCast(0, castDmgEff, 0, WeatherProfiles.Clear, attacker.Cooldowns, out CastContext normalCtx,
                isPlusMove: false, plusTuning: pm), Is.EqualTo(CastResult.Accepted));
            HitReport normHit = targetNeutral.ReceiveHostile(normalCtx, true, ref rng1, 0, 0, 800, false);

            Assert.That(attacker.BeginCast(1, castDmgEff, 0, WeatherProfiles.Clear, attacker.Cooldowns, out CastContext plusCtx,
                isPlusMove: true, plusTuning: pm), Is.EqualTo(CastResult.Accepted));
            var targetNeutral2 = new Combatant(_balance.Stats, _balance.Effects, core, mastery, neutralRes, new EffectBook(), 1);
            HitReport plusHit = targetNeutral2.ReceiveHostile(plusCtx, true, ref rng2, 0, 0, 800, false);

            // Normal block is 80%, Plus Move pierces to leave >= 25% pre-block damage, plus +20% base damage.
            Assert.That(plusHit.PreBlockDamage, Is.GreaterThan(normHit.PreBlockDamage));
            Assert.That(plusHit.Damage, Is.GreaterThanOrEqualTo((plusHit.PreBlockDamage * pm.BlockPierceMinPercent) / 100));

            // Weakness hit gets +30% instead of +20%.
            var rng3 = new Pcg32(33, 44);
            var rng4 = new Pcg32(33, 44);
            var targetWeak2 = new Combatant(_balance.Stats, _balance.Effects, core, mastery, weakRes, new EffectBook(), 1);
            HitReport normWeak = targetWeak.ReceiveHostile(normalCtx, true, ref rng3, 0, 0, 0, false);
            HitReport plusWeak = targetWeak2.ReceiveHostile(plusCtx, true, ref rng4, 0, 0, 0, false);
            int expectedWeakPre = (int)(((long)normWeak.Damage * (100 + pm.WeaknessDamageBonusPercent) + 50) / 100);
            Assert.That(plusWeak.Damage, Is.EqualTo(expectedWeakPre));

            // Duration +35%: 4000 ms -> 5400 ms (still active at 4500 ms on Plus Move, expired at 4000 ms on normal).
            Assert.That(targetNeutral.EffectiveMasteryPercent(Element.Fire, 100), Is.EqualTo(90));
            Assert.That(targetNeutral2.EffectiveMasteryPercent(Element.Fire, 100), Is.EqualTo(90));
            Assert.That(targetNeutral.EffectiveMasteryPercent(Element.Fire, 4500), Is.EqualTo(100));
            Assert.That(targetNeutral2.EffectiveMasteryPercent(Element.Fire, 4500), Is.EqualTo(90));

            // Instant heal +30% (20% -> 26%).
            var healEff = new EffectSpec(EffectType.HealPercentMaxHp, false, Element.Water, 0, 20, 1);
            var healMove = MakeCastMove("heal", Element.Water, MoveKind.Effect, 0, 2000, healEff, 0);
            var ally = new Combatant(_balance.Stats, _balance.Effects, core, mastery, neutralRes, new EffectBook(), 1);
            var dummyRng = new Pcg32(1, 1);
            while (ally.Hp == ally.MaxHp)
            {
                ally.ReceiveHostile(normalCtx, true, ref dummyRng, 0, 0, 0, false);
            }
            int missing = ally.MaxHp - ally.Hp;
            Assert.That(missing, Is.GreaterThan(0));
            Assert.That(attacker.BeginCast(0, healMove, 2000, WeatherProfiles.Clear, attacker.Cooldowns, out CastContext plusHealCtx,
                isPlusMove: true, plusTuning: pm), Is.EqualTo(CastResult.Accepted));
            HitReport hr = ally.ReceiveSupport(plusHealCtx, 2000);
            int expectedHeal = System.Math.Min(missing, EffectMath.HealAmount(ally.MaxHp, 26));
            Assert.That(hr.Healed, Is.EqualTo(expectedHeal));

            // Ailment buildup +30%.
            var ailEff = new EffectSpec(EffectType.ApplyAilment, false, Element.Fire, 0, 0, 1, false, Ailment.Burn, 50);
            var ailMove = MakeCastMove("ail", Element.Fire, MoveKind.Effect, 0, 2000, ailEff, 0);
            Assert.That(attacker.BeginCast(1, ailMove, 3000, WeatherProfiles.Clear, attacker.Cooldowns, out CastContext plusAilCtx,
                isPlusMove: true, plusTuning: pm), Is.EqualTo(CastResult.Accepted));
            Assert.That(plusAilCtx.AilmentBuildupPermille, Is.EqualTo(1000 + pm.AilmentBuildupBonusPercent * 10));
        }

        [Test]
        public void ScaleAoE_expands_circle_and_non_dash_rect_but_keeps_dash_unchanged()
        {
            var circle = MoveGeometry.Build(MoveShape.Burst, MoveMovement.None, RangeClass.Mid, BurstOrigin.Target,
                3000, 100, _balance.Stats, _balance.Hit);
            HitVolume scaledCircle = MoveGeometry.ScaleAoE(circle, 20);
            Assert.That(scaledCircle.ReachMm, Is.EqualTo(3600));

            var dash = MoveGeometry.Build(MoveShape.Line, MoveMovement.Dash, RangeClass.Melee, default,
                8000, 100, _balance.Stats, _balance.Hit);
            Assert.That(MoveGeometry.ScaleAoE(dash, 20).DashDistanceMm, Is.EqualTo(8000));
            Assert.That(MoveGeometry.ScaleAoE(dash, 20).WidthMm, Is.EqualTo(dash.WidthMm));

            Assert.Throws<ContractException>(() => MoveGeometry.ScaleAoE(circle, -1));
        }

        [Test]
        public void Overloaded_unit_casts_PlusMove_for_free_without_spending_PlayerOverloadGauge()
        {
            MoveDef m = MakeMove("ovm", Element.Fire, MoveKind.Damage, 40, 3000, 0);
            CreatureDef adult = MakeCreature("adult", m, canOverload: true);
            CreatureDef foeDef = MakeCreature("foe", m);

            var enc = new Encounter(_planet, _balance, new FlatSurface(), 19UL);
            var vitals = new PlayerVitals(_balance.Player);
            enc.AttachPlayer(vitals, 100, 100);
            EncounterUnit u = enc.AddCreature(EncounterSide.Player, adult, null, AtMeters(0f), 50);
            enc.Field(u.Id, AtMeters(0f), false, 0);
            enc.SetPlayerMasterMode(true);
            EncounterUnit foe = enc.AddWildT(foeDef, null, AtMeters(1.5f), 50);

            Assert.That(enc.TryTriggerOverload(u.Id, inCombat: true, overloadUnlocked: true), Is.EqualTo(OverloadResult.Ok));
            enc.PlayerOverloadGauge.Add(500);

            float3 pos = _planet.ToWorld(AtMeters(0f), 0f);
            Assert.That(enc.TryPlayerCast(0, foe.Id, pos, new float3(1f, 0f, 0f), 100, requestPlusMove: false), Is.True);
            Assert.That(enc.PlayerOverloadGauge.Current, Is.GreaterThanOrEqualTo(500),
                "Overload form fires Plus Moves without spending gauge segments");

            bool sawPlus = false;
            foreach (EncounterEvent ev in enc.Events)
            {
                if (ev.Kind == EncounterEventKind.PlusMoveUsed) sawPlus = true;
            }
            Assert.That(sawPlus, Is.True);
        }
    }
}
