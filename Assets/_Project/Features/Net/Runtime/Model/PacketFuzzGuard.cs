using System;
using System.Collections.Generic;
using System.Text;
using Cosmimera.Net.Api;

namespace Cosmimera.Net.Runtime.Model
{
    /// <summary>Known wire packet opcodes accepted by <see cref="PacketWireCodec"/> and <see cref="PacketFuzzGuard"/> (P6-08).</summary>
    public enum NetPacketOpcode : ushort
    {
        /// <summary>Initial client-host handshake frame.</summary>
        Handshake = 1,

        /// <summary>Keep-alive heartbeat frame (0-byte payload).</summary>
        Heartbeat = 2,

        /// <summary>Client movement state update containing 6 finite IEEE-754 floats (24 bytes).</summary>
        PlayerMoveInput = 3,

        /// <summary>Authoritative combat action containing actionId, targetId, and finite float scalar (12 bytes).</summary>
        CombatAction = 4,

        /// <summary>Length-prefixed UTF-8 chat or admin command payload.</summary>
        ChatOrAdminText = 5,

        /// <summary>Snapshot acknowledgment containing tick and ack bitmask (8 bytes).</summary>
        SnapshotAck = 6,
    }

    /// <summary>Fail-closed rejection codes emitted by <see cref="PacketWireCodec"/> and <see cref="PacketFuzzGuard"/> (P6-08).</summary>
    public enum PacketRejectReason
    {
        /// <summary>Packet passed all structural, schema, replay, rate, and bandwidth checks.</summary>
        None = 0,

        /// <summary>Incoming byte buffer was null.</summary>
        NullBuffer = 1,

        /// <summary>Incoming buffer was shorter than the fixed 20-byte wire header.</summary>
        TruncatedHeader = 2,

        /// <summary>Header magic bytes did not match <c>CMNT</c>.</summary>
        InvalidMagic = 3,

        /// <summary>Wire protocol version did not match expected server version.</summary>
        UnsupportedProtocolVersion = 4,

        /// <summary>Packet opcode is not in the known <see cref="NetPacketOpcode"/> set.</summary>
        UnknownOpcode = 5,

        /// <summary>Packet length or declared payload length exceeded configured maximum.</summary>
        PayloadTooLarge = 6,

        /// <summary>Declared header payload length did not match actual trailing byte count.</summary>
        PayloadLengthMismatch = 7,

        /// <summary>FNV-1a 32-bit integrity checksum did not match header checksum.</summary>
        ChecksumMismatch = 8,

        /// <summary>Opcode-specific payload schema length or framing was invalid.</summary>
        InvalidPayloadSchema = 9,

        /// <summary>Floating-point payload field contained NaN, +Infinity, -Infinity, or out-of-range magnitude.</summary>
        NonFiniteFloat = 10,

        /// <summary>Packet sequence number was a duplicate or fell behind the replay protection window.</summary>
        ReplayOrDuplicateSequence = 11,

        /// <summary>Peer exceeded maximum allowed packets per rate window.</summary>
        RateLimitExceeded = 12,

        /// <summary>Peer exceeded maximum allowed bytes per rate window.</summary>
        BandwidthLimitExceeded = 13,

        /// <summary>Peer identifier was negative or zero.</summary>
        InvalidPeerId = 14,
    }

