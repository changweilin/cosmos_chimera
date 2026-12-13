using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using Unity.Mathematics;

namespace Cosmimera.Lobby
{
    /// <summary>Constellation identity bound to one selectable planet type in the Star Sea UI (P4-02, lobby-meta.md).</summary>
    /// <remarks>Pre: constructed via catalog. Post: immutable. Side effects: none.</remarks>
    public sealed class ConstellationSpec
    {
        /// <summary>Creates a constellation specification.</summary>
        /// <remarks>Pre: planetTypeId and copyKey non-empty; stars non-null with &gt;= 3 points in [0, 1]^2. Post: immutable. Side effects: none.</remarks>
        public ConstellationSpec(string planetTypeId, string copyKey, Element primaryElement, float2[] stars)
        {
            Contract.Requires(!string.IsNullOrEmpty(planetTypeId), "planetTypeId required");
            Contract.Requires(!string.IsNullOrEmpty(copyKey), "copyKey required");
            Contract.Requires(stars != null && stars.Length >= 3, "constellation requires >= 3 stars");
            PlanetTypeId = planetTypeId;
            CopyKey = copyKey;
            PrimaryElement = primaryElement;
            Stars = stars;
        }

        /// <summary>Planet type id this constellation represents.</summary>
        public string PlanetTypeId { get; }

        /// <summary>Localization key in <c>strings.json</c> for the constellation name.</summary>
        public string CopyKey { get; }

        /// <summary>Dominant elemental affinity of this constellation.</summary>
        public Element PrimaryElement { get; }

        /// <summary>Normalized 2D star coordinates in [0, 1]^2 forming the constellation polyline.</summary>
        public IReadOnlyList<float2> Stars { get; }
    }

    /// <summary>Catalog mapping all 10 planet types to their Star Sea constellations (P4-02, Q-M1).</summary>
    /// <remarks>Pre: none. Post: deterministic lookup for all 10 planet types. Side effects: none.</remarks>
    public static class ConstellationCatalog
    {
        private static readonly Dictionary<string, ConstellationSpec> ByPlanet =
            new Dictionary<string, ConstellationSpec>(StringComparer.Ordinal)
            {
                ["verdant_planet"] = new ConstellationSpec("verdant_planet", "ui.constellation.verdant", Element.Wood,
                    new[] { new float2(0.18f, 0.78f), new float2(0.42f, 0.52f), new float2(0.54f, 0.24f), new float2(0.76f, 0.44f), new float2(0.62f, 0.72f) }),
                ["lava_planet"] = new ConstellationSpec("lava_planet", "ui.constellation.lava", Element.Fire,
                    new[] { new float2(0.20f, 0.80f), new float2(0.44f, 0.30f), new float2(0.56f, 0.26f), new float2(0.82f, 0.80f), new float2(0.50f, 0.56f) }),
                ["ice_crystal_planet"] = new ConstellationSpec("ice_crystal_planet", "ui.constellation.ice_crystal", Element.Ice,
                    new[] { new float2(0.50f, 0.14f), new float2(0.78f, 0.50f), new float2(0.50f, 0.86f), new float2(0.22f, 0.50f), new float2(0.50f, 0.14f) }),
                ["storm_planet"] = new ConstellationSpec("storm_planet", "ui.constellation.storm", Element.Thunder,
                    new[] { new float2(0.66f, 0.16f), new float2(0.36f, 0.48f), new float2(0.62f, 0.52f), new float2(0.30f, 0.86f) }),
                ["mineral_planet"] = new ConstellationSpec("mineral_planet", "ui.constellation.mineral", Element.Earth,
                    new[] { new float2(0.24f, 0.70f), new float2(0.38f, 0.30f), new float2(0.66f, 0.28f), new float2(0.80f, 0.66f), new float2(0.52f, 0.82f) }),
                ["twilight_planet"] = new ConstellationSpec("twilight_planet", "ui.constellation.twilight", Element.Shadow,
                    new[] { new float2(0.64f, 0.18f), new float2(0.36f, 0.34f), new float2(0.28f, 0.58f), new float2(0.46f, 0.80f), new float2(0.72f, 0.74f) }),
                ["ocean_planet"] = new ConstellationSpec("ocean_planet", "ui.constellation.ocean", Element.Water,
                    new[] { new float2(0.14f, 0.56f), new float2(0.34f, 0.34f), new float2(0.54f, 0.62f), new float2(0.72f, 0.36f), new float2(0.88f, 0.54f) }),
                ["gale_planet"] = new ConstellationSpec("gale_planet", "ui.constellation.gale", Element.Wind,
                    new[] { new float2(0.18f, 0.66f), new float2(0.46f, 0.44f), new float2(0.82f, 0.28f), new float2(0.64f, 0.62f) }),
                ["radiant_planet"] = new ConstellationSpec("radiant_planet", "ui.constellation.radiant", Element.Light,
                    new[] { new float2(0.50f, 0.16f), new float2(0.50f, 0.84f), new float2(0.18f, 0.50f), new float2(0.82f, 0.50f) }),
                ["metal_planet"] = new ConstellationSpec("metal_planet", "ui.constellation.metal", Element.Metal,
                    new[] { new float2(0.26f, 0.26f), new float2(0.74f, 0.26f), new float2(0.74f, 0.74f), new float2(0.26f, 0.74f), new float2(0.50f, 0.50f) }),
            };

        /// <summary>All 10 registered constellations.</summary>
        /// <remarks>Pre: none. Post: count == 10. Side effects: none.</remarks>
        public static IReadOnlyCollection<ConstellationSpec> All => ByPlanet.Values;

        /// <summary>Looks up the constellation for <paramref name="planetTypeId"/>.</summary>
        /// <remarks>Pre: none. Post: returns true for all 10 standard planet types. Side effects: none.</remarks>
        public static bool TryGet(string planetTypeId, out ConstellationSpec spec)
        {
            if (string.IsNullOrEmpty(planetTypeId))
            {
                spec = null;
                return false;
            }

            return ByPlanet.TryGetValue(planetTypeId, out spec);
        }
    }
}
