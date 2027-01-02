using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using Cosmimera.Combat;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using Cosmimera.Net.Api;
using Cosmimera.Net.Runtime.Model;

namespace Cosmimera.Net
{
    /// <summary>
    /// Authoritative TCP room host supporting Listen Server (host plays as peer 1) and Headless Dedicated Server
    /// (P6-02..P6-08, ADR-0002). Validates handshake version/generator/data_hash/access control, enforces packet/bandwidth
    /// limits, and routes authoritative world-plan overrides, co-op combat, 4P arena PvP, and JIP reconnect snapshots.
    /// </summary>
    /// <remarks>
    /// Pre: constructed with valid room parameters; <see cref="Poll"/> called periodically.
    /// Post: enforces max 4 players, exact handshake match, and fail-closed frame bounds; <see cref="Dispose"/> closes all sockets.
    /// Side effects: binds a TCP listen socket and manages client connections.
    /// </remarks>
    public sealed class NetRoomHost : IDisposable
    {
        /// <summary>Default maximum allowed wire frame length in bytes (aligned with AuthoritativeWorldSyncCodec).</summary>
        /// <remarks>Pre: none. Post: constant == 65536. Side effects: none.</remarks>
        public const int DefaultMaxFrameBytes = 65536;

        private sealed class ClientSlot
        {
            public TcpClient Tcp;
            public NetworkStream Stream;
            public bool Handshaked;
            public NetPeerInfo Peer;
            public long RateWindowStartMs;
            public int WindowPackets;
            public int WindowBytes;
        }

        private readonly TcpListener _listener;
        private readonly List<ClientSlot> _clients = new List<ClientSlot>();
        private readonly List<NetPeerInfo> _peers = new List<NetPeerInfo>();
        private readonly Dictionary<int, NetPeerPoseSnapshot> _remotePoses = new Dictionary<int, NetPeerPoseSnapshot>();
        private readonly NetSessionRole _role;
        private readonly string _roomName;
        private readonly RoomGameMode _mode;
        private readonly string _planetTypeId;
        private ulong _planetSeed;
        private readonly int _maxPlayers;
        private readonly int _generatorVersion;
        private readonly string _dataHash;
        private int _nextPeerId;
        private bool _disposed;

        // P6-08 security & access control limits.
        private int _maxFrameBytes = DefaultMaxFrameBytes;
        private int _maxPacketsPerSecond = 240;
        private int _maxBytesPerSecond = 512 * 1024;
        private string _passwordHash = string.Empty;
        private Func<string, bool> _isBannedCheck;
        private Func<string, bool> _isWhitelistedCheck;

        // Attached pure C# authoritative engines (P6-03, P6-04, P6-05, P6-07, P3-62).
        private AuthoritativeWorldPlanHost _worldPlanHost;
        private CoopBattleAuthority _coopBattle;
        private ArenaMatch4P _arenaMatch;
        private ReconnectSnapshotHostStore _reconnectStore;
        private AuthoritativeDungeonSyncHost _dungeonSyncHost;

        /// <summary>Attached authoritative P3-62 dungeon sync host (null when detached).</summary>
        /// <remarks>Pre: none. Post: current reference or null. Side effects: none.</remarks>
        public AuthoritativeDungeonSyncHost DungeonSyncHost => _dungeonSyncHost;

        /// <summary>Creates and starts listening on <paramref name="port"/> (pass 0 for an ephemeral OS port).</summary>
        /// <remarks>
        /// Pre: role is ListenServer or DedicatedServer; roomName, planetTypeId, dataHash non-empty; port in 0..65535; maxPlayers in 1..4.
        /// Post: <see cref="BoundPort"/> &gt; 0; for ListenServer, host is peer 1.
        /// Side effects: starts a TCP listener socket.
        /// </remarks>
        public NetRoomHost(
            NetSessionRole role,
            string roomName,
            string hostPlayerName,
            int port,
            RoomGameMode mode,
            string planetTypeId,
            ulong planetSeed,
            int maxPlayers,
            int generatorVersion,
            string dataHash)
        {
            Contract.Requires(role == NetSessionRole.ListenServer || role == NetSessionRole.DedicatedServer,
                "host role must be ListenServer or DedicatedServer");
            Contract.Requires(!string.IsNullOrEmpty(roomName), "roomName must be non-empty");
            Contract.Requires(port >= 0 && port <= 65535, "port out of range");
            Contract.Requires(!string.IsNullOrEmpty(planetTypeId), "planetTypeId must be non-empty");
            Contract.Requires(maxPlayers >= 1 && maxPlayers <= NetRoomInfo.MaxSupportedPlayers, "maxPlayers must be 1..4");
            Contract.Requires(dataHash != null, "dataHash must not be null");

            _role = role;
            _roomName = roomName;
            _mode = mode;
            _planetTypeId = planetTypeId;
            _planetSeed = planetSeed;
            _maxPlayers = maxPlayers;
            _generatorVersion = generatorVersion;
            _dataHash = dataHash;
            _nextPeerId = 1;

            if (role == NetSessionRole.ListenServer)
            {
                _peers.Add(new NetPeerInfo(_nextPeerId++, string.IsNullOrWhiteSpace(hostPlayerName) ? "Host" : hostPlayerName, true));
            }

            _listener = new TcpListener(IPAddress.Any, port);
            _listener.Start();
            BoundPort = ((IPEndPoint)_listener.LocalEndpoint).Port;
        }

        /// <summary>Actual TCP port bound by this host.</summary>
        /// <remarks>Pre: none. Post: in 1..65535. Side effects: none.</remarks>
        public int BoundPort { get; }

        /// <summary>Current authoritative planet seed.</summary>
        /// <remarks>Pre: none. Post: current seed. Side effects: none.</remarks>
        public ulong PlanetSeed => _planetSeed;

        /// <summary>Whether the host has broadcast the start-run signal.</summary>
        /// <remarks>Pre: none. Post: true after <see cref="BroadcastLaunch"/>. Side effects: none.</remarks>
        public bool Launched { get; private set; }

        /// <summary>Current admitted peers (including host for ListenServer).</summary>
        /// <remarks>Pre: none. Post: count &lt;= maxPlayers. Side effects: none.</remarks>
        public IReadOnlyList<NetPeerInfo> Peers => _peers;

        /// <summary>Latest replicated poses received from connected peers keyed by peer id (P6-04).</summary>
        /// <remarks>Pre: none. Post: non-null dictionary. Side effects: none.</remarks>
        public IReadOnlyDictionary<int, NetPeerPoseSnapshot> RemotePoses => _remotePoses;

        /// <summary>Total count of peers dropped due to malformed/oversized frames or rate/bandwidth violations (P6-08).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int SecurityDroppedCount { get; private set; }

