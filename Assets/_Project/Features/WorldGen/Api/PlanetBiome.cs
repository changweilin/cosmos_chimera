using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Unity.Mathematics;

namespace Cosmimera.WorldGen
{
    /// <summary>Latitude climate band on a spherical planet, matching <see cref="TemplatePlanner.ColdBandY"/> and forest climate bands.</summary>
    /// <remarks>Pre: none. Post: stable enum values. Side effects: none.</remarks>
    public enum BiomeLatitudeBand
    {
        Tropical = 0,
        Temperate = 1,
        Polar = 2,
    }

    /// <summary>Elevation zone derived from normalized terrain altitude relative to sea level and snow line.</summary>
    /// <remarks>Pre: none. Post: stable enum values. Side effects: none.</remarks>
    public enum BiomeElevationBand
    {
        Sea = 0,
        Shore = 1,
        Lowland = 2,
        Highland = 3,
        Alpine = 4,
    }

    /// <summary>Macro biome zone classified from latitude, elevation, moisture, and planet type (P3-04).</summary>
    /// <remarks>Pre: none. Post: stable enum values. Side effects: none.</remarks>
    public enum BiomeZone
    {
        Ocean = 0,
        MoltenSea = 1,
        FrozenSea = 2,
        Beach = 3,
        TropicalForest = 4,
        TemperateForest = 5,
        Grassland = 6,
        Savanna = 7,
        Desert = 8,
        Swamp = 9,
        Taiga = 10,
        Tundra = 11,
        Glacier = 12,
        AlpineSnow = 13,
        VolcanicWaste = 14,
        CrystalCanyon = 15,
        TwilightGrove = 16,
        StormHighland = 17,
        AlloyCrag = 18,
        CoralArchipelago = 19,
        WindSteppe = 20,
        SunlitMeadow = 21,
    }

    /// <summary>Climate baseline parameters defining a planet type's temperature, moisture, and polar/snow thresholds (P3-04).</summary>
    /// <remarks>Pre: constructed by <see cref="PlanetBiome"/>. Post: immutable value within documented ranges. Side effects: none.</remarks>
    public readonly struct PlanetBiomeClimate
    {
        internal PlanetBiomeClimate(
            string planetTypeId,
            float baseTemperature,
            float baseMoisture,
            float snowLine,
            float polarLat,
            float moistureBias,
            bool isFrozen = false,
            bool isVolcanic = false,
            bool isTwilight = false,
            bool isAlloy = false)
        {
            PlanetTypeId = planetTypeId;
            BaseTemperature = baseTemperature;
            BaseMoisture = baseMoisture;
            SnowLine = snowLine;
            PolarLat = polarLat;
            MoistureBias = moistureBias;
            IsFrozen = isFrozen;
            IsVolcanic = isVolcanic;
            IsTwilight = isTwilight;
            IsAlloy = isAlloy;
        }

        /// <summary>Canonical planet type id.</summary>
        /// <remarks>Pre: none. Post: non-empty. Side effects: none.</remarks>
        public string PlanetTypeId { get; }

        /// <summary>Baseline equatorial sea-level temperature in [0, 1].</summary>
        /// <remarks>Pre: none. Post: 0 &lt;= value &lt;= 1. Side effects: none.</remarks>
        public float BaseTemperature { get; }

        /// <summary>Baseline planetary moisture in [0, 1].</summary>
        /// <remarks>Pre: none. Post: 0 &lt;= value &lt;= 1. Side effects: none.</remarks>
        public float BaseMoisture { get; }

        /// <summary>Normalized altitude threshold where alpine snow begins (&gt; 0).</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public float SnowLine { get; }

        /// <summary>Sine of latitude (|y|) where polar cap snow begins, in (0, 1].</summary>
        /// <remarks>Pre: none. Post: 0 &lt; value &lt;= 1. Side effects: none.</remarks>
        public float PolarLat { get; }

        /// <summary>Shader/rule moisture offset in [-1, 1] (negative = arid, positive = lush/humid).</summary>
        /// <remarks>Pre: none. Post: -1 &lt;= value &lt;= 1. Side effects: none.</remarks>
        public float MoistureBias { get; }

        /// <summary>True for perennial-ice planets.</summary>
        /// <remarks>Pre: none. Post: immutable flag. Side effects: none.</remarks>
        public bool IsFrozen { get; }

        /// <summary>True for volcanic molten-sea planets.</summary>
        /// <remarks>Pre: none. Post: immutable flag. Side effects: none.</remarks>
        public bool IsVolcanic { get; }

        /// <summary>True for twilight planets.</summary>
        /// <remarks>Pre: none. Post: immutable flag. Side effects: none.</remarks>
        public bool IsTwilight { get; }

        /// <summary>True for bare alloy metal planets.</summary>
        /// <remarks>Pre: none. Post: immutable flag. Side effects: none.</remarks>
        public bool IsAlloy { get; }
    }