    /// <summary>Configuration parameters for <see cref="PacketFuzzGuard"/>.</summary>
    /// <remarks>
    /// Pre: construct via constructor or <see cref="FromServerConfig"/>.
    /// Post: immutable value type with safe clamped bounds.
    /// Side effects: none.
    /// </remarks>
    public readonly struct PacketFuzzGuardConfig
    {
        /// <summary>Creates a packet fuzz guard configuration with safe fail-closed clamping.</summary>
        /// <remarks>
        /// Pre: none (out-of-range values are safely clamped to hardened minimums/maximums).
        /// Post: all limits are strictly positive and internally consistent.
        /// Side effects: none.
        /// </remarks>
        public PacketFuzzGuardConfig(
            ushort expectedProtocolVersion,
            int maxPacketBytes,
            int maxPacketsPerSecond,
            int maxBytesPerSecond,
            int replayWindowSize = 64,
            long rateWindowMs = 1000L)
        {
            ExpectedProtocolVersion = expectedProtocolVersion == 0 ? (ushort)1 : expectedProtocolVersion;
            MaxPacketBytes = Clamp(maxPacketBytes, DedicatedServerConfig.MinMaxPacketBytes, DedicatedServerConfig.MaxAllowedPacketBytes);
            MaxPacketsPerSecond = Clamp(maxPacketsPerSecond, 1, 10000);
            MaxBytesPerSecond = Clamp(maxBytesPerSecond, MaxPacketBytes, 16 * 1024 * 1024);
            ReplayWindowSize = Clamp(replayWindowSize, 1, 64);
            RateWindowMs = rateWindowMs < 100L ? 100L : rateWindowMs;
        }

        /// <summary>Expected wire protocol version.</summary>
        public ushort ExpectedProtocolVersion { get; }

        /// <summary>Maximum permitted total packet length in bytes (header + payload).</summary>
        public int MaxPacketBytes { get; }

        /// <summary>Maximum permitted packets per peer per rate window.</summary>
        public int MaxPacketsPerSecond { get; }

        /// <summary>Maximum permitted raw bytes per peer per rate window.</summary>
        public int MaxBytesPerSecond { get; }

        /// <summary>Sliding replay window width in sequence numbers (1..64).</summary>
        public int ReplayWindowSize { get; }

        /// <summary>Sliding rate and bandwidth accounting window duration in milliseconds.</summary>
        public long RateWindowMs { get; }

        /// <summary>Builds a <see cref="PacketFuzzGuardConfig"/> from a validated <see cref="DedicatedServerConfig"/>.</summary>
        /// <remarks>
        /// Pre: none (null config falls back to hardened defaults).
        /// Post: returns a valid <see cref="PacketFuzzGuardConfig"/> matching server limits.
        /// Side effects: none.
        /// </remarks>
        public static PacketFuzzGuardConfig FromServerConfig(DedicatedServerConfig config, ushort protocolVersion = 1)
        {
            if (config == null)
            {
                return new PacketFuzzGuardConfig(
                    protocolVersion,
                    DedicatedServerConfig.DefaultMaxPacketBytes,
                    DedicatedServerConfig.DefaultMaxPacketsPerSecond,
                    DedicatedServerConfig.DefaultMaxBytesPerSecond);
            }

            return new PacketFuzzGuardConfig(
                protocolVersion,
                config.MaxPacketBytes,
                config.MaxPacketsPerSecond,
                config.MaxBytesPerSecond);
        }

        private static int Clamp(int value, int min, int max)
        {
            if (value < min)
            {
                return min;
            }

            return value > max ? max : value;
        }
    }

    /// <summary>Decoded header metadata for a validated binary wire packet.</summary>
    /// <remarks>
    /// Pre: produced by <see cref="PacketWireCodec.TryDecodeAndValidate"/>.
    /// Post: immutable metadata slice into the validated packet buffer.
    /// Side effects: none.
    /// </remarks>
    public readonly struct DecodedPacketView
    {
        /// <summary>Creates a decoded packet header view.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: properties equal arguments.
        /// Side effects: none.
        /// </remarks>
        public DecodedPacketView(
            ushort protocolVersion,
            NetPacketOpcode opcode,
            uint sequence,
            int payloadOffset,
            int payloadLength,
            uint checksum)
        {
            ProtocolVersion = protocolVersion;
            Opcode = opcode;
            Sequence = sequence;
            PayloadOffset = payloadOffset;
            PayloadLength = payloadLength;
            Checksum = checksum;
        }

        /// <summary>Wire protocol version declared in the header.</summary>
        public ushort ProtocolVersion { get; }

        /// <summary>Validated packet opcode.</summary>
        public NetPacketOpcode Opcode { get; }

        /// <summary>Packet sequence number.</summary>
        public uint Sequence { get; }

        /// <summary>Byte offset where the payload begins (always 20).</summary>
        public int PayloadOffset { get; }

        /// <summary>Validated payload length in bytes.</summary>
        public int PayloadLength { get; }

        /// <summary>Validated FNV-1a 32-bit packet checksum.</summary>
        public uint Checksum { get; }
    }

