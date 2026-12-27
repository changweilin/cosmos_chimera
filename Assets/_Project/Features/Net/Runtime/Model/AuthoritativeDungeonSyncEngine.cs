using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Net.Api;

namespace Cosmimera.Net.Runtime.Model
{
    /// <summary>Synchronization mode returned to a joining or reconnecting peer for a dungeon room (P3-62).</summary>
    /// <remarks>Pre: none. Post: stable values 0..2. Side effects: none.</remarks>
    public enum DungeonSyncCatchUpMode
    {
        /// <summary>Client already holds the exact authoritative sequence and hash.</summary>
        UpToDate = 0,

        /// <summary>Client can converge via ordered contiguous incremental diffs.</summary>
        DeltaCatchUp = 1,

        /// <summary>Client must replace local room state with a full authoritative snapshot.</summary>
        FullSnapshot = 2,
    }

    /// <summary>
    /// Host-authoritative pure C# state engine synchronizing dungeon hazard cycles, destructibles,
    /// switches, permanent-block prevention, duplicate-hit suppression, and pre-battle reload checkpoints (P3-62).
    /// </summary>
    /// <remarks>
    /// Pre: planetSeed is arbitrary ulong; generatorVersion &gt;= 1; buffer capacities &gt;= 1.
    /// Post: shared by ListenServer and DedicatedServer; zero UnityEngine dependency; zero floating-point math.
    /// Side effects: mutates per-room authoritative snapshots, bounded diff logs, hit ledgers, and checkpoints.
    /// </remarks>
    public sealed class AuthoritativeDungeonSyncHost
    {
        private sealed class RoomState
        {
            public DungeonSyncSnapshot CurrentSnapshot;
            public string EntryNodeId;
            public string ArenaNodeId;
            public string ExitNodeId;
            public DungeonRouteEdge[] RouteEdges;
            public readonly List<DungeonSyncDiff> DiffLog = new List<DungeonSyncDiff>();
            public readonly DungeonDuplicateHitLedger HitLedger;
            public readonly Dictionary<string, DungeonPreBattleCheckpoint> Checkpoints =
                new Dictionary<string, DungeonPreBattleCheckpoint>(StringComparer.Ordinal);
            public long LastReloadSequence;

            public RoomState(
                DungeonSyncSnapshot initial,
                string entryNodeId,
                string arenaNodeId,
                string exitNodeId,
                DungeonRouteEdge[] routeEdges,
                int hitLedgerCapacity,
                long hitDedupWindowTicks)
            {
                CurrentSnapshot = initial;
                EntryNodeId = entryNodeId;
                ArenaNodeId = arenaNodeId;
                ExitNodeId = exitNodeId;
                RouteEdges = routeEdges;
                HitLedger = new DungeonDuplicateHitLedger(hitLedgerCapacity, hitDedupWindowTicks);
                LastReloadSequence = initial.Sequence;
            }

            public bool HasTopology =>
                RouteEdges != null &&
                !string.IsNullOrEmpty(EntryNodeId) &&
                !string.IsNullOrEmpty(ArenaNodeId) &&
                !string.IsNullOrEmpty(ExitNodeId);
        }

        private readonly int _maxRetainedDiffs;
        private readonly int _hitLedgerCapacity;
        private readonly long _hitDedupWindowTicks;
        private readonly Dictionary<string, RoomState> _rooms =
            new Dictionary<string, RoomState>(StringComparer.Ordinal);
        private readonly List<string> _orderedRoomKeys = new List<string>();

        /// <summary>Creates an authoritative dungeon sync host.</summary>
        /// <remarks>
        /// Pre: generatorVersion &gt;= 1; maxRetainedDiffs &gt;= 1; hitLedgerCapacity &gt;= 1;
        ///      hitDedupWindowTicks &gt;= 0; initialServerTick &gt;= 0; initialServerTimeMs &gt;= 0.
        /// Post: empty host initialized at the given server clock.
        /// Side effects: allocates internal room registry.
        /// </remarks>
        public AuthoritativeDungeonSyncHost(
            ulong planetSeed,
            int generatorVersion,
            int maxRetainedDiffs = 128,
            int hitLedgerCapacity = 512,
            long hitDedupWindowTicks = 6L,
            long initialServerTick = 0L,
            long initialServerTimeMs = 0L)
        {
            Contract.Requires(generatorVersion >= 1, "generatorVersion must be >= 1");
            Contract.Requires(maxRetainedDiffs >= 1, "maxRetainedDiffs must be >= 1");
            Contract.Requires(hitLedgerCapacity >= 1, "hitLedgerCapacity must be >= 1");
            Contract.Requires(hitDedupWindowTicks >= 0L, "hitDedupWindowTicks must be >= 0");
            Contract.Requires(initialServerTick >= 0L, "initialServerTick must be >= 0");
            Contract.Requires(initialServerTimeMs >= 0L, "initialServerTimeMs must be >= 0");

            PlanetSeed = planetSeed;
            GeneratorVersion = generatorVersion;
            _maxRetainedDiffs = maxRetainedDiffs;
            _hitLedgerCapacity = hitLedgerCapacity;
            _hitDedupWindowTicks = hitDedupWindowTicks;
            CurrentServerTick = initialServerTick;
            CurrentServerTimeMs = initialServerTimeMs;
        }

        /// <summary>Authoritative session planet seed.</summary>
        /// <remarks>Pre: none. Post: immutable ulong. Side effects: none.</remarks>
        public ulong PlanetSeed { get; }

        /// <summary>Authoritative generator version.</summary>
        /// <remarks>Pre: none. Post: &gt;= 1. Side effects: none.</remarks>
        public int GeneratorVersion { get; }

        /// <summary>Current authoritative server simulation tick.</summary>
        /// <remarks>Pre: none. Post: monotonically non-decreasing &gt;= 0. Side effects: none.</remarks>
        public long CurrentServerTick { get; private set; }

        /// <summary>Current authoritative server simulation clock in milliseconds.</summary>
        /// <remarks>Pre: none. Post: monotonically non-decreasing &gt;= 0. Side effects: none.</remarks>
        public long CurrentServerTimeMs { get; private set; }

        /// <summary>Number of dungeon rooms registered on this host.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int RoomCount => _rooms.Count;

