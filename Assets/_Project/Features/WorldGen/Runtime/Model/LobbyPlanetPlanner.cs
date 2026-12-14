using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Cosmimera.GameData;
using Cosmimera.Planet;
using Unity.Mathematics;

namespace Cosmimera.WorldGen
{
    /// <summary>
    /// Deterministic generator for the fixed single-player lobby planet (R = 2560 m):
    /// all 24 general landforms, 9 connected settlements (1 CityState, 2 Cities, 3 Towns, 3 Tribes),
    /// and all 10 advanced terrain wonders / fixed dungeon entrances (the 10 trial masters).
    /// REQ: docs/design/lobby-meta.md#地球大廳.
    /// </summary>
    /// <remarks>
    /// Pure and deterministic: every step uses its own fixed Pcg32 stream derived from <paramref name="seed"/>.
    /// Does not modify any random-planet planner or snapshot.
    /// Pre: per method. Post: deterministic results per method contract. Side effects: none.
    /// </remarks>
    public static class LobbyPlanetPlanner
    {
        /// <summary>Bump when any lobby planet output changes.</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        // v7: Option A city latitude swap (#3 mid-high latitude, #7 low-latitude spaceport) and #8 coastal anchor + pier.
        public const int GeneratorVersion = 7;

        /// <summary>Minimum terrain altitude (m) considered dry buildable ground above sea level and wave crests.</summary>
        /// <remarks>Pre: none. Post: constant &gt; 0. Side effects: none.</remarks>
        public const float MinDryAltitudeM = 0.45f;

        private const int AttemptsPerRegion = 40;
        private const int LobbyLoopRoadCount = 6;
        private const float GoldenAngleRad = 2.39996323f;

        /// <summary>True when <paramref name="dir"/> satisfies both <paramref name="isLand"/> and <see cref="MinDryAltitudeM"/>.</summary>
        /// <remarks>
        /// Pre: dir finite and non-zero.
        /// Post: true iff (isLand == null || isLand(d)) and (groundAltitude == null || groundAltitude(d) &gt;= MinDryAltitudeM).
        /// Side effects: invokes isLand and groundAltitude if provided.
        /// </remarks>
        public static bool IsDryGround(float3 dir, Func<float3, bool> isLand, Func<float3, float> groundAltitude)
        {
            Contract.Requires(math.all(math.isfinite(dir)) && math.lengthsq(dir) > 0f, "dir must be finite and non-zero");
            float3 d = math.normalize(dir);
            if (isLand != null && !isLand(d))
            {
                return false;
            }

            if (groundAltitude != null && groundAltitude(d) < MinDryAltitudeM)
            {
                return false;
            }

            return true;
        }

        /// <summary>True when a building's centre and all four footprint corners sit on dry buildable ground.</summary>
        /// <remarks>
        /// Pre: pos and facing finite and non-zero; widthM &gt; 0, depthM &gt; 0, radius &gt; 0.
        /// Post: true iff pos and all 4 corners (±widthM/2 along across, ±depthM/2 along facing) satisfy <see cref="IsDryGround"/>.
        /// Side effects: invokes isLand and groundAltitude if provided.
        /// </remarks>
        public static bool IsDryBuildingFootprint(float3 pos, float3 facing, float widthM, float depthM, float radius,
            Func<float3, bool> isLand, Func<float3, float> groundAltitude)
        {
            Contract.Requires(math.all(math.isfinite(pos)) && math.lengthsq(pos) > 0f, "pos must be finite and non-zero");
            Contract.Requires(math.all(math.isfinite(facing)) && math.lengthsq(facing) > 0f, "facing must be finite and non-zero");
            Contract.Requires(widthM > 0f && depthM > 0f && radius > 0f, "dimensions and radius must be > 0");
            if (isLand == null && groundAltitude == null)
            {
                return true;
            }

            float3 up = math.normalize(pos);
            if (!IsDryGround(up, isLand, groundAltitude))
            {
                return false;
            }

            float3 fwd = math.normalize(facing - up * math.dot(facing, up));
            float3 across = math.normalize(math.cross(up, fwd));
            float hw = widthM * 0.5f;
            float hd = depthM * 0.5f;
            for (int c = 0; c < 4; c++)
            {
                float sx = (c & 1) == 0 ? hw : -hw;
                float sz = (c & 2) == 0 ? hd : -hd;
                float3 corner = SettlementPlanner.Offset(up, across * sx + fwd * sz, radius);
                if (!IsDryGround(corner, isLand, groundAltitude))
                {
                    return false;
                }
            }

            return true;
        }

        private static readonly HashSet<string> PolarKinds = new HashSet<string>(StringComparer.Ordinal)
        {
            "tundra", "glacier", "cirque", "moraine", "ice_field",
        };

