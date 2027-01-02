using System;
using System.Collections.Generic;
using System.IO;
using Cosmimera.Codex;
using Cosmimera.Crafting;
using Cosmimera.Creatures;
using Cosmimera.GameData;
using NUnit.Framework;
using UnityEngine;

namespace Cosmimera.Save.Tests
{
    /// <summary>
    /// Comprehensive P4-06 migration matrix, retired-ID sanitization, and fault-tolerance test suite
    /// for <see cref="LobbySave"/> (v1 through <see cref="LobbySave.FormatVersion"/>) and <c>Data/TestSaves/</c>.
    /// </summary>
    public sealed class LobbySaveMigrationMatrixTests
    {
        private static readonly string RepoRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        private static readonly string TestSavesDir = Path.Combine(RepoRoot, "Data", "TestSaves");
        private static readonly string RetiredIdsPath = Path.Combine(RepoRoot, "Data", "retired-ids.txt");

        private static readonly Progression P = Progression.FromJson(File.ReadAllText(
            Path.Combine(RepoRoot, "Data", "balance.json")));

        private static CreatureStage? Stage(string speciesId)
        {
            if (string.IsNullOrEmpty(speciesId) || speciesId == "unknown")
            {
                return null;
            }

            if (speciesId.EndsWith("_adult", StringComparison.Ordinal) ||
                speciesId.EndsWith("_2", StringComparison.Ordinal))
            {
                return CreatureStage.Adult;
            }

            if (speciesId.EndsWith("_adolescent", StringComparison.Ordinal) ||
                speciesId.EndsWith("_1", StringComparison.Ordinal))
            {
                return CreatureStage.Adolescent;
            }

            return CreatureStage.Juvenile;
        }

        private static LobbySave Parse(string json) => LobbySave.FromJson(json, P, Stage);

        private static HashSet<string> LoadRepoRetiredIds() =>
            LobbySaveRetiredIdSanitizer.ParseRetiredIds(File.ReadAllText(RetiredIdsPath));

        private static string BuildMinimalValidJson(int version, string extraFields = "")
        {
            string codexPart = version >= 10 ? ",\"codex\":[]" : string.Empty;
            string extraPart = string.IsNullOrEmpty(extraFields) ? string.Empty : "," + extraFields;
            return "{\"version\":" + version +
                   ",\"next_instance_id\":2" +
                   ",\"starter_line\":\"starter_sun_line\"" +
                   ",\"party\":[1]" +
                   ",\"owned\":[{\"instance_id\":1,\"species_id\":\"sun_solpip_fox\",\"vessel\":0,\"exp\":100}]" +
                   codexPart +
                   extraPart +
                   "}";
        }

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        [TestCase(4)]
        [TestCase(5)]
        [TestCase(6)]
        [TestCase(7)]
        [TestCase(8)]
        [TestCase(9)]
        [TestCase(10)]
        [TestCase(11)]
        [TestCase(12)]
        [TestCase(13)]
        [TestCase(14)]
        [TestCase(15)]
        [TestCase(16)]
        [TestCase(17)]
        [TestCase(18)]
        [TestCase(19)]
        [TestCase(20)]
        [TestCase(21)]
        [TestCase(22)]
        [TestCase(23)]
        [TestCase(24)]
        [TestCase(25)]
        [TestCase(26)]
        [TestCase(27)]
        [TestCase(28)]
        [TestCase(29)]
        [TestCase(30)]
        [TestCase(31)]
        [TestCase(32)]
        public void Every_historical_format_version_1_to_29_migrates_and_round_trips_cleanly(int version)
        {
            string raw = BuildMinimalValidJson(version);
            LobbySave migrated = Parse(raw);

            Assert.That(migrated.LoadedFormatVersion, Is.EqualTo(version));
            Assert.That(migrated.Owned.Count, Is.EqualTo(1));
            Assert.That(migrated.Party.Count, Is.EqualTo(1));
            Assert.That(migrated.StarterLine, Is.EqualTo("starter_sun_line"));

            if (version == 1)
            {
                Assert.That(migrated.Owned[0].Exp, Is.EqualTo(P.MigrationExp(CreatureStage.Juvenile)));
            }
            else
            {
                Assert.That(migrated.Owned[0].Exp, Is.EqualTo(100));
            }

            if (version < 13)
            {
                Assert.That(migrated.TutorialDone, Is.True, "v1..v12 saves with owned creatures infer TutorialDone");
            }

            string upgradedJson = migrated.ToJson();
            Assert.That(upgradedJson, Does.Contain("\"version\": " + LobbySave.FormatVersion));

            LobbySave roundTrip = Parse(upgradedJson);
            Assert.That(roundTrip.LoadedFormatVersion, Is.EqualTo(LobbySave.FormatVersion));
            Assert.That(roundTrip.ToJson(), Is.EqualTo(upgradedJson), "upgraded v27 payload must be idempotent");
        }

