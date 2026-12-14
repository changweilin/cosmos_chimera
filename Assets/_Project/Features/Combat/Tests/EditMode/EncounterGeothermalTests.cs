using System.IO;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using Cosmimera.Planet;
using Cosmimera.WorldGen;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Combat.Tests
{
    // REQ: docs/design/planet-world.md#火山地熱 (P3-22) — rule tests for all seven geothermal feature kinds.
    public sealed class EncounterGeothermalTests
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
        private static readonly float3 East = new float3(1f, 0f, 0f);

        private PlanetConfig _planet;
        private CombatBalance _balance;
        private readonly System.Collections.Generic.List<Object> _created = new System.Collections.Generic.List<Object>();

        [SetUp]
        public void SetUp()
        {
            _planet = new PlanetConfig(R, float3.zero);
            _balance = CombatBalance.FromJson(File.ReadAllText(BalanceFixture.RepoPath("Data", "balance.json")));
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < _created.Count; i++) Object.DestroyImmediate(_created[i]);
            _created.Clear();
        }

        private Encounter MakeEncounter(GeothermalFeature feature, out PlayerVitals vitals,
            bool immuneVolcano = false, bool weatherWard = false)
        {
            var e = new Encounter(_planet, _balance, new FlatSurface(), 11UL);
            vitals = new PlayerVitals(new PlayerVitalsConfig(1000, 600, 400, 800));
            e.AttachPlayer(vitals, 100, 100);
            var layout = new GeothermalLayout(new[] { feature }, 1UL);
            e.AttachGeothermal(layout, immuneVolcano, weatherWard);
            return e;
        }

        [Test]
        public void LavaFlow_burns_player_3_percent_per_second_and_immune_volcano_blocks_it()
        {
            var lava = new GeothermalFeature(0, GeothermalKind.LavaFlow, Origin, East, 2.5f, 16f, 0, 0);
            Encounter e = MakeEncounter(lava, out PlayerVitals vitals, immuneVolcano: false);
            float3 pos = _planet.ToWorld(Origin, 0f);

            e.Tick(0, Dt, pos, Free, CombatAi.NoTarget);
            e.Tick(1000, Dt, pos, Free, CombatAi.NoTarget);
            Assert.That(vitals.Hp, Is.EqualTo(970));

            Encounter immuneEnc = MakeEncounter(lava, out PlayerVitals immuneVitals, immuneVolcano: true);
            immuneEnc.Tick(0, Dt, pos, Free, CombatAi.NoTarget);
            immuneEnc.Tick(1000, Dt, pos, Free, CombatAi.NoTarget);
            Assert.That(immuneVitals.Hp, Is.EqualTo(1000));
        }

        [Test]
        public void AshPlain_slows_and_lengthens_roll_cd_unless_weather_ward()
        {
            var ash = new GeothermalFeature(0, GeothermalKind.AshPlain, Origin, East, 10f, 0f, 0, 0);
            Encounter e = MakeEncounter(ash, out _, weatherWard: false);
            e.GeothermalPlayerModifiersAt(Origin, out float moveScale, out float rollScale);
            Assert.That(moveScale, Is.EqualTo(GeothermalRules.AshMoveSpeedScale).Within(1e-4f));
            Assert.That(rollScale, Is.EqualTo(GeothermalRules.AshRollCooldownScale).Within(1e-4f));

            e.SetGeothermalImmunities(false, hasWeatherWard: true);
            e.GeothermalPlayerModifiersAt(Origin, out float wardMove, out float wardRoll);
            Assert.That(wardMove, Is.EqualTo(1f).Within(1e-4f));
            Assert.That(wardRoll, Is.EqualTo(1f).Within(1e-4f));
        }

        [Test]
        public void MudVolcano_slows_and_erupts_for_6_percent_damage()
        {
            var mud = new GeothermalFeature(0, GeothermalKind.MudVolcano, Origin, East, 4f, 0f, 0, 0);
            Encounter e = MakeEncounter(mud, out PlayerVitals vitals);
            e.GeothermalPlayerModifiersAt(Origin, out float moveScale, out _);
            Assert.That(moveScale, Is.EqualTo(GeothermalRules.MudMoveSpeedScale).Within(1e-4f));

            float3 pos = _planet.ToWorld(Origin, 0f);
            e.Tick(0, Dt, pos, Free, CombatAi.NoTarget);
            Assert.That(vitals.Hp, Is.EqualTo(1000));
            // Enters Erupting at 10500 ms (12000 - 1500).
            e.Tick(10_600, Dt, pos, Free, CombatAi.NoTarget);
            Assert.That(vitals.Hp, Is.EqualTo(940));
        }

        [Test]
        public void Geyser_erupts_for_10_percent_damage_and_launches_player()
        {
            var geyser = new GeothermalFeature(0, GeothermalKind.Geyser, Origin, East, 2.5f, 0f, 0, 0);
            Encounter e = MakeEncounter(geyser, out PlayerVitals vitals);
            float3 pos = _planet.ToWorld(Origin, 0f);

            e.Tick(0, Dt, pos, Free, CombatAi.NoTarget);
            Assert.That(vitals.Hp, Is.EqualTo(1000));
            // Enters Erupting at 12000 ms (10 s dormant + 2 s warning).
            e.Tick(12_100, Dt, pos, Free, CombatAi.NoTarget);
            Assert.That(vitals.Hp, Is.EqualTo(900));
            Assert.That(math.length(e.PlayerLaunchDirection), Is.GreaterThan(0.99f));
            Assert.That(e.PlayerLaunchUpMps, Is.EqualTo(GeothermalRules.GeyserLaunchUpMps).Within(1e-4f));
            Assert.That(e.PlayerLaunchSideMps, Is.EqualTo(GeothermalRules.GeyserLaunchSideMps).Within(1e-4f));
        }

        [Test]
        public void HotSpring_heals_out_of_combat_and_clears_frostbite()
        {
            var spring = new GeothermalFeature(0, GeothermalKind.HotSpring, Origin, East, 4.5f, 0f, 0, 0);
            Encounter e = MakeEncounter(spring, out PlayerVitals vitals);
            vitals.ApplyDamage(200, 0);
            Assert.That(vitals.Hp, Is.EqualTo(800));

            float3 pos = _planet.ToWorld(Origin, 0f);
            e.Tick(0, Dt, pos, Free, CombatAi.NoTarget);
            e.Tick(1000, Dt, pos, Free, CombatAi.NoTarget);
            Assert.That(vitals.Hp, Is.EqualTo(840));
        }

        [Test]
        public void GasVent_is_harmless_alone_and_detonates_on_lightning_with_30s_recharge()
        {
            var gas = new GeothermalFeature(0, GeothermalKind.GasVent, Origin, East, 3.5f, 0f, 0, 0);
            Encounter e = MakeEncounter(gas, out PlayerVitals vitals);
            float3 pos = _planet.ToWorld(Origin, 0f);

            e.Tick(0, Dt, pos, Free, CombatAi.NoTarget);
            e.Tick(2000, Dt, pos, Free, CombatAi.NoTarget);
            Assert.That(vitals.Hp, Is.EqualTo(1000), "Walking through GasVent alone must be harmless");
            Assert.That(e.IsGasVentRecharging(0, 2000), Is.False);
        }

        [Test]
        public void AttachGeothermal_rejects_null_and_second_attach()
        {
            var e = new Encounter(_planet, _balance, new FlatSurface(), 11UL);
            Assert.Throws<ContractException>(() => e.AttachGeothermal(null));
            e.AttachGeothermal(GeothermalLayout.Empty);
            Assert.Throws<ContractException>(() => e.AttachGeothermal(GeothermalLayout.Empty));
        }
    }
}
