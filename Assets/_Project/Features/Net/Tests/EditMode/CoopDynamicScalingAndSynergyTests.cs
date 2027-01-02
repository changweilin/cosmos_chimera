using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Cosmimera.Combat;
using Cosmimera.GameData;
using Cosmimera.Net.Runtime.Model;
using NUnit.Framework;

namespace Cosmimera.Net.Tests
{
    /// <summary>EditMode tests for GD-10 co-op dynamic scaling, boss stagger, cross-player synergy overload, interruptible rescue, and wire codec.</summary>
    [TestFixture]
    public sealed class CoopDynamicScalingAndSynergyTests
    {
        private static IReadOnlyList<CoopParticipantSetup> MakeParty(int count)
        {
            var list = new List<CoopParticipantSetup>(count);
            for (int i = 1; i <= count; i++)
            {
                list.Add(new CoopParticipantSetup(peerId: i, maxHp: 200, attackStat: 40, defenseStat: 10));
            }

            return list;
        }

        private static void PumpUntil(Func<bool> done, NetRoomHost host, params NetRoomClient[] clients)
        {
            int elapsed = 0;
            while (!done() && elapsed < 2000)
            {
                host?.Poll();
                for (int i = 0; i < clients.Length; i++)
                {
                    clients[i]?.Poll();
                }

                Thread.Sleep(10);
                elapsed += 10;
            }
        }

        [Test]
        public void DynamicScaling_ScalesBossHpAndStaggerFor1To4P_AndPreservesRatiosMidFight()
        {
            int[] expectedPermille = { 1000, 1600, 2100, 2600 };
            for (int count = 1; count <= 4; count++)
            {
                var battle = new CoopBattleAuthority(
                    seed: 100UL,
                    baseBossMaxHp: 1000,
                    bossDefense: 10,
                    participants: MakeParty(count),
                    rules: CoopBattleRulesConfig.Default,
                    commandCooldownTicks: 1);

                Assert.That(battle.ActivePlayerCount, Is.EqualTo(count));
                Assert.That(battle.BossMaxHp, Is.EqualTo(expectedPermille[count - 1]));
                Assert.That(battle.BossHp, Is.EqualTo(expectedPermille[count - 1]));
                Assert.That(battle.BossStaggerCapacity, Is.EqualTo(300 * expectedPermille[count - 1] / 1000));
            }

            // Mid-fight disconnect rescales from 4P (2600) -> 3P (2100) keeping HP ratio.
            var mid = new CoopBattleAuthority(42UL, 1000, 0, MakeParty(4), CoopBattleRulesConfig.Default, commandCooldownTicks: 1);
            mid.SubmitCommand(new CoopCombatCommand(1, 1, -1, CoopCommandKind.Skill, 1, 1, 200));
            mid.StepServerTick(1);
            float ratioBefore = mid.BossHp / (float)mid.BossMaxHp;
            mid.SetParticipantConnected(4, false);
            Assert.That(mid.ActivePlayerCount, Is.EqualTo(3));
            Assert.That(mid.BossMaxHp, Is.EqualTo(2100));
            Assert.That(mid.BossHp / (float)mid.BossMaxHp, Is.EqualTo(ratioBefore).Within(0.01f));
        }

        [Test]
        public void BossStagger_TriggersOnFill_BoostsDamage_AndExpires()
        {
            var battle = new CoopBattleAuthority(7UL, 1000, 0, MakeParty(1), CoopBattleRulesConfig.Default, commandCooldownTicks: 1);
            // BossStaggerCapacity = 300; heavy hit fills it and triggers stagger for 2 ticks.
            battle.SubmitCommand(new CoopCombatCommand(1, 1, -1, CoopCommandKind.Attack, 1, 1, 350));
            battle.StepServerTick(1);
            Assert.That(battle.BossIsStaggered, Is.True);
            Assert.That(battle.Events.Any(e => e.Kind == CoopSyncEventKind.BossStaggered), Is.True);

            // At tick 3 (1 + 2), stagger expires.
            battle.StepServerTick(3);
            Assert.That(battle.BossIsStaggered, Is.False);
        }

