using System.Collections.Generic;
using Cosmimera.Net.Runtime.Model;
using NUnit.Framework;

namespace Cosmimera.Net.Tests
{
    /// <summary>EditMode unit tests for P6-04 host-authoritative co-op battle sync and reward allocation.</summary>
    /// <remarks>Pre: none. Post: verifies command validation, deterministic ordering, Pcg32 replay, and reward conservation. Side effects: none.</remarks>
    [TestFixture]
    public sealed class CoopBattleAuthorityTests
    {
        private static IReadOnlyList<CoopParticipantSetup> CreateParty()
        {
            return new[]
            {
                new CoopParticipantSetup(peerId: 1, maxHp: 120, attackStat: 40, defenseStat: 15),
                new CoopParticipantSetup(peerId: 2, maxHp: 100, attackStat: 30, defenseStat: 12),
                new CoopParticipantSetup(peerId: 3, maxHp: 110, attackStat: 35, defenseStat: 14),
            };
        }

        /// <summary>Verifies that invalid commands (unknown actor, stale sequence, cooldown) are rejected with exact reasons.</summary>
        /// <remarks>Pre: none. Post: rejected commands emit CommandRejected with expected CoopCommandRejectReason. Side effects: none.</remarks>
        [Test]
        public void SubmitCommand_InvalidCases_ReturnExactRejectReasons()
        {
            var authority = new CoopBattleAuthority(seed: 42UL, bossMaxHp: 500, bossDefense: 10, participants: CreateParty(), commandCooldownTicks: 2);

            CoopCommandValidation unknown = authority.SubmitCommand(new CoopCombatCommand(1, 99, -1, CoopCommandKind.Attack, 1, 1, 20));
            Assert.That(unknown.IsAccepted, Is.False);
            Assert.That(unknown.RejectReason, Is.EqualTo(CoopCommandRejectReason.UnknownActor));

            CoopCommandValidation ok = authority.SubmitCommand(new CoopCombatCommand(2, 1, -1, CoopCommandKind.Attack, 1, 1, 25));
            Assert.That(ok.IsAccepted, Is.True);

            CoopCommandValidation stale = authority.SubmitCommand(new CoopCombatCommand(3, 1, -1, CoopCommandKind.Attack, 1, 1, 25));
            Assert.That(stale.IsAccepted, Is.False);
            Assert.That(stale.RejectReason, Is.EqualTo(CoopCommandRejectReason.StaleSequence));

            authority.StepServerTick(1);

            CoopCommandValidation cooldown = authority.SubmitCommand(new CoopCombatCommand(4, 1, -1, CoopCommandKind.Attack, 2, 2, 25));
            Assert.That(cooldown.IsAccepted, Is.False);
            Assert.That(cooldown.RejectReason, Is.EqualTo(CoopCommandRejectReason.CooldownActive));
        }

        /// <summary>Verifies that submitting commands in different arrival orders yields bit-identical simulation results.</summary>
        /// <remarks>Pre: none. Post: BossHp, participant damage, and events match identically across arrival permutations. Side effects: none.</remarks>
        [Test]
        public void StepServerTick_DifferentArrivalOrders_ProduceBitIdenticalState()
        {
            var cmdA = new CoopCombatCommand(10, 1, -1, CoopCommandKind.Attack, 1, 1, 30);
            var cmdB = new CoopCombatCommand(11, 2, -1, CoopCommandKind.Skill, 1, 1, 35);
            var cmdC = new CoopCombatCommand(12, 3, -1, CoopCommandKind.Attack, 1, 1, 28);

            var run1 = new CoopBattleAuthority(seed: 987654321UL, bossMaxHp: 600, bossDefense: 10, participants: CreateParty(), commandCooldownTicks: 1);
            run1.SubmitCommand(cmdA);
            run1.SubmitCommand(cmdB);
            run1.SubmitCommand(cmdC);
            run1.StepServerTick(1);

            var run2 = new CoopBattleAuthority(seed: 987654321UL, bossMaxHp: 600, bossDefense: 10, participants: CreateParty(), commandCooldownTicks: 1);
            run2.SubmitCommand(cmdC);
            run2.SubmitCommand(cmdA);
            run2.SubmitCommand(cmdB);
            run2.StepServerTick(1);

            Assert.That(run2.BossHp, Is.EqualTo(run1.BossHp));
            Assert.That(run2.Events.Count, Is.EqualTo(run1.Events.Count));
            for (int i = 0; i < run1.Events.Count; i++)
            {
                Assert.That(run2.Events[i].ActorId, Is.EqualTo(run1.Events[i].ActorId));
                Assert.That(run2.Events[i].Amount, Is.EqualTo(run1.Events[i].Amount));
                Assert.That(run2.Events[i].RemainingHp, Is.EqualTo(run1.Events[i].RemainingHp));
            }
        }

