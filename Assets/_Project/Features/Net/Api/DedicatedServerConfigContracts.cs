using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Cosmimera.Core.Random;

namespace Cosmimera.Net.Api
{
    /// <summary>Error codes returned by fail-closed Dedicated Server configuration parsing and validation (P6-08).</summary>
    public enum DedicatedServerConfigErrorCode
    {
        /// <summary>Configuration passed all validation checks.</summary>
        None = 0,

        /// <summary>Configuration text was null, empty, or contained no directives.</summary>
        NullOrEmptyInput = 1,

        /// <summary>A configuration line did not match <c>key = value</c> syntax.</summary>
        MalformedLine = 2,

        /// <summary>A configuration key appeared more than once.</summary>
        DuplicateKey = 3,

        /// <summary>An unrecognized configuration key was present (fail-closed).</summary>
        UnknownKey = 4,

        /// <summary>Listen port is outside the allowed non-privileged range (1024..65535).</summary>
        InvalidPort = 5,

        /// <summary>LAN discovery port is outside 0 or 1024..65535.</summary>
        InvalidDiscoveryPort = 6,

        /// <summary>Discovery port collides with the TCP listen port.</summary>
        PortCollision = 7,

        /// <summary>A plaintext password key or unhashed password value was supplied.</summary>
        PlaintextPasswordForbidden = 8,

        /// <summary>Password hash did not match an accepted structured hash format.</summary>
        InvalidPasswordHash = 9,

        /// <summary>Maximum player count is outside the allowed range (1..4).</summary>
        InvalidMaxPlayers = 10,

        /// <summary>Server tick rate is outside the allowed range (10..120 Hz).</summary>
        InvalidTickRate = 11,

        /// <summary>Planet seed is missing, zero, or not a valid 64-bit unsigned integer.</summary>
        InvalidSeed = 12,

        /// <summary>Seed rotation policy is not a recognized policy value.</summary>
        InvalidSeedRotationPolicy = 13,

        /// <summary>Seed rotation interval is incompatible with the selected policy or out of bounds.</summary>
        InvalidSeedRotationInterval = 14,

        /// <summary>Room name is empty, too long, or contains control characters.</summary>
        InvalidRoomName = 15,

        /// <summary>Planet type identifier is empty, too long, or contains invalid characters.</summary>
        InvalidPlanetType = 16,

        /// <summary>Game mode is not a supported value (<c>coop</c> or <c>pvp</c>).</summary>
        InvalidGameMode = 17,

        /// <summary>Boolean configuration value was not <c>true</c> or <c>false</c>.</summary>
        InvalidBoolean = 18,

        /// <summary>Packet size, rate, or bandwidth limit is outside safe bounds.</summary>
        InvalidNetworkLimit = 19,

        /// <summary>One or more required configuration fields were omitted.</summary>
        MissingRequiredField = 20,
    }

    /// <summary>Deterministic planet seed rotation schedule for a Dedicated Server (P6-08).</summary>
    public enum SeedRotationPolicy
    {
        /// <summary>Keep the configured initial seed indefinitely unless manually changed by an admin.</summary>
        Fixed = 0,

        /// <summary>Advance to a new deterministic seed after each completed run.</summary>
        PerRun = 1,

        /// <summary>Rotate the planet seed every configured interval in minutes.</summary>
        IntervalMinutes = 2,

        /// <summary>Rotate the planet seed once per UTC day.</summary>
        Daily = 3,
    }

    /// <summary>Validated seed rotation rule with deterministic next-seed derivation via <see cref="Pcg32"/>.</summary>
    /// <remarks>
    /// Pre: construct via validated configuration parser or constructor with initialSeed &gt; 0.
    /// Post: immutable value type; <see cref="ComputeNextSeed"/> is deterministic across platforms.
    /// Side effects: none.
    /// </remarks>
    public readonly struct DedicatedServerSeedRotationRule
    {
        /// <summary>Minimum allowed rotation interval in minutes for <see cref="SeedRotationPolicy.IntervalMinutes"/>.</summary>
        public const int MinIntervalMinutes = 5;

        /// <summary>Maximum allowed rotation interval in minutes (7 days).</summary>
        public const int MaxIntervalMinutes = 10080;

        private const ulong SeedRotationStream = 0x534D313253454544UL;

        /// <summary>Creates an immutable seed rotation rule.</summary>
        /// <remarks>
        /// Pre: policy is defined; initialSeed &gt; 0; intervalMinutes matches policy constraints.
        /// Post: properties equal arguments.
        /// Side effects: none.
        /// </remarks>
        public DedicatedServerSeedRotationRule(SeedRotationPolicy policy, int intervalMinutes, ulong initialSeed)
        {
            Policy = policy;
            IntervalMinutes = intervalMinutes;
            InitialSeed = initialSeed;
        }

        /// <summary>Configured rotation schedule.</summary>
        public SeedRotationPolicy Policy { get; }

        /// <summary>Rotation interval in minutes (positive only for <see cref="SeedRotationPolicy.IntervalMinutes"/>).</summary>
        public int IntervalMinutes { get; }

        /// <summary>Initial authoritative planet seed.</summary>
        public ulong InitialSeed { get; }

        /// <summary>Deterministically derives the next non-zero planet seed from <paramref name="currentSeed"/> and <paramref name="rotationIndex"/>.</summary>
        /// <remarks>
        /// Pre: none (any seed and rotationIndex are accepted safely).
        /// Post: returns a non-zero 64-bit seed reproducible on all platforms via <see cref="Pcg32"/>.
        /// Side effects: none.
        /// </remarks>
        public ulong ComputeNextSeed(ulong currentSeed, uint rotationIndex)
        {
            ulong baseSeed = currentSeed == 0UL ? (InitialSeed == 0UL ? 1UL : InitialSeed) : currentSeed;
            ulong stream = SeedRotationStream ^ ((ulong)rotationIndex + 1UL);
            var rng = new Pcg32(baseSeed, stream);
            ulong high = rng.NextUInt();
            ulong low = rng.NextUInt();
            ulong candidate = (high << 32) | low;
            if (candidate == 0UL || candidate == baseSeed)
            {
                candidate = baseSeed ^ 0x9E3779B97F4A7C15UL;
                if (candidate == 0UL)
                {
                    candidate = 1UL;
                }
            }

            return candidate;
        }
    }

