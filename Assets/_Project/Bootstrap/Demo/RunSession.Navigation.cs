using System;
using Cosmimera.GameData;
using Cosmimera.Lobby;
using Cosmimera.Planet;
using Cosmimera.Save;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    public sealed partial class RunSession
    {
        private bool _navDirty = true;
        private QuestHintDetail _navDetailCached;
        private bool _navHasTargetCached;
        private float3 _navTargetDirCached;
        private string _navCrossNoteCached = string.Empty;
        private string _trackedQuestFallback = string.Empty;

        private GameObject _navBeaconRoot;
        private Transform _navBeaconDiamond;
        private Material _navBeaconBeamMat;
        private Material _navBeaconDiamondMat;
        private bool _navBeaconIsMain;
        private float3 _navBeaconDir;
        private bool _navBeaconPlaced;

        internal string ActiveNavigationQuestIdForTests
        {
            get
            {
                ResolveActiveNavigation(out QuestHintDetail detail, out _, out _, out _);
                return detail.QuestId;
            }
        }

        internal bool TryGetActiveNavigationTargetForTests(out float3 dir)
        {
            ResolveActiveNavigation(out _, out bool hasTarget, out dir, out _);
            return hasTarget;
        }

        internal bool SetTrackedQuestForTests(string questId) =>
            SetTrackedQuestFromUi(questId, out _);

        internal void InvalidateNavigationCache()
        {
            _navDirty = true;
            _navBeaconPlaced = false;
            _hudNavQuestId = null;
        }

        internal bool SetTrackedQuestFromUi(string questId, out string error)
        {
            error = string.Empty;
            LobbySave save = _setup.Services?.Save;
            if (save == null)
            {
                _trackedQuestFallback = questId ?? string.Empty;
                InvalidateNavigationCache();
                return true;
            }

            LobbySave candidate = save.Clone();
            candidate.SetTrackedQuest(questId);
            if (!_setup.Services.CommitSave(candidate, out error))
            {
                return false;
            }

            InvalidateNavigationCache();
            return true;
        }

        private string FormatActiveNavigationSummaryForJournal()
        {
            if ((!_setup.IsLobbyPlanet && !IsOverworldCradle) || _setup.IsBeginnerQuest || _rig == null)
            {
                return string.Empty;
            }

            ResolveActiveNavigation(out _, out bool hasTarget, out float3 targetDir, out string crossNote);
            if (!string.IsNullOrEmpty(crossNote))
            {
                return crossNote;
            }

            if (!hasTarget)
            {
                return string.Empty;
            }

            float3 here = _rig.Config.ToDirection(PlayerPosition());
            float meters = math.acos(math.clamp(math.dot(here, targetDir), -1f, 1f)) * _rig.Config.Radius;
            int metersRounded = (int)Math.Round(meters, MidpointRounding.AwayFromZero);
            if (metersRounded <= 25)
            {
                return "★ " + _copy.Ui("ui.quests.arrived");
            }

            string dist = DemoNavigation.FormatDistance(metersRounded);
            if (DemoNavigation.TryBearing(here, targetDir, _rig.CameraRig.Heading, out float angle))
            {
                string arrow = DemoNavigation.CompassArrow(angle);
                int absAngle = (int)Math.Round(math.abs(angle), MidpointRounding.AwayFromZero);
                string bearing = absAngle < 10
                    ? _copy.Ui("ui.hud.bearing_ahead")
                    : _copy.Ui(angle < 0f ? "ui.hud.bearing_left" : "ui.hud.bearing_right")
                        .Replace("{angle}", absAngle.ToString());
                return $"{arrow} {bearing} · {dist}";
            }

            return dist;
        }

        private void ResolveActiveNavigation(
            out QuestHintDetail detail,
            out bool hasWorldTarget,
            out float3 targetDir,
            out string crossPlanetNote)
        {
            if ((!_setup.IsLobbyPlanet && !IsOverworldCradle) || _setup.IsBeginnerQuest)
            {
                detail = default;
                hasWorldTarget = false;
                targetDir = float3.zero;
                crossPlanetNote = string.Empty;
                return;
            }

            if (!_navDirty && !string.IsNullOrEmpty(_navDetailCached.QuestId))
            {
                detail = _navDetailCached;
                hasWorldTarget = _navHasTargetCached;
                targetDir = _navTargetDirCached;
                crossPlanetNote = _navCrossNoteCached;
                return;
            }

            StoryProgressSnapshot snap = BuildStorySnapshot();
            PlanetSize maxUnlocked = ResolveUnlockedPlanetSize(_setup.Services?.Save);
            detail = QuestNavigationRules.ResolveTrackedQuest(
                snap, maxUnlocked, StoryFriendDisplayName(), StoryRivalDisplayName());

            StoryPlanetId currentPlanet = IsOverworldCradle ? StoryPlanetId.CradleMoon : StoryPlanetId.MotherPlanet;
            crossPlanetNote = QuestNavigationRules.ResolveCrossPlanetNote(detail, currentPlanet);

            hasWorldTarget = false;
            targetDir = float3.zero;
            if (string.IsNullOrEmpty(crossPlanetNote))
            {
                hasWorldTarget = TryResolveTargetDirection(detail, out targetDir);
            }

            _navDetailCached = detail;
            _navHasTargetCached = hasWorldTarget;
            _navTargetDirCached = targetDir;
            _navCrossNoteCached = crossPlanetNote;
            _navDirty = false;
        }

        private bool TryResolveTargetDirection(in QuestHintDetail detail, out float3 dir)
        {
            dir = float3.zero;
            switch (detail.TargetKind)
            {
                case QuestNavTargetKind.MotherSettlement:
                {
                    int idx = detail.TargetSettlementIndex;
                    if (idx < 0) return false;
                    for (int i = 0; i < _lobbyGatekeepers.Count; i++)
                    {
                        if (_lobbyGatekeepers[i].SettlementIndex == idx && !_discoveredSettlements.Contains(idx))
                        {
                            dir = _lobbyGatekeepers[i].Dir;
                            return math.lengthsq(dir) > 0.5f;
                        }
                    }

                    if (_layout != null && idx < _layout.Settlements.Count)
                    {
                        dir = _layout.Settlements[idx].Center;
                        return math.lengthsq(dir) > 0.5f;
                    }
                    return false;
                }
                case QuestNavTargetKind.MotherTrialEntrance:
                {
                    if (_landmarks == null || string.IsNullOrEmpty(detail.TargetTerrainId))
                    {
                        return false;
                    }

                    for (int i = 0; i < _landmarks.Entrances.Count; i++)
                    {
                        DungeonEntranceSite site = _landmarks.Entrances[i];
                        if (string.Equals(site.TerrainId, detail.TargetTerrainId, StringComparison.Ordinal) &&
                            site.LandmarkIndex >= 0 && site.LandmarkIndex < _landmarks.Landmarks.Count)
                        {
                            dir = _landmarks.Landmarks[site.LandmarkIndex].Direction;
                            return math.lengthsq(dir) > 0.5f;
                        }
                    }
                    return false;
                }
                case QuestNavTargetKind.RoamingRegion:
                {
                    if (_plan != null && detail.TargetRegionIndex >= 0 && detail.TargetRegionIndex < _plan.Regions.Count)
                    {
                        dir = _plan.Regions[detail.TargetRegionIndex].Center;
                        return math.lengthsq(dir) > 0.5f;
                    }
                    return false;
                }
                case QuestNavTargetKind.CradleMoonHome:
                {
                    dir = StartAnchorDirection();
                    return math.lengthsq(dir) > 0.5f;
                }
                default:
                    return false;
            }
        }

        private void StepNavigationBeacon(float3 playerDir)
        {
            if (_rig == null || _surface == null || _toonShader == null || TrialInside)
            {
                SetNavigationBeaconActive(false);
                return;
            }

            bool hasTarget = false;
            float3 targetDir = float3.zero;
            bool isMain = true;

            if (_setup.IsBeginnerQuest && _bqTracker != null &&
                _bqTracker.Stage == BeginnerQuestStage.FriendFieldTutorial &&
                _bqTracker.FieldStep == BeginnerFieldStep.ReachBossLair &&
                _bqBossDef != null)
            {
                hasTarget = math.lengthsq(_bqBossDirection) > 0.5f;
                targetDir = _bqBossDirection;
                isMain = true;
            }
            else if ((_setup.IsLobbyPlanet || IsOverworldCradle) && !_setup.IsBeginnerQuest)
            {
                ResolveActiveNavigation(out QuestHintDetail detail, out bool worldTarget, out float3 resolvedDir, out _);
                hasTarget = worldTarget;
                targetDir = resolvedDir;
                isMain = detail.Kind == QuestCategoryKind.MainStory;
            }

            if (!hasTarget || math.lengthsq(targetDir) < 0.5f)
            {
                SetNavigationBeaconActive(false);
                return;
            }

            targetDir = math.normalize(targetDir);
            float distM = math.acos(math.clamp(math.dot(playerDir, targetDir), -1f, 1f)) * _rig.Config.Radius;
            if (distM < 8f)
            {
                SetNavigationBeaconActive(false);
                return;
            }

            EnsureNavigationBeacon();
            SetNavigationBeaconActive(true);
            ApplyNavigationBeaconStyle(isMain);

            if (!_navBeaconPlaced || math.distancesq(_navBeaconDir, targetDir) > 1e-8f)
            {
                _navBeaconDir = targetDir;
                _navBeaconPlaced = true;
                PlanetFrame frame = PlanetFrame.FromUp(targetDir);
                float groundAlt = _surface.GroundAltitude(targetDir);
                float3 baseWorld = _rig.Config.ToWorld(targetDir, groundAlt);
                _navBeaconRoot.transform.SetPositionAndRotation(
                    new Vector3(baseWorld.x, baseWorld.y, baseWorld.z),
                    Quaternion.LookRotation((Vector3)frame.North, (Vector3)frame.Up));
            }

            if (_navBeaconDiamond != null)
            {
                _navBeaconDiamond.Rotate(0f, 45f * Time.deltaTime, 0f, Space.Self);
            }
        }

        private void EnsureNavigationBeacon()
        {
            if (_navBeaconRoot != null)
            {
                return;
            }

            _navBeaconRoot = new GameObject("QuestNavigationBeacon");
            bool largePlanet = _rig.Config.Radius >= 1000f;
            float beamHeight = largePlanet ? 52f : 26f;

            _navBeaconIsMain = true;
            Color beamCol = new Color(0.98f, 0.80f, 0.24f, 0.72f);
            Color diamondCol = new Color(1.0f, 0.88f, 0.36f);
            _navBeaconBeamMat = PlanetLook.CreatureMaterial(_toonShader, beamCol, 0f);
            _navBeaconDiamondMat = PlanetLook.CreatureMaterial(_toonShader, diamondCol, 0.02f);

            GameObject beam = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            UnityEngine.Object.Destroy(beam.GetComponent<Collider>());
            beam.transform.SetParent(_navBeaconRoot.transform, false);
            beam.transform.localPosition = new Vector3(0f, beamHeight * 0.5f, 0f);
            beam.transform.localScale = new Vector3(0.32f, beamHeight * 0.5f, 0.32f);
            beam.GetComponent<Renderer>().sharedMaterial = _navBeaconBeamMat;

            GameObject diamond = GameObject.CreatePrimitive(PrimitiveType.Cube);
            UnityEngine.Object.Destroy(diamond.GetComponent<Collider>());
            diamond.transform.SetParent(_navBeaconRoot.transform, false);
            diamond.transform.localPosition = new Vector3(0f, largePlanet ? 8.5f : 5.5f, 0f);
            diamond.transform.localRotation = Quaternion.Euler(45f, 0f, 45f);
            diamond.transform.localScale = Vector3.one * (largePlanet ? 1.8f : 1.25f);
            diamond.GetComponent<Renderer>().sharedMaterial = _navBeaconDiamondMat;
            _navBeaconDiamond = diamond.transform;
        }

        private void ApplyNavigationBeaconStyle(bool isMain)
        {
            if (_navBeaconBeamMat == null || _navBeaconDiamondMat == null || _navBeaconIsMain == isMain)
            {
                return;
            }

            _navBeaconIsMain = isMain;
            Color beamCol = isMain
                ? new Color(0.98f, 0.80f, 0.24f, 0.72f)
                : new Color(0.26f, 0.86f, 0.96f, 0.72f);
            Color diamondCol = isMain
                ? new Color(1.0f, 0.88f, 0.36f)
                : new Color(0.38f, 0.94f, 1.0f);
            _navBeaconBeamMat.color = beamCol;
            _navBeaconDiamondMat.color = diamondCol;
        }

        private void SetNavigationBeaconActive(bool active)
        {
            if (_navBeaconRoot != null && _navBeaconRoot.activeSelf != active)
            {
                _navBeaconRoot.SetActive(active);
            }
        }

        private void DisposeNavigationBeacon()
        {
            if (_navBeaconRoot != null)
            {
                Destroy(_navBeaconRoot);
                _navBeaconRoot = null;
            }
            _navBeaconDiamond = null;
            if (_navBeaconBeamMat != null)
            {
                Destroy(_navBeaconBeamMat);
                _navBeaconBeamMat = null;
            }
            if (_navBeaconDiamondMat != null)
            {
                Destroy(_navBeaconDiamondMat);
                _navBeaconDiamondMat = null;
            }
            _navBeaconPlaced = false;
        }
    }
}
