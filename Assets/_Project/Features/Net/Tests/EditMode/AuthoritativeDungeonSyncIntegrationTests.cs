using System;
using System.Collections.Generic;
using System.Threading;
using Cosmimera.Core.Contracts;
using Cosmimera.Net.Api;
using Cosmimera.Net.Runtime.Model;
using NUnit.Framework;

namespace Cosmimera.Net.Tests
{
    [TestFixture]
    public sealed class AuthoritativeDungeonSyncIntegrationTests
    {
        private const ulong FixedSeed = 0x0000000050333632UL;
        private const int FixedGenVersion = 2;

        private static void PumpUntil(Func<bool> done, NetRoomHost host, params NetRoomClient[] clients)
        {
            int elapsed = 0;
            while (!done() && elapsed < 2000)
            {
                host?.Poll();
                for (int i = 0; i < clients.Length; i++)
                {
                    clients[i]?.Poll();
                }

                Thread.Sleep(10);
                elapsed += 10;
            }
        }

        private static DungeonSyncSnapshot CreateRoomSnapshot(
            string dungeonId = "volcano",
            string roomId = "room_main",
            long tick = 0L,
            long timeMs = 0L,
            bool includeRouteBlockers = false)
        {
            var destructibles = includeRouteBlockers
                ? new[]
                {
                    new DungeonDestructibleState("collapse_a", false, true, false, -1L),
                    new DungeonDestructibleState("collapse_b", false, true, false, -1L),
                    new DungeonDestructibleState("dprop_0", false, false, false, -1L),
                }
                : new[]
                {
                    new DungeonDestructibleState("dprop_0", false, false, false, -1L),
                    new DungeonDestructibleState("gate_rock", false, false, true, -1L),
                };

            var hazards = new[]
            {
                new DungeonHazardTimerState(
                    "vent_1",
                    DungeonHazardPhase.Idle,
                    idleDurationMs: 4000,
                    telegraphDurationMs: 1500,
                    triggerDurationMs: 2000,
                    recoverDurationMs: 2500,
                    remainingPhaseMs: 4000,
                    deferCount: 0,
                    lastUpdatedTick: tick),
            };

            var switches = new[]
            {
                new DungeonSwitchState("arena_seal", false, true, -1L),
                new DungeonSwitchState("relay_west", false, true, -1L),
            };

            return new DungeonSyncSnapshot(
                DungeonSyncDataRules.CodecVersion,
                FixedGenVersion,
                FixedSeed,
                dungeonId,
                roomId,
                serverTick: tick,
                sequence: 0L,
                serverTimeMs: timeMs,
                destructibles: destructibles,
                hazards: hazards,
                switches: switches);
        }

        private static DungeonRouteEdge[] CreateDualRouteEdges() => new[]
        {
            new DungeonRouteEdge("entry", "mid_a", blockerElementId: "collapse_a"),
            new DungeonRouteEdge("mid_a", "arena"),
            new DungeonRouteEdge("entry", "mid_b", blockerElementId: "collapse_b"),
            new DungeonRouteEdge("mid_b", "arena"),
            new DungeonRouteEdge("arena", "exit"),
        };

        private static void WireClient(NetRoomClient netClient, AuthoritativeDungeonSyncClient syncClient)
        {
            netClient.DungeonSnapshotReceived += (snap, isReload) => syncClient.ApplyFullSnapshot(snap, isReload);
            netClient.DungeonDiffReceived += diff => syncClient.ApplyDiff(diff);
        }

