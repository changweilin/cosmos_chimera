using System.Collections.Generic;
using System.Linq;
using Cosmimera.Lobby;
using NUnit.Framework;
using Unity.Mathematics;

namespace Cosmimera.Bootstrap.Tests
{
    public sealed class QuestGiverNpcTests
    {
        [Test]
        public void EveryGiverGetsExactlyOneNpcAtItsHub()
        {
            var centers = new List<float3>();
            for (int i = 0; i < 9; i++)
            {
                centers.Add(math.normalize(new float3(math.cos(i), math.sin(i), 0.3f * i - 1f)));
            }

            List<SettlementNpcPlacement> placed = MainWorldNpcRules.BuildQuestGiverNpcs(centers, 1000f, 7UL);
            string[] expected = SideQuestCatalog.All.Select(q => q.GiverCharacterId).Distinct().ToArray();
            CollectionAssert.AreEquivalent(expected, placed.Select(p => p.GiverCharacterId).ToArray());
            foreach (SettlementNpcPlacement p in placed)
            {
                Assert.AreEqual(SettlementNpcRole.QuestGuide, p.Role);
                Assert.IsTrue(SideQuestCatalog.All.Any(q => q.GiverCharacterId == p.GiverCharacterId
                    && q.PreferredSettlementIndex == p.SettlementIndex));
            }
        }
    }
}