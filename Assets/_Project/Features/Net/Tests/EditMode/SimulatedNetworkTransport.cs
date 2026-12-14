using System;
using System.Collections.Generic;
using System.Text;
using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;

namespace Cosmimera.Net.Tests
{
    /// <summary>
    /// Deterministic 64-bit FNV-1a hasher for verifying host/client state convergence in pure C# simulation tests.
    /// </summary>
    /// <remarks>
    /// Pre: none.
    /// Post: produces cross-platform, deterministic 16-character lowercase hex FNV-1a 64-bit digests.
    /// Side effects: none.
    /// </remarks>
    public static class Fnv1a64Hasher
    {
        /// <summary>Standard 64-bit FNV-1a offset basis.</summary>
        public const ulong OffsetBasis = 14695981039346656037UL;

        /// <summary>Standard 64-bit FNV-1a prime.</summary>
        public const ulong Prime = 1099511628211UL;

        /// <summary>
        /// Incorporates a single byte into a running FNV-1a 64-bit hash accumulator.
        /// </summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns updated 64-bit FNV-1a hash value.
        /// Side effects: none.
        /// </remarks>
        public static ulong StepByte(ulong hash, byte value)
        {
            unchecked
            {
                return (hash ^ value) * Prime;
            }
        }

        /// <summary>
        /// Incorporates a 64-bit signed integer in little-endian byte order into a running FNV-1a hash.
        /// </summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns updated 64-bit FNV-1a hash value.
        /// Side effects: none.
        /// </remarks>
        public static ulong StepInt64(ulong hash, long value)
        {
            unchecked
            {
                ulong bits = (ulong)value;
                for (int i = 0; i < 8; i++)
                {
                    hash = StepByte(hash, (byte)(bits & 0xFFUL));
                    bits >>= 8;
                }
                return hash;
            }
        }

        /// <summary>
        /// Incorporates a UTF-8 string preceded by its length and a field delimiter into a running FNV-1a hash.
        /// </summary>
        /// <remarks>
        /// Pre: none (null text is treated identically to empty string with a distinct null marker).
        /// Post: returns updated 64-bit FNV-1a hash value.
        /// Side effects: none.
        /// </remarks>
        public static ulong StepString(ulong hash, string text)
        {
            if (text == null)
            {
                return StepByte(hash, 0xFF);
            }

            byte[] bytes = Encoding.UTF8.GetBytes(text);
            hash = StepInt64(hash, bytes.Length);
            for (int i = 0; i < bytes.Length; i++)
            {
                hash = StepByte(hash, bytes[i]);
            }
            return StepByte(hash, 0x1F);
        }

        /// <summary>
        /// Incorporates a raw byte buffer into a running FNV-1a 64-bit hash accumulator.
        /// </summary>
        /// <remarks>
        /// Pre: none (null buffer is treated as zero-length with a null marker).
        /// Post: returns updated 64-bit FNV-1a hash value.
        /// Side effects: none.
        /// </remarks>
        public static ulong StepBytes(ulong hash, byte[] data)
        {
            if (data == null)
            {
                return StepByte(hash, 0xFE);
            }

            hash = StepInt64(hash, data.Length);
            for (int i = 0; i < data.Length; i++)
            {
                hash = StepByte(hash, data[i]);
            }
            return hash;
        }

        /// <summary>
        /// Computes a 16-character lowercase hexadecimal FNV-1a 64-bit digest from UTF-8 text.
        /// </summary>
        /// <remarks>
        /// Pre: canonicalText must not be null.
        /// Post: returns a 16-character lowercase hex string representing the FNV-1a 64-bit hash.
        /// Side effects: none.
        /// </remarks>
        public static string ComputeHex(string canonicalText)
        {
            Contract.Requires(canonicalText != null, "canonicalText must not be null");
            ulong hash = OffsetBasis;
            byte[] bytes = Encoding.UTF8.GetBytes(canonicalText);
            for (int i = 0; i < bytes.Length; i++)
            {
                hash = StepByte(hash, bytes[i]);
            }
            return ToHex(hash);
        }

