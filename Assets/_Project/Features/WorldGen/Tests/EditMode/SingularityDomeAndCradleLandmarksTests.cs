using System;
using Cosmimera.Core.Contracts;
using Cosmimera.Planet;
using NUnit.Framework;
using Unity.Mathematics;

namespace Cosmimera.WorldGen.Tests
{
    public sealed class SingularityDomeAndCradleLandmarksTests
    {
        [Test]
        public void SingularityDome_layout_builds_valid_geometry_and_walls_on_640_and_2560()
        {
            SingularityDomeSpec spec = SingularityDomePlanner.BuildLayout();
            Assert.That(spec.Layout.TerrainId, Is.EqualTo("space"));
            Assert.That(spec.Layout.Width, Is.EqualTo(1));
            Assert.That(spec.Layout.Height, Is.EqualTo(4));
            Assert.That(spec.Layout.Rooms.Count, Is.EqualTo(4));
            Assert.That(spec.EntryRoomIndex, Is.EqualTo(0));
            Assert.That(spec.Phase1RoomIndex, Is.EqualTo(1));
            Assert.That(spec.Phase2RoomIndex, Is.EqualTo(2));
            Assert.That(spec.Phase3RoomIndex, Is.EqualTo(3));
            Assert.That(spec.RoomIndexForStage(SingularityDomeStage.OuterCurtain), Is.EqualTo(1));
            Assert.That(spec.RoomIndexForStage(SingularityDomeStage.InnerVault), Is.EqualTo(2));
            Assert.That(spec.RoomIndexForStage(SingularityDomeStage.ChessboardFinale), Is.EqualTo(3));
            Assert.Throws<ContractException>(() => spec.RoomIndexForStage((SingularityDomeStage)99));

            float3 southAnchor = new float3(0f, -1f, 0f);
            foreach (float radius in new[] { 640f, 2560f })
            {
                var config = new PlanetConfig(radius, float3.zero);
                RoomDungeonGeometry geom = RoomDungeonGeometry.Build(spec.Layout, radius, southAnchor);
                PlanetWalls walls = geom.BuildWalls(config);
                Assert.That(walls, Is.Not.Null);
                Assert.That(geom.RoomCenter(0), Is.Not.EqualTo(geom.RoomCenter(3)));
                Assert.That(math.abs(math.length(geom.RoomCenter(0)) - 1f), Is.LessThan(1e-4f));
                Assert.That(math.abs(math.length(geom.RoomCenter(3)) - 1f), Is.LessThan(1e-4f));
            }
        }

