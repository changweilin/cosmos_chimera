using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Net.Api;

namespace Cosmimera.Net.Runtime.Model
{
    /// <summary>
    /// Host-authoritative state store for Join-in-Progress full snapshots and bounded delta catch-up history (P6-07).
    /// </summary>
    /// <remarks>
    /// Pre: constructed with planetSeed and maxRetainedDeltas &gt;= 1.
    /// Post: maintains deterministic canonical state and monotonic sequence numbers with zero floating-point drift.
    /// Side effects: mutates internal authoritative world/peer collections and delta ring buffer on write methods.
    /// </remarks>
    public sealed class ReconnectSnapshotHostStore
    {
        /// <summary>Default number of recent deltas retained for fast reconnect catch-up before falling back to a full snapshot.</summary>
        /// <remarks>Pre: none. Post: constant == 256. Side effects: none.</remarks>
        public const int DefaultMaxRetainedDeltas = 256;

        private readonly HashSet<string> _destroyedObjectIds = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _harvestedCropIds = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _harvestedOreVeinIds = new HashSet<string>(StringComparer.Ordinal);
        private readonly Dictionary<string, RegionWeatherOverrideState> _weatherOverrides =
            new Dictionary<string, RegionWeatherOverrideState>(StringComparer.Ordinal);
        private readonly Dictionary<int, ReconnectPeerAuthoritativeState> _peerStates =
            new Dictionary<int, ReconnectPeerAuthoritativeState>();
        private readonly List<ReconnectSnapshotDelta> _deltaLog = new List<ReconnectSnapshotDelta>();

        /// <summary>Creates a new host-authoritative snapshot store for a session planet.</summary>
        /// <remarks>
        /// Pre: maxRetainedDeltas &gt;= 1; initialServerTick &gt;= 0.
        /// Post: CurrentSequence == 0; ServerTick == initialServerTick; CurrentStateHash computed deterministically.
        /// Side effects: initializes internal collections.
        /// </remarks>
        public ReconnectSnapshotHostStore(
            ulong planetSeed,
            int maxRetainedDeltas = DefaultMaxRetainedDeltas,
            long initialServerTick = 0)
        {
            Contract.Requires(maxRetainedDeltas >= 1, "maxRetainedDeltas must be >= 1");
            Contract.Requires(initialServerTick >= 0, "initialServerTick must be >= 0");

            PlanetSeed = planetSeed;
            MaxRetainedDeltas = maxRetainedDeltas;
            ServerTick = initialServerTick;
            CurrentSequence = 0;
            CurrentStateHash = ComputeCurrentStateHash();
        }

        /// <summary>Authoritative planet seed for this session.</summary>
        /// <remarks>Pre: none. Post: immutable ulong. Side effects: none.</remarks>
        public ulong PlanetSeed { get; }

        /// <summary>Maximum number of contiguous deltas retained in memory for reconnect catch-up.</summary>
        /// <remarks>Pre: none. Post: &gt;= 1. Side effects: none.</remarks>
        public int MaxRetainedDeltas { get; }

        /// <summary>Current authoritative server simulation tick.</summary>
        /// <remarks>Pre: none. Post: monotonically non-decreasing &gt;= 0. Side effects: none.</remarks>
        public long ServerTick { get; private set; }

        /// <summary>Current monotonic authoritative state sequence number.</summary>
        /// <remarks>Pre: none. Post: monotonically non-decreasing &gt;= 0. Side effects: none.</remarks>
        public long CurrentSequence { get; private set; }

        /// <summary>Current canonical 64-bit FNV-1a lowercase hex digest of the authoritative state.</summary>
        /// <remarks>Pre: none. Post: 16-character lowercase hex string. Side effects: none.</remarks>
        public string CurrentStateHash { get; private set; }

        /// <summary>Number of deltas currently retained in the catch-up buffer.</summary>
        /// <remarks>Pre: none. Post: in [0, MaxRetainedDeltas]. Side effects: none.</remarks>
        public int RetainedDeltaCount => _deltaLog.Count;

        /// <summary>Records a destroyed scene object ID if not already destroyed and emits a delta.</summary>
        /// <remarks>
        /// Pre: objectId non-whitespace; serverTick &gt;= ServerTick.
        /// Post: returns true and outputs delta iff objectId was newly added; returns false with null delta if already destroyed.
        /// Side effects: adds objectId to authoritative set, increments CurrentSequence, appends to delta log when newly added.
        /// </remarks>
        public bool TryRecordDestroyedObject(string objectId, long serverTick, out ReconnectSnapshotDelta delta)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(objectId), "objectId must be non-empty");
            Contract.Requires(serverTick >= ServerTick, "serverTick must be >= current ServerTick");

