using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Cosmimera.Creatures;
using Cosmimera.GameData;
using NUnit.Framework;

namespace Cosmimera.Food.Tests
{
    public class FoodGatheringTests
    {
        private FoodCatalog _catalog;

        [SetUp]
        public void SetUp()
        {
            _catalog = FoodCatalog.CreateDefault();
        }

        private static TeamUtilityModifiers AllGatheringSkills()
        {
            var utilities = new HashSet<FieldUtility>
            {
                FieldUtility.HuntGround,
                FieldUtility.HuntSky,
                FieldUtility.SetTrap,
                FieldUtility.Fishing,
                FieldUtility.CastNet,
                FieldUtility.ForageBerries,
                FieldUtility.HarvestCrops,
                FieldUtility.ProduceMilk,
            };
            return FieldUtilityRules.ComputeTeamModifiers(utilities);
        }

        [Test]
        public void TryGather_SucceedsForAllSevenImmediateAcquisitionMethods()
        {
            TeamUtilityModifiers mods = AllGatheringSkills();
            var ctx = new GatheringContext(mods, onGround: true, hasOpenSky: true, nearWater: true, hasFoliage: true, hasFarmland: true);
            var inv = new FoodInventory();
            var rng = new Pcg32(42UL, 1UL);
            var yields = new List<GatheredStack>();

            var methods = new[]
            {
                FoodAcquisitionMethod.HuntGround,
                FoodAcquisitionMethod.HuntSky,
                FoodAcquisitionMethod.Fishing,
                FoodAcquisitionMethod.CastNet,
                FoodAcquisitionMethod.ForageBerries,
                FoodAcquisitionMethod.HarvestCrops,
                FoodAcquisitionMethod.ProduceMilk,
            };

            foreach (FoodAcquisitionMethod method in methods)
            {
                GatheringRefusalReason res = FoodGatheringRules.TryGather(method, ctx, _catalog, inv, ref rng, yields);
                Assert.AreEqual(GatheringRefusalReason.None, res, $"Expected success for {method}");
                Assert.IsTrue(yields.Count >= 1, $"Expected yields for {method}");
                foreach (GatheredStack stack in yields)
                {
                    Assert.AreEqual(method, stack.Ingredient.Source);
                    Assert.GreaterOrEqual(inv.CountIngredient(stack.Ingredient.Id), stack.Quantity);
                }
            }
        }

        // REQ: planet-world.md#作物田 (Q-W70/Q-W71).
        [Test]
        public void TryHarvestField_yields_only_the_field_crop_with_the_right_skill_and_method()
        {
            Assert.IsTrue(_catalog.TryGetIngredient("ing_orchard_apple", out IngredientSpec apple));
            var ctx = new GatheringContext(AllGatheringSkills(), true, true, false, false, true);
            var inv = new FoodInventory();
            var rng = new Pcg32(3UL, 3UL);
            var yields = new List<GatheredStack>();
            Assert.AreEqual(GatheringRefusalReason.None, FoodGatheringRules.TryHarvestField(FoodAcquisitionMethod.HarvestCrops,
                true, apple, ctx, inv, ref rng, yields));
            Assert.AreEqual(2, yields.Count);
            int total = 0;
            foreach (GatheredStack y in yields)
            {
                Assert.AreSame(apple, y.Ingredient);
                Assert.That(y.Quantity, Is.InRange(1, 2));
                total += y.Quantity;
            }

            Assert.AreEqual(total, inv.CountIngredient("ing_orchard_apple"));
            Assert.AreEqual(GatheringRefusalReason.None, FoodGatheringRules.TryHarvestField(FoodAcquisitionMethod.ForageBerries,
                true, apple, ctx, inv, ref rng, yields), "orchard fruit may be foraged");
            Assert.AreEqual(GatheringRefusalReason.InvalidEnvironment, FoodGatheringRules.TryHarvestField(
                FoodAcquisitionMethod.ForageBerries, false, apple, ctx, inv, ref rng, yields), "a grassland crop is not foraged");
            Assert.AreEqual(0, yields.Count);
            Assert.AreEqual(GatheringRefusalReason.NoPoolAvailable, FoodGatheringRules.TryHarvestField(
                FoodAcquisitionMethod.HarvestCrops, false, null, ctx, inv, ref rng, yields), "tobacco and camphor give no Food");

            var berriesOnly = new GatheringContext(FieldUtilityRules.ComputeTeamModifiers(new HashSet<FieldUtility> { FieldUtility.ForageBerries }),
                true, true, false, false, true);
            int before = inv.CountIngredient("ing_orchard_apple");
            Assert.AreEqual(GatheringRefusalReason.MissingSkill, FoodGatheringRules.TryHarvestField(FoodAcquisitionMethod.HarvestCrops,
                true, apple, berriesOnly, inv, ref rng, yields));
            Assert.AreEqual(before, inv.CountIngredient("ing_orchard_apple"));
            Assert.Throws<ContractException>(() => FoodGatheringRules.TryHarvestField(FoodAcquisitionMethod.HarvestCrops, true, apple,
                ctx, null, ref rng, yields));
        }

