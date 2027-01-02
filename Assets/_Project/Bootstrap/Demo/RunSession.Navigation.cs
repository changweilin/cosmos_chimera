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
        private float _navBeaconDiamondBaseY;
        private Mesh _navBeaconBeamMesh;
        private MeshFilter _navBeaconBeamFilter;
        private Mesh _navBeaconDiamondMesh;
        private Material _navBeaconBeamMat;
        private Material _navBeaconDiamondMat;
        private bool _navBeaconUsingLightShaft;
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

            if (TryGetTrackedMapPin(out WorldMapPin pin))
            {
                detail = new QuestHintDetail(
                    "map_pin_" + pin.PinId,
                    QuestCategoryKind.SideQuest,
                    pin.Label,
                    string.Empty,
                    true,
                    false,
                    "前往自訂圖釘：" + pin.Label,
                    Array.Empty<string>(),
                    QuestNavTargetKind.None,
                    IsOverworldCradle ? StoryPlanetId.CradleMoon : StoryPlanetId.MotherPlanet,
                    -1,
                    string.Empty,
                    -1,
                    pin.Label);
                hasWorldTarget = true;
                targetDir = pin.Direction;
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
            if (_rig == null || _surface == null || _toonShader == null || IsInsideAnyInterior)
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
                Vector3 lp = _navBeaconDiamond.localPosition;
                lp.y = _navBeaconDiamondBaseY + Mathf.Sin(Time.time * 2.2f) * 0.25f;
                _navBeaconDiamond.localPosition = lp;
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
            float beamHalfWidth = largePlanet ? 0.72f : 0.45f;
            _navBeaconDiamondBaseY = largePlanet ? 8.5f : 5.5f;

            _navBeaconIsMain = true;
            Color beamCol = new Color(0.98f, 0.80f, 0.24f, 0.58f);
            Color diamondCol = new Color(1.0f, 0.88f, 0.36f);

            Shader shaftShader = Resources.Load<Shader>("LightShaft") ?? Shader.Find("Cosmimera/LightShaft");
            _navBeaconUsingLightShaft = shaftShader != null;
            _navBeaconBeamMat = _navBeaconUsingLightShaft
                ? new Material(shaftShader)
                : PlanetLook.CreatureMaterial(_toonShader, beamCol, 0f);
            _navBeaconDiamondMat = PlanetLook.CreatureMaterial(_toonShader, diamondCol, 0.02f);

            _navBeaconBeamMesh = BuildBeaconRibbonMesh(beamHeight, beamHalfWidth, beamCol);
            var beam = new GameObject("BeaconBeam");
            beam.transform.SetParent(_navBeaconRoot.transform, false);
            _navBeaconBeamFilter = beam.AddComponent<MeshFilter>();
            _navBeaconBeamFilter.sharedMesh = _navBeaconBeamMesh;
            beam.AddComponent<MeshRenderer>().sharedMaterial = _navBeaconBeamMat;

            _navBeaconDiamondMesh = BuildOctahedronMesh(largePlanet ? 0.95f : 0.65f, largePlanet ? 1.45f : 1.0f);
            var diamond = new GameObject("BeaconDiamond");
            diamond.transform.SetParent(_navBeaconRoot.transform, false);
            diamond.transform.localPosition = new Vector3(0f, _navBeaconDiamondBaseY, 0f);
            diamond.AddComponent<MeshFilter>().sharedMesh = _navBeaconDiamondMesh;
            diamond.AddComponent<MeshRenderer>().sharedMaterial = _navBeaconDiamondMat;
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
                ? new Color(0.98f, 0.80f, 0.24f, 0.58f)
                : new Color(0.26f, 0.86f, 0.96f, 0.58f);
            Color diamondCol = isMain
                ? new Color(1.0f, 0.88f, 0.36f)
                : new Color(0.38f, 0.94f, 1.0f);

            if (_navBeaconUsingLightShaft && _navBeaconBeamMesh != null)
            {
                Color[] colors = _navBeaconBeamMesh.colors;
                for (int i = 0; i < colors.Length; i++) colors[i] = beamCol;
                _navBeaconBeamMesh.colors = colors;
            }
            else
            {
                _navBeaconBeamMat.color = beamCol;
            }
            _navBeaconDiamondMat.color = diamondCol;
        }

        private static Mesh BuildBeaconRibbonMesh(float height, float halfWidth, Color vertexColor)
        {
            var mesh = new Mesh { name = "NavBeaconRibbon" };
            // Crossed vertical quads so the additive LightShaft ribbon reads from any azimuth.
            var verts = new[]
            {
                new Vector3(-halfWidth, 0f, 0f), new Vector3(halfWidth, 0f, 0f),
                new Vector3(halfWidth, height, 0f), new Vector3(-halfWidth, height, 0f),
                new Vector3(0f, 0f, -halfWidth), new Vector3(0f, 0f, halfWidth),
                new Vector3(0f, height, halfWidth), new Vector3(0f, height, -halfWidth),
            };
            var uvs = new[]
            {
                new Vector2(0.08f, 0f), new Vector2(0.08f, 1f),
                new Vector2(1.0f, 1f), new Vector2(1.0f, 0f),
                new Vector2(0.08f, 0f), new Vector2(0.08f, 1f),
                new Vector2(1.0f, 1f), new Vector2(1.0f, 0f),
            };
            var colors = new Color[8];
            for (int i = 0; i < 8; i++) colors[i] = vertexColor;
            var tris = new[]
            {
                0, 1, 2, 0, 2, 3,
                4, 5, 6, 4, 6, 7,
            };
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.colors = colors;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh BuildOctahedronMesh(float radius, float halfHeight)
        {
            var mesh = new Mesh { name = "NavBeaconCrystal" };
            Vector3 top = new Vector3(0f, halfHeight, 0f);
            Vector3 bot = new Vector3(0f, -halfHeight, 0f);
            Vector3 p0 = new Vector3(radius, 0f, 0f);
            Vector3 p1 = new Vector3(0f, 0f, radius);
            Vector3 p2 = new Vector3(-radius, 0f, 0f);
            Vector3 p3 = new Vector3(0f, 0f, -radius);
            var verts = new[]
            {
                top, p0, p1, top, p1, p2, top, p2, p3, top, p3, p0,
                bot, p1, p0, bot, p2, p1, bot, p3, p2, bot, p0, p3,
            };
            var tris = new int[verts.Length];
            for (int i = 0; i < tris.Length; i++) tris[i] = i;
            mesh.vertices = verts;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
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
            _navBeaconBeamFilter = null;
            if (_navBeaconBeamMesh != null)
            {
                Destroy(_navBeaconBeamMesh);
                _navBeaconBeamMesh = null;
            }
            if (_navBeaconDiamondMesh != null)
            {
                Destroy(_navBeaconDiamondMesh);
                _navBeaconDiamondMesh = null;
            }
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
