using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Net.Api;

namespace Cosmimera.Net.Runtime.Model
{
    /// <summary>Wire packet opcodes recognized by <see cref="NetPacketFuzzShield"/>.</summary>
    /// <remarks>Pre: none. Post: closed enum covering handshake, world sync, reconnect, combat, and admin ops. Side effects: none.</remarks>
    public enum NetWireOpcode : ushort
    {
        /// <summary>Client handshake request.</summary>
        HandshakeRequest = 1,

        /// <summary>Host handshake response.</summary>
        HandshakeResponse = 2,

        /// <summary>Post-generation planDiscrete + SettlementPlanner.Hash report.</summary>
        WorldHashReport = 3,

        /// <summary>Host selective override payload for planDiscrete and/or settlement layout.</summary>
        WorldPlanOverride = 4,

        /// <summary>Client reconnect or join-in-progress snapshot request.</summary>
        ReconnectRequest = 5,

        /// <summary>Host authoritative Full or Delta reconnect snapshot.</summary>
        ReconnectSnapshot = 6,

        /// <summary>Client combat input / intent packet.</summary>
        CombatIntent = 7,

        /// <summary>Keep-alive heartbeat frame.</summary>
        KeepAlive = 8,

        /// <summary>Authenticated dedicated-server admin command.</summary>
        AdminCommand = 9,
    }

    /// <summary>Fail-closed rejection reason emitted by <see cref="NetPacketFuzzShield"/>.</summary>
    /// <remarks>Pre: none. Post: stable enum values. Side effects: none.</remarks>
    public enum FuzzRejectReason
    {
        /// <summary>Packet passed all structural, integrity, and rate-limit checks.</summary>
        None = 0,

        /// <summary>Buffer was null or zero-length.</summary>
        NullOrEmptyBuffer = 1,

        /// <summary>Buffer length was shorter than minimum framed header + checksum (24 bytes).</summary>
        PacketTooShort = 2,

        /// <summary>Buffer length exceeded configured max_packet_bytes.</summary>
        PacketTooLarge = 3,

        /// <summary>Wire magic did not match expected framing signature.</summary>
        InvalidMagic = 4,

        /// <summary>Wire protocol version did not match expected version.</summary>
        UnsupportedProtocolVersion = 5,

        /// <summary>Opcode is not a defined member of <see cref="NetWireOpcode"/>.</summary>
        UnknownOpcode = 6,

        /// <summary>Declared payload length in header did not match actual frame length.</summary>
        PayloadLengthMismatch = 7,

        /// <summary>Trailing 64-bit FNV-1a checksum did not match computed frame digest.</summary>
        ChecksumMismatch = 8,

        /// <summary>Payload contained forbidden ASCII control characters where printable text is required.</summary>
        ForbiddenControlCharacter = 9,

        /// <summary>Peer exceeded configured max_packets_per_second budget.</summary>
        RateLimitPacketsExceeded = 10,

        /// <summary>Peer exceeded configured max_bytes_per_second budget.</summary>
        RateLimitBytesExceeded = 11,

        /// <summary>Peer is currently temporarily banned after hitting strike threshold.</summary>
        PeerBanned = 12,
    }