    /// <summary>Structured outcome returned by <see cref="PacketFuzzGuard.InspectIncoming"/>.</summary>
    /// <remarks>
    /// Pre: construct via factory methods.
    /// Post: <see cref="IsAccepted"/> is true iff <see cref="RejectReason"/> == <see cref="PacketRejectReason.None"/>.
    /// Side effects: none.
    /// </remarks>
    public readonly struct PacketInspectResult
    {
        private PacketInspectResult(
            bool isAccepted,
            PacketRejectReason rejectReason,
            string diagnostic,
            DecodedPacketView packet)
        {
            IsAccepted = isAccepted;
            RejectReason = rejectReason;
            Diagnostic = diagnostic ?? string.Empty;
            Packet = packet;
        }

        /// <summary>True iff the packet passed all boundary, schema, replay, and rate checks.</summary>
        public bool IsAccepted { get; }

        /// <summary>Rejection reason, or <see cref="PacketRejectReason.None"/> when accepted.</summary>
        public PacketRejectReason RejectReason { get; }

        /// <summary>Human-readable diagnostic description.</summary>
        public string Diagnostic { get; }

        /// <summary>Decoded header view when <see cref="IsAccepted"/> is true.</summary>
        public DecodedPacketView Packet { get; }

        /// <summary>Creates an accepted inspection result.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: IsAccepted == true; RejectReason == None.
        /// Side effects: none.
        /// </remarks>
        public static PacketInspectResult Accepted(in DecodedPacketView packet)
        {
            return new PacketInspectResult(true, PacketRejectReason.None, "Accepted", packet);
        }

        /// <summary>Creates a rejected inspection result.</summary>
        /// <remarks>
        /// Pre: reason != None.
        /// Post: IsAccepted == false.
        /// Side effects: none.
        /// </remarks>
        public static PacketInspectResult Rejected(PacketRejectReason reason, string diagnostic)
        {
            PacketRejectReason safeReason = reason == PacketRejectReason.None
                ? PacketRejectReason.InvalidPayloadSchema
                : reason;
            return new PacketInspectResult(false, safeReason, diagnostic, default);
        }
    }

    /// <summary>Per-peer packet inspection statistics snapshot.</summary>
    /// <remarks>
    /// Pre: obtained via <see cref="PacketFuzzGuard.GetPeerStats"/>.
    /// Post: immutable counter snapshot.
    /// Side effects: none.
    /// </remarks>
    public readonly struct PeerPacketGuardStats
    {
        /// <summary>Creates a per-peer stats snapshot.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: properties match arguments.
        /// Side effects: none.
        /// </remarks>
        public PeerPacketGuardStats(
            long acceptedPackets,
            long rejectedPackets,
            long rejectedRateLimit,
            long rejectedBandwidth,
            long rejectedReplay,
            long rejectedMalformed)
        {
            AcceptedPackets = acceptedPackets;
            RejectedPackets = rejectedPackets;
            RejectedRateLimit = rejectedRateLimit;
            RejectedBandwidth = rejectedBandwidth;
            RejectedReplay = rejectedReplay;
            RejectedMalformed = rejectedMalformed;
        }

        /// <summary>Total packets accepted for this peer.</summary>
        public long AcceptedPackets { get; }

        /// <summary>Total packets rejected for this peer across all reasons.</summary>
        public long RejectedPackets { get; }

        /// <summary>Packets rejected due to packet rate limit.</summary>
        public long RejectedRateLimit { get; }

        /// <summary>Packets rejected due to bandwidth limit.</summary>
        public long RejectedBandwidth { get; }

        /// <summary>Packets rejected due to duplicate or stale sequence numbers.</summary>
        public long RejectedReplay { get; }

        /// <summary>Packets rejected due to malformed framing, checksum, opcode, or non-finite floats.</summary>
        public long RejectedMalformed { get; }
    }

    /// <summary>
    /// Pure deterministic binary wire encoder/decoder with strict bounds checking and finite-float enforcement (P6-08).
    /// Wire header layout (20 bytes, little-endian):
    /// [0..3] Magic (0x434D4E54 "CMNT"), [4..5] ProtocolVersion, [6..7] Opcode,
    /// [8..11] Sequence, [12..15] PayloadLength, [16..19] FNV-1a Checksum32.
    /// </summary>
    /// <remarks>
    /// Pre: none.
    /// Post: <see cref="TryDecodeAndValidate"/> is fail-closed and never throws unhandled exceptions on arbitrary byte arrays.
    /// Side effects: none.
    /// </remarks>
    public static class PacketWireCodec
    {
        /// <summary>Fixed binary header size in bytes.</summary>
        public const int HeaderBytes = 20;

        /// <summary>ASCII magic header constant ("CMNT").</summary>
        public const uint WireMagic = 0x434D4E54U;

        /// <summary>Maximum allowed finite float magnitude in movement/combat payloads.</summary>
        public const float MaxFiniteCoordinateMagnitude = 1_000_000f;

        /// <summary>Maximum allowed UTF-8 text payload length for <see cref="NetPacketOpcode.ChatOrAdminText"/>.</summary>
        public const int MaxTextPayloadBytes = 512;