        /// <summary>Returns the first active non-loopback LAN IPv4 address for display, or <c>127.0.0.1</c> if unavailable.</summary>
        /// <remarks>Pre: none. Post: non-empty IPv4 string. Side effects: queries OS network interfaces.</remarks>
        public static string GetLocalLanIPv4Address()
        {
            try
            {
                NetworkInterface[] nics = NetworkInterface.GetAllNetworkInterfaces();
                for (int i = 0; i < nics.Length; i++)
                {
                    NetworkInterface nic = nics[i];
                    if (nic.OperationalStatus != OperationalStatus.Up ||
                        nic.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                    {
                        continue;
                    }

                    UnicastIPAddressInformationCollection addrs = nic.GetIPProperties().UnicastAddresses;
                    for (int a = 0; a < addrs.Count; a++)
                    {
                        IPAddress ip = addrs[a].Address;
                        if (ip.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(ip))
                        {
                            return ip.ToString();
                        }
                    }
                }
            }
            catch
            {
                // Fall back to loopback when network enumeration is unavailable.
            }

            return "127.0.0.1";
        }

        /// <summary>Configures fail-closed frame size, packet rate, and bandwidth limits per peer (P6-08).</summary>
        /// <remarks>
        /// Pre: maxFrameBytes in 64..65536; maxPacketsPerSecond &gt;= 1; maxBytesPerSecond &gt;= maxFrameBytes.
        /// Post: subsequent Poll calls enforce configured limits and drop offending peers.
        /// Side effects: updates host security limit fields.
        /// </remarks>
        public void ConfigureSecurityLimits(int maxFrameBytes, int maxPacketsPerSecond, int maxBytesPerSecond)
        {
            Contract.Requires(maxFrameBytes >= DedicatedServerConfig.MinMaxPacketBytes &&
                maxFrameBytes <= DedicatedServerConfig.MaxAllowedPacketBytes, "maxFrameBytes out of range");
            Contract.Requires(maxPacketsPerSecond >= 1, "maxPacketsPerSecond must be >= 1");
            Contract.Requires(maxBytesPerSecond >= maxFrameBytes, "maxBytesPerSecond must be >= maxFrameBytes");

            _maxFrameBytes = maxFrameBytes;
            _maxPacketsPerSecond = maxPacketsPerSecond;
            _maxBytesPerSecond = maxBytesPerSecond;
        }

        /// <summary>Configures optional password hash, ban predicate, and whitelist predicate checked during handshake (P6-08).</summary>
        /// <remarks>
        /// Pre: none (null/empty disables each check).
        /// Post: ValidateHandshake enforces password, ban, and whitelist checks.
        /// Side effects: stores access-control configuration.
        /// </remarks>
        public void ConfigureAccessControl(
            string passwordHash,
            Func<string, bool> isBannedCheck = null,
            Func<string, bool> isWhitelistedCheck = null)
        {
            _passwordHash = passwordHash ?? string.Empty;
            _isBannedCheck = isBannedCheck;
            _isWhitelistedCheck = isWhitelistedCheck;
        }

        /// <summary>Attaches an authoritative world-plan reconciler for P6-03 post-handshake hash verification.</summary>
        /// <remarks>Pre: none (null detaches). Post: host responds to WORLD_HASH frames with WORLD_SYNC. Side effects: stores reference.</remarks>
        public void AttachWorldPlanHost(AuthoritativeWorldPlanHost worldPlanHost) => _worldPlanHost = worldPlanHost;

        /// <summary>Attaches a host-authoritative co-op battle engine for P6-04 combat replication.</summary>
        /// <remarks>Pre: none (null detaches). Post: host routes COOP_CMD frames into battle. Side effects: stores reference.</remarks>
        public void AttachCoopBattle(CoopBattleAuthority battle) => _coopBattle = battle;

        /// <summary>Attaches a host-authoritative 4-player arena match for P6-05 PvP replication.</summary>
        /// <remarks>Pre: none (null detaches). Post: host routes ARENA_* frames into match. Side effects: stores reference.</remarks>
        public void AttachArenaMatch(ArenaMatch4P match) => _arenaMatch = match;

        /// <summary>Attaches a host-authoritative JIP/reconnect snapshot store for P6-07.</summary>
        /// <remarks>Pre: none (null detaches). Post: host answers JIP_REQ with full/delta packages. Side effects: stores reference.</remarks>
        public void AttachReconnectStore(ReconnectSnapshotHostStore store) => _reconnectStore = store;

        /// <summary>Attaches a host-authoritative dungeon sync engine for P3-62.</summary>
        /// <remarks>Pre: none (null detaches). Post: host routes DNG_* frames into dungeon sync host. Side effects: stores reference.</remarks>
        public void AttachDungeonSyncHost(AuthoritativeDungeonSyncHost dungeonSyncHost) => _dungeonSyncHost = dungeonSyncHost;

        /// <summary>Disconnects an admitted client peer by <paramref name="peerId"/> (P6-08 admin kick/ban).</summary>
        /// <remarks>
        /// Pre: peerId &gt; 0.
        /// Post: returns true iff a matching connected client was found and disconnected.
        /// Side effects: closes client socket and broadcasts updated roster.
        /// </remarks>
        public bool KickPeer(int peerId)
        {
            Contract.Requires(peerId > 0, "peerId must be > 0");
            for (int i = _clients.Count - 1; i >= 0; i--)
            {
                if (_clients[i].Handshaked && _clients[i].Peer.PeerId == peerId)
                {
                    RemoveClientAt(i);
                    return true;
                }
            }

            return false;
        }

        /// <summary>Updates the host's authoritative planet seed (e.g. via P6-08 admin seed command).</summary>
        /// <remarks>Pre: nextSeed &gt; 0. Post: PlanetSeed == nextSeed. Side effects: mutates PlanetSeed.</remarks>
        public void UpdatePlanetSeed(ulong nextSeed)
        {
            Contract.Requires(nextSeed > 0UL, "nextSeed must be > 0");
            _planetSeed = nextSeed;
        }

        /// <summary>Builds a current <see cref="NetRoomInfo"/> snapshot for LAN broadcasting or UI.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: allocates NetRoomInfo.</remarks>
        public NetRoomInfo BuildRoomInfo(string hostAddress = null) =>
            new NetRoomInfo(_roomName, string.IsNullOrWhiteSpace(hostAddress) ? GetLocalLanIPv4Address() : hostAddress,
                BoundPort, _mode, _planetTypeId, _planetSeed,
                _peers.Count, _maxPlayers, NetRoomInfo.CurrentProtocolVersion, _generatorVersion, _dataHash);

        /// <summary>Accepts pending TCP connections, enforces frame/rate guards, and processes client frames without blocking.</summary>
        /// <remarks>Pre: !disposed. Post: valid handshakes admitted, mismatches/abusers rejected and closed, gameplay frames routed. Side effects: network I/O.</remarks>
        public void Poll()
        {
            Contract.Requires(!_disposed, "NetRoomHost already disposed");
            long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

            while (_listener.Pending())
            {
                TcpClient tcp = _listener.AcceptTcpClient();
                tcp.NoDelay = true;
                _clients.Add(new ClientSlot { Tcp = tcp, Stream = tcp.GetStream(), RateWindowStartMs = nowMs });
            }

            for (int i = _clients.Count - 1; i >= 0; i--)
            {
                ClientSlot slot = _clients[i];
                if (!slot.Tcp.Connected)
                {
                    RemoveClientAt(i);
                    continue;
                }

                bool dropped = false;
                while (!dropped)
                {
                    NetFraming.ReadFrameStatus status = NetFraming.TryReadFrameChecked(slot.Stream, _maxFrameBytes, out string frame, out int rawBytes);
                    if (status == NetFraming.ReadFrameStatus.NoData)
                    {
                        break;
                    }

                    if (status == NetFraming.ReadFrameStatus.MalformedOrOversized)
                    {
                        SecurityDroppedCount++;
                        RemoveClientAt(i);
                        dropped = true;
                        break;
                    }

                    if (!CheckRateBudget(slot, rawBytes, nowMs))
                    {
                        SecurityDroppedCount++;
                        RemoveClientAt(i);
                        dropped = true;
                        break;
                    }

                    if (!slot.Handshaked)
                    {
                        if (!NetFraming.TryDecodeHandshakeRequest(frame, out HandshakeRequest req))
                        {
                            SendResponseAndClose(i, new HandshakeResponse(HandshakeRejectReason.InvalidRequest, 0, _mode, _planetTypeId, _planetSeed));
                            dropped = true;
                            break;
                        }

                        HandshakeRejectReason reject = ValidateHandshake(req);
                        if (reject != HandshakeRejectReason.None)
                        {
                            SendResponseAndClose(i, new HandshakeResponse(reject, 0, _mode, _planetTypeId, _planetSeed));
                            dropped = true;
                            break;
                        }

                        int peerId = _nextPeerId++;
                        string name = string.IsNullOrWhiteSpace(req.PlayerName) ? "Player " + peerId : req.PlayerName.Trim();
                        slot.Peer = new NetPeerInfo(peerId, name, false);
                        slot.Handshaked = true;
                        _peers.Add(slot.Peer);

                        var resp = new HandshakeResponse(HandshakeRejectReason.None, peerId, _mode, _planetTypeId, _planetSeed);
                        NetFraming.TryWriteFrame(slot.Stream, NetFraming.EncodeHandshakeResponse(resp));
                        BroadcastRoster();
                        continue;
                    }

                    HandleAuthenticatedFrame(slot, frame, nowMs);
                }
            }
        }

        /// <summary>Signals all connected peers to start the planet run.</summary>
        /// <remarks>Pre: !disposed. Post: <see cref="Launched"/> == true. Side effects: writes launch frames to all clients.</remarks>
        public void BroadcastLaunch()
        {
            Contract.Requires(!_disposed, "NetRoomHost already disposed");
            Launched = true;
            string frame = "LAUNCH\t" + _planetTypeId + "\t" + _planetSeed.ToString(CultureInfo.InvariantCulture);
            BroadcastRawFrame(frame, excludePeerId: -1);
        }

        /// <summary>Broadcasts a peer pose snapshot (e.g. listen-server host's own pose) to all clients (P6-04).</summary>
        /// <remarks>Pre: !disposed. Post: pose sent to all handshaked clients. Side effects: network I/O.</remarks>
        public void BroadcastPeerPose(in NetPeerPoseSnapshot pose)
        {
            Contract.Requires(!_disposed, "NetRoomHost already disposed");
            BroadcastRawFrame(NetFraming.EncodePose(pose), excludePeerId: pose.PeerId);
        }

        /// <summary>Broadcasts the current attached <see cref="CoopBattleAuthority"/> snapshot to all clients (P6-04).</summary>
        /// <remarks>Pre: !disposed; battle attached. Post: COOP_SNAP sent to all handshaked clients. Side effects: network I/O.</remarks>
        public void BroadcastCoopBattleState()
        {
            Contract.Requires(!_disposed, "NetRoomHost already disposed");
            if (_coopBattle == null) return;
            BroadcastRawFrame(NetFraming.EncodeCoopSnapshot(_coopBattle), excludePeerId: -1);
        }

        /// <summary>Broadcasts the current attached <see cref="ArenaMatch4P"/> state snapshot to all clients (P6-05).</summary>
        /// <remarks>Pre: !disposed; arena match attached. Post: ARENA_STATE sent to all handshaked clients. Side effects: network I/O.</remarks>
        public void BroadcastArenaState()
        {
            Contract.Requires(!_disposed, "NetRoomHost already disposed");
            if (_arenaMatch == null) return;
            BroadcastRawFrame(NetFraming.EncodeArenaState(_arenaMatch), excludePeerId: -1);
        }

        /// <summary>Broadcasts an incremental JIP/reconnect world delta to all connected clients (P6-07).</summary>
        /// <remarks>Pre: !disposed; delta != null. Post: JIP_DELTA sent to all handshaked clients. Side effects: network I/O.</remarks>
        public void BroadcastReconnectDelta(ReconnectSnapshotDelta delta)
        {
            Contract.Requires(!_disposed, "NetRoomHost already disposed");
            Contract.Requires(delta != null, "delta must not be null");
            BroadcastRawFrame(NetRoomReconnectCodec.EncodeDeltaFrame(delta), excludePeerId: -1);
        }

        /// <summary>Broadcasts a full authoritative P3-62 dungeon snapshot to all handshaked clients.</summary>
        /// <remarks>Pre: !disposed; snapshot != null. Post: DNG_SNAP sent to all handshaked clients. Side effects: network I/O.</remarks>
        public void BroadcastDungeonSnapshot(DungeonSyncSnapshot snapshot, bool isReload = false)
        {
            Contract.Requires(!_disposed, "NetRoomHost already disposed");
            Contract.Requires(snapshot != null, "snapshot must not be null");
            string b64 = Convert.ToBase64String(DungeonSyncDataRules.SerializeSnapshot(snapshot));
            BroadcastRawFrame("DNG_SNAP\t" + (isReload ? "1" : "0") + "\t" + b64, excludePeerId: -1);
        }

        /// <summary>Broadcasts an incremental P3-62 dungeon diff to all handshaked clients.</summary>
        /// <remarks>Pre: !disposed; diff != null. Post: DNG_DIFF sent to all handshaked clients. Side effects: network I/O.</remarks>
        public void BroadcastDungeonDiff(DungeonSyncDiff diff)
        {
            Contract.Requires(!_disposed, "NetRoomHost already disposed");
            Contract.Requires(diff != null, "diff must not be null");
            string b64 = Convert.ToBase64String(DungeonSyncDataRules.SerializeDiff(diff));
            BroadcastRawFrame("DNG_DIFF\t" + b64, excludePeerId: -1);
        }

        /// <summary>Restores a P3-62 pre-battle checkpoint on the attached host and broadcasts a reload snapshot.</summary>
        /// <remarks>
        /// Pre: !disposed; checkpointId, dungeonId, roomId non-empty.
        /// Post: returns InvalidPayload if no DungeonSyncHost is attached or checkpoint is missing; broadcasts reload snapshot iff Applied.
        /// Side effects: mutates DungeonSyncHost and sends DNG_SNAP reload frame to all clients.
        /// </remarks>
        public DungeonSyncApplyStatus RestoreAndBroadcastDungeonCheckpoint(
            string checkpointId,
            string dungeonId,
            string roomId,
            long reloadServerTick,
            long reloadServerTimeMs,
            out DungeonSyncSnapshot restored)
        {
            Contract.Requires(!_disposed, "NetRoomHost already disposed");
            restored = null;
            if (_dungeonSyncHost == null)
            {
                return DungeonSyncApplyStatus.InvalidPayload;
            }

            DungeonSyncApplyStatus status = _dungeonSyncHost.RestorePreBattleCheckpoint(
                checkpointId, dungeonId, roomId, reloadServerTick, reloadServerTimeMs, out restored);
            if (status == DungeonSyncApplyStatus.Applied)
            {
                BroadcastDungeonSnapshot(restored, isReload: true);
            }

            return status;
        }

        private void HandleAuthenticatedFrame(ClientSlot slot, string frame, long nowMs)
        {
            int senderPeerId = slot.Peer.PeerId;

            // P6-03: Client post-generation hash report -> selective authoritative override.
            if (frame.StartsWith("WORLD_HASH\t", StringComparison.Ordinal))
            {
                if (_worldPlanHost != null && NetFraming.TryDecodeWorldHash(frame, senderPeerId, out ClientWorldHashReport report))
                {
                    AuthoritativeWorldSyncPacket packet = _worldPlanHost.EvaluateClientHashes(report);
                    byte[] raw = AuthoritativeWorldSyncCodec.Encode(packet);
                    NetFraming.TryWriteFrame(slot.Stream, "WORLD_SYNC\t" + Convert.ToBase64String(raw));
                }

                return;
            }

            // P6-04: Peer pose update -> stamp sender peerId (anti-spoof) and relay.
            if (frame.StartsWith("POSE\t", StringComparison.Ordinal))
            {
                if (NetFraming.TryDecodePose(frame, out NetPeerPoseSnapshot pose) && pose.PeerId == senderPeerId)
                {
                    _remotePoses[senderPeerId] = pose;
                    BroadcastRawFrame(frame, excludePeerId: senderPeerId);
                }

                return;
            }

            // P6-04: Co-op combat command -> enforce sender peerId, clamp server tick advance, and submit to host authority.
            if (frame.StartsWith("COOP_CMD\t", StringComparison.Ordinal))
            {
                if (_coopBattle != null && NetFraming.TryDecodeCoopCommand(frame, out CoopCombatCommand cmd) &&
                    cmd.ActorPeerId == senderPeerId)
                {
                    _coopBattle.SubmitCommand(cmd);
                    if (cmd.ClientTick >= _coopBattle.CurrentServerTick)
                    {
                        int safeTick = Math.Min(cmd.ClientTick,
                            Math.Min(_coopBattle.CurrentServerTick + 1, CoopBattleAuthority.MaxSafeTick));
                        if (safeTick >= _coopBattle.CurrentServerTick)
                        {
                            _coopBattle.StepServerTick(safeTick);
                        }
                    }

                    BroadcastCoopBattleState();
                }

                return;
            }

            // P6-05: 4-player Arena PvP commands.
            if (frame.StartsWith("ARENA_READY\t", StringComparison.Ordinal))
            {
                if (_arenaMatch != null)
                {
                    bool ready = frame.EndsWith("\t1", StringComparison.Ordinal);
                    try
                    {
                        _arenaMatch.SetReady(senderPeerId, ready, nowMs);
                        BroadcastArenaState();
                    }
                    catch
                    {
                        // Ignore invalid phase/participant transitions fail-closed.
                    }
                }

                return;
            }

            if (string.Equals(frame, "ARENA_START", StringComparison.Ordinal))
            {
                if (_arenaMatch != null && _arenaMatch.Phase == ArenaMatch4PPhase.Ready)
                {
                    try
                    {
                        _arenaMatch.BeginCountdown(nowMs);
                        BroadcastArenaState();
                    }
                    catch
                    {
                        // Ignore if not ready.
                    }
                }

                return;
            }

            if (frame.StartsWith("ARENA_ATK\t", StringComparison.Ordinal))
            {
                if (_arenaMatch != null && NetFraming.TryDecodeArenaAttack(frame, out int targetPeerId, out int baseDamage))
                {
                    try
                    {
                        if (_arenaMatch.ApplyAttack(senderPeerId, targetPeerId, baseDamage, nowMs))
                        {
                            BroadcastArenaState();
                        }
                    }
                    catch
                    {
                        // Ignore out-of-phase or invalid target fail-closed.
                    }
                }

                return;
            }

            // P6-07: Join-in-Progress / Reconnect snapshot request.
            if (frame.StartsWith("JIP_REQ\t", StringComparison.Ordinal))
            {
                if (_reconnectStore != null && NetFraming.TryDecodeJipRequest(frame, out long lastSeq, out string lastHash))
                {
                    ReconnectSyncPackage pkg = _reconnectStore.BuildCatchUpPackage(lastSeq);
                    NetFraming.TryWriteFrame(slot.Stream, NetRoomReconnectCodec.EncodePackage(pkg));
                }

                return;
            }

            // P3-62: Authoritative dungeon sync catch-up request (late-join / reconnect).
            if (frame.StartsWith("DNG_REQ\t", StringComparison.Ordinal))
            {
                if (_dungeonSyncHost != null &&
                    NetFraming.TryDecodeDungeonSyncRequest(frame, out string dungeonId, out string roomId, out long lastSeq, out string lastHash) &&
                    _dungeonSyncHost.BuildCatchUpResponse(
                        dungeonId, roomId, lastSeq, lastHash,
                        out DungeonSyncCatchUpMode mode,
                        out DungeonSyncSnapshot fullSnapshot,
                        out IReadOnlyList<DungeonSyncDiff> catchUpDiffs,
                        out DungeonSyncDiff peerReconcileDiff))
                {
                    if (peerReconcileDiff != null)
                    {
                        string reconcileB64 = Convert.ToBase64String(DungeonSyncDataRules.SerializeDiff(peerReconcileDiff));
                        BroadcastRawFrame("DNG_DIFF\t" + reconcileB64, excludePeerId: senderPeerId);
                    }

                    if (mode == DungeonSyncCatchUpMode.UpToDate && fullSnapshot != null)
                    {
                        NetFraming.TryWriteFrame(slot.Stream,
                            "DNG_ACK\t" + NetFraming.SanitizeToken(fullSnapshot.DungeonId) + "\t" +
                            NetFraming.SanitizeToken(fullSnapshot.RoomId) + "\t" +
                            fullSnapshot.Sequence.ToString(CultureInfo.InvariantCulture) + "\t" +
                            fullSnapshot.StateHash);
                    }
                    else if (mode == DungeonSyncCatchUpMode.FullSnapshot && fullSnapshot != null)
                    {
                        string b64 = Convert.ToBase64String(DungeonSyncDataRules.SerializeSnapshot(fullSnapshot));
                        NetFraming.TryWriteFrame(slot.Stream, "DNG_SNAP\t0\t" + b64);
                    }
                    else if (mode == DungeonSyncCatchUpMode.DeltaCatchUp)
                    {
                        for (int i = 0; i < catchUpDiffs.Count; i++)
                        {
                            string b64 = Convert.ToBase64String(DungeonSyncDataRules.SerializeDiff(catchUpDiffs[i]));
                            NetFraming.TryWriteFrame(slot.Stream, "DNG_DIFF\t" + b64);
                        }
                    }
                }

                return;
            }

            // P3-62: Authoritative destructible command with permanent-block prevention.
            if (frame.StartsWith("DNG_CMD_DESTROY\t", StringComparison.Ordinal))
            {
                if (_dungeonSyncHost != null &&
                    NetFraming.TryDecodeDungeonDestroyCommand(frame, out string dungeonId, out string roomId,
                        out string elementId, out bool isPermanentBlocker, out bool replacesWithOpenPassage))
                {
                    DungeonSyncApplyStatus status = _dungeonSyncHost.TrySetDestructibleState(
                        dungeonId, roomId, elementId, true, isPermanentBlocker, replacesWithOpenPassage,
                        out DungeonSyncDiff diff, out _);
                    if (status == DungeonSyncApplyStatus.Applied && diff != null)
                    {
                        BroadcastDungeonDiff(diff);
                    }
                    else if (status != DungeonSyncApplyStatus.AlreadyAppliedIdempotent)
                    {
                        NetFraming.TryWriteFrame(slot.Stream,
                            "DNG_REJECT\t" + NetFraming.SanitizeToken(dungeonId) + "\t" +
                            NetFraming.SanitizeToken(roomId) + "\t" +
                            ((int)status).ToString(CultureInfo.InvariantCulture) + "\t" +
                            NetFraming.SanitizeToken(elementId));
                    }
                }

                return;
            }

            // P3-62: Authoritative dungeon switch/mechanism toggle command.
            if (frame.StartsWith("DNG_CMD_SWITCH\t", StringComparison.Ordinal))
            {
                if (_dungeonSyncHost != null &&
                    NetFraming.TryDecodeDungeonSwitchCommand(frame, out string dungeonId, out string roomId,
                        out string switchId, out bool isActivated, out bool isPowered))
                {
                    DungeonSyncApplyStatus status = _dungeonSyncHost.TrySetSwitchState(
                        dungeonId, roomId, switchId, isActivated, isPowered, out DungeonSyncDiff diff, out _);
                    if (status == DungeonSyncApplyStatus.Applied && diff != null)
                    {
                        BroadcastDungeonDiff(diff);
                    }
                    else if (status != DungeonSyncApplyStatus.AlreadyAppliedIdempotent)
                    {
                        NetFraming.TryWriteFrame(slot.Stream,
                            "DNG_REJECT\t" + NetFraming.SanitizeToken(dungeonId) + "\t" +
                            NetFraming.SanitizeToken(roomId) + "\t" +
                            ((int)status).ToString(CultureInfo.InvariantCulture) + "\t" +
                            NetFraming.SanitizeToken(switchId));
                    }
                }
            }
        }

        private bool CheckRateBudget(ClientSlot slot, int rawBytes, long nowMs)
        {
            if (nowMs - slot.RateWindowStartMs >= 1000L)
            {
                slot.RateWindowStartMs = nowMs;
                slot.WindowPackets = 0;
                slot.WindowBytes = 0;
            }

            slot.WindowPackets++;
            slot.WindowBytes += rawBytes;
            return slot.WindowPackets <= _maxPacketsPerSecond && slot.WindowBytes <= _maxBytesPerSecond;
        }

        private HandshakeRejectReason ValidateHandshake(in HandshakeRequest req)
        {
            if (req.ProtocolVersion != NetRoomInfo.CurrentProtocolVersion)
            {
                return HandshakeRejectReason.ProtocolMismatch;
            }

            if (req.GeneratorVersion != _generatorVersion)
            {
                return HandshakeRejectReason.GeneratorVersionMismatch;
            }

            if (!string.Equals(req.DataHash, _dataHash, StringComparison.Ordinal))
            {
                return HandshakeRejectReason.DataHashMismatch;
            }

            if (!string.IsNullOrEmpty(_passwordHash) &&
                !DedicatedServerConfigParser.VerifySaltedSha256Password(_passwordHash, req.Password ?? string.Empty))
            {
                return HandshakeRejectReason.InvalidPassword;
            }

            string accountKey = (req.PlayerName ?? string.Empty).Trim();
            if (_isBannedCheck != null && _isBannedCheck(accountKey))
            {
                return HandshakeRejectReason.Banned;
            }

            if (_isWhitelistedCheck != null && !_isWhitelistedCheck(accountKey))
            {
                return HandshakeRejectReason.NotWhitelisted;
            }

            if (_peers.Count >= _maxPlayers)
            {
                return HandshakeRejectReason.RoomFull;
            }

            return HandshakeRejectReason.None;
        }

        private void BroadcastRoster()
        {
            var sb = new StringBuilder("ROSTER");
            for (int i = 0; i < _peers.Count; i++)
            {
                NetPeerInfo p = _peers[i];
                sb.Append('\t').Append(p.PeerId).Append(':').Append(p.IsHost ? '1' : '0').Append(':')
                    .Append(p.PlayerName.Replace('\t', ' ').Replace(':', ' '));
            }

            BroadcastRawFrame(sb.ToString(), excludePeerId: -1);
        }

        private void BroadcastRawFrame(string frame, int excludePeerId)
        {
            for (int i = 0; i < _clients.Count; i++)
            {
                if (_clients[i].Handshaked && _clients[i].Peer.PeerId != excludePeerId)
                {
                    NetFraming.TryWriteFrame(_clients[i].Stream, frame);
                }
            }
        }

        private void SendResponseAndClose(int index, in HandshakeResponse resp)
        {
            ClientSlot slot = _clients[index];
            NetFraming.TryWriteFrame(slot.Stream, NetFraming.EncodeHandshakeResponse(resp));
            RemoveClientAt(index);
        }

        private void RemoveClientAt(int index)
        {
            ClientSlot slot = _clients[index];
            int disconnectedPeerId = slot.Handshaked ? slot.Peer.PeerId : -1;
            if (slot.Handshaked)
            {
                _remotePoses.Remove(disconnectedPeerId);
                for (int p = _peers.Count - 1; p >= 0; p--)
                {
                    if (_peers[p].PeerId == disconnectedPeerId)
                    {
                        _peers.RemoveAt(p);
                        break;
                    }
                }
            }

            try { slot.Tcp.Close(); } catch { }
            _clients.RemoveAt(index);
            if (slot.Handshaked)
            {
                if (_coopBattle != null && disconnectedPeerId > 0 && _coopBattle.HasParticipant(disconnectedPeerId))
                {
                    _coopBattle.SetParticipantConnected(disconnectedPeerId, false);
                    BroadcastCoopBattleState();
                }
                BroadcastRoster();
            }
        }

        /// <summary>Stops listening and disconnects all clients.</summary>
        /// <remarks>Pre: none. Post: idempotent. Side effects: closes TCP sockets.</remarks>
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            for (int i = _clients.Count - 1; i >= 0; i--)
            {
                try { _clients[i].Tcp.Close(); } catch { }
            }

            _clients.Clear();
            try { _listener.Stop(); } catch { }
        }
    }

