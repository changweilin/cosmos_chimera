using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Planet;
using NUnit.Framework;
using Unity.Mathematics;

namespace Cosmimera.WorldGen.Tests
{
    public sealed class StoryStrongholdsPlannerTests
    {
        private static float3[] SampleNineSettlementCenters()
        {
            return new[]
            {
                math.normalize(new float3(0.45f, 0.50f, 0.74f)),
                math.normalize(new float3(-0.35f, 0.78f, 0.52f)),
                math.normalize(new float3(0.55f, 0.62f, -0.56f)),
                math.normalize(new float3(-0.72f, 0.44f, -0.53f)),
                math.normalize(new float3(0.92f, 0.12f, 0.37f)),
                math.normalize(new float3(-0.84f, -0.42f, 0.34f)),
                math.normalize(new float3(0.15f, -0.08f, -0.98f)),
                math.normalize(new float3(0.02f, 0.99f, 0.10f)),
                math.normalize(new float3(-0.04f, -0.99f, -0.08f)),
            };
        }

        private static float ArcDistM(float3 a, float3 b, float radius) =>
            math.acos(math.clamp(math.dot(a, b), -1f, 1f)) * radius;

        [Test]
        public void All_four_stronghold_layouts_build_valid_room_geometry_and_walls()
        {
            Assert.Throws<ContractException>(() => StoryStrongholdsPlanner.BuildStrongholdLayout((BlackHoleStrongholdKind)99));

            foreach (BlackHoleStrongholdKind kind in Enum.GetValues(typeof(BlackHoleStrongholdKind)))
            {
                BlackHoleStrongholdSpec spec = StoryStrongholdsPlanner.BuildStrongholdLayout(kind);
                Assert.That(spec.Kind, Is.EqualTo(kind));
                Assert.That(spec.Layout.Width, Is.EqualTo(1));
                Assert.That(spec.Layout.Height, Is.EqualTo(3));
                Assert.That(spec.Layout.Rooms.Count, Is.EqualTo(3));
                Assert.That(spec.EntryRoomIndex, Is.EqualTo(0));
                Assert.That(spec.GuardRoomIndex, Is.EqualTo(1));
                Assert.That(spec.BossRoomIndex, Is.EqualTo(2));
                Assert.That(spec.TerrainId, Is.Not.Empty);

                foreach (float radius in new[] { 640f, 2560f })
                {
                    var config = new PlanetConfig(radius, float3.zero);
                    RoomDungeonGeometry geom = RoomDungeonGeometry.Build(spec.Layout, radius, new float3(0f, 0f, 1f));
                    PlanetWalls walls = geom.BuildWalls(config);
                    Assert.That(walls, Is.Not.Null);
                    Assert.That(math.abs(math.length(geom.RoomCenter(0)) - 1f), Is.LessThan(1e-4f));
                    Assert.That(math.abs(math.length(geom.RoomCenter(2)) - 1f), Is.LessThan(1e-4f));
                    Assert.That(geom.RoomCenter(0), Is.Not.EqualTo(geom.RoomCenter(2)));
                }
            }
        }