        /// <summary>
        /// Computes a 16-character lowercase hexadecimal FNV-1a 64-bit digest from raw bytes.
        /// </summary>
        /// <remarks>
        /// Pre: data must not be null.
        /// Post: returns a 16-character lowercase hex string representing the FNV-1a 64-bit hash.
        /// Side effects: none.
        /// </remarks>
        public static string ComputeHex(byte[] data)
        {
            Contract.Requires(data != null, "data must not be null");
            ulong hash = OffsetBasis;
            for (int i = 0; i < data.Length; i++)
            {
                hash = StepByte(hash, data[i]);
            }
            return ToHex(hash);
        }

        /// <summary>
        /// Formats a 64-bit FNV-1a accumulator as a 16-character lowercase hexadecimal string.
        /// </summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns 16-character lowercase hex string.
        /// Side effects: none.
        /// </remarks>
        public static string ToHex(ulong hash)
        {
            return hash.ToString("x16");
        }
    }

    /// <summary>
    /// Immutable configuration for <see cref="SimulatedNetworkTransport"/> deterministic network impairment modeling.
    /// </summary>
    /// <remarks>
    /// Pre: rttMs &gt;= 0, jitterMs &gt;= 0, dropRatePermille in [0, 1000], reorderRatePermille in [0, 1000], reorderExtraDelayMs &gt;= 0, maxInFlightPackets &gt; 0.
    /// Post: immutable configuration suitable for reproducible Pcg32-driven network simulation.
    /// Side effects: none.
    /// </remarks>
    public readonly struct SimulatedNetworkConfig
    {
        /// <summary>Default 100ms round-trip time (50ms one-way base latency).</summary>
        public const int DefaultStressRttMs = 100;

        /// <summary>Default symmetric one-way jitter in milliseconds.</summary>
        public const int DefaultStressJitterMs = 12;

        /// <summary>Default 5% packet loss rate expressed in permille (50 / 1000).</summary>
        public const int DefaultStressDropRatePermille = 50;

        /// <summary>Default 15% out-of-order delivery rate expressed in permille (150 / 1000).</summary>
        public const int DefaultStressReorderRatePermille = 150;

        /// <summary>Default additional delay applied to reordered packets in milliseconds.</summary>
        public const int DefaultStressReorderExtraDelayMs = 35;

        /// <summary>Default maximum in-flight packet capacity.</summary>
        public const int DefaultMaxInFlightPackets = 16384;

        /// <summary>
        /// Creates a validated deterministic network impairment configuration.
        /// </summary>
        /// <remarks>
        /// Pre: rttMs &gt;= 0, jitterMs &gt;= 0, dropRatePermille in [0, 1000], reorderRatePermille in [0, 1000], reorderExtraDelayMs &gt;= 0, maxInFlightPackets &gt; 0.
        /// Post: all properties reflect the validated impairment parameters.
        /// Side effects: none.
        /// </remarks>
        public SimulatedNetworkConfig(
            ulong seed,
            ulong stream = 1UL,
            int rttMs = DefaultStressRttMs,
            int jitterMs = DefaultStressJitterMs,
            int dropRatePermille = DefaultStressDropRatePermille,
            int reorderRatePermille = DefaultStressReorderRatePermille,
            int reorderExtraDelayMs = DefaultStressReorderExtraDelayMs,
            int maxInFlightPackets = DefaultMaxInFlightPackets)
        {
            Contract.Requires(rttMs >= 0, "rttMs must be >= 0");
            Contract.Requires(jitterMs >= 0, "jitterMs must be >= 0");
            Contract.Requires(dropRatePermille >= 0 && dropRatePermille <= 1000, "dropRatePermille must be in [0, 1000]");
            Contract.Requires(reorderRatePermille >= 0 && reorderRatePermille <= 1000, "reorderRatePermille must be in [0, 1000]");
            Contract.Requires(reorderExtraDelayMs >= 0, "reorderExtraDelayMs must be >= 0");
            Contract.Requires(maxInFlightPackets > 0, "maxInFlightPackets must be > 0");

            Seed = seed;
            Stream = stream;
            RttMs = rttMs;
            JitterMs = jitterMs;
            DropRatePermille = dropRatePermille;
            ReorderRatePermille = reorderRatePermille;
            ReorderExtraDelayMs = reorderExtraDelayMs;
            MaxInFlightPackets = maxInFlightPackets;
        }

        /// <summary>Fixed Pcg32 seed controlling drops, jitter, and reordering.</summary>
        public ulong Seed { get; }

        /// <summary>Fixed Pcg32 stream identifier.</summary>
        public ulong Stream { get; }

        /// <summary>Target round-trip time in milliseconds (one-way base latency is RttMs / 2).</summary>
        public int RttMs { get; }

        /// <summary>Base one-way latency in milliseconds (RttMs / 2).</summary>
        public int BaseOneWayMs => RttMs / 2;

        /// <summary>Maximum symmetric one-way jitter offset in milliseconds.</summary>
        public int JitterMs { get; }

        /// <summary>Packet drop probability in permille (0..1000; 50 = 5%).</summary>
        public int DropRatePermille { get; }

        /// <summary>Packet out-of-order delay injection probability in permille (0..1000).</summary>
        public int ReorderRatePermille { get; }

        /// <summary>Additional latency in milliseconds injected when a packet is selected for reordering.</summary>
        public int ReorderExtraDelayMs { get; }

        /// <summary>Maximum number of packets simultaneously permitted in flight.</summary>
        public int MaxInFlightPackets { get; }

        /// <summary>
        /// Creates the standard SM-20 stress profile: 100ms RTT, 12ms jitter, 5% packet loss, and 15% reordering.
        /// </summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns a valid <see cref="SimulatedNetworkConfig"/> pinned to the supplied seed.
        /// Side effects: none.
        /// </remarks>
        public static SimulatedNetworkConfig DefaultStress100Ms5Pct(ulong seed, ulong stream = 0x534D3230UL)
        {
            return new SimulatedNetworkConfig(
                seed: seed,
                stream: stream,
                rttMs: DefaultStressRttMs,
                jitterMs: DefaultStressJitterMs,
                dropRatePermille: DefaultStressDropRatePermille,
                reorderRatePermille: DefaultStressReorderRatePermille,
                reorderExtraDelayMs: DefaultStressReorderExtraDelayMs,
                maxInFlightPackets: DefaultMaxInFlightPackets);
        }
    }

