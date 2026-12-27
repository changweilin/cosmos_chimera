using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Net.Api;
using NUnit.Framework;

namespace Cosmimera.Net.Tests.EditMode
{
    [TestFixture]
    public sealed class DungeonSyncDataRulesTests
    {
        private const ulong FixedSeed = 0x5033363220261226UL;
        private const int FixedGeneratorVersion = 3;

        private static DungeonSyncSnapshot BuildBaselineSnapshot()
        {
            var destructibles = new[]
            {
                new DungeonDestructibleState("pillar_b", isDestroyed: false, isPermanentBlocker: true, replacesWithOpenPassage: false, destroyedAtTick: -1),
                new DungeonDestructibleState("gate_a", isDestroyed: true, isPermanentBlocker: false, replacesWithOpenPassage: true, destroyedAtTick: 12),
            };

            var hazards = new[]
            {
                new DungeonHazardTimerState("vent_01", DungeonHazardPhase.Telegraph, 4000, 1500, 2000, 2500, remainingPhaseMs: 1000, deferCount: 0, lastUpdatedTick: 20),
                new DungeonHazardTimerState("arc_02", DungeonHazardPhase.Idle, 3000, 1000, 1500, 2000, remainingPhaseMs: 2500, deferCount: 1, lastUpdatedTick: 20),
            };

            var switches = new[]
            {
                new DungeonSwitchState("relay_west", isActivated: true, isPowered: true, activatedAtTick: 15),
                new DungeonSwitchState("relay_east", isActivated: false, isPowered: true, activatedAtTick: -1),
            };

            return new DungeonSyncSnapshot(
                DungeonSyncDataRules.CodecVersion,
                FixedGeneratorVersion,
                FixedSeed,
                "tower",
                "room_03",
                serverTick: 20,
                sequence: 10,
                serverTimeMs: 5000,
                destructibles,
                hazards,
                switches);
        }

        [Test]
        public void Snapshot_binary_roundtrip_is_deterministic_order_independent_and_detects_tampering()
        {
            DungeonSyncSnapshot a = BuildBaselineSnapshot();

            // Same entities supplied in reversed order must yield identical hash and wire bytes.
            var reversed = new DungeonSyncSnapshot(
                DungeonSyncDataRules.CodecVersion,
                FixedGeneratorVersion,
                FixedSeed,
                "tower",
                "room_03",
                serverTick: 20,
                sequence: 10,
                serverTimeMs: 5000,
                new[] { a.Destructibles[1], a.Destructibles[0] },
                new[] { a.Hazards[1], a.Hazards[0] },
                new[] { a.Switches[1], a.Switches[0] });

            Assert.That(reversed.StateHash, Is.EqualTo(a.StateHash));

            byte[] bytesA = DungeonSyncDataRules.SerializeSnapshot(a);
            byte[] bytesRev = DungeonSyncDataRules.SerializeSnapshot(reversed);
            Assert.That(bytesRev, Is.EqualTo(bytesA));

            DungeonSyncApplyStatus status = DungeonSyncDataRules.DeserializeSnapshot(
                bytesA,
                DungeonSyncDataRules.CodecVersion,
                out DungeonSyncSnapshot decoded);
            Assert.That(status, Is.EqualTo(DungeonSyncApplyStatus.Applied));
            Assert.That(decoded, Is.Not.Null);
            Assert.That(decoded.StateHash, Is.EqualTo(a.StateHash));
            Assert.That(decoded.Destructibles.Count, Is.EqualTo(2));
            Assert.That(decoded.Hazards.Count, Is.EqualTo(2));
            Assert.That(decoded.Switches.Count, Is.EqualTo(2));

            // Wrong expected codec version rejects frame.
            Assert.That(
                DungeonSyncDataRules.DeserializeSnapshot(bytesA, DungeonSyncDataRules.CodecVersion + 1, out _),
                Is.EqualTo(DungeonSyncApplyStatus.VersionMismatchRejected));

            // Single bit flip invalidates checksum.
            byte[] corrupted = (byte[])bytesA.Clone();
            corrupted[corrupted.Length / 2] ^= 0x01;
            Assert.That(
                DungeonSyncDataRules.DeserializeSnapshot(corrupted, DungeonSyncDataRules.CodecVersion, out _),
                Is.EqualTo(DungeonSyncApplyStatus.InvalidPayload));
        }

