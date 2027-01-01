using System;
using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Unity.Mathematics;

namespace Cosmimera.Combat
{
    /// <summary>
    /// Computer-controlled combatant operation tier in strictly ascending strength:
    /// Wild &lt; GeneralPlayer &lt; StoryPlayer &lt; BossMythic. REQ: docs/design/combat.md#電腦玩家-ai.
    /// </summary>
    /// <remarks>Pre: none. Post: stable values; constructors and APIs reject undefined values. Side effects: none.</remarks>
    public enum ComputerAiTier
    {
        /// <summary>Instinctive wild creature: no guard/roll, pure raw-power selection.</summary>
        Wild = 0,
        /// <summary>General player-style AI (combat travelers): moderate guard/roll and weakness awareness.</summary>
        GeneralPlayer = 1,
        /// <summary>Story player-style AI (friend/rival/trial masters): strong perfect guard/dodge, focus, overload.</summary>
        StoryPlayer = 2,
        /// <summary>Planet BOSS and mythic creatures: fastest reaction, highest tactical defense and offense.</summary>
        BossMythic = 3,
    }

    /// <summary>Optional personality / difficulty override applied on top of a <see cref="ComputerAiTier"/>.</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum ComputerAiPersonality
    {
        /// <summary>Uses the base tier parameters unchanged.</summary>
        Standard = 0,
        /// <summary>Tutorial handicap (e.g. beginner friend 1v1): slower reaction, no perfect defense or overload.</summary>
        Tutorial = 1,
        /// <summary>Aggressive variant (e.g. rival): faster reaction, higher dodge/focus, less guarding.</summary>
        Aggressive = 2,
        /// <summary>Defensive variant: higher block/perfect-block rate and stricter stance-safety margin.</summary>
        Defensive = 3,
        /// <summary>Mythic enhancement on BossMythic: peak reaction, perfect defense, and full weakness/focus.</summary>
        Mythic = 4,
    }

    /// <summary>Defensive operation chosen by <see cref="ComputerPlayerAi.EvaluateDefense"/> for the current tick.</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum ComputerAiDefenseAction
    {
        /// <summary>Do not guard or roll this tick.</summary>
        None = 0,
        /// <summary>Hold block active this tick.</summary>
        HoldBlock = 1,
        /// <summary>Enter a visible, breakable counter-stance before impact (GD-02).</summary>
        EnterCounterStance = 2,
        /// <summary>Execute an evasive roll this tick.</summary>
        DodgeRoll = 3,
    }

    /// <summary>Committed defensive plan per incoming windup threat so the AI does not re-roll every tick.</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum ComputerAiDefensePlan
    {
        /// <summary>No threat evaluated yet.</summary>
        Uncommitted = 0,
        /// <summary>Decided to take no defensive action against this windup.</summary>
        None = 1,
        /// <summary>Committed to a standard guard hold.</summary>
        Block = 2,
        /// <summary>Committed to entering a telegraphed counter-stance (breakable by Plus Move or flail).</summary>
        CounterStance = 3,
        /// <summary>Committed to rolling inside the i-frame window.</summary>
        Dodge = 4,
    }

