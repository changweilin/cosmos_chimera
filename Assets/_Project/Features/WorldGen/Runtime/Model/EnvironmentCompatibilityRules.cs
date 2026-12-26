using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;

namespace Cosmimera.WorldGen
{
    /// <summary>Planetary or local atmospheric density category governing wind, weather, and acoustics (P3-42).</summary>
    /// <remarks>Pre: none. Post: stable integer values 0..3. Side effects: none.</remarks>
    public enum AtmosphereState
    {
        /// <summary>Vacuum or airless environment: no wind, rain, fog, airborne sound, or atmospheric vortices.</summary>
        None = 0,

        /// <summary>Thin atmosphere: allows dust lifting, but blocks dense fog and heavy precipitation.</summary>
        Thin = 1,

        /// <summary>Standard breathable atmosphere supporting full base weather and flora.</summary>
        Breathable = 2,

        /// <summary>Dense atmosphere capable of heavy fog, storms, and thick canopy support.</summary>
        Dense = 3,
    }

    /// <summary>Availability of surface liquid water at a local environment site (P3-42).</summary>
    /// <remarks>Pre: none. Post: stable integer values 0..3. Side effects: none.</remarks>
    public enum LiquidWaterState
    {
        /// <summary>No liquid water present; only dried or eroded relics are compatible.</summary>
        None = 0,

        /// <summary>Water locked as ice; preserves frozen relics without liquid aquatic vegetation or swim zones.</summary>
        Frozen = 1,

        /// <summary>Intermittent or trace liquid water; supports limited dampness but not permanent swim zones.</summary>
        SeasonalOrTrace = 2,

        /// <summary>Persistent liquid water capable of supporting aquatic vegetation and swim trigger zones.</summary>
        PersistentLiquid = 3,
    }

    /// <summary>Long-term local illumination regime derived from rotation and orbit (P3-42).</summary>
    /// <remarks>Pre: none. Post: stable integer values 0..3. Side effects: none.</remarks>
    public enum IlluminationRegime
    {
        /// <summary>Normal planetary day-night clock cycle.</summary>
        NormalDayNight = 0,

        /// <summary>High-latitude seasonal polar day/night variation retaining a real solar clock.</summary>
        SeasonalPolar = 1,

        /// <summary>Constant eternal daylight requiring matching axial/orbital lock.</summary>
        ConstantEternalDay = 2,

        /// <summary>Constant eternal darkness requiring matching axial/orbital lock and non-solar energy sources.</summary>
        ConstantEternalNight = 3,
    }

    /// <summary>The ten terrain-restricted weather anomaly dimensions defined in weather.md (P3-42).</summary>
    /// <remarks>Pre: none. Post: stable integer values 0..9. Side effects: none.</remarks>
    public enum WeatherAnomalyKind
    {
        RadDust = 0,
        SporeHaze = 1,
        SaltSpray = 2,
        VolcanicAsh = 3,
        CrystalDust = 4,
        DiamondDust = 5,
        Tornado = 6,
        IonStorm = 7,
        SolarFlare = 8,
        Miasma = 9,
    }

    /// <summary>Origin of a weather or anomaly request unified under the same compatibility rules (P3-42).</summary>
    /// <remarks>Pre: none. Post: stable integer values 0..2. Side effects: none.</remarks>
    public enum WeatherOrigin
    {
        /// <summary>Procedurally generated natural weather or anomaly.</summary>
        Natural = 0,

        /// <summary>Player- or skill-summoned weather anomaly (e.g. P3-04b weather control).</summary>
        Summoned = 1,

        /// <summary>Dispelling active anomalies (unrestricted by landform compatibility).</summary>
        Dispel = 2,
    }

    /// <summary>Atmospheric vortex kinds governed by air availability and local weather conditions (P3-42).</summary>
    /// <remarks>Pre: none. Post: stable integer values 0..3. Side effects: none.</remarks>
    public enum AtmosphericVortexKind
    {
        DustDevil = 0,
        Tornado = 1,
        Eddy = 2,
        Cyclone = 3,
    }

    /// <summary>Present-day active physical or ecological sources sustaining dynamic landform activity (P3-42).</summary>
    /// <remarks>Pre: combinable bit flags. Post: independent of historical relics. Side effects: none.</remarks>
    [Flags]
    public enum ActiveSourceFlags
    {
        None = 0,
        FlowingWater = 1 << 0,
        ActiveIceMotion = 1 << 1,
        ActiveEruption = 1 << 2,
        NearbyVolcanicAshSource = 1 << 3,
        LavaPlanetBackground = 1 << 4,
        GeothermalHeat = 1 << 5,
        MoistureSupply = 1 << 6,
        ExternalOrganicMatter = 1 << 7,
        ChemosyntheticProducers = 1 << 8,
        BioluminescenceOnly = 1 << 9,
        OrbitMatchesConstantLight = 1 << 10,
    }

    /// <summary>Historical geological or climatic relics that may be preserved without active present-day sources (P3-42).</summary>
    /// <remarks>Pre: combinable bit flags. Post: never triggers active-source violations on its own. Side effects: none.</remarks>
    [Flags]
    public enum HistoricalRelicFlags
    {
        None = 0,
        AncientRiverbed = 1 << 0,
        RetreatedGlacialValley = 1 << 1,
        OldCooledLava = 1 << 2,
        ErodedOrDryChannel = 1 << 3,
        FrozenRelic = 1 << 4,
        PaleoclimateRelic = 1 << 5,
    }

    /// <summary>Requested dynamic features or ecological layers to validate at a site (P3-42).</summary>
    /// <remarks>Pre: combinable bit flags. Post: checked strictly against site context and active sources. Side effects: none.</remarks>
    [Flags]
    public enum LocalFeatureFlags
    {
        None = 0,
        ActiveFlowingWater = 1 << 0,
        ActiveGlacierFlow = 1 << 1,
        ActiveVolcanicEruption = 1 << 2,
        FreshLavaSurface = 1 << 3,
        MatureOrPioneerFlora = 1 << 4,
        DenseForest = 1 << 5,
        AquaticVegetation = 1 << 6,
        SwimTriggerZone = 1 << 7,
        WindOrAirborneSound = 1 << 8,
        RainOrPrecipitation = 1 << 9,
        DenseFog = 1 << 10,
        DustLifting = 1 << 11,
        EternalDarkEcology = 1 << 12,
        ConstantDayNightOverride = 1 << 13,
        AtmosphericLightning = 1 << 14,
        ChargedParticleInterference = 1 << 15,
        VolcanicAshFall = 1 << 16,
    }