    /// <summary>Unvalidated draft container for programmatic Dedicated Server configuration checks.</summary>
    /// <remarks>
    /// Pre: none (invalid fields are intentionally allowed for fail-closed validation).
    /// Post: immutable snapshot of raw candidate values.
    /// Side effects: none.
    /// </remarks>
    public readonly struct DedicatedServerConfigDraft
    {
        /// <summary>Creates a raw configuration draft for validation.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: properties store supplied raw values without throwing.
        /// Side effects: none.
        /// </remarks>
        public DedicatedServerConfigDraft(
            string roomName,
            int port,
            int discoveryPort,
            RoomGameMode mode,
            string planetTypeId,
            int maxPlayers,
            int tickRateHz,
            string passwordHash,
            SeedRotationPolicy seedRotationPolicy,
            int seedRotationIntervalMinutes,
            ulong initialSeed,
            bool whitelistEnabled,
            int maxPacketBytes,
            int maxPacketsPerSecond,
            int maxBytesPerSecond)
        {
            RoomName = roomName;
            Port = port;
            DiscoveryPort = discoveryPort;
            Mode = mode;
            PlanetTypeId = planetTypeId;
            MaxPlayers = maxPlayers;
            TickRateHz = tickRateHz;
            PasswordHash = passwordHash;
            SeedRotationPolicy = seedRotationPolicy;
            SeedRotationIntervalMinutes = seedRotationIntervalMinutes;
            InitialSeed = initialSeed;
            WhitelistEnabled = whitelistEnabled;
            MaxPacketBytes = maxPacketBytes;
            MaxPacketsPerSecond = maxPacketsPerSecond;
            MaxBytesPerSecond = maxBytesPerSecond;
        }

        /// <summary>Candidate room display name.</summary>
        public string RoomName { get; }

        /// <summary>Candidate TCP listen port.</summary>
        public int Port { get; }

        /// <summary>Candidate UDP discovery port (0 disables LAN broadcast).</summary>
        public int DiscoveryPort { get; }

        /// <summary>Candidate room game mode.</summary>
        public RoomGameMode Mode { get; }

        /// <summary>Candidate planet type identifier.</summary>
        public string PlanetTypeId { get; }

        /// <summary>Candidate maximum player count.</summary>
        public int MaxPlayers { get; }

        /// <summary>Candidate server simulation tick rate in Hz.</summary>
        public int TickRateHz { get; }

        /// <summary>Candidate structured password hash (empty for public server; plaintext forbidden).</summary>
        public string PasswordHash { get; }

        /// <summary>Candidate seed rotation policy.</summary>
        public SeedRotationPolicy SeedRotationPolicy { get; }

        /// <summary>Candidate seed rotation interval in minutes.</summary>
        public int SeedRotationIntervalMinutes { get; }

        /// <summary>Candidate initial planet seed.</summary>
        public ulong InitialSeed { get; }

        /// <summary>Candidate whitelist enforcement toggle.</summary>
        public bool WhitelistEnabled { get; }

        /// <summary>Candidate maximum wire packet size in bytes.</summary>
        public int MaxPacketBytes { get; }

        /// <summary>Candidate maximum incoming packets per peer per second.</summary>
        public int MaxPacketsPerSecond { get; }

        /// <summary>Candidate maximum incoming bytes per peer per second.</summary>
        public int MaxBytesPerSecond { get; }
    }

    /// <summary>Validated, immutable Dedicated Server operational configuration (P6-08).</summary>
    /// <remarks>
    /// Pre: obtain via <see cref="DedicatedServerConfigParser.ParseAndValidate"/> or <see cref="DedicatedServerConfigParser.Validate"/>.
    /// Post: all numeric, format, and security invariants hold.
    /// Side effects: none.
    /// </remarks>
    public sealed class DedicatedServerConfig
    {
        /// <summary>Minimum allowed non-privileged listen port.</summary>
        public const int MinPort = 1024;

        /// <summary>Maximum allowed TCP/UDP port.</summary>
        public const int MaxPort = 65535;

        /// <summary>Minimum allowed player capacity.</summary>
        public const int MinPlayers = 1;

        /// <summary>Maximum allowed player capacity (multiplayer.md: 1-4).</summary>
        public const int MaxPlayersLimit = NetRoomInfo.MaxSupportedPlayers;

        /// <summary>Minimum allowed authoritative tick rate in Hz.</summary>
        public const int MinTickRateHz = 10;

        /// <summary>Maximum allowed authoritative tick rate in Hz.</summary>
        public const int MaxTickRateHz = 120;

