using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;

namespace Cosmimera.Save
{
    /// <summary>Save format version milestones relevant to P4-11 field-utility migration (zero engine dependency).</summary>
    /// <remarks>Pre: none. Post: immutable constants aligned with LobbySave.FormatVersion (29). Side effects: none.</remarks>
    public static class FieldUtilitySaveFormatConstants
    {
        /// <summary>Earliest supported legacy LobbySave format version.</summary>
        /// <remarks>Pre: none. Post: constant 1. Side effects: none.</remarks>
        public const int MinimumSupportedVersion = 1;

        /// <summary>Format version where creature individual affixes were introduced.</summary>
        /// <remarks>Pre: none. Post: constant 24. Side effects: none.</remarks>
        public const int AffixIntroducedVersion = 24;

        /// <summary>Format version where completed_side_quests and tracked_quest_id were introduced.</summary>
        /// <remarks>Pre: none. Post: constant 25. Side effects: none.</remarks>
        public const int SideQuestIntroducedVersion = 25;

        /// <summary>SM-05 baseline format version (83c06935 era).</summary>
        /// <remarks>Pre: none. Post: constant 27. Side effects: none.</remarks>
        public const int Sm05BaselineVersion = 27;

        /// <summary>Current authoritative LobbySave format version (GD-05 persistent food pantry &amp; bento box).</summary>
        /// <remarks>Pre: none. Post: constant 30. Side effects: none.</remarks>
        public const int CurrentFormatVersion = 30;
    }

    /// <summary>Classification of a field-utility save migration execution.</summary>
    /// <remarks>Pre: none. Post: stable enum values. Side effects: none.</remarks>
    public enum FieldUtilityMigrationOutcome
    {
        /// <summary>Snapshot was already at CurrentFormatVersion and required no changes.</summary>
        AlreadyCurrent = 0,

        /// <summary>Snapshot migrated cleanly to CurrentFormatVersion without warnings.</summary>
        MigratedCleanly = 1,

        /// <summary>Snapshot migrated to CurrentFormatVersion with non-fatal warnings (e.g. retired or invalid IDs sanitized).</summary>
        MigratedWithWarnings = 2,

        /// <summary>Snapshot rejected because its version exceeds CurrentFormatVersion (fail-closed).</summary>
        RejectedFutureVersion = 3,

        /// <summary>Snapshot rejected because its version is below MinimumSupportedVersion or payload is invalid.</summary>
        RejectedCorruptData = 4,
    }

    /// <summary>
    /// Pure .NET snapshot of LobbySave fields participating in P4-11 field-utility quest migration.
    /// Operates completely without external JSON serializer dependencies so it can be audited and tested in pure .NET.
    /// </summary>
    /// <remarks>
    /// Pre: formatVersion may be any int (validated by migrator); collections default to empty when null.
    /// Post: immutable defensive copies of all lists are stored.
    /// Side effects: none.
    /// </remarks>
    public sealed class FieldUtilitySaveSnapshot
    {
        private readonly string[] _completedSideQuestIds;
        private readonly string[] _unlockedUtilityIds;
        private readonly string[] _codexSkillIds;
        private readonly string[] _ownedMoveIds;
        private readonly string[] _ownedTraitIds;
        private readonly string[] _ownedSpeciesIds;

        /// <summary>Creates an immutable field-utility save snapshot.</summary>
        /// <remarks>
        /// Pre: none (invalid values are preserved for fail-closed validation by <see cref="FieldUtilitySaveMigrator"/>).
        /// Post: all collection properties are non-null read-only arrays.
        /// Side effects: none.
        /// </remarks>
        public FieldUtilitySaveSnapshot(
            int formatVersion,
            int mainStoryChapter,
            string trackedQuestId,
            IEnumerable<string> completedSideQuestIds = null,
            IEnumerable<string> unlockedUtilityIds = null,
            IEnumerable<string> codexSkillIds = null,
            IEnumerable<string> ownedMoveIds = null,
            IEnumerable<string> ownedTraitIds = null,
            IEnumerable<string> ownedSpeciesIds = null)
        {
            FormatVersion = formatVersion;
            MainStoryChapter = mainStoryChapter;
            TrackedQuestId = trackedQuestId ?? string.Empty;
            _completedSideQuestIds = CopyOrEmpty(completedSideQuestIds);
            _unlockedUtilityIds = CopyOrEmpty(unlockedUtilityIds);
            _codexSkillIds = CopyOrEmpty(codexSkillIds);
            _ownedMoveIds = CopyOrEmpty(ownedMoveIds);
            _ownedTraitIds = CopyOrEmpty(ownedTraitIds);
            _ownedSpeciesIds = CopyOrEmpty(ownedSpeciesIds);
        }