    /// <summary>Reason code describing an environment or anomaly compatibility outcome (P3-42).</summary>
    /// <remarks>Pre: none. Post: stable integer values. Side effects: none.</remarks>
    public enum CompatibilityViolationCode
    {
        None = 0,
        ActiveWaterWithoutSource = 1,
        ActiveIceWithoutSource = 2,
        ActiveEruptionWithoutSource = 3,
        AirlessBlocksAtmosphericWeather = 4,
        ThinAtmosphereBlocksDenseWeatherOrForest = 5,
        InsufficientMoistureForDenseWeatherOrForest = 6,
        DryBlocksAquaticVegetation = 7,
        DryBlocksSwimTriggerZone = 8,
        ConstantIlluminationWithoutOrbitMatch = 9,
        EternalDarkEcologyWithoutEnergySource = 10,
        FreshLavaBlocksFlora = 11,
        BasaltTerraceAshWithoutActiveSource = 12,
        AnomalyNotNativeToLandform = 13,
        AnomalyPlanetTypeMismatch = 14,
        AnomalyRequiresAtmosphere = 15,
        AnomalyRequiresMoistureOrWater = 16,
        AnomalyRequiresActiveAshSource = 17,
        AnomalyDisallowedInCurrentIllumination = 18,
        VortexRequiresAtmosphere = 19,
        AtmosphericLightningRequiresAtmosphere = 20,
        QuestReachabilityConflict = 21,
        HomePlanetLandformMissing = 22,
        CradlePlanetFixedClear = 23,
    }

    /// <summary>Severity level of a compatibility diagnostic entry (P3-42).</summary>
    /// <remarks>Pre: none. Post: stable integer values 0..2. Side effects: none.</remarks>
    public enum CompatibilitySeverity
    {
        Info = 0,
        Warning = 1,
        Reject = 2,
    }

    /// <summary>Single immutable diagnostic describing a compatibility issue or fallback note.</summary>
    /// <remarks>
    /// Pre: constructed with a defined code and severity.
    /// Post: immutable value; Detail is non-null.
    /// Side effects: none.
    /// </remarks>
    public readonly struct CompatibilityViolation
    {
        /// <summary>Creates a compatibility diagnostic record.</summary>
        /// <remarks>
        /// Pre: code and severity are defined enum values.
        /// Post: all properties initialized; null detail normalized to empty string.
        /// Side effects: none.
        /// </remarks>
        public CompatibilityViolation(CompatibilityViolationCode code, CompatibilitySeverity severity, string detail)
        {
            Contract.Requires(Enum.IsDefined(typeof(CompatibilityViolationCode), code), "code must be defined");
            Contract.Requires(Enum.IsDefined(typeof(CompatibilitySeverity), severity), "severity must be defined");
            Code = code;
            Severity = severity;
            Detail = detail ?? string.Empty;
        }

        /// <summary>Diagnostic violation code.</summary>
        /// <remarks>Pre: none. Post: defined value. Side effects: none.</remarks>
        public CompatibilityViolationCode Code { get; }

        /// <summary>Severity determining whether placement or weather is rejected.</summary>
        /// <remarks>Pre: none. Post: defined value. Side effects: none.</remarks>
        public CompatibilitySeverity Severity { get; }

        /// <summary>Human-readable diagnostic explanation.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public string Detail { get; }
    }

    /// <summary>Local physical, climatic, and source context used by P3-42 compatibility checks.</summary>
    /// <remarks>
    /// Pre: moisturePermille in [0, 1000]; enum values defined.
    /// Post: immutable value separating historical relics from active sources.
    /// Side effects: none.
    /// </remarks>
    public readonly struct EnvironmentSiteContext
    {
        /// <summary>Creates an environment site context snapshot.</summary>
        /// <remarks>
        /// Pre: atmosphere, liquidWater, illumination are defined; moisturePermille is in [0, 1000].
        /// Post: string identifiers normalized to empty when null; planet color flag is ignored by rules.
        /// Side effects: none.
        /// </remarks>
        public EnvironmentSiteContext(
            string landformId,
            string planetTypeId,
            AtmosphereState atmosphere,
            LiquidWaterState liquidWater,
            IlluminationRegime illumination,
            ActiveSourceFlags activeSources,
            HistoricalRelicFlags historicalRelics,
            int moisturePermille,
            int temperatureC,
            bool isIndoorRoomModule = false,
            bool isHomePlanet = false,
            bool planetColorImpliesActiveGeology = false)
        {
            Contract.Requires(Enum.IsDefined(typeof(AtmosphereState), atmosphere), "atmosphere must be defined");
            Contract.Requires(Enum.IsDefined(typeof(LiquidWaterState), liquidWater), "liquidWater must be defined");
            Contract.Requires(Enum.IsDefined(typeof(IlluminationRegime), illumination), "illumination must be defined");
            Contract.Requires(moisturePermille >= 0 && moisturePermille <= EnvironmentCompatibilityRules.PermilleBase, "moisturePermille must be in [0, 1000]");

            LandformId = landformId ?? string.Empty;
            PlanetTypeId = planetTypeId ?? string.Empty;
            Atmosphere = atmosphere;
            LiquidWater = liquidWater;
            Illumination = illumination;
            ActiveSources = activeSources;
            HistoricalRelics = historicalRelics;
            MoisturePermille = moisturePermille;
            TemperatureC = temperatureC;
            IsIndoorRoomModule = isIndoorRoomModule;
            IsHomePlanet = isHomePlanet;
            PlanetColorImpliesActiveGeology = planetColorImpliesActiveGeology;
        }

        /// <summary>Canonical snake_case landform or dungeon identifier.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public string LandformId { get; }

        /// <summary>Planet type identifier (e.g. verdant_planet, lava_planet, crystal_planet, storm_planet).</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public string PlanetTypeId { get; }

        /// <summary>Local atmospheric density state.</summary>
        /// <remarks>Pre: none. Post: defined value. Side effects: none.</remarks>
        public AtmosphereState Atmosphere { get; }

        /// <summary>Local liquid water availability state.</summary>
        /// <remarks>Pre: none. Post: defined value. Side effects: none.</remarks>
        public LiquidWaterState LiquidWater { get; }

        /// <summary>Local long-term illumination regime.</summary>
        /// <remarks>Pre: none. Post: defined value. Side effects: none.</remarks>
        public IlluminationRegime Illumination { get; }

        /// <summary>Present-day active physical or ecological sources at this site.</summary>
        /// <remarks>Pre: none. Post: bit flags. Side effects: none.</remarks>
        public ActiveSourceFlags ActiveSources { get; }

        /// <summary>Historical landform relics preserved at this site without implying current activity.</summary>
        /// <remarks>Pre: none. Post: bit flags. Side effects: none.</remarks>
        public HistoricalRelicFlags HistoricalRelics { get; }

        /// <summary>Normalized moisture availability in permille (0..1000).</summary>
        /// <remarks>Pre: none. Post: in [0, 1000]. Side effects: none.</remarks>
        public int MoisturePermille { get; }

        /// <summary>Local representative temperature in degrees Celsius.</summary>
        /// <remarks>Pre: none. Post: integer Celsius. Side effects: none.</remarks>
        public int TemperatureC { get; }

        /// <summary>Whether the site is an indoor room-module dungeon (disables base 8 outdoor weather).</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool IsIndoorRoomModule { get; }

        /// <summary>Whether the site belongs to the home planet (must retain all 24 canonical landforms).</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool IsHomePlanet { get; }

        /// <summary>Cosmetic flag indicating planet palette appearance; intentionally ignored by geological rules.</summary>
        /// <remarks>Pre: none. Post: bool; never grants active geological sources. Side effects: none.</remarks>
        public bool PlanetColorImpliesActiveGeology { get; }
    }

