using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Cosmimera.Net.Api;

namespace Cosmimera.Net.Runtime.Model
{
    /// <summary>Full 6-phase lifecycle state machine for 4-player arena matches (P6-05).</summary>
    /// <remarks>Pre: none. Post: stable enum values. Side effects: none.</remarks>
    public enum ArenaMatch4PPhase
    {
        /// <summary>Waiting for all 4 participants to ready up.</summary>
        Lobby = 0,

        /// <summary>All 4 participants are ready; host may trigger countdown.</summary>
        Ready = 1,

        /// <summary>Pre-round countdown running before combat opens.</summary>
        Countdown = 2,

        /// <summary>Round combat is active; attacks, disconnects, and eliminations are processed.</summary>
        Active = 3,

        /// <summary>Round ended; waiting to advance to next round or final settlement.</summary>
        RoundEnd = 4,

        /// <summary>Match concluded and deterministic settlement is finalized.</summary>
        Finished = 5,
    }

    /// <summary>Runtime participation status for one player in <see cref="ArenaMatch4P"/>.</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum Arena4PParticipantStatus
    {
        /// <summary>In lobby, not yet ready.</summary>
        Waiting = 0,

        /// <summary>Marked ready in lobby/ready phase.</summary>
        Ready = 1,

        /// <summary>Alive and active in the current round.</summary>
        Active = 2,

        /// <summary>Eliminated in the current round (0 HP or disconnect grace expired).</summary>
        Eliminated = 3,

        /// <summary>Temporarily disconnected inside the reconnect grace window.</summary>
        Disconnected = 4,
    }

    /// <summary>Event categories emitted by <see cref="ArenaMatch4P"/>.</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum Arena4PEventKind
    {
        /// <summary>Match phase transitioned.</summary>
        PhaseChanged = 0,

        /// <summary>Participant toggled ready status.</summary>
        ParticipantReadyChanged = 1,

        /// <summary>Damage applied from attacker to target.</summary>
        DamageApplied = 2,

        /// <summary>Participant eliminated from the active round.</summary>
        ParticipantEliminated = 3,

        /// <summary>Participant disconnected.</summary>
        ParticipantDisconnected = 4,

        /// <summary>Participant reconnected within the grace window.</summary>
        ParticipantReconnected = 5,

        /// <summary>Current round ended with a winning team index (-1 on draw).</summary>
        RoundEnded = 6,

        /// <summary>Match finished with final settlement.</summary>
        MatchFinished = 7,
    }

    /// <summary>Immutable configuration for a 4-player arena match (2v2 or 4P FFA).</summary>
    /// <remarks>Pre: build through constructor. Post: immutable. Side effects: none.</remarks>
    public readonly struct Arena4PConfig
    {
        /// <summary>Creates a 4-player arena match configuration.</summary>
        /// <remarks>
        /// Pre: mode defined; roundsToWin &gt;= 1; countdownDurationMs &gt; 0; roundEndDurationMs &gt;= 0;
        ///      roundTimeLimitMs &gt; 0; disconnectGraceMs &gt;= 0.
        /// Post: properties equal arguments.
        /// Side effects: none.
        /// </remarks>
        public Arena4PConfig(
            ArenaMode mode,
            ulong seed,
            int roundsToWin = 1,
            int countdownDurationMs = 3000,
            int roundEndDurationMs = 2000,
            int roundTimeLimitMs = 120000,
            int disconnectGraceMs = 10000)
        {
            Contract.Requires(mode >= ArenaMode.FreeForAll && mode <= ArenaMode.Teams2v2, "undefined ArenaMode");
            Contract.Requires(roundsToWin >= 1, "roundsToWin must be >= 1");
            Contract.Requires(countdownDurationMs > 0, "countdownDurationMs must be > 0");
            Contract.Requires(roundEndDurationMs >= 0, "roundEndDurationMs must be >= 0");
            Contract.Requires(roundTimeLimitMs > 0, "roundTimeLimitMs must be > 0");
            Contract.Requires(disconnectGraceMs >= 0, "disconnectGraceMs must be >= 0");

            Mode = mode;
            Seed = seed;
            RoundsToWin = roundsToWin;
            CountdownDurationMs = countdownDurationMs;
            RoundEndDurationMs = roundEndDurationMs;
            RoundTimeLimitMs = roundTimeLimitMs;
            DisconnectGraceMs = disconnectGraceMs;
        }

        /// <summary>Arena mode: FreeForAll (4 distinct teams) or Teams2v2 (2 teams of 2).</summary>
        /// <remarks>Pre: none. Post: defined ArenaMode. Side effects: none.</remarks>
        public ArenaMode Mode { get; }

        /// <summary>Deterministic RNG seed for combat variance and tie-breaks.</summary>
        /// <remarks>Pre: none. Post: any ulong. Side effects: none.</remarks>
        public ulong Seed { get; }

        /// <summary>Number of round wins required to win the match (e.g. 1 for Bo1, 2 for Bo3).</summary>
        /// <remarks>Pre: none. Post: &gt;= 1. Side effects: none.</remarks>
        public int RoundsToWin { get; }

        /// <summary>Duration of the Countdown phase in milliseconds.</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public int CountdownDurationMs { get; }

        /// <summary>Duration of the RoundEnd phase in milliseconds before advancing.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int RoundEndDurationMs { get; }

        /// <summary>Maximum active duration of a single round in milliseconds.</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public int RoundTimeLimitMs { get; }

        /// <summary>Grace period in milliseconds before a disconnected player is eliminated.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int DisconnectGraceMs { get; }
    }

