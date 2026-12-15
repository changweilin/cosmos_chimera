using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Cosmimera.Planet;
using Unity.Mathematics;

namespace Cosmimera.WorldGen
{
    /// <summary>
    /// Deterministically places the five underwater seafloor features (CoralReef, DeepSeaVent, WhaleFall, Shipwreck, KelpForest).
    /// REQ: docs/design/underwater.md#5.
    /// </summary>
    /// <remarks>
    /// Determinism: own stream <c>Pcg32(seed, 'U')</c>, independent of all other planners. Only places on seafloor with
    /// water depth &gt; 2 m, avoiding DeepSeaCity settlements and dungeon entrance landmarks.
    /// Pre: valid PlanetConfig, seed, planetTypeId, and water-depth/blocking callbacks passed to Plan.
    /// Post: deterministic UnderwaterLayout with seafloor features at depth &gt; 2 m.
    /// Side effects: none.
    /// </remarks>
    public static class UnderwaterPlanner
    {
        /// <summary>Version of the underwater layout generator; bump when outputs for the same inputs change.</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const int GeneratorVersion = 1;

        private const ulong StreamId = 'U';
        private const float FeatureGapM = 8f;
        private const int SiteAttempts = 48;

        /// <summary>Plans all underwater seafloor features on the planet.</summary>
        /// <remarks>
        /// Pre: planet.IsValid; plan != null; waterDepthAt, isBlocked, regionAt non-null.
        ///      <paramref name="waterDepthAt"/> returns seaLevel - groundAltitude (&gt; 0 underwater, &lt;= 0 on land).
        /// Post: every placed feature has depth &gt; 2 m, satisfies its kind's depth/planet rules, avoids blocked areas
        ///       (DeepSeaCity / landmarks), and does not overlap another underwater feature. Deterministic for same inputs.
        /// Side effects: none.
        /// </remarks>
        public static UnderwaterLayout Plan(
            in PlanetConfig planet,
            ulong seed,
            string planetTypeId,
            WorldEra era,
            Func<float3, float> waterDepthAt,
            Func<float3, float, bool> isBlocked,
            Func<float3, int> regionAt)
        {
            Contract.Requires(planet.IsValid, "planet must be valid");
            Contract.Requires(waterDepthAt != null && isBlocked != null && regionAt != null,
                "placement predicates must not be null");

            var rng = new Pcg32(seed, StreamId);
            bool isOcean = planetTypeId == "ocean_planet";
            bool isLava = planetTypeId == "lava_planet";
            float areaScale = math.clamp((planet.Radius / 640f) * (planet.Radius / 640f), 0.4f, 4f);

            int coralTarget = math.max(4, (int)math.round((isOcean ? 12f : 7f) * areaScale));
            int kelpTarget = math.max(4, (int)math.round((isOcean ? 12f : 7f) * areaScale));
            int ventTarget = math.max(3, (int)math.round((isOcean || isLava ? 9f : 5f) * areaScale));
            int whaleTarget = (isOcean || planet.Radius >= 960f) ? rng.NextInt(1, 3) : 0;
            int wreckTarget = rng.NextInt(1, 4);

            var placed = new List<UnderwaterFeature>(coralTarget + kelpTarget + ventTarget + whaleTarget + wreckTarget);

            // Place rare features first so they get clean seafloor spots (WhaleFall, Shipwreck), then ecological zones.
            PlaceMany(ref rng, UnderwaterFeatureKind.WhaleFall, whaleTarget, planet.Radius, isOcean, isLava, era,
                waterDepthAt, isBlocked, regionAt, placed);
            PlaceMany(ref rng, UnderwaterFeatureKind.Shipwreck, wreckTarget, planet.Radius, isOcean, isLava, era,
                waterDepthAt, isBlocked, regionAt, placed);
            PlaceMany(ref rng, UnderwaterFeatureKind.DeepSeaVent, ventTarget, planet.Radius, isOcean, isLava, era,
                waterDepthAt, isBlocked, regionAt, placed);
            PlaceMany(ref rng, UnderwaterFeatureKind.CoralReef, coralTarget, planet.Radius, isOcean, isLava, era,
                waterDepthAt, isBlocked, regionAt, placed);
            PlaceMany(ref rng, UnderwaterFeatureKind.KelpForest, kelpTarget, planet.Radius, isOcean, isLava, era,
                waterDepthAt, isBlocked, regionAt, placed);

            return new UnderwaterLayout(placed, ComputeHash(placed));
        }