        /// <summary>Default authoritative tick rate in Hz.</summary>
        public const int DefaultTickRateHz = 30;

        /// <summary>Default maximum wire packet size in bytes.</summary>
        public const int DefaultMaxPacketBytes = 4096;

        /// <summary>Minimum allowed maximum packet size in bytes.</summary>
        public const int MinMaxPacketBytes = 64;

        /// <summary>Maximum allowed maximum packet size in bytes.</summary>
        public const int MaxAllowedPacketBytes = 65536;

        /// <summary>Default per-peer incoming packet rate cap per second.</summary>
        public const int DefaultMaxPacketsPerSecond = 60;

        /// <summary>Default per-peer incoming bandwidth cap in bytes per second.</summary>
        public const int DefaultMaxBytesPerSecond = 65536;

        /// <summary>Maximum allowed room name length.</summary>
        public const int MaxRoomNameLength = 64;

        /// <summary>Maximum allowed planet type identifier length.</summary>
        public const int MaxPlanetTypeLength = 64;

        internal DedicatedServerConfig(
            string roomName,
            int port,
            int discoveryPort,
            RoomGameMode mode,
            string planetTypeId,
            int maxPlayers,
            int tickRateHz,
            string passwordHash,
            DedicatedServerSeedRotationRule seedRotation,
            bool whitelistEnabled,
            int maxPacketBytes,
            int maxPacketsPerSecond,
            int maxBytesPerSecond)
        {
            RoomName = roomName;
            Port = port;
            DiscoveryPort = discoveryPort;
            Mode = mode;
            PlanetTypeId = planetTypeId;
            MaxPlayers = maxPlayers;
            TickRateHz = tickRateHz;
            PasswordHash = passwordHash;
            SeedRotation = seedRotation;
            WhitelistEnabled = whitelistEnabled;
            MaxPacketBytes = maxPacketBytes;
            MaxPacketsPerSecond = maxPacketsPerSecond;
            MaxBytesPerSecond = maxBytesPerSecond;
        }

        /// <summary>Validated room display name.</summary>
        public string RoomName { get; }

        /// <summary>Validated TCP listen port in 1024..65535.</summary>
        public int Port { get; }

        /// <summary>Validated UDP LAN discovery port (0 if disabled, or 1024..65535).</summary>
        public int DiscoveryPort { get; }

        /// <summary>Authoritative room game mode.</summary>
        public RoomGameMode Mode { get; }

        /// <summary>Authoritative planet type identifier.</summary>
        public string PlanetTypeId { get; }

        /// <summary>Maximum player count in 1..4.</summary>
        public int MaxPlayers { get; }

        /// <summary>Authoritative server tick rate in 10..120 Hz.</summary>
        public int TickRateHz { get; }

        /// <summary>Structured password hash (empty string if no join password is required).</summary>
        public string PasswordHash { get; }

        /// <summary>True when a join password hash is configured.</summary>
        public bool RequiresPassword => !string.IsNullOrEmpty(PasswordHash);

        /// <summary>Validated deterministic seed rotation rule.</summary>
        public DedicatedServerSeedRotationRule SeedRotation { get; }

        /// <summary>Whether account whitelist admission is enabled by default.</summary>
        public bool WhitelistEnabled { get; }

        /// <summary>Maximum wire packet size in bytes.</summary>
        public int MaxPacketBytes { get; }

        /// <summary>Maximum incoming packets allowed per peer per second.</summary>
        public int MaxPacketsPerSecond { get; }

        /// <summary>Maximum incoming bytes allowed per peer per second.</summary>
        public int MaxBytesPerSecond { get; }
    }

    /// <summary>Structured result of fail-closed Dedicated Server configuration validation.</summary>
    /// <remarks>
    /// Pre: construct via <see cref="Valid"/> or <see cref="Invalid"/>.
    /// Post: <see cref="IsValid"/> is true iff <see cref="ErrorCode"/> == <see cref="DedicatedServerConfigErrorCode.None"/> and <see cref="Config"/> != null.
    /// Side effects: none.
    /// </remarks>
    public readonly struct DedicatedServerConfigValidationResult
    {
        private DedicatedServerConfigValidationResult(
            bool isValid,
            DedicatedServerConfigErrorCode errorCode,
            string errorKey,
            string reason,
            DedicatedServerConfig config)
        {
            IsValid = isValid;
            ErrorCode = errorCode;
            ErrorKey = errorKey;
            Reason = reason;
            Config = config;
        }

        /// <summary>True when configuration passed all validation rules.</summary>
        public bool IsValid { get; }

        /// <summary>Machine-readable error code, or <see cref="DedicatedServerConfigErrorCode.None"/> on success.</summary>
        public DedicatedServerConfigErrorCode ErrorCode { get; }

        /// <summary>Offending configuration key when invalid, or empty string.</summary>
        public string ErrorKey { get; }

        /// <summary>Human-readable diagnostic message.</summary>
        public string Reason { get; }

        /// <summary>Validated configuration when <see cref="IsValid"/> is true; null otherwise.</summary>
        public DedicatedServerConfig Config { get; }

        /// <summary>Creates a successful validation result.</summary>
        /// <remarks>
        /// Pre: config != null.
        /// Post: IsValid == true; ErrorCode == None; Config == config.
        /// Side effects: none.
        /// </remarks>
        public static DedicatedServerConfigValidationResult Valid(DedicatedServerConfig config)
        {
            if (config == null)
            {
                return Invalid(DedicatedServerConfigErrorCode.NullOrEmptyInput, string.Empty, "Validated config was null.");
            }

            return new DedicatedServerConfigValidationResult(true, DedicatedServerConfigErrorCode.None, string.Empty, "OK", config);
        }

        /// <summary>Creates a failed validation result.</summary>
        /// <remarks>
        /// Pre: errorCode != None.
        /// Post: IsValid == false; Config == null.
        /// Side effects: none.
        /// </remarks>
        public static DedicatedServerConfigValidationResult Invalid(
            DedicatedServerConfigErrorCode errorCode,
            string errorKey,
            string reason)
        {
            DedicatedServerConfigErrorCode code = errorCode == DedicatedServerConfigErrorCode.None
                ? DedicatedServerConfigErrorCode.MalformedLine
                : errorCode;
            return new DedicatedServerConfigValidationResult(
                false,
                code,
                errorKey ?? string.Empty,
                string.IsNullOrWhiteSpace(reason) ? code.ToString() : reason,
                null);
        }
    }

    /// <summary>Fail-closed parser, validator, and password-hash utility for Dedicated Server configuration files (P6-08).</summary>
    /// <remarks>
    /// Pre: none.
    /// Post: pure deterministic validation; never throws unhandled exceptions on malformed input.
    /// Side effects: none.
    /// </remarks>
    public static class DedicatedServerConfigParser
    {
        private const int MaxConfigBytes = 65536;
        private const int MinPbkdf2Iterations = 10000;
        private const int MaxPbkdf2Iterations = 1000000;
        private const int MinSaltHexLength = 16;
        private const int Sha256HexLength = 64;

        /// <summary>Parses a <c>key = value</c> configuration file and validates all fields fail-closed.</summary>
        /// <remarks>
        /// Pre: none (null, empty, or malformed text is safely rejected).
        /// Post: returns Valid with an immutable <see cref="DedicatedServerConfig"/> iff every line and field is legal; never throws.
        /// Side effects: none.
        /// </remarks>
        public static DedicatedServerConfigValidationResult ParseAndValidate(string configText)
        {
            if (string.IsNullOrWhiteSpace(configText))
            {
                return DedicatedServerConfigValidationResult.Invalid(
                    DedicatedServerConfigErrorCode.NullOrEmptyInput,
                    string.Empty,
                    "Configuration text is null or empty.");
            }

            if (configText.Length > MaxConfigBytes)
            {
                return DedicatedServerConfigValidationResult.Invalid(
                    DedicatedServerConfigErrorCode.MalformedLine,
                    string.Empty,
                    "Configuration text exceeds maximum allowed length.");
            }

            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            string[] lines = configText.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');

            for (int i = 0; i < lines.Length; i++)
            {
                string raw = lines[i].Trim();
                if (raw.Length == 0 || raw[0] == '#' || raw[0] == ';')
                {
                    continue;
                }

                int eq = raw.IndexOf('=');
                if (eq <= 0)
                {
                    return DedicatedServerConfigValidationResult.Invalid(
                        DedicatedServerConfigErrorCode.MalformedLine,
                        string.Empty,
                        "Line " + (i + 1).ToString(CultureInfo.InvariantCulture) + " is missing '=' separator.");
                }

                string key = raw.Substring(0, eq).Trim().ToLowerInvariant();
                string val = raw.Substring(eq + 1).Trim();

                if (key.Length == 0)
                {
                    return DedicatedServerConfigValidationResult.Invalid(
                        DedicatedServerConfigErrorCode.MalformedLine,
                        string.Empty,
                        "Line " + (i + 1).ToString(CultureInfo.InvariantCulture) + " has an empty key.");
                }

                if (IsPlaintextPasswordKey(key))
                {
                    return DedicatedServerConfigValidationResult.Invalid(
                        DedicatedServerConfigErrorCode.PlaintextPasswordForbidden,
                        key,
                        "Plaintext password keys are forbidden; supply a structured 'password_hash' instead.");
                }

                if (!IsSupportedKey(key))
                {
                    return DedicatedServerConfigValidationResult.Invalid(
                        DedicatedServerConfigErrorCode.UnknownKey,
                        key,
                        "Unknown configuration key: " + key);
                }

                if (values.ContainsKey(key))
                {
                    return DedicatedServerConfigValidationResult.Invalid(
                        DedicatedServerConfigErrorCode.DuplicateKey,
                        key,
                        "Duplicate configuration key: " + key);
                }

                values.Add(key, val);
            }

            if (values.Count == 0)
            {
                return DedicatedServerConfigValidationResult.Invalid(
                    DedicatedServerConfigErrorCode.NullOrEmptyInput,
                    string.Empty,
                    "Configuration contains no directives.");
            }

            if (!values.TryGetValue("port", out string portRaw))
            {
                return DedicatedServerConfigValidationResult.Invalid(
                    DedicatedServerConfigErrorCode.MissingRequiredField,
                    "port",
                    "Required key 'port' is missing.");
            }

            if (!int.TryParse(portRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int port))
            {
                return DedicatedServerConfigValidationResult.Invalid(
                    DedicatedServerConfigErrorCode.InvalidPort,
                    "port",
                    "Port must be an integer.");
            }

            int discoveryPort = 0;
            if (values.TryGetValue("discovery_port", out string discRaw))
            {
                if (!int.TryParse(discRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out discoveryPort))
                {
                    return DedicatedServerConfigValidationResult.Invalid(
                        DedicatedServerConfigErrorCode.InvalidDiscoveryPort,
                        "discovery_port",
                        "Discovery port must be an integer.");
                }
            }

            string roomName = values.TryGetValue("room_name", out string rn) ? rn : "COSMIMERA Dedicated";
            string planetType = values.TryGetValue("planet_type", out string pt) ? pt : "verdant_planet";

            RoomGameMode mode = RoomGameMode.CoOp;
            if (values.TryGetValue("mode", out string modeRaw))
            {
                if (!TryParseGameMode(modeRaw, out mode))
                {
                    return DedicatedServerConfigValidationResult.Invalid(
                        DedicatedServerConfigErrorCode.InvalidGameMode,
                        "mode",
                        "Game mode must be 'coop' or 'pvp'.");
                }
            }

            int maxPlayers = DedicatedServerConfig.MaxPlayersLimit;
            if (values.TryGetValue("max_players", out string mpRaw))
            {
                if (!int.TryParse(mpRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out maxPlayers))
                {
                    return DedicatedServerConfigValidationResult.Invalid(
                        DedicatedServerConfigErrorCode.InvalidMaxPlayers,
                        "max_players",
                        "max_players must be an integer in 1..4.");
                }
            }

            int tickRate = DedicatedServerConfig.DefaultTickRateHz;
            if (values.TryGetValue("tick_rate", out string trRaw))
            {
                if (!int.TryParse(trRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out tickRate))
                {
                    return DedicatedServerConfigValidationResult.Invalid(
                        DedicatedServerConfigErrorCode.InvalidTickRate,
                        "tick_rate",
                        "tick_rate must be an integer in 10..120.");
                }
            }

            string passwordHash = values.TryGetValue("password_hash", out string ph) ? ph : string.Empty;

            if (!values.TryGetValue("seed", out string seedRaw))
            {
                return DedicatedServerConfigValidationResult.Invalid(
                    DedicatedServerConfigErrorCode.MissingRequiredField,
                    "seed",
                    "Required key 'seed' is missing.");
            }

            if (!ulong.TryParse(seedRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong seed))
            {
                return DedicatedServerConfigValidationResult.Invalid(
                    DedicatedServerConfigErrorCode.InvalidSeed,
                    "seed",
                    "seed must be a positive 64-bit unsigned integer.");
            }

            SeedRotationPolicy rotationPolicy = SeedRotationPolicy.Fixed;
            if (values.TryGetValue("seed_rotation", out string srRaw))
            {
                if (!TryParseSeedRotationPolicy(srRaw, out rotationPolicy))
                {
                    return DedicatedServerConfigValidationResult.Invalid(
                        DedicatedServerConfigErrorCode.InvalidSeedRotationPolicy,
                        "seed_rotation",
                        "seed_rotation must be fixed, per_run, interval_minutes, or daily.");
                }
            }

            int rotationInterval = 0;
            if (values.TryGetValue("seed_rotation_interval_minutes", out string sriRaw))
            {
                if (!int.TryParse(sriRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out rotationInterval))
                {
                    return DedicatedServerConfigValidationResult.Invalid(
                        DedicatedServerConfigErrorCode.InvalidSeedRotationInterval,
                        "seed_rotation_interval_minutes",
                        "seed_rotation_interval_minutes must be an integer.");
                }
            }

            bool whitelistEnabled = false;
            if (values.TryGetValue("whitelist_enabled", out string wlRaw))
            {
                if (!TryParseStrictBool(wlRaw, out whitelistEnabled))
                {
                    return DedicatedServerConfigValidationResult.Invalid(
                        DedicatedServerConfigErrorCode.InvalidBoolean,
                        "whitelist_enabled",
                        "whitelist_enabled must be 'true' or 'false'.");
                }
            }

            int maxPacketBytes = DedicatedServerConfig.DefaultMaxPacketBytes;
            if (values.TryGetValue("max_packet_bytes", out string mpbRaw))
            {
                if (!int.TryParse(mpbRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out maxPacketBytes))
                {
                    return DedicatedServerConfigValidationResult.Invalid(
                        DedicatedServerConfigErrorCode.InvalidNetworkLimit,
                        "max_packet_bytes",
                        "max_packet_bytes must be an integer.");
                }
            }

            int maxPacketsPerSecond = DedicatedServerConfig.DefaultMaxPacketsPerSecond;
            if (values.TryGetValue("max_packets_per_second", out string mpsRaw))
            {
                if (!int.TryParse(mpsRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out maxPacketsPerSecond))
                {
                    return DedicatedServerConfigValidationResult.Invalid(
                        DedicatedServerConfigErrorCode.InvalidNetworkLimit,
                        "max_packets_per_second",
                        "max_packets_per_second must be an integer.");
                }
            }

            int maxBytesPerSecond = DedicatedServerConfig.DefaultMaxBytesPerSecond;
            if (values.TryGetValue("max_bytes_per_second", out string mbsRaw))
            {
                if (!int.TryParse(mbsRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out maxBytesPerSecond))
                {
                    return DedicatedServerConfigValidationResult.Invalid(
                        DedicatedServerConfigErrorCode.InvalidNetworkLimit,
                        "max_bytes_per_second",
                        "max_bytes_per_second must be an integer.");
                }
            }

            var draft = new DedicatedServerConfigDraft(
                roomName,
                port,
                discoveryPort,
                mode,
                planetType,
                maxPlayers,
                tickRate,
                passwordHash,
                rotationPolicy,
                rotationInterval,
                seed,
                whitelistEnabled,
                maxPacketBytes,
                maxPacketsPerSecond,
                maxBytesPerSecond);

            return Validate(in draft);
        }

        /// <summary>Validates a structured <see cref="DedicatedServerConfigDraft"/> fail-closed.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns Valid with an immutable <see cref="DedicatedServerConfig"/> iff every constraint holds; never throws.
        /// Side effects: none.
        /// </remarks>
        public static DedicatedServerConfigValidationResult Validate(in DedicatedServerConfigDraft draft)
        {
            if (!IsValidRoomName(draft.RoomName))
            {
                return DedicatedServerConfigValidationResult.Invalid(
                    DedicatedServerConfigErrorCode.InvalidRoomName,
                    "room_name",
                    "room_name must be 1..64 printable characters without control characters.");
            }

            if (draft.Port < DedicatedServerConfig.MinPort || draft.Port > DedicatedServerConfig.MaxPort)
            {
                return DedicatedServerConfigValidationResult.Invalid(
                    DedicatedServerConfigErrorCode.InvalidPort,
                    "port",
                    "port must be in 1024..65535.");
            }

            if (draft.DiscoveryPort != 0 &&
                (draft.DiscoveryPort < DedicatedServerConfig.MinPort || draft.DiscoveryPort > DedicatedServerConfig.MaxPort))
            {
                return DedicatedServerConfigValidationResult.Invalid(
                    DedicatedServerConfigErrorCode.InvalidDiscoveryPort,
                    "discovery_port",
                    "discovery_port must be 0 (disabled) or in 1024..65535.");
            }

            if (draft.DiscoveryPort != 0 && draft.DiscoveryPort == draft.Port)
            {
                return DedicatedServerConfigValidationResult.Invalid(
                    DedicatedServerConfigErrorCode.PortCollision,
                    "discovery_port",
                    "discovery_port must not equal port.");
            }

            if (draft.Mode != RoomGameMode.CoOp && draft.Mode != RoomGameMode.ArenaPvp)
            {
                return DedicatedServerConfigValidationResult.Invalid(
                    DedicatedServerConfigErrorCode.InvalidGameMode,
                    "mode",
                    "Unsupported RoomGameMode.");
            }

            if (!IsValidPlanetType(draft.PlanetTypeId))
            {
                return DedicatedServerConfigValidationResult.Invalid(
                    DedicatedServerConfigErrorCode.InvalidPlanetType,
                    "planet_type",
                    "planet_type must be 1..64 lowercase ASCII identifier characters [a-z0-9_-].");
            }

            if (draft.MaxPlayers < DedicatedServerConfig.MinPlayers || draft.MaxPlayers > DedicatedServerConfig.MaxPlayersLimit)
            {
                return DedicatedServerConfigValidationResult.Invalid(
                    DedicatedServerConfigErrorCode.InvalidMaxPlayers,
                    "max_players",
                    "max_players must be in 1..4.");
            }

            if (draft.TickRateHz < DedicatedServerConfig.MinTickRateHz || draft.TickRateHz > DedicatedServerConfig.MaxTickRateHz)
            {
                return DedicatedServerConfigValidationResult.Invalid(
                    DedicatedServerConfigErrorCode.InvalidTickRate,
                    "tick_rate",
                    "tick_rate must be in 10..120 Hz.");
            }

            string normalizedHash = draft.PasswordHash == null ? string.Empty : draft.PasswordHash.Trim();
            if (normalizedHash.Length > 0)
            {
                DedicatedServerConfigErrorCode hashErr = ValidatePasswordHashValue(normalizedHash);
                if (hashErr != DedicatedServerConfigErrorCode.None)
                {
                    string msg = hashErr == DedicatedServerConfigErrorCode.PlaintextPasswordForbidden
                        ? "Plaintext password values are forbidden; use sha256:<salt_hex>:<64_hex> or pbkdf2-sha256:<iter>:<salt_hex>:<64_hex>."
                        : "password_hash format is invalid or below minimum security parameters.";
                    return DedicatedServerConfigValidationResult.Invalid(hashErr, "password_hash", msg);
                }
            }

            if (draft.InitialSeed == 0UL)
            {
                return DedicatedServerConfigValidationResult.Invalid(
                    DedicatedServerConfigErrorCode.InvalidSeed,
                    "seed",
                    "seed must be > 0.");
            }

            if (draft.SeedRotationPolicy < SeedRotationPolicy.Fixed || draft.SeedRotationPolicy > SeedRotationPolicy.Daily)
            {
                return DedicatedServerConfigValidationResult.Invalid(
                    DedicatedServerConfigErrorCode.InvalidSeedRotationPolicy,
                    "seed_rotation",
                    "Unsupported SeedRotationPolicy.");
            }

            if (draft.SeedRotationPolicy == SeedRotationPolicy.IntervalMinutes)
            {
                if (draft.SeedRotationIntervalMinutes < DedicatedServerSeedRotationRule.MinIntervalMinutes ||
                    draft.SeedRotationIntervalMinutes > DedicatedServerSeedRotationRule.MaxIntervalMinutes)
                {
                    return DedicatedServerConfigValidationResult.Invalid(
                        DedicatedServerConfigErrorCode.InvalidSeedRotationInterval,
                        "seed_rotation_interval_minutes",
                        "seed_rotation_interval_minutes must be in 5..10080 when seed_rotation is interval_minutes.");
                }
            }
            else if (draft.SeedRotationIntervalMinutes != 0)
            {
                return DedicatedServerConfigValidationResult.Invalid(
                    DedicatedServerConfigErrorCode.InvalidSeedRotationInterval,
                    "seed_rotation_interval_minutes",
                    "seed_rotation_interval_minutes must be 0 unless seed_rotation is interval_minutes.");
            }

            if (draft.MaxPacketBytes < DedicatedServerConfig.MinMaxPacketBytes ||
                draft.MaxPacketBytes > DedicatedServerConfig.MaxAllowedPacketBytes ||
                draft.MaxPacketsPerSecond < 1 ||
                draft.MaxPacketsPerSecond > 10000 ||
                draft.MaxBytesPerSecond < draft.MaxPacketBytes ||
                draft.MaxBytesPerSecond > 16 * 1024 * 1024)
            {
                return DedicatedServerConfigValidationResult.Invalid(
                    DedicatedServerConfigErrorCode.InvalidNetworkLimit,
                    "max_packet_bytes",
                    "Packet size, rate, or bandwidth limits are outside safe bounds.");
            }

            var rule = new DedicatedServerSeedRotationRule(
                draft.SeedRotationPolicy,
                draft.SeedRotationIntervalMinutes,
                draft.InitialSeed);

            var config = new DedicatedServerConfig(
                draft.RoomName.Trim(),
                draft.Port,
                draft.DiscoveryPort,
                draft.Mode,
                draft.PlanetTypeId.Trim(),
                draft.MaxPlayers,
                draft.TickRateHz,
                normalizedHash,
                rule,
                draft.WhitelistEnabled,
                draft.MaxPacketBytes,
                draft.MaxPacketsPerSecond,
                draft.MaxBytesPerSecond);

            return DedicatedServerConfigValidationResult.Valid(config);
        }

