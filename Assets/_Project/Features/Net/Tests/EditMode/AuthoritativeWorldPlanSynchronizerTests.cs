using Cosmimera.Net.Api;
using Cosmimera.Net.Runtime.Model;
using NUnit.Framework;

namespace Cosmimera.Net.Tests
{
    /// <summary>EditMode NUnit tests for P6-NET authoritative planDiscrete and SettlementPlanner.Hash synchronization.</summary>
    /// <remarks>Pre: none. Post: verifies selective override (never reject on drift), epoch guard, and wire codec. Side effects: none.</remarks>
    [TestFixture]
    public sealed class AuthoritativeWorldPlanSynchronizerTests
    {
        private static AuthoritativeDiscreteRunPlan BuildPlan(ulong seed, string bossCreature)
        {
            return new AuthoritativeDiscreteRunPlan(
                seed: seed,
                generatorVersion: 12,
                planetTypeId: "verdant_planet",
                chainId: "chain_verdant_01",
                landingRegion: 0,
                bossRegion: 2,
                mainRoute: new[] { 0, 1, 2 },
                regions: new[]
                {
                    new AuthoritativeRegionEntry(0, "meadow", "", 0, 0),
                    new AuthoritativeRegionEntry(1, "forest", "affix_wood_surge", 1, 1),
                    new AuthoritativeRegionEntry(2, "grove_boss", "", 2, 2),
                },
                spawns: new[]
                {
                    new AuthoritativeSpawnEntry(0, 0, 0, 0, "starter_sun_juvenile"),
                    new AuthoritativeSpawnEntry(1, 2, 0, 2, bossCreature),
                });
        }

        private static AuthoritativeSettlementLayout BuildSettlement(int gatePosXMm, bool allowPvp)
        {
            return new AuthoritativeSettlementLayout(
                settlementGeneratorVersion: 12,
                regionIndex: 0,
                safeZoneRadiusMm: 45000,
                allowPvpInSafeZone: allowPvp,
                pieces: new[]
                {
                    new AuthoritativeSettlementPiece("town_hall_01", 1, 0, 0, 0, 0, 12000, 10000),
                    new AuthoritativeSettlementPiece("north_gate_01", 2, gatePosXMm, 0, 42000, 180000, 6000, 2000),
                });
        }

        /// <summary>Verifies matching hashes produce MatchedLocal with zero override payload.</summary>
        /// <remarks>Pre: none. Post: Disposition == MatchedLocal and both overrides are null. Side effects: none.</remarks>
        [Test]
        public void EvaluateClientHashes_WhenBothMatch_ReturnsMatchedLocalWithoutOverrides()
        {
            AuthoritativeDiscreteRunPlan plan = BuildPlan(987654321UL, "boss_wood_colossus");
            AuthoritativeSettlementLayout settlement = BuildSettlement(1000, true);
            var host = new AuthoritativeWorldPlanHost(plan, settlement);
            var client = new AuthoritativeWorldPlanClient(plan, settlement);

            ClientWorldHashReport report = client.BuildHashReport(peerId: 2, targetEpoch: host.CurrentEpoch);
            AuthoritativeWorldSyncPacket packet = host.EvaluateClientHashes(report);

            Assert.AreEqual(WorldSyncDisposition.MatchedLocal, packet.Disposition);
            Assert.IsNull(packet.PlanOverride);
            Assert.IsNull(packet.SettlementOverride);
            Assert.AreEqual(WorldSyncDisposition.MatchedLocal, client.ApplySyncPacket(packet));
            Assert.AreEqual(1UL, client.AppliedEpoch);
        }

        /// <summary>Verifies planDiscrete drift triggers OverridePlanOnly (never rejects client per netcode.md).</summary>
        /// <remarks>Pre: none. Post: client adopts host plan while keeping matching settlement. Side effects: none.</remarks>
        [Test]
        public void EvaluateClientHashes_WhenPlanDrifts_SendsOverridePlanOnlyAndClientAdopts()
        {
            AuthoritativeDiscreteRunPlan hostPlan = BuildPlan(987654321UL, "boss_wood_colossus");
            AuthoritativeDiscreteRunPlan driftedClientPlan = BuildPlan(987654321UL, "boss_wood_variant_drifted");
            AuthoritativeSettlementLayout settlement = BuildSettlement(1000, true);

            var host = new AuthoritativeWorldPlanHost(hostPlan, settlement);
            var client = new AuthoritativeWorldPlanClient(driftedClientPlan, settlement);

            AuthoritativeWorldSyncPacket packet = host.EvaluateClientHashes(client.BuildHashReport(2, host.CurrentEpoch));

            Assert.AreEqual(WorldSyncDisposition.OverridePlanOnly, packet.Disposition);
            Assert.IsNotNull(packet.PlanOverride);
            Assert.IsNull(packet.SettlementOverride);
            Assert.AreEqual(WorldSyncDisposition.OverridePlanOnly, client.ApplySyncPacket(packet));
            Assert.AreEqual(hostPlan.PlanDiscreteHash, client.ActivePlan.PlanDiscreteHash);
        }

