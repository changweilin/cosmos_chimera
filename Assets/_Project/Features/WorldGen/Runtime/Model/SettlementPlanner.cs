using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Cosmimera.GameData;
using Cosmimera.Planet;
using Unity.Mathematics;

namespace Cosmimera.WorldGen
{
    /// <summary>
    /// Lays out the road network and settlements of a run from its region graph.
    /// REQ: docs/design/planet-world.md#道路與建築 (user 2026-11-11: 道路、建築全部遊戲隨機生成).
    /// </summary>
    /// <remarks>
    /// Determinism: one Pcg32(seed, 'S') stream drawn in a fixed order (road wiggles in road order, then settlements in
    /// settlement order). Every random number is drawn whether or not its lot survives the land check, so a land
    /// predicate only removes buildings and never shifts the rest of the layout. Decisions read the region graph and
    /// isLand only, never terrain height (ADR-0007 rule 3); isLand carries the same known float-direction risk as spawns.
    /// Pre: per method. Post: deterministic results per method contract. Side effects: none.
    /// </remarks>
    public static partial class SettlementPlanner
    {
        /// <summary>Bump when any output for the same inputs changes (snapshot tests pin it).</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const int GeneratorVersion = 12;

        /// <summary>Maximum allowed terrain grade (rise/run = 8%) for settlements and building footprints.</summary>
        /// <remarks>Pre: none. Post: constant 0.08f. Side effects: none.</remarks>
        public const float MaxSettlementSlope = 0.08f;

        /// <summary>Minimum planet radius (m) where non-mainland settlements and space stations appear (Planet size+).</summary>
        /// <remarks>Pre: none. Post: constant 960 m. Side effects: none.</remarks>
        public const float PlanetMinRadiusM = 960f;

        /// <summary>Paved width of a main road (m).</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const float MainWidthM = 4f;

        /// <summary>Paved width of a trail (m).</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const float TrailWidthM = 2.5f;

        /// <summary>Spacing between lots on the same side of a road (m); wider than any building, so lots never overlap.</summary>
        /// <remarks>Pre: none. Post: constant > largest building width (7 m). Side effects: none.</remarks>
        public const float LotSpacingM = 9f;

        private const float SegmentM = 7f;
        private const float SetbackM = 2f;
        private const float LairRadiusM = 16f;
        private const int LairPillars = 6;
        private const uint RuinsChancePercent = 50;

        /// <summary>Returns the allowed starting-town kinds for <paramref name="size"/>.</summary>
        /// <remarks>
        /// REQ: docs/design/planet-world.md#道路與建築 — Asteroid: Tribe; Moon: Tribe/Town; Planet: Tribe/Town/City;
        ///      Supergiant: Tribe/Town/City/CityState.
        /// Pre: size is a defined PlanetSize. Post: non-empty array of starting-town kinds. Side effects: none.
        /// </remarks>
        public static SettlementKind[] AllowedTownKinds(PlanetSize size)
        {
            switch (size)
            {
                case PlanetSize.Asteroid:
                    return new[] { SettlementKind.Tribe };
                case PlanetSize.Moon:
                    return new[] { SettlementKind.Tribe, SettlementKind.Town };
                case PlanetSize.Planet:
                    return new[] { SettlementKind.Tribe, SettlementKind.Town, SettlementKind.City };
                case PlanetSize.Supergiant:
                    return new[] { SettlementKind.Tribe, SettlementKind.Town, SettlementKind.City, SettlementKind.CityState };
                default:
                    throw new ArgumentOutOfRangeException(nameof(size), size, "undefined PlanetSize");
            }
        }

        /// <summary>Generates the layout of <paramref name="plan"/>.</summary>
        /// <remarks>
        /// Pre: planet valid and the one plan was generated for; plan non-null; isLand null (all land) or deterministic.
        /// Post: Main and Trail roads form a spanning tree of the region graph: one Main road per consecutive MainRoute
        ///       pair, one Trail from every off-route region to its BFS parent (fewer hops, smallest index). Then up to
        ///       1 + U{0,1} Loop roads between Gabriel neighbours not yet joined whose tree path is ≤ 3 roads (shortest
        ///       first), so each closes a cycle of ≤ 4 roads; neither end is the boss region or a leaf of the tree;
        ///       fewer when fewer candidates exist. Every road vertex is unit, the
        ///       first/last equal the end sites, and Bridge[i] == (isLand != null &amp;&amp; !isLand(Points[i])).
        ///       Settlements: one starting town (Tribe/Town/City/CityState allowed by planet size) centred at
        ///       LandingDirection, one Village per route region strictly between landing and boss, one Lair of 6
        ///       pillars around the boss spawn, and Ruins on about half the off-route regions. Every building satisfies
        ///       isLand; buildings of one settlement do not overlap. A City or CityState town holds one Factory and 30 %
        ///       of Ruins one, where a dry (and flat) 20 × 14 m lot clear of every road exists within 80 m of the centre. Every land
        ///       CityState, Town, Village and Ruins with buildings is ringed by Walls with a Gate at every road crossing
        ///       (settlement-structures.md#城牆). Every inhabited land settlement then gets CropFieldCount(kind) fields
        ///       outside its ring and the planet 6–10 wild ones, fewer where no try fits (planet-world.md#作物田). Same
        ///       inputs → same layout.
        /// Side effects: allocates; calls isLand.
        /// </remarks>
        public static RunLayout Generate(in PlanetConfig planet, RunPlan plan, Func<float3, bool> isLand) =>
            Generate(planet, plan, isLand, null);

