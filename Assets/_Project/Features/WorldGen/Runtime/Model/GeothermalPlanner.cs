using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Cosmimera.Planet;
using Unity.Mathematics;

namespace Cosmimera.WorldGen
{
    /// <summary>
    /// Deterministically places the seven volcanic/geothermal surface features for a run.
    /// REQ: docs/design/planet-world.md#火山地熱.
    /// </summary>
    /// <remarks>
    /// Determinism: own stream <c>Pcg32(seed, 'V')</c>, independent of all other planners. Feature kind, strip width/length,
    /// and cycle phase offset are drawn from integer ranges before site rejection. Never reads terrain height (ADR-0007).
    /// Pre: valid PlanetConfig, seed, planetTypeId, and spatial callbacks passed to Plan.
    /// Post: deterministic GeothermalLayout respecting landing/feature separation.
    /// Side effects: none.
    /// </remarks>
    public static class GeothermalPlanner
    {
        /// <summary>Version of the geothermal layout generator; bump when outputs for the same inputs change.</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const int GeneratorVersion = 1;

        private const ulong StreamId = 'V';
        private const float LandingGapM = 28f;
        private const float FeatureGapM = 6f;
        private const int SiteAttempts = 32;

        private static readonly GeothermalKind[] VolcanicKinds =
        {
            GeothermalKind.LavaFlow,
            GeothermalKind.AshPlain,
            GeothermalKind.MudVolcano,
            GeothermalKind.Geyser,
            GeothermalKind.SulfurVent,
            GeothermalKind.HotSpring,
            GeothermalKind.GasVent,
        };

        // Non-volcanic planets only spawn sparse non-lava geothermal features (hot springs, geysers, mud, gas, sulfur).
        private static readonly GeothermalKind[] SparseKinds =
        {
            GeothermalKind.HotSpring,
            GeothermalKind.Geyser,
            GeothermalKind.MudVolcano,
            GeothermalKind.SulfurVent,
            GeothermalKind.GasVent,
        };

        /// <summary>Plans all volcanic/geothermal features on the planet.</summary>
        /// <remarks>
        /// Pre: planet.IsValid; plan != null; isSea, isBlocked, isVolcanicTerrain, regionAt non-null.
        /// Post: returned layout has no feature on sea, inside blocked areas (settlements/roads/landmarks), within
        ///       LandingGapM of the landing site, or overlapping another geothermal feature. Same inputs produce identical
        ///       positions, kinds, phase offsets, and Hash.
        /// Side effects: none.
        /// </remarks>
        public static GeothermalLayout Plan(
            in PlanetConfig planet,
            ulong seed,
            float3 landingDirection,
            bool lavaPlanet,
            Func<float3, bool> isSea,
            Func<float3, float, bool> isBlocked,
            Func<float3, bool> isVolcanicTerrain,
            Func<float3, int> regionAt)
        {
            Contract.Requires(planet.IsValid, "planet must be valid");
            Contract.Requires(math.all(math.isfinite(landingDirection)) && math.abs(math.length(landingDirection) - 1f) < 1e-2f,
                "landingDirection must be unit");
            Contract.Requires(isSea != null && isBlocked != null && isVolcanicTerrain != null && regionAt != null,
                "placement predicates must not be null");

            var rng = new Pcg32(seed, StreamId);
            float areaScale = math.clamp((planet.Radius / 640f) * (planet.Radius / 640f), 0.35f, 4f);
            int targetVolcanic = lavaPlanet
                ? math.max(14, (int)math.round(28f * areaScale))
                : math.max(7, (int)math.round(14f * areaScale));
            int targetSparse = lavaPlanet ? 0 : math.max(4, (int)math.round(7f * areaScale));

            var placed = new List<GeothermalFeature>(targetVolcanic + targetSparse);
            float3 landing = landingDirection;

            // 1. Volcanic features: lava planet anywhere on land; other planets on volcanic landform stamps.
            for (int i = 0; i < targetVolcanic; i++)
            {
                GeothermalKind kind = VolcanicKinds[i < VolcanicKinds.Length ? i : rng.NextInt(0, VolcanicKinds.Length)];
                DrawDimensions(ref rng, kind, out float radiusM, out float lengthM, out int phaseOffsetMs, out int headingTenths);
                float clearanceM = ClearanceRadius(kind, radiusM, lengthM);

                for (int attempt = 0; attempt < SiteAttempts; attempt++)
                {
                    float3 dir = UniformSphere(ref rng);
                    if (!lavaPlanet && !isVolcanicTerrain(dir)) continue;
                    if (!SiteValid(dir, clearanceM, planet.Radius, landing, isSea, isBlocked, placed)) continue;

                    PlanetFrame frame = PlanetFrame.FromUp(dir);
                    float bearing = headingTenths * (math.PI / 1800f);
                    float3 along = math.normalize(frame.East * math.cos(bearing) + frame.North * math.sin(bearing));
                    int region = math.max(0, regionAt(dir));
                    placed.Add(new GeothermalFeature(placed.Count, kind, dir, along, radiusM, lengthM, phaseOffsetMs, region));
                    break;
                }
            }

            // 2. Sparse geothermal pockets on non-lava planets (hot springs, geysers, mud volcanoes, sulfur/gas vents).
            for (int i = 0; i < targetSparse; i++)
            {
                GeothermalKind kind = SparseKinds[i < SparseKinds.Length ? i : rng.NextInt(0, SparseKinds.Length)];
                DrawDimensions(ref rng, kind, out float radiusM, out float lengthM, out int phaseOffsetMs, out int headingTenths);
                float clearanceM = ClearanceRadius(kind, radiusM, lengthM);

                for (int attempt = 0; attempt < SiteAttempts; attempt++)
                {
                    float3 dir = UniformSphere(ref rng);
                    if (!SiteValid(dir, clearanceM, planet.Radius, landing, isSea, isBlocked, placed)) continue;

                    PlanetFrame frame = PlanetFrame.FromUp(dir);
                    float bearing = headingTenths * (math.PI / 1800f);
                    float3 along = math.normalize(frame.East * math.cos(bearing) + frame.North * math.sin(bearing));
                    int region = math.max(0, regionAt(dir));
                    placed.Add(new GeothermalFeature(placed.Count, kind, dir, along, radiusM, lengthM, phaseOffsetMs, region));
                    break;
                }
            }

            return new GeothermalLayout(placed, ComputeHash(placed));
        }

