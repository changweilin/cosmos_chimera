using System.IO;
using Cosmimera.Core.Contracts;
using Cosmimera.Creatures;
using Cosmimera.GameData;
using NUnit.Framework;
using UnityEngine;

namespace Cosmimera.Save.Tests
{
    public sealed class LobbySaveStoryTests
    {
        private static readonly Progression Progression = Progression.FromJson(
            File.ReadAllText(Path.Combine(Application.dataPath, "../Data/balance.json")));

        private static LobbySave Load(string json) =>
            LobbySave.FromJson(json, Progression, _ => CreatureStage.Juvenile);

        [Test]
        public void Format_version_23_round_trips_and_clones_all_story_and_mythic_fields()
        {
            Assert.That(LobbySave.FormatVersion, Is.GreaterThanOrEqualTo(23));

            var save = new LobbySave();
            save.CompleteFoodQuest();
            save.CompleteMigratoryReturn();
            save.CompleteCradleFriendDuel();
            save.CompleteWeaponQuest();
            save.CompleteArmorQuest();
            save.RecordGatekeeperDefeated(1);
            save.RecordGatekeeperDefeated(7);
            save.RecordGatekeeperDefeated(8);
            save.RecordStoryEvent("polar_mythic_thunder");
            save.SetFirstLoopPolarMythic("thunder");
            save.RecordMythicCaptured("thunder");
            save.UpsertRoamingMythic(new LobbySave.RoamingMythicSaveEntry(
                "wind", "mother_planet", 14, 420, "paralysis"));
            save.UpsertRoamingMythic(new LobbySave.RoamingMythicSaveEntry(
                "fire", "cradle_moon", 3, 1000, string.Empty));

            LobbySave cloned = save.Clone();
            Assert.That(cloned.ToJson(), Is.EqualTo(save.ToJson()));

            LobbySave loaded = Load(save.ToJson());
            Assert.That(loaded.LoadedFormatVersion, Is.EqualTo(LobbySave.FormatVersion));
            Assert.That(loaded.WeaponQuestDone, Is.True);
            Assert.That(loaded.ArmorQuestDone, Is.True);
            Assert.That(loaded.CradleFriendDuelDone, Is.True);
            Assert.That(loaded.FirstLoopPolarMythic, Is.EqualTo("thunder"));
            Assert.That(loaded.HasDefeatedGatekeeper(1), Is.True);
            Assert.That(loaded.HasDefeatedGatekeeper(7), Is.True);
            Assert.That(loaded.HasDefeatedGatekeeper(8), Is.True);
            Assert.That(loaded.HasDefeatedGatekeeper(2), Is.False);
            Assert.That(loaded.HasStoryEvent("polar_mythic_thunder"), Is.True);
            Assert.That(loaded.HasCapturedMythic("thunder"), Is.True);
            Assert.That(loaded.RoamingMythicsSnapshot().Count, Is.EqualTo(2));

            LobbySave.RoamingMythicSaveEntry wind = loaded.RoamingMythicsSnapshot()[1]; // sorted: fire, wind
            Assert.That(wind.Id, Is.EqualTo("wind"));
            Assert.That(wind.PlanetId, Is.EqualTo("mother_planet"));
            Assert.That(wind.RegionIndex, Is.EqualTo(14));
            Assert.That(wind.HpPermille, Is.EqualTo(420));
            Assert.That(wind.StatusAilmentId, Is.EqualTo("paralysis"));

            // Capturing a roaming mythic removes it from the active roamers list.
            Assert.That(loaded.RecordMythicCaptured("wind"), Is.True);
            Assert.That(loaded.RoamingMythicsSnapshot().Count, Is.EqualTo(1));
            Assert.That(loaded.RoamingMythicsSnapshot()[0].Id, Is.EqualTo("fire"));
        }

        [Test]
        public void Format_22_legacy_save_loads_with_empty_v23_defaults()
        {
            string v22Json = new LobbySave().ToJson().Replace(
                "\"version\": " + LobbySave.FormatVersion,
                "\"version\": 22");
            LobbySave migrated = Load(v22Json);
            Assert.That(migrated.LoadedFormatVersion, Is.EqualTo(22));
            Assert.That(migrated.WeaponQuestDone, Is.False);
            Assert.That(migrated.ArmorQuestDone, Is.False);
            Assert.That(migrated.CradleFriendDuelDone, Is.False);
            Assert.That(migrated.FirstLoopPolarMythic, Is.Empty);
            Assert.That(migrated.DefeatedGatekeepersSnapshot(), Is.Empty);
            Assert.That(migrated.CompletedStoryEventsSnapshot(), Is.Empty);
            Assert.That(migrated.CapturedMythicsSnapshot(), Is.Empty);
            Assert.That(migrated.RoamingMythicsSnapshot(), Is.Empty);
        }