        [TestCase("01_cradle_quest_unlocked.json")]
        [TestCase("02_cradle_tutorial_done.json")]
        [TestCase("03_after_food_quest.json")]
        [TestCase("04_before_migratory_return.json")]
        [TestCase("05_before_final_battle.json")]
        [TestCase("06_ng_plus_unlocked.json")]
        [TestCase("07_ng_plus_homestead_ready.json")]
        public void Existing_v27_test_saves_load_round_trip_and_contain_no_retired_ids(string fileName)
        {
            string path = Path.Combine(TestSavesDir, fileName);
            Assert.That(File.Exists(path), Is.True, "Expected TestSave fixture: " + path);

            string raw = File.ReadAllText(path);
            LobbySave loaded = Parse(raw);
            Assert.That(loaded.LoadedFormatVersion, Is.LessThanOrEqualTo(LobbySave.FormatVersion));

            string reserialized = loaded.ToJson();
            LobbySave roundTrip = Parse(reserialized);
            Assert.That(roundTrip.LoadedFormatVersion, Is.EqualTo(LobbySave.FormatVersion));
            Assert.That(roundTrip.ToJson(), Is.EqualTo(reserialized));

            HashSet<string> retiredIds = LoadRepoRetiredIds();
            if (!string.IsNullOrEmpty(loaded.StarterLine))
            {
                Assert.That(retiredIds.Contains(loaded.StarterLine), Is.False,
                    fileName + " references retired starter_line: " + loaded.StarterLine);
            }

            foreach (OwnedCreature c in loaded.Owned)
            {
                Assert.That(retiredIds.Contains(c.SpeciesId), Is.False,
                    fileName + " references retired species_id: " + c.SpeciesId);
            }

            foreach (CodexRecord rec in loaded.Codex.Snapshot())
            {
                Assert.That(retiredIds.Contains(rec.Id), Is.False,
                    fileName + " references retired codex id: " + rec.Id);
            }
        }

