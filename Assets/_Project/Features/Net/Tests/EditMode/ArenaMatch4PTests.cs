using System.Collections.Generic;
using Cosmimera.Net.Api;
using Cosmimera.Net.Runtime.Model;
using NUnit.Framework;

namespace Cosmimera.Net.Tests
{
    /// <summary>EditMode unit tests for P6-05 4-player arena match state machine (2v2 and 4P FFA).</summary>
    /// <remarks>Pre: none. Post: verifies 6-phase lifecycle, friendly-fire guard, disconnect grace, multi-round Bo3, and deterministic settlement. Side effects: none.</remarks>
    [TestFixture]
    public sealed class ArenaMatch4PTests
    {
        private static IReadOnlyList<Arena4PParticipantSpec> Make2v2Participants()
        {
            return new[]
            {
                new Arena4PParticipantSpec(participantId: 0, teamIndex: 0, maxHp: 100, attackPower: 40),
                new Arena4PParticipantSpec(participantId: 1, teamIndex: 0, maxHp: 100, attackPower: 35),
                new Arena4PParticipantSpec(participantId: 2, teamIndex: 1, maxHp: 100, attackPower: 38),
                new Arena4PParticipantSpec(participantId: 3, teamIndex: 1, maxHp: 100, attackPower: 32),
            };
        }

        private static IReadOnlyList<Arena4PParticipantSpec> MakeFfaParticipants()
        {
            return new[]
            {
                new Arena4PParticipantSpec(participantId: 10, teamIndex: 0, maxHp: 90, attackPower: 45),
                new Arena4PParticipantSpec(participantId: 11, teamIndex: 1, maxHp: 90, attackPower: 40),
                new Arena4PParticipantSpec(participantId: 12, teamIndex: 2, maxHp: 90, attackPower: 35),
                new Arena4PParticipantSpec(participantId: 13, teamIndex: 3, maxHp: 90, attackPower: 30),
            };
        }

        private static void ReadyAllAndEnterActive(ArenaMatch4P match, ref long nowMs)
        {
            for (int i = 0; i < match.Participants.Count; i++)
            {
                nowMs += 100;
                match.SetReady(match.Participants[i].ParticipantId, true, nowMs);
            }

            Assert.That(match.Phase, Is.EqualTo(ArenaMatch4PPhase.Ready));
            nowMs += 100;
            match.BeginCountdown(nowMs);
            Assert.That(match.Phase, Is.EqualTo(ArenaMatch4PPhase.Countdown));

            nowMs += match.Config.CountdownDurationMs;
            match.Tick(nowMs);
            Assert.That(match.Phase, Is.EqualTo(ArenaMatch4PPhase.Active));
        }