    /// <summary>TCP room client connecting directly to a LAN listen server or dedicated server (P6-02..P6-08).</summary>
    /// <remarks>
    /// Pre: constructed via <see cref="TryConnect"/>; <see cref="Poll"/> called periodically.
    /// Post: exposes handshake result, room roster, launch signal, world sync, co-op/arena states, and JIP snapshots; <see cref="Dispose"/> closes socket.
    /// Side effects: opens a TCP connection.
    /// </remarks>
    public sealed class NetRoomClient : IDisposable
    {
        private const int MaxFrameBytes = NetRoomHost.DefaultMaxFrameBytes;

        private readonly TcpClient _tcp;
        private readonly NetworkStream _stream;
        private readonly List<NetPeerInfo> _peers = new List<NetPeerInfo>();
        private readonly Dictionary<int, NetPeerPoseSnapshot> _remotePoses = new Dictionary<int, NetPeerPoseSnapshot>();
        private bool _disposed;

        private NetRoomClient(TcpClient tcp)
        {
            _tcp = tcp;
            _stream = tcp.GetStream();
        }

        /// <summary>True once the host has replied to the handshake.</summary>
        public bool HandshakeCompleted { get; private set; }

        /// <summary>Host handshake response (valid once <see cref="HandshakeCompleted"/> is true).</summary>
        public HandshakeResponse Handshake { get; private set; }

