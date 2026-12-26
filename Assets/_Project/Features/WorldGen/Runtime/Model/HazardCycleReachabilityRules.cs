using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;

namespace Cosmimera.WorldGen
{
    /// <summary>Phase of a deterministic terrain hazard cycle driven by authoritative simulation time (ms).</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum HazardCyclePhase
    {
        /// <summary>Hazard is dormant between cycles; no active damage or mandatory warning.</summary>
        Idle = 0,

        /// <summary>Hazard is telegraphing location, direction, and timing before activation.</summary>
        Telegraph = 1,

        /// <summary>Hazard is actively applying hits, flows, or mechanical impacts.</summary>
        Trigger = 2,

        /// <summary>Hazard is cooling down or resetting back to a safe traversable state.</summary>
        Recover = 3,

        /// <summary>Hazard was deferred because overlapping with active hazards/BOSS moves left no solvable safe zone.</summary>
        Deferred = 4,
    }

    /// <summary>Unified actor role classification for shared terrain hazard targeting (terrain-challenges.md section 4).</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum HazardActorRole
    {
        /// <summary>Player avatar.</summary>
        Player = 0,

        /// <summary>Allied party or summoned creature.</summary>
        AllyCreature = 1,

        /// <summary>Standard wild or elite enemy creature.</summary>
        Enemy = 2,

        /// <summary>Arena or field BOSS creature (subject to one-shot and brief control protection).</summary>
        Boss = 3,
    }

    /// <summary>Protected actor transition state preventing unwarned doorway, spawn, or interaction hits.</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum ActorInteractionState
    {
        /// <summary>No transition grace active.</summary>
        None = 0,

        /// <summary>Actor just spawned into a room or arena.</summary>
        Spawning = 1,

        /// <summary>Actor is interacting with a terminal, switch, trial master, or pickup.</summary>
        Interacting = 2,

        /// <summary>Actor just transitioned through a room door or gate.</summary>
        DoorTransition = 3,
    }

    /// <summary>Reason why a candidate hazard activation was deferred for reachability protection.</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum HazardDeferReason
    {
        /// <summary>No deferral required; a solvable safe window/path remains.</summary>
        None = 0,

        /// <summary>Combining active hazards/BOSS moves with the candidate leaves zero safe zones.</summary>
        NoSafeZoneRemaining = 1,

        /// <summary>Safe zones exist, but none are reachable from the current safe zone.</summary>
        NoEscapePathFromCurrentZone = 2,

        /// <summary>The candidate exceeds the maximum allowed simultaneous overlapping hazards.</summary>
        MaxSimultaneousOverlapsExceeded = 3,

        /// <summary>A permanent destruction change would sever the sole remaining route.</summary>
        PermanentDestructionBlockedOnlyPath = 4,
    }

    /// <summary>Origin of an active attack window used during combined hazard/BOSS reachability checks.</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum HazardWindowSource
    {
        /// <summary>Environmental terrain hazard cycle (eligible to be deferred and re-telegraphed).</summary>
        TerrainHazard = 0,

        /// <summary>BOSS move or attack pattern (combined with terrain hazards during reachability validation).</summary>
        BossAttack = 1,
    }

    /// <summary>Outcome of resolving a hazard hit against unified actor targeting, grace, and BOSS protection rules.</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum HazardTargetOutcome
    {
        /// <summary>Hazard hit applied normally.</summary>
        Applied = 0,

        /// <summary>Hazard hit waived by terrain immunity or active trial-master exemption (background exposure only).</summary>
        WaivedByExemption = 1,

        /// <summary>Hazard hit negated by active combat invincibility frames.</summary>
        NegatedByInvincibility = 2,

        /// <summary>Duplicate event suppressed across channels by <see cref="HazardEventLedger"/>.</summary>
        SuppressedDuplicate = 3,

        /// <summary>Blocked by door-transition grace protection (prevents doorway instant hits).</summary>
        BlockedByDoorGrace = 4,

        /// <summary>Blocked by spawn grace protection (prevents spawn-kill hits).</summary>
        BlockedBySpawnGrace = 5,

        /// <summary>Blocked by interaction grace protection (prevents unwarned hits during interaction).</summary>
        BlockedByInteractionGrace = 6,

        /// <summary>Applied, with damage reduced by BOSS single-hazard/combo anti-one-shot protection.</summary>
        AppliedWithBossProtection = 7,

        /// <summary>Applied, with damage reduced by player hazard-combo anti-one-shot protection.</summary>
        AppliedWithComboProtection = 8,
    }

    /// <summary>
    /// Minimal self-contained deterministic PCG32 pseudo-random number generator (zero UnityEngine dependency).
    /// Produces reproducible uint32 sequences from an explicit 64-bit seed and stream selector.
    /// </summary>
    /// <remarks>
    /// Pre: instantiate with an explicit deterministic seed and stream.
    /// Post: identical seed/stream pairs yield identical integer sequences across platforms.
    /// Side effects: advances internal 64-bit generator state on each draw.
    /// </remarks>
    public struct HazardPcg32
    {
        private const ulong Multiplier = 6364136223846793005UL;
        private ulong _state;
        private readonly ulong _inc;

        /// <summary>Initializes a new PCG32 stream from a 64-bit seed and sequence id.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: internal state is seeded deterministically with odd increment <c>(stream &lt;&lt; 1) | 1</c>.
        /// Side effects: initializes struct state.
        /// </remarks>
        public HazardPcg32(ulong seed, ulong stream)
        {
            _state = 0UL;
            _inc = (stream << 1) | 1UL;
            NextUInt();
            _state += seed;
            NextUInt();
        }

        /// <summary>Draws the next deterministic 32-bit unsigned integer.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns uniformly distributed uint value.
        /// Side effects: advances <c>_state</c>.
        /// </remarks>
        public uint NextUInt()
        {
            ulong oldState = _state;
            _state = unchecked((oldState * Multiplier) + _inc);
            uint xorshifted = (uint)(((oldState >> 18) ^ oldState) >> 27);
            int rot = (int)(oldState >> 59);
            return (xorshifted >> rot) | (xorshifted << ((-rot) & 31));
        }

        /// <summary>Draws a deterministic integer in <c>[minInclusive, maxInclusive]</c>.</summary>
        /// <remarks>
        /// Pre: <paramref name="maxInclusive"/> &gt;= <paramref name="minInclusive"/>.
        /// Post: return value is strictly within <c>[minInclusive, maxInclusive]</c>.
        /// Side effects: advances <c>_state</c>.
        /// </remarks>
        public int NextIntInclusive(int minInclusive, int maxInclusive)
        {
            Contract.Requires(maxInclusive >= minInclusive, "maxInclusive must be >= minInclusive");
            if (minInclusive == maxInclusive)
            {
                return minInclusive;
            }

            ulong span = (ulong)((long)maxInclusive - minInclusive) + 1UL;
            ulong value = NextUInt() % span;
            return (int)(minInclusive + (long)value);
        }
    }

    /// <summary>Immutable specification for one deterministic terrain hazard timeline cycle.</summary>
    /// <remarks>
    /// Pre: all durations &gt;= 0; TelegraphDurationMs + TriggerDurationMs + RecoverDurationMs &gt; 0.
    /// Post: immutable specification usable for stateless evaluation or stateful scheduling.
    /// Side effects: none.
    /// </remarks>
    public readonly struct HazardCycleSpec
    {
        /// <summary>Creates a deterministic hazard cycle specification.</summary>
        /// <remarks>
        /// Pre: ids non-empty; channel defined; durations &gt;= 0; total active cycle duration &gt;= 1 ms; jitterMaxMs &gt;= 0.
        /// Post: immutable spec with integer millisecond timings.
        /// Side effects: none.
        /// </remarks>
        public HazardCycleSpec(
            string hazardId,
            string terrainId,
            string roomId,
            HazardEventChannel channel,
            int initialOffsetMs,
            int idleDurationMs,
            int telegraphDurationMs,
            int triggerDurationMs,
            int recoverDurationMs,
            int jitterMaxMs,
            int rawDamagePermille,
            int rawAilmentBuildup,
            ulong coveredZoneMask,
            bool requiresDirectionalVisualCue)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(hazardId), "hazardId is required");
            Contract.Requires(!string.IsNullOrWhiteSpace(terrainId), "terrainId is required");
            Contract.Requires(!string.IsNullOrWhiteSpace(roomId), "roomId is required");
            Contract.Requires(Enum.IsDefined(typeof(HazardEventChannel), channel), "channel must be defined");
            Contract.Requires(initialOffsetMs >= 0, "initialOffsetMs must be >= 0");
            Contract.Requires(idleDurationMs >= 0, "idleDurationMs must be >= 0");
            Contract.Requires(telegraphDurationMs >= 0, "telegraphDurationMs must be >= 0");
            Contract.Requires(triggerDurationMs >= 0, "triggerDurationMs must be >= 0");
            Contract.Requires(recoverDurationMs >= 0, "recoverDurationMs must be >= 0");
            Contract.Requires((long)idleDurationMs + telegraphDurationMs + triggerDurationMs + recoverDurationMs >= 1L,
                "total cycle duration must be >= 1 ms");
            Contract.Requires(jitterMaxMs >= 0, "jitterMaxMs must be >= 0");
            Contract.Requires(rawDamagePermille >= 0, "rawDamagePermille must be >= 0");
            Contract.Requires(rawAilmentBuildup >= 0, "rawAilmentBuildup must be >= 0");

