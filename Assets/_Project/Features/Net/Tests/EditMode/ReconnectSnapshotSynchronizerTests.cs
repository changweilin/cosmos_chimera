using System;
using Cosmimera.Net.Api;
using Cosmimera.Net.Runtime.Model;
using NUnit.Framework;

namespace Cosmimera.Net.Tests
{
    /// <summary>
    /// EditMode unit tests for P6-07 Join-in-Progress full snapshots, disconnect/reconnect delta catch-up,
    /// idempotent replay, and deterministic state hashing.
    /// </summary>
    /// <remarks>Pre: none. Post: verifies full sync, delta catch-up, fallback, idempotency, rollback, and hash invariance. Side effects: none.</remarks>
    [TestFixture]
    public sealed class ReconnectSnapshotSynchronizerTests
    {
        private const ulong SessionPlanetSeed = 0x51A7E20261214UL;

        /// <summary>Verifies that a mid-run Join-in-Progress client receives a full snapshot matching all authoritative fields and hash.</summary>
        /// <remarks>Pre: none. Post: client state and StateHash exactly match host across all synced categories. Side effects: none.</remarks>
        [Test]
        public void JoinInProgress_FullSnapshot_ReplicatesAllAuthoritativeStateAndHash()
        {
            var host = new ReconnectSnapshotHostStore(SessionPlanetSeed, maxRetainedDeltas: 32, initialServerTick: 100);
            Assert.That(host.TryRecordDestroyedObject("prop_rock_042", 101, out _), Is.True);
            Assert.That(host.TryRecordHarvestedCrop("field_03_cell_11", 102, out _), Is.True);
            Assert.That(host.TryRecordHarvestedOreVein("vein_iron_007", 103, out _), Is.True);
            host.SetRegionWeatherOverride(
                new RegionWeatherOverrideState("region_highlands", "storm", remainingDurationTicks: 300, cooldownRemainingTicks: 600, sourcePeerId: 1),
                serverTick: 104);
            host.TriggerPeerDodgeRoll(
                peerId: 1,
                baseCooldownTicks: 60,
                multiplierPermille: 750,
                stealthSpeedMmPerSec: 1900,
                serverTick: 105);

            // Fresh client joining mid-run passes lastKnownSequence = -1
            ReconnectSyncPackage joinPackage = host.BuildCatchUpPackage(clientLastKnownSequence: -1);
            Assert.That(joinPackage.Mode, Is.EqualTo(ReconnectSyncMode.FullSnapshot));
            Assert.That(joinPackage.FullSnapshot, Is.Not.Null);

            var client = new ReconnectSnapshotClientReplicator(SessionPlanetSeed);
            ReconnectApplyStatus status = client.ApplySyncPackage(joinPackage);

            Assert.That(status, Is.EqualTo(ReconnectApplyStatus.Applied));
            Assert.That(client.HasSynchronized, Is.True);
            Assert.That(client.CurrentSequence, Is.EqualTo(host.CurrentSequence));
            Assert.That(client.ServerTick, Is.EqualTo(host.ServerTick));
            Assert.That(client.CurrentStateHash, Is.EqualTo(host.CurrentStateHash));
            Assert.That(client.IsObjectDestroyed("prop_rock_042"), Is.True);
            Assert.That(client.IsCropHarvested("field_03_cell_11"), Is.True);
            Assert.That(client.IsOreVeinHarvested("vein_iron_007"), Is.True);

            Assert.That(client.TryGetRegionWeatherOverride("region_highlands", out RegionWeatherOverrideState weather), Is.True);
            Assert.That(weather.WeatherKindId, Is.EqualTo("storm"));
            Assert.That(weather.RemainingDurationTicks, Is.EqualTo(300));
            Assert.That(weather.CooldownRemainingTicks, Is.EqualTo(600));

            Assert.That(client.TryGetPeerState(1, out ReconnectPeerAuthoritativeState peer), Is.True);
            Assert.That(peer.RollCooldownRemainingTicks, Is.EqualTo(45));
            Assert.That(peer.RollCooldownMultiplierPermille, Is.EqualTo(750));
            Assert.That(peer.StealthSpeedMmPerSec, Is.EqualTo(1900));
            Assert.That(peer.IsStealthConcealed, Is.True);
        }

