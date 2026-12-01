using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.Core.Contracts;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;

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

        // REQ: docs/design/weather.md#月亮 (隨機星球的衛星, Q-A39).
        private const string MoonSnapshot = "_Project/Bootstrap/Tests/Snapshots/sky-moons-v1.txt";
        private const int MoonSeeds = 300;

        private static ulong MoonSeed(int i) => (ulong)(i * 7919 + 13);

        [Test]
        public void Rocky_moons_are_zero_to_two_brightest_first_and_within_range()
        {
            var counts = new int[SkyMoon.MaxRockyMoons + 1];
            for (int i = 0; i < MoonSeeds; i++)
            {
                MoonOrbit[] moons = SkyMoon.RockyMoons(MoonSeed(i));
                Assert.That(moons.Length, Is.InRange(0, SkyMoon.MaxRockyMoons));
                counts[moons.Length]++;
                foreach (MoonOrbit m in moons)
                {
                    Assert.That(m.RadiusRad, Is.InRange(SkyMoon.RockyRadiusMinRad, SkyMoon.RockyRadiusMaxRad));
                    Assert.That(m.MonthDays, Is.InRange(SkyMoon.RockyMonthMinDays, SkyMoon.RockyMonthMaxDays));
                    Assert.That(m.InclinationRad, Is.InRange(SkyMoon.RockyInclinationMinRad, SkyMoon.RockyInclinationMaxRad));
                    Assert.That(m.PhaseDays, Is.GreaterThanOrEqualTo(0f).And.LessThan(m.MonthDays));
                    Assert.That(m.PeakLight, Is.GreaterThan(0f).And.LessThanOrEqualTo(SkyMoon.CradleLight));
                    Assert.That(m.Tint, Is.GreaterThanOrEqualTo(0f).And.LessThan(1f));
                }

                if (moons.Length == 2) Assert.That(moons[0].PeakLight, Is.GreaterThanOrEqualTo(moons[1].PeakLight));
            }

            foreach (int c in counts) Assert.That(c, Is.GreaterThan(MoonSeeds / 10), "every count from 0 to 2 occurs");
        }

        [Test]
        public void Rocky_moons_are_the_same_for_the_same_seed()
        {
            MoonOrbit[] a = SkyMoon.RockyMoons(424242UL);
            MoonOrbit[] b = SkyMoon.RockyMoons(424242UL);
            Assert.That(b, Is.EqualTo(a));
        }

        [Test]
        public void An_orbiting_moon_is_full_at_its_phase_and_tilts_within_its_inclination()
        {
            MoonOrbit moon = default;
            for (int i = 0; i < MoonSeeds; i++)
            {
                MoonOrbit[] moons = SkyMoon.RockyMoons(MoonSeed(i));
                if (moons.Length == 0) continue;
                moon = moons[0];
                break;
            }

            Assert.That(moon.MonthDays, Is.GreaterThan(1f));
            double full = moon.MonthDays - moon.PhaseDays + 0.3;
            Assert.That(SkyMoon.LitFraction(SkyMoon.Direction(moon, full), Sun(full)), Is.GreaterThan(0.95f));
            double newMoon = full + moon.MonthDays / 2.0;
            Assert.That(SkyMoon.LitFraction(SkyMoon.Direction(moon, newMoon), Sun(newMoon)), Is.LessThan(0.05f));
            for (double d = 0; d < 2 * moon.MonthDays; d += 0.173)
            {
                float3 m = SkyMoon.Direction(moon, d);
                Assert.That(math.length(m), Is.EqualTo(1f).Within(1e-4f));
                Assert.That(math.abs(m.y), Is.LessThanOrEqualTo(math.sin(moon.InclinationRad) + 1e-4f));
            }

            var up = new float3(1f, 0f, 0f);
            var high = math.normalize(new float3(1f, 0.1f, 0.2f));
            Assert.That(SkyMoon.Light(moon, up, high, new float3(-1f, 0f, 0f)), Is.EqualTo(moon.PeakLight).Within(0.02f));
            Assert.That(SkyMoon.Light(moon, up, high, up), Is.EqualTo(0f), "no moonlight by day");
        }

        [Test]
        public void The_cradle_orbit_matches_the_cradle_moon()
        {
            for (double d = 0; d < 2 * SkyMoon.MonthDays; d += 0.29)
            {
                float3 a = SkyMoon.Direction(SkyBody.CradleMoon, d, default);
                float3 b = SkyMoon.Direction(SkyMoon.Cradle, d);
                Assert.That(math.distance(a, b), Is.LessThan(1e-6f));
            }

            Assert.That(SkyMoon.Cradle.PeakLight, Is.EqualTo(SkyMoon.CradleLight));
        }

        [Test]
        public void Rocky_moons_check_their_inputs()
        {
            Assert.Throws<ContractException>(() => SkyMoon.Direction(SkyBody.RockyMoon, 0, default));
            Assert.Throws<ContractException>(() => SkyMoon.Light(SkyBody.RockyMoon, new float3(1f, 0f, 0f), new float3(1f, 0f, 0f), new float3(-1f, 0f, 0f)));
            Assert.Throws<ContractException>(() => SkyMoon.Direction(default(MoonOrbit), 0));
            Assert.Throws<ContractException>(() => SkyMoon.Direction(SkyMoon.Cradle, double.PositiveInfinity));
            Assert.That(SkyMoon.RadiusRad(SkyBody.RockyMoon), Is.EqualTo(0f));
        }

        [Test]
        public void Rocky_moons_match_the_snapshot()
        {
            var actual = new List<string>();
            for (int i = 0; i < MoonSeeds; i++) actual.Add(MoonLine(MoonSeed(i)));
            string path = Path.Combine(Application.dataPath, MoonSnapshot);
            if (!File.Exists(path))
            {
                string dump = Path.Combine(Application.dataPath, "../Logs/sky-moons-v1.actual.txt");
                File.WriteAllLines(dump, actual);
                Assert.Fail($"snapshot missing; actual written to {dump}");
            }

            Assert.That(actual, Is.EqualTo(File.ReadAllLines(path)));
        }

        // Quantised so the snapshot pins the stream order without depending on float formatting.
        private static string MoonLine(ulong seed)
        {
            static string Q(float v, float scale) => Mathf.RoundToInt(v * scale).ToString(CultureInfo.InvariantCulture);
            var parts = new List<string> { seed.ToString(CultureInfo.InvariantCulture) };
            foreach (MoonOrbit m in SkyMoon.RockyMoons(seed))
            {
                parts.Add(string.Join(";", Q(m.RadiusRad, 10000f), Q(m.MonthDays, 1000f), Q(m.InclinationRad, 1000f),
                    Q(m.PhaseDays, 1000f), Q(m.PeakLight, 1000f), Q(m.Tint, 1000f)));
            }

            return string.Join(",", parts);
        }
    }
}
