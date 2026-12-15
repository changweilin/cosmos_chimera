using System.Text;
using Cosmimera.Core.Contracts;
using Cosmimera.Net.Runtime.Model;
using NUnit.Framework;

namespace Cosmimera.Net.Tests
{
    /// <summary>EditMode NUnit tests for P6-NET authoritative reconnect snapshots and malformed packet fuzz protection.</summary>
    /// <remarks>Pre: none. Post: verifies JIP/delta reconnect, schema config bounds, rate limits, and 2500-iteration fuzz guard. Side effects: none.</remarks>
    [TestFixture]
    public sealed class AuthoritativeReconnectAndFuzzTests
    {
        /// <summary>Verifies fresh join-in-progress receives Full snapshot and subsequent reconnect receives Delta.</summary>
        /// <remarks>Pre: none. Post: Full applied at tick 10; Delta applied at tick 15 updating only modified peer. Side effects: none.</remarks>
        [Test]
        public void ReconnectEngine_FullJoinThenIncrementalDeltaApply()
        {
            var host = new AuthoritativeReconnectHost(
                worldEpoch: 1UL,
                planDiscreteHash: 0xAABBCCDD11223344UL,
                settlementLayoutHash: 0x5566778899001122UL,
                maxPlayers: 4,
                deltaWindowTicks: 60UL);
            var client = new AuthoritativeReconnectClient();

            host.AdvanceTick(9UL); // tick 10
            host.UpdateSharedRunState(bossHp: 800, bossMaxHp: 1000, completedQuestCount: 2, seasonIndex: 1, weatherId: "rain");
            host.UpsertPeerState(new AuthoritativePeerState(1, 100, 120, 250, 500, 0, false, 10UL));
            host.UpsertPeerState(new AuthoritativePeerState(2, 90, 100, 0, 0, 1, true, 10UL));

            // Fresh JIP (epoch 0, tick 0) -> Full snapshot.
            AuthoritativeReconnectPackage fullPkg = host.BuildSyncPackage(0UL, 0UL);
            Assert.AreEqual(ReconnectSnapshotMode.Full, fullPkg.Mode);
            Assert.AreEqual(2, fullPkg.Peers.Count);
            Assert.AreEqual(ReconnectSnapshotApplyStatus.AppliedFull, client.ApplyPackage(fullPkg));
            Assert.AreEqual(10UL, client.AppliedServerTick);

            // Duplicate delivery is ignored idempotently.
            Assert.AreEqual(ReconnectSnapshotApplyStatus.IgnoredDuplicateTick, client.ApplyPackage(fullPkg));

            // Advance to tick 15 and modify only peer 1.
            host.AdvanceTick(5UL);
            host.UpdateSharedRunState(bossHp: 650, bossMaxHp: 1000, completedQuestCount: 2, seasonIndex: 1, weatherId: "rain");
            host.UpsertPeerState(new AuthoritativePeerState(1, 85, 120, 750, 100, 0, false, 15UL));

            AuthoritativeReconnectPackage deltaPkg = host.BuildSyncPackage(client.AppliedWorldEpoch, client.AppliedServerTick);
            Assert.AreEqual(ReconnectSnapshotMode.Delta, deltaPkg.Mode);
            Assert.AreEqual(1, deltaPkg.Peers.Count);
            Assert.AreEqual(ReconnectSnapshotApplyStatus.AppliedDelta, client.ApplyPackage(deltaPkg));
            Assert.AreEqual(15UL, client.AppliedServerTick);
            Assert.AreEqual(650, client.ActiveBossHp);
            Assert.IsTrue(client.TryGetPeerState(1, out AuthoritativePeerState p1));
            Assert.AreEqual(85, p1.Hp);
            Assert.AreEqual(750, p1.RollCooldownPermille);
        }

