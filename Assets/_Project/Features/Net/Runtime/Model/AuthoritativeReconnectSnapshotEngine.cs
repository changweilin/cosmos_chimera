using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Net.Api;

namespace Cosmimera.Net.Runtime.Model
{
    /// <summary>Snapshot synchronization mode selected for a joining or reconnecting peer.</summary>
    /// <remarks>Pre: none. Post: stable enum values. Side effects: none.</remarks>
    public enum ReconnectSnapshotMode
    {
        /// <summary>Full authoritative snapshot replacing all client replicated state.</summary>
        Full = 0,

        /// <summary>Incremental delta containing only peer records changed since the client's last acknowledged tick.</summary>
        Delta = 1,
    }

    /// <summary>Outcome of applying an authoritative reconnect snapshot package on a client.</summary>
    /// <remarks>Pre: none. Post: stable enum values. Side effects: none.</remarks>
    public enum ReconnectSnapshotApplyStatus
    {
        /// <summary>Full authoritative snapshot applied cleanly.</summary>
        AppliedFull = 0,

        /// <summary>Incremental delta snapshot applied cleanly.</summary>
        AppliedDelta = 1,

        /// <summary>Duplicate tick already applied; ignored idempotently.</summary>
        IgnoredDuplicateTick = 2,

        /// <summary>Rejected because package tick is older than the client's applied tick.</summary>
        RejectedStaleTick = 3,

        /// <summary>Rejected because delta base tick does not match client's last applied tick or world epoch differs.</summary>
        RejectedEpochOrBaseMismatch = 4,

        /// <summary>Rejected because FNV-1a digest or peer capacity invariant failed.</summary>
        RejectedCorruptDigest = 5,
    }

    /// <summary>Authoritative per-peer combat and cooldown state using integer permille (0..1000) for cross-platform determinism.</summary>
    /// <remarks>Pre: peerId &gt; 0; maxHp &gt; 0; cooldown permille in 0..1000. Post: immutable struct. Side effects: none.</remarks>
    public readonly struct AuthoritativePeerState
    {
        /// <summary>Creates an authoritative per-peer state record.</summary>
        /// <remarks>
        /// Pre: peerId &gt; 0; maxHp &gt; 0; hp in 0..maxHp; rollCooldownPermille and moveCooldownPermille in 0..1000; activeCreatureIndex in 0..3.
        /// Post: immutable struct initialized.
        /// Side effects: none.
        /// </remarks>
        public AuthoritativePeerState(
            int peerId,
            int hp,
            int maxHp,
            int rollCooldownPermille,
            int moveCooldownPermille,
            int activeCreatureIndex,
            bool inSafeZone,
            ulong lastModifiedTick)
        {
            Contract.Requires(peerId > 0, "peerId must be > 0");
            Contract.Requires(maxHp > 0, "maxHp must be > 0");
            Contract.Requires(hp >= 0 && hp <= maxHp, "hp must be in 0..maxHp");
            Contract.Requires(rollCooldownPermille >= 0 && rollCooldownPermille <= 1000, "rollCooldownPermille must be in 0..1000");
            Contract.Requires(moveCooldownPermille >= 0 && moveCooldownPermille <= 1000, "moveCooldownPermille must be in 0..1000");
            Contract.Requires(activeCreatureIndex >= 0 && activeCreatureIndex <= 3, "activeCreatureIndex must be in 0..3");

            PeerId = peerId;
            Hp = hp;
            MaxHp = maxHp;
            RollCooldownPermille = rollCooldownPermille;
            MoveCooldownPermille = moveCooldownPermille;
            ActiveCreatureIndex = activeCreatureIndex;
            InSafeZone = inSafeZone;
            LastModifiedTick = lastModifiedTick;
        }

        /// <summary>Unique peer identifier.</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public int PeerId { get; }

        /// <summary>Current authoritative HP (0..MaxHp).</summary>
        /// <remarks>Pre: none. Post: 0..MaxHp. Side effects: none.</remarks>
        public int Hp { get; }

        /// <summary>Maximum authoritative HP.</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public int MaxHp { get; }

        /// <summary>Remaining sprint/roll cooldown in permille (0 = ready, 1000 = full cooldown).</summary>
        /// <remarks>Pre: none. Post: 0..1000. Side effects: none.</remarks>
        public int RollCooldownPermille { get; }

        /// <summary>Remaining signature move cooldown in permille (0 = ready, 1000 = full cooldown).</summary>
        /// <remarks>Pre: none. Post: 0..1000. Side effects: none.</remarks>
        public int MoveCooldownPermille { get; }

        /// <summary>Active battle slot index (0..3).</summary>
        /// <remarks>Pre: none. Post: 0..3. Side effects: none.</remarks>
        public int ActiveCreatureIndex { get; }

        /// <summary>Whether peer is currently inside a settlement safe zone.</summary>
        /// <remarks>Pre: none. Post: boolean flag. Side effects: none.</remarks>
        public bool InSafeZone { get; }

        /// <summary>Server simulation tick when this peer record last changed.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public ulong LastModifiedTick { get; }
    }

