using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Cosmimera.Core.Contracts;
using Cosmimera.Creatures;
using Cosmimera.GameData;

namespace Cosmimera.Save
{
    /// <summary>Outcome of loading a save file with automatic backup recovery (P4-14).</summary>
    /// <remarks>Pre: none. Post: stable enum values. Side effects: none.</remarks>
    public enum SaveLoadOutcome
    {
        Fresh = 0,
        LoadedPrimary = 1,
        RecoveredFromBackup = 2,
        CorruptedUnrecoverable = 3,
    }

    /// <summary>Lightweight metadata preview for a save slot selection UI (P4-14).</summary>
    /// <remarks>Pre: built by <see cref="SaveSlotStore.ListSlots"/>. Post: immutable. Side effects: none.</remarks>
    public readonly struct SaveSlotSummary
    {
        /// <summary>Creates a save slot summary.</summary>
        /// <remarks>Pre: slotIndex in [0, MaxSlots). Post: immutable. Side effects: none.</remarks>
        public SaveSlotSummary(
            int slotIndex,
            bool exists,
            bool isCorrupted,
            string characterId,
            int playerExp,
            int creatureCount,
            int completedTrialsCount,
            bool ngPlusUnlocked,
            int formatVersion,
            long lastWriteUtcTicks)
        {
            SlotIndex = slotIndex;
            Exists = exists;
            IsCorrupted = isCorrupted;
            CharacterId = characterId ?? string.Empty;
            PlayerExp = playerExp;
            CreatureCount = creatureCount;
            CompletedTrialsCount = completedTrialsCount;
            NgPlusUnlocked = ngPlusUnlocked;
            FormatVersion = formatVersion;
            LastWriteUtcTicks = lastWriteUtcTicks;
        }

        /// <summary>Zero-based save slot index.</summary>
        public int SlotIndex { get; }

        /// <summary>True if a save file or recoverable backup exists for this slot.</summary>
        public bool Exists { get; }

        /// <summary>True if files exist for this slot but all copies failed validation.</summary>
        public bool IsCorrupted { get; }

        /// <summary>Selected player character id (empty if fresh or corrupted).</summary>
        public string CharacterId { get; }

        /// <summary>Cumulative player experience.</summary>
        public int PlayerExp { get; }

        /// <summary>Total owned creatures in the save.</summary>
        public int CreatureCount { get; }

        /// <summary>Count of completed terrain trials.</summary>
        public int CompletedTrialsCount { get; }

        /// <summary>Whether New Game+ has been unlocked.</summary>
        public bool NgPlusUnlocked { get; }

        /// <summary>Loaded format version (0 if fresh/corrupted).</summary>
        public int FormatVersion { get; }

        /// <summary>UTC ticks of last write time (0 if fresh).</summary>
        public long LastWriteUtcTicks { get; }
    }

    /// <summary>
    /// Crash-resilient multi-slot save persistence: flush-to-disk atomic writes, rotating <c>.bak1..3</c> backups,
    /// automatic corruption recovery, legacy <c>lobby.json</c> migration, and Steam Auto-Cloud path layout (P4-14).
    /// </summary>
    /// <remarks>
    /// Pre: caller provides a writable root directory (e.g. <c>Application.persistentDataPath</c>).
    /// Post: primary saves are never left half-written; corrupted primary files fall back to newest valid backup.
    /// Side effects: reads/writes files under the caller-provided root directory.
    /// </remarks>
    public static class SaveSlotStore
    {
        /// <summary>Number of user-selectable save slots.</summary>
        public const int MaxSlots = 3;

        /// <summary>Number of rotating backup generations kept per save file (<c>.bak1</c>..newest to <c>.bak3</c>..oldest).</summary>
        public const int BackupGenerations = 3;

        /// <summary>Subdirectory under persistentDataPath matched by Steam Auto-Cloud (<c>saves/slot_*.json</c>).</summary>
        public const string SavesSubdir = "saves";

