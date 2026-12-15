using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Unity.Mathematics;

namespace Cosmimera.WorldGen
{
    /// <summary>The season a planet is in for a whole run.</summary>
    /// <remarks>Pre: none. Post: stable values (saved runs and peers compare them). Side effects: none.</remarks>
    public enum Season
    {
        /// <summary>春：新綠與開花。</summary>
        Spring = 0,

        /// <summary>夏：深綠。 The look every palette was authored in.</summary>
        Summer = 1,

        /// <summary>秋：紅葉／黃葉。</summary>
        Autumn = 2,

        /// <summary>冬：落葉枯枝、積雪覆蓋樹冠與岩石。</summary>
        Winter = 3,
    }

    /// <summary>
    /// Draws a planet's season. REQ: docs/design/planet-world.md#季節 (Q-W16: 每顆星球由 seed 抽一個季節，整場不變).
    /// </summary>
    /// <remarks>Pre: none. Post: pure and deterministic. Side effects: none.</remarks>
    public static class Seasons
    {
        /// <summary>Number of <see cref="Season"/> values.</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const int Count = 4;

        /// <summary>The season of the planet generated from <paramref name="seed"/>.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: a defined <see cref="Season"/>; the same seed gives the same season on every client; the four seasons
        ///       are equally likely over seeds (機率暫定, Q-W19).
        /// Side effects: none.
        /// </remarks>
        public static Season For(ulong seed)
        {
            // Own stream (Y for year): drawing the season never shifts any other generator's sequence.
            var rng = new Pcg32(seed, 'Y');
            return (Season)rng.NextUInt(Count);
        }

        /// <summary>The season of a planet for rules (weather), or null on planets that have no seasons.</summary>
        /// <remarks>
        /// REQ: planet-world.md#季節 — only planets with vegetation (verdant, storm, twilight, mineral, ocean, gale,
        /// radiant) have seasons.
        /// Pre: planetTypeId may be null. Post: For(seed) on those seven types, else null. Side effects: none.
        /// </remarks>
        public static Season? ForPlanet(ulong seed, string planetTypeId) =>
            planetTypeId is "verdant_planet" or "storm_planet" or "twilight_planet" or "mineral_planet" or "ocean_planet"
                or "gale_planet" or "radiant_planet"
                ? For(seed) : (Season?)null;

        /// <summary>Minimum |y| (sin latitude) where winter ground snow accumulates on temperate/polar bands (P3-26).</summary>
        /// <remarks>Pre: none. Post: constant == 0.35f. Side effects: none.</remarks>
        public const float WinterSnowLatitudeThreshold = 0.35f;

        /// <summary>Player ground walk speed multiplier on winter snow cover (P3-26, planet-world.md#季節).</summary>
        /// <remarks>Pre: none. Post: constant == 0.90f. Side effects: none.</remarks>
        public const float WinterSnowMoveSpeedMultiplier = 0.90f;

        /// <summary>Player ground sprint speed multiplier on winter snow cover (P3-26, planet-world.md#季節).</summary>
        /// <remarks>Pre: none. Post: constant == 0.90f. Side effects: none.</remarks>
        public const float WinterSnowSprintSpeedMultiplier = 0.90f;

        /// <summary>Player roll cooldown increase percentage (+10% == 1.10x) on winter snow cover (P3-26).</summary>
        /// <remarks>Pre: none. Post: constant == 10. Side effects: none.</remarks>
        public const int WinterSnowRollCooldownModPercent = 10;

        /// <summary>Whether <paramref name="unitDirection"/> has winter seasonal ground snow cover (P3-26).</summary>
        /// <remarks>
        /// REQ: docs/design/planet-world.md#季節 — winter snow covers temperate (|y| in [0.35, 0.70]) and polar (|y| &gt; 0.70)
        /// bands; tropical (|y| &lt; 0.35) remains snow-free; ice_crystal_planet is snow-covered globally when in winter.
        /// Pre: unitDirection is finite and non-zero.
        /// Post: true iff season == Season.Winter and (planetTypeId == "ice_crystal_planet" or |normalize(unitDirection).y| &gt;= 0.35).
        /// Side effects: none.
        /// </remarks>
        public static bool IsWinterGroundSnowCovered(Season? season, string planetTypeId, float3 unitDirection)
        {
            Contract.Requires(math.all(math.isfinite(unitDirection)) && math.lengthsq(unitDirection) > 1e-6f,
                "unitDirection must be finite and non-zero");
            if (season != Season.Winter)
            {
                return false;
            }

            if (planetTypeId == "ice_crystal_planet")
            {
                return true;
            }

            return math.abs(math.normalize(unitDirection).y) >= WinterSnowLatitudeThreshold;
        }

        /// <summary>Computes player movement and roll cooldown modifiers from winter seasonal ground snow (P3-26).</summary>
        /// <remarks>
        /// REQ: docs/design/planet-world.md#季節 — 0.90x walk, 0.90x sprint, +10% roll cooldown; immune with immune_ice_cap or weather_ward.
        /// Pre: unitDirection is finite and non-zero.
        /// Post: moveSpeedMultiplier and sprintSpeedMultiplier in (0, 1]; rollCooldownModPercent &gt;= 0.
        /// Side effects: none.
        /// </remarks>
        public static void EvaluateWinterSnowModifiers(
            Season? season,
            string planetTypeId,
            float3 unitDirection,
            bool hasImmuneIceCap,
            bool hasWeatherWard,
            out float moveSpeedMultiplier,
            out float sprintSpeedMultiplier,
            out int rollCooldownModPercent)
        {
            if (hasImmuneIceCap || hasWeatherWard || !IsWinterGroundSnowCovered(season, planetTypeId, unitDirection))
            {
                moveSpeedMultiplier = 1f;
                sprintSpeedMultiplier = 1f;
                rollCooldownModPercent = 0;
                return;
            }

            moveSpeedMultiplier = WinterSnowMoveSpeedMultiplier;
            sprintSpeedMultiplier = WinterSnowSprintSpeedMultiplier;
            rollCooldownModPercent = WinterSnowRollCooldownModPercent;
        }
    }
}
