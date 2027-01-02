using System.Collections.Generic;
using Cosmimera.Combat;
using Cosmimera.Core.Contracts;
using Cosmimera.Creatures;
using Cosmimera.GameData;
using NUnit.Framework;

namespace Cosmimera.Food.Tests
{
    public sealed class FoodPantryRulesTests
    {
        private FoodCatalog _catalog;

        [SetUp]
        public void SetUp()
        {
            _catalog = FoodCatalog.CreateDefault();
        }

        [Test]
        public void Inventory_snapshots_and_atomic_replace_preserve_sorted_order()
        {
            var inv = new FoodInventory();
            inv.AddIngredient("ing_wild_berry", 3);
            inv.AddIngredient("ing_boar_flank", 2);
            inv.AddFood("food_charred_boar_skewer", 2);
            inv.AddFood("food_aged_beast_ragout", 1);

            IReadOnlyList<FoodStack> ings = inv.SnapshotIngredients();
            CollectionAssert.AreEqual(new[]
            {
                new FoodStack("ing_boar_flank", 2),
                new FoodStack("ing_wild_berry", 3),
            }, ings);
            Assert.AreEqual(3, inv.TotalFoodCount());

            Assert.Throws<ContractException>(() =>
                inv.ReplaceFoods(new[] { new FoodStack("food_a", 1), new FoodStack("food_a", 2) }));
            Assert.AreEqual(3, inv.TotalFoodCount(), "failed replace must not clear existing food");

            inv.ReplaceIngredients(new[] { new FoodStack("ing_sea_salt", 5) });
            Assert.AreEqual(0, inv.CountIngredient("ing_boar_flank"));
            Assert.AreEqual(5, inv.CountIngredient("ing_sea_salt"));
        }

        [Test]
        public void TrimToBentoCap_prioritizes_non_dubious_and_higher_tier_up_to_six()
        {
            var foods = new[]
            {
                new FoodStack(PotCookingRules.DubiousFoodId, 3),
                new FoodStack("food_charred_boar_skewer", 4), // tier 1
                new FoodStack("food_aged_beast_ragout", 3),   // tier 3
                new FoodStack("food_hearty_beast_stew", 2),   // tier 2
            };

            IReadOnlyList<FoodStack> trimmed = FoodPantryRules.TrimToBentoCap(foods, _catalog);
            Assert.AreEqual(FoodPantryRules.MaxBentoCarryCount, FoodPantryRules.TotalServings(trimmed));
            CollectionAssert.AreEqual(new[]
            {
                new FoodStack("food_aged_beast_ragout", 3),
                new FoodStack("food_charred_boar_skewer", 1),
                new FoodStack("food_hearty_beast_stew", 2),
            }, trimmed);

            Assert.IsTrue(FoodPantryRules.CanPackBento(new[] { new FoodStack("food_a", 4) }, 2));
            Assert.IsFalse(FoodPantryRules.CanPackBento(new[] { new FoodStack("food_a", 4) }, 3));
            Assert.Throws<ContractException>(() => FoodPantryRules.TrimToBentoCap(null));
        }

