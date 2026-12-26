using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;

namespace Cosmimera.WorldGen
{
    /// <summary>Planet context governing whether entry without immunity is denied or triggers soft hazards.</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum TerrainPlanetContext
    {
        /// <summary>Randomly generated planet: matching immunity or active trial-master exemption is required to enter.</summary>
        RandomPlanet = 0,

        /// <summary>Home planet (lobby world): entry is always permitted, but lacking immunity or trial exemption applies soft hazards.</summary>
        HomePlanet = 1,
    }

    /// <summary>Team slot role contributing a field utility toward terrain immunity admission.</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum PartySlotRole
    {
        /// <summary>Lead roster slot (up to 6 main creatures): grants both field utilities and combat abilities.</summary>
        Lead = 0,

        /// <summary>Assistant slot paired with a capture vessel: grants out-of-combat field utility regardless of vessel type.</summary>
        VesselAssistant = 1,
    }

    /// <summary>Capture vessel type equipped on an assistant slot (field-utilities.md section 1).</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum AssistantVesselKind
    {
        /// <summary>Not applicable (used for Lead slots).</summary>
        None = 0,

        /// <summary>Talisman card: enables combat active moves; out-of-combat field utilities remain active.</summary>
        TalismanCard = 1,

        /// <summary>Glass bead: enables combat passive traits; out-of-combat field utilities remain active.</summary>
        GlassBead = 2,

        /// <summary>Magic cube: unlocks overload and fixed elemental/resistance bonuses only; out-of-combat field utilities remain active.</summary>
        MagicCube = 3,
    }

    /// <summary>Source that granted exemption from advanced terrain background exposure.</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum TerrainExemptionSource
    {
        /// <summary>No immunity or trial-master exemption is active.</summary>
        None = 0,

        /// <summary>Matching <c>immune_*</c> trait is provided by a Lead creature.</summary>
        LeadImmunity = 1,

        /// <summary>Matching <c>immune_*</c> trait is provided by a VesselAssistant creature (any vessel kind).</summary>
        VesselAssistantImmunity = 2,

        /// <summary>An active, uncompleted terrain trial has the trial master escorting the party.</summary>
        TrialMasterExemption = 3,
    }

    /// <summary>Admission decision for a party attempting to enter one of the ten advanced terrains.</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum TerrainAdmissionStatus
    {
        /// <summary>Admitted with full background exposure immunity (lead, vessel assistant, or trial master).</summary>
        AdmittedImmune = 0,

        /// <summary>Admitted on the home planet without immunity or trial exemption; soft background hazards apply.</summary>
        AdmittedWithSoftHazard = 1,

        /// <summary>Entry denied on a random planet because neither matching immunity nor active trial exemption is present.</summary>
        DeniedMissingImmunity = 2,

        /// <summary>Terrain id or alias is not one of the ten advanced terrains.</summary>
        UnknownTerrain = 3,
    }

    /// <summary>Classification separating background exposure from direct hits and physical terrain interactions.</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum HazardEventChannel
    {
        /// <summary>Passive ambient terrain exposure (overheat, frostbite, miasma, pressure, magnetize, dazzle, fear).</summary>
        BackgroundExposure = 0,

        /// <summary>Active direct hit from an eruption, projectile, arc discharge, beam, or hazard strike.</summary>
        DirectHit = 1,

        /// <summary>Physical ground or cover destruction event.</summary>
        GroundDestruction = 2,

        /// <summary>Water current, wind gust, or depressurization push force.</summary>
        CurrentOrFlow = 3,

        /// <summary>Mechanical impact (press, moving arm, falling rock, conveyor collision).</summary>
        MechanicalImpact = 4,
    }

    /// <summary>Outcome of evaluating a single terrain damage or ailment event against immunity and deduplication rules.</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum HazardResolutionOutcome
    {
        /// <summary>Event applied normally (damage/ailment computed with deterministic permille math).</summary>
        Applied = 0,

        /// <summary>Background exposure event negated by lead immunity, vessel-assistant immunity, or active trial exemption.</summary>
        WaivedByExemption = 1,

        /// <summary>Direct-hit or physical event negated by active combat invincibility frames.</summary>
        NegatedByInvincibility = 2,

        /// <summary>Duplicate event suppressed so the same event cannot settle on both background and direct-hit channels.</summary>
        SuppressedDuplicate = 3,
    }

    /// <summary>Bitmask flags for spatial movement limits that remain enforced even when terrain immunity is active.</summary>
    /// <remarks>Pre: none. Post: stable bitmask values. Side effects: none.</remarks>
    [Flags]
    public enum TerrainMovementLimitFlags
    {
        /// <summary>No special movement limit beyond standard ground traversal.</summary>
        None = 0,

        /// <summary>Low-friction slippery surface inertia remains active (ice_cap).</summary>
        SlipperyInertia = 1 << 0,

        /// <summary>Water surface crossing requires <c>swim</c> or <c>dive</c> (deep_sea surface).</summary>
        RequiresSwimOrDive = 1 << 1,

        /// <summary>Underwater depth greater than 1 m requires <c>dive</c> (deep_sea sub-surface).</summary>
        RequiresDiveDepth = 1 << 2,

        /// <summary>Airborne approach at or below stratosphere (1.0 R) requires <c>fly</c> or <c>levitate</c> (space sky islands).</summary>
        RequiresFlyOrLevitate = 1 << 3,

        /// <summary>Orbital approach above stratosphere (1.0 R) requires <c>levitate</c> (space station / outer facility).</summary>
        RequiresLevitateOrbit = 1 << 4,

        /// <summary>Vacuum or pressure-loss thrust momentum remains active (space).</summary>
        MomentumAndThrust = 1 << 5,

        /// <summary>Solid vegetation or structural cover continues to occlude line of sight (rainforest, temple, cave).</summary>
        PhysicalLineOfSightOcclusion = 1 << 6,