        /// <summary>Encodes a valid framed binary wire packet with header and FNV-1a checksum.</summary>
        /// <remarks>
        /// Pre: payload may be null (treated as empty).
        /// Post: returns a newly allocated byte array of length <c>HeaderBytes + payload.Length</c>.
        /// Side effects: allocates output array.
        /// </remarks>
        public static byte[] EncodePacket(
            ushort protocolVersion,
            NetPacketOpcode opcode,
            uint sequence,
            byte[] payload)
        {
            int payloadLen = payload == null ? 0 : payload.Length;
            var buffer = new byte[HeaderBytes + payloadLen];

            WriteUInt32LE(buffer, 0, WireMagic);
            WriteUInt16LE(buffer, 4, protocolVersion);
            WriteUInt16LE(buffer, 6, (ushort)opcode);
            WriteUInt32LE(buffer, 8, sequence);
            WriteUInt32LE(buffer, 12, (uint)payloadLen);

            if (payloadLen > 0)
            {
                Buffer.BlockCopy(payload, 0, buffer, HeaderBytes, payloadLen);
            }

            uint checksum = ComputeChecksum32(buffer, HeaderBytes, payloadLen);
            WriteUInt32LE(buffer, 16, checksum);
            return buffer;
        }

        /// <summary>Encodes a 24-byte <see cref="NetPacketOpcode.PlayerMoveInput"/> payload (6 little-endian floats).</summary>
        /// <remarks>
        /// Pre: none (NaN/Inf values are encoded verbatim so negative fuzz tests can exercise rejection).
        /// Post: returns a 24-byte payload array.
        /// Side effects: allocates 24-byte array.
        /// </remarks>
        public static byte[] EncodeMoveInputPayload(float px, float py, float pz, float vx, float vy, float vz)
        {
            var payload = new byte[24];
            WriteSingleLE(payload, 0, px);
            WriteSingleLE(payload, 4, py);
            WriteSingleLE(payload, 8, pz);
            WriteSingleLE(payload, 12, vx);
            WriteSingleLE(payload, 16, vy);
            WriteSingleLE(payload, 20, vz);
            return payload;
        }

        /// <summary>Encodes a 12-byte <see cref="NetPacketOpcode.CombatAction"/> payload (actionId, targetId, scalar).</summary>
        /// <remarks>
        /// Pre: none (NaN/Inf scalar is encoded verbatim for negative testing).
        /// Post: returns a 12-byte payload array.
        /// Side effects: allocates 12-byte array.
        /// </remarks>
        public static byte[] EncodeCombatActionPayload(int actionId, int targetId, float scalar)
        {
            var payload = new byte[12];
            WriteUInt32LE(payload, 0, unchecked((uint)actionId));
            WriteUInt32LE(payload, 4, unchecked((uint)targetId));
            WriteSingleLE(payload, 8, scalar);
            return payload;
        }

        /// <summary>Encodes a length-prefixed UTF-8 payload for <see cref="NetPacketOpcode.ChatOrAdminText"/>.</summary>
        /// <remarks>
        /// Pre: none (null text treated as empty string).
        /// Post: returns a byte array starting with a 2-byte little-endian length prefix followed by UTF-8 bytes.
        /// Side effects: allocates payload array.
        /// </remarks>
        public static byte[] EncodeTextPayload(string text)
        {
            byte[] utf8 = Encoding.UTF8.GetBytes(text ?? string.Empty);
            var payload = new byte[2 + utf8.Length];
            WriteUInt16LE(payload, 0, (ushort)utf8.Length);
            if (utf8.Length > 0)
            {
                Buffer.BlockCopy(utf8, 0, payload, 2, utf8.Length);
            }

            return payload;
        }

        /// <summary>Encodes an 8-byte <see cref="NetPacketOpcode.SnapshotAck"/> payload.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns an 8-byte payload array.
        /// Side effects: allocates 8-byte array.
        /// </remarks>
        public static byte[] EncodeSnapshotAckPayload(uint tick, uint ackMask)
        {
            var payload = new byte[8];
            WriteUInt32LE(payload, 0, tick);
            WriteUInt32LE(payload, 4, ackMask);
            return payload;
        }

