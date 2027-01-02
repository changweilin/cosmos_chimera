using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Cosmimera.Combat;
using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Cosmimera.GameData;

namespace Cosmimera.Net.Runtime.Model
{
    /// <summary>Action categories supported by the host-authoritative co-op battle simulation (P6-04).</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum CoopCommandKind
    {
        /// <summary>Standard offensive attack against the boss.</summary>
        Attack = 0,

        /// <summary>Higher-potency skill attack against the boss.</summary>
        Skill = 1,

        /// <summary>Restores HP to a living ally or self.</summary>
        Heal = 2,

        /// <summary>Raises guard to halve the next incoming boss hit.</summary>
        Guard = 3,

        /// <summary>Revives a downed ally with partial HP (channelled when RescueChannelTicks &gt; 0).</summary>
        ReviveAlly = 4,

        /// <summary>Cancels the actor's active ally rescue channel (GD-10).</summary>
        CancelRescue = 5,
    }

    /// <summary>Reason a submitted co-op combat command was rejected by the host authority.</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum CoopCommandRejectReason
    {
        /// <summary>Command was accepted.</summary>
        None = 0,

        /// <summary>Battle has already ended (victory or wipe).</summary>
        BattleNotActive = 1,

        /// <summary>Acting peer id is not registered in this battle.</summary>
        UnknownActor = 2,

        /// <summary>Acting participant is downed and cannot act.</summary>
        ActorDowned = 3,

        /// <summary>Target peer id does not exist for an ally-targeted command.</summary>
        UnknownTarget = 4,

        /// <summary>Target state is incompatible with the command (e.g. healing downed ally or reviving living ally).</summary>
        InvalidTargetState = 5,

        /// <summary>Sequence number is not strictly greater than the actor's last accepted sequence.</summary>
        StaleSequence = 6,

        /// <summary>Client tick is negative or earlier than the last processed server tick.</summary>
        InvalidTick = 7,

        /// <summary>Actor is still on command cooldown.</summary>
        CooldownActive = 8,

        /// <summary>Command power or kind is out of allowed bounds.</summary>
        InvalidPayload = 9,
    }

    /// <summary>Immutable player combat command submitted to <see cref="CoopBattleAuthority"/>.</summary>
    /// <remarks>Pre: build through constructor. Post: immutable. Side effects: none.</remarks>
    public readonly struct CoopCombatCommand
    {
        /// <summary>Creates a non-elemental co-op combat command.</summary>
        /// <remarks>
        /// Pre: commandId &gt;= 0.
        /// Post: properties equal arguments; HasElement == false.
        /// Side effects: none.
        /// </remarks>
        public CoopCombatCommand(
            int commandId,
            int actorPeerId,
            int targetId,
            CoopCommandKind kind,
            int clientTick,
            int sequenceNumber,
            int basePower)
        {
            Contract.Requires(commandId >= 0, "commandId must be >= 0");
            CommandId = commandId;
            ActorPeerId = actorPeerId;
            TargetId = targetId;
            Kind = kind;
            ClientTick = clientTick;
            SequenceNumber = sequenceNumber;
            BasePower = basePower;
            HasElement = false;
            Element = Element.Metal;
            AilmentBuildup = 0;
        }

        /// <summary>Creates an elemental co-op combat command capable of priming/triggering cross-player synergies (GD-10).</summary>
        /// <remarks>
        /// Pre: commandId &gt;= 0; element defined; ailmentBuildup in 0..1000.
        /// Post: properties equal arguments; HasElement == true.
        /// Side effects: none.
        /// </remarks>
        public CoopCombatCommand(
            int commandId,
            int actorPeerId,
            int targetId,
            CoopCommandKind kind,
            int clientTick,
            int sequenceNumber,
            int basePower,
            Element element,
            int ailmentBuildup = 100)
        {
            Contract.Requires(commandId >= 0, "commandId must be >= 0");
            Contract.Requires(element >= Element.Metal && element <= Element.Shadow, "undefined Element");
            Contract.Requires(ailmentBuildup >= 0 && ailmentBuildup <= 1000, "ailmentBuildup must be 0..1000");
            CommandId = commandId;
            ActorPeerId = actorPeerId;
            TargetId = targetId;
            Kind = kind;
            ClientTick = clientTick;
            SequenceNumber = sequenceNumber;
            BasePower = basePower;
            HasElement = true;
            Element = element;
            AilmentBuildup = ailmentBuildup;
        }

        /// <summary>Unique command identifier used as final deterministic tie-breaker.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int CommandId { get; }

        /// <summary>Peer id of the player issuing the command.</summary>
        /// <remarks>Pre: none. Post: any int. Side effects: none.</remarks>
        public int ActorPeerId { get; }

        /// <summary>Target peer id for ally commands, or -1 for boss-targeted/self commands.</summary>
        /// <remarks>Pre: none. Post: any int. Side effects: none.</remarks>
        public int TargetId { get; }

        /// <summary>Command kind.</summary>
        /// <remarks>Pre: none. Post: CoopCommandKind value. Side effects: none.</remarks>
        public CoopCommandKind Kind { get; }

        /// <summary>Client simulation tick when the command was issued.</summary>
        /// <remarks>Pre: none. Post: any int. Side effects: none.</remarks>
        public int ClientTick { get; }

        /// <summary>Per-actor strictly increasing command sequence number.</summary>
        /// <remarks>Pre: none. Post: any int. Side effects: none.</remarks>
        public int SequenceNumber { get; }

        /// <summary>Base potency of the attack, skill, or heal.</summary>
        /// <remarks>Pre: none. Post: any int. Side effects: none.</remarks>
        public int BasePower { get; }

        /// <summary>True if this command carries an elemental attribute for boss reactions and synergies (GD-10).</summary>
        /// <remarks>Pre: none. Post: boolean. Side effects: none.</remarks>
        public bool HasElement { get; }

        /// <summary>Element of this command when <see cref="HasElement"/> is true.</summary>
        /// <remarks>Pre: none. Post: defined Element. Side effects: none.</remarks>
        public Element Element { get; }

        /// <summary>Base ailment buildup applied on hit when <see cref="HasElement"/> is true.</summary>
        /// <remarks>Pre: none. Post: 0..1000. Side effects: none.</remarks>
        public int AilmentBuildup { get; }
    }

    /// <summary>Validation outcome returned immediately by <see cref="CoopBattleAuthority.SubmitCommand"/>.</summary>
    /// <remarks>Pre: created by CoopBattleAuthority. Post: immutable. Side effects: none.</remarks>
    public readonly struct CoopCommandValidation
    {
        /// <summary>Constructs a command validation result.</summary>
        /// <remarks>
        /// Pre: isAccepted iff rejectReason == CoopCommandRejectReason.None.
        /// Post: properties equal arguments.
        /// Side effects: none.
        /// </remarks>
        public CoopCommandValidation(bool isAccepted, CoopCommandRejectReason rejectReason, in CoopCombatCommand command)
        {
            Contract.Requires(isAccepted == (rejectReason == CoopCommandRejectReason.None),
                "isAccepted must match RejectReason == None");
            IsAccepted = isAccepted;
            RejectReason = rejectReason;
            Command = command;
        }

        /// <summary>Whether the command was accepted into the pending authoritative queue.</summary>
        /// <remarks>Pre: none. Post: boolean. Side effects: none.</remarks>
        public bool IsAccepted { get; }

        /// <summary>Rejection reason, or None when accepted.</summary>
        /// <remarks>Pre: none. Post: defined CoopCommandRejectReason. Side effects: none.</remarks>
        public CoopCommandRejectReason RejectReason { get; }

        /// <summary>The evaluated command.</summary>
        /// <remarks>Pre: none. Post: equals submitted command. Side effects: none.</remarks>
        public CoopCombatCommand Command { get; }
    }

    /// <summary>Synchronized authoritative event categories broadcast from host to clients.</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum CoopSyncEventKind
    {
        /// <summary>Command was rejected during host validation.</summary>
        CommandRejected = 0,

        /// <summary>Damage was applied to the boss or a participant.</summary>
        DamageDealt = 1,

        /// <summary>Healing or revive HP was applied to a participant.</summary>
        HealingApplied = 2,

        /// <summary>Participant raised guard stance.</summary>
        GuardRaised = 3,

        /// <summary>Participant HP reached 0.</summary>
        ActorDowned = 4,

        /// <summary>Boss HP reached 0; co-op party won.</summary>
        BossDefeated = 5,

        /// <summary>All participants are downed; co-op party lost.</summary>
        PartyWiped = 6,

        /// <summary>Deterministic reward distribution completed.</summary>
        RewardsDistributed = 7,

        /// <summary>Boss stagger gauge filled; boss entered staggered window (GD-10).</summary>
        BossStaggered = 8,

        /// <summary>Two distinct players triggered a cross-element reaction and both gained overload gauge (GD-10).</summary>
        CrossPlayerElementalSynergy = 9,

        /// <summary>Actor started channeling an interruptible rescue on a downed ally (GD-10).</summary>
        RescueChannelStarted = 10,

        /// <summary>Actor's rescue channel was interrupted; Amount holds AllyRescueInterruptReason (GD-10).</summary>
        RescueChannelInterrupted = 11,

        /// <summary>Actor finished channeling a rescue and revived TargetId (GD-10).</summary>
        RescueChannelCompleted = 12,

        /// <summary>Boss MaxHP and stagger capacity were dynamically rescaled; Amount holds active player count (GD-10).</summary>
        BossScalingUpdated = 13,
    }

