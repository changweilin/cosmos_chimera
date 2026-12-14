using System;
using System.Collections.Generic;
using Cosmimera.Core.Random;
using Cosmimera.Lobby;
using Cosmimera.Net.Api;
using Cosmimera.Net.Runtime.Model;
using NUnit.Framework;

namespace Cosmimera.Net.Tests
{
    /// <summary>
    /// End-to-end pure-C# network stress simulation test suite (SM-20) exercising 1-4 players under
    /// deterministic 100ms RTT, jitter, 5% packet loss, and out-of-order delivery across SM-03
    /// (handshake, co-op battle, 4-player arena), SM-11 (disconnect/reconnect snapshot and delta catch-up),
    /// SM-12 (Dedicated Server admin RBAC kick/ban/seed switching and malformed packet fuzz guard),
    /// and SM-14 (Homestead 4-tier ACL unauthorized denial and anti-mis-demolish protection), verifying
    /// final host/client FNV-1a 64-bit state hash convergence.
    /// </summary>
    /// <remarks>
    /// Pre: none.
    /// Post: verifies deterministic transport impairments, cross-module protocol integration, fail-closed security guards, and FNV-1a state convergence.
    /// Side effects: none.
    /// </remarks>
    [TestFixture]
    public sealed class NetEndToEndSimulationTests
    {
        private const int HostPeerId = 0;
        private const int ProtocolVersion = 1;
        private const string GameVersion = "0.6.0-e2e";
        private const ulong BaseSessionSeed = 0xC05A202612140020UL;
        private const string SampleSaltHex = "0123456789abcdef0123456789abcdef";

        /// <summary>
        /// Verifies that <see cref="SimulatedNetworkTransport"/> is bit-for-bit deterministic under fixed-seed
        /// Pcg32 with 100ms RTT, jitter, 5% packet loss, and 15% reordering, and accurately records stats.
        /// </summary>
        /// <remarks>
        /// Pre: none.
        /// Post: identical configs produce identical delivery schedules, stats, and FNV-1a transcript hashes; drops and reorders occur within expected bounds.
        /// Side effects: none.
        /// </remarks>
        [Test]
        public void SimulatedNetworkTransport_100MsRttAnd5PercentDrop_IsDeterministicAndTracksStats()
        {
            SimulatedNetworkConfig configA = SimulatedNetworkConfig.DefaultStress100Ms5Pct(seed: 0x5EED1001UL);
            SimulatedNetworkConfig configB = SimulatedNetworkConfig.DefaultStress100Ms5Pct(seed: 0x5EED1001UL);

            SimulatedNetworkTransport transportA = new SimulatedNetworkTransport(in configA);
            SimulatedNetworkTransport transportB = new SimulatedNetworkTransport(in configB);

            const int packetCount = 1000;
            for (int seq = 1; seq <= packetCount; seq++)
            {
                byte[] payload = new byte[] { (byte)(seq & 0xFF), (byte)((seq >> 8) & 0xFF), 0x5A };
                bool sentA = transportA.Send(HostPeerId, 1, "stress", seq, payload);
                bool sentB = transportB.Send(HostPeerId, 1, "stress", seq, payload);
                Assert.That(sentA, Is.EqualTo(sentB));
                transportA.AdvanceTime(2L);
                transportB.AdvanceTime(2L);
            }

            transportA.AdvanceTime(500L);
            transportB.AdvanceTime(500L);

            List<SimulatedPacketEnvelope> inboxA = new List<SimulatedPacketEnvelope>();
            List<SimulatedPacketEnvelope> inboxB = new List<SimulatedPacketEnvelope>();
            int drainedA = transportA.DrainDeliverable(1, inboxA);
            int drainedB = transportB.DrainDeliverable(1, inboxB);

            Assert.That(drainedA, Is.EqualTo(drainedB));
            Assert.That(transportA.ComputeTranscriptHashFnv1a(), Is.EqualTo(transportB.ComputeTranscriptHashFnv1a()));

            SimulatedNetworkStats stats = transportA.GetStats();
            Assert.That(stats.TotalSendAttempts, Is.EqualTo(packetCount));
            Assert.That(stats.TotalDelivered, Is.EqualTo(stats.TotalEnqueued));
            Assert.That(stats.TotalDropped, Is.GreaterThan(20L).And.LessThan(90L),
                "5% drop rate over 1000 packets should deterministically drop ~50 packets.");
            Assert.That(stats.TotalReordered, Is.GreaterThan(50L),
                "15% reorder rate over ~950 enqueued packets should produce out-of-order deliveries.");
            Assert.That(stats.MinObservedOneWayMs, Is.GreaterThanOrEqualTo(configA.BaseOneWayMs - configA.JitterMs));
            Assert.That(stats.MaxObservedOneWayMs, Is.GreaterThanOrEqualTo(configA.BaseOneWayMs));

            // Verify actual out-of-order sequence inversions occurred on the wire.
            int sequenceInversions = 0;
            long maxSeenSeq = 0;
            for (int i = 0; i < inboxA.Count; i++)
            {
                if (inboxA[i].Sequence < maxSeenSeq)
                {
                    sequenceInversions++;
                }
                else
                {
                    maxSeenSeq = inboxA[i].Sequence;
                }
            }
            Assert.That(sequenceInversions, Is.GreaterThan(0));
        }

