using Cosmimera.Net.Api;
using Cosmimera.Net.Runtime.Model;
using NUnit.Framework;

namespace Cosmimera.Net.Tests
{
    [TestFixture]
    public sealed class AuthoritativeDungeonSyncWiringTests
    {
        private static AuthoritativeWorldPlanHost CreateHost()
        {
            var plan = new AuthoritativeDiscreteRunPlan(
                seed: 12345UL,
                generatorVersion: 12,
                planetTypeId: "lava_planet",
                chainId: "chain_lava_01",
                landingRegion: 0,
                bossRegion: 1,
                mainRoute: new[] { 0, 1 },
                regions: new[]
                {
                    new AuthoritativeRegionEntry(0, "volcano_foothills", "", 0, 0),
                    new AuthoritativeRegionEntry(1, "volcano", "", 1, 1),
                },
                spawns: new[]
                {
                    new AuthoritativeSpawnEntry(0, 0, 0, 0, "starter_ember"),
                });
            var settlement = new AuthoritativeSettlementLayout(
                settlementGeneratorVersion: 12,
                regionIndex: 0,
                safeZoneRadiusMm: 45000,
                allowPvpInSafeZone: false,
                pieces: new[]
                {
                    new AuthoritativeSettlementPiece("town_hall_01", 1, 0, 0, 0, 0, 10000, 10000),
                });
            return new AuthoritativeWorldPlanHost(plan, settlement);
        }

        private static DungeonSyncSnapshot CreateSnapshot(long seq = 1, long tick = 10, long timeMs = 1000, bool pillarDestroyed = false)
        {
            return new DungeonSyncSnapshot(
                codecVersion: DungeonSyncDataRules.CodecVersion,
                generatorVersion: 2,
                planetSeed: 12345UL,
                dungeonId: "volcano",
                roomId: "room_1",
                serverTick: tick,
                sequence: seq,
                serverTimeMs: timeMs,
                destructibles: new[]
                {
                    new DungeonDestructibleState("pillar_a", pillarDestroyed, false, true, pillarDestroyed ? tick : -1L),
                },
                hazards: new[]
                {
                    new DungeonHazardTimerState("vent_1", DungeonHazardPhase.Idle, 4000, 1500, 1500, 1000, remainingPhaseMs: 1000, deferCount: 0, lastUpdatedTick: tick),
                },
                switches: new[]
                {
                    new DungeonSwitchState("gate_switch", false, false, -1L),
                });
        }

        [Test]
        public void Host_and_Client_sync_dungeon_snapshot_diff_checkpoint_and_late_join()
        {
            AuthoritativeWorldPlanHost host = CreateHost();
            var client = new AuthoritativeWorldPlanClient(host.AuthoritativePlan, host.AuthoritativeSettlement);

            DungeonSyncSnapshot baseline = CreateSnapshot();
            host.RegisterDungeonSnapshot(baseline);
            Assert.IsTrue(host.TryGetDungeonSnapshot("volcano", "room_1", out DungeonSyncSnapshot fetched));
            Assert.AreEqual(baseline.StateHash, fetched.StateHash);

            DungeonPreBattleCheckpoint checkpoint = host.CaptureDungeonCheckpoint("pre_boss", "volcano", "room_1");

            // Advance destructible via incremental diff.
            var updatedPillar = new DungeonDestructibleState("pillar_a", true, false, true, 20);
            var expectedNext = new DungeonSyncSnapshot(
                baseline.CodecVersion,
                baseline.GeneratorVersion,
                baseline.PlanetSeed,
                baseline.DungeonId,
                baseline.RoomId,
                serverTick: 20,
                sequence: 2,
                serverTimeMs: 2000,
                new[] { updatedPillar },
                baseline.Hazards,
                baseline.Switches);
            var diff = new DungeonSyncDiff(
                codecVersion: DungeonSyncDataRules.CodecVersion,
                generatorVersion: 2,
                planetSeed: 12345UL,
                dungeonId: "volcano",
                roomId: "room_1",
                baseSequence: 1,
                targetSequence: 2,
                serverTick: 20,
                serverTimeMs: 2000,
                expectedTargetHash: expectedNext.StateHash,
                new[] { updatedPillar },
                null,
                null);

            Assert.AreEqual(DungeonSyncApplyStatus.Applied, host.ApplyDungeonDiff(diff, out DungeonSyncSnapshot hostUpdated));
            Assert.AreEqual(DungeonSyncApplyStatus.Applied, client.ApplyDungeonDiff(baseline, diff, out DungeonSyncSnapshot clientUpdated));
            Assert.AreEqual(hostUpdated.StateHash, clientUpdated.StateHash);

            // Late-join binary resync.
            byte[] payload = DungeonSyncDataRules.SerializeSnapshot(hostUpdated);
            Assert.AreEqual(DungeonSyncApplyStatus.Applied, client.DeserializeDungeonResync(payload, out DungeonSyncSnapshot resynced));
            Assert.AreEqual(hostUpdated.StateHash, resynced.StateHash);

            // Pre-battle reload restores intact pillar and clears duplicate-hit ledger.
            var ledger = new DungeonDuplicateHitLedger(maxEntries: 64, dedupWindowTicks: 5);
            var hitKey = new DungeonHitEventKey("vent_1", "player_1", cycleIndex: 1, tick: 25);
            Assert.IsTrue(ledger.TryAccept(hitKey));
            Assert.IsFalse(ledger.TryAccept(hitKey));
            DungeonSyncSnapshot restored = host.RestoreDungeonCheckpoint(checkpoint, 30, 3000, 3, ledger);
            Assert.IsFalse(restored.Destructibles[0].IsDestroyed);
            Assert.IsTrue(ledger.TryAccept(hitKey), "hit ledger must be cleared on pre-battle reload");
        }
    }
}
