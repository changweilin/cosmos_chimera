using System.Collections.Generic;
using Cosmimera.Combat;
using Cosmimera.Core.Contracts;
using Cosmimera.Creatures;
using Cosmimera.GameData;
using NUnit.Framework;

namespace Cosmimera.Crafting.Tests
{
    public sealed class CraftingExpansionTests
    {
        private sealed class MapSpeciesLookup : ISpeciesLookup
        {
            private readonly Dictionary<string, SpeciesInfo> _map = new Dictionary<string, SpeciesInfo>();

            public void Add(string id, FieldUtility utility) =>
                _map[id] = new SpeciesInfo(id, "m_" + id, "t_" + id, CreatureStage.Juvenile, utility);

            public bool TryGet(string speciesId, out SpeciesInfo info) => _map.TryGetValue(speciesId, out info);
        }

        [Test]
        public void Cube_partner_grants_full_strength_element_and_top_three_resists()
        {
            var resist = new[] { 100, 100, 100, 150, 100, 130, 100, 100, 130, 100 };
            IReadOnlyList<EffectSpec> fx = CraftingExpansionRules.CubePartnerEffects(Element.Light, resist);

            Assert.That(fx.Count, Is.EqualTo(4));
            Assert.That(fx[0].Type, Is.EqualTo(EffectType.MasteryMod));
            Assert.That(fx[0].Element, Is.EqualTo(Element.Light));
            Assert.That(fx[0].Delta, Is.EqualTo(CraftingExpansionRules.AccessoryElementMastery));
            Assert.That(fx[1].Element, Is.EqualTo(Element.Fire));
            Assert.That(fx[2].Element, Is.EqualTo(Element.Ice), "tie 130 goes to the lower element index");
            Assert.That(fx[3].Element, Is.EqualTo(Element.Light));
            for (int i = 1; i < 4; i++)
            {
                Assert.That(fx[i].Type, Is.EqualTo(EffectType.ResistMod));
                Assert.That(fx[i].Delta, Is.EqualTo(CraftingExpansionRules.AccessoryResist), "no 25% partner share");
            }
        }

        [Test]
        public void Cube_partner_rejects_a_short_resist_table()
        {
            Assert.Throws<ContractException>(() => CraftingExpansionRules.CubePartnerEffects(Element.Fire, new int[9]));
        }

        [Test]
        public void First_magic_cube_unlocks_overload_only_while_second_onward_grants_partner_effects()
        {
            Assert.That(CraftingExpansionRules.CubeGrantsPartnerEffects(0), Is.False);
            Assert.That(CraftingExpansionRules.CubeGrantsPartnerEffects(1), Is.True);
            Assert.That(CraftingExpansionRules.CubeGrantsPartnerEffects(2), Is.True);
            Assert.Throws<ContractException>(() => CraftingExpansionRules.CubeGrantsPartnerEffects(-1));
        }

        [Test]
        public void Equipment_instance_holds_enchants_and_fashion_without_durability()
        {
            var item = new EquipmentInstance("iron_sword", 10, EquipmentKind.OneHanded);
            Assert.That(item.EnchantSlotCount, Is.EqualTo(CraftingExpansionRules.WeaponEnchantSlotCount));
            Assert.Throws<ContractException>(() => new EquipmentInstance("iron_sword", 0));
        }