    /// <summary>Immutable outcome of validating site features, quest reachability, or home-planet coverage.</summary>
    /// <remarks>
    /// Pre: constructed by <see cref="EnvironmentCompatibilityRules"/>.
    /// Post: <see cref="IsCompatible"/> is true iff no violation has <see cref="CompatibilitySeverity.Reject"/>.
    /// Side effects: none.
    /// </remarks>
    public sealed class CompatibilityCheckResult
    {
        private readonly CompatibilityViolation[] _violations;

        /// <summary>Creates a compatibility check result from diagnostic entries.</summary>
        /// <remarks>
        /// Pre: violations array may be null or empty.
        /// Post: defensive copy stored; IsCompatible computed deterministically.
        /// Side effects: none.
        /// </remarks>
        public CompatibilityCheckResult(IReadOnlyList<CompatibilityViolation> violations, bool requiresAlternativePlacement = false)
        {
            if (violations == null || violations.Count == 0)
            {
                _violations = Array.Empty<CompatibilityViolation>();
                IsCompatible = true;
            }
            else
            {
                _violations = new CompatibilityViolation[violations.Count];
                bool compatible = true;
                for (int i = 0; i < violations.Count; i++)
                {
                    _violations[i] = violations[i];
                    if (violations[i].Severity == CompatibilitySeverity.Reject)
                    {
                        compatible = false;
                    }
                }

                IsCompatible = compatible;
            }

            RequiresAlternativePlacement = requiresAlternativePlacement;
        }

        /// <summary>True when zero Reject-severity violations were found.</summary>
        /// <remarks>Pre: none. Post: deterministic bool. Side effects: none.</remarks>
        public bool IsCompatible { get; }

        /// <summary>True when a quest/home-planet requirement conflicts and must be relocated rather than deleted.</summary>
        /// <remarks>Pre: none. Post: deterministic bool. Side effects: none.</remarks>
        public bool RequiresAlternativePlacement { get; }

        /// <summary>Ordered list of diagnostics emitted by the evaluation.</summary>
        /// <remarks>Pre: none. Post: non-null read-only view. Side effects: none.</remarks>
        public IReadOnlyList<CompatibilityViolation> Violations => _violations;

        /// <summary>Returns true if any diagnostic matches <paramref name="code"/>.</summary>
        /// <remarks>Pre: code is defined. Post: linear scan over Violations. Side effects: none.</remarks>
        public bool HasCode(CompatibilityViolationCode code)
        {
            for (int i = 0; i < _violations.Length; i++)
            {
                if (_violations[i].Code == code)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>Unified outcome for both natural generation and active summoning of a weather anomaly (P3-42).</summary>
    /// <remarks>Pre: returned by <see cref="EnvironmentCompatibilityRules.EvaluateWeatherAnomaly"/>. Post: immutable. Side effects: none.</remarks>
    public readonly struct AnomalyCheckResult
    {
        /// <summary>Creates an anomaly compatibility result.</summary>
        /// <remarks>
        /// Pre: anomaly, origin, and violationCode are defined.
        /// Post: all properties populated; null detail normalized to empty string.
        /// Side effects: none.
        /// </remarks>
        public AnomalyCheckResult(
            bool isAllowed,
            WeatherAnomalyKind anomaly,
            WeatherOrigin origin,
            bool useChargedParticleFallback,
            CompatibilityViolationCode violationCode,
            string detail)
        {
            Contract.Requires(Enum.IsDefined(typeof(WeatherAnomalyKind), anomaly), "anomaly must be defined");
            Contract.Requires(Enum.IsDefined(typeof(WeatherOrigin), origin), "origin must be defined");
            Contract.Requires(Enum.IsDefined(typeof(CompatibilityViolationCode), violationCode), "violationCode must be defined");

            IsAllowed = isAllowed;
            Anomaly = anomaly;
            Origin = origin;
            UseChargedParticleFallback = useChargedParticleFallback;
            ViolationCode = violationCode;
            Detail = detail ?? string.Empty;
        }

        /// <summary>True when the anomaly request is permitted at the given site.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool IsAllowed { get; }

        /// <summary>Evaluated weather anomaly kind.</summary>
        /// <remarks>Pre: none. Post: defined value. Side effects: none.</remarks>
        public WeatherAnomalyKind Anomaly { get; }

        /// <summary>Request origin (Natural, Summoned, or Dispel).</summary>
        /// <remarks>Pre: none. Post: defined value. Side effects: none.</remarks>
        public WeatherOrigin Origin { get; }

        /// <summary>True when an ion storm in vacuum must degrade to charged-particle and device interference.</summary>
        /// <remarks>Pre: none. Post: true only for allowed IonStorm in AtmosphereState.None. Side effects: none.</remarks>
        public bool UseChargedParticleFallback { get; }

        /// <summary>Violation code when disallowed, or <see cref="CompatibilityViolationCode.None"/> when allowed.</summary>
        /// <remarks>Pre: none. Post: defined value. Side effects: none.</remarks>
        public CompatibilityViolationCode ViolationCode { get; }

        /// <summary>Human-readable explanation of the evaluation result.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public string Detail { get; }
    }

    /// <summary>Mandatory environmental requirement attached to a quest target or key POI (P3-42).</summary>
    /// <remarks>Pre: targetId non-empty. Post: immutable; never silently deleted on conflict. Side effects: none.</remarks>
    public readonly struct QuestRequirement
    {
        /// <summary>Creates a quest target environmental requirement descriptor.</summary>
        /// <remarks>
        /// Pre: targetId must not be null or whitespace.
        /// Post: all properties equal supplied arguments.
        /// Side effects: none.
        /// </remarks>
        public QuestRequirement(
            string targetId,
            bool requiresWater = false,
            bool requiresActiveVolcanism = false,
            bool requiresFlora = false,
            bool requiresAtmosphere = false)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(targetId), "targetId is required");
            TargetId = targetId;
            RequiresWater = requiresWater;
            RequiresActiveVolcanism = requiresActiveVolcanism;
            RequiresFlora = requiresFlora;
            RequiresAtmosphere = requiresAtmosphere;
        }

        /// <summary>Identifier of the quest target or mandatory POI.</summary>
        /// <remarks>Pre: none. Post: non-empty. Side effects: none.</remarks>
        public string TargetId { get; }

        /// <summary>True when the quest target requires persistent liquid water.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool RequiresWater { get; }

        /// <summary>True when the quest target requires active volcanic activity.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool RequiresActiveVolcanism { get; }

        /// <summary>True when the quest target requires living flora/habitat.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool RequiresFlora { get; }

        /// <summary>True when the quest target requires a non-vacuum atmosphere.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool RequiresAtmosphere { get; }
    }

