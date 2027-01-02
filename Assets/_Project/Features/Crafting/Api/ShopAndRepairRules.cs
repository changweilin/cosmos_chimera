using System;
using System.Collections.Generic;
using Cosmimera.Combat;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;

namespace Cosmimera.Crafting
{
    /// <summary>
    /// Pure rules for gold currency, 1-star equipment shop access (unlocked after dwarf planet),
    /// material selling, salvaging, and pre-combat gear maintenance buffs (<c>repair_weapon</c> / <c>repair_armor</c>).
    /// </summary>
    /// <remarks>REQ: docs/design/crafting.md#製造擴充, docs/design/field-utilities.md. Pre: per method. Post: deterministic results per method contract. Side effects: none.</remarks>
    public static class ShopAndRepairRules
    {
        /// <summary>Base gold price for a 1-star one-handed weapon or armor piece.</summary>
        /// <remarks>Pre: none. Post: positive constant. Side effects: none.</remarks>
        public const int Tier1BasePriceGold = 120;

        /// <summary>Gold reward per defeated trainer opponent creature.</summary>
        /// <remarks>Pre: none. Post: positive constant. Side effects: none.</remarks>
        public const int GoldPerTrainerOpponent = 25;

        /// <summary>Gold reward granted upon completing a main story or side quest milestone.</summary>
        /// <remarks>Pre: none. Post: positive constant. Side effects: none.</remarks>
        public const int QuestCompletionGold = 100;

        /// <summary>Checks whether the 1-star equipment shop is unlocked (requires dwarf planet unlock).</summary>
        /// <remarks>Pre: none. Post: returns dwarfPlanetUnlocked. Side effects: none.</remarks>
        public static bool CanAccessTier1EquipmentShop(bool dwarfPlanetUnlocked) => dwarfPlanetUnlocked;

        /// <summary>Computes gold purchase price for a 1-star weapon or armor piece.</summary>
        /// <remarks>Pre: none. Post: positive gold amount (2x for two-handed weapons). Side effects: none.</remarks>
        public static int Tier1EquipmentGoldPrice(bool isTwoHanded)
            => isTwoHanded ? Tier1BasePriceGold * 2 : Tier1BasePriceGold;

        /// <summary>Computes gold sell price per unit of a material or processed good.</summary>
        /// <remarks>Pre: tier is defined. Post: positive gold amount. Side effects: none.</remarks>
        public static int MaterialSellPrice(CraftMaterialTier tier, bool isProcessed)
        {
            Contract.Requires(Enum.IsDefined(typeof(CraftMaterialTier), tier), "invalid tier");
            int baseRaw = tier switch
            {
                CraftMaterialTier.Tier1 => 5,
                CraftMaterialTier.Tier2 => 20,
                CraftMaterialTier.Tier3 => 80,
                _ => 5,
            };
            return isProcessed ? baseRaw * CraftingExpansionRules.ProcessingInputRatio : baseRaw;
        }

        /// <summary>Computes gold earned from defeating a trainer battle with <paramref name="opponentCount"/> creatures.</summary>
        /// <remarks>Pre: opponentCount &gt;= 0. Post: result &gt;= 0. Side effects: none.</remarks>
        public static int TrainerVictoryGoldReward(int opponentCount)
        {
            Contract.Requires(opponentCount >= 0, "opponentCount must be non-negative");
            return opponentCount * GoldPerTrainerOpponent;
        }

        /// <summary>Gold purchase discount percentage granted by <see cref="FieldUtility.MerchantHaggle"/> (15%).</summary>
        /// <remarks>Pre: none. Post: constant 15. Side effects: none.</remarks>
        public const int MerchantBuyDiscountPercent = 15;

        /// <summary>Gold sell bonus percentage granted by <see cref="FieldUtility.MerchantHaggle"/> (20%).</summary>
        /// <remarks>Pre: none. Post: constant 20. Side effects: none.</remarks>
        public const int MerchantSellBonusPercent = 20;

        /// <summary>Duration in ms for temporary pre-combat weapon/armor maintenance buffs (300 s).</summary>
        /// <remarks>Pre: none. Post: constant 300_000. Side effects: none.</remarks>
        public const int GearMaintenanceDurationMs = 300_000;

        /// <summary>Cooldown in ms for each pre-combat gear maintenance field utility (180 s).</summary>
        /// <remarks>Pre: none. Post: constant 180_000. Side effects: none.</remarks>
        public const int GearMaintenanceCooldownMs = 180_000;

        /// <summary>Effect source id used for weapon maintenance buffs (<c>repair_weapon</c>).</summary>
        /// <remarks>Pre: none. Post: constant string. Side effects: none.</remarks>
        public const string WeaponMaintenanceSourceId = "field_utility:repair_weapon";

