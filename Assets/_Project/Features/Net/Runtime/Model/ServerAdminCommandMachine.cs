using System;
using System.Collections.Generic;
using System.Globalization;
using Cosmimera.Net.Api;

namespace Cosmimera.Net.Runtime.Model
{
    /// <summary>Hierarchical operator privilege levels for Dedicated Server administration (P6-08).</summary>
    public enum ServerAdminRole
    {
        /// <summary>Standard player with no administrative privileges.</summary>
        None = 0,

        /// <summary>Can inspect server status, view whitelist, and kick non-staff peers.</summary>
        Moderator = 1,

        /// <summary>Can perform Moderator actions plus ban/unban and mutate whitelist entries.</summary>
        Admin = 2,

        /// <summary>Full operator privileges including planet seed overrides and staff moderation.</summary>
        SuperAdmin = 3,
    }

    /// <summary>Supported Dedicated Server administrative command verbs (P6-08).</summary>
    public enum ServerAdminCommandType
    {
        /// <summary>Unrecognized or unparsed command.</summary>
        Unknown = 0,

        /// <summary>Queries operational server status snapshot.</summary>
        Status = 1,

        /// <summary>Disconnects an active peer by peer id.</summary>
        Kick = 2,

        /// <summary>Bans an account id and disconnects any matching active peer.</summary>
        Ban = 3,

        /// <summary>Removes an account id from the server ban list.</summary>
        Unban = 4,

        /// <summary>Sets an explicit planet seed or triggers deterministic seed rotation.</summary>
        Seed = 5,

        /// <summary>Manages account whitelist state and membership.</summary>
        Whitelist = 6,
    }

    /// <summary>Sub-operation for <see cref="ServerAdminCommandType.Whitelist"/> commands.</summary>
    public enum WhitelistSubCommand
    {
        /// <summary>Not a whitelist command.</summary>
        None = 0,

        /// <summary>Enables whitelist enforcement.</summary>
        Enable = 1,

        /// <summary>Disables whitelist enforcement.</summary>
        Disable = 2,

        /// <summary>Adds an account id to the whitelist.</summary>
        Add = 3,

        /// <summary>Removes an account id from the whitelist.</summary>
        Remove = 4,

        /// <summary>Lists current whitelist membership.</summary>
        List = 5,
    }

    /// <summary>Execution outcome code for a Dedicated Server admin command.</summary>
    public enum ServerAdminCommandStatus
    {
        /// <summary>Command parsed, authorized, and applied cleanly.</summary>
        Succeeded = 0,

        /// <summary>Command text could not be parsed (fail-closed).</summary>
        ParseError = 1,

        /// <summary>Actor role lacked sufficient privilege for this command.</summary>
        PermissionDenied = 2,

        /// <summary>Target peer id or account id was syntactically invalid.</summary>
        InvalidTarget = 3,

        /// <summary>Target peer or account was not found in the active state.</summary>
        TargetNotFound = 4,

        /// <summary>Target cannot be acted upon due to self-targeting or role protection.</summary>
        TargetProtected = 5,

        /// <summary>Requested state change was already active (idempotent rejection).</summary>
        AlreadyInState = 6,

        /// <summary>Command argument was out of range or unsupported.</summary>
        InvalidArgument = 7,
    }

    /// <summary>Parsed immutable representation of a Dedicated Server admin command.</summary>
    /// <remarks>
    /// Pre: obtain via <see cref="ServerAdminCommandParser.TryParse"/>.
    /// Post: immutable value object with normalized fields.
    /// Side effects: none.
    /// </remarks>
    public readonly struct ServerAdminCommand
    {
        /// <summary>Creates a parsed admin command descriptor.</summary>
        /// <remarks>
        /// Pre: none (null strings normalized to empty string).
        /// Post: properties match arguments.
        /// Side effects: none.
        /// </remarks>
        public ServerAdminCommand(
            ServerAdminCommandType type,
            WhitelistSubCommand whitelistSubCommand,
            int targetPeerId,
            string targetAccountId,
            ulong seedValue,
            bool rotateSeed,
            string reason,
            string rawCommand)
        {
            Type = type;
            WhitelistSubCommand = whitelistSubCommand;
            TargetPeerId = targetPeerId;
            TargetAccountId = targetAccountId ?? string.Empty;
            SeedValue = seedValue;
            RotateSeed = rotateSeed;
            Reason = reason ?? string.Empty;
            RawCommand = rawCommand ?? string.Empty;
        }

        /// <summary>Parsed command verb.</summary>
        public ServerAdminCommandType Type { get; }

        /// <summary>Sub-operation when <see cref="Type"/> is <see cref="ServerAdminCommandType.Whitelist"/>.</summary>
        public WhitelistSubCommand WhitelistSubCommand { get; }

        /// <summary>Target peer id for <c>kick</c>, or 0 if not applicable.</summary>
        public int TargetPeerId { get; }

        /// <summary>Target account id for <c>ban</c>/<c>unban</c>/<c>whitelist</c>, or empty string.</summary>
        public string TargetAccountId { get; }

        /// <summary>Explicit seed for <c>seed &lt;ulong&gt;</c>, or 0 when rotating.</summary>
        public ulong SeedValue { get; }

        /// <summary>True when <c>seed rotate</c> was requested.</summary>
        public bool RotateSeed { get; }

        /// <summary>Optional moderation reason text.</summary>
        public string Reason { get; }

        /// <summary>Trimmed raw command line.</summary>
        public string RawCommand { get; }
    }