        /// <summary>
        /// End-to-end SM-03 integration: validates 4-player handshake admission (rejecting bad catalog hash),
        /// executes a full co-op boss battle over 100ms RTT + 5% drop + reordering, and asserts identical
        /// FNV-1a 64-bit state hashes across host and all 4 clients.
        /// </summary>
        /// <remarks>
        /// Pre: none.
        /// Post: all 4 clients pass handshake, complete co-op battle with reward conservation, and converge to host FNV-1a hash.
        /// Side effects: none.
        /// </remarks>
        [Test]
        public void EndToEnd_HandshakeAndCoopBattle_Under100MsLatency5PctDrop_ConvergesFnv1aStateHash()
        {
            SimulatedNetworkConfig netCfg = SimulatedNetworkConfig.DefaultStress100Ms5Pct(seed: 0xC00B0001UL);
            SimulatedNetworkTransport transport = new SimulatedNetworkTransport(in netCfg);

            string catalogHash = HandshakeValidator.ComputeDeterministicHash("creatures:v6|moves:v6|items:v6");
            HandshakeHostSpec hostSpec = new HandshakeHostSpec(
                protocolVersion: ProtocolVersion,
                gameVersion: GameVersion,
                dataCatalogHash: catalogHash,
                sessionSeed: BaseSessionSeed,
                maxPlayers: 4,
                mode: ArenaMode.Teams2v2,
                acceptingJoins: true);

            // Reject intruder with mismatched catalog hash before admitting 4 valid peers.
            List<int> connectedPeers = new List<int>();
            HandshakeClientRequest badReq = new HandshakeClientRequest(
                peerId: 99,
                protocolVersion: ProtocolVersion,
                gameVersion: GameVersion,
                dataCatalogHash: HandshakeValidator.ComputeDeterministicHash("tampered_catalog"),
                sessionSeed: BaseSessionSeed,
                requestedMode: ArenaMode.Teams2v2);
            HandshakeValidationResult badRes = HandshakeValidator.Validate(in hostSpec, in badReq, connectedPeers);
            Assert.That(badRes.IsAccepted, Is.False);
            Assert.That(badRes.ErrorCode, Is.EqualTo(HandshakeErrorCode.DataHashMismatch));

            // Admit peers 1..4 over 100ms RTT + 5% drop reliable handshake envelopes.
            for (int peerId = 1; peerId <= 4; peerId++)
            {
                HandshakeClientRequest req = new HandshakeClientRequest(
                    peerId: peerId,
                    protocolVersion: ProtocolVersion,
                    gameVersion: GameVersion,
                    dataCatalogHash: catalogHash,
                    sessionSeed: BaseSessionSeed,
                    requestedMode: ArenaMode.Teams2v2);
                Assert.That(transport.SendReliable(peerId, HostPeerId, "handshake_req", peerId, payloadObject: req), Is.True);
            }

            AdvanceAndFlush(transport, 400L);
            List<SimulatedPacketEnvelope> hostInbox = new List<SimulatedPacketEnvelope>();
            transport.DrainDeliverable(HostPeerId, hostInbox);
            Assert.That(hostInbox.Count, Is.EqualTo(4));

            for (int i = 0; i < hostInbox.Count; i++)
            {
                HandshakeClientRequest req = (HandshakeClientRequest)hostInbox[i].PayloadObject;
                HandshakeValidationResult res = HandshakeValidator.Validate(in hostSpec, in req, connectedPeers);
                Assert.That(res.IsAccepted, Is.True);
                connectedPeers.Add(req.PeerId);
                Assert.That(transport.SendReliable(HostPeerId, req.PeerId, "handshake_ack", req.PeerId, payloadObject: res), Is.True);
            }
            connectedPeers.Sort();
            Assert.That(connectedPeers.Count, Is.EqualTo(4));

            // Initialize host-authoritative 4-player co-op boss encounter.
            CoopParticipantSetup[] party = new[]
            {
                new CoopParticipantSetup(peerId: 1, maxHp: 140, attackStat: 44, defenseStat: 16),
                new CoopParticipantSetup(peerId: 2, maxHp: 130, attackStat: 38, defenseStat: 14),
                new CoopParticipantSetup(peerId: 3, maxHp: 125, attackStat: 42, defenseStat: 15),
                new CoopParticipantSetup(peerId: 4, maxHp: 135, attackStat: 40, defenseStat: 18),
            };
            CoopBattleAuthority hostBattle = new CoopBattleAuthority(
                seed: BaseSessionSeed,
                bossMaxHp: 620,
                bossDefense: 10,
                participants: party,
                commandCooldownTicks: 1);

            Dictionary<int, List<CoopSyncEvent>> clientEventMirrors = new Dictionary<int, List<CoopSyncEvent>>();
            for (int p = 1; p <= 4; p++)
            {
                clientEventMirrors[p] = new List<CoopSyncEvent>();
            }

            int nextCommandId = 1;
            int[] peerSeq = new int[5];
            List<CoopSyncEvent> hostAllEvents = new List<CoopSyncEvent>();
            int broadcastSeq = 1;

            for (int tick = 1; tick <= 40 && hostBattle.IsActive; tick++)
            {
                // Each player submits commands over the 100ms RTT + 5% drop transport every 2 ticks.
                if (tick % 2 == 1)
                {
                    for (int p = 1; p <= 4; p++)
                    {
                        CoopCommandKind kind = (p == 4 && tick % 6 == 1) ? CoopCommandKind.Guard : CoopCommandKind.Attack;
                        CoopCombatCommand cmd = new CoopCombatCommand(
                            commandId: nextCommandId++,
                            actorPeerId: p,
                            targetId: 0,
                            kind: kind,
                            clientTick: tick,
                            sequenceNumber: ++peerSeq[p],
                            basePower: kind == CoopCommandKind.Guard ? 0 : 35 + (p * 3));
                        Assert.That(transport.SendReliable(p, HostPeerId, "coop_cmd", cmd.CommandId, payloadObject: cmd), Is.True);
                    }
                }

                // Advance virtual network by 160ms so 100ms RTT + retransmissions arrive.
                transport.AdvanceTime(160L);
                hostInbox.Clear();
                transport.DrainDeliverable(HostPeerId, hostInbox);
                for (int i = 0; i < hostInbox.Count; i++)
                {
                    if (hostInbox[i].ChannelTag == "coop_cmd")
                    {
                        CoopCombatCommand cmd = (CoopCombatCommand)hostInbox[i].PayloadObject;
                        CoopCommandValidation val = hostBattle.SubmitCommand(in cmd);
                        Assert.That(val.IsAccepted, Is.True, $"Unexpected reject: {val.RejectReason}");
                    }
                }

                hostBattle.StepServerTick(tick);
                for (int i = 0; i < hostBattle.Events.Count; i++)
                {
                    CoopSyncEvent ev = hostBattle.Events[i];
                    int evIndex = hostAllEvents.Count;
                    hostAllEvents.Add(ev);
                    for (int p = 1; p <= 4; p++)
                    {
                        Assert.That(
                            transport.SendReliable(HostPeerId, p, "coop_ev", broadcastSeq, payloadObject: new IndexedSyncEvent(evIndex, ev)),
                            Is.True);
                    }
                    broadcastSeq++;
                }

                if (hostBattle.IsActive && tick % 4 == 0)
                {
                    int targetPeer = ((tick / 4) % 4) + 1;
                    hostBattle.ApplyBossAttack(tick, targetPeer, rawPower: 28);
                    for (int i = 0; i < hostBattle.Events.Count; i++)
                    {
                        CoopSyncEvent ev = hostBattle.Events[i];
                        int evIndex = hostAllEvents.Count;
                        hostAllEvents.Add(ev);
                        for (int p = 1; p <= 4; p++)
                        {
                            Assert.That(
                                transport.SendReliable(HostPeerId, p, "coop_ev", broadcastSeq, payloadObject: new IndexedSyncEvent(evIndex, ev)),
                                Is.True);
                        }
                        broadcastSeq++;
                    }
                }
            }

            Assert.That(hostBattle.IsVictory, Is.True, "4-player party should defeat the boss within 40 ticks.");

            CoopRewardPool pool = new CoopRewardPool(totalExp: 2000, totalCurrency: 1200, bonusItemCount: 8);
            IReadOnlyList<CoopPlayerReward> rewards = hostBattle.DistributeRewards(in pool);
            int totalExpDistributed = 0;
            for (int i = 0; i < rewards.Count; i++)
            {
                totalExpDistributed += rewards[i].Exp;
            }
            Assert.That(totalExpDistributed, Is.EqualTo(pool.TotalExp));

            // Flush remaining in-flight packets and reconstruct ordered event logs on all 4 clients.
            AdvanceAndFlush(transport, 3000L);
            List<SimulatedPacketEnvelope> clientInbox = new List<SimulatedPacketEnvelope>();
            for (int p = 1; p <= 4; p++)
            {
                clientInbox.Clear();
                transport.DrainDeliverable(p, clientInbox);
                SortedDictionary<int, CoopSyncEvent> ordered = new SortedDictionary<int, CoopSyncEvent>();
                for (int i = 0; i < clientInbox.Count; i++)
                {
                    if (clientInbox[i].ChannelTag == "coop_ev")
                    {
                        IndexedSyncEvent indexed = (IndexedSyncEvent)clientInbox[i].PayloadObject;
                        ordered[indexed.Index] = indexed.Event;
                    }
                }
                foreach (KeyValuePair<int, CoopSyncEvent> kv in ordered)
                {
                    clientEventMirrors[p].Add(kv.Value);
                }
            }

            string hostHash = ComputeCoopEventsHashFnv1a(hostAllEvents);
            for (int p = 1; p <= 4; p++)
            {
                Assert.That(clientEventMirrors[p].Count, Is.EqualTo(hostAllEvents.Count));
                string clientHash = ComputeCoopEventsHashFnv1a(clientEventMirrors[p]);
                Assert.That(clientHash, Is.EqualTo(hostHash), $"Client {p} co-op FNV-1a hash diverged from host.");
            }

            SimulatedNetworkStats stats = transport.GetStats();
            Assert.That(stats.TotalDropped, Is.GreaterThan(0L), "Stress test must exercise actual packet loss.");
            Assert.That(stats.TotalRetransmissions, Is.GreaterThan(0L), "Reliable channel must retransmit dropped frames.");
        }