        [Test]
        public void Diff_serialization_apply_idempotency_gap_detection_and_hash_rollback()
        {
            DungeonSyncSnapshot baseline = BuildBaselineSnapshot();

            var updatedDestructible = new DungeonDestructibleState("pillar_b", isDestroyed: true, isPermanentBlocker: true, replacesWithOpenPassage: false, destroyedAtTick: 35);
            var updatedSwitch = new DungeonSwitchState("relay_east", isActivated: true, isPowered: true, activatedAtTick: 36);

            var expectedTarget = new DungeonSyncSnapshot(
                baseline.CodecVersion,
                baseline.GeneratorVersion,
                baseline.PlanetSeed,
                baseline.DungeonId,
                baseline.RoomId,
                serverTick: 36,
                sequence: 11,
                serverTimeMs: 5800,
                new[] { baseline.Destructibles[0], updatedDestructible },
                baseline.Hazards,
                new[] { baseline.Switches[1], updatedSwitch });

            var diff = new DungeonSyncDiff(
                baseline.CodecVersion,
                baseline.GeneratorVersion,
                baseline.PlanetSeed,
                baseline.DungeonId,
                baseline.RoomId,
                baseSequence: 10,
                targetSequence: 11,
                serverTick: 36,
                serverTimeMs: 5800,
                expectedTargetHash: expectedTarget.StateHash,
                new[] { updatedDestructible },
                null,
                new[] { updatedSwitch });

            byte[] diffBytes = DungeonSyncDataRules.SerializeDiff(diff);
            Assert.That(
                DungeonSyncDataRules.DeserializeDiff(diffBytes, DungeonSyncDataRules.CodecVersion, out DungeonSyncDiff decodedDiff),
                Is.EqualTo(DungeonSyncApplyStatus.Applied));

            Assert.That(
                DungeonSyncDataRules.ApplyDiff(baseline, decodedDiff, out DungeonSyncSnapshot applied),
                Is.EqualTo(DungeonSyncApplyStatus.Applied));
            Assert.That(applied.StateHash, Is.EqualTo(expectedTarget.StateHash));

            // Replaying same diff is idempotent.
            Assert.That(
                DungeonSyncDataRules.ApplyDiff(applied, decodedDiff, out DungeonSyncSnapshot replayResult),
                Is.EqualTo(DungeonSyncApplyStatus.AlreadyAppliedIdempotent));
            Assert.That(replayResult.StateHash, Is.EqualTo(applied.StateHash));

            // Sequence gap is rejected.
            var gapDiff = new DungeonSyncDiff(
                baseline.CodecVersion, baseline.GeneratorVersion, baseline.PlanetSeed,
                baseline.DungeonId, baseline.RoomId,
                baseSequence: 12, targetSequence: 13, serverTick: 40, serverTimeMs: 6000,
                expectedTargetHash: expectedTarget.StateHash, null, null, null);
            Assert.That(
                DungeonSyncDataRules.ApplyDiff(applied, gapDiff, out DungeonSyncSnapshot gapResult),
                Is.EqualTo(DungeonSyncApplyStatus.SequenceGapRequiresResync));
            Assert.That(gapResult.Sequence, Is.EqualTo(applied.Sequence));

            // Hash mismatch rolls back atomically to baseline.
            var badHashDiff = new DungeonSyncDiff(
                baseline.CodecVersion, baseline.GeneratorVersion, baseline.PlanetSeed,
                baseline.DungeonId, baseline.RoomId,
                baseSequence: 10, targetSequence: 11, serverTick: 36, serverTimeMs: 5800,
                expectedTargetHash: "0000000000000000",
                new[] { updatedDestructible }, null, null);
            Assert.That(
                DungeonSyncDataRules.ApplyDiff(baseline, badHashDiff, out DungeonSyncSnapshot rolledBack),
                Is.EqualTo(DungeonSyncApplyStatus.HashMismatchRolledBack));
            Assert.That(rolledBack.StateHash, Is.EqualTo(baseline.StateHash));
        }

