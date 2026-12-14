using System;
using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;

namespace Cosmimera.WorldGen
{
    /// <summary>Ecological species groups modulated by planetary season (P3-26).</summary>
    /// <remarks>Pre: none. Post: stable values 0..9 aligned with the ten elemental niches. Side effects: none.</remarks>
    public enum EcologySpeciesGroup
    {
        FloraWood = 0,
        AquaMarine = 1,
        EmberThermal = 2,
        FrostCryo = 3,
        GaleAvian = 4,
        TerraMineral = 5,
        StormVoltaic = 6,
        RadiantSolar = 7,
        NocturnalShadow = 8,
        MetallicConstruct = 9,
    }

    /// <summary>Gatherable resource categories whose yield rates respond to planetary season (P3-26).</summary>
    /// <remarks>Pre: none. Post: stable values 0..7. Side effects: none.</remarks>
    public enum GatherableCategory
    {
        WildBerry = 0,
        HerbAndLeaf = 1,
        MushroomAndFungi = 2,
        RootAndGrain = 3,
        AquaticSeafood = 4,
        WildGameMeat = 5,
        MineralAndOre = 6,
        NectarAndSap = 7,
    }

    /// <summary>Normalized permille weather probability table across the eight base weathers.</summary>
    /// <remarks>
    /// Pre: constructed by <see cref="SeasonEcologyRules"/> with non-negative weights summing to 1000.
    /// Post: immutable; <see cref="TotalWeightPermille"/> == 1000 for deterministic cross-platform draws.
    /// Side effects: none.
    /// </remarks>
    public readonly struct SeasonWeatherWeights
    {
        /// <summary>Number of base weather kinds (WeatherKind 0..7).</summary>
        /// <remarks>Pre: none. Post: constant == 8. Side effects: none.</remarks>
        public const int BaseWeatherCount = 8;

        private readonly int _clear;
        private readonly int _fog;
        private readonly int _rain;
        private readonly int _thunderstorm;
        private readonly int _blizzard;
        private readonly int _sandstorm;
        private readonly int _heatwave;
        private readonly int _gale;

        /// <summary>Creates an immutable normalized base-weather weight table.</summary>
        /// <remarks>
        /// Pre: all eight weights &gt;= 0 and their sum == <see cref="SeasonEcologyRules.PermilleBase"/> (1000).
        /// Post: TotalWeightPermille == 1000.
        /// Side effects: none.
        /// </remarks>
        public SeasonWeatherWeights(
            int clear,
            int fog,
            int rain,
            int thunderstorm,
            int blizzard,
            int sandstorm,
            int heatwave,
            int gale)
        {
            Contract.Requires(
                clear >= 0 && fog >= 0 && rain >= 0 && thunderstorm >= 0 &&
                blizzard >= 0 && sandstorm >= 0 && heatwave >= 0 && gale >= 0,
                "weather weights must be >= 0");
            Contract.Requires(
                clear + fog + rain + thunderstorm + blizzard + sandstorm + heatwave + gale == SeasonEcologyRules.PermilleBase,
                "weather weights must sum to 1000 permille");

            _clear = clear;
            _fog = fog;
            _rain = rain;
            _thunderstorm = thunderstorm;
            _blizzard = blizzard;
            _sandstorm = sandstorm;
            _heatwave = heatwave;
            _gale = gale;
        }

        /// <summary>Sum of all eight base weather weights (always 1000 permille).</summary>
        /// <remarks>Pre: none. Post: == 1000. Side effects: none.</remarks>
        public int TotalWeightPermille => _clear + _fog + _rain + _thunderstorm + _blizzard + _sandstorm + _heatwave + _gale;

        /// <summary>Returns the permille probability weight (0..1000) for <paramref name="kind"/>.</summary>
        /// <remarks>
        /// Pre: kind is a defined <see cref="WeatherKind"/>.
        /// Post: returns 0..1000 for base weathers (0..7) and 0 for terrain-only exotic kinds (8..17).
        /// Side effects: none.
        /// </remarks>
        public int GetWeightPermille(WeatherKind kind)
        {
            Contract.Requires(Enum.IsDefined(typeof(WeatherKind), kind), "kind must be defined");
            return kind switch
            {
                WeatherKind.Clear => _clear,
                WeatherKind.Fog => _fog,
                WeatherKind.Rain => _rain,
                WeatherKind.Thunderstorm => _thunderstorm,
                WeatherKind.Blizzard => _blizzard,
                WeatherKind.Sandstorm => _sandstorm,
                WeatherKind.Heatwave => _heatwave,
                WeatherKind.Gale => _gale,
                _ => 0,
            };
        }

        /// <summary>Draws one base <see cref="WeatherKind"/> deterministically from this weight table.</summary>
        /// <remarks>
        /// Pre: rng seeded via <see cref="Pcg32(ulong, ulong)"/>; TotalWeightPermille == 1000.
        /// Post: returned kind is a base weather (0..7) with weight &gt; 0.
        /// Side effects: advances <paramref name="rng"/> by one bounded draw.
        /// </remarks>
        public WeatherKind DrawWeather(ref Pcg32 rng)
        {
            int roll = rng.NextInt(0, SeasonEcologyRules.PermilleBase);
            int acc = _clear;
            if (roll < acc) return WeatherKind.Clear;
            acc += _fog;
            if (roll < acc) return WeatherKind.Fog;
            acc += _rain;
            if (roll < acc) return WeatherKind.Rain;
            acc += _thunderstorm;
            if (roll < acc) return WeatherKind.Thunderstorm;
            acc += _blizzard;
            if (roll < acc) return WeatherKind.Blizzard;
            acc += _sandstorm;
            if (roll < acc) return WeatherKind.Sandstorm;
            acc += _heatwave;
            if (roll < acc) return WeatherKind.Heatwave;
            return WeatherKind.Gale;
        }
    }

