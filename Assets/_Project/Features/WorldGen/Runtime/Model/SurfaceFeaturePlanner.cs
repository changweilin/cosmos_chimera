using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Cosmimera.Planet;
using Unity.Mathematics;

namespace Cosmimera.WorldGen
{
    /// <summary>
    /// Deterministically places general-surface landform features (P3-45 cavern rock shelves, ordinary cave mouths,
    /// karst tiankeng return ramps; P3-47 eternal_day salt crust / brine pools and eternal_night sea-ice floes /
    /// geothermal polynyas) without touching any existing generator stream or dungeon entrance.
    /// REQ: docs/design/landform-identity.md.
    /// </summary>
    /// <remarks>
    /// Uses independent stream <c>Pcg32(seed, 0x53464541UL)</c> ("SFEA").
    /// Pre: valid PlanetConfig and optional templates/geothermal inputs.
    /// Post: deterministic <see cref="SurfaceFeatureLayout"/>; every feature has TriggersDungeon == false.
    /// Side effects: none.
    /// </remarks>
    public static class SurfaceFeaturePlanner
    {
        /// <summary>Version of the surface feature layout generator.</summary>
        /// <remarks>Pre: none. Post: constant &gt;= 1. Side effects: none.</remarks>
        public const int GeneratorVersion = 1;

        private const ulong StreamId = 0x53464541UL; // "SFEA"
        private const float LandingClearanceM = 18f;
        private const float MaxReturnRampSlopeDeg = 28f;

        /// <summary>Plans surface landform features for all relevant stamps in <paramref name="templates"/>.</summary>
        /// <remarks>
        /// Pre: planet.IsValid; groundAltitude non-null when templates non-null.
        /// Post: returns <see cref="SurfaceFeatureLayout.Empty"/> if templates is null or empty.
        ///       Otherwise places cavern_outer shelves &amp; non-dungeon cave mouths, karst return ramps,
        ///       conditional eternal_day salt/brine features, and conditional eternal_night sea ice / polynyas.
        ///       Every cavern_outer / ordinary cave mouth feature passes <see cref="GeneralLandformRules.EvaluateEntranceSeparation"/>.
        /// Side effects: none.
        /// </remarks>
        public static SurfaceFeatureLayout Plan(
            in PlanetConfig planet,
            ulong seed,
            string planetTypeId,
            PlanetTemplates templates,
            Func<float3, float> groundAltitude,
            Func<float3, bool> isBlocked = null,
            GeothermalLayout geothermal = null,
            float seaLevelM = 0f,
            float3? landingDirection = null,
            bool forceEternalNightGeothermal = false)
        {
            Contract.Requires(planet.IsValid, "planet must be valid");
            if (templates == null || templates.StampIds.Count == 0)
            {
                return SurfaceFeatureLayout.Empty;
            }

            Contract.Requires(groundAltitude != null, "groundAltitude is required when templates are provided");
            string resolvedType = string.IsNullOrEmpty(planetTypeId) ? "verdant_planet" : planetTypeId;
            var rng = new Pcg32(seed, StreamId);
            var placed = new List<SurfaceFeature>();
            TemplateView view = templates.View;

            for (int i = 0; i < templates.StampIds.Count; i++)
            {
                string kind = LandformSynth.KindOf(templates.StampIds[i]);
                TemplateStamp stamp = view.Stamp(i);

                if (kind == "cave" || kind == "cavern_outer")
                {
                    PlaceCavernOuterFeatures(planet.Radius, stamp, view, ref rng, groundAltitude, isBlocked, landingDirection, placed);
                }
                else if (kind == "karst")
                {
                    PlaceKarstReturnRamps(planet.Radius, stamp, view, ref rng, groundAltitude, isBlocked, landingDirection, placed);
                }
                else if (kind == "eternal_day")
                {
                    PlaceEternalDayFeatures(planet.Radius, seed, resolvedType, stamp, view, ref rng, seaLevelM, groundAltitude, isBlocked, landingDirection, placed);
                }
                else if (kind == "eternal_night")
                {
                    PlaceEternalNightFeatures(planet.Radius, resolvedType, stamp, view, ref rng, geothermal, seaLevelM, groundAltitude, isBlocked, landingDirection, forceEternalNightGeothermal, placed);
                }
            }

            return new SurfaceFeatureLayout(placed, ComputeHash(placed));
        }