        /// <summary>Verifies SettlementPlanner.Hash drift triggers OverrideSettlementOnly and preserves safe-zone PvP flag.</summary>
        /// <remarks>Pre: none. Post: client adopts host settlement layout and AllowPvpInSafeZone == true. Side effects: none.</remarks>
        [Test]
        public void EvaluateClientHashes_WhenSettlementDrifts_SendsOverrideSettlementOnly()
        {
            AuthoritativeDiscreteRunPlan plan = BuildPlan(987654321UL, "boss_wood_colossus");
            AuthoritativeSettlementLayout hostSettlement = BuildSettlement(1000, true);
            AuthoritativeSettlementLayout driftedSettlement = BuildSettlement(1005, true);

            var host = new AuthoritativeWorldPlanHost(plan, hostSettlement);
            var client = new AuthoritativeWorldPlanClient(plan, driftedSettlement);

            AuthoritativeWorldSyncPacket packet = host.EvaluateClientHashes(client.BuildHashReport(3, host.CurrentEpoch));

            Assert.AreEqual(WorldSyncDisposition.OverrideSettlementOnly, packet.Disposition);
            Assert.IsNull(packet.PlanOverride);
            Assert.IsNotNull(packet.SettlementOverride);
            Assert.AreEqual(WorldSyncDisposition.OverrideSettlementOnly, client.ApplySyncPacket(packet));
            Assert.AreEqual(hostSettlement.SettlementLayoutHash, client.ActiveSettlement.SettlementLayoutHash);
            Assert.IsTrue(client.ActiveSettlement.AllowPvpInSafeZone);
        }

        /// <summary>Verifies dual drift triggers OverrideBoth and wire codec round-trips with checksum verification.</summary>
        /// <remarks>Pre: none. Post: round-tripped packet matches hashes; tampered byte fails TryDecode. Side effects: none.</remarks>
        [Test]
        public void WireCodec_RoundTripsOverrideBothAndRejectsTamperedChecksum()
        {
            AuthoritativeDiscreteRunPlan hostPlan = BuildPlan(11111UL, "boss_fire_titan");
            AuthoritativeSettlementLayout hostSettlement = BuildSettlement(2000, true);
            var host = new AuthoritativeWorldPlanHost(hostPlan, hostSettlement);
            var client = new AuthoritativeWorldPlanClient(BuildPlan(11111UL, "boss_other"), BuildSettlement(2050, false));

            AuthoritativeWorldSyncPacket packet = host.EvaluateClientHashes(client.BuildHashReport(4, host.CurrentEpoch));
            Assert.AreEqual(WorldSyncDisposition.OverrideBoth, packet.Disposition);

            byte[] wire = AuthoritativeWorldSyncCodec.Encode(packet);
            Assert.IsTrue(AuthoritativeWorldSyncCodec.TryDecode(wire, out AuthoritativeWorldSyncPacket decoded));
            Assert.AreEqual(WorldSyncDisposition.OverrideBoth, decoded.Disposition);
            Assert.AreEqual(hostPlan.PlanDiscreteHash, decoded.AuthoritativePlanHash);
            Assert.AreEqual(hostSettlement.SettlementLayoutHash, decoded.AuthoritativeSettlementHash);
            Assert.AreEqual(WorldSyncDisposition.OverrideBoth, client.ApplySyncPacket(decoded));

            // Flip 1 bit in payload and verify fail-closed rejection.
            wire[wire.Length / 2] ^= 0x01;
            Assert.IsFalse(AuthoritativeWorldSyncCodec.TryDecode(wire, out _));
        }

        /// <summary>Verifies stale epoch packets are rejected after host rotates epoch.</summary>
        /// <remarks>Pre: none. Post: client at epoch 2 rejects epoch 1 packet with RejectedEpochStale. Side effects: none.</remarks>
        [Test]
        public void Client_RejectsStaleEpochAfterHostRotation()
        {
            AuthoritativeDiscreteRunPlan plan1 = BuildPlan(100UL, "boss_a");
            AuthoritativeSettlementLayout settle1 = BuildSettlement(500, true);
            var host = new AuthoritativeWorldPlanHost(plan1, settle1);
            var client = new AuthoritativeWorldPlanClient(plan1, settle1);

            AuthoritativeWorldSyncPacket epoch1Packet = host.EvaluateClientHashes(client.BuildHashReport(2, 1UL));
            Assert.AreEqual(WorldSyncDisposition.MatchedLocal, client.ApplySyncPacket(epoch1Packet));

            AuthoritativeDiscreteRunPlan plan2 = BuildPlan(200UL, "boss_b");
            AuthoritativeSettlementLayout settle2 = BuildSettlement(600, true);
            ulong epoch2 = host.RotateEpoch(plan2, settle2);
            Assert.AreEqual(2UL, epoch2);

            AuthoritativeWorldSyncPacket epoch2Packet = host.EvaluateClientHashes(client.BuildHashReport(2, 1UL));
            Assert.AreEqual(WorldSyncDisposition.OverrideBoth, epoch2Packet.Disposition);
            Assert.AreEqual(WorldSyncDisposition.OverrideBoth, client.ApplySyncPacket(epoch2Packet));
            Assert.AreEqual(2UL, client.AppliedEpoch);

            Assert.AreEqual(WorldSyncDisposition.RejectedEpochStale, client.ApplySyncPacket(epoch1Packet));
        }
    }
}
