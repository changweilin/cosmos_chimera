using System;
using Cosmimera.Core.Random;
using Cosmimera.Net.Api;
using Cosmimera.Net.Runtime.Model;
using NUnit.Framework;

namespace Cosmimera.Net.Tests
{
    /// <summary>
    /// EditMode NUnit tests for P6-08 Dedicated Server config validation, admin command RBAC state machine,
    /// packet boundary/rate/bandwidth guards, and fixed-seed Pcg32 malformed packet fuzzing.
    /// </summary>
    /// <remarks>
    /// Pre: none.
    /// Post: verifies fail-closed behavior and deterministic fuzz outcomes in pure .NET / EditMode.
    /// Side effects: none.
    /// </remarks>
    [TestFixture]
    public sealed class DedicatedServerOpsTests
    {
        private const string SampleSaltHex = "0123456789abcdef0123456789abcdef";

        private static string BuildValidConfigText(string extraLines = "")
        {
            string hash = DedicatedServerConfigParser.ComputeSaltedSha256Hash("S3cure!Pass", SampleSaltHex);
            return
                "# Dedicated server ops config\n" +
                "room_name = Chimera Ops Room\n" +
                "port = 27777\n" +
                "discovery_port = 27778\n" +
                "mode = coop\n" +
                "planet_type = verdant_planet\n" +
                "max_players = 4\n" +
                "tick_rate = 30\n" +
                "password_hash = " + hash + "\n" +
                "seed = 9876543210\n" +
                "seed_rotation = interval_minutes\n" +
                "seed_rotation_interval_minutes = 60\n" +
                "whitelist_enabled = true\n" +
                "max_packet_bytes = 2048\n" +
                "max_packets_per_second = 40\n" +
                "max_bytes_per_second = 32768\n" +
                extraLines;
        }

        [Test]
        public void ConfigParser_ValidConfig_ParsesAllFieldsAndVerifiesPasswordHash()
        {
            DedicatedServerConfigValidationResult res = DedicatedServerConfigParser.ParseAndValidate(BuildValidConfigText());

            Assert.That(res.IsValid, Is.True, res.Reason);
            Assert.That(res.ErrorCode, Is.EqualTo(DedicatedServerConfigErrorCode.None));
            Assert.That(res.Config, Is.Not.Null);
            Assert.That(res.Config.RoomName, Is.EqualTo("Chimera Ops Room"));
            Assert.That(res.Config.Port, Is.EqualTo(27777));
            Assert.That(res.Config.DiscoveryPort, Is.EqualTo(27778));
            Assert.That(res.Config.Mode, Is.EqualTo(RoomGameMode.CoOp));
            Assert.That(res.Config.PlanetTypeId, Is.EqualTo("verdant_planet"));
            Assert.That(res.Config.MaxPlayers, Is.EqualTo(4));
            Assert.That(res.Config.TickRateHz, Is.EqualTo(30));
            Assert.That(res.Config.RequiresPassword, Is.True);
            Assert.That(res.Config.WhitelistEnabled, Is.True);
            Assert.That(res.Config.SeedRotation.Policy, Is.EqualTo(SeedRotationPolicy.IntervalMinutes));
            Assert.That(res.Config.SeedRotation.IntervalMinutes, Is.EqualTo(60));
            Assert.That(res.Config.SeedRotation.InitialSeed, Is.EqualTo(9876543210UL));
            Assert.That(DedicatedServerConfigParser.VerifySaltedSha256Password(res.Config.PasswordHash, "S3cure!Pass"), Is.True);
            Assert.That(DedicatedServerConfigParser.VerifySaltedSha256Password(res.Config.PasswordHash, "WrongPass"), Is.False);
        }