        [Test]
        public void ListenServer_syncs_hazards_destructibles_and_switches_over_tcp()
        {
            var syncHost = new AuthoritativeDungeonSyncHost(FixedSeed, FixedGenVersion);
            syncHost.RegisterRoom(CreateRoomSnapshot(), "entry", "arena", "exit", CreateDualRouteEdges());

            using (var host = new NetRoomHost(NetSessionRole.ListenServer, "DungeonCoop", "Host", 0,
                RoomGameMode.CoOp, "lava_planet", FixedSeed, 4, 7, "h1"))
            {
                host.AttachDungeonSyncHost(syncHost);
                var req = new HandshakeRequest("Peer2", NetRoomInfo.CurrentProtocolVersion, 7, "h1");
                Assert.That(NetRoomClient.TryConnect("127.0.0.1", host.BoundPort, req, out NetRoomClient client, out string err), Is.True, err);
                using (client)
                {
                    var syncClient = new AuthoritativeDungeonSyncClient(FixedSeed, FixedGenVersion);
                    WireClient(client, syncClient);
                    PumpUntil(() => client.HandshakeCompleted && client.Handshake.Accepted, host, client);

                    Assert.That(client.SendDungeonSyncRequest("volcano", "room_main", -1L, string.Empty), Is.True);
                    PumpUntil(() => syncClient.TryGetSnapshot("volcano", "room_main", out _), host, client);

                    // Destroy a prop and toggle a switch from client -> host authoritative broadcast.
                    Assert.That(client.SendDungeonDestroyCommand("volcano", "room_main", "dprop_0", false, false), Is.True);
                    Assert.That(client.SendDungeonSwitchCommand("volcano", "room_main", "arena_seal", true, true), Is.True);

                    // Advance clock past Idle (4000 ms) into Telegraph.
                    var diffs = new List<DungeonSyncDiff>();
                    syncHost.AdvanceClock(50L, 4200L, diffs);
                    for (int i = 0; i < diffs.Count; i++)
                    {
                        host.BroadcastDungeonDiff(diffs[i]);
                    }

                    PumpUntil(() =>
                        syncClient.TryGetSnapshot("volcano", "room_main", out DungeonSyncSnapshot s) &&
                        s.Destructibles[0].IsDestroyed &&
                        s.Switches[0].IsActivated &&
                        s.Hazards[0].Phase == DungeonHazardPhase.Telegraph,
                        host, client);

                    Assert.That(syncHost.TryGetSnapshot("volcano", "room_main", out DungeonSyncSnapshot hostSnap), Is.True);
                    Assert.That(syncClient.TryGetSnapshot("volcano", "room_main", out DungeonSyncSnapshot clientSnap), Is.True);
                    Assert.That(clientSnap.StateHash, Is.EqualTo(hostSnap.StateHash));
                    Assert.That(clientSnap.Hazards[0].RemainingPhaseMs, Is.EqualTo(1300));
                }
            }
        }

        [Test]
        public void DedicatedServer_enforces_permanent_block_prevention_and_rejects_sole_route_block()
        {
            var syncHost = new AuthoritativeDungeonSyncHost(FixedSeed, FixedGenVersion);
            syncHost.RegisterRoom(CreateRoomSnapshot(includeRouteBlockers: true), "entry", "arena", "exit", CreateDualRouteEdges());

            using (var host = new NetRoomHost(NetSessionRole.DedicatedServer, "DedDungeon", "Ded", 0,
                RoomGameMode.CoOp, "cave_planet", FixedSeed, 4, 7, "h1"))
            {
                host.AttachDungeonSyncHost(syncHost);
                var req = new HandshakeRequest("Miner", NetRoomInfo.CurrentProtocolVersion, 7, "h1");
                Assert.That(NetRoomClient.TryConnect("127.0.0.1", host.BoundPort, req, out NetRoomClient client, out string err), Is.True, err);
                using (client)
                {
                    var syncClient = new AuthoritativeDungeonSyncClient(FixedSeed, FixedGenVersion);
                    WireClient(client, syncClient);
                    PumpUntil(() => client.HandshakeCompleted && client.Handshake.Accepted, host, client);

                    Assert.That(client.SendDungeonSyncRequest("volcano", "room_main", -1L, string.Empty), Is.True);
                    PumpUntil(() => syncClient.TryGetSnapshot("volcano", "room_main", out _), host, client);

                    // Blocking first branch leaves redundant path open -> Applied.
                    Assert.That(client.SendDungeonDestroyCommand("volcano", "room_main", "collapse_a", true, false), Is.True);
                    PumpUntil(() => syncClient.TryGetSnapshot("volcano", "room_main", out DungeonSyncSnapshot s) &&
                                    s.Destructibles[0].IsDestroyed, host, client);

                    // Blocking second branch would sever sole route -> PermanentBlockRejected.
                    Assert.That(client.SendDungeonDestroyCommand("volcano", "room_main", "collapse_b", true, false), Is.True);
                    PumpUntil(() => client.LastDungeonRejectStatus == DungeonSyncApplyStatus.PermanentBlockRejected, host, client);
                    Assert.That(client.LastDungeonRejectTargetId, Is.EqualTo("collapse_b"));

                    Assert.That(syncHost.TryGetSnapshot("volcano", "room_main", out DungeonSyncSnapshot hostSnap), Is.True);
                    Assert.That(hostSnap.Destructibles[0].IsDestroyed, Is.True);
                    Assert.That(hostSnap.Destructibles[1].IsDestroyed, Is.False);
                }
            }
        }

