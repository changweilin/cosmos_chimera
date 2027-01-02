// ============================================================================
// SM-07 Patch — NUnit EditMode Tests for 3-Protagonist Ring & Black Hole 9-Battle Arc
// Target: Assets/_Project/Bootstrap/Tests/EditMode/BeginnerQuestAndMainStoryTests.cs
// Zero UnityEngine dependencies.
// ============================================================================
using System.Collections.Generic;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.Core;
using Cosmimera.Lobby;
using NUnit.Framework;

namespace Cosmimera.Bootstrap.Tests
{
    [TestFixture]
    public sealed class BeginnerQuestAndMainStoryTests
    {
        [TestCase("ye_chengxi", "luo_en", "yumori_sumiha")]
        [TestCase("luo_en", "yumori_sumiha", "ye_chengxi")]
        [TestCase("yumori_sumiha", "ye_chengxi", "luo_en")]
        public void ThreeProtagonistRing_AssignsFriendAndRivalAndDialogueDeterministically(
            string player, string expectedFriend, string expectedRival)
        {
            var (friend, rival) = BeginnerQuestRules.AssignCompanions(player);
            Assert.AreEqual(expectedFriend, friend);
            Assert.AreEqual(expectedRival, rival);

            var tour = BeginnerQuestWorldviewDialogues.BuildWorldviewTourDialogue(friend);
            Assert.AreEqual(3, tour.Count);
            Assert.IsFalse(string.IsNullOrWhiteSpace(tour[0].FallbackText));

            var bossIntro = BeginnerQuestWorldviewDialogues.BuildBossAndRivalIntro(friend, rival);
            Assert.AreEqual(2, bossIntro.Count);
        }

        [Test]
        public void BeginnerQuest_WipeoutAndResume_PreservesFieldStepWithoutReset()
        {
            var tracker = new BeginnerQuestTracker(BeginnerQuestStage.FriendWorldIntro);
            Assert.IsTrue(tracker.IsVillageBoundaryLocked);
            Assert.IsTrue(tracker.AdvanceVillageTour(1));
            Assert.IsTrue(tracker.OnStarterChosen());
            Assert.IsFalse(tracker.IsVillageBoundaryLocked);

            // Losing Friend 1v1 still advances to FriendFieldTutorial
            Assert.IsTrue(tracker.OnFriendBattleEnded(won: false));
            Assert.AreEqual(BeginnerQuestStage.FriendFieldTutorial, tracker.Stage);

            foreach (var step in new[] { BeginnerFieldStep.HealItem, BeginnerFieldStep.AdventureControls, BeginnerFieldStep.CaptureItem })
            {
                tracker.RestoreFieldStepForResume(step);
                Assert.IsFalse(tracker.OnBossLairReached());
            }
            tracker.RestoreFieldStepForResume(BeginnerFieldStep.Complete);
            Assert.AreEqual(BeginnerFieldStep.ReachBossLair, tracker.FieldStep);
            tracker.RestoreFieldStepForResume(BeginnerFieldStep.CaptureItem);
            Assert.AreEqual(BeginnerFieldStep.CaptureItem, tracker.FieldStep);
            Assert.IsTrue(tracker.OnWildCaptured());
            tracker.RestoreFieldStepForResume((BeginnerFieldStep)3);
            Assert.IsFalse(tracker.OnBossLairReached());
            Assert.IsTrue(tracker.OnGrassUpdraftRidden());
            Assert.IsTrue(tracker.OnBossLairReached());
            Assert.AreEqual(BeginnerQuestStage.BossAndRival2v2, tracker.Stage);

            // Wipeout returns to FriendFieldTutorial (ReachBossLair) for clean retry
            Assert.IsTrue(tracker.OnBossAndRivalWipeout());
            Assert.AreEqual(BeginnerQuestStage.FriendFieldTutorial, tracker.Stage);
            Assert.AreEqual(BeginnerFieldStep.ReachBossLair, tracker.FieldStep);
            Assert.IsTrue(tracker.OnBossLairReached());
            Assert.IsTrue(tracker.OnBossAndRivalDefeated());
            Assert.AreEqual(BeginnerQuestStage.MainWorldLobby, tracker.Stage);
        }

        [Test]
        public void BlackHoleArc_ChairmanProbe1TriggersEarlyAsDisguisedInformant()
        {
            var snap = new StoryProgressSnapshot(
                tutorialDone: true,
                foodQuestDone: true,
                migratoryReturnDone: false,
                cradleFriendDuelDone: false,
                weaponQuestDone: false,
                armorQuestDone: false,
                rivalQuestDone: false,
                ngPlusUnlocked: false,
                completedTrialsCount: 0,
                firstLoopPolarMythic: null,
                defeatedGatekeepers: null,
                completedEvents: new[] { BlackHoleMainStoryArcRules.EventLeader1Baiye },
                capturedMythics: null);

            var plan = BlackHoleMainStoryArcRules.EvaluateCoreBattleAtSettlement(snap, 2, "洛恩", "雨森澄羽");
            Assert.IsNotNull(plan);
            Assert.AreEqual(BlackHoleCoreBattleId.ChairmanProbe1_DisguisedInformant, plan.BattleId);
            Assert.IsTrue(plan.IsChairmanDisguisedAsInformant);
            Assert.IsFalse(plan.IsTwoVsTwoWithFriend);
        }

