// ============================================================================
// SM-09 Patch — NUnit EditMode Tests for Deterministic Conditional NPC Dialogue Selector
// Target: Assets/_Project/Bootstrap/Tests/EditMode/NpcDialogueSelectorTests.cs
// Zero UnityEngine dependencies.
// ============================================================================
using System.Collections.Generic;
using Cosmimera.WorldGen;
using NUnit.Framework;

namespace Cosmimera.WorldGen.Tests
{
    [TestFixture]
    public sealed class NpcDialogueSelectorTests
    {
        [Test]
        public void SelectTextKey_PrefersMostSpecificConditionAndIsDeterministicForSeed()
        {
            var corpus = new List<NpcDialogueEntry>
            {
                new NpcDialogueEntry("generic", "settlement_7", "key.generic"),
                new NpcDialogueEntry("night_starborn", "settlement_7", "key.starborn.night",
                    raceId: "starborn", timeOfDay: "night"),
            };

            var ctx = new NpcDialogueContext("settlement_7", raceId: "starborn", timeOfDay: "night");
            string a = NpcDialogueSelector.SelectTextKey(corpus, ctx, seed: 777u, turnIndex: 0);
            string b = NpcDialogueSelector.SelectTextKey(corpus, ctx, seed: 777u, turnIndex: 0);
            Assert.AreEqual("key.starborn.night", a);
            Assert.AreEqual(a, b);
        }

        [Test]
        public void SelectTextKey_RotatesWithoutImmediateRepeats()
        {
            var corpus = new List<NpcDialogueEntry>
            {
                new NpcDialogueEntry("l1", "settlement_1", "key.1"),
                new NpcDialogueEntry("l2", "settlement_1", "key.2"),
                new NpcDialogueEntry("l3", "settlement_1", "key.3"),
            };
            var ctx = new NpcDialogueContext("settlement_1");
            var recent = new List<string>();
            var seen = new HashSet<string>();

            for (int i = 0; i < 3; i++)
            {
                seen.Add(NpcDialogueSelector.SelectTextKey(corpus, ctx, seed: 42u, turnIndex: i, recentIds: recent));
            }
            Assert.AreEqual(3, seen.Count);
        }

        [Test]
        public void SelectTextKey_ReturnsSafeFallbackWhenNoMatch()
        {
            var corpus = new List<NpcDialogueEntry>
            {
                new NpcDialogueEntry("only_s1", "settlement_1", "key.s1", minAffinity: 5),
            };
            var ctx = new NpcDialogueContext("settlement_9", affinityTier: 0);
            string key = NpcDialogueSelector.SelectTextKey(corpus, ctx, seed: 1u, turnIndex: 0);
            Assert.AreEqual(NpcDialogueSelector.DefaultFallbackKey, key);
        }

        [Test]
        public void SelectFollowerCoopLine_RequiresFriendCodexAndSelectsDeterministically()
        {
            var corpus = new[]
            {
                new NpcDialogueEntry("flw_01", "follower_2v2", "npc.follower.chengxi.native", "chr_yeh_chengxi", "NativeCharacterLoadout", "any", "any", "post_friend_codex", 0),
                new NpcDialogueEntry("flw_02", "follower_2v2", "npc.follower.chengxi.custom", "chr_yeh_chengxi", "PlayerCustomLoadout", "any", "any", "post_friend_codex", 0),
            };

            // Locked before Friend Codex
            var locked = NpcDialogueSelector.SelectFollowerCoopLine(corpus, "chr_yeh_chengxi", false, "NativeCharacterLoadout", 42u);
            Assert.IsNull(locked);

            // Unlocked after Friend Codex -> deterministic match
            var nativeLine = NpcDialogueSelector.SelectFollowerCoopLine(corpus, "chr_yeh_chengxi", true, "NativeCharacterLoadout", 42u);
            var customLine = NpcDialogueSelector.SelectFollowerCoopLine(corpus, "chr_yeh_chengxi", true, "PlayerCustomLoadout", 42u);
            Assert.IsNotNull(nativeLine);
            Assert.IsNotNull(customLine);
            Assert.AreEqual("npc.follower.chengxi.native", nativeLine.TextKey);
            Assert.AreEqual("npc.follower.chengxi.custom", customLine.TextKey);
        }
    }
}