        [Test]
        public void Crafting_utilities_respect_category_fallback_and_sub_partner_vessels()
        {
            var lookup = new MapSpeciesLookup();
            lookup.Add("sp_smelt_bead", FieldUtility.CraftSmeltFire);
            lookup.Add("sp_smelt_talisman", FieldUtility.CraftSmeltMetal);
            lookup.Add("sp_enchant_bead", FieldUtility.CraftEnchantLight);
            lookup.Add("sp_essence", FieldUtility.GatherEssence);

            Assert.That(FieldUtilityRules.GetKind(FieldUtility.CraftSmeltFire), Is.EqualTo(FieldUtilityKind.Trait));
            Assert.That(FieldUtilityRules.GetKind(FieldUtility.CraftSmeltMetal), Is.EqualTo(FieldUtilityKind.Move));
            Assert.That(FieldUtilityRules.GetKind(FieldUtility.GatherEssence), Is.EqualTo(FieldUtilityKind.Trait));

            var subs = new[]
            {
                new OwnedCreature(1, "sp_smelt_bead", VesselKind.GlassBead, 0),
                new OwnedCreature(2, "sp_smelt_talisman", VesselKind.GlassBead, 0),
                new OwnedCreature(3, "sp_enchant_bead", VesselKind.MagicCube, 0),
                new OwnedCreature(4, "sp_essence", VesselKind.GlassBead, 0),
            };
            HashSet<FieldUtility> team = FieldUtilityRules.CollectTeamUtilities(System.Array.Empty<OwnedCreature>(), subs, lookup);
            Assert.That(team.Contains(FieldUtility.CraftSmeltFire), Is.True);
            Assert.That(team.Contains(FieldUtility.CraftSmeltMetal), Is.True);
            Assert.That(team.Contains(FieldUtility.CraftEnchantLight), Is.True);
            Assert.That(team.Contains(FieldUtility.GatherEssence), Is.True);

            TeamUtilityModifiers mods = FieldUtilityRules.ComputeTeamModifiers(team);
            Assert.That(mods.CanGatherEssence, Is.True);

            Assert.That(CraftingExpansionRules.SatisfiesSkill(team, FieldUtility.CraftSmeltThunder), Is.True);
            Assert.That(CraftingExpansionRules.SatisfiesSkill(new[] { FieldUtility.CookFire }, FieldUtility.CraftSmeltMetal), Is.True);
            Assert.That(CraftingExpansionRules.SatisfiesSkill(new[] { FieldUtility.ScoutPotential }, FieldUtility.CraftEnchantShadow), Is.True);
            Assert.That(CraftingExpansionRules.SatisfiesSkill(new[] { FieldUtility.DropRateUp }, FieldUtility.GatherEssence), Is.True);
            Assert.That(CraftingExpansionRules.FallbackUtility(CraftSkillCategory.Enchant), Is.EqualTo(FieldUtility.ScoutPotential));
            Assert.That(FieldUtilityRules.VesselSupportsCraftingSkill(VesselKind.GlassBead), Is.True);
            Assert.That(FieldUtilityRules.VesselSupportsCraftingSkill(VesselKind.TalismanCard), Is.True);
            Assert.That(FieldUtilityRules.VesselSupportsCraftingSkill(VesselKind.MagicCube), Is.True);
        }

        [Test]
        public void Node_tier_drops_and_equipment_recipe_costs_match_flattened_curve()
        {
            Assert.That(CraftingExpansionRules.ProcessingInputRatio, Is.EqualTo(5));
            for (int i = 0; i < 30; i++)
            {
                Assert.That(CraftingExpansionRules.RollNodeMaterialTier(CraftMaterialTier.Tier1, 99UL, 10, i),
                    Is.EqualTo(CraftMaterialTier.Tier1));
                Assert.That(CraftingExpansionRules.RollNodeMaterialTier(CraftMaterialTier.Tier2, 99UL, 10, i),
                    Is.Not.EqualTo(CraftMaterialTier.Tier3));
            }

            Assert.That(CraftingExpansionRules.RollNodeMaterialTier(CraftMaterialTier.Tier3, 12345UL, 7, 3),
                Is.EqualTo(CraftingExpansionRules.RollNodeMaterialTier(CraftMaterialTier.Tier3, 12345UL, 7, 3)));

            Assert.That(CraftingExpansionRules.GetEquipmentRecipeCosts(CraftMaterialTier.Tier1, false), Is.EqualTo((4, 0, 0)));
            Assert.That(CraftingExpansionRules.GetEquipmentRecipeCosts(CraftMaterialTier.Tier2, false), Is.EqualTo((4, 4, 0)));
            Assert.That(CraftingExpansionRules.GetEquipmentRecipeCosts(CraftMaterialTier.Tier3, false), Is.EqualTo((0, 6, 4)));
            Assert.That(CraftingExpansionRules.GetEquipmentRecipeCosts(CraftMaterialTier.Tier3, true), Is.EqualTo((0, 12, 8)));
        }

