using System;
using System.IO;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.Codex;
using Cosmimera.Core.Random;
using Cosmimera.GameData;
using Cosmimera.Lobby;
using Cosmimera.Save;
using Cosmimera.WorldGen;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Cosmimera.Bootstrap.Tests.EditMode
{
    public sealed class SmRuntimeWiringAndCreditsTests
    {
        private const string CopyRoot = "Assets/_Project/Data/Copy/";

        private static string LoadText(string fileName)
        {
            var asset = AssetDatabase.LoadAssetAtPath<TextAsset>(CopyRoot + fileName);
            Assert.That(asset, Is.Not.Null, "Missing TextAsset: " + CopyRoot + fileName);
            return asset.text;
        }

        [Test]
        public void AchievementRuntimeCatalog_loads_all_36_trilingual_entries_and_evaluates_LobbySave()
        {
            var catalog = AchievementRuntimeCatalog.FromJson(
                LoadText("achievements.json"),
                LoadText("achievements.zh-TW.json"),
                LoadText("achievements.en.json"),
                LoadText("achievements.ja.json"));

            Assert.That(catalog.Definitions.Count, Is.EqualTo(36));
            foreach (AchievementDefinition def in catalog.Definitions)
            {
                foreach (string locale in new[] { "zh-TW", "en", "ja" })
                {
                    AchievementText text = catalog.GetText(def.Id, locale);
                    Assert.That(text.Name, Is.Not.Empty, $"{def.Id} ({locale}) name empty");
                    Assert.That(text.Description, Is.Not.Empty, $"{def.Id} ({locale}) description empty");
                }
            }

            var db = AssetDatabase.LoadAssetAtPath<GameDatabase>("Assets/_Project/Data/GameDatabase.asset");
            Assert.That(db, Is.Not.Null);

            var save = new LobbySave();
            save.CompleteTutorial("ye_chengxi", "luo_en", "star_blaze_foal", "yumori_sumiha", "moon_night_pup");
            save.RecordTrialCompleted("laboratory");
            save.RecordStoryEvent(BlackHoleMainStoryArcRules.EventLeader1Baiye);
            save.RecordStoryEvent(BlackHoleMainStoryArcRules.EventLeader2Barba);
            save.RecordStoryEvent(BlackHoleMainStoryArcRules.EventLeader3Evelyn);
            save.RecordStoryEvent(BlackHoleMainStoryArcRules.EventLeader4Sara);
            save.CompleteRivalQuest();

            AchievementEvaluationResult result = catalog.Evaluate(save, db);
            Assert.That(result.TotalCount, Is.EqualTo(36));
            Assert.That(HasUnlocked(result, "ach_story_first_steps"), Is.True);
            Assert.That(HasUnlocked(result, "ach_story_first_trial"), Is.True);
            Assert.That(HasUnlocked(result, "ach_story_blackhole_outpost"), Is.True);
            Assert.That(HasUnlocked(result, "ach_story_four_leaders"), Is.True);
            Assert.That(HasUnlocked(result, "ach_story_singularity_finale"), Is.True);
            Assert.That(HasUnlocked(result, "ach_story_ng_plus_start"), Is.True);
            Assert.That(HasUnlocked(result, "ach_mastery_platinum"), Is.False);
        }

        [Test]
        public void AudioManifestRuntime_parses_budget_buses_routing_and_bgm_tracks()
        {
            AudioManifestRuntime manifest = AudioManifestRuntime.FromJson(LoadText("audio-manifest.json"));
            Assert.That(manifest.Spec, Is.EqualTo(AudioManifestRuntime.ExpectedSpec));
            Assert.That(manifest.TotalAudioRamBudgetMb, Is.EqualTo(64f).Within(0.01f));
            Assert.That(manifest.WarningThresholdPercent, Is.EqualTo(85));
            Assert.That(manifest.BusCount, Is.EqualTo(6));
            Assert.That(manifest.RoutingStateCount, Is.EqualTo(7));
            Assert.That(manifest.BgmTrackCount, Is.EqualTo(25));
            Assert.That(manifest.TryGetBusDefaultGainMb("BGM", out int bgmGain), Is.True);
            Assert.That(bgmGain, Is.EqualTo(-200));
            Assert.That(manifest.TryGetBusDefaultGainMb("nonexistent", out _), Is.False);
        }

        [Test]
        public void CreditsDocument_parses_trilingual_sections_and_license_attributions()
        {
            CreditsDocument doc = CreditsDocument.FromJson(LoadText("credits.json"));
            Assert.That(doc.Sections.Count, Is.GreaterThanOrEqualTo(2));
            foreach (string locale in new[] { "zh-TW", "en", "ja" })
            {
                Assert.That(doc.GetPageTitle(locale), Is.Not.Empty);
                Assert.That(doc.GetPageSubtitle(locale), Is.Not.Empty);
                Assert.That(doc.Sections[0].GetTitle(locale), Is.Not.Empty);
            }

            bool hasUnityGltfast = false;
            for (int s = 0; s < doc.Sections.Count; s++)
            {
                for (int e = 0; e < doc.Sections[s].Entries.Count; e++)
                {
                    if (doc.Sections[s].Entries[e].Id == "com.unity.cloud.gltfast")
                    {
                        hasUnityGltfast = true;
                        Assert.That(doc.Sections[s].Entries[e].License, Is.EqualTo("Apache-2.0"));
                    }
                }
            }

            Assert.That(hasUnityGltfast, Is.True);
        }

        [Test]
        public void DiagnosticBundle_export_scrubs_pii_and_writes_valid_json()
        {
            var ring = new DiagnosticErrorRingBuffer(8);
            ring.Record(new DiagnosticErrorEntry(
                "2026-12-20T00:00:00Z",
                DiagnosticSeverity.Error,
                "Save",
                @"Failed reading C:\Users\SecretAlice\AppData\save.json for alice@example.com from 192.168.1.42",
                "at SecretAliceHost.Load()"));

            var session = new DiagnosticSessionMetadata(
                12345UL, "1.0", LobbySave.FormatVersion, LobbySave.FormatVersion, "0.1.0", 0, "lobby",
                "2026-12-20T00:00:01Z");
            var hw = new DiagnosticHardwareSummary("Windows", "11", "x64", 8, 16384, "AMD", "RDNA", "1280x800", true);
            var ctx = new DiagnosticRedactionContext(new[] { "SecretAlice" }, new[] { "SecretAliceHost" });

            DiagnosticBundleResult built = DiagnosticBundleBuilder.Build(session, hw, ring, ctx);
            Assert.That(built.JsonPayload, Does.Not.Contain("SecretAlice"));
            Assert.That(built.JsonPayload, Does.Not.Contain("alice@example.com"));
            Assert.That(built.JsonPayload, Does.Not.Contain("192.168.1.42"));
            Assert.That(built.JsonPayload, Does.Not.Contain("SecretAliceHost"));

            string tempPath = Path.Combine(Path.GetTempPath(), "cosmimera_diag_test_" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                File.WriteAllText(tempPath, built.JsonPayload);
                JObject parsed = JObject.Parse(File.ReadAllText(tempPath));
                Assert.That((int)parsed["schema_version"], Is.EqualTo(DiagnosticBundleBuilder.BundleSchemaVersion));
                Assert.That((int)parsed["error_buffer"]["included_count"], Is.EqualTo(1));
            }
            finally
            {
                if (File.Exists(tempPath)) File.Delete(tempPath);
            }
        }

        [Test]
        public void SeasonEcologyRuntime_maps_all_elements_sources_and_barren_planets()
        {
            SeasonEcologyProfile spring = SeasonEcologyRuntime.ResolveProfile(Season.Spring, 1UL, "verdant_planet");
            Assert.That(spring.Season, Is.EqualTo(Season.Spring));
            SeasonEcologyProfile barren = SeasonEcologyRuntime.ResolveProfile(null, 1UL, "lava_planet");
            Assert.That(barren.Season, Is.Null);

            foreach (Element el in Enum.GetValues(typeof(Element)))
            {
                int w = SeasonEcologyRuntime.ComputeSpeciesWeight(100, Season.Spring, el);
                Assert.That(w, Is.GreaterThan(0));
            }

            var rngA = new Pcg32(99UL, 7UL);
            var rngB = new Pcg32(99UL, 7UL);
            int yA = SeasonEcologyRuntime.AdjustGatherYield(2, Season.Spring, "wild_berry_bush", ref rngA);
            int yB = SeasonEcologyRuntime.AdjustGatherYield(2, Season.Spring, "wild_berry_bush", ref rngB);
            Assert.That(yA, Is.EqualTo(yB));
            Assert.That(yA, Is.GreaterThanOrEqualTo(2));
        }

        private static bool HasUnlocked(AchievementEvaluationResult result, string id)
        {
            for (int i = 0; i < result.UnlockedEntries.Count; i++)
            {
                if (result.UnlockedEntries[i].Id == id)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
