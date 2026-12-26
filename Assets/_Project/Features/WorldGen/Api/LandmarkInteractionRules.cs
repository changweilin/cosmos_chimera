using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Unity.Mathematics;

namespace Cosmimera.WorldGen
{
    /// <summary>Interaction offered by a placed <see cref="RunLandmark"/>.</summary>
    /// <remarks>
    /// REQ: docs/design/planet-world.md#奇觀地標.
    /// Pre: none. Post: stable enum values. Side effects: none.
    /// </remarks>
    public enum LandmarkInteractionKind
    {
        /// <summary>No interaction.</summary>
        None = 0,
        /// <summary>Bound advanced terrain dungeon entrance (P3-07 / P3-13).</summary>
        DungeonEntrance = 1,
        /// <summary>Non-entrance tower vantage point that surveys and reveals nearby wonders.</summary>
        TowerSurvey = 2,
        /// <summary>Space elevator tether linking ground to its paired orbital space station.</summary>
        OrbitalTether = 3,
        /// <summary>Floating sky island or orbital space station deck.</summary>
        SkyPlatform = 4,
        /// <summary>Monumental ground wonder that can be discovered and inspected.</summary>
        Inspect = 5,
    }

    /// <summary>Distance-based level-of-detail band for a landmark mesh.</summary>
    /// <remarks>
    /// REQ: docs/design/planet-world.md#奇觀地標, docs/architecture/planet-tech.md#地平線.
    /// Pre: none. Post: ordered from nearest/highest detail (Near) to culled (Hidden). Side effects: none.
    /// </remarks>
    public enum LandmarkLodBand
    {
        /// <summary>Full detail mesh with shadows enabled.</summary>
        Near = 0,
        /// <summary>Full detail mesh with shadows disabled.</summary>
        Mid = 1,
        /// <summary>Single-submesh low-polygon horizon silhouette mesh.</summary>
        Far = 2,
        /// <summary>Beyond the spherical horizon; renderers disabled.</summary>
        Hidden = 3,
    }

    /// <summary>
    /// Pure classification, spherical placement, and proximity rules for interacting with landmarks.
    /// REQ: docs/design/planet-world.md#奇觀地標.
    /// </summary>
    /// <remarks>Pre: per method. Post: deterministic spherical rules. Side effects: none.</remarks>
    public static class LandmarkInteractionRules
    {
        /// <summary>Finds the dungeon entrance binding for <paramref name="landmarkIndex"/>, if any.</summary>
        /// <remarks>
        /// Pre: layout non-null; 0 &lt;= landmarkIndex &lt; layout.Landmarks.Count.
        /// Post: true iff an entry in layout.Entrances binds landmarkIndex; otherwise site is default.
        /// Side effects: none.
        /// </remarks>
        public static bool TryFindEntrance(LandmarkLayout layout, int landmarkIndex, out DungeonEntranceSite site)
        {
            Contract.Requires(layout != null, "layout must not be null");
            Contract.Requires(landmarkIndex >= 0 && landmarkIndex < layout.Landmarks.Count, "landmarkIndex out of range");
            IReadOnlyList<DungeonEntranceSite> entrances = layout.Entrances;
            for (int i = 0; i < entrances.Count; i++)
            {
                if (entrances[i].LandmarkIndex == landmarkIndex)
                {
                    site = entrances[i];
                    return true;
                }
            }

            site = default;
            return false;
        }

        /// <summary>Classifies the interaction role of <paramref name="landmarkIndex"/> in <paramref name="layout"/>.</summary>
        /// <remarks>
        /// Pre: layout non-null; 0 &lt;= landmarkIndex &lt; layout.Landmarks.Count.
        /// Post: DungeonEntrance when bound in layout.Entrances; otherwise mapped from LandmarkKind.
        /// Side effects: none.
        /// </remarks>
        public static LandmarkInteractionKind Classify(LandmarkLayout layout, int landmarkIndex)
        {
            Contract.Requires(layout != null, "layout must not be null");
            Contract.Requires(landmarkIndex >= 0 && landmarkIndex < layout.Landmarks.Count, "landmarkIndex out of range");
            if (TryFindEntrance(layout, landmarkIndex, out _))
            {
                return LandmarkInteractionKind.DungeonEntrance;
            }

            switch (layout.Landmarks[landmarkIndex].Kind)
            {
                case LandmarkKind.Tower:
                    return LandmarkInteractionKind.TowerSurvey;
                case LandmarkKind.SpaceElevator:
                    return LandmarkInteractionKind.OrbitalTether;
                case LandmarkKind.SkyIsland:
                case LandmarkKind.SpaceStation:
                    return LandmarkInteractionKind.SkyPlatform;
                default:
                    return LandmarkInteractionKind.Inspect;
            }
        }

