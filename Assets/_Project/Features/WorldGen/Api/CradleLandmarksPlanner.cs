using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Planet;
using Unity.Mathematics;

namespace Cosmimera.WorldGen
{
    /// <summary>Named narrative landmark kinds placed around Cradle Moon's starting village (P3-41).</summary>
    /// <remarks>
    /// REQ: docs/story/world_maps/regions/region_00_cradle_planet.md.
    /// Pre: none. Post: stable values. Side effects: none.
    /// </remarks>
    public enum CradleLandmarkKind
    {
        /// <summary>[O] Observation Hill inside the locked village northern rim (S01 / Ch.08 sunrise).</summary>
        ObservationHill = 0,

        /// <summary>[F] Star-Sea Forge Plaza at village center with Sun/Moon/Star pedestals (S02 / S03).</summary>
        ForgePlaza = 1,

        /// <summary>((G)) Ancient Star Gate south outside the locked village boundary (S06 -> Mother #1).</summary>
        AncientStarGate = 2,
    }

    /// <summary>One placed Cradle Moon narrative landmark on the sphere surface.</summary>
    /// <remarks>
    /// Pre: constructed by <see cref="CradleLandmarksPlanner.Plan"/>.
    /// Post: immutable; Direction is unit length, Facing is a unit tangent orthogonal to Direction.
    /// Side effects: none.
    /// </remarks>
    public readonly struct CradleLandmarkSite
    {
        internal CradleLandmarkSite(CradleLandmarkKind kind, float3 direction, float3 facing, float footprintRadiusM)
        {
            Kind = kind;
            Direction = direction;
            Facing = facing;
            FootprintRadiusM = footprintRadiusM;
        }

        /// <summary>Landmark kind.</summary>
        /// <remarks>Pre: none. Post: defined <see cref="CradleLandmarkKind"/>. Side effects: none.</remarks>
        public CradleLandmarkKind Kind { get; }

        /// <summary>Unit sphere direction of the landmark center.</summary>
        /// <remarks>Pre: none. Post: unit length. Side effects: none.</remarks>
        public float3 Direction { get; }

        /// <summary>Unit tangent facing direction on the sphere surface.</summary>
        /// <remarks>Pre: none. Post: unit length and orthogonal to <see cref="Direction"/>. Side effects: none.</remarks>
        public float3 Facing { get; }

        /// <summary>Footprint radius (m) on the surface.</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public float FootprintRadiusM { get; }
    }

    /// <summary>Deterministic placement of Cradle Moon's Observation Hill, Forge Plaza, pedestals, and Ancient Star Gate.</summary>
    /// <remarks>
    /// Pre: produced by <see cref="CradleLandmarksPlanner.Plan"/>.
    /// Post: immutable; ObservationHill lies strictly inside the 28 m village boundary lock; AncientStarGate lies strictly outside it.
    /// Side effects: none.
    /// </remarks>
    public sealed class CradleLandmarksPlan
    {
        internal CradleLandmarksPlan(
            float3 villageCenter,
            CradleLandmarkSite observationHill,
            CradleLandmarkSite forgePlaza,
            CradleLandmarkSite ancientStarGate,
            float3[] starterPedestalDirections)
        {
            VillageCenter = villageCenter;
            ObservationHill = observationHill;
            ForgePlaza = forgePlaza;
            AncientStarGate = ancientStarGate;
            StarterPedestalDirections = Array.AsReadOnly(starterPedestalDirections);
        }

        /// <summary>Unit sphere direction of the Cradle Moon village center.</summary>
        /// <remarks>Pre: none. Post: unit length. Side effects: none.</remarks>
        public float3 VillageCenter { get; }

        /// <summary>[O] Observation Hill site inside the village northern edge.</summary>
        /// <remarks>Pre: none. Post: Kind == ObservationHill. Side effects: none.</remarks>
        public CradleLandmarkSite ObservationHill { get; }

        /// <summary>[F] Star-Sea Forge Plaza site at the village center.</summary>
        /// <remarks>Pre: none. Post: Kind == ForgePlaza. Side effects: none.</remarks>
        public CradleLandmarkSite ForgePlaza { get; }