        private static void PlaceCavernOuterFeatures(
            float radiusM,
            in TemplateStamp stamp,
            in TemplateView view,
            ref Pcg32 rng,
            Func<float3, float> groundAltitude,
            Func<float3, bool> isBlocked,
            float3? landingDir,
            List<SurfaceFeature> placed)
        {
            // Enforce rule separation explicitly before creating any ordinary cave mouth.
            EntranceSeparationResult sep = GeneralLandformRules.EvaluateEntranceSeparation(
                "cavern_outer",
                requestsDungeonTrigger: false,
                appliesGlobalDungeonWalls: false,
                isOrdinarySurfaceCaveMouth: true);
            if (!sep.IsValid) return;

            var bankCandidates = new List<(float3 dir, float3 tangent)>();
            for (int gy = -8; gy <= 8; gy++)
            {
                for (int gx = -8; gx <= 8; gx++)
                {
                    float u = gx * 0.08f;
                    float v = gy * 0.08f;
                    float3 dir = StampDirection(stamp, u, v);
                    if (view.IsSea(dir)) continue;
                    float river = view.River(dir);
                    if (river < 0.22f) continue;
                    if (!IsSiteClear(dir, 6f, radiusM, isBlocked, landingDir, placed, 14f)) continue;

                    float3 tangent = FindRiverTangent(stamp, view, u, v, dir);
                    bankCandidates.Add((dir, tangent));
                }
            }

            // Fallback dry interior sites near center when a stamp sample misses the narrow river channel.
            if (bankCandidates.Count == 0)
            {
                for (int k = 0; k < 16; k++)
                {
                    float a = k * (2f * math.PI / 16f);
                    float3 dir = StampDirection(stamp, math.cos(a) * 0.25f, math.sin(a) * 0.25f);
                    if (view.IsSea(dir) || !IsSiteClear(dir, 6f, radiusM, isBlocked, landingDir, placed, 14f)) continue;
                    float3 facing = TangentOrDefault(stamp.Up, dir);
                    bankCandidates.Add((dir, facing));
                }
            }

            if (bankCandidates.Count == 0) return;

            // 1–2 ordinary spring cave mouths (never trigger a dungeon).
            int mouthTarget = math.min(2, math.max(1, bankCandidates.Count / 6 + 1));
            int mouthsPlaced = 0;
            for (int attempt = 0; attempt < bankCandidates.Count && mouthsPlaced < mouthTarget; attempt++)
            {
                int idx = (attempt * 7 + (int)rng.NextUInt((uint)bankCandidates.Count)) % bankCandidates.Count;
                (float3 dir, float3 facing) = bankCandidates[idx];
                if (!IsSiteClear(dir, 6.5f, radiusM, isBlocked, landingDir, placed, 20f)) continue;

                float r = 4.2f + rng.NextInt(0, 12) * 0.1f;
                float h = 3.8f + rng.NextInt(0, 10) * 0.1f;
                float len = 6.0f + rng.NextInt(0, 20) * 0.1f;
                placed.Add(new SurfaceFeature(placed.Count, SurfaceFeatureKind.OrdinaryCaveMouth, "cavern_outer",
                    dir, facing, r, h, len, triggersDungeon: false, solid: true));
                mouthsPlaced++;
            }

            // 2–4 overhanging rock shelves along the spring corridor.
            int shelfTarget = math.min(4, math.max(2, bankCandidates.Count / 4));
            int shelvesPlaced = 0;
            for (int attempt = 0; attempt < bankCandidates.Count && shelvesPlaced < shelfTarget; attempt++)
            {
                int idx = (attempt * 5 + (int)rng.NextUInt((uint)bankCandidates.Count)) % bankCandidates.Count;
                (float3 dir, float3 facing) = bankCandidates[idx];
                if (!IsSiteClear(dir, 6.0f, radiusM, isBlocked, landingDir, placed, 16f)) continue;

                float r = 4.5f + rng.NextInt(0, 16) * 0.1f;
                float h = 3.4f + rng.NextInt(0, 9) * 0.1f; // tall enough for player (1.8m) to walk underneath
                float len = 8.0f + rng.NextInt(0, 30) * 0.1f;
                placed.Add(new SurfaceFeature(placed.Count, SurfaceFeatureKind.RockShelf, "cavern_outer",
                    dir, facing, r, h, len, triggersDungeon: false, solid: true));
                shelvesPlaced++;
            }
        }