        /// <summary>Canonical Steam Auto-Cloud wildcard for primary save slots (excludes <c>.tmp</c>, <c>.bak*</c>, <c>.corrupt</c>).</summary>
        public const string SteamCloudSavePattern = "saves/slot_*.json";

        /// <summary>Canonical Steam Auto-Cloud filename for persistent user settings.</summary>
        public const string SteamCloudSettingsPattern = "settings.json";

        /// <summary>Relative path patterns to register in Steamworks Auto-Cloud configuration (P4-14).</summary>
        /// <remarks>Pre: none. Post: non-empty forward-slash patterns excluding transient backup/temp files. Side effects: none.</remarks>
        public static readonly string[] SteamCloudSyncPatterns =
        {
            SteamCloudSavePattern,
            SteamCloudSettingsPattern,
        };

        /// <summary>Returns the canonical Steam Auto-Cloud relative path for <paramref name="slotIndex"/> (always forward slashes).</summary>
        /// <remarks>Pre: slotIndex in [0, MaxSlots). Post: forward-slash relative path matching <see cref="SteamCloudSavePattern"/>. Side effects: none.</remarks>
        public static string SteamCloudRelativeSlotPath(int slotIndex)
        {
            Contract.Requires(slotIndex >= 0 && slotIndex < MaxSlots, "slotIndex out of range");
            return $"{SavesSubdir}/slot_{slotIndex}.json";
        }

        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);

        private static readonly HashSet<string> DefaultRetiredIds =
            new HashSet<string>(LobbySaveRetiredIdSanitizer.DefaultStarterLineReplacements.Keys, StringComparer.Ordinal);

        /// <summary>Returns the canonical save file path for <paramref name="slotIndex"/> under <paramref name="rootDir"/>.</summary>
        /// <remarks>Pre: rootDir non-empty; slotIndex in [0, MaxSlots). Post: non-empty path. Side effects: none.</remarks>
        public static string SlotPath(string rootDir, int slotIndex)
        {
            Contract.Requires(!string.IsNullOrEmpty(rootDir), "rootDir must not be empty");
            Contract.Requires(slotIndex >= 0 && slotIndex < MaxSlots, "slotIndex out of range");
            return Path.Combine(rootDir, SavesSubdir, $"slot_{slotIndex}.json");
        }

        /// <summary>Returns the rotating backup path for <paramref name="generation"/> (1 = newest, <see cref="BackupGenerations"/> = oldest).</summary>
        /// <remarks>Pre: savePath non-empty; generation in [1, BackupGenerations]. Post: non-empty path. Side effects: none.</remarks>
        public static string BackupPath(string savePath, int generation)
        {
            Contract.Requires(!string.IsNullOrEmpty(savePath), "savePath must not be empty");
            Contract.Requires(generation >= 1 && generation <= BackupGenerations, "generation out of range");
            return $"{savePath}.bak{generation}";
        }

        /// <summary>
        /// Atomically writes <paramref name="save"/> to <paramref name="path"/> with OS disk flush and rotates
        /// up to <see cref="BackupGenerations"/> previous copies.
        /// </summary>
        /// <remarks>
        /// Pre: save non-null; path non-empty; directory writable.
        /// Post: <paramref name="path"/> contains <paramref name="save"/>; prior primary (if any) rotated to <c>.bak1</c>.
        /// Side effects: creates directory, writes temp file with disk flush, rotates backups, replaces primary file.
        /// </remarks>
        public static void WriteAtomicWithBackup(LobbySave save, string path)
        {
            Contract.Requires(save != null, "save must not be null");
            Contract.Requires(!string.IsNullOrEmpty(path), "path must not be empty");

            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string json = save.ToJson();
            string tmp = path + ".tmp";

            // Flush to physical storage before rename/replace so power loss cannot leave a zero-length primary save.
            byte[] bytes = Utf8NoBom.GetBytes(json);
            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            {
                fs.Write(bytes, 0, bytes.Length);
                fs.Flush(flushToDisk: true);
            }

            if (File.Exists(path))
            {
                RotateBackups(path);
                File.Copy(path, BackupPath(path, 1), overwrite: true);
                File.Replace(tmp, path, null);
            }
            else
            {
                File.Move(tmp, path);
            }
        }