        [Test]
        public void Late_join_client_receives_reconciled_remaining_timers_destructibles_and_switches()
        {
            var syncHost = new AuthoritativeDungeonSyncHost(FixedSeed, FixedGenVersion);
            syncHost.RegisterRoom(CreateRoomSnapshot(), "entry", "arena", "exit", CreateDualRouteEdges());

            using (var host = new NetRoomHost(NetSessionRole.ListenServer, "LateJoin", "Host", 0,
                RoomGameMode.CoOp, "lava_planet", FixedSeed, 4, 7, "h1"))
            {
                host.AttachDungeonSyncHost(syncHost);
                var req1 = new HandshakeRequest("Peer1", NetRoomInfo.CurrentProtocolVersion, 7, "h1");
                Assert.That(NetRoomClient.TryConnect("127.0.0.1", host.BoundPort, req1, out NetRoomClient c1, out string err1), Is.True, err1);
                using (c1)
                {
                    var s1 = new AuthoritativeDungeonSyncClient(FixedSeed, FixedGenVersion);
                    WireClient(c1, s1);
                    PumpUntil(() => c1.HandshakeCompleted && c1.Handshake.Accepted, host, c1);
                    c1.SendDungeonSyncRequest("volcano", "room_main", -1L, string.Empty);
                    PumpUntil(() => s1.TryGetSnapshot("volcano", "room_main", out _), host, c1);

                    // Advance past Idle(4000) + Telegraph(1500) + 700ms into Trigger => 1300ms remaining.
                    Assert.That(syncHost.TrySetDestructibleState("volcano", "room_main", "dprop_0", true, false, false,
                        out DungeonSyncDiff d1, out _), Is.EqualTo(DungeonSyncApplyStatus.Applied));
                    host.BroadcastDungeonDiff(d1);
                    Assert.That(syncHost.TrySetSwitchState("volcano", "room_main", "relay_west", true, true,
                        out DungeonSyncDiff d2, out _), Is.EqualTo(DungeonSyncApplyStatus.Applied));
                    host.BroadcastDungeonDiff(d2);
                    syncHost.AdvanceClock(200L, 6200L, null);
                    PumpUntil(() => s1.GetLastKnownSequence("volcano", "room_main") == 2L, host, c1);

                    // Late joiner enters mid-Trigger; host emits reconcile diff to c1 and full snapshot to c2.
                    var req2 = new HandshakeRequest("LateJoiner", NetRoomInfo.CurrentProtocolVersion, 7, "h1");
                    Assert.That(NetRoomClient.TryConnect("127.0.0.1", host.BoundPort, req2, out NetRoomClient c2, out string err2), Is.True, err2);
                    using (c2)
                    {
                        var s2 = new AuthoritativeDungeonSyncClient(FixedSeed, FixedGenVersion);
                        WireClient(c2, s2);
                        PumpUntil(() => c2.HandshakeCompleted && c2.Handshake.Accepted, host, c1, c2);
                        c2.SendDungeonSyncRequest("volcano", "room_main", -1L, string.Empty);

                        PumpUntil(() =>
                            s2.TryGetSnapshot("volcano", "room_main", out DungeonSyncSnapshot lSnap) &&
                            s1.TryGetSnapshot("volcano", "room_main", out DungeonSyncSnapshot pSnap) &&
                            lSnap.StateHash == pSnap.StateHash,
                            host, c1, c2);

                        Assert.That(s2.TryGetSnapshot("volcano", "room_main", out DungeonSyncSnapshot lateSnap), Is.True);
                        Assert.That(lateSnap.Hazards[0].Phase, Is.EqualTo(DungeonHazardPhase.Trigger));
                        Assert.That(lateSnap.Hazards[0].RemainingPhaseMs, Is.EqualTo(1300));
                        Assert.That(lateSnap.Destructibles[0].IsDestroyed, Is.True);
                        Assert.That(lateSnap.Switches[1].IsActivated, Is.True);
                    }
                }
            }
        }