        private static void PlaceKarstReturnRamps(
            float radiusM,
            in TemplateStamp stamp,
            in TemplateView view,
            ref Pcg32 rng,
            Func<float3, float> groundAltitude,
            Func<float3, bool> isBlocked,
            float3? landingDir,
            List<SurfaceFeature> placed)
        {
            // Sample stamp core on a coarse grid to locate low tiankeng pit floors with higher rims nearby.
            const int half = 7;
            var pits = new List<(float3 pitDir, float3 rimDir, float dropM)>();
            for (int gy = -half; gy <= half; gy++)
            {
                for (int gx = -half; gx <= half; gx++)
                {
                    float u = gx * 0.085f;
                    float v = gy * 0.085f;
                    float3 dir = StampDirection(stamp, u, v);
                    if (view.IsSea(dir)) continue;

                    float h = groundAltitude(dir);
                    float bestRimH = h;
                    float3 bestRimDir = dir;
                    for (int k = 0; k < 8; k++)
                    {
                        float a = k * (2f * math.PI / 8f);
                        float3 rim = StampDirection(stamp, u + math.cos(a) * 0.10f, v + math.sin(a) * 0.10f);
                        if (view.IsSea(rim)) continue;
                        float rh = groundAltitude(rim);
                        if (rh > bestRimH)
                        {
                            bestRimH = rh;
                            bestRimDir = rim;
                        }
                    }

                    float drop = bestRimH - h;
                    if (drop >= 2.0f)
                    {
                        pits.Add((dir, bestRimDir, drop));
                    }
                }
            }

            pits.Sort((a, b) => b.dropM.CompareTo(a.dropM));

            // Always ensure at least 1 walkable return ramp inside the karst stamp core.
            int rampsPlaced = 0;
            for (int i = 0; i < pits.Count && rampsPlaced < 2; i++)
            {
                (float3 pitDir, float3 rimDir, float drop) = pits[i];
                float3 mid = math.normalize(pitDir + rimDir);
                if (!IsSiteClear(mid, 6f, radiusM, isBlocked, landingDir, placed, 28f)) continue;

                float3 facing = TangentOrDefault(rimDir - pitDir, mid);
                float minLenForSlope = drop / math.tan(math.radians(MaxReturnRampSlopeDeg));
                float len = math.clamp(minLenForSlope + 2f, 10f, 26f);
                float widthHalf = 3.0f + rng.NextInt(0, 10) * 0.1f;
                placed.Add(new SurfaceFeature(placed.Count, SurfaceFeatureKind.KarstReturnRamp, "karst",
                    mid, facing, widthHalf, math.max(2.2f, drop), len, triggersDungeon: false, solid: true));
                rampsPlaced++;
            }

            if (rampsPlaced == 0)
            {
                float3 fallback = stamp.Center;
                if (!view.IsSea(fallback) && IsSiteClear(fallback, 5f, radiusM, isBlocked, landingDir, placed, 10f))
                {
                    float3 facing = TangentOrDefault(stamp.Right, fallback);
                    placed.Add(new SurfaceFeature(placed.Count, SurfaceFeatureKind.KarstReturnRamp, "karst",
                        fallback, facing, 3.2f, 3.2f, 12.0f, triggersDungeon: false, solid: true));
                }
            }
        }

        private static void PlaceEternalDayFeatures(
            float radiusM,
            ulong seed,
            string planetTypeId,
            in TemplateStamp stamp,
            in TemplateView view,
            ref Pcg32 rng,
            float seaLevelM,
            Func<float3, float> groundAltitude,
            Func<float3, bool> isBlocked,
            float3? landingDir,
            List<SurfaceFeature> placed)
        {
            PlanetBiomeClimate climate = PlanetBiome.ClimateFor(planetTypeId);
            float moisture = PlanetBiome.SampleMoisture(seed, stamp.Center, planetTypeId);
            int moisturePermille = (int)math.round(moisture * 1000f);
            int evaporationPermille = (int)math.round(climate.BaseTemperature * 950f);
            int waterSupplyPermille = moisturePermille;
            int tempC = (int)math.round(math.lerp(-18f, 44f, climate.BaseTemperature));

            var ctx = new EnvironmentSiteContext(
                "eternal_day",
                planetTypeId,
                AtmosphereState.Breathable,
                LiquidWaterState.PersistentLiquid,
                climate.IsTwilight ? IlluminationRegime.ConstantEternalDay : IlluminationRegime.SeasonalPolar,
                climate.IsTwilight ? ActiveSourceFlags.OrbitMatchesConstantLight : ActiveSourceFlags.None,
                HistoricalRelicFlags.None,
                moisturePermille,
                tempC);

            CoastalConditionState state = GeneralLandformRules.EvaluateCoastalConditions(ctx, evaporationPermille, waterSupplyPermille);
            if (!state.HasSaltCrust && !state.HasBrinePools)
            {
                return;
            }

            int ridgesPlaced = 0;
            int poolsPlaced = 0;
            for (int k = 0; k < 24 && (ridgesPlaced < 3 || poolsPlaced < 2); k++)
            {
                float a = rng.NextFloat() * 2f * math.PI;
                float r = 0.08f + rng.NextFloat() * 0.48f;
                float3 dir = StampDirection(stamp, math.cos(a) * r, math.sin(a) * r);
                if (view.IsSea(dir)) continue;

                float alt = groundAltitude(dir) - seaLevelM;
                if (alt < 0.3f || alt > 8.5f) continue;
                if (!IsSiteClear(dir, 5f, radiusM, isBlocked, landingDir, placed, 14f)) continue;

                float3 facing = TangentOrDefault(stamp.Up, dir);
                if (poolsPlaced < 2 && (k & 1) == 0 && state.HasBrinePools)
                {
                    placed.Add(new SurfaceFeature(placed.Count, SurfaceFeatureKind.BrinePool, "eternal_day",
                        dir, facing, 4.5f + rng.NextInt(0, 20) * 0.1f, 0.2f, 0f, triggersDungeon: false, solid: false));
                    poolsPlaced++;
                }
                else if (ridgesPlaced < 3 && state.HasSaltCrust)
                {
                    placed.Add(new SurfaceFeature(placed.Count, SurfaceFeatureKind.SaltCrustRidge, "eternal_day",
                        dir, facing, 2.8f + rng.NextInt(0, 12) * 0.1f, 0.45f, 9.0f + rng.NextInt(0, 35) * 0.1f,
                        triggersDungeon: false, solid: true));
                    ridgesPlaced++;
                }
            }
        }