    /// <summary>Structured result returned by <see cref="ServerAdminCommandMachine.Execute"/>.</summary>
    /// <remarks>
    /// Pre: construct via factory methods.
    /// Post: <see cref="Succeeded"/> is true iff <see cref="Status"/> == <see cref="ServerAdminCommandStatus.Succeeded"/>.
    /// Side effects: none.
    /// </remarks>
    public readonly struct ServerAdminCommandResult
    {
        private ServerAdminCommandResult(
            ServerAdminCommandStatus status,
            ServerAdminCommandType commandType,
            string message,
            int affectedPeerId,
            string affectedAccountId,
            ulong activeSeed)
        {
            Status = status;
            CommandType = commandType;
            Message = message ?? string.Empty;
            AffectedPeerId = affectedPeerId;
            AffectedAccountId = affectedAccountId ?? string.Empty;
            ActiveSeed = activeSeed;
        }

        /// <summary>True iff the command executed successfully.</summary>
        public bool Succeeded => Status == ServerAdminCommandStatus.Succeeded;

        /// <summary>Machine-readable execution status.</summary>
        public ServerAdminCommandStatus Status { get; }

        /// <summary>Parsed command verb (or Unknown on parse failure).</summary>
        public ServerAdminCommandType CommandType { get; }

        /// <summary>Human-readable response or error diagnostic.</summary>
        public string Message { get; }

        /// <summary>Peer id disconnected by this command, or 0 if none.</summary>
        public int AffectedPeerId { get; }

        /// <summary>Account id affected by this command, or empty string.</summary>
        public string AffectedAccountId { get; }

        /// <summary>Active planet seed after command evaluation.</summary>
        public ulong ActiveSeed { get; }

        /// <summary>Creates a successful command execution result.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: Succeeded == true; Status == Succeeded.
        /// Side effects: none.
        /// </remarks>
        public static ServerAdminCommandResult Ok(
            ServerAdminCommandType commandType,
            string message,
            ulong activeSeed,
            int affectedPeerId = 0,
            string affectedAccountId = "")
        {
            return new ServerAdminCommandResult(
                ServerAdminCommandStatus.Succeeded,
                commandType,
                message,
                affectedPeerId,
                affectedAccountId,
                activeSeed);
        }

        /// <summary>Creates a failed command execution result.</summary>
        /// <remarks>
        /// Pre: status != Succeeded.
        /// Post: Succeeded == false.
        /// Side effects: none.
        /// </remarks>
        public static ServerAdminCommandResult Fail(
            ServerAdminCommandStatus status,
            ServerAdminCommandType commandType,
            string message,
            ulong activeSeed)
        {
            ServerAdminCommandStatus safeStatus = status == ServerAdminCommandStatus.Succeeded
                ? ServerAdminCommandStatus.InvalidArgument
                : status;
            return new ServerAdminCommandResult(safeStatus, commandType, message, 0, string.Empty, activeSeed);
        }
    }

    /// <summary>Connected peer metadata tracked by <see cref="ServerAdminCommandMachine"/>.</summary>
    /// <remarks>
    /// Pre: peerId &gt; 0; accountId non-empty.
    /// Post: immutable record.
    /// Side effects: none.
    /// </remarks>
    public readonly struct ServerPeerRecord
    {
        /// <summary>Creates a peer record.</summary>
        /// <remarks>
        /// Pre: none (null strings normalized to empty).
        /// Post: properties equal arguments.
        /// Side effects: none.
        /// </remarks>
        public ServerPeerRecord(int peerId, string accountId, string displayName, ServerAdminRole role)
        {
            PeerId = peerId;
            AccountId = accountId ?? string.Empty;
            DisplayName = displayName ?? string.Empty;
            Role = role;
        }

        /// <summary>Session-unique positive peer id.</summary>
        public int PeerId { get; }

        /// <summary>Canonical account identifier.</summary>
        public string AccountId { get; }

        /// <summary>Player display name.</summary>
        public string DisplayName { get; }

        /// <summary>Administrative privilege role assigned to this peer.</summary>
        public ServerAdminRole Role { get; }
    }

    /// <summary>Immutable audit trail record for every evaluated admin command.</summary>
    /// <remarks>
    /// Pre: constructed by <see cref="ServerAdminCommandMachine"/>.
    /// Post: immutable.
    /// Side effects: none.
    /// </remarks>
    public readonly struct ServerAdminAuditEntry
    {
        /// <summary>Creates an audit log entry.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: properties equal arguments.
        /// Side effects: none.
        /// </remarks>
        public ServerAdminAuditEntry(
            string actorAccountId,
            ServerAdminRole actorRole,
            string rawCommand,
            ServerAdminCommandStatus status,
            string message)
        {
            ActorAccountId = actorAccountId ?? string.Empty;
            ActorRole = actorRole;
            RawCommand = rawCommand ?? string.Empty;
            Status = status;
            Message = message ?? string.Empty;
        }

        /// <summary>Account id of the operator who issued the command.</summary>
        public string ActorAccountId { get; }

        /// <summary>Privilege role evaluated for the actor.</summary>
        public ServerAdminRole ActorRole { get; }

        /// <summary>Raw command line submitted.</summary>
        public string RawCommand { get; }

        /// <summary>Resulting status code.</summary>
        public ServerAdminCommandStatus Status { get; }

        /// <summary>Outcome diagnostic message.</summary>
        public string Message { get; }
    }

