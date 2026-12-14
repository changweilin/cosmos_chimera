using System;
using System.Collections.Generic;
using Cosmimera.Net.Api;
using NUnit.Framework;

namespace Cosmimera.Net.Tests
{
    /// <summary>EditMode unit tests for P6-03 pure C# multiplayer handshake validation.</summary>
    /// <remarks>Pre: none. Post: verifies all HandshakeErrorCode paths and deterministic hashing. Side effects: none.</remarks>
    [TestFixture]
    public sealed class HandshakeValidationTests
    {
        private HandshakeHostSpec _host;

        /// <summary>Initializes a baseline host specification before each test.</summary>
        /// <remarks>Pre: none. Post: _host configured with valid defaults. Side effects: mutates _host.</remarks>
        [SetUp]
        public void SetUp()
        {
            string hash = HandshakeValidator.ComputeDeterministicHash("catalog_v0.6.3_canonical");
            _host = new HandshakeHostSpec(
                protocolVersion: 3,
                gameVersion: "0.6.3",
                dataCatalogHash: hash,
                sessionSeed: 0xCAFEBABE12345678UL,
                maxPlayers: 4,
                mode: ArenaMode.Teams2v2,
                acceptingJoins: true);
        }

        /// <summary>Verifies that a matching client request is accepted and assigned the next slot.</summary>
        /// <remarks>Pre: _host initialized. Post: IsAccepted == true, ErrorCode == None, AssignedSlot == 2. Side effects: none.</remarks>
        [Test]
        public void Validate_ValidClientRequest_ReturnsAcceptedWithNextSlot()
        {
            var req = new HandshakeClientRequest(
                peerId: 102,
                protocolVersion: 3,
                gameVersion: "0.6.3",
                dataCatalogHash: _host.DataCatalogHash.ToUpperInvariant(),
                sessionSeed: 0xCAFEBABE12345678UL,
                requestedMode: ArenaMode.Teams2v2);

            HandshakeValidationResult result = HandshakeValidator.Validate(_host, req, new[] { 100, 101 });

            Assert.That(result.IsAccepted, Is.True);
            Assert.That(result.ErrorCode, Is.EqualTo(HandshakeErrorCode.None));
            Assert.That(result.AssignedSlot, Is.EqualTo(2));
        }

        /// <summary>Verifies protocol version mismatch rejection.</summary>
        /// <remarks>Pre: _host initialized. Post: ErrorCode == ProtocolVersionMismatch. Side effects: none.</remarks>
        [Test]
        public void Validate_ProtocolMismatch_ReturnsProtocolVersionMismatch()
        {
            var req = new HandshakeClientRequest(10, 2, "0.6.3", _host.DataCatalogHash, _host.SessionSeed, ArenaMode.Teams2v2);
            HandshakeValidationResult result = HandshakeValidator.Validate(_host, req, Array.Empty<int>());

            Assert.That(result.IsAccepted, Is.False);
            Assert.That(result.ErrorCode, Is.EqualTo(HandshakeErrorCode.ProtocolVersionMismatch));
            Assert.That(result.AssignedSlot, Is.EqualTo(-1));
        }

        /// <summary>Verifies game version mismatch rejection.</summary>
        /// <remarks>Pre: _host initialized. Post: ErrorCode == GameVersionMismatch. Side effects: none.</remarks>
        [Test]
        public void Validate_GameVersionMismatch_ReturnsGameVersionMismatch()
        {
            var req = new HandshakeClientRequest(10, 3, "0.6.2", _host.DataCatalogHash, _host.SessionSeed, ArenaMode.Teams2v2);
            HandshakeValidationResult result = HandshakeValidator.Validate(_host, req, Array.Empty<int>());

            Assert.That(result.IsAccepted, Is.False);
            Assert.That(result.ErrorCode, Is.EqualTo(HandshakeErrorCode.GameVersionMismatch));
        }

        /// <summary>Verifies data catalog hash mismatch and empty hash rejection.</summary>
        /// <remarks>Pre: _host initialized. Post: empty returns EmptyDataHash; wrong hash returns DataHashMismatch. Side effects: none.</remarks>
        [Test]
        public void Validate_DataHashErrors_ReturnsExpectedErrorCodes()
        {
            var emptyReq = new HandshakeClientRequest(10, 3, "0.6.3", "   ", _host.SessionSeed, ArenaMode.Teams2v2);
            HandshakeValidationResult emptyRes = HandshakeValidator.Validate(_host, emptyReq, Array.Empty<int>());
            Assert.That(emptyRes.ErrorCode, Is.EqualTo(HandshakeErrorCode.EmptyDataHash));

            var wrongReq = new HandshakeClientRequest(10, 3, "0.6.3", "0000000000000000", _host.SessionSeed, ArenaMode.Teams2v2);
            HandshakeValidationResult wrongRes = HandshakeValidator.Validate(_host, wrongReq, Array.Empty<int>());
            Assert.That(wrongRes.ErrorCode, Is.EqualTo(HandshakeErrorCode.DataHashMismatch));
        }

