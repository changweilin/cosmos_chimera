using System;
using System.Collections.Generic;
using System.IO;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using Cosmimera.Planet;
using NUnit.Framework;
using Unity.Mathematics;

namespace Cosmimera.WorldGen.Tests
{
    /// <summary>EditMode acceptance suite covering general surface landforms P3-43 through P3-49.</summary>
    public sealed class GeneralLandformIdentityTests
    {
        private const float RadiusM = 640f;

        [Test]
        public void P3_43_Volcano_basalt_and_rift_routes_and_ash_gating()
        {
            TemplateSource volcano = LandformSynth.Generate("volcano", 11UL, 0);
            Assert.That(LandformTraversalRules.HasCooledRidgeBypass(volcano), Is.True,
                "volcano_foothills must preserve a cooled ridge route around the hot center");

            TemplateSource basalt = LandformSynth.Generate("basalt_terrace", 17UL, 0);
            Assert.That(LandformTraversalRules.HasBasaltStepAscentRoute(basalt, RadiusM), Is.True,
                "basalt_terrace must connect adjacent column steps to terrace top");

            TemplateSource rift = LandformSynth.Generate("rift_valley", 23UL, 0);
            Assert.That(LandformTraversalRules.HasRiftValleyFloorAndCrossingRoute(rift), Is.True,
                "rift_valley must provide both longitudinal floor travel and transverse dry crossing");

            // Isolated basalt_terrace on a verdant planet produces zero volcanic ash.
            var planet = new PlanetConfig(RadiusM, float3.zero);
            var isolatedSources = new[] { LandformSynth.Generate("basalt_terrace", 101UL, 0) };
            var isolatedPlacements = new[] { new TemplatePlacement(0, new float3(1f, 0f, 0f), 0f, 0.35f) };
            using (PlanetTemplates isolated = PlanetTemplates.Create(planet, isolatedSources, isolatedPlacements))
            {
                Assert.That(TemplatePlanner.HasNearbyVolcanicAshSource(isolated, new float3(1f, 0f, 0f), RadiusM), Is.False);
                Assert.That(WeatherTables.ExoticBias(WeatherKind.VolcanicAsh, "verdant_planet", "basalt_terrace", nearbyAshSource: false), Is.Zero);
                Assert.That(WeatherTables.ExoticBias(WeatherKind.VolcanicAsh, "lava_planet", "basalt_terrace", nearbyAshSource: false), Is.GreaterThan(0));
            }

            // Adjacent volcano enables external ash on basalt_terrace.
            var pairSources = new[]
            {
                LandformSynth.Generate("basalt_terrace", 101UL, 0),
                LandformSynth.Generate("volcano", 102UL, 1),
            };
            var pairPlacements = new[]
            {
                new TemplatePlacement(0, new float3(1f, 0f, 0f), 0f, 0.35f),
                new TemplatePlacement(1, math.normalize(new float3(0.85f, 0f, 0.52f)), 0f, 0.35f),
            };
            using (PlanetTemplates paired = PlanetTemplates.Create(planet, pairSources, pairPlacements))
            {
                bool nearby = TemplatePlanner.HasNearbyVolcanicAshSource(paired, new float3(1f, 0f, 0f), RadiusM);
                Assert.That(nearby, Is.True);
                Assert.That(WeatherTables.ExoticBias(WeatherKind.VolcanicAsh, "verdant_planet", "basalt_terrace", nearbyAshSource: nearby), Is.GreaterThan(0));
            }

            Assert.Throws<ContractException>(() => LandformTraversalRules.HasCooledRidgeBypass(null));
            Assert.Throws<ContractException>(() => LandformTraversalRules.HasBasaltStepAscentRoute(basalt, 0f));
        }