    /// <summary>Initial setup for one of the 4 participants in <see cref="ArenaMatch4P"/>.</summary>
    /// <remarks>Pre: build through constructor. Post: immutable. Side effects: none.</remarks>
    public readonly struct Arena4PParticipantSpec
    {
        /// <summary>Creates a 4-player arena participant spec.</summary>
        /// <remarks>
        /// Pre: participantId &gt;= 0; teamIndex &gt;= 0; maxHp &gt; 0; attackPower &gt; 0.
        /// Post: properties equal arguments.
        /// Side effects: none.
        /// </remarks>
        public Arena4PParticipantSpec(int participantId, int teamIndex, int maxHp, int attackPower)
        {
            Contract.Requires(participantId >= 0, "participantId must be >= 0");
            Contract.Requires(teamIndex >= 0, "teamIndex must be >= 0");
            Contract.Requires(maxHp > 0, "maxHp must be > 0");
            Contract.Requires(attackPower > 0, "attackPower must be > 0");

            ParticipantId = participantId;
            TeamIndex = teamIndex;
            MaxHp = maxHp;
            AttackPower = attackPower;
        }

        /// <summary>Unique participant identifier.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int ParticipantId { get; }

        /// <summary>Team index (0..1 for 2v2; 4 distinct values for 4P FFA).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int TeamIndex { get; }

        /// <summary>Starting and maximum HP per round.</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public int MaxHp { get; }

        /// <summary>Base attack power used when resolving combat strikes.</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public int AttackPower { get; }
    }

    /// <summary>Authoritative runtime state of a participant in <see cref="ArenaMatch4P"/>.</summary>
    /// <remarks>Pre: created by ArenaMatch4P. Post: tracks HP, readiness, disconnect grace, and stats. Side effects: mutated by ArenaMatch4P.</remarks>
    public sealed class Arena4PParticipantState
    {
        internal Arena4PParticipantState(in Arena4PParticipantSpec spec)
        {
            ParticipantId = spec.ParticipantId;
            TeamIndex = spec.TeamIndex;
            MaxHp = spec.MaxHp;
            CurrentHp = spec.MaxHp;
            AttackPower = spec.AttackPower;
            Status = Arena4PParticipantStatus.Waiting;
            DisconnectedAtMs = -1;
            EliminatedAtMs = -1;
        }

        /// <summary>Unique participant identifier.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int ParticipantId { get; }

        /// <summary>Assigned team index.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int TeamIndex { get; }

        /// <summary>Maximum HP per round.</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public int MaxHp { get; }

        /// <summary>Current HP in [0, MaxHp].</summary>
        /// <remarks>Pre: none. Post: 0 &lt;= CurrentHp &lt;= MaxHp. Side effects: none.</remarks>
        public int CurrentHp { get; internal set; }

        /// <summary>Base attack power.</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public int AttackPower { get; }

        /// <summary>Whether participant has signalled ready in lobby.</summary>
        /// <remarks>Pre: none. Post: boolean. Side effects: none.</remarks>
        public bool IsReady { get; internal set; }

        /// <summary>Current lifecycle status of this participant.</summary>
        /// <remarks>Pre: none. Post: defined Arena4PParticipantStatus. Side effects: none.</remarks>
        public Arena4PParticipantStatus Status { get; internal set; }

        /// <summary>Timestamp in ms when participant disconnected, or -1 if connected.</summary>
        /// <remarks>Pre: none. Post: &gt;= -1. Side effects: none.</remarks>
        public long DisconnectedAtMs { get; internal set; }

        /// <summary>Timestamp in ms when participant was eliminated in the current round, or -1 if still standing.</summary>
        /// <remarks>Pre: none. Post: &gt;= -1. Side effects: none.</remarks>
        public long EliminatedAtMs { get; internal set; }

        /// <summary>Whether the participant has permanently disconnected (grace expired).</summary>
        /// <remarks>Pre: none. Post: boolean. Side effects: none.</remarks>
        public bool IsForfeited { get; internal set; }

        /// <summary>Total eliminations scored across the match.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int Kills { get; internal set; }

        /// <summary>Total damage dealt across the match.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int DamageDealt { get; internal set; }
    }