    /// <summary>Result of classifying one point on a spherical planet across latitude, elevation, moisture, and planet type (P3-04).</summary>
    /// <remarks>Pre: produced by <see cref="PlanetBiome.Classify"/> or <see cref="PlanetBiome.Evaluate"/>. Post: immutable value. Side effects: none.</remarks>
    public readonly struct BiomeSample
    {
        internal BiomeSample(
            string planetTypeId,
            BiomeZone zone,
            BiomeLatitudeBand latitudeBand,
            BiomeElevationBand elevationBand,
            float latitude,
            float normalizedElevation,
            float temperature,
            float moisture,
            string terrainProfileId)
        {
            PlanetTypeId = planetTypeId;
            Zone = zone;
            LatitudeBand = latitudeBand;
            ElevationBand = elevationBand;
            Latitude = latitude;
            NormalizedElevation = normalizedElevation;
            Temperature = temperature;
            Moisture = moisture;
            TerrainProfileId = terrainProfileId;
        }

        /// <summary>Canonical planet type id used for classification.</summary>
        /// <remarks>Pre: none. Post: non-empty. Side effects: none.</remarks>
        public string PlanetTypeId { get; }

        /// <summary>Classified macro biome zone.</summary>
        /// <remarks>Pre: none. Post: defined <see cref="BiomeZone"/>. Side effects: none.</remarks>
        public BiomeZone Zone { get; }

        /// <summary>Latitude climate band.</summary>
        /// <remarks>Pre: none. Post: defined <see cref="BiomeLatitudeBand"/>. Side effects: none.</remarks>
        public BiomeLatitudeBand LatitudeBand { get; }

        /// <summary>Elevation zone band.</summary>
        /// <remarks>Pre: none. Post: defined <see cref="BiomeElevationBand"/>. Side effects: none.</remarks>
        public BiomeElevationBand ElevationBand { get; }

        /// <summary>|sin(latitude)| of the normalized direction, in [0, 1].</summary>
        /// <remarks>Pre: none. Post: 0 &lt;= value &lt;= 1. Side effects: none.</remarks>
        public float Latitude { get; }

        /// <summary>Normalized elevation supplied to classification (0 = sea level, 1 = relief top).</summary>
        /// <remarks>Pre: none. Post: finite. Side effects: none.</remarks>
        public float NormalizedElevation { get; }

        /// <summary>Effective local temperature in [0, 1].</summary>
        /// <remarks>Pre: none. Post: 0 &lt;= value &lt;= 1. Side effects: none.</remarks>
        public float Temperature { get; }

        /// <summary>Effective local moisture in [0, 1].</summary>
        /// <remarks>Pre: none. Post: 0 &lt;= value &lt;= 1. Side effects: none.</remarks>
        public float Moisture { get; }

        /// <summary>Matching non-dungeon <see cref="TerrainProfiles"/> id for this biome zone.</summary>
        /// <remarks>Pre: none. Post: non-empty and not an advanced dungeon id. Side effects: none.</remarks>
        public string TerrainProfileId { get; }
    }