        [Test]
        public void P3_44_Ice_and_deglaciated_landforms_preserve_routes_and_vegetation_free_ice()
        {
            foreach (ulong seed in new[] { 3UL, 19UL, 42UL })
            {
                Assert.That(LandformTraversalRules.VerifyIceDomeContinuity(LandformSynth.Generate("ice_field", seed, 0)), Is.True);
                Assert.That(LandformTraversalRules.VerifyGlacierMoraineBypass(LandformSynth.Generate("glacier", seed, 0)), Is.True);
                Assert.That(LandformTraversalRules.VerifyTundraDryMounds(LandformSynth.Generate("tundra", seed, 0)), Is.True);
                Assert.That(LandformTraversalRules.VerifyCirqueOutletSaddle(LandformSynth.Generate("cirque", seed, 0)), Is.True);
                Assert.That(LandformTraversalRules.VerifyMoraineDrumlinGravelBands(LandformSynth.Generate("moraine", seed, 0)), Is.True);
            }

            // Tundra dry frost mounds stay full speed while thawed hollows slow movement.
            Assert.That(LandformTraversalRules.EvaluateTundraFooting(2.5f, 0.5f, 0.7f, Season.Spring, out float drySpeed), Is.EqualTo(TundraFootingKind.DryFrostMound));
            Assert.That(drySpeed, Is.EqualTo(1.0f));
            Assert.That(LandformTraversalRules.EvaluateTundraFooting(0.6f, 0.5f, 0.1f, Season.Summer, out float mudSpeed), Is.EqualTo(TundraFootingKind.ThawedMudHollow));
            Assert.That(mudSpeed, Is.LessThan(0.9f));

            // Live ScatterPlanner with SubstrateAt must place ZERO vegetation on GlacierIce.
            var planet = new PlanetConfig(RadiusM, float3.zero);
            var sources = new[]
            {
                LandformSynth.Generate("glacier", 7UL, 0),
                LandformSynth.Generate("ice_field", 8UL, 1),
            };
            var placements = new[]
            {
                new TemplatePlacement(0, new float3(1f, 0f, 0f), 0f, 0.35f),
                new TemplatePlacement(1, new float3(-1f, 0f, 0f), 0f, 0.35f),
            };
            using PlanetTemplates templates = PlanetTemplates.Create(planet, sources, placements);
            PlanetHeight height = PlanetHeight.ForPlanet(planet, 7UL);
            Func<float3, float> ground = d => templates.Sample(height, d);
            var substrate = TemplatePlanner.SubstrateAt(templates, 7UL, "ice_crystal_planet", RadiusM, ground);
            var planner = new ScatterPlanner(planet, 7UL, "ice_crystal_planet", ground,
                d => templates.View.IsSea(d), null,
                TemplatePlanner.ScatterDensity(templates, 0.35f),
                TemplatePlanner.ScatterBiome(templates, "ice_crystal_planet"),
                (d, r) => Geology.Native,
                substrate,
                d => TemplatePlanner.IsNearIceDomeCenter(templates, d));

            var items = new List<ScatterItem>();
            foreach (float3 center in new[] { new float3(1f, 0f, 0f), new float3(-1f, 0f, 0f) })
            {
                items.Clear();
                planner.Query(center, 80f, items);
                foreach (ScatterItem it in items)
                {
                    if (substrate(it.Direction) != SurfaceSubstrateKind.GlacierIce) continue;
                    ScatterKind k = planner.Kinds[it.KindIndex];
                    Assert.That(
                        k.Shape == ScatterShape.Rock || k.Shape == ScatterShape.Spire ||
                        k.Shape == ScatterShape.Crystal || k.Shape == ScatterShape.OreVein,
                        Is.True,
                        $"vegetation '{k.Id}' must never grow on GlacierIce");
                }
            }
        }