    /// <summary>Authoritative sync event emitted during co-op simulation.</summary>
    /// <remarks>Pre: created by CoopBattleAuthority. Post: immutable. Side effects: none.</remarks>
    public readonly struct CoopSyncEvent
    {
        /// <summary>Constructs a co-op sync event.</summary>
        /// <remarks>
        /// Pre: serverTick &gt;= 0; kind defined.
        /// Post: properties equal arguments.
        /// Side effects: none.
        /// </remarks>
        public CoopSyncEvent(
            int serverTick,
            CoopSyncEventKind kind,
            int actorId,
            int targetId,
            int amount,
            int remainingHp,
            CoopCommandRejectReason rejectReason = CoopCommandRejectReason.None)
        {
            Contract.Requires(serverTick >= 0, "serverTick must be >= 0");
            Contract.Requires(kind >= CoopSyncEventKind.CommandRejected && kind <= CoopSyncEventKind.BossScalingUpdated,
                "undefined CoopSyncEventKind");

            ServerTick = serverTick;
            Kind = kind;
            ActorId = actorId;
            TargetId = targetId;
            Amount = amount;
            RemainingHp = remainingHp;
            RejectReason = rejectReason;
        }

        /// <summary>Authoritative server tick when the event occurred.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int ServerTick { get; }

        /// <summary>Event category.</summary>
        /// <remarks>Pre: none. Post: defined CoopSyncEventKind. Side effects: none.</remarks>
        public CoopSyncEventKind Kind { get; }

        /// <summary>Acting peer id, or -1 for boss/system events.</summary>
        /// <remarks>Pre: none. Post: &gt;= -1. Side effects: none.</remarks>
        public int ActorId { get; }

        /// <summary>Target peer id, or -1 for boss/system events.</summary>
        /// <remarks>Pre: none. Post: &gt;= -1. Side effects: none.</remarks>
        public int TargetId { get; }

        /// <summary>Damage, heal amount, or reward count.</summary>
        /// <remarks>Pre: none. Post: any int. Side effects: none.</remarks>
        public int Amount { get; }

        /// <summary>Target remaining HP after applying this event, or -1 when not applicable.</summary>
        /// <remarks>Pre: none. Post: &gt;= -1. Side effects: none.</remarks>
        public int RemainingHp { get; }

        /// <summary>Reject reason when Kind == CommandRejected; otherwise None.</summary>
        /// <remarks>Pre: none. Post: defined CoopCommandRejectReason. Side effects: none.</remarks>
        public CoopCommandRejectReason RejectReason { get; }
    }

    /// <summary>Initial participant configuration for a co-op boss battle.</summary>
    /// <remarks>Pre: build through constructor. Post: immutable. Side effects: none.</remarks>
    public readonly struct CoopParticipantSetup
    {
        /// <summary>Creates a co-op participant setup.</summary>
        /// <remarks>
        /// Pre: peerId &gt;= 0; maxHp &gt; 0; attackStat &gt; 0; defenseStat &gt;= 0.
        /// Post: properties equal arguments.
        /// Side effects: none.
        /// </remarks>
        public CoopParticipantSetup(int peerId, int maxHp, int attackStat, int defenseStat)
        {
            Contract.Requires(peerId >= 0, "peerId must be >= 0");
            Contract.Requires(maxHp > 0, "maxHp must be > 0");
            Contract.Requires(attackStat > 0, "attackStat must be > 0");
            Contract.Requires(defenseStat >= 0, "defenseStat must be >= 0");

            PeerId = peerId;
            MaxHp = maxHp;
            AttackStat = attackStat;
            DefenseStat = defenseStat;
        }

        /// <summary>Unique peer identifier.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int PeerId { get; }

        /// <summary>Maximum HP for this participant.</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public int MaxHp { get; }

        /// <summary>Attack stat scaling offensive commands.</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public int AttackStat { get; }

        /// <summary>Defense stat mitigating boss attacks.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int DefenseStat { get; }
    }

    /// <summary>Configuration bundle for <see cref="CoopBattleAuthority"/> scaling, overload, stagger, and rescue rules (GD-10).</summary>
    /// <remarks>Pre: build via constructor, <see cref="Default"/>, <see cref="LegacyP6"/>, or <see cref="FromBalance"/>. Post: immutable. Side effects: none.</remarks>
    public sealed class CoopBattleRulesConfig
    {
        /// <summary>Legacy P6 configuration with no HP/stagger scaling and instant revive (preserves P6 test invariants).</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public static readonly CoopBattleRulesConfig LegacyP6 = new CoopBattleRulesConfig(
            dynamicScalingEnabled: false,
            new CoopTuning(
                new[] { 1000, 1000, 1000, 1000 },
                new[] { 1000, 1000, 1000, 1000 },
                crossPlayerOverloadGain: 120,
                rescueChannelTicks: 0,
                rescueChannelMs: 3000,
                rescueInterruptDamageHpPermille: 50,
                rescueReviveHpPermille: 500,
                rescueInteractionRangeMm: 3500),
            OverloadGaugeTuning.Default,
            new StaggerTuning(300, 3000, 200, 2000, 25, 150, 1500),
            staggerDurationTicks: 2,
            bossAilmentResist: 100);