    /// <summary>
    /// Pure deterministic biome classifier: latitude x elevation x moisture x planet type (P3-04).
    /// REQ: docs/design/planet-world.md#星球類型, docs/roadmap/phase-3.md (P3-04).
    /// </summary>
    /// <remarks>
    /// Pure C# rules layer with no UnityEngine dependencies or mutable global state.
    /// Does not alter any existing generator streams or GeneratorVersion snapshots.
    /// Pre: per method. Post: deterministic across platforms for identical inputs. Side effects: none.
    /// </remarks>
    public static class PlanetBiome
    {
        private const string DefaultPlanetTypeId = "verdant_planet";
        private const float TropicalMaxLat = 0.30f;
        private const float TemperateMaxLat = TemplatePlanner.ColdBandY;
        private const float ShoreMaxElevation = 0.08f;
        private const float HighlandMinElevation = 0.45f;

        private static readonly string[] CoreIds =
        {
            "verdant_planet",
            "lava_planet",
            "ice_crystal_planet",
            "storm_planet",
            "mineral_planet",
            "twilight_planet",
        };

        private static readonly string[] AllIds =
        {
            "verdant_planet",
            "lava_planet",
            "ice_crystal_planet",
            "storm_planet",
            "mineral_planet",
            "twilight_planet",
            "ocean_planet",
            "gale_planet",
            "radiant_planet",
            "metal_planet",
        };

        // Thresholds match PlanetLook.Palettes so rule classification and shader visuals agree on snow line and poles.
        private static readonly Dictionary<string, PlanetBiomeClimate> Climates =
            new Dictionary<string, PlanetBiomeClimate>(StringComparer.Ordinal)
            {
                ["verdant_planet"] = new PlanetBiomeClimate("verdant_planet", 0.58f, 0.66f, 0.80f, 0.94f, 0.30f),
                ["lava_planet"] = new PlanetBiomeClimate("lava_planet", 0.95f, 0.08f, 1.10f, 0.94f, -0.75f, isVolcanic: true),
                ["ice_crystal_planet"] = new PlanetBiomeClimate("ice_crystal_planet", 0.10f, 0.52f, 0.45f, 0.70f, 0.05f, isFrozen: true),
                ["storm_planet"] = new PlanetBiomeClimate("storm_planet", 0.48f, 0.82f, 0.80f, 0.94f, 0.50f),
                ["mineral_planet"] = new PlanetBiomeClimate("mineral_planet", 0.72f, 0.18f, 1.10f, 0.94f, -0.55f),
                ["twilight_planet"] = new PlanetBiomeClimate("twilight_planet", 0.42f, 0.58f, 0.80f, 0.94f, 0.18f, isTwilight: true),
                ["ocean_planet"] = new PlanetBiomeClimate("ocean_planet", 0.64f, 0.88f, 0.80f, 0.94f, 0.60f),
                ["gale_planet"] = new PlanetBiomeClimate("gale_planet", 0.74f, 0.22f, 1.10f, 0.94f, -0.48f),
                ["radiant_planet"] = new PlanetBiomeClimate("radiant_planet", 0.78f, 0.54f, 0.80f, 0.94f, 0.10f),
                ["metal_planet"] = new PlanetBiomeClimate("metal_planet", 0.40f, 0.24f, 0.90f, 0.94f, -0.35f, isAlloy: true),
            };

        /// <summary>The 6 core planet types required for P3-04 visual biome distinction.</summary>
        /// <remarks>Pre: none. Post: 6 distinct canonical ids. Side effects: none.</remarks>
        public static IReadOnlyList<string> CorePlanetTypeIds => CoreIds;

        /// <summary>All 10 supported planet types (6 core plus 4 extended).</summary>
        /// <remarks>Pre: none. Post: 10 distinct canonical ids. Side effects: none.</remarks>
        public static IReadOnlyList<string> AllPlanetTypeIds => AllIds;