        /// <summary>Builds all 24 general landform stamps covering the lobby planet.</summary>
        /// <remarks>
        /// Pre: config valid.
        /// Post: exactly LandformSynth.Kinds.Count (24) distinct stamps, one per landform kind; eternal_day occupies the
        ///       highest +y North Pole point, eternal_night occupies the lowest -y South Pole point, and the 5 cold/polar
        ///       kinds occupy the next 5 highest-|y| Fibonacci lattice points. Same inputs → same stamps.
        /// Side effects: allocates persistent native memory owned by the result (Dispose required); uses thread-pool threads.
        /// </remarks>
        public static PlanetTemplates BuildTemplates(in PlanetConfig config, ulong seed = LobbyPlanet.Seed)
        {
            Contract.Requires(config.IsValid, "config must be valid");
            IReadOnlyList<string> allKinds = LandformSynth.Kinds;
            int count = allKinds.Count;
            var rng = new Pcg32(seed, 0x4C4F4254UL); // "LOBT"

            // Evenly spaced Fibonacci sphere centres: pin eternal_day to +y North Pole, eternal_night to -y South Pole,
            // then sort remaining points by |y| descending so the 5 polar kinds ring the two poles.
            var centers = new float3[count];
            int northPoleIdx = 0;
            int southPoleIdx = 0;
            for (int i = 0; i < count; i++)
            {
                float y = 1f - 2f * (i + 0.5f) / count;
                float r = math.sqrt(math.max(0f, 1f - y * y));
                float angle = GoldenAngleRad * i;
                centers[i] = math.normalize(new float3(math.cos(angle) * r, y, math.sin(angle) * r));
                if (centers[i].y > centers[northPoleIdx].y)
                {
                    northPoleIdx = i;
                }

                if (centers[i].y < centers[southPoleIdx].y)
                {
                    southPoleIdx = i;
                }
            }

            var remainingPoints = new List<int>(count - 2);
            for (int i = 0; i < count; i++)
            {
                if (i != northPoleIdx && i != southPoleIdx)
                {
                    remainingPoints.Add(i);
                }
            }

            remainingPoints.Sort((a, b) =>
            {
                int cmp = math.abs(centers[b].y).CompareTo(math.abs(centers[a].y));
                return cmp != 0 ? cmp : a.CompareTo(b);
            });

            var polar = new List<string>(5);
            var temperate = new List<string>(count);
            for (int i = 0; i < count; i++)
            {
                string kind = allKinds[i];
                if (kind == "eternal_day" || kind == "eternal_night")
                {
                    continue;
                }

                (PolarKinds.Contains(kind) ? polar : temperate).Add(kind);
            }

            var placements = new List<TemplatePlacement>(count);
            var kinds = new string[count];

            kinds[0] = "eternal_day";
            placements.Add(new TemplatePlacement(0, centers[northPoleIdx], rng.NextFloat() * 2f * math.PI,
                LobbyPlanet.StampHalfAngleRad));

            kinds[1] = "eternal_night";
            placements.Add(new TemplatePlacement(1, centers[southPoleIdx], rng.NextFloat() * 2f * math.PI,
                LobbyPlanet.StampHalfAngleRad));

            int polarCursor = 0;
            int tempCursor = 0;
            for (int i = 0; i < remainingPoints.Count; i++)
            {
                int slot = i + 2;
                int pointIdx = remainingPoints[i];
                kinds[slot] = polarCursor < polar.Count ? polar[polarCursor++] : temperate[tempCursor++];
                float rot = rng.NextFloat() * 2f * math.PI;
                placements.Add(new TemplatePlacement(slot, centers[pointIdx], rot, LobbyPlanet.StampHalfAngleRad));
            }

            return PlanetTemplates.Create(config, LandformSynth.GenerateAll(kinds, seed), placements);
        }

        /// <summary>Builds the region graph and wild creature spawns for the lobby planet.</summary>
        /// <remarks>
        /// Pre: config valid; planetType, wildPool (non-empty, ≥ 1 mastery each), vocabulary non-null; isLand null or
        ///      deterministic with at least one land cap of radius RunPlanner.MinLandCapRad.
        /// Post: 32 connected regions; LandingDirection satisfies isLand; wild spawns distributed on land across regions;
        ///       same inputs → same plan.
        /// Side effects: allocates; calls isLand.
        /// </remarks>
        public static RunPlan BuildPlan(in PlanetConfig config, PlanetTypeDef planetType,
            IReadOnlyList<CreatureDef> wildPool, RunPlanVocabulary vocabulary, Func<float3, bool> isLand,
            ulong seed = LobbyPlanet.Seed)
        {
            Contract.Requires(config.IsValid, "config must be valid");
            Contract.Requires(planetType != null && vocabulary != null, "planetType and vocabulary are required");
            Contract.Requires(wildPool != null && wildPool.Count > 0, "wildPool must be non-empty");

            // Use Adult stage as cap when available so the lobby hosts rich wild variety; fall back to highest stage in pool.
            CreatureStage cap = CreatureStage.Juvenile;
            for (int i = 0; i < wildPool.Count; i++)
            {
                Contract.Requires(wildPool[i] != null && wildPool[i].Mastery.Count > 0, "wild entry needs mastery");
                if (wildPool[i].Stage <= CreatureStage.Adult && wildPool[i].Stage > cap)
                {
                    cap = wildPool[i].Stage;
                }
            }

            return RunPlanner.Generate(config, seed, planetType, cap, wildPool, vocabulary, isLand);
        }