    /// <summary>
    /// Pure .NET environment compatibility and weather-source rules for Cosmos Chimera Forge (P3-42).
    /// Enforces separation of historical landforms vs. active sources, rejects incompatible airless/dry/eternal-dark/fresh-lava
    /// combinations, unifies natural vs. summoned anomaly checks, and preserves home-planet and quest reachability.
    /// </summary>
    /// <remarks>
    /// Pre: zero UnityEngine or physics dependency; integer-only thresholds and deterministic FNV-1a hashing.
    /// Post: stateless and thread-safe pure rule evaluation.
    /// Side effects: none.
    /// </remarks>
    public static class EnvironmentCompatibilityRules
    {
        /// <summary>Rules revision version; bump when compatibility rules or thresholds change.</summary>
        /// <remarks>Pre: none. Post: constant &gt;= 1. Side effects: none.</remarks>
        public const int RulesVersion = 1;

        /// <summary>Integer permille base representing 100%.</summary>
        /// <remarks>Pre: none. Post: constant == 1000. Side effects: none.</remarks>
        public const int PermilleBase = 1000;

        /// <summary>Minimum moisture (permille) required for dense fog or heavy precipitation.</summary>
        /// <remarks>Pre: none. Post: constant == 500. Side effects: none.</remarks>
        public const int DenseWeatherMoistureThresholdPermille = 500;

        /// <summary>Minimum moisture (permille) required for dense forest growth.</summary>
        /// <remarks>Pre: none. Post: constant == 450. Side effects: none.</remarks>
        public const int DenseForestMoistureThresholdPermille = 450;

        /// <summary>Required number of distinct canonical landforms on the home planet.</summary>
        /// <remarks>Pre: none. Post: constant == 24. Side effects: none.</remarks>
        public const int RequiredHomePlanetLandformCount = 24;

        private static readonly string[] CanonicalLandformArray =
        {
            "volcano_foothills",
            "basalt_terrace",
            "rift_valley",
            "ice_field",
            "glacier",
            "tundra",
            "cirque",
            "moraine",
            "cavern_outer",
            "karst",
            "grassland",
            "granite_domes",
            "mountain",
            "plateau",
            "slate_cliffs",
            "archipelago",
            "fjord",
            "eternal_day",
            "eternal_night",
            "river_valley",
            "forest",
            "swamp",
            "desert",
            "canyon",
        };

        private static readonly HashSet<string> CanonicalLandformSet =
            new HashSet<string>(CanonicalLandformArray, StringComparer.Ordinal);

        private static readonly HashSet<string> IndoorRoomModuleSet =
            new HashSet<string>(StringComparer.Ordinal)
            {
                "laboratory",
                "deep_sea",
                "cave",
                "tower",
                "space",
                "temple",
            };

        /// <summary>All 24 canonical general-surface landform identifiers from landform-identity.md.</summary>
        /// <remarks>Pre: none. Post: Count == 24, deterministic order. Side effects: none.</remarks>
        public static IReadOnlyList<string> CanonicalLandformIds => CanonicalLandformArray;

        /// <summary>Returns true if <paramref name="landformId"/> is one of the 24 canonical general-surface landforms.</summary>
        /// <remarks>Pre: landformId may be null. Post: case-sensitive ordinal match. Side effects: none.</remarks>
        public static bool IsCanonicalLandform(string landformId)
            => !string.IsNullOrEmpty(landformId) && CanonicalLandformSet.Contains(landformId);

        /// <summary>Returns true if <paramref name="landformId"/> is an indoor room-module dungeon.</summary>
        /// <remarks>Pre: landformId may be null. Post: case-sensitive ordinal match. Side effects: none.</remarks>
        public static bool IsIndoorRoomModuleLandform(string landformId)
            => !string.IsNullOrEmpty(landformId) && IndoorRoomModuleSet.Contains(landformId);

        /// <summary>
        /// Returns true if a historical landform relic may be preserved at the given site context.
        /// Historical relics (ancient riverbeds, retreated glacial valleys, old cooled lava, eroded channels,
        /// frozen relics, paleoclimate relics) never require present-day active sources to remain valid.
        /// </summary>
        /// <remarks>
        /// Pre: none.
        /// Post: always returns true for valid historical relic flags, independent of active sources or planet palette.
        /// Side effects: none.
        /// </remarks>
        public static bool CanPreserveHistoricalRelic(HistoricalRelicFlags relic, in EnvironmentSiteContext context)
        {
            return relic == HistoricalRelicFlags.None || (relic & (
                HistoricalRelicFlags.AncientRiverbed |
                HistoricalRelicFlags.RetreatedGlacialValley |
                HistoricalRelicFlags.OldCooledLava |
                HistoricalRelicFlags.ErodedOrDryChannel |
                HistoricalRelicFlags.FrozenRelic |
                HistoricalRelicFlags.PaleoclimateRelic)) != 0;
        }