        /// <summary>Save format version stored in the snapshot.</summary>
        /// <remarks>Pre: none. Post: raw integer version. Side effects: none.</remarks>
        public int FormatVersion { get; }

        /// <summary>Main story chapter progress recorded in the save.</summary>
        /// <remarks>Pre: none. Post: raw integer chapter. Side effects: none.</remarks>
        public int MainStoryChapter { get; }

        /// <summary>Currently pinned navigation quest id, or empty string.</summary>
        /// <remarks>Pre: none. Post: non-null string. Side effects: none.</remarks>
        public string TrackedQuestId { get; }

        /// <summary>Completed field-utility side quest ids.</summary>
        /// <remarks>Pre: none. Post: non-null read-only list. Side effects: none.</remarks>
        public IReadOnlyList<string> CompletedSideQuestIds => _completedSideQuestIds;

        /// <summary>Explicitly unlocked field-utility ids.</summary>
        /// <remarks>Pre: none. Post: non-null read-only list. Side effects: none.</remarks>
        public IReadOnlyList<string> UnlockedUtilityIds => _unlockedUtilityIds;

        /// <summary>Recorded Codex skill ids (e.g. fu_swim, fu_dive).</summary>
        /// <remarks>Pre: none. Post: non-null read-only list. Side effects: none.</remarks>
        public IReadOnlyList<string> CodexSkillIds => _codexSkillIds;

        /// <summary>Move ids referenced by owned creatures.</summary>
        /// <remarks>Pre: none. Post: non-null read-only list. Side effects: none.</remarks>
        public IReadOnlyList<string> OwnedMoveIds => _ownedMoveIds;

        /// <summary>Trait ids referenced by owned creatures.</summary>
        /// <remarks>Pre: none. Post: non-null read-only list. Side effects: none.</remarks>
        public IReadOnlyList<string> OwnedTraitIds => _ownedTraitIds;

        /// <summary>Species/line ids referenced by owned creatures.</summary>
        /// <remarks>Pre: none. Post: non-null read-only list. Side effects: none.</remarks>
        public IReadOnlyList<string> OwnedSpeciesIds => _ownedSpeciesIds;

        private static string[] CopyOrEmpty(IEnumerable<string> items)
        {
            if (items == null)
            {
                return Array.Empty<string>();
            }

            var list = new List<string>();
            foreach (string item in items)
            {
                list.Add(item ?? string.Empty);
            }

            return list.Count == 0 ? Array.Empty<string>() : list.ToArray();
        }
    }

    /// <summary>Deterministic report emitted by <see cref="FieldUtilitySaveMigrator.Migrate"/>.</summary>
    /// <remarks>Pre: constructed by migrator. Post: immutable. Side effects: none.</remarks>
    public sealed class FieldUtilityMigrationResult
    {
        /// <summary>Creates a migration result record.</summary>
        /// <remarks>
        /// Pre: outcome is defined.
        /// Post: all list properties are non-null.
        /// Side effects: none.
        /// </remarks>
        public FieldUtilityMigrationResult(
            FieldUtilityMigrationOutcome outcome,
            int sourceVersion,
            int targetVersion,
            FieldUtilitySaveSnapshot migratedSnapshot,
            IReadOnlyList<string> backfilledUtilityIds,
            IReadOnlyList<string> remappedRetiredIds,
            IReadOnlyList<string> prunedInvalidIds,
            bool clearedTrackedQuest,
            IReadOnlyList<string> warnings,
            ulong migrationDigest)
        {
            Contract.Requires(Enum.IsDefined(typeof(FieldUtilityMigrationOutcome), outcome), "outcome must be defined");

            Outcome = outcome;
            SourceVersion = sourceVersion;
            TargetVersion = targetVersion;
            MigratedSnapshot = migratedSnapshot;
            BackfilledUtilityIds = backfilledUtilityIds ?? Array.Empty<string>();
            RemappedRetiredIds = remappedRetiredIds ?? Array.Empty<string>();
            PrunedInvalidIds = prunedInvalidIds ?? Array.Empty<string>();
            ClearedTrackedQuest = clearedTrackedQuest;
            Warnings = warnings ?? Array.Empty<string>();
            MigrationDigest = migrationDigest;
        }