        /// <summary>Verifies disconnect/reconnect delta catch-up converges to the exact host state hash including tick advancement.</summary>
        /// <remarks>Pre: none. Post: client catches up via DeltaCatchUp and matches host hash bit-for-bit. Side effects: none.</remarks>
        [Test]
        public void DisconnectAndReconnect_WithinDeltaWindow_CatchesUpViaDeltasToExactHostHash()
        {
            var host = new ReconnectSnapshotHostStore(SessionPlanetSeed, maxRetainedDeltas: 64, initialServerTick: 10);
            host.TryRecordDestroyedObject("prop_crate_01", 11, out _);
            host.SetRegionWeatherOverride(
                new RegionWeatherOverrideState("region_valley", "fog", remainingDurationTicks: 50, cooldownRemainingTicks: 100, sourcePeerId: 2),
                serverTick: 12);
            host.TriggerPeerDodgeRoll(peerId: 2, baseCooldownTicks: 40, multiplierPermille: 1250, stealthSpeedMmPerSec: 3100, serverTick: 13);

            var client = new ReconnectSnapshotClientReplicator(SessionPlanetSeed);
            Assert.That(client.ApplySyncPackage(host.BuildCatchUpPackage(-1)), Is.EqualTo(ReconnectApplyStatus.Applied));
            long sequenceAtDisconnect = client.CurrentSequence;

            // Client disconnects; host continues simulating mutations and ticking timers
            host.TryRecordHarvestedCrop("field_01_cell_04", 20, out _);
            host.TryRecordHarvestedOreVein("vein_copper_02", 21, out _);
            host.AdvanceSimulationTicks(elapsedTicks: 30);
            host.TryRecordDestroyedObject("prop_barrel_09", 55, out _);

            ReconnectSyncPackage catchUp = host.BuildCatchUpPackage(sequenceAtDisconnect);
            Assert.That(catchUp.Mode, Is.EqualTo(ReconnectSyncMode.DeltaCatchUp));
            Assert.That(catchUp.Deltas.Count, Is.EqualTo(4));

            ReconnectApplyStatus applyStatus = client.ApplySyncPackage(catchUp);
            Assert.That(applyStatus, Is.EqualTo(ReconnectApplyStatus.Applied));
            Assert.That(client.CurrentSequence, Is.EqualTo(host.CurrentSequence));
            Assert.That(client.ServerTick, Is.EqualTo(host.ServerTick));
            Assert.That(client.CurrentStateHash, Is.EqualTo(host.CurrentStateHash));

            Assert.That(client.TryGetRegionWeatherOverride("region_valley", out RegionWeatherOverrideState weather), Is.True);
            Assert.That(weather.RemainingDurationTicks, Is.EqualTo(20));
            Assert.That(weather.CooldownRemainingTicks, Is.EqualTo(70));

            Assert.That(client.TryGetPeerState(2, out ReconnectPeerAuthoritativeState peer), Is.True);
            // 40 * 1250 / 1000 = 50 ticks, minus 30 elapsed ticks = 20 remaining
            Assert.That(peer.RollCooldownRemainingTicks, Is.EqualTo(20));
            Assert.That(peer.IsStealthConcealed, Is.False);

            // Subsequent reconnect with no new changes returns UpToDate
            ReconnectSyncPackage upToDate = host.BuildCatchUpPackage(client.CurrentSequence);
            Assert.That(upToDate.Mode, Is.EqualTo(ReconnectSyncMode.UpToDate));
            Assert.That(client.ApplySyncPackage(upToDate), Is.EqualTo(ReconnectApplyStatus.VerifiedUpToDate));
        }

