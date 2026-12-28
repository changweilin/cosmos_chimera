using Cosmimera.Core.Contracts;
using NUnit.Framework;
using Unity.Mathematics;

namespace Cosmimera.Planet.Tests
{
    public sealed class PlanetTemplatesTests
    {
        private static readonly PlanetConfig Planet640 = new PlanetConfig(640f, float3.zero);
        private static readonly float3 Center = math.normalize(new float3(0.3f, 0.8f, 0.2f));

        // West half sea (height 0, water 1), east half a ramp up to the full relief.
        private static TemplateSource Ramp()
        {
            const int n = 64;
            var h = new ushort[n * n];
            var w = new byte[n * n];
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    bool sea = x < n / 2;
                    h[y * n + x] = sea ? (ushort)0 : (ushort)(65535 * (x - n / 2) / (n / 2 - 1));
                    w[y * n + x] = sea ? (byte)1 : (byte)0;
                }
            }

            return new TemplateSource("ramp", n, h, w, 0f, 2500f);
        }

        private static PlanetTemplates Make() =>
            PlanetTemplates.Create(Planet640, new[] { Ramp() }, new[] { new TemplatePlacement(0, Center, 0f, 0.3f) });

        private static float3 Offset(float angle, float3 tangent) =>
            math.normalize(Center * math.cos(angle) + tangent * math.sin(angle));

        [Test]
        public void Outside_every_stamp_the_noise_height_is_unchanged()
        {
            using PlanetTemplates t = Make();
            float3 far = -Center;
            Assert.That(t.View.Apply(far, 3.25f), Is.EqualTo(3.25f));
            Assert.That(default(TemplateView).Apply(Center, 1.5f), Is.EqualTo(1.5f), "default view = no templates");
        }

        [Test]
        public void Blend_is_continuous_across_the_stamp_edge()
        {
            using PlanetTemplates t = Make();
            float3 tangent = PlanetFrame.FromUp(Center).North;
            float prev = t.View.Apply(Offset(0f, tangent), 2f);
            // Walk outward past the edge in small steps: no step may jump more than a fraction of the amplitude.
            for (int i = 1; i <= 400; i++)
            {
                float h = t.View.Apply(Offset(0.45f * i / 400f, tangent), 2f);
                Assert.That(math.abs(h - prev), Is.LessThan(1.5f), $"step {i}");
                prev = h;
            }

            Assert.That(prev, Is.EqualTo(2f), "beyond the edge the noise height returns exactly");
        }

        [Test]
        public void Sea_half_is_below_the_land_half_and_reported_as_sea()
        {
            using PlanetTemplates t = Make();
            TemplateView v = t.View;
            float3 east = math.normalize(v.Apply(Center, 0f) * 0f + StampRight(t));
            float3 seaDir = Offset(0.15f, -east);
            float3 landDir = Offset(0.15f, east);
            Assert.That(v.IsSea(seaDir), Is.True);
            Assert.That(v.IsSea(landDir), Is.False);
            Assert.That(v.Apply(seaDir, 0f), Is.LessThan(0f));
            Assert.That(v.Apply(landDir, 0f), Is.GreaterThan(5f));
        }

        [Test]
        public void River_mask_is_one_on_the_channel_and_zero_off_it()
        {
            // REQ: planet-world.md#河床 (P1-18) — the terrain paints riverbeds from the same mask that carves them.
            const int n = 64;
            const int column = 48;
            var h = new ushort[n * n];
            var w = new byte[n * n];
            for (int y = 0; y < n; y++)
            {
                h[y * n + column] = 0;
                w[y * n + column] = 2;
            }

            using PlanetTemplates t = PlanetTemplates.Create(Planet640, new[] { new TemplateSource("river", n, h, w, 0f, 100f) },
                new[] { new TemplatePlacement(0, Center, 0f, 0.3f) });
            float3 right = StampRight(t);
            float tanHalf = math.tan(0.3f);
            float3 At(float x) => math.normalize(Center + right * ((x / (n - 1) * 2f - 1f) * tanHalf));
            Assert.That(t.View.River(At(column)), Is.GreaterThan(0.95f));
            Assert.That(t.View.RiverCoverage(At(column)), Is.GreaterThan(0.95f));
            Assert.That(t.View.RiverCoverage(At(column - 3f)), Is.Zero);
            Assert.That(t.View.River(At(column + 0.5f)), Is.InRange(0.3f, 0.7f), "bilinear falloff across one cell");
            Assert.That(t.View.River(At(column - 3f)), Is.EqualTo(0f));
            Assert.That(t.View.River(-Center), Is.EqualTo(0f), "outside every stamp");
            Assert.That(default(TemplateView).River(Center), Is.EqualTo(0f), "default view = no templates");
        }

        [Test]
        public void Rounded_river_bend_preserves_ford_mask_and_carved_height()
        {
            const int n = 33;
            var water = new byte[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
                if (x <= 16 && y <= 16) water[y * n + x] = 2;

            var source = new TemplateSource("bend", n, new ushort[n * n], water, 0f, 100f);
            using PlanetTemplates t = PlanetTemplates.Create(Planet640, new[] { source },
                new[] { new TemplatePlacement(0, Center, 0f, 0.3f) });
            TemplateView view = t.View;
            TemplateStamp stamp = view.Stamp(0);
            float3 At(float x, float y) => math.normalize(Center + (x * stamp.Right + y * stamp.Up) * (stamp.TanHalf / 16f));
            float3 corner = At(0f, 0f);
            float height = view.ApplyWithRiver(corner, 0f, out float coverage);
            Assert.That(view.River(corner), Is.EqualTo(1f).Within(0.001f));
            Assert.That(height, Is.EqualTo(-1.2f).Within(0.001f));
            Assert.That(coverage, Is.InRange(0.4f, 0.55f));
            Assert.That(view.RiverCoverage(corner), Is.EqualTo(coverage).Within(0.0001f));
            Assert.That(view.RiverCoverage(At(-4, 4)), Is.EqualTo(1f).Within(0.001f));
            Assert.That(view.RiverCoverage(At(1, 4)), Is.InRange(0.2f, 0.4f));
            Assert.That(view.RiverCoverage(At(4, 4)), Is.Zero);
            Assert.That(default(TemplateView).RiverCoverage(Center), Is.Zero);
        }

        [Test]
        public void Max_contribution_bounds_the_offset()
        {
            using PlanetTemplates t = Make();
            float3 tangent = PlanetFrame.FromUp(Center).East;
            for (int i = 0; i < 200; i++)
            {
                float3 d = Offset(0.3f * i / 200f, tangent);
                Assert.That(math.abs(t.View.Apply(d, 0f)), Is.LessThanOrEqualTo(t.MaxAbsContribution));
            }
        }

        [Test]
        public void TryGetStamp_reports_the_stamp_and_its_blend_weight()
        {
            using PlanetTemplates t = Make();
            TemplateView v = t.View;
            Assert.That(t.StampIds, Is.EqualTo(new[] { "ramp" }));
            Assert.That(v.TryGetStamp(Center, out int index, out float weight), Is.True);
            Assert.That(index, Is.EqualTo(0));
            Assert.That(weight, Is.EqualTo(1f));

            // Half extent 0.3 rad: the blend band starts at tan(0.3)·0.65 on the gnomonic plane ≈ 0.198 rad.
            float3 north = PlanetFrame.FromUp(Center).North;
            Assert.That(v.TryGetStamp(Offset(0.26f, north), out index, out weight), Is.True);
            Assert.That(index, Is.EqualTo(0));
            Assert.That(weight, Is.GreaterThan(0f).And.LessThan(1f));

            Assert.That(v.TryGetStamp(Offset(0.31f, north), out index, out weight), Is.False);
            Assert.That(index, Is.EqualTo(-1));
            Assert.That(weight, Is.EqualTo(0f));
            Assert.That(default(TemplateView).TryGetStamp(Center, out _, out _), Is.False, "default view = no templates");
        }

        [Test]
        public void TryGetStamp_picks_the_heavier_of_two_overlapping_stamps()
        {
            float3 east = PlanetFrame.FromUp(Center).East;
            float3 other = Offset(0.4f, east);
            using PlanetTemplates t = PlanetTemplates.Create(Planet640, new[] { Ramp() }, new[]
            {
                new TemplatePlacement(0, Center, 0f, 0.3f),
                new TemplatePlacement(0, other, 0f, 0.3f),
            });
            Assert.That(t.View.TryGetStamp(Offset(0.05f, east), out int near, out _), Is.True);
            Assert.That(near, Is.EqualTo(0));
            Assert.That(t.View.TryGetStamp(Offset(0.35f, east), out int far, out _), Is.True);
            Assert.That(far, Is.EqualTo(1));
        }

        [Test]
        public void Placement_rejects_a_half_angle_beyond_the_gnomonic_limit()
        {
            Assert.Throws<ContractException>(() => new TemplatePlacement(0, Center, 0f, 0.7f));
        }

        // The stamp's +x tangent: East at rotation 0 (Q-T5 settled: East is screen-right when facing North).
        private static float3 StampRight(PlanetTemplates t) => PlanetFrame.FromUp(Center).East;
    }
}