    /// <summary>
    /// Immutable packet envelope delivered through <see cref="SimulatedNetworkTransport"/>.
    /// </summary>
    /// <remarks>
    /// Pre: deliverAtMs &gt;= sentAtMs and channelTag is non-null.
    /// Post: preserves sender, recipient, timing, sequence, and cloned byte payload without aliasing.
    /// Side effects: none.
    /// </remarks>
    public readonly struct SimulatedPacketEnvelope
    {
        /// <summary>
        /// Constructs an immutable simulated packet envelope.
        /// </summary>
        /// <remarks>
        /// Pre: channelTag must not be null and deliverAtMs &gt;= sentAtMs.
        /// Post: envelope fields are populated with the provided metadata and payload references.
        /// Side effects: none.
        /// </remarks>
        public SimulatedPacketEnvelope(
            long packetId,
            int fromPeerId,
            int toPeerId,
            string channelTag,
            long sequence,
            long sentAtMs,
            long deliverAtMs,
            bool wasReordered,
            int attemptNumber,
            byte[] payloadBytes,
            object payloadObject)
        {
            Contract.Requires(channelTag != null, "channelTag must not be null");
            Contract.Requires(deliverAtMs >= sentAtMs, "deliverAtMs must be >= sentAtMs");

            PacketId = packetId;
            FromPeerId = fromPeerId;
            ToPeerId = toPeerId;
            ChannelTag = channelTag;
            Sequence = sequence;
            SentAtMs = sentAtMs;
            DeliverAtMs = deliverAtMs;
            WasReordered = wasReordered;
            AttemptNumber = attemptNumber;
            PayloadBytes = payloadBytes;
            PayloadObject = payloadObject;
        }

        /// <summary>Monotonic transport-assigned packet identifier.</summary>
        public long PacketId { get; }

        /// <summary>Originating peer identifier (0 typically denotes host/server).</summary>
        public int FromPeerId { get; }

        /// <summary>Destination peer identifier.</summary>
        public int ToPeerId { get; }

        /// <summary>Logical channel or message type tag.</summary>
        public string ChannelTag { get; }

        /// <summary>Caller-assigned sequence number.</summary>
        public long Sequence { get; }

        /// <summary>Virtual clock timestamp in milliseconds when the packet was sent.</summary>
        public long SentAtMs { get; }

        /// <summary>Virtual clock timestamp in milliseconds when the packet becomes deliverable.</summary>
        public long DeliverAtMs { get; }

        /// <summary>Observed one-way transit latency in milliseconds.</summary>
        public long OneWayLatencyMs => DeliverAtMs - SentAtMs;

        /// <summary>Whether reorder delay injection was applied to this packet.</summary>
        public bool WasReordered { get; }

        /// <summary>1-based transmission attempt index (greater than 1 when retransmitted).</summary>
        public int AttemptNumber { get; }

        /// <summary>Optional raw byte payload.</summary>
        public byte[] PayloadBytes { get; }

        /// <summary>Optional managed message payload for pure-C# end-to-end simulation tests.</summary>
        public object PayloadObject { get; }
    }

