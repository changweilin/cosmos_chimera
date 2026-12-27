using System.Collections.Generic;
using Cosmimera.Codex;
using Cosmimera.Combat;
using Cosmimera.Core.Random;
using Cosmimera.Crafting;
using Cosmimera.Creatures;
using Cosmimera.GameData;
using Cosmimera.Planet;
using Cosmimera.Save;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    // REQ: docs/design/trainer-battles.md#地形試煉, planet-world.md#進階地形地城, ADR-0011 — the planet's one dungeon
    // entrance hosts its terrain trial: talk to the master → the indoor room dungeon (a flat sphere of the planet's
    // radius with the RoomDungeonPlanner walls) → guard elite unseals the arena → master + dungeon boss vs the player.
    public sealed partial class RunSession
    {
        private const float TrialMasterReachM = 3.5f;
        private const float TrialExitReachM = 3f;
        private const float TrialHintRadiusM = 7f;
        // Master stands this far in front of the wonder's footprint, on the side facing the region centre (roads).
        private const float TrialMasterGapM = 3f;
        private const float TrialReturnGapM = 6f;
        // Own streams and individual keys: the indoor spawns never shift a surface spawn's draws.
        private const ulong TrialSpawnStream = 0x54524931UL;
        private const ulong TrialIndividualKeyBase = 0x7000_0000UL;

        private sealed class DungeonTrainerEntry
        {
            public int Room;
            public float3 Direction;
            public string ProfessionId;
            public readonly List<CreatureDef> Team = new List<CreatureDef>();
            public int Level;
            public bool Defeated;
        }

        private sealed class TrialRun
        {
            public AdvancedTerrainSpec Spec;
            public TerrainTrialPlan Plan;
            public TrialProgress Progress;
            public RoomDungeonGeometry Geometry;
            public PlanetWalls Walls;
            public Material TerrainMaterial;
            public int Region;
            public int Tier;
            public float3 MasterDir;
            public float3 MasterFacing;
            public float3 ReturnDir;
            public bool BadgeHeld;
            public GameObject InteriorRoot;
            public PlanetTerrain InteriorTerrain;
            public GameObject MasterRoot;
            public ResidentStride MasterStride;
            public Vector3 LastMasterPos;
            public bool HasLastMasterPos;
            public readonly List<Object> Owned = new List<Object>();
            public bool Inside;
            public bool Spawned;
            public bool TransitPending;
            public float3 TransitDir;
            public bool HintShown;
            public bool ExitHintShown;
            public int GuardUnit = -1;
            public int RegularBossUnitId = -1;
            public int TrainerId = -1;
            public int PendingTrainerId = -1;
            public int ActiveDungeonTrainerIndex = -1;
            public readonly List<DungeonTrainerEntry> DungeonTrainers = new List<DungeonTrainerEntry>();
            public readonly HashSet<int> InteriorUnits = new HashSet<int>();
            /// <summary>Localized affix line shown over each affixed elite (combat-feel.md#地城氛圍 菁英詞綴名牌).</summary>
            public readonly Dictionary<int, string> EliteAffixPlates = new Dictionary<int, string>();
            /// <summary>Dungeon prop ids corresponding to breakable treasure chests (P3-07, Q-W3).</summary>
            public readonly HashSet<long> TreasurePropIds = new HashSet<long>();
            /// <summary>Dungeon elite unit ids with <c>affix_bounty</c> for bonus drop rolls on KO (P3-07).</summary>
            public readonly HashSet<int> BountyUnits = new HashSet<int>();
            /// <summary>Rooms already entered this visit; only a first entry plays the narrowing beat.</summary>
            public readonly HashSet<int> VisitedRooms = new HashSet<int>();
            public readonly HashSet<int> FinalUnits = new HashSet<int>();
            public readonly List<int> Suspended = new List<int>();
            public readonly List<int> Parked = new List<int>();
            public readonly List<GameObject> HiddenRoots = new List<GameObject>();
            public readonly List<Behaviour> DisabledBehaviours = new List<Behaviour>();
            // Surface maze (Q-W45): the trial runs on the planet surface, no scene swap; the rig owns the walls.
            public bool Maze;
            public bool WallsOwnedByRig;
            public Shader SealShader;
            public bool SealShaderIsProps;
            public GameObject SealRoot;
            public List<DungeonProp> Props;
            public List<WorldObjects.PropBody> PropBodies;
            public GameObject[] PropRoots;
            public GameObject ArenaSeal;
            public GameObject OuterSeal;
            public GameObject MovingBarrier;
            public GameObject[] VineSpans;
            public Transform[] Optics;
            public Encounter.TempleRoom ActiveOptics;
            public int DressingMeshes;
            public int LandmarkIndex = -1;
            public DungeonAtmosphere Mood;
            public DungeonAudioDirector Audio;
            public bool InteriorDressed;
        }

        private const float SealSinkM = 4f;
        private static readonly Color TrialSealColor = new Color(0.36f, 0.22f, 0.52f);
        private static readonly Color TrialSealGlint = new Color(0.82f, 0.62f, 1f);

        private TrialRun _trial;
        private readonly List<TrialRun> _lobbyTrials = new List<TrialRun>();
        private DungeonAtmosphere _dungeonMood;
        private DungeonAudioDirector _dungeonAudio;
        private RoomDungeonGeometry _mazeGeometry;
        private PlanetWalls _mazeWalls;

        // REQ: planet-world.md#進階地形地城 (Q-W45) — rainforest / volcano / ice cap / labyrinth entrances stand in the
        // plaza of a surface maze laid around them. Runs right after the landmarks so everything placed later keeps off it.
        private void PrepareSurfaceMaze(in PlanetConfig config, HeightSurface surface)
        {
            if (_setup.IsBeginnerQuest || _setup.IsLobbyPlanet || _setup.Dungeon || _landmarks == null ||
                _landmarks.EntranceIndex < 0 ||
                !AdvancedTerrains.TryGet(_landmarks.EntranceTerrainId, out AdvancedTerrainSpec spec) ||
                spec.Form != AdvancedDungeonForm.SurfaceMaze)
            {
                return;
            }

            if (_copy.GenericAffixIds.Count == 0)
            {
                Debug.LogError("RunSession: no elite affix vocabulary; the surface maze cannot be generated.");
                return;
            }

            RunLandmark gate = _landmarks.Landmarks[_landmarks.EntranceIndex];
            RoomDungeon maze = RoomDungeonPlanner.GenerateSurfaceMaze(_setup.Seed, spec.Id, BossDraw.SizeFor(_setup.BossStage),
                _copy.GenericAffixIds, gate.FootprintRadiusM);
            _mazeGeometry = RoomDungeonGeometry.Build(maze, config.Radius, gate.Direction, gate.FootprintRadiusM);
            _mazeWalls = _mazeGeometry.BuildWalls(config);
            surface.Maze = _mazeWalls;
            surface.MazeArea = _mazeGeometry;
            surface.MazeOuterSealM = maze.Style.DoorInnerM + 1.5f;
        }

        private static readonly int CaveGlowId = Shader.PropertyToID("_CaveGlow");
        private static readonly int ReefGlowId = Shader.PropertyToID("_ReefGlow");
        private static int RoomLightId(string terrain) => terrain switch
        {
            "labyrinth" => LabyrinthLightId,
            "temple" => TempleLightId,
            "space" => SpaceLightId,
            "tower" => TowerLightId,
            "laboratory" => LabLightId,
            _ => throw new System.ArgumentOutOfRangeException(nameof(terrain)),
        };

        private static readonly int LabyrinthLightId = Shader.PropertyToID("_LabyrinthLight");
        private static readonly int TempleLightId = Shader.PropertyToID("_TempleLight");
        private static readonly int SpaceLightId = Shader.PropertyToID("_SpaceLight");
        private static readonly int TowerLightId = Shader.PropertyToID("_TowerLight");
        private static readonly int LabLightId = Shader.PropertyToID("_LabLight");
        private static readonly int RoomEastId = Shader.PropertyToID("_RoomEast");
        private static readonly int RoomNorthId = Shader.PropertyToID("_RoomNorth");
        private static readonly int MazeExtentId = Shader.PropertyToID("_MazeExtent");

        private void ConfigureRoomLight(Material material, RoomDungeon grid, PlanetFrame frame)
        {
            // Match RoomDungeonGeometry's tangent grid, including the half-cell shift on even axes.
            material.SetVector(RoomEastId, new Vector4(frame.East.x, frame.East.y, frame.East.z,
                (grid.Width + 1) % 2 * grid.CellSizeM * 0.5f));
            material.SetVector(RoomNorthId, new Vector4(frame.North.x, frame.North.y, frame.North.z,
                (grid.Height + 1) % 2 * grid.CellSizeM * 0.5f));
            int lightId = RoomLightId(grid.TerrainId);
            material.SetVector(lightId, lightId != LabLightId ? _planetSeason switch
            {
                Season.Spring => new Vector4(0.14f, 0.94f, 0.57f, grid.CellSizeM),
                Season.Summer => new Vector4(0.09f, 0.64f, 1f, grid.CellSizeM),
                Season.Autumn => new Vector4(1f, 0.34f, 0.075f, grid.CellSizeM),
                Season.Winter => new Vector4(0.58f, 0.38f, 1f, grid.CellSizeM),
                _ => new Vector4(1f, 0.79f, 0.32f, grid.CellSizeM),
            } : _planetSeason switch
            {
                Season.Spring => new Vector4(0.14f, 1f, 0.55f, grid.CellSizeM),
                Season.Summer => new Vector4(0.06f, 0.63f, 1f, grid.CellSizeM),
                Season.Autumn => new Vector4(1f, 0.36f, 0.065f, grid.CellSizeM),
                Season.Winter => new Vector4(0.67f, 0.42f, 1f, grid.CellSizeM),
                _ => new Vector4(0.46f, 0.87f, 1f, grid.CellSizeM),
            });
        }

        private void ConfigureMazeFloor(Material material)
        {
            if (_mazeGeometry?.Dungeon.TerrainId is not ("ice_cap" or "rainforest" or "volcano" or "labyrinth")) return;

            var grid = _mazeGeometry.Dungeon;
            PlanetFrame frame = PlanetFrame.FromUp(_mazeGeometry.Anchor);
            material.SetVector(RoomEastId, (Vector3)frame.East);
            material.SetVector(RoomNorthId, (Vector3)frame.North);
            if (grid.TerrainId == "labyrinth") ConfigureRoomLight(material, grid, frame);
            float halfCell = 0.5f * grid.CellSizeM;
            float season = 1f + (int)(_planetSeason ?? Season.Summer);
            if (grid.IsCrater)
            {
                // Negative season selects the circular crater. Rim radius is measured along the sphere.
                material.SetVector(MazeExtentId, new Vector4(_mazeGeometry.ArenaRadiusM, 0f, 0f, -season));
                return;
            }
            float frost = _planetSeason switch
            {
                Season.Spring => 0.04f,
                Season.Summer => -0.09f,
                Season.Autumn => -0.02f,
                Season.Winter => 0.13f,
                _ => 0f,
            };
            material.SetVector(MazeExtentId, new Vector4(grid.Width * halfCell, grid.Height * halfCell, frost, grid.TerrainId == "rainforest" ? season : 0f));
        }

        private bool TrialInside => _trial != null && _trial.Inside;

        private void ConfigureTrial(IReadOnlyList<CreatureDef> pool, Material terrainMaterial, Shader toonShader,
            Shader propsShader)
        {
            if (_setup.IsBeginnerQuest || _landmarks == null || _landmarks.Entrances.Count == 0 || pool == null ||
                pool.Count == 0)
            {
                return;
            }

            if (_setup.IsLobbyPlanet)
            {
                ConfigureLobbyTrials(pool, terrainMaterial, toonShader, propsShader);
                return;
            }

            if (!AdvancedTerrains.TryGet(_landmarks.EntranceTerrainId, out AdvancedTerrainSpec spec))
            {
                Debug.LogError("RunSession: dungeon entrance names an unknown advanced terrain " + _landmarks.EntranceTerrainId);
                return;
            }

            bool maze = spec.Form == AdvancedDungeonForm.SurfaceMaze;
            if (maze ? _mazeGeometry == null : terrainMaterial == null)
            {
                return;
            }

            PlanetSize size = BossDraw.SizeFor(_setup.BossStage);
            int maxTier = 1;
            for (int r = 0; r < _plan.Regions.Count; r++)
            {
                maxTier = math.max(maxTier, _plan.Regions[r].Tier);
            }

            int level = _progression.WildLevel(D0Difficulty, maxTier, SpawnRole.Boss);
            if (!TrialPlanner.TryPlan(_setup.Seed, spec.Id, size, pool, level, out TerrainTrialPlan plan))
            {
                Debug.LogWarning($"RunSession: no {spec.Immunity} holder at {AdvancedTerrains.TrialStageFor(size)} in the pool; " +
                                 $"the {spec.Id} trial is skipped this run.");
                return;
            }

            if (_copy.GenericAffixIds.Count == 0)
            {
                Debug.LogError("RunSession: no elite affix vocabulary; the room dungeon cannot be generated.");
                return;
            }

            RunLandmark gate = _landmarks.Landmarks[_landmarks.EntranceIndex];
            float radius = _rig.Config.Radius;
            bool storyDone = HasDepartureBadge(spec.Id);
            var trial = new TrialRun
            {
                Spec = spec,
                Plan = plan,
                Progress = new TrialProgress(plan, storyDone),
                TerrainMaterial = terrainMaterial,
                Region = gate.Region,
                Tier = maxTier,
                BadgeHeld = storyDone,
                Maze = maze,
                SealShader = propsShader ?? toonShader,
                SealShaderIsProps = propsShader != null,
                LandmarkIndex = _landmarks.EntranceIndex,
            };
            if (maze)
            {
                // The master waits outside the maze's outer door, facing out toward the approaching player.
                RoomDungeonGeometry g = _mazeGeometry;
                trial.Geometry = g;
                trial.Walls = _mazeWalls;
                trial.WallsOwnedByRig = true;
                trial.MasterDir = g.OuterDoor;
                trial.MasterFacing = g.OuterFacing;
                trial.ReturnDir = math.normalize(g.OuterDoor * radius + g.OuterFacing * TrialMasterGapM);
            }
            else
            {
                RoomDungeon dungeon = RoomDungeonPlanner.Generate(_setup.Seed, spec.Id, size, _copy.GenericAffixIds);
                trial.Geometry = RoomDungeonGeometry.Build(dungeon, radius, gate.Direction);
                trial.Walls = trial.Geometry.BuildWalls(_rig.Config);
                float3 rawMaster = math.normalize(gate.Direction * radius + gate.Facing * (gate.FootprintRadiusM + TrialMasterGapM));
                float3 rawReturn = math.normalize(gate.Direction * radius + gate.Facing * (gate.FootprintRadiusM + TrialReturnGapM));
                trial.MasterDir = FindClearTrialGround(rawMaster, gate.Direction, gate.FootprintRadiusM + 1.5f);
                trial.MasterFacing = gate.Facing;
                trial.ReturnDir = FindClearTrialGround(rawReturn, gate.Direction, gate.FootprintRadiusM + 1.5f);
            }

            _trial = trial;
            AttachTrialProps();
            if (toonShader != null && !storyDone)
            {
                BuildTrialMaster(toonShader);
            }

            if (maze)
            {
                SpawnInterior();
                trial.SealRoot = new GameObject("MazeSeals_" + spec.Id);
                BuildTrialSeals(trial.SealRoot.transform);
                SyncTrialSeals();
                // The panels follow the terrain under the maze; its own wall height is left out of the floor.
                BuildDungeonDressing(trial.SealRoot.transform,
                    d => _surface.GroundAltitude(d) - _mazeWalls.View.Height(math.normalize(d)));
                _dungeonMood = gameObject.AddComponent<DungeonAtmosphere>();
                _dungeonMood.Configure(_rig.Camera, _rig.Sun, _rig.Character.transform, DungeonMood.For(spec.Id));
                _dungeonAudio = gameObject.AddComponent<DungeonAudioDirector>();
                _dungeonAudio.Configure(_rig.Character.transform, _dungeonMood, _setup.SfxTable, AudioMixerPipeline.Instance);
                if (_setup.Services?.Settings != null)
                {
                    SystemSettingsApplier.ApplyAudioBuses(_setup.Services.Settings, dungeonAudio: _dungeonAudio);
                }

                trial.Mood = _dungeonMood;
                trial.Audio = _dungeonAudio;
                trial.InteriorDressed = true;
            }

            RegisterActiveTrialDungeonSync();
        }

        // REQ: docs/design/lobby-meta.md#地球大廳 — the fixed lobby planet hosts all 10 advanced terrain wonders and
        // their 10 trial masters as fixed indoor-sphere dungeons.
        private void ConfigureLobbyTrials(IReadOnlyList<CreatureDef> pool, Material terrainMaterial, Shader toonShader,
            Shader propsShader)
        {
            if (terrainMaterial == null || _copy.GenericAffixIds.Count == 0)
            {
                return;
            }

            int maxTier = 1;
            for (int r = 0; r < _plan.Regions.Count; r++)
            {
                maxTier = math.max(maxTier, _plan.Regions[r].Tier);
            }

            float radius = _rig.Config.Radius;
            for (int i = 0; i < _landmarks.Entrances.Count; i++)
            {
                DungeonEntranceSite entry = _landmarks.Entrances[i];
                if (!AdvancedTerrains.TryGet(entry.TerrainId, out AdvancedTerrainSpec spec))
                {
                    continue;
                }

                // REQ: docs/design/lobby-meta.md#地球大廳 — Mother Planet's 10 dungeons match their tier:
                // 3號城市 5 座 (Moon LV28), 7號城市 3 座 (Planet LV48), 8號部落 2 座 (Supergiant LV68).
                int level = LobbyPlanet.BossLevelForSize(spec.MinSize);
                if (!TrialPlanner.TryPlan(_setup.Seed, spec.Id, spec.MinSize, pool, level, out TerrainTrialPlan plan))
                {
                    continue;
                }

                RunLandmark gate = _landmarks.Landmarks[entry.LandmarkIndex];
                RoomDungeon dungeon = RoomDungeonPlanner.Generate(_setup.Seed, spec.Id, spec.MinSize, _copy.GenericAffixIds);
                float3 rawMaster = math.normalize(gate.Direction * radius + gate.Facing * (gate.FootprintRadiusM + TrialMasterGapM));
                float3 rawReturn = math.normalize(gate.Direction * radius + gate.Facing * (gate.FootprintRadiusM + TrialReturnGapM));
                bool storyDone = HasDepartureBadge(spec.Id);
                var trial = new TrialRun
                {
                    Spec = spec,
                    Plan = plan,
                    Progress = new TrialProgress(plan, storyDone),
                    TerrainMaterial = terrainMaterial,
                    Region = gate.Region,
                    Tier = maxTier,
                    BadgeHeld = storyDone,
                    Maze = false,
                    SealShader = propsShader ?? toonShader,
                    SealShaderIsProps = propsShader != null,
                    LandmarkIndex = entry.LandmarkIndex,
                    Geometry = RoomDungeonGeometry.Build(dungeon, radius, gate.Direction),
                    MasterDir = FindClearTrialGround(rawMaster, gate.Direction, gate.FootprintRadiusM + 1.5f),
                    MasterFacing = gate.Facing,
                    ReturnDir = FindClearTrialGround(rawReturn, gate.Direction, gate.FootprintRadiusM + 1.5f),
                };
                trial.Walls = trial.Geometry.BuildWalls(_rig.Config);
                _trial = trial;
                AttachTrialProps();
                if (toonShader != null && !storyDone)
                {
                    BuildTrialMaster(toonShader);
                }

                _lobbyTrials.Add(trial);
            }

            _trial = _lobbyTrials.Count > 0 ? _lobbyTrials[0] : null;
        }

        // Physical seals the character bumps into; the rule layer blocks creatures with the same radii (HeightSurface).
        private void BuildTrialSeals(Transform parent)
        {
            if (_trial.SealShader == null)
            {
                return;
            }

            Material mat = _trial.SealShaderIsProps
                ? PlanetLook.SceneryMaterial(_trial.SealShader, TrialSealColor, TrialSealGlint, 0.9f, 0f, 0f, 0.8f)
                : PlanetLook.CreatureMaterial(_trial.SealShader, TrialSealColor, 0.05f);
            _trial.Owned.Add(mat);
            RoomDungeonGeometry g = _trial.Geometry;
            _trial.ArenaSeal = BuildSeal("ArenaSeal", g.ArenaGate, g.ArenaGateOuterRadiusM, mat, parent);
            // A crater's one opening is both doors: the arena seal plays the outer door (SyncTrialSeals).
            if (_trial.Maze && !g.Dungeon.IsCrater)
            {
                _trial.OuterSeal = BuildSeal("OuterSeal", g.OuterGate, _surface.MazeOuterSealM, mat, parent);
            }
        }

        private GameObject BuildSeal(string name, float3 dir, float radiusM, Material mat, Transform parent)
        {
            // As DungeonView: a flat cylinder cannot carry a capsule, so a convex mesh collider stands in; only the
            // spires are drawn.
            GameObject seal = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            seal.name = name;
            Object.Destroy(seal.GetComponent<Collider>());
            seal.AddComponent<MeshCollider>().convex = true;
            Renderer plug = seal.GetComponent<Renderer>();
            plug.enabled = false;
            Object.Destroy(plug);
            seal.transform.SetParent(parent, false);
            float height = RoomDungeonGeometry.WallHeightM + SealSinkM;
            float mid = _surface.GroundAltitude(dir) + (RoomDungeonGeometry.WallHeightM - SealSinkM) * 0.5f;
            float3 at = _rig.Config.ToWorld(dir, mid);
            seal.transform.SetPositionAndRotation(new Vector3(at.x, at.y, at.z),
                Quaternion.LookRotation((Vector3)PlanetFrame.FromUp(dir).North, (Vector3)dir));
            float diameter = radiusM * 2f;
            seal.transform.localScale = new Vector3(diameter, height * 0.5f, diameter);
            Mesh spiresMesh = PropMeshes.Build(PropShape.Seal, 0);
            _trial.Owned.Add(spiresMesh);
            var spires = new GameObject("Spires");
            spires.AddComponent<MeshFilter>().sharedMesh = spiresMesh;
            spires.AddComponent<MeshRenderer>().sharedMaterial = mat;
            spires.transform.SetParent(seal.transform, false);
            // The seal mesh fills radius 1, y 0..1; the cylinder's own space is radius 0.5, y -1..1.
            spires.transform.localPosition = new Vector3(0f, -1f, 0f);
            spires.transform.localScale = new Vector3(0.5f, 2f, 0.5f);
            return seal;
        }

        private void SyncMovingBarrier()
        {
            if (_trial == null || (!_trial.Maze && !TrialInside)) return;
            if (_trial.Optics != null) SyncOptics();
            if (_trial.VineSpans != null)
            {
                int room = _trial.Geometry.RoomAt(_rig.Config.ToDirection(PlayerPosition()));
                if (room >= 0 && _trial.VineSpans[room] != null && _encounter.VineCut(room))
                    _trial.VineSpans[room].SetActive(false);
            }
            float3? gate = _encounter.LaboratoryCover ?? _encounter.OreGate ?? _encounter.ClosedPassage;
            _surface.ClosedPassage = gate;
            if (!gate.HasValue)
            {
                if (_trial.MovingBarrier != null && _trial.MovingBarrier.activeSelf) _trial.MovingBarrier.SetActive(false);
                return;
            }
            float3 dir = gate.Value;
            _surface.PassageRadius = _encounter.LaboratoryCover.HasValue ? Encounter.LaboratoryCoverRadius :
                _encounter.OreGate.HasValue
                ? _trial.Geometry.Dungeon.Style.DoorInnerM + RoomDungeonGeometry.DoorRampM : _encounter.DungeonWarningRadius;
            if (_trial.MovingBarrier == null)
            {
                var parent = _trial.Maze ? _trial.SealRoot : _trial.InteriorRoot;
                if (_trial.ArenaSeal == null || parent == null) return;
                Material mat = _trial.ArenaSeal.GetComponentInChildren<MeshRenderer>(true).sharedMaterial;
                _trial.MovingBarrier = BuildSeal("MovingBarrier", dir, _surface.PassageRadius, mat, parent.transform);
            }
            var barrier = _trial.MovingBarrier;
            float mid = _surface.GroundAltitude(dir) + (RoomDungeonGeometry.WallHeightM - SealSinkM) * 0.5f;
            barrier.transform.SetPositionAndRotation((Vector3)_rig.Config.ToWorld(dir, mid),
                Quaternion.LookRotation((Vector3)PlanetFrame.FromUp(dir).North, (Vector3)dir));
            if (!barrier.activeSelf) barrier.SetActive(true);
        }

        private bool CanEnterTrialDungeon(TrialRun trial)
        {
            if (trial == null) return false;
            if (_setup.IsLobbyPlanet || trial.Progress.WaivesImmunity) return true;
            return _utilities != null && FieldUtilityRules.CanEnterAdvancedTerrain(_utilities, trial.Spec.Element);
        }

        private void SyncTrialSeals()
        {
            bool arena = _trial.Progress.ArenaSealed;
            bool outerBlocked = _trial.Progress.Step == TrialStep.NotStarted || !CanEnterTrialDungeon(_trial);
            if (_trial.Maze && _trial.Geometry.Dungeon.IsCrater)
            {
                // REQ: planet-world.md#進階地形地城 (Q-W53 ④A) — the rim's opening stays sealed until the master leads the
                // player in (or the party holds the terrain immunity in regular dungeon mode); the guard waits just inside it.
                arena = outerBlocked;
                _surface.MazeSealed = arena;
                _surface.MazeOuterSealed = false;
            }
            else if (_trial.Maze)
            {
                _surface.MazeSealed = arena;
                // REQ: planet-world.md#進階地形地城 — the outer door stays sealed until the master leads the player in
                // (or the party holds the terrain immunity in regular dungeon mode).
                _surface.MazeOuterSealed = outerBlocked;
            }
            else
            {
                _surface.InteriorSealed = arena;
            }

            if (_trial.ArenaSeal != null && _trial.ArenaSeal.activeSelf != arena)
            {
                _trial.ArenaSeal.SetActive(arena);
            }

            if (_trial.OuterSeal != null && _trial.OuterSeal.activeSelf != _surface.MazeOuterSealed)
            {
                _trial.OuterSeal.SetActive(_surface.MazeOuterSealed);
            }

            NotifyDungeonSwitchState(ArenaSealSwitchId, !arena, true);
            NotifyDungeonSwitchState(OuterSealSwitchId, !outerBlocked, true);
        }

        private bool HasDepartureBadge(string terrainId)
        {
            if (_setup.TrialBadges == null)
            {
                return false;
            }

            foreach (string id in _setup.TrialBadges)
            {
                if (id == terrainId)
                {
                    return true;
                }
            }

            return false;
        }

        private void BuildTrialMaster(Shader toonShader)
        {
            // REQ: trial masters (關主) are story characters: own model or fixed-seed human keyed by TrialMasterId, head cursor.
            StoryCharacterView.Result built = StoryCharacterView.Build(_trial.Spec.TrialMasterId,
                "TrialMaster_" + _trial.Spec.Id, _setup.CharacterModels, toonShader, _trial.Owned);
            GameObject root = built.Root;
            ResidentStride stride = built.Stride;

            // REQ: trainer-battles.md#外觀佔位 — an element-coloured halo tells the master apart from passers-by.
            GameObject halo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Object.Destroy(halo.GetComponent<Collider>());
            halo.transform.SetParent(root.transform, false);
            halo.transform.localPosition = new Vector3(0f, 0.02f, 0f);
            halo.transform.localScale = new Vector3(1.6f, 0.01f, 1.6f);
            Material haloMat = PlanetLook.CreatureMaterial(toonShader, PlaceholderCreatureViewFactory.ColorOf(_trial.Spec.Element), 0f);
            halo.GetComponent<Renderer>().sharedMaterial = haloMat;
            _trial.Owned.Add(haloMat);
            _trial.MasterStride = stride;
            _trial.HasLastMasterPos = false;
            _trial.MasterRoot = root;
            SyncTrialMaster();
        }

        private string TrialTerrainName => _copy.Ui("ui.trial.terrain." + _trial.Spec.Id);

        private string TrialMasterName => _copy.Ui("ui.trial.master").Replace("{terrain}", TrialTerrainName);

        private string TrialLine(string key) => _copy.Ui(key)
            .Replace("{master}", TrialMasterName)
            .Replace("{terrain}", TrialTerrainName)
            .Replace("{interact}", BindingLabel(_interactAction));

        // Waits for ground colliders under the arrival point after a scene swap; the body stays kinematic meanwhile so
        // it cannot fall through the not-yet-baked floor. Returns true while the swap is still pending.
        private bool StepTrialTransit()
        {
            if (_trial == null || !_trial.TransitPending)
            {
                return false;
            }

            PlanetTerrain ground = _trial.Inside ? _trial.InteriorTerrain : _rig.Terrain;
            float3 dir = _trial.TransitDir;
            Vector3 origin = _rig.Config.ToWorld(dir, _surface.GroundAltitude(dir) + 2f);
            if (!ground.IsSettled || !Physics.Raycast(origin, -(Vector3)dir, 6f))
            {
                return true;
            }

            _rig.Character.GetComponent<Rigidbody>().isKinematic = false;
            _rig.Character.enabled = true;
            _trial.TransitPending = false;
            // The first combat tick can be later than the frame that restores movement.
            _encounter.BeginTerrainDoorGrace(_nowMs);
            RefreshAdvancedTerrainHazard(dir);
            return false;
        }

        private bool RecoverInteriorFall()
        {
            // The interior sphere has a flat floor at altitude zero. Wall heights are not floor heights.
            if (_trial == null || !_trial.Inside || _rig.Config.Altitude(PlayerPosition()) >= -Encounter.PlayerBodyRadiusM)
                return false;

            var geometry = _trial.Geometry;
            int room = geometry.RoomAt(_rig.Config.ToDirection(PlayerPosition()));
            int entrance = geometry.Dungeon.EntranceRoom;
            float3 safe = geometry.Arrival;
            if (room >= 0 && geometry.TryRoute(room, entrance, _trial.Progress.ArenaSealed, null, out _,
                doorBlocked: _encounter.HazardBlocksDoor))
            {
                float3 center = geometry.RoomCenter(room);
                if (!_surface.IsBlocked(center, Encounter.PlayerBodyRadiusM) && !_encounter.HazardBlocksDoor(center)) safe = center;
            }
            MoveThroughTrialGate(safe);
            return true;
        }

        private void StepTrial(float3 player)
        {
            if (_lobbyTrials.Count > 0 && (_trial == null || (!_trial.Inside && !_trial.TransitPending)))
            {
                float3 pDir = _rig.Config.ToDirection(player);
                TrialRun nearest = _lobbyTrials[0];
                float bestDot = math.dot(pDir, nearest.MasterDir);
                for (int i = 1; i < _lobbyTrials.Count; i++)
                {
                    float d = math.dot(pDir, _lobbyTrials[i].MasterDir);
                    if (d > bestDot)
                    {
                        bestDot = d;
                        nearest = _lobbyTrials[i];
                    }
                }

                _trial = nearest;
            }

            if (_trial == null || _trial.TransitPending)
            {
                return;
            }

            float3 dir = _rig.Config.ToDirection(player);
            float radius = _rig.Config.Radius;
            if (_trial.Maze)
            {
                _dungeonMood?.SetInside(_trial.Geometry.Contains(dir));
            }

            // REQ: combat-feel.md#地城氛圍 節奏 — 推門 → 遇敵: the first step into each room narrows the view briefly
            // and fires the P3-30 elite/boss room approach sting + BGM tension shift.
            if (_dungeonMood != null && _dungeonMood.Weight > 0f)
            {
                int room = _trial.Geometry.RoomAt(dir);
                if (room >= 0 && _trial.VisitedRooms.Add(room) && _trial.VisitedRooms.Count > 1)
                {
                    _dungeonMood.NarrowView();
                    _dungeonAudio?.OnRoomEntered(_trial.Geometry.Dungeon.Rooms[room].Role);
                }
            }

            if (!_trial.Inside)
            {
                float toMaster = math.distance(dir, _trial.MasterDir) * radius;
                if (toMaster <= TrialHintRadiusM && !_trial.HintShown)
                {
                    _trial.HintShown = true;
                    if (_trial.Progress.Mode == DungeonBossMode.RegularDungeonBoss)
                    {
                        Toast($"[{BindingLabel(_interactAction)}] 進入 {TrialTerrainName}（一般地城 BOSS）");
                    }
                    else
                    {
                        Toast(TrialLine(_trial.Progress.Step == TrialStep.Won ? "ui.trial.done" : "ui.trial.hint"));
                    }
                }
                else if (toMaster > 2f * TrialHintRadiusM)
                {
                    _trial.HintShown = false;
                }

                if (!_trial.Maze)
                {
                    return;
                }
            }
            else
            {
                float toExit = math.distance(dir, _trial.Geometry.Exit) * radius;
                if (toExit <= TrialHintRadiusM && !_trial.ExitHintShown)
                {
                    _trial.ExitHintShown = true;
                    Toast(_trial.Spec.Id == "laboratory" ? "入口室中央可切換生產線電源，斷電後仍可手動離開" :
                        TrialLine("ui.trial.exit_hint"));
                }
                else if (toExit > 2f * TrialHintRadiusM)
                {
                    _trial.ExitHintShown = false;
                }
            }

            if (_trial.GuardUnit >= 0 && _encounter.Units[_trial.GuardUnit].Combatant.IsFainted &&
                _trial.Progress.OnGuardDefeated())
            {
                Toast(TrialLine("ui.trial.guard_down"));
            }

            if (_trial.Progress.Mode == DungeonBossMode.RegularDungeonBoss &&
                _trial.Progress.Step == TrialStep.FinalBattle &&
                _trial.RegularBossUnitId >= 0 &&
                _encounter.Units[_trial.RegularBossUnitId].Combatant.IsFainted &&
                _trial.Progress.OnRegularBossDefeated())
            {
                _dungeonBossDefeated = true;
                NotifyDungeonSwitchState(BossClearedSwitchId, true, true);
                Toast($"{TrialTerrainName} 地城 BOSS 已擊倒！可投擲器皿收服（同屬性進階器皿必定收服）。");
            }

            SyncTrialSeals();
            if (_trial.Inside && (_team == null || !_team.InCombat) && !_encounter.HasActiveTrainerBattle
                && _trial.ActiveDungeonTrainerIndex < 0)
            {
                for (int i = 0; i < _trial.DungeonTrainers.Count; i++)
                {
                    DungeonTrainerEntry dt = _trial.DungeonTrainers[i];
                    if (dt.Defeated) continue;
                    float distM = math.acos(math.clamp(math.dot(dir, dt.Direction), -1f, 1f)) * _rig.Config.Radius;
                    if (distM <= TrialMasterReachM && TryStartDungeonTrainer(i))
                    {
                        break;
                    }
                }
            }

            if (_trial.Progress.Step == TrialStep.GuardDefeated && _trial.TrainerId < 0 && !_team.InCombat &&
                !_encounter.HasActiveTrainerBattle && _trial.Geometry.RoomAt(dir) == _trial.Geometry.Dungeon.BossRoom)
            {
                StartTrialFinal();
            }
        }

        private bool IsWithinTrialEntranceReach(float3 dir, float radius)
        {
            if (math.distance(dir, _trial.MasterDir) * radius <= TrialMasterReachM)
            {
                return true;
            }

            if (_landmarks != null && _trial.LandmarkIndex >= 0 && _trial.LandmarkIndex < _landmarks.Landmarks.Count)
            {
                RunLandmark gate = _landmarks.Landmarks[_trial.LandmarkIndex];
                float3 doorDir = LandmarkInteractionRules.EntrancePoint(gate, radius, 1.8f);
                if (math.distance(dir, doorDir) * radius <= 5f)
                {
                    return true;
                }
            }

            return false;
        }

        private string PowerPrompt()
        {
            if (!TrialInside || _trial.TransitPending || _netClient != null) return null;
            if (_trial.Spec.Id == "temple") return _encounter.TempleControl(PlayerPosition(), _nowMs, false);
            if (_trial.Spec.Id == "space" && _recoveryAnchor is float3 tether &&
                (_rig.Character.PlanarSpeed > 0.1f || math.distance(_rig.Config.ToDirection(PlayerPosition()), tether) *
                    _rig.Config.Radius > TrialExitReachM || _playerAltitudeM - _surface.GroundAltitude(tether) > TrialExitReachM))
                return "抓附回收索・返回固定點";
            if (_trial.Spec.Id == "tower" && _encounter.TowerWarning is TowerCircuitSnapshot grid &&
                _encounter.TryDungeonPulse(out _, out float progress, out _) && progress < 1f)
            {
                if (grid.GroundedNodes.Count > 0) return "解除接地・隔離積水";
                return _encounter.TowerPoolLive ? "接地分流" : "接通積水・引雷至護盾";
            }
            if (_trial.Spec.Id != "laboratory") return null;
            float3 center = _trial.Geometry.RoomCenter(_trial.Geometry.Dungeon.EntranceRoom);
            if (math.distance(center, _rig.Config.ToDirection(PlayerPosition())) * _rig.Config.Radius > TrialExitReachM) return null;
            return _encounter.LaboratoryOffline ? "恢復生產線電源" : "切斷生產線電源";
        }

        private string TrialInteractPromptText()
        {
            string power = PowerPrompt();
            if (power != null) return power;
            if (_trial == null || _trial.TransitPending || TunnelInside || SingularityDomeInside || StrongholdInside ||
                (_team != null && _team.InCombat) || _encounter.HasActiveTrainerBattle ||
                HasActiveBeginnerTrainerBattle || _activeEncounterTrainerId >= 0)
            {
                return null;
            }

            float3 dir = _rig.Config.ToDirection(PlayerPosition());
            float radius = _rig.Config.Radius;
            if (_trial.Inside)
            {
                if (math.distance(dir, _trial.Geometry.Exit) * radius <= TrialExitReachM)
                {
                    if (_encounter.ManualLabExit) return "開啟手動出口";
                    return _copy.Ui("ui.landmark.prompt.dungeon_exit").Replace("{terrain}", TrialTerrainName);
                }

                return null;
            }

            if (!IsWithinTrialEntranceReach(dir, radius))
            {
                return null;
            }

            if (_trial.Progress.Mode == DungeonBossMode.RegularDungeonBoss)
            {
                return _copy.Ui("ui.landmark.prompt.dungeon_enter").Replace("{terrain}", TrialTerrainName);
            }

            if (_trial.Progress.Step == TrialStep.Won)
            {
                return _copy.Ui("ui.landmark.prompt.dungeon_done").Replace("{terrain}", TrialTerrainName);
            }

            if (_trial.Progress.Step == TrialStep.NotStarted)
            {
                return _copy.Ui("ui.landmark.prompt.dungeon_trial")
                    .Replace("{master}", TrialMasterName)
                    .Replace("{terrain}", TrialTerrainName);
            }

            return _copy.Ui("ui.landmark.prompt.dungeon_enter").Replace("{terrain}", TrialTerrainName);
        }

        // Called from OpenInteract before wild and trainer interactions: the master and the exit pad are fixed points.
        private bool TryTrialInteract()
        {
            string power = PowerPrompt();
            if (power != null && _trial.Spec.Id == "temple")
                return _encounter.TempleControl(PlayerPosition(), _nowMs, true) != null;
            if (power != null && _trial.Spec.Id == "space" && _recoveryAnchor is float3 anchor)
            {
                _rig.Character.Teleport(_rig.Config.ToWorld(anchor, _surface.GroundAltitude(anchor) + 0.3f));
                Toast("已回收至固定抓點");
                return true;
            }
            if (power != null && _encounter.SwitchDungeonPower(_nowMs))
            {
                if (_trial.Spec.Id == "laboratory")
                {
                    _trial.Mood.PowerOff = _encounter.LaboratoryOffline;
                    if (_encounter.LaboratoryOffline) _terrainMaterial.SetVector(LabLightId, Vector4.zero);
                    else ConfigureRoomLight(_terrainMaterial, _trial.Geometry.Dungeon, PlanetFrame.FromUp(_trial.Geometry.Anchor));
                    SyncMovingBarrier();
                }
                Toast(power);
                return true;
            }
            if (_trial == null || _trial.TransitPending || TunnelInside || SingularityDomeInside || StrongholdInside || _team.InCombat || _encounter.HasActiveTrainerBattle ||
                HasActiveBeginnerTrainerBattle || _activeEncounterTrainerId >= 0)
            {
                return false;
            }

            float3 dir = _rig.Config.ToDirection(PlayerPosition());
            float radius = _rig.Config.Radius;
            if (_trial.Maze)
            {
                if (!IsWithinTrialEntranceReach(dir, radius))
                {
                    return false;
                }

                if (_trial.Progress.Mode == DungeonBossMode.RegularDungeonBoss)
                {
                    if (!CanEnterTrialDungeon(_trial))
                    {
                        Toast($"需隊伍（含副手）持有【{_copy.Ui("utility." + _trial.Spec.Immunity)}】才能進入 {TrialTerrainName}！");
                        return true;
                    }

                    Toast($"{TrialTerrainName} 入口已開啟，可進入挑戰一般地城 BOSS。");
                }
                else if (_trial.Progress.Step == TrialStep.Won)
                {
                    Toast(TrialLine("ui.trial.done"));
                }
                else
                {
                    if (_trial.Progress.Step == TrialStep.NotStarted && TryTriggerPolarMythicPreTrial(_trial.Spec.Id))
                    {
                        return true;
                    }

                    _trial.Progress.Talk();
                    _outcome.Codex.Record(CodexEvent.Dialogue, _trial.Spec.TrialMasterId);
                    SyncTrialSeals();
                    _characterAnimDriver?.TriggerTalkGesture();
                    _trial.MasterStride?.TriggerAction(NpcAction.TalkGesture);
                    Toast(TrialLine("ui.trial.talk"));
                    TryEmitCheckpoint(CurrentWorldKind == SaveWorldKind.RandomPlanet
                        ? SaveCheckpointKind.RandomWonderPreDungeon
                        : SaveCheckpointKind.OverworldAuto);
                }

                return true;
            }

            if (_trial.Inside)
            {
                if (math.distance(dir, _trial.Geometry.Exit) * radius > TrialExitReachM)
                {
                    return false;
                }

                ExitInterior();
                Toast(TrialLine("ui.trial.exit"));
                return true;
            }

            if (!IsWithinTrialEntranceReach(dir, radius))
            {
                return false;
            }

            if (_trial.Progress.Step == TrialStep.Won)
            {
                if (_setup.IsLobbyPlanet && _trial.BadgeHeld)
                {
                    ResetTrialForRegularReentry();
                }
                else
                {
                    Toast(TrialLine("ui.trial.done"));
                    return true;
                }
            }

            if (_trial.Progress.Mode == DungeonBossMode.RegularDungeonBoss && !CanEnterTrialDungeon(_trial))
            {
                Toast($"需隊伍（含副手）持有【{_copy.Ui("utility." + _trial.Spec.Immunity)}】才能進入 {TrialTerrainName}！");
                return true;
            }

            if (_trial.Progress.Mode == DungeonBossMode.StoryTrial && _trial.Progress.Step == TrialStep.NotStarted &&
                TryTriggerPolarMythicPreTrial(_trial.Spec.Id))
            {
                return true;
            }

            if (_trial.Progress.Mode == DungeonBossMode.StoryTrial && _trial.Progress.Talk())
            {
                _outcome.Codex.Record(CodexEvent.Dialogue, _trial.Spec.TrialMasterId);
                _characterAnimDriver?.TriggerTalkGesture();
                _trial.MasterStride?.TriggerAction(NpcAction.TalkGesture);
                Toast(TrialLine("ui.trial.talk"));
            }

            // Save before entering the dungeon so overworld auto-save / random wonder checkpoint stays outside.
            TryEmitCheckpoint(CurrentWorldKind == SaveWorldKind.RandomPlanet
                ? SaveCheckpointKind.RandomWonderPreDungeon
                : SaveCheckpointKind.OverworldAuto);
            EnterInterior();
            Toast(_trial.Progress.Mode == DungeonBossMode.RegularDungeonBoss
                ? $"進入 {TrialTerrainName}（一般地城 BOSS）"
                : TrialLine("ui.trial.enter"));
            return true;
        }

        private void ResetTrialForRegularReentry()
        {
            if (!_trial.Progress.ResetAsRegularDungeon())
            {
                return;
            }

            if (_trial.MasterRoot != null)
            {
                Destroy(_trial.MasterRoot);
                _trial.MasterRoot = null;
            }

            foreach (int id in _trial.InteriorUnits)
            {
                if (_lockedTarget == id) _lockedTarget = -1;
                _encounter.Remove(id);
                _wild.Remove(id);
                _bossUnitIds.Remove(id);
                if (_views.TryGetValue(id, out ICreatureView view))
                {
                    view.Dispose();
                    _views.Remove(id);
                    _viewDefs.Remove(id);
                    _viewRoles.Remove(id);
                }
            }

            _trial.InteriorUnits.Clear();
            _trial.EliteAffixPlates.Clear();
            _trial.VisitedRooms.Clear();
            _trial.Parked.Clear();
            _trial.DungeonTrainers.Clear();
            _trial.GuardUnit = -1;
            _trial.RegularBossUnitId = -1;
            _trial.Spawned = false;
        }

        private void EnterInterior()
        {
            if (_trial.InteriorRoot == null)
            {
                // Not under this transform: ScatterField treats every child of the run object as one of its roots.
                _trial.InteriorRoot = new GameObject("InteriorDungeon_" + _trial.Spec.Id);
                _trial.InteriorTerrain = _trial.InteriorRoot.AddComponent<PlanetTerrain>();
                var flat = new PlanetHeight(_setup.Seed, 0f, 1f, 1);
                _trial.InteriorTerrain.Configure(_rig.Config, flat, _rig.Character.transform, _trial.TerrainMaterial,
                    default, 0f, _trial.Walls.View, _trial.Walls.HeightM);
            }

            SetSurfaceShown(false);
            _trial.InteriorRoot.SetActive(true);
            if (_worldObjects != null)
            {
                _worldObjects.InsideDungeon = true;
            }

            if (_objectPhysics != null)
            {
                _objectPhysics.SpawnParent = _trial.InteriorRoot.transform;
            }

            _surface.Interior = _trial.Walls;
            _trial.Inside = true;
            SyncSilentCanopyState(immediate: false);
            // The interior shares the planet material. Keep this tint local to the room visit.
            if (_terrainMaterial != null && _trial.Spec.Id is "deep_sea" or "cave")
            {
                _terrainMaterial.SetVector(_trial.Spec.Id == "cave" ? CaveGlowId : ReefGlowId, _planetSeason switch
                {
                    Season.Spring => new Vector4(0.12f, 1f, 0.65f, 1f),
                    Season.Summer => new Vector4(0.08f, 0.76f, 1f, 1f),
                    Season.Autumn => new Vector4(1f, 0.48f, 0.26f, 1f),
                    Season.Winter => new Vector4(0.57f, 0.65f, 1f, 1f),
                    _ => new Vector4(0.15f, 0.93f, 0.91f, 1f),
                });
            }
            if (_terrainMaterial != null && _trial.Spec.Id is "laboratory" or "tower" or "space" or "temple" or "labyrinth")
            {
                var grid = _trial.Geometry.Dungeon;
                ConfigureRoomLight(_terrainMaterial, grid, PlanetFrame.FromUp(_trial.Geometry.Anchor));
            }

            SyncActiveTrialPropsToWorldObjects();
            EnterDungeonMood();
            if (_trial.ArenaSeal == null)
            {
                BuildTrialSeals(_trial.InteriorRoot.transform);
            }

            SyncTrialSeals();

            _trial.Suspended.Clear();
            foreach (EncounterUnit u in _encounter.Units)
            {
                if (u.Side == EncounterSide.Wild && !u.IsTrainerOwned && u.Fielded && !_trial.InteriorUnits.Contains(u.Id))
                {
                    _encounter.Remove(u.Id);
                    _trial.Suspended.Add(u.Id);
                }
            }

            if (!_trial.Spawned)
            {
                SpawnInterior();
            }
            else
            {
                foreach (int id in _trial.Parked)
                {
                    _encounter.Restore(id);
                }

                _trial.Parked.Clear();
            }

            MoveThroughTrialGate(_trial.Geometry.Arrival);
            RegisterActiveTrialDungeonSync();
            CaptureDungeonPreBattleCheckpoint(PreDungeonCheckpointId);
        }

        // REQ: combat-feel.md#地城氛圍, planet-world.md#進階地形地城 牆與頂的美術 — built on the first entry, under the
        // interior root so walls, ceiling and lamps hide with it on the way out. The interior floor is flat (altitude 0).
        // Mood and audio stay on the RunSession object so LateUpdate fades them cleanly after InteriorRoot deactivates;
        // switching between Mother Planet trials disables the previous trial's mood so only one overrides RenderSettings.
        private void EnterDungeonMood()
        {
            if (_dungeonMood != null && _dungeonMood != _trial.Mood)
            {
                _dungeonMood.SetInside(false);
                _dungeonMood.enabled = false;
            }

            if (_dungeonAudio != null && _dungeonAudio != _trial.Audio)
            {
                _dungeonAudio.enabled = false;
            }

            if (!_trial.InteriorDressed)
            {
                _trial.InteriorDressed = true;
                BuildDungeonDressing(_trial.InteriorRoot.transform, _ => 0f);
                _trial.Mood = gameObject.AddComponent<DungeonAtmosphere>();
                _trial.Mood.Configure(_rig.Camera, _rig.Sun, _rig.Character.transform, DungeonMood.For(_trial.Spec.Id));
                _trial.Audio = gameObject.AddComponent<DungeonAudioDirector>();
                _trial.Audio.Configure(_rig.Character.transform, _trial.Mood, _setup.SfxTable, AudioMixerPipeline.Instance);
                if (_setup.Services?.Settings != null)
                {
                    SystemSettingsApplier.ApplyAudioBuses(_setup.Services.Settings, dungeonAudio: _trial.Audio);
                }

                Mesh lamp = null;
                float lightHeight = 3f;
                Material[] mats = null;
                if (_trial.SealShader != null)
                {
                    lamp = DungeonDressing.BuildLamp(_trial.Spec.Id, out lightHeight);
                    _trial.Owned.Add(lamp);
                    mats = DressingMaterials(DungeonDressing.PaletteFor(_trial.Spec.Id, TrialCulture()));
                }

                _trial.Mood.BuildRoomLights(_trial.Geometry, _surface.GroundAltitude, _rig.Config, lamp, mats, lightHeight,
                    _trial.InteriorRoot.transform);
            }

            _dungeonMood = _trial.Mood;
            _dungeonAudio = _trial.Audio;
            if (_dungeonMood != null)
            {
                _dungeonMood.PowerOff = false;
                _dungeonMood.enabled = true;
                _dungeonMood.SetInside(true);
            }

            if (_dungeonAudio != null)
            {
                _dungeonAudio.enabled = true;
            }
        }

        private void BuildForestRoads(Transform parent, System.Func<float3, float> floor, Material[] materials)
        {
            RoomDungeonGeometry g = _trial.Geometry;
            var spans = new GameObject[g.Dungeon.Rooms.Count];
            _trial.VineSpans = spans;
            var deck = DungeonDressing.BuildForestCrossing(true, 0f, 0f);
            _trial.Owned.Add(deck);
            for (int room = 0; room < spans.Length; room++)
            {
                if (room == g.Dungeon.EntranceRoom) continue;
                float3 up = Encounter.RoomFeatureCenter(g, room);
                float3 east = math.normalize(math.cross(up, g.RoomCenter(room)));
                float3 north = math.normalize(math.cross(east, up));
                float altitude = floor(up);
                float3 at = _rig.Config.ToWorld(up, altitude);
                float Foot(float sign)
                {
                    float3 dir = _rig.Config.ToDirection(at + east * sign * 8f);
                    return math.dot(_rig.Config.ToWorld(dir, floor(dir)) - at, up);
                }
                Mesh roots = DungeonDressing.BuildForestCrossing(false, Foot(-1), Foot(1));
                _trial.Owned.Add(roots);
                GameObject Piece(Mesh mesh)
                {
                    var go = new GameObject(mesh.name);
                    go.transform.SetParent(parent, false);
                    go.transform.SetPositionAndRotation((Vector3)at, Quaternion.LookRotation((Vector3)north, (Vector3)up));
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    go.AddComponent<MeshRenderer>().sharedMaterials = materials;
                    go.AddComponent<MeshCollider>().sharedMesh = mesh;
                    return go;
                }
                Piece(roots);
                spans[room] = Piece(deck);
            }
        }

        private void SyncOptics()
        {
            var t = _encounter.Optics;
            var pieces = _trial.Optics;
            if (t == null)
            {
                if (_trial.ActiveOptics != null)
                    foreach (var piece in pieces) piece.gameObject.SetActive(false);
                _trial.ActiveOptics = null;
                return;
            }
            var c = t.Controls;
            void Position(int i, float3 up, float angle = 0)
            {
                float3 east = math.normalizesafe(c.mirror - c.source);
                float3 forward = math.normalize(math.cross(east, up));
                pieces[i].SetPositionAndRotation(_rig.Config.ToWorld(up, _surface.GroundAltitude(up)),
                    Quaternion.LookRotation(forward, up) * Quaternion.Euler(0, angle, 0));
                pieces[i].gameObject.SetActive(true);
            }
            if (_trial.ActiveOptics != t)
            {
                _trial.ActiveOptics = t;
                Position(4, t.Receiver);
            }
            Position(0, c.source, t.Powered ? 0 : 90);
            Position(1, c.mirror, t.FacingReceiver ? -45 : 45);
            Position(2, c.pillar);
            if (c.cover is float3 cover) Position(3, cover);
            else pieces[3].gameObject.SetActive(false);
        }

        private void BuildRoomSources(Transform parent, System.Func<float3, float> floor, Material[] materials)
        {
            var g = _trial.Geometry;
            var kits = new Dictionary<Encounter.RoomSource, (Mesh mesh, Material[] mats)>();
            for (int room = 0; room < g.Dungeon.Rooms.Count; room++)
            {
                var source = Encounter.SourceFor(g.Dungeon, room);
                if (source == Encounter.RoomSource.None) continue;
                if (!kits.TryGetValue(source, out var kit))
                {
                    kit.mesh = DungeonDressing.BuildRoomSource(source);
                    kit.mats = source == Encounter.RoomSource.Aquifer
                        ? DressingMaterials(new DungeonDressing.Palette(0x374957, 0x448BAB, 0x75EAFF, 1.6f))
                        : materials;
                    kits.Add(source, kit);
                    _trial.Owned.Add(kit.mesh);
                }
                float3 up = Encounter.RoomFeatureCenter(g, room);
                var go = new GameObject(kit.mesh.name);
                go.transform.SetParent(parent, false);
                go.transform.SetPositionAndRotation((Vector3)_rig.Config.ToWorld(up, floor(up)),
                    Quaternion.LookRotation((Vector3)PlanetFrame.FromUp(up).North, (Vector3)up));
                go.AddComponent<MeshFilter>().sharedMesh = kit.mesh;
                go.AddComponent<MeshRenderer>().sharedMaterials = kit.mats;
            }
        }

        private void BuildDungeonDressing(Transform parent, System.Func<float3, float> floor)
        {
            if (_trial.SealShader == null)
            {
                return;
            }

            string id = _trial.Spec.Id;
            DungeonCulture culture = TrialCulture();
            Material[] mats = DressingMaterials(DungeonDressing.PaletteFor(id, culture));
            float3 anchor = _trial.Geometry.Anchor;
            float3 origin = _rig.Config.ToWorld(anchor, floor(anchor));
            bool usedWallKit = DungeonDressing.TryInstantiateWallKit(_trial.Geometry, id, _rig.Config, floor, parent,
                _setup.AssetOverrides, _trial.Owned);
            if (usedWallKit)
            {
                _trial.DressingMeshes++;
            }

            foreach (Mesh mesh in DungeonDressing.BuildWalls(_trial.Geometry, id, culture, _rig.Config, floor, origin,
                includeWallRuns: !usedWallKit))
            {
                _trial.Owned.Add(mesh);
                var go = new GameObject("DungeonWalls");
                go.transform.SetParent(parent, false);
                go.transform.SetPositionAndRotation((Vector3)origin, Quaternion.identity);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterials = mats;
                _trial.DressingMeshes++;
            }

            if (id == "temple")
            {
                string[] parts = { "Lens", "Mirror", "Pillar", "Cover", "Receiver" };
                _trial.Optics = new Transform[parts.Length];
                for (int i = 0; i < parts.Length; i++)
                {
                    var mesh = DungeonDressing.BuildOptic(parts[i]);
                    _trial.Owned.Add(mesh);
                    var go = new GameObject(parts[i]);
                    go.SetActive(false);
                    go.transform.SetParent(parent, false);
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    go.AddComponent<MeshRenderer>().sharedMaterials = mats;
                    _trial.Optics[i] = go.transform;
                }
            }
            if (id == "rainforest") BuildForestRoads(parent, floor, mats);
            if (id is "cave" or "deep_sea") BuildRoomSources(parent, floor, mats);
            BuildTrialPropViews(parent, floor, mats);
        }

        // REQ: planet-world.md#地城文化 (牆腳物件可破壞) — the wall-foot props are rule-layer destructibles from the start
        // (ids fixed by the plan), drawn when the dressing is built. Interior props stand on the flat floor (altitude 0);
        // surface-maze props on the terrain, clear of the wall ridge.
        private void AttachTrialProps()
        {
            _trial.Props = DungeonDressing.PlanProps(_trial.Geometry, _trial.Spec.Id, TrialCulture(), ObjectKitTable.Shared);
            _trial.TreasurePropIds.Clear();
            List<DungeonProp> chests = DungeonDressing.PlanTreasureChests(_trial.Geometry);
            for (int c = 0; c < chests.Count; c++)
            {
                _trial.TreasurePropIds.Add(WorldObjects.DungeonPropIdBase + _trial.Props.Count);
                _trial.Props.Add(chests[c]);
            }

            _trial.PropRoots = new GameObject[_trial.Props.Count];
            if (_worldObjects == null)
            {
                return;
            }

            bool interior = !_trial.Maze;
            var bodies = new List<WorldObjects.PropBody>(_trial.Props.Count);
            foreach (DungeonProp p in _trial.Props)
            {
                float3 dir = _trial.Geometry.LocalToDirection(p.Local);
                bodies.Add(new WorldObjects.PropBody(dir, interior ? 0f : _surface.GroundAltitude(dir), p.RadiusM, p.HeightM,
                    p.Substance, p.VolumeL, interior, p.NameKey));
            }

            _trial.PropBodies = bodies;
            SyncActiveTrialPropsToWorldObjects();
        }

        private void SyncActiveTrialPropsToWorldObjects()
        {
            if (_worldObjects == null || _trial?.PropBodies == null)
            {
                return;
            }

            _worldObjects.AttachDungeonProps(_trial.PropBodies);
        }

        private void BuildTrialPropViews(Transform parent, System.Func<float3, float> floor, Material[] mats)
        {
            Mesh rubble = null;
            Mesh chest = null;
            // Objects share ObjectMeshes' two scenery materials; the toon fallback (no props shader) draws only rubble.
            Material[] objectMats = _trial.SealShaderIsProps ? ObjectMeshes.CreateMaterials(_trial.SealShader) : null;
            if (objectMats != null) _trial.Owned.AddRange(objectMats);
            for (int i = 0; i < _trial.Props.Count; i++)
            {
                if (_worldObjects != null && _worldObjects.IsPropDestroyed(i))
                {
                    continue;
                }

                DungeonProp p = _trial.Props[i];
                if (p.Kind == DungeonPropKind.Rubble && rubble == null)
                {
                    rubble = DungeonDressing.BuildRubble();
                    _trial.Owned.Add(rubble);
                }
                else if (p.Kind == DungeonPropKind.TreasureChest && chest == null)
                {
                    chest = DungeonDressing.BuildTreasureChest();
                    _trial.Owned.Add(chest);
                }

                GameObject go = DungeonDressing.BuildPropView(p, _trial.Geometry, _rig.Config, floor, parent, rubble, mats,
                    ObjectKitTable.Shared, objectMats, _trial.Owned, chest);
                _trial.PropRoots[i] = go;
            }
        }

        private GameObject TrialPropRoot(long id)
        {
            long i = id - WorldObjects.DungeonPropIdBase;
            return _trial?.PropRoots != null && i >= 0 && i < _trial.PropRoots.Length ? _trial.PropRoots[(int)i] : null;
        }

        // REQ: planet-world.md#進階地形地城 (地城文化) — drawn from the planet's building culture, so every client agrees.
        private DungeonCulture TrialCulture() =>
            DungeonCulture.For(ArchitectureMeshes.PlanetStyleFor(_setup.PlanetType.Id, _setup.Seed), _trial.Spec.Id, _setup.Seed);

        // Body, trim and glow, in DungeonDressing sub-mesh order. The toon fallback (no props shader) cannot self-glow.
        private Material[] DressingMaterials(in DungeonDressing.Palette pal)
        {
            Shader shader = _trial.SealShader;
            bool props = _trial.SealShaderIsProps;
            var mats = new Material[DungeonDressing.SubCount];
            mats[DungeonDressing.BodySub] = props ? PlanetLook.SceneryMaterial(shader, pal.Body, Color.white, 0f, 0f, 0f, 0f)
                : PlanetLook.CreatureMaterial(shader, pal.Body, 0f);
            mats[DungeonDressing.TrimSub] = props ? PlanetLook.SceneryMaterial(shader, pal.Trim, Color.white, 0f, 0f, 0f, 0f)
                : PlanetLook.CreatureMaterial(shader, pal.Trim, 0f);
            mats[DungeonDressing.GlowSub] = props
                ? PlanetLook.SceneryMaterial(shader, pal.Glow, Color.white, 0f, 0f, 0f, pal.GlowStrength)
                : PlanetLook.CreatureMaterial(shader, pal.Glow, 0f);
            foreach (Material m in mats)
            {
                _trial.Owned.Add(m);
            }

            return mats;
        }

        private void ExitInterior()
        {
            _trial.Parked.Clear();
            foreach (int id in _trial.InteriorUnits)
            {
                if (_encounter.Units[id].Fielded)
                {
                    _encounter.Remove(id);
                    _trial.Parked.Add(id);
                }
            }

            foreach (int id in _trial.Suspended)
            {
                if (!_wild[id].Gone && !_encounter.Units[id].Fielded)
                {
                    _encounter.Restore(id);
                }
            }

            _trial.Suspended.Clear();
            _surface.ClosedPassage = null;
            _surface.Interior = null;
            _trial.Inside = false;
            SyncSilentCanopyState(immediate: false);
            if (_terrainMaterial != null && _trial.Spec.Id is "deep_sea" or "cave")
                _terrainMaterial.SetVector(_trial.Spec.Id == "cave" ? CaveGlowId : ReefGlowId, Vector4.zero);
            if (_terrainMaterial != null && _trial.Spec.Id is "laboratory" or "tower" or "space" or "temple" or "labyrinth")
                _terrainMaterial.SetVector(RoomLightId(_trial.Spec.Id), Vector4.zero);
            TryEmitCheckpoint(SaveCheckpointKind.OverworldAuto);
            if (_worldObjects != null)
            {
                _worldObjects.InsideDungeon = false;
            }

            if (_objectPhysics != null)
            {
                _objectPhysics.SpawnParent = null;
            }

            _dungeonMood?.SetInside(false);
            _trial.InteriorRoot.SetActive(false);
            SetSurfaceShown(true);
            MoveThroughTrialGate(_trial.ReturnDir);
        }

        private void SetSurfaceShown(bool shown)
        {
            if (!shown)
            {
                _trial.HiddenRoots.Clear();
                _trial.DisabledBehaviours.Clear();
                Hide(_rig.Terrain.gameObject);
                foreach (Transform child in transform)
                {
                    Hide(child.gameObject);
                }

                WaterSurface water = GetComponent<WaterSurface>();
                if (water != null)
                {
                    Hide(water.Root);
                }

                // Streamers would keep spawning surface roots (grass, scatter, far silhouettes) around the player.
                Disable(GetComponent<GrassField>());
                Disable(GetComponent<ScatterField>());
                Disable(GetComponent<FarScenery>());
                return;
            }

            foreach (GameObject go in _trial.HiddenRoots)
            {
                if (go != null)
                {
                    go.SetActive(true);
                }
            }

            foreach (Behaviour b in _trial.DisabledBehaviours)
            {
                if (b != null)
                {
                    b.enabled = true;
                }
            }

            _trial.HiddenRoots.Clear();
            _trial.DisabledBehaviours.Clear();
        }

        private void Hide(GameObject go)
        {
            if (go != null && go.activeSelf)
            {
                go.SetActive(false);
                _trial.HiddenRoots.Add(go);
            }
        }

        private void Disable(Behaviour b)
        {
            if (b != null && b.enabled)
            {
                b.enabled = false;
                _trial.DisabledBehaviours.Add(b);
            }
        }

        // Teleports the character (held kinematic until the ground under it has colliders) and brings the fielded
        // party along, so nobody is left on the other sphere.
        private void MoveThroughTrialGate(float3 dir)
        {
            if (_interactTarget >= 0)
            {
                CloseInteract();
            }

            Vector3 at = _rig.Config.ToWorld(dir, _surface.GroundAltitude(dir) + 0.3f);
            // Teleport first: it zeroes the velocity, which a kinematic body would reject with a warning.
            _rig.Character.Teleport(at);
            // The motor writes velocity every FixedUpdate, which a kinematic body rejects: pause it with the body.
            _rig.Character.enabled = false;
            _rig.Character.GetComponent<Rigidbody>().isKinematic = true;
            _trial.TransitDir = dir;
            _trial.TransitPending = true;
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

            SyncTrialMaster();
        }

        private void SpawnInterior()
        {
            _trial.Spawned = true;
            CreatureStage maxStage = _setup.IsLobbyPlanet ? _trial.Plan.Stage : _setup.BossStage;
            var candidates = new List<CreatureDef>();
            foreach (CreatureDef c in _wildPool)
            {
                if (c.Stage <= maxStage && RunPlanner.MainElement(c) == _trial.Spec.Element)
                {
                    candidates.Add(c);
                }
            }

            // As the trainer planner does: an element missing from the pool falls back to the whole pool.
            if (candidates.Count == 0)
            {
                foreach (CreatureDef c in _wildPool)
                {
                    if (c.Stage <= maxStage)
                    {
                        candidates.Add(c);
                    }
                }
            }

            candidates.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            if (candidates.Count == 0)
            {
                return;
            }

            var rng = new Pcg32(_setup.Seed, TrialSpawnStream + (ulong)_trial.Spec.Element);
            RoomDungeon dungeon = _trial.Geometry.Dungeon;
            string habitat = _habitatAt(_trial.Geometry.Anchor);
            ulong key = TrialIndividualKeyBase;
            for (int r = 0; r < dungeon.Rooms.Count; r++)
            {
                DungeonRoomRole role = dungeon.Rooms[r].Role;
                int count = role == DungeonRoomRole.Normal ? 2 :
                    role == DungeonRoomRole.Elite || role == DungeonRoomRole.Guard || role == DungeonRoomRole.Treasure ? 1 : 0;
                SpawnRole spawnRole = role == DungeonRoomRole.Normal ? SpawnRole.Normal : SpawnRole.Elite;
                for (int k = 0; k < count; k++)
                {
                    CreatureDef def = candidates[(int)rng.NextUInt((uint)candidates.Count)];
                    float3 at = _trial.Geometry.SpawnPoint(r, k + 1);
                    int level = _progression.WildLevel(D0Difficulty, _trial.Tier, spawnRole);
                    WildIndividual ind = WildIndividual.Draw(def, habitat, WildIndividual.KeyFor(_setup.Seed, key++));
                    EncounterUnit u = spawnRole == SpawnRole.Elite
                        ? _encounter.AddElite(def, null, at, level, ind)
                        : _encounter.AddWild(def, null, at, level, ind);
                    _wild[u.Id] = new WildInfo { Spawn = -1, TreasureRegion = _trial.Region, Level = level };
                    _trial.InteriorUnits.Add(u.Id);
                    CreateView(u, spawnRole);
                    IReadOnlyList<string> affixes = dungeon.Rooms[r].Affixes;
                    if (spawnRole == SpawnRole.Elite && affixes.Count > 0)
                    {
                        _encounter.ApplyDungeonAffixes(u.Id, affixes);
                        if (DungeonAffixEffects.HasBounty(affixes))
                        {
                            _trial.BountyUnits.Add(u.Id);
                        }

                        var plate = new System.Text.StringBuilder();
                        for (int a = 0; a < affixes.Count; a++)
                        {
                            plate.Append(a == 0 ? string.Empty : " · ").Append(_copy.AffixName(affixes[a]));
                        }

                        _trial.EliteAffixPlates[u.Id] = plate.ToString();
                    }

                    if (role == DungeonRoomRole.Guard)
                    {
                        _trial.GuardUnit = u.Id;
                    }
                }
            }

            // REQ: 地城內也有對應星球數量的戰鬥家 (Asteroid 3 / Moon 4 / Planet 5 / Supergiant 6).
            int dungeonTrainerCount = TrainerPlanner.TargetCountForRadius(_rig.Config.Radius);
            var trainerRooms = new List<int>();
            for (int r = 0; r < dungeon.Rooms.Count; r++)
            {
                DungeonRoomRole role = dungeon.Rooms[r].Role;
                if (role != DungeonRoomRole.Entrance && role != DungeonRoomRole.Boss)
                {
                    trainerRooms.Add(r);
                }
            }
            if (trainerRooms.Count == 0)
            {
                trainerRooms.Add(0);
            }
            int teamSize = CurrentPlanetSize() == PlanetSize.Asteroid ? 1
                : CurrentPlanetSize() == PlanetSize.Moon ? 2 : 3;
            int trainerLevel = _progression.WildLevel(D0Difficulty, _trial.Tier, SpawnRole.Normal);
            IReadOnlyList<TrainerProfessionSpec> profs = TrainerPlanner.AllProfessions;
            for (int t = 0; t < dungeonTrainerCount; t++)
            {
                int roomIdx = trainerRooms[t % trainerRooms.Count];
                var entry = new DungeonTrainerEntry
                {
                    Room = roomIdx,
                    Direction = _trial.Geometry.SpawnPoint(roomIdx, 0),
                    ProfessionId = profs[t % profs.Count].Id,
                    Level = trainerLevel,
                };
                for (int m = 0; m < teamSize; m++)
                {
                    entry.Team.Add(candidates[(int)rng.NextUInt((uint)candidates.Count)]);
                }
                _trial.DungeonTrainers.Add(entry);
            }
        }

        private bool TryStartDungeonTrainer(int index)
        {
            if (_trial == null || index < 0 || index >= _trial.DungeonTrainers.Count) return false;
            DungeonTrainerEntry dt = _trial.DungeonTrainers[index];
            if (dt.Defeated || dt.Team.Count == 0) return false;
            int encTrainerId = _encounter.RegisterTrainer();
            _activeTrainerUnitIds.Clear();
            PlanetSize size = CurrentPlanetSize();
            for (int m = 0; m < dt.Team.Count; m++)
            {
                CreatureDef def = dt.Team[m];
                float3 spawnDir = BesidePlayer(dt.Direction, m + 1);
                EnemyDeploymentLoadout loadout = BuildEnemyLoadout(
                    def, (ulong)(index * 16 + m + 500), size, ComputerAiTier.GeneralPlayer);
                EncounterUnit u = _encounter.AddTrainerCreature(def, loadout.PartnerMoves, loadout.PartnerTraits,
                    spawnDir, dt.Level, encTrainerId, m);
                ApplyEnemyLoadout(u, loadout, isStoryBoss: false);
                _activeTrainerUnitIds.Add(u.Id);
                CreateView(u, SpawnRole.Normal);
            }

            if (!_encounter.StartTrainerBattle(encTrainerId))
            {
                CleanupActiveTrainerUnits();
                return false;
            }

            _trial.ActiveDungeonTrainerIndex = index;
            _activeEncounterTrainerId = encTrainerId;
            if (!_team.InCombat) BeginCombat();
            RecordAppearances();
            string profName = _copy.Ui("ui.trainer.prof." + dt.ProfessionId);
            Toast(_copy.Ui("ui.trainer.challenge").Replace("{trainer}", profName));
            return true;
        }

        private bool ResolveDungeonTrainerBattleEnd(bool won, int trainerUnitCount)
        {
            if (_trial == null || _trial.ActiveDungeonTrainerIndex < 0) return false;
            int idx = _trial.ActiveDungeonTrainerIndex;
            _trial.ActiveDungeonTrainerIndex = -1;
            DungeonTrainerEntry dt = _trial.DungeonTrainers[idx];
            _outcome.RecordTrainerBattle(dt.ProfessionId);
            string profName = _copy.Ui("ui.trainer.prof." + dt.ProfessionId);
            if (won)
            {
                _characterAnimDriver?.TriggerVictory();
                dt.Defeated = true;
                _outcome.GoldEarned += ShopAndRepairRules.TrainerVictoryGoldReward(trainerUnitCount);
                RestoreTrialParty();
                RefillField(PlayerPosition());
                Toast(_copy.Ui("ui.trainer.victory").Replace("{trainer}", profName));
                return true;
            }

            Toast(_copy.Ui("ui.trainer.defeat").Replace("{trainer}", profName));
            _characterAnimDriver?.TriggerDefeated();
            _trial.MasterStride?.SetPoseMode(NpcPoseMode.Idle);
            _trial.MasterStride?.TriggerAction(NpcAction.Victory);
            if (_trial.Maze) MoveThroughTrialGate(_trial.ReturnDir);
            else ExitInterior();
            return true;
        }

        private void StartTrialFinal()
        {
            TryEmitCheckpoint(SaveCheckpointKind.RandomPreDungeonBoss);
            CaptureDungeonPreBattleCheckpoint(PreBossCheckpointId);
            float3 player = PlayerPosition();
            RefillField(player);

            if (_trial.Progress.Mode == DungeonBossMode.RegularDungeonBoss)
            {
                if (_trial.RegularBossUnitId < 0)
                {
                    TerrainTrialPlan plan = _trial.Plan;
                    RoomDungeonGeometry g = _trial.Geometry;
                    int bossRoom = g.Dungeon.BossRoom;
                    CreatureDef bossDef = FindForm(_wildPool, plan.BossCreatureId);
                    WildIndividual bossInd = WildIndividual.Draw(bossDef, _habitatAt(g.Anchor),
                        WildIndividual.KeyFor(_setup.Seed, TrialIndividualKeyBase - 1));
                    int first = _trial.Maze ? 1 : 0;
                    PlanetSize trialSize = _setup.IsLobbyPlanet ? _trial.Spec.MinSize : CurrentPlanetSize();
                    EnemyDeploymentLoadout bossLoadout = BuildEnemyLoadout(
                        bossDef, (ulong)(TrialIndividualKeyBase + 1), trialSize, ComputerAiTier.BossMythic);
                    EncounterUnit bossUnit = _encounter.AddBoss(bossDef, bossLoadout.PartnerMoves, bossLoadout.PartnerTraits,
                        g.SpawnPoint(bossRoom, first), plan.Level, bossInd);
                    ApplyEnemyLoadout(bossUnit, bossLoadout, isStoryBoss: false);
                    if (plan.BossOverloads)
                    {
                        _overloadUnlocked.Add(bossUnit.Id);
                    }

                    int groupId = 100 + (int)_trial.Spec.Element;
                    _wild[bossUnit.Id] = new WildInfo
                    {
                        Spawn = -1,
                        TreasureRegion = _trial.Region,
                        Level = plan.Level,
                        IsBoss = true,
                        BossGroupId = groupId,
                        BossTierSize = trialSize,
                        IsDungeonBoss = true,
                        DungeonElement = _trial.Spec.Element,
                        DungeonBossStage = plan.Stage,
                    };
                    _bossUnitIds.Add(bossUnit.Id);
                    _trial.InteriorUnits.Add(bossUnit.Id);
                    _trial.RegularBossUnitId = bossUnit.Id;
                    CreateView(bossUnit, SpawnRole.Boss);
                }

                _trial.Progress.OnArenaReached();
                if (_trial.RegularBossUnitId >= 0 && _trial.RegularBossUnitId < _encounter.Units.Count)
                {
                    StartCoopDungeonBossAuthority(_encounter.Units[_trial.RegularBossUnitId]);
                }
                RecordAppearances();
                Toast($"{TrialTerrainName} · 一般地城 BOSS「{_copy.Name(_trial.Plan.BossCreatureId)}」出現！");
                return;
            }

            if (_trial.PendingTrainerId < 0)
            {
                // Built once per attempt: a refused start (below) retries with the same idle trainer on a later tick.
                TerrainTrialPlan plan = _trial.Plan;
                RoomDungeonGeometry g = _trial.Geometry;
                int boss = g.Dungeon.BossRoom;
                int tid = _encounter.RegisterTrainer();
                CreatureDef bossDef = FindForm(_wildPool, plan.BossCreatureId);
                WildIndividual bossInd = WildIndividual.Draw(bossDef, _habitatAt(g.Anchor),
                    WildIndividual.KeyFor(_setup.Seed, TrialIndividualKeyBase - 1));
                int first = _trial.Maze ? 1 : 0;
                PlanetSize trialSize = _setup.IsLobbyPlanet ? _trial.Spec.MinSize : CurrentPlanetSize();
                EnemyDeploymentLoadout bossLoadout = BuildEnemyLoadout(
                    bossDef, (ulong)(TrialIndividualKeyBase + 1), trialSize, ComputerAiTier.BossMythic);
                EncounterUnit bossUnit = _encounter.AddTrialBoss(bossDef, bossLoadout.PartnerMoves, bossLoadout.PartnerTraits,
                    g.SpawnPoint(boss, first), plan.Level, bossInd, tid, plan.BossOverloads);
                ApplyEnemyLoadout(bossUnit, bossLoadout, isStoryBoss: true);
                _trial.FinalUnits.Add(bossUnit.Id);
                CreateView(bossUnit, SpawnRole.Boss);
                for (int m = 0; m < plan.MasterTeam.Count; m++)
                {
                    TrainerTeamMember member = plan.MasterTeam[m];
                    CreatureDef memberDef = FindForm(_wildPool, member.CreatureId);
                    EnemyDeploymentLoadout memberLoadout = BuildEnemyLoadout(
                        memberDef, TrialIndividualKeyBase + (ulong)m + 10UL, trialSize, ComputerAiTier.StoryPlayer);
                    EncounterUnit u = _encounter.AddTrainerCreature(memberDef, memberLoadout.PartnerMoves, memberLoadout.PartnerTraits,
                        g.SpawnPoint(boss, first + m + 1), member.Level, tid, m);
                    _encounter.SetUnitAiProfile(u.Id, ComputerAiTier.StoryPlayer, ComputerAiPersonality.Standard);
                    ApplyEnemyLoadout(u, memberLoadout, isStoryBoss: false);
                    _trial.FinalUnits.Add(u.Id);
                    CreateView(u, SpawnRole.Normal);
                }

                _trial.PendingTrainerId = tid;
            }

            // Refused while a dungeon wild is still engaged: the units wait off-field and the next tick tries again.
            if (!_encounter.StartTrainerBattle(_trial.PendingTrainerId))
            {
                return;
            }

            _trial.Progress.OnArenaReached();
            _trial.TrainerId = _trial.PendingTrainerId;
            _trial.PendingTrainerId = -1;
            foreach (int id in _trial.FinalUnits)
            {
                if (id >= 0 && id < _encounter.Units.Count && _encounter.Units[id].IsTrialBoss)
                {
                    StartCoopDungeonBossAuthority(_encounter.Units[id]);
                    break;
                }
            }
            if (!_team.InCombat)
            {
                BeginCombat();
            }

            RecordAppearances();
            Toast(TrialLine("ui.trial.final"));
        }

        // Settles the final battle before CheckEnd's party-wipe rule: a trial loss sends the party back to the entrance
        // instead of ending the run (trainer-battles.md#地形試煉 落敗). Returns true when it settled this tick.
        private bool CheckTrialEnd()
        {
            if (_trial == null || _trial.TrainerId < 0)
            {
                return false;
            }

            TrainerBattleState state = _encounter.TrainerState(_trial.TrainerId);
            bool poolAlive = false;
            foreach (int id in _team.Pool)
            {
                poolAlive |= !_encounter.Units[id].Combatant.IsFainted;
            }

            if (state == TrainerBattleState.Active && poolAlive)
            {
                return false;
            }

            bool won = state == TrainerBattleState.Defeated;
            TrialVictory? victory = _trial.Progress.OnFinalBattleEnded(won, _trial.BadgeHeld);
            _trial.TrainerId = -1;
            foreach (int id in _trial.FinalUnits)
            {
                if (_lockedTarget == id)
                {
                    _lockedTarget = -1;
                }

                _encounter.Remove(id);
                if (_views.TryGetValue(id, out ICreatureView view))
                {
                    view.Dispose();
                    _views.Remove(id);
                    _viewDefs.Remove(id);
                    _viewRoles.Remove(id);
                }
            }

            _trial.FinalUnits.Clear();
            RestoreTrialParty();
            if (victory.HasValue)
            {
                _characterAnimDriver?.TriggerVictory();
                _trial.MasterStride?.SetPoseMode(NpcPoseMode.Defeated);
                _trial.MasterStride?.TriggerAction(NpcAction.Defeat);
                TrialVictory v = victory.Value;
                _outcome.Codex.Record(CodexEvent.CharacterQuest, _trial.Spec.TrialMasterId);
                if (v.FirstWin)
                {
                    _outcome.CompletedTrials.Add(v.BadgeTerrainId);
                    _trial.BadgeHeld = true;
                    RecordTrialStoryFlags(v.BadgeTerrainId);
                    InvalidateNavigationCache();
                }

                NotifyDungeonSwitchState(BossClearedSwitchId, true, true);
                Toast(TrialLine(v.FirstWin ? "ui.trial.victory_first" : "ui.trial.victory"));
                CaptureTrialBoss();
                RefillField(PlayerPosition());
                return true;
            }

            _characterAnimDriver?.TriggerDefeated();
            _trial.MasterStride?.SetPoseMode(NpcPoseMode.Idle);
            _trial.MasterStride?.TriggerAction(NpcAction.Victory);
            if (_dungeonSyncHost != null && _trial != null)
            {
                RestoreDungeonPreBattleCheckpoint(PreBossCheckpointId);
                if (_dungeonSyncHost.TryGetSnapshot(_trial.Spec.Id, DungeonSyncRoomId, out _) &&
                    _trial.Progress.Step < TrialStep.GuardDefeated)
                {
                    RestoreDungeonPreBattleCheckpoint(PreDungeonCheckpointId);
                }
            }
            if (_trial.Maze)
            {
                MoveThroughTrialGate(_trial.ReturnDir);
            }
            else
            {
                ExitInterior();
            }

            Toast(TrialLine("ui.trial.defeat"));
            return true;
        }

        // REQ: trainer-battles.md#地形試煉 — winning lets the player capture the dungeon boss with certainty. Done at once
        // (no vessel throw) because the trainer-owned boss never becomes a capturable wild.
        private void CaptureTrialBoss()
        {
            if (!_trial.Progress.TryCaptureBoss())
            {
                return;
            }

            _dungeonBossDefeated = true;

            TerrainTrialPlan plan = _trial.Plan;
            CreatureDef bossDef = FindForm(_wildPool, plan.BossCreatureId);
            WildIndividual ind = WildIndividual.Draw(bossDef, _habitatAt(_trial.Geometry.Anchor),
                WildIndividual.KeyFor(_setup.Seed, TrialIndividualKeyBase - 1));
            PlanetSize trialSize = _setup.IsLobbyPlanet ? _trial.Spec.MinSize : CurrentPlanetSize();
            CreatureAffix rolledAffix = null;
            if (bossDef != null)
            {
                int affixTier = bossDef.IsMythic
                    ? CreatureAffixRules.MythicAffixTier
                    : CreatureAffixRules.BossTierFor(trialSize);
                ulong affixSeed = _setup.Seed ^ unchecked((TrialIndividualKeyBase + 7UL) * 0x9E3779B97F4A7C15UL);
                rolledAffix = CreatureAffixRules.RollForSpecies(bossDef, affixTier, affixSeed);
            }
            _outcome.Captured.Add((plan.BossCreatureId, _vessel, _progression.XpThreshold(plan.Level),
                ind != null ? ind.Niche.Id : null, ind != null ? ind.Habit : Habit.Tolerant, ind?.Diel, ind?.Look, rolledAffix));
            EncyclopediaCatalog.RecordOwned(_outcome.Codex, bossDef);
            _quest.OnCaptured();
            Toast(_copy.Ui("ui.trial.capture").Replace("{creature}", _copy.Name(plan.BossCreatureId)));
        }

        // REQ: trainer-battles.md#共用規則 — both sides fully recover after a trainer battle.
        private void RestoreTrialParty()
        {
            foreach (int id in _partyUnits)
            {
                Combatant c = _encounter.Units[id].Combatant;
                if (c.IsFainted)
                {
                    c.ReviveByPercent(100, _nowMs);
                }
                else
                {
                    c.HealByPercent(100, _nowMs);
                }
            }

            if (!_vitals.IsDowned)
            {
                _vitals.Heal(_vitals.MaxHp, _nowMs);
                _characterAnimDriver?.SetDowned(false);
                _characterAnimDriver?.TriggerGetUp();
            }
        }

        // Indoors only the dungeon's own creatures are drawn; on the surface the parked dungeon creatures are not.
        private bool IsHiddenByTrial(EncounterUnit u)
        {
            if (_trial == null || _trial.Maze || u.Side != EncounterSide.Wild)
            {
                return false;
            }

            bool dungeon = _trial.InteriorUnits.Contains(u.Id) || _trial.FinalUnits.Contains(u.Id);
            return _trial.Inside ? !dungeon : dungeon;
        }

        private void SyncTrialMaster()
        {
            if (_trial?.MasterRoot == null)
            {
                return;
            }

            float3 dir;
            float3 facing;
            bool leading = _trial.Inside || (_trial.Maze && _trial.Progress.WaivesImmunity &&
                                             _trial.Geometry.Contains(_rig.Config.ToDirection(PlayerPosition()), 0f));
            if (leading)
            {
                // REQ: trainer-battles.md#地形試煉 — inside, the master follows the player without fighting.
                float3 player = PlayerPosition();
                float3 up = _rig.Config.ToDirection(player);
                PlanetFrame f = PlanetFrame.FromUp(up);
                float3 back = SphericalTangent(up, -(float3)_rig.Character.transform.forward, f.North);
                float clearanceM = PopulacePlanner.BodyRadiusM + 0.2f;
                dir = math.normalize(up * _rig.Config.Radius + back * 2.5f + f.East * 1.2f);
                if (_surface != null && (_surface.IsBlocked(dir, clearanceM) || _surface.IsSea(dir)))
                {
                    for (int a = 0; a < 8; a++)
                    {
                        float ang = a * (math.PI * 0.25f);
                        float3 side = back * math.cos(ang) + f.East * math.sin(ang);
                        float3 cand = math.normalize(up * _rig.Config.Radius + side * 2.5f);
                        if (!_surface.IsBlocked(cand, clearanceM) && !_surface.IsSea(cand))
                        {
                            dir = cand;
                            break;
                        }
                    }
                }

                facing = -back;
            }
            else
            {
                dir = _trial.MasterDir;
                facing = _trial.MasterFacing;
            }

            float3 world = _rig.Config.ToWorld(dir, _surface.GroundAltitude(dir) - 0.03f);
            float3 tangent = SphericalTangent(dir, facing, PlanetFrame.FromUp(dir).North);
            var newPos = new Vector3(world.x, world.y, world.z);
            float moved = _trial.HasLastMasterPos ? Vector3.Distance(_trial.LastMasterPos, newPos) : 0f;
            if (moved > 2f)
            {
                moved = 0f;
            }

            _trial.LastMasterPos = newPos;
            _trial.HasLastMasterPos = true;
            _trial.MasterRoot.transform.SetPositionAndRotation(newPos,
                Quaternion.LookRotation((Vector3)tangent, (Vector3)dir));
            if (_trial.MasterStride != null)
            {
                if (_trial.TrainerId >= 0)
                {
                    _trial.MasterStride.SetPoseMode(NpcPoseMode.Combat);
                }
                else if (_serviceOverlayOpen)
                {
                    _trial.MasterStride.SetPoseMode(NpcPoseMode.Talk);
                }
                else if (_trial.MasterStride.PoseMode != NpcPoseMode.Defeated)
                {
                    _trial.MasterStride.SetPoseMode(NpcPoseMode.Idle);
                }
                float masterDt = _serviceOverlayOpen ? Time.unscaledDeltaTime : Time.deltaTime;
                _trial.MasterStride.Tick(moved, masterDt, _trial.MasterRoot.activeInHierarchy);
            }
        }

        private float3 FindClearTrialGround(float3 preferredDir, float3 gateDir, float minRadiusM)
        {
            if (_surface == null)
            {
                return preferredDir;
            }

            float clearanceM = PopulacePlanner.BodyRadiusM + 0.25f;
            float radius = _rig.Config.Radius;
            bool IsClearDry(float3 d) =>
                !_surface.IsSea(d) && _surface.GroundAltitude(d) >= 0.2f && !_surface.IsBlocked(d, clearanceM) &&
                math.distance(d, gateDir) * radius >= minRadiusM;

            if (IsClearDry(preferredDir))
            {
                return preferredDir;
            }

            PlanetFrame frame = PlanetFrame.FromUp(preferredDir);
            for (float distM = 2f; distM <= 18f; distM += 2f)
            {
                int samples = 12;
                for (int i = 0; i < samples; i++)
                {
                    float a = i * (2f * math.PI / samples);
                    float3 cand = math.normalize(preferredDir * radius +
                        (frame.North * math.cos(a) + frame.East * math.sin(a)) * distM);
                    if (IsClearDry(cand))
                    {
                        return cand;
                    }
                }
            }

            return preferredDir;
        }

        private static float3 SphericalTangent(float3 up, float3 v, float3 fallback)
        {
            float3 t = v - up * math.dot(v, up);
            return math.lengthsq(t) > 1e-8f ? math.normalize(t) : fallback;
        }

        private void DisposeTrial()
        {
            if (_lobbyTrials.Count > 0)
            {
                for (int i = 0; i < _lobbyTrials.Count; i++)
                {
                    DisposeOneTrial(_lobbyTrials[i]);
                }

                _lobbyTrials.Clear();
                _trial = null;
                _dungeonMood = null;
                _dungeonAudio = null;
                return;
            }

            if (_trial != null)
            {
                DisposeOneTrial(_trial);
                _trial = null;
                _dungeonMood = null;
                _dungeonAudio = null;
            }
        }

        private static void DisposeOneTrial(TrialRun trial)
        {
            if (trial.Audio != null)
            {
                Destroy(trial.Audio);
                trial.Audio = null;
            }

            if (trial.Mood != null)
            {
                Destroy(trial.Mood);
                trial.Mood = null;
            }

            if (trial.InteriorRoot != null)
            {
                // Immediate so its OnDestroy completes the mesh jobs reading the wall buffers before they are freed.
                DestroyImmediate(trial.InteriorRoot);
            }

            if (!trial.WallsOwnedByRig)
            {
                trial.Walls?.Dispose();
            }

            if (trial.SealRoot != null)
            {
                Destroy(trial.SealRoot);
            }
            if (trial.MasterRoot != null)
            {
                Destroy(trial.MasterRoot);
            }

            foreach (Object o in trial.Owned)
            {
                if (o != null)
                {
                    Destroy(o);
                }
            }
        }
    }
}