        [Test]
        public void Reconnect_timer_reconciliation_handles_negative_elapsed_multi_phase_wrap_and_deferred_exit()
        {
            // Cycle: Idle 4000 -> Telegraph 1500 -> Trigger 2000 -> Recover 2500 (total 10000 ms)
            var state = new DungeonHazardTimerState(
                "vent_01", DungeonHazardPhase.Telegraph, 4000, 1500, 2000, 2500,
                remainingPhaseMs: 1000, deferCount: 0, lastUpdatedTick: 10);

            // Negative elapsed clamped to 0.
            DungeonHazardTimerState neg = DungeonSyncDataRules.ReconcileHazardTimer(state, -500, 12);
            Assert.That(neg.Phase, Is.EqualTo(DungeonHazardPhase.Telegraph));
            Assert.That(neg.RemainingPhaseMs, Is.EqualTo(1000));
            Assert.That(neg.LastUpdatedTick, Is.EqualTo(12));

            // 1000 ms finishes Telegraph -> enters Trigger with full 2000 ms; +500 ms -> Trigger 1500 ms left.
            DungeonHazardTimerState intoTrigger = DungeonSyncDataRules.ReconcileHazardTimer(state, 1500, 20);
            Assert.That(intoTrigger.Phase, Is.EqualTo(DungeonHazardPhase.Trigger));
            Assert.That(intoTrigger.RemainingPhaseMs, Is.EqualTo(1500));

            // Huge 10-hour reconnect gap (36,000,000 ms) wraps cleanly via O(1) modular reduction.
            DungeonHazardTimerState afterLongGap = DungeonSyncDataRules.ReconcileHazardTimer(state, 36001500L, 99999);
            Assert.That(afterLongGap.Phase, Is.EqualTo(DungeonHazardPhase.Trigger));
            Assert.That(afterLongGap.RemainingPhaseMs, Is.EqualTo(1500));

            // Deferred transitions to Telegraph once defer timer expires.
            var deferred = new DungeonHazardTimerState(
                "vent_01", DungeonHazardPhase.Deferred, 4000, 1500, 2000, 2500,
                remainingPhaseMs: 800, deferCount: 2, lastUpdatedTick: 10);
            DungeonHazardTimerState postDefer = DungeonSyncDataRules.ReconcileHazardTimer(deferred, 1000, 30);
            Assert.That(postDefer.Phase, Is.EqualTo(DungeonHazardPhase.Telegraph));
            Assert.That(postDefer.RemainingPhaseMs, Is.EqualTo(1300));
        }

        [Test]
        public void Duplicate_hit_ledger_suppresses_exact_replays_and_tick_window_duplicates()
        {
            var ledger = new DungeonDuplicateHitLedger(maxEntries: 4, dedupWindowTicks: 10);
            var key1 = new DungeonHitEventKey("vent_01", "player_1", cycleIndex: 1, tick: 100);
            var keySameTickDiffCycle = new DungeonHitEventKey("vent_01", "player_1", cycleIndex: 2, tick: 105);
            var keyAfterWindow = new DungeonHitEventKey("vent_01", "player_1", cycleIndex: 2, tick: 112);
            var keyOtherActor = new DungeonHitEventKey("vent_01", "player_2", cycleIndex: 1, tick: 101);

            Assert.That(ledger.TryAccept(key1), Is.True);
            Assert.That(ledger.TryAccept(key1), Is.False, "Exact replay must be suppressed.");
            Assert.That(ledger.TryAccept(keySameTickDiffCycle), Is.False, "Hit inside tick dedup window must be suppressed.");
            Assert.That(ledger.TryAccept(keyOtherActor), Is.True, "Different actor must not be blocked.");
            Assert.That(ledger.TryAccept(keyAfterWindow), Is.True, "Hit outside dedup window must be accepted.");
        }

