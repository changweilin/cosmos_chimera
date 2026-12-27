using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Cosmimera.Core.Contracts;

namespace Cosmimera.Net.Api
{
    /// <summary>Phase of a deterministic dungeon hazard cycle aligned with WorldGen.HazardCyclePhase (P3-62, P3-51).</summary>
    /// <remarks>Pre: none. Post: stable wire enum values 0..4. Side effects: none.</remarks>
    public enum DungeonHazardPhase
    {
        /// <summary>Hazard is dormant between cycles.</summary>
        Idle = 0,

        /// <summary>Hazard is telegraphing location, direction, and timing before activation.</summary>
        Telegraph = 1,

        /// <summary>Hazard is actively applying hits, flows, or mechanical impacts.</summary>
        Trigger = 2,

        /// <summary>Hazard is cooling down or resetting back to a safe traversable state.</summary>
        Recover = 3,

        /// <summary>Hazard was deferred for reachability protection and will re-telegraph next.</summary>
        Deferred = 4,
    }

    /// <summary>Outcome of validating or applying a dungeon sync snapshot or incremental diff packet (P3-62).</summary>
    /// <remarks>Pre: none. Post: stable enum values 0..6. Side effects: none.</remarks>
    public enum DungeonSyncApplyStatus
    {
        /// <summary>Payload or diff applied cleanly and matched the authoritative state hash.</summary>
        Applied = 0,

        /// <summary>Diff was already reflected at or before the current sequence; ignored idempotently.</summary>
        AlreadyAppliedIdempotent = 1,

        /// <summary>Sequence gap detected; caller must request a full snapshot resync.</summary>
        SequenceGapRequiresResync = 2,

        /// <summary>Recomputed state hash did not match expected hash; state was rolled back atomically.</summary>
        HashMismatchRolledBack = 3,

        /// <summary>Codec version, generator version, or planet seed mismatched the session baseline.</summary>
        VersionMismatchRejected = 4,

        /// <summary>Binary or structural payload validation failed.</summary>
        InvalidPayload = 5,

        /// <summary>Destruction or blocker mutation would sever the sole reachable route.</summary>
        PermanentBlockRejected = 6,
    }

    /// <summary>Immutable authoritative state of a destructible dungeon element (P3-62).</summary>
    /// <remarks>
    /// Pre: elementId non-empty; destroyedAtTick &gt;= -1.
    /// Post: immutable value with zero floating-point fields.
    /// Side effects: none.
    /// </remarks>
    public readonly struct DungeonDestructibleState : IEquatable<DungeonDestructibleState>
    {
        /// <summary>Creates a validated destructible element state.</summary>
        /// <remarks>
        /// Pre: elementId non-whitespace; destroyedAtTick &gt;= -1.
        /// Post: ElementId is trimmed; DestroyedAtTick is -1 when intact and &gt;= 0 when destroyed.
        /// Side effects: none.
        /// </remarks>
        public DungeonDestructibleState(
            string elementId,
            bool isDestroyed,
            bool isPermanentBlocker,
            bool replacesWithOpenPassage,
            long destroyedAtTick)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(elementId), "elementId must be non-empty");
            Contract.Requires(destroyedAtTick >= -1L, "destroyedAtTick must be >= -1");