        [Test]
        public void TryParseFreeDish_round_trips_multi_word_methods_families_elements_and_cleanse()
        {
            var kitchen = new CookingContext(CookingStationKind.Kitchen,
                FieldUtilityRules.ComputeTeamModifiers(new HashSet<FieldUtility>()));
            var cases = new (CookingMethod Method, string[] Pot)[]
            {
                (CookingMethod.Grill, new[] { "ing_boar_flank", "ing_river_trout" }),
                (CookingMethod.StirFry, new[] { "ing_boar_flank", "ing_butter" }),
                (CookingMethod.DeepFry, new[] { "ing_net_shrimp", "ing_wheat_flour", "ing_butter" }),
                (CookingMethod.ColdMix, new[] { "ing_smoked_boar", "ing_wild_berry" }),
                (CookingMethod.ChillBrew, new[] { "ing_chilled_berry", "ing_wild_honey" }),
                (CookingMethod.Grind, new[] { "ing_sky_nest_egg", "ing_fern_powder" }),
                (CookingMethod.Stew, new[] { "ing_abyssal_salmon", "ing_chimera_milk", "ing_river_trout" }),
                (CookingMethod.Grill, new[] { "ing_glowcap", "ing_gale_mushroom" }),
            };

            foreach ((CookingMethod method, string[] pot) in cases)
            {
                PotResolution resolved = PotCookingRules.Resolve(method, pot, _catalog, kitchen);
                Assert.AreEqual(PotDishKind.Free, resolved.Kind, method.ToString());
                Assert.IsTrue(PotCookingRules.TryParseFreeDish(resolved.Food.Id, out FoodItemSpec parsed), resolved.Food.Id);
                Assert.AreEqual(resolved.Food.Id, parsed.Id);
                Assert.AreEqual(resolved.Food.Method, parsed.Method);
                Assert.AreEqual(resolved.Food.Effect.PlayerHealPercent, parsed.Effect.PlayerHealPercent);
                Assert.AreEqual(resolved.Food.Effect.RevivePercent, parsed.Effect.RevivePercent);
                Assert.AreEqual(resolved.Food.Effect.DurationMs, parsed.Effect.DurationMs);
                Assert.AreEqual(resolved.Food.Effect.CleanseNegativeEffects, parsed.Effect.CleanseNegativeEffects);
                Assert.AreEqual(resolved.Food.Effect.CombatEffects.Count, parsed.Effect.CombatEffects.Count);
            }

            Assert.IsFalse(PotCookingRules.TryParseFreeDish("food_charred_boar_skewer", out _));
            Assert.IsFalse(PotCookingRules.TryParseFreeDish("food_free_unknown_fish_h10_d0", out _));
            Assert.IsFalse(PotCookingRules.TryParseFreeDish("food_free_grill_fish_h10_d0_extra", out _));
        }

        [Test]
        public void Field_fresh_bonus_adds_heal_without_affecting_packed_bento_or_zero_heal()
        {
            Assert.AreEqual(0, CookingRules.ScaleHealPercent(0, CookingQuality.Masterwork, freshlyCookedInField: true));
            Assert.AreEqual(25, CookingRules.ScaleHealPercent(25, CookingQuality.Normal, freshlyCookedInField: false));
            Assert.AreEqual(35, CookingRules.ScaleHealPercent(25, CookingQuality.Normal, freshlyCookedInField: true));
            Assert.AreEqual(55, CookingRules.ScaleHealPercent(35, CookingQuality.Masterwork, freshlyCookedInField: true));
            Assert.AreEqual(100, CookingRules.ScaleHealPercent(95, CookingQuality.Masterwork, freshlyCookedInField: true));

            var inv = new FoodInventory();
            inv.AddFood("food_charred_boar_skewer", 2);
            var packedPlayer = new PlayerVitals(new PlayerVitalsConfig(1000, 600, 400, 800));
            var freshPlayer = new PlayerVitals(new PlayerVitalsConfig(1000, 600, 400, 800));
            packedPlayer.ApplyDamage(600, 100);
            freshPlayer.ApplyDamage(600, 100);

            Assert.AreEqual(ConsumeRefusalReason.None,
                FoodConsumptionRules.TryEatFood("food_charred_boar_skewer", _catalog, inv, packedPlayer, null, null, 200,
                    out ConsumeOutcome packedOut, CookingQuality.Normal, freshlyCookedInField: false));
            Assert.AreEqual(ConsumeRefusalReason.None,
                FoodConsumptionRules.TryEatFood("food_charred_boar_skewer", _catalog, inv, freshPlayer, null, null, 200,
                    out ConsumeOutcome freshOut, CookingQuality.Normal, freshlyCookedInField: true));
            Assert.AreEqual(packedOut.PlayerHpRestored + 100, freshOut.PlayerHpRestored);
        }

        [Test]
        public void Invalid_cooking_quality_throws_without_consuming_food()
        {
            var inv = new FoodInventory();
            inv.AddFood("food_charred_boar_skewer", 1);
            var player = new PlayerVitals(new PlayerVitalsConfig(1000, 600, 400, 800));
            player.ApplyDamage(200, 100);

            Assert.Throws<Cosmimera.Core.Contracts.ContractException>(() =>
                FoodConsumptionRules.TryEatFood("food_charred_boar_skewer", _catalog, inv, player, null, null, 200,
                    out _, (CookingQuality)99));
            Assert.AreEqual(1, inv.CountFood("food_charred_boar_skewer"));
        }
    }
}