    /// <summary>
    /// Dedicated server network &amp; fuzz shield configuration aligned 1-to-1 with
    /// _game_specs/schemas/dedicated-server-config.schema.json.
    /// </summary>
    /// <remarks>
    /// Pre: all fields satisfy dedicated-server-config.schema.json bounds and cross-field invariants.
    /// Post: immutable validated config struct.
    /// Side effects: none.
    /// </remarks>
    public readonly struct NetFuzzShieldConfig
    {
        /// <summary>Minimum allowed TCP/UDP non-privileged port.</summary>
        /// <remarks>Pre: none. Post: constant 1024. Side effects: none.</remarks>
        public const int MinPort = 1024;

        /// <summary>Maximum allowed TCP/UDP port.</summary>
        /// <remarks>Pre: none. Post: constant 65535. Side effects: none.</remarks>
        public const int MaxPort = 65535;

        /// <summary>Minimum allowed max_packet_bytes per schema.</summary>
        /// <remarks>Pre: none. Post: constant 64. Side effects: none.</remarks>
        public const int MinPacketBytes = 64;

        /// <summary>Maximum allowed max_packet_bytes per schema.</summary>
        /// <remarks>Pre: none. Post: constant 65536. Side effects: none.</remarks>
        public const int MaxPacketBytesLimit = 65536;

        /// <summary>Maximum allowed max_packets_per_second per schema.</summary>
        /// <remarks>Pre: none. Post: constant 10000. Side effects: none.</remarks>
        public const int MaxPacketsPerSecondLimit = 10000;

        /// <summary>Maximum allowed max_bytes_per_second per schema (16 MiB/s).</summary>
        /// <remarks>Pre: none. Post: constant 16777216. Side effects: none.</remarks>
        public const int MaxBytesPerSecondLimit = 16777216;

        /// <summary>Creates a validated fuzz shield configuration.</summary>
        /// <remarks>
        /// Pre: port in 1024..65535; discoveryPort == 0 or (1024..65535 and != port);
        ///      maxPlayers in 1..4; maxPacketBytes in 64..65536; maxPacketsPerSecond in 1..10000;
        ///      maxBytesPerSecond in maxPacketBytes..16777216; strikeKickThreshold &gt;= 1; banDurationMs &gt;= 1000.
        /// Post: immutable config satisfying all schema cross-field invariants.
        /// Side effects: none.
        /// </remarks>
        public NetFuzzShieldConfig(
            int port = 7777,
            int discoveryPort = 0,
            int maxPlayers = 4,
            int maxPacketBytes = 4096,
            int maxPacketsPerSecond = 60,
            int maxBytesPerSecond = 65536,
            int strikeKickThreshold = 5,
            long banDurationMs = 60000L)
        {
            Contract.Requires(port >= MinPort && port <= MaxPort, "port must be in 1024..65535");
            Contract.Requires(
                discoveryPort == 0 || (discoveryPort >= MinPort && discoveryPort <= MaxPort && discoveryPort != port),
                "discoveryPort must be 0 or in 1024..65535 and != port");
            Contract.Requires(maxPlayers >= 1 && maxPlayers <= 4, "maxPlayers must be in 1..4");
            Contract.Requires(maxPacketBytes >= MinPacketBytes && maxPacketBytes <= MaxPacketBytesLimit,
                "maxPacketBytes must be in 64..65536");
            Contract.Requires(maxPacketsPerSecond >= 1 && maxPacketsPerSecond <= MaxPacketsPerSecondLimit,
                "maxPacketsPerSecond must be in 1..10000");
            Contract.Requires(maxBytesPerSecond >= maxPacketBytes && maxBytesPerSecond <= MaxBytesPerSecondLimit,
                "maxBytesPerSecond must be >= maxPacketBytes and <= 16777216");
            Contract.Requires(strikeKickThreshold >= 1, "strikeKickThreshold must be >= 1");
            Contract.Requires(banDurationMs >= 1000L, "banDurationMs must be >= 1000");

            Port = port;
            DiscoveryPort = discoveryPort;
            MaxPlayers = maxPlayers;
            MaxPacketBytes = maxPacketBytes;
            MaxPacketsPerSecond = maxPacketsPerSecond;
            MaxBytesPerSecond = maxBytesPerSecond;
            StrikeKickThreshold = strikeKickThreshold;
            BanDurationMs = banDurationMs;
        }

        /// <summary>TCP listen port (1024..65535).</summary>
        /// <remarks>Pre: none. Post: 1024..65535. Side effects: none.</remarks>
        public int Port { get; }

        /// <summary>UDP LAN discovery port (0 or 1024..65535, never colliding with Port).</summary>
        /// <remarks>Pre: none. Post: valid port or 0. Side effects: none.</remarks>
        public int DiscoveryPort { get; }

        /// <summary>Maximum room player capacity (1..4).</summary>
        /// <remarks>Pre: none. Post: 1..4. Side effects: none.</remarks>
        public int MaxPlayers { get; }

        /// <summary>Maximum allowed wire packet size in bytes (64..65536).</summary>
        /// <remarks>Pre: none. Post: 64..65536. Side effects: none.</remarks>
        public int MaxPacketBytes { get; }

        /// <summary>Maximum incoming packets per peer per second (1..10000).</summary>
        /// <remarks>Pre: none. Post: 1..10000. Side effects: none.</remarks>
        public int MaxPacketsPerSecond { get; }

        /// <summary>Maximum incoming bytes per peer per second (max_packet_bytes..16777216).</summary>
        /// <remarks>Pre: none. Post: &gt;= MaxPacketBytes. Side effects: none.</remarks>
        public int MaxBytesPerSecond { get; }

        /// <summary>Malicious/malformed strikes before automatic temporary peer ban.</summary>
        /// <remarks>Pre: none. Post: &gt;= 1. Side effects: none.</remarks>
        public int StrikeKickThreshold { get; }

        /// <summary>Temporary ban duration in milliseconds.</summary>
        /// <remarks>Pre: none. Post: &gt;= 1000. Side effects: none.</remarks>
        public long BanDurationMs { get; }
    }

