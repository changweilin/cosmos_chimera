using Cosmimera.Bootstrap.Demo;
using NUnit.Framework;
using Unity.Mathematics;

namespace Cosmimera.Bootstrap.Tests
{
    public sealed class DemoNavigationTests
    {
        [TestCase(-179f)]
        [TestCase(-90f)]
        [TestCase(-45f)]
        [TestCase(0f)]
        [TestCase(45f)]
        [TestCase(90f)]
        [TestCase(179f)]
        public void View_relative_bearing_survives_poles_seams_pitch_and_horizon(float expected)
        {
            foreach (float3 up in new[] { new float3(0, 1, 0), new float3(0, -1, 0), math.normalize(new float3(1, 1, 1)) })
            {
                float3 forward = math.normalize(math.cross(up, new float3(1, 0, 0)));
                float3 right = math.cross(up, forward);
                float angle = math.radians(expected);
                float3 toward = forward * math.cos(angle) + right * math.sin(angle);
                // 120° away is beyond the horizon; a world-space screen projection would point underground.
                float3 target = up * math.cos(math.radians(120f)) + toward * math.sin(math.radians(120f));
                Assert.That(DemoNavigation.TryBearing(up, target, forward + up * 3f, out float actual), Is.True);
                Assert.That(actual, Is.EqualTo(expected).Within(0.001f));
            }
        }

        [Test]
        public void Undefined_bearings_never_emit_an_arbitrary_turn()
        {
            float3 up = new float3(0, 1, 0);
            float3 forward = new float3(0, 0, 1);
            foreach (float3 target in new[] { up, -up, float3.zero, new float3(float.NaN, 0, 0) })
            {
                Assert.That(DemoNavigation.TryBearing(up, target, forward, out float angle), Is.False);
                Assert.That(angle, Is.Zero);
            }

            Assert.That(DemoNavigation.TryBearing(up, forward, up, out _), Is.False);
            Assert.That(DemoNavigation.TryBearing(float3.zero, forward, forward, out _), Is.False);
        }

        [TestCase(0f, "↑")]
        [TestCase(45f, "↗")]
        [TestCase(90f, "→")]
        [TestCase(135f, "↘")]
        [TestCase(180f, "↓")]
        [TestCase(-45f, "↖")]
        [TestCase(-90f, "←")]
        [TestCase(-135f, "↙")]
        [TestCase(-180f, "↓")]
        public void Compass_arrow_maps_bearing_to_eight_directions(float angle, string expected)
        {
            Assert.That(DemoNavigation.CompassArrow(angle), Is.EqualTo(expected));
        }

        [Test]
        public void Compass_arrow_and_distance_handle_edge_values()
        {
            Assert.That(DemoNavigation.CompassArrow(float.NaN), Is.EqualTo("•"));
            Assert.That(DemoNavigation.FormatDistance(-5), Is.EqualTo("0 m"));
            Assert.That(DemoNavigation.FormatDistance(0), Is.EqualTo("0 m"));
            Assert.That(DemoNavigation.FormatDistance(999), Is.EqualTo("999 m"));
            Assert.That(DemoNavigation.FormatDistance(1000), Is.EqualTo("1.0 km"));
            Assert.That(DemoNavigation.FormatDistance(1250), Is.EqualTo("1.3 km"));
        }

        [Test]
        public void Minimap_projection_maps_cardinals_and_clamps_distant_targets_to_rim()
        {
            float3 up = new float3(0f, 1f, 0f);
            float3 fwd = new float3(0f, 0f, 1f);
            float3 right = new float3(1f, 0f, 0f);
            const float radius = 640f;
            const float range = 110f;

            float angle55 = 55f / radius;
            float3 frontTarget = math.normalize(up * math.cos(angle55) + fwd * math.sin(angle55));
            Assert.That(DemoNavigation.TryProjectToMinimap(up, frontTarget, fwd, radius, range,
                out float nx, out float ny, out float dist, out bool clamped), Is.True);
            Assert.That(nx, Is.EqualTo(0f).Within(1e-3f));
            Assert.That(ny, Is.EqualTo(0.5f).Within(1e-3f));
            Assert.That(dist, Is.EqualTo(55f).Within(0.1f));
            Assert.That(clamped, Is.False);

            float3 rightTarget = math.normalize(up * math.cos(angle55) + right * math.sin(angle55));
            Assert.That(DemoNavigation.TryProjectToMinimap(up, rightTarget, fwd, radius, range,
                out nx, out ny, out _, out clamped), Is.True);
            Assert.That(nx, Is.EqualTo(0.5f).Within(1e-3f));
            Assert.That(ny, Is.EqualTo(0f).Within(1e-3f));
            Assert.That(clamped, Is.False);

            float farAngle = 220f / radius;
            float3 farDiag = math.normalize(up * math.cos(farAngle) + math.normalize(-right - fwd) * math.sin(farAngle));
            Assert.That(DemoNavigation.TryProjectToMinimap(up, farDiag, fwd, radius, range,
                out nx, out ny, out dist, out clamped), Is.True);
            Assert.That(clamped, Is.True);
            Assert.That(math.sqrt(nx * nx + ny * ny), Is.EqualTo(1f).Within(1e-3f));
            Assert.That(nx, Is.LessThan(0f));
            Assert.That(ny, Is.LessThan(0f));

            Assert.That(DemoNavigation.TryProjectToMinimap(up, -up, fwd, radius, range, out _, out _, out _, out _), Is.False);
            Assert.That(DemoNavigation.TryProjectToMinimap(float3.zero, fwd, fwd, radius, range, out _, out _, out _, out _), Is.False);
            Assert.That(DemoNavigation.TryProjectToMinimap(up, fwd, fwd, 0f, range, out _, out _, out _, out _), Is.False);
        }
    }
}