        [Test]
        public void PlanMotherPlanet_places_strongholds_bronze_plaza_and_unique_settlement_props()
        {
            float3[] centers = SampleNineSettlementCenters();
            const float radius = 640f;

            MotherPlanetStoryPlan plan = StoryStrongholdsPlanner.PlanMotherPlanet(centers, radius);
            Assert.That(plan.Strongholds.Count, Is.EqualTo(4));
            Assert.That(plan.BlockadeProps.Count, Is.EqualTo(9));
            Assert.That(plan.CivilHiddenPoints.Count, Is.EqualTo(9));

            // Dual stronghold separation around #3 (settlement index 2)
            StoryStrongholdPortalSite press = plan.GetStronghold(BlackHoleStrongholdKind.ThousandTonPressYard);
            StoryStrongholdPortalSite vault = plan.GetStronghold(BlackHoleStrongholdKind.InkTideArchiveVault);
            Assert.That(press.AnchorSettlementIndex, Is.EqualTo(2));
            Assert.That(vault.AnchorSettlementIndex, Is.EqualTo(2));
            Assert.That(ArcDistM(press.PortalDirection, vault.PortalDirection, radius),
                Is.GreaterThanOrEqualTo(StoryStrongholdsPlanner.DualStrongholdMinSeparationM));

            foreach (StoryStrongholdPortalSite s in plan.Strongholds)
            {
                Assert.That(math.abs(math.length(s.PortalDirection) - 1f), Is.LessThan(1e-4f));
                Assert.That(math.abs(math.length(s.PortalFacing) - 1f), Is.LessThan(1e-4f));
                Assert.That(math.abs(math.dot(s.PortalDirection, s.PortalFacing)), Is.LessThan(1e-4f));
                Assert.That(s.FootprintRadiusM, Is.GreaterThan(0f));
            }

            // #3 Bronze Star-Charter Plaza + 3 Oath beacons
            BronzeCharterPlazaSite plaza = plan.BronzeCharterPlaza;
            Assert.That(plaza.SettlementIndex, Is.EqualTo(2));
            Assert.That(plaza.PlazaRadiusM, Is.EqualTo(StoryStrongholdsPlanner.CharterPlazaRadiusM));
            Assert.That(plaza.AstrolabeRadiusM, Is.EqualTo(StoryStrongholdsPlanner.CharterAstrolabeRadiusM));
            Assert.That(plaza.ThreeOathBeaconDirections.Count, Is.EqualTo(3));
            for (int i = 0; i < 3; i++)
            {
                float d = ArcDistM(plaza.CenterDirection, plaza.ThreeOathBeaconDirections[i], radius);
                Assert.That(d, Is.EqualTo(StoryStrongholdsPlanner.OathBeaconRingRadiusM).Within(0.05f));
            }

            // 9 unique blockade IDs + 9 unique civil hidden point IDs + per-settlement separation
            var ids = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < 9; i++)
            {
                SettlementStoryPropSite b = plan.BlockadeProps[i];
                SettlementStoryPropSite h = plan.CivilHiddenPoints[i];
                Assert.That(b.SettlementIndex, Is.EqualTo(i));
                Assert.That(h.SettlementIndex, Is.EqualTo(i));
                Assert.That(b.Kind, Is.EqualTo(SettlementStoryPropKind.BlockadeProp));
                Assert.That(h.Kind, Is.EqualTo(SettlementStoryPropKind.CivilHiddenPoint));
                Assert.That(ids.Add(b.PropId), Is.True, "Duplicate prop id: " + b.PropId);
                Assert.That(ids.Add(h.PropId), Is.True, "Duplicate prop id: " + h.PropId);
                Assert.That(ArcDistM(b.Direction, h.Direction, radius),
                    Is.GreaterThanOrEqualTo(StoryStrongholdsPlanner.PropPairMinSeparationM));
            }

            // Constrained isClear callback still guarantees dual-stronghold and prop-pair separation invariants.
            MotherPlanetStoryPlan constrained = StoryStrongholdsPlanner.PlanMotherPlanet(centers, radius, _ => false);
            Assert.That(
                ArcDistM(
                    constrained.GetStronghold(BlackHoleStrongholdKind.ThousandTonPressYard).PortalDirection,
                    constrained.GetStronghold(BlackHoleStrongholdKind.InkTideArchiveVault).PortalDirection,
                    radius),
                Is.GreaterThanOrEqualTo(StoryStrongholdsPlanner.DualStrongholdMinSeparationM));
            for (int i = 0; i < 9; i++)
            {
                Assert.That(
                    ArcDistM(constrained.BlockadeProps[i].Direction, constrained.CivilHiddenPoints[i].Direction, radius),
                    Is.GreaterThanOrEqualTo(StoryStrongholdsPlanner.PropPairMinSeparationM));
            }

            Assert.Throws<ContractException>(() => plan.GetStronghold((BlackHoleStrongholdKind)99));
        }