        /// <summary>
        /// End-to-end SM-03 4-player Arena integration: runs a 2v2 Bo3 arena match with friendly-fire guard,
        /// mid-match disconnect and in-grace reconnect, and multi-round settlement over 100ms RTT + 5% drop,
        /// asserting FNV-1a convergence across host and all 4 clients.
        /// </summary>
        /// <remarks>
        /// Pre: none.
        /// Post: 4-player arena finishes cleanly with identical FNV-1a event/settlement hash across host and all 4 clients.
        /// Side effects: none.
        /// </remarks>
        [Test]
        public void EndToEnd_FourPlayerArena2v2_DisconnectReconnectAndSettlement_ConvergesFnv1aHash()
        {
            SimulatedNetworkConfig netCfg = SimulatedNetworkConfig.DefaultStress100Ms5Pct(seed: 0xA4E4A004UL);
            SimulatedNetworkTransport transport = new SimulatedNetworkTransport(in netCfg);

            Arena4PConfig arenaCfg = new Arena4PConfig(
                mode: ArenaMode.Teams2v2,
                seed: BaseSessionSeed + 4UL,
                roundsToWin: 2,
                countdownDurationMs: 1000,
                roundEndDurationMs: 1000,
                roundTimeLimitMs: 60000,
                disconnectGraceMs: 5000);

            Arena4PParticipantSpec[] specs = new[]
            {
                new Arena4PParticipantSpec(participantId: 0, teamIndex: 0, maxHp: 100, attackPower: 55),
                new Arena4PParticipantSpec(participantId: 1, teamIndex: 0, maxHp: 100, attackPower: 55),
                new Arena4PParticipantSpec(participantId: 2, teamIndex: 1, maxHp: 100, attackPower: 40),
                new Arena4PParticipantSpec(participantId: 3, teamIndex: 1, maxHp: 100, attackPower: 40),
            };

            ArenaMatch4P match = new ArenaMatch4P(in arenaCfg, specs);
            int broadcastCursor = 0;
            long seq = 1;

            // 1. All 4 participants send ready over simulated 100ms RTT + 5% drop network.
            for (int pid = 0; pid < 4; pid++)
            {
                Assert.That(transport.SendReliable(pid + 1, HostPeerId, "arena_ready", seq++, payloadObject: pid), Is.True);
            }
            AdvanceAndFlush(transport, 400L);
            List<SimulatedPacketEnvelope> hostInbox = new List<SimulatedPacketEnvelope>();
            transport.DrainDeliverable(HostPeerId, hostInbox);
            for (int i = 0; i < hostInbox.Count; i++)
            {
                int pid = (int)hostInbox[i].PayloadObject;
                match.SetReady(pid, true, transport.CurrentTimeMs);
            }

            Assert.That(match.Phase, Is.EqualTo(ArenaMatch4PPhase.Ready));
            match.BeginCountdown(transport.CurrentTimeMs);
            Assert.That(match.Phase, Is.EqualTo(ArenaMatch4PPhase.Countdown));

            // Advance past 1000ms countdown -> Active.
            transport.AdvanceTime(1100L);
            match.Tick(transport.CurrentTimeMs);
            Assert.That(match.Phase, Is.EqualTo(ArenaMatch4PPhase.Active));

            // Friendly fire guard: participant 0 (team 0) cannot damage participant 1 (team 0).
            bool friendlyHit = match.ApplyAttack(0, 1, baseDamage: 50, nowMs: transport.CurrentTimeMs);
            Assert.That(friendlyHit, Is.False);

            // Round 1: mid-round disconnect & reconnect within grace period for participant 1.
            match.DisconnectParticipant(1, transport.CurrentTimeMs);
            transport.AdvanceTime(1200L);
            match.Tick(transport.CurrentTimeMs);
            bool reconnected = match.ReconnectParticipant(1, transport.CurrentTimeMs);
            Assert.That(reconnected, Is.True);

            // Team 0 eliminates Team 1 in Round 1.
            Assert.That(match.ApplyAttack(0, 2, baseDamage: 120, nowMs: transport.CurrentTimeMs), Is.True);
            Assert.That(match.ApplyAttack(1, 3, baseDamage: 120, nowMs: transport.CurrentTimeMs), Is.True);
            Assert.That(match.Phase, Is.EqualTo(ArenaMatch4PPhase.RoundEnd));
            Assert.That(match.GetTeamRoundWins(0), Is.EqualTo(1));

            // Advance past RoundEnd (1000ms) -> Countdown -> Active for Round 2.
            transport.AdvanceTime(1100L);
            match.Tick(transport.CurrentTimeMs);
            transport.AdvanceTime(1100L);
            match.Tick(transport.CurrentTimeMs);
            Assert.That(match.Phase, Is.EqualTo(ArenaMatch4PPhase.Active));
            Assert.That(match.CurrentRound, Is.EqualTo(2));

            // Team 0 wins Round 2 -> RoundEnd -> advance roundEndDurationMs -> Match Finished.
            Assert.That(match.ApplyAttack(0, 2, baseDamage: 120, nowMs: transport.CurrentTimeMs), Is.True);
            Assert.That(match.ApplyAttack(1, 3, baseDamage: 120, nowMs: transport.CurrentTimeMs), Is.True);
            Assert.That(match.Phase, Is.EqualTo(ArenaMatch4PPhase.RoundEnd));
            transport.AdvanceTime(1100L);
            match.Tick(transport.CurrentTimeMs);
            Assert.That(match.Phase, Is.EqualTo(ArenaMatch4PPhase.Finished));
            Assert.That(match.HasSettlement, Is.True);
            Assert.That(match.Settlement.WinningTeamIndex, Is.EqualTo(0));

            // Broadcast all authoritative Arena4PEvents to all 4 clients over 100ms RTT + 5% drop.
            while (broadcastCursor < match.Events.Count)
            {
                Arena4PEvent ev = match.Events[broadcastCursor++];
                for (int p = 1; p <= 4; p++)
                {
                    Assert.That(
                        transport.SendReliable(HostPeerId, p, "arena_ev", seq++, payloadObject: new IndexedArenaEvent(broadcastCursor - 1, ev)),
                        Is.True);
                }
            }

            AdvanceAndFlush(transport, 1500L);
            string hostArenaHash = ComputeArenaEventsHashFnv1a(match.Events, match.Settlement);

            List<SimulatedPacketEnvelope> clientInbox = new List<SimulatedPacketEnvelope>();
            for (int p = 1; p <= 4; p++)
            {
                clientInbox.Clear();
                transport.DrainDeliverable(p, clientInbox);
                SortedDictionary<int, Arena4PEvent> ordered = new SortedDictionary<int, Arena4PEvent>();
                for (int i = 0; i < clientInbox.Count; i++)
                {
                    if (clientInbox[i].ChannelTag == "arena_ev")
                    {
                        IndexedArenaEvent indexed = (IndexedArenaEvent)clientInbox[i].PayloadObject;
                        ordered[indexed.Index] = indexed.Event;
                    }
                }
                List<Arena4PEvent> mirrored = new List<Arena4PEvent>(ordered.Values);
                Assert.That(mirrored.Count, Is.EqualTo(match.Events.Count));
                string clientArenaHash = ComputeArenaEventsHashFnv1a(mirrored, match.Settlement);
                Assert.That(clientArenaHash, Is.EqualTo(hostArenaHash), $"Arena client {p} FNV-1a hash diverged.");
            }
        }