        [Test]
        public void CrossPlayerElementalSynergy_ChargesBothPeersOverload_WhileSamePeerDoesNot()
        {
            var battle = new CoopBattleAuthority(123UL, 2000, 10, MakeParty(2), CoopBattleRulesConfig.Default, commandCooldownTicks: 1);

            // Peer 1 primes Soaked on BOSS (threshold 200 -> send buildup 220).
            Assert.That(battle.SubmitCommand(new CoopCombatCommand(
                1, 1, -1, CoopCommandKind.Attack, 1, 1, 20, Element.Water, ailmentBuildup: 220)).IsAccepted, Is.True);
            battle.StepServerTick(1);
            Assert.That(battle.HasSynergy, Is.False);
            int p1OverloadBefore = battle.Participants[0].OverloadCurrent;
            int p2OverloadBefore = battle.Participants[1].OverloadCurrent;

            // Peer 2 triggers Shock -> HighVoltageConduction cross-player synergy!
            Assert.That(battle.SubmitCommand(new CoopCombatCommand(
                2, 2, -1, CoopCommandKind.Attack, 2, 1, 20, Element.Thunder, ailmentBuildup: 220)).IsAccepted, Is.True);
            battle.StepServerTick(2);

            Assert.That(battle.HasSynergy, Is.True);
            Assert.That(battle.LastSynergy.PrimerPeerId, Is.EqualTo(1));
            Assert.That(battle.LastSynergy.TriggerPeerId, Is.EqualTo(2));
            Assert.That(battle.LastSynergy.Reaction, Is.EqualTo(AilmentReactionKind.HighVoltageConduction));
            Assert.That(battle.Events.Any(e => e.Kind == CoopSyncEventKind.CrossPlayerElementalSynergy), Is.True);

            int gain = CoopBattleRulesConfig.Default.Tuning.CrossPlayerOverloadGain;
            Assert.That(battle.Participants[0].OverloadCurrent, Is.EqualTo(p1OverloadBefore + gain));
            Assert.That(battle.Participants[1].OverloadCurrent, Is.EqualTo(p2OverloadBefore + gain + CoopBattleRulesConfig.Default.OverloadTuning.GainOnHit));
            Assert.That(battle.Participants[0].CrossPlayerSynergyCount, Is.EqualTo(1));
            Assert.That(battle.Participants[1].CrossPlayerSynergyCount, Is.EqualTo(1));

            // Same peer priming Burn & triggering Water does NOT emit a synergy.
            int synCountBefore = battle.SynergyHistory.Count;
            battle.SubmitCommand(new CoopCombatCommand(3, 1, -1, CoopCommandKind.Attack, 4, 2, 20, Element.Fire, 220));
            battle.StepServerTick(4);
            battle.SubmitCommand(new CoopCombatCommand(4, 1, -1, CoopCommandKind.Attack, 6, 3, 20, Element.Water, 220));
            battle.StepServerTick(6);
            Assert.That(battle.SynergyHistory.Count, Is.EqualTo(synCountBefore));
        }

