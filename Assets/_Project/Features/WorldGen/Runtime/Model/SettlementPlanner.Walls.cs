using System;
using System.Collections.Generic;
using Cosmimera.Core.Random;
using Unity.Mathematics;

namespace Cosmimera.WorldGen
{
    // REQ: docs/design/settlement-structures.md#城牆 and #工廠 (Q-W55–Q-W62; 數值暫定).
    public static partial class SettlementPlanner
    {
        internal const float FactoryWidthM = 20f;
        internal const float FactoryDepthM = 14f;
        internal const int FactoryStoreys = 2;
        private const uint RuinsFactoryPercent = 30;
        // A 20 × 14 m lot rarely passes the 8 % slope test next to the road; the search may go a little past the 60 m
        // the ordinary lots relocate within.
        private const float FactorySearchM = 80f;

        /// <summary>Gap between a settlement's outermost footprint corner and its wall ring (m).</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const float WallClearM = 4f;

        /// <summary>Clearance on each side of a road through a gate (m).</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const float GateMarginM = 1.5f;

        // Short segments: each is one destructible body, approximated by a disc of half its length when it blocks.
        private const int MinRingSegments = 12;

        // Road pieces are tested every half metre against the ring.
        private const float RoadSampleM = 0.5f;

        /// <summary>The wall a settlement of <paramref name="kind"/> builds, if any.</summary>
        /// <remarks>Pre: none. Post: CityState Stone, Town Palisade, Village Hedge, Ruins Ruin; false otherwise. Side effects: none.</remarks>
        public static bool TryWallKind(SettlementKind kind, out WallKind wall)
        {
            switch (kind)
            {
                case SettlementKind.CityState:
                    wall = WallKind.Stone;
                    return true;
                case SettlementKind.Town:
                    wall = WallKind.Palisade;
                    return true;
                case SettlementKind.Village:
                    wall = WallKind.Hedge;
                    return true;
                case SettlementKind.Ruins:
                    wall = WallKind.Ruin;
                    return true;
                default:
                    wall = default;
                    return false;
            }
        }

        /// <summary>Thickness of a wall of <paramref name="kind"/> (m).</summary>
        /// <remarks>Pre: kind defined. Post: Stone/Ruin 1.5, Palisade 0.4, Hedge 0.2. Side effects: none.</remarks>
        public static float WallThicknessM(WallKind kind) => kind switch
        {
            WallKind.Palisade => 0.4f,
            WallKind.Hedge => 0.2f,
            _ => 1.5f,
        };

        /// <summary>Target length of one wall segment of <paramref name="kind"/> (m); actual length divides the ring evenly.</summary>
        /// <remarks>Pre: kind defined. Post: &gt; 0. Side effects: none.</remarks>
        public static float WallSegmentM(WallKind kind) => kind switch
        {
            WallKind.Palisade => 1.2f,
            WallKind.Hedge => 1f,
            _ => 2f,
        };

        private static void PlaceFactory(List<RunBuilding> buildings, int settlement, int first, float3 center,
            float3 roadAxis, float3 normal, float roadWidthM, float radius, Func<float3, bool> isLand,
            Func<float3, float> groundAltitude)
        {
            bool Valid(float3 p, float3 f) =>
                IsDryFootprint(p, f, FactoryWidthM, FactoryDepthM, radius, isLand) &&
                IsFlatFootprint(p, f, FactoryWidthM, FactoryDepthM, radius, groundAltitude, MaxSettlementSlope);

            // The ring search is deterministic and draws nothing: no lot means no factory, never a shifted stream.
            if (TryFindFlatLotNear(center, roadAxis, normal, roadWidthM, buildings, first, FactoryWidthM, FactoryDepthM,
                    radius, FactorySearchM, Valid, out float3 pos, out float3 facing))
            {
                buildings.Add(new RunBuilding(settlement, BuildingKind.Factory, pos, facing, FactoryWidthM, FactoryDepthM,
                    FactoryStoreys));
            }
        }