    /// <summary>Operational status snapshot produced by the <c>status</c> admin command.</summary>
    /// <remarks>
    /// Pre: constructed by <see cref="ServerAdminCommandMachine.GetStatusSnapshot"/>.
    /// Post: immutable snapshot of current server ops counters.
    /// Side effects: none.
    /// </remarks>
    public readonly struct ServerOpsStatusSnapshot
    {
        /// <summary>Creates a server status snapshot.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: properties match arguments.
        /// Side effects: none.
        /// </remarks>
        public ServerOpsStatusSnapshot(
            ulong activeSeed,
            uint seedRotationCount,
            int connectedPeerCount,
            int maxPlayers,
            int bannedCount,
            bool whitelistEnabled,
            int whitelistCount,
            int tickRateHz)
        {
            ActiveSeed = activeSeed;
            SeedRotationCount = seedRotationCount;
            ConnectedPeerCount = connectedPeerCount;
            MaxPlayers = maxPlayers;
            BannedCount = bannedCount;
            WhitelistEnabled = whitelistEnabled;
            WhitelistCount = whitelistCount;
            TickRateHz = tickRateHz;
        }

        /// <summary>Current authoritative planet seed.</summary>
        public ulong ActiveSeed { get; }

        /// <summary>Number of deterministic seed rotations performed.</summary>
        public uint SeedRotationCount { get; }

        /// <summary>Current connected peer count.</summary>
        public int ConnectedPeerCount { get; }

        /// <summary>Configured maximum player capacity (1..4).</summary>
        public int MaxPlayers { get; }

        /// <summary>Number of banned accounts.</summary>
        public int BannedCount { get; }

        /// <summary>Whether whitelist admission gating is enabled.</summary>
        public bool WhitelistEnabled { get; }

        /// <summary>Number of accounts currently on the whitelist.</summary>
        public int WhitelistCount { get; }

        /// <summary>Configured server tick rate in Hz.</summary>
        public int TickRateHz { get; }
    }

    /// <summary>Fail-closed parser for Dedicated Server admin command lines (P6-08).</summary>
    /// <remarks>
    /// Pre: none.
    /// Post: pure deterministic parser; never throws unhandled exceptions on arbitrary input.
    /// Side effects: none.
    /// </remarks>
    public static class ServerAdminCommandParser
    {
        /// <summary>Maximum accepted command line length in characters.</summary>
        public const int MaxCommandLength = 256;

        /// <summary>Maximum allowed account identifier length.</summary>
        public const int MaxAccountIdLength = 64;

        /// <summary>Parses a raw admin command string fail-closed.</summary>
        /// <remarks>
        /// Pre: none (null, empty, overlong, or malformed lines safely return false).
        /// Post: returns true with a fully populated <paramref name="command"/> iff syntax is valid; never throws.
        /// Side effects: none.
        /// </remarks>
        public static bool TryParse(string rawLine, out ServerAdminCommand command, out string error)
        {
            command = default;
            if (string.IsNullOrWhiteSpace(rawLine))
            {
                error = "Command line is empty.";
                return false;
            }

            if (rawLine.Length > MaxCommandLength)
            {
                error = "Command line exceeds maximum length.";
                return false;
            }

            for (int i = 0; i < rawLine.Length; i++)
            {
                if (char.IsControl(rawLine[i]))
                {
                    error = "Command line contains control characters.";
                    return false;
                }
            }

            string trimmed = rawLine.Trim();
            if (trimmed.StartsWith("/", StringComparison.Ordinal))
            {
                trimmed = trimmed.Substring(1).Trim();
            }

            if (trimmed.Length == 0)
            {
                error = "Command verb is missing.";
                return false;
            }

            string[] tokens = trimmed.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length == 0)
            {
                error = "Command verb is missing.";
                return false;
            }