        private static void PlaceEternalNightFeatures(
            float radiusM,
            string planetTypeId,
            in TemplateStamp stamp,
            in TemplateView view,
            ref Pcg32 rng,
            GeothermalLayout geothermal,
            float seaLevelM,
            Func<float3, float> groundAltitude,
            Func<float3, bool> isBlocked,
            float3? landingDir,
            bool forceGeothermal,
            List<SurfaceFeature> placed)
        {
            PlanetBiomeClimate climate = PlanetBiome.ClimateFor(planetTypeId);
            float absLat = math.abs(stamp.Center.y);
            int tempC = (int)math.round(math.lerp(-22f, 34f, math.saturate(climate.BaseTemperature - absLat * 0.48f)));

            bool hasGeothermal = forceGeothermal || climate.IsVolcanic;
            if (!hasGeothermal && geothermal != null)
            {
                for (int i = 0; i < geothermal.Features.Count; i++)
                {
                    float d = math.acos(math.clamp(math.dot(stamp.Center, geothermal.Features[i].Center), -1f, 1f)) * radiusM;
                    if (d <= 220f)
                    {
                        hasGeothermal = true;
                        break;
                    }
                }
            }

            ActiveSourceFlags sources = hasGeothermal
                ? ActiveSourceFlags.GeothermalHeat | ActiveSourceFlags.ChemosyntheticProducers
                : ActiveSourceFlags.None;
            if (climate.IsTwilight) sources |= ActiveSourceFlags.OrbitMatchesConstantLight;

            var ctx = new EnvironmentSiteContext(
                "eternal_night",
                planetTypeId,
                AtmosphereState.Breathable,
                LiquidWaterState.PersistentLiquid,
                climate.IsTwilight ? IlluminationRegime.ConstantEternalNight : IlluminationRegime.SeasonalPolar,
                sources,
                HistoricalRelicFlags.None,
                (int)math.round(climate.BaseMoisture * 1000f),
                tempC);

            CoastalConditionState state = GeneralLandformRules.EvaluateCoastalConditions(ctx, evaporationPermille: 100, waterSupplyPermille: 600);
            if (!state.HasSeaIce && !state.HasGeothermalOpenWater)
            {
                return;
            }

            var seaCandidates = new List<float3>();
            for (int gy = -7; gy <= 7; gy++)
            {
                for (int gx = -7; gx <= 7; gx++)
                {
                    float3 dir = StampDirection(stamp, gx * 0.09f, gy * 0.09f);
                    if (!view.IsSea(dir)) continue;
                    float depth = seaLevelM - groundAltitude(dir);
                    if (depth < 0.8f) continue;
                    if (isBlocked != null && isBlocked(dir)) continue;
                    seaCandidates.Add(dir);
                }
            }

            if (seaCandidates.Count == 0) return;

            float3? polynyaCenter = null;
            float polynyaRadius = 0f;
            if (state.HasGeothermalOpenWater)
            {
                int idx = (int)rng.NextUInt((uint)seaCandidates.Count);
                float3 pDir = seaCandidates[idx];
                polynyaCenter = pDir;
                polynyaRadius = 9.0f + rng.NextInt(0, 30) * 0.1f;
                float3 facing = TangentOrDefault(stamp.Right, pDir);
                placed.Add(new SurfaceFeature(placed.Count, SurfaceFeatureKind.GeothermalPolynya, "eternal_night",
                    pDir, facing, polynyaRadius, 0.25f, 0f, triggersDungeon: false, solid: false));
            }

            if (!state.HasSeaIce) return;

            int floeTarget = math.min(5, math.max(2, seaCandidates.Count / 6));
            int floesPlaced = 0;
            for (int attempt = 0; attempt < seaCandidates.Count && floesPlaced < floeTarget; attempt++)
            {
                int idx = (attempt * 3 + (int)rng.NextUInt((uint)seaCandidates.Count)) % seaCandidates.Count;
                float3 dir = seaCandidates[idx];
                float floeRadius = 4.2f + rng.NextInt(0, 26) * 0.1f;
                if (polynyaCenter.HasValue)
                {
                    float dPoly = math.acos(math.clamp(math.dot(dir, polynyaCenter.Value), -1f, 1f)) * radiusM;
                    if (dPoly < polynyaRadius + floeRadius + 4f) continue;
                }

                if (!IsSiteClear(dir, floeRadius, radiusM, isBlocked, landingDir, placed, 14f)) continue;
                float3 facing = TangentOrDefault(stamp.Up, dir);
                placed.Add(new SurfaceFeature(placed.Count, SurfaceFeatureKind.SeaIceFloe, "eternal_night",
                    dir, facing, floeRadius, 0.75f, 0f, triggersDungeon: false, solid: true));
                floesPlaced++;
            }
        }

