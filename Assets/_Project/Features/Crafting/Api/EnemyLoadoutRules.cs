using System;
using System.Collections.Generic;
using Cosmimera.Combat;
using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Cosmimera.GameData;

namespace Cosmimera.Crafting
{
    /// <summary>
    /// Deterministic sub-partner, equipment, enchantment, and drop loadout built at deployment for planet/trial bosses
    /// and trainers. Partners are folded into the main unit's moves/traits/effects and never spawn as separate capture targets.
    /// </summary>
    /// <remarks>Pre: constructed via EnemyLoadoutRules.Build. Post: immutable collections. Side effects: none.</remarks>
    public sealed class EnemyDeploymentLoadout
    {
        internal EnemyDeploymentLoadout(
            PlanetSize size,
            int equipmentTier,
            bool enchanted,
            bool unlocksOverload,
            IReadOnlyList<MoveDef> partnerMoves,
            IReadOnlyList<TraitDef> partnerTraits,
            IReadOnlyList<EffectSpec> equipmentEffects,
            in WeaponLoadout weapons,
            IReadOnlyList<string> equippedItemIds,
            ComputerAiTier aiTier = ComputerAiTier.BossMythic,
            IReadOnlyList<Element> masteryFloorElements = null,
            CreatureAffix mainAffix = null,
            IReadOnlyList<ComputerPartnerSlot> partners = null,
            IReadOnlyList<ComputerEquippedSlot> equippedSlots = null,
            int equipmentEnchantCount = 0)
        {
            Size = size;
            EquipmentTier = equipmentTier;
            Enchanted = enchanted;
            UnlocksOverload = unlocksOverload;
            PartnerMoves = partnerMoves;
            PartnerTraits = partnerTraits;
            EquipmentEffects = equipmentEffects;
            Weapons = weapons;
            EquippedItemIds = equippedItemIds;
            AiTier = aiTier;
            MasteryFloorElements = masteryFloorElements ?? Array.Empty<Element>();
            MainAffix = mainAffix;
            Partners = partners ?? Array.Empty<ComputerPartnerSlot>();
            EquippedSlots = equippedSlots ?? Array.Empty<ComputerEquippedSlot>();
            EquipmentEnchantCount = equipmentEnchantCount;
        }

        /// <summary>Planet tier used to build this loadout.</summary>
        /// <remarks>Pre: none. Post: defined PlanetSize. Side effects: none.</remarks>
        public PlanetSize Size { get; }

        /// <summary>AI strength tier used when built via the tiered auto-loadout overload.</summary>
        /// <remarks>Pre: none. Post: defined ComputerAiTier. Side effects: none.</remarks>
        public ComputerAiTier AiTier { get; }

        /// <summary>Elements granted a 100% mastery floor by equipment enchants, cube partners, or innate affix.</summary>
        /// <remarks>Pre: none. Post: non-null distinct elements. Side effects: none.</remarks>
        public IReadOnlyList<Element> MasteryFloorElements { get; }

        /// <summary>Optional main creature innate affix rolled for this unit.</summary>
        /// <remarks>Pre: none. Post: null or validated CreatureAffix. Side effects: none.</remarks>
        public CreatureAffix MainAffix { get; }

        /// <summary>Selected sub-partner slots with functional roles and optional innate affixes.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public IReadOnlyList<ComputerPartnerSlot> Partners { get; }

        /// <summary>Concrete catalog slots equipped by this computer unit.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public IReadOnlyList<ComputerEquippedSlot> EquippedSlots { get; }

        /// <summary>Total equipment enchantment slots rolled for this loadout.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int EquipmentEnchantCount { get; }

        /// <summary>Equipment star tier: 0 (none) on Asteroid, 1 on Moon, 2 on Planet, 3 on Supergiant.</summary>
        /// <remarks>Pre: none. Post: 0..3. Side effects: none.</remarks>
        public int EquipmentTier { get; }