        [Test]
        public void ConfigParser_RejectsPlaintextPasswordsAndWeakHashesFailClosed()
        {
            string withPlaintextKey = "port = 27777\nseed = 42\npassword = hunter2\n";
            DedicatedServerConfigValidationResult r1 = DedicatedServerConfigParser.ParseAndValidate(withPlaintextKey);
            Assert.That(r1.IsValid, Is.False);
            Assert.That(r1.ErrorCode, Is.EqualTo(DedicatedServerConfigErrorCode.PlaintextPasswordForbidden));

            string withPlaintextValue = "port = 27777\nseed = 42\npassword_hash = hunter2\n";
            DedicatedServerConfigValidationResult r2 = DedicatedServerConfigParser.ParseAndValidate(withPlaintextValue);
            Assert.That(r2.IsValid, Is.False);
            Assert.That(r2.ErrorCode, Is.EqualTo(DedicatedServerConfigErrorCode.PlaintextPasswordForbidden));

            string withPlainScheme = "port = 27777\nseed = 42\npassword_hash = plain:hunter2\n";
            DedicatedServerConfigValidationResult r3 = DedicatedServerConfigParser.ParseAndValidate(withPlainScheme);
            Assert.That(r3.IsValid, Is.False);
            Assert.That(r3.ErrorCode, Is.EqualTo(DedicatedServerConfigErrorCode.PlaintextPasswordForbidden));

            string withWeakPbkdf2 = "port = 27777\nseed = 42\npassword_hash = pbkdf2-sha256:500:" + SampleSaltHex + ":" + new string('a', 64) + "\n";
            DedicatedServerConfigValidationResult r4 = DedicatedServerConfigParser.ParseAndValidate(withWeakPbkdf2);
            Assert.That(r4.IsValid, Is.False);
            Assert.That(r4.ErrorCode, Is.EqualTo(DedicatedServerConfigErrorCode.InvalidPasswordHash));

            string withStrongPbkdf2 = "port = 27777\nseed = 42\npassword_hash = pbkdf2-sha256:100000:" + SampleSaltHex + ":" + new string('a', 64) + "\n";
            DedicatedServerConfigValidationResult r5 = DedicatedServerConfigParser.ParseAndValidate(withStrongPbkdf2);
            Assert.That(r5.IsValid, Is.True, r5.Reason);
        }

        [Test]
        public void ConfigParser_EnforcesPortMaxPlayersTickRateAndSeedRotationBounds()
        {
            Assert.That(DedicatedServerConfigParser.ParseAndValidate(null).ErrorCode,
                Is.EqualTo(DedicatedServerConfigErrorCode.NullOrEmptyInput));
            Assert.That(DedicatedServerConfigParser.ParseAndValidate("port = 80\nseed = 1\n").ErrorCode,
                Is.EqualTo(DedicatedServerConfigErrorCode.InvalidPort));
            Assert.That(DedicatedServerConfigParser.ParseAndValidate("port = 70000\nseed = 1\n").ErrorCode,
                Is.EqualTo(DedicatedServerConfigErrorCode.InvalidPort));
            Assert.That(DedicatedServerConfigParser.ParseAndValidate("port = 27777\ndiscovery_port = 27777\nseed = 1\n").ErrorCode,
                Is.EqualTo(DedicatedServerConfigErrorCode.PortCollision));
            Assert.That(DedicatedServerConfigParser.ParseAndValidate("port = 27777\nseed = 1\nmax_players = 0\n").ErrorCode,
                Is.EqualTo(DedicatedServerConfigErrorCode.InvalidMaxPlayers));
            Assert.That(DedicatedServerConfigParser.ParseAndValidate("port = 27777\nseed = 1\nmax_players = 5\n").ErrorCode,
                Is.EqualTo(DedicatedServerConfigErrorCode.InvalidMaxPlayers));
            Assert.That(DedicatedServerConfigParser.ParseAndValidate("port = 27777\nseed = 1\ntick_rate = 9\n").ErrorCode,
                Is.EqualTo(DedicatedServerConfigErrorCode.InvalidTickRate));
            Assert.That(DedicatedServerConfigParser.ParseAndValidate("port = 27777\nseed = 1\ntick_rate = 121\n").ErrorCode,
                Is.EqualTo(DedicatedServerConfigErrorCode.InvalidTickRate));
            Assert.That(DedicatedServerConfigParser.ParseAndValidate("port = 27777\nseed = 0\n").ErrorCode,
                Is.EqualTo(DedicatedServerConfigErrorCode.InvalidSeed));
            Assert.That(DedicatedServerConfigParser.ParseAndValidate("port = 27777\nseed = 1\nseed_rotation = interval_minutes\nseed_rotation_interval_minutes = 2\n").ErrorCode,
                Is.EqualTo(DedicatedServerConfigErrorCode.InvalidSeedRotationInterval));
            Assert.That(DedicatedServerConfigParser.ParseAndValidate("port = 27777\nseed = 1\nseed_rotation = fixed\nseed_rotation_interval_minutes = 30\n").ErrorCode,
                Is.EqualTo(DedicatedServerConfigErrorCode.InvalidSeedRotationInterval));
            Assert.That(DedicatedServerConfigParser.ParseAndValidate("port = 27777\nseed = 1\nunknown_flag = 1\n").ErrorCode,
                Is.EqualTo(DedicatedServerConfigErrorCode.UnknownKey));
            Assert.That(DedicatedServerConfigParser.ParseAndValidate("port = 27777\nport = 27778\nseed = 1\n").ErrorCode,
                Is.EqualTo(DedicatedServerConfigErrorCode.DuplicateKey));
            Assert.That(DedicatedServerConfigParser.ParseAndValidate("not_a_key_value_line\n").ErrorCode,
                Is.EqualTo(DedicatedServerConfigErrorCode.MalformedLine));
        }