    /// <summary>Authoritative reconnect/JIP snapshot package anchored to world epoch, planDiscrete hash, and settlement hash.</summary>
    /// <remarks>Pre: constructed with valid hashes and peer records (&lt;= 4 players per multiplayer.md). Post: immutable with FNV-1a digest. Side effects: none.</remarks>
    public sealed class AuthoritativeReconnectPackage
    {
        /// <summary>Maximum supported players per room (multiplayer.md &amp; dedicated-server-config.schema.json).</summary>
        /// <remarks>Pre: none. Post: constant 4. Side effects: none.</remarks>
        public const int MaxRoomPlayers = 4;

        private readonly AuthoritativePeerState[] _peers;

        /// <summary>Creates an authoritative reconnect snapshot package.</summary>
        /// <remarks>
        /// Pre: mode defined; worldEpoch &gt; 0; serverTick &gt; 0; peers non-null with count &lt;= MaxRoomPlayers;
        ///      activeBossMaxHp &gt;= 0; activeBossHp in 0..activeBossMaxHp; completedQuestCount &gt;= 0.
        /// Post: immutable package with deterministic Digest computed.
        /// Side effects: none.
        /// </remarks>
        public AuthoritativeReconnectPackage(
            ReconnectSnapshotMode mode,
            ulong worldEpoch,
            ulong planDiscreteHash,
            ulong settlementLayoutHash,
            ulong baseTick,
            ulong serverTick,
            int activeBossHp,
            int activeBossMaxHp,
            int completedQuestCount,
            int seasonIndex,
            string weatherId,
            IReadOnlyList<AuthoritativePeerState> peers,
            ulong? overrideDigest = null)
        {
            Contract.Requires(Enum.IsDefined(typeof(ReconnectSnapshotMode), mode), "mode must be defined");
            Contract.Requires(worldEpoch > 0UL, "worldEpoch must be > 0");
            Contract.Requires(serverTick > 0UL, "serverTick must be > 0");
            Contract.Requires(baseTick <= serverTick, "baseTick must be <= serverTick");
            Contract.Requires(activeBossMaxHp >= 0, "activeBossMaxHp must be >= 0");
            Contract.Requires(activeBossHp >= 0 && activeBossHp <= activeBossMaxHp, "activeBossHp must be in 0..activeBossMaxHp");
            Contract.Requires(completedQuestCount >= 0, "completedQuestCount must be >= 0");
            Contract.Requires(seasonIndex >= 0 && seasonIndex <= 3, "seasonIndex must be in 0..3");
            Contract.Requires(peers != null && peers.Count <= MaxRoomPlayers, "peers count must be 0..4");

            Mode = mode;
            WorldEpoch = worldEpoch;
            PlanDiscreteHash = planDiscreteHash;
            SettlementLayoutHash = settlementLayoutHash;
            BaseTick = baseTick;
            ServerTick = serverTick;
            ActiveBossHp = activeBossHp;
            ActiveBossMaxHp = activeBossMaxHp;
            CompletedQuestCount = completedQuestCount;
            SeasonIndex = seasonIndex;
            WeatherId = string.IsNullOrWhiteSpace(weatherId) ? "clear" : weatherId.Trim();

            _peers = new AuthoritativePeerState[peers.Count];
            for (int i = 0; i < peers.Count; i++)
            {
                _peers[i] = peers[i];
            }

            Array.Sort(_peers, (a, b) => a.PeerId.CompareTo(b.PeerId));
            Digest = overrideDigest ?? ComputeDigest();
        }

