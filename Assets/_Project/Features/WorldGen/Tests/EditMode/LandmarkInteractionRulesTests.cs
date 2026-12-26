using System;
using Cosmimera.Core.Contracts;
using Cosmimera.Planet;
using NUnit.Framework;
using Unity.Mathematics;

namespace Cosmimera.WorldGen.Tests
{
    public sealed class LandmarkInteractionRulesTests
    {
        private const float Radius = 640f;

        private static RunLandmark MakeLandmark(
            int index,
            LandmarkKind kind,
            float3 direction,
            float footprint = 8f,
            float height = 30f,
            float altitude = 0f,
            bool solid = true)
        {
            float3 up = math.normalize(direction);
            PlanetFrame f = PlanetFrame.FromUp(up);
            return new RunLandmark(index, kind, 0, 0, up, f.North, footprint, height, altitude, solid);
        }

        private static LandmarkLayout MakeLayout(RunLandmark[] items, DungeonEntranceSite[] entrances = null) =>
            new LandmarkLayout(items, Radius, entrances);

        [Test]
        public void Classify_and_TryFindEntrance_prioritize_bound_dungeon_entrances()
        {
            var tower = MakeLandmark(0, LandmarkKind.Tower, new float3(0f, 1f, 0f));
            var boundTower = MakeLandmark(1, LandmarkKind.Tower, new float3(1f, 0f, 0f));
            var elevator = MakeLandmark(2, LandmarkKind.SpaceElevator, new float3(0f, 0f, 1f));
            var station = MakeLandmark(3, LandmarkKind.SpaceStation, new float3(0f, 0f, 1f), 0f, 24f, 800f, false);
            var sky = MakeLandmark(4, LandmarkKind.SkyIsland, new float3(-1f, 0f, 0f), 16f, 14f, 160f, false);
            var temple = MakeLandmark(5, LandmarkKind.Temple, new float3(0f, -1f, 0f));

            var layout = MakeLayout(
                new[] { tower, boundTower, elevator, station, sky, temple },
                new[] { new DungeonEntranceSite(1, "tower") });

            Assert.That(LandmarkInteractionRules.TryFindEntrance(layout, 0, out _), Is.False);
            Assert.That(LandmarkInteractionRules.TryFindEntrance(layout, 1, out DungeonEntranceSite site), Is.True);
            Assert.That(site.TerrainId, Is.EqualTo("tower"));

            Assert.That(LandmarkInteractionRules.Classify(layout, 0), Is.EqualTo(LandmarkInteractionKind.TowerSurvey));
            Assert.That(LandmarkInteractionRules.Classify(layout, 1), Is.EqualTo(LandmarkInteractionKind.DungeonEntrance));
            Assert.That(LandmarkInteractionRules.Classify(layout, 2), Is.EqualTo(LandmarkInteractionKind.OrbitalTether));
            Assert.That(LandmarkInteractionRules.Classify(layout, 3), Is.EqualTo(LandmarkInteractionKind.SkyPlatform));
            Assert.That(LandmarkInteractionRules.Classify(layout, 4), Is.EqualTo(LandmarkInteractionKind.SkyPlatform));
            Assert.That(LandmarkInteractionRules.Classify(layout, 5), Is.EqualTo(LandmarkInteractionKind.Inspect));
        }

        [Test]
        public void Paired_elevator_and_station_lookup_matches_by_direction()
        {
            var elev = MakeLandmark(0, LandmarkKind.SpaceElevator, new float3(0f, 0f, 1f), 9f, 800f);
            var station = MakeLandmark(1, LandmarkKind.SpaceStation, new float3(0f, 0f, 1f), 0f, 24f, 800f, false);
            var other = MakeLandmark(2, LandmarkKind.Tower, new float3(0f, 1f, 0f));
            var layout = MakeLayout(new[] { elev, station, other });

            Assert.That(LandmarkInteractionRules.FindPairedStationIndex(layout, 0), Is.EqualTo(1));
            Assert.That(LandmarkInteractionRules.FindPairedElevatorIndex(layout, 1), Is.EqualTo(0));
            Assert.That(LandmarkInteractionRules.FindPairedStationIndex(layout, 2), Is.EqualTo(-1));
            Assert.That(LandmarkInteractionRules.FindPairedElevatorIndex(layout, 2), Is.EqualTo(-1));
        }

