using Cosmimera.Core.Contracts;
using Cosmimera.Planet;
using NUnit.Framework;
using Unity.Mathematics;

namespace Cosmimera.WorldGen.Tests
{
    public sealed class LayoutClearanceTests
    {
        private const float Radius = 100f;
        private const float Step = 0.07f; // 7 m per segment at R = 100
        private static readonly PlanetConfig Planet = new PlanetConfig(Radius, float3.zero);

        // One 4 m main road along the x–z great circle from θ = 0 to 3·Step, and one 6 × 4 m house at +y facing +x.
        private static RunLayout Layout()
        {
            var points = new float3[4];
            for (int k = 0; k < points.Length; k++)
            {
                points[k] = new float3(math.cos(k * Step), 0f, math.sin(k * Step));
            }

            var road = new RunRoad(RoadClass.Main, 0, 1, 4f, points, new bool[points.Length]);
            var house = new RunBuilding(0, BuildingKind.House, new float3(0, 1, 0), new float3(1, 0, 0), 6f, 4f, 1);
            var village = new RunSettlement(0, 0, SettlementKind.Village, new float3(0, 1, 0), 0, 1);
            return new RunLayout(new[] { road }, new[] { village }, new[] { house });
        }

        private static float3 OnRoad(float theta, float lateralM) =>
            math.normalize(new float3(math.cos(theta), 0f, math.sin(theta)) + new float3(0f, lateralM / Radius, 0f));

        private static float3 NearHouse(float3 tangentM) => math.normalize(new float3(0, 1, 0) + tangentM / Radius);

        [TestCase(0f)]
        [TestCase(1.5f)]
        public void Road_band_is_half_width_plus_margin(float margin)
        {
            var c = new LayoutClearance(Planet, Layout(), margin);
            float edge = 2f + margin;
            foreach (float theta in new[] { 0f, 0.5f * Step, 1.5f * Step, 3f * Step })
            {
                Assert.That(c.IsClear(OnRoad(theta, 0f)), Is.False, $"centre line θ={theta}");
                Assert.That(c.IsClear(OnRoad(theta, edge - 0.05f)), Is.False, $"inside band θ={theta}");
                Assert.That(c.IsClear(OnRoad(theta, -(edge - 0.05f))), Is.False, $"inside band (other side) θ={theta}");
                Assert.That(c.IsClear(OnRoad(theta, edge + 0.05f)), Is.True, $"outside band θ={theta}");
            }

            // Beyond either end the band is a round cap.
            float endM = 3f * Step * Radius;
            Assert.That(c.IsClear(OnRoad((endM + edge - 0.05f) / Radius, 0f)), Is.False);
            Assert.That(c.IsClear(OnRoad((endM + edge + 0.05f) / Radius, 0f)), Is.True);
            Assert.That(c.IsClear(OnRoad(-(edge + 0.05f) / Radius, 0f)), Is.True);
        }

        [Test]
        public void Winding_road_groups_match_exhaustive_segments_at_turns_and_end_caps()
        {
            var points = new float3[39];
            for (int i = 0; i < points.Length; i++)
                points[i] = OnRoad(i * 0.03f, 7f * math.sin(i * 0.46f));
            points[12] = points[11];
            var road = new RunRoad(RoadClass.Main, 0, 1, 4f, points, new bool[points.Length]);
            var layout = new RunLayout(new[] { road }, new RunSettlement[0], new RunBuilding[0]);
            var clearance = new LayoutClearance(Planet, layout, 1.5f);
            foreach (float margin in new[] { 0f, 1.5f, 6f })
            for (int step = -6; step <= 82; step++)
            for (int offset = -16; offset <= 16; offset++)
            {
                float3 p = math.normalize(OnRoad(step * 0.015f, offset));
                float nearest = float.MaxValue;
                for (int i = 1; i < points.Length; i++)
                {
                    float3 a = points[i - 1], ab = points[i] - a;
                    float t = math.lengthsq(ab) == 0f ? 0f : math.saturate(math.dot(p - a, ab) / math.lengthsq(ab));
                    nearest = math.min(nearest, math.distance(p, a + t * ab) * Radius);
                }
                Assert.That(clearance.IsOnRoad(OnRoad(step * 0.015f, offset), margin), Is.EqualTo(nearest <= 2f + margin));
            }
        }