        [Test]
        public void Disconnect_and_reconnect_converges_via_delta_and_full_fallback_without_duplicate_hits()
        {
            var syncHost = new AuthoritativeDungeonSyncHost(FixedSeed, FixedGenVersion, maxRetainedDiffs: 2, hitDedupWindowTicks: 6L);
            syncHost.RegisterRoom(CreateRoomSnapshot(), "entry", "arena", "exit", CreateDualRouteEdges());

            using (var host = new NetRoomHost(NetSessionRole.DedicatedServer, "Reconnect", "Ded", 0,
                RoomGameMode.CoOp, "lava_planet", FixedSeed, 4, 7, "h1"))
            {
                host.AttachDungeonSyncHost(syncHost);
                var syncClient = new AuthoritativeDungeonSyncClient(FixedSeed, FixedGenVersion, hitDedupWindowTicks: 6L);

                // Initial connection.
                var req1 = new HandshakeRequest("Runner", NetRoomInfo.CurrentProtocolVersion, 7, "h1");
                Assert.That(NetRoomClient.TryConnect("127.0.0.1", host.BoundPort, req1, out NetRoomClient c1, out string err1), Is.True, err1);
                using (c1)
                {
                    WireClient(c1, syncClient);
                    PumpUntil(() => c1.HandshakeCompleted && c1.Handshake.Accepted, host, c1);
                    c1.SendDungeonSyncRequest("volcano", "room_main", -1L, string.Empty);
                    PumpUntil(() => syncClient.GetLastKnownSequence("volcano", "room_main") == 0L, host, c1);
                }

                // Client recorded hit #1 before disconnecting; replay inside dedup window must be suppressed.
                var hit1 = new DungeonHitEventKey("vent_1", "player_2", cycleIndex: 0, tick: 10);
                Assert.That(syncHost.TryAcceptHazardHit("volcano", "room_main", hit1), Is.True);
                Assert.That(syncClient.TryAcceptLocalHitPresentation("volcano", "room_main", hit1), Is.True);

                // 1 diff while disconnected -> fits in maxRetainedDiffs (2) -> delta catch-up.
                Assert.That(syncHost.TrySetSwitchState("volcano", "room_main", "relay_west", true, true, out _, out _),
                    Is.EqualTo(DungeonSyncApplyStatus.Applied));

                var req2 = new HandshakeRequest("Runner", NetRoomInfo.CurrentProtocolVersion, 7, "h1");
                Assert.That(NetRoomClient.TryConnect("127.0.0.1", host.BoundPort, req2, out NetRoomClient c2, out string err2), Is.True, err2);
                using (c2)
                {
                    WireClient(c2, syncClient);
                    PumpUntil(() => c2.HandshakeCompleted && c2.Handshake.Accepted, host, c2);
                    c2.SendDungeonSyncRequest("volcano", "room_main",
                        syncClient.GetLastKnownSequence("volcano", "room_main"),
                        syncClient.GetLastKnownStateHash("volcano", "room_main"));
                    PumpUntil(() => syncClient.GetLastKnownSequence("volcano", "room_main") == 1L, host, c2);
                    Assert.That(syncHost.TryAcceptHazardHit("volcano", "room_main", hit1), Is.False);
                    Assert.That(syncClient.TryAcceptLocalHitPresentation("volcano", "room_main", hit1), Is.False);

                    // Already up-to-date verification produces DNG_ACK.
                    c2.SendDungeonSyncRequest("volcano", "room_main",
                        syncClient.GetLastKnownSequence("volcano", "room_main"),
                        syncClient.GetLastKnownStateHash("volcano", "room_main"));
                    PumpUntil(() => c2.LastDungeonAckSequence == 1L, host, c2);
                    Assert.That(c2.LastDungeonAckSequence, Is.EqualTo(1L));
                }

                // Overflow diff buffer (> maxRetainedDiffs 2) -> forces FullSnapshot fallback on reconnect.
                syncHost.TrySetSwitchState("volcano", "room_main", "relay_west", false, true, out _, out _);
                syncHost.TrySetSwitchState("volcano", "room_main", "arena_seal", true, true, out _, out _);
                syncHost.TrySetDestructibleState("volcano", "room_main", "dprop_0", true, false, false, out _, out _);

                var req3 = new HandshakeRequest("Runner", NetRoomInfo.CurrentProtocolVersion, 7, "h1");
                Assert.That(NetRoomClient.TryConnect("127.0.0.1", host.BoundPort, req3, out NetRoomClient c3, out string err3), Is.True, err3);
                using (c3)
                {
                    WireClient(c3, syncClient);
                    PumpUntil(() => c3.HandshakeCompleted && c3.Handshake.Accepted, host, c3);
                    c3.SendDungeonSyncRequest("volcano", "room_main",
                        syncClient.GetLastKnownSequence("volcano", "room_main"),
                        syncClient.GetLastKnownStateHash("volcano", "room_main"));
                    PumpUntil(() => syncClient.GetLastKnownSequence("volcano", "room_main") == 4L, host, c3);

                    Assert.That(syncHost.TryGetSnapshot("volcano", "room_main", out DungeonSyncSnapshot hostSnap), Is.True);
                    Assert.That(syncClient.GetLastKnownStateHash("volcano", "room_main"), Is.EqualTo(hostSnap.StateHash));
                }
            }
        }

