using System.IO;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using Cosmimera.Planet;
using Cosmimera.WorldGen;
using NUnit.Framework;
using Unity.Mathematics;

namespace Cosmimera.Combat.Tests
{
    // REQ: docs/design/underwater.md (P3-23) — oxygen, hypoxia, underwater combat modifiers, DeepSeaVent & KelpForest.
    public sealed class EncounterUnderwaterTests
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
        private static readonly float3 Origin = new float3(0f, 1f, 0f);

        private PlanetConfig _planet;
        private CombatBalance _balance;

        [SetUp]
        public void SetUp()
        {
            _planet = new PlanetConfig(R, float3.zero);
            _balance = CombatBalance.FromJson(File.ReadAllText(BalanceFixture.RepoPath("Data", "balance.json")));
        }

        [Test]
        public void PlayerOxygen_drains_halves_with_dive_recovers_at_30s_per_s_and_ticks_hypoxia()
        {
            var o2 = new PlayerOxygen();
            Assert.That(o2.OxygenMs, Is.EqualTo(UnderwaterRules.BaseMaxOxygenMs));

            // Shallow wading (<= 1 m) does not drain.
            Assert.That(o2.Step(5_000, 0.8f, hasDive: false, hasImmuneDeepSea: false, inSafeBubble: false), Is.EqualTo(0));
            Assert.That(o2.OxygenMs, Is.EqualTo(90_000));
            Assert.That(o2.ShouldShowHud, Is.False);

            // Dive halves consumption: 20 s elapsed -> 10 s oxygen consumed (180 s effective).
            Assert.That(o2.Step(20_000, 5f, hasDive: true, hasImmuneDeepSea: false, inSafeBubble: false), Is.EqualTo(0));
            Assert.That(o2.OxygenMs, Is.EqualTo(80_000));
            Assert.That(o2.ShouldShowHud, Is.True);
            Assert.That(o2.IsLowWarning, Is.False);

            // Recover at 30 s/s inside bubble or at surface: 1 s restores +30 s -> full 90 s.
            Assert.That(o2.Step(1_000, 5f, hasDive: true, hasImmuneDeepSea: false, inSafeBubble: true), Is.EqualTo(0));
            Assert.That(o2.OxygenMs, Is.EqualTo(90_000));

            // Drain below 25% -> low warning flashes.
            o2.Step(70_000, 5f, hasDive: false, hasImmuneDeepSea: false, inSafeBubble: false);
            Assert.That(o2.OxygenMs, Is.EqualTo(20_000));
            Assert.That(o2.IsLowWarning, Is.True);

            // Deplete past 0 -> hypoxia ticks every 1 s.
            int ticks = o2.Step(23_500, 5f, hasDive: false, hasImmuneDeepSea: false, inSafeBubble: false);
            Assert.That(o2.OxygenMs, Is.EqualTo(0));
            Assert.That(o2.IsHypoxic, Is.True);
            Assert.That(ticks, Is.EqualTo(3));

            // immune_deep_sea grants infinite oxygen and hides HUD.
            Assert.That(o2.Step(5_000, 15f, hasDive: true, hasImmuneDeepSea: true, inSafeBubble: false), Is.EqualTo(0));
            Assert.That(o2.IsInfinite, Is.True);
            Assert.That(o2.IsHypoxic, Is.False);
            Assert.That(o2.ShouldShowHud, Is.False);
            Assert.That(o2.OxygenMs, Is.EqualTo(90_000));
        }