    /// <summary>Complete seasonal modulation profile for weather weights, species spawn rates, and gatherable yields.</summary>
    /// <remarks>Pre: obtained from <see cref="SeasonEcologyRules"/>. Post: immutable. Side effects: none.</remarks>
    public sealed class SeasonEcologyProfile
    {
        private readonly int[] _speciesPermille;
        private readonly int[] _gatherablePermille;

        internal SeasonEcologyProfile(
            Season? season,
            SeasonWeatherWeights weatherWeights,
            int[] speciesPermille,
            int[] gatherablePermille,
            float daylightHoursHint)
        {
            Contract.Requires(speciesPermille != null && speciesPermille.Length == SeasonEcologyRules.SpeciesGroupCount, "species table length mismatch");
            Contract.Requires(gatherablePermille != null && gatherablePermille.Length == SeasonEcologyRules.GatherableCategoryCount, "gatherable table length mismatch");
            Contract.Requires(daylightHoursHint > 0f && daylightHoursHint < 24f, "daylightHoursHint must be in (0, 24)");

            Season = season;
            WeatherWeights = weatherWeights;
            _speciesPermille = (int[])speciesPermille.Clone();
            _gatherablePermille = (int[])gatherablePermille.Clone();
            DaylightHoursHint = daylightHoursHint;
        }

        /// <summary>Active season, or null for barren/seasonless planets.</summary>
        /// <remarks>Pre: none. Post: defined Season or null. Side effects: none.</remarks>
        public Season? Season { get; }

        /// <summary>Normalized permille weather weights (sum == 1000).</summary>
        /// <remarks>Pre: none. Post: TotalWeightPermille == 1000. Side effects: none.</remarks>
        public SeasonWeatherWeights WeatherWeights { get; }

        /// <summary>Reference daylight duration in hours for this season.</summary>
        /// <remarks>Pre: none. Post: in (0, 24). Side effects: none.</remarks>
        public float DaylightHoursHint { get; }

        /// <summary>Returns the seasonal spawn multiplier in permille (1000 = 1.0x) for <paramref name="group"/>.</summary>
        /// <remarks>
        /// Pre: group is a defined <see cref="EcologySpeciesGroup"/>.
        /// Post: result &gt;= 0.
        /// Side effects: none.
        /// </remarks>
        public int GetSpeciesMultiplierPermille(EcologySpeciesGroup group)
        {
            Contract.Requires(Enum.IsDefined(typeof(EcologySpeciesGroup), group), "group must be defined");
            return _speciesPermille[(int)group];
        }

        /// <summary>Returns the seasonal gatherable yield multiplier in permille (1000 = 1.0x) for <paramref name="category"/>.</summary>
        /// <remarks>
        /// Pre: category is a defined <see cref="GatherableCategory"/>.
        /// Post: result &gt;= 0.
        /// Side effects: none.
        /// </remarks>
        public int GetGatherableYieldPermille(GatherableCategory category)
        {
            Contract.Requires(Enum.IsDefined(typeof(GatherableCategory), category), "category must be defined");
            return _gatherablePermille[(int)category];
        }
    }