        [Test]
        public void SeedRotationRule_ComputeNextSeed_IsDeterministicAndNonZero()
        {
            var rule = new DedicatedServerSeedRotationRule(SeedRotationPolicy.PerRun, 0, 123456789UL);
            ulong s1a = rule.ComputeNextSeed(123456789UL, 0U);
            ulong s1b = rule.ComputeNextSeed(123456789UL, 0U);
            ulong s2 = rule.ComputeNextSeed(s1a, 1U);

            Assert.That(s1a, Is.Not.EqualTo(0UL));
            Assert.That(s1a, Is.EqualTo(s1b));
            Assert.That(s2, Is.Not.EqualTo(0UL));
            Assert.That(s2, Is.Not.EqualTo(s1a));
        }

        [Test]
        public void AdminMachine_EnforcesRoleHierarchyAndStateTransitions()
        {
            DedicatedServerConfig cfg = DedicatedServerConfigParser.ParseAndValidate("port = 27777\nseed = 777\nmax_players = 4\n").Config;
            var machine = new ServerAdminCommandMachine(cfg);

            Assert.That(machine.TryRegisterPeer(1, "acct_super", "Root", ServerAdminRole.SuperAdmin, out _), Is.True);
            Assert.That(machine.TryRegisterPeer(2, "acct_mod", "Mod", ServerAdminRole.Moderator, out _), Is.True);
            Assert.That(machine.TryRegisterPeer(3, "acct_alice", "Alice", ServerAdminRole.None, out _), Is.True);
            Assert.That(machine.TryRegisterPeer(4, "acct_bob", "Bob", ServerAdminRole.None, out _), Is.True);

            // Regular player denied status
            ServerAdminCommandResult deniedStatus = machine.Execute("acct_alice", ServerAdminRole.None, "status");
            Assert.That(deniedStatus.Status, Is.EqualTo(ServerAdminCommandStatus.PermissionDenied));

            // Moderator can run status and kick non-staff, but cannot ban or change seed
            Assert.That(machine.Execute("acct_mod", ServerAdminRole.Moderator, "/status").Succeeded, Is.True);
            Assert.That(machine.Execute("acct_mod", ServerAdminRole.Moderator, "ban acct_bob griefing").Status,
                Is.EqualTo(ServerAdminCommandStatus.PermissionDenied));
            Assert.That(machine.Execute("acct_mod", ServerAdminRole.Moderator, "seed 9999").Status,
                Is.EqualTo(ServerAdminCommandStatus.PermissionDenied));

            // Moderator cannot kick SuperAdmin or self
            Assert.That(machine.Execute("acct_mod", ServerAdminRole.Moderator, "kick 1").Status,
                Is.EqualTo(ServerAdminCommandStatus.TargetProtected));
            Assert.That(machine.Execute("acct_mod", ServerAdminRole.Moderator, "kick 2").Status,
                Is.EqualTo(ServerAdminCommandStatus.TargetProtected));

            // Moderator kicks Alice
            ServerAdminCommandResult kickRes = machine.Execute("acct_mod", ServerAdminRole.Moderator, "kick 3 afk");
            Assert.That(kickRes.Succeeded, Is.True);
            Assert.That(kickRes.AffectedPeerId, Is.EqualTo(3));
            Assert.That(machine.IsPeerConnected(3), Is.False);

            // Admin bans Bob (disconnects peer 4 and blocks re-admission), then unbans
            ServerAdminCommandResult banRes = machine.Execute("acct_admin", ServerAdminRole.Admin, "ban acct_bob exploit");
            Assert.That(banRes.Succeeded, Is.True);
            Assert.That(banRes.AffectedPeerId, Is.EqualTo(4));
            Assert.That(machine.IsPeerConnected(4), Is.False);
            Assert.That(machine.IsAccountBanned("acct_bob"), Is.True);
            Assert.That(machine.CanAdmitAccount("acct_bob", out _), Is.False);

            ServerAdminCommandResult unbanRes = machine.Execute("acct_admin", ServerAdminRole.Admin, "unban acct_bob");
            Assert.That(unbanRes.Succeeded, Is.True);
            Assert.That(machine.CanAdmitAccount("acct_bob", out _), Is.True);

            // Whitelist gating
            Assert.That(machine.Execute("acct_admin", ServerAdminRole.Admin, "whitelist on").Succeeded, Is.True);
            Assert.That(machine.CanAdmitAccount("acct_bob", out _), Is.False);
            Assert.That(machine.Execute("acct_admin", ServerAdminRole.Admin, "whitelist add acct_bob").Succeeded, Is.True);
            Assert.That(machine.CanAdmitAccount("acct_bob", out _), Is.True);
            Assert.That(machine.Execute("acct_mod", ServerAdminRole.Moderator, "whitelist list").Succeeded, Is.True);
            Assert.That(machine.Execute("acct_admin", ServerAdminRole.Admin, "whitelist remove acct_bob").Succeeded, Is.True);
            Assert.That(machine.CanAdmitAccount("acct_bob", out _), Is.False);

            // SuperAdmin seed switch & deterministic rotate
            ServerAdminCommandResult setSeed = machine.Execute("acct_super", ServerAdminRole.SuperAdmin, "seed 424242");
            Assert.That(setSeed.Succeeded, Is.True);
            Assert.That(machine.ActiveSeed, Is.EqualTo(424242UL));

            ServerAdminCommandResult rotSeed = machine.Execute("acct_super", ServerAdminRole.SuperAdmin, "seed rotate");
            Assert.That(rotSeed.Succeeded, Is.True);
            Assert.That(machine.ActiveSeed, Is.Not.EqualTo(424242UL));
            Assert.That(machine.GetStatusSnapshot().SeedRotationCount, Is.EqualTo(1U));
            Assert.That(machine.AuditLog.Count, Is.GreaterThanOrEqualTo(14));
        }