        /// <summary>True once the host broadcasts launch.</summary>
        public bool LaunchReceived { get; private set; }

        /// <summary>Planet type id received in the LAUNCH frame (falls back to Handshake.PlanetTypeId).</summary>
        public string LaunchPlanetTypeId { get; private set; } = string.Empty;

        /// <summary>Planet seed received in the LAUNCH frame (falls back to Handshake.PlanetSeed).</summary>
        public ulong LaunchPlanetSeed { get; private set; }

        /// <summary>Current peer roster received from the host.</summary>
        public IReadOnlyList<NetPeerInfo> Peers => _peers;

        /// <summary>Latest replicated poses of other peers keyed by peer id (P6-04).</summary>
        public IReadOnlyDictionary<int, NetPeerPoseSnapshot> RemotePoses => _remotePoses;

        /// <summary>Latest authoritative world-sync packet received from the host (P6-03).</summary>
        public AuthoritativeWorldSyncPacket LastWorldSyncPacket { get; private set; }

        /// <summary>Latest co-op battle snapshot received from the host (P6-04).</summary>
        public NetCoopBattleSnapshot LastCoopSnapshot { get; private set; }

        /// <summary>Latest 4-player arena state snapshot received from the host (P6-05).</summary>
        public NetArenaStateSnapshot LastArenaState { get; private set; }

        /// <summary>Latest JIP/reconnect full or delta catch-up package received from the host (P6-07).</summary>
        public ReconnectSyncPackage LastReconnectPackage { get; private set; }

        /// <summary>Latest incremental JIP/reconnect delta broadcast received from the host (P6-07).</summary>
        public ReconnectSnapshotDelta LastReconnectDelta { get; private set; }

        /// <summary>Latest P3-62 dungeon snapshot received from the host.</summary>
        public DungeonSyncSnapshot LastDungeonSnapshot { get; private set; }

        /// <summary>True if <see cref="LastDungeonSnapshot"/> came from a pre-battle checkpoint reload.</summary>
        public bool LastDungeonSnapshotWasReload { get; private set; }

        /// <summary>Latest P3-62 incremental dungeon diff received from the host.</summary>
        public DungeonSyncDiff LastDungeonDiff { get; private set; }

        /// <summary>Latest P3-62 dungeon mutation rejection status received from the host.</summary>
        public DungeonSyncApplyStatus LastDungeonRejectStatus { get; private set; }

        /// <summary>Target element or switch id of the latest P3-62 dungeon rejection.</summary>
        public string LastDungeonRejectTargetId { get; private set; } = string.Empty;

        /// <summary>Last sequence acknowledged up-to-date by a DNG_ACK frame (-1 if none).</summary>
        public long LastDungeonAckSequence { get; private set; } = -1L;

        /// <summary>Raised when an authoritative world-sync packet arrives (P6-03).</summary>
        public event Action<AuthoritativeWorldSyncPacket> WorldSyncReceived;

        /// <summary>Raised when a co-op battle snapshot arrives (P6-04).</summary>
        public event Action<NetCoopBattleSnapshot> CoopSnapshotReceived;

        /// <summary>Raised when an arena state snapshot arrives (P6-05).</summary>
        public event Action<NetArenaStateSnapshot> ArenaStateReceived;

        /// <summary>Raised when a JIP/reconnect package arrives (P6-07).</summary>
        public event Action<ReconnectSyncPackage> ReconnectPackageReceived;

        /// <summary>Raised when an incremental JIP/reconnect delta arrives (P6-07).</summary>
        public event Action<ReconnectSnapshotDelta> ReconnectDeltaReceived;

        /// <summary>Raised when a P3-62 full dungeon snapshot arrives (args: snapshot, isReload).</summary>
        public event Action<DungeonSyncSnapshot, bool> DungeonSnapshotReceived;

        /// <summary>Raised when a P3-62 incremental dungeon diff arrives.</summary>
        public event Action<DungeonSyncDiff> DungeonDiffReceived;

        /// <summary>Raised when the host acknowledges a room is already up-to-date (args: dungeonId, roomId, seq, hash).</summary>
        public event Action<string, string, long, string> DungeonSyncVerifiedUpToDate;

        /// <summary>Raised when the host rejects a P3-62 mutation command (args: dungeonId, roomId, status, targetId).</summary>
        public event Action<string, string, DungeonSyncApplyStatus, string> DungeonMutationRejected;

        /// <summary>Whether the underlying TCP socket is still open and accepted.</summary>
        public bool IsConnected => !_disposed && _tcp.Connected && (!HandshakeCompleted || Handshake.Accepted);