        [Test]
        public void Road_test_ignores_buildings_and_the_constructor_margin()
        {
            var c = new LayoutClearance(Planet, Layout(), 3f);
            Assert.That(c.IsOnRoad(OnRoad(0.5f * Step, 2.45f), 0.5f), Is.True);
            Assert.That(c.IsOnRoad(OnRoad(0.5f * Step, 2.55f), 0.5f), Is.False);
            Assert.That(c.IsOnRoad(NearHouse(float3.zero), 0f), Is.False);
            Assert.Throws<ContractException>(() => c.IsOnRoad(float3.zero, 0f));
            Assert.Throws<ContractException>(() => c.IsOnRoad(new float3(0, 1, 0), -1f));
        }

        [TestCase(0f)]
        [TestCase(1.5f)]
        public void Building_footprint_grows_by_margin_on_every_side(float margin)
        {
            var c = new LayoutClearance(Planet, Layout(), margin);
            float3 facing = new float3(1, 0, 0);
            float3 across = math.cross(new float3(0, 1, 0), facing);
            Assert.That(c.IsClear(new float3(0, 1, 0)), Is.False);
            foreach (float sign in new[] { 1f, -1f })
            {
                Assert.That(c.IsClear(NearHouse(sign * facing * (2f + margin - 0.05f))), Is.False);
                Assert.That(c.IsClear(NearHouse(sign * facing * (2f + margin + 0.05f))), Is.True);
                Assert.That(c.IsClear(NearHouse(sign * across * (3f + margin - 0.05f))), Is.False);
                Assert.That(c.IsClear(NearHouse(sign * across * (3f + margin + 0.05f))), Is.True);
            }
        }

        [Test]
        public void Antipode_of_a_building_is_clear()
        {
            var c = new LayoutClearance(Planet, Layout(), 1f);
            Assert.That(c.IsClear(new float3(0, -1, 0)), Is.True);
        }

        [Test]
        public void Unnormalized_direction_is_normalized()
        {
            var c = new LayoutClearance(Planet, Layout(), 0f);
            Assert.That(c.IsClear(new float3(0, 7, 0)), Is.False);
            Assert.That(c.IsClear(OnRoad(Step, 0f) * 3f), Is.False);
        }

        [Test]
        public void Empty_layout_is_clear_everywhere()
        {
            var c = new LayoutClearance(Planet, new RunLayout(new RunRoad[0], new RunSettlement[0], new RunBuilding[0]), 5f);
            Assert.That(c.IsClear(new float3(1, 0, 0)), Is.True);
        }

        [Test]
        public void Inside_building_ignores_roads_and_the_constructor_margin()
        {
            var c = new LayoutClearance(Planet, Layout(), 5f);
            float3 facing = new float3(1, 0, 0);
            Assert.That(c.IsInsideBuilding(OnRoad(Step, 0f), 0f), Is.False, "roads are not buildings");
            Assert.That(c.IsInsideBuilding(new float3(0, 1, 0), 0f), Is.True);
            Assert.That(c.IsInsideBuilding(NearHouse(facing * 2.3f), 0f), Is.False);
            Assert.That(c.IsInsideBuilding(NearHouse(facing * 2.3f), 0.5f), Is.True);
            Assert.That(c.IsInsideBuilding(new float3(0, -1, 0), 0.5f), Is.False, "antipode");
        }

        [Test]
        public void Removed_building_stops_blocking_but_still_keeps_scatter_clear()
        {
            var c = new LayoutClearance(Planet, Layout(), 0f);
            c.RemoveBuilding(0);
            c.RemoveBuilding(0);
            Assert.That(c.IsInsideBuilding(new float3(0, 1, 0), 0f), Is.False);
            Assert.That(c.IsClear(new float3(0, 1, 0)), Is.False, "placement must not depend on destruction");
            Assert.Throws<ContractException>(() => c.RemoveBuilding(1));
            Assert.Throws<ContractException>(() => c.RemoveBuilding(-1));
        }