        /// <summary>Registers a dungeon room with its initial authoritative snapshot and optional traversal graph.</summary>
        /// <remarks>
        /// Pre: initialSnapshot non-null, matching CodecVersion/GeneratorVersion/PlanetSeed, not already registered;
        ///      when routeEdges is supplied, entry/arena/exit node ids are non-empty and initial destructibles keep routes reachable.
        /// Post: room tracked with ordinal-sorted key list and host clock raised to at least snapshot tick/time.
        /// Side effects: inserts room state and advances CurrentServerTick/CurrentServerTimeMs if behind snapshot.
        /// </remarks>
        public void RegisterRoom(
            DungeonSyncSnapshot initialSnapshot,
            string entryNodeId = null,
            string arenaNodeId = null,
            string exitNodeId = null,
            IReadOnlyList<DungeonRouteEdge> routeEdges = null)
        {
            Contract.Requires(initialSnapshot != null, "initialSnapshot is required");
            Contract.Requires(initialSnapshot.CodecVersion == DungeonSyncDataRules.CodecVersion, "codecVersion mismatch");
            Contract.Requires(initialSnapshot.GeneratorVersion == GeneratorVersion, "generatorVersion mismatch");
            Contract.Requires(initialSnapshot.PlanetSeed == PlanetSeed, "planetSeed mismatch");

            string key = RoomKey(initialSnapshot.DungeonId, initialSnapshot.RoomId);
            Contract.Requires(!_rooms.ContainsKey(key), "dungeon room already registered");

            DungeonRouteEdge[] copiedEdges = null;
            string entry = null;
            string arena = null;
            string exit = null;
            if (routeEdges != null)
            {
                Contract.Requires(!string.IsNullOrWhiteSpace(entryNodeId), "entryNodeId required when routeEdges provided");
                Contract.Requires(!string.IsNullOrWhiteSpace(arenaNodeId), "arenaNodeId required when routeEdges provided");
                Contract.Requires(!string.IsNullOrWhiteSpace(exitNodeId), "exitNodeId required when routeEdges provided");

                entry = entryNodeId.Trim();
                arena = arenaNodeId.Trim();
                exit = exitNodeId.Trim();
                copiedEdges = new DungeonRouteEdge[routeEdges.Count];
                for (int i = 0; i < routeEdges.Count; i++)
                {
                    copiedEdges[i] = routeEdges[i];
                }

                var destroyedBlockers = CollectDestroyedBlockers(initialSnapshot.Destructibles, null, false, false);
                DungeonSyncApplyStatus routeStatus = DungeonSyncDataRules.ValidatePermanentBlockPrevention(
                    entry, arena, exit, copiedEdges, destroyedBlockers);
                Contract.Requires(routeStatus == DungeonSyncApplyStatus.Applied, "initial room topology is permanently blocked");
            }

            if (initialSnapshot.ServerTick > CurrentServerTick)
            {
                CurrentServerTick = initialSnapshot.ServerTick;
            }

            if (initialSnapshot.ServerTimeMs > CurrentServerTimeMs)
            {
                CurrentServerTimeMs = initialSnapshot.ServerTimeMs;
            }

            var room = new RoomState(
                initialSnapshot,
                entry,
                arena,
                exit,
                copiedEdges,
                _hitLedgerCapacity,
                _hitDedupWindowTicks);
            _rooms.Add(key, room);
            _orderedRoomKeys.Add(key);
            _orderedRoomKeys.Sort(StringComparer.Ordinal);
        }

        /// <summary>Looks up the current authoritative snapshot for a room.</summary>
        /// <remarks>
        /// Pre: dungeonId and roomId non-empty.
        /// Post: returns true and current snapshot iff room is registered.
        /// Side effects: none.
        /// </remarks>
        public bool TryGetSnapshot(string dungeonId, string roomId, out DungeonSyncSnapshot snapshot)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(dungeonId), "dungeonId is required");
            Contract.Requires(!string.IsNullOrWhiteSpace(roomId), "roomId is required");
            if (_rooms.TryGetValue(RoomKey(dungeonId, roomId), out RoomState room))
            {
                snapshot = room.CurrentSnapshot;
                return true;
            }