        [Test]
        public void P3_45_Cavern_outer_and_karst_place_non_dungeon_shelves_mouths_and_return_ramps()
        {
            var planet = new PlanetConfig(RadiusM, float3.zero);
            var sources = new[]
            {
                LandformSynth.Generate("cave", 31UL, 0),
                LandformSynth.Generate("karst", 32UL, 1),
            };
            var placements = new[]
            {
                new TemplatePlacement(0, new float3(1f, 0f, 0f), 0f, 0.35f),
                new TemplatePlacement(1, new float3(0f, 0f, 1f), 0f, 0.35f),
            };
            using PlanetTemplates templates = PlanetTemplates.Create(planet, sources, placements);
            PlanetHeight height = PlanetHeight.ForPlanet(planet, 31UL);
            Func<float3, float> ground = d => templates.Sample(height, d);

            SurfaceFeatureLayout layoutA = SurfaceFeaturePlanner.Plan(planet, 31UL, "verdant_planet", templates, ground);
            SurfaceFeatureLayout layoutB = SurfaceFeaturePlanner.Plan(planet, 31UL, "verdant_planet", templates, ground);
            Assert.That(layoutA.Hash, Is.EqualTo(layoutB.Hash), "SurfaceFeaturePlanner must be deterministic");

            int shelves = 0, mouths = 0, ramps = 0;
            foreach (SurfaceFeature f in layoutA.Features)
            {
                Assert.That(f.TriggersDungeon, Is.False, "general surface features must never trigger a dungeon");
                if (f.Kind == SurfaceFeatureKind.RockShelf)
                {
                    shelves++;
                    Assert.That(f.Solid, Is.True);
                    Assert.That(f.HeightM, Is.GreaterThanOrEqualTo(3.0f), "shelf must clear player height");
                }
                else if (f.Kind == SurfaceFeatureKind.OrdinaryCaveMouth)
                {
                    mouths++;
                    Assert.That(f.LandformId, Is.EqualTo("cavern_outer"));
                }
                else if (f.Kind == SurfaceFeatureKind.KarstReturnRamp)
                {
                    ramps++;
                    Assert.That(f.Solid, Is.True);
                    float slopeDeg = math.degrees(math.atan2(f.HeightM, f.LengthM));
                    Assert.That(slopeDeg, Is.LessThanOrEqualTo(31f), "return ramp must remain walkable");
                }
            }

            Assert.That(shelves, Is.GreaterThanOrEqualTo(1));
            Assert.That(mouths, Is.GreaterThanOrEqualTo(1));
            Assert.That(ramps, Is.GreaterThanOrEqualTo(1));
        }

        [Test]
        public void P3_46_Bare_terrain_metrics_distinguish_grassland_granite_mountain_plateau_and_slate()
        {
            LandformShapeMetrics grassland = LandformTraversalRules.MeasureStampShape(LandformSynth.Generate("grassland", 21UL, 0), RadiusM);
            LandformShapeMetrics granite = LandformTraversalRules.MeasureStampShape(LandformSynth.Generate("granite_domes", 21UL, 0), RadiusM);
            LandformShapeMetrics mountain = LandformTraversalRules.MeasureStampShape(LandformSynth.Generate("mountain", 21UL, 0), RadiusM);
            LandformShapeMetrics plateau = LandformTraversalRules.MeasureStampShape(LandformSynth.Generate("plateau", 21UL, 0), RadiusM);
            LandformShapeMetrics slate = LandformTraversalRules.MeasureStampShape(LandformSynth.Generate("slate_cliffs", 21UL, 0), RadiusM);

            Assert.That(grassland.MedianSlope, Is.LessThan(mountain.MedianSlope), "grassland must be gentler than mountain");
            Assert.That(grassland.P90Slope, Is.LessThan(plateau.P90Slope), "grassland must lack plateau cliffs");
            Assert.That(plateau.FlatSummitFraction, Is.GreaterThan(mountain.FlatSummitFraction), "plateau must have flatter upper summit than mountain");
            Assert.That(mountain.RidgeSharpness, Is.GreaterThan(grassland.RidgeSharpness), "mountain ridges must be sharper than grassland");
            Assert.That(slate.DipVsScarpAsymmetry, Is.GreaterThan(1.1f), "slate_cliffs cuesta must exhibit dip-vs-scarp asymmetry");
            Assert.That(granite.DomeConvexityFraction, Is.GreaterThan(0f), "granite_domes must contain convex bare domes");
        }