        /// <summary>Verifies session seed mismatch rejection.</summary>
        /// <remarks>Pre: _host initialized. Post: ErrorCode == SeedMismatch. Side effects: none.</remarks>
        [Test]
        public void Validate_SeedMismatch_ReturnsSeedMismatch()
        {
            var req = new HandshakeClientRequest(10, 3, "0.6.3", _host.DataCatalogHash, _host.SessionSeed ^ 1UL, ArenaMode.Teams2v2);
            HandshakeValidationResult result = HandshakeValidator.Validate(_host, req, Array.Empty<int>());

            Assert.That(result.IsAccepted, Is.False);
            Assert.That(result.ErrorCode, Is.EqualTo(HandshakeErrorCode.SeedMismatch));
        }

        /// <summary>Verifies mode mismatch, duplicate peer id, invalid peer id, room full, and session closed rejections.</summary>
        /// <remarks>Pre: _host initialized. Post: each boundary condition returns its exact HandshakeErrorCode. Side effects: none.</remarks>
        [Test]
        public void Validate_RoomAndPeerBoundaryErrors_ReturnExactErrorCodes()
        {
            var modeReq = new HandshakeClientRequest(10, 3, "0.6.3", _host.DataCatalogHash, _host.SessionSeed, ArenaMode.FreeForAll);
            Assert.That(HandshakeValidator.Validate(_host, modeReq, Array.Empty<int>()).ErrorCode,
                Is.EqualTo(HandshakeErrorCode.ModeMismatch));

            var dupReq = new HandshakeClientRequest(1, 3, "0.6.3", _host.DataCatalogHash, _host.SessionSeed, ArenaMode.Teams2v2);
            Assert.That(HandshakeValidator.Validate(_host, dupReq, new[] { 1, 2 }).ErrorCode,
                Is.EqualTo(HandshakeErrorCode.DuplicatePeerId));

            var negPeerReq = new HandshakeClientRequest(-1, 3, "0.6.3", _host.DataCatalogHash, _host.SessionSeed, ArenaMode.Teams2v2);
            Assert.That(HandshakeValidator.Validate(_host, negPeerReq, Array.Empty<int>()).ErrorCode,
                Is.EqualTo(HandshakeErrorCode.InvalidPeerId));

            var fullReq = new HandshakeClientRequest(5, 3, "0.6.3", _host.DataCatalogHash, _host.SessionSeed, ArenaMode.Teams2v2);
            Assert.That(HandshakeValidator.Validate(_host, fullReq, new[] { 1, 2, 3, 4 }).ErrorCode,
                Is.EqualTo(HandshakeErrorCode.RoomFull));

            var closedHost = new HandshakeHostSpec(3, "0.6.3", _host.DataCatalogHash, _host.SessionSeed, 4, ArenaMode.Teams2v2, acceptingJoins: false);
            var okReq = new HandshakeClientRequest(5, 3, "0.6.3", _host.DataCatalogHash, _host.SessionSeed, ArenaMode.Teams2v2);
            Assert.That(HandshakeValidator.Validate(closedHost, okReq, Array.Empty<int>()).ErrorCode,
                Is.EqualTo(HandshakeErrorCode.SessionClosed));
        }

        /// <summary>Verifies deterministic FNV-1a 64-bit hash output across repeated calls and distinct inputs.</summary>
        /// <remarks>Pre: none. Post: identical payloads match; altered payloads differ; length is 16 hex chars. Side effects: none.</remarks>
        [Test]
        public void ComputeDeterministicHash_IsStableAndSensitive()
        {
            string h1 = HandshakeValidator.ComputeDeterministicHash("creatures:120|moves:240");
            string h2 = HandshakeValidator.ComputeDeterministicHash("creatures:120|moves:240");
            string h3 = HandshakeValidator.ComputeDeterministicHash("creatures:121|moves:240");

            Assert.That(h1.Length, Is.EqualTo(16));
            Assert.That(h1, Is.EqualTo(h2));
            Assert.That(h1, Is.Not.EqualTo(h3));
        }
    }
}
