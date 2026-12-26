using System.Collections.Generic;
using NUnit.Framework;

namespace Cosmimera.WorldGen.Tests.EditMode
{
    public sealed class GeneralLandformRulesTests
    {
        [Test]
        public void All_24_canonical_landforms_have_matching_rule_profiles()
        {
            Assert.That(GeneralLandformRules.AllProfiles.Count, Is.EqualTo(EnvironmentCompatibilityRules.RequiredHomePlanetLandformCount));
            Assert.That(GeneralLandformRules.AllProfiles.Count, Is.EqualTo(24));

            for (int i = 0; i < EnvironmentCompatibilityRules.CanonicalLandformIds.Count; i++)
            {
                string id = EnvironmentCompatibilityRules.CanonicalLandformIds[i];
                Assert.That(GeneralLandformRules.TryGetProfile(id, out LandformRuleProfile profile), Is.True, $"Missing profile for '{id}'.");
                Assert.That(profile.LandformId, Is.EqualTo(id));
                Assert.That(profile.NavigationCue, Is.Not.Empty);
            }
        }

        [Test]
        public void Basalt_terrace_enforces_zero_self_ash_and_crevice_only_flora()
        {
            var basaltNoSource = new EnvironmentSiteContext(
                landformId: "basalt_terrace",
                planetTypeId: "verdant_planet",
                atmosphere: AtmosphereState.Breathable,
                liquidWater: LiquidWaterState.SeasonalOrTrace,
                illumination: IlluminationRegime.NormalDayNight,
                activeSources: ActiveSourceFlags.None,
                historicalRelics: HistoricalRelicFlags.OldCooledLava,
                moisturePermille: 350,
                temperatureC: 16);

            ScatterFilterResult selfAsh = GeneralLandformRules.EvaluateScatterPlacement(
                basaltNoSource,
                new ScatterCandidate(ScatterCandidateKind.SelfGeneratedVolcanicAsh, SurfaceSubstrateKind.ExposedRock));
            Assert.That(selfAsh.IsAllowed, Is.False);
            Assert.That(selfAsh.ViolationCode, Is.EqualTo(GeneralLandformViolationCode.BasaltTerraceSelfAshDisallowed));

            ScatterFilterResult extAshNoSource = GeneralLandformRules.EvaluateScatterPlacement(
                basaltNoSource,
                new ScatterCandidate(ScatterCandidateKind.ExternalVolcanicAsh, SurfaceSubstrateKind.ExposedRock));
            Assert.That(extAshNoSource.IsAllowed, Is.False);
            Assert.That(extAshNoSource.ViolationCode, Is.EqualTo(GeneralLandformViolationCode.BasaltTerraceSelfAshDisallowed));

            var basaltWithSource = new EnvironmentSiteContext(
                landformId: "basalt_terrace",
                planetTypeId: "verdant_planet",
                atmosphere: AtmosphereState.Breathable,
                liquidWater: LiquidWaterState.SeasonalOrTrace,
                illumination: IlluminationRegime.NormalDayNight,
                activeSources: ActiveSourceFlags.NearbyVolcanicAshSource,
                historicalRelics: HistoricalRelicFlags.OldCooledLava,
                moisturePermille: 350,
                temperatureC: 16);

            Assert.That(GeneralLandformRules.EvaluateScatterPlacement(
                basaltWithSource,
                new ScatterCandidate(ScatterCandidateKind.ExternalVolcanicAsh, SurfaceSubstrateKind.ExposedRock)).IsAllowed, Is.True);

            ScatterFilterResult nonCreviceFlora = GeneralLandformRules.EvaluateScatterPlacement(
                basaltNoSource,
                new ScatterCandidate(ScatterCandidateKind.UnderstoryFlora, SurfaceSubstrateKind.ExposedRock));
            Assert.That(nonCreviceFlora.IsAllowed, Is.False);
            Assert.That(nonCreviceFlora.ViolationCode, Is.EqualTo(GeneralLandformViolationCode.BasaltTerraceFloraRequiresCrevice));

            Assert.That(GeneralLandformRules.EvaluateScatterPlacement(
                basaltNoSource,
                new ScatterCandidate(ScatterCandidateKind.UnderstoryFlora, SurfaceSubstrateKind.RockCrevice)).IsAllowed, Is.True);
        }

