using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace Cosmimera.Lobby.Tests
{
    public sealed class StoryScriptCatalogTests
    {
        private static StoryScriptCatalog LoadCatalog()
        {
            string path = Path.GetFullPath(Path.Combine(
                Application.dataPath, "_Project", "Bootstrap", "Resources", "Story", "story_scripts.json"));
            Assert.That(File.Exists(path), Is.True, $"Missing compiled story scripts at {path}");
            return StoryScriptCatalog.FromJson(File.ReadAllText(path));
        }

        [Test]
        public void Catalog_ContainsAll78ScriptsWithRegisteredFlags()
        {
            StoryScriptCatalog catalog = LoadCatalog();
            Assert.That(catalog.All.Count, Is.EqualTo(78));

            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (StoryScriptDef script in catalog.All)
            {
                Assert.That(ids.Add(script.Id), Is.True, $"Duplicate script id: {script.Id}");
                Assert.That(script.Scenes.Count, Is.GreaterThan(0), script.Id);
                foreach (StorySceneDef scene in script.Scenes)
                {
                    Assert.That(scene.Beats.Count, Is.GreaterThan(0), $"{script.Id}/{scene.Title}");
                }

                foreach (string flag in script.RequiredFlags)
                {
                    Assert.That(StoryFlagRegistry.IsKnown(flag), Is.True, $"{script.Id} req flag: {flag}");
                }

                foreach (string flag in script.CompletionFlags)
                {
                    Assert.That(StoryFlagRegistry.IsKnown(flag), Is.True, $"{script.Id} completion flag: {flag}");
                }
            }
        }

        [Test]
        public void Resolver_ExpandsThreeProtagonistRingWithoutUnresolvedTokens()
        {
            StoryScriptCatalog catalog = LoadCatalog();
            StoryScriptDef s01 = catalog.FindById("ch00_s01_cradle_awakening");
            Assert.That(s01, Is.Not.Null);

            var casts = new[]
            {
                new StoryCastContext("ye_chengxi", "luo_en", "yumori_sumiha"),
                new StoryCastContext("luo_en", "yumori_sumiha", "ye_chengxi"),
                new StoryCastContext("yumori_sumiha", "ye_chengxi", "luo_en"),
            };

            StoryBeatDef firstVariantBeat = null;
            foreach (StorySceneDef scene in s01.Scenes)
            {
                foreach (StoryBeatDef beat in scene.Beats)
                {
                    if (beat.Variants.Count == 3)
                    {
                        firstVariantBeat = beat;
                        break;
                    }
                }
                if (firstVariantBeat != null) break;
            }

            Assert.That(firstVariantBeat, Is.Not.Null);
            var distinct = new HashSet<string>(StringComparer.Ordinal);
            foreach (StoryCastContext cast in casts)
            {
                StoryResolvedLine line = StoryScriptResolver.ResolveBeat(firstVariantBeat, cast);
                Assert.That(line.Body, Is.Not.Empty);
                Assert.That(line.Body, Does.Not.Contain("{PROTAGONIST}"));
                Assert.That(line.Body, Does.Not.Contain("{FRIEND}"));
                Assert.That(line.Body, Does.Not.Contain("{RIVAL}"));
                Assert.That(line.Body, Does.Not.Contain("{COMPANION}"));
                distinct.Add(line.Body);
            }

            Assert.That(distinct.Count, Is.EqualTo(3), "All three ring assignments should produce distinct lines.");
        }

        [Test]
        public void AllNineBlackHoleBattlesAndTenTrials_ResolveByLegacyEvent()
        {
            StoryScriptCatalog catalog = LoadCatalog();
            string[] events =
            {
                BlackHoleMainStoryArcRules.EventLeader1Baiye,
                BlackHoleMainStoryArcRules.EventChairmanProbe1,
                BlackHoleMainStoryArcRules.EventLeader2Barba,
                BlackHoleMainStoryArcRules.EventLeader3Evelyn,
                BlackHoleMainStoryArcRules.EventLeader4Sara,
                BlackHoleMainStoryArcRules.EventChairmanProbe2,
                BlackHoleMainStoryArcRules.EventPalacePhase1,
                BlackHoleMainStoryArcRules.EventPalacePhase2,
                BlackHoleMainStoryArcRules.EventPalacePhase3Finale,
                "trial_metal", "trial_wood", "trial_water", "trial_fire", "trial_earth",
                "trial_wind", "trial_ice", "trial_thunder", "trial_light", "trial_shadow",
            };

            foreach (string ev in events)
            {
                Assert.That(catalog.FindByLegacyEvent(ev), Is.Not.Null, $"Missing script link for {ev}");
                Assert.That(StoryFlagRegistry.FlagsForLegacyEvent(ev).Count, Is.GreaterThan(0), $"Missing alias for {ev}");
            }
        }

        [Test]
        public void Progression_UnlocksPart1Part2SideAndEggScripts()
        {
            StoryScriptCatalog catalog = LoadCatalog();
            var flags = new HashSet<string>(StringComparer.Ordinal) { StoryFlags.NewGameStart };

            List<StoryScriptDef> start = StoryScriptProgression.EvaluateAvailable(catalog, flags);
            Assert.That(start.Exists(s => s.Id == "ch00_s01_cradle_awakening"), Is.True);

            flags.Add(StoryFlags.Ch01S01ShiomiArrived);
            Assert.That(StoryScriptProgression.EvaluateAvailable(catalog, flags).Exists(s => s.Id == "side_a_seafood_and_loom"), Is.True);

            flags.Add(StoryFlags.StoryPart1Cleared);
            Assert.That(StoryScriptProgression.EvaluateAvailable(catalog, flags).Exists(s => s.Id == "ch08_s01_world_after_veil"), Is.True);

            flags.Add(StoryFlags.Ch07S02Phase1Cleared);
            Assert.That(StoryScriptProgression.EvaluateAvailable(catalog, flags).Exists(s => s.Id == "egg_01_licuiyun_vs_baiye"), Is.True);
        }
    }
}
