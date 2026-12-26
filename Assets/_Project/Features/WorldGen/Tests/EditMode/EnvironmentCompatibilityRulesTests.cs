using System.Collections.Generic;
using NUnit.Framework;

namespace Cosmimera.WorldGen.Tests.EditMode
{
    public sealed class EnvironmentCompatibilityRulesTests
    {
        [Test]
        public void Historical_relics_remain_valid_while_active_phenomena_require_active_sources_not_planet_color()
        {
            var context = new EnvironmentSiteContext(
                landformId: "volcano_foothills",
                planetTypeId: "verdant_planet",
                atmosphere: AtmosphereState.Breathable,
                liquidWater: LiquidWaterState.None,
                illumination: IlluminationRegime.NormalDayNight,
                activeSources: ActiveSourceFlags.None,
                historicalRelics: HistoricalRelicFlags.AncientRiverbed | HistoricalRelicFlags.RetreatedGlacialValley | HistoricalRelicFlags.OldCooledLava,
                moisturePermille: 200,
                temperatureC: 18,
                planetColorImpliesActiveGeology: true);

            Assert.That(EnvironmentCompatibilityRules.CanPreserveHistoricalRelic(HistoricalRelicFlags.AncientRiverbed, context), Is.True);
            Assert.That(EnvironmentCompatibilityRules.CanPreserveHistoricalRelic(HistoricalRelicFlags.RetreatedGlacialValley, context), Is.True);
            Assert.That(EnvironmentCompatibilityRules.CanPreserveHistoricalRelic(HistoricalRelicFlags.OldCooledLava, context), Is.True);

            CompatibilityCheckResult waterRes = EnvironmentCompatibilityRules.EvaluateSiteFeatures(context, LocalFeatureFlags.ActiveFlowingWater);
            Assert.That(waterRes.IsCompatible, Is.False);
            Assert.That(waterRes.HasCode(CompatibilityViolationCode.ActiveWaterWithoutSource), Is.True);

            CompatibilityCheckResult iceRes = EnvironmentCompatibilityRules.EvaluateSiteFeatures(context, LocalFeatureFlags.ActiveGlacierFlow);
            Assert.That(iceRes.IsCompatible, Is.False);
            Assert.That(iceRes.HasCode(CompatibilityViolationCode.ActiveIceWithoutSource), Is.True);

            CompatibilityCheckResult lavaRes = EnvironmentCompatibilityRules.EvaluateSiteFeatures(context, LocalFeatureFlags.ActiveVolcanicEruption);
            Assert.That(lavaRes.IsCompatible, Is.False);
            Assert.That(lavaRes.HasCode(CompatibilityViolationCode.ActiveEruptionWithoutSource), Is.True);
        }

        [Test]
        public void Airless_and_thin_atmosphere_enforce_weather_vortex_and_lightning_limits()
        {
            var airless = new EnvironmentSiteContext(
                landformId: "desert",
                planetTypeId: "storm_planet",
                atmosphere: AtmosphereState.None,
                liquidWater: LiquidWaterState.None,
                illumination: IlluminationRegime.NormalDayNight,
                activeSources: ActiveSourceFlags.None,
                historicalRelics: HistoricalRelicFlags.ErodedOrDryChannel,
                moisturePermille: 0,
                temperatureC: -20);

            CompatibilityCheckResult airlessRes = EnvironmentCompatibilityRules.EvaluateSiteFeatures(
                airless,
                LocalFeatureFlags.WindOrAirborneSound | LocalFeatureFlags.RainOrPrecipitation | LocalFeatureFlags.DenseFog | LocalFeatureFlags.DustLifting);
            Assert.That(airlessRes.IsCompatible, Is.False);
            Assert.That(airlessRes.HasCode(CompatibilityViolationCode.AirlessBlocksAtmosphericWeather), Is.True);
            Assert.That(EnvironmentCompatibilityRules.CanSpawnVortex(airless, AtmosphericVortexKind.DustDevil), Is.False);
            Assert.That(EnvironmentCompatibilityRules.CanSpawnVortex(airless, AtmosphericVortexKind.Tornado, tornadoEffectivePermille: 500), Is.False);
            Assert.That(EnvironmentCompatibilityRules.CanUseAtmosphericLightning(airless), Is.False);

            var thin = new EnvironmentSiteContext(
                landformId: "desert",
                planetTypeId: "wind_planet",
                atmosphere: AtmosphereState.Thin,
                liquidWater: LiquidWaterState.SeasonalOrTrace,
                illumination: IlluminationRegime.NormalDayNight,
                activeSources: ActiveSourceFlags.None,
                historicalRelics: HistoricalRelicFlags.None,
                moisturePermille: 150,
                temperatureC: 10);

            Assert.That(EnvironmentCompatibilityRules.EvaluateSiteFeatures(thin, LocalFeatureFlags.DustLifting).IsCompatible, Is.True);
            CompatibilityCheckResult thinDense = EnvironmentCompatibilityRules.EvaluateSiteFeatures(
                thin,
                LocalFeatureFlags.DenseFog | LocalFeatureFlags.DenseForest);
            Assert.That(thinDense.IsCompatible, Is.False);
            Assert.That(thinDense.HasCode(CompatibilityViolationCode.ThinAtmosphereBlocksDenseWeatherOrForest), Is.True);
        }