    /// <summary>Validated operation parameters for one computer AI tier/personality.</summary>
    /// <remarks>Pre: build through the constructor. Post: immutable and validated. Side effects: none.</remarks>
    public readonly struct ComputerAiProfile
    {
        /// <summary>Maximum reaction delay accepted by the contract (ms).</summary>
        /// <remarks>Pre: none. Post: constant 2000. Side effects: none.</remarks>
        public const int MaxReactionDelayMs = 2000;

        /// <summary>Creates a validated AI profile.</summary>
        /// <remarks>
        /// Pre: reactionDelayMs in 0..2000; percents in 0..100; permilles in 0..1000.
        /// Post: properties equal the arguments. Side effects: none.
        /// </remarks>
        public ComputerAiProfile(
            int reactionDelayMs,
            int blockChancePercent,
            int perfectBlockChancePercent,
            int dodgeChancePercent,
            int perfectDodgeChancePercent,
            int weaknessWeightPermille,
            int staggerFocusBonusPermille,
            int moveSetSwitchThresholdPermille,
            int overloadHpBelowPercent,
            int stanceSafeLimitPermille)
        {
            Contract.Requires(reactionDelayMs >= 0 && reactionDelayMs <= MaxReactionDelayMs,
                "reactionDelayMs must be 0..2000");
            Contract.Requires(blockChancePercent >= 0 && blockChancePercent <= 100,
                "blockChancePercent must be 0..100");
            Contract.Requires(perfectBlockChancePercent >= 0 && perfectBlockChancePercent <= 100,
                "perfectBlockChancePercent must be 0..100");
            Contract.Requires(dodgeChancePercent >= 0 && dodgeChancePercent <= 100,
                "dodgeChancePercent must be 0..100");
            Contract.Requires(perfectDodgeChancePercent >= 0 && perfectDodgeChancePercent <= 100,
                "perfectDodgeChancePercent must be 0..100");
            Contract.Requires(weaknessWeightPermille >= 0 && weaknessWeightPermille <= 1000,
                "weaknessWeightPermille must be 0..1000");
            Contract.Requires(staggerFocusBonusPermille >= 0 && staggerFocusBonusPermille <= 1000,
                "staggerFocusBonusPermille must be 0..1000");
            Contract.Requires(moveSetSwitchThresholdPermille >= 0 && moveSetSwitchThresholdPermille <= 1000,
                "moveSetSwitchThresholdPermille must be 0..1000");
            Contract.Requires(overloadHpBelowPercent >= 0 && overloadHpBelowPercent <= 100,
                "overloadHpBelowPercent must be 0..100");
            Contract.Requires(stanceSafeLimitPermille >= 0 && stanceSafeLimitPermille <= 1000,
                "stanceSafeLimitPermille must be 0..1000");

            ReactionDelayMs = reactionDelayMs;
            BlockChancePercent = blockChancePercent;
            PerfectBlockChancePercent = perfectBlockChancePercent;
            DodgeChancePercent = dodgeChancePercent;
            PerfectDodgeChancePercent = perfectDodgeChancePercent;
            WeaknessWeightPermille = weaknessWeightPermille;
            StaggerFocusBonusPermille = staggerFocusBonusPermille;
            MoveSetSwitchThresholdPermille = moveSetSwitchThresholdPermille;
            OverloadHpBelowPercent = overloadHpBelowPercent;
            StanceSafeLimitPermille = stanceSafeLimitPermille;
        }

        /// <summary>Reaction delay (ms) after an enemy windup starts before committing a defense.</summary>
        /// <remarks>Pre: none. Post: 0..2000. Side effects: none.</remarks>
        public int ReactionDelayMs { get; }

        /// <summary>Chance (percent) to guard against a telegraphed threat.</summary>
        /// <remarks>Pre: none. Post: 0..100. Side effects: none.</remarks>
        public int BlockChancePercent { get; }

        /// <summary>Conditional chance (percent) to upgrade a guard into a perfect block.</summary>
        /// <remarks>Pre: none. Post: 0..100. Side effects: none.</remarks>
        public int PerfectBlockChancePercent { get; }

        /// <summary>Chance (percent) to dodge-roll against a telegraphed threat.</summary>
        /// <remarks>Pre: none. Post: 0..100. Side effects: none.</remarks>
        public int DodgeChancePercent { get; }

        /// <summary>Conditional chance (percent) to time a dodge inside the perfect-dodge window.</summary>
        /// <remarks>Pre: none. Post: 0..100. Side effects: none.</remarks>
        public int PerfectDodgeChancePercent { get; }

        /// <summary>Weight (permille) placed on elemental/defense damage estimate vs raw power.</summary>
        /// <remarks>Pre: none. Post: 0..1000. Side effects: none.</remarks>
        public int WeaknessWeightPermille { get; }

        /// <summary>Target-priority distance discount (permille) toward staggered or low-HP enemies.</summary>
        /// <remarks>Pre: none. Post: 0..1000. Side effects: none.</remarks>
        public int StaggerFocusBonusPermille { get; }

        /// <summary>Minimum score advantage (permille) required for a master to voluntarily switch movesets.</summary>
        /// <remarks>Pre: none. Post: 0..1000. Side effects: none.</remarks>
        public int MoveSetSwitchThresholdPermille { get; }

        /// <summary>HP threshold (percent) strictly below which eligible units trigger Overload; 0 disables.</summary>
        /// <remarks>Pre: none. Post: 0..100. Side effects: none.</remarks>
        public int OverloadHpBelowPercent { get; }

        /// <summary>Stance gauge limit (permille of stance capacity) above which AI avoids normal blocking.</summary>
        /// <remarks>Pre: none. Post: 0..1000. Side effects: none.</remarks>
        public int StanceSafeLimitPermille { get; }

        /// <summary>True when the profile can block or dodge.</summary>
        /// <remarks>Pre: none. Post: BlockChancePercent &gt; 0 || DodgeChancePercent &gt; 0. Side effects: none.</remarks>
        public bool CanDefend => BlockChancePercent > 0 || DodgeChancePercent > 0;

        /// <summary>Returns a new profile adjusted by <paramref name="personality"/>.</summary>
        /// <remarks>
        /// Pre: personality is a defined ComputerAiPersonality.
        /// Post: returns a valid ComputerAiProfile within all field bounds; pure and allocation-free.
        /// Side effects: none.
        /// </remarks>
        public ComputerAiProfile ApplyPersonality(ComputerAiPersonality personality)
        {
            Contract.Requires(Enum.IsDefined(typeof(ComputerAiPersonality), personality),
                "undefined ComputerAiPersonality");
            switch (personality)
            {
                case ComputerAiPersonality.Standard:
                    return this;
                case ComputerAiPersonality.Tutorial:
                    return new ComputerAiProfile(
                        math.min(MaxReactionDelayMs, ReactionDelayMs + 180),
                        BlockChancePercent / 3,
                        0,
                        DodgeChancePercent / 3,
                        0,
                        WeaknessWeightPermille / 2,
                        StaggerFocusBonusPermille,
                        MoveSetSwitchThresholdPermille,
                        0,
                        StanceSafeLimitPermille);
                case ComputerAiPersonality.Aggressive:
                    return new ComputerAiProfile(
                        math.max(0, ReactionDelayMs - 20),
                        math.max(0, BlockChancePercent - 15),
                        PerfectBlockChancePercent,
                        math.min(100, DodgeChancePercent + 10),
                        PerfectDodgeChancePercent,
                        WeaknessWeightPermille,
                        math.min(1000, StaggerFocusBonusPermille + 150),
                        math.max(0, MoveSetSwitchThresholdPermille - 50),
                        OverloadHpBelowPercent,
                        StanceSafeLimitPermille);
                case ComputerAiPersonality.Defensive:
                    return new ComputerAiProfile(
                        ReactionDelayMs,
                        math.min(100, BlockChancePercent + 15),
                        math.min(100, PerfectBlockChancePercent + 10),
                        DodgeChancePercent,
                        PerfectDodgeChancePercent,
                        WeaknessWeightPermille,
                        StaggerFocusBonusPermille,
                        MoveSetSwitchThresholdPermille,
                        OverloadHpBelowPercent,
                        StanceSafeLimitPermille > 0 ? math.max(400, StanceSafeLimitPermille - 50) : 0);
                case ComputerAiPersonality.Mythic:
                    return new ComputerAiProfile(
                        math.max(0, ReactionDelayMs - 30),
                        math.min(100, BlockChancePercent + 10),
                        math.min(100, PerfectBlockChancePercent + 15),
                        math.min(100, DodgeChancePercent + 10),
                        PerfectDodgeChancePercent > 0 ? math.min(100, PerfectDodgeChancePercent + 15) : 0,
                        1000,
                        math.min(1000, StaggerFocusBonusPermille + 150),
                        MoveSetSwitchThresholdPermille,
                        OverloadHpBelowPercent,
                        StanceSafeLimitPermille);
                default:
                    return this;
            }
        }
    }