        [Test]
        public void Unlock_rules_and_surface_exit_enforce_contracts_and_boundaries()
        {
            // SilentRelayCellar
            Assert.That(StoryStrongholdsPlanner.CanEnterStronghold(BlackHoleStrongholdKind.SilentRelayCellar, false, false, 0, false, false), Is.False);
            Assert.That(StoryStrongholdsPlanner.CanEnterStronghold(BlackHoleStrongholdKind.SilentRelayCellar, true, false, 0, false, false), Is.True);
            Assert.That(StoryStrongholdsPlanner.CanEnterStronghold(BlackHoleStrongholdKind.SilentRelayCellar, false, false, 0, false, true), Is.True);

            // ThousandTonPressYard
            Assert.That(StoryStrongholdsPlanner.CanEnterStronghold(BlackHoleStrongholdKind.ThousandTonPressYard, true, false, 0, false, false), Is.False);
            Assert.That(StoryStrongholdsPlanner.CanEnterStronghold(BlackHoleStrongholdKind.ThousandTonPressYard, false, true, 0, false, false), Is.True);

            // InkTideArchiveVault
            Assert.That(StoryStrongholdsPlanner.CanEnterStronghold(BlackHoleStrongholdKind.InkTideArchiveVault, true, true, 4, false, false), Is.False);
            Assert.That(StoryStrongholdsPlanner.CanEnterStronghold(BlackHoleStrongholdKind.InkTideArchiveVault, true, true, 5, false, false), Is.True);

            // CrimsonHornBastion
            Assert.That(StoryStrongholdsPlanner.CanEnterStronghold(BlackHoleStrongholdKind.CrimsonHornBastion, true, true, 10, false, false), Is.False);
            Assert.That(StoryStrongholdsPlanner.CanEnterStronghold(BlackHoleStrongholdKind.CrimsonHornBastion, false, false, 0, true, false), Is.True);

            // Blockade and Astrolabe state helpers
            Assert.That(StoryStrongholdsPlanner.IsBlockadeEnforced(true), Is.True);
            Assert.That(StoryStrongholdsPlanner.IsBlockadeEnforced(false), Is.False);
            Assert.That(StoryStrongholdsPlanner.IsCharterAstrolabeAwakened(false, false), Is.False);
            Assert.That(StoryStrongholdsPlanner.IsCharterAstrolabeAwakened(true, false), Is.True);
            Assert.That(StoryStrongholdsPlanner.IsCharterAstrolabeAwakened(false, true), Is.True);

            // Surface exit direction
            float3 portal = math.normalize(new float3(0f, 0f, 1f));
            float3 facing = new float3(0f, 1f, 0f);
            float3 exitDir = StoryStrongholdsPlanner.ComputeSurfaceExitDirection(portal, facing, 640f);
            Assert.That(ArcDistM(portal, exitDir, 640f), Is.EqualTo(StoryStrongholdsPlanner.SurfaceExitOffsetM).Within(0.05f));

            // Precondition violations
            float3[] tooFew = { new float3(0f, 1f, 0f) };
            Assert.Throws<ContractException>(() => StoryStrongholdsPlanner.PlanMotherPlanet(null, 640f));
            Assert.Throws<ContractException>(() => StoryStrongholdsPlanner.PlanMotherPlanet(tooFew, 640f));
            Assert.Throws<ContractException>(() => StoryStrongholdsPlanner.PlanMotherPlanet(SampleNineSettlementCenters(), 50f));
            Assert.Throws<ContractException>(() => StoryStrongholdsPlanner.CanEnterStronghold((BlackHoleStrongholdKind)99, true, true, 0, true, true));
            Assert.Throws<ContractException>(() => StoryStrongholdsPlanner.CanEnterStronghold(BlackHoleStrongholdKind.SilentRelayCellar, true, true, -1, true, true));
            Assert.Throws<ContractException>(() => StoryStrongholdsPlanner.ComputeSurfaceExitDirection(float3.zero, facing, 640f));
            Assert.Throws<ContractException>(() => StoryStrongholdsPlanner.ComputeSurfaceExitDirection(portal, float3.zero, 640f));
            Assert.Throws<ContractException>(() => StoryStrongholdsPlanner.ComputeSurfaceExitDirection(portal, facing, 0f));
            Assert.Throws<ContractException>(() => StoryStrongholdsPlanner.ComputeSurfaceExitDirection(portal, facing, 640f, -1f));
        }
    }
}