        /// <summary>Verifies automatic fallback to Full snapshot when tick gap exceeds DeltaWindowTicks or epoch rotates.</summary>
        /// <remarks>Pre: none. Post: host emits Full snapshot and client applies cleanly. Side effects: none.</remarks>
        [Test]
        public void ReconnectEngine_FallsBackToFullOnWindowOverflowAndEpochChange()
        {
            var host = new AuthoritativeReconnectHost(1UL, 111UL, 222UL, maxPlayers: 4, deltaWindowTicks: 20UL);
            var client = new AuthoritativeReconnectClient();

            host.UpsertPeerState(new AuthoritativePeerState(1, 100, 100, 0, 0, 0, true, 1UL));
            Assert.AreEqual(ReconnectSnapshotApplyStatus.AppliedFull, client.ApplyPackage(host.BuildSyncPackage(0UL, 0UL)));

            // Exceed delta window (20 ticks).
            host.AdvanceTick(25UL);
            AuthoritativeReconnectPackage overflowPkg = host.BuildSyncPackage(1UL, 1UL);
            Assert.AreEqual(ReconnectSnapshotMode.Full, overflowPkg.Mode);
            Assert.AreEqual(ReconnectSnapshotApplyStatus.AppliedFull, client.ApplyPackage(overflowPkg));

            // Rotate world epoch -> must emit Full snapshot for epoch 2.
            host.UpdateWorldAnchor(2UL, 333UL, 444UL);
            AuthoritativeReconnectPackage rotatedPkg = host.BuildSyncPackage(1UL, client.AppliedServerTick);
            Assert.AreEqual(ReconnectSnapshotMode.Full, rotatedPkg.Mode);
            Assert.AreEqual(ReconnectSnapshotApplyStatus.AppliedFull, client.ApplyPackage(rotatedPkg));
            Assert.AreEqual(2UL, client.AppliedWorldEpoch);
            Assert.AreEqual(333UL, client.PlanDiscreteHash);
        }

        /// <summary>Verifies corrupt snapshot digest is rejected fail-closed without mutating client state.</summary>
        /// <remarks>Pre: none. Post: RejectedCorruptDigest returned and AppliedServerTick remains 0. Side effects: none.</remarks>
        [Test]
        public void ReconnectEngine_RejectsCorruptDigestFailClosed()
        {
            var client = new AuthoritativeReconnectClient();
            var tampered = new AuthoritativeReconnectPackage(
                ReconnectSnapshotMode.Full,
                1UL,
                111UL,
                222UL,
                0UL,
                5UL,
                0,
                0,
                0,
                0,
                "clear",
                new[] { new AuthoritativePeerState(1, 50, 100, 0, 0, 0, true, 5UL) },
                overrideDigest: 0xDEADBEEFCAFEBABEUL);

            Assert.AreEqual(ReconnectSnapshotApplyStatus.RejectedCorruptDigest, client.ApplyPackage(tampered));
            Assert.AreEqual(0UL, client.AppliedServerTick);
            Assert.AreEqual(0, client.PeerCount);
        }

        /// <summary>Verifies NetFuzzShieldConfig enforces dedicated-server-config.schema.json cross-field invariants.</summary>
        /// <remarks>Pre: none. Post: port collision, max_bytes_per_second &lt; max_packet_bytes, and maxPlayers &gt; 4 throw ContractException. Side effects: none.</remarks>
        [Test]
        public void FuzzShieldConfig_EnforcesDedicatedServerSchemaInvariants()
        {
            // discovery_port == port must be rejected.
            Assert.Throws<ContractException>(() => new NetFuzzShieldConfig(port: 7777, discoveryPort: 7777));

            // max_bytes_per_second < max_packet_bytes must be rejected.
            Assert.Throws<ContractException>(() => new NetFuzzShieldConfig(maxPacketBytes: 4096, maxBytesPerSecond: 2048));

            // max_players > 4 must be rejected (multiplayer.md).
            Assert.Throws<ContractException>(() => new NetFuzzShieldConfig(maxPlayers: 5));

            // Valid schema defaults construct cleanly.
            var valid = new NetFuzzShieldConfig(port: 7777, discoveryPort: 7778, maxPlayers: 4, maxPacketBytes: 4096, maxPacketsPerSecond: 60, maxBytesPerSecond: 65536);
            Assert.AreEqual(7777, valid.Port);
            Assert.AreEqual(7778, valid.DiscoveryPort);
        }

