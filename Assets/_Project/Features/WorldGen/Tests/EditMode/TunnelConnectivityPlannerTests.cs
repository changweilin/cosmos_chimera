using System.Collections.Generic;
using NUnit.Framework;
using Unity.Mathematics;

namespace Cosmimera.WorldGen.Tests
{
    public sealed class TunnelConnectivityPlannerTests
    {
        [Test]
        public void Same_seed_and_generator_version_yield_identical_network_and_hash()
        {
            float radius = 720f;
            TunnelConfig config = TunnelConfig.ForRadius(radius);

            TunnelNetworkPlan a = TunnelConnectivityPlanner.PlanForRadius(radius, 20261214UL, config);
            TunnelNetworkPlan b = TunnelConnectivityPlanner.PlanForRadius(radius, 20261214UL, config);

            Assert.That(a.GeneratorVersion, Is.EqualTo(TunnelConnectivityPlanner.GeneratorVersion));
            Assert.That(b.GeneratorVersion, Is.EqualTo(TunnelConnectivityPlanner.GeneratorVersion));
            Assert.That(a.DeterministicHash, Is.EqualTo(b.DeterministicHash));
            Assert.That(a.Tunnels.Count, Is.EqualTo(b.Tunnels.Count));
            Assert.That(a.Tunnels.Count, Is.GreaterThan(0));

            for (int i = 0; i < a.Tunnels.Count; i++)
            {
                Assert.That(a.Tunnels[i].EntryPortal.UnitDirection, Is.EqualTo(b.Tunnels[i].EntryPortal.UnitDirection));
                Assert.That(a.Tunnels[i].ExitPortal.UnitDirection, Is.EqualTo(b.Tunnels[i].ExitPortal.UnitDirection));
                Assert.That(a.Tunnels[i].Segments.Count, Is.EqualTo(b.Tunnels[i].Segments.Count));
                Assert.That(a.Tunnels[i].TotalLengthM, Is.EqualTo(b.Tunnels[i].TotalLengthM).Within(1e-4f));
            }
        }

        [Test]
        public void Different_planet_radii_derive_portal_positions_and_arc_lengths_from_radius_parameter()
        {
            float[] radii = { 320f, 640f, 960f, 1440f };
            var hashes = new HashSet<ulong>();

            foreach (float radius in radii)
            {
                TunnelConfig config = TunnelConfig.ForRadius(radius);
                TunnelNetworkPlan network = TunnelConnectivityPlanner.PlanForRadius(radius, 998877UL, config);

                Assert.That(network.PlanetRadius, Is.EqualTo(radius));
                Assert.That(network.AllConnected, Is.True);
                Assert.That(network.DeadEndCount, Is.EqualTo(0));
                Assert.That(network.Tunnels.Count, Is.GreaterThan(0));
                Assert.That(hashes.Add(network.DeterministicHash), Is.True, "Distinct radii should yield distinct hashes");

                foreach (TunnelPlan tunnel in network.Tunnels)
                {
                    Assert.That(math.length(tunnel.EntryPortal.SurfacePosition), Is.EqualTo(radius).Within(1e-2f));
                    Assert.That(math.length(tunnel.ExitPortal.SurfacePosition), Is.EqualTo(radius).Within(1e-2f));
                    Assert.That(tunnel.MinClearanceM, Is.GreaterThanOrEqualTo(config.MinClearanceM));
                    Assert.That(tunnel.TotalLengthM, Is.GreaterThanOrEqualTo(config.MinArcLengthM * 0.95f));
                    Assert.That(tunnel.TotalLengthM, Is.LessThanOrEqualTo(config.MaxArcLengthM * 1.05f));
                }
            }
        }

        [Test]
        public void Planned_tunnels_pass_connectivity_and_no_dead_end_validation_with_walkable_filter()
        {
            float radius = 840f;
            TunnelConfig config = TunnelConfig.ForRadius(radius);
            bool IsLand(float3 dir) => dir.z >= -0.6f;

            TunnelNetworkPlan network = TunnelConnectivityPlanner.PlanForRadius(radius, 424242UL, config, IsLand);

            Assert.That(network.AllConnected, Is.True);
            Assert.That(network.DeadEndCount, Is.EqualTo(0));
            Assert.That(network.Tunnels.Count, Is.GreaterThan(0));

            foreach (TunnelPlan tunnel in network.Tunnels)
            {
                Assert.That(IsLand(tunnel.EntryPortal.UnitDirection), Is.True);
                Assert.That(IsLand(tunnel.ExitPortal.UnitDirection), Is.True);
                Assert.That(
                    TunnelConnectivityPlanner.ValidateTunnel(tunnel, radius, config.MinClearanceM, config.MinArcLengthM * 0.95f, IsLand),
                    Is.EqualTo(TunnelFailureReason.None));
            }
        }