    /// <summary>Validated 4-tier AI profile configuration loaded from <c>Data/balance.json#ai.computer_profiles</c>.</summary>
    /// <remarks>Pre: build through the constructor. Post: immutable. Side effects: none after construction.</remarks>
    public sealed class ComputerAiTuning
    {
        /// <summary>Creates validated tuning for all 4 tiers.</summary>
        /// <remarks>Pre: profiles constructed via ComputerAiProfile. Post: properties match arguments. Side effects: allocates instance.</remarks>
        public ComputerAiTuning(
            in ComputerAiProfile wild,
            in ComputerAiProfile generalPlayer,
            in ComputerAiProfile storyPlayer,
            in ComputerAiProfile bossMythic)
        {
            Wild = wild;
            GeneralPlayer = generalPlayer;
            StoryPlayer = storyPlayer;
            BossMythic = bossMythic;
        }

        /// <summary>Tier 0 profile: wild creatures.</summary>
        /// <remarks>Pre: none. Post: valid ComputerAiProfile. Side effects: none.</remarks>
        public ComputerAiProfile Wild { get; }

        /// <summary>Tier 1 profile: general players (combat travelers).</summary>
        /// <remarks>Pre: none. Post: valid ComputerAiProfile. Side effects: none.</remarks>
        public ComputerAiProfile GeneralPlayer { get; }

