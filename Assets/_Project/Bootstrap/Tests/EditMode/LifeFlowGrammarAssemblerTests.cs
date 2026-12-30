using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Cosmimera.Bootstrap.Demo;

namespace Cosmimera.Bootstrap.Tests
{
    public sealed class LifeFlowGrammarAssemblerTests
    {
        private readonly List<UnityEngine.Object> _tracked = new List<UnityEngine.Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = _tracked.Count - 1; i >= 0; i--)
            {
                if (_tracked[i] != null)
                    UnityEngine.Object.DestroyImmediate(_tracked[i]);
            }
            _tracked.Clear();
        }

        [Test]
        public void SeasonalFlockPlan_matches_Groups_v2_composition_and_determinism()
        {
            var spring = LifeFlowGrammarAssembler.ComputeSeasonalFlockPlan(0, 0, false, 42);
            var summer = LifeFlowGrammarAssembler.ComputeSeasonalFlockPlan(0, 1, false, 42);
            var autumn = LifeFlowGrammarAssembler.ComputeSeasonalFlockPlan(0, 2, false, 42);
            var winter = LifeFlowGrammarAssembler.ComputeSeasonalFlockPlan(0, 3, false, 42);

            Assert.AreEqual(5, spring.TotalCount);
            Assert.AreEqual(3, spring.FlyingCount);
            Assert.AreEqual(6, summer.TotalCount);
            Assert.AreEqual(4, summer.FlyingCount);
            Assert.AreEqual(5, autumn.TotalCount);
            Assert.AreEqual(3, winter.TotalCount);
            Assert.AreEqual(1, winter.FlyingCount);

            var springRepeat = LifeFlowGrammarAssembler.ComputeSeasonalFlockPlan(0, 0, false, 42);
            Assert.AreEqual(spring.DeterministicSeed, springRepeat.DeterministicSeed);
        }

        [Test]
        public void C07_BlackHole_specialist_zero_light_and_vertex_budget_guards_hold()
        {
            Assert.IsFalse(LifeFlowGrammarAssembler.IsCompliantBlackHoleSpecialistElement(40, LifeFlowGrammarAssembler.LightElementIndex));
            Assert.IsFalse(LifeFlowGrammarAssembler.IsCompliantBlackHoleSpecialistElement(49, 2, LifeFlowGrammarAssembler.LightElementIndex));
            Assert.IsTrue(LifeFlowGrammarAssembler.IsCompliantBlackHoleSpecialistElement(45, 7, 9));
            Assert.IsTrue(LifeFlowGrammarAssembler.IsCompliantBlackHoleSpecialistElement(10, LifeFlowGrammarAssembler.LightElementIndex));

            Assert.IsTrue(LifeFlowGrammarAssembler.IsWithinProceduralNpcVertexBudget(29999));
            Assert.IsFalse(LifeFlowGrammarAssembler.IsWithinProceduralNpcVertexBudget(30000));
        }

        [Test]
        public void FormatLifeFlowRecipeKey_formats_dish_and_prep_keys()
        {
            Assert.AreEqual("lf_v5_0752", LifeFlowGrammarAssembler.FormatLifeFlowRecipeKey(7, 5, 2, false));
            Assert.AreEqual("lf_v5prep_1403", LifeFlowGrammarAssembler.FormatLifeFlowRecipeKey(14, 0, 3, true));
        }

        [Test]
        public void TryPlaceLifeFlowStation_returns_false_cleanly_when_provider_is_null()
        {
            var host = new GameObject("LifeFlowHost");
            _tracked.Add(host);

            Assert.IsFalse(LifeFlowGrammarAssembler.TryPlaceLifeFlowStation(null, "lf_v5_0752", "verdant_planet", "DieselIron", Vector3.zero, 0f, host.transform, out var root));
            Assert.IsNull(root);
        }
    }
}
