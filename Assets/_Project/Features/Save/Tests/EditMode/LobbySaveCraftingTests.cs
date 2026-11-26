using System;
using System.IO;
using Cosmimera.Crafting;
using Cosmimera.Creatures;
using Cosmimera.GameData;
using NUnit.Framework;
using UnityEngine;

namespace Cosmimera.Save.Tests
{
    public sealed class LobbySaveCraftingTests
    {
        private static readonly Progression Progression = Progression.FromJson(File.ReadAllText(Path.Combine(Application.dataPath, "../Data/balance.json")));
        private static LobbySave Load(string json) => LobbySave.FromJson(json, Progression, _ => CreatureStage.Juvenile);

        [Test]
        public void Crafting_and_equipment_round_trip_and_clone_without_sharing_state()
        {
            var save = new LobbySave(); save.Add("a", VesselKind.TalismanCard, 0);
            save.CraftStock.TryExchange(Array.Empty<CraftStack>(), new[] { new CraftStack("raw_hemp", 5), new CraftStack("retired_gem", int.MaxValue) });
            save.Equipment.Restore(new[]
            {
                new EquippedItem(0, "head", "craft_iron_helm"),
                new EquippedItem(0, "upper", "retired_guard"),
                new EquippedItem(0, "hands", "craft_iron_gloves"),
            });
            LobbySave loaded = Load(save.ToJson());
            Assert.That(loaded.ToJson(), Is.EqualTo(save.ToJson()));
            LobbySave clone = loaded.Clone();
            Assert.That(clone.CraftStock.TryExchange(new[] { new CraftStack("raw_hemp", 2) }, Array.Empty<CraftStack>()), Is.True);
            clone.Equipment.Restore(Array.Empty<EquippedItem>());
            Assert.That(loaded.CraftStock.Count("raw_hemp"), Is.EqualTo(5));
            Assert.That(loaded.Equipment.Snapshot().Count, Is.EqualTo(3));
        }

        [TestCase(1)] [TestCase(2)] [TestCase(3)] [TestCase(4)] [TestCase(5)] [TestCase(6)]
        public void Older_formats_start_without_crafting_stock_or_equipment(int version)
        {
            LobbySave save = Load("{\"version\":" + version + ",\"next_instance_id\":1,\"craft_stock\":[{\"id\":\"old\",\"qty\":1}],\"equipment\":[{\"owner\":0,\"slot\":\"armor\",\"item\":\"old\"}]}");
            Assert.That(save.CraftStock.Snapshot(), Is.Empty);
            Assert.That(save.Equipment.Snapshot(), Is.Empty);
        }

        [TestCase("\"craft_stock\":[null]")]
        [TestCase("\"craft_stock\":[{\"id\":\"bad-id\",\"qty\":1}]")]
        [TestCase("\"craft_stock\":[{\"id\":\"a\",\"qty\":0}]")]
        [TestCase("\"craft_stock\":[{\"id\":\"a\",\"qty\":1},{\"id\":\"a\",\"qty\":1}]")]
        [TestCase("\"equipment\":[{\"owner\":8,\"slot\":\"armor\",\"item\":\"a\"}]")]
        [TestCase("\"equipment\":[{\"owner\":0,\"slot\":\"hat\",\"item\":\"a\"}]")]
        [TestCase("\"equipment\":[{\"owner\":0,\"slot\":\"armor\",\"item\":\"a\"},{\"owner\":0,\"slot\":\"armor\",\"item\":\"b\"}]")]
        public void Invalid_stock_or_equipment_is_rejected(string fields)
        {
            Assert.Throws<InvalidDataException>(() => Load("{\"version\":7,\"next_instance_id\":1," + fields + "}"));
        }

        [TestCase(7)] [TestCase(8)]
        public void Pre_d0u3_slots_migrate_to_main_hand_upper_and_accessory(int version)
        {
            LobbySave save = Load("{\"version\":" + version + ",\"next_instance_id\":1,\"equipment\":[" +
                "{\"owner\":0,\"slot\":\"weapon\",\"item\":\"w\"},{\"owner\":0,\"slot\":\"armor\",\"item\":\"a\"}," +
                "{\"owner\":0,\"slot\":\"accessory\",\"item\":\"c\"}]}");
            var slots = new System.Collections.Generic.Dictionary<string, string>();
            foreach (EquippedItem e in save.Equipment.Snapshot()) slots.Add(e.Slot, e.Item);
            Assert.That(slots, Is.EquivalentTo(new System.Collections.Generic.Dictionary<string, string>
                { { "main_hand", "w" }, { "upper", "a" }, { "accessory", "c" } }));
            Assert.That(save.ToJson(), Does.Contain("\"main_hand\"").And.Not.Contain("\"weapon\""));
        }

        [TestCase("weapon")] [TestCase("armor")]
        public void Current_format_rejects_legacy_slot_names(string slot)
        {
            Assert.Throws<InvalidDataException>(() => Load("{\"version\":" + LobbySave.FormatVersion +
                ",\"next_instance_id\":1,\"equipment\":[{\"owner\":0,\"slot\":\"" + slot + "\",\"item\":\"a\"}]}"));
        }

        [Test]
        public void Writing_non_player_equipment_owner_is_refused()
        {
            var save = new LobbySave(); save.Add("a", VesselKind.TalismanCard, 0);
            save.Equipment.Restore(new[] { new EquippedItem(1, "upper", "a") });
            Assert.Throws<InvalidOperationException>(() => save.ToJson());
        }

        [Test]
        public void Current_format_rejects_non_player_equipment_owner()
        {
            Assert.Throws<InvalidDataException>(() => Load("{\"version\":" + LobbySave.FormatVersion +
                ",\"next_instance_id\":2,\"owned\":[{\"instance_id\":1,\"species_id\":\"a\",\"vessel\":0}],\"party\":[1]," +
                "\"equipment\":[{\"owner\":1,\"slot\":\"upper\",\"item\":\"craft_iron_guard\"}]}"));
        }

        [Test]
        public void Pre_v20_creature_equipment_migrates_back_to_craft_stock_preserving_look()
        {
            string json = "{\"version\":19,\"next_instance_id\":2,\"owned\":[{\"instance_id\":1,\"species_id\":\"a\",\"vessel\":0}],\"party\":[1],\"codex\":[]," +
                "\"equipment\":[{\"owner\":1,\"slot\":\"main_hand\",\"item\":\"craft_iron_blade\",\"look\":{\"planet\":\"lava_planet\",\"planet_seed\":7,\"seed\":99}}," +
                "{\"owner\":0,\"slot\":\"head\",\"item\":\"craft_iron_helm\"}]}";
            LobbySave loaded = Load(json);
            Assert.That(loaded.Equipment.Snapshot().Count, Is.EqualTo(1));
            Assert.That(loaded.Equipment.ItemIn(0, "head"), Is.EqualTo("craft_iron_helm"));
            Assert.That(loaded.CraftStock.Count("craft_iron_blade"), Is.EqualTo(1));
            ItemLook migratedLook = loaded.CraftStock.LookOf("craft_iron_blade", 0);
            Assert.That(migratedLook.Origin.PlanetTypeId, Is.EqualTo("lava_planet"));
            Assert.That(migratedLook.Origin.PlanetSeed, Is.EqualTo(7UL));
            Assert.That(migratedLook.Seed, Is.EqualTo(99UL));
        }
    }
}