        /// <summary>Migration execution outcome.</summary>
        /// <remarks>Pre: none. Post: defined enum value. Side effects: none.</remarks>
        public FieldUtilityMigrationOutcome Outcome { get; }

        /// <summary>Original save format version before migration.</summary>
        /// <remarks>Pre: none. Post: raw source version. Side effects: none.</remarks>
        public int SourceVersion { get; }

        /// <summary>Target save format version (CurrentFormatVersion on success).</summary>
        /// <remarks>Pre: none. Post: target version. Side effects: none.</remarks>
        public int TargetVersion { get; }

        /// <summary>Migrated immutable snapshot, or null when rejected.</summary>
        /// <remarks>Pre: none. Post: non-null iff IsSuccess. Side effects: none.</remarks>
        public FieldUtilitySaveSnapshot MigratedSnapshot { get; }

        /// <summary>Field utility ids backfilled from completed quests or legacy Codex records.</summary>
        /// <remarks>Pre: none. Post: non-null sorted list. Side effects: none.</remarks>
        public IReadOnlyList<string> BackfilledUtilityIds { get; }

        /// <summary>Retired identifiers remapped to canonical 1f9a3a11 replacements ("old->new").</summary>
        /// <remarks>Pre: none. Post: non-null sorted list. Side effects: none.</remarks>
        public IReadOnlyList<string> RemappedRetiredIds { get; }

        /// <summary>Malformed, empty, or retired unmappable ids removed during sanitization.</summary>
        /// <remarks>Pre: none. Post: non-null sorted list. Side effects: none.</remarks>
        public IReadOnlyList<string> PrunedInvalidIds { get; }

        /// <summary>True when TrackedQuestId was cleared because it was already completed or invalid.</summary>
        /// <remarks>Pre: none. Post: boolean indicator. Side effects: none.</remarks>
        public bool ClearedTrackedQuest { get; }

        /// <summary>Human-readable non-fatal migration warnings.</summary>
        /// <remarks>Pre: none. Post: non-null list. Side effects: none.</remarks>
        public IReadOnlyList<string> Warnings { get; }

        /// <summary>Deterministic 64-bit FNV-1a digest of the migrated snapshot (0 when rejected).</summary>
        /// <remarks>Pre: none. Post: stable hash across runs and platforms. Side effects: none.</remarks>
        public ulong MigrationDigest { get; }

        /// <summary>True when migration succeeded (AlreadyCurrent, MigratedCleanly, or MigratedWithWarnings).</summary>
        /// <remarks>Pre: none. Post: true iff MigratedSnapshot != null. Side effects: none.</remarks>
        public bool IsSuccess =>
            Outcome == FieldUtilityMigrationOutcome.AlreadyCurrent
            || Outcome == FieldUtilityMigrationOutcome.MigratedCleanly
            || Outcome == FieldUtilityMigrationOutcome.MigratedWithWarnings;
    }

    /// <summary>
    /// Backward-compatible pure C# migrator for P4-11 field-utility quest progress and retired-ID normalization
    /// across LobbySave format versions v1..v29 (compatible with 83c06935, 9df5573b, and 1f9a3a11).
    /// </summary>
    /// <remarks>
    /// Pre: optional questToUtilityMap maps quest_id -&gt; utility_id.
    /// Post: migration is deterministic, fail-closed on future/corrupt versions, and strictly idempotent.
    /// Side effects: none.
    /// </remarks>
    public sealed class FieldUtilitySaveMigrator
    {
        private const ulong FnvOffsetBasis64 = 14695981039346656037UL;
        private const ulong FnvPrime64 = 1099511628211UL;