        [Test]
        public void InterruptibleRescue_CompletesAfterChannelTicks_AndInterruptsOnDamageActionCancelOrDisconnect()
        {
            var battle = new CoopBattleAuthority(99UL, 1000, 10, MakeParty(2), CoopBattleRulesConfig.Default, commandCooldownTicks: 1);

            // Down peer 2.
            battle.ApplyBossAttack(1, targetPeerId: 2, rawPower: 500);
            Assert.That(battle.Participants[1].IsDowned, Is.True);

            // Self-revive rejected.
            Assert.That(battle.SubmitCommand(new CoopCombatCommand(1, 2, 2, CoopCommandKind.ReviveAlly, 2, 1, 0)).IsAccepted, Is.False);

            // Peer 1 begins 3-tick rescue at tick 2 -> completes at tick 5.
            Assert.That(battle.SubmitCommand(new CoopCombatCommand(2, 1, 2, CoopCommandKind.ReviveAlly, 2, 1, 0)).IsAccepted, Is.True);
            battle.StepServerTick(2);
            Assert.That(battle.Participants[0].IsChannelingRescue, Is.True);
            Assert.That(battle.Participants[1].IsDowned, Is.True);
            Assert.That(battle.Events.Any(e => e.Kind == CoopSyncEventKind.RescueChannelStarted), Is.True);

            // Tick 3 and 4: still channeling even with no new commands!
            battle.StepServerTick(3);
            Assert.That(battle.Participants[0].IsChannelingRescue, Is.True);
            Assert.That(battle.Participants[1].IsDowned, Is.True);
            battle.StepServerTick(4);
            Assert.That(battle.Participants[1].IsDowned, Is.True);

            // Tick 5: completes and revives to 50% MaxHp (100).
            battle.StepServerTick(5);
            Assert.That(battle.Participants[0].IsChannelingRescue, Is.False);
            Assert.That(battle.Participants[1].IsDowned, Is.False);
            Assert.That(battle.Participants[1].CurrentHp, Is.EqualTo(100));
            Assert.That(battle.Events.Any(e => e.Kind == CoopSyncEventKind.RescueChannelCompleted), Is.True);

            // Down peer 2 again and interrupt via boss damage >= 5% MaxHp (10).
            battle.ApplyBossAttack(6, targetPeerId: 2, rawPower: 500);
            battle.SubmitCommand(new CoopCombatCommand(3, 1, 2, CoopCommandKind.ReviveAlly, 7, 2, 0));
            battle.StepServerTick(7);
            Assert.That(battle.Participants[0].IsChannelingRescue, Is.True);
            battle.ApplyBossAttack(8, targetPeerId: 1, rawPower: 40);
            Assert.That(battle.Participants[0].IsChannelingRescue, Is.False);
            Assert.That(battle.Events.Any(e => e.Kind == CoopSyncEventKind.RescueChannelInterrupted &&
                e.Amount == (int)AllyRescueInterruptReason.RescuerDamaged), Is.True);

            // Restart and interrupt via manual CancelRescue even immediately after starting (bypassing cooldown).
            battle.SubmitCommand(new CoopCombatCommand(4, 1, 2, CoopCommandKind.ReviveAlly, 9, 3, 0));
            battle.StepServerTick(9);
            Assert.That(battle.Participants[0].IsChannelingRescue, Is.True);
            Assert.That(battle.SubmitCommand(new CoopCombatCommand(5, 1, 2, CoopCommandKind.CancelRescue, 9, 4, 0)).IsAccepted, Is.True);
            battle.StepServerTick(10);
            Assert.That(battle.Participants[0].IsChannelingRescue, Is.False);
            Assert.That(battle.Events.Any(e => e.Kind == CoopSyncEventKind.RescueChannelInterrupted &&
                e.Amount == (int)AllyRescueInterruptReason.RescuerCancelled), Is.True);

            // Restart and interrupt via rescuer disconnect.
            battle.SubmitCommand(new CoopCombatCommand(6, 1, 2, CoopCommandKind.ReviveAlly, 11, 5, 0));
            battle.StepServerTick(11);
            Assert.That(battle.Participants[0].IsChannelingRescue, Is.True);
            battle.SetParticipantConnected(1, false);
            Assert.That(battle.Participants[0].IsChannelingRescue, Is.False);
            Assert.That(battle.Events.Any(e => e.Kind == CoopSyncEventKind.RescueChannelInterrupted), Is.True);
        }

