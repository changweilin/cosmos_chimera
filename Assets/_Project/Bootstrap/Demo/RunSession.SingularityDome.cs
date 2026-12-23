using System;
using System.Collections.Generic;
using Cosmimera.Combat;
using Cosmimera.Lobby;
using Cosmimera.Planet;
using Cosmimera.Save;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// Presentation and ADR-0011 independent 3-stage interior scene switching for the South Pole #9
    /// Singularity Dome (奇點穹宮): ~1.25 R suspended silhouette, shadow-passage portal, barriers, and chessboard finale (P3-41).
    /// REQ: docs/story/world_maps/regions/region_04_south_polar_and_dome.md, docs/decisions/ADR-0011-interior-dungeon-sphere.md.
    /// </summary>
    public sealed partial class RunSession
    {
        private const float DomeInteractRadiusM = 5.0f;
        private const float DomeStageTriggerRadiusM = 5.5f;

        private SingularityDomeSpec _domeSpec;
        private RoomDungeonGeometry _domeGeometry;
        private PlanetWalls _domeWalls;
        private float3 _domePortalDir;
        private float3 _domePortalFacing;
        private float3 _domeSilhouetteDir;

        private GameObject _domeSilhouetteRoot;
        private GameObject _domePortalRoot;
        private Renderer _domePortalPadRenderer;
        private Material _domePortalLockedMat;
        private Material _domePortalUnlockedMat;
        private bool _domePortalShownUnlocked;

        private GameObject _domeInteriorRoot;
        private PlanetTerrain _domeInteriorTerrain;
        private DungeonAtmosphere _domeMood;
        private GameObject _domeStage1Barrier;
        private GameObject _domeStage2Barrier;

        private bool _domeInside;
        private bool _domeTransitPending;
        private float3 _domeTransitDir;
        private int _nearestDomeInteract = -1; // -1 none, 0 surface portal, 1 exit pad, 2 phase 1, 3 phase 2, 4 phase 3

        private readonly List<GameObject> _domeHiddenRoots = new List<GameObject>();
        private readonly List<Behaviour> _domeDisabledBehaviours = new List<Behaviour>();
        private readonly List<int> _domeSuspendedWild = new List<int>();
        private readonly List<UnityEngine.Object> _domeOwned = new List<UnityEngine.Object>();

        private Material _domeTerrainMaterial;
        private Shader _domeToonShader;
        private Shader _domePropsShader;

        private bool SingularityDomeInside => _domeInside;

        internal bool SingularityDomeConfiguredForTests => _domeSpec != null && _domeGeometry != null;
        internal bool SingularityDomeInsideForTests => _domeInside;
        internal GameObject SingularityDomeSilhouetteRootForTests => _domeSilhouetteRoot;
        internal GameObject SingularityDomePortalRootForTests => _domePortalRoot;
        internal GameObject SingularityDomeInteriorRootForTests => _domeInteriorRoot;
        internal float3 SingularityDomePortalDirForTests => _domePortalDir;
        internal RoomDungeonGeometry SingularityDomeGeometryForTests => _domeGeometry;

        internal bool EnterSingularityDomeForTests()
        {
            if (_domeSpec == null || TrialInside || TunnelInside || StrongholdInside || _domeInside)
            {
                return false;
            }

            if ((_team != null && _team.InCombat) || _encounter.HasActiveTrainerBattle ||
                HasActiveBeginnerTrainerBattle || _activeEncounterTrainerId >= 0)
            {
                return false;
            }

            StoryProgressSnapshot snap = BuildStorySnapshot();
            if (!SingularityDomePlanner.CanEnterSingularityDome(
                    snap.CompletedTrialsCount, snap.RivalQuestDone, snap.NgPlusUnlocked))
            {
                return false;
            }

            EnterSingularityDome();
            return true;
        }

        internal bool ExitSingularityDomeForTests()
        {
            if (!_domeInside)
            {
                return false;
            }

            ExitSingularityDome();
            return true;
        }

        internal bool TriggerSingularityDomeStageForTests(SingularityDomeStage stage)
        {
            if (!_domeInside || _domeSpec == null)
            {
                return false;
            }

            return TryTriggerSingularityDomeStage(stage);
        }

        private void ConfigureSingularityDome(
            in PlanetConfig config,
            Func<float3, bool> isLand,
            Material terrainMaterial,
            Shader toonShader,
            Shader propsShader)
        {
            DisposeSingularityDome();
            if (!_setup.IsLobbyPlanet || _layout == null || _layout.Settlements.Count < 9)
            {
                return;
            }

            _domeTerrainMaterial = terrainMaterial;
            _domeToonShader = toonShader;
            _domePropsShader = propsShader;

            float3 southCenter = _layout.Settlements[8].Center;
            _domeSpec = SingularityDomePlanner.BuildLayout();
            _domeSilhouetteDir = SingularityDomePlanner.ComputeSilhouetteDirection(southCenter);
            _domePortalDir = SingularityDomePlanner.ComputeShadowPassagePortalDirection(
                southCenter,
                config.Radius,
                d =>
                    (isLand == null || isLand(d)) &&
                    (_surface == null || _surface.IsOffWalls(d)) &&
                    (_clearance == null || !_clearance.IsInsideBuilding(d, 4f)));
            _domePortalFacing = SphericalTangent(
                _domePortalDir,
                southCenter - _domePortalDir * math.dot(southCenter, _domePortalDir),
                PlanetFrame.FromUp(_domePortalDir).North);

            _domeGeometry = RoomDungeonGeometry.Build(_domeSpec.Layout, config.Radius, _domePortalDir);
            _domeWalls = _domeGeometry.BuildWalls(config);

            if (toonShader != null)
            {
                BuildSingularityDomeSilhouette(config, toonShader);
                BuildSingularityDomePortal(config, toonShader);
                SyncSingularityDomePortalLook();
            }
        }

        private void BuildSingularityDomeSilhouette(in PlanetConfig config, Shader toonShader)
        {
            float altitudeM = SingularityDomePlanner.ComputeSilhouetteAltitudeM(config.Radius);
            float3 world = config.ToWorld(_domeSilhouetteDir, altitudeM);
            PlanetFrame frame = PlanetFrame.FromUp(_domeSilhouetteDir);

            var root = new GameObject("SingularityDome_Silhouette");
            root.transform.SetParent(transform, false);
            root.transform.SetPositionAndRotation(
                new Vector3(world.x, world.y, world.z),
                Quaternion.LookRotation((Vector3)frame.North, (Vector3)_domeSilhouetteDir));

            float scale = math.max(1f, config.Radius / 640f);
            Material obsidianMat = PlanetLook.CreatureMaterial(toonShader, new Color(0.08f, 0.06f, 0.14f), 0f);
            Material trimMat = PlanetLook.CreatureMaterial(toonShader, new Color(0.24f, 0.20f, 0.38f), 0f);
            Material coreMat = PlanetLook.CreatureMaterial(toonShader, new Color(0.72f, 0.42f, 1.00f), 0f);
            _domeOwned.Add(obsidianMat);
            _domeOwned.Add(trimMat);
            _domeOwned.Add(coreMat);

            // Inverted stepped citadel tiers floating high over #9 so the silhouette reads cleanly from the South Pole.
            AddNoColliderPrimitive(root.transform, "CitadelBase", PrimitiveType.Cylinder,
                new Vector3(0f, 10f * scale, 0f), new Vector3(34f * scale, 5f * scale, 34f * scale), obsidianMat);
            AddNoColliderPrimitive(root.transform, "CitadelMid", PrimitiveType.Cylinder,
                new Vector3(0f, 2f * scale, 0f), new Vector3(24f * scale, 6f * scale, 24f * scale), obsidianMat);
            AddNoColliderPrimitive(root.transform, "CitadelLower", PrimitiveType.Cylinder,
                new Vector3(0f, -6f * scale, 0f), new Vector3(14f * scale, 5f * scale, 14f * scale), trimMat);
            AddNoColliderPrimitive(root.transform, "CitadelApex", PrimitiveType.Cylinder,
                new Vector3(0f, -15f * scale, 0f), new Vector3(6f * scale, 6f * scale, 6f * scale), obsidianMat);

            // Equatorial floating gravity ring built from oriented segments.
            const int ringSegments = 16;
            float ringRadius = 28f * scale;
            for (int i = 0; i < ringSegments; i++)
            {
                float a = i * (2f * math.PI / ringSegments);
                Vector3 pos = new Vector3(math.cos(a) * ringRadius, 0f, math.sin(a) * ringRadius);
                GameObject seg = AddNoColliderPrimitive(root.transform, $"GravityRing_{i}", PrimitiveType.Cube,
                    pos, new Vector3(2.2f * scale, 1.4f * scale, 11.8f * scale), trimMat);
                seg.transform.localRotation = Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f);
            }

            AddNoColliderPrimitive(root.transform, "SingularityCore", PrimitiveType.Sphere,
                new Vector3(0f, -8f * scale, 0f), Vector3.one * (9f * scale), coreMat);

            _domeSilhouetteRoot = root;
        }

        private void BuildSingularityDomePortal(in PlanetConfig config, Shader toonShader)
        {
            float alt = _surface != null ? _surface.GroundAltitude(_domePortalDir) : 0f;
            float3 world = config.ToWorld(_domePortalDir, alt);

            var root = new GameObject("SingularityDome_ShadowPassagePortal");
            root.transform.SetParent(transform, false);
            root.transform.SetPositionAndRotation(
                new Vector3(world.x, world.y, world.z),
                Quaternion.LookRotation((Vector3)_domePortalFacing, (Vector3)_domePortalDir));

            Material obsidianMat = PlanetLook.CreatureMaterial(toonShader, new Color(0.11f, 0.09f, 0.18f), 0f);
            Material darkWellMat = PlanetLook.CreatureMaterial(toonShader, new Color(0.03f, 0.02f, 0.06f), 0f);
            _domePortalLockedMat = PlanetLook.CreatureMaterial(toonShader, new Color(0.32f, 0.30f, 0.40f), 0f);
            _domePortalUnlockedMat = PlanetLook.CreatureMaterial(toonShader, new Color(0.62f, 0.42f, 1.00f), 0f);
            _domeOwned.Add(obsidianMat);
            _domeOwned.Add(darkWellMat);
            _domeOwned.Add(_domePortalLockedMat);
            _domeOwned.Add(_domePortalUnlockedMat);

            GameObject left = GameObject.CreatePrimitive(PrimitiveType.Cube);
            left.name = "LeftMonolith";
            left.transform.SetParent(root.transform, false);
            left.transform.localPosition = new Vector3(-2.3f, 2.5f, 0f);
            left.transform.localScale = new Vector3(1.1f, 5.0f, 1.5f);
            left.GetComponent<Renderer>().sharedMaterial = obsidianMat;

            GameObject right = GameObject.CreatePrimitive(PrimitiveType.Cube);
            right.name = "RightMonolith";
            right.transform.SetParent(root.transform, false);
            right.transform.localPosition = new Vector3(2.3f, 2.5f, 0f);
            right.transform.localScale = new Vector3(1.1f, 5.0f, 1.5f);
            right.GetComponent<Renderer>().sharedMaterial = obsidianMat;

            GameObject lintel = GameObject.CreatePrimitive(PrimitiveType.Cube);
            lintel.name = "Lintel";
            lintel.transform.SetParent(root.transform, false);
            lintel.transform.localPosition = new Vector3(0f, 5.1f, 0f);
            lintel.transform.localScale = new Vector3(6.0f, 1.0f, 1.8f);
            lintel.GetComponent<Renderer>().sharedMaterial = obsidianMat;

            AddNoColliderPrimitive(root.transform, "ShadowWell", PrimitiveType.Cube,
                new Vector3(0f, 2.3f, 0.35f), new Vector3(3.4f, 4.4f, 0.35f), darkWellMat);

            GameObject pad = AddNoColliderPrimitive(root.transform, "GravityPad", PrimitiveType.Cylinder,
                new Vector3(0f, 0.06f, -1.2f), new Vector3(2.8f, 0.05f, 2.8f), _domePortalLockedMat);
            _domePortalPadRenderer = pad.GetComponent<Renderer>();

            _domePortalRoot = root;
            _domePortalShownUnlocked = false;
        }

        private static GameObject AddNoColliderPrimitive(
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
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
            }

            return go;
        }

        private void SyncSingularityDomePortalLook()
        {
            if (_domePortalPadRenderer == null)
            {
                return;
            }

            StoryProgressSnapshot snap = BuildStorySnapshot();
            bool unlocked = SingularityDomePlanner.CanEnterSingularityDome(
                snap.CompletedTrialsCount, snap.RivalQuestDone, snap.NgPlusUnlocked);
            if (unlocked != _domePortalShownUnlocked || _domePortalPadRenderer.sharedMaterial == null)
            {
                _domePortalShownUnlocked = unlocked;
                _domePortalPadRenderer.sharedMaterial = unlocked ? _domePortalUnlockedMat : _domePortalLockedMat;
            }
        }

        private void EnterSingularityDome()
        {
            if (_domeSpec == null || _domeGeometry == null || _domeWalls == null || _rig == null || _rig.Character == null)
            {
                return;
            }

            if (_domeInteriorRoot == null)
            {
                // Not parented under this transform: ScatterField treats every child of the run object as one of its roots.
                _domeInteriorRoot = new GameObject("InteriorSingularityDome");
                if (_domeTerrainMaterial != null)
                {
                    _domeInteriorTerrain = _domeInteriorRoot.AddComponent<PlanetTerrain>();
                    var flat = new PlanetHeight(_setup.Seed ^ 0x444F4D45UL, 0f, 1f, 1);
                    _domeInteriorTerrain.Configure(_rig.Config, flat, _rig.Character.transform, _domeTerrainMaterial,
                        default, 0f, _domeWalls.View, _domeWalls.HeightM);
                }

                BuildSingularityDomeInterior();
            }

            SetSurfaceShownForDome(false);
            _domeInteriorRoot.SetActive(true);
            if (_worldObjects != null)
            {
                _worldObjects.InsideDungeon = true;
            }

            if (_objectPhysics != null)
            {
                _objectPhysics.SpawnParent = _domeInteriorRoot.transform;
            }

            _surface.Interior = _domeWalls;
            _domeInside = true;
            SyncSingularityDomeBarriers();
            _domeMood?.SetInside(true);
            SyncSilentCanopyState(immediate: false);

            // Suspend surface wild creatures while inside the dome interior.
            _domeSuspendedWild.Clear();
            foreach (EncounterUnit u in _encounter.Units)
            {
                if (u.Side == EncounterSide.Wild && !u.IsTrainerOwned && u.Fielded)
                {
                    _encounter.Remove(u.Id);
                    _domeSuspendedWild.Add(u.Id);
                }
            }

            RecordDomeInfiltratedFlag();

            float3 arrivalDir = _domeGeometry.RoomCenter(_domeSpec.EntryRoomIndex);
            TeleportPlayerAndPartyForDome(arrivalDir);
            Toast("已進入獨立場景「奇點穹宮」（自下而上：外環 → 內環 → 奇點棋座）。");
        }

        private void BuildSingularityDomeInterior()
        {
            Shader shader = _domePropsShader ?? _domeToonShader;
            bool isProps = _domePropsShader != null;

            DungeonCulture culture = DungeonCulture.For(
                ArchitectureMeshes.PlanetStyleFor(_setup.PlanetType.Id, _setup.Seed), "space", _setup.Seed);
            var domePal = new DungeonDressing.Palette(
                new Color(0.14f, 0.13f, 0.22f),
                new Color(0.36f, 0.34f, 0.48f),
                new Color(0.72f, 0.56f, 1.00f),
                1.7f);

            Material[] dressingMats = null;
            if (shader != null)
            {
                dressingMats = new Material[DungeonDressing.SubCount];
                dressingMats[DungeonDressing.BodySub] = isProps
                    ? PlanetLook.SceneryMaterial(shader, domePal.Body, Color.white, 0f, 0f, 0f, 0f)
                    : PlanetLook.CreatureMaterial(shader, domePal.Body, 0f);
                dressingMats[DungeonDressing.TrimSub] = isProps
                    ? PlanetLook.SceneryMaterial(shader, domePal.Trim, Color.white, 0f, 0f, 0f, 0f)
                    : PlanetLook.CreatureMaterial(shader, domePal.Trim, 0f);
                dressingMats[DungeonDressing.GlowSub] = isProps
                    ? PlanetLook.SceneryMaterial(shader, domePal.Glow, Color.white, 0f, 0f, 0f, domePal.GlowStrength)
                    : PlanetLook.CreatureMaterial(shader, domePal.Glow, 0f);
                _domeOwned.AddRange(dressingMats);

                float3 anchor = _domeGeometry.Anchor;
                float3 origin = _rig.Config.ToWorld(anchor, 0f);
                foreach (Mesh mesh in DungeonDressing.BuildWalls(
                             _domeGeometry, "space", culture, _rig.Config, _ => 0f, origin, includeWallRuns: true))
                {
                    _domeOwned.Add(mesh);
                    var go = new GameObject("DomeWalls");
                    go.transform.SetParent(_domeInteriorRoot.transform, false);
                    go.transform.SetPositionAndRotation((Vector3)origin, Quaternion.identity);
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    go.AddComponent<MeshRenderer>().sharedMaterials = dressingMats;
                }
            }

            if (_rig.Camera != null && _rig.Sun != null)
            {
                _domeMood = _domeInteriorRoot.AddComponent<DungeonAtmosphere>();
                _domeMood.Configure(_rig.Camera, _rig.Sun, _rig.Character.transform, DungeonMood.For("space"));
                Mesh lamp = null;
                float lightHeight = 3f;
                if (shader != null)
                {
                    lamp = DungeonDressing.BuildLamp("space", out lightHeight);
                    _domeOwned.Add(lamp);
                }

                _domeMood.BuildRoomLights(_domeGeometry, _ => 0f, _rig.Config, lamp, dressingMats, lightHeight,
                    _domeInteriorRoot.transform);
            }

            if (_domeToonShader == null)
            {
                return;
            }

            Material exitMat = PlanetLook.CreatureMaterial(_domeToonShader, new Color(0.32f, 0.86f, 0.96f), 0f);
            Material phase1Mat = PlanetLook.CreatureMaterial(_domeToonShader, new Color(0.92f, 0.30f, 0.56f), 0f);
            Material phase2Mat = PlanetLook.CreatureMaterial(_domeToonShader, new Color(0.42f, 0.72f, 1.00f), 0f);
            Material darkTileMat = PlanetLook.CreatureMaterial(_domeToonShader, new Color(0.08f, 0.08f, 0.12f), 0f);
            Material lightTileMat = PlanetLook.CreatureMaterial(_domeToonShader, new Color(0.86f, 0.84f, 0.78f), 0f);
            Material barrierMat = PlanetLook.CreatureMaterial(_domeToonShader, new Color(0.68f, 0.32f, 0.96f), 0f);
            Material pillarMat = PlanetLook.CreatureMaterial(_domeToonShader, new Color(0.24f, 0.24f, 0.34f), 0f);
            _domeOwned.Add(exitMat);
            _domeOwned.Add(phase1Mat);
            _domeOwned.Add(phase2Mat);
            _domeOwned.Add(darkTileMat);
            _domeOwned.Add(lightTileMat);
            _domeOwned.Add(barrierMat);
            _domeOwned.Add(pillarMat);

            // Room 0: Exit Pad back to #9 surface
            PlaceInteriorPad(_domeInteriorRoot.transform, "ExitPad_Dome",
                _domeGeometry.RoomCenter(_domeSpec.EntryRoomIndex), exitMat);

            // Room 1: [X-1] 外環：暗幕防線 dais & glowing marker
            BuildDomeStageDais("DomeStage1_OuterCurtain", _domeGeometry.RoomCenter(_domeSpec.Phase1RoomIndex), phase1Mat);

            // Barrier between Room 1 and Room 2 (lifts once Phase 1 cleared)
            _domeStage1Barrier = BuildDomeDoorBarrier("DomeBarrier_Stage1",
                _domeGeometry.RoomCenter(_domeSpec.Phase1RoomIndex),
                _domeGeometry.RoomCenter(_domeSpec.Phase2RoomIndex),
                barrierMat);

            // Room 2: [X-2] 內環：重衡星庫 dais & archive monolith pillars
            float3 room2Center = _domeGeometry.RoomCenter(_domeSpec.Phase2RoomIndex);
            BuildDomeStageDais("DomeStage2_InnerVault", room2Center, phase2Mat);
            BuildDomeArchivePillars(room2Center, pillarMat);

            // Barrier between Room 2 and Room 3 (lifts once Phase 2 cleared)
            _domeStage2Barrier = BuildDomeDoorBarrier("DomeBarrier_Stage2",
                _domeGeometry.RoomCenter(_domeSpec.Phase2RoomIndex),
                _domeGeometry.RoomCenter(_domeSpec.Phase3RoomIndex),
                barrierMat);

            // Room 3: [X-3] 頂層：奇點棋座 chessboard tiles & King spire centerpiece
            BuildDomeChessboardArena(_domeGeometry.RoomCenter(_domeSpec.Phase3RoomIndex), darkTileMat, lightTileMat, barrierMat);
        }

        private void BuildDomeStageDais(string name, float3 dir, Material glowMat)
        {
            float3 world = _rig.Config.ToWorld(dir, 0.04f);
            PlanetFrame frame = PlanetFrame.FromUp(dir);
            var root = new GameObject(name);
            root.transform.SetParent(_domeInteriorRoot.transform, false);
            root.transform.SetPositionAndRotation(
                new Vector3(world.x, world.y, world.z),
                Quaternion.LookRotation((Vector3)frame.North, (Vector3)dir));

            AddNoColliderPrimitive(root.transform, "DaisRing", PrimitiveType.Cylinder,
                new Vector3(0f, 0.03f, 0f), new Vector3(4.6f, 0.04f, 4.6f), glowMat);
        }

        private void BuildDomeArchivePillars(float3 roomDir, Material pillarMat)
        {
            float3 world = _rig.Config.ToWorld(roomDir, 0f);
            PlanetFrame frame = PlanetFrame.FromUp(roomDir);
            var root = new GameObject("DomeArchivePillars");
            root.transform.SetParent(_domeInteriorRoot.transform, false);
            root.transform.SetPositionAndRotation(
                new Vector3(world.x, world.y, world.z),
                Quaternion.LookRotation((Vector3)frame.North, (Vector3)roomDir));

            float[] sides = { -4.2f, 4.2f };
            float[] depth = { -3.6f, 3.6f };
            for (int sx = 0; sx < sides.Length; sx++)
            {
                for (int dz = 0; dz < depth.Length; dz++)
                {
                    GameObject pillar = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    pillar.name = $"ArchiveMonolith_{sx}_{dz}";
                    pillar.transform.SetParent(root.transform, false);
                    pillar.transform.localPosition = new Vector3(sides[sx], 2.2f, depth[dz]);
                    pillar.transform.localScale = new Vector3(1.1f, 4.4f, 1.1f);
                    pillar.GetComponent<Renderer>().sharedMaterial = pillarMat;
                }
            }
        }

        private GameObject BuildDomeDoorBarrier(string name, float3 fromRoomDir, float3 toRoomDir, Material mat)
        {
            float3 midDir = math.normalize(fromRoomDir + toRoomDir);
            float3 forward = SphericalTangent(midDir, toRoomDir - fromRoomDir, PlanetFrame.FromUp(midDir).North);
            float3 world = _rig.Config.ToWorld(midDir, 0f);

            GameObject barrier = GameObject.CreatePrimitive(PrimitiveType.Cube);
            barrier.name = name;
            barrier.transform.SetParent(_domeInteriorRoot.transform, false);
            barrier.transform.SetPositionAndRotation(
                new Vector3(world.x, world.y, world.z) + (Vector3)midDir * 2.4f,
                Quaternion.LookRotation((Vector3)forward, (Vector3)midDir));
            barrier.transform.localScale = new Vector3(6.8f, 4.8f, 0.45f);
            barrier.GetComponent<Renderer>().sharedMaterial = mat;
            return barrier;
        }

        private void BuildDomeChessboardArena(float3 centerDir, Material darkMat, Material lightMat, Material spireMat)
        {
            float3 world = _rig.Config.ToWorld(centerDir, 0.03f);
            PlanetFrame frame = PlanetFrame.FromUp(centerDir);
            var root = new GameObject("DomeStage3_ChessboardArena");
            root.transform.SetParent(_domeInteriorRoot.transform, false);
            root.transform.SetPositionAndRotation(
                new Vector3(world.x, world.y, world.z),
                Quaternion.LookRotation((Vector3)frame.North, (Vector3)centerDir));

            const int grid = 6;
            const float tileSize = 1.45f;
            float offset = (grid - 1) * 0.5f * tileSize;
            for (int gx = 0; gx < grid; gx++)
            {
                for (int gz = 0; gz < grid; gz++)
                {
                    bool light = ((gx + gz) & 1) == 0;
                    AddNoColliderPrimitive(
                        root.transform,
                        $"Tile_{gx}_{gz}",
                        PrimitiveType.Cube,
                        new Vector3(gx * tileSize - offset, 0.02f, gz * tileSize - offset),
                        new Vector3(tileSize * 0.96f, 0.04f, tileSize * 0.96f),
                        light ? lightMat : darkMat);
                }
            }

            // Obsidian King spire centerpiece on the far northern edge of the chessboard.
            AddNoColliderPrimitive(root.transform, "KingSpireBase", PrimitiveType.Cylinder,
                new Vector3(0f, 0.7f, offset + 0.8f), new Vector3(1.1f, 0.7f, 1.1f), darkMat);
            AddNoColliderPrimitive(root.transform, "KingSpireShaft", PrimitiveType.Cylinder,
                new Vector3(0f, 2.0f, offset + 0.8f), new Vector3(0.55f, 1.2f, 0.55f), darkMat);
            AddNoColliderPrimitive(root.transform, "KingSpireCrown", PrimitiveType.Sphere,
                new Vector3(0f, 3.4f, offset + 0.8f), new Vector3(0.7f, 0.7f, 0.7f), spireMat);
        }

        private void ExitSingularityDome()
        {
            if (!_domeInside)
            {
                return;
            }

            for (int i = 0; i < _domeSuspendedWild.Count; i++)
            {
                int id = _domeSuspendedWild[i];
                if (_wild.TryGetValue(id, out WildInfo wi) && !wi.Gone && !_encounter.Units[id].Fielded)
                {
                    _encounter.Restore(id);
                }
            }

            _domeSuspendedWild.Clear();
            _surface.Interior = null;
            _surface.InteriorSealed = true;
            _domeInside = false;
            _nearestDomeInteract = -1;
            if (_worldObjects != null)
            {
                _worldObjects.InsideDungeon = false;
            }

            if (_objectPhysics != null)
            {
                _objectPhysics.SpawnParent = null;
            }

            _domeMood?.SetInside(false);
            if (_domeInteriorRoot != null)
            {
                _domeInteriorRoot.SetActive(false);
            }

            SetSurfaceShownForDome(true);
            SyncSilentCanopyState(immediate: false);

            float3 exitDir = SingularityDomePlanner.ComputeSurfaceExitDirection(
                _domePortalDir, _domePortalFacing, _rig.Config.Radius);
            TeleportPlayerAndPartyForDome(exitDir);
            Toast("已經由暗影秘道返回 #9 永夜巨石地表。");
        }

        private void SyncSingularityDomeBarriers()
        {
            if (_domeSpec == null)
            {
                return;
            }

            StoryProgressSnapshot snap = BuildStorySnapshot();
            bool phase1Cleared = snap.HasEvent(BlackHoleMainStoryArcRules.EventPalacePhase1)
                || snap.RivalQuestDone || snap.NgPlusUnlocked;
            bool phase2Cleared = snap.HasEvent(BlackHoleMainStoryArcRules.EventPalacePhase2)
                || snap.RivalQuestDone || snap.NgPlusUnlocked;

            if (_domeStage1Barrier != null)
            {
                _domeStage1Barrier.SetActive(!phase1Cleared);
            }

            if (_domeStage2Barrier != null)
            {
                _domeStage2Barrier.SetActive(!phase2Cleared);
            }

            if (_domeInside && _surface != null)
            {
                _surface.InteriorSealed = !phase2Cleared;
            }
        }

        private void StepSingularityDome(float3 player)
        {
            if (_domeSpec == null || _rig == null || _rig.Character == null)
            {
                _nearestDomeInteract = -1;
                return;
            }

            if (_domeTransitPending)
            {
                float3 up = _domeTransitDir;
                Vector3 probe = (Vector3)_rig.Config.ToWorld(up, (_surface != null ? _surface.GroundAltitude(up) : 0f) + 2f);
                if (Physics.Raycast(probe, -(Vector3)up, 8f))
                {
                    _domeTransitPending = false;
                    _rig.Character.GetComponent<Rigidbody>().isKinematic = false;
                    _rig.Character.enabled = true;
                }
            }

            SyncSingularityDomePortalLook();
            _nearestDomeInteract = -1;

            if ((_team != null && _team.InCombat) || _encounter.HasActiveTrainerBattle ||
                HasActiveBeginnerTrainerBattle || _activeEncounterTrainerId >= 0)
            {
                return;
            }

            float3 playerDir = _rig.Config.ToDirection(player);
            float radius = _rig.Config.Radius;

            if (!_domeInside)
            {
                if (TrialInside || TunnelInside || StrongholdInside)
                {
                    return;
                }

                float distPortal = math.acos(math.clamp(math.dot(playerDir, _domePortalDir), -1f, 1f)) * radius;
                if (distPortal <= DomeInteractRadiusM)
                {
                    _nearestDomeInteract = 0;
                }

                return;
            }

            float distExit = math.acos(math.clamp(math.dot(playerDir, _domeGeometry.RoomCenter(_domeSpec.EntryRoomIndex)), -1f, 1f)) * radius;
            if (distExit <= DomeInteractRadiusM)
            {
                _nearestDomeInteract = 1;
                return;
            }

            for (int s = 0; s < 3; s++)
            {
                float3 stageDir = _domeGeometry.RoomCenter(_domeSpec.RoomIndexForStage((SingularityDomeStage)s));
                float distStage = math.acos(math.clamp(math.dot(playerDir, stageDir), -1f, 1f)) * radius;
                if (distStage <= DomeStageTriggerRadiusM)
                {
                    _nearestDomeInteract = 2 + s;
                    return;
                }
            }
        }

        private string SingularityDomePromptText()
        {
            if (_nearestDomeInteract < 0 || _domeSpec == null)
            {
                return null;
            }

            StoryProgressSnapshot snap = BuildStorySnapshot();
            switch (_nearestDomeInteract)
            {
                case 0:
                {
                    bool unlocked = SingularityDomePlanner.CanEnterSingularityDome(
                        snap.CompletedTrialsCount, snap.RivalQuestDone, snap.NgPlusUnlocked);
                    return unlocked
                        ? "進入暗影秘道（奇點穹宮）"
                        : "查看暗影秘道封印（需完成 10 座試煉）";
                }
                case 1:
                    return "返回 #9 永夜巨石地表";
                case 2:
                    return "奇點穹宮・外環暗幕防線（2 vs 2）";
                case 3:
                    return "奇點穹宮・內環重衡星庫（2 vs 2）";
                case 4:
                    return "奇點穹宮・奇點棋座終局（2 vs 2）";
                default:
                    return null;
            }
        }

        private bool TrySingularityDomeInteract()
        {
            if (_nearestDomeInteract < 0 || _domeSpec == null)
            {
                return false;
            }

            if ((_team != null && _team.InCombat) || _encounter.HasActiveTrainerBattle ||
                HasActiveBeginnerTrainerBattle || _activeEncounterTrainerId >= 0)
            {
                Toast("戰鬥中無法使用暗影秘道傳送門。");
                return true;
            }

            if (_nearestDomeInteract == 0)
            {
                StoryProgressSnapshot snap = BuildStorySnapshot();
                if (!SingularityDomePlanner.CanEnterSingularityDome(
                        snap.CompletedTrialsCount, snap.RivalQuestDone, snap.NgPlusUnlocked))
                {
                    Toast($"暗影秘道尚未開啟：需完成 {SingularityDomePlanner.RequiredTrialsToUnlock} 座地形試煉（目前 {snap.CompletedTrialsCount}/{SingularityDomePlanner.RequiredTrialsToUnlock}）。");
                    return true;
                }

                EnterSingularityDome();
                return true;
            }

            if (_nearestDomeInteract == 1)
            {
                ExitSingularityDome();
                return true;
            }

            var stage = (SingularityDomeStage)(_nearestDomeInteract - 2);
            return TryTriggerSingularityDomeStage(stage);
        }

        private bool TryTriggerSingularityDomeStage(SingularityDomeStage stage)
        {
            StoryProgressSnapshot snap = BuildStorySnapshot();
            bool phase1Cleared = snap.HasEvent(BlackHoleMainStoryArcRules.EventPalacePhase1)
                || snap.RivalQuestDone || snap.NgPlusUnlocked;
            bool phase2Cleared = snap.HasEvent(BlackHoleMainStoryArcRules.EventPalacePhase2)
                || snap.RivalQuestDone || snap.NgPlusUnlocked;

            if (!SingularityDomePlanner.IsStageUnlocked(stage, phase1Cleared, phase2Cleared))
            {
                Toast("請先突破前一階段防線。");
                return true;
            }

            if (!snap.RivalQuestDone && !snap.NgPlusUnlocked &&
                snap.CompletedTrialsCount >= SingularityDomePlanner.RequiredTrialsToUnlock)
            {
                BlackHoleEncounterPlan plan = BlackHoleMainStoryArcRules.EvaluateSingularityPalacePhase(
                    snap, StoryFriendDisplayName(), StoryRivalDisplayName());
                if (plan != null)
                {
                    OpenBlackHoleEncounterOverlay(plan);
                    return true;
                }
            }

            string stageLabel = stage switch
            {
                SingularityDomeStage.OuterCurtain => "外環暗幕防線已突破。",
                SingularityDomeStage.InnerVault => "內環重衡星庫已解放。",
                _ => "奇點棋座已靜默；諾克斯在棋座旁注視著沒有天幕的南極星海。",
            };
            Toast(stageLabel);
            return true;
        }

        private void RecordDomeInfiltratedFlag()
        {
            LobbySave save = _setup.Services?.Save;
            if (save == null || save.HasStoryEvent(StoryFlags.Ch07S01DomeInfiltrated))
            {
                return;
            }

            LobbySave candidate = save.Clone();
            StoryFlagLedger.RecordEvent(candidate, StoryFlags.Ch07S01DomeInfiltrated);
            _setup.Services.CommitSave(candidate, out _);
        }

        private void TeleportPlayerAndPartyForDome(float3 dir)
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
            _domeTransitDir = dir;
            _domeTransitPending = true;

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

        private void SetSurfaceShownForDome(bool shown)
        {
            if (!shown)
            {
                _domeHiddenRoots.Clear();
                _domeDisabledBehaviours.Clear();
                HideForDome(_rig.Terrain != null ? _rig.Terrain.gameObject : null);
                foreach (Transform child in transform)
                {
                    HideForDome(child.gameObject);
                }

                WaterSurface water = GetComponent<WaterSurface>();
                if (water != null)
                {
                    HideForDome(water.Root);
                }

                DisableForDome(GetComponent<GrassField>());
                DisableForDome(GetComponent<ScatterField>());
                DisableForDome(GetComponent<FarScenery>());
                return;
            }

            for (int i = 0; i < _domeHiddenRoots.Count; i++)
            {
                if (_domeHiddenRoots[i] != null) _domeHiddenRoots[i].SetActive(true);
            }

            for (int i = 0; i < _domeDisabledBehaviours.Count; i++)
            {
                if (_domeDisabledBehaviours[i] != null) _domeDisabledBehaviours[i].enabled = true;
            }

            _domeHiddenRoots.Clear();
            _domeDisabledBehaviours.Clear();
        }

        private void HideForDome(GameObject go)
        {
            if (go != null && go.activeSelf)
            {
                go.SetActive(false);
                _domeHiddenRoots.Add(go);
            }
        }

        private void DisableForDome(Behaviour b)
        {
            if (b != null && b.enabled)
            {
                b.enabled = false;
                _domeDisabledBehaviours.Add(b);
            }
        }

        private void DisposeSingularityDome()
        {
            if (_domeSilhouetteRoot != null) Destroy(_domeSilhouetteRoot);
            if (_domePortalRoot != null) Destroy(_domePortalRoot);
            if (_domeInteriorRoot != null)
            {
                // Immediate so its OnDestroy completes any mesh jobs reading _domeWalls before freeing buffers.
                DestroyImmediate(_domeInteriorRoot);
            }
            for (int i = 0; i < _domeOwned.Count; i++)
            {
                if (_domeOwned[i] != null) Destroy(_domeOwned[i]);
            }

            _domeOwned.Clear();
            _domeSilhouetteRoot = null;
            _domePortalRoot = null;
            _domePortalPadRenderer = null;
            _domePortalLockedMat = null;
            _domePortalUnlockedMat = null;
            _domeInteriorRoot = null;
            _domeInteriorTerrain = null;
            _domeMood = null;
            _domeStage1Barrier = null;
            _domeStage2Barrier = null;
            _domeSpec = null;
            _domeGeometry = null;
            _domeWalls?.Dispose();
            _domeWalls = null;
            _domeInside = false;
            _domeTransitPending = false;
            _nearestDomeInteract = -1;
            _domeHiddenRoots.Clear();
            _domeDisabledBehaviours.Clear();
            _domeSuspendedWild.Clear();
        }
    }
}
