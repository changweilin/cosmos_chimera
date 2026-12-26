using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Net.Api;

namespace Cosmimera.Net.Runtime.Model
{
    /// <summary>
    /// Host-side pure C# reconciler for post-handshake planDiscrete and SettlementPlanner.Hash (netcode.md).
    /// When cross-backend float thresholds flip a client's local hash, the host never rejects the peer;
    /// instead it sends only the mismatched authoritative plan and/or settlement payload.
    /// </summary>
    /// <remarks>
    /// Pre: initialized with a non-null authoritative discrete run plan and settlement layout.
    /// Post: deterministic selective override packets emitted per peer hash report.
    /// Side effects: updates internal epoch and peer sync statistics on host calls.
    /// </remarks>
    public sealed class AuthoritativeWorldPlanHost
    {
        private readonly Dictionary<int, WorldSyncDisposition> _lastPeerDisposition = new Dictionary<int, WorldSyncDisposition>();
        private readonly Dictionary<string, DungeonSyncSnapshot> _dungeonSnapshots = new Dictionary<string, DungeonSyncSnapshot>(StringComparer.Ordinal);

        /// <summary>Creates a host world-plan synchronizer at epoch 1.</summary>
        /// <remarks>
        /// Pre: authoritativePlan and authoritativeSettlement are non-null.
        /// Post: CurrentEpoch == 1; authoritative hashes match payloads.
        /// Side effects: none.
        /// </remarks>
        public AuthoritativeWorldPlanHost(
            AuthoritativeDiscreteRunPlan authoritativePlan,
            AuthoritativeSettlementLayout authoritativeSettlement)
        {
            Contract.Requires(authoritativePlan != null, "authoritativePlan is required");
            Contract.Requires(authoritativeSettlement != null, "authoritativeSettlement is required");

            CurrentEpoch = 1UL;
            AuthoritativePlan = authoritativePlan;
            AuthoritativeSettlement = authoritativeSettlement;
        }

        /// <summary>Monotonically increasing world generation epoch.</summary>
        /// <remarks>Pre: none. Post: &gt;= 1. Side effects: none.</remarks>
        public ulong CurrentEpoch { get; private set; }

        /// <summary>Current authoritative discrete run plan.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public AuthoritativeDiscreteRunPlan AuthoritativePlan { get; private set; }

        /// <summary>Current authoritative settlement layout.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public AuthoritativeSettlementLayout AuthoritativeSettlement { get; private set; }

        /// <summary>Advances the host to a new world epoch (e.g. after seed rotation) with fresh authoritative payloads.</summary>
        /// <remarks>
        /// Pre: nextPlan and nextSettlement are non-null.
        /// Post: CurrentEpoch incremented by 1; peer disposition cache cleared.
        /// Side effects: mutates host authoritative state.
        /// </remarks>
        public ulong RotateEpoch(
            AuthoritativeDiscreteRunPlan nextPlan,
            AuthoritativeSettlementLayout nextSettlement)
        {
            Contract.Requires(nextPlan != null, "nextPlan is required");
            Contract.Requires(nextSettlement != null, "nextSettlement is required");

            CurrentEpoch++;
            AuthoritativePlan = nextPlan;
            AuthoritativeSettlement = nextSettlement;
            _lastPeerDisposition.Clear();
            return CurrentEpoch;
        }

