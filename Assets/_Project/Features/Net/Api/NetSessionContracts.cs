using System;
using Cosmimera.Core.Contracts;

namespace Cosmimera.Net
{
    /// <summary>Role of the local instance in a multiplayer session (P6-02, ADR-0002).</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum NetSessionRole
    {
        None = 0,
        ListenServer = 1,
        DedicatedServer = 2,
        Client = 3,
    }

    /// <summary>Multiplayer room gameplay mode (multiplayer.md).</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum RoomGameMode
    {
        CoOp = 0,
        ArenaPvp = 1,
    }

    /// <summary>Explicit reason a host rejected a client handshake (netcode.md#握手).</summary>
    /// <remarks>Pre: none. Post: None iff accepted. Side effects: none.</remarks>
    public enum HandshakeRejectReason
    {
        None = 0,
        ProtocolMismatch = 1,
        GeneratorVersionMismatch = 2,
        DataHashMismatch = 3,
        RoomFull = 4,
        InvalidRequest = 5,
        InvalidPassword = 6,
        Banned = 7,
        NotWhitelisted = 8,
    }

    /// <summary>Immutable room summary announced over LAN UDP and shown in the lobby room browser (P6-02, P6-06).</summary>
    /// <remarks>Pre: constructed via constructor with valid port and player counts. Post: immutable. Side effects: none.</remarks>
    public sealed class NetRoomInfo
    {
        /// <summary>Current wire protocol version (ADR-0002).</summary>
        /// <remarks>Pre: none. Post: constant == 1. Side effects: none.</remarks>
        public const int CurrentProtocolVersion = 1;

        /// <summary>Default TCP room port.</summary>
        /// <remarks>Pre: none. Post: constant == 27777. Side effects: none.</remarks>
        public const int DefaultPort = 27777;

        /// <summary>Default UDP LAN discovery broadcast port.</summary>
        /// <remarks>Pre: none. Post: constant == 27778. Side effects: none.</remarks>
        public const int DefaultDiscoveryPort = 27778;

        /// <summary>Maximum supported players per room (multiplayer.md: 1-4).</summary>
        /// <remarks>Pre: none. Post: constant == 4. Side effects: none.</remarks>
        public const int MaxSupportedPlayers = 4;

        /// <summary>Creates a validated room descriptor.</summary>
        /// <remarks>
        /// Pre: roomName, hostAddress, planetTypeId, dataHash non-null; port in [0, 65535]; 1 &lt;= maxPlayers &lt;= 4; 0 &lt;= playerCount &lt;= maxPlayers.
        /// Post: properties equal arguments. Side effects: none.
        /// </remarks>
        public NetRoomInfo(
            string roomName,
            string hostAddress,
            int port,
            RoomGameMode mode,
            string planetTypeId,
            ulong planetSeed,
            int playerCount,
            int maxPlayers,
            int protocolVersion,
            int generatorVersion,
            string dataHash)
        {
            Contract.Requires(roomName != null, "roomName must not be null");
            Contract.Requires(hostAddress != null, "hostAddress must not be null");
            Contract.Requires(port >= 0 && port <= 65535, "port must be in 0..65535");
            Contract.Requires(!string.IsNullOrEmpty(planetTypeId), "planetTypeId must be non-empty");
            Contract.Requires(maxPlayers >= 1 && maxPlayers <= MaxSupportedPlayers, "maxPlayers must be 1..4");
            Contract.Requires(playerCount >= 0 && playerCount <= maxPlayers, "playerCount must be in 0..maxPlayers");
            Contract.Requires(dataHash != null, "dataHash must not be null");
            RoomName = roomName;
            HostAddress = hostAddress;
            Port = port;
            Mode = mode;
            PlanetTypeId = planetTypeId;
            PlanetSeed = planetSeed;
            PlayerCount = playerCount;
            MaxPlayers = maxPlayers;
            ProtocolVersion = protocolVersion;
            GeneratorVersion = generatorVersion;
            DataHash = dataHash;
        }

        /// <summary>Display name of the room.</summary>
        public string RoomName { get; }

        /// <summary>Host IP or hostname.</summary>
        public string HostAddress { get; }

        /// <summary>Host TCP port.</summary>
        public int Port { get; }

        /// <summary>Co-op or Arena PvP mode.</summary>
        public RoomGameMode Mode { get; }

        /// <summary>Target planet type id.</summary>
        public string PlanetTypeId { get; }

        /// <summary>Authoritative planet seed.</summary>
        public ulong PlanetSeed { get; }

        /// <summary>Current connected player count.</summary>
        public int PlayerCount { get; }