        [Test]
        public void Validator_detects_blocked_portal_low_clearance_blocked_segment_and_dead_end_spur()
        {
            float radius = 500f;
            float3 dirA = math.normalize(new float3(1f, 0f, 0f));
            float3 dirMid = math.normalize(new float3(0.99f, 0.14f, 0f));
            float3 dirB = math.normalize(new float3(0.96f, 0.28f, 0f));
            float3 dirSpur = math.normalize(new float3(0.98f, 0.14f, 0.14f));

            var entry = new TunnelPortal(dirA, new float3(0f, 1f, 0f), radius, 4.0f);
            var exit = new TunnelPortal(dirB, new float3(0f, -1f, 0f), radius, 4.0f);

            var blockedSeg = new[]
            {
                new TunnelSegment(0, 1, dirA, dirMid, 12f, 4.0f, 20f, true),
                new TunnelSegment(1, 2, dirMid, dirB, 12f, 4.0f, 20f, false),
            };
            var blockedPlan = new TunnelPlan(0, entry, exit, blockedSeg, 40f, 4.0f, false, false, TunnelFailureReason.BlockedInteriorSegment);
            Assert.That(
                TunnelConnectivityPlanner.ValidateTunnel(blockedPlan, radius, 3.2f),
                Is.EqualTo(TunnelFailureReason.BlockedInteriorSegment));

            var lowClearanceSeg = new[]
            {
                new TunnelSegment(0, 1, dirA, dirMid, 12f, 2.0f, 20f, true),
                new TunnelSegment(1, 2, dirMid, dirB, 12f, 4.0f, 20f, true),
            };
            var lowClearancePlan = new TunnelPlan(1, entry, exit, lowClearanceSeg, 40f, 2.0f, false, false, TunnelFailureReason.InsufficientClearance);
            Assert.That(
                TunnelConnectivityPlanner.ValidateTunnel(lowClearancePlan, radius, 3.2f),
                Is.EqualTo(TunnelFailureReason.InsufficientClearance));

            var validSeg = new[]
            {
                new TunnelSegment(0, 1, dirA, dirMid, 12f, 4.0f, 20f, true),
                new TunnelSegment(1, 2, dirMid, dirB, 12f, 4.0f, 20f, true),
            };
            var sealedPortalPlan = new TunnelPlan(2, entry, exit, validSeg, 40f, 4.0f, true, false, TunnelFailureReason.None);
            Assert.That(
                TunnelConnectivityPlanner.ValidateTunnel(sealedPortalPlan, radius, 3.2f, 0f, d => d.y < 0.2f),
                Is.EqualTo(TunnelFailureReason.PortalOnBlockedTerrain));

            // Add a dangling dead-end spur off node 1 -> node 4 (exitNode = Segments.Count = 3).
            var deadEndSeg = new[]
            {
                new TunnelSegment(0, 1, dirA, dirMid, 12f, 4.0f, 20f, true),
                new TunnelSegment(1, 3, dirMid, dirB, 12f, 4.0f, 20f, true),
                new TunnelSegment(1, 4, dirMid, dirSpur, 12f, 4.0f, 15f, true),
            };
            var deadEndPlan = new TunnelPlan(3, entry, exit, deadEndSeg, 55f, 4.0f, true, true, TunnelFailureReason.DeadEndDetected);
            Assert.That(
                TunnelConnectivityPlanner.ValidateTunnel(deadEndPlan, radius, 3.2f),
                Is.EqualTo(TunnelFailureReason.DeadEndDetected));
        }

        [Test]
        public void Tangent_basis_is_orthonormal_at_poles_and_equator_without_global_up_singularity()
        {
            float3[] normals =
            {
                new float3(0f, 1f, 0f),
                new float3(0f, -1f, 0f),
                new float3(1f, 0f, 0f),
                new float3(-1f, 0f, 0f),
                new float3(0f, 0f, 1f),
                math.normalize(new float3(1f, 1f, 1f)),
            };

            foreach (float3 n in normals)
            {
                TunnelConnectivityPlanner.BuildTangentBasis(n, out float3 tA, out float3 tB);
                Assert.That(math.length(tA), Is.EqualTo(1f).Within(1e-4f));
                Assert.That(math.length(tB), Is.EqualTo(1f).Within(1e-4f));
                Assert.That(math.abs(math.dot(n, tA)), Is.LessThan(1e-4f));
                Assert.That(math.abs(math.dot(n, tB)), Is.LessThan(1e-4f));
                Assert.That(math.abs(math.dot(tA, tB)), Is.LessThan(1e-4f));
            }
        }
    }
}