    /// <summary>Immutable event emitted by <see cref="ArenaMatch4P"/>.</summary>
    /// <remarks>Pre: created by ArenaMatch4P. Post: immutable. Side effects: none.</remarks>
    public readonly struct Arena4PEvent
    {
        /// <summary>Constructs an arena 4P event.</summary>
        /// <remarks>
        /// Pre: timestampMs &gt;= 0; kind defined; phase defined.
        /// Post: properties equal arguments.
        /// Side effects: none.
        /// </remarks>
        public Arena4PEvent(long timestampMs, Arena4PEventKind kind, int participantId, int targetId, int value, ArenaMatch4PPhase phase)
        {
            Contract.Requires(timestampMs >= 0, "timestampMs must be >= 0");
            Contract.Requires(kind >= Arena4PEventKind.PhaseChanged && kind <= Arena4PEventKind.MatchFinished, "undefined Arena4PEventKind");
            Contract.Requires(phase >= ArenaMatch4PPhase.Lobby && phase <= ArenaMatch4PPhase.Finished, "undefined ArenaMatch4PPhase");

            TimestampMs = timestampMs;
            Kind = kind;
            ParticipantId = participantId;
            TargetId = targetId;
            Value = value;
            Phase = phase;
        }

        /// <summary>Event timestamp in milliseconds.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public long TimestampMs { get; }

        /// <summary>Event category.</summary>
        /// <remarks>Pre: none. Post: defined Arena4PEventKind. Side effects: none.</remarks>
        public Arena4PEventKind Kind { get; }

        /// <summary>Primary participant id, or -1 for match-wide events.</summary>
        /// <remarks>Pre: none. Post: &gt;= -1. Side effects: none.</remarks>
        public int ParticipantId { get; }

        /// <summary>Target participant id, or -1 if not applicable.</summary>
        /// <remarks>Pre: none. Post: &gt;= -1. Side effects: none.</remarks>
        public int TargetId { get; }

        /// <summary>Damage amount, ready flag (0/1), or winning team index.</summary>
        /// <remarks>Pre: none. Post: any int. Side effects: none.</remarks>
        public int Value { get; }

        /// <summary>Match phase at the time of the event.</summary>
        /// <remarks>Pre: none. Post: defined ArenaMatch4PPhase. Side effects: none.</remarks>
        public ArenaMatch4PPhase Phase { get; }
    }

    /// <summary>Final ranked standing for one participant in a settled 4-player match.</summary>
    /// <remarks>Pre: created by ArenaMatch4P settlement. Post: immutable. Side effects: none.</remarks>
    public readonly struct Arena4PStanding
    {
        /// <summary>Creates a final participant standing.</summary>
        /// <remarks>
        /// Pre: rank in 1..4; participantId &gt;= 0; teamIndex &gt;= 0; roundWins &gt;= 0; kills &gt;= 0; damageDealt &gt;= 0.
        /// Post: properties equal arguments.
        /// Side effects: none.
        /// </remarks>
        public Arena4PStanding(int rank, int participantId, int teamIndex, int roundWins, int kills, int damageDealt, bool isWinner)
        {
            Contract.Requires(rank >= 1 && rank <= 4, "rank must be in 1..4");
            Contract.Requires(participantId >= 0, "participantId must be >= 0");
            Contract.Requires(teamIndex >= 0, "teamIndex must be >= 0");
            Contract.Requires(roundWins >= 0, "roundWins must be >= 0");
            Contract.Requires(kills >= 0, "kills must be >= 0");
            Contract.Requires(damageDealt >= 0, "damageDealt must be >= 0");

            Rank = rank;
            ParticipantId = participantId;
            TeamIndex = teamIndex;
            RoundWins = roundWins;
            Kills = kills;
            DamageDealt = damageDealt;
            IsWinner = isWinner;
        }

        /// <summary>1-based placement rank (1..4).</summary>
        /// <remarks>Pre: none. Post: 1..4. Side effects: none.</remarks>
        public int Rank { get; }

        /// <summary>Participant identifier.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int ParticipantId { get; }

        /// <summary>Participant team index.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int TeamIndex { get; }

        /// <summary>Total rounds won by this participant's team.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int RoundWins { get; }

        /// <summary>Total eliminations scored by this participant.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int Kills { get; }

        /// <summary>Total damage dealt by this participant.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int DamageDealt { get; }

        /// <summary>True if this participant belongs to the winning team.</summary>
        /// <remarks>Pre: none. Post: boolean. Side effects: none.</remarks>
        public bool IsWinner { get; }
    }

    /// <summary>Deterministic final settlement record for a completed <see cref="ArenaMatch4P"/>.</summary>
    /// <remarks>Pre: created when match enters Finished. Post: immutable. Side effects: none.</remarks>
    public readonly struct Arena4PSettlement
    {
        /// <summary>Creates a match settlement.</summary>
        /// <remarks>
        /// Pre: roundsPlayed &gt;= 1; standings != null with 4 entries.
        /// Post: properties equal arguments.
        /// Side effects: none.
        /// </remarks>
        public Arena4PSettlement(int winningTeamIndex, int winningParticipantId, int roundsPlayed, bool isDraw, IReadOnlyList<Arena4PStanding> standings)
        {
            Contract.Requires(roundsPlayed >= 1, "roundsPlayed must be >= 1");
            Contract.Requires(standings != null && standings.Count == 4, "standings must contain 4 entries");

            WinningTeamIndex = winningTeamIndex;
            WinningParticipantId = winningParticipantId;
            RoundsPlayed = roundsPlayed;
            IsDraw = isDraw;
            Standings = standings;
        }

        /// <summary>Winning team index, or -1 on draw.</summary>
        /// <remarks>Pre: none. Post: &gt;= -1. Side effects: none.</remarks>
        public int WinningTeamIndex { get; }

        /// <summary>Winning participant id in FreeForAll, or -1 in Teams2v2 / draw.</summary>
        /// <remarks>Pre: none. Post: &gt;= -1. Side effects: none.</remarks>
        public int WinningParticipantId { get; }

        /// <summary>Total rounds completed in the match.</summary>
        /// <remarks>Pre: none. Post: &gt;= 1. Side effects: none.</remarks>
        public int RoundsPlayed { get; }

        /// <summary>True if the match concluded in a draw.</summary>
        /// <remarks>Pre: none. Post: boolean. Side effects: none.</remarks>
        public bool IsDraw { get; }

        /// <summary>Ordered final standings for all 4 participants.</summary>
        /// <remarks>Pre: none. Post: 4 entries sorted by Rank. Side effects: none.</remarks>
        public IReadOnlyList<Arena4PStanding> Standings { get; }
    }

