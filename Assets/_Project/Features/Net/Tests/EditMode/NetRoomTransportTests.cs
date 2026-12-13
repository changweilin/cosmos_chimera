using System.Threading;
using Cosmimera.Core.Contracts;
using NUnit.Framework;

namespace Cosmimera.Net.Tests
{
    public sealed class NetRoomTransportTests
    {
        private static void PumpUntil(System.Func<bool> done, NetRoomHost host, NetRoomClient client, int maxMs = 1500)
        {
            int elapsed = 0;
            while (!done() && elapsed < maxMs)
            {
                host?.Poll();
                client?.Poll();
                Thread.Sleep(10);
                elapsed += 10;
            }
        }

        [Test]
        public void ListenServer_accepts_matching_client_syncs_roster_and_broadcasts_launch()
        {
            using (var host = new NetRoomHost(NetSessionRole.ListenServer, "LanRoom", "Alice", 0,
                RoomGameMode.CoOp, "verdant_planet", 777UL, 4, 12, "hash_abc"))
            {
                Assert.That(host.BoundPort, Is.GreaterThan(0));
                Assert.That(host.Peers.Count, Is.EqualTo(1));

                var req = new HandshakeRequest("Bob", NetRoomInfo.CurrentProtocolVersion, 12, "hash_abc");
                Assert.That(NetRoomClient.TryConnect("127.0.0.1", host.BoundPort, req, out NetRoomClient client, out string err), Is.True, err);
                using (client)
                {
                    PumpUntil(() => client.HandshakeCompleted && client.Peers.Count == 2, host, client);
                    Assert.That(client.HandshakeCompleted, Is.True);
                    Assert.That(client.Handshake.Accepted, Is.True);
                    Assert.That(client.Handshake.AssignedPeerId, Is.EqualTo(2));
                    Assert.That(client.Handshake.PlanetTypeId, Is.EqualTo("verdant_planet"));
                    Assert.That(client.Handshake.PlanetSeed, Is.EqualTo(777UL));
                    Assert.That(client.Peers.Count, Is.EqualTo(2));

                    host.BroadcastLaunch();
                    PumpUntil(() => client.LaunchReceived, host, client);
                    Assert.That(client.LaunchReceived, Is.True);
                }
            }
        }

        [Test]
        public void Host_rejects_mismatched_protocol_generator_and_data_hash()
        {
            using (var host = new NetRoomHost(NetSessionRole.DedicatedServer, "DedRoom", "Ded", 0,
                RoomGameMode.ArenaPvp, "lava_planet", 99UL, 2, 12, "hash_v1"))
            {
                CheckReject(host, new HandshakeRequest("P1", NetRoomInfo.CurrentProtocolVersion + 1, 12, "hash_v1"),
                    HandshakeRejectReason.ProtocolMismatch);
                CheckReject(host, new HandshakeRequest("P2", NetRoomInfo.CurrentProtocolVersion, 13, "hash_v1"),
                    HandshakeRejectReason.GeneratorVersionMismatch);
                CheckReject(host, new HandshakeRequest("P3", NetRoomInfo.CurrentProtocolVersion, 12, "hash_wrong"),
                    HandshakeRejectReason.DataHashMismatch);
            }
        }

        private static void CheckReject(NetRoomHost host, HandshakeRequest req, HandshakeRejectReason expected)
        {
            Assert.That(NetRoomClient.TryConnect("127.0.0.1", host.BoundPort, req, out NetRoomClient client, out string err), Is.True, err);
            using (client)
            {
                PumpUntil(() => client.HandshakeCompleted, host, client);
                Assert.That(client.HandshakeCompleted, Is.True);
                Assert.That(client.Handshake.Accepted, Is.False);
                Assert.That(client.Handshake.RejectReason, Is.EqualTo(expected));
            }
        }

        [Test]
        public void LanDiscovery_discovers_loopback_beacon_and_expires_after_ttl()
        {
            using (var scanner = new LanDiscoveryScanner(0))
            using (var beacon = new LanDiscoveryHost(scanner.BoundPort, loopbackOnly: true))
            {
                var info = new NetRoomInfo("MyLAN", "127.0.0.1", 27777, RoomGameMode.CoOp,
                    "ocean_planet", 4242UL, 1, 4, NetRoomInfo.CurrentProtocolVersion, 12, "h1");
                beacon.Broadcast(info);

                int waited = 0;
                while (scanner.Rooms.Count == 0 && waited < 1000)
                {
                    scanner.Poll(1000);
                    Thread.Sleep(10);
                    waited += 10;
                }

                Assert.That(scanner.Rooms.Count, Is.EqualTo(1));
                Assert.That(scanner.Rooms[0].RoomName, Is.EqualTo("MyLAN"));
                Assert.That(scanner.Rooms[0].PlanetSeed, Is.EqualTo(4242UL));

                // Expire after RoomTtlMs.
                scanner.Poll(1000 + LanDiscoveryScanner.RoomTtlMs + 1);
                Assert.That(scanner.Rooms.Count, Is.EqualTo(0));
            }
        }

        [Test]
        public void HeadlessServerConfig_parses_cli_flags_and_rejects_null()
        {
            Assert.That(HeadlessServerConfig.TryParseArgs(new[] { "-batchmode" }, out _), Is.False);
            bool ok = HeadlessServerConfig.TryParseArgs(new[]
            {
                "-dedicatedServer", "-roomName", "ArenaHost", "-port", "28000",
                "-mode", "pvp", "-planetType", "storm_planet", "-seed", "5555", "-maxPlayers", "3",
            }, out HeadlessServerConfig cfg);

            Assert.That(ok, Is.True);
            Assert.That(cfg.RoomName, Is.EqualTo("ArenaHost"));
            Assert.That(cfg.Port, Is.EqualTo(28000));
            Assert.That(cfg.Mode, Is.EqualTo(RoomGameMode.ArenaPvp));
            Assert.That(cfg.PlanetTypeId, Is.EqualTo("storm_planet"));
            Assert.That(cfg.PlanetSeed, Is.EqualTo(5555UL));
            Assert.That(cfg.MaxPlayers, Is.EqualTo(3));
            Assert.Throws<ContractException>(() => HeadlessServerConfig.TryParseArgs(null, out _));
        }
    }
}