        /// <summary>((G)) Ancient Star Gate site south outside the village boundary lock.</summary>
        /// <remarks>Pre: none. Post: Kind == AncientStarGate. Side effects: none.</remarks>
        public CradleLandmarkSite AncientStarGate { get; }

        /// <summary>Three unit sphere directions for the Sun, Moon, and Star pedestals on the Forge Plaza.</summary>
        /// <remarks>Pre: none. Post: Count == 3; each unit length at StarterPedestalRingRadiusM from center. Side effects: none.</remarks>
        public IReadOnlyList<float3> StarterPedestalDirections { get; }
    }

    /// <summary>
    /// Pure C# deterministic layout planner for Cradle Moon's narrative landmarks (P3-41).
    /// Keeps Observation Hill inside the beginner village boundary lock (28 m) and Ancient Star Gate outside it.
    /// </summary>
    /// <remarks>
    /// REQ: docs/story/world_maps/regions/region_00_cradle_planet.md, docs/story/world_maps/settlements/settlements_00_to_03.md.
    /// Pre: per method. Post: deterministic, zero UnityEngine dependency. Side effects: none.
    /// </remarks>
    public static class CradleLandmarksPlanner
    {
        /// <summary>Beginner village boundary lock radius (m) enforced during stages S01-S02.</summary>
        /// <remarks>Pre: none. Post: constant 28f matching RunSession.BeginnerQuest.</remarks>
        public const float VillageBoundaryLockRadiusM = 28f;

        /// <summary>Radius (m) of the central Star-Sea Forge Plaza dais.</summary>
        /// <remarks>Pre: none. Post: constant 8.5f. Side effects: none.</remarks>
        public const float ForgePlazaRadiusM = 8.5f;

        /// <summary>Radius (m) of the arc where the Sun/Moon/Star starter pedestals stand.</summary>
        /// <remarks>Pre: none. Post: constant 6.5f matching RunSession.BeginnerQuest.SpawnStarterStations.</remarks>
        public const float StarterPedestalRingRadiusM = 6.5f;

        /// <summary>Angular spacing (rad) between adjacent starter pedestals along the northern plaza arc.</summary>
        /// <remarks>Pre: none. Post: constant 0.65f matching RunSession.BeginnerQuest.SpawnStarterStations.</remarks>
        public const float StarterPedestalAngularStepRad = 0.65f;

        /// <summary>Nominal distance (m) north from village center to the Observation Hill (strictly inside 28 m lock).</summary>
        /// <remarks>Pre: none. Post: constant 18f. Side effects: none.</remarks>
        public const float ObservationHillOffsetM = 18f;

        /// <summary>Nominal distance (m) south from village center to the Ancient Star Gate (strictly outside 28 m lock).</summary>
        /// <remarks>Pre: none. Post: constant 42f. Side effects: none.</remarks>
        public const float AncientStarGateOffsetM = 42f;

        private const float ObservationHillFootprintM = 4.5f;
        private const float AncientStarGateFootprintM = 5.0f;
        private const float ObservationMaxDistanceM = VillageBoundaryLockRadiusM - 4f;
        private const float StarGateMinDistanceM = VillageBoundaryLockRadiusM + 6f;

        private static readonly float[] HillOffsetsM = { ObservationHillOffsetM, 21f, 15f };
        private static readonly float[] HillFanDeg = { 0f, 15f, -15f, 30f, -30f, 45f, -45f };
        private static readonly float[] GateOffsetsM = { AncientStarGateOffsetM, 48f, 36f, 54f };
        private static readonly float[] GateFanDeg = { 0f, 20f, -20f, 40f, -40f, 60f, -60f, 80f, -80f };

