using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;

namespace Cosmimera.Net.Api
{
    /// <summary>Error codes returned when validating a multiplayer session handshake (P6-03).</summary>
    /// <remarks>Pre: none. Post: stable enum values for wire protocol compatibility. Side effects: none.</remarks>
    public enum HandshakeErrorCode
    {
        /// <summary>Handshake accepted without error.</summary>
        None = 0,

        /// <summary>Client wire protocol version does not match host.</summary>
        ProtocolVersionMismatch = 1,

        /// <summary>Client game build version does not match host.</summary>
        GameVersionMismatch = 2,

        /// <summary>Client data catalog hash does not match host.</summary>
        DataHashMismatch = 3,

        /// <summary>Client session/world seed does not match host.</summary>
        SeedMismatch = 4,

        /// <summary>Room has already reached its maximum player capacity.</summary>
        RoomFull = 5,

        /// <summary>Peer identifier is already connected to this session.</summary>
        DuplicatePeerId = 6,

        /// <summary>Peer identifier is negative or otherwise invalid.</summary>
        InvalidPeerId = 7,

        /// <summary>Client provided an empty or whitespace data catalog hash.</summary>
        EmptyDataHash = 8,

        /// <summary>Host session is currently closed to new join requests.</summary>
        SessionClosed = 9,

        /// <summary>Client requested a match mode that does not match the host room.</summary>
        ModeMismatch = 10,
    }

    /// <summary>Authoritative host session specification used to validate incoming client handshakes.</summary>
    /// <remarks>Pre: construct via parameterized constructor. Post: immutable. Side effects: none.</remarks>
    public readonly struct HandshakeHostSpec
    {
        /// <summary>Creates a host handshake specification.</summary>
        /// <remarks>
        /// Pre: protocolVersion &gt; 0; gameVersion non-empty; dataCatalogHash non-empty;
        ///      maxPlayers in 2..4; mode defined.
        /// Post: all properties equal validated arguments.
        /// Side effects: none.
        /// </remarks>
        public HandshakeHostSpec(
            int protocolVersion,
            string gameVersion,
            string dataCatalogHash,
            ulong sessionSeed,
            int maxPlayers,
            ArenaMode mode,
            bool acceptingJoins = true)
        {
            Contract.Requires(protocolVersion > 0, "protocolVersion must be > 0");
            Contract.Requires(!string.IsNullOrWhiteSpace(gameVersion), "gameVersion must be non-empty");
            Contract.Requires(!string.IsNullOrWhiteSpace(dataCatalogHash), "dataCatalogHash must be non-empty");
            Contract.Requires(maxPlayers >= 2 && maxPlayers <= 4, "maxPlayers must be in 2..4");
            Contract.Requires(mode >= ArenaMode.FreeForAll && mode <= ArenaMode.Teams2v2, "undefined ArenaMode");

            ProtocolVersion = protocolVersion;
            GameVersion = gameVersion.Trim();
            DataCatalogHash = dataCatalogHash.Trim();
            SessionSeed = sessionSeed;
            MaxPlayers = maxPlayers;
            Mode = mode;
            AcceptingJoins = acceptingJoins;
        }

        /// <summary>Host wire protocol version.</summary>
        /// <remarks>Pre: none. Post: &gt; 0 when constructed. Side effects: none.</remarks>
        public int ProtocolVersion { get; }

        /// <summary>Host semantic game version string (e.g. "0.6.3").</summary>
        /// <remarks>Pre: none. Post: trimmed non-empty string when constructed. Side effects: none.</remarks>
        public string GameVersion { get; }

        /// <summary>Canonical hash of the host's loaded data catalog.</summary>
        /// <remarks>Pre: none. Post: trimmed non-empty string when constructed. Side effects: none.</remarks>
        public string DataCatalogHash { get; }

        /// <summary>Authoritative deterministic seed for the session.</summary>
        /// <remarks>Pre: none. Post: any ulong. Side effects: none.</remarks>
        public ulong SessionSeed { get; }

        /// <summary>Maximum allowed players in the room (2..4).</summary>
        /// <remarks>Pre: none. Post: 2..4 when constructed. Side effects: none.</remarks>
        public int MaxPlayers { get; }

        /// <summary>Match mode hosted by the room.</summary>
        /// <remarks>Pre: none. Post: defined ArenaMode. Side effects: none.</remarks>
        public ArenaMode Mode { get; }

        /// <summary>Whether the host is currently accepting new join requests.</summary>
        /// <remarks>Pre: none. Post: boolean flag. Side effects: none.</remarks>
        public bool AcceptingJoins { get; }
    }

