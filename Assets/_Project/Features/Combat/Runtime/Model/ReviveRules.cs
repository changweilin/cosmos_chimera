using System;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;

namespace Cosmimera.Combat
{
    /// <summary>Lifecycle state of an interruptible co-op ally rescue channel (GD-10).</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum AllyRescueState
    {
        /// <summary>No rescue channel is active.</summary>
        Idle = 0,
        /// <summary>Rescuer is actively channeling a revive on a downed ally.</summary>
        Channeling = 1,
        /// <summary>Rescue channel completed successfully.</summary>
        Completed = 2,
        /// <summary>Rescue channel was interrupted before completion.</summary>
        Interrupted = 3,
    }

    /// <summary>Reason an active co-op ally rescue channel was interrupted (GD-10).</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum AllyRescueInterruptReason
    {
        /// <summary>Not interrupted.</summary>
        None = 0,
        /// <summary>Rescuer took a hit meeting or exceeding the interrupt damage threshold.</summary>
        RescuerDamaged = 1,
        /// <summary>Rescuer suffered stagger, freeze, or guard break.</summary>
        RescuerCrowdControlled = 2,
        /// <summary>Rescuer moved or performed another action.</summary>
        RescuerMovedOrActed = 3,
        /// <summary>Rescuer was downed while channeling.</summary>
        RescuerDowned = 4,
        /// <summary>Rescuer manually cancelled the channel or disconnected.</summary>
        RescuerCancelled = 5,
        /// <summary>Target ally is no longer downed.</summary>
        TargetNoLongerDowned = 6,
        /// <summary>Rescuer moved beyond the allowed interaction range.</summary>
        OutOfRange = 7,
        /// <summary>Encounter ended before the channel finished.</summary>
        BattleEnded = 8,
    }

    /// <summary>How a fainted creature is revived (Q-C36).</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum ReviveSource
    {
        /// <summary>Consumable revive item (wild drop, shop, quest reward).</summary>
        ConsumableItem = 0,
        /// <summary>Settlement NPC healer.</summary>
        NpcHeal = 1,
        /// <summary>Fixed campfire or spring.</summary>
        CampfireOrSpring = 2,
        /// <summary>Ally interaction rescue.</summary>
        AllyRescue = 3,
    }

    /// <summary>Outcome of a revive attempt.</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum ReviveResult
    {
        /// <summary>Fainted creature revived with restored HP.</summary>
        Ok = 0,
        /// <summary>Target unit is not fainted.</summary>
        NotFainted = 1,
        /// <summary>Combat revive cooldown (60 s) has not elapsed.</summary>
        OnCooldown = 2,
        /// <summary>Unit cannot be revived (unknown id or not player side).</summary>
        InvalidUnit = 3,
    }

    /// <summary>
    /// Faint recovery percentages and combat cooldown (Q-C36): Asteroid/Moon (dwarf tier) 30%, Planet 60%, Supergiant 100%;
    /// halved when used in combat, with a 60 s combat cooldown.
    /// REQ: docs/design/combat.md#召喚與輪替.
    /// </summary>
    /// <remarks>Pre: none. Post: pure helpers. Side effects: none.</remarks>
    public static class ReviveRules
    {
        /// <summary>Shared cooldown when using a faint-recovery item in combat (60 s).</summary>
        /// <remarks>Pre: none. Post: constant 60000. Side effects: none.</remarks>
        public const int CombatCooldownMs = 60_000;

        /// <summary>HP percentage restored for <paramref name="sourceTier"/> and combat state.</summary>
        /// <remarks>
        /// Pre: sourceTier is a defined PlanetSize (Asteroid, Moon, Planet, Supergiant).
        /// Post: 30/30/60/100 out of combat, 15/15/30/50 in combat.
        /// Side effects: none.
        /// </remarks>
        public static int RecoveryPercent(PlanetSize sourceTier, bool inCombat)
        {
            int full;
            switch (sourceTier)
            {
                case PlanetSize.Asteroid:
                case PlanetSize.Moon:
                    full = 30;
                    break;
                case PlanetSize.Planet:
                    full = 60;
                    break;
                case PlanetSize.Supergiant:
                    full = 100;
                    break;
                default:
                    Contract.Requires(false, "sourceTier must be a defined PlanetSize");
                    return 0;
            }

            return inCombat ? full / 2 : full;
        }

        /// <summary>Actual HP restored for a creature with <paramref name="maxHp"/>.</summary>
        /// <remarks>
        /// Pre: maxHp >= 1; sourceTier is a defined PlanetSize.
        /// Post: 1 &lt;= result &lt;= maxHp.
        /// Side effects: none.
        /// </remarks>
        public static int ComputeReviveHp(int maxHp, PlanetSize sourceTier, bool inCombat)
        {
            Contract.Requires(maxHp >= 1, "maxHp must be >= 1");
            int percent = RecoveryPercent(sourceTier, inCombat);
            int healed = EffectMath.HealAmount(maxHp, percent);
            if (healed < 1)
            {
                return 1;
            }

            return healed > maxHp ? maxHp : healed;
        }
    }

