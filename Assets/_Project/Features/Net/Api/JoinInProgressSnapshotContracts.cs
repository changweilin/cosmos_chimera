using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;

namespace Cosmimera.Net.Api
{
    /// <summary>Synchronization transport mode selected by the host for a joining or reconnecting client (P6-07).</summary>
    /// <remarks>Pre: none. Post: stable wire enum values. Side effects: none.</remarks>
    public enum ReconnectSyncMode
    {
        /// <summary>Client sequence already matches the host authoritative sequence; only hash verification is needed.</summary>
        UpToDate = 0,

        /// <summary>Client is within the retained delta window and can catch up via ordered contiguous deltas.</summary>
        DeltaCatchUp = 1,

        /// <summary>Client is joining mid-run or fell behind the retained delta window and requires a full snapshot.</summary>
        FullSnapshot = 2,
    }

    /// <summary>Outcome of applying a full snapshot, delta, or sync package on a client replicator (P6-07).</summary>
    /// <remarks>Pre: none. Post: stable enum values. Side effects: none.</remarks>
    public enum ReconnectApplyStatus
    {
        /// <summary>State was updated and matched the authoritative deterministic hash.</summary>
        Applied = 0,

        /// <summary>Snapshot or delta was already reflected at or before the client's current sequence; ignored idempotently.</summary>
        AlreadyAppliedIdempotent = 1,

        /// <summary>Client verified that its current state hash matches the host with no mutations needed.</summary>
        VerifiedUpToDate = 2,

        /// <summary>Detected a sequence gap; client must request missing deltas or a full snapshot resync.</summary>
        SequenceGapRequiresResync = 3,

        /// <summary>Recomputed state hash did not match the authoritative expected hash; mutation rolled back.</summary>
        HashMismatchRequiresResync = 4,

        /// <summary>Incoming snapshot or package failed structural or planet-seed validation.</summary>
        InvalidPayload = 5,
    }

    /// <summary>
    /// Immutable authoritative weather override and cooldown state for a world region (P6-07, P3-04b-O3).
    /// </summary>
    /// <remarks>
    /// Pre: constructed via parameterized constructor with non-empty regionId and weatherKindId and non-negative ticks.
    /// Post: immutable value with zero floating-point fields.
    /// Side effects: none.
    /// </remarks>
    public readonly struct RegionWeatherOverrideState : IEquatable<RegionWeatherOverrideState>
    {
        /// <summary>Creates a validated authoritative region weather override state.</summary>
        /// <remarks>
        /// Pre: regionId non-whitespace; weatherKindId non-whitespace; remainingDurationTicks &gt;= 0; cooldownRemainingTicks &gt;= 0; sourcePeerId &gt;= 0.
        /// Post: all properties equal trimmed/validated arguments.
        /// Side effects: none.
        /// </remarks>
        public RegionWeatherOverrideState(
            string regionId,
            string weatherKindId,
            int remainingDurationTicks,
            int cooldownRemainingTicks,
            int sourcePeerId)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(regionId), "regionId must be non-empty");
            Contract.Requires(!string.IsNullOrWhiteSpace(weatherKindId), "weatherKindId must be non-empty");
            Contract.Requires(remainingDurationTicks >= 0, "remainingDurationTicks must be >= 0");
            Contract.Requires(cooldownRemainingTicks >= 0, "cooldownRemainingTicks must be >= 0");
            Contract.Requires(sourcePeerId >= 0, "sourcePeerId must be >= 0");