            snapshot = null;
            return false;
        }

        /// <summary>
        /// Advances the host simulation clock and emits incremental diffs only for rooms where
        /// at least one hazard cycle transitions to a different phase.
        /// </summary>
        /// <remarks>
        /// Pre: nextServerTick &gt;= CurrentServerTick; nextServerTimeMs &gt;= CurrentServerTimeMs.
        /// Post: CurrentServerTick and CurrentServerTimeMs updated; emittedDiffs receives phase-transition diffs in ordinal room order.
        /// Side effects: updates host clock and mutates room snapshot/diff log on phase transitions.
        /// </remarks>
        public void AdvanceClock(
            long nextServerTick,
            long nextServerTimeMs,
            List<DungeonSyncDiff> emittedDiffs = null)
        {
            Contract.Requires(nextServerTick >= CurrentServerTick, "nextServerTick must be monotonic");
            Contract.Requires(nextServerTimeMs >= CurrentServerTimeMs, "nextServerTimeMs must be monotonic");

            CurrentServerTick = nextServerTick;
            CurrentServerTimeMs = nextServerTimeMs;

            for (int i = 0; i < _orderedRoomKeys.Count; i++)
            {
                RoomState room = _rooms[_orderedRoomKeys[i]];
                DungeonSyncSnapshot snap = room.CurrentSnapshot;
                if (nextServerTimeMs <= snap.ServerTimeMs)
                {
                    continue;
                }

                long elapsedMs = nextServerTimeMs - snap.ServerTimeMs;
                bool phaseChanged = false;
                if (snap.Hazards.Count > 0)
                {
                    for (int h = 0; h < snap.Hazards.Count; h++)
                    {
                        DungeonHazardTimerState next = DungeonSyncDataRules.ReconcileHazardTimer(
                            snap.Hazards[h], elapsedMs, nextServerTick);
                        if (next.Phase != snap.Hazards[h].Phase)
                        {
                            phaseChanged = true;
                            break;
                        }
                    }
                }

                List<string> expiredWarningIds = null;
                for (int w = 0; w < snap.Warnings.Count; w++)
                {
                    if (snap.Warnings[w].EndAtServerTimeMs <= nextServerTimeMs)
                    {
                        expiredWarningIds ??= new List<string>(snap.Warnings.Count);
                        expiredWarningIds.Add(snap.Warnings[w].HazardId);
                    }
                }

                if (!phaseChanged && expiredWarningIds == null)
                {
                    continue;
                }

                var updatedHazards = snap.Hazards.Count > 0
                    ? ReconcileAllHazards(snap, elapsedMs, nextServerTick)
                    : null;
                if (CommitRoomDiff(room, null, updatedHazards, null, nextServerTick, nextServerTimeMs,
                        out DungeonSyncDiff diff, out _, clearedWarningHazardIds: expiredWarningIds)
                    && emittedDiffs != null)
                {
                    emittedDiffs.Add(diff);
                }
            }
        }

        /// <summary>Updates a destructible element's authoritative state with permanent-block prevention and idempotency.</summary>
        /// <remarks>
        /// Pre: dungeonId, roomId, elementId non-empty.
        /// Post: returns InvalidPayload if unregistered, PermanentBlockRejected if destroying element severs the sole route,
        ///       AlreadyAppliedIdempotent if state already matches, or Applied with atomic diff and updated snapshot.
        /// Side effects: updates room snapshot and diff log when Applied.
        /// </remarks>
        public DungeonSyncApplyStatus TrySetDestructibleState(
            string dungeonId,
            string roomId,
            string elementId,
            bool isDestroyed,
            bool isPermanentBlocker,
            bool replacesWithOpenPassage,
            out DungeonSyncDiff diff,
            out DungeonSyncSnapshot updated)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(dungeonId), "dungeonId is required");
            Contract.Requires(!string.IsNullOrWhiteSpace(roomId), "roomId is required");
            Contract.Requires(!string.IsNullOrWhiteSpace(elementId), "elementId is required");

            diff = null;
            updated = null;
            if (!_rooms.TryGetValue(RoomKey(dungeonId, roomId), out RoomState room))
            {
                return DungeonSyncApplyStatus.InvalidPayload;
            }

            string canonicalId = elementId.Trim();
            DungeonSyncSnapshot current = room.CurrentSnapshot;
            if (TryFindDestructible(current.Destructibles, canonicalId, out DungeonDestructibleState existing) &&
                existing.IsDestroyed == isDestroyed &&
                existing.IsPermanentBlocker == isPermanentBlocker &&
                existing.ReplacesWithOpenPassage == replacesWithOpenPassage)
            {
                updated = current;
                return DungeonSyncApplyStatus.AlreadyAppliedIdempotent;
            }

            if (isDestroyed && isPermanentBlocker && room.HasTopology)
            {
                HashSet<string> blockers = CollectDestroyedBlockers(
                    current.Destructibles, canonicalId, includeCandidate: true, candidateIsDestroyedBlocker: true);
                DungeonSyncApplyStatus routeStatus = DungeonSyncDataRules.ValidatePermanentBlockPrevention(
                    room.EntryNodeId, room.ArenaNodeId, room.ExitNodeId, room.RouteEdges, blockers);
                if (routeStatus == DungeonSyncApplyStatus.PermanentBlockRejected)
                {
                    updated = current;
                    return DungeonSyncApplyStatus.PermanentBlockRejected;
                }
            }

            long destroyedTick = isDestroyed
                ? (existing.ElementId != null && existing.IsDestroyed && existing.DestroyedAtTick >= 0L
                    ? existing.DestroyedAtTick
                    : CurrentServerTick)
                : -1L;
            var nextEntry = new DungeonDestructibleState(
                canonicalId, isDestroyed, isPermanentBlocker, replacesWithOpenPassage, destroyedTick);

            DungeonHazardTimerState[] reconciledHazards = BuildReconciledHazardsIfElapsed(current);
            if (!CommitRoomDiff(
                    room,
                    new[] { nextEntry },
                    reconciledHazards,
                    null,
                    CurrentServerTick,
                    CurrentServerTimeMs,
                    out diff,
                    out updated))
            {
                updated = current;
                return DungeonSyncApplyStatus.HashMismatchRolledBack;
            }

            return DungeonSyncApplyStatus.Applied;
        }

        /// <summary>Updates a dungeon switch/gate relay/power node's authoritative state idempotently.</summary>
        /// <remarks>
        /// Pre: dungeonId, roomId, switchId non-empty.
        /// Post: returns InvalidPayload if unregistered, AlreadyAppliedIdempotent if unchanged, or Applied with atomic diff.
        ///       Preserves prior ActivatedAtTick when staying active while only isPowered changes.
        /// Side effects: updates room snapshot and diff log when Applied.
        /// </remarks>
        public DungeonSyncApplyStatus TrySetSwitchState(
            string dungeonId,
            string roomId,
            string switchId,
            bool isActivated,
            bool isPowered,
            out DungeonSyncDiff diff,
            out DungeonSyncSnapshot updated)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(dungeonId), "dungeonId is required");
            Contract.Requires(!string.IsNullOrWhiteSpace(roomId), "roomId is required");
            Contract.Requires(!string.IsNullOrWhiteSpace(switchId), "switchId is required");

            diff = null;
            updated = null;
            if (!_rooms.TryGetValue(RoomKey(dungeonId, roomId), out RoomState room))
            {
                return DungeonSyncApplyStatus.InvalidPayload;
            }

            string canonicalId = switchId.Trim();
            DungeonSyncSnapshot current = room.CurrentSnapshot;
            if (TryFindSwitch(current.Switches, canonicalId, out DungeonSwitchState existing) &&
                existing.IsActivated == isActivated &&
                existing.IsPowered == isPowered)
            {
                updated = current;
                return DungeonSyncApplyStatus.AlreadyAppliedIdempotent;
            }

            long activatedTick = isActivated
                ? (existing.SwitchId != null && existing.IsActivated && existing.ActivatedAtTick >= 0L
                    ? existing.ActivatedAtTick
                    : CurrentServerTick)
                : -1L;
            var nextEntry = new DungeonSwitchState(canonicalId, isActivated, isPowered, activatedTick);

            DungeonHazardTimerState[] reconciledHazards = BuildReconciledHazardsIfElapsed(current);
            if (!CommitRoomDiff(
                    room,
                    null,
                    reconciledHazards,
                    new[] { nextEntry },
                    CurrentServerTick,
                    CurrentServerTimeMs,
                    out diff,
                    out updated))
            {
                updated = current;
                return DungeonSyncApplyStatus.HashMismatchRolledBack;
            }

            return DungeonSyncApplyStatus.Applied;
        }

        /// <summary>Upserts an authoritative active hazard warning for remote client synchronization (P3-63).</summary>
        /// <remarks>
        /// Pre: dungeonId and roomId non-empty.
        /// Post: returns InvalidPayload if unregistered, AlreadyAppliedIdempotent if an equal warning is already published,
        ///       or Applied with atomic diff and updated snapshot.
        /// Side effects: updates room snapshot and diff log when Applied.
        /// </remarks>
        public DungeonSyncApplyStatus TryUpsertHazardWarning(
            string dungeonId,
            string roomId,
            in DungeonHazardWarningState warning,
            out DungeonSyncDiff diff,
            out DungeonSyncSnapshot updated)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(dungeonId), "dungeonId is required");
            Contract.Requires(!string.IsNullOrWhiteSpace(roomId), "roomId is required");

            diff = null;
            updated = null;
            if (!_rooms.TryGetValue(RoomKey(dungeonId, roomId), out RoomState room))
            {
                return DungeonSyncApplyStatus.InvalidPayload;
            }

            DungeonSyncSnapshot current = room.CurrentSnapshot;
            if (TryFindWarning(current.Warnings, warning.HazardId, out DungeonHazardWarningState existing) &&
                existing.SemanticEquals(warning))
            {
                updated = current;
                return DungeonSyncApplyStatus.AlreadyAppliedIdempotent;
            }

            DungeonHazardTimerState[] reconciledHazards = BuildReconciledHazardsIfElapsed(current);
            if (!CommitRoomDiff(
                    room,
                    null,
                    reconciledHazards,
                    null,
                    CurrentServerTick,
                    CurrentServerTimeMs,
                    out diff,
                    out updated,
                    updatedWarnings: new[] { warning }))
            {
                updated = current;
                return DungeonSyncApplyStatus.HashMismatchRolledBack;
            }

            return DungeonSyncApplyStatus.Applied;
        }

        /// <summary>Clears an active hazard warning for a room across all remote peers (P3-63).</summary>
        /// <remarks>
        /// Pre: dungeonId, roomId, hazardId non-empty.
        /// Post: returns InvalidPayload if unregistered, AlreadyAppliedIdempotent if warning is already absent,
        ///       or Applied with atomic diff removing the warning.
        /// Side effects: updates room snapshot and diff log when Applied.
        /// </remarks>
        public DungeonSyncApplyStatus TryClearHazardWarning(
            string dungeonId,
            string roomId,
            string hazardId,
            out DungeonSyncDiff diff,
            out DungeonSyncSnapshot updated)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(dungeonId), "dungeonId is required");
            Contract.Requires(!string.IsNullOrWhiteSpace(roomId), "roomId is required");
            Contract.Requires(!string.IsNullOrWhiteSpace(hazardId), "hazardId is required");

            diff = null;
            updated = null;
            if (!_rooms.TryGetValue(RoomKey(dungeonId, roomId), out RoomState room))
            {
                return DungeonSyncApplyStatus.InvalidPayload;
            }

            string canonicalId = hazardId.Trim();
            DungeonSyncSnapshot current = room.CurrentSnapshot;
            if (!TryFindWarning(current.Warnings, canonicalId, out _))
            {
                updated = current;
                return DungeonSyncApplyStatus.AlreadyAppliedIdempotent;
            }

            DungeonHazardTimerState[] reconciledHazards = BuildReconciledHazardsIfElapsed(current);
            if (!CommitRoomDiff(
                    room,
                    null,
                    reconciledHazards,
                    null,
                    CurrentServerTick,
                    CurrentServerTimeMs,
                    out diff,
                    out updated,
                    clearedWarningHazardIds: new[] { canonicalId }))
            {
                updated = current;
                return DungeonSyncApplyStatus.HashMismatchRolledBack;
            }

            return DungeonSyncApplyStatus.Applied;
        }

        /// <summary>Defers a registered hazard for reachability safety and increments its DeferCount.</summary>
        /// <remarks>
        /// Pre: dungeonId, roomId, hazardId non-empty; deferDurationMs &gt;= 1.
        /// Post: returns InvalidPayload if room or hazard is missing; otherwise returns Applied with hazard set to Deferred.
        /// Side effects: updates room snapshot and diff log when Applied.
        /// </remarks>
        public DungeonSyncApplyStatus TryDeferHazard(
            string dungeonId,
            string roomId,
            string hazardId,
            int deferDurationMs,
            out DungeonSyncDiff diff,
            out DungeonSyncSnapshot updated)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(dungeonId), "dungeonId is required");
            Contract.Requires(!string.IsNullOrWhiteSpace(roomId), "roomId is required");
            Contract.Requires(!string.IsNullOrWhiteSpace(hazardId), "hazardId is required");
            Contract.Requires(deferDurationMs >= 1, "deferDurationMs must be >= 1");

            diff = null;
            updated = null;
            if (!_rooms.TryGetValue(RoomKey(dungeonId, roomId), out RoomState room))
            {
                return DungeonSyncApplyStatus.InvalidPayload;
            }

            DungeonSyncSnapshot current = room.CurrentSnapshot;
            string canonicalId = hazardId.Trim();
            int targetIndex = -1;
            for (int i = 0; i < current.Hazards.Count; i++)
            {
                if (string.Equals(current.Hazards[i].HazardId, canonicalId, StringComparison.Ordinal))
                {
                    targetIndex = i;
                    break;
                }
            }

            if (targetIndex < 0)
            {
                updated = current;
                return DungeonSyncApplyStatus.InvalidPayload;
            }

            long elapsedMs = CurrentServerTimeMs > current.ServerTimeMs ? CurrentServerTimeMs - current.ServerTimeMs : 0L;
            var updatedHazards = ReconcileAllHazards(current, elapsedMs, CurrentServerTick);
            DungeonHazardTimerState target = updatedHazards[targetIndex];
            updatedHazards[targetIndex] = new DungeonHazardTimerState(
                target.HazardId,
                DungeonHazardPhase.Deferred,
                target.IdleDurationMs,
                target.TelegraphDurationMs,
                target.TriggerDurationMs,
                target.RecoverDurationMs,
                deferDurationMs,
                target.DeferCount + 1,
                CurrentServerTick);

            if (!CommitRoomDiff(
                    room,
                    null,
                    updatedHazards,
                    null,
                    CurrentServerTick,
                    CurrentServerTimeMs,
                    out diff,
                    out updated))
            {
                updated = current;
                return DungeonSyncApplyStatus.HashMismatchRolledBack;
            }

            return DungeonSyncApplyStatus.Applied;
        }

        /// <summary>Evaluates a hazard hit event against the room's authoritative duplicate-hit suppression ledger.</summary>
        /// <remarks>
        /// Pre: dungeonId and roomId non-empty.
        /// Post: returns false if room unregistered or hit is a replay/duplicate inside the tick window; true otherwise.
        /// Side effects: records accepted hit key in the room ledger.
        /// </remarks>
        public bool TryAcceptHazardHit(string dungeonId, string roomId, in DungeonHitEventKey hitKey)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(dungeonId), "dungeonId is required");
            Contract.Requires(!string.IsNullOrWhiteSpace(roomId), "roomId is required");
            if (!_rooms.TryGetValue(RoomKey(dungeonId, roomId), out RoomState room))
            {
                return false;
            }

            return room.HitLedger.TryAccept(hitKey);
        }

        /// <summary>Captures an immutable pre-battle checkpoint for a registered dungeon room.</summary>
        /// <remarks>
        /// Pre: checkpointId, dungeonId, roomId non-empty; room registered.
        /// Post: reconciles room hazard timers to CurrentServerTimeMs via a contiguous diff if time moved, stores and returns checkpoint.
        /// Side effects: may commit a timer-reconcile diff and overwrites any prior checkpoint sharing checkpointId.
        /// </remarks>
        public DungeonPreBattleCheckpoint CapturePreBattleCheckpoint(
            string checkpointId,
            string dungeonId,
            string roomId)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(checkpointId), "checkpointId is required");
            Contract.Requires(!string.IsNullOrWhiteSpace(dungeonId), "dungeonId is required");
            Contract.Requires(!string.IsNullOrWhiteSpace(roomId), "roomId is required");

            string key = RoomKey(dungeonId, roomId);
            Contract.Requires(_rooms.TryGetValue(key, out _), "dungeon room not registered");
            RoomState room = _rooms[key];

            DungeonHazardTimerState[] reconciled = BuildReconciledHazardsIfElapsed(room.CurrentSnapshot);
            if (reconciled != null)
            {
                CommitRoomDiff(room, null, reconciled, null, CurrentServerTick, CurrentServerTimeMs, out _, out _);
            }

            DungeonPreBattleCheckpoint cp = DungeonSyncDataRules.CapturePreBattleCheckpoint(checkpointId, room.CurrentSnapshot);
            room.Checkpoints[cp.CheckpointId] = cp;
            return cp;
        }

        /// <summary>Restores a registered dungeon room to a previously captured pre-battle checkpoint.</summary>
        /// <remarks>
        /// Pre: checkpointId, dungeonId, roomId non-empty.
        /// Post: returns InvalidPayload if room or checkpoint missing, PermanentBlockRejected if checkpoint blocks route,
        ///       or Applied with restored snapshot, cleared diff log, updated LastReloadSequence, and cleared hit ledger.
        /// Side effects: mutates room snapshot, diff log, hit ledger, and host clock.
        /// </remarks>
        public DungeonSyncApplyStatus RestorePreBattleCheckpoint(
            string checkpointId,
            string dungeonId,
            string roomId,
            long reloadServerTick,
            long reloadServerTimeMs,
            out DungeonSyncSnapshot restored)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(checkpointId), "checkpointId is required");
            Contract.Requires(!string.IsNullOrWhiteSpace(dungeonId), "dungeonId is required");
            Contract.Requires(!string.IsNullOrWhiteSpace(roomId), "roomId is required");

            restored = null;
            if (!_rooms.TryGetValue(RoomKey(dungeonId, roomId), out RoomState room) ||
                !room.Checkpoints.TryGetValue(checkpointId.Trim(), out DungeonPreBattleCheckpoint checkpoint))
            {
                return DungeonSyncApplyStatus.InvalidPayload;
            }

            if (room.HasTopology)
            {
                HashSet<string> blockers = CollectDestroyedBlockers(
                    checkpoint.BaselineSnapshot.Destructibles, null, false, false);
                DungeonSyncApplyStatus routeStatus = DungeonSyncDataRules.ValidatePermanentBlockPrevention(
                    room.EntryNodeId, room.ArenaNodeId, room.ExitNodeId, room.RouteEdges, blockers);
                if (routeStatus == DungeonSyncApplyStatus.PermanentBlockRejected)
                {
                    return DungeonSyncApplyStatus.PermanentBlockRejected;
                }
            }

            long tick = Math.Max(reloadServerTick, Math.Max(CurrentServerTick, room.CurrentSnapshot.ServerTick));
            long timeMs = Math.Max(reloadServerTimeMs, Math.Max(CurrentServerTimeMs, room.CurrentSnapshot.ServerTimeMs));
            long nextSeq = Math.Max(room.CurrentSnapshot.Sequence, checkpoint.BaselineSnapshot.Sequence) + 1L;

            restored = DungeonSyncDataRules.RestorePreBattleState(
                checkpoint, tick, timeMs, nextSeq, room.HitLedger);

            CurrentServerTick = tick;
            CurrentServerTimeMs = timeMs;
            room.CurrentSnapshot = restored;
            room.DiffLog.Clear();
            room.LastReloadSequence = restored.Sequence;
            return DungeonSyncApplyStatus.Applied;
        }

        /// <summary>
        /// Builds a late-join or reconnect catch-up response for a client's last known room sequence and hash.
        /// Reconciles elapsed hazard timers once into a contiguous diff so existing peers stay aligned.
        /// </summary>
        /// <remarks>
        /// Pre: dungeonId and roomId non-empty.
        /// Post: returns false if room unregistered; otherwise populates mode and matching payload.
        ///       Peers behind LastReloadSequence always receive FullSnapshot.
        /// Side effects: may commit one timer-reconcile diff into the room diff log when host time has advanced.
        /// </remarks>
        public bool BuildCatchUpResponse(
            string dungeonId,
            string roomId,
            long clientLastSequence,
            string clientLastHash,
            out DungeonSyncCatchUpMode mode,
            out DungeonSyncSnapshot fullSnapshot,
            out IReadOnlyList<DungeonSyncDiff> catchUpDiffs,
            out DungeonSyncDiff peerReconcileDiff)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(dungeonId), "dungeonId is required");
            Contract.Requires(!string.IsNullOrWhiteSpace(roomId), "roomId is required");

            mode = DungeonSyncCatchUpMode.FullSnapshot;
            fullSnapshot = null;
            catchUpDiffs = Array.Empty<DungeonSyncDiff>();
            peerReconcileDiff = null;

            if (!_rooms.TryGetValue(RoomKey(dungeonId, roomId), out RoomState room))
            {
                return false;
            }

            DungeonHazardTimerState[] reconciled = BuildReconciledHazardsIfElapsed(room.CurrentSnapshot);
            if (reconciled != null)
            {
                CommitRoomDiff(
                    room,
                    null,
                    reconciled,
                    null,
                    CurrentServerTick,
                    CurrentServerTimeMs,
                    out peerReconcileDiff,
                    out _);
            }

            DungeonSyncSnapshot current = room.CurrentSnapshot;
            if (clientLastSequence == current.Sequence &&
                string.Equals((clientLastHash ?? string.Empty).Trim(), current.StateHash, StringComparison.OrdinalIgnoreCase))
            {
                mode = DungeonSyncCatchUpMode.UpToDate;
                fullSnapshot = current;
                return true;
            }

            if (clientLastSequence >= room.LastReloadSequence &&
                clientLastSequence >= 0L &&
                clientLastSequence < current.Sequence &&
                room.DiffLog.Count > 0 &&
                room.DiffLog[0].BaseSequence <= clientLastSequence)
            {
                int startIndex = -1;
                for (int i = 0; i < room.DiffLog.Count; i++)
                {
                    if (room.DiffLog[i].BaseSequence == clientLastSequence)
                    {
                        startIndex = i;
                        break;
                    }
                }

                if (startIndex >= 0)
                {
                    var slice = new List<DungeonSyncDiff>(room.DiffLog.Count - startIndex);
                    for (int i = startIndex; i < room.DiffLog.Count; i++)
                    {
                        slice.Add(room.DiffLog[i]);
                    }

                    mode = DungeonSyncCatchUpMode.DeltaCatchUp;
                    catchUpDiffs = slice;
                    return true;
                }
            }

            mode = DungeonSyncCatchUpMode.FullSnapshot;
            fullSnapshot = current;
            return true;
        }

        private bool CommitRoomDiff(
            RoomState room,
            IReadOnlyList<DungeonDestructibleState> updatedDestructibles,
            IReadOnlyList<DungeonHazardTimerState> updatedHazards,
            IReadOnlyList<DungeonSwitchState> updatedSwitches,
            long targetTick,
            long targetTimeMs,
            out DungeonSyncDiff diff,
            out DungeonSyncSnapshot updated,
            IReadOnlyList<DungeonHazardWarningState> updatedWarnings = null,
            IReadOnlyList<string> clearedWarningHazardIds = null)
        {
            DungeonSyncSnapshot current = room.CurrentSnapshot;
            long nextSeq = current.Sequence + 1L;
            var dMap = BuildDestructibleMap(current.Destructibles, updatedDestructibles);
            var hMap = BuildHazardMap(current.Hazards, updatedHazards);
            var sMap = BuildSwitchMap(current.Switches, updatedSwitches);
            var wMap = BuildWarningMap(current.Warnings, updatedWarnings, clearedWarningHazardIds);

            var expected = new DungeonSyncSnapshot(
                current.CodecVersion,
                current.GeneratorVersion,
                current.PlanetSeed,
                current.DungeonId,
                current.RoomId,
                targetTick,
                nextSeq,
                targetTimeMs,
                new List<DungeonDestructibleState>(dMap.Values),
                new List<DungeonHazardTimerState>(hMap.Values),
                new List<DungeonSwitchState>(sMap.Values),
                new List<DungeonHazardWarningState>(wMap.Values));

            diff = new DungeonSyncDiff(
                current.CodecVersion,
                current.GeneratorVersion,
                current.PlanetSeed,
                current.DungeonId,
                current.RoomId,
                current.Sequence,
                nextSeq,
                targetTick,
                targetTimeMs,
                expected.StateHash,
                updatedDestructibles,
                updatedHazards,
                updatedSwitches,
                updatedWarnings,
                clearedWarningHazardIds);

            DungeonSyncApplyStatus status = DungeonSyncDataRules.ApplyDiff(current, diff, out updated);
            if (status != DungeonSyncApplyStatus.Applied)
            {
                diff = null;
                updated = current;
                return false;
            }

            room.CurrentSnapshot = updated;
            room.DiffLog.Add(diff);
            while (room.DiffLog.Count > _maxRetainedDiffs)
            {
                room.DiffLog.RemoveAt(0);
            }

            return true;
        }

        private DungeonHazardTimerState[] BuildReconciledHazardsIfElapsed(DungeonSyncSnapshot snap)
        {
            if (snap.Hazards.Count == 0 || CurrentServerTimeMs <= snap.ServerTimeMs)
            {
                return null;
            }

            return ReconcileAllHazards(snap, CurrentServerTimeMs - snap.ServerTimeMs, CurrentServerTick);
        }

        private static DungeonHazardTimerState[] ReconcileAllHazards(
            DungeonSyncSnapshot snap,
            long elapsedMs,
            long targetTick)
        {
            var result = new DungeonHazardTimerState[snap.Hazards.Count];
            for (int i = 0; i < snap.Hazards.Count; i++)
            {
                result[i] = DungeonSyncDataRules.ReconcileHazardTimer(snap.Hazards[i], elapsedMs, targetTick);
            }

            return result;
        }

        private static Dictionary<string, DungeonDestructibleState> BuildDestructibleMap(
            IReadOnlyList<DungeonDestructibleState> current,
            IReadOnlyList<DungeonDestructibleState> updates)
        {
            var map = new Dictionary<string, DungeonDestructibleState>(current.Count + (updates?.Count ?? 0), StringComparer.Ordinal);
            for (int i = 0; i < current.Count; i++)
            {
                map[current[i].ElementId] = current[i];
            }

            if (updates != null)
            {
                for (int i = 0; i < updates.Count; i++)
                {
                    map[updates[i].ElementId] = updates[i];
                }
            }

            return map;
        }

        private static Dictionary<string, DungeonHazardTimerState> BuildHazardMap(
            IReadOnlyList<DungeonHazardTimerState> current,
            IReadOnlyList<DungeonHazardTimerState> updates)
        {
            var map = new Dictionary<string, DungeonHazardTimerState>(current.Count + (updates?.Count ?? 0), StringComparer.Ordinal);
            for (int i = 0; i < current.Count; i++)
            {
                map[current[i].HazardId] = current[i];
            }

            if (updates != null)
            {
                for (int i = 0; i < updates.Count; i++)
                {
                    map[updates[i].HazardId] = updates[i];
                }
            }

            return map;
        }

        private static Dictionary<string, DungeonSwitchState> BuildSwitchMap(
            IReadOnlyList<DungeonSwitchState> current,
            IReadOnlyList<DungeonSwitchState> updates)
        {
            var map = new Dictionary<string, DungeonSwitchState>(current.Count + (updates?.Count ?? 0), StringComparer.Ordinal);
            for (int i = 0; i < current.Count; i++)
            {
                map[current[i].SwitchId] = current[i];
            }

            if (updates != null)
            {
                for (int i = 0; i < updates.Count; i++)
                {
                    map[updates[i].SwitchId] = updates[i];
                }
            }

            return map;
        }

        private static Dictionary<string, DungeonHazardWarningState> BuildWarningMap(
            IReadOnlyList<DungeonHazardWarningState> current,
            IReadOnlyList<DungeonHazardWarningState> updates,
            IReadOnlyList<string> clearedIds)
        {
            var map = new Dictionary<string, DungeonHazardWarningState>(current.Count + (updates?.Count ?? 0), StringComparer.Ordinal);
            for (int i = 0; i < current.Count; i++)
            {
                map[current[i].HazardId] = current[i];
            }

            if (clearedIds != null)
            {
                for (int i = 0; i < clearedIds.Count; i++)
                {
                    map.Remove(clearedIds[i]);
                }
            }

            if (updates != null)
            {
                for (int i = 0; i < updates.Count; i++)
                {
                    map[updates[i].HazardId] = updates[i];
                }
            }

            return map;
        }

        private static bool TryFindWarning(
            IReadOnlyList<DungeonHazardWarningState> list,
            string hazardId,
            out DungeonHazardWarningState found)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i].HazardId, hazardId, StringComparison.Ordinal))
                {
                    found = list[i];
                    return true;
                }
            }

            found = default;
            return false;
        }

        private static HashSet<string> CollectDestroyedBlockers(
            IReadOnlyList<DungeonDestructibleState> destructibles,
            string candidateId,
            bool includeCandidate,
            bool candidateIsDestroyedBlocker)
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            if (destructibles != null)
            {
                for (int i = 0; i < destructibles.Count; i++)
                {
                    DungeonDestructibleState d = destructibles[i];
                    if (d.IsDestroyed && d.IsPermanentBlocker)
                    {
                        set.Add(d.ElementId);
                    }
                }
            }

            if (includeCandidate && !string.IsNullOrEmpty(candidateId))
            {
                if (candidateIsDestroyedBlocker)
                {
                    set.Add(candidateId);
                }
                else
                {
                    set.Remove(candidateId);
                }
            }

            return set;
        }

        private static bool TryFindDestructible(
            IReadOnlyList<DungeonDestructibleState> list,
            string elementId,
            out DungeonDestructibleState found)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i].ElementId, elementId, StringComparison.Ordinal))
                {
                    found = list[i];
                    return true;
                }
            }

            found = default;
            return false;
        }

        private static bool TryFindSwitch(
            IReadOnlyList<DungeonSwitchState> list,
            string switchId,
            out DungeonSwitchState found)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i].SwitchId, switchId, StringComparison.Ordinal))
                {
                    found = list[i];
                    return true;
                }
            }

            found = default;
            return false;
        }

        private static string RoomKey(string dungeonId, string roomId) => dungeonId.Trim() + "::" + roomId.Trim();
    }

    /// <summary>
    /// Client-side pure C# replicator applying authoritative dungeon snapshots and incremental diffs
    /// with integrity validation, atomic hash rollback, and per-room duplicate-hit suppression (P3-62).
    /// </summary>
    /// <remarks>
    /// Pre: expectedGeneratorVersion &gt;= 1; hitLedgerCapacity &gt;= 1; hitDedupWindowTicks &gt;= 0.
    /// Post: fail-closed on version/seed mismatch, corrupt payloads, or hash mismatch.
    /// Side effects: updates per-room snapshots and local presentation hit ledgers on accepted updates.
    /// </remarks>
    public sealed class AuthoritativeDungeonSyncClient
    {
        private readonly int _hitLedgerCapacity;
        private readonly long _hitDedupWindowTicks;
        private readonly Dictionary<string, DungeonSyncSnapshot> _snapshots =
            new Dictionary<string, DungeonSyncSnapshot>(StringComparer.Ordinal);
        private readonly Dictionary<string, DungeonDuplicateHitLedger> _ledgers =
            new Dictionary<string, DungeonDuplicateHitLedger>(StringComparer.Ordinal);

        /// <summary>Creates an unsynchronized dungeon sync client bound to expected session baseline.</summary>
        /// <remarks>
        /// Pre: expectedGeneratorVersion &gt;= 1; hitLedgerCapacity &gt;= 1; hitDedupWindowTicks &gt;= 0.
        /// Post: empty room snapshot cache ready for snapshots and diffs.
        /// Side effects: allocates internal dictionaries.
        /// </remarks>
        public AuthoritativeDungeonSyncClient(
            ulong expectedPlanetSeed,
            int expectedGeneratorVersion,
            int hitLedgerCapacity = 512,
            long hitDedupWindowTicks = 6L)
        {
            Contract.Requires(expectedGeneratorVersion >= 1, "expectedGeneratorVersion must be >= 1");
            Contract.Requires(hitLedgerCapacity >= 1, "hitLedgerCapacity must be >= 1");
            Contract.Requires(hitDedupWindowTicks >= 0L, "hitDedupWindowTicks must be >= 0");

            ExpectedPlanetSeed = expectedPlanetSeed;
            ExpectedGeneratorVersion = expectedGeneratorVersion;
            _hitLedgerCapacity = hitLedgerCapacity;
            _hitDedupWindowTicks = hitDedupWindowTicks;
        }

        /// <summary>Expected authoritative session planet seed.</summary>
        /// <remarks>Pre: none. Post: immutable ulong. Side effects: none.</remarks>
        public ulong ExpectedPlanetSeed { get; }

        /// <summary>Expected authoritative generator version.</summary>
        /// <remarks>Pre: none. Post: &gt;= 1. Side effects: none.</remarks>
        public int ExpectedGeneratorVersion { get; }

        /// <summary>Looks up the latest verified snapshot for a dungeon room.</summary>
        /// <remarks>
        /// Pre: dungeonId and roomId non-empty.
        /// Post: returns true iff a snapshot has been applied for that room.
        /// Side effects: none.
        /// </remarks>
        public bool TryGetSnapshot(string dungeonId, string roomId, out DungeonSyncSnapshot snapshot)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(dungeonId), "dungeonId is required");
            Contract.Requires(!string.IsNullOrWhiteSpace(roomId), "roomId is required");
            return _snapshots.TryGetValue(RoomKey(dungeonId, roomId), out snapshot);
        }

        /// <summary>Returns the last applied sequence for a room, or -1 if unsynchronized.</summary>
        /// <remarks>Pre: dungeonId and roomId non-empty. Post: -1 or &gt;= 0. Side effects: none.</remarks>
        public long GetLastKnownSequence(string dungeonId, string roomId)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(dungeonId), "dungeonId is required");
            Contract.Requires(!string.IsNullOrWhiteSpace(roomId), "roomId is required");
            return _snapshots.TryGetValue(RoomKey(dungeonId, roomId), out DungeonSyncSnapshot s) ? s.Sequence : -1L;
        }

        /// <summary>Returns the last applied state hash for a room, or empty string if unsynchronized.</summary>
        /// <remarks>Pre: dungeonId and roomId non-empty. Post: 16-char hex digest or empty string. Side effects: none.</remarks>
        public string GetLastKnownStateHash(string dungeonId, string roomId)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(dungeonId), "dungeonId is required");
            Contract.Requires(!string.IsNullOrWhiteSpace(roomId), "roomId is required");
            return _snapshots.TryGetValue(RoomKey(dungeonId, roomId), out DungeonSyncSnapshot s) ? s.StateHash : string.Empty;
        }

        /// <summary>Validates and applies a full authoritative snapshot, optionally clearing the room hit ledger on reload.</summary>
        /// <remarks>
        /// Pre: none (null rejected fail-closed as InvalidPayload).
        /// Post: verifies codec/generator/seed and StateHash; ignores older or identical duplicate sequences idempotently;
        ///       clears room hit ledger when isReload is true and snapshot is Applied.
        /// Side effects: updates room snapshot and optionally clears room hit ledger.
        /// </remarks>
        public DungeonSyncApplyStatus ApplyFullSnapshot(DungeonSyncSnapshot snapshot, bool isReload = false)
        {
            if (snapshot == null)
            {
                return DungeonSyncApplyStatus.InvalidPayload;
            }

            if (snapshot.CodecVersion != DungeonSyncDataRules.CodecVersion ||
                snapshot.GeneratorVersion != ExpectedGeneratorVersion ||
                snapshot.PlanetSeed != ExpectedPlanetSeed)
            {
                return DungeonSyncApplyStatus.VersionMismatchRejected;
            }

            if (!string.Equals(DungeonSyncDataRules.ComputeSnapshotHash(snapshot), snapshot.StateHash, StringComparison.Ordinal))
            {
                return DungeonSyncApplyStatus.HashMismatchRolledBack;
            }

            string key = RoomKey(snapshot.DungeonId, snapshot.RoomId);
            if (_snapshots.TryGetValue(key, out DungeonSyncSnapshot existing))
            {
                if (snapshot.Sequence < existing.Sequence)
                {
                    return DungeonSyncApplyStatus.AlreadyAppliedIdempotent;
                }

                if (snapshot.Sequence == existing.Sequence)
                {
                    return string.Equals(existing.StateHash, snapshot.StateHash, StringComparison.Ordinal)
                        ? DungeonSyncApplyStatus.AlreadyAppliedIdempotent
                        : DungeonSyncApplyStatus.HashMismatchRolledBack;
                }
            }

            _snapshots[key] = snapshot;
            if (isReload && _ledgers.TryGetValue(key, out DungeonDuplicateHitLedger ledger))
            {
                ledger.Clear();
            }

            return DungeonSyncApplyStatus.Applied;
        }

        /// <summary>Validates and applies an incremental diff to a previously synced room.</summary>
        /// <remarks>
        /// Pre: none (null returns InvalidPayload).
        /// Post: returns SequenceGapRequiresResync if room is unsynchronized; otherwise commits only when ApplyDiff returns Applied.
        /// Side effects: updates room snapshot on Applied.
        /// </remarks>
        public DungeonSyncApplyStatus ApplyDiff(DungeonSyncDiff diff)
        {
            if (diff == null)
            {
                return DungeonSyncApplyStatus.InvalidPayload;
            }

            if (diff.CodecVersion != DungeonSyncDataRules.CodecVersion ||
                diff.GeneratorVersion != ExpectedGeneratorVersion ||
                diff.PlanetSeed != ExpectedPlanetSeed)
            {
                return DungeonSyncApplyStatus.VersionMismatchRejected;
            }

            string key = RoomKey(diff.DungeonId, diff.RoomId);
            if (!_snapshots.TryGetValue(key, out DungeonSyncSnapshot current))
            {
                return DungeonSyncApplyStatus.SequenceGapRequiresResync;
            }

            DungeonSyncApplyStatus status = DungeonSyncDataRules.ApplyDiff(current, diff, out DungeonSyncSnapshot updated);
            if (status == DungeonSyncApplyStatus.Applied)
            {
                _snapshots[key] = updated;
            }

            return status;
        }

        /// <summary>Deserializes and applies a binary snapshot frame fail-closed.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns DeserializeSnapshot error status on invalid frame; otherwise returns ApplyFullSnapshot status.
        /// Side effects: updates room snapshot and optionally clears hit ledger on Applied.
        /// </remarks>
        public DungeonSyncApplyStatus ApplySnapshotBytes(
            byte[] payload,
            out DungeonSyncSnapshot snapshot,
            bool isReload = false)
        {
            DungeonSyncApplyStatus decode = DungeonSyncDataRules.DeserializeSnapshot(
                payload, DungeonSyncDataRules.CodecVersion, out snapshot);
            if (decode != DungeonSyncApplyStatus.Applied)
            {
                snapshot = null;
                return decode;
            }

            return ApplyFullSnapshot(snapshot, isReload);
        }

        /// <summary>Deserializes and applies a binary incremental diff frame fail-closed.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns DeserializeDiff error status on invalid frame; otherwise returns ApplyDiff status.
        /// Side effects: updates room snapshot on Applied.
        /// </remarks>
        public DungeonSyncApplyStatus ApplyDiffBytes(byte[] payload, out DungeonSyncDiff diff)
        {
            DungeonSyncApplyStatus decode = DungeonSyncDataRules.DeserializeDiff(
                payload, DungeonSyncDataRules.CodecVersion, out diff);
            if (decode != DungeonSyncApplyStatus.Applied)
            {
                diff = null;
                return decode;
            }

            return ApplyDiff(diff);
        }

        /// <summary>Evaluates whether a local hazard hit presentation should play or be suppressed as a replay duplicate.</summary>
        /// <remarks>
        /// Pre: dungeonId and roomId non-empty.
        /// Post: returns true once per unique key outside the tick dedup window; false on duplicates/replays.
        /// Side effects: creates and updates the per-room duplicate-hit ledger.
        /// </remarks>
        public bool TryAcceptLocalHitPresentation(string dungeonId, string roomId, in DungeonHitEventKey hitKey)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(dungeonId), "dungeonId is required");
            Contract.Requires(!string.IsNullOrWhiteSpace(roomId), "roomId is required");
            string key = RoomKey(dungeonId, roomId);
            if (!_ledgers.TryGetValue(key, out DungeonDuplicateHitLedger ledger))
            {
                ledger = new DungeonDuplicateHitLedger(_hitLedgerCapacity, _hitDedupWindowTicks);
                _ledgers.Add(key, ledger);
            }

            return ledger.TryAccept(hitKey);
        }

        private static string RoomKey(string dungeonId, string roomId) => dungeonId.Trim() + "::" + roomId.Trim();
    }
}
