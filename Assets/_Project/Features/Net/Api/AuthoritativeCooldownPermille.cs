using System;
using Cosmimera.Core.Contracts;

namespace Cosmimera.Net.Api
{
    /// <summary>
    /// Pure integer permille arithmetic for authoritative dodge-roll cooldowns and stealth movement speed (P6-07, D0-U1-O2, P3-12-O2).
    /// </summary>
    /// <remarks>
    /// Pre: all inputs must satisfy per-method integer bounds.
    /// Post: deterministic integer results with zero floating-point drift across CPU architectures and runtimes.
    /// Side effects: none.
    /// </remarks>
    public static class AuthoritativeCooldownPermille
    {
        /// <summary>Neutral 1.0x cooldown multiplier in permille (1000 = 1.0x).</summary>
        /// <remarks>Pre: none. Post: constant == 1000. Side effects: none.</remarks>
        public const int BasePermille = 1000;

        /// <summary>Minimum permitted cooldown multiplier in permille (100 = 0.10x).</summary>
        /// <remarks>Pre: none. Post: constant == 100. Side effects: none.</remarks>
        public const int MinMultiplierPermille = 100;

        /// <summary>Maximum permitted cooldown multiplier in permille (10000 = 10.0x).</summary>
        /// <remarks>Pre: none. Post: constant == 10000. Side effects: none.</remarks>
        public const int MaxMultiplierPermille = 10000;

        /// <summary>Default authoritative stealth concealment speed threshold in millimetres per second (2500 = 2.500 m/s).</summary>
        /// <remarks>Pre: none. Post: constant == 2500. Side effects: none.</remarks>
        public const int DefaultStealthSpeedThresholdMmPerSec = 2500;

        /// <summary>Clamps a cooldown multiplier in permille to the authoritative bounds [<see cref="MinMultiplierPermille"/>, <see cref="MaxMultiplierPermille"/>].</summary>
        /// <remarks>
        /// Pre: none (any int accepted).
        /// Post: return value is in [MinMultiplierPermille, MaxMultiplierPermille].
        /// Side effects: none.
        /// </remarks>
        public static int ClampMultiplierPermille(int multiplierPermille)
        {
            if (multiplierPermille < MinMultiplierPermille)
            {
                return MinMultiplierPermille;
            }

            if (multiplierPermille > MaxMultiplierPermille)
            {
                return MaxMultiplierPermille;
            }

            return multiplierPermille;
        }

        /// <summary>
        /// Computes the authoritative effective cooldown duration in integer ticks by scaling <paramref name="baseCooldownTicks"/>
        /// by <paramref name="multiplierPermille"/> (1000 = 1.0x) using 64-bit half-up integer rounding.
        /// </summary>
        /// <remarks>
        /// Pre: baseCooldownTicks &gt;= 0; multiplierPermille in [MinMultiplierPermille, MaxMultiplierPermille].
        /// Post: returns 0 when baseCooldownTicks == 0; otherwise returns max(1, (baseCooldownTicks * multiplierPermille + 500) / 1000) clamped to int.MaxValue.
        /// Side effects: none.
        /// </remarks>
        public static int ComputeEffectiveCooldownTicks(int baseCooldownTicks, int multiplierPermille)
        {
            Contract.Requires(baseCooldownTicks >= 0, "baseCooldownTicks must be >= 0");
            Contract.Requires(
                multiplierPermille >= MinMultiplierPermille && multiplierPermille <= MaxMultiplierPermille,
                "multiplierPermille must be in [MinMultiplierPermille, MaxMultiplierPermille]");

            if (baseCooldownTicks == 0)
            {
                return 0;
            }

            long scaled = ((long)baseCooldownTicks * multiplierPermille + (BasePermille / 2)) / BasePermille;
            if (scaled < 1L)
            {
                scaled = 1L;
            }

            if (scaled > int.MaxValue)
            {
                scaled = int.MaxValue;
            }

            int result = (int)scaled;
            Contract.Ensures(result >= 1, "positive baseCooldownTicks must yield at least 1 effective tick");
            return result;
        }

        /// <summary>
        /// Composes two multiplicative permille modifiers into a single clamped permille multiplier using 64-bit half-up integer rounding.
        /// </summary>
        /// <remarks>
        /// Pre: firstPermille &gt; 0; secondPermille &gt; 0.
        /// Post: returns ClampMultiplierPermille((firstPermille * secondPermille + 500) / 1000).
        /// Side effects: none.
        /// </remarks>
        public static int ComposeMultipliersPermille(int firstPermille, int secondPermille)
        {
            Contract.Requires(firstPermille > 0, "firstPermille must be > 0");
            Contract.Requires(secondPermille > 0, "secondPermille must be > 0");

            long combined = ((long)firstPermille * secondPermille + (BasePermille / 2)) / BasePermille;
            if (combined > MaxMultiplierPermille)
            {
                return MaxMultiplierPermille;
            }

            if (combined < MinMultiplierPermille)
            {
                return MinMultiplierPermille;
            }

            return (int)combined;
        }

        /// <summary>Advances a remaining cooldown tick counter by <paramref name="elapsedTicks"/> without underflowing below zero.</summary>
        /// <remarks>
        /// Pre: remainingTicks &gt;= 0; elapsedTicks &gt;= 0.
        /// Post: returns max(0, remainingTicks - elapsedTicks).
        /// Side effects: none.
        /// </remarks>
        public static int AdvanceCooldownTicks(int remainingTicks, int elapsedTicks)
        {
            Contract.Requires(remainingTicks >= 0, "remainingTicks must be >= 0");
            Contract.Requires(elapsedTicks >= 0, "elapsedTicks must be >= 0");

            if (elapsedTicks >= remainingTicks)
            {
                return 0;
            }

            return remainingTicks - elapsedTicks;
        }

        /// <summary>
        /// Evaluates authoritative stealth concealment strictly from integer speed and threshold in millimetres per second (P3-12-O2).
        /// </summary>
        /// <remarks>
        /// Pre: authoritativeSpeedMmPerSec &gt;= 0; thresholdMmPerSec &gt;= 0.
        /// Post: returns true iff authoritativeSpeedMmPerSec &lt;= thresholdMmPerSec.
        /// Side effects: none.
        /// </remarks>
        public static bool IsStealthConcealed(int authoritativeSpeedMmPerSec, int thresholdMmPerSec)
        {
            Contract.Requires(authoritativeSpeedMmPerSec >= 0, "authoritativeSpeedMmPerSec must be >= 0");
            Contract.Requires(thresholdMmPerSec >= 0, "thresholdMmPerSec must be >= 0");
            return authoritativeSpeedMmPerSec <= thresholdMmPerSec;
        }
    }
}
