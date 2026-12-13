using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Cosmimera.Core.Contracts;

namespace Cosmimera.Net
{
    /// <summary>Wire codec for LAN UDP room discovery beacons (P6-02, ADR-0002).</summary>
    /// <remarks>Pre: none. Post: pure deterministic UTF-8 encoding/decoding. Side effects: none.</remarks>
    public static class LanBeaconCodec
    {
        private const string Magic = "COSMI_LAN_V1";

        /// <summary>Encodes <paramref name="info"/> into a single UDP datagram payload.</summary>
        /// <remarks>Pre: info != null. Post: non-empty UTF-8 byte array decodable by <see cref="TryDecode"/>. Side effects: allocates byte[].</remarks>
        public static byte[] Encode(NetRoomInfo info)
        {
            Contract.Requires(info != null, "info must not be null");
            string safeName = Sanitize(info.RoomName);
            string safeType = Sanitize(info.PlanetTypeId);
            string safeHash = Sanitize(info.DataHash);
            string wire = string.Join("\t",
                Magic,
                info.ProtocolVersion.ToString(CultureInfo.InvariantCulture),
                info.GeneratorVersion.ToString(CultureInfo.InvariantCulture),
                safeHash,
                safeName,
                info.Port.ToString(CultureInfo.InvariantCulture),
                ((int)info.Mode).ToString(CultureInfo.InvariantCulture),
                safeType,
                info.PlanetSeed.ToString(CultureInfo.InvariantCulture),
                info.PlayerCount.ToString(CultureInfo.InvariantCulture),
                info.MaxPlayers.ToString(CultureInfo.InvariantCulture));
            return Encoding.UTF8.GetBytes(wire);
        }

        /// <summary>Decodes a UDP datagram payload into a <see cref="NetRoomInfo"/> stamped with <paramref name="senderAddress"/>.</summary>
        /// <remarks>Pre: payload != null; senderAddress non-null. Post: returns true iff payload is a valid beacon. Side effects: none.</remarks>
        public static bool TryDecode(byte[] payload, string senderAddress, out NetRoomInfo info)
        {
            info = null;
            if (payload == null || payload.Length == 0 || senderAddress == null)
            {
                return false;
            }

            string text = Encoding.UTF8.GetString(payload);
            string[] parts = text.Split('\t');
            if (parts.Length != 11 || parts[0] != Magic)
            {
                return false;
            }

            if (!int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int protocol) ||
                !int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int genVer) ||
                !int.TryParse(parts[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out int port) ||
                !int.TryParse(parts[6], NumberStyles.Integer, CultureInfo.InvariantCulture, out int modeInt) ||
                !ulong.TryParse(parts[8], NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong seed) ||
                !int.TryParse(parts[9], NumberStyles.Integer, CultureInfo.InvariantCulture, out int players) ||
                !int.TryParse(parts[10], NumberStyles.Integer, CultureInfo.InvariantCulture, out int maxPlayers))
            {
                return false;
            }

            if (port < 0 || port > 65535 || maxPlayers < 1 || maxPlayers > NetRoomInfo.MaxSupportedPlayers ||
                players < 0 || players > maxPlayers || string.IsNullOrEmpty(parts[7]))
            {
                return false;
            }

            RoomGameMode mode = modeInt == (int)RoomGameMode.ArenaPvp ? RoomGameMode.ArenaPvp : RoomGameMode.CoOp;
            info = new NetRoomInfo(parts[4], senderAddress, port, mode, parts[7], seed, players, maxPlayers,
                protocol, genVer, parts[3]);
            return true;
        }