        [Test]
        public void SingularityDome_silhouette_and_portal_math_and_unlock_rules()
        {
            float3 south = math.normalize(new float3(0.05f, -0.99f, -0.04f));
            float3 silDir = SingularityDomePlanner.ComputeSilhouetteDirection(south);
            Assert.That(math.length(silDir - south), Is.LessThan(1e-5f));

            float alt640 = SingularityDomePlanner.ComputeSilhouetteAltitudeM(640f);
            Assert.That(640f + alt640, Is.EqualTo(640f * 1.25f).Within(1e-3f));

            float alt2560 = SingularityDomePlanner.ComputeSilhouetteAltitudeM(2560f);
            Assert.That(2560f + alt2560, Is.EqualTo(2560f * 1.25f).Within(1e-3f));

            float3 portalDefault = SingularityDomePlanner.ComputeShadowPassagePortalDirection(south, 640f);
            float distDefault = math.acos(math.clamp(math.dot(south, portalDefault), -1f, 1f)) * 640f;
            Assert.That(distDefault, Is.EqualTo(SingularityDomePlanner.PortalOffsetFromSettlementM).Within(0.1f));

            // Clear-ground search skips candidates on the inner ring when blocked.
            float3 portalFallback = SingularityDomePlanner.ComputeShadowPassagePortalDirection(
                south,
                640f,
                d => math.acos(math.clamp(math.dot(south, d), -1f, 1f)) * 640f >= 35f);
            float distFallback = math.acos(math.clamp(math.dot(south, portalFallback), -1f, 1f)) * 640f;
            Assert.That(distFallback, Is.GreaterThanOrEqualTo(35f));

            float3 exitFacing = PlanetFrame.FromUp(portalDefault).North;
            float3 exitDir = SingularityDomePlanner.ComputeSurfaceExitDirection(portalDefault, exitFacing, 640f);
            float exitDist = math.acos(math.clamp(math.dot(portalDefault, exitDir), -1f, 1f)) * 640f;
            Assert.That(exitDist, Is.EqualTo(SingularityDomePlanner.SurfaceExitOffsetM).Within(0.05f));

            // Unlock rules
            Assert.That(SingularityDomePlanner.CanEnterSingularityDome(0, false, false), Is.False);
            Assert.That(SingularityDomePlanner.CanEnterSingularityDome(9, false, false), Is.False);
            Assert.That(SingularityDomePlanner.CanEnterSingularityDome(10, false, false), Is.True);
            Assert.That(SingularityDomePlanner.CanEnterSingularityDome(0, true, false), Is.True);
            Assert.That(SingularityDomePlanner.CanEnterSingularityDome(0, false, true), Is.True);

            // Stage progression
            Assert.That(SingularityDomePlanner.IsStageUnlocked(SingularityDomeStage.OuterCurtain, false, false), Is.True);
            Assert.That(SingularityDomePlanner.IsStageUnlocked(SingularityDomeStage.InnerVault, false, false), Is.False);
            Assert.That(SingularityDomePlanner.IsStageUnlocked(SingularityDomeStage.InnerVault, true, false), Is.True);
            Assert.That(SingularityDomePlanner.IsStageUnlocked(SingularityDomeStage.ChessboardFinale, true, false), Is.False);
            Assert.That(SingularityDomePlanner.IsStageUnlocked(SingularityDomeStage.ChessboardFinale, false, true), Is.False);
            Assert.That(SingularityDomePlanner.IsStageUnlocked(SingularityDomeStage.ChessboardFinale, true, true), Is.True);
        }

        [Test]
        public void SingularityDome_invalid_preconditions_throw_contract_exception()
        {
            float3 up = new float3(0f, -1f, 0f);
            float3 north = new float3(0f, 0f, 1f);
            Assert.Throws<ContractException>(() => SingularityDomePlanner.ComputeSilhouetteDirection(float3.zero));
            Assert.Throws<ContractException>(() => SingularityDomePlanner.ComputeSilhouetteDirection(new float3(float.NaN, 0f, 0f)));
            Assert.Throws<ContractException>(() => SingularityDomePlanner.ComputeSilhouetteAltitudeM(0f));
            Assert.Throws<ContractException>(() => SingularityDomePlanner.ComputeSilhouetteAltitudeM(-10f));
            Assert.Throws<ContractException>(() => SingularityDomePlanner.ComputeShadowPassagePortalDirection(float3.zero, 640f));
            Assert.Throws<ContractException>(() => SingularityDomePlanner.ComputeShadowPassagePortalDirection(up, 0f));
            Assert.Throws<ContractException>(() => SingularityDomePlanner.ComputeSurfaceExitDirection(float3.zero, north, 640f));
            Assert.Throws<ContractException>(() => SingularityDomePlanner.ComputeSurfaceExitDirection(up, float3.zero, 640f));
            Assert.Throws<ContractException>(() => SingularityDomePlanner.ComputeSurfaceExitDirection(up, north, 0f));
            Assert.Throws<ContractException>(() => SingularityDomePlanner.ComputeSurfaceExitDirection(up, north, 640f, -1f));
            Assert.Throws<ContractException>(() => SingularityDomePlanner.CanEnterSingularityDome(-1, false, false));
            Assert.Throws<ContractException>(() => SingularityDomePlanner.IsStageUnlocked((SingularityDomeStage)42, true, true));
        }