            string verb = tokens[0].ToLowerInvariant();
            switch (verb)
            {
                case "status":
                    if (tokens.Length != 1)
                    {
                        error = "status takes no arguments.";
                        return false;
                    }

                    command = new ServerAdminCommand(
                        ServerAdminCommandType.Status,
                        WhitelistSubCommand.None,
                        0,
                        string.Empty,
                        0UL,
                        false,
                        string.Empty,
                        trimmed);
                    error = string.Empty;
                    return true;

                case "kick":
                    if (tokens.Length < 2)
                    {
                        error = "Usage: kick <peerId> [reason]";
                        return false;
                    }

                    if (!int.TryParse(tokens[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int peerId))
                    {
                        error = "Invalid peerId integer.";
                        return false;
                    }

                    string kickReason = tokens.Length > 2 ? JoinTail(tokens, 2) : string.Empty;
                    command = new ServerAdminCommand(
                        ServerAdminCommandType.Kick,
                        WhitelistSubCommand.None,
                        peerId,
                        string.Empty,
                        0UL,
                        false,
                        kickReason,
                        trimmed);
                    error = string.Empty;
                    return true;

                case "ban":
                    if (tokens.Length < 2)
                    {
                        error = "Usage: ban <accountId> [reason]";
                        return false;
                    }

                    if (!IsValidAccountId(tokens[1]))
                    {
                        error = "Invalid accountId format.";
                        return false;
                    }

                    string banReason = tokens.Length > 2 ? JoinTail(tokens, 2) : string.Empty;
                    command = new ServerAdminCommand(
                        ServerAdminCommandType.Ban,
                        WhitelistSubCommand.None,
                        0,
                        tokens[1],
                        0UL,
                        false,
                        banReason,
                        trimmed);
                    error = string.Empty;
                    return true;

                case "unban":
                    if (tokens.Length != 2)
                    {
                        error = "Usage: unban <accountId>";
                        return false;
                    }

                    if (!IsValidAccountId(tokens[1]))
                    {
                        error = "Invalid accountId format.";
                        return false;
                    }

                    command = new ServerAdminCommand(
                        ServerAdminCommandType.Unban,
                        WhitelistSubCommand.None,
                        0,
                        tokens[1],
                        0UL,
                        false,
                        string.Empty,
                        trimmed);
                    error = string.Empty;
                    return true;

                case "seed":
                    if (tokens.Length != 2)
                    {
                        error = "Usage: seed <positiveUlong|rotate>";
                        return false;
                    }

                    if (string.Equals(tokens[1], "rotate", StringComparison.OrdinalIgnoreCase))
                    {
                        command = new ServerAdminCommand(
                            ServerAdminCommandType.Seed,
                            WhitelistSubCommand.None,
                            0,
                            string.Empty,
                            0UL,
                            true,
                            string.Empty,
                            trimmed);
                        error = string.Empty;
                        return true;
                    }

                    if (!ulong.TryParse(tokens[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong seedVal) ||
                        seedVal == 0UL)
                    {
                        error = "Seed must be a positive 64-bit unsigned integer or 'rotate'.";
                        return false;
                    }

                    command = new ServerAdminCommand(
                        ServerAdminCommandType.Seed,
                        WhitelistSubCommand.None,
                        0,
                        string.Empty,
                        seedVal,
                        false,
                        string.Empty,
                        trimmed);
                    error = string.Empty;
                    return true;

                case "whitelist":
                    return TryParseWhitelist(tokens, trimmed, out command, out error);

                default:
                    error = "Unknown command verb: " + verb;
                    return false;
            }
        }

        /// <summary>Validates whether <paramref name="accountId"/> is a well-formed account identifier.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns true iff accountId is 1..64 ASCII characters in [A-Za-z0-9_.-].
        /// Side effects: none.
        /// </remarks>
        public static bool IsValidAccountId(string accountId)
        {
            if (string.IsNullOrEmpty(accountId) || accountId.Length > MaxAccountIdLength)
            {
                return false;
            }

            for (int i = 0; i < accountId.Length; i++)
            {
                char c = accountId[i];
                bool ok = (c >= 'a' && c <= 'z') ||
                          (c >= 'A' && c <= 'Z') ||
                          (c >= '0' && c <= '9') ||
                          c == '_' || c == '-' || c == '.';
                if (!ok)
                {
                    return false;
                }
            }

            return true;
        }

        private static bool TryParseWhitelist(
            string[] tokens,
            string trimmed,
            out ServerAdminCommand command,
            out string error)
        {
            command = default;
            if (tokens.Length < 2)
            {
                error = "Usage: whitelist <on|off|list|add <accountId>|remove <accountId>>";
                return false;
            }

            string sub = tokens[1].ToLowerInvariant();
            switch (sub)
            {
                case "on":
                case "enable":
                    if (tokens.Length != 2)
                    {
                        error = "whitelist on takes no extra arguments.";
                        return false;
                    }

                    command = new ServerAdminCommand(
                        ServerAdminCommandType.Whitelist,
                        WhitelistSubCommand.Enable,
                        0,
                        string.Empty,
                        0UL,
                        false,
                        string.Empty,
                        trimmed);
                    error = string.Empty;
                    return true;

                case "off":
                case "disable":
                    if (tokens.Length != 2)
                    {
                        error = "whitelist off takes no extra arguments.";
                        return false;
                    }

                    command = new ServerAdminCommand(
                        ServerAdminCommandType.Whitelist,
                        WhitelistSubCommand.Disable,
                        0,
                        string.Empty,
                        0UL,
                        false,
                        string.Empty,
                        trimmed);
                    error = string.Empty;
                    return true;

                case "list":
                    if (tokens.Length != 2)
                    {
                        error = "whitelist list takes no extra arguments.";
                        return false;
                    }

                    command = new ServerAdminCommand(
                        ServerAdminCommandType.Whitelist,
                        WhitelistSubCommand.List,
                        0,
                        string.Empty,
                        0UL,
                        false,
                        string.Empty,
                        trimmed);
                    error = string.Empty;
                    return true;

                case "add":
                    if (tokens.Length != 3 || !IsValidAccountId(tokens[2]))
                    {
                        error = "Usage: whitelist add <validAccountId>";
                        return false;
                    }

                    command = new ServerAdminCommand(
                        ServerAdminCommandType.Whitelist,
                        WhitelistSubCommand.Add,
                        0,
                        tokens[2],
                        0UL,
                        false,
                        string.Empty,
                        trimmed);
                    error = string.Empty;
                    return true;

                case "remove":
                    if (tokens.Length != 3 || !IsValidAccountId(tokens[2]))
                    {
                        error = "Usage: whitelist remove <validAccountId>";
                        return false;
                    }

                    command = new ServerAdminCommand(
                        ServerAdminCommandType.Whitelist,
                        WhitelistSubCommand.Remove,
                        0,
                        tokens[2],
                        0UL,
                        false,
                        string.Empty,
                        trimmed);
                    error = string.Empty;
                    return true;

                default:
                    error = "Unknown whitelist sub-command: " + sub;
                    return false;
            }
        }

        private static string JoinTail(string[] tokens, int startIndex)
        {
            if (startIndex >= tokens.Length)
            {
                return string.Empty;
            }

            return string.Join(" ", tokens, startIndex, tokens.Length - startIndex);
        }
    }

