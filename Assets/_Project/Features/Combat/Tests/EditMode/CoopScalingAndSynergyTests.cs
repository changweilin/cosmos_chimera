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
    /// <summary>EditMode tests for GD-10 co-op tuning, boss HP/stagger scaling, cross-player ailment attribution, and rescue channels.</summary>
    public sealed class CoopScalingAndSynergyTests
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
            foreach (Object o in _created) Object.DestroyImmediate(o);
            _created.Clear();
        }

        private MoveDef Move(string id, int power, Element elem = Element.Fire)
        {
            var m = ScriptableObject.CreateInstance<MoveDef>();
            _created.Add(m);
            m.SetId(id);
            m.Set(elem, MoveKind.Damage, power, null, 0, 0, 1500, 100, RangeClass.Melee, MoveShape.Front, 4000,
                MoveMovement.None, BurstOrigin.Caster);
            return m;
        }

        private CreatureDef Creature(string id, MoveDef move)
        {
            var c = ScriptableObject.CreateInstance<CreatureDef>();
            _created.Add(c);
            c.SetId(id);
            TestWild.WithHabit(c, Habit.Aggressive).Set("line_" + id, CreatureStage.Adult, CreatureSizeClass.M, AiStyle.Charge, null, null, 0,
                new List<EvolutionMaterial>(), new int[10], new List<ElementValue> { new ElementValue(Element.Fire, 15) },
                new CreatureStats(100, 25, 25, 25, 25, 25), move, null, "{}", false);
            return c;
        }

        private Encounter NewEncounter()
        {
            return new Encounter(_planet, _balance, new FlatSurface(), seed: 101UL);
        }

        [Test]
        public void CoopTuning_ParsesShippedBalanceJson_AndRejectsInvalidBounds()
        {
            CoopTuning t = _balance.Coop;
            Assert.That(t.BossHpPermille(1), Is.EqualTo(1000));
            Assert.That(t.BossHpPermille(2), Is.EqualTo(1600));
            Assert.That(t.BossHpPermille(3), Is.EqualTo(2100));
            Assert.That(t.BossHpPermille(4), Is.EqualTo(2600));
            Assert.That(t.BossStaggerPermille(1), Is.EqualTo(1000));
            Assert.That(t.BossStaggerPermille(2), Is.EqualTo(1600));
            Assert.That(t.BossStaggerPermille(3), Is.EqualTo(2100));
            Assert.That(t.BossStaggerPermille(4), Is.EqualTo(2600));
            Assert.That(t.CrossPlayerOverloadGain, Is.EqualTo(120));
            Assert.That(t.RescueChannelTicks, Is.EqualTo(3));
            Assert.That(t.RescueChannelMs, Is.EqualTo(3000));
            Assert.That(t.RescueInterruptDamageHpPermille, Is.EqualTo(50));
            Assert.That(t.RescueReviveHpPermille, Is.EqualTo(500));
            Assert.That(t.RescueInteractionRangeMm, Is.EqualTo(3500));

            Assert.That(t.ScaleBossHp(1000, 2), Is.EqualTo(1600));
            Assert.That(t.ScaleBossHp(1000, 3), Is.EqualTo(2100));
            Assert.That(t.ScaleBossHp(1000, 4), Is.EqualTo(2600));

            Assert.Throws<ContractException>(() => t.BossHpPermille(0));
            Assert.Throws<ContractException>(() => t.BossHpPermille(5));
            Assert.Throws<ContractException>(() => t.BossStaggerPermille(0));
            Assert.Throws<ContractException>(() => t.ScaleBossHp(0, 1));
            Assert.Throws<ContractException>(() => new CoopTuning(new[] { 1000, 1500, 1200, 2000 }, new[] { 1000, 1600, 2100, 2600 }, 120, 3, 3000, 50, 500, 3500));
            Assert.Throws<ContractException>(() => new CoopTuning(new[] { 1200, 1600, 2100, 2600 }, new[] { 1000, 1600, 2100, 2600 }, 120, 3, 3000, 50, 500, 3500));
            Assert.Throws<ContractException>(() => new CoopTuning(new[] { 1000, 1600, 2100, 2600 }, new[] { 1000, 1600, 2100 }, 120, 3, 3000, 50, 500, 3500));
        }

        [Test]
        public void Encounter_BossHpAndStaggerScaleLinearly_NotSquared_AndPreserveRatios()
        {
            CreatureDef def = Creature("boss_coop", Move("boss_hit", 40));
            float3 dir = math.normalize(new float3(0f, 1f, 0f));

            Encounter soloEnc = NewEncounter();
            EncounterUnit soloBoss = soloEnc.AddBoss(def, (MoveDef)null, dir, 50, TestWild.For(def));
            int soloMaxHp = soloBoss.Combatant.MaxHp;
            int soloStaggerCap = _balance.Stagger.CapacityHp(soloMaxHp);

            // Damage solo boss to ~50% stagger and verify fraction.
            soloBoss.StaggerGaugeMilli = (long)(soloStaggerCap / 2) * 1000L;
            float soloFrag = soloEnc.UnitStaggerFraction(soloBoss.Id, 0L);

            // Damage solo boss to 50% HP before scaling to 2P.
            int halfSoloHp = soloMaxHp / 2;
            soloBoss.Combatant.ApplyAuthoritativeDamage(soloMaxHp - halfSoloHp, 0L);

            // Scale dynamically to 2P: HP -> 1.6x, stagger -> 1.6x (NOT 1.6^2 = 2.56x!).
            soloEnc.SetCoopPlayerCount(2);
            Assert.That(soloEnc.CoopPlayerCount, Is.EqualTo(2));
            Assert.That(soloBoss.Combatant.SoloMaxHp, Is.EqualTo(soloMaxHp));
            Assert.That(soloBoss.Combatant.MaxHp, Is.EqualTo(_balance.Coop.ScaleBossHp(soloMaxHp, 2)));
            Assert.That(soloBoss.Combatant.Hp / (float)soloBoss.Combatant.MaxHp, Is.EqualTo(0.5f).Within(0.01f));
            Assert.That(soloEnc.UnitStaggerFraction(soloBoss.Id, 0L), Is.EqualTo(soloFrag).Within(0.01f));

            // Prove stagger capacity is 1.6x (NOT 2.56x): setting gauge to soloStaggerCap * 1.6 should equal ~1.0.
            int expected2PStagger = _balance.Coop.ScaleBossStaggerCapacity(soloStaggerCap, 2);
            soloBoss.StaggerGaugeMilli = (long)expected2PStagger * 1000L;
            Assert.That(soloEnc.UnitStaggerFraction(soloBoss.Id, 0L), Is.EqualTo(1f).Within(0.001f));

            // Verify spawning directly under 4P produces exact 2.6x HP and normalized Toxin damage.
            Encounter quadEnc = NewEncounter();
            quadEnc.SetCoopPlayerCount(4);
            EncounterUnit quadBoss = quadEnc.AddBoss(def, (MoveDef)null, dir, 50, TestWild.For(def));
            Assert.That(quadBoss.Combatant.MaxHp, Is.EqualTo(_balance.Coop.ScaleBossHp(soloMaxHp, 4)));
            Assert.That(quadBoss.Combatant.Ailments.CoopHpScalePermille, Is.EqualTo(2600));

            soloBoss.Combatant.Ailments.ApplyBuildup(Ailment.Toxin, 200, 100, 0, false, false, 1000, 1000, 100, 100, LevelCurve.PpmOne, soloBoss.Combatant.MaxHp, 100);
            quadBoss.Combatant.Ailments.ApplyBuildup(Ailment.Toxin, 200, 100, 0, false, false, 1000, 1000, 100, 100, LevelCurve.PpmOne, quadBoss.Combatant.MaxHp, 100);
            int soloToxin = soloBoss.Combatant.Ailments.Step(1100, soloBoss.Combatant.MaxHp, 100, 100, 100, 100, 100).ToxinDamage;
            int quadToxin = quadBoss.Combatant.Ailments.Step(1100, quadBoss.Combatant.MaxHp, 100, 100, 100, 100, 100).ToxinDamage;
            Assert.That(quadToxin, Is.EqualTo(soloToxin).Within(1));

            Assert.Throws<ContractException>(() => quadEnc.SetCoopPlayerCount(0));
            Assert.Throws<ContractException>(() => quadEnc.SetCoopPlayerCount(5));
        }

        [Test]
        public void AilmentBook_AttributesCrossPlayerSynergy_AcrossReactions_AndBossFrostbite()
        {
            // Peer 1 primes Burn -> Peer 2 triggers SteamExtinguish via Water hit.
            var book = new AilmentBook(isBoss: false);
            book.ApplyBuildup(Ailment.Burn, 100, 100, 0, false, false, 1000, 1000, 100, 100, LevelCurve.PpmOne, 1000, 100, sourceOwnerId: 1);
            AilmentActionResult steam = book.OnElementalHit(Element.Water, 100, 1000, 100, 100, LevelCurve.PpmOne, 200, sourceOwnerId: 2);
            Assert.That(steam.Reaction, Is.EqualTo(AilmentReactionKind.SteamExtinguish));
            Assert.That(steam.PrimerOwnerId, Is.EqualTo(1));
            Assert.That(steam.TriggerOwnerId, Is.EqualTo(2));
            Assert.That(steam.IsCrossPlayerSynergy, Is.True);

            // Same player priming and triggering is NOT cross-player synergy.
            book.Clear();
            book.ApplyBuildup(Ailment.Burn, 100, 100, 0, false, false, 1000, 1000, 100, 100, LevelCurve.PpmOne, 1000, 100, sourceOwnerId: 1);
            AilmentActionResult soloSteam = book.OnElementalHit(Element.Water, 100, 1000, 100, 100, LevelCurve.PpmOne, 200, sourceOwnerId: 1);
            Assert.That(soloSteam.Reaction, Is.EqualTo(AilmentReactionKind.SteamExtinguish));
            Assert.That(soloSteam.IsCrossPlayerSynergy, Is.False);

            // Soaked (P1) + Shock (P2) -> HighVoltageConduction synergy.
            book.Clear();
            book.ApplyBuildup(Ailment.Soaked, 100, 100, 0, false, false, 1000, 1000, 100, 100, LevelCurve.PpmOne, 1000, 100, sourceOwnerId: 1);
            AilmentActionResult conduct = book.ApplyBuildup(Ailment.Shock, 100, 100, 0, false, false, 1000, 1000, 100, 100, LevelCurve.PpmOne, 1000, 200, sourceOwnerId: 2);
            Assert.That(conduct.Reaction, Is.EqualTo(AilmentReactionKind.HighVoltageConduction));
            Assert.That(conduct.IsCrossPlayerSynergy, Is.True);

            // Soaked (P1) + Frostbite (P2) -> FlashFreeze synergy.
            book.Clear();
            book.ApplyBuildup(Ailment.Soaked, 100, 100, 0, false, false, 1000, 1000, 100, 100, LevelCurve.PpmOne, 1000, 100, sourceOwnerId: 1);
            AilmentActionResult flash = book.ApplyBuildup(Ailment.Frostbite, 100, 100, 0, false, false, 1000, 1000, 100, 100, LevelCurve.PpmOne, 1000, 200, sourceOwnerId: 2);
            Assert.That(flash.Reaction, Is.EqualTo(AilmentReactionKind.FlashFreeze));
            Assert.That(flash.IsCrossPlayerSynergy, Is.True);

            // Burn (P1) + Turbulent (P2) -> AirflowSpread synergy.
            book.Clear();
            book.ApplyBuildup(Ailment.Burn, 100, 100, 0, false, false, 1000, 1000, 100, 100, LevelCurve.PpmOne, 1000, 100, sourceOwnerId: 1);
            AilmentActionResult spread = book.ApplyBuildup(Ailment.Turbulent, 100, 100, 0, false, false, 1000, 1000, 100, 100, LevelCurve.PpmOne, 1000, 200, sourceOwnerId: 2);
            Assert.That(spread.Reaction, Is.EqualTo(AilmentReactionKind.AirflowSpread));
            Assert.That(spread.IsCrossPlayerSynergy, Is.True);

            // BOSS triggered Frostbite stays IsFrozen == false, yet Metal hit triggers Shatter synergy!
            var bossBook = new AilmentBook(isBoss: true) { CoopHpScalePermille = 2600 };
            bossBook.ApplyBuildup(Ailment.Frostbite, 200, 100, 0, false, false, 1000, 1000, 100, 100, LevelCurve.PpmOne, 14000, 100, sourceOwnerId: 1);
            Assert.That(bossBook.IsFrozen(200), Is.False);
            AilmentActionResult bossShatter = bossBook.OnElementalHit(Element.Metal, 100, 14000, 100, 100, LevelCurve.PpmOne, 200, sourceOwnerId: 2);
            Assert.That(bossShatter.Reaction, Is.EqualTo(AilmentReactionKind.Shatter));
            Assert.That(bossShatter.IsCrossPlayerSynergy, Is.True);
            Assert.That(bossShatter.StaggerDamage, Is.GreaterThan(0));
        }

        [Test]
        public void AllyRescueChannel_CompletesAndInterruptsDeterministically()
        {
            var ch = new AllyRescueChannel();
            Assert.That(ch.State, Is.EqualTo(AllyRescueState.Idle));

            // Self-rescue and living target rejected.
            Assert.That(ch.TryBegin(1, 1, 3000, 100, targetIsDowned: true, rescuerIsAlive: true), Is.False);
            Assert.That(ch.TryBegin(1, 2, 3000, 100, targetIsDowned: false, rescuerIsAlive: true), Is.False);

            // Nominal channel completes at 3000 ms.
            Assert.That(ch.TryBegin(1, 2, 3000, 100, targetIsDowned: true, rescuerIsAlive: true), Is.True);
            Assert.That(ch.Step(1600, true, true, true), Is.EqualTo(AllyRescueState.Channeling));
            Assert.That(ch.ProgressPermille, Is.EqualTo(500));
            Assert.That(ch.Step(3100, true, true, true), Is.EqualTo(AllyRescueState.Completed));
            Assert.That(ch.ProgressPermille, Is.EqualTo(1000));

            // Damage below threshold (5% of 200 = 10) does NOT interrupt; at threshold DOES interrupt.
            ch.Reset();
            Assert.That(ch.TryBegin(1, 2, 3000, 0, targetIsDowned: true, rescuerIsAlive: true), Is.True);
            Assert.That(ch.OnRescuerDamaged(9, 200, 50), Is.False);
            Assert.That(ch.State, Is.EqualTo(AllyRescueState.Channeling));
            Assert.That(ch.OnRescuerDamaged(10, 200, 50), Is.True);
            Assert.That(ch.State, Is.EqualTo(AllyRescueState.Interrupted));
            Assert.That(ch.LastInterruptReason, Is.EqualTo(AllyRescueInterruptReason.RescuerDamaged));

            // CC, move/act, out-of-range, and manual cancel interrupts.
            ch.Reset();
            ch.TryBegin(1, 2, 3000, 0, true, true);
            Assert.That(ch.Step(500, true, true, true, rescuerCrowdControlled: true), Is.EqualTo(AllyRescueState.Interrupted));
            Assert.That(ch.LastInterruptReason, Is.EqualTo(AllyRescueInterruptReason.RescuerCrowdControlled));

            ch.Reset();
            ch.TryBegin(1, 2, 3000, 0, true, true);
            Assert.That(ch.Step(500, true, true, true, rescuerMovedOrActed: true), Is.EqualTo(AllyRescueState.Interrupted));
            Assert.That(ch.LastInterruptReason, Is.EqualTo(AllyRescueInterruptReason.RescuerMovedOrActed));

            ch.Reset();
            ch.TryBegin(1, 2, 3000, 0, true, true);
            Assert.That(ch.Step(500, true, true, true, inRange: false), Is.EqualTo(AllyRescueState.Interrupted));
            Assert.That(ch.LastInterruptReason, Is.EqualTo(AllyRescueInterruptReason.OutOfRange));

            ch.Reset();
            ch.TryBegin(1, 2, 3000, 0, true, true);
            Assert.That(ch.Cancel(AllyRescueInterruptReason.RescuerCancelled), Is.EqualTo(AllyRescueState.Interrupted));
            Assert.That(ch.LastInterruptReason, Is.EqualTo(AllyRescueInterruptReason.RescuerCancelled));

            Assert.Throws<ContractException>(() => AllyRescueChannel.InterruptDamageThreshold(0, 50));
            Assert.Throws<ContractException>(() => ch.TryBegin(0, 2, 3000, 0, true, true));
        }

        [Test]
        public void Ailment_step_decay_is_o1_on_huge_time_jumps_and_overload_survives_coop_rescale()
        {
            var book = new AilmentBook();
            book.ApplyBuildup(Ailment.Burn, 40, 100, 0, false, false, 1000, 1000, 100, 100, LevelCurve.PpmOne, 1000, 1000);
            Assert.That(book.Gauge(Ailment.Burn), Is.GreaterThan(0));
            // Seed initial decay cursor, then jump billions of ms via O(1) division and verify full decay to 0.
            book.Step(1000, 1000, 100, 100, 100, 100, 100);
            book.Step((long)int.MaxValue * 1000L, 1000, 100, 100, 100, 100, 100);
            Assert.That(book.Gauge(Ailment.Burn), Is.EqualTo(0));

            // Overload + co-op rescale preserves both bonuses and cleanly restores SoloMaxHp on EndOverload.
            Encounter e = NewEncounter();
            MoveDef mv = Move("m_test", 10);
            CreatureDef def = Creature("c_test", mv);
            EncounterUnit u = e.AddBoss(def, (MoveDef)null, new float3(0f, 0f, 1f), 50, TestWild.For(def));
            Combatant c = u.Combatant;
            int soloMax = c.MaxHp;
            c.BeginOverload();
            int soloOverloadMax = c.MaxHp;
            Assert.That(soloOverloadMax, Is.GreaterThan(soloMax));
            c.ApplyCoopHpScalePermille(2000);
            Assert.That(c.MaxHp, Is.EqualTo(soloOverloadMax * 2));
            c.EndOverload();
            Assert.That(c.MaxHp, Is.EqualTo(soloMax * 2));
        }
    }
}
