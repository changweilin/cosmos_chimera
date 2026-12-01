using System;
using Cosmimera.GameData;

namespace Cosmimera.WorldGen
{
    /// <summary>What the host should do with one wild individual this step.</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum WildPresenceChange
    {
        /// <summary>Leave it as it is.</summary>
        None = 0,
        /// <summary>Take it off the map (not visible, not targetable).</summary>
        Hide = 1,
        /// <summary>Put it back on the map at its home.</summary>
        Return = 2,
    }

    /// <summary>
    /// Whether a wild individual is on the map in the current day phase. REQ: docs/design/creature-ecology.md#晝夜活動性.
    /// </summary>
    /// <remarks>Pre: none. Post: pure. Side effects: none.</remarks>
    public static class WildPresence
    {
        /// <summary>Whether <paramref name="phase"/> is one of <paramref name="diel"/>'s active phases.</summary>
        /// <remarks>
        /// Pre: defined values. Post: Diurnal ↔ Day; Nocturnal ↔ Night; Crepuscular ↔ Dawn or Dusk; Cathemeral ↔ always.
        /// Side effects: none.
        /// </remarks>
        public static bool IsActive(DielActivity diel, DayPhase phase) => diel switch
        {
            DielActivity.Diurnal => phase == DayPhase.Day,
            DielActivity.Nocturnal => phase == DayPhase.Night,
            DielActivity.Crepuscular => phase == DayPhase.Dawn || phase == DayPhase.Dusk,
            DielActivity.Cathemeral => true,
            _ => throw new ArgumentOutOfRangeException(nameof(diel), diel, "undefined diel activity"),
        };

        /// <summary>The presence change for one individual.</summary>
        /// <remarks>
        /// Pre: defined enum values; hidden is the individual's current state.
        /// Post: Boss / Elite → None (always present). Knocked out → None (Q-C55: stays until the player leaves the
        ///       region). Hidden → Return iff the phase is active. Present → Hide iff the phase is inactive and it is not in
        ///       combat (a fighting individual leaves only after the fight). Otherwise None.
        /// Side effects: none.
        /// </remarks>
        public static WildPresenceChange Decide(SpawnRole role, DielActivity diel, DayPhase phase, bool hidden,
            bool inCombat, bool knockedOut)
        {
            if (role == SpawnRole.Boss || role == SpawnRole.Elite || knockedOut)
            {
                return WildPresenceChange.None;
            }

            bool active = IsActive(diel, phase);
            if (hidden)
            {
                return active ? WildPresenceChange.Return : WildPresenceChange.None;
            }

            return !active && !inCombat ? WildPresenceChange.Hide : WildPresenceChange.None;
        }
    }
}