    /// <summary>
    /// Authoritative Dedicated Server administrative command state machine with role-based permissions,
    /// ban/whitelist admission control, deterministic seed rotation, and fail-closed target handling (P6-08).
    /// </summary>
    /// <remarks>
    /// Pre: construct with a validated <see cref="DedicatedServerConfig"/> (null safely falls back to hardened defaults).
    /// Post: enforces role hierarchy and never throws unhandled exceptions on malformed commands or invalid targets.
    /// Side effects: mutates in-memory peer, ban, whitelist, seed, and audit log collections.
    /// </remarks>
    public sealed class ServerAdminCommandMachine
    {
        private readonly Dictionary<int, ServerPeerRecord> _connectedPeers = new Dictionary<int, ServerPeerRecord>();
        private readonly HashSet<string> _bannedAccounts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _whitelistedAccounts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly List<ServerAdminAuditEntry> _auditLog = new List<ServerAdminAuditEntry>();
        private readonly DedicatedServerSeedRotationRule _seedRule;
        private readonly int _maxPlayers;
        private readonly int _tickRateHz;
        private ulong _activeSeed;
        private uint _seedRotationCount;
        private bool _whitelistEnabled;

        /// <summary>Creates an admin command state machine initialized from a validated <see cref="DedicatedServerConfig"/>.</summary>
        /// <remarks>
        /// Pre: config is normally produced by <see cref="DedicatedServerConfigParser"/> (null falls back safely to defaults).
        /// Post: active seed, whitelist toggle, max players, and tick rate match config.
        /// Side effects: allocates internal state collections.
        /// </remarks>
        public ServerAdminCommandMachine(DedicatedServerConfig config)
        {
            if (config != null)
            {
                _seedRule = config.SeedRotation;
                _activeSeed = config.SeedRotation.InitialSeed == 0UL ? 1UL : config.SeedRotation.InitialSeed;
                _maxPlayers = config.MaxPlayers;
                _tickRateHz = config.TickRateHz;
                _whitelistEnabled = config.WhitelistEnabled;
            }
            else
            {
                _seedRule = new DedicatedServerSeedRotationRule(SeedRotationPolicy.Fixed, 0, 1UL);
                _activeSeed = 1UL;
                _maxPlayers = DedicatedServerConfig.MaxPlayersLimit;
                _tickRateHz = DedicatedServerConfig.DefaultTickRateHz;
                _whitelistEnabled = false;
            }
        }

        /// <summary>Current authoritative planet seed.</summary>
        public ulong ActiveSeed => _activeSeed;

        /// <summary>Whether account whitelist gating is currently active.</summary>
        public bool WhitelistEnabled => _whitelistEnabled;

        /// <summary>Current connected peer count.</summary>
        public int ConnectedPeerCount => _connectedPeers.Count;

        /// <summary>Immutable view of all evaluated admin command audit records.</summary>
        public IReadOnlyList<ServerAdminAuditEntry> AuditLog => _auditLog;

        /// <summary>Checks whether <paramref name="accountId"/> is allowed to join under current ban and whitelist state.</summary>
        /// <remarks>
        /// Pre: none (null or malformed accountId is safely denied fail-closed).
        /// Post: returns true iff accountId is valid, not banned, and whitelisted (when whitelist is enabled).
        /// Side effects: none.
        /// </remarks>
        public bool CanAdmitAccount(string accountId, out string denyReason)
        {
            if (!ServerAdminCommandParser.IsValidAccountId(accountId))
            {
                denyReason = "Invalid account identifier.";
                return false;
            }

            if (_bannedAccounts.Contains(accountId))
            {
                denyReason = "Account is banned.";
                return false;
            }

            if (_whitelistEnabled && !_whitelistedAccounts.Contains(accountId))
            {
                denyReason = "Account is not whitelisted.";
                return false;
            }

            denyReason = string.Empty;
            return true;
        }

        /// <summary>Registers a newly admitted peer into the operational roster.</summary>
        /// <remarks>
        /// Pre: peerId &gt; 0; accountId valid and admitted; connected count &lt; maxPlayers.
        /// Post: returns true and tracks peer iff all admission and capacity checks succeed; never throws.
        /// Side effects: adds entry to connected peer table on success.
        /// </remarks>
        public bool TryRegisterPeer(int peerId, string accountId, string displayName, ServerAdminRole role, out string error)
        {
            if (peerId <= 0)
            {
                error = "PeerId must be positive.";
                return false;
            }

            if (!CanAdmitAccount(accountId, out string denyReason))
            {
                error = denyReason;
                return false;
            }

            if (_connectedPeers.ContainsKey(peerId))
            {
                error = "PeerId is already connected.";
                return false;
            }

            if (_connectedPeers.Count >= _maxPlayers)
            {
                error = "Server is at maximum player capacity.";
                return false;
            }

            string safeName = string.IsNullOrWhiteSpace(displayName) ? accountId : displayName.Trim();
            _connectedPeers.Add(peerId, new ServerPeerRecord(peerId, accountId, safeName, role));
            error = string.Empty;
            return true;
        }

        /// <summary>Removes a peer from the connected roster.</summary>
        /// <remarks>
        /// Pre: none (invalid or absent peerId safely returns false).
        /// Post: returns true iff the peer was previously connected.
        /// Side effects: removes peer from connected peer table if present.
        /// </remarks>
        public bool DisconnectPeer(int peerId)
        {
            return _connectedPeers.Remove(peerId);
        }