        private static float3 StampDirection(in TemplateStamp stamp, float u, float v)
        {
            return math.normalize(stamp.Center + (stamp.Right * u + stamp.Up * v) * stamp.TanHalf);
        }

        private static float3 FindRiverTangent(in TemplateStamp stamp, in TemplateView view, float u, float v, float3 dir)
        {
            float3 best = stamp.Up;
            float bestVal = -1f;
            for (int k = 0; k < 8; k++)
            {
                float a = k * (math.PI / 4f);
                float3 probe = StampDirection(stamp, u + math.cos(a) * 0.03f, v + math.sin(a) * 0.03f);
                float rv = view.River(probe);
                if (rv > bestVal)
                {
                    bestVal = rv;
                    best = probe - dir;
                }
            }

            return TangentOrDefault(best, dir);
        }

        private static float3 TangentOrDefault(float3 candidate, float3 up)
        {
            float3 t = candidate - up * math.dot(candidate, up);
            if (math.lengthsq(t) > 1e-6f) return math.normalize(t);
            PlanetFrame frame = PlanetFrame.FromUp(up);
            return frame.North;
        }

        private static bool IsSiteClear(
            float3 dir,
            float selfRadiusM,
            float planetRadiusM,
            Func<float3, bool> isBlocked,
            float3? landingDir,
            List<SurfaceFeature> placed,
            float minSpacingM)
        {
            if (isBlocked != null && isBlocked(dir)) return false;
            if (landingDir.HasValue)
            {
                float dl = math.acos(math.clamp(math.dot(dir, landingDir.Value), -1f, 1f)) * planetRadiusM;
                if (dl < LandingClearanceM + selfRadiusM) return false;
            }

            for (int i = 0; i < placed.Count; i++)
            {
                SurfaceFeature other = placed[i];
                float d = math.acos(math.clamp(math.dot(dir, other.Center), -1f, 1f)) * planetRadiusM;
                if (d < minSpacingM) return false;
            }

            return true;
        }

        private static ulong ComputeHash(List<SurfaceFeature> features)
        {
            ulong h = 14695981039346656037UL;
            Mix(ref h, (ulong)GeneratorVersion);
            Mix(ref h, (ulong)features.Count);
            for (int i = 0; i < features.Count; i++)
            {
                SurfaceFeature f = features[i];
                Mix(ref h, (ulong)f.Id);
                Mix(ref h, (ulong)f.Kind);
                Mix(ref h, f.TriggersDungeon ? 1UL : 0UL);
                Mix(ref h, f.Solid ? 1UL : 0UL);
                Mix(ref h, (ulong)math.round(f.RadiusM * 10f));
                Mix(ref h, (ulong)math.round(f.HeightM * 10f));
                Mix(ref h, (ulong)math.round(f.LengthM * 10f));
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
