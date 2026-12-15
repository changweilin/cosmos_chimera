using System;
using System.Collections.Generic;
using System.Net.Sockets;
using System.Threading;
using Cosmimera.Net.Api;
using Cosmimera.Net.Runtime.Model;
using NUnit.Framework;

namespace Cosmimera.Net.Tests
{
    public sealed class NetRoomP6IntegrationTests
    {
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

        [Test]
        public void P6_03_Host_sends_selective_authoritative_world_plan_override_over_tcp()
        {
            var authPlan = new AuthoritativeDiscreteRunPlan(
                777UL, 12, "verdant_planet", "main_chain", 0, 2,
                new[] { 0, 1, 2 },
                new[]
                {
                    new AuthoritativeRegionEntry(0, "forest", string.Empty, 0, 0),
                    new AuthoritativeRegionEntry(1, "plain", "windy", 1, 1),
                    new AuthoritativeRegionEntry(2, "ruins", string.Empty, 2, 2),
                },
                new[]
                {
                    new AuthoritativeSpawnEntry(0, 0, 0, 1, "starter_leaf"),
                    new AuthoritativeSpawnEntry(1, 2, 0, 3, "boss_verdant"),
                });
            var authSettlement = new AuthoritativeSettlementLayout(
                12, 0, 40000, allowPvpInSafeZone: true,
                new[] { new AuthoritativeSettlementPiece("hall_01", 1, 1000, 0, -2000, 90000, 8000, 6000) });
            var worldHost = new AuthoritativeWorldPlanHost(authPlan, authSettlement);

            using (var host = new NetRoomHost(NetSessionRole.ListenServer, "WorldSyncRoom", "Host", 0,
                RoomGameMode.CoOp, "verdant_planet", 777UL, 4, 12, "h1"))
            {
                host.AttachWorldPlanHost(worldHost);
                var req = new HandshakeRequest("Peer2", NetRoomInfo.CurrentProtocolVersion, 12, "h1");
                Assert.That(NetRoomClient.TryConnect("127.0.0.1", host.BoundPort, req, out NetRoomClient client, out string err), Is.True, err);
                using (client)
                {
                    PumpUntil(() => client.HandshakeCompleted && client.Handshake.Accepted, host, client);

                    // Report drifted settlement hash (same plan hash).
                    Assert.That(client.SendWorldHashReport(1UL, 12, authPlan.PlanDiscreteHash, authSettlement.SettlementLayoutHash ^ 0xFFUL), Is.True);
                    PumpUntil(() => client.LastWorldSyncPacket != null, host, client);

                    Assert.That(client.LastWorldSyncPacket.Disposition, Is.EqualTo(WorldSyncDisposition.OverrideSettlementOnly));
                    Assert.That(client.LastWorldSyncPacket.PlanOverride, Is.Null);
                    Assert.That(client.LastWorldSyncPacket.SettlementOverride, Is.Not.Null);
                    Assert.That(client.LastWorldSyncPacket.SettlementOverride.SettlementLayoutHash,
                        Is.EqualTo(authSettlement.SettlementLayoutHash));
                    Assert.That(client.LastWorldSyncPacket.SettlementOverride.Pieces.Count, Is.EqualTo(1));
                }
            }
        }