    /// <summary>Result of inspecting an incoming wire packet through <see cref="NetPacketFuzzShield"/>.</summary>
    /// <remarks>Pre: constructed by shield. Post: immutable struct. Side effects: none.</remarks>
    public readonly struct FuzzInspectOutcome
    {
        /// <summary>Creates a packet inspection outcome.</summary>
        /// <remarks>
        /// Pre: reason defined; payloadOffset and payloadLength &gt;= 0; strikeCount &gt;= 0.
        /// Post: Accepted == (reason == FuzzRejectReason.None).
        /// Side effects: none.
        /// </remarks>
        public FuzzInspectOutcome(
            FuzzRejectReason reason,
            NetWireOpcode opcode,
            uint sequence,
            int payloadOffset,
            int payloadLength,
            int strikeCount,
            bool peerBannedNow)
        {
            Contract.Requires(Enum.IsDefined(typeof(FuzzRejectReason), reason), "reason must be defined");
            Contract.Requires(payloadOffset >= 0 && payloadLength >= 0, "payload slice must be non-negative");
            Contract.Requires(strikeCount >= 0, "strikeCount must be >= 0");

            Reason = reason;
            Opcode = opcode;
            Sequence = sequence;
            PayloadOffset = payloadOffset;
            PayloadLength = payloadLength;
            StrikeCount = strikeCount;
            PeerBannedNow = peerBannedNow;
        }

        /// <summary>Rejection classification, or None when accepted.</summary>
        /// <remarks>Pre: none. Post: defined enum value. Side effects: none.</remarks>
        public FuzzRejectReason Reason { get; }

        /// <summary>Decoded opcode (valid when Accepted).</summary>
        /// <remarks>Pre: none. Post: enum value. Side effects: none.</remarks>
        public NetWireOpcode Opcode { get; }

        /// <summary>Decoded packet sequence number (valid when Accepted).</summary>
        /// <remarks>Pre: none. Post: 32-bit unsigned integer. Side effects: none.</remarks>
        public uint Sequence { get; }

        /// <summary>Start byte offset of payload inside the inspected wire buffer.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int PayloadOffset { get; }

        /// <summary>Byte length of payload inside the inspected wire buffer.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int PayloadLength { get; }

        /// <summary>Current strike count accumulated by the sender peer.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int StrikeCount { get; }

        /// <summary>True when the peer is currently banned.</summary>
        /// <remarks>Pre: none. Post: boolean flag. Side effects: none.</remarks>
        public bool PeerBannedNow { get; }

        /// <summary>True iff the packet passed all fuzz and rate-limit checks.</summary>
        /// <remarks>Pre: none. Post: matches Reason == None. Side effects: none.</remarks>
        public bool Accepted => Reason == FuzzRejectReason.None;
    }