        private static void AddWalls(List<RunSettlement> settlements, List<RunBuilding> buildings, List<RunRoad> roads,
            float radius, Func<float3, bool> isLand, ulong seed, float3 landing, out RunWall[] walls, out RunGate[] gates)
        {
            var wallList = new List<RunWall>();
            var gateList = new List<RunGate>();
            foreach (RunSettlement s in settlements)
            {
                if (s.Domain != SettlementDomain.Land || s.BuildingCount == 0 || !TryWallKind(s.Kind, out WallKind kind))
                {
                    continue;
                }

                // One stream per settlement, so adding or dropping one settlement's wall never moves another's.
                var rng = new Pcg32(seed, ((ulong)'W' << 32) | (uint)s.Index);
                AddRing(s, kind, buildings, roads, radius, isLand, landing, ref rng, wallList, gateList);
            }

            walls = wallList.ToArray();
            gates = gateList.ToArray();
        }

        private static void AddRing(RunSettlement s, WallKind kind, List<RunBuilding> buildings, List<RunRoad> roads,
            float radius, Func<float3, bool> isLand, float3 landing, ref Pcg32 rng, List<RunWall> walls, List<RunGate> gates)
        {
            float3 c = s.Center;
            float ringM = LayoutClearance.MinSettlementRadiusM;
            for (int i = s.FirstBuilding; i < s.FirstBuilding + s.BuildingCount; i++)
            {
                RunBuilding b = buildings[i];
                float halfDiagonal = 0.5f * math.sqrt(b.WidthM * b.WidthM + b.DepthM * b.DepthM);
                ringM = math.max(ringM, ArcM(c, b.Direction, radius) + halfDiagonal + WallClearM);
            }

            // Exact small circle at geodesic distance ringM, so the clearance holds on the smallest planet too.
            float phi = ringM / radius;
            float ringCircleM = radius * math.sin(phi);
            float3 e1 = Tangent(c, math.abs(c.y) < 0.9f ? new float3(0f, 1f, 0f) : new float3(1f, 0f, 0f));
            float3 e2 = math.normalize(math.cross(c, e1));
            int n = math.max(MinRingSegments, (int)math.ceil(2f * math.PI * ringCircleM / WallSegmentM(kind)));
            float step = 2f * math.PI / n;

            float3 At(float theta) =>
                math.normalize(c * math.cos(phi) + (e1 * math.cos(theta) + e2 * math.sin(theta)) * math.sin(phi));

            float thickness = WallThicknessM(kind);
            var vertices = new float3[n + 1];
            for (int k = 0; k <= n; k++)
            {
                vertices[k] = At(k * step);
            }

            // A segment opens wherever a road comes within its clearance: crossing it, ending at it, or running along
            // it (a ruin's trail ends at the raw region centre, not at the flat anchor its ring is drawn around).
            bool[] open = new bool[n];
            foreach (RunRoad road in roads)
            {
                float clearM = road.WidthM * 0.5f + GateMarginM + thickness * 0.5f;
                for (int i = 0; i + 1 < road.Points.Count; i++)
                {
                    float3 p0 = road.Points[i], p1 = road.Points[i + 1];
                    float d0 = ArcM(c, p0, radius), d1 = ArcM(c, p1, radius);
                    // Road vertices are ≤ 8 m apart, so a piece with both ends this far off the ring cannot touch it.
                    if (math.min(math.abs(d0 - ringM), math.abs(d1 - ringM)) > clearM + 8f &&
                        (d0 - ringM) * (d1 - ringM) > 0f)
                    {
                        continue;
                    }

                    int samples = math.max(1, (int)math.ceil(math.distance(p0, p1) * radius / RoadSampleM));
                    for (int j = 0; j <= samples; j++)
                    {
                        float3 p = math.lerp(p0, p1, j / (float)samples);
                        if (math.abs(ArcM(c, math.normalize(p), radius) - ringM) > clearM + WallSegmentM(kind))
                        {
                            continue;
                        }

                        for (int k = 0; k < n; k++)
                        {
                            if (!open[k] && ChordToSegmentM(p, vertices[k], vertices[k + 1], radius) < clearM)
                            {
                                open[k] = true;
                            }
                        }
                    }
                }
            }

            // REQ: settlement-structures.md#城牆 (Q-W63) — a ring no road reaches still gets one gate, facing the nearest
            // road (the landing site on a planet without roads), as wide as that road's would be. Ruins need none: their
            // gaps are the way in.
            if (kind != WallKind.Ruin && Array.IndexOf(open, true) < 0)
            {
                float3 toward = landing;
                float widthM = TrailWidthM, bestM = float.MaxValue;
                foreach (RunRoad road in roads)
                {
                    foreach (float3 p in road.Points)
                    {
                        float d = ArcM(c, p, radius);
                        if (d < bestM)
                        {
                            bestM = d;
                            toward = p;
                            widthM = road.WidthM;
                        }
                    }
                }

                float3 gate = At(math.atan2(math.dot(toward, e2), math.dot(toward, e1)));
                float gateClearM = widthM * 0.5f + GateMarginM + thickness * 0.5f;
                for (int k = 0; k < n; k++)
                {
                    if (ChordToSegmentM(gate, vertices[k], vertices[k + 1], radius) < gateClearM)
                    {
                        open[k] = true;
                    }
                }
            }

            int heightCm = kind switch
            {
                WallKind.Stone or WallKind.Ruin => BoundedNormal.Sample(ref rng, 700, 150, 300, 1000),
                WallKind.Palisade => BoundedNormal.Sample(ref rng, 240, 25, 200, 300),
                _ => 160,
            };

            bool[] gap = new bool[n];
            int[] keepCm = new int[n];
            if (kind == WallKind.Ruin)
            {
                int gapPermille = BoundedNormal.Sample(ref rng, 400, 120, 100, 750);
                for (int k = 0; k < n; k++)
                {
                    keepCm[k] = heightCm * (300 + (int)rng.NextUInt(701)) / 1000;
                }

                // Gaps come in runs of 2–6 segments, as collapsed stretches do, until the share is reached.
                int target = n * gapPermille / 1000, gaps = 0;
                for (int tries = 0; gaps < target && tries < 4 * n; tries++)
                {
                    int start = rng.NextInt(0, n);
                    int run = rng.NextInt(2, 7);
                    for (int j = 0; j < run && gaps < target; j++)
                    {
                        int k = (start + j) % n;
                        if (!gap[k])
                        {
                            gap[k] = true;
                            gaps++;
                        }
                    }
                }
            }

            for (int k = 0; k < n; k++)
            {
                if (open[k] || gap[k])
                {
                    continue;
                }

                float3 a = At(k * step), b = At((k + 1) * step);
                if (isLand != null && !isLand(math.normalize(a + b)))
                {
                    continue;
                }

                int cm = kind == WallKind.Ruin ? keepCm[k] : heightCm;
                walls.Add(new RunWall(s.Index, kind, a, b, cm / 100f, thickness));
            }

            // Each run of open segments is one gate (two roads leaving through one side share it).
            int firstClosed = Array.IndexOf(open, false);
            if (firstClosed < 0)
            {
                return;
            }

            for (int j = 1; j <= n; j++)
            {
                int k = (firstClosed + j) % n;
                if (!open[k] || open[(k + n - 1) % n])
                {
                    continue;
                }

                int run = 0;
                while (open[(k + run) % n])
                {
                    run++;
                }

                float mid = (k + 0.5f * run) * step;
                float3 along = math.normalize(-e1 * math.sin(mid) + e2 * math.cos(mid));
                gates.Add(new RunGate(s.Index, At(mid), along, run * step * ringCircleM));
            }
        }

        private static float ArcM(float3 a, float3 b, float radius) =>
            radius * math.acos(math.clamp(math.dot(a, b), -1f, 1f));

        private static float ChordToSegmentM(float3 p, float3 a, float3 b, float radius)
        {
            float3 ab = b - a;
            float t = math.saturate(math.dot(p - a, ab) / math.max(math.lengthsq(ab), 1e-12f));
            return math.distance(p, a + ab * t) * radius;
        }
    }
}
