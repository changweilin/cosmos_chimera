using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using Cosmimera.Planet;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.WorldGen.Tests
{
    public sealed class RoadCampNpcPlannerTests
    {
        private readonly List<Object> _created = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (Object o in _created)
            {
                Object.DestroyImmediate(o);
            }

            _created.Clear();
        }

        [Test]
        public void Generate_is_deterministic_and_places_road_and_camp_npcs()
        {
            var pool = new List<CreatureDef>();
            foreach (string line in new[] { "wood", "fire", "water" })
            {
                for (int stage = 0; stage < 3; stage++)
                {
                    var c = ScriptableObject.CreateInstance<CreatureDef>();
                    _created.Add(c);
                    c.SetId(line + "_" + stage);
                    Element e = line == "wood" ? Element.Wood : line == "fire" ? Element.Fire : Element.Water;
                    c.Set(line, (CreatureStage)stage, CreatureSizeClass.M, AiStyle.Charge, null, null, 0,
                        new List<EvolutionMaterial>(), new int[10], new List<ElementValue> { new ElementValue(e, 15) },
                        new CreatureStats(78, 25, 25, 25, 25, 25), null, null, "{}", false);
                    pool.Add(c);
                }
            }

            var type = ScriptableObject.CreateInstance<PlanetTypeDef>();
            _created.Add(type);
            type.SetId("verdant_planet");
            type.Set(new List<string> { "forest", "river_valley" }, new List<Element> { Element.Wood, Element.Water });

            var vocab = new RunPlanVocabulary(
                new[] { "ruins", "forest", "riverbank", "highland", "coast", "crater", "ice_shelf", "canyon" },
                new[] { "affix_frenzy", "affix_pack", "affix_fog", "affix_bounty" },
                new[] { "chain_a", "chain_b", "chain_c" });

            var planet = new PlanetConfig(640f, float3.zero);
            RunPlan plan = RunPlanner.Generate(planet, 4242UL, type, CreatureStage.Adult, pool, vocab, null);
            RunLayout layout = SettlementPlanner.Generate(planet, plan, null);
            RunPopulace populace = PopulacePlanner.Generate(planet, plan, layout, default, null);

            RunRoadCampNpcs a = RoadCampNpcPlanner.Generate(planet, plan, layout, populace);
            RunRoadCampNpcs b = RoadCampNpcPlanner.Generate(planet, plan, layout, populace);

            Assert.That(a.DeterministicHash, Is.EqualTo(b.DeterministicHash));
            Assert.That(a.Camps.Count, Is.GreaterThanOrEqualTo(1));
            Assert.That(a.Npcs.Count, Is.EqualTo(b.Npcs.Count));
            Assert.That(a.Npcs.Count, Is.GreaterThanOrEqualTo(2));

            bool hasRoad = false;
            bool hasCampMerchant = false;
            bool hasCampHealer = false;
            for (int i = 0; i < a.Npcs.Count; i++)
            {
                RoadCampNpc npc = a.Npcs[i];
                if (npc.Kind == RoadCampNpcKind.RoadTraveler) hasRoad = true;
                if (npc.Kind == RoadCampNpcKind.CampMerchant) hasCampMerchant = true;
                if (npc.Kind == RoadCampNpcKind.CampHealer) hasCampHealer = true;

                a.SamplePose(i, 0, out float3 dir0, out float3 face0);
                a.SamplePose(i, 15_000, out float3 dir1, out float3 face1);
                Assert.That(math.length(dir0), Is.EqualTo(1f).Within(1e-3f));
                Assert.That(math.length(dir1), Is.EqualTo(1f).Within(1e-3f));
                Assert.That(math.abs(math.dot(dir1, face1)), Is.LessThan(1e-3f));
                if (npc.Kind == RoadCampNpcKind.RoadTraveler && npc.Waypoints.Count >= 2)
                {
                    Assert.That(math.distance(dir0, dir1), Is.GreaterThan(1e-4f));
                }
            }

            Assert.That(hasRoad, Is.True);
            Assert.That(hasCampMerchant, Is.True);
            Assert.That(hasCampHealer, Is.True);

            a.TriggerFlee(0, 1000);
            Assert.That(a.IsFleeing(0, 1000), Is.True);
            Assert.That(a.IsFleeing(0, 1000 + RunPopulace.FleeDurationMs), Is.False);

            Assert.Throws<ContractException>(() => a.SamplePose(-1, 0, out _, out _));
            Assert.Throws<ContractException>(() => a.SamplePose(0, -1, out _, out _));
        }
    }
}