        /// <summary>Whether this package is a Full snapshot or an incremental Delta.</summary>
        /// <remarks>Pre: none. Post: defined enum value. Side effects: none.</remarks>
        public ReconnectSnapshotMode Mode { get; }

        /// <summary>Authoritative world epoch this snapshot belongs to.</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public ulong WorldEpoch { get; }

        /// <summary>Anchored planDiscrete hash.</summary>
        /// <remarks>Pre: none. Post: 64-bit hash. Side effects: none.</remarks>
        public ulong PlanDiscreteHash { get; }

        /// <summary>Anchored SettlementPlanner.Hash.</summary>
        /// <remarks>Pre: none. Post: 64-bit hash. Side effects: none.</remarks>
        public ulong SettlementLayoutHash { get; }

        /// <summary>Client acknowledged tick for Delta mode (0 for Full mode).</summary>
        /// <remarks>Pre: none. Post: &lt;= ServerTick. Side effects: none.</remarks>
        public ulong BaseTick { get; }

        /// <summary>Authoritative server tick represented by this package.</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public ulong ServerTick { get; }

        /// <summary>Authoritative active boss HP (0 when no boss active or defeated).</summary>
        /// <remarks>Pre: none. Post: 0..ActiveBossMaxHp. Side effects: none.</remarks>
        public int ActiveBossHp { get; }

        /// <summary>Authoritative active boss max HP.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int ActiveBossMaxHp { get; }

        /// <summary>Completed shared run quest count.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int CompletedQuestCount { get; }

        /// <summary>Active planet season index (0..3).</summary>
        /// <remarks>Pre: none. Post: 0..3. Side effects: none.</remarks>
        public int SeasonIndex { get; }

        /// <summary>Active weather identifier.</summary>
        /// <remarks>Pre: none. Post: non-empty. Side effects: none.</remarks>
        public string WeatherId { get; }

        /// <summary>Sorted authoritative peer states included in this package.</summary>
        /// <remarks>Pre: none. Post: count 0..4. Side effects: none.</remarks>
        public IReadOnlyList<AuthoritativePeerState> Peers => _peers;

        /// <summary>64-bit FNV-1a integrity digest carried by this package.</summary>
        /// <remarks>Pre: none. Post: equals ComputeDigest() unless tampered. Side effects: none.</remarks>
        public ulong Digest { get; }

        /// <summary>Computes the canonical 64-bit FNV-1a integrity digest over all fields.</summary>
        /// <remarks>Pre: none. Post: deterministic 64-bit hash. Side effects: none.</remarks>
        public ulong ComputeDigest()
        {
            ulong h = AuthoritativeWorldSyncHasher.OffsetBasis64;
            h = AuthoritativeWorldSyncHasher.MixInt32(h, (int)Mode);
            h = AuthoritativeWorldSyncHasher.MixUInt64(h, WorldEpoch);
            h = AuthoritativeWorldSyncHasher.MixUInt64(h, PlanDiscreteHash);
            h = AuthoritativeWorldSyncHasher.MixUInt64(h, SettlementLayoutHash);
            h = AuthoritativeWorldSyncHasher.MixUInt64(h, BaseTick);
            h = AuthoritativeWorldSyncHasher.MixUInt64(h, ServerTick);
            h = AuthoritativeWorldSyncHasher.MixInt32(h, ActiveBossHp);
            h = AuthoritativeWorldSyncHasher.MixInt32(h, ActiveBossMaxHp);
            h = AuthoritativeWorldSyncHasher.MixInt32(h, CompletedQuestCount);
            h = AuthoritativeWorldSyncHasher.MixInt32(h, SeasonIndex);
            h = AuthoritativeWorldSyncHasher.MixString(h, WeatherId);
            h = AuthoritativeWorldSyncHasher.MixInt32(h, _peers.Length);
            for (int i = 0; i < _peers.Length; i++)
            {
                AuthoritativePeerState p = _peers[i];
                h = AuthoritativeWorldSyncHasher.MixInt32(h, p.PeerId);
                h = AuthoritativeWorldSyncHasher.MixInt32(h, p.Hp);
                h = AuthoritativeWorldSyncHasher.MixInt32(h, p.MaxHp);
                h = AuthoritativeWorldSyncHasher.MixInt32(h, p.RollCooldownPermille);
                h = AuthoritativeWorldSyncHasher.MixInt32(h, p.MoveCooldownPermille);
                h = AuthoritativeWorldSyncHasher.MixInt32(h, p.ActiveCreatureIndex);
                h = AuthoritativeWorldSyncHasher.MixInt32(h, p.InSafeZone ? 1 : 0);
                h = AuthoritativeWorldSyncHasher.MixUInt64(h, p.LastModifiedTick);
            }

            return h;
        }
    }

    /// <summary>
    /// Host-side pure C# authoritative state store that builds Full or Delta reconnect/JIP snapshot packages
    /// anchored to the host's world epoch, planDiscrete hash, and settlement hash.
    /// </summary>
    /// <remarks>
    /// Pre: maxPlayers in 1..4; deltaWindowTicks &gt; 0.
    /// Post: automatically falls back to Full snapshot when epoch changed or client tick fell outside delta window.
    /// Side effects: updates authoritative peer and run state on mutation methods.
    /// </remarks>
    public sealed class AuthoritativeReconnectHost
    {
        private readonly Dictionary<int, AuthoritativePeerState> _peers = new Dictionary<int, AuthoritativePeerState>();

        /// <summary>Creates a host reconnect snapshot store.</summary>
        /// <remarks>
        /// Pre: worldEpoch &gt; 0; maxPlayers in 1..4; deltaWindowTicks &gt; 0.
        /// Post: initialized at serverTick 1 with empty peer set.
        /// Side effects: none.
        /// </remarks>
        public AuthoritativeReconnectHost(
            ulong worldEpoch,
            ulong planDiscreteHash,
            ulong settlementLayoutHash,
            int maxPlayers = 4,
            ulong deltaWindowTicks = 300UL)
        {
            Contract.Requires(worldEpoch > 0UL, "worldEpoch must be > 0");
            Contract.Requires(maxPlayers >= 1 && maxPlayers <= AuthoritativeReconnectPackage.MaxRoomPlayers,
                "maxPlayers must be in 1..4");
            Contract.Requires(deltaWindowTicks > 0UL, "deltaWindowTicks must be > 0");

            WorldEpoch = worldEpoch;
            PlanDiscreteHash = planDiscreteHash;
            SettlementLayoutHash = settlementLayoutHash;
            MaxPlayers = maxPlayers;
            DeltaWindowTicks = deltaWindowTicks;
            CurrentTick = 1UL;
            WeatherId = "clear";
        }

        /// <summary>Current authoritative world epoch.</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public ulong WorldEpoch { get; private set; }

        /// <summary>Current authoritative planDiscrete hash.</summary>
        /// <remarks>Pre: none. Post: 64-bit hash. Side effects: none.</remarks>
        public ulong PlanDiscreteHash { get; private set; }

        /// <summary>Current authoritative SettlementPlanner.Hash.</summary>
        /// <remarks>Pre: none. Post: 64-bit hash. Side effects: none.</remarks>
        public ulong SettlementLayoutHash { get; private set; }

