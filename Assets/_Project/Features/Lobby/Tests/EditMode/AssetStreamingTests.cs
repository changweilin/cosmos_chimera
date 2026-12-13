using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Lobby;
using NUnit.Framework;

namespace Cosmimera.Lobby.Tests
{
    public sealed class AssetStreamingTests
    {
        [Test]
        public void BudgetFor_SteamDeckIsMoreConservativeThanDesktop()
        {
            AssetResidencyBudget deck = AssetResidencyBudget.For(PerformancePreset.SteamDeck800p);
            AssetResidencyBudget desktop = AssetResidencyBudget.For(PerformancePreset.Desktop60);
            AssetResidencyBudget low = AssetResidencyBudget.For(PerformancePreset.LowSpec);

            Assert.Less(deck.MaxCreatureModels, desktop.MaxCreatureModels);
            Assert.Less(deck.SoftMemoryBudgetBytes, desktop.SoftMemoryBudgetBytes);
            Assert.Less(low.MaxCreatureModels, deck.MaxCreatureModels);
            Assert.Less(low.SoftMemoryBudgetBytes, deck.SoftMemoryBudgetBytes);
        }

        [Test]
        public void BudgetConstructor_RejectsInvalidCaps()
        {
            Assert.Throws<ContractException>(() =>
                new AssetResidencyBudget(0, 10, 10, 4, 10, 128L * 1024 * 1024));
            Assert.Throws<ContractException>(() =>
                new AssetResidencyBudget(10, 10, 10, 4, 10, 16L * 1024 * 1024));
        }

        [Test]
        public void EvictOverBudget_EvictsLruUnpinnedZeroRefEntriesFirst()
        {
            var budget = new AssetResidencyBudget(2, 4, 4, 2, 4, 128L * 1024 * 1024);
            var tracker = new AssetResidencyTracker(budget);

            tracker.Acquire(StreamAssetDomain.CreatureModel, "line_a", 10_000_000, pinned: true);
            tracker.Release(StreamAssetDomain.CreatureModel, "line_a");

            tracker.Acquire(StreamAssetDomain.CreatureModel, "line_b", 10_000_000);
            tracker.Release(StreamAssetDomain.CreatureModel, "line_b");

            tracker.Acquire(StreamAssetDomain.CreatureModel, "line_c", 10_000_000);
            tracker.Release(StreamAssetDomain.CreatureModel, "line_c");

            var evicted = new List<string>();
            int count = tracker.EvictOverBudget(StreamAssetDomain.CreatureModel, evicted);

            Assert.AreEqual(1, count);
            CollectionAssert.AreEqual(new[] { "line_b" }, evicted);
            Assert.IsTrue(tracker.IsResident(StreamAssetDomain.CreatureModel, "line_a"));
            Assert.IsFalse(tracker.IsResident(StreamAssetDomain.CreatureModel, "line_b"));
            Assert.IsTrue(tracker.IsResident(StreamAssetDomain.CreatureModel, "line_c"));
            Assert.AreEqual(20_000_000, tracker.TotalEstimatedBytes);
        }

        [Test]
        public void EvictOverBudget_RespectsActiveRefCount()
        {
            var budget = new AssetResidencyBudget(1, 4, 4, 2, 4, 128L * 1024 * 1024);
            var tracker = new AssetResidencyTracker(budget);

            tracker.Acquire(StreamAssetDomain.CreatureModel, "in_use", 10_000_000);
            tracker.Acquire(StreamAssetDomain.CreatureModel, "cached", 10_000_000);
            tracker.Release(StreamAssetDomain.CreatureModel, "cached");

            var evicted = new List<string>();
            int count = tracker.EvictOverBudget(StreamAssetDomain.CreatureModel, evicted);

            Assert.AreEqual(1, count);
            CollectionAssert.AreEqual(new[] { "cached" }, evicted);
            Assert.IsTrue(tracker.IsResident(StreamAssetDomain.CreatureModel, "in_use"));
        }

        [Test]
        public void SyncDomainPinsAndEvictAllUnused_KeepsOnlyActiveParty()
        {
            var tracker = new AssetResidencyTracker(AssetResidencyBudget.For(PerformancePreset.SteamDeck800p));
            tracker.Acquire(StreamAssetDomain.CreatureModel, "starter_sun", 5_000_000, pinned: true);
            tracker.Release(StreamAssetDomain.CreatureModel, "starter_sun");
            tracker.Acquire(StreamAssetDomain.CreatureModel, "old_wild", 5_000_000, pinned: true);
            tracker.Release(StreamAssetDomain.CreatureModel, "old_wild");

            tracker.SyncDomainPins(StreamAssetDomain.CreatureModel, new HashSet<string> { "starter_sun" });

            var evicted = new List<(StreamAssetDomain, string)>();
            int count = tracker.EvictAllUnused(evicted);

            Assert.AreEqual(1, count);
            Assert.AreEqual((StreamAssetDomain.CreatureModel, "old_wild"), evicted[0]);
            Assert.IsTrue(tracker.IsResident(StreamAssetDomain.CreatureModel, "starter_sun"));
            Assert.AreEqual(5_000_000, tracker.TotalEstimatedBytes);
        }

        [Test]
        public void ShaderWarmupPolicy_StripsUnusedKeywordsAndKeepsGameplayKeywords()
        {
            Assert.IsTrue(ShaderWarmupPolicy.ShouldStripKeyword("LIGHTMAP_ON"));
            Assert.IsTrue(ShaderWarmupPolicy.ShouldStripKeyword("FOG_EXP2"));
            Assert.IsTrue(ShaderWarmupPolicy.ShouldStripKeyword("DEBUG_DISPLAY"));
            Assert.IsFalse(ShaderWarmupPolicy.ShouldStripKeyword("_MAIN_LIGHT_SHADOWS"));
            Assert.IsFalse(ShaderWarmupPolicy.ShouldStripKeyword(""));
            Assert.IsFalse(ShaderWarmupPolicy.ShouldStripKeyword(null));
            Assert.GreaterOrEqual(ShaderWarmupPolicy.CoreShaderNames.Length, 6);
        }
    }
}