        /// <summary>Unit direction of the ground threshold directly in front of <paramref name="landmark"/>'s facing side.</summary>
        /// <remarks>
        /// Pre: planetRadiusM finite and &gt; 0; offsetM finite and &gt;= 0.
        /// Post: unit direction along the sphere; equals landmark.Direction when both footprint and offset are 0.
        /// Side effects: none.
        /// </remarks>
        public static float3 EntrancePoint(in RunLandmark landmark, float planetRadiusM, float offsetM = 3f)
        {
            Contract.Requires(math.isfinite(planetRadiusM) && planetRadiusM > 0f, "planetRadiusM must be finite and > 0");
            Contract.Requires(math.isfinite(offsetM) && offsetM >= 0f, "offsetM must be finite and >= 0");
            float distM = landmark.FootprintRadiusM + offsetM;
            if (distM <= 0f)
            {
                return landmark.Direction;
            }

            return math.normalize(landmark.Direction * planetRadiusM + landmark.Facing * distM);
        }

        /// <summary>Finds the orbital <see cref="LandmarkKind.SpaceStation"/> paired with <paramref name="elevatorIndex"/>.</summary>
        /// <remarks>
        /// Pre: layout non-null; 0 &lt;= elevatorIndex &lt; layout.Landmarks.Count.
        /// Post: station landmark index sharing the elevator's direction, or -1 if none (or if landmark is not an elevator).
        /// Side effects: none.
        /// </remarks>
        public static int FindPairedStationIndex(LandmarkLayout layout, int elevatorIndex)
        {
            Contract.Requires(layout != null, "layout must not be null");
            Contract.Requires(elevatorIndex >= 0 && elevatorIndex < layout.Landmarks.Count, "elevatorIndex out of range");
            RunLandmark elev = layout.Landmarks[elevatorIndex];
            if (elev.Kind != LandmarkKind.SpaceElevator)
            {
                return -1;
            }

            for (int i = 0; i < layout.Landmarks.Count; i++)
            {
                RunLandmark cand = layout.Landmarks[i];
                if (cand.Kind == LandmarkKind.SpaceStation && math.distancesq(cand.Direction, elev.Direction) < 1e-6f)
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>Finds the ground <see cref="LandmarkKind.SpaceElevator"/> paired with <paramref name="stationIndex"/>.</summary>
        /// <remarks>
        /// Pre: layout non-null; 0 &lt;= stationIndex &lt; layout.Landmarks.Count.
        /// Post: elevator landmark index sharing the station's direction, or -1 if none (or if landmark is not a station).
        /// Side effects: none.
        /// </remarks>
        public static int FindPairedElevatorIndex(LandmarkLayout layout, int stationIndex)
        {
            Contract.Requires(layout != null, "layout must not be null");
            Contract.Requires(stationIndex >= 0 && stationIndex < layout.Landmarks.Count, "stationIndex out of range");
            RunLandmark station = layout.Landmarks[stationIndex];
            if (station.Kind != LandmarkKind.SpaceStation)
            {
                return -1;
            }

            for (int i = 0; i < layout.Landmarks.Count; i++)
            {
                RunLandmark cand = layout.Landmarks[i];
                if (cand.Kind == LandmarkKind.SpaceElevator && math.distancesq(cand.Direction, station.Direction) < 1e-6f)
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>Finds the nearest interactable landmark to <paramref name="playerWorldPos"/>, respecting deck altitude.</summary>
        /// <remarks>
        /// Pre: layout non-null; playerWorldPos finite and non-zero; planetRadiusM, groundReachM and floatingReachM finite and &gt; 0.
        /// Post: valid index in [0, layout.Landmarks.Count) or -1 if no landmark is within interaction reach and vertical band.
        /// Side effects: invokes groundAltitude when non-null.
        /// </remarks>
        public static int FindNearestInteractable(
            LandmarkLayout layout,
            float3 playerWorldPos,
            float planetRadiusM,
            Func<float3, float> groundAltitude,
            float groundReachM = 5f,
            float floatingReachM = 8f)
        {
            Contract.Requires(layout != null, "layout must not be null");
            Contract.Requires(math.all(math.isfinite(playerWorldPos)) && math.lengthsq(playerWorldPos) > 0f,
                "playerWorldPos must be finite and non-zero");
            Contract.Requires(math.isfinite(planetRadiusM) && planetRadiusM > 0f, "planetRadiusM must be finite and > 0");
            Contract.Requires(math.isfinite(groundReachM) && groundReachM > 0f, "groundReachM must be finite and > 0");
            Contract.Requires(math.isfinite(floatingReachM) && floatingReachM > 0f, "floatingReachM must be finite and > 0");

            float playerLen = math.length(playerWorldPos);
            float3 playerDir = playerWorldPos / playerLen;
            float playerAlt = playerLen - planetRadiusM;

            int bestIndex = -1;
            float bestDist = float.PositiveInfinity;

            IReadOnlyList<RunLandmark> landmarks = layout.Landmarks;
            for (int i = 0; i < landmarks.Count; i++)
            {
                RunLandmark l = landmarks[i];
                float baseAlt = groundAltitude != null ? groundAltitude(l.Direction) : 0f;
                if (!l.Solid)
                {
                    float deckAlt = baseAlt + l.AltitudeM;
                    float vOffset = playerAlt - deckAlt;
                    if (vOffset < -4f || vOffset > floatingReachM)
                    {
                        continue;
                    }

                    float deckRadius = math.max(l.FootprintRadiusM, 12f);
                    float3 deckWorld = l.Direction * (planetRadiusM + deckAlt);
                    float3 delta = playerWorldPos - deckWorld;
                    float3 tangent = delta - l.Direction * math.dot(delta, l.Direction);
                    float horizDist = math.length(tangent);
                    if (horizDist <= deckRadius + floatingReachM)
                    {
                        float score = math.length(delta);
                        if (score < bestDist)
                        {
                            bestDist = score;
                            bestIndex = i;
                        }
                    }

                    continue;
                }

                float maxAltDelta = math.max(6f, l.HeightM * 0.25f);
                if (math.abs(playerAlt - baseAlt) > maxAltDelta)
                {
                    continue;
                }

                float3 doorDir = EntrancePoint(l, planetRadiusM, 1.8f);
                float doorArc = SurfaceArcM(playerDir, doorDir, planetRadiusM);
                float centerArc = SurfaceArcM(playerDir, l.Direction, planetRadiusM);
                bool inDoor = doorArc <= groundReachM;
                bool inRim = centerArc <= l.FootprintRadiusM + groundReachM;
                if (!inDoor && !inRim)
                {
                    continue;
                }

                float d = math.min(doorArc, math.max(0f, centerArc - l.FootprintRadiusM));
                if (d < bestDist)
                {
                    bestDist = d;
                    bestIndex = i;
                }
            }

            return bestIndex;
        }

        internal static float SurfaceArcM(float3 dirA, float3 dirB, float planetRadiusM) =>
            math.acos(math.clamp(math.dot(dirA, dirB), -1f, 1f)) * planetRadiusM;
    }

    /// <summary>
    /// Tracks discovered landmarks and surveyed towers that reveal surrounding terrain on the minimap.
    /// REQ: docs/design/planet-world.md#奇觀地標.
    /// </summary>
    /// <remarks>Pre: per method. Post: pure deterministic per-run state. Side effects: mutates internal sets.</remarks>
    public sealed class LandmarkDiscoveryState
    {
        private readonly HashSet<int> _discovered = new HashSet<int>();
        private readonly HashSet<int> _surveyed = new HashSet<int>();

        /// <summary>Number of unique landmarks discovered so far.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int DiscoveredCount => _discovered.Count;

        /// <summary>Number of unique vantage landmarks surveyed so far.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0 and &lt;= DiscoveredCount. Side effects: none.</remarks>
        public int SurveyedCount => _surveyed.Count;

        /// <summary>Radius (m) around a surveyed tower within which landmarks and terrain are revealed.</summary>
        /// <remarks>
        /// Pre: planetRadiusM finite and &gt; 0.
        /// Post: clamped to [180, 640] metres, scaling with planetRadiusM.
        /// Side effects: none.
        /// </remarks>
        public static float SurveyRevealRadiusM(float planetRadiusM)
        {
            Contract.Requires(math.isfinite(planetRadiusM) && planetRadiusM > 0f, "planetRadiusM must be finite and > 0");
            return math.clamp(planetRadiusM * 0.45f, 180f, 640f);
        }

        /// <summary>True if landmark <paramref name="index"/> has been discovered.</summary>
        /// <remarks>Pre: none. Post: false for negative or unseen indices. Side effects: none.</remarks>
        public bool IsDiscovered(int index) => index >= 0 && _discovered.Contains(index);

        /// <summary>True if landmark <paramref name="index"/> has been surveyed.</summary>
        /// <remarks>Pre: none. Post: false for negative or unsurveyed indices. Side effects: none.</remarks>
        public bool IsSurveyed(int index) => index >= 0 && _surveyed.Contains(index);

        /// <summary>Records landmark <paramref name="index"/> as discovered.</summary>
        /// <remarks>
        /// Pre: index &gt;= 0.
        /// Post: true iff newly discovered; IsDiscovered(index) is true afterward.
        /// Side effects: adds index to discovered set.
        /// </remarks>
        public bool TryDiscover(int index)
        {
            Contract.Requires(index >= 0, "index must be >= 0");
            return _discovered.Add(index);
        }

        /// <summary>Surveys landmark <paramref name="landmarkIndex"/> and discovers all wonders within its reveal radius.</summary>
        /// <remarks>
        /// Pre: layout non-null; 0 &lt;= landmarkIndex &lt; layout.Landmarks.Count; planetRadiusM finite and &gt; 0.
        /// Post: returns -1 if already surveyed; otherwise returns count (&gt;= 0) of newly discovered landmarks including
        ///       landmarkIndex itself when previously undiscovered.
        /// Side effects: updates discovered and surveyed sets.
        /// </remarks>
        public int TrySurvey(int landmarkIndex, LandmarkLayout layout, float planetRadiusM)
        {
            Contract.Requires(layout != null, "layout must not be null");
            Contract.Requires(landmarkIndex >= 0 && landmarkIndex < layout.Landmarks.Count, "landmarkIndex out of range");
            Contract.Requires(math.isfinite(planetRadiusM) && planetRadiusM > 0f, "planetRadiusM must be finite and > 0");
            if (!_surveyed.Add(landmarkIndex))
            {
                return -1;
            }

            int newlyDiscovered = _discovered.Add(landmarkIndex) ? 1 : 0;
            float revealM = SurveyRevealRadiusM(planetRadiusM);
            float3 origin = layout.Landmarks[landmarkIndex].Direction;
            IReadOnlyList<RunLandmark> landmarks = layout.Landmarks;
            for (int i = 0; i < landmarks.Count; i++)
            {
                if (LandmarkInteractionRules.SurfaceArcM(origin, landmarks[i].Direction, planetRadiusM) <= revealM &&
                    _discovered.Add(i))
                {
                    newlyDiscovered++;
                }
            }

            return newlyDiscovered;
        }

        /// <summary>True if <paramref name="direction"/> lies within the reveal radius of any surveyed landmark.</summary>
        /// <remarks>
        /// Pre: direction finite and non-zero; layout non-null; planetRadiusM finite and &gt; 0.
        /// Post: true iff at least one surveyed landmark is within SurveyRevealRadiusM(planetRadiusM).
        /// Side effects: none.
        /// </remarks>
        public bool IsRevealed(float3 direction, LandmarkLayout layout, float planetRadiusM)
        {
            Contract.Requires(math.all(math.isfinite(direction)) && math.lengthsq(direction) > 0f,
                "direction must be finite and non-zero");
            Contract.Requires(layout != null, "layout must not be null");
            Contract.Requires(math.isfinite(planetRadiusM) && planetRadiusM > 0f, "planetRadiusM must be finite and > 0");
            if (_surveyed.Count == 0)
            {
                return false;
            }

            float3 normDir = math.normalize(direction);
            float revealM = SurveyRevealRadiusM(planetRadiusM);
            foreach (int surveyedIdx in _surveyed)
            {
                if (surveyedIdx >= 0 && surveyedIdx < layout.Landmarks.Count &&
                    LandmarkInteractionRules.SurfaceArcM(normDir, layout.Landmarks[surveyedIdx].Direction, planetRadiusM) <= revealM)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Effective minimap range (m), expanded inside regions revealed by a surveyed tower.</summary>
        /// <remarks>
        /// Pre: baseRangeM finite and &gt; 0; playerDir finite and non-zero; planetRadiusM finite and &gt; 0.
        /// Post: min(220, baseRangeM * 1.65) when revealed; otherwise baseRangeM.
        /// Side effects: none.
        /// </remarks>
        public float MinimapRangeM(float baseRangeM, float3 playerDir, LandmarkLayout layout, float planetRadiusM)
        {
            Contract.Requires(math.isfinite(baseRangeM) && baseRangeM > 0f, "baseRangeM must be finite and > 0");
            Contract.Requires(math.all(math.isfinite(playerDir)) && math.lengthsq(playerDir) > 0f,
                "playerDir must be finite and non-zero");
            Contract.Requires(math.isfinite(planetRadiusM) && planetRadiusM > 0f, "planetRadiusM must be finite and > 0");
            if (layout != null && IsRevealed(playerDir, layout, planetRadiusM))
            {
                return math.min(220f, baseRangeM * 1.65f);
            }

            return baseRangeM;
        }
    }

    /// <summary>
    /// Spherical horizon and LOD-band selection rules for wonders.
    /// REQ: docs/architecture/planet-tech.md#地平線, docs/design/planet-world.md#奇觀地標.
    /// </summary>
    /// <remarks>Pre: per method. Post: pure math with hysteresis to prevent popping. Side effects: none.</remarks>
    public static class LandmarkLodRules
    {
        /// <summary>Base Near-to-Mid transition distance (m) before footprint and quality scaling.</summary>
        /// <remarks>Pre: none. Post: constant &gt; 0. Side effects: none.</remarks>
        public const float NearBaseM = 120f;

        /// <summary>Base Mid-to-Far transition distance (m) before footprint and quality scaling.</summary>
        /// <remarks>Pre: none. Post: constant &gt; NearBaseM. Side effects: none.</remarks>
        public const float MidBaseM = 240f;

        /// <summary>Multiplier applied when stepping closer to avoid rapid LOD band oscillation.</summary>
        /// <remarks>Pre: none. Post: constant in (0, 1). Side effects: none.</remarks>
        public const float HysteresisFactor = 0.85f;

        /// <summary>Standard standing eye height (m) for horizon calculations.</summary>
        /// <remarks>Pre: none. Post: constant &gt; 0. Side effects: none.</remarks>
        public const float DefaultEyeHeightM = 1.7f;

        /// <summary>Geometric line-of-sight horizon distance (m) between viewer and target heights on a sphere.</summary>
        /// <remarks>
        /// Pre: planetRadiusM finite and &gt; 0; eyeHeightM and targetHeightM finite and &gt;= 0.
        /// Post: sqrt(2 R eye + eye^2) + sqrt(2 R target + target^2).
        /// Side effects: none.
        /// </remarks>
        public static float HorizonDistanceM(float planetRadiusM, float eyeHeightM, float targetHeightM)
        {
            Contract.Requires(math.isfinite(planetRadiusM) && planetRadiusM > 0f, "planetRadiusM must be finite and > 0");
            Contract.Requires(math.isfinite(eyeHeightM) && eyeHeightM >= 0f, "eyeHeightM must be finite and >= 0");
            Contract.Requires(math.isfinite(targetHeightM) && targetHeightM >= 0f, "targetHeightM must be finite and >= 0");
            float eyeHorizon = math.sqrt(2f * planetRadiusM * eyeHeightM + eyeHeightM * eyeHeightM);
            float targetHorizon = math.sqrt(2f * planetRadiusM * targetHeightM + targetHeightM * targetHeightM);
            return eyeHorizon + targetHorizon;
        }

        /// <summary>Maximum distance (m) at which <paramref name="landmark"/> stays visible before horizon culling.</summary>
        /// <remarks>
        /// Pre: planetRadiusM finite and &gt; 0; eyeHeightM finite and &gt;= 0.
        /// Post: &gt;= HorizonDistanceM for the landmark's top altitude plus safety padding.
        /// Side effects: none.
        /// </remarks>
        public static float MaxVisibleDistanceM(in RunLandmark landmark, float planetRadiusM, float eyeHeightM = DefaultEyeHeightM)
        {
            Contract.Requires(math.isfinite(planetRadiusM) && planetRadiusM > 0f, "planetRadiusM must be finite and > 0");
            Contract.Requires(math.isfinite(eyeHeightM) && eyeHeightM >= 0f, "eyeHeightM must be finite and >= 0");
            float topH = math.max(0f, landmark.AltitudeM + landmark.HeightM);
            return HorizonDistanceM(planetRadiusM, eyeHeightM, topH) * 1.15f + landmark.FootprintRadiusM + 24f;
        }

        /// <summary>Evaluates the target <see cref="LandmarkLodBand"/> with hysteresis relative to <paramref name="currentBand"/>.</summary>
        /// <remarks>
        /// Pre: distanceM finite and &gt;= 0; planetRadiusM, qualityScale finite and &gt; 0; eyeHeightM finite and &gt;= 0;
        ///      currentBand defined.
        /// Post: defined LandmarkLodBand monotonically non-decreasing with distanceM.
        /// Side effects: none.
        /// </remarks>
        public static LandmarkLodBand EvaluateBand(
            in RunLandmark landmark,
            float distanceM,
            float planetRadiusM,
            LandmarkLodBand currentBand,
            float qualityScale = 1f,
            float eyeHeightM = DefaultEyeHeightM)
        {
            Contract.Requires(math.isfinite(distanceM) && distanceM >= 0f, "distanceM must be finite and >= 0");
            Contract.Requires(math.isfinite(planetRadiusM) && planetRadiusM > 0f, "planetRadiusM must be finite and > 0");
            Contract.Requires(math.isfinite(qualityScale) && qualityScale > 0f, "qualityScale must be finite and > 0");
            Contract.Requires(math.isfinite(eyeHeightM) && eyeHeightM >= 0f, "eyeHeightM must be finite and >= 0");
            Contract.Requires(Enum.IsDefined(typeof(LandmarkLodBand), currentBand), "currentBand must be defined");

            float nearM = (landmark.Kind == LandmarkKind.SpaceElevator ? 160f : NearBaseM) * qualityScale +
                          landmark.FootprintRadiusM * 2f;
            float midM = math.max(nearM + 20f, MidBaseM * qualityScale + landmark.FootprintRadiusM * 3f);
            float maxVisM = math.max(midM + 20f, MaxVisibleDistanceM(landmark, planetRadiusM, eyeHeightM));

            float nearCutoff = currentBand > LandmarkLodBand.Near ? nearM * HysteresisFactor : nearM;
            float midCutoff = currentBand > LandmarkLodBand.Mid ? midM * HysteresisFactor : midM;
            float hideCutoff = currentBand == LandmarkLodBand.Hidden ? maxVisM * HysteresisFactor : maxVisM;

            if (distanceM <= nearCutoff)
            {
                return LandmarkLodBand.Near;
            }

            if (distanceM <= midCutoff)
            {
                return LandmarkLodBand.Mid;
            }

            if (distanceM <= hideCutoff)
            {
                return LandmarkLodBand.Far;
            }

            return LandmarkLodBand.Hidden;
        }
    }
}
