using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Cosmimera.Core.Contracts;

namespace Cosmimera.Net
{
    /// <summary>
    /// Authoritative TCP room host supporting both Listen Server (host plays as peer 1) and Headless Dedicated Server
    /// (P6-02, ADR-0002). Validates handshake version/generator/data_hash before admitting peers.
    /// </summary>
    /// <remarks>
    /// Pre: constructed with valid room parameters; <see cref="Poll"/> called periodically.
    /// Post: enforces max 4 players and exact handshake match; <see cref="Dispose"/> closes all sockets.
    /// Side effects: binds a TCP listen socket and manages client connections.
    /// </remarks>
    public sealed class NetRoomHost : IDisposable
    {
        private const int MaxFrameBytes = 4096;

        private sealed class ClientSlot
        {
            public TcpClient Tcp;
            public NetworkStream Stream;
            public bool Handshaked;
            public NetPeerInfo Peer;
        }

        private readonly TcpListener _listener;
        private readonly List<ClientSlot> _clients = new List<ClientSlot>();
        private readonly List<NetPeerInfo> _peers = new List<NetPeerInfo>();
        private readonly NetSessionRole _role;
        private readonly string _roomName;
        private readonly RoomGameMode _mode;
        private readonly string _planetTypeId;
        private readonly ulong _planetSeed;
        private readonly int _maxPlayers;
        private readonly int _generatorVersion;
        private readonly string _dataHash;
        private int _nextPeerId;
        private bool _disposed;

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

        /// <summary>Whether the host has broadcast the start-run signal.</summary>
        /// <remarks>Pre: none. Post: true after <see cref="BroadcastLaunch"/>. Side effects: none.</remarks>
        public bool Launched { get; private set; }

        /// <summary>Current admitted peers (including host for ListenServer).</summary>
        /// <remarks>Pre: none. Post: count &lt;= maxPlayers. Side effects: none.</remarks>
        public IReadOnlyList<NetPeerInfo> Peers => _peers;

        /// <summary>Builds a current <see cref="NetRoomInfo"/> snapshot for LAN broadcasting or UI.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: allocates NetRoomInfo.</remarks>
        public NetRoomInfo BuildRoomInfo(string hostAddress = "127.0.0.1") =>
            new NetRoomInfo(_roomName, hostAddress, BoundPort, _mode, _planetTypeId, _planetSeed,
                _peers.Count, _maxPlayers, NetRoomInfo.CurrentProtocolVersion, _generatorVersion, _dataHash);

