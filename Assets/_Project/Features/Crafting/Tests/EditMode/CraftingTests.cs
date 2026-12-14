using System;
using System.Collections.Generic;
using System.IO;
using Cosmimera.Combat;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Cosmimera.Crafting.Tests
{
    public sealed class CraftingTests
    {
        private CraftCatalog _catalog;
        private CraftInventory _bag;
        private static readonly CraftStack[] Empty = Array.Empty<CraftStack>();
        private static readonly HashSet<FieldUtility> AllSkills = new HashSet<FieldUtility>((FieldUtility[])Enum.GetValues(typeof(FieldUtility)));
        private static readonly HashSet<FieldUtility> NoSkills = new HashSet<FieldUtility>();
        private static string Data(string folder)
        {
            string relativePath = Path.Combine("Data", "_incoming", "life-crafting-draft-01", folder, folder + ".json");
            return File.ReadAllText(ResolveRepoFile(relativePath));
        }

        private static string ResolveRepoFile(string relativePath)
        {
            string[] roots = { Environment.CurrentDirectory, AppContext.BaseDirectory };
            for (int i = 0; i < roots.Length; i++)
            {
                string dir = roots[i];
                while (!string.IsNullOrEmpty(dir))
                {
                    string candidate = Path.Combine(dir, relativePath);
                    if (File.Exists(candidate)) return candidate;
                    DirectoryInfo parent = Directory.GetParent(dir);
                    dir = parent != null ? parent.FullName : null;
                }
            }
            throw new FileNotFoundException("Could not locate crafting test data file: " + relativePath, relativePath);
        }

        [SetUp]
        public void SetUp() { _catalog = new CraftCatalog(Data("craft-items"), Data("craft-recipes")); _bag = new CraftInventory(); }
        private void Add(string id, int count) => Assert.That(_bag.TryExchange(Empty, new[] { new CraftStack(id, count) }), Is.True);
        private CraftRecipe Recipe(string id)
        {
            foreach (CraftRecipe recipe in _catalog.Recipes) if (recipe.Id == id) return recipe;
            throw new InvalidOperationException(id);
        }

        [Test]
        public void Exchange_sums_repeated_costs_and_cannot_pay_costs_with_outputs()
        {
            Add("raw_hemp", 3);
            var costs = new[] { new CraftStack("raw_hemp", 2), new CraftStack("raw_hemp", 2) };
            Assert.That(_bag.TryExchange(costs, new[] { new CraftStack("raw_hemp", 10) }), Is.False);
            Assert.That(_bag.Count("raw_hemp"), Is.EqualTo(3));
            Assert.That(_bag.TryExchange(new[] { new CraftStack("raw_hemp", 3) }, new[] { new CraftStack("raw_hemp", 2) }), Is.True);
            Assert.That(_bag.Count("raw_hemp"), Is.EqualTo(2));
        }

        [Test]
        public void Overflow_never_consumes_inputs_or_truncates_outputs()
        {
            Add("raw_hemp", 2); Add("craft_linen", int.MaxValue);
            CraftRecipe recipe = Recipe("recipe_weave_linen");
            Assert.That(CraftRules.TryCraft(recipe, AllSkills, _bag), Is.EqualTo(CraftResult.CapacityExceeded));
            Assert.That(_bag.Count("raw_hemp"), Is.EqualTo(2));
            Assert.That(_bag.Count("craft_linen"), Is.EqualTo(int.MaxValue));
        }

        [Test]
        public void Inventory_preconditions_and_snapshots_are_independent()
        {
            Assert.Throws<ContractException>(() => new CraftStack("bad-id", 1));
            Assert.Throws<ContractException>(() => new CraftStack("a", 0));
            Assert.Throws<ContractException>(() => _bag.Count(null));
            Assert.Throws<ContractException>(() => _bag.TryExchange(null, Empty));
            Assert.Throws<ContractException>(() => _bag.TryExchange(Empty, new[] { default(CraftStack) }));
            Add("z", 1); Add("a", 1);
            IReadOnlyList<CraftStack> snapshot = _bag.Snapshot(); Add("a", 1);
            Assert.That(snapshot[0].Id, Is.EqualTo("a")); Assert.That(snapshot[0].Quantity, Is.EqualTo(1));
            Assert.That(_bag.TryExchange(new[] { new CraftStack("a", 2) }, Empty), Is.True);
            Assert.That(_bag.Count("a"), Is.Zero);
        }

        [Test]
        public void Nodes_require_skill_season_and_only_deplete_after_success()
        {
            var gathering = new CraftGathering(); var yields = new List<CraftStack>();
            Assert.That(gathering.TryGather(1, "shrub", "summer", _catalog, NoSkills, _bag, yields), Is.EqualTo(CraftResult.MissingSkill));
            Assert.That(gathering.TryGather(1, "shrub", "winter", _catalog, AllSkills, _bag, yields), Is.EqualTo(CraftResult.NoResource));
            Assert.That(gathering.TryGather(1, "shrub", "summer", _catalog, AllSkills, _bag, yields), Is.EqualTo(CraftResult.Success));
            int count = _bag.Count("raw_cotton"); Assert.That(count, Is.Positive);
            Assert.That(gathering.TryGather(1, "shrub", "summer", _catalog, AllSkills, _bag, yields), Is.EqualTo(CraftResult.Depleted));
            Assert.That(yields, Is.Empty); Assert.That(_bag.Count("raw_cotton"), Is.EqualTo(count));
            Assert.Throws<ContractException>(() => gathering.Preview(-1, "shrub", "summer", _catalog, AllSkills, _bag, yields));
            Assert.Throws<ContractException>(() => gathering.Preview(1, "shrub", "wrong", _catalog, AllSkills, _bag, yields));
        }

        [Test]
        public void Full_bag_keeps_node_available_and_pickaxe_replaces_mining_skill()
        {
            var gathering = new CraftGathering(); var yields = new List<CraftStack>();
            Add("craft_pickaxe", 1); Add("raw_iron_ore", int.MaxValue);
            Assert.That(gathering.TryGather(2, "ore_iron", "spring", _catalog, NoSkills, _bag, yields), Is.EqualTo(CraftResult.CapacityExceeded));
            Assert.That(_bag.TryExchange(new[] { new CraftStack("raw_iron_ore", int.MaxValue) }, Empty), Is.True);
            Assert.That(gathering.TryGather(2, "ore_iron", "spring", _catalog, NoSkills, _bag, yields), Is.EqualTo(CraftResult.Success));
            Assert.That(_bag.Count("craft_pickaxe"), Is.EqualTo(1));
        }

        [Test]
        public void Recipe_checks_skills_materials_and_reusable_tools_before_consumption()
        {
            CraftRecipe recipe = Recipe("recipe_linen_outfit"); Add("craft_linen", 2); Add("craft_dye", 1);
            Assert.That(CraftRules.TryCraft(recipe, NoSkills, _bag), Is.EqualTo(CraftResult.MissingSkill));
            Assert.That(CraftRules.TryCraft(recipe, AllSkills, _bag), Is.EqualTo(CraftResult.MissingTool));
            Assert.That(_bag.Count("craft_linen"), Is.EqualTo(2)); Add("craft_needle", 1);
            Assert.That(CraftRules.TryCraft(recipe, AllSkills, _bag), Is.EqualTo(CraftResult.Success));
            Assert.That(_bag.Count("craft_needle"), Is.EqualTo(1)); Assert.That(_bag.Count("craft_linen_outfit"), Is.EqualTo(1));
            Assert.That(CraftRules.TryCraft(recipe, AllSkills, _bag), Is.EqualTo(CraftResult.MissingMaterials));
            Assert.Throws<ContractException>(() => CraftRules.CanCraft(null, AllSkills, _bag));
        }

        private static readonly GripTuning Grips = new GripTuning(35, 25);
        private static readonly GripMode[] TwoHand = { GripMode.TwoHanded };
        private static readonly GripMode[] Dual = { GripMode.DualWield };
        private static readonly GripMode[] Shield = { GripMode.OneHandShield };

        private static CraftCatalog GearCatalog()
        {
            JArray items = JArray.Parse(Data("craft-items"));
            foreach (string json in new[]
            {
                @"{ ""id"": ""test_greatsword"", ""category"": ""equipment"", ""sources"": [], ""utility"": ""none"", ""quantity"": 1, ""season"": ""all"",
                    ""equipment"": { ""kind"": ""two_handed"", ""target"": ""player"", ""player"": { ""max_hp_percent"": 0, ""move_speed_percent"": 0, ""roll_cooldown_percent"": 0 },
                    ""creature_effects"": [ { ""type"": ""range_mod_percent"", ""params"": { ""delta"": 10 } } ],
                    ""weapon"": { ""element"": ""fire"", ""element_mastery"": 20, ""power_permille"": 1000, ""speed_permille"": 900 } } }",
                @"{ ""id"": ""test_dagger"", ""category"": ""equipment"", ""sources"": [], ""utility"": ""none"", ""quantity"": 1, ""season"": ""all"",
                    ""equipment"": { ""kind"": ""one_handed"", ""target"": ""player"", ""player"": { ""max_hp_percent"": 0, ""move_speed_percent"": 0, ""roll_cooldown_percent"": 0 },
                    ""creature_effects"": [], ""weapon"": { ""element"": ""water"", ""element_mastery"": 5, ""power_permille"": 900, ""speed_permille"": 1100 } } }",
                @"{ ""id"": ""test_shield"", ""category"": ""equipment"", ""sources"": [], ""utility"": ""none"", ""quantity"": 1, ""season"": ""all"",
                    ""equipment"": { ""kind"": ""shield"", ""target"": ""player"", ""player"": { ""max_hp_percent"": 5, ""move_speed_percent"": 0, ""roll_cooldown_percent"": 0, ""yin_defense"": 30, ""yang_defense"": 12 },
                    ""creature_effects"": [ { ""type"": ""resist_mod"", ""params"": { ""delta"": 5, ""element"": ""earth"" } } ] } }",
            }) items.Add(JObject.Parse(json));
            return new CraftCatalog(items.ToString(), Data("craft-recipes"),
                @"[{ ""species"": ""s_two"", ""grips"": [""two_handed""] }]");
        }

        [Test]
        public void Equipment_reserves_copies_and_refuses_creatures_wrong_slot_and_overflowing_returns()
        {
            var gear = new EquipmentLoadout(); Add("craft_iron_blade", 2);
            Assert.That(gear.TryEquip(1, "craft_iron_blade", "main_hand", Dual, _catalog, _bag), Is.False, "equipment is player-only");
            Assert.That(gear.TryEquip(0, "craft_iron_blade", "upper", EquipmentRules.PlayerGrips, _catalog, _bag), Is.False, "a weapon does not fit armor");
            Assert.That(gear.TryEquip(0, "craft_iron_blade", "main_hand", TwoHand, _catalog, _bag), Is.False, "grip must permit one hand");
            Assert.That(gear.TryEquip(0, "craft_iron_blade", "main_hand", EquipmentRules.PlayerGrips, _catalog, _bag), Is.True);
            Assert.That(_bag.Count("craft_iron_blade"), Is.EqualTo(1));
            Add("craft_iron_blade", int.MaxValue - 1);
            Assert.That(gear.TryUnequip(0, "main_hand", _bag), Is.False);
            Assert.That(gear.Snapshot().Count, Is.EqualTo(1));
            Assert.That(_bag.TryExchange(new[] { new CraftStack("craft_iron_blade", 1) }, Empty), Is.True);
            Assert.That(gear.TryUnequip(0, "main_hand", _bag), Is.True);
            Assert.That(_bag.Count("craft_iron_blade"), Is.EqualTo(int.MaxValue));
            Assert.Throws<ContractException>(() => gear.Restore(new[] { new EquippedItem(0, "upper", "a"), new EquippedItem(0, "upper", "b") }));
            Assert.Throws<ContractException>(() => new EquippedItem(0, "armor", "a"));
            Assert.Throws<ContractException>(() => gear.TryEquip(0, "craft_iron_blade", "main_hand", null, _catalog, _bag));
        }

        [Test]
        public void Two_handed_weapon_frees_the_off_hand_and_off_hand_displaces_it()
        {
            CraftCatalog catalog = GearCatalog(); var gear = new EquipmentLoadout();
            Add("craft_iron_blade", 2); Add("test_greatsword", 1); Add("test_shield", 1);
            IReadOnlyCollection<GripMode> both = EquipmentRules.PlayerGrips;
            Assert.That(gear.TryEquip(0, "craft_iron_blade", "main_hand", both, catalog, _bag), Is.True);
            Assert.That(gear.TryEquip(0, "test_shield", "off_hand", both, catalog, _bag), Is.True);
            Assert.That(gear.TryEquip(0, "craft_iron_blade", "off_hand", new[] { GripMode.OneHandShield }, catalog, _bag), Is.False, "two blades need dual wield");
            Assert.That(gear.TryEquip(0, "test_greatsword", "main_hand", both, catalog, _bag), Is.True);
            Assert.That(gear.ItemIn(0, "main_hand"), Is.EqualTo("test_greatsword"));
            Assert.That(gear.ItemIn(0, "off_hand"), Is.Null);
            Assert.That(_bag.Count("craft_iron_blade"), Is.EqualTo(2)); Assert.That(_bag.Count("test_shield"), Is.EqualTo(1));
            Assert.That(gear.TryEquip(0, "test_shield", "off_hand", both, catalog, _bag), Is.True);
            Assert.That(gear.ItemIn(0, "main_hand"), Is.Null, "a shield displaces the two-handed weapon");
            Assert.That(_bag.Count("test_greatsword"), Is.EqualTo(1));
            Add("test_shield", int.MaxValue);
            Assert.That(gear.TryEquip(0, "craft_iron_blade", "main_hand", both, catalog, _bag), Is.True);
            Assert.That(gear.TryEquip(0, "test_greatsword", "main_hand", both, catalog, _bag), Is.False, "full bag cannot take back the displaced shield");
            Assert.That(gear.ItemIn(0, "main_hand"), Is.EqualTo("craft_iron_blade"));
            Assert.That(gear.ItemIn(0, "off_hand"), Is.EqualTo("test_shield"));
        }

        [Test]
        public void Required_grips_cover_every_hand_pair()
        {
            Assert.That(EquipmentRules.RequiredGrips(null, null), Is.Null);
            Assert.That(EquipmentRules.RequiredGrips(EquipmentKind.TwoHanded, null), Is.EqualTo(TwoHand));
            Assert.That(EquipmentRules.RequiredGrips(EquipmentKind.TwoHanded, EquipmentKind.Shield), Is.Empty);
            Assert.That(EquipmentRules.RequiredGrips(EquipmentKind.OneHanded, EquipmentKind.OneHanded), Is.EqualTo(Dual));
            Assert.That(EquipmentRules.RequiredGrips(null, EquipmentKind.OneHanded), Is.EqualTo(Dual));
            Assert.That(EquipmentRules.RequiredGrips(EquipmentKind.OneHanded, EquipmentKind.Shield), Is.EqualTo(Shield));
            Assert.That(EquipmentRules.RequiredGrips(null, EquipmentKind.Shield), Is.EqualTo(Shield));
            Assert.That(EquipmentRules.RequiredGrips(EquipmentKind.OneHanded, null), Is.EquivalentTo(new[] { GripMode.DualWield, GripMode.OneHandShield }));
        }

        [Test]
        public void Collect_builds_weapon_loadouts_from_grips()
        {
            CraftCatalog catalog = GearCatalog();
            WeaponLoadout Weapons(params EquippedItem[] e) => EquipmentRules.Collect(0, e, catalog, EquipmentRules.PlayerGrips, Grips).Weapons;
            WeaponLoadout two = Weapons(new EquippedItem(0, "main_hand", "test_greatsword"));
            Assert.That(two.HandCount, Is.EqualTo(1)); Assert.That(two.PowerBonusPercent, Is.EqualTo(35));
            Assert.That(two.PowerPermille(two.First), Is.EqualTo(1350));
            WeaponLoadout dual = Weapons(new EquippedItem(0, "main_hand", "craft_iron_blade"), new EquippedItem(0, "off_hand", "test_dagger"));
            Assert.That(dual.HandCount, Is.EqualTo(2)); Assert.That(dual.SpeedBonusPercent, Is.EqualTo(25));
            Assert.That(dual.Hand(0).Element, Is.EqualTo(Element.Metal)); Assert.That(dual.Hand(1).Element, Is.EqualTo(Element.Water));
            Assert.That(dual.SpeedPermille(dual.Hand(1)), Is.EqualTo(1375));
            WeaponLoadout shield = Weapons(new EquippedItem(0, "main_hand", "craft_iron_blade"), new EquippedItem(0, "off_hand", "test_shield"));
            Assert.That(shield.HasShield && shield.HandCount == 1 && shield.PowerBonusPercent == 0 && shield.SpeedBonusPercent == 0, Is.True);
        }

        [Test]
        public void Hands_outside_the_wearer_grips_give_nothing_but_armor_still_counts()
        {
            CraftCatalog catalog = GearCatalog();
            var entries = new[] { new EquippedItem(0, "main_hand", "test_greatsword"), new EquippedItem(0, "upper", "craft_down_coat") };
            EquipmentModifiers ok = EquipmentRules.Collect(0, entries, catalog, TwoHand, Grips);
            Assert.That(ok.HandsValid, Is.True); Assert.That(ok.CreatureEffects.Count, Is.EqualTo(2));
            EquipmentModifiers bad = EquipmentRules.Collect(0, entries, catalog, Dual, Grips);
            Assert.That(bad.HandsValid, Is.False); Assert.That(bad.Weapons.HandCount, Is.Zero);
            Assert.That(bad.CreatureEffects.Count, Is.EqualTo(1), "armor still applies");
            EquipmentModifiers wrongWearer = EquipmentRules.Collect(1, new[] { new EquippedItem(1, "upper", "craft_down_coat") }, catalog, EquipmentRules.PlayerGrips, Grips);
            Assert.That(wrongWearer.CreatureEffects.Count + wrongWearer.PlayerHpPercent + wrongWearer.PlayerYinDefence, Is.Zero,
                "a save whose wearer no longer matches gives nothing instead of locking the lobby");
            Assert.That(catalog.GripsOf("unknown"), Is.Empty);
            Assert.Throws<ContractException>(() => EquipmentRules.Collect(0, entries, catalog, null, Grips));
        }

        [Test]
        public void Player_takes_weapons_shield_and_armor_effects_across_all_seven_slots()
        {
            CraftCatalog catalog = GearCatalog();
            var entries = new[]
            {
                new EquippedItem(0, "main_hand", "craft_iron_blade"),
                new EquippedItem(0, "off_hand", "test_shield"),
                new EquippedItem(0, "head", "craft_iron_helm"),
                new EquippedItem(0, "upper", "craft_iron_guard"),
                new EquippedItem(0, "hands", "craft_iron_gloves"),
            };
            EquipmentModifiers mods = EquipmentRules.Collect(0, entries, catalog, EquipmentRules.PlayerGrips, Grips);
            Assert.That(mods.PlayerHpPercent, Is.GreaterThanOrEqualTo(20));
            Assert.That(mods.PlayerYinDefence, Is.GreaterThan(30), "shield and armor defence reach the player");
            Assert.That(mods.PlayerYangDefence, Is.GreaterThan(12));
            Assert.That(mods.Weapons.HasShield, Is.True);
            Assert.That(mods.Weapons.HandCount, Is.EqualTo(1));
            Assert.That(mods.CreatureEffects.Count, Is.GreaterThanOrEqualTo(2));
        }

        [Test]
        public void Equipment_stats_apply_without_changing_roll_duration_or_granting_retired_item_bonuses()
        {
            EquipmentModifiers Collect(params EquippedItem[] e) => EquipmentRules.Collect(0, e, _catalog, EquipmentRules.PlayerGrips, Grips);
            var baseline = new PlayerVitalsConfig(100, 300, 200, 1000);
            PlayerVitalsConfig modified = EquipmentRules.ApplyPlayer(baseline,
                Collect(new EquippedItem(0, "upper", "craft_iron_guard"), new EquippedItem(0, "accessory", "craft_gem_pendant")));
            Assert.That(modified.MaxHp, Is.GreaterThan(baseline.MaxHp));
            Assert.That(modified.RollCooldownMs, Is.LessThan(baseline.RollCooldownMs));
            Assert.That(modified.RollDurationMs, Is.EqualTo(baseline.RollDurationMs));
            Assert.That(EquipmentRules.ApplyPlayer(baseline, Collect(new EquippedItem(0, "upper", "retired_outfit"))).MaxHp, Is.EqualTo(baseline.MaxHp));
            Assert.That(EquipmentRules.ApplyPlayer(baseline, Collect(new EquippedItem(0, "upper", "craft_iron_blade"))).MaxHp,
                Is.EqualTo(baseline.MaxHp), "a known item saved in a slot it no longer fits gives nothing");
            EquipmentModifiers misplacedHand = Collect(new EquippedItem(0, "main_hand", "craft_iron_guard"));
            Assert.That(misplacedHand.HandsValid, Is.True); Assert.That(misplacedHand.Weapons.HandCount, Is.Zero);
            Assert.Throws<InvalidDataException>(() => Collect(new EquippedItem(0, "upper", "craft_iron_guard"), new EquippedItem(0, "upper", "craft_iron_blade")), "duplicate slots still refuse");
        }

        // REQ: docs/design/crafting.md#武器數值模型 — weapon_type names one of the sixteen types; its hands and range must agree.
        [Test]
        public void Weapon_type_is_read_and_must_match_hands_and_range()
        {
            Assert.That(_catalog.TryGetItem("craft_iron_blade", out CraftItem tagged), Is.True);
            Assert.That(tagged.Equipment.HasWeaponType, Is.True);
            Assert.That(tagged.Equipment.WeaponType, Is.EqualTo(WeaponType.SwordScimitar));

            JArray items = JArray.Parse(Data("craft-items"));
            JToken blade = null; foreach (JToken i in items) if ((string)i["id"] == "craft_iron_blade") blade = i;
            JObject weapon = (JObject)blade["equipment"]["weapon"];
            weapon.Remove("weapon_type");
            Assert.That(new CraftCatalog(items.ToString(), Data("craft-recipes")).TryGetItem("craft_iron_blade", out CraftItem plain) &&
                !plain.Equipment.HasWeaponType, Is.True, "weapon_type is optional");
            foreach (string bad in new[] { "greatsword", "longbow", "sword", "Sword_1h" })
            {
                weapon["weapon_type"] = bad;
                Assert.Throws<InvalidDataException>(() => new CraftCatalog(items.ToString(), Data("craft-recipes")), bad);
            }
            weapon["weapon_type"] = "javelin";
            weapon["range"] = "ranged";
            Assert.That(new CraftCatalog(items.ToString(), Data("craft-recipes")).TryGetItem("craft_iron_blade", out CraftItem thrown) &&
                thrown.Equipment.WeaponType == WeaponType.Javelin, Is.True);
        }

        [Test]
        public void Catalog_allows_player_bonuses_on_weapons_and_rejects_weapon_data_on_wrong_kind()
        {
            JArray items = JArray.Parse(Data("craft-items"));
            JToken blade = null; foreach (JToken i in items) if ((string)i["id"] == "craft_iron_blade") blade = i;
            blade["equipment"]["player"]["max_hp_percent"] = 5;
            Assert.That(new CraftCatalog(items.ToString(), Data("craft-recipes")).TryGetItem("craft_iron_blade", out CraftItem modified) &&
                modified.Equipment.PlayerHpPercent == 5, Is.True, "player weapons may carry player stat bonuses");
            blade["equipment"]["kind"] = "upper";
            Assert.Throws<InvalidDataException>(() => new CraftCatalog(items.ToString(), Data("craft-recipes")));
            blade["equipment"]["kind"] = "one_handed"; ((JObject)blade["equipment"]).Remove("weapon");
            Assert.Throws<InvalidDataException>(() => new CraftCatalog(items.ToString(), Data("craft-recipes")));
            foreach (string grips in new[] { @"[{""species"":""a"",""grips"":[]}]", @"[{""species"":""a"",""grips"":[""two_handed"",""one_hand_shield""]}]",
                @"[{""species"":""a"",""grips"":[""dual_wield"",""dual_wield""]}]", @"[{""species"":""a"",""grips"":[""sword""]}]",
                @"[{""species"":""a"",""grips"":[""dual_wield""]},{""species"":""a"",""grips"":[""two_handed""]}]" })
                Assert.Throws<InvalidDataException>(() => new CraftCatalog(Data("craft-items"), Data("craft-recipes"), grips));
        }

        [Test]
        public void Legacy_slots_migrate_and_unknown_ones_do_not()
        {
            Assert.That(EquipmentSlots.MigrateLegacy("weapon"), Is.EqualTo("main_hand"));
            Assert.That(EquipmentSlots.MigrateLegacy("armor"), Is.EqualTo("upper"));
            Assert.That(EquipmentSlots.MigrateLegacy("accessory"), Is.EqualTo("accessory"));
            Assert.That(EquipmentSlots.MigrateLegacy("hat"), Is.Null);
        }

        [Test]
        public void Shipped_grips_cover_every_staged_species_with_one_grip_and_distinct_starter_grips()
        {
            var catalog = new CraftCatalog(Data("craft-items"), Data("craft-recipes"), Data("craft-grips"));
            foreach (string sun in new[] { "sun_mirror_chick", "sun_heliostat_heron", "sun_array_skyheron", "sun_solpip_fox", "sun_trisol_fox", "sun_hexarose_fox", "sun_solakitsune_overload" })
                Assert.That(catalog.GripsOf(sun), Is.EqualTo(new[] { GripMode.OneHandShield }));
            foreach (string moon in new[] { "moon_night_pup", "moon_shade_wolf", "moon_longnight_wolf", "moon_umbraboa_serpent", "moon_lunaveil_serpent", "moon_ouroshade_serpent", "moon_noctoboros_overload" })
                Assert.That(catalog.GripsOf(moon), Is.EqualTo(new[] { GripMode.DualWield }));
            foreach (string star in new[] { "star_blaze_foal", "star_storm_colt", "star_skyhoof_steed", "star_hatcalf_elephant", "star_volttusk_elephant", "star_tetracloud_elephant", "star_astrodra_overload" })
                Assert.That(catalog.GripsOf(star), Is.EqualTo(new[] { GripMode.TwoHanded }));
        }

        [Test]
        public void Partner_equipment_scales_each_effect_to_a_quarter_rounding_away_from_zero()
        {
            EffectSpec Scale(int delta) => EquipmentRules.ScalePartner(
                new EffectSpec(EffectType.ResistMod, false, Element.Ice, delta, 0, 1));
            Assert.That(Scale(15).Delta, Is.EqualTo(4));
            Assert.That(Scale(10).Delta, Is.EqualTo(3));
            Assert.That(Scale(5).Delta, Is.EqualTo(2));
            Assert.That(Scale(4).Delta, Is.EqualTo(1));
            Assert.That(Scale(1).Delta, Is.EqualTo(1));
            Assert.That(Scale(-5).Delta, Is.EqualTo(-2));
            Assert.That(Scale(0).Delta, Is.EqualTo(0));
            Assert.That(Scale(100).Delta, Is.EqualTo(25));
            EffectSpec any = EquipmentRules.ScalePartner(new EffectSpec(EffectType.CdModPercent, true, default, -5, 0, 2));
            Assert.That(any.AnyElement && any.MaxStacks == 2 && any.Type == EffectType.CdModPercent, Is.True);
            Assert.Throws<ContractException>(() => EquipmentRules.ScalePartner(
                new EffectSpec(EffectType.HealPercentMaxHp, false, default, 0, 10, 1)));
        }

        [Test]
        public void Catalog_refuses_bad_references_and_duplicate_ids()
        {
            JArray items = JArray.Parse(Data("craft-items")); items.Add(items[0].DeepClone());
            Assert.Throws<InvalidDataException>(() => new CraftCatalog(items.ToString(), Data("craft-recipes")));
            JArray recipes = JArray.Parse(Data("craft-recipes")); recipes[0]["costs"][0]["item"] = "missing_item";
            Assert.Throws<InvalidDataException>(() => new CraftCatalog(Data("craft-items"), recipes.ToString()));
            Assert.Throws<InvalidDataException>(() => new CraftCatalog("[{", "[]"));
            Assert.Throws<ContractException>(() => new CraftCatalog(null, "[]"));
        }

        [Test]
        public void Capture_vessels_parse_tiered_and_advanced_specs_and_require_inventory_stock()
        {
            const string itemsJson = @"
            [
              { ""id"": ""raw_ore"", ""category"": ""raw"", ""sources"": [], ""utility"": ""none"", ""quantity"": 1, ""season"": ""all"" },
              { ""id"": ""basic_card_t2"", ""category"": ""capture"", ""sources"": [], ""utility"": ""none"", ""quantity"": 1, ""season"": ""all"",
                ""capture"": { ""mode"": ""basic"", ""tier"": ""adolescent"", ""base_percent"": 55 } },
              { ""id"": ""adv_card_fire"", ""category"": ""capture"", ""sources"": [], ""utility"": ""none"", ""quantity"": 1, ""season"": ""all"",
                ""capture"": { ""mode"": ""advanced"", ""element"": ""fire"", ""base_percent"": 50, ""advanced_bonus_percent"": 25 } }
            ]";
            const string recipesJson = @"
            [
              { ""id"": ""recipe_adv_card_fire"", ""utility"": ""forage_berries"", ""costs"": [{ ""item"": ""raw_ore"", ""quantity"": 1 }], ""gains"": [{ ""item"": ""adv_card_fire"", ""quantity"": 1 }] }
            ]";
            var catalog = new CraftCatalog(itemsJson, recipesJson);
            Assert.That(catalog.TryGetItem("basic_card_t2", out CraftItem basic), Is.True);
            Assert.That(basic.Capture.Mode, Is.EqualTo("basic"));
            Assert.That(basic.Capture.Tier, Is.EqualTo(CreatureStage.Adolescent));
            Assert.That(basic.Capture.BasePercent, Is.EqualTo(55));

            Assert.That(catalog.TryGetItem("adv_card_fire", out CraftItem adv), Is.True);
            Assert.That(adv.Capture.Mode, Is.EqualTo("advanced"));
            Assert.That(adv.Capture.TerrainElement, Is.EqualTo(Element.Fire));
            Assert.That(adv.Capture.AdvancedBonusPercent, Is.EqualTo(25));
            Assert.That(adv.Capture.CraftedOnly, Is.True);

            var bag = new CraftInventory();
            Assert.That(CraftRules.TryConsumeCaptureVessel(adv, bag), Is.EqualTo(CraftResult.MissingMaterials));
            Assert.That(bag.TryExchange(Empty, new[] { new CraftStack("raw_ore", 1) }), Is.True);
            Assert.That(CraftRules.TryCraft(catalog.Recipes[0], AllSkills, bag), Is.EqualTo(CraftResult.Success));
            Assert.That(CraftRules.TryConsumeCaptureVessel(adv, bag), Is.EqualTo(CraftResult.Success));
            Assert.That(bag.Count("adv_card_fire"), Is.Zero);

            Assert.That(catalog.TryGetItem("raw_ore", out CraftItem raw), Is.True);
            Assert.Throws<ContractException>(() => CraftRules.TryConsumeCaptureVessel(raw, bag));

            const string badCapture = @"[{ ""id"": ""bad_cap"", ""category"": ""raw"", ""sources"": [], ""utility"": ""none"", ""quantity"": 1, ""season"": ""all"",
                ""capture"": { ""mode"": ""advanced"", ""element"": ""fire"", ""base_percent"": 50, ""advanced_bonus_percent"": 20 } }]";
            Assert.Throws<InvalidDataException>(() => new CraftCatalog(badCapture, "[]"));
        }

        // REQ: destructibles.md#傷害 擊倒＝收成 (Q-C77).
        [Test]
        public void Knockdown_harvest_uses_only_caster_skills_spends_the_node_and_reports_a_full_bag()
        {
            var gathering = new CraftGathering();
            var yields = new List<CraftStack>();
            var forage = new[] { FieldUtility.ForageBerries };
            Assert.That(gathering.HarvestOnKnockdown(1, "log", "spring", _catalog, new FieldUtility[0], _bag, yields),
                Is.EqualTo(CraftResult.MissingSkill));
            Assert.That(yields, Is.Empty);
            Assert.That(gathering.HarvestOnKnockdown(1, "log", "spring", _catalog, forage, _bag, yields), Is.EqualTo(CraftResult.Success),
                "a refused harvest did not spend the node");
            Assert.That(yields, Is.Not.Empty);
            foreach (CraftStack stack in yields) Assert.That(_bag.Count(stack.Id), Is.GreaterThanOrEqualTo(stack.Quantity));
            Assert.That(gathering.HarvestOnKnockdown(1, "log", "spring", _catalog, forage, _bag, yields), Is.EqualTo(CraftResult.Depleted));
            Assert.That(gathering.Preview(1, "log", "spring", _catalog, forage, _bag, yields), Is.EqualTo(CraftResult.Depleted),
                "the knockdown harvest is the node's one harvest");

            // Capacity is int.MaxValue per id: one stack just below it leaves no room for the harvest.
            var full = new CraftInventory();
            Assert.That(full.TryExchange(Empty, new[] { new CraftStack("raw_timber", int.MaxValue - 1) }), Is.True);
            Assert.That(gathering.HarvestOnKnockdown(100, "log", "spring", _catalog, forage, full, yields), Is.EqualTo(CraftResult.CapacityExceeded));
            Assert.That(yields, Is.Not.Empty, "the caller drops these on the ground");
            Assert.That(full.Count("raw_timber"), Is.EqualTo(int.MaxValue - 1), "inventory unchanged");
            Assert.That(gathering.Preview(100, "log", "spring", _catalog, forage, full, yields), Is.EqualTo(CraftResult.Depleted));
            Assert.That(gathering.HarvestOnKnockdown(5, "no_such_source", "spring", _catalog, forage, _bag, yields), Is.EqualTo(CraftResult.NoResource));
            foreach (string tree in new[] { "broadleaf", "conifer", "umbrella", "swamp_tree" })
            {
                Assert.That(gathering.HarvestOnKnockdown(200 + tree.Length, tree, "spring", _catalog, forage, _bag, yields),
                    Is.EqualTo(CraftResult.Success), tree + " is a timber source");
                Assert.That(yields.Exists(y => y.Id == "raw_timber"), Is.True, tree);
            }
            Assert.Throws<ContractException>(() => gathering.HarvestOnKnockdown(-1, "log", "spring", _catalog, forage, _bag, yields));
            Assert.Throws<ContractException>(() => gathering.HarvestOnKnockdown(2, "log", "monsoon", _catalog, forage, _bag, yields));
            Assert.Throws<ContractException>(() => gathering.HarvestOnKnockdown(2, "log", "spring", _catalog, null, _bag, yields));
        }

        [Test]
        public void Fist_katar_parses_shares_unarmed_anim_group_and_only_sword_shield_guards_attack()
        {
            Assert.That(_catalog.TryGetItem("craft_fist_katar", out CraftItem fistItem), Is.True);
            Assert.That(fistItem.Equipment.HasWeaponType, Is.True);
            Assert.That(fistItem.Equipment.WeaponType, Is.EqualTo(WeaponType.FistKatar));
            Assert.That(fistItem.Equipment.Weapon.AnimGroup, Is.EqualTo(WeaponAnimGroup.UnarmedFist));

            CraftCatalog gearCatalog = GearCatalog();
            Assert.That(gearCatalog.TryGetItem("craft_iron_blade", out CraftItem swordItem), Is.True);
            Assert.That(swordItem.Equipment.Weapon.AnimGroup, Is.EqualTo(WeaponAnimGroup.Sword1H));

            var combinedItems = JArray.Parse(Data("craft-items"));
            foreach (JToken t in JArray.Parse(gearCatalog == null ? "[]" : "[]")) combinedItems.Add(t);
            var shieldJson = JObject.Parse(
                @"{ ""id"": ""test_shield"", ""category"": ""equipment"", ""sources"": [], ""utility"": ""none"", ""quantity"": 1, ""season"": ""all"",
                  ""equipment"": { ""kind"": ""shield"", ""target"": ""player"",
                    ""player"": { ""max_hp_percent"": 0, ""move_speed_percent"": 0, ""roll_cooldown_percent"": 0 }, ""creature_effects"": [] } }");
            combinedItems.Add(shieldJson);
            var fullCatalog = new CraftCatalog(combinedItems.ToString(), "[]");

            WeaponLoadout swordShield = EquipmentRules.Collect(0,
                new[] { new EquippedItem(0, "main_hand", "craft_iron_blade"), new EquippedItem(0, "off_hand", "test_shield") },
                fullCatalog, EquipmentRules.PlayerGrips, Grips).Weapons;
            Assert.That(swordShield.CanAttackWhileBlocking, Is.True);

            WeaponLoadout fistShield = EquipmentRules.Collect(0,
                new[] { new EquippedItem(0, "main_hand", "craft_fist_katar"), new EquippedItem(0, "off_hand", "test_shield") },
                fullCatalog, EquipmentRules.PlayerGrips, Grips).Weapons;
            Assert.That(fistShield.PrimaryAnimGroup, Is.EqualTo(WeaponAnimGroup.UnarmedFist));
            Assert.That(fistShield.CanAttackWhileBlocking, Is.False);
        }

        // REQ: crafting.md#製造擴充, combat.md#格擋 (Q-A41).
        [TestCase("craft_spiked_shield", ShieldType.Spiked, ShieldTrait.Thorns)]
        [TestCase("craft_mirror_shield", ShieldType.Mirror, ShieldTrait.Mirror)]
        [TestCase("craft_pavise", ShieldType.Pavise, ShieldTrait.Planted)]
        [TestCase("craft_grimoire", ShieldType.Grimoire, ShieldTrait.None)]
        public void Special_shields_carry_their_block_mechanic_into_the_loadout(string id, ShieldType type, ShieldTrait trait)
        {
            Assert.That(_catalog.TryGetItem(id, out CraftItem item), Is.True);
            Assert.That(item.Equipment.Kind, Is.EqualTo(EquipmentKind.Shield));
            Assert.That(item.Equipment.HasShieldType, Is.True);
            Assert.That(item.Equipment.ShieldType, Is.EqualTo(type));
            Assert.That(CraftingExpansionRules.ShieldTraitFor(type), Is.EqualTo(trait));
            WeaponLoadout held = EquipmentRules.Collect(0, new[] { new EquippedItem(0, "off_hand", id) }, _catalog,
                EquipmentRules.PlayerGrips, Grips).Weapons;
            Assert.That(held.HasShield, Is.True);
            Assert.That(held.ShieldTrait, Is.EqualTo(trait));
        }

        // REQ: crafting.md#武器數值模型 (Q-A42) — the held hand carries the weapon type's mechanic into combat.
        [TestCase("craft_sickle_chain", "main_hand", WeaponTrait.Bleed)]
        [TestCase("craft_scythe", "main_hand", WeaponTrait.Bleed)]
        [TestCase("craft_blowgun", "main_hand", WeaponTrait.AilmentBoost)]
        [TestCase("craft_war_banner", "main_hand", WeaponTrait.BuffBoost)]
        [TestCase("craft_flail", "main_hand", WeaponTrait.BlockPierce)]
        [TestCase("craft_sling", "main_hand", WeaponTrait.StaggerBoost)]
        [TestCase("craft_harpoon_gun", "main_hand", WeaponTrait.Pull)]
        [TestCase("craft_boomerang", "main_hand", WeaponTrait.None)]
        [TestCase("craft_iron_blade", "main_hand", WeaponTrait.None)]
        public void Unconventional_weapons_carry_their_mechanic_into_the_loadout(string id, string slot, WeaponTrait trait)
        {
            Assert.That(_catalog.TryGetItem(id, out CraftItem item), Is.True);
            Assert.That(item.Equipment.Weapon.Trait, Is.EqualTo(trait));
            WeaponLoadout held = EquipmentRules.Collect(0, new[] { new EquippedItem(0, slot, id) }, _catalog,
                EquipmentRules.PlayerGrips, Grips).Weapons;
            Assert.That(held.HandCount, Is.EqualTo(1));
            Assert.That(held.First.Trait, Is.EqualTo(trait));
        }

        [Test]
        public void Shield_type_is_only_valid_on_a_shield_and_must_be_known()
        {
            Assert.Throws<ContractException>(() => CraftingExpansionRules.ShieldTraitFor((ShieldType)99));
            foreach ((string id, string type) in new[] { ("craft_iron_helm", "spiked"), ("craft_pavise", "kite") })
            {
                JArray items = JArray.Parse(Data("craft-items"));
                foreach (JToken row in items)
                    if ((string)row["id"] == id) row["equipment"]["shield_type"] = type;
                Assert.Throws<InvalidDataException>(() => new CraftCatalog(items.ToString(), Data("craft-recipes")), id);
            }
        }

        // REQ: docs/design/crafting.md#進階收服器皿配方 (P3-33)
        [TestCase("craft_vessel_metal", "recipe_vessel_metal", Element.Metal, "laboratory", "talisman_card")]
        [TestCase("craft_vessel_wood", "recipe_vessel_wood", Element.Wood, "rainforest", "glass_bead")]
        [TestCase("craft_vessel_water", "recipe_vessel_water", Element.Water, "deep_sea", "glass_bead")]
        [TestCase("craft_vessel_fire", "recipe_vessel_fire", Element.Fire, "volcano", "talisman_card")]
        [TestCase("craft_vessel_earth", "recipe_vessel_earth", Element.Earth, "cave", "glass_bead")]
        [TestCase("craft_vessel_ice", "recipe_vessel_ice", Element.Ice, "ice_cap", "glass_bead")]
        [TestCase("craft_vessel_wind", "recipe_vessel_wind", Element.Wind, "space", "talisman_card")]
        [TestCase("craft_vessel_thunder", "recipe_vessel_thunder", Element.Thunder, "tower", "talisman_card")]
        [TestCase("craft_vessel_light", "recipe_vessel_light", Element.Light, "temple", "talisman_card")]
        [TestCase("craft_vessel_shadow", "recipe_vessel_shadow", Element.Shadow, "labyrinth", "glass_bead")]
        public void Advanced_vessel_recipe_unlocks_by_trial_and_consumes_elemental_materials(
            string itemId, string recipeId, Element element, string trialId, string partnerKind)
        {
            Assert.That(_catalog.TryGetItem(itemId, out CraftItem item), Is.True);
            Assert.That(item.Category, Is.EqualTo("capture"));
            Assert.That(item.Capture, Is.Not.Null);
            Assert.That(item.Capture.Mode, Is.EqualTo("advanced"));
            Assert.That(item.Capture.TerrainElement, Is.EqualTo(element));
            Assert.That(item.Capture.AdvancedBonusPercent, Is.EqualTo(25));
            Assert.That(item.Capture.PartnerVesselKind, Is.EqualTo(partnerKind));
            Assert.That(item.Capture.CraftedOnly, Is.True);

            CraftRecipe recipe = null;
            foreach (CraftRecipe r in _catalog.Recipes)
                if (r.Id == recipeId) { recipe = r; break; }
            Assert.That(recipe, Is.Not.Null);
            Assert.That(recipe.RequiredTrial, Is.EqualTo(trialId));
            Assert.That(recipe.Utility, Is.EqualTo(FieldUtility.None));
            Assert.That(recipe.MaterialCosts.Count, Is.EqualTo(3));

            var bag = new CraftInventory();
            var mats = new Dictionary<(Element, int), int>
            {
                { (element, 1), 4 },
                { (element, 2), 2 },
                { (element, 3), 1 },
            };
            int CountMat(Element e, int t) => mats.TryGetValue((e, t), out int n) ? n : 0;
            bool ConsumeMat(IReadOnlyList<ElementMaterialCost> costs)
            {
                foreach (ElementMaterialCost c in costs)
                    if (CountMat(c.Element, c.Tier) < c.Quantity) return false;
                foreach (ElementMaterialCost c in costs)
                    mats[(c.Element, c.Tier)] -= c.Quantity;
                return true;
            }

            // Locked before completing the matching terrain trial (no life skill required).
            Assert.That(CraftRules.IsTrialRecipeUnlocked(recipe, Array.Empty<string>()), Is.False);
            Assert.That(CraftRules.CanCraft(recipe, Array.Empty<FieldUtility>(), bag, Array.Empty<string>(), CountMat),
                Is.EqualTo(CraftResult.Locked));

            // Unlocked after trial completion; crafts with no life skills and consumes elemental materials atomically.
            var trials = new[] { trialId };
            Assert.That(CraftRules.IsTrialRecipeUnlocked(recipe, trials), Is.True);
            Assert.That(CraftRules.CanCraft(recipe, Array.Empty<FieldUtility>(), bag, trials, CountMat),
                Is.EqualTo(CraftResult.Success));
            Assert.That(CraftRules.TryCraft(recipe, Array.Empty<FieldUtility>(), bag, _catalog, GearOrigin.Cradle, trials, CountMat, ConsumeMat),
                Is.EqualTo(CraftResult.Success));
            Assert.That(bag.Count(itemId), Is.EqualTo(1));
            Assert.That(CountMat(element, 1), Is.EqualTo(0));
            Assert.That(CountMat(element, 2), Is.EqualTo(0));
            Assert.That(CountMat(element, 3), Is.EqualTo(0));

            // Missing materials refuses without mutating bag.
            Assert.That(CraftRules.CanCraft(recipe, Array.Empty<FieldUtility>(), bag, trials, CountMat),
                Is.EqualTo(CraftResult.MissingMaterials));
            Assert.That(CraftRules.TryCraft(recipe, Array.Empty<FieldUtility>(), bag, _catalog, GearOrigin.Cradle, trials, CountMat, ConsumeMat),
                Is.EqualTo(CraftResult.MissingMaterials));
            Assert.That(bag.Count(itemId), Is.EqualTo(1));
        }
    }
}