    /// <summary>Pure C# 4-player arena match state machine supporting 2v2 and 4P FFA (P6-05).</summary>
    /// <remarks>
    /// Pre: construct with valid <see cref="Arena4PConfig"/> and exactly 4 valid participants matching Mode rules.
    /// Post: enforces Lobby -&gt; Ready -&gt; Countdown -&gt; Active -&gt; RoundEnd -&gt; Finished with deterministic <see cref="Pcg32"/> settlement.
    /// Side effects: mutates internal match state and emits events.
    /// </remarks>
    public sealed class ArenaMatch4P
    {
        private const ulong Arena4PRngStream = 0x41523450UL;
        private readonly List<Arena4PParticipantState> _participants = new List<Arena4PParticipantState>(4);
        private readonly Dictionary<int, Arena4PParticipantState> _byId = new Dictionary<int, Arena4PParticipantState>(4);
        private readonly Dictionary<int, int> _teamRoundWins = new Dictionary<int, int>(4);
        private readonly List<Arena4PEvent> _events = new List<Arena4PEvent>(32);
        private readonly ReadOnlyCollection<Arena4PParticipantState> _participantsView;
        private readonly ReadOnlyCollection<Arena4PEvent> _eventsView;
        private Pcg32 _rng;
        private long _lastNowMs;
        private long _phaseStartMs;
        private bool _hasSettlement;
        private Arena4PSettlement _settlement;

        /// <summary>Creates a 4-player arena match in <see cref="ArenaMatch4PPhase.Lobby"/>.</summary>
        /// <remarks>
        /// Pre: participants != null and participants.Count == 4; unique ParticipantIds;
        ///      Teams2v2: TeamIndex in {0, 1} with 2 participants per team;
        ///      FreeForAll: 4 distinct TeamIndex values.
        /// Post: Phase == Lobby; CurrentRound == 1; all 4 participants in Waiting status.
        /// Side effects: allocates match state and seeds Pcg32.
        /// </remarks>
        public ArenaMatch4P(in Arena4PConfig config, IReadOnlyList<Arena4PParticipantSpec> participants)
        {
            Contract.Requires(participants != null && participants.Count == 4, "ArenaMatch4P requires exactly 4 participants");
            ValidateParticipants(config.Mode, participants);

            Config = config;
            _rng = new Pcg32(config.Seed, Arena4PRngStream);
            Phase = ArenaMatch4PPhase.Lobby;
            CurrentRound = 1;
            LastRoundWinningTeam = -1;

            for (int i = 0; i < participants.Count; i++)
            {
                var p = new Arena4PParticipantState(participants[i]);
                _participants.Add(p);
                _byId.Add(p.ParticipantId, p);
                if (!_teamRoundWins.ContainsKey(p.TeamIndex))
                {
                    _teamRoundWins.Add(p.TeamIndex, 0);
                }
            }

            _participantsView = _participants.AsReadOnly();
            _eventsView = _events.AsReadOnly();
        }

        /// <summary>Match configuration.</summary>
        /// <remarks>Pre: none. Post: immutable Arena4PConfig. Side effects: none.</remarks>
        public Arena4PConfig Config { get; }

        /// <summary>Current match lifecycle phase.</summary>
        /// <remarks>Pre: none. Post: defined ArenaMatch4PPhase. Side effects: none.</remarks>
        public ArenaMatch4PPhase Phase { get; private set; }

        /// <summary>1-based current round number.</summary>
        /// <remarks>Pre: none. Post: &gt;= 1. Side effects: none.</remarks>
        public int CurrentRound { get; private set; }

        /// <summary>Winning team index of the most recently concluded round, or -1 if none/draw.</summary>
        /// <remarks>Pre: none. Post: &gt;= -1. Side effects: none.</remarks>
        public int LastRoundWinningTeam { get; private set; }

        /// <summary>All 4 participants in registration order.</summary>
        /// <remarks>Pre: none. Post: 4 elements. Side effects: none.</remarks>
        public IReadOnlyList<Arena4PParticipantState> Participants => _participantsView;

        /// <summary>Events emitted during the most recent state transition, command, or tick.</summary>
        /// <remarks>Pre: none. Post: non-null read-only view. Side effects: none.</remarks>
        public IReadOnlyList<Arena4PEvent> Events => _eventsView;

        /// <summary>True once the match has entered <see cref="ArenaMatch4PPhase.Finished"/> and produced a settlement.</summary>
        /// <remarks>Pre: none. Post: equals Phase == Finished. Side effects: none.</remarks>
        public bool HasSettlement => _hasSettlement;