        /// <summary>
        /// Builds the 9 major settlements (1 CityState, 2 Cities, 3 Towns, 3 Tribes) and a connected road network
        /// linking all settlements across the lobby planet.
        /// </summary>
        /// <remarks>
        /// Pre: config valid; plan non-null; isLand null or deterministic; groundAltitude null or deterministic, free of
        ///      side effects and safe to call from several threads at once (roads sample it in parallel).
        /// Post: Settlements contains exactly 9 major settlements matching <see cref="LobbyPlanet.SettlementRoster"/>
        ///       (1 CityState, 2 Cities, 3 Towns, 3 Tribes), all in SettlementDomain.Land; Roads forms a connected graph
        ///       spanning every region (and therefore every settlement), with Main roads forming the backbone connecting
        ///       all 9 settlements. Same inputs → same layout.
        /// Side effects: allocates; calls isLand; calls groundAltitude on the calling and thread-pool threads.
        /// </remarks>
        public static RunLayout BuildLayout(in PlanetConfig config, RunPlan plan, Func<float3, bool> isLand,
            Func<float3, float> groundAltitude = null)
        {
            Contract.Requires(config.IsValid, "config must be valid");
            Contract.Requires(plan != null, "plan must not be null");

            var rng = new Pcg32(plan.Seed, 0x4C4F4253UL); // "LOBS"
            float radius = config.Radius;
            IReadOnlyList<RunRegion> regions = plan.Regions;
            int regionCount = regions.Count;
            Contract.Requires(regionCount >= LobbyPlanet.SettlementRoster.Count,
                "lobby planet requires at least 9 regions");

            Func<float3, bool> dryLand = isLand != null || groundAltitude != null
                ? (Func<float3, bool>)(d => IsDryGround(d, isLand, groundAltitude))
                : null;

            // 1. Pick 8 well-separated regions for the 8 major settlements (index 0 = LandingRegion = CityState),
            //    and relocate each town anchor onto flat dry ground (slope <= 8%) before building roads.
            int[] townRegions = PickTownRegions(regions, plan.LandingRegion, dryLand, LobbyPlanet.SettlementRoster.Count);
            var siteOverrides = new float3[regionCount];
            for (int r = 0; r < regionCount; r++)
            {
                siteOverrides[r] = regions[r].Center;
            }

            var townAnchors = new float3[LobbyPlanet.SettlementRoster.Count];
            for (int i = 0; i < LobbyPlanet.SettlementRoster.Count; i++)
            {
                int r = townRegions[i];
                float3 rawAnchor = i == 0 ? plan.LandingDirection : regions[r].Center;
                float3 anchor = i == 7 && dryLand != null
                    ? EnsureCoastalLandAnchor(rawAnchor, radius, dryLand, groundAltitude)
                    : EnsureFlatLandAnchor(rawAnchor, radius, dryLand, groundAltitude);
                townAnchors[i] = anchor;
                siteOverrides[r] = anchor;
            }

            // 2. Build a spanning tree of all regions rooted at LandingRegion using BFS parent edges, then mark every
            //    edge lying on the tree paths between the 8 towns as RoadClass.Main so all 8 towns connect via Main roads.
            var parent = new int[regionCount];
            for (int r = 0; r < regionCount; r++)
            {
                parent[r] = r == plan.LandingRegion ? -1 : BfsParent(regions, r);
            }

            var mainEdges = new HashSet<long>();
            for (int t = 1; t < townRegions.Length; t++)
            {
                int cur = townRegions[t];
                while (cur != plan.LandingRegion && cur >= 0 && parent[cur] >= 0)
                {
                    int p = parent[cur];
                    mainEdges.Add(EdgeKey(p, cur));
                    cur = p;
                }
            }

            var roads = new List<RunRoad>();
            var roadEdges = new HashSet<long>();
            for (int r = 0; r < regionCount; r++)
            {
                int p = parent[r];
                if (p < 0)
                {
                    continue;
                }

                long key = EdgeKey(p, r);
                roadEdges.Add(key);
                RoadClass cls = mainEdges.Contains(key) ? RoadClass.Main : RoadClass.Trail;
                roads.Add(SettlementPlanner.Road(cls, p, r, regions, radius, dryLand, ref rng, groundAltitude, plan.Seed,
                    roads.Count, siteOverrides));
            }

            // 3. Add cross-connecting loop roads between Gabriel neighbours so travel between towns has alternate routes.
            int loopsAdded = 0;
            for (int a = 0; a < regionCount && loopsAdded < LobbyLoopRoadCount; a++)
            {
                foreach (int b in regions[a].Neighbors)
                {
                    if (b <= a || roadEdges.Contains(EdgeKey(a, b)))
                    {
                        continue;
                    }

                    roadEdges.Add(EdgeKey(a, b));
                    roads.Add(SettlementPlanner.Road(RoadClass.Loop, a, b, regions, radius, dryLand, ref rng,
                        groundAltitude, plan.Seed, roads.Count, siteOverrides));
                    loopsAdded++;
                    if (loopsAdded >= LobbyLoopRoadCount)
                    {
                        break;
                    }
                }
            }

            if (townRegions.Length > 7 &&
                TryBuildCoastalPierRoad(townRegions[7], townAnchors[7], regions, radius, dryLand, out RunRoad pier))
            {
                roads.Add(pier);
            }

            // 4. Place the 8 major settlements along their connected road tangents on verified flat dry ground.
            var settlements = new List<RunSettlement>(LobbyPlanet.SettlementRoster.Count);
            var buildings = new List<RunBuilding>();
            for (int i = 0; i < LobbyPlanet.SettlementRoster.Count; i++)
            {
                int r = townRegions[i];
                SettlementKind kind = LobbyPlanet.SettlementRoster[i];
                float3 anchor = townAnchors[i];
                int neighbor = FindConnectedNeighbor(r, roads, regions);
                float3 tangent = neighbor >= 0
                    ? SettlementPlanner.Tangent(anchor, siteOverrides[neighbor])
                    : PlanetFrame.FromUp(anchor).East;
                int lotCount = SettlementPlanner.TownLotCount(kind, ref rng);
                AddLobbyLots(settlements, buildings, r, kind, anchor, tangent,
                    SettlementPlanner.MainWidthM, lotCount, radius, isLand, groundAltitude, ref rng);
            }

            return new RunLayout(roads.ToArray(), settlements.ToArray(), buildings.ToArray());
        }

        /// <summary>
        /// Places all 10 advanced terrain wonders and registers all 10 as fixed dungeon entrances (the 10 trial masters),
        /// plus the space station atop the space elevator.
        /// </summary>
        /// <remarks>
        /// Pre: config valid; plan and layout non-null; isBuildable null or deterministic.
        /// Post: Entrances contains one binding per advanced terrain in AdvancedTerrains.All (10 total when buildable
        ///       land exists); every entrance landmark matches DungeonEntrance.KindFor(terrainId); SpaceStation sits at
        ///       1.25 R above SpaceElevator. Same inputs → same layout.
        /// Side effects: allocates; calls isBuildable.
        /// </remarks>
        public static LandmarkLayout BuildLandmarks(in PlanetConfig config, RunPlan plan, RunLayout layout,
            Func<float3, bool> isBuildable)
        {
            Contract.Requires(config.IsValid, "config must be valid");
            Contract.Requires(plan != null, "plan must not be null");
            Contract.Requires(layout != null, "layout must not be null");

            var rng = new Pcg32(plan.Seed, 0x4C4F424CUL); // "LOBL"
            float radius = config.Radius;
            IReadOnlyList<RunRegion> regions = plan.Regions;
            IReadOnlyList<AdvancedTerrainSpec> allTerrains = AdvancedTerrains.All;

            var clearance = new LayoutClearance(config, layout, LandmarkPlanner.LayoutGapM);
            var placed = new List<RunLandmark>(allTerrains.Count + 1);
            var reserves = new List<float>(allTerrains.Count + 1);
            var entrances = new List<DungeonEntranceSite>(allTerrains.Count);

            // Spread the 10 wonders around their designated hub settlements (#3 City for 5, #7 City for 3,
            // #8 North Pole Tribe for temple, #9 South Pole Tribe for labyrinth), preferring distinct non-town regions
            // closest to each hub before reusing regions or falling back to town regions.
            var townRegionSet = new HashSet<int>();
            for (int i = 0; i < layout.Settlements.Count; i++)
            {
                townRegionSet.Add(layout.Settlements[i].Region);
            }

            var usedWonderRegions = new HashSet<int>();
            var candidateRegions = new List<int>(regions.Count);

            for (int i = 0; i < allTerrains.Count; i++)
            {
                AdvancedTerrainSpec spec = allTerrains[i];
                LandmarkKind kind = DungeonEntrance.KindFor(spec.Id);
                int variant = (int)rng.NextUInt((uint)LandmarkPlanner.VariantCount(kind));
                LandmarkPlanner.Size(kind, radius, ref rng, out float footprint, out float height, out float altitude);
                bool solid = kind != LandmarkKind.SkyIsland;

                int hubSettlementIdx = LobbyPlanet.HubSettlementIndexForTerrain(spec.Id);
                BuildHubOrderedRegions(regions, layout, townRegionSet, usedWonderRegions, hubSettlementIdx, candidateRegions);

                bool found = TryPlaceWonder(kind, variant, footprint, height, altitude, solid,
                    candidateRegions, regions, plan, layout, hubSettlementIdx, placed, reserves, clearance,
                    isBuildable, radius, ref rng, out RunLandmark lm);
                if (!found)
                {
                    // Fallback 1: relax building/road clearance within the hub's Voronoi neighborhood.
                    found = TryPlaceWonder(kind, variant, footprint, height, altitude, solid,
                        candidateRegions, regions, plan, layout, hubSettlementIdx, placed, reserves, null,
                        isBuildable, radius, ref rng, out lm);
                }
                if (!found)
                {
                    // Fallback 2: relax hub Voronoi boundary to any buildable land so no trial master is ever lost.
                    found = TryPlaceWonder(kind, variant, footprint, height, altitude, solid,
                        candidateRegions, regions, plan, layout, null, placed, reserves, null,
                        isBuildable, radius, ref rng, out lm);
                }

                if (!found)
                {
                    continue;
                }

                usedWonderRegions.Add(lm.Region);
                int lmIndex = placed.Count;
                placed.Add(lm);
                reserves.Add(footprint);
                entrances.Add(new DungeonEntranceSite(lmIndex, spec.Id));

                if (kind == LandmarkKind.SpaceElevator)
                {
                    int stationVariant = (int)rng.NextUInt((uint)LandmarkPlanner.VariantCount(LandmarkKind.SpaceStation));
                    placed.Add(new RunLandmark(placed.Count, LandmarkKind.SpaceStation, stationVariant, lm.Region,
                        lm.Direction, lm.Facing, 0f, LandmarkPlanner.StationHeightM, lm.HeightM, false));
                    reserves.Add(0f);
                }
            }

            return new LandmarkLayout(placed.ToArray(), radius, entrances.ToArray());
        }