        [Test]
        public void AdminMachine_MalformedCommandsAndInvalidTargets_FailClosedWithoutThrowing()
        {
            var machine = new ServerAdminCommandMachine(null);

            string[] badInputs =
            {
                null,
                string.Empty,
                "   ",
                "/",
                "kick",
                "kick -5",
                "kick 0",
                "kick 99999",
                "kick abc",
                "ban bad$id",
                "unban nonexistent_user",
                "seed 0",
                "seed -1",
                "seed not_a_number",
                "whitelist invalid_sub",
                "whitelist add bad id",
                "unknown_cmd arg1",
                "status\0injected",
                new string('x', 300),
            };

            for (int i = 0; i < badInputs.Length; i++)
            {
                string raw = badInputs[i];
                ServerAdminCommandResult res = default;
                Assert.DoesNotThrow(() => res = machine.Execute("acct_super", ServerAdminRole.SuperAdmin, raw));
                Assert.That(res.Succeeded, Is.False, "Expected failure for input: " + (raw ?? "<null>"));
            }
        }

        [Test]
        public void PacketFuzzGuard_ValidPacketsAndBoundaryRejections_EnforceAllChecks()
        {
            var cfg = new PacketFuzzGuardConfig(
                expectedProtocolVersion: 1,
                maxPacketBytes: 512,
                maxPacketsPerSecond: 100,
                maxBytesPerSecond: 65536);
            var guard = new PacketFuzzGuard(cfg);

            byte[] hb = PacketWireCodec.EncodePacket(1, NetPacketOpcode.Heartbeat, 1U, Array.Empty<byte>());
            byte[] move = PacketWireCodec.EncodePacket(1, NetPacketOpcode.PlayerMoveInput, 2U,
                PacketWireCodec.EncodeMoveInputPayload(1.5f, -2.5f, 3.0f, 0.1f, 0.2f, 0.3f));
            byte[] combat = PacketWireCodec.EncodePacket(1, NetPacketOpcode.CombatAction, 3U,
                PacketWireCodec.EncodeCombatActionPayload(10, 2, 1.25f));
            byte[] text = PacketWireCodec.EncodePacket(1, NetPacketOpcode.ChatOrAdminText, 4U,
                PacketWireCodec.EncodeTextPayload("hello"));
            byte[] ack = PacketWireCodec.EncodePacket(1, NetPacketOpcode.SnapshotAck, 5U,
                PacketWireCodec.EncodeSnapshotAckPayload(120U, 0x0FU));

            Assert.That(guard.InspectIncoming(1, hb, 1000L).IsAccepted, Is.True);
            Assert.That(guard.InspectIncoming(1, move, 1010L).IsAccepted, Is.True);
            Assert.That(guard.InspectIncoming(1, combat, 1020L).IsAccepted, Is.True);
            Assert.That(guard.InspectIncoming(1, text, 1030L).IsAccepted, Is.True);
            Assert.That(guard.InspectIncoming(1, ack, 1040L).IsAccepted, Is.True);

            // Null & truncated header
            Assert.That(guard.InspectIncoming(1, null, 1050L).RejectReason, Is.EqualTo(PacketRejectReason.NullBuffer));
            Assert.That(guard.InspectIncoming(1, new byte[19], 1051L).RejectReason, Is.EqualTo(PacketRejectReason.TruncatedHeader));

            // Bad magic
            byte[] badMagic = (byte[])hb.Clone();
            badMagic[0] ^= 0xFF;
            Assert.That(guard.InspectIncoming(1, badMagic, 1052L).RejectReason, Is.EqualTo(PacketRejectReason.InvalidMagic));

            // Protocol mismatch
            byte[] wrongProto = PacketWireCodec.EncodePacket(99, NetPacketOpcode.Heartbeat, 6U, Array.Empty<byte>());
            Assert.That(guard.InspectIncoming(1, wrongProto, 1053L).RejectReason, Is.EqualTo(PacketRejectReason.UnsupportedProtocolVersion));

            // Unknown opcode
            byte[] badOpcode = PacketWireCodec.EncodePacket(1, (NetPacketOpcode)999, 7U, Array.Empty<byte>());
            Assert.That(guard.InspectIncoming(1, badOpcode, 1054L).RejectReason, Is.EqualTo(PacketRejectReason.UnknownOpcode));

            // Oversized payload
            byte[] oversized = new byte[513];
            Assert.That(guard.InspectIncoming(1, oversized, 1055L).RejectReason, Is.EqualTo(PacketRejectReason.PayloadTooLarge));

            // Corrupted checksum
            byte[] badCrc = (byte[])ack.Clone();
            badCrc[PacketWireCodec.HeaderBytes] ^= 0x01;
            Assert.That(guard.InspectIncoming(1, badCrc, 1056L).RejectReason, Is.EqualTo(PacketRejectReason.ChecksumMismatch));

            // NaN & Infinity floats rejected fail-closed
            byte[] nanMove = PacketWireCodec.EncodePacket(1, NetPacketOpcode.PlayerMoveInput, 8U,
                PacketWireCodec.EncodeMoveInputPayload(float.NaN, 0f, 0f, 0f, 0f, 0f));
            Assert.That(guard.InspectIncoming(1, nanMove, 1057L).RejectReason, Is.EqualTo(PacketRejectReason.NonFiniteFloat));

            byte[] infCombat = PacketWireCodec.EncodePacket(1, NetPacketOpcode.CombatAction, 9U,
                PacketWireCodec.EncodeCombatActionPayload(1, 2, float.PositiveInfinity));
            Assert.That(guard.InspectIncoming(1, infCombat, 1058L).RejectReason, Is.EqualTo(PacketRejectReason.NonFiniteFloat));

            // Replay / duplicate sequence rejected
            Assert.That(guard.InspectIncoming(1, ack, 1059L).RejectReason, Is.EqualTo(PacketRejectReason.ReplayOrDuplicateSequence));
        }