        /// <summary>Final deterministic settlement record.</summary>
        /// <remarks>
        /// Pre: Phase == ArenaMatch4PPhase.Finished.
        /// Post: returns immutable Arena4PSettlement with 4 ranked standings.
        /// Side effects: none.
        /// </remarks>
        public Arena4PSettlement Settlement
        {
            get
            {
                Contract.Requires(_hasSettlement, "settlement is only available when Phase == Finished");
                return _settlement;
            }
        }

        /// <summary>Returns the current number of round wins accumulated by <paramref name="teamIndex"/>.</summary>
        /// <remarks>
        /// Pre: teamIndex exists in this match.
        /// Post: returns &gt;= 0.
        /// Side effects: none.
        /// </remarks>
        public int GetTeamRoundWins(int teamIndex)
        {
            Contract.Requires(_teamRoundWins.ContainsKey(teamIndex), "unknown teamIndex");
            return _teamRoundWins[teamIndex];
        }

        /// <summary>Updates a participant's ready state during Lobby or Ready phases.</summary>
        /// <remarks>
        /// Pre: Phase is Lobby or Ready; participantId exists; nowMs &gt;= watermark.
        /// Post: transitions Lobby -&gt; Ready when all 4 participants are ready and connected;
        ///       transitions Ready -&gt; Lobby if any participant becomes un-ready.
        /// Side effects: mutates participant ready/status, Phase, and Events.
        /// </remarks>
        public void SetReady(int participantId, bool isReady, long nowMs)
        {
            Contract.Requires(Phase == ArenaMatch4PPhase.Lobby || Phase == ArenaMatch4PPhase.Ready,
                "SetReady is only allowed in Lobby or Ready phase");
            AdvanceWatermark(nowMs);
            _events.Clear();

            Arena4PParticipantState p = RequireParticipant(participantId);
            if (p.Status == Arena4PParticipantStatus.Disconnected)
            {
                return;
            }

            p.IsReady = isReady;
            p.Status = isReady ? Arena4PParticipantStatus.Ready : Arena4PParticipantStatus.Waiting;
            _events.Add(new Arena4PEvent(nowMs, Arena4PEventKind.ParticipantReadyChanged, participantId, -1, isReady ? 1 : 0, Phase));

            bool allReady = AreAllReady();
            if (Phase == ArenaMatch4PPhase.Lobby && allReady)
            {
                TransitionPhase(ArenaMatch4PPhase.Ready, nowMs);
            }
            else if (Phase == ArenaMatch4PPhase.Ready && !allReady)
            {
                TransitionPhase(ArenaMatch4PPhase.Lobby, nowMs);
            }
        }

        /// <summary>Begins the pre-round countdown once all 4 participants are ready.</summary>
        /// <remarks>
        /// Pre: Phase == ArenaMatch4PPhase.Ready; nowMs &gt;= watermark.
        /// Post: Phase == ArenaMatch4PPhase.Countdown; _phaseStartMs == nowMs.
        /// Side effects: mutates Phase and Events.
        /// </remarks>
        public void BeginCountdown(long nowMs)
        {
            Contract.Requires(Phase == ArenaMatch4PPhase.Ready, "BeginCountdown requires Phase == Ready");
            AdvanceWatermark(nowMs);
            _events.Clear();
            TransitionPhase(ArenaMatch4PPhase.Countdown, nowMs);
        }

        /// <summary>Applies an authoritative attack from <paramref name="attackerId"/> to <paramref name="targetId"/> during Active combat.</summary>
        /// <remarks>
        /// Pre: Phase == ArenaMatch4PPhase.Active; attackerId and targetId exist; baseDamage &gt;= 0; nowMs &gt;= watermark.
        /// Post: returns true and reduces target HP iff attacker is Active, target is alive/disconnected (not eliminated),
        ///       and target is on a different team; transitions to RoundEnd if &lt;= 1 team remains alive.
        /// Side effects: mutates target HP, attacker Kills/DamageDealt, Pcg32 state, Phase, and Events.
        /// </remarks>
        public bool ApplyAttack(int attackerId, int targetId, int baseDamage, long nowMs)
        {
            Contract.Requires(Phase == ArenaMatch4PPhase.Active, "ApplyAttack requires Phase == Active");
            Contract.Requires(baseDamage >= 0, "baseDamage must be >= 0");
            AdvanceWatermark(nowMs);
            _events.Clear();

            Arena4PParticipantState attacker = RequireParticipant(attackerId);
            Arena4PParticipantState target = RequireParticipant(targetId);

            if (attacker.Status != Arena4PParticipantStatus.Active)
            {
                return false;
            }

            if (target.Status == Arena4PParticipantStatus.Eliminated || target.CurrentHp <= 0)
            {
                return false;
            }

            // Prevent self-damage and friendly fire in Teams2v2.
            if (attacker.TeamIndex == target.TeamIndex)
            {
                return false;
            }

            float variance = 0.95f + _rng.NextFloat() * 0.10f;
            int raw = (int)Math.Round((attacker.AttackPower + baseDamage) * variance);
            int damage = Math.Max(1, Math.Min(target.CurrentHp, raw));

            target.CurrentHp -= damage;
            attacker.DamageDealt += damage;
            _events.Add(new Arena4PEvent(nowMs, Arena4PEventKind.DamageApplied, attackerId, targetId, damage, Phase));

            if (target.CurrentHp == 0)
            {
                attacker.Kills++;
                EliminateParticipant(target, attackerId, nowMs);
                CheckRoundEndCondition(nowMs);
            }

            return true;
        }

