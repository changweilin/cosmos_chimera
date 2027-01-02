using System;
using System.Collections.Generic;
using Cosmimera.Combat;
using Cosmimera.Core.Contracts;
using Cosmimera.Crafting;
using Cosmimera.GameData;
using NUnit.Framework;

namespace Cosmimera.Crafting.Tests.EditMode
{
    public sealed class ShopAndRepairRulesTests
    {
        private static Combatant CreateCombatant(int hp = 100)
        {
            var coeffs = new DerivedStatsCoefficients(
                1, 10000, 600, 900, 100, 1000, 100, 500, 100, 36000, 400, 100, 250, 4000, 2000, 100, 400, 150, 50, 10, 100, 250, 4000);
            var stats = new DerivedStats(coeffs);
            var rules = new EffectRulesConfig(10, 300, 1000, 50, 150);
            var core = new CreatureStats(hp, 50, 50, 50, 50, 50);
            var neutral = new[] { 100, 100, 100, 100, 100, 100, 100, 100, 100, 100 };
            return new Combatant(stats, rules, core, neutral, neutral, new EffectBook(), 2);
        }

        private static CastMove BasicMove() =>
            new CastMove("move_test", Element.Metal, MoveKind.Damage, 50, 100, 2000, false, default, 0);

        private static Combatant CreateFaintedCombatant()
        {
            Combatant fainted = CreateCombatant(1);
            var killer = CreateCombatant(100);
            killer.BeginCast(0, new CastMove("move_ko", Element.Fire, MoveKind.Damage, 5000, 100, 1000, false, default, 0), 0, out CastContext ko);
            fainted.ReceiveSupport(ko, 0);
            return fainted;
        }

        [Test]
        public void Tier1_shop_access_requires_dwarf_planet_unlock()
        {
            Assert.That(ShopAndRepairRules.CanAccessTier1EquipmentShop(false), Is.False);
            Assert.That(ShopAndRepairRules.CanAccessTier1EquipmentShop(true), Is.True);
        }

        [Test]
        public void Buy_tier1_equipment_and_sell_material_update_gold_and_stock()
        {
            var stock = new CraftInventory();
            stock.TryExchange(Array.Empty<CraftStack>(), new[] { new CraftStack("copper_ore", 10) });

            int gold = 50;
            int sellPrice = ShopAndRepairRules.MaterialSellPrice(CraftMaterialTier.Tier1, false);
            Assert.That(ShopAndRepairRules.MaterialSellPrice(CraftMaterialTier.Tier1, true),
                Is.EqualTo(sellPrice * CraftingExpansionRules.ProcessingInputRatio));
            Assert.That(ShopAndRepairRules.TrySellMaterial(stock, "copper_ore", 10, sellPrice, gold, out gold), Is.True);
            Assert.That(stock.Count("copper_ore"), Is.EqualTo(0));
            Assert.That(gold, Is.EqualTo(50 + 10 * sellPrice));

            int buyPrice = ShopAndRepairRules.Tier1EquipmentGoldPrice(false);
            GearOrigin origin = new GearOrigin("lobby_planet", 123UL);

            // Not enough gold
            Assert.That(ShopAndRepairRules.TryBuyTier1Equipment(stock, "bronze_sword", origin, buyPrice, 10, out int remFail), Is.False);
            Assert.That(remFail, Is.EqualTo(10));
            Assert.That(stock.Count("bronze_sword"), Is.EqualTo(0));

            // Enough gold
            Assert.That(ShopAndRepairRules.TryBuyTier1Equipment(stock, "bronze_sword", origin, buyPrice, 200, out int remOk), Is.True);
            Assert.That(remOk, Is.EqualTo(200 - buyPrice));
            Assert.That(stock.Count("bronze_sword"), Is.EqualTo(1));
        }

