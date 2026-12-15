using System.Collections.Generic;
using Cosmimera.Save;
using NUnit.Framework;

namespace Cosmimera.Save.Tests
{
    /// <summary>EditMode NUnit tests for P4-11 pure C# backward-compatible field-utility save migration.</summary>
    /// <remarks>Pre: none. Post: verifies v1..v29 migration, retired ID remapping, idempotency, and fail-closed guards. Side effects: none.</remarks>
    [TestFixture]
    public sealed class FieldUtilitySaveMigrationTests
    {
        /// <summary>Verifies pre-v25 legacy save backfills unlocked utilities from legacy Codex fu_* entries.</summary>
        /// <remarks>Pre: none. Post: format upgrades to 29 and fu_swim/fu_open_obstacle backfill utilities. Side effects: none.</remarks>
        [Test]
        public void Migrate_PreV25Save_BackfillsUtilitiesFromCodexRecords()
        {
            var migrator = new FieldUtilitySaveMigrator();
            var legacyV19 = new FieldUtilitySaveSnapshot(
                formatVersion: 19,
                mainStoryChapter: 2,
                trackedQuestId: "",
                codexSkillIds: new[] { "fu_swim", "fu_open_obstacle", "move_fire_spark" });

            FieldUtilityMigrationResult result = migrator.Migrate(legacyV19);

            Assert.IsTrue(result.IsSuccess);
            Assert.AreEqual(FieldUtilityMigrationOutcome.MigratedCleanly, result.Outcome);
            Assert.AreEqual(FieldUtilitySaveFormatConstants.CurrentFormatVersion, result.MigratedSnapshot.FormatVersion);
            Assert.AreEqual(2, result.BackfilledUtilityIds.Count);
            CollectionAssert.AreEquivalent(new[] { "open_obstacle", "swim" }, result.BackfilledUtilityIds);
            CollectionAssert.AreEquivalent(new[] { "open_obstacle", "swim" }, result.MigratedSnapshot.UnlockedUtilityIds);
            Assert.AreNotEqual(0UL, result.MigrationDigest);
        }

        /// <summary>Verifies v27 (83c06935 baseline) save migrates cleanly to v29 (1f9a3a11) and remaps retired IDs.</summary>
        /// <remarks>Pre: none. Post: retired moves/species/quests remapped and completed tracked quest cleared. Side effects: none.</remarks>
        [Test]
        public void Migrate_V27SaveWithRetiredIds_RemapsCanonicalIdsAndClearsCompletedTrackedQuest()
        {
            var migrator = new FieldUtilitySaveMigrator();
            var v27Save = new FieldUtilitySaveSnapshot(
                formatVersion: FieldUtilitySaveFormatConstants.Sm05BaselineVersion,
                mainStoryChapter: 3,
                trackedQuestId: "sq_fu_craft_enchant_fire_fox",
                completedSideQuestIds: new[] { "sq_fu_craft_enchant_fire_fox", "sq_fu_swim", "sq_fu_swim" },
                ownedMoveIds: new[] { "water_aqua_cutter", "wind_air_slash" },
                ownedSpeciesIds: new[] { "line_fire_runefox" });

            FieldUtilityMigrationResult result = migrator.Migrate(v27Save);

            Assert.IsTrue(result.IsSuccess);
            Assert.AreEqual(FieldUtilityMigrationOutcome.MigratedWithWarnings, result.Outcome);
            Assert.AreEqual(FieldUtilitySaveFormatConstants.CurrentFormatVersion, result.MigratedSnapshot.FormatVersion);
            Assert.IsTrue(result.ClearedTrackedQuest);
            Assert.AreEqual(string.Empty, result.MigratedSnapshot.TrackedQuestId);
            CollectionAssert.AreEqual(new[] { "sq_fu_craft_enchant_fire", "sq_fu_swim" }, result.MigratedSnapshot.CompletedSideQuestIds);
            CollectionAssert.AreEqual(new[] { "craft_enchant_fire", "swim" }, result.MigratedSnapshot.UnlockedUtilityIds);
            CollectionAssert.AreEqual(new[] { "water_crest_slicer", "wind_zephyr_cutter" }, result.MigratedSnapshot.OwnedMoveIds);
            CollectionAssert.AreEqual(new[] { "line_fire_runepanda" }, result.MigratedSnapshot.OwnedSpeciesIds);
            Assert.AreEqual(4, result.RemappedRetiredIds.Count);
        }