        /// <summary>True when equipment carries enchantments (Supergiant).</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public bool Enchanted { get; }

        /// <summary>True when a magic-cube partner grants overload eligibility.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public bool UnlocksOverload { get; }

        /// <summary>Sub-partner signature moves (downgraded to ★ on application).</summary>
        /// <remarks>Pre: none. Post: non-null, no null elements. Side effects: none.</remarks>
        public IReadOnlyList<MoveDef> PartnerMoves { get; }

        /// <summary>Sub-partner traits (downgraded to ★ on application).</summary>
        /// <remarks>Pre: none. Post: non-null, no null elements. Side effects: none.</remarks>
        public IReadOnlyList<TraitDef> PartnerTraits { get; }

        /// <summary>Combined equipment, enchantment, and magic-cube effects to apply via Book.SetEquipmentEffects.</summary>
        /// <remarks>Pre: none. Post: non-null, at most EffectBook.MaxEquipmentEffects entries. Side effects: none.</remarks>
        public IReadOnlyList<EffectSpec> EquipmentEffects { get; }

        /// <summary>Weapon loadout for the main enemy unit.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public WeaponLoadout Weapons { get; }

        /// <summary>Catalog equipment item IDs worn by this unit, eligible for defeat drop.</summary>
        /// <remarks>Pre: none. Post: empty iff EquipmentTier == 0 or catalog had no equipment items. Side effects: none.</remarks>
        public IReadOnlyList<string> EquippedItemIds { get; }
    }

    /// <summary>
    /// Pure deterministic rules for BOSS and trainer sub-partner counts, equipment star tiers, Supergiant
    /// enchantments, and defeat equipment drops.
    /// </summary>
    /// <remarks>Pre: valid PlanetSize, CreatureDef, and Pcg32 state. Post: deterministic outputs. Side effects: none.</remarks>
    public static class EnemyLoadoutRules
    {
        /// <summary>Percentage chance (20%) for non-story bosses and trainers to drop an equipped item on defeat.</summary>
        /// <remarks>Pre: none. Post: constant 20. Side effects: none.</remarks>
        public const int EquipmentDropChancePercent = 20;

        /// <summary>Percentage chance (100%) for story bosses to drop an equipped item on defeat.</summary>
        /// <remarks>Pre: none. Post: constant 100. Side effects: none.</remarks>
        public const int StoryBossDropChancePercent = 100;

        /// <summary>Fixed sub-partner count per main creature for <paramref name="size"/> (1 / 2 / 3 / 4).</summary>
        /// <remarks>
        /// Pre: size is a defined PlanetSize.
        /// Post: 1 (Asteroid), 2 (Moon), 3 (Planet), 4 (Supergiant).
        /// Side effects: none.
        /// </remarks>
        public static int PartnerCountFor(PlanetSize size)
        {
            Contract.Requires(Enum.IsDefined(typeof(PlanetSize), size), "size must be a defined PlanetSize");
            switch (size)
            {
                case PlanetSize.Asteroid: return 1;
                case PlanetSize.Moon: return 2;
                case PlanetSize.Planet: return 3;
                case PlanetSize.Supergiant: return 4;
                default: throw new ArgumentOutOfRangeException(nameof(size), size, "undefined PlanetSize");
            }
        }

        /// <summary>Equipment star tier for <paramref name="size"/> (0 / 1 / 2 / 3).</summary>
        /// <remarks>
        /// Pre: size is a defined PlanetSize.
        /// Post: 0 (Asteroid: none), 1 (Moon: 1★), 2 (Planet: 2★), 3 (Supergiant: 3★).
        /// Side effects: none.
        /// </remarks>
        public static int EquipmentTierFor(PlanetSize size)
        {
            Contract.Requires(Enum.IsDefined(typeof(PlanetSize), size), "size must be a defined PlanetSize");
            switch (size)
            {
                case PlanetSize.Asteroid: return 0;
                case PlanetSize.Moon: return 1;
                case PlanetSize.Planet: return 2;
                case PlanetSize.Supergiant: return 3;
                default: throw new ArgumentOutOfRangeException(nameof(size), size, "undefined PlanetSize");
            }
        }