        /// <summary>Checks whether <paramref name="hashValue"/> conforms to a supported salted hash format.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns true iff hashValue is valid <c>sha256:&lt;salt_hex&gt;:&lt;64_hex&gt;</c> or <c>pbkdf2-sha256:&lt;iter&gt;:&lt;salt_hex&gt;:&lt;64_hex&gt;</c>.
        /// Side effects: none.
        /// </remarks>
        public static bool IsValidPasswordHashFormat(string hashValue)
        {
            if (string.IsNullOrWhiteSpace(hashValue))
            {
                return false;
            }

            return ValidatePasswordHashValue(hashValue.Trim()) == DedicatedServerConfigErrorCode.None;
        }

        /// <summary>Computes a canonical salted SHA-256 password hash (<c>sha256:&lt;salt_hex&gt;:&lt;64_hex&gt;</c>).</summary>
        /// <remarks>
        /// Pre: plaintextPassword non-empty; saltHex is at least 16 hexadecimal characters.
        /// Post: returns empty string on invalid inputs; otherwise returns a valid hash string accepted by <see cref="IsValidPasswordHashFormat"/>.
        /// Side effects: none.
        /// </remarks>
        public static string ComputeSaltedSha256Hash(string plaintextPassword, string saltHex)
        {
            if (string.IsNullOrEmpty(plaintextPassword) || !IsHexString(saltHex, MinSaltHexLength, 128))
            {
                return string.Empty;
            }

            string normalizedSalt = saltHex.ToLowerInvariant();
            byte[] payload = Encoding.UTF8.GetBytes(normalizedSalt + ":" + plaintextPassword);
            using (SHA256 sha = SHA256.Create())
            {
                byte[] digest = sha.ComputeHash(payload);
                return "sha256:" + normalizedSalt + ":" + ToLowerHex(digest);
            }
        }

