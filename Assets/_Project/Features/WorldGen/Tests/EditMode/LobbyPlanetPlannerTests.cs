using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using Cosmimera.Planet;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.WorldGen.Tests
{
    public sealed class LobbyPlanetPlannerTests
    {
        private readonly List<UnityEngine.Object> _created = new List<UnityEngine.Object>();
        private PlanetConfig _lobbyConfig;
        private PlanetTypeDef _type;
        private List<CreatureDef> _pool;
        private RunPlanVocabulary _vocab;

        [SetUp]
        public void SetUp()
        {
            _lobbyConfig = new PlanetConfig(LobbyPlanet.RadiusM, float3.zero);
            _type = ScriptableObject.CreateInstance<PlanetTypeDef>();
            _created.Add(_type);
            _type.SetId(LobbyPlanet.PlanetTypeId);
            _type.Set(new List<string> { "forest", "river_valley" },
                new List<Element> { Element.Wood, Element.Water, Element.Wind });

            _pool = new List<CreatureDef>();
            string[] lines = { "wood", "fire", "water" };
            foreach (string line in lines)
            {
                for (int stage = 0; stage < 3; stage++)
                {
                    var c = ScriptableObject.CreateInstance<CreatureDef>();
                    _created.Add(c);
                    c.SetId(line + "_" + stage);
                    Element e = line == "wood" ? Element.Wood : line == "fire" ? Element.Fire : Element.Water;
                    c.Set(line, (CreatureStage)stage, CreatureSizeClass.M, AiStyle.Charge, null, null, 0,
                        new List<EvolutionMaterial>(), new int[10], new List<ElementValue> { new ElementValue(e, 15) },
                        new CreatureStats(78, 25, 25, 25, 25, 25), null, null, "{}", false);
                    _pool.Add(c);
                }
            }

            _vocab = new RunPlanVocabulary(
                new[] { "ruins", "forest", "riverbank", "highland", "coast", "crater", "ice_shelf", "canyon" },
                new[] { "affix_frenzy", "affix_pack", "affix_fog", "affix_bounty" },
                new[] { "chain_a", "chain_b", "chain_c" });
        }

        [TearDown]
        public void TearDown()
        {
            foreach (UnityEngine.Object o in _created)
            {
                UnityEngine.Object.DestroyImmediate(o);
            }

            _created.Clear();
        }

        [Test]
        public void Mother_planet_surface_exposes_compatible_quest_sites_without_losing_any_stamp()
        {
            using PlanetTemplates templates = LobbyPlanetPlanner.BuildTemplates(_lobbyConfig);
            var terrain = TemplatePlanner.SurfaceProfile(templates, "verdant_planet");
            var habitat = TemplatePlanner.HabitatAt(templates, "verdant_planet");
            var sample = TemplatePlanner.ResourcesAt(templates, LobbyPlanet.Seed, "verdant_planet", habitat);
            var seen = new HashSet<string>();
            SurfaceResources available = SurfaceResources.None;
            for (int i = 0; i < templates.StampIds.Count; i++)
            {
                float3 center = templates.View.Stamp(i).Center;
                seen.Add(terrain(center).Id);
                var resources = sample(center);
                available |= resources;
                if (habitat(center) is "glacier" or "ice_field")
                    Assert.That(resources & (SurfaceResources.Flora | SurfaceResources.LiquidWater), Is.EqualTo(SurfaceResources.None));
                if (habitat(center) == "basalt_terrace")
                    Assert.That(resources & SurfaceResources.Volcanism, Is.EqualTo(SurfaceResources.None));
            }

            Assert.That(EnvironmentCompatibilityRules.EvaluateHomePlanetCoverage(seen).IsCompatible, Is.True);
            Assert.That(available & SurfaceResources.Flora, Is.EqualTo(SurfaceResources.Flora));
            Assert.That(available & SurfaceResources.Volcanism, Is.EqualTo(SurfaceResources.Volcanism));
            Assert.Throws<ContractException>(() => TemplatePlanner.ResourcesAt(templates, LobbyPlanet.Seed, "verdant_planet", null));
        }

        [Test]
        public void BuildTemplates_includes_all_24_landforms_with_polar_kinds_at_poles_and_is_deterministic()
        {
            using PlanetTemplates a = LobbyPlanetPlanner.BuildTemplates(_lobbyConfig);
            using PlanetTemplates b = LobbyPlanetPlanner.BuildTemplates(_lobbyConfig);

            Assert.That(a.StampIds.Count, Is.EqualTo(LandformSynth.Kinds.Count));
            Assert.That(b.StampIds.Count, Is.EqualTo(a.StampIds.Count));

            var seen = new HashSet<string>(StringComparer.Ordinal);
            float minPolarAbsY = float.PositiveInfinity;
            float maxNonPolarAbsY = 0f;
            float eternalDayY = float.NegativeInfinity;
            float eternalNightY = float.PositiveInfinity;
            float maxY = float.NegativeInfinity;
            float minY = float.PositiveInfinity;
            var polarSet = new HashSet<string>(StringComparer.Ordinal)
            {
                "tundra", "glacier", "cirque", "moraine", "ice_field",
            };

            for (int i = 0; i < a.StampIds.Count; i++)
            {
                Assert.That(a.StampIds[i], Is.EqualTo(b.StampIds[i]));
                string kind = LandformSynth.KindOf(a.StampIds[i]);
                Assert.That(seen.Add(kind), Is.True, "duplicate landform kind " + kind);

                float y = a.View.Stamp(i).Center.y;
                maxY = math.max(maxY, y);
                minY = math.min(minY, y);

                if (kind == "eternal_day")
                {
                    eternalDayY = y;
                    continue;
                }

                if (kind == "eternal_night")
                {
                    eternalNightY = y;
                    continue;
                }

                float absY = math.abs(y);
                if (polarSet.Contains(kind))
                {
                    minPolarAbsY = math.min(minPolarAbsY, absY);
                }
                else
                {
                    maxNonPolarAbsY = math.max(maxNonPolarAbsY, absY);
                }
            }

            foreach (string expected in LandformSynth.Kinds)
            {
                Assert.That(seen.Contains(expected), Is.True, "missing landform kind " + expected);
            }

            Assert.That(eternalDayY, Is.EqualTo(maxY), "eternal_day must sit at the North Pole (+y)");
            Assert.That(eternalNightY, Is.EqualTo(minY), "eternal_night must sit at the South Pole (-y)");
            Assert.That(minPolarAbsY, Is.GreaterThanOrEqualTo(maxNonPolarAbsY),
                "all 5 polar landforms must sit at higher |y| than remaining non-polar landforms");
        }

        [Test]
        public void BuildLayout_places_exact_9_settlement_roster_and_connects_all_towns_by_main_roads()
        {
            using PlanetTemplates templates = LobbyPlanetPlanner.BuildTemplates(_lobbyConfig);
            TemplateView view = templates.View;
            Func<float3, bool> isLand = d => !view.IsSea(d);

            RunPlan plan = LobbyPlanetPlanner.BuildPlan(_lobbyConfig, _type, _pool, _vocab, isLand);
            RunLayout layout = LobbyPlanetPlanner.BuildLayout(_lobbyConfig, plan, isLand);
            RunLayout layout2 = LobbyPlanetPlanner.BuildLayout(_lobbyConfig, plan, isLand);

            Assert.That(SettlementPlanner.Hash(layout), Is.EqualTo(SettlementPlanner.Hash(layout2)));
            Assert.That(layout.Settlements.Count, Is.EqualTo(9));

            int tribes = 0, towns = 0, cities = 0, cityStates = 0;
            var townRegions = new HashSet<int>();
            foreach (RunSettlement s in layout.Settlements)
            {
                Assert.That(s.Domain, Is.EqualTo(SettlementDomain.Land));
                Assert.That(townRegions.Add(s.Region), Is.True, "each settlement owns a distinct region");
                switch (s.Kind)
                {
                    case SettlementKind.Tribe: tribes++; break;
                    case SettlementKind.Town: towns++; break;
                    case SettlementKind.City: cities++; break;
                    case SettlementKind.CityState: cityStates++; break;
                    default: Assert.Fail("unexpected lobby settlement kind: " + s.Kind); break;
                }
            }

            Assert.That(tribes, Is.EqualTo(3));
            Assert.That(towns, Is.EqualTo(3));
            Assert.That(cityStates, Is.EqualTo(1));
            Assert.That(cities, Is.EqualTo(2));

            // Verify exact #1..#9 progression roster order (Town, Tribe, City, Town, CityState, Town, City, Tribe, Tribe)
            // and dual-pole placement (#8 Tribe at North Pole +y, #9 Tribe at South Pole -y, #7 City next highest |y|).
            SettlementKind[] expectedRoster =
            {
                SettlementKind.Town, SettlementKind.Tribe, SettlementKind.City, SettlementKind.Town,
                SettlementKind.CityState, SettlementKind.Town, SettlementKind.City, SettlementKind.Tribe,
                SettlementKind.Tribe,
            };
            for (int i = 0; i < expectedRoster.Length; i++)
            {
                Assert.That(layout.Settlements[i].Kind, Is.EqualTo(expectedRoster[i]), $"settlement #{i + 1}");
            }

            Assert.That(layout.Settlements[7].Center.y, Is.GreaterThan(0f), "#8 Tribe must sit in North hemisphere");
            Assert.That(layout.Settlements[8].Center.y, Is.LessThan(0f), "#9 Tribe must sit in South hemisphere");
            float city7AbsY = math.abs(layout.Settlements[6].Center.y);
            float city3AbsY = math.abs(layout.Settlements[2].Center.y);
            float cityState5AbsY = math.abs(layout.Settlements[4].Center.y);
            Assert.That(city3AbsY, Is.GreaterThanOrEqualTo(city7AbsY), "#3 City must sit at higher latitude than #7 City");
            Assert.That(city3AbsY, Is.GreaterThanOrEqualTo(cityState5AbsY), "#3 City must sit at higher latitude than #5 CityState");
            Assert.That(city7AbsY, Is.LessThanOrEqualTo(0.45f), "#7 City must sit at low latitude for equatorial spaceport");

            // Verify all 8 settlements are mutually reachable along Main roads alone.
            var mainAdj = new Dictionary<int, List<int>>();
            foreach (RunRoad r in layout.Roads)
            {
                if (r.Class != RoadClass.Main)
                {
                    continue;
                }

                if (!mainAdj.TryGetValue(r.FromRegion, out List<int> fromList))
                {
                    fromList = new List<int>();
                    mainAdj[r.FromRegion] = fromList;
                }

                if (!mainAdj.TryGetValue(r.ToRegion, out List<int> toList))
                {
                    toList = new List<int>();
                    mainAdj[r.ToRegion] = toList;
                }

                fromList.Add(r.ToRegion);
                toList.Add(r.FromRegion);
            }

            var visited = new HashSet<int>();
            var queue = new Queue<int>();
            int start = layout.Settlements[0].Region;
            visited.Add(start);
            queue.Enqueue(start);
            while (queue.Count > 0)
            {
                int cur = queue.Dequeue();
                if (!mainAdj.TryGetValue(cur, out List<int> neighbors))
                {
                    continue;
                }

                foreach (int next in neighbors)
                {
                    if (visited.Add(next))
                    {
                        queue.Enqueue(next);
                    }
                }
            }

            foreach (int townRegion in townRegions)
            {
                Assert.That(visited.Contains(townRegion), Is.True,
                    $"town in region {townRegion} is not connected to the main road network");
            }
        }

        [Test]
        public void BuildLandmarks_places_all_10_advanced_terrain_dungeon_entrances_and_space_station()
        {
            using PlanetTemplates templates = LobbyPlanetPlanner.BuildTemplates(_lobbyConfig);
            TemplateView view = templates.View;
            Func<float3, bool> isLand = d => !view.IsSea(d);

            RunPlan plan = LobbyPlanetPlanner.BuildPlan(_lobbyConfig, _type, _pool, _vocab, isLand);
            RunLayout layout = LobbyPlanetPlanner.BuildLayout(_lobbyConfig, plan, isLand);
            LandmarkLayout landmarks = LobbyPlanetPlanner.BuildLandmarks(_lobbyConfig, plan, layout, isLand);
            LandmarkLayout landmarks2 = LobbyPlanetPlanner.BuildLandmarks(_lobbyConfig, plan, layout, isLand);

            Assert.That(LandmarkPlanner.Hash(landmarks), Is.EqualTo(LandmarkPlanner.Hash(landmarks2)));
            Assert.That(landmarks.Entrances.Count, Is.EqualTo(AdvancedTerrains.All.Count));
            Assert.That(landmarks.EntranceIndex, Is.EqualTo(landmarks.Entrances[0].LandmarkIndex));
            Assert.That(landmarks.EntranceTerrainId, Is.EqualTo(landmarks.Entrances[0].TerrainId));

            var terrains = new HashSet<string>(StringComparer.Ordinal);
            foreach (DungeonEntranceSite entry in landmarks.Entrances)
            {
                Assert.That(terrains.Add(entry.TerrainId), Is.True, "duplicate dungeon entrance " + entry.TerrainId);
                RunLandmark lm = landmarks.Landmarks[entry.LandmarkIndex];
                Assert.That(lm.Kind, Is.EqualTo(DungeonEntrance.KindFor(entry.TerrainId)));
            }

            foreach (AdvancedTerrainSpec spec in AdvancedTerrains.All)
            {
                Assert.That(terrains.Contains(spec.Id), Is.True, "missing fixed dungeon entrance for " + spec.Id);
            }

            // Verify each wonder is placed closer to its designated hub settlement (#3 City, #7 City, #8 North Pole, or #9 South Pole)
            // than to the other hubs.
            float3 hub3 = layout.Settlements[2].Center;
            float3 hub7 = layout.Settlements[6].Center;
            float3 hub8 = layout.Settlements[7].Center;
            float3 hub9 = layout.Settlements[8].Center;
            foreach (DungeonEntranceSite entry in landmarks.Entrances)
            {
                int expectedHub = LobbyPlanet.HubSettlementIndexForTerrain(entry.TerrainId);
                float3 lmDir = landmarks.Landmarks[entry.LandmarkIndex].Direction;
                float dot3 = math.dot(lmDir, hub3);
                float dot7 = math.dot(lmDir, hub7);
                float dot8 = math.dot(lmDir, hub8);
                float dot9 = math.dot(lmDir, hub9);
                int nearestHub = 2;
                float bestDot = dot3;
                if (dot7 > bestDot) { bestDot = dot7; nearestHub = 6; }
                if (dot8 > bestDot) { bestDot = dot8; nearestHub = 7; }
                if (dot9 > bestDot) { nearestHub = 8; }
                Assert.That(nearestHub, Is.EqualTo(expectedHub),
                    $"wonder {entry.TerrainId} should cluster around hub settlement index {expectedHub}");
            }

            bool hasStation = false;
            foreach (RunLandmark lm in landmarks.Landmarks)
            {
                if (lm.Kind == LandmarkKind.SpaceStation)
                {
                    hasStation = true;
                    break;
                }
            }

            Assert.That(hasStation, Is.True, "SpaceStation must accompany the SpaceElevator wonder");
        }

        [Test]
        public void Gatekeeper_and_terrain_hub_rules_match_main_story_schedule()
        {
            Assert.That(LobbyPlanet.GatekeeperForSettlement(0), Is.EqualTo(LobbyGatekeeper.None));
            Assert.That(LobbyPlanet.GatekeeperForSettlement(1), Is.EqualTo(LobbyGatekeeper.Friend));
            Assert.That(LobbyPlanet.GatekeeperForSettlement(2), Is.EqualTo(LobbyGatekeeper.Rival));
            Assert.That(LobbyPlanet.GatekeeperForSettlement(3), Is.EqualTo(LobbyGatekeeper.Friend));
            Assert.That(LobbyPlanet.GatekeeperForSettlement(4), Is.EqualTo(LobbyGatekeeper.Rival));
            Assert.That(LobbyPlanet.GatekeeperForSettlement(5), Is.EqualTo(LobbyGatekeeper.Friend));
            Assert.That(LobbyPlanet.GatekeeperForSettlement(6), Is.EqualTo(LobbyGatekeeper.Rival));
            Assert.That(LobbyPlanet.GatekeeperForSettlement(7), Is.EqualTo(LobbyGatekeeper.Friend));
            Assert.That(LobbyPlanet.GatekeeperForSettlement(8), Is.EqualTo(LobbyGatekeeper.Rival));

            foreach (string id in new[] { "laboratory", "rainforest", "deep_sea", "volcano", "cave" })
            {
                Assert.That(LobbyPlanet.HubSettlementIndexForTerrain(id), Is.EqualTo(2));
            }

            foreach (string id in new[] { "ice_cap", "tower", "space" })
            {
                Assert.That(LobbyPlanet.HubSettlementIndexForTerrain(id), Is.EqualTo(6));
            }

            Assert.That(LobbyPlanet.HubSettlementIndexForTerrain("temple"), Is.EqualTo(7));
            Assert.That(LobbyPlanet.HubSettlementIndexForTerrain("labyrinth"), Is.EqualTo(8));

            Assert.Throws<ContractException>(() => LobbyPlanet.GatekeeperForSettlement(-1));
            Assert.Throws<ContractException>(() => LobbyPlanet.GatekeeperForSettlement(9));
            Assert.Throws<ContractException>(() => LobbyPlanet.HubSettlementIndexForTerrain(""));
            Assert.Throws<ContractException>(() => LobbyPlanet.HubSettlementIndexForTerrain("unknown"));
        }

        [Test]
        public void MotherPlanet_and_CradleMoon_have_no_submerged_settlements_or_buildings()
        {
            // 1. Mother Planet (R = 2560 m)
            PlanetHeight lobbyHeight = PlanetHeight.ForPlanet(_lobbyConfig, LobbyPlanet.Seed);
            using PlanetTemplates lobbyTemplates = LobbyPlanetPlanner.BuildTemplates(_lobbyConfig);
            TemplateView lobbyView = lobbyTemplates.View;
            Func<float3, float> lobbyGround = d => lobbyTemplates.Sample(lobbyHeight, d);
            Func<float3, bool> lobbyDry = d => !lobbyView.IsSea(d) && lobbyView.River(d) <= 0.05f &&
                                               lobbyGround(d) >= LobbyPlanetPlanner.MinDryAltitudeM;

            RunPlan lobbyPlan = LobbyPlanetPlanner.BuildPlan(_lobbyConfig, _type, _pool, _vocab, lobbyDry);
            RunLayout lobbyLayout = LobbyPlanetPlanner.BuildLayout(_lobbyConfig, lobbyPlan, lobbyDry, lobbyGround);

            Assert.That(lobbyLayout.Settlements.Count, Is.EqualTo(LobbyPlanet.SettlementRoster.Count));
            foreach (RunSettlement s in lobbyLayout.Settlements)
            {
                Assert.That(lobbyDry(s.Center), Is.True, $"Mother settlement #{s.Index + 1} center in water");
                Assert.That(s.BuildingCount, Is.GreaterThan(0), $"Mother settlement #{s.Index + 1} lost all buildings");
            }

            foreach (RunBuilding b in lobbyLayout.Buildings)
            {
                Assert.That(LobbyPlanetPlanner.IsDryBuildingFootprint(b.Direction, b.Facing, b.WidthM, b.DepthM,
                    _lobbyConfig.Radius, lobbyDry, lobbyGround), Is.True,
                    $"Mother building {b.Kind} in settlement {b.Settlement} has submerged corner");
                Assert.That(SettlementPlanner.IsFlatFootprint(b.Direction, b.Facing, b.WidthM, b.DepthM,
                    _lobbyConfig.Radius, lobbyGround, SettlementPlanner.MaxSettlementSlope), Is.True,
                    $"Mother building {b.Kind} in settlement {b.Settlement} exceeds 8% slope");
            }

            // 2. Cradle Moon (R = 320 m, cradle_planet)
            var cradleConfig = new PlanetConfig(320f, float3.zero);
            var cradleType = ScriptableObject.CreateInstance<PlanetTypeDef>();
            _created.Add(cradleType);
            cradleType.SetId("cradle_planet");
            cradleType.Set(new List<string> { "forest", "river_valley", "plateau" },
                new List<Element> { Element.Wood, Element.Water, Element.Wind });
            const ulong cradleSeed = 20261117UL;
            PlanetHeight cradleHeight = PlanetHeight.ForPlanet(cradleConfig, cradleSeed);
            using PlanetTemplates cradleTemplates = TemplatePlanner.Build(cradleConfig, cradleSeed,
                cradleType.TerrainTags, PlanetSize.Asteroid);
            TemplateView cradleView = cradleTemplates.View;
            Func<float3, float> cradleGround = d => cradleTemplates.Sample(cradleHeight, d);
            Func<float3, bool> cradleDry = d => !cradleView.IsSea(d) && cradleView.River(d) <= 0.05f &&
                                                cradleGround(d) >= LobbyPlanetPlanner.MinDryAltitudeM;

            RunPlan cradlePlan = RunPlanner.Generate(cradleConfig, cradleSeed, cradleType, CreatureStage.Juvenile,
                _pool, _vocab, cradleDry);
            RunLayout cradleLayout = SettlementPlanner.Generate(cradleConfig, cradlePlan, cradleDry, cradleGround);

            Assert.That(cradleDry(cradlePlan.LandingDirection), Is.True, "Cradle Moon landing spot in water");
            Assert.That(cradleLayout.Settlements.Count, Is.GreaterThan(0));
            Assert.That(cradleLayout.Settlements[0].BuildingCount, Is.GreaterThan(0),
                "Cradle Moon starting town must keep dry buildings");
            foreach (RunBuilding b in cradleLayout.Buildings)
            {
                Assert.That(LobbyPlanetPlanner.IsDryBuildingFootprint(b.Direction, b.Facing, b.WidthM, b.DepthM,
                    cradleConfig.Radius, cradleDry, cradleGround), Is.True,
                    $"Cradle building {b.Kind} in settlement {b.Settlement} has submerged corner");
                Assert.That(SettlementPlanner.IsFlatFootprint(b.Direction, b.Facing, b.WidthM, b.DepthM,
                    cradleConfig.Radius, cradleGround, SettlementPlanner.MaxSettlementSlope), Is.True,
                    $"Cradle building {b.Kind} in settlement {b.Settlement} exceeds 8% slope");
            }
        }

        [Test]
        public void Lobby_settlements_relocate_to_flat_ground_and_reject_steep_lots()
        {
            RunPlan plan = LobbyPlanetPlanner.BuildPlan(_lobbyConfig, _type, _pool, _vocab, null);
            float3 rawLanding = plan.LandingDirection;
            PlanetFrame frame = PlanetFrame.FromUp(rawLanding);
            float3 plateau = math.normalize(rawLanding * LobbyPlanet.RadiusM + frame.East * 60f);

            float Ground(float3 d)
            {
                float distToPlateau = math.distance(d, plateau) * LobbyPlanet.RadiusM;
                // Flat everywhere except a 20% ramp across the raw landing site that levels out on the plateau 60 m east.
                if (math.distance(d, rawLanding) * LobbyPlanet.RadiusM < 200f)
                {
                    return 2f + math.smoothstep(34f, 50f, distToPlateau) * (d.x + d.y + d.z) * LobbyPlanet.RadiusM * 0.2f;
                }

                return 2f;
            }

            RunLayout layout = LobbyPlanetPlanner.BuildLayout(_lobbyConfig, plan, null, Ground);
            RunSettlement start = layout.Settlements[0];
            Assert.That(math.distance(start.Center, rawLanding) * LobbyPlanet.RadiusM, Is.GreaterThan(15f));
            Assert.That(SettlementPlanner.IsFlatSite(start.Center, LobbyPlanet.RadiusM, 14f, Ground,
                SettlementPlanner.MaxSettlementSlope), Is.True);
            Assert.That(start.BuildingCount, Is.GreaterThan(0));
            foreach (RunBuilding b in layout.Buildings)
            {
                Assert.That(SettlementPlanner.IsFlatFootprint(b.Direction, b.Facing, b.WidthM, b.DepthM,
                    LobbyPlanet.RadiusM, Ground, SettlementPlanner.MaxSettlementSlope), Is.True);
            }
        }

        [Test]
        public void BossLevelForSize_maps_each_tier_and_rejects_undefined_size()
        {
            Assert.That(LobbyPlanet.CradleWildBossLevel, Is.EqualTo(10));
            Assert.That(LobbyPlanet.BossLevelForSize(PlanetSize.Asteroid), Is.EqualTo(14));
            Assert.That(LobbyPlanet.BossLevelForSize(PlanetSize.Moon), Is.EqualTo(28));
            Assert.That(LobbyPlanet.BossLevelForSize(PlanetSize.Planet), Is.EqualTo(48));
            Assert.That(LobbyPlanet.BossLevelForSize(PlanetSize.Supergiant), Is.EqualTo(68));
            Assert.Throws<ContractException>(() => LobbyPlanet.BossLevelForSize((PlanetSize)99));
        }

        [Test]
        public void BuildWildBosses_places_four_tiered_bosses_outside_settlements_on_dry_land_deterministically()
        {
            using PlanetTemplates templates = LobbyPlanetPlanner.BuildTemplates(_lobbyConfig);
            TemplateView view = templates.View;
            Func<float3, bool> isLand = d => !view.IsSea(d);

            RunPlan plan = LobbyPlanetPlanner.BuildPlan(_lobbyConfig, _type, _pool, _vocab, isLand);
            RunLayout layout = LobbyPlanetPlanner.BuildLayout(_lobbyConfig, plan, isLand);

            IReadOnlyList<LobbyWildBossSpec> a = LobbyPlanetPlanner.BuildWildBosses(_lobbyConfig, plan, layout, _pool, isLand);
            IReadOnlyList<LobbyWildBossSpec> b = LobbyPlanetPlanner.BuildWildBosses(_lobbyConfig, plan, layout, _pool, isLand);

            Assert.That(a.Count, Is.EqualTo(4));
            Assert.That(b.Count, Is.EqualTo(4));

            var clearance = new LayoutClearance(_lobbyConfig, layout, 0f);
            var regions = new HashSet<int>();
            var byId = new Dictionary<string, CreatureDef>();
            foreach (CreatureDef c in _pool)
            {
                byId[c.Id] = c;
            }

            PlanetSize[] expectedSizes = { PlanetSize.Asteroid, PlanetSize.Moon, PlanetSize.Planet, PlanetSize.Supergiant };
            CreatureStage[] expectedStages = { CreatureStage.Juvenile, CreatureStage.Adolescent, CreatureStage.Adult, CreatureStage.Adult };
            int[] expectedLevels = { 14, 28, 48, 68 };
            bool[] expectedOverload = { false, false, false, true };
            bool[] expectedDouble = { false, false, true, true };

            for (int i = 0; i < 4; i++)
            {
                Assert.That(a[i].Index, Is.EqualTo(i));
                Assert.That(a[i].TierSize, Is.EqualTo(expectedSizes[i]));
                Assert.That(a[i].Stage, Is.EqualTo(expectedStages[i]));
                Assert.That(a[i].Level, Is.EqualTo(expectedLevels[i]));
                Assert.That(a[i].Overloaded, Is.EqualTo(expectedOverload[i]));
                Assert.That(a[i].IsDoubleBattle, Is.EqualTo(expectedDouble[i]));
                Assert.That(regions.Add(a[i].Region), Is.True, "each wild BOSS sits in a distinct region");
                Assert.That(isLand(a[i].Direction), Is.True, "wild BOSS must sit on dry land");
                Assert.That(clearance.IsInsideSettlement(a[i].Direction), Is.False, "wild BOSS must sit outside settlements");
                Assert.That(byId.ContainsKey(a[i].CreatureId), Is.True);
                Assert.That(byId[a[i].CreatureId].Stage, Is.EqualTo(expectedStages[i]));

                if (expectedDouble[i])
                {
                    Assert.That(string.IsNullOrEmpty(a[i].BuddyCreatureId), Is.False);
                    Assert.That(byId.ContainsKey(a[i].BuddyCreatureId), Is.True);
                    Assert.That(a[i].BuddyCreatureId, Is.Not.EqualTo(a[i].CreatureId));
                }
                else
                {
                    Assert.That(a[i].BuddyCreatureId, Is.Null);
                }

                Assert.That(b[i].Region, Is.EqualTo(a[i].Region));
                Assert.That(b[i].Direction, Is.EqualTo(a[i].Direction));
                Assert.That(b[i].CreatureId, Is.EqualTo(a[i].CreatureId));
                Assert.That(b[i].BuddyCreatureId, Is.EqualTo(a[i].BuddyCreatureId));
            }
        }

        [Test]
        public void Invalid_preconditions_throw_contract_exception()
        {
            Assert.Throws<ContractException>(() => LobbyPlanetPlanner.BuildTemplates(default));
            Assert.Throws<ContractException>(() => LobbyPlanetPlanner.BuildPlan(default, _type, _pool, _vocab, null));
            Assert.Throws<ContractException>(() => LobbyPlanetPlanner.BuildLayout(_lobbyConfig, null, null));
            Assert.Throws<ContractException>(() => LobbyPlanetPlanner.BuildLandmarks(_lobbyConfig, null, null, null));

            RunPlan plan = LobbyPlanetPlanner.BuildPlan(_lobbyConfig, _type, _pool, _vocab, null);
            RunLayout layout = LobbyPlanetPlanner.BuildLayout(_lobbyConfig, plan, null);
            Assert.Throws<ContractException>(() => LobbyPlanetPlanner.BuildWildBosses(default, plan, layout, _pool, null));
            Assert.Throws<ContractException>(() => LobbyPlanetPlanner.BuildWildBosses(_lobbyConfig, null, layout, _pool, null));
            Assert.Throws<ContractException>(() => LobbyPlanetPlanner.BuildWildBosses(_lobbyConfig, plan, null, _pool, null));
            Assert.Throws<ContractException>(() => LobbyPlanetPlanner.BuildWildBosses(_lobbyConfig, plan, layout, null, null));
            Assert.Throws<ContractException>(() =>
                LobbyPlanetPlanner.BuildWildBosses(_lobbyConfig, plan, layout, new CreatureDef[0], null));
            Assert.Throws<ContractException>(() =>
                LobbyPlanetPlanner.BuildWildBosses(_lobbyConfig, plan, layout, new CreatureDef[] { null }, null));
        }

        [Test]
        public void NorthPole_settlement_sits_near_coast_with_pier_reaching_sea()
        {
            PlanetHeight lobbyHeight = PlanetHeight.ForPlanet(_lobbyConfig, LobbyPlanet.Seed);
            using PlanetTemplates lobbyTemplates = LobbyPlanetPlanner.BuildTemplates(_lobbyConfig);
            TemplateView lobbyView = lobbyTemplates.View;
            Func<float3, float> lobbyGround = d => lobbyTemplates.Sample(lobbyHeight, d);
            Func<float3, bool> lobbyDry = d => !lobbyView.IsSea(d) && lobbyView.River(d) <= 0.05f &&
                                               lobbyGround(d) >= LobbyPlanetPlanner.MinDryAltitudeM;

            RunPlan plan = LobbyPlanetPlanner.BuildPlan(_lobbyConfig, _type, _pool, _vocab, lobbyDry);
            RunLayout layout = LobbyPlanetPlanner.BuildLayout(_lobbyConfig, plan, lobbyDry, lobbyGround);

            RunSettlement north = layout.Settlements[7];
            Assert.That(lobbyDry(north.Center), Is.True, "#8 North Pole settlement center must sit on dry land");
            Assert.That(north.BuildingCount, Is.GreaterThan(0), "#8 must keep dry flat buildings");

            PlanetFrame frame = PlanetFrame.FromUp(north.Center);
            float nearestSeaM = float.PositiveInfinity;
            for (float distM = 8f; distM <= 160f; distM += 8f)
            {
                float rad = distM / _lobbyConfig.Radius;
                int samples = math.max(12, (int)math.floor(2f * math.PI * distM / 8f));
                for (int i = 0; i < samples; i++)
                {
                    float a = i * (2f * math.PI / samples);
                    float3 q = math.normalize(north.Center * math.cos(rad) +
                                              (frame.East * math.cos(a) + frame.North * math.sin(a)) * math.sin(rad));
                    if (!lobbyDry(q))
                    {
                        nearestSeaM = distM;
                        break;
                    }
                }

                if (!float.IsInfinity(nearestSeaM))
                {
                    break;
                }
            }

            Assert.That(nearestSeaM, Is.LessThanOrEqualTo(140f), "#8 North Pole settlement must overlook the northern coast");

            bool hasCoastalPier = false;
            foreach (RunRoad r in layout.Roads)
            {
                if (r.Class != RoadClass.Trail || r.FromRegion != north.Region || r.ToRegion == north.Region)
                {
                    continue;
                }

                int consecutiveSea = 0;
                int maxConsecutiveSea = 0;
                for (int k = 0; k < r.Bridge.Count; k++)
                {
                    consecutiveSea = r.Bridge[k] ? consecutiveSea + 1 : 0;
                    maxConsecutiveSea = math.max(maxConsecutiveSea, consecutiveSea);
                }

                if (maxConsecutiveSea >= 2)
                {
                    hasCoastalPier = true;
                    break;
                }
            }

            Assert.That(hasCoastalPier, Is.True, "#8 must connect to the northern sea via a coastal pier trail");
        }

        [Test]
        public void SettlementCultures_define_nine_distinct_profiles_and_interstellar_city_is_half_non_human_humanoid()
        {
            Assert.That(LobbyPlanet.SettlementCultures.Count, Is.EqualTo(LobbyPlanet.SettlementRoster.Count));
            var primaries = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < 9; i++)
            {
                LobbySettlementCulture c = LobbyPlanet.CultureForSettlement(i);
                Assert.That(c.SettlementIndex, Is.EqualTo(i));
                primaries.Add(c.PrimaryTraditionPlanetId);

                int sum = 0;
                foreach (LobbyRaceShare share in c.RaceShares)
                {
                    sum += share.Permille;
                }

                Assert.That(sum, Is.EqualTo(1000), $"settlement #{i + 1} race permilles");
            }

            Assert.That(primaries.Count, Is.EqualTo(9), "all 9 settlements use distinct primary traditions");
            Assert.Throws<ContractException>(() => LobbyPlanet.CultureForSettlement(-1));
            Assert.Throws<ContractException>(() => LobbyPlanet.CultureForSettlement(9));
            Assert.Throws<ContractException>(() =>
                new PopulaceSettlementOverride(-250, 0, new[] { new LobbyRaceShare(NpcRace.Human, 1000) }));
            Assert.Throws<ContractException>(() =>
                new PopulaceSettlementOverride(0, 0, new[] { new LobbyRaceShare(NpcRace.Human, 500) }));

            LobbySettlementCulture city7 = LobbyPlanet.CultureForSettlement(6);
            var allowed7 = new HashSet<NpcRace>
            {
                NpcRace.Human, NpcRace.Starborn, NpcRace.Android, NpcRace.Elf, NpcRace.Angel, NpcRace.Vampire,
            };
            int humanPermille = 0;
            int nonHumanPermille = 0;
            foreach (LobbyRaceShare share in city7.RaceShares)
            {
                Assert.That(allowed7.Contains(share.Race), Is.True, "unexpected non-humanoid race in #7: " + share.Race);
                if (share.Race == NpcRace.Human)
                {
                    humanPermille += share.Permille;
                }
                else
                {
                    nonHumanPermille += share.Permille;
                }
            }

            Assert.That(humanPermille, Is.EqualTo(500));
            Assert.That(nonHumanPermille, Is.EqualTo(500));

            PlanetHeight lobbyHeight = PlanetHeight.ForPlanet(_lobbyConfig, LobbyPlanet.Seed);
            using PlanetTemplates lobbyTemplates = LobbyPlanetPlanner.BuildTemplates(_lobbyConfig);
            TemplateView lobbyView = lobbyTemplates.View;
            Func<float3, float> lobbyGround = d => lobbyTemplates.Sample(lobbyHeight, d);
            Func<float3, bool> lobbyDry = d => !lobbyView.IsSea(d) && lobbyView.River(d) <= 0.05f &&
                                               lobbyGround(d) >= LobbyPlanetPlanner.MinDryAltitudeM;

            RunPlan plan = LobbyPlanetPlanner.BuildPlan(_lobbyConfig, _type, _pool, _vocab, lobbyDry);
            RunLayout layout = LobbyPlanetPlanner.BuildLayout(_lobbyConfig, plan, lobbyDry, lobbyGround);
            RunPopulace populace = PopulacePlanner.Generate(_lobbyConfig, plan, layout, default, lobbyDry, idx =>
            {
                LobbySettlementCulture c = LobbyPlanet.CultureForSettlement(idx);
                return new PopulaceSettlementOverride(0, 0, c.RaceShares);
            });

            SettlementPopulace pop7 = populace.Settlements[6];
            Assert.That(pop7.ResidentCount, Is.GreaterThan(0));
            int nonHumanCount = 0;
            for (int r = pop7.FirstResident; r < pop7.FirstResident + pop7.ResidentCount; r++)
            {
                NpcRace race = populace.Residents[r].Race;
                Assert.That(allowed7.Contains(race), Is.True, "disallowed resident race in #7: " + race);
                if (race != NpcRace.Human)
                {
                    nonHumanCount++;
                }
            }

            float ratio = (float)nonHumanCount / pop7.ResidentCount;
            Assert.That(ratio, Is.InRange(0.42f, 0.58f), "#7 interstellar city must realize ~50% non-human humanoid residents");
        }
    }
}
