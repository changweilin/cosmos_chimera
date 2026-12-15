using System;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using Cosmimera.WorldGen;

namespace Cosmimera.Combat
{
    /// <summary>
    /// Deterministic player oxygen tank and hypoxia timer for underwater exploration (P3-23).
    /// REQ: docs/design/underwater.md#2.
    /// </summary>
    /// <remarks>
    /// Pure integer-millisecond state machine. Base capacity 90 s; Dive halves drain (0.5x = 180 s);
    /// ImmuneDeepSea grants infinite oxygen; surface (&lt;= 1 m), DeepSeaCity bubble dome, or DeepSeaVent bubble
    /// column recovers at 30 s/s. Hypoxia ticks every 1000 ms at 0 oxygen.
    /// Pre: constructed with maxOxygenMs &gt;= 1000.
    /// Post: OxygenMs stays within [0, MaxOxygenMs] and hypoxia accumulates deterministically in ms.
    /// Side effects: mutates internal oxygen and hypoxia timers on step/reset calls.
    /// </remarks>
    public sealed class PlayerOxygen
    {
        private int _oxygenMs;
        private int _hypoxiaAccumMs;

        /// <summary>Creates a full oxygen tank.</summary>
        /// <remarks>Pre: maxOxygenMs &gt;= 1000. Post: OxygenMs == MaxOxygenMs; !IsHypoxic. Side effects: none.</remarks>
        public PlayerOxygen(int maxOxygenMs = UnderwaterRules.BaseMaxOxygenMs)
        {
            Contract.Requires(maxOxygenMs >= 1000, "maxOxygenMs must be >= 1000");
            MaxOxygenMs = maxOxygenMs;
            _oxygenMs = maxOxygenMs;
        }

        /// <summary>Maximum oxygen capacity in ms.</summary>
        /// <remarks>Pre: none. Post: &gt;= 1000. Side effects: none.</remarks>
        public int MaxOxygenMs { get; }

        /// <summary>Current remaining oxygen in ms.</summary>
        /// <remarks>Pre: none. Post: in [0, MaxOxygenMs]. Side effects: none.</remarks>
        public int OxygenMs => _oxygenMs;

        /// <summary>Normalized remaining oxygen in [0, 1].</summary>
        /// <remarks>Pre: none. Post: in [0, 1]. Side effects: none.</remarks>
        public float Ratio => _oxygenMs / (float)MaxOxygenMs;

        /// <summary>True when party holds <c>immune_deep_sea</c> (infinite oxygen).</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool IsInfinite { get; private set; }

        /// <summary>True when player is deeper than 1 m underwater.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool IsSubmerged { get; private set; }

        /// <summary>True when submerged, not infinite, not in a safe bubble, and oxygen has reached 0.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool IsHypoxic { get; private set; }

        /// <summary>True when HUD should flash low-oxygen warning (submerged, not infinite, ratio &lt; 25%).</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool IsLowWarning => IsSubmerged && !IsInfinite &&
            (long)_oxygenMs * 1000L < (long)MaxOxygenMs * UnderwaterRules.LowOxygenWarningPermille;

        /// <summary>True when HUD should display the circular oxygen gauge (submerged and not infinite).</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool ShouldShowHud => IsSubmerged && !IsInfinite;

        /// <summary>
        /// Advances oxygen state by <paramref name="dtMs"/> and returns the number of 1-second hypoxia damage ticks due.
        /// </summary>
        /// <remarks>
        /// Pre: dtMs &gt;= 0; waterDepthM finite.
        /// Post: OxygenMs clamped to [0, MaxOxygenMs]; returns &gt;= 0 hypoxia ticks (0 whenever not hypoxic).
        /// Side effects: updates OxygenMs, flags, and hypoxia accumulator.
        /// </remarks>
        public int Step(int dtMs, float waterDepthM, bool hasDive, bool hasImmuneDeepSea, bool inSafeBubble)
        {
            Contract.Requires(dtMs >= 0, "dtMs must be >= 0");
            IsSubmerged = waterDepthM > UnderwaterRules.SubmergedDepthThresholdM;
            IsInfinite = hasImmuneDeepSea;

            if (hasImmuneDeepSea)
            {
                _oxygenMs = MaxOxygenMs;
                _hypoxiaAccumMs = 0;
                IsHypoxic = false;
                return 0;
            }

            if (!IsSubmerged || inSafeBubble)
            {
                // Recover at 30 s/s (30 ms of oxygen per 1 ms elapsed).
                long gain = ((long)dtMs * UnderwaterRules.RecoveryMsPerSec) / 1000L;
                _oxygenMs = (int)Math.Min(MaxOxygenMs, _oxygenMs + gain);
                _hypoxiaAccumMs = 0;
                IsHypoxic = false;
                return 0;
            }

            int drainPermille = hasDive ? UnderwaterRules.DiveDrainPermille : 1000;
            int drainMs = (int)(((long)dtMs * drainPermille + 500L) / 1000L);
            if (_oxygenMs > drainMs)
            {
                _oxygenMs -= drainMs;
                _hypoxiaAccumMs = 0;
                IsHypoxic = false;
                return 0;
            }

            // Reached 0 oxygen: carry leftover ms into hypoxia accumulator.
            int overflowMs = dtMs;
            if (_oxygenMs > 0 && drainPermille > 0)
            {
                int timeToEmptyMs = (int)(((long)_oxygenMs * 1000L) / drainPermille);
                overflowMs = Math.Max(0, dtMs - timeToEmptyMs);
            }

            _oxygenMs = 0;
            IsHypoxic = true;
            _hypoxiaAccumMs += overflowMs;
            int ticks = _hypoxiaAccumMs / 1000;
            _hypoxiaAccumMs %= 1000;
            return ticks;
        }