        /// <summary>Verifies full 6-phase lifecycle (Lobby -&gt; Ready -&gt; Countdown -&gt; Active -&gt; RoundEnd -&gt; Finished) in 2v2 mode.</summary>
        /// <remarks>Pre: none. Post: Team 0 wins cleanly, friendly fire is blocked, and Settlement contains 4 ranked standings. Side effects: none.</remarks>
        [Test]
        public void Teams2v2_FullLifecycleAndFriendlyFireBlock_SettlesCorrectly()
        {
            var cfg = new Arena4PConfig(ArenaMode.Teams2v2, seed: 1001UL, roundsToWin: 1, countdownDurationMs: 2000, roundEndDurationMs: 1000);
            var match = new ArenaMatch4P(cfg, Make2v2Participants());
            Assert.That(match.Phase, Is.EqualTo(ArenaMatch4PPhase.Lobby));

            long now = 0;
            match.SetReady(0, true, now += 100);
            match.SetReady(1, true, now += 100);
            match.SetReady(2, true, now += 100);
            match.SetReady(3, true, now += 100);
            Assert.That(match.Phase, Is.EqualTo(ArenaMatch4PPhase.Ready));

            // Un-ready reverts Ready -> Lobby
            match.SetReady(3, false, now += 100);
            Assert.That(match.Phase, Is.EqualTo(ArenaMatch4PPhase.Lobby));
            match.SetReady(3, true, now += 100);
            Assert.That(match.Phase, Is.EqualTo(ArenaMatch4PPhase.Ready));

            match.BeginCountdown(now += 100);
            Assert.That(match.Phase, Is.EqualTo(ArenaMatch4PPhase.Countdown));
            match.Tick(now += 2000);
            Assert.That(match.Phase, Is.EqualTo(ArenaMatch4PPhase.Active));

            // Friendly fire between teammates 0 and 1 must be rejected
            bool friendlyHit = match.ApplyAttack(0, 1, 50, now += 100);
            Assert.That(friendlyHit, Is.False);
            Assert.That(match.Participants[1].CurrentHp, Is.EqualTo(100));

            // Eliminate team 1 (participants 2 and 3)
            Assert.That(match.ApplyAttack(0, 2, 120, now += 100), Is.True);
            Assert.That(match.Phase, Is.EqualTo(ArenaMatch4PPhase.Active));
            Assert.That(match.ApplyAttack(1, 3, 120, now += 100), Is.True);
            Assert.That(match.Phase, Is.EqualTo(ArenaMatch4PPhase.RoundEnd));
            Assert.That(match.LastRoundWinningTeam, Is.EqualTo(0));

            match.Tick(now += 1000);
            Assert.That(match.Phase, Is.EqualTo(ArenaMatch4PPhase.Finished));
            Assert.That(match.HasSettlement, Is.True);
            Assert.That(match.Settlement.WinningTeamIndex, Is.EqualTo(0));
            Assert.That(match.Settlement.WinningParticipantId, Is.EqualTo(-1));
            Assert.That(match.Settlement.Standings.Count, Is.EqualTo(4));
            Assert.That(match.Settlement.Standings[0].IsWinner, Is.True);
            Assert.That(match.Settlement.Standings[1].IsWinner, Is.True);
            Assert.That(match.Settlement.Standings[2].IsWinner, Is.False);
        }

        /// <summary>Verifies 4-player FreeForAll multi-round (Bo3) progression and single winner settlement.</summary>
        /// <remarks>Pre: none. Post: winner reaches 2 round wins and Settlement.WinningParticipantId matches winner. Side effects: none.</remarks>
        [Test]
        public void FreeForAll4P_BestOfThree_TransitionsAcrossRoundsAndSettlesWinner()
        {
            var cfg = new Arena4PConfig(ArenaMode.FreeForAll, seed: 2026UL, roundsToWin: 2, countdownDurationMs: 1000, roundEndDurationMs: 500);
            var match = new ArenaMatch4P(cfg, MakeFfaParticipants());
            long now = 0;
            ReadyAllAndEnterActive(match, ref now);

            // Round 1: participant 10 eliminates 11, 12, 13
            match.ApplyAttack(10, 11, 150, now += 100);
            match.ApplyAttack(10, 12, 150, now += 100);
            match.ApplyAttack(10, 13, 150, now += 100);
            Assert.That(match.Phase, Is.EqualTo(ArenaMatch4PPhase.RoundEnd));
            Assert.That(match.GetTeamRoundWins(0), Is.EqualTo(1));

            // Advance into Round 2 Countdown -> Active
            match.Tick(now += 500);
            Assert.That(match.Phase, Is.EqualTo(ArenaMatch4PPhase.Countdown));
            Assert.That(match.CurrentRound, Is.EqualTo(2));

            match.Tick(now += 1000);
            Assert.That(match.Phase, Is.EqualTo(ArenaMatch4PPhase.Active));
            Assert.That(match.Participants[1].CurrentHp, Is.EqualTo(90));

            // Round 2: participant 10 wins again -> Finished
            match.ApplyAttack(10, 11, 150, now += 100);
            match.ApplyAttack(10, 12, 150, now += 100);
            match.ApplyAttack(10, 13, 150, now += 100);
            Assert.That(match.Phase, Is.EqualTo(ArenaMatch4PPhase.RoundEnd));

            match.Tick(now += 500);
            Assert.That(match.Phase, Is.EqualTo(ArenaMatch4PPhase.Finished));
            Assert.That(match.Settlement.RoundsPlayed, Is.EqualTo(2));
            Assert.That(match.Settlement.WinningTeamIndex, Is.EqualTo(0));
            Assert.That(match.Settlement.WinningParticipantId, Is.EqualTo(10));
            Assert.That(match.Settlement.Standings[0].ParticipantId, Is.EqualTo(10));
            Assert.That(match.Settlement.Standings[0].Kills, Is.EqualTo(6));
        }