        /// <summary>Verifies fallback to FullSnapshot when a reconnecting client falls outside the retained delta window.</summary>
        /// <remarks>Pre: none. Post: host emits FullSnapshot and client converges cleanly. Side effects: none.</remarks>
        [Test]
        public void DisconnectAndReconnect_OutsideDeltaWindow_FallsBackToFullSnapshot()
        {
            var host = new ReconnectSnapshotHostStore(SessionPlanetSeed, maxRetainedDeltas: 2, initialServerTick: 0);
            var client = new ReconnectSnapshotClientReplicator(SessionPlanetSeed);
            Assert.That(client.ApplySyncPackage(host.BuildCatchUpPackage(-1)), Is.EqualTo(ReconnectApplyStatus.Applied));
            long staleSeq = client.CurrentSequence;

            host.TryRecordDestroyedObject("prop_01", 1, out _);
            host.TryRecordDestroyedObject("prop_02", 2, out _);
            host.TryRecordDestroyedObject("prop_03", 3, out _);
            host.TryRecordDestroyedObject("prop_04", 4, out _);

            Assert.That(host.RetainedDeltaCount, Is.EqualTo(2));
            ReconnectSyncPackage fallback = host.BuildCatchUpPackage(staleSeq);
            Assert.That(fallback.Mode, Is.EqualTo(ReconnectSyncMode.FullSnapshot));
            Assert.That(client.ApplySyncPackage(fallback), Is.EqualTo(ReconnectApplyStatus.Applied));
            Assert.That(client.CurrentStateHash, Is.EqualTo(host.CurrentStateHash));
            Assert.That(client.IsObjectDestroyed("prop_01"), Is.True);
            Assert.That(client.IsObjectDestroyed("prop_04"), Is.True);
        }

        /// <summary>Verifies idempotent replay of duplicate full snapshots, duplicate deltas, and duplicate host mutations.</summary>
        /// <remarks>Pre: none. Post: replaying already-applied payloads returns AlreadyAppliedIdempotent with unchanged hash. Side effects: none.</remarks>
        [Test]
        public void IdempotentReplay_DuplicateFullSnapshotsAndDeltas_LeaveStateAndHashUnchanged()
        {
            var host = new ReconnectSnapshotHostStore(SessionPlanetSeed, maxRetainedDeltas: 16, initialServerTick: 5);
            Assert.That(host.TryRecordDestroyedObject("prop_tree_01", 6, out _), Is.True);
            // Duplicate host mutation is a no-op
            Assert.That(host.TryRecordDestroyedObject("prop_tree_01", 7, out ReconnectSnapshotDelta dupDelta), Is.False);
            Assert.That(dupDelta, Is.Null);

            JoinInProgressFullSnapshot full = host.CaptureFullSnapshot();
            var client = new ReconnectSnapshotClientReplicator(SessionPlanetSeed);

            Assert.That(client.ApplyFullSnapshot(full), Is.EqualTo(ReconnectApplyStatus.Applied));
            string hashAfterFull = client.CurrentStateHash;

            // Replaying same full snapshot is idempotent
            Assert.That(client.ApplyFullSnapshot(full), Is.EqualTo(ReconnectApplyStatus.AlreadyAppliedIdempotent));
            Assert.That(client.CurrentStateHash, Is.EqualTo(hashAfterFull));

            // Apply two deltas, then replay the entire delta package and individual deltas
            Assert.That(host.TryRecordHarvestedCrop("crop_a", 10, out ReconnectSnapshotDelta d1), Is.True);
            Assert.That(host.TryRecordHarvestedOreVein("ore_a", 11, out ReconnectSnapshotDelta d2), Is.True);
            ReconnectSyncPackage pkg = host.BuildCatchUpPackage(full.SequenceNumber);

            Assert.That(client.ApplySyncPackage(pkg), Is.EqualTo(ReconnectApplyStatus.Applied));
            string hashAfterCatchUp = client.CurrentStateHash;

            Assert.That(client.ApplyDelta(d1), Is.EqualTo(ReconnectApplyStatus.AlreadyAppliedIdempotent));
            Assert.That(client.ApplyDelta(d2), Is.EqualTo(ReconnectApplyStatus.AlreadyAppliedIdempotent));
            Assert.That(client.ApplySyncPackage(pkg), Is.EqualTo(ReconnectApplyStatus.AlreadyAppliedIdempotent));
            Assert.That(client.CurrentStateHash, Is.EqualTo(hashAfterCatchUp));
            Assert.That(client.CurrentSequence, Is.EqualTo(host.CurrentSequence));
        }