        /// <summary>Refills oxygen to full (e.g., on revive or teleport).</summary>
        /// <remarks>Pre: none. Post: OxygenMs == MaxOxygenMs; !IsHypoxic. Side effects: resets state.</remarks>
        public void Refill()
        {
            _oxygenMs = MaxOxygenMs;
            _hypoxiaAccumMs = 0;
            IsHypoxic = false;
        }
    }

    /// <summary>
    /// Pure rules for underwater combat modifiers and creature aquatic eligibility (P3-23).
    /// REQ: docs/design/underwater.md#4.
    /// </summary>
    /// <remarks>Pre: valid inputs. Post: pure deterministic calculations. Side effects: none.</remarks>
    public static class UnderwaterCombatRules
    {
        /// <summary>
        /// True when a creature is naturally aquatic or water-adapted (Water/Ice/Thunder element or Swim/Dive/ImmuneDeepSea utility).
        /// </summary>
        /// <remarks>
        /// Pre: <paramref name="def"/> may be null (returns false unless a utility flag is true).
        /// Post: true iff natural aquatic element or water utility present.
        /// Side effects: none.
        /// </remarks>
        public static bool IsAquaticAdapted(CreatureDef def, bool hasSwim, bool hasDive, bool hasImmuneDeepSea)
        {
            if (hasSwim || hasDive || hasImmuneDeepSea) return true;
            if (def == null) return false;
            if (def.FieldUtility == FieldUtility.Swim || def.FieldUtility == FieldUtility.Dive ||
                def.FieldUtility == FieldUtility.ImmuneDeepSea)
            {
                return true;
            }

            if (def.Mastery != null)
            {
                for (int i = 0; i < def.Mastery.Count; i++)
                {
                    if (def.Mastery[i].Value > 0 && IsAquaticElement(def.Mastery[i].Element))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>True when <paramref name="element"/> is naturally adapted to underwater combat (Water, Ice, Thunder).</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public static bool IsAquaticElement(Element element) =>
            element == Element.Water || element == Element.Ice || element == Element.Thunder;

        /// <summary>Creature movement speed multiplier in permille underwater (1000 for aquatic-adapted, 850 for terrestrial).</summary>
        /// <remarks>Pre: none. Post: 850 or 1000. Side effects: none.</remarks>
        public static int CreatureMoveSpeedPermille(bool isUnderwater, bool isAquaticAdapted) =>
            isUnderwater && !isAquaticAdapted ? UnderwaterRules.TerrestrialMoveSpeedPermille : 1000;

        /// <summary>Elemental move power multiplier in permille underwater (Fire -30%, others 100%).</summary>
        /// <remarks>Pre: none. Post: 700 for Fire underwater, else 1000. Side effects: none.</remarks>
        public static int MovePowerPermille(bool isUnderwater, Element element) =>
            isUnderwater && element == Element.Fire ? UnderwaterRules.FirePowerPermille : 1000;

        /// <summary>Hit-volume AoE bonus percent underwater (Thunder +15%, others 0).</summary>
        /// <remarks>Pre: none. Post: 15 for Thunder underwater, else 0. Side effects: none.</remarks>
        public static int HitVolumeBonusPercent(bool isUnderwater, Element element) =>
            isUnderwater && element == Element.Thunder ? UnderwaterRules.ThunderRangeBonusPercent : 0;

        /// <summary>Ailment buildup multiplier in permille for Thunder hits on underwater targets (+25%).</summary>
        /// <remarks>Pre: none. Post: 1250 for Thunder on underwater target, else 1000. Side effects: none.</remarks>
        public static int ThunderAilmentBuildupPermille(bool targetUnderwater, Element element) =>
            targetUnderwater && element == Element.Thunder ? UnderwaterRules.ThunderAilmentBuildupPermille : 1000;
    }
}