    /// <summary>
    /// Pure deterministic state machine for an interruptible co-op ally rescue channel (GD-10).
    /// REQ: docs/design/multiplayer.md.
    /// </summary>
    /// <remarks>
    /// Pre: construct with positive channel duration and interrupt threshold permille in 1..1000.
    /// Post: zero-allocation transitions; identical millisecond inputs produce identical progress/interrupt outcomes.
    /// Side effects: mutates channel state fields.
    /// </remarks>
    public sealed class AllyRescueChannel
    {
        /// <summary>Creates a new idle ally rescue channel state machine.</summary>
        /// <remarks>Pre: none. Post: State == Idle; RescuerPeerId == -1; TargetPeerId == -1. Side effects: allocates instance.</remarks>
        public AllyRescueChannel()
        {
            RescuerPeerId = -1;
            TargetPeerId = -1;
            LastInterruptReason = AllyRescueInterruptReason.None;
        }

        /// <summary>Current channel state.</summary>
        /// <remarks>Pre: none. Post: defined AllyRescueState. Side effects: none.</remarks>
        public AllyRescueState State { get; private set; }

        /// <summary>Peer id performing the rescue, or -1 when idle.</summary>
        /// <remarks>Pre: none. Post: &gt; 0 while channeling. Side effects: none.</remarks>
        public int RescuerPeerId { get; private set; }

        /// <summary>Downed peer id being rescued, or -1 when idle.</summary>
        /// <remarks>Pre: none. Post: &gt; 0 while channeling. Side effects: none.</remarks>
        public int TargetPeerId { get; private set; }

        /// <summary>Start timestamp in milliseconds.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public long StartMs { get; private set; }

        /// <summary>Required channel duration in milliseconds.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int DurationMs { get; private set; }

        /// <summary>Elapsed channel time in milliseconds (0..DurationMs).</summary>
        /// <remarks>Pre: none. Post: 0..DurationMs. Side effects: none.</remarks>
        public int ElapsedMs { get; private set; }

        /// <summary>Channel completion progress in permille (0..1000).</summary>
        /// <remarks>Pre: none. Post: 0..1000; 1000 iff Completed. Side effects: none.</remarks>
        public int ProgressPermille
        {
            get
            {
                if (State == AllyRescueState.Completed)
                {
                    return 1000;
                }

                if (State != AllyRescueState.Channeling || DurationMs <= 0)
                {
                    return 0;
                }

                return (int)Math.Clamp((long)ElapsedMs * 1000L / DurationMs, 0L, 1000L);
            }
        }

        /// <summary>Most recent interrupt reason, or None if never interrupted.</summary>
        /// <remarks>Pre: none. Post: defined AllyRescueInterruptReason. Side effects: none.</remarks>
        public AllyRescueInterruptReason LastInterruptReason { get; private set; }

        /// <summary>Computes the single-hit damage threshold that interrupts channeling for a rescuer.</summary>
        /// <remarks>
        /// Pre: rescuerMaxHp &gt;= 1; interruptDamageHpPermille in 1..1000.
        /// Post: &gt;= 1.
        /// Side effects: none.
        /// </remarks>
        public static int InterruptDamageThreshold(int rescuerMaxHp, int interruptDamageHpPermille)
        {
            Contract.Requires(rescuerMaxHp >= 1, "rescuerMaxHp must be >= 1");
            Contract.Requires(interruptDamageHpPermille >= 1 && interruptDamageHpPermille <= 1000,
                "interruptDamageHpPermille must be 1..1000");
            return Math.Max(1, (int)((long)rescuerMaxHp * interruptDamageHpPermille / 1000L));
        }

        /// <summary>Begins a rescue channel if no channel is currently active and preconditions hold.</summary>
        /// <remarks>
        /// Pre: rescuerPeerId &gt; 0; targetPeerId &gt; 0; durationMs &gt;= 1; nowMs &gt;= 0.
        /// Post: returns true and transitions to Channeling iff not already channeling, distinct peers, target downed, rescuer alive, and within range.
        /// Side effects: mutates State and channel metadata on success.
        /// </remarks>
        public bool TryBegin(
            int rescuerPeerId,
            int targetPeerId,
            int durationMs,
            long nowMs,
            bool targetIsDowned,
            bool rescuerIsAlive,
            bool inRange = true)
        {
            Contract.Requires(rescuerPeerId > 0, "rescuerPeerId must be > 0");
            Contract.Requires(targetPeerId > 0, "targetPeerId must be > 0");
            Contract.Requires(durationMs >= 1, "durationMs must be >= 1");
            Contract.Requires(nowMs >= 0, "nowMs must be >= 0");

            if (State == AllyRescueState.Channeling || rescuerPeerId == targetPeerId || !targetIsDowned || !rescuerIsAlive || !inRange)
            {
                return false;
            }

            State = AllyRescueState.Channeling;
            RescuerPeerId = rescuerPeerId;
            TargetPeerId = targetPeerId;
            StartMs = nowMs;
            DurationMs = durationMs;
            ElapsedMs = 0;
            LastInterruptReason = AllyRescueInterruptReason.None;
            return true;
        }