        /// <summary>Marks a participant as disconnected, starting their reconnect grace timer.</summary>
        /// <remarks>
        /// Pre: Phase != Finished; participantId exists; nowMs &gt;= watermark.
        /// Post: participant enters Disconnected (or immediately Eliminated if Active and DisconnectGraceMs == 0);
        ///       reverts Ready -&gt; Lobby if disconnected pre-match.
        /// Side effects: mutates participant status, Phase, and Events.
        /// </remarks>
        public void DisconnectParticipant(int participantId, long nowMs)
        {
            Contract.Requires(Phase != ArenaMatch4PPhase.Finished, "match is already finished");
            AdvanceWatermark(nowMs);
            _events.Clear();

            Arena4PParticipantState p = RequireParticipant(participantId);
            if (p.Status == Arena4PParticipantStatus.Disconnected || p.IsForfeited)
            {
                return;
            }

            p.IsReady = false;
            p.DisconnectedAtMs = nowMs;
            p.Status = Arena4PParticipantStatus.Disconnected;
            _events.Add(new Arena4PEvent(nowMs, Arena4PEventKind.ParticipantDisconnected, participantId, -1, 0, Phase));

            if (Phase == ArenaMatch4PPhase.Ready)
            {
                TransitionPhase(ArenaMatch4PPhase.Lobby, nowMs);
                return;
            }

            if (Phase == ArenaMatch4PPhase.Active && Config.DisconnectGraceMs == 0)
            {
                p.IsForfeited = true;
                EliminateParticipant(p, -1, nowMs);
                CheckRoundEndCondition(nowMs);
            }
        }

        /// <summary>Reconnects a disconnected participant if their grace window has not expired.</summary>
        /// <remarks>
        /// Pre: Phase != Finished; participantId exists; nowMs &gt;= watermark.
        /// Post: returns true and restores participant status iff currently Disconnected and not forfeited and within grace period.
        /// Side effects: mutates participant status and Events.
        /// </remarks>
        public bool ReconnectParticipant(int participantId, long nowMs)
        {
            Contract.Requires(Phase != ArenaMatch4PPhase.Finished, "match is already finished");
            AdvanceWatermark(nowMs);
            _events.Clear();

            Arena4PParticipantState p = RequireParticipant(participantId);
            if (p.Status != Arena4PParticipantStatus.Disconnected || p.IsForfeited)
            {
                return false;
            }

            if (Phase == ArenaMatch4PPhase.Active && (nowMs - p.DisconnectedAtMs) > Config.DisconnectGraceMs)
            {
                p.IsForfeited = true;
                EliminateParticipant(p, -1, nowMs);
                CheckRoundEndCondition(nowMs);
                return false;
            }

            p.DisconnectedAtMs = -1;
            p.Status = Phase == ArenaMatch4PPhase.Active
                ? (p.CurrentHp > 0 ? Arena4PParticipantStatus.Active : Arena4PParticipantStatus.Eliminated)
                : Arena4PParticipantStatus.Waiting;
            _events.Add(new Arena4PEvent(nowMs, Arena4PEventKind.ParticipantReconnected, participantId, -1, 0, Phase));
            return true;
        }

        /// <summary>Advances time-driven phase transitions, disconnect grace expiry, and round time limits.</summary>
        /// <remarks>
        /// Pre: nowMs &gt;= watermark.
        /// Post: advances Countdown -&gt; Active, enforces Active disconnect grace &amp; timeout,
        ///       and advances RoundEnd -&gt; Countdown or Finished.
        /// Side effects: mutates Phase, participant statuses, round counters, Pcg32 state, Settlement, and Events.
        /// </remarks>
        public void Tick(long nowMs)
        {
            AdvanceWatermark(nowMs);
            _events.Clear();

            switch (Phase)
            {
                case ArenaMatch4PPhase.Countdown:
                    if (nowMs - _phaseStartMs >= Config.CountdownDurationMs)
                    {
                        StartActiveRound(nowMs);
                    }
                    break;

                case ArenaMatch4PPhase.Active:
                    EnforceDisconnectGrace(nowMs);
                    if (Phase == ArenaMatch4PPhase.Active && (nowMs - _phaseStartMs) >= Config.RoundTimeLimitMs)
                    {
                        int timeoutWinner = ResolveTimeoutWinningTeam();
                        ConcludeRound(timeoutWinner, nowMs);
                    }
                    break;

                case ArenaMatch4PPhase.RoundEnd:
                    if (nowMs - _phaseStartMs >= Config.RoundEndDurationMs)
                    {
                        AdvanceFromRoundEndInternal(nowMs);
                    }
                    break;
            }
        }