        /// <summary>
        /// Evaluates a client's post-generation hash report and produces a selective override packet.
        /// Per netcode.md, planDiscrete or SettlementPlanner.Hash mismatch triggers authoritative override, never rejection.
        /// </summary>
        /// <remarks>
        /// Pre: report.PeerId &gt; 0.
        /// Post: returns MatchedLocal when hashes match, or OverridePlanOnly / OverrideSettlementOnly / OverrideBoth when drifted.
        /// Side effects: records last disposition for report.PeerId.
        /// </remarks>
        public AuthoritativeWorldSyncPacket EvaluateClientHashes(ClientWorldHashReport report)
        {
            Contract.Requires(report.PeerId > 0, "report.PeerId must be > 0");

            // If client reported an outdated epoch, force full authoritative sync for the current epoch.
            bool epochMatches = report.Epoch == CurrentEpoch;
            bool planMatches = epochMatches && report.ClientPlanDiscreteHash == AuthoritativePlan.PlanDiscreteHash;
            bool settlementMatches = epochMatches && report.ClientSettlementLayoutHash == AuthoritativeSettlement.SettlementLayoutHash;

            WorldSyncDisposition disposition;
            AuthoritativeDiscreteRunPlan planOverride = null;
            AuthoritativeSettlementLayout settlementOverride = null;

            if (planMatches && settlementMatches)
            {
                disposition = WorldSyncDisposition.MatchedLocal;
            }
            else if (!planMatches && settlementMatches)
            {
                disposition = WorldSyncDisposition.OverridePlanOnly;
                planOverride = AuthoritativePlan;
            }
            else if (planMatches && !settlementMatches)
            {
                disposition = WorldSyncDisposition.OverrideSettlementOnly;
                settlementOverride = AuthoritativeSettlement;
            }
            else
            {
                disposition = WorldSyncDisposition.OverrideBoth;
                planOverride = AuthoritativePlan;
                settlementOverride = AuthoritativeSettlement;
            }

            _lastPeerDisposition[report.PeerId] = disposition;

            return new AuthoritativeWorldSyncPacket(
                CurrentEpoch,
                disposition,
                AuthoritativePlan.PlanDiscreteHash,
                AuthoritativeSettlement.SettlementLayoutHash,
                planOverride,
                settlementOverride);
        }

        /// <summary>Gets the last sync disposition recorded for a peer.</summary>
        /// <remarks>Pre: peerId &gt; 0. Post: returns true iff peer has reported hashes in CurrentEpoch. Side effects: none.</remarks>
        public bool TryGetLastDisposition(int peerId, out WorldSyncDisposition disposition)
        {
            Contract.Requires(peerId > 0, "peerId must be > 0");
            return _lastPeerDisposition.TryGetValue(peerId, out disposition);
        }

        /// <summary>Registers or replaces the authoritative P3-62 snapshot for a dungeon room.</summary>
        /// <remarks>
        /// Pre: snapshot non-null.
        /// Post: TryGetDungeonSnapshot returns this snapshot for the same dungeonId/roomId.
        /// Side effects: updates host dungeon snapshot cache.
        /// </remarks>
        public void RegisterDungeonSnapshot(DungeonSyncSnapshot snapshot)
        {
            Contract.Requires(snapshot != null, "snapshot is required");
            _dungeonSnapshots[DungeonRoomKey(snapshot.DungeonId, snapshot.RoomId)] = snapshot;
        }