        [Test]
        public void WireCodec_RoundTripsElementalCommands_ExtendedSnapshot_AndLegacySnapshot()
        {
            var battle = new CoopBattleAuthority(55UL, 1000, 10, MakeParty(2), CoopBattleRulesConfig.Default, commandCooldownTicks: 1);

            using (var host = new NetRoomHost(NetSessionRole.ListenServer, "GD10Room", "Host", 0,
                RoomGameMode.CoOp, "verdant_planet", 55UL, 4, 12, "h1"))
            {
                host.AttachCoopBattle(battle);
                var req = new HandshakeRequest("Peer2", NetRoomInfo.CurrentProtocolVersion, 12, "h1");
                Assert.That(NetRoomClient.TryConnect("127.0.0.1", host.BoundPort, req, out NetRoomClient client, out string err), Is.True, err);
                using (client)
                {
                    PumpUntil(() => client.HandshakeCompleted && client.Handshake.Accepted, host, client);

                    // Host primes Water; client triggers Thunder over TCP -> synergy snapshot replicates!
                    battle.SubmitCommand(new CoopCombatCommand(1, 1, -1, CoopCommandKind.Attack, 1, 1, 20, Element.Water, 220));
                    battle.StepServerTick(1);
                    Assert.That(client.SendCoopCommand(new CoopCombatCommand(
                        2, 2, -1, CoopCommandKind.Attack, 2, 1, 20, Element.Thunder, 220)), Is.True);

                    PumpUntil(() => client.LastCoopSnapshot != null && client.LastCoopSnapshot.HasSynergy, host, client);
                    NetCoopBattleSnapshot snap = client.LastCoopSnapshot;
                    Assert.That(snap.ActivePlayerCount, Is.EqualTo(2));
                    Assert.That(snap.BossMaxHp, Is.EqualTo(1600));
                    Assert.That(snap.BossStaggerCapacity, Is.EqualTo(480));
                    Assert.That(snap.LastSynergy.Reaction, Is.EqualTo(AilmentReactionKind.HighVoltageConduction));
                    Assert.That(snap.ParticipantDetails.Count, Is.EqualTo(2));
                    Assert.That(snap.ParticipantDetails[0].SynergyCount, Is.EqualTo(1));
                    Assert.That(snap.ParticipantDetails[1].SynergyCount, Is.EqualTo(1));
                }
            }

            // Legacy 8-field COOP_SNAP frame remains decodable.
            string legacyFrame = "COOP_SNAP\t5\t250\t500\t1\t0\t0\t1:100:200;2:150:200";
            Assert.That(NetFraming.TryDecodeCoopSnapshot(legacyFrame, out NetCoopBattleSnapshot legacySnap), Is.True);
            Assert.That(legacySnap.ActivePlayerCount, Is.EqualTo(2));
            Assert.That(legacySnap.HasSynergy, Is.False);
            Assert.That(legacySnap.BossHp, Is.EqualTo(250));

            // Malformed elemental command and snapshot rejected fail-closed.
            Assert.That(NetFraming.TryDecodeCoopCommand("COOP_CMD\t1\t1\t-1\t0\t1\t1\t20\t99\t100", out _), Is.False);
            Assert.That(NetFraming.TryDecodeCoopCommand("COOP_CMD\t1\t1\t-1\t0\t2147483647\t1\t20", out _), Is.False);
            Assert.That(NetFraming.TryDecodeCoopCommand("COOP_CMD\t1\t1\t-1\t0\t1\t1\t999999", out _), Is.False);
            Assert.That(NetFraming.TryDecodeCoopSnapshot("COOP_SNAP\t1\t10\t100\t1\t0\t0\t\t5\t0:100:0\t\t", out _), Is.False);
        }

        [Test]
        public void Disconnected_peer_triggers_wipe_cancels_rescue_and_non_consuming_synergy_awards_once_per_prime()
        {
            var participants = new[]
            {
                new CoopParticipantSetup(1, 100, 100, 100),
                new CoopParticipantSetup(2, 100, 100, 100),
            };
            var battle = new CoopBattleAuthority(42UL, 1000, 100, participants, CoopBattleRulesConfig.Default, commandCooldownTicks: 0);

            // Non-consuming Soaked prime yields at most ONE cross-player synergy award until re-applied.
            battle.SubmitCommand(new CoopCombatCommand(1, 1, -1, CoopCommandKind.Attack, 1, 1, 10, Element.Water, 220));
            battle.StepServerTick(1);
            battle.SubmitCommand(new CoopCombatCommand(2, 2, -1, CoopCommandKind.Attack, 2, 1, 10, Element.Thunder, 220));
            battle.StepServerTick(2);
            int afterFirst = battle.Participants[0].CrossPlayerSynergyCount;
            Assert.That(afterFirst, Is.EqualTo(1));
            battle.SubmitCommand(new CoopCombatCommand(3, 2, -1, CoopCommandKind.Attack, 3, 2, 10, Element.Thunder, 220));
            battle.StepServerTick(3);
            Assert.That(battle.Participants[0].CrossPlayerSynergyCount, Is.EqualTo(afterFirst),
                "stale Soaked prime must not repeatedly farm overload");

            // Peer 1 downs -> Peer 2 starts rescue -> Peer 1 disconnects -> rescue cancelled -> Peer 2 downs -> PartyWiped.
            battle.ApplyBossAttack(3, 1, 500);
            battle.SubmitCommand(new CoopCombatCommand(4, 2, 1, CoopCommandKind.ReviveAlly, 4, 3, 0));
            battle.StepServerTick(4);
            Assert.That(battle.Participants[1].IsChannelingRescue, Is.True);
            battle.SetParticipantConnected(1, false);
            Assert.That(battle.Participants[1].IsChannelingRescue, Is.False);
            Assert.That(battle.IsPartyWiped, Is.False);
            battle.ApplyBossAttack(4, 2, 500);
            Assert.That(battle.IsPartyWiped, Is.True);
            Assert.That(battle.IsActive, Is.False);
        }
    }
}