        private void StartActiveRound(long nowMs)
        {
            for (int i = 0; i < _participants.Count; i++)
            {
                Arena4PParticipantState p = _participants[i];
                if (p.IsForfeited)
                {
                    p.CurrentHp = 0;
                    p.Status = Arena4PParticipantStatus.Eliminated;
                }
                else
                {
                    p.CurrentHp = p.MaxHp;
                    p.EliminatedAtMs = -1;
                    if (p.Status != Arena4PParticipantStatus.Disconnected)
                    {
                        p.Status = Arena4PParticipantStatus.Active;
                    }
                }
            }

            TransitionPhase(ArenaMatch4PPhase.Active, nowMs);
            CheckRoundEndCondition(nowMs);
        }

        private void EnforceDisconnectGrace(long nowMs)
        {
            bool anyEliminated = false;
            for (int i = 0; i < _participants.Count; i++)
            {
                Arena4PParticipantState p = _participants[i];
                if (p.Status == Arena4PParticipantStatus.Disconnected && (nowMs - p.DisconnectedAtMs) >= Config.DisconnectGraceMs)
                {
                    p.IsForfeited = true;
                    EliminateParticipant(p, -1, nowMs);
                    anyEliminated = true;
                }
            }

            if (anyEliminated)
            {
                CheckRoundEndCondition(nowMs);
            }
        }

        private void EliminateParticipant(Arena4PParticipantState target, int killerId, long nowMs)
        {
            target.CurrentHp = 0;
            target.Status = Arena4PParticipantStatus.Eliminated;
            target.EliminatedAtMs = nowMs;
            _events.Add(new Arena4PEvent(nowMs, Arena4PEventKind.ParticipantEliminated, target.ParticipantId, killerId, 0, Phase));
        }

        private void CheckRoundEndCondition(long nowMs)
        {
            if (Phase != ArenaMatch4PPhase.Active)
            {
                return;
            }

            int survivingTeam = -1;
            int survivingTeamCount = 0;
            var seenTeams = new HashSet<int>();

            for (int i = 0; i < _participants.Count; i++)
            {
                Arena4PParticipantState p = _participants[i];
                if (p.Status != Arena4PParticipantStatus.Eliminated && p.CurrentHp > 0)
                {
                    if (seenTeams.Add(p.TeamIndex))
                    {
                        survivingTeam = p.TeamIndex;
                        survivingTeamCount++;
                    }
                }
            }

            if (survivingTeamCount <= 1)
            {
                ConcludeRound(survivingTeamCount == 1 ? survivingTeam : -1, nowMs);
            }
        }

        private int ResolveTimeoutWinningTeam()
        {
            var teams = new List<int>(_teamRoundWins.Keys);
            teams.Sort();

            int bestTeam = -1;
            int bestAlive = -1;
            int bestHp = -1;
            int bestDamage = -1;

            for (int t = 0; t < teams.Count; t++)
            {
                int teamIdx = teams[t];
                int alive = 0;
                int hp = 0;
                int dmg = 0;
                for (int i = 0; i < _participants.Count; i++)
                {
                    Arena4PParticipantState p = _participants[i];
                    if (p.TeamIndex != teamIdx)
                    {
                        continue;
                    }

                    dmg += p.DamageDealt;
                    if (p.Status != Arena4PParticipantStatus.Eliminated && p.CurrentHp > 0)
                    {
                        alive++;
                        hp += p.CurrentHp;
                    }
                }

                if (alive > bestAlive
                    || (alive == bestAlive && hp > bestHp)
                    || (alive == bestAlive && hp == bestHp && dmg > bestDamage)
                    || (alive == bestAlive && hp == bestHp && dmg == bestDamage && _rng.NextUInt(2u) == 1u))
                {
                    bestTeam = teamIdx;
                    bestAlive = alive;
                    bestHp = hp;
                    bestDamage = dmg;
                }
            }

            return bestTeam;
        }

        private void ConcludeRound(int winningTeamIndex, long nowMs)
        {
            LastRoundWinningTeam = winningTeamIndex;
            if (winningTeamIndex >= 0 && _teamRoundWins.ContainsKey(winningTeamIndex))
            {
                _teamRoundWins[winningTeamIndex]++;
            }

            TransitionPhase(ArenaMatch4PPhase.RoundEnd, nowMs);
            _events.Add(new Arena4PEvent(nowMs, Arena4PEventKind.RoundEnded, -1, -1, winningTeamIndex, Phase));

            if (Config.RoundEndDurationMs == 0)
            {
                AdvanceFromRoundEndInternal(nowMs);
            }
        }

        private void AdvanceFromRoundEndInternal(long nowMs)
        {
            int matchWinningTeam = FindMatchWinningTeam();
            int nonForfeitedTeams = CountNonForfeitedTeams();

            if (matchWinningTeam >= 0 || nonForfeitedTeams <= 1)
            {
                if (matchWinningTeam < 0 && nonForfeitedTeams == 1)
                {
                    matchWinningTeam = FindSoleNonForfeitedTeam();
                }

                FinalizeMatch(matchWinningTeam, nowMs);
                return;
            }

            CurrentRound++;
            TransitionPhase(ArenaMatch4PPhase.Countdown, nowMs);
        }