        [Test]
        public void PacketFuzzGuard_EnforcesRateLimitBandwidthLimitAndWindowRecovery()
        {
            var rateCfg = new PacketFuzzGuardConfig(
                expectedProtocolVersion: 1,
                maxPacketBytes: 512,
                maxPacketsPerSecond: 3,
                maxBytesPerSecond: 1024,
                replayWindowSize: 64,
                rateWindowMs: 1000L);
            var rateGuard = new PacketFuzzGuard(rateCfg);

            for (uint seq = 1U; seq <= 3U; seq++)
            {
                byte[] pkt = PacketWireCodec.EncodePacket(1, NetPacketOpcode.Heartbeat, seq, Array.Empty<byte>());
                Assert.That(rateGuard.InspectIncoming(7, pkt, 1000L + seq).IsAccepted, Is.True);
            }

            byte[] p4 = PacketWireCodec.EncodePacket(1, NetPacketOpcode.Heartbeat, 4U, Array.Empty<byte>());
            Assert.That(rateGuard.InspectIncoming(7, p4, 1004L).RejectReason, Is.EqualTo(PacketRejectReason.RateLimitExceeded));

            // After 1000ms window expires, peer recovers
            Assert.That(rateGuard.InspectIncoming(7, p4, 2100L).IsAccepted, Is.True);

            // Bandwidth cap check (maxPacketBytes = 64, maxBytesPerSecond = 80)
            var bwCfg = new PacketFuzzGuardConfig(1, 64, 100, 80, 64, 1000L);
            var bwGuard = new PacketFuzzGuard(bwCfg);
            byte[] move1 = PacketWireCodec.EncodePacket(1, NetPacketOpcode.PlayerMoveInput, 1U,
                PacketWireCodec.EncodeMoveInputPayload(1f, 2f, 3f, 0f, 0f, 0f)); // 44 bytes
            byte[] move2 = PacketWireCodec.EncodePacket(1, NetPacketOpcode.PlayerMoveInput, 2U,
                PacketWireCodec.EncodeMoveInputPayload(1f, 2f, 3f, 0f, 0f, 0f)); // 44 bytes -> 88 > 80

            Assert.That(bwGuard.InspectIncoming(8, move1, 5000L).IsAccepted, Is.True);
            Assert.That(bwGuard.InspectIncoming(8, move2, 5001L).RejectReason, Is.EqualTo(PacketRejectReason.BandwidthLimitExceeded));
        }