        // REQ: planet-world.md#作物田 (Q-W72).
        [Test]
        public void TryHarvestField_on_a_wild_field_adds_one_wild_crop_roll_by_harvest_crops_only()
        {
            Assert.IsTrue(_catalog.TryGetIngredient("ing_orchard_apple", out IngredientSpec apple));
            Assert.IsTrue(_catalog.TryGetIngredient("ing_golden_oilseed", out IngredientSpec oilseed));
            Assert.IsTrue(_catalog.TryGetIngredient("ing_wild_root", out IngredientSpec root));
            var pool = new[] { oilseed, root };
            var ctx = new GatheringContext(AllGatheringSkills(), true, true, false, false, true);
            var inv = new FoodInventory();
            var rng = new Pcg32(5UL, 5UL);
            var yields = new List<GatheredStack>();
            var seen = new HashSet<string>();
            for (int i = 0; i < 40; i++)
            {
                Assert.AreEqual(GatheringRefusalReason.None, FoodGatheringRules.TryHarvestField(FoodAcquisitionMethod.HarvestCrops,
                    true, apple, ctx, inv, ref rng, yields, pool));
                Assert.AreEqual(3, yields.Count, "two crop rolls, then one wild roll");
                Assert.AreSame(apple, yields[0].Ingredient);
                Assert.AreSame(apple, yields[1].Ingredient);
                Assert.That(System.Array.IndexOf(pool, yields[2].Ingredient), Is.GreaterThanOrEqualTo(0));
                Assert.That(yields[2].Quantity, Is.InRange(1, 2));
                seen.Add(yields[2].Ingredient.Id);
            }

            Assert.AreEqual(2, seen.Count, "every wild crop can come up");

            Assert.AreEqual(GatheringRefusalReason.None, FoodGatheringRules.TryHarvestField(FoodAcquisitionMethod.ForageBerries,
                true, apple, ctx, inv, ref rng, yields, pool));
            Assert.AreEqual(2, yields.Count, "foraging an orchard reaps no wild crop");

            Assert.AreEqual(GatheringRefusalReason.None, FoodGatheringRules.TryHarvestField(FoodAcquisitionMethod.HarvestCrops,
                false, null, ctx, inv, ref rng, yields, pool), "a wild tobacco field still gives its wild crop");
            Assert.AreEqual(1, yields.Count);
            Assert.AreEqual(GatheringRefusalReason.NoPoolAvailable, FoodGatheringRules.TryHarvestField(
                FoodAcquisitionMethod.ForageBerries, true, null, ctx, inv, ref rng, yields, pool));

            Assert.Throws<ContractException>(() => FoodGatheringRules.TryHarvestField(FoodAcquisitionMethod.HarvestCrops, true, apple,
                ctx, inv, ref rng, yields, new IngredientSpec[0]));
            Assert.Throws<ContractException>(() => FoodGatheringRules.TryHarvestField(FoodAcquisitionMethod.HarvestCrops, true, apple,
                ctx, inv, ref rng, yields, new IngredientSpec[] { null }));
        }