            ElementId = elementId.Trim();
            IsDestroyed = isDestroyed;
            IsPermanentBlocker = isPermanentBlocker;
            ReplacesWithOpenPassage = replacesWithOpenPassage;
            DestroyedAtTick = isDestroyed ? Math.Max(0L, destroyedAtTick) : -1L;
        }

        /// <summary>Canonical stable identifier of the destructible object inside the room.</summary>
        /// <remarks>Pre: none. Post: trimmed non-empty string. Side effects: none.</remarks>
        public string ElementId { get; }

        /// <summary>True when the element has been destroyed by player or hazard action.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool IsDestroyed { get; }

        /// <summary>True when destroying this element creates permanent debris that may block a corridor.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool IsPermanentBlocker { get; }

        /// <summary>True when destroying this element opens a passage (e.g. breakable wall/door).</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool ReplacesWithOpenPassage { get; }

        /// <summary>Authoritative server tick when destroyed, or -1 if intact.</summary>
        /// <remarks>Pre: none. Post: -1 if intact, &gt;= 0 if destroyed. Side effects: none.</remarks>
        public long DestroyedAtTick { get; }

        /// <summary>Compares two destructible states for exact value equality.</summary>
        /// <remarks>Pre: none. Post: ordinal comparison on ElementId plus field equality. Side effects: none.</remarks>
        public bool Equals(DungeonDestructibleState other)
        {
            return string.Equals(ElementId, other.ElementId, StringComparison.Ordinal) &&
                   IsDestroyed == other.IsDestroyed &&
                   IsPermanentBlocker == other.IsPermanentBlocker &&
                   ReplacesWithOpenPassage == other.ReplacesWithOpenPassage &&
                   DestroyedAtTick == other.DestroyedAtTick;
        }

        /// <summary>Compares against an arbitrary object.</summary>
        /// <remarks>Pre: none. Post: true iff object is an equal DungeonDestructibleState. Side effects: none.</remarks>
        public override bool Equals(object obj) => obj is DungeonDestructibleState other && Equals(other);

        /// <summary>Computes a deterministic hash code for this state.</summary>
        /// <remarks>Pre: none. Post: ordinal hash combined with field values. Side effects: none.</remarks>
        public override int GetHashCode()
        {
            unchecked
            {
                int hash = StringComparer.Ordinal.GetHashCode(ElementId ?? string.Empty);
                hash = (hash * 397) ^ (IsDestroyed ? 1 : 0);
                hash = (hash * 397) ^ (IsPermanentBlocker ? 1 : 0);
                hash = (hash * 397) ^ (ReplacesWithOpenPassage ? 1 : 0);
                hash = (hash * 397) ^ DestroyedAtTick.GetHashCode();
                return hash;
            }
        }
    }

    /// <summary>Immutable authoritative timer state of a repeating dungeon hazard (P3-62).</summary>
    /// <remarks>
    /// Pre: all durations &gt;= 0; sum of durations &gt;= 1 ms; remainingPhaseMs &gt;= 0.
    /// Post: immutable integer-millisecond timer suitable for O(1) reconnect reconciliation.
    /// Side effects: none.
    /// </remarks>
    public readonly struct DungeonHazardTimerState : IEquatable<DungeonHazardTimerState>
    {
        /// <summary>Creates a validated authoritative hazard timer state.</summary>
        /// <remarks>
        /// Pre: hazardId non-whitespace; phase defined; durations &gt;= 0 with total cycle &gt;= 1 ms; remainingPhaseMs &gt;= 0; deferCount &gt;= 0; lastUpdatedTick &gt;= 0.
        /// Post: RemainingPhaseMs clamped to [0, currentPhaseDurationMs] when not Deferred.
        /// Side effects: none.
        /// </remarks>
        public DungeonHazardTimerState(
            string hazardId,
            DungeonHazardPhase phase,
            int idleDurationMs,
            int telegraphDurationMs,
            int triggerDurationMs,
            int recoverDurationMs,
            int remainingPhaseMs,
            int deferCount,
            long lastUpdatedTick)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(hazardId), "hazardId must be non-empty");
            Contract.Requires(Enum.IsDefined(typeof(DungeonHazardPhase), phase), "phase must be defined");
            Contract.Requires(idleDurationMs >= 0, "idleDurationMs must be >= 0");
            Contract.Requires(telegraphDurationMs >= 0, "telegraphDurationMs must be >= 0");
            Contract.Requires(triggerDurationMs >= 0, "triggerDurationMs must be >= 0");
            Contract.Requires(recoverDurationMs >= 0, "recoverDurationMs must be >= 0");
            Contract.Requires((long)idleDurationMs + telegraphDurationMs + triggerDurationMs + recoverDurationMs >= 1L,
                "total cycle duration must be >= 1 ms");
            Contract.Requires(remainingPhaseMs >= 0, "remainingPhaseMs must be >= 0");
            Contract.Requires(deferCount >= 0, "deferCount must be >= 0");
            Contract.Requires(lastUpdatedTick >= 0L, "lastUpdatedTick must be >= 0");

            HazardId = hazardId.Trim();
            Phase = phase;
            IdleDurationMs = idleDurationMs;
            TelegraphDurationMs = telegraphDurationMs;
            TriggerDurationMs = triggerDurationMs;
            RecoverDurationMs = recoverDurationMs;
            RemainingPhaseMs = remainingPhaseMs;
            DeferCount = deferCount;
            LastUpdatedTick = lastUpdatedTick;
        }

        /// <summary>Canonical hazard identifier inside the dungeon room.</summary>
        /// <remarks>Pre: none. Post: trimmed non-empty string. Side effects: none.</remarks>
        public string HazardId { get; }

        /// <summary>Current cycle phase.</summary>
        /// <remarks>Pre: none. Post: defined enum value. Side effects: none.</remarks>
        public DungeonHazardPhase Phase { get; }

        /// <summary>Idle phase duration in milliseconds.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int IdleDurationMs { get; }

        /// <summary>Telegraph warning phase duration in milliseconds.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int TelegraphDurationMs { get; }

        /// <summary>Active trigger phase duration in milliseconds.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int TriggerDurationMs { get; }

        /// <summary>Recovery/cooldown phase duration in milliseconds.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int RecoverDurationMs { get; }

        /// <summary>Remaining time in the current phase in milliseconds.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int RemainingPhaseMs { get; }

        /// <summary>Cumulative count of reachability deferrals applied to this hazard.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int DeferCount { get; }

        /// <summary>Authoritative server tick when this timer state was last reconciled.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public long LastUpdatedTick { get; }

        /// <summary>Total full cycle duration across Idle, Telegraph, Trigger, and Recover (ms).</summary>
        /// <remarks>Pre: none. Post: &gt;= 1. Side effects: none.</remarks>
        public long TotalCycleDurationMs =>
            (long)IdleDurationMs + TelegraphDurationMs + TriggerDurationMs + RecoverDurationMs;

        /// <summary>Compares two hazard timer states for exact equality.</summary>
        /// <remarks>Pre: none. Post: exact field equality. Side effects: none.</remarks>
        public bool Equals(DungeonHazardTimerState other)
        {
            return string.Equals(HazardId, other.HazardId, StringComparison.Ordinal) &&
                   Phase == other.Phase &&
                   IdleDurationMs == other.IdleDurationMs &&
                   TelegraphDurationMs == other.TelegraphDurationMs &&
                   TriggerDurationMs == other.TriggerDurationMs &&
                   RecoverDurationMs == other.RecoverDurationMs &&
                   RemainingPhaseMs == other.RemainingPhaseMs &&
                   DeferCount == other.DeferCount &&
                   LastUpdatedTick == other.LastUpdatedTick;
        }

        /// <summary>Compares against an arbitrary object.</summary>
        /// <remarks>Pre: none. Post: true iff object is an equal DungeonHazardTimerState. Side effects: none.</remarks>
        public override bool Equals(object obj) => obj is DungeonHazardTimerState other && Equals(other);

        /// <summary>Computes a deterministic hash code for this timer state.</summary>
        /// <remarks>Pre: none. Post: combined field hash. Side effects: none.</remarks>
        public override int GetHashCode()
        {
            unchecked
            {
                int hash = StringComparer.Ordinal.GetHashCode(HazardId ?? string.Empty);
                hash = (hash * 397) ^ (int)Phase;
                hash = (hash * 397) ^ IdleDurationMs;
                hash = (hash * 397) ^ TelegraphDurationMs;
                hash = (hash * 397) ^ TriggerDurationMs;
                hash = (hash * 397) ^ RecoverDurationMs;
                hash = (hash * 397) ^ RemainingPhaseMs;
                hash = (hash * 397) ^ DeferCount;
                hash = (hash * 397) ^ LastUpdatedTick.GetHashCode();
                return hash;
            }
        }
    }

    /// <summary>Immutable authoritative state of a dungeon switch, gate relay, or power node (P3-62).</summary>
    /// <remarks>Pre: switchId non-empty; activatedAtTick &gt;= -1. Post: immutable value. Side effects: none.</remarks>
    public readonly struct DungeonSwitchState : IEquatable<DungeonSwitchState>
    {
        /// <summary>Creates a validated dungeon switch state.</summary>
        /// <remarks>
        /// Pre: switchId non-whitespace; activatedAtTick &gt;= -1.
        /// Post: SwitchId trimmed; ActivatedAtTick is -1 when inactive and &gt;= 0 when activated.
        /// Side effects: none.
        /// </remarks>
        public DungeonSwitchState(string switchId, bool isActivated, bool isPowered, long activatedAtTick)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(switchId), "switchId must be non-empty");
            Contract.Requires(activatedAtTick >= -1L, "activatedAtTick must be >= -1");

            SwitchId = switchId.Trim();
            IsActivated = isActivated;
            IsPowered = isPowered;
            ActivatedAtTick = isActivated ? Math.Max(0L, activatedAtTick) : -1L;
        }

        /// <summary>Canonical switch identifier inside the dungeon room.</summary>
        /// <remarks>Pre: none. Post: trimmed non-empty string. Side effects: none.</remarks>
        public string SwitchId { get; }

        /// <summary>True when the switch has been toggled active.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool IsActivated { get; }

        /// <summary>True when the switch currently receives power.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool IsPowered { get; }

        /// <summary>Server tick when the switch was activated, or -1 if inactive.</summary>
        /// <remarks>Pre: none. Post: -1 if inactive, &gt;= 0 if active. Side effects: none.</remarks>
        public long ActivatedAtTick { get; }

        /// <summary>Compares two switch states for exact equality.</summary>
        /// <remarks>Pre: none. Post: exact field equality. Side effects: none.</remarks>
        public bool Equals(DungeonSwitchState other)
        {
            return string.Equals(SwitchId, other.SwitchId, StringComparison.Ordinal) &&
                   IsActivated == other.IsActivated &&
                   IsPowered == other.IsPowered &&
                   ActivatedAtTick == other.ActivatedAtTick;
        }

        /// <summary>Compares against an arbitrary object.</summary>
        /// <remarks>Pre: none. Post: true iff object is an equal DungeonSwitchState. Side effects: none.</remarks>
        public override bool Equals(object obj) => obj is DungeonSwitchState other && Equals(other);

        /// <summary>Computes a deterministic hash code for this switch state.</summary>
        /// <remarks>Pre: none. Post: combined field hash. Side effects: none.</remarks>
        public override int GetHashCode()
        {
            unchecked
            {
                int hash = StringComparer.Ordinal.GetHashCode(SwitchId ?? string.Empty);
                hash = (hash * 397) ^ (IsActivated ? 1 : 0);
                hash = (hash * 397) ^ (IsPowered ? 1 : 0);
                hash = (hash * 397) ^ ActivatedAtTick.GetHashCode();
                return hash;
            }
        }
    }

    /// <summary>
    /// Immutable authoritative active dungeon warning target, footprint, timing, depth cue,
    /// and refuge direction synchronized from host to all remote peers (P3-63).
    /// </summary>
    /// <remarks>
    /// Pre: hazardId non-whitespace; roomIndex &gt;= 0; non-zero target micro vector; radiusMm &gt; 0;
    ///      leadDurationMs &gt; 0; triggerAtServerTimeMs &gt;= 0; endAtServerTimeMs &gt;= triggerAtServerTimeMs;
    ///      depthCueSign in -1..1; non-zero refuge micro vector when hasRefuge is true; lastUpdatedTick &gt;= 0.
    /// Post: immutable value with zero floating-point fields; refuge vector zeroed when hasRefuge is false.
    /// Side effects: none.
    /// </remarks>
    public readonly struct DungeonHazardWarningState : IEquatable<DungeonHazardWarningState>
    {
        /// <summary>Creates a validated authoritative hazard warning state.</summary>
        /// <remarks>
        /// Pre: hazardId non-whitespace; roomIndex &gt;= 0; target micro vector non-zero; radiusMm &gt; 0;
        ///      leadDurationMs &gt; 0; triggerAtServerTimeMs &gt;= 0; endAtServerTimeMs &gt;= triggerAtServerTimeMs;
        ///      depthCueSign in -1..1; refuge micro vector non-zero when hasRefuge; lastUpdatedTick &gt;= 0.
        /// Post: HazardId trimmed; refuge coordinates forced to 0 when !hasRefuge.
        /// Side effects: none.
        /// </remarks>
        public DungeonHazardWarningState(
            string hazardId,
            int roomIndex,
            int targetDirXMicro,
            int targetDirYMicro,
            int targetDirZMicro,
            int radiusMm,
            int leadDurationMs,
            long triggerAtServerTimeMs,
            long endAtServerTimeMs,
            bool isSafe,
            int depthCueSign,
            bool hasRefuge,
            int refugeDirXMicro,
            int refugeDirYMicro,
            int refugeDirZMicro,
            long lastUpdatedTick)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(hazardId), "hazardId must be non-empty");
            Contract.Requires(roomIndex >= 0, "roomIndex must be >= 0");
            long targetNormSq = (long)targetDirXMicro * targetDirXMicro +
                                (long)targetDirYMicro * targetDirYMicro +
                                (long)targetDirZMicro * targetDirZMicro;
            Contract.Requires(targetNormSq > 0L, "target direction must be non-zero");
            Contract.Requires(radiusMm > 0, "radiusMm must be > 0");
            Contract.Requires(leadDurationMs > 0, "leadDurationMs must be > 0");
            Contract.Requires(triggerAtServerTimeMs >= 0L, "triggerAtServerTimeMs must be >= 0");
            Contract.Requires(endAtServerTimeMs >= triggerAtServerTimeMs, "endAtServerTimeMs must be >= triggerAtServerTimeMs");
            Contract.Requires(depthCueSign >= -1 && depthCueSign <= 1, "depthCueSign must be in -1..1");
            if (hasRefuge)
            {
                long refugeNormSq = (long)refugeDirXMicro * refugeDirXMicro +
                                    (long)refugeDirYMicro * refugeDirYMicro +
                                    (long)refugeDirZMicro * refugeDirZMicro;
                Contract.Requires(refugeNormSq > 0L, "refuge direction must be non-zero when hasRefuge is true");
            }

            Contract.Requires(lastUpdatedTick >= 0L, "lastUpdatedTick must be >= 0");

            HazardId = hazardId.Trim();
            RoomIndex = roomIndex;
            TargetDirXMicro = targetDirXMicro;
            TargetDirYMicro = targetDirYMicro;
            TargetDirZMicro = targetDirZMicro;
            RadiusMm = radiusMm;
            LeadDurationMs = leadDurationMs;
            TriggerAtServerTimeMs = triggerAtServerTimeMs;
            EndAtServerTimeMs = endAtServerTimeMs;
            IsSafe = isSafe;
            DepthCueSign = depthCueSign;
            HasRefuge = hasRefuge;
            RefugeDirXMicro = hasRefuge ? refugeDirXMicro : 0;
            RefugeDirYMicro = hasRefuge ? refugeDirYMicro : 0;
            RefugeDirZMicro = hasRefuge ? refugeDirZMicro : 0;
            LastUpdatedTick = lastUpdatedTick;
        }

        /// <summary>Canonical hazard identifier owning this warning.</summary>
        /// <remarks>Pre: none. Post: trimmed non-empty string. Side effects: none.</remarks>
        public string HazardId { get; }

        /// <summary>Zero-based room index containing the warning.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int RoomIndex { get; }

        /// <summary>Target unit-sphere direction X component scaled by 1,000,000.</summary>
        /// <remarks>Pre: none. Post: integer micro-unit. Side effects: none.</remarks>
        public int TargetDirXMicro { get; }

        /// <summary>Target unit-sphere direction Y component scaled by 1,000,000.</summary>
        /// <remarks>Pre: none. Post: integer micro-unit. Side effects: none.</remarks>
        public int TargetDirYMicro { get; }

        /// <summary>Target unit-sphere direction Z component scaled by 1,000,000.</summary>
        /// <remarks>Pre: none. Post: integer micro-unit. Side effects: none.</remarks>
        public int TargetDirZMicro { get; }

        /// <summary>Ground warning radius in millimeters.</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public int RadiusMm { get; }

        /// <summary>Telegraph lead duration in milliseconds.</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public int LeadDurationMs { get; }

        /// <summary>Authoritative server timestamp when the hazard triggers (ms).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public long TriggerAtServerTimeMs { get; }

        /// <summary>Authoritative server timestamp when the hazard ends (ms).</summary>
        /// <remarks>Pre: none. Post: &gt;= TriggerAtServerTimeMs. Side effects: none.</remarks>
        public long EndAtServerTimeMs { get; }

        /// <summary>True when the warning footprint is currently neutralized/safe.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool IsSafe { get; }

        /// <summary>Vertical depth cue sign for 3D deep-sea currents (-1 down, 0 none, +1 up).</summary>
        /// <remarks>Pre: none. Post: in -1..1. Side effects: none.</remarks>
        public int DepthCueSign { get; }

        /// <summary>True when a reachable safe refuge direction is attached.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool HasRefuge { get; }

        /// <summary>Refuge unit-sphere direction X component scaled by 1,000,000 (0 when !HasRefuge).</summary>
        /// <remarks>Pre: none. Post: integer micro-unit. Side effects: none.</remarks>
        public int RefugeDirXMicro { get; }

        /// <summary>Refuge unit-sphere direction Y component scaled by 1,000,000 (0 when !HasRefuge).</summary>
        /// <remarks>Pre: none. Post: integer micro-unit. Side effects: none.</remarks>
        public int RefugeDirYMicro { get; }

        /// <summary>Refuge unit-sphere direction Z component scaled by 1,000,000 (0 when !HasRefuge).</summary>
        /// <remarks>Pre: none. Post: integer micro-unit. Side effects: none.</remarks>
        public int RefugeDirZMicro { get; }

        /// <summary>Authoritative server tick when this warning was last updated.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public long LastUpdatedTick { get; }

        /// <summary>Compares all semantic warning fields ignoring <see cref="LastUpdatedTick"/>.</summary>
        /// <remarks>Pre: none. Post: true iff all non-tick fields match exactly. Side effects: none.</remarks>
        public bool SemanticEquals(in DungeonHazardWarningState other)
        {
            return string.Equals(HazardId, other.HazardId, StringComparison.Ordinal) &&
                   RoomIndex == other.RoomIndex &&
                   TargetDirXMicro == other.TargetDirXMicro &&
                   TargetDirYMicro == other.TargetDirYMicro &&
                   TargetDirZMicro == other.TargetDirZMicro &&
                   RadiusMm == other.RadiusMm &&
                   LeadDurationMs == other.LeadDurationMs &&
                   TriggerAtServerTimeMs == other.TriggerAtServerTimeMs &&
                   EndAtServerTimeMs == other.EndAtServerTimeMs &&
                   IsSafe == other.IsSafe &&
                   DepthCueSign == other.DepthCueSign &&
                   HasRefuge == other.HasRefuge &&
                   RefugeDirXMicro == other.RefugeDirXMicro &&
                   RefugeDirYMicro == other.RefugeDirYMicro &&
                   RefugeDirZMicro == other.RefugeDirZMicro;
        }

        /// <summary>Compares two warning states for exact value equality.</summary>
        /// <remarks>Pre: none. Post: SemanticEquals and matching LastUpdatedTick. Side effects: none.</remarks>
        public bool Equals(DungeonHazardWarningState other) =>
            SemanticEquals(other) && LastUpdatedTick == other.LastUpdatedTick;

        /// <summary>Compares against an arbitrary object.</summary>
        /// <remarks>Pre: none. Post: true iff object is an equal DungeonHazardWarningState. Side effects: none.</remarks>
        public override bool Equals(object obj) => obj is DungeonHazardWarningState other && Equals(other);

        /// <summary>Computes a deterministic hash code for this warning state.</summary>
        /// <remarks>Pre: none. Post: combined field hash. Side effects: none.</remarks>
        public override int GetHashCode()
        {
            unchecked
            {
                int hash = StringComparer.Ordinal.GetHashCode(HazardId ?? string.Empty);
                hash = (hash * 397) ^ RoomIndex;
                hash = (hash * 397) ^ TargetDirXMicro;
                hash = (hash * 397) ^ TargetDirYMicro;
                hash = (hash * 397) ^ TargetDirZMicro;
                hash = (hash * 397) ^ RadiusMm;
                hash = (hash * 397) ^ LeadDurationMs;
                hash = (hash * 397) ^ TriggerAtServerTimeMs.GetHashCode();
                hash = (hash * 397) ^ EndAtServerTimeMs.GetHashCode();
                hash = (hash * 397) ^ (IsSafe ? 1 : 0);
                hash = (hash * 397) ^ DepthCueSign;
                hash = (hash * 397) ^ (HasRefuge ? 1 : 0);
                hash = (hash * 397) ^ RefugeDirXMicro;
                hash = (hash * 397) ^ RefugeDirYMicro;
                hash = (hash * 397) ^ RefugeDirZMicro;
                hash = (hash * 397) ^ LastUpdatedTick.GetHashCode();
                return hash;
            }
        }
    }

    /// <summary>Canonical full authoritative dungeon room sync snapshot (P3-62).</summary>
    /// <remarks>
    /// Pre: ids non-empty; ticks/sequence/timeMs &gt;= 0.
    /// Post: collections are sorted canonically by ordinal id; StateHash is deterministic and insertion-order independent.
    /// Side effects: none.
    /// </remarks>
    public sealed class DungeonSyncSnapshot
    {
        private readonly DungeonDestructibleState[] _destructibles;
        private readonly DungeonHazardTimerState[] _hazards;
        private readonly DungeonSwitchState[] _switches;
        private readonly DungeonHazardWarningState[] _warnings;

        /// <summary>Creates an immutable canonical dungeon sync snapshot and computes its StateHash.</summary>
        /// <remarks>
        /// Pre: codecVersion &gt;= 1; generatorVersion &gt;= 1; dungeonId and roomId non-empty; serverTick, sequence, serverTimeMs &gt;= 0.
        /// Post: arrays defensively copied and sorted by ordinal id; StateHash matches ComputeStateHash.
        /// Side effects: none.
        /// </remarks>
        public DungeonSyncSnapshot(
            int codecVersion,
            int generatorVersion,
            ulong planetSeed,
            string dungeonId,
            string roomId,
            long serverTick,
            long sequence,
            long serverTimeMs,
            IReadOnlyList<DungeonDestructibleState> destructibles,
            IReadOnlyList<DungeonHazardTimerState> hazards,
            IReadOnlyList<DungeonSwitchState> switches,
            IReadOnlyList<DungeonHazardWarningState> warnings = null)
        {
            Contract.Requires(codecVersion >= 1, "codecVersion must be >= 1");
            Contract.Requires(generatorVersion >= 1, "generatorVersion must be >= 1");
            Contract.Requires(!string.IsNullOrWhiteSpace(dungeonId), "dungeonId must be non-empty");
            Contract.Requires(!string.IsNullOrWhiteSpace(roomId), "roomId must be non-empty");
            Contract.Requires(serverTick >= 0L, "serverTick must be >= 0");
            Contract.Requires(sequence >= 0L, "sequence must be >= 0");
            Contract.Requires(serverTimeMs >= 0L, "serverTimeMs must be >= 0");

            CodecVersion = codecVersion;
            GeneratorVersion = generatorVersion;
            PlanetSeed = planetSeed;
            DungeonId = dungeonId.Trim();
            RoomId = roomId.Trim();
            ServerTick = serverTick;
            Sequence = sequence;
            ServerTimeMs = serverTimeMs;

            _destructibles = SortDestructibles(destructibles);
            _hazards = SortHazards(hazards);
            _switches = SortSwitches(switches);
            _warnings = SortWarnings(warnings);
            StateHash = DungeonSyncDataRules.ComputeSnapshotHash(this);
        }

        /// <summary>Binary codec schema version used to serialize this snapshot.</summary>
        /// <remarks>Pre: none. Post: &gt;= 1. Side effects: none.</remarks>
        public int CodecVersion { get; }

        /// <summary>World/dungeon generator version matching multiplayer join validation.</summary>
        /// <remarks>Pre: none. Post: &gt;= 1. Side effects: none.</remarks>
        public int GeneratorVersion { get; }

        /// <summary>Authoritative session planet seed.</summary>
        /// <remarks>Pre: none. Post: immutable ulong. Side effects: none.</remarks>
        public ulong PlanetSeed { get; }

        /// <summary>Canonical dungeon identifier.</summary>
        /// <remarks>Pre: none. Post: trimmed non-empty string. Side effects: none.</remarks>
        public string DungeonId { get; }

        /// <summary>Canonical room identifier within the dungeon.</summary>
        /// <remarks>Pre: none. Post: trimmed non-empty string. Side effects: none.</remarks>
        public string RoomId { get; }

        /// <summary>Authoritative server simulation tick when snapshot was captured.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public long ServerTick { get; }

        /// <summary>Monotonic authoritative state sequence number.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public long Sequence { get; }

        /// <summary>Authoritative server simulation clock in milliseconds.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public long ServerTimeMs { get; }

        /// <summary>Canonically sorted destructible states.</summary>
        /// <remarks>Pre: none. Post: non-null read-only view sorted by ElementId. Side effects: none.</remarks>
        public IReadOnlyList<DungeonDestructibleState> Destructibles => _destructibles;

        /// <summary>Canonically sorted hazard timer states.</summary>
        /// <remarks>Pre: none. Post: non-null read-only view sorted by HazardId. Side effects: none.</remarks>
        public IReadOnlyList<DungeonHazardTimerState> Hazards => _hazards;

        /// <summary>Canonically sorted switch states.</summary>
        /// <remarks>Pre: none. Post: non-null read-only view sorted by SwitchId. Side effects: none.</remarks>
        public IReadOnlyList<DungeonSwitchState> Switches => _switches;

        /// <summary>Canonically sorted active hazard warning states (P3-63).</summary>
        /// <remarks>Pre: none. Post: non-null read-only view sorted by HazardId. Side effects: none.</remarks>
        public IReadOnlyList<DungeonHazardWarningState> Warnings => _warnings;

        /// <summary>Canonical 16-character lowercase hex FNV-1a 64-bit digest of this snapshot.</summary>
        /// <remarks>Pre: none. Post: deterministic 16-char lowercase hex string. Side effects: none.</remarks>
        public string StateHash { get; }

        private static DungeonDestructibleState[] SortDestructibles(IReadOnlyList<DungeonDestructibleState> input)
        {
            if (input == null || input.Count == 0)
            {
                return Array.Empty<DungeonDestructibleState>();
            }

            var copy = new DungeonDestructibleState[input.Count];
            for (int i = 0; i < input.Count; i++)
            {
                copy[i] = input[i];
            }

            Array.Sort(copy, (a, b) => string.CompareOrdinal(a.ElementId, b.ElementId));
            for (int i = 1; i < copy.Length; i++)
            {
                Contract.Requires(!string.Equals(copy[i - 1].ElementId, copy[i].ElementId, StringComparison.Ordinal), "duplicate destructible ElementId");
            }

            return copy;
        }

        private static DungeonHazardTimerState[] SortHazards(IReadOnlyList<DungeonHazardTimerState> input)
        {
            if (input == null || input.Count == 0)
            {
                return Array.Empty<DungeonHazardTimerState>();
            }

            var copy = new DungeonHazardTimerState[input.Count];
            for (int i = 0; i < input.Count; i++)
            {
                copy[i] = input[i];
            }

            Array.Sort(copy, (a, b) => string.CompareOrdinal(a.HazardId, b.HazardId));
            for (int i = 1; i < copy.Length; i++)
            {
                Contract.Requires(!string.Equals(copy[i - 1].HazardId, copy[i].HazardId, StringComparison.Ordinal), "duplicate hazard HazardId");
            }

            return copy;
        }

        private static DungeonSwitchState[] SortSwitches(IReadOnlyList<DungeonSwitchState> input)
        {
            if (input == null || input.Count == 0)
            {
                return Array.Empty<DungeonSwitchState>();
            }

            var copy = new DungeonSwitchState[input.Count];
            for (int i = 0; i < input.Count; i++)
            {
                copy[i] = input[i];
            }

            Array.Sort(copy, (a, b) => string.CompareOrdinal(a.SwitchId, b.SwitchId));
            for (int i = 1; i < copy.Length; i++)
            {
                Contract.Requires(!string.Equals(copy[i - 1].SwitchId, copy[i].SwitchId, StringComparison.Ordinal), "duplicate switch SwitchId");
            }

            return copy;
        }

        private static DungeonHazardWarningState[] SortWarnings(IReadOnlyList<DungeonHazardWarningState> input)
        {
            if (input == null || input.Count == 0)
            {
                return Array.Empty<DungeonHazardWarningState>();
            }

            var copy = new DungeonHazardWarningState[input.Count];
            for (int i = 0; i < input.Count; i++)
            {
                copy[i] = input[i];
            }

            Array.Sort(copy, (a, b) => string.CompareOrdinal(a.HazardId, b.HazardId));
            for (int i = 1; i < copy.Length; i++)
            {
                Contract.Requires(!string.Equals(copy[i - 1].HazardId, copy[i].HazardId, StringComparison.Ordinal), "duplicate warning HazardId");
            }

            return copy;
        }
    }

    /// <summary>Incremental diff packet advancing a dungeon room snapshot from BaseSequence to TargetSequence (P3-62).</summary>
    /// <remarks>Pre: targetSequence &gt;= baseSequence &gt;= 0. Post: immutable delta packet with expected target hash. Side effects: none.</remarks>
    public sealed class DungeonSyncDiff
    {
        private readonly DungeonDestructibleState[] _updatedDestructibles;
        private readonly DungeonHazardTimerState[] _updatedHazards;
        private readonly DungeonSwitchState[] _updatedSwitches;
        private readonly DungeonHazardWarningState[] _updatedWarnings;
        private readonly string[] _clearedWarningHazardIds;

        /// <summary>Creates a validated incremental dungeon sync diff packet.</summary>
        /// <remarks>
        /// Pre: codecVersion &gt;= 1; generatorVersion &gt;= 1; dungeonId and roomId non-empty; baseSequence &gt;= 0; targetSequence &gt;= baseSequence; expectedTargetHash non-empty.
        /// Post: arrays defensively copied and canonically sorted by ordinal id.
        /// Side effects: none.
        /// </remarks>
        public DungeonSyncDiff(
            int codecVersion,
            int generatorVersion,
            ulong planetSeed,
            string dungeonId,
            string roomId,
            long baseSequence,
            long targetSequence,
            long serverTick,
            long serverTimeMs,
            string expectedTargetHash,
            IReadOnlyList<DungeonDestructibleState> updatedDestructibles,
            IReadOnlyList<DungeonHazardTimerState> updatedHazards,
            IReadOnlyList<DungeonSwitchState> updatedSwitches,
            IReadOnlyList<DungeonHazardWarningState> updatedWarnings = null,
            IReadOnlyList<string> clearedWarningHazardIds = null)
        {
            Contract.Requires(codecVersion >= 1, "codecVersion must be >= 1");
            Contract.Requires(generatorVersion >= 1, "generatorVersion must be >= 1");
            Contract.Requires(!string.IsNullOrWhiteSpace(dungeonId), "dungeonId must be non-empty");
            Contract.Requires(!string.IsNullOrWhiteSpace(roomId), "roomId must be non-empty");
            Contract.Requires(baseSequence >= 0L, "baseSequence must be >= 0");
            Contract.Requires(targetSequence >= baseSequence, "targetSequence must be >= baseSequence");
            Contract.Requires(serverTick >= 0L, "serverTick must be >= 0");
            Contract.Requires(serverTimeMs >= 0L, "serverTimeMs must be >= 0");
            Contract.Requires(!string.IsNullOrWhiteSpace(expectedTargetHash), "expectedTargetHash must be non-empty");

            CodecVersion = codecVersion;
            GeneratorVersion = generatorVersion;
            PlanetSeed = planetSeed;
            DungeonId = dungeonId.Trim();
            RoomId = roomId.Trim();
            BaseSequence = baseSequence;
            TargetSequence = targetSequence;
            ServerTick = serverTick;
            ServerTimeMs = serverTimeMs;
            ExpectedTargetHash = expectedTargetHash.Trim().ToLowerInvariant();

            _updatedDestructibles = CopySort(updatedDestructibles, (a, b) => string.CompareOrdinal(a.ElementId, b.ElementId));
            _updatedHazards = CopySort(updatedHazards, (a, b) => string.CompareOrdinal(a.HazardId, b.HazardId));
            _updatedSwitches = CopySort(updatedSwitches, (a, b) => string.CompareOrdinal(a.SwitchId, b.SwitchId));
            _updatedWarnings = CopySort(updatedWarnings, (a, b) => string.CompareOrdinal(a.HazardId, b.HazardId));
            _clearedWarningHazardIds = CopySortIds(clearedWarningHazardIds);
        }

        /// <summary>Binary codec schema version.</summary>
        /// <remarks>Pre: none. Post: &gt;= 1. Side effects: none.</remarks>
        public int CodecVersion { get; }

        /// <summary>Generator version required to match receiver.</summary>
        /// <remarks>Pre: none. Post: &gt;= 1. Side effects: none.</remarks>
        public int GeneratorVersion { get; }

        /// <summary>Authoritative session planet seed.</summary>
        /// <remarks>Pre: none. Post: immutable ulong. Side effects: none.</remarks>
        public ulong PlanetSeed { get; }

        /// <summary>Target dungeon identifier.</summary>
        /// <remarks>Pre: none. Post: trimmed non-empty string. Side effects: none.</remarks>
        public string DungeonId { get; }

        /// <summary>Target room identifier.</summary>
        /// <remarks>Pre: none. Post: trimmed non-empty string. Side effects: none.</remarks>
        public string RoomId { get; }

        /// <summary>Sequence number of the snapshot this diff applies on top of.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public long BaseSequence { get; }

        /// <summary>Sequence number produced after applying this diff.</summary>
        /// <remarks>Pre: none. Post: &gt;= BaseSequence. Side effects: none.</remarks>
        public long TargetSequence { get; }

        /// <summary>Server simulation tick at target sequence.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public long ServerTick { get; }

        /// <summary>Server simulation time in milliseconds at target sequence.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public long ServerTimeMs { get; }

        /// <summary>Expected canonical 16-char lowercase hex hash after applying the diff.</summary>
        /// <remarks>Pre: none. Post: lowercase hex digest. Side effects: none.</remarks>
        public string ExpectedTargetHash { get; }

        /// <summary>Destructible elements inserted or updated by this diff.</summary>
        /// <remarks>Pre: none. Post: sorted read-only view. Side effects: none.</remarks>
        public IReadOnlyList<DungeonDestructibleState> UpdatedDestructibles => _updatedDestructibles;

        /// <summary>Hazard timers inserted or updated by this diff.</summary>
        /// <remarks>Pre: none. Post: sorted read-only view. Side effects: none.</remarks>
        public IReadOnlyList<DungeonHazardTimerState> UpdatedHazards => _updatedHazards;

        /// <summary>Switches inserted or updated by this diff.</summary>
        /// <remarks>Pre: none. Post: sorted read-only view. Side effects: none.</remarks>
        public IReadOnlyList<DungeonSwitchState> UpdatedSwitches => _updatedSwitches;

        /// <summary>Active hazard warnings inserted or updated by this diff (P3-63).</summary>
        /// <remarks>Pre: none. Post: sorted read-only view. Side effects: none.</remarks>
        public IReadOnlyList<DungeonHazardWarningState> UpdatedWarnings => _updatedWarnings;

        /// <summary>Hazard identifiers whose active warnings are cleared by this diff (P3-63).</summary>
        /// <remarks>Pre: none. Post: sorted unique non-empty ids. Side effects: none.</remarks>
        public IReadOnlyList<string> ClearedWarningHazardIds => _clearedWarningHazardIds;

        private static string[] CopySortIds(IReadOnlyList<string> input)
        {
            if (input == null || input.Count == 0)
            {
                return Array.Empty<string>();
            }

            var copy = new string[input.Count];
            for (int i = 0; i < input.Count; i++)
            {
                Contract.Requires(!string.IsNullOrWhiteSpace(input[i]), "cleared warning hazardId must be non-empty");
                copy[i] = input[i].Trim();
            }

            Array.Sort(copy, StringComparer.Ordinal);
            for (int i = 1; i < copy.Length; i++)
            {
                Contract.Requires(!string.Equals(copy[i - 1], copy[i], StringComparison.Ordinal), "duplicate cleared warning hazardId in diff");
            }

            return copy;
        }

        private static T[] CopySort<T>(IReadOnlyList<T> input, Comparison<T> comparison)
        {
            if (input == null || input.Count == 0)
            {
                return Array.Empty<T>();
            }

            var copy = new T[input.Count];
            for (int i = 0; i < input.Count; i++)
            {
                copy[i] = input[i];
            }

            Array.Sort(copy, comparison);
            for (int i = 1; i < copy.Length; i++)
            {
                Contract.Requires(comparison(copy[i - 1], copy[i]) != 0, "duplicate entry id in diff");
            }

            return copy;
        }
    }

    /// <summary>Unique idempotent key identifying one hazard hit event for duplicate-hit suppression (P3-62).</summary>
    /// <remarks>Pre: hazardId and actorId non-empty; cycleIndex &gt;= 0; tick &gt;= 0. Post: immutable value key. Side effects: none.</remarks>
    public readonly struct DungeonHitEventKey : IEquatable<DungeonHitEventKey>
    {
        /// <summary>Creates a validated hit event key.</summary>
        /// <remarks>
        /// Pre: hazardId and actorId non-whitespace; cycleIndex &gt;= 0; tick &gt;= 0.
        /// Post: trimmed identifiers stored with exact cycle and tick values.
        /// Side effects: none.
        /// </remarks>
        public DungeonHitEventKey(string hazardId, string actorId, int cycleIndex, long tick)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(hazardId), "hazardId must be non-empty");
            Contract.Requires(!string.IsNullOrWhiteSpace(actorId), "actorId must be non-empty");
            Contract.Requires(cycleIndex >= 0, "cycleIndex must be >= 0");
            Contract.Requires(tick >= 0L, "tick must be >= 0");

            HazardId = hazardId.Trim();
            ActorId = actorId.Trim();
            CycleIndex = cycleIndex;
            Tick = tick;
        }

        /// <summary>Hazard identifier that produced the hit.</summary>
        /// <remarks>Pre: none. Post: trimmed non-empty string. Side effects: none.</remarks>
        public string HazardId { get; }

        /// <summary>Target actor identifier receiving the hit.</summary>
        /// <remarks>Pre: none. Post: trimmed non-empty string. Side effects: none.</remarks>
        public string ActorId { get; }

        /// <summary>Monotonic cycle index of the hazard trigger.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int CycleIndex { get; }

        /// <summary>Authoritative server tick of the hit attempt.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public long Tick { get; }

        /// <summary>Compares two hit event keys for exact equality.</summary>
        /// <remarks>Pre: none. Post: ordinal comparison on ids plus exact cycle/tick. Side effects: none.</remarks>
        public bool Equals(DungeonHitEventKey other)
        {
            return string.Equals(HazardId, other.HazardId, StringComparison.Ordinal) &&
                   string.Equals(ActorId, other.ActorId, StringComparison.Ordinal) &&
                   CycleIndex == other.CycleIndex &&
                   Tick == other.Tick;
        }

        /// <summary>Compares against an arbitrary object.</summary>
        /// <remarks>Pre: none. Post: true iff object is an equal DungeonHitEventKey. Side effects: none.</remarks>
        public override bool Equals(object obj) => obj is DungeonHitEventKey other && Equals(other);

        /// <summary>Computes a deterministic hash code for this event key.</summary>
        /// <remarks>Pre: none. Post: combined ordinal/integer hash. Side effects: none.</remarks>
        public override int GetHashCode()
        {
            unchecked
            {
                int hash = StringComparer.Ordinal.GetHashCode(HazardId ?? string.Empty);
                hash = (hash * 397) ^ StringComparer.Ordinal.GetHashCode(ActorId ?? string.Empty);
                hash = (hash * 397) ^ CycleIndex;
                hash = (hash * 397) ^ Tick.GetHashCode();
                return hash;
            }
        }
    }

    /// <summary>
    /// Bounded deterministic duplicate-hit suppression ledger enforcing idempotent hit-event keys
    /// and per-(HazardId, ActorId) tick-window deduplication across reconnect replays (P3-62).
    /// </summary>
    /// <remarks>
    /// Pre: maxEntries &gt;= 1; dedupWindowTicks &gt;= 0.
    /// Post: accepts the first hit per unique key and outside the tick window; suppresses replays and duplicates.
    /// Side effects: updates bounded internal lookup tables on TryAccept.
    /// </remarks>
    public sealed class DungeonDuplicateHitLedger
    {
        private readonly struct HazardActorPairKey : IEquatable<HazardActorPairKey>
        {
            public readonly string HazardId;
            public readonly string ActorId;

            public HazardActorPairKey(string hazardId, string actorId)
            {
                HazardId = hazardId;
                ActorId = actorId;
            }

            public bool Equals(HazardActorPairKey other)
            {
                return string.Equals(HazardId, other.HazardId, StringComparison.Ordinal) &&
                    string.Equals(ActorId, other.ActorId, StringComparison.Ordinal);
            }

            public override bool Equals(object obj) => obj is HazardActorPairKey other && Equals(other);

            public override int GetHashCode()
            {
                unchecked
                {
                    int h = StringComparer.Ordinal.GetHashCode(HazardId ?? string.Empty);
                    return (h * 397) ^ StringComparer.Ordinal.GetHashCode(ActorId ?? string.Empty);
                }
            }
        }

        private readonly int _maxEntries;
        private readonly long _dedupWindowTicks;
        private readonly HashSet<DungeonHitEventKey> _seenKeys = new HashSet<DungeonHitEventKey>();
        private readonly Queue<DungeonHitEventKey> _keyOrder = new Queue<DungeonHitEventKey>();
        private readonly Dictionary<HazardActorPairKey, long> _lastHitTickByPair = new Dictionary<HazardActorPairKey, long>();

        /// <summary>Creates a bounded duplicate-hit ledger.</summary>
        /// <remarks>
        /// Pre: maxEntries &gt;= 1; dedupWindowTicks &gt;= 0.
        /// Post: empty ledger ready to validate hit events.
        /// Side effects: allocates internal collections.
        /// </remarks>
        public DungeonDuplicateHitLedger(int maxEntries = 512, long dedupWindowTicks = 6L)
        {
            Contract.Requires(maxEntries >= 1, "maxEntries must be >= 1");
            Contract.Requires(dedupWindowTicks >= 0L, "dedupWindowTicks must be >= 0");

            _maxEntries = maxEntries;
            _dedupWindowTicks = dedupWindowTicks;
        }

        /// <summary>Number of exact hit-event keys currently retained in the bounded ring.</summary>
        /// <remarks>Pre: none. Post: in [0, maxEntries]. Side effects: none.</remarks>
        public int RetainedKeyCount => _seenKeys.Count;

        /// <summary>Evaluates whether a hit event should be applied or suppressed as a duplicate.</summary>
        /// <remarks>
        /// Pre: key constructed with valid non-empty ids and non-negative cycle/tick.
        /// Post: returns true and records the key iff neither the exact key nor a recent hit inside dedupWindowTicks exists.
        /// Side effects: inserts key and updates last-hit tick when accepted; evicts oldest key when exceeding maxEntries.
        /// </remarks>
        public bool TryAccept(in DungeonHitEventKey key)
        {
            if (_seenKeys.Contains(key))
            {
                return false;
            }

            var pairKey = new HazardActorPairKey(key.HazardId, key.ActorId);
            if (_dedupWindowTicks > 0L && _lastHitTickByPair.TryGetValue(pairKey, out long lastTick))
            {
                long delta = key.Tick >= lastTick ? key.Tick - lastTick : lastTick - key.Tick;
                if (delta < _dedupWindowTicks)
                {
                    return false;
                }
            }

            while (_keyOrder.Count >= _maxEntries)
            {
                DungeonHitEventKey oldest = _keyOrder.Dequeue();
                _seenKeys.Remove(oldest);
                var oldestPair = new HazardActorPairKey(oldest.HazardId, oldest.ActorId);
                if (_lastHitTickByPair.TryGetValue(oldestPair, out long recordedTick) && recordedTick == oldest.Tick)
                {
                    _lastHitTickByPair.Remove(oldestPair);
                }
            }

            _seenKeys.Add(key);
            _keyOrder.Enqueue(key);
            if (!_lastHitTickByPair.TryGetValue(pairKey, out long prev) || key.Tick >= prev)
            {
                _lastHitTickByPair[pairKey] = key.Tick;
            }

            return true;
        }

        /// <summary>Clears all recorded hit keys and tick-window state (e.g. on pre-battle reload).</summary>
        /// <remarks>Pre: none. Post: RetainedKeyCount == 0. Side effects: clears internal collections.</remarks>
        public void Clear()
        {
            _seenKeys.Clear();
            _keyOrder.Clear();
            _lastHitTickByPair.Clear();
        }
    }

    /// <summary>Immutable directed/undirected room traversal edge used by permanent-block prevention checks (P3-62).</summary>
    /// <remarks>Pre: fromNodeId and toNodeId non-empty. Post: immutable edge with optional blocker element id. Side effects: none.</remarks>
    public readonly struct DungeonRouteEdge
    {
        /// <summary>Creates a route edge between two room/waypoint nodes.</summary>
        /// <remarks>
        /// Pre: fromNodeId and toNodeId non-whitespace.
        /// Post: optional blockerElementId normalized to empty string when null/whitespace.
        /// Side effects: none.
        /// </remarks>
        public DungeonRouteEdge(string fromNodeId, string toNodeId, string blockerElementId = null, bool bidirectional = true)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(fromNodeId), "fromNodeId must be non-empty");
            Contract.Requires(!string.IsNullOrWhiteSpace(toNodeId), "toNodeId must be non-empty");

            FromNodeId = fromNodeId.Trim();
            ToNodeId = toNodeId.Trim();
            BlockerElementId = string.IsNullOrWhiteSpace(blockerElementId) ? string.Empty : blockerElementId.Trim();
            Bidirectional = bidirectional;
        }

        /// <summary>Origin node identifier.</summary>
        /// <remarks>Pre: none. Post: trimmed non-empty string. Side effects: none.</remarks>
        public string FromNodeId { get; }

        /// <summary>Destination node identifier.</summary>
        /// <remarks>Pre: none. Post: trimmed non-empty string. Side effects: none.</remarks>
        public string ToNodeId { get; }

        /// <summary>Optional destructible element id that permanently blocks this edge when destroyed.</summary>
        /// <remarks>Pre: none. Post: empty if unblocked, otherwise element id. Side effects: none.</remarks>
        public string BlockerElementId { get; }

        /// <summary>True when traversal is permitted in both directions.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool Bidirectional { get; }
    }

    /// <summary>Immutable pre-battle checkpoint snapshot supporting deterministic reload restoration (P3-62).</summary>
    /// <remarks>
    /// Pre: captured from an authoritative DungeonSyncSnapshot before battle begins.
    /// Post: preserves exact pre-battle destructibles, hazards, switches, and hash without creating a free-save loophole.
    /// Side effects: none.
    /// </remarks>
    public sealed class DungeonPreBattleCheckpoint
    {
        /// <summary>Creates an immutable pre-battle checkpoint.</summary>
        /// <remarks>
        /// Pre: checkpointId non-empty; baselineSnapshot non-null.
        /// Post: BaselineSnapshot reference preserved (immutable).
        /// Side effects: none.
        /// </remarks>
        public DungeonPreBattleCheckpoint(string checkpointId, DungeonSyncSnapshot baselineSnapshot)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(checkpointId), "checkpointId must be non-empty");
            Contract.Requires(baselineSnapshot != null, "baselineSnapshot must not be null");

            CheckpointId = checkpointId.Trim();
            BaselineSnapshot = baselineSnapshot;
        }

        /// <summary>Identifier of the pre-battle checkpoint boundary.</summary>
        /// <remarks>Pre: none. Post: trimmed non-empty string. Side effects: none.</remarks>
        public string CheckpointId { get; }

        /// <summary>Authoritative immutable room snapshot captured immediately prior to battle start.</summary>
        /// <remarks>Pre: none. Post: non-null snapshot. Side effects: none.</remarks>
        public DungeonSyncSnapshot BaselineSnapshot { get; }
    }

    /// <summary>
    /// Pure .NET rules for dungeon multiplayer sync codec, reconnect remaining-timer reconciliation,
    /// duplicate-hit suppression, permanent-block prevention, and pre-battle reload restoration (P3-62).
    /// </summary>
    /// <remarks>
    /// Pre: zero UnityEngine dependency; zero floating-point arithmetic; deterministic FNV-1a hashing and binary wire layout.
    /// Post: stateless, thread-safe rule and codec operations aligned with P6-07 (sm11) and P3-51 contracts.
    /// Side effects: none.
    /// </remarks>
    public static class DungeonSyncDataRules
    {
        /// <summary>Current binary codec schema version.</summary>
        /// <remarks>Pre: none. Post: constant == 2. Side effects: none.</remarks>
        public const int CodecVersion = 2;
        private const int MaxRecordsPerFrame = 4096;

        /// <summary>Four-byte magic header ("P362") validating dungeon sync binary frames.</summary>
        /// <remarks>Pre: none. Post: constant == 0x50333632U. Side effects: none.</remarks>
        public const uint FrameMagic = 0x50333632U;

        private const byte FrameKindSnapshot = 1;
        private const byte FrameKindDiff = 2;
        private const ulong FnvOffsetBasis = 14695981039346656037UL;
        private const ulong FnvPrime = 1099511628211UL;

        /// <summary>Computes the canonical 16-char lowercase hex FNV-1a 64-bit hash of a full snapshot.</summary>
        /// <remarks>
        /// Pre: snapshot non-null.
        /// Post: deterministic digest independent of input insertion order.
        /// Side effects: none.
        /// </remarks>
        public static string ComputeSnapshotHash(DungeonSyncSnapshot snapshot)
        {
            Contract.Requires(snapshot != null, "snapshot must not be null");
            ulong h = FnvOffsetBasis;
            h = MixInt(h, snapshot.CodecVersion);
            h = MixInt(h, snapshot.GeneratorVersion);
            h = MixUlong(h, snapshot.PlanetSeed);
            h = MixString(h, snapshot.DungeonId);
            h = MixString(h, snapshot.RoomId);
            h = MixLong(h, snapshot.ServerTick);
            h = MixLong(h, snapshot.Sequence);
            h = MixLong(h, snapshot.ServerTimeMs);

            h = MixInt(h, snapshot.Destructibles.Count);
            for (int i = 0; i < snapshot.Destructibles.Count; i++)
            {
                DungeonDestructibleState d = snapshot.Destructibles[i];
                h = MixString(h, d.ElementId);
                h = MixBool(h, d.IsDestroyed);
                h = MixBool(h, d.IsPermanentBlocker);
                h = MixBool(h, d.ReplacesWithOpenPassage);
                h = MixLong(h, d.DestroyedAtTick);
            }

            h = MixInt(h, snapshot.Hazards.Count);
            for (int i = 0; i < snapshot.Hazards.Count; i++)
            {
                DungeonHazardTimerState hz = snapshot.Hazards[i];
                h = MixString(h, hz.HazardId);
                h = MixInt(h, (int)hz.Phase);
                h = MixInt(h, hz.IdleDurationMs);
                h = MixInt(h, hz.TelegraphDurationMs);
                h = MixInt(h, hz.TriggerDurationMs);
                h = MixInt(h, hz.RecoverDurationMs);
                h = MixInt(h, hz.RemainingPhaseMs);
                h = MixInt(h, hz.DeferCount);
                h = MixLong(h, hz.LastUpdatedTick);
            }

            h = MixInt(h, snapshot.Switches.Count);
            for (int i = 0; i < snapshot.Switches.Count; i++)
            {
                DungeonSwitchState sw = snapshot.Switches[i];
                h = MixString(h, sw.SwitchId);
                h = MixBool(h, sw.IsActivated);
                h = MixBool(h, sw.IsPowered);
                h = MixLong(h, sw.ActivatedAtTick);
            }

            h = MixInt(h, snapshot.Warnings.Count);
            for (int i = 0; i < snapshot.Warnings.Count; i++)
            {
                DungeonHazardWarningState w = snapshot.Warnings[i];
                h = MixString(h, w.HazardId);
                h = MixInt(h, w.RoomIndex);
                h = MixInt(h, w.TargetDirXMicro);
                h = MixInt(h, w.TargetDirYMicro);
                h = MixInt(h, w.TargetDirZMicro);
                h = MixInt(h, w.RadiusMm);
                h = MixInt(h, w.LeadDurationMs);
                h = MixLong(h, w.TriggerAtServerTimeMs);
                h = MixLong(h, w.EndAtServerTimeMs);
                h = MixBool(h, w.IsSafe);
                h = MixInt(h, w.DepthCueSign);
                h = MixBool(h, w.HasRefuge);
                h = MixInt(h, w.RefugeDirXMicro);
                h = MixInt(h, w.RefugeDirYMicro);
                h = MixInt(h, w.RefugeDirZMicro);
                h = MixLong(h, w.LastUpdatedTick);
            }

            return h.ToString("x16");
        }

        /// <summary>Serializes a full snapshot into a deterministic, versioned, integrity-checked binary frame.</summary>
        /// <remarks>
        /// Pre: snapshot non-null.
        /// Post: byte array with magic header, frame kind, UTF-8 length-prefixed strings, and trailing 64-bit FNV-1a checksum.
        /// Side effects: none.
        /// </remarks>
        public static byte[] SerializeSnapshot(DungeonSyncSnapshot snapshot)
        {
            Contract.Requires(snapshot != null, "snapshot must not be null");
            using (var ms = new MemoryStream())
            using (var bw = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true))
            {
                bw.Write(FrameMagic);
                bw.Write(FrameKindSnapshot);
                bw.Write(snapshot.CodecVersion);
                bw.Write(snapshot.GeneratorVersion);
                bw.Write(snapshot.PlanetSeed);
                WriteUtf8(bw, snapshot.DungeonId);
                WriteUtf8(bw, snapshot.RoomId);
                bw.Write(snapshot.ServerTick);
                bw.Write(snapshot.Sequence);
                bw.Write(snapshot.ServerTimeMs);
                WriteUtf8(bw, snapshot.StateHash);

                bw.Write(snapshot.Destructibles.Count);
                for (int i = 0; i < snapshot.Destructibles.Count; i++)
                {
                    DungeonDestructibleState d = snapshot.Destructibles[i];
                    WriteUtf8(bw, d.ElementId);
                    bw.Write(d.IsDestroyed);
                    bw.Write(d.IsPermanentBlocker);
                    bw.Write(d.ReplacesWithOpenPassage);
                    bw.Write(d.DestroyedAtTick);
                }

                bw.Write(snapshot.Hazards.Count);
                for (int i = 0; i < snapshot.Hazards.Count; i++)
                {
                    DungeonHazardTimerState hz = snapshot.Hazards[i];
                    WriteUtf8(bw, hz.HazardId);
                    bw.Write((byte)hz.Phase);
                    bw.Write(hz.IdleDurationMs);
                    bw.Write(hz.TelegraphDurationMs);
                    bw.Write(hz.TriggerDurationMs);
                    bw.Write(hz.RecoverDurationMs);
                    bw.Write(hz.RemainingPhaseMs);
                    bw.Write(hz.DeferCount);
                    bw.Write(hz.LastUpdatedTick);
                }

                bw.Write(snapshot.Switches.Count);
                for (int i = 0; i < snapshot.Switches.Count; i++)
                {
                    DungeonSwitchState sw = snapshot.Switches[i];
                    WriteUtf8(bw, sw.SwitchId);
                    bw.Write(sw.IsActivated);
                    bw.Write(sw.IsPowered);
                    bw.Write(sw.ActivatedAtTick);
                }

                WriteWarnings(bw, snapshot.Warnings);

                bw.Flush();
                byte[] body = ms.ToArray();
                ulong checksum = ComputeBytesHash(body);
                bw.Write(checksum);
                bw.Flush();
                return ms.ToArray();
            }
        }

        /// <summary>Deserializes and strictly validates a binary full-snapshot frame.</summary>
        /// <remarks>
        /// Pre: expectedCodecVersion &gt;= 1.
        /// Post: returns Applied with non-null snapshot iff header, checksum, version, trailing bytes, and StateHash all match.
        /// Side effects: none.
        /// </remarks>
        public static DungeonSyncApplyStatus DeserializeSnapshot(
            byte[] payload,
            int expectedCodecVersion,
            out DungeonSyncSnapshot snapshot)
        {
            Contract.Requires(expectedCodecVersion >= 1, "expectedCodecVersion must be >= 1");
            snapshot = null;
            if (!ValidateFrameIntegrity(payload, FrameKindSnapshot, out int bodyLength))
            {
                return DungeonSyncApplyStatus.InvalidPayload;
            }

            try
            {
                using (var ms = new MemoryStream(payload, 0, bodyLength, writable: false))
                using (var br = new BinaryReader(ms, Encoding.UTF8, leaveOpen: false))
                {
                    br.ReadUInt32(); // magic
                    br.ReadByte();   // frame kind
                    int codecVer = br.ReadInt32();
                    if (codecVer != expectedCodecVersion)
                    {
                        return DungeonSyncApplyStatus.VersionMismatchRejected;
                    }

                    int genVer = br.ReadInt32();
                    ulong seed = br.ReadUInt64();
                    string dungeonId = ReadUtf8(br);
                    string roomId = ReadUtf8(br);
                    long tick = br.ReadInt64();
                    long seq = br.ReadInt64();
                    long timeMs = br.ReadInt64();
                    string expectedHash = ReadUtf8(br);

                    int dCount = br.ReadInt32();
                    if (dCount < 0 || dCount > MaxRecordsPerFrame || ms.Position + (long)dCount * 15L > bodyLength)
                        return DungeonSyncApplyStatus.InvalidPayload;
                    var destructibles = new DungeonDestructibleState[dCount];
                    for (int i = 0; i < dCount; i++)
                    {
                        destructibles[i] = new DungeonDestructibleState(
                            ReadUtf8(br), br.ReadBoolean(), br.ReadBoolean(), br.ReadBoolean(), br.ReadInt64());
                    }

                    int hCount = br.ReadInt32();
                    if (hCount < 0 || hCount > MaxRecordsPerFrame || ms.Position + (long)hCount * 37L > bodyLength)
                        return DungeonSyncApplyStatus.InvalidPayload;
                    var hazards = new DungeonHazardTimerState[hCount];
                    for (int i = 0; i < hCount; i++)
                    {
                        hazards[i] = new DungeonHazardTimerState(
                            ReadUtf8(br),
                            (DungeonHazardPhase)br.ReadByte(),
                            br.ReadInt32(),
                            br.ReadInt32(),
                            br.ReadInt32(),
                            br.ReadInt32(),
                            br.ReadInt32(),
                            br.ReadInt32(),
                            br.ReadInt64());
                    }

                    int sCount = br.ReadInt32();
                    if (sCount < 0 || sCount > MaxRecordsPerFrame || ms.Position + (long)sCount * 14L > bodyLength)
                        return DungeonSyncApplyStatus.InvalidPayload;
                    var switches = new DungeonSwitchState[sCount];
                    for (int i = 0; i < sCount; i++)
                    {
                        switches[i] = new DungeonSwitchState(
                            ReadUtf8(br), br.ReadBoolean(), br.ReadBoolean(), br.ReadInt64());
                    }

                    if (!TryReadWarnings(br, ms, bodyLength, out DungeonHazardWarningState[] warnings))
                        return DungeonSyncApplyStatus.InvalidPayload;

                    if (ms.Position != bodyLength)
                    {
                        return DungeonSyncApplyStatus.InvalidPayload;
                    }

                    var candidate = new DungeonSyncSnapshot(
                        codecVer, genVer, seed, dungeonId, roomId, tick, seq, timeMs, destructibles, hazards, switches, warnings);
                    if (!string.Equals(candidate.StateHash, expectedHash, StringComparison.Ordinal))
                    {
                        return DungeonSyncApplyStatus.HashMismatchRolledBack;
                    }

                    snapshot = candidate;
                    return DungeonSyncApplyStatus.Applied;
                }
            }
            catch (Exception)
            {
                snapshot = null;
                return DungeonSyncApplyStatus.InvalidPayload;
            }
        }

        /// <summary>Serializes an incremental diff packet into a deterministic, integrity-checked binary frame.</summary>
        /// <remarks>Pre: diff non-null. Post: binary frame with FrameMagic, FrameKindDiff, and trailing FNV-1a checksum. Side effects: none.</remarks>
        public static byte[] SerializeDiff(DungeonSyncDiff diff)
        {
            Contract.Requires(diff != null, "diff must not be null");
            using (var ms = new MemoryStream())
            using (var bw = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true))
            {
                bw.Write(FrameMagic);
                bw.Write(FrameKindDiff);
                bw.Write(diff.CodecVersion);
                bw.Write(diff.GeneratorVersion);
                bw.Write(diff.PlanetSeed);
                WriteUtf8(bw, diff.DungeonId);
                WriteUtf8(bw, diff.RoomId);
                bw.Write(diff.BaseSequence);
                bw.Write(diff.TargetSequence);
                bw.Write(diff.ServerTick);
                bw.Write(diff.ServerTimeMs);
                WriteUtf8(bw, diff.ExpectedTargetHash);

                bw.Write(diff.UpdatedDestructibles.Count);
                for (int i = 0; i < diff.UpdatedDestructibles.Count; i++)
                {
                    DungeonDestructibleState d = diff.UpdatedDestructibles[i];
                    WriteUtf8(bw, d.ElementId);
                    bw.Write(d.IsDestroyed);
                    bw.Write(d.IsPermanentBlocker);
                    bw.Write(d.ReplacesWithOpenPassage);
                    bw.Write(d.DestroyedAtTick);
                }

                bw.Write(diff.UpdatedHazards.Count);
                for (int i = 0; i < diff.UpdatedHazards.Count; i++)
                {
                    DungeonHazardTimerState hz = diff.UpdatedHazards[i];
                    WriteUtf8(bw, hz.HazardId);
                    bw.Write((byte)hz.Phase);
                    bw.Write(hz.IdleDurationMs);
                    bw.Write(hz.TelegraphDurationMs);
                    bw.Write(hz.TriggerDurationMs);
                    bw.Write(hz.RecoverDurationMs);
                    bw.Write(hz.RemainingPhaseMs);
                    bw.Write(hz.DeferCount);
                    bw.Write(hz.LastUpdatedTick);
                }

                bw.Write(diff.UpdatedSwitches.Count);
                for (int i = 0; i < diff.UpdatedSwitches.Count; i++)
                {
                    DungeonSwitchState sw = diff.UpdatedSwitches[i];
                    WriteUtf8(bw, sw.SwitchId);
                    bw.Write(sw.IsActivated);
                    bw.Write(sw.IsPowered);
                    bw.Write(sw.ActivatedAtTick);
                }

                WriteWarnings(bw, diff.UpdatedWarnings);
                bw.Write(diff.ClearedWarningHazardIds.Count);
                for (int i = 0; i < diff.ClearedWarningHazardIds.Count; i++)
                {
                    WriteUtf8(bw, diff.ClearedWarningHazardIds[i]);
                }

                bw.Flush();
                byte[] body = ms.ToArray();
                bw.Write(ComputeBytesHash(body));
                bw.Flush();
                return ms.ToArray();
            }
        }

        /// <summary>Deserializes and strictly validates a binary incremental-diff frame.</summary>
        /// <remarks>Pre: expectedCodecVersion &gt;= 1. Post: returns Applied iff integrity and version checks pass. Side effects: none.</remarks>
        public static DungeonSyncApplyStatus DeserializeDiff(
            byte[] payload,
            int expectedCodecVersion,
            out DungeonSyncDiff diff)
        {
            Contract.Requires(expectedCodecVersion >= 1, "expectedCodecVersion must be >= 1");
            diff = null;
            if (!ValidateFrameIntegrity(payload, FrameKindDiff, out int bodyLength))
            {
                return DungeonSyncApplyStatus.InvalidPayload;
            }

            try
            {
                using (var ms = new MemoryStream(payload, 0, bodyLength, writable: false))
                using (var br = new BinaryReader(ms, Encoding.UTF8, leaveOpen: false))
                {
                    br.ReadUInt32();
                    br.ReadByte();
                    int codecVer = br.ReadInt32();
                    if (codecVer != expectedCodecVersion)
                    {
                        return DungeonSyncApplyStatus.VersionMismatchRejected;
                    }

                    int genVer = br.ReadInt32();
                    ulong seed = br.ReadUInt64();
                    string dungeonId = ReadUtf8(br);
                    string roomId = ReadUtf8(br);
                    long baseSeq = br.ReadInt64();
                    long targetSeq = br.ReadInt64();
                    long tick = br.ReadInt64();
                    long timeMs = br.ReadInt64();
                    string expectedHash = ReadUtf8(br);

                    int dCount = br.ReadInt32();
                    if (dCount < 0 || dCount > MaxRecordsPerFrame || ms.Position + (long)dCount * 15L > bodyLength)
                        return DungeonSyncApplyStatus.InvalidPayload;
                    var destructibles = new DungeonDestructibleState[dCount];
                    for (int i = 0; i < dCount; i++)
                    {
                        destructibles[i] = new DungeonDestructibleState(
                            ReadUtf8(br), br.ReadBoolean(), br.ReadBoolean(), br.ReadBoolean(), br.ReadInt64());
                    }

                    int hCount = br.ReadInt32();
                    if (hCount < 0 || hCount > MaxRecordsPerFrame || ms.Position + (long)hCount * 37L > bodyLength)
                        return DungeonSyncApplyStatus.InvalidPayload;
                    var hazards = new DungeonHazardTimerState[hCount];
                    for (int i = 0; i < hCount; i++)
                    {
                        hazards[i] = new DungeonHazardTimerState(
                            ReadUtf8(br),
                            (DungeonHazardPhase)br.ReadByte(),
                            br.ReadInt32(),
                            br.ReadInt32(),
                            br.ReadInt32(),
                            br.ReadInt32(),
                            br.ReadInt32(),
                            br.ReadInt32(),
                            br.ReadInt64());
                    }

                    int sCount = br.ReadInt32();
                    if (sCount < 0 || sCount > MaxRecordsPerFrame || ms.Position + (long)sCount * 14L > bodyLength)
                        return DungeonSyncApplyStatus.InvalidPayload;
                    var switches = new DungeonSwitchState[sCount];
                    for (int i = 0; i < sCount; i++)
                    {
                        switches[i] = new DungeonSwitchState(
                            ReadUtf8(br), br.ReadBoolean(), br.ReadBoolean(), br.ReadInt64());
                    }

                    if (!TryReadWarnings(br, ms, bodyLength, out DungeonHazardWarningState[] warnings))
                        return DungeonSyncApplyStatus.InvalidPayload;

                    int cwCount = br.ReadInt32();
                    if (cwCount < 0 || cwCount > MaxRecordsPerFrame || ms.Position + (long)cwCount * 4L > bodyLength)
                        return DungeonSyncApplyStatus.InvalidPayload;
                    var clearedWarningIds = new string[cwCount];
                    for (int i = 0; i < cwCount; i++)
                    {
                        clearedWarningIds[i] = ReadUtf8(br);
                    }

                    if (ms.Position != bodyLength)
                    {
                        return DungeonSyncApplyStatus.InvalidPayload;
                    }

                    diff = new DungeonSyncDiff(
                        codecVer, genVer, seed, dungeonId, roomId, baseSeq, targetSeq, tick, timeMs, expectedHash,
                        destructibles, hazards, switches, warnings, clearedWarningIds);
                    return DungeonSyncApplyStatus.Applied;
                }
            }
            catch (Exception)
            {
                diff = null;
                return DungeonSyncApplyStatus.InvalidPayload;
            }
        }

        /// <summary>
        /// Applies an incremental diff onto <paramref name="baseSnapshot"/> with version checking,
        /// idempotent replay suppression, sequence-gap detection, and atomic rollback on hash mismatch.
        /// </summary>
        /// <remarks>
        /// Pre: baseSnapshot and diff non-null.
        /// Post: on failure or hash mismatch, <paramref name="result"/> equals <paramref name="baseSnapshot"/> unchanged.
        /// Side effects: none.
        /// </remarks>
        public static DungeonSyncApplyStatus ApplyDiff(
            DungeonSyncSnapshot baseSnapshot,
            DungeonSyncDiff diff,
            out DungeonSyncSnapshot result)
        {
            Contract.Requires(baseSnapshot != null, "baseSnapshot must not be null");
            Contract.Requires(diff != null, "diff must not be null");
            result = baseSnapshot;

            if (diff.CodecVersion != baseSnapshot.CodecVersion ||
                diff.GeneratorVersion != baseSnapshot.GeneratorVersion ||
                diff.PlanetSeed != baseSnapshot.PlanetSeed ||
                !string.Equals(diff.DungeonId, baseSnapshot.DungeonId, StringComparison.Ordinal) ||
                !string.Equals(diff.RoomId, baseSnapshot.RoomId, StringComparison.Ordinal))
            {
                return DungeonSyncApplyStatus.VersionMismatchRejected;
            }

            if (diff.TargetSequence <= baseSnapshot.Sequence)
            {
                return DungeonSyncApplyStatus.AlreadyAppliedIdempotent;
            }

            if (diff.BaseSequence != baseSnapshot.Sequence)
            {
                return DungeonSyncApplyStatus.SequenceGapRequiresResync;
            }

            var dMap = new Dictionary<string, DungeonDestructibleState>(StringComparer.Ordinal);
            for (int i = 0; i < baseSnapshot.Destructibles.Count; i++)
            {
                DungeonDestructibleState d = baseSnapshot.Destructibles[i];
                dMap[d.ElementId] = d;
            }

            for (int i = 0; i < diff.UpdatedDestructibles.Count; i++)
            {
                DungeonDestructibleState d = diff.UpdatedDestructibles[i];
                dMap[d.ElementId] = d;
            }

            var hMap = new Dictionary<string, DungeonHazardTimerState>(StringComparer.Ordinal);
            for (int i = 0; i < baseSnapshot.Hazards.Count; i++)
            {
                DungeonHazardTimerState h = baseSnapshot.Hazards[i];
                hMap[h.HazardId] = h;
            }

            for (int i = 0; i < diff.UpdatedHazards.Count; i++)
            {
                DungeonHazardTimerState h = diff.UpdatedHazards[i];
                hMap[h.HazardId] = h;
            }

            var sMap = new Dictionary<string, DungeonSwitchState>(StringComparer.Ordinal);
            for (int i = 0; i < baseSnapshot.Switches.Count; i++)
            {
                DungeonSwitchState s = baseSnapshot.Switches[i];
                sMap[s.SwitchId] = s;
            }

            for (int i = 0; i < diff.UpdatedSwitches.Count; i++)
            {
                DungeonSwitchState s = diff.UpdatedSwitches[i];
                sMap[s.SwitchId] = s;
            }

            var wMap = new Dictionary<string, DungeonHazardWarningState>(StringComparer.Ordinal);
            for (int i = 0; i < baseSnapshot.Warnings.Count; i++)
            {
                DungeonHazardWarningState w = baseSnapshot.Warnings[i];
                wMap[w.HazardId] = w;
            }

            for (int i = 0; i < diff.ClearedWarningHazardIds.Count; i++)
            {
                wMap.Remove(diff.ClearedWarningHazardIds[i]);
            }

            for (int i = 0; i < diff.UpdatedWarnings.Count; i++)
            {
                DungeonHazardWarningState w = diff.UpdatedWarnings[i];
                wMap[w.HazardId] = w;
            }

            var candidate = new DungeonSyncSnapshot(
                baseSnapshot.CodecVersion,
                baseSnapshot.GeneratorVersion,
                baseSnapshot.PlanetSeed,
                baseSnapshot.DungeonId,
                baseSnapshot.RoomId,
                diff.ServerTick,
                diff.TargetSequence,
                diff.ServerTimeMs,
                new List<DungeonDestructibleState>(dMap.Values),
                new List<DungeonHazardTimerState>(hMap.Values),
                new List<DungeonSwitchState>(sMap.Values),
                new List<DungeonHazardWarningState>(wMap.Values));

            if (!string.Equals(candidate.StateHash, diff.ExpectedTargetHash, StringComparison.Ordinal))
            {
                result = baseSnapshot;
                return DungeonSyncApplyStatus.HashMismatchRolledBack;
            }

            result = candidate;
            return DungeonSyncApplyStatus.Applied;
        }

        /// <summary>
        /// Reconciles a hazard's remaining timer and phase across an arbitrary server-authoritative elapsed duration (ms).
        /// Uses O(1) modular reduction over full cycle duration so long reconnect gaps never stall or drift.
        /// Negative elapsed values are clamped to zero.
        /// </summary>
        /// <remarks>
        /// Pre: newServerTick &gt;= state.LastUpdatedTick.
        /// Post: returned state has RemainingPhaseMs &gt;= 0 and valid phase after transition reconciliation.
        /// Side effects: none.
        /// </remarks>
        public static DungeonHazardTimerState ReconcileHazardTimer(
            in DungeonHazardTimerState state,
            long elapsedMs,
            long newServerTick)
        {
            Contract.Requires(newServerTick >= state.LastUpdatedTick, "newServerTick must be >= LastUpdatedTick");
            long clampedElapsed = elapsedMs > 0L ? elapsedMs : 0L;
            if (clampedElapsed == 0L)
            {
                return new DungeonHazardTimerState(
                    state.HazardId,
                    state.Phase,
                    state.IdleDurationMs,
                    state.TelegraphDurationMs,
                    state.TriggerDurationMs,
                    state.RecoverDurationMs,
                    state.RemainingPhaseMs,
                    state.DeferCount,
                    newServerTick);
            }

            DungeonHazardPhase phase = state.Phase;
            long remaining = state.RemainingPhaseMs;
            int deferCount = state.DeferCount;

            if (phase == DungeonHazardPhase.Deferred)
            {
                if (clampedElapsed < remaining)
                {
                    return new DungeonHazardTimerState(
                        state.HazardId,
                        phase,
                        state.IdleDurationMs,
                        state.TelegraphDurationMs,
                        state.TriggerDurationMs,
                        state.RecoverDurationMs,
                        (int)(remaining - clampedElapsed),
                        deferCount,
                        newServerTick);
                }

                clampedElapsed -= remaining;
                phase = NextActivePhase(DungeonHazardPhase.Deferred, state);
                remaining = GetPhaseDurationMs(phase, state);
            }

            if (clampedElapsed < remaining)
            {
                return new DungeonHazardTimerState(
                    state.HazardId,
                    phase,
                    state.IdleDurationMs,
                    state.TelegraphDurationMs,
                    state.TriggerDurationMs,
                    state.RecoverDurationMs,
                    (int)(remaining - clampedElapsed),
                    deferCount,
                    newServerTick);
            }

            clampedElapsed -= remaining;
            long totalCycle = state.TotalCycleDurationMs;
            clampedElapsed %= totalCycle;

            phase = NextActivePhase(phase, state);
            for (int guard = 0; guard < 8; guard++)
            {
                int dur = GetPhaseDurationMs(phase, state);
                if (dur == 0)
                {
                    phase = NextActivePhase(phase, state);
                    continue;
                }

                if (clampedElapsed < dur)
                {
                    remaining = dur - clampedElapsed;
                    break;
                }

                clampedElapsed -= dur;
                phase = NextActivePhase(phase, state);
            }

            return new DungeonHazardTimerState(
                state.HazardId,
                phase,
                state.IdleDurationMs,
                state.TelegraphDurationMs,
                state.TriggerDurationMs,
                state.RecoverDurationMs,
                (int)remaining,
                deferCount,
                newServerTick);
        }

        /// <summary>
        /// Advances every hazard timer in <paramref name="snapshot"/> to the target authoritative server clock
        /// and returns a new canonical snapshot with updated StateHash.
        /// </summary>
        /// <remarks>
        /// Pre: snapshot non-null; targetServerTick &gt;= snapshot.ServerTick.
        /// Post: negative time deltas clamped to 0; sequence increments by 1 iff time or tick advanced.
        /// Side effects: none.
        /// </remarks>
        public static DungeonSyncSnapshot ReconcileSnapshotTimers(
            DungeonSyncSnapshot snapshot,
            long targetServerTimeMs,
            long targetServerTick)
        {
            Contract.Requires(snapshot != null, "snapshot must not be null");
            Contract.Requires(targetServerTick >= snapshot.ServerTick, "targetServerTick must be >= snapshot.ServerTick");

            long elapsedMs = targetServerTimeMs > snapshot.ServerTimeMs ? targetServerTimeMs - snapshot.ServerTimeMs : 0L;
            var reconciledHazards = new DungeonHazardTimerState[snapshot.Hazards.Count];
            for (int i = 0; i < snapshot.Hazards.Count; i++)
            {
                reconciledHazards[i] = ReconcileHazardTimer(snapshot.Hazards[i], elapsedMs, targetServerTick);
            }

            long nextSeq = (elapsedMs > 0L || targetServerTick > snapshot.ServerTick)
                ? snapshot.Sequence + 1L
                : snapshot.Sequence;

            return new DungeonSyncSnapshot(
                snapshot.CodecVersion,
                snapshot.GeneratorVersion,
                snapshot.PlanetSeed,
                snapshot.DungeonId,
                snapshot.RoomId,
                targetServerTick,
                nextSeq,
                Math.Max(snapshot.ServerTimeMs, targetServerTimeMs),
                snapshot.Destructibles,
                reconciledHazards,
                snapshot.Switches,
                snapshot.Warnings);
        }

        /// <summary>
        /// Verifies permanent-block prevention invariant: given the room traversal graph and destroyed permanent-blocker ids,
        /// ensures both <paramref name="arenaNodeId"/> and <paramref name="exitNodeId"/> remain reachable from <paramref name="entryNodeId"/>.
        /// </summary>
        /// <remarks>
        /// Pre: node ids non-empty; edges non-null.
        /// Post: returns Applied when all required nodes stay reachable, otherwise PermanentBlockRejected.
        /// Side effects: none.
        /// </remarks>
        public static DungeonSyncApplyStatus ValidatePermanentBlockPrevention(
            string entryNodeId,
            string arenaNodeId,
            string exitNodeId,
            IReadOnlyList<DungeonRouteEdge> edges,
            IReadOnlyCollection<string> destroyedBlockerIds)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(entryNodeId), "entryNodeId must be non-empty");
            Contract.Requires(!string.IsNullOrWhiteSpace(arenaNodeId), "arenaNodeId must be non-empty");
            Contract.Requires(!string.IsNullOrWhiteSpace(exitNodeId), "exitNodeId must be non-empty");
            Contract.Requires(edges != null, "edges must not be null");

            var blocked = new HashSet<string>(StringComparer.Ordinal);
            if (destroyedBlockerIds != null)
            {
                foreach (string id in destroyedBlockerIds)
                {
                    if (!string.IsNullOrWhiteSpace(id))
                    {
                        blocked.Add(id.Trim());
                    }
                }
            }

            var adj = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            for (int i = 0; i < edges.Count; i++)
            {
                DungeonRouteEdge edge = edges[i];
                if (!string.IsNullOrEmpty(edge.BlockerElementId) && blocked.Contains(edge.BlockerElementId))
                {
                    continue;
                }

                AddAdjacency(adj, edge.FromNodeId, edge.ToNodeId);
                if (edge.Bidirectional)
                {
                    AddAdjacency(adj, edge.ToNodeId, edge.FromNodeId);
                }
            }

            var visited = new HashSet<string>(StringComparer.Ordinal);
            var queue = new Queue<string>();
            string start = entryNodeId.Trim();
            visited.Add(start);
            queue.Enqueue(start);

            while (queue.Count > 0)
            {
                string current = queue.Dequeue();
                if (!adj.TryGetValue(current, out List<string> neighbors))
                {
                    continue;
                }

                for (int i = 0; i < neighbors.Count; i++)
                {
                    string next = neighbors[i];
                    if (visited.Add(next))
                    {
                        queue.Enqueue(next);
                    }
                }
            }

            bool reachable = visited.Contains(arenaNodeId.Trim()) && visited.Contains(exitNodeId.Trim());
            return reachable ? DungeonSyncApplyStatus.Applied : DungeonSyncApplyStatus.PermanentBlockRejected;
        }

        /// <summary>Captures an immutable pre-battle checkpoint for deterministic reload restoration.</summary>
        /// <remarks>Pre: checkpointId non-empty; snapshot non-null. Post: immutable checkpoint holding snapshot. Side effects: none.</remarks>
        public static DungeonPreBattleCheckpoint CapturePreBattleCheckpoint(string checkpointId, DungeonSyncSnapshot snapshot)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(checkpointId), "checkpointId must be non-empty");
            Contract.Requires(snapshot != null, "snapshot must not be null");
            return new DungeonPreBattleCheckpoint(checkpointId, snapshot);
        }

        /// <summary>
        /// Restores dungeon destructibles, switches, and hazard timers back to the pre-battle checkpoint state
        /// while stamping the reload tick/time and incrementing sequence for clean client resync.
        /// </summary>
        /// <remarks>
        /// Pre: checkpoint non-null; reloadServerTick &gt;= checkpoint.BaselineSnapshot.ServerTick; reloadServerTimeMs &gt;= checkpoint.BaselineSnapshot.ServerTimeMs.
        /// Post: returned snapshot matches checkpoint entity states exactly with fresh sequence and recomputed hash.
        /// Side effects: clears <paramref name="hitLedger"/> when provided.
        /// </remarks>
        public static DungeonSyncSnapshot RestorePreBattleState(
            DungeonPreBattleCheckpoint checkpoint,
            long reloadServerTick,
            long reloadServerTimeMs,
            long nextSequence,
            DungeonDuplicateHitLedger hitLedger = null)
        {
            Contract.Requires(checkpoint != null, "checkpoint must not be null");
            DungeonSyncSnapshot baseline = checkpoint.BaselineSnapshot;
            Contract.Requires(reloadServerTick >= baseline.ServerTick, "reloadServerTick must be >= baseline tick");
            Contract.Requires(reloadServerTimeMs >= baseline.ServerTimeMs, "reloadServerTimeMs must be >= baseline time");
            Contract.Requires(nextSequence > baseline.Sequence, "nextSequence must be > baseline sequence");

            if (hitLedger != null)
            {
                hitLedger.Clear();
            }

            return new DungeonSyncSnapshot(
                baseline.CodecVersion,
                baseline.GeneratorVersion,
                baseline.PlanetSeed,
                baseline.DungeonId,
                baseline.RoomId,
                reloadServerTick,
                nextSequence,
                reloadServerTimeMs,
                baseline.Destructibles,
                baseline.Hazards,
                baseline.Switches,
                baseline.Warnings);
        }

        private static DungeonHazardPhase NextActivePhase(DungeonHazardPhase current, in DungeonHazardTimerState state)
        {
            switch (current)
            {
                case DungeonHazardPhase.Idle:
                    return DungeonHazardPhase.Telegraph;
                case DungeonHazardPhase.Telegraph:
                    return DungeonHazardPhase.Trigger;
                case DungeonHazardPhase.Trigger:
                    return DungeonHazardPhase.Recover;
                case DungeonHazardPhase.Recover:
                    return DungeonHazardPhase.Idle;
                case DungeonHazardPhase.Deferred:
                    return state.TelegraphDurationMs > 0 ? DungeonHazardPhase.Telegraph : DungeonHazardPhase.Idle;
                default:
                    return DungeonHazardPhase.Idle;
            }
        }

        private static int GetPhaseDurationMs(DungeonHazardPhase phase, in DungeonHazardTimerState state)
        {
            switch (phase)
            {
                case DungeonHazardPhase.Idle:
                    return state.IdleDurationMs;
                case DungeonHazardPhase.Telegraph:
                    return state.TelegraphDurationMs;
                case DungeonHazardPhase.Trigger:
                    return state.TriggerDurationMs;
                case DungeonHazardPhase.Recover:
                    return state.RecoverDurationMs;
                default:
                    return 0;
            }
        }

        private static void AddAdjacency(Dictionary<string, List<string>> adj, string from, string to)
        {
            if (!adj.TryGetValue(from, out List<string> list))
            {
                list = new List<string>();
                adj[from] = list;
            }

            list.Add(to);
        }

        private static bool ValidateFrameIntegrity(byte[] payload, byte expectedKind, out int bodyLength)
        {
            bodyLength = 0;
            if (payload == null || payload.Length < 4 + 1 + 8)
            {
                return false;
            }

            bodyLength = payload.Length - 8;
            uint magic = BitConverter.ToUInt32(payload, 0);
            byte kind = payload[4];
            if (magic != FrameMagic || kind != expectedKind)
            {
                return false;
            }

            ulong storedChecksum = BitConverter.ToUInt64(payload, bodyLength);
            ulong computed = ComputeBytesHash(payload, bodyLength);
            return storedChecksum == computed;
        }

        private static void WriteWarnings(BinaryWriter bw, IReadOnlyList<DungeonHazardWarningState> warnings)
        {
            bw.Write(warnings.Count);
            for (int i = 0; i < warnings.Count; i++)
            {
                DungeonHazardWarningState w = warnings[i];
                WriteUtf8(bw, w.HazardId);
                bw.Write(w.RoomIndex);
                bw.Write(w.TargetDirXMicro);
                bw.Write(w.TargetDirYMicro);
                bw.Write(w.TargetDirZMicro);
                bw.Write(w.RadiusMm);
                bw.Write(w.LeadDurationMs);
                bw.Write(w.TriggerAtServerTimeMs);
                bw.Write(w.EndAtServerTimeMs);
                bw.Write(w.IsSafe);
                bw.Write((sbyte)w.DepthCueSign);
                bw.Write(w.HasRefuge);
                bw.Write(w.RefugeDirXMicro);
                bw.Write(w.RefugeDirYMicro);
                bw.Write(w.RefugeDirZMicro);
                bw.Write(w.LastUpdatedTick);
            }
        }

        private static bool TryReadWarnings(
            BinaryReader br,
            MemoryStream ms,
            int bodyLength,
            out DungeonHazardWarningState[] warnings)
        {
            warnings = Array.Empty<DungeonHazardWarningState>();
            int wCount = br.ReadInt32();
            if (wCount < 0 || wCount > MaxRecordsPerFrame || ms.Position + (long)wCount * 68L > bodyLength)
            {
                return false;
            }

            if (wCount == 0)
            {
                return true;
            }

            warnings = new DungeonHazardWarningState[wCount];
            for (int i = 0; i < wCount; i++)
            {
                warnings[i] = new DungeonHazardWarningState(
                    ReadUtf8(br),
                    br.ReadInt32(),
                    br.ReadInt32(),
                    br.ReadInt32(),
                    br.ReadInt32(),
                    br.ReadInt32(),
                    br.ReadInt32(),
                    br.ReadInt64(),
                    br.ReadInt64(),
                    br.ReadBoolean(),
                    br.ReadSByte(),
                    br.ReadBoolean(),
                    br.ReadInt32(),
                    br.ReadInt32(),
                    br.ReadInt32(),
                    br.ReadInt64());
            }

            return true;
        }

        private static void WriteUtf8(BinaryWriter bw, string value)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(value ?? string.Empty);
            bw.Write(bytes.Length);
            bw.Write(bytes);
        }

        private static string ReadUtf8(BinaryReader br)
        {
            int length = br.ReadInt32();
            if (length < 0 || length > 65536)
            {
                throw new InvalidDataException("Invalid UTF-8 field length.");
            }

            byte[] bytes = br.ReadBytes(length);
            if (bytes.Length != length)
            {
                throw new EndOfStreamException("Truncated UTF-8 field.");
            }

            return Encoding.UTF8.GetString(bytes);
        }

        private static ulong ComputeBytesHash(byte[] data) => ComputeBytesHash(data, data.Length);

        private static ulong ComputeBytesHash(byte[] data, int length)
        {
            unchecked
            {
                ulong h = FnvOffsetBasis;
                for (int i = 0; i < length; i++)
                {
                    h ^= data[i];
                    h *= FnvPrime;
                }

                return h;
            }
        }

        private static ulong MixBool(ulong h, bool value) => MixByte(h, value ? (byte)1 : (byte)0);

        private static ulong MixByte(ulong h, byte value)
        {
            unchecked
            {
                h ^= value;
                h *= FnvPrime;
                return h;
            }
        }

        private static ulong MixInt(ulong h, int value)
        {
            unchecked
            {
                uint u = (uint)value;
                h = MixByte(h, (byte)(u & 0xFFU));
                h = MixByte(h, (byte)((u >> 8) & 0xFFU));
                h = MixByte(h, (byte)((u >> 16) & 0xFFU));
                h = MixByte(h, (byte)((u >> 24) & 0xFFU));
                return h;
            }
        }

        private static ulong MixLong(ulong h, long value) => MixUlong(h, (ulong)value);

        private static ulong MixUlong(ulong h, ulong value)
        {
            unchecked
            {
                for (int shift = 0; shift < 64; shift += 8)
                {
                    h = MixByte(h, (byte)((value >> shift) & 0xFFUL));
                }

                return h;
            }
        }

        private static ulong MixString(ulong h, string value)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(value ?? string.Empty);
            h = MixInt(h, bytes.Length);
            for (int i = 0; i < bytes.Length; i++)
            {
                h = MixByte(h, bytes[i]);
            }

            return h;
        }
    }
}