        /// <summary>Returns the climate baseline for <paramref name="planetTypeId"/>, defaulting to verdant for null or unknown ids.</summary>
        /// <remarks>Pre: none. Post: valid <see cref="PlanetBiomeClimate"/> with values in documented bounds. Side effects: none.</remarks>
        public static PlanetBiomeClimate ClimateFor(string planetTypeId) =>
            !string.IsNullOrEmpty(planetTypeId) && Climates.TryGetValue(planetTypeId, out PlanetBiomeClimate c)
                ? c
                : Climates[DefaultPlanetTypeId];

        /// <summary>Samples deterministic spherical moisture in [0, 1] from seed, direction, and planet climate.</summary>
        /// <remarks>
        /// Pre: direction is finite and non-zero.
        /// Post: result is finite and in [0, 1]; identical inputs yield identical outputs.
        /// Side effects: none.
        /// </remarks>
        public static float SampleMoisture(ulong seed, float3 direction, string planetTypeId)
        {
            Contract.Requires(math.all(math.isfinite(direction)) && math.lengthsq(direction) > 1e-6f,
                "direction must be finite and non-zero");
            float3 dir = math.normalize(direction);
            PlanetBiomeClimate climate = ClimateFor(planetTypeId);
            float lat = math.abs(dir.y);
            float n1 = ValueNoise3(dir * 2.4f + new float3(19.3f, 7.1f, -13.7f), seed);
            float n2 = ValueNoise3(dir * 5.3f + new float3(-4.2f, 23.8f, 11.4f), seed ^ 0x9E3779B97F4A7C15UL);
            float n = n1 * 0.65f + n2 * 0.35f;
            return math.saturate(n * 0.62f + (1f - lat * 0.45f) * 0.18f + climate.BaseMoisture * 0.35f + climate.MoistureBias * 0.45f);
        }

        /// <summary>Classifies a biome zone from latitude, normalized elevation, moisture, and planet type.</summary>
        /// <remarks>
        /// Pre: direction is finite and non-zero; normalizedElevation is finite; moisture is finite in [0, 1].
        /// Post: Latitude, Temperature, and Moisture are in [0, 1]; TerrainProfileId is a valid non-dungeon profile id.
        /// Side effects: none.
        /// </remarks>
        public static BiomeSample Classify(float3 direction, float normalizedElevation, float moisture, string planetTypeId)
        {
            Contract.Requires(math.all(math.isfinite(direction)) && math.lengthsq(direction) > 1e-6f,
                "direction must be finite and non-zero");
            Contract.Requires(math.isfinite(normalizedElevation), "normalizedElevation must be finite");
            Contract.Requires(math.isfinite(moisture) && moisture >= 0f && moisture <= 1f,
                "moisture must be in [0, 1]");

            float3 dir = math.normalize(direction);
            PlanetBiomeClimate climate = ClimateFor(planetTypeId);
            float lat = math.saturate(math.abs(dir.y));

            BiomeLatitudeBand latBand = lat < TropicalMaxLat
                ? BiomeLatitudeBand.Tropical
                : lat <= TemperateMaxLat
                    ? BiomeLatitudeBand.Temperate
                    : BiomeLatitudeBand.Polar;

            BiomeElevationBand elevBand = normalizedElevation < 0f
                ? BiomeElevationBand.Sea
                : normalizedElevation < ShoreMaxElevation
                    ? BiomeElevationBand.Shore
                    : normalizedElevation >= climate.SnowLine
                        ? BiomeElevationBand.Alpine
                        : normalizedElevation >= HighlandMinElevation
                            ? BiomeElevationBand.Highland
                            : BiomeElevationBand.Lowland;

            float temperature = math.saturate(climate.BaseTemperature - lat * 0.48f - math.max(0f, normalizedElevation) * 0.35f);
            (BiomeZone zone, string profileId) = PickZone(climate, lat, latBand, elevBand, normalizedElevation, temperature, moisture);

            return new BiomeSample(
                climate.PlanetTypeId,
                zone,
                latBand,
                elevBand,
                lat,
                normalizedElevation,
                temperature,
                moisture,
                profileId);
        }