        [Test]
        public void Legacy_v01_fixture_migrates_evolution_xp_and_preserves_disk_backup()
        {
            string fixturePath = Path.Combine(TestSavesDir, "legacy_v01_evolution_xp.json");
            Assert.That(File.Exists(fixturePath), Is.True);

            string tmpDir = Path.Combine(Path.GetTempPath(), "sm05-v01-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmpDir);
            try
            {
                string savePath = Path.Combine(tmpDir, "lobby.json");
                string raw = File.ReadAllText(fixturePath);
                File.WriteAllText(savePath, raw);

                LobbySave migrated = LobbySave.Load(savePath, P, Stage);
                Assert.That(migrated.LoadedFormatVersion, Is.EqualTo(1));
                Assert.That(migrated.Owned.Count, Is.EqualTo(3));
                Assert.That(migrated.Get(1).Exp, Is.EqualTo(P.MigrationExp(CreatureStage.Juvenile)));
                Assert.That(migrated.Get(2).Exp, Is.EqualTo(P.MigrationExp(CreatureStage.Adolescent)));
                Assert.That(migrated.Get(3).Exp, Is.EqualTo(P.MigrationExp(CreatureStage.Adult)));
                Assert.That(migrated.TutorialDone, Is.True);
                Assert.That(migrated.Materials.Snapshot().Count, Is.EqualTo(0));
                Assert.That(migrated.PlayerExp, Is.EqualTo(0));

                string backupPath = savePath + ".v1.bak";
                Assert.That(File.Exists(backupPath), Is.True, "v1 load must create .v1.bak backup");
                Assert.That(File.ReadAllText(backupPath), Is.EqualTo(raw));

                LobbySave roundTrip = Parse(migrated.ToJson());
                Assert.That(roundTrip.LoadedFormatVersion, Is.EqualTo(LobbySave.FormatVersion));
            }
            finally
            {
                if (Directory.Exists(tmpDir))
                {
                    Directory.Delete(tmpDir, recursive: true);
                }
            }
        }

        [Test]
        public void Legacy_v08_fixture_migrates_legacy_slots_undrawn_eggs_and_returns_creature_equipment()
        {
            string fixturePath = Path.Combine(TestSavesDir, "legacy_v08_equipment_and_eggs.json");
            Assert.That(File.Exists(fixturePath), Is.True);

            LobbySave migrated = Parse(File.ReadAllText(fixturePath));
            Assert.That(migrated.LoadedFormatVersion, Is.EqualTo(8));
            Assert.That(migrated.Get(1).VisualVessel, Is.EqualTo(VesselKind.GlassBead));
            Assert.That(migrated.PlayerExp, Is.EqualTo(2500));
            Assert.That(migrated.Partners.Count, Is.EqualTo(1));
            Assert.That(migrated.Eggs.Count, Is.EqualTo(1));
            Assert.That(migrated.Eggs[0].SpeciesId, Is.Null, "pre-v21 eggs load undrawn");
            Assert.That(migrated.Eggs[0].AffixTier, Is.EqualTo(1), "pre-v24 eggs default affix tier to 1");

            // Legacy slots weapon -> main_hand, armor -> upper, accessory -> accessory; creature gear returned to stock
            IReadOnlyList<EquippedItem> equipped = migrated.Equipment.Snapshot();
            Assert.That(equipped.Count, Is.EqualTo(3));
            var slots = new HashSet<string>(StringComparer.Ordinal);
            foreach (EquippedItem item in equipped)
            {
                Assert.That(item.Owner, Is.EqualTo(0), "v20+ keeps player equipment only");
                slots.Add(item.Slot);
            }

            Assert.That(slots.Contains("main_hand"), Is.True);
            Assert.That(slots.Contains("upper"), Is.True);
            Assert.That(slots.Contains("accessory"), Is.True);
            Assert.That(migrated.CraftStock.Count("legacy_claw_charm"), Is.EqualTo(1),
                "pre-v20 creature equipment must be returned to craft_stock");

            LobbySave roundTrip = Parse(migrated.ToJson());
            Assert.That(roundTrip.CraftStock.Count("legacy_claw_charm"), Is.EqualTo(1));
        }

        [Test]
        public void Legacy_v19_fixture_strips_preset_creature_gear_infers_ng_plus_and_keeps_diel()
        {
            string fixturePath = Path.Combine(TestSavesDir, "legacy_v19_pre_v20_creature_gear_and_diel.json");
            Assert.That(File.Exists(fixturePath), Is.True);

            LobbySave migrated = Parse(File.ReadAllText(fixturePath));
            Assert.That(migrated.LoadedFormatVersion, Is.EqualTo(19));
            Assert.That(migrated.Get(1).Diel, Is.EqualTo(DielActivity.Diurnal));
            Assert.That(migrated.Get(2).Diel, Is.EqualTo(DielActivity.Nocturnal));
            Assert.That(migrated.Get(3).Diel, Is.Null);
            Assert.That(migrated.NgPlusUnlocked, Is.True, "rival_quest_done == true must infer NgPlusUnlocked");
            Assert.That(migrated.Gold, Is.EqualTo(1500));
            Assert.That(migrated.CraftStock.Count("legacy_star_pendant"), Is.EqualTo(1));

            LoadoutPreset preset = migrated.GetPreset(0);
            Assert.That(preset, Is.Not.Null);
            foreach (EquippedItem gear in preset.Equipment)
            {
                Assert.That(gear.Owner, Is.EqualTo(0), "pre-v20 creature equipment in presets must be stripped");
            }

            LobbySave roundTrip = Parse(migrated.ToJson());
            Assert.That(roundTrip.NgPlusUnlocked, Is.True);
            Assert.That(roundTrip.Gold, Is.EqualTo(1500));
        }

        [Test]
        public void Legacy_v23_fixture_with_retired_ids_loads_without_corruption_and_sanitizes_cleanly()
        {
            string fixturePath = Path.Combine(TestSavesDir, "legacy_v23_mythics_and_retired_ids.json");
            Assert.That(File.Exists(fixturePath), Is.True);

            string raw = File.ReadAllText(fixturePath);
            HashSet<string> retiredIds = LoadRepoRetiredIds();
            Assert.That(retiredIds.Count, Is.GreaterThanOrEqualTo(7), "Data/retired-ids.txt should list all 7 retired IDs");
            Assert.That(retiredIds.Contains("line_fire_runefox"), Is.True);

            // 1. Raw load must never throw or corrupt the save (unknown fields & retired IDs tolerated)
            LobbySave rawLoaded = Parse(raw);
            Assert.That(rawLoaded.LoadedFormatVersion, Is.EqualTo(23));
            Assert.That(rawLoaded.StarterLine, Is.EqualTo("line_fire_runefox"));
            Assert.That(rawLoaded.CapturedMythicsSnapshot().Count, Is.EqualTo(1));
            Assert.That(rawLoaded.RoamingMythicsSnapshot().Count, Is.EqualTo(1),
                "already-captured roaming mythic 'wind' must be filtered out on load");
            Assert.That(rawLoaded.RoamingMythicsSnapshot()[0].Id, Is.EqualTo("fire"));

            // 2. Sanitized load cleans retired starter_line and codex entries while keeping all progress intact
            LobbySave clean = LobbySaveRetiredIdSanitizer.LoadAndSanitize(
                raw, P, Stage, retiredIds, out RetiredIdSanitizeReport report);

            Assert.That(report.HasChanges, Is.True);
            Assert.That(report.StarterLineSanitized, Is.True);
            Assert.That(report.RemovedCodexCount, Is.EqualTo(7));
            Assert.That(clean.StarterLine, Is.EqualTo("line_fire_runepanda"));
            Assert.That(clean.Owned.Count, Is.EqualTo(2));
            Assert.That(clean.DefeatedGatekeepersSnapshot().Count, Is.EqualTo(3));

            foreach (CodexRecord rec in clean.Codex.Snapshot())
            {
                Assert.That(retiredIds.Contains(rec.Id), Is.False,
                    "sanitized codex must not retain retired id: " + rec.Id);
            }

            string cleanJson = clean.ToJson();
            foreach (string retired in retiredIds)
            {
                Assert.That(cleanJson, Does.Not.Contain(retired),
                    "upgraded & sanitized v27 JSON must not contain retired id: " + retired);
            }

            LobbySave roundTrip = Parse(cleanJson);
            Assert.That(roundTrip.ToJson(), Is.EqualTo(cleanJson));
        }

        [Test]
        public void Legacy_v26_fixture_with_missing_optional_fields_and_unknown_keys_upgrades_to_v27()
        {
            string fixturePath = Path.Combine(TestSavesDir, "legacy_v26_box_and_missing_optional_fields.json");
            Assert.That(File.Exists(fixturePath), Is.True);

            LobbySave migrated = Parse(File.ReadAllText(fixturePath));
            Assert.That(migrated.LoadedFormatVersion, Is.EqualTo(26));
            Assert.That(migrated.TrackedQuestId, Is.EqualTo("side_fishing_01"));
            Assert.That(migrated.HasCompletedSideQuest("side_gliding_01"), Is.True);
            Assert.That(migrated.CreatureBox.Folders.Count, Is.EqualTo(2));
            Assert.That(migrated.CreatureBox.NextFolderId, Is.EqualTo(3));
            Assert.That(migrated.Homesteads.Count, Is.EqualTo(0), "v26 upgrades with empty homesteads");
            Assert.That(migrated.Materials.Snapshot().Count, Is.EqualTo(0));
            Assert.That(migrated.Eggs.Count, Is.EqualTo(0));

            string v27Json = migrated.ToJson();
            Assert.That(v27Json, Does.Contain("\"version\": " + LobbySave.FormatVersion));
            Assert.That(Parse(v27Json).ToJson(), Is.EqualTo(v27Json));
        }

        [Test]
        public void Unknown_extra_fields_and_missing_optional_arrays_never_corrupt_load()
        {
            string jsonWithUnknowns = BuildMinimalValidJson(
                LobbySave.FormatVersion,
                "\"future_feature_flag\":true,\"obsolete_counter\":999,\"unknown_nested\":{\"a\":1}");

            LobbySave loaded = Parse(jsonWithUnknowns);
            Assert.That(loaded.Owned.Count, Is.EqualTo(1));
            Assert.That(loaded.Homesteads.Count, Is.EqualTo(0));
            Assert.That(loaded.CosmeticFavorites.Count, Is.EqualTo(0));
            Assert.That(loaded.CompletedSideQuestsSnapshot().Count, Is.EqualTo(0));

            string clean = loaded.ToJson();
            Assert.That(clean, Does.Not.Contain("future_feature_flag"));
            Assert.That(Parse(clean).Owned.Count, Is.EqualTo(1));
        }

        [Test]
        public void V20_plus_refuses_creature_equipment_and_newer_versions_are_rejected()
        {
            string v20CreatureGear = BuildMinimalValidJson(
                20,
                "\"equipment\":[{\"owner\":1,\"slot\":\"main_hand\",\"item\":\"cradle_blade\"}]");
            Assert.Throws<InvalidDataException>(() => Parse(v20CreatureGear));

            string v10MissingCodex = "{\"version\":10,\"next_instance_id\":2,\"party\":[1]," +
                "\"owned\":[{\"instance_id\":1,\"species_id\":\"sun_solpip_fox\",\"vessel\":0,\"exp\":0}]}";
            Assert.Throws<InvalidDataException>(() => Parse(v10MissingCodex));

            string futureVersion = BuildMinimalValidJson(LobbySave.FormatVersion + 1);
            Assert.Throws<InvalidDataException>(() => Parse(futureVersion));

            Assert.Throws<InvalidDataException>(() => Parse(""));
            Assert.Throws<InvalidDataException>(() => Parse("{\"version\":0,\"next_instance_id\":1}"));
        }

        [Test]
        public void Sanitizer_remaps_retired_owned_species_when_mapping_provided()
        {
            string json = BuildMinimalValidJson(LobbySave.FormatVersion)
                .Replace("\"sun_solpip_fox\"", "\"retired_demo_species\"");
            var retired = new HashSet<string>(StringComparer.Ordinal) { "retired_demo_species" };
            var speciesMap = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                { "retired_demo_species", "sun_solpip_fox" },
            };

            LobbySave sanitized = LobbySaveRetiredIdSanitizer.LoadAndSanitize(
                json, P, Stage, retired, out RetiredIdSanitizeReport report,
                lineReplacements: null, speciesReplacements: speciesMap);

            Assert.That(report.HasChanges, Is.True);
            Assert.That(report.RemappedSpeciesCount, Is.EqualTo(1));
            Assert.That(sanitized.Get(1).SpeciesId, Is.EqualTo("sun_solpip_fox"));
            Assert.That(sanitized.Get(1).Exp, Is.EqualTo(100), "remapping preserves creature XP");
            Assert.That(sanitized.ToJson(), Does.Not.Contain("retired_demo_species"));
        }

