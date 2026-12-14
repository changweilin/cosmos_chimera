// ============================================================================
// SM-10 Patch — NUnit EditMode Tests for NG+, Polar Mythics, Roaming, Art of War & Homestead 2/3
// Target: Assets/_Project/Features/Lobby/Tests/EditMode/MythicStoryAndHomesteadTests.cs
// Zero UnityEngine dependencies.
// ============================================================================
using System.Collections.Generic;
using Cosmimera.Lobby;
using NUnit.Framework;

namespace Cosmimera.Lobby.Tests
{
    [TestFixture]
    public sealed class MythicStoryAndHomesteadTests
    {
        [Test]
        public void PolarMythic_Loop1LocksOppositePoleUntilNgPlusUnlocked()
        {
            var loop1AfterNorth = new StoryProgressSnapshot(
                tutorialDone: true, foodQuestDone: true, migratoryReturnDone: true,
                cradleFriendDuelDone: true, weaponQuestDone: true, armorQuestDone: true,
                rivalQuestDone: false, ngPlusUnlocked: false, completedTrialsCount: 9,
                firstLoopPolarMythic: MythicBeastId.Thunder, defeatedGatekeepers: null,
                completedEvents: null, capturedMythics: new[] { MythicBeastIds.ToId(MythicBeastId.Thunder) });

            var blockedSouth = NgPlusMythicEventRules.EvaluatePolarMythicFullEncounter(
                loop1AfterNorth, settlementIndex: 8, "洛恩", "雨森澄羽");
            Assert.AreEqual(StoryEncounterKind.None, blockedSouth.Kind);

            var ngPlusAfterNorth = new StoryProgressSnapshot(
                tutorialDone: true, foodQuestDone: true, migratoryReturnDone: true,
                cradleFriendDuelDone: true, weaponQuestDone: true, armorQuestDone: true,
                rivalQuestDone: true, ngPlusUnlocked: true, completedTrialsCount: 10,
                firstLoopPolarMythic: MythicBeastId.Thunder, defeatedGatekeepers: null,
                completedEvents: null, capturedMythics: new[] { MythicBeastIds.ToId(MythicBeastId.Thunder) });

            var unlockedSouth = NgPlusMythicEventRules.EvaluatePolarMythicFullEncounter(
                ngPlusAfterNorth, settlementIndex: 8, "洛恩", "雨森澄羽");
            Assert.AreEqual(StoryEncounterKind.PolarMythic, unlockedSouth.Kind);
            Assert.AreEqual(MythicBeastId.Shadow, unlockedSouth.PrimaryMythic);
            Assert.AreEqual(3, unlockedSouth.BossTeam.Count);
        }

        [Test]
        public void RoamingMythic_FleePersistsHpAndStatusAndRelocates()
        {
            var roamers = MythicStoryRules.CreateReleasedRoamers(
                MythicBeastId.Thunder, motherRegionCount: 9, cradleRegionCount: 4, seed: 12345u);
            Assert.AreEqual(2, roamers.Count);

            var fled = MythicStoryRules.ApplyFleeOutcome(
                roamers[0], remainingHpPermille: 420, statusAilmentId: "paralyze",
                motherRegionCount: 9, cradleRegionCount: 4, seed: 12345u, stepCounter: 3);
            Assert.AreEqual(420, fled.HpPermille);
            Assert.AreEqual("paralyze", fled.StatusAilmentId);
        }

        [Test]
        public void ArtOfWar_TriggersOnlyAfterAllSixBaseMythicsCaptured_AndUnlocksHomesteadSlot3()
        {
            var fiveOnly = new StoryProgressSnapshot(
                tutorialDone: true, foodQuestDone: true, migratoryReturnDone: true,
                cradleFriendDuelDone: true, weaponQuestDone: true, armorQuestDone: true,
                rivalQuestDone: true, ngPlusUnlocked: true, completedTrialsCount: 10,
                firstLoopPolarMythic: MythicBeastId.Thunder, defeatedGatekeepers: null,
                completedEvents: null, capturedMythics: new[]
                {
                    MythicBeastIds.ToId(MythicBeastId.Wind), MythicBeastIds.ToId(MythicBeastId.Forest),
                    MythicBeastIds.ToId(MythicBeastId.Fire), MythicBeastIds.ToId(MythicBeastId.Mountain),
                    MythicBeastIds.ToId(MythicBeastId.Thunder)
                });

            Assert.AreEqual(StoryEncounterKind.None,
                NgPlusMythicEventRules.EvaluateArtOfWarFinale(fiveOnly, "洛恩", "雨森澄羽").Kind);
            Assert.AreEqual(2, NgPlusMythicEventRules.EvaluateUnlockedHomesteadSlots(fiveOnly));

            var allSix = new StoryProgressSnapshot(
                tutorialDone: true, foodQuestDone: true, migratoryReturnDone: true,
                cradleFriendDuelDone: true, weaponQuestDone: true, armorQuestDone: true,
                rivalQuestDone: true, ngPlusUnlocked: true, completedTrialsCount: 10,
                firstLoopPolarMythic: MythicBeastId.Thunder, defeatedGatekeepers: null,
                completedEvents: null, capturedMythics: new[]
                {
                    MythicBeastIds.ToId(MythicBeastId.Wind), MythicBeastIds.ToId(MythicBeastId.Forest),
                    MythicBeastIds.ToId(MythicBeastId.Fire), MythicBeastIds.ToId(MythicBeastId.Mountain),
                    MythicBeastIds.ToId(MythicBeastId.Thunder), MythicBeastIds.ToId(MythicBeastId.Shadow)
                });

            var finale = NgPlusMythicEventRules.EvaluateArtOfWarFinale(allSix, "洛恩", "雨森澄羽");
            Assert.AreEqual(StoryEncounterKind.ArtOfWar, finale.Kind);
            Assert.AreEqual(MythicBeastId.ArtOfWar, finale.PrimaryMythic);
            Assert.AreEqual(3, NgPlusMythicEventRules.EvaluateUnlockedHomesteadSlots(allSix));
        }

