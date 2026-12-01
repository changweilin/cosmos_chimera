using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Cosmimera.GameData;

namespace Cosmimera.WorldGen
{
    /// <summary>
    /// Which gem a gem geode holds: one per geode, weighted by the planet's element shares, so it decides both the
    /// geode's colour and the element of the jewel it drops. REQ: docs/design/planet-world.md#礦物 (P3-27, Q-W64).
    /// </summary>
    /// <remarks>
    /// Derived from (seed, object id) instead of being stored by ScatterPlanner, so existing scatter output and its
    /// GeneratorVersion stay unchanged while every peer still computes the same gem.
    /// Pre: none. Post: see members. Side effects: none.
    /// </remarks>
    public static class MineralGems
    {
        /// <summary>Scatter kind id of the gem geode.</summary>
        public const string GeodeKind = "gem_geode";

        // Draw stream reserved for geode gems; distinct from the planet-element draw and the drop stream.
        private const ulong Stream = 0x47454D53; // "GEMS"

        /// <summary>Gem element of the geode <paramref name="objectId"/> on a planet of <paramref name="seed"/>.</summary>
        /// <remarks>
        /// Pre: elements non-null with at least one share; percents sum to 100.
        /// Post: one of elements.Elements, picked with probability Percent / 100; the same (seed, objectId, elements)
        ///       always gives the same result.
        /// Side effects: none.
        /// </remarks>
        public static Element ElementFor(ulong seed, long objectId, PlanetElements elements)
        {
            Contract.Requires(elements != null && elements.Elements.Count > 0, "planet elements required");
            IReadOnlyList<int> percents = elements.Percents;
            int total = 0;
            for (int i = 0; i < percents.Count; i++) total += percents[i];
            Contract.Requires(total == 100, "planet element percents must sum to 100");

            // Mix the id into the seed so neighbouring ids do not land on correlated streams.
            var rng = new Pcg32(seed ^ ((ulong)objectId * 0x9E3779B97F4A7C15UL), Stream);
            int pick = (int)rng.NextUInt(100);
            for (int i = 0; i < percents.Count; i++)
            {
                if (pick < percents[i]) return elements.Elements[i];
                pick -= percents[i];
            }

            return elements.Elements[elements.Elements.Count - 1];
        }
    }
}
