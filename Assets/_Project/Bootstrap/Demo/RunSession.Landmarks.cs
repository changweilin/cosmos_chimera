using System;
using Cosmimera.GameData;
using Cosmimera.WorldGen;
using Unity.Mathematics;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// Landmark discovery, tower vantage map reveal, floating platform / orbital tether interaction,
    /// and horizon-culled far-LOD driving (P3-29).
    /// REQ: docs/design/planet-world.md#奇觀地標, docs/architecture/planet-tech.md#地平線.
    /// </summary>
    public sealed partial class RunSession
    {
        private readonly LandmarkDiscoveryState _landmarkDiscovery = new LandmarkDiscoveryState();
        private int _nearestLandmarkIndex = -1;
        private LandmarkInteractionKind _nearestLandmarkKind = LandmarkInteractionKind.None;
        private float _landmarkLodQualityScale = 1f;

        private string LandmarkDisplayName(LandmarkKind kind) => _copy.Ui("ui.landmark.kind." + kind);

        private void StepLandmarks(float3 playerPos)
        {
            if (_rig == null || _landmarks == null)
            {
                _nearestLandmarkIndex = -1;
                _nearestLandmarkKind = LandmarkInteractionKind.None;
                return;
            }

            if (!IsInsideAnyInterior)
            {
                _landmarkView?.SyncLod(playerPos, _landmarkLodQualityScale);
            }

            _nearestLandmarkIndex = -1;
            _nearestLandmarkKind = LandmarkInteractionKind.None;

            if (IsInsideAnyInterior || _setup.IsBeginnerQuest ||
                (_team != null && _team.InCombat) || _encounter.HasActiveTrainerBattle ||
                HasActiveBeginnerTrainerBattle || _activeEncounterTrainerId >= 0)
            {
                return;
            }

            float radius = _rig.Config.Radius;
            float playerLen = math.length(playerPos);
            if (playerLen <= 1e-4f)
            {
                return;
            }

            float3 playerDir = playerPos / playerLen;
            float playerAlt = playerLen - radius;
            Func<float3, float> groundAlt = _surface != null ? _surface.GroundAltitude : (Func<float3, float>)(_ => 0f);

            for (int i = 0; i < _landmarks.Landmarks.Count; i++)
            {
                if (_landmarkDiscovery.IsDiscovered(i))
                {
                    continue;
                }

                RunLandmark l = _landmarks.Landmarks[i];
                float baseAlt = groundAlt(l.Direction);
                bool close;
                if (!l.Solid)
                {
                    float deckAlt = baseAlt + l.AltitudeM;
                    float3 deckWorld = l.Direction * (radius + deckAlt);
                    float3 delta = playerPos - deckWorld;
                    float3 tangent = delta - l.Direction * math.dot(delta, l.Direction);
                    close = math.abs(playerAlt - deckAlt) <= 12f &&
                            math.length(tangent) <= math.max(l.FootprintRadiusM, 12f) + 14f;
                }
                else
                {
                    float arc = math.acos(math.clamp(math.dot(playerDir, l.Direction), -1f, 1f)) * radius;
                    close = arc <= l.FootprintRadiusM + 18f &&
                            math.abs(playerAlt - baseAlt) <= math.max(10f, l.HeightM * 0.4f);
                }

                if (close && _landmarkDiscovery.TryDiscover(i))
                {
                    Toast(_copy.Ui("ui.landmark.toast.discovered")
                        .Replace("{landmark}", LandmarkDisplayName(l.Kind)));
                }
            }

            int nearest = LandmarkInteractionRules.FindNearestInteractable(_landmarks, playerPos, radius, groundAlt);
            if (nearest >= 0)
            {
                _nearestLandmarkIndex = nearest;
                _nearestLandmarkKind = LandmarkInteractionRules.Classify(_landmarks, nearest);
            }
        }

        private string LandmarkInteractPromptText()
        {
            string trialPrompt = TrialInteractPromptText();
            if (!string.IsNullOrEmpty(trialPrompt))
            {
                return trialPrompt;
            }

            if (_nearestLandmarkIndex < 0 || _landmarks == null ||
                _nearestLandmarkIndex >= _landmarks.Landmarks.Count ||
                IsInsideAnyInterior || _setup.IsBeginnerQuest ||
                (_team != null && _team.InCombat) || _encounter.HasActiveTrainerBattle ||
                HasActiveBeginnerTrainerBattle || _activeEncounterTrainerId >= 0)
            {
                return null;
            }

            RunLandmark l = _landmarks.Landmarks[_nearestLandmarkIndex];
            string name = LandmarkDisplayName(l.Kind);
            switch (_nearestLandmarkKind)
            {
                case LandmarkInteractionKind.TowerSurvey:
                    return _copy.Ui(_landmarkDiscovery.IsSurveyed(_nearestLandmarkIndex)
                        ? "ui.landmark.prompt.surveyed"
                        : "ui.landmark.prompt.survey").Replace("{landmark}", name);
                case LandmarkInteractionKind.OrbitalTether:
                {
                    bool canRide = _utilities != null && _utilities.Contains(FieldUtility.Levitate);
                    return _copy.Ui(canRide
                        ? "ui.landmark.prompt.tether_ride"
                        : "ui.landmark.prompt.tether_locked").Replace("{landmark}", name);
                }
                case LandmarkInteractionKind.SkyPlatform:
                    if (l.Kind == LandmarkKind.SpaceStation &&
                        _landmarkDiscovery.IsSurveyed(_nearestLandmarkIndex) &&
                        LandmarkInteractionRules.FindPairedElevatorIndex(_landmarks, _nearestLandmarkIndex) >= 0)
                    {
                        return _copy.Ui("ui.landmark.prompt.station_descend").Replace("{landmark}", name);
                    }

                    return _copy.Ui("ui.landmark.prompt.sky_platform").Replace("{landmark}", name);
                case LandmarkInteractionKind.DungeonEntrance:
                case LandmarkInteractionKind.Inspect:
                    return _copy.Ui("ui.landmark.prompt.inspect").Replace("{landmark}", name);
                default:
                    return null;
            }
        }

        private bool TryLandmarkInteract()
        {
            if (_nearestLandmarkIndex < 0 || _landmarks == null ||
                _nearestLandmarkIndex >= _landmarks.Landmarks.Count ||
                IsInsideAnyInterior || _setup.IsBeginnerQuest ||
                (_team != null && _team.InCombat) || _encounter.HasActiveTrainerBattle ||
                HasActiveBeginnerTrainerBattle || _activeEncounterTrainerId >= 0)
            {
                return false;
            }

            int idx = _nearestLandmarkIndex;
            RunLandmark l = _landmarks.Landmarks[idx];
            string name = LandmarkDisplayName(l.Kind);
            float radius = _rig.Config.Radius;
            Func<float3, float> groundAlt = _surface != null ? _surface.GroundAltitude : (Func<float3, float>)(_ => 0f);

            switch (_nearestLandmarkKind)
            {
                case LandmarkInteractionKind.TowerSurvey:
                {
                    int revealed = _landmarkDiscovery.TrySurvey(idx, _landmarks, radius);
                    if (revealed >= 0)
                    {
                        _landmarkView?.SetSurveyed(idx, true);
                        _characterAnimDriver?.TriggerCommandPoint();
                        int rangeM = (int)math.round(LandmarkDiscoveryState.SurveyRevealRadiusM(radius));
                        Toast(_copy.Ui("ui.landmark.toast.surveyed")
                            .Replace("{landmark}", name)
                            .Replace("{radius}", rangeM.ToString())
                            .Replace("{count}", revealed.ToString()));
                    }
                    else
                    {
                        Toast(_copy.Ui("ui.landmark.toast.surveyed_again").Replace("{landmark}", name));
                    }

                    return true;
                }
                case LandmarkInteractionKind.OrbitalTether:
                {
                    _landmarkDiscovery.TryDiscover(idx);
                    if (_utilities == null || !_utilities.Contains(FieldUtility.Levitate))
                    {
                        Toast(_copy.Ui("ui.landmark.toast.tether_locked"));
                        return true;
                    }

                    int stationIdx = LandmarkInteractionRules.FindPairedStationIndex(_landmarks, idx);
                    if (stationIdx < 0)
                    {
                        Toast(_copy.Ui("ui.landmark.toast.inspect").Replace("{landmark}", name));
                        return true;
                    }

                    RunLandmark station = _landmarks.Landmarks[stationIdx];
                    float deckAlt = groundAlt(l.Direction) + station.AltitudeM + 1.2f;
                    RelocatePlayerAndParty(station.Direction, deckAlt);
                    _landmarkDiscovery.TryDiscover(stationIdx);
                    Toast(_copy.Ui("ui.landmark.toast.tether_ascend"));
                    return true;
                }
                case LandmarkInteractionKind.SkyPlatform:
                {
                    int revealed = _landmarkDiscovery.TrySurvey(idx, _landmarks, radius);
                    if (revealed >= 0)
                    {
                        _landmarkView?.SetSurveyed(idx, true);
                        _characterAnimDriver?.TriggerCommandPoint();
                        int rangeM = (int)math.round(LandmarkDiscoveryState.SurveyRevealRadiusM(radius));
                        Toast(_copy.Ui("ui.landmark.toast.surveyed")
                            .Replace("{landmark}", name)
                            .Replace("{radius}", rangeM.ToString())
                            .Replace("{count}", revealed.ToString()));
                        return true;
                    }

                    if (l.Kind == LandmarkKind.SpaceStation)
                    {
                        int elevIdx = LandmarkInteractionRules.FindPairedElevatorIndex(_landmarks, idx);
                        if (elevIdx >= 0)
                        {
                            RunLandmark elev = _landmarks.Landmarks[elevIdx];
                            float3 exitDir = LandmarkInteractionRules.EntrancePoint(elev, radius, 3.5f);
                            RelocatePlayerAndParty(exitDir, groundAlt(exitDir) + 1.0f);
                            Toast(_copy.Ui("ui.landmark.toast.station_descend"));
                            return true;
                        }
                    }

                    Toast(_copy.Ui("ui.landmark.toast.surveyed_again").Replace("{landmark}", name));
                    return true;
                }
                case LandmarkInteractionKind.DungeonEntrance:
                case LandmarkInteractionKind.Inspect:
                    _landmarkDiscovery.TryDiscover(idx);
                    Toast(_copy.Ui("ui.landmark.toast.inspect").Replace("{landmark}", name));
                    return true;
                default:
                    return false;
            }
        }
    }
}
