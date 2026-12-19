using Cosmimera.Lobby;
using Cosmimera.Save;
using NUnit.Framework;

namespace Cosmimera.Bootstrap.Demo.Tests
{
    public sealed class StoryScriptRuntimeTests
    {
        [Test]
        public void RuntimeCatalog_Loads78ScriptsFromResources()
        {
            StoryScriptRuntime.ResetCacheForTests();
            StoryScriptCatalog catalog = StoryScriptRuntime.Catalog;
            Assert.That(catalog, Is.Not.Null);
            Assert.That(catalog.All.Count, Is.EqualTo(78));
            Assert.That(catalog.FindById("ch00_s01_cradle_awakening"), Is.Not.Null);
            Assert.That(catalog.FindById("ch11_s04_nox_memorial_exhibition"), Is.Not.Null);
        }

        [Test]
        public void StoryFlagLedger_AliasesBlackHoleBattleAndTrialEvents()
        {
            var save = new LobbySave();
            StoryFlagLedger.RecordEvent(save, BlackHoleMainStoryArcRules.EventLeader3Evelyn);
            Assert.That(StoryFlagLedger.Has(save, StoryFlags.Ch02S08EvelynDefeated), Is.True);
            Assert.That(StoryFlagLedger.Has(save, StoryFlags.KeyVeilCoords), Is.True);

            StoryFlagLedger.RecordEvent(save, "trial_thunder");
            Assert.That(StoryFlagLedger.Has(save, StoryFlags.Ch05S04TrialThunder), Is.True);
            Assert.That(StoryFlagLedger.Has(save, StoryFlags.ItemDawitBeacon), Is.True);
            Assert.That(StoryFlagLedger.Has(save, StoryFlags.FollowerDawitUnlocked), Is.True);
        }
    }
}