    /// <summary>
    /// Pure C# fail-closed packet framing validator, per-peer rate limiter, and malformed-packet fuzz shield.
    /// Guarantees zero unhandled exceptions for any arbitrary byte buffer.
    /// </summary>
    /// <remarks>
    /// Pre: constructed with a validated <see cref="NetFuzzShieldConfig"/>.
    /// Post: Inspect never throws on malformed buffers; enforces rate limits, checksum, and strike bans deterministically.
    /// Side effects: updates per-peer rate-limit windows and strike/ban state on Inspect.
    /// </remarks>
    public sealed class NetPacketFuzzShield
    {
        /// <summary>Frame magic "CCNT" (Cosmos Chimera Net Transport).</summary>
        /// <remarks>Pre: none. Post: constant 0x43434E54U. Side effects: none.</remarks>
        public const uint FrameMagic = 0x43434E54U;

        /// <summary>Current frame protocol version.</summary>
        /// <remarks>Pre: none. Post: constant 1. Side effects: none.</remarks>
        public const ushort ProtocolVersion = 1;

        /// <summary>Fixed header byte length: magic(4) + version(2) + opcode(2) + sequence(4) + payloadLen(4) = 16 bytes.</summary>
        /// <remarks>Pre: none. Post: constant 16. Side effects: none.</remarks>
        public const int HeaderBytes = 16;

        /// <summary>Trailing checksum byte length (64-bit FNV-1a).</summary>
        /// <remarks>Pre: none. Post: constant 8. Side effects: none.</remarks>
        public const int ChecksumBytes = 8;

        /// <summary>Minimum valid framed packet length (header + checksum).</summary>
        /// <remarks>Pre: none. Post: constant 24. Side effects: none.</remarks>
        public const int MinFrameBytes = HeaderBytes + ChecksumBytes;

        private sealed class PeerWindowState
        {
            public long WindowStartMs;
            public int PacketsInWindow;
            public int BytesInWindow;
            public int Strikes;
            public long BannedUntilMs;
        }

        private readonly Dictionary<int, PeerWindowState> _peerStates = new Dictionary<int, PeerWindowState>();

        /// <summary>Creates a new fuzz shield using the supplied dedicated-server configuration.</summary>
        /// <remarks>
        /// Pre: config is validated.
        /// Post: empty peer state table initialized.
        /// Side effects: none.
        /// </remarks>
        public NetPacketFuzzShield(NetFuzzShieldConfig config)
        {
            Config = config;
        }

        /// <summary>Active validated configuration.</summary>
        /// <remarks>Pre: none. Post: immutable config struct. Side effects: none.</remarks>
        public NetFuzzShieldConfig Config { get; }

        /// <summary>Builds a properly framed and FNV-1a checksummed wire packet.</summary>
        /// <remarks>
        /// Pre: opcode is defined; payload may be null (treated as empty); total size &lt;= Config.MaxPacketBytes.
        /// Post: returned bytes pass <see cref="Inspect"/> when rate limits allow.
        /// Side effects: none.
        /// </remarks>
        public byte[] BuildValidFrame(NetWireOpcode opcode, uint sequence, byte[] payload)
        {
            Contract.Requires(Enum.IsDefined(typeof(NetWireOpcode), opcode), "opcode must be defined");
            int payloadLen = payload == null ? 0 : payload.Length;
            int totalLen = MinFrameBytes + payloadLen;
            Contract.Requires(totalLen <= Config.MaxPacketBytes, "frame exceeds Config.MaxPacketBytes");

            var frame = new byte[totalLen];
            WriteUInt32(frame, 0, FrameMagic);
            WriteUInt16(frame, 4, ProtocolVersion);
            WriteUInt16(frame, 6, (ushort)opcode);
            WriteUInt32(frame, 8, sequence);
            WriteUInt32(frame, 12, (uint)payloadLen);

            if (payloadLen > 0)
            {
                Buffer.BlockCopy(payload, 0, frame, HeaderBytes, payloadLen);
            }

            ulong checksum = AuthoritativeWorldSyncHasher.MixBytes(
                AuthoritativeWorldSyncHasher.OffsetBasis64,
                frame,
                0,
                HeaderBytes + payloadLen);
            WriteUInt64(frame, HeaderBytes + payloadLen, checksum);
            return frame;
        }