        private void FinalizeMatch(int winningTeamIndex, long nowMs)
        {
            bool isDraw = winningTeamIndex < 0;
            int winningParticipantId = -1;
            if (!isDraw && Config.Mode == ArenaMode.FreeForAll)
            {
                for (int i = 0; i < _participants.Count; i++)
                {
                    if (_participants[i].TeamIndex == winningTeamIndex)
                    {
                        winningParticipantId = _participants[i].ParticipantId;
                        break;
                    }
                }
            }

            var sorted = new List<Arena4PParticipantState>(_participants);
            sorted.Sort((a, b) =>
            {
                bool aWin = !isDraw && a.TeamIndex == winningTeamIndex;
                bool bWin = !isDraw && b.TeamIndex == winningTeamIndex;
                if (aWin != bWin)
                {
                    return aWin ? -1 : 1;
                }

                int cmp = _teamRoundWins[b.TeamIndex].CompareTo(_teamRoundWins[a.TeamIndex]);
                if (cmp != 0)
                {
                    return cmp;
                }

                cmp = b.Kills.CompareTo(a.Kills);
                if (cmp != 0)
                {
                    return cmp;
                }

                cmp = b.DamageDealt.CompareTo(a.DamageDealt);
                if (cmp != 0)
                {
                    return cmp;
                }

                return a.ParticipantId.CompareTo(b.ParticipantId);
            });

            var standings = new List<Arena4PStanding>(4);
            for (int i = 0; i < sorted.Count; i++)
            {
                Arena4PParticipantState p = sorted[i];
                standings.Add(new Arena4PStanding(
                    i + 1,
                    p.ParticipantId,
                    p.TeamIndex,
                    _teamRoundWins[p.TeamIndex],
                    p.Kills,
                    p.DamageDealt,
                    !isDraw && p.TeamIndex == winningTeamIndex));
            }

            _settlement = new Arena4PSettlement(winningTeamIndex, winningParticipantId, CurrentRound, isDraw, standings.AsReadOnly());
            _hasSettlement = true;
            TransitionPhase(ArenaMatch4PPhase.Finished, nowMs);
            _events.Add(new Arena4PEvent(nowMs, Arena4PEventKind.MatchFinished, winningParticipantId, -1, winningTeamIndex, Phase));
        }

        private int FindMatchWinningTeam()
        {
            foreach (KeyValuePair<int, int> kv in _teamRoundWins)
            {
                if (kv.Value >= Config.RoundsToWin)
                {
                    return kv.Key;
                }
            }

            return -1;
        }

        private int CountNonForfeitedTeams()
        {
            var aliveTeams = new HashSet<int>();
            for (int i = 0; i < _participants.Count; i++)
            {
                if (!_participants[i].IsForfeited)
                {
                    aliveTeams.Add(_participants[i].TeamIndex);
                }
            }

            return aliveTeams.Count;
        }

        private int FindSoleNonForfeitedTeam()
        {
            for (int i = 0; i < _participants.Count; i++)
            {
                if (!_participants[i].IsForfeited)
                {
                    return _participants[i].TeamIndex;
                }
            }

            return -1;
        }

        private bool AreAllReady()
        {
            for (int i = 0; i < _participants.Count; i++)
            {
                if (!_participants[i].IsReady || _participants[i].Status == Arena4PParticipantStatus.Disconnected)
                {
                    return false;
                }
            }

            return true;
        }

        private void TransitionPhase(ArenaMatch4PPhase next, long nowMs)
        {
            Phase = next;
            _phaseStartMs = nowMs;
            _events.Add(new Arena4PEvent(nowMs, Arena4PEventKind.PhaseChanged, -1, -1, (int)next, next));
        }

        private void AdvanceWatermark(long nowMs)
        {
            Contract.Requires(nowMs >= 0, "nowMs must be >= 0");
            Contract.Requires(nowMs >= _lastNowMs, "nowMs must be monotonic");
            _lastNowMs = nowMs;
        }

        private Arena4PParticipantState RequireParticipant(int participantId)
        {
            Contract.Requires(_byId.ContainsKey(participantId), "unknown participantId");
            return _byId[participantId];
        }

        private static void ValidateParticipants(ArenaMode mode, IReadOnlyList<Arena4PParticipantSpec> participants)
        {
            var seenIds = new HashSet<int>();
            var teamCounts = new Dictionary<int, int>(4);

            for (int i = 0; i < participants.Count; i++)
            {
                Arena4PParticipantSpec p = participants[i];
                Contract.Requires(seenIds.Add(p.ParticipantId), "duplicate ParticipantId in ArenaMatch4P");
                teamCounts.TryGetValue(p.TeamIndex, out int count);
                teamCounts[p.TeamIndex] = count + 1;
            }

            if (mode == ArenaMode.Teams2v2)
            {
                Contract.Requires(teamCounts.Count == 2, "Teams2v2 requires exactly 2 teams");
                Contract.Requires(teamCounts.TryGetValue(0, out int t0) && t0 == 2, "Teams2v2 requires 2 participants on team 0");
                Contract.Requires(teamCounts.TryGetValue(1, out int t1) && t1 == 2, "Teams2v2 requires 2 participants on team 1");
            }
            else
            {
                Contract.Requires(teamCounts.Count == 4, "4P FreeForAll requires 4 distinct team indices");
            }
        }
    }
}