        /// <summary>Maximum allowed players (1..4).</summary>
        public int MaxPlayers { get; }

        /// <summary>Wire protocol version.</summary>
        public int ProtocolVersion { get; }

        /// <summary>World generator version.</summary>
        public int GeneratorVersion { get; }

        /// <summary>Digest of game data tables.</summary>
        public string DataHash { get; }
    }

    /// <summary>Client handshake payload validated by the host before admitting a peer (netcode.md#握手).</summary>
    /// <remarks>Pre: playerName and dataHash non-null. Post: immutable. Side effects: none.</remarks>
    public readonly struct HandshakeRequest
    {
        /// <summary>Creates a handshake request.</summary>
        /// <remarks>Pre: playerName and dataHash non-null. Post: fields initialized; null password normalized to empty. Side effects: none.</remarks>
        public HandshakeRequest(string playerName, int protocolVersion, int generatorVersion, string dataHash, string password = "")
        {
            Contract.Requires(playerName != null, "playerName must not be null");
            Contract.Requires(dataHash != null, "dataHash must not be null");
            PlayerName = playerName;
            ProtocolVersion = protocolVersion;
            GeneratorVersion = generatorVersion;
            DataHash = dataHash;
            Password = password ?? string.Empty;
        }

        /// <summary>Joining player's display name.</summary>
        public string PlayerName { get; }

        /// <summary>Client wire protocol version.</summary>
        public int ProtocolVersion { get; }

        /// <summary>Client world generator version.</summary>
        public int GeneratorVersion { get; }

        /// <summary>Client game-data digest.</summary>
        public string DataHash { get; }

        /// <summary>Optional room join password (verified against host password_hash when configured).</summary>
        public string Password { get; }
    }

    /// <summary>Host reply to a <see cref="HandshakeRequest"/>.</summary>
    /// <remarks>Pre: constructed via constructor. Post: Accepted iff RejectReason == None. Side effects: none.</remarks>
    public readonly struct HandshakeResponse
    {
        /// <summary>Creates a handshake response.</summary>
        /// <remarks>Pre: none. Post: properties match arguments. Side effects: none.</remarks>
        public HandshakeResponse(
            HandshakeRejectReason rejectReason,
            int assignedPeerId,
            RoomGameMode mode,
            string planetTypeId,
            ulong planetSeed)
        {
            RejectReason = rejectReason;
            AssignedPeerId = assignedPeerId;
            Mode = mode;
            PlanetTypeId = planetTypeId ?? string.Empty;
            PlanetSeed = planetSeed;
        }

        /// <summary>True iff the client was admitted.</summary>
        public bool Accepted => RejectReason == HandshakeRejectReason.None;

        /// <summary>None when accepted, otherwise the exact mismatch reason.</summary>
        public HandshakeRejectReason RejectReason { get; }

        /// <summary>Peer id assigned by the host (&gt; 0 when accepted, 0 when rejected).</summary>
        public int AssignedPeerId { get; }

        /// <summary>Room game mode.</summary>
        public RoomGameMode Mode { get; }

        /// <summary>Authoritative planet type id.</summary>
        public string PlanetTypeId { get; }

        /// <summary>Authoritative planet seed for local deterministic generation.</summary>
        public ulong PlanetSeed { get; }
    }

    /// <summary>Connected peer summary inside a room.</summary>
    /// <remarks>Pre: peerId &gt; 0; playerName non-null. Post: immutable. Side effects: none.</remarks>
    public readonly struct NetPeerInfo
    {
        /// <summary>Creates a peer summary.</summary>
        /// <remarks>Pre: peerId &gt; 0; playerName non-null. Post: fields initialized. Side effects: none.</remarks>
        public NetPeerInfo(int peerId, string playerName, bool isHost)
        {
            Contract.Requires(peerId > 0, "peerId must be > 0");
            Contract.Requires(playerName != null, "playerName must not be null");
            PeerId = peerId;
            PlayerName = playerName;
            IsHost = isHost;
        }

        /// <summary>Host-assigned unique peer id (host is 1).</summary>
        public int PeerId { get; }

        /// <summary>Player display name.</summary>
        public string PlayerName { get; }

        /// <summary>True for the listen-server host peer.</summary>
        public bool IsHost { get; }
    }