        /// <summary>Tier 2 profile: story players (friend/rival/trial masters).</summary>
        /// <remarks>Pre: none. Post: valid ComputerAiProfile. Side effects: none.</remarks>
        public ComputerAiProfile StoryPlayer { get; }

        /// <summary>Tier 3 profile: planet BOSS and mythic creatures.</summary>
        /// <remarks>Pre: none. Post: valid ComputerAiProfile. Side effects: none.</remarks>
        public ComputerAiProfile BossMythic { get; }

        /// <summary>Returns the base profile for <paramref name="tier"/>.</summary>
        /// <remarks>Pre: tier is a defined ComputerAiTier. Post: returns matching base profile. Side effects: none.</remarks>
        public ComputerAiProfile BaseProfile(ComputerAiTier tier)
        {
            Contract.Requires(Enum.IsDefined(typeof(ComputerAiTier), tier), "undefined ComputerAiTier");
            switch (tier)
            {
                case ComputerAiTier.Wild: return Wild;
                case ComputerAiTier.GeneralPlayer: return GeneralPlayer;
                case ComputerAiTier.StoryPlayer: return StoryPlayer;
                case ComputerAiTier.BossMythic: return BossMythic;
                default: return Wild;
            }
        }

        /// <summary>Resolves the effective profile for <paramref name="tier"/> and <paramref name="personality"/>.</summary>
        /// <remarks>Pre: tier and personality are defined enums. Post: returns resolved profile. Side effects: none.</remarks>
        public ComputerAiProfile Resolve(ComputerAiTier tier, ComputerAiPersonality personality)
        {
            return BaseProfile(tier).ApplyPersonality(personality);
        }
    }

    /// <summary>Snapshot of an incoming hostile windup targeting an AI unit.</summary>
    /// <remarks>Pre: AttackerId == CombatAi.NoTarget when there is no threat. Post: immutable. Side effects: none.</remarks>
    public readonly struct ComputerAiThreat
    {
        /// <summary>Creates a threat snapshot.</summary>
        /// <remarks>Pre: AttackerId >= CombatAi.NoTarget. Post: properties equal arguments. Side effects: none.</remarks>
        public ComputerAiThreat(int attackerId, long windupStartedAtMs, long windupEndsAtMs, float3 attackerPosition,
            long threatKey)
        {
            Contract.Requires(attackerId >= CombatAi.NoTarget, "attackerId must be >= NoTarget");
            AttackerId = attackerId;
            WindupStartedAtMs = windupStartedAtMs;
            WindupEndsAtMs = windupEndsAtMs;
            AttackerPosition = attackerPosition;
            ThreatKey = threatKey;
        }

        /// <summary>Unit id (or PlayerCharacterId) of the incoming attacker, or NoTarget if none.</summary>
        /// <remarks>Pre: none. Post: >= NoTarget. Side effects: none.</remarks>
        public int AttackerId { get; }

        /// <summary>CombatTime (ms) when the incoming windup began.</summary>
        /// <remarks>Pre: none. Post: as constructed. Side effects: none.</remarks>
        public long WindupStartedAtMs { get; }

        /// <summary>CombatTime (ms) when the incoming windup resolves.</summary>
        /// <remarks>Pre: none. Post: as constructed. Side effects: none.</remarks>
        public long WindupEndsAtMs { get; }

        /// <summary>World position of the attacker.</summary>
        /// <remarks>Pre: none. Post: as constructed. Side effects: none.</remarks>
        public float3 AttackerPosition { get; }

        /// <summary>Unique deterministic key identifying this specific windup instance.</summary>
        /// <remarks>Pre: none. Post: as constructed. Side effects: none.</remarks>
        public long ThreatKey { get; }
    }