        private readonly struct WildBossRingDef
        {
            public readonly int HubSettlementIndex;
            public readonly PlanetSize TierSize;
            public readonly CreatureStage Stage;
            public readonly bool Overloaded;

            public WildBossRingDef(int hubSettlementIndex, PlanetSize tierSize, CreatureStage stage, bool overloaded)
            {
                HubSettlementIndex = hubSettlementIndex;
                TierSize = tierSize;
                Stage = stage;
                Overloaded = overloaded;
            }
        }

        private static readonly WildBossRingDef[] WildBossRings =
        {
            new WildBossRingDef(1, PlanetSize.Asteroid, CreatureStage.Juvenile, false),    // #1–2 圈層：幼年階 LV14 單打
            new WildBossRingDef(2, PlanetSize.Moon, CreatureStage.Adolescent, false),      // #3–4 圈層：少年階 LV28 單打
            new WildBossRingDef(4, PlanetSize.Planet, CreatureStage.Adult, false),         // #5–7 圈層：成年階 LV48 雙打
            new WildBossRingDef(7, PlanetSize.Supergiant, CreatureStage.Adult, true),      // #8 圈層：超載成年階 LV68 雙打
        };

        /// <summary>
        /// Places the 4 tiered fixed wild BOSS lairs across the Mother Planet's ecological rings
        /// (Juvenile LV14, Adolescent LV28, Adult LV48 double, Overload LV68 double), outside settlements on dry land.
        /// </summary>
        /// <remarks>
        /// REQ: docs/design/lobby-meta.md#地球大廳.
        /// Pre: config valid; plan and layout non-null; wildPool non-null and non-empty (no null entries); isLand null or deterministic.
        /// Post: returns 4 LobbyWildBossSpec entries (indices 0..3) in distinct regions outside settlements;
        ///       IsDoubleBattle iff TierSize &gt;= PlanetSize.Planet; same inputs → same output.
        /// Side effects: allocates; calls isLand if provided.
        /// </remarks>
        public static IReadOnlyList<LobbyWildBossSpec> BuildWildBosses(in PlanetConfig config, RunPlan plan, RunLayout layout,
            IReadOnlyList<CreatureDef> wildPool, Func<float3, bool> isLand, ulong seed = LobbyPlanet.Seed)
        {
            Contract.Requires(config.IsValid, "config must be valid");
            Contract.Requires(plan != null, "plan must not be null");
            Contract.Requires(layout != null, "layout must not be null");
            Contract.Requires(wildPool != null && wildPool.Count > 0, "wildPool must be non-empty");
            for (int i = 0; i < wildPool.Count; i++)
            {
                Contract.Requires(wildPool[i] != null, "wildPool must not contain null");
            }

            var rng = new Pcg32(seed, 0x4C4F4242UL); // "LOBB"
            float radius = config.Radius;
            IReadOnlyList<RunRegion> regions = plan.Regions;
            var clearance = new LayoutClearance(config, layout, 0f);

            var townRegionSet = new HashSet<int>();
            for (int i = 0; i < layout.Settlements.Count; i++)
            {
                townRegionSet.Add(layout.Settlements[i].Region);
            }

            var usedRegions = new HashSet<int>();
            var specs = new LobbyWildBossSpec[WildBossRings.Length];
            for (int tier = 0; tier < WildBossRings.Length; tier++)
            {
                WildBossRingDef ring = WildBossRings[tier];
                int hubIdx = ring.HubSettlementIndex < layout.Settlements.Count
                    ? ring.HubSettlementIndex
                    : 0;
                float3 hubCenter = layout.Settlements.Count > 0
                    ? layout.Settlements[hubIdx].Center
                    : regions[0].Center;

                int chosenRegion = PickWildBossRegion(regions, hubCenter, townRegionSet, usedRegions);
                usedRegions.Add(chosenRegion);

                float3 spawnDir = FindWildBossSpot(regions[chosenRegion].Center, radius, clearance, isLand, ref rng);
                PickBossCreatures(wildPool, ring.Stage, ring.TierSize >= PlanetSize.Planet, ref rng,
                    out string creatureId, out string buddyCreatureId);

                specs[tier] = new LobbyWildBossSpec(
                    tier,
                    chosenRegion,
                    hubIdx,
                    ring.TierSize,
                    ring.Stage,
                    ring.Overloaded,
                    LobbyPlanet.BossLevelForSize(ring.TierSize),
                    ring.TierSize >= PlanetSize.Planet,
                    spawnDir,
                    creatureId,
                    buddyCreatureId);
            }

            return specs;
        }