        /// <summary>Independent dungeon does not count oxygen even without immunity (deep_sea).</summary>
        NoOxygenDrainInDungeon = 1 << 7,
    }

    /// <summary>Immutable descriptor for one party member contributing a field utility.</summary>
    /// <remarks>
    /// Pre: role and vesselKind are defined enum values; vesselKind is ignored for Lead slots.
    /// Post: immutable value; <see cref="GrantsFieldUtility"/> is always true for Lead and all valid VesselAssistant vessel kinds.
    /// Side effects: none.
    /// </remarks>
    public readonly struct PartyUtilityContributor
    {
        /// <summary>Creates a party utility contributor record.</summary>
        /// <remarks>
        /// Pre: <paramref name="slotRole"/> and <paramref name="vesselKind"/> are defined enum values;
        /// <paramref name="utility"/> is a defined <see cref="FieldUtility"/>.
        /// Post: immutable contributor capturing role, vessel type, and utility.
        /// Side effects: none.
        /// </remarks>
        public PartyUtilityContributor(PartySlotRole slotRole, AssistantVesselKind vesselKind, FieldUtility utility)
        {
            Contract.Requires(Enum.IsDefined(typeof(PartySlotRole), slotRole), "slotRole must be defined");
            Contract.Requires(Enum.IsDefined(typeof(AssistantVesselKind), vesselKind), "vesselKind must be defined");
            Contract.Requires(Enum.IsDefined(typeof(FieldUtility), utility), "utility must be defined");

            SlotRole = slotRole;
            VesselKind = vesselKind;
            Utility = utility;
        }

        /// <summary>Whether the creature occupies a Lead slot or a VesselAssistant slot.</summary>
        /// <remarks>Pre: none. Post: defined <see cref="PartySlotRole"/>. Side effects: none.</remarks>
        public PartySlotRole SlotRole { get; }

        /// <summary>Capture vessel paired with the assistant (or <see cref="AssistantVesselKind.None"/> for Lead).</summary>
        /// <remarks>Pre: none. Post: defined <see cref="AssistantVesselKind"/>. Side effects: none.</remarks>
        public AssistantVesselKind VesselKind { get; }

        /// <summary>Field utility possessed by this creature.</summary>
        /// <remarks>Pre: none. Post: defined <see cref="FieldUtility"/>. Side effects: none.</remarks>
        public FieldUtility Utility { get; }

        /// <summary>Whether this contributor activates out-of-combat field utility effects (always true per field-utilities.md section 1).</summary>
        /// <remarks>Pre: none. Post: returns true for Lead and all VesselAssistant vessel kinds. Side effects: none.</remarks>
        public bool GrantsFieldUtility => true;

        /// <summary>Whether this contributor enables combat active moves (Lead or TalismanCard).</summary>
        /// <remarks>Pre: none. Post: true iff Lead or TalismanCard. Side effects: none.</remarks>
        public bool GrantsCombatMove => SlotRole == PartySlotRole.Lead || VesselKind == AssistantVesselKind.TalismanCard;

        /// <summary>Whether this contributor enables combat passive traits (Lead or GlassBead).</summary>
        /// <remarks>Pre: none. Post: true iff Lead or GlassBead. Side effects: none.</remarks>
        public bool GrantsCombatTrait => SlotRole == PartySlotRole.Lead || VesselKind == AssistantVesselKind.GlassBead;
    }

    /// <summary>Static matrix row describing exposure, exemption, surface speed, and movement limits for one advanced terrain.</summary>
    /// <remarks>
    /// Pre: created exclusively by <see cref="TerrainExposureImmunityMatrix"/>.
    /// Post: immutable deterministic row keyed by canonical terrain id.
    /// Side effects: none.
    /// </remarks>
    public readonly struct TerrainExposureMatrixEntry
    {
        /// <summary>Creates a matrix entry for one of the ten advanced terrains.</summary>
        /// <remarks>
        /// Pre: terrainId non-empty; speed multipliers &gt; 0 and &lt;= 1000; visibility &gt;= 0 (0 = uncapped).
        /// Post: immutable matrix row.
        /// Side effects: none.
        /// </remarks>
        public TerrainExposureMatrixEntry(
            string terrainId,
            Element element,
            PlanetSize minPlanetSize,
            FieldUtility requiredImmunity,
            int exposedBackgroundDamagePermillePerTick,
            int exposedBackgroundAilmentPerTick,
            int tickIntervalMs,
            int surfaceSpeedPermille,
            int unimmuneExtraSlowPermille,
            int exposedMaxVisibilityDecimeters,
            TerrainMovementLimitFlags preservedMovementLimits,
            bool suppressesDirectHitOnImmunity)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(terrainId), "terrainId is required");
            Contract.Requires(Enum.IsDefined(typeof(Element), element), "element must be defined");
            Contract.Requires(Enum.IsDefined(typeof(PlanetSize), minPlanetSize), "minPlanetSize must be defined");
            Contract.Requires(Enum.IsDefined(typeof(FieldUtility), requiredImmunity), "requiredImmunity must be defined");
            Contract.Requires(exposedBackgroundDamagePermillePerTick >= 0, "background damage permille must be >= 0");
            Contract.Requires(exposedBackgroundAilmentPerTick >= 0, "background ailment buildup must be >= 0");
            Contract.Requires(tickIntervalMs >= 1, "tickIntervalMs must be >= 1");
            Contract.Requires(surfaceSpeedPermille > 0 && surfaceSpeedPermille <= TerrainExposureImmunityMatrix.PermilleBase,
                "surfaceSpeedPermille must be in 1..1000");
            Contract.Requires(unimmuneExtraSlowPermille > 0 && unimmuneExtraSlowPermille <= TerrainExposureImmunityMatrix.PermilleBase,
                "unimmuneExtraSlowPermille must be in 1..1000");
            Contract.Requires(exposedMaxVisibilityDecimeters >= 0, "exposedMaxVisibilityDecimeters must be >= 0");