        [Test]
        public void P3_47_Coastal_profiles_conditional_salt_ice_polynya_and_twilight_clocks()
        {
            CoastalProfileMetrics arch = LandformTraversalRules.MeasureCoastalProfile(LandformSynth.Generate("archipelago", 55UL, 0), RadiusM);
            CoastalProfileMetrics fjord = LandformTraversalRules.MeasureCoastalProfile(LandformSynth.Generate("fjord", 55UL, 0), RadiusM);

            Assert.That(arch.ShallowShoalFraction, Is.GreaterThan(fjord.ShallowShoalFraction),
                "archipelago must have more shallow wading shoals than fjord");
            Assert.That(fjord.SteepBankFraction, Is.GreaterThan(arch.SteepBankFraction),
                "fjord must have steeper banks than archipelago");

            // Conditional eternal_day salt crust: dry radiant/lava vs wet ocean.
            var planet = new PlanetConfig(RadiusM, float3.zero);
            var daySources = new[] { LandformSynth.Generate("eternal_day", 12UL, 0) };
            var dayPlacements = new[] { new TemplatePlacement(0, new float3(0f, 1f, 0f), 0f, 0.4f) };
            using (PlanetTemplates dayTpl = PlanetTemplates.Create(planet, daySources, dayPlacements))
            {
                PlanetHeight h = PlanetHeight.ForPlanet(planet, 12UL);
                SurfaceFeatureLayout dryDay = SurfaceFeaturePlanner.Plan(planet, 12UL, "radiant_planet", dayTpl, d => dayTpl.Sample(h, d));
                SurfaceFeatureLayout wetDay = SurfaceFeaturePlanner.Plan(planet, 12UL, "ocean_planet", dayTpl, d => dayTpl.Sample(h, d));

                Assert.That(CountKind(dryDay, SurfaceFeatureKind.SaltCrustRidge) + CountKind(dryDay, SurfaceFeatureKind.BrinePool),
                    Is.GreaterThan(0), "evaporative eternal_day must form salt ridges/brine pools");
                Assert.That(CountKind(wetDay, SurfaceFeatureKind.SaltCrustRidge) + CountKind(wetDay, SurfaceFeatureKind.BrinePool),
                    Is.Zero, "wet ocean eternal_day must not spawn evaporative salt crust");
            }

            // Conditional eternal_night sea ice & geothermal polynya.
            var nightSources = new[] { LandformSynth.Generate("eternal_night", 13UL, 0) };
            var nightPlacements = new[] { new TemplatePlacement(0, new float3(0f, -1f, 0f), 0f, 0.4f) };
            using (PlanetTemplates nightTpl = PlanetTemplates.Create(planet, nightSources, nightPlacements))
            {
                PlanetHeight h = PlanetHeight.ForPlanet(planet, 13UL);
                SurfaceFeatureLayout coldNight = SurfaceFeaturePlanner.Plan(planet, 13UL, "ice_crystal_planet", nightTpl, d => nightTpl.Sample(h, d), forceEternalNightGeothermal: true);
                Assert.That(CountKind(coldNight, SurfaceFeatureKind.SeaIceFloe), Is.GreaterThan(0), "freezing eternal_night forms sea ice");
                Assert.That(CountKind(coldNight, SurfaceFeatureKind.GeothermalPolynya), Is.EqualTo(1), "geothermal heat keeps an open-water polynya");
            }

            // Above-freezing equatorial eternal_night stamp on radiant_planet produces zero sea ice.
            var warmNightPlacements = new[] { new TemplatePlacement(0, new float3(1f, 0f, 0f), 0f, 0.4f) };
            using (PlanetTemplates warmNightTpl = PlanetTemplates.Create(planet, nightSources, warmNightPlacements))
            {
                PlanetHeight h = PlanetHeight.ForPlanet(planet, 13UL);
                SurfaceFeatureLayout warmNight = SurfaceFeaturePlanner.Plan(planet, 13UL, "radiant_planet", warmNightTpl, d => warmNightTpl.Sample(h, d));
                Assert.That(CountKind(warmNight, SurfaceFeatureKind.SeaIceFloe), Is.Zero, "above-freezing eternal_night must have zero sea ice");
            }

            // Solar clock: only twilight_planet locks eternal_day / eternal_night phase.
            var eq = new float3(1f, 0f, 0f);
            Assert.That(SolarClock.PhaseAt(eq, 300_000, "eternal_day", "twilight_planet"), Is.EqualTo(DayPhase.Day));
            Assert.That(SolarClock.PhaseAt(eq, 0, "eternal_night", "twilight_planet"), Is.EqualTo(DayPhase.Night));
            Assert.That(SolarClock.PhaseAt(eq, 300_000, "eternal_day", "verdant_planet"),
                Is.EqualTo(SolarClock.SunPhaseAt(eq, 300_000)),
                "rotating worlds must follow actual solar clock on eternal_day stamps");
        }

