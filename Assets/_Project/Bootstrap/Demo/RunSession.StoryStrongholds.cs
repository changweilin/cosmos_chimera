using System;
using System.Collections.Generic;
using Cosmimera.Combat;
using Cosmimera.Lobby;
using Cosmimera.Planet;
using Cosmimera.Save;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// Presentation, interactions, and ADR-0011 independent interior scenes for the Mother Planet's remaining
    /// P3-41 story geography: 4 Black Hole strongholds, #3 Bronze Star-Charter Plaza (青銅星憲廣場),
    /// and 9x2 settlement blockade props / civil hidden points.
    /// REQ: docs/story/world_maps/WORLD_MAP_ATLAS.md, docs/decisions/ADR-0011-interior-dungeon-sphere.md.
    /// </summary>
    public sealed partial class RunSession
    {
        private const float StrongholdInteractRadiusM = 5.0f;
        private const float StrongholdBossRadiusM = 5.5f;
        private const float CharterPlazaInteractRadiusM = 6.5f;
        private const float StoryPropInteractRadiusM = 4.2f;
        private const int StrongholdCount = 4;

        private sealed class StrongholdRuntime
        {
            public BlackHoleStrongholdSpec Spec;
            public StoryStrongholdPortalSite Site;
            public RoomDungeonGeometry Geometry;
            public PlanetWalls Walls;
            public GameObject PortalRoot;
            public Renderer PortalPadRenderer;
            public bool ShownUnlocked;
            public GameObject InteriorRoot;
            public PlanetTerrain InteriorTerrain;
            public DungeonAtmosphere Mood;
        }

        private enum StoryInteractKind
        {
            None = 0,
            Portal = 1,
            InteriorExit = 2,
            InteriorBoss = 3,
            CharterPlaza = 4,
            BlockadeProp = 5,
            CivilHiddenPoint = 6,
        }

        private MotherPlanetStoryPlan _storyPlan;
        private readonly StrongholdRuntime[] _strongholds = new StrongholdRuntime[StrongholdCount];
        private readonly GameObject[] _blockadeRoots = new GameObject[StoryStrongholdsPlanner.MotherSettlementCount];
        private readonly GameObject[] _blockadeActiveVisuals = new GameObject[StoryStrongholdsPlanner.MotherSettlementCount];
        private readonly GameObject[] _hiddenPointRoots = new GameObject[StoryStrongholdsPlanner.MotherSettlementCount];

        private GameObject _charterPlazaRoot;
        private GameObject _charterAstrolabeRoot;

        private Material _storyTerrainMaterial;
        private Shader _storyToonShader;
        private Shader _storyPropsShader;
        private Material _storyPortalLockedMat;
        private Material _storyPortalUnlockedMat;
        private bool _storyBlockadesShownEnforced;
        private bool _storyAstrolabeShownAwakened;

        private bool _strongholdInside;
        private int _activeStrongholdIndex = -1;
        private bool _strongholdTransitPending;
        private float3 _strongholdTransitDir;

        private StoryInteractKind _nearestStoryInteractKind;
        private int _nearestStoryInteractIndex = -1;

        private readonly List<GameObject> _strongholdHiddenRoots = new List<GameObject>();
        private readonly List<Behaviour> _strongholdDisabledBehaviours = new List<Behaviour>();
        private readonly List<int> _strongholdSuspendedWild = new List<int>();
        private readonly List<UnityEngine.Object> _storyOwned = new List<UnityEngine.Object>();

        private bool StrongholdInside => _strongholdInside;

        internal MotherPlanetStoryPlan StoryStrongholdsPlanForTests => _storyPlan;
        internal bool StrongholdInsideForTests => _strongholdInside;
        internal BlackHoleStrongholdKind? ActiveStrongholdKindForTests =>
            _strongholdInside && _activeStrongholdIndex >= 0 ? (BlackHoleStrongholdKind?)_activeStrongholdIndex : null;
        internal GameObject BronzeCharterPlazaRootForTests => _charterPlazaRoot;
        internal GameObject BronzeCharterAstrolabeRootForTests => _charterAstrolabeRoot;
        internal GameObject StrongholdPortalRootForTests(BlackHoleStrongholdKind kind) =>
            _strongholds[(int)kind]?.PortalRoot;
        internal GameObject StrongholdInteriorRootForTests =>
            _activeStrongholdIndex >= 0 ? _strongholds[_activeStrongholdIndex]?.InteriorRoot : null;
        internal GameObject BlockadePropRootForTests(int settlementIndex) =>
            settlementIndex >= 0 && settlementIndex < _blockadeRoots.Length ? _blockadeRoots[settlementIndex] : null;
        internal GameObject BlockadeActiveVisualForTests(int settlementIndex) =>
            settlementIndex >= 0 && settlementIndex < _blockadeActiveVisuals.Length ? _blockadeActiveVisuals[settlementIndex] : null;
        internal GameObject CivilHiddenPointRootForTests(int settlementIndex) =>
            settlementIndex >= 0 && settlementIndex < _hiddenPointRoots.Length ? _hiddenPointRoots[settlementIndex] : null;

        internal bool EnterStrongholdForTests(BlackHoleStrongholdKind kind)
        {
            int idx = (int)kind;
            if (idx < 0 || idx >= StrongholdCount || _strongholds[idx] == null ||
                TrialInside || TunnelInside || SingularityDomeInside || _strongholdInside)
            {
                return false;
            }

            if (IsStoryTransitBlockedByCombat())
            {
                return false;
            }

            if (!CanEnterStrongholdNow(kind))
            {
                return false;
            }

            EnterStronghold(idx);
            return true;
        }

        internal bool ExitStrongholdForTests()
        {
            if (!_strongholdInside)
            {
                return false;
            }

            ExitStronghold();
            return true;
        }

        internal bool TriggerStrongholdBossForTests()
        {
            if (!_strongholdInside || _activeStrongholdIndex < 0)
            {
                return false;
            }

            return TriggerStrongholdBoss((BlackHoleStrongholdKind)_activeStrongholdIndex);
        }

        internal bool InteractBronzeCharterPlazaForTests()
        {
            if (_storyPlan == null)
            {
                return false;
            }

            ExecuteCharterPlazaInteract();
            return true;
        }

        internal bool InteractStoryPropForTests(SettlementStoryPropKind kind, int settlementIndex)
        {
            if (_storyPlan == null || settlementIndex < 0 || settlementIndex >= StoryStrongholdsPlanner.MotherSettlementCount)
            {
                return false;
            }

            ExecuteStoryPropInteract(kind, settlementIndex);
            return true;
        }

        private void ConfigureStoryStrongholds(
            in PlanetConfig config,
            Func<float3, bool> isLand,
            Material terrainMaterial,
            Shader toonShader,
            Shader propsShader)
        {
            DisposeStoryStrongholds();
            if (!_setup.IsLobbyPlanet || _layout == null || _layout.Settlements.Count < StoryStrongholdsPlanner.MotherSettlementCount)
            {
                return;
            }

            _storyTerrainMaterial = terrainMaterial;
            _storyToonShader = toonShader;
            _storyPropsShader = propsShader;

            var centers = new float3[StoryStrongholdsPlanner.MotherSettlementCount];
            for (int i = 0; i < centers.Length; i++)
            {
                centers[i] = _layout.Settlements[i].Center;
            }

            _storyPlan = StoryStrongholdsPlanner.PlanMotherPlanet(
                centers,
                config.Radius,
                d =>
                    (isLand == null || isLand(d)) &&
                    (_surface == null || _surface.IsOffWalls(d)) &&
                    (_clearance == null || !_clearance.IsInsideBuilding(d, 3f)));

            for (int i = 0; i < StrongholdCount; i++)
            {
                var kind = (BlackHoleStrongholdKind)i;
                BlackHoleStrongholdSpec spec = StoryStrongholdsPlanner.BuildStrongholdLayout(kind);
                StoryStrongholdPortalSite site = _storyPlan.GetStronghold(kind);
                RoomDungeonGeometry geom = RoomDungeonGeometry.Build(spec.Layout, config.Radius, site.PortalDirection);
                PlanetWalls walls = geom.BuildWalls(config);
                _strongholds[i] = new StrongholdRuntime
                {
                    Spec = spec,
                    Site = site,
                    Geometry = geom,
                    Walls = walls,
                };
            }

            if (toonShader != null)
            {
                _storyPortalLockedMat = PlanetLook.CreatureMaterial(toonShader, new Color(0.32f, 0.30f, 0.38f), 0f);
                _storyPortalUnlockedMat = PlanetLook.CreatureMaterial(toonShader, new Color(0.92f, 0.42f, 0.28f), 0f);
                _storyOwned.Add(_storyPortalLockedMat);
                _storyOwned.Add(_storyPortalUnlockedMat);

                for (int i = 0; i < StrongholdCount; i++)
                {
                    BuildStrongholdPortal(config, toonShader, _strongholds[i]);
                }

                BuildBronzeCharterPlaza(config, toonShader, _storyPlan.BronzeCharterPlaza);
                BuildSettlementStoryProps(config, toonShader);
                SyncStoryStrongholdsVisualState();
            }
        }

        private void BuildStrongholdPortal(in PlanetConfig config, Shader toonShader, StrongholdRuntime runtime)
        {
            StoryStrongholdPortalSite site = runtime.Site;
            float alt = _surface != null ? _surface.GroundAltitude(site.PortalDirection) : 0f;
            float3 world = config.ToWorld(site.PortalDirection, alt);

            var root = new GameObject("StoryStrongholdPortal_" + site.Kind);
            root.transform.SetParent(transform, false);
            root.transform.SetPositionAndRotation(
                new Vector3(world.x, world.y, world.z),
                Quaternion.LookRotation((Vector3)site.PortalFacing, (Vector3)site.PortalDirection));

            Color frameColor = site.Kind switch
            {
                BlackHoleStrongholdKind.SilentRelayCellar => new Color(0.22f, 0.26f, 0.32f),
                BlackHoleStrongholdKind.ThousandTonPressYard => new Color(0.30f, 0.22f, 0.18f),
                BlackHoleStrongholdKind.InkTideArchiveVault => new Color(0.16f, 0.20f, 0.30f),
                _ => new Color(0.38f, 0.16f, 0.16f),
            };
            Material frameMat = PlanetLook.CreatureMaterial(toonShader, frameColor, 0f);
            Material darkMat = PlanetLook.CreatureMaterial(toonShader, new Color(0.05f, 0.05f, 0.08f), 0f);
            _storyOwned.Add(frameMat);
            _storyOwned.Add(darkMat);

            AddNoColliderPrimitive(root.transform, "LeftPillar", PrimitiveType.Cube,
                new Vector3(-1.9f, 2.0f, 0f), new Vector3(0.9f, 4.0f, 1.2f), frameMat);
            AddNoColliderPrimitive(root.transform, "RightPillar", PrimitiveType.Cube,
                new Vector3(1.9f, 2.0f, 0f), new Vector3(0.9f, 4.0f, 1.2f), frameMat);
            AddNoColliderPrimitive(root.transform, "ArchLintel", PrimitiveType.Cube,
                new Vector3(0f, 4.1f, 0f), new Vector3(4.9f, 0.8f, 1.4f), frameMat);
            AddNoColliderPrimitive(root.transform, "InteriorThreshold", PrimitiveType.Cube,
                new Vector3(0f, 1.9f, 0.28f), new Vector3(2.9f, 3.6f, 0.3f), darkMat);

            GameObject pad = AddNoColliderPrimitive(root.transform, "PortalPad", PrimitiveType.Cylinder,
                new Vector3(0f, 0.05f, -1.0f), new Vector3(2.5f, 0.05f, 2.5f), _storyPortalLockedMat);

            runtime.PortalRoot = root;
            runtime.PortalPadRenderer = pad.GetComponent<Renderer>();
            runtime.ShownUnlocked = false;
        }

        private void BuildBronzeCharterPlaza(in PlanetConfig config, Shader toonShader, BronzeCharterPlazaSite site)
        {
            float alt = _surface != null ? _surface.GroundAltitude(site.CenterDirection) : 0f;
            float3 world = config.ToWorld(site.CenterDirection, alt);

            var root = new GameObject("BronzeCharterPlaza_S3");
            root.transform.SetParent(transform, false);
            root.transform.SetPositionAndRotation(
                new Vector3(world.x, world.y, world.z),
                Quaternion.LookRotation((Vector3)site.Facing, (Vector3)site.CenterDirection));

            Material stoneMat = PlanetLook.CreatureMaterial(toonShader, new Color(0.62f, 0.58f, 0.52f), 0f);
            Material bronzeMat = PlanetLook.CreatureMaterial(toonShader, new Color(0.74f, 0.55f, 0.26f), 0f);
            Material patinaMat = PlanetLook.CreatureMaterial(toonShader, new Color(0.28f, 0.56f, 0.48f), 0f);
            Material skyGoldMat = PlanetLook.CreatureMaterial(toonShader, new Color(0.98f, 0.84f, 0.38f), 0f);
            _storyOwned.Add(stoneMat);
            _storyOwned.Add(bronzeMat);
            _storyOwned.Add(patinaMat);
            _storyOwned.Add(skyGoldMat);

            // Flat non-colliding monumental bronze dais so player movement never snags.
            AddNoColliderPrimitive(root.transform, "PlazaStoneBase", PrimitiveType.Cylinder,
                new Vector3(0f, -0.02f, 0f),
                new Vector3(site.PlazaRadiusM * 2f, 0.08f, site.PlazaRadiusM * 2f), stoneMat);
            AddNoColliderPrimitive(root.transform, "BronzeCharterRing", PrimitiveType.Cylinder,
                new Vector3(0f, 0.04f, 0f),
                new Vector3(site.PlazaRadiusM * 1.45f, 0.04f, site.PlazaRadiusM * 1.45f), bronzeMat);
            AddNoColliderPrimitive(root.transform, "InnerCharterSeal", PrimitiveType.Cylinder,
                new Vector3(0f, 0.06f, 0f),
                new Vector3(site.PlazaRadiusM * 1.15f, 0.03f, site.PlazaRadiusM * 1.15f), patinaMat);
            AddNoColliderPrimitive(root.transform, "CenterDial", PrimitiveType.Cylinder,
                new Vector3(0f, 0.09f, 0f), new Vector3(2.4f, 0.06f, 2.4f), bronzeMat);

            for (int i = 0; i < site.ThreeOathBeaconDirections.Count; i++)
            {
                float3 bDir = site.ThreeOathBeaconDirections[i];
                float bAlt = _surface != null ? _surface.GroundAltitude(bDir) : 0f;
                float3 bWorld = config.ToWorld(bDir, bAlt);
                PlanetFrame pf = PlanetFrame.FromUp(bDir);

                var beacon = new GameObject($"OathBeacon_{i}");
                beacon.transform.SetParent(root.transform, true);
                beacon.transform.SetPositionAndRotation(
                    new Vector3(bWorld.x, bWorld.y, bWorld.z),
                    Quaternion.LookRotation((Vector3)pf.North, (Vector3)bDir));

                AddNoColliderPrimitive(beacon.transform, "Plinth", PrimitiveType.Cylinder,
                    new Vector3(0f, 0.4f, 0f), new Vector3(0.95f, 0.4f, 0.95f), stoneMat);
                AddNoColliderPrimitive(beacon.transform, "Shaft", PrimitiveType.Cylinder,
                    new Vector3(0f, 1.5f, 0f), new Vector3(0.45f, 1.1f, 0.45f), bronzeMat);
                AddNoColliderPrimitive(beacon.transform, "Crest", PrimitiveType.Sphere,
                    new Vector3(0f, 2.8f, 0f), new Vector3(0.55f, 0.55f, 0.55f), patinaMat);
            }

            // Elevated Sky Astrolabe ring awakened after the Ch.07 finale / NG+ unlock (Ch.11 anchor).
            var astrolabe = new GameObject("AstrolabeRing");
            astrolabe.transform.SetParent(root.transform, false);
            astrolabe.transform.localPosition = new Vector3(0f, 9.0f, 0f);
            const int segs = 12;
            float ringR = site.AstrolabeRadiusM;
            for (int i = 0; i < segs; i++)
            {
                float ang = i * (2f * Mathf.PI / segs);
                GameObject seg = AddNoColliderPrimitive(
                    astrolabe.transform,
                    $"Arc_{i}",
                    PrimitiveType.Cube,
                    new Vector3(Mathf.Sin(ang) * ringR, 0f, Mathf.Cos(ang) * ringR),
                    new Vector3(2.8f, 0.35f, 0.45f),
                    skyGoldMat);
                seg.transform.localRotation = Quaternion.Euler(0f, ang * Mathf.Rad2Deg, 0f);
            }

            AddNoColliderPrimitive(astrolabe.transform, "AstrolabeCore", PrimitiveType.Sphere,
                Vector3.zero, new Vector3(1.2f, 1.2f, 1.2f), skyGoldMat);
            astrolabe.SetActive(false);

            _charterPlazaRoot = root;
            _charterAstrolabeRoot = astrolabe;
            _storyAstrolabeShownAwakened = false;
        }

        private void BuildSettlementStoryProps(in PlanetConfig config, Shader toonShader)
        {
            Material blackIronMat = PlanetLook.CreatureMaterial(toonShader, new Color(0.14f, 0.14f, 0.18f), 0f);
            Material warningMat = PlanetLook.CreatureMaterial(toonShader, new Color(0.95f, 0.28f, 0.22f), 0f);
            Material timberMat = PlanetLook.CreatureMaterial(toonShader, new Color(0.46f, 0.34f, 0.22f), 0f);
            Material lanternMat = PlanetLook.CreatureMaterial(toonShader, new Color(0.98f, 0.78f, 0.32f), 0f);
            _storyOwned.Add(blackIronMat);
            _storyOwned.Add(warningMat);
            _storyOwned.Add(timberMat);
            _storyOwned.Add(lanternMat);

            for (int i = 0; i < _storyPlan.BlockadeProps.Count; i++)
            {
                SettlementStoryPropSite b = _storyPlan.BlockadeProps[i];
                float bAlt = _surface != null ? _surface.GroundAltitude(b.Direction) : 0f;
                float3 bWorld = config.ToWorld(b.Direction, bAlt);

                var bRoot = new GameObject($"StoryBlockade_S{i + 1}_{b.PropId}");
                bRoot.transform.SetParent(transform, false);
                bRoot.transform.SetPositionAndRotation(
                    new Vector3(bWorld.x, bWorld.y, bWorld.z),
                    Quaternion.LookRotation((Vector3)b.Facing, (Vector3)b.Direction));

                AddNoColliderPrimitive(bRoot.transform, "BasePlinth", PrimitiveType.Cube,
                    new Vector3(0f, 0.25f, 0f), new Vector3(1.6f, 0.5f, 0.9f), blackIronMat);

                var enforcedGroup = new GameObject("EnforcedFixture");
                enforcedGroup.transform.SetParent(bRoot.transform, false);
                AddNoColliderPrimitive(enforcedGroup.transform, "BarrierPost", PrimitiveType.Cube,
                    new Vector3(0f, 1.35f, 0f), new Vector3(0.38f, 2.2f, 0.38f), blackIronMat);
                AddNoColliderPrimitive(enforcedGroup.transform, "CrossBar", PrimitiveType.Cube,
                    new Vector3(0f, 1.25f, 0f), new Vector3(2.4f, 0.24f, 0.22f), blackIronMat);
                AddNoColliderPrimitive(enforcedGroup.transform, "WarningBeacon", PrimitiveType.Sphere,
                    new Vector3(0f, 2.65f, 0f), new Vector3(0.55f, 0.55f, 0.55f), warningMat);

                _blockadeRoots[i] = bRoot;
                _blockadeActiveVisuals[i] = enforcedGroup;
            }

            for (int i = 0; i < _storyPlan.CivilHiddenPoints.Count; i++)
            {
                SettlementStoryPropSite h = _storyPlan.CivilHiddenPoints[i];
                float hAlt = _surface != null ? _surface.GroundAltitude(h.Direction) : 0f;
                float3 hWorld = config.ToWorld(h.Direction, hAlt);

                var hRoot = new GameObject($"StoryHiddenPoint_S{i + 1}_{h.PropId}");
                hRoot.transform.SetParent(transform, false);
                hRoot.transform.SetPositionAndRotation(
                    new Vector3(hWorld.x, hWorld.y, hWorld.z),
                    Quaternion.LookRotation((Vector3)h.Facing, (Vector3)h.Direction));

                AddNoColliderPrimitive(hRoot.transform, "MarkerCrate", PrimitiveType.Cube,
                    new Vector3(0f, 0.4f, 0f), new Vector3(0.95f, 0.8f, 0.85f), timberMat);
                AddNoColliderPrimitive(hRoot.transform, "LanternPost", PrimitiveType.Cylinder,
                    new Vector3(0.45f, 0.95f, 0.2f), new Vector3(0.12f, 0.95f, 0.12f), timberMat);
                AddNoColliderPrimitive(hRoot.transform, "StarLantern", PrimitiveType.Sphere,
                    new Vector3(0.45f, 1.95f, 0.2f), new Vector3(0.36f, 0.36f, 0.36f), lanternMat);

                _hiddenPointRoots[i] = hRoot;
            }

            _storyBlockadesShownEnforced = true;
        }

        private void SyncStoryStrongholdsVisualState()
        {
            if (_storyPlan == null)
            {
                return;
            }

            StoryProgressSnapshot snap = BuildStorySnapshot();
            for (int i = 0; i < StrongholdCount; i++)
            {
                StrongholdRuntime rt = _strongholds[i];
                if (rt == null || rt.PortalPadRenderer == null)
                {
                    continue;
                }

                bool unlocked = StoryStrongholdsPlanner.CanEnterStronghold(
                    rt.Spec.Kind,
                    snap.TutorialDone,
                    snap.HasEvent(BlackHoleMainStoryArcRules.EventChairmanProbe1),
                    snap.CompletedTrialsCount,
                    snap.MigratoryReturnDone,
                    snap.NgPlusUnlocked);
                if (unlocked != rt.ShownUnlocked || rt.PortalPadRenderer.sharedMaterial == null)
                {
                    rt.ShownUnlocked = unlocked;
                    rt.PortalPadRenderer.sharedMaterial = unlocked ? _storyPortalUnlockedMat : _storyPortalLockedMat;
                }
            }

            bool astrolabeAwakened = StoryStrongholdsPlanner.IsCharterAstrolabeAwakened(
                snap.RivalQuestDone, snap.NgPlusUnlocked);
            if (_charterAstrolabeRoot != null && astrolabeAwakened != _storyAstrolabeShownAwakened)
            {
                _storyAstrolabeShownAwakened = astrolabeAwakened;
                _charterAstrolabeRoot.SetActive(astrolabeAwakened);
            }

            bool canopyActive = SilentCanopyRules.IsCanopyActive(
                _setup.IsLobbyPlanet, _setup.PlanetType?.Id, _setup.IsHomesteadPlanet, snap);
            bool enforced = StoryStrongholdsPlanner.IsBlockadeEnforced(canopyActive);
            if (enforced != _storyBlockadesShownEnforced)
            {
                _storyBlockadesShownEnforced = enforced;
                for (int i = 0; i < _blockadeActiveVisuals.Length; i++)
                {
                    if (_blockadeActiveVisuals[i] != null)
                    {
                        _blockadeActiveVisuals[i].SetActive(enforced);
                    }
                }
            }
        }

        private bool CanEnterStrongholdNow(BlackHoleStrongholdKind kind)
        {
            StoryProgressSnapshot snap = BuildStorySnapshot();
            return StoryStrongholdsPlanner.CanEnterStronghold(
                kind,
                snap.TutorialDone,
                snap.HasEvent(BlackHoleMainStoryArcRules.EventChairmanProbe1),
                snap.CompletedTrialsCount,
                snap.MigratoryReturnDone,
                snap.NgPlusUnlocked);
        }

        private bool IsStoryTransitBlockedByCombat() =>
            (_team != null && _team.InCombat) || _encounter.HasActiveTrainerBattle ||
            HasActiveBeginnerTrainerBattle || _activeEncounterTrainerId >= 0;

        private void EnterStronghold(int index)
        {
            StrongholdRuntime rt = _strongholds[index];
            if (rt == null || _rig == null || _rig.Character == null)
            {
                return;
            }

            if (rt.InteriorRoot == null)
            {
                rt.InteriorRoot = new GameObject("InteriorStronghold_" + rt.Spec.Kind);
                if (_storyTerrainMaterial != null)
                {
                    rt.InteriorTerrain = rt.InteriorRoot.AddComponent<PlanetTerrain>();
                    var flat = new PlanetHeight(_setup.Seed ^ (0x53484F30UL + (ulong)index), 0f, 1f, 1);
                    rt.InteriorTerrain.Configure(_rig.Config, flat, _rig.Character.transform, _storyTerrainMaterial,
                        default, 0f, rt.Walls.View, rt.Walls.HeightM);
                }

                BuildStrongholdInterior(rt);
            }

            SetSurfaceShownForStronghold(false);
            rt.InteriorRoot.SetActive(true);
            if (_worldObjects != null)
            {
                _worldObjects.InsideDungeon = true;
            }

            if (_objectPhysics != null)
            {
                _objectPhysics.SpawnParent = rt.InteriorRoot.transform;
            }

            _surface.Interior = rt.Walls;
            _surface.InteriorSealed = true;
            _strongholdInside = true;
            _activeStrongholdIndex = index;
            rt.Mood?.SetInside(true);
            SyncSilentCanopyState(immediate: false);

            _strongholdSuspendedWild.Clear();
            foreach (EncounterUnit u in _encounter.Units)
            {
                if (u.Side == EncounterSide.Wild && !u.IsTrainerOwned && u.Fielded)
                {
                    _encounter.Remove(u.Id);
                    _strongholdSuspendedWild.Add(u.Id);
                }
            }

            float3 arrivalDir = rt.Geometry.RoomCenter(rt.Spec.EntryRoomIndex);
            TeleportPlayerAndPartyForStronghold(arrivalDir);
            Toast($"已進入黑洞黨據點「{StrongholdDisplayName(rt.Spec.Kind)}」。");
        }

        private void BuildStrongholdInterior(StrongholdRuntime rt)
        {
            Shader shader = _storyPropsShader ?? _storyToonShader;
            bool isProps = _storyPropsShader != null;
            string terrainId = rt.Spec.TerrainId;

            DungeonCulture culture = DungeonCulture.For(
                ArchitectureMeshes.PlanetStyleFor(_setup.PlanetType.Id, _setup.Seed), terrainId, _setup.Seed);
            var pal = new DungeonDressing.Palette(
                new Color(0.18f, 0.17f, 0.22f),
                new Color(0.38f, 0.34f, 0.42f),
                new Color(0.95f, 0.42f, 0.28f),
                1.5f);

            Material[] dressingMats = null;
            if (shader != null)
            {
                dressingMats = new Material[DungeonDressing.SubCount];
                dressingMats[DungeonDressing.BodySub] = isProps
                    ? PlanetLook.SceneryMaterial(shader, pal.Body, Color.white, 0f, 0f, 0f, 0f)
                    : PlanetLook.CreatureMaterial(shader, pal.Body, 0f);
                dressingMats[DungeonDressing.TrimSub] = isProps
                    ? PlanetLook.SceneryMaterial(shader, pal.Trim, Color.white, 0f, 0f, 0f, 0f)
                    : PlanetLook.CreatureMaterial(shader, pal.Trim, 0f);
                dressingMats[DungeonDressing.GlowSub] = isProps
                    ? PlanetLook.SceneryMaterial(shader, pal.Glow, Color.white, 0f, 0f, 0f, pal.GlowStrength)
                    : PlanetLook.CreatureMaterial(shader, pal.Glow, 0f);
                _storyOwned.AddRange(dressingMats);

                float3 anchor = rt.Geometry.Anchor;
                float3 origin = _rig.Config.ToWorld(anchor, 0f);
                foreach (Mesh mesh in DungeonDressing.BuildWalls(
                             rt.Geometry, terrainId, culture, _rig.Config, _ => 0f, origin, includeWallRuns: true))
                {
                    _storyOwned.Add(mesh);
                    var go = new GameObject("StrongholdWalls");
                    go.transform.SetParent(rt.InteriorRoot.transform, false);
                    go.transform.SetPositionAndRotation((Vector3)origin, Quaternion.identity);
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    go.AddComponent<MeshRenderer>().sharedMaterials = dressingMats;
                }
            }

            if (_rig.Camera != null && _rig.Sun != null)
            {
                rt.Mood = rt.InteriorRoot.AddComponent<DungeonAtmosphere>();
                rt.Mood.Configure(_rig.Camera, _rig.Sun, _rig.Character.transform, DungeonMood.For(terrainId));
                Mesh lamp = null;
                float lightHeight = 3f;
                if (shader != null)
                {
                    lamp = DungeonDressing.BuildLamp(terrainId, out lightHeight);
                    _storyOwned.Add(lamp);
                }

                rt.Mood.BuildRoomLights(rt.Geometry, _ => 0f, _rig.Config, lamp, dressingMats, lightHeight,
                    rt.InteriorRoot.transform);
            }

            if (_storyToonShader == null)
            {
                return;
            }

            Material exitMat = PlanetLook.CreatureMaterial(_storyToonShader, new Color(0.32f, 0.86f, 0.96f), 0f);
            Material guardMat = PlanetLook.CreatureMaterial(_storyToonShader, new Color(0.45f, 0.42f, 0.50f), 0f);
            Material bossMat = PlanetLook.CreatureMaterial(_storyToonShader, new Color(0.95f, 0.30f, 0.34f), 0f);
            _storyOwned.Add(exitMat);
            _storyOwned.Add(guardMat);
            _storyOwned.Add(bossMat);

            PlaceInteriorPad(rt.InteriorRoot.transform, "ExitPad_" + rt.Spec.Kind,
                rt.Geometry.RoomCenter(rt.Spec.EntryRoomIndex), exitMat);

            // Guard chamber emblems (Room 1)
            float3 guardDir = rt.Geometry.RoomCenter(rt.Spec.GuardRoomIndex);
            float3 guardWorld = _rig.Config.ToWorld(guardDir, 0.04f);
            PlanetFrame gf = PlanetFrame.FromUp(guardDir);
            var guardRoot = new GameObject("GuardEmblems");
            guardRoot.transform.SetParent(rt.InteriorRoot.transform, false);
            guardRoot.transform.SetPositionAndRotation(
                new Vector3(guardWorld.x, guardWorld.y, guardWorld.z),
                Quaternion.LookRotation((Vector3)gf.North, (Vector3)guardDir));
            AddNoColliderPrimitive(guardRoot.transform, "LeftPillar", PrimitiveType.Cube,
                new Vector3(-3.2f, 1.5f, 0f), new Vector3(0.8f, 3.0f, 0.8f), guardMat);
            AddNoColliderPrimitive(guardRoot.transform, "RightPillar", PrimitiveType.Cube,
                new Vector3(3.2f, 1.5f, 0f), new Vector3(0.8f, 3.0f, 0.8f), guardMat);

            // Boss leader altar (Room 2)
            float3 bossDir = rt.Geometry.RoomCenter(rt.Spec.BossRoomIndex);
            float3 bossWorld = _rig.Config.ToWorld(bossDir, 0.04f);
            PlanetFrame bf = PlanetFrame.FromUp(bossDir);
            var bossRoot = new GameObject("BossAltar_" + rt.Spec.Kind);
            bossRoot.transform.SetParent(rt.InteriorRoot.transform, false);
            bossRoot.transform.SetPositionAndRotation(
                new Vector3(bossWorld.x, bossWorld.y, bossWorld.z),
                Quaternion.LookRotation((Vector3)bf.North, (Vector3)bossDir));
            AddNoColliderPrimitive(bossRoot.transform, "AltarRing", PrimitiveType.Cylinder,
                new Vector3(0f, 0.04f, 0f), new Vector3(4.2f, 0.05f, 4.2f), bossMat);
            AddNoColliderPrimitive(bossRoot.transform, "LeaderCore", PrimitiveType.Sphere,
                new Vector3(0f, 1.6f, 0f), new Vector3(0.95f, 0.95f, 0.95f), bossMat);
        }

        private void ExitStronghold()
        {
            if (!_strongholdInside || _activeStrongholdIndex < 0)
            {
                return;
            }

            StrongholdRuntime rt = _strongholds[_activeStrongholdIndex];
            for (int i = 0; i < _strongholdSuspendedWild.Count; i++)
            {
                int id = _strongholdSuspendedWild[i];
                if (_wild.TryGetValue(id, out WildInfo wi) && !wi.Gone && !_encounter.Units[id].Fielded)
                {
                    _encounter.Restore(id);
                }
            }

            _strongholdSuspendedWild.Clear();
            _surface.Interior = null;
            _surface.InteriorSealed = true;
            _strongholdInside = false;
            _activeStrongholdIndex = -1;
            _nearestStoryInteractKind = StoryInteractKind.None;
            _nearestStoryInteractIndex = -1;

            if (_worldObjects != null)
            {
                _worldObjects.InsideDungeon = false;
            }

            if (_objectPhysics != null)
            {
                _objectPhysics.SpawnParent = null;
            }

            rt?.Mood?.SetInside(false);
            if (rt?.InteriorRoot != null)
            {
                rt.InteriorRoot.SetActive(false);
            }

            SetSurfaceShownForStronghold(true);
            SyncSilentCanopyState(immediate: false);
            SyncStoryStrongholdsVisualState();

            if (rt != null)
            {
                float3 exitDir = StoryStrongholdsPlanner.ComputeSurfaceExitDirection(
                    rt.Site.PortalDirection, rt.Site.PortalFacing, _rig.Config.Radius);
                TeleportPlayerAndPartyForStronghold(exitDir);
                Toast($"已離開「{StrongholdDisplayName(rt.Spec.Kind)}」返回地表。");
            }
        }

        private void StepStoryStrongholds(float3 player)
        {
            if (_storyPlan == null || _rig == null || _rig.Character == null)
            {
                _nearestStoryInteractKind = StoryInteractKind.None;
                _nearestStoryInteractIndex = -1;
                return;
            }

            if (_strongholdTransitPending)
            {
                float3 up = _strongholdTransitDir;
                Vector3 probe = (Vector3)_rig.Config.ToWorld(up, (_surface != null ? _surface.GroundAltitude(up) : 0f) + 2f);
                if (Physics.Raycast(probe, -(Vector3)up, 8f))
                {
                    _strongholdTransitPending = false;
                    _rig.Character.GetComponent<Rigidbody>().isKinematic = false;
                    _rig.Character.enabled = true;
                }
            }

            SyncStoryStrongholdsVisualState();
            _nearestStoryInteractKind = StoryInteractKind.None;
            _nearestStoryInteractIndex = -1;

            if (IsStoryTransitBlockedByCombat())
            {
                return;
            }

            float3 playerDir = _rig.Config.ToDirection(player);
            float radius = _rig.Config.Radius;

            if (_strongholdInside && _activeStrongholdIndex >= 0)
            {
                StrongholdRuntime rt = _strongholds[_activeStrongholdIndex];
                if (rt == null)
                {
                    return;
                }

                float dExit = math.acos(math.clamp(math.dot(playerDir, rt.Geometry.RoomCenter(rt.Spec.EntryRoomIndex)), -1f, 1f)) * radius;
                if (dExit <= StrongholdInteractRadiusM)
                {
                    _nearestStoryInteractKind = StoryInteractKind.InteriorExit;
                    _nearestStoryInteractIndex = _activeStrongholdIndex;
                    return;
                }

                float dBoss = math.acos(math.clamp(math.dot(playerDir, rt.Geometry.RoomCenter(rt.Spec.BossRoomIndex)), -1f, 1f)) * radius;
                if (dBoss <= StrongholdBossRadiusM)
                {
                    _nearestStoryInteractKind = StoryInteractKind.InteriorBoss;
                    _nearestStoryInteractIndex = _activeStrongholdIndex;
                }

                return;
            }

            if (TrialInside || TunnelInside || SingularityDomeInside)
            {
                return;
            }

            float best = float.MaxValue;
            for (int i = 0; i < StrongholdCount; i++)
            {
                StrongholdRuntime rt = _strongholds[i];
                if (rt == null) continue;
                float d = math.acos(math.clamp(math.dot(playerDir, rt.Site.PortalDirection), -1f, 1f)) * radius;
                if (d <= StrongholdInteractRadiusM && d < best)
                {
                    best = d;
                    _nearestStoryInteractKind = StoryInteractKind.Portal;
                    _nearestStoryInteractIndex = i;
                }
            }

            float dPlaza = math.acos(math.clamp(math.dot(playerDir, _storyPlan.BronzeCharterPlaza.CenterDirection), -1f, 1f)) * radius;
            if (dPlaza <= CharterPlazaInteractRadiusM && dPlaza < best)
            {
                best = dPlaza;
                _nearestStoryInteractKind = StoryInteractKind.CharterPlaza;
                _nearestStoryInteractIndex = 2;
            }

            for (int i = 0; i < _storyPlan.BlockadeProps.Count; i++)
            {
                float d = math.acos(math.clamp(math.dot(playerDir, _storyPlan.BlockadeProps[i].Direction), -1f, 1f)) * radius;
                if (d <= StoryPropInteractRadiusM && d < best)
                {
                    best = d;
                    _nearestStoryInteractKind = StoryInteractKind.BlockadeProp;
                    _nearestStoryInteractIndex = i;
                }
            }

            for (int i = 0; i < _storyPlan.CivilHiddenPoints.Count; i++)
            {
                float d = math.acos(math.clamp(math.dot(playerDir, _storyPlan.CivilHiddenPoints[i].Direction), -1f, 1f)) * radius;
                if (d <= StoryPropInteractRadiusM && d < best)
                {
                    best = d;
                    _nearestStoryInteractKind = StoryInteractKind.CivilHiddenPoint;
                    _nearestStoryInteractIndex = i;
                }
            }
        }

        private string StoryStrongholdsPromptText()
        {
            if (_nearestStoryInteractKind == StoryInteractKind.None || _storyPlan == null)
            {
                return null;
            }

            switch (_nearestStoryInteractKind)
            {
                case StoryInteractKind.Portal:
                {
                    var kind = (BlackHoleStrongholdKind)_nearestStoryInteractIndex;
                    return CanEnterStrongholdNow(kind)
                        ? $"進入 {StrongholdDisplayName(kind)}"
                        : $"查看封印：{StrongholdDisplayName(kind)}";
                }
                case StoryInteractKind.InteriorExit:
                    return "返回母星地表";
                case StoryInteractKind.InteriorBoss:
                    return $"{StrongholdDisplayName((BlackHoleStrongholdKind)_nearestStoryInteractIndex)}・幹部對決";
                case StoryInteractKind.CharterPlaza:
                    return "青銅星憲廣場";
                case StoryInteractKind.BlockadeProp:
                    return "檢視黑洞黨封鎖設施";
                case StoryInteractKind.CivilHiddenPoint:
                    return "探查民間暗點";
                default:
                    return null;
            }
        }

        private bool TryStoryStrongholdsInteract()
        {
            if (_nearestStoryInteractKind == StoryInteractKind.None || _storyPlan == null)
            {
                return false;
            }

            if (IsStoryTransitBlockedByCombat())
            {
                Toast("戰鬥中無法進行此互動。");
                return true;
            }

            switch (_nearestStoryInteractKind)
            {
                case StoryInteractKind.Portal:
                {
                    var kind = (BlackHoleStrongholdKind)_nearestStoryInteractIndex;
                    if (!CanEnterStrongholdNow(kind))
                    {
                        Toast(StrongholdLockReason(kind));
                        return true;
                    }

                    EnterStronghold(_nearestStoryInteractIndex);
                    return true;
                }
                case StoryInteractKind.InteriorExit:
                    ExitStronghold();
                    return true;
                case StoryInteractKind.InteriorBoss:
                    return TriggerStrongholdBoss((BlackHoleStrongholdKind)_nearestStoryInteractIndex);
                case StoryInteractKind.CharterPlaza:
                    ExecuteCharterPlazaInteract();
                    return true;
                case StoryInteractKind.BlockadeProp:
                    ExecuteStoryPropInteract(SettlementStoryPropKind.BlockadeProp, _nearestStoryInteractIndex);
                    return true;
                case StoryInteractKind.CivilHiddenPoint:
                    ExecuteStoryPropInteract(SettlementStoryPropKind.CivilHiddenPoint, _nearestStoryInteractIndex);
                    return true;
                default:
                    return false;
            }
        }

        private bool TriggerStrongholdBoss(BlackHoleStrongholdKind kind)
        {
            StoryProgressSnapshot snap = BuildStorySnapshot();
            int settlementIdx = kind switch
            {
                BlackHoleStrongholdKind.SilentRelayCellar => 1,
                BlackHoleStrongholdKind.ThousandTonPressYard => 2,
                BlackHoleStrongholdKind.InkTideArchiveVault => 2,
                BlackHoleStrongholdKind.CrimsonHornBastion => 6,
                _ => -1,
            };

            if (settlementIdx < 0)
            {
                return false;
            }

            BlackHoleEncounterPlan plan = BlackHoleMainStoryArcRules.EvaluateCoreBattleAtSettlement(
                snap, settlementIdx, StoryFriendDisplayName(), StoryRivalDisplayName());
            bool matchesStronghold = plan != null && kind switch
            {
                BlackHoleStrongholdKind.SilentRelayCellar => plan.EventId == BlackHoleMainStoryArcRules.EventLeader1Baiye,
                BlackHoleStrongholdKind.ThousandTonPressYard => plan.EventId == BlackHoleMainStoryArcRules.EventLeader2Barba,
                BlackHoleStrongholdKind.InkTideArchiveVault => plan.EventId == BlackHoleMainStoryArcRules.EventLeader3Evelyn,
                BlackHoleStrongholdKind.CrimsonHornBastion => plan.EventId == BlackHoleMainStoryArcRules.EventLeader4Sara,
                _ => false,
            };

            if (matchesStronghold)
            {
                OpenBlackHoleEncounterOverlay(plan);
                return true;
            }

            string lore = kind switch
            {
                BlackHoleStrongholdKind.SilentRelayCellar => "靜默轉播窖已恢復寂靜，舊星圖訊號不再被攔截。",
                BlackHoleStrongholdKind.ThousandTonPressYard => "千鈞重力方印停止運作，外環廣場不再承受額外重壓。",
                BlackHoleStrongholdKind.InkTideArchiveVault => "墨潮封存庫已啟封，被刪去的遠航與星帆史料重見天日。",
                _ => "赤焰號角堡的假警報塔已停響，海港恢復自由航行。",
            };
            Toast(lore);
            return true;
        }

        private void ExecuteCharterPlazaInteract()
        {
            StoryProgressSnapshot snap = BuildStorySnapshot();
            bool awakened = StoryStrongholdsPlanner.IsCharterAstrolabeAwakened(snap.RivalQuestDone, snap.NgPlusUnlocked);
            if (awakened)
            {
                Toast("青銅星憲廣場：星帆三誓言航標與天空星盤同時共鳴，指引新的遠航。");
            }
            else
            {
                Toast("青銅星憲廣場：百年前星帆三誓言刻於青銅地台，靜默天幕散去後星盤將再度展開。");
            }
        }

        private void ExecuteStoryPropInteract(SettlementStoryPropKind kind, int settlementIndex)
        {
            StoryProgressSnapshot snap = BuildStorySnapshot();
            bool canopyActive = SilentCanopyRules.IsCanopyActive(
                _setup.IsLobbyPlanet, _setup.PlanetType?.Id, _setup.IsHomesteadPlanet, snap);
            if (kind == SettlementStoryPropKind.BlockadeProp)
            {
                bool enforced = StoryStrongholdsPlanner.IsBlockadeEnforced(canopyActive);
                string propId = _storyPlan.BlockadeProps[settlementIndex].PropId;
                Toast(enforced
                    ? $"黑洞黨封鎖設施運作中（{propId}）。"
                    : $"封鎖設施已解除停用（{propId}）。");
            }
            else
            {
                string propId = _storyPlan.CivilHiddenPoints[settlementIndex].PropId;
                Toast($"民間反抗暗點：居民仍在暗中保存舊星圖與信號（{propId}）。");
            }
        }

        private static string StrongholdDisplayName(BlackHoleStrongholdKind kind) => kind switch
        {
            BlackHoleStrongholdKind.SilentRelayCellar => "靜默轉播窖前哨分窖",
            BlackHoleStrongholdKind.ThousandTonPressYard => "千鈞壓印場",
            BlackHoleStrongholdKind.InkTideArchiveVault => "墨潮封存庫",
            BlackHoleStrongholdKind.CrimsonHornBastion => "赤焰號角堡",
            _ => kind.ToString(),
        };

        private static string StrongholdLockReason(BlackHoleStrongholdKind kind) => kind switch
        {
            BlackHoleStrongholdKind.SilentRelayCellar => "需先完成新手教學，靜默轉播窖才會開啟。",
            BlackHoleStrongholdKind.ThousandTonPressYard => "需先經歷山道觀星台的灰袍線人試探戰。",
            BlackHoleStrongholdKind.InkTideArchiveVault => $"墨潮封存庫尚未啟封：需完成 {StoryStrongholdsPlanner.InkVaultRequiredTrials} 座地形試煉。",
            BlackHoleStrongholdKind.CrimsonHornBastion => "需先完成候鳥歸途主線，赤焰號角堡才會開啟。",
            _ => "尚未滿足進入條件。",
        };

        private void TeleportPlayerAndPartyForStronghold(float3 dir)
        {
            if (_interactTarget >= 0)
            {
                CloseInteract();
            }

            _lockedTarget = -1;
            _lockedObjectId = -1;

            float groundAlt = _surface != null ? _surface.GroundAltitude(dir) : 0f;
            Vector3 at = _rig.Config.ToWorld(dir, groundAlt + 0.3f);
            _rig.Character.Teleport(at);
            _rig.Character.enabled = false;
            _rig.Character.GetComponent<Rigidbody>().isKinematic = true;
            _strongholdTransitDir = dir;
            _strongholdTransitPending = true;

            float3 player = new float3(at.x, at.y, at.z);
            int slot = 0;
            foreach (int id in _partyUnits)
            {
                if (_encounter.Units[id].Fielded)
                {
                    _encounter.Unfield(id);
                    _encounter.Field(id, BesidePlayer(player, slot++), false, _nowMs);
                }
            }
        }

        private void SetSurfaceShownForStronghold(bool shown)
        {
            if (!shown)
            {
                _strongholdHiddenRoots.Clear();
                _strongholdDisabledBehaviours.Clear();
                HideForStronghold(_rig.Terrain != null ? _rig.Terrain.gameObject : null);
                foreach (Transform child in transform)
                {
                    HideForStronghold(child.gameObject);
                }

                WaterSurface water = GetComponent<WaterSurface>();
                if (water != null)
                {
                    HideForStronghold(water.Root);
                }

                DisableForStronghold(GetComponent<GrassField>());
                DisableForStronghold(GetComponent<ScatterField>());
                DisableForStronghold(GetComponent<FarScenery>());
                return;
            }

            for (int i = 0; i < _strongholdHiddenRoots.Count; i++)
            {
                if (_strongholdHiddenRoots[i] != null) _strongholdHiddenRoots[i].SetActive(true);
            }

            for (int i = 0; i < _strongholdDisabledBehaviours.Count; i++)
            {
                if (_strongholdDisabledBehaviours[i] != null) _strongholdDisabledBehaviours[i].enabled = true;
            }

            _strongholdHiddenRoots.Clear();
            _strongholdDisabledBehaviours.Clear();
        }

        private void HideForStronghold(GameObject go)
        {
            if (go != null && go.activeSelf)
            {
                go.SetActive(false);
                _strongholdHiddenRoots.Add(go);
            }
        }

        private void DisableForStronghold(Behaviour b)
        {
            if (b != null && b.enabled)
            {
                b.enabled = false;
                _strongholdDisabledBehaviours.Add(b);
            }
        }

        private void DisposeStoryStrongholds()
        {
            for (int i = 0; i < _strongholds.Length; i++)
            {
                StrongholdRuntime rt = _strongholds[i];
                if (rt != null)
                {
                    if (rt.PortalRoot != null) Destroy(rt.PortalRoot);
                    if (rt.InteriorRoot != null)
                    {
                        // Immediate so its OnDestroy completes any mesh jobs reading rt.Walls before freeing buffers.
                        DestroyImmediate(rt.InteriorRoot);
                    }
                    rt.Walls?.Dispose();
                    rt.Walls = null;
                    _strongholds[i] = null;
                }
            }

            for (int i = 0; i < _blockadeRoots.Length; i++)
            {
                if (_blockadeRoots[i] != null) Destroy(_blockadeRoots[i]);
                _blockadeRoots[i] = null;
                _blockadeActiveVisuals[i] = null;
            }

            for (int i = 0; i < _hiddenPointRoots.Length; i++)
            {
                if (_hiddenPointRoots[i] != null) Destroy(_hiddenPointRoots[i]);
                _hiddenPointRoots[i] = null;
            }

            if (_charterPlazaRoot != null) Destroy(_charterPlazaRoot);
            _charterPlazaRoot = null;
            _charterAstrolabeRoot = null;

            for (int i = 0; i < _storyOwned.Count; i++)
            {
                if (_storyOwned[i] != null) Destroy(_storyOwned[i]);
            }

            _storyOwned.Clear();
            _storyPortalLockedMat = null;
            _storyPortalUnlockedMat = null;
            _storyPlan = null;
            _strongholdInside = false;
            _activeStrongholdIndex = -1;
            _strongholdTransitPending = false;
            _nearestStoryInteractKind = StoryInteractKind.None;
            _nearestStoryInteractIndex = -1;
            _strongholdHiddenRoots.Clear();
            _strongholdDisabledBehaviours.Clear();
            _strongholdSuspendedWild.Clear();
        }
    }
}
