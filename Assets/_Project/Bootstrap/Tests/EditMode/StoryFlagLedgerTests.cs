using Cosmimera.Bootstrap.Demo;
using Cosmimera.Core.Contracts;
using Cosmimera.Lobby;
using Cosmimera.Save;
using NUnit.Framework;

namespace Cosmimera.Bootstrap.Tests
{
    public sealed class StoryFlagLedgerTests
    {
        [Test]
        public void RecordEvent_WritesLegacyIdAndAliasedFlags()
        {
            var save = new LobbySave();
            Assert.That(StoryFlagLedger.RecordEvent(save, "main_armor_quest"), Is.True);
            Assert.That(save.HasStoryEvent("main_armor_quest"), Is.True);
            Assert.That(StoryFlagLedger.Has(save, StoryFlags.Ch04B2ArmorChainDone), Is.True);
            Assert.That(StoryFlagLedger.Has(save, StoryFlags.SysVesselConvertUnlocked), Is.True);
            Assert.That(StoryFlagLedger.RecordEvent(save, "main_armor_quest"), Is.False);
        }

        [Test]
        public void Flags_SurviveSaveRoundTripAsStoryEvents()
        {
            var save = new LobbySave();
            StoryFlagLedger.Set(save, StoryFlags.Ch00S01Awakened);
            Assert.That(save.CompletedStoryEventsSnapshot(), Does.Contain(StoryFlags.Ch00S01Awakened));
        }

        [Test]
        public void UnregisteredFlag_ViolatesContract()
        {
            var save = new LobbySave();
            Assert.Throws<ContractException>(() => StoryFlagLedger.Set(save, "flag_typo"));
            Assert.Throws<ContractException>(() => StoryFlagLedger.Has(save, "flag_typo"));
        }
    }
}