        [Test]
        public void EntrancePoint_projects_to_unit_sphere_along_facing()
        {
            var lm = MakeLandmark(0, LandmarkKind.Tower, new float3(0f, 1f, 0f), footprint: 6f, height: 30f);
            float3 door = LandmarkInteractionRules.EntrancePoint(lm, Radius, 3f);
            Assert.That(math.length(door), Is.EqualTo(1f).Within(1e-5f));
            float arc = math.acos(math.clamp(math.dot(door, lm.Direction), -1f, 1f)) * Radius;
            Assert.That(arc, Is.EqualTo(9f).Within(0.05f));

            var zero = MakeLandmark(1, LandmarkKind.SpaceStation, new float3(1f, 0f, 0f), footprint: 0f, height: 24f, altitude: 800f, solid: false);
            Assert.That(math.distance(LandmarkInteractionRules.EntrancePoint(zero, Radius, 0f), zero.Direction), Is.Zero);
        }

        [Test]
        public void FindNearestInteractable_gates_ground_and_floating_decks_by_altitude()
        {
            var up = new float3(0f, 1f, 0f);
            var ground = MakeLandmark(0, LandmarkKind.Tower, up, footprint: 6f, height: 28f, altitude: 0f, solid: true);
            var sky = MakeLandmark(1, LandmarkKind.SkyIsland, up, footprint: 16f, height: 14f, altitude: 180f, solid: false);
            var layout = MakeLayout(new[] { ground, sky });

            float3 atDoor = LandmarkInteractionRules.EntrancePoint(ground, Radius, 1.8f) * Radius;
            Assert.That(LandmarkInteractionRules.FindNearestInteractable(layout, atDoor, Radius, _ => 0f), Is.EqualTo(0));

            float3 tooHighOverGround = up * (Radius + 40f);
            Assert.That(LandmarkInteractionRules.FindNearestInteractable(layout, tooHighOverGround, Radius, _ => 0f), Is.EqualTo(-1));

            float3 onSkyDeck = up * (Radius + 180f + 0.5f);
            Assert.That(LandmarkInteractionRules.FindNearestInteractable(layout, onSkyDeck, Radius, _ => 0f), Is.EqualTo(1));

            float3 belowSkyDeck = up * (Radius + 160f);
            Assert.That(LandmarkInteractionRules.FindNearestInteractable(layout, belowSkyDeck, Radius, _ => 0f), Is.EqualTo(-1));
        }

        [Test]
        public void Discovery_survey_reveals_nearby_landmarks_and_expands_minimap_range()
        {
            float3 north = new float3(0f, 1f, 0f);
            float3 near = math.normalize(north + new float3(0.15f, 0f, 0f)); // ~95 m away on R=640
            float3 far = new float3(0f, -1f, 0f);
            var layout = MakeLayout(new[]
            {
                MakeLandmark(0, LandmarkKind.Tower, north),
                MakeLandmark(1, LandmarkKind.Temple, near),
                MakeLandmark(2, LandmarkKind.Labyrinth, far),
            });

            var state = new LandmarkDiscoveryState();
            Assert.That(state.TryDiscover(0), Is.True);
            Assert.That(state.TryDiscover(0), Is.False);
            Assert.That(state.DiscoveredCount, Is.EqualTo(1));

            Assert.That(state.MinimapRangeM(110f, north, layout, Radius), Is.EqualTo(110f));

            // Survey reveals index 1 (newly discovered) while index 0 was already discovered and index 2 is antipodal.
            int revealed = state.TrySurvey(0, layout, Radius);
            Assert.That(revealed, Is.EqualTo(1));
            Assert.That(state.TrySurvey(0, layout, Radius), Is.EqualTo(-1));
            Assert.That(state.IsSurveyed(0), Is.True);
            Assert.That(state.IsDiscovered(1), Is.True);
            Assert.That(state.IsDiscovered(2), Is.False);
            Assert.That(state.IsRevealed(near, layout, Radius), Is.True);
            Assert.That(state.IsRevealed(far, layout, Radius), Is.False);

            float expanded = state.MinimapRangeM(110f, north, layout, Radius);
            Assert.That(expanded, Is.EqualTo(math.min(220f, 110f * 1.65f)).Within(1e-4f));
            Assert.That(state.MinimapRangeM(110f, far, layout, Radius), Is.EqualTo(110f));
        }

