using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Cosmimera.GameData;
using Cosmimera.WorldGen;

namespace Cosmimera.Lobby
{
    /// <summary>One high-tier enchanting crafting item dropped exclusively inside Star Rift random planets.</summary>
    /// <remarks>Pre: valid non-empty itemId and quantity &gt;= 1. Post: immutable. Side effects: none.</remarks>
    public readonly struct StarRiftCraftDrop
    {
        /// <summary>Crafting catalog item id (e.g., <c>raw_stardust</c>, <c>craft_sigil_stone_t3</c>).</summary>
        /// <remarks>Pre: none. Post: non-empty string. Side effects: none.</remarks>
        public string ItemId { get; }

        /// <summary>Quantity awarded.</summary>
        /// <remarks>Pre: none. Post: &gt;= 1. Side effects: none.</remarks>
        public int Quantity { get; }

        /// <summary>Creates a Star Rift crafting material drop entry.</summary>
        /// <remarks>Pre: itemId non-empty; quantity &gt;= 1. Post: properties assigned. Side effects: none.</remarks>
        public StarRiftCraftDrop(string itemId, int quantity)
        {
            Contract.Requires(!string.IsNullOrEmpty(itemId), "itemId must be non-empty");
            Contract.Requires(quantity >= 1, "quantity must be >= 1");
            ItemId = itemId;
            Quantity = quantity;
        }
    }

    /// <summary>
    /// Pure rules for Star Rift exclusive rewards (affix-bearing wild/elite captures, rare eggs, high-tier enchanting
    /// materials) and optional evolution-material offerings.
    /// REQ: docs/design/lobby-meta.md#星海選星, docs/design/planet-world.md (GD-06).
    /// </summary>
    /// <remarks>
    /// Pre: defined PlanetSize, SpawnRole, Element enums and seeded Pcg32 RNG streams.
    /// Post: deterministic reward calculations separating Star Rift planets from Mother Planet exploration.
    /// Side effects: advances passed rng stream and appends to dropsOut where documented.
    /// </remarks>
    public static class StarRiftRewardRules
    {
        /// <summary>Rolls whether a Star Rift capture receives an innate affix and determines its star tier (1..3).</summary>
        /// <remarks>
        /// Pre: size and role defined; offering.Kind defined; rng seeded.
        /// Post: returns true and sets affixTier in 1..3 when rolled; false sets affixTier = 0.
        ///       BOSS always returns true. AffixBoost increases wild/elite odds and upgrades tier by +1 (capped at 3).
        /// Side effects: advances rng by 1 draw for Normal/Elite (0 draws for Boss).
        /// </remarks>
        public static bool TryRollRiftCaptureAffixTier(
            PlanetSize size,
            SpawnRole role,
            in StarRiftOffering offering,
            ref Pcg32 rng,
            out int affixTier)
        {
            Contract.Requires(Enum.IsDefined(typeof(PlanetSize), size), "size must be defined");
            Contract.Requires(Enum.IsDefined(typeof(SpawnRole), role), "role must be defined");
            Contract.Requires(Enum.IsDefined(typeof(StarRiftOfferingKind), offering.Kind), "offering.Kind must be defined");

            bool boosted = offering.Kind == StarRiftOfferingKind.AffixBoost;
            if (role == SpawnRole.Boss)
            {
                int baseBossTier = size switch
                {
                    PlanetSize.Asteroid => 1,
                    PlanetSize.Moon => 1,
                    PlanetSize.Planet => 2,
                    PlanetSize.Supergiant => 3,
                    _ => 1,
                };
                affixTier = boosted ? Math.Min(3, baseBossTier + 1) : baseBossTier;
                return true;
            }

            if (role == SpawnRole.Elite)
            {
                int chance = size switch
                {
                    PlanetSize.Asteroid => 50,
                    PlanetSize.Moon => 65,
                    PlanetSize.Planet => 80,
                    PlanetSize.Supergiant => 100,
                    _ => 50,
                };
                if (boosted) chance = 100;
                uint roll = rng.NextUInt(100);
                if (roll >= (uint)chance)
                {
                    affixTier = 0;
                    return false;
                }

                int baseEliteTier = size switch
                {
                    PlanetSize.Asteroid => 1,
                    PlanetSize.Moon => 1,
                    PlanetSize.Planet => 2,
                    PlanetSize.Supergiant => 3,
                    _ => 1,
                };
                affixTier = boosted ? Math.Min(3, baseEliteTier + 1) : baseEliteTier;
                return true;
            }

            int wildChance = size switch
            {
                PlanetSize.Asteroid => 15,
                PlanetSize.Moon => 20,
                PlanetSize.Planet => 25,
                PlanetSize.Supergiant => 35,
                _ => 15,
            };
            if (boosted) wildChance = Math.Min(100, wildChance + 25);
            if (rng.NextUInt(100) >= (uint)wildChance)
            {
                affixTier = 0;
                return false;
            }

            int wildTier = (size == PlanetSize.Supergiant || (boosted && size == PlanetSize.Planet)) ? 2 : 1;
            affixTier = wildTier;
            return true;
        }