    /// <summary>
    /// Immutable snapshot of packet counters and observed latency metrics from <see cref="SimulatedNetworkTransport"/>.
    /// </summary>
    /// <remarks>
    /// Pre: all counters &gt;= 0.
    /// Post: provides deterministic observability into simulated latency, jitter, drops, retransmissions, and reordering.
    /// Side effects: none.
    /// </remarks>
    public readonly struct SimulatedNetworkStats
    {
        /// <summary>
        /// Constructs an immutable statistics snapshot.
        /// </summary>
        /// <remarks>
        /// Pre: all count values &gt;= 0.
        /// Post: properties reflect the exact transport counters at snapshot time.
        /// Side effects: none.
        /// </remarks>
        public SimulatedNetworkStats(
            long totalSendAttempts,
            long totalEnqueued,
            long totalDelivered,
            long totalDropped,
            long totalReordered,
            long totalRetransmissions,
            int currentInFlight,
            long totalBytesSent,
            long totalBytesDelivered,
            long minObservedOneWayMs,
            long maxObservedOneWayMs)
        {
            Contract.Requires(totalSendAttempts >= 0, "totalSendAttempts must be >= 0");
            Contract.Requires(totalEnqueued >= 0, "totalEnqueued must be >= 0");
            Contract.Requires(totalDelivered >= 0, "totalDelivered must be >= 0");
            Contract.Requires(totalDropped >= 0, "totalDropped must be >= 0");
            Contract.Requires(totalReordered >= 0, "totalReordered must be >= 0");
            Contract.Requires(totalRetransmissions >= 0, "totalRetransmissions must be >= 0");
            Contract.Requires(currentInFlight >= 0, "currentInFlight must be >= 0");

            TotalSendAttempts = totalSendAttempts;
            TotalEnqueued = totalEnqueued;
            TotalDelivered = totalDelivered;
            TotalDropped = totalDropped;
            TotalReordered = totalReordered;
            TotalRetransmissions = totalRetransmissions;
            CurrentInFlight = currentInFlight;
            TotalBytesSent = totalBytesSent;
            TotalBytesDelivered = totalBytesDelivered;
            MinObservedOneWayMs = minObservedOneWayMs;
            MaxObservedOneWayMs = maxObservedOneWayMs;
        }

        /// <summary>Total send attempts including dropped initial transmissions and retransmissions.</summary>
        public long TotalSendAttempts { get; }

        /// <summary>Total packets accepted into the in-flight queue (not dropped).</summary>
        public long TotalEnqueued { get; }

        /// <summary>Total packets dequeued by destination peers.</summary>
        public long TotalDelivered { get; }

        /// <summary>Total transmission attempts deterministically dropped by the impairment model.</summary>
        public long TotalDropped { get; }

        /// <summary>Total enqueued packets that received reorder delay injection.</summary>
        public long TotalReordered { get; }

        /// <summary>Total ARQ retransmission attempts triggered by <see cref="SimulatedNetworkTransport.SendReliable"/>.</summary>
        public long TotalRetransmissions { get; }

        /// <summary>Packets currently in flight awaiting delivery.</summary>
        public int CurrentInFlight { get; }

        /// <summary>Total raw payload bytes submitted across all send attempts.</summary>
        public long TotalBytesSent { get; }

        /// <summary>Total raw payload bytes delivered to destination peers.</summary>
        public long TotalBytesDelivered { get; }

        /// <summary>Minimum observed one-way latency in milliseconds (0 if no packet enqueued yet).</summary>
        public long MinObservedOneWayMs { get; }

        /// <summary>Maximum observed one-way latency in milliseconds (0 if no packet enqueued yet).</summary>
        public long MaxObservedOneWayMs { get; }
    }