        /// <summary>Decodes and validates an untrusted wire byte array fail-closed.</summary>
        /// <remarks>
        /// Pre: none (any null, empty, truncated, oversized, or corrupted byte array is safely rejected).
        /// Post: returns true with <paramref name="packet"/> populated iff header, checksum, opcode, and payload schema are valid; never throws.
        /// Side effects: none.
        /// </remarks>
        public static bool TryDecodeAndValidate(
            byte[] buffer,
            ushort expectedProtocolVersion,
            int maxPacketBytes,
            out DecodedPacketView packet,
            out PacketRejectReason rejectReason,
            out string diagnostic)
        {
            packet = default;

            if (buffer == null)
            {
                rejectReason = PacketRejectReason.NullBuffer;
                diagnostic = "Packet buffer is null.";
                return false;
            }

            int safeMaxPacket = maxPacketBytes < HeaderBytes ? HeaderBytes : maxPacketBytes;
            if (buffer.Length > safeMaxPacket)
            {
                rejectReason = PacketRejectReason.PayloadTooLarge;
                diagnostic = "Packet size exceeds configured maximum.";
                return false;
            }

            if (buffer.Length < HeaderBytes)
            {
                rejectReason = PacketRejectReason.TruncatedHeader;
                diagnostic = "Packet shorter than 20-byte wire header.";
                return false;
            }

            uint magic = ReadUInt32LE(buffer, 0);
            if (magic != WireMagic)
            {
                rejectReason = PacketRejectReason.InvalidMagic;
                diagnostic = "Invalid wire magic.";
                return false;
            }

            ushort version = ReadUInt16LE(buffer, 4);
            if (version != expectedProtocolVersion)
            {
                rejectReason = PacketRejectReason.UnsupportedProtocolVersion;
                diagnostic = "Wire protocol version mismatch.";
                return false;
            }

            ushort opcodeRaw = ReadUInt16LE(buffer, 6);
            if (!IsKnownOpcode(opcodeRaw))
            {
                rejectReason = PacketRejectReason.UnknownOpcode;
                diagnostic = "Unknown wire packet opcode.";
                return false;
            }

            uint sequence = ReadUInt32LE(buffer, 8);
            uint declaredPayloadLen = ReadUInt32LE(buffer, 12);
            uint headerChecksum = ReadUInt32LE(buffer, 16);

            int maxPayloadBytes = safeMaxPacket - HeaderBytes;
            if (declaredPayloadLen > (uint)maxPayloadBytes)
            {
                rejectReason = PacketRejectReason.PayloadTooLarge;
                diagnostic = "Declared payload length exceeds maximum allowed payload size.";
                return false;
            }

            int actualPayloadLen = buffer.Length - HeaderBytes;
            if (declaredPayloadLen != (uint)actualPayloadLen)
            {
                rejectReason = PacketRejectReason.PayloadLengthMismatch;
                diagnostic = "Declared payload length does not match actual buffer length.";
                return false;
            }

            uint expectedChecksum = ComputeChecksum32(buffer, HeaderBytes, actualPayloadLen);
            if (headerChecksum != expectedChecksum)
            {
                rejectReason = PacketRejectReason.ChecksumMismatch;
                diagnostic = "Packet integrity checksum mismatch.";
                return false;
            }

            var opcode = (NetPacketOpcode)opcodeRaw;
            if (!ValidateOpcodePayload(opcode, buffer, HeaderBytes, actualPayloadLen, out rejectReason, out diagnostic))
            {
                return false;
            }

            packet = new DecodedPacketView(version, opcode, sequence, HeaderBytes, actualPayloadLen, headerChecksum);
            rejectReason = PacketRejectReason.None;
            diagnostic = "OK";
            return true;
        }

        /// <summary>Computes the deterministic FNV-1a 32-bit checksum over header bytes [0..15] and payload bytes.</summary>
        /// <remarks>
        /// Pre: buffer != null; payloadOffset &gt;= 16; payloadLength &gt;= 0; payloadOffset + payloadLength &lt;= buffer.Length.
        /// Post: returns deterministic 32-bit FNV-1a digest (returns 0 on invalid slice without throwing).
        /// Side effects: none.
        /// </remarks>
        public static uint ComputeChecksum32(byte[] buffer, int payloadOffset, int payloadLength)
        {
            if (buffer == null || payloadOffset < 16 || payloadLength < 0 || payloadOffset > buffer.Length - payloadLength)
            {
                return 0U;
            }

            const uint OffsetBasis = 2166136261U;
            const uint Prime = 16777619U;
            uint hash = OffsetBasis;

            for (int i = 0; i < 16; i++)
            {
                hash ^= buffer[i];
                hash = unchecked(hash * Prime);
            }

            int end = payloadOffset + payloadLength;
            for (int i = payloadOffset; i < end; i++)
            {
                hash ^= buffer[i];
                hash = unchecked(hash * Prime);
            }

            return hash;
        }