        [Test]
        public void PacketFuzzGuard_DeterministicFixedSeedPcg32Fuzz_NeverThrowsAndIsReproducible()
        {
            PeerPacketGuardStats runA = RunDeterministicFuzzSession(0x534D313255AA1122UL, 0xC05A1E2A77889900UL, 2000);
            PeerPacketGuardStats runB = RunDeterministicFuzzSession(0x534D313255AA1122UL, 0xC05A1E2A77889900UL, 2000);

            Assert.That(runA.AcceptedPackets, Is.EqualTo(runB.AcceptedPackets));
            Assert.That(runA.RejectedPackets, Is.EqualTo(runB.RejectedPackets));
            Assert.That(runA.RejectedMalformed, Is.EqualTo(runB.RejectedMalformed));
            Assert.That(runA.RejectedReplay, Is.EqualTo(runB.RejectedReplay));
            Assert.That(runA.RejectedRateLimit, Is.EqualTo(runB.RejectedRateLimit));
            Assert.That(runA.RejectedBandwidth, Is.EqualTo(runB.RejectedBandwidth));
            Assert.That(runA.AcceptedPackets + runA.RejectedPackets, Is.EqualTo(2000L));
            Assert.That(runA.RejectedMalformed, Is.GreaterThan(1000L));
        }