        [Test]
        public void Invalid_preconditions_and_corrupted_v23_json_are_rejected()
        {
            var save = new LobbySave();
            Assert.Throws<ContractException>(() => save.HasDefeatedGatekeeper(0));
            Assert.Throws<ContractException>(() => save.RecordGatekeeperDefeated(9));
            Assert.Throws<ContractException>(() => save.SetFirstLoopPolarMythic("wind"));
            save.SetFirstLoopPolarMythic("thunder");
            Assert.Throws<ContractException>(() => save.SetFirstLoopPolarMythic("shadow"));
            Assert.Throws<ContractException>(() => new LobbySave.RoamingMythicSaveEntry(
                "wind", "mother_planet", 0, 0, string.Empty));

            string badPolar = "{\"version\":" + LobbySave.FormatVersion +
                ",\"next_instance_id\":1,\"first_loop_polar_mythic\":\"wind\"}";
            Assert.Throws<InvalidDataException>(() => Load(badPolar));

            string badGatekeeper = "{\"version\":" + LobbySave.FormatVersion +
                ",\"next_instance_id\":1,\"defeated_gatekeepers\":[9]}";
            Assert.Throws<InvalidDataException>(() => Load(badGatekeeper));

            string badRoamerHp = "{\"version\":" + LobbySave.FormatVersion +
                ",\"next_instance_id\":1,\"roaming_mythics\":[{\"id\":\"wind\",\"planet_id\":\"mother_planet\",\"region_index\":0,\"hp_permille\":0,\"status_ailment_id\":\"\"}]}";
            Assert.Throws<InvalidDataException>(() => Load(badRoamerHp));
        }

        [Test]
        public void Format_version_25_round_trips_tracked_quest_and_completed_side_quests_and_migrates_v24()
        {
            Assert.That(LobbySave.FormatVersion, Is.GreaterThanOrEqualTo(25));

            var save = new LobbySave();
            save.SetTrackedQuest("side_mount");
            Assert.That(save.RecordSideQuestCompleted("side_mount"), Is.True);
            Assert.That(save.RecordSideQuestCompleted("side_mount"), Is.False);
            Assert.That(save.RecordSideQuestCompleted("side_fly"), Is.True);

            LobbySave cloned = save.Clone();
            Assert.That(cloned.ToJson(), Is.EqualTo(save.ToJson()));

            LobbySave loaded = Load(save.ToJson());
            Assert.That(loaded.TrackedQuestId, Is.EqualTo("side_mount"));
            Assert.That(loaded.HasCompletedSideQuest("side_mount"), Is.True);
            Assert.That(loaded.HasCompletedSideQuest("side_fly"), Is.True);
            Assert.That(loaded.HasCompletedSideQuest("side_dive"), Is.False);
            Assert.That(loaded.CompletedSideQuestsSnapshot(), Is.EqualTo(new[] { "side_fly", "side_mount" }));

            loaded.SetTrackedQuest(string.Empty);
            Assert.That(loaded.TrackedQuestId, Is.Empty);

            string v24Json = new LobbySave().ToJson().Replace(
                "\"version\": " + LobbySave.FormatVersion,
                "\"version\": 24");
            LobbySave migrated = Load(v24Json);
            Assert.That(migrated.LoadedFormatVersion, Is.EqualTo(24));
            Assert.That(migrated.TrackedQuestId, Is.Empty);
            Assert.That(migrated.CompletedSideQuestsSnapshot(), Is.Empty);

            Assert.Throws<ContractException>(() => save.SetTrackedQuest("Invalid-ID"));
            Assert.Throws<ContractException>(() => save.RecordSideQuestCompleted("Invalid-ID"));
            Assert.Throws<ContractException>(() => save.HasCompletedSideQuest(string.Empty));

            string badTracked = "{\"version\":" + LobbySave.FormatVersion +
                ",\"next_instance_id\":1,\"tracked_quest_id\":\"Bad ID\"}";
            Assert.Throws<InvalidDataException>(() => Load(badTracked));

            string dupSide = "{\"version\":" + LobbySave.FormatVersion +
                ",\"next_instance_id\":1,\"completed_side_quests\":[\"side_mount\",\"side_mount\"]}";
            Assert.Throws<InvalidDataException>(() => Load(dupSide));
        }
    }
}
