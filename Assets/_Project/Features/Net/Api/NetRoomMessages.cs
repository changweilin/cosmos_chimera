using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Cosmimera.Core.Contracts;
using Cosmimera.Net.Api;
using Cosmimera.Net.Runtime.Model;

namespace Cosmimera.Net
{
    /// <summary>
    /// Integer-quantized player and active creature pose replicated across co-op peers (P6-04).
    /// </summary>
    /// <remarks>
    /// Pre: peerId &gt; 0; maxHp &gt; 0; hp in 0..maxHp; activeCreatureIndex in 0..5; rollCooldownPermille in 0..1000.
    /// Post: immutable snapshot with zero floating-point drift on the wire.
    /// Side effects: none.
    /// </remarks>
    public readonly struct NetPeerPoseSnapshot
    {
        /// <summary>Creates an integer-quantized peer pose snapshot.</summary>
        /// <remarks>
        /// Pre: peerId &gt; 0; maxHp &gt; 0; hp in 0..maxHp; activeCreatureIndex in 0..5; rollCooldownPermille in 0..1000.
        /// Post: properties initialized; yawMillideg normalized to [0, 360000).
        /// Side effects: none.
        /// </remarks>
        public NetPeerPoseSnapshot(
            int peerId,
            int posXMm,
            int posYMm,
            int posZMm,
            int yawMillideg,
            int activeCreatureIndex,
            int hp,
            int maxHp,
            int rollCooldownPermille,
            long tick)
        {
            Contract.Requires(peerId > 0, "peerId must be > 0");
            Contract.Requires(maxHp > 0, "maxHp must be > 0");
            Contract.Requires(hp >= 0 && hp <= maxHp, "hp must be in 0..maxHp");
            Contract.Requires(activeCreatureIndex >= 0 && activeCreatureIndex <= 5, "activeCreatureIndex must be in 0..5");
            Contract.Requires(rollCooldownPermille >= 0 && rollCooldownPermille <= 1000, "rollCooldownPermille must be in 0..1000");

            PeerId = peerId;
            PosXMm = posXMm;
            PosYMm = posYMm;
            PosZMm = posZMm;
            int y = yawMillideg % 360000;
            YawMillideg = y < 0 ? y + 360000 : y;
            ActiveCreatureIndex = activeCreatureIndex;
            Hp = hp;
            MaxHp = maxHp;
            RollCooldownPermille = rollCooldownPermille;
            Tick = tick;
        }

        /// <summary>Peer identifier (&gt; 0).</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public int PeerId { get; }

        /// <summary>World X coordinate in millimeters.</summary>
        /// <remarks>Pre: none. Post: integer mm. Side effects: none.</remarks>
        public int PosXMm { get; }

        /// <summary>World Y coordinate in millimeters.</summary>
        /// <remarks>Pre: none. Post: integer mm. Side effects: none.</remarks>
        public int PosYMm { get; }

        /// <summary>World Z coordinate in millimeters.</summary>
        /// <remarks>Pre: none. Post: integer mm. Side effects: none.</remarks>
        public int PosZMm { get; }

        /// <summary>Tangent-plane yaw in millidegrees [0, 360000).</summary>
        /// <remarks>Pre: none. Post: in 0..359999. Side effects: none.</remarks>
        public int YawMillideg { get; }

        /// <summary>Active party creature slot index (0..5).</summary>
        /// <remarks>Pre: none. Post: in 0..5. Side effects: none.</remarks>
        public int ActiveCreatureIndex { get; }

        /// <summary>Current HP.</summary>
        /// <remarks>Pre: none. Post: in 0..MaxHp. Side effects: none.</remarks>
        public int Hp { get; }

        /// <summary>Maximum HP.</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public int MaxHp { get; }

        /// <summary>Authoritative dodge-roll cooldown remaining in permille (0..1000).</summary>
        /// <remarks>Pre: none. Post: in 0..1000. Side effects: none.</remarks>
        public int RollCooldownPermille { get; }

        /// <summary>Simulation tick when captured.</summary>
        /// <remarks>Pre: none. Post: integer tick. Side effects: none.</remarks>
        public long Tick { get; }
    }

