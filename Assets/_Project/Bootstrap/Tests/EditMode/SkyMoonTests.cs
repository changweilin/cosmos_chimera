using Cosmimera.Bootstrap.Demo;
using Cosmimera.Core.Contracts;
using NUnit.Framework;
using Unity.Mathematics;

namespace Cosmimera.Bootstrap.Tests
{
    public sealed class SkyMoonTests
    {
        private static float3 Sun(double days)
        {
            double a = (days - math.floor(days)) * 2.0 * math.PI_DBL;
            return new float3((float)math.cos(a), 0f, (float)math.sin(a));
        }

        [Test]
        public void The_cradle_moon_is_full_at_day_zero_and_new_half_a_month_later()
        {
            float3 full = SkyMoon.Direction(SkyBody.CradleMoon, 0.3, default);
            Assert.That(SkyMoon.LitFraction(full, Sun(0.3)), Is.GreaterThan(0.95f));
            double newMoon = 0.3 + SkyMoon.MonthDays / 2.0;
            Assert.That(SkyMoon.LitFraction(SkyMoon.Direction(SkyBody.CradleMoon, newMoon, default), Sun(newMoon)),
                Is.LessThan(0.05f));
        }

        [Test]
        public void The_cradle_moon_rises_later_each_day_and_stays_within_its_inclination()
        {
            for (double d = 0; d < 2 * SkyMoon.MonthDays; d += 0.137)
            {
                float3 m = SkyMoon.Direction(SkyBody.CradleMoon, d, default);
                Assert.That(math.length(m), Is.EqualTo(1f).Within(1e-4f));
                Assert.That(math.abs(m.y), Is.LessThanOrEqualTo(math.sin(SkyMoon.InclinationRad) + 1e-4f));
            }

            // One day later the sun is back where it was but the moon has fallen behind by 1/MonthDays of a turn.
            float3 a = SkyMoon.Direction(SkyBody.CradleMoon, 1.25, default);
            float3 b = SkyMoon.Direction(SkyBody.CradleMoon, 2.25, default);
            float lag = math.atan2(a.z, a.x) - math.atan2(b.z, b.x);
            lag = math.fmod(lag + 4f * math.PI, 2f * math.PI);
            Assert.That(lag, Is.EqualTo(2f * math.PI / SkyMoon.MonthDays).Within(1e-3f));
        }

        [Test]
        public void The_mother_planet_stays_fixed_and_only_its_phase_moves()
        {
            float3 home = math.normalize(new float3(0.3f, 0.2f, 0.9f));
            float3 m = SkyMoon.MotherDirection(home, new float3(0f, 1f, 0f));
            Assert.That(math.degrees(math.acos(math.dot(m, home))), Is.EqualTo(35f).Within(0.01f));
            Assert.That(SkyMoon.Direction(SkyBody.MotherPlanet, 0.1, m), Is.EqualTo(m));
            Assert.That(SkyMoon.Direction(SkyBody.MotherPlanet, 5.7, m), Is.EqualTo(m));
            float3 polar = SkyMoon.MotherDirection(new float3(0f, 1f, 0f), new float3(0f, 1f, 0f));
            Assert.That(math.length(polar), Is.EqualTo(1f).Within(1e-4f), "home on the pole still gets a direction");
        }

        [Test]
        public void Moonlight_is_zero_by_day_below_the_horizon_and_for_no_body()
        {
            var up = new float3(1f, 0f, 0f);
            var high = math.normalize(new float3(1f, 0.1f, 0.2f));
            var night = new float3(-1f, 0f, 0f);
            Assert.That(SkyMoon.Light(SkyBody.CradleMoon, up, high, night), Is.EqualTo(SkyMoon.CradleLight).Within(0.02f));
            Assert.That(SkyMoon.Light(SkyBody.MotherPlanet, up, high, night), Is.EqualTo(SkyMoon.MotherLight).Within(0.03f));
            Assert.That(SkyMoon.Light(SkyBody.CradleMoon, up, high, math.normalize(new float3(-0.05f, 0f, 1f))), Is.EqualTo(0f),
                "sun barely set: its own light has not reached zero yet");
            Assert.That(SkyMoon.Light(SkyBody.CradleMoon, up, -high, night), Is.EqualTo(0f));
            Assert.That(SkyMoon.Light(SkyBody.None, up, high, night), Is.EqualTo(0f));
            Assert.That(SkyMoon.MotherLight, Is.GreaterThan(SkyMoon.CradleLight));
            Assert.That(SkyMoon.RadiusRad(SkyBody.MotherPlanet), Is.GreaterThan(SkyMoon.RadiusRad(SkyBody.CradleMoon)));
            Assert.That(SkyMoon.RadiusRad(SkyBody.None), Is.EqualTo(0f));
        }

        [Test]
        public void Sky_moon_checks_its_inputs()
        {
            Assert.Throws<ContractException>(() => SkyMoon.Direction(SkyBody.None, 0, default));
            Assert.Throws<ContractException>(() => SkyMoon.Direction(SkyBody.CradleMoon, double.NaN, default));
            Assert.Throws<ContractException>(() => SkyMoon.Direction(SkyBody.MotherPlanet, 0, new float3(0f, 2f, 0f)));
            Assert.Throws<ContractException>(() => SkyMoon.MotherDirection(float3.zero, new float3(0f, 1f, 0f)));
        }
    }
}
