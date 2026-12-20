using System;
using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Cosmimera.GameData;
using Cosmimera.WorldGen;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// Runtime adapter connecting <see cref="SeasonEcologyRules"/> (P3-26 / SM-04) to
    /// <see cref="Element"/> and string gather sources in <see cref="RunSession"/>.
    /// </summary>
    /// <remarks>
    /// Pre: per method. Post: deterministic integer-math delegation to SeasonEcologyRules. Side effects: none.
    /// </remarks>
    public static class SeasonEcologyRuntime
    {
        /// <summary>Resolves the active <see cref="SeasonEcologyProfile"/> for a planet run.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: uses <paramref name="explicitSeason"/> when provided; otherwise resolves via <see cref="SeasonEcologyRules.ResolveForPlanet"/>.
        /// Side effects: none.
        /// </remarks>
        public static SeasonEcologyProfile ResolveProfile(Season? explicitSeason, ulong seed, string planetTypeId)
        {
            if (explicitSeason.HasValue)
            {
                return SeasonEcologyRules.GetProfile(explicitSeason);
            }

            return SeasonEcologyRules.ResolveForPlanet(seed, planetTypeId);
        }

        /// <summary>Maps a creature primary <see cref="Element"/> to its <see cref="EcologySpeciesGroup"/>.</summary>
        /// <remarks>Pre: <paramref name="element"/> is defined. Post: returns matching EcologySpeciesGroup. Side effects: none.</remarks>
        public static EcologySpeciesGroup SpeciesGroupFor(Element element)
        {
            Contract.Requires(Enum.IsDefined(typeof(Element), element), "element must be defined");
            return element switch
            {
                Element.Wood => EcologySpeciesGroup.FloraWood,
                Element.Water => EcologySpeciesGroup.AquaMarine,
                Element.Fire => EcologySpeciesGroup.EmberThermal,
                Element.Ice => EcologySpeciesGroup.FrostCryo,
                Element.Wind => EcologySpeciesGroup.GaleAvian,
                Element.Earth => EcologySpeciesGroup.TerraMineral,
                Element.Thunder => EcologySpeciesGroup.StormVoltaic,
                Element.Light => EcologySpeciesGroup.RadiantSolar,
                Element.Shadow => EcologySpeciesGroup.NocturnalShadow,
                Element.Metal => EcologySpeciesGroup.MetallicConstruct,
                _ => throw new ArgumentOutOfRangeException(nameof(element), element, "unsupported element"),
            };
        }

        /// <summary>Maps a gathering source tag to its <see cref="GatherableCategory"/>.</summary>
        /// <remarks>Pre: none (null/unknown falls back to HerbAndLeaf). Post: returns defined GatherableCategory. Side effects: none.</remarks>
        public static GatherableCategory GatherableCategoryFor(string gatherSource)
        {
            if (string.IsNullOrWhiteSpace(gatherSource))
            {
                return GatherableCategory.HerbAndLeaf;
            }

            string s = gatherSource.ToLowerInvariant();
            if (s.Contains("berry") || s.Contains("fruit") || s.Contains("orchard")) return GatherableCategory.WildBerry;
            if (s.Contains("mushroom") || s.Contains("fungi")) return GatherableCategory.MushroomAndFungi;
            if (s.Contains("ore") || s.Contains("rock") || s.Contains("mineral") || s.Contains("gem") || s.Contains("crystal") || s.Contains("stone")) return GatherableCategory.MineralAndOre;
            if (s.Contains("fish") || s.Contains("kelp") || s.Contains("sea") || s.Contains("shell") || s.Contains("coral")) return GatherableCategory.AquaticSeafood;
            if (s.Contains("grain") || s.Contains("crop") || s.Contains("root") || s.Contains("wheat") || s.Contains("rice")) return GatherableCategory.RootAndGrain;
            if (s.Contains("meat") || s.Contains("hunt") || s.Contains("game")) return GatherableCategory.WildGameMeat;
            if (s.Contains("nectar") || s.Contains("sap") || s.Contains("honey") || s.Contains("resin")) return GatherableCategory.NectarAndSap;
            return GatherableCategory.HerbAndLeaf;
        }

        /// <summary>Computes a seasonally modulated species spawn weight using integer permille math.</summary>
        /// <remarks>Pre: <paramref name="baseWeight"/> &gt;= 0. Post: delegates to SeasonEcologyRules. Side effects: none.</remarks>
        public static int ComputeSpeciesWeight(int baseWeight, Season? season, Element primaryElement)
        {
            return SeasonEcologyRules.ComputeSpeciesSpawnWeight(baseWeight, season, SpeciesGroupFor(primaryElement));
        }

        /// <summary>Adjusts a gather yield count deterministically for the active season and source tag.</summary>
        /// <remarks>Pre: <paramref name="baseCount"/> &gt;= 0. Post: delegates to SeasonEcologyRules. Side effects: advances rng iff remainder &gt; 0.</remarks>
        public static int AdjustGatherYield(int baseCount, Season? season, string gatherSource, ref Pcg32 rng)
        {
            return SeasonEcologyRules.ComputeAdjustedYieldCount(baseCount, season, GatherableCategoryFor(gatherSource), ref rng);
        }
    }
}