        [Test]
        public void Permanent_block_prevention_rejects_severing_sole_route_and_allows_redundant_path()
        {
            var edges = new List<DungeonRouteEdge>
            {
                new DungeonRouteEdge("entry", "mid_a", blockerElementId: "collapse_a"),
                new DungeonRouteEdge("mid_a", "arena"),
                new DungeonRouteEdge("entry", "mid_b", blockerElementId: "collapse_b"),
                new DungeonRouteEdge("mid_b", "arena"),
                new DungeonRouteEdge("arena", "exit"),
            };

            // Blocking only one branch leaves arena and exit reachable.
            Assert.That(
                DungeonSyncDataRules.ValidatePermanentBlockPrevention("entry", "arena", "exit", edges, new[] { "collapse_a" }),
                Is.EqualTo(DungeonSyncApplyStatus.Applied));

            // Blocking both branches severs sole route -> rejected.
            Assert.That(
                DungeonSyncDataRules.ValidatePermanentBlockPrevention("entry", "arena", "exit", edges, new[] { "collapse_a", "collapse_b" }),
                Is.EqualTo(DungeonSyncApplyStatus.PermanentBlockRejected));
        }

        [Test]
        public void Pre_battle_checkpoint_restores_exact_baseline_entities_and_clears_hit_ledger()
        {
            DungeonSyncSnapshot baseline = BuildBaselineSnapshot();
            DungeonPreBattleCheckpoint checkpoint = DungeonSyncDataRules.CapturePreBattleCheckpoint("pre_boss_room_03", baseline);

            var ledger = new DungeonDuplicateHitLedger(maxEntries: 16, dedupWindowTicks: 5);
            Assert.That(ledger.TryAccept(new DungeonHitEventKey("vent_01", "player_1", 1, 25)), Is.True);
            Assert.That(ledger.RetainedKeyCount, Is.EqualTo(1));

            DungeonSyncSnapshot restored = DungeonSyncDataRules.RestorePreBattleState(
                checkpoint,
                reloadServerTick: 200,
                reloadServerTimeMs: 14000,
                nextSequence: 50,
                hitLedger: ledger);

            Assert.That(ledger.RetainedKeyCount, Is.EqualTo(0));
            Assert.That(restored.Sequence, Is.EqualTo(50));
            Assert.That(restored.ServerTick, Is.EqualTo(200));
            Assert.That(restored.ServerTimeMs, Is.EqualTo(14000));
            Assert.That(restored.Destructibles, Is.EqualTo(baseline.Destructibles));
            Assert.That(restored.Hazards, Is.EqualTo(baseline.Hazards));
            Assert.That(restored.Switches, Is.EqualTo(baseline.Switches));

            // Snapshot timer reconciliation produces valid deterministic state progression.
            DungeonSyncSnapshot advanced = DungeonSyncDataRules.ReconcileSnapshotTimers(restored, 15500, 230);
            Assert.That(advanced.Sequence, Is.EqualTo(51));
            Assert.That(advanced.Hazards[1].Phase, Is.EqualTo(DungeonHazardPhase.Trigger));
        }


        [Test]
        public void Snapshot_rejects_duplicate_destructible_ids()
        {
            var dups = new[]
            {
                new DungeonDestructibleState("pillar_1", false, false, false, 1),
                new DungeonDestructibleState("pillar_1", true, false, false, 2),
            };
            Assert.Throws<ContractException>(() => new DungeonSyncSnapshot(
                DungeonSyncDataRules.CodecVersion, 1, 1UL, "volcano", "r1", 1, 1, 100, dups, null, null));
        }