        [Test]
        public void Dry_sites_reject_aquatic_vegetation_and_swim_triggers()
        {
            var dry = new EnvironmentSiteContext(
                landformId: "canyon",
                planetTypeId: "solar_planet",
                atmosphere: AtmosphereState.Breathable,
                liquidWater: LiquidWaterState.None,
                illumination: IlluminationRegime.NormalDayNight,
                activeSources: ActiveSourceFlags.None,
                historicalRelics: HistoricalRelicFlags.AncientRiverbed,
                moisturePermille: 100,
                temperatureC: 32);

            CompatibilityCheckResult res = EnvironmentCompatibilityRules.EvaluateSiteFeatures(
                dry,
                LocalFeatureFlags.AquaticVegetation | LocalFeatureFlags.SwimTriggerZone);
            Assert.That(res.IsCompatible, Is.False);
            Assert.That(res.HasCode(CompatibilityViolationCode.DryBlocksAquaticVegetation), Is.True);
            Assert.That(res.HasCode(CompatibilityViolationCode.DryBlocksSwimTriggerZone), Is.True);
        }

        [Test]
        public void Eternal_dark_requires_real_energy_and_fresh_lava_rejects_flora()
        {
            var darkBiolumOnly = new EnvironmentSiteContext(
                landformId: "eternal_night",
                planetTypeId: "twilight_planet",
                atmosphere: AtmosphereState.Breathable,
                liquidWater: LiquidWaterState.Frozen,
                illumination: IlluminationRegime.ConstantEternalNight,
                activeSources: ActiveSourceFlags.BioluminescenceOnly | ActiveSourceFlags.OrbitMatchesConstantLight,
                historicalRelics: HistoricalRelicFlags.None,
                moisturePermille: 300,
                temperatureC: -15);

            CompatibilityCheckResult noEnergy = EnvironmentCompatibilityRules.EvaluateSiteFeatures(
                darkBiolumOnly,
                LocalFeatureFlags.EternalDarkEcology);
            Assert.That(noEnergy.IsCompatible, Is.False);
            Assert.That(noEnergy.HasCode(CompatibilityViolationCode.EternalDarkEcologyWithoutEnergySource), Is.True);

            var darkChemo = new EnvironmentSiteContext(
                landformId: "eternal_night",
                planetTypeId: "twilight_planet",
                atmosphere: AtmosphereState.Breathable,
                liquidWater: LiquidWaterState.PersistentLiquid,
                illumination: IlluminationRegime.ConstantEternalNight,
                activeSources: ActiveSourceFlags.ChemosyntheticProducers | ActiveSourceFlags.GeothermalHeat | ActiveSourceFlags.OrbitMatchesConstantLight,
                historicalRelics: HistoricalRelicFlags.None,
                moisturePermille: 600,
                temperatureC: 8);

            Assert.That(EnvironmentCompatibilityRules.EvaluateSiteFeatures(
                darkChemo,
                LocalFeatureFlags.EternalDarkEcology | LocalFeatureFlags.ConstantDayNightOverride).IsCompatible, Is.True);

            var freshLava = EnvironmentCompatibilityRules.EvaluateSiteFeatures(
                darkChemo,
                LocalFeatureFlags.FreshLavaSurface | LocalFeatureFlags.MatureOrPioneerFlora);
            Assert.That(freshLava.IsCompatible, Is.False);
            Assert.That(freshLava.HasCode(CompatibilityViolationCode.FreshLavaBlocksFlora), Is.True);
        }

