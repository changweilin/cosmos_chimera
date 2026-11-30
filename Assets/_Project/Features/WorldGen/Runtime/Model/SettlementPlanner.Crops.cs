using System;
using System.Collections.Generic;
using Cosmimera.Core.Random;
using Unity.Mathematics;

namespace Cosmimera.WorldGen
{
    // REQ: docs/design/planet-world.md#作物田 (P3-21, Q-W68/Q-W69; 數值暫定).
    public static partial class SettlementPlanner
    {
        // Gap between a settlement's wall ring (or where it would stand) and the nearest field edge.
        private const float FieldRingGapM = 3f;
        // Gap kept between two fields, and between a field and a building or road edge.
        private const float FieldClearM = 2f;
        // Positions tried per field; all are drawn up front so a rejected try never shifts the next field's draws.
        private const int FieldTries = 8;
        // A wild field keeps this far from every settlement's ring.
        private const float WildFieldSettlementGapM = 40f;
        private const int WildFieldsMin = 6;
        private const int WildFieldsSpan = 5;

        /// <summary>Fields an inhabited settlement of <paramref name="kind"/> asks for (Q-W69: villages few, cities many).</summary>
        /// <remarks>Pre: none. Post: 2 Tribe/Village, 3 Town, 4 City/CityState, 0 otherwise. Side effects: none.</remarks>
        public static int CropFieldCount(SettlementKind kind) => kind switch
        {
            SettlementKind.Tribe => 2,
            SettlementKind.Village => 2,
            SettlementKind.Town => 3,
            SettlementKind.City => 4,
            SettlementKind.CityState => 4,
            _ => 0,
        };

        // Runs last, after walls and factories: fields draw from their own streams (one per settlement, one for the
        // wild), so the v10 roads, lots, factories and walls keep every draw.
        private static RunCropField[] PlaceCropFields(List<RunSettlement> settlements, List<RunBuilding> buildings,
            List<RunRoad> roads, float radius, Func<float3, bool> isLand, Func<float3, float> groundAltitude, ulong seed)
        {
            var fields = new List<RunCropField>();
            var reach = new float[settlements.Count];
            for (int i = 0; i < settlements.Count; i++)
            {
                reach[i] = RingReachM(settlements[i], buildings, radius);
            }

            foreach (RunSettlement s in settlements)
            {
                int count = s.Domain == SettlementDomain.Land && s.BuildingCount > 0 ? CropFieldCount(s.Kind) : 0;
                if (count == 0)
                {
                    continue;
                }

                var rng = new Pcg32(seed, ((ulong)'C' << 32) | (uint)s.Index);
                for (int f = 0; f < count; f++)
                {
                    var kind = (CropKind)rng.NextUInt(CropFields.KindCount);
                    float size = CropFields.SizeOf(CropFields.FormOf(kind));
                    float distM = reach[s.Index] + FieldRingGapM + 0.5f * size * math.SQRT2;
                    float3 e1 = Tangent(s.Center, math.abs(s.Center.y) < 0.9f ? new float3(0f, 1f, 0f) : new float3(1f, 0f, 0f));
                    float3 e2 = math.normalize(math.cross(s.Center, e1));
                    var angles = new float[FieldTries];
                    for (int t = 0; t < FieldTries; t++)
                    {
                        angles[t] = rng.NextFloat() * 2f * math.PI;
                    }

                    for (int t = 0; t < FieldTries; t++)
                    {
                        float3 pos = Offset(s.Center, (e1 * math.cos(angles[t]) + e2 * math.sin(angles[t])) * distM, radius);
                        float3 facing = Tangent(pos, s.Center);
                        if (FieldFits(pos, facing, size, fields, settlements, reach, s.Index, buildings, roads, radius, isLand,
                                groundAltitude))
                        {
                            fields.Add(new RunCropField(s.Index, kind, pos, facing, size));
                            break;
                        }
                    }
                }
            }

            var wild = new Pcg32(seed, ((ulong)'C' << 32) | 0xFFFFFFFFUL);
            int wildCount = WildFieldsMin + (int)wild.NextUInt(WildFieldsSpan);
            for (int f = 0; f < wildCount; f++)
            {
                var kind = (CropKind)wild.NextUInt(CropFields.KindCount);
                float size = CropFields.SizeOf(CropFields.FormOf(kind));
                var tries = new float3[FieldTries];
                var turns = new float[FieldTries];
                for (int t = 0; t < FieldTries; t++)
                {
                    tries[t] = SampleSphere(ref wild);
                    turns[t] = wild.NextFloat() * 2f * math.PI;
                }

                for (int t = 0; t < FieldTries; t++)
                {
                    float3 pos = tries[t];
                    float3 e1 = Tangent(pos, math.abs(pos.y) < 0.9f ? new float3(0f, 1f, 0f) : new float3(1f, 0f, 0f));
                    float3 e2 = math.normalize(math.cross(pos, e1));
                    float3 facing = math.normalize(e1 * math.cos(turns[t]) + e2 * math.sin(turns[t]));
                    if (FieldFits(pos, facing, size, fields, settlements, reach, -1, buildings, roads, radius, isLand,
                            groundAltitude))
                    {
                        fields.Add(new RunCropField(-1, kind, pos, facing, size));
                        break;
                    }
                }
            }

            return fields.ToArray();
        }

        // The wall ring radius of AddRing, also for settlements that build no wall, so fields always sit outside town.
        private static float RingReachM(RunSettlement s, List<RunBuilding> buildings, float radius)
        {
            if (s.BuildingCount == 0)
            {
                return 0f;
            }

            float ringM = LayoutClearance.MinSettlementRadiusM;
            for (int i = s.FirstBuilding; i < s.FirstBuilding + s.BuildingCount; i++)
            {
                RunBuilding b = buildings[i];
                float halfDiagonal = 0.5f * math.sqrt(b.WidthM * b.WidthM + b.DepthM * b.DepthM);
                ringM = math.max(ringM, ArcM(s.Center, b.Direction, radius) + halfDiagonal + WallClearM);
            }

            return ringM + 1.5f;
        }

        private static bool FieldFits(float3 pos, float3 facing, float size, List<RunCropField> fields,
            List<RunSettlement> settlements, float[] reach, int owner, List<RunBuilding> buildings, List<RunRoad> roads,
            float radius, Func<float3, bool> isLand, Func<float3, float> groundAltitude)
        {
            float half = 0.5f * size * math.SQRT2;
            for (int i = 0; i < settlements.Count; i++)
            {
                if (reach[i] <= 0f || settlements[i].Domain != SettlementDomain.Land && settlements[i].Domain != SettlementDomain.Island)
                {
                    continue;
                }

                float gap = i == owner ? 0f : owner < 0 ? WildFieldSettlementGapM : FieldRingGapM;
                if (ArcM(settlements[i].Center, pos, radius) < reach[i] + gap + half)
                {
                    return false;
                }
            }

            foreach (RunCropField other in fields)
            {
                if (math.distance(other.Direction, pos) * radius < half + 0.5f * other.SizeM * math.SQRT2 + FieldClearM)
                {
                    return false;
                }
            }

            if (OverlapsBuilding(buildings, 0, pos, size, size, radius) ||
                !IsDryFootprint(pos, facing, size, size, radius, isLand) ||
                !IsFlatFootprint(pos, facing, size, size, radius, groundAltitude, MaxSettlementSlope))
            {
                return false;
            }

            return !FootprintOnRoad(pos, facing, size, size, radius, PavedSamplesNear(roads, pos, radius, half + FieldClearM));
        }
    }
}
