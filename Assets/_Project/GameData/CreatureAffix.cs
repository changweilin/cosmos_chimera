using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;

namespace Cosmimera.GameData
{
    /// <summary>
    /// One modifier entry inside a <see cref="CreatureAffix"/>.
    /// REQ: docs/design/creatures.md#個體詞綴.
    /// </summary>
    /// <remarks>
    /// Pre: construct only through the constructor; <c>default(CreatureAffixEffect)</c> has Delta 0 and fails <see cref="IsValid"/>.
    /// Post: immutable; <see cref="IsValid"/> holds. Side effects: none.
    /// </remarks>
    public readonly struct CreatureAffixEffect : IEquatable<CreatureAffixEffect>
    {
        /// <summary>Creates a validated creature affix modifier entry.</summary>
        /// <remarks>
        /// Pre: <see cref="IsValid"/> holds for the arguments.
        /// Post: properties equal the arguments. Side effects: none.
        /// </remarks>
        public CreatureAffixEffect(EffectType type, bool anyElement, Element element, int delta)
        {
            Contract.Requires(IsValid(type, anyElement, element, delta), "invalid CreatureAffixEffect");
            Type = type;
            AnyElement = anyElement;
            Element = element;
            Delta = delta;
        }

        /// <summary>Modifier effect type.</summary>
        /// <remarks>Pre: none. Post: a non-instant affix EffectType. Side effects: none.</remarks>
        public EffectType Type { get; }

        /// <summary>True when a cooldown modifier applies across all elements.</summary>
        /// <remarks>Pre: none. Post: true only when Type == CdModPercent. Side effects: none.</remarks>
        public bool AnyElement { get; }

        /// <summary>Target element for elemental mastery, resist, or single-element cooldown.</summary>
        /// <remarks>Pre: none. Post: defined Element. Side effects: none.</remarks>
        public Element Element { get; }

        /// <summary>Signed modifier value in [-100, 100], non-zero.</summary>
        /// <remarks>Pre: none. Post: -100..100, != 0. Side effects: none.</remarks>
        public int Delta { get; }

        /// <summary>Checks whether the arguments form a legal creature affix effect.</summary>
        /// <remarks>Pre: none. Post: true iff type, element, scope, and delta satisfy bounds. Side effects: none.</remarks>
        public static bool IsValid(EffectType type, bool anyElement, Element element, int delta)
        {
            if (element < Element.Metal || element > Element.Shadow) return false;
            if (delta < -100 || delta > 100 || delta == 0) return false;
            if (anyElement && type != EffectType.CdModPercent) return false;
            switch (type)
            {
                case EffectType.MasteryMod:
                case EffectType.ResistMod:
                case EffectType.CdModPercent:
                case EffectType.EvasionModPercent:
                case EffectType.MoveSpeedModPercent:
                case EffectType.AccuracyMod:
                case EffectType.CritRateMod:
                case EffectType.CritDamageMod:
                case EffectType.StaggerCapacityModPercent:
                case EffectType.BlockReductionMod:
                    return true;
                default:
                    return false;
            }
        }

        /// <inheritdoc/>
        public bool Equals(CreatureAffixEffect other)
            => Type == other.Type && AnyElement == other.AnyElement && Element == other.Element && Delta == other.Delta;

        /// <inheritdoc/>
        public override bool Equals(object obj) => obj is CreatureAffixEffect other && Equals(other);

        /// <inheritdoc/>
        public override int GetHashCode()
            => (((int)Type * 397) ^ (AnyElement ? 1 : 0)) * 31 ^ ((int)Element * 17) ^ Delta;
    }

    /// <summary>
    /// Innate affix rolled once at acquisition for hatched creatures, captured BOSSes, and mythics.
    /// REQ: docs/design/creatures.md#個體詞綴.
    /// </summary>
    /// <remarks>
    /// Pre: construct only through the constructor with validated arguments.
    /// Post: immutable; Category in Weapon..Accessory, Tier in 1..3, Effects non-empty (1..3). Side effects: none.
    /// </remarks>
    public sealed class CreatureAffix : IEquatable<CreatureAffix>
    {
        /// <summary>Lowest valid affix star tier (1★).</summary>
        public const int MinTier = 1;

        /// <summary>Highest valid affix star tier (3★).</summary>
        public const int MaxTier = 3;

        /// <summary>Maximum number of modifier entries in one creature affix slot (3-resist accessory).</summary>
        public const int MaxEffects = 3;

        private readonly CreatureAffixEffect[] _effects;

