using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using NUnit.Framework;

namespace Cosmimera.Lobby.Tests
{
    public sealed class QuestNavigationRulesTests
    {
        private static StoryProgressSnapshot Snapshot(
            bool tutorialDone = true,
            bool foodDone = false,
            bool migratoryDone = false,
            bool cradleDuelDone = false,
            bool weaponDone = false,
            bool armorDone = false,
            bool rivalDone = false,
            bool ngPlus = false,
            int trials = 0,
            MythicBeastId? firstPolar = null,
            IEnumerable<int> defeatedGatekeepers = null,
            IEnumerable<string> capturedMythics = null,
            IReadOnlyList<RoamingMythicState> roamers = null,
            IEnumerable<string> completedTrials = null,
            IEnumerable<string> completedSideQuests = null,
            string trackedQuestId = null)
        {
            return new StoryProgressSnapshot(
                tutorialDone, foodDone, migratoryDone, cradleDuelDone,
                weaponDone, armorDone, rivalDone, ngPlus,
                trials, firstPolar, defeatedGatekeepers, null, capturedMythics, roamers,
                completedTrials, completedSideQuests, trackedQuestId);
        }

        [Test]
        public void SideQuestCatalog_covers_all_60_unique_field_utilities_with_valid_metadata()
        {
            Assert.That(SideQuestCatalog.All.Count, Is.EqualTo(60));
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var utilities = new HashSet<FieldUtility>();

            for (int i = 0; i < SideQuestCatalog.All.Count; i++)
            {
                SideQuestSpec spec = SideQuestCatalog.All[i];
                Assert.That(spec.Id, Does.StartWith("side_"));
                Assert.That(ids.Add(spec.Id), Is.True, $"duplicate id: {spec.Id}");
                Assert.That(spec.Utility, Is.Not.EqualTo(FieldUtility.None));
                Assert.That(utilities.Add(spec.Utility), Is.True, $"duplicate utility: {spec.Utility}");
                Assert.That(spec.PreferredSettlementIndex, Is.InRange(0, 8));
                Assert.That(spec.Title, Is.Not.Empty);
                Assert.That(spec.GiverName, Is.Not.Empty);
                Assert.That(spec.Summary, Is.Not.Empty);
                Assert.That(spec.Hint, Is.Not.Empty);
                Assert.That(SideQuestCatalog.TryGet(spec.Id, out SideQuestSpec fetched), Is.True);
                Assert.That(fetched.Utility, Is.EqualTo(spec.Utility));
            }

            Assert.That(SideQuestCatalog.TryGet("nonexistent_side_quest", out _), Is.False);
            Assert.That(SideQuestCatalog.TryGet(string.Empty, out _), Is.False);
        }

        [Test]
        public void SideQuestCatalog_BuildStatuses_tracks_unlock_and_completion()
        {
            StoryProgressSnapshot preTutorial = Snapshot(tutorialDone: false);
            List<SideQuestStatus> locked = SideQuestCatalog.BuildStatuses(preTutorial, PlanetSize.Asteroid);
            Assert.That(locked.Count, Is.EqualTo(60));
            foreach (SideQuestStatus st in locked)
            {
                Assert.That(st.Unlocked, Is.False);
                Assert.That(st.Completed, Is.False);
            }

            StoryProgressSnapshot mid = Snapshot(
                tutorialDone: true,
                completedSideQuests: new[] { "side_mount", "side_fly" });
            List<SideQuestStatus> midStatuses = SideQuestCatalog.BuildStatuses(mid, PlanetSize.Moon);
            SideQuestStatus mount = midStatuses.Find(s => s.Spec.Id == "side_mount");
            SideQuestStatus fly = midStatuses.Find(s => s.Spec.Id == "side_fly");
            SideQuestStatus levitate = midStatuses.Find(s => s.Spec.Id == "side_levitate");
            Assert.That(mount.Unlocked, Is.True);
            Assert.That(mount.Completed, Is.True);
            Assert.That(fly.Unlocked, Is.True, "already completed side quest stays unlocked");
            Assert.That(fly.Completed, Is.True);
            Assert.That(levitate.Unlocked, Is.False, "levitate requires Planet tier");
        }