        [TestCase("\"eggs\":[{\"egg_id\":\"\",\"vessel\":0,\"progress_ppm\":0}]")]
        [TestCase("\"eggs\":[{\"egg_id\":\"egg_sun\",\"vessel\":99,\"progress_ppm\":0}]")]
        [TestCase("\"eggs\":[{\"egg_id\":\"egg_sun\",\"vessel\":0,\"progress_ppm\":-1}]")]
        [TestCase("\"eggs\":[{\"egg_id\":\"egg_sun\",\"vessel\":0,\"progress_ppm\":1000001}]")]
        [TestCase("\"eggs\":[{\"egg_id\":\"e1\",\"vessel\":0,\"progress_ppm\":0},{\"egg_id\":\"e2\",\"vessel\":0,\"progress_ppm\":0},{\"egg_id\":\"e3\",\"vessel\":0,\"progress_ppm\":0},{\"egg_id\":\"e4\",\"vessel\":0,\"progress_ppm\":0},{\"egg_id\":\"e5\",\"vessel\":0,\"progress_ppm\":0},{\"egg_id\":\"e6\",\"vessel\":0,\"progress_ppm\":0},{\"egg_id\":\"e7\",\"vessel\":0,\"progress_ppm\":0}]")]
        public void Format_6_rejects_invalid_eggs_while_format_5_ignores_eggs(string eggsField)
        {
            Assert.Throws<InvalidDataException>(() => Parse(BuildMinimalValidJson(6, eggsField)));

            LobbySave v5 = Parse(BuildMinimalValidJson(5, eggsField));
            Assert.That(v5.LoadedFormatVersion, Is.EqualTo(5));
            Assert.That(v5.Eggs, Is.Empty, "formats 1..5 ignore eggs");
        }