        /// <summary>
        /// End-to-end SM-11 integration: verifies authoritative snapshot replication, disconnect/reconnect
        /// delta catch-up, Join-in-Progress full snapshot sync, integer permille cooldown sync, and idempotent
        /// duplicate replay under 100ms RTT + 5% drop + out-of-order delivery.
        /// </summary>
        /// <remarks>
        /// Pre: none.
        /// Post: all 4 clients (steady, reconnecting, and JIP) converge to exact host StateHash and composite FNV-1a hash.
        /// Side effects: none.
        /// </remarks>
        [Test]
        public void EndToEnd_DisconnectReconnectAndJoinInProgress_Under100MsLatency5PctDrop_ConvergesSnapshotHash()
        {
            SimulatedNetworkConfig netCfg = SimulatedNetworkConfig.DefaultStress100Ms5Pct(seed: 0x5A110011UL);
            SimulatedNetworkTransport transport = new SimulatedNetworkTransport(in netCfg);

            ReconnectSnapshotHostStore hostStore = new ReconnectSnapshotHostStore(
                planetSeed: BaseSessionSeed,
                maxRetainedDeltas: 64,
                initialServerTick: 100L);

            ReconnectSnapshotClientReplicator[] clients = new ReconnectSnapshotClientReplicator[5];
            for (int p = 1; p <= 4; p++)
            {
                clients[p] = new ReconnectSnapshotClientReplicator(BaseSessionSeed);
            }

            // Initial full sync for peers 1, 2, 3 (peer 4 will Join-in-Progress later).
            JoinInProgressFullSnapshot initialSnap = hostStore.CaptureFullSnapshot();
            for (int p = 1; p <= 3; p++)
            {
                Assert.That(transport.SendReliable(HostPeerId, p, "jip_full", 1L, payloadObject: initialSnap), Is.True);
            }
            AdvanceAndFlush(transport, 500L);
            DeliverSnapshotMessages(transport, clients, new[] { 1, 2, 3 });

            // Host mutates world state while peers 1..3 are online.
            Assert.That(hostStore.TryRecordDestroyedObject("boulder_01", 105L, out ReconnectSnapshotDelta d1), Is.True);
            Assert.That(hostStore.TryRecordHarvestedCrop("starfruit_02", 108L, out ReconnectSnapshotDelta d2), Is.True);
            ReconnectSnapshotDelta d3 = hostStore.TriggerPeerDodgeRoll(
                peerId: 1,
                baseCooldownTicks: 40,
                multiplierPermille: 850,
                stealthSpeedMmPerSec: 1800,
                serverTick: 110L);
            Assert.That(AuthoritativeCooldownPermille.IsStealthConcealed(1800, AuthoritativeCooldownPermille.DefaultStealthSpeedThresholdMmPerSec), Is.True);

            ReconnectSnapshotDelta[] earlyDeltas = new[] { d1, d2, d3 };
            for (int i = 0; i < earlyDeltas.Length; i++)
            {
                for (int p = 1; p <= 3; p++)
                {
                    Assert.That(transport.SendReliable(HostPeerId, p, "jip_delta", earlyDeltas[i].SequenceNumber, payloadObject: earlyDeltas[i]), Is.True);
                }
            }
            AdvanceAndFlush(transport, 600L);
            DeliverSnapshotMessages(transport, clients, new[] { 1, 2, 3 });

            // Peer 2 disconnects while host performs 4 additional authoritative mutations + tick advances.
            Assert.That(hostStore.TryRecordHarvestedOreVein("aether_vein_07", 115L, out ReconnectSnapshotDelta d4), Is.True);
            ReconnectSnapshotDelta d5 = hostStore.SetRegionWeatherOverride(
                new RegionWeatherOverrideState("biome_crystal", "meteor_shower", remainingDurationTicks: 300, cooldownRemainingTicks: 600, sourcePeerId: 1),
                serverTick: 120L);
            ReconnectSnapshotDelta d6 = hostStore.TriggerPeerDodgeRoll(
                peerId: 3,
                baseCooldownTicks: 50,
                multiplierPermille: 1250,
                stealthSpeedMmPerSec: 3200,
                serverTick: 122L);
            ReconnectSnapshotDelta d7 = hostStore.AdvanceSimulationTicks(elapsedTicks: 5);

            // Only peers 1 and 3 receive live deltas; peer 2 is offline.
            ReconnectSnapshotDelta[] offlineDeltas = new[] { d4, d5, d6, d7 };
            for (int i = 0; i < offlineDeltas.Length; i++)
            {
                Assert.That(transport.SendReliable(HostPeerId, 1, "jip_delta", offlineDeltas[i].SequenceNumber, payloadObject: offlineDeltas[i]), Is.True);
                Assert.That(transport.SendReliable(HostPeerId, 3, "jip_delta", offlineDeltas[i].SequenceNumber, payloadObject: offlineDeltas[i]), Is.True);
            }
            AdvanceAndFlush(transport, 600L);
            DeliverSnapshotMessages(transport, clients, new[] { 1, 3 });

            // Peer 2 reconnects (DeltaCatchUp) and Peer 4 joins mid-run (FullSnapshot) over 100ms RTT + 5% drop.
            ReconnectSyncPackage peer2CatchUp = hostStore.BuildCatchUpPackage(clients[2].CurrentSequence);
            Assert.That(peer2CatchUp.Mode, Is.EqualTo(ReconnectSyncMode.DeltaCatchUp));
            ReconnectSyncPackage peer4Jip = hostStore.BuildCatchUpPackage(clients[4].CurrentSequence);
            Assert.That(peer4Jip.Mode, Is.EqualTo(ReconnectSyncMode.FullSnapshot));

            Assert.That(transport.SendReliable(HostPeerId, 2, "jip_pkg", 100L, payloadObject: peer2CatchUp), Is.True);
            Assert.That(transport.SendReliable(HostPeerId, 4, "jip_pkg", 101L, payloadObject: peer4Jip), Is.True);
            AdvanceAndFlush(transport, 600L);
            DeliverSnapshotMessages(transport, clients, new[] { 2, 4 });

            // Verify idempotent replay of an already-applied delta on Peer 2.
            ReconnectApplyStatus replayStatus = clients[2].ApplyDelta(d7);
            Assert.That(replayStatus, Is.EqualTo(ReconnectApplyStatus.AlreadyAppliedIdempotent));

            // Final convergence assertion: both SM-11 canonical state hash and composite FNV-1a hash match identically.
            string hostStateHash = hostStore.ComputeCurrentStateHash();
            string hostFnv1a = ComputeReconnectFnv1a(hostStore.PlanetSeed, hostStore.ServerTick, hostStore.CurrentSequence, hostStateHash);
            for (int p = 1; p <= 4; p++)
            {
                Assert.That(clients[p].HasSynchronized, Is.True);
                Assert.That(clients[p].CurrentSequence, Is.EqualTo(hostStore.CurrentSequence));
                Assert.That(clients[p].CurrentStateHash, Is.EqualTo(hostStateHash), $"Peer {p} SM-11 hash mismatch.");
                string clientFnv1a = ComputeReconnectFnv1a(clients[p].PlanetSeed, clients[p].ServerTick, clients[p].CurrentSequence, clients[p].CurrentStateHash);
                Assert.That(clientFnv1a, Is.EqualTo(hostFnv1a), $"Peer {p} FNV-1a state hash mismatch.");
            }
        }