        /// <summary>Verifies sequence gap detection and atomic rollback on tampered delta hash mismatch.</summary>
        /// <remarks>Pre: none. Post: gaps and tampered hashes do not corrupt committed client state. Side effects: none.</remarks>
        [Test]
        public void ApplyDelta_SequenceGapAndTamperedHash_RejectAndPreserveCommittedState()
        {
            var host = new ReconnectSnapshotHostStore(SessionPlanetSeed, maxRetainedDeltas: 16, initialServerTick: 0);
            var client = new ReconnectSnapshotClientReplicator(SessionPlanetSeed);
            Assert.That(client.ApplyFullSnapshot(host.CaptureFullSnapshot()), Is.EqualTo(ReconnectApplyStatus.Applied));

            Assert.That(host.TryRecordDestroyedObject("prop_a", 1, out ReconnectSnapshotDelta d1), Is.True);
            Assert.That(host.TryRecordDestroyedObject("prop_b", 2, out ReconnectSnapshotDelta d2), Is.True);

            // Out-of-order delta d2 before d1 triggers SequenceGapRequiresResync
            Assert.That(client.ApplyDelta(d2), Is.EqualTo(ReconnectApplyStatus.SequenceGapRequiresResync));
            Assert.That(client.CurrentSequence, Is.EqualTo(0));
            Assert.That(client.IsObjectDestroyed("prop_b"), Is.False);

            // Tampered expected hash on d1 triggers HashMismatchRequiresResync and atomic rollback
            var tampered = new ReconnectSnapshotDelta(
                fromSequence: d1.FromSequence,
                sequenceNumber: d1.SequenceNumber,
                serverTick: d1.ServerTick,
                addedDestroyedObjectIds: d1.AddedDestroyedObjectIds,
                addedHarvestedCropIds: d1.AddedHarvestedCropIds,
                addedHarvestedOreVeinIds: d1.AddedHarvestedOreVeinIds,
                upsertedWeatherOverrides: d1.UpsertedWeatherOverrides,
                clearedWeatherRegionIds: d1.ClearedWeatherRegionIds,
                upsertedPeerStates: d1.UpsertedPeerStates,
                removedPeerIds: d1.RemovedPeerIds,
                expectedResultHash: "0000000000000000");

            string hashBeforeTamper = client.CurrentStateHash;
            Assert.That(client.ApplyDelta(tampered), Is.EqualTo(ReconnectApplyStatus.HashMismatchRequiresResync));
            Assert.That(client.CurrentSequence, Is.EqualTo(0));
            Assert.That(client.CurrentStateHash, Is.EqualTo(hashBeforeTamper));
            Assert.That(client.IsObjectDestroyed("prop_a"), Is.False);

            // Valid d1 and d2 still apply cleanly after rollback
            Assert.That(client.ApplyDelta(d1), Is.EqualTo(ReconnectApplyStatus.Applied));
            Assert.That(client.ApplyDelta(d2), Is.EqualTo(ReconnectApplyStatus.Applied));
            Assert.That(client.CurrentStateHash, Is.EqualTo(host.CurrentStateHash));
        }