        [Test]
        public void P3_48_Hydro_forest_swamp_desert_canyon_dynamic_rules_never_seal_main_route()
        {
            RiverFordState dryFord = LandformTraversalRules.EvaluateRiverFordState(0, 0.5f, 0.2f, 0f, onMainRoute: false);
            RiverFordState stormFord = LandformTraversalRules.EvaluateRiverFordState(900, 0.5f, 0.2f, 0f, onMainRoute: false);
            RiverFordState mainFord = LandformTraversalRules.EvaluateRiverFordState(900, 0.5f, 0.2f, 0f, onMainRoute: true);
            Assert.That(stormFord.TotalDepthM, Is.GreaterThan(dryFord.TotalDepthM));
            Assert.That(stormFord.NeedsAlternateFord, Is.True);
            Assert.That(mainFord.MainRouteBlocked, Is.False);

            Assert.That(LandformTraversalRules.EvaluateForestCover(0.10f, false, false).InCanopyClearing, Is.True);
            Assert.That(LandformTraversalRules.EvaluateForestCover(0.80f, true, false).HasStealthCover, Is.True);

            Assert.That(LandformTraversalRules.EvaluateSwampSurface(0.2f, 0f, 0.8f, false, out float peatSpd), Is.EqualTo(SwampFootingKind.SolidPeatIsland));
            Assert.That(LandformTraversalRules.EvaluateSwampSurface(0.1f, 0f, 0.1f, false, out float mudSpd), Is.EqualTo(SwampFootingKind.DeepMud));
            Assert.That(peatSpd, Is.GreaterThan(mudSpd));

            DesertFootingState windward = LandformTraversalRules.EvaluateDesertSurface(12f, false, 150, LiquidWaterState.None);
            DesertFootingState slipFace = LandformTraversalRules.EvaluateDesertSurface(26f, true, 150, LiquidWaterState.None);
            DesertFootingState quicksand = LandformTraversalRules.EvaluateDesertSurface(5f, false, 880, LiquidWaterState.PersistentLiquid);
            Assert.That(windward.IsQuicksand, Is.False);
            Assert.That(slipFace.IsLeewardSlipFace, Is.True);
            Assert.That(slipFace.IsQuicksand, Is.False, "dry steep sand never becomes quicksand without saturation");
            Assert.That(slipFace.MoveSpeedScale, Is.LessThan(windward.MoveSpeedScale));
            Assert.That(quicksand.IsQuicksand, Is.True);

            CanyonFloodState warn = LandformTraversalRules.EvaluateCanyonFlood(450, 0.5f, onMainRoute: false);
            CanyonFloodState floorFlood = LandformTraversalRules.EvaluateCanyonFlood(850, 0.5f, onMainRoute: false);
            CanyonFloodState terrace = LandformTraversalRules.EvaluateCanyonFlood(850, 3.0f, onMainRoute: false);
            Assert.That(warn.Stage, Is.EqualTo(CanyonFloodStage.Warning));
            Assert.That(floorFlood.FloodActiveHere, Is.True);
            Assert.That(terrace.IsOnSafeTerrace, Is.True);
            Assert.That(terrace.FloodActiveHere, Is.False);

            // BFS verifies rising floor flood redirects to upper terrace detour without severing goal.
            var edges = new[]
            {
                new RouteEdge(0, 1, isMainRoute: true), // low floor ford
                new RouteEdge(1, 2, isMainRoute: true),
                new RouteEdge(0, 3, isMainRoute: false), // high terrace bypass
                new RouteEdge(3, 2, isMainRoute: false),
            };
            RouteReachabilityResult detour = GeneralLandformRules.EvaluateMainRouteReachability(4, edges, 0, 2, blockedNodes: new[] { 1 });
            Assert.That(detour.IsPassable, Is.True);
            Assert.That(detour.HasDetour, Is.True);
        }

