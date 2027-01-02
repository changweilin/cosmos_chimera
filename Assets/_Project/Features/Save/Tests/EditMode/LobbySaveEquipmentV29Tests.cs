using System.IO;
using Cosmimera.Crafting;
using Cosmimera.Creatures;
using Cosmimera.GameData;
using NUnit.Framework;
using UnityEngine;

namespace Cosmimera.Save.Tests
{
    public sealed class LobbySaveEquipmentV29Tests
    {
        private static readonly Progression P = Progression.FromJson(File.ReadAllText(
            Path.Combine(Path.GetFullPath(Path.Combine(Application.dataPath, "..")), "Data", "balance.json")));

        private static LobbySave Parse(string json) => LobbySave.FromJson(json, P, _ => CreatureStage.Juvenile);

        [Test]
        public void V29_round_trips_enchants_and_fashion_overlays_and_normalizes_legacy_durability()
        {
            var save = new LobbySave();
            save.ChooseStarter("line_sun", "sun_0", P.XpThreshold(10));
            var slot0 = EquippedEnchantSlot.FromAffixEffects(0,
                new[] { new CreatureAffixEffect(EffectType.MasteryMod, false, Element.Light, 12) }, Element.Light);
            var slot3 = EquippedEnchantSlot.FromAffixEffects(3,
                new[]
                {
                    new CreatureAffixEffect(EffectType.ResistMod, false, Element.Fire, 8),
                    new CreatureAffixEffect(EffectType.ResistMod, false, Element.Water, 8),
                    new CreatureAffixEffect(EffectType.ResistMod, false, Element.Earth, 8),
                });
            var worn = new EquippedItem(0, EquipmentSlots.Accessory, "craft_gem_pendant",
                ItemLook.Default("craft_gem_pendant", 0), 37, 100, new[] { slot0, slot3 });
            var legacyZeroHelm = new EquippedItem(0, EquipmentSlots.Head, "craft_iron_helm",
                ItemLook.Default("craft_iron_helm", 0), 0, 100);
            save.Equipment.Restore(new[] { worn, legacyZeroHelm });
            save.SetFashionOverlay("fashion_traveler_coat", "craft_dye_azure", "fashion_ranger_trousers", "craft_dye_emerald");

            LobbySave loaded = Parse(save.ToJson());
            Assert.That(loaded.LoadedFormatVersion, Is.EqualTo(LobbySave.FormatVersion));
            Assert.That(loaded.Equipment.TryGetEntry(0, EquipmentSlots.Accessory, out EquippedItem loadedAcc), Is.True);
            Assert.That(loadedAcc.Durability, Is.EqualTo(EquippedItem.DefaultMaxDurability));
            Assert.That(loadedAcc.MaxDurability, Is.EqualTo(EquippedItem.DefaultMaxDurability));
            Assert.That(loadedAcc.IsBroken, Is.False);
            Assert.That(loadedAcc.Enchants.Count, Is.EqualTo(2));
            Assert.That(loadedAcc.Enchants[0].SlotIndex, Is.EqualTo(0));
            Assert.That(loadedAcc.Enchants[0].FloorElement, Is.EqualTo(Element.Light));
            Assert.That(loadedAcc.Enchants[1].SlotIndex, Is.EqualTo(3));
            Assert.That(loadedAcc.Enchants[1].Effects.Count, Is.EqualTo(3));

            Assert.That(loaded.Equipment.TryGetEntry(0, EquipmentSlots.Head, out EquippedItem loadedHelm), Is.True);
            Assert.That(loadedHelm.IsBroken, Is.False);
            Assert.That(loadedHelm.Durability, Is.EqualTo(EquippedItem.DefaultMaxDurability));

            Assert.That(loaded.ActiveUpperFashionId, Is.EqualTo("fashion_traveler_coat"));
            Assert.That(loaded.ActiveUpperDyeId, Is.EqualTo("craft_dye_azure"));
            Assert.That(loaded.ActiveLowerFashionId, Is.EqualTo("fashion_ranger_trousers"));
            Assert.That(loaded.ActiveLowerDyeId, Is.EqualTo("craft_dye_emerald"));
        }

        [Test]
        public void V28_save_migrates_equipment_to_full_durability_and_empty_enchants()
        {
            var save = new LobbySave();
            save.ChooseStarter("line_sun", "sun_0", P.XpThreshold(10));
            save.Equipment.Restore(new[] { new EquippedItem(0, EquipmentSlots.MainHand, "craft_iron_blade") });
            string v28Json = System.Text.RegularExpressions.Regex.Replace(save.ToJson(), "\"version\"\\s*:\\s*" + LobbySave.FormatVersion, "\"version\": 28");

            LobbySave loaded = Parse(v28Json);
            Assert.That(loaded.LoadedFormatVersion, Is.EqualTo(28));
            Assert.That(loaded.Equipment.TryGetEntry(0, EquipmentSlots.MainHand, out EquippedItem loadedWeapon), Is.True);
            Assert.That(loadedWeapon.Durability, Is.EqualTo(EquippedItem.DefaultMaxDurability));
            Assert.That(loadedWeapon.MaxDurability, Is.EqualTo(EquippedItem.DefaultMaxDurability));
            Assert.That(loadedWeapon.IsBroken, Is.False);
            Assert.That(loadedWeapon.Enchants.Count, Is.EqualTo(0));
            Assert.That(loaded.ActiveUpperFashionId, Is.EqualTo(string.Empty));
        }
    }
}