        /// <summary>Verifies deterministic state hash invariance regardless of collection insertion order and detects planet seed mismatch.</summary>
        /// <remarks>Pre: none. Post: identical logical sets in different orders yield identical 16-char hex hashes. Side effects: none.</remarks>
        [Test]
        public void DeterministicStateHash_IsOrderIndependentAndRejectsWrongPlanetSeed()
        {
            var weatherA = new RegionWeatherOverrideState("region_alpha", "rain", 100, 200, 1);
            var weatherB = new RegionWeatherOverrideState("region_beta", "snow", 50, 150, 2);
            var peer1 = new ReconnectPeerAuthoritativeState(1, 10, 1000, 1500, 2500);
            var peer2 = new ReconnectPeerAuthoritativeState(2, 25, 800, 3200, 2500);

            var snapOrder1 = new JoinInProgressFullSnapshot(
                JoinInProgressFullSnapshot.CurrentSchemaVersion,
                SessionPlanetSeed,
                serverTick: 500,
                sequenceNumber: 12,
                destroyedObjectIds: new[] { "prop_z", "prop_a", "prop_m", "prop_a" },
                harvestedCropIds: new[] { "crop_2", "crop_1" },
                harvestedOreVeinIds: new[] { "ore_9", "ore_3" },
                regionWeatherOverrides: new[] { weatherB, weatherA },
                peerStates: new[] { peer2, peer1 });

            var snapOrder2 = new JoinInProgressFullSnapshot(
                JoinInProgressFullSnapshot.CurrentSchemaVersion,
                SessionPlanetSeed,
                serverTick: 500,
                sequenceNumber: 12,
                destroyedObjectIds: new[] { "prop_a", "prop_m", "prop_z" },
                harvestedCropIds: new[] { "crop_1", "crop_2" },
                harvestedOreVeinIds: new[] { "ore_3", "ore_9" },
                regionWeatherOverrides: new[] { weatherA, weatherB },
                peerStates: new[] { peer1, peer2 });

            Assert.That(snapOrder1.StateHash.Length, Is.EqualTo(16));
            Assert.That(snapOrder1.StateHash, Is.EqualTo(snapOrder2.StateHash));
            Assert.That(JoinInProgressSnapshotHasher.VerifySnapshotHash(snapOrder1), Is.True);

            var wrongSeedClient = new ReconnectSnapshotClientReplicator(SessionPlanetSeed ^ 0xFFUL);
            Assert.That(wrongSeedClient.ApplyFullSnapshot(snapOrder1), Is.EqualTo(ReconnectApplyStatus.InvalidPayload));
        }

        /// <summary>Verifies that AdvanceSimulationTicks automatically clears expired weather overrides when both duration and cooldown reach zero.</summary>
        /// <remarks>Pre: none. Post: expired region weather override is removed on both host and client with identical hash. Side effects: none.</remarks>
        [Test]
        public void AdvanceSimulationTicks_ExpiredWeatherOverride_ClearedDeterministicallyOnHostAndClient()
        {
            var host = new ReconnectSnapshotHostStore(SessionPlanetSeed, maxRetainedDeltas: 16, initialServerTick: 0);
            host.SetRegionWeatherOverride(
                new RegionWeatherOverrideState("region_desert", "sandstorm", remainingDurationTicks: 10, cooldownRemainingTicks: 25, sourcePeerId: 1),
                serverTick: 5);

            var client = new ReconnectSnapshotClientReplicator(SessionPlanetSeed);
            Assert.That(client.ApplySyncPackage(host.BuildCatchUpPackage(-1)), Is.EqualTo(ReconnectApplyStatus.Applied));

            ReconnectSnapshotDelta tickDelta = host.AdvanceSimulationTicks(elapsedTicks: 30);
            Assert.That(tickDelta.ClearedWeatherRegionIds.Count, Is.EqualTo(1));
            Assert.That(tickDelta.ClearedWeatherRegionIds[0], Is.EqualTo("region_desert"));

            Assert.That(client.ApplyDelta(tickDelta), Is.EqualTo(ReconnectApplyStatus.Applied));
            Assert.That(client.TryGetRegionWeatherOverride("region_desert", out _), Is.False);
            Assert.That(client.CurrentStateHash, Is.EqualTo(host.CurrentStateHash));
        }
    }
}