    /// <summary>
    /// Host-authoritative co-op battle summary snapshot replicated to clients (P6-04).
    /// </summary>
    /// <remarks>
    /// Pre: bossMaxHp &gt; 0; bossHp in 0..bossMaxHp; participantHps non-null.
    /// Post: immutable snapshot of boss HP, battle outcome flags, and per-peer HP.
    /// Side effects: allocates defensive array copy.
    /// </remarks>
    public sealed class NetCoopBattleSnapshot
    {
        private readonly (int PeerId, int Hp, int MaxHp)[] _participants;

        /// <summary>Creates a co-op battle snapshot.</summary>
        /// <remarks>
        /// Pre: bossMaxHp &gt; 0; bossHp in 0..bossMaxHp; serverTick &gt;= 0; participants non-null.
        /// Post: properties initialized with defensive copy.
        /// Side effects: allocates array copy.
        /// </remarks>
        public NetCoopBattleSnapshot(
            int serverTick,
            int bossHp,
            int bossMaxHp,
            bool isActive,
            bool isVictory,
            bool isPartyWiped,
            IReadOnlyList<(int PeerId, int Hp, int MaxHp)> participants)
        {
            Contract.Requires(serverTick >= 0, "serverTick must be >= 0");
            Contract.Requires(bossMaxHp > 0, "bossMaxHp must be > 0");
            Contract.Requires(bossHp >= 0 && bossHp <= bossMaxHp, "bossHp must be in 0..bossMaxHp");
            Contract.Requires(participants != null, "participants must not be null");

            ServerTick = serverTick;
            BossHp = bossHp;
            BossMaxHp = bossMaxHp;
            IsActive = isActive;
            IsVictory = isVictory;
            IsPartyWiped = isPartyWiped;
            _participants = new (int, int, int)[participants.Count];
            for (int i = 0; i < participants.Count; i++)
            {
                _participants[i] = participants[i];
            }
        }

        /// <summary>Authoritative server tick.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int ServerTick { get; }

        /// <summary>Authoritative boss HP.</summary>
        /// <remarks>Pre: none. Post: in 0..BossMaxHp. Side effects: none.</remarks>
        public int BossHp { get; }

        /// <summary>Authoritative boss max HP.</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public int BossMaxHp { get; }

        /// <summary>True while the co-op battle is ongoing.</summary>
        /// <remarks>Pre: none. Post: boolean flag. Side effects: none.</remarks>
        public bool IsActive { get; }

        /// <summary>True when the boss was defeated.</summary>
        /// <remarks>Pre: none. Post: boolean flag. Side effects: none.</remarks>
        public bool IsVictory { get; }

        /// <summary>True when all participants were downed.</summary>
        /// <remarks>Pre: none. Post: boolean flag. Side effects: none.</remarks>
        public bool IsPartyWiped { get; }

        /// <summary>Authoritative per-peer HP tuples.</summary>
        /// <remarks>Pre: none. Post: non-null read-only list. Side effects: none.</remarks>
        public IReadOnlyList<(int PeerId, int Hp, int MaxHp)> Participants => _participants;
    }

    /// <summary>
    /// Host-authoritative 4-player arena state snapshot replicated to clients (P6-05).
    /// </summary>
    /// <remarks>
    /// Pre: phase defined; currentRound &gt;= 1; participants non-null.
    /// Post: immutable snapshot of arena lifecycle phase, round, winner, and per-participant status/HP.
    /// Side effects: allocates defensive array copy.
    /// </remarks>
    public sealed class NetArenaStateSnapshot
    {
        private readonly (int ParticipantId, int TeamIndex, Arena4PParticipantStatus Status, int Hp, int MaxHp)[] _participants;