    /// <summary>
    /// Deterministic, zero-UnityEngine in-memory network transport simulator driven by fixed-seed <see cref="Pcg32"/>.
    /// Models configurable RTT (e.g. 100ms), symmetric jitter, permille packet loss (e.g. 5%), out-of-order delivery,
    /// ARQ-style reliable retransmission, and FNV-1a transcript hashing.
    /// </summary>
    /// <remarks>
    /// Pre: constructed with a valid <see cref="SimulatedNetworkConfig"/>.
    /// Post: advances deterministically via virtual clock ticks with zero wall-clock or UnityEngine dependencies.
    /// Side effects: mutates internal in-flight queues, Pcg32 state, virtual clock, and delivery statistics.
    /// </remarks>
    public sealed class SimulatedNetworkTransport
    {
        private readonly SimulatedNetworkConfig _config;
        private Pcg32 _rng;
        private readonly List<SimulatedPacketEnvelope> _inFlight = new List<SimulatedPacketEnvelope>();
        private long _nextPacketId = 1L;
        private long _totalSendAttempts;
        private long _totalEnqueued;
        private long _totalDelivered;
        private long _totalDropped;
        private long _totalReordered;
        private long _totalRetransmissions;
        private long _totalBytesSent;
        private long _totalBytesDelivered;
        private long _minObservedOneWayMs = long.MaxValue;
        private long _maxObservedOneWayMs;
        private ulong _transcriptHash = Fnv1a64Hasher.OffsetBasis;

        /// <summary>
        /// Initializes a new deterministic simulated network transport with the given configuration.
        /// </summary>
        /// <remarks>
        /// Pre: initialTimeMs &gt;= 0.
        /// Post: virtual clock starts at initialTimeMs and Pcg32 is seeded from config.Seed and config.Stream.
        /// Side effects: none beyond initializing instance state.
        /// </remarks>
        public SimulatedNetworkTransport(in SimulatedNetworkConfig config, long initialTimeMs = 0L)
        {
            Contract.Requires(initialTimeMs >= 0L, "initialTimeMs must be >= 0");
            _config = config;
            _rng = new Pcg32(config.Seed, config.Stream);
            CurrentTimeMs = initialTimeMs;
        }

        /// <summary>Immutable impairment configuration governing this transport instance.</summary>
        public SimulatedNetworkConfig Config => _config;

        /// <summary>Current virtual simulation timestamp in milliseconds.</summary>
        public long CurrentTimeMs { get; private set; }

        /// <summary>Number of packets currently queued in flight.</summary>
        public int InFlightCount => _inFlight.Count;

