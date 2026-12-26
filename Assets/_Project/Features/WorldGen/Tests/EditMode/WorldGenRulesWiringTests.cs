using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using NUnit.Framework;
using Unity.Mathematics;

namespace Cosmimera.WorldGen.Tests
{
    public sealed class WorldGenRulesWiringTests
    {
        private static readonly float3 Equator = new float3(1f, 0f, 0f);

        private static EnvironmentSiteContext MakeContext(
            string landformId,
            string planetTypeId = "verdant_planet",
            AtmosphereState atmosphere = AtmosphereState.Breathable,
            LiquidWaterState liquidWater = LiquidWaterState.PersistentLiquid,
            IlluminationRegime illumination = IlluminationRegime.NormalDayNight,
            ActiveSourceFlags activeSources = ActiveSourceFlags.FlowingWater | ActiveSourceFlags.MoistureSupply,
            HistoricalRelicFlags relics = HistoricalRelicFlags.None,
            bool isHomePlanet = false) =>
            new EnvironmentSiteContext(
                landformId,
                planetTypeId,
                atmosphere,
                liquidWater,
                illumination,
                activeSources,
                relics,
                moisturePermille: 500,
                temperatureC: 15,
                isIndoorRoomModule: false,
                isHomePlanet: isHomePlanet);

        [Test]
        public void P3_42_WeatherField_EvaluateCompatible_blocks_impossible_channels_in_vacuum_and_dry_sites()
        {
            var site = new WeatherSite(42UL, "mineral_planet", null, 0, Equator, "desert");
            var vacuum = MakeContext("desert", "mineral_planet", AtmosphereState.None, LiquidWaterState.None,
                activeSources: ActiveSourceFlags.None);
            var into = new int[WeatherField.AttrCount];

            WeatherField.EvaluateCompatible(site, vacuum, 120_000, null, into);

            for (int i = 0; i < (int)WeatherAttr.Heat; i++)
            {
                Assert.That(into[i], Is.Zero, $"channel {i} must be 0 in vacuum");
            }

            Assert.That(into[(int)WeatherAttr.Heat], Is.InRange(0, 1000));

            for (int i = (int)WeatherKind.RadDust; i <= (int)WeatherKind.Miasma; i++)
            {
                Assert.That(into[i], Is.Zero, $"exotic {(WeatherKind)i} must be 0 in vacuum");
            }
        }

        [Test]
        public void P3_42_WeatherField_EvaluateAnomalyCompatible_treats_natural_and_summoned_identically()
        {
            EnvironmentSiteContext ctx = MakeContext("basalt_terrace", "verdant_planet",
                activeSources: ActiveSourceFlags.None,
                relics: HistoricalRelicFlags.OldCooledLava);

            AnomalyCheckResult natural = WeatherField.EvaluateAnomalyCompatible(ctx, WeatherAnomalyKind.VolcanicAsh, WeatherOrigin.Natural);
            AnomalyCheckResult summoned = WeatherField.EvaluateAnomalyCompatible(ctx, WeatherAnomalyKind.VolcanicAsh, WeatherOrigin.Summoned);

            Assert.That(summoned.IsAllowed, Is.EqualTo(natural.IsAllowed));
            Assert.That(summoned.ViolationCode, Is.EqualTo(natural.ViolationCode));
        }

        [Test]
        public void P3_42_TerrainProfiles_CheckSiteCompatibility_and_TryGetLandformRules_delegate_cleanly()
        {
            EnvironmentSiteContext ctx = MakeContext("volcano_foothills", "lava_planet",
                activeSources: ActiveSourceFlags.ActiveEruption | ActiveSourceFlags.NearbyVolcanicAshSource);
            CompatibilityCheckResult result = TerrainProfiles.CheckSiteCompatibility(ctx, LocalFeatureFlags.ActiveVolcanicEruption);
            Assert.That(result.IsCompatible, Is.True);

            foreach (string id in ScatterBiomes.BiomeIds)
            {
                Assert.That(TerrainProfiles.TryGetLandformRules(id, out LandformRuleProfile profile), Is.True, id);
                Assert.That(profile.LandformId, Is.EqualTo(id));
            }
        }