        [Test]
        public void Every_crop_ingredient_is_a_harvest_crops_raw_ingredient()
        {
            foreach (string id in new[] { "ing_paddy_rice", "ing_sun_wheat", "ing_cane_sugar", "ing_field_maize", "ing_tea_leaf",
                         "ing_cacao_bean", "ing_coffee_bean", "ing_vine_grape", "ing_orchard_apple", "ing_olive" })
            {
                Assert.IsTrue(_catalog.TryGetIngredient(id, out IngredientSpec spec), id);
                Assert.AreEqual(FoodAcquisitionMethod.HarvestCrops, spec.Source, id);
            }
        }

        [Test]
        public void ForageFungi_NeedsSkillAndFoliage()
        {
            TeamUtilityModifiers fungi = FieldUtilityRules.ComputeTeamModifiers(new HashSet<FieldUtility> { FieldUtility.ForageFungi });
            var shade = new GatheringContext(fungi, onGround: true, hasOpenSky: true, nearWater: false, hasFoliage: true, hasFarmland: false);
            var open = new GatheringContext(fungi, onGround: true, hasOpenSky: true, nearWater: false, hasFoliage: false, hasFarmland: false);
            var unskilled = new GatheringContext(AllGatheringSkills(), onGround: true, hasOpenSky: true, nearWater: false, hasFoliage: true, hasFarmland: false);
            var inv = new FoodInventory();
            var rng = new Pcg32(7UL, 1UL);
            var yields = new List<GatheredStack>();

            Assert.AreEqual(GatheringRefusalReason.MissingSkill, FoodGatheringRules.CanGather(FoodAcquisitionMethod.ForageFungi, unskilled));
            Assert.AreEqual(GatheringRefusalReason.InvalidEnvironment, FoodGatheringRules.CanGather(FoodAcquisitionMethod.ForageFungi, open));
            Assert.AreEqual(GatheringRefusalReason.None, FoodGatheringRules.TryGather(FoodAcquisitionMethod.ForageFungi, shade, _catalog, inv, ref rng, yields));
            Assert.IsTrue(yields.Count >= 1);
            foreach (GatheredStack stack in yields) Assert.AreEqual(IngredientCategory.Fungi, stack.Ingredient.Category);
        }

        [Test]
        public void TryGather_RefusesWhenSkillOrEnvironmentMissing()
        {
            TeamUtilityModifiers emptyMods = FieldUtilityRules.ComputeTeamModifiers(new HashSet<FieldUtility>());
            var noSkillCtx = new GatheringContext(emptyMods, onGround: true, hasOpenSky: true, nearWater: true, hasFoliage: true, hasFarmland: true);
            var inv = new FoodInventory();
            var rng = new Pcg32(1UL, 1UL);
            var yields = new List<GatheredStack>();

            Assert.AreEqual(GatheringRefusalReason.MissingSkill, FoodGatheringRules.TryGather(FoodAcquisitionMethod.HuntGround, noSkillCtx, _catalog, inv, ref rng, yields));
            Assert.IsEmpty(yields);

            TeamUtilityModifiers allSkills = AllGatheringSkills();
            var wrongEnvCtx = new GatheringContext(allSkills, onGround: false, hasOpenSky: false, nearWater: false, hasFoliage: false, hasFarmland: false);

            Assert.AreEqual(GatheringRefusalReason.InvalidEnvironment, FoodGatheringRules.TryGather(FoodAcquisitionMethod.HuntGround, wrongEnvCtx, _catalog, inv, ref rng, yields));
            Assert.AreEqual(GatheringRefusalReason.InvalidEnvironment, FoodGatheringRules.TryGather(FoodAcquisitionMethod.HuntSky, wrongEnvCtx, _catalog, inv, ref rng, yields));
            Assert.AreEqual(GatheringRefusalReason.InvalidEnvironment, FoodGatheringRules.TryGather(FoodAcquisitionMethod.Fishing, wrongEnvCtx, _catalog, inv, ref rng, yields));
            Assert.AreEqual(GatheringRefusalReason.InvalidEnvironment, FoodGatheringRules.TryGather(FoodAcquisitionMethod.CastNet, wrongEnvCtx, _catalog, inv, ref rng, yields));
            Assert.AreEqual(GatheringRefusalReason.InvalidEnvironment, FoodGatheringRules.TryGather(FoodAcquisitionMethod.ForageBerries, wrongEnvCtx, _catalog, inv, ref rng, yields));
            Assert.AreEqual(GatheringRefusalReason.InvalidEnvironment, FoodGatheringRules.TryGather(FoodAcquisitionMethod.HarvestCrops, wrongEnvCtx, _catalog, inv, ref rng, yields));
            // ProduceMilk does not depend on terrain flags
            Assert.AreEqual(GatheringRefusalReason.None, FoodGatheringRules.TryGather(FoodAcquisitionMethod.ProduceMilk, wrongEnvCtx, _catalog, inv, ref rng, yields));
        }

