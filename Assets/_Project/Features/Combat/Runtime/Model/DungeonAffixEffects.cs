using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;

namespace Cosmimera.Combat
{
    /// <summary>Maps dungeon elite affix ids to rule-layer combat modifiers (P3-07, affixes.json).</summary>
    /// <remarks>
    /// Pre: none.
    /// Post: pure; returned effect lists contain at most <see cref="MaxAffixEffects"/> non-instant constructed specs.
    /// Side effects: none.
    /// </remarks>
    public static class DungeonAffixEffects
    {
        /// <summary>Maximum effects returned for one unit (matches <see cref="EffectBook.SetPhaseEffects"/> limit).</summary>
        /// <remarks>Pre: none. Post: constant == 8. Side effects: none.</remarks>
        public const int MaxAffixEffects = 8;

        /// <summary>Cooldown reduction percentage points for elemental surge affixes.</summary>
        /// <remarks>Pre: none. Post: constant == -15. Side effects: none.</remarks>
        public const int SurgeCdModPercent = -15;

        /// <summary>Move speed boost percentage points for <c>affix_frenzy</c>.</summary>
        /// <remarks>Pre: none. Post: constant == 15. Side effects: none.</remarks>
        public const int FrenzyMoveSpeedPercent = 15;

        /// <summary>Stagger capacity boost percentage points for <c>affix_pack</c>.</summary>
        /// <remarks>Pre: none. Post: constant == 25. Side effects: none.</remarks>
        public const int PackStaggerCapacityPercent = 25;

        /// <summary>Evasion boost percentage points for <c>affix_fog</c>.</summary>
        /// <remarks>Pre: none. Post: constant == 15. Side effects: none.</remarks>
        public const int FogEvasionPercent = 15;

        /// <summary>Critical rate boost percentage points for <c>affix_bounty</c>.</summary>
        /// <remarks>Pre: none. Post: constant == 10. Side effects: none.</remarks>
        public const int BountyCritRateDelta = 10;

        /// <summary>Resolves one affix id into its combat modifier, if known.</summary>
        /// <remarks>
        /// Pre: none (null or unknown id returns false).
        /// Post: when true, spec is a constructed non-instant <see cref="EffectSpec"/>.
        /// Side effects: none.
        /// </remarks>
        public static bool TryResolve(string affixId, out EffectSpec spec)
        {
            switch (affixId)
            {
                case "affix_metal_surge":
                    spec = new EffectSpec(EffectType.CdModPercent, false, Element.Metal, SurgeCdModPercent, 0, 1);
                    return true;
                case "affix_wood_surge":
                    spec = new EffectSpec(EffectType.CdModPercent, false, Element.Wood, SurgeCdModPercent, 0, 1);
                    return true;
                case "affix_water_surge":
                    spec = new EffectSpec(EffectType.CdModPercent, false, Element.Water, SurgeCdModPercent, 0, 1);
                    return true;
                case "affix_fire_surge":
                    spec = new EffectSpec(EffectType.CdModPercent, false, Element.Fire, SurgeCdModPercent, 0, 1);
                    return true;
                case "affix_earth_surge":
                    spec = new EffectSpec(EffectType.CdModPercent, false, Element.Earth, SurgeCdModPercent, 0, 1);
                    return true;
                case "affix_ice_surge":
                    spec = new EffectSpec(EffectType.CdModPercent, false, Element.Ice, SurgeCdModPercent, 0, 1);
                    return true;
                case "affix_wind_surge":
                    spec = new EffectSpec(EffectType.CdModPercent, false, Element.Wind, SurgeCdModPercent, 0, 1);
                    return true;
                case "affix_thunder_surge":
                    spec = new EffectSpec(EffectType.CdModPercent, false, Element.Thunder, SurgeCdModPercent, 0, 1);
                    return true;
                case "affix_light_surge":
                    spec = new EffectSpec(EffectType.CdModPercent, false, Element.Light, SurgeCdModPercent, 0, 1);
                    return true;
                case "affix_shadow_surge":
                    spec = new EffectSpec(EffectType.CdModPercent, false, Element.Shadow, SurgeCdModPercent, 0, 1);
                    return true;
                case "affix_frenzy":
                    spec = new EffectSpec(EffectType.MoveSpeedModPercent, false, default, FrenzyMoveSpeedPercent, 0, 1);
                    return true;
                case "affix_pack":
                    spec = new EffectSpec(EffectType.StaggerCapacityModPercent, false, default, PackStaggerCapacityPercent, 0, 1);
                    return true;
                case "affix_fog":
                    spec = new EffectSpec(EffectType.EvasionModPercent, false, default, FogEvasionPercent, 0, 1);
                    return true;
                case "affix_bounty":
                    spec = new EffectSpec(EffectType.CritRateMod, false, default, BountyCritRateDelta, 0, 1);
                    return true;
                default:
                    spec = default;
                    return false;
            }
        }

        /// <summary>Resolves a list of dungeon affix ids into combat modifiers (deduplicated by order, capped at <see cref="MaxAffixEffects"/>).</summary>
        /// <remarks>
        /// Pre: affixIds != null.
        /// Post: result != null; result.Count &lt;= MaxAffixEffects; every entry is non-instant.
        /// Side effects: allocates the returned list.
        /// </remarks>
        public static IReadOnlyList<EffectSpec> EffectsFor(IReadOnlyList<string> affixIds)
        {
            Contract.Requires(affixIds != null, "affixIds must not be null");
            var result = new List<EffectSpec>(affixIds.Count);
            for (int i = 0; i < affixIds.Count && result.Count < MaxAffixEffects; i++)
            {
                if (TryResolve(affixIds[i], out EffectSpec spec))
                {
                    result.Add(spec);
                }
            }

            return result;
        }

        /// <summary>Whether <paramref name="affixIds"/> includes <c>affix_bounty</c> (bonus drop roll on defeat).</summary>
        /// <remarks>Pre: affixIds != null. Post: pure. Side effects: none.</remarks>
        public static bool HasBounty(IReadOnlyList<string> affixIds)
        {
            Contract.Requires(affixIds != null, "affixIds must not be null");
            for (int i = 0; i < affixIds.Count; i++)
            {
                if (affixIds[i] == "affix_bounty")
                {
                    return true;
                }
            }

            return false;
        }
    }
}
