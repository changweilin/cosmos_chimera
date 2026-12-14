using System;
using System.IO;
using Cosmimera.Core.Contracts;
using Cosmimera.Creatures;
using Cosmimera.GameData;
using Cosmimera.Save;
using NUnit.Framework;
using UnityEngine;

namespace Cosmimera.Save.Tests
{
    public sealed class SaveSlotStoreTests
    {
        private string _tempDir;
        private Progression _progression;
        private static CreatureStage? StageOf(string _) => CreatureStage.Juvenile;

        [SetUp]
        public void SetUp()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "cosmimera_save_slot_tests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
            _progression = Progression.FromJson(File.ReadAllText(
                Path.Combine(Path.GetFullPath(Path.Combine(Application.dataPath, "..")), "Data", "balance.json")));
        }

        [TearDown]
        public void TearDown()
        {
            if (!string.IsNullOrEmpty(_tempDir) && Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, recursive: true);
            }
        }

        [Test]
        public void WriteAtomicWithBackup_RotatesUpToThreeGenerations()
        {
            string path = SaveSlotStore.SlotPath(_tempDir, 0);

            for (int xp = 10; xp <= 40; xp += 10)
            {
                var save = new LobbySave();
                save.SetPlayerExp(xp, _progression);
                SaveSlotStore.WriteAtomicWithBackup(save, path);
            }

            LobbySave primary = SaveSlotStore.LoadWithRecovery(path, _progression, StageOf, out SaveLoadOutcome outcome, out _);
            Assert.AreEqual(SaveLoadOutcome.LoadedPrimary, outcome);
            Assert.AreEqual(40, primary.PlayerExp);

            Assert.AreEqual(30, LobbySave.FromJson(File.ReadAllText(SaveSlotStore.BackupPath(path, 1)), _progression, StageOf).PlayerExp);
            Assert.AreEqual(20, LobbySave.FromJson(File.ReadAllText(SaveSlotStore.BackupPath(path, 2)), _progression, StageOf).PlayerExp);
            Assert.AreEqual(10, LobbySave.FromJson(File.ReadAllText(SaveSlotStore.BackupPath(path, 3)), _progression, StageOf).PlayerExp);
        }

        [Test]
        public void LoadWithRecovery_FallsBackToNewestValidBackupWhenPrimaryCorrupted()
        {
            string path = SaveSlotStore.SlotPath(_tempDir, 1);

            var v1 = new LobbySave();
            v1.SetPlayerExp(100, _progression);
            SaveSlotStore.WriteAtomicWithBackup(v1, path);

            var v2 = new LobbySave();
            v2.SetPlayerExp(250, _progression);
            SaveSlotStore.WriteAtomicWithBackup(v2, path);

            // Simulate truncated write / disk corruption on primary and bak1.
            File.WriteAllText(path, "{ \"format_version\": 29, \"player_exp\": ");
            LobbySave recovered1 = SaveSlotStore.LoadWithRecovery(path, _progression, StageOf, out SaveLoadOutcome out1, out string src1);
            Assert.AreEqual(SaveLoadOutcome.RecoveredFromBackup, out1);
            Assert.AreEqual(SaveSlotStore.BackupPath(path, 1), src1);
            Assert.AreEqual(100, recovered1.PlayerExp);
            Assert.IsTrue(File.Exists(path + ".corrupt"));
        }

        [Test]
        public void LoadWithRecovery_ReturnsCorruptedUnrecoverableWhenAllCopiesInvalid()
        {
            string path = SaveSlotStore.SlotPath(_tempDir, 2);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, "not json at all");
            File.WriteAllText(SaveSlotStore.BackupPath(path, 1), "");

            LobbySave result = SaveSlotStore.LoadWithRecovery(path, _progression, StageOf, out SaveLoadOutcome outcome, out string src);
            Assert.NotNull(result);
            Assert.AreEqual(SaveLoadOutcome.CorruptedUnrecoverable, outcome);
            Assert.IsNull(src);
        }

        [Test]
        public void MultiSlot_MigrateLegacyAndDeleteSlot_IsolatesSlots()
        {
            var legacy = new LobbySave();
            legacy.SetPlayerExp(77, _progression);
            legacy.Write(Path.Combine(_tempDir, "lobby.json"));

            Assert.IsTrue(SaveSlotStore.MigrateLegacySingleSaveIfNeeded(_tempDir));
            Assert.IsFalse(SaveSlotStore.MigrateLegacySingleSaveIfNeeded(_tempDir));

            var slot1 = new LobbySave();
            slot1.SetPlayerExp(150, _progression);
            SaveSlotStore.WriteAtomicWithBackup(slot1, SaveSlotStore.SlotPath(_tempDir, 1));

            SaveSlotSummary[] summaries = SaveSlotStore.ListSlots(_tempDir, _progression, StageOf);
            Assert.AreEqual(SaveSlotStore.MaxSlots, summaries.Length);
            Assert.IsTrue(summaries[0].Exists);
            Assert.AreEqual(77, summaries[0].PlayerExp);
            Assert.IsTrue(summaries[1].Exists);
            Assert.AreEqual(150, summaries[1].PlayerExp);
            Assert.IsFalse(summaries[2].Exists);

            SaveSlotStore.DeleteSlot(_tempDir, 1);
            SaveSlotSummary[] afterDelete = SaveSlotStore.ListSlots(_tempDir, _progression, StageOf);
            Assert.IsFalse(afterDelete[1].Exists);
            Assert.IsTrue(afterDelete[0].Exists);
        }

        [Test]
        public void SlotPath_RejectsInvalidArguments()
        {
            Assert.Throws<ContractException>(() => SaveSlotStore.SlotPath("", 0));
            Assert.Throws<ContractException>(() => SaveSlotStore.SlotPath(_tempDir, -1));
            Assert.Throws<ContractException>(() => SaveSlotStore.SlotPath(_tempDir, SaveSlotStore.MaxSlots));
            Assert.Throws<ContractException>(() =>
                SaveSlotStore.LoadWithRecovery(SaveSlotStore.SlotPath(_tempDir, 0), _progression, null, out _, out _));
        }

        [Test]
        public void SteamCloudLayout_UsesProtonSafeForwardSlashPaths()
        {
            Assert.AreEqual("saves/slot_0.json", SaveSlotStore.SteamCloudRelativeSlotPath(0));
            Assert.AreEqual("saves/slot_2.json", SaveSlotStore.SteamCloudRelativeSlotPath(2));
            Assert.Throws<ContractException>(() => SaveSlotStore.SteamCloudRelativeSlotPath(-1));
            Assert.Throws<ContractException>(() => SaveSlotStore.SteamCloudRelativeSlotPath(SaveSlotStore.MaxSlots));
            Assert.Contains(SaveSlotStore.SteamCloudSavePattern, SaveSlotStore.SteamCloudSyncPatterns);
            Assert.Contains(SaveSlotStore.SteamCloudSettingsPattern, SaveSlotStore.SteamCloudSyncPatterns);
            foreach (string pattern in SaveSlotStore.SteamCloudSyncPatterns)
            {
                Assert.IsFalse(pattern.Contains("\\"), "Steam Auto-Cloud patterns must use forward slashes.");
                Assert.IsFalse(pattern.Contains(".bak"), "Transient backups must not be synced to Steam Cloud.");
                Assert.IsFalse(pattern.Contains(".tmp"), "Temp files must not be synced to Steam Cloud.");
            }
        }

        [Test]
        public void LoadWithRecovery_SanitizesRetiredStarterLineAutomatically()
        {
            string path = SaveSlotStore.SlotPath(_tempDir, 0);
            var save = new LobbySave();
            SaveSlotStore.WriteAtomicWithBackup(save, path);
            string json = File.ReadAllText(path).Replace("\"starter_line\": \"\"", "\"starter_line\": \"line_fire_runefox\"");
            File.WriteAllText(path, json);

            LobbySave loaded = SaveSlotStore.LoadWithRecovery(path, _progression, StageOf, out SaveLoadOutcome outcome, out _);
            Assert.AreEqual(SaveLoadOutcome.LoadedPrimary, outcome);
            Assert.AreEqual("line_fire_runepanda", loaded.StarterLine);
        }
    }
}