    /// <summary>Defensive readiness snapshot of the AI unit itself.</summary>
    /// <remarks>Pre: MaxHp >= 1; StanceCapacity >= 1. Post: immutable. Side effects: none.</remarks>
    public readonly struct ComputerAiUnitState
    {
        /// <summary>Creates a unit readiness snapshot.</summary>
        /// <remarks>Pre: maxHp >= 1; 0 &lt;= hp &lt;= maxHp; stanceCapacity >= 1; stanceGauge >= 0. Post: immutable. Side effects: none.</remarks>
        public ComputerAiUnitState(int hp, int maxHp, int stanceGauge, int stanceCapacity, bool isStaggered,
            bool isGuardBroken, bool canRoll, bool isBlocking, bool isWindingUp,
            bool canCounterStance = false, bool isInCounterStance = false)
        {
            Contract.Requires(maxHp >= 1 && hp >= 0 && hp <= maxHp, "invalid hp/maxHp");
            Contract.Requires(stanceCapacity >= 1 && stanceGauge >= 0, "invalid stanceGauge/stanceCapacity");
            Hp = hp;
            MaxHp = maxHp;
            StanceGauge = stanceGauge;
            StanceCapacity = stanceCapacity;
            IsStaggered = isStaggered;
            IsGuardBroken = isGuardBroken;
            CanRoll = canRoll;
            IsBlocking = isBlocking;
            IsWindingUp = isWindingUp;
            CanCounterStance = canCounterStance;
            IsInCounterStance = isInCounterStance;
        }

        /// <summary>Current HP.</summary>
        /// <remarks>Pre: none. Post: 0..MaxHp. Side effects: none.</remarks>
        public int Hp { get; }

        /// <summary>Maximum HP.</summary>
        /// <remarks>Pre: none. Post: >= 1. Side effects: none.</remarks>
        public int MaxHp { get; }

        /// <summary>Current guard stance gauge.</summary>
        /// <remarks>Pre: none. Post: >= 0. Side effects: none.</remarks>
        public int StanceGauge { get; }

        /// <summary>Guard stance capacity.</summary>
        /// <remarks>Pre: none. Post: >= 1. Side effects: none.</remarks>
        public int StanceCapacity { get; }

        /// <summary>True while staggered.</summary>
        /// <remarks>Pre: none. Post: as constructed. Side effects: none.</remarks>
        public bool IsStaggered { get; }

        /// <summary>True while guard broken.</summary>
        /// <remarks>Pre: none. Post: as constructed. Side effects: none.</remarks>
        public bool IsGuardBroken { get; }

        /// <summary>True when roll is off cooldown and status permits rolling.</summary>
        /// <remarks>Pre: none. Post: as constructed. Side effects: none.</remarks>
        public bool CanRoll { get; }

        /// <summary>True when currently holding block.</summary>
        /// <remarks>Pre: none. Post: as constructed. Side effects: none.</remarks>
        public bool IsBlocking { get; }

        /// <summary>True when currently winding up a move.</summary>
        /// <remarks>Pre: none. Post: as constructed. Side effects: none.</remarks>
        public bool IsWindingUp { get; }

        /// <summary>True when the AI's counter-stance is off cooldown and ready to enter (GD-02).</summary>
        /// <remarks>Pre: none. Post: as constructed. Side effects: none.</remarks>
        public bool CanCounterStance { get; }

        /// <summary>True while actively holding a telegraphed counter-stance (GD-02).</summary>
        /// <remarks>Pre: none. Post: as constructed. Side effects: none.</remarks>
        public bool IsInCounterStance { get; }
    }