        [Test]
        public void TrapManager_PlacesAndCollectsDeterministicYieldsAfterDuration()
        {
            TeamUtilityModifiers mods = AllGatheringSkills();
            var ctx = new GatheringContext(mods, onGround: true, hasOpenSky: true, nearWater: false, hasFoliage: false, hasFarmland: false);
            var manager = new TrapManager();
            var inv = new FoodInventory();
            var rng = new Pcg32(99UL, 1UL);
            var collected = new List<GatheredStack>();

            Assert.AreEqual(GatheringRefusalReason.None, manager.TryPlaceTrap(ctx, 1000, out TrapState t1));
            Assert.AreEqual(GatheringRefusalReason.None, manager.TryPlaceTrap(ctx, 2000, out TrapState t2));
            Assert.AreEqual(GatheringRefusalReason.None, manager.TryPlaceTrap(ctx, 3000, out _));
            Assert.AreEqual(GatheringRefusalReason.TrapLimitReached, manager.TryPlaceTrap(ctx, 4000, out _));
            Assert.AreEqual(TrapManager.MaxActiveTraps, manager.ActiveTraps.Count);

            // Not ready yet at 10_000 ms
            Assert.AreEqual(0, manager.CollectReadyTraps(_catalog, inv, 10_000, ref rng, collected));
            Assert.AreEqual(3, manager.ActiveTraps.Count);

            // t1 ready at 31_000 ms; t2 & t3 not ready yet
            Assert.AreEqual(1, manager.CollectReadyTraps(_catalog, inv, t1.ReadyAtMs, ref rng, collected));
            Assert.AreEqual(1, collected.Count);
            Assert.AreEqual(FoodAcquisitionMethod.SetTrap, collected[0].Ingredient.Source);
            Assert.AreEqual(2, manager.ActiveTraps.Count);

            // Remaining 2 ready at 40_000 ms
            Assert.AreEqual(2, manager.CollectReadyTraps(_catalog, inv, t2.ReadyAtMs + 2000, ref rng, collected));
            Assert.AreEqual(2, collected.Count);
            Assert.AreEqual(0, manager.ActiveTraps.Count);
        }

        [Test]
        public void TryGather_IsDeterministicWithSameSeed()
        {
            TeamUtilityModifiers mods = AllGatheringSkills();
            var ctx = new GatheringContext(mods, onGround: true, hasOpenSky: true, nearWater: true, hasFoliage: true, hasFarmland: true);
            var invA = new FoodInventory();
            var invB = new FoodInventory();
            var rngA = new Pcg32(123456UL, 1UL);
            var rngB = new Pcg32(123456UL, 1UL);
            var yA = new List<GatheredStack>();
            var yB = new List<GatheredStack>();

            FoodGatheringRules.TryGather(FoodAcquisitionMethod.CastNet, ctx, _catalog, invA, ref rngA, yA);
            FoodGatheringRules.TryGather(FoodAcquisitionMethod.CastNet, ctx, _catalog, invB, ref rngB, yB);

            Assert.AreEqual(yA.Count, yB.Count);
            for (int i = 0; i < yA.Count; i++)
            {
                Assert.AreEqual(yA[i].Ingredient.Id, yB[i].Ingredient.Id);
                Assert.AreEqual(yA[i].Quantity, yB[i].Quantity);
            }
        }