    /// <summary>Parsed command-line configuration for launching a headless dedicated server (P6-02).</summary>
    /// <remarks>Pre: parsed via <see cref="TryParseArgs"/>. Post: immutable. Side effects: none.</remarks>
    public sealed class HeadlessServerConfig
    {
        /// <summary>Creates a headless server configuration.</summary>
        /// <remarks>Pre: roomName and planetTypeId non-empty; port in 0..65535; maxPlayers in 1..4. Post: immutable. Side effects: none.</remarks>
        public HeadlessServerConfig(string roomName, int port, int discoveryPort, RoomGameMode mode,
            string planetTypeId, ulong planetSeed, int maxPlayers)
        {
            Contract.Requires(!string.IsNullOrEmpty(roomName), "roomName must be non-empty");
            Contract.Requires(port >= 0 && port <= 65535, "port out of range");
            Contract.Requires(discoveryPort >= 0 && discoveryPort <= 65535, "discoveryPort out of range");
            Contract.Requires(!string.IsNullOrEmpty(planetTypeId), "planetTypeId must be non-empty");
            Contract.Requires(maxPlayers >= 1 && maxPlayers <= NetRoomInfo.MaxSupportedPlayers, "maxPlayers must be 1..4");
            RoomName = roomName;
            Port = port;
            DiscoveryPort = discoveryPort;
            Mode = mode;
            PlanetTypeId = planetTypeId;
            PlanetSeed = planetSeed;
            MaxPlayers = maxPlayers;
        }

        /// <summary>Room name broadcast over LAN.</summary>
        public string RoomName { get; }

        /// <summary>TCP listen port.</summary>
        public int Port { get; }

        /// <summary>UDP LAN discovery port.</summary>
        public int DiscoveryPort { get; }

        /// <summary>Room game mode.</summary>
        public RoomGameMode Mode { get; }

        /// <summary>Planet type id.</summary>
        public string PlanetTypeId { get; }

        /// <summary>Planet generation seed.</summary>
        public ulong PlanetSeed { get; }

        /// <summary>Maximum players (1..4).</summary>
        public int MaxPlayers { get; }

        /// <summary>Parses CLI arguments; returns true iff <c>-dedicatedServer</c> is present.</summary>
        /// <remarks>
        /// Pre: args != null.
        /// Post: when true, config is valid with defaults applied for omitted flags; when false, config is null.
        /// Side effects: none.
        /// </remarks>
        public static bool TryParseArgs(string[] args, out HeadlessServerConfig config)
        {
            Contract.Requires(args != null, "args must not be null");
            bool dedicated = false;
            string roomName = "COSMIMERA Dedicated";
            int port = NetRoomInfo.DefaultPort;
            int discoveryPort = NetRoomInfo.DefaultDiscoveryPort;
            RoomGameMode mode = RoomGameMode.CoOp;
            string planetType = "verdant_planet";
            ulong seed = 12345UL;
            int maxPlayers = NetRoomInfo.MaxSupportedPlayers;

            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (string.Equals(a, "-dedicatedServer", StringComparison.OrdinalIgnoreCase))
                {
                    dedicated = true;
                }
                else if (string.Equals(a, "-roomName", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    string v = args[++i];
                    if (!string.IsNullOrWhiteSpace(v)) roomName = v.Trim();
                }
                else if (string.Equals(a, "-port", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length &&
                         int.TryParse(args[++i], out int p) && p >= 0 && p <= 65535)
                {
                    port = p;
                }
                else if (string.Equals(a, "-discoveryPort", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length &&
                         int.TryParse(args[++i], out int dp) && dp >= 0 && dp <= 65535)
                {
                    discoveryPort = dp;
                }
                else if (string.Equals(a, "-mode", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    string m = args[++i];
                    mode = string.Equals(m, "pvp", StringComparison.OrdinalIgnoreCase) ||
                           string.Equals(m, "arena", StringComparison.OrdinalIgnoreCase)
                        ? RoomGameMode.ArenaPvp
                        : RoomGameMode.CoOp;
                }
                else if (string.Equals(a, "-planetType", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    string pt = args[++i];
                    if (!string.IsNullOrWhiteSpace(pt)) planetType = pt.Trim();
                }
                else if (string.Equals(a, "-seed", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length &&
                         ulong.TryParse(args[++i], out ulong s) && s > 0UL)
                {
                    seed = s;
                }
                else if (string.Equals(a, "-maxPlayers", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length &&
                         int.TryParse(args[++i], out int mp) && mp >= 1 && mp <= NetRoomInfo.MaxSupportedPlayers)
                {
                    maxPlayers = mp;
                }
            }

            if (!dedicated)
            {
                config = null;
                return false;
            }

            config = new HeadlessServerConfig(roomName, port, discoveryPort, mode, planetType, seed, maxPlayers);
            return true;
        }
    }
}