        [Test]
        public void P3_49_ScatterBiomes_ComputeOverlapPermille_matches_five_dual_layer_flagged_pairs()
        {
            var dualPairs = new[]
            {
                ("basalt_terrace", "volcano_foothills"),
                ("basalt_terrace", "rift_valley"),
                ("cirque", "mountain"),
                ("rift_valley", "volcano_foothills"),
                ("cavern_outer", "karst"),
            };

            foreach ((string a, string b) in dualPairs)
            {
                int canopy = ScatterBiomes.ComputeOverlapPermille(a, b, false);
                int under = ScatterBiomes.ComputeOverlapPermille(a, b, true);
                Assert.That(GeneralLandformRules.RequiresManualOverlapReview(canopy, under), Is.True,
                    $"{a} <-> {b}: canopy={canopy}, under={under}");
            }

            // Distinct biomes must not trigger dual-layer review.
            int iceCanopy = ScatterBiomes.ComputeOverlapPermille("ice_field", "forest", false);
            int iceUnder = ScatterBiomes.ComputeOverlapPermille("ice_field", "forest", true);
            Assert.That(GeneralLandformRules.RequiresManualOverlapReview(iceCanopy, iceUnder), Is.False);
        }

        [Test]
        public void P3_43_ScatterBiomes_FilterPlacement_blocks_vegetation_on_ice_substrate()
        {
            EnvironmentSiteContext ctx = MakeContext("glacier", "ice_crystal_planet",
                liquidWater: LiquidWaterState.Frozen,
                activeSources: ActiveSourceFlags.ActiveIceMotion);
            var candidate = new ScatterCandidate(
                ScatterCandidateKind.CanopyTree,
                SurfaceSubstrateKind.GlacierIce,
                0,
                0,
                false,
                false);

            ScatterFilterResult result = ScatterBiomes.FilterPlacement(ctx, candidate);
            Assert.That(result.IsAllowed, Is.False);
        }

        [Test]
        public void P3_50_51_RoomDungeonPlanner_wires_admission_scheduler_and_wave_mapping()
        {
            var contributors = new[]
            {
                new PartyUtilityContributor(PartySlotRole.Lead, AssistantVesselKind.None, FieldUtility.ImmuneVolcano),
            };
            TerrainAdmissionResult admitted = RoomDungeonPlanner.EvaluateAdmission(
                "volcano", TerrainPlanetContext.RandomPlanet, contributors, false, false);
            Assert.That(admitted.Status, Is.EqualTo(TerrainAdmissionStatus.AdmittedImmune));

            TerrainAdmissionResult denied = RoomDungeonPlanner.EvaluateAdmission(
                "volcano", TerrainPlanetContext.RandomPlanet, Array.Empty<PartyUtilityContributor>(), false, false);
            Assert.That(denied.Status, Is.EqualTo(TerrainAdmissionStatus.DeniedMissingImmunity));

            HazardTimelineScheduler scheduler = RoomDungeonPlanner.CreateHazardScheduler(99UL, 0b111UL, 2);
            Assert.That(scheduler.WorldSeed, Is.EqualTo(99UL));
            Assert.That(scheduler.GenVersion, Is.EqualTo(RoomDungeonPlanner.GeneratorVersion));

            string[] wave1 = { "volcano", "ice_cap", "rainforest", "cave", "deep_sea" };
            string[] wave2 = { "tower", "laboratory", "labyrinth", "temple", "space" };
            foreach (string id in wave1) Assert.That(RoomDungeonPlanner.GetRuleWave(id), Is.EqualTo(1), id);
            foreach (string id in wave2) Assert.That(RoomDungeonPlanner.GetRuleWave(id), Is.EqualTo(2), id);
            Assert.That(RoomDungeonPlanner.GetRuleWave("grassland"), Is.Zero);
        }

        [Test]
        public void Wiring_preconditions_throw_ContractException()
        {
            var ctx = MakeContext("grassland");
            var site = new WeatherSite(1UL, "verdant_planet", null, 0, Equator, "grassland");
            Assert.Throws<ContractException>(() =>
                WeatherField.EvaluateCompatible(site, ctx, 0, null, new int[WeatherField.AttrCount], (WeatherOrigin)99));
            Assert.Throws<ContractException>(() =>
                RoomDungeonPlanner.CreateHazardScheduler(1UL, 0UL, 1));
            Assert.Throws<ContractException>(() =>
                ScatterBiomes.GetLayerWeights(-1, false));
        }
    }
}