        [TestCase("\"craft_stock\":[{\"id\":\"INVALID!\",\"qty\":1}]")]
        [TestCase("\"craft_stock\":[{\"id\":\"iron_ore\",\"qty\":0}]")]
        [TestCase("\"craft_stock\":[{\"id\":\"iron_ore\",\"qty\":-3}]")]
        [TestCase("\"craft_stock\":[{\"id\":\"iron_ore\",\"qty\":1},{\"id\":\"iron_ore\",\"qty\":2}]")]
        [TestCase("\"equipment\":[{\"owner\":99,\"slot\":\"weapon\",\"item\":\"iron_blade\"}]")]
        [TestCase("\"equipment\":[{\"owner\":0,\"slot\":\"bad_slot\",\"item\":\"iron_blade\"}]")]
        [TestCase("\"equipment\":[{\"owner\":0,\"slot\":\"weapon\",\"item\":\"\"}]")]
        [TestCase("\"equipment\":[{\"owner\":0,\"slot\":\"weapon\",\"item\":\"a_blade\"},{\"owner\":0,\"slot\":\"weapon\",\"item\":\"b_blade\"}]")]
        public void Format_7_rejects_invalid_craft_stock_and_equipment_while_format_6_ignores_them(string extraField)
        {
            Assert.Throws<InvalidDataException>(() => Parse(BuildMinimalValidJson(7, extraField)));

            LobbySave v6 = Parse(BuildMinimalValidJson(6, extraField));
            Assert.That(v6.LoadedFormatVersion, Is.EqualTo(6));
            Assert.That(v6.CraftStock.Snapshot(), Is.Empty);
            Assert.That(v6.Equipment.Snapshot(), Is.Empty);
        }