    /// <summary>
    /// Pure deterministic operation rules for the 4-tier computer player AI.
    /// REQ: docs/design/combat.md#電腦玩家-ai.
    /// </summary>
    /// <remarks>
    /// Zero-allocation pure functions driven by a dedicated AI <see cref="Pcg32"/> stream so combat hit/crit
    /// determinism is unaffected.
    /// Pre: per method. Post: deterministic results per method contract. Side effects: none.
    /// </remarks>
    public static class ComputerPlayerAi
    {
        /// <summary>Evaluates defensive action (block, perfect block, dodge roll) against a telegraphed threat.</summary>
        /// <remarks>
        /// Pre: nowMs >= 0; perfectBlockWindowMs >= 0; perfectDodgeWindowMs >= 0; rollInvulnerableMs >= 0.
        /// Post: returns None until ReactionDelayMs has elapsed since WindupStartedAtMs (without advancing aiRng);
        ///       once elapsed, commits a deterministic plan per ThreatKey and returns the tick's defense action.
        /// Side effects: updates committedThreatKey, plan, and advances aiRng once per committed threat.
        /// </remarks>
        public static ComputerAiDefenseAction EvaluateDefense(
            in ComputerAiProfile profile,
            in ComputerAiUnitState self,
            in ComputerAiThreat threat,
            long nowMs,
            int perfectBlockWindowMs,
            int perfectDodgeWindowMs,
            int rollInvulnerableMs,
            ref long committedThreatKey,
            ref ComputerAiDefensePlan plan,
            ref Pcg32 aiRng)
        {
            Contract.Requires(nowMs >= 0, "nowMs must be >= 0");
            Contract.Requires(perfectBlockWindowMs >= 0 && perfectDodgeWindowMs >= 0 && rollInvulnerableMs >= 0,
                "windows must be >= 0");

            if (!profile.CanDefend || self.IsStaggered || self.IsGuardBroken || threat.AttackerId == CombatAi.NoTarget)
            {
                committedThreatKey = 0;
                plan = ComputerAiDefensePlan.Uncommitted;
                return ComputerAiDefenseAction.None;
            }

            if (self.IsInCounterStance)
            {
                return ComputerAiDefenseAction.HoldBlock;
            }

            bool stanceSafe = profile.StanceSafeLimitPermille == 0 ||
                (long)self.StanceGauge * 1000L < (long)self.StanceCapacity * profile.StanceSafeLimitPermille;

            if (threat.ThreatKey != committedThreatKey)
            {
                if (nowMs - threat.WindupStartedAtMs < profile.ReactionDelayMs)
                {
                    return ComputerAiDefenseAction.None;
                }

                committedThreatKey = threat.ThreatKey;
                plan = CommitPlan(in profile, in self, stanceSafe, ref aiRng);
            }

            long remainingMs = threat.WindupEndsAtMs - nowMs;
            switch (plan)
            {
                case ComputerAiDefensePlan.Block:
                    return stanceSafe && !self.IsWindingUp
                        ? ComputerAiDefenseAction.HoldBlock
                        : ComputerAiDefenseAction.None;

                case ComputerAiDefensePlan.CounterStance:
                    if (stanceSafe && !self.IsWindingUp && self.CanCounterStance)
                    {
                        plan = ComputerAiDefensePlan.None;
                        return ComputerAiDefenseAction.EnterCounterStance;
                    }

                    return ComputerAiDefenseAction.None;

                case ComputerAiDefensePlan.Dodge:
                    if (self.CanRoll && remainingMs < rollInvulnerableMs)
                    {
                        plan = ComputerAiDefensePlan.None;
                        return ComputerAiDefenseAction.DodgeRoll;
                    }

                    return ComputerAiDefenseAction.None;

                default:
                    return ComputerAiDefenseAction.None;
            }
        }

        private static ComputerAiDefensePlan CommitPlan(in ComputerAiProfile profile, in ComputerAiUnitState self,
            bool stanceSafe, ref Pcg32 aiRng)
        {
            // REQ: docs/design/combat.md#電腦玩家-ai (GD-02) — AI never performs random perfect dodges.
            if (self.CanRoll && profile.DodgeChancePercent > 0 && aiRng.NextInt(0, 100) < profile.DodgeChancePercent)
            {
                return ComputerAiDefensePlan.Dodge;
            }

            if (stanceSafe && !self.IsWindingUp && profile.BlockChancePercent > 0 &&
                aiRng.NextInt(0, 100) < profile.BlockChancePercent)
            {
                if (self.CanCounterStance && profile.PerfectBlockChancePercent > 0 &&
                    aiRng.NextInt(0, 100) < profile.PerfectBlockChancePercent)
                {
                    return ComputerAiDefensePlan.CounterStance;
                }

                return ComputerAiDefensePlan.Block;
            }

            return ComputerAiDefensePlan.None;
        }