        private static PeerPacketGuardStats RunDeterministicFuzzSession(ulong seed, ulong stream, int iterations)
        {
            var rng = new Pcg32(seed, stream);
            var guard = new PacketFuzzGuard(new PacketFuzzGuardConfig(
                expectedProtocolVersion: 1,
                maxPacketBytes: 512,
                maxPacketsPerSecond: 5000,
                maxBytesPerSecond: 4 * 1024 * 1024,
                replayWindowSize: 64,
                rateWindowMs: 1000L));

            byte[] lastValid = PacketWireCodec.EncodePacket(1, NetPacketOpcode.Heartbeat, 1U, Array.Empty<byte>());
            uint nextSeq = 2U;

            for (int i = 0; i < iterations; i++)
            {
                long nowMs = 10000L + i * 2L;
                int mode = rng.NextInt(0, 6);
                byte[] sample;

                if (mode == 0)
                {
                    // Pure random byte array of arbitrary length (including 0..700)
                    int len = rng.NextInt(0, 700);
                    sample = new byte[len];
                    for (int b = 0; b < len; b++)
                    {
                        sample[b] = (byte)(rng.NextUInt() & 0xFFU);
                    }
                }
                else if (mode == 1)
                {
                    // Valid header prefix with corrupted declared length / overflow uint.MaxValue
                    sample = (byte[])lastValid.Clone();
                    sample[12] = 0xFF;
                    sample[13] = 0xFF;
                    sample[14] = 0xFF;
                    sample[15] = 0xFF;
                }
                else if (mode == 2)
                {
                    // Validly framed PlayerMoveInput with injected NaN or Infinity float
                    float badFloat = (rng.NextUInt() & 1U) == 0U ? float.NaN : float.NegativeInfinity;
                    sample = PacketWireCodec.EncodePacket(
                        1,
                        NetPacketOpcode.PlayerMoveInput,
                        nextSeq++,
                        PacketWireCodec.EncodeMoveInputPayload(badFloat, 0f, 1f, 0f, 0f, 0f));
                }
                else if (mode == 3)
                {
                    // Replay flood of last valid packet
                    sample = lastValid;
                }
                else if (mode == 4)
                {
                    // Validly framed packet with unknown opcode
                    sample = PacketWireCodec.EncodePacket(
                        1,
                        (NetPacketOpcode)rng.NextInt(10, 65000),
                        nextSeq++,
                        Array.Empty<byte>());
                }
                else
                {
                    // Occasional legitimate packet
                    sample = PacketWireCodec.EncodePacket(1, NetPacketOpcode.Heartbeat, nextSeq++, Array.Empty<byte>());
                    lastValid = sample;
                }

                PacketInspectResult inspect = default;
                Assert.DoesNotThrow(() => inspect = guard.InspectIncoming(1, sample, nowMs));
                if (mode == 2)
                {
                    Assert.That(inspect.IsAccepted, Is.False);
                    Assert.That(inspect.RejectReason, Is.EqualTo(PacketRejectReason.NonFiniteFloat));
                }
            }

            return guard.GetPeerStats(1);
        }
    }
}