        /// <summary>Generates the layout of <paramref name="plan"/> with terrain-aware settlements and roads.</summary>
        /// <remarks>
        /// REQ: planet-world.md#道路與建築 (聚落坡度 ≤ 8%、道路依坡度繞行; 數值暫定).
        /// Pre: as the three-argument overload; groundAltitude null or deterministic (altitude in m of a unit direction),
        ///      free of side effects and safe to call from several threads at once (roads sample it in parallel).
        /// Post: as the three-argument overload, which this equals when groundAltitude is null. Otherwise inhabited
        ///       surface settlements relocate onto the nearest flat land anchor (slope ≤ MaxSettlementSlope) via
        ///       FindFlatAnchor, roads connect to those relocated site anchors and relax sideways along contours to
        ///       lower grade, and building lots that exceed MaxSettlementSlope relocate within the settlement or drop
        ///       without shifting subsequent RNG draws.
        /// Side effects: allocates; calls isLand and groundAltitude (including on thread-pool threads).
        /// </remarks>
        public static RunLayout Generate(in PlanetConfig planet, RunPlan plan, Func<float3, bool> isLand,
            Func<float3, float> groundAltitude)
        {
            Contract.Requires(planet.IsValid, "planet must be valid");
            Contract.Requires(plan != null, "plan must not be null");
            var rng = new Pcg32(plan.Seed, 'S');
            float radius = planet.Radius;
            IReadOnlyList<RunRegion> regions = plan.Regions;
            IReadOnlyList<int> route = plan.MainRoute;
            var onRoute = new HashSet<int>(route);

            float3[] regionSites = null;
            float3 landingAnchor = plan.LandingDirection;
            if (groundAltitude != null)
            {
                regionSites = new float3[regions.Count];
                for (int r = 0; r < regions.Count; r++)
                {
                    regionSites[r] = regions[r].Center;
                }

                landingAnchor = FindFlatAnchor(plan.LandingDirection, radius, 12f, isLand, groundAltitude);
                if (!landingAnchor.Equals(plan.LandingDirection))
                {
                    regionSites[plan.LandingRegion] = landingAnchor;
                }

                for (int i = 1; i + 1 < route.Count; i++)
                {
                    int routeRegion = route[i];
                    regionSites[routeRegion] = FindFlatAnchor(
                        regionSites[routeRegion], radius, 12f, isLand, groundAltitude);
                }
            }

            var roads = new List<RunRoad>();
            for (int i = 0; i + 1 < route.Count; i++)
            {
                roads.Add(Road(RoadClass.Main, route[i], route[i + 1], regions, radius, isLand, ref rng,
                    groundAltitude, plan.Seed, roads.Count, regionSites));
            }

            for (int r = 0; r < regions.Count; r++)
            {
                if (!onRoute.Contains(r))
                {
                    roads.Add(Road(RoadClass.Trail, Parent(regions, r), r, regions, radius, isLand, ref rng,
                        groundAltitude, plan.Seed, roads.Count, regionSites));
                }
            }

            var settlements = new List<RunSettlement>();
            var buildings = new List<RunBuilding>();

            float3 landing = landingAnchor;
            float3 nextFromLanding = regionSites != null ? regionSites[route[1]] : regions[route[1]].Center;
            float3 toNext = Tangent(landing, nextFromLanding);
            SettlementKind townKind = PickTownKind(SizeForRadius(radius), ref rng);
            int townLots = TownLotCount(townKind, ref rng);
            // Factories are sited once every road exists (loops come last), so none lands on a road; see PlaceFactories.
            var factorySites = new List<FactorySite>();
            AddLotsWithDomain(settlements, buildings, plan.LandingRegion, townKind, SettlementDomain.Land, 0f,
                landing, toNext, MainWidthM, townLots, radius, isLand, groundAltitude,
                LotSurfaceRule.DryLandOnly, allowEmpty: true, ref rng,
                townKind == SettlementKind.City || townKind == SettlementKind.CityState ? factorySites : null);

            for (int i = 1; i + 1 < route.Count; i++)
            {
                int routeRegion = route[i];
                float3 site = regionSites != null ? regionSites[routeRegion] : regions[routeRegion].Center;
                float3 nextSite = regionSites != null ? regionSites[route[i + 1]] : regions[route[i + 1]].Center;
                int count = 3 + (int)rng.NextUInt(4);
                AddLotsWithDomain(settlements, buildings, routeRegion, SettlementKind.Village, SettlementDomain.Land, 0f,
                    site, Tangent(site, nextSite), MainWidthM, count, radius, isLand, groundAltitude,
                    LotSurfaceRule.DryLandOnly, allowEmpty: true, ref rng);
            }

            AddLair(settlements, buildings, plan, radius, isLand, groundAltitude, ref rng);

            // Factories and walls draw from their own streams, so the v6 roads, lots and ruins keep every draw.
            var factoryRng = new Pcg32(plan.Seed, 'F');

            for (int r = 0; r < regions.Count; r++)
            {
                if (onRoute.Contains(r) || rng.NextUInt(100) >= RuinsChancePercent)
                {
                    continue;
                }

                float3 rawSite = regions[r].Center;
                float3 site = groundAltitude != null
                    ? FindFlatAnchor(rawSite, radius, 10f, isLand, groundAltitude)
                    : rawSite;
                int parentRegion = Parent(regions, r);
                float3 parentSite = regionSites != null ? regionSites[parentRegion] : regions[parentRegion].Center;
                int count = 1 + (int)rng.NextUInt(4);
                bool ruinedFactory = factoryRng.NextUInt(100) < RuinsFactoryPercent;
                AddLotsWithDomain(settlements, buildings, r, SettlementKind.Ruins, SettlementDomain.Land, 0f,
                    site, Tangent(site, parentSite), TrailWidthM, count, radius, isLand, groundAltitude,
                    LotSurfaceRule.DryLandOnly, allowEmpty: true, ref rng, ruinedFactory ? factorySites : null);
            }

            // REQ: docs/design/settlement-structures.md#交通工具 — loops for vehicles. Drawn last so the tree roads and
            // every settlement keep the exact v2 draws; only the appended loop roads differ.
            int loops = 1 + (int)rng.NextUInt(2);
            foreach ((int a, int b) in LoopCandidates(regions, roads, route[route.Count - 1]))
            {
                if (loops-- == 0)
                {
                    break;
                }

                roads.Add(Road(RoadClass.Loop, a, b, regions, radius, isLand, ref rng, groundAltitude, plan.Seed,
                    roads.Count, regionSites));
            }

            if (radius >= PlanetMinRadiusM)
            {
                AddNonMainlandSettlements(settlements, buildings, plan, radius, isLand, groundAltitude);
            }

            PlaceFactories(factorySites, settlements, buildings, roads, radius, isLand, groundAltitude);
            AddWalls(settlements, buildings, roads, radius, isLand, plan.Seed, plan.LandingDirection, out RunWall[] walls, out RunGate[] gates);
            RunCropField[] crops = PlaceCropFields(settlements, buildings, roads, radius, isLand, groundAltitude, plan.Seed);
            return new RunLayout(roads.ToArray(), settlements.ToArray(), buildings.ToArray(), walls, gates, crops);
        }

        private const int MaxLoopRoads = 4;

        // Neighbour pairs (a < b) not joined by a road whose tree path is short enough, nearest first, ties by (a, b).
        // Never at the boss region or a tree leaf: DungeonPlanner turns every road crossing into a gate, and a loop
        // there would bypass the sealed arena or erase the dead ends that hold treasure (planet-world.md#地表地牢).
        // Pure graph + site geometry: no RNG, so the candidate order never depends on earlier draws.
        private static List<(int, int)> LoopCandidates(IReadOnlyList<RunRegion> regions, List<RunRoad> tree, int boss)
        {
            var adjacent = new List<int>[regions.Count];
            for (int r = 0; r < regions.Count; r++)
            {
                adjacent[r] = new List<int>();
            }

            foreach (RunRoad road in tree)
            {
                adjacent[road.FromRegion].Add(road.ToRegion);
                adjacent[road.ToRegion].Add(road.FromRegion);
            }

            var found = new List<(int a, int b, float dot)>();
            var depth = new int[regions.Count];
            var queue = new Queue<int>();
            for (int a = 0; a < regions.Count; a++)
            {
                for (int i = 0; i < depth.Length; i++)
                {
                    depth[i] = -1;
                }

                depth[a] = 0;
                queue.Enqueue(a);
                while (queue.Count > 0)
                {
                    int at = queue.Dequeue();
                    if (depth[at] == MaxLoopRoads - 1)
                    {
                        continue;
                    }

                    foreach (int n in adjacent[at])
                    {
                        if (depth[n] < 0)
                        {
                            depth[n] = depth[at] + 1;
                            queue.Enqueue(n);
                        }
                    }
                }

                if (a == boss || adjacent[a].Count < 2)
                {
                    continue;
                }

                foreach (int b in regions[a].Neighbors)
                {
                    if (b == boss || adjacent[b].Count < 2)
                    {
                        continue;
                    }

                    // depth 1 = already a road; > 1 within the bound = closes a cycle of depth + 1 roads.
                    if (b > a && depth[b] > 1)
                    {
                        found.Add((a, b, math.dot(regions[a].Center, regions[b].Center)));
                    }
                }
            }

            found.Sort((x, y) => x.dot != y.dot ? y.dot.CompareTo(x.dot) : x.a != y.a ? x.a.CompareTo(y.a) : x.b.CompareTo(y.b));
            return found.ConvertAll(f => (f.a, f.b));
        }