        /// <summary>Effect source id used for armor maintenance buffs (<c>repair_armor</c>).</summary>
        /// <remarks>Pre: none. Post: constant string. Side effects: none.</remarks>
        public const string ArmorMaintenanceSourceId = "field_utility:repair_armor";

        /// <summary>Temporary offensive buff granted by <c>repair_weapon</c> (+10% crit rate, -10% all move CD).</summary>
        /// <remarks>Pre: none. Post: immutable 2-element list. Side effects: none.</remarks>
        public static IReadOnlyList<EffectSpec> WeaponMaintenanceEffects { get; } = Array.AsReadOnly(new[]
        {
            new EffectSpec(EffectType.CritRateMod, false, Element.Metal, 10, 0, 1),
            new EffectSpec(EffectType.CdModPercent, true, Element.Metal, -10, 0, 1),
        });

        /// <summary>Temporary defensive buff granted by <c>repair_armor</c> (+10% block reduction, +20% stagger capacity).</summary>
        /// <remarks>Pre: none. Post: immutable 2-element list. Side effects: none.</remarks>
        public static IReadOnlyList<EffectSpec> ArmorMaintenanceEffects { get; } = Array.AsReadOnly(new[]
        {
            new EffectSpec(EffectType.BlockReductionMod, false, Element.Earth, 10, 0, 1),
            new EffectSpec(EffectType.StaggerCapacityModPercent, false, Element.Earth, 20, 0, 1),
        });

        /// <summary>Computes salvageable crafting materials from <paramref name="recipeInputs"/> (25% floor, minimum 1 per valid input).</summary>
        /// <remarks>
        /// Pre: recipeInputs != null.
        /// Post: empty list if no valid inputs; otherwise one positive CraftStack per unique valid input id.
        /// Side effects: allocates result list.
        /// </remarks>
        public static List<CraftStack> ComputeSalvageYield(IReadOnlyList<CraftStack> recipeInputs)
        {
            Contract.Requires(recipeInputs != null, "recipeInputs required");
            List<(string Id, int Qty)> merged = MergeValidInputs(recipeInputs);
            var result = new List<CraftStack>(merged.Count);
            for (int i = 0; i < merged.Count; i++)
            {
                (string id, int qty) = merged[i];
                result.Add(new CraftStack(id, Math.Max(1, qty / 4)));
            }
            return result;
        }

        /// <summary>Salvages one copy of <paramref name="itemId"/> from <paramref name="stock"/> into 25% crafting materials when <paramref name="hasSalvageUtility"/> is true.</summary>
        /// <remarks>
        /// Pre: stock != null; CraftInventory.ValidId(itemId); recipeInputs != null.
        /// Post: returns true and atomically consumes 1 itemId while granting salvage yield when eligible and bag has room; false leaves stock unchanged.
        /// Side effects: mutates stock on success.
        /// </remarks>
        public static bool TrySalvageEquipment(CraftInventory stock, string itemId, IReadOnlyList<CraftStack> recipeInputs, bool hasSalvageUtility)
        {
            Contract.Requires(stock != null, "stock required");
            Contract.Requires(CraftInventory.ValidId(itemId), "invalid itemId");
            Contract.Requires(recipeInputs != null, "recipeInputs required");

            if (!hasSalvageUtility)
            {
                return false;
            }

            List<CraftStack> yield = ComputeSalvageYield(recipeInputs);
            if (yield.Count == 0)
            {
                return false;
            }

            return stock.TryExchange(new[] { new CraftStack(itemId, 1) }, yield);
        }

        /// <summary>Applies the 15% merchant buy discount when <paramref name="hasMerchantHaggle"/> is true.</summary>
        /// <remarks>Pre: basePriceGold &gt; 0. Post: result &gt;= 1. Side effects: none.</remarks>
        public static int ApplyMerchantBuyDiscount(int basePriceGold, bool hasMerchantHaggle)
        {
            Contract.Requires(basePriceGold > 0, "basePriceGold must be positive");
            return hasMerchantHaggle
                ? Math.Max(1, basePriceGold * (100 - MerchantBuyDiscountPercent) / 100)
                : basePriceGold;
        }

        /// <summary>Applies the 20% merchant sell bonus when <paramref name="hasMerchantHaggle"/> is true.</summary>
        /// <remarks>Pre: baseUnitPriceGold &gt; 0. Post: result &gt;= baseUnitPriceGold. Side effects: none.</remarks>
        public static int ApplyMerchantSellBonus(int baseUnitPriceGold, bool hasMerchantHaggle)
        {
            Contract.Requires(baseUnitPriceGold > 0, "baseUnitPriceGold must be positive");
            return hasMerchantHaggle
                ? baseUnitPriceGold * (100 + MerchantSellBonusPercent) / 100
                : baseUnitPriceGold;
        }