        private static readonly Dictionary<string, string> CanonicalRetiredRemaps =
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                // creatures.md P5-08 A2 retired move IDs
                { "water_aqua_cutter", "water_crest_slicer" },
                { "wind_air_slash", "wind_zephyr_cutter" },
                // creatures.md 2026-12-03 starter/fire-slot redesign
                { "line_fire_runefox", "line_fire_runepanda" },
                // Legacy quest alias normalization
                { "sq_fu_craft_enchant_fire_fox", "sq_fu_craft_enchant_fire" },
            };

        private readonly Dictionary<string, string> _questToUtility;

        /// <summary>Creates a migrator with optional quest-to-utility mapping.</summary>
        /// <remarks>
        /// Pre: none (null map defaults to prefix-based sq_fu_&lt;utility&gt; and trial_&lt;utility&gt; resolution).
        /// Post: migrator is immutable and thread-safe.
        /// Side effects: none.
        /// </remarks>
        public FieldUtilitySaveMigrator(IReadOnlyDictionary<string, string> questToUtilityMap = null)
        {
            _questToUtility = new Dictionary<string, string>(StringComparer.Ordinal);
            if (questToUtilityMap != null)
            {
                foreach (KeyValuePair<string, string> kv in questToUtilityMap)
                {
                    if (IsValidSnakeId(kv.Key) && IsValidSnakeId(kv.Value))
                    {
                        _questToUtility[kv.Key] = kv.Value;
                    }
                }
            }
        }