        [Test]
        public void Glacier_and_ice_field_surfaces_remain_strictly_vegetation_free()
        {
            var glacier = new EnvironmentSiteContext(
                landformId: "glacier",
                planetTypeId: "ice_planet",
                atmosphere: AtmosphereState.Breathable,
                liquidWater: LiquidWaterState.Frozen,
                illumination: IlluminationRegime.SeasonalPolar,
                activeSources: ActiveSourceFlags.ActiveIceMotion,
                historicalRelics: HistoricalRelicFlags.None,
                moisturePermille: 400,
                temperatureC: -12);

            ScatterFilterResult glacierFlora = GeneralLandformRules.EvaluateScatterPlacement(
                glacier,
                new ScatterCandidate(ScatterCandidateKind.UnderstoryFlora, SurfaceSubstrateKind.GlacierIce));
            Assert.That(glacierFlora.IsAllowed, Is.False);
            Assert.That(glacierFlora.ViolationCode, Is.EqualTo(GeneralLandformViolationCode.IceSurfaceVegetationDisallowed));

            Assert.That(GeneralLandformRules.EvaluateScatterPlacement(
                glacier,
                new ScatterCandidate(ScatterCandidateKind.UnderstoryFlora, SurfaceSubstrateKind.MoraineGravel)).IsAllowed, Is.True);

            var iceField = new EnvironmentSiteContext(
                landformId: "ice_field",
                planetTypeId: "ice_planet",
                atmosphere: AtmosphereState.Breathable,
                liquidWater: LiquidWaterState.Frozen,
                illumination: IlluminationRegime.SeasonalPolar,
                activeSources: ActiveSourceFlags.None,
                historicalRelics: HistoricalRelicFlags.FrozenRelic,
                moisturePermille: 300,
                temperatureC: -20);

            ScatterFilterResult iceFieldTree = GeneralLandformRules.EvaluateScatterPlacement(
                iceField,
                new ScatterCandidate(ScatterCandidateKind.CanopyTree, SurfaceSubstrateKind.GlacierIce, isNearInteriorIceDomeCenter: true));
            Assert.That(iceFieldTree.IsAllowed, Is.False);
            Assert.That(iceFieldTree.ViolationCode, Is.EqualTo(GeneralLandformViolationCode.IceSurfaceVegetationDisallowed));

            Assert.That(GeneralLandformRules.EvaluateScatterPlacement(
                iceField,
                new ScatterCandidate(ScatterCandidateKind.PioneerFlora, SurfaceSubstrateKind.ExposedRock)).IsAllowed, Is.True);
        }

        [Test]
        public void Cavern_outer_and_surface_landforms_stay_separated_from_dungeon_entrances()
        {
            EntranceSeparationResult caveMouthTrigger = GeneralLandformRules.EvaluateEntranceSeparation(
                "cavern_outer",
                requestsDungeonTrigger: true,
                appliesGlobalDungeonWalls: false,
                isOrdinarySurfaceCaveMouth: true);
            Assert.That(caveMouthTrigger.IsValid, Is.False);
            Assert.That(caveMouthTrigger.ViolationCode, Is.EqualTo(GeneralLandformViolationCode.SurfaceLandformDungeonSeparationViolation));

            EntranceSeparationResult volcanoWalls = GeneralLandformRules.EvaluateEntranceSeparation(
                "volcano_foothills",
                requestsDungeonTrigger: false,
                appliesGlobalDungeonWalls: true);
            Assert.That(volcanoWalls.IsValid, Is.False);
            Assert.That(volcanoWalls.ViolationCode, Is.EqualTo(GeneralLandformViolationCode.SurfaceLandformDungeonSeparationViolation));

            Assert.That(GeneralLandformRules.EvaluateEntranceSeparation(
                "cavern_outer",
                requestsDungeonTrigger: false,
                appliesGlobalDungeonWalls: false,
                isOrdinarySurfaceCaveMouth: true).IsValid, Is.True);

            Assert.That(GeneralLandformRules.EvaluateEntranceSeparation(
                "cave",
                requestsDungeonTrigger: true,
                appliesGlobalDungeonWalls: true).IsValid, Is.False);
        }