        /// <summary>Scores a hostile move combining raw power, elemental/defense estimate, and stagger/low-HP priority.</summary>
        /// <remarks>
        /// Pre: rawPower >= 0; estimatedDamage >= 0.
        /// Post: >= 0; equals rawPower when profile.WeaknessWeightPermille == 0.
        /// Side effects: none.
        /// </remarks>
        public static long ScoreHostileMove(in ComputerAiProfile profile, int rawPower, int estimatedDamage,
            bool targetStaggered, bool targetLowHp)
        {
            Contract.Requires(rawPower >= 0 && estimatedDamage >= 0, "power and damage must be >= 0");
            if (profile.WeaknessWeightPermille == 0)
            {
                return rawPower;
            }

            long baseScore = ((1000L - profile.WeaknessWeightPermille) * rawPower +
                (long)profile.WeaknessWeightPermille * estimatedDamage) / 1000L;
            if ((targetStaggered || targetLowHp) && profile.StaggerFocusBonusPermille > 0)
            {
                baseScore = baseScore * (1000L + profile.StaggerFocusBonusPermille) / 1000L;
            }

            return math.max(0L, baseScore);
        }

        /// <summary>Computes effective target-priority distance (smaller is preferred).</summary>
        /// <remarks>
        /// Pre: distanceM >= 0.
        /// Post: >= 0; equals distanceM when neither staggered nor low-HP, or when StaggerFocusBonusPermille == 0.
        /// Side effects: none.
        /// </remarks>
        public static double ScoreTargetPriority(in ComputerAiProfile profile, double distanceM, bool isStaggered,
            bool isLowHp)
        {
            Contract.Requires(distanceM >= 0.0, "distanceM must be >= 0");
            if ((!isStaggered && !isLowHp) || profile.StaggerFocusBonusPermille == 0)
            {
                return distanceM;
            }

            double discount = 1.0 - profile.StaggerFocusBonusPermille / 2000.0;
            return distanceM * math.max(0.25, discount);
        }

        /// <summary>Returns whether a master unit should switch to an alternate moveset source.</summary>
        /// <remarks>
        /// Pre: currentBestScore >= 0; altBestScore >= 0.
        /// Post: false if !altHasReady; true if !currentHasReady &amp;&amp; altHasReady; otherwise true when altBestScore
        ///       exceeds currentBestScore by MoveSetSwitchThresholdPermille.
        /// Side effects: none.
        /// </remarks>
        public static bool ShouldSwitchMasterMoveSet(in ComputerAiProfile profile, long currentBestScore,
            long altBestScore, bool currentHasReady, bool altHasReady)
        {
            Contract.Requires(currentBestScore >= 0 && altBestScore >= 0, "scores must be >= 0");
            if (!altHasReady)
            {
                return false;
            }

            if (!currentHasReady)
            {
                return true;
            }

            if (profile.WeaknessWeightPermille == 0 || currentBestScore == 0)
            {
                return altBestScore > currentBestScore;
            }

            long required = currentBestScore * (1000L + profile.MoveSetSwitchThresholdPermille) / 1000L;
            return altBestScore > required;
        }

        /// <summary>Returns whether an eligible adult unit should trigger Overload at current HP.</summary>
        /// <remarks>
        /// Pre: maxHp >= 1; 0 &lt;= hp &lt;= maxHp.
        /// Post: true iff OverloadHpBelowPercent &gt; 0 and hp * 100 &lt; OverloadHpBelowPercent * maxHp (with hp &gt; 0).
        /// Side effects: none.
        /// </remarks>
        public static bool ShouldTriggerOverload(in ComputerAiProfile profile, int hp, int maxHp)
        {
            Contract.Requires(maxHp >= 1 && hp >= 0 && hp <= maxHp, "invalid hp/maxHp");
            if (profile.OverloadHpBelowPercent <= 0 || hp <= 0)
            {
                return false;
            }

            return (long)hp * 100L < (long)profile.OverloadHpBelowPercent * maxHp;
        }
    }
}