        [Test]
        public void Lod_rules_follow_spherical_horizon_quality_scale_and_hysteresis()
        {
            var tower = MakeLandmark(0, LandmarkKind.Tower, new float3(0f, 1f, 0f), footprint: 6f, height: 40f);
            float expectedHorizon = math.sqrt(2f * Radius * 1.7f + 1.7f * 1.7f) + math.sqrt(2f * Radius * 40f + 40f * 40f);
            Assert.That(LandmarkLodRules.HorizonDistanceM(Radius, 1.7f, 40f), Is.EqualTo(expectedHorizon).Within(1e-3f));

            float maxVis = LandmarkLodRules.MaxVisibleDistanceM(tower, Radius);
            Assert.That(maxVis, Is.GreaterThan(expectedHorizon));

            Assert.That(LandmarkLodRules.EvaluateBand(tower, 50f, Radius, LandmarkLodBand.Near), Is.EqualTo(LandmarkLodBand.Near));
            Assert.That(LandmarkLodRules.EvaluateBand(tower, 180f, Radius, LandmarkLodBand.Near), Is.EqualTo(LandmarkLodBand.Mid));
            Assert.That(LandmarkLodRules.EvaluateBand(tower, 300f, Radius, LandmarkLodBand.Mid), Is.EqualTo(LandmarkLodBand.Far));
            Assert.That(LandmarkLodRules.EvaluateBand(tower, maxVis + 10f, Radius, LandmarkLodBand.Far), Is.EqualTo(LandmarkLodBand.Hidden));

            // Hysteresis keeps a Mid landmark from snapping back to Near right on the outer boundary.
            float nearBoundary = LandmarkLodRules.NearBaseM + tower.FootprintRadiusM * 2f;
            Assert.That(LandmarkLodRules.EvaluateBand(tower, nearBoundary * 0.95f, Radius, LandmarkLodBand.Mid),
                Is.EqualTo(LandmarkLodBand.Mid));
            Assert.That(LandmarkLodRules.EvaluateBand(tower, nearBoundary * 0.80f, Radius, LandmarkLodBand.Mid),
                Is.EqualTo(LandmarkLodBand.Near));

            // Lower quality scale pulls Mid cutoff closer for Steam Deck / low-spec presets.
            Assert.That(LandmarkLodRules.EvaluateBand(tower, 95f, Radius, LandmarkLodBand.Near, qualityScale: 0.55f),
                Is.EqualTo(LandmarkLodBand.Mid));
        }

        [Test]
        public void Contract_violations_throw()
        {
            var lm = MakeLandmark(0, LandmarkKind.Tower, new float3(0f, 1f, 0f));
            var layout = MakeLayout(new[] { lm });
            var state = new LandmarkDiscoveryState();

            Assert.Throws<ContractException>(() => LandmarkInteractionRules.TryFindEntrance(null, 0, out _));
            Assert.Throws<ContractException>(() => LandmarkInteractionRules.TryFindEntrance(layout, 1, out _));
            Assert.Throws<ContractException>(() => LandmarkInteractionRules.Classify(layout, -1));
            Assert.Throws<ContractException>(() => LandmarkInteractionRules.EntrancePoint(lm, 0f, 1f));
            Assert.Throws<ContractException>(() => LandmarkInteractionRules.EntrancePoint(lm, Radius, -1f));
            Assert.Throws<ContractException>(() => LandmarkInteractionRules.FindPairedStationIndex(null, 0));
            Assert.Throws<ContractException>(() => LandmarkInteractionRules.FindPairedElevatorIndex(layout, 5));
            Assert.Throws<ContractException>(() => LandmarkInteractionRules.FindNearestInteractable(layout, float3.zero, Radius, null));

            Assert.Throws<ContractException>(() => LandmarkDiscoveryState.SurveyRevealRadiusM(0f));
            Assert.Throws<ContractException>(() => state.TryDiscover(-1));
            Assert.Throws<ContractException>(() => state.TrySurvey(1, layout, Radius));
            Assert.Throws<ContractException>(() => state.IsRevealed(float3.zero, layout, Radius));
            Assert.Throws<ContractException>(() => state.MinimapRangeM(0f, new float3(0f, 1f, 0f), layout, Radius));

            Assert.Throws<ContractException>(() => LandmarkLodRules.HorizonDistanceM(0f, 1.7f, 10f));
            Assert.Throws<ContractException>(() => LandmarkLodRules.MaxVisibleDistanceM(lm, -1f));
            Assert.Throws<ContractException>(() => LandmarkLodRules.EvaluateBand(lm, -1f, Radius, LandmarkLodBand.Near));
            Assert.Throws<ContractException>(() => LandmarkLodRules.EvaluateBand(lm, 10f, Radius, LandmarkLodBand.Near, qualityScale: 0f));
            Assert.Throws<ContractException>(() => LandmarkLodRules.EvaluateBand(lm, 10f, Radius, (LandmarkLodBand)99));
        }
    }
}