        /// <summary>Maximum allowed players in this room (1..4).</summary>
        /// <remarks>Pre: none. Post: 1..4. Side effects: none.</remarks>
        public int MaxPlayers { get; }

        /// <summary>Maximum tick gap eligible for incremental Delta sync before falling back to Full snapshot.</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public ulong DeltaWindowTicks { get; }

        /// <summary>Current authoritative simulation tick.</summary>
        /// <remarks>Pre: none. Post: monotonically increasing &gt;= 1. Side effects: none.</remarks>
        public ulong CurrentTick { get; private set; }

        /// <summary>Current active boss HP.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int ActiveBossHp { get; private set; }

        /// <summary>Current active boss max HP.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int ActiveBossMaxHp { get; private set; }

        /// <summary>Completed shared quest count.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int CompletedQuestCount { get; private set; }

        /// <summary>Active season index (0..3).</summary>
        /// <remarks>Pre: none. Post: 0..3. Side effects: none.</remarks>
        public int SeasonIndex { get; private set; }

        /// <summary>Active weather identifier.</summary>
        /// <remarks>Pre: none. Post: non-empty. Side effects: none.</remarks>
        public string WeatherId { get; private set; }

        /// <summary>Advances the authoritative server tick.</summary>
        /// <remarks>Pre: deltaTicks &gt; 0. Post: CurrentTick increased by deltaTicks. Side effects: mutates CurrentTick.</remarks>
        public ulong AdvanceTick(ulong deltaTicks = 1UL)
        {
            Contract.Requires(deltaTicks > 0UL, "deltaTicks must be > 0");
            CurrentTick += deltaTicks;
            return CurrentTick;
        }

        /// <summary>Updates world epoch and authoritative plan/settlement hashes after world rotation.</summary>
        /// <remarks>
        /// Pre: nextWorldEpoch &gt; WorldEpoch.
        /// Post: WorldEpoch, PlanDiscreteHash, and SettlementLayoutHash updated; CurrentTick incremented.
        /// Side effects: mutates host world anchor.
        /// </remarks>
        public void UpdateWorldAnchor(ulong nextWorldEpoch, ulong nextPlanHash, ulong nextSettlementHash)
        {
            Contract.Requires(nextWorldEpoch > WorldEpoch, "nextWorldEpoch must be strictly greater than WorldEpoch");
            WorldEpoch = nextWorldEpoch;
            PlanDiscreteHash = nextPlanHash;
            SettlementLayoutHash = nextSettlementHash;
            CurrentTick++;
        }

        /// <summary>Updates shared boss, quest, season, and weather authoritative state.</summary>
        /// <remarks>
        /// Pre: bossMaxHp &gt;= 0; bossHp in 0..bossMaxHp; completedQuestCount &gt;= 0; seasonIndex in 0..3.
        /// Post: host shared state updated.
        /// Side effects: mutates shared run fields.
        /// </remarks>
        public void UpdateSharedRunState(int bossHp, int bossMaxHp, int completedQuestCount, int seasonIndex, string weatherId)
        {
            Contract.Requires(bossMaxHp >= 0, "bossMaxHp must be >= 0");
            Contract.Requires(bossHp >= 0 && bossHp <= bossMaxHp, "bossHp must be in 0..bossMaxHp");
            Contract.Requires(completedQuestCount >= 0, "completedQuestCount must be >= 0");
            Contract.Requires(seasonIndex >= 0 && seasonIndex <= 3, "seasonIndex must be in 0..3");

            ActiveBossHp = bossHp;
            ActiveBossMaxHp = bossMaxHp;
            CompletedQuestCount = completedQuestCount;
            SeasonIndex = seasonIndex;
            WeatherId = string.IsNullOrWhiteSpace(weatherId) ? "clear" : weatherId.Trim();
        }