        /// <summary>Connects directly to <paramref name="host"/>:<paramref name="port"/> and sends <paramref name="request"/>.</summary>
        /// <remarks>
        /// Pre: host non-empty; port in 1..65535; timeoutMs &gt; 0.
        /// Post: returns true and a live client on TCP connect; false with error message on failure.
        /// Side effects: network I/O.
        /// </remarks>
        public static bool TryConnect(string host, int port, in HandshakeRequest request, out NetRoomClient client,
            out string error, int timeoutMs = 3000)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(host), "host must be non-empty");
            Contract.Requires(port >= 1 && port <= 65535, "port must be 1..65535");
            Contract.Requires(timeoutMs > 0, "timeoutMs must be > 0");
            client = null;
            error = string.Empty;
            var tcp = new TcpClient();
            try
            {
                tcp.NoDelay = true;
                IAsyncResult ar = tcp.BeginConnect(host.Trim(), port, null, null);
                if (!ar.AsyncWaitHandle.WaitOne(timeoutMs))
                {
                    tcp.Close();
                    error = "Connection timed out";
                    return false;
                }

                tcp.EndConnect(ar);
                client = new NetRoomClient(tcp);
                if (!NetFraming.TryWriteFrame(client._stream, NetFraming.EncodeHandshakeRequest(request)))
                {
                    client.Dispose();
                    client = null;
                    error = "Failed to send handshake";
                    return false;
                }

                return true;
            }
            catch (Exception ex)
            {
                try { tcp.Close(); } catch { }
                error = ex.Message;
                return false;
            }
        }

        /// <summary>Sends this client's post-generation world hashes to the host for P6-03 reconciliation.</summary>
        /// <remarks>Pre: !disposed; epoch &gt; 0; generatorVersion &gt; 0. Post: returns true iff written. Side effects: TCP write.</remarks>
        public bool SendWorldHashReport(ulong epoch, int generatorVersion, ulong planDiscreteHash, ulong settlementLayoutHash)
        {
            Contract.Requires(!_disposed, "NetRoomClient already disposed");
            Contract.Requires(epoch > 0UL, "epoch must be > 0");
            Contract.Requires(generatorVersion > 0, "generatorVersion must be > 0");
            string frame = string.Join("\t",
                "WORLD_HASH",
                epoch.ToString(CultureInfo.InvariantCulture),
                generatorVersion.ToString(CultureInfo.InvariantCulture),
                planDiscreteHash.ToString(CultureInfo.InvariantCulture),
                settlementLayoutHash.ToString(CultureInfo.InvariantCulture));
            return NetFraming.TryWriteFrame(_stream, frame);
        }

        /// <summary>Sends this client's quantized pose snapshot to the host for co-op relay (P6-04).</summary>
        /// <remarks>Pre: !disposed. Post: returns true iff written. Side effects: TCP write.</remarks>
        public bool SendPeerPose(in NetPeerPoseSnapshot pose)
        {
            Contract.Requires(!_disposed, "NetRoomClient already disposed");
            return NetFraming.TryWriteFrame(_stream, NetFraming.EncodePose(pose));
        }

        /// <summary>Sends an authoritative co-op combat command to the host (P6-04).</summary>
        /// <remarks>Pre: !disposed. Post: returns true iff written. Side effects: TCP write.</remarks>
        public bool SendCoopCommand(in CoopCombatCommand command)
        {
            Contract.Requires(!_disposed, "NetRoomClient already disposed");
            return NetFraming.TryWriteFrame(_stream, NetFraming.EncodeCoopCommand(command));
        }

        /// <summary>Sends arena ready toggle to the host (P6-05).</summary>
        /// <remarks>Pre: !disposed. Post: returns true iff written. Side effects: TCP write.</remarks>
        public bool SendArenaReady(bool ready)
        {
            Contract.Requires(!_disposed, "NetRoomClient already disposed");
            return NetFraming.TryWriteFrame(_stream, ready ? "ARENA_READY\t1" : "ARENA_READY\t0");
        }

        /// <summary>Requests arena countdown start when all 4 participants are ready (P6-05).</summary>
        /// <remarks>Pre: !disposed. Post: returns true iff written. Side effects: TCP write.</remarks>
        public bool SendArenaStart()
        {
            Contract.Requires(!_disposed, "NetRoomClient already disposed");
            return NetFraming.TryWriteFrame(_stream, "ARENA_START");
        }

        /// <summary>Sends an arena attack command against <paramref name="targetPeerId"/> (P6-05).</summary>
        /// <remarks>Pre: !disposed; targetPeerId &gt; 0; baseDamage &gt; 0. Post: returns true iff written. Side effects: TCP write.</remarks>
        public bool SendArenaAttack(int targetPeerId, int baseDamage)
        {
            Contract.Requires(!_disposed, "NetRoomClient already disposed");
            Contract.Requires(targetPeerId > 0, "targetPeerId must be > 0");
            Contract.Requires(baseDamage > 0, "baseDamage must be > 0");
            return NetFraming.TryWriteFrame(_stream,
                "ARENA_ATK\t" + targetPeerId.ToString(CultureInfo.InvariantCulture) + "\t" +
                baseDamage.ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>Requests a Join-in-Progress or Reconnect world-state snapshot/delta catch-up from the host (P6-07).</summary>
        /// <remarks>Pre: !disposed; lastKnownSequence &gt;= -1. Post: returns true iff written. Side effects: TCP write.</remarks>
        public bool SendReconnectSyncRequest(long lastKnownSequence, string lastKnownStateHash = "")
        {
            Contract.Requires(!_disposed, "NetRoomClient already disposed");
            Contract.Requires(lastKnownSequence >= -1L, "lastKnownSequence must be >= -1");
            string safeHash = (lastKnownStateHash ?? string.Empty).Replace('\t', ' ');
            return NetFraming.TryWriteFrame(_stream,
                "JIP_REQ\t" + lastKnownSequence.ToString(CultureInfo.InvariantCulture) + "\t" + safeHash);
        }

        /// <summary>Requests authoritative P3-62 dungeon room catch-up (late-join / reconnect).</summary>
        /// <remarks>Pre: !disposed; dungeonId and roomId non-empty; lastKnownSequence &gt;= -1. Post: returns true iff written. Side effects: TCP write.</remarks>
        public bool SendDungeonSyncRequest(string dungeonId, string roomId, long lastKnownSequence = -1L, string lastKnownStateHash = "")
        {
            Contract.Requires(!_disposed, "NetRoomClient already disposed");
            Contract.Requires(!string.IsNullOrWhiteSpace(dungeonId), "dungeonId is required");
            Contract.Requires(!string.IsNullOrWhiteSpace(roomId), "roomId is required");
            Contract.Requires(lastKnownSequence >= -1L, "lastKnownSequence must be >= -1");
            return NetFraming.TryWriteFrame(_stream,
                "DNG_REQ\t" + NetFraming.SanitizeToken(dungeonId) + "\t" +
                NetFraming.SanitizeToken(roomId) + "\t" +
                lastKnownSequence.ToString(CultureInfo.InvariantCulture) + "\t" +
                NetFraming.SanitizeToken(lastKnownStateHash));
        }

        /// <summary>Requests authoritative destruction of a dungeon element (P3-62).</summary>
        /// <remarks>Pre: !disposed; dungeonId, roomId, elementId non-empty. Post: returns true iff written. Side effects: TCP write.</remarks>
        public bool SendDungeonDestroyCommand(
            string dungeonId,
            string roomId,
            string elementId,
            bool isPermanentBlocker = false,
            bool replacesWithOpenPassage = false)
        {
            Contract.Requires(!_disposed, "NetRoomClient already disposed");
            Contract.Requires(!string.IsNullOrWhiteSpace(dungeonId), "dungeonId is required");
            Contract.Requires(!string.IsNullOrWhiteSpace(roomId), "roomId is required");
            Contract.Requires(!string.IsNullOrWhiteSpace(elementId), "elementId is required");
            return NetFraming.TryWriteFrame(_stream,
                "DNG_CMD_DESTROY\t" + NetFraming.SanitizeToken(dungeonId) + "\t" +
                NetFraming.SanitizeToken(roomId) + "\t" +
                NetFraming.SanitizeToken(elementId) + "\t" +
                (isPermanentBlocker ? "1" : "0") + "\t" +
                (replacesWithOpenPassage ? "1" : "0"));
        }

        /// <summary>Requests authoritative toggle of a dungeon switch/mechanism (P3-62).</summary>
        /// <remarks>Pre: !disposed; dungeonId, roomId, switchId non-empty. Post: returns true iff written. Side effects: TCP write.</remarks>
        public bool SendDungeonSwitchCommand(
            string dungeonId,
            string roomId,
            string switchId,
            bool isActivated,
            bool isPowered = true)
        {
            Contract.Requires(!_disposed, "NetRoomClient already disposed");
            Contract.Requires(!string.IsNullOrWhiteSpace(dungeonId), "dungeonId is required");
            Contract.Requires(!string.IsNullOrWhiteSpace(roomId), "roomId is required");
            Contract.Requires(!string.IsNullOrWhiteSpace(switchId), "switchId is required");
            return NetFraming.TryWriteFrame(_stream,
                "DNG_CMD_SWITCH\t" + NetFraming.SanitizeToken(dungeonId) + "\t" +
                NetFraming.SanitizeToken(roomId) + "\t" +
                NetFraming.SanitizeToken(switchId) + "\t" +
                (isActivated ? "1" : "0") + "\t" +
                (isPowered ? "1" : "0"));
        }

        /// <summary>Drains incoming frames from the host (handshake, roster, launch, world sync, co-op, arena, JIP).</summary>
        /// <remarks>Pre: !disposed. Post: updates replicated state properties and invokes events. Side effects: reads TCP stream.</remarks>
        public void Poll()
        {
            Contract.Requires(!_disposed, "NetRoomClient already disposed");
            while (NetFraming.TryReadFrame(_stream, MaxFrameBytes, out string frame))
            {
                if (!HandshakeCompleted && NetFraming.TryDecodeHandshakeResponse(frame, out HandshakeResponse resp))
                {
                    Handshake = resp;
                    HandshakeCompleted = true;
                    LaunchPlanetTypeId = resp.PlanetTypeId;
                    LaunchPlanetSeed = resp.PlanetSeed;
                    continue;
                }

                if (frame.StartsWith("ROSTER", StringComparison.Ordinal))
                {
                    _peers.Clear();
                    string[] parts = frame.Split('\t');
                    for (int i = 1; i < parts.Length; i++)
                    {
                        string[] fields = parts[i].Split(':');
                        if (fields.Length >= 3 && int.TryParse(fields[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int id) && id > 0)
                        {
                            _peers.Add(new NetPeerInfo(id, fields[2], fields[1] == "1"));
                        }
                    }
                }
                else if (frame.StartsWith("LAUNCH\t", StringComparison.Ordinal))
                {
                    string[] p = frame.Split('\t');
                    if (p.Length >= 3 && ulong.TryParse(p[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong seed))
                    {
                        LaunchPlanetTypeId = p[1];
                        LaunchPlanetSeed = seed;
                    }

                    LaunchReceived = true;
                }
                else if (frame.StartsWith("WORLD_SYNC\t", StringComparison.Ordinal))
                {
                    string b64 = frame.Substring("WORLD_SYNC\t".Length);
                    try
                    {
                        byte[] raw = Convert.FromBase64String(b64);
                        if (AuthoritativeWorldSyncCodec.TryDecode(raw, out AuthoritativeWorldSyncPacket pkt))
                        {
                            LastWorldSyncPacket = pkt;
                            WorldSyncReceived?.Invoke(pkt);
                        }
                    }
                    catch
                    {
                        // Fail-closed: ignore corrupt world sync frame.
                    }
                }
                else if (frame.StartsWith("POSE\t", StringComparison.Ordinal))
                {
                    if (NetFraming.TryDecodePose(frame, out NetPeerPoseSnapshot pose))
                    {
                        _remotePoses[pose.PeerId] = pose;
                    }
                }
                else if (frame.StartsWith("COOP_SNAP\t", StringComparison.Ordinal))
                {
                    if (NetFraming.TryDecodeCoopSnapshot(frame, out NetCoopBattleSnapshot snap))
                    {
                        LastCoopSnapshot = snap;
                        CoopSnapshotReceived?.Invoke(snap);
                    }
                }
                else if (frame.StartsWith("ARENA_STATE\t", StringComparison.Ordinal))
                {
                    if (NetFraming.TryDecodeArenaState(frame, out NetArenaStateSnapshot arenaSnap))
                    {
                        LastArenaState = arenaSnap;
                        ArenaStateReceived?.Invoke(arenaSnap);
                    }
                }
                else if (frame.StartsWith("JIP_PKG\t", StringComparison.Ordinal))
                {
                    if (NetRoomReconnectCodec.TryDecodePackage(frame, out ReconnectSyncPackage pkg))
                    {
                        LastReconnectPackage = pkg;
                        ReconnectPackageReceived?.Invoke(pkg);
                    }
                }
                else if (frame.StartsWith("JIP_DELTA\t", StringComparison.Ordinal))
                {
                    if (NetRoomReconnectCodec.TryDecodeDeltaFrame(frame, out ReconnectSnapshotDelta delta))
                    {
                        LastReconnectDelta = delta;
                        ReconnectDeltaReceived?.Invoke(delta);
                    }
                }
                else if (frame.StartsWith("DNG_SNAP\t", StringComparison.Ordinal))
                {
                    string[] p = frame.Split('\t');
                    if (p.Length == 3 && (p[1] == "0" || p[1] == "1"))
                    {
                        bool isReload = p[1] == "1";
                        try
                        {
                            byte[] raw = Convert.FromBase64String(p[2]);
                            if (DungeonSyncDataRules.DeserializeSnapshot(raw, DungeonSyncDataRules.CodecVersion, out DungeonSyncSnapshot snap) ==
                                DungeonSyncApplyStatus.Applied)
                            {
                                LastDungeonSnapshot = snap;
                                LastDungeonSnapshotWasReload = isReload;
                                DungeonSnapshotReceived?.Invoke(snap, isReload);
                            }
                        }
                        catch
                        {
                            // Fail-closed: ignore corrupt dungeon snapshot frame.
                        }
                    }
                }
                else if (frame.StartsWith("DNG_DIFF\t", StringComparison.Ordinal))
                {
                    string b64 = frame.Substring("DNG_DIFF\t".Length);
                    try
                    {
                        byte[] raw = Convert.FromBase64String(b64);
                        if (DungeonSyncDataRules.DeserializeDiff(raw, DungeonSyncDataRules.CodecVersion, out DungeonSyncDiff diff) ==
                            DungeonSyncApplyStatus.Applied)
                        {
                            LastDungeonDiff = diff;
                            DungeonDiffReceived?.Invoke(diff);
                        }
                    }
                    catch
                    {
                        // Fail-closed: ignore corrupt dungeon diff frame.
                    }
                }
                else if (frame.StartsWith("DNG_ACK\t", StringComparison.Ordinal))
                {
                    if (NetFraming.TryDecodeDungeonAck(frame, out string dungeonId, out string roomId, out long seq, out string hash))
                    {
                        LastDungeonAckSequence = seq;
                        DungeonSyncVerifiedUpToDate?.Invoke(dungeonId, roomId, seq, hash);
                    }
                }
                else if (frame.StartsWith("DNG_REJECT\t", StringComparison.Ordinal))
                {
                    if (NetFraming.TryDecodeDungeonReject(frame, out string dungeonId, out string roomId, out DungeonSyncApplyStatus status, out string targetId))
                    {
                        LastDungeonRejectStatus = status;
                        LastDungeonRejectTargetId = targetId;
                        DungeonMutationRejected?.Invoke(dungeonId, roomId, status, targetId);
                    }
                }
            }
        }

        /// <summary>Closes the TCP connection.</summary>
        /// <remarks>Pre: none. Post: idempotent. Side effects: releases OS socket.</remarks>
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try { _tcp.Close(); } catch { }
        }
    }

    internal static class NetFraming
    {
        public enum ReadFrameStatus
        {
            NoData = 0,
            Ok = 1,
            MalformedOrOversized = 2,
        }

        public static bool TryWriteFrame(NetworkStream stream, string payload)
        {
            try
            {
                byte[] body = Encoding.UTF8.GetBytes(payload);
                byte[] header = new byte[4];
                int len = body.Length;
                header[0] = (byte)(len & 0xFF);
                header[1] = (byte)((len >> 8) & 0xFF);
                header[2] = (byte)((len >> 16) & 0xFF);
                header[3] = (byte)((len >> 24) & 0xFF);
                stream.Write(header, 0, 4);
                stream.Write(body, 0, len);
                stream.Flush();
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static bool TryReadFrame(NetworkStream stream, int maxBytes, out string payload)
        {
            return TryReadFrameChecked(stream, maxBytes, out payload, out _) == ReadFrameStatus.Ok;
        }

        public static ReadFrameStatus TryReadFrameChecked(NetworkStream stream, int maxBytes, out string payload, out int rawBytes)
        {
            payload = null;
            rawBytes = 0;
            try
            {
                if (!stream.DataAvailable)
                {
                    return ReadFrameStatus.NoData;
                }

                byte[] header = new byte[4];
                if (!ReadExact(stream, header, 4))
                {
                    return ReadFrameStatus.MalformedOrOversized;
                }

                int len = header[0] | (header[1] << 8) | (header[2] << 16) | (header[3] << 24);
                if (len <= 0 || len > maxBytes)
                {
                    return ReadFrameStatus.MalformedOrOversized;
                }

                byte[] body = new byte[len];
                if (!ReadExact(stream, body, len))
                {
                    return ReadFrameStatus.MalformedOrOversized;
                }

                rawBytes = 4 + len;
                payload = Encoding.UTF8.GetString(body);
                return ReadFrameStatus.Ok;
            }
            catch
            {
                return ReadFrameStatus.MalformedOrOversized;
            }
        }

        private static bool ReadExact(NetworkStream stream, byte[] buf, int count)
        {
            int read = 0;
            while (read < count)
            {
                int n = stream.Read(buf, read, count - read);
                if (n <= 0) return false;
                read += n;
            }

            return true;
        }

        public static string EncodeHandshakeRequest(in HandshakeRequest req) =>
            string.Join("\t",
                "HS_REQ",
                req.ProtocolVersion.ToString(CultureInfo.InvariantCulture),
                req.GeneratorVersion.ToString(CultureInfo.InvariantCulture),
                (req.DataHash ?? string.Empty).Replace('\t', ' '),
                (req.PlayerName ?? string.Empty).Replace('\t', ' '),
                (req.Password ?? string.Empty).Replace('\t', ' '));

        public static bool TryDecodeHandshakeRequest(string frame, out HandshakeRequest req)
        {
            req = default;
            if (string.IsNullOrEmpty(frame)) return false;
            string[] p = frame.Split('\t');
            if ((p.Length != 5 && p.Length != 6) || p[0] != "HS_REQ") return false;
            if (!int.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int proto) ||
                !int.TryParse(p[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int gen))
            {
                return false;
            }

            string password = p.Length == 6 ? p[5] : string.Empty;
            req = new HandshakeRequest(p[4], proto, gen, p[3], password);
            return true;
        }

        public static string EncodeHandshakeResponse(in HandshakeResponse resp) =>
            string.Join("\t",
                "HS_RES",
                ((int)resp.RejectReason).ToString(CultureInfo.InvariantCulture),
                resp.AssignedPeerId.ToString(CultureInfo.InvariantCulture),
                ((int)resp.Mode).ToString(CultureInfo.InvariantCulture),
                (resp.PlanetTypeId ?? string.Empty).Replace('\t', ' '),
                resp.PlanetSeed.ToString(CultureInfo.InvariantCulture));

        public static bool TryDecodeHandshakeResponse(string frame, out HandshakeResponse resp)
        {
            resp = default;
            if (string.IsNullOrEmpty(frame)) return false;
            string[] p = frame.Split('\t');
            if (p.Length != 6 || p[0] != "HS_RES") return false;
            if (!int.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int reject) ||
                !int.TryParse(p[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int peerId) ||
                !int.TryParse(p[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int modeInt) ||
                !ulong.TryParse(p[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong seed))
            {
                return false;
            }

            resp = new HandshakeResponse((HandshakeRejectReason)reject, peerId, (RoomGameMode)modeInt, p[4], seed);
            return true;
        }

        public static bool TryDecodeWorldHash(string frame, int senderPeerId, out ClientWorldHashReport report)
        {
            report = default;
            string[] p = frame.Split('\t');
            if (p.Length != 5 || p[0] != "WORLD_HASH") return false;
            if (!ulong.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong epoch) || epoch == 0UL ||
                !int.TryParse(p[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int genVer) || genVer <= 0 ||
                !ulong.TryParse(p[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong planHash) ||
                !ulong.TryParse(p[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong settlementHash))
            {
                return false;
            }

            report = new ClientWorldHashReport(senderPeerId, epoch, genVer, planHash, settlementHash);
            return true;
        }

        public static string EncodePose(in NetPeerPoseSnapshot pose) =>
            string.Join("\t",
                "POSE",
                pose.PeerId.ToString(CultureInfo.InvariantCulture),
                pose.PosXMm.ToString(CultureInfo.InvariantCulture),
                pose.PosYMm.ToString(CultureInfo.InvariantCulture),
                pose.PosZMm.ToString(CultureInfo.InvariantCulture),
                pose.YawMillideg.ToString(CultureInfo.InvariantCulture),
                pose.ActiveCreatureIndex.ToString(CultureInfo.InvariantCulture),
                pose.Hp.ToString(CultureInfo.InvariantCulture),
                pose.MaxHp.ToString(CultureInfo.InvariantCulture),
                pose.RollCooldownPermille.ToString(CultureInfo.InvariantCulture),
                pose.Tick.ToString(CultureInfo.InvariantCulture));

        public static bool TryDecodePose(string frame, out NetPeerPoseSnapshot pose)
        {
            pose = default;
            string[] p = frame.Split('\t');
            if (p.Length != 11 || p[0] != "POSE") return false;
            if (!int.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int peerId) || peerId <= 0 ||
                !int.TryParse(p[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int x) ||
                !int.TryParse(p[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int y) ||
                !int.TryParse(p[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out int z) ||
                !int.TryParse(p[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out int yaw) ||
                !int.TryParse(p[6], NumberStyles.Integer, CultureInfo.InvariantCulture, out int slot) || slot < 0 || slot > 5 ||
                !int.TryParse(p[7], NumberStyles.Integer, CultureInfo.InvariantCulture, out int hp) ||
                !int.TryParse(p[8], NumberStyles.Integer, CultureInfo.InvariantCulture, out int maxHp) || maxHp <= 0 || hp < 0 || hp > maxHp ||
                !int.TryParse(p[9], NumberStyles.Integer, CultureInfo.InvariantCulture, out int cd) || cd < 0 || cd > 1000 ||
                !long.TryParse(p[10], NumberStyles.Integer, CultureInfo.InvariantCulture, out long tick))
            {
                return false;
            }

            pose = new NetPeerPoseSnapshot(peerId, x, y, z, yaw, slot, hp, maxHp, cd, tick);
            return true;
        }

        public static string EncodeCoopCommand(in CoopCombatCommand cmd)
        {
            if (!cmd.HasElement)
            {
                return string.Join("\t",
                    "COOP_CMD",
                    cmd.CommandId.ToString(CultureInfo.InvariantCulture),
                    cmd.ActorPeerId.ToString(CultureInfo.InvariantCulture),
                    cmd.TargetId.ToString(CultureInfo.InvariantCulture),
                    ((int)cmd.Kind).ToString(CultureInfo.InvariantCulture),
                    cmd.ClientTick.ToString(CultureInfo.InvariantCulture),
                    cmd.SequenceNumber.ToString(CultureInfo.InvariantCulture),
                    cmd.BasePower.ToString(CultureInfo.InvariantCulture));
            }

            return string.Join("\t",
                "COOP_CMD",
                cmd.CommandId.ToString(CultureInfo.InvariantCulture),
                cmd.ActorPeerId.ToString(CultureInfo.InvariantCulture),
                cmd.TargetId.ToString(CultureInfo.InvariantCulture),
                ((int)cmd.Kind).ToString(CultureInfo.InvariantCulture),
                cmd.ClientTick.ToString(CultureInfo.InvariantCulture),
                cmd.SequenceNumber.ToString(CultureInfo.InvariantCulture),
                cmd.BasePower.ToString(CultureInfo.InvariantCulture),
                ((int)cmd.Element).ToString(CultureInfo.InvariantCulture),
                cmd.AilmentBuildup.ToString(CultureInfo.InvariantCulture));
        }

        public static bool TryDecodeCoopCommand(string frame, out CoopCombatCommand cmd)
        {
            cmd = default;
            if (string.IsNullOrEmpty(frame)) return false;
            string[] p = frame.Split('\t');
            if ((p.Length != 8 && p.Length != 10) || p[0] != "COOP_CMD") return false;
            if (!int.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int cmdId) || cmdId < 0 ||
                !int.TryParse(p[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int actor) || actor <= 0 ||
                !int.TryParse(p[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int target) ||
                !int.TryParse(p[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out int kind) ||
                !Enum.IsDefined(typeof(CoopCommandKind), kind) ||
                !int.TryParse(p[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out int tick) ||
                tick < 0 || tick > CoopBattleAuthority.MaxSafeTick ||
                !int.TryParse(p[6], NumberStyles.Integer, CultureInfo.InvariantCulture, out int seq) ||
                !int.TryParse(p[7], NumberStyles.Integer, CultureInfo.InvariantCulture, out int power) ||
                power < 0 || power > CoopBattleAuthority.MaxCommandBasePower)
            {
                return false;
            }

            if (p.Length == 8)
            {
                cmd = new CoopCombatCommand(cmdId, actor, target, (CoopCommandKind)kind, tick, seq, power);
                return true;
            }

            if (!int.TryParse(p[8], NumberStyles.Integer, CultureInfo.InvariantCulture, out int elemInt) ||
                !Enum.IsDefined(typeof(Element), elemInt) ||
                !int.TryParse(p[9], NumberStyles.Integer, CultureInfo.InvariantCulture, out int buildup) ||
                buildup < 0 || buildup > 1000)
            {
                return false;
            }

            cmd = new CoopCombatCommand(cmdId, actor, target, (CoopCommandKind)kind, tick, seq, power,
                (Element)elemInt, buildup);
            return true;
        }

        public static string EncodeCoopSnapshot(CoopBattleAuthority battle)
        {
            var sb = new StringBuilder(256);
            sb.Append("COOP_SNAP\t")
                .Append(battle.CurrentServerTick.ToString(CultureInfo.InvariantCulture)).Append('\t')
                .Append(battle.BossHp.ToString(CultureInfo.InvariantCulture)).Append('\t')
                .Append(battle.BossMaxHp.ToString(CultureInfo.InvariantCulture)).Append('\t')
                .Append(battle.IsActive ? '1' : '0').Append('\t')
                .Append(battle.IsVictory ? '1' : '0').Append('\t')
                .Append(battle.IsPartyWiped ? '1' : '0').Append('\t');
            for (int i = 0; i < battle.Participants.Count; i++)
            {
                if (i > 0) sb.Append(';');
                CoopParticipantState ps = battle.Participants[i];
                sb.Append(ps.PeerId.ToString(CultureInfo.InvariantCulture)).Append(':')
                    .Append(ps.CurrentHp.ToString(CultureInfo.InvariantCulture)).Append(':')
                    .Append(ps.MaxHp.ToString(CultureInfo.InvariantCulture));
            }

            // GD-10 fields (8..11): activePlayerCount, stagger tuple, last synergy tuple, per-peer details.
            sb.Append('\t').Append(battle.ActivePlayerCount.ToString(CultureInfo.InvariantCulture))
                .Append('\t').Append(battle.BossStaggerGauge.ToString(CultureInfo.InvariantCulture))
                .Append(':').Append(battle.BossStaggerCapacity.ToString(CultureInfo.InvariantCulture))
                .Append(':').Append(battle.BossIsStaggered ? '1' : '0')
                .Append('\t');

            if (battle.HasSynergy)
            {
                CoopSynergyEvent syn = battle.LastSynergy;
                sb.Append(syn.PrimerPeerId.ToString(CultureInfo.InvariantCulture)).Append(':')
                    .Append(syn.TriggerPeerId.ToString(CultureInfo.InvariantCulture)).Append(':')
                    .Append(((int)syn.Reaction).ToString(CultureInfo.InvariantCulture)).Append(':')
                    .Append(syn.BonusDamage.ToString(CultureInfo.InvariantCulture)).Append(':')
                    .Append(syn.OverloadGainPerPlayer.ToString(CultureInfo.InvariantCulture)).Append(':')
                    .Append(syn.ServerTick.ToString(CultureInfo.InvariantCulture));
            }

            sb.Append('\t');
            for (int i = 0; i < battle.Participants.Count; i++)
            {
                if (i > 0) sb.Append(';');
                CoopParticipantState ps = battle.Participants[i];
                sb.Append(ps.PeerId.ToString(CultureInfo.InvariantCulture)).Append(':')
                    .Append(ps.OverloadCurrent.ToString(CultureInfo.InvariantCulture)).Append(':')
                    .Append(ps.OverloadMax.ToString(CultureInfo.InvariantCulture)).Append(':')
                    .Append(ps.CrossPlayerSynergyCount.ToString(CultureInfo.InvariantCulture)).Append(':')
                    .Append(ps.RescueTargetPeerId.ToString(CultureInfo.InvariantCulture)).Append(':')
                    .Append(ps.RescueRemainingTicks(battle.CurrentServerTick).ToString(CultureInfo.InvariantCulture));
            }

            return sb.ToString();
        }

        public static bool TryDecodeCoopSnapshot(string frame, out NetCoopBattleSnapshot snap)
        {
            snap = null;
            if (string.IsNullOrEmpty(frame)) return false;
            string[] p = frame.Split('\t');
            if ((p.Length != 8 && p.Length != 12) || p[0] != "COOP_SNAP") return false;
            if (!int.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int tick) || tick < 0 ||
                !int.TryParse(p[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int bossHp) ||
                !int.TryParse(p[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int bossMaxHp) ||
                bossMaxHp <= 0 || bossHp < 0 || bossHp > bossMaxHp ||
                (p[4] != "0" && p[4] != "1") || (p[5] != "0" && p[5] != "1") || (p[6] != "0" && p[6] != "1"))
            {
                return false;
            }

            var list = new List<(int, int, int)>();
            if (!string.IsNullOrEmpty(p[7]))
            {
                string[] items = p[7].Split(';');
                for (int i = 0; i < items.Length; i++)
                {
                    string[] f = items[i].Split(':');
                    if (f.Length != 3 ||
                        !int.TryParse(f[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int peerId) || peerId < 0 ||
                        !int.TryParse(f[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int hp) ||
                        !int.TryParse(f[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int maxHp) ||
                        maxHp <= 0 || hp < 0 || hp > maxHp)
                    {
                        return false;
                    }

                    list.Add((peerId, hp, maxHp));
                }
            }

            if (p.Length == 8)
            {
                snap = new NetCoopBattleSnapshot(tick, bossHp, bossMaxHp, p[4] == "1", p[5] == "1", p[6] == "1", list);
                return true;
            }

            if (!int.TryParse(p[8], NumberStyles.Integer, CultureInfo.InvariantCulture, out int activeCount) ||
                activeCount < 1 || activeCount > 4)
            {
                return false;
            }

            string[] st = p[9].Split(':');
            if (st.Length != 3 ||
                !int.TryParse(st[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int staggerGauge) ||
                !int.TryParse(st[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int staggerCap) ||
                staggerCap < 1 || staggerGauge < 0 || staggerGauge > staggerCap ||
                (st[2] != "0" && st[2] != "1"))
            {
                return false;
            }

            bool hasSynergy = false;
            NetCoopSynergySnapshot lastSynergy = default;
            if (!string.IsNullOrEmpty(p[10]))
            {
                string[] sf = p[10].Split(':');
                if (sf.Length != 6 ||
                    !int.TryParse(sf[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int primerPeer) || primerPeer <= 0 ||
                    !int.TryParse(sf[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int triggerPeer) || triggerPeer <= 0 ||
                    primerPeer == triggerPeer ||
                    !int.TryParse(sf[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int reactInt) ||
                    !Enum.IsDefined(typeof(AilmentReactionKind), reactInt) || reactInt == (int)AilmentReactionKind.None ||
                    !int.TryParse(sf[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int bonusDmg) || bonusDmg < 0 ||
                    !int.TryParse(sf[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out int overloadGain) || overloadGain < 0 ||
                    !int.TryParse(sf[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out int synTick) || synTick < 0)
                {
                    return false;
                }

                hasSynergy = true;
                lastSynergy = new NetCoopSynergySnapshot(primerPeer, triggerPeer, (AilmentReactionKind)reactInt,
                    bonusDmg, overloadGain, synTick);
            }

            var details = new List<NetCoopParticipantSnapshot>();
            if (!string.IsNullOrEmpty(p[11]))
            {
                string[] items = p[11].Split(';');
                for (int i = 0; i < items.Length; i++)
                {
                    string[] df = items[i].Split(':');
                    if (df.Length != 6 ||
                        !int.TryParse(df[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int peerId) || peerId < 0 ||
                        !int.TryParse(df[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int ovCur) ||
                        !int.TryParse(df[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int ovMax) ||
                        ovMax < 1 || ovCur < 0 || ovCur > ovMax ||
                        !int.TryParse(df[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int synCount) || synCount < 0 ||
                        !int.TryParse(df[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out int rescueTarget) || rescueTarget < -1 ||
                        !int.TryParse(df[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out int rescueRemain) || rescueRemain < 0)
                    {
                        return false;
                    }

                    details.Add(new NetCoopParticipantSnapshot(peerId, ovCur, ovMax, synCount, rescueTarget, rescueRemain));
                }
            }

            snap = new NetCoopBattleSnapshot(tick, bossHp, bossMaxHp, p[4] == "1", p[5] == "1", p[6] == "1", list,
                activeCount, staggerGauge, staggerCap, st[2] == "1", hasSynergy, lastSynergy, details);
            return true;
        }

        public static bool TryDecodeArenaAttack(string frame, out int targetPeerId, out int baseDamage)
        {
            targetPeerId = 0;
            baseDamage = 0;
            string[] p = frame.Split('\t');
            return p.Length == 3 && p[0] == "ARENA_ATK" &&
                int.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out targetPeerId) && targetPeerId > 0 &&
                int.TryParse(p[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out baseDamage) && baseDamage > 0;
        }

        public static string EncodeArenaState(ArenaMatch4P match)
        {
            int winner = match.HasSettlement ? match.Settlement.WinningTeamIndex : -1;
            var sb = new StringBuilder(128);
            sb.Append("ARENA_STATE\t")
                .Append(((int)match.Phase).ToString(CultureInfo.InvariantCulture)).Append('\t')
                .Append(match.CurrentRound.ToString(CultureInfo.InvariantCulture)).Append('\t')
                .Append(match.LastRoundWinningTeam.ToString(CultureInfo.InvariantCulture)).Append('\t')
                .Append(winner.ToString(CultureInfo.InvariantCulture)).Append('\t');
            for (int i = 0; i < match.Participants.Count; i++)
            {
                if (i > 0) sb.Append(';');
                Arena4PParticipantState ps = match.Participants[i];
                sb.Append(ps.ParticipantId.ToString(CultureInfo.InvariantCulture)).Append(':')
                    .Append(ps.TeamIndex.ToString(CultureInfo.InvariantCulture)).Append(':')
                    .Append(((int)ps.Status).ToString(CultureInfo.InvariantCulture)).Append(':')
                    .Append(ps.CurrentHp.ToString(CultureInfo.InvariantCulture)).Append(':')
                    .Append(ps.MaxHp.ToString(CultureInfo.InvariantCulture));
            }

            return sb.ToString();
        }

        public static bool TryDecodeArenaState(string frame, out NetArenaStateSnapshot snap)
        {
            snap = null;
            string[] p = frame.Split('\t');
            if (p.Length != 6 || p[0] != "ARENA_STATE") return false;
            if (!int.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int phaseInt) ||
                !Enum.IsDefined(typeof(ArenaMatch4PPhase), phaseInt) ||
                !int.TryParse(p[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int round) || round < 1 ||
                !int.TryParse(p[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int lastWin) ||
                !int.TryParse(p[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out int winTeam))
            {
                return false;
            }

            var list = new List<(int, int, Arena4PParticipantStatus, int, int)>();
            if (!string.IsNullOrEmpty(p[5]))
            {
                string[] items = p[5].Split(';');
                for (int i = 0; i < items.Length; i++)
                {
                    string[] f = items[i].Split(':');
                    if (f.Length != 5 ||
                        !int.TryParse(f[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int pid) ||
                        !int.TryParse(f[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int team) ||
                        !int.TryParse(f[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int stInt) ||
                        !Enum.IsDefined(typeof(Arena4PParticipantStatus), stInt) ||
                        !int.TryParse(f[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int hp) ||
                        !int.TryParse(f[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out int maxHp))
                    {
                        return false;
                    }

                    list.Add((pid, team, (Arena4PParticipantStatus)stInt, hp, maxHp));
                }
            }

            snap = new NetArenaStateSnapshot((ArenaMatch4PPhase)phaseInt, round, lastWin, winTeam, list);
            return true;
        }

        public static bool TryDecodeJipRequest(string frame, out long lastSeq, out string lastHash)
        {
            lastSeq = -1;
            lastHash = string.Empty;
            string[] p = frame.Split('\t');
            if (p.Length != 3 || p[0] != "JIP_REQ") return false;
            if (!long.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out lastSeq) || lastSeq < -1L)
            {
                return false;
            }

            lastHash = p[2] ?? string.Empty;
            return true;
        }

        public static string SanitizeToken(string value) =>
            (value ?? string.Empty).Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();

        public static bool TryDecodeDungeonSyncRequest(
            string frame,
            out string dungeonId,
            out string roomId,
            out long lastSeq,
            out string lastHash)
        {
            dungeonId = string.Empty;
            roomId = string.Empty;
            lastSeq = -1L;
            lastHash = string.Empty;
            string[] p = frame.Split('\t');
            if (p.Length != 5 || p[0] != "DNG_REQ") return false;
            if (string.IsNullOrWhiteSpace(p[1]) || string.IsNullOrWhiteSpace(p[2])) return false;
            if (!long.TryParse(p[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out lastSeq) || lastSeq < -1L)
            {
                return false;
            }

            dungeonId = p[1].Trim();
            roomId = p[2].Trim();
            lastHash = p[4] ?? string.Empty;
            return true;
        }

        public static bool TryDecodeDungeonDestroyCommand(
            string frame,
            out string dungeonId,
            out string roomId,
            out string elementId,
            out bool isPermanentBlocker,
            out bool replacesWithOpenPassage)
        {
            dungeonId = string.Empty;
            roomId = string.Empty;
            elementId = string.Empty;
            isPermanentBlocker = false;
            replacesWithOpenPassage = false;
            string[] p = frame.Split('\t');
            if (p.Length != 6 || p[0] != "DNG_CMD_DESTROY") return false;
            if (string.IsNullOrWhiteSpace(p[1]) || string.IsNullOrWhiteSpace(p[2]) || string.IsNullOrWhiteSpace(p[3])) return false;
            if ((p[4] != "0" && p[4] != "1") || (p[5] != "0" && p[5] != "1")) return false;

            dungeonId = p[1].Trim();
            roomId = p[2].Trim();
            elementId = p[3].Trim();
            isPermanentBlocker = p[4] == "1";
            replacesWithOpenPassage = p[5] == "1";
            return true;
        }

        public static bool TryDecodeDungeonSwitchCommand(
            string frame,
            out string dungeonId,
            out string roomId,
            out string switchId,
            out bool isActivated,
            out bool isPowered)
        {
            dungeonId = string.Empty;
            roomId = string.Empty;
            switchId = string.Empty;
            isActivated = false;
            isPowered = false;
            string[] p = frame.Split('\t');
            if (p.Length != 6 || p[0] != "DNG_CMD_SWITCH") return false;
            if (string.IsNullOrWhiteSpace(p[1]) || string.IsNullOrWhiteSpace(p[2]) || string.IsNullOrWhiteSpace(p[3])) return false;
            if ((p[4] != "0" && p[4] != "1") || (p[5] != "0" && p[5] != "1")) return false;

            dungeonId = p[1].Trim();
            roomId = p[2].Trim();
            switchId = p[3].Trim();
            isActivated = p[4] == "1";
            isPowered = p[5] == "1";
            return true;
        }

        public static bool TryDecodeDungeonAck(
            string frame,
            out string dungeonId,
            out string roomId,
            out long seq,
            out string hash)
        {
            dungeonId = string.Empty;
            roomId = string.Empty;
            seq = -1L;
            hash = string.Empty;
            string[] p = frame.Split('\t');
            if (p.Length != 5 || p[0] != "DNG_ACK") return false;
            if (string.IsNullOrWhiteSpace(p[1]) || string.IsNullOrWhiteSpace(p[2])) return false;
            if (!long.TryParse(p[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out seq) || seq < 0L)
            {
                return false;
            }

            dungeonId = p[1].Trim();
            roomId = p[2].Trim();
            hash = p[4] ?? string.Empty;
            return true;
        }

        public static bool TryDecodeDungeonReject(
            string frame,
            out string dungeonId,
            out string roomId,
            out DungeonSyncApplyStatus status,
            out string targetId)
        {
            dungeonId = string.Empty;
            roomId = string.Empty;
            status = DungeonSyncApplyStatus.InvalidPayload;
            targetId = string.Empty;
            string[] p = frame.Split('\t');
            if (p.Length != 5 || p[0] != "DNG_REJECT") return false;
            if (string.IsNullOrWhiteSpace(p[1]) || string.IsNullOrWhiteSpace(p[2]) || string.IsNullOrWhiteSpace(p[4])) return false;
            if (!int.TryParse(p[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int stInt) ||
                !Enum.IsDefined(typeof(DungeonSyncApplyStatus), stInt))
            {
                return false;
            }

            dungeonId = p[1].Trim();
            roomId = p[2].Trim();
            status = (DungeonSyncApplyStatus)stInt;
            targetId = p[4].Trim();
            return true;
        }
    }
}