        /// <summary>
        /// End-to-end SM-12 integration: validates Dedicated Server config, exercises RBAC admin commands
        /// (kick, ban, seed switch, seed rotate), and verifies PacketFuzzGuard intercepts malformed, NaN,
        /// replayed, and fixed-seed Pcg32 fuzzed packets over 100ms RTT + 5% drop transport.
        /// </summary>
        /// <remarks>
        /// Pre: none.
        /// Post: admin commands enforce RBAC, fuzz guard rejects all malformed packets without throwing, and server/client ops hashes converge.
        /// Side effects: none.
        /// </remarks>
        [Test]
        public void EndToEnd_DedicatedServerOps_KickBanSeedSwitchAndMalformedPacketGuard_Under100MsStress()
        {
            SimulatedNetworkConfig netCfg = SimulatedNetworkConfig.DefaultStress100Ms5Pct(seed: 0xD50B0012UL);
            SimulatedNetworkTransport transport = new SimulatedNetworkTransport(in netCfg);

            string saltedHash = DedicatedServerConfigParser.ComputeSaltedSha256Hash("CosmimeraOps#2026", SampleSaltHex);
            string cfgText =
                "room_name = Chimera Dedicated E2E\n" +
                "port = 27777\n" +
                "discovery_port = 27778\n" +
                "mode = coop\n" +
                "planet_type = crystal_belt\n" +
                "max_players = 4\n" +
                "tick_rate = 30\n" +
                "password_hash = " + saltedHash + "\n" +
                "seed = 20261214\n" +
                "seed_rotation = per_run\n" +
                "whitelist_enabled = false\n";

            DedicatedServerConfigValidationResult cfgResult = DedicatedServerConfigParser.ParseAndValidate(cfgText);
            Assert.That(cfgResult.IsValid, Is.True, cfgResult.Reason);

            ServerAdminCommandMachine adminMachine = new ServerAdminCommandMachine(cfgResult.Config);
            PacketFuzzGuard fuzzGuard = new PacketFuzzGuard(PacketFuzzGuardConfig.FromServerConfig(cfgResult.Config, protocolVersion: 1));

            Assert.That(adminMachine.TryRegisterPeer(1, "acct_super", "HostSuper", ServerAdminRole.SuperAdmin, out _), Is.True);
            Assert.That(adminMachine.TryRegisterPeer(2, "acct_mod", "ModOne", ServerAdminRole.Moderator, out _), Is.True);
            Assert.That(adminMachine.TryRegisterPeer(3, "acct_alice", "Alice", ServerAdminRole.None, out _), Is.True);
            Assert.That(adminMachine.TryRegisterPeer(4, "acct_bob", "Bob", ServerAdminRole.None, out _), Is.True);

            // 1. Send valid encoded packets + adversarial malformed packets over 100ms RTT + 5% drop.
            byte[] validMove = PacketWireCodec.EncodePacket(
                1, NetPacketOpcode.PlayerMoveInput, sequence: 1U,
                PacketWireCodec.EncodeMoveInputPayload(1.5f, 2.0f, -3.25f, 0.5f, 0.0f, 0.25f));
            byte[] nanMove = PacketWireCodec.EncodePacket(
                1, NetPacketOpcode.PlayerMoveInput, sequence: 2U,
                PacketWireCodec.EncodeMoveInputPayload(float.NaN, 0f, 0f, 0f, 0f, 0f));
            byte[] truncated = new byte[] { 0x43, 0x4D, 0x01 };
            byte[] corruptedChecksum = (byte[])validMove.Clone();
            corruptedChecksum[corruptedChecksum.Length - 1] ^= 0xFF;

            Assert.That(transport.SendReliable(3, HostPeerId, "wire_pkt", 1L, payloadBytes: validMove), Is.True);
            Assert.That(transport.SendReliable(3, HostPeerId, "wire_pkt", 2L, payloadBytes: validMove), Is.True); // duplicate replay
            Assert.That(transport.SendReliable(3, HostPeerId, "wire_pkt", 3L, payloadBytes: nanMove), Is.True);
            Assert.That(transport.SendReliable(3, HostPeerId, "wire_pkt", 4L, payloadBytes: truncated), Is.True);
            Assert.That(transport.SendReliable(3, HostPeerId, "wire_pkt", 5L, payloadBytes: corruptedChecksum), Is.True);

            AdvanceAndFlush(transport, 600L);
            List<SimulatedPacketEnvelope> hostInbox = new List<SimulatedPacketEnvelope>();
            transport.DrainDeliverable(HostPeerId, hostInbox);

            int acceptedValid = 0;
            int rejectedBad = 0;
            // Sort by sequence to ensure first validMove arrives before replay test deterministically.
            hostInbox.Sort((a, b) => a.Sequence.CompareTo(b.Sequence));
            for (int i = 0; i < hostInbox.Count; i++)
            {
                PacketInspectResult inspect = fuzzGuard.InspectIncoming(hostInbox[i].FromPeerId, hostInbox[i].PayloadBytes, hostInbox[i].DeliverAtMs);
                if (inspect.IsAccepted)
                {
                    acceptedValid++;
                }
                else
                {
                    rejectedBad++;
                }
            }
            Assert.That(acceptedValid, Is.EqualTo(1));
            Assert.That(rejectedBad, Is.EqualTo(4));

            // Fixed-seed Pcg32 malformed packet fuzz barrage (400 packets) must fail closed without throwing.
            Pcg32 fuzzRng = new Pcg32(0xF0220012UL, 7UL);
            for (int i = 0; i < 400; i++)
            {
                int len = fuzzRng.NextInt(0, 96);
                byte[] garbage = new byte[len];
                for (int b = 0; b < len; b++)
                {
                    garbage[b] = (byte)fuzzRng.NextUInt(256U);
                }
                PacketInspectResult fuzzRes = default;
                Assert.DoesNotThrow(() => fuzzRes = fuzzGuard.InspectIncoming(4, garbage, transport.CurrentTimeMs + i));
                Assert.That(fuzzRes.IsAccepted, Is.False);
            }

            // 2. Admin RBAC command execution: non-admin denied, moderator kicks peer 3, admin bans bob, superadmin switches & rotates seed.
            ServerAdminCommandResult denied = adminMachine.Execute("acct_alice", ServerAdminRole.None, "kick 4");
            Assert.That(denied.Status, Is.EqualTo(ServerAdminCommandStatus.PermissionDenied));

            ServerAdminCommandResult kickRes = adminMachine.Execute("acct_mod", ServerAdminRole.Moderator, "kick 3 afk");
            Assert.That(kickRes.Succeeded, Is.True);
            Assert.That(adminMachine.IsPeerConnected(3), Is.False);

            ServerAdminCommandResult banRes = adminMachine.Execute("acct_super", ServerAdminRole.SuperAdmin, "ban acct_bob fuzz_flood");
            Assert.That(banRes.Succeeded, Is.True);
            Assert.That(adminMachine.IsAccountBanned("acct_bob"), Is.True);
            Assert.That(adminMachine.CanAdmitAccount("acct_bob", out _), Is.False);

            ServerAdminCommandResult seedSwitch = adminMachine.Execute("acct_super", ServerAdminRole.SuperAdmin, "seed 99887766");
            Assert.That(seedSwitch.Succeeded, Is.True);
            Assert.That(seedSwitch.ActiveSeed, Is.EqualTo(99887766UL));

            ServerAdminCommandResult seedRotate = adminMachine.Execute("acct_super", ServerAdminRole.SuperAdmin, "seed rotate");
            Assert.That(seedRotate.Succeeded, Is.True);
            Assert.That(seedRotate.ActiveSeed, Is.Not.EqualTo(99887766UL));

            // Broadcast final ServerOpsStatusSnapshot to remaining connected peers (1 and 2) and assert FNV-1a consistency.
            ServerOpsStatusSnapshot hostOps = adminMachine.GetStatusSnapshot();
            Assert.That(transport.SendReliable(HostPeerId, 1, "ops_snap", 1L, payloadObject: hostOps), Is.True);
            Assert.That(transport.SendReliable(HostPeerId, 2, "ops_snap", 2L, payloadObject: hostOps), Is.True);
            AdvanceAndFlush(transport, 500L);

            string hostOpsHash = ComputeServerOpsHashFnv1a(in hostOps);
            List<SimulatedPacketEnvelope> clientInbox = new List<SimulatedPacketEnvelope>();
            for (int p = 1; p <= 2; p++)
            {
                clientInbox.Clear();
                transport.DrainDeliverable(p, clientInbox);
                Assert.That(clientInbox.Count, Is.EqualTo(1));
                ServerOpsStatusSnapshot received = (ServerOpsStatusSnapshot)clientInbox[0].PayloadObject;
                Assert.That(ComputeServerOpsHashFnv1a(in received), Is.EqualTo(hostOpsHash));
            }
        }