        /// <summary>Creates a validated creature affix.</summary>
        /// <remarks>
        /// Pre: <see cref="IsValid"/> holds for category, tier, floorElement, and effects.
        /// Post: properties equal the arguments with a defensive copy of effects. Side effects: allocates copy.
        /// </remarks>
        public CreatureAffix(CreatureAffixCategory category, int tier, Element? floorElement,
            IReadOnlyList<CreatureAffixEffect> effects)
        {
            Contract.Requires(IsValid(category, tier, floorElement, effects), "invalid CreatureAffix");
            Category = category;
            Tier = tier;
            FloorElement = floorElement;
            _effects = new CreatureAffixEffect[effects.Count];
            for (int i = 0; i < effects.Count; i++)
            {
                _effects[i] = effects[i];
            }
        }

        /// <summary>Affix category (Weapon, Armor, or Accessory; never Auto).</summary>
        /// <remarks>Pre: none. Post: Weapon, Armor, or Accessory. Side effects: none.</remarks>
        public CreatureAffixCategory Category { get; }

        /// <summary>Star tier (1..3).</summary>
        /// <remarks>Pre: none. Post: 1..3. Side effects: none.</remarks>
        public int Tier { get; }

        /// <summary>Optional 100% mastery floor element (only for elemental Accessory affixes on the main creature).</summary>
        /// <remarks>Pre: none. Post: defined Element iff elemental Accessory affix; null otherwise. Side effects: none.</remarks>
        public Element? FloorElement { get; }

        /// <summary>One to three modifier entries belonging to this affix slot.</summary>
        /// <remarks>Pre: none. Post: 1..MaxEffects valid entries. Side effects: none.</remarks>
        public IReadOnlyList<CreatureAffixEffect> Effects => _effects;

        /// <summary>Checks whether the arguments form a legal creature affix.</summary>
        /// <remarks>Pre: none. Post: true iff category, tier, floorElement, and effects satisfy category rules. Side effects: none.</remarks>
        public static bool IsValid(CreatureAffixCategory category, int tier, Element? floorElement,
            IReadOnlyList<CreatureAffixEffect> effects)
        {
            if (tier < MinTier || tier > MaxTier) return false;
            if (effects == null || effects.Count < 1 || effects.Count > MaxEffects) return false;
            for (int i = 0; i < effects.Count; i++)
            {
                CreatureAffixEffect e = effects[i];
                if (!CreatureAffixEffect.IsValid(e.Type, e.AnyElement, e.Element, e.Delta)) return false;
            }

            switch (category)
            {
                case CreatureAffixCategory.Weapon:
                    if (floorElement.HasValue || effects.Count != 1) return false;
                    return effects[0].Type == EffectType.AccuracyMod
                        || effects[0].Type == EffectType.CritRateMod
                        || effects[0].Type == EffectType.CritDamageMod
                        || effects[0].Type == EffectType.MasteryMod
                        || effects[0].Type == EffectType.CdModPercent;

                case CreatureAffixCategory.Armor:
                    if (floorElement.HasValue || effects.Count != 1) return false;
                    return effects[0].Type == EffectType.StaggerCapacityModPercent
                        || effects[0].Type == EffectType.BlockReductionMod
                        || effects[0].Type == EffectType.EvasionModPercent
                        || effects[0].Type == EffectType.MoveSpeedModPercent;

                case CreatureAffixCategory.Accessory:
                    if (effects.Count == 1)
                    {
                        return effects[0].Type == EffectType.MasteryMod
                            && floorElement.HasValue
                            && floorElement.Value == effects[0].Element;
                    }

                    if (effects.Count != 3 || floorElement.HasValue) return false;
                    for (int i = 0; i < 3; i++)
                    {
                        if (effects[i].Type != EffectType.ResistMod) return false;
                    }
                    return effects[0].Element != effects[1].Element
                        && effects[0].Element != effects[2].Element
                        && effects[1].Element != effects[2].Element;

                default:
                    return false;
            }
        }

        /// <inheritdoc/>
        public bool Equals(CreatureAffix other)
        {
            if (ReferenceEquals(this, other)) return true;
            if (other == null) return false;
            if (Category != other.Category || Tier != other.Tier || FloorElement != other.FloorElement
                || _effects.Length != other._effects.Length)
            {
                return false;
            }

            for (int i = 0; i < _effects.Length; i++)
            {
                if (!_effects[i].Equals(other._effects[i])) return false;
            }
            return true;
        }

        /// <inheritdoc/>
        public override bool Equals(object obj) => obj is CreatureAffix other && Equals(other);

        /// <inheritdoc/>
        public override int GetHashCode()
        {
            int h = ((int)Category * 397) ^ (Tier * 31) ^ (FloorElement.HasValue ? (int)FloorElement.Value + 1 : 0);
            for (int i = 0; i < _effects.Length; i++)
            {
                h = (h * 31) ^ _effects[i].GetHashCode();
            }
            return h;
        }
    }
}