    /// <summary>Incoming client handshake payload submitted to the host.</summary>
    /// <remarks>Pre: construct via parameterized constructor. Post: immutable. Side effects: none.</remarks>
    public readonly struct HandshakeClientRequest
    {
        /// <summary>Creates a client handshake request.</summary>
        /// <remarks>
        /// Pre: none (invalid values are intentionally allowed so <see cref="HandshakeValidator.Validate"/> returns structured error codes).
        /// Post: all properties equal arguments (null strings normalized to empty string).
        /// Side effects: none.
        /// </remarks>
        public HandshakeClientRequest(
            int peerId,
            int protocolVersion,
            string gameVersion,
            string dataCatalogHash,
            ulong sessionSeed,
            ArenaMode requestedMode)
        {
            PeerId = peerId;
            ProtocolVersion = protocolVersion;
            GameVersion = gameVersion ?? string.Empty;
            DataCatalogHash = dataCatalogHash ?? string.Empty;
            SessionSeed = sessionSeed;
            RequestedMode = requestedMode;
        }

        /// <summary>Client peer identifier.</summary>
        /// <remarks>Pre: none. Post: any int (negative rejected by validator). Side effects: none.</remarks>
        public int PeerId { get; }

        /// <summary>Client wire protocol version.</summary>
        /// <remarks>Pre: none. Post: any int. Side effects: none.</remarks>
        public int ProtocolVersion { get; }

        /// <summary>Client semantic game version string.</summary>
        /// <remarks>Pre: none. Post: non-null string. Side effects: none.</remarks>
        public string GameVersion { get; }

        /// <summary>Client data catalog hash.</summary>
        /// <remarks>Pre: none. Post: non-null string. Side effects: none.</remarks>
        public string DataCatalogHash { get; }

        /// <summary>Client session seed.</summary>
        /// <remarks>Pre: none. Post: any ulong. Side effects: none.</remarks>
        public ulong SessionSeed { get; }

        /// <summary>Match mode requested by the client.</summary>
        /// <remarks>Pre: none. Post: ArenaMode value. Side effects: none.</remarks>
        public ArenaMode RequestedMode { get; }
    }

    /// <summary>Result of validating a client handshake against a host session specification.</summary>
    /// <remarks>Pre: construct via factory methods. Post: immutable. Side effects: none.</remarks>
    public readonly struct HandshakeValidationResult
    {
        private HandshakeValidationResult(bool isAccepted, HandshakeErrorCode errorCode, string reason, int assignedSlot)
        {
            IsAccepted = isAccepted;
            ErrorCode = errorCode;
            Reason = reason;
            AssignedSlot = assignedSlot;
        }

        /// <summary>True when the client handshake passed all checks.</summary>
        /// <remarks>Pre: none. Post: true iff ErrorCode == HandshakeErrorCode.None. Side effects: none.</remarks>
        public bool IsAccepted { get; }

        /// <summary>Machine-readable rejection code, or <see cref="HandshakeErrorCode.None"/> on success.</summary>
        /// <remarks>Pre: none. Post: defined HandshakeErrorCode. Side effects: none.</remarks>
        public HandshakeErrorCode ErrorCode { get; }

        /// <summary>Human-readable diagnostic explanation for logs and UI.</summary>
        /// <remarks>Pre: none. Post: non-null string. Side effects: none.</remarks>
        public string Reason { get; }

        /// <summary>Zero-based room slot assigned on acceptance, or -1 on rejection.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0 when accepted, -1 when rejected. Side effects: none.</remarks>
        public int AssignedSlot { get; }

        /// <summary>Creates an accepted handshake result.</summary>
        /// <remarks>
        /// Pre: assignedSlot &gt;= 0.
        /// Post: IsAccepted == true; ErrorCode == HandshakeErrorCode.None; AssignedSlot == assignedSlot.
        /// Side effects: none.
        /// </remarks>
        public static HandshakeValidationResult Accepted(int assignedSlot)
        {
            Contract.Requires(assignedSlot >= 0, "assignedSlot must be >= 0");
            return new HandshakeValidationResult(true, HandshakeErrorCode.None, "Accepted", assignedSlot);
        }

        /// <summary>Creates a rejected handshake result.</summary>
        /// <remarks>
        /// Pre: errorCode != HandshakeErrorCode.None; reason non-empty.
        /// Post: IsAccepted == false; ErrorCode == errorCode; AssignedSlot == -1.
        /// Side effects: none.
        /// </remarks>
        public static HandshakeValidationResult Rejected(HandshakeErrorCode errorCode, string reason)
        {
            Contract.Requires(errorCode != HandshakeErrorCode.None, "rejection requires non-None errorCode");
            Contract.Requires(!string.IsNullOrWhiteSpace(reason), "rejection reason must be non-empty");
            return new HandshakeValidationResult(false, errorCode, reason, -1);
        }
    }