        [Test]
        public void Format_8_rejects_undefined_visual_vessel_while_format_7_defaults_to_vessel()
        {
            string badV8 = "{\"version\":8,\"next_instance_id\":2,\"starter_line\":\"starter_sun_line\",\"party\":[1]," +
                           "\"owned\":[{\"instance_id\":1,\"species_id\":\"sun_solpip_fox\",\"vessel\":1,\"visual_vessel\":99,\"exp\":100}]}";
            Assert.Throws<InvalidDataException>(() => Parse(badV8));

            string badVisualInV7 = badV8.Replace("\"version\":8", "\"version\":7");
            LobbySave v7 = Parse(badVisualInV7);
            Assert.That(v7.LoadedFormatVersion, Is.EqualTo(7));
            Assert.That(v7.Get(1).VisualVessel, Is.EqualTo(VesselKind.GlassBead),
                "formats 1..7 default VisualVessel to Vessel");
        }

        [Test]
        public void CanonicalRetiredIds_matches_Data_retired_ids_file_without_drift()
        {
            HashSet<string> fileIds = LoadRepoRetiredIds();
            var builtIn = new HashSet<string>(LobbySaveRetiredIdSanitizer.CanonicalRetiredIds, StringComparer.Ordinal);
            Assert.That(builtIn, Is.EquivalentTo(fileIds));
        }