        /// <summary>Checks whether <paramref name="peerId"/> is currently connected.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns true iff peerId is in the connected peer table.
        /// Side effects: none.
        /// </remarks>
        public bool IsPeerConnected(int peerId)
        {
            return _connectedPeers.ContainsKey(peerId);
        }

        /// <summary>Checks whether <paramref name="accountId"/> is currently banned.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns true iff accountId is valid and present in the ban list.
        /// Side effects: none.
        /// </remarks>
        public bool IsAccountBanned(string accountId)
        {
            return !string.IsNullOrEmpty(accountId) && _bannedAccounts.Contains(accountId);
        }

        /// <summary>Checks whether <paramref name="accountId"/> is currently on the whitelist.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns true iff accountId is valid and present in the whitelist.
        /// Side effects: none.
        /// </remarks>
        public bool IsAccountWhitelisted(string accountId)
        {
            return !string.IsNullOrEmpty(accountId) && _whitelistedAccounts.Contains(accountId);
        }

        /// <summary>Returns an immutable snapshot of current Dedicated Server operational counters.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: reflects current seed, rotation count, connected peers, bans, and whitelist state.
        /// Side effects: none.
        /// </remarks>
        public ServerOpsStatusSnapshot GetStatusSnapshot()
        {
            return new ServerOpsStatusSnapshot(
                _activeSeed,
                _seedRotationCount,
                _connectedPeers.Count,
                _maxPlayers,
                _bannedAccounts.Count,
                _whitelistEnabled,
                _whitelistedAccounts.Count,
                _tickRateHz);
        }

        /// <summary>Parses, authorizes, and executes an administrative command fail-closed.</summary>
        /// <remarks>
        /// Pre: none (arbitrary actorAccountId, invalid role enum values, or malformed rawCommand are safely handled).
        /// Post: returns structured <see cref="ServerAdminCommandResult"/> and appends an audit entry; never throws.
        /// Side effects: may disconnect peers, update ban/whitelist sets, rotate/set seed, and append to <see cref="AuditLog"/>.
        /// </remarks>
        public ServerAdminCommandResult Execute(string actorAccountId, ServerAdminRole actorRole, string rawCommand)
        {
            string safeActor = actorAccountId ?? string.Empty;
            string safeRaw = rawCommand ?? string.Empty;

            if (!ServerAdminCommandParser.TryParse(rawCommand, out ServerAdminCommand cmd, out string parseError))
            {
                return RecordAndReturn(
                    safeActor,
                    actorRole,
                    safeRaw,
                    ServerAdminCommandResult.Fail(
                        ServerAdminCommandStatus.ParseError,
                        ServerAdminCommandType.Unknown,
                        parseError,
                        _activeSeed));
            }

            ServerAdminRole requiredRole = GetRequiredRole(in cmd);
            if (!IsRoleDefined(actorRole) || actorRole < requiredRole)
            {
                return RecordAndReturn(
                    safeActor,
                    actorRole,
                    cmd.RawCommand,
                    ServerAdminCommandResult.Fail(
                        ServerAdminCommandStatus.PermissionDenied,
                        cmd.Type,
                        "Role " + actorRole + " lacks required privilege " + requiredRole + " for " + cmd.Type + ".",
                        _activeSeed));
            }

            ServerAdminCommandResult result;
            switch (cmd.Type)
            {
                case ServerAdminCommandType.Status:
                    result = ExecuteStatus();
                    break;
                case ServerAdminCommandType.Kick:
                    result = ExecuteKick(safeActor, actorRole, in cmd);
                    break;
                case ServerAdminCommandType.Ban:
                    result = ExecuteBan(safeActor, actorRole, in cmd);
                    break;
                case ServerAdminCommandType.Unban:
                    result = ExecuteUnban(in cmd);
                    break;
                case ServerAdminCommandType.Seed:
                    result = ExecuteSeed(in cmd);
                    break;
                case ServerAdminCommandType.Whitelist:
                    result = ExecuteWhitelist(in cmd);
                    break;
                default:
                    result = ServerAdminCommandResult.Fail(
                        ServerAdminCommandStatus.ParseError,
                        ServerAdminCommandType.Unknown,
                        "Unsupported command.",
                        _activeSeed);
                    break;
            }

            return RecordAndReturn(safeActor, actorRole, cmd.RawCommand, result);
        }

        private ServerAdminCommandResult ExecuteStatus()
        {
            ServerOpsStatusSnapshot snap = GetStatusSnapshot();
            string msg = string.Format(
                CultureInfo.InvariantCulture,
                "peers={0}/{1} seed={2} rotations={3} bans={4} whitelist={5}({6}) tick={7}Hz",
                snap.ConnectedPeerCount,
                snap.MaxPlayers,
                snap.ActiveSeed,
                snap.SeedRotationCount,
                snap.BannedCount,
                snap.WhitelistEnabled ? "on" : "off",
                snap.WhitelistCount,
                snap.TickRateHz);
            return ServerAdminCommandResult.Ok(ServerAdminCommandType.Status, msg, _activeSeed);
        }