        [Test]
        public void CradleLandmarks_places_hill_inside_lock_gate_outside_lock_and_three_pedestals()
        {
            float3 village = math.normalize(new float3(0.4f, 0.7f, 0.59f));
            const float radius = 320f;

            CradleLandmarksPlan a = CradleLandmarksPlanner.Plan(village, radius);
            CradleLandmarksPlan b = CradleLandmarksPlanner.Plan(village, radius);

            Assert.That(a.ForgePlaza.Direction, Is.EqualTo(b.ForgePlaza.Direction));
            Assert.That(a.ObservationHill.Direction, Is.EqualTo(b.ObservationHill.Direction));
            Assert.That(a.AncientStarGate.Direction, Is.EqualTo(b.AncientStarGate.Direction));

            Assert.That(a.ForgePlaza.Kind, Is.EqualTo(CradleLandmarkKind.ForgePlaza));
            Assert.That(a.ObservationHill.Kind, Is.EqualTo(CradleLandmarkKind.ObservationHill));
            Assert.That(a.AncientStarGate.Kind, Is.EqualTo(CradleLandmarkKind.AncientStarGate));

            float plazaDist = math.acos(math.clamp(math.dot(a.VillageCenter, a.ForgePlaza.Direction), -1f, 1f)) * radius;
            float hillDist = math.acos(math.clamp(math.dot(a.VillageCenter, a.ObservationHill.Direction), -1f, 1f)) * radius;
            float gateDist = math.acos(math.clamp(math.dot(a.VillageCenter, a.AncientStarGate.Direction), -1f, 1f)) * radius;

            Assert.That(plazaDist, Is.LessThan(0.01f));
            Assert.That(hillDist, Is.LessThan(CradleLandmarksPlanner.VillageBoundaryLockRadiusM));
            Assert.That(gateDist, Is.GreaterThan(CradleLandmarksPlanner.VillageBoundaryLockRadiusM));

            Assert.That(a.StarterPedestalDirections.Count, Is.EqualTo(3));
            for (int i = 0; i < 3; i++)
            {
                float pedDist = math.acos(math.clamp(math.dot(a.VillageCenter, a.StarterPedestalDirections[i]), -1f, 1f)) * radius;
                Assert.That(pedDist, Is.EqualTo(CradleLandmarksPlanner.StarterPedestalRingRadiusM).Within(0.05f));
            }

            // Facings are unit tangents orthogonal to site normals.
            foreach (CradleLandmarkSite site in new[] { a.ObservationHill, a.ForgePlaza, a.AncientStarGate })
            {
                Assert.That(math.length(site.Direction), Is.EqualTo(1f).Within(1e-4f));
                Assert.That(math.length(site.Facing), Is.EqualTo(1f).Within(1e-4f));
                Assert.That(math.abs(math.dot(site.Direction, site.Facing)), Is.LessThan(1e-4f));
            }
        }

        [Test]
        public void CradleLandmarks_clear_search_respects_boundary_constraints_and_rejects_bad_preconditions()
        {
            float3 village = new float3(0f, 1f, 0f);
            PlanetFrame frame = PlanetFrame.FromUp(village);
            const float radius = 320f;

            // Block straight north and straight south so probes must fan out sideways.
            CradleLandmarksPlan plan = CradleLandmarksPlanner.Plan(
                village,
                radius,
                d =>
                {
                    float east = math.abs(math.dot(d, frame.East)) * radius;
                    return east > 4f;
                });

            float hillDist = math.acos(math.clamp(math.dot(village, plan.ObservationHill.Direction), -1f, 1f)) * radius;
            float gateDist = math.acos(math.clamp(math.dot(village, plan.AncientStarGate.Direction), -1f, 1f)) * radius;
            Assert.That(hillDist, Is.LessThan(CradleLandmarksPlanner.VillageBoundaryLockRadiusM));
            Assert.That(gateDist, Is.GreaterThan(CradleLandmarksPlanner.VillageBoundaryLockRadiusM));
            Assert.That(math.abs(math.dot(plan.ObservationHill.Direction, frame.East)) * radius, Is.GreaterThan(4f));
            Assert.That(math.abs(math.dot(plan.AncientStarGate.Direction, frame.East)) * radius, Is.GreaterThan(4f));

            Assert.Throws<ContractException>(() => CradleLandmarksPlanner.Plan(float3.zero, 320f));
            Assert.Throws<ContractException>(() => CradleLandmarksPlanner.Plan(village, 50f));
            Assert.Throws<ContractException>(() => CradleLandmarksPlanner.Plan(village, float.NaN));
        }
    }
}