            RegionId = regionId.Trim();
            WeatherKindId = weatherKindId.Trim();
            RemainingDurationTicks = remainingDurationTicks;
            CooldownRemainingTicks = cooldownRemainingTicks;
            SourcePeerId = sourcePeerId;
        }

        /// <summary>Canonical region identifier where the weather override applies.</summary>
        /// <remarks>Pre: none. Post: trimmed non-empty string when constructed. Side effects: none.</remarks>
        public string RegionId { get; }

        /// <summary>Authoritative weather archetype identifier (e.g. "storm", "fog", "clear").</summary>
        /// <remarks>Pre: none. Post: trimmed non-empty string when constructed. Side effects: none.</remarks>
        public string WeatherKindId { get; }

        /// <summary>Remaining active duration of the weather override in authoritative simulation ticks.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int RemainingDurationTicks { get; }

        /// <summary>Remaining cooldown ticks before another weather override can be triggered in this region.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int CooldownRemainingTicks { get; }

        /// <summary>Peer identifier that initiated the weather override (0 for world/host-initiated).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int SourcePeerId { get; }

        /// <summary>Returns a new state with duration and cooldown timers advanced by <paramref name="elapsedTicks"/>.</summary>
        /// <remarks>
        /// Pre: elapsedTicks &gt;= 0; RegionId and WeatherKindId initialized.
        /// Post: returned timers are clamped at 0.
        /// Side effects: none.
        /// </remarks>
        public RegionWeatherOverrideState AdvanceTicks(int elapsedTicks)
        {
            Contract.Requires(elapsedTicks >= 0, "elapsedTicks must be >= 0");
            return new RegionWeatherOverrideState(
                RegionId,
                WeatherKindId,
                AuthoritativeCooldownPermille.AdvanceCooldownTicks(RemainingDurationTicks, elapsedTicks),
                AuthoritativeCooldownPermille.AdvanceCooldownTicks(CooldownRemainingTicks, elapsedTicks),
                SourcePeerId);
        }

        /// <summary>Checks value equality against another <see cref="RegionWeatherOverrideState"/>.</summary>
        /// <remarks>Pre: none. Post: true iff all fields match using ordinal string comparison. Side effects: none.</remarks>
        public bool Equals(RegionWeatherOverrideState other)
        {
            return string.Equals(RegionId, other.RegionId, StringComparison.Ordinal)
                && string.Equals(WeatherKindId, other.WeatherKindId, StringComparison.Ordinal)
                && RemainingDurationTicks == other.RemainingDurationTicks
                && CooldownRemainingTicks == other.CooldownRemainingTicks
                && SourcePeerId == other.SourcePeerId;
        }

        /// <summary>Checks value equality against an arbitrary object.</summary>
        /// <remarks>Pre: none. Post: true iff obj is RegionWeatherOverrideState and Equals returns true. Side effects: none.</remarks>
        public override bool Equals(object obj)
        {
            return obj is RegionWeatherOverrideState other && Equals(other);
        }

        /// <summary>Computes a stable hash code for dictionary/set usage.</summary>
        /// <remarks>Pre: none. Post: equal states return equal hash codes. Side effects: none.</remarks>
        public override int GetHashCode()
        {
            unchecked
            {
                int hash = StringComparer.Ordinal.GetHashCode(RegionId ?? string.Empty);
                hash = (hash * 397) ^ StringComparer.Ordinal.GetHashCode(WeatherKindId ?? string.Empty);
                hash = (hash * 397) ^ RemainingDurationTicks;
                hash = (hash * 397) ^ CooldownRemainingTicks;
                hash = (hash * 397) ^ SourcePeerId;
                return hash;
            }
        }
    }

    /// <summary>
    /// Immutable authoritative per-peer movement, stealth speed, and dodge-roll cooldown permille state (P6-07, D0-U1-O2, P3-12-O2).
    /// </summary>
    /// <remarks>
    /// Pre: constructed via parameterized constructor with peerId &gt; 0 and valid integer bounds.
    /// Post: immutable state with zero floating-point fields.
    /// Side effects: none.
    /// </remarks>
    public readonly struct ReconnectPeerAuthoritativeState : IEquatable<ReconnectPeerAuthoritativeState>
    {
        /// <summary>Creates a validated authoritative per-peer cooldown and stealth speed record.</summary>
        /// <remarks>
        /// Pre: peerId &gt; 0; rollCooldownRemainingTicks &gt;= 0; rollCooldownMultiplierPermille in [MinMultiplierPermille, MaxMultiplierPermille];
        ///      stealthSpeedMmPerSec &gt;= 0; stealthSpeedThresholdMmPerSec &gt;= 0.
        /// Post: all properties equal validated arguments; IsStealthConcealed derived deterministically.
        /// Side effects: none.
        /// </remarks>
        public ReconnectPeerAuthoritativeState(
            int peerId,
            int rollCooldownRemainingTicks,
            int rollCooldownMultiplierPermille,
            int stealthSpeedMmPerSec,
            int stealthSpeedThresholdMmPerSec = AuthoritativeCooldownPermille.DefaultStealthSpeedThresholdMmPerSec)
        {
            Contract.Requires(peerId > 0, "peerId must be > 0");
            Contract.Requires(rollCooldownRemainingTicks >= 0, "rollCooldownRemainingTicks must be >= 0");
            Contract.Requires(
                rollCooldownMultiplierPermille >= AuthoritativeCooldownPermille.MinMultiplierPermille
                && rollCooldownMultiplierPermille <= AuthoritativeCooldownPermille.MaxMultiplierPermille,
                "rollCooldownMultiplierPermille out of authoritative bounds");
            Contract.Requires(stealthSpeedMmPerSec >= 0, "stealthSpeedMmPerSec must be >= 0");
            Contract.Requires(stealthSpeedThresholdMmPerSec >= 0, "stealthSpeedThresholdMmPerSec must be >= 0");

            PeerId = peerId;
            RollCooldownRemainingTicks = rollCooldownRemainingTicks;
            RollCooldownMultiplierPermille = rollCooldownMultiplierPermille;
            StealthSpeedMmPerSec = stealthSpeedMmPerSec;
            StealthSpeedThresholdMmPerSec = stealthSpeedThresholdMmPerSec;
        }

        /// <summary>Host-assigned peer identifier (&gt; 0).</summary>
        /// <remarks>Pre: none. Post: &gt; 0 when constructed. Side effects: none.</remarks>
        public int PeerId { get; }

        /// <summary>Remaining authoritative dodge-roll cooldown in simulation ticks.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int RollCooldownRemainingTicks { get; }

        /// <summary>Authoritative dodge-roll cooldown multiplier in permille (1000 = 1.0x).</summary>
        /// <remarks>Pre: none. Post: in [MinMultiplierPermille, MaxMultiplierPermille]. Side effects: none.</remarks>
        public int RollCooldownMultiplierPermille { get; }

        /// <summary>Authoritative horizontal speed used for stealth concealment checks, in millimetres per second.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int StealthSpeedMmPerSec { get; }

        /// <summary>Authoritative stealth concealment speed threshold in millimetres per second.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int StealthSpeedThresholdMmPerSec { get; }

        /// <summary>True when the peer's authoritative speed satisfies the concealment threshold.</summary>
        /// <remarks>Pre: none. Post: true iff StealthSpeedMmPerSec &lt;= StealthSpeedThresholdMmPerSec. Side effects: none.</remarks>
        public bool IsStealthConcealed =>
            AuthoritativeCooldownPermille.IsStealthConcealed(StealthSpeedMmPerSec, StealthSpeedThresholdMmPerSec);

        /// <summary>Returns a new state with the dodge-roll cooldown advanced by <paramref name="elapsedTicks"/>.</summary>
        /// <remarks>
        /// Pre: elapsedTicks &gt;= 0.
        /// Post: RollCooldownRemainingTicks reduced by elapsedTicks and clamped at 0; all other fields unchanged.
        /// Side effects: none.
        /// </remarks>
        public ReconnectPeerAuthoritativeState AdvanceTicks(int elapsedTicks)
        {
            Contract.Requires(elapsedTicks >= 0, "elapsedTicks must be >= 0");
            return new ReconnectPeerAuthoritativeState(
                PeerId,
                AuthoritativeCooldownPermille.AdvanceCooldownTicks(RollCooldownRemainingTicks, elapsedTicks),
                RollCooldownMultiplierPermille,
                StealthSpeedMmPerSec,
                StealthSpeedThresholdMmPerSec);
        }

        /// <summary>Checks value equality against another <see cref="ReconnectPeerAuthoritativeState"/>.</summary>
        /// <remarks>Pre: none. Post: true iff all integer fields are equal. Side effects: none.</remarks>
        public bool Equals(ReconnectPeerAuthoritativeState other)
        {
            return PeerId == other.PeerId
                && RollCooldownRemainingTicks == other.RollCooldownRemainingTicks
                && RollCooldownMultiplierPermille == other.RollCooldownMultiplierPermille
                && StealthSpeedMmPerSec == other.StealthSpeedMmPerSec
                && StealthSpeedThresholdMmPerSec == other.StealthSpeedThresholdMmPerSec;
        }

        /// <summary>Checks value equality against an arbitrary object.</summary>
        /// <remarks>Pre: none. Post: true iff obj is ReconnectPeerAuthoritativeState and Equals returns true. Side effects: none.</remarks>
        public override bool Equals(object obj)
        {
            return obj is ReconnectPeerAuthoritativeState other && Equals(other);
        }

        /// <summary>Computes a stable hash code for dictionary/set usage.</summary>
        /// <remarks>Pre: none. Post: equal states return equal hash codes. Side effects: none.</remarks>
        public override int GetHashCode()
        {
            unchecked
            {
                int hash = PeerId;
                hash = (hash * 397) ^ RollCooldownRemainingTicks;
                hash = (hash * 397) ^ RollCooldownMultiplierPermille;
                hash = (hash * 397) ^ StealthSpeedMmPerSec;
                hash = (hash * 397) ^ StealthSpeedThresholdMmPerSec;
                return hash;
            }
        }
    }

    /// <summary>
    /// Immutable full authoritative world and peer state snapshot for Join-in-Progress and Reconnect synchronization (P6-07).
    /// </summary>
    /// <remarks>
    /// Pre: constructed via parameterized constructor with valid version, tick, sequence, and non-null collections.
    /// Post: all collections are canonically sorted, deduplicated, and immutable; StateHash matches JoinInProgressSnapshotHasher.
    /// Side effects: allocates defensive sorted copies of input collections.
    /// </remarks>
    public sealed class JoinInProgressFullSnapshot
    {
        /// <summary>Current authoritative snapshot contract schema version.</summary>
        /// <remarks>Pre: none. Post: constant == 1. Side effects: none.</remarks>
        public const int CurrentSchemaVersion = 1;

        private readonly string[] _destroyedObjectIds;
        private readonly string[] _harvestedCropIds;
        private readonly string[] _harvestedOreVeinIds;
        private readonly RegionWeatherOverrideState[] _regionWeatherOverrides;
        private readonly ReconnectPeerAuthoritativeState[] _peerStates;

        /// <summary>Creates a canonically ordered, immutable full join-in-progress snapshot.</summary>
        /// <remarks>
        /// Pre: schemaVersion &gt; 0; serverTick &gt;= 0; sequenceNumber &gt;= 0; collections non-null; stateHash non-empty (or null to auto-compute).
        /// Post: collections deduplicated and canonically sorted; StateHash is a 16-character lowercase hex string.
        /// Side effects: allocates defensive arrays.
        /// </remarks>
        public JoinInProgressFullSnapshot(
            int schemaVersion,
            ulong planetSeed,
            long serverTick,
            long sequenceNumber,
            IEnumerable<string> destroyedObjectIds,
            IEnumerable<string> harvestedCropIds,
            IEnumerable<string> harvestedOreVeinIds,
            IEnumerable<RegionWeatherOverrideState> regionWeatherOverrides,
            IEnumerable<ReconnectPeerAuthoritativeState> peerStates,
            string stateHash = null)
        {
            Contract.Requires(schemaVersion > 0, "schemaVersion must be > 0");
            Contract.Requires(serverTick >= 0, "serverTick must be >= 0");
            Contract.Requires(sequenceNumber >= 0, "sequenceNumber must be >= 0");
            Contract.Requires(destroyedObjectIds != null, "destroyedObjectIds must not be null");
            Contract.Requires(harvestedCropIds != null, "harvestedCropIds must not be null");
            Contract.Requires(harvestedOreVeinIds != null, "harvestedOreVeinIds must not be null");
            Contract.Requires(regionWeatherOverrides != null, "regionWeatherOverrides must not be null");
            Contract.Requires(peerStates != null, "peerStates must not be null");

            SchemaVersion = schemaVersion;
            PlanetSeed = planetSeed;
            ServerTick = serverTick;
            SequenceNumber = sequenceNumber;
            _destroyedObjectIds = JoinInProgressSnapshotHasher.CanonicalizeIds(destroyedObjectIds);
            _harvestedCropIds = JoinInProgressSnapshotHasher.CanonicalizeIds(harvestedCropIds);
            _harvestedOreVeinIds = JoinInProgressSnapshotHasher.CanonicalizeIds(harvestedOreVeinIds);
            _regionWeatherOverrides = JoinInProgressSnapshotHasher.CanonicalizeWeatherOverrides(regionWeatherOverrides);
            _peerStates = JoinInProgressSnapshotHasher.CanonicalizePeerStates(peerStates);

            StateHash = string.IsNullOrWhiteSpace(stateHash)
                ? JoinInProgressSnapshotHasher.ComputeStateHash(
                    SchemaVersion,
                    PlanetSeed,
                    ServerTick,
                    SequenceNumber,
                    _destroyedObjectIds,
                    _harvestedCropIds,
                    _harvestedOreVeinIds,
                    _regionWeatherOverrides,
                    _peerStates)
                : stateHash.Trim();
        }

        /// <summary>Snapshot contract schema version.</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public int SchemaVersion { get; }

        /// <summary>Authoritative deterministic planet seed.</summary>
        /// <remarks>Pre: none. Post: unsigned 64-bit seed. Side effects: none.</remarks>
        public ulong PlanetSeed { get; }

        /// <summary>Authoritative server simulation tick when the snapshot was captured.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public long ServerTick { get; }

        /// <summary>Monotonic authoritative state revision sequence number.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public long SequenceNumber { get; }

        /// <summary>Canonically sorted unique IDs of destroyed scene objects.</summary>
        /// <remarks>Pre: none. Post: ordinal-sorted deduplicated list. Side effects: none.</remarks>
        public IReadOnlyList<string> DestroyedObjectIds => _destroyedObjectIds;

        /// <summary>Canonically sorted unique IDs of harvested crops (P3-21-O4).</summary>
        /// <remarks>Pre: none. Post: ordinal-sorted deduplicated list. Side effects: none.</remarks>
        public IReadOnlyList<string> HarvestedCropIds => _harvestedCropIds;

        /// <summary>Canonically sorted unique IDs of harvested ore veins (P3-21-O4).</summary>
        /// <remarks>Pre: none. Post: ordinal-sorted deduplicated list. Side effects: none.</remarks>
        public IReadOnlyList<string> HarvestedOreVeinIds => _harvestedOreVeinIds;

        /// <summary>Canonically sorted regional weather overrides and cooldown timers (P3-04b-O3).</summary>
        /// <remarks>Pre: none. Post: sorted by RegionId (Ordinal), unique RegionId. Side effects: none.</remarks>
        public IReadOnlyList<RegionWeatherOverrideState> RegionWeatherOverrides => _regionWeatherOverrides;

        /// <summary>Canonically sorted per-peer authoritative roll cooldown permille and stealth speed records (D0-U1-O2, P3-12-O2).</summary>
        /// <remarks>Pre: none. Post: sorted by PeerId ascending, unique PeerId. Side effects: none.</remarks>
        public IReadOnlyList<ReconnectPeerAuthoritativeState> PeerStates => _peerStates;

        /// <summary>Deterministic 64-bit FNV-1a lowercase hexadecimal digest of the authoritative state.</summary>
        /// <remarks>Pre: none. Post: non-empty string. Side effects: none.</remarks>
        public string StateHash { get; }
    }

    /// <summary>
    /// Immutable delta mutation record advancing authoritative state from <see cref="FromSequence"/> to <see cref="SequenceNumber"/> (P6-07).
    /// </summary>
    /// <remarks>
    /// Pre: constructed via parameterized constructor with FromSequence &gt;= 0 and SequenceNumber == FromSequence + 1.
    /// Post: immutable delta payload with canonically sorted sub-collections.
    /// Side effects: allocates defensive sorted arrays.
    /// </remarks>
    public sealed class ReconnectSnapshotDelta
    {
        private readonly string[] _addedDestroyedObjectIds;
        private readonly string[] _addedHarvestedCropIds;
        private readonly string[] _addedHarvestedOreVeinIds;
        private readonly RegionWeatherOverrideState[] _upsertedWeatherOverrides;
        private readonly string[] _clearedWeatherRegionIds;
        private readonly ReconnectPeerAuthoritativeState[] _upsertedPeerStates;
        private readonly int[] _removedPeerIds;

        /// <summary>Creates an immutable delta catch-up record.</summary>
        /// <remarks>
        /// Pre: fromSequence &gt;= 0; sequenceNumber == fromSequence + 1; serverTick &gt;= 0; expectedResultHash non-empty.
        /// Post: all properties initialized with canonically sorted immutable collections.
        /// Side effects: allocates defensive arrays.
        /// </remarks>
        public ReconnectSnapshotDelta(
            long fromSequence,
            long sequenceNumber,
            long serverTick,
            IEnumerable<string> addedDestroyedObjectIds,
            IEnumerable<string> addedHarvestedCropIds,
            IEnumerable<string> addedHarvestedOreVeinIds,
            IEnumerable<RegionWeatherOverrideState> upsertedWeatherOverrides,
            IEnumerable<string> clearedWeatherRegionIds,
            IEnumerable<ReconnectPeerAuthoritativeState> upsertedPeerStates,
            IEnumerable<int> removedPeerIds,
            string expectedResultHash)
        {
            Contract.Requires(fromSequence >= 0, "fromSequence must be >= 0");
            Contract.Requires(sequenceNumber == fromSequence + 1, "sequenceNumber must equal fromSequence + 1");
            Contract.Requires(serverTick >= 0, "serverTick must be >= 0");
            Contract.Requires(!string.IsNullOrWhiteSpace(expectedResultHash), "expectedResultHash must be non-empty");

            FromSequence = fromSequence;
            SequenceNumber = sequenceNumber;
            ServerTick = serverTick;
            _addedDestroyedObjectIds = addedDestroyedObjectIds == null
                ? Array.Empty<string>()
                : JoinInProgressSnapshotHasher.CanonicalizeIds(addedDestroyedObjectIds);
            _addedHarvestedCropIds = addedHarvestedCropIds == null
                ? Array.Empty<string>()
                : JoinInProgressSnapshotHasher.CanonicalizeIds(addedHarvestedCropIds);
            _addedHarvestedOreVeinIds = addedHarvestedOreVeinIds == null
                ? Array.Empty<string>()
                : JoinInProgressSnapshotHasher.CanonicalizeIds(addedHarvestedOreVeinIds);
            _upsertedWeatherOverrides = upsertedWeatherOverrides == null
                ? Array.Empty<RegionWeatherOverrideState>()
                : JoinInProgressSnapshotHasher.CanonicalizeWeatherOverrides(upsertedWeatherOverrides);
            _clearedWeatherRegionIds = clearedWeatherRegionIds == null
                ? Array.Empty<string>()
                : JoinInProgressSnapshotHasher.CanonicalizeIds(clearedWeatherRegionIds);
            _upsertedPeerStates = upsertedPeerStates == null
                ? Array.Empty<ReconnectPeerAuthoritativeState>()
                : JoinInProgressSnapshotHasher.CanonicalizePeerStates(upsertedPeerStates);
            _removedPeerIds = removedPeerIds == null
                ? Array.Empty<int>()
                : JoinInProgressSnapshotHasher.CanonicalizePeerIds(removedPeerIds);
            ExpectedResultHash = expectedResultHash.Trim();
        }

        /// <summary>Base sequence number immediately prior to this delta.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public long FromSequence { get; }

        /// <summary>Resulting authoritative sequence number after applying this delta.</summary>
        /// <remarks>Pre: none. Post: equals FromSequence + 1. Side effects: none.</remarks>
        public long SequenceNumber { get; }

        /// <summary>Authoritative server simulation tick for this delta.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public long ServerTick { get; }

        /// <summary>Newly destroyed scene object IDs added in this delta.</summary>
        /// <remarks>Pre: none. Post: ordinal-sorted deduplicated list. Side effects: none.</remarks>
        public IReadOnlyList<string> AddedDestroyedObjectIds => _addedDestroyedObjectIds;

        /// <summary>Newly harvested crop IDs added in this delta.</summary>
        /// <remarks>Pre: none. Post: ordinal-sorted deduplicated list. Side effects: none.</remarks>
        public IReadOnlyList<string> AddedHarvestedCropIds => _addedHarvestedCropIds;

        /// <summary>Newly harvested ore vein IDs added in this delta.</summary>
        /// <remarks>Pre: none. Post: ordinal-sorted deduplicated list. Side effects: none.</remarks>
        public IReadOnlyList<string> AddedHarvestedOreVeinIds => _addedHarvestedOreVeinIds;

        /// <summary>Region weather overrides created or updated in this delta.</summary>
        /// <remarks>Pre: none. Post: sorted by RegionId (Ordinal). Side effects: none.</remarks>
        public IReadOnlyList<RegionWeatherOverrideState> UpsertedWeatherOverrides => _upsertedWeatherOverrides;

        /// <summary>Region IDs whose weather overrides expired or were cleared in this delta.</summary>
        /// <remarks>Pre: none. Post: ordinal-sorted deduplicated list. Side effects: none.</remarks>
        public IReadOnlyList<string> ClearedWeatherRegionIds => _clearedWeatherRegionIds;

        /// <summary>Per-peer authoritative states created or updated in this delta.</summary>
        /// <remarks>Pre: none. Post: sorted by PeerId ascending. Side effects: none.</remarks>
        public IReadOnlyList<ReconnectPeerAuthoritativeState> UpsertedPeerStates => _upsertedPeerStates;

        /// <summary>Peer IDs removed from authoritative tracking in this delta.</summary>
        /// <remarks>Pre: none. Post: sorted ascending unique positive IDs. Side effects: none.</remarks>
        public IReadOnlyList<int> RemovedPeerIds => _removedPeerIds;

        /// <summary>Authoritative deterministic state hash expected immediately after applying this delta.</summary>
        /// <remarks>Pre: none. Post: non-empty hex string. Side effects: none.</remarks>
        public string ExpectedResultHash { get; }
    }

    /// <summary>
    /// Host-generated synchronization package delivered to a joining or reconnecting client (P6-07).
    /// </summary>
    /// <remarks>
    /// Pre: constructed via static factory methods UpToDate, DeltaCatchUp, or Full.
    /// Post: immutable package whose Mode matches populated payload fields.
    /// Side effects: allocates defensive delta array when in DeltaCatchUp mode.
    /// </remarks>
    public sealed class ReconnectSyncPackage
    {
        private readonly ReconnectSnapshotDelta[] _deltas;

        private ReconnectSyncPackage(
            ReconnectSyncMode mode,
            ulong planetSeed,
            long authoritativeSequence,
            long authoritativeServerTick,
            string authoritativeStateHash,
            JoinInProgressFullSnapshot fullSnapshot,
            ReconnectSnapshotDelta[] deltas)
        {
            Mode = mode;
            PlanetSeed = planetSeed;
            AuthoritativeSequence = authoritativeSequence;
            AuthoritativeServerTick = authoritativeServerTick;
            AuthoritativeStateHash = authoritativeStateHash;
            FullSnapshot = fullSnapshot;
            _deltas = deltas;
        }

        /// <summary>Selected synchronization mode.</summary>
        /// <remarks>Pre: none. Post: defined ReconnectSyncMode. Side effects: none.</remarks>
        public ReconnectSyncMode Mode { get; }

        /// <summary>Authoritative planet seed for the session.</summary>
        /// <remarks>Pre: none. Post: unsigned 64-bit seed. Side effects: none.</remarks>
        public ulong PlanetSeed { get; }

        /// <summary>Host's current authoritative sequence number.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public long AuthoritativeSequence { get; }

        /// <summary>Host's current authoritative simulation tick.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public long AuthoritativeServerTick { get; }

        /// <summary>Host's current deterministic state hash.</summary>
        /// <remarks>Pre: none. Post: non-empty lowercase hex string. Side effects: none.</remarks>
        public string AuthoritativeStateHash { get; }

        /// <summary>Full snapshot payload when <see cref="Mode"/> is <see cref="ReconnectSyncMode.FullSnapshot"/>, otherwise null.</summary>
        /// <remarks>Pre: none. Post: non-null iff Mode == FullSnapshot. Side effects: none.</remarks>
        public JoinInProgressFullSnapshot FullSnapshot { get; }

        /// <summary>Ordered contiguous delta list when <see cref="Mode"/> is <see cref="ReconnectSyncMode.DeltaCatchUp"/>, otherwise empty.</summary>
        /// <remarks>Pre: none. Post: non-null list; non-empty when Mode == DeltaCatchUp. Side effects: none.</remarks>
        public IReadOnlyList<ReconnectSnapshotDelta> Deltas => _deltas;

        /// <summary>Creates an up-to-date verification package when the client already holds the latest sequence.</summary>
        /// <remarks>
        /// Pre: authoritativeSequence &gt;= 0; authoritativeServerTick &gt;= 0; authoritativeStateHash non-empty.
        /// Post: Mode == UpToDate; FullSnapshot == null; Deltas empty.
        /// Side effects: none.
        /// </remarks>
        public static ReconnectSyncPackage UpToDate(
            ulong planetSeed,
            long authoritativeSequence,
            long authoritativeServerTick,
            string authoritativeStateHash)
        {
            Contract.Requires(authoritativeSequence >= 0, "authoritativeSequence must be >= 0");
            Contract.Requires(authoritativeServerTick >= 0, "authoritativeServerTick must be >= 0");
            Contract.Requires(!string.IsNullOrWhiteSpace(authoritativeStateHash), "authoritativeStateHash must be non-empty");

            return new ReconnectSyncPackage(
                ReconnectSyncMode.UpToDate,
                planetSeed,
                authoritativeSequence,
                authoritativeServerTick,
                authoritativeStateHash.Trim(),
                null,
                Array.Empty<ReconnectSnapshotDelta>());
        }

        /// <summary>Creates a delta catch-up package carrying contiguous deltas to converge the client.</summary>
        /// <remarks>
        /// Pre: deltas non-null and non-empty; contiguous sequences ending at authoritativeSequence; authoritativeStateHash non-empty.
        /// Post: Mode == DeltaCatchUp; FullSnapshot == null; Deltas copied defensively.
        /// Side effects: allocates delta array copy.
        /// </remarks>
        public static ReconnectSyncPackage DeltaCatchUp(
            ulong planetSeed,
            long authoritativeSequence,
            long authoritativeServerTick,
            string authoritativeStateHash,
            IReadOnlyList<ReconnectSnapshotDelta> deltas)
        {
            Contract.Requires(authoritativeSequence >= 0, "authoritativeSequence must be >= 0");
            Contract.Requires(authoritativeServerTick >= 0, "authoritativeServerTick must be >= 0");
            Contract.Requires(!string.IsNullOrWhiteSpace(authoritativeStateHash), "authoritativeStateHash must be non-empty");
            Contract.Requires(deltas != null && deltas.Count > 0, "deltas must be non-empty");

            var copy = new ReconnectSnapshotDelta[deltas.Count];
            for (int i = 0; i < deltas.Count; i++)
            {
                Contract.Requires(deltas[i] != null, "delta entry must not be null");
                copy[i] = deltas[i];
            }

            return new ReconnectSyncPackage(
                ReconnectSyncMode.DeltaCatchUp,
                planetSeed,
                authoritativeSequence,
                authoritativeServerTick,
                authoritativeStateHash.Trim(),
                null,
                copy);
        }

        /// <summary>Creates a full-snapshot package for join-in-progress or delta-window fallback.</summary>
        /// <remarks>
        /// Pre: snapshot != null.
        /// Post: Mode == FullSnapshot; FullSnapshot == snapshot; Deltas empty.
        /// Side effects: none.
        /// </remarks>
        public static ReconnectSyncPackage Full(JoinInProgressFullSnapshot snapshot)
        {
            Contract.Requires(snapshot != null, "snapshot must not be null");
            return new ReconnectSyncPackage(
                ReconnectSyncMode.FullSnapshot,
                snapshot.PlanetSeed,
                snapshot.SequenceNumber,
                snapshot.ServerTick,
                snapshot.StateHash,
                snapshot,
                Array.Empty<ReconnectSnapshotDelta>());
        }
    }

    /// <summary>
    /// Platform-independent 64-bit FNV-1a canonical hasher and collection normalizer for Join-in-Progress snapshots (P6-07).
    /// </summary>
    /// <remarks>
    /// Pre: all inputs non-null and free of floating-point state.
    /// Post: identical logical states always yield identical 16-character lowercase hex digests regardless of insertion order.
    /// Side effects: none.
    /// </remarks>
    public static class JoinInProgressSnapshotHasher
    {
        private const ulong FnvOffsetBasis64 = 14695981039346656037UL;
        private const ulong FnvPrime64 = 1099511628211UL;

        /// <summary>Computes the canonical 64-bit FNV-1a lowercase hex digest for a full snapshot state.</summary>
        /// <remarks>
        /// Pre: schemaVersion &gt; 0; serverTick &gt;= 0; sequenceNumber &gt;= 0; all collections non-null and canonically sorted.
        /// Post: returns a 16-character lowercase hexadecimal string; zero floating-point operations used.
        /// Side effects: none.
        /// </remarks>
        public static string ComputeStateHash(
            int schemaVersion,
            ulong planetSeed,
            long serverTick,
            long sequenceNumber,
            IReadOnlyList<string> sortedDestroyedObjectIds,
            IReadOnlyList<string> sortedHarvestedCropIds,
            IReadOnlyList<string> sortedHarvestedOreVeinIds,
            IReadOnlyList<RegionWeatherOverrideState> sortedWeatherOverrides,
            IReadOnlyList<ReconnectPeerAuthoritativeState> sortedPeerStates)
        {
            Contract.Requires(schemaVersion > 0, "schemaVersion must be > 0");
            Contract.Requires(serverTick >= 0, "serverTick must be >= 0");
            Contract.Requires(sequenceNumber >= 0, "sequenceNumber must be >= 0");
            Contract.Requires(sortedDestroyedObjectIds != null, "sortedDestroyedObjectIds must not be null");
            Contract.Requires(sortedHarvestedCropIds != null, "sortedHarvestedCropIds must not be null");
            Contract.Requires(sortedHarvestedOreVeinIds != null, "sortedHarvestedOreVeinIds must not be null");
            Contract.Requires(sortedWeatherOverrides != null, "sortedWeatherOverrides must not be null");
            Contract.Requires(sortedPeerStates != null, "sortedPeerStates must not be null");

            ulong hash = FnvOffsetBasis64;
            MixInt32(ref hash, schemaVersion);
            MixUInt64(ref hash, planetSeed);
            MixInt64(ref hash, serverTick);
            MixInt64(ref hash, sequenceNumber);

            MixStringList(ref hash, sortedDestroyedObjectIds);
            MixStringList(ref hash, sortedHarvestedCropIds);
            MixStringList(ref hash, sortedHarvestedOreVeinIds);

            MixInt32(ref hash, sortedWeatherOverrides.Count);
            for (int i = 0; i < sortedWeatherOverrides.Count; i++)
            {
                RegionWeatherOverrideState w = sortedWeatherOverrides[i];
                MixString(ref hash, w.RegionId);
                MixString(ref hash, w.WeatherKindId);
                MixInt32(ref hash, w.RemainingDurationTicks);
                MixInt32(ref hash, w.CooldownRemainingTicks);
                MixInt32(ref hash, w.SourcePeerId);
            }

            MixInt32(ref hash, sortedPeerStates.Count);
            for (int i = 0; i < sortedPeerStates.Count; i++)
            {
                ReconnectPeerAuthoritativeState p = sortedPeerStates[i];
                MixInt32(ref hash, p.PeerId);
                MixInt32(ref hash, p.RollCooldownRemainingTicks);
                MixInt32(ref hash, p.RollCooldownMultiplierPermille);
                MixInt32(ref hash, p.StealthSpeedMmPerSec);
                MixInt32(ref hash, p.StealthSpeedThresholdMmPerSec);
            }

            string hex = hash.ToString("x16");
            Contract.Ensures(hex.Length == 16, "FNV-1a 64-bit hex digest must be 16 chars");
            return hex;
        }

        /// <summary>Verifies that <paramref name="snapshot"/>'s declared <see cref="JoinInProgressFullSnapshot.StateHash"/> matches its canonical recomputed hash.</summary>
        /// <remarks>
        /// Pre: snapshot != null.
        /// Post: returns true iff ordinal-case-insensitive match with ComputeStateHash.
        /// Side effects: none.
        /// </remarks>
        public static bool VerifySnapshotHash(JoinInProgressFullSnapshot snapshot)
        {
            Contract.Requires(snapshot != null, "snapshot must not be null");
            string computed = ComputeStateHash(
                snapshot.SchemaVersion,
                snapshot.PlanetSeed,
                snapshot.ServerTick,
                snapshot.SequenceNumber,
                snapshot.DestroyedObjectIds,
                snapshot.HarvestedCropIds,
                snapshot.HarvestedOreVeinIds,
                snapshot.RegionWeatherOverrides,
                snapshot.PeerStates);

            return string.Equals(computed, snapshot.StateHash, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Deduplicates, trims, validates, and ordinal-sorts a sequence of string entity IDs.</summary>
        /// <remarks>
        /// Pre: ids != null; every entry non-whitespace.
        /// Post: returned array has unique trimmed IDs in strict StringComparer.Ordinal order.
        /// Side effects: allocates returned array.
        /// </remarks>
        public static string[] CanonicalizeIds(IEnumerable<string> ids)
        {
            Contract.Requires(ids != null, "ids must not be null");
            var unique = new HashSet<string>(StringComparer.Ordinal);
            foreach (string raw in ids)
            {
                Contract.Requires(!string.IsNullOrWhiteSpace(raw), "entity id must be non-empty");
                unique.Add(raw.Trim());
            }

            if (unique.Count == 0)
            {
                return Array.Empty<string>();
            }

            var result = new string[unique.Count];
            unique.CopyTo(result);
            Array.Sort(result, StringComparer.Ordinal);
            return result;
        }

        /// <summary>Deduplicates by RegionId (last-write-wins) and ordinal-sorts regional weather overrides.</summary>
        /// <remarks>
        /// Pre: overrides != null; every entry has non-empty RegionId and WeatherKindId.
        /// Post: returned array has unique RegionIds in strict StringComparer.Ordinal order.
        /// Side effects: allocates returned array.
        /// </remarks>
        public static RegionWeatherOverrideState[] CanonicalizeWeatherOverrides(
            IEnumerable<RegionWeatherOverrideState> overrides)
        {
            Contract.Requires(overrides != null, "overrides must not be null");
            var byRegion = new Dictionary<string, RegionWeatherOverrideState>(StringComparer.Ordinal);
            foreach (RegionWeatherOverrideState entry in overrides)
            {
                Contract.Requires(!string.IsNullOrWhiteSpace(entry.RegionId), "RegionId must be non-empty");
                Contract.Requires(!string.IsNullOrWhiteSpace(entry.WeatherKindId), "WeatherKindId must be non-empty");
                byRegion[entry.RegionId] = entry;
            }

            if (byRegion.Count == 0)
            {
                return Array.Empty<RegionWeatherOverrideState>();
            }

            var keys = new string[byRegion.Count];
            byRegion.Keys.CopyTo(keys, 0);
            Array.Sort(keys, StringComparer.Ordinal);

            var result = new RegionWeatherOverrideState[keys.Length];
            for (int i = 0; i < keys.Length; i++)
            {
                result[i] = byRegion[keys[i]];
            }

            return result;
        }

        /// <summary>Deduplicates by PeerId (last-write-wins) and ascending-sorts per-peer authoritative states.</summary>
        /// <remarks>
        /// Pre: peerStates != null; every entry has PeerId &gt; 0.
        /// Post: returned array has unique PeerIds in strict ascending order.
        /// Side effects: allocates returned array.
        /// </remarks>
        public static ReconnectPeerAuthoritativeState[] CanonicalizePeerStates(
            IEnumerable<ReconnectPeerAuthoritativeState> peerStates)
        {
            Contract.Requires(peerStates != null, "peerStates must not be null");
            var byPeer = new Dictionary<int, ReconnectPeerAuthoritativeState>();
            foreach (ReconnectPeerAuthoritativeState entry in peerStates)
            {
                Contract.Requires(entry.PeerId > 0, "PeerId must be > 0");
                byPeer[entry.PeerId] = entry;
            }

            if (byPeer.Count == 0)
            {
                return Array.Empty<ReconnectPeerAuthoritativeState>();
            }

            var keys = new int[byPeer.Count];
            byPeer.Keys.CopyTo(keys, 0);
            Array.Sort(keys);

            var result = new ReconnectPeerAuthoritativeState[keys.Length];
            for (int i = 0; i < keys.Length; i++)
            {
                result[i] = byPeer[keys[i]];
            }

            return result;
        }

        /// <summary>Deduplicates, validates (&gt; 0), and ascending-sorts a sequence of peer IDs.</summary>
        /// <remarks>
        /// Pre: peerIds != null; every entry &gt; 0.
        /// Post: returned array has unique positive PeerIds in strict ascending order.
        /// Side effects: allocates returned array.
        /// </remarks>
        public static int[] CanonicalizePeerIds(IEnumerable<int> peerIds)
        {
            Contract.Requires(peerIds != null, "peerIds must not be null");
            var unique = new HashSet<int>();
            foreach (int peerId in peerIds)
            {
                Contract.Requires(peerId > 0, "peerId must be > 0");
                unique.Add(peerId);
            }

            if (unique.Count == 0)
            {
                return Array.Empty<int>();
            }

            var result = new int[unique.Count];
            unique.CopyTo(result);
            Array.Sort(result);
            return result;
        }

        private static void MixByte(ref ulong hash, byte value)
        {
            hash ^= value;
            hash = unchecked(hash * FnvPrime64);
        }

        private static void MixInt32(ref ulong hash, int value)
        {
            uint u = unchecked((uint)value);
            MixByte(ref hash, (byte)(u & 0xFF));
            MixByte(ref hash, (byte)((u >> 8) & 0xFF));
            MixByte(ref hash, (byte)((u >> 16) & 0xFF));
            MixByte(ref hash, (byte)((u >> 24) & 0xFF));
        }

        private static void MixInt64(ref ulong hash, long value)
        {
            MixUInt64(ref hash, unchecked((ulong)value));
        }

        private static void MixUInt64(ref ulong hash, ulong value)
        {
            for (int shift = 0; shift < 64; shift += 8)
            {
                MixByte(ref hash, (byte)((value >> shift) & 0xFF));
            }
        }

        private static void MixString(ref ulong hash, string value)
        {
            string s = value ?? string.Empty;
            MixInt32(ref hash, s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char ch = s[i];
                MixByte(ref hash, (byte)(ch & 0xFF));
                MixByte(ref hash, (byte)((ch >> 8) & 0xFF));
            }
        }

        private static void MixStringList(ref ulong hash, IReadOnlyList<string> items)
        {
            MixInt32(ref hash, items.Count);
            for (int i = 0; i < items.Count; i++)
            {
                MixString(ref hash, items[i]);
            }
        }
    }
}