        private ServerAdminCommandResult ExecuteKick(string actorAccountId, ServerAdminRole actorRole, in ServerAdminCommand cmd)
        {
            if (cmd.TargetPeerId <= 0)
            {
                return ServerAdminCommandResult.Fail(
                    ServerAdminCommandStatus.InvalidTarget,
                    ServerAdminCommandType.Kick,
                    "Target peerId must be positive.",
                    _activeSeed);
            }

            if (!_connectedPeers.TryGetValue(cmd.TargetPeerId, out ServerPeerRecord target))
            {
                return ServerAdminCommandResult.Fail(
                    ServerAdminCommandStatus.TargetNotFound,
                    ServerAdminCommandType.Kick,
                    "Peer " + cmd.TargetPeerId.ToString(CultureInfo.InvariantCulture) + " is not connected.",
                    _activeSeed);
            }

            if (string.Equals(target.AccountId, actorAccountId, StringComparison.OrdinalIgnoreCase))
            {
                return ServerAdminCommandResult.Fail(
                    ServerAdminCommandStatus.TargetProtected,
                    ServerAdminCommandType.Kick,
                    "Cannot kick self.",
                    _activeSeed);
            }

            if (target.Role >= actorRole && actorRole != ServerAdminRole.SuperAdmin)
            {
                return ServerAdminCommandResult.Fail(
                    ServerAdminCommandStatus.TargetProtected,
                    ServerAdminCommandType.Kick,
                    "Cannot kick peer with equal or higher role.",
                    _activeSeed);
            }

            if (target.Role == ServerAdminRole.SuperAdmin)
            {
                return ServerAdminCommandResult.Fail(
                    ServerAdminCommandStatus.TargetProtected,
                    ServerAdminCommandType.Kick,
                    "Cannot kick SuperAdmin peer.",
                    _activeSeed);
            }

            _connectedPeers.Remove(cmd.TargetPeerId);
            string suffix = string.IsNullOrEmpty(cmd.Reason) ? string.Empty : " (" + cmd.Reason + ")";
            return ServerAdminCommandResult.Ok(
                ServerAdminCommandType.Kick,
                "Kicked peer " + cmd.TargetPeerId.ToString(CultureInfo.InvariantCulture) + suffix,
                _activeSeed,
                cmd.TargetPeerId,
                target.AccountId);
        }

        private ServerAdminCommandResult ExecuteBan(string actorAccountId, ServerAdminRole actorRole, in ServerAdminCommand cmd)
        {
            if (!ServerAdminCommandParser.IsValidAccountId(cmd.TargetAccountId))
            {
                return ServerAdminCommandResult.Fail(
                    ServerAdminCommandStatus.InvalidTarget,
                    ServerAdminCommandType.Ban,
                    "Invalid target accountId.",
                    _activeSeed);
            }

            if (string.Equals(cmd.TargetAccountId, actorAccountId, StringComparison.OrdinalIgnoreCase))
            {
                return ServerAdminCommandResult.Fail(
                    ServerAdminCommandStatus.TargetProtected,
                    ServerAdminCommandType.Ban,
                    "Cannot ban self.",
                    _activeSeed);
            }

            int connectedTargetPeerId = 0;
            foreach (KeyValuePair<int, ServerPeerRecord> kv in _connectedPeers)
            {
                if (string.Equals(kv.Value.AccountId, cmd.TargetAccountId, StringComparison.OrdinalIgnoreCase))
                {
                    if (kv.Value.Role >= actorRole && actorRole != ServerAdminRole.SuperAdmin)
                    {
                        return ServerAdminCommandResult.Fail(
                            ServerAdminCommandStatus.TargetProtected,
                            ServerAdminCommandType.Ban,
                            "Cannot ban account with equal or higher role.",
                            _activeSeed);
                    }

                    if (kv.Value.Role == ServerAdminRole.SuperAdmin)
                    {
                        return ServerAdminCommandResult.Fail(
                            ServerAdminCommandStatus.TargetProtected,
                            ServerAdminCommandType.Ban,
                            "Cannot ban SuperAdmin account.",
                            _activeSeed);
                    }

                    connectedTargetPeerId = kv.Key;
                    break;
                }
            }

            if (_bannedAccounts.Contains(cmd.TargetAccountId))
            {
                return ServerAdminCommandResult.Fail(
                    ServerAdminCommandStatus.AlreadyInState,
                    ServerAdminCommandType.Ban,
                    "Account is already banned.",
                    _activeSeed);
            }

            _bannedAccounts.Add(cmd.TargetAccountId);
            if (connectedTargetPeerId > 0)
            {
                _connectedPeers.Remove(connectedTargetPeerId);
            }

            string suffix = string.IsNullOrEmpty(cmd.Reason) ? string.Empty : " (" + cmd.Reason + ")";
            return ServerAdminCommandResult.Ok(
                ServerAdminCommandType.Ban,
                "Banned account " + cmd.TargetAccountId + suffix,
                _activeSeed,
                connectedTargetPeerId,
                cmd.TargetAccountId);
        }

        private ServerAdminCommandResult ExecuteUnban(in ServerAdminCommand cmd)
        {
            if (!ServerAdminCommandParser.IsValidAccountId(cmd.TargetAccountId))
            {
                return ServerAdminCommandResult.Fail(
                    ServerAdminCommandStatus.InvalidTarget,
                    ServerAdminCommandType.Unban,
                    "Invalid target accountId.",
                    _activeSeed);
            }

            if (!_bannedAccounts.Remove(cmd.TargetAccountId))
            {
                return ServerAdminCommandResult.Fail(
                    ServerAdminCommandStatus.TargetNotFound,
                    ServerAdminCommandType.Unban,
                    "Account is not banned.",
                    _activeSeed);
            }

            return ServerAdminCommandResult.Ok(
                ServerAdminCommandType.Unban,
                "Unbanned account " + cmd.TargetAccountId,
                _activeSeed,
                0,
                cmd.TargetAccountId);
        }