    /// <summary>
    /// Pure C# seasonal ecology rule table modulating weather weights, species spawn multipliers, and gatherable yields (P3-26).
    /// </summary>
    /// <remarks>
    /// Determinism: uses dedicated stream <c>Pcg32(mixedSeed, StreamId)</c> and integer permille math so results are
    /// identical across platforms for the same (seed, GeneratorVersion, planetTypeId, dayIndex).
    /// Pre: none. Post: zero engine dependency. Side effects: none.
    /// </remarks>
    public static class SeasonEcologyRules
    {
        /// <summary>Bump whenever seasonal weights or ecology multipliers change.</summary>
        /// <remarks>Pre: none. Post: constant &gt;= 1. Side effects: none.</remarks>
        public const int GeneratorVersion = 1;

        /// <summary>Dedicated PCG32 stream ID ("SECO") for seasonal ecology draws.</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const ulong StreamId = 0x5345434FUL;

        /// <summary>Integer permille base representing 100% / 1.0x.</summary>
        /// <remarks>Pre: none. Post: constant == 1000. Side effects: none.</remarks>
        public const int PermilleBase = 1000;

        /// <summary>Total number of <see cref="EcologySpeciesGroup"/> values.</summary>
        /// <remarks>Pre: none. Post: constant == 10. Side effects: none.</remarks>
        public const int SpeciesGroupCount = 10;

        /// <summary>Total number of <see cref="GatherableCategory"/> values.</summary>
        /// <remarks>Pre: none. Post: constant == 8. Side effects: none.</remarks>
        public const int GatherableCategoryCount = 8;

        // Species order: FloraWood, AquaMarine, EmberThermal, FrostCryo, GaleAvian, TerraMineral, StormVoltaic, RadiantSolar, NocturnalShadow, MetallicConstruct
        // Gatherable order: WildBerry, HerbAndLeaf, MushroomAndFungi, RootAndGrain, AquaticSeafood, WildGameMeat, MineralAndOre, NectarAndSap
        private static readonly SeasonEcologyProfile SpringProfile = new SeasonEcologyProfile(
            Season.Spring,
            new SeasonWeatherWeights(clear: 310, fog: 160, rain: 280, thunderstorm: 80, blizzard: 0, sandstorm: 20, heatwave: 20, gale: 130),
            new[] { 1400, 1200, 900, 750, 1150, 1000, 950, 1100, 900, 1000 },
            new[] { 1350, 1450, 1150, 1050, 1200, 1000, 1000, 1400 },
            12.5f);

        private static readonly SeasonEcologyProfile SummerProfile = new SeasonEcologyProfile(
            Season.Summer,
            new SeasonWeatherWeights(clear: 320, fog: 60, rain: 140, thunderstorm: 200, blizzard: 0, sandstorm: 60, heatwave: 160, gale: 60),
            new[] { 1150, 1250, 1400, 600, 1100, 1000, 1350, 1400, 850, 1000 },
            new[] { 1300, 1100, 850, 1000, 1300, 1250, 1000, 1250 },
            15.0f);

        private static readonly SeasonEcologyProfile AutumnProfile = new SeasonEcologyProfile(
            Season.Autumn,
            new SeasonWeatherWeights(clear: 260, fog: 180, rain: 160, thunderstorm: 60, blizzard: 20, sandstorm: 80, heatwave: 20, gale: 220),
            new[] { 950, 1000, 1000, 950, 1350, 1250, 1050, 950, 1150, 1050 },
            new[] { 1100, 950, 1450, 1400, 1050, 1300, 1150, 850 },
            11.5f);

        private static readonly SeasonEcologyProfile WinterProfile = new SeasonEcologyProfile(
            Season.Winter,
            new SeasonWeatherWeights(clear: 200, fog: 150, rain: 40, thunderstorm: 30, blizzard: 360, sandstorm: 30, heatwave: 0, gale: 190),
            new[] { 650, 800, 750, 1500, 900, 1100, 950, 700, 1350, 1200 },
            new[] { 550, 600, 850, 800, 850, 950, 1350, 500 },
            9.0f);

        private static readonly SeasonEcologyProfile NeutralProfile = new SeasonEcologyProfile(
            null,
            new SeasonWeatherWeights(clear: 340, fog: 110, rain: 140, thunderstorm: 90, blizzard: 60, sandstorm: 80, heatwave: 80, gale: 100),
            new[] { 1000, 1000, 1000, 1000, 1000, 1000, 1000, 1000, 1000, 1000 },
            new[] { 1000, 1000, 1000, 1000, 1000, 1000, 1000, 1000 },
            12.0f);