            HazardId = hazardId;
            TerrainId = terrainId;
            RoomId = roomId;
            Channel = channel;
            InitialOffsetMs = initialOffsetMs;
            IdleDurationMs = idleDurationMs;
            TelegraphDurationMs = telegraphDurationMs;
            TriggerDurationMs = triggerDurationMs;
            RecoverDurationMs = recoverDurationMs;
            JitterMaxMs = jitterMaxMs;
            RawDamagePermille = rawDamagePermille;
            RawAilmentBuildup = rawAilmentBuildup;
            CoveredZoneMask = coveredZoneMask;
            RequiresDirectionalVisualCue = requiresDirectionalVisualCue;
        }

        /// <summary>Stable identifier for this hazard instance inside the room.</summary>
        /// <remarks>Pre: none. Post: non-empty string. Side effects: none.</remarks>
        public string HazardId { get; }

        /// <summary>Canonical advanced terrain id aligned with P3-50.</summary>
        /// <remarks>Pre: none. Post: non-empty string. Side effects: none.</remarks>
        public string TerrainId { get; }

        /// <summary>Room or arena identifier owning this hazard.</summary>
        /// <remarks>Pre: none. Post: non-empty string. Side effects: none.</remarks>
        public string RoomId { get; }

        /// <summary>Hazard event channel used when emitting damage requests to P3-50.</summary>
        /// <remarks>Pre: none. Post: defined <see cref="HazardEventChannel"/>. Side effects: none.</remarks>
        public HazardEventChannel Channel { get; }

        /// <summary>Initial delay before the first cycle starts (ms).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int InitialOffsetMs { get; }

        /// <summary>Dormant duration per cycle (ms).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int IdleDurationMs { get; }

        /// <summary>Pre-activation warning duration per cycle (ms).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int TelegraphDurationMs { get; }

        /// <summary>Active hit/flow/impact duration per cycle (ms).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int TriggerDurationMs { get; }

        /// <summary>Post-trigger recovery duration per cycle (ms).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int RecoverDurationMs { get; }

        /// <summary>Maximum deterministic per-cycle idle jitter added via PCG32 (ms).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int JitterMaxMs { get; }

        /// <summary>Raw damage in permille of MaxHP emitted during trigger.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int RawDamagePermille { get; }

        /// <summary>Raw ailment buildup emitted during trigger.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int RawAilmentBuildup { get; }

        /// <summary>64-bit mask of arena safe zones covered by this hazard when active.</summary>
        /// <remarks>Pre: none. Post: bitmask value. Side effects: none.</remarks>
        public ulong CoveredZoneMask { get; }

        /// <summary>True when visual directional telegraph cues are required so audio-off play stays completable.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool RequiresDirectionalVisualCue { get; }

        /// <summary>Base cycle duration excluding per-cycle jitter (ms).</summary>
        /// <remarks>Pre: none. Post: &gt;= 1. Side effects: none.</remarks>
        public long BaseCycleDurationMs =>
            (long)IdleDurationMs + TelegraphDurationMs + TriggerDurationMs + RecoverDurationMs;
    }

    /// <summary>Authoritative snapshot of a hazard cycle at a specific simulation timestamp (late-join/reconnect ready).</summary>
    /// <remarks>
    /// Pre: produced by <see cref="HazardCycleReachabilityRules.EvaluateCycleState"/> or <see cref="HazardTimelineScheduler"/>.
    /// Post: immutable value capturing exact phase, remaining ms, deferral status, and visual warning state.
    /// Side effects: none.
    /// </remarks>
    public readonly struct HazardCycleSnapshot
    {
        /// <summary>Creates a hazard cycle snapshot.</summary>
        /// <remarks>
        /// Pre: hazardId non-empty; phase and deferReason defined; elapsed/remaining/duration &gt;= 0.
        /// Post: immutable snapshot value.
        /// Side effects: none.
        /// </remarks>
        public HazardCycleSnapshot(
            string hazardId,
            HazardCyclePhase phase,
            int cycleIndex,
            int phaseElapsedMs,
            int phaseRemainingMs,
            int phaseDurationMs,
            long nextTransitionAtMs,
            bool wasDeferred,
            int deferCount,
            HazardDeferReason deferReason,
            ulong coveredZoneMask,
            bool visualWarningActive)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(hazardId), "hazardId is required");
            Contract.Requires(Enum.IsDefined(typeof(HazardCyclePhase), phase), "phase must be defined");
            Contract.Requires(Enum.IsDefined(typeof(HazardDeferReason), deferReason), "deferReason must be defined");
            Contract.Requires(cycleIndex >= 0, "cycleIndex must be >= 0");
            Contract.Requires(phaseElapsedMs >= 0, "phaseElapsedMs must be >= 0");
            Contract.Requires(phaseRemainingMs >= 0, "phaseRemainingMs must be >= 0");
            Contract.Requires(phaseDurationMs >= 0, "phaseDurationMs must be >= 0");
            Contract.Requires(deferCount >= 0, "deferCount must be >= 0");

            HazardId = hazardId;
            Phase = phase;
            CycleIndex = cycleIndex;
            PhaseElapsedMs = phaseElapsedMs;
            PhaseRemainingMs = phaseRemainingMs;
            PhaseDurationMs = phaseDurationMs;
            NextTransitionAtMs = nextTransitionAtMs;
            WasDeferred = wasDeferred;
            DeferCount = deferCount;
            DeferReason = deferReason;
            CoveredZoneMask = coveredZoneMask;
            VisualWarningActive = visualWarningActive;
        }

        /// <summary>Identifier of the hazard.</summary>
        /// <remarks>Pre: none. Post: non-empty string. Side effects: none.</remarks>
        public string HazardId { get; }

        /// <summary>Current authoritative phase.</summary>
        /// <remarks>Pre: none. Post: defined <see cref="HazardCyclePhase"/>. Side effects: none.</remarks>
        public HazardCyclePhase Phase { get; }

        /// <summary>Zero-based cycle index.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int CycleIndex { get; }

        /// <summary>Milliseconds elapsed within the current phase.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int PhaseElapsedMs { get; }

        /// <summary>Milliseconds remaining in the current phase.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int PhaseRemainingMs { get; }

        /// <summary>Total duration of the current phase (ms).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int PhaseDurationMs { get; }

        /// <summary>Authoritative timestamp when the next phase transition occurs (ms).</summary>
        /// <remarks>Pre: none. Post: long ms timestamp. Side effects: none.</remarks>
        public long NextTransitionAtMs { get; }

        /// <summary>True when this cycle was deferred for reachability safety.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool WasDeferred { get; }

        /// <summary>Number of times this hazard has been deferred by the scheduler.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int DeferCount { get; }

        /// <summary>Most recent deferral reason, or <see cref="HazardDeferReason.None"/>.</summary>
        /// <remarks>Pre: none. Post: defined <see cref="HazardDeferReason"/>. Side effects: none.</remarks>
        public HazardDeferReason DeferReason { get; }

        /// <summary>Zone bitmask covered by this hazard.</summary>
        /// <remarks>Pre: none. Post: bitmask value. Side effects: none.</remarks>
        public ulong CoveredZoneMask { get; }

        /// <summary>True whenever a visual telegraph/active warning must be displayed (independent of sound).</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool VisualWarningActive { get; }
    }

    /// <summary>Immutable descriptor for a scheduled or active hazard/BOSS attack window.</summary>
    /// <remarks>
    /// Pre: TriggerStartMs &gt;= TelegraphStartMs and TriggerEndMs &gt;= TriggerStartMs.
    /// Post: immutable attack window used in combined reachability verification.
    /// Side effects: none.
    /// </remarks>
    public readonly struct HazardAttackWindow
    {
        /// <summary>Creates a hazard or BOSS attack window.</summary>
        /// <remarks>
        /// Pre: hazardId non-empty; source defined; TelegraphStartMs &lt;= TriggerStartMs &lt;= TriggerEndMs.
        /// Post: immutable window value.
        /// Side effects: none.
        /// </remarks>
        public HazardAttackWindow(
            string hazardId,
            HazardWindowSource source,
            long telegraphStartMs,
            long triggerStartMs,
            long triggerEndMs,
            ulong coveredZoneMask)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(hazardId), "hazardId is required");
            Contract.Requires(Enum.IsDefined(typeof(HazardWindowSource), source), "source must be defined");
            Contract.Requires(triggerStartMs >= telegraphStartMs, "triggerStartMs must be >= telegraphStartMs");
            Contract.Requires(triggerEndMs >= triggerStartMs, "triggerEndMs must be >= triggerStartMs");

            HazardId = hazardId;
            Source = source;
            TelegraphStartMs = telegraphStartMs;
            TriggerStartMs = triggerStartMs;
            TriggerEndMs = triggerEndMs;
            CoveredZoneMask = coveredZoneMask;
        }

        /// <summary>Identifier of the terrain hazard or BOSS move.</summary>
        /// <remarks>Pre: none. Post: non-empty string. Side effects: none.</remarks>
        public string HazardId { get; }

        /// <summary>Origin source (terrain hazard vs BOSS attack).</summary>
        /// <remarks>Pre: none. Post: defined <see cref="HazardWindowSource"/>. Side effects: none.</remarks>
        public HazardWindowSource Source { get; }

        /// <summary>Timestamp when telegraph warning begins (ms).</summary>
        /// <remarks>Pre: none. Post: &lt;= TriggerStartMs. Side effects: none.</remarks>
        public long TelegraphStartMs { get; }

        /// <summary>Timestamp when active danger begins (ms).</summary>
        /// <remarks>Pre: none. Post: &lt;= TriggerEndMs. Side effects: none.</remarks>
        public long TriggerStartMs { get; }

        /// <summary>Timestamp when active danger ends (ms).</summary>
        /// <remarks>Pre: none. Post: &gt;= TriggerStartMs. Side effects: none.</remarks>
        public long TriggerEndMs { get; }

        /// <summary>64-bit mask of arena zones covered during the active trigger window.</summary>
        /// <remarks>Pre: none. Post: bitmask value. Side effects: none.</remarks>
        public ulong CoveredZoneMask { get; }
    }

    /// <summary>Result of evaluating combined terrain-hazard and BOSS-attack reachability.</summary>
    /// <remarks>
    /// Pre: returned by <see cref="HazardCycleReachabilityRules.EvaluateCombinedReachability"/>.
    /// Post: immutable decision specifying whether to activate or defer + re-telegraph the candidate.
    /// Side effects: none.
    /// </remarks>
    public readonly struct ReachabilityCheckResult
    {
        /// <summary>Creates a reachability evaluation result.</summary>
        /// <remarks>
        /// Pre: reason defined; recommendedDeferMs &gt;= 0.
        /// Post: immutable reachability result.
        /// Side effects: none.
        /// </remarks>
        public ReachabilityCheckResult(
            bool isSolvable,
            ulong remainingSafeZoneMask,
            HazardDeferReason reason,
            int recommendedDeferMs,
            long newTelegraphStartMs,
            long newTriggerStartMs)
        {
            Contract.Requires(Enum.IsDefined(typeof(HazardDeferReason), reason), "reason must be defined");
            Contract.Requires(recommendedDeferMs >= 0, "recommendedDeferMs must be >= 0");

            IsSolvable = isSolvable;
            RemainingSafeZoneMask = remainingSafeZoneMask;
            Reason = reason;
            RecommendedDeferMs = recommendedDeferMs;
            NewTelegraphStartMs = newTelegraphStartMs;
            NewTriggerStartMs = newTriggerStartMs;
        }

        /// <summary>True when at least one valid safe zone/path remains without deferring the candidate.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool IsSolvable { get; }

        /// <summary>Bitmask of arena zones remaining safe when active windows and candidate overlap.</summary>
        /// <remarks>Pre: none. Post: bitmask value (0 when unsolvable). Side effects: none.</remarks>
        public ulong RemainingSafeZoneMask { get; }

        /// <summary>Reason for deferral when <see cref="IsSolvable"/> is false.</summary>
        /// <remarks>Pre: none. Post: defined <see cref="HazardDeferReason"/>. Side effects: none.</remarks>
        public HazardDeferReason Reason { get; }

        /// <summary>Recommended delay in milliseconds before re-telegraphing the deferred candidate.</summary>
        /// <remarks>Pre: none. Post: 0 when solvable, &gt; 0 when deferred. Side effects: none.</remarks>
        public int RecommendedDeferMs { get; }

        /// <summary>Recommended telegraph start timestamp (ms) after deferral (or original when solvable).</summary>
        /// <remarks>Pre: none. Post: long ms timestamp. Side effects: none.</remarks>
        public long NewTelegraphStartMs { get; }

        /// <summary>Recommended trigger start timestamp (ms) after deferral (or original when solvable).</summary>
        /// <remarks>Pre: none. Post: &gt;= NewTelegraphStartMs. Side effects: none.</remarks>
        public long NewTriggerStartMs { get; }
    }

    /// <summary>Immutable grace-window durations for spawn, interaction, and door transitions (ms).</summary>
    /// <remarks>
    /// Pre: all durations &gt;= 0.
    /// Post: immutable policy preventing spawn-kill and doorway instant hits.
    /// Side effects: none.
    /// </remarks>
    public readonly struct DoorTransitionGracePolicy
    {
        /// <summary>Creates a grace-window policy.</summary>
        /// <remarks>
        /// Pre: all durations &gt;= 0.
        /// Post: immutable policy.
        /// Side effects: none.
        /// </remarks>
        public DoorTransitionGracePolicy(int spawnGraceMs, int doorTransitionGraceMs, int interactionGraceMs)
        {
            Contract.Requires(spawnGraceMs >= 0, "spawnGraceMs must be >= 0");
            Contract.Requires(doorTransitionGraceMs >= 0, "doorTransitionGraceMs must be >= 0");
            Contract.Requires(interactionGraceMs >= 0, "interactionGraceMs must be >= 0");

            SpawnGraceMs = spawnGraceMs;
            DoorTransitionGraceMs = doorTransitionGraceMs;
            InteractionGraceMs = interactionGraceMs;
        }

        /// <summary>Default authoritative grace policy (1500 ms spawn, 1500 ms door transition, 750 ms interaction).</summary>
        /// <remarks>Pre: none. Post: deterministic non-zero defaults. Side effects: none.</remarks>
        public static DoorTransitionGracePolicy Default => new DoorTransitionGracePolicy(1500, 1500, 750);

        /// <summary>Grace duration after spawning into a room/arena (ms).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int SpawnGraceMs { get; }

        /// <summary>Grace duration after crossing a room door or gate (ms).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int DoorTransitionGraceMs { get; }

        /// <summary>Grace duration while performing a protected interaction (ms).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int InteractionGraceMs { get; }

        /// <summary>Returns the configured grace duration for the given transition state.</summary>
        /// <remarks>
        /// Pre: <paramref name="state"/> is a defined <see cref="ActorInteractionState"/>.
        /// Post: returns matching duration in ms (0 for <see cref="ActorInteractionState.None"/>).
        /// Side effects: none.
        /// </remarks>
        public int GetDurationMs(ActorInteractionState state)
        {
            Contract.Requires(Enum.IsDefined(typeof(ActorInteractionState), state), "state must be defined");
            switch (state)
            {
                case ActorInteractionState.Spawning:
                    return SpawnGraceMs;
                case ActorInteractionState.DoorTransition:
                    return DoorTransitionGraceMs;
                case ActorInteractionState.Interacting:
                    return InteractionGraceMs;
                default:
                    return 0;
            }
        }
    }

    /// <summary>Immutable configuration protecting BOSS (and optionally players) from one-shot hazard combos.</summary>
    /// <remarks>
    /// Pre: caps in 1..1000; comboWindowMs &gt;= 0; controlProtectionMs &gt;= 0.
    /// Post: immutable protection parameters using integer permille math.
    /// Side effects: none.
    /// </remarks>
    public readonly struct BossProtectionConfig
    {
        /// <summary>Creates a BOSS/player anti-one-shot protection configuration.</summary>
        /// <remarks>
        /// Pre: all damage caps in 1..1000; bossSingleHazardCapPermille &lt; 1000; window/protection durations &gt;= 0.
        /// Post: immutable protection config guaranteeing no single hazard can one-shot a BOSS.
        /// Side effects: none.
        /// </remarks>
        public BossProtectionConfig(
            int bossSingleHazardCapPermille,
            int bossComboCapPermille,
            int comboWindowMs,
            int bossControlProtectionMs,
            bool enablePlayerComboCap,
            int playerSingleHazardCapPermille,
            int playerComboCapPermille)
        {
            Contract.Requires(bossSingleHazardCapPermille >= 1 && bossSingleHazardCapPermille < TerrainExposureImmunityMatrix.PermilleBase,
                "bossSingleHazardCapPermille must be in 1..999 so a single hazard can never one-shot a BOSS");
            Contract.Requires(bossComboCapPermille >= bossSingleHazardCapPermille && bossComboCapPermille < TerrainExposureImmunityMatrix.PermilleBase,
                "bossComboCapPermille must be in bossSingleHazardCapPermille..999");
            Contract.Requires(comboWindowMs >= 0, "comboWindowMs must be >= 0");
            Contract.Requires(bossControlProtectionMs >= 0, "bossControlProtectionMs must be >= 0");
            Contract.Requires(playerSingleHazardCapPermille >= 1 && playerSingleHazardCapPermille <= TerrainExposureImmunityMatrix.PermilleBase,
                "playerSingleHazardCapPermille must be in 1..1000");
            Contract.Requires(playerComboCapPermille >= playerSingleHazardCapPermille && playerComboCapPermille <= TerrainExposureImmunityMatrix.PermilleBase,
                "playerComboCapPermille must be in playerSingleHazardCapPermille..1000");

            BossSingleHazardCapPermille = bossSingleHazardCapPermille;
            BossComboCapPermille = bossComboCapPermille;
            ComboWindowMs = comboWindowMs;
            BossControlProtectionMs = bossControlProtectionMs;
            EnablePlayerComboCap = enablePlayerComboCap;
            PlayerSingleHazardCapPermille = playerSingleHazardCapPermille;
            PlayerComboCapPermille = playerComboCapPermille;
        }

        /// <summary>Default anti-one-shot protection parameters.</summary>
        /// <remarks>Pre: none. Post: 15% single / 30% combo BOSS cap in 2000 ms, 1500 ms control protection, 60%/85% player combo cap. Side effects: none.</remarks>
        public static BossProtectionConfig Default =>
            new BossProtectionConfig(150, 300, 2000, 1500, true, 600, 850);

        /// <summary>Maximum HP permille damage a single terrain hazard may deal to a BOSS.</summary>
        /// <remarks>Pre: none. Post: 1..999. Side effects: none.</remarks>
        public int BossSingleHazardCapPermille { get; }

        /// <summary>Maximum cumulative HP permille damage terrain hazards may deal to a BOSS within <see cref="ComboWindowMs"/>.</summary>
        /// <remarks>Pre: none. Post: &gt;= BossSingleHazardCapPermille and &lt;= 999. Side effects: none.</remarks>
        public int BossComboCapPermille { get; }

        /// <summary>Rolling window duration used for hazard-combo damage caps (ms).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int ComboWindowMs { get; }

        /// <summary>Minimum duration a BOSS remains protected from repeated hazard crowd-control (ms).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int BossControlProtectionMs { get; }

        /// <summary>Whether anti-one-shot hazard combo capping is enabled for <see cref="HazardActorRole.Player"/>.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool EnablePlayerComboCap { get; }

        /// <summary>Maximum HP permille damage a single terrain hazard may deal to a player when <see cref="EnablePlayerComboCap"/> is true.</summary>
        /// <remarks>Pre: none. Post: 1..1000. Side effects: none.</remarks>
        public int PlayerSingleHazardCapPermille { get; }

        /// <summary>Maximum cumulative HP permille damage terrain hazards may deal to a player within <see cref="ComboWindowMs"/>.</summary>
        /// <remarks>Pre: none. Post: &gt;= PlayerSingleHazardCapPermille and &lt;= 1000. Side effects: none.</remarks>
        public int PlayerComboCapPermille { get; }
    }

    /// <summary>Immutable state snapshot of an actor targeted by a terrain hazard.</summary>
    /// <remarks>
    /// Pre: role and interactionState defined; currentHpPermille in 0..1000; recentDamageInWindowPermille &gt;= 0.
    /// Post: immutable target state ready for unified targeting evaluation.
    /// Side effects: none.
    /// </remarks>
    public readonly struct HazardActorTarget
    {
        /// <summary>Creates a target actor state descriptor.</summary>
        /// <remarks>
        /// Pre: role and interactionState defined; currentHpPermille in 0..1000; recentDamageInWindowPermille &gt;= 0.
        /// Post: immutable target descriptor.
        /// Side effects: none.
        /// </remarks>
        public HazardActorTarget(
            int actorId,
            HazardActorRole role,
            int currentHpPermille,
            ActorInteractionState interactionState,
            long graceUntilMs,
            int recentHazardDamageInWindowPermille,
            long controlProtectedUntilMs)
        {
            Contract.Requires(Enum.IsDefined(typeof(HazardActorRole), role), "role must be defined");
            Contract.Requires(Enum.IsDefined(typeof(ActorInteractionState), interactionState), "interactionState must be defined");
            Contract.Requires(currentHpPermille >= 0 && currentHpPermille <= TerrainExposureImmunityMatrix.PermilleBase,
                "currentHpPermille must be in 0..1000");
            Contract.Requires(recentHazardDamageInWindowPermille >= 0, "recentHazardDamageInWindowPermille must be >= 0");

            ActorId = actorId;
            Role = role;
            CurrentHpPermille = currentHpPermille;
            InteractionState = interactionState;
            GraceUntilMs = graceUntilMs;
            RecentHazardDamageInWindowPermille = recentHazardDamageInWindowPermille;
            ControlProtectedUntilMs = controlProtectedUntilMs;
        }

        /// <summary>Unique identifier of the target actor.</summary>
        /// <remarks>Pre: none. Post: int value. Side effects: none.</remarks>
        public int ActorId { get; }

        /// <summary>Unified actor role.</summary>
        /// <remarks>Pre: none. Post: defined <see cref="HazardActorRole"/>. Side effects: none.</remarks>
        public HazardActorRole Role { get; }

        /// <summary>Current HP expressed in permille of MaxHP (0..1000).</summary>
        /// <remarks>Pre: none. Post: 0..1000. Side effects: none.</remarks>
        public int CurrentHpPermille { get; }

        /// <summary>Active transition/interaction grace category (if any).</summary>
        /// <remarks>Pre: none. Post: defined <see cref="ActorInteractionState"/>. Side effects: none.</remarks>
        public ActorInteractionState InteractionState { get; }

        /// <summary>Authoritative timestamp until which transition grace blocks unwarned hits (ms).</summary>
        /// <remarks>Pre: none. Post: long ms timestamp. Side effects: none.</remarks>
        public long GraceUntilMs { get; }

        /// <summary>Cumulative hazard damage already taken by this actor inside the active combo window (permille).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int RecentHazardDamageInWindowPermille { get; }

        /// <summary>Authoritative timestamp until which BOSS control/CC protection is active (ms).</summary>
        /// <remarks>Pre: none. Post: long ms timestamp. Side effects: none.</remarks>
        public long ControlProtectedUntilMs { get; }
    }

    /// <summary>Resolved output for unified actor targeting (wraps P3-50 resolution with grace and anti-one-shot protection).</summary>
    /// <remarks>
    /// Pre: returned by <see cref="HazardCycleReachabilityRules.ResolveActorHit"/>.
    /// Post: immutable deterministic result suitable for authoritative damage application.
    /// Side effects: none.
    /// </remarks>
    public readonly struct HazardTargetingResolution
    {
        /// <summary>Creates a unified targeting resolution result.</summary>
        /// <remarks>
        /// Pre: role and outcome defined; damage/ailment values &gt;= 0.
        /// Post: immutable result.
        /// Side effects: none.
        /// </remarks>
        public HazardTargetingResolution(
            HazardEventKey key,
            HazardActorRole role,
            HazardEventChannel channel,
            HazardTargetOutcome outcome,
            int preCapDamagePermille,
            int finalDamagePermille,
            int appliedAilmentBuildup,
            bool damageCapped,
            bool controlEffectAllowed,
            long nextControlProtectedUntilMs)
        {
            Contract.Requires(Enum.IsDefined(typeof(HazardActorRole), role), "role must be defined");
            Contract.Requires(Enum.IsDefined(typeof(HazardEventChannel), channel), "channel must be defined");
            Contract.Requires(Enum.IsDefined(typeof(HazardTargetOutcome), outcome), "outcome must be defined");
            Contract.Requires(preCapDamagePermille >= 0, "preCapDamagePermille must be >= 0");
            Contract.Requires(finalDamagePermille >= 0, "finalDamagePermille must be >= 0");
            Contract.Requires(appliedAilmentBuildup >= 0, "appliedAilmentBuildup must be >= 0");

            Key = key;
            Role = role;
            Channel = channel;
            Outcome = outcome;
            PreCapDamagePermille = preCapDamagePermille;
            FinalDamagePermille = finalDamagePermille;
            AppliedAilmentBuildup = appliedAilmentBuildup;
            DamageCapped = damageCapped;
            ControlEffectAllowed = controlEffectAllowed;
            NextControlProtectedUntilMs = nextControlProtectedUntilMs;
        }

        /// <summary>Event deduplication key aligned with P3-50.</summary>
        /// <remarks>Pre: none. Post: matches request key. Side effects: none.</remarks>
        public HazardEventKey Key { get; }

        /// <summary>Actor role evaluated.</summary>
        /// <remarks>Pre: none. Post: defined <see cref="HazardActorRole"/>. Side effects: none.</remarks>
        public HazardActorRole Role { get; }

        /// <summary>Hazard channel evaluated.</summary>
        /// <remarks>Pre: none. Post: defined <see cref="HazardEventChannel"/>. Side effects: none.</remarks>
        public HazardEventChannel Channel { get; }

        /// <summary>Final targeting outcome.</summary>
        /// <remarks>Pre: none. Post: defined <see cref="HazardTargetOutcome"/>. Side effects: none.</remarks>
        public HazardTargetOutcome Outcome { get; }

        /// <summary>Damage permille produced by P3-50 prior to BOSS/combo caps.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int PreCapDamagePermille { get; }

        /// <summary>Final HP damage permille to apply after grace and anti-one-shot protection.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0 and &lt;= PreCapDamagePermille. Side effects: none.</remarks>
        public int FinalDamagePermille { get; }

        /// <summary>Final ailment buildup to apply.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int AppliedAilmentBuildup { get; }

        /// <summary>True when BOSS or player combo protection capped the damage.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool DamageCapped { get; }

        /// <summary>True when crowd-control/knockback from this hazard may be applied to the target.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool ControlEffectAllowed { get; }

        /// <summary>Updated timestamp until which BOSS control protection remains active (ms).</summary>
        /// <remarks>Pre: none. Post: long ms timestamp. Side effects: none.</remarks>
        public long NextControlProtectedUntilMs { get; }
    }

    /// <summary>
    /// Stateful deterministic room/arena scheduler managing hazard timelines, deferral, re-telegraphing,
    /// permanent-destruction tracking (separate from seed layout), and late-join snapshots.
    /// </summary>
    /// <remarks>
    /// Pre: instantiate once per dungeon room or BOSS arena with explicit world seed and safe-zone layout mask.
    /// Post: maintains deterministic per-hazard deferral offsets and destruction state independent of seed.
    /// Side effects: mutates internal deferral and destruction dictionaries on scheduling/destruction calls.
    /// </remarks>
    public sealed class HazardTimelineScheduler
    {
        private readonly ulong _worldSeed;
        private readonly int _genVersion;
        private readonly ulong _allSafeZonesMask;
        private readonly int _maxSimultaneousHazards;
        private readonly List<HazardCycleSpec> _specs = new List<HazardCycleSpec>();
        private readonly Dictionary<string, long> _deferOffsetsMs = new Dictionary<string, long>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _deferCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<string, HazardDeferReason> _lastDeferReasons = new Dictionary<string, HazardDeferReason>(StringComparer.Ordinal);
        private readonly HashSet<string> _destroyedObstacles = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>Creates a new deterministic hazard timeline scheduler.</summary>
        /// <remarks>
        /// Pre: <paramref name="allSafeZonesMask"/> != 0; <paramref name="maxSimultaneousHazards"/> &gt;= 1.
        /// Post: empty scheduler ready for hazard registration.
        /// Side effects: initializes internal collections.
        /// </remarks>
        public HazardTimelineScheduler(ulong worldSeed, int genVersion, ulong allSafeZonesMask, int maxSimultaneousHazards)
        {
            Contract.Requires(allSafeZonesMask != 0UL, "allSafeZonesMask must contain at least one safe zone");
            Contract.Requires(maxSimultaneousHazards >= 1, "maxSimultaneousHazards must be >= 1");

            _worldSeed = worldSeed;
            _genVersion = genVersion;
            _allSafeZonesMask = allSafeZonesMask;
            _maxSimultaneousHazards = maxSimultaneousHazards;
        }

        /// <summary>World seed anchoring initial hazard timelines.</summary>
        /// <remarks>Pre: none. Post: immutable seed. Side effects: none.</remarks>
        public ulong WorldSeed => _worldSeed;

        /// <summary>Generation version included in deterministic FNV-1a seed derivation.</summary>
        /// <remarks>Pre: none. Post: immutable version. Side effects: none.</remarks>
        public int GenVersion => _genVersion;

        /// <summary>Number of registered hazards in this room/arena.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int HazardCount => _specs.Count;

        /// <summary>Number of player-caused permanent destructions recorded separately from the seed layout.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int DestroyedObstacleCount => _destroyedObstacles.Count;

        /// <summary>Registers a terrain hazard cycle specification.</summary>
        /// <remarks>
        /// Pre: no hazard with the same <c>HazardId</c> is already registered.
        /// Post: hazard is tracked for scheduling and snapshot export.
        /// Side effects: appends to internal spec list and initializes deferral counters.
        /// </remarks>
        public void RegisterHazard(in HazardCycleSpec spec)
        {
            Contract.Requires(!_deferCounts.ContainsKey(spec.HazardId), "duplicate hazardId registered");
            _specs.Add(spec);
            _deferOffsetsMs[spec.HazardId] = 0L;
            _deferCounts[spec.HazardId] = 0;
            _lastDeferReasons[spec.HazardId] = HazardDeferReason.None;
        }

        /// <summary>
        /// Records a player-caused permanent obstacle destruction separately from seed-reproducible layout.
        /// Refuses destruction when <paramref name="isSolePrimaryPath"/> is true so the only route is never severed.
        /// </summary>
        /// <remarks>
        /// Pre: <paramref name="obstacleId"/> non-empty.
        /// Post: returns true and records destruction iff <paramref name="isSolePrimaryPath"/> is false.
        /// Side effects: inserts <paramref name="obstacleId"/> into internal destruction set when permitted.
        /// </remarks>
        public bool TryRecordPermanentDestruction(string obstacleId, bool isSolePrimaryPath)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(obstacleId), "obstacleId is required");
            if (isSolePrimaryPath)
            {
                return false;
            }

            _destroyedObstacles.Add(obstacleId);
            return true;
        }

        /// <summary>Checks whether an obstacle has been permanently destroyed in this encounter.</summary>
        /// <remarks>
        /// Pre: <paramref name="obstacleId"/> may be null or empty.
        /// Post: returns true iff previously recorded via <see cref="TryRecordPermanentDestruction"/>.
        /// Side effects: none.
        /// </remarks>
        public bool IsObstacleDestroyed(string obstacleId)
        {
            if (string.IsNullOrEmpty(obstacleId))
            {
                return false;
            }

            return _destroyedObstacles.Contains(obstacleId);
        }

        /// <summary>Checks escape from a room centre through actual doors during the warning interval.</summary>
        /// <remarks>Pre: geometry, activeWindows and zoneRooms non-null, zoneRooms maps up to 64 valid room
        /// indices to mask bits, valid actor and blocked rooms, speed finite and nonnegative, lead nonnegative.
        /// Post: a reachable refuge must remain safe throughout the attack. Side effects: records deferrals.</remarks>
        public ReachabilityCheckResult EvaluateRoomHazard(RoomDungeonGeometry geometry, int actorRoom,
            IReadOnlyList<int> zoneRooms, bool arenaSealed, IReadOnlyCollection<int> blocked, float speedMps,
            IReadOnlyList<HazardAttackWindow> activeWindows, in HazardAttackWindow candidate, int reTelegraphLeadMs)
        {
            Contract.Requires(geometry != null && zoneRooms != null, "geometry and zone rooms required");
            Contract.Requires(zoneRooms.Count > 0 && zoneRooms.Count <= 64, "expected 1..64 zones");
            Contract.Requires(speedMps >= 0f && !float.IsInfinity(speedMps), "finite nonnegative speed required");
            float budget = speedMps * ((candidate.TriggerStartMs - candidate.TelegraphStartMs) * 0.001f);
            ulong reachable = 0;
            for (int i = 0; i < zoneRooms.Count; i++)
            {
                if (geometry.TryRoute(actorRoom, zoneRooms[i], arenaSealed, blocked, out _, budget))
                    reachable |= 1UL << i;
            }
            return EvaluateAndMaybeDefer(activeWindows, candidate, 0, reTelegraphLeadMs, reachable);
        }

        /// <summary>
        /// Evaluates a candidate hazard window against active terrain hazards and BOSS attacks,
        /// automatically deferring and shifting its offset when combining them leaves no solvable safe zone.
        /// </summary>
        /// <remarks>
        /// Pre: <paramref name="activeWindows"/> != null; <paramref name="reTelegraphLeadMs"/> &gt;= 0.
        /// Post: if unsolvable, updates the internal deferral offset/count/reason for <c>candidate.HazardId</c>.
        /// Side effects: mutates deferral state for <c>candidate.HazardId</c> when deferred.
        /// </remarks>
        public ReachabilityCheckResult EvaluateAndMaybeDefer(
            IReadOnlyList<HazardAttackWindow> activeWindows,
            in HazardAttackWindow candidate,
            ulong currentSafeZoneMask,
            int reTelegraphLeadMs,
            ulong? reachableZones = null)
        {
            Contract.Requires(activeWindows != null, "activeWindows must not be null");
            Contract.Requires(reTelegraphLeadMs >= 0, "reTelegraphLeadMs must be >= 0");

            ReachabilityCheckResult result = HazardCycleReachabilityRules.EvaluateCombinedReachability(
                _allSafeZonesMask,
                currentSafeZoneMask,
                activeWindows,
                candidate,
                _maxSimultaneousHazards,
                reTelegraphLeadMs,
                reachableZones);

            if (!result.IsSolvable && _deferOffsetsMs.ContainsKey(candidate.HazardId))
            {
                _deferOffsetsMs[candidate.HazardId] += result.RecommendedDeferMs;
                _deferCounts[candidate.HazardId] += 1;
                _lastDeferReasons[candidate.HazardId] = result.Reason;
            }

            return result;
        }

        /// <summary>Computes authoritative cycle snapshots for all registered hazards at <paramref name="simTimeMs"/>.</summary>
        /// <remarks>
        /// Pre: <paramref name="simTimeMs"/> &gt;= 0.
        /// Post: returned list length equals <see cref="HazardCount"/>, suitable for late-join/reconnect sync.
        /// Side effects: none.
        /// </remarks>
        public IReadOnlyList<HazardCycleSnapshot> GetSnapshots(long simTimeMs)
        {
            Contract.Requires(simTimeMs >= 0L, "simTimeMs must be >= 0");
            var list = new List<HazardCycleSnapshot>(_specs.Count);
            for (int i = 0; i < _specs.Count; i++)
            {
                HazardCycleSpec spec = _specs[i];
                ulong seed = HazardCycleReachabilityRules.DeriveHazardSeed(
                    _worldSeed, _genVersion, spec.TerrainId, spec.RoomId, spec.HazardId);
                long effectiveTime = simTimeMs - _deferOffsetsMs[spec.HazardId];
                if (effectiveTime < 0L)
                {
                    effectiveTime = 0L;
                }

                HazardCycleSnapshot baseSnap = HazardCycleReachabilityRules.EvaluateCycleState(spec, effectiveTime, seed);
                int deferCount = _deferCounts[spec.HazardId];
                HazardDeferReason reason = _lastDeferReasons[spec.HazardId];
                list.Add(new HazardCycleSnapshot(
                    baseSnap.HazardId,
                    deferCount > 0 && baseSnap.Phase == HazardCyclePhase.Idle ? HazardCyclePhase.Deferred : baseSnap.Phase,
                    baseSnap.CycleIndex,
                    baseSnap.PhaseElapsedMs,
                    baseSnap.PhaseRemainingMs,
                    baseSnap.PhaseDurationMs,
                    baseSnap.NextTransitionAtMs + _deferOffsetsMs[spec.HazardId],
                    deferCount > 0,
                    deferCount,
                    reason,
                    baseSnap.CoveredZoneMask,
                    baseSnap.VisualWarningActive));
            }

            return list;
        }
    }

    /// <summary>
    /// Pure C# rules for P3-51: fixed-seed deterministic hazard timelines, door-transition grace protection,
    /// combined hazard/BOSS reachability deferral, one-shot BOSS protection, and unified actor targeting.
    /// Aligns directly with P3-50 (<see cref="TerrainExposureImmunityMatrix"/>). Zero UnityEngine dependency.
    /// </summary>
    /// <remarks>Pre: none. Post: deterministic integer millisecond and permille arithmetic. Side effects: none.</remarks>
    public static class HazardCycleReachabilityRules
    {
        private const ulong FnvOffsetBasis64 = 14695981039346656037UL;
        private const ulong FnvPrime64 = 1099511628211UL;

        /// <summary>Derives a deterministic 64-bit seed via FNV-1a from world seed, generation version, terrain, room, and hazard id.</summary>
        /// <remarks>
        /// Pre: terrainId, roomId, and hazardId must be non-empty strings.
        /// Post: identical inputs always produce the identical 64-bit seed across runtimes.
        /// Side effects: none.
        /// </remarks>
        public static ulong DeriveHazardSeed(
            ulong worldSeed,
            int genVersion,
            string terrainId,
            string roomId,
            string hazardId)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(terrainId), "terrainId is required");
            Contract.Requires(!string.IsNullOrWhiteSpace(roomId), "roomId is required");
            Contract.Requires(!string.IsNullOrWhiteSpace(hazardId), "hazardId is required");

            ulong hash = FnvOffsetBasis64;
            hash = MixUInt64(hash, worldSeed);
            hash = MixUInt64(hash, unchecked((ulong)(long)genVersion));
            hash = MixString(hash, terrainId);
            hash = MixByte(hash, (byte)'|');
            hash = MixString(hash, roomId);
            hash = MixByte(hash, (byte)'|');
            hash = MixString(hash, hazardId);
            return hash;
        }

        /// <summary>Computes the authoritative hazard phase and remaining time at <paramref name="simTimeMs"/> using integer ms math.</summary>
        /// <remarks>
        /// Pre: <paramref name="simTimeMs"/> &gt;= 0.
        /// Post: deterministic snapshot containing phase, elapsed/remaining ms, and visual warning state.
        /// Side effects: none.
        /// </remarks>
        public static HazardCycleSnapshot EvaluateCycleState(
            in HazardCycleSpec spec,
            long simTimeMs,
            ulong deterministicSeed)
        {
            Contract.Requires(simTimeMs >= 0L, "simTimeMs must be >= 0");

            if (simTimeMs < spec.InitialOffsetMs)
            {
                int remaining = (int)(spec.InitialOffsetMs - simTimeMs);
                return new HazardCycleSnapshot(
                    spec.HazardId,
                    HazardCyclePhase.Idle,
                    0,
                    (int)simTimeMs,
                    remaining,
                    spec.InitialOffsetMs,
                    spec.InitialOffsetMs,
                    false,
                    0,
                    HazardDeferReason.None,
                    spec.CoveredZoneMask,
                    false);
            }

            long cursor = spec.InitialOffsetMs;
            if (spec.JitterMaxMs == 0)
            {
                long idleDur = spec.IdleDurationMs;
                long telegraphDur = spec.TelegraphDurationMs;
                long triggerDur = spec.TriggerDurationMs;
                long recoverDur = spec.RecoverDurationMs;
                long cycleDur = idleDur + telegraphDur + triggerDur + recoverDur;
                long elapsed = simTimeMs - cursor;
                long cycleIdxLong = elapsed / cycleDur;
                int fastCycleIndex = cycleIdxLong > int.MaxValue ? int.MaxValue : (int)cycleIdxLong;
                long cycleStart = cursor + (cycleIdxLong * cycleDur);
                long local = elapsed - (cycleIdxLong * cycleDur);

                if (local < idleDur)
                {
                    return BuildSnapshot(spec, HazardCyclePhase.Idle, fastCycleIndex, (int)local, (int)idleDur, cycleStart + idleDur, false);
                }

                local -= idleDur;
                if (local < telegraphDur)
                {
                    return BuildSnapshot(spec, HazardCyclePhase.Telegraph, fastCycleIndex, (int)local, (int)telegraphDur, cycleStart + idleDur + telegraphDur, true);
                }

                local -= telegraphDur;
                if (local < triggerDur)
                {
                    return BuildSnapshot(spec, HazardCyclePhase.Trigger, fastCycleIndex, (int)local, (int)triggerDur, cycleStart + idleDur + telegraphDur + triggerDur, true);
                }

                local -= triggerDur;
                return BuildSnapshot(spec, HazardCyclePhase.Recover, fastCycleIndex, (int)local, (int)recoverDur, cycleStart + cycleDur, false);
            }

            int cycleIndex = 0;

            while (true)
            {
                var rng = new HazardPcg32(deterministicSeed, unchecked((ulong)(long)cycleIndex));
                int jitter = rng.NextIntInclusive(0, spec.JitterMaxMs);
                long idleDur = (long)spec.IdleDurationMs + jitter;
                int telegraphDur = spec.TelegraphDurationMs;
                int triggerDur = spec.TriggerDurationMs;
                int recoverDur = spec.RecoverDurationMs;
                long cycleDur = idleDur + telegraphDur + triggerDur + recoverDur;

                if (simTimeMs < cursor + cycleDur)
                {
                    long local = simTimeMs - cursor;
                    if (local < idleDur)
                    {
                        int safeIdleDur = idleDur > int.MaxValue ? int.MaxValue : (int)idleDur;
                        int safeLocal = local > int.MaxValue ? int.MaxValue : (int)local;
                        return BuildSnapshot(spec, HazardCyclePhase.Idle, cycleIndex, safeLocal, safeIdleDur, cursor + idleDur, false);
                    }

                    local -= idleDur;
                    if (local < telegraphDur)
                    {
                        long nextAt = cursor + idleDur + telegraphDur;
                        return BuildSnapshot(spec, HazardCyclePhase.Telegraph, cycleIndex, (int)local, telegraphDur, nextAt, true);
                    }

                    local -= telegraphDur;
                    if (local < triggerDur)
                    {
                        long nextAt = cursor + idleDur + telegraphDur + triggerDur;
                        return BuildSnapshot(spec, HazardCyclePhase.Trigger, cycleIndex, (int)local, triggerDur, nextAt, true);
                    }

                    local -= triggerDur;
                    return BuildSnapshot(spec, HazardCyclePhase.Recover, cycleIndex, (int)local, recoverDur, cursor + cycleDur, false);
                }

                cursor += cycleDur;
                cycleIndex++;
            }
        }

        /// <summary>Checks whether a candidate hazard overlaps active terrain hazards and/or BOSS attacks to leave zero solvable safe zones.</summary>
        /// <remarks>
        /// Pre: <paramref name="allSafeZonesMask"/> != 0; <paramref name="activeWindows"/> != null;
        /// <paramref name="maxSimultaneousHazards"/> &gt;= 1; <paramref name="reTelegraphLeadMs"/> &gt;= 0.
        /// Post: returns solvable=true when a valid safe zone remains; otherwise returns solvable=false with deferral delay past the earliest-ending overlapping window plus re-telegraph lead.
        /// Side effects: none.
        /// </remarks>
        public static ReachabilityCheckResult EvaluateCombinedReachability(
            ulong allSafeZonesMask,
            ulong currentSafeZoneMask,
            IReadOnlyList<HazardAttackWindow> activeWindows,
            in HazardAttackWindow candidate,
            int maxSimultaneousHazards,
            int reTelegraphLeadMs,
            ulong? reachableZones = null)
        {
            Contract.Requires(allSafeZonesMask != 0UL, "allSafeZonesMask must be non-zero");
            Contract.Requires(activeWindows != null, "activeWindows must not be null");
            Contract.Requires(maxSimultaneousHazards >= 1, "maxSimultaneousHazards must be >= 1");
            Contract.Requires(reTelegraphLeadMs >= 0, "reTelegraphLeadMs must be >= 0");

            var overlapping = new List<HazardAttackWindow>();
            var boundaries = new List<long> { candidate.TriggerStartMs, candidate.TriggerEndMs };

            for (int i = 0; i < activeWindows.Count; i++)
            {
                HazardAttackWindow w = activeWindows[i];
                if (!WindowsOverlap(w, candidate))
                {
                    continue;
                }

                overlapping.Add(w);
                long s = w.TriggerStartMs > candidate.TriggerStartMs ? w.TriggerStartMs : candidate.TriggerStartMs;
                long e = w.TriggerEndMs < candidate.TriggerEndMs ? w.TriggerEndMs : candidate.TriggerEndMs;
                boundaries.Add(s);
                boundaries.Add(e);
            }

            boundaries.Sort();
            ulong candCovered = candidate.CoveredZoneMask & allSafeZonesMask;
            ulong remainingSafe = allSafeZonesMask & ~candCovered;
            ulong refuge = reachableZones.GetValueOrDefault() & remainingSafe;
            HazardDeferReason reason = HazardDeferReason.None;
            long earliestOverlapEndMs = long.MaxValue;
            int minSafeBits = int.MaxValue;

            for (int b = 0; b + 1 < boundaries.Count; b++)
            {
                long segStart = boundaries[b];
                long segEnd = boundaries[b + 1];
                if (segStart >= segEnd)
                {
                    continue;
                }

                ulong segCovered = candCovered;
                int segOverlaps = 0;
                long segEarliestEnd = long.MaxValue;

                for (int i = 0; i < overlapping.Count; i++)
                {
                    HazardAttackWindow w = overlapping[i];
                    if (w.TriggerStartMs < segEnd && w.TriggerEndMs > segStart)
                    {
                        segOverlaps++;
                        segCovered |= (w.CoveredZoneMask & allSafeZonesMask);
                        if (w.TriggerEndMs < segEarliestEnd)
                        {
                            segEarliestEnd = w.TriggerEndMs;
                        }
                    }
                }

                ulong segRemaining = allSafeZonesMask & ~segCovered;
                HazardDeferReason segReason = HazardDeferReason.None;

                if (segOverlaps >= maxSimultaneousHazards)
                {
                    segReason = HazardDeferReason.MaxSimultaneousOverlapsExceeded;
                }
                else if (segRemaining == 0UL)
                {
                    segReason = HazardDeferReason.NoSafeZoneRemaining;
                }
                else if (reachableZones.HasValue)
                {
                    // Changing refuge mid-trigger cannot be assumed safe without another travel window.
                    refuge &= segRemaining;
                    segRemaining = refuge;
                    if (refuge == 0UL) segReason = HazardDeferReason.NoEscapePathFromCurrentZone;
                }
                else if (currentSafeZoneMask != 0UL && (currentSafeZoneMask & segRemaining) == 0UL)
                {
                    ulong reachableMask = ExpandOneStep(currentSafeZoneMask, allSafeZonesMask);
                    if ((reachableMask & segRemaining) == 0UL)
                    {
                        segReason = HazardDeferReason.NoEscapePathFromCurrentZone;
                    }
                }

                if (segReason != HazardDeferReason.None)
                {
                    reason = segReason;
                    remainingSafe = segRemaining;
                    earliestOverlapEndMs = segEarliestEnd;
                    break;
                }

                int bits = 0;
                ulong tmp = segRemaining;
                while (tmp != 0UL)
                {
                    tmp &= tmp - 1UL;
                    bits++;
                }

                if (bits < minSafeBits)
                {
                    minSafeBits = bits;
                    remainingSafe = segRemaining;
                }
            }

            if (reason == HazardDeferReason.None)
            {
                if (reachableZones.HasValue) remainingSafe = refuge;
                return new ReachabilityCheckResult(
                    true,
                    remainingSafe,
                    HazardDeferReason.None,
                    0,
                    candidate.TelegraphStartMs,
                    candidate.TriggerStartMs);
            }

            long safeAnchorMs = earliestOverlapEndMs == long.MaxValue ? candidate.TriggerEndMs : earliestOverlapEndMs;
            long newTelegraphStartMs = safeAnchorMs;
            if (newTelegraphStartMs < candidate.TelegraphStartMs)
            {
                newTelegraphStartMs = candidate.TelegraphStartMs;
            }

            long newTriggerStartMs = newTelegraphStartMs + reTelegraphLeadMs;
            long rawDefer = newTriggerStartMs - candidate.TriggerStartMs;
            int deferMs = rawDefer > 0L ? (int)Math.Min(rawDefer, int.MaxValue) : Math.Max(1, reTelegraphLeadMs);

            return new ReachabilityCheckResult(
                false,
                remainingSafe,
                reason,
                deferMs,
                newTelegraphStartMs,
                newTriggerStartMs);
        }

        /// <summary>Computes the authoritative grace expiration timestamp for a spawn, interaction, or door transition.</summary>
        /// <remarks>
        /// Pre: <paramref name="nowMs"/> &gt;= 0; <paramref name="state"/> defined.
        /// Post: returns <c>nowMs + policy.GetDurationMs(state)</c>.
        /// Side effects: none.
        /// </remarks>
        public static long ComputeGraceUntilMs(
            long nowMs,
            ActorInteractionState state,
            in DoorTransitionGracePolicy policy)
        {
            Contract.Requires(nowMs >= 0L, "nowMs must be >= 0");
            Contract.Requires(Enum.IsDefined(typeof(ActorInteractionState), state), "state must be defined");
            return nowMs + policy.GetDurationMs(state);
        }

        /// <summary>Returns true when an actor is currently inside a door, spawn, or interaction grace window.</summary>
        /// <remarks>
        /// Pre: <paramref name="simTimeMs"/> &gt;= 0.
        /// Post: returns true iff <c>target.InteractionState != None</c> and <c>simTimeMs &lt; target.GraceUntilMs</c>.
        /// Side effects: none.
        /// </remarks>
        public static bool IsGraceActive(in HazardActorTarget target, long simTimeMs)
        {
            Contract.Requires(simTimeMs >= 0L, "simTimeMs must be >= 0");
            return target.InteractionState != ActorInteractionState.None && simTimeMs < target.GraceUntilMs;
        }

        /// <summary>
        /// Resolves a terrain hazard hit uniformly across Player, AllyCreature, Enemy, and BOSS actors,
        /// reusing P3-50 admission/immunity/deduplication rules and adding door-transition grace and anti-one-shot caps.
        /// </summary>
        /// <remarks>
        /// Pre: <paramref name="simTimeMs"/> &gt;= 0; <paramref name="request"/>.TargetId == <paramref name="target"/>.ActorId.
        /// Post:
        /// - Actors inside door/spawn/interaction grace negate non-background hits without losing immunity separation.
        /// - All four actor roles share the exact same terrain damage rules via P3-50 (<see cref="TerrainExposureImmunityMatrix.ResolveEvent"/> or <paramref name="ledger"/>).
        /// - BOSS targets are capped by single-hazard and combo-window caps and can never be one-shot by a single hazard from HP &gt; 1.
        /// - Optional player combo protection caps lethal hazard combos when enabled.
        /// Side effects: when <paramref name="ledger"/> is non-null, records the event key in <paramref name="ledger"/> if not blocked by grace.
        /// </remarks>
        public static HazardTargetingResolution ResolveActorHit(
            in TerrainAdmissionResult admission,
            in HazardDamageRequest request,
            in HazardActorTarget target,
            long simTimeMs,
            in BossProtectionConfig bossConfig,
            bool appliesControlEffect,
            HazardEventLedger ledger = null)
        {
            Contract.Requires(simTimeMs >= 0L, "simTimeMs must be >= 0");
            Contract.Requires(request.TargetId == target.ActorId, "request.TargetId must match target.ActorId");

            if (request.Channel != HazardEventChannel.BackgroundExposure && IsGraceActive(target, simTimeMs))
            {
                HazardTargetOutcome graceOutcome = MapGraceOutcome(target.InteractionState);
                return new HazardTargetingResolution(
                    request.Key,
                    target.Role,
                    request.Channel,
                    graceOutcome,
                    0,
                    0,
                    0,
                    false,
                    false,
                    target.ControlProtectedUntilMs);
            }

            HazardDamageResolution baseRes = ledger != null
                ? ledger.Resolve(admission, request)
                : TerrainExposureImmunityMatrix.ResolveEvent(admission, request);

            if (baseRes.Outcome == HazardResolutionOutcome.WaivedByExemption)
            {
                return new HazardTargetingResolution(
                    request.Key, target.Role, request.Channel, HazardTargetOutcome.WaivedByExemption,
                    0, 0, 0, false, false, target.ControlProtectedUntilMs);
            }

            if (baseRes.Outcome == HazardResolutionOutcome.NegatedByInvincibility)
            {
                return new HazardTargetingResolution(
                    request.Key, target.Role, request.Channel, HazardTargetOutcome.NegatedByInvincibility,
                    0, 0, 0, false, false, target.ControlProtectedUntilMs);
            }

            if (baseRes.Outcome == HazardResolutionOutcome.SuppressedDuplicate)
            {
                return new HazardTargetingResolution(
                    request.Key, target.Role, request.Channel, HazardTargetOutcome.SuppressedDuplicate,
                    0, 0, 0, false, false, target.ControlProtectedUntilMs);
            }

            int preCapDamage = baseRes.AppliedDamagePermille;
            int finalDamage = preCapDamage;
            bool capped = false;
            HazardTargetOutcome outcome = HazardTargetOutcome.Applied;

            if (target.Role == HazardActorRole.Boss)
            {
                int singleCap = bossConfig.BossSingleHazardCapPermille;
                int comboRemaining = Math.Max(0, bossConfig.BossComboCapPermille - target.RecentHazardDamageInWindowPermille);
                int effectiveCap = Math.Min(singleCap, comboRemaining);

                if (finalDamage > effectiveCap)
                {
                    finalDamage = effectiveCap;
                    capped = true;
                    outcome = HazardTargetOutcome.AppliedWithBossProtection;
                }

                // Hard anti-one-shot floor: a single terrain hazard may never reduce a BOSS from >1 permille to 0.
                if (target.CurrentHpPermille > 1 && finalDamage >= target.CurrentHpPermille)
                {
                    finalDamage = target.CurrentHpPermille - 1;
                    capped = true;
                    outcome = HazardTargetOutcome.AppliedWithBossProtection;
                }
            }
            else if (target.Role == HazardActorRole.Player && bossConfig.EnablePlayerComboCap)
            {
                int singleCap = bossConfig.PlayerSingleHazardCapPermille;
                int comboRemaining = Math.Max(0, bossConfig.PlayerComboCapPermille - target.RecentHazardDamageInWindowPermille);
                int effectiveCap = Math.Min(singleCap, comboRemaining);

                if (finalDamage > effectiveCap)
                {
                    finalDamage = effectiveCap;
                    capped = true;
                    outcome = HazardTargetOutcome.AppliedWithComboProtection;
                }
            }

            bool controlAllowed = appliesControlEffect;
            long nextControlProtectedUntilMs = target.ControlProtectedUntilMs;
            if (target.Role == HazardActorRole.Boss && appliesControlEffect)
            {
                if (simTimeMs < target.ControlProtectedUntilMs)
                {
                    controlAllowed = false;
                }
                else
                {
                    controlAllowed = true;
                    nextControlProtectedUntilMs = simTimeMs + bossConfig.BossControlProtectionMs;
                }
            }

            return new HazardTargetingResolution(
                request.Key,
                target.Role,
                request.Channel,
                outcome,
                preCapDamage,
                finalDamage,
                baseRes.AppliedAilmentBuildup,
                capped,
                controlAllowed,
                nextControlProtectedUntilMs);
        }

        private static HazardCycleSnapshot BuildSnapshot(
            in HazardCycleSpec spec,
            HazardCyclePhase phase,
            int cycleIndex,
            int elapsedMs,
            int durationMs,
            long nextTransitionAtMs,
            bool warningActive)
        {
            int remaining = durationMs - elapsedMs;
            if (remaining < 0)
            {
                remaining = 0;
            }

            return new HazardCycleSnapshot(
                spec.HazardId,
                phase,
                cycleIndex,
                elapsedMs,
                remaining,
                durationMs,
                nextTransitionAtMs,
                false,
                0,
                HazardDeferReason.None,
                spec.CoveredZoneMask,
                warningActive);
        }

        private static bool WindowsOverlap(in HazardAttackWindow a, in HazardAttackWindow b)
        {
            return a.TriggerStartMs < b.TriggerEndMs && b.TriggerStartMs < a.TriggerEndMs;
        }

        private static ulong ExpandOneStep(ulong mask, ulong validMask)
        {
            ulong expanded = mask | (mask << 1) | (mask >> 1);
            return expanded & validMask;
        }

        private static HazardTargetOutcome MapGraceOutcome(ActorInteractionState state)
        {
            switch (state)
            {
                case ActorInteractionState.DoorTransition:
                    return HazardTargetOutcome.BlockedByDoorGrace;
                case ActorInteractionState.Spawning:
                    return HazardTargetOutcome.BlockedBySpawnGrace;
                case ActorInteractionState.Interacting:
                    return HazardTargetOutcome.BlockedByInteractionGrace;
                default:
                    return HazardTargetOutcome.Applied;
            }
        }

        private static ulong MixByte(ulong hash, byte value)
        {
            unchecked
            {
                hash ^= value;
                return hash * FnvPrime64;
            }
        }

        private static ulong MixUInt64(ulong hash, ulong value)
        {
            for (int i = 0; i < 8; i++)
            {
                hash = MixByte(hash, (byte)((value >> (i * 8)) & 0xFFUL));
            }

            return hash;
        }

        private static ulong MixString(ulong hash, string value)
        {
            for (int i = 0; i < value.Length; i++)
            {
                char ch = value[i];
                hash = MixByte(hash, (byte)(ch & 0xFF));
                hash = MixByte(hash, (byte)((ch >> 8) & 0xFF));
            }

            return hash;
        }
    }
}
