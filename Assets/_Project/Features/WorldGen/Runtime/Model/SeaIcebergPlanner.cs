using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Cosmimera.Planet;
using Unity.Mathematics;

namespace Cosmimera.WorldGen
{
    /// <summary>
    /// Deterministically places floating sea icebergs across cold/polar ocean waters (P3-28).
    /// REQ: docs/design/planet-world.md#寒帶地形.
    /// </summary>
    /// <remarks>
    /// Determinism: own stream <c>Pcg32(seed, 0x49434542UL)</c> ("ICEB"), independent of all other planners so
    /// existing terrain, settlement, scatter, and underwater snapshots remain bit-identical.
    /// Pre: valid PlanetConfig, seed, planetTypeId, waterDepthAt, and isBlocked callbacks.
    /// Post: icebergs obey latitude rules (global on ice_crystal_planet, |y| &gt; ColdBandY on other ocean planets,
    ///       empty on lava_planet and cradle_planet), minimum depth, clearance, and non-overlap invariants.
    /// Side effects: none.
    /// </remarks>
    public static class SeaIcebergPlanner
    {
        /// <summary>Version of the sea iceberg generator; bump when outputs for identical inputs change.</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const int GeneratorVersion = 1;

        /// <summary>Minimum sea depth (m) required to float an iceberg clear of the beach.</summary>
        /// <remarks>Pre: none. Post: 3f. Side effects: none.</remarks>
        public const float MinDepthM = 3.0f;

        /// <summary>Minimum surface gap (m) between neighboring iceberg footprints.</summary>
        /// <remarks>Pre: none. Post: 10f. Side effects: none.</remarks>
        public const float FeatureGapM = 10.0f;

        /// <summary>Number of procedural iceberg silhouette variants.</summary>
        /// <remarks>Pre: none. Post: 3. Side effects: none.</remarks>
        public const int VariantCount = 3;

        private const ulong StreamId = 0x49434542UL; // "ICEB"
        private const float BlockedClearanceM = 6.0f;
        private const int SiteAttempts = 64;

        /// <summary>Plans floating sea icebergs for one planet run.</summary>
        /// <remarks>
        /// Pre: planet.IsValid; waterDepthAt and isBlocked non-null.
        ///      <paramref name="waterDepthAt"/> returns seaLevel - groundAltitude (&gt; 0 underwater, &lt;= 0 on land).
        /// Post: returns <see cref="SeaIcebergLayout.Empty"/> for lava_planet and cradle_planet; otherwise every placed
        ///       iceberg has water depth &gt;= <see cref="MinDepthM"/>, satisfies the latitude belt rule, clears
        ///       blocked zones by radius + 6 m, and clears other icebergs by rA + rB + <see cref="FeatureGapM"/>.
        ///       Deterministic for identical inputs.
        /// Side effects: none.
        /// </remarks>
        public static SeaIcebergLayout Plan(
            in PlanetConfig planet,
            ulong seed,
            string planetTypeId,
            Func<float3, float> waterDepthAt,
            Func<float3, float, bool> isBlocked)
        {
            Contract.Requires(planet.IsValid, "planet must be valid");
            Contract.Requires(waterDepthAt != null && isBlocked != null, "placement callbacks must not be null");

            if (planetTypeId == "lava_planet" || planetTypeId == "cradle_planet")
            {
                return SeaIcebergLayout.Empty;
            }

            bool isIcePlanet = planetTypeId == "ice_crystal_planet";
            float areaScale = math.clamp((planet.Radius / 640f) * (planet.Radius / 640f), 0.4f, 4f);
            int targetCount = isIcePlanet
                ? math.max(6, (int)math.round(16f * areaScale))
                : math.max(3, (int)math.round(8f * areaScale));

            var rng = new Pcg32(seed, StreamId);
            var placed = new List<SeaIceberg>(targetCount);

            for (int i = 0; i < targetCount; i++)
            {
                float radiusM = 3.5f + rng.NextInt(0, 56) * 0.1f;          // [3.5, 9.0]
                float crownHeightM = 2.2f + rng.NextInt(0, 54) * 0.1f;     // [2.2, 7.5]
                float yawRad = rng.NextInt(0, 36000) * (2f * math.PI / 36000f);
                int variant = rng.NextInt(0, VariantCount);

                for (int attempt = 0; attempt < SiteAttempts; attempt++)
                {
                    float3 dir = SampleDirection(ref rng, isIcePlanet);
                    float depthM = waterDepthAt(dir);
                    if (!math.isfinite(depthM) || depthM < MinDepthM) continue;
                    if (isBlocked(dir, radiusM + BlockedClearanceM)) continue;
                    if (OverlapsExisting(dir, radiusM, planet.Radius, placed)) continue;

                    float keelDepthM = math.max(1.5f, math.min(depthM * 0.75f, crownHeightM * 1.6f));
                    placed.Add(new SeaIceberg(placed.Count, dir, radiusM, crownHeightM, keelDepthM, yawRad, variant));
                    break;
                }
            }

            return new SeaIcebergLayout(placed, ComputeHash(placed));
        }

        private static float3 SampleDirection(ref Pcg32 rng, bool globalLatitude)
        {
            float z;
            if (globalLatitude)
            {
                z = rng.NextInt(-10000, 10001) / 10000f;
            }
            else
            {
                // Sample strictly inside polar belts |y| > ColdBandY (0.7f) so non-ice planets never waste attempts.
                float minAbsY = TemplatePlanner.ColdBandY + 0.005f;
                int sign = rng.NextInt(0, 2) == 0 ? -1 : 1;
                float t = rng.NextInt(0, 10001) / 10000f;
                z = sign * (minAbsY + t * (1f - minAbsY));
            }

            float phi = rng.NextInt(0, 36000) * (2f * math.PI / 36000f);
            float r = math.sqrt(math.max(0f, 1f - z * z));
            return math.normalize(new float3(r * math.cos(phi), z, r * math.sin(phi)));
        }

        private static bool OverlapsExisting(float3 dir, float radiusM, float planetRadiusM, List<SeaIceberg> placed)
        {
            for (int i = 0; i < placed.Count; i++)
            {
                SeaIceberg other = placed[i];
                float distM = math.acos(math.clamp(math.dot(dir, other.Center), -1f, 1f)) * planetRadiusM;
                if (distM < radiusM + other.RadiusM + FeatureGapM)
                {
                    return true;
                }
            }

            return false;
        }

        private static ulong ComputeHash(List<SeaIceberg> icebergs)
        {
            ulong h = 14695981039346656037UL;
            Mix(ref h, (ulong)GeneratorVersion);
            Mix(ref h, (ulong)icebergs.Count);
            for (int i = 0; i < icebergs.Count; i++)
            {
                SeaIceberg ib = icebergs[i];
                Mix(ref h, (ulong)ib.Id);
                Mix(ref h, (ulong)ib.Variant);
                Mix(ref h, (ulong)math.round(ib.RadiusM * 10f));
                Mix(ref h, (ulong)math.round(ib.CrownHeightM * 10f));
                Mix(ref h, (ulong)math.round(ib.KeelDepthM * 10f));
                Mix(ref h, (ulong)math.round(ib.YawRad * 100f));
                Mix(ref h, (ulong)math.round((ib.Center.x + 1f) * 10000f));
                Mix(ref h, (ulong)math.round((ib.Center.y + 1f) * 10000f));
                Mix(ref h, (ulong)math.round((ib.Center.z + 1f) * 10000f));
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