        /// <summary>Verifies guard mitigation, ally revive, and party wipe detection on boss attacks.</summary>
        /// <remarks>Pre: none. Post: guard halves incoming damage; revive restores downed ally; all downed sets IsPartyWiped. Side effects: none.</remarks>
        [Test]
        public void BossAttack_GuardReviveAndPartyWipe_BehaveDeterministically()
        {
            var soloParty = new[]
            {
                new CoopParticipantSetup(peerId: 1, maxHp: 50, attackStat: 20, defenseStat: 0),
                new CoopParticipantSetup(peerId: 2, maxHp: 50, attackStat: 20, defenseStat: 0),
            };
            var authority = new CoopBattleAuthority(seed: 77UL, bossMaxHp: 300, bossDefense: 5, participants: soloParty, commandCooldownTicks: 1);

            authority.SubmitCommand(new CoopCombatCommand(1, 1, 1, CoopCommandKind.Guard, 1, 1, 0));
            authority.StepServerTick(1);
            Assert.That(authority.Participants[0].IsGuarding, Is.True);

            authority.ApplyBossAttack(2, targetPeerId: 1, rawPower: 30);
            Assert.That(authority.Participants[0].IsGuarding, Is.False);
            Assert.That(authority.Participants[0].CurrentHp, Is.GreaterThan(25));

            authority.ApplyBossAttack(3, targetPeerId: 2, rawPower: 200);
            Assert.That(authority.Participants[1].IsDowned, Is.True);

            CoopCommandValidation revive = authority.SubmitCommand(new CoopCombatCommand(2, 1, 2, CoopCommandKind.ReviveAlly, 4, 2, 0));
            Assert.That(revive.IsAccepted, Is.True);
            authority.StepServerTick(4);
            Assert.That(authority.Participants[1].IsDowned, Is.False);
            Assert.That(authority.Participants[1].CurrentHp, Is.EqualTo(25));

            authority.ApplyBossAttack(5, targetPeerId: 1, rawPower: 300);
            authority.ApplyBossAttack(6, targetPeerId: 2, rawPower: 300);
            Assert.That(authority.IsPartyWiped, Is.True);
            Assert.That(authority.IsActive, Is.False);
        }

        /// <summary>Verifies victory detection and exact conservation &amp; determinism of co-op reward distribution.</summary>
        /// <remarks>Pre: none. Post: sum(Exp)==TotalExp, sum(Currency)==TotalCurrency, sum(BonusItems)==BonusItemCount, and identical across runs. Side effects: none.</remarks>
        [Test]
        public void DistributeRewards_AfterBossVictory_ConservesTotalsAndIsDeterministic()
        {
            IReadOnlyList<CoopPlayerReward> r1 = RunVictoryAndDistribute(seed: 20261214UL);
            IReadOnlyList<CoopPlayerReward> r2 = RunVictoryAndDistribute(seed: 20261214UL);

            Assert.That(r1.Count, Is.EqualTo(3));
            int expSum = 0;
            int curSum = 0;
            int itemSum = 0;
            for (int i = 0; i < r1.Count; i++)
            {
                expSum += r1[i].Exp;
                curSum += r1[i].Currency;
                itemSum += r1[i].BonusItems;
                Assert.That(r2[i].PeerId, Is.EqualTo(r1[i].PeerId));
                Assert.That(r2[i].Exp, Is.EqualTo(r1[i].Exp));
                Assert.That(r2[i].Currency, Is.EqualTo(r1[i].Currency));
                Assert.That(r2[i].BonusItems, Is.EqualTo(r1[i].BonusItems));
            }

            Assert.That(expSum, Is.EqualTo(1001));
            Assert.That(curSum, Is.EqualTo(503));
            Assert.That(itemSum, Is.EqualTo(7));
            Assert.That(r1[0].Exp, Is.GreaterThan(r1[1].Exp));
        }

        private static IReadOnlyList<CoopPlayerReward> RunVictoryAndDistribute(ulong seed)
        {
            var authority = new CoopBattleAuthority(seed, bossMaxHp: 120, bossDefense: 5, participants: CreateParty(), commandCooldownTicks: 1);
            authority.SubmitCommand(new CoopCombatCommand(1, 1, -1, CoopCommandKind.Skill, 1, 1, 80));
            authority.SubmitCommand(new CoopCombatCommand(2, 2, -1, CoopCommandKind.Attack, 1, 1, 15));
            authority.SubmitCommand(new CoopCombatCommand(3, 3, -1, CoopCommandKind.Attack, 1, 1, 20));
            authority.StepServerTick(1);

            Assert.That(authority.IsVictory, Is.True);
            Assert.That(authority.IsActive, Is.False);

            var pool = new CoopRewardPool(totalExp: 1001, totalCurrency: 503, bonusItemCount: 7, baseParticipationShare: 0.4f);
            return authority.DistributeRewards(pool);
        }
    }
}