        private static void DrawDimensions(ref Pcg32 rng, GeothermalKind kind, out float radiusM, out float lengthM,
            out int phaseOffsetMs, out int headingTenths)
        {
            headingTenths = rng.NextInt(0, 1800);
            phaseOffsetMs = 0;
            lengthM = 0f;
            switch (kind)
            {
                case GeothermalKind.LavaFlow:
                    // Width 4–6 m -> half-width 2.0–3.0 m; length 14–28 m.
                    radiusM = rng.NextInt(20, 31) * 0.1f;
                    lengthM = rng.NextInt(14, 29);
                    break;
                case GeothermalKind.AshPlain:
                    radiusM = rng.NextInt(8, 15);
                    break;
                case GeothermalKind.MudVolcano:
                    radiusM = GeothermalRules.MudVolcanoRadiusM;
                    phaseOffsetMs = rng.NextInt(0, GeothermalRules.MudCycleMs);
                    break;
                case GeothermalKind.Geyser:
                    radiusM = GeothermalRules.GeyserRadiusM;
                    phaseOffsetMs = rng.NextInt(0, GeothermalRules.GeyserCycleMs);
                    break;
                case GeothermalKind.SulfurVent:
                    radiusM = GeothermalRules.SulfurVentRadiusM;
                    break;
                case GeothermalKind.HotSpring:
                    radiusM = GeothermalRules.HotSpringRadiusM;
                    break;
                case GeothermalKind.GasVent:
                    radiusM = GeothermalRules.GasVentRadiusM;
                    break;
                default:
                    radiusM = 4f;
                    break;
            }
        }

        private static float ClearanceRadius(GeothermalKind kind, float radiusM, float lengthM) =>
            kind == GeothermalKind.LavaFlow ? lengthM * 0.5f + radiusM : radiusM;

        private static bool SiteValid(float3 dir, float clearanceM, float planetRadiusM, float3 landing,
            Func<float3, bool> isSea, Func<float3, float, bool> isBlocked, List<GeothermalFeature> placed)
        {
            if (isSea(dir)) return false;
            float landingDistM = math.acos(math.clamp(math.dot(dir, landing), -1f, 1f)) * planetRadiusM;
            if (landingDistM < LandingGapM + clearanceM) return false;
            if (isBlocked(dir, clearanceM + 2f)) return false;

            for (int i = 0; i < placed.Count; i++)
            {
                GeothermalFeature other = placed[i];
                float otherClear = ClearanceRadius(other.Kind, other.RadiusM, other.LengthM);
                float distM = math.acos(math.clamp(math.dot(dir, other.Center), -1f, 1f)) * planetRadiusM;
                if (distM < clearanceM + otherClear + FeatureGapM) return false;
            }

            return true;
        }

        private static float3 UniformSphere(ref Pcg32 rng)
        {
            // Integer-derived spherical coordinates (deterministic across platforms).
            float z = rng.NextInt(-10000, 10001) / 10000f;
            float phi = rng.NextInt(0, 36000) * (2f * math.PI / 36000f);
            float r = math.sqrt(math.max(0f, 1f - z * z));
            return math.normalize(new float3(r * math.cos(phi), z, r * math.sin(phi)));
        }

        private static ulong ComputeHash(List<GeothermalFeature> features)
        {
            ulong h = 14695981039346656037UL;
            Mix(ref h, (ulong)GeneratorVersion);
            Mix(ref h, (ulong)features.Count);
            for (int i = 0; i < features.Count; i++)
            {
                GeothermalFeature f = features[i];
                Mix(ref h, (ulong)f.Id);
                Mix(ref h, (ulong)f.Kind);
                Mix(ref h, (ulong)f.Region);
                Mix(ref h, (ulong)math.round(f.RadiusM * 10f));
                Mix(ref h, (ulong)math.round(f.LengthM * 10f));
                Mix(ref h, (ulong)f.PhaseOffsetMs);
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