        [Test]
        public void Gear_maintenance_applies_timed_buffs_enforces_cooldown_and_skips_fainted_targets()
        {
            var tracker = new GearMaintenanceTracker();
            Combatant alive = CreateCombatant(100);
            Combatant fainted = CreateFaintedCombatant();
            Assert.That(fainted.IsFainted, Is.True);

            var targets = new[] { alive, fainted, null };

            // Contract validation
            Assert.Throws<ContractException>(() => tracker.TryApplyWeaponMaintenance(true, null, 0));
            Assert.Throws<ContractException>(() => tracker.TryApplyArmorMaintenance(true, null, 0));
            Assert.Throws<ContractException>(() => tracker.WeaponCooldownRemainingMs(-1));
            Assert.Throws<ContractException>(() => tracker.ArmorCooldownRemainingMs(-1));

            // Missing utility rejects without starting cooldown
            Assert.That(tracker.TryApplyWeaponMaintenance(false, targets, 1000), Is.False);
            Assert.That(tracker.WeaponCooldownRemainingMs(1000), Is.EqualTo(0));

            // Only fainted targets rejects without starting cooldown
            Assert.That(tracker.TryApplyArmorMaintenance(true, new[] { fainted }, 1000), Is.False);
            Assert.That(tracker.ArmorCooldownRemainingMs(1000), Is.EqualTo(0));

            // Nominal weapon buff applies crit +10 and cd -10 to living targets only
            CastMove move = BasicMove();
            Assert.That(alive.BeginCast(0, move, 0, out CastContext beforeCtx), Is.EqualTo(CastResult.Accepted));
            Assert.That(tracker.TryApplyWeaponMaintenance(true, targets, 1000), Is.True);
            Assert.That(alive.BeginCast(1, move, 1000, out CastContext afterCtx), Is.EqualTo(CastResult.Accepted));
            Assert.That(afterCtx.CritRatePermille, Is.EqualTo(beforeCtx.CritRatePermille + 100));
            Assert.That(afterCtx.CooldownMs, Is.LessThan(beforeCtx.CooldownMs));
            Assert.That(tracker.WeaponCooldownRemainingMs(1000), Is.EqualTo(ShopAndRepairRules.GearMaintenanceCooldownMs));

            // Cooldown prevents re-apply
            Assert.That(tracker.TryApplyWeaponMaintenance(true, targets, 1000 + ShopAndRepairRules.GearMaintenanceCooldownMs - 1), Is.False);

            // In-combat gating prevents applying maintenance buffs or starting cooldown
            Assert.That(tracker.TryApplyArmorMaintenance(true, targets, 1500, inCombat: true), Is.False);
            Assert.That(tracker.ArmorCooldownRemainingMs(1500), Is.EqualTo(0));
            Assert.That(alive.BlockReductionDelta(1500), Is.EqualTo(0));

            // Independent armor buff still applies while weapon buff is on cooldown
            Assert.That(tracker.TryApplyArmorMaintenance(true, targets, 1500), Is.True);
            Assert.That(alive.BlockReductionDelta(1500), Is.EqualTo(10));
            Assert.That(alive.StaggerCapacityPercent(1500), Is.EqualTo(20));
            Assert.That(tracker.ArmorCooldownRemainingMs(1500), Is.EqualTo(ShopAndRepairRules.GearMaintenanceCooldownMs));

            // Re-apply after cooldown refreshes duration without stacking
            long refreshTime = 1000 + ShopAndRepairRules.GearMaintenanceCooldownMs;
            Assert.That(tracker.TryApplyWeaponMaintenance(true, targets, refreshTime), Is.True);
            Assert.That(alive.BeginCast(0, move, refreshTime, out CastContext refreshCtx), Is.EqualTo(CastResult.Accepted));
            Assert.That(refreshCtx.CritRatePermille, Is.EqualTo(beforeCtx.CritRatePermille + 100));
            Assert.That(alive.BeginCast(1, move, refreshTime + ShopAndRepairRules.GearMaintenanceDurationMs - 1, out CastContext stillOnCtx), Is.EqualTo(CastResult.Accepted));
            Assert.That(stillOnCtx.CritRatePermille, Is.EqualTo(beforeCtx.CritRatePermille + 100));
            Assert.That(alive.BeginCast(0, move, refreshTime + ShopAndRepairRules.GearMaintenanceDurationMs, out CastContext expiredCtx), Is.EqualTo(CastResult.Accepted));
            Assert.That(expiredCtx.CritRatePermille, Is.EqualTo(beforeCtx.CritRatePermille));
        }

        [Test]
        public void Salvage_and_merchant_haggle_follow_contracts()
        {
            var t2Inputs = new[]
            {
                new CraftStack("bronze_ingot", 16),
                new CraftStack("steel_ingot", 4),
            };
            Assert.That(ShopAndRepairRules.ComputeSalvageYield(t2Inputs), Is.EqualTo(new[]
            {
                new CraftStack("bronze_ingot", 4),
                new CraftStack("steel_ingot", 1),
            }));

            var stock = new CraftInventory();
            stock.TryExchange(Array.Empty<CraftStack>(), new[] { new CraftStack("steel_sword", 1) });
            Assert.That(ShopAndRepairRules.TrySalvageEquipment(stock, "steel_sword", t2Inputs, false), Is.False);
            Assert.That(stock.Count("steel_sword"), Is.EqualTo(1));
            Assert.That(ShopAndRepairRules.TrySalvageEquipment(stock, "steel_sword", t2Inputs, true), Is.True);
            Assert.That(stock.Count("steel_sword"), Is.EqualTo(0));
            Assert.That(stock.Count("bronze_ingot"), Is.EqualTo(4));
            Assert.That(stock.Count("steel_ingot"), Is.EqualTo(1));

            Assert.That(ShopAndRepairRules.ApplyMerchantBuyDiscount(120, false), Is.EqualTo(120));
            Assert.That(ShopAndRepairRules.ApplyMerchantBuyDiscount(120, true), Is.EqualTo(102));
            Assert.That(ShopAndRepairRules.ApplyMerchantSellBonus(20, false), Is.EqualTo(20));
            Assert.That(ShopAndRepairRules.ApplyMerchantSellBonus(20, true), Is.EqualTo(24));
        }
    }
}
