using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;

namespace Cosmimera.Combat
{
    /// <summary>Result of resolving one move against one target.</summary>
    /// <remarks>Presentation keys off this: Miss must show the MISS text / afterimage / sound (combat.md 命中與閃避).</remarks>
    public enum HitOutcome
    {
        /// <summary>Geometry did not touch the target; nothing happens and no roll is made.</summary>
        NoContact = 0,
        /// <summary>Touched a target inside dodge-roll i-frames; no roll is made (player only, Q-C8).</summary>
        Invulnerable = 1,
        /// <summary>Touched, but the evasion roll failed. Needs explicit MISS feedback.</summary>
        Miss = 2,
        /// <summary>Touched and the roll succeeded; apply damage / effect.</summary>
        Hit = 3,
    }

    /// <summary>
    /// Second stage of the two-stage hit test: geometry first, then one roll on the host's combat stream.
    /// REQ: docs/design/combat.md#命中與閃避 (Q-C7).
    /// </summary>
    /// <remarks>Pre: per method. Post: deterministic results per method contract. Side effects: none.</remarks>
    public static class HitResolver
    {
        /// <summary>Resolves one move-target pair.</summary>
        /// <remarks>
        /// Pre: rng was built from a seed/stream (see Pcg32) and is the host's combat stream, separate from generation;
        ///      1 &lt;= hitChancePermille &lt;= 1000 (normally <see cref="DerivedStats.HitChancePermille"/>, whose floor is >= 1).
        /// Post: NoContact iff !geometricContact; Invulnerable iff contact and invulnerable; otherwise Hit with
        ///       probability hitChancePermille / 1000 (exact: one uniform draw in [0, 1000)), else Miss;
        ///       hitChancePermille == 1000 always Hits.
        /// Side effects: advances rng by exactly one bounded draw iff the result is Hit or Miss. Rolls are consumed
        ///       only on contact so every peer replaying the same contacts in the same order stays in lockstep.
        /// </remarks>
        public static HitOutcome Resolve(bool geometricContact, bool invulnerable, int hitChancePermille, ref Pcg32 rng)
        {
            Contract.Requires(hitChancePermille >= 1 && hitChancePermille <= DerivedStats.Permille,
                "hitChancePermille must be 1..1000");
            if (!geometricContact)
            {
                return HitOutcome.NoContact;
            }

            if (invulnerable)
            {
                return HitOutcome.Invulnerable;
            }

            return rng.NextUInt(DerivedStats.Permille) < (uint)hitChancePermille ? HitOutcome.Hit : HitOutcome.Miss;
        }

        /// <summary>Rolls whether a landed damaging hit is critical. REQ: docs/design/combat.md#暴擊.</summary>
        /// <remarks>
        /// Call only after a Hit from <see cref="Resolve"/>, for a move that deals damage, on the same stream.
        /// Pre: 0 &lt;= critRatePermille &lt;= 1000.
        /// Post: false when critRatePermille == 0; otherwise true with probability critRatePermille / 1000.
        /// Side effects: advances rng by exactly one bounded draw iff critRatePermille > 0. A zero rate draws nothing so
        ///       contexts without crit (default CastContext, tools) keep their historical roll sequence.
        /// </remarks>
        public static bool RollCrit(int critRatePermille, ref Pcg32 rng)
        {
            Contract.Requires(critRatePermille >= 0 && critRatePermille <= DerivedStats.Permille,
                "critRatePermille must be 0..1000");
            if (critRatePermille == 0)
            {
                return false;
            }

            return rng.NextUInt(DerivedStats.Permille) < (uint)critRatePermille;
        }

        /// <summary>Rolls whether a move's secondary or status effect applies on a landed hit.</summary>
        /// <remarks>
        /// Pre: 1 &lt;= effectChancePercent &lt;= 100.
        /// Post: true always when effectChancePercent == 100; otherwise true with probability effectChancePercent / 100.
        /// Side effects: advances rng by one bounded draw iff effectChancePercent &lt; 100 (100 consumes nothing so deterministic replays stay identical).
        /// </remarks>
        public static bool RollEffectChance(int effectChancePercent, ref Pcg32 rng)
        {
            Contract.Requires(effectChancePercent >= 1 && effectChancePercent <= 100,
                "effectChancePercent must be 1..100");
            if (effectChancePercent == 100)
            {
                return true;
            }

            return rng.NextUInt(100u) < (uint)effectChancePercent;
        }
    }
}
