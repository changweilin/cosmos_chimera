using System;
using System.Collections.Generic;
using Cosmimera.Lobby;
using Cosmimera.Planet;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// Cradle Moon narrative landmarks (P3-41): Observation Hill [O], Star-Sea Forge Plaza [F] with
    /// Sun/Moon/Star starter pedestals, and Ancient Star Gate ((G)) linking back to Mother Planet #1.
    /// REQ: docs/story/world_maps/regions/region_00_cradle_planet.md.
    /// </summary>
    public sealed partial class RunSession
    {
        private const float CradleLandmarkInteractRadiusM = 5.0f;
        private const float CradleStarGateInteractRadiusM = 6.0f;
        private const float CradlePedestalTopHeightM = 0.45f;

        private CradleLandmarksPlan _cradleLandmarks;
        private GameObject _cradleLandmarksRoot;
        private GameObject _cradleForgePlazaRoot;
        private GameObject _cradleObservationHillRoot;
        private GameObject _tutorialGrass;
        private GameObject _cradleAncientStarGateRoot;
        private readonly List<UnityEngine.Object> _cradleLandmarksOwned = new List<UnityEngine.Object>();
        private int _nearestCradleLandmark = -1; // -1 none, 0 ObservationHill, 1 ForgePlaza, 2 AncientStarGate

        internal CradleLandmarksPlan CradleLandmarksPlanForTests => _cradleLandmarks;
        internal GameObject CradleForgePlazaRootForTests => _cradleForgePlazaRoot;
        internal GameObject CradleObservationHillRootForTests => _cradleObservationHillRoot;
        internal GameObject CradleAncientStarGateRootForTests => _cradleAncientStarGateRoot;

        internal bool InteractCradleLandmarkForTests(CradleLandmarkKind kind)
        {
            if (_cradleLandmarks == null)
            {
                return false;
            }

            return ExecuteCradleLandmarkInteraction(kind);
        }

        private void ConfigureCradleLandmarks(
            in PlanetConfig config,
            Func<float3, bool> isLand,
            Shader toonShader,
            Shader propsShader)
        {
            DisposeCradleLandmarks();
            if (!_setup.IsBeginnerQuest && !IsOverworldCradle)
            {
                return;
            }

            float3 villageCenter = StartAnchorDirection();
            _cradleLandmarks = CradleLandmarksPlanner.Plan(
                villageCenter,
                config.Radius,
                d =>
                    (isLand == null || isLand(d)) &&
                    (_surface == null || _surface.IsOffWalls(d)) &&
                    (_clearance == null || !_clearance.IsInsideBuilding(d, 2.5f)));

            if (toonShader == null)
            {
                return;
            }

            _cradleLandmarksRoot = new GameObject("CradleLandmarks");
            _cradleLandmarksRoot.transform.SetParent(transform, false);

            Material stoneMat = PlanetLook.CreatureMaterial(toonShader, new Color(0.64f, 0.62f, 0.56f), 0f);
            Material darkStoneMat = PlanetLook.CreatureMaterial(toonShader, new Color(0.36f, 0.35f, 0.33f), 0f);
            Material bronzeMat = PlanetLook.CreatureMaterial(toonShader, new Color(0.76f, 0.58f, 0.28f), 0f);
            Material hearthMat = PlanetLook.CreatureMaterial(toonShader, new Color(0.98f, 0.64f, 0.24f), 0f);
            Material sunMat = PlanetLook.CreatureMaterial(toonShader, new Color(0.96f, 0.58f, 0.18f), 0f);
            Material moonMat = PlanetLook.CreatureMaterial(toonShader, new Color(0.45f, 0.64f, 0.96f), 0f);
            Material starMat = PlanetLook.CreatureMaterial(toonShader, new Color(0.96f, 0.88f, 0.28f), 0f);
            Material portalCoreMat = PlanetLook.CreatureMaterial(toonShader, new Color(0.42f, 0.86f, 1.00f), 0f);
            _cradleLandmarksOwned.Add(stoneMat);
            _cradleLandmarksOwned.Add(darkStoneMat);
            _cradleLandmarksOwned.Add(bronzeMat);
            _cradleLandmarksOwned.Add(hearthMat);
            _cradleLandmarksOwned.Add(sunMat);
            _cradleLandmarksOwned.Add(moonMat);
            _cradleLandmarksOwned.Add(starMat);
            _cradleLandmarksOwned.Add(portalCoreMat);

            BuildCradleForgePlaza(config, stoneMat, bronzeMat, hearthMat, new[] { sunMat, moonMat, starMat });
            BuildCradleObservationHill(config, stoneMat, darkStoneMat, bronzeMat, portalCoreMat);
            BuildCradleAncientStarGate(config, stoneMat, darkStoneMat, bronzeMat, portalCoreMat);
        }

        private void BuildCradleForgePlaza(
            in PlanetConfig config,
            Material stoneMat,
            Material bronzeMat,
            Material hearthMat,
            Material[] pedestalAccentMats)
        {
            CradleLandmarkSite site = _cradleLandmarks.ForgePlaza;
            float alt = _surface != null ? _surface.GroundAltitude(site.Direction) : 0f;
            float3 world = config.ToWorld(site.Direction, alt);

            var root = new GameObject("Cradle_ForgePlaza");
            root.transform.SetParent(_cradleLandmarksRoot.transform, false);
            root.transform.SetPositionAndRotation(
                new Vector3(world.x, world.y, world.z),
                Quaternion.LookRotation((Vector3)site.Facing, (Vector3)site.Direction));

            // Flat circular stone dais (no collider so walking across never snags).
            AddCradleVisual(root.transform, "PlazaDais", PrimitiveType.Cylinder,
                new Vector3(0f, -0.02f, 0f),
                new Vector3(site.FootprintRadiusM * 2f, 0.08f, site.FootprintRadiusM * 2f), stoneMat);
            AddCradleVisual(root.transform, "StarCompassRing", PrimitiveType.Cylinder,
                new Vector3(0f, 0.04f, 0f),
                new Vector3(site.FootprintRadiusM * 1.35f, 0.04f, site.FootprintRadiusM * 1.35f), bronzeMat);
            AddCradleVisual(root.transform, "PlazaInnerStone", PrimitiveType.Cylinder,
                new Vector3(0f, 0.055f, 0f),
                new Vector3(site.FootprintRadiusM * 1.24f, 0.035f, site.FootprintRadiusM * 1.24f), stoneMat);
            AddCradleVisual(root.transform, "HearthEmblem", PrimitiveType.Cylinder,
                new Vector3(0f, 0.08f, 0f), new Vector3(1.8f, 0.05f, 1.8f), hearthMat);

            for (int i = 0; i < _cradleLandmarks.StarterPedestalDirections.Count; i++)
            {
                float3 pedDir = _cradleLandmarks.StarterPedestalDirections[i];
                float pedAlt = _surface != null ? _surface.GroundAltitude(pedDir) : 0f;
                float3 pedWorld = config.ToWorld(pedDir, pedAlt);
                PlanetFrame pf = PlanetFrame.FromUp(pedDir);

                var ped = new GameObject($"Pedestal_{i}");
                ped.transform.SetParent(root.transform, true);
                ped.transform.SetPositionAndRotation(
                    new Vector3(pedWorld.x, pedWorld.y, pedWorld.z),
                    Quaternion.LookRotation((Vector3)(-pf.North), (Vector3)pedDir));

                AddCradleVisual(ped.transform, "Base", PrimitiveType.Cylinder,
                    new Vector3(0f, CradlePedestalTopHeightM * 0.5f, 0f),
                    new Vector3(1.5f, CradlePedestalTopHeightM * 0.5f, 1.5f), stoneMat);
                AddCradleVisual(ped.transform, "AccentRing", PrimitiveType.Cylinder,
                    new Vector3(0f, CradlePedestalTopHeightM + 0.01f, 0f),
                    new Vector3(1.32f, 0.025f, 1.32f), pedestalAccentMats[i % pedestalAccentMats.Length]);
            }

            _cradleForgePlazaRoot = root;
        }

        private void BuildCradleObservationHill(
            in PlanetConfig config,
            Material stoneMat,
            Material darkStoneMat,
            Material bronzeMat,
            Material lensMat)
        {
            CradleLandmarkSite site = _cradleLandmarks.ObservationHill;
            float alt = _surface != null ? _surface.GroundAltitude(site.Direction) : 0f;
            float3 world = config.ToWorld(site.Direction, alt);

            var root = new GameObject("Cradle_ObservationHill");
            root.transform.SetParent(_cradleLandmarksRoot.transform, false);
            root.transform.SetPositionAndRotation(
                new Vector3(world.x, world.y, world.z),
                Quaternion.LookRotation((Vector3)site.Facing, (Vector3)site.Direction));

            // Low lookout stone deck
            AddCradleVisual(root.transform, "LookoutDeck", PrimitiveType.Cylinder,
                new Vector3(0f, 0.1f, 0f), new Vector3(4.2f, 0.12f, 4.2f), stoneMat);
            AddCradleVisual(root.transform, "DeckRim", PrimitiveType.Cylinder,
                new Vector3(0f, 0.18f, 0f), new Vector3(3.6f, 0.08f, 3.6f), darkStoneMat);

            // Brass wind-vane pole & crossbars
            GameObject pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pole.name = "WindVanePole";
            pole.transform.SetParent(root.transform, false);
            pole.transform.localPosition = new Vector3(0f, 1.8f, 0f);
            pole.transform.localScale = new Vector3(0.22f, 1.7f, 0.22f);
            pole.GetComponent<Renderer>().sharedMaterial = bronzeMat;

            AddCradleVisual(root.transform, "CrossbarEW", PrimitiveType.Cube,
                new Vector3(0f, 3.0f, 0f), new Vector3(1.8f, 0.1f, 0.1f), bronzeMat);
            AddCradleVisual(root.transform, "CrossbarNS", PrimitiveType.Cube,
                new Vector3(0f, 3.0f, 0f), new Vector3(0.1f, 0.1f, 1.8f), bronzeMat);

            // Star-track pointer aimed toward the fixed Mother Planet overhead.
            float3 motherDir = SkyMoon.MotherDirection(site.Direction, new float3(0f, 1f, 0f));
            GameObject pointer = AddCradleVisual(root.transform, "StarTrackPointer", PrimitiveType.Cylinder,
                new Vector3(0f, 3.4f, 0f), new Vector3(0.12f, 1.35f, 0.12f), bronzeMat);
            pointer.transform.rotation = Quaternion.FromToRotation(Vector3.up, (Vector3)motherDir);

            AddCradleVisual(root.transform, "SightLens", PrimitiveType.Sphere,
                new Vector3(0f, 3.55f, 0f), new Vector3(0.45f, 0.45f, 0.45f), lensMat);

            if (_setup.IsBeginnerQuest)
            {
                _tutorialGrass = new GameObject("Tinder");
                _tutorialGrass.transform.SetParent(root.transform, false);
                _tutorialGrass.SetActive(false);
                for (int i = 0; i < 32; i++)
                {
                    Quaternion yaw = Quaternion.Euler(0f, i * 137.5f, 0f);
                    Vector3 foot = yaw * new Vector3(0f, 0.24f, 1.2f + (i % 4) * 0.22f);
                    GameObject blade = AddCradleVisual(_tutorialGrass.transform, "DryGrass", PrimitiveType.Cube,
                        foot + new Vector3(0f, 0.23f, 0f), new Vector3(0.09f, 0.5f + i % 3 * 0.12f, 0.04f), bronzeMat);
                    blade.transform.localRotation = yaw * Quaternion.Euler(24f, 0f, 12f);
                }
            }
            _cradleObservationHillRoot = root;
        }

        private void BuildCradleAncientStarGate(
            in PlanetConfig config,
            Material stoneMat,
            Material darkStoneMat,
            Material bronzeMat,
            Material portalCoreMat)
        {
            CradleLandmarkSite site = _cradleLandmarks.AncientStarGate;
            float alt = _surface != null ? _surface.GroundAltitude(site.Direction) : 0f;
            float3 world = config.ToWorld(site.Direction, alt);

            var root = new GameObject("Cradle_AncientStarGate");
            root.transform.SetParent(_cradleLandmarksRoot.transform, false);
            root.transform.SetPositionAndRotation(
                new Vector3(world.x, world.y, world.z),
                Quaternion.LookRotation((Vector3)site.Facing, (Vector3)site.Direction));

            // Stepped stone threshold
            AddCradleVisual(root.transform, "ThresholdBase", PrimitiveType.Cube,
                new Vector3(0f, 0.08f, 0f), new Vector3(6.8f, 0.16f, 3.2f), darkStoneMat);
            AddCradleVisual(root.transform, "ThresholdStep", PrimitiveType.Cube,
                new Vector3(0f, 0.22f, 0f), new Vector3(5.8f, 0.14f, 2.4f), stoneMat);

            // Twin weathered stone pillars flanking the star ring
            GameObject leftPillar = GameObject.CreatePrimitive(PrimitiveType.Cube);
            leftPillar.name = "LeftPillar";
            leftPillar.transform.SetParent(root.transform, false);
            leftPillar.transform.localPosition = new Vector3(-3.0f, 2.0f, 0f);
            leftPillar.transform.localScale = new Vector3(1.0f, 3.8f, 1.3f);
            leftPillar.GetComponent<Renderer>().sharedMaterial = stoneMat;

            GameObject rightPillar = GameObject.CreatePrimitive(PrimitiveType.Cube);
            rightPillar.name = "RightPillar";
            rightPillar.transform.SetParent(root.transform, false);
            rightPillar.transform.localPosition = new Vector3(3.0f, 2.0f, 0f);
            rightPillar.transform.localScale = new Vector3(1.0f, 3.8f, 1.3f);
            rightPillar.GetComponent<Renderer>().sharedMaterial = stoneMat;

            // 12-segment bronze-and-stone circular ring arch centered at y = 3.8 m
            const int segments = 12;
            const float ringRadius = 2.7f;
            const float ringCenterY = 3.8f;
            for (int i = 0; i < segments; i++)
            {
                float a = i * (2f * math.PI / segments);
                Vector3 pos = new Vector3(math.cos(a) * ringRadius, ringCenterY + math.sin(a) * ringRadius, 0f);
                GameObject seg = AddCradleVisual(
                    root.transform,
                    $"RingSegment_{i}",
                    PrimitiveType.Cube,
                    pos,
                    new Vector3(0.55f, 1.55f, 0.72f),
                    (i % 2 == 0) ? bronzeMat : stoneMat);
                seg.transform.localRotation = Quaternion.Euler(0f, 0f, a * Mathf.Rad2Deg);
            }

            // Glowing star-rift portal core disc inside the ring arch
            GameObject core = AddCradleVisual(root.transform, "PortalCore", PrimitiveType.Cylinder,
                new Vector3(0f, ringCenterY, 0f), new Vector3(ringRadius * 1.65f, 0.05f, ringRadius * 1.65f), portalCoreMat);
            core.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

            _cradleAncientStarGateRoot = root;
        }

        private static GameObject AddCradleVisual(
            Transform parent,
            string name,
            PrimitiveType type,
            Vector3 localPos,
            Vector3 localScale,
            Material material)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            Collider col = go.GetComponent<Collider>();
            if (col != null)
            {
                Destroy(col);
            }

            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            Renderer r = go.GetComponent<Renderer>();
            if (r != null)
            {
                r.sharedMaterial = material;
                r.shadowCastingMode = ShadowCastingMode.On;
            }

            return go;
        }

        private void StepCradleLandmarks(float3 player)
        {
            if (_tutorialGrass != null && _tutorialGrass.activeSelf != TeachingUpdraft)
                _tutorialGrass.SetActive(TeachingUpdraft);
            _nearestCradleLandmark = -1;
            if (_cradleLandmarks == null || IsInsideAnyInterior || _rig == null ||
                (_team != null && _team.InCombat) || _encounter.HasActiveTrainerBattle ||
                HasActiveBeginnerTrainerBattle || _activeEncounterTrainerId >= 0)
            {
                return;
            }

            float3 playerDir = _rig.Config.ToDirection(player);
            float radius = _rig.Config.Radius;

            float dHill = math.acos(math.clamp(math.dot(playerDir, _cradleLandmarks.ObservationHill.Direction), -1f, 1f)) * radius;
            float dPlaza = math.acos(math.clamp(math.dot(playerDir, _cradleLandmarks.ForgePlaza.Direction), -1f, 1f)) * radius;
            float dGate = math.acos(math.clamp(math.dot(playerDir, _cradleLandmarks.AncientStarGate.Direction), -1f, 1f)) * radius;

            float best = float.PositiveInfinity;
            float hillRange = TeachingUpdraft ? _balance.Chemistry.UpdraftRadiusMm * 0.001f : CradleLandmarkInteractRadiusM;
            if (dHill <= hillRange && dHill < best)
            {
                best = dHill;
                _nearestCradleLandmark = 0;
            }

            if (dPlaza <= CradleLandmarkInteractRadiusM && dPlaza < best)
            {
                best = dPlaza;
                _nearestCradleLandmark = 1;
            }

            if (dGate <= CradleStarGateInteractRadiusM && dGate < best)
            {
                _nearestCradleLandmark = 2;
            }
        }

        private bool IsAncientStarGateUnlocked() =>
            !_setup.IsBeginnerQuest || (_bqTracker != null && _bqTracker.Stage >= BeginnerQuestStage.MainWorldLobby);

        private string CradleLandmarkPromptText()
        {
            if (_nearestCradleLandmark < 0 || _cradleLandmarks == null)
            {
                return null;
            }

            return _nearestCradleLandmark switch
            {
                0 when TeachingUpdraft => "用好友的火種點燃乾草，靠近風向儀乘氣流升空",
                0 => "查看" + _copy.Ui("world.landmark.cradle_observatory_slope.name") + "（黃銅風向儀與星軌指針）",
                1 => "查看" + _copy.Ui("world.landmark.cradle_forge_plaza.name") + "（日／月／星石台）",
                2 => IsAncientStarGateUnlocked()
                    ? "啟動" + _copy.Ui("world.landmark.cradle_ancient_stargate.name") + "（躍遷至母星 #1 " + _copy.Ui("world.settlement.01_tidewatch.name") + "）"
                    : "查看" + _copy.Ui("world.landmark.cradle_ancient_stargate.name") + "（通往母星 #1 " + _copy.Ui("world.settlement.01_tidewatch.name") + "）",
                _ => null,
            };
        }

        private bool TryCradleLandmarkInteract()
        {
            if (_nearestCradleLandmark < 0 || _cradleLandmarks == null)
            {
                return false;
            }

            return ExecuteCradleLandmarkInteraction((CradleLandmarkKind)_nearestCradleLandmark);
        }

        private bool ExecuteCradleLandmarkInteraction(CradleLandmarkKind kind)
        {
            switch (kind)
            {
                case CradleLandmarkKind.ObservationHill:
                {
                    if (TeachingUpdraft)
                        return IgniteTutorialGrass();

                    bool canopyActive = SilentCanopyRules.IsCanopyActive(
                        _setup.IsLobbyPlanet, _setup.PlanetType?.Id, _setup.IsHomesteadPlanet, BuildStorySnapshot());
                    Toast(canopyActive
                        ? "觀測站草坡：黃銅星軌指針正對頭頂的蔚藍母星，靜默天幕銀弧仍環繞天際。"
                        : "觀測站草坡：靜默天幕已經消散，母星與星海正澄澈地閃耀著。");
                    return true;
                }
                case CradleLandmarkKind.ForgePlaza:
                    Toast("星海鍛爐廣場：日／月／星三座石台刻滿古航海紋章，是搖籃星旅人出發的起點。");
                    return true;
                case CradleLandmarkKind.AncientStarGate:
                    if (!IsAncientStarGateUnlocked())
                    {
                        Toast("古星門尚未啟動：完成搖籃山脊的試煉後即可躍遷至母星 #1 潮見宿場。");
                        return true;
                    }

                    _outcome.TravelToLobbyPlanet = true;
                    Toast("古星門啟動，正躍遷前往母星 #1 潮見宿場……");
                    End(true, false);
                    return true;
                default:
                    return false;
            }
        }

        private void DisposeCradleLandmarks()
        {
            if (_cradleLandmarksRoot != null)
            {
                Destroy(_cradleLandmarksRoot);
            }

            for (int i = 0; i < _cradleLandmarksOwned.Count; i++)
            {
                if (_cradleLandmarksOwned[i] != null)
                {
                    Destroy(_cradleLandmarksOwned[i]);
                }
            }

            _cradleLandmarksOwned.Clear();
            _cradleLandmarksRoot = null;
            _cradleForgePlazaRoot = null;
            _cradleObservationHillRoot = null;
            _cradleAncientStarGateRoot = null;
            _cradleLandmarks = null;
            _tutorialGrass = null;
            _nearestCradleLandmark = -1;
        }
    }
}