        /// <summary>Validates that an identifier uses safe lowercase snake_case ASCII characters [a-z0-9_].</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns true iff id is 1..96 chars of [a-z0-9_].
        /// Side effects: none.
        /// </remarks>
        public static bool IsValidSnakeId(string id)
        {
            if (string.IsNullOrEmpty(id) || id.Length > 96)
            {
                return false;
            }

            for (int i = 0; i < id.Length; i++)
            {
                char c = id[i];
                bool ok = (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_';
                if (!ok)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Migrates a field-utility save snapshot forward to <see cref="FieldUtilitySaveFormatConstants.CurrentFormatVersion"/>.</summary>
        /// <remarks>
        /// Pre: snapshot is non-null.
        /// Post: returns fail-closed rejection on version &lt; 1 or version &gt; CurrentFormatVersion;
        ///       otherwise returns a normalized v29 snapshot whose re-migration is idempotent.
        /// Side effects: none.
        /// </remarks>
        public FieldUtilityMigrationResult Migrate(FieldUtilitySaveSnapshot snapshot)
        {
            Contract.Requires(snapshot != null, "snapshot is required");

            if (snapshot.FormatVersion < FieldUtilitySaveFormatConstants.MinimumSupportedVersion ||
                snapshot.MainStoryChapter < 0)
            {
                return new FieldUtilityMigrationResult(
                    FieldUtilityMigrationOutcome.RejectedCorruptData,
                    snapshot.FormatVersion,
                    FieldUtilitySaveFormatConstants.CurrentFormatVersion,
                    null,
                    Array.Empty<string>(),
                    Array.Empty<string>(),
                    Array.Empty<string>(),
                    false,
                    new[] { "Corrupt save header: invalid format version or negative main story chapter." },
                    0UL);
            }

            if (snapshot.FormatVersion > FieldUtilitySaveFormatConstants.CurrentFormatVersion)
            {
                return new FieldUtilityMigrationResult(
                    FieldUtilityMigrationOutcome.RejectedFutureVersion,
                    snapshot.FormatVersion,
                    FieldUtilitySaveFormatConstants.CurrentFormatVersion,
                    null,
                    Array.Empty<string>(),
                    Array.Empty<string>(),
                    Array.Empty<string>(),
                    false,
                    new[] { "Save format version " + snapshot.FormatVersion + " is newer than supported version " + FieldUtilitySaveFormatConstants.CurrentFormatVersion + "." },
                    0UL);
            }

            var warnings = new List<string>();
            var backfilled = new HashSet<string>(StringComparer.Ordinal);
            var remapped = new HashSet<string>(StringComparer.Ordinal);
            var pruned = new HashSet<string>(StringComparer.Ordinal);
            bool mutated = snapshot.FormatVersion < FieldUtilitySaveFormatConstants.CurrentFormatVersion;

            var completedQuests = new HashSet<string>(StringComparer.Ordinal);
            var unlockedUtilities = new HashSet<string>(StringComparer.Ordinal);
            var codexSkills = new HashSet<string>(StringComparer.Ordinal);
            var ownedMoves = new List<string>(snapshot.OwnedMoveIds.Count);
            var ownedTraits = new List<string>(snapshot.OwnedTraitIds.Count);
            var ownedSpecies = new List<string>(snapshot.OwnedSpeciesIds.Count);

            // 1. Sanitize & remap completed side quests (introduced in v25; pre-v25 saves start empty).
            if (snapshot.FormatVersion >= FieldUtilitySaveFormatConstants.SideQuestIntroducedVersion)
            {
                SanitizeSet(snapshot.CompletedSideQuestIds, completedQuests, remapped, pruned, ref mutated);
            }
            else if (snapshot.CompletedSideQuestIds.Count > 0)
            {
                warnings.Add("Pre-v25 save contained unexpected completed_side_quests entries; preserved after sanitization.");
                SanitizeSet(snapshot.CompletedSideQuestIds, completedQuests, remapped, pruned, ref mutated);
            }

            // 2. Sanitize existing unlocked utility ids and Codex skill ids.
            SanitizeSet(snapshot.UnlockedUtilityIds, unlockedUtilities, remapped, pruned, ref mutated);
            SanitizeSet(snapshot.CodexSkillIds, codexSkills, remapped, pruned, ref mutated);

            // 3. Remap retired move, trait, and species ids.
            SanitizeList(snapshot.OwnedMoveIds, ownedMoves, remapped, pruned, ref mutated);
            SanitizeList(snapshot.OwnedTraitIds, ownedTraits, remapped, pruned, ref mutated);
            SanitizeList(snapshot.OwnedSpeciesIds, ownedSpecies, remapped, pruned, ref mutated);

            // 4. Backfill unlocked utilities from completed side quests.
            foreach (string qid in completedQuests)
            {
                if (TryResolveUtilityFromQuest(qid, out string utilityId))
                {
                    if (unlockedUtilities.Add(utilityId))
                    {
                        backfilled.Add(utilityId);
                        mutated = true;
                    }

                    string codexEntry = "fu_" + utilityId;
                    if (codexSkills.Add(codexEntry))
                    {
                        mutated = true;
                    }
                }
            }

            // 5. Pre-v25 legacy backfill: recover unlocked field utilities from existing Codex "fu_<utility>" records.
            if (snapshot.FormatVersion < FieldUtilitySaveFormatConstants.SideQuestIntroducedVersion)
            {
                foreach (string skillId in codexSkills)
                {
                    if (skillId.StartsWith("fu_", StringComparison.Ordinal) && skillId.Length > 3)
                    {
                        string utilityId = skillId.Substring(3);
                        if (IsValidSnakeId(utilityId) && unlockedUtilities.Add(utilityId))
                        {
                            backfilled.Add(utilityId);
                            mutated = true;
                        }
                    }
                }
            }

            // 6. Validate and normalize TrackedQuestId (clear if invalid, retired-unmapped, or already completed).
            string tracked = snapshot.TrackedQuestId.Trim();
            bool clearedTracked = false;
            if (!string.IsNullOrEmpty(tracked))
            {
                if (CanonicalRetiredRemaps.TryGetValue(tracked, out string remappedTracked))
                {
                    remapped.Add(tracked + "->" + remappedTracked);
                    tracked = remappedTracked;
                    mutated = true;
                }

                if (!IsValidSnakeId(tracked))
                {
                    pruned.Add(tracked);
                    tracked = string.Empty;
                    clearedTracked = true;
                    mutated = true;
                    warnings.Add("Cleared invalid tracked_quest_id during migration.");
                }
                else if (completedQuests.Contains(tracked))
                {
                    tracked = string.Empty;
                    clearedTracked = true;
                    mutated = true;
                }
            }

            if (remapped.Count > 0)
            {
                warnings.Add("Remapped " + remapped.Count + " retired identifier(s) to canonical 1f9a3a11 IDs.");
            }

            if (pruned.Count > 0)
            {
                warnings.Add("Pruned " + pruned.Count + " invalid identifier(s) during sanitization.");
            }

            string[] sortedQuests = ToSortedArray(completedQuests);
            string[] sortedUtilities = ToSortedArray(unlockedUtilities);
            string[] sortedCodex = ToSortedArray(codexSkills);

            // Detect ordering or deduplication mutations even on v29 saves.
            if (!mutated &&
                (!SequenceEquals(snapshot.CompletedSideQuestIds, sortedQuests)
                 || !SequenceEquals(snapshot.UnlockedUtilityIds, sortedUtilities)
                 || !SequenceEquals(snapshot.CodexSkillIds, sortedCodex)
                 || !string.Equals(snapshot.TrackedQuestId, tracked, StringComparison.Ordinal)))
            {
                mutated = true;
            }

            var migrated = new FieldUtilitySaveSnapshot(
                FieldUtilitySaveFormatConstants.CurrentFormatVersion,
                snapshot.MainStoryChapter,
                tracked,
                sortedQuests,
                sortedUtilities,
                sortedCodex,
                ownedMoves,
                ownedTraits,
                ownedSpecies);

            ulong digest = ComputeSnapshotDigest(migrated);

            FieldUtilityMigrationOutcome outcome;
            if (!mutated && warnings.Count == 0)
            {
                outcome = FieldUtilityMigrationOutcome.AlreadyCurrent;
            }
            else if (warnings.Count > 0)
            {
                outcome = FieldUtilityMigrationOutcome.MigratedWithWarnings;
            }
            else
            {
                outcome = FieldUtilityMigrationOutcome.MigratedCleanly;
            }

            return new FieldUtilityMigrationResult(
                outcome,
                snapshot.FormatVersion,
                FieldUtilitySaveFormatConstants.CurrentFormatVersion,
                migrated,
                ToSortedArray(backfilled),
                ToSortedArray(remapped),
                ToSortedArray(pruned),
                clearedTracked,
                warnings,
                digest);
        }

        /// <summary>Computes a deterministic 64-bit FNV-1a digest over all canonical fields of a snapshot.</summary>
        /// <remarks>
        /// Pre: snapshot is non-null.
        /// Post: identical snapshots always yield the same 64-bit digest.
        /// Side effects: none.
        /// </remarks>
        public static ulong ComputeSnapshotDigest(FieldUtilitySaveSnapshot snapshot)
        {
            Contract.Requires(snapshot != null, "snapshot is required");

            ulong hash = FnvOffsetBasis64;
            hash = HashInt(hash, snapshot.FormatVersion);
            hash = HashInt(hash, snapshot.MainStoryChapter);
            hash = HashString(hash, snapshot.TrackedQuestId);
            hash = HashStringList(hash, snapshot.CompletedSideQuestIds);
            hash = HashStringList(hash, snapshot.UnlockedUtilityIds);
            hash = HashStringList(hash, snapshot.CodexSkillIds);
            hash = HashStringList(hash, snapshot.OwnedMoveIds);
            hash = HashStringList(hash, snapshot.OwnedTraitIds);
            hash = HashStringList(hash, snapshot.OwnedSpeciesIds);
            return hash;
        }

        private bool TryResolveUtilityFromQuest(string questId, out string utilityId)
        {
            if (_questToUtility.TryGetValue(questId, out utilityId))
            {
                return true;
            }

            if (questId.StartsWith("sq_fu_", StringComparison.Ordinal) && questId.Length > "sq_fu_".Length)
            {
                string candidate = questId.Substring("sq_fu_".Length);
                if (IsValidSnakeId(candidate))
                {
                    utilityId = candidate;
                    return true;
                }
            }

            if (questId.StartsWith("trial_", StringComparison.Ordinal) && questId.Length > "trial_".Length)
            {
                string candidate = questId.Substring("trial_".Length);
                if (IsValidSnakeId(candidate))
                {
                    utilityId = candidate;
                    return true;
                }
            }

            utilityId = null;
            return false;
        }

        private static void SanitizeSet(
            IReadOnlyList<string> source,
            HashSet<string> target,
            HashSet<string> remapped,
            HashSet<string> pruned,
            ref bool mutated)
        {
            for (int i = 0; i < source.Count; i++)
            {
                string raw = (source[i] ?? string.Empty).Trim();
                if (string.IsNullOrEmpty(raw))
                {
                    pruned.Add("<empty>");
                    mutated = true;
                    continue;
                }

                if (CanonicalRetiredRemaps.TryGetValue(raw, out string replacement))
                {
                    remapped.Add(raw + "->" + replacement);
                    raw = replacement;
                    mutated = true;
                }

                if (!IsValidSnakeId(raw))
                {
                    pruned.Add(raw);
                    mutated = true;
                    continue;
                }

                if (!target.Add(raw))
                {
                    mutated = true;
                }
            }
        }

        private static void SanitizeList(
            IReadOnlyList<string> source,
            List<string> target,
            HashSet<string> remapped,
            HashSet<string> pruned,
            ref bool mutated)
        {
            for (int i = 0; i < source.Count; i++)
            {
                string raw = (source[i] ?? string.Empty).Trim();
                if (string.IsNullOrEmpty(raw))
                {
                    pruned.Add("<empty>");
                    mutated = true;
                    continue;
                }

                if (CanonicalRetiredRemaps.TryGetValue(raw, out string replacement))
                {
                    remapped.Add(raw + "->" + replacement);
                    raw = replacement;
                    mutated = true;
                }

                if (!IsValidSnakeId(raw))
                {
                    pruned.Add(raw);
                    mutated = true;
                    continue;
                }

                target.Add(raw);
            }
        }

        private static string[] ToSortedArray(HashSet<string> set)
        {
            if (set.Count == 0)
            {
                return Array.Empty<string>();
            }

            var arr = new string[set.Count];
            set.CopyTo(arr);
            Array.Sort(arr, StringComparer.Ordinal);
            return arr;
        }

        private static bool SequenceEquals(IReadOnlyList<string> a, string[] b)
        {
            if (a.Count != b.Length)
            {
                return false;
            }

            for (int i = 0; i < b.Length; i++)
            {
                if (!string.Equals(a[i], b[i], StringComparison.Ordinal))
                {
                    return false;
                }
            }

            return true;
        }

        private static ulong HashInt(ulong hash, int value)
        {
            unchecked
            {
                uint u = (uint)value;
                hash = (hash ^ (u & 0xFFU)) * FnvPrime64;
                hash = (hash ^ ((u >> 8) & 0xFFU)) * FnvPrime64;
                hash = (hash ^ ((u >> 16) & 0xFFU)) * FnvPrime64;
                hash = (hash ^ ((u >> 24) & 0xFFU)) * FnvPrime64;
                return hash;
            }
        }

        private static ulong HashString(ulong hash, string value)
        {
            unchecked
            {
                hash = HashInt(hash, value.Length);
                for (int i = 0; i < value.Length; i++)
                {
                    char c = value[i];
                    hash = (hash ^ (byte)(c & 0xFF)) * FnvPrime64;
                    hash = (hash ^ (byte)((c >> 8) & 0xFF)) * FnvPrime64;
                }

                return hash;
            }
        }

        private static ulong HashStringList(ulong hash, IReadOnlyList<string> list)
        {
            hash = HashInt(hash, list.Count);
            for (int i = 0; i < list.Count; i++)
            {
                hash = HashString(hash, list[i]);
            }

            return hash;
        }
    }
}