        private ServerAdminCommandResult ExecuteSeed(in ServerAdminCommand cmd)
        {
            if (cmd.RotateSeed)
            {
                _activeSeed = _seedRule.ComputeNextSeed(_activeSeed, _seedRotationCount);
                _seedRotationCount++;
                return ServerAdminCommandResult.Ok(
                    ServerAdminCommandType.Seed,
                    "Rotated seed to " + _activeSeed.ToString(CultureInfo.InvariantCulture),
                    _activeSeed);
            }

            if (cmd.SeedValue == 0UL)
            {
                return ServerAdminCommandResult.Fail(
                    ServerAdminCommandStatus.InvalidArgument,
                    ServerAdminCommandType.Seed,
                    "Seed must be positive.",
                    _activeSeed);
            }

            _activeSeed = cmd.SeedValue;
            return ServerAdminCommandResult.Ok(
                ServerAdminCommandType.Seed,
                "Updated active seed to " + _activeSeed.ToString(CultureInfo.InvariantCulture),
                _activeSeed);
        }

        private ServerAdminCommandResult ExecuteWhitelist(in ServerAdminCommand cmd)
        {
            switch (cmd.WhitelistSubCommand)
            {
                case WhitelistSubCommand.Enable:
                    if (_whitelistEnabled)
                    {
                        return ServerAdminCommandResult.Fail(
                            ServerAdminCommandStatus.AlreadyInState,
                            ServerAdminCommandType.Whitelist,
                            "Whitelist is already enabled.",
                            _activeSeed);
                    }

                    _whitelistEnabled = true;
                    return ServerAdminCommandResult.Ok(ServerAdminCommandType.Whitelist, "Whitelist enabled.", _activeSeed);

                case WhitelistSubCommand.Disable:
                    if (!_whitelistEnabled)
                    {
                        return ServerAdminCommandResult.Fail(
                            ServerAdminCommandStatus.AlreadyInState,
                            ServerAdminCommandType.Whitelist,
                            "Whitelist is already disabled.",
                            _activeSeed);
                    }

                    _whitelistEnabled = false;
                    return ServerAdminCommandResult.Ok(ServerAdminCommandType.Whitelist, "Whitelist disabled.", _activeSeed);

                case WhitelistSubCommand.Add:
                    if (!_whitelistedAccounts.Add(cmd.TargetAccountId))
                    {
                        return ServerAdminCommandResult.Fail(
                            ServerAdminCommandStatus.AlreadyInState,
                            ServerAdminCommandType.Whitelist,
                            "Account is already whitelisted.",
                            _activeSeed);
                    }

                    return ServerAdminCommandResult.Ok(
                        ServerAdminCommandType.Whitelist,
                        "Added " + cmd.TargetAccountId + " to whitelist.",
                        _activeSeed,
                        0,
                        cmd.TargetAccountId);

                case WhitelistSubCommand.Remove:
                    if (!_whitelistedAccounts.Remove(cmd.TargetAccountId))
                    {
                        return ServerAdminCommandResult.Fail(
                            ServerAdminCommandStatus.TargetNotFound,
                            ServerAdminCommandType.Whitelist,
                            "Account is not on whitelist.",
                            _activeSeed);
                    }

                    return ServerAdminCommandResult.Ok(
                        ServerAdminCommandType.Whitelist,
                        "Removed " + cmd.TargetAccountId + " from whitelist.",
                        _activeSeed,
                        0,
                        cmd.TargetAccountId);

                case WhitelistSubCommand.List:
                    var sorted = new List<string>(_whitelistedAccounts);
                    sorted.Sort(StringComparer.OrdinalIgnoreCase);
                    string listText = sorted.Count == 0 ? "(empty)" : string.Join(",", sorted);
                    return ServerAdminCommandResult.Ok(
                        ServerAdminCommandType.Whitelist,
                        "whitelist=" + (_whitelistEnabled ? "on" : "off") + " entries=" + listText,
                        _activeSeed);

                default:
                    return ServerAdminCommandResult.Fail(
                        ServerAdminCommandStatus.ParseError,
                        ServerAdminCommandType.Whitelist,
                        "Unknown whitelist sub-command.",
                        _activeSeed);
            }
        }

        private static ServerAdminRole GetRequiredRole(in ServerAdminCommand cmd)
        {
            switch (cmd.Type)
            {
                case ServerAdminCommandType.Status:
                case ServerAdminCommandType.Kick:
                    return ServerAdminRole.Moderator;
                case ServerAdminCommandType.Ban:
                case ServerAdminCommandType.Unban:
                    return ServerAdminRole.Admin;
                case ServerAdminCommandType.Seed:
                    return ServerAdminRole.SuperAdmin;
                case ServerAdminCommandType.Whitelist:
                    return cmd.WhitelistSubCommand == WhitelistSubCommand.List
                        ? ServerAdminRole.Moderator
                        : ServerAdminRole.Admin;
                default:
                    return ServerAdminRole.SuperAdmin;
            }
        }

        private static bool IsRoleDefined(ServerAdminRole role)
        {
            return role >= ServerAdminRole.None && role <= ServerAdminRole.SuperAdmin;
        }

        private ServerAdminCommandResult RecordAndReturn(
            string actorAccountId,
            ServerAdminRole actorRole,
            string rawCommand,
            ServerAdminCommandResult result)
        {
            _auditLog.Add(new ServerAdminAuditEntry(actorAccountId, actorRole, rawCommand, result.Status, result.Message));
            return result;
        }
    }
}