        /// <summary>
        /// Advances the virtual simulation clock by a non-negative millisecond delta.
        /// </summary>
        /// <remarks>
        /// Pre: deltaMs &gt;= 0.
        /// Post: CurrentTimeMs increases by deltaMs.
        /// Side effects: updates CurrentTimeMs.
        /// </remarks>
        public void AdvanceTime(long deltaMs)
        {
            Contract.Requires(deltaMs >= 0L, "deltaMs must be >= 0");
            CurrentTimeMs += deltaMs;
        }

        /// <summary>
        /// Advances the virtual simulation clock to a target timestamp greater than or equal to the current time.
        /// </summary>
        /// <remarks>
        /// Pre: targetTimeMs &gt;= CurrentTimeMs.
        /// Post: CurrentTimeMs equals targetTimeMs.
        /// Side effects: updates CurrentTimeMs.
        /// </remarks>
        public void AdvanceTo(long targetTimeMs)
        {
            Contract.Requires(targetTimeMs >= CurrentTimeMs, "targetTimeMs must be >= CurrentTimeMs");
            CurrentTimeMs = targetTimeMs;
        }

        /// <summary>
        /// Sends a single unreliable packet subject to deterministic latency, jitter, drop, and reorder simulation.
        /// </summary>
        /// <remarks>
        /// Pre: channelTag must be non-null and non-empty.
        /// Post: returns true if the packet survived drop rolls and was enqueued; false if deterministically dropped.
        /// Side effects: advances Pcg32, updates transport counters, and appends to the in-flight queue if not dropped.
        /// </remarks>
        public bool Send(
            int fromPeerId,
            int toPeerId,
            string channelTag,
            long sequence,
            byte[] payloadBytes = null,
            object payloadObject = null)
        {
            Contract.Requires(!string.IsNullOrEmpty(channelTag), "channelTag must be non-empty");
            return SendAttemptAt(fromPeerId, toPeerId, channelTag, sequence, CurrentTimeMs, 1, payloadBytes, payloadObject);
        }