        /// <summary>Whether enemies on <paramref name="size"/> carry enchanted equipment (Supergiant only).</summary>
        /// <remarks>
        /// Pre: size is a defined PlanetSize.
        /// Post: true iff size == PlanetSize.Supergiant.
        /// Side effects: none.
        /// </remarks>
        public static bool HasEquipmentEnchant(PlanetSize size)
        {
            Contract.Requires(Enum.IsDefined(typeof(PlanetSize), size), "size must be a defined PlanetSize");
            return size == PlanetSize.Supergiant;
        }

        /// <summary>
        /// Deterministically builds the sub-partner and equipment loadout for a BOSS or trainer creature at deployment.
        /// </summary>
        /// <remarks>
        /// Pre: main != null; pool != null; size is a defined PlanetSize.
        /// Post: PartnerMoves.Count + PartnerTraits.Count + (UnlocksOverload ? 1 : 0) &lt;= PartnerCountFor(size);
        ///       EquipmentTier == EquipmentTierFor(size); Enchanted == HasEquipmentEnchant(size).
        /// Side effects: none.
        /// </remarks>
        public static EnemyDeploymentLoadout Build(
            ulong seed,
            CreatureDef main,
            PlanetSize size,
            IReadOnlyList<CreatureDef> pool,
            CraftCatalog catalog = null,
            Func<string, string, bool> areRelated = null)
        {
            Contract.Requires(main != null, "main creature is required");
            Contract.Requires(pool != null, "creature pool is required");
            Contract.Requires(Enum.IsDefined(typeof(PlanetSize), size), "size must be a defined PlanetSize");

            int partnerCount = PartnerCountFor(size);
            int equipTier = EquipmentTierFor(size);
            bool enchanted = HasEquipmentEnchant(size);

            var rng = new Pcg32(seed, 0x9E3779B97F4A7C15UL);
            List<CreatureDef> partners = SelectPartners(main, pool, partnerCount, areRelated, ref rng);

            var partnerMoves = new List<MoveDef>(partnerCount);
            var partnerTraits = new List<TraitDef>(partnerCount);
            var equipEffects = new List<EffectSpec>(16);
            bool unlocksOverload = false;

            for (int i = 0; i < partners.Count; i++)
            {
                CreatureDef sub = partners[i];
                if (i == 3 && main.Stage == CreatureStage.Adult && sub.Mastery.Count > 0)
                {
                    // REQ: crafting.md#魔術方塊副手 — 1st magic-cube sub unlocks overload only; 2nd+ grants CubePartnerEffects.
                    unlocksOverload = true;
                }
                else if (i % 2 == 0)
                {
                    if (sub.SignatureMove != null) partnerMoves.Add(sub.SignatureMove);
                }
                else
                {
                    if (sub.Trait != null) partnerTraits.Add(sub.Trait);
                }
            }

            WeaponLoadout weapons = default;
            var equippedIds = new List<string>(3);

            if (equipTier >= 1)
            {
                CraftMaterialTier tier = (CraftMaterialTier)equipTier;
                Element mainEl = PrimaryElement(main);
                WeaponPolarity weapPol = main.SignatureMove != null && main.SignatureMove.Polarity == Polarity.Yin
                    ? WeaponPolarity.Yin
                    : WeaponPolarity.Yang;
                WeaponRange range = main.SignatureMove != null && main.SignatureMove.RangeClass != RangeClass.Melee
                    ? WeaponRange.Ranged
                    : WeaponRange.Melee;

                int powerPermille = equipTier == 1 ? 1000 : equipTier == 2 ? 1150 : 1300;
                int speedPermille = equipTier == 1 ? 1000 : equipTier == 2 ? 1050 : 1100;
                int mastery = equipTier * 15;
                var profile = new WeaponProfile(mainEl, mastery, powerPermille, speedPermille, range,
                    equipTier < 3 ? WeaponPolarity.Balanced : weapPol, default);
                weapons = new WeaponLoadout(1, profile, default, 0, 0, hasShield: false);

                // Base tier armor/accessory defensive/offensive stats scaled cleanly within the EffectBook.MaxEquipmentEffects cap.
                int resistDelta = equipTier * 5;
                if (equipEffects.Count < EffectBook.MaxEquipmentEffects)
                {
                    equipEffects.Add(new EffectSpec(EffectType.ResistMod, false, mainEl, resistDelta, 0, 1));
                }
                if (equipEffects.Count < EffectBook.MaxEquipmentEffects)
                {
                    equipEffects.Add(new EffectSpec(EffectType.MoveSpeedModPercent, false, default, equipTier * 5, 0, 1));
                }

                if (enchanted)
                {
                    for (int ws = 0; ws < CraftingExpansionRules.WeaponEnchantSlotCount && equipEffects.Count < EffectBook.MaxEquipmentEffects; ws++)
                    {
                        equipEffects.Add(CraftingExpansionRules.RollWeaponEnchant(seed ^ 0x11UL, tier, mainEl, isTwoHanded: false, ws));
                    }
                    for (int aslot = 0; aslot < CraftingExpansionRules.ArmorEnchantSlotCount && equipEffects.Count < EffectBook.MaxEquipmentEffects; aslot++)
                    {
                        equipEffects.Add(CraftingExpansionRules.RollArmorEnchant(seed ^ 0x22UL, tier, aslot));
                    }
                    for (int accSlot = 0; accSlot < CraftingExpansionRules.AccessoryEnchantSlotCount; accSlot++)
                    {
                        AccessoryEnchantResult acc = CraftingExpansionRules.RollAccessoryEnchant(
                            seed ^ (0x33UL + (ulong)accSlot * 0x11UL), accSlot, mainEl, forceElemental: accSlot % 2 == 0);
                        for (int k = 0; k < acc.Effects.Count && equipEffects.Count < EffectBook.MaxEquipmentEffects; k++)
                        {
                            equipEffects.Add(acc.Effects[k]);
                        }
                    }
                }

                CollectDroppableIds(catalog, equippedIds);
            }

            return new EnemyDeploymentLoadout(
                size,
                equipTier,
                enchanted,
                unlocksOverload,
                partnerMoves.AsReadOnly(),
                partnerTraits.AsReadOnly(),
                equipEffects.AsReadOnly(),
                weapons,
                equippedIds.AsReadOnly());
        }