        /// <summary>Advances the active rescue channel to <paramref name="nowMs"/>.</summary>
        /// <remarks>
        /// Pre: nowMs &gt;= StartMs when Channeling.
        /// Post: transitions to Interrupted on violated conditions, or Completed when elapsed &gt;= DurationMs.
        /// Side effects: mutates State, ElapsedMs, and LastInterruptReason.
        /// </remarks>
        public AllyRescueState Step(
            long nowMs,
            bool battleActive,
            bool rescuerIsAlive,
            bool targetIsDowned,
            bool rescuerCrowdControlled = false,
            bool rescuerMovedOrActed = false,
            bool inRange = true)
        {
            if (State != AllyRescueState.Channeling)
            {
                return State;
            }

            Contract.Requires(nowMs >= StartMs, "nowMs must be >= StartMs");

            if (!battleActive)
            {
                return Cancel(AllyRescueInterruptReason.BattleEnded);
            }

            if (!rescuerIsAlive)
            {
                return Cancel(AllyRescueInterruptReason.RescuerDowned);
            }

            if (!targetIsDowned)
            {
                return Cancel(AllyRescueInterruptReason.TargetNoLongerDowned);
            }

            if (rescuerCrowdControlled)
            {
                return Cancel(AllyRescueInterruptReason.RescuerCrowdControlled);
            }

            if (rescuerMovedOrActed)
            {
                return Cancel(AllyRescueInterruptReason.RescuerMovedOrActed);
            }

            if (!inRange)
            {
                return Cancel(AllyRescueInterruptReason.OutOfRange);
            }

            long elapsed = nowMs - StartMs;
            ElapsedMs = elapsed >= DurationMs ? DurationMs : (int)elapsed;
            if (ElapsedMs >= DurationMs)
            {
                State = AllyRescueState.Completed;
                LastInterruptReason = AllyRescueInterruptReason.None;
            }

            return State;
        }

        /// <summary>Evaluates an incoming hit against the channeling rescuer and interrupts if threshold met or downed.</summary>
        /// <remarks>
        /// Pre: damage &gt;= 0; rescuerMaxHp &gt;= 1; interruptDamageHpPermille in 1..1000.
        /// Post: returns true iff the channel was interrupted by this hit.
        /// Side effects: may transition State to Interrupted.
        /// </remarks>
        public bool OnRescuerDamaged(int damage, int rescuerMaxHp, int interruptDamageHpPermille, bool rescuerDowned = false)
        {
            Contract.Requires(damage >= 0, "damage must be >= 0");
            Contract.Requires(rescuerMaxHp >= 1, "rescuerMaxHp must be >= 1");
            Contract.Requires(interruptDamageHpPermille >= 1 && interruptDamageHpPermille <= 1000,
                "interruptDamageHpPermille must be 1..1000");

            if (State != AllyRescueState.Channeling)
            {
                return false;
            }

            if (rescuerDowned)
            {
                Cancel(AllyRescueInterruptReason.RescuerDowned);
                return true;
            }

            if (damage >= InterruptDamageThreshold(rescuerMaxHp, interruptDamageHpPermille))
            {
                Cancel(AllyRescueInterruptReason.RescuerDamaged);
                return true;
            }

            return false;
        }

        /// <summary>Cancels an active channel with the specified reason.</summary>
        /// <remarks>
        /// Pre: reason != None when currently Channeling.
        /// Post: if Channeling, transitions to Interrupted and records reason; otherwise leaves state unchanged.
        /// Side effects: mutates State and LastInterruptReason.
        /// </remarks>
        public AllyRescueState Cancel(AllyRescueInterruptReason reason = AllyRescueInterruptReason.RescuerCancelled)
        {
            if (State != AllyRescueState.Channeling)
            {
                return State;
            }

            Contract.Requires(reason != AllyRescueInterruptReason.None, "interrupt reason must not be None");
            State = AllyRescueState.Interrupted;
            LastInterruptReason = reason;
            return State;
        }

        /// <summary>Resets the channel back to <see cref="AllyRescueState.Idle"/>.</summary>
        /// <remarks>Pre: none. Post: State == Idle; ElapsedMs == 0; peer ids == -1. Side effects: clears all fields.</remarks>
        public void Reset()
        {
            State = AllyRescueState.Idle;
            RescuerPeerId = -1;
            TargetPeerId = -1;
            StartMs = 0L;
            DurationMs = 0;
            ElapsedMs = 0;
            LastInterruptReason = AllyRescueInterruptReason.None;
        }
    }
}