        /// <summary>Verifies valid frames pass, control chars in AdminCommand fail, and strike threshold triggers temporary ban.</summary>
        /// <remarks>Pre: none. Post: peer banned after 3 strikes and unbanned after BanDurationMs elapses. Side effects: none.</remarks>
        [Test]
        public void FuzzShield_RateLimitsControlCharsAndEscalatesToTemporaryBan()
        {
            var cfg = new NetFuzzShieldConfig(
                maxPacketBytes: 512,
                maxPacketsPerSecond: 10,
                maxBytesPerSecond: 2048,
                strikeKickThreshold: 3,
                banDurationMs: 5000L);
            var shield = new NetPacketFuzzShield(cfg);

            byte[] validFrame = shield.BuildValidFrame(NetWireOpcode.KeepAlive, 1U, new byte[] { 1, 2, 3, 4 });
            FuzzInspectOutcome ok = shield.Inspect(10, validFrame, 1000L);
            Assert.IsTrue(ok.Accepted);
            Assert.AreEqual(NetWireOpcode.KeepAlive, ok.Opcode);

            // AdminCommand with forbidden ASCII control character (\n = 0x0A).
            byte[] badAdmin = shield.BuildValidFrame(NetWireOpcode.AdminCommand, 2U, Encoding.UTF8.GetBytes("kick\npeer2"));
            FuzzInspectOutcome s1 = shield.Inspect(10, badAdmin, 1010L);
            Assert.AreEqual(FuzzRejectReason.ForbiddenControlCharacter, s1.Reason);
            Assert.AreEqual(1, s1.StrikeCount);

            // Strike 2: bad magic.
            FuzzInspectOutcome s2 = shield.Inspect(10, new byte[32], 1020L);
            Assert.AreEqual(FuzzRejectReason.InvalidMagic, s2.Reason);
            Assert.AreEqual(2, s2.StrikeCount);

            // Strike 3: triggers ban.
            FuzzInspectOutcome s3 = shield.Inspect(10, new byte[32], 1030L);
            Assert.AreEqual(3, s3.StrikeCount);
            Assert.IsTrue(s3.PeerBannedNow);

            // Subsequent valid frame while banned is immediately rejected with PeerBanned.
            FuzzInspectOutcome whileBanned = shield.Inspect(10, validFrame, 2000L);
            Assert.AreEqual(FuzzRejectReason.PeerBanned, whileBanned.Reason);

            // After ban expires (1030 + 5000 = 6030), valid frame is accepted again.
            FuzzInspectOutcome afterBan = shield.Inspect(10, validFrame, 6100L);
            Assert.IsTrue(afterBan.Accepted);
        }

        /// <summary>Deterministic 2500-iteration PCG32 fuzz harness verifying zero unhandled exceptions on arbitrary malformed packets.</summary>
        /// <remarks>Pre: none. Post: all 2500 mutated/random/oversized/truncated frames rejected cleanly without throwing. Side effects: none.</remarks>
        [Test]
        public void FuzzShield_Deterministic2500IterationMalformedPacketFuzz_NeverThrows()
        {
            var cfg = new NetFuzzShieldConfig(
                maxPacketBytes: 1024,
                maxPacketsPerSecond: 5000,
                maxBytesPerSecond: 4194304,
                strikeKickThreshold: 100000,
                banDurationMs: 1000L);
            var shield = new NetPacketFuzzShield(cfg);

            ulong state = 0x853C49E6748FEA9BUL;
            const ulong inc = 0xDA3E39CB94B95BDBUL;
            int rejectedCount = 0;

            for (int iter = 0; iter < 2500; iter++)
            {
                uint rLen = NextPcg32(ref state, inc);
                int len = (int)(rLen % 1200U); // spans 0..1199 including <24 and >1024
                byte[] buf = len == 0 ? null : new byte[len];
                if (buf != null)
                {
                    for (int b = 0; b < len; b++)
                    {
                        buf[b] = (byte)(NextPcg32(ref state, inc) & 0xFFU);
                    }

                    // Occasionally inject valid magic/version to exercise deeper header & checksum branches.
                    if ((iter & 3) == 0 && len >= 8)
                    {
                        buf[0] = 0x54; buf[1] = 0x4E; buf[2] = 0x43; buf[3] = 0x43;
                        buf[4] = 0x01; buf[5] = 0x00;
                    }
                }

                FuzzInspectOutcome outcome = shield.Inspect(99, buf, 1000L + iter * 2L);
                Assert.IsFalse(outcome.Accepted, "random malformed buffer unexpectedly accepted at iter " + iter);
                Assert.AreNotEqual(FuzzRejectReason.None, outcome.Reason);
                rejectedCount++;
            }

            Assert.AreEqual(2500, rejectedCount);
        }

        private static uint NextPcg32(ref ulong state, ulong inc)
        {
            unchecked
            {
                ulong oldState = state;
                state = oldState * 6364136223846793005UL + (inc | 1UL);
                uint xorShifted = (uint)(((oldState >> 18) ^ oldState) >> 27);
                int rot = (int)(oldState >> 59);
                return (xorShifted >> rot) | (xorShifted << ((-rot) & 31));
            }
        }
    }
}