        [Test]
        public void Three_choice_enchanting_is_deterministic_consumes_medium_and_allows_keeping_original()
        {
            string itemsJson = "[" +
                "{\"id\":\"craft_edge_sigil_t1\",\"category\":\"processed\",\"tier\":1,\"sources\":[],\"utility\":\"none\",\"quantity\":1,\"season\":\"all\"}," +
                "{\"id\":\"craft_ward_sigil_t1\",\"category\":\"processed\",\"tier\":1,\"sources\":[],\"utility\":\"none\",\"quantity\":1,\"season\":\"all\"}," +
                "{\"id\":\"craft_magic_stone\",\"category\":\"processed\",\"tier\":3,\"sources\":[],\"utility\":\"none\",\"quantity\":1,\"season\":\"all\"}," +
                "{\"id\":\"craft_bronze_sword\",\"category\":\"equipment\",\"tier\":1,\"sources\":[],\"utility\":\"none\",\"quantity\":1,\"season\":\"all\"," +
                "\"equipment\":{\"kind\":\"one_handed\",\"target\":\"player\",\"player\":{\"max_hp_percent\":0,\"move_speed_percent\":0,\"roll_cooldown_percent\":0},\"creature_effects\":[]," +
                "\"weapon\":{\"element\":\"metal\",\"element_mastery\":10,\"power_permille\":1000,\"speed_permille\":1000,\"range\":\"melee\",\"polarity\":\"balanced\",\"weapon_type\":\"sword_1h\"}}}," +
                "{\"id\":\"craft_iron_helm\",\"category\":\"equipment\",\"tier\":1,\"sources\":[],\"utility\":\"none\",\"quantity\":1,\"season\":\"all\"," +
                "\"equipment\":{\"kind\":\"head\",\"target\":\"player\",\"player\":{\"max_hp_percent\":5,\"move_speed_percent\":0,\"roll_cooldown_percent\":0},\"creature_effects\":[]}}," +
                "{\"id\":\"craft_gem_pendant\",\"category\":\"equipment\",\"tier\":3,\"sources\":[],\"utility\":\"none\",\"quantity\":1,\"season\":\"all\"," +
                "\"equipment\":{\"kind\":\"accessory\",\"target\":\"player\",\"player\":{\"max_hp_percent\":0,\"move_speed_percent\":0,\"roll_cooldown_percent\":0},\"creature_effects\":[]}}" +
                "]";
            var catalog = new CraftCatalog(itemsJson, "[]");
            var stock = new CraftInventory();
            stock.TryExchange(new CraftStack[0], new[]
            {
                new CraftStack("craft_bronze_sword", 1),
                new CraftStack("craft_iron_helm", 1),
                new CraftStack("craft_gem_pendant", 1),
                new CraftStack("craft_edge_sigil_t1", 2),
                new CraftStack("craft_ward_sigil_t1", 1),
                new CraftStack("craft_magic_stone", 1),
            });

            var loadout = new EquipmentLoadout();
            Assert.That(loadout.TryEquip(0, "craft_bronze_sword", EquipmentSlots.MainHand, EquipmentRules.PlayerGrips, catalog, stock), Is.True);
            Assert.That(loadout.TryEquip(0, "craft_iron_helm", EquipmentSlots.Head, EquipmentRules.PlayerGrips, catalog, stock), Is.True);
            Assert.That(loadout.TryEquip(0, "craft_gem_pendant", EquipmentSlots.Accessory, EquipmentRules.PlayerGrips, catalog, stock), Is.True);
            var utils = new[] { FieldUtility.CraftEnchantLight };

            // Weapon 3 distinct reproducible options
            Assert.That(catalog.TryGetItem("craft_bronze_sword", out CraftItem swordItem), Is.True);
            EnchantCandidate[] wA = CraftingExpansionRules.RollEnchantChoices(500UL, swordItem.Equipment, swordItem.Tier, 0, Element.Metal);
            EnchantCandidate[] wB = CraftingExpansionRules.RollEnchantChoices(500UL, swordItem.Equipment, swordItem.Tier, 0, Element.Metal);
            Assert.That(wA.Length, Is.EqualTo(CraftingExpansionRules.EnchantChoiceCount));
            Assert.That(wA[0].Effects[0], Is.EqualTo(wB[0].Effects[0]));
            Assert.That(wA[0].Effects[0].Type, Is.Not.EqualTo(wA[1].Effects[0].Type));
            Assert.That(wA[1].Effects[0].Type, Is.Not.EqualTo(wA[2].Effects[0].Type));
            Assert.That(wA[0].Effects[0].Type, Is.Not.EqualTo(wA[2].Effects[0].Type));

            // Armor 3 distinct options
            Assert.That(catalog.TryGetItem("craft_iron_helm", out CraftItem helmItem), Is.True);
            EnchantCandidate[] aChoices = CraftingExpansionRules.RollEnchantChoices(600UL, helmItem.Equipment, helmItem.Tier, 0, Element.Earth);
            Assert.That(aChoices.Length, Is.EqualTo(CraftingExpansionRules.EnchantChoiceCount));
            Assert.That(aChoices[0].Effects[0].Type, Is.Not.EqualTo(aChoices[1].Effects[0].Type));
            Assert.That(aChoices[1].Effects[0].Type, Is.Not.EqualTo(aChoices[2].Effects[0].Type));

            // Accessory 1 elemental + 2 distinct 3-resist options
            Assert.That(catalog.TryGetItem("craft_gem_pendant", out CraftItem accItem), Is.True);
            EnchantCandidate[] accChoices = CraftingExpansionRules.RollEnchantChoices(700UL, accItem.Equipment, accItem.Tier, 0, Element.Fire);
            int elemCount = 0;
            var resistSets = new List<HashSet<Element>>();
            for (int i = 0; i < accChoices.Length; i++)
            {
                if (accChoices[i].FloorElement.HasValue)
                {
                    elemCount++;
                    Assert.That(accChoices[i].FloorElement, Is.EqualTo(Element.Fire));
                }
                else
                {
                    var s = new HashSet<Element>();
                    foreach (EffectSpec e in accChoices[i].Effects) s.Add(e.Element);
                    Assert.That(s.Count, Is.EqualTo(3));
                    resistSets.Add(s);
                }
            }
            Assert.That(elemCount, Is.EqualTo(1));
            Assert.That(resistSets.Count, Is.EqualTo(2));
            Assert.That(resistSets[0].SetEquals(resistSets[1]), Is.False);

            // Missing skill refuses without consuming medium
            Assert.That(CraftingExpansionRules.TryBeginEnchantChoices(loadout, 0, EquipmentSlots.MainHand, 0,
                stock, catalog, System.Array.Empty<FieldUtility>(), 11UL, Element.Metal, out _), Is.False);
            Assert.That(stock.Count("craft_edge_sigil_t1"), Is.EqualTo(2));

            // First roll consumes 1 sigil and applies candidate #1
            Assert.That(CraftingExpansionRules.TryBeginEnchantChoices(loadout, 0, EquipmentSlots.MainHand, 0,
                stock, catalog, utils, 11UL, Element.Metal, out EnchantOffer offer1), Is.True);
            Assert.That(stock.Count("craft_edge_sigil_t1"), Is.EqualTo(1));
            Assert.That(offer1.HasExisting, Is.False);
            Assert.That(CraftingExpansionRules.TryCommitEnchantChoice(loadout, offer1, 1), Is.True);
            EffectSpec applied = loadout.TryGetEntry(0, EquipmentSlots.MainHand, out EquippedItem eqAfter1)
                ? eqAfter1.Enchants[0].Effects[0] : default;
            Assert.That(applied, Is.EqualTo(offer1.Candidates[1].Effects[0]));

            // Second roll snapshots existing affix and KeepOriginalChoice preserves it
            Assert.That(CraftingExpansionRules.TryBeginEnchantChoices(loadout, 0, EquipmentSlots.MainHand, 0,
                stock, catalog, utils, 22UL, Element.Metal, out EnchantOffer offer2), Is.True);
            Assert.That(stock.Count("craft_edge_sigil_t1"), Is.EqualTo(0));
            Assert.That(offer2.HasExisting, Is.True);
            Assert.That(offer2.Existing.Effects[0], Is.EqualTo(applied));
            Assert.That(CraftingExpansionRules.TryCommitEnchantChoice(loadout, offer2, CraftingExpansionRules.KeepOriginalChoice), Is.True);
            Assert.That(loadout.TryGetEntry(0, EquipmentSlots.MainHand, out EquippedItem eqAfterKeep)
                && eqAfterKeep.Enchants[0].Effects[0].Equals(applied), Is.True);

            // Out of mediums fails cleanly
            Assert.That(CraftingExpansionRules.TryBeginEnchantChoices(loadout, 0, EquipmentSlots.MainHand, 0,
                stock, catalog, utils, 33UL, Element.Metal, out _), Is.False);

            // Contracts
            Assert.Throws<ContractException>(() => CraftingExpansionRules.RollEnchantChoices(1UL, null, CraftMaterialTier.Tier1, 0, Element.Metal));
            Assert.Throws<ContractException>(() => CraftingExpansionRules.TryCommitEnchantChoice(loadout, offer2, -2));
            Assert.Throws<ContractException>(() => CraftingExpansionRules.TryCommitEnchantChoice(loadout, offer2, 3));
        }