        private static int PickWildBossRegion(IReadOnlyList<RunRegion> regions, float3 hubCenter,
            HashSet<int> townRegions, HashSet<int> usedRegions)
        {
            int bestNonTown = -1;
            float bestNonTownDot = -2f;
            int bestAnyUnused = -1;
            float bestAnyDot = -2f;

            for (int r = 0; r < regions.Count; r++)
            {
                if (usedRegions.Contains(r))
                {
                    continue;
                }

                float d = math.dot(regions[r].Center, hubCenter);
                if (!townRegions.Contains(r) && d > bestNonTownDot)
                {
                    bestNonTownDot = d;
                    bestNonTown = r;
                }

                if (d > bestAnyDot)
                {
                    bestAnyDot = d;
                    bestAnyUnused = r;
                }
            }

            if (bestNonTown >= 0) return bestNonTown;
            if (bestAnyUnused >= 0) return bestAnyUnused;
            return 0;
        }

        private static float3 FindWildBossSpot(float3 regionCenter, float radius, LayoutClearance clearance,
            Func<float3, bool> isLand, ref Pcg32 rng)
        {
            bool IsGood(float3 d) =>
                (isLand == null || isLand(d)) && !clearance.IsInsideSettlement(d, 4f);

            if (IsGood(regionCenter))
            {
                return regionCenter;
            }

            PlanetFrame frame = PlanetFrame.FromUp(regionCenter);
            for (int attempt = 0; attempt < 24; attempt++)
            {
                float distM = 20f + rng.NextFloat() * 140f;
                float angle = rng.NextFloat() * 2f * math.PI;
                float3 cand = math.normalize(regionCenter + (frame.East * math.cos(angle) + frame.North * math.sin(angle)) * (distM / radius));
                if (IsGood(cand))
                {
                    return cand;
                }
            }

            for (float distM = 20f; distM <= 300f; distM += 20f)
            {
                for (int i = 0; i < 16; i++)
                {
                    float a = i * (2f * math.PI / 16f);
                    float3 cand = math.normalize(regionCenter + (frame.East * math.cos(a) + frame.North * math.sin(a)) * (distM / radius));
                    if (IsGood(cand))
                    {
                        return cand;
                    }
                }
            }

            return regionCenter;
        }

        private static void PickBossCreatures(IReadOnlyList<CreatureDef> wildPool, CreatureStage targetStage,
            bool needBuddy, ref Pcg32 rng, out string creatureId, out string buddyCreatureId)
        {
            var candidates = new List<CreatureDef>();
            for (int i = 0; i < wildPool.Count; i++)
            {
                if (wildPool[i].Stage == targetStage)
                {
                    candidates.Add(wildPool[i]);
                }
            }

            if (candidates.Count == 0)
            {
                CreatureStage bestStage = CreatureStage.Juvenile;
                for (int i = 0; i < wildPool.Count; i++)
                {
                    if (wildPool[i].Stage <= targetStage && wildPool[i].Stage > bestStage)
                    {
                        bestStage = wildPool[i].Stage;
                    }
                }

                for (int i = 0; i < wildPool.Count; i++)
                {
                    if (wildPool[i].Stage == bestStage)
                    {
                        candidates.Add(wildPool[i]);
                    }
                }
            }

            if (candidates.Count == 0)
            {
                candidates.AddRange(wildPool);
            }

            candidates.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            int firstIdx = (int)rng.NextUInt((uint)candidates.Count);
            creatureId = candidates[firstIdx].Id;

            if (!needBuddy)
            {
                buddyCreatureId = null;
                return;
            }

            if (candidates.Count == 1)
            {
                buddyCreatureId = creatureId;
                return;
            }

            int offset = 1 + (int)rng.NextUInt((uint)(candidates.Count - 1));
            buddyCreatureId = candidates[(firstIdx + offset) % candidates.Count].Id;
        }

        private static int NearestHubIndex(float3 dir, RunLayout layout, float3 fallback)
        {
            int[] hubs = { 2, 6, 7, 8 };
            int bestHub = 2;
            float bestDot = float.NegativeInfinity;
            for (int i = 0; i < hubs.Length; i++)
            {
                int idx = hubs[i];
                if (idx >= layout.Settlements.Count)
                {
                    continue;
                }

                float d = math.dot(dir, layout.Settlements[idx].Center);
                if (d > bestDot)
                {
                    bestDot = d;
                    bestHub = idx;
                }
            }

            if (bestDot == float.NegativeInfinity)
            {
                return math.dot(dir, fallback) >= -1f ? 2 : 2;
            }

            return bestHub;
        }

        private static void BuildHubOrderedRegions(IReadOnlyList<RunRegion> regions, RunLayout layout,
            HashSet<int> townRegionSet, HashSet<int> usedWonderRegions, int hubSettlementIdx, List<int> output)
        {
            output.Clear();
            float3 hubCenter = hubSettlementIdx < layout.Settlements.Count
                ? layout.Settlements[hubSettlementIdx].Center
                : regions[0].Center;

            var localUnusedNonTown = new List<int>(regions.Count);
            var localUsedNonTown = new List<int>(regions.Count);
            var localTown = new List<int>(townRegionSet.Count);
            var outside = new List<int>(regions.Count);

            for (int r = 0; r < regions.Count; r++)
            {
                bool isLocal = NearestHubIndex(regions[r].Center, layout, regions[0].Center) == hubSettlementIdx;
                if (!isLocal)
                {
                    outside.Add(r);
                    continue;
                }

                if (townRegionSet.Contains(r))
                {
                    localTown.Add(r);
                }
                else if (usedWonderRegions.Contains(r))
                {
                    localUsedNonTown.Add(r);
                }
                else
                {
                    localUnusedNonTown.Add(r);
                }
            }

            int CompareByProximity(int a, int b)
            {
                int cmp = math.dot(regions[b].Center, hubCenter).CompareTo(math.dot(regions[a].Center, hubCenter));
                return cmp != 0 ? cmp : a.CompareTo(b);
            }

            localUnusedNonTown.Sort(CompareByProximity);
            localUsedNonTown.Sort(CompareByProximity);
            localTown.Sort(CompareByProximity);
            outside.Sort(CompareByProximity);

            output.AddRange(localUnusedNonTown);
            output.AddRange(localUsedNonTown);
            output.AddRange(localTown);
            output.AddRange(outside);
        }

