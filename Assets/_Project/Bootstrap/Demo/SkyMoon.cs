using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Unity.Mathematics;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>Which body hangs in this planet's sky (Q-V17).</summary>
    /// <remarks>Pre: none. Post: stable values (the sky shader reads them as a float). Side effects: none.</remarks>
    public enum SkyBody
    {
        /// <summary>No moon: a star-sea planet that rolled none (Q-A39), or no run.</summary>
        None = 0,

        /// <summary>The mother planet's moon, the cradle star (搖籃星): orbits, waxes and wanes.</summary>
        CradleMoon = 1,

        /// <summary>The mother planet seen from the tidally locked cradle star: fixed in its sky, only its phase moves.</summary>
        MotherPlanet = 2,

        /// <summary>A star-sea planet's own grey-brown cratered moons (Q-A39), placed by <see cref="MoonOrbit"/>.</summary>
        RockyMoon = 3,
    }

    /// <summary>One orbiting moon's path and look as seen from its planet (Q-A39).</summary>
    /// <remarks>
    /// REQ: docs/design/weather.md#月亮 (隨機星球的衛星). Pre: built by <see cref="SkyMoon.RockyMoons"/> or
    /// <see cref="SkyMoon.Cradle"/>. Post: immutable; fields within the ranges SkyMoon documents. Side effects: none.
    /// </remarks>
    public readonly struct MoonOrbit
    {
        internal MoonOrbit(float radiusRad, float monthDays, float inclinationRad, float phaseDays, float peakLight, float tint)
        {
            RadiusRad = radiusRad;
            MonthDays = monthDays;
            InclinationRad = inclinationRad;
            PhaseDays = phaseDays;
            PeakLight = peakLight;
            Tint = tint;
        }

        /// <summary>Angular radius in the sky (rad).</summary>
        /// <remarks>Pre: none. Post: &gt; 0 for a built orbit. Side effects: none.</remarks>
        public float RadiusRad { get; }

        /// <summary>Synodic month in planet days.</summary>
        /// <remarks>Pre: none. Post: &gt; 1 for a built orbit. Side effects: none.</remarks>
        public float MonthDays { get; }

        /// <summary>Orbit tilt to the sun's path (rad).</summary>
        /// <remarks>Pre: none. Post: in (0, π/2) for a built orbit. Side effects: none.</remarks>
        public float InclinationRad { get; }

        /// <summary>Days the moon is past full at day 0.</summary>
        /// <remarks>Pre: none. Post: in [0, MonthDays). Side effects: none.</remarks>
        public float PhaseDays { get; }

        /// <summary>Key-light intensity when full and high in the sky.</summary>
        /// <remarks>Pre: none. Post: in (0, SkyMoon.CradleLight] for a built orbit. Side effects: none.</remarks>
        public float PeakLight { get; }

        /// <summary>Surface colour 0 grey … 1 brown; also offsets the crater pattern so two moons differ.</summary>
        /// <remarks>Pre: none. Post: in [0, 1). Side effects: none.</remarks>
        public float Tint { get; }
    }

    /// <summary>
    /// Where the moon (or, from the cradle star, the mother planet) is, how much of it is lit, and how strongly it
    /// lights the night. REQ: docs/design/weather.md#月亮; lobby-meta.md (搖籃星 = 母星球的天然衛星).
    /// </summary>
    /// <remarks>
    /// Pre: the sun circles the +Y pole as AtmosphereDriver and WorldGen.SolarClock place it.
    /// Post: pure functions of (body, time, fixed direction); every client draws the same sky. Presentation only.
    /// Side effects: none.
    /// </remarks>
    public static class SkyMoon
    {
        /// <summary>Synodic month: new moon to new moon, in planet days.</summary>
        /// <remarks>Pre: none. Post: constant &gt; 1. Side effects: none.</remarks>
        public const int MonthDays = 8;

        /// <summary>Tilt of the cradle star's orbit to the sun's path (rad); keeps full moons out of the planet's shadow.</summary>
        /// <remarks>Pre: none. Post: constant in (0, π/2). Side effects: none.</remarks>
        public const float InclinationRad = 0.25f;

        /// <summary>Angular radius of the cradle star in the mother planet's sky (rad, ~5× the real Moon, for a toon sky).</summary>
        /// <remarks>Pre: none. Post: constant &gt; 0. Side effects: none.</remarks>
        public const float CradleRadiusRad = 0.045f;

        /// <summary>Angular radius of the mother planet in the cradle star's sky (rad; R 2560 vs 320 reads ~3× wider).</summary>
        /// <remarks>Pre: none. Post: constant &gt; CradleRadiusRad. Side effects: none.</remarks>
        public const float MotherRadiusRad = 0.13f;

        /// <summary>Light intensity of a full cradle moon high in the sky (the sun at noon is 1.2).</summary>
        /// <remarks>Pre: none. Post: constant in (0, 1). Side effects: none.</remarks>
        public const float CradleLight = 0.34f;

        /// <summary>Light intensity of a full mother planet high in the cradle star's sky (bigger and brighter).</summary>
        /// <remarks>Pre: none. Post: constant in (CradleLight, 1). Side effects: none.</remarks>
        public const float MotherLight = 0.46f;

        /// <summary>Most rocky moons a star-sea planet can have.</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const int MaxRockyMoons = 2;

        // REQ: weather.md#月亮 (隨機星球的衛星) — all 暫定. Rocky moons read smaller than the cradle star (the showpiece
        // moon); their tilt never reaches zero so a full moon never sits in the planet's shadow.
        /// <summary>Smallest rocky-moon angular radius (rad).</summary>
        /// <remarks>Pre: none. Post: constant &gt; 0. Side effects: none.</remarks>
        public const float RockyRadiusMinRad = 0.018f;

        /// <summary>Largest rocky-moon angular radius (rad).</summary>
        /// <remarks>Pre: none. Post: constant in (RockyRadiusMinRad, CradleRadiusRad). Side effects: none.</remarks>
        public const float RockyRadiusMaxRad = 0.04f;

        /// <summary>Shortest rocky-moon synodic month (days).</summary>
        /// <remarks>Pre: none. Post: constant &gt; 1. Side effects: none.</remarks>
        public const float RockyMonthMinDays = 4f;

        /// <summary>Longest rocky-moon synodic month (days).</summary>
        /// <remarks>Pre: none. Post: constant &gt; RockyMonthMinDays. Side effects: none.</remarks>
        public const float RockyMonthMaxDays = 14f;

        /// <summary>Smallest rocky-moon orbit tilt (rad).</summary>
        /// <remarks>Pre: none. Post: constant &gt; 0. Side effects: none.</remarks>
        public const float RockyInclinationMinRad = 0.08f;

        /// <summary>Largest rocky-moon orbit tilt (rad).</summary>
        /// <remarks>Pre: none. Post: constant in (RockyInclinationMinRad, π/2). Side effects: none.</remarks>
        public const float RockyInclinationMaxRad = 0.4f;

        private const ulong MoonStream = 0x6d6f_6f6e_735f_7161ul; // "moons_qa"
        private const float NoMoonShare = 0.3f;
        private const float OneMoonShare = 0.45f;

        /// <summary>The cradle star seen from the mother planet, as an orbit (full at day 0).</summary>
        /// <remarks>Pre: none. Post: MonthDays, InclinationRad, CradleRadiusRad, CradleLight; phase 0. Side effects: none.</remarks>
        public static MoonOrbit Cradle => new MoonOrbit(CradleRadiusRad, MonthDays, InclinationRad, 0f, CradleLight, 0f);

        /// <summary>Rolls the rocky moons of a star-sea planet.</summary>
        /// <remarks>
        /// REQ: weather.md#月亮 (隨機星球的衛星). Pre: none.
        /// Post: same seed → equal orbits on every client (Pcg32 only); Length in [0, MaxRockyMoons]; brightest first;
        ///       RadiusRad, MonthDays and InclinationRad within the Rocky* ranges; PeakLight ∝ disc area, ≤ CradleLight.
        ///       Presentation only: never hashed into RunLayout.
        /// Side effects: allocates the array.
        /// </remarks>
        public static MoonOrbit[] RockyMoons(ulong seed)
        {
            var rng = new Pcg32(seed, MoonStream);
            float countRoll = rng.NextFloat();
            int count = countRoll < NoMoonShare ? 0 : countRoll < NoMoonShare + OneMoonShare ? 1 : 2;
            var moons = new MoonOrbit[count];
            for (int i = 0; i < count; i++)
            {
                float radius = math.lerp(RockyRadiusMinRad, RockyRadiusMaxRad, rng.NextFloat());
                float month = math.lerp(RockyMonthMinDays, RockyMonthMaxDays, rng.NextFloat());
                float tilt = math.lerp(RockyInclinationMinRad, RockyInclinationMaxRad, rng.NextFloat());
                float phase = month * rng.NextFloat();
                if (phase >= month) phase = 0f; // float rounding of month × (just under 1)
                float tint = rng.NextFloat();
                // Reflected light scales with the disc's area: a moon as big as the cradle star would light as much.
                float area = radius / CradleRadiusRad;
                moons[i] = new MoonOrbit(radius, month, tilt, phase, CradleLight * area * area, tint);
            }

            if (count == 2 && moons[1].PeakLight > moons[0].PeakLight) (moons[0], moons[1]) = (moons[1], moons[0]);
            return moons;
        }

        /// <summary>Unit direction from the planet toward an orbiting moon.</summary>
        /// <remarks>
        /// Pre: dayFraction finite; orbit built (MonthDays &gt; 1).
        /// Post: unit vector; full when (dayFraction + PhaseDays) is a whole number of months, new half a month later,
        ///       rising later each day; declination within ±InclinationRad. Side effects: none.
        /// </remarks>
        public static float3 Direction(in MoonOrbit orbit, double dayFraction)
        {
            Contract.Requires(math.isfinite(dayFraction), "time must be finite");
            Contract.Requires(orbit.MonthDays > 1f, "orbit must come from RockyMoons or Cradle");
            return Orbiting(dayFraction, orbit.PhaseDays, orbit.MonthDays, orbit.InclinationRad);
        }

        /// <summary>Intensity of an orbiting moon's key light at a spot.</summary>
        /// <remarks>
        /// Pre: up, toBody, toSun unit. Post: in [0, orbit.PeakLight]; the same dusk and moonrise ramps as the SkyBody
        ///      overload. Side effects: none.
        /// </remarks>
        public static float Light(in MoonOrbit orbit, float3 up, float3 toBody, float3 toSun) =>
            Lit(orbit.PeakLight, up, toBody, toSun);

        /// <summary>Angular radius of <paramref name="body"/> in the sky (rad).</summary>
        /// <remarks>Pre: body defined. Post: 0 for None and RockyMoon (sized per MoonOrbit), else the constant above. Side effects: none.</remarks>
        public static float RadiusRad(SkyBody body) => body switch
        {
            SkyBody.CradleMoon => CradleRadiusRad,
            SkyBody.MotherPlanet => MotherRadiusRad,
            _ => 0f,
        };

        /// <summary>Unit direction from the planet toward <paramref name="body"/>.</summary>
        /// <remarks>
        /// Pre: body is CradleMoon or MotherPlanet; dayFraction finite (time in planet days; the sun's hour angle is 2π·frac(dayFraction));
        ///      fixedDirection unit when body is MotherPlanet (ignored otherwise).
        /// Post: unit vector. CradleMoon: full at day 0, new at MonthDays/2, rising later each day as a real moon does;
        ///       declination swings ±InclinationRad over the month. MotherPlanet: fixedDirection (tidal lock).
        /// Side effects: none.
        /// </remarks>
        public static float3 Direction(SkyBody body, double dayFraction, float3 fixedDirection)
        {
            Contract.Requires(body != SkyBody.None, "no body to place");
            Contract.Requires(math.isfinite(dayFraction), "time must be finite");
            if (body == SkyBody.MotherPlanet)
            {
                Contract.Requires(math.abs(math.lengthsq(fixedDirection) - 1f) < 1e-3f, "fixed direction must be unit");
                return fixedDirection;
            }

            Contract.Requires(body != SkyBody.RockyMoon, "rocky moons are placed by their MoonOrbit");
            return Orbiting(dayFraction, 0.0, MonthDays, InclinationRad);
        }

        private static float3 Orbiting(double dayFraction, double phaseDays, double monthDays, float inclination)
        {
            double sun = (dayFraction - math.floor(dayFraction)) * 2.0 * math.PI_DBL;
            double month = (dayFraction + phaseDays) / monthDays;
            double elongation = math.PI_DBL + (month - math.floor(month)) * 2.0 * math.PI_DBL;
            // Behind the sun by its elongation: the hour angle grows slower than the sun's, so it rises later daily.
            double hour = sun - elongation;
            float dec = inclination * (float)math.cos(elongation);
            return new float3(math.cos(dec) * (float)math.cos(hour), math.sin(dec), math.cos(dec) * (float)math.sin(hour));
        }

        /// <summary>Lit share of the disc seen from the planet, 0 (new) … 1 (full).</summary>
        /// <remarks>Pre: both unit. Post: in [0, 1]. Side effects: none.</remarks>
        public static float LitFraction(float3 toBody, float3 toSun) => math.saturate(0.5f * (1f - math.dot(toBody, toSun)));

        /// <summary>Intensity of the moonlight key light at a spot.</summary>
        /// <remarks>
        /// Pre: body defined and not RockyMoon; up, toBody, toSun unit.
        /// Post: in [0, MotherLight]; 0 for None, while the sun is up (sin elevation ≥ −0.075, where the sun's own light
        ///       reaches 0) or the body is below the horizon; ramps in over dusk and over moonrise so the swap from the
        ///       sun never pops. Scales with LitFraction.
        /// Side effects: none.
        /// </remarks>
        public static float Light(SkyBody body, float3 up, float3 toBody, float3 toSun)
        {
            if (body == SkyBody.None) return 0f;
            Contract.Requires(body != SkyBody.RockyMoon, "rocky moons light by their MoonOrbit");
            return Lit(body == SkyBody.MotherPlanet ? MotherLight : CradleLight, up, toBody, toSun);
        }

        private static float Lit(float peak, float3 up, float3 toBody, float3 toSun)
        {
            float night = math.saturate((-math.dot(up, toSun) - 0.075f) / 0.12f);
            float risen = math.saturate(math.dot(up, toBody) * 6f);
            return peak * LitFraction(toBody, toSun) * night * risen;
        }

        /// <summary>The fixed sky direction of the mother planet over the cradle star's home spot.</summary>
        /// <remarks>
        /// Pre: home and pole unit. Post: unit; 35° from home's zenith toward local east (toward the pole if home is on
        ///      it), so the planet hangs well above the beginner village's horizon. Side effects: none.
        /// </remarks>
        public static float3 MotherDirection(float3 home, float3 pole)
        {
            Contract.Requires(math.abs(math.lengthsq(home) - 1f) < 1e-3f && math.abs(math.lengthsq(pole) - 1f) < 1e-3f,
                "home and pole must be unit");
            float3 east = math.cross(pole, home);
            east = math.lengthsq(east) < 1e-6f ? math.normalize(math.cross(home, new float3(1f, 0f, 0f))) : math.normalize(east);
            return math.normalize(home * math.cos(math.radians(35f)) + east * math.sin(math.radians(35f)));
        }
    }
}