        /// <summary>
        /// Inspects an incoming raw wire packet for structural validity, checksum integrity, control-char safety,
        /// per-peer rate limits, and strike-to-ban escalation without ever throwing on untrusted bytes.
        /// </summary>
        /// <remarks>
        /// Pre: peerId &gt; 0; nowMs &gt;= 0.
        /// Post: returns structured <see cref="FuzzInspectOutcome"/>; malformed packets increment strikes and may trigger ban.
        /// Side effects: updates per-peer rate window, strike count, and ban expiry.
        /// </remarks>
        public FuzzInspectOutcome Inspect(int peerId, byte[] rawPacket, long nowMs)
        {
            Contract.Requires(peerId > 0, "peerId must be > 0");
            Contract.Requires(nowMs >= 0L, "nowMs must be >= 0");

            PeerWindowState state = GetOrCreatePeer(peerId, nowMs);

            if (state.BannedUntilMs > nowMs)
            {
                return new FuzzInspectOutcome(
                    FuzzRejectReason.PeerBanned,
                    0,
                    0U,
                    0,
                    0,
                    state.Strikes,
                    true);
            }

            if (nowMs - state.WindowStartMs >= 1000L)
            {
                state.WindowStartMs = nowMs;
                state.PacketsInWindow = 0;
                state.BytesInWindow = 0;
            }

            if (rawPacket == null || rawPacket.Length == 0)
            {
                return RecordStrike(state, FuzzRejectReason.NullOrEmptyBuffer, nowMs);
            }

            // Rate limit checks before allocating or deep parsing.
            state.PacketsInWindow++;
            if (state.PacketsInWindow > Config.MaxPacketsPerSecond)
            {
                return RecordStrike(state, FuzzRejectReason.RateLimitPacketsExceeded, nowMs);
            }

            state.BytesInWindow += rawPacket.Length;
            if (state.BytesInWindow > Config.MaxBytesPerSecond)
            {
                return RecordStrike(state, FuzzRejectReason.RateLimitBytesExceeded, nowMs);
            }

            if (rawPacket.Length < MinFrameBytes)
            {
                return RecordStrike(state, FuzzRejectReason.PacketTooShort, nowMs);
            }

            if (rawPacket.Length > Config.MaxPacketBytes)
            {
                return RecordStrike(state, FuzzRejectReason.PacketTooLarge, nowMs);
            }

            uint magic = ReadUInt32(rawPacket, 0);
            if (magic != FrameMagic)
            {
                return RecordStrike(state, FuzzRejectReason.InvalidMagic, nowMs);
            }

            ushort version = ReadUInt16(rawPacket, 4);
            if (version != ProtocolVersion)
            {
                return RecordStrike(state, FuzzRejectReason.UnsupportedProtocolVersion, nowMs);
            }

            ushort rawOpcode = ReadUInt16(rawPacket, 6);
            if (!Enum.IsDefined(typeof(NetWireOpcode), rawOpcode))
            {
                return RecordStrike(state, FuzzRejectReason.UnknownOpcode, nowMs);
            }

            var opcode = (NetWireOpcode)rawOpcode;
            uint sequence = ReadUInt32(rawPacket, 8);
            uint declaredPayloadLen = ReadUInt32(rawPacket, 12);
            int actualPayloadLen = rawPacket.Length - MinFrameBytes;
            if (declaredPayloadLen != (uint)actualPayloadLen)
            {
                return RecordStrike(state, FuzzRejectReason.PayloadLengthMismatch, nowMs);
            }

            int checksumOffset = HeaderBytes + actualPayloadLen;
            ulong declaredChecksum = ReadUInt64(rawPacket, checksumOffset);
            ulong computedChecksum = AuthoritativeWorldSyncHasher.MixBytes(
                AuthoritativeWorldSyncHasher.OffsetBasis64,
                rawPacket,
                0,
                checksumOffset);
            if (declaredChecksum != computedChecksum)
            {
                return RecordStrike(state, FuzzRejectReason.ChecksumMismatch, nowMs);
            }

            // AdminCommand text payloads must never contain ASCII control characters (dedicated-server-config.schema.json).
            if (opcode == NetWireOpcode.AdminCommand)
            {
                for (int i = 0; i < actualPayloadLen; i++)
                {
                    byte b = rawPacket[HeaderBytes + i];
                    if (b < 0x20 || b == 0x7F)
                    {
                        return RecordStrike(state, FuzzRejectReason.ForbiddenControlCharacter, nowMs);
                    }
                }
            }

            return new FuzzInspectOutcome(
                FuzzRejectReason.None,
                opcode,
                sequence,
                HeaderBytes,
                actualPayloadLen,
                state.Strikes,
                false);
        }

