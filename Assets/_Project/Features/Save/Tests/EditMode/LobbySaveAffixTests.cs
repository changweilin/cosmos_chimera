using System.IO;
using Cosmimera.Capture;
using Cosmimera.Crafting;
using Cosmimera.Creatures;
using Cosmimera.GameData;
using NUnit.Framework;
using UnityEngine;

namespace Cosmimera.Save.Tests
{
    public sealed class LobbySaveAffixTests
    {
        private static readonly Progression P = Progression.FromJson(File.ReadAllText(
            Path.Combine(Path.GetFullPath(Path.Combine(Application.dataPath, "..")), "Data", "balance.json")));

        private static LobbySave Parse(string json) => LobbySave.FromJson(json, P, _ => CreatureStage.Juvenile);

        [Test]
        public void V24_round_trips_all_affix_categories_and_egg_affix_tiers()
        {
            var weaponAffix = new CreatureAffix(CreatureAffixCategory.Weapon, 2, null,
                new[] { new CreatureAffixEffect(EffectType.CdModPercent, true, Element.Metal, -6) });
            var armorAffix = new CreatureAffix(CreatureAffixCategory.Armor, 3, null,
                new[] { new CreatureAffixEffect(EffectType.StaggerCapacityModPercent, false, default, 24) });
            var accElemAffix = new CreatureAffix(CreatureAffixCategory.Accessory, 3, Element.Light,
                new[] { new CreatureAffixEffect(EffectType.MasteryMod, false, Element.Light, 12) });
            var accResistAffix = new CreatureAffix(CreatureAffixCategory.Accessory, 1, null, new[]
            {
                new CreatureAffixEffect(EffectType.ResistMod, false, Element.Fire, 3),
                new CreatureAffixEffect(EffectType.ResistMod, false, Element.Water, 3),
                new CreatureAffixEffect(EffectType.ResistMod, false, Element.Shadow, 3),
            });

            var save = new LobbySave();
            save.ChooseStarter("line_sun", "sun_0", P.XpThreshold(10)); // null affix
            save.Add("sp_w", VesselKind.TalismanCard, 100, "n1", Habit.Tolerant, null, null, weaponAffix);
            save.Add("sp_a", VesselKind.GlassBead, 200, "n1", Habit.Tolerant, null, null, armorAffix);
            save.Add("sp_ae", VesselKind.MagicCube, 300, "n1", Habit.Tolerant, null, null, accElemAffix);
            save.Add("sp_ar", VesselKind.GlassBead, 400, "n1", Habit.Tolerant, null, null, accResistAffix);
            save.SetEggs(new[]
            {
                new IncubatingEgg("egg_1", "sp_w", 0, 100_000, 1),
                new IncubatingEgg("egg_2", "sp_a", 1, 200_000, 2),
                new IncubatingEgg("egg_3", "sp_ae", 2, 300_000, 3),
            });

            LobbySave loaded = Parse(save.ToJson());
            Assert.That(loaded.LoadedFormatVersion, Is.EqualTo(LobbySave.FormatVersion));
            Assert.That(loaded.Get(1).Affix, Is.Null);
            Assert.That(loaded.Get(2).Affix, Is.EqualTo(weaponAffix));
            Assert.That(loaded.Get(3).Affix, Is.EqualTo(armorAffix));
            Assert.That(loaded.Get(4).Affix, Is.EqualTo(accElemAffix));
            Assert.That(loaded.Get(5).Affix, Is.EqualTo(accResistAffix));
            Assert.That(loaded.Eggs[0].AffixTier, Is.EqualTo(1));
            Assert.That(loaded.Eggs[1].AffixTier, Is.EqualTo(2));
            Assert.That(loaded.Eggs[2].AffixTier, Is.EqualTo(3));

            LobbySave clone = loaded.Clone();
            Assert.That(clone.Get(4).Affix, Is.EqualTo(accElemAffix));
            Assert.That(clone.Eggs[2].AffixTier, Is.EqualTo(3));
        }