        [Test]
        public void Six_stat_budgets_and_weapon_type_specs_match_crafting_design()
        {
            SixStatBonus w1 = CraftingExpansionRules.ComputeWeaponSixStats(CraftMaterialTier.Tier1, false, WeaponPolarity.Balanced);
            SixStatBonus w2h3 = CraftingExpansionRules.ComputeWeaponSixStats(CraftMaterialTier.Tier3, true, WeaponPolarity.Yang);
            SixStatBonus a3 = CraftingExpansionRules.ComputeArmorSixStats(CraftMaterialTier.Tier3, WeaponPolarity.Yin);

            Assert.That(w1.Total, Is.EqualTo(60));
            Assert.That(w2h3.Total, Is.EqualTo(360));
            Assert.That(w2h3.YangAtk, Is.GreaterThan(w2h3.YinAtk));
            Assert.That(a3.Total, Is.EqualTo(90));
            Assert.That(a3.YinDef, Is.GreaterThan(a3.YangDef));

            WeaponTypeSpec dagger = CraftingExpansionRules.GetWeaponTypeSpec(WeaponType.DaggerClaw);
            Assert.That((dagger.Range, dagger.IsTwoHanded, dagger.PowerPermille, dagger.SpeedPermille),
                Is.EqualTo((WeaponRange.Melee, false, 820, 1200)));
            WeaponTypeSpec cannon = CraftingExpansionRules.GetWeaponTypeSpec(WeaponType.HeavyCrossbowCannon);
            Assert.That((cannon.Range, cannon.IsTwoHanded, cannon.PowerPermille, cannon.SpeedPermille),
                Is.EqualTo((WeaponRange.Ranged, true, 1400, 750)));
            WeaponTypeSpec fist = CraftingExpansionRules.GetWeaponTypeSpec(WeaponType.FistKatar);
            Assert.That((fist.Range, fist.IsTwoHanded, fist.PowerPermille, fist.SpeedPermille),
                Is.EqualTo((WeaponRange.Melee, false, 780, 1260)));

            // REQ: crafting.md#武器數值模型 — the added types reuse an existing row's range, hands, speed and animation group;
            // a type with an extra mechanic pays with a lower base multiplier (Q-A42), the boomerang keeps the row's.
            (WeaponType added, WeaponType row)[] reused =
            {
                (WeaponType.Flail, WeaponType.Mace), (WeaponType.SickleChain, WeaponType.HandAxe),
                (WeaponType.Scythe, WeaponType.Greatsword), (WeaponType.WarBanner, WeaponType.SpearHalberd),
                (WeaponType.BoomerangChakram, WeaponType.Javelin), (WeaponType.Sling, WeaponType.HandCrossbow),
                (WeaponType.Blowgun, WeaponType.ThrowingBlade), (WeaponType.HarpoonGun, WeaponType.HeavyCrossbowCannon),
            };
            foreach ((WeaponType added, WeaponType row) in reused)
            {
                WeaponTypeSpec a = CraftingExpansionRules.GetWeaponTypeSpec(added), b = CraftingExpansionRules.GetWeaponTypeSpec(row);
                Assert.That((a.Range, a.IsTwoHanded, a.SpeedPermille), Is.EqualTo((b.Range, b.IsTwoHanded, b.SpeedPermille)), added.ToString());
                if (CraftingExpansionRules.WeaponTraitFor(added) == WeaponTrait.None)
                    Assert.That(a.PowerPermille, Is.EqualTo(b.PowerPermille), added.ToString());
                else
                    Assert.That(a.PowerPermille, Is.LessThan(b.PowerPermille), added + " pays for its mechanic");
            }
            Assert.That(CraftingExpansionRules.AnimGroupFor(WeaponType.Flail), Is.EqualTo(WeaponAnimGroup.Axe1H));
            Assert.That(CraftingExpansionRules.AnimGroupFor(WeaponType.SickleChain), Is.EqualTo(WeaponAnimGroup.Axe1H));
            Assert.That(CraftingExpansionRules.AnimGroupFor(WeaponType.Scythe), Is.EqualTo(WeaponAnimGroup.Sword2H));
            Assert.That(CraftingExpansionRules.AnimGroupFor(WeaponType.WarBanner), Is.EqualTo(WeaponAnimGroup.Spear2H));
            Assert.That(CraftingExpansionRules.AnimGroupFor(WeaponType.BoomerangChakram), Is.EqualTo(WeaponAnimGroup.DaggerWand1H));
            Assert.That(CraftingExpansionRules.AnimGroupFor(WeaponType.Sling), Is.EqualTo(WeaponAnimGroup.DaggerWand1H));
            Assert.That(CraftingExpansionRules.AnimGroupFor(WeaponType.Blowgun), Is.EqualTo(WeaponAnimGroup.DaggerWand1H));
            Assert.That(CraftingExpansionRules.AnimGroupFor(WeaponType.HarpoonGun), Is.EqualTo(WeaponAnimGroup.BowShieldOffhand));

            Assert.That(CraftingExpansionRules.AnimGroupFor(WeaponType.FistKatar), Is.EqualTo(WeaponAnimGroup.UnarmedFist));
            Assert.That(CraftingExpansionRules.AnimGroupFor(WeaponType.SwordScimitar), Is.EqualTo(WeaponAnimGroup.Sword1H));
            Assert.That(CraftingExpansionRules.AnimGroupFor(WeaponType.HandAxe), Is.EqualTo(WeaponAnimGroup.Axe1H));
            Assert.That(CraftingExpansionRules.AnimGroupFor(WeaponType.Mace), Is.EqualTo(WeaponAnimGroup.Axe1H));
            foreach (WeaponType t in System.Enum.GetValues(typeof(WeaponType)))
            {
                Assert.That(System.Enum.IsDefined(typeof(WeaponAnimGroup), CraftingExpansionRules.AnimGroupFor(t)), Is.True);
            }
        }