        [Test]
        public void TryGather_ViolatingContracts_ThrowsContractException()
        {
            TeamUtilityModifiers mods = AllGatheringSkills();
            var ctx = new GatheringContext(mods, true, true, true, true, true);
            var inv = new FoodInventory();
            var rng = new Pcg32(1UL, 1UL);
            var yields = new List<GatheredStack>();

            Assert.Throws<ContractException>(() => FoodGatheringRules.TryGather((FoodAcquisitionMethod)999, ctx, _catalog, inv, ref rng, yields));
            Assert.Throws<ContractException>(() => FoodGatheringRules.TryGather(FoodAcquisitionMethod.Fishing, ctx, null, inv, ref rng, yields));
            Assert.Throws<ContractException>(() => FoodGatheringRules.TryGather(FoodAcquisitionMethod.Fishing, ctx, _catalog, null, ref rng, yields));
            Assert.Throws<ContractException>(() => FoodGatheringRules.TryGather(FoodAcquisitionMethod.Fishing, ctx, _catalog, inv, ref rng, null));
        }

        [Test]
        public void Seasonal_ingredients_filter_by_active_season_and_recipes_cook_cleanly()
        {
            var pool = new List<IngredientSpec>();
            (string id, FoodAcquisitionMethod source, string season)[] seasonal =
            {
                ("ing_spring_blossom", FoodAcquisitionMethod.ForageBerries, "spring"),
                ("ing_summer_berry", FoodAcquisitionMethod.ForageBerries, "summer"),
                ("ing_autumn_truffle", FoodAcquisitionMethod.ForageFungi, "autumn"),
                ("ing_winter_frostleaf", FoodAcquisitionMethod.ForageBerries, "winter"),
            };

            string[] allSeasons = { null, "spring", "summer", "autumn", "winter" };
            foreach ((string id, FoodAcquisitionMethod source, string expectedSeason) in seasonal)
            {
                Assert.That(_catalog.TryGetIngredient(id, out IngredientSpec spec), Is.True, id);
                Assert.That(spec.ExclusiveSeason, Is.EqualTo(expectedSeason), id);
                foreach (string s in allSeasons)
                {
                    _catalog.GetIngredientsBySource(source, pool, s);
                    bool present = pool.Exists(i => i.Id == id);
                    Assert.That(present, Is.EqualTo(s == expectedSeason), $"{id} in season={s ?? "null"}");
                }
            }

            Assert.Throws<ContractException>(() => _catalog.GetIngredientsBySource(FoodAcquisitionMethod.ForageBerries, pool, "monsoon"));
            Assert.Throws<ContractException>(() =>
            {
                var rng = new Pcg32(1UL, 1UL);
                FoodGatheringRules.TryGather(
                    FoodAcquisitionMethod.ForageBerries,
                    new GatheringContext(AllGatheringSkills(), true, true, false, true, false),
                    _catalog,
                    new FoodInventory(),
                    ref rng,
                    new List<GatheredStack>(),
                    "monsoon");
            });

            string[] seasonalRecipes =
            {
                "recipe_food_spring_blossom_tea",
                "recipe_food_summer_berry_compote",
                "recipe_food_autumn_truffle_soup",
                "recipe_food_winter_frostleaf_brew",
            };
            var kitchenCtx = new CookingContext(CookingStationKind.Kitchen, AllGatheringSkills());
            foreach (string recipeId in seasonalRecipes)
            {
                Assert.That(_catalog.TryGetRecipe(recipeId, out RecipeSpec recipe), Is.True, recipeId);
                Assert.That(_catalog.TryGetFood(recipe.OutputFoodId, out _), Is.True, recipe.OutputFoodId);
                var inv = new FoodInventory();
                foreach (RecipeIngredientRequirement req in recipe.Requirements)
                {
                    inv.AddIngredient(req.IngredientId, req.Quantity);
                }

                Assert.That(CookingRules.TryCook(recipe, _catalog, inv, kitchenCtx, out CookOutcome outcome),
                    Is.EqualTo(CookRefusalReason.None), recipeId);
                Assert.That(inv.CountFood(outcome.Food.Id), Is.GreaterThanOrEqualTo(1), recipeId);
            }
        }
    }
}