            TerrainId = terrainId;
            Element = element;
            MinPlanetSize = minPlanetSize;
            RequiredImmunity = requiredImmunity;
            ExposedBackgroundDamagePermillePerTick = exposedBackgroundDamagePermillePerTick;
            ExposedBackgroundAilmentPerTick = exposedBackgroundAilmentPerTick;
            TickIntervalMs = tickIntervalMs;
            SurfaceSpeedPermille = surfaceSpeedPermille;
            UnimmuneExtraSlowPermille = unimmuneExtraSlowPermille;
            ExposedMaxVisibilityDecimeters = exposedMaxVisibilityDecimeters;
            PreservedMovementLimits = preservedMovementLimits;
            SuppressesDirectHitOnImmunity = suppressesDirectHitOnImmunity;
        }

        /// <summary>Canonical snake_case terrain id aligned with <see cref="AdvancedTerrains"/>.</summary>
        /// <remarks>Pre: none. Post: non-empty string. Side effects: none.</remarks>
        public string TerrainId { get; }

        /// <summary>Governing element of the advanced terrain.</summary>
        /// <remarks>Pre: none. Post: defined <see cref="Element"/>. Side effects: none.</remarks>
        public Element Element { get; }

        /// <summary>Minimum planet size where this advanced terrain spawns on random planets.</summary>
        /// <remarks>Pre: none. Post: Moon, Planet, or Supergiant. Side effects: none.</remarks>
        public PlanetSize MinPlanetSize { get; }

        /// <summary>Matching <c>immune_*</c> field utility trait that waives background exposure.</summary>
        /// <remarks>Pre: none. Post: one of the ten Immune* utilities. Side effects: none.</remarks>
        public FieldUtility RequiredImmunity { get; }

        /// <summary>Background exposure HP damage per tick (permille of MaxHP) when unimmune.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int ExposedBackgroundDamagePermillePerTick { get; }

        /// <summary>Background exposure ailment buildup per tick when unimmune.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int ExposedBackgroundAilmentPerTick { get; }

        /// <summary>Fixed millisecond interval between background exposure ticks.</summary>
        /// <remarks>Pre: none. Post: &gt;= 1. Side effects: none.</remarks>
        public int TickIntervalMs { get; }

        /// <summary>Base surface movement speed multiplier in permille (always preserved even when immune).</summary>
        /// <remarks>Pre: none. Post: 1..1000. Side effects: none.</remarks>
        public int SurfaceSpeedPermille { get; }

        /// <summary>Additional background exposure speed penalty multiplier in permille (waived when immune or trial-exempt).</summary>
        /// <remarks>Pre: none. Post: 1..1000. Side effects: none.</remarks>
        public int UnimmuneExtraSlowPermille { get; }

        /// <summary>Background exposure visibility cap in decimeters (0 = uncapped; e.g. 240 = 24.0 m, 120 = 12.0 m).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int ExposedMaxVisibilityDecimeters { get; }

        /// <summary>Spatial movement and physical limits that remain enforced regardless of immunity.</summary>
        /// <remarks>Pre: none. Post: deterministic flag mask. Side effects: none.</remarks>
        public TerrainMovementLimitFlags PreservedMovementLimits { get; }

        /// <summary>Whether immunity ever suppresses direct hits (always false per terrain-challenges.md).</summary>
        /// <remarks>Pre: none. Post: always false. Side effects: none.</remarks>
        public bool SuppressesDirectHitOnImmunity { get; }
    }

    /// <summary>Result of evaluating party admission and effective environmental modifiers for a terrain.</summary>
    /// <remarks>
    /// Pre: returned by <see cref="TerrainExposureImmunityMatrix.EvaluateAdmission"/>.
    /// Post: immutable snapshot ready for downstream P3-51 hazard-cycle checks.
    /// Side effects: none.
    /// </remarks>
    public readonly struct TerrainAdmissionResult
    {
        /// <summary>Creates an admission evaluation result.</summary>
        /// <remarks>
        /// Pre: status and exemptionSource are defined enum values; effectiveSpeedPermille &gt;= 0.
        /// Post: immutable value capturing admission, exemption source, effective modifiers, and preserved limits.
        /// Side effects: none.
        /// </remarks>
        public TerrainAdmissionResult(
            string terrainId,
            TerrainAdmissionStatus status,
            TerrainExemptionSource exemptionSource,
            bool backgroundExposureWaived,
            bool directHitsStillActive,
            int effectiveSpeedPermille,
            int effectiveVisibilityDecimeters,
            TerrainMovementLimitFlags activeMovementLimits,
            int backgroundDamagePermillePerTick,
            int backgroundAilmentPerTick,
            int tickIntervalMs)
        {
            Contract.Requires(Enum.IsDefined(typeof(TerrainAdmissionStatus), status), "status must be defined");
            Contract.Requires(Enum.IsDefined(typeof(TerrainExemptionSource), exemptionSource), "exemptionSource must be defined");
            Contract.Requires(effectiveSpeedPermille >= 0, "effectiveSpeedPermille must be >= 0");
            Contract.Requires(effectiveVisibilityDecimeters >= 0, "effectiveVisibilityDecimeters must be >= 0");
            Contract.Requires(backgroundDamagePermillePerTick >= 0, "backgroundDamagePermillePerTick must be >= 0");
            Contract.Requires(backgroundAilmentPerTick >= 0, "backgroundAilmentPerTick must be >= 0");
            Contract.Requires(tickIntervalMs >= 0, "tickIntervalMs must be >= 0");

            TerrainId = terrainId ?? string.Empty;
            Status = status;
            ExemptionSource = exemptionSource;
            BackgroundExposureWaived = backgroundExposureWaived;
            DirectHitsStillActive = directHitsStillActive;
            EffectiveSpeedPermille = effectiveSpeedPermille;
            EffectiveVisibilityDecimeters = effectiveVisibilityDecimeters;
            ActiveMovementLimits = activeMovementLimits;
            BackgroundDamagePermillePerTick = backgroundDamagePermillePerTick;
            BackgroundAilmentPerTick = backgroundAilmentPerTick;
            TickIntervalMs = tickIntervalMs;
        }

        /// <summary>Resolved canonical terrain id, or empty when unknown.</summary>
        /// <remarks>Pre: none. Post: non-null string. Side effects: none.</remarks>
        public string TerrainId { get; }

        /// <summary>Final admission status.</summary>
        /// <remarks>Pre: none. Post: defined <see cref="TerrainAdmissionStatus"/>. Side effects: none.</remarks>
        public TerrainAdmissionStatus Status { get; }

        /// <summary>True when the party is permitted to enter (<see cref="TerrainAdmissionStatus.AdmittedImmune"/> or <see cref="TerrainAdmissionStatus.AdmittedWithSoftHazard"/>).</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool IsAdmitted =>
            Status == TerrainAdmissionStatus.AdmittedImmune ||
            Status == TerrainAdmissionStatus.AdmittedWithSoftHazard;

        /// <summary>Which source provided immunity or trial-master exemption.</summary>
        /// <remarks>Pre: none. Post: defined <see cref="TerrainExemptionSource"/>. Side effects: none.</remarks>
        public TerrainExemptionSource ExemptionSource { get; }

        /// <summary>True when background exposure damage, ailments, extra slows, and visibility caps are waived.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool BackgroundExposureWaived { get; }

        /// <summary>True when direct hits, ground destruction, flows, and mechanical impacts remain active (always true for known terrains).</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool DirectHitsStillActive { get; }

        /// <summary>Deterministic speed multiplier in permille after combining base surface speed with any unwaived background slowdown.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int EffectiveSpeedPermille { get; }

        /// <summary>Effective background visibility cap in decimeters (0 = uncapped).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int EffectiveVisibilityDecimeters { get; }

        /// <summary>Movement limits that remain enforced regardless of immunity.</summary>
        /// <remarks>Pre: none. Post: deterministic flag mask. Side effects: none.</remarks>
        public TerrainMovementLimitFlags ActiveMovementLimits { get; }

        /// <summary>Effective background exposure HP damage per tick in permille of MaxHP (0 when waived or denied).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int BackgroundDamagePermillePerTick { get; }

        /// <summary>Effective background exposure ailment buildup per tick (0 when waived or denied).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int BackgroundAilmentPerTick { get; }

        /// <summary>Background exposure tick interval in milliseconds (0 when waived or denied).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int TickIntervalMs { get; }
    }

    /// <summary>Deterministic key identifying one logical hazard occurrence on one target actor.</summary>
    /// <remarks>
    /// Pre: eventId and targetId identify the logical event and receiving actor.
    /// Post: immutable value usable as a dictionary/hashset key for cross-channel deduplication.
    /// Side effects: none.
    /// </remarks>
    public readonly struct HazardEventKey : IEquatable<HazardEventKey>
    {
        /// <summary>Creates a hazard event deduplication key.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: <see cref="EventId"/> and <see cref="TargetId"/> equal the supplied values.
        /// Side effects: none.
        /// </remarks>
        public HazardEventKey(long eventId, int targetId)
        {
            EventId = eventId;
            TargetId = targetId;
        }

        /// <summary>Authoritative logical event id shared across background and direct-hit evaluation checks.</summary>
        /// <remarks>Pre: none. Post: long value. Side effects: none.</remarks>
        public long EventId { get; }

        /// <summary>Unique identifier of the target actor (player, ally creature, enemy, or BOSS).</summary>
        /// <remarks>Pre: none. Post: int value. Side effects: none.</remarks>
        public int TargetId { get; }

        /// <summary>Checks structural equality against another <see cref="HazardEventKey"/>.</summary>
        /// <remarks>Pre: none. Post: true iff both EventId and TargetId match. Side effects: none.</remarks>
        public bool Equals(HazardEventKey other) => EventId == other.EventId && TargetId == other.TargetId;

        /// <summary>Checks structural equality against an arbitrary object.</summary>
        /// <remarks>Pre: none. Post: true iff obj is a matching HazardEventKey. Side effects: none.</remarks>
        public override bool Equals(object obj) => obj is HazardEventKey other && Equals(other);

        /// <summary>Returns a deterministic hash code for this event key.</summary>
        /// <remarks>Pre: none. Post: identical for equal keys. Side effects: none.</remarks>
        public override int GetHashCode()
        {
            unchecked
            {
                return (EventId.GetHashCode() * 397) ^ TargetId;
            }
        }
    }

    /// <summary>Input descriptor for resolving a single hazard event against admission, resistance, invincibility, and deduplication rules.</summary>
    /// <remarks>
    /// Pre: raw values must be non-negative; resistancePermille is clamped to -1000..1000 during calculation.
    /// Post: immutable input value.
    /// Side effects: none.
    /// </remarks>
    public readonly struct HazardDamageRequest
    {
        /// <summary>Creates a hazard damage resolution request.</summary>
        /// <remarks>
        /// Pre: <paramref name="channel"/> defined; <paramref name="rawDamagePermille"/> &gt;= 0; <paramref name="rawAilmentBuildup"/> &gt;= 0.
        /// Post: immutable request value.
        /// Side effects: none.
        /// </remarks>
        public HazardDamageRequest(
            long eventId,
            int targetId,
            HazardEventChannel channel,
            int rawDamagePermille,
            int rawAilmentBuildup,
            int elementResistancePermille,
            bool isTargetInvincible)
        {
            Contract.Requires(Enum.IsDefined(typeof(HazardEventChannel), channel), "channel must be defined");
            Contract.Requires(rawDamagePermille >= 0, "rawDamagePermille must be >= 0");
            Contract.Requires(rawAilmentBuildup >= 0, "rawAilmentBuildup must be >= 0");

            EventId = eventId;
            TargetId = targetId;
            Channel = channel;
            RawDamagePermille = rawDamagePermille;
            RawAilmentBuildup = rawAilmentBuildup;
            ElementResistancePermille = elementResistancePermille;
            IsTargetInvincible = isTargetInvincible;
        }

        /// <summary>Logical event id used to prevent settling the same event on both background and direct-hit channels.</summary>
        /// <remarks>Pre: none. Post: long value. Side effects: none.</remarks>
        public long EventId { get; }

        /// <summary>Target actor id.</summary>
        /// <remarks>Pre: none. Post: int value. Side effects: none.</remarks>
        public int TargetId { get; }

        /// <summary>Hazard event channel.</summary>
        /// <remarks>Pre: none. Post: defined <see cref="HazardEventChannel"/>. Side effects: none.</remarks>
        public HazardEventChannel Channel { get; }

        /// <summary>Raw damage before elemental resistance (permille of MaxHP).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int RawDamagePermille { get; }

        /// <summary>Raw ailment buildup before exemption/invincibility checks.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int RawAilmentBuildup { get; }

        /// <summary>Target elemental resistance in permille (0 = neutral, 1000 = full immunity, negative = weakness).</summary>
        /// <remarks>Pre: none. Post: int value clamped to -1000..1000 when evaluated. Side effects: none.</remarks>
        public int ElementResistancePermille { get; }

        /// <summary>Whether the target currently has combat invincibility frames.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool IsTargetInvincible { get; }

        /// <summary>Constructs the deduplication key for this request.</summary>
        /// <remarks>Pre: none. Post: key matching EventId and TargetId. Side effects: none.</remarks>
        public HazardEventKey Key => new HazardEventKey(EventId, TargetId);
    }

    /// <summary>Resolved output for a single hazard damage or ailment event.</summary>
    /// <remarks>
    /// Pre: returned by <see cref="TerrainExposureImmunityMatrix.ResolveEvent"/> or <see cref="HazardEventLedger.Resolve"/>.
    /// Post: immutable value with exact deterministic integer outputs.
    /// Side effects: none.
    /// </remarks>
    public readonly struct HazardDamageResolution
    {
        /// <summary>Creates a hazard damage resolution result.</summary>
        /// <remarks>
        /// Pre: outcome and channel defined; appliedDamagePermille &gt;= 0; appliedAilmentBuildup &gt;= 0.
        /// Post: immutable resolution value.
        /// Side effects: none.
        /// </remarks>
        public HazardDamageResolution(
            HazardEventKey key,
            HazardEventChannel channel,
            HazardResolutionOutcome outcome,
            int appliedDamagePermille,
            int appliedAilmentBuildup)
        {
            Contract.Requires(Enum.IsDefined(typeof(HazardEventChannel), channel), "channel must be defined");
            Contract.Requires(Enum.IsDefined(typeof(HazardResolutionOutcome), outcome), "outcome must be defined");
            Contract.Requires(appliedDamagePermille >= 0, "appliedDamagePermille must be >= 0");
            Contract.Requires(appliedAilmentBuildup >= 0, "appliedAilmentBuildup must be >= 0");

            Key = key;
            Channel = channel;
            Outcome = outcome;
            AppliedDamagePermille = appliedDamagePermille;
            AppliedAilmentBuildup = appliedAilmentBuildup;
        }

        /// <summary>Event deduplication key evaluated.</summary>
        /// <remarks>Pre: none. Post: matches request key. Side effects: none.</remarks>
        public HazardEventKey Key { get; }

        /// <summary>Channel requested.</summary>
        /// <remarks>Pre: none. Post: defined <see cref="HazardEventChannel"/>. Side effects: none.</remarks>
        public HazardEventChannel Channel { get; }

        /// <summary>Outcome of evaluating the event.</summary>
        /// <remarks>Pre: none. Post: defined <see cref="HazardResolutionOutcome"/>. Side effects: none.</remarks>
        public HazardResolutionOutcome Outcome { get; }

        /// <summary>Final HP damage in permille of MaxHP after resistance, exemption, invincibility, and dedup.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int AppliedDamagePermille { get; }

        /// <summary>Final ailment buildup applied after exemption, invincibility, and dedup.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int AppliedAilmentBuildup { get; }
    }

    /// <summary>
    /// Stateful per-encounter deduplication ledger preventing a single hazard event from settling on both
    /// background exposure and direct-hit channels for the same target actor (P3-50).
    /// </summary>
    /// <remarks>
    /// Pre: instantiate once per dungeon room, encounter, or simulation window.
    /// Post: tracks settled <see cref="HazardEventKey"/> entries deterministically.
    /// Side effects: mutates internal settled-event set on non-duplicate resolution.
    /// </remarks>
    public sealed class HazardEventLedger
    {
        private readonly Dictionary<HazardEventKey, HazardEventChannel> _settledChannels =
            new Dictionary<HazardEventKey, HazardEventChannel>();
        private readonly Dictionary<HazardEventKey, HazardResolutionOutcome> _settledOutcomes =
            new Dictionary<HazardEventKey, HazardResolutionOutcome>();

        /// <summary>Number of unique event/target keys already settled in this ledger.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int SettledCount => _settledChannels.Count;

        /// <summary>
        /// Evaluates a hazard event against admission immunity, resistance, invincibility, and cross-channel deduplication.
        /// Once a key is settled (applied, waived, or negated by invincibility), subsequent evaluations for the same
        /// (EventId, TargetId) on any channel are suppressed as duplicates.
        /// </summary>
        /// <remarks>
        /// Pre: none.
        /// Post: first call for a key resolves normally and records it; repeated calls return <see cref="HazardResolutionOutcome.SuppressedDuplicate"/> with 0 damage and 0 ailment.
        /// Side effects: records <c>request.Key</c> in the internal dictionary when not already present.
        /// </remarks>
        public HazardDamageResolution Resolve(in TerrainAdmissionResult admission, in HazardDamageRequest request)
        {
            HazardEventKey key = request.Key;
            if (_settledChannels.TryGetValue(key, out HazardEventChannel prevChannel))
            {
                if (prevChannel == HazardEventChannel.BackgroundExposure &&
                    request.Channel != HazardEventChannel.BackgroundExposure &&
                    _settledOutcomes.TryGetValue(key, out HazardResolutionOutcome prevOutcome) &&
                    prevOutcome == HazardResolutionOutcome.WaivedByExemption)
                {
                    HazardDamageResolution upgraded = TerrainExposureImmunityMatrix.ResolveEvent(admission, request);
                    _settledChannels[key] = request.Channel;
                    _settledOutcomes[key] = upgraded.Outcome;
                    return upgraded;
                }

                return new HazardDamageResolution(
                    key,
                    request.Channel,
                    HazardResolutionOutcome.SuppressedDuplicate,
                    0,
                    0);
            }

            HazardDamageResolution resolution = TerrainExposureImmunityMatrix.ResolveEvent(admission, request);
            _settledChannels[key] = request.Channel;
            _settledOutcomes[key] = resolution.Outcome;
            return resolution;
        }

        /// <summary>Returns true if <paramref name="key"/> has already been settled, and outputs the channel that settled it.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns true iff <paramref name="key"/> was previously processed.
        /// Side effects: none.
        /// </remarks>
        public bool TryGetSettledChannel(HazardEventKey key, out HazardEventChannel settledChannel)
        {
            return _settledChannels.TryGetValue(key, out settledChannel);
        }

        /// <summary>Clears all settled event keys (for example, on encounter reset or zone exit).</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: <see cref="SettledCount"/> == 0.
        /// Side effects: clears internal dictionary.
        /// </remarks>
        public void Clear()
        {
            _settledChannels.Clear();
            _settledOutcomes.Clear();
        }
    }

    /// <summary>
    /// Pure C# rules for P3-50: 10-terrain exposure, immunity, trial-master exemption matrix,
    /// and deterministic separation between background exposure and direct-hit damage.
    /// REQ: _game_specs/design/terrain-challenges.md, field-utilities.md, planet-world.md.
    /// </summary>
    /// <remarks>Pre: none. Post: static immutable tables and deterministic integer/permille math. Side effects: none.</remarks>
    public static class TerrainExposureImmunityMatrix
    {
        /// <summary>Permille denominator (1000 = 100.0%).</summary>
        /// <remarks>Pre: none. Post: constant == 1000. Side effects: none.</remarks>
        public const int PermilleBase = 1000;

        /// <summary>Minimum clamped elemental resistance in permille (-1000 = 200% weakness damage).</summary>
        /// <remarks>Pre: none. Post: constant == -1000. Side effects: none.</remarks>
        public const int MinResistancePermille = -1000;

        /// <summary>Maximum clamped elemental resistance in permille (1000 = 0% damage / full resistance).</summary>
        /// <remarks>Pre: none. Post: constant == 1000. Side effects: none.</remarks>
        public const int MaxResistancePermille = 1000;

        private static readonly TerrainExposureMatrixEntry[] Matrix =
        {
            new TerrainExposureMatrixEntry(
                "laboratory", Element.Metal, PlanetSize.Moon, FieldUtility.ImmuneLaboratory,
                15, 30, 3000, 1000, 1000, 0,
                TerrainMovementLimitFlags.None, false),
            new TerrainExposureMatrixEntry(
                "rainforest", Element.Wood, PlanetSize.Moon, FieldUtility.ImmuneRainforest,
                0, 35, 3000, 1000, 1000, 240,
                TerrainMovementLimitFlags.PhysicalLineOfSightOcclusion, false),
            new TerrainExposureMatrixEntry(
                "deep_sea", Element.Water, PlanetSize.Moon, FieldUtility.ImmuneDeepSea,
                20, 35, 3000, 1000, 1000, 0,
                TerrainMovementLimitFlags.RequiresSwimOrDive |
                TerrainMovementLimitFlags.RequiresDiveDepth |
                TerrainMovementLimitFlags.NoOxygenDrainInDungeon, false),
            new TerrainExposureMatrixEntry(
                "volcano", Element.Fire, PlanetSize.Moon, FieldUtility.ImmuneVolcano,
                20, 35, 3000, 1000, 1000, 0,
                TerrainMovementLimitFlags.None, false),
            new TerrainExposureMatrixEntry(
                "cave", Element.Earth, PlanetSize.Moon, FieldUtility.ImmuneCave,
                0, 35, 3000, 1000, 500, 0,
                TerrainMovementLimitFlags.PhysicalLineOfSightOcclusion, false),
            new TerrainExposureMatrixEntry(
                "ice_cap", Element.Ice, PlanetSize.Planet, FieldUtility.ImmuneIceCap,
                15, 35, 3000, 1000, 1000, 0,
                TerrainMovementLimitFlags.SlipperyInertia, false),
            new TerrainExposureMatrixEntry(
                "tower", Element.Thunder, PlanetSize.Planet, FieldUtility.ImmuneTower,
                15, 35, 3000, 1000, 1000, 0,
                TerrainMovementLimitFlags.None, false),
            new TerrainExposureMatrixEntry(
                "space", Element.Wind, PlanetSize.Planet, FieldUtility.ImmuneSpace,
                15, 35, 3000, 1000, 1000, 0,
                TerrainMovementLimitFlags.RequiresFlyOrLevitate |
                TerrainMovementLimitFlags.RequiresLevitateOrbit |
                TerrainMovementLimitFlags.MomentumAndThrust, false),
            new TerrainExposureMatrixEntry(
                "labyrinth", Element.Shadow, PlanetSize.Supergiant, FieldUtility.ImmuneLabyrinth,
                0, 35, 3000, 1000, 1000, 120,
                TerrainMovementLimitFlags.PhysicalLineOfSightOcclusion, false),
            new TerrainExposureMatrixEntry(
                "temple", Element.Light, PlanetSize.Supergiant, FieldUtility.ImmuneTemple,
                15, 35, 3000, 1000, 1000, 0,
                TerrainMovementLimitFlags.PhysicalLineOfSightOcclusion, false),
        };

        private static readonly Dictionary<string, TerrainExposureMatrixEntry> EntryByCanonicalId = BuildEntryByCanonicalId();

        private static Dictionary<string, TerrainExposureMatrixEntry> BuildEntryByCanonicalId()
        {
            var dict = new Dictionary<string, TerrainExposureMatrixEntry>(Matrix.Length, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < Matrix.Length; i++)
            {
                dict[Matrix[i].TerrainId] = Matrix[i];
            }

            return dict;
        }

        /// <summary>All ten advanced terrain exposure/immunity matrix entries in canonical <see cref="AdvancedTerrains.All"/> order.</summary>
        /// <remarks>Pre: none. Post: Count == 10; every canonical id is unique. Side effects: none.</remarks>
        public static IReadOnlyList<TerrainExposureMatrixEntry> All => Matrix;

        /// <summary>Looks up a matrix entry by canonical terrain id or alias (case-insensitive).</summary>
        /// <remarks>
        /// Pre: <paramref name="terrainIdOrAlias"/> may be null or empty.
        /// Post: returns true and populates <paramref name="entry"/> iff it matches one of the ten advanced terrains.
        /// Side effects: none.
        /// </remarks>
        public static bool TryGetEntry(string terrainIdOrAlias, out TerrainExposureMatrixEntry entry)
        {
            entry = default;
            if (string.IsNullOrEmpty(terrainIdOrAlias))
            {
                return false;
            }

            if (EntryByCanonicalId.TryGetValue(terrainIdOrAlias, out entry))
            {
                return true;
            }

            if (!AdvancedTerrains.TryGet(terrainIdOrAlias.ToLowerInvariant(), out AdvancedTerrainSpec terrain))
            {
                return false;
            }

            return EntryByCanonicalId.TryGetValue(terrain.Id, out entry);
        }

        /// <summary>Returns the matrix entry associated with <paramref name="element"/>.</summary>
        /// <remarks>
        /// Pre: <paramref name="element"/> is a defined <see cref="Element"/>.
        /// Post: returned entry has <c>Element == element</c>.
        /// Side effects: none.
        /// </remarks>
        public static TerrainExposureMatrixEntry ForElement(Element element)
        {
            Contract.Requires(Enum.IsDefined(typeof(Element), element), "element must be defined");
            for (int i = 0; i < Matrix.Length; i++)
            {
                if (Matrix[i].Element == element)
                {
                    return Matrix[i];
                }
            }

            throw new ContractException("no exposure matrix entry for element " + element);
        }

        /// <summary>
        /// Evaluates admission, exemption source, effective background modifiers, and preserved surface/movement limits
        /// for a party entering an advanced terrain.
        /// </summary>
        /// <remarks>
        /// Pre: <paramref name="contributors"/> != null; <paramref name="planetContext"/> defined.
        /// Post:
        /// - Lead immunity takes priority over VesselAssistant immunity, which takes priority over TrialMaster exemption.
        /// - Any VesselAssistant vessel kind (TalismanCard, GlassBead, MagicCube) grants out-of-combat terrain immunity.
        /// - TrialMaster exemption applies ONLY when <paramref name="isTrialActive"/> is true and <paramref name="isTrialCompleted"/> is false.
        /// - RandomPlanet without exemption returns <see cref="TerrainAdmissionStatus.DeniedMissingImmunity"/>.
        /// - HomePlanet without exemption returns <see cref="TerrainAdmissionStatus.AdmittedWithSoftHazard"/>.
        /// - Preserved movement limits and direct-hit activity are never waived by immunity.
        /// Side effects: none.
        /// </remarks>
        public static TerrainAdmissionResult EvaluateAdmission(
            string terrainIdOrAlias,
            TerrainPlanetContext planetContext,
            IReadOnlyList<PartyUtilityContributor> contributors,
            bool isTrialActive,
            bool isTrialCompleted)
        {
            Contract.Requires(Enum.IsDefined(typeof(TerrainPlanetContext), planetContext), "planetContext must be defined");
            Contract.Requires(contributors != null, "contributors must not be null");

            if (!TryGetEntry(terrainIdOrAlias, out TerrainExposureMatrixEntry entry))
            {
                return new TerrainAdmissionResult(
                    string.Empty,
                    TerrainAdmissionStatus.UnknownTerrain,
                    TerrainExemptionSource.None,
                    false,
                    false,
                    PermilleBase,
                    0,
                    TerrainMovementLimitFlags.None,
                    0,
                    0,
                    0);
            }

            TerrainExemptionSource exemption = ResolveExemptionSource(
                entry.RequiredImmunity,
                contributors,
                isTrialActive,
                isTrialCompleted);

            if (exemption != TerrainExemptionSource.None)
            {
                return new TerrainAdmissionResult(
                    entry.TerrainId,
                    TerrainAdmissionStatus.AdmittedImmune,
                    exemption,
                    true,
                    true,
                    entry.SurfaceSpeedPermille,
                    0,
                    entry.PreservedMovementLimits,
                    0,
                    0,
                    0);
            }

            int exposedSpeed = CombinePermille(entry.SurfaceSpeedPermille, entry.UnimmuneExtraSlowPermille);
            if (planetContext == TerrainPlanetContext.HomePlanet)
            {
                return new TerrainAdmissionResult(
                    entry.TerrainId,
                    TerrainAdmissionStatus.AdmittedWithSoftHazard,
                    TerrainExemptionSource.None,
                    false,
                    true,
                    exposedSpeed,
                    entry.ExposedMaxVisibilityDecimeters,
                    entry.PreservedMovementLimits,
                    entry.ExposedBackgroundDamagePermillePerTick,
                    entry.ExposedBackgroundAilmentPerTick,
                    entry.TickIntervalMs);
            }

            return new TerrainAdmissionResult(
                entry.TerrainId,
                TerrainAdmissionStatus.DeniedMissingImmunity,
                TerrainExemptionSource.None,
                false,
                true,
                exposedSpeed,
                entry.ExposedMaxVisibilityDecimeters,
                entry.PreservedMovementLimits,
                entry.ExposedBackgroundDamagePermillePerTick,
                entry.ExposedBackgroundAilmentPerTick,
                entry.TickIntervalMs);
        }

        /// <summary>
        /// Computes the effective speed multiplier in permille by combining a base surface modifier
        /// with an optional unimmune background slowdown.
        /// </summary>
        /// <remarks>
        /// Pre: <paramref name="baseSurfaceSpeedPermille"/> &gt; 0.
        /// Post: when <paramref name="backgroundExposureWaived"/> is true, returns <paramref name="baseSurfaceSpeedPermille"/> unchanged;
        /// otherwise returns <c>(baseSurfaceSpeedPermille * extraBackgroundSlowPermille) / 1000</c>.
        /// Side effects: none.
        /// </remarks>
        public static int ComputeEffectiveSpeedPermille(
            int baseSurfaceSpeedPermille,
            int extraBackgroundSlowPermille,
            bool backgroundExposureWaived)
        {
            Contract.Requires(baseSurfaceSpeedPermille > 0, "baseSurfaceSpeedPermille must be > 0");
            Contract.Requires(extraBackgroundSlowPermille > 0, "extraBackgroundSlowPermille must be > 0");

            if (backgroundExposureWaived)
            {
                return baseSurfaceSpeedPermille;
            }

            return CombinePermille(baseSurfaceSpeedPermille, extraBackgroundSlowPermille);
        }

        /// <summary>
        /// Evaluates a single hazard damage/ailment event without maintaining a ledger.
        /// Background exposure is waived when <c>admission.BackgroundExposureWaived</c> is true;
        /// direct-hit and physical channels remain subject to elemental resistance and combat invincibility.
        /// </summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns deterministic integer damage and ailment values; never zeroes direct hits solely because of terrain immunity.
        /// Side effects: none.
        /// </remarks>
        public static HazardDamageResolution ResolveEvent(in TerrainAdmissionResult admission, in HazardDamageRequest request)
        {
            if (request.Channel == HazardEventChannel.BackgroundExposure)
            {
                if (admission.BackgroundExposureWaived)
                {
                    return new HazardDamageResolution(
                        request.Key,
                        request.Channel,
                        HazardResolutionOutcome.WaivedByExemption,
                        0,
                        0);
                }

                int bgDamage = ApplyElementResistancePermille(request.RawDamagePermille, request.ElementResistancePermille);
                return new HazardDamageResolution(
                    request.Key,
                    request.Channel,
                    HazardResolutionOutcome.Applied,
                    bgDamage,
                    request.RawAilmentBuildup);
            }

            if (request.IsTargetInvincible)
            {
                return new HazardDamageResolution(
                    request.Key,
                    request.Channel,
                    HazardResolutionOutcome.NegatedByInvincibility,
                    0,
                    0);
            }

            int directDamage = ApplyElementResistancePermille(request.RawDamagePermille, request.ElementResistancePermille);
            return new HazardDamageResolution(
                request.Key,
                request.Channel,
                HazardResolutionOutcome.Applied,
                directDamage,
                request.RawAilmentBuildup);
        }

        /// <summary>
        /// Applies clamped elemental resistance in permille using deterministic 64-bit integer arithmetic.
        /// </summary>
        /// <remarks>
        /// Pre: <paramref name="rawDamagePermille"/> &gt;= 0.
        /// Post: returns <c>(rawDamagePermille * (1000 - clamp(resistancePermille, -1000, 1000))) / 1000</c>.
        /// Side effects: none.
        /// </remarks>
        public static int ApplyElementResistancePermille(int rawDamagePermille, int resistancePermille)
        {
            Contract.Requires(rawDamagePermille >= 0, "rawDamagePermille must be >= 0");
            int clamped = resistancePermille;
            if (clamped < MinResistancePermille)
            {
                clamped = MinResistancePermille;
            }
            else if (clamped > MaxResistancePermille)
            {
                clamped = MaxResistancePermille;
            }

            long multiplier = PermilleBase - clamped;
            long scaled = (long)rawDamagePermille * multiplier;
            return (int)(scaled / PermilleBase);
        }

        /// <summary>
        /// Multiplies two permille factors using deterministic 64-bit integer arithmetic.
        /// </summary>
        /// <remarks>
        /// Pre: both arguments &gt;= 0.
        /// Post: returns <c>(aPermille * bPermille) / 1000</c>.
        /// Side effects: none.
        /// </remarks>
        public static int CombinePermille(int aPermille, int bPermille)
        {
            Contract.Requires(aPermille >= 0 && bPermille >= 0, "permille factors must be >= 0");
            return (int)(((long)aPermille * bPermille) / PermilleBase);
        }

        private static TerrainExemptionSource ResolveExemptionSource(
            FieldUtility requiredImmunity,
            IReadOnlyList<PartyUtilityContributor> contributors,
            bool isTrialActive,
            bool isTrialCompleted)
        {
            bool foundAssistantImmunity = false;
            for (int i = 0; i < contributors.Count; i++)
            {
                PartyUtilityContributor c = contributors[i];
                if (!c.GrantsFieldUtility || c.Utility != requiredImmunity)
                {
                    continue;
                }

                if (c.SlotRole == PartySlotRole.Lead)
                {
                    return TerrainExemptionSource.LeadImmunity;
                }

                if (c.SlotRole == PartySlotRole.VesselAssistant)
                {
                    foundAssistantImmunity = true;
                }
            }

            if (foundAssistantImmunity)
            {
                return TerrainExemptionSource.VesselAssistantImmunity;
            }

            if (isTrialActive && !isTrialCompleted)
            {
                return TerrainExemptionSource.TrialMasterExemption;
            }

            return TerrainExemptionSource.None;
        }
    }
}