        private static void PlaceMany(
            ref Pcg32 rng,
            UnderwaterFeatureKind kind,
            int count,
            float planetRadiusM,
            bool isOcean,
            bool isLava,
            WorldEra era,
            Func<float3, float> waterDepthAt,
            Func<float3, float, bool> isBlocked,
            Func<float3, int> regionAt,
            List<UnderwaterFeature> placed)
        {
            for (int i = 0; i < count; i++)
            {
                DrawDimensions(ref rng, kind, out float radiusM, out int phaseOffsetMs);
                for (int attempt = 0; attempt < SiteAttempts; attempt++)
                {
                    float3 dir = UniformSphere(ref rng);
                    float depthM = waterDepthAt(dir);
                    if (!DepthMatches(kind, depthM, isOcean, isLava)) continue;
                    if (isBlocked(dir, radiusM + 4f)) continue;
                    if (OverlapsExisting(dir, radiusM, planetRadiusM, placed)) continue;

                    int region = math.max(0, regionAt(dir));
                    placed.Add(new UnderwaterFeature(placed.Count, kind, dir, radiusM, depthM, phaseOffsetMs, era, region));
                    break;
                }
            }
        }

        private static void DrawDimensions(ref Pcg32 rng, UnderwaterFeatureKind kind, out float radiusM, out int phaseOffsetMs)
        {
            phaseOffsetMs = 0;
            switch (kind)
            {
                case UnderwaterFeatureKind.CoralReef:
                    radiusM = rng.NextInt(6, 11);
                    break;
                case UnderwaterFeatureKind.DeepSeaVent:
                    radiusM = 4f;
                    phaseOffsetMs = rng.NextInt(0, UnderwaterRules.VentCycleMs);
                    break;
                case UnderwaterFeatureKind.WhaleFall:
                    radiusM = 7f;
                    break;
                case UnderwaterFeatureKind.Shipwreck:
                    radiusM = 8f;
                    break;
                case UnderwaterFeatureKind.KelpForest:
                    radiusM = rng.NextInt(7, 13);
                    break;
                default:
                    radiusM = 6f;
                    break;
            }
        }

        private static bool DepthMatches(UnderwaterFeatureKind kind, float depthM, bool isOcean, bool isLava)
        {
            if (depthM <= UnderwaterRules.FeatureMinDepthM) return false;
            switch (kind)
            {
                case UnderwaterFeatureKind.CoralReef:
                    return depthM <= 12f;
                case UnderwaterFeatureKind.KelpForest:
                    return depthM <= 10f;
                case UnderwaterFeatureKind.DeepSeaVent:
                    return (isOcean || isLava) || depthM > 8f;
                case UnderwaterFeatureKind.WhaleFall:
                    return depthM > 6f;
                case UnderwaterFeatureKind.Shipwreck:
                    return true;
                default:
                    return false;
            }
        }

        private static bool OverlapsExisting(float3 dir, float radiusM, float planetRadiusM, List<UnderwaterFeature> placed)
        {
            for (int i = 0; i < placed.Count; i++)
            {
                UnderwaterFeature other = placed[i];
                float distM = math.acos(math.clamp(math.dot(dir, other.Center), -1f, 1f)) * planetRadiusM;
                if (distM < radiusM + other.RadiusM + FeatureGapM) return true;
            }

            return false;
        }

        private static float3 UniformSphere(ref Pcg32 rng)
        {
            float z = rng.NextInt(-10000, 10001) / 10000f;
            float phi = rng.NextInt(0, 36000) * (2f * math.PI / 36000f);
            float r = math.sqrt(math.max(0f, 1f - z * z));
            return math.normalize(new float3(r * math.cos(phi), z, r * math.sin(phi)));
        }

        private static ulong ComputeHash(List<UnderwaterFeature> features)
        {
            ulong h = 14695981039346656037UL;
            Mix(ref h, (ulong)GeneratorVersion);
            Mix(ref h, (ulong)features.Count);
            for (int i = 0; i < features.Count; i++)
            {
                UnderwaterFeature f = features[i];
                Mix(ref h, (ulong)f.Id);
                Mix(ref h, (ulong)f.Kind);
                Mix(ref h, (ulong)f.Region);
                Mix(ref h, (ulong)math.round(f.RadiusM * 10f));
                Mix(ref h, (ulong)f.PhaseOffsetMs);
                Mix(ref h, (ulong)f.Era);
            }

            return h;
        }

        private static void Mix(ref ulong h, ulong v)
        {
            h ^= v;
            h *= 1099511628211UL;
        }
    }
}