        /// <summary>Accepts pending TCP connections and processes client handshakes without blocking.</summary>
        /// <remarks>Pre: !disposed. Post: valid handshakes admitted, mismatches rejected and closed. Side effects: network I/O.</remarks>
        public void Poll()
        {
            Contract.Requires(!_disposed, "NetRoomHost already disposed");
            while (_listener.Pending())
            {
                TcpClient tcp = _listener.AcceptTcpClient();
                tcp.NoDelay = true;
                _clients.Add(new ClientSlot { Tcp = tcp, Stream = tcp.GetStream() });
            }

            for (int i = _clients.Count - 1; i >= 0; i--)
            {
                ClientSlot slot = _clients[i];
                if (!slot.Tcp.Connected)
                {
                    RemoveClientAt(i);
                    continue;
                }

                if (!slot.Handshaked && NetFraming.TryReadFrame(slot.Stream, MaxFrameBytes, out string frame))
                {
                    if (!NetFraming.TryDecodeHandshakeRequest(frame, out HandshakeRequest req))
                    {
                        SendResponseAndClose(i, new HandshakeResponse(HandshakeRejectReason.InvalidRequest, 0, _mode, _planetTypeId, _planetSeed));
                        continue;
                    }

                    HandshakeRejectReason reject = ValidateHandshake(req);
                    if (reject != HandshakeRejectReason.None)
                    {
                        SendResponseAndClose(i, new HandshakeResponse(reject, 0, _mode, _planetTypeId, _planetSeed));
                        continue;
                    }

                    int peerId = _nextPeerId++;
                    string name = string.IsNullOrWhiteSpace(req.PlayerName) ? "Player " + peerId : req.PlayerName.Trim();
                    slot.Peer = new NetPeerInfo(peerId, name, false);
                    slot.Handshaked = true;
                    _peers.Add(slot.Peer);

                    var resp = new HandshakeResponse(HandshakeRejectReason.None, peerId, _mode, _planetTypeId, _planetSeed);
                    NetFraming.TryWriteFrame(slot.Stream, NetFraming.EncodeHandshakeResponse(resp));
                    BroadcastRoster();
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
            for (int i = 0; i < _clients.Count; i++)
            {
                if (_clients[i].Handshaked)
                {
                    NetFraming.TryWriteFrame(_clients[i].Stream, frame);
                }
            }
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

            string frame = sb.ToString();
            for (int i = 0; i < _clients.Count; i++)
            {
                if (_clients[i].Handshaked)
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
            if (slot.Handshaked)
            {
                for (int p = _peers.Count - 1; p >= 0; p--)
                {
                    if (_peers[p].PeerId == slot.Peer.PeerId)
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

    /// <summary>TCP room client connecting directly to a LAN listen server or dedicated server (P6-02, P6-06).</summary>
    /// <remarks>
    /// Pre: constructed via <see cref="Connect"/>; <see cref="Poll"/> called periodically.
    /// Post: exposes handshake result, room roster, and launch signal; <see cref="Dispose"/> closes socket.
    /// Side effects: opens a TCP connection.
    /// </remarks>
    public sealed class NetRoomClient : IDisposable
    {
        private const int MaxFrameBytes = 4096;

        private readonly TcpClient _tcp;
        private readonly NetworkStream _stream;
        private readonly List<NetPeerInfo> _peers = new List<NetPeerInfo>();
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

        /// <summary>Current peer roster received from the host.</summary>
        public IReadOnlyList<NetPeerInfo> Peers => _peers;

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

        /// <summary>Drains incoming frames from the host (handshake response, roster updates, launch signal).</summary>
        /// <remarks>Pre: !disposed. Post: updates <see cref="HandshakeCompleted"/>, <see cref="Peers"/>, <see cref="LaunchReceived"/>. Side effects: reads TCP stream.</remarks>
        public void Poll()
        {
            Contract.Requires(!_disposed, "NetRoomClient already disposed");
            while (NetFraming.TryReadFrame(_stream, MaxFrameBytes, out string frame))
            {
                if (!HandshakeCompleted && NetFraming.TryDecodeHandshakeResponse(frame, out HandshakeResponse resp))
                {
                    Handshake = resp;
                    HandshakeCompleted = true;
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
                    LaunchReceived = true;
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
            payload = null;
            try
            {
                if (!stream.DataAvailable)
                {
                    return false;
                }

                byte[] header = new byte[4];
                if (!ReadExact(stream, header, 4))
                {
                    return false;
                }

                int len = header[0] | (header[1] << 8) | (header[2] << 16) | (header[3] << 24);
                if (len <= 0 || len > maxBytes)
                {
                    return false;
                }

                byte[] body = new byte[len];
                if (!ReadExact(stream, body, len))
                {
                    return false;
                }

                payload = Encoding.UTF8.GetString(body);
                return true;
            }
            catch
            {
                return false;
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
                (req.PlayerName ?? string.Empty).Replace('\t', ' '));

        public static bool TryDecodeHandshakeRequest(string frame, out HandshakeRequest req)
        {
            req = default;
            if (string.IsNullOrEmpty(frame)) return false;
            string[] p = frame.Split('\t');
            if (p.Length != 5 || p[0] != "HS_REQ") return false;
            if (!int.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int proto) ||
                !int.TryParse(p[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int gen))
            {
                return false;
            }

            req = new HandshakeRequest(p[4], proto, gen, p[3]);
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
    }
}