        [Test]
        public void BuildMainQuestDetails_produces_10_tracks_with_dynamic_targets()
        {
            // Before defeating gatekeeper #3 (index 2), lower trials targets Settlement #3.
            StoryProgressSnapshot preGate3 = Snapshot(foodDone: true);
            List<QuestHintDetail> dPre = QuestNavigationRules.BuildMainQuestDetails(preGate3, "洛恩", "雨森澄羽");
            Assert.That(dPre.Count, Is.EqualTo(10));
            foreach (QuestHintDetail q in dPre)
            {
                Assert.That(q.CurrentObjective, Is.Not.Empty, q.QuestId);
                Assert.That(q.Hints.Count, Is.GreaterThanOrEqualTo(1), q.QuestId);
            }
            Assert.That(dPre[1].TargetKind, Is.EqualTo(QuestNavTargetKind.MotherSettlement));
            Assert.That(dPre[1].TargetSettlementIndex, Is.EqualTo(2));

            // After defeating gatekeeper #3, points to first uncompleted trial ("laboratory"), then "rainforest".
            StoryProgressSnapshot afterLab = Snapshot(
                foodDone: true,
                defeatedGatekeepers: new[] { 2 },
                completedTrials: new[] { "laboratory" });
            List<QuestHintDetail> dLab = QuestNavigationRules.BuildMainQuestDetails(afterLab, "洛恩", "雨森澄羽");
            Assert.That(dLab[1].TargetKind, Is.EqualTo(QuestNavTargetKind.MotherTrialEntrance));
            Assert.That(dLab[1].TargetTerrainId, Is.EqualTo("rainforest"));

            // After Migratory Return but before Cradle duel, targets CradleMoonHome.
            StoryProgressSnapshot cradleDuelPending = Snapshot(foodDone: true, migratoryDone: true, cradleDuelDone: false);
            List<QuestHintDetail> dCradle = QuestNavigationRules.BuildMainQuestDetails(cradleDuelPending, "洛恩", "雨森澄羽");
            Assert.That(dCradle[2].TargetKind, Is.EqualTo(QuestNavTargetKind.CradleMoonHome));
            Assert.That(dCradle[2].TargetPlanet, Is.EqualTo(StoryPlanetId.CradleMoon));

            // Active roamer targets RoamingRegion on the roamer's planet.
            StoryProgressSnapshot roaming = Snapshot(
                firstPolar: MythicBeastId.Thunder,
                capturedMythics: new[] { "thunder" },
                roamers: new[] { new RoamingMythicState(MythicBeastId.Wind, StoryPlanetId.CradleMoon, 5, 650, "burn") });
            List<QuestHintDetail> dRoam = QuestNavigationRules.BuildMainQuestDetails(roaming, "洛恩", "雨森澄羽");
            Assert.That(dRoam[8].TargetKind, Is.EqualTo(QuestNavTargetKind.RoamingRegion));
            Assert.That(dRoam[8].TargetPlanet, Is.EqualTo(StoryPlanetId.CradleMoon));
            Assert.That(dRoam[8].TargetRegionIndex, Is.EqualTo(5));

            // Art of War unlocks target once all 6 base mythics are captured.
            StoryProgressSnapshot six = Snapshot(
                capturedMythics: new[] { "wind", "forest", "fire", "mountain", "thunder", "shadow" });
            List<QuestHintDetail> dArt = QuestNavigationRules.BuildMainQuestDetails(six, "洛恩", "雨森澄羽");
            Assert.That(dArt[9].TargetKind, Is.EqualTo(QuestNavTargetKind.MotherSettlement));
            Assert.That(dArt[9].TargetSettlementIndex, Is.EqualTo(0));
        }