        private static bool IsKnownOpcode(ushort raw)
        {
            return raw >= (ushort)NetPacketOpcode.Handshake && raw <= (ushort)NetPacketOpcode.SnapshotAck;
        }

        private static bool ValidateOpcodePayload(
            NetPacketOpcode opcode,
            byte[] buffer,
            int offset,
            int length,
            out PacketRejectReason rejectReason,
            out string diagnostic)
        {
            switch (opcode)
            {
                case NetPacketOpcode.Handshake:
                    if (length < 4 || length > 1024)
                    {
                        rejectReason = PacketRejectReason.InvalidPayloadSchema;
                        diagnostic = "Handshake payload length must be in 4..1024 bytes.";
                        return false;
                    }

                    break;

                case NetPacketOpcode.Heartbeat:
                    if (length != 0)
                    {
                        rejectReason = PacketRejectReason.InvalidPayloadSchema;
                        diagnostic = "Heartbeat payload must be empty (0 bytes).";
                        return false;
                    }

                    break;

                case NetPacketOpcode.PlayerMoveInput:
                    if (length != 24)
                    {
                        rejectReason = PacketRejectReason.InvalidPayloadSchema;
                        diagnostic = "PlayerMoveInput payload must be exactly 24 bytes (6 floats).";
                        return false;
                    }

                    for (int i = 0; i < 6; i++)
                    {
                        float v = ReadSingleLE(buffer, offset + i * 4);
                        if (!IsSafeFiniteFloat(v))
                        {
                            rejectReason = PacketRejectReason.NonFiniteFloat;
                            diagnostic = "PlayerMoveInput contains NaN, Infinity, or out-of-range float.";
                            return false;
                        }
                    }

                    break;

                case NetPacketOpcode.CombatAction:
                    if (length != 12)
                    {
                        rejectReason = PacketRejectReason.InvalidPayloadSchema;
                        diagnostic = "CombatAction payload must be exactly 12 bytes.";
                        return false;
                    }

                    float scalar = ReadSingleLE(buffer, offset + 8);
                    if (!IsSafeFiniteFloat(scalar))
                    {
                        rejectReason = PacketRejectReason.NonFiniteFloat;
                        diagnostic = "CombatAction scalar contains NaN, Infinity, or out-of-range float.";
                        return false;
                    }

                    break;

                case NetPacketOpcode.ChatOrAdminText:
                    if (length < 2)
                    {
                        rejectReason = PacketRejectReason.InvalidPayloadSchema;
                        diagnostic = "ChatOrAdminText payload missing 2-byte length prefix.";
                        return false;
                    }

                    ushort textLen = ReadUInt16LE(buffer, offset);
                    if (textLen > MaxTextPayloadBytes || textLen != length - 2)
                    {
                        rejectReason = PacketRejectReason.InvalidPayloadSchema;
                        diagnostic = "ChatOrAdminText length prefix mismatch or exceeds 512 bytes.";
                        return false;
                    }

                    for (int i = 0; i < textLen; i++)
                    {
                        byte b = buffer[offset + 2 + i];
                        if (b == 0)
                        {
                            rejectReason = PacketRejectReason.InvalidPayloadSchema;
                            diagnostic = "ChatOrAdminText contains NUL byte.";
                            return false;
                        }
                    }

                    break;

                case NetPacketOpcode.SnapshotAck:
                    if (length != 8)
                    {
                        rejectReason = PacketRejectReason.InvalidPayloadSchema;
                        diagnostic = "SnapshotAck payload must be exactly 8 bytes.";
                        return false;
                    }

                    break;

                default:
                    rejectReason = PacketRejectReason.UnknownOpcode;
                    diagnostic = "Unknown packet opcode.";
                    return false;
            }

            rejectReason = PacketRejectReason.None;
            diagnostic = "OK";
            return true;
        }

        private static bool IsSafeFiniteFloat(float v)
        {
            if (float.IsNaN(v) || float.IsInfinity(v))
            {
                return false;
            }

            return v >= -MaxFiniteCoordinateMagnitude && v <= MaxFiniteCoordinateMagnitude;
        }

        private static ushort ReadUInt16LE(byte[] buffer, int offset)
        {
            return (ushort)(buffer[offset] | (buffer[offset + 1] << 8));
        }