        /// <summary>
        /// End-to-end SM-14 integration: enforces 4-tier Homestead ACL (Owner, CoBuilder, Visitor, Blocked),
        /// unauthorized denial, and anti-mis-demolish confirmation flow over 100ms RTT + 5% drop transport,
        /// asserting identical FNV-1a ACL/audit state hash across host and authorized clients.
        /// </summary>
        /// <remarks>
        /// Pre: none.
        /// Post: Blocked/Visitor/CoBuilder unauthorized attempts are rejected with exact deny reasons, audited, and state hashes match.
        /// Side effects: none.
        /// </remarks>
        [Test]
        public void EndToEnd_HomesteadFourTierAclAndAntiGriefDemolish_Under100MsStress_ConvergesStateHash()
        {
            SimulatedNetworkConfig netCfg = SimulatedNetworkConfig.DefaultStress100Ms5Pct(seed: 0xAC140014UL);
            SimulatedNetworkTransport transport = new SimulatedNetworkTransport(in netCfg);

            HomesteadAccessPolicy policy = new HomesteadAccessPolicy(
                homesteadId: 7,
                ownerPlayerId: "player_owner",
                visitMode: HomesteadVisitMode.WhitelistOnly,
                maxConcurrentVisitors: 3,
                allowCoBuilderDemolish: true,
                allowCoBuilderDemolishOwnerItems: false,
                requireDemolishConfirmationForCoBuilder: true,
                protectCompletedBuildingsFromCoBuilder: true,
                allowCoBuilderHarvest: false,
                allowCoBuilderAssignCreature: false);

            policy.SetMemberRole("player_owner", "player_cobuilder", HomesteadAccessRole.CoBuilder);
            policy.SetMemberRole("player_owner", "player_visitor", HomesteadAccessRole.Visitor);
            policy.SetMemberRole("player_owner", "player_blocked", HomesteadAccessRole.Blocked);

            HomesteadDemolishAuditLog auditLog = new HomesteadDemolishAuditLog();
            List<string> activeVisitors = new List<string>();
            List<string> decisionTrace = new List<string>();

            // 1. Blocked player denied visit admission.
            HomesteadAccessDecision blockedVisit = HomesteadAccessControlRules.EvaluateVisitAdmission(policy, "player_blocked", activeVisitors);
            Assert.That(blockedVisit.Allowed, Is.False);
            Assert.That(blockedVisit.DenyReason, Is.EqualTo(HomesteadAccessDenyReason.PlayerBlocked));
            decisionTrace.Add("blocked_visit:" + blockedVisit.DenyReason);

            // 2. Visitor admitted, allowed Interact, denied Place & Demolish.
            HomesteadAccessDecision visitorVisit = HomesteadAccessControlRules.EvaluateVisitAdmission(policy, "player_visitor", activeVisitors);
            Assert.That(visitorVisit.Allowed, Is.True);
            activeVisitors.Add("player_visitor");

            HomesteadAccessDecision visitorInteract = HomesteadAccessControlRules.EvaluateOperation(policy, "player_visitor", HomesteadOperation.Interact);
            Assert.That(visitorInteract.Allowed, Is.True);

            HomesteadAccessDecision visitorPlace = HomesteadAccessControlRules.EvaluateOperation(policy, "player_visitor", HomesteadOperation.Place);
            Assert.That(visitorPlace.Allowed, Is.False);
            Assert.That(visitorPlace.DenyReason, Is.EqualTo(HomesteadAccessDenyReason.InsufficientRole));
            decisionTrace.Add("visitor_place:" + visitorPlace.DenyReason);

            // 3. CoBuilder anti-mis-demolish guards:
            // (a) Cannot demolish Owner's structure.
            HomesteadDemolishContext ownerItemCtx = new HomesteadDemolishContext(
                placementId: 101,
                catalogId: "starlight_forge",
                itemOwnerPlayerId: "player_owner",
                isCompletedBuilding: false,
                currentTick: 500L);
            HomesteadAccessDecision cbOwnerItem = HomesteadAccessControlRules.EvaluateDemolish(policy, "player_cobuilder", ownerItemCtx, auditLog);
            Assert.That(cbOwnerItem.Allowed, Is.False);
            Assert.That(cbOwnerItem.DenyReason, Is.EqualTo(HomesteadAccessDenyReason.CannotDemolishOwnerStructure));
            decisionTrace.Add("cb_owner_item:" + cbOwnerItem.DenyReason);

            // (b) Cannot demolish completed building.
            HomesteadDemolishContext completedCtx = new HomesteadDemolishContext(
                placementId: 102,
                catalogId: "greenhouse_tier2",
                itemOwnerPlayerId: "player_cobuilder",
                isCompletedBuilding: true,
                currentTick: 505L);
            HomesteadAccessDecision cbCompleted = HomesteadAccessControlRules.EvaluateDemolish(policy, "player_cobuilder", completedCtx, auditLog);
            Assert.That(cbCompleted.Allowed, Is.False);
            Assert.That(cbCompleted.DenyReason, Is.EqualTo(HomesteadAccessDenyReason.ProtectedCompletedBuilding));
            decisionTrace.Add("cb_completed:" + cbCompleted.DenyReason);

            // (c) Own non-completed item without confirmation -> DemolishConfirmationRequired.
            HomesteadDemolishContext unconfirmedCtx = new HomesteadDemolishContext(
                placementId: 103,
                catalogId: "fence_post",
                itemOwnerPlayerId: "player_cobuilder",
                isCompletedBuilding: false,
                currentTick: 510L);
            HomesteadAccessDecision cbNoConfirm = HomesteadAccessControlRules.EvaluateDemolish(policy, "player_cobuilder", unconfirmedCtx, auditLog);
            Assert.That(cbNoConfirm.Allowed, Is.False);
            Assert.That(cbNoConfirm.DenyReason, Is.EqualTo(HomesteadAccessDenyReason.DemolishConfirmationRequired));
            decisionTrace.Add("cb_noconfirm:" + cbNoConfirm.DenyReason);

            // (d) Issue confirmation token over 100ms RTT + 5% drop, test expired then valid within window.
            HomesteadDemolishConfirmation token = HomesteadAccessControlRules.IssueDemolishConfirmation(
                placementId: 103,
                actorPlayerId: "player_cobuilder",
                targetCatalogId: "fence_post",
                currentTick: 512L,
                windowTicks: 20L);
            Assert.That(transport.SendReliable(HostPeerId, 2, "acl_confirm", 1L, payloadObject: token), Is.True);
            AdvanceAndFlush(transport, 400L);

            List<SimulatedPacketEnvelope> cbInbox = new List<SimulatedPacketEnvelope>();
            transport.DrainDeliverable(2, cbInbox);
            Assert.That(cbInbox.Count, Is.EqualTo(1));
            HomesteadDemolishConfirmation receivedToken = (HomesteadDemolishConfirmation)cbInbox[0].PayloadObject;

            HomesteadDemolishContext expiredCtx = new HomesteadDemolishContext(
                placementId: 103,
                catalogId: "fence_post",
                itemOwnerPlayerId: "player_cobuilder",
                isCompletedBuilding: false,
                currentTick: 600L,
                confirmation: receivedToken);
            HomesteadAccessDecision cbExpired = HomesteadAccessControlRules.EvaluateDemolish(policy, "player_cobuilder", expiredCtx, auditLog);
            Assert.That(cbExpired.Allowed, Is.False);
            Assert.That(cbExpired.DenyReason, Is.EqualTo(HomesteadAccessDenyReason.DemolishConfirmationExpired));
            decisionTrace.Add("cb_expired:" + cbExpired.DenyReason);

            HomesteadDemolishContext validCtx = new HomesteadDemolishContext(
                placementId: 103,
                catalogId: "fence_post",
                itemOwnerPlayerId: "player_cobuilder",
                isCompletedBuilding: false,
                currentTick: 520L,
                confirmation: receivedToken);
            HomesteadAccessDecision cbAllowed = HomesteadAccessControlRules.EvaluateDemolish(policy, "player_cobuilder", validCtx, auditLog);
            Assert.That(cbAllowed.Allowed, Is.True);
            decisionTrace.Add("cb_confirmed:Allowed");

            // 4. Owner bypasses confirmation and demolishes directly.
            HomesteadAccessDecision ownerDemolish = HomesteadAccessControlRules.EvaluateDemolish(policy, "player_owner", ownerItemCtx, auditLog);
            Assert.That(ownerDemolish.Allowed, Is.True);
            decisionTrace.Add("owner_demolish:Allowed");

            Assert.That(auditLog.CountDeniedByActor("player_cobuilder"), Is.EqualTo(4));

            // Replicate canonical ACL/audit digest to Owner (1), CoBuilder (2), and Visitor (3) over 100ms RTT + 5% drop.
            string hostAclDigest = Fnv1a64Hasher.ComputeHex(string.Join("|", decisionTrace) + "|denied=" + auditLog.CountDeniedByActor("player_cobuilder"));
            for (int p = 1; p <= 3; p++)
            {
                Assert.That(transport.SendReliable(HostPeerId, p, "acl_digest", p, payloadObject: hostAclDigest), Is.True);
            }
            AdvanceAndFlush(transport, 500L);

            List<SimulatedPacketEnvelope> peerInbox = new List<SimulatedPacketEnvelope>();
            for (int p = 1; p <= 3; p++)
            {
                peerInbox.Clear();
                transport.DrainDeliverable(p, peerInbox);
                Assert.That(peerInbox.Count, Is.EqualTo(1));
                Assert.That((string)peerInbox[0].PayloadObject, Is.EqualTo(hostAclDigest));
            }
        }