        /// <summary>Returns the seasonal ecology profile for <paramref name="season"/> (or neutral when null).</summary>
        /// <remarks>
        /// Pre: season is null or a defined <see cref="Season"/>.
        /// Post: returned profile is non-null with weather weights summing to 1000 permille.
        /// Side effects: none.
        /// </remarks>
        public static SeasonEcologyProfile GetProfile(Season? season)
        {
            Contract.Requires(!season.HasValue || Enum.IsDefined(typeof(Season), season.Value), "season must be defined");
            return season switch
            {
                Season.Spring => SpringProfile,
                Season.Summer => SummerProfile,
                Season.Autumn => AutumnProfile,
                Season.Winter => WinterProfile,
                _ => NeutralProfile,
            };
        }

        /// <summary>Resolves the active seasonal ecology profile for a planet via <see cref="Seasons.ForPlanet"/>.</summary>
        /// <remarks>
        /// Pre: planetTypeId may be null (treated as seasonless).
        /// Post: vegetated planets receive a seasonal profile; barren planets receive the neutral profile.
        /// Side effects: none.
        /// </remarks>
        public static SeasonEcologyProfile ResolveForPlanet(ulong seed, string planetTypeId)
            => GetProfile(Seasons.ForPlanet(seed, planetTypeId));

        /// <summary>Deterministically draws the base weather for a given planet day using its seasonal weights.</summary>
        /// <remarks>
        /// Pre: dayIndex &gt;= 0.
        /// Post: returned kind is a base weather (0..7) with non-zero weight in the resolved season;
        ///       identical (seed, GeneratorVersion, planetTypeId, dayIndex) always returns the same kind.
        /// Side effects: none.
        /// </remarks>
        public static WeatherKind DrawSeasonalWeather(ulong seed, string planetTypeId, int dayIndex)
        {
            Contract.Requires(dayIndex >= 0, "dayIndex must be >= 0");
            SeasonEcologyProfile profile = ResolveForPlanet(seed, planetTypeId);
            ulong mixed = unchecked(seed ^ ((ulong)(uint)GeneratorVersion * 0x517CC1B727220A95UL) ^ ((ulong)(uint)dayIndex * 0x9E3779B97F4A7C15UL));
            var rng = new Pcg32(mixed, StreamId);
            return profile.WeatherWeights.DrawWeather(ref rng);
        }

        /// <summary>Scales a base species spawn weight by the seasonal multiplier using integer permille math.</summary>
        /// <remarks>
        /// Pre: baseWeight &gt;= 0; season null or defined; group defined.
        /// Post: result &gt;= 0; when baseWeight &gt; 0 and multiplier &gt; 0, result &gt;= 1.
        /// Side effects: none.
        /// </remarks>
        public static int ComputeSpeciesSpawnWeight(int baseWeight, Season? season, EcologySpeciesGroup group)
        {
            Contract.Requires(baseWeight >= 0, "baseWeight must be >= 0");
            if (baseWeight == 0)
            {
                return 0;
            }

            int mult = GetProfile(season).GetSpeciesMultiplierPermille(group);
            if (mult <= 0)
            {
                return 0;
            }

            long scaled = ((long)baseWeight * mult + (PermilleBase / 2)) / PermilleBase;
            return (int)Math.Max(1L, scaled);
        }

        /// <summary>Computes the seasonally adjusted gatherable yield count with deterministic fractional rounding via <see cref="Pcg32"/>.</summary>
        /// <remarks>
        /// Pre: baseCount &gt;= 0; season null or defined; category defined; rng seeded.
        /// Post: result &gt;= 0; expected value equals baseCount * yieldMultiplier / 1000.
        /// Side effects: advances <paramref name="rng"/> iff a fractional remainder exists.
        /// </remarks>
        public static int ComputeAdjustedYieldCount(int baseCount, Season? season, GatherableCategory category, ref Pcg32 rng)
        {
            Contract.Requires(baseCount >= 0, "baseCount must be >= 0");
            if (baseCount == 0)
            {
                return 0;
            }

            int mult = GetProfile(season).GetGatherableYieldPermille(category);
            long totalPermille = (long)baseCount * mult;
            int guaranteed = (int)(totalPermille / PermilleBase);
            int remainder = (int)(totalPermille % PermilleBase);

            if (remainder > 0 && rng.NextInt(0, PermilleBase) < remainder)
            {
                guaranteed++;
            }

            return guaranteed;
        }
    }
}