        /// <summary>Order-sensitive FNV-1a digest of the layout's discrete content (no float directions).</summary>
        /// <remarks>
        /// Pre: layout non-null. Post: same layout → same value; covers road classes, ends, vertex counts and bridge flags,
        ///      settlement kinds/regions/counts, building kinds/storeys, wall kinds/heights (cm) and gate count.
        /// Side effects: none.
        /// </remarks>
        public static ulong Hash(RunLayout layout)
        {
            Contract.Requires(layout != null, "layout must not be null");
            ulong h = 14695981039346656037UL;
            Mix(ref h, (ulong)layout.Roads.Count);
            foreach (RunRoad road in layout.Roads)
            {
                Mix(ref h, (ulong)road.Class);
                Mix(ref h, (ulong)road.FromRegion);
                Mix(ref h, (ulong)road.ToRegion);
                Mix(ref h, (ulong)road.Points.Count);
                foreach (bool b in road.Bridge)
                {
                    Mix(ref h, b ? 1UL : 0UL);
                }
            }

            Mix(ref h, (ulong)layout.Settlements.Count);
            foreach (RunSettlement s in layout.Settlements)
            {
                Mix(ref h, (ulong)s.Kind);
                Mix(ref h, (ulong)s.Domain);
                Mix(ref h, (ulong)s.Region);
                Mix(ref h, (ulong)s.BuildingCount);
                Mix(ref h, (ulong)math.round(s.AltitudeM * 100f));
            }

            foreach (RunBuilding b in layout.Buildings)
            {
                Mix(ref h, (ulong)b.Kind);
                Mix(ref h, (ulong)b.Storeys);
                Mix(ref h, (ulong)b.Settlement);
            }

            Mix(ref h, (ulong)layout.Walls.Count);
            foreach (RunWall w in layout.Walls)
            {
                Mix(ref h, (ulong)w.Kind);
                Mix(ref h, (ulong)w.Settlement);
                Mix(ref h, (ulong)math.round(w.HeightM * 100f));
            }

            Mix(ref h, (ulong)layout.Gates.Count);
            foreach (RunGate g in layout.Gates)
            {
                Mix(ref h, (ulong)g.Settlement);
            }

            Mix(ref h, (ulong)layout.CropFields.Count);
            foreach (RunCropField f in layout.CropFields)
            {
                Mix(ref h, (ulong)(f.Settlement + 1));
                Mix(ref h, (ulong)f.Kind);
                Mix(ref h, (ulong)math.round(f.SizeM));
            }

            return h;
        }

        // BFS parent: the smallest-index neighbor one hop closer to landing. Regions' Hops come from RunPlanner's BFS, so
        // such a neighbor exists for every region except landing (which is always on the route).
        private static int Parent(IReadOnlyList<RunRegion> regions, int r)
        {
            int hops = regions[r].Hops;
            foreach (int n in regions[r].Neighbors)
            {
                if (regions[n].Hops == hops - 1)
                {
                    return n;
                }
            }

            throw new ContractException("region " + r + " has no neighbor closer to landing");
        }

        internal static RunRoad Road(RoadClass roadClass, int from, int to, IReadOnlyList<RunRegion> regions, float radius,
            Func<float3, bool> isLand, ref Pcg32 rng, Func<float3, float> ground, ulong seed, int roadIndex,
            IReadOnlyList<float3> siteOverrides = null)
        {
            float3 a = siteOverrides != null ? siteOverrides[from] : regions[from].Center;
            float3 b = siteOverrides != null ? siteOverrides[to] : regions[to].Center;
            float theta = math.acos(math.clamp(math.dot(a, b), -1f, 1f));
            int segments = math.max(2, (int)math.ceil(theta * radius / SegmentM));
            float3 axis = math.normalize(math.cross(a, b));
            // Two sine lobes vanish at both ends, so roads bend gently yet still meet the sites exactly. Amplitudes stay
            // ≤ 12 % of the span: enough to stop roads reading as ruler lines, small enough not to swing into neighbours.
            float a1 = (rng.NextFloat() * 2f - 1f) * 0.08f * theta;
            float a2 = (rng.NextFloat() * 2f - 1f) * 0.04f * theta;
            float sinTheta = math.sin(theta);
            var points = new float3[segments + 1];
            var bridge = new bool[segments + 1];
            for (int i = 0; i <= segments; i++)
            {
                float3 p;
                if (i == 0)
                {
                    p = a;
                }
                else if (i == segments)
                {
                    p = b;
                }
                else
                {
                    float t = (float)i / segments;
                    float3 arc = (math.sin((1f - t) * theta) * a + math.sin(t * theta) * b) / sinTheta;
                    float side = a1 * math.sin(math.PI * t) + a2 * math.sin(2f * math.PI * t);
                    p = math.normalize(arc + axis * side);
                }

                points[i] = p;
            }

            if (ground != null)
            {
                FollowTerrain(points, roadClass, theta * radius, radius, ground, seed, roadIndex);
            }

            for (int i = 0; i <= segments; i++)
            {
                bridge[i] = isLand != null && !isLand(points[i]);
            }

            return new RunRoad(roadClass, from, to, roadClass == RoadClass.Main ? MainWidthM : TrailWidthM, points, bridge);
        }

        // REQ: planet-world.md#道路與建築 (道路依坡度繞行; 數值暫定).
        private const int RelaxSteps = 32;
        // Lattice pitch of the per-vertex height spline; finer than the shortest terrain wavelength that matters for
        // grade (top fBm octave ≈ 31 m at R = 320) and equal to the v11 central-difference probe.
        private const float RelaxNodeM = 1.5f;
        private const float RelaxStepCapM = 1.5f;
        private const float RelaxRate = 70f;
        private const float GradeWeight = 1f;
        private const float BendWeight = 0.004f;
        private const float AnchorWeight = 0.00012f;
        private const float SeaWeight = 0.08f;
        private const float MaxShiftM = 36f;
        private const float MaxShiftShare = 0.18f;
        private const float MainPinM = 40f;
        private const float TrailPinM = 24f;
        // Below this a road's per-step sampling is cheaper than handing it to the thread pool.
        private const int ParallelMinVertices = 32;