        /// <summary>
        /// Unified 1-to-4 player end-to-end stress simulation combining SM-03 Handshake, SM-11 Reconnect Snapshot,
        /// SM-12 Dedicated Server Ops + PacketFuzzGuard, and SM-14 Homestead ACL under 100ms RTT and 5% packet loss,
        /// asserting final composite FNV-1a 64-bit state hash equality between host and every active client.
        /// </summary>
        /// <remarks>
        /// Pre: playerCount in {1, 2, 4}.
        /// Post: all active clients converge to the exact composite FNV-1a state hash of the authoritative host.
        /// Side effects: none.
        /// </remarks>
        [TestCase(1)]
        [TestCase(2)]
        [TestCase(4)]
        public void EndToEnd_FullMultiModuleSession_1To4Players_100MsRtt5PctDrop_Fnv1aFinalConsistency(int playerCount)
        {
            SimulatedNetworkConfig netCfg = SimulatedNetworkConfig.DefaultStress100Ms5Pct(seed: 0xE2E00000UL + (ulong)playerCount);
            SimulatedNetworkTransport transport = new SimulatedNetworkTransport(in netCfg);

            // SM-12: Dedicated server config + admin machine + packet fuzz guard.
            string cfgText = "port = 27777\nmax_players = 4\ntick_rate = 30\nseed = 777001\nseed_rotation = per_run\n";
            DedicatedServerConfigValidationResult cfgRes = DedicatedServerConfigParser.ParseAndValidate(cfgText);
            Assert.That(cfgRes.IsValid, Is.True);

            ServerAdminCommandMachine admin = new ServerAdminCommandMachine(cfgRes.Config);
            PacketFuzzGuard guard = new PacketFuzzGuard(PacketFuzzGuardConfig.FromServerConfig(cfgRes.Config, protocolVersion: 1));

            // SM-03: Handshake admission for 1..playerCount.
            string dataHash = HandshakeValidator.ComputeDeterministicHash("cosmimeradb:sm20");
            HandshakeHostSpec hostSpec = new HandshakeHostSpec(
                ProtocolVersion, GameVersion, dataHash, cfgRes.Config.SeedRotation.InitialSeed, maxPlayers: 4, mode: ArenaMode.FreeForAll);
            List<int> connected = new List<int>();

            for (int p = 1; p <= playerCount; p++)
            {
                HandshakeClientRequest req = new HandshakeClientRequest(p, ProtocolVersion, GameVersion, dataHash, cfgRes.Config.SeedRotation.InitialSeed, ArenaMode.FreeForAll);
                HandshakeValidationResult val = HandshakeValidator.Validate(in hostSpec, in req, connected);
                Assert.That(val.IsAccepted, Is.True);
                connected.Add(p);

                ServerAdminRole role = p == 1 ? ServerAdminRole.SuperAdmin : ServerAdminRole.None;
                Assert.That(admin.TryRegisterPeer(p, "acct_p" + p, "Player" + p, role, out _), Is.True);

                byte[] ackPkt = PacketWireCodec.EncodePacket(1, NetPacketOpcode.SnapshotAck, (uint)p, PacketWireCodec.EncodeSnapshotAckPayload(10U, 0xFFU));
                Assert.That(transport.SendReliable(p, HostPeerId, "pkt_ack", p, payloadBytes: ackPkt), Is.True);
            }

            AdvanceAndFlush(transport, 500L);
            List<SimulatedPacketEnvelope> hostInbox = new List<SimulatedPacketEnvelope>();
            transport.DrainDeliverable(HostPeerId, hostInbox);
            for (int i = 0; i < hostInbox.Count; i++)
            {
                PacketInspectResult res = guard.InspectIncoming(hostInbox[i].FromPeerId, hostInbox[i].PayloadBytes, hostInbox[i].DeliverAtMs);
                Assert.That(res.IsAccepted, Is.True);
            }

            // SM-11: Reconnect snapshot store + client replicators.
            ReconnectSnapshotHostStore store = new ReconnectSnapshotHostStore(cfgRes.Config.SeedRotation.InitialSeed, maxRetainedDeltas: 32, initialServerTick: 1L);
            ReconnectSnapshotClientReplicator[] replicators = new ReconnectSnapshotClientReplicator[playerCount + 1];
            for (int p = 1; p <= playerCount; p++)
            {
                replicators[p] = new ReconnectSnapshotClientReplicator(cfgRes.Config.SeedRotation.InitialSeed);
            }

            Assert.That(store.TryRecordDestroyedObject("meteor_rock_1", 5L, out _), Is.True);
            Assert.That(store.TryRecordHarvestedCrop("lunar_berry_1", 8L, out _), Is.True);
            store.AdvanceSimulationTicks(3);

            // SM-14: Homestead ACL check for Owner (p1) vs Visitor (p2 if present).
            HomesteadAccessPolicy homestead = HomesteadAccessPolicy.CreateSinglePlayerDefault(1, "acct_p1");
            homestead.ConfigureVisitPolicy("acct_p1", HomesteadVisitMode.WhitelistOnly, maxConcurrentVisitors: 3);
            if (playerCount >= 2)
            {
                homestead.SetMemberRole("acct_p1", "acct_p2", HomesteadAccessRole.Visitor);
                HomesteadAccessDecision vPlace = HomesteadAccessControlRules.EvaluateOperation(homestead, "acct_p2", HomesteadOperation.Place);
                Assert.That(vPlace.Allowed, Is.False);
            }
            HomesteadAccessDecision ownerPlace = HomesteadAccessControlRules.EvaluateOperation(homestead, "acct_p1", HomesteadOperation.Place);
            Assert.That(ownerPlace.Allowed, Is.True);

            // Replicate catch-up package and composite state checkpoint to all active clients over 100ms RTT + 5% drop.
            ServerOpsStatusSnapshot opsSnap = admin.GetStatusSnapshot();
            for (int p = 1; p <= playerCount; p++)
            {
                ReconnectSyncPackage pkg = store.BuildCatchUpPackage(replicators[p].CurrentSequence);
                Assert.That(transport.SendReliable(HostPeerId, p, "jip_pkg", 10L + p, payloadObject: pkg), Is.True);
                Assert.That(transport.SendReliable(HostPeerId, p, "ops_snap", 20L + p, payloadObject: opsSnap), Is.True);
            }

            AdvanceAndFlush(transport, 800L);
            string hostCompositeHash = ComputeCompositeSessionHashFnv1a(
                store.ComputeCurrentStateHash(),
                ComputeServerOpsHashFnv1a(in opsSnap),
                ownerPlace.Allowed,
                playerCount);

            List<SimulatedPacketEnvelope> inbox = new List<SimulatedPacketEnvelope>();
            for (int p = 1; p <= playerCount; p++)
            {
                inbox.Clear();
                transport.DrainDeliverable(p, inbox);
                ServerOpsStatusSnapshot clientOps = default;
                bool hasOps = false;
                for (int i = 0; i < inbox.Count; i++)
                {
                    if (inbox[i].ChannelTag == "jip_pkg")
                    {
                        ReconnectSyncPackage pkg = (ReconnectSyncPackage)inbox[i].PayloadObject;
                        ReconnectApplyStatus st = replicators[p].ApplySyncPackage(pkg);
                        Assert.That(st, Is.EqualTo(ReconnectApplyStatus.Applied));
                    }
                    else if (inbox[i].ChannelTag == "ops_snap")
                    {
                        clientOps = (ServerOpsStatusSnapshot)inbox[i].PayloadObject;
                        hasOps = true;
                    }
                }

                Assert.That(hasOps, Is.True);
                string clientCompositeHash = ComputeCompositeSessionHashFnv1a(
                    replicators[p].CurrentStateHash,
                    ComputeServerOpsHashFnv1a(in clientOps),
                    ownerPlace.Allowed,
                    playerCount);
                Assert.That(clientCompositeHash, Is.EqualTo(hostCompositeHash),
                    $"Composite FNV-1a mismatch for player {p} in {playerCount}-player session.");
            }
        }