        /// <summary>
        /// Sends a packet over the lossy channel with deterministic ARQ-style retransmission when attempts are dropped.
        /// </summary>
        /// <remarks>
        /// Pre: channelTag must be non-empty, retransmitIntervalMs &gt; 0, and maxRetries &gt;= 0.
        /// Post: returns true if the packet was enqueued within 1 + maxRetries attempts; every dropped attempt is recorded in TotalDropped and TotalRetransmissions.
        /// Side effects: advances Pcg32, updates send/drop/retransmit counters, and enqueues the surviving attempt with cumulative retry delay.
        /// </remarks>
        public bool SendReliable(
            int fromPeerId,
            int toPeerId,
            string channelTag,
            long sequence,
            byte[] payloadBytes = null,
            object payloadObject = null,
            int retransmitIntervalMs = 120,
            int maxRetries = 12)
        {
            Contract.Requires(!string.IsNullOrEmpty(channelTag), "channelTag must be non-empty");
            Contract.Requires(retransmitIntervalMs > 0, "retransmitIntervalMs must be > 0");
            Contract.Requires(maxRetries >= 0, "maxRetries must be >= 0");

            long attemptSentAtMs = CurrentTimeMs;
            for (int attempt = 1; attempt <= maxRetries + 1; attempt++)
            {
                if (attempt > 1)
                {
                    _totalRetransmissions++;
                    attemptSentAtMs += retransmitIntervalMs;
                }

                if (SendAttemptAt(fromPeerId, toPeerId, channelTag, sequence, attemptSentAtMs, attempt, payloadBytes, payloadObject))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Dequeues the earliest deliverable packet addressed to <paramref name="toPeerId"/> whose delivery timestamp is at or before <see cref="CurrentTimeMs"/>.
        /// </summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns true and populates envelope if a ready packet exists; returns false with default envelope otherwise.
        /// Side effects: removes the delivered packet from the in-flight queue and updates delivery counters and FNV-1a transcript hash.
        /// </remarks>
        public bool TryDequeue(int toPeerId, out SimulatedPacketEnvelope envelope)
        {
            int bestIndex = -1;
            long bestDeliverAt = long.MaxValue;
            long bestPacketId = long.MaxValue;

            for (int i = 0; i < _inFlight.Count; i++)
            {
                SimulatedPacketEnvelope candidate = _inFlight[i];
                if (candidate.ToPeerId != toPeerId || candidate.DeliverAtMs > CurrentTimeMs)
                {
                    continue;
                }

                if (candidate.DeliverAtMs < bestDeliverAt ||
                    (candidate.DeliverAtMs == bestDeliverAt && candidate.PacketId < bestPacketId))
                {
                    bestIndex = i;
                    bestDeliverAt = candidate.DeliverAtMs;
                    bestPacketId = candidate.PacketId;
                }
            }

            if (bestIndex < 0)
            {
                envelope = default;
                return false;
            }

            envelope = _inFlight[bestIndex];
            _inFlight.RemoveAt(bestIndex);
            RecordDelivery(in envelope);
            return true;
        }

        /// <summary>
        /// Drains all packets addressed to <paramref name="toPeerId"/> that are deliverable at or before <see cref="CurrentTimeMs"/> in deterministic delivery order.
        /// </summary>
        /// <remarks>
        /// Pre: destination must not be null.
        /// Post: appends all ready packets for toPeerId ordered by (DeliverAtMs, PacketId) and returns the count drained.
        /// Side effects: removes delivered packets from the in-flight queue, appends to destination, and updates delivery counters and transcript hash.
        /// </remarks>
        public int DrainDeliverable(int toPeerId, List<SimulatedPacketEnvelope> destination)
        {
            Contract.Requires(destination != null, "destination must not be null");

            int drained = 0;
            while (TryDequeue(toPeerId, out SimulatedPacketEnvelope env))
            {
                destination.Add(env);
                drained++;
            }

            return drained;
        }

        /// <summary>
        /// Computes the earliest scheduled delivery timestamp among all currently in-flight packets, or -1 if none are in flight.
        /// </summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns minimum DeliverAtMs across all in-flight packets, or -1 when InFlightCount == 0.
        /// Side effects: none.
        /// </remarks>
        public long PeekNextDeliveryTimeMs()
        {
            if (_inFlight.Count == 0)
            {
                return -1L;
            }

            long earliest = long.MaxValue;
            for (int i = 0; i < _inFlight.Count; i++)
            {
                if (_inFlight[i].DeliverAtMs < earliest)
                {
                    earliest = _inFlight[i].DeliverAtMs;
                }
            }

            return earliest;
        }

        /// <summary>
        /// Returns an immutable snapshot of current packet delivery, loss, reordering, and latency statistics.
        /// </summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns a consistent <see cref="SimulatedNetworkStats"/> snapshot.
        /// Side effects: none.
        /// </remarks>
        public SimulatedNetworkStats GetStats()
        {
            long minObserved = _totalEnqueued > 0 ? _minObservedOneWayMs : 0L;
            return new SimulatedNetworkStats(
                totalSendAttempts: _totalSendAttempts,
                totalEnqueued: _totalEnqueued,
                totalDelivered: _totalDelivered,
                totalDropped: _totalDropped,
                totalReordered: _totalReordered,
                totalRetransmissions: _totalRetransmissions,
                currentInFlight: _inFlight.Count,
                totalBytesSent: _totalBytesSent,
                totalBytesDelivered: _totalBytesDelivered,
                minObservedOneWayMs: minObserved,
                maxObservedOneWayMs: _maxObservedOneWayMs);
        }

        /// <summary>
        /// Returns the 64-bit FNV-1a hexadecimal digest of all packets delivered so far.
        /// </summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns 16-character lowercase hexadecimal FNV-1a digest.
        /// Side effects: none.
        /// </remarks>
        public string ComputeTranscriptHashFnv1a()
        {
            return Fnv1a64Hasher.ToHex(_transcriptHash);
        }

        private bool SendAttemptAt(
            int fromPeerId,
            int toPeerId,
            string channelTag,
            long sequence,
            long sentAtMs,
            int attemptNumber,
            byte[] payloadBytes,
            object payloadObject)
        {
            _totalSendAttempts++;
            int byteLen = payloadBytes != null ? payloadBytes.Length : 0;
            _totalBytesSent += byteLen;

            // Deterministic permille drop roll using Pcg32 [0, 1000).
            if (_config.DropRatePermille > 0)
            {
                uint dropRoll = _rng.NextUInt(1000U);
                if (dropRoll < (uint)_config.DropRatePermille)
                {
                    _totalDropped++;
                    return false;
                }
            }

            if (_inFlight.Count >= _config.MaxInFlightPackets)
            {
                _totalDropped++;
                return false;
            }

            int oneWayMs = _config.BaseOneWayMs;
            if (_config.JitterMs > 0)
            {
                int span = (_config.JitterMs * 2) + 1;
                int jitterOffset = _rng.NextInt(0, span) - _config.JitterMs;
                oneWayMs += jitterOffset;
                if (oneWayMs < 0)
                {
                    oneWayMs = 0;
                }
            }

            bool wasReordered = false;
            if (_config.ReorderRatePermille > 0 && _config.ReorderExtraDelayMs > 0)
            {
                uint reorderRoll = _rng.NextUInt(1000U);
                if (reorderRoll < (uint)_config.ReorderRatePermille)
                {
                    wasReordered = true;
                    _totalReordered++;
                    oneWayMs += 1 + (int)_rng.NextUInt((uint)_config.ReorderExtraDelayMs);
                }
            }

            byte[] clonedBytes = null;
            if (payloadBytes != null)
            {
                clonedBytes = new byte[payloadBytes.Length];
                Buffer.BlockCopy(payloadBytes, 0, clonedBytes, 0, payloadBytes.Length);
            }

            long deliverAtMs = sentAtMs + oneWayMs;
            SimulatedPacketEnvelope env = new SimulatedPacketEnvelope(
                packetId: _nextPacketId++,
                fromPeerId: fromPeerId,
                toPeerId: toPeerId,
                channelTag: channelTag,
                sequence: sequence,
                sentAtMs: sentAtMs,
                deliverAtMs: deliverAtMs,
                wasReordered: wasReordered,
                attemptNumber: attemptNumber,
                payloadBytes: clonedBytes,
                payloadObject: payloadObject);

            _inFlight.Add(env);
            _totalEnqueued++;
            if (oneWayMs < _minObservedOneWayMs)
            {
                _minObservedOneWayMs = oneWayMs;
            }
            if (oneWayMs > _maxObservedOneWayMs)
            {
                _maxObservedOneWayMs = oneWayMs;
            }

            return true;
        }

        private void RecordDelivery(in SimulatedPacketEnvelope envelope)
        {
            _totalDelivered++;
            if (envelope.PayloadBytes != null)
            {
                _totalBytesDelivered += envelope.PayloadBytes.Length;
            }

            _transcriptHash = Fnv1a64Hasher.StepInt64(_transcriptHash, envelope.PacketId);
            _transcriptHash = Fnv1a64Hasher.StepInt64(_transcriptHash, envelope.FromPeerId);
            _transcriptHash = Fnv1a64Hasher.StepInt64(_transcriptHash, envelope.ToPeerId);
            _transcriptHash = Fnv1a64Hasher.StepString(_transcriptHash, envelope.ChannelTag);
            _transcriptHash = Fnv1a64Hasher.StepInt64(_transcriptHash, envelope.Sequence);
            _transcriptHash = Fnv1a64Hasher.StepInt64(_transcriptHash, envelope.DeliverAtMs);
            _transcriptHash = Fnv1a64Hasher.StepBytes(_transcriptHash, envelope.PayloadBytes);
        }
    }
}