        /// <summary>Verifies migration is strictly idempotent when run twice in succession.</summary>
        /// <remarks>Pre: none. Post: second pass returns AlreadyCurrent with identical MigrationDigest. Side effects: none.</remarks>
        [Test]
        public void Migrate_IsStrictlyIdempotentAcrossRepeatedRuns()
        {
            var migrator = new FieldUtilitySaveMigrator();
            var v25 = new FieldUtilitySaveSnapshot(
                formatVersion: 25,
                mainStoryChapter: 2,
                trackedQuestId: "sq_fu_dive",
                completedSideQuestIds: new[] { "sq_fu_swim" });

            FieldUtilityMigrationResult first = migrator.Migrate(v25);
            FieldUtilityMigrationResult second = migrator.Migrate(first.MigratedSnapshot);

            Assert.AreEqual(FieldUtilityMigrationOutcome.MigratedCleanly, first.Outcome);
            Assert.AreEqual(FieldUtilityMigrationOutcome.AlreadyCurrent, second.Outcome);
            Assert.AreEqual(first.MigrationDigest, second.MigrationDigest);
            Assert.AreEqual(0, second.BackfilledUtilityIds.Count);
            Assert.AreEqual(0, second.RemappedRetiredIds.Count);
            Assert.AreEqual(0, second.PrunedInvalidIds.Count);
        }

        /// <summary>Verifies fail-closed rejection when save version is newer than CurrentFormatVersion.</summary>
        /// <remarks>Pre: none. Post: RejectedFutureVersion and null MigratedSnapshot. Side effects: none.</remarks>
        [Test]
        public void Migrate_RejectsFutureFormatVersionFailClosed()
        {
            var migrator = new FieldUtilitySaveMigrator();
            var future = new FieldUtilitySaveSnapshot(
                formatVersion: FieldUtilitySaveFormatConstants.CurrentFormatVersion + 1,
                mainStoryChapter: 5,
                trackedQuestId: "");

            FieldUtilityMigrationResult result = migrator.Migrate(future);

            Assert.IsFalse(result.IsSuccess);
            Assert.AreEqual(FieldUtilityMigrationOutcome.RejectedFutureVersion, result.Outcome);
            Assert.IsNull(result.MigratedSnapshot);
            Assert.AreEqual(0UL, result.MigrationDigest);
        }

        /// <summary>Verifies fail-closed rejection on corrupt version (&lt; 1) or negative chapter.</summary>
        /// <remarks>Pre: none. Post: RejectedCorruptData and null MigratedSnapshot. Side effects: none.</remarks>
        [Test]
        public void Migrate_RejectsCorruptHeaderVersionOrNegativeChapter()
        {
            var migrator = new FieldUtilitySaveMigrator();
            var corruptVersion = new FieldUtilitySaveSnapshot(0, 1, "");
            var corruptChapter = new FieldUtilitySaveSnapshot(25, -2, "");

            Assert.AreEqual(FieldUtilityMigrationOutcome.RejectedCorruptData, migrator.Migrate(corruptVersion).Outcome);
            Assert.AreEqual(FieldUtilityMigrationOutcome.RejectedCorruptData, migrator.Migrate(corruptChapter).Outcome);
        }

        /// <summary>Verifies malformed or unsafe characters in side-quest/tracked ids are pruned cleanly.</summary>
        /// <remarks>Pre: none. Post: invalid ids pruned, valid ids retained, outcome MigratedWithWarnings. Side effects: none.</remarks>
        [Test]
        public void Migrate_PrunesMalformedIdsAndPreservesValidEntries()
        {
            var customMap = new Dictionary<string, string> { { "custom_quest_01", "custom_util" } };
            var migrator = new FieldUtilitySaveMigrator(customMap);
            var dirty = new FieldUtilitySaveSnapshot(
                formatVersion: 28,
                mainStoryChapter: 1,
                trackedQuestId: "../bad/path",
                completedSideQuestIds: new[] { "custom_quest_01", "UPPER_BAD", "  ", "bad id!" });

            FieldUtilityMigrationResult result = migrator.Migrate(dirty);

            Assert.IsTrue(result.IsSuccess);
            Assert.AreEqual(FieldUtilityMigrationOutcome.MigratedWithWarnings, result.Outcome);
            Assert.IsTrue(result.ClearedTrackedQuest);
            CollectionAssert.AreEqual(new[] { "custom_quest_01" }, result.MigratedSnapshot.CompletedSideQuestIds);
            CollectionAssert.AreEqual(new[] { "custom_util" }, result.MigratedSnapshot.UnlockedUtilityIds);
            Assert.GreaterOrEqual(result.PrunedInvalidIds.Count, 3);
        }
    }
}