        /// <summary>
        /// Deterministically builds an auto-random loadout scaled by <see cref="ComputerAiTier"/>
        /// (Wild &lt; GeneralPlayer &lt; StoryPlayer &lt; BossMythic) and <paramref name="size"/> using sub-partners from
        /// the planet's <paramref name="pool"/>.
        /// </summary>
        /// <remarks>
        /// Pre: main != null; pool != null; tier and size are defined enums.
        /// Post: EquipmentTier == auto.Profile.EquipmentTier; Enchanted == (auto.Profile.EnchantTier &gt;= 1);
        ///       EquipmentEffects.Count &lt;= EffectBook.MaxEquipmentEffects.
        /// Side effects: allocates result collections.
        /// </remarks>
        public static EnemyDeploymentLoadout Build(
            ulong seed,
            CreatureDef main,
            ComputerAiTier tier,
            PlanetSize size,
            IReadOnlyList<CreatureDef> pool,
            CraftCatalog catalog = null,
            Func<string, string, bool> areRelated = null,
            bool isMythic = false,
            GripTuning gripTuning = null)
        {
            ComputerAutoLoadout auto = ComputerAutoLoadoutRules.Build(
                seed, main, tier, size, pool, catalog, areRelated, isMythic, gripTuning);
            return new EnemyDeploymentLoadout(
                size,
                auto.Profile.EquipmentTier,
                auto.Profile.EnchantTier >= 1,
                auto.UnlocksOverload,
                auto.PartnerMoves,
                auto.PartnerTraits,
                auto.EquipmentEffects,
                auto.Weapons,
                auto.EquippedItemIds,
                tier,
                auto.MasteryFloorElements,
                auto.MainAffix,
                auto.Partners,
                auto.EquippedSlots,
                auto.EquipmentEnchantCount);
        }