        /// <summary>Default GD-10 co-op configuration matching <c>Data/balance.json#coop</c>.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public static readonly CoopBattleRulesConfig Default = new CoopBattleRulesConfig(
            dynamicScalingEnabled: true,
            CoopTuning.Default,
            OverloadGaugeTuning.Default,
            new StaggerTuning(300, 3000, 200, 2000, 25, 150, 1500),
            staggerDurationTicks: 2,
            bossAilmentResist: 100);

        /// <summary>Creates a validated co-op battle rules configuration.</summary>
        /// <remarks>
        /// Pre: tuning, overloadTuning, staggerTuning non-null; staggerDurationTicks &gt;= 1; bossAilmentResist in -200..300.
        /// Post: properties equal arguments (balanceTuning defaults to CombatBalanceTuning.Default).
        /// Side effects: none.
        /// </remarks>
        public CoopBattleRulesConfig(
            bool dynamicScalingEnabled,
            CoopTuning tuning,
            OverloadGaugeTuning overloadTuning,
            StaggerTuning staggerTuning,
            int staggerDurationTicks = 2,
            int bossAilmentResist = 100,
            CombatBalanceTuning balanceTuning = null)
        {
            Contract.Requires(tuning != null, "tuning must not be null");
            Contract.Requires(overloadTuning != null, "overloadTuning must not be null");
            Contract.Requires(staggerTuning != null, "staggerTuning must not be null");
            Contract.Requires(staggerDurationTicks >= 1 && staggerDurationTicks <= 60, "staggerDurationTicks must be 1..60");
            Contract.Requires(bossAilmentResist >= -DamageModel.ResistClamp && bossAilmentResist <= DamageModel.ResistClamp,
                "bossAilmentResist out of range");

            DynamicScalingEnabled = dynamicScalingEnabled;
            Tuning = tuning;
            OverloadTuning = overloadTuning;
            StaggerTuning = staggerTuning;
            StaggerDurationTicks = staggerDurationTicks;
            BossAilmentResist = bossAilmentResist;
            BalanceTuning = balanceTuning ?? CombatBalanceTuning.Default;
        }

        /// <summary>Combat balance tuning (used for BOSS percent-HP ailment normalization).</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public CombatBalanceTuning BalanceTuning { get; }

        /// <summary>Builds a GD-10 co-op rules config directly from loaded <see cref="CombatBalance"/>.</summary>
        /// <remarks>Pre: balance != null. Post: non-null with DynamicScalingEnabled == true. Side effects: allocates instance.</remarks>
        public static CoopBattleRulesConfig FromBalance(CombatBalance balance)
        {
            Contract.Requires(balance != null, "balance must not be null");
            return new CoopBattleRulesConfig(
                dynamicScalingEnabled: true,
                balance.Coop,
                balance.OverloadGauge,
                balance.Stagger,
                staggerDurationTicks: 2,
                bossAilmentResist: 100,
                balanceTuning: balance.Tuning);
        }

        /// <summary>True to scale boss MaxHP and stagger capacity by active player count.</summary>
        /// <remarks>Pre: none. Post: boolean. Side effects: none.</remarks>
        public bool DynamicScalingEnabled { get; }

        /// <summary>Co-op scaling, synergy overload, and rescue tuning.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public CoopTuning Tuning { get; }

        /// <summary>Overload gauge capacity and per-action gains.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public OverloadGaugeTuning OverloadTuning { get; }

        /// <summary>Boss stagger gauge capacity and bonus damage tuning.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public StaggerTuning StaggerTuning { get; }

        /// <summary>Number of server ticks the boss remains staggered after gauge fills.</summary>
        /// <remarks>Pre: none. Post: 1..60. Side effects: none.</remarks>
        public int StaggerDurationTicks { get; }

        /// <summary>Boss elemental resist baseline applied to co-op ailment buildup.</summary>
        /// <remarks>Pre: none. Post: -ResistClamp..ResistClamp. Side effects: none.</remarks>
        public int BossAilmentResist { get; }
    }

    /// <summary>Recorded cross-player elemental reaction synergy event (GD-10).</summary>
    /// <remarks>Pre: created by CoopBattleAuthority. Post: immutable. Side effects: none.</remarks>
    public readonly struct CoopSynergyEvent
    {
        /// <summary>Creates a synergy event record.</summary>
        /// <remarks>
        /// Pre: serverTick &gt;= 0; primerPeerId &gt; 0; triggerPeerId &gt; 0; primerPeerId != triggerPeerId; reaction != None;
        ///      bonusDamage &gt;= 0; overloadGainPerPlayer &gt;= 0.
        /// Post: properties equal arguments.
        /// Side effects: none.
        /// </remarks>
        public CoopSynergyEvent(
            int serverTick,
            int primerPeerId,
            int triggerPeerId,
            AilmentReactionKind reaction,
            int bonusDamage,
            int overloadGainPerPlayer)
        {
            Contract.Requires(serverTick >= 0, "serverTick must be >= 0");
            Contract.Requires(primerPeerId > 0 && triggerPeerId > 0 && primerPeerId != triggerPeerId,
                "synergy requires two distinct positive peer ids");
            Contract.Requires(reaction != AilmentReactionKind.None, "reaction must not be None");
            Contract.Requires(bonusDamage >= 0, "bonusDamage must be >= 0");
            Contract.Requires(overloadGainPerPlayer >= 0, "overloadGainPerPlayer must be >= 0");

            ServerTick = serverTick;
            PrimerPeerId = primerPeerId;
            TriggerPeerId = triggerPeerId;
            Reaction = reaction;
            BonusDamage = bonusDamage;
            OverloadGainPerPlayer = overloadGainPerPlayer;
        }

        /// <summary>Authoritative server tick when the synergy fired.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int ServerTick { get; }

        /// <summary>Peer id that primed the initial ailment.</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public int PrimerPeerId { get; }

        /// <summary>Peer id that triggered the cross-element reaction.</summary>
        /// <remarks>Pre: none. Post: &gt; 0 and != PrimerPeerId. Side effects: none.</remarks>
        public int TriggerPeerId { get; }

        /// <summary>Triggered cross-element reaction kind.</summary>
        /// <remarks>Pre: none. Post: defined non-None AilmentReactionKind. Side effects: none.</remarks>
        public AilmentReactionKind Reaction { get; }

        /// <summary>Bonus reaction damage dealt to the boss.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int BonusDamage { get; }

        /// <summary>Overload gauge awarded to both primer and trigger peers.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int OverloadGainPerPlayer { get; }
    }

    /// <summary>Authoritative runtime state for one co-op participant.</summary>
    /// <remarks>Pre: created by CoopBattleAuthority. Post: tracks HP, cooldowns, overload, rescue channel, and contribution. Side effects: mutated by CoopBattleAuthority.</remarks>
    public sealed class CoopParticipantState
    {
        internal CoopParticipantState(in CoopParticipantSetup setup, OverloadGaugeTuning overloadTuning)
        {
            PeerId = setup.PeerId;
            MaxHp = setup.MaxHp;
            CurrentHp = setup.MaxHp;
            AttackStat = setup.AttackStat;
            DefenseStat = setup.DefenseStat;
            LastSequence = -1;
            NextActionTick = 0;
            OverloadGauge = new OverloadGauge(overloadTuning.Max, overloadTuning.SegmentCost);
            RescueTargetPeerId = -1;
            RescueStartTick = -1;
            RescueCompleteTick = -1;
            IsConnected = true;
        }

        /// <summary>Unique peer identifier.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int PeerId { get; }

        /// <summary>Maximum HP.</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public int MaxHp { get; }

        /// <summary>Current HP in [0, MaxHp].</summary>
        /// <remarks>Pre: none. Post: 0 &lt;= CurrentHp &lt;= MaxHp. Side effects: none.</remarks>
        public int CurrentHp { get; internal set; }

        /// <summary>Attack stat.</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public int AttackStat { get; }

        /// <summary>Defense stat.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int DefenseStat { get; }

        /// <summary>Whether guard stance is active for the next incoming boss hit.</summary>
        /// <remarks>Pre: none. Post: boolean. Side effects: none.</remarks>
        public bool IsGuarding { get; internal set; }

        /// <summary>True iff CurrentHp == 0.</summary>
        /// <remarks>Pre: none. Post: equals CurrentHp == 0. Side effects: none.</remarks>
        public bool IsDowned => CurrentHp <= 0;

        /// <summary>Whether this participant is currently connected to the co-op session (GD-10).</summary>
        /// <remarks>Pre: none. Post: boolean. Side effects: none.</remarks>
        public bool IsConnected { get; internal set; }

        /// <summary>Highest accepted command sequence number from this peer, or -1 before first command.</summary>
        /// <remarks>Pre: none. Post: &gt;= -1. Side effects: none.</remarks>
        public int LastSequence { get; internal set; }

        /// <summary>Earliest server tick at which this peer may execute another command.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int NextActionTick { get; internal set; }

        /// <summary>Cumulative authoritative damage dealt to the boss.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int TotalDamageDealt { get; internal set; }

        /// <summary>Cumulative authoritative healing/revive HP contributed to allies.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int TotalHealingDone { get; internal set; }

        /// <summary>Number of accepted commands executed by this peer.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int CommandsExecuted { get; internal set; }

        /// <summary>Authoritative overload gauge for this participant (GD-10).</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public OverloadGauge OverloadGauge { get; }

        /// <summary>Current accumulated overload gauge value (GD-10).</summary>
        /// <remarks>Pre: none. Post: 0..OverloadMax. Side effects: none.</remarks>
        public int OverloadCurrent => OverloadGauge.Current;

        /// <summary>Maximum overload gauge capacity (GD-10).</summary>
        /// <remarks>Pre: none. Post: &gt;= 1. Side effects: none.</remarks>
        public int OverloadMax => OverloadGauge.Max;

        /// <summary>Number of ready overload segments (GD-10).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int OverloadSegments => OverloadGauge.AvailableSegments;

        /// <summary>Total cross-player elemental synergies this participant contributed to (GD-10).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int CrossPlayerSynergyCount { get; internal set; }

        /// <summary>True while this participant is channeling a rescue on a downed ally (GD-10).</summary>
        /// <remarks>Pre: none. Post: boolean. Side effects: none.</remarks>
        public bool IsChannelingRescue { get; internal set; }

        /// <summary>Peer id being rescued, or -1 when idle (GD-10).</summary>
        /// <remarks>Pre: none. Post: &gt;= -1. Side effects: none.</remarks>
        public int RescueTargetPeerId { get; internal set; }

        /// <summary>Server tick when the current rescue channel began, or -1 when idle (GD-10).</summary>
        /// <remarks>Pre: none. Post: &gt;= -1. Side effects: none.</remarks>
        public int RescueStartTick { get; internal set; }

        /// <summary>Server tick when the current rescue channel completes, or -1 when idle (GD-10).</summary>
        /// <remarks>Pre: none. Post: &gt;= -1. Side effects: none.</remarks>
        public int RescueCompleteTick { get; internal set; }

        /// <summary>Remaining server ticks until the current rescue channel finishes (0 when idle or ready).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int RescueRemainingTicks(int serverTick) =>
            IsChannelingRescue && RescueCompleteTick > serverTick ? RescueCompleteTick - serverTick : 0;

        internal void ClearRescueChannel()
        {
            IsChannelingRescue = false;
            RescueTargetPeerId = -1;
            RescueStartTick = -1;
            RescueCompleteTick = -1;
        }
    }

    /// <summary>Total reward pool to be deterministically distributed after a co-op victory.</summary>
    /// <remarks>Pre: build through constructor. Post: immutable. Side effects: none.</remarks>
    public readonly struct CoopRewardPool
    {
        /// <summary>Creates a co-op reward pool.</summary>
        /// <remarks>
        /// Pre: totalExp &gt;= 0; totalCurrency &gt;= 0; bonusItemCount &gt;= 0; baseParticipationShare in [0f, 1f].
        /// Post: properties equal arguments.
        /// Side effects: none.
        /// </remarks>
        public CoopRewardPool(int totalExp, int totalCurrency, int bonusItemCount, float baseParticipationShare = 0.4f)
        {
            Contract.Requires(totalExp >= 0, "totalExp must be >= 0");
            Contract.Requires(totalCurrency >= 0, "totalCurrency must be >= 0");
            Contract.Requires(bonusItemCount >= 0, "bonusItemCount must be >= 0");
            Contract.Requires(baseParticipationShare >= 0f && baseParticipationShare <= 1f,
                "baseParticipationShare must be in [0, 1]");

            TotalExp = totalExp;
            TotalCurrency = totalCurrency;
            BonusItemCount = bonusItemCount;
            BaseParticipationShare = baseParticipationShare;
        }

        /// <summary>Total experience points to divide among participants.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int TotalExp { get; }

        /// <summary>Total currency to divide among participants.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int TotalCurrency { get; }

        /// <summary>Total discrete bonus items to allocate deterministically.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int BonusItemCount { get; }

        /// <summary>Fraction of EXP/currency guaranteed as an equal participation split (remainder weighted by contribution).</summary>
        /// <remarks>Pre: none. Post: in [0, 1]. Side effects: none.</remarks>
        public float BaseParticipationShare { get; }
    }

    /// <summary>Deterministic reward payout allocated to one co-op participant.</summary>
    /// <remarks>Pre: created by CoopBattleAuthority.DistributeRewards. Post: immutable. Side effects: none.</remarks>
    public readonly struct CoopPlayerReward
    {
        /// <summary>Creates a participant reward allocation.</summary>
        /// <remarks>
        /// Pre: peerId &gt;= 0; exp &gt;= 0; currency &gt;= 0; bonusItems &gt;= 0; contributionWeight in [0f, 1f].
        /// Post: properties equal arguments.
        /// Side effects: none.
        /// </remarks>
        public CoopPlayerReward(int peerId, int exp, int currency, int bonusItems, float contributionWeight)
        {
            Contract.Requires(peerId >= 0, "peerId must be >= 0");
            Contract.Requires(exp >= 0, "exp must be >= 0");
            Contract.Requires(currency >= 0, "currency must be >= 0");
            Contract.Requires(bonusItems >= 0, "bonusItems must be >= 0");
            Contract.Requires(contributionWeight >= 0f && contributionWeight <= 1.0001f,
                "contributionWeight must be in [0, 1]");

            PeerId = peerId;
            Exp = exp;
            Currency = currency;
            BonusItems = bonusItems;
            ContributionWeight = contributionWeight;
        }

        /// <summary>Receiving peer id.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int PeerId { get; }

        /// <summary>Allocated experience points.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int Exp { get; }

        /// <summary>Allocated currency.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int Currency { get; }

        /// <summary>Allocated discrete bonus items.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int BonusItems { get; }

        /// <summary>Normalized contribution weight in [0, 1].</summary>
        /// <remarks>Pre: none. Post: in [0, 1]. Side effects: none.</remarks>
        public float ContributionWeight { get; }
    }

    /// <summary>Host-authoritative co-op battle command processor, sync event producer, and deterministic reward allocator (P6-04).</summary>
    /// <remarks>
    /// Pre: construct with valid seed, positive boss HP, and 1..4 unique participants.
    /// Post: all random rolls use <see cref="Pcg32"/> so identical command sequences produce bit-identical results.
    /// Side effects: mutates battle state and sync event log.
    /// </remarks>
    public sealed class CoopBattleAuthority
    {
        private const ulong CoopRngStream = 0x434F4F50UL;
        private readonly List<CoopParticipantState> _participants = new List<CoopParticipantState>(4);
        private readonly List<CoopParticipantState> _participantsByPeerId = new List<CoopParticipantState>(4);
        private readonly Dictionary<int, CoopParticipantState> _byPeerId = new Dictionary<int, CoopParticipantState>(4);
        private readonly List<CoopCombatCommand> _pendingCommands = new List<CoopCombatCommand>(16);
        private readonly List<CoopSyncEvent> _events = new List<CoopSyncEvent>(32);
        private readonly List<CoopSynergyEvent> _synergyHistory = new List<CoopSynergyEvent>(16);
        private readonly ReadOnlyCollection<CoopParticipantState> _participantsView;
        private readonly ReadOnlyCollection<CoopSyncEvent> _eventsView;
        private readonly ReadOnlyCollection<CoopSynergyEvent> _synergyView;
        private readonly CoopBattleRulesConfig _rules;
        private readonly AilmentBook _bossAilments;
        private readonly int _bossDefense;
        private readonly int _commandCooldownTicks;
        private Pcg32 _rng;

        /// <summary>Creates a legacy P6 host-authoritative co-op battle instance (no dynamic scaling, instant revive).</summary>
        /// <remarks>
        /// Pre: bossMaxHp &gt; 0; bossDefense &gt;= 0; participants != null with 1..4 unique PeerIds; commandCooldownTicks &gt;= 0.
        /// Post: IsActive == true; BossHp == bossMaxHp; CurrentServerTick == 0; Pcg32 seeded deterministically.
        /// Side effects: allocates participant and command buffers.
        /// </remarks>
        public CoopBattleAuthority(
            ulong seed,
            int bossMaxHp,
            int bossDefense,
            IReadOnlyList<CoopParticipantSetup> participants,
            int commandCooldownTicks = 2)
            : this(seed, bossMaxHp, bossDefense, participants, CoopBattleRulesConfig.LegacyP6, commandCooldownTicks)
        {
        }

        /// <summary>Creates a GD-10 host-authoritative co-op battle instance with dynamic scaling, boss stagger, synergies, and interruptible rescue.</summary>
        /// <remarks>
        /// Pre: baseBossMaxHp &gt; 0; bossDefense &gt;= 0; participants != null with 1..4 unique PeerIds; rules != null; commandCooldownTicks &gt;= 0.
        /// Post: IsActive == true; BossMaxHp scaled by ActivePlayerCount when rules.DynamicScalingEnabled; CurrentServerTick == 0.
        /// Side effects: allocates participant, synergy, and command buffers.
        /// </remarks>
        public CoopBattleAuthority(
            ulong seed,
            int baseBossMaxHp,
            int bossDefense,
            IReadOnlyList<CoopParticipantSetup> participants,
            CoopBattleRulesConfig rules,
            int commandCooldownTicks = 2)
        {
            Contract.Requires(baseBossMaxHp > 0, "baseBossMaxHp must be > 0");
            Contract.Requires(bossDefense >= 0, "bossDefense must be >= 0");
            Contract.Requires(participants != null && participants.Count >= 1 && participants.Count <= 4,
                "co-op participants must be 1..4");
            Contract.Requires(rules != null, "rules must not be null");
            Contract.Requires(commandCooldownTicks >= 0, "commandCooldownTicks must be >= 0");

            _rules = rules;
            BaseBossMaxHp = baseBossMaxHp;
            ActivePlayerCount = participants.Count;
            BossMaxHp = rules.DynamicScalingEnabled
                ? rules.Tuning.ScaleBossHp(baseBossMaxHp, ActivePlayerCount)
                : baseBossMaxHp;
            BossHp = BossMaxHp;
            int baseStaggerCap = rules.StaggerTuning.CapacityHp(baseBossMaxHp);
            BossStaggerCapacity = rules.DynamicScalingEnabled
                ? rules.Tuning.ScaleBossStaggerCapacity(baseStaggerCap, ActivePlayerCount)
                : baseStaggerCap;
            _bossAilments = new AilmentBook(isBoss: true, tuning: rules.BalanceTuning);
            if (rules.DynamicScalingEnabled)
            {
                _bossAilments.CoopHpScalePermille = rules.Tuning.BossHpPermille(ActivePlayerCount);
            }

            _bossDefense = bossDefense;
            _commandCooldownTicks = commandCooldownTicks;
            _rng = new Pcg32(seed, CoopRngStream);

            for (int i = 0; i < participants.Count; i++)
            {
                var state = new CoopParticipantState(participants[i], rules.OverloadTuning);
                Contract.Requires(!_byPeerId.ContainsKey(state.PeerId), "duplicate participant PeerId");
                _participants.Add(state);
                _participantsByPeerId.Add(state);
                _byPeerId.Add(state.PeerId, state);
            }

            _participantsByPeerId.Sort((a, b) => a.PeerId.CompareTo(b.PeerId));
            _participantsView = _participants.AsReadOnly();
            _eventsView = _events.AsReadOnly();
            _synergyView = _synergyHistory.AsReadOnly();
            IsActive = true;
        }

        /// <summary>Unscaled solo baseline boss MaxHP (GD-10).</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public int BaseBossMaxHp { get; }

        /// <summary>Active co-op player count driving boss HP and stagger scaling (GD-10).</summary>
        /// <remarks>Pre: none. Post: 1..4. Side effects: none.</remarks>
        public int ActivePlayerCount { get; private set; }

        /// <summary>Whether dynamic player-count scaling is enabled on this battle instance (GD-10).</summary>
        /// <remarks>Pre: none. Post: boolean. Side effects: none.</remarks>
        public bool DynamicScalingEnabled => _rules.DynamicScalingEnabled;

        /// <summary>Maximum HP of the co-op boss (scaled by active player count when dynamic scaling is enabled).</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public int BossMaxHp { get; private set; }

        /// <summary>Current remaining HP of the co-op boss.</summary>
        /// <remarks>Pre: none. Post: 0 &lt;= BossHp &lt;= BossMaxHp. Side effects: none.</remarks>
        public int BossHp { get; private set; }

        /// <summary>Current accumulated boss stagger gauge (GD-10).</summary>
        /// <remarks>Pre: none. Post: 0..BossStaggerCapacity. Side effects: none.</remarks>
        public int BossStaggerGauge { get; private set; }

        /// <summary>Maximum boss stagger gauge capacity scaled by active player count (GD-10).</summary>
        /// <remarks>Pre: none. Post: &gt;= 1. Side effects: none.</remarks>
        public int BossStaggerCapacity { get; private set; }

        /// <summary>True while the boss is staggered and taking bonus damage (GD-10).</summary>
        /// <remarks>Pre: none. Post: boolean. Side effects: none.</remarks>
        public bool BossIsStaggered { get; private set; }

        /// <summary>Server tick when the current boss stagger ends (GD-10).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int BossStaggeredUntilTick { get; private set; }

        /// <summary>True if at least one cross-player elemental synergy has occurred in this battle (GD-10).</summary>
        /// <remarks>Pre: none. Post: boolean. Side effects: none.</remarks>
        public bool HasSynergy => _synergyHistory.Count > 0;

        /// <summary>Most recent cross-player elemental synergy event, or default when none has fired (GD-10).</summary>
        /// <remarks>Pre: none. Post: valid when HasSynergy is true. Side effects: none.</remarks>
        public CoopSynergyEvent LastSynergy => _synergyHistory.Count > 0 ? _synergyHistory[_synergyHistory.Count - 1] : default;

        /// <summary>Chronological history of cross-player elemental synergy events (GD-10).</summary>
        /// <remarks>Pre: none. Post: non-null read-only view. Side effects: none.</remarks>
        public IReadOnlyList<CoopSynergyEvent> SynergyHistory => _synergyView;

        /// <summary>Boss ailment book tracking active elemental primers and owners (GD-10).</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public AilmentBook BossAilments => _bossAilments;

        /// <summary>Latest processed authoritative server tick.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int CurrentServerTick { get; private set; }

        /// <summary>True while the battle is ongoing (neither boss defeated nor party wiped).</summary>
        /// <remarks>Pre: none. Post: equals !IsVictory &amp;&amp; !IsPartyWiped. Side effects: none.</remarks>
        public bool IsActive { get; private set; }

        /// <summary>True when BossHp reached 0.</summary>
        /// <remarks>Pre: none. Post: boolean. Side effects: none.</remarks>
        public bool IsVictory { get; private set; }

        /// <summary>True when all participants are downed.</summary>
        /// <remarks>Pre: none. Post: boolean. Side effects: none.</remarks>
        public bool IsPartyWiped { get; private set; }

        /// <summary>Read-only view of registered co-op participants.</summary>
        /// <remarks>Pre: none. Post: 1..4 elements. Side effects: none.</remarks>
        public IReadOnlyList<CoopParticipantState> Participants => _participantsView;

        /// <summary>Sync events emitted during the most recent tick or immediate rejection.</summary>
        /// <remarks>Pre: none. Post: non-null read-only view. Side effects: none.</remarks>
        public IReadOnlyList<CoopSyncEvent> Events => _eventsView;

        /// <summary>Dynamically rescales boss MaxHP and stagger capacity for <paramref name="activePlayerCount"/> while preserving HP/stagger ratios (GD-10).</summary>
        /// <remarks>
        /// Pre: activePlayerCount in 1..4.
        /// Post: ActivePlayerCount == activePlayerCount; when DynamicScalingEnabled, BossMaxHp and BossStaggerCapacity rescale
        ///       and BossHp/BossStaggerGauge preserve prior ratios (living boss stays &gt;= 1 HP); emits BossScalingUpdated.
        /// Side effects: mutates BossMaxHp, BossHp, BossStaggerCapacity, BossStaggerGauge, BossAilments.CoopHpScalePermille, and Events.
        /// </remarks>
        public void SetActivePlayerCount(int activePlayerCount)
        {
            Contract.Requires(activePlayerCount >= 1 && activePlayerCount <= CoopTuning.PartySizeCount,
                "activePlayerCount must be 1..4");
            if (ActivePlayerCount == activePlayerCount)
            {
                return;
            }

            ActivePlayerCount = activePlayerCount;
            if (!_rules.DynamicScalingEnabled)
            {
                return;
            }

            int oldMaxHp = BossMaxHp;
            int oldStaggerCap = BossStaggerCapacity;
            int newMaxHp = _rules.Tuning.ScaleBossHp(BaseBossMaxHp, activePlayerCount);
            int newStaggerCap = _rules.Tuning.ScaleBossStaggerCapacity(
                _rules.StaggerTuning.CapacityHp(BaseBossMaxHp), activePlayerCount);

            BossMaxHp = newMaxHp;
            if (BossHp <= 0)
            {
                BossHp = 0;
            }
            else if (BossHp >= oldMaxHp)
            {
                BossHp = newMaxHp;
            }
            else
            {
                long scaledHp = ((long)BossHp * newMaxHp + oldMaxHp / 2L) / oldMaxHp;
                BossHp = (int)Math.Clamp(scaledHp, 1L, newMaxHp);
            }

            BossStaggerCapacity = newStaggerCap;
            if (BossStaggerGauge > 0 && oldStaggerCap > 0)
            {
                long scaledStagger = ((long)BossStaggerGauge * newStaggerCap + oldStaggerCap / 2L) / oldStaggerCap;
                BossStaggerGauge = (int)Math.Clamp(scaledStagger, 0L, newStaggerCap);
            }

            _bossAilments.CoopHpScalePermille = _rules.Tuning.BossHpPermille(activePlayerCount);
            _events.Add(new CoopSyncEvent(CurrentServerTick, CoopSyncEventKind.BossScalingUpdated,
                -1, -1, activePlayerCount, BossHp));
        }

        /// <summary>Maximum allowed server/client tick accepted by co-op authority (prevents Int32 overflow).</summary>
        /// <remarks>Pre: none. Post: constant int.MaxValue - 1024. Side effects: none.</remarks>
        public const int MaxSafeTick = int.MaxValue - 1024;

        /// <summary>Maximum base power accepted from an untrusted co-op client command.</summary>
        /// <remarks>Pre: none. Post: constant 500. Side effects: none.</remarks>
        public const int MaxCommandBasePower = 500;

        /// <summary>Returns true when <paramref name="peerId"/> is registered in this battle.</summary>
        /// <remarks>Pre: none. Post: boolean. Side effects: none.</remarks>
        public bool HasParticipant(int peerId) => _byPeerId.ContainsKey(peerId);

        /// <summary>Adds a mid-fight joining participant if capacity (&lt; 4) and battle state allow (GD-10).</summary>
        /// <remarks>
        /// Pre: setup valid.
        /// Post: returns true iff added; updates ActivePlayerCount and dynamic boss scaling to connected count.
        /// Side effects: mutates participant lists, boss scaling, and Events.
        /// </remarks>
        public bool TryAddParticipant(in CoopParticipantSetup setup)
        {
            if (!IsActive || _participants.Count >= CoopTuning.PartySizeCount || _byPeerId.ContainsKey(setup.PeerId))
            {
                return false;
            }

            var state = new CoopParticipantState(setup, _rules.OverloadTuning);
            _participants.Add(state);
            _participantsByPeerId.Add(state);
            _byPeerId.Add(state.PeerId, state);
            _participantsByPeerId.Sort((a, b) => a.PeerId.CompareTo(b.PeerId));

            int connectedCount = 0;
            for (int i = 0; i < _participants.Count; i++)
            {
                if (_participants[i].IsConnected) connectedCount++;
            }

            SetActivePlayerCount(Math.Clamp(connectedCount, 1, CoopTuning.PartySizeCount));
            return true;
        }

        /// <summary>Updates a registered participant's connection state, interrupts any rescue if disconnected, and rescales boss (GD-10).</summary>
        /// <remarks>
        /// Pre: peerId registered.
        /// Post: participant.IsConnected == connected; if disconnected while channeling or targeted by rescue, emits
        ///       RescueChannelInterrupted; ActivePlayerCount updated to clamp(connectedCount, 1, 4); triggers wipe if all connected downed.
        /// Side effects: mutates participant connection/rescue state, boss scaling, wipe state, and Events.
        /// </remarks>
        public void SetParticipantConnected(int peerId, bool connected)
        {
            Contract.Requires(_byPeerId.ContainsKey(peerId), "unknown peerId");
            CoopParticipantState state = _byPeerId[peerId];
            if (state.IsConnected == connected)
            {
                return;
            }

            state.IsConnected = connected;
            if (!connected)
            {
                if (state.IsChannelingRescue)
                {
                    int targetId = state.RescueTargetPeerId;
                    state.ClearRescueChannel();
                    _events.Add(new CoopSyncEvent(CurrentServerTick, CoopSyncEventKind.RescueChannelInterrupted,
                        state.PeerId, targetId, (int)AllyRescueInterruptReason.RescuerCancelled, state.CurrentHp));
                }

                // Also cancel any active rescue channel targeting the disconnected peer.
                for (int i = 0; i < _participantsByPeerId.Count; i++)
                {
                    CoopParticipantState rescuer = _participantsByPeerId[i];
                    if (rescuer.IsChannelingRescue && rescuer.RescueTargetPeerId == peerId)
                    {
                        rescuer.ClearRescueChannel();
                        _events.Add(new CoopSyncEvent(CurrentServerTick, CoopSyncEventKind.RescueChannelInterrupted,
                            rescuer.PeerId, peerId, (int)AllyRescueInterruptReason.TargetNoLongerDowned, rescuer.CurrentHp));
                    }
                }
            }

            int connectedCount = 0;
            for (int i = 0; i < _participants.Count; i++)
            {
                if (_participants[i].IsConnected)
                {
                    connectedCount++;
                }
            }

            SetActivePlayerCount(Math.Clamp(connectedCount, 1, CoopTuning.PartySizeCount));

            if (!connected && IsActive && AreAllParticipantsDowned())
            {
                IsPartyWiped = true;
                IsActive = false;
                _events.Add(new CoopSyncEvent(CurrentServerTick, CoopSyncEventKind.PartyWiped, -1, -1, 0, 0));
            }
        }

        /// <summary>Validates and enqueues a client combat command for the next authoritative tick.</summary>
        /// <remarks>
        /// Pre: none (invalid commands are rejected gracefully with a <see cref="CoopCommandRejectReason"/>).
        /// Post: returns Accepted iff command passed all authority checks; updates actor LastSequence on acceptance.
        /// Side effects: enqueues accepted command or appends a CommandRejected sync event.
        /// </remarks>
        public CoopCommandValidation SubmitCommand(in CoopCombatCommand command)
        {
            if (!IsActive)
            {
                return Reject(command, CoopCommandRejectReason.BattleNotActive);
            }

            if (command.Kind < CoopCommandKind.Attack || command.Kind > CoopCommandKind.CancelRescue)
            {
                return Reject(command, CoopCommandRejectReason.InvalidPayload);
            }

            if (command.ClientTick < CurrentServerTick || command.ClientTick > MaxSafeTick)
            {
                return Reject(command, CoopCommandRejectReason.InvalidTick);
            }

            if (command.AilmentBuildup < 0 || command.AilmentBuildup > 1000)
            {
                return Reject(command, CoopCommandRejectReason.InvalidPayload);
            }

            if (!_byPeerId.TryGetValue(command.ActorPeerId, out CoopParticipantState actor))
            {
                return Reject(command, CoopCommandRejectReason.UnknownActor);
            }

            if (!actor.IsConnected)
            {
                return Reject(command, CoopCommandRejectReason.UnknownActor);
            }

            if (actor.IsDowned)
            {
                return Reject(command, CoopCommandRejectReason.ActorDowned);
            }

            if (command.SequenceNumber <= actor.LastSequence)
            {
                return Reject(command, CoopCommandRejectReason.StaleSequence);
            }

            if (command.Kind == CoopCommandKind.CancelRescue)
            {
                if (!actor.IsChannelingRescue)
                {
                    return Reject(command, CoopCommandRejectReason.InvalidTargetState);
                }

                actor.LastSequence = command.SequenceNumber;
                _pendingCommands.Add(command);
                return new CoopCommandValidation(true, CoopCommandRejectReason.None, command);
            }

            if (command.ClientTick < actor.NextActionTick)
            {
                return Reject(command, CoopCommandRejectReason.CooldownActive);
            }

            if ((command.Kind == CoopCommandKind.Attack || command.Kind == CoopCommandKind.Skill || command.Kind == CoopCommandKind.Heal)
                && (command.BasePower <= 0 || command.BasePower > MaxCommandBasePower))
            {
                return Reject(command, CoopCommandRejectReason.InvalidPayload);
            }

            if (command.Kind == CoopCommandKind.Heal || command.Kind == CoopCommandKind.ReviveAlly)
            {
                if (!_byPeerId.TryGetValue(command.TargetId, out CoopParticipantState target))
                {
                    return Reject(command, CoopCommandRejectReason.UnknownTarget);
                }

                if (command.Kind == CoopCommandKind.Heal && target.IsDowned)
                {
                    return Reject(command, CoopCommandRejectReason.InvalidTargetState);
                }

                if (command.Kind == CoopCommandKind.ReviveAlly &&
                    (!target.IsDowned || command.TargetId == command.ActorPeerId ||
                     (actor.IsChannelingRescue && actor.RescueTargetPeerId == command.TargetId)))
                {
                    return Reject(command, CoopCommandRejectReason.InvalidTargetState);
                }
            }

            actor.LastSequence = command.SequenceNumber;
            _pendingCommands.Add(command);
            return new CoopCommandValidation(true, CoopCommandRejectReason.None, command);
        }

        /// <summary>Deterministically sorts and resolves all queued commands for <paramref name="serverTick"/>.</summary>
        /// <remarks>
        /// Pre: serverTick &gt;= CurrentServerTick.
        /// Post: CurrentServerTick == serverTick; pending command queue cleared; Events holds events from this tick.
        /// Side effects: mutates BossHp, participant HP/cooldowns/contributions, Pcg32 state, and Events.
        /// </remarks>
        public void StepServerTick(int serverTick)
        {
            Contract.Requires(serverTick >= CurrentServerTick && serverTick <= MaxSafeTick, "serverTick must be monotonic and bounded");
            CurrentServerTick = serverTick;
            _events.Clear();

            if (!IsActive)
            {
                _pendingCommands.Clear();
                return;
            }

            if (BossIsStaggered && serverTick >= BossStaggeredUntilTick)
            {
                BossIsStaggered = false;
            }

            long nowMs = (long)serverTick * 1000L;
            _bossAilments.Step(nowMs, BossMaxHp, _rules.BossAilmentResist, _rules.BossAilmentResist,
                _rules.BossAilmentResist, _bossDefense, _bossDefense);

            if (_pendingCommands.Count > 0)
            {
                _pendingCommands.Sort(CompareCommandsDeterministic);

                for (int i = 0; i < _pendingCommands.Count && IsActive; i++)
                {
                    CoopCombatCommand cmd = _pendingCommands[i];
                    CoopParticipantState actor = _byPeerId[cmd.ActorPeerId];
                    if (actor.IsDowned)
                    {
                        _events.Add(new CoopSyncEvent(serverTick, CoopSyncEventKind.CommandRejected,
                            cmd.ActorPeerId, cmd.TargetId, 0, actor.CurrentHp, CoopCommandRejectReason.ActorDowned));
                        continue;
                    }

                    if (cmd.Kind != CoopCommandKind.CancelRescue && serverTick < actor.NextActionTick)
                    {
                        _events.Add(new CoopSyncEvent(serverTick, CoopSyncEventKind.CommandRejected,
                            cmd.ActorPeerId, cmd.TargetId, 0, actor.CurrentHp, CoopCommandRejectReason.CooldownActive));
                        continue;
                    }

                    ExecuteCommand(serverTick, actor, in cmd);
                }

                _pendingCommands.Clear();
            }

            if (IsActive)
            {
                AdvanceRescueChannels(serverTick);
            }
        }

        /// <summary>Executes an authoritative boss attack against a specific participant.</summary>
        /// <remarks>
        /// Pre: IsActive; serverTick &gt;= CurrentServerTick; targetPeerId registered; rawPower &gt; 0.
        /// Post: target HP reduced by at least 1 (halved if guarding); emits DamageDealt, optional ActorDowned and PartyWiped.
        /// Side effects: mutates target HP/guard, Pcg32 state, IsPartyWiped/IsActive, and Events.
        /// </remarks>
        public void ApplyBossAttack(int serverTick, int targetPeerId, int rawPower)
        {
            Contract.Requires(IsActive, "battle is not active");
            Contract.Requires(serverTick >= CurrentServerTick, "serverTick must be monotonic");
            Contract.Requires(_byPeerId.ContainsKey(targetPeerId), "unknown targetPeerId");
            Contract.Requires(rawPower > 0, "rawPower must be > 0");

            CurrentServerTick = serverTick;
            _events.Clear();

            CoopParticipantState target = _byPeerId[targetPeerId];
            if (target.IsDowned)
            {
                return;
            }

            float variance = 0.90f + _rng.NextFloat() * 0.20f;
            float mitigated = Math.Max(1f, (rawPower - target.DefenseStat * 0.5f) * variance);
            if (target.IsGuarding)
            {
                mitigated *= 0.5f;
                target.IsGuarding = false;
            }

            int damage = Math.Max(1, (int)Math.Round(mitigated));
            target.CurrentHp = Math.Max(0, target.CurrentHp - damage);
            target.OverloadGauge.Add(_rules.OverloadTuning.GainOnDamageTaken);
            _events.Add(new CoopSyncEvent(serverTick, CoopSyncEventKind.DamageDealt, -1, target.PeerId, damage, target.CurrentHp));

            if (target.IsChannelingRescue)
            {
                int threshold = AllyRescueChannel.InterruptDamageThreshold(target.MaxHp,
                    _rules.Tuning.RescueInterruptDamageHpPermille);
                if (target.IsDowned || damage >= threshold)
                {
                    int rescueTargetId = target.RescueTargetPeerId;
                    AllyRescueInterruptReason reason = target.IsDowned
                        ? AllyRescueInterruptReason.RescuerDowned
                        : AllyRescueInterruptReason.RescuerDamaged;
                    target.ClearRescueChannel();
                    _events.Add(new CoopSyncEvent(serverTick, CoopSyncEventKind.RescueChannelInterrupted,
                        target.PeerId, rescueTargetId, (int)reason, target.CurrentHp));
                }
            }

            if (target.IsDowned)
            {
                _events.Add(new CoopSyncEvent(serverTick, CoopSyncEventKind.ActorDowned, -1, target.PeerId, 0, 0));
                if (AreAllParticipantsDowned())
                {
                    IsPartyWiped = true;
                    IsActive = false;
                    _events.Add(new CoopSyncEvent(serverTick, CoopSyncEventKind.PartyWiped, -1, -1, 0, 0));
                }
            }
        }

        /// <summary>Deterministically distributes a co-op reward pool across all participants using <see cref="Pcg32"/>.</summary>
        /// <remarks>
        /// Pre: IsVictory == true (boss defeated).
        /// Post: returns exactly Participants.Count entries in PeerId order; sum(Exp) == pool.TotalExp;
        ///       sum(Currency) == pool.TotalCurrency; sum(BonusItems) == pool.BonusItemCount.
        /// Side effects: advances Pcg32 state for tie-break and bonus item rolls; appends RewardsDistributed event.
        /// </remarks>
        public IReadOnlyList<CoopPlayerReward> DistributeRewards(in CoopRewardPool pool)
        {
            Contract.Requires(IsVictory, "rewards can only be distributed after boss victory");

            int count = _participants.Count;
            var ordered = new List<CoopParticipantState>(_participants);
            ordered.Sort((a, b) => a.PeerId.CompareTo(b.PeerId));

            double[] weights = new double[count];
            double totalContribution = 0.0;
            for (int i = 0; i < count; i++)
            {
                double score = ordered[i].TotalDamageDealt + ordered[i].TotalHealingDone * 1.25;
                weights[i] = score;
                totalContribution += score;
            }

            double[] normalized = new double[count];
            for (int i = 0; i < count; i++)
            {
                normalized[i] = totalContribution > 0.0 ? weights[i] / totalContribution : 1.0 / count;
            }

            int[] expAlloc = AllocateConservedInt(pool.TotalExp, pool.BaseParticipationShare, normalized);
            int[] curAlloc = AllocateConservedInt(pool.TotalCurrency, pool.BaseParticipationShare, normalized);
            int[] itemAlloc = AllocateBonusItems(pool.BonusItemCount, normalized);

            var results = new List<CoopPlayerReward>(count);
            int sumExp = 0;
            int sumCur = 0;
            int sumItems = 0;
            for (int i = 0; i < count; i++)
            {
                sumExp += expAlloc[i];
                sumCur += curAlloc[i];
                sumItems += itemAlloc[i];
                results.Add(new CoopPlayerReward(
                    ordered[i].PeerId,
                    expAlloc[i],
                    curAlloc[i],
                    itemAlloc[i],
                    (float)normalized[i]));
            }

            Contract.Ensures(sumExp == pool.TotalExp, "EXP conservation violated");
            Contract.Ensures(sumCur == pool.TotalCurrency, "Currency conservation violated");
            Contract.Ensures(sumItems == pool.BonusItemCount, "BonusItem conservation violated");

            _events.Add(new CoopSyncEvent(CurrentServerTick, CoopSyncEventKind.RewardsDistributed, -1, -1, pool.BonusItemCount, BossHp));
            return results;
        }

        private CoopCommandValidation Reject(in CoopCombatCommand command, CoopCommandRejectReason reason)
        {
            _events.Add(new CoopSyncEvent(CurrentServerTick, CoopSyncEventKind.CommandRejected,
                command.ActorPeerId, command.TargetId, 0, -1, reason));
            return new CoopCommandValidation(false, reason, command);
        }

        private void ExecuteCommand(int serverTick, CoopParticipantState actor, in CoopCombatCommand cmd)
        {
            if (cmd.Kind == CoopCommandKind.CancelRescue)
            {
                if (!actor.IsChannelingRescue)
                {
                    _events.Add(new CoopSyncEvent(serverTick, CoopSyncEventKind.CommandRejected,
                        actor.PeerId, cmd.TargetId, 0, actor.CurrentHp, CoopCommandRejectReason.InvalidTargetState));
                    return;
                }

                int cancelledTarget = actor.RescueTargetPeerId;
                actor.ClearRescueChannel();
                _events.Add(new CoopSyncEvent(serverTick, CoopSyncEventKind.RescueChannelInterrupted,
                    actor.PeerId, cancelledTarget, (int)AllyRescueInterruptReason.RescuerCancelled, actor.CurrentHp));
                return;
            }

            if (actor.IsChannelingRescue)
            {
                int interruptedTarget = actor.RescueTargetPeerId;
                actor.ClearRescueChannel();
                _events.Add(new CoopSyncEvent(serverTick, CoopSyncEventKind.RescueChannelInterrupted,
                    actor.PeerId, interruptedTarget, (int)AllyRescueInterruptReason.RescuerMovedOrActed, actor.CurrentHp));
            }

            actor.NextActionTick = serverTick + _commandCooldownTicks;
            actor.CommandsExecuted++;

            switch (cmd.Kind)
            {
                case CoopCommandKind.Attack:
                case CoopCommandKind.Skill:
                {
                    float skillMult = cmd.Kind == CoopCommandKind.Skill ? 1.35f : 1.0f;
                    float variance = 0.90f + _rng.NextFloat() * 0.20f;
                    bool isCrit = _rng.NextFloat() < 0.10f;
                    float critMult = isCrit ? 1.5f : 1.0f;
                    float raw = (cmd.BasePower + actor.AttackStat * 0.6f) * skillMult * variance * critMult - _bossDefense * 0.4f;
                    if (BossIsStaggered)
                    {
                        raw *= (100f + _rules.StaggerTuning.DamageTakenBonusPercent) / 100f;
                    }

                    int damage = Math.Max(1, (int)Math.Round(raw));
                    int applied = Math.Min(BossHp, damage);
                    BossHp -= applied;
                    actor.TotalDamageDealt += applied;
                    actor.OverloadGauge.Add(_rules.OverloadTuning.GainOnHit);

                    _events.Add(new CoopSyncEvent(serverTick, CoopSyncEventKind.DamageDealt, actor.PeerId, -1, applied, BossHp));
                    AddBossStagger(serverTick, actor.PeerId, applied);

                    if (cmd.HasElement && BossHp > 0)
                    {
                        ResolveElementalAttack(serverTick, actor, in cmd);
                    }

                    if (BossHp == 0)
                    {
                        IsVictory = true;
                        IsActive = false;
                        _events.Add(new CoopSyncEvent(serverTick, CoopSyncEventKind.BossDefeated, actor.PeerId, -1, applied, 0));
                    }
                    break;
                }

                case CoopCommandKind.Heal:
                {
                    CoopParticipantState target = _byPeerId[cmd.TargetId];
                    if (target.IsDowned)
                    {
                        _events.Add(new CoopSyncEvent(serverTick, CoopSyncEventKind.CommandRejected,
                            actor.PeerId, target.PeerId, 0, 0, CoopCommandRejectReason.InvalidTargetState));
                        return;
                    }

                    int missing = target.MaxHp - target.CurrentHp;
                    int healed = Math.Min(missing, cmd.BasePower);
                    target.CurrentHp += healed;
                    actor.TotalHealingDone += healed;
                    _events.Add(new CoopSyncEvent(serverTick, CoopSyncEventKind.HealingApplied, actor.PeerId, target.PeerId, healed, target.CurrentHp));
                    break;
                }

                case CoopCommandKind.Guard:
                {
                    actor.IsGuarding = true;
                    _events.Add(new CoopSyncEvent(serverTick, CoopSyncEventKind.GuardRaised, actor.PeerId, actor.PeerId, 0, actor.CurrentHp));
                    break;
                }

                case CoopCommandKind.ReviveAlly:
                {
                    CoopParticipantState target = _byPeerId[cmd.TargetId];
                    if (!target.IsDowned)
                    {
                        _events.Add(new CoopSyncEvent(serverTick, CoopSyncEventKind.CommandRejected,
                            actor.PeerId, target.PeerId, 0, target.CurrentHp, CoopCommandRejectReason.InvalidTargetState));
                        return;
                    }

                    if (_rules.Tuning.RescueChannelTicks == 0)
                    {
                        int reviveHp = Math.Max(1, target.MaxHp / 2);
                        target.CurrentHp = reviveHp;
                        actor.TotalHealingDone += reviveHp;
                        _events.Add(new CoopSyncEvent(serverTick, CoopSyncEventKind.HealingApplied, actor.PeerId, target.PeerId, reviveHp, target.CurrentHp));
                        return;
                    }

                    actor.IsGuarding = false;
                    actor.IsChannelingRescue = true;
                    actor.RescueTargetPeerId = target.PeerId;
                    actor.RescueStartTick = serverTick;
                    actor.RescueCompleteTick = serverTick + _rules.Tuning.RescueChannelTicks;
                    _events.Add(new CoopSyncEvent(serverTick, CoopSyncEventKind.RescueChannelStarted,
                        actor.PeerId, target.PeerId, _rules.Tuning.RescueChannelTicks, target.CurrentHp));
                    break;
                }
            }
        }

        private void AddBossStagger(int serverTick, int sourcePeerId, int amount)
        {
            if (amount <= 0 || BossIsStaggered || BossHp <= 0)
            {
                return;
            }

            long next = (long)BossStaggerGauge + amount;
            if (next >= BossStaggerCapacity)
            {
                BossStaggerGauge = 0;
                BossIsStaggered = true;
                BossStaggeredUntilTick = serverTick + _rules.StaggerDurationTicks;
                _events.Add(new CoopSyncEvent(serverTick, CoopSyncEventKind.BossStaggered,
                    sourcePeerId, -1, _rules.StaggerDurationTicks, BossHp));
            }
            else
            {
                BossStaggerGauge = (int)next;
            }
        }

        private void ResolveElementalAttack(int serverTick, CoopParticipantState actor, in CoopCombatCommand cmd)
        {
            long nowMs = (long)serverTick * 1000L;
            AilmentActionResult hitReaction = _bossAilments.OnElementalHit(
                cmd.Element, _rules.BossAilmentResist, BossMaxHp,
                actor.AttackStat, actor.AttackStat, LevelCurve.PpmOne, nowMs,
                airborne: false, sourceOwnerId: actor.PeerId);
            ApplyAilmentReactionResult(serverTick, actor, in hitReaction);

            if (cmd.AilmentBuildup > 0 && BossHp > 0)
            {
                Ailment ailment = (Ailment)(int)cmd.Element;
                AilmentActionResult buildupResult = _bossAilments.ApplyBuildup(
                    ailment, cmd.AilmentBuildup, _rules.BossAilmentResist, 0,
                    isBlocked: false, isPerfectBlockOrInvulnerable: false,
                    weatherBuildupPermille: 1000, weatherDurationPermille: 1000,
                    attackerMastery: actor.AttackStat, attackerAttack: actor.AttackStat,
                    attackerLevelPpm: LevelCurve.PpmOne, targetMaxHp: BossMaxHp,
                    nowMs: nowMs, sourceOwnerId: actor.PeerId);
                ApplyAilmentReactionResult(serverTick, actor, in buildupResult);
            }
        }

        private void ApplyAilmentReactionResult(int serverTick, CoopParticipantState actor, in AilmentActionResult result)
        {
            if (result.Reaction == AilmentReactionKind.None)
            {
                return;
            }

            int appliedBonus = 0;
            if (result.BonusDamage > 0 && BossHp > 0)
            {
                appliedBonus = Math.Min(BossHp, result.BonusDamage);
                BossHp -= appliedBonus;
                actor.TotalDamageDealt += appliedBonus;
                _events.Add(new CoopSyncEvent(serverTick, CoopSyncEventKind.DamageDealt, actor.PeerId, -1, appliedBonus, BossHp));
            }

            if (result.StaggerDamage > 0 && BossHp > 0)
            {
                AddBossStagger(serverTick, actor.PeerId, result.StaggerDamage);
            }

            if (result.IsCrossPlayerSynergy &&
                _byPeerId.TryGetValue(result.PrimerOwnerId, out CoopParticipantState primer) &&
                _byPeerId.TryGetValue(result.TriggerOwnerId, out CoopParticipantState trigger) &&
                primer.PeerId != trigger.PeerId &&
                primer.IsConnected && !primer.IsDowned &&
                trigger.IsConnected && !trigger.IsDowned)
            {
                int gain = _rules.Tuning.CrossPlayerOverloadGain;
                primer.OverloadGauge.Add(gain);
                trigger.OverloadGauge.Add(gain);
                primer.CrossPlayerSynergyCount++;
                trigger.CrossPlayerSynergyCount++;

                // Prevent non-consuming primes (Soaked/Turbulent) from farming infinite overload until freshly re-applied.
                if (result.Reaction == AilmentReactionKind.SteamExtinguish ||
                    result.Reaction == AilmentReactionKind.HighVoltageConduction ||
                    result.Reaction == AilmentReactionKind.FlashFreeze)
                {
                    _bossAilments.ClearOwner(Ailment.Soaked);
                }
                else if (result.Reaction == AilmentReactionKind.AirflowSpread)
                {
                    _bossAilments.ClearOwner(Ailment.Turbulent);
                }

                var syn = new CoopSynergyEvent(serverTick, primer.PeerId, trigger.PeerId, result.Reaction, appliedBonus, gain);
                _synergyHistory.Add(syn);
                _events.Add(new CoopSyncEvent(serverTick, CoopSyncEventKind.CrossPlayerElementalSynergy,
                    trigger.PeerId, primer.PeerId, gain, BossHp));
            }
        }

        private void AdvanceRescueChannels(int serverTick)
        {
            for (int i = 0; i < _participantsByPeerId.Count; i++)
            {
                CoopParticipantState rescuer = _participantsByPeerId[i];
                if (!rescuer.IsChannelingRescue)
                {
                    continue;
                }

                if (!_byPeerId.TryGetValue(rescuer.RescueTargetPeerId, out CoopParticipantState target) || !target.IsDowned)
                {
                    int targetId = rescuer.RescueTargetPeerId;
                    rescuer.ClearRescueChannel();
                    _events.Add(new CoopSyncEvent(serverTick, CoopSyncEventKind.RescueChannelInterrupted,
                        rescuer.PeerId, targetId, (int)AllyRescueInterruptReason.TargetNoLongerDowned, rescuer.CurrentHp));
                    continue;
                }

                if (rescuer.IsDowned)
                {
                    rescuer.ClearRescueChannel();
                    _events.Add(new CoopSyncEvent(serverTick, CoopSyncEventKind.RescueChannelInterrupted,
                        rescuer.PeerId, target.PeerId, (int)AllyRescueInterruptReason.RescuerDowned, 0));
                    continue;
                }

                if (serverTick >= rescuer.RescueCompleteTick)
                {
                    rescuer.ClearRescueChannel();
                    int reviveHp = Math.Max(1, (int)(((long)target.MaxHp * _rules.Tuning.RescueReviveHpPermille + 500L) / 1000L));
                    target.CurrentHp = Math.Min(target.MaxHp, reviveHp);
                    rescuer.TotalHealingDone += target.CurrentHp;
                    _events.Add(new CoopSyncEvent(serverTick, CoopSyncEventKind.HealingApplied,
                        rescuer.PeerId, target.PeerId, target.CurrentHp, target.CurrentHp));
                    _events.Add(new CoopSyncEvent(serverTick, CoopSyncEventKind.RescueChannelCompleted,
                        rescuer.PeerId, target.PeerId, target.CurrentHp, target.CurrentHp));
                }
            }
        }

        private int[] AllocateConservedInt(int totalAmount, float baseShare, double[] normalizedWeights)
        {
            int count = normalizedWeights.Length;
            int[] result = new int[count];
            if (totalAmount == 0)
            {
                return result;
            }

            double[] exact = new double[count];
            double[] frac = new double[count];
            int assigned = 0;

            for (int i = 0; i < count; i++)
            {
                double combinedShare = (baseShare / count) + ((1.0 - baseShare) * normalizedWeights[i]);
                exact[i] = totalAmount * combinedShare;
                result[i] = (int)Math.Floor(exact[i]);
                frac[i] = exact[i] - result[i];
                assigned += result[i];
            }

            int remainder = totalAmount - assigned;
            while (remainder > 0)
            {
                int bestIdx = 0;
                double bestFrac = -1.0;
                for (int i = 0; i < count; i++)
                {
                    if (frac[i] > bestFrac + 1e-9)
                    {
                        bestFrac = frac[i];
                        bestIdx = i;
                    }
                    else if (Math.Abs(frac[i] - bestFrac) <= 1e-9 && _rng.NextUInt(2u) == 1u)
                    {
                        bestIdx = i;
                    }
                }

                result[bestIdx]++;
                frac[bestIdx] = -1.0;
                remainder--;
            }

            return result;
        }

        private int[] AllocateBonusItems(int itemCount, double[] normalizedWeights)
        {
            int count = normalizedWeights.Length;
            int[] result = new int[count];
            for (int item = 0; item < itemCount; item++)
            {
                double roll = _rng.NextFloat();
                double cumulative = 0.0;
                int chosen = count - 1;
                for (int i = 0; i < count; i++)
                {
                    cumulative += normalizedWeights[i];
                    if (roll < cumulative)
                    {
                        chosen = i;
                        break;
                    }
                }

                result[chosen]++;
            }

            return result;
        }

        private bool AreAllParticipantsDowned()
        {
            for (int i = 0; i < _participants.Count; i++)
            {
                if (_participants[i].IsConnected && !_participants[i].IsDowned)
                {
                    return false;
                }
            }

            return true;
        }

        private static int CompareCommandsDeterministic(CoopCombatCommand a, CoopCombatCommand b)
        {
            int cmp = a.ClientTick.CompareTo(b.ClientTick);
            if (cmp != 0)
            {
                return cmp;
            }

            cmp = a.ActorPeerId.CompareTo(b.ActorPeerId);
            if (cmp != 0)
            {
                return cmp;
            }

            cmp = a.SequenceNumber.CompareTo(b.SequenceNumber);
            if (cmp != 0)
            {
                return cmp;
            }

            return a.CommandId.CompareTo(b.CommandId);
        }
    }
}