        [Test]
        public void Mutations_preserve_affix_and_v23_migrates_safely()
        {
            var affix = new CreatureAffix(CreatureAffixCategory.Weapon, 3, null,
                new[] { new CreatureAffixEffect(EffectType.CritDamageMod, false, default, 20) });

            var save = new LobbySave();
            save.ChooseStarter("line_sun", "sun_0", 0);
            OwnedCreature c = save.Add("boss_0", VesselKind.GlassBead, 50, "n1", Habit.Dominant, null, null, affix);
            save.SavePreset(0, "fav");

            save.SetExp(c.InstanceId, 500);
            save.SetSpecies(c.InstanceId, "boss_1");
            save.SetVessel(c.InstanceId, VesselKind.MagicCube);
            save.SetVisualVessel(c.InstanceId, VesselKind.TalismanCard);
            save.TryApplyPreset(0, new CraftCatalog("[]", "[]"));
            Assert.That(save.Get(c.InstanceId).Affix, Is.EqualTo(affix));

            // v23 legacy save loads creature with Affix == null and egg with AffixTier == 1
            save.SetEggs(new[] { new IncubatingEgg("egg_a", "sp", 0, 500_000, 3) });
            string v23 = save.ToJson().Replace("\"version\": " + LobbySave.FormatVersion, "\"version\": 23");
            LobbySave migrated = Parse(v23);
            Assert.That(migrated.LoadedFormatVersion, Is.EqualTo(23));
            Assert.That(migrated.Get(c.InstanceId).Affix, Is.Null);
            Assert.That(migrated.Eggs[0].AffixTier, Is.EqualTo(1));
        }

        [Test]
        public void Corrupt_v24_affixes_and_egg_tiers_are_rejected()
        {
            var validSave = new LobbySave();
            validSave.ChooseStarter("l", "a", 0);
            validSave.SetEggs(new[] { new IncubatingEgg("egg_a", "sp", 0, 0, 2) });

            // Bad egg affix_tier = 0 or 4
            Assert.Throws<InvalidDataException>(() =>
                Parse(validSave.ToJson().Replace("\"affix_tier\": 2", "\"affix_tier\": 0")));
            Assert.Throws<InvalidDataException>(() =>
                Parse(validSave.ToJson().Replace("\"affix_tier\": 2", "\"affix_tier\": 4")));

            // Corrupt creature affix payloads
            string baseHead = "{\"version\":" + LobbySave.FormatVersion + ",\"next_instance_id\":2,\"party\":[1],\"owned\":[{\"instance_id\":1,\"species_id\":\"a\",\"vessel\":1,\"visual_vessel\":1,\"exp\":0,\"niche_id\":\"n\",\"habit\":0,\"affix\":";
            string tail = "}]}";

            // category 0 with non-zero tier
            Assert.Throws<InvalidDataException>(() => Parse(baseHead + "{\"category\":0,\"tier\":1,\"floor_element\":0,\"effects\":[{\"type\":7,\"any_element\":false,\"element\":0,\"delta\":3}]}" + tail));
            // tier 4
            Assert.Throws<InvalidDataException>(() => Parse(baseHead + "{\"category\":1,\"tier\":4,\"floor_element\":0,\"effects\":[{\"type\":7,\"any_element\":false,\"element\":0,\"delta\":3}]}" + tail));
            // weapon with floor_element
            Assert.Throws<InvalidDataException>(() => Parse(baseHead + "{\"category\":1,\"tier\":1,\"floor_element\":1,\"effects\":[{\"type\":7,\"any_element\":false,\"element\":0,\"delta\":3}]}" + tail));
            // accessory with duplicate resist elements
            Assert.Throws<InvalidDataException>(() => Parse(baseHead + "{\"category\":3,\"tier\":1,\"floor_element\":0,\"effects\":[{\"type\":1,\"any_element\":false,\"element\":0,\"delta\":3},{\"type\":1,\"any_element\":false,\"element\":0,\"delta\":3},{\"type\":1,\"any_element\":false,\"element\":2,\"delta\":3}]}" + tail));
        }
    }
}