        /// <summary>
        /// Loads a <see cref="LobbySave"/> from <paramref name="path"/>, automatically falling back to rotating backups
        /// (<c>.bak1</c>..<c>.bak3</c>) if the primary file is truncated or corrupted.
        /// </summary>
        /// <remarks>
        /// Pre: path non-empty; progression non-null; stageOf non-null.
        /// Post: always returns a non-null <see cref="LobbySave"/> and sets <paramref name="outcome"/>; never throws on corrupt JSON.
        /// Side effects: reads disk; if primary is corrupt, copies it to <c>.corrupt</c> (best-effort) for diagnostics.
        /// </remarks>
        public static LobbySave LoadWithRecovery(
            string path,
            Progression progression,
            Func<string, CreatureStage?> stageOf,
            out SaveLoadOutcome outcome,
            out string recoveredFromPath,
            ISet<string> retiredIds = null)
        {
            Contract.Requires(!string.IsNullOrEmpty(path), "path must not be empty");
            Contract.Requires(progression != null, "progression must not be null");
            Contract.Requires(stageOf != null, "stageOf must not be null");

            recoveredFromPath = null;
            bool anyFileExists = File.Exists(path);
            if (anyFileExists)
            {
                if (TryLoadSingleFile(path, progression, stageOf, retiredIds, out LobbySave primary))
                {
                    outcome = SaveLoadOutcome.LoadedPrimary;
                    return primary;
                }

                TryQuarantineCorrupt(path);
            }

            for (int gen = 1; gen <= BackupGenerations; gen++)
            {
                string bak = BackupPath(path, gen);
                if (!File.Exists(bak)) continue;
                anyFileExists = true;
                if (TryLoadSingleFile(bak, progression, stageOf, retiredIds, out LobbySave recovered))
                {
                    outcome = SaveLoadOutcome.RecoveredFromBackup;
                    recoveredFromPath = bak;
                    return recovered;
                }
            }

            outcome = anyFileExists ? SaveLoadOutcome.CorruptedUnrecoverable : SaveLoadOutcome.Fresh;
            return new LobbySave();
        }

