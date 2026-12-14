using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;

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

        /// <summary>Revives a downed ally with partial HP.</summary>
        ReviveAlly = 4,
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
        /// <summary>Creates a co-op combat command.</summary>
        /// <remarks>
        /// Pre: commandId &gt;= 0.
        /// Post: properties equal arguments.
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
            Contract.Requires(kind >= CoopSyncEventKind.CommandRejected && kind <= CoopSyncEventKind.RewardsDistributed,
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

    /// <summary>Authoritative runtime state for one co-op participant.</summary>
    /// <remarks>Pre: created by CoopBattleAuthority. Post: tracks HP, cooldowns, and contribution. Side effects: mutated by CoopBattleAuthority.</remarks>
    public sealed class CoopParticipantState
    {
        internal CoopParticipantState(in CoopParticipantSetup setup)
        {
            PeerId = setup.PeerId;
            MaxHp = setup.MaxHp;
            CurrentHp = setup.MaxHp;
            AttackStat = setup.AttackStat;
            DefenseStat = setup.DefenseStat;
            LastSequence = -1;
            NextActionTick = 0;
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
        private readonly Dictionary<int, CoopParticipantState> _byPeerId = new Dictionary<int, CoopParticipantState>(4);
        private readonly List<CoopCombatCommand> _pendingCommands = new List<CoopCombatCommand>(16);
        private readonly List<CoopSyncEvent> _events = new List<CoopSyncEvent>(32);
        private readonly ReadOnlyCollection<CoopParticipantState> _participantsView;
        private readonly ReadOnlyCollection<CoopSyncEvent> _eventsView;
        private readonly int _bossDefense;
        private readonly int _commandCooldownTicks;
        private Pcg32 _rng;

        /// <summary>Creates a host-authoritative co-op battle instance.</summary>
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
        {
            Contract.Requires(bossMaxHp > 0, "bossMaxHp must be > 0");
            Contract.Requires(bossDefense >= 0, "bossDefense must be >= 0");
            Contract.Requires(participants != null && participants.Count >= 1 && participants.Count <= 4,
                "co-op participants must be 1..4");
            Contract.Requires(commandCooldownTicks >= 0, "commandCooldownTicks must be >= 0");

            BossMaxHp = bossMaxHp;
            BossHp = bossMaxHp;
            _bossDefense = bossDefense;
            _commandCooldownTicks = commandCooldownTicks;
            _rng = new Pcg32(seed, CoopRngStream);

            for (int i = 0; i < participants.Count; i++)
            {
                var state = new CoopParticipantState(participants[i]);
                Contract.Requires(!_byPeerId.ContainsKey(state.PeerId), "duplicate participant PeerId");
                _participants.Add(state);
                _byPeerId.Add(state.PeerId, state);
            }

            _participantsView = _participants.AsReadOnly();
            _eventsView = _events.AsReadOnly();
            IsActive = true;
        }

        /// <summary>Maximum HP of the co-op boss.</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public int BossMaxHp { get; }

        /// <summary>Current remaining HP of the co-op boss.</summary>
        /// <remarks>Pre: none. Post: 0 &lt;= BossHp &lt;= BossMaxHp. Side effects: none.</remarks>
        public int BossHp { get; private set; }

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

            if (command.Kind < CoopCommandKind.Attack || command.Kind > CoopCommandKind.ReviveAlly)
            {
                return Reject(command, CoopCommandRejectReason.InvalidPayload);
            }

            if (command.ClientTick < CurrentServerTick)
            {
                return Reject(command, CoopCommandRejectReason.InvalidTick);
            }

            if (!_byPeerId.TryGetValue(command.ActorPeerId, out CoopParticipantState actor))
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

            if (command.ClientTick < actor.NextActionTick)
            {
                return Reject(command, CoopCommandRejectReason.CooldownActive);
            }

            if ((command.Kind == CoopCommandKind.Attack || command.Kind == CoopCommandKind.Skill || command.Kind == CoopCommandKind.Heal)
                && command.BasePower <= 0)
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

                if (command.Kind == CoopCommandKind.ReviveAlly && !target.IsDowned)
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
            Contract.Requires(serverTick >= CurrentServerTick, "serverTick must be monotonic");
            CurrentServerTick = serverTick;
            _events.Clear();

            if (!IsActive || _pendingCommands.Count == 0)
            {
                _pendingCommands.Clear();
                return;
            }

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

                if (serverTick < actor.NextActionTick)
                {
                    _events.Add(new CoopSyncEvent(serverTick, CoopSyncEventKind.CommandRejected,
                        cmd.ActorPeerId, cmd.TargetId, 0, actor.CurrentHp, CoopCommandRejectReason.CooldownActive));
                    continue;
                }

                ExecuteCommand(serverTick, actor, in cmd);
            }

            _pendingCommands.Clear();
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
            _events.Add(new CoopSyncEvent(serverTick, CoopSyncEventKind.DamageDealt, -1, target.PeerId, damage, target.CurrentHp));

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
                    int damage = Math.Max(1, (int)Math.Round(raw));
                    int applied = Math.Min(BossHp, damage);
                    BossHp -= applied;
                    actor.TotalDamageDealt += applied;

                    _events.Add(new CoopSyncEvent(serverTick, CoopSyncEventKind.DamageDealt, actor.PeerId, -1, applied, BossHp));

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

                    int reviveHp = Math.Max(1, target.MaxHp / 2);
                    target.CurrentHp = reviveHp;
                    actor.TotalHealingDone += reviveHp;
                    _events.Add(new CoopSyncEvent(serverTick, CoopSyncEventKind.HealingApplied, actor.PeerId, target.PeerId, reviveHp, target.CurrentHp));
                    break;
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
                if (!_participants[i].IsDowned)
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