        /// <summary>Determines the rare Star Rift egg count and inherited affix tier awarded on BOSS defeat.</summary>
        /// <remarks>
        /// Pre: size and mainElement defined; offering.Kind defined.
        /// Post: eggCount in 1..2; eggAffixTier in 1..3 (upgraded by +1 up to 3 under AffixBoost).
        /// Side effects: none.
        /// </remarks>
        public static void ResolveRiftBossEggReward(
            PlanetSize size,
            Element mainElement,
            in StarRiftOffering offering,
            out int eggCount,
            out int eggAffixTier)
        {
            Contract.Requires(Enum.IsDefined(typeof(PlanetSize), size), "size must be defined");
            Contract.Requires(Enum.IsDefined(typeof(Element), mainElement), "mainElement must be defined");
            Contract.Requires(Enum.IsDefined(typeof(StarRiftOfferingKind), offering.Kind), "offering.Kind must be defined");

            bool boosted = offering.Kind == StarRiftOfferingKind.AffixBoost;
            switch (size)
            {
                case PlanetSize.Asteroid:
                    eggCount = 1;
                    eggAffixTier = boosted ? 2 : 1;
                    break;
                case PlanetSize.Moon:
                    eggCount = 1;
                    eggAffixTier = boosted ? 3 : 2;
                    break;
                case PlanetSize.Planet:
                    eggCount = 1;
                    eggAffixTier = 3;
                    break;
                case PlanetSize.Supergiant:
                    eggCount = 2;
                    eggAffixTier = 3;
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(size), size, "undefined PlanetSize");
            }
        }

        /// <summary>Maps a planet's dominant element to its preferred rare egg catalog id.</summary>
        /// <remarks>
        /// Pre: element defined.
        /// Post: returns "egg_sun", "egg_moon", or "egg_star".
        /// Side effects: none.
        /// </remarks>
        public static string PreferredEggIdForElement(Element element)
        {
            Contract.Requires(Enum.IsDefined(typeof(Element), element), "element must be defined");
            switch (element)
            {
                case Element.Light:
                case Element.Fire:
                    return "egg_sun";
                case Element.Shadow:
                case Element.Ice:
                case Element.Water:
                    return "egg_moon";
                default:
                    return "egg_star";
            }
        }