        [Test]
        public void Coastal_conditions_enforce_salt_crust_sea_ice_geothermal_and_mangrove_rules()
        {
            var eternalDayDry = new EnvironmentSiteContext(
                landformId: "eternal_day",
                planetTypeId: "twilight_planet",
                atmosphere: AtmosphereState.Breathable,
                liquidWater: LiquidWaterState.PersistentLiquid,
                illumination: IlluminationRegime.ConstantEternalDay,
                activeSources: ActiveSourceFlags.OrbitMatchesConstantLight,
                historicalRelics: HistoricalRelicFlags.None,
                moisturePermille: 200,
                temperatureC: 36);

            CoastalConditionState dayState = GeneralLandformRules.EvaluateCoastalConditions(eternalDayDry, evaporationPermille: 800, waterSupplyPermille: 300);
            Assert.That(dayState.HasSaltCrust, Is.True);
            Assert.That(dayState.HasBrinePools, Is.True);

            ScatterFilterResult saltFlora = GeneralLandformRules.EvaluateScatterPlacement(
                eternalDayDry,
                new ScatterCandidate(ScatterCandidateKind.UnderstoryFlora, SurfaceSubstrateKind.SaltCrust));
            Assert.That(saltFlora.IsAllowed, Is.False);
            Assert.That(saltFlora.ViolationCode, Is.EqualTo(GeneralLandformViolationCode.SaltCrustBlocksVegetation));

            Assert.That(GeneralLandformRules.EvaluateScatterPlacement(
                eternalDayDry,
                new ScatterCandidate(ScatterCandidateKind.UnderstoryFlora, SurfaceSubstrateKind.FreshwaterEdge)).IsAllowed, Is.True);

            var eternalNightGeo = new EnvironmentSiteContext(
                landformId: "eternal_night",
                planetTypeId: "twilight_planet",
                atmosphere: AtmosphereState.Breathable,
                liquidWater: LiquidWaterState.PersistentLiquid,
                illumination: IlluminationRegime.ConstantEternalNight,
                activeSources: ActiveSourceFlags.GeothermalHeat | ActiveSourceFlags.ChemosyntheticProducers | ActiveSourceFlags.OrbitMatchesConstantLight,
                historicalRelics: HistoricalRelicFlags.None,
                moisturePermille: 550,
                temperatureC: -8);

            CoastalConditionState nightState = GeneralLandformRules.EvaluateCoastalConditions(eternalNightGeo, evaporationPermille: 100, waterSupplyPermille: 500);
            Assert.That(nightState.HasSeaIce, Is.True);
            Assert.That(nightState.HasGeothermalOpenWater, Is.True);
            Assert.That(nightState.AllowsChemosyntheticEcology, Is.True);

            var archipelagoWarm = new EnvironmentSiteContext(
                landformId: "archipelago",
                planetTypeId: "ocean_planet",
                atmosphere: AtmosphereState.Breathable,
                liquidWater: LiquidWaterState.PersistentLiquid,
                illumination: IlluminationRegime.NormalDayNight,
                activeSources: ActiveSourceFlags.MoistureSupply,
                historicalRelics: HistoricalRelicFlags.None,
                moisturePermille: 750,
                temperatureC: 27);

            CoastalConditionState archState = GeneralLandformRules.EvaluateCoastalConditions(archipelagoWarm, evaporationPermille: 300, waterSupplyPermille: 600);
            Assert.That(archState.AllowsSaltSpray, Is.True);
            Assert.That(archState.AllowsWarmMangrove, Is.True);

            var archipelagoCold = new EnvironmentSiteContext(
                landformId: "archipelago",
                planetTypeId: "ice_planet",
                atmosphere: AtmosphereState.Breathable,
                liquidWater: LiquidWaterState.PersistentLiquid,
                illumination: IlluminationRegime.NormalDayNight,
                activeSources: ActiveSourceFlags.MoistureSupply,
                historicalRelics: HistoricalRelicFlags.None,
                moisturePermille: 600,
                temperatureC: 4);

            Assert.That(GeneralLandformRules.EvaluateScatterPlacement(
                archipelagoCold,
                new ScatterCandidate(ScatterCandidateKind.Mangrove, SurfaceSubstrateKind.IntertidalZone)).IsAllowed, Is.False);
        }