        /// <summary>Computes the deterministic Cradle Moon landmark sites around <paramref name="villageCenter"/>.</summary>
        /// <remarks>
        /// Pre: <paramref name="villageCenter"/> is finite and non-zero; <paramref name="planetRadius"/> is finite and &gt;= 100 m.
        /// Post: ForgePlaza at center; 3 starter pedestals at StarterPedestalRingRadiusM; ObservationHill strictly within
        ///       VillageBoundaryLockRadiusM - 4 m; AncientStarGate strictly beyond VillageBoundaryLockRadiusM + 6 m.
        /// Side effects: invokes <paramref name="isClear"/> if provided; allocates <see cref="CradleLandmarksPlan"/>.
        /// </remarks>
        public static CradleLandmarksPlan Plan(
            float3 villageCenter,
            float planetRadius,
            Func<float3, bool> isClear = null)
        {
            Contract.Requires(math.all(math.isfinite(villageCenter)) && math.lengthsq(villageCenter) > 0f,
                "villageCenter must be finite and non-zero");
            Contract.Requires(math.isfinite(planetRadius) && planetRadius >= 100f,
                "planetRadius must be finite and >= 100");

            float3 up = math.normalize(villageCenter);
            PlanetFrame frame = PlanetFrame.FromUp(up);

            var forgePlaza = new CradleLandmarkSite(
                CradleLandmarkKind.ForgePlaza,
                up,
                -frame.North,
                ForgePlazaRadiusM);

            var pedestals = new float3[3];
            for (int i = 0; i < 3; i++)
            {
                float angle = (i - 1) * StarterPedestalAngularStepRad;
                float3 tangent = frame.East * math.sin(angle) + frame.North * math.cos(angle);
                pedestals[i] = StepTangent(up, tangent, StarterPedestalRingRadiusM, planetRadius);
            }

            float3 hillDir = ProbeArc(up, frame.North, frame.East, planetRadius, HillOffsetsM, HillFanDeg,
                0f, ObservationMaxDistanceM, isClear);
            float3 hillFacing = TangentToward(hillDir, up, -frame.North);
            var observationHill = new CradleLandmarkSite(
                CradleLandmarkKind.ObservationHill,
                hillDir,
                hillFacing,
                ObservationHillFootprintM);

            float3 gateDir = ProbeArc(up, -frame.North, frame.East, planetRadius, GateOffsetsM, GateFanDeg,
                StarGateMinDistanceM, float.PositiveInfinity, isClear);
            float3 gateFacing = TangentToward(gateDir, up, frame.North);
            var ancientStarGate = new CradleLandmarkSite(
                CradleLandmarkKind.AncientStarGate,
                gateDir,
                gateFacing,
                AncientStarGateFootprintM);

            return new CradleLandmarksPlan(up, observationHill, forgePlaza, ancientStarGate, pedestals);
        }

        private static float3 ProbeArc(
            float3 center,
            float3 baseDir,
            float3 sideDir,
            float planetRadius,
            float[] radiiM,
            float[] fanDeg,
            float minDistM,
            float maxDistM,
            Func<float3, bool> isClear)
        {
            float3 fallback = StepTangent(center, baseDir, radiiM[0], planetRadius);
            if (isClear == null)
            {
                return fallback;
            }

            for (int r = 0; r < radiiM.Length; r++)
            {
                float distM = radiiM[r];
                if (distM < minDistM || distM > maxDistM)
                {
                    continue;
                }

                for (int a = 0; a < fanDeg.Length; a++)
                {
                    float rad = math.radians(fanDeg[a]);
                    float3 tangent = math.normalize(baseDir * math.cos(rad) + sideDir * math.sin(rad));
                    float3 candidate = StepTangent(center, tangent, distM, planetRadius);
                    if (isClear(candidate))
                    {
                        return candidate;
                    }
                }
            }

            return fallback;
        }

        private static float3 StepTangent(float3 up, float3 unitTangent, float distanceM, float planetRadius)
        {
            float angle = distanceM / planetRadius;
            return math.normalize(up * math.cos(angle) + unitTangent * math.sin(angle));
        }

        private static float3 TangentToward(float3 fromDir, float3 toDir, float3 fallback)
        {
            float3 proj = toDir - fromDir * math.dot(toDir, fromDir);
            if (math.lengthsq(proj) > 1e-8f)
            {
                return math.normalize(proj);
            }

            float3 fbProj = fallback - fromDir * math.dot(fallback, fromDir);
            return math.lengthsq(fbProj) > 1e-8f ? math.normalize(fbProj) : PlanetFrame.FromUp(fromDir).North;
        }
    }
}
