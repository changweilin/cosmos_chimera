using Cosmimera.Core.Contracts;
using NUnit.Framework;
using Unity.Mathematics;

namespace Cosmimera.Lobby.Tests
{
    public sealed class WorldMapRulesTests
    {
        [Test]
        public void Globe_project_and_unproject_round_trip_and_reject_back_hemisphere()
        {
            float3 viewDir = math.normalize(new float3(0.3f, 0.25f, 0.9f));
            WorldMapProjection.BuildViewBasis(viewDir, out float3 east, out float3 north);

            Assert.That(math.abs(math.length(east) - 1f), Is.LessThan(1e-5f));
            Assert.That(math.abs(math.length(north) - 1f), Is.LessThan(1e-5f));
            Assert.That(math.abs(math.dot(east, north)), Is.LessThan(1e-5f));
            Assert.That(math.abs(math.dot(east, viewDir)), Is.LessThan(1e-5f));
            Assert.That(math.abs(math.dot(north, viewDir)), Is.LessThan(1e-5f));

            float3 frontPoint = math.normalize(viewDir * 0.8f + east * 0.4f - north * 0.2f);
            Assert.That(WorldMapProjection.TryProjectToGlobe(frontPoint, viewDir, east, north,
                out float nx, out float ny, out float depth), Is.True);
            Assert.That(depth, Is.GreaterThan(0f));

            Assert.That(WorldMapProjection.TryUnprojectFromGlobe(nx, ny, viewDir, east, north, out float3 restored), Is.True);
            Assert.That(math.distance(frontPoint, restored), Is.LessThan(1e-4f));

            float3 backPoint = -frontPoint;
            Assert.That(WorldMapProjection.TryProjectToGlobe(backPoint, viewDir, east, north,
                out _, out _, out float backDepth), Is.False);
            Assert.That(backDepth, Is.LessThan(0f));

            Assert.That(WorldMapProjection.TryUnprojectFromGlobe(0.9f, 0.9f, viewDir, east, north, out _), Is.False);
        }

        [Test]
        public void BuildViewBasis_and_RotateViewDirection_stay_finite_near_poles()
        {
            WorldMapProjection.BuildViewBasis(new float3(0f, 1f, 0f), out float3 east, out float3 north);
            Assert.That(math.all(math.isfinite(east)) && math.all(math.isfinite(north)), Is.True);
            Assert.That(math.abs(math.dot(east, north)), Is.LessThan(1e-5f));

            float3 rotated = WorldMapProjection.RotateViewDirection(new float3(0f, 0.99f, 0.14f), 0.5f, 5f);
            Assert.That(math.abs(math.length(rotated) - 1f), Is.LessThan(1e-5f));
            Assert.That(math.abs(rotated.y), Is.LessThan(0.9999f));

            // GD-06: verify left-handed PlanetFrame-aligned East (facing North at +Z has East = -X)
            // and continuous orientation across 87..89 degrees (no pole snap inside legal pitch range).
            WorldMapProjection.BuildViewBasis(new float3(0f, 0f, 1f), out float3 eqEast, out float3 eqNorth);
            Assert.That(math.dot(math.cross(eqNorth, eqEast), new float3(0f, 0f, 1f)), Is.GreaterThan(0.9999f));
            Assert.That(eqEast.x, Is.LessThan(-0.999f));
            Assert.That(eqNorth.y, Is.GreaterThan(0.999f));

            float prevDot = 1f;
            float3 prevEast = default;
            for (int deg = 87; deg <= 89; deg++)
            {
                float rad = math.radians(deg);
                float3 v = new float3(0f, math.sin(rad), math.cos(rad));
                WorldMapProjection.BuildViewBasis(v, out float3 e, out float3 n);
                Assert.That(math.dot(math.cross(n, e), v), Is.GreaterThan(0.9999f));
                if (deg > 87)
                {
                    prevDot = math.dot(e, prevEast);
                    Assert.That(prevDot, Is.GreaterThan(0.999f), $"East snapped at {deg} deg");
                }
                prevEast = e;
            }
        }

        [Test]
        public void CubeFaceUv_round_trips_all_six_faces()
        {
            float[] samples = { 0.15f, 0.5f, 0.85f };
            for (int face = 0; face < 6; face++)
            {
                foreach (float u in samples)
                {
                    foreach (float v in samples)
                    {
                        float3 dir = WorldMapProjection.CubeFaceUvToDirection(face, u, v);
                        WorldMapProjection.DirectionToCubeFaceUv(dir, out int outFace, out float outU, out float outV);
                        Assert.That(outFace, Is.EqualTo(face));
                        Assert.That(math.abs(outU - u), Is.LessThan(1e-4f));
                        Assert.That(math.abs(outV - v), Is.LessThan(1e-4f));
                    }
                }
            }
        }

        [Test]
        public void FindNearestPin_returns_closest_pin_within_angle()
        {
            var pins = new[]
            {
                new WorldMapPin(1, "A", new float3(0f, 0f, 1f), WorldMapPinKind.Landmark),
                new WorldMapPin(2, "B", new float3(1f, 0f, 0f), WorldMapPinKind.Resource),
            };
            Assert.That(WorldMapProjection.FindNearestPin(pins, math.normalize(new float3(0.05f, 0f, 1f)), 0.1f), Is.EqualTo(0));
            Assert.That(WorldMapProjection.FindNearestPin(pins, math.normalize(new float3(0f, 1f, 0f)), 0.1f), Is.EqualTo(-1));
            Assert.That(WorldMapProjection.FindNearestPin(null, new float3(0f, 0f, 1f), 0.1f), Is.EqualTo(-1));
        }

        [Test]
        public void Invalid_preconditions_throw_contract_exception()
        {
            Assert.Throws<ContractException>(() => new WorldMapPin(0, "bad", new float3(0f, 0f, 1f), WorldMapPinKind.Custom));
            Assert.Throws<ContractException>(() => new WorldMapPin(1, "bad", float3.zero, WorldMapPinKind.Custom));
            Assert.Throws<ContractException>(() => WorldMapProjection.BuildViewBasis(float3.zero, out _, out _));
            Assert.Throws<ContractException>(() => WorldMapProjection.CubeFaceUvToDirection(6, 0.5f, 0.5f));
            Assert.Throws<ContractException>(() => WorldMapProjection.CubeFaceUvToDirection(0, 1.5f, 0.5f));
            Assert.Throws<ContractException>(() => WorldMapProjection.DirectionToCubeFaceUv(float3.zero, out _, out _, out _));
        }
    }
}