        [Test]
        public void P6_04_Coop_pose_relay_and_authoritative_boss_battle_over_tcp()
        {
            var battle = new CoopBattleAuthority(
                seed: 9001UL,
                bossMaxHp: 500,
                bossDefense: 10,
                participants: new[]
                {
                    new CoopParticipantSetup(1, 200, 40, 15),
                    new CoopParticipantSetup(2, 200, 45, 15),
                },
                commandCooldownTicks: 1);

            using (var host = new NetRoomHost(NetSessionRole.ListenServer, "CoopRoom", "Host", 0,
                RoomGameMode.CoOp, "verdant_planet", 9001UL, 4, 12, "h1"))
            {
                host.AttachCoopBattle(battle);
                var req = new HandshakeRequest("Ally", NetRoomInfo.CurrentProtocolVersion, 12, "h1");
                Assert.That(NetRoomClient.TryConnect("127.0.0.1", host.BoundPort, req, out NetRoomClient client, out string err), Is.True, err);
                using (client)
                {
                    PumpUntil(() => client.HandshakeCompleted && client.Handshake.Accepted, host, client);
                    Assert.That(client.Handshake.AssignedPeerId, Is.EqualTo(2));

                    // Pose sync client -> host and host -> client.
                    var cPose = new NetPeerPoseSnapshot(2, 1234, 5678, -900, 45000, 1, 180, 200, 250, 10);
                    Assert.That(client.SendPeerPose(cPose), Is.True);
                    host.BroadcastPeerPose(new NetPeerPoseSnapshot(1, 100, 200, 300, 0, 0, 200, 200, 0, 10));
                    PumpUntil(() => host.RemotePoses.ContainsKey(2) && client.RemotePoses.ContainsKey(1), host, client);
                    Assert.That(host.RemotePoses[2].PosXMm, Is.EqualTo(1234));
                    Assert.That(client.RemotePoses[1].PosYMm, Is.EqualTo(200));

                    // Authoritative co-op combat command from peer 2.
                    var cmd = new CoopCombatCommand(1, 2, -1, CoopCommandKind.Skill, clientTick: 1, sequenceNumber: 1, basePower: 80);
                    Assert.That(client.SendCoopCommand(cmd), Is.True);
                    PumpUntil(() => client.LastCoopSnapshot != null, host, client);
                    Assert.That(client.LastCoopSnapshot.BossHp, Is.LessThan(500));
                    Assert.That(client.LastCoopSnapshot.BossHp, Is.EqualTo(battle.BossHp));
                }
            }
        }