        /// <summary>Rolls Star Rift–exclusive high-tier enchanting materials dropped on Elite and Boss knockouts.</summary>
        /// <remarks>
        /// Pre: size and role defined; offering.Kind defined; dropsOut != null; rng seeded.
        /// Post: appends zero or more enchanting material drops (none for Normal role); DirectedDrop adds +1 bonus material on Elite/Boss.
        /// Side effects: advances rng and mutates dropsOut.
        /// </remarks>
        public static void RollRiftEnchantMaterialDrops(
            PlanetSize size,
            SpawnRole role,
            in StarRiftOffering offering,
            ref Pcg32 rng,
            List<StarRiftCraftDrop> dropsOut)
        {
            Contract.Requires(Enum.IsDefined(typeof(PlanetSize), size), "size must be defined");
            Contract.Requires(Enum.IsDefined(typeof(SpawnRole), role), "role must be defined");
            Contract.Requires(Enum.IsDefined(typeof(StarRiftOfferingKind), offering.Kind), "offering.Kind must be defined");
            Contract.Requires(dropsOut != null, "dropsOut must be non-null");

            if (role == SpawnRole.Normal)
            {
                return;
            }

            if (role == SpawnRole.Elite)
            {
                switch (size)
                {
                    case PlanetSize.Asteroid:
                        if (rng.NextUInt(100) < 50) dropsOut.Add(new StarRiftCraftDrop("raw_stardust", 2));
                        break;
                    case PlanetSize.Moon:
                        if (rng.NextUInt(100) < 65) dropsOut.Add(new StarRiftCraftDrop("raw_aether_core", 1));
                        break;
                    case PlanetSize.Planet:
                        if (rng.NextUInt(100) < 80) dropsOut.Add(new StarRiftCraftDrop("raw_aether_core", 2));
                        if (rng.NextUInt(100) < 30) dropsOut.Add(new StarRiftCraftDrop("raw_astral_marrow", 1));
                        break;
                    case PlanetSize.Supergiant:
                        dropsOut.Add(new StarRiftCraftDrop("raw_astral_marrow", 1));
                        break;
                }
            }
            else
            {
                switch (size)
                {
                    case PlanetSize.Asteroid:
                        dropsOut.Add(new StarRiftCraftDrop("craft_sigil_stone_t1", 2));
                        dropsOut.Add(new StarRiftCraftDrop("raw_aether_core", 1));
                        break;
                    case PlanetSize.Moon:
                        dropsOut.Add(new StarRiftCraftDrop("craft_sigil_stone_t2", 1));
                        dropsOut.Add(new StarRiftCraftDrop("raw_aether_core", 2));
                        break;
                    case PlanetSize.Planet:
                        dropsOut.Add(new StarRiftCraftDrop("craft_sigil_stone_t3", 1));
                        dropsOut.Add(new StarRiftCraftDrop("raw_astral_marrow", 2));
                        break;
                    case PlanetSize.Supergiant:
                        dropsOut.Add(new StarRiftCraftDrop("craft_sigil_stone_t3", 2));
                        dropsOut.Add(new StarRiftCraftDrop("craft_magic_stone", 1));
                        dropsOut.Add(new StarRiftCraftDrop("raw_astral_marrow", 3));
                        break;
                }
            }

            if (offering.Kind == StarRiftOfferingKind.DirectedDrop)
            {
                string bonusId = size switch
                {
                    PlanetSize.Asteroid => "raw_stardust",
                    PlanetSize.Moon => "raw_aether_core",
                    _ => "raw_astral_marrow",
                };
                dropsOut.Add(new StarRiftCraftDrop(bonusId, 1));
            }
        }

        /// <summary>Resolves whether knockout evolution-material drops are directed to a chosen element with extra rolls.</summary>
        /// <remarks>
        /// Pre: role defined; offering.Kind defined.
        /// Post: isDirected is true iff offering.Kind == DirectedDrop; extraRolls is 1 for Elite/Boss when directed, else 0.
        /// Side effects: none.
        /// </remarks>
        public static void ResolveDirectedMaterialDrop(
            SpawnRole role,
            in StarRiftOffering offering,
            out bool isDirected,
            out Element element,
            out int extraRolls)
        {
            Contract.Requires(Enum.IsDefined(typeof(SpawnRole), role), "role must be defined");
            Contract.Requires(Enum.IsDefined(typeof(StarRiftOfferingKind), offering.Kind), "offering.Kind must be defined");

            if (offering.Kind == StarRiftOfferingKind.DirectedDrop)
            {
                isDirected = true;
                element = offering.Element;
                extraRolls = role == SpawnRole.Normal ? 0 : 1;
                return;
            }

            isDirected = false;
            element = Element.Metal;
            extraRolls = 0;
        }
    }
}