        /// <summary>Evaluates moisture and classifies the biome at a spherical point for a given seed and planet type.</summary>
        /// <remarks>
        /// Pre: direction is finite and non-zero; normalizedElevation is finite.
        /// Post: identical to calling <see cref="SampleMoisture"/> followed by <see cref="Classify"/>.
        /// Side effects: none.
        /// </remarks>
        public static BiomeSample Evaluate(ulong seed, float3 direction, float normalizedElevation, string planetTypeId)
        {
            float moisture = SampleMoisture(seed, direction, planetTypeId);
            return Classify(direction, normalizedElevation, moisture, planetTypeId);
        }

        private static (BiomeZone zone, string profileId) PickZone(
            in PlanetBiomeClimate climate,
            float lat,
            BiomeLatitudeBand latBand,
            BiomeElevationBand elevBand,
            float normalizedElevation,
            float temperature,
            float moisture)
        {
            if (elevBand == BiomeElevationBand.Sea)
            {
                if (climate.IsVolcanic) return (BiomeZone.MoltenSea, "volcano_foothills");
                if (climate.IsFrozen || (latBand == BiomeLatitudeBand.Polar && temperature < 0.25f))
                {
                    return (BiomeZone.FrozenSea, "ice_field");
                }

                return (BiomeZone.Ocean, "archipelago");
            }

            if (elevBand == BiomeElevationBand.Shore)
            {
                if (climate.IsVolcanic) return (BiomeZone.VolcanicWaste, "volcano_foothills");
                if (climate.IsFrozen) return (BiomeZone.Glacier, "glacier");
                return (BiomeZone.Beach, "archipelago");
            }

            if (climate.IsVolcanic)
            {
                return (BiomeZone.VolcanicWaste, "volcano_foothills");
            }

            if (climate.IsFrozen)
            {
                if (elevBand == BiomeElevationBand.Alpine || elevBand == BiomeElevationBand.Highland || latBand == BiomeLatitudeBand.Polar)
                {
                    return (BiomeZone.Glacier, "glacier");
                }

                return (BiomeZone.Tundra, "tundra");
            }

            if (elevBand == BiomeElevationBand.Alpine || normalizedElevation >= climate.SnowLine)
            {
                return (BiomeZone.AlpineSnow, moisture > 0.55f ? "glacier" : "mountain");
            }

            if (lat >= climate.PolarLat || latBand == BiomeLatitudeBand.Polar)
            {
                if (temperature < 0.20f && moisture > 0.55f)
                {
                    return (BiomeZone.Glacier, "glacier");
                }

                return (BiomeZone.Tundra, "tundra");
            }

            if (climate.IsAlloy)
            {
                return (BiomeZone.AlloyCrag, "mountain");
            }

            if (climate.IsTwilight)
            {
                if (elevBand == BiomeElevationBand.Lowland && moisture > 0.78f)
                {
                    return (BiomeZone.Swamp, "swamp");
                }

                return (BiomeZone.TwilightGrove, "eternal_night");
            }

            if (climate.PlanetTypeId == "mineral_planet")
            {
                if (elevBand == BiomeElevationBand.Highland || (moisture >= 0.30f && moisture < 0.60f))
                {
                    return (BiomeZone.CrystalCanyon, "canyon");
                }

                if (moisture < 0.30f)
                {
                    return (BiomeZone.Desert, "desert");
                }

                return (BiomeZone.Savanna, "plateau");
            }

            if (climate.PlanetTypeId == "storm_planet")
            {
                if (elevBand == BiomeElevationBand.Highland || moisture >= 0.50f && moisture <= 0.72f)
                {
                    return (BiomeZone.StormHighland, "plateau");
                }

                if (moisture > 0.72f)
                {
                    return (BiomeZone.Swamp, "swamp");
                }

                return (BiomeZone.Grassland, "grassland");
            }

            if (climate.PlanetTypeId == "ocean_planet")
            {
                if (elevBand == BiomeElevationBand.Lowland && moisture > 0.80f)
                {
                    return (BiomeZone.Swamp, "swamp");
                }

                return (BiomeZone.CoralArchipelago, "archipelago");
            }

            if (climate.PlanetTypeId == "gale_planet")
            {
                if (elevBand == BiomeElevationBand.Lowland && moisture < 0.35f)
                {
                    return (BiomeZone.Desert, "desert");
                }

                return (BiomeZone.WindSteppe, "plateau");
            }

            if (climate.PlanetTypeId == "radiant_planet")
            {
                if (elevBand == BiomeElevationBand.Lowland && moisture < 0.42f)
                {
                    return (BiomeZone.Savanna, "river_valley");
                }

                return (BiomeZone.SunlitMeadow, "eternal_day");
            }

            // General vegetated planets (verdant_planet).
            if (elevBand == BiomeElevationBand.Lowland && moisture > 0.80f && latBand != BiomeLatitudeBand.Polar)
            {
                return (BiomeZone.Swamp, "swamp");
            }

            if (moisture < 0.28f)
            {
                return (BiomeZone.Desert, "desert");
            }

            if (moisture < 0.48f)
            {
                return latBand == BiomeLatitudeBand.Tropical
                    ? (BiomeZone.Savanna, "plateau")
                    : (BiomeZone.Grassland, "grassland");
            }

            if (elevBand == BiomeElevationBand.Highland && temperature < 0.38f)
            {
                return (BiomeZone.Taiga, "mountain");
            }

            if (latBand == BiomeLatitudeBand.Tropical && moisture >= 0.58f)
            {
                return (BiomeZone.TropicalForest, "forest");
            }

            return (BiomeZone.TemperateForest, "forest");
        }