        /// <summary>
        /// Validates requested local dynamic features against the site's atmosphere, liquid water, illumination,
        /// and active sources. Intentionally ignores <see cref="EnvironmentSiteContext.PlanetColorImpliesActiveGeology"/>.
        /// </summary>
        /// <remarks>
        /// Pre: context initialized with valid enums and moisturePermille in [0, 1000].
        /// Post: returns deterministic list of violations; IsCompatible is true iff zero Reject violations exist.
        /// Side effects: none.
        /// </remarks>
        public static CompatibilityCheckResult EvaluateSiteFeatures(in EnvironmentSiteContext context, LocalFeatureFlags requestedFeatures)
        {
            var violations = new List<CompatibilityViolation>();
            ActiveSourceFlags sources = context.ActiveSources;

            // 1. Historical vs active source separation (planet color never grants active sources).
            if ((requestedFeatures & LocalFeatureFlags.ActiveFlowingWater) != 0 &&
                ((sources & ActiveSourceFlags.FlowingWater) == 0 || context.LiquidWater != LiquidWaterState.PersistentLiquid))
            {
                violations.Add(new CompatibilityViolation(
                    CompatibilityViolationCode.ActiveWaterWithoutSource,
                    CompatibilitySeverity.Reject,
                    "Active flowing water requires both ActiveSourceFlags.FlowingWater and LiquidWaterState.PersistentLiquid."));
            }

            if ((requestedFeatures & LocalFeatureFlags.ActiveGlacierFlow) != 0 &&
                (sources & ActiveSourceFlags.ActiveIceMotion) == 0)
            {
                violations.Add(new CompatibilityViolation(
                    CompatibilityViolationCode.ActiveIceWithoutSource,
                    CompatibilitySeverity.Reject,
                    "Active glacier/ice motion requires ActiveSourceFlags.ActiveIceMotion."));
            }

            if ((requestedFeatures & LocalFeatureFlags.ActiveVolcanicEruption) != 0 &&
                (sources & ActiveSourceFlags.ActiveEruption) == 0)
            {
                violations.Add(new CompatibilityViolation(
                    CompatibilityViolationCode.ActiveEruptionWithoutSource,
                    CompatibilitySeverity.Reject,
                    "Active volcanic eruption requires ActiveSourceFlags.ActiveEruption (planet color alone does not imply activity)."));
            }

            // 2. Atmosphere checks: airless vs thin vs moisture-backed dense weather/forest.
            bool isIndoor = context.IsIndoorRoomModule || IsIndoorRoomModuleLandform(context.LandformId);
            if (context.Atmosphere == AtmosphereState.None)
            {
                LocalFeatureFlags airOnly =
                    LocalFeatureFlags.WindOrAirborneSound |
                    LocalFeatureFlags.RainOrPrecipitation |
                    LocalFeatureFlags.DenseFog |
                    LocalFeatureFlags.DustLifting |
                    LocalFeatureFlags.AtmosphericLightning;
                if ((requestedFeatures & airOnly) != 0)
                {
                    violations.Add(new CompatibilityViolation(
                        CompatibilityViolationCode.AirlessBlocksAtmosphericWeather,
                        CompatibilitySeverity.Reject,
                        "Airless environment forbids wind, rain, fog, dust lifting, airborne sound, and atmospheric lightning."));
                }
            }
            else if (context.Atmosphere == AtmosphereState.Thin)
            {
                if ((requestedFeatures & (LocalFeatureFlags.RainOrPrecipitation | LocalFeatureFlags.DenseFog | LocalFeatureFlags.DenseForest)) != 0)
                {
                    violations.Add(new CompatibilityViolation(
                        CompatibilityViolationCode.ThinAtmosphereBlocksDenseWeatherOrForest,
                        CompatibilitySeverity.Reject,
                        "Thin atmosphere permits dust lifting but forbids dense fog, heavy precipitation, and dense forest."));
                }
            }

            if (!isIndoor && (requestedFeatures & (LocalFeatureFlags.RainOrPrecipitation | LocalFeatureFlags.DenseFog)) != 0)
            {
                bool hasMoisture = context.MoisturePermille >= DenseWeatherMoistureThresholdPermille ||
                                   (sources & ActiveSourceFlags.MoistureSupply) != 0;
                if (!hasMoisture)
                {
                    violations.Add(new CompatibilityViolation(
                        CompatibilityViolationCode.InsufficientMoistureForDenseWeatherOrForest,
                        CompatibilitySeverity.Reject,
                        "Dense fog and strong precipitation require sufficient moisture supply."));
                }
            }

            if ((requestedFeatures & LocalFeatureFlags.DenseForest) != 0)
            {
                bool hasForestMoisture = context.MoisturePermille >= DenseForestMoistureThresholdPermille &&
                                         context.LiquidWater != LiquidWaterState.None &&
                                         context.LiquidWater != LiquidWaterState.Frozen;
                if (!hasForestMoisture)
                {
                    violations.Add(new CompatibilityViolation(
                        CompatibilityViolationCode.InsufficientMoistureForDenseWeatherOrForest,
                        CompatibilitySeverity.Reject,
                        "Dense forest requires adequate moisture and non-frozen liquid water availability."));
                }
            }

            // 3. Dry / liquid-water checks.
            if (context.LiquidWater != LiquidWaterState.PersistentLiquid)
            {
                if ((requestedFeatures & LocalFeatureFlags.AquaticVegetation) != 0)
                {
                    violations.Add(new CompatibilityViolation(
                        CompatibilityViolationCode.DryBlocksAquaticVegetation,
                        CompatibilitySeverity.Reject,
                        "Aquatic vegetation cannot coexist with dry, frozen, or trace-only water states."));
                }

                if ((requestedFeatures & LocalFeatureFlags.SwimTriggerZone) != 0)
                {
                    violations.Add(new CompatibilityViolation(
                        CompatibilityViolationCode.DryBlocksSwimTriggerZone,
                        CompatibilitySeverity.Reject,
                        "Swim trigger zone cannot coexist with dry, frozen, or trace-only water states."));
                }
            }

            // 4. Illumination and eternal-dark ecology checks.
            bool isConstantLight = context.Illumination == IlluminationRegime.ConstantEternalDay ||
                                   context.Illumination == IlluminationRegime.ConstantEternalNight;
            if ((requestedFeatures & LocalFeatureFlags.ConstantDayNightOverride) != 0 &&
                (!isConstantLight || (sources & ActiveSourceFlags.OrbitMatchesConstantLight) == 0))
            {
                violations.Add(new CompatibilityViolation(
                    CompatibilityViolationCode.ConstantIlluminationWithoutOrbitMatch,
                    CompatibilitySeverity.Reject,
                    "Constant eternal day/night requires matching rotation and orbit conditions."));
            }

            if ((requestedFeatures & LocalFeatureFlags.EternalDarkEcology) != 0)
            {
                bool hasRealEnergy = (sources & (ActiveSourceFlags.ExternalOrganicMatter | ActiveSourceFlags.ChemosyntheticProducers)) != 0;
                if (!hasRealEnergy)
                {
                    violations.Add(new CompatibilityViolation(
                        CompatibilityViolationCode.EternalDarkEcologyWithoutEnergySource,
                        CompatibilitySeverity.Reject,
                        "Eternal-dark ecology requires external organic matter or chemosynthetic producers; bioluminescence does not supply energy."));
                }
            }

            // 5. Fresh lava vs flora checks (old cooled lava is allowed via HistoricalRelicFlags.OldCooledLava).
            if ((requestedFeatures & LocalFeatureFlags.FreshLavaSurface) != 0 &&
                (requestedFeatures & (LocalFeatureFlags.MatureOrPioneerFlora | LocalFeatureFlags.DenseForest)) != 0)
            {
                violations.Add(new CompatibilityViolation(
                    CompatibilityViolationCode.FreshLavaBlocksFlora,
                    CompatibilitySeverity.Reject,
                    "Fresh lava surfaces must remain bare; only old cooled lava may host dead wood or pioneer flora."));
            }

            // 6. Basalt terrace volcanic ash rule (no intrinsic ash source).
            if ((requestedFeatures & LocalFeatureFlags.VolcanicAshFall) != 0 &&
                string.Equals(context.LandformId, "basalt_terrace", StringComparison.Ordinal) &&
                !HasActiveAshSource(context))
            {
                violations.Add(new CompatibilityViolation(
                    CompatibilityViolationCode.BasaltTerraceAshWithoutActiveSource,
                    CompatibilitySeverity.Reject,
                    "basalt_terrace has no intrinsic ash source; volcanic ash requires a nearby active ash source or lava-planet background."));
            }

            return new CompatibilityCheckResult(violations);
        }

