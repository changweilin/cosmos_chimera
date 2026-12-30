using System;
using Unity.Mathematics;
using UnityEngine;
using Cosmimera.Core.Contracts;

namespace Cosmimera.Bootstrap.Demo
{
    public readonly struct BackgroundFlockPlan
    {
        public readonly int TotalCount;
        public readonly int GroundCount;
        public readonly int FlyingCount;
        public readonly int DeterministicSeed;

        public BackgroundFlockPlan(int totalCount, int groundCount, int flyingCount, int deterministicSeed)
        {
            TotalCount = totalCount;
            GroundCount = groundCount;
            FlyingCount = flyingCount;
            DeterministicSeed = deterministicSeed;
        }
    }

    /// <summary>
    /// AG-06 rule-grammar helper bridging LifeFlow_v5 supply-chain keys,
    /// BackgroundCreatures_Groups_v2 seasonal flock composition, and C-07 BlackHole zero-light validation.
    /// </summary>
    public static class LifeFlowGrammarAssembler
    {
        public const float PopulaceDrawDistanceM = 140.0f;
        public const float PopulaceCullIntervalS = 0.25f;
        public const float PopulaceSinkM = 0.03f;
        public const int LightElementIndex = 8;
        public const int BlackHoleChairGuardDeptId = 5;
        public const int ProceduralNpcVertexLimit = 30000;
        public const int SpecialistStartIndex = 40;
        public const int SpecialistEndIndexInclusive = 49;

        /// <summary>
        /// Deterministic seasonal background creature group rule matching StarfieldHabitat / Groups_v2:
        /// Spring(0)/Autumn(2) = 5 (2 ground + 3 flying), Summer(1) = 6 (2 ground + 4 flying), Winter(3) = 3 (2 ground + 1 flying).
        /// </summary>
        public static BackgroundFlockPlan ComputeSeasonalFlockPlan(int planetIndex, int seasonIndex, bool isNight, int worldSeed)
        {
            Contract.Requires(seasonIndex >= 0 && seasonIndex <= 3, "seasonIndex must be 0..3");
            int total = seasonIndex == 3 ? 3 : (seasonIndex == 1 ? 6 : 5);
            int ground = 2;
            int flying = total - ground;
            int seed = worldSeed ^ (31337 * (planetIndex + 1)) ^ (2311 * (seasonIndex + 1)) ^ (isNight ? 1 : 0);
            return new BackgroundFlockPlan(total, ground, flying, seed);
        }

        public static string FormatLifeFlowRecipeKey(int ageIndex, int regionIndex, int seasonIndex, bool isPrepMesh = false)
        {
            Contract.Requires(ageIndex >= 0 && ageIndex <= 14, "ageIndex must be 0..14");
            Contract.Requires(regionIndex >= 0 && regionIndex <= 9, "regionIndex must be 0..9");
            Contract.Requires(seasonIndex >= 0 && seasonIndex <= 3, "seasonIndex must be 0..3");
            string prefix = isPrepMesh ? "lf_v5prep" : "lf_v5";
            return $"{prefix}_{ageIndex:D2}{regionIndex}{seasonIndex}";
        }

        /// <summary>
        /// C-07 compliance gate: BlackHole specialists (indices 40..49) strictly forbid Light (element 8).
        /// </summary>
        public static bool IsCompliantBlackHoleSpecialistElement(int catalogIndex, int primaryElementIndex, int secondaryElementIndex = -1)
        {
            if (catalogIndex < SpecialistStartIndex || catalogIndex > SpecialistEndIndexInclusive)
                return true;
            return primaryElementIndex != LightElementIndex && secondaryElementIndex != LightElementIndex;
        }

        public static bool IsWithinProceduralNpcVertexBudget(int emittedVertexCount)
        {
            Contract.Requires(emittedVertexCount >= 0, "emittedVertexCount must be non-negative");
            return emittedVertexCount < ProceduralNpcVertexLimit;
        }

        public static bool TryPlaceLifeFlowStation(
            IAssetMeshProvider assetOverrides,
            string stationKey,
            string regionHint,
            string eraHint,
            Vector3 worldPos,
            float groundY,
            Transform parent,
            out GameObject root)
        {
            root = null;
            if (assetOverrides == null || string.IsNullOrWhiteSpace(stationKey) || parent == null)
                return false;

            if (!assetOverrides.TryResolve(AssetDomain.Settlements, stationKey, regionHint, eraHint, 0, out var ov) || ov.prefab == null)
                return false;

            root = UnityEngine.Object.Instantiate(ov.prefab, parent, false);
            root.name = "LifeFlowStation_" + stationKey;
            root.transform.position = new Vector3(worldPos.x, groundY - PopulaceSinkM, worldPos.z);
            return true;
        }
    }
}