        [Test]
        public void NgPlusUnlockTransition_ReturnsThreeLinesOnce()
        {
            var snap = new StoryProgressSnapshot(
                tutorialDone: true, foodQuestDone: true, migratoryReturnDone: true,
                cradleFriendDuelDone: true, weaponQuestDone: true, armorQuestDone: true,
                rivalQuestDone: true, ngPlusUnlocked: true, completedTrialsCount: 10,
                firstLoopPolarMythic: MythicBeastId.Thunder, defeatedGatekeepers: null,
                completedEvents: null, capturedMythics: null);

            var lines = NgPlusMythicEventRules.EvaluateNgPlusUnlockTransition(snap, "洛恩", "雨森澄羽");
            Assert.AreEqual(3, lines.Count);
        }

        [Test]
        public void NgPlusAftermathLoreCatalog_RequiresNgPlusAndResolvesAllEightChapters()
        {
            Assert.IsNull(NgPlusAftermathLoreCatalog.TryGetLocalizationKey(NgPlusAftermathLoreId.TidebreakTruth, false));
            Assert.IsNull(NgPlusAftermathLoreCatalog.TryGetLocalizationKey(NgPlusAftermathLoreId.ZeroLightSecret, false));

            foreach (NgPlusAftermathLoreId id in System.Enum.GetValues(typeof(NgPlusAftermathLoreId)))
            {
                string key = NgPlusAftermathLoreCatalog.TryGetLocalizationKey(id, true);
                Assert.IsFalse(string.IsNullOrWhiteSpace(key), $"Missing key for {id}");
            }
        }

        [Test]
        public void NgPlusDeepProgressionRules_RedemptionAndHomesteadSlot2And3_ValidateCorrectly()
        {
            Assert.IsNull(NgPlusDeepProgressionRules.TryGetUnlockedFollowerCharacterId(
                BlackHoleExecutiveRedemptionId.EvelynKovacs_ErasedStarNames, false, true));
            Assert.IsNull(NgPlusDeepProgressionRules.TryGetUnlockedFollowerCharacterId(
                BlackHoleExecutiveRedemptionId.EvelynKovacs_ErasedStarNames, true, false));
            Assert.AreEqual("chr_blackhole_leader_tech", NgPlusDeepProgressionRules.TryGetUnlockedFollowerCharacterId(
                BlackHoleExecutiveRedemptionId.EvelynKovacs_ErasedStarNames, true, true));
            Assert.AreEqual("chr_blackhole_chairman_nihilus", NgPlusDeepProgressionRules.TryGetUnlockedFollowerCharacterId(
                BlackHoleExecutiveRedemptionId.HeliosNox_WindBeyondGlass, true, true));

            Assert.IsFalse(NgPlusDeepProgressionRules.CanUnlockHomesteadSlot2(true, true, 1));
            Assert.IsTrue(NgPlusDeepProgressionRules.CanUnlockHomesteadSlot2(true, true, 2));

            Assert.IsFalse(NgPlusDeepProgressionRules.CanUnlockHomesteadSlot3(true, 3, false));
            Assert.IsTrue(NgPlusDeepProgressionRules.CanUnlockHomesteadSlot3(true, 4, false));
            Assert.IsTrue(NgPlusDeepProgressionRules.CanUnlockHomesteadSlot3(true, 0, true));

            Assert.IsFalse(NgPlusDeepProgressionRules.CanTriggerCradleMoonSunriseEpilogue(true, false));
            Assert.IsTrue(NgPlusDeepProgressionRules.CanTriggerCradleMoonSunriseEpilogue(true, true));
        }
    }
}