        /// <summary>Verifies a candidate plaintext password against a stored salted SHA-256 hash using constant-time comparison.</summary>
        /// <remarks>
        /// Pre: none (invalid hashes or null passwords safely return false).
        /// Post: returns true iff storedHash is a valid <c>sha256:&lt;salt_hex&gt;:&lt;64_hex&gt;</c> matching candidatePassword.
        /// Side effects: none.
        /// </remarks>
        public static bool VerifySaltedSha256Password(string storedHash, string candidatePassword)
        {
            if (string.IsNullOrWhiteSpace(storedHash) || string.IsNullOrEmpty(candidatePassword))
            {
                return false;
            }

            string trimmed = storedHash.Trim();
            if (!trimmed.StartsWith("sha256:", StringComparison.Ordinal))
            {
                return false;
            }

            string[] parts = trimmed.Split(':');
            if (parts.Length != 3 || !IsHexString(parts[1], MinSaltHexLength, 128) || !IsHexString(parts[2], Sha256HexLength, Sha256HexLength))
            {
                return false;
            }

            string recomputed = ComputeSaltedSha256Hash(candidatePassword, parts[1]);
            return FixedTimeEqualsAscii(trimmed.ToLowerInvariant(), recomputed);
        }

        private static bool IsPlaintextPasswordKey(string key)
        {
            return key == "password" || key == "admin_password" || key == "join_password" || key == "pass";
        }