        private static void AdvanceAndFlush(SimulatedNetworkTransport transport, long minimumDeltaMs)
        {
            transport.AdvanceTime(minimumDeltaMs);
            long nextDelivery = transport.PeekNextDeliveryTimeMs();
            if (nextDelivery > transport.CurrentTimeMs)
            {
                transport.AdvanceTo(nextDelivery);
            }
        }

        private static void DeliverSnapshotMessages(
            SimulatedNetworkTransport transport,
            ReconnectSnapshotClientReplicator[] clients,
            int[] peerIds)
        {
            List<SimulatedPacketEnvelope> inbox = new List<SimulatedPacketEnvelope>();
            for (int idx = 0; idx < peerIds.Length; idx++)
            {
                int peerId = peerIds[idx];
                inbox.Clear();
                transport.DrainDeliverable(peerId, inbox);

                // Sort deltas by sequence when out-of-order delivery occurs on reliable channel framing.
                inbox.Sort((a, b) => a.Sequence.CompareTo(b.Sequence));
                for (int i = 0; i < inbox.Count; i++)
                {
                    SimulatedPacketEnvelope env = inbox[i];
                    if (env.ChannelTag == "jip_full")
                    {
                        ReconnectApplyStatus st = clients[peerId].ApplyFullSnapshot((JoinInProgressFullSnapshot)env.PayloadObject);
                        Assert.That(st, Is.EqualTo(ReconnectApplyStatus.Applied));
                    }
                    else if (env.ChannelTag == "jip_delta")
                    {
                        ReconnectApplyStatus st = clients[peerId].ApplyDelta((ReconnectSnapshotDelta)env.PayloadObject);
                        Assert.That(st == ReconnectApplyStatus.Applied || st == ReconnectApplyStatus.AlreadyAppliedIdempotent, Is.True);
                    }
                    else if (env.ChannelTag == "jip_pkg")
                    {
                        ReconnectApplyStatus st = clients[peerId].ApplySyncPackage((ReconnectSyncPackage)env.PayloadObject);
                        Assert.That(st == ReconnectApplyStatus.Applied || st == ReconnectApplyStatus.VerifiedUpToDate, Is.True);
                    }
                }
            }
        }

        private static string ComputeCoopEventsHashFnv1a(IReadOnlyList<CoopSyncEvent> events)
        {
            ulong h = Fnv1a64Hasher.OffsetBasis;
            h = Fnv1a64Hasher.StepInt64(h, events.Count);
            for (int i = 0; i < events.Count; i++)
            {
                CoopSyncEvent ev = events[i];
                h = Fnv1a64Hasher.StepInt64(h, ev.ServerTick);
                h = Fnv1a64Hasher.StepInt64(h, (int)ev.Kind);
                h = Fnv1a64Hasher.StepInt64(h, ev.ActorId);
                h = Fnv1a64Hasher.StepInt64(h, ev.TargetId);
                h = Fnv1a64Hasher.StepInt64(h, ev.Amount);
                h = Fnv1a64Hasher.StepInt64(h, ev.RemainingHp);
                h = Fnv1a64Hasher.StepInt64(h, (int)ev.RejectReason);
            }
            return Fnv1a64Hasher.ToHex(h);
        }

        private static string ComputeArenaEventsHashFnv1a(IReadOnlyList<Arena4PEvent> events, in Arena4PSettlement settlement)
        {
            ulong h = Fnv1a64Hasher.OffsetBasis;
            h = Fnv1a64Hasher.StepInt64(h, events.Count);
            for (int i = 0; i < events.Count; i++)
            {
                Arena4PEvent ev = events[i];
                h = Fnv1a64Hasher.StepInt64(h, ev.TimestampMs);
                h = Fnv1a64Hasher.StepInt64(h, (int)ev.Kind);
                h = Fnv1a64Hasher.StepInt64(h, ev.ParticipantId);
                h = Fnv1a64Hasher.StepInt64(h, ev.TargetId);
                h = Fnv1a64Hasher.StepInt64(h, ev.Value);
                h = Fnv1a64Hasher.StepInt64(h, (int)ev.Phase);
            }
            h = Fnv1a64Hasher.StepInt64(h, settlement.WinningTeamIndex);
            h = Fnv1a64Hasher.StepInt64(h, settlement.WinningParticipantId);
            h = Fnv1a64Hasher.StepInt64(h, settlement.RoundsPlayed);
            h = Fnv1a64Hasher.StepInt64(h, settlement.IsDraw ? 1L : 0L);
            return Fnv1a64Hasher.ToHex(h);
        }

        private static string ComputeReconnectFnv1a(ulong seed, long tick, long seq, string sm11Hash)
        {
            ulong h = Fnv1a64Hasher.OffsetBasis;
            h = Fnv1a64Hasher.StepInt64(h, unchecked((long)seed));
            h = Fnv1a64Hasher.StepInt64(h, tick);
            h = Fnv1a64Hasher.StepInt64(h, seq);
            h = Fnv1a64Hasher.StepString(h, sm11Hash);
            return Fnv1a64Hasher.ToHex(h);
        }

        private static string ComputeServerOpsHashFnv1a(in ServerOpsStatusSnapshot snap)
        {
            ulong h = Fnv1a64Hasher.OffsetBasis;
            h = Fnv1a64Hasher.StepInt64(h, unchecked((long)snap.ActiveSeed));
            h = Fnv1a64Hasher.StepInt64(h, snap.SeedRotationCount);
            h = Fnv1a64Hasher.StepInt64(h, snap.ConnectedPeerCount);
            h = Fnv1a64Hasher.StepInt64(h, snap.MaxPlayers);
            h = Fnv1a64Hasher.StepInt64(h, snap.BannedCount);
            h = Fnv1a64Hasher.StepInt64(h, snap.WhitelistEnabled ? 1L : 0L);
            h = Fnv1a64Hasher.StepInt64(h, snap.WhitelistCount);
            h = Fnv1a64Hasher.StepInt64(h, snap.TickRateHz);
            return Fnv1a64Hasher.ToHex(h);
        }

        private static string ComputeCompositeSessionHashFnv1a(
            string snapshotHash,
            string opsHash,
            bool ownerCanPlace,
            int playerCount)
        {
            ulong h = Fnv1a64Hasher.OffsetBasis;
            h = Fnv1a64Hasher.StepString(h, snapshotHash);
            h = Fnv1a64Hasher.StepString(h, opsHash);
            h = Fnv1a64Hasher.StepInt64(h, ownerCanPlace ? 1L : 0L);
            h = Fnv1a64Hasher.StepInt64(h, playerCount);
            return Fnv1a64Hasher.ToHex(h);
        }

        private readonly struct IndexedSyncEvent
        {
            public readonly int Index;
            public readonly CoopSyncEvent Event;

            public IndexedSyncEvent(int index, CoopSyncEvent ev)
            {
                Index = index;
                Event = ev;
            }
        }

        private readonly struct IndexedArenaEvent
        {
            public readonly int Index;
            public readonly Arena4PEvent Event;

            public IndexedArenaEvent(int index, Arena4PEvent ev)
            {
                Index = index;
                Event = ev;
            }
        }
    }
}