        private static uint ReadUInt32LE(byte[] buffer, int offset)
        {
            return (uint)buffer[offset]
                | ((uint)buffer[offset + 1] << 8)
                | ((uint)buffer[offset + 2] << 16)
                | ((uint)buffer[offset + 3] << 24);
        }

        private static float ReadSingleLE(byte[] buffer, int offset)
        {
            if (BitConverter.IsLittleEndian)
            {
                return BitConverter.ToSingle(buffer, offset);
            }

            var reversed = new byte[4];
            reversed[0] = buffer[offset + 3];
            reversed[1] = buffer[offset + 2];
            reversed[2] = buffer[offset + 1];
            reversed[3] = buffer[offset];
            return BitConverter.ToSingle(reversed, 0);
        }

        private static void WriteUInt16LE(byte[] buffer, int offset, ushort value)
        {
            buffer[offset] = (byte)(value & 0xFF);
            buffer[offset + 1] = (byte)((value >> 8) & 0xFF);
        }

        private static void WriteUInt32LE(byte[] buffer, int offset, uint value)
        {
            buffer[offset] = (byte)(value & 0xFF);
            buffer[offset + 1] = (byte)((value >> 8) & 0xFF);
            buffer[offset + 2] = (byte)((value >> 16) & 0xFF);
            buffer[offset + 3] = (byte)((value >> 24) & 0xFF);
        }

        private static void WriteSingleLE(byte[] buffer, int offset, float value)
        {
            byte[] raw = BitConverter.GetBytes(value);
            if (BitConverter.IsLittleEndian)
            {
                buffer[offset] = raw[0];
                buffer[offset + 1] = raw[1];
                buffer[offset + 2] = raw[2];
                buffer[offset + 3] = raw[3];
            }
            else
            {
                buffer[offset] = raw[3];
                buffer[offset + 1] = raw[2];
                buffer[offset + 2] = raw[1];
                buffer[offset + 3] = raw[0];
            }
        }
    }

    /// <summary>
    /// Stateful per-peer Dedicated Server ingress guard providing fail-closed packet validation,
    /// sliding-window packet rate limiting, bandwidth capping, and replay flood protection (P6-08).
    /// </summary>
    /// <remarks>
    /// Pre: construct with a <see cref="PacketFuzzGuardConfig"/>.
    /// Post: <see cref="InspectIncoming"/> never throws unhandled exceptions for any peer id, timestamp, or byte array.
    /// Side effects: maintains per-peer rate, bandwidth, replay window, and counter state in memory.
    /// </remarks>
    public sealed class PacketFuzzGuard
    {
        private readonly struct PacketSample
        {
            public readonly long TimestampMs;
            public readonly int ByteCount;

            public PacketSample(long timestampMs, int byteCount)
            {
                TimestampMs = timestampMs;
                ByteCount = byteCount;
            }
        }

        private sealed class PeerState
        {
            public readonly Queue<PacketSample> Window = new Queue<PacketSample>();
            public long WindowBytes;
            public bool HasSequence;
            public uint HighestSequence;
            public ulong ReplayMask;
            public long AcceptedPackets;
            public long RejectedPackets;
            public long RejectedRateLimit;
            public long RejectedBandwidth;
            public long RejectedReplay;
            public long RejectedMalformed;
        }

        private readonly PacketFuzzGuardConfig _config;
        private readonly Dictionary<int, PeerState> _peers = new Dictionary<int, PeerState>();

        /// <summary>Creates a new ingress guard with the given limits.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: <see cref="Config"/> equals <paramref name="config"/>.
        /// Side effects: allocates internal peer state table.
        /// </remarks>
        public PacketFuzzGuard(PacketFuzzGuardConfig config)
        {
            _config = config;
        }

        /// <summary>Active guard configuration.</summary>
        public PacketFuzzGuardConfig Config => _config;