        private static bool IsSupportedKey(string key)
        {
            switch (key)
            {
                case "room_name":
                case "port":
                case "discovery_port":
                case "mode":
                case "planet_type":
                case "max_players":
                case "tick_rate":
                case "password_hash":
                case "seed":
                case "seed_rotation":
                case "seed_rotation_interval_minutes":
                case "whitelist_enabled":
                case "max_packet_bytes":
                case "max_packets_per_second":
                case "max_bytes_per_second":
                    return true;
                default:
                    return false;
            }
        }

        private static DedicatedServerConfigErrorCode ValidatePasswordHashValue(string value)
        {
            if (value.IndexOf(':') < 0)
            {
                return DedicatedServerConfigErrorCode.PlaintextPasswordForbidden;
            }

            string[] parts = value.Split(':');
            string scheme = parts[0];

            if (string.Equals(scheme, "plain", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(scheme, "plaintext", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(scheme, "raw", StringComparison.OrdinalIgnoreCase))
            {
                return DedicatedServerConfigErrorCode.PlaintextPasswordForbidden;
            }

            if (string.Equals(scheme, "sha256", StringComparison.Ordinal))
            {
                if (parts.Length == 3 &&
                    IsHexString(parts[1], MinSaltHexLength, 128) &&
                    IsHexString(parts[2], Sha256HexLength, Sha256HexLength))
                {
                    return DedicatedServerConfigErrorCode.None;
                }

                return DedicatedServerConfigErrorCode.InvalidPasswordHash;
            }

            if (string.Equals(scheme, "pbkdf2-sha256", StringComparison.Ordinal))
            {
                if (parts.Length == 4 &&
                    int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int iterations) &&
                    iterations >= MinPbkdf2Iterations &&
                    iterations <= MaxPbkdf2Iterations &&
                    IsHexString(parts[2], MinSaltHexLength, 128) &&
                    IsHexString(parts[3], Sha256HexLength, Sha256HexLength))
                {
                    return DedicatedServerConfigErrorCode.None;
                }

                return DedicatedServerConfigErrorCode.InvalidPasswordHash;
            }

            return DedicatedServerConfigErrorCode.InvalidPasswordHash;
        }

        private static bool TryParseGameMode(string raw, out RoomGameMode mode)
        {
            string normalized = raw.Trim().ToLowerInvariant();
            if (normalized == "coop")
            {
                mode = RoomGameMode.CoOp;
                return true;
            }

            if (normalized == "pvp" || normalized == "arena")
            {
                mode = RoomGameMode.ArenaPvp;
                return true;
            }

            mode = RoomGameMode.CoOp;
            return false;
        }

        private static bool TryParseSeedRotationPolicy(string raw, out SeedRotationPolicy policy)
        {
            string normalized = raw.Trim().ToLowerInvariant();
            switch (normalized)
            {
                case "fixed":
                    policy = SeedRotationPolicy.Fixed;
                    return true;
                case "per_run":
                    policy = SeedRotationPolicy.PerRun;
                    return true;
                case "interval_minutes":
                    policy = SeedRotationPolicy.IntervalMinutes;
                    return true;
                case "daily":
                    policy = SeedRotationPolicy.Daily;
                    return true;
                default:
                    policy = SeedRotationPolicy.Fixed;
                    return false;
            }
        }

        private static bool TryParseStrictBool(string raw, out bool value)
        {
            string normalized = raw.Trim().ToLowerInvariant();
            if (normalized == "true")
            {
                value = true;
                return true;
            }

            if (normalized == "false")
            {
                value = false;
                return true;
            }

            value = false;
            return false;
        }

        private static bool IsValidRoomName(string roomName)
        {
            if (string.IsNullOrWhiteSpace(roomName))
            {
                return false;
            }

            string trimmed = roomName.Trim();
            if (trimmed.Length == 0 || trimmed.Length > DedicatedServerConfig.MaxRoomNameLength)
            {
                return false;
            }

            for (int i = 0; i < trimmed.Length; i++)
            {
                if (char.IsControl(trimmed[i]))
                {
                    return false;
                }
            }

            return true;
        }

        private static bool IsValidPlanetType(string planetType)
        {
            if (string.IsNullOrWhiteSpace(planetType))
            {
                return false;
            }

            string trimmed = planetType.Trim();
            if (trimmed.Length == 0 || trimmed.Length > DedicatedServerConfig.MaxPlanetTypeLength)
            {
                return false;
            }

            for (int i = 0; i < trimmed.Length; i++)
            {
                char c = trimmed[i];
                bool ok = (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_' || c == '-';
                if (!ok)
                {
                    return false;
                }
            }

            return true;
        }

        private static bool IsHexString(string text, int minLen, int maxLen)
        {
            if (string.IsNullOrEmpty(text) || text.Length < minLen || text.Length > maxLen)
            {
                return false;
            }

            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                bool isHex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!isHex)
                {
                    return false;
                }
            }

            return true;
        }

        private static string ToLowerHex(byte[] bytes)
        {
            const string Hex = "0123456789abcdef";
            var chars = new char[bytes.Length * 2];
            for (int i = 0; i < bytes.Length; i++)
            {
                byte b = bytes[i];
                chars[i * 2] = Hex[b >> 4];
                chars[i * 2 + 1] = Hex[b & 0x0F];
            }

            return new string(chars);
        }

        private static bool FixedTimeEqualsAscii(string a, string b)
        {
            if (a == null || b == null || a.Length != b.Length)
            {
                return false;
            }

            int diff = 0;
            for (int i = 0; i < a.Length; i++)
            {
                diff |= a[i] ^ b[i];
            }

            return diff == 0;
        }
    }
}