        [Test]
        public void Contract_violations_throw()
        {
            RunLayout layout = Layout();
            Assert.Throws<ContractException>(() => new LayoutClearance(default, layout, 0f));
            Assert.Throws<ContractException>(() => new LayoutClearance(Planet, null, 0f));
            Assert.Throws<ContractException>(() => new LayoutClearance(Planet, layout, -0.1f));
            Assert.Throws<ContractException>(() => new LayoutClearance(Planet, layout, float.NaN));
            var c = new LayoutClearance(Planet, layout, 0f);
            Assert.Throws<ContractException>(() => c.IsClear(float3.zero));
            Assert.Throws<ContractException>(() => c.IsClear(new float3(float.NaN, 0f, 1f)));
            Assert.Throws<ContractException>(() => c.IsInsideBuilding(float3.zero, 0f));
            Assert.Throws<ContractException>(() => c.IsInsideBuilding(new float3(0, 1, 0), -1f));
            Assert.Throws<ContractException>(() => c.IsInsideBuilding(new float3(0, 1, 0), float.PositiveInfinity));
            Assert.Throws<ContractException>(() => c.SettlementRadiusM(-1));
            Assert.Throws<ContractException>(() => c.SettlementRadiusM(1));
            Assert.Throws<ContractException>(() => c.IsInsideSettlement(float3.zero, 0f));
            Assert.Throws<ContractException>(() => c.IsInsideSettlement(new float3(0, 1, 0), -0.1f));
            Assert.Throws<ContractException>(() => c.IsInsideSettlement(new float3(0, 1, 0), float.NaN));
            Assert.Throws<ContractException>(() => c.IsContainedInSettlement(-1, new float3(0, 1, 0), 0f));
            Assert.Throws<ContractException>(() => c.IsContainedInSettlement(0, float3.zero, 0f));
            Assert.Throws<ContractException>(() => c.IsContainedInSettlement(0, new float3(0, 1, 0), -0.1f));
        }