        /// <summary>Inspects an untrusted incoming packet for a peer against rate, bandwidth, wire-schema, and replay limits.</summary>
        /// <remarks>
        /// Pre: none (invalid peerId, null/malformed rawPacket, or non-monotonic timestamps are safely handled fail-closed).
        /// Post: returns Accepted iff all ingress protections pass; never throws unhandled exceptions.
        /// Side effects: updates per-peer rate window, replay bitmask, and inspection counters.
        /// </remarks>
        public PacketInspectResult InspectIncoming(int peerId, byte[] rawPacket, long nowMs)
        {
            if (peerId <= 0)
            {
                return PacketInspectResult.Rejected(PacketRejectReason.InvalidPeerId, "PeerId must be positive.");
            }

            PeerState state = GetOrCreatePeer(peerId);
            int packetBytes = rawPacket == null ? 0 : rawPacket.Length;

            PruneWindow(state, nowMs);

            if (state.Window.Count >= _config.MaxPacketsPerSecond)
            {
                state.RejectedPackets++;
                state.RejectedRateLimit++;
                return PacketInspectResult.Rejected(
                    PacketRejectReason.RateLimitExceeded,
                    "Peer exceeded maximum packets per window.");
            }

            if (state.WindowBytes + packetBytes > _config.MaxBytesPerSecond)
            {
                state.RejectedPackets++;
                state.RejectedBandwidth++;
                return PacketInspectResult.Rejected(
                    PacketRejectReason.BandwidthLimitExceeded,
                    "Peer exceeded maximum bytes per window.");
            }

            // Account ingress traffic before decoding so malformed packet floods still consume rate/bandwidth quota.
            state.Window.Enqueue(new PacketSample(nowMs, packetBytes));
            state.WindowBytes += packetBytes;

            if (!PacketWireCodec.TryDecodeAndValidate(
                    rawPacket,
                    _config.ExpectedProtocolVersion,
                    _config.MaxPacketBytes,
                    out DecodedPacketView decoded,
                    out PacketRejectReason decodeReject,
                    out string diagnostic))
            {
                state.RejectedPackets++;
                state.RejectedMalformed++;
                return PacketInspectResult.Rejected(decodeReject, diagnostic);
            }

            if (!TryAcceptSequence(state, decoded.Sequence))
            {
                state.RejectedPackets++;
                state.RejectedReplay++;
                return PacketInspectResult.Rejected(
                    PacketRejectReason.ReplayOrDuplicateSequence,
                    "Duplicate or stale packet sequence rejected.");
            }

            state.AcceptedPackets++;
            return PacketInspectResult.Accepted(in decoded);
        }

        /// <summary>Clears all rate, replay, and counter state for a disconnected peer.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: peer state is removed if present.
        /// Side effects: removes entry from internal peer table.
        /// </remarks>
        public bool ResetPeer(int peerId)
        {
            return _peers.Remove(peerId);
        }

        /// <summary>Returns a counter snapshot for <paramref name="peerId"/> (all zeros if peer has no recorded traffic).</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns immutable <see cref="PeerPacketGuardStats"/>.
        /// Side effects: none.
        /// </remarks>
        public PeerPacketGuardStats GetPeerStats(int peerId)
        {
            if (!_peers.TryGetValue(peerId, out PeerState state))
            {
                return default;
            }

            return new PeerPacketGuardStats(
                state.AcceptedPackets,
                state.RejectedPackets,
                state.RejectedRateLimit,
                state.RejectedBandwidth,
                state.RejectedReplay,
                state.RejectedMalformed);
        }

        private PeerState GetOrCreatePeer(int peerId)
        {
            if (!_peers.TryGetValue(peerId, out PeerState state))
            {
                state = new PeerState();
                _peers.Add(peerId, state);
            }

            return state;
        }

        private void PruneWindow(PeerState state, long nowMs)
        {
            long cutoff = nowMs - _config.RateWindowMs;
            while (state.Window.Count > 0)
            {
                PacketSample oldest = state.Window.Peek();
                if (oldest.TimestampMs <= cutoff)
                {
                    state.Window.Dequeue();
                    state.WindowBytes -= oldest.ByteCount;
                    if (state.WindowBytes < 0)
                    {
                        state.WindowBytes = 0;
                    }
                }
                else
                {
                    break;
                }
            }
        }

        private bool TryAcceptSequence(PeerState state, uint sequence)
        {
            if (!state.HasSequence)
            {
                state.HasSequence = true;
                state.HighestSequence = sequence;
                state.ReplayMask = 1UL;
                return true;
            }

            if (sequence == state.HighestSequence)
            {
                return false;
            }

            if (sequence > state.HighestSequence)
            {
                uint shift = sequence - state.HighestSequence;
                if (shift >= 64U)
                {
                    state.ReplayMask = 1UL;
                }
                else
                {
                    state.ReplayMask = (state.ReplayMask << (int)shift) | 1UL;
                }

                state.HighestSequence = sequence;
                return true;
            }

            uint delta = state.HighestSequence - sequence;
            if (delta >= (uint)_config.ReplayWindowSize)
            {
                return false;
            }

            ulong bit = 1UL << (int)delta;
            if ((state.ReplayMask & bit) != 0UL)
            {
                return false;
            }

            state.ReplayMask |= bit;
            return true;
        }
    }
}