        /// <summary>Gets current accumulated strike count for a peer.</summary>
        /// <remarks>Pre: peerId &gt; 0. Post: returns &gt;= 0. Side effects: none.</remarks>
        public int GetPeerStrikes(int peerId)
        {
            Contract.Requires(peerId > 0, "peerId must be > 0");
            return _peerStates.TryGetValue(peerId, out PeerWindowState st) ? st.Strikes : 0;
        }

        private PeerWindowState GetOrCreatePeer(int peerId, long nowMs)
        {
            if (!_peerStates.TryGetValue(peerId, out PeerWindowState state))
            {
                state = new PeerWindowState { WindowStartMs = nowMs };
                _peerStates[peerId] = state;
            }

            return state;
        }

        private FuzzInspectOutcome RecordStrike(PeerWindowState state, FuzzRejectReason reason, long nowMs)
        {
            state.Strikes++;
            bool bannedNow = false;
            if (state.Strikes >= Config.StrikeKickThreshold)
            {
                state.BannedUntilMs = nowMs + Config.BanDurationMs;
                bannedNow = true;
            }

            return new FuzzInspectOutcome(reason, 0, 0U, 0, 0, state.Strikes, bannedNow);
        }

        private static void WriteUInt16(byte[] dst, int offset, ushort v)
        {
            dst[offset] = (byte)(v & 0xFF);
            dst[offset + 1] = (byte)((v >> 8) & 0xFF);
        }

        private static void WriteUInt32(byte[] dst, int offset, uint v)
        {
            dst[offset] = (byte)(v & 0xFF);
            dst[offset + 1] = (byte)((v >> 8) & 0xFF);
            dst[offset + 2] = (byte)((v >> 16) & 0xFF);
            dst[offset + 3] = (byte)((v >> 24) & 0xFF);
        }

        private static void WriteUInt64(byte[] dst, int offset, ulong v)
        {
            for (int i = 0; i < 8; i++)
            {
                dst[offset + i] = (byte)((v >> (i * 8)) & 0xFFUL);
            }
        }

        private static ushort ReadUInt16(byte[] src, int offset)
        {
            return (ushort)(src[offset] | (src[offset + 1] << 8));
        }

        private static uint ReadUInt32(byte[] src, int offset)
        {
            return (uint)(src[offset]
                | (src[offset + 1] << 8)
                | (src[offset + 2] << 16)
                | (src[offset + 3] << 24));
        }

        private static ulong ReadUInt64(byte[] src, int offset)
        {
            ulong v = 0;
            for (int i = 0; i < 8; i++)
            {
                v |= ((ulong)src[offset + i]) << (i * 8);
            }

            return v;
        }
    }
}