        /// <summary>
        /// Rolls whether a defeated enemy drops one of its equipped items (20% normally, 100% for story bosses).
        /// </summary>
        /// <remarks>
        /// Pre: none.
        /// Post: false when equippedItemIds is null or empty; true with valid item id on drop; rng advanced when rolled.
        /// Side effects: advances rng.
        /// </remarks>
        public static bool TryRollEquipmentDrop(
            IReadOnlyList<string> equippedItemIds,
            bool isStoryBoss,
            ref Pcg32 rng,
            out string droppedItemId)
        {
            if (equippedItemIds == null || equippedItemIds.Count == 0)
            {
                droppedItemId = null;
                return false;
            }

            if (!isStoryBoss && rng.NextUInt(100) >= EquipmentDropChancePercent)
            {
                droppedItemId = null;
                return false;
            }

            int pick = (int)rng.NextUInt((uint)equippedItemIds.Count);
            droppedItemId = equippedItemIds[pick];
            return true;
        }

        private static List<CreatureDef> SelectPartners(
            CreatureDef main,
            IReadOnlyList<CreatureDef> pool,
            int targetCount,
            Func<string, string, bool> areRelated,
            ref Pcg32 rng)
        {
            var related = new List<CreatureDef>();
            var sameElement = new List<CreatureDef>();
            var fallback = new List<CreatureDef>();
            Element mainEl = PrimaryElement(main);

            for (int i = 0; i < pool.Count; i++)
            {
                CreatureDef c = pool[i];
                if (c == null || c.Id == main.Id || c.Stage > main.Stage || !ComputerAutoLoadoutRules.MeetsElementResistRule(main, c)) continue;
                if (areRelated != null && areRelated(main.Id, c.Id)) related.Add(c);
                else if (PrimaryElement(c) == mainEl) sameElement.Add(c);
                else fallback.Add(c);
            }

            var selected = new List<CreatureDef>(targetCount);
            PickFromBucket(related, targetCount, selected, ref rng);
            PickFromBucket(sameElement, targetCount, selected, ref rng);
            PickFromBucket(fallback, targetCount, selected, ref rng);
            return selected;
        }

        private static void PickFromBucket(List<CreatureDef> bucket, int targetCount, List<CreatureDef> selected, ref Pcg32 rng)
        {
            if (bucket.Count == 0 || selected.Count >= targetCount) return;
            bucket.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            while (bucket.Count > 0 && selected.Count < targetCount)
            {
                int idx = (int)rng.NextUInt((uint)bucket.Count);
                selected.Add(bucket[idx]);
                bucket.RemoveAt(idx);
            }
        }

        private static void CollectDroppableIds(CraftCatalog catalog, List<string> ids)
        {
            if (catalog == null) return;
            foreach (CraftItem item in catalog.Items)
            {
                if (item.Equipment != null)
                {
                    ids.Add(item.Id);
                }
            }
        }

        private static Element PrimaryElement(CreatureDef def)
        {
            if (def.Mastery == null || def.Mastery.Count == 0) return Element.Metal;
            ElementValue best = def.Mastery[0];
            for (int i = 1; i < def.Mastery.Count; i++)
            {
                if (def.Mastery[i].Value > best.Value) best = def.Mastery[i];
            }
            return best.Element;
        }
    }
}
