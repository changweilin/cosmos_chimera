using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;

namespace Cosmimera.Food
{
    /// <summary>
    /// Pure rules for persistent pantry storage, departure bento carry cap (6 servings),
    /// and field-fresh cooking heal bonus (GD-05).
    /// </summary>
    /// <remarks>REQ: docs/design/cuisine.md. Pre: valid stacks. Post: deterministic results. Side effects: none.</remarks>
    public static class FoodPantryRules
    {
        /// <summary>Maximum prepared food servings carried in the persistent departure bento box.</summary>
        /// <remarks>Pre: none. Post: constant 6. Side effects: none.</remarks>
        public const int MaxBentoCarryCount = 6;

        /// <summary>Extra healing percentage granted when eating a dish freshly cooked in the field.</summary>
        /// <remarks>Pre: none. Post: constant 10. Side effects: none.</remarks>
        public const int FieldFreshHealBonusPercent = 10;

        /// <summary>Returns the total serving count across <paramref name="stacks"/>, saturating at <see cref="int.MaxValue"/>.</summary>
        /// <remarks>Pre: stacks != null. Post: &gt;= 0. Side effects: none.</remarks>
        public static int TotalServings(IReadOnlyList<FoodStack> stacks)
        {
            Contract.Requires(stacks != null, "stacks must not be null");
            long sum = 0;
            for (int i = 0; i < stacks.Count; i++)
            {
                sum += stacks[i].Quantity;
                if (sum >= int.MaxValue) return int.MaxValue;
            }
            return (int)sum;
        }

        /// <summary>Checks whether <paramref name="addQuantity"/> more servings fit into the bento box cap.</summary>
        /// <remarks>Pre: currentBento != null; addQuantity &gt;= 0; maxTotal &gt;= 0. Post: true iff total + addQuantity &lt;= maxTotal. Side effects: none.</remarks>
        public static bool CanPackBento(IReadOnlyList<FoodStack> currentBento, int addQuantity = 1, int maxTotal = MaxBentoCarryCount)
        {
            Contract.Requires(currentBento != null, "currentBento must not be null");
            Contract.Requires(addQuantity >= 0 && maxTotal >= 0, "quantities must be >= 0");
            return (long)TotalServings(currentBento) + addQuantity <= maxTotal;
        }

        /// <summary>
        /// Deterministically trims prepared foods to <paramref name="maxTotal"/> total servings, keeping non-dubious
        /// and higher-tier dishes first, then ordinal id order.
        /// </summary>
        /// <remarks>
        /// Pre: foods != null; maxTotal &gt;= 0.
        /// Post: returned list is sorted by ordinal id and TotalServings(result) &lt;= maxTotal.
        /// Side effects: allocates result list.
        /// </remarks>
        public static IReadOnlyList<FoodStack> TrimToBentoCap(IReadOnlyList<FoodStack> foods, FoodCatalog catalog = null,
            int maxTotal = MaxBentoCarryCount)
        {
            Contract.Requires(foods != null, "foods must not be null");
            Contract.Requires(maxTotal >= 0, "maxTotal must be >= 0");
            if (foods.Count == 0 || maxTotal == 0)
            {
                return Array.Empty<FoodStack>();
            }

            var ordered = new List<FoodStack>(foods.Count);
            for (int i = 0; i < foods.Count; i++)
            {
                ordered.Add(foods[i]);
            }

            ordered.Sort((a, b) =>
            {
                bool aDubious = string.Equals(a.Id, PotCookingRules.DubiousFoodId, StringComparison.Ordinal);
                bool bDubious = string.Equals(b.Id, PotCookingRules.DubiousFoodId, StringComparison.Ordinal);
                if (aDubious != bDubious) return aDubious ? 1 : -1;

                if (catalog != null)
                {
                    int tierA = catalog.TryGetFood(a.Id, out FoodItemSpec specA) ? specA.Tier : 0;
                    int tierB = catalog.TryGetFood(b.Id, out FoodItemSpec specB) ? specB.Tier : 0;
                    if (tierA != tierB) return tierB.CompareTo(tierA);
                }

                return string.CompareOrdinal(a.Id, b.Id);
            });

            int remaining = maxTotal;
            var kept = new List<FoodStack>(Math.Min(ordered.Count, maxTotal));
            for (int i = 0; i < ordered.Count && remaining > 0; i++)
            {
                int take = ordered[i].Quantity < remaining ? ordered[i].Quantity : remaining;
                kept.Add(new FoodStack(ordered[i].Id, take));
                remaining -= take;
            }

            kept.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            return kept.AsReadOnly();
        }
    }
}