        private static bool TryPlaceWonder(LandmarkKind kind, int variant, float footprint, float height, float altitude,
            bool solid, List<int> candidateRegions, IReadOnlyList<RunRegion> regions, RunPlan plan, RunLayout layout,
            int? requiredHubIdx, List<RunLandmark> placed, List<float> reserves, LayoutClearance clearance,
            Func<float3, bool> isBuildable, float radius, ref Pcg32 rng, out RunLandmark result)
        {
            int totalAttempts = candidateRegions.Count * AttemptsPerRegion;
            for (int attempt = 0; attempt < totalAttempts; attempt++)
            {
                int r = candidateRegions[attempt / AttemptsPerRegion];
                float3 site = regions[r].Center;
                float gap = LandmarkPlanner.NeighbourGapM(regions, r, radius);
                float minM = footprint + 24f;
                float maxM = math.max(minM + 20f, gap * 0.45f);
                float dist = minM + rng.NextFloat() * (maxM - minM);
                float angle = rng.NextFloat() * 2f * math.PI;
                PlanetFrame frame = PlanetFrame.FromUp(site);
                float3 pos = math.normalize(site + (frame.East * math.cos(angle) + frame.North * math.sin(angle)) * (dist / radius));
                if (requiredHubIdx.HasValue &&
                    NearestHubIndex(pos, layout, regions[0].Center) != requiredHubIdx.Value)
                {
                    continue;
                }

                if (!LandmarkPlanner.Fits(pos, footprint, false, solid, plan, placed, reserves, clearance, isBuildable, radius))
                {
                    continue;
                }

                int owner = LandmarkPlanner.Nearest(regions, pos);
                float3 towardSite = regions[owner].Center - pos * math.dot(regions[owner].Center, pos);
                float3 facing = math.lengthsq(towardSite) > 1e-8f
                    ? math.normalize(towardSite)
                    : PlanetFrame.FromUp(pos).East;
                result = new RunLandmark(placed.Count, kind, variant, owner, pos, facing, footprint, height, altitude, solid);
                return true;
            }

            result = default;
            return false;
        }

        private static int[] PickTownRegions(IReadOnlyList<RunRegion> regions, int landingRegion,
            Func<float3, bool> isLand, int targetCount)
        {
            var chosen = new List<int>(targetCount) { landingRegion };
            var used = new HashSet<int> { landingRegion };

            int northPoleRegion = -1;
            int southPoleRegion = -1;
            if (targetCount == 9)
            {
                // Pin #8 Tribe to the northernmost dry region (+y) and #9 Tribe to the southernmost dry region (-y).
                northPoleRegion = PickExtremeLatitudeRegion(regions, used, isLand, pickNorth: true);
                if (northPoleRegion >= 0)
                {
                    chosen.Add(northPoleRegion);
                    used.Add(northPoleRegion);
                }

                southPoleRegion = PickExtremeLatitudeRegion(regions, used, isLand, pickNorth: false);
                if (southPoleRegion >= 0)
                {
                    chosen.Add(southPoleRegion);
                    used.Add(southPoleRegion);
                }
            }

            while (chosen.Count < targetCount)
            {
                int bestLand = -1;
                float bestLandDot = float.PositiveInfinity;
                int bestAny = -1;
                float bestAnyDot = float.PositiveInfinity;

                for (int r = 0; r < regions.Count; r++)
                {
                    if (used.Contains(r))
                    {
                        continue;
                    }

                    // Max-min angular distance: minimize the largest dot product to any already chosen town.
                    float maxDot = -2f;
                    for (int c = 0; c < chosen.Count; c++)
                    {
                        float d = math.dot(regions[r].Center, regions[chosen[c]].Center);
                        if (d > maxDot)
                        {
                            maxDot = d;
                        }
                    }

                    if (maxDot < bestAnyDot)
                    {
                        bestAnyDot = maxDot;
                        bestAny = r;
                    }

                    if ((isLand == null || isLand(regions[r].Center)) && maxDot < bestLandDot)
                    {
                        bestLandDot = maxDot;
                        bestLand = r;
                    }
                }

                int pick = bestLand >= 0 ? bestLand : bestAny;
                chosen.Add(pick);
                used.Add(pick);
            }

            int[] picked = chosen.ToArray();
            if (picked.Length != 9 || northPoleRegion < 0 || southPoleRegion < 0)
            {
                return picked;
            }

            // REQ: docs/design/lobby-meta.md#母星球-9-座聚落、守關對戰與一週目主線動線 — Option A city swap:
            // #8 Tribe (index 7) takes North Pole (+y), #9 Tribe (index 8) takes South Pole (-y),
            // #3 City (index 2) takes the highest-|y| mid-high latitude hub,
            // while #7 City (index 6, equatorial desert spaceport) and #5 CityState (index 4) occupy lower latitudes.
            var nonPolar = new List<int>(6);
            for (int i = 0; i < picked.Length; i++)
            {
                int r = picked[i];
                if (r != landingRegion && r != northPoleRegion && r != southPoleRegion)
                {
                    nonPolar.Add(r);
                }
            }

            nonPolar.Sort((a, b) =>
            {
                int cmp = math.abs(regions[b].Center.y).CompareTo(math.abs(regions[a].Center.y));
                return cmp != 0 ? cmp : a.CompareTo(b);
            });

            var ordered = new int[9];
            ordered[0] = landingRegion;   // #1 1號小鎮
            ordered[7] = northPoleRegion; // #8 8號部落（北極永晝海岸）
            ordered[8] = southPoleRegion; // #9 9號部落（南極永夜斷崖）
            ordered[2] = nonPolar[0];     // #3 3號城市（中高緯五象樞紐）

            // Assign the two lowest-latitude hubs to #7 City (farther from #1) and #5 CityState.
            int lowA = nonPolar[4];
            int lowB = nonPolar[5];
            float3 landDir = regions[landingRegion].Center;
            if (math.dot(regions[lowA].Center, landDir) <= math.dot(regions[lowB].Center, landDir))
            {
                ordered[6] = lowA; // #7 7號城市（低緯赤道沙海星際城）
                ordered[4] = lowB; // #5 5號城邦
            }
            else
            {
                ordered[6] = lowB;
                ordered[4] = lowA;
            }

            // Remaining 3 mid-latitude regions fill #2 Tribe (closest to #1), #4 Town (closer to #3), #6 Town.
            var mid = new List<int>(3) { nonPolar[1], nonPolar[2], nonPolar[3] };
            int bestFor2Idx = 0;
            for (int k = 1; k < mid.Count; k++)
            {
                if (math.dot(regions[mid[k]].Center, landDir) > math.dot(regions[mid[bestFor2Idx]].Center, landDir))
                {
                    bestFor2Idx = k;
                }
            }

            ordered[1] = mid[bestFor2Idx]; // #2 2號部落
            mid.RemoveAt(bestFor2Idx);

            float3 city3Dir = regions[ordered[2]].Center;
            if (math.dot(regions[mid[0]].Center, city3Dir) >= math.dot(regions[mid[1]].Center, city3Dir))
            {
                ordered[3] = mid[0]; // #4 4號小鎮
                ordered[5] = mid[1]; // #6 6號小鎮
            }
            else
            {
                ordered[3] = mid[1];
                ordered[5] = mid[0];
            }

            return ordered;
        }