        /// <summary>
        /// Migrates a legacy single-slot <c>lobby.json</c> under <paramref name="rootDir"/> into Slot 0 if Slot 0 does not yet exist.
        /// </summary>
        /// <remarks>
        /// Pre: rootDir non-empty.
        /// Post: returns true iff migration copied legacy save into Slot 0; original <c>lobby.json</c> is preserved untouched.
        /// Side effects: creates <c>saves/</c> directory and copies file when migrating.
        /// </remarks>
        public static bool MigrateLegacySingleSaveIfNeeded(string rootDir)
        {
            Contract.Requires(!string.IsNullOrEmpty(rootDir), "rootDir must not be empty");
            string legacy = Path.Combine(rootDir, "lobby.json");
            string slot0 = SlotPath(rootDir, 0);
            if (!File.Exists(legacy) || File.Exists(slot0))
            {
                return false;
            }

            string dir = Path.GetDirectoryName(slot0);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }
            File.Copy(legacy, slot0, overwrite: false);
            return true;
        }

        /// <summary>Returns metadata summaries for all <see cref="MaxSlots"/> save slots.</summary>
        /// <remarks>Pre: rootDir non-empty; progression non-null; stageOf non-null. Post: array of length MaxSlots. Side effects: reads disk.</remarks>
        public static SaveSlotSummary[] ListSlots(string rootDir, Progression progression, Func<string, CreatureStage?> stageOf)
        {
            Contract.Requires(!string.IsNullOrEmpty(rootDir), "rootDir must not be empty");
            Contract.Requires(progression != null, "progression must not be null");
            Contract.Requires(stageOf != null, "stageOf must not be null");

            var list = new SaveSlotSummary[MaxSlots];
            for (int i = 0; i < MaxSlots; i++)
            {
                string path = SlotPath(rootDir, i);
                LobbySave save = LoadWithRecovery(path, progression, stageOf, out SaveLoadOutcome outcome, out string src);
                if (outcome == SaveLoadOutcome.Fresh)
                {
                    list[i] = new SaveSlotSummary(i, false, false, string.Empty, 0, 0, 0, false, 0, 0);
                }
                else if (outcome == SaveLoadOutcome.CorruptedUnrecoverable)
                {
                    long ticks = File.Exists(path) ? File.GetLastWriteTimeUtc(path).Ticks : 0;
                    list[i] = new SaveSlotSummary(i, true, true, string.Empty, 0, 0, 0, false, 0, ticks);
                }
                else
                {
                    string metaFile = outcome == SaveLoadOutcome.RecoveredFromBackup && !string.IsNullOrEmpty(src) ? src : path;
                    long ticks = File.Exists(metaFile) ? File.GetLastWriteTimeUtc(metaFile).Ticks : 0;
                    list[i] = new SaveSlotSummary(
                        i,
                        exists: true,
                        isCorrupted: false,
                        characterId: save.CharacterId,
                        playerExp: save.PlayerExp,
                        creatureCount: save.Owned.Count,
                        completedTrialsCount: save.CompletedTrialsSnapshot().Count,
                        ngPlusUnlocked: save.NgPlusUnlocked,
                        formatVersion: save.LoadedFormatVersion,
                        lastWriteUtcTicks: ticks);
                }
            }

            return list;
        }

        /// <summary>Deletes the primary save and all rotating backups for <paramref name="slotIndex"/>.</summary>
        /// <remarks>Pre: rootDir non-empty; slotIndex in [0, MaxSlots). Post: slot files removed if present. Side effects: deletes files.</remarks>
        public static void DeleteSlot(string rootDir, int slotIndex)
        {
            Contract.Requires(!string.IsNullOrEmpty(rootDir), "rootDir must not be empty");
            Contract.Requires(slotIndex >= 0 && slotIndex < MaxSlots, "slotIndex out of range");

            string path = SlotPath(rootDir, slotIndex);
            DeleteIfExists(path);
            DeleteIfExists(path + ".tmp");
            DeleteIfExists(path + ".corrupt");
            for (int gen = 1; gen <= BackupGenerations; gen++)
            {
                DeleteIfExists(BackupPath(path, gen));
            }
        }

        private static void RotateBackups(string path)
        {
            for (int gen = BackupGenerations; gen >= 2; gen--)
            {
                string src = BackupPath(path, gen - 1);
                string dst = BackupPath(path, gen);
                if (File.Exists(src))
                {
                    File.Copy(src, dst, overwrite: true);
                }
            }
        }

        private static bool TryLoadSingleFile(
            string path,
            Progression progression,
            Func<string, CreatureStage?> stageOf,
            ISet<string> retiredIds,
            out LobbySave save)
        {
            save = null;
            try
            {
                string text = File.ReadAllText(path, Utf8NoBom);
                if (string.IsNullOrWhiteSpace(text)) return false;
                ISet<string> effectiveRetired = retiredIds ?? DefaultRetiredIds;
                save = LobbySaveRetiredIdSanitizer.LoadAndSanitize(text, progression, stageOf, effectiveRetired, out _);
                return save != null;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static void TryQuarantineCorrupt(string path)
        {
            try
            {
                string corrupt = path + ".corrupt";
                if (File.Exists(path))
                {
                    File.Copy(path, corrupt, overwrite: true);
                }
            }
            catch (Exception)
            {
                // Diagnostic copy is best-effort; never block backup recovery.
            }
        }

        private static void DeleteIfExists(string filePath)
        {
            if (File.Exists(filePath))
            {
                File.Delete(filePath);
            }
        }
    }
}
