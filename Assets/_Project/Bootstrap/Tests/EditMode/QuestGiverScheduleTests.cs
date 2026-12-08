using System.Collections.Generic;
using System.Linq;
using Cosmimera.Core.Contracts;
using Cosmimera.Lobby;
using Cosmimera.WorldGen;
using NUnit.Framework;
using Unity.Mathematics;

namespace Cosmimera.Bootstrap.Tests
{
    public sealed class QuestGiverScheduleTests
    {
        [Test]
        public void EveryGiverIsOutInAtLeastOnePhase_AndNoPhaseIsCrowded()
        {
            IReadOnlyList<SideQuestSpec> all = SideQuestCatalog.All;
            for (int s = 0; s < 9; s++)
            {
                var givers = all.Where(q => q.PreferredSettlementIndex == s).Select(q => q.GiverCharacterId).Distinct().ToList();
                int[] masks = QuestGiverSchedule.AssignMasks(givers, all);
                Assert.That(masks, Has.All.Not.EqualTo(0));
                foreach (DayPhase phase in new[] { DayPhase.Dawn, DayPhase.Day, DayPhase.Dusk, DayPhase.Night })
                {
                    int present = masks.Count(m => QuestGiverSchedule.IsPresent(m, phase));
                    Assert.LessOrEqual(present, QuestGiverSchedule.MaxPresentPerPhase,
                        $"settlement {s} phase {phase}");
                }
            }
        }

        [Test]
        public void StealthAndShadowTradesWorkAtNight_FarmersByMorning()
        {
            SideQuestSpec Find(string id) => SideQuestCatalog.All.First(q => q.Id == id);
            Assert.IsTrue(QuestGiverSchedule.IsPresent(QuestGiverSchedule.PhasesFor(Find("side_steal_item")), DayPhase.Night));
            Assert.IsTrue(QuestGiverSchedule.IsPresent(QuestGiverSchedule.PhasesFor(Find("side_harvest_crops")), DayPhase.Dawn));
            Assert.IsFalse(QuestGiverSchedule.IsPresent(QuestGiverSchedule.PhasesFor(Find("side_harvest_crops")), DayPhase.Night));
        }

        [Test]
        public void AssignMasks_SpillsOverflowGiversToLeastLoadedPhase()
        {
            // All 6 givers share a single-category quest (Dawn | Day), exceeding MaxPresentPerPhase (4).
            SideQuestSpec template = SideQuestCatalog.All[0];
            var givers = new List<string> { "g0", "g1", "g2", "g3", "g4", "g5" };
            var quests = givers.Select((g, i) => new SideQuestSpec(
                $"q_{i}", template.Utility, SideQuestCategory.Exploration, "Title", 1, false,
                "wood", g, "Giver", "Origin", "line_wood_test", 0, template.RequiredMinSize,
                "summary", "hint")).ToList();

            int[] masks = QuestGiverSchedule.AssignMasks(givers, quests);

            Assert.That(masks, Has.All.Not.EqualTo(0));
            foreach (DayPhase phase in new[] { DayPhase.Dawn, DayPhase.Day, DayPhase.Dusk, DayPhase.Night })
            {
                int present = masks.Count(m => QuestGiverSchedule.IsPresent(m, phase));
                Assert.LessOrEqual(present, QuestGiverSchedule.MaxPresentPerPhase, $"phase {phase}");
            }
        }

        [Test]
        public void AssignMasks_NullArguments_ThrowContractException()
        {
            Assert.Throws<ContractException>(() => QuestGiverSchedule.AssignMasks(null, SideQuestCatalog.All));
            Assert.Throws<ContractException>(() => QuestGiverSchedule.AssignMasks(new List<string>(), null));
        }

        [Test]
        public void SettlementNpcPlacement_ZeroPhaseMask_ThrowsContractException()
        {
            Assert.Throws<ContractException>(() => new SettlementNpcPlacement(
                0, SettlementNpcRole.QuestGuide, new float3(0f, 1f, 0f), new float3(0f, 0f, 1f),
                "quest_guide", "chr_quest_test", presentPhaseMask: 0));
            Assert.Throws<ContractException>(() => new SettlementNpcPlacement(
                0, SettlementNpcRole.QuestGuide, new float3(0f, 1f, 0f), new float3(0f, 0f, 1f),
                "quest_guide", "chr_quest_test", presentPhaseMask: 16));
        }
    }
}