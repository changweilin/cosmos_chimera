using System.Collections.Generic;
using Cosmimera.Combat;
using Cosmimera.WorldGen;
using Unity.Mathematics;

namespace Cosmimera.Bootstrap.Demo
{
    // REQ: docs/design/creature-ecology.md#晝夜活動性 — wilds outside their active day phase leave the map and come back
    // to their home range when it starts. Not saved: on load nobody is fighting, so the state follows from
    // (individual's diel, local phase at timeMs) alone.
    public sealed partial class RunSession
    {
        // Phase bands last tens of seconds; a 500 ms cadence keeps the per-unit terrain lookup off most ticks.
        private const long WildPresenceStepMs = 500;
        private long _nextWildPresenceMs;
        // Off only for PlayMode fixtures that script fights against fixed spawns regardless of the day phase.
        private bool _wildPresenceEnabled = true;

        private void StepWildPresence()
        {
            if (!_wildPresenceEnabled || _nowMs < _nextWildPresenceMs || TrialInside || TunnelInside || _plan == null)
            {
                return;
            }

            _nextWildPresenceMs = _nowMs + WildPresenceStepMs;
            foreach (KeyValuePair<int, WildInfo> kv in _wild)
            {
                WildInfo w = kv.Value;
                EncounterUnit u = _encounter.Units[kv.Key];
                // Off the map for another reason (suspended indoors, a confrontation reserve): not ours to toggle.
                // REQ: creature-ecology.md#晝夜活動性 (Q-W54 A) — a standoff is one scene; hiding one side would leave
                // the player nothing to join, so members stay until it resolves, then follow the normal rule.
                if (w.Gone || u.Individual == null || _encounter.IsInOpenConfrontation(kv.Key) || (!u.IsHidden && !u.Fielded))
                {
                    continue;
                }

                float3 dir = _rig.Config.ToDirection(u.IsHidden ? u.Home : u.Position);
                DayPhase phase = _weather.PhaseAt(dir, _nowMs);
                bool knockedOut = w.KnockedOutAtMs >= 0 || u.Combatant.IsFainted;
                WildPresenceChange change = WildPresence.Decide(RoleOf(w), u.Individual.Diel, phase, u.IsHidden,
                    _encounter.IsInCombat(kv.Key), knockedOut);
                if (change == WildPresenceChange.Hide && u.IsActive)
                {
                    _encounter.Hide(kv.Key);
                }
                else if (change == WildPresenceChange.Return)
                {
                    _encounter.ReturnHome(kv.Key);
                }
            }
        }
    }
}