        /// <summary>Looks up the current authoritative P3-62 snapshot for a dungeon room.</summary>
        /// <remarks>
        /// Pre: dungeonId and roomId non-empty.
        /// Post: returns true iff a snapshot has been registered for that room.
        /// Side effects: none.
        /// </remarks>
        public bool TryGetDungeonSnapshot(string dungeonId, string roomId, out DungeonSyncSnapshot snapshot)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(dungeonId) && !string.IsNullOrWhiteSpace(roomId), "ids are required");
            return _dungeonSnapshots.TryGetValue(DungeonRoomKey(dungeonId, roomId), out snapshot);
        }

        /// <summary>Applies an incremental P3-62 diff to the registered authoritative dungeon snapshot.</summary>
        /// <remarks>
        /// Pre: diff non-null.
        /// Post: updates stored snapshot only when status == Applied; returns SequenceGapRequiresResync if unregistered.
        /// Side effects: mutates host dungeon snapshot cache on Applied.
        /// </remarks>
        public DungeonSyncApplyStatus ApplyDungeonDiff(DungeonSyncDiff diff, out DungeonSyncSnapshot updated)
        {
            Contract.Requires(diff != null, "diff is required");
            string key = DungeonRoomKey(diff.DungeonId, diff.RoomId);
            if (!_dungeonSnapshots.TryGetValue(key, out DungeonSyncSnapshot current))
            {
                updated = null;
                return DungeonSyncApplyStatus.SequenceGapRequiresResync;
            }

            DungeonSyncApplyStatus status = DungeonSyncDataRules.ApplyDiff(current, diff, out updated);
            if (status == DungeonSyncApplyStatus.Applied)
            {
                _dungeonSnapshots[key] = updated;
            }

            return status;
        }

        /// <summary>Captures a pre-battle checkpoint for the registered room snapshot (P3-62).</summary>
        /// <remarks>
        /// Pre: checkpointId non-empty; room snapshot registered.
        /// Post: immutable checkpoint holding the current authoritative snapshot.
        /// Side effects: none.
        /// </remarks>
        public DungeonPreBattleCheckpoint CaptureDungeonCheckpoint(string checkpointId, string dungeonId, string roomId)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(checkpointId), "checkpointId is required");
            string key = DungeonRoomKey(dungeonId, roomId);
            Contract.Requires(_dungeonSnapshots.ContainsKey(key), "dungeon room snapshot not registered");
            return DungeonSyncDataRules.CapturePreBattleCheckpoint(checkpointId, _dungeonSnapshots[key]);
        }

        /// <summary>Restores the registered room snapshot to a pre-battle checkpoint (P3-62).</summary>
        /// <remarks>
        /// Pre: checkpoint non-null; reloadServerTick/time/sequence satisfy RestorePreBattleState.
        /// Post: host cache updated to restored snapshot; hitLedger cleared when supplied.
        /// Side effects: mutates host dungeon snapshot cache and optionally hitLedger.
        /// </remarks>
        public DungeonSyncSnapshot RestoreDungeonCheckpoint(
            DungeonPreBattleCheckpoint checkpoint,
            long reloadServerTick,
            long reloadServerTimeMs,
            long nextSequence,
            DungeonDuplicateHitLedger hitLedger = null)
        {
            DungeonSyncSnapshot restored = DungeonSyncDataRules.RestorePreBattleState(
                checkpoint, reloadServerTick, reloadServerTimeMs, nextSequence, hitLedger);
            _dungeonSnapshots[DungeonRoomKey(restored.DungeonId, restored.RoomId)] = restored;
            return restored;
        }

        private static string DungeonRoomKey(string dungeonId, string roomId) => dungeonId + "::" + roomId;
    }

    /// <summary>
    /// Client-side pure C# receiver that applies host authoritative planDiscrete and SettlementPlanner overrides
    /// with monotonic epoch protection and hash-integrity verification.
    /// </summary>
    /// <remarks>
    /// Pre: initialized with locally generated plan and settlement.
    /// Post: atomically adopts host overrides on valid packets; rejects stale epochs or tampered payloads fail-closed.
    /// Side effects: mutates active plan, settlement, and AppliedEpoch on valid apply.
    /// </remarks>
    public sealed class AuthoritativeWorldPlanClient
    {
        /// <summary>Creates a client world-plan receiver initialized with local generated state.</summary>
        /// <remarks>
        /// Pre: localPlan and localSettlement are non-null.
        /// Post: AppliedEpoch == 0; ActivePlan and ActiveSettlement hold local copies.
        /// Side effects: none.
        /// </remarks>
        public AuthoritativeWorldPlanClient(
            AuthoritativeDiscreteRunPlan localPlan,
            AuthoritativeSettlementLayout localSettlement)
        {
            Contract.Requires(localPlan != null, "localPlan is required");
            Contract.Requires(localSettlement != null, "localSettlement is required");

            ActivePlan = localPlan;
            ActiveSettlement = localSettlement;
            AppliedEpoch = 0UL;
        }

        /// <summary>Highest authoritative epoch successfully applied by this client.</summary>
        /// <remarks>Pre: none. Post: monotonically non-decreasing. Side effects: none.</remarks>
        public ulong AppliedEpoch { get; private set; }

        /// <summary>Currently active discrete run plan (local or host-overridden).</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public AuthoritativeDiscreteRunPlan ActivePlan { get; private set; }

        /// <summary>Currently active settlement layout (local or host-overridden).</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public AuthoritativeSettlementLayout ActiveSettlement { get; private set; }

        /// <summary>Builds a post-generation hash report for transmission to the host.</summary>
        /// <remarks>
        /// Pre: peerId &gt; 0; targetEpoch &gt; 0.
        /// Post: returns report reflecting current ActivePlan and ActiveSettlement hashes.
        /// Side effects: none.
        /// </remarks>
        public ClientWorldHashReport BuildHashReport(int peerId, ulong targetEpoch)
        {
            Contract.Requires(peerId > 0, "peerId must be > 0");
            Contract.Requires(targetEpoch > 0UL, "targetEpoch must be > 0");

            return new ClientWorldHashReport(
                peerId,
                targetEpoch,
                ActivePlan.GeneratorVersion,
                ActivePlan.PlanDiscreteHash,
                ActiveSettlement.SettlementLayoutHash);
        }

        /// <summary>Validates and applies an authoritative sync packet from the host.</summary>
        /// <remarks>
        /// Pre: packet may be null (treated fail-closed as RejectedInvalidPayload).
        /// Post: atomically updates ActivePlan/ActiveSettlement/AppliedEpoch only if epoch and hash checks pass.
        /// Side effects: mutates client active world state on accepted packet.
        /// </remarks>
        public WorldSyncDisposition ApplySyncPacket(AuthoritativeWorldSyncPacket packet)
        {
            if (packet == null)
            {
                return WorldSyncDisposition.RejectedInvalidPayload;
            }

            if (packet.Epoch < AppliedEpoch)
            {
                return WorldSyncDisposition.RejectedEpochStale;
            }

            AuthoritativeDiscreteRunPlan nextPlan = ActivePlan;
            AuthoritativeSettlementLayout nextSettlement = ActiveSettlement;

            switch (packet.Disposition)
            {
                case WorldSyncDisposition.MatchedLocal:
                    if (ActivePlan.PlanDiscreteHash != packet.AuthoritativePlanHash ||
                        ActiveSettlement.SettlementLayoutHash != packet.AuthoritativeSettlementHash)
                    {
                        return WorldSyncDisposition.RejectedInvalidPayload;
                    }
                    break;

                case WorldSyncDisposition.OverridePlanOnly:
                    if (packet.PlanOverride == null ||
                        packet.PlanOverride.ComputePlanDiscreteHash() != packet.AuthoritativePlanHash ||
                        ActiveSettlement.SettlementLayoutHash != packet.AuthoritativeSettlementHash)
                    {
                        return WorldSyncDisposition.RejectedInvalidPayload;
                    }
                    nextPlan = packet.PlanOverride;
                    break;

                case WorldSyncDisposition.OverrideSettlementOnly:
                    if (packet.SettlementOverride == null ||
                        packet.SettlementOverride.ComputeSettlementHash() != packet.AuthoritativeSettlementHash ||
                        ActivePlan.PlanDiscreteHash != packet.AuthoritativePlanHash)
                    {
                        return WorldSyncDisposition.RejectedInvalidPayload;
                    }
                    nextSettlement = packet.SettlementOverride;
                    break;

                case WorldSyncDisposition.OverrideBoth:
                    if (packet.PlanOverride == null ||
                        packet.SettlementOverride == null ||
                        packet.PlanOverride.ComputePlanDiscreteHash() != packet.AuthoritativePlanHash ||
                        packet.SettlementOverride.ComputeSettlementHash() != packet.AuthoritativeSettlementHash)
                    {
                        return WorldSyncDisposition.RejectedInvalidPayload;
                    }
                    nextPlan = packet.PlanOverride;
                    nextSettlement = packet.SettlementOverride;
                    break;

                default:
                    return WorldSyncDisposition.RejectedInvalidPayload;
            }

            ActivePlan = nextPlan;
            ActiveSettlement = nextSettlement;
            AppliedEpoch = packet.Epoch;
            return packet.Disposition;
        }

        /// <summary>Applies an authoritative P3-62 dungeon diff on the client with atomic rollback on hash mismatch.</summary>
        /// <remarks>
        /// Pre: current and diff non-null.
        /// Post: delegates directly to <see cref="DungeonSyncDataRules.ApplyDiff"/>.
        /// Side effects: none.
        /// </remarks>
        public DungeonSyncApplyStatus ApplyDungeonDiff(
            DungeonSyncSnapshot current,
            DungeonSyncDiff diff,
            out DungeonSyncSnapshot updated) =>
            DungeonSyncDataRules.ApplyDiff(current, diff, out updated);

        /// <summary>Deserializes a full P3-62 dungeon snapshot payload for late join or reconnect resync.</summary>
        /// <remarks>
        /// Pre: payload may be null (treated fail-closed as InvalidPayload).
        /// Post: delegates directly to <see cref="DungeonSyncDataRules.DeserializeSnapshot"/>.
        /// Side effects: none.
        /// </remarks>
        public DungeonSyncApplyStatus DeserializeDungeonResync(
            byte[] payload,
            out DungeonSyncSnapshot snapshot) =>
            DungeonSyncDataRules.DeserializeSnapshot(payload, DungeonSyncDataRules.CodecVersion, out snapshot);
    }
}