    /// <summary>Pure deterministic validator for multiplayer session handshakes (P6-03).</summary>
    /// <remarks>Pre: none. Post: stateless pure functions. Side effects: none.</remarks>
    public static class HandshakeValidator
    {
        /// <summary>Validates a client handshake request against the host spec and currently connected peers.</summary>
        /// <remarks>
        /// Pre: host constructed validly (ProtocolVersion &gt; 0, MaxPlayers in 2..4); connectedPeerIds != null.
        /// Post: returns Accepted with AssignedSlot == connectedPeerIds.Count iff all checks pass;
        ///       otherwise returns Rejected with deterministic priority order:
        ///       SessionClosed &gt; InvalidPeerId &gt; ProtocolVersionMismatch &gt; GameVersionMismatch &gt;
        ///       EmptyDataHash &gt; DataHashMismatch &gt; SeedMismatch &gt; ModeMismatch &gt; DuplicatePeerId &gt; RoomFull.
        /// Side effects: none.
        /// </remarks>
        public static HandshakeValidationResult Validate(
            in HandshakeHostSpec host,
            in HandshakeClientRequest request,
            IReadOnlyCollection<int> connectedPeerIds)
        {
            Contract.Requires(host.ProtocolVersion > 0, "host spec must be initialized");
            Contract.Requires(host.MaxPlayers >= 2 && host.MaxPlayers <= 4, "host MaxPlayers must be in 2..4");
            Contract.Requires(connectedPeerIds != null, "connectedPeerIds must not be null");

            if (!host.AcceptingJoins)
            {
                return HandshakeValidationResult.Rejected(
                    HandshakeErrorCode.SessionClosed,
                    "Host session is closed to new joins.");
            }

            if (request.PeerId < 0)
            {
                return HandshakeValidationResult.Rejected(
                    HandshakeErrorCode.InvalidPeerId,
                    "PeerId must be non-negative.");
            }

            if (request.ProtocolVersion != host.ProtocolVersion)
            {
                return HandshakeValidationResult.Rejected(
                    HandshakeErrorCode.ProtocolVersionMismatch,
                    "Protocol version mismatch: expected " + host.ProtocolVersion + ", got " + request.ProtocolVersion + ".");
            }

            string clientGameVersion = (request.GameVersion ?? string.Empty).Trim();
            if (!string.Equals(clientGameVersion, host.GameVersion, StringComparison.Ordinal))
            {
                return HandshakeValidationResult.Rejected(
                    HandshakeErrorCode.GameVersionMismatch,
                    "Game version mismatch: expected '" + host.GameVersion + "', got '" + clientGameVersion + "'.");
            }

            string clientHash = (request.DataCatalogHash ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(clientHash))
            {
                return HandshakeValidationResult.Rejected(
                    HandshakeErrorCode.EmptyDataHash,
                    "Client data catalog hash is empty.");
            }

            if (!string.Equals(clientHash, host.DataCatalogHash, StringComparison.OrdinalIgnoreCase))
            {
                return HandshakeValidationResult.Rejected(
                    HandshakeErrorCode.DataHashMismatch,
                    "Data catalog hash mismatch.");
            }

            if (request.SessionSeed != host.SessionSeed)
            {
                return HandshakeValidationResult.Rejected(
                    HandshakeErrorCode.SeedMismatch,
                    "Session seed mismatch.");
            }

            if (request.RequestedMode != host.Mode)
            {
                return HandshakeValidationResult.Rejected(
                    HandshakeErrorCode.ModeMismatch,
                    "Arena mode mismatch.");
            }

            foreach (int existingPeerId in connectedPeerIds)
            {
                if (existingPeerId == request.PeerId)
                {
                    return HandshakeValidationResult.Rejected(
                        HandshakeErrorCode.DuplicatePeerId,
                        "PeerId " + request.PeerId + " is already connected.");
                }
            }

            if (connectedPeerIds.Count >= host.MaxPlayers)
            {
                return HandshakeValidationResult.Rejected(
                    HandshakeErrorCode.RoomFull,
                    "Room is full (" + connectedPeerIds.Count + "/" + host.MaxPlayers + ").");
            }

            HandshakeValidationResult accepted = HandshakeValidationResult.Accepted(connectedPeerIds.Count);
            Contract.Ensures(accepted.IsAccepted && accepted.AssignedSlot == connectedPeerIds.Count,
                "accepted slot must equal current connected peer count");
            return accepted;
        }

        /// <summary>Computes a platform-independent 64-bit FNV-1a lowercase hex hash for canonical catalog text.</summary>
        /// <remarks>
        /// Pre: canonicalPayload != null.
        /// Post: returns a 16-character lowercase hexadecimal string; identical input always yields identical output.
        /// Side effects: none.
        /// </remarks>
        public static string ComputeDeterministicHash(string canonicalPayload)
        {
            Contract.Requires(canonicalPayload != null, "canonicalPayload must not be null");

            const ulong offsetBasis = 14695981039346656037UL;
            const ulong prime = 1099511628211UL;

            ulong hash = offsetBasis;
            for (int i = 0; i < canonicalPayload.Length; i++)
            {
                char ch = canonicalPayload[i];
                hash ^= (byte)(ch & 0xFF);
                hash = unchecked(hash * prime);
                hash ^= (byte)(ch >> 8);
                hash = unchecked(hash * prime);
            }

            string hex = hash.ToString("x16");
            Contract.Ensures(hex.Length == 16, "FNV-1a 64-bit hex hash must be 16 chars");
            return hex;
        }
    }
}