        // Bends a road round hills instead of over them: lateral offsets x_i (m) along each vertex's own sideways axis
        // minimise Σ grade² + bend·(Δ²x)² + anchor·x² + sea·depth², by gradient steps on a sampled height spline.
        // A separate stream ('MEAN', road index) seeds a small meander first, so tree roads and settlements keep their
        // v4 draws.
        private static void FollowTerrain(float3[] points, RoadClass roadClass, float spanM, float radius,
            Func<float3, float> ground, ulong seed, int roadIndex)
        {
            int n = points.Length;
            if (n < 3)
            {
                return;
            }

            var sideAxis = new float3[n];
            var weight = new float[n];
            var x = new float[n];
            var h = new float[n];
            var slope = new float[n];
            var grad = new float[n];
            float pinM = roadClass == RoadClass.Main ? MainPinM : TrailPinM;
            float maxShift = math.min(MaxShiftM, MaxShiftShare * spanM);
            float segM = spanM / (n - 1);
            for (int i = 0; i < n; i++)
            {
                float3 ahead = points[math.min(i + 1, n - 1)] - points[math.max(i - 1, 0)];
                sideAxis[i] = math.normalize(math.cross(points[i], ahead));
                float fromEnd = math.min(i, n - 1 - i) * segM;
                weight[i] = math.smoothstep(pinM, pinM + 20f, fromEnd);
            }

            // Natural meander: two short wavelengths (40–90 m) on top of the planner's two long lobes.
            var meander = new Pcg32(seed ^ 0x4D45414EUL, (ulong)roadIndex);
            float amp = math.min(6f, 0.03f * spanM);
            float w1 = spanM / (40f + meander.NextFloat() * 50f);
            float w2 = spanM / (25f + meander.NextFloat() * 30f);
            float p1 = meander.NextFloat() * math.PI * 2f;
            float p2 = meander.NextFloat() * math.PI * 2f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)(n - 1);
                x[i] = amp * (0.7f * math.sin(t * w1 * math.PI * 2f + p1) + 0.3f * math.sin(t * w2 * math.PI * 2f + p2)) * weight[i];
            }

            // v12: each vertex samples the ground on a fixed lateral lattice (RelaxNodeM) and relaxes on its Catmull-Rom
            // spline, so the 32 steps reuse the few nodes the offset actually passes (≈ 8–15 queries instead of 96)
            // and the slope is the spline's exact derivative. The spline is C¹ in x, so the cost stays continuous and
            // millimetre height changes still move vertices millimetres. Lattice nodes are filled lazily; each vertex
            // owns its row, so the parallel sampling below writes disjoint memory and is thread-count independent.
            int halfNodes = (int)math.ceil(maxShift / RelaxNodeM) + 3;
            int rowNodes = 2 * halfNodes + 1;
            var lattice = new float[n * rowNodes];
            var filled = new bool[n * rowNodes];

            float Node(int i, int k)
            {
                int at = i * rowNodes + k + halfNodes;
                if (!filled[at])
                {
                    lattice[at] = ground(At(points[i], sideAxis[i], k * RelaxNodeM, radius));
                    filled[at] = true;
                }

                return lattice[at];
            }

            void SampleVertex(int i)
            {
                if (weight[i] <= 0f)
                {
                    // Pinned vertices never move (x stays 0), so their height is the lattice origin itself.
                    h[i] = Node(i, 0);
                    slope[i] = 0f;
                    return;
                }

                float t = x[i] / RelaxNodeM;
                int k0 = (int)math.floor(t);
                float f = t - k0;
                float p0 = Node(i, k0 - 1);
                float p1 = Node(i, k0);
                float p2 = Node(i, k0 + 1);
                float p3 = Node(i, k0 + 2);
                float c1 = p2 - p0;
                float c2 = 2f * p0 - 5f * p1 + 4f * p2 - p3;
                float c3 = -p0 + 3f * p1 - 3f * p2 + p3;
                h[i] = p1 + 0.5f * f * (c1 + f * (c2 + f * c3));
                slope[i] = 0.5f * (c1 + f * (2f * c2 + f * 3f * c3)) / RelaxNodeM;
            }

            Action<int> sampleVertex = SampleVertex;
            bool parallel = n >= ParallelMinVertices && Environment.ProcessorCount > 1;
            for (int step = 0; step < RelaxSteps; step++)
            {
                if (parallel)
                {
                    Parallel.For(0, n, sampleVertex);
                }
                else
                {
                    for (int i = 0; i < n; i++)
                    {
                        SampleVertex(i);
                    }
                }

                for (int i = 1; i < n - 1; i++)
                {
                    // d/dx_i of the grades of the two segments that share vertex i.
                    float g = 2f * GradeWeight / (segM * segM) * ((h[i] - h[i - 1]) - (h[i + 1] - h[i])) * slope[i];
                    g += 2f * BendWeight * (Bend(x, i - 1) - 2f * Bend(x, i) + Bend(x, i + 1));
                    g += 2f * AnchorWeight * x[i];
                    g -= 2f * SeaWeight * math.max(0f, -h[i]) * slope[i];
                    grad[i] = g;
                }

                // Jacobi update: every vertex moves on the same snapshot, so the result does not depend on scan order.
                for (int i = 1; i < n - 1; i++)
                {
                    float move = math.clamp(-RelaxRate * grad[i], -RelaxStepCapM, RelaxStepCapM) * weight[i];
                    x[i] = math.clamp(x[i] + move, -maxShift, maxShift);
                }
            }

