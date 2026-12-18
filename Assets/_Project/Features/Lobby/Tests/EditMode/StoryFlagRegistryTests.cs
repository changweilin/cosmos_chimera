using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Cosmimera.Core.Contracts;
using NUnit.Framework;
using UnityEngine;

namespace Cosmimera.Lobby.Tests
{
    public sealed class StoryFlagRegistryTests
    {
        private const string Sample =
            "* {FRIEND}（語氣輕快，朝草坡招手）：「共用句」\n" +
            "  * [葉澄汐差分]（壓住帽緣）：「甲」\n" +
            "  * [洛恩差分]（扶耳機）：「乙」\n" +
            "  * [雨森澄羽差分]（攏寬袖）：「丙」\n";

        [Test]
        public void All_HasNoDuplicatesAndValidIds()
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (string id in StoryFlags.All)
            {
                Assert.That(seen.Add(id), Is.True, id);
                Assert.That(id.Length, Is.LessThanOrEqualTo(64), id);
                Assert.That(Regex.IsMatch(id, @"\A[a-z][a-z0-9]*(_[a-z0-9]+)*\z"), Is.True, id);
            }
        }

        [Test]
        public void All_MatchesRegistryDocument()
        {
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "docs", "story", "STORY_FLAG_REGISTRY.md"));
            if (!File.Exists(path))
            {
                Assert.Ignore("registry doc not found");
            }

            string text = File.ReadAllText(path).Replace("\\_", "_");
            var doc = new HashSet<string>(StringComparer.Ordinal);
            foreach (Match m in Regex.Matches(text,
                         @"\b(flag_[a-z0-9_]+|story_part1_cleared|homestead_slot_\d_unlocked|new_game_start)\b"))
            {
                doc.Add(m.Value);
            }

            Assert.That(StoryFlags.All, Is.EquivalentTo(doc));
        }

        [Test]
        public void LegacyAliases_AreRegisteredFlags()
        {
            foreach (string ev in new[]
                     {
                         "main_food_quest", "main_migratory_return", "main_weapon_quest", "main_armor_quest",
                         "cradle_friend_duel", "rival_finale", "polar_mythic_thunder", "polar_mythic_shadow",
                         "mythic_art_of_war",
                     })
            {
                var flags = StoryFlagRegistry.FlagsForLegacyEvent(ev);
                Assert.That(flags.Count, Is.GreaterThan(0), ev);
                foreach (string f in flags)
                {
                    Assert.That(StoryFlagRegistry.IsKnown(f), Is.True, f);
                }
            }

            Assert.That(StoryFlagRegistry.FlagsForLegacyEvent("unknown_event"), Is.Empty);
        }

        [Test]
        public void RegistryEnum_RoundTrips()
        {
            foreach (string ring in new[] { "ye_chengxi", "luo_en", "yumori_sumiha" })
            {
                Assert.That(StoryFlagRegistry.FromRegistryEnum(StoryFlagRegistry.ToRegistryEnum(ring)), Is.EqualTo(ring));
            }

            Assert.Throws<ContractException>(() => StoryFlagRegistry.ToRegistryEnum("nobody"));
        }

        [Test]
        public void Parse_ResolvesVariantBySlotOccupant()
        {
            var blocks = ProtagonistVariantScript.Parse(Sample);
            Assert.That(blocks.Count, Is.EqualTo(1));
            Assert.That(blocks[0].Slot, Is.EqualTo(VariantSlot.Friend));
            Assert.That(blocks[0].Shared, Is.EqualTo("共用句"));
            Assert.That(ProtagonistVariantScript.Resolve(blocks[0], "ye_chengxi", "luo_en", "yumori_sumiha"), Is.EqualTo("乙"));
            Assert.That(ProtagonistVariantScript.Resolve(blocks[0], "luo_en", "yumori_sumiha", "ye_chengxi"), Is.EqualTo("丙"));
        }

        [Test]
        public void Parse_RejectsRetiredSyntaxAndBadOrder()
        {
            Assert.Throws<FormatException>(() => ProtagonistVariantScript.Parse("* [若 {FRIEND} 為葉澄汐]：「x」"));
            Assert.Throws<FormatException>(() => ProtagonistVariantScript.Parse("* 葉澄汐：「x」"));
            Assert.Throws<FormatException>(() => ProtagonistVariantScript.Parse("  * [洛恩差分]：「x」"));
            Assert.Throws<FormatException>(() => ProtagonistVariantScript.Parse(
                "* {RIVAL}\n  * [洛恩差分]：「x」\n  * [葉澄汐差分]：「y」"));
        }

        [Test]
        public void Resolve_MissingVariantThrows()
        {
            var blocks = ProtagonistVariantScript.Parse("* {PROTAGONIST}\n  * [葉澄汐差分]：「x」");
            Assert.Throws<FormatException>(() => ProtagonistVariantScript.Resolve(blocks[0], "luo_en", "yumori_sumiha", "ye_chengxi"));
        }
    }
}