        /// <summary>Verifies disconnect grace window reconnect and forfeiture elimination when grace expires.</summary>
        /// <remarks>Pre: none. Post: reconnect within grace restores Active; exceeding grace eliminates and concludes round. Side effects: none.</remarks>
        [Test]
        public void DisconnectAndReconnect_RespectsGraceWindowAndEliminatesOnExpiry()
        {
            var cfg = new Arena4PConfig(ArenaMode.Teams2v2, seed: 555UL, roundsToWin: 1, countdownDurationMs: 1000, roundEndDurationMs: 0, disconnectGraceMs: 5000);
            var match = new ArenaMatch4P(cfg, Make2v2Participants());
            long now = 0;
            ReadyAllAndEnterActive(match, ref now);

            // Participant 2 disconnects and reconnects within 2000ms (< 5000ms grace)
            match.DisconnectParticipant(2, now += 100);
            Assert.That(match.Participants[2].Status, Is.EqualTo(Arena4PParticipantStatus.Disconnected));
            Assert.That(match.ReconnectParticipant(2, now += 2000), Is.True);
            Assert.That(match.Participants[2].Status, Is.EqualTo(Arena4PParticipantStatus.Active));

            // Both Team 1 members disconnect and let grace expire
            match.DisconnectParticipant(2, now += 100);
            match.DisconnectParticipant(3, now += 100);
            match.Tick(now += 5000);

            Assert.That(match.Phase, Is.EqualTo(ArenaMatch4PPhase.Finished));
            Assert.That(match.Settlement.WinningTeamIndex, Is.EqualTo(0));
            Assert.That(match.Participants[2].IsForfeited, Is.True);
            Assert.That(match.Participants[3].IsForfeited, Is.True);
        }

        /// <summary>Verifies deterministic timeout resolution and bit-identical replay with the same seed.</summary>
        /// <remarks>Pre: none. Post: two matches with identical seed and inputs produce identical HP, standings, and winner. Side effects: none.</remarks>
        [Test]
        public void TimeoutAndReplay_SameSeed_ProducesIdenticalSettlement()
        {
            Arena4PSettlement s1 = RunTimeoutMatch(seed: 888888UL);
            Arena4PSettlement s2 = RunTimeoutMatch(seed: 888888UL);

            Assert.That(s2.WinningTeamIndex, Is.EqualTo(s1.WinningTeamIndex));
            Assert.That(s2.WinningParticipantId, Is.EqualTo(s1.WinningParticipantId));
            Assert.That(s2.IsDraw, Is.EqualTo(s1.IsDraw));
            for (int i = 0; i < 4; i++)
            {
                Assert.That(s2.Standings[i].ParticipantId, Is.EqualTo(s1.Standings[i].ParticipantId));
                Assert.That(s2.Standings[i].DamageDealt, Is.EqualTo(s1.Standings[i].DamageDealt));
                Assert.That(s2.Standings[i].Rank, Is.EqualTo(s1.Standings[i].Rank));
            }
        }

        private static Arena4PSettlement RunTimeoutMatch(ulong seed)
        {
            var cfg = new Arena4PConfig(ArenaMode.FreeForAll, seed: seed, roundsToWin: 1, countdownDurationMs: 1000, roundEndDurationMs: 0, roundTimeLimitMs: 10000);
            var match = new ArenaMatch4P(cfg, MakeFfaParticipants());
            long now = 0;
            ReadyAllAndEnterActive(match, ref now);

            match.ApplyAttack(10, 11, 20, now += 500);
            match.ApplyAttack(12, 13, 10, now += 500);
            match.Tick(now += 10000);

            Assert.That(match.Phase, Is.EqualTo(ArenaMatch4PPhase.Finished));
            return match.Settlement;
        }
    }
}