        /// <summary>
        /// Returns true if an atmospheric vortex may spawn at the given site context.
        /// Vacuum environments disable all air vortices.
        /// </summary>
        /// <remarks>
        /// Pre: context initialized; vortex defined; permille values in [0, 1000].
        /// Post: pure deterministic bool.
        /// Side effects: none.
        /// </remarks>
        public static bool CanSpawnVortex(
            in EnvironmentSiteContext context,
            AtmosphericVortexKind vortex,
            int rainPermille = 0,
            int snowPermille = 0,
            int tornadoEffectivePermille = 0)
        {
            Contract.Requires(Enum.IsDefined(typeof(AtmosphericVortexKind), vortex), "vortex must be defined");
            if (context.Atmosphere == AtmosphereState.None)
            {
                return false;
            }

            if (context.IsIndoorRoomModule || IsIndoorRoomModuleLandform(context.LandformId))
            {
                return false;
            }

            if (string.Equals(context.PlanetTypeId, "cradle_planet", StringComparison.Ordinal))
            {
                return false;
            }

            switch (vortex)
            {
                case AtmosphericVortexKind.DustDevil:
                    return IsDustDevilLandform(context.LandformId) && rainPermille < 200 && snowPermille < 200;
                case AtmosphericVortexKind.Tornado:
                    return tornadoEffectivePermille >= 300;
                case AtmosphericVortexKind.Eddy:
                    return true;
                case AtmosphericVortexKind.Cyclone:
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>Returns true if atmospheric lightning discharge is physically permitted at this site.</summary>
        /// <remarks>Pre: context initialized. Post: false in vacuum or indoor room modules. Side effects: none.</remarks>
        public static bool CanUseAtmosphericLightning(in EnvironmentSiteContext context)
        {
            return context.Atmosphere != AtmosphereState.None &&
                   !context.IsIndoorRoomModule &&
                   !IsIndoorRoomModuleLandform(context.LandformId);
        }

        /// <summary>
        /// Unified compatibility gate for both natural generation and player-summoned weather anomalies (weather.md).
        /// Dispelling anomalies is always allowed. Ion storms in vacuum degrade to charged-particle interference.
        /// </summary>
        /// <remarks>
        /// Pre: context initialized; anomaly and origin defined.
        /// Post: identical environmental constraints apply to Natural and Summoned origins.
        /// Side effects: none.
        /// </remarks>
        public static AnomalyCheckResult EvaluateWeatherAnomaly(
            in EnvironmentSiteContext context,
            WeatherAnomalyKind anomaly,
            WeatherOrigin origin)
        {
            Contract.Requires(Enum.IsDefined(typeof(WeatherAnomalyKind), anomaly), "anomaly must be defined");
            Contract.Requires(Enum.IsDefined(typeof(WeatherOrigin), origin), "origin must be defined");

            if (origin == WeatherOrigin.Dispel)
            {
                return new AnomalyCheckResult(
                    true,
                    anomaly,
                    origin,
                    false,
                    CompatibilityViolationCode.None,
                    "Dispelling active anomalies is unrestricted.");
            }

            if (string.Equals(context.PlanetTypeId, "cradle_planet", StringComparison.Ordinal))
            {
                return new AnomalyCheckResult(
                    false,
                    anomaly,
                    origin,
                    false,
                    CompatibilityViolationCode.CradlePlanetFixedClear,
                    "cradle_planet weather is fixed clear.");
            }

            if (!IsAnomalyNativeToLandform(anomaly, context.LandformId, context.PlanetTypeId))
            {
                if (IsPlanetRestrictedAnomaly(anomaly) && IsAnomalyTerrainMatchOnly(anomaly, context.LandformId))
                {
                    return new AnomalyCheckResult(
                        false,
                        anomaly,
                        origin,
                        false,
                        CompatibilityViolationCode.AnomalyPlanetTypeMismatch,
                        "Anomaly matches terrain id but not the required planet type.");
                }

                return new AnomalyCheckResult(
                    false,
                    anomaly,
                    origin,
                    false,
                    CompatibilityViolationCode.AnomalyNotNativeToLandform,
                    "Anomaly is not native to this landform.");
            }

            switch (anomaly)
            {
                case WeatherAnomalyKind.VolcanicAsh:
                    if (string.Equals(context.LandformId, "basalt_terrace", StringComparison.Ordinal) &&
                        !HasActiveAshSource(context))
                    {
                        return new AnomalyCheckResult(
                            false,
                            anomaly,
                            origin,
                            false,
                            CompatibilityViolationCode.AnomalyRequiresActiveAshSource,
                            "basalt_terrace requires a nearby active ash source or lava_planet background.");
                    }

                    if (!HasActiveAshSource(context) && (context.ActiveSources & ActiveSourceFlags.ActiveEruption) == 0)
                    {
                        return new AnomalyCheckResult(
                            false,
                            anomaly,
                            origin,
                            false,
                            CompatibilityViolationCode.AnomalyRequiresActiveAshSource,
                            "Volcanic ash requires an active eruption, nearby ash source, or lava_planet background.");
                    }

                    break;

                case WeatherAnomalyKind.Tornado:
                    if (context.Atmosphere == AtmosphereState.None)
                    {
                        return new AnomalyCheckResult(
                            false,
                            anomaly,
                            origin,
                            false,
                            CompatibilityViolationCode.AnomalyRequiresAtmosphere,
                            "Air vortices/tornadoes are disabled in vacuum.");
                    }

                    break;

                case WeatherAnomalyKind.IonStorm:
                    if (context.Atmosphere == AtmosphereState.None)
                    {
                        return new AnomalyCheckResult(
                            true,
                            anomaly,
                            origin,
                            useChargedParticleFallback: true,
                            CompatibilityViolationCode.None,
                            "Ion storm in vacuum degrades to charged-particle and device interference.");
                    }

                    break;

                case WeatherAnomalyKind.SporeHaze:
                    if (context.Atmosphere == AtmosphereState.None)
                    {
                        return new AnomalyCheckResult(
                            false,
                            anomaly,
                            origin,
                            false,
                            CompatibilityViolationCode.AnomalyRequiresAtmosphere,
                            "Spore haze requires an atmosphere.");
                    }

                    if (context.MoisturePermille < DenseWeatherMoistureThresholdPermille &&
                        (context.ActiveSources & ActiveSourceFlags.MoistureSupply) == 0)
                    {
                        return new AnomalyCheckResult(
                            false,
                            anomaly,
                            origin,
                            false,
                            CompatibilityViolationCode.AnomalyRequiresMoistureOrWater,
                            "Spore haze requires adequate moisture supply.");
                    }

                    break;

                case WeatherAnomalyKind.SaltSpray:
                    if (context.Atmosphere == AtmosphereState.None)
                    {
                        return new AnomalyCheckResult(
                            false,
                            anomaly,
                            origin,
                            false,
                            CompatibilityViolationCode.AnomalyRequiresAtmosphere,
                            "Salt spray requires an atmosphere.");
                    }

                    if (context.LiquidWater != LiquidWaterState.PersistentLiquid)
                    {
                        return new AnomalyCheckResult(
                            false,
                            anomaly,
                            origin,
                            false,
                            CompatibilityViolationCode.AnomalyRequiresMoistureOrWater,
                            "Salt spray requires persistent liquid water.");
                    }

                    break;

                case WeatherAnomalyKind.SolarFlare:
                    if (context.Illumination == IlluminationRegime.ConstantEternalNight)
                    {
                        return new AnomalyCheckResult(
                            false,
                            anomaly,
                            origin,
                            false,
                            CompatibilityViolationCode.AnomalyDisallowedInCurrentIllumination,
                            "Solar flare occurs only in daylight and cannot occur during constant eternal night.");
                    }

                    break;

                case WeatherAnomalyKind.Miasma:
                    if (context.Illumination == IlluminationRegime.ConstantEternalDay)
                    {
                        return new AnomalyCheckResult(
                            false,
                            anomaly,
                            origin,
                            false,
                            CompatibilityViolationCode.AnomalyDisallowedInCurrentIllumination,
                            "Miasma occurs only at dusk/night and cannot occur during constant eternal day.");
                    }

                    break;
            }

            return new AnomalyCheckResult(
                true,
                anomaly,
                origin,
                false,
                CompatibilityViolationCode.None,
                "Anomaly is compatible with site environment and landform.");
        }

        /// <summary>
        /// Returns true when <paramref name="anomaly"/> is native to the specified landform and planet type
        /// per weather.md table (including Future-era settlement proximity for <see cref="WeatherAnomalyKind.RadDust"/>).
        /// </summary>
        /// <remarks>Pre: anomaly defined. Post: deterministic table lookup. Side effects: none.</remarks>
        public static bool IsAnomalyNativeToLandform(
            WeatherAnomalyKind anomaly,
            string landformId,
            string planetTypeId,
            bool isFutureEraSettlementProximity = false)
        {
            Contract.Requires(Enum.IsDefined(typeof(WeatherAnomalyKind), anomaly), "anomaly must be defined");
            string lf = landformId ?? string.Empty;
            string pt = planetTypeId ?? string.Empty;

            switch (anomaly)
            {
                case WeatherAnomalyKind.RadDust:
                    return isFutureEraSettlementProximity ||
                        (pt == "crystal_planet" && (lf == "laboratory" || lf == "cave" || lf == "cavern_outer"));
                case WeatherAnomalyKind.SporeHaze:
                    return pt == "verdant_planet" && (lf == "rainforest" || lf == "forest" || lf == "swamp");
                case WeatherAnomalyKind.SaltSpray:
                    return lf == "archipelago" || lf == "fjord" || lf == "deep_sea";
                case WeatherAnomalyKind.VolcanicAsh:
                    if (lf == "volcano" || lf == "volcano_foothills" || lf == "rift_valley" || lf == "basalt_terrace")
                    {
                        return true;
                    }

                    return pt == "lava_planet" && !IsIndoorRoomModuleLandform(lf);
                case WeatherAnomalyKind.CrystalDust:
                    return pt == "crystal_planet" &&
                           (lf == "canyon" || lf == "karst" || lf == "granite_domes" || lf == "slate_cliffs" || lf == "cave");
                case WeatherAnomalyKind.DiamondDust:
                    return lf == "ice_cap" || lf == "glacier" || lf == "cirque" || lf == "tundra" || lf == "ice_field";
                case WeatherAnomalyKind.Tornado:
                    return lf == "plateau" || lf == "desert" || lf == "space" ||
                           (pt == "storm_planet" && lf == "mountain");
                case WeatherAnomalyKind.IonStorm:
                    return lf == "tower" || lf == "space" ||
                           (pt == "storm_planet" && (lf == "plateau" || lf == "archipelago" || lf == "mountain"));
                case WeatherAnomalyKind.SolarFlare:
                    return lf == "eternal_day" || lf == "temple" || lf == "space";
                case WeatherAnomalyKind.Miasma:
                    return lf == "eternal_night" || lf == "labyrinth" || lf == "swamp";
                default:
                    return false;
            }
        }

        /// <summary>
        /// Checks whether a mandatory quest target's environmental requirements are satisfied at the candidate site.
        /// Never deletes the quest target; conflicts return <see cref="CompatibilityCheckResult.RequiresAlternativePlacement"/> = true.
        /// </summary>
        /// <remarks>
        /// Pre: context initialized; requirement.TargetId non-empty.
        /// Post: incompatible sites emit QuestReachabilityConflict with RequiresAlternativePlacement == true.
        /// Side effects: none.
        /// </remarks>
        public static CompatibilityCheckResult EvaluateQuestReachability(
            in EnvironmentSiteContext context,
            in QuestRequirement requirement)
        {
            var violations = new List<CompatibilityViolation>();
            bool relocate = false;

            if (requirement.RequiresWater && context.LiquidWater != LiquidWaterState.PersistentLiquid)
            {
                relocate = true;
                violations.Add(new CompatibilityViolation(
                    CompatibilityViolationCode.QuestReachabilityConflict,
                    CompatibilitySeverity.Reject,
                    $"Quest target '{requirement.TargetId}' requires persistent liquid water; select a compatible location instead of deleting the target."));
            }

            if (requirement.RequiresActiveVolcanism && (context.ActiveSources & ActiveSourceFlags.ActiveEruption) == 0)
            {
                relocate = true;
                violations.Add(new CompatibilityViolation(
                    CompatibilityViolationCode.QuestReachabilityConflict,
                    CompatibilitySeverity.Reject,
                    $"Quest target '{requirement.TargetId}' requires an active volcanic source; select a compatible location instead of deleting the target."));
            }

            if (requirement.RequiresFlora &&
                (context.LiquidWater == LiquidWaterState.None || context.Atmosphere == AtmosphereState.None))
            {
                relocate = true;
                violations.Add(new CompatibilityViolation(
                    CompatibilityViolationCode.QuestReachabilityConflict,
                    CompatibilitySeverity.Reject,
                    $"Quest target '{requirement.TargetId}' requires living flora conditions; select a compatible location instead of deleting the target."));
            }

            if (requirement.RequiresAtmosphere && context.Atmosphere == AtmosphereState.None)
            {
                relocate = true;
                violations.Add(new CompatibilityViolation(
                    CompatibilityViolationCode.QuestReachabilityConflict,
                    CompatibilitySeverity.Reject,
                    $"Quest target '{requirement.TargetId}' requires an atmosphere; select a compatible location instead of deleting the target."));
            }

            return new CompatibilityCheckResult(violations, requiresAlternativePlacement: relocate);
        }

        /// <summary>
        /// Verifies that the home planet preserves all 24 canonical general-surface landforms.
        /// </summary>
        /// <remarks>
        /// Pre: presentLandformIds may be null or contain duplicates.
        /// Post: emits one HomePlanetLandformMissing Reject violation per missing canonical landform.
        /// Side effects: none.
        /// </remarks>
        public static CompatibilityCheckResult EvaluateHomePlanetCoverage(IReadOnlyCollection<string> presentLandformIds)
        {
            var present = new HashSet<string>(StringComparer.Ordinal);
            if (presentLandformIds != null)
            {
                foreach (string id in presentLandformIds)
                {
                    if (!string.IsNullOrEmpty(id))
                    {
                        present.Add(id);
                    }
                }
            }

            var violations = new List<CompatibilityViolation>();
            for (int i = 0; i < CanonicalLandformArray.Length; i++)
            {
                string required = CanonicalLandformArray[i];
                if (!present.Contains(required))
                {
                    violations.Add(new CompatibilityViolation(
                        CompatibilityViolationCode.HomePlanetLandformMissing,
                        CompatibilitySeverity.Reject,
                        $"Home planet must retain canonical landform '{required}'."));
                }
            }

            return new CompatibilityCheckResult(violations, requiresAlternativePlacement: violations.Count > 0);
        }

        /// <summary>
        /// Computes a deterministic 64-bit FNV-1a hash of the site context and requested feature flags
        /// for reproducible cross-platform verification snapshots.
        /// </summary>
        /// <remarks>Pre: none. Post: identical inputs yield identical 64-bit hash. Side effects: none.</remarks>
        public static ulong ComputeContextHash(in EnvironmentSiteContext context, LocalFeatureFlags features)
        {
            ulong hash = 14695981039346656037UL;
            hash = MixInt(hash, RulesVersion);
            hash = MixString(hash, context.LandformId);
            hash = MixString(hash, context.PlanetTypeId);
            hash = MixInt(hash, (int)context.Atmosphere);
            hash = MixInt(hash, (int)context.LiquidWater);
            hash = MixInt(hash, (int)context.Illumination);
            hash = MixInt(hash, (int)context.ActiveSources);
            hash = MixInt(hash, (int)context.HistoricalRelics);
            hash = MixInt(hash, context.MoisturePermille);
            hash = MixInt(hash, context.TemperatureC);
            hash = MixInt(hash, context.IsIndoorRoomModule ? 1 : 0);
            hash = MixInt(hash, context.IsHomePlanet ? 1 : 0);
            hash = MixInt(hash, (int)features);
            return hash;
        }

        private static bool HasActiveAshSource(in EnvironmentSiteContext context)
        {
            return (context.ActiveSources & (ActiveSourceFlags.NearbyVolcanicAshSource | ActiveSourceFlags.LavaPlanetBackground)) != 0 ||
                   string.Equals(context.PlanetTypeId, "lava_planet", StringComparison.Ordinal);
        }

        private static bool IsDustDevilLandform(string landformId)
        {
            return landformId == "desert" ||
                   landformId == "plateau" ||
                   landformId == "canyon" ||
                   landformId == "grassland" ||
                   landformId == "rift_valley" ||
                   landformId == "basalt_terrace" ||
                   landformId == "granite_domes" ||
                   landformId == "eternal_day";
        }

        private static bool IsPlanetRestrictedAnomaly(WeatherAnomalyKind anomaly)
        {
            return anomaly == WeatherAnomalyKind.RadDust ||
                   anomaly == WeatherAnomalyKind.SporeHaze ||
                   anomaly == WeatherAnomalyKind.CrystalDust;
        }

        private static bool IsAnomalyTerrainMatchOnly(WeatherAnomalyKind anomaly, string landformId)
        {
            switch (anomaly)
            {
                case WeatherAnomalyKind.RadDust:
                    return landformId == "laboratory" || landformId == "cave" || landformId == "cavern_outer";
                case WeatherAnomalyKind.SporeHaze:
                    return landformId == "rainforest" || landformId == "forest" || landformId == "swamp";
                case WeatherAnomalyKind.CrystalDust:
                    return landformId == "canyon" || landformId == "karst" || landformId == "granite_domes" ||
                           landformId == "slate_cliffs" || landformId == "cave";
                default:
                    return false;
            }
        }

        private static ulong MixInt(ulong hash, int value)
        {
            unchecked
            {
                uint u = (uint)value;
                hash ^= u & 0xFFU;
                hash *= 1099511628211UL;
                hash ^= (u >> 8) & 0xFFU;
                hash *= 1099511628211UL;
                hash ^= (u >> 16) & 0xFFU;
                hash *= 1099511628211UL;
                hash ^= (u >> 24) & 0xFFU;
                hash *= 1099511628211UL;
                return hash;
            }
        }

        private static ulong MixString(ulong hash, string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return MixInt(hash, 0);
            }

            hash = MixInt(hash, value.Length);
            unchecked
            {
                for (int i = 0; i < value.Length; i++)
                {
                    hash ^= value[i];
                    hash *= 1099511628211UL;
                }

                hash ^= 0xFFUL;
                hash *= 1099511628211UL;
                return hash;
            }
        }
    }
}
