using System;
using System.Collections.Generic;
using Cosmimera.Combat;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;

namespace Cosmimera.Crafting
{
    /// <summary>
    /// Pure rules for creature innate affixes (egg hatch, BOSS capture, mythic beasts) and 25% sub-partner inheritance.
    /// REQ: docs/design/creatures.md#個體詞綴.
    /// </summary>
    /// <remarks>Pre: valid CreatureDef, tier in 1..3, and deterministic seeds. Post: pure outputs. Side effects: none.</remarks>
    public static class CreatureAffixRules
    {
        /// <summary>Fixed affix star tier for mythic beasts (3★).</summary>
        public const int MythicAffixTier = CreatureAffix.MaxTier;

        /// <summary>Default affix star tier for eggs with no affixed parent (1★).</summary>
        public const int DefaultEggAffixTier = CreatureAffix.MinTier;

        /// <summary>Maps a planet tier to the affix star tier rolled for captured BOSSes on that planet.</summary>
        /// <remarks>
        /// Pre: size is a defined PlanetSize.
        /// Post: Asteroid/Moon -> 1★, Planet -> 2★, Supergiant -> 3★.
        /// Side effects: none.
        /// </remarks>
        public static int BossTierFor(PlanetSize size)
        {
            Contract.Requires(Enum.IsDefined(typeof(PlanetSize), size), "size must be a defined PlanetSize");
            switch (size)
            {
                case PlanetSize.Asteroid:
                case PlanetSize.Moon:
                    return 1;
                case PlanetSize.Planet:
                    return 2;
                case PlanetSize.Supergiant:
                    return 3;
                default:
                    throw new ArgumentOutOfRangeException(nameof(size), size, "undefined PlanetSize");
            }
        }

        /// <summary>Maps a BOSS form stage to its corresponding affix star tier.</summary>
        /// <remarks>
        /// Pre: stage is a defined CreatureStage.
        /// Post: Juvenile/Adolescent -> 1★, Adult -> 2★, Overload -> 3★.
        /// Side effects: none.
        /// </remarks>
        public static int BossTierFor(CreatureStage stage)
        {
            Contract.Requires(Enum.IsDefined(typeof(CreatureStage), stage), "stage must be a defined CreatureStage");
            switch (stage)
            {
                case CreatureStage.Juvenile:
                case CreatureStage.Adolescent:
                    return 1;
                case CreatureStage.Adult:
                    return 2;
                case CreatureStage.Overload:
                    return 3;
                default:
                    throw new ArgumentOutOfRangeException(nameof(stage), stage, "undefined CreatureStage");
            }
        }

        /// <summary>Resolves the affix star tier inherited by an egg from one parent.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: MythicAffixTier (3★) when isMythic; otherwise parent's Tier or DefaultEggAffixTier (1★).
        /// Side effects: none.
        /// </remarks>
        public static int InheritEggTier(CreatureAffix parentAffix, bool isMythic = false)
            => isMythic ? MythicAffixTier : (parentAffix?.Tier ?? DefaultEggAffixTier);

        /// <summary>Resolves the affix star tier inherited by an egg from two parents (takes the higher tier).</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: MythicAffixTier (3★) when isMythic; otherwise max of parent tiers (missing parent counts as 1★).
        /// Side effects: none.
        /// </remarks>
        public static int InheritEggTier(CreatureAffix parentA, CreatureAffix parentB, bool isMythic = false)
        {
            if (isMythic) return MythicAffixTier;
            int a = parentA?.Tier ?? DefaultEggAffixTier;
            int b = parentB?.Tier ?? DefaultEggAffixTier;
            return Math.Max(a, b);
        }

        /// <summary>Returns the primary mastery element of <paramref name="def"/> (ties pick the first listed).</summary>
        /// <remarks>Pre: def != null. Post: defined Element. Side effects: none.</remarks>
        public static Element PrimaryElement(CreatureDef def)
        {
            Contract.Requires(def != null, "def is required");
            if (def.Mastery == null || def.Mastery.Count == 0) return Element.Metal;
            ElementValue best = def.Mastery[0];
            for (int i = 1; i < def.Mastery.Count; i++)
            {
                if (def.Mastery[i].Value > best.Value) best = def.Mastery[i];
            }
            return best.Element;
        }