        [Test]
        public void Enchanting_rolls_are_reproducible_overwrite_slots_and_fashion_dyes()
        {
            EffectSpec w1 = CraftingExpansionRules.RollWeaponEnchant(77UL, CraftMaterialTier.Tier2, Element.Metal, false);
            EffectSpec w2 = CraftingExpansionRules.RollWeaponEnchant(77UL, CraftMaterialTier.Tier2, Element.Metal, true);
            Assert.That(w1.Type, Is.EqualTo(w2.Type));
            Assert.That(w2.Delta, Is.EqualTo(w1.Delta * 2));

            AccessoryEnchantResult elemRoll = CraftingExpansionRules.RollAccessoryEnchant(55UL, 0, Element.Fire, forceElemental: true);
            Assert.That(elemRoll.IsElemental, Is.True);
            Assert.That(elemRoll.ElementFloor100, Is.EqualTo(Element.Fire));
            Assert.That(elemRoll.Effects.Count, Is.EqualTo(1));

            AccessoryEnchantResult resRoll = CraftingExpansionRules.RollAccessoryEnchant(55UL, 1, Element.Fire, forceElemental: false);
            Assert.That(resRoll.IsElemental, Is.False);
            Assert.That(resRoll.ElementFloor100, Is.Null);
            Assert.That(resRoll.Effects.Count, Is.EqualTo(3));
            Assert.That(resRoll.Effects[0].Element, Is.EqualTo(Element.Fire));
            Assert.That(resRoll.Effects[1].Element, Is.Not.EqualTo(Element.Fire));
            Assert.That(resRoll.Effects[2].Element, Is.Not.EqualTo(Element.Fire));
            Assert.That(resRoll.Effects[1].Element, Is.Not.EqualTo(resRoll.Effects[2].Element));

            var gear = new EquipmentInstance("iron_armor", 50, CraftingExpansionRules.EnchantSlotCountFor(EquipmentKind.Head));
            Assert.That(gear.EnchantSlotCount, Is.EqualTo(CraftingExpansionRules.ArmorEnchantSlotCount));
            gear.ApplyEnchant(0, elemRoll.Effects, elemRoll.ElementFloor100);
            gear.ApplyEnchant(0, resRoll.Effects, resRoll.ElementFloor100);
            gear.ApplyEnchant(1, new[] { CraftingExpansionRules.RollArmorEnchant(88UL, CraftMaterialTier.Tier2, 1) });
            Assert.That(gear.EnchantSlot0.Count, Is.EqualTo(3));
            Assert.That(gear.FloorElement0, Is.Null);
            Assert.That(gear.GetEnchantSlot(1).Count, Is.EqualTo(1));
            Assert.That(gear.CollectAllEnchantEffects().Count, Is.EqualTo(4));

            var weapon = new EquipmentInstance("iron_sword", 60, CraftingExpansionRules.EnchantSlotCountFor(EquipmentKind.OneHanded));
            Assert.That(weapon.EnchantSlotCount, Is.EqualTo(CraftingExpansionRules.WeaponEnchantSlotCount));
            for (int s = 0; s < weapon.EnchantSlotCount; s++)
            {
                weapon.ApplyEnchant(s, new[] { CraftingExpansionRules.RollWeaponEnchant(99UL, CraftMaterialTier.Tier3, Element.Fire, false, s) });
            }
            EffectSpec beforeSlot2 = weapon.GetEnchantSlot(2)[0];
            weapon.ApplyEnchant(1, new[] { CraftingExpansionRules.RollWeaponEnchant(1000UL, CraftMaterialTier.Tier3, Element.Water, false, 1) });
            Assert.That(weapon.GetEnchantSlot(2)[0], Is.EqualTo(beforeSlot2), "overwriting one affix leaves others intact");

            var accessory = new EquipmentInstance("gem_ring", 40, CraftingExpansionRules.EnchantSlotCountFor(EquipmentKind.Accessory));
            Assert.That(accessory.EnchantSlotCount, Is.EqualTo(CraftingExpansionRules.AccessoryEnchantSlotCount));
            for (int s = 0; s < accessory.EnchantSlotCount; s++)
            {
                AccessoryEnchantResult acc = CraftingExpansionRules.RollAccessoryEnchant(77UL, s, Element.Thunder, forceElemental: s % 2 == 0);
                accessory.ApplyEnchant(s, acc.Effects, acc.ElementFloor100);
            }
            Assert.That(accessory.GetFloorElement(0), Is.EqualTo(Element.Thunder));
            Assert.That(accessory.GetFloorElement(1), Is.Null);
            Assert.That(accessory.CollectAllEnchantEffects().Count, Is.EqualTo(4 * 1 + 4 * 3));

            Assert.Throws<ContractException>(() => gear.ApplyDye("dye_crimson"));
            gear.SetFashion("fashion_coat");
            gear.ApplyDye("dye_crimson");
            Assert.That(gear.DyeColorId, Is.EqualTo("dye_crimson"));
            gear.SetFashion(null);
            Assert.That(gear.DyeColorId, Is.Null);
        }