        [Test]
        public void P6_05_Four_player_arena_pvp_runs_full_round_over_tcp()
        {
            var match = new ArenaMatch4P(
                new Arena4PConfig(ArenaMode.Teams2v2, seed: 444UL, roundsToWin: 1, countdownDurationMs: 100, roundEndDurationMs: 100),
                new[]
                {
                    new Arena4PParticipantSpec(1, 0, 100, 20),
                    new Arena4PParticipantSpec(2, 1, 100, 20),
                    new Arena4PParticipantSpec(3, 0, 100, 20),
                    new Arena4PParticipantSpec(4, 1, 100, 20),
                });

            using (var host = new NetRoomHost(NetSessionRole.DedicatedServer, "Arena4P", "Ded", 0,
                RoomGameMode.ArenaPvp, "storm_planet", 444UL, 4, 12, "h1"))
            {
                host.AttachArenaMatch(match);
                var clients = new NetRoomClient[4];
                try
                {
                    for (int i = 0; i < 4; i++)
                    {
                        var req = new HandshakeRequest("P" + (i + 1), NetRoomInfo.CurrentProtocolVersion, 12, "h1");
                        Assert.That(NetRoomClient.TryConnect("127.0.0.1", host.BoundPort, req, out clients[i], out string err), Is.True, err);
                    }

                    PumpUntil(() =>
                        clients[0].HandshakeCompleted && clients[1].HandshakeCompleted &&
                        clients[2].HandshakeCompleted && clients[3].HandshakeCompleted, host, clients);

                    for (int i = 0; i < 4; i++)
                    {
                        clients[i].SendArenaReady(true);
                    }

                    PumpUntil(() => match.Phase == ArenaMatch4PPhase.Ready, host, clients);
                    Assert.That(match.Phase, Is.EqualTo(ArenaMatch4PPhase.Ready));

                    clients[0].SendArenaStart();
                    PumpUntil(() => match.Phase == ArenaMatch4PPhase.Countdown, host, clients);

                    // Wait for real wall-clock to pass the 100 ms countdown so host.Poll() timestamps stay monotonic.
                    Thread.Sleep(150);
                    match.Tick(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                    host.BroadcastArenaState();
                    Assert.That(match.Phase, Is.EqualTo(ArenaMatch4PPhase.Active));

                    // Team 0 (peer 1) eliminates Team 1 (peers 2 and 4).
                    NetRoomClient peer1Client = null;
                    for (int i = 0; i < clients.Length; i++)
                    {
                        if (clients[i].Handshake.AssignedPeerId == 1)
                        {
                            peer1Client = clients[i];
                            break;
                        }
                    }

                    Assert.That(peer1Client, Is.Not.Null);
                    peer1Client.SendArenaAttack(2, 200);
                    peer1Client.SendArenaAttack(4, 200);
                    PumpUntil(() => match.Phase == ArenaMatch4PPhase.RoundEnd || match.Phase == ArenaMatch4PPhase.Finished, host, clients);

                    Thread.Sleep(150);
                    match.Tick(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                    host.BroadcastArenaState();
                    PumpUntil(() => peer1Client.LastArenaState != null && peer1Client.LastArenaState.Phase == ArenaMatch4PPhase.Finished, host, clients);

                    Assert.That(match.Phase, Is.EqualTo(ArenaMatch4PPhase.Finished));
                    Assert.That(peer1Client.LastArenaState.WinningTeam, Is.EqualTo(0));
                }
                finally
                {
                    for (int i = 0; i < clients.Length; i++) clients[i]?.Dispose();
                }
            }
        }

        [Test]
        public void P6_07_Join_in_progress_full_snapshot_and_delta_converge_client_hash()
        {
            var store = new ReconnectSnapshotHostStore(planetSeed: 2026UL);
            Assert.That(store.TryRecordDestroyedObject("crate_01", 10, out _), Is.True);
            Assert.That(store.TryRecordHarvestedCrop("crop_wheat_03", 11, out _), Is.True);
            Assert.That(store.TryRecordHarvestedOreVein("ore_iron_07", 12, out _), Is.True);
            store.SetRegionWeatherOverride(new RegionWeatherOverrideState("region_0", "storm", 300, 600, 1), 13);
            store.UpsertPeerState(new ReconnectPeerAuthoritativeState(1, 20, 1250, 1800, 2500), 14);

            using (var host = new NetRoomHost(NetSessionRole.ListenServer, "JipRoom", "Host", 0,
                RoomGameMode.CoOp, "verdant_planet", 2026UL, 4, 12, "h1"))
            {
                host.AttachReconnectStore(store);
                var req = new HandshakeRequest("LateJoiner", NetRoomInfo.CurrentProtocolVersion, 12, "h1");
                Assert.That(NetRoomClient.TryConnect("127.0.0.1", host.BoundPort, req, out NetRoomClient client, out string err), Is.True, err);
                using (client)
                {
                    PumpUntil(() => client.HandshakeCompleted && client.Handshake.Accepted, host, client);

                    // Late joiner requests full snapshot (lastKnownSequence = -1).
                    Assert.That(client.SendReconnectSyncRequest(-1L, string.Empty), Is.True);
                    PumpUntil(() => client.LastReconnectPackage != null, host, client);

                    var replicator = new ReconnectSnapshotClientReplicator(2026UL);
                    Assert.That(replicator.ApplySyncPackage(client.LastReconnectPackage), Is.EqualTo(ReconnectApplyStatus.Applied));
                    Assert.That(replicator.CurrentStateHash, Is.EqualTo(store.CurrentStateHash));
                    Assert.That(replicator.IsObjectDestroyed("crate_01"), Is.True);
                    Assert.That(replicator.IsCropHarvested("crop_wheat_03"), Is.True);
                    Assert.That(replicator.IsOreVeinHarvested("ore_iron_07"), Is.True);

                    // Host mutates and broadcasts live delta.
                    Assert.That(store.TryRecordDestroyedObject("barrel_09", 15, out ReconnectSnapshotDelta delta), Is.True);
                    host.BroadcastReconnectDelta(delta);
                    PumpUntil(() => client.LastReconnectDelta != null, host, client);

                    Assert.That(replicator.ApplyDelta(client.LastReconnectDelta), Is.EqualTo(ReconnectApplyStatus.Applied));
                    Assert.That(replicator.CurrentStateHash, Is.EqualTo(store.CurrentStateHash));
                    Assert.That(replicator.IsObjectDestroyed("barrel_09"), Is.True);
                }
            }
        }

        [Test]
        public void P6_08_Host_enforces_password_ban_whitelist_and_survives_malformed_fuzz_frames()
        {
            string pwdHash = DedicatedServerConfigParser.ComputeSaltedSha256Hash("secret_pass", "0123456789abcdef");

            using (var host = new NetRoomHost(NetSessionRole.DedicatedServer, "OpsServer", "Ded", 0,
                RoomGameMode.CoOp, "verdant_planet", 101UL, 4, 12, "h1"))
            {
                host.ConfigureSecurityLimits(maxFrameBytes: 512, maxPacketsPerSecond: 20, maxBytesPerSecond: 4096);
                host.ConfigureAccessControl(
                    pwdHash,
                    isBannedCheck: name => string.Equals(name, "Griefer", StringComparison.OrdinalIgnoreCase),
                    isWhitelistedCheck: name => !string.Equals(name, "Stranger", StringComparison.OrdinalIgnoreCase));

                // Wrong password -> InvalidPassword.
                var badPwd = new HandshakeRequest("Alice", NetRoomInfo.CurrentProtocolVersion, 12, "h1", "wrong");
                Assert.That(NetRoomClient.TryConnect("127.0.0.1", host.BoundPort, badPwd, out NetRoomClient c1, out _), Is.True);
                using (c1)
                {
                    PumpUntil(() => c1.HandshakeCompleted, host, c1);
                    Assert.That(c1.Handshake.RejectReason, Is.EqualTo(HandshakeRejectReason.InvalidPassword));
                }

                // Banned user -> Banned.
                var banned = new HandshakeRequest("Griefer", NetRoomInfo.CurrentProtocolVersion, 12, "h1", "secret_pass");
                Assert.That(NetRoomClient.TryConnect("127.0.0.1", host.BoundPort, banned, out NetRoomClient c2, out _), Is.True);
                using (c2)
                {
                    PumpUntil(() => c2.HandshakeCompleted, host, c2);
                    Assert.That(c2.Handshake.RejectReason, Is.EqualTo(HandshakeRejectReason.Banned));
                }

                // Not whitelisted -> NotWhitelisted.
                var notWl = new HandshakeRequest("Stranger", NetRoomInfo.CurrentProtocolVersion, 12, "h1", "secret_pass");
                Assert.That(NetRoomClient.TryConnect("127.0.0.1", host.BoundPort, notWl, out NetRoomClient c3, out _), Is.True);
                using (c3)
                {
                    PumpUntil(() => c3.HandshakeCompleted, host, c3);
                    Assert.That(c3.Handshake.RejectReason, Is.EqualTo(HandshakeRejectReason.NotWhitelisted));
                }

                // Raw malformed/oversized frame fuzzing must drop attacker without crashing host.
                using (var rawAttacker = new TcpClient("127.0.0.1", host.BoundPort))
                {
                    NetworkStream ns = rawAttacker.GetStream();
                    // Declare 10 MiB frame (> maxFrameBytes 512).
                    byte[] bogusHeader = { 0x00, 0x00, 0xA0, 0x00, 0xFF, 0xFE };
                    ns.Write(bogusHeader, 0, bogusHeader.Length);
                    ns.Flush();
                    PumpUntil(() => host.SecurityDroppedCount >= 1, host);
                    Assert.That(host.SecurityDroppedCount, Is.GreaterThanOrEqualTo(1));
                }

                // Legitimate client still connects cleanly after fuzz attack, and can be kicked by admin.
                var okReq = new HandshakeRequest("Alice", NetRoomInfo.CurrentProtocolVersion, 12, "h1", "secret_pass");
                Assert.That(NetRoomClient.TryConnect("127.0.0.1", host.BoundPort, okReq, out NetRoomClient cOk, out string err), Is.True, err);
                using (cOk)
                {
                    PumpUntil(() => cOk.HandshakeCompleted && cOk.Handshake.Accepted, host, cOk);
                    Assert.That(cOk.Handshake.Accepted, Is.True);
                    Assert.That(host.Peers.Count, Is.EqualTo(1));
                    Assert.That(host.KickPeer(cOk.Handshake.AssignedPeerId), Is.True);
                    Assert.That(host.Peers.Count, Is.EqualTo(0));
                }
            }
        }
    }
}