        [Test]
        public void Natural_and_summoned_anomalies_share_unified_rules_including_basalt_ash_and_vacuum_ion_storm()
        {
            var basaltNoSource = new EnvironmentSiteContext(
                landformId: "basalt_terrace",
                planetTypeId: "verdant_planet",
                atmosphere: AtmosphereState.Breathable,
                liquidWater: LiquidWaterState.SeasonalOrTrace,
                illumination: IlluminationRegime.NormalDayNight,
                activeSources: ActiveSourceFlags.None,
                historicalRelics: HistoricalRelicFlags.OldCooledLava,
                moisturePermille: 300,
                temperatureC: 15);

            AnomalyCheckResult natAsh = EnvironmentCompatibilityRules.EvaluateWeatherAnomaly(basaltNoSource, WeatherAnomalyKind.VolcanicAsh, WeatherOrigin.Natural);
            AnomalyCheckResult sumAsh = EnvironmentCompatibilityRules.EvaluateWeatherAnomaly(basaltNoSource, WeatherAnomalyKind.VolcanicAsh, WeatherOrigin.Summoned);
            Assert.That(natAsh.IsAllowed, Is.False);
            Assert.That(sumAsh.IsAllowed, Is.False);
            Assert.That(natAsh.ViolationCode, Is.EqualTo(CompatibilityViolationCode.AnomalyRequiresActiveAshSource));
            Assert.That(sumAsh.ViolationCode, Is.EqualTo(natAsh.ViolationCode));

            var basaltWithSource = new EnvironmentSiteContext(
                landformId: "basalt_terrace",
                planetTypeId: "verdant_planet",
                atmosphere: AtmosphereState.Breathable,
                liquidWater: LiquidWaterState.SeasonalOrTrace,
                illumination: IlluminationRegime.NormalDayNight,
                activeSources: ActiveSourceFlags.NearbyVolcanicAshSource,
                historicalRelics: HistoricalRelicFlags.OldCooledLava,
                moisturePermille: 300,
                temperatureC: 15);

            Assert.That(EnvironmentCompatibilityRules.EvaluateWeatherAnomaly(basaltWithSource, WeatherAnomalyKind.VolcanicAsh, WeatherOrigin.Summoned).IsAllowed, Is.True);
            Assert.That(EnvironmentCompatibilityRules.EvaluateWeatherAnomaly(basaltNoSource, WeatherAnomalyKind.VolcanicAsh, WeatherOrigin.Dispel).IsAllowed, Is.True);

            var spaceVacuum = new EnvironmentSiteContext(
                landformId: "space",
                planetTypeId: "storm_planet",
                atmosphere: AtmosphereState.None,
                liquidWater: LiquidWaterState.None,
                illumination: IlluminationRegime.NormalDayNight,
                activeSources: ActiveSourceFlags.None,
                historicalRelics: HistoricalRelicFlags.None,
                moisturePermille: 0,
                temperatureC: -120,
                isIndoorRoomModule: true);

            AnomalyCheckResult ionRes = EnvironmentCompatibilityRules.EvaluateWeatherAnomaly(spaceVacuum, WeatherAnomalyKind.IonStorm, WeatherOrigin.Natural);
            Assert.That(ionRes.IsAllowed, Is.True);
            Assert.That(ionRes.UseChargedParticleFallback, Is.True);

            AnomalyCheckResult tornadoRes = EnvironmentCompatibilityRules.EvaluateWeatherAnomaly(spaceVacuum, WeatherAnomalyKind.Tornado, WeatherOrigin.Summoned);
            Assert.That(tornadoRes.IsAllowed, Is.False);
            Assert.That(tornadoRes.ViolationCode, Is.EqualTo(CompatibilityViolationCode.AnomalyRequiresAtmosphere));
        }