        [Test]
        public void Quality_affix_rolls_are_reproducible()
        {
            List<CraftAffix> a = CraftingExpansionRules.RollAffixes(42UL, ItemQuality.Masterwork);
            List<CraftAffix> b = CraftingExpansionRules.RollAffixes(42UL, ItemQuality.Masterwork);
            Assert.That(a.Count, Is.EqualTo(2));
            Assert.That(b.Count, Is.EqualTo(2));
            Assert.That(a[0].StatId, Is.EqualTo(b[0].StatId));
            Assert.That(a[0].BonusPercent, Is.EqualTo(b[0].BonusPercent));
        }

        [TestCase(WeaponType.SickleChain, WeaponTrait.Bleed)]
        [TestCase(WeaponType.Scythe, WeaponTrait.Bleed)]
        [TestCase(WeaponType.Blowgun, WeaponTrait.AilmentBoost)]
        [TestCase(WeaponType.WarBanner, WeaponTrait.BuffBoost)]
        [TestCase(WeaponType.Flail, WeaponTrait.BlockPierce)]
        [TestCase(WeaponType.Sling, WeaponTrait.StaggerBoost)]
        [TestCase(WeaponType.HarpoonGun, WeaponTrait.Pull)]
        [TestCase(WeaponType.BoomerangChakram, WeaponTrait.None)]
        [TestCase(WeaponType.SwordScimitar, WeaponTrait.None)]
        public void Unconventional_weapons_bring_their_mechanic(WeaponType type, WeaponTrait trait)
        {
            Assert.That(CraftingExpansionRules.WeaponTraitFor(type), Is.EqualTo(trait));
        }