        [Test]
        public void SaveSlotStore_default_load_sanitizes_all_retired_ids_and_completed_tracked_quest()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "cosmimera_p406_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                string slotPath = SaveSlotStore.SlotPath(tempDir, 0);
                Directory.CreateDirectory(Path.GetDirectoryName(slotPath));
                string legacyJson =
                    "{\"version\":25,\"next_instance_id\":2,\"starter_line\":\"line_fire_runefox\",\"party\":[1]," +
                    "\"owned\":[{\"instance_id\":1,\"species_id\":\"sun_solpip_fox\",\"vessel\":0,\"exp\":100}]," +
                    "\"codex\":[{\"kind\":2,\"id\":\"water_aqua_cutter\",\"level\":2},{\"kind\":2,\"id\":\"sun_flare\",\"level\":2}]," +
                    "\"tracked_quest_id\":\"side_swim\",\"completed_side_quests\":[\"side_swim\"]}";
                File.WriteAllText(slotPath, legacyJson);

                LobbySave loaded = SaveSlotStore.LoadWithRecovery(slotPath, P, Stage, out SaveLoadOutcome outcome, out _);
                Assert.That(outcome, Is.EqualTo(SaveLoadOutcome.LoadedPrimary));
                Assert.That(loaded.StarterLine, Is.EqualTo("line_fire_runepanda"));
                Assert.That(loaded.Codex.Get(CodexKind.Skill, "water_aqua_cutter"), Is.EqualTo(CodexLevel.Unknown));
                Assert.That(loaded.Codex.Get(CodexKind.Skill, "sun_flare"), Is.EqualTo(CodexLevel.Complete));
                Assert.That(loaded.TrackedQuestId, Is.EqualTo(string.Empty));
                Assert.That(loaded.HasCompletedSideQuest("side_swim"), Is.True);
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, true);
                }
            }
        }

        [Test]
        public void V32_pending_enchant_offer_round_trips_and_clones_and_remaps_legacy_cradle_phase()
        {
            var save = new LobbySave();
            var candidates = new[]
            {
                EnchantCandidate.FromAffixEffects(new[] { new CreatureAffixEffect(EffectType.CritRateMod, false, Element.Metal, 4) }),
                EnchantCandidate.FromAffixEffects(new[] { new CreatureAffixEffect(EffectType.CritDamageMod, false, Element.Metal, 8) }),
                EnchantCandidate.FromAffixEffects(new[] { new CreatureAffixEffect(EffectType.CdModPercent, true, Element.Metal, -5) }),
            };
            var existing = EnchantCandidate.FromAffixEffects(new[] { new CreatureAffixEffect(EffectType.CritRateMod, false, Element.Metal, 2) });
            var offer = new EnchantOffer(0, EquipmentSlots.MainHand, 0, candidates, true, existing, "iron_sword");
            save.SetPendingEnchantOffer(offer);

            LobbySave clone = save.Clone();
            clone.ClearPendingEnchantOffer();
            Assert.That(save.PendingEnchantOffer.HasValue, Is.True);
            Assert.That(clone.PendingEnchantOffer.HasValue, Is.False);

            LobbySave reloaded = Parse(save.ToJson());
            Assert.That(reloaded.PendingEnchantOffer.HasValue, Is.True);
            EnchantOffer r = reloaded.PendingEnchantOffer.Value;
            Assert.That(r.ItemId, Is.EqualTo("iron_sword"));
            Assert.That(r.EquipmentSlot, Is.EqualTo(EquipmentSlots.MainHand));
            Assert.That(r.HasExisting, Is.True);
            Assert.That(r.Candidates.Count, Is.EqualTo(CraftingExpansionRules.EnchantChoiceCount));
            Assert.That(r.Candidates[0].ToAffixEffects()[0].Delta, Is.EqualTo(4));

            // Pre-v32 Cradle checkpoint with legacy beginner_quest_phase == 3 (ReachBossLair) shifts to 4.
            var cp = new RunCheckpointSave(SaveWorldKind.CradlePlanet, SaveCheckpointKind.OverworldAuto,
                1UL, "cradle_planet", PlanetSize.Asteroid, CreatureStage.Juvenile, 0f, 0f, 1f, beginnerQuestPhase: 3);
            var legacySave = new LobbySave();
            legacySave.SetCheckpoint(cp);
            string v31Json = legacySave.ToJson().Replace("\"version\": " + LobbySave.FormatVersion, "\"version\": 31");
            LobbySave migrated = Parse(v31Json);
            Assert.That(migrated.ActiveCheckpoint.BeginnerQuestPhase, Is.EqualTo(4));
            Assert.That(migrated.PendingEnchantOffer.HasValue, Is.False);
        }
    }
}