        [Test]
        public void Quest_reachability_reports_conflicts_and_home_planet_requires_all_24_landforms()
        {
            var dryContext = new EnvironmentSiteContext(
                landformId: "desert",
                planetTypeId: "solar_planet",
                atmosphere: AtmosphereState.Breathable,
                liquidWater: LiquidWaterState.None,
                illumination: IlluminationRegime.NormalDayNight,
                activeSources: ActiveSourceFlags.None,
                historicalRelics: HistoricalRelicFlags.AncientRiverbed,
                moisturePermille: 120,
                temperatureC: 35);

            var questReq = new QuestRequirement("quest_river_shrine", requiresWater: true, requiresAtmosphere: true);
            CompatibilityCheckResult questRes = EnvironmentCompatibilityRules.EvaluateQuestReachability(dryContext, questReq);
            Assert.That(questRes.IsCompatible, Is.False);
            Assert.That(questRes.RequiresAlternativePlacement, Is.True);
            Assert.That(questRes.HasCode(CompatibilityViolationCode.QuestReachabilityConflict), Is.True);

            Assert.That(EnvironmentCompatibilityRules.CanonicalLandformIds.Count, Is.EqualTo(EnvironmentCompatibilityRules.RequiredHomePlanetLandformCount));
            Assert.That(EnvironmentCompatibilityRules.EvaluateHomePlanetCoverage(EnvironmentCompatibilityRules.CanonicalLandformIds).IsCompatible, Is.True);

            var incomplete = new List<string>(EnvironmentCompatibilityRules.CanonicalLandformIds);
            incomplete.Remove("basalt_terrace");
            CompatibilityCheckResult covRes = EnvironmentCompatibilityRules.EvaluateHomePlanetCoverage(incomplete);
            Assert.That(covRes.IsCompatible, Is.False);
            Assert.That(covRes.HasCode(CompatibilityViolationCode.HomePlanetLandformMissing), Is.True);
        }

        [Test]
        public void Context_hash_is_deterministic_across_repeated_calls()
        {
            var ctx = new EnvironmentSiteContext(
                landformId: "swamp",
                planetTypeId: "verdant_planet",
                atmosphere: AtmosphereState.Dense,
                liquidWater: LiquidWaterState.PersistentLiquid,
                illumination: IlluminationRegime.NormalDayNight,
                activeSources: ActiveSourceFlags.FlowingWater | ActiveSourceFlags.MoistureSupply,
                historicalRelics: HistoricalRelicFlags.None,
                moisturePermille: 850,
                temperatureC: 24);

            ulong h1 = EnvironmentCompatibilityRules.ComputeContextHash(ctx, LocalFeatureFlags.DenseFog | LocalFeatureFlags.AquaticVegetation);
            ulong h2 = EnvironmentCompatibilityRules.ComputeContextHash(ctx, LocalFeatureFlags.DenseFog | LocalFeatureFlags.AquaticVegetation);
            ulong h3 = EnvironmentCompatibilityRules.ComputeContextHash(ctx, LocalFeatureFlags.None);

            Assert.That(h1, Is.EqualTo(h2));
            Assert.That(h1, Is.Not.EqualTo(h3));
        }


        [Test]
        public void RadDust_is_native_when_future_era_settlement_proximity_is_true()
        {
            Assert.That(
                EnvironmentCompatibilityRules.IsAnomalyNativeToLandform(
                    WeatherAnomalyKind.RadDust, "wasteland", "barren_planet", isFutureEraSettlementProximity: false),
                Is.False);
            Assert.That(
                EnvironmentCompatibilityRules.IsAnomalyNativeToLandform(
                    WeatherAnomalyKind.RadDust, "wasteland", "barren_planet", isFutureEraSettlementProximity: true),
                Is.True);
        }

        [Test]
        public void ComputeContextHash_separates_landform_and_planet_string_boundaries()
        {
            var ctxA = new EnvironmentSiteContext(
                "ab", "c", AtmosphereState.Breathable, LiquidWaterState.None,
                IlluminationRegime.NormalDayNight, ActiveSourceFlags.None, HistoricalRelicFlags.None, 300, 15);
            var ctxB = new EnvironmentSiteContext(
                "a", "bc", AtmosphereState.Breathable, LiquidWaterState.None,
                IlluminationRegime.NormalDayNight, ActiveSourceFlags.None, HistoricalRelicFlags.None, 300, 15);

            ulong ha = EnvironmentCompatibilityRules.ComputeContextHash(ctxA, LocalFeatureFlags.None);
            ulong hb = EnvironmentCompatibilityRules.ComputeContextHash(ctxB, LocalFeatureFlags.None);
            Assert.That(ha, Is.Not.EqualTo(hb));
        }
    }
}
