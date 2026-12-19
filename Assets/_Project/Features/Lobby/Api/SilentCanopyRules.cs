using System;

namespace Cosmimera.Lobby
{
    /// <summary>
    /// Pure rules governing visibility of the Loop 1 high-altitude Silent Canopy (靜默天幕) gravity net
    /// across the Mother Planet and Cradle Moon, dissolving permanently after Ch.07 Singularity Palace finale (P3-41).
    /// </summary>
    /// <remarks>
    /// REQ: docs/story/world_maps/WORLD_MAP_ATLAS.md.
    /// Pre: per method. Post: pure deterministic evaluation. Side effects: none.
    /// </remarks>
    public static class SilentCanopyRules
    {
        /// <summary>Canonical planet type id for the Cradle Moon natural satellite.</summary>
        /// <remarks>Pre: none. Post: constant "cradle_planet". Side effects: none.</remarks>
        public const string CradlePlanetTypeId = "cradle_planet";

        /// <summary>Whether the Silent Canopy arc visual belongs to this world's sky.</summary>
        /// <remarks>
        /// Pre: <paramref name="planetTypeId"/> may be null or empty.
        /// Post: true only for Mother Planet (lobby) or Cradle Moon when not visiting a Homestead planet.
        /// Side effects: none.
        /// </remarks>
        public static bool IsCanopyPlanet(bool isLobbyPlanet, string planetTypeId, bool isHomesteadPlanet)
        {
            if (isHomesteadPlanet)
            {
                return false;
            }

            return isLobbyPlanet || string.Equals(planetTypeId, CradlePlanetTypeId, StringComparison.Ordinal);
        }

        /// <summary>Whether the Silent Canopy remains active (not yet shattered by the Ch.07 finale).</summary>
        /// <remarks>
        /// Pre: <paramref name="progress"/> may be null (treated as fresh Loop 1).
        /// Post: true iff <see cref="IsCanopyPlanet"/> is true and neither the Singularity Palace Phase 3 finale,
        ///       NG+ unlock, nor <see cref="StoryFlags.Ch07S05VeilShattered"/> has occurred.
        /// Side effects: none.
        /// </remarks>
        public static bool IsCanopyActive(
            bool isLobbyPlanet,
            string planetTypeId,
            bool isHomesteadPlanet,
            StoryProgressSnapshot progress)
        {
            if (!IsCanopyPlanet(isLobbyPlanet, planetTypeId, isHomesteadPlanet))
            {
                return false;
            }

            if (progress == null)
            {
                return true;
            }

            bool shattered = BlackHoleMainStoryArcRules.IsSingularityFinaleCleared(progress)
                || progress.NgPlusUnlocked
                || progress.HasEvent(StoryFlags.Ch07S05VeilShattered);
            return !shattered;
        }

        /// <summary>Computes the target sky shader opacity for the Silent Canopy.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns 1f iff active and outdoors; 0f otherwise.
        /// Side effects: none.
        /// </remarks>
        public static float EvaluateTargetStrength(bool isActive, bool isIndoors) =>
            isActive && !isIndoors ? 1f : 0f;
    }
}