        [Test]
        public void Weapon_trait_rejects_an_undefined_type()
        {
            Assert.Throws<Cosmimera.Core.Contracts.ContractException>(() => CraftingExpansionRules.WeaponTraitFor((WeaponType)99));
        }

        [Test]
        public void Equipped_item_never_breaks_and_retains_bonuses_and_enchants()
        {
            string itemsJson = "[" +
                "{\"id\":\"raw_copper_ore\",\"category\":\"raw\",\"tier\":1,\"sources\":[],\"utility\":\"none\",\"quantity\":1,\"season\":\"all\"}," +
                "{\"id\":\"craft_edge_sigil_t1\",\"category\":\"processed\",\"tier\":1,\"sources\":[],\"utility\":\"none\",\"quantity\":1,\"season\":\"all\"}," +
                "{\"id\":\"craft_bronze_sword\",\"category\":\"equipment\",\"tier\":1,\"sources\":[],\"utility\":\"none\",\"quantity\":1,\"season\":\"all\"," +
                "\"equipment\":{\"kind\":\"one_handed\",\"target\":\"player\",\"player\":{\"max_hp_percent\":0,\"move_speed_percent\":0,\"roll_cooldown_percent\":0},\"creature_effects\":[]," +
                "\"weapon\":{\"element\":\"metal\",\"element_mastery\":10,\"power_permille\":1000,\"speed_permille\":1000,\"range\":\"melee\",\"polarity\":\"balanced\",\"weapon_type\":\"sword_1h\"}}}" +
                "]";
            string recipesJson = "[" +
                "{\"id\":\"recipe_bronze_sword\",\"utility\":\"craft_smith_metal\",\"costs\":[{\"item\":\"raw_copper_ore\",\"quantity\":4}],\"gains\":[{\"item\":\"craft_bronze_sword\",\"quantity\":1}],\"tools\":[]}" +
                "]";
            var catalog = new CraftCatalog(itemsJson, recipesJson);
            var stock = new CraftInventory();
            Assert.That(stock.TryExchange(new CraftStack[0], new[]
            {
                new CraftStack("craft_bronze_sword", 1),
                new CraftStack("craft_edge_sigil_t1", 2),
                new CraftStack("raw_copper_ore", 4),
            }), Is.True);

            var loadout = new EquipmentLoadout();
            Assert.That(loadout.TryEquip(0, "craft_bronze_sword", EquipmentSlots.MainHand, EquipmentRules.PlayerGrips, catalog, stock), Is.True);

            var utils = new[] { FieldUtility.CraftEnchantLight };
            Assert.That(CraftingExpansionRules.TryEnchantEquippedSlot(loadout, 0, EquipmentSlots.MainHand, 0, stock, catalog, utils, 101UL, Element.Metal), Is.True);
            Assert.That(CraftingExpansionRules.TryEnchantEquippedSlot(loadout, 0, EquipmentSlots.MainHand, 2, stock, catalog, utils, 202UL, Element.Metal), Is.True);
            Assert.That(stock.Count("craft_edge_sigil_t1"), Is.EqualTo(0));

            var tuning = new GripTuning(35, 25);
            EquipmentModifiers before = EquipmentRules.Collect(0, loadout.Snapshot(), catalog, EquipmentRules.PlayerGrips, tuning);
            Assert.That(before.Weapons.HandCount, Is.EqualTo(1));
            Assert.That(before.CreatureEffects.Count, Is.EqualTo(2));

            Assert.That(loadout.DegradeSlot(0, EquipmentSlots.MainHand, EquippedItem.DefaultMaxDurability), Is.False);
            Assert.That(loadout.TryGetEntry(0, EquipmentSlots.MainHand, out EquippedItem entry) && !entry.IsBroken, Is.True);

            // Even a legacy zero-durability EquippedItem keeps all bonuses and enchants.
            var legacyZero = new EquippedItem(0, EquipmentSlots.MainHand, "craft_bronze_sword", entry.Look, 0, 100, entry.Enchants);
            Assert.That(legacyZero.IsBroken, Is.False);
            EquipmentModifiers fromLegacy = EquipmentRules.Collect(0, new[] { legacyZero }, catalog, EquipmentRules.PlayerGrips, tuning);
            Assert.That(fromLegacy.Weapons.HandCount, Is.EqualTo(1));
            Assert.That(fromLegacy.CreatureEffects.Count, Is.EqualTo(2));
        }
    }
}