        /// <summary>Upserts an authoritative peer state record while enforcing MaxPlayers capacity.</summary>
        /// <remarks>
        /// Pre: peerState.PeerId &gt; 0; if peer is new, current count &lt; MaxPlayers.
        /// Post: peer record stored with LastModifiedTick == CurrentTick.
        /// Side effects: mutates internal peer table.
        /// </remarks>
        public void UpsertPeerState(AuthoritativePeerState peerState)
        {
            Contract.Requires(peerState.PeerId > 0, "peerState.PeerId must be > 0");
            Contract.Requires(_peers.ContainsKey(peerState.PeerId) || _peers.Count < MaxPlayers,
                "room capacity exceeded (max " + MaxPlayers + " players)");

            _peers[peerState.PeerId] = new AuthoritativePeerState(
                peerState.PeerId,
                peerState.Hp,
                peerState.MaxHp,
                peerState.RollCooldownPermille,
                peerState.MoveCooldownPermille,
                peerState.ActiveCreatureIndex,
                peerState.InSafeZone,
                CurrentTick);
        }

        /// <summary>Builds either a Full or Delta reconnect package based on the client's last known epoch and tick.</summary>
        /// <remarks>
        /// Pre: none (0 epoch or 0 tick indicates fresh Join-in-Progress).
        /// Post: returns Delta iff clientEpoch == WorldEpoch and 0 &lt; clientLastTick &lt;= CurrentTick and gap &lt;= DeltaWindowTicks;
        ///       otherwise returns Full snapshot.
        /// Side effects: none.
        /// </remarks>
        public AuthoritativeReconnectPackage BuildSyncPackage(ulong clientEpoch, ulong clientLastTick)
        {
            bool canDelta = clientEpoch == WorldEpoch
                && clientLastTick > 0UL
                && clientLastTick <= CurrentTick
                && (CurrentTick - clientLastTick) <= DeltaWindowTicks;

            var list = new List<AuthoritativePeerState>(_peers.Count);
            if (canDelta)
            {
                foreach (AuthoritativePeerState p in _peers.Values)
                {
                    if (p.LastModifiedTick > clientLastTick)
                    {
                        list.Add(p);
                    }
                }

                return new AuthoritativeReconnectPackage(
                    ReconnectSnapshotMode.Delta,
                    WorldEpoch,
                    PlanDiscreteHash,
                    SettlementLayoutHash,
                    clientLastTick,
                    CurrentTick,
                    ActiveBossHp,
                    ActiveBossMaxHp,
                    CompletedQuestCount,
                    SeasonIndex,
                    WeatherId,
                    list);
            }

            foreach (AuthoritativePeerState p in _peers.Values)
            {
                list.Add(p);
            }

            return new AuthoritativeReconnectPackage(
                ReconnectSnapshotMode.Full,
                WorldEpoch,
                PlanDiscreteHash,
                SettlementLayoutHash,
                0UL,
                CurrentTick,
                ActiveBossHp,
                ActiveBossMaxHp,
                CompletedQuestCount,
                SeasonIndex,
                WeatherId,
                list);
        }
    }

    /// <summary>Client-side pure C# replicator applying Full and Delta authoritative reconnect snapshots fail-closed.</summary>
    /// <remarks>
    /// Pre: none.
    /// Post: verifies FNV-1a digest, monotonic tick, and delta base-tick continuity before mutating replicated state.
    /// Side effects: mutates replicated peer/run state on accepted packages.
    /// </remarks>
    public sealed class AuthoritativeReconnectClient
    {
        private readonly Dictionary<int, AuthoritativePeerState> _peers = new Dictionary<int, AuthoritativePeerState>();

        /// <summary>Highest authoritative world epoch applied.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public ulong AppliedWorldEpoch { get; private set; }

        /// <summary>Highest authoritative server tick applied.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public ulong AppliedServerTick { get; private set; }

        /// <summary>Anchored planDiscrete hash from last accepted snapshot.</summary>
        /// <remarks>Pre: none. Post: 64-bit hash. Side effects: none.</remarks>
        public ulong PlanDiscreteHash { get; private set; }