        private static string Sanitize(string s) => (s ?? string.Empty).Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
    }

    /// <summary>UDP broadcaster announcing a hosted room on the local network (P6-02).</summary>
    /// <remarks>
    /// Pre: discoveryPort in 1..65535.
    /// Post: <see cref="Broadcast"/> sends a single UDP datagram; <see cref="Dispose"/> releases the socket.
    /// Side effects: opens a UDP socket and sends broadcast/loopback datagrams.
    /// </remarks>
    public sealed class LanDiscoveryHost : IDisposable
    {
        private readonly UdpClient _udp;
        private readonly IPEndPoint _target;
        private bool _disposed;

        /// <summary>Creates a LAN beacon broadcaster targeting <paramref name="discoveryPort"/>.</summary>
        /// <remarks>
        /// Pre: discoveryPort in 1..65535.
        /// Post: socket ready for Broadcast; loopbackOnly sends to 127.0.0.1 (for deterministic tests).
        /// Side effects: allocates a UdpClient.
        /// </remarks>
        public LanDiscoveryHost(int discoveryPort = NetRoomInfo.DefaultDiscoveryPort, bool loopbackOnly = false)
        {
            Contract.Requires(discoveryPort >= 1 && discoveryPort <= 65535, "discoveryPort must be 1..65535");
            _udp = new UdpClient();
            _udp.EnableBroadcast = !loopbackOnly;
            _target = new IPEndPoint(loopbackOnly ? IPAddress.Loopback : IPAddress.Broadcast, discoveryPort);
        }

        /// <summary>Broadcasts <paramref name="info"/> once.</summary>
        /// <remarks>Pre: !disposed; info != null. Post: datagram queued to OS socket. Side effects: network I/O.</remarks>
        public void Broadcast(NetRoomInfo info)
        {
            Contract.Requires(!_disposed, "LanDiscoveryHost already disposed");
            Contract.Requires(info != null, "info must not be null");
            byte[] data = LanBeaconCodec.Encode(info);
            try
            {
                _udp.Send(data, data.Length, _target);
            }
            catch (SocketException)
            {
                // Network interface temporarily unavailable; next beacon tick retries cleanly.
            }
        }

        /// <summary>Closes the UDP socket.</summary>
        /// <remarks>Pre: none. Post: idempotent. Side effects: releases OS socket.</remarks>
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _udp.Dispose();
        }
    }

    /// <summary>Non-blocking UDP scanner discovering LAN rooms (P6-02, P6-06).</summary>
    /// <remarks>
    /// Pre: discoveryPort in 0..65535 (0 binds an ephemeral port for tests).
    /// Post: <see cref="Poll"/> drains received beacons and expires stale rooms; <see cref="Dispose"/> closes the socket.
    /// Side effects: binds a local UDP socket.
    /// </remarks>
    public sealed class LanDiscoveryScanner : IDisposable
    {
        /// <summary>Milliseconds before an unrefreshed room entry expires.</summary>
        /// <remarks>Pre: none. Post: constant == 5000. Side effects: none.</remarks>
        public const long RoomTtlMs = 5000;

        private readonly UdpClient _udp;
        private readonly Dictionary<string, (NetRoomInfo info, long lastSeenMs)> _rooms
            = new Dictionary<string, (NetRoomInfo, long)>();
        private readonly List<string> _expiredKeys = new List<string>();
        private readonly List<NetRoomInfo> _snapshot = new List<NetRoomInfo>();
        private bool _disposed;

        /// <summary>Binds a non-blocking UDP listener on <paramref name="discoveryPort"/>.</summary>
        /// <remarks>Pre: discoveryPort in 0..65535. Post: <see cref="BoundPort"/> &gt; 0. Side effects: binds OS UDP port.</remarks>
        public LanDiscoveryScanner(int discoveryPort = NetRoomInfo.DefaultDiscoveryPort)
        {
            Contract.Requires(discoveryPort >= 0 && discoveryPort <= 65535, "discoveryPort must be 0..65535");
            _udp = new UdpClient();
            _udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            _udp.Client.Bind(new IPEndPoint(IPAddress.Any, discoveryPort));
            _udp.Client.Blocking = false;
            BoundPort = ((IPEndPoint)_udp.Client.LocalEndPoint).Port;
        }

        /// <summary>Actual UDP port bound by this scanner.</summary>
        /// <remarks>Pre: none. Post: in 1..65535. Side effects: none.</remarks>
        public int BoundPort { get; }

        /// <summary>Currently active LAN rooms discovered.</summary>
        /// <remarks>Pre: none. Post: non-null list updated by <see cref="Poll"/>. Side effects: none.</remarks>
        public IReadOnlyList<NetRoomInfo> Rooms => _snapshot;

        /// <summary>Drains pending UDP datagrams and evicts rooms older than <see cref="RoomTtlMs"/>.</summary>
        /// <remarks>Pre: !disposed; nowMs &gt;= 0. Post: <see cref="Rooms"/> reflects live beacons. Side effects: reads UDP socket.</remarks>
        public void Poll(long nowMs)
        {
            Contract.Requires(!_disposed, "LanDiscoveryScanner already disposed");
            Contract.Requires(nowMs >= 0, "nowMs must be >= 0");
            while (_udp.Available > 0)
            {
                try
                {
                    var remote = new IPEndPoint(IPAddress.Any, 0);
                    byte[] data = _udp.Receive(ref remote);
                    if (LanBeaconCodec.TryDecode(data, remote.Address.ToString(), out NetRoomInfo info))
                    {
                        string key = info.HostAddress + ":" + info.Port;
                        _rooms[key] = (info, nowMs);
                    }
                }
                catch (SocketException)
                {
                    break;
                }
            }

            _expiredKeys.Clear();
            foreach (KeyValuePair<string, (NetRoomInfo info, long lastSeenMs)> kv in _rooms)
            {
                if (nowMs - kv.Value.lastSeenMs > RoomTtlMs)
                {
                    _expiredKeys.Add(kv.Key);
                }
            }

            for (int i = 0; i < _expiredKeys.Count; i++)
            {
                _rooms.Remove(_expiredKeys[i]);
            }

            _snapshot.Clear();
            foreach ((NetRoomInfo info, long _) entry in _rooms.Values)
            {
                _snapshot.Add(entry.info);
            }
        }

        /// <summary>Closes the UDP socket.</summary>
        /// <remarks>Pre: none. Post: idempotent. Side effects: releases OS socket.</remarks>
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _udp.Dispose();
        }
    }
}