        /// <summary>Creates an arena state snapshot.</summary>
        /// <remarks>
        /// Pre: currentRound &gt;= 1; participants non-null.
        /// Post: properties initialized.
        /// Side effects: allocates array copy.
        /// </remarks>
        public NetArenaStateSnapshot(
            ArenaMatch4PPhase phase,
            int currentRound,
            int lastRoundWinningTeam,
            int winningTeam,
            IReadOnlyList<(int ParticipantId, int TeamIndex, Arena4PParticipantStatus Status, int Hp, int MaxHp)> participants)
        {
            Contract.Requires(currentRound >= 1, "currentRound must be >= 1");
            Contract.Requires(participants != null, "participants must not be null");

            Phase = phase;
            CurrentRound = currentRound;
            LastRoundWinningTeam = lastRoundWinningTeam;
            WinningTeam = winningTeam;
            _participants = new (int, int, Arena4PParticipantStatus, int, int)[participants.Count];
            for (int i = 0; i < participants.Count; i++)
            {
                _participants[i] = participants[i];
            }
        }

        /// <summary>Current 4P arena lifecycle phase.</summary>
        /// <remarks>Pre: none. Post: defined ArenaMatch4PPhase. Side effects: none.</remarks>
        public ArenaMatch4PPhase Phase { get; }

        /// <summary>1-based current round number.</summary>
        /// <remarks>Pre: none. Post: &gt;= 1. Side effects: none.</remarks>
        public int CurrentRound { get; }

        /// <summary>Winning team index of the most recent round, or -1 if none/draw.</summary>
        /// <remarks>Pre: none. Post: &gt;= -1. Side effects: none.</remarks>
        public int LastRoundWinningTeam { get; }

        /// <summary>Final match winning team index when Finished, or -1 otherwise/draw.</summary>
        /// <remarks>Pre: none. Post: &gt;= -1. Side effects: none.</remarks>
        public int WinningTeam { get; }

        /// <summary>Authoritative per-participant arena states.</summary>
        /// <remarks>Pre: none. Post: non-null read-only list. Side effects: none.</remarks>
        public IReadOnlyList<(int ParticipantId, int TeamIndex, Arena4PParticipantStatus Status, int Hp, int MaxHp)> Participants => _participants;
    }

    /// <summary>
    /// Pure wire codec for <see cref="ReconnectSyncPackage"/> and <see cref="ReconnectSnapshotDelta"/> over TCP frames (P6-07).
    /// </summary>
    /// <remarks>
    /// Pre: none.
    /// Post: fail-closed TryDecode never throws on malformed or truncated frames; round-trips exact state hashes.
    /// Side effects: none.
    /// </remarks>
    public static class NetRoomReconnectCodec
    {
        private const string PackagePrefix = "JIP_PKG\t";
        private const string DeltaPrefix = "JIP_DELTA\t";

        /// <summary>Encodes a <see cref="ReconnectSyncPackage"/> into a single line-safe TCP frame string.</summary>
        /// <remarks>
        /// Pre: package != null.
        /// Post: returned string starts with <c>JIP_PKG\t</c> and decodes cleanly via <see cref="TryDecodePackage"/>.
        /// Side effects: allocates StringBuilder/string.
        /// </remarks>
        public static string EncodePackage(ReconnectSyncPackage package)
        {
            Contract.Requires(package != null, "package must not be null");
            var sb = new StringBuilder(256);
            sb.Append(PackagePrefix)
                .Append((int)package.Mode).Append('\t')
                .Append(package.PlanetSeed.ToString(CultureInfo.InvariantCulture)).Append('\t')
                .Append(package.AuthoritativeSequence.ToString(CultureInfo.InvariantCulture)).Append('\t')
                .Append(package.AuthoritativeServerTick.ToString(CultureInfo.InvariantCulture)).Append('\t')
                .Append(Escape(package.AuthoritativeStateHash));

            if (package.Mode == ReconnectSyncMode.FullSnapshot && package.FullSnapshot != null)
            {
                JoinInProgressFullSnapshot snap = package.FullSnapshot;
                sb.Append('\t').Append(snap.SchemaVersion.ToString(CultureInfo.InvariantCulture))
                    .Append('\t').Append(EncodeStringList(snap.DestroyedObjectIds))
                    .Append('\t').Append(EncodeStringList(snap.HarvestedCropIds))
                    .Append('\t').Append(EncodeStringList(snap.HarvestedOreVeinIds))
                    .Append('\t').Append(EncodeWeatherList(snap.RegionWeatherOverrides))
                    .Append('\t').Append(EncodePeerList(snap.PeerStates));
            }
            else if (package.Mode == ReconnectSyncMode.DeltaCatchUp)
            {
                sb.Append('\t').Append(package.Deltas.Count.ToString(CultureInfo.InvariantCulture));
                for (int i = 0; i < package.Deltas.Count; i++)
                {
                    sb.Append('\t').Append(EncodeDeltaBody(package.Deltas[i]));
                }
            }

            return sb.ToString();
        }