        /// <summary>Anchored SettlementPlanner.Hash from last accepted snapshot.</summary>
        /// <remarks>Pre: none. Post: 64-bit hash. Side effects: none.</remarks>
        public ulong SettlementLayoutHash { get; private set; }

        /// <summary>Replicated active boss HP.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int ActiveBossHp { get; private set; }

        /// <summary>Replicated completed quest count.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int CompletedQuestCount { get; private set; }

        /// <summary>Number of replicated peers currently tracked.</summary>
        /// <remarks>Pre: none. Post: 0..4. Side effects: none.</remarks>
        public int PeerCount => _peers.Count;

        /// <summary>Attempts to read replicated state for a peer.</summary>
        /// <remarks>Pre: peerId &gt; 0. Post: returns true iff peer exists in replicated state. Side effects: none.</remarks>
        public bool TryGetPeerState(int peerId, out AuthoritativePeerState state)
        {
            Contract.Requires(peerId > 0, "peerId must be > 0");
            return _peers.TryGetValue(peerId, out state);
        }

        /// <summary>Validates and applies an authoritative reconnect snapshot package fail-closed.</summary>
        /// <remarks>
        /// Pre: package may be null (rejected fail-closed).
        /// Post: state changes atomically only when digest, epoch, and tick invariants pass.
        /// Side effects: mutates replicated state on AppliedFull or AppliedDelta.
        /// </remarks>
        public ReconnectSnapshotApplyStatus ApplyPackage(AuthoritativeReconnectPackage package)
        {
            if (package == null || package.Digest != package.ComputeDigest())
            {
                return ReconnectSnapshotApplyStatus.RejectedCorruptDigest;
            }

            if (package.WorldEpoch < AppliedWorldEpoch)
            {
                return ReconnectSnapshotApplyStatus.RejectedEpochOrBaseMismatch;
            }

            if (package.WorldEpoch == AppliedWorldEpoch)
            {
                if (package.ServerTick == AppliedServerTick)
                {
                    return ReconnectSnapshotApplyStatus.IgnoredDuplicateTick;
                }

                if (package.ServerTick < AppliedServerTick)
                {
                    return ReconnectSnapshotApplyStatus.RejectedStaleTick;
                }
            }

            if (package.Mode == ReconnectSnapshotMode.Delta)
            {
                if (AppliedWorldEpoch == 0UL ||
                    package.WorldEpoch != AppliedWorldEpoch ||
                    package.BaseTick != AppliedServerTick)
                {
                    return ReconnectSnapshotApplyStatus.RejectedEpochOrBaseMismatch;
                }

                for (int i = 0; i < package.Peers.Count; i++)
                {
                    AuthoritativePeerState p = package.Peers[i];
                    _peers[p.PeerId] = p;
                }

                if (_peers.Count > AuthoritativeReconnectPackage.MaxRoomPlayers)
                {
                    return ReconnectSnapshotApplyStatus.RejectedCorruptDigest;
                }

                AppliedServerTick = package.ServerTick;
                ActiveBossHp = package.ActiveBossHp;
                CompletedQuestCount = package.CompletedQuestCount;
                return ReconnectSnapshotApplyStatus.AppliedDelta;
            }

            // Full snapshot replaces peer table atomically.
            _peers.Clear();
            for (int i = 0; i < package.Peers.Count; i++)
            {
                AuthoritativePeerState p = package.Peers[i];
                _peers[p.PeerId] = p;
            }

            AppliedWorldEpoch = package.WorldEpoch;
            AppliedServerTick = package.ServerTick;
            PlanDiscreteHash = package.PlanDiscreteHash;
            SettlementLayoutHash = package.SettlementLayoutHash;
            ActiveBossHp = package.ActiveBossHp;
            CompletedQuestCount = package.CompletedQuestCount;
            return ReconnectSnapshotApplyStatus.AppliedFull;
        }
    }
}
