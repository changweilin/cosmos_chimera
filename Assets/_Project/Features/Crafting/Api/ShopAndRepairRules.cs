using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;

namespace Cosmimera.Crafting
{
    /// <summary>
    /// Pure rules for gold currency, 1-star equipment shop access (unlocked after dwarf planet),
    /// material selling, and durability repair across all tiers (50% of crafting materials scaled by damage ratio).
    /// </summary>
    /// <remarks>REQ: docs/design/crafting.md#製造擴充, docs/design/lobby-meta.md#進度保存. Pre: per method. Post: deterministic results per method contract. Side effects: none.</remarks>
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
            return isProcessed ? baseRaw * 10 : baseRaw;
        }

        /// <summary>Computes gold earned from defeating a trainer battle with <paramref name="opponentCount"/> creatures.</summary>
        /// <remarks>Pre: opponentCount &gt;= 0. Post: result &gt;= 0. Side effects: none.</remarks>
        public static int TrainerVictoryGoldReward(int opponentCount)
        {
            Contract.Requires(opponentCount >= 0, "opponentCount must be non-negative");
            return opponentCount * GoldPerTrainerOpponent;
        }

        /// <summary>Default repair material ratio in permille of crafting inputs scaled by damage (50%).</summary>
        /// <remarks>Pre: none. Post: constant 500. Side effects: none.</remarks>
        public const int DefaultRepairDamagePermille = 500;

        /// <summary>Discounted repair material ratio in permille when holding a matching repair utility (25%).</summary>
        /// <remarks>Pre: none. Post: constant 250. Side effects: none.</remarks>
        public const int UtilityRepairDamagePermille = 250;

        /// <summary>Gold purchase discount percentage granted by <see cref="FieldUtility.MerchantHaggle"/> (15%).</summary>
        /// <remarks>Pre: none. Post: constant 15. Side effects: none.</remarks>
        public const int MerchantBuyDiscountPercent = 15;

        /// <summary>Gold sell bonus percentage granted by <see cref="FieldUtility.MerchantHaggle"/> (20%).</summary>
        /// <remarks>Pre: none. Post: constant 20. Side effects: none.</remarks>
        public const int MerchantSellBonusPercent = 20;

        /// <summary>
        /// Computes material costs to fully repair equipment of any tier from its crafting inputs,
        /// scaled by 50% (or 25% with <see cref="UtilityRepairDamagePermille"/>) of the damage ratio, minimum 1 per input when damaged.
        /// </summary>
        /// <remarks>
        /// Pre: recipeInputs != null; maxDurability &gt; 0; 0 &lt;= currentDurability &lt;= maxDurability.
        /// Post: empty list when currentDurability == maxDurability; otherwise one positive CraftStack per unique input id.
        /// Side effects: allocates result list.
        /// </remarks>
        public static List<CraftStack> ComputeRepairCosts(IReadOnlyList<CraftStack> recipeInputs, int currentDurability, int maxDurability)
            => ComputeRepairCosts(recipeInputs, currentDurability, maxDurability, false);

        /// <summary>
        /// Computes material costs to fully repair equipment of any tier from its crafting inputs,
        /// scaled by 50% (default) or 25% (<paramref name="hasRepairUtility"/> == true) of the damage ratio:
        /// ceil(qty * ratePermille * (Max - Current) / (1000 * Max)), minimum 1 per input when damaged.
        /// </summary>
        /// <remarks>
        /// Pre: recipeInputs != null; maxDurability &gt; 0; 0 &lt;= currentDurability &lt;= maxDurability.
        /// Post: empty list when currentDurability == maxDurability; otherwise one positive CraftStack per unique input id.
        /// Side effects: allocates result list.
        /// </remarks>
        public static List<CraftStack> ComputeRepairCosts(IReadOnlyList<CraftStack> recipeInputs, int currentDurability, int maxDurability, bool hasRepairUtility)
        {
            Contract.Requires(recipeInputs != null, "recipeInputs required");
            Contract.Requires(maxDurability > 0, "maxDurability must be positive");
            Contract.Requires(currentDurability >= 0 && currentDurability <= maxDurability, "invalid currentDurability");

            var result = new List<CraftStack>();
            int missing = maxDurability - currentDurability;
            if (missing <= 0 || recipeInputs.Count == 0)
            {
                return result;
            }

            List<(string Id, int Qty)> merged = MergeValidInputs(recipeInputs);
            if (merged.Count == 0)
            {
                return result;
            }

            int ratePermille = hasRepairUtility ? UtilityRepairDamagePermille : DefaultRepairDamagePermille;
            // Integer ceiling of (qty * missing * ratePermille) / (1000 * max) avoids floating-point drift.
            long denom = 1000L * maxDurability;
            for (int i = 0; i < merged.Count; i++)
            {
                (string id, int qty) = merged[i];
                long num = (long)qty * missing * ratePermille;
                int required = (int)((num + denom - 1) / denom);
                if (required < 1) required = 1;
                result.Add(new CraftStack(id, required));
            }

            return result;
        }

        /// <summary>Repairs <paramref name="instance"/> by consuming 50% damage-scaled crafting materials from <paramref name="stock"/>.</summary>
        /// <remarks>
        /// Pre: stock != null; recipeInputs != null; instance != null.
        /// Post: returns true and restores instance.CurrentDurability to MaxDurability if stock has enough materials; false leaves both unchanged.
        /// Side effects: mutates stock and instance on success.
        /// </remarks>
        public static bool TryRepairEquipment(CraftInventory stock, IReadOnlyList<CraftStack> recipeInputs, EquipmentInstance instance)
            => TryRepairEquipment(stock, recipeInputs, instance, false);

        /// <summary>
        /// Repairs <paramref name="instance"/> by consuming damage-scaled crafting materials from <paramref name="stock"/>
        /// (50% default, 25% when <paramref name="hasRepairUtility"/> is true).
        /// </summary>
        /// <remarks>
        /// Pre: stock != null; recipeInputs != null; instance != null.
        /// Post: returns true and restores instance.CurrentDurability to MaxDurability if stock has enough materials; false leaves both unchanged.
        /// Side effects: mutates stock and instance on success.
        /// </remarks>
        public static bool TryRepairEquipment(CraftInventory stock, IReadOnlyList<CraftStack> recipeInputs, EquipmentInstance instance, bool hasRepairUtility)
        {
            Contract.Requires(stock != null && recipeInputs != null && instance != null, "stock, recipeInputs, and instance required");
            List<CraftStack> costs = ComputeRepairCosts(recipeInputs, instance.CurrentDurability, instance.MaxDurability, hasRepairUtility);
            if (costs.Count == 0)
            {
                instance.Repair();
                return true;
            }

            if (!stock.TryExchange(costs, Array.Empty<CraftStack>()))
            {
                return false;
            }

            instance.Repair();
            return true;
        }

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

        /// <summary>Repairs the equipped item in (<paramref name="owner"/>, <paramref name="slot"/>) atomically from <paramref name="stock"/>.</summary>
        /// <remarks>
        /// Pre: loadout, stock, catalog non-null; owner &gt;= 0; EquipmentSlots.IsValid(slot).
        /// Post: returns true and restores durability to MaxDurability when entry exists and materials suffice (or already full); false leaves both unchanged.
        /// Side effects: mutates stock and loadout on success.
        /// </remarks>
        public static bool TryRepairEquippedSlot(EquipmentLoadout loadout, int owner, string slot,
            CraftInventory stock, CraftCatalog catalog, bool hasRepairUtility)
        {
            Contract.Requires(loadout != null && stock != null && catalog != null, "loadout, stock and catalog required");
            Contract.Requires(owner >= 0 && EquipmentSlots.IsValid(slot), "valid owner and slot required");
            if (!loadout.TryGetEntry(owner, slot, out EquippedItem entry)) return false;
            if (entry.Durability >= entry.MaxDurability) return true;
            IReadOnlyList<CraftStack> recipeCosts = FindRecipeCosts(catalog, entry.Item);
            List<CraftStack> costs = ComputeRepairCosts(recipeCosts, entry.Durability, entry.MaxDurability, hasRepairUtility);
            if (costs.Count > 0 && !stock.TryExchange(costs, Array.Empty<CraftStack>())) return false;
            return loadout.RepairSlot(owner, slot);
        }
    }
}