        private static List<(string Id, int Qty)> MergeValidInputs(IReadOnlyList<CraftStack> recipeInputs)
        {
            var merged = new Dictionary<string, int>(StringComparer.Ordinal);
            var order = new List<string>();
            for (int i = 0; i < recipeInputs.Count; i++)
            {
                CraftStack s = recipeInputs[i];
                if (s.Quantity <= 0 || !CraftInventory.ValidId(s.Id)) continue;
                if (!merged.TryGetValue(s.Id, out int existing))
                {
                    order.Add(s.Id);
                    merged[s.Id] = s.Quantity;
                }
                else
                {
                    merged[s.Id] = existing + s.Quantity;
                }
            }

            var result = new List<(string Id, int Qty)>(order.Count);
            for (int i = 0; i < order.Count; i++)
            {
                result.Add((order[i], merged[order[i]]));
            }
            return result;
        }

        /// <summary>Attempts to purchase a 1-star equipment item with gold.</summary>
        /// <remarks>
        /// Pre: stock != null; CraftInventory.ValidId(itemId); CraftInventory.ValidId(origin.PlanetTypeId); priceGold &gt; 0; currentGold &gt;= 0.
        /// Post: returns true, deducts priceGold into remainingGold, and adds 1 tagged copy to stock if affordable and bag has room;
        ///       false leaves stock unchanged and remainingGold == currentGold.
        /// Side effects: mutates stock on success.
        /// </remarks>
        public static bool TryBuyTier1Equipment(CraftInventory stock, string itemId, GearOrigin origin,
            int priceGold, int currentGold, out int remainingGold)
        {
            Contract.Requires(stock != null, "stock required");
            Contract.Requires(CraftInventory.ValidId(itemId), "invalid itemId");
            Contract.Requires(CraftInventory.ValidId(origin.PlanetTypeId), "invalid origin");
            Contract.Requires(priceGold > 0 && currentGold >= 0, "invalid gold amounts");

            remainingGold = currentGold;
            if (currentGold < priceGold)
            {
                return false;
            }

            var gains = new[] { new CraftStack(itemId, 1) };
            var lookIds = new[] { itemId };
            if (!stock.TryExchangeCrafted(Array.Empty<CraftStack>(), gains, lookIds, origin))
            {
                return false;
            }

            remainingGold = currentGold - priceGold;
            return true;
        }

        /// <summary>Attempts to sell <paramref name="quantity"/> units of a material or item for gold.</summary>
        /// <remarks>
        /// Pre: stock != null; CraftInventory.ValidId(itemId); quantity &gt; 0; unitPriceGold &gt; 0; currentGold &gt;= 0.
        /// Post: returns true, deducts quantity from stock, and sets newGold = currentGold + quantity * unitPriceGold;
        ///       false leaves stock unchanged and newGold == currentGold.
        /// Side effects: mutates stock on success.
        /// </remarks>
        public static bool TrySellMaterial(CraftInventory stock, string itemId, int quantity,
            int unitPriceGold, int currentGold, out int newGold)
        {
            Contract.Requires(stock != null, "stock required");
            Contract.Requires(CraftInventory.ValidId(itemId), "invalid itemId");
            Contract.Requires(quantity > 0 && unitPriceGold > 0 && currentGold >= 0, "invalid sell parameters");

            newGold = currentGold;
            var costs = new[] { new CraftStack(itemId, quantity) };
            if (!stock.TryExchange(costs, Array.Empty<CraftStack>()))
            {
                return false;
            }

            newGold = currentGold + quantity * unitPriceGold;
            return true;
        }

        /// <summary>Finds the first recipe in <paramref name="catalog"/> that crafts <paramref name="itemId"/>, or empty if none.</summary>
        /// <remarks>Pre: catalog != null; itemId != null. Post: non-null read-only list. Side effects: none.</remarks>
        public static IReadOnlyList<CraftStack> FindRecipeCosts(CraftCatalog catalog, string itemId)
        {
            Contract.Requires(catalog != null && itemId != null, "catalog and itemId required");
            for (int i = 0; i < catalog.Recipes.Count; i++)
            {
                CraftRecipe r = catalog.Recipes[i];
                for (int g = 0; g < r.Gains.Count; g++)
                {
                    if (r.Gains[g].Id == itemId) return r.Costs;
                }
            }
            return Array.Empty<CraftStack>();
        }
    }