        [Test]
        public void UnderwaterCombatRules_apply_aquatic_eligibility_and_elemental_modifiers()
        {
            Assert.That(UnderwaterCombatRules.IsAquaticElement(Element.Water), Is.True);
            Assert.That(UnderwaterCombatRules.IsAquaticElement(Element.Ice), Is.True);
            Assert.That(UnderwaterCombatRules.IsAquaticElement(Element.Thunder), Is.True);
            Assert.That(UnderwaterCombatRules.IsAquaticElement(Element.Fire), Is.False);

            Assert.That(UnderwaterCombatRules.CreatureMoveSpeedPermille(true, isAquaticAdapted: true), Is.EqualTo(1000));
            Assert.That(UnderwaterCombatRules.CreatureMoveSpeedPermille(true, isAquaticAdapted: false), Is.EqualTo(850));
            Assert.That(UnderwaterCombatRules.CreatureMoveSpeedPermille(false, isAquaticAdapted: false), Is.EqualTo(1000));

            Assert.That(UnderwaterCombatRules.MovePowerPermille(true, Element.Fire), Is.EqualTo(700));
            Assert.That(UnderwaterCombatRules.MovePowerPermille(true, Element.Water), Is.EqualTo(1000));
            Assert.That(UnderwaterCombatRules.HitVolumeBonusPercent(true, Element.Thunder), Is.EqualTo(15));
            Assert.That(UnderwaterCombatRules.ThunderAilmentBuildupPermille(true, Element.Thunder), Is.EqualTo(1250));
        }

        [Test]
        public void Encounter_hypoxia_deals_5_percent_per_second_and_deep_sea_vent_refills_and_erupts()
        {
            var vent = new UnderwaterFeature(0, UnderwaterFeatureKind.DeepSeaVent, Origin, 4f, 12f, 0, WorldEra.AgeOfSail, 0);
            var layout = new UnderwaterLayout(new[] { vent }, 1UL);
            var e = new Encounter(_planet, _balance, new FlatSurface(), 17UL);
            var vitals = new PlayerVitals(new PlayerVitalsConfig(1000, 600, 400, 800));
            e.AttachPlayer(vitals, 100, 100);
            e.AttachUnderwater(layout, _ => 12f, inSafeBubbleAt: null, hasDive: false, hasImmuneDeepSea: false);

            // Far from vent -> oxygen drains and hypoxia hurts 5%/s (50 HP/s).
            float3 farPos = _planet.ToWorld(new float3(0f, -1f, 0f), 0f);
            e.Tick(0, Dt, farPos, Free, CombatAi.NoTarget);
            for (long t = 5_000; t <= 95_000; t += 5_000)
            {
                e.Tick(t, Dt, farPos, Free, CombatAi.NoTarget);
            }

            Assert.That(e.IsPlayerHypoxic, Is.True);
            Assert.That(vitals.Hp, Is.LessThan(1000));
            Assert.That(vitals.IsDowned, Is.False, "Hypoxia must not instant-kill");

            // Move into DeepSeaVent bubble column -> oxygen rapidly recovers to full.
            float3 ventPos = _planet.ToWorld(Origin, 0f);
            e.Tick(99_000, Dt, ventPos, Free, CombatAi.NoTarget);
            Assert.That(e.PlayerOxygen.OxygenMs, Is.EqualTo(UnderwaterRules.BaseMaxOxygenMs));
            Assert.That(e.IsPlayerHypoxic, Is.False);

            // Vent erupts on 15 s cycle (10 s dormant + 2 s warning -> erupts at 12 s, 27 s, ..., 102 s).
            int hpBefore = vitals.Hp;
            e.Tick(102_500, Dt, ventPos, Free, CombatAi.NoTarget);
            Assert.That(vitals.Hp, Is.EqualTo(hpBefore - 80), "DeepSeaVent thermal eruption deals 8% MaxHP");
        }

        [Test]
        public void AttachUnderwater_rejects_null_and_second_attach()
        {
            var e = new Encounter(_planet, _balance, new FlatSurface(), 17UL);
            Assert.Throws<ContractException>(() => e.AttachUnderwater(null, _ => 0f));
            Assert.Throws<ContractException>(() => e.AttachUnderwater(UnderwaterLayout.Empty, null));
            e.AttachUnderwater(UnderwaterLayout.Empty, _ => 0f);
            Assert.Throws<ContractException>(() => e.AttachUnderwater(UnderwaterLayout.Empty, _ => 0f));
        }
    }
}