        [Test]
        public void SingularityPalace_ProgressesThroughThreeTwoVsTwoPhasesAndUnmasksChairman()
        {
            var baseEvents = new List<string>
            {
                BlackHoleMainStoryArcRules.EventLeader1Baiye,
                BlackHoleMainStoryArcRules.EventChairmanProbe1,
                BlackHoleMainStoryArcRules.EventLeader2Barba,
                BlackHoleMainStoryArcRules.EventLeader3Evelyn,
                BlackHoleMainStoryArcRules.EventLeader4Sara,
                BlackHoleMainStoryArcRules.EventChairmanProbe2,
            };

            StoryProgressSnapshot MakeSnap(IEnumerable<string> evs, bool rivalDone = false) =>
                new StoryProgressSnapshot(
                    tutorialDone: true, foodQuestDone: true, migratoryReturnDone: true,
                    cradleFriendDuelDone: true, weaponQuestDone: true, armorQuestDone: true,
                    rivalQuestDone: rivalDone, ngPlusUnlocked: rivalDone, completedTrialsCount: 10,
                    firstLoopPolarMythic: MythicBeastId.Thunder, defeatedGatekeepers: null,
                    completedEvents: evs, capturedMythics: null);

            var p1 = BlackHoleMainStoryArcRules.EvaluateCoreBattleAtSettlement(MakeSnap(baseEvents), 8, "洛恩", "雨森澄羽");
            Assert.AreEqual(BlackHoleCoreBattleId.SingularityPalace_Phase1_OuterCurtain, p1.BattleId);
            Assert.IsTrue(p1.IsTwoVsTwoWithFriend);

            baseEvents.Add(BlackHoleMainStoryArcRules.EventPalacePhase1);
            var p2 = BlackHoleMainStoryArcRules.EvaluateCoreBattleAtSettlement(MakeSnap(baseEvents), 8, "洛恩", "雨森澄羽");
            Assert.AreEqual(BlackHoleCoreBattleId.SingularityPalace_Phase2_InnerVault, p2.BattleId);

            baseEvents.Add(BlackHoleMainStoryArcRules.EventPalacePhase2);
            var p3 = BlackHoleMainStoryArcRules.EvaluateCoreBattleAtSettlement(MakeSnap(baseEvents), 8, "洛恩", "雨森澄羽");
            Assert.AreEqual(BlackHoleCoreBattleId.SingularityPalace_Phase3_ChessboardFinale, p3.BattleId);
            Assert.IsFalse(p3.IsChairmanDisguisedAsInformant);

            baseEvents.Add(BlackHoleMainStoryArcRules.EventPalacePhase3Finale);
            Assert.IsTrue(BlackHoleMainStoryArcRules.IsSingularityFinaleCleared(MakeSnap(baseEvents)));
        }

        [Test]
        public void UnifiedWorldNaming_EnforcesExactSettlementTrialMasterAndTerrainContracts()
        {
            Assert.AreEqual("#3 安地斯高地古都 城市", UnifiedWorldNaming.SettlementName(2));
            Assert.AreEqual("#7 沉星雜港 城市", UnifiedWorldNaming.SettlementName(6));
            Assert.AreEqual("卡辛·拉西德 機房試煉主", UnifiedWorldNaming.TrialMasterName("laboratory"));
            Assert.AreEqual("冰冠城堡 冰棚", UnifiedWorldNaming.TerrainName("ice_cap"));
            Assert.AreEqual("太空電梯 太空設施", UnifiedWorldNaming.TerrainName("space"));
        }

        [Test]
        public void Companion2v2UnlockRules_BeforeFriendCodex_Remains1v1AndBlocksFollowers()
        {
            var unlockedCodex = new[] { "chr_yeh_chengxi", "chr_trial_kassin_rasheed" };

            Assert.IsFalse(Companion2v2UnlockRules.Is2v2Unlocked(false));
            Assert.AreEqual(BattleFormatMode.Single1v1, Companion2v2UnlockRules.GetDefaultBattleFormat(false));
            Assert.IsFalse(Companion2v2UnlockRules.IsDoubleBattleCategoryAvailable(DoubleBattleCategory.WildNicheConflict, false));
            Assert.IsFalse(Companion2v2UnlockRules.IsDoubleBattleCategoryAvailable(DoubleBattleCategory.DoubleNpcBattle, false));
            Assert.IsFalse(Companion2v2UnlockRules.IsDoubleBattleCategoryAvailable(DoubleBattleCategory.DoubleArenaBattle, false));
            Assert.IsEmpty(Companion2v2UnlockRules.GetAvailableDoubleBattleCategories(false));
            Assert.IsFalse(Companion2v2UnlockRules.TryCreateFollowerSelection(
                "chr_trial_kassin_rasheed",
                FollowerLoadoutMode.Native,
                unlockedCodex,
                false,
                out _));
        }