        private static int PickExtremeLatitudeRegion(IReadOnlyList<RunRegion> regions, HashSet<int> used,
            Func<float3, bool> isLand, bool pickNorth)
        {
            int bestLand = -1;
            float bestLandY = pickNorth ? float.NegativeInfinity : float.PositiveInfinity;
            int bestAny = -1;
            float bestAnyY = bestLandY;

            for (int r = 0; r < regions.Count; r++)
            {
                if (used.Contains(r))
                {
                    continue;
                }

                float y = regions[r].Center.y;
                bool betterAny = pickNorth ? y > bestAnyY : y < bestAnyY;
                if (betterAny)
                {
                    bestAnyY = y;
                    bestAny = r;
                }

                if (isLand == null || isLand(regions[r].Center))
                {
                    bool betterLand = pickNorth ? y > bestLandY : y < bestLandY;
                    if (betterLand)
                    {
                        bestLandY = y;
                        bestLand = r;
                    }
                }
            }

            return bestLand >= 0 ? bestLand : bestAny;
        }

        private static int BfsParent(IReadOnlyList<RunRegion> regions, int r)
        {
            int hops = regions[r].Hops;
            foreach (int n in regions[r].Neighbors)
            {
                if (regions[n].Hops == hops - 1)
                {
                    return n;
                }
            }

            return regions[r].Neighbors.Count > 0 ? regions[r].Neighbors[0] : 0;
        }

        private static long EdgeKey(int a, int b)
        {
            int lo = a < b ? a : b;
            int hi = a < b ? b : a;
            return ((long)lo << 32) | (uint)hi;
        }

        private static int FindConnectedNeighbor(int region, List<RunRoad> roads, IReadOnlyList<RunRegion> regions)
        {
            for (int i = 0; i < roads.Count; i++)
            {
                if (roads[i].Class == RoadClass.Main)
                {
                    if (roads[i].FromRegion == region) return roads[i].ToRegion;
                    if (roads[i].ToRegion == region) return roads[i].FromRegion;
                }
            }

            for (int i = 0; i < roads.Count; i++)
            {
                if (roads[i].FromRegion == region) return roads[i].ToRegion;
                if (roads[i].ToRegion == region) return roads[i].FromRegion;
            }

            return regions[region].Neighbors.Count > 0 ? regions[region].Neighbors[0] : -1;
        }

        private static float3 EnsureCoastalLandAnchor(float3 center, float radius, Func<float3, bool> dryLand,
            Func<float3, float> groundAltitude)
        {
            if (dryLand == null)
            {
                return EnsureFlatLandAnchor(center, radius, null, groundAltitude);
            }

            float3 up = math.normalize(center);
            PlanetFrame frame = PlanetFrame.FromUp(up);
            bool found = false;
            float3 bestDir = up;
            float bestSeaDist = float.PositiveInfinity;
            float bestSlope = float.PositiveInfinity;
            float bestOffset = float.PositiveInfinity;

            const float maxSearchM = 320f;
            const float stepM = 20f;
            for (float distM = 0f; distM <= maxSearchM; distM += stepM)
            {
                int samples = distM <= 0f ? 1 : math.max(12, (int)math.floor(2f * math.PI * distM / stepM));
                float rad = distM / radius;
                for (int i = 0; i < samples; i++)
                {
                    float3 p;
                    if (distM <= 0f)
                    {
                        p = up;
                    }
                    else
                    {
                        float a = i * (2f * math.PI / samples);
                        p = math.normalize(up * math.cos(rad) +
                                           (frame.East * math.cos(a) + frame.North * math.sin(a)) * math.sin(rad));
                    }

                    if (!HasDryCross(p, radius, 14f, dryLand))
                    {
                        continue;
                    }

                    float slope = groundAltitude != null
                        ? SettlementPlanner.SiteSlopeScore(p, radius, 14f, groundAltitude)
                        : 0f;
                    if (slope > SettlementPlanner.MaxSettlementSlope)
                    {
                        continue;
                    }

                    float seaDist = NearestNonDryDistanceM(p, radius, 160f, 12f, dryLand, out _);
                    if (seaDist < 24f || seaDist > 160f)
                    {
                        continue;
                    }

                    bool better = !found ||
                                  seaDist < bestSeaDist - 1e-3f ||
                                  (math.abs(seaDist - bestSeaDist) <= 1e-3f &&
                                   (slope < bestSlope - 1e-4f ||
                                    (math.abs(slope - bestSlope) <= 1e-4f && distM < bestOffset)));
                    if (better)
                    {
                        found = true;
                        bestDir = p;
                        bestSeaDist = seaDist;
                        bestSlope = slope;
                        bestOffset = distM;
                    }
                }
            }

            return found ? bestDir : EnsureFlatLandAnchor(center, radius, dryLand, groundAltitude);
        }

        private static float NearestNonDryDistanceM(float3 origin, float radius, float maxDistM, float stepM,
            Func<float3, bool> dryLand, out float3 seaDir)
        {
            PlanetFrame frame = PlanetFrame.FromUp(origin);
            for (float distM = stepM; distM <= maxDistM; distM += stepM)
            {
                float rad = distM / radius;
                int samples = math.max(12, (int)math.floor(2f * math.PI * distM / stepM));
                for (int i = 0; i < samples; i++)
                {
                    float a = i * (2f * math.PI / samples);
                    float3 q = math.normalize(origin * math.cos(rad) +
                                              (frame.East * math.cos(a) + frame.North * math.sin(a)) * math.sin(rad));
                    if (!dryLand(q))
                    {
                        seaDir = q;
                        return distM;
                    }
                }
            }

            seaDir = origin;
            return float.PositiveInfinity;
        }