        [Test]
        public void Pre_battle_checkpoint_reload_restores_state_clears_ledger_and_resyncs_connected_and_reconnecting_clients()
        {
            var syncHost = new AuthoritativeDungeonSyncHost(FixedSeed, FixedGenVersion);
            syncHost.RegisterRoom(CreateRoomSnapshot(), "entry", "arena", "exit", CreateDualRouteEdges());
            syncHost.CapturePreBattleCheckpoint("pre_boss", "volcano", "room_main");

            using (var host = new NetRoomHost(NetSessionRole.ListenServer, "ReloadRoom", "Host", 0,
                RoomGameMode.CoOp, "lava_planet", FixedSeed, 4, 7, "h1"))
            {
                host.AttachDungeonSyncHost(syncHost);
                var req1 = new HandshakeRequest("Ally1", NetRoomInfo.CurrentProtocolVersion, 7, "h1");
                Assert.That(NetRoomClient.TryConnect("127.0.0.1", host.BoundPort, req1, out NetRoomClient c1, out string err1), Is.True, err1);
                using (c1)
                {
                    var s1 = new AuthoritativeDungeonSyncClient(FixedSeed, FixedGenVersion);
                    WireClient(c1, s1);
                    PumpUntil(() => c1.HandshakeCompleted && c1.Handshake.Accepted, host, c1);
                    c1.SendDungeonSyncRequest("volcano", "room_main", -1L, string.Empty);
                    PumpUntil(() => s1.TryGetSnapshot("volcano", "room_main", out _), host, c1);

                    // Mutate destructible, switch, defer hazard, and record hit during fight.
                    syncHost.AdvanceClock(20L, 1000L, null);
                    Assert.That(syncHost.TrySetDestructibleState("volcano", "room_main", "dprop_0", true, false, false,
                        out DungeonSyncDiff d1, out _), Is.EqualTo(DungeonSyncApplyStatus.Applied));
                    host.BroadcastDungeonDiff(d1);
                    Assert.That(syncHost.TryDeferHazard("volcano", "room_main", "vent_1", 900,
                        out DungeonSyncDiff d2, out _), Is.EqualTo(DungeonSyncApplyStatus.Applied));
                    host.BroadcastDungeonDiff(d2);
                    var hitKey = new DungeonHitEventKey("vent_1", "player_1", cycleIndex: 1, tick: 25);
                    Assert.That(syncHost.TryAcceptHazardHit("volcano", "room_main", hitKey), Is.True);
                    Assert.That(s1.TryAcceptLocalHitPresentation("volcano", "room_main", hitKey), Is.True);
                    PumpUntil(() => s1.GetLastKnownSequence("volcano", "room_main") == 2L, host, c1);

                    // Pre-battle reload restores intact destructible & resets hazard, clears hit ledgers, forces FullSnapshot.
                    Assert.That(host.RestoreAndBroadcastDungeonCheckpoint("pre_boss", "volcano", "room_main",
                        100L, 5000L, out DungeonSyncSnapshot restored), Is.EqualTo(DungeonSyncApplyStatus.Applied));
                    PumpUntil(() => s1.GetLastKnownSequence("volcano", "room_main") == restored.Sequence, host, c1);

                    Assert.That(s1.TryGetSnapshot("volcano", "room_main", out DungeonSyncSnapshot c1Snap), Is.True);
                    Assert.That(c1Snap.Destructibles[0].IsDestroyed, Is.False);
                    Assert.That(c1Snap.Hazards[0].Phase, Is.EqualTo(DungeonHazardPhase.Idle));
                    Assert.That(syncHost.TryAcceptHazardHit("volcano", "room_main", hitKey), Is.True);
                    Assert.That(s1.TryAcceptLocalHitPresentation("volcano", "room_main", hitKey), Is.True);

                    // A stale reconnecting client behind LastReloadSequence receives FullSnapshot of reloaded state.
                    var req2 = new HandshakeRequest("StalePeer", NetRoomInfo.CurrentProtocolVersion, 7, "h1");
                    Assert.That(NetRoomClient.TryConnect("127.0.0.1", host.BoundPort, req2, out NetRoomClient c2, out string err2), Is.True, err2);
                    using (c2)
                    {
                        var s2 = new AuthoritativeDungeonSyncClient(FixedSeed, FixedGenVersion);
                        WireClient(c2, s2);
                        PumpUntil(() => c2.HandshakeCompleted && c2.Handshake.Accepted, host, c1, c2);
                        c2.SendDungeonSyncRequest("volcano", "room_main", 1L, "stale");
                        PumpUntil(() => s2.GetLastKnownSequence("volcano", "room_main") == restored.Sequence, host, c1, c2);
                        Assert.That(s2.GetLastKnownStateHash("volcano", "room_main"), Is.EqualTo(restored.StateHash));
                    }
                }
            }
        }