        [Test]
        public void ResolveTrackedQuest_respects_manual_pin_and_auto_falls_back()
        {
            StoryProgressSnapshot autoSnap = Snapshot(tutorialDone: true, foodDone: false);
            QuestHintDetail autoPicked = QuestNavigationRules.ResolveTrackedQuest(
                autoSnap, PlanetSize.Asteroid, "洛恩", "雨森澄羽");
            Assert.That(autoPicked.QuestId, Is.EqualTo("story_food_line"));

            StoryProgressSnapshot pinnedSide = Snapshot(
                tutorialDone: true,
                trackedQuestId: "side_mount");
            QuestHintDetail sidePicked = QuestNavigationRules.ResolveTrackedQuest(
                pinnedSide, PlanetSize.Asteroid, "洛恩", "雨森澄羽");
            Assert.That(sidePicked.QuestId, Is.EqualTo("side_mount"));
            Assert.That(sidePicked.Kind, Is.EqualTo(QuestCategoryKind.SideQuest));
            Assert.That(sidePicked.TargetKind, Is.EqualTo(QuestNavTargetKind.MotherSettlement));
            Assert.That(sidePicked.TargetSettlementIndex, Is.EqualTo(0));

            StoryProgressSnapshot invalidPin = Snapshot(
                tutorialDone: true,
                foodDone: true,
                trackedQuestId: "unknown_quest_id");
            QuestHintDetail fallback = QuestNavigationRules.ResolveTrackedQuest(
                invalidPin, PlanetSize.Moon, "洛恩", "雨森澄羽");
            Assert.That(fallback.QuestId, Is.EqualTo("story_trials_lower"));
        }

        [Test]
        public void ResolveCrossPlanetNote_flags_only_when_target_is_on_other_body()
        {
            StoryProgressSnapshot cradleDuel = Snapshot(foodDone: true, migratoryDone: true, cradleDuelDone: false);
            QuestHintDetail detail = QuestNavigationRules.BuildMainQuestDetails(cradleDuel, "洛恩", "雨森澄羽")[2];
            Assert.That(QuestNavigationRules.ResolveCrossPlanetNote(detail, StoryPlanetId.MotherPlanet), Is.Not.Empty);
            Assert.That(QuestNavigationRules.ResolveCrossPlanetNote(detail, StoryPlanetId.CradleMoon), Is.Empty);

            StoryProgressSnapshot food = Snapshot(tutorialDone: true);
            QuestHintDetail motherDetail = QuestNavigationRules.BuildMainQuestDetails(food, "洛恩", "雨森澄羽")[0];
            Assert.That(QuestNavigationRules.ResolveCrossPlanetNote(motherDetail, StoryPlanetId.MotherPlanet), Is.Empty);
            Assert.That(QuestNavigationRules.ResolveCrossPlanetNote(motherDetail, StoryPlanetId.CradleMoon), Is.Not.Empty);
        }

        [Test]
        public void Invalid_preconditions_throw_contract_exception()
        {
            StoryProgressSnapshot snap = Snapshot();
            Assert.Throws<ContractException>(() => snap.HasTrialBadge(string.Empty));
            Assert.Throws<ContractException>(() => snap.HasCompletedSideQuest(null));
            Assert.Throws<ContractException>(() => SideQuestCatalog.BuildStatuses(null, PlanetSize.Asteroid));
            Assert.Throws<ContractException>(() => SideQuestCatalog.BuildStatuses(snap, (PlanetSize)99));
            Assert.Throws<ContractException>(() => QuestNavigationRules.BuildMainQuestDetails(null, "a", "b"));
            Assert.Throws<ContractException>(() => QuestNavigationRules.ResolveTrackedQuest(null, PlanetSize.Asteroid, "a", "b"));
            Assert.Throws<ContractException>(() => QuestNavigationRules.FindQuestDetail("side_mount", null, PlanetSize.Asteroid, "a", "b", out _));
        }
    }
}