        [Test]
        public void Inhabited_settlement_boundary_contains_residents_and_excludes_ruins_and_lairs()
        {
            Assert.That(LayoutClearance.IsInhabited(SettlementKind.Tribe), Is.True);
            Assert.That(LayoutClearance.IsInhabited(SettlementKind.Town), Is.True);
            Assert.That(LayoutClearance.IsInhabited(SettlementKind.City), Is.True);
            Assert.That(LayoutClearance.IsInhabited(SettlementKind.CityState), Is.True);
            Assert.That(LayoutClearance.IsInhabited(SettlementKind.Village), Is.True);
            Assert.That(LayoutClearance.IsInhabited(SettlementKind.IslandSettlement), Is.True);
            Assert.That(LayoutClearance.IsInhabited(SettlementKind.SkyTribe), Is.True);
            Assert.That(LayoutClearance.IsInhabited(SettlementKind.DeepSeaCity), Is.True);
            Assert.That(LayoutClearance.IsInhabited(SettlementKind.Ruins), Is.False);
            Assert.That(LayoutClearance.IsInhabited(SettlementKind.Lair), Is.False);

            float3 up = new float3(0, 1, 0);
            var skyBldg = new RunBuilding(0, BuildingKind.Hall, up, new float3(1, 0, 0), 6f, 4f, 1);
            var skySettlement = new RunSettlement(0, 0, SettlementKind.SkyTribe, up, 0, 1, SettlementDomain.SkyIsland, 240f);
            var skyClearance = new LayoutClearance(Planet,
                new RunLayout(new RunRoad[0], new[] { skySettlement }, new[] { skyBldg }), 0f);
            Assert.That(skyClearance.IsClear(up), Is.True, "sky tribe buildings must not block surface scatter below");
            Assert.That(skyClearance.IsInsideBuilding(up, 0f), Is.False);
            Assert.That(skyClearance.IsInsideSettlement(up, 0f), Is.False);
            Assert.That(skyClearance.IsInsideSettlementBuildings(0, up, 0f), Is.True);
            Assert.That(skyClearance.IsContainedInSettlement(0, up, 0.5f), Is.True);

            var c = new LayoutClearance(Planet, Layout(), 0f);
            float radiusM = c.SettlementRadiusM(0);
            Assert.That(radiusM, Is.GreaterThanOrEqualTo(LayoutClearance.MinSettlementRadiusM));
            float3 center = new float3(0, 1, 0);
            Assert.That(c.IsInsideSettlement(center, 0f), Is.True);
            Assert.That(c.IsContainedInSettlement(0, center, 0.5f), Is.True);
            Assert.That(c.IsInsideSettlement(new float3(0, -1, 0), 5f), Is.False, "antipode");

            float3 justOutsideM = NearHouse(new float3(radiusM + 1.5f, 0f, 0f));
            Assert.That(c.IsInsideSettlement(justOutsideM, 0f), Is.False);
            Assert.That(c.IsInsideSettlement(justOutsideM, 2f), Is.True);
            Assert.That(c.IsContainedInSettlement(0, justOutsideM, 0f), Is.False);

            var ruin = new RunBuilding(0, BuildingKind.Hall, new float3(0, 1, 0), new float3(1, 0, 0), 6f, 4f, 0);
            var ruins = new RunSettlement(0, 0, SettlementKind.Ruins, new float3(0, 1, 0), 0, 1);
            var lairPillar = new RunBuilding(1, BuildingKind.Pillar, new float3(0, -1, 0), new float3(1, 0, 0), 4f, 4f, 0);
            var lair = new RunSettlement(1, 1, SettlementKind.Lair, new float3(0, -1, 0), 1, 1);
            var unhabited = new LayoutClearance(Planet,
                new RunLayout(new RunRoad[0], new[] { ruins, lair }, new[] { ruin, lairPillar }), 0f);
            Assert.That(unhabited.SettlementRadiusM(0), Is.Zero);
            Assert.That(unhabited.SettlementRadiusM(1), Is.Zero);
            Assert.That(unhabited.IsInsideSettlement(new float3(0, 1, 0), 10f), Is.False);
            Assert.That(unhabited.IsInsideSettlement(new float3(0, -1, 0), 10f), Is.False);
            Assert.That(unhabited.IsContainedInSettlement(0, new float3(0, 1, 0), 0f), Is.False);
        }

        [Test]
        public void SettlementApronM_is_linked_to_WallClearM()
        {
            Assert.That(LayoutClearance.SettlementApronExtraM, Is.GreaterThan(0f));
            Assert.That(LayoutClearance.SettlementApronM,
                Is.EqualTo(SettlementPlanner.WallClearM + LayoutClearance.SettlementApronExtraM));
            Assert.That(LayoutClearance.SettlementApronM, Is.GreaterThan(SettlementPlanner.WallClearM));
            Assert.That(LayoutClearance.SettlementApronM, Is.EqualTo(4.5f));
        }