        [Test]
        public void Contract_preconditions_corrupt_frames_and_hash_mismatch_rollback_are_enforced()
        {
            Assert.Throws<ContractException>(() => new AuthoritativeDungeonSyncHost(FixedSeed, 0));
            Assert.Throws<ContractException>(() => new AuthoritativeDungeonSyncClient(FixedSeed, 0));

            var host = new AuthoritativeDungeonSyncHost(FixedSeed, FixedGenVersion);
            DungeonSyncSnapshot snap = CreateRoomSnapshot();
            host.RegisterRoom(snap, "entry", "arena", "exit", CreateDualRouteEdges());
            Assert.Throws<ContractException>(() => host.RegisterRoom(snap));
            Assert.Throws<ContractException>(() => host.AdvanceClock(-1L, 0L));

            var client = new AuthoritativeDungeonSyncClient(FixedSeed, FixedGenVersion);
            Assert.That(client.ApplyFullSnapshot(null), Is.EqualTo(DungeonSyncApplyStatus.InvalidPayload));
            Assert.That(client.ApplySnapshotBytes(new byte[] { 1, 2, 3 }, out _), Is.EqualTo(DungeonSyncApplyStatus.InvalidPayload));
            Assert.That(client.ApplyDiffBytes(new byte[] { 1, 2, 3 }, out _), Is.EqualTo(DungeonSyncApplyStatus.InvalidPayload));
            Assert.That(client.ApplyFullSnapshot(snap), Is.EqualTo(DungeonSyncApplyStatus.Applied));

            // Wrong seed diff rejected.
            var badSeedDiff = new DungeonSyncDiff(
                DungeonSyncDataRules.CodecVersion, FixedGenVersion, FixedSeed + 1UL,
                snap.DungeonId, snap.RoomId, 0L, 1L, 1L, 100L, snap.StateHash, null, null, null);
            Assert.That(client.ApplyDiff(badSeedDiff), Is.EqualTo(DungeonSyncApplyStatus.VersionMismatchRejected));

            // Hash mismatch rolls back cleanly.
            var badHashDiff = new DungeonSyncDiff(
                DungeonSyncDataRules.CodecVersion, FixedGenVersion, FixedSeed,
                snap.DungeonId, snap.RoomId, 0L, 1L, 1L, 100L, "deadbeefdeadbeef",
                new[] { new DungeonDestructibleState("dprop_0", true, false, false, 1L) }, null, null);
            Assert.That(client.ApplyDiff(badHashDiff), Is.EqualTo(DungeonSyncApplyStatus.HashMismatchRolledBack));
            Assert.That(client.GetLastKnownSequence(snap.DungeonId, snap.RoomId), Is.EqualTo(0L));
            Assert.That(client.GetLastKnownStateHash(snap.DungeonId, snap.RoomId), Is.EqualTo(snap.StateHash));
        }
    }
}