        private static bool TryBuildCoastalPierRoad(int northRegion, float3 anchor, IReadOnlyList<RunRegion> regions,
            float radius, Func<float3, bool> dryLand, out RunRoad pier)
        {
            if (dryLand == null || regions.Count < 2)
            {
                pier = null;
                return false;
            }

            float seaDist = NearestNonDryDistanceM(anchor, radius, 200f, 8f, dryLand, out float3 seaDir);
            if (float.IsInfinity(seaDist))
            {
                pier = null;
                return false;
            }

            float3 up = math.normalize(anchor);
            float3 tangent = seaDir - up * math.dot(seaDir, up);
            if (math.lengthsq(tangent) < 1e-10f)
            {
                pier = null;
                return false;
            }

            tangent = math.normalize(tangent);
            float totalDist = seaDist + 18f;
            int steps = math.max(3, (int)math.ceil(totalDist / 5f));
            var points = new float3[steps + 1];
            var bridge = new bool[steps + 1];
            for (int k = 0; k <= steps; k++)
            {
                float d = totalDist * k / steps;
                float rad = d / radius;
                float3 p = math.normalize(up * math.cos(rad) + tangent * math.sin(rad));
                points[k] = p;
                bridge[k] = !dryLand(p);
            }

            float3 pierEnd = points[points.Length - 1];
            int toRegion = -1;
            float bestDot = float.NegativeInfinity;
            for (int r = 0; r < regions.Count; r++)
            {
                if (r == northRegion)
                {
                    continue;
                }

                float d = math.dot(regions[r].Center, pierEnd);
                if (d > bestDot)
                {
                    bestDot = d;
                    toRegion = r;
                }
            }

            if (toRegion < 0)
            {
                pier = null;
                return false;
            }

            pier = new RunRoad(RoadClass.Trail, northRegion, toRegion, SettlementPlanner.TrailWidthM, points, bridge);
            return true;
        }

        private static float3 EnsureFlatLandAnchor(float3 center, float radius, Func<float3, bool> dryLand,
            Func<float3, float> groundAltitude)
        {
            if (dryLand == null && groundAltitude == null)
            {
                return center;
            }

            float3 up = math.normalize(center);
            bool hasBestCross = false;
            float3 bestCrossDir = up;
            float bestCrossScore = float.PositiveInfinity;
            bool hasDry = dryLand == null || dryLand(up);
            float3 fallbackDry = up;

            if (dryLand == null || HasDryCross(up, radius, 14f, dryLand))
            {
                if (groundAltitude == null)
                {
                    return up;
                }

                bestCrossScore = SettlementPlanner.SiteSlopeScore(up, radius, 14f, groundAltitude);
                bestCrossDir = up;
                hasBestCross = true;
                if (bestCrossScore <= SettlementPlanner.MaxSettlementSlope)
                {
                    return up;
                }
            }

            PlanetFrame frame = PlanetFrame.FromUp(up);
            float maxRad = math.min(0.095f, 240f / radius);
            const float stepRad = 0.004f;
            int maxRings = math.max(1, (int)math.floor(maxRad / stepRad));
            for (int ring = 1; ring <= maxRings; ring++)
            {
                float rad = ring * stepRad;
                int samples = math.max(8, ring * 6);
                for (int i = 0; i < samples; i++)
                {
                    float a = i * (2f * math.PI / samples);
                    float3 p = math.normalize(up + (frame.East * math.cos(a) + frame.North * math.sin(a)) * rad);
                    if (dryLand == null || HasDryCross(p, radius, 14f, dryLand))
                    {
                        if (groundAltitude == null)
                        {
                            return p;
                        }

                        float score = SettlementPlanner.SiteSlopeScore(p, radius, 14f, groundAltitude);
                        if (!hasBestCross || score < bestCrossScore)
                        {
                            hasBestCross = true;
                            bestCrossScore = score;
                            bestCrossDir = p;
                        }

                        if (score <= SettlementPlanner.MaxSettlementSlope)
                        {
                            return p;
                        }
                    }
                    else if (!hasDry && dryLand(p))
                    {
                        fallbackDry = p;
                        hasDry = true;
                    }
                }
            }

            return hasBestCross ? bestCrossDir : (hasDry ? fallbackDry : up);
        }

        private static bool HasDryCross(float3 center, float radius, float reachM, Func<float3, bool> dryLand)
        {
            if (!dryLand(center))
            {
                return false;
            }

            PlanetFrame f = PlanetFrame.FromUp(center);
            float d = reachM / radius;
            return dryLand(math.normalize(center + f.East * d)) &&
                   dryLand(math.normalize(center - f.East * d)) &&
                   dryLand(math.normalize(center + f.North * d)) &&
                   dryLand(math.normalize(center - f.North * d));
        }

        private static void AddLobbyLots(List<RunSettlement> settlements, List<RunBuilding> buildings, int region,
            SettlementKind kind, float3 center, float3 roadAxis, float roadWidthM, int count, float radius,
            Func<float3, bool> isLand, Func<float3, float> groundAltitude, ref Pcg32 rng)
        {
            const float setbackM = 2f;
            int index = settlements.Count;
            int first = buildings.Count;
            float3 normal = math.normalize(math.cross(center, roadAxis));
            int rows = (count + 1) / 2;
            for (int k = 0; k < count; k++)
            {
                BuildingKind bk = SettlementPlanner.KindFor(kind, k, ref rng);
                SettlementPlanner.Footprint(bk, ref rng, out float width, out float depth, out int storeys);
                float side = (k & 1) == 0 ? 1f : -1f;
                float along = (k / 2 - (rows - 1) * 0.5f) * SettlementPlanner.LotSpacingM;
                float lateral = side * (roadWidthM * 0.5f + setbackM + depth * 0.5f);
                float3 pos = SettlementPlanner.Offset(center, roadAxis * along + normal * lateral, radius);
                float3 facing = SettlementPlanner.Tangent(pos, -side * normal);

                bool IsLotValid(float3 p, float3 f) =>
                    IsDryBuildingFootprint(p, f, width, depth, radius, isLand, groundAltitude) &&
                    SettlementPlanner.IsFlatFootprint(p, f, width, depth, radius, groundAltitude,
                        SettlementPlanner.MaxSettlementSlope);

                bool valid = IsLotValid(pos, facing) &&
                             !SettlementPlanner.OverlapsBuilding(buildings, first, pos, width, depth, radius);
                if (!valid && !SettlementPlanner.TryFindFlatLotNear(center, roadAxis, normal, roadWidthM, buildings, first,
                    width, depth, radius, 80f, IsLotValid, out pos, out facing))
                {
                    continue;
                }

                buildings.Add(new RunBuilding(index, bk, pos, facing, width, depth, storeys));
            }

            settlements.Add(new RunSettlement(index, region, kind, center, first, buildings.Count - first, SettlementDomain.Land, 0f));
        }
    }
}