        [Test]
        public void Main_route_bfs_distinguishes_intact_detour_and_blocked_graphs()
        {
            var edges = new List<RouteEdge>
            {
                new RouteEdge(0, 1, isMainRoute: true),
                new RouteEdge(1, 2, isMainRoute: true),
                new RouteEdge(2, 3, isMainRoute: true),
                // Detour around node 1
                new RouteEdge(0, 4, isMainRoute: false),
                new RouteEdge(4, 2, isMainRoute: false),
            };

            RouteReachabilityResult intact = GeneralLandformRules.EvaluateMainRouteReachability(5, edges, 0, 3);
            Assert.That(intact.IsPassable, Is.True);
            Assert.That(intact.IsMainRouteIntact, Is.True);
            Assert.That(intact.HasDetour, Is.False);
            Assert.That(intact.ShortestPathLength, Is.EqualTo(3));

            // Flood/landslide blocks main-route node 1, detour via 4 remains open.
            RouteReachabilityResult detour = GeneralLandformRules.EvaluateMainRouteReachability(
                5, edges, 0, 3, blockedNodes: new[] { 1 });
            Assert.That(detour.IsPassable, Is.True);
            Assert.That(detour.IsMainRouteIntact, Is.False);
            Assert.That(detour.HasDetour, Is.True);
            Assert.That(detour.ShortestPathLength, Is.EqualTo(3));

            // Blocking both node 1 and node 4 severs all reachability.
            RouteReachabilityResult severed = GeneralLandformRules.EvaluateMainRouteReachability(
                5, edges, 0, 3, blockedNodes: new[] { 1, 4 });
            Assert.That(severed.IsPassable, Is.False);
            Assert.That(severed.ViolationCode, Is.EqualTo(GeneralLandformViolationCode.MainRouteBlocked));
            Assert.That(severed.ShortestPathLength, Is.EqualTo(-1));
        }

        [Test]
        public void Desert_quicksand_and_overlap_review_thresholds_match_spec()
        {
            var dryDesert = new EnvironmentSiteContext(
                landformId: "desert",
                planetTypeId: "solar_planet",
                atmosphere: AtmosphereState.Breathable,
                liquidWater: LiquidWaterState.None,
                illumination: IlluminationRegime.NormalDayNight,
                activeSources: ActiveSourceFlags.None,
                historicalRelics: HistoricalRelicFlags.AncientRiverbed,
                moisturePermille: 150,
                temperatureC: 38);

            Assert.That(GeneralLandformRules.EvaluateScatterPlacement(
                dryDesert,
                new ScatterCandidate(ScatterCandidateKind.QuicksandHazard, SurfaceSubstrateKind.Sand)).IsAllowed, Is.False);

            var weightsA = new Dictionary<string, int> { { "pine", 50 }, { "rock", 50 } };
            var weightsB = new Dictionary<string, int> { { "pine", 70 }, { "rock", 30 } };
            int overlap = GeneralLandformRules.ComputeNormalizedOverlapPermille(weightsA, weightsB);
            Assert.That(overlap, Is.EqualTo(800));
            Assert.That(GeneralLandformRules.RequiresManualOverlapReview(800, 700), Is.True);
            Assert.That(GeneralLandformRules.RequiresManualOverlapReview(800, 650), Is.False);
        }
    }
}