        [Test]
        public void P3_49_Generates_276_pair_overlap_report_and_realized_habitat_census()
        {
            var planet = new PlanetConfig(LobbyPlanet.RadiusM, float3.zero);
            using PlanetTemplates templates = LobbyPlanetPlanner.BuildTemplates(planet, LobbyPlanet.Seed);
            PlanetHeight height = PlanetHeight.ForPlanet(planet, LobbyPlanet.Seed);
            Func<float3, float> ground = d => templates.Sample(height, d);
            Geology[] geologies = TemplatePlanner.Geologies(templates, LobbyPlanet.Seed, "verdant_planet", out Geology baseGeo);
            SurfaceFeatureLayout sf = SurfaceFeaturePlanner.Plan(planet, LobbyPlanet.Seed, "verdant_planet", templates, ground);

            var scatter = new ScatterPlanner(planet, LobbyPlanet.Seed, "verdant_planet", ground,
                d => templates.View.IsSea(d), null,
                TemplatePlanner.ScatterDensity(templates, 0.35f),
                TemplatePlanner.ScatterBiome(templates, "verdant_planet"),
                TemplatePlanner.ScatterGeologyAt(templates, geologies, baseGeo),
                TemplatePlanner.SubstrateAt(templates, LobbyPlanet.Seed, "verdant_planet", LobbyPlanet.RadiusM, ground, null, sf),
                d => TemplatePlanner.IsNearIceDomeCenter(templates, d));

            var census = new List<LandformRealizedCensus>(templates.StampIds.Count);
            var queryBuf = new List<ScatterItem>();
            for (int i = 0; i < templates.StampIds.Count; i++)
            {
                string rawKind = LandformSynth.KindOf(templates.StampIds[i]);
                string canonical = rawKind == "volcano" ? "volcano_foothills" : rawKind == "cave" ? "cavern_outer" : rawKind;
                TemplateStamp stamp = templates.View.Stamp(i);

                queryBuf.Clear();
                scatter.Query(stamp.Center, 75f, queryBuf);
                var counts = new Dictionary<string, int>(StringComparer.Ordinal);
                foreach (ScatterItem it in queryBuf)
                {
                    string sp = scatter.Kinds[it.KindIndex].Id;
                    counts[sp] = counts.TryGetValue(sp, out int prev) ? prev + 1 : 1;
                }

                census.Add(new LandformRealizedCensus(canonical, queryBuf.Count, counts));

                // Verify smooth height continuity across border seam (no infinite/NaN jump).
                float3 borderInside = math.normalize(stamp.Center + stamp.Right * (stamp.TanHalf * 0.90f));
                float3 borderOutside = math.normalize(stamp.Center + stamp.Right * (stamp.TanHalf * 1.05f));
                float hi = ground(borderInside);
                float ho = ground(borderOutside);
                Assert.That(math.isfinite(hi) && math.isfinite(ho), Is.True, canonical);
            }

            LandformOverlapReport report = LandformOverlapAudit.BuildFull276PairReport(census);
            Assert.That(report.Pairs.Count, Is.EqualTo(276));
            Assert.That(report.DualLayerFlaggedCount, Is.EqualTo(5), "exact 5 canonical dual-layer >65% pairs expected");

            string outDir = Path.Combine(Directory.GetCurrentDirectory(), "Logs", "landform-identity");
            Directory.CreateDirectory(outDir);
            File.WriteAllText(Path.Combine(outDir, "overlap-276.json"), report.ToJson());
            File.WriteAllText(Path.Combine(outDir, "overlap-276.md"), report.ToMarkdownSummary());
            Assert.That(File.Exists(Path.Combine(outDir, "overlap-276.json")), Is.True);
            Assert.That(File.Exists(Path.Combine(outDir, "overlap-276.md")), Is.True);
        }

        private static int CountKind(SurfaceFeatureLayout layout, SurfaceFeatureKind kind)
        {
            int count = 0;
            for (int i = 0; i < layout.Features.Count; i++)
            {
                if (layout.Features[i].Kind == kind) count++;
            }

            return count;
        }
    }
}
