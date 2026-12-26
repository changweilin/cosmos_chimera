using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using Cosmimera.WorldGen;

namespace Cosmimera.Combat
{
    /// <summary>
    /// Soft environmental hazard profile for one of the ten elemental advanced terrains
    /// when entered without its matching <c>immune_*</c> life skill or story trial waiver.
    /// REQ: docs/design/planet-world.md#進階地形軟性環境危害.
    /// </summary>
    /// <remarks>Pre: obtained from <see cref="AdvancedTerrainHazardRules"/>. Post: immutable value. Side effects: none.</remarks>
    public readonly struct AdvancedTerrainHazardSpec
    {
        internal AdvancedTerrainHazardSpec(
            string terrainId,
            Element element,
            FieldUtility immunityUtility,
            Ailment primaryAilment,
            int ailmentBuildupPerTick,
            int hpDamagePermillePerTick,
            int tickIntervalSec,
            int moveSpeedPermille,
            bool slipperyGround,
            float maxVisibilityM)
        {
            TerrainId = terrainId;
            Element = element;
            ImmunityUtility = immunityUtility;
            PrimaryAilment = primaryAilment;
            AilmentBuildupPerTick = ailmentBuildupPerTick;
            HpDamagePermillePerTick = hpDamagePermillePerTick;
            TickIntervalSec = tickIntervalSec;
            MoveSpeedPermille = moveSpeedPermille;
            SlipperyGround = slipperyGround;
            MaxVisibilityM = maxVisibilityM;
        }

        /// <summary>Canonical advanced terrain id (snake_case).</summary>
        /// <remarks>Pre: none. Post: non-empty canonical terrain id. Side effects: none.</remarks>
        public string TerrainId { get; }

        /// <summary>Governing element of the advanced terrain.</summary>
        /// <remarks>Pre: none. Post: defined <see cref="Element"/>. Side effects: none.</remarks>
        public Element Element { get; }

        /// <summary>Life skill trait (<c>immune_*</c>) that completely negates this hazard.</summary>
        /// <remarks>Pre: none. Post: one of the ten Immune* utilities. Side effects: none.</remarks>
        public FieldUtility ImmunityUtility { get; }

        /// <summary>Status ailment accumulated by the hazard.</summary>
        /// <remarks>Pre: none. Post: defined <see cref="Ailment"/>. Side effects: none.</remarks>
        public Ailment PrimaryAilment { get; }

        /// <summary>Ailment buildup applied per hazard tick.</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public int AilmentBuildupPerTick { get; }

        /// <summary>HP damage per hazard tick in permille of MaxHP (0 when non-damaging).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int HpDamagePermillePerTick { get; }

        /// <summary>Seconds between periodic hazard ticks.</summary>
        /// <remarks>Pre: none. Post: &gt;= 1. Side effects: none.</remarks>
        public int TickIntervalSec { get; }

        /// <summary>Movement speed multiplier in permille while exposed (1000 = neutral).</summary>
        /// <remarks>Pre: none. Post: &gt; 0 and &lt;= 1000. Side effects: none.</remarks>
        public int MoveSpeedPermille { get; }

        /// <summary>True when extreme ice reduces ground acceleration/traction.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool SlipperyGround { get; }

        /// <summary>Maximum visibility cap in meters (PositiveInfinity when uncapped).</summary>
        /// <remarks>Pre: none. Post: &gt; 0f. Side effects: none.</remarks>
        public float MaxVisibilityM { get; }
    }