        /// <summary>Attempts to decode a <c>JIP_PKG</c> wire frame into a <see cref="ReconnectSyncPackage"/> without throwing.</summary>
        /// <remarks>
        /// Pre: none (malformed frames return false).
        /// Post: returns true and non-null package iff structure and field bounds are valid.
        /// Side effects: none.
        /// </remarks>
        public static bool TryDecodePackage(string frame, out ReconnectSyncPackage package)
        {
            package = null;
            if (string.IsNullOrEmpty(frame) || !frame.StartsWith(PackagePrefix, StringComparison.Ordinal))
            {
                return false;
            }

            string[] p = frame.Split('\t');
            if (p.Length < 6) return false;
            if (!int.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int modeInt) ||
                !Enum.IsDefined(typeof(ReconnectSyncMode), modeInt) ||
                !ulong.TryParse(p[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong seed) ||
                !long.TryParse(p[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out long seq) || seq < 0 ||
                !long.TryParse(p[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out long tick) || tick < 0 ||
                string.IsNullOrWhiteSpace(p[5]))
            {
                return false;
            }

            var mode = (ReconnectSyncMode)modeInt;
            string hash = p[5].Trim();

            try
            {
                if (mode == ReconnectSyncMode.UpToDate)
                {
                    package = ReconnectSyncPackage.UpToDate(seed, seq, tick, hash);
                    return true;
                }

                if (mode == ReconnectSyncMode.FullSnapshot)
                {
                    if (p.Length != 12) return false;
                    if (!int.TryParse(p[6], NumberStyles.Integer, CultureInfo.InvariantCulture, out int schemaVer) || schemaVer <= 0)
                    {
                        return false;
                    }

                    if (!TryDecodeStringList(p[7], out List<string> destroyed) ||
                        !TryDecodeStringList(p[8], out List<string> crops) ||
                        !TryDecodeStringList(p[9], out List<string> ores) ||
                        !TryDecodeWeatherList(p[10], out List<RegionWeatherOverrideState> weather) ||
                        !TryDecodePeerList(p[11], out List<ReconnectPeerAuthoritativeState> peers))
                    {
                        return false;
                    }

                    var snap = new JoinInProgressFullSnapshot(schemaVer, seed, tick, seq, destroyed, crops, ores, weather, peers, hash);
                    package = ReconnectSyncPackage.Full(snap);
                    return true;
                }

                if (mode == ReconnectSyncMode.DeltaCatchUp)
                {
                    if (p.Length < 7) return false;
                    if (!int.TryParse(p[6], NumberStyles.Integer, CultureInfo.InvariantCulture, out int count) ||
                        count <= 0 || p.Length != 7 + count)
                    {
                        return false;
                    }

                    var deltas = new List<ReconnectSnapshotDelta>(count);
                    for (int i = 0; i < count; i++)
                    {
                        if (!TryDecodeDeltaBody(p[7 + i], out ReconnectSnapshotDelta d))
                        {
                            return false;
                        }

                        deltas.Add(d);
                    }

                    package = ReconnectSyncPackage.DeltaCatchUp(seed, seq, tick, hash, deltas);
                    return true;
                }

                return false;
            }
            catch
            {
                package = null;
                return false;
            }
        }

        /// <summary>Encodes a single <see cref="ReconnectSnapshotDelta"/> broadcast frame.</summary>
        /// <remarks>Pre: delta != null. Post: starts with <c>JIP_DELTA\t</c>. Side effects: allocates string.</remarks>
        public static string EncodeDeltaFrame(ReconnectSnapshotDelta delta)
        {
            Contract.Requires(delta != null, "delta must not be null");
            return DeltaPrefix + EncodeDeltaBody(delta);
        }

        /// <summary>Decodes a <c>JIP_DELTA</c> broadcast frame fail-closed.</summary>
        /// <remarks>Pre: none. Post: returns true iff valid delta. Side effects: none.</remarks>
        public static bool TryDecodeDeltaFrame(string frame, out ReconnectSnapshotDelta delta)
        {
            delta = null;
            if (string.IsNullOrEmpty(frame) || !frame.StartsWith(DeltaPrefix, StringComparison.Ordinal))
            {
                return false;
            }

            return TryDecodeDeltaBody(frame.Substring(DeltaPrefix.Length), out delta);
        }

        private static string EncodeDeltaBody(ReconnectSnapshotDelta d)
        {
            return string.Join("|",
                d.FromSequence.ToString(CultureInfo.InvariantCulture),
                d.SequenceNumber.ToString(CultureInfo.InvariantCulture),
                d.ServerTick.ToString(CultureInfo.InvariantCulture),
                EncodeStringList(d.AddedDestroyedObjectIds),
                EncodeStringList(d.AddedHarvestedCropIds),
                EncodeStringList(d.AddedHarvestedOreVeinIds),
                EncodeWeatherList(d.UpsertedWeatherOverrides),
                EncodeStringList(d.ClearedWeatherRegionIds),
                EncodePeerList(d.UpsertedPeerStates),
                EncodeIntList(d.RemovedPeerIds),
                Escape(d.ExpectedResultHash));
        }

        private static bool TryDecodeDeltaBody(string body, out ReconnectSnapshotDelta delta)
        {
            delta = null;
            if (string.IsNullOrEmpty(body)) return false;
            string[] f = body.Split('|');
            if (f.Length != 11) return false;
            if (!long.TryParse(f[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out long fromSeq) || fromSeq < 0 ||
                !long.TryParse(f[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out long seq) || seq != fromSeq + 1 ||
                !long.TryParse(f[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out long tick) || tick < 0 ||
                string.IsNullOrWhiteSpace(f[10]))
            {
                return false;
            }

            if (!TryDecodeStringList(f[3], out List<string> destroyed) ||
                !TryDecodeStringList(f[4], out List<string> crops) ||
                !TryDecodeStringList(f[5], out List<string> ores) ||
                !TryDecodeWeatherList(f[6], out List<RegionWeatherOverrideState> weather) ||
                !TryDecodeStringList(f[7], out List<string> clearedWeather) ||
                !TryDecodePeerList(f[8], out List<ReconnectPeerAuthoritativeState> peers) ||
                !TryDecodeIntList(f[9], out List<int> removedPeers))
            {
                return false;
            }

            try
            {
                delta = new ReconnectSnapshotDelta(
                    fromSeq, seq, tick, destroyed, crops, ores, weather, clearedWeather, peers, removedPeers, f[10]);
                return true;
            }
            catch
            {
                delta = null;
                return false;
            }
        }

        private static string EncodeStringList(IReadOnlyList<string> list)
        {
            if (list == null || list.Count == 0) return string.Empty;
            var sb = new StringBuilder();
            for (int i = 0; i < list.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(Escape(list[i]));
            }

            return sb.ToString();
        }

        private static bool TryDecodeStringList(string raw, out List<string> list)
        {
            list = new List<string>();
            if (string.IsNullOrEmpty(raw)) return true;
            string[] parts = raw.Split(',');
            for (int i = 0; i < parts.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(parts[i])) return false;
                list.Add(parts[i].Trim());
            }

            return true;
        }

        private static string EncodeIntList(IReadOnlyList<int> list)
        {
            if (list == null || list.Count == 0) return string.Empty;
            var sb = new StringBuilder();
            for (int i = 0; i < list.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(list[i].ToString(CultureInfo.InvariantCulture));
            }

            return sb.ToString();
        }

        private static bool TryDecodeIntList(string raw, out List<int> list)
        {
            list = new List<int>();
            if (string.IsNullOrEmpty(raw)) return true;
            string[] parts = raw.Split(',');
            for (int i = 0; i < parts.Length; i++)
            {
                if (!int.TryParse(parts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) || v <= 0)
                {
                    return false;
                }

                list.Add(v);
            }

            return true;
        }

        private static string EncodeWeatherList(IReadOnlyList<RegionWeatherOverrideState> list)
        {
            if (list == null || list.Count == 0) return string.Empty;
            var sb = new StringBuilder();
            for (int i = 0; i < list.Count; i++)
            {
                if (i > 0) sb.Append(';');
                RegionWeatherOverrideState w = list[i];
                sb.Append(Escape(w.RegionId)).Append(':')
                    .Append(Escape(w.WeatherKindId)).Append(':')
                    .Append(w.RemainingDurationTicks.ToString(CultureInfo.InvariantCulture)).Append(':')
                    .Append(w.CooldownRemainingTicks.ToString(CultureInfo.InvariantCulture)).Append(':')
                    .Append(w.SourcePeerId.ToString(CultureInfo.InvariantCulture));
            }

            return sb.ToString();
        }

        private static bool TryDecodeWeatherList(string raw, out List<RegionWeatherOverrideState> list)
        {
            list = new List<RegionWeatherOverrideState>();
            if (string.IsNullOrEmpty(raw)) return true;
            string[] items = raw.Split(';');
            for (int i = 0; i < items.Length; i++)
            {
                string[] f = items[i].Split(':');
                if (f.Length != 5 ||
                    string.IsNullOrWhiteSpace(f[0]) ||
                    string.IsNullOrWhiteSpace(f[1]) ||
                    !int.TryParse(f[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int dur) || dur < 0 ||
                    !int.TryParse(f[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int cd) || cd < 0 ||
                    !int.TryParse(f[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out int peer) || peer < 0)
                {
                    return false;
                }

                list.Add(new RegionWeatherOverrideState(f[0], f[1], dur, cd, peer));
            }

            return true;
        }

        private static string EncodePeerList(IReadOnlyList<ReconnectPeerAuthoritativeState> list)
        {
            if (list == null || list.Count == 0) return string.Empty;
            var sb = new StringBuilder();
            for (int i = 0; i < list.Count; i++)
            {
                if (i > 0) sb.Append(';');
                ReconnectPeerAuthoritativeState s = list[i];
                sb.Append(s.PeerId.ToString(CultureInfo.InvariantCulture)).Append(':')
                    .Append(s.RollCooldownRemainingTicks.ToString(CultureInfo.InvariantCulture)).Append(':')
                    .Append(s.RollCooldownMultiplierPermille.ToString(CultureInfo.InvariantCulture)).Append(':')
                    .Append(s.StealthSpeedMmPerSec.ToString(CultureInfo.InvariantCulture)).Append(':')
                    .Append(s.StealthSpeedThresholdMmPerSec.ToString(CultureInfo.InvariantCulture));
            }

            return sb.ToString();
        }

        private static bool TryDecodePeerList(string raw, out List<ReconnectPeerAuthoritativeState> list)
        {
            list = new List<ReconnectPeerAuthoritativeState>();
            if (string.IsNullOrEmpty(raw)) return true;
            string[] items = raw.Split(';');
            for (int i = 0; i < items.Length; i++)
            {
                string[] f = items[i].Split(':');
                if (f.Length != 5 ||
                    !int.TryParse(f[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int peerId) || peerId <= 0 ||
                    !int.TryParse(f[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int cdTicks) || cdTicks < 0 ||
                    !int.TryParse(f[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int mult) ||
                    mult < AuthoritativeCooldownPermille.MinMultiplierPermille ||
                    mult > AuthoritativeCooldownPermille.MaxMultiplierPermille ||
                    !int.TryParse(f[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int speed) || speed < 0 ||
                    !int.TryParse(f[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out int thresh) || thresh < 0)
                {
                    return false;
                }

                list.Add(new ReconnectPeerAuthoritativeState(peerId, cdTicks, mult, speed, thresh));
            }

            return true;
        }

        private static string Escape(string s) =>
            (s ?? string.Empty).Replace('\t', ' ').Replace('|', ' ').Replace(',', ' ').Replace(';', ' ').Replace(':', ' ');
    }
}