        [TestCase(0f)]
        [TestCase(1.5f)]
        public void Wall_segment_band_is_half_thickness_plus_margin(float margin)
        {
            float3 a = new float3(1f, 0f, 0f);
            float3 b = new float3(math.cos(Step), 0f, math.sin(Step));
            const float thickness = 1.5f;
            var wall = new RunWall(0, WallKind.Stone, a, b, 4f, thickness);
            var village = new RunSettlement(0, 0, SettlementKind.CityState, new float3(0, 1, 0), 0, 0);
            var layout = new RunLayout(new RunRoad[0], new[] { village }, new RunBuilding[0], new[] { wall });
            var c = new LayoutClearance(Planet, layout, margin);

            float edge = thickness * 0.5f + margin;
            foreach (float theta in new[] { 0f, 0.5f * Step, Step })
            {
                Assert.That(c.IsClear(OnRoad(theta, 0f)), Is.False, $"wall centre θ={theta}");
                Assert.That(c.IsClear(OnRoad(theta, edge - 0.05f)), Is.False, $"inside wall band θ={theta}");
                Assert.That(c.IsClear(OnRoad(theta, -(edge - 0.05f))), Is.False, $"inside wall band (other side) θ={theta}");
                Assert.That(c.IsClear(OnRoad(theta, edge + 0.05f)), Is.True, $"outside wall band θ={theta}");
            }

            // Round caps at both segment ends.
            float endM = Step * Radius;
            Assert.That(c.IsClear(OnRoad((endM + edge - 0.05f) / Radius, 0f)), Is.False, "inside end cap");
            Assert.That(c.IsClear(OnRoad((endM + edge + 0.05f) / Radius, 0f)), Is.True, "outside end cap");
            Assert.That(c.IsClear(OnRoad(-(edge - 0.05f) / Radius, 0f)), Is.False, "inside start cap");
            Assert.That(c.IsClear(OnRoad(-(edge + 0.05f) / Radius, 0f)), Is.True, "outside start cap");

            // IsOnWall ignores constructor margin and validates preconditions.
            Assert.That(c.IsOnWall(OnRoad(0.5f * Step, thickness * 0.5f + 0.45f), 0.5f), Is.True);
            Assert.That(c.IsOnWall(OnRoad(0.5f * Step, thickness * 0.5f + 0.55f), 0.5f), Is.False);
            Assert.That(c.IsOnWall(new float3(0, -1, 0), 5f), Is.False, "antipode");
            Assert.Throws<ContractException>(() => c.IsOnWall(float3.zero, 0f));
            Assert.Throws<ContractException>(() => c.IsOnWall(new float3(float.NaN, 0f, 1f), 0f));
            Assert.Throws<ContractException>(() => c.IsOnWall(new float3(1f, 0f, 0f), -0.1f));
        }

        [Test]
        public void Region_wall_segment_detects_crop_field_crossing_and_clear_bypass()
        {
            float3 fieldCenter = new float3(0f, 1f, 0f);
            float3 facing = new float3(1f, 0f, 0f);
            var field = new RunCropField(-1, CropKind.Wheat, fieldCenter, facing, 20f);
            var layout = new RunLayout(new RunRoad[0], new RunSettlement[0], new RunBuilding[0],
                cropFields: new[] { field });
            var c = new LayoutClearance(Planet, layout, 0f);

            // A region wall passing across the crop field centre from -25 m to +25 m along facing intersects the field.
            float3 wallA = NearHouse(-facing * 25f);
            float3 wallB = NearHouse(facing * 25f);
            Assert.That(c.IsOnCropField(wallA, 0f), Is.False);
            Assert.That(c.IsOnCropField(wallB, 0f), Is.False);
            Assert.That(c.IsSegmentOnCropField(wallA, wallB, 0f), Is.True, "segment crosses crop field interior");

            // A region wall shifted 15 m laterally clears the 20x20 m field (half-size = 10 m) at margin 0,
            // but intersects when margin grows to 6 m.
            float3 across = math.cross(fieldCenter, facing);
            float3 clearA = NearHouse(-facing * 25f + across * 15f);
            float3 clearB = NearHouse(facing * 25f + across * 15f);
            Assert.That(c.IsSegmentOnCropField(clearA, clearB, 0f), Is.False, "parallel bypass clears field");
            Assert.That(c.IsSegmentOnCropField(clearA, clearB, 6f), Is.True, "margin expands crop field footprint");

            Assert.Throws<ContractException>(() => c.IsSegmentOnCropField(float3.zero, clearB, 0f));
            Assert.Throws<ContractException>(() => c.IsSegmentOnCropField(clearA, float3.zero, 0f));
            Assert.Throws<ContractException>(() => c.IsSegmentOnCropField(clearA, clearB, -0.5f));
            Assert.Throws<ContractException>(() => c.IsSegmentOnCropField(clearA, clearB, 0f, 0f));
        }
    }
}
