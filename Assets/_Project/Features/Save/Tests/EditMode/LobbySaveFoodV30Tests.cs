using System.IO;
using Cosmimera.Core.Contracts;
using Cosmimera.Creatures;
using Cosmimera.Food;
using Cosmimera.GameData;
using NUnit.Framework;
using UnityEngine;

namespace Cosmimera.Save.Tests
{
    public sealed class LobbySaveFoodV30Tests
    {
        private static readonly Progression P = Progression.FromJson(File.ReadAllText(
            Path.Combine(Path.GetFullPath(Path.Combine(Application.dataPath, "..")), "Data", "balance.json")));

        private static LobbySave Parse(string json) => LobbySave.FromJson(json, P, _ => CreatureStage.Juvenile);

        [Test]
        public void V30_round_trips_food_pantry_and_bento_box_sorted()
        {
            var save = new LobbySave();
            save.ChooseStarter("line_sun", "sun_0", P.XpThreshold(10));
            save.ReplaceFoodPantry(new[]
            {
                new FoodStack("ing_wild_berry", 12),
                new FoodStack("ing_boar_flank", 4),
            });
            Assert.That(save.TryAddToBentoBox("food_charred_boar_skewer", 4), Is.True);
            Assert.That(save.TryAddToBentoBox("food_aged_beast_ragout", 2), Is.True);
            Assert.That(save.TryAddToBentoBox("food_hearty_beast_stew", 1), Is.False, "cap is 6");
            Assert.That(save.BentoBoxTotalCount(), Is.EqualTo(FoodPantryRules.MaxBentoCarryCount));

            LobbySave loaded = Parse(save.ToJson());
            Assert.That(loaded.LoadedFormatVersion, Is.EqualTo(LobbySave.FormatVersion));
            CollectionAssert.AreEqual(new[]
            {
                new FoodStack("ing_boar_flank", 4),
                new FoodStack("ing_wild_berry", 12),
            }, loaded.FoodPantrySnapshot());
            CollectionAssert.AreEqual(new[]
            {
                new FoodStack("food_aged_beast_ragout", 2),
                new FoodStack("food_charred_boar_skewer", 4),
            }, loaded.BentoBoxSnapshot());

            Assert.That(loaded.TryRemoveFromBentoBox("food_aged_beast_ragout", 2), Is.True);
            Assert.That(loaded.BentoBoxCount("food_aged_beast_ragout"), Is.EqualTo(0));
            Assert.That(loaded.TryRemoveFromBentoBox("food_aged_beast_ragout", 1), Is.False);
        }

        [Test]
        public void V29_save_ignores_v30_food_fields_and_loads_empty()
        {
            string v29Json = "{\"version\":29,\"next_instance_id\":2,\"starter_line\":\"line_sun\",\"party\":[1]," +
                             "\"owned\":[{\"instance_id\":1,\"species_id\":\"sun_0\",\"vessel\":0,\"exp\":100}]," +
                             "\"codex\":[],\"food_pantry\":[{\"id\":\"ing_wild_berry\",\"qty\":5}]," +
                             "\"bento_box\":[{\"id\":\"food_charred_boar_skewer\",\"qty\":2}]}";
            LobbySave loaded = Parse(v29Json);
            Assert.That(loaded.LoadedFormatVersion, Is.EqualTo(29));
            Assert.That(loaded.FoodPantrySnapshot(), Is.Empty);
            Assert.That(loaded.BentoBoxSnapshot(), Is.Empty);
        }

        [TestCase("\"bento_box\":[{\"id\":\"food_a\",\"qty\":7}]")]
        [TestCase("\"bento_box\":[{\"id\":\"food_a\",\"qty\":4},{\"id\":\"food_b\",\"qty\":3}]")]
        [TestCase("\"bento_box\":[{\"id\":\"food_a\",\"qty\":1},{\"id\":\"food_a\",\"qty\":1}]")]
        [TestCase("\"bento_box\":[{\"id\":\"BAD\",\"qty\":1}]")]
        [TestCase("\"food_pantry\":[{\"id\":\"ing_a\",\"qty\":0}]")]
        [TestCase("\"food_pantry\":[{\"id\":\"ing_a\",\"qty\":1},{\"id\":\"ing_a\",\"qty\":2}]")]
        public void Corrupt_v30_food_fields_are_rejected(string extraField)
        {
            string json = "{\"version\":30,\"next_instance_id\":2,\"starter_line\":\"line_sun\",\"party\":[1]," +
                          "\"owned\":[{\"instance_id\":1,\"species_id\":\"sun_0\",\"vessel\":0,\"exp\":100}]," +
                          "\"codex\":[]," + extraField + "}";
            Assert.Throws<InvalidDataException>(() => Parse(json));
        }

        [Test]
        public void Clone_copies_pantry_and_bento_independently_and_enforces_contracts()
        {
            var save = new LobbySave();
            save.ReplaceFoodPantry(new[] { new FoodStack("ing_a", 2) });
            save.TryAddToBentoBox("food_a", 2);
            LobbySave clone = save.Clone();
            clone.TryAddToBentoBox("food_b", 1);
            clone.ReplaceFoodPantry(new[] { new FoodStack("ing_b", 5) });

            Assert.That(save.FoodPantryCount("ing_a"), Is.EqualTo(2));
            Assert.That(save.BentoBoxTotalCount(), Is.EqualTo(2));
            Assert.That(clone.BentoBoxTotalCount(), Is.EqualTo(3));
            Assert.Throws<ContractException>(() => save.ReplaceBentoBox(new[] { new FoodStack("food_a", 7) }));
            Assert.Throws<ContractException>(() => save.TryAddToBentoBox("BAD-ID", 1));
        }
    }
}