        /// <summary>
        /// Deterministically rolls 1 innate affix slot for <paramref name="def"/> at <paramref name="tier"/> (forced to 3★
        /// for mythic species).
        /// </summary>
        /// <remarks>
        /// Pre: def != null; tier in 1..3.
        /// Post: valid CreatureAffix matching def.ResolveAffixCategory() and effective tier (3★ if mythic).
        /// Side effects: allocates result array/object.
        /// </remarks>
        public static CreatureAffix RollForSpecies(CreatureDef def, int tier, ulong seed)
        {
            Contract.Requires(def != null, "def is required");
            Contract.Requires(tier >= CreatureAffix.MinTier && tier <= CreatureAffix.MaxTier, "tier must be 1..3");
            int effectiveTier = def.IsMythic ? MythicAffixTier : tier;
            var matTier = (CraftMaterialTier)effectiveTier;
            CreatureAffixCategory category = def.ResolveAffixCategory();
            Element primary = PrimaryElement(def);

            switch (category)
            {
                case CreatureAffixCategory.Weapon:
                {
                    EffectSpec spec = CraftingExpansionRules.RollWeaponEnchant(seed, matTier, primary, isTwoHanded: false, slotIndex: 0);
                    return new CreatureAffix(CreatureAffixCategory.Weapon, effectiveTier, null, new[] { FromEffectSpec(spec) });
                }
                case CreatureAffixCategory.Armor:
                {
                    EffectSpec spec = CraftingExpansionRules.RollArmorEnchant(seed, matTier, slotIndex: 0);
                    return new CreatureAffix(CreatureAffixCategory.Armor, effectiveTier, null, new[] { FromEffectSpec(spec) });
                }
                case CreatureAffixCategory.Accessory:
                {
                    AccessoryEnchantResult res = CraftingExpansionRules.RollAccessoryEnchant(seed, 0, primary, matTier);
                    var entries = new CreatureAffixEffect[res.Effects.Count];
                    for (int i = 0; i < res.Effects.Count; i++)
                    {
                        entries[i] = FromEffectSpec(res.Effects[i]);
                    }
                    return new CreatureAffix(CreatureAffixCategory.Accessory, effectiveTier, res.ElementFloor100, entries);
                }
                default:
                    throw new InvalidOperationException("Unexpected affix category: " + category);
            }
        }

        /// <summary>Converts one <see cref="CreatureAffixEffect"/> to a combat <see cref="EffectSpec"/>.</summary>
        /// <remarks>Pre: valid entry. Post: non-instant EffectSpec with MaxStacks == 1. Side effects: none.</remarks>
        public static EffectSpec ToEffectSpec(in CreatureAffixEffect entry)
            => new EffectSpec(entry.Type, entry.AnyElement, entry.Element, entry.Delta, 0, 1);

        /// <summary>Collects 100% of a main creature's innate affix effects and optional 100% mastery floor.</summary>
        /// <remarks>
        /// Pre: effectsOut != null.
        /// Post: appends affix effects up to EffectBook.MaxEquipmentEffects; appends FloorElement to floorElementsOut if distinct.
        /// Side effects: mutates effectsOut and floorElementsOut.
        /// </remarks>
        public static void CollectMainEffects(CreatureAffix affix, List<EffectSpec> effectsOut,
            List<Element> floorElementsOut = null)
        {
            Contract.Requires(effectsOut != null, "effectsOut is required");
            if (affix == null) return;
            for (int i = 0; i < affix.Effects.Count && effectsOut.Count < EffectBook.MaxEquipmentEffects; i++)
            {
                effectsOut.Add(ToEffectSpec(affix.Effects[i]));
            }

            if (affix.FloorElement.HasValue && floorElementsOut != null && !floorElementsOut.Contains(affix.FloorElement.Value))
            {
                floorElementsOut.Add(affix.FloorElement.Value);
            }
        }

        /// <summary>
        /// Collects 25% of a sub-partner creature's innate affix effects (all vessel kinds, rounded away from zero;
        /// accessory 100% mastery floor is NOT inherited).
        /// </summary>
        /// <remarks>
        /// Pre: effectsOut != null.
        /// Post: appends scaled effects up to EffectBook.MaxEquipmentEffects; never grants a mastery floor.
        /// Side effects: mutates effectsOut.
        /// </remarks>
        public static void CollectPartnerEffects(CreatureAffix affix, List<EffectSpec> effectsOut)
        {
            Contract.Requires(effectsOut != null, "effectsOut is required");
            if (affix == null) return;
            for (int i = 0; i < affix.Effects.Count && effectsOut.Count < EffectBook.MaxEquipmentEffects; i++)
            {
                EffectSpec raw = ToEffectSpec(affix.Effects[i]);
                effectsOut.Add(EquipmentRules.ScalePartner(raw));
            }
        }

        private static CreatureAffixEffect FromEffectSpec(in EffectSpec spec)
            => new CreatureAffixEffect(spec.Type, spec.AnyElement, spec.Element, spec.Delta);
    }
}