            for (int i = 1; i < n - 1; i++)
            {
                points[i] = At(points[i], sideAxis[i], x[i], radius);
            }
        }

        // Second difference of the offsets; zero past either end (the ends never move).
        private static float Bend(float[] x, int i)
        {
            if (i <= 0 || i >= x.Length - 1)
            {
                return 0f;
            }

            return x[i - 1] - 2f * x[i] + x[i + 1];
        }

        private static float3 At(float3 point, float3 side, float offsetM, float radius) =>
            math.normalize(point + side * (offsetM / radius));

        /// <summary>Returns the steepest rise/run slope around <paramref name="dir"/> over <paramref name="probeM"/>.</summary>
        /// <remarks>
        /// Pre: dir finite and non-zero; radius &gt; 0; probeM &gt; 0.
        /// Post: 0 when groundAltitude is null; otherwise &gt;= 0, max |h(offset) - h(dir)| / probeM across the 4 cardinal offsets.
        /// Side effects: invokes groundAltitude if non-null.
        /// </remarks>
        public static float MaxSlopeAt(float3 dir, float radius, float probeM, Func<float3, float> groundAltitude)
        {
            Contract.Requires(math.all(math.isfinite(dir)) && math.lengthsq(dir) > 0f, "dir must be finite and non-zero");
            Contract.Requires(math.isfinite(radius) && radius > 0f, "radius must be > 0");
            Contract.Requires(math.isfinite(probeM) && probeM > 0f, "probeM must be > 0");
            if (groundAltitude == null)
            {
                return 0f;
            }

            float3 up = math.normalize(dir);
            PlanetFrame f = PlanetFrame.FromUp(up);
            float centerH = groundAltitude(up);
            float worst = 0f;
            for (int k = 0; k < 4; k++)
            {
                float3 offset = k == 0 ? f.East : k == 1 ? -f.East : k == 2 ? f.North : -f.North;
                float3 sample = Offset(up, offset * probeM, radius);
                worst = math.max(worst, math.abs(groundAltitude(sample) - centerH) / probeM);
            }

            return worst;
        }

        /// <summary>True when a settlement site centred at <paramref name="center"/> sits within <paramref name="maxSlope"/>.</summary>
        /// <remarks>
        /// REQ: planet-world.md#道路與建築 (聚落坡度 ≤ 8%).
        /// Pre: center finite and non-zero; radius &gt; 0; reachM &gt; 0; maxSlope finite and &gt;= 0.
        /// Post: true when groundAltitude is null, or when centre slope, 4 cardinal chord slopes at reachM, and local
        ///       slopes at those 4 cardinal points are all &lt;= maxSlope.
        /// Side effects: invokes groundAltitude if non-null.
        /// </remarks>
        public static bool IsFlatSite(float3 center, float radius, float reachM, Func<float3, float> groundAltitude,
            float maxSlope = MaxSettlementSlope)
        {
            Contract.Requires(math.all(math.isfinite(center)) && math.lengthsq(center) > 0f,
                "center must be finite and non-zero");
            Contract.Requires(math.isfinite(radius) && radius > 0f, "radius must be > 0");
            Contract.Requires(math.isfinite(reachM) && reachM > 0f, "reachM must be > 0");
            Contract.Requires(math.isfinite(maxSlope) && maxSlope >= 0f, "maxSlope must be finite and >= 0");
            if (groundAltitude == null)
            {
                return true;
            }

            return SiteSlopeScore(math.normalize(center), radius, reachM, groundAltitude) <= maxSlope;
        }

        /// <summary>True when a building footprint centred at <paramref name="pos"/> sits within <paramref name="maxSlope"/>.</summary>
        /// <remarks>
        /// REQ: planet-world.md#道路與建築 (聚落坡度 ≤ 8%).
        /// Pre: pos and facing finite and non-zero (facing not collinear with pos); widthM &gt; 0; depthM &gt; 0; radius &gt; 0; maxSlope &gt;= 0.
        /// Post: true when groundAltitude is null, or when centre slope (3 m probe), 4 corner-to-centre chord slopes,
        ///       and all 4 perimeter edge slopes are &lt;= maxSlope.
        /// Side effects: invokes groundAltitude if non-null.
        /// </remarks>
        public static bool IsFlatFootprint(float3 pos, float3 facing, float widthM, float depthM, float radius,
            Func<float3, float> groundAltitude, float maxSlope = MaxSettlementSlope)
        {
            Contract.Requires(math.all(math.isfinite(pos)) && math.lengthsq(pos) > 0f, "pos must be finite and non-zero");
            Contract.Requires(math.all(math.isfinite(facing)) && math.lengthsq(facing) > 0f, "facing must be finite and non-zero");
            Contract.Requires(math.isfinite(widthM) && widthM > 0f && math.isfinite(depthM) && depthM > 0f,
                "dimensions must be > 0");
            Contract.Requires(math.isfinite(radius) && radius > 0f, "radius must be > 0");
            Contract.Requires(math.isfinite(maxSlope) && maxSlope >= 0f, "maxSlope must be finite and >= 0");
            float3 up = math.normalize(pos);
            float3 tanFacing = facing - up * math.dot(facing, up);
            Contract.Requires(math.lengthsq(tanFacing) > 1e-10f, "facing must have a tangential component");
            if (groundAltitude == null)
            {
                return true;
            }

            if (MaxSlopeAt(up, radius, 3f, groundAltitude) > maxSlope)
            {
                return false;
            }

            float3 fwd = math.normalize(tanFacing);
            float3 across = math.normalize(math.cross(up, fwd));
            float hw = widthM * 0.5f;
            float hd = depthM * 0.5f;
            float centerH = groundAltitude(up);
            float halfDiag = 0.5f * math.sqrt(widthM * widthM + depthM * depthM);

            float h0 = groundAltitude(Offset(up, across * hw + fwd * hd, radius));
            float h1 = groundAltitude(Offset(up, -across * hw + fwd * hd, radius));
            float h2 = groundAltitude(Offset(up, -across * hw - fwd * hd, radius));
            float h3 = groundAltitude(Offset(up, across * hw - fwd * hd, radius));

            if (math.abs(h0 - centerH) / halfDiag > maxSlope ||
                math.abs(h1 - centerH) / halfDiag > maxSlope ||
                math.abs(h2 - centerH) / halfDiag > maxSlope ||
                math.abs(h3 - centerH) / halfDiag > maxSlope)
            {
                return false;
            }

            if (math.abs(h1 - h0) / widthM > maxSlope ||
                math.abs(h2 - h1) / depthM > maxSlope ||
                math.abs(h3 - h2) / widthM > maxSlope ||
                math.abs(h0 - h3) / depthM > maxSlope)
            {
                return false;
            }

            return true;
        }

        internal static float SiteSlopeScore(float3 up, float radius, float reachM, Func<float3, float> groundAltitude)
        {
            float centerH = groundAltitude(up);
            float worst = MaxSlopeAt(up, radius, 4f, groundAltitude);
            PlanetFrame f = PlanetFrame.FromUp(up);
            for (int k = 0; k < 4; k++)
            {
                float3 offset = k == 0 ? f.East : k == 1 ? -f.East : k == 2 ? f.North : -f.North;
                float3 p = Offset(up, offset * reachM, radius);
                worst = math.max(worst, math.abs(groundAltitude(p) - centerH) / reachM);
                worst = math.max(worst, MaxSlopeAt(p, radius, 4f, groundAltitude));
            }

            return worst;
        }

        internal static float3 FindFlatAnchor(float3 site, float radius, float reachM,
            Func<float3, bool> surfacePredicate, Func<float3, float> groundAltitude)
        {
            if (groundAltitude == null)
            {
                return site;
            }

            float3 up = math.normalize(site);
            float3 bestDir = up;
            float bestScore = float.PositiveInfinity;
            bool hasValid = false;

            if (surfacePredicate == null || surfacePredicate(up))
            {
                bestScore = SiteSlopeScore(up, radius, reachM, groundAltitude);
                hasValid = true;
                if (bestScore <= MaxSettlementSlope)
                {
                    return site;
                }
            }

            PlanetFrame f = PlanetFrame.FromUp(up);
            float maxDist = math.min(240f, radius * 0.35f);
            float distM = 8f;
            while (distM <= maxDist + 1e-3f)
            {
                int ring = math.max(1, (int)math.round(distM / 8f));
                int samples = math.max(8, ring * 6);
                for (int i = 0; i < samples; i++)
                {
                    float a = i * (2f * math.PI / samples);
                    float3 cand = Offset(up, (f.East * math.cos(a) + f.North * math.sin(a)) * distM, radius);
                    if (surfacePredicate != null && !surfacePredicate(cand))
                    {
                        continue;
                    }

                    float score = SiteSlopeScore(cand, radius, reachM, groundAltitude);
                    if (!hasValid || score < bestScore)
                    {
                        hasValid = true;
                        bestScore = score;
                        bestDir = cand;
                    }

                    if (score <= MaxSettlementSlope)
                    {
                        return cand;
                    }
                }

                distM += distM < 80f ? 8f : 16f;
            }

            return hasValid ? bestDir : up;
        }

        internal static bool OverlapsBuilding(List<RunBuilding> buildings, int first, float3 pos, float width,
            float depth, float radius)
        {
            float rNew = 0.5f * math.sqrt(width * width + depth * depth);
            for (int i = first; i < buildings.Count; i++)
            {
                RunBuilding b = buildings[i];
                float rOld = 0.5f * math.sqrt(b.WidthM * b.WidthM + b.DepthM * b.DepthM);
                if (math.distance(pos, b.Direction) * radius < rNew + rOld + 1.5f)
                {
                    return true;
                }
            }

            return false;
        }

        internal static bool TryFindFlatLotNear(float3 center, float3 roadAxis, float3 normal, float roadWidthM,
            List<RunBuilding> buildings, int first, float width, float depth, float radius, float maxDistM,
            Func<float3, float3, bool> isLotValid, out float3 foundPos, out float3 foundFacing)
        {
            for (float distM = 10f; distM <= maxDistM; distM += 4f)
            {
                int samples = math.max(12, (int)math.ceil(distM * 0.8f));
                for (int s = 0; s < samples; s++)
                {
                    float a = s * (2f * math.PI / samples);
                    float alongM = math.cos(a) * distM;
                    float lateralM = math.sin(a) * distM;
                    // Keep buildings clear of the road ribbon through the centre.
                    if (math.abs(lateralM) < roadWidthM * 0.5f + depth * 0.5f + 1.5f)
                    {
                        continue;
                    }

                    float3 cand = Offset(center, roadAxis * alongM + normal * lateralM, radius);
                    float3 facing = Tangent(cand, lateralM >= 0f ? -normal : normal);
                    if (!isLotValid(cand, facing))
                    {
                        continue;
                    }

                    if (!OverlapsBuilding(buildings, first, cand, width, depth, radius))
                    {
                        foundPos = cand;
                        foundFacing = facing;
                        return true;
                    }
                }
            }

            foundPos = default;
            foundFacing = default;
            return false;
        }

        private enum LotSurfaceRule
        {
            DryLandOnly,
            DeepSeaOnly,
            AirborneAny,
        }

        // Lots line both sides of a road through the centre: even lots on one side, odd on the other, centred on it.
        private static bool AddLotsWithDomain(List<RunSettlement> settlements, List<RunBuilding> buildings, int region,
            SettlementKind kind, SettlementDomain domain, float altitudeM, float3 center, float3 roadAxis,
            float roadWidthM, int count, float radius, Func<float3, bool> isLand, Func<float3, float> groundAltitude,
            LotSurfaceRule surfaceRule, bool allowEmpty, ref Pcg32 rng, List<FactorySite> factorySites = null)
        {
            int index = settlements.Count;
            int first = buildings.Count;
            float3 normal = math.normalize(math.cross(center, roadAxis));
            int rows = (count + 1) / 2;
            List<RunBuilding> relocated = null;
            for (int k = 0; k < count; k++)
            {
                BuildingKind bk = KindFor(kind, k, ref rng);
                Footprint(bk, ref rng, out float width, out float depth, out int storeys);
                float side = (k & 1) == 0 ? 1f : -1f;
                float along = (k / 2 - (rows - 1) * 0.5f) * LotSpacingM;
                float lateral = side * (roadWidthM * 0.5f + SetbackM + depth * 0.5f);
                float3 pos = Offset(center, roadAxis * along + normal * lateral, radius);
                float3 facing = Tangent(pos, -side * normal);

                bool IsLotValid(float3 p, float3 f)
                {
                    if (isLand != null)
                    {
                        if (surfaceRule == LotSurfaceRule.DryLandOnly && !IsDryFootprint(p, f, width, depth, radius, isLand))
                        {
                            return false;
                        }

                        if (surfaceRule == LotSurfaceRule.DeepSeaOnly && isLand(p))
                        {
                            return false;
                        }
                    }

                    if (groundAltitude != null && surfaceRule != LotSurfaceRule.AirborneAny &&
                        !IsFlatFootprint(p, f, width, depth, radius, groundAltitude, MaxSettlementSlope))
                    {
                        return false;
                    }

                    return true;
                }

                bool wasRelocated = false;
                if (!IsLotValid(pos, facing) ||
                    (relocated != null && OverlapsBuilding(relocated, 0, pos, width, depth, radius)))
                {
                    if (groundAltitude == null || surfaceRule == LotSurfaceRule.AirborneAny ||
                        !TryFindFlatLotNear(center, roadAxis, normal, roadWidthM, buildings, first,
                            width, depth, radius, 60f, IsLotValid, out pos, out facing))
                    {
                        continue;
                    }

                    wasRelocated = true;
                }

                var placed = new RunBuilding(index, bk, pos, facing, width, depth, storeys);
                buildings.Add(placed);
                if (wasRelocated)
                {
                    relocated ??= new List<RunBuilding>();
                    relocated.Add(placed);
                }
            }

            int built = buildings.Count - first;
            if (!allowEmpty && built == 0)
            {
                return false;
            }

            settlements.Add(new RunSettlement(index, region, kind, center, first, built, domain, altitudeM));
            factorySites?.Add(new FactorySite(index, center, roadAxis, normal, roadWidthM));
            return true;
        }

        internal static bool IsDryFootprint(float3 pos, float3 facing, float widthM, float depthM, float radius,
            Func<float3, bool> isLand)
        {
            if (isLand == null)
            {
                return true;
            }

            if (!isLand(pos))
            {
                return false;
            }

            float3 across = math.normalize(math.cross(pos, facing));
            float hw = widthM * 0.5f;
            float hd = depthM * 0.5f;
            for (int c = 0; c < 4; c++)
            {
                float sx = (c & 1) == 0 ? hw : -hw;
                float sz = (c & 2) == 0 ? hd : -hd;
                float3 corner = Offset(pos, across * sx + facing * sz, radius);
                if (!isLand(corner))
                {
                    return false;
                }
            }

            return true;
        }

        // Places smaller non-mainland settlements (SkyTribe, DeepSeaCity, IslandSettlement) on Planet+ (R >= 960 m)
        // using an independent RNG stream ('O') so mainland roads, towns and ruins stay unaffected.
        private static void AddNonMainlandSettlements(List<RunSettlement> settlements, List<RunBuilding> buildings,
            RunPlan plan, float radius, Func<float3, bool> isLand, Func<float3, float> groundAltitude)
        {
            var rng = new Pcg32(plan.Seed, 'O');
            IReadOnlyList<RunRegion> regions = plan.Regions;

            // 1. SkyTribe: floats inside [0.25 R, 0.85 R], strictly <= 1.0 R stratosphere ceiling.
            int skyRegion = PickNonLandingRegion(regions, plan.LandingRegion, plan.BossRegion, ref rng);
            float3 skySite = regions[skyRegion].Center;
            float skyAltM = math.round(math.lerp(radius * 0.25f, radius * 0.85f, rng.NextFloat()));
            int skyLots = 2 + (int)rng.NextUInt(2);
            AddLotsWithDomain(settlements, buildings, skyRegion, SettlementKind.SkyTribe, SettlementDomain.SkyIsland,
                skyAltM, skySite, RandomAxis(skySite, ref rng), TrailWidthM, skyLots, radius, isLand, groundAltitude,
                LotSurfaceRule.AirborneAny, allowEmpty: false, ref rng);

            if (isLand == null)
            {
                return;
            }

            // 2. DeepSeaCity: anchored on ocean seafloor (> 1 m depth), reachable via Dive.
            if (TryFindOceanSite(settlements, regions, radius, isLand, groundAltitude, ref rng, out float3 seaSite, out int seaRegion))
            {
                float seaDepthM = 12f + (int)rng.NextUInt(13);
                int seaLots = 3 + (int)rng.NextUInt(2);
                AddLotsWithDomain(settlements, buildings, seaRegion, SettlementKind.DeepSeaCity, SettlementDomain.DeepSea,
                    -seaDepthM, seaSite, RandomAxis(seaSite, ref rng), TrailWidthM, seaLots, radius, isLand, groundAltitude,
                    LotSurfaceRule.DeepSeaOnly, allowEmpty: false, ref rng);
            }

            // 3. IslandSettlement: land site separated from starting town by sea, reachable via Swim or Dive.
            if (TryFindIslandSite(settlements, regions, plan.LandingDirection, radius, isLand, groundAltitude, ref rng,
                out float3 islandSite, out int islandRegion))
            {
                int islandLots = 2 + (int)rng.NextUInt(2);
                AddLotsWithDomain(settlements, buildings, islandRegion, SettlementKind.IslandSettlement,
                    SettlementDomain.Island, 0f, islandSite, RandomAxis(islandSite, ref rng), TrailWidthM, islandLots,
                    radius, isLand, groundAltitude, LotSurfaceRule.DryLandOnly, allowEmpty: false, ref rng);
            }
        }

        private static int PickNonLandingRegion(IReadOnlyList<RunRegion> regions, int landingRegion, int bossRegion,
            ref Pcg32 rng)
        {
            if (regions.Count <= 1) return landingRegion;
            int start = (int)rng.NextUInt((uint)regions.Count);
            for (int offset = 0; offset < regions.Count; offset++)
            {
                int r = (start + offset) % regions.Count;
                if (r != landingRegion && r != bossRegion) return r;
            }

            return (landingRegion + 1) % regions.Count;
        }

        private static bool TryFindOceanSite(List<RunSettlement> settlements, IReadOnlyList<RunRegion> regions, float radius,
            Func<float3, bool> isLand, Func<float3, float> groundAltitude, ref Pcg32 rng, out float3 site, out int region)
        {
            bool IsDeepWater(float3 d) => !isLand(d) && (groundAltitude == null || groundAltitude(d) <= -1f);
            float3 fallback = float3.zero;
            bool hasFallback = false;
            float3 bestCrossSite = float3.zero;
            float bestCrossScore = float.PositiveInfinity;
            bool hasCrossFallback = false;
            for (int attempt = 0; attempt < 64; attempt++)
            {
                float3 p = SampleSphere(ref rng);
                if (!IsDeepWater(p) || HasSurfaceSettlementNear(settlements, p, radius, 48f))
                {
                    continue;
                }

                if (!hasFallback)
                {
                    fallback = p;
                    hasFallback = true;
                }

                PlanetFrame f = PlanetFrame.FromUp(p);
                if (IsDeepWater(Offset(p, f.East * 24f, radius)) &&
                    IsDeepWater(Offset(p, -f.East * 24f, radius)) &&
                    IsDeepWater(Offset(p, f.North * 24f, radius)) &&
                    IsDeepWater(Offset(p, -f.North * 24f, radius)))
                {
                    if (groundAltitude == null)
                    {
                        site = p;
                        region = NearestRegion(regions, p);
                        return true;
                    }

                    float score = SiteSlopeScore(p, radius, 12f, groundAltitude);
                    if (score <= MaxSettlementSlope)
                    {
                        site = p;
                        region = NearestRegion(regions, p);
                        return true;
                    }

                    if (!hasCrossFallback || score < bestCrossScore)
                    {
                        hasCrossFallback = true;
                        bestCrossScore = score;
                        bestCrossSite = p;
                    }
                }
            }

            if (hasCrossFallback)
            {
                site = bestCrossSite;
                region = NearestRegion(regions, bestCrossSite);
                return true;
            }

            if (hasFallback)
            {
                site = fallback;
                region = NearestRegion(regions, fallback);
                return true;
            }

            site = float3.zero;
            region = 0;
            return false;
        }

        private static bool TryFindIslandSite(List<RunSettlement> settlements, IReadOnlyList<RunRegion> regions,
            float3 landingDir, float radius, Func<float3, bool> isLand, Func<float3, float> groundAltitude,
            ref Pcg32 rng, out float3 site, out int region)
        {
            float3 bestIsland = float3.zero;
            float bestScore = float.PositiveInfinity;
            bool hasFallback = false;
            for (int attempt = 0; attempt < 64; attempt++)
            {
                float3 p = SampleSphere(ref rng);
                if (!isLand(p) || HasSurfaceSettlementNear(settlements, p, radius, 45f))
                {
                    continue;
                }

                bool separatedByWater = false;
                for (int step = 1; step <= 3 && !separatedByWater; step++)
                {
                    float t = step * 0.25f;
                    float3 blended = math.lerp(landingDir, p, t);
                    if (math.lengthsq(blended) <= 1e-6f)
                    {
                        continue;
                    }

                    float3 arc = math.normalize(blended);
                    if (!isLand(arc))
                    {
                        separatedByWater = true;
                    }
                }

                if (separatedByWater)
                {
                    if (groundAltitude == null)
                    {
                        site = p;
                        region = NearestRegion(regions, p);
                        return true;
                    }

                    float score = SiteSlopeScore(p, radius, 12f, groundAltitude);
                    if (score <= MaxSettlementSlope)
                    {
                        site = p;
                        region = NearestRegion(regions, p);
                        return true;
                    }

                    if (!hasFallback || score < bestScore)
                    {
                        hasFallback = true;
                        bestScore = score;
                        bestIsland = p;
                    }
                }
            }

            if (hasFallback)
            {
                site = bestIsland;
                region = NearestRegion(regions, bestIsland);
                return true;
            }

            site = float3.zero;
            region = 0;
            return false;
        }

        private static bool HasSurfaceSettlementNear(List<RunSettlement> settlements, float3 p, float radius, float minGapM)
        {
            float maxDist2 = (minGapM / radius) * (minGapM / radius);
            for (int i = 0; i < settlements.Count; i++)
            {
                RunSettlement s = settlements[i];
                if (s.Domain == SettlementDomain.SkyIsland) continue;
                if (math.distancesq(s.Center, p) < maxDist2) return true;
            }

            return false;
        }

        private static int NearestRegion(IReadOnlyList<RunRegion> regions, float3 dir)
        {
            int best = 0;
            float bestDot = float.MinValue;
            for (int i = 0; i < regions.Count; i++)
            {
                float d = math.dot(regions[i].Center, dir);
                if (d > bestDot)
                {
                    bestDot = d;
                    best = i;
                }
            }

            return best;
        }

        private static float3 SampleSphere(ref Pcg32 rng)
        {
            float z = rng.NextFloat() * 2f - 1f;
            float phi = rng.NextFloat() * 2f * math.PI;
            float r = math.sqrt(math.max(0f, 1f - z * z));
            return math.normalize(new float3(r * math.cos(phi), z, r * math.sin(phi)));
        }

        private static float3 RandomAxis(float3 up, ref Pcg32 rng)
        {
            PlanetFrame f = PlanetFrame.FromUp(up);
            float ang = rng.NextFloat() * 2f * math.PI;
            return math.normalize(f.East * math.cos(ang) + f.North * math.sin(ang));
        }

        private static void AddLair(List<RunSettlement> settlements, List<RunBuilding> buildings, RunPlan plan, float radius,
            Func<float3, bool> isLand, Func<float3, float> groundAltitude, ref Pcg32 rng)
        {
            float3 center = plan.LandingDirection;
            foreach (RunSpawn s in plan.Spawns)
            {
                if (s.Role == SpawnRole.Boss)
                {
                    center = s.Direction;
                }
            }

            int index = settlements.Count;
            int first = buildings.Count;
            PlanetFrame frame = PlanetFrame.FromUp(center);
            float phase = rng.NextFloat() * 2f * math.PI;
            for (int k = 0; k < LairPillars; k++)
            {
                int storeys = 2 + (int)rng.NextUInt(3);
                float angle = phase + k * (2f * math.PI / LairPillars);
                float3 radial = frame.East * math.cos(angle) + frame.North * math.sin(angle);
                float3 pos = Offset(center, radial * LairRadiusM, radius);
                float3 facing = Tangent(pos, -radial);
                if (isLand != null && !isLand(pos))
                {
                    continue;
                }

                if (groundAltitude != null &&
                    !IsFlatFootprint(pos, facing, 1.2f, 1.2f, radius, groundAltitude, MaxSettlementSlope))
                {
                    continue;
                }

                buildings.Add(new RunBuilding(index, BuildingKind.Pillar, pos, facing, 1.2f, 1.2f, storeys));
            }

            settlements.Add(new RunSettlement(index, plan.BossRegion, SettlementKind.Lair, center, first, buildings.Count - first));
        }

        private static PlanetSize SizeForRadius(float radius)
        {
            if (radius <= 480f) return PlanetSize.Asteroid;
            if (radius <= 800f) return PlanetSize.Moon;
            if (radius <= 1120f) return PlanetSize.Planet;
            return PlanetSize.Supergiant;
        }

        private static SettlementKind PickTownKind(PlanetSize size, ref Pcg32 rng)
        {
            SettlementKind[] allowed = AllowedTownKinds(size);
            return allowed[(int)rng.NextUInt((uint)allowed.Length)];
        }

        internal static int TownLotCount(SettlementKind kind, ref Pcg32 rng)
        {
            switch (kind)
            {
                case SettlementKind.Tribe:
                    return 4 + (int)rng.NextUInt(2); // 4-5
                case SettlementKind.Town:
                    return 6 + (int)rng.NextUInt(3); // 6-8
                case SettlementKind.City:
                    return 9 + (int)rng.NextUInt(4); // 9-12
                case SettlementKind.CityState:
                    return 13 + (int)rng.NextUInt(4); // 13-16
                default:
                    throw new ArgumentOutOfRangeException(nameof(kind), kind, "not a starting town kind");
            }
        }

        internal static BuildingKind KindFor(SettlementKind kind, int lot, ref Pcg32 rng)
        {
            uint roll = rng.NextUInt(100);
            switch (kind)
            {
                case SettlementKind.Tribe:
                    return lot == 0 ? BuildingKind.Hall : roll < 60 ? BuildingKind.Tent : BuildingKind.House;
                case SettlementKind.Town:
                    return lot == 0 ? BuildingKind.Hall : roll < 25 ? BuildingKind.Tower : BuildingKind.House;
                case SettlementKind.City:
                    if (lot == 0) return BuildingKind.Hall;
                    if (lot == 1) return BuildingKind.Tower;
                    return roll < 40 ? BuildingKind.Tower : BuildingKind.House;
                case SettlementKind.CityState:
                    if (lot == 0 || lot == 1) return BuildingKind.Hall;
                    if (lot == 2) return BuildingKind.Tower;
                    return roll < 50 ? BuildingKind.Tower : BuildingKind.House;
                case SettlementKind.Village:
                    return lot == 0 ? BuildingKind.Hall : roll < 20 ? BuildingKind.Tower : BuildingKind.House;
                case SettlementKind.IslandSettlement:
                    return lot == 0 ? BuildingKind.Hall : BuildingKind.House;
                case SettlementKind.SkyTribe:
                    return lot == 0 ? BuildingKind.Hall : roll < 50 ? BuildingKind.Tent : BuildingKind.Tower;
                case SettlementKind.DeepSeaCity:
                    return lot == 0 ? BuildingKind.Hall : roll < 45 ? BuildingKind.Tower : BuildingKind.House;
                default:
                    return roll < 50 ? BuildingKind.Tower : BuildingKind.House;
            }
        }

        // Sizes are human scale in metres, independent of planet radius (doors do not grow with the planet).
        internal static void Footprint(BuildingKind kind, ref Pcg32 rng, out float width, out float depth, out int storeys)
        {
            uint a = rng.NextUInt(3);
            uint b = rng.NextUInt(3);
            switch (kind)
            {
                case BuildingKind.Tent:
                    width = 3f;
                    depth = 3f;
                    storeys = 1;
                    break;
                case BuildingKind.Hall:
                    width = 7f;
                    depth = 6f;
                    storeys = 2;
                    break;
                case BuildingKind.Tower:
                    width = 3f;
                    depth = 3f;
                    storeys = 3 + (int)a;
                    break;
                case BuildingKind.Factory:
                    width = FactoryWidthM;
                    depth = FactoryDepthM;
                    storeys = FactoryStoreys;
                    break;
                default:
                    width = 4f + a;
                    depth = 4f + (b & 1u);
                    storeys = 1 + (int)(b >> 1);
                    break;
            }
        }

        // Unit tangent at p along v's tangential part (toward v along the great circle when v is a direction).
        internal static float3 Tangent(float3 p, float3 v) => math.normalize(v - p * math.dot(v, p));

        // Moves a unit direction by a tangent displacement given in metres (small-angle, then back onto the sphere).
        internal static float3 Offset(float3 p, float3 tangentM, float radius) => math.normalize(p + tangentM / radius);

        private static void Mix(ref ulong h, ulong v)
        {
            for (int i = 0; i < 8; i++)
            {
                h ^= (v >> (8 * i)) & 0xFF;
                h *= 1099511628211UL;
            }
        }
    }
}