        // Pure integer lattice hash mixed with seed: avoids sin/frac float drift across backends.
        private static float ValueNoise3(float3 p, ulong seed)
        {
            float3 fl = math.floor(p);
            int ix = (int)fl.x;
            int iy = (int)fl.y;
            int iz = (int)fl.z;
            float3 f = p - fl;
            f = f * f * (3f - 2f * f);

            float c000 = HashCell(ix, iy, iz, seed);
            float c100 = HashCell(ix + 1, iy, iz, seed);
            float c010 = HashCell(ix, iy + 1, iz, seed);
            float c110 = HashCell(ix + 1, iy + 1, iz, seed);
            float c001 = HashCell(ix, iy, iz + 1, seed);
            float c101 = HashCell(ix + 1, iy, iz + 1, seed);
            float c011 = HashCell(ix, iy + 1, iz + 1, seed);
            float c111 = HashCell(ix + 1, iy + 1, iz + 1, seed);

            float x00 = math.lerp(c000, c100, f.x);
            float x10 = math.lerp(c010, c110, f.x);
            float x01 = math.lerp(c001, c101, f.x);
            float x11 = math.lerp(c011, c111, f.x);
            float y0 = math.lerp(x00, x10, f.y);
            float y1 = math.lerp(x01, x11, f.y);
            return math.lerp(y0, y1, f.z);
        }

        private static float HashCell(int x, int y, int z, ulong seed)
        {
            ulong h = seed;
            h ^= (ulong)(uint)x * 0x9E3779B97F4A7C15UL;
            h = (h ^ (h >> 30)) * 0xBF58476D1CE4E5B9UL;
            h ^= (ulong)(uint)y * 0x94D049BB133111EBUL;
            h = (h ^ (h >> 27)) * 0x9E3779B97F4A7C15UL;
            h ^= (ulong)(uint)z * 0xBF58476D1CE4E5B9UL;
            h ^= h >> 31;
            return (h & 0xFFFFFFUL) / 16777215f;
        }
    }
}