            string canonicalId = objectId.Trim();
            if (!_destroyedObjectIds.Add(canonicalId))
            {
                delta = null;
                return false;
            }

            delta = CommitDelta(
                serverTick,
                addedDestroyed: new[] { canonicalId },
                addedCrops: null,
                addedOres: null,
                upsertedWeather: null,
                clearedWeatherRegions: null,
                upsertedPeers: null,
                removedPeers: null);
            return true;
        }

        /// <summary>Records a harvested crop ID (P3-21-O4) if not already harvested and emits a delta.</summary>
        /// <remarks>
        /// Pre: cropId non-whitespace; serverTick &gt;= ServerTick.
        /// Post: returns true and outputs delta iff cropId was newly added; returns false with null delta if already harvested.
        /// Side effects: adds cropId to authoritative set, increments CurrentSequence, appends to delta log when newly added.
        /// </remarks>
        public bool TryRecordHarvestedCrop(string cropId, long serverTick, out ReconnectSnapshotDelta delta)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(cropId), "cropId must be non-empty");
            Contract.Requires(serverTick >= ServerTick, "serverTick must be >= current ServerTick");

            string canonicalId = cropId.Trim();
            if (!_harvestedCropIds.Add(canonicalId))
            {
                delta = null;
                return false;
            }

            delta = CommitDelta(
                serverTick,
                addedDestroyed: null,
                addedCrops: new[] { canonicalId },
                addedOres: null,
                upsertedWeather: null,
                clearedWeatherRegions: null,
                upsertedPeers: null,
                removedPeers: null);
            return true;
        }

        /// <summary>Records a harvested ore vein ID (P3-21-O4) if not already harvested and emits a delta.</summary>
        /// <remarks>
        /// Pre: oreVeinId non-whitespace; serverTick &gt;= ServerTick.
        /// Post: returns true and outputs delta iff oreVeinId was newly added; returns false with null delta if already harvested.
        /// Side effects: adds oreVeinId to authoritative set, increments CurrentSequence, appends to delta log when newly added.
        /// </remarks>
        public bool TryRecordHarvestedOreVein(string oreVeinId, long serverTick, out ReconnectSnapshotDelta delta)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(oreVeinId), "oreVeinId must be non-empty");
            Contract.Requires(serverTick >= ServerTick, "serverTick must be >= current ServerTick");

            string canonicalId = oreVeinId.Trim();
            if (!_harvestedOreVeinIds.Add(canonicalId))
            {
                delta = null;
                return false;
            }

            delta = CommitDelta(
                serverTick,
                addedDestroyed: null,
                addedCrops: null,
                addedOres: new[] { canonicalId },
                upsertedWeather: null,
                clearedWeatherRegions: null,
                upsertedPeers: null,
                removedPeers: null);
            return true;
        }

        /// <summary>Sets or updates an authoritative regional weather override and cooldown timer (P3-04b-O3).</summary>
        /// <remarks>
        /// Pre: weatherOverride has non-empty RegionId and WeatherKindId; serverTick &gt;= ServerTick.
        /// Post: weatherOverride stored for RegionId; CurrentSequence incremented by 1; returned delta carries ExpectedResultHash.
        /// Side effects: updates weather override dictionary, ServerTick, CurrentSequence, CurrentStateHash, and delta log.
        /// </remarks>
        public ReconnectSnapshotDelta SetRegionWeatherOverride(RegionWeatherOverrideState weatherOverride, long serverTick)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(weatherOverride.RegionId), "RegionId must be non-empty");
            Contract.Requires(!string.IsNullOrWhiteSpace(weatherOverride.WeatherKindId), "WeatherKindId must be non-empty");
            Contract.Requires(serverTick >= ServerTick, "serverTick must be >= current ServerTick");

            _weatherOverrides[weatherOverride.RegionId] = weatherOverride;
            return CommitDelta(
                serverTick,
                addedDestroyed: null,
                addedCrops: null,
                addedOres: null,
                upsertedWeather: new[] { weatherOverride },
                clearedWeatherRegions: null,
                upsertedPeers: null,
                removedPeers: null);
        }

        /// <summary>Clears an active regional weather override if present and emits a delta.</summary>
        /// <remarks>
        /// Pre: regionId non-whitespace; serverTick &gt;= ServerTick.
        /// Post: returns true and outputs delta iff regionId was present; returns false with null delta otherwise.
        /// Side effects: removes regionId from weather map and appends delta when present.
        /// </remarks>
        public bool TryClearRegionWeatherOverride(string regionId, long serverTick, out ReconnectSnapshotDelta delta)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(regionId), "regionId must be non-empty");
            Contract.Requires(serverTick >= ServerTick, "serverTick must be >= current ServerTick");

            string canonicalId = regionId.Trim();
            if (!_weatherOverrides.Remove(canonicalId))
            {
                delta = null;
                return false;
            }

            delta = CommitDelta(
                serverTick,
                addedDestroyed: null,
                addedCrops: null,
                addedOres: null,
                upsertedWeather: null,
                clearedWeatherRegions: new[] { canonicalId },
                upsertedPeers: null,
                removedPeers: null);
            return true;
        }

        /// <summary>Creates or updates a peer's authoritative roll cooldown permille and stealth speed state (D0-U1-O2, P3-12-O2).</summary>
        /// <remarks>
        /// Pre: peerState.PeerId &gt; 0; serverTick &gt;= ServerTick.
        /// Post: peerState stored for PeerId; CurrentSequence incremented by 1; returned delta carries ExpectedResultHash.
        /// Side effects: updates peer state dictionary, ServerTick, CurrentSequence, CurrentStateHash, and delta log.
        /// </remarks>
        public ReconnectSnapshotDelta UpsertPeerState(ReconnectPeerAuthoritativeState peerState, long serverTick)
        {
            Contract.Requires(peerState.PeerId > 0, "PeerId must be > 0");
            Contract.Requires(serverTick >= ServerTick, "serverTick must be >= current ServerTick");

            _peerStates[peerState.PeerId] = peerState;
            return CommitDelta(
                serverTick,
                addedDestroyed: null,
                addedCrops: null,
                addedOres: null,
                upsertedWeather: null,
                clearedWeatherRegions: null,
                upsertedPeers: new[] { peerState },
                removedPeers: null);
        }

        /// <summary>
        /// Applies an authoritative dodge roll for <paramref name="peerId"/> using exact permille integer cooldown scaling (D0-U1-O2).
        /// </summary>
        /// <remarks>
        /// Pre: peerId &gt; 0; baseCooldownTicks &gt;= 0; multiplierPermille in [MinMultiplierPermille, MaxMultiplierPermille];
        ///      stealthSpeedMmPerSec &gt;= 0; stealthSpeedThresholdMmPerSec &gt;= 0; serverTick &gt;= ServerTick.
        /// Post: peer's RollCooldownRemainingTicks equals AuthoritativeCooldownPermille.ComputeEffectiveCooldownTicks(baseCooldownTicks, multiplierPermille).
        /// Side effects: updates peer state, ServerTick, CurrentSequence, CurrentStateHash, and delta log.
        /// </remarks>
        public ReconnectSnapshotDelta TriggerPeerDodgeRoll(
            int peerId,
            int baseCooldownTicks,
            int multiplierPermille,
            int stealthSpeedMmPerSec,
            long serverTick,
            int stealthSpeedThresholdMmPerSec = AuthoritativeCooldownPermille.DefaultStealthSpeedThresholdMmPerSec)
        {
            Contract.Requires(peerId > 0, "peerId must be > 0");
            Contract.Requires(baseCooldownTicks >= 0, "baseCooldownTicks must be >= 0");
            Contract.Requires(serverTick >= ServerTick, "serverTick must be >= current ServerTick");

            int effectiveTicks = AuthoritativeCooldownPermille.ComputeEffectiveCooldownTicks(
                baseCooldownTicks,
                multiplierPermille);

            var updated = new ReconnectPeerAuthoritativeState(
                peerId,
                effectiveTicks,
                multiplierPermille,
                stealthSpeedMmPerSec,
                stealthSpeedThresholdMmPerSec);

            return UpsertPeerState(updated, serverTick);
        }

        /// <summary>Removes a peer from authoritative tracking if present and emits a delta.</summary>
        /// <remarks>
        /// Pre: peerId &gt; 0; serverTick &gt;= ServerTick.
        /// Post: returns true and outputs delta iff peerId existed; returns false with null delta otherwise.
        /// Side effects: removes peerId from peer dictionary and appends delta when present.
        /// </remarks>
        public bool TryRemovePeer(int peerId, long serverTick, out ReconnectSnapshotDelta delta)
        {
            Contract.Requires(peerId > 0, "peerId must be > 0");
            Contract.Requires(serverTick >= ServerTick, "serverTick must be >= current ServerTick");

            if (!_peerStates.Remove(peerId))
            {
                delta = null;
                return false;
            }

            delta = CommitDelta(
                serverTick,
                addedDestroyed: null,
                addedCrops: null,
                addedOres: null,
                upsertedWeather: null,
                clearedWeatherRegions: null,
                upsertedPeers: null,
                removedPeers: new[] { peerId });
            return true;
        }

        /// <summary>
        /// Advances authoritative simulation ticks, decrementing all weather override timers and peer roll cooldowns deterministically.
        /// </summary>
        /// <remarks>
        /// Pre: elapsedTicks &gt; 0.
        /// Post: ServerTick increased by elapsedTicks; expired weather overrides (duration == 0 and cooldown == 0) are cleared;
        ///       all updated weather overrides and peers are recorded in a single atomic delta.
        /// Side effects: mutates ServerTick, weather overrides, peer states, CurrentSequence, CurrentStateHash, and delta log.
        /// </remarks>
        public ReconnectSnapshotDelta AdvanceSimulationTicks(int elapsedTicks)
        {
            Contract.Requires(elapsedTicks > 0, "elapsedTicks must be > 0");

            long nextTick = ServerTick + elapsedTicks;

            var upsertedWeather = new List<RegionWeatherOverrideState>();
            var clearedWeather = new List<string>();
            if (_weatherOverrides.Count > 0)
            {
                var regionKeys = new List<string>(_weatherOverrides.Keys);
                regionKeys.Sort(StringComparer.Ordinal);
                for (int i = 0; i < regionKeys.Count; i++)
                {
                    string key = regionKeys[i];
                    RegionWeatherOverrideState current = _weatherOverrides[key];
                    RegionWeatherOverrideState advanced = current.AdvanceTicks(elapsedTicks);
                    if (advanced.RemainingDurationTicks == 0 && advanced.CooldownRemainingTicks == 0)
                    {
                        _weatherOverrides.Remove(key);
                        clearedWeather.Add(key);
                    }
                    else if (!advanced.Equals(current))
                    {
                        _weatherOverrides[key] = advanced;
                        upsertedWeather.Add(advanced);
                    }
                }
            }

            var upsertedPeers = new List<ReconnectPeerAuthoritativeState>();
            if (_peerStates.Count > 0)
            {
                var peerKeys = new List<int>(_peerStates.Keys);
                peerKeys.Sort();
                for (int i = 0; i < peerKeys.Count; i++)
                {
                    int peerId = peerKeys[i];
                    ReconnectPeerAuthoritativeState current = _peerStates[peerId];
                    ReconnectPeerAuthoritativeState advanced = current.AdvanceTicks(elapsedTicks);
                    if (!advanced.Equals(current))
                    {
                        _peerStates[peerId] = advanced;
                        upsertedPeers.Add(advanced);
                    }
                }
            }

            return CommitDelta(
                nextTick,
                addedDestroyed: null,
                addedCrops: null,
                addedOres: null,
                upsertedWeather: upsertedWeather,
                clearedWeatherRegions: clearedWeather,
                upsertedPeers: upsertedPeers,
                removedPeers: null);
        }

        /// <summary>Captures an immutable full authoritative snapshot of the current world and peer state.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returned snapshot's StateHash equals CurrentStateHash and passes JoinInProgressSnapshotHasher.VerifySnapshotHash.
        /// Side effects: allocates snapshot arrays.
        /// </remarks>
        public JoinInProgressFullSnapshot CaptureFullSnapshot()
        {
            return new JoinInProgressFullSnapshot(
                JoinInProgressFullSnapshot.CurrentSchemaVersion,
                PlanetSeed,
                ServerTick,
                CurrentSequence,
                _destroyedObjectIds,
                _harvestedCropIds,
                _harvestedOreVeinIds,
                _weatherOverrides.Values,
                _peerStates.Values,
                CurrentStateHash);
        }

        /// <summary>
        /// Builds the optimal synchronization package (UpToDate, DeltaCatchUp, or FullSnapshot) for a joining or reconnecting client.
        /// </summary>
        /// <remarks>
        /// Pre: none (negative clientLastKnownSequence represents a fresh Join-in-Progress client).
        /// Post: returns UpToDate if clientLastKnownSequence == CurrentSequence;
        ///       DeltaCatchUp if clientLastKnownSequence is within the retained delta window;
        ///       FullSnapshot otherwise (new joiner, evicted delta window, or sequence ahead of host).
        /// Side effects: allocates package payload.
        /// </remarks>
        public ReconnectSyncPackage BuildCatchUpPackage(long clientLastKnownSequence)
        {
            if (clientLastKnownSequence == CurrentSequence)
            {
                return ReconnectSyncPackage.UpToDate(PlanetSeed, CurrentSequence, ServerTick, CurrentStateHash);
            }

            if (clientLastKnownSequence < 0 || clientLastKnownSequence > CurrentSequence || _deltaLog.Count == 0)
            {
                return ReconnectSyncPackage.Full(CaptureFullSnapshot());
            }

            long earliestBaseSequence = _deltaLog[0].FromSequence;
            if (clientLastKnownSequence < earliestBaseSequence)
            {
                return ReconnectSyncPackage.Full(CaptureFullSnapshot());
            }

            int startIndex = (int)(clientLastKnownSequence - earliestBaseSequence);
            if (startIndex < 0 || startIndex >= _deltaLog.Count || _deltaLog[startIndex].FromSequence != clientLastKnownSequence)
            {
                return ReconnectSyncPackage.Full(CaptureFullSnapshot());
            }

            var deltas = new List<ReconnectSnapshotDelta>(_deltaLog.Count - startIndex);
            for (int i = startIndex; i < _deltaLog.Count; i++)
            {
                deltas.Add(_deltaLog[i]);
            }

            return ReconnectSyncPackage.DeltaCatchUp(
                PlanetSeed,
                CurrentSequence,
                ServerTick,
                CurrentStateHash,
                deltas);
        }

        /// <summary>Recomputes the canonical 64-bit FNV-1a lowercase hex digest of the store's current state.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns 16-character lowercase hex string matching CurrentStateHash.
        /// Side effects: allocates temporary sorted arrays for canonical hashing.
        /// </remarks>
        public string ComputeCurrentStateHash()
        {
            string[] destroyed = JoinInProgressSnapshotHasher.CanonicalizeIds(_destroyedObjectIds);
            string[] crops = JoinInProgressSnapshotHasher.CanonicalizeIds(_harvestedCropIds);
            string[] ores = JoinInProgressSnapshotHasher.CanonicalizeIds(_harvestedOreVeinIds);
            RegionWeatherOverrideState[] weather = JoinInProgressSnapshotHasher.CanonicalizeWeatherOverrides(_weatherOverrides.Values);
            ReconnectPeerAuthoritativeState[] peers = JoinInProgressSnapshotHasher.CanonicalizePeerStates(_peerStates.Values);

            return JoinInProgressSnapshotHasher.ComputeStateHash(
                JoinInProgressFullSnapshot.CurrentSchemaVersion,
                PlanetSeed,
                ServerTick,
                CurrentSequence,
                destroyed,
                crops,
                ores,
                weather,
                peers);
        }

        private ReconnectSnapshotDelta CommitDelta(
            long serverTick,
            IEnumerable<string> addedDestroyed,
            IEnumerable<string> addedCrops,
            IEnumerable<string> addedOres,
            IEnumerable<RegionWeatherOverrideState> upsertedWeather,
            IEnumerable<string> clearedWeatherRegions,
            IEnumerable<ReconnectPeerAuthoritativeState> upsertedPeers,
            IEnumerable<int> removedPeers)
        {
            long fromSequence = CurrentSequence;
            long nextSequence = fromSequence + 1;
            ServerTick = serverTick;
            CurrentSequence = nextSequence;
            CurrentStateHash = ComputeCurrentStateHash();

            var delta = new ReconnectSnapshotDelta(
                fromSequence,
                nextSequence,
                serverTick,
                addedDestroyed,
                addedCrops,
                addedOres,
                upsertedWeather,
                clearedWeatherRegions,
                upsertedPeers,
                removedPeers,
                CurrentStateHash);

            _deltaLog.Add(delta);
            while (_deltaLog.Count > MaxRetainedDeltas)
            {
                _deltaLog.RemoveAt(0);
            }

            return delta;
        }
    }

    /// <summary>
    /// Client-side replicator that applies full snapshots and delta catch-up packages idempotently with atomic hash verification (P6-07).
    /// </summary>
    /// <remarks>
    /// Pre: constructed with expected session PlanetSeed.
    /// Post: guarantees atomic state transitions; invalid or hash-mismatched deltas never corrupt committed client state.
    /// Side effects: mutates replicated client collections only on verified Apply calls.
    /// </remarks>
    public sealed class ReconnectSnapshotClientReplicator
    {
        private HashSet<string> _destroyedObjectIds = new HashSet<string>(StringComparer.Ordinal);
        private HashSet<string> _harvestedCropIds = new HashSet<string>(StringComparer.Ordinal);
        private HashSet<string> _harvestedOreVeinIds = new HashSet<string>(StringComparer.Ordinal);
        private Dictionary<string, RegionWeatherOverrideState> _weatherOverrides =
            new Dictionary<string, RegionWeatherOverrideState>(StringComparer.Ordinal);
        private Dictionary<int, ReconnectPeerAuthoritativeState> _peerStates =
            new Dictionary<int, ReconnectPeerAuthoritativeState>();

        /// <summary>Creates an unsynchronized client replicator bound to <paramref name="planetSeed"/>.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: HasSynchronized == false; CurrentSequence == -1; ServerTick == 0; CurrentStateHash == string.Empty.
        /// Side effects: initializes empty state collections.
        /// </remarks>
        public ReconnectSnapshotClientReplicator(ulong planetSeed)
        {
            PlanetSeed = planetSeed;
            CurrentSequence = -1;
            ServerTick = 0;
            CurrentStateHash = string.Empty;
        }

        /// <summary>Expected session planet seed.</summary>
        /// <remarks>Pre: none. Post: immutable ulong. Side effects: none.</remarks>
        public ulong PlanetSeed { get; }

        /// <summary>True once at least one valid full snapshot has been applied.</summary>
        /// <remarks>Pre: none. Post: true iff CurrentSequence &gt;= 0. Side effects: none.</remarks>
        public bool HasSynchronized => CurrentSequence >= 0;

        /// <summary>Last committed authoritative sequence number (-1 before initial snapshot).</summary>
        /// <remarks>Pre: none. Post: &gt;= -1. Side effects: none.</remarks>
        public long CurrentSequence { get; private set; }

        /// <summary>Last committed authoritative server tick.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public long ServerTick { get; private set; }

        /// <summary>Last verified canonical 64-bit FNV-1a lowercase hex digest (empty before initial sync).</summary>
        /// <remarks>Pre: none. Post: 16-char hex string when HasSynchronized is true. Side effects: none.</remarks>
        public string CurrentStateHash { get; private set; }

        /// <summary>Applies a full authoritative snapshot with hash verification and idempotent replay handling.</summary>
        /// <remarks>
        /// Pre: none (null or invalid snapshots return InvalidPayload or HashMismatchRequiresResync cleanly).
        /// Post: on Applied, local state exactly equals snapshot and CurrentStateHash == snapshot.StateHash;
        ///       on AlreadyAppliedIdempotent or error, existing committed state is preserved untouched.
        /// Side effects: replaces replicated state collections on Applied.
        /// </remarks>
        public ReconnectApplyStatus ApplyFullSnapshot(JoinInProgressFullSnapshot snapshot, bool forceResync = false)
        {
            if (snapshot == null
                || snapshot.PlanetSeed != PlanetSeed
                || snapshot.SchemaVersion != JoinInProgressFullSnapshot.CurrentSchemaVersion)
            {
                return ReconnectApplyStatus.InvalidPayload;
            }

            if (!JoinInProgressSnapshotHasher.VerifySnapshotHash(snapshot))
            {
                return ReconnectApplyStatus.HashMismatchRequiresResync;
            }

            if (!forceResync && HasSynchronized && snapshot.SequenceNumber <= CurrentSequence)
            {
                if (snapshot.SequenceNumber == CurrentSequence
                    && !string.Equals(CurrentStateHash, snapshot.StateHash, StringComparison.OrdinalIgnoreCase))
                {
                    return ReconnectApplyStatus.HashMismatchRequiresResync;
                }

                return ReconnectApplyStatus.AlreadyAppliedIdempotent;
            }

            var nextDestroyed = new HashSet<string>(snapshot.DestroyedObjectIds, StringComparer.Ordinal);
            var nextCrops = new HashSet<string>(snapshot.HarvestedCropIds, StringComparer.Ordinal);
            var nextOres = new HashSet<string>(snapshot.HarvestedOreVeinIds, StringComparer.Ordinal);
            var nextWeather = new Dictionary<string, RegionWeatherOverrideState>(StringComparer.Ordinal);
            for (int i = 0; i < snapshot.RegionWeatherOverrides.Count; i++)
            {
                RegionWeatherOverrideState w = snapshot.RegionWeatherOverrides[i];
                nextWeather[w.RegionId] = w;
            }

            var nextPeers = new Dictionary<int, ReconnectPeerAuthoritativeState>();
            for (int i = 0; i < snapshot.PeerStates.Count; i++)
            {
                ReconnectPeerAuthoritativeState p = snapshot.PeerStates[i];
                nextPeers[p.PeerId] = p;
            }

            _destroyedObjectIds = nextDestroyed;
            _harvestedCropIds = nextCrops;
            _harvestedOreVeinIds = nextOres;
            _weatherOverrides = nextWeather;
            _peerStates = nextPeers;
            ServerTick = snapshot.ServerTick;
            CurrentSequence = snapshot.SequenceNumber;
            CurrentStateHash = snapshot.StateHash;

            return ReconnectApplyStatus.Applied;
        }

        /// <summary>
        /// Applies a single authoritative delta with idempotent replay, sequence gap detection, and atomic hash-verified rollback.
        /// </summary>
        /// <remarks>
        /// Pre: none (null delta returns InvalidPayload).
        /// Post: returns AlreadyAppliedIdempotent when delta.SequenceNumber &lt;= CurrentSequence;
        ///       returns SequenceGapRequiresResync when unsynchronized or sequence is non-contiguous;
        ///       returns HashMismatchRequiresResync without modifying state if recomputed hash differs from ExpectedResultHash;
        ///       commits state and returns Applied on exact match.
        /// Side effects: updates replicated state only on Applied.
        /// </remarks>
        public ReconnectApplyStatus ApplyDelta(ReconnectSnapshotDelta delta)
        {
            if (delta == null)
            {
                return ReconnectApplyStatus.InvalidPayload;
            }

            if (!HasSynchronized)
            {
                return ReconnectApplyStatus.SequenceGapRequiresResync;
            }

            if (delta.SequenceNumber <= CurrentSequence)
            {
                return ReconnectApplyStatus.AlreadyAppliedIdempotent;
            }

            if (delta.FromSequence != CurrentSequence || delta.SequenceNumber != CurrentSequence + 1)
            {
                return ReconnectApplyStatus.SequenceGapRequiresResync;
            }

            if (delta.ServerTick < ServerTick)
            {
                return ReconnectApplyStatus.InvalidPayload;
            }

            var candidateDestroyed = new HashSet<string>(_destroyedObjectIds, StringComparer.Ordinal);
            for (int i = 0; i < delta.AddedDestroyedObjectIds.Count; i++)
            {
                candidateDestroyed.Add(delta.AddedDestroyedObjectIds[i]);
            }

            var candidateCrops = new HashSet<string>(_harvestedCropIds, StringComparer.Ordinal);
            for (int i = 0; i < delta.AddedHarvestedCropIds.Count; i++)
            {
                candidateCrops.Add(delta.AddedHarvestedCropIds[i]);
            }

            var candidateOres = new HashSet<string>(_harvestedOreVeinIds, StringComparer.Ordinal);
            for (int i = 0; i < delta.AddedHarvestedOreVeinIds.Count; i++)
            {
                candidateOres.Add(delta.AddedHarvestedOreVeinIds[i]);
            }

            var candidateWeather = new Dictionary<string, RegionWeatherOverrideState>(_weatherOverrides, StringComparer.Ordinal);
            for (int i = 0; i < delta.ClearedWeatherRegionIds.Count; i++)
            {
                candidateWeather.Remove(delta.ClearedWeatherRegionIds[i]);
            }

            for (int i = 0; i < delta.UpsertedWeatherOverrides.Count; i++)
            {
                RegionWeatherOverrideState w = delta.UpsertedWeatherOverrides[i];
                candidateWeather[w.RegionId] = w;
            }

            var candidatePeers = new Dictionary<int, ReconnectPeerAuthoritativeState>(_peerStates);
            for (int i = 0; i < delta.RemovedPeerIds.Count; i++)
            {
                candidatePeers.Remove(delta.RemovedPeerIds[i]);
            }

            for (int i = 0; i < delta.UpsertedPeerStates.Count; i++)
            {
                ReconnectPeerAuthoritativeState p = delta.UpsertedPeerStates[i];
                candidatePeers[p.PeerId] = p;
            }

            string candidateHash = JoinInProgressSnapshotHasher.ComputeStateHash(
                JoinInProgressFullSnapshot.CurrentSchemaVersion,
                PlanetSeed,
                delta.ServerTick,
                delta.SequenceNumber,
                JoinInProgressSnapshotHasher.CanonicalizeIds(candidateDestroyed),
                JoinInProgressSnapshotHasher.CanonicalizeIds(candidateCrops),
                JoinInProgressSnapshotHasher.CanonicalizeIds(candidateOres),
                JoinInProgressSnapshotHasher.CanonicalizeWeatherOverrides(candidateWeather.Values),
                JoinInProgressSnapshotHasher.CanonicalizePeerStates(candidatePeers.Values));

            if (!string.Equals(candidateHash, delta.ExpectedResultHash, StringComparison.OrdinalIgnoreCase))
            {
                return ReconnectApplyStatus.HashMismatchRequiresResync;
            }

            _destroyedObjectIds = candidateDestroyed;
            _harvestedCropIds = candidateCrops;
            _harvestedOreVeinIds = candidateOres;
            _weatherOverrides = candidateWeather;
            _peerStates = candidatePeers;
            ServerTick = delta.ServerTick;
            CurrentSequence = delta.SequenceNumber;
            CurrentStateHash = candidateHash;

            return ReconnectApplyStatus.Applied;
        }

        /// <summary>Applies a host-generated <see cref="ReconnectSyncPackage"/> (UpToDate, DeltaCatchUp, or FullSnapshot).</summary>
        /// <remarks>
        /// Pre: none (null or mismatched-seed packages return InvalidPayload).
        /// Post: converges client state to package.AuthoritativeSequence and verifies package.AuthoritativeStateHash.
        /// Side effects: mutates replicated state according to package mode on valid payloads.
        /// </remarks>
        public ReconnectApplyStatus ApplySyncPackage(ReconnectSyncPackage package)
        {
            if (package == null || package.PlanetSeed != PlanetSeed)
            {
                return ReconnectApplyStatus.InvalidPayload;
            }

            switch (package.Mode)
            {
                case ReconnectSyncMode.FullSnapshot:
                    return ApplyFullSnapshot(package.FullSnapshot, forceResync: false);

                case ReconnectSyncMode.UpToDate:
                    if (!HasSynchronized || CurrentSequence != package.AuthoritativeSequence)
                    {
                        return ReconnectApplyStatus.SequenceGapRequiresResync;
                    }

                    if (!string.Equals(CurrentStateHash, package.AuthoritativeStateHash, StringComparison.OrdinalIgnoreCase))
                    {
                        return ReconnectApplyStatus.HashMismatchRequiresResync;
                    }

                    return ReconnectApplyStatus.VerifiedUpToDate;

                case ReconnectSyncMode.DeltaCatchUp:
                    bool appliedAny = false;
                    for (int i = 0; i < package.Deltas.Count; i++)
                    {
                        ReconnectApplyStatus step = ApplyDelta(package.Deltas[i]);
                        if (step == ReconnectApplyStatus.Applied)
                        {
                            appliedAny = true;
                            continue;
                        }

                        if (step == ReconnectApplyStatus.AlreadyAppliedIdempotent)
                        {
                            continue;
                        }

                        return step;
                    }

                    if (CurrentSequence == package.AuthoritativeSequence
                        && !string.Equals(CurrentStateHash, package.AuthoritativeStateHash, StringComparison.OrdinalIgnoreCase))
                    {
                        return ReconnectApplyStatus.HashMismatchRequiresResync;
                    }

                    return appliedAny ? ReconnectApplyStatus.Applied : ReconnectApplyStatus.AlreadyAppliedIdempotent;

                default:
                    return ReconnectApplyStatus.InvalidPayload;
            }
        }

        /// <summary>Returns true if the specified scene object ID is marked destroyed in replicated state.</summary>
        /// <remarks>Pre: objectId non-whitespace. Post: boolean membership result. Side effects: none.</remarks>
        public bool IsObjectDestroyed(string objectId)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(objectId), "objectId must be non-empty");
            return _destroyedObjectIds.Contains(objectId.Trim());
        }

        /// <summary>Returns true if the specified crop ID is marked harvested in replicated state.</summary>
        /// <remarks>Pre: cropId non-whitespace. Post: boolean membership result. Side effects: none.</remarks>
        public bool IsCropHarvested(string cropId)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(cropId), "cropId must be non-empty");
            return _harvestedCropIds.Contains(cropId.Trim());
        }

        /// <summary>Returns true if the specified ore vein ID is marked harvested in replicated state.</summary>
        /// <remarks>Pre: oreVeinId non-whitespace. Post: boolean membership result. Side effects: none.</remarks>
        public bool IsOreVeinHarvested(string oreVeinId)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(oreVeinId), "oreVeinId must be non-empty");
            return _harvestedOreVeinIds.Contains(oreVeinId.Trim());
        }

        /// <summary>Attempts to retrieve the active authoritative weather override for <paramref name="regionId"/>.</summary>
        /// <remarks>Pre: regionId non-whitespace. Post: returns true and outputs state iff region has an active override/cooldown. Side effects: none.</remarks>
        public bool TryGetRegionWeatherOverride(string regionId, out RegionWeatherOverrideState state)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(regionId), "regionId must be non-empty");
            return _weatherOverrides.TryGetValue(regionId.Trim(), out state);
        }

        /// <summary>Attempts to retrieve the authoritative cooldown and stealth speed record for <paramref name="peerId"/>.</summary>
        /// <remarks>Pre: peerId &gt; 0. Post: returns true and outputs state iff peer is tracked. Side effects: none.</remarks>
        public bool TryGetPeerState(int peerId, out ReconnectPeerAuthoritativeState state)
        {
            Contract.Requires(peerId > 0, "peerId must be > 0");
            return _peerStates.TryGetValue(peerId, out state);
        }

        /// <summary>Exports the client's current replicated state as an immutable <see cref="JoinInProgressFullSnapshot"/>.</summary>
        /// <remarks>
        /// Pre: HasSynchronized == true.
        /// Post: returned snapshot matches local replicated state and CurrentStateHash.
        /// Side effects: allocates snapshot arrays.
        /// </remarks>
        public JoinInProgressFullSnapshot CaptureLocalSnapshot()
        {
            Contract.Requires(HasSynchronized, "client replicator must be synchronized before capturing snapshot");
            return new JoinInProgressFullSnapshot(
                JoinInProgressFullSnapshot.CurrentSchemaVersion,
                PlanetSeed,
                ServerTick,
                CurrentSequence,
                _destroyedObjectIds,
                _harvestedCropIds,
                _harvestedOreVeinIds,
                _weatherOverrides.Values,
                _peerStates.Values,
                CurrentStateHash);
        }
    }
}
