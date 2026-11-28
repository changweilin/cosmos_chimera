using Cosmimera.Core.Contracts;
using Unity.Mathematics;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>Which body hangs in this planet's sky (Q-V17).</summary>
    /// <remarks>Pre: none. Post: stable values (the sky shader reads them as a float). Side effects: none.</remarks>
    public enum SkyBody
    {
        /// <summary>No moon: star-sea planets (Q-A39 pending).</summary>
        None = 0,

        /// <summary>The mother planet's moon, the cradle star (搖籃星): orbits, waxes and wanes.</summary>
        CradleMoon = 1,

        /// <summary>The mother planet seen from the tidally locked cradle star: fixed in its sky, only its phase moves.</summary>
        MotherPlanet = 2,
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

        /// <summary>Angular radius of <paramref name="body"/> in the sky (rad).</summary>
        /// <remarks>Pre: body defined. Post: 0 for None, else the constant above. Side effects: none.</remarks>
        public static float RadiusRad(SkyBody body) => body switch
        {
            SkyBody.CradleMoon => CradleRadiusRad,
            SkyBody.MotherPlanet => MotherRadiusRad,
            _ => 0f,
        };

        /// <summary>Unit direction from the planet toward <paramref name="body"/>.</summary>
        /// <remarks>
        /// Pre: body != None; dayFraction finite (time in planet days; the sun's hour angle is 2π·frac(dayFraction));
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

            double sun = (dayFraction - math.floor(dayFraction)) * 2.0 * math.PI_DBL;
            double month = dayFraction / MonthDays;
            double elongation = math.PI_DBL + (month - math.floor(month)) * 2.0 * math.PI_DBL;
            // Behind the sun by its elongation: the hour angle grows slower than the sun's, so it rises later daily.
            double hour = sun - elongation;
            float dec = InclinationRad * (float)math.cos(elongation);
            return new float3(math.cos(dec) * (float)math.cos(hour), math.sin(dec), math.cos(dec) * (float)math.sin(hour));
        }

        /// <summary>Lit share of the disc seen from the planet, 0 (new) … 1 (full).</summary>
        /// <remarks>Pre: both unit. Post: in [0, 1]. Side effects: none.</remarks>
        public static float LitFraction(float3 toBody, float3 toSun) => math.saturate(0.5f * (1f - math.dot(toBody, toSun)));

        /// <summary>Intensity of the moonlight key light at a spot.</summary>
        /// <remarks>
        /// Pre: body defined; up, toBody, toSun unit.
        /// Post: in [0, MotherLight]; 0 for None, while the sun is up (sin elevation ≥ −0.075, where the sun's own light
        ///       reaches 0) or the body is below the horizon; ramps in over dusk and over moonrise so the swap from the
        ///       sun never pops. Scales with LitFraction.
        /// Side effects: none.
        /// </remarks>
        public static float Light(SkyBody body, float3 up, float3 toBody, float3 toSun)
        {
            if (body == SkyBody.None) return 0f;
            float peak = body == SkyBody.MotherPlanet ? MotherLight : CradleLight;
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