    /// <summary>
    /// Tracks independent cooldowns and applies temporary pre-combat maintenance buffs for
    /// <c>repair_weapon</c> and <c>repair_armor</c>.
    /// </summary>
    /// <remarks>
    /// REQ: docs/design/field-utilities.md#4-主動生活主動技.
    /// Pre: per method (valid CombatTime timestamps and non-null target lists).
    /// Post: buffs coexist with food buffs and refresh duration when re-applied; cooldowns are never consumed on failure.
    /// Side effects: instance cooldown fields and target EffectBooks on successful apply.
    /// </remarks>
    public sealed class GearMaintenanceTracker
    {
        private long _weaponReadyAtMs;
        private long _armorReadyAtMs;

        /// <summary>Remaining cooldown in ms before <c>repair_weapon</c> can be activated again.</summary>
        /// <remarks>Pre: nowMs in CombatTime (&gt;= 0). Post: nonnegative remaining ms (0 when ready). Side effects: none.</remarks>
        public long WeaponCooldownRemainingMs(long nowMs)
        {
            CombatTime.Require(nowMs, 0);
            return _weaponReadyAtMs > nowMs ? _weaponReadyAtMs - nowMs : 0;
        }

        /// <summary>Remaining cooldown in ms before <c>repair_armor</c> can be activated again.</summary>
        /// <remarks>Pre: nowMs in CombatTime (&gt;= 0). Post: nonnegative remaining ms (0 when ready). Side effects: none.</remarks>
        public long ArmorCooldownRemainingMs(long nowMs)
        {
            CombatTime.Require(nowMs, 0);
            return _armorReadyAtMs > nowMs ? _armorReadyAtMs - nowMs : 0;
        }

        /// <summary>Applies the timed weapon maintenance buff to every living target in <paramref name="targets"/>.</summary>
        /// <remarks>
        /// Pre: targets != null; nowMs in CombatTime (&gt;= 0).
        /// Post: returns false (cooldown untouched) if !hasUtility, inCombat, on cooldown, or no non-null living target exists;
        ///       otherwise applies WeaponMaintenanceEffects for GearMaintenanceDurationMs and sets cooldown to GearMaintenanceCooldownMs.
        /// Side effects: mutates targets' EffectBooks and weapon cooldown on success.
        /// </remarks>
        public bool TryApplyWeaponMaintenance(bool hasUtility, IReadOnlyList<Combatant> targets, long nowMs, bool inCombat = false)
            => TryApply(hasUtility, inCombat, targets, nowMs, ref _weaponReadyAtMs,
                ShopAndRepairRules.WeaponMaintenanceSourceId, ShopAndRepairRules.WeaponMaintenanceEffects);

        /// <summary>Applies the timed armor maintenance buff to every living target in <paramref name="targets"/>.</summary>
        /// <remarks>
        /// Pre: targets != null; nowMs in CombatTime (&gt;= 0).
        /// Post: returns false (cooldown untouched) if !hasUtility, inCombat, on cooldown, or no non-null living target exists;
        ///       otherwise applies ArmorMaintenanceEffects for GearMaintenanceDurationMs and sets cooldown to GearMaintenanceCooldownMs.
        /// Side effects: mutates targets' EffectBooks and armor cooldown on success.
        /// </remarks>
        public bool TryApplyArmorMaintenance(bool hasUtility, IReadOnlyList<Combatant> targets, long nowMs, bool inCombat = false)
            => TryApply(hasUtility, inCombat, targets, nowMs, ref _armorReadyAtMs,
                ShopAndRepairRules.ArmorMaintenanceSourceId, ShopAndRepairRules.ArmorMaintenanceEffects);

        private static bool TryApply(
            bool hasUtility,
            bool inCombat,
            IReadOnlyList<Combatant> targets,
            long nowMs,
            ref long readyAtMs,
            string sourceId,
            IReadOnlyList<EffectSpec> effects)
        {
            Contract.Requires(targets != null, "targets required");
            CombatTime.Require(nowMs, 0);
            if (!hasUtility || inCombat || nowMs < readyAtMs)
            {
                return false;
            }

            int appliedTargets = 0;
            for (int i = 0; i < targets.Count; i++)
            {
                Combatant target = targets[i];
                if (target == null || target.IsFainted) continue;
                for (int e = 0; e < effects.Count; e++)
                {
                    target.Book.Apply(sourceId, e, effects[e], ShopAndRepairRules.GearMaintenanceDurationMs, nowMs);
                }
                appliedTargets++;
            }

            if (appliedTargets == 0)
            {
                return false;
            }

            readyAtMs = nowMs + ShopAndRepairRules.GearMaintenanceCooldownMs;
            return true;
        }
    }
}