    /// <summary>
    /// Pure rules mapping the ten advanced terrains to soft environmental hazards and evaluating party immunity.
    /// REQ: docs/design/planet-world.md#進階地形軟性環境危害, docs/design/field-utilities.md#3-進階地形免疫.
    /// </summary>
    /// <remarks>Pre: valid terrain ids and FieldUtility collections. Post: deterministic queries. Side effects: none.</remarks>
    public static class AdvancedTerrainHazardRules
    {
        private static readonly AdvancedTerrainHazardSpec[] Specs =
        {
            new AdvancedTerrainHazardSpec("laboratory", Element.Metal, FieldUtility.ImmuneLaboratory,
                Ailment.Sunder, 30, 15, 3, 1000, false, float.PositiveInfinity),
            new AdvancedTerrainHazardSpec("rainforest", Element.Wood, FieldUtility.ImmuneRainforest,
                Ailment.Toxin, 35, 0, 3, 1000, false, 24f),
            new AdvancedTerrainHazardSpec("deep_sea", Element.Water, FieldUtility.ImmuneDeepSea,
                Ailment.Soaked, 35, 20, 3, 1000, false, float.PositiveInfinity),
            new AdvancedTerrainHazardSpec("volcano", Element.Fire, FieldUtility.ImmuneVolcano,
                Ailment.Burn, 35, 20, 3, 1000, false, float.PositiveInfinity),
            new AdvancedTerrainHazardSpec("cave", Element.Earth, FieldUtility.ImmuneCave,
                Ailment.Weighted, 35, 0, 3, 500, false, float.PositiveInfinity),
            new AdvancedTerrainHazardSpec("ice_cap", Element.Ice, FieldUtility.ImmuneIceCap,
                Ailment.Frostbite, 35, 15, 3, 1000, true, float.PositiveInfinity),
            new AdvancedTerrainHazardSpec("tower", Element.Thunder, FieldUtility.ImmuneTower,
                Ailment.Shock, 35, 15, 3, 1000, false, float.PositiveInfinity),
            new AdvancedTerrainHazardSpec("space", Element.Wind, FieldUtility.ImmuneSpace,
                Ailment.Turbulent, 35, 15, 3, 1000, false, float.PositiveInfinity),
            new AdvancedTerrainHazardSpec("labyrinth", Element.Shadow, FieldUtility.ImmuneLabyrinth,
                Ailment.Eclipse, 35, 0, 3, 1000, false, 12f),
            new AdvancedTerrainHazardSpec("temple", Element.Light, FieldUtility.ImmuneTemple,
                Ailment.Dazzle, 35, 15, 3, 1000, false, float.PositiveInfinity),
        };

        /// <summary>Looks up the soft hazard spec for an advanced terrain id or alias.</summary>
        /// <remarks>
        /// Pre: <paramref name="terrainIdOrAlias"/> may be null or empty.
        /// Post: returns true and sets <paramref name="spec"/> iff <paramref name="terrainIdOrAlias"/> resolves to one of the 10 advanced terrains.
        /// Side effects: none.
        /// </remarks>
        public static bool TryGetSpec(string terrainIdOrAlias, out AdvancedTerrainHazardSpec spec)
        {
            spec = default;
            if (string.IsNullOrEmpty(terrainIdOrAlias))
            {
                return false;
            }

            if (!AdvancedTerrains.TryGet(terrainIdOrAlias.ToLowerInvariant(), out AdvancedTerrainSpec terrain))
            {
                return false;
            }

            for (int i = 0; i < Specs.Length; i++)
            {
                if (string.Equals(Specs[i].TerrainId, terrain.Id, StringComparison.Ordinal))
                {
                    spec = Specs[i];
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Evaluates whether an advanced terrain hazard applies given <paramref name="activeUtilities"/> and trial waiver.
        /// </summary>
        /// <remarks>
        /// Pre: <paramref name="activeUtilities"/> != null.
        /// Post: returns true with <paramref name="hazard"/> iff <paramref name="terrainIdOrAlias"/> is an advanced terrain,
        ///       <paramref name="waivedByTrial"/> is false, and <paramref name="activeUtilities"/> does not hold <c>spec.ImmunityUtility</c>.
        /// Side effects: none.
        /// </remarks>
        public static bool TryResolveActiveHazard(
            string terrainIdOrAlias,
            IReadOnlyCollection<FieldUtility> activeUtilities,
            bool waivedByTrial,
            out AdvancedTerrainHazardSpec hazard)
            => TryResolveActiveHazard(terrainIdOrAlias, activeUtilities, waivedByTrial, out hazard, out _);

        /// <summary>Resolves background exposure separately from physical ground traction.</summary>
        /// <remarks>Pre: activeUtilities non-null. Post: immunity and guidance suppress only exposure.
        /// Slippery ground remains active on ice even when the return value is false. Side effects: none.</remarks>
        public static bool TryResolveActiveHazard(
            string terrainIdOrAlias,
            IReadOnlyCollection<FieldUtility> activeUtilities,
            bool waivedByTrial,
            out AdvancedTerrainHazardSpec hazard,
            out bool slipperyGround)
        {
            Contract.Requires(activeUtilities != null, "activeUtilities must not be null");

            bool known = TryGetSpec(terrainIdOrAlias, out AdvancedTerrainHazardSpec spec);
            slipperyGround = known && spec.SlipperyGround;
            if (!known || waivedByTrial || ContainsUtility(activeUtilities, spec.ImmunityUtility))
            {
                hazard = default;
                return false;
            }

            hazard = spec;
            return true;
        }

        private static bool ContainsUtility(IReadOnlyCollection<FieldUtility> utilities, FieldUtility target)
        {
            if (utilities is HashSet<FieldUtility> set)
            {
                return set.Contains(target);
            }

            foreach (FieldUtility u in utilities)
            {
                if (u == target)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