        [Test]
        public void Duplicate_hit_ledger_evicts_old_keys_and_bounds_pair_state()
        {
            var ledger = new DungeonDuplicateHitLedger(maxEntries: 2, dedupWindowTicks: 5L);
            Assert.That(ledger.TryAccept(new DungeonHitEventKey("h1", "a1", 0, 10)), Is.True);
            Assert.That(ledger.TryAccept(new DungeonHitEventKey("h2", "a2", 0, 11)), Is.True);
            Assert.That(ledger.TryAccept(new DungeonHitEventKey("h3", "a3", 0, 12)), Is.True);
            Assert.That(ledger.RetainedKeyCount, Is.EqualTo(2));
            // h1/a1 was evicted, so a new hit with different cycle at tick 13 is not blocked by stale pair state
            Assert.That(ledger.TryAccept(new DungeonHitEventKey("h1", "a1", 1, 13)), Is.True);
        }

        [Test]
        public void Hazard_warning_contract_validates_bounds_and_roundtrips_with_diff_clear_and_reload()
        {
            Assert.Throws<ContractException>(() => new DungeonHazardWarningState(
                " ", 0, 1000000, 0, 0, 2500, 1500, 1000, 2500, false, 0, false, 0, 0, 0, 1));
            Assert.Throws<ContractException>(() => new DungeonHazardWarningState(
                "h1", -1, 1000000, 0, 0, 2500, 1500, 1000, 2500, false, 0, false, 0, 0, 0, 1));
            Assert.Throws<ContractException>(() => new DungeonHazardWarningState(
                "h1", 0, 0, 0, 0, 2500, 1500, 1000, 2500, false, 0, false, 0, 0, 0, 1));
            Assert.Throws<ContractException>(() => new DungeonHazardWarningState(
                "h1", 0, 1000000, 0, 0, 0, 1500, 1000, 2500, false, 0, false, 0, 0, 0, 1));
            Assert.Throws<ContractException>(() => new DungeonHazardWarningState(
                "h1", 0, 1000000, 0, 0, 2500, 0, 1000, 2500, false, 0, false, 0, 0, 0, 1));
            Assert.Throws<ContractException>(() => new DungeonHazardWarningState(
                "h1", 0, 1000000, 0, 0, 2500, 1500, 2500, 2400, false, 0, false, 0, 0, 0, 1));
            Assert.Throws<ContractException>(() => new DungeonHazardWarningState(
                "h1", 0, 1000000, 0, 0, 2500, 1500, 1000, 2500, false, 2, false, 0, 0, 0, 1));
            Assert.Throws<ContractException>(() => new DungeonHazardWarningState(
                "h1", 0, 1000000, 0, 0, 2500, 1500, 1000, 2500, false, 0, true, 0, 0, 0, 1));
            Assert.Throws<ContractException>(() => new DungeonHazardWarningState(
                "h1", 0, 1000000, 0, 0, 2500, 1500, 1000, 2500, false, 0, false, 0, 0, 0, -1));

            var w1 = new DungeonHazardWarningState(
                "vent_01", 2, 0, 1000000, 0, 2500, 1500, 6500, 8500, false, 1, true, 1000000, 0, 0, 25);
            var w2 = new DungeonHazardWarningState(
                "arc_02", 4, 0, 0, 1000000, 1800, 1200, 6200, 8000, true, 0, false, 999, 888, 777, 25);
            Assert.That(w2.RefugeDirXMicro, Is.EqualTo(0));
            Assert.That(w2.RefugeDirYMicro, Is.EqualTo(0));
            Assert.That(w2.RefugeDirZMicro, Is.EqualTo(0));

            DungeonSyncSnapshot b = BuildBaselineSnapshot();
            var snapA = new DungeonSyncSnapshot(
                b.CodecVersion, b.GeneratorVersion, b.PlanetSeed, b.DungeonId, b.RoomId,
                b.ServerTick, b.Sequence, b.ServerTimeMs, b.Destructibles, b.Hazards, b.Switches, new[] { w1, w2 });
            var snapB = new DungeonSyncSnapshot(
                b.CodecVersion, b.GeneratorVersion, b.PlanetSeed, b.DungeonId, b.RoomId,
                b.ServerTick, b.Sequence, b.ServerTimeMs, b.Destructibles, b.Hazards, b.Switches, new[] { w2, w1 });

            Assert.That(snapA.StateHash, Is.EqualTo(snapB.StateHash));
            byte[] bytes = DungeonSyncDataRules.SerializeSnapshot(snapA);
            Assert.That(DungeonSyncDataRules.DeserializeSnapshot(bytes, DungeonSyncDataRules.CodecVersion, out DungeonSyncSnapshot decoded),
                Is.EqualTo(DungeonSyncApplyStatus.Applied));
            Assert.That(decoded.StateHash, Is.EqualTo(snapA.StateHash));
            Assert.That(decoded.Warnings.Count, Is.EqualTo(2));
            Assert.That(decoded.Warnings[0].HazardId, Is.EqualTo("arc_02"));
            Assert.That(decoded.Warnings[1].HazardId, Is.EqualTo("vent_01"));
            Assert.That(decoded.Warnings[1].DepthCueSign, Is.EqualTo(1));
            Assert.That(decoded.Warnings[1].HasRefuge, Is.True);

            // Upsert safe flip + clear w2 via diff round-trip.
            var w1Safe = new DungeonHazardWarningState(
                "vent_01", 2, 0, 1000000, 0, 2500, 1500, 6500, 8500, true, 1, true, 1000000, 0, 0, 30);
            Assert.That(w1Safe.SemanticEquals(w1), Is.False);
            var target = new DungeonSyncSnapshot(
                snapA.CodecVersion, snapA.GeneratorVersion, snapA.PlanetSeed, snapA.DungeonId, snapA.RoomId,
                30, 11, 5500, snapA.Destructibles, snapA.Hazards, snapA.Switches, new[] { w1Safe });
            var diff = new DungeonSyncDiff(
                snapA.CodecVersion, snapA.GeneratorVersion, snapA.PlanetSeed, snapA.DungeonId, snapA.RoomId,
                10, 11, 30, 5500, target.StateHash, null, null, null, new[] { w1Safe }, new[] { "arc_02" });
            byte[] diffBytes = DungeonSyncDataRules.SerializeDiff(diff);
            Assert.That(DungeonSyncDataRules.DeserializeDiff(diffBytes, DungeonSyncDataRules.CodecVersion, out DungeonSyncDiff decDiff),
                Is.EqualTo(DungeonSyncApplyStatus.Applied));
            Assert.That(DungeonSyncDataRules.ApplyDiff(snapA, decDiff, out DungeonSyncSnapshot applied),
                Is.EqualTo(DungeonSyncApplyStatus.Applied));
            Assert.That(applied.StateHash, Is.EqualTo(target.StateHash));
            Assert.That(applied.Warnings.Count, Is.EqualTo(1));
            Assert.That(applied.Warnings[0].IsSafe, Is.True);

            // Hash mismatch rolls back atomically.
            var badDiff = new DungeonSyncDiff(
                snapA.CodecVersion, snapA.GeneratorVersion, snapA.PlanetSeed, snapA.DungeonId, snapA.RoomId,
                10, 11, 30, 5500, "1111222233334444", null, null, null, null, new[] { "vent_01" });
            Assert.That(DungeonSyncDataRules.ApplyDiff(snapA, badDiff, out DungeonSyncSnapshot rolled),
                Is.EqualTo(DungeonSyncApplyStatus.HashMismatchRolledBack));
            Assert.That(rolled.Warnings.Count, Is.EqualTo(2));

            // Pre-battle checkpoint captured before warnings clears active warnings on restore.
            DungeonPreBattleCheckpoint cp = DungeonSyncDataRules.CapturePreBattleCheckpoint("pre_boss", b);
            DungeonSyncSnapshot restored = DungeonSyncDataRules.RestorePreBattleState(cp, 100, 9000, 20);
            Assert.That(restored.Warnings.Count, Is.EqualTo(0));
        }
    }
}