        [Test]
        public void Companion2v2UnlockRules_AfterFriendCodex_Unlocks2v2AndSupportsBothFollowerLoadoutModes()
        {
            var unlockedCodex = new[] { "chr_yeh_chengxi", "chr_roen", "chr_trial_li_cuiyun" };

            Assert.IsTrue(Companion2v2UnlockRules.Is2v2Unlocked(true));
            Assert.AreEqual(BattleFormatMode.Double2v2, Companion2v2UnlockRules.GetDefaultBattleFormat(true));
            Assert.AreEqual(4, Companion2v2UnlockRules.GetAvailableDoubleBattleCategories(true).Count);
            Assert.IsTrue(Companion2v2UnlockRules.IsDoubleBattleCategoryAvailable(DoubleBattleCategory.WildNicheConflict, true));
            Assert.IsTrue(Companion2v2UnlockRules.IsDoubleBattleCategoryAvailable(DoubleBattleCategory.DoubleNpcBattle, true));
            Assert.IsTrue(Companion2v2UnlockRules.IsDoubleBattleCategoryAvailable(DoubleBattleCategory.DoubleArenaBattle, true));

            Assert.IsTrue(Companion2v2UnlockRules.TryCreateFollowerSelection(
                "chr_trial_li_cuiyun",
                FollowerLoadoutMode.Native,
                unlockedCodex,
                true,
                out var nativeFollower));
            Assert.IsTrue(nativeFollower.IsAiControlled);
            Assert.AreEqual(FollowerLoadoutMode.Native, nativeFollower.LoadoutMode);

            Assert.IsTrue(Companion2v2UnlockRules.TryCreateFollowerSelection(
                "chr_roen",
                FollowerLoadoutMode.Custom,
                unlockedCodex,
                true,
                out var customFollower));
            Assert.IsTrue(customFollower.IsAiControlled);
            Assert.AreEqual(FollowerLoadoutMode.Custom, customFollower.LoadoutMode);

            // Unobtained character codex entry must be rejected
            Assert.IsFalse(Companion2v2UnlockRules.TryCreateFollowerSelection(
                "chr_amemori_sumiha",
                FollowerLoadoutMode.Native,
                unlockedCodex,
                true,
                out _));
        }

        [Test]
        public void ChairmanProbe2_DynamicFinalPoleLock_DoesNotTriggerPrematurelyAndSupportsBothPoles()
        {
            // Only 8 trials done -> visiting #8 (index 7) must NOT trigger Battle 6 prematurely
            var earlyPole = new StoryProgressSnapshot(
                tutorialDone: true, foodQuestDone: true, migratoryReturnDone: true,
                cradleFriendDuelDone: true, weaponQuestDone: true, armorQuestDone: true,
                rivalQuestDone: false, ngPlusUnlocked: false, completedTrialsCount: 8,
                firstLoopPolarMythic: null, defeatedGatekeepers: null,
                completedEvents: new[] { BlackHoleMainStoryArcRules.EventLeader4Sara },
                capturedMythics: null);
            var premature = BlackHoleMainStoryArcRules.EvaluateCoreBattleAtSettlement(earlyPole, 7, "洛恩", "雨森澄羽");
            Assert.IsNull(premature);

            // 9 trials done -> visiting #8 (canonical final pole) triggers Battle 6 at North Pole lock
            var nineTrials = new StoryProgressSnapshot(
                tutorialDone: true, foodQuestDone: true, migratoryReturnDone: true,
                cradleFriendDuelDone: true, weaponQuestDone: true, armorQuestDone: true,
                rivalQuestDone: false, ngPlusUnlocked: false, completedTrialsCount: 9,
                firstLoopPolarMythic: null, defeatedGatekeepers: null,
                completedEvents: new[] { BlackHoleMainStoryArcRules.EventLeader4Sara },
                capturedMythics: null);
            var northPlan = BlackHoleMainStoryArcRules.EvaluateCoreBattleAtSettlement(nineTrials, 7, "洛恩", "雨森澄羽");
            Assert.IsNotNull(northPlan);
            Assert.AreEqual(BlackHoleCoreBattleId.ChairmanProbe2_DisguisedInformant, northPlan.BattleId);
            Assert.AreEqual("story.bh.loc.north_pole_lock", northPlan.LocationKey);
            Assert.IsTrue(northPlan.IsChairmanDisguisedAsInformant);

            // 9 trials done -> visiting #9 (alternate final pole) triggers Battle 6 at South Pole lock
            var southPlan = BlackHoleMainStoryArcRules.EvaluateCoreBattleAtSettlement(nineTrials, 8, "洛恩", "雨森澄羽");
            Assert.IsNotNull(southPlan);
            Assert.AreEqual(BlackHoleCoreBattleId.ChairmanProbe2_DisguisedInformant, southPlan.BattleId);
            Assert.AreEqual("story.bh.loc.south_pole_lock", southPlan.LocationKey);
            Assert.IsTrue(southPlan.IsChairmanDisguisedAsInformant);
        }
    }
}
