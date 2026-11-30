using System;
using System.Collections.Generic;
using Cosmimera.Capture;
using Cosmimera.Codex;
using Cosmimera.Combat;
using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Cosmimera.Creatures;
using Cosmimera.Crafting;
using Cosmimera.GameData;
using Cosmimera.Lobby;
using Cosmimera.Planet;
using Cosmimera.Player;
using Cosmimera.Save;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>What a finished run hands back to the lobby (Q-M4: only captures and earned XP persist).</summary>
    /// <remarks>Pre: none. Post: Captured and PartyExp non-null. Side effects: none.</remarks>
    public sealed class RunOutcome
    {
        /// <summary>Encyclopedia facts retained on victory, defeat or abandon.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: mutations change the outcome.</remarks>
        public CodexProgress Codex { get; } = new CodexProgress();

        /// <summary>Signature recipe ids known by the end of the run, departure knowledge included; kept on abandon like Codex.</summary>
        /// <remarks>REQ: docs/design/cuisine.md#6. Pre: none. Post: non-null; valid snake_case ids. Side effects: mutations change the outcome.</remarks>
        public readonly HashSet<string> DiscoveredRecipes = new HashSet<string>(StringComparer.Ordinal);
        /// <summary>Boss knocked out.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public bool Victory;

        /// <summary>Player left mid-run.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public bool Abandoned;

        /// <summary>Captured (species id, vessel, cumulative XP = T(encounter level), niche id, habit, diel, look) in capture order.</summary>
        /// <remarks>
        /// Pre: none. Post: non-null; exp &gt;= 0; diel null only when the form has no ecology; look null only without an
        ///       individual (a capture heals: only the cosmetic look is kept, planet-world.md#自然生物). Side effects: none.
        /// </remarks>
        public readonly List<(string speciesId, VesselKind vessel, int exp, string nicheId, Habit habit, DielActivity? diel,
            IndividualLook? look)> Captured = new List<(string, VesselKind, int, string, Habit, DielActivity?, IndividualLook?)>();

        /// <summary>Cumulative XP of each party slot when the run ended (same order as RunSetup.Party).</summary>
        /// <remarks>Pre: none. Post: one entry per party slot, each &gt;= its starting value and &lt;= MaxExp. Side effects: none.</remarks>
        public readonly List<int> PartyExp = new List<int>();

        /// <summary>Final cumulative XP for equipped reserve sub-partners, keyed by owned instance id.</summary>
        /// <remarks>Pre: populated by the run. Post: only departure sub-partners occur. Side effects: none.</remarks>
        public readonly Dictionary<int, int> PartnerExp = new Dictionary<int, int>();

        /// <summary>Cumulative player XP when the run ended (level-progression.md#玩家等級).</summary>
        /// <remarks>Pre: none. Post: &gt;= RunSetup.PlayerExp and &lt;= Progression.PlayerMaxExp. Side effects: none.</remarks>
        public int PlayerExp;

        /// <summary>Evolution materials dropped by wild knock-outs, in drop order (Q-C32 option B).</summary>
        /// <remarks>
        /// Pre: none. Post: non-null; at most one entry per spawn. Kept on victory, defeat and abandon alike, like
        ///      captures and XP (Q-M4: whatever the run earned comes back). Side effects: none.
        /// </remarks>
        public readonly List<MaterialStack> Materials = new List<MaterialStack>();

        /// <summary>Hatchery progress earned this run in ppm (walking, battles, boss; egg_hatch_boost already applied).</summary>
        /// <remarks>
        /// Pre: none. Post: &gt;= 0; applied to every incubating egg at settlement, kept on victory, defeat and abandon
        ///      like XP (Q-M4). Side effects: none.
        /// </remarks>
        public long EggProgressPpm;

        /// <summary>Final crafting stock including departure items; null for legacy outcomes.</summary>
        /// <remarks>Pre: non-null entries valid. Post: replaces departure stock at settlement. Side effects: none.</remarks>
        public IReadOnlyList<CraftStack> CraftStock;

        /// <summary>Final tagged copy looks matching <see cref="CraftStock"/>; null for legacy outcomes.</summary>
        /// <remarks>REQ: gear-looks.md#外觀與數值. Pre: consistent with CraftStock. Post: replaces lobby looks at settlement. Side effects: none.</remarks>
        public IReadOnlyList<ItemLookList> CraftLooks;

        /// <summary>Per-profession trainer battles completed during this run (dropped on abandon at settlement).</summary>
        /// <remarks>REQ: docs/design/trainer-battles.md#職業圖鑑. Pre: none. Post: valid snake_case keys and counts &gt;= 1. Side effects: none.</remarks>
        public readonly Dictionary<string, int> TrainerBattles = new Dictionary<string, int>(StringComparer.Ordinal);

        /// <summary>Terrain trial badges earned during this run (dropped on abandon at settlement).</summary>
        /// <remarks>Pre: none. Post: valid snake_case terrain trial ids. Side effects: none.</remarks>
        public readonly HashSet<string> CompletedTrials = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>True when the player triggered Migratory Return (候鳥歸途) to travel to Cradle Moon after settling.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public bool TravelToCradleMoon;

        /// <summary>True when the player triggered Migratory Return (候鳥歸途) to return to the Mother Planet after settling.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public bool TravelToLobbyPlanet;

        /// <summary>Gold earned during this run from trainer victories and quest milestones.</summary>
        /// <remarks>REQ: docs/design/crafting.md#製造擴充. Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int GoldEarned;

        /// <summary>Optional Star Rift chosen from the Main World to launch immediately after settlement.</summary>
        /// <remarks>REQ: docs/design/lobby-meta.md. Pre: none. Post: null unless departing via Star Rift. Side effects: none.</remarks>
        public StarRiftEntry? PendingStarRiftLaunch;

        /// <summary>Planet type definition corresponding to <see cref="PendingStarRiftLaunch"/>.</summary>
        /// <remarks>Pre: none. Post: non-null when PendingStarRiftLaunch is set. Side effects: none.</remarks>
        public PlanetTypeDef PendingStarRiftPlanetType;

        /// <summary>Main-world Star Rift refresh epoch active when this session ended.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int NewRiftRefreshEpoch;

        /// <summary>Records one completed battle (victory or defeat) against trainer profession <paramref name="professionId"/>.</summary>
        /// <remarks>Pre: professionId valid snake_case id. Post: TrainerBattles[professionId] incremented by 1. Side effects: mutates TrainerBattles.</remarks>
        public void RecordTrainerBattle(string professionId)
        {
            Contract.Requires(CraftInventory.ValidId(professionId), "professionId must be valid snake_case id");
            TrainerBattles.TryGetValue(professionId, out int count);
            TrainerBattles[professionId] = count + 1;
        }
    }

    /// <summary>Everything a run needs from the lobby.</summary>
    /// <remarks>Pre: all fields set. Post: none. Side effects: none.</remarks>
    public sealed class RunSetup
    {
        /// <summary>Departure knowledge; copied into the outcome, never mutated by the run.</summary>
        /// <remarks>Pre: null or a valid progress. Post: departure remains unchanged. Side effects: none.</remarks>
        public CodexProgress Codex;

        /// <summary>Departure signature recipe discoveries; copied into the outcome, never mutated by the run.</summary>
        /// <remarks>REQ: docs/design/cuisine.md#6. Pre: null or valid snake_case ids. Post: departure remains unchanged. Side effects: none.</remarks>
        public IReadOnlyList<string> DiscoveredRecipes;
        /// <summary>Planet type.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public PlanetTypeDef PlanetType;

        /// <summary>Planet seed.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public ulong Seed;

        /// <summary>Season override for captures and tests; null = the seed's own (Seasons.For).</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public Season? Season;

        /// <summary>Radius (m).</summary>
        /// <remarks>Pre: >= MoveGeometry.MinSupportedRadiusM. Post: none. Side effects: none.</remarks>
        public float Radius;

        /// <summary>Whether procedural landform stamps (TemplatePlanner.Build) shape the terrain; false = noise only.</summary>
        /// <remarks>
        /// Pre: none. Post: none. Side effects: none.
        /// Tests that pin a plan built with isLand == null turn this off so the session builds exactly that plan.
        /// </remarks>
        public bool Landforms = true;

        /// <summary>
        /// Whether the surface is an enclosed dungeon (DungeonPlanner): walls on region borders, gates, a locked boss room.
        /// Default false: general planet surfaces are open procedural terrain; only the 10 elemental advanced terrains are dungeons.
        /// </summary>
        /// <remarks>
        /// Pre: none. Post: none. Side effects: none.
        /// </remarks>
        public bool Dungeon = false;

        /// <summary>Run-wide weather-control cooldown loaded from balance.json.</summary>
        /// <remarks>Pre: greater than zero. Post: used for this run's controller. Side effects: none.</remarks>
        public int WeatherControlCooldownMs = WeatherField.OverrideHoldMs;

        /// <summary>Party forms in party order (≤ 6; the first 4 are the deploy pool, P2-06).</summary>
        /// <remarks>Pre: 1..6 entries. Post: none. Side effects: none.</remarks>
        public List<CreatureDef> Party;

        /// <summary>Persistent instance id of each party slot (XP rounding tie-break, level-progression.md).</summary>
        /// <remarks>Pre: same count as Party; unique, &gt;= 1. Post: none. Side effects: none.</remarks>
        public List<int> PartyIds;

        /// <summary>Cumulative XP of each party slot; its level scales the slot's stats for the whole run.</summary>
        /// <remarks>Pre: same count as Party; each &gt;= 0. Post: none. Side effects: none.</remarks>
        public List<int> PartyExp;

        /// <summary>Cumulative player XP at the start of the run.</summary>
        /// <remarks>Pre: 0..Progression.PlayerMaxExp. Post: none. Side effects: none.</remarks>
        public int PlayerExp;

        /// <summary>Boss stage drawn on the star card (BossDraw.Stage); decides planet size together with Radius.</summary>
        /// <remarks>Pre: Juvenile..Adult; the wild pool has a form of it. Post: none. Side effects: none.</remarks>
        public CreatureStage BossStage;

        /// <summary>Approved level curve and XP rewards (balance.json#progression).</summary>
        /// <remarks>Pre: non-null. Post: none. Side effects: none.</remarks>
        public Progression Progression;

        /// <summary>Approved evolution material drop rules (balance.json#materials).</summary>
        /// <remarks>Pre: non-null. Post: none. Side effects: none.</remarks>
        public MaterialDrops Materials;

        /// <summary>Destructible substances (Data/env-materials, P3-12); null = scene objects cannot be hit or block creatures.</summary>
        /// <remarks>
        /// Pre: when non-null, every scatter substance (ScatterBiomes.KindsFor) exists in it. Post: none. Side effects: none.
        /// Null exists for tests that pin creature movement recorded before trees and rocks blocked creatures.
        /// </remarks>
        public EnvMaterials EnvMaterials;

        /// <summary>Optional player character model prefab; null falls back to the placeholder capsule.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public GameObject CharacterModelPrefab;

        /// <summary>Optional 2D concept portrait table for HUD team slots; null omits portraits.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public ConceptPortraitTable Portraits;

        /// <summary>Optional URP VolumeProfile for post-processing during the run; null skips Volume setup.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public VolumeProfile VolumeProfile;

        /// <summary>Optional imported database for the field journal and equipped provisions.</summary>
        /// <remarks>Pre: non-null when Partners is supplied. Post: retained for the run. Side effects: none.</remarks>
        public GameDatabase Database;

        /// <summary>Owned individuals at departure, including reserve sub-partners.</summary>
        /// <remarks>Pre: contains every PartyId and assigned sub when Partners is supplied. Post: retained. Side effects: none.</remarks>
        public List<OwnedCreature> Owned;

        /// <summary>Validated departure loadout, or null for an unequipped run.</summary>
        /// <remarks>Pre: every assignment satisfies current relations and stages. Post: fixed during the run. Side effects: none.</remarks>
        public PartnerLoadout Partners;

        /// <summary>Persistent crafting stock copied into this run.</summary>
        /// <remarks>Pre: null or valid stacks. Post: never mutated by the run. Side effects: none.</remarks>
        public IReadOnlyList<CraftStack> CraftStock;

        /// <summary>Tagged copy looks of <see cref="CraftStock"/>, or null when nothing is tagged.</summary>
        /// <remarks>REQ: gear-looks.md#外觀與數值. Pre: no more looks per id than CraftStock holds. Post: never mutated by the run. Side effects: none.</remarks>
        public IReadOnlyList<ItemLookList> CraftLooks;

        /// <summary>Fixed departure equipment for the player and owned party members.</summary>
        /// <remarks>Pre: null or validated saved assignments. Post: unchanged throughout the run. Side effects: none.</remarks>
        public IReadOnlyList<EquippedItem> Equipment;

        /// <summary>True for a P7-02 beginner-quest run on a cradle asteroid (Clear weather, friend 1vs1 + 2vs2 boss).</summary>
        public bool IsBeginnerQuest;

        /// <summary>Player character id selected for this run (when in beginner quest before save completion).</summary>
        /// <remarks>Pre: null or valid character id. Post: none. Side effects: none.</remarks>
        public string PlayerCharacterId;

        /// <summary>Assigned friend character id when <see cref="IsBeginnerQuest"/> is true.</summary>
        public string FriendId;

        /// <summary>Friend's LV10 starter species for Stage 4 (1vs1 tutorial) and Stage 6 (2vs2 ally).</summary>
        public CreatureDef FriendStarter;

        /// <summary>Assigned rival character id when <see cref="IsBeginnerQuest"/> is true.</summary>
        public string RivalId;

        /// <summary>Rival's LV10 starter species for the Stage 6 Boss + Rival 2vs2 battle.</summary>
        public CreatureDef RivalStarter;

        /// <summary>Player character's signature juvenile vessel granted after the initial battle.</summary>
        public VesselKind PlayerStarterVessel;

        /// <summary>Terrain trial badges held at departure (LobbySave.CompletedTrialsSnapshot); decides a trial's first win.</summary>
        /// <remarks>REQ: docs/design/trainer-battles.md#地形試煉. Pre: null or canonical terrain ids. Post: never mutated by the run. Side effects: none.</remarks>
        public IReadOnlyCollection<string> TrialBadges;

        /// <summary>True when the beginner quest is already completed in the player's save (allows cross-body Migratory Return).</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public bool TutorialDone;

        /// <summary>True when this session is the fixed single-player lobby planet (R = 2560 m, 8 connected towns, all 24 landforms, all 10 dungeon masters).</summary>
        /// <remarks>REQ: docs/design/lobby-meta.md#地球大廳. Pre: none. Post: uses LobbyPlanetPlanner and stays open until the player opens the lobby menu. Side effects: none.</remarks>
        public bool IsLobbyPlanet;

        /// <summary>Optional checkpoint snapshot to resume from on session start.</summary>
        /// <remarks>REQ: docs/design/lobby-meta.md#進度保存. Pre: null or valid RunCheckpointSave. Post: none. Side effects: none.</remarks>
        public RunCheckpointSave ResumeCheckpoint;

        /// <summary>Initial beginner-quest stage when entering Cradle Moon (defaults to Stage 4 for legacy callers).</summary>
        /// <remarks>REQ: docs/design/beginner-quest.md. Pre: none. Post: valid BeginnerQuestStage. Side effects: none.</remarks>
        public BeginnerQuestStage InitialBeginnerStage = BeginnerQuestStage.FriendBattleTutorial;

        /// <summary>Available starter species for Stage 3 in-world selection on Cradle Moon.</summary>
        /// <remarks>REQ: docs/design/beginner-quest.md. Pre: null or non-empty list. Post: none. Side effects: none.</remarks>
        public IReadOnlyList<CreatureDef> StarterChoices;

        /// <summary>Live persistent save &amp; Meta services bridge when hosted by DemoGame.</summary>
        /// <remarks>Pre: null in isolated unit tests; non-null in full DemoGame runs. Post: none. Side effects: none.</remarks>
        public MainWorldServices Services;

        /// <summary>Current Star Rift refresh epoch when entering the Main World.</summary>
        /// <remarks>Pre: &gt;= 0. Post: none. Side effects: none.</remarks>
        public int RiftRefreshEpoch;

        /// <summary>Rift indices already cleared in <see cref="RiftRefreshEpoch"/>.</summary>
        /// <remarks>Pre: null or valid rift indices. Post: none. Side effects: none.</remarks>
        public IReadOnlyCollection<int> ClearedRiftIndices;
    }

    /// <summary>
    /// One planet run of the D0 demo: terrain + character (PlanetRig), wild spawns from RunPlanner, real-time combat
    /// through Encounter, capture, quest tracking and an IMGUI HUD. REQ: docs/roadmap/demo.md.
    /// </summary>
    /// <remarks>
    /// Pre: Configure once right after AddComponent. Post: calls the end callback exactly once.
    /// Side effects: owns every object it creates and destroys them in OnDestroy.
    /// Run actions are cloned per session so enabling or disposing a run never changes the shared input asset.
    /// </remarks>
    public sealed partial class RunSession : MonoBehaviour
    {
        private const int TickMs = 50;
        private const long KnockedOutWindowMs = 20000;
        private const float CaptureReachM = 8f;
        private const long AffixRefreshMs = 1000;

        // REQ: level-progression.md#獎勵量 — planet difficulty d is a proposed field absent from the data; every D0
        // planet type is calibrated at d = 1 (SOL rewards.json d0_evidence).
        private const int D0Difficulty = 1;

        private float3 StartAnchorDirection() =>
            _layout != null && _layout.Settlements.Count > 0 ? _layout.Settlements[0].Center : _plan.LandingDirection;

        private sealed class HeightSurface : IEncounterSurface
        {
            private readonly PlanetHeight _height;
            private readonly PlanetTemplates _templates;
            private readonly LayoutClearance _layout;
            private readonly PlanetWalls _walls;
            private readonly float _radius;

            public HeightSurface(PlanetHeight height, PlanetTemplates templates, LayoutClearance layout, PlanetWalls walls,
                float radius)
            {
                _height = height;
                _templates = templates;
                _layout = layout;
                _walls = walls;
                _radius = radius;
            }

            // REQ: planet-world.md#地表地牢 — true until the key elite is knocked out; locked gates then block like walls.
            public bool LocksClosed { get; set; } = true;

            // Set once the scatter planner exists (it needs GroundAltitude first); null = buildings only.
            public WorldObjects Objects { get; set; }

            // REQ: planet-world.md#奇觀地標 — solid wonders block creatures on the circle LandmarkView gives a collider.
            public LandmarkLayout Landmarks { get; set; }

            // REQ: characters.md#路人-npc — residents are rule-layer bodies: creatures walk around them.
            public RunPopulace Populace { get; set; }

            // REQ: ADR-0011 — while the party is in an indoor dungeon the whole surface is the flat indoor sphere with
            // its room walls; nothing of the planet surface stands there. Null = on the planet surface.
            public PlanetWalls Interior { get; set; }

            // The indoor boss door: sealed until the guard elite is knocked out (trainer-battles.md#地形試煉 step ①).
            public bool InteriorSealed { get; set; } = true;

            // REQ: planet-world.md#進階地形地城 (Q-W45) — a surface maze's room walls stand on the terrain around its wonder.
            public PlanetWalls Maze { get; set; }

            public RoomDungeonGeometry MazeArea { get; set; }

            // Arena seal of the maze plaza (guard elite) and its outer door (until the master is talked to).
            public bool MazeSealed { get; set; } = true;

            public bool MazeOuterSealed { get; set; } = true;

            public float MazeOuterSealM { get; set; }

            // Capsule height is 1.8 m, so keeping feet 2 m below WallHeightM keeps the character's head below the wall ridge.
            private const float DungeonCeilingMarginM = 2f;

            // Same function the terrain mesh evaluates, so creatures stand on the rendered ground.
            public float GroundAltitude(float3 direction) =>
                Interior != null ? Interior.View.Height(math.normalize(direction)) :
                (_templates != null ? _templates.Sample(_height, direction) : _height.Sample(direction)) +
                (_walls != null ? _walls.View.Height(math.normalize(direction)) : 0f) +
                (Maze != null ? Maze.View.Height(math.normalize(direction)) : 0f);

            /// <summary>Maximum permitted player altitude (m) in dungeons so open-ceiling walls cannot be flown over.</summary>
            public float CeilingAltitude(float3 direction)
            {
                float3 dir = math.normalize(direction);
                if (Interior != null)
                {
                    return RoomDungeonGeometry.WallHeightM - DungeonCeilingMarginM;
                }

                if (MazeArea != null && Maze != null && MazeArea.Contains(dir))
                {
                    float floorAlt = GroundAltitude(dir) - Maze.View.Height(dir);
                    return floorAlt + RoomDungeonGeometry.WallHeightM - DungeonCeilingMarginM;
                }

                if (_walls != null)
                {
                    float floorAlt = GroundAltitude(dir) - _walls.View.Height(dir);
                    return floorAlt + DungeonPlanner.WallHeightM - DungeonCeilingMarginM;
                }

                return float.PositiveInfinity;
            }

            // Same predicate the planner uses to put spawns on land, so a wild never leaves the land it spawned on.
            public bool IsSea(float3 direction) =>
                Interior == null && _templates != null && _templates.View.IsSea(math.normalize(direction));

            // Same footprints SettlementView gives colliders, so creatures stop at the walls the character bumps into.
            // Room walls (and locked gates) block the same way: the terrain stops the character, this stops creatures.
            public bool IsBlocked(float3 direction, float clearanceM) =>
                Interior != null ? Interior.View.IsBlocked(math.normalize(direction), clearanceM / _radius, InteriorSealed) ||
                                   (Objects != null && Objects.IsBlockedByDungeonProps(direction, clearanceM, true)) :
                (Objects != null ? Objects.IsBlocked(direction, clearanceM) : _layout.IsInsideBuilding(direction, clearanceM)) ||
                (_walls != null && _walls.View.IsBlocked(math.normalize(direction), clearanceM / _radius, LocksClosed)) ||
                (Landmarks != null && Landmarks.IsBlocked(direction, clearanceM)) ||
                (Maze != null && IsBlockedByMaze(math.normalize(direction), clearanceM)) ||
                (Populace != null && Populace.IsBlocked(direction, clearanceM));

            // Scatter keeps off the whole wall band, gates included, so no tree or rock stands in a doorway; nothing of the
            // planet stands inside a surface maze (Q-W45: its area is cleared).
            public bool IsOffWalls(float3 direction) =>
                (_walls == null ||
                 _walls.View.BorderDistance(math.normalize(direction)) > DungeonPlanner.WallHalfWidthM / _radius) &&
                (MazeArea == null || !MazeArea.Contains(math.normalize(direction)));

            private bool IsBlockedByMaze(float3 dir, float clearanceM) =>
                Maze.View.IsBlocked(dir, clearanceM / _radius, MazeSealed) ||
                (MazeOuterSealed && math.distance(dir, MazeArea.OuterGate) * _radius <= MazeOuterSealM + clearanceM);
        }

        private sealed class WildInfo
        {
            public int Spawn;
            public int TreasureRegion = -1;
            public int Level;
            public bool IsBoss;
            public int BossGroupId = -1;
            public bool IsDungeonBoss;
            public Element DungeonElement;
            public CreatureStage DungeonBossStage;
            public HashSet<int> AppearedAtKnockout;
            public long KnockedOutAtMs = -1;
            public bool Gone;
            public bool Dropped;
        }

        private sealed class FleeingView
        {
            public int UnitId;
            public float3 Position;
            public float3 Direction;
            public float BodyRadiusM;
            public float RemainingSec;
        }

        private const float FleeDurationSec = 2.5f;
        private const float FleeSpeedMps = 10f;
        private const float FleeFadeSec = 0.5f;

        private bool IsOverworldCradle =>
            !_setup.IsBeginnerQuest &&
            _setup.PlanetType != null &&
            string.Equals(_setup.PlanetType.Id, "cradle_planet", StringComparison.Ordinal);

        private SpawnRole RoleOf(WildInfo w) =>
            w.IsBoss ? SpawnRole.Boss : (w.Spawn >= 0 ? _plan.Spawns[w.Spawn].Role : SpawnRole.Elite);
        private int RegionOf(WildInfo w) => w.Spawn >= 0 ? _plan.Spawns[w.Spawn].Region : w.TreasureRegion;

        private DemoCopy _copy;
        private CombatBalance _balance;
        private InputActionAsset _actions;
        private InputActionMap _runInput;
        private InputAction _selectFirstAction;
        private InputAction _selectSecondAction;
        private InputAction _switchAction;
        private InputAction _focusAction;
        private InputAction _cycleTargetAction;
        private InputAction _freeAction;
        private InputAction _followAction;
        private InputAction _retreatAction;
        private InputAction _cycleVesselAction;
        private InputAction _captureAction;
        private InputAction _abandonAction;
        private InputAction _rollAction;
        private InputAction _overloadAction;
        private bool _rollRequested;
        private long _lastRollAtMs = -1_000_000;
        private bool _overloadRequested;
        private int _pendingCastSlot = -1;
        private int _pendingCastTargetId = CombatAi.NoTarget;
        private bool _pendingCaptureAfterStandUp;
        private RunSetup _setup;
        private Func<float3, TerrainProfile> _terrainAt;
        private TerrainProfile _playerTerrain;
        private WeatherProfile _playerWeather = WeatherProfiles.Clear;
        private AtmosphereDriver _atmosphere;
        // P1-14 screenshot review only (VolumetricCaptureTests): a weather medium the local rules are not producing.
        private FogMedium? _fogMediumForTests;
        private LocalWeatherView _weatherView;
        private VortexView _vortexView;
        private readonly List<WindVortex> _vortexScratch = new List<WindVortex>();
        // Grass and trees are drawn out to ~90 m; vortices whose rim reaches that far still bend what is in view.
        private const float VortexViewReachM = 120f;
        private LightningView _lightning;
        private FireView _fireView;
        private SeaWaves _sea;
        private QuakeView _quakeView;
        private SeaSprayView _spray;
        private UnderwaterView _underwater;
        private Color _shallowWater, _deepWater;
        private Func<float3, float> _groundAltitudeOrZero;
        private float _playerGust;
        private readonly List<FireView.Burning> _burning = new List<FireView.Burning>(32);
        private Comparison<FireView.Burning> _byPlayerDistance;
        private float3 _burnFocus;
        private float _baseCloud, _baseWind;
        private WeatherControl _weatherControl;
        private WeatherService _weather;
        private WeatherState _playerWeatherState;
        private float _stormDarkness;
        private Func<float3, bool> _nearSettlement;
        private readonly List<float3> _warningDirections = new List<float3>(8);
        private readonly List<float> _warningProgress = new List<float>(8);
        private const float DebrisFoliageReachM = 30f;
        private const float DebrisSettlementMarginM = 40f;
        private Func<float3, float> _groundAltitudeAt;
        private Action<RunOutcome> _onEnd;

        private PlanetRig _rig;
        private RunPlan _plan;
        private System.Func<float3, string> _habitatAt;
        private RunLayout _layout;
        private bool _hasOcean;
        private float _playerWaterDepthM;
        private float _playerAltitudeM;
        private readonly HashSet<int> _discoveredSettlements = new HashSet<int>();
        private DungeonLayout _dungeon;
        private HeightSurface _surface;
        private DungeonView _dungeonView;
        private QuestTracker _quest;
        private Encounter _encounter;
        private WorldObjects _worldObjects;
        private DestructibleTable _objectTable;
        private SettlementView _settlementView;
        private FieldSpecimenView _fieldView;
        private LandmarkLayout _landmarks;
        private LandmarkView _landmarkView;
        private RunPopulace _populace;
        private PopulaceView _populaceView;
        private List<SettlementProps.Placed> _placedProps = new List<SettlementProps.Placed>();
        private SettlementPropView _propView;
        private RunTrainers _trainers;
        private TrainerView _trainerView;
        private IReadOnlyList<CreatureDef> _wildPool;
        private ScatterField _scatterField;
        private ObjectPhysics _objectPhysics;
        private EnvMaterials _envMaterials;
        private PlayerVitals _vitals;
        private TeamState _team;
        private Shader _toonShader;
        private readonly List<int> _partyUnits = new List<int>();
        private readonly HashSet<int> _appeared = new HashSet<int>();
        private readonly List<GroundDrop> _pickupBuffer = new List<GroundDrop>(16);
        private readonly List<ActiveFieldSnapshot> _activeFieldsBuffer = new List<ActiveFieldSnapshot>(8);
        private CombatFeedback _feedback;
        private HitFeelDirector _hitFeel;
        private CharacterAnimatorDriver _characterAnimDriver;

        // One hitstop per cast (combat-feel.md): hits of a tick are grouped by (source, slot) and flushed after the event loop.
        private struct CastFeelBatch
        {
            public int SourceId;
            public int Slot;
            public bool HadCast;
            public HitTier Tier;
            public bool Boss;
            public float NearestM;
            public int TargetCount;
        }

        private const int MaxFeelBatches = 16;
        private const int MaxFeelTargets = 16;
        private readonly CastFeelBatch[] _feelBatches = new CastFeelBatch[MaxFeelBatches];
        private readonly int[][] _feelTargets = NewFeelTargets();
        private int _feelBatchCount;
        private Vector3[] _heldViewPos = new Vector3[0];
        private bool[] _viewHeld = new bool[0];
        private bool[] _viewSynced = new bool[0];
        private float3[] _viewLastPos = new float3[0];
        private float3[] _viewLastFwd = new float3[0];
        private bool[] _viewLastOverload = new bool[0];
        // Per unit: the planet boss and each trial-final boss (a fresh unit per attempt) cross their own phase lines.
        private readonly Dictionary<int, int> _bossPhaseLinesPassed = new Dictionary<int, int>();
#if UNITY_EDITOR || UNITY_INCLUDE_TESTS
        private readonly List<int> _injectedFaints = new List<int>();
        /// <summary>Observes the boundary immediately before the real Encounter.Tick.</summary>
        /// <remarks>Pre: observer must not mutate the run. Post: called before each tick. Side effects: invokes the observer.</remarks>
        internal Action BeforeTickForTests;
        /// <summary>Synchronizes views for isolated view tests; per-frame wiring tests must use Unity Update.</summary>
        /// <remarks>Pre: Configure ran. Post: views reflect current units. Side effects: view transforms and materials.</remarks>
        internal void SyncViewsForTests() => SyncViews();
        internal void AbandonForTests() => RequestAbandon();
        internal bool EndedForTests => _ended;
#endif
        private Progression _progression;
        private int[] _partyExp;
        private int _playerExp;
        private bool[] _questPaid;
        private bool _chainPaid;
        private readonly Dictionary<int, WildInfo> _wild = new Dictionary<int, WildInfo>();
        private readonly Dictionary<int, (IReadOnlyList<string> Items, bool IsStoryBoss)> _enemyLoadouts =
            new Dictionary<int, (IReadOnlyList<string> Items, bool IsStoryBoss)>();
        private readonly List<int> _bossUnitIds = new List<int>(8);
        private readonly HashSet<int> _claimedBossGroups = new HashSet<int>();
        private readonly Dictionary<int, ICreatureView> _views = new Dictionary<int, ICreatureView>();
        private readonly List<FleeingView> _fleeing = new List<FleeingView>();
        private readonly Dictionary<int, CreatureDef> _viewDefs = new Dictionary<int, CreatureDef>();
        private readonly Dictionary<int, SpawnRole> _viewRoles = new Dictionary<int, SpawnRole>();
        private readonly Dictionary<int, int> _unitSaveIds = new Dictionary<int, int>();
        private readonly Dictionary<int, GameObject> _blockShields = new Dictionary<int, GameObject>();
        private readonly List<Mesh> _gearMeshes = new List<Mesh>();
        private Material _gearMaterial;
        private Material _handMaterial;
        private ICreatureViewFactory _viewFactory;
        private readonly RunOutcome _outcome = new RunOutcome();
        private Pcg32 _captureRng;
        private Pcg32 _materialRng;
        private Pcg32 _equipmentDropRng;
        private MaterialDrops _drops;
        private long _nowMs = 1000;
        private float _accumulator;
        private long _nextAffixMs;
        private int _mainId = CombatAi.NoTarget;
        // Wild unit chosen with CycleTarget (combat.md#指定目標, D0-W4); -1 when nothing is locked.
        private int _lockedTarget = -1;
        // Scene object chosen with CycleTarget (destructibles.md#誰能打); -1 when none. Never set together with
        // _lockedTarget. Objects do not move, so the candidate captured at lock time stays valid until destroyed.
        private long _lockedObjectId = -1;
        private DestructibleCandidate _lockedObject;
        private string _lockedObjectNameKey;
        // Close interaction (combat.md#近身互動, D0-W3): the idle wild offered by the HUD prompt, and the one whose menu is
        // open (-1 = none). While the menu is open the character stands still and only the menu reads input.
        private int _interactable = -1;
        private int _interactTarget = -1;
        private InteractChoice _interactChoice;
        private string _observeText;
        private InputAction _interactAction;
        private InputActionMap _menuInput;
        private InputAction _menuUp;
        private InputAction _menuDown;
        private InputAction _menuSubmit;
        private InputAction _menuCancel;
        private InputActionMap _combatInput;
        private InputAction[] _castActions;
        private InputAction _blockAction;
        private InputAction _supportModeAction;
        private InputAction _quickWheelAction;
        private InputAction _returnToPlayerAction;
        private bool _returnedToPlayer;
        private bool _quickWheelOpen;
        private int _quickWheelIndex;
        private int _activeWanderingTrainerIndex = -1;
        private int _activeEncounterTrainerId = -1;
        private readonly List<int> _activeTrainerUnitIds = new List<int>();

        private enum InteractChoice
        {
            Observe = 0, Provoke = 1, Pet = 2, Close = 3,
        }
        private readonly List<LockOption> _lockOptions = new List<LockOption>(32);
        private readonly List<DestructibleCandidate> _objectCandidates = new List<DestructibleCandidate>(32);
        private AiCommand _command = new AiCommand(AiCommandKind.Free, CombatAi.NoTarget);
        private VesselKind _vessel = VesselKind.TalismanCard;
        private int _region = -1;
        private bool _started;
        private bool _ended;
        private long _bossDownAtMs = -1;
        private long _abandonArmedUntilMs = -1;
        private string _toast = string.Empty;
        private long _toastUntilMs;
        private ConceptPortraitTable _portraits;
        private GUIStyle _label;
        private GUIStyle _weatherLabel;
        private GUIStyle _worldBarLabelStyle;
        private GUIStyle _affixPlateStyle;
        private GUIStyle _markerStyle;
        private Material _terrainMaterial;
        private Material _playerMaterial;

#if UNITY_EDITOR || UNITY_INCLUDE_TESTS
        internal bool StartedForTests => _started;

        internal VesselKind VesselForTests => _vessel;

        internal int MainForTests => _mainId;

        internal AiCommandKind CommandForTests => _command.Kind;

        /// <summary>Simulation time of the last <see cref="StepCombatForTests"/> (ms).</summary>
        /// <remarks>Pre: none. Post: &gt;= 1000, equals the nowMs of the last Encounter.Tick. Side effects: none.</remarks>
        internal long NowMsForTests => _nowMs;

        /// <summary>Encounter unit id of each party slot, in party order.</summary>
        /// <remarks>Pre: Configure ran. Post: one id per RunSetup.Party slot. Side effects: none.</remarks>
        internal IReadOnlyList<int> PartyUnitsForTests => _partyUnits.ToArray();

        /// <summary>Cumulative XP of one party slot right now.</summary>
        /// <remarks>Pre: 0 &lt;= slot &lt; party size. Post: &gt;= the slot's starting XP. Side effects: none.</remarks>
        internal int PartyExpForTests(int slot) => _partyExp[slot];

        internal int PlayerExpForTests => _playerExp;

        /// <summary>Runs exactly one fixed combat step, the same code Update runs per 50 ms tick.</summary>
        /// <remarks>
        /// Pre: Configure ran; the component is disabled so Update does not tick as well.
        /// Post: _nowMs advanced by one tick.
        /// Side effects: everything StepCombat does (encounter tick, XP, level-ups, quest, end check).
        /// </remarks>
        internal void StepCombatForTests() => StepCombat();
#endif

        /// <summary>Replaces the placeholder view factory (model-replacement seam, art-asset-pipeline.md#佔位模型).</summary>
        /// <remarks>Pre: factory != null; called before Configure. Post: Configure builds every unit view with it. Side effects: replaces the selected factory.</remarks>
        internal void UseViewFactory(ICreatureViewFactory factory)
        {
            Core.Contracts.Contract.Requires(factory != null, "factory required");
            Core.Contracts.Contract.Requires(_plan == null, "view factory must be chosen before Configure");
            _viewFactory = factory;
        }

#if UNITY_EDITOR || UNITY_INCLUDE_TESTS
        /// <summary>Materials dropped so far this run (the list RunOutcome hands to the lobby).</summary>
        /// <remarks>Pre: none. Post: non-null, drop order. Side effects: none.</remarks>
        internal IReadOnlyList<MaterialStack> MaterialsForTests => _outcome.Materials.ToArray();

        /// <summary>Swaps the main for the first eligible reserve, exactly as the Switch input does.</summary>
        /// <remarks>Pre: Configure ran. Post: as SwitchMain. Side effects: as SwitchMain (team, encounter, toast).</remarks>
        internal void SwitchMainForTests() => SwitchMain();

        /// <summary>Queues the knock-out of a wild unit that a test already took to 0 HP, to be settled in the next step.</summary>
        /// <remarks>
        /// Pre: wildUnitId is a wild unit with 0 HP whose knock-out has not been settled yet.
        /// Post: the next StepCombat settles it like an Encounter Faint event (after that tick's real events).
        /// Side effects: appends to the queue unless already queued; nothing else until the next step.
        /// </remarks>
        internal void InjectFaintForTests(int wildUnitId)
        {
            Core.Contracts.Contract.Requires(_encounter != null && wildUnitId >= 0 && wildUnitId < _encounter.Units.Count,
                "unknown unit");
            Core.Contracts.Contract.Requires(_encounter.Units[wildUnitId].Side == EncounterSide.Wild &&
                _encounter.Units[wildUnitId].Combatant.IsFainted && _wild[wildUnitId].KnockedOutAtMs < 0,
                "only an unsettled fainted wild unit can be injected");
            if (!_injectedFaints.Contains(wildUnitId))
            {
                _injectedFaints.Add(wildUnitId);
            }
        }

#endif

        /// <summary>Starts the run.</summary>
        /// <remarks>
        /// Pre: all arguments non-null; actions contains DemoRun's fourteen actions, DemoMenu with Up/Down/Submit/Cancel,
        ///      DemoGlobal with Journal/Codex and Player/CommandModifier;
        ///      setup.Radius >= MoveGeometry.MinSupportedRadiusM; party 1..6 non-null forms with
        ///      matching PartyIds/PartyExp; setup.Progression non-null. The shaders and scenery may be null: each
        ///      null one skips its visual layer (headless runs pass none).
        /// Post: planet, plan and wild spawns exist; party is summoned once the ground is ready.
        /// Side effects: creates GameObjects and private input maps (DemoRun enabled while the component is enabled;
        ///      DemoMenu only while an interaction menu is open).
        /// </remarks>
        public void Configure(DemoCopy copy, CombatBalance balance, InputActionAsset actions, Material terrainMaterial,
            RunSetup setup, IReadOnlyList<CreatureDef> wildPool, Action<RunOutcome> onEnd, Shader terrainShader = null,
            Shader toonShader = null, Shader starShader = null, SceneryShaders scenery = null)
        {
            Core.Contracts.Contract.Requires(copy != null && balance != null && setup != null && onEnd != null,
                "copy, balance, setup and onEnd are required");
            InputActionMap runMap = RequireRunMap(actions);
            bool deferredStarter = setup.IsBeginnerQuest &&
                setup.InitialBeginnerStage < BeginnerQuestStage.FriendBattleTutorial;
            Core.Contracts.Contract.Requires(setup.Party != null &&
                (deferredStarter ? setup.Party.Count <= 6 : setup.Party.Count >= 1 && setup.Party.Count <= 6),
                "party must hold 1..6 forms (or 0 before Stage 3 starter selection)");
            Core.Contracts.Contract.Requires(setup.Progression != null && setup.PartyIds != null && setup.PartyExp != null &&
                setup.PartyIds.Count == setup.Party.Count && setup.PartyExp.Count == setup.Party.Count,
                "progression, party ids and party exp are required, one per party slot");
            Core.Contracts.Contract.Requires(setup.PlayerExp >= 0 && setup.PlayerExp <= setup.Progression.PlayerMaxExp,
                "player exp must be 0..PlayerMaxExp");
            Core.Contracts.Contract.Requires(setup.Materials != null, "material drop rules are required");
            _copy = copy;
            _toonShader = toonShader;
            _progression = setup.Progression;
            _drops = setup.Materials;
            _wildPool = wildPool;
            _partyExp = setup.PartyExp.ToArray();
            _playerExp = setup.PlayerExp;
            _balance = balance;
            _actions = actions;
            _runInput = runMap.Clone();
            _selectFirstAction = _runInput.FindAction("SelectFirst", true);
            _selectSecondAction = _runInput.FindAction("SelectSecond", true);
            _switchAction = _runInput.FindAction("Switch", true);
            _focusAction = _runInput.FindAction("Focus", true);
            _cycleTargetAction = _runInput.FindAction("CycleTarget", true);
            _freeAction = _runInput.FindAction("Free", true);
            _followAction = _runInput.FindAction("Follow", true);
            _retreatAction = _runInput.FindAction("Retreat", true);
            _cycleVesselAction = _runInput.FindAction("CycleVessel", true);
            _captureAction = _runInput.FindAction("Capture", true);
            _abandonAction = _runInput.FindAction("Abandon", true);
            _rollAction = _runInput.FindAction("Roll", true);
            _overloadAction = _runInput.FindAction("Overload", true);
            _interactAction = _runInput.FindAction("Interact", true);
            _feedback = new CombatFeedback(gameObject);
            _menuInput = actions.FindActionMap("DemoMenu", true).Clone();
            _menuUp = _menuInput.FindAction("Up", true);
            _menuDown = _menuInput.FindAction("Down", true);
            _menuSubmit = _menuInput.FindAction("Submit", true);
            _menuCancel = _menuInput.FindAction("Cancel", true);
            _combatInput = actions.FindActionMap("DemoCombat", true).Clone();
            _castActions = new[]
            {
                _combatInput.FindAction("Cast1", true),
                _combatInput.FindAction("Cast2", true),
                _combatInput.FindAction("Cast3", true),
                _combatInput.FindAction("Cast4", true),
                _combatInput.FindAction("Cast5", true),
            };
            _blockAction = _combatInput.FindAction("Block", true);
            _supportModeAction = _combatInput.FindAction("SupportMode", true);
            _quickWheelAction = _combatInput.FindAction("QuickWheel", true);
            _returnToPlayerAction = _combatInput.FindAction("ReturnToPlayer", true);
            if (isActiveAndEnabled)
            {
                _runInput.Enable();
            }
            _setup = setup;
            _weatherControl = new WeatherControl(setup.WeatherControlCooldownMs);
            _onEnd = onEnd;

            var config = new PlanetConfig(setup.Radius, float3.zero);
            PlanetHeight height = PlanetHeight.ForPlanet(config, setup.Seed);
            PlanetTemplates templates = null;
            if (setup.Landforms)
            {
                templates = setup.IsLobbyPlanet
                    ? LobbyPlanetPlanner.BuildTemplates(config, setup.Seed)
                    : TemplatePlanner.Build(config, setup.Seed, setup.PlanetType.TerrainTags,
                        BossDraw.SizeFor(setup.BossStage));
            }

            var vocab = new RunPlanVocabulary(copy.ThemeIds, copy.GenericAffixIds, copy.ChainIds);
            _hasOcean = templates != null;
            System.Func<float3, bool> isLand = null;
            PlanetTemplates landTemplates = templates;
            PlanetHeight landHeight = height;
            if (templates != null)
            {
                TemplateView view = templates.View;
                bool strictDryLand = setup.IsLobbyPlanet ||
                    (setup.PlanetType != null && string.Equals(setup.PlanetType.Id, "cradle_planet", StringComparison.Ordinal));
                isLand = strictDryLand
                    ? (System.Func<float3, bool>)(d => !view.IsSea(d) && view.River(d) <= 0.05f &&
                        landTemplates.Sample(landHeight, d) >= LobbyPlanetPlanner.MinDryAltitudeM)
                    : d => !view.IsSea(d) && view.River(d) <= 0.15f &&
                        landTemplates.Sample(landHeight, d) >= LobbyPlanetPlanner.MinDryAltitudeM;
            }

            _plan = setup.IsLobbyPlanet
                ? LobbyPlanetPlanner.BuildPlan(config, setup.PlanetType, wildPool, vocab, isLand, setup.Seed)
                : RunPlanner.Generate(config, setup.Seed, setup.PlanetType, setup.BossStage, wildPool, vocab, isLand,
                    setup.Dungeon ? DungeonPlanner.SpawnBorderClearanceRad(config) : 0f);
            // REQ: planet-world.md#道路與建築 — roads bend round hills; the walls and mazes added later are not terrain.
            PlanetTemplates roadTemplates = templates;
            _layout = setup.IsLobbyPlanet
                ? LobbyPlanetPlanner.BuildLayout(config, _plan, isLand,
                    d => roadTemplates != null ? roadTemplates.Sample(height, d) : height.Sample(d))
                : SettlementPlanner.Generate(config, _plan, isLand,
                    d => roadTemplates != null ? roadTemplates.Sample(height, d) : height.Sample(d));
            _discoveredSettlements.Clear();
            if (_layout.Settlements.Count > 0 && LayoutClearance.IsInhabited(_layout.Settlements[0].Kind))
            {
                _discoveredSettlements.Add(0);
            }
            // 1.5 m keeps tree crowns and rocks off the road edge and out of doorways (scatter only; creature collision
            // passes its own body radius to IsInsideBuilding).
            var clearance = new LayoutClearance(config, _layout, 1.5f);
            // REQ: creature-ecology.md — niche, habit, wander means and out-of-settlement relocation per spawn.
            _habitatAt = TemplatePlanner.HabitatAt(templates, setup.PlanetType.Id);
            _plan = RunEcology.Apply(_plan, wildPool, config.Radius, _habitatAt, isLand, clearance.IsInsideSettlement);
            PlanetWalls walls = null;
            if (setup.Dungeon)
            {
                _dungeon = DungeonPlanner.Generate(config, _plan, _layout, isLand);
                walls = DungeonPlanner.BuildWalls(config, _plan, _dungeon);
            }
            var surface = new HeightSurface(height, templates, clearance, walls, config.Radius);
            _surface = surface;
            System.Func<float3, bool> isSea = templates != null ? (d => templates.View.IsSea(d)) : null;
            TerrainProfile terrainProfile = TerrainProfiles.ForPlanetType(setup.PlanetType.Id);
            _terrainAt = TemplatePlanner.SurfaceProfile(templates, setup.PlanetType.Id);
            _playerTerrain = terrainProfile;
            // REQ: weather.md#演化 — lava and ice planets have no season; a capture override only applies where seasons exist.
            Season? weatherSeason = Seasons.ForPlanet(setup.Seed, setup.PlanetType.Id);
            if (weatherSeason.HasValue && setup.Season.HasValue) weatherSeason = setup.Season;
            RunPlan weatherPlan = _plan;
            _weather = new WeatherService(setup.Seed, config.Radius, setup.PlanetType.Id, weatherSeason,
                d => RunPlanner.RegionAt(weatherPlan, d), r => weatherPlan.Regions[r].Center, d => _terrainAt(d).Id,
                _weatherControl);
            // Rule layer (destructibles.md#實作分層): creatures are blocked by and moves hit the same items ScatterField draws,
            // whether or not anything is drawn.
            // REQ: planet-world.md#奇觀地標 — wonders go on land that no wall band owns; scatter then keeps the same
            // 1.5 m off their footprints as it does off buildings.
            LandmarkLayout landmarks = setup.IsLobbyPlanet
                ? LobbyPlanetPlanner.BuildLandmarks(config, _plan, _layout,
                    d => (isLand != null ? isLand(d) : surface.GroundAltitude(d) >= LobbyPlanetPlanner.MinDryAltitudeM) &&
                         surface.IsOffWalls(d))
                : LandmarkPlanner.Generate(config, _plan, _layout,
                    d => (isLand != null ? isLand(d) : surface.GroundAltitude(d) >= LobbyPlanetPlanner.MinDryAltitudeM) &&
                         surface.IsOffWalls(d));
            _landmarks = landmarks;
            surface.Landmarks = landmarks;
            // Before populace, trainers and scatter: they all keep off the maze through surface.IsOffWalls.
            PrepareSurfaceMaze(config, surface);
            // REQ: characters.md#路人-npc — the era is a presentation axis, so its pull on age and health is passed in.
            // Nobody stands where the player touches down.
            float3 landingAt = StartAnchorDirection();
            float landingGap = 4f / config.Radius;
            System.Func<float3, bool> standable = d =>
                (isLand != null ? isLand(d) : surface.GroundAltitude(d) >= LobbyPlanetPlanner.MinDryAltitudeM) &&
                surface.IsOffWalls(d) && !landmarks.IsBlocked(d, 0.5f) &&
                math.distancesq(d, landingAt) > landingGap * landingGap;
            _populace = PopulacePlanner.Generate(config, _plan, _layout,
                NpcMeshes.TemperFor(ArchitectureMeshes.PlanetStyleFor(setup.PlanetType.Id, setup.Seed).WorldEra), standable);
            surface.Populace = _populace;
            // REQ: everyday-objects.md#擺設點 (Q-A17) — props stand where people live, so they are planned from the
            // populace and residents walk round them; what fills a spot is limited to the delivered kits.
            ObjectKitTable kit = ObjectKitTable.Shared;
            // REQ: Q-A45 — a planet only reads the shared kit forms and its own region's; a previous planet's set is dropped.
            kit?.ReleaseSetsExcept(ArchitectureMeshes.PlanetStyleFor(setup.PlanetType.Id, setup.Seed).Region);
            RunProps props = PropPlanner.Generate(config, _layout, _populace, _plan.Seed,
                (site, stance) => SettlementProps.Stocked(site, stance, kit), standable);
            _populace.AttachProps(props);
            _placedProps = SettlementProps.Fill(props, _layout, _plan, setup.PlanetType.Id, setup.Seed, kit);
            if (wildPool != null && wildPool.Count > 0)
            {
                int maxTier = 1;
                for (int r = 0; r < _plan.Regions.Count; r++)
                {
                    maxTier = math.max(maxTier, _plan.Regions[r].Tier);
                }

                int wildNormalMax = _progression.WildLevel(D0Difficulty, maxTier, SpawnRole.Normal);
                int bossLv = _progression.WildLevel(D0Difficulty, maxTier, SpawnRole.Boss);
                _trainers = TrainerPlanner.Generate(config, _plan, _layout, wildPool, _habitatAt,
                    d => (isLand != null ? isLand(d) : surface.GroundAltitude(d) >= LobbyPlanetPlanner.MinDryAltitudeM) &&
                         surface.IsOffWalls(d) && !landmarks.IsBlocked(d, 0.5f),
                    wildNormalMax, bossLv, maxStage: setup.BossStage);
            }
            System.Func<float3, bool> isOpenGround =
                d => clearance.IsClear(d) && surface.IsOffWalls(d) && !landmarks.IsBlocked(d, 1.5f);
            // REQ: planet-world.md#散佈 — canopy density and species follow the landform stamp under each point; between
            // stamps (and without landforms) they are the planet type's own.
            // REQ: planet-world.md#地質變體 (P3-24 a) — each stamp's bedrock swaps its country rock and rock colour.
            Geology[] geologies = null;
            Geology baseGeology = Geology.Native;
            if (templates != null)
            {
                geologies = TemplatePlanner.Geologies(templates, setup.Seed, setup.PlanetType.Id, out baseGeology);
            }

            ScatterPlanner scatter = templates != null
                ? new ScatterPlanner(config, setup.Seed, setup.PlanetType.Id, surface.GroundAltitude, isSea,
                    isOpenGround, TemplatePlanner.ScatterDensity(templates, terrainProfile.ScatterDensity),
                    TemplatePlanner.ScatterBiome(templates, setup.PlanetType.Id),
                    TemplatePlanner.ScatterGeologyAt(templates, geologies, baseGeology))
                : new ScatterPlanner(config, setup.Seed, setup.PlanetType.Id, surface.GroundAltitude, isSea,
                    isOpenGround, terrainProfile.ScatterDensity);
            List<FieldSpecimen> field = null;
            DestructibleTable objects = null;
            if (setup.EnvMaterials != null)
            {
                objects = new DestructibleTable(setup.EnvMaterials);
                _envMaterials = setup.EnvMaterials;
                _objectTable = objects;
                _worldObjects = new WorldObjects(config, scatter, _layout, clearance, surface.GroundAltitude,
                    setup.EnvMaterials, objects, _dungeon, _plan,
                    ArchitectureMeshes.PlanetStyleFor(setup.PlanetType.Id, setup.Seed).Era);
                AttachSettlementProps(surface.GroundAltitude);
                _worldObjects.AttachWalls();
                field = FieldSpecimen.Generate(config, _layout, _plan, setup.PlanetType.Id, setup.Seed, surface.GroundAltitude,
                    d => !_worldObjects.IsBlocked(d, 1.6f) && surface.IsOffWalls(d) && !landmarks.IsBlocked(d, 1.6f) &&
                         math.distancesq(d, landingAt) > landingGap * landingGap, surface.IsSea,
                    d => _terrainAt(d).Id);
                _worldObjects.AttachField(field);
                _worldObjects.StepField(_nowMs);
                surface.Objects = _worldObjects;
            }
            _quest = new QuestTracker(_plan);
            _questPaid = new bool[_plan.Quest.Count];
            _viewFactory ??= new ProceduralCreatureViewFactory(toonShader);
            _gearMaterial ??= CreatureGearAttachments.CreateGearMaterial(scenery?.Props ?? Shader.Find("Cosmimera/ToonScenery"), toonShader);
            _handMaterial ??= CreatureGearAttachments.CreateHandMaterial(toonShader);
            float relief = height.MaxAbsHeight + config.Radius * PlanetTemplates.AmplitudeFractionOfRadius * 0.5f;
            // REQ: planet-world.md#季節 — one season per planet, from the seed, for the whole run.
            Season season = setup.Season ?? Seasons.For(setup.Seed);
            if (terrainShader != null)
            {
                _terrainMaterial = PlanetLook.TerrainMaterial(terrainShader, setup.PlanetType.Id, config, relief, season);
                terrainMaterial = _terrainMaterial;
                if (geologies != null)
                {
                    var landforms = new string[templates.StampIds.Count];
                    for (int i = 0; i < landforms.Length; i++)
                    {
                        landforms[i] = LandformSynth.KindOf(templates.StampIds[i]);
                    }

                    PlanetLook.SetGeology(setup.PlanetType.Id, templates.View, geologies, baseGeology, landforms);
                }
            }

            // A planet is either an enclosed dungeon (setup.Dungeon) or has a surface maze, never both (PrepareSurfaceMaze).
            _rig = PlanetRig.Build(config, height, landingAt, terrainMaterial, templates,
                setup.CharacterModelPrefab, walls ?? _mazeWalls);
            _characterAnimDriver = _rig.Character != null ? _rig.Character.GetComponentInChildren<CharacterAnimatorDriver>() : null;
            _hitFeel = new HitFeelDirector(_rig.Camera, HitFeelTuning.Default);
            _portraits = setup.Portraits;
            if (setup.VolumeProfile != null)
            {
                UniversalAdditionalCameraData camData = _rig.Camera.GetUniversalAdditionalCameraData();
                if (camData != null)
                {
                    camData.renderPostProcessing = true;
                }

                var volumeGo = new GameObject("PostProcessVolume");
                volumeGo.transform.SetParent(transform, false);
                Volume volume = volumeGo.AddComponent<Volume>();
                volume.isGlobal = true;
                volume.sharedProfile = setup.VolumeProfile;
            }
            // The planet's spin axis is a property of this planet (fixed in world space), not "up" anywhere.
            AtmosphereDriver atmosphere = gameObject.AddComponent<AtmosphereDriver>();
            _atmosphere = atmosphere;
            atmosphere.Configure(_rig.Camera, _rig.Sun, config, new float3(0f, 1f, 0f),
                PlanetLook.Sky(setup.PlanetType.Id), SolarClock.DayLengthMs / 1000f, balance.Horizon.EyeHeightMm / 1000f);
            // REQ: weather.md#月亮 — the cradle star is the mother planet's moon, and the mother planet hangs over the
            // cradle star's beginner village the way Earth hangs over the Moon. Star-sea planets roll 0–2 rocky moons
            // from their seed (Q-A39), so every client sees the same sky.
            bool cradle = setup.PlanetType != null && string.Equals(setup.PlanetType.Id, "cradle_planet", StringComparison.Ordinal);
            if (setup.IsLobbyPlanet) atmosphere.SetSkyBody(SkyBody.CradleMoon, default);
            else if (cradle) atmosphere.SetSkyBody(SkyBody.MotherPlanet, SkyMoon.MotherDirection(landingAt, new float3(0f, 1f, 0f)));
            else atmosphere.SetRockyMoons(SkyMoon.RockyMoons(setup.Seed));
            (float grassDensity, float snowLine, float polarLat, float cloudCover, float wind) =
                PlanetLook.Scenery(setup.PlanetType.Id);
            _baseCloud = cloudCover;
            _baseWind = wind;
            if (scenery != null) _weatherView = new LocalWeatherView(transform);
            if (scenery != null) _vortexView = new VortexView(transform);
            if (scenery != null) _lightning = new LightningView(transform, (int)(setup.Seed ^ (setup.Seed >> 32)));
            if (scenery != null) _fireView = new FireView(transform);
            if (scenery != null) _quakeView = new QuakeView(transform);
            atmosphere.SetWeather(cloudCover, wind);
            if (scenery != null)
            {
                if (scenery.Sky != null)
                {
                    gameObject.AddComponent<SkyDome>().Configure(config, scenery.Sky);
                }

                if (scenery.Water != null)
                {
                    // Just past where the linear fog turns opaque: the rim of the disc is never visible.
                    Material water = PlanetLook.WaterMaterial(scenery.Water, setup.PlanetType.Id, config, relief);
                    gameObject.AddComponent<WaterSurface>().Configure(config, water, RenderSettings.fogEndDistance * 1.15f);
                    // A molten or dry "sea" (no surf) takes no wind waves or spray.
                    if (water.GetFloat("_Foam") > 0f)
                    {
                        _sea = new SeaWaves();
                        _spray = new SeaSprayView(transform);
                        _underwater = new UnderwaterView(transform);
                        _shallowWater = water.GetColor("_ShallowWater");
                        _deepWater = water.GetColor("_DeepWater");
                    }
                }

                if (scenery.Grass != null && grassDensity > 0f)
                {
                    // Stop a little short of the shader's snow line and polar cap, whose edges are noise-jittered.
                    // No turf on a riverbed (P1-18): its pebbles and stream (CosmiRiverbed) start at a mask of ~0.3.
                    System.Func<float3, bool> isTurf = templates == null
                        ? isOpenGround
                        : d => isOpenGround(d) && templates.View.River(math.normalize(d)) < 0.2f;
                    gameObject.AddComponent<GrassField>().Configure(config, setup.Seed, surface.GroundAltitude, isTurf,
                        PlayerPosition,
                        PlanetLook.GrassMaterial(scenery.Grass, setup.PlanetType.Id, config, relief, GrassField.RadiusM, season),
                        grassDensity, relief * math.max(0.05f, snowLine - 0.08f), math.clamp(polarLat - 0.03f, 0.05f, 1f),
                        PlanetLook.Meadow(setup.PlanetType.Id, season, out Color[] blooms), blooms);
                }
            }
            if (starShader != null)
            {
                gameObject.AddComponent<StarField>().Configure(_rig.Camera, _rig.Sun, config, setup.Seed, starShader);
            }

            if (toonShader != null)
            {
                if (setup.CharacterModelPrefab == null)
                {
                    // Runtime primitives keep the built-in material, which renders magenta under URP.
                    _playerMaterial = PlanetLook.CreatureMaterial(toonShader, Color.white, 0.03f);
                    _rig.Character.GetComponentInChildren<Renderer>().sharedMaterial = _playerMaterial;
                }
                // Own child, so building and road roots never mix with the scatter roots ScatterField parents to this transform.
                var settlements = new GameObject("Settlements");
                settlements.transform.SetParent(transform, false);
                _settlementView = settlements.AddComponent<SettlementView>();
                _settlementView.Configure(config, _layout, surface.GroundAltitude, toonShader, scenery?.Props,
                    setup.PlanetType.Id, setup.Seed, _plan, d => _terrainAt(d).Id);
                Shader fieldShader = scenery?.Props ?? Shader.Find("Cosmimera/ToonScenery");
                if (field != null && fieldShader != null)
                {
                    var fieldRoot = new GameObject("FieldSpecimens");
                    fieldRoot.transform.SetParent(transform, false);
                    _fieldView = fieldRoot.AddComponent<FieldSpecimenView>();
                    _fieldView.Configure(field, fieldShader, ObjectKitTable.Shared);
                }
                BuildCropView(config, surface.GroundAltitude, fieldShader);
                var landmarkRoot = new GameObject("Landmarks");
                landmarkRoot.transform.SetParent(transform, false);
                _landmarkView = landmarkRoot.AddComponent<LandmarkView>();
                _landmarkView.Configure(config, landmarks, surface.GroundAltitude, toonShader, scenery?.Props,
                    setup.PlanetType.Id, setup.Seed);
                var populaceRoot = new GameObject("Populace");
                populaceRoot.transform.SetParent(transform, false);
                _populaceView = populaceRoot.AddComponent<PopulaceView>();
                _populaceView.Configure(config, _populace, _layout, surface.GroundAltitude, toonShader, scenery?.Props,
                    setup.PlanetType.Id, setup.Seed, _plan, PlayerPosition);
                if (_placedProps.Count > 0 && fieldShader != null)
                {
                    var propRoot = new GameObject("SettlementProps");
                    propRoot.transform.SetParent(transform, false);
                    _propView = propRoot.AddComponent<SettlementPropView>();
                    _propView.Configure(config, _placedProps, surface.GroundAltitude, kit, fieldShader);
                }
                if (_trainers != null)
                {
                    var trainersRoot = new GameObject("Trainers");
                    trainersRoot.transform.SetParent(transform, false);
                    _trainerView = trainersRoot.AddComponent<TrainerView>();
                    _trainerView.Configure(config, _trainers, surface.GroundAltitude, toonShader, scenery?.Props,
                        setup.PlanetType.Id, setup.Seed, PlayerPosition);
                }
                if (_dungeon != null)
                {
                    var dungeonRoot = new GameObject("Dungeon");
                    dungeonRoot.transform.SetParent(transform, false);
                    _dungeonView = dungeonRoot.AddComponent<DungeonView>();
                    _dungeonView.Configure(config, _plan, _dungeon, surface.GroundAltitude, toonShader, scenery?.Props);
                }

                _scatterField = gameObject.AddComponent<ScatterField>();
                _scatterField.Configure(config, scatter, setup.PlanetType.Id, PlayerPosition, toonShader,
                    objects != null ? objects.IsDestroyed : (System.Func<long, bool>)null, scenery?.Props, season,
                    key => MineralGems.ElementFor(_plan.Seed, key, _plan.Elements));
                if (scenery?.Props != null)
                {
                    // REQ: vision.md#美術投資 第 5 項 (P1-15) — tree and rock silhouettes past the near field. Ends
                    // inside the linear fog so the outer edge fades instead of ending on a line.
                    gameObject.AddComponent<FarScenery>().Configure(config, _scatterField, scatter, PlayerPosition,
                        scenery.Props, math.min(FarScenery.MaxRadiusM, RenderSettings.fogEndDistance * 0.85f));
                }
                if (objects != null)
                {
                    // REQ: destructibles.md#物理 (ADR-0009) — only where something is drawn: headless runs have no bodies.
                    var gravity = gameObject.AddComponent<PlanetGravity>();
                    gravity.Configure(config, _rig.Character.Gravity);
                    var loose = new GameObject("LooseObjects");
                    loose.transform.SetParent(transform, false);
                    _objectPhysics = loose.AddComponent<ObjectPhysics>();
                    _objectPhysics.Configure(config, gravity, surface.GroundAltitude,
                        _rig.Character.GetComponentsInChildren<Collider>(), ObjectPhysicsTuning.Default, setup.EnvMaterials,
                        toonShader, scenery?.Props);
                }
            }

            if (_rig != null && _rig.Character != null)
            {
                _rig.Character.SetTerrainModifiers(terrainProfile.MoveSpeedMultiplier,
                    terrainProfile.SprintSpeedMultiplier, terrainProfile.GroundAccelerationMultiplier);
            }

            _encounter = new Encounter(config, balance, surface, setup.Seed);
            _encounter.SetTerrainMoveSpeedMultiplier(d => _terrainAt(d).MoveSpeedMultiplier);
            _encounter.SetSettlementCheck(clearance.IsInsideSettlement);
            // REQ: settlement-structures.md#城牆 — the party's creatures come and go through the gates.
            _encounter.SetRouteWaypoint(new WallRoutes(config, _layout).Via);
            _nearSettlement = d => clearance.IsInsideSettlement(d, DebrisSettlementMarginM);
            _encounter.SetWeatherProvider(WeatherAt);
            // REQ: weather.md#落雷 — region radius from the region count: a cap holding 1/N of the sphere has arc 2R/√N.
            _encounter.AttachLightning(setup.Seed, _weather.RegionAt, r => weatherPlan.Regions[r].Center,
                2f * config.Radius / math.sqrt(math.max(1, weatherPlan.Regions.Count)), StormAt);
            // REQ: destructibles.md#延燒 — spreading fire follows the rule-layer wind and is held back by rain and snow.
            _encounter.SetFireEnvironment(setup.Seed, FireWindAt, FireWetAt);
            // REQ: planet-world.md#地震噴發 — same regions as the weather; cracks only open on volcanic ground.
            _encounter.AttachQuakes(setup.Seed, _weather.RegionAt, r => weatherPlan.Regions[r].Center,
                2f * config.Radius / math.sqrt(math.max(1, weatherPlan.Regions.Count)), setup.PlanetType.Id == "lava_planet", VolcanicAt);
            if (objects != null)
            {
                // REQ: destructibles.md#影素材 — night where the object stands: the sun is below its local horizon.
                _encounter.AttachDestructibles(objects, _worldObjects, d => IsNight(d));
                _encounter.SetGrassCoverProvider(_worldObjects.HasGrassCover);
                _encounter.SetTreeCoverProvider(_worldObjects.HasTreeCover);
            }
            // REQ: combat.md#野生領域 (Q-C33) — wild creatures may target the character; 0 HP loses the run.
            ConfigureCrafting();
            _playerEquipment = EquipmentRules.Collect(0, setup.Equipment ?? Array.Empty<EquippedItem>(), _craftCatalog,
                EquipmentRules.PlayerGrips, balance.Grips);
            _playerWeaponTypeParam = MainHandWeaponTypeParam(setup.Equipment);
            _vitals = new PlayerVitals(EquipmentRules.ApplyPlayer(balance.Player, _playerEquipment));
            // REQ: combat.md#玩家角色的守 (Q-C75) — fixed at departure like the other equipment bonuses.
            int playerLevel = _progression.PlayerLevelOf(setup.PlayerExp);
            _encounter.AttachPlayer(_vitals,
                PlayerDefence.Compute(balance.PlayerBaseDefence, playerLevel, _playerEquipment.PlayerYinDefence),
                PlayerDefence.Compute(balance.PlayerBaseDefence, playerLevel, _playerEquipment.PlayerYangDefence));
            _encounter.SetPlayerEquipment(_playerEquipment.CreatureEffects, _playerEquipment.Weapons, _playerEquipment.PlayerHpPercent);
            _captureRng = new Pcg32(setup.Seed, 'K');
            // Own stream: drops must not shift capture or combat rolls, so the P2-12 XP regressions stay valid.
            _materialRng = new Pcg32(setup.Seed, 'D');
            // Own stream too: whether an enemy carries gear must not shift the material drops after it.
            _equipmentDropRng = new Pcg32(setup.Seed, 'G');

            var confIdMap = new int[_plan.Confrontations.Count];
            for (int c = 0; c < _plan.Confrontations.Count; c++)
            {
                RunConfrontation rc = _plan.Confrontations[c];
                confIdMap[c] = _encounter.RegisterConfrontation(rc.Kind, rc.Center);
            }

            for (int s = 0; s < _plan.Spawns.Count; s++)
            {
                RunSpawn spawn = _plan.Spawns[s];
                CreatureDef def = FindForm(wildPool, spawn.CreatureId);
                int level = _progression.WildLevel(D0Difficulty, _plan.Regions[spawn.Region].Tier, spawn.Role);
                if (_setup.IsBeginnerQuest && spawn.Role == SpawnRole.Boss)
                {
                    // REQ: beginner-quest.md (Stage 6) — juvenile boss fights alongside the rival in a 2vs2 tutorial battle.
                    ReserveBeginnerBossSpawn(s, def, level, spawn.Direction, spawn.Individual);
                    continue;
                }

                if (_setup.IsLobbyPlanet && spawn.Role == SpawnRole.Boss)
                {
                    // Mother Planet uses 4 tiered fixed wild BOSS lairs via LobbyPlanetPlanner.BuildWildBosses below.
                    continue;
                }

                EncounterUnit u;
                if (spawn.Role == SpawnRole.Boss)
                {
                    PlanetSize size = IsOverworldCradle ? PlanetSize.Asteroid : CurrentPlanetSize();
                    int bossLevel = IsOverworldCradle ? LobbyPlanet.CradleWildBossLevel : level;
                    EnemyDeploymentLoadout bossLoadout = BuildEnemyLoadout(def, (ulong)(s + 1) * 0x9E3779B97F4A7C15UL, size);
                    u = _encounter.AddBoss(def, bossLoadout.PartnerMoves, bossLoadout.PartnerTraits, spawn.Direction, bossLevel, spawn.Individual);
                    ApplyEnemyLoadout(u, bossLoadout, isStoryBoss: false);
                    _bossUnitIds.Add(u.Id);
                    _wild[u.Id] = new WildInfo { Spawn = s, Level = bossLevel, IsBoss = true, BossGroupId = 0 };

                    // REQ: 行星/超巨星的BOSS戰是雙打，捕捉時只能2擇1.
                    if (!IsOverworldCradle && size >= PlanetSize.Planet && wildPool.Count > 0)
                    {
                        CreatureDef buddyDef = PickSecondBossDef(wildPool, def);
                        float3 buddyDir = BesidePlayer(spawn.Direction, 1);
                        WildIndividual buddyInd = WildIndividual.Draw(buddyDef, _habitatAt(buddyDir),
                            WildIndividual.KeyFor(setup.Seed, (ulong)(_plan.Spawns.Count + 1000)));
                        EnemyDeploymentLoadout buddyLoadout = BuildEnemyLoadout(buddyDef, (ulong)(s + 2) * 0x9E3779B97F4A7C15UL, size);
                        EncounterUnit u2 = _encounter.AddBossFollower(u.Id, buddyDef, buddyLoadout.PartnerMoves, buddyLoadout.PartnerTraits,
                            buddyDir, bossLevel, buddyInd, waveOrder: 0);
                        ApplyEnemyLoadout(u2, buddyLoadout, isStoryBoss: false);
                        _wild[u2.Id] = new WildInfo { Spawn = s, Level = bossLevel, IsBoss = true, BossGroupId = 0 };
                        _bossUnitIds.Add(u2.Id);
                        CreateView(u2, SpawnRole.Normal);
                    }
                    CreateView(u, spawn.Role);
                    continue;
                }
                else
                {
                    u = spawn.ConfrontationId >= 0
                        ? _encounter.AddWildInConfrontation(def, null, spawn.Direction, level, spawn.Individual,
                            confIdMap[spawn.ConfrontationId], spawn.ConfrontationSide, spawn.ConfrontationOrder)
                        : _encounter.AddWild(def, null, spawn.Direction, level, spawn.Individual);
                }
                _wild[u.Id] = new WildInfo { Spawn = s, Level = level };
                CreateView(u, spawn.Role);
            }

            if (_setup.IsLobbyPlanet && wildPool.Count > 0)
            {
                IReadOnlyList<LobbyWildBossSpec> lobbyBosses = LobbyPlanetPlanner.BuildWildBosses(
                    config, _plan, _layout, wildPool, isLand, setup.Seed);
                for (int b = 0; b < lobbyBosses.Count; b++)
                {
                    LobbyWildBossSpec spec = lobbyBosses[b];
                    CreatureDef def = FindForm(wildPool, spec.CreatureId);
                    WildIndividual ind = WildIndividual.Draw(def, _habitatAt(spec.Direction),
                        WildIndividual.KeyFor(setup.Seed, (ulong)(_plan.Spawns.Count + 2000 + b * 2)));
                    EnemyDeploymentLoadout loadout = BuildEnemyLoadout(def, (ulong)(b + 1) * 0x9E3779B97F4A7C15UL, spec.TierSize);
                    EncounterUnit boss = _encounter.AddBoss(def, loadout.PartnerMoves, loadout.PartnerTraits,
                        spec.Direction, spec.Level, ind);
                    ApplyEnemyLoadout(boss, loadout, isStoryBoss: false);
                    if (spec.Overloaded)
                    {
                        _overloadUnlocked.Add(boss.Id);
                    }
                    _wild[boss.Id] = new WildInfo
                    {
                        Spawn = -1,
                        TreasureRegion = spec.Region,
                        Level = spec.Level,
                        IsBoss = true,
                        BossGroupId = spec.Index,
                    };
                    _bossUnitIds.Add(boss.Id);
                    CreateView(boss, SpawnRole.Boss);

                    if (spec.IsDoubleBattle && !string.IsNullOrEmpty(spec.BuddyCreatureId))
                    {
                        CreatureDef buddyDef = FindForm(wildPool, spec.BuddyCreatureId);
                        float3 buddyDir = BesidePlayer(spec.Direction, 1);
                        WildIndividual buddyInd = WildIndividual.Draw(buddyDef, _habitatAt(buddyDir),
                            WildIndividual.KeyFor(setup.Seed, (ulong)(_plan.Spawns.Count + 2000 + b * 2 + 1)));
                        EnemyDeploymentLoadout buddyLoadout = BuildEnemyLoadout(buddyDef, (ulong)(b + 10) * 0x9E3779B97F4A7C15UL, spec.TierSize);
                        EncounterUnit buddy = _encounter.AddBossFollower(boss.Id, buddyDef, buddyLoadout.PartnerMoves,
                            buddyLoadout.PartnerTraits, buddyDir, spec.Level, buddyInd, waveOrder: 0);
                        ApplyEnemyLoadout(buddy, buddyLoadout, isStoryBoss: false);
                        if (spec.Overloaded)
                        {
                            _overloadUnlocked.Add(buddy.Id);
                        }
                        _wild[buddy.Id] = new WildInfo
                        {
                            Spawn = -1,
                            TreasureRegion = spec.Region,
                            Level = spec.Level,
                            IsBoss = true,
                            BossGroupId = spec.Index,
                        };
                        _bossUnitIds.Add(buddy.Id);
                        CreateView(buddy, SpawnRole.Normal);
                    }
                }
            }

            // REQ: planet-world.md (Q-W3) — treasure rooms hold a guarding elite alongside the breakable chest.
            if (_dungeon != null && wildPool.Count > 0)
            {
                for (int r = 0; r < _dungeon.Rooms.Count; r++)
                {
                    if (_dungeon.Rooms[r] != RoomRole.Treasure)
                    {
                        continue;
                    }

                    CreatureDef guardDef = wildPool[r % wildPool.Count];
                    int guardLevel = _progression.WildLevel(D0Difficulty, _plan.Regions[r].Tier, SpawnRole.Elite);
                    float3 guardDir = BesidePlayer(_plan.Regions[r].Center, r);
                    // Keys after the plan's spawn indices, so a guard's draws never coincide with a spawn's stream.
                    WildIndividual guardEco = WildIndividual.Draw(guardDef, _habitatAt(guardDir),
                        WildIndividual.KeyFor(setup.Seed, (ulong)(_plan.Spawns.Count + r)));
                    EncounterUnit guard = _encounter.AddWild(guardDef, null, guardDir, guardLevel, guardEco);
                    _wild[guard.Id] = new WildInfo { Spawn = -1, TreasureRegion = r, Level = guardLevel };
                    CreateView(guard, SpawnRole.Elite);
                }
            }

            var roster = new List<int>();
            for (int i = 0; i < setup.Party.Count; i++)
            {
                CreatureDef def = setup.Party[i];
                EncounterUnit u = AddEquippedPartyCreature(i);
                roster.Add(u.Id);
                _partyUnits.Add(u.Id);
                CreateView(u, SpawnRole.Normal);
            }

            if (roster.Count > 0)
            {
                _team = new TeamState(roster, balance.SwitchCooldownMs);
                _team.SetPool(roster.GetRange(0, math.min(roster.Count, 4)));
                _encounter.SetPlayerHpPool(_team.Pool);
            }
            ConfigureJournal();
            ConfigureBeginnerQuest();
            ConfigureBeginnerVillage(toonShader);
            ConfigureTrial(wildPool, terrainMaterial, toonShader, scenery?.Props);
            ConfigureLobbyGatekeepers(toonShader);
            ConfigureMainWorldNpcs(toonShader);
            ConfigureStarRifts(toonShader);
            if (_rig != null && _rig.Character != null)
            {
                _rig.Character.SetCeilingProvider(surface.CeilingAltitude);
            }

            UpdateEnvironment(PlayerPosition());
        }

        private void Update()
        {
            if (_ended || _rig == null)
            {
                return;
            }

            if (!_started)
            {
                if (_rig.TrySpawn(_actions))
                {
                    _started = true;
                    ApplyResumeCheckpointIfAny();
                    SummonOpening();
                    UpdateBgm();
                }

                return;
            }

            TickCheckpoints();

            // Unscaled and ahead of the journal-pause return: rumble and slow-mo must still time out while paused.
            _hitFeel?.Update(Time.unscaledDeltaTime);
            // Combat time stands still while the ground under a dungeon gate swap has no colliders yet.
            if (StepTrialTransit())
            {
                SyncViews();
                return;
            }
            if (ReadJournalInput()) return;
            ReadInput();
            TickLightning(Time.deltaTime);
            TickSea(Time.deltaTime);
            TickDive(Time.deltaTime);
            _accumulator += Time.deltaTime * 1000f;
            int steps = 0;
            while (_accumulator >= TickMs && steps++ < 5)
            {
                _accumulator -= TickMs;
                StepCombat();
                if (_ended)
                {
                    return;
                }
            }

            if (steps > 5)
            {
                _accumulator = 0f; // a long hitch drops time rather than spiralling (fixed-step catch-up cap)
            }

            if (_feedback != null)
            {
                _encounter.CopyActiveFields(_activeFieldsBuffer, _nowMs);
                _feedback.Update(Time.deltaTime, _activeFieldsBuffer, _rig.Config);
            }

            SyncViews();
            UpdateFleeingViews(Time.deltaTime);
            if (_trial != null)
            {
                SyncTrialMaster();
            }
        }

        private void SummonOpening()
        {
            if (_team == null)
            {
                _mainId = CombatAi.NoTarget;
                return;
            }

            float3 player = PlayerPosition();
            for (int i = 0; i < _team.Pool.Count && _team.Active.Count < 2; i++)
            {
                int id = _team.Pool[i];
                if (_team.Summon(id, _nowMs) == TeamResult.Ok)
                {
                    _encounter.Field(id, BesidePlayer(player, i), false, _nowMs);
                }
            }

            _mainId = _team.Active.Count > 0 ? _team.Active[0] : CombatAi.NoTarget;
            if (_setup.IsBeginnerQuest && _bqTracker != null && _bqTracker.Stage == BeginnerQuestStage.FriendBattleTutorial)
            {
                StartBeginnerFriendBattle(player);
            }
        }

        private WeatherProfile WeatherAt(float3 direction, long nowMs) =>
            _setup.IsBeginnerQuest || TrialInside ? WeatherProfiles.For(WeatherKind.Clear) : _weather.ProfileAt(direction, nowMs);

        private WeatherControlResult TryControlWeather(WeatherKind kind)
        {
            float3 player = PlayerPosition();
            float3 direction = _rig.Config.ToDirection(player);
            int region = _weather.RegionAt(direction);
            bool native = WeatherProfiles.IsExotic(kind) && _weather.IsNativeExotic(direction, kind);
            WeatherControlResult result = _weatherControl.TryApply(region, kind, _nowMs, _utilityModifiers.CanWeatherControl,
                native, _weather.IsIndoor(direction));
            if (result == WeatherControlResult.Applied) UpdateEnvironment(player);
            return result;
        }

        private WeatherControlResult TryDispelExotics()
        {
            float3 player = PlayerPosition();
            int region = _weather.RegionAt(_rig.Config.ToDirection(player));
            WeatherControlResult result = _weatherControl.TryDispelExotics(region, _nowMs, _utilityModifiers.CanWeatherControl);
            if (result == WeatherControlResult.Applied) UpdateEnvironment(player);
            return result;
        }

        // REQ: planet-world.md#海浪 — every frame (not per tick): swells move continuously. Follows the eased heading the
        // grass bends to, so the sea and the meadow never disagree about the wind.
        private void TickSea(float dt)
        {
            if (_sea == null || _atmosphere == null) return;
            float3 player = PlayerPosition();
            float3 direction = _rig.Config.ToDirection(player);
            PlanetFrame frame = PlanetFrame.FromUp(direction);
            float heading = _atmosphere.WindHeadingRad;
            float3 downwind = frame.East * math.cos(heading) + frame.North * math.sin(heading);
            WeatherState s = _playerWeatherState;
            float wind = TrialInside ? 0f : math.saturate(math.max(0.12f, math.max(s.WindPermille, s.ThunderPermille) / 1000f) + 0.35f * _playerGust);
            _sea.Step(_rig.Config.ToWorld(direction, PlanetLook.SeaLevelM), direction, downwind, wind, _playerGust, dt);
            _sea.Publish(_playerGust);
            if (_surface == null || TrialInside) return;
            _groundAltitudeOrZero ??= _surface.GroundAltitude;
            _spray.Tick(dt, _rig.Config, player, downwind, _sea, _groundAltitudeOrZero, PlanetLook.SeaLevelM);
        }

        // REQ: planet-world.md 潛水視覺 — measured at the camera against the swell above it, so a wave washing over a
        // low camera dunks the view for a moment the way a real one would.
        private void TickDive(float dt)
        {
            if (_underwater == null || _atmosphere == null) return;
            Transform camera = _rig.Camera.transform;
            float3 eye = camera.position;
            float3 direction = _rig.Config.ToDirection(eye);
            float surface = PlanetLook.SeaLevelM + _sea.HeightAt(_rig.Config.ToWorld(direction, PlanetLook.SeaLevelM));
            float depth = TrialInside ? 0f : surface - _rig.Config.Altitude(eye);
            _atmosphere.SetUnderwater(depth, _shallowWater, _deepWater);
            float3 toSun = -(float3)_rig.Sun.transform.forward;
            float daylight = math.saturate((math.dot(direction, toSun) + 0.05f) / 0.3f);
            // Indoors the floor sits below sea level: no sea there, so no caustics on dungeon floors.
            float seaRadius = TrialInside ? 0f : _rig.Config.Radius + PlanetLook.SeaLevelM;
            _underwater.Tick(dt, _rig.Config, camera, PlayerPosition(), depth, seaRadius, toSun, daylight);
        }

        private void TickLightning(float dt)
        {
            if (_lightning == null || _atmosphere == null) return;
            float3 direction = _rig.Config.ToDirection(PlayerPosition());
            float thunder = TrialInside ? 0f : _playerWeatherState.ThunderPermille / 1000f;
            // Cached delegate: a method group here would allocate every frame.
            _groundAltitudeAt ??= BoltGround;
            float shake = _lightning.Tick(dt, _rig.Config, direction, thunder, _groundAltitudeAt);
            if (shake > 0f) _hitFeel?.PlayEnvironmentShake(shake);
            _atmosphere.SetStorm(_stormDarkness, _lightning.Flash);
        }

        // REQ: weather.md#落雷 — open sky only: no strikes in indoor dungeons, trials inside, or the cradle planet's tutorial.
        private int2 StormAt(float3 direction, long timeMs)
        {
            if (_setup.IsBeginnerQuest || TrialInside || _weather.IsIndoor(direction)) return int2.zero;
            WeatherState state = _weather.StateAt(direction, timeMs);
            int ion = state.Exotic == WeatherKind.IonStorm ? state.ExoticStrengthPermille : 0;
            return new int2(state.ThunderPermille, ion);
        }

        private bool VolcanicAt(float3 direction)
        {
            if (_setup.IsBeginnerQuest || TrialInside || _weather.IsIndoor(direction) || _rig.IsSea(direction)) return false;
            if (_setup.PlanetType.Id == "lava_planet") return true;
            return _terrainAt(direction).Id is "volcano" or "volcano_foothills" or "rift_valley";
        }

        private int2 FireWindAt(float3 direction, long timeMs)
        {
            if (TrialInside || _weather.IsIndoor(direction)) return int2.zero;
            return new int2(_weather.WindHeadingAt(direction, timeMs), _weather.StateAt(direction, timeMs).WindPermille);
        }

        private int FireWetAt(float3 direction, long timeMs)
        {
            if (TrialInside || _weather.IsIndoor(direction)) return 0;
            WeatherState state = _weather.StateAt(direction, timeMs);
            return math.max(state.RainPermille, state.SnowPermille);
        }

        private void DrawFires(float3 player)
        {
            if (_fireView == null || _objectTable == null || _worldObjects == null) return;
            _burning.Clear();
            for (int i = 0; i < _objectTable.Count; i++)
            {
                if (!_objectTable.IsBurning(i)) continue;
                long id = _objectTable.IdOf(i);
                float radius = _worldObjects.TryGet(id, out DestructibleCandidate c) ? c.HitRadiusM : 0.6f;
                _burning.Add(new FireView.Burning
                {
                    Id = id, Center = _objectTable.CenterOf(i), RadiusM = radius,
                    Kind = FireRules.KindOf(_objectTable.CompositionOf(i)),
                });
            }

            _burnFocus = player;
            _byPlayerDistance ??= (a, b) => math.distancesq(a.Center, _burnFocus).CompareTo(math.distancesq(b.Center, _burnFocus));
            if (_burning.Count > 1) _burning.Sort(_byPlayerDistance);
            float3 direction = _rig.Config.ToDirection(player);
            float3 downwind = WindField.Tangent(direction, _weather.WindHeadingAt(direction, _nowMs));
            float darkness = IsNight(direction) ? 1f : _stormDarkness * 0.6f;
            _fireView.Sync(_burning, _rig.Config, downwind, _playerWeatherState.WindPermille / 1000f, darkness, TickMs / 1000f);
        }

        private void DrawQuakes(float3 player)
        {
            if (_quakeView == null || _encounter == null) return;
            _groundAltitudeAt ??= BoltGround;
            float3 direction = _rig.Config.ToDirection(player);
            float darkness = IsNight(direction) ? 1f : _stormDarkness * 0.6f;
            float shake = _quakeView.Sync(_encounter.Quakes, _encounter.PendingBombs, _rig.Config, _groundAltitudeAt, _nowMs,
                player, _weather.RegionAt(direction), darkness, TickMs / 1000f);
            if (shake > 0f) _hitFeel?.PlayEnvironmentShake(shake);
            if (_fireView == null) return;
            foreach (VolcanicBomb bomb in _encounter.LandedBombs)
            {
                float ground = _groundAltitudeAt(bomb.Direction);
                float3 at = _rig.Config.ToWorld(bomb.Direction, ground);
                _fireView.Blast(at, bomb.Direction);
                _fireView.Scorch(at, bomb.Direction, QuakeSchedule.BombRadiusM * 0.6f, FireKind.Lava);
            }
        }

        // REQ: destructibles.md#延燒 — a kerosene blast flashes; anything that burnt down leaves scorched ground.
        private void FireAftermath(in ObjectEvent ev)
        {
            if (_fireView == null || !_worldObjects.TryGet(ev.ObjectId, out DestructibleCandidate c)) return;
            float3 up = _rig.Config.ToDirection(c.Center);
            if ((ev.Reactions & ObjectReaction.Blasted) != 0) _fireView.Blast(c.Center, up);
            if (ev.Kind != ObjectEventKind.Destroyed || ev.Cause != DestroyCause.Burnt) return;
            float ground = _surface != null ? _surface.GroundAltitude(up) : 0f;
            _fireView.Scorch(_rig.Config.ToWorld(up, ground), up, math.max(0.4f, c.HitRadiusM), FireRules.KindOf(c.Composition));
        }

        private void DrawStrikes(float3 playerDirection)
        {
            if (_lightning == null || _encounter == null) return;
            _groundAltitudeAt ??= BoltGround;
            foreach (LightningStrike strike in _encounter.LandedStrikes)
                _lightning.StrikeAt(_rig.Config, strike.Direction, playerDirection, _groundAltitudeAt);
            _warningDirections.Clear();
            _warningProgress.Clear();
            foreach (LightningStrike strike in _encounter.PendingStrikes)
            {
                _warningDirections.Add(strike.Direction);
                _warningProgress.Add(1f - (strike.LandsAtMs - _nowMs) / (float)LightningSchedule.WarningMs);
            }

            _lightning.ShowWarnings(_rig.Config, _warningDirections, _warningProgress, _groundAltitudeAt);
        }

        // Bolts over the sea end on the water, not on the sea floor.
        private float BoltGround(float3 direction)
        {
            float ground = _surface != null ? _surface.GroundAltitude(direction) : 0f;
            return _hasOcean ? math.max(ground, PlanetLook.SeaLevelM) : ground;
        }

        // Presentation: how deep under a cyclone's cloud shield a point is (0 outside, 1 near the eye wall).
        private float CycloneCover(float3 direction)
        {
            float cover = 0f;
            foreach (WindVortex v in _vortexScratch)
            {
                if (v.Kind != VortexKind.Cyclone) continue;
                float r = math.distance(direction, v.Center) * _rig.Config.Radius;
                float shield = 1f - math.smoothstep(0.35f * v.OuterM, 0.85f * v.OuterM, r);
                // The eye is clear.
                shield *= math.smoothstep(0.5f * v.CoreM, v.CoreM, r);
                cover = math.max(cover, shield * v.PeakPermille / 1000f);
            }

            return cover;
        }

        private void UpdateEnvironment(float3 player)
        {
            float3 direction = _rig.Config.ToDirection(player);
            _playerTerrain = _terrainAt(direction);
            _playerAltitudeM = _rig.Config.Altitude(player);
            float groundAltM = _surface != null ? _surface.GroundAltitude(direction) : _playerAltitudeM;
            // Indoors there is no sea: the flat floor sits at altitude 0, below the planet's sea level.
            _playerWaterDepthM = _hasOcean && !TrialInside && (_rig.IsSea(direction) || groundAltM < PlanetLook.SeaLevelM)
                ? math.max(0f, PlanetLook.SeaLevelM - groundAltM)
                : 0f;
            _playerWeather = WeatherAt(direction, _nowMs);
            WeatherState state = _weather.StateAt(direction, _nowMs);
            _playerWeatherState = state;
            bool volcanic = _setup.PlanetType.Id == "lava_planet" || _playerTerrain.Id is "volcano" or "volcano_foothills";
            // REQ: weather.md#風向 — one rule-layer wind field drives grass, trees, particles and debris together. The
            // shaders take the prevailing heading and add each vortex's swirl per vertex; particles take the local wind.
            WindSample windHere = _weather.WindAt(direction, _nowMs);
            int heading = windHere.HeadingTenths;
            float vortex = TrialInside ? 0f : windHere.VortexPermille / 1000f;
            _vortexScratch.Clear();
            if (!TrialInside) _weather.VorticesAround(direction, _nowMs, VortexViewReachM, _vortexScratch);
            _atmosphere.SetVortices(_vortexScratch, direction);
            _vortexView?.Sync(_vortexScratch, _rig.Config, player, _groundAltitudeAt ??= BoltGround);
            float gust = TrialInside ? 0f : math.max(_weather.GustAt(direction, _nowMs) / 1000f, vortex * 0.8f);
            _playerGust = gust;
            if (_weatherView != null)
            {
                bool foliage = _worldObjects != null && _worldObjects.HasFoliage(direction, DebrisFoliageReachM);
                bool settlement = _nearSettlement != null && _nearSettlement(direction);
                _weatherView.Apply(player, PlanetFrame.FromUp(direction), state, volcanic, WindField.Tangent(direction, heading),
                    gust, foliage, settlement);
            }

            float cloud = math.max(_baseCloud, state.CloudsPermille / 1000f);
            float storm = math.max(math.max(state.RainPermille, state.SnowPermille), math.max(state.SandPermille, state.ThunderPermille)) / 1000f;
            _atmosphere.SetWindHeading(TrialInside ? heading : _weather.PrevailingHeadingAt(direction, _nowMs));
            // Under a cyclone's bands the sky closes in even when the local weather vector is fair.
            float cyclone = TrialInside ? 0f : CycloneCover(direction);
            cloud = math.max(cloud, cyclone);
            _atmosphere.SetWeather(math.lerp(cloud, 0.96f, storm),
                _baseWind + 1.4f * math.max(storm, state.WindPermille / 1000f) + 1.6f * gust);
            // A violent gust is felt as well as seen (weather.md#風向 暴風碎片).
            if (gust > 0.7f && !TrialInside) _hitFeel?.PlayEnvironmentShake(0.03f * (gust - 0.7f) / 0.3f);
            _stormDarkness = TrialInside ? 0f : math.saturate(math.max(math.max(state.RainPermille, state.ThunderPermille) / 1000f,
                cyclone * 0.7f));
            _atmosphere.SetSimulationTime(_nowMs);
            // REQ: vision.md#美術投資 第 4 項 — indoors the dungeon keeps its own air (DungeonAtmosphere): no height fog, no shafts.
            _atmosphere.SetFogMedium(_fogMediumForTests ?? (TrialInside ? FogMedium.None : FogMedium.FromWeather(state)));
            ApplyPlayerEnvironment();
            _atmosphere.SetVisibilityRadius(_playerWeather.PlayerVisibilityRadiusM);
        }

        private bool _playerRootedByShield;

        private void ApplyPlayerEnvironment()
        {
            if (_rig == null || _rig.Character == null) return;
            float terrain = _utilityModifiers.IgnoresTerrainSlow ? math.max(1f, _playerTerrain.MoveSpeedMultiplier) : _playerTerrain.MoveSpeedMultiplier;
            float sprint = _utilityModifiers.IgnoresTerrainSlow ? math.max(1f, _playerTerrain.SprintSpeedMultiplier) : _playerTerrain.SprintSpeedMultiplier;
            float acceleration = _utilityModifiers.IgnoresTerrainSlow ? math.max(1f, _playerTerrain.GroundAccelerationMultiplier) : _playerTerrain.GroundAccelerationMultiplier;
            // REQ: weather.md#地表累積 — water, snow, sand or ash on the ground slows walking, sprinting and jumping alike.
            float ground = _playerWeather.PlayerGroundMultiplier;
            WaterAccessResult water = SpatialTraversalRules.EvaluateWaterAccess(_utilityModifiers, math.max(0f, _playerWaterDepthM));
            AltitudeAccessResult altitude = SpatialTraversalRules.EvaluateAltitudeAccess(_utilityModifiers, _rig.Config.Radius, math.max(0f, _playerAltitudeM));
            float wadeScale = _hasOcean && _playerWaterDepthM > 0.05f && _playerWaterDepthM <= FieldUtilityRules.DiveDepthThresholdM &&
                              !_utilityModifiers.CanSwim && !_utilityModifiers.CanDive
                ? water.SurfaceSpeedPermille / 1000f
                : 1f;
            _rig.Character.SetTerrainModifiers(
                terrain * wadeScale * _utilityModifiers.MoveSpeedPermille / 1000f * _playerWeather.PlayerMoveSpeedMultiplier * ground * (1f + _playerEquipment.PlayerSpeedPercent * 0.01f),
                sprint * wadeScale * _utilityModifiers.MoveSpeedPermille / 1000f * _playerWeather.PlayerSprintSpeedMultiplier * ground * (1f + _playerEquipment.PlayerSpeedPercent * 0.01f), acceleration);
            _rig.Character.SetJumpHeightMultiplier(ground);
            bool enforceWater = _hasOcean && (_playerWaterDepthM > 0f || _playerAltitudeM <= PlanetLook.SeaLevelM + 0.5f);
            _rig.Character.SetTraversalEnvelope(new TraversalEnvelope(
                altitude.CanLiftOff,
                altitude.MaxAltitudeM,
                altitude.AirSpeedPermille / 1000f,
                water.CanCrossSurface && (_utilityModifiers.CanSwim || _utilityModifiers.CanDive),
                water.CanSubmerge,
                PlanetLook.SeaLevelM,
                FieldUtilityRules.DiveDepthThresholdM,
                water.SurfaceSpeedPermille / 1000f,
                water.UnderwaterSpeedPermille / 1000f,
                enforceWater));
        }

        private void StepCombat()
        {
            _nowMs += TickMs;
            _worldObjects?.StepField(_nowMs);
            float3 player = PlayerPosition();
            _fieldView?.Sync(_nowMs, player, 180f);
            _cropView?.Sync(player);
            UpdateEnvironment(player);
            TrackWalk(player);
            // SOL P2-12 R3-02: a switch made by input since the last tick must count before this tick's region payout.
            RecordAppearances();
            UpdateRegion(player);
            StepWildPresence();
            StepLobbyGatekeepers(player);
            StepMainWorldNpcs(player);
            StepStarRifts(player);
            StepTrial(player);
            if (_nowMs >= _nextAffixMs)
            {
                _nextAffixMs = _nowMs + AffixRefreshMs;
                ApplyAffixes(player);
            }

            // SOL P2-12 R3-01: XP earned out of combat (capture input, region step) must level up before a new battle
            // can start this tick; otherwise the growth would wait for that battle to end.
            ApplyLevelUps();
#if UNITY_EDITOR || UNITY_INCLUDE_TESTS
            BeforeTickForTests?.Invoke();
#endif
            // REQ: combat.md (Q-C33) — Space / Gamepad West triggers player roll.
            if (_rollRequested)
            {
                _rollRequested = false;
                if (_vitals.TryRoll(_nowMs, _playerWeather, _foodBuffs.GetRollCooldownModPercent(_nowMs)) == RollResult.Ok)
                {
                    _lastRollAtMs = _nowMs;
                    NotifyBeginnerAdventureControl();
                }
            }

            // REQ: combat.md (Q-C12) — Overload command for the main Adult creature during combat.
            if (_overloadRequested)
            {
                _overloadRequested = false;
                if (_team != null && _mainId >= 0 &&
                    _encounter.TryTriggerOverload(_mainId, _team.InCombat, _overloadUnlocked.Contains(_mainId)) == OverloadResult.Ok)
                {
                    EncounterUnit overloaded = _encounter.Units[_mainId];
                    float3 up = _rig.Config.ToDirection(overloaded.Position);
                    string label = _copy.Ui("ui.hud.overload_active");
                    _feedback?.ShowOverload(overloaded.Position, overloaded.Forward, up, overloaded.BodyRadiusM, label);
                    Toast($"{_copy.Name(overloaded.Def.Id)} {label}");
                }
            }

            float3 playerUp = _rig.Config.ToDirection(player);
            float3 velocity = _rig.Character.Velocity;
            _populace?.Step(_nowMs, TickMs);
            if (_trainers != null)
            {
                if ((_team == null || !_team.InCombat) && !_encounter.HasActiveTrainerBattle && !HasActiveBeginnerTrainerBattle && _activeEncounterTrainerId < 0 &&
                    !TrialInside)
                {
                    _trainers.Step(_nowMs, TickMs);
                    TrainerPursuitResult pursuit = _trainers.StepPursuit(playerUp, _rig.Config.Radius, TickMs, out int trainerIdx);
                    if (pursuit == TrainerPursuitResult.Spotted && trainerIdx >= 0)
                    {
                        string profName = _copy.Ui("ui.trainer.prof." + _trainers.Trainers[trainerIdx].ProfessionId);
                        Toast(_copy.Ui("ui.trainer.spotted").Replace("{trainer}", profName));
                    }
                    else if (pursuit == TrainerPursuitResult.Evaded && trainerIdx >= 0)
                    {
                        string profName = _copy.Ui("ui.trainer.prof." + _trainers.Trainers[trainerIdx].ProfessionId);
                        Toast(_copy.Ui("ui.trainer.evaded").Replace("{trainer}", profName));
                    }
                    else if (pursuit == TrainerPursuitResult.Engaged && trainerIdx >= 0)
                    {
                        StartWanderingTrainerBattle(trainerIdx);
                    }
                }
                else if (_trainers.PursuingTrainer >= 0)
                {
                    _trainers.CancelPursuit();
                }
            }
            _encounter.SetPlayerMoveSpeedMs(math.length(velocity - playerUp * math.dot(velocity, playerUp)));
            if (_rig != null && _rig.Character != null &&
                _rig.Character.TickStandUpAction(_nowMs, out PostureActionKind readyAction))
            {
                if (readyAction == PostureActionKind.Attack && _pendingCastSlot >= 0)
                {
                    int slot = _pendingCastSlot;
                    int targetId = _pendingCastTargetId;
                    _pendingCastSlot = -1;
                    float3 fwd = (float3)_rig.Character.transform.forward;
                    _encounter.TryPlayerCast(slot, targetId, player, fwd, _nowMs);
                }
                else if (readyAction == PostureActionKind.Capture && _pendingCaptureAfterStandUp)
                {
                    _pendingCaptureAfterStandUp = false;
                    TryCapture();
                }
            }

            if (_rig != null && _rig.Character != null) _encounter.SetPlayerForward((float3)_rig.Character.transform.forward);
            _encounter.Tick(_nowMs, TickMs, player, _command, _mainId);
            // REQ: combat.md#格擋 (Q-A41) — a planted pavise roots the character until the guard drops.
            bool rooted = _encounter.IsPlayerRooted;
            if (rooted != _playerRootedByShield && _rig != null && _rig.Input != null && _rig.Character != null)
            {
                _playerRootedByShield = rooted;
                if (rooted) _rig.Character.SetInput(Vector2.zero, _rig.CameraRig.Heading, false, false);
                _rig.Input.SuppressCharacterInput = rooted;
            }

            if (_encounter.PlayerMasterMode)
            {
                if (_encounter.ActivePlayerMoveSetUnitId >= 0)
                {
                    _mainId = _encounter.ActivePlayerMoveSetUnitId;
                }

                if (_encounter.TryConsumePlayerDash(out float3 dashPos) && _rig != null && _rig.Character != null)
                {
                    _rig.Character.Teleport(new Vector3(dashPos.x, dashPos.y, dashPos.z));
                    player = dashPos;
                }
            }

            if (_characterAnimDriver != null)
            {
                _characterAnimDriver.SetCombatState(_encounter.PlayerMasterMode, _encounter.IsPlayerBlocking,
                    _vitals.IsRolling(_nowMs), false, _encounter.IsPlayerGuardBroken(_nowMs));
                _characterAnimDriver.SetWeaponAnimGroup((int)_encounter.PlayerWeaponAnimGroup);
                _characterAnimDriver.SetWeaponType(_playerWeaponTypeParam);
            }
            DrawStrikes(_rig.Config.ToDirection(player));
            DrawFires(player);
            DrawQuakes(player);
            ApplyObjectEvents();
            CollectGroundPickups(player);
            CollectHarvestPiles(player);
            ApplyPlayerPush();
            ValidateLock(player);
            UpdateInteraction(PlayerPosition());
            bool engaged = _team != null && AnyEngaged();
            if (engaged && !_team.InCombat)
            {
                BeginCombat();
            }

            RecordAppearances();

            bool playerDowned = false;
            _feelBatchCount = 0;
            foreach (EncounterEvent ev in _encounter.Events)
            {
                DispatchCombatFeedback(ev, player);
                if (ev.Kind == EncounterEventKind.Cast)
                {
                    if (ev.SourceId == Encounter.PlayerCharacterId)
                    {
                        if (_characterAnimDriver != null)
                        {
                            _characterAnimDriver.SetWeaponAnimGroup((int)_encounter.LastPlayerCastAnimGroup);
                            if (_encounter.LastPlayerCastWasGuardAttack)
                            {
                                _characterAnimDriver.TriggerBlockAttack();
                            }
                            else
                            {
                                _characterAnimDriver.TriggerAttack();
                            }
                        }
                        if (_mainId >= 0 && _mainId < _encounter.Units.Count)
                        {
                            EncounterUnit activeSrc = _encounter.Units[_mainId];
                            if (ev.Slot >= 0 && ev.Slot < activeSrc.Moves.Count)
                                _outcome.Codex.Record(CodexEvent.SkillSeen, activeSrc.Moves[ev.Slot].Id);
                        }
                    }
                    else if (ev.SourceId >= 0 && ev.SourceId < _encounter.Units.Count)
                    {
                        EncounterUnit caster = _encounter.Units[ev.SourceId];
                        if (math.distancesq(caster.Position, player) <= Encounter.DisengageRadiusM * Encounter.DisengageRadiusM)
                            _outcome.Codex.Record(CodexEvent.SkillSeen, caster.Moves[ev.Slot].Id);
                    }
                }
                else if (ev.Kind == EncounterEventKind.MoveSetSwitched)
                {
                    if (ev.SourceId == Encounter.PlayerCharacterId && ev.TargetId >= 0 && ev.TargetId < _encounter.Units.Count)
                    {
                        _mainId = ev.TargetId;
                        if (_characterAnimDriver != null) _characterAnimDriver.TriggerMoveSetSwitch();
                    }
                }
                if (ev.Kind == EncounterEventKind.Faint)
                {
                    OnFaint(ev.TargetId);
                }
                else if (ev.Kind == EncounterEventKind.PlayerDowned)
                {
                    playerDowned = true;
                }
            }

            FlushHitFeel();

#if UNITY_EDITOR || UNITY_INCLUDE_TESTS
            // Test seam: empty in play. A knock-out a test produced out of band settles exactly like a Tick event.
            for (int i = 0; i < _injectedFaints.Count; i++)
            {
                OnFaint(_injectedFaints[i]);
            }

            _injectedFaints.Clear();
#endif

            if (!engaged && _team != null && _team.InCombat)
            {
                _team.EndCombat();
                _encounter.EndCombatOverload();
                bool wasReturned = _returnedToPlayer;
                _returnedToPlayer = false;
                _quickWheelOpen = false;
                if (wasReturned)
                {
                    RefillField(player);
                }

                UpdateDirectControlState();
            }

            if (playerDowned)
            {
                if (TryRecoverBeginnerWipeout() || TryRecoverLobbyWipeout())
                {
                    return;
                }

                // Q-C33 (2026-11-10): Downed settles the run as a defeat; captures, XP and materials earned so far
                // (including knock-outs in this same tick, paid above) still return to the lobby (RunOutcome).
                End(false, false);
                return;
            }

            ApplyLevelUps();

            RefillField(player);
            ExpireKnockedOut();
            StepBeginnerVillage(player);
            StepBeginnerQuest();
            CheckEnd();
        }

        private void OnFaint(int unitId)
        {
            EncounterUnit u = _encounter.Units[unitId];
            // SOL P2-12 R1: a battle whose only enemy falls on its first tick is no longer "engaged" after Tick, so the
            // combat start above never ran; open it here or the knockout would be paid with the previous battle's record.
            if (_team != null && !_team.InCombat)
            {
                BeginCombat();
                RecordAppearances();
            }

            if (u.Side == EncounterSide.Player)
            {
                if (unitId == _bqFriendAllyUnitId)
                {
                    _encounter.Unfield(unitId);
                    return;
                }

                if (_team != null)
                {
                    _team.Faint(unitId);
                }
                if (u.Fielded)
                {
                    _encounter.Unfield(unitId);
                }
                if (_mainId == unitId)
                {
                    _mainId = _team != null && _team.Active.Count > 0 ? _team.Active[0] : CombatAi.NoTarget;
                    UpdateDirectControlState();
                }

                return;
            }

            // REQ: trainer-battles.md#共用規則 — a trainer's creature is never a capture target and pays the trainer pool.
            if (u.IsTrainerOwned)
            {
                Reward(XpSource.Trainer, u.Level, false, new HashSet<int>(_appeared));
                TryDropEnemyEquipment(unitId);
                return;
            }

            WildInfo w = _wild[unitId];
            w.KnockedOutAtMs = _nowMs;
            SpawnRole role = RoleOf(w);
            if (role == SpawnRole.Boss && IsDoubleBossGroup(w.BossGroupId) && _claimedBossGroups.Contains(w.BossGroupId))
            {
                Toast("雙打 BOSS 僅能 2 擇 1 收服");
                return;
            }
            // The capture of this creature settles later but belongs to this battle's participants (per-event record).
            w.AppearedAtKnockout = new HashSet<int>(_appeared);
            // REQ: option A — a boss pays only its boss pool, never a second wild-defeat pool.
            Reward(role == SpawnRole.Boss ? XpSource.Boss : XpSource.Wild, w.Level, role == SpawnRole.Elite,
                w.AppearedAtKnockout);
            if (w.Spawn >= 0)
            {
                _quest.OnKnockedOut(w.Spawn, RunPlanner.MainElement(u.Def));
                PayQuest(w.AppearedAtKnockout);
            }
            if (role != SpawnRole.Boss)
            {
                NotifyBeginnerWildDefeated();
            }
            // REQ: planet-world.md#地表地牢 — the key elite's knock-out opens the boss room for the rest of the run.
            if (_dungeon != null && w.Spawn == _dungeon.KeySpawn && _surface.LocksClosed)
            {
                _surface.LocksClosed = false;
                _dungeonView?.OpenLocks();
                Toast(_copy.Ui("ui.hud.gate_open"));
            }

            if (role == SpawnRole.Boss && AllBossesKnockedOut(w.BossGroupId))
            {
                if (!_setup.IsLobbyPlanet && !IsOverworldCradle && !w.IsDungeonBoss)
                {
                    _bossDownAtMs = _nowMs;
                    _surfaceBossDefeated = true;
                }

                TryEmitCheckpoint(SaveCheckpointKind.OverworldAuto);
                Toast(_copy.Ui("ui.hud.knocked_out"));
                UpdateBgm();
            }

            // REQ: creatures.md#進化 (Q-C32 B) — one roll per spawn; the flag also stops a re-sent faint from paying twice.
            if (!w.Dropped)
            {
                w.Dropped = true;
                // REQ: combat-feel.md#地城氛圍 — only advanced-terrain dungeons burst and spray; the surface stays as is.
                bool dungeonFx = _feedback != null && _trial != null && _trial.InteriorUnits.Contains(unitId);
                float3 koUp = _rig.Config.ToDirection(u.Position);
                if (dungeonFx)
                {
                    _feedback.ShowKnockoutBurst(u.Position, u.Forward, koUp, u.BodyRadiusM,
                        PlaceholderCreatureViewFactory.ColorOf(RunPlanner.MainElement(u.Def)));
                }

                if (role == SpawnRole.Boss)
                {
                    if (AllBossesKnockedOut(w.BossGroupId))
                    {
                        _outcome.EggProgressPpm += EggProgress.Boss(EggHatchConfig, _utilityModifiers.HasEggHatchBoost);
                    }
                    TryDropEnemyEquipment(unitId);
                }

                if (_drops.TryRoll(role, _plan.Elements.Elements, _plan.Elements.Percents, ref _materialRng,
                    _utilityModifiers.DropRateBonusPercent + _foodBuffs.GetDropRateBonusPercent(_nowMs),
                    math.max(1, _utilityModifiers.PickupMultiplier), out MaterialStack drop))
                {
                    _outcome.Materials.Add(drop);
                    if (dungeonFx)
                    {
                        _feedback.ShowLootSpray(u.Position, u.Forward, koUp, u.BodyRadiusM, 2 + drop.Qty,
                            new Color(1f, 0.8f, 0.32f));
                    }

                    string msg = _copy.Ui("ui.hud.material_drop").Replace("{material}", _copy.Material(drop.Key));
                    // One toast slot: keep the boss knock-out line visible instead of overwriting it.
                    Toast(role == SpawnRole.Boss ? _copy.Ui("ui.hud.knocked_out") + "  " + msg : msg);
                }
            }
        }

        private void RefillField(float3 player)
        {
            if (_team == null || _returnedToPlayer || _team.Active.Count >= 2)
            {
                return;
            }

            foreach (int id in _team.Pool)
            {
                if (_team.Active.Count >= 2)
                {
                    break;
                }

                if (_encounter.Units[id].Combatant.IsFainted || In(_team.Active, id))
                {
                    continue;
                }

                if (_team.Summon(id, _nowMs) == TeamResult.Ok)
                {
                    _encounter.Field(id, BesidePlayer(player, _team.Active.Count), false, _nowMs);
                }
            }

            if (_mainId == CombatAi.NoTarget && _team.Active.Count > 0)
            {
                _mainId = _team.Active[0];
                if (_team.InCombat)
                {
                    UpdateDirectControlState();
                }
            }
        }

        private void ExpireKnockedOut()
        {
            // REQ: combat.md#收服時機 (Q-C55) — knocked-out wild creatures remain on the ground until captured
            // or their region unloads, rather than expiring on a 20s timer.
        }

        private void CheckEnd()
        {
            if (CheckTrialEnd())
            {
                return;
            }

            if (CheckBeginnerQuestEnd())
            {
                return;
            }

            if (_activeEncounterTrainerId >= 0)
            {
                TrainerBattleState state = _encounter.TrainerState(_activeEncounterTrainerId);
                bool poolAlive = false;
                if (_team != null)
                {
                    foreach (int id in _team.Pool)
                    {
                        poolAlive |= !_encounter.Units[id].Combatant.IsFainted;
                    }
                }

                if (state == TrainerBattleState.Defeated || state == TrainerBattleState.Idle || !poolAlive)
                {
                    bool won = state == TrainerBattleState.Defeated;
                    int wIdx = _activeWanderingTrainerIndex;
                    int trainerUnitCount = _activeTrainerUnitIds.Count;
                    _activeEncounterTrainerId = -1;
                    _activeWanderingTrainerIndex = -1;
                    CleanupActiveTrainerUnits();

                    if (ResolveGatekeeperBattleEnd(won) || ResolveDungeonTrainerBattleEnd(won, trainerUnitCount))
                    {
                        return;
                    }

                    if (wIdx >= 0 && _trainers != null && wIdx < _trainers.Trainers.Count)
                    {
                        string profId = _trainers.Trainers[wIdx].ProfessionId;
                        _outcome.RecordTrainerBattle(profId);
                        string profName = _copy.Ui("ui.trainer.prof." + profId);
                        if (won)
                        {
                            _trainers.MarkDefeated(wIdx);
                            _outcome.GoldEarned += ShopAndRepairRules.TrainerVictoryGoldReward(trainerUnitCount);
                            RestoreTrialParty();
                            RefillField(PlayerPosition());
                            Toast(_copy.Ui("ui.trainer.victory").Replace("{trainer}", profName));
                            return;
                        }

                        Toast(_copy.Ui("ui.trainer.defeat").Replace("{trainer}", profName));
                        if (_setup.IsLobbyPlanet || IsOverworldCradle)
                        {
                            RecoverOverworldAtSafeAnchor();
                            return;
                        }

                        End(false, false);
                        return;
                    }
                }
            }

            if (_setup.IsLobbyPlanet || IsOverworldCradle)
            {
                if (!AnyPartyPoolAlive())
                {
                    if (!TryRecoverLobbyWipeout())
                    {
                        RecoverOverworldAtSafeAnchor();
                    }
                }

                return;
            }

            if (_team == null)
            {
                return;
            }

            bool anyLeft = false;
            foreach (int id in _team.Pool)
            {
                anyLeft |= !_encounter.Units[id].Combatant.IsFainted;
            }

            if (!anyLeft)
            {
                if (TryRecoverBeginnerWipeout())
                {
                    return;
                }

                End(false, false);
                return;
            }

            // REQ: combat.md#收服時機 (Q-C55 / P2-17) — knocked-out wilds stay until captured or region unload;
            // the boss stays until captured or the player leaves the boss region.
            if (_bossDownAtMs >= 0)
            {
                int bossUnit = BossUnit();
                if (_wild[bossUnit].Gone || _region != _plan.BossRegion)
                {
                    End(true, false);
                }
            }
        }

        private void ReadInput()
        {
            if (_runInput == null || !_runInput.enabled)
            {
                return;
            }

            // The menu owns input while open: its Cancel (Esc / B) must not also abandon the run or cycle the vessel.
            if (_interactTarget >= 0)
            {
                ReadInteractMenu();
                return;
            }

            if (IsDirectControlling)
            {
                ReadDirectCombatInput();
                return;
            }

            if (_interactAction.WasPressedThisFrame())
            {
                OpenInteract();
            }

            if (_selectFirstAction.WasPressedThisFrame() && _team != null && _team.Active.Count > 0)
            {
                _mainId = _team.Active[0];
                UpdateDirectControlState();
            }

            if (_selectSecondAction.WasPressedThisFrame() && _team != null && _team.Active.Count > 1)
            {
                _mainId = _team.Active[1];
                UpdateDirectControlState();
            }

            if (_switchAction.WasPressedThisFrame())
            {
                SwitchMain();
            }

            if (_focusAction.WasPressedThisFrame())
            {
                FocusNearest();
            }

            if (_cycleTargetAction.WasPressedThisFrame())
            {
                CycleTarget();
            }

            if (_freeAction.WasPressedThisFrame())
            {
                _command = new AiCommand(AiCommandKind.Free, CombatAi.NoTarget);
            }

            if (_followAction.WasPressedThisFrame())
            {
                _command = new AiCommand(AiCommandKind.Follow, CombatAi.NoTarget);
            }

            if (_retreatAction.WasPressedThisFrame())
            {
                _command = new AiCommand(AiCommandKind.Retreat, CombatAi.NoTarget);
            }

            if (PressedWithoutCommand(_cycleVesselAction))
            {
                _vessel = (VesselKind)(((int)_vessel + 1) % 3);
                _craftedVessel = null;
            }

            if (PressedWithoutCommand(_captureAction))
            {
                if (_team != null && _team.InCombat)
                {
                    Toast("戰鬥中無法投擲收服，請先結束戰鬥或脫戰");
                }
                else
                {
                    TryCapture();
                }
            }

            if (_rollAction.WasPressedThisFrame())
            {
                _rollRequested = true;
            }

            if (_overloadAction.WasPressedThisFrame())
            {
                _overloadRequested = true;
            }

            if (_abandonAction.WasPressedThisFrame())
            {
                RequestAbandon();
            }
        }

        private bool PressedWithoutCommand(InputAction action) => action.WasPressedThisFrame() &&
            (!(action.activeControl?.device is Gamepad) || !_commandModifierAction.IsPressed());

        internal static InputActionMap RequireRunMap(InputActionAsset actions)
        {
            Core.Contracts.Contract.Requires(actions != null, "actions are required");
            InputActionMap map = actions.FindActionMap("DemoRun");
            Core.Contracts.Contract.Requires(map != null, "actions must contain the DemoRun map");
            foreach (string name in new[] { "SelectFirst", "SelectSecond", "Switch", "Focus", "CycleTarget", "Free", "Follow",
                         "Retreat", "CycleVessel", "Capture", "Abandon", "Interact", "Roll", "Overload" })
            {
                Core.Contracts.Contract.Requires(map.FindAction(name) != null, "DemoRun is missing " + name);
            }

            InputActionMap menu = actions.FindActionMap("DemoMenu");
            Core.Contracts.Contract.Requires(menu != null, "actions must contain the DemoMenu map");
            foreach (string name in new[] { "Up", "Down", "Submit", "Cancel" })
            {
                Core.Contracts.Contract.Requires(menu.FindAction(name) != null, "DemoMenu is missing " + name);
            }

            InputActionMap global = actions.FindActionMap("DemoGlobal");
            Core.Contracts.Contract.Requires(global != null && global.FindAction("Journal") != null &&
                global.FindAction("Codex") != null && actions.FindAction("Player/CommandModifier") != null,
                "actions must contain DemoGlobal/Journal, DemoGlobal/Codex and Player/CommandModifier");

            InputActionMap combat = actions.FindActionMap("DemoCombat");
            Core.Contracts.Contract.Requires(combat != null, "actions must contain the DemoCombat map");
            foreach (string name in new[] { "Cast1", "Cast2", "Cast3", "Cast4", "Cast5", "Block",
                         "SupportMode", "QuickWheel", "ReturnToPlayer" })
            {
                Core.Contracts.Contract.Requires(combat.FindAction(name) != null, "DemoCombat is missing " + name);
            }

            return map;
        }

        // REQ: combat.md#近身互動 (D0-W3). The prompt follows the nearest idle wild; an open menu closes once its target
        // starts fighting, is gone, or wanders past twice the reach (hysteresis so a step of wandering does not flicker it).
        private void UpdateInteraction(float3 player)
        {
            if (_interactTarget >= 0)
            {
                EncounterUnit u = _encounter.Units[_interactTarget];
                float limit = 2f * Encounter.InteractRadiusM + u.CollisionRadiusM;
                if (!u.IsActive || u.Engaged || math.distance(u.Position, player) > limit)
                {
                    CloseInteract();
                }
            }

            _interactable = _interactTarget < 0 ? _encounter.NearestInteractable(player) : -1;
        }

        private bool StartWanderingTrainerBattle(int trainerIndex)
        {
            if (_ended || _trainers == null || _wildPool == null || _wildPool.Count == 0 ||
                trainerIndex < 0 || trainerIndex >= _trainers.Trainers.Count || _trainers.IsDefeated(trainerIndex) ||
                _team.InCombat || _encounter.HasActiveTrainerBattle || HasActiveBeginnerTrainerBattle || _activeEncounterTrainerId >= 0)
            {
                return false;
            }

            float3 player = PlayerPosition();
            RefillField(player);
            if (_team.Active.Count == 0)
            {
                return false;
            }

            if (_interactTarget >= 0)
            {
                CloseInteract();
            }

            _trainers.CancelPursuit();
            RunTrainer trainer = _trainers.Trainers[trainerIndex];
            float3 tDir = _trainers.CurrentDirection(trainerIndex);
            int encTrainerId = _encounter.RegisterTrainer();
            _activeTrainerUnitIds.Clear();
            for (int m = 0; m < trainer.Team.Count; m++)
            {
                TrainerTeamMember member = trainer.Team[m];
                CreatureDef def = FindForm(_wildPool, member.CreatureId);
                float3 spawnDir = BesidePlayer(tDir, m + 1);
                EnemyDeploymentLoadout loadout = BuildEnemyLoadout(def, (ulong)(trainerIndex * 16 + m + 100), CurrentPlanetSize());
                EncounterUnit u = _encounter.AddTrainerCreature(def, loadout.PartnerMoves, loadout.PartnerTraits,
                    spawnDir, member.Level, encTrainerId, m);
                ApplyEnemyLoadout(u, loadout, isStoryBoss: false);
                _activeTrainerUnitIds.Add(u.Id);
                CreateView(u, SpawnRole.Normal);
            }

            if (!_encounter.StartTrainerBattle(encTrainerId))
            {
                CleanupActiveTrainerUnits();
                return false;
            }

            _activeWanderingTrainerIndex = trainerIndex;
            _activeEncounterTrainerId = encTrainerId;
            if (!_team.InCombat)
            {
                BeginCombat();
            }

            RecordAppearances();
            string profName = _copy.Ui("ui.trainer.prof." + trainer.ProfessionId);
            Toast(_copy.Ui("ui.trainer.challenge").Replace("{trainer}", profName));
            return true;
        }

        private bool IsDoubleBossGroup(int groupId)
        {
            if (groupId < 0) return false;
            int count = 0;
            for (int i = 0; i < _bossUnitIds.Count; i++)
            {
                if (_wild.TryGetValue(_bossUnitIds[i], out WildInfo info) && info.BossGroupId == groupId)
                {
                    count++;
                    if (count > 1) return true;
                }
            }
            return false;
        }

        private bool AllBossesKnockedOut(int groupId = -1)
        {
            if (_bossUnitIds.Count == 0) return true;
            for (int i = 0; i < _bossUnitIds.Count; i++)
            {
                if (_wild.TryGetValue(_bossUnitIds[i], out WildInfo info) &&
                    (groupId < 0 || info.BossGroupId == groupId) &&
                    info.KnockedOutAtMs < 0)
                {
                    return false;
                }
            }
            return true;
        }

        private CreatureDef PickSecondBossDef(IReadOnlyList<CreatureDef> pool, CreatureDef firstBoss)
        {
            CreatureDef fallback = firstBoss;
            for (int i = 0; i < pool.Count; i++)
            {
                CreatureDef c = pool[i];
                if (c.Stage == firstBoss.Stage && c.Id != firstBoss.Id) return c;
                if (c.Stage == firstBoss.Stage) fallback = c;
            }
            return fallback;
        }

        private PlanetSize CurrentPlanetSize()
        {
            float r = _rig != null ? _rig.Config.Radius : _setup.Radius;
            if (r < 480f) return PlanetSize.Asteroid;
            if (r < 800f) return PlanetSize.Moon;
            if (r < 1120f) return PlanetSize.Planet;
            return PlanetSize.Supergiant;
        }

        private EnemyDeploymentLoadout BuildEnemyLoadout(CreatureDef def, ulong key, PlanetSize size)
        {
            var relations = _setup.Database != null ? new GameDatabaseRelationGraph(_setup.Database) : null;
            Func<string, string, bool> areRelated = relations != null ? (a, b) => relations.AreRelated(a, b) : (Func<string, string, bool>)null;
            return EnemyLoadoutRules.Build(_setup.Seed ^ key, def, size, _wildPool, _craftCatalog, areRelated);
        }

        private void ApplyEnemyLoadout(EncounterUnit unit, EnemyDeploymentLoadout loadout, bool isStoryBoss)
        {
            if (loadout.EquipmentEffects.Count > 0) unit.Combatant.Book.SetEquipmentEffects(loadout.EquipmentEffects);
            if (loadout.Weapons.HandCount > 0) unit.Combatant.SetWeapons(loadout.Weapons);
            if (loadout.UnlocksOverload) _overloadUnlocked.Add(unit.Id);
            if (loadout.EquippedItemIds.Count > 0) _enemyLoadouts[unit.Id] = (loadout.EquippedItemIds, isStoryBoss);
        }

        private void TryDropEnemyEquipment(int unitId)
        {
            if (!_enemyLoadouts.Remove(unitId, out (IReadOnlyList<string> Items, bool IsStoryBoss) entry)) return;
            if (EnemyLoadoutRules.TryRollEquipmentDrop(entry.Items, entry.IsStoryBoss, ref _equipmentDropRng, out string itemId)
                && _craftInventory.TryExchange(Array.Empty<CraftStack>(), new[] { new CraftStack(itemId, 1) }))
            {
                Toast(_copy.Ui("ui.craft.harvest").Replace("{items}", _copy.Ui(itemId)));
            }
        }

        private void CleanupActiveTrainerUnits()
        {
            for (int i = 0; i < _activeTrainerUnitIds.Count; i++)
            {
                int uid = _activeTrainerUnitIds[i];
                if (_lockedTarget == uid)
                {
                    _lockedTarget = -1;
                }

                _encounter.Remove(uid);
                if (_views.TryGetValue(uid, out ICreatureView view))
                {
                    view.Dispose();
                    _views.Remove(uid);
                    _viewDefs.Remove(uid);
                    _viewRoles.Remove(uid);
                }

                if (_blockShields.TryGetValue(uid, out GameObject shield))
                {
                    if (shield != null)
                    {
                        Destroy(shield);
                    }

                    _blockShields.Remove(uid);
                }
            }

            _activeTrainerUnitIds.Clear();
        }

        private void OpenInteract()
        {
            if (TryBeginnerVillageInteract() || TryLobbyGatekeeperInteract() || TryMainWorldNpcInteract() || TryStarRiftInteract() || TryTrialInteract())
            {
                return;
            }

            int id = _encounter.NearestInteractable(PlayerPosition());
            if (id < 0)
            {
                if (_trainers != null && (_team == null || !_team.InCombat) && !_encounter.HasActiveTrainerBattle &&
                    !HasActiveBeginnerTrainerBattle && _activeEncounterTrainerId < 0)
                {
                    int trainerIdx = _trainers.NearestInteractable(_rig.Config.ToDirection(PlayerPosition()),
                        _rig.Config.Radius);
                    if (trainerIdx >= 0)
                    {
                        StartWanderingTrainerBattle(trainerIdx);
                    }
                }

                return;
            }

            _interactTarget = id;
            _interactable = -1;
            _interactChoice = InteractChoice.Observe;
            _observeText = null;
            _menuInput.Enable();
            // Disabling the driver stops reading the stick, but the motor keeps its last input; zero it so the character
            // does not keep walking while the menu is up.
            _rig.Input.enabled = false;
            _rig.Character.SetInput(Vector2.zero, _rig.Character.Facing, false, false);
        }

        private void CloseInteract()
        {
            _interactTarget = -1;
            _observeText = null;
            _menuInput.Disable();
            _rig.Input.enabled = true;
        }

        private void ReadInteractMenu()
        {
            if (_menuCancel.WasPressedThisFrame() ||
                (_interactAction.WasPressedThisFrame() && _interactAction.activeControl?.device is Keyboard))
            {
                CloseInteract();
                return;
            }

            if (_menuUp.WasPressedThisFrame())
            {
                _interactChoice = (InteractChoice)(((int)_interactChoice + 3) % 4);
            }

            if (_menuDown.WasPressedThisFrame())
            {
                _interactChoice = (InteractChoice)(((int)_interactChoice + 1) % 4);
            }

            if (_menuSubmit.WasPressedThisFrame())
            {
                ChooseInteract(_interactChoice);
            }
        }

        private void ChooseInteract(InteractChoice choice)
        {
            int id = _interactTarget;
            EncounterUnit u = _encounter.Units[id];
            switch (choice)
            {
                case InteractChoice.Observe:
                    _observeText = ObserveText(u);
                    return;
                case InteractChoice.Provoke:
                    // REQ: equals Provoke (works on timid too); locking it lets Focus and the marker follow the fight.
                    CloseInteract();
                    _encounter.Provoke(id);
                    _lockedTarget = id;
                    _lockedObjectId = -1;
                    return;
                case InteractChoice.Pet:
                    if (_encounter.IsConfrontationStandoff(id))
                    {
                        CloseInteract();
                        _encounter.JoinConfrontation(id);
                        return;
                    }
                    // Q-D2 (decided 2026-11-10): petting has no rule effect.
                    CloseInteract();
                    Toast(_copy.Ui("ui.interact.pet_reaction").Replace("{target}", _copy.Name(u.Def.Id)));
                    return;
                default:
                    CloseInteract();
                    return;
            }
        }

        private string ObserveText(EncounterUnit u)
        {
            var elements = new List<string>(u.Def.Mastery.Count);
            foreach (ElementValue ev in u.Def.Mastery)
            {
                elements.Add(_copy.Element(ev.Element.ToString()));
            }

            return _copy.Ui("ui.interact.observe_detail")
                .Replace("{species}", _copy.Name(u.Def.Id))
                .Replace("{stage}", _copy.Ui("ui.stage." + u.Def.Stage.ToString().ToLowerInvariant()))
                .Replace("{element}", string.Join("/", elements))
                .Replace("{habit}", _copy.Ui("ui.habit." + u.Individual.Habit.ToString().ToLowerInvariant()))
                .Replace("{niche}", _copy.Ui("ui.niche." + u.Individual.Niche.Id))
                .Replace("{level}", u.Level.ToString());
        }

        private string BindingLabel(InputAction action) => _inputHints.BindingLabel(action);

        internal InputHints Hints => _inputHints;

        private void SwitchMain()
        {
            if (_team == null || _mainId == CombatAi.NoTarget)
            {
                return;
            }

            foreach (int id in _team.Pool)
            {
                if (In(_team.Active, id) || _encounter.Units[id].Combatant.IsFainted || _team.IsRetired(id))
                {
                    continue;
                }

                TeamResult r = _team.Switch(_mainId, id, _nowMs);
                if (r == TeamResult.Ok)
                {
                    float3 at = _encounter.Units[_mainId].Position;
                    _encounter.Unfield(_mainId);
                    _encounter.Field(id, _rig.Config.ToDirection(at), true, _nowMs);
                    _mainId = id;
                }
                else if (r == TeamResult.SwitchOnCooldown)
                {
                    Toast(_copy.Ui("ui.hud.switch_cooldown"));
                }

                return;
            }
        }

        private void TryCapture()
        {
            if (_team != null && _team.InCombat)
            {
                Toast("戰鬥中無法投擲收服，請先結束戰鬥或脫戰");
                return;
            }

            if (_rig != null && _rig.Character != null &&
                _rig.Character.PrepareActionFromCrouch(PostureActionKind.Capture, _nowMs))
            {
                _characterAnimDriver?.TriggerStandUp();
                _pendingCaptureAfterStandUp = true;
                return;
            }

            int best = FindCaptureTarget(CaptureReachM);
            if (best < 0)
            {
                Toast(_copy.Ui("ui.hud.capture_no_target").Replace("{capture}", BindingLabel(_captureAction)));
                return;
            }

            WildInfo w = _wild[best];
            SpawnRole role = RoleOf(w);
            bool doubleBoss = role == SpawnRole.Boss && IsDoubleBossGroup(w.BossGroupId);
            if (doubleBoss && _claimedBossGroups.Contains(w.BossGroupId))
            {
                Toast("雙打 BOSS 僅能 2 擇 1 收服");
                return;
            }

            if (!TryConsumeCraftedVessel(out int craftBonus, out CraftCaptureSpec captureSpec))
            {
                Toast(_copy.Ui("craft.result.MissingMaterials"));
                return;
            }
            _characterAnimDriver?.TriggerThrowCapture();
            int region = RegionOf(w);
            string creatureId = _encounter.Units[best].Def.Id;
            bool bounty = region >= 0 && region < _plan.Regions.Count && _plan.Regions[region].AffixId == "affix_bounty";
            int friendlyBonus = _encounter.Units[best].IsFriendlyAfterConfrontation
                ? _balance.CaptureFriendlyBonusPercent
                : 0;
            int bonusTotal = _utilityModifiers.CatchRateBonusPercent + _foodBuffs.GetCatchRateBonusPercent(_nowMs) + craftBonus + friendlyBonus;
            int chance;
            if (w.IsDungeonBoss)
            {
                CaptureVesselSpec vesselSpec = captureSpec != null && captureSpec.Mode == "advanced"
                    ? CaptureVesselSpec.Advanced(captureSpec.TerrainElement, captureSpec.BasePercent, captureSpec.AdvancedBonusPercent)
                    : captureSpec != null
                        ? CaptureVesselSpec.Basic(captureSpec.Tier, captureSpec.BasePercent)
                        : CaptureVesselSpec.Basic(CreatureStage.Juvenile, _balance.CaptureBossPercent);
                chance = CaptureRules.ChancePercent(
                    vesselSpec,
                    CaptureTarget.DungeonBoss(w.DungeonBossStage, w.DungeonElement),
                    new CaptureEnvironment(bounty, bonusTotal, true, w.DungeonElement));
            }
            else
            {
                chance = CaptureRules.ChancePercent(role == SpawnRole.Boss, bounty, _balance.CaptureBasePercent,
                    _balance.CaptureBossPercent, bonusTotal);
            }
            w.Gone = true; // one throw per knocked-out creature: a miss lets it escape (no re-roll farming)
            _encounter.Remove(best);
            if (CaptureRules.Roll(chance, ref _captureRng))
            {
                // A capture keeps its form, level and individual ecology (creature-ecology.md); it joins the reward roster only in the lobby.
                WildIndividual ind = _encounter.Units[best].Individual;
                _outcome.Captured.Add((creatureId, _vessel, _progression.XpThreshold(w.Level),
                    ind != null ? ind.Niche.Id : null, ind != null ? ind.Habit : Habit.Tolerant, ind?.Diel, ind?.Look));
                EncyclopediaCatalog.RecordOwned(_outcome.Codex, _encounter.Units[best].Def);
                HashSet<int> battle = w.AppearedAtKnockout ?? new HashSet<int>();
                Reward(XpSource.Capture, w.Level, false, battle);
                _quest.OnCaptured();
                PayQuest(battle);
                NotifyBeginnerWildCaptured();
                if (doubleBoss)
                {
                    _claimedBossGroups.Add(w.BossGroupId);
                    foreach (int otherId in _bossUnitIds)
                    {
                        if (otherId == best || !_wild.TryGetValue(otherId, out WildInfo otherWild)) continue;
                        if (otherWild.BossGroupId != w.BossGroupId) continue;
                        otherWild.Gone = true;
                        _encounter.Remove(otherId);
                    }
                }
                Toast(_copy.Ui("ui.hud.capture_success") + " " + _copy.Name(creatureId));
            }
            else
            {
                StartFleeing(best);
                Toast(_copy.Ui("ui.hud.capture_fail"));
            }
        }

        private int FindCaptureTarget(float reach)
        {
            float3 player = PlayerPosition();
            int best = -1;
            float bestDist = reach;
            foreach (KeyValuePair<int, WildInfo> kv in _wild)
            {
                bool friendly = _encounter.Units[kv.Key].IsFriendlyAfterConfrontation && _encounter.Units[kv.Key].IsActive;
                // REQ: combat.md#收服時機 (Q-C55) — knocked-out wilds remain capturable until captured or region unload.
                bool knocked = kv.Value.KnockedOutAtMs >= 0;
                if (kv.Value.Gone || (!knocked && !friendly))
                {
                    continue;
                }

                float d = math.distance(_encounter.Units[kv.Key].Position, player);
                if (d <= bestDist)
                {
                    bestDist = d;
                    best = kv.Key;
                }
            }

            return best;
        }

        private void ApplyAffixes(float3 player)
        {
            foreach (EncounterUnit u in _encounter.Units)
            {
                if (!u.IsActive)
                {
                    continue;
                }

                int region = u.Side == EncounterSide.Player ? RunPlanner.RegionAt(_plan, _rig.Config.ToDirection(player))
                    : (u.IsTrainerOwned ? RunPlanner.RegionAt(_plan, _rig.Config.ToDirection(u.Position)) : RegionOf(_wild[u.Id]));
                string affix = _plan.Regions[region].AffixId;
                if (affix == null || !affix.EndsWith("_surge"))
                {
                    continue;
                }

                // REQ: Terra affixes.json — "<element> moves in this region: CD −15%". A short refreshed buff models
                // "while inside the region" without tracking exits.
                Element e = ElementOfSurge(affix);
                u.Combatant.Book.Apply("region_affix", 0, new EffectSpec(EffectType.CdModPercent, false, e, -15, 0, 1),
                    (int)(AffixRefreshMs * 2), _nowMs);
            }
        }

        private float SettlementAltitudeAt(RunSettlement settlement) =>
            settlement.Domain == SettlementDomain.SkyIsland
                ? settlement.AltitudeM
                : (_surface != null ? _surface.GroundAltitude(settlement.Center) : settlement.AltitudeM);

        // Shared by settlement discovery and the settlement kitchen (cuisine.md#1) so "inside a settlement" means one thing.
        private bool IsWithinSettlement(RunSettlement s, float3 player)
        {
            if (!LayoutClearance.IsInhabited(s.Kind)) return false;
            float discoveryRadiusM = math.max(24f, LayoutClearance.MinSettlementRadiusM + 8f);
            if (math.distance(_rig.Config.ToDirection(player), s.Center) * _rig.Config.Radius > discoveryRadiusM) return false;
            return math.abs(_rig.Config.Altitude(player) - SettlementAltitudeAt(s)) <= 25f;
        }

        private void UpdateRegion(float3 player)
        {
            if (_layout != null)
            {
                for (int i = 0; i < _layout.Settlements.Count; i++)
                {
                    bool gated = _setup.IsLobbyPlanet && i < LobbyPlanet.SettlementRoster.Count &&
                                 LobbyPlanet.GatekeeperForSettlement(i) != LobbyGatekeeper.None;
                    if (!gated && !_discoveredSettlements.Contains(i) && IsWithinSettlement(_layout.Settlements[i], player))
                    {
                        _discoveredSettlements.Add(i);
                        TryEmitCheckpoint(CurrentWorldKind == SaveWorldKind.RandomPlanet
                            ? SaveCheckpointKind.RandomVillage
                            : SaveCheckpointKind.OverworldAuto);
                    }
                }
            }

            int region = RunPlanner.RegionAt(_plan, _rig.Config.ToDirection(player));
            if (region != _region)
            {
                int previousRegion = _region;
                _region = region;
                if (previousRegion >= 0)
                {
                    // REQ: combat.md#收服時機 (Q-C55) — knocked-out wilds remain until their region is left.
                    foreach (KeyValuePair<int, WildInfo> kv in _wild)
                    {
                        WildInfo w = kv.Value;
                        if (!w.Gone && w.KnockedOutAtMs >= 0 && RoleOf(w) != SpawnRole.Boss && RegionOf(w) == previousRegion)
                        {
                            w.Gone = true;
                            _encounter.Remove(kv.Key);
                        }
                    }
                }
                _quest.OnRegionEntered(region);
                // No battle produced this step: use the battle in progress, if any (Q-C31: same record as a battle).
                PayQuest(_team != null && _team.InCombat ? new HashSet<int>(_appeared) : new HashSet<int>());
                if (_plan != null && region >= 0 && region < _plan.Regions.Count)
                {
                    RunRegion nextRegion = _plan.Regions[region];
                    if (!BgmResolver.CanPartyEnterAdvancedTerrain(nextRegion.ThemeId, _setup?.Party, out Element req))
                    {
                        Toast($"需攜帶擁有【{req}】屬性主動技的宙獸");
                    }
                }
                UpdateBgm();
            }
        }

        private void UpdateBgm()
        {
            if (BgmPlayer.Instance == null || _plan == null)
            {
                return;
            }

            int region = _region >= 0 ? _region : _plan.LandingRegion;
            if (region < 0 || region >= _plan.Regions.Count)
            {
                return;
            }

            if (region == _plan.BossRegion && _bossDownAtMs < 0)
            {
                PlanetSize size = BossDraw.SizeFor(BossDraw.Stage(_plan.Seed, CreatureStage.Adult));
                string bossTrack = BgmResolver.ResolveBossBgm(size);
                BgmPlayer.Instance.Play(bossTrack);
                return;
            }

            RunRegion r = _plan.Regions[region];
            IReadOnlyList<string> tags = (_setup != null && _setup.PlanetType != null) ? _setup.PlanetType.TerrainTags : null;
            string track = BgmResolver.ResolveRegionBgm(r.ThemeId, tags);
            BgmPlayer.Instance.Play(track);
        }

        // REQ: level-progression.md#經驗分配 — each battle keeps its own appearance record, reset when the next starts.
        private static readonly HatchConfig EggHatchConfig = HatchConfig.Default;
        private float3 _walkLast;
        private bool _hasWalkLast;

        // Chord length per tick: ticks are short enough that chord and arc agree to well under a millimetre.
        private void TrackWalk(float3 player)
        {
            if (_hasWalkLast)
            {
                long mm = (long)(math.distance(player, _walkLast) * 1000f);
                long circumferenceMm = (long)(2.0 * System.Math.PI * _setup.Radius * 1000.0);
                _outcome.EggProgressPpm += EggProgress.Walk(mm, circumferenceMm, EggHatchConfig, _utilityModifiers.HasEggHatchBoost);
            }

            _walkLast = player;
            _hasWalkLast = true;
        }

        private void BeginCombat()
        {
            _appeared.Clear();
            _team.BeginCombat();
            _returnedToPlayer = false;
            UpdateDirectControlState();
            // REQ: lobby-meta.md#孵蛋進度 (Q-M3): each battle (one BeginCombat) advances incubating eggs.
            _outcome.EggProgressPpm += EggProgress.Battles(1, EggHatchConfig, _utilityModifiers.HasEggHatchBoost);
        }

        private void RecordAppearances()
        {
            float3 player = PlayerPosition();
            foreach (KeyValuePair<int, WildInfo> wild in _wild)
            {
                EncounterUnit unit = _encounter.Units[wild.Key];
                if (!wild.Value.Gone && unit.IsActive && !_codexEncountered.Contains(wild.Key) &&
                    math.distancesq(unit.Position, player) <= Encounter.DisengageRadiusM * Encounter.DisengageRadiusM)
                {
                    _outcome.Codex.Record(CodexEvent.Encounter, unit.Def.Id);
                    _codexEncountered.Add(wild.Key);
                }
            }
            if (_team == null || !_team.InCombat)
            {
                return;
            }

            foreach (int id in _team.Active)
            {
                _appeared.Add(id);
            }
        }

        private void Reward(XpSource source, int level, bool elite, HashSet<int> appeared)
        {
            int pool = _progression.SourceXp(source, level, elite);
            var recipients = new List<XpRecipient>(_partyUnits.Count);
            for (int i = 0; i < _partyUnits.Count; i++)
            {
                int unit = _partyUnits[i];
                recipients.Add(new XpRecipient(_setup.PartyIds[i], _partyExp[i], _encounter.Units[unit].Combatant.IsFainted,
                    appeared.Contains(unit), -1));
            }

            var subIds = new List<int>();
            if (_setup.Partners != null)
            {
                for (int i = 0; i < _setup.PartyIds.Count; i++)
                {
                    foreach (int sub in _setup.Partners.SubsOf(_setup.PartyIds[i]))
                    {
                        subIds.Add(sub);
                        recipients.Add(new XpRecipient(sub, _outcome.PartnerExp[sub], false, false, i));
                    }
                }
            }
            XpSettlement settled = _progression.Settle(pool, recipients);
            for (int i = 0; i < subIds.Count; i++) _outcome.PartnerExp[subIds[i]] += settled.Paid[_partyUnits.Count + i];
            for (int i = 0; i < _partyUnits.Count; i++)
            {
                int before = _progression.LevelOf(_partyExp[i]);
                _partyExp[i] += settled.Paid[i];
                // REQ: level-progression.md#玩家等級 — the player earns what the mains actually gained (after the LV100
                // cap), sidekicks excluded. Long sum: six mains near the cap can pass Int32 before the clamp.
                _playerExp = (int)Math.Min((long)_playerExp + settled.Paid[i], _progression.PlayerMaxExp);
                int after = _progression.LevelOf(_partyExp[i]);
                if (after > before)
                {
                    // Q-C31: the stats change when this battle ends (ApplyLevelUps), not mid-fight.
                    Toast(_copy.Ui("ui.hud.level_up").Replace("{name}", _copy.Name(_encounter.Units[_partyUnits[i]].Def.Id))
                        .Replace("{level}", after.ToString(System.Globalization.CultureInfo.InvariantCulture)));
                }
            }
        }

        // REQ: Q-C31 (2026-11-09) — growth applies once the battle is over; a creature that fainted stays at its level
        // for this run (it is not revived, D0-R1), but its XP still reaches the save.
        private void ApplyLevelUps()
        {
            if (_team == null || _team.InCombat)
            {
                return;
            }

            for (int i = 0; i < _partyUnits.Count; i++)
            {
                EncounterUnit u = _encounter.Units[_partyUnits[i]];
                int level = _progression.LevelOf(_partyExp[i]);
                if (level > u.Level && !u.Combatant.IsFainted)
                {
                    _encounter.SetLevel(u.Id, level);
                }
            }
        }

        // REQ: level-progression.md#獎勵量 — each genuinely completed step pays once at its region's normal wild level;
        // the chain bonus needs every step earned, so a boss shortcut that skips steps pays neither for them.
        // Q-C31 (2026-11-09): quest XP is split by the same appearance record as the battle event that completed the step.
        private void PayQuest(HashSet<int> appeared)
        {
            bool all = true;
            for (int i = 0; i < _plan.Quest.Count; i++)
            {
                if (!_quest.IsEarned(i))
                {
                    all = false;
                    continue;
                }

                if (!_questPaid[i])
                {
                    _questPaid[i] = true;
                    int tier = _plan.Regions[_plan.Quest[i].Region].Tier;
                    Reward(XpSource.QuestStep, _progression.WildLevel(D0Difficulty, tier, SpawnRole.Normal), false,
                        RecordFor(_plan.Quest[i], appeared));
                }
            }

            if (all && !_chainPaid)
            {
                _chainPaid = true;
                int bossUnit = BossUnit();
                int rewardLevel = bossUnit >= 0 && _wild.TryGetValue(bossUnit, out WildInfo bossInfo)
                    ? bossInfo.Level
                    : _progression.WildLevel(D0Difficulty, _plan.Regions[_plan.BossRegion].Tier, SpawnRole.Boss);
                Reward(XpSource.QuestChain, rewardLevel, false, appeared);
            }
        }

        // SOL P2-12 R3-03: an elite step credited late (Q-E1 pre-credit) belongs to the battle that knocked the elite out,
        // not to whichever event advanced the tracker into it.
        private HashSet<int> RecordFor(RunQuestStep step, HashSet<int> eventRecord)
        {
            if (step.Kind != QuestStepKind.DefeatElite && step.Kind != QuestStepKind.DefeatBoss)
            {
                return eventRecord;
            }

            foreach (WildInfo w in _wild.Values)
            {
                if (w.Spawn == step.TargetSpawn && w.AppearedAtKnockout != null)
                {
                    return w.AppearedAtKnockout;
                }
            }

            return eventRecord;
        }

        private bool AnyEngaged()
        {
            if (_encounter.HasActiveTrainerBattle)
            {
                return true;
            }

            foreach (KeyValuePair<int, WildInfo> kv in _wild)
            {
                if (_encounter.Units[kv.Key].Engaged && _encounter.Units[kv.Key].IsActive)
                {
                    return true;
                }
            }

            return false;
        }

        // REQ: combat.md#指定目標 (D0-W4) — Focus attacks the locked target when there is one, else the nearest candidate
        // (which then becomes the lock). The nearest fallback stays wild-only: destructibles.md#誰能打 lets the player
        // pick an object, never the AI.
        private void FocusNearest()
        {
            float3 player = PlayerPosition();
            if (_lockedObjectId >= 0 && IsObjectCandidate(_lockedObject, player))
            {
                FocusOnObject();
                return;
            }

            int target = IsFocusCandidate(_lockedTarget, player) ? _lockedTarget : NearestFocusTarget(player);
            if (target < 0)
            {
                return;
            }

            _lockedTarget = target;
            _lockedObjectId = -1;
            FocusOn(target);
        }

        private void FocusOn(int target)
        {
            if (!_encounter.Units[target].Engaged)
            {
                // Focusing a wild that has not noticed you starts the fight: the only way to battle a timid one.
                _encounter.Provoke(target);
            }

            _encounter.ClearObjectFocus();
            _command = new AiCommand(AiCommandKind.Focus, target);
        }

        // REQ: destructibles.md#誰能打 — hitting an object provokes nobody.
        private void FocusOnObject()
        {
            _encounter.FocusObject(_lockedObject);
            _command = new AiCommand(AiCommandKind.Focus, Encounter.ObjectTargetId);
        }

        // A CycleTarget candidate: a wild unit (Unit >= 0) or _objectCandidates[ObjectIndex].
        private readonly struct LockOption
        {
            internal LockOption(int unit, int objectIndex, float distance, long id)
            {
                Unit = unit;
                ObjectIndex = objectIndex;
                Distance = distance;
                Id = id;
            }

            internal readonly int Unit;
            internal readonly int ObjectIndex;
            internal readonly float Distance;
            internal readonly long Id;

            // (distance, wild before object, id): unit and object ids come from different spaces, so the kind breaks
            // ties before the id does.
            internal bool Before(in LockOption other)
            {
                if (Distance != other.Distance)
                {
                    return Distance < other.Distance;
                }

                bool wild = Unit >= 0;
                bool otherWild = other.Unit >= 0;
                return wild != otherWild ? wild : Id < other.Id;
            }
        }

        // Locks the next candidate by (distance, id) after the current lock, wrapping. Candidates are focusable wilds and
        // intact scene objects whose surface lies within ProvokeRadiusM (destructibles.md#誰能打); objects count from
        // their hit-sphere surface so a large building next to the player is not out of reach by its centre. While the
        // main is already under a Focus command the new lock is attacked at once, so cycling mid-fight retargets without
        // a second key press; otherwise it only marks the target and nothing is provoked.
        private void CycleTarget()
        {
            float3 player = PlayerPosition();
            _lockOptions.Clear();
            foreach (KeyValuePair<int, WildInfo> kv in _wild)
            {
                if (IsFocusCandidate(kv.Key, player))
                {
                    _lockOptions.Add(new LockOption(kv.Key, -1,
                        math.distance(_encounter.Units[kv.Key].Position, player), kv.Key));
                }
            }

            _objectCandidates.Clear();
            if (_worldObjects != null)
            {
                _worldObjects.Query(player, Encounter.ProvokeRadiusM + _worldObjects.MaxHitRadiusM, _objectCandidates);
                for (int i = 0; i < _objectCandidates.Count; i++)
                {
                    DestructibleCandidate c = _objectCandidates[i];
                    if (IsObjectCandidate(c, player))
                    {
                        _lockOptions.Add(new LockOption(-1, i, ObjectDistance(c, player), c.Id));
                    }
                }
            }

            if (_lockOptions.Count == 0)
            {
                _lockedTarget = -1;
                _lockedObjectId = -1;
                return;
            }

            // Insertion sort: a few dozen candidates at most, and no allocation (List.Sort with a lambda would allocate).
            for (int i = 1; i < _lockOptions.Count; i++)
            {
                LockOption o = _lockOptions[i];
                int j = i - 1;
                while (j >= 0 && o.Before(_lockOptions[j]))
                {
                    _lockOptions[j + 1] = _lockOptions[j];
                    j--;
                }

                _lockOptions[j + 1] = o;
            }

            int at = -1;
            for (int i = 0; i < _lockOptions.Count; i++)
            {
                LockOption o = _lockOptions[i];
                if (o.Unit >= 0 ? o.Unit == _lockedTarget : o.Id == _lockedObjectId)
                {
                    at = i;
                    break;
                }
            }

            LockOption next = _lockOptions[(at + 1) % _lockOptions.Count];
            if (next.Unit >= 0)
            {
                _lockedTarget = next.Unit;
                _lockedObjectId = -1;
            }
            else
            {
                _lockedTarget = -1;
                _lockedObject = _objectCandidates[next.ObjectIndex];
                _lockedObjectId = _lockedObject.Id;
                _lockedObjectNameKey = _worldObjects.NameKey(_lockedObject);
            }

            if (_command.Kind == AiCommandKind.Focus)
            {
                if (_lockedTarget >= 0)
                {
                    FocusOn(_lockedTarget);
                }
                else
                {
                    FocusOnObject();
                }
            }
        }

        private static float ObjectDistance(in DestructibleCandidate c, float3 player) =>
            math.max(0f, math.distance(c.Center, player) - c.HitRadiusM);

        private bool IsObjectCandidate(in DestructibleCandidate c, float3 player) =>
            !_objectTable.IsDestroyed(c.Id) && ObjectDistance(c, player) <= Encounter.ProvokeRadiusM;

        // Active wild that is already fighting, or close enough (Encounter.ProvokeRadiusM) to start a fight with.
        private bool IsFocusCandidate(int id, float3 player)
        {
            if (id < 0 || !_wild.TryGetValue(id, out WildInfo info) || info.Gone)
            {
                return false;
            }

            EncounterUnit u = _encounter.Units[id];
            return u.IsActive && (u.Engaged || math.distance(u.Position, player) <= Encounter.ProvokeRadiusM);
        }

        // A lock that stops being a candidate (knocked out, captured, destroyed, or out of reach) is dropped, so the
        // marker never points at something Focus would refuse. An object has no fight to keep the main on it once the
        // player walks off, so its Focus ends with the lock (a wild's Focus outlives the lock while the wild is engaged).
        private void ValidateLock(float3 player)
        {
            if (_lockedTarget >= 0 && !IsFocusCandidate(_lockedTarget, player))
            {
                _lockedTarget = -1;
            }

            if (_lockedObjectId >= 0 && !IsObjectCandidate(_lockedObject, player))
            {
                _lockedObjectId = -1;
                _encounter.ClearObjectFocus();
            }
        }

        private int NearestFocusTarget(float3 player)
        {
            int best = -1;
            float bestDist = float.MaxValue;
            foreach (KeyValuePair<int, WildInfo> kv in _wild)
            {
                if (!IsFocusCandidate(kv.Key, player))
                {
                    continue;
                }

                float d = math.distance(_encounter.Units[kv.Key].Position, player);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = kv.Key;
                }
            }

            return best;
        }

        private int BossUnit()
        {
            int inRegion = -1;
            int first = -1;
            foreach (KeyValuePair<int, WildInfo> kv in _wild)
            {
                if (RoleOf(kv.Value) != SpawnRole.Boss)
                {
                    continue;
                }

                if (first < 0) first = kv.Key;
                if (kv.Value.Gone) continue;
                EncounterUnit u = _encounter.Units[kv.Key];
                if (u.Engaged)
                {
                    return kv.Key;
                }

                if (inRegion < 0 && RegionOf(kv.Value) == _region)
                {
                    inRegion = kv.Key;
                }
            }

            return inRegion >= 0 ? inRegion : first;
        }

        // Two presses within 3 s: the first only arms and explains, so a stray press cannot throw away a run.
        private void RequestAbandon()
        {
            if (_setup.IsLobbyPlanet)
            {
                // Returning from the lobby planet settles gathered items, captures and trial badges cleanly (not abandoned).
                End(true, false);
                return;
            }

            if (_nowMs <= _abandonArmedUntilMs)
            {
                End(false, true);
            }
            else
            {
                _abandonArmedUntilMs = _nowMs + 3000;
                Toast(_copy.Ui("ui.hud.abandon_binding_confirm").Replace("{key}", BindingLabel(_abandonAction)));
            }
        }

        private void End(bool victory, bool abandoned)
        {
            if (_ended)
            {
                return;
            }

            _ended = true;
            _outcome.PartyExp.AddRange(_partyExp);
            _outcome.PlayerExp = _playerExp;
            _outcome.Victory = victory;
            _outcome.Abandoned = abandoned;
            _outcome.NewRiftRefreshEpoch = _riftRefreshEpoch;
            _outcome.CraftStock = _craftInventory.Snapshot();
            _outcome.CraftLooks = _craftInventory.LookSnapshot();
            _onEnd(_outcome);
        }

        // REQ: combat.md#實體碰撞 (D0-W2). Writes the transform as well as the body: PlayerPosition reads the transform, and
        // a second catch-up tick in the same frame must see the pushed position or it would push again.
        // Generation-side and presentation-side effects of a destruction; drops lie on the ground until the pickup rule
        // (Q-M6) exists.
        private void ApplyObjectEvents()
        {
            foreach (ObjectEvent ev in _encounter.ObjectEvents)
            {
                FireAftermath(ev);
                if (ev.Kind != ObjectEventKind.Destroyed)
                {
                    ShoveObject(ev);
                    continue;
                }

                _worldObjects.OnDestroyed(ev.ObjectId);
                if (ev.Harvested && WorldObjects.IsCrop(ev.ObjectId)) HarvestCropKnockdown(ev);
                else if (ev.Harvested) HarvestKnockdown(ev);
                ShatterObject(ev);
                if (WorldObjects.IsTreasure(ev.ObjectId))
            {
                int region = (int)(ev.ObjectId - WorldObjects.TreasureIdBase);
                _dungeonView?.RemoveMarker(region);
                int rolls = 1 + _plan.Regions[region].Tier;
                for (int i = 0; i < rolls; i++)
                {
                    if (_drops.TryRoll(SpawnRole.Elite, _plan.Elements.Elements, _plan.Elements.Percents, ref _materialRng, out MaterialStack drop))
                    {
                        _outcome.Materials.Add(drop);
                        Toast(_copy.Ui("ui.hud.material_drop").Replace("{material}", _copy.Material(drop.Key)));
                    }
                }
            }
            else if (WorldObjects.IsCrop(ev.ObjectId))
                {
                    _cropView?.Remove((int)(ev.ObjectId - WorldObjects.CropIdBase));
                }
                else if (WorldObjects.IsWall(ev.ObjectId))
                {
                    // ShatterObject already threw the debris and dropped the collider; fold the drawn stretch away.
                    _settlementView?.RemoveWall((int)(ev.ObjectId - WorldObjects.WallIdBase));
                }
                else if (WorldObjects.IsDungeonProp(ev.ObjectId) || WorldObjects.IsSettlementProp(ev.ObjectId))
                {
                    // ShatterObject already replaced the drawn prop with debris; nothing else stands on it.
                }
                else if (ev.ObjectId >= WorldObjects.FieldIdBase)
                {
                    var root = _fieldView?.Root((int)(ev.ObjectId - WorldObjects.FieldIdBase));
                    if (root) root.SetActive(false);
                }
                else if (WorldObjects.IsBuilding(ev.ObjectId))
                {
                    _settlementView?.RemoveBuilding((int)(ev.ObjectId - WorldObjects.BuildingIdBase));
                }
                else
                {
                    _scatterField?.Remove(ev.ObjectId);
                }
            }
        }

        // REQ: destructibles.md#物理 — a hit shoves the object (first hit wakes it into a rigidbody); presentation only.
        private void ShoveObject(in ObjectEvent ev)
        {
            if (_objectPhysics == null || !_worldObjects.CanBeShoved(ev.ObjectId) ||
                !_worldObjects.TryGet(ev.ObjectId, out DestructibleCandidate c) ||
                !TryCasterPosition(ev.SourceId, out float3 source))
            {
                return;
            }

            float massKg = ObjectImpulse.MassKg(c.Composition, c.VolumeL);
            float3 impulse = ImpulseFor(ev, c, source, massKg);
            if (math.lengthsq(impulse) == 0f)
            {
                return;
            }

            GameObject root = ObjectRoot(ev.ObjectId);
            if (root != null)
            {
                _objectPhysics.Wake(ev.ObjectId, root, math.max(massKg, 1f), impulse, c.Center);
            }
        }

        // REQ: destructibles.md#破壞與掉落 — the object is replaced by debris where it stands now (a woken one may have
        // rolled away from its generated spot). The drawn scatter root is ours after ObjectRoot detaches it.
        private void ShatterObject(in ObjectEvent ev)
        {
            if (_objectPhysics == null || !_worldObjects.TryGet(ev.ObjectId, out DestructibleCandidate c))
            {
                return;
            }

            float massKg = ObjectImpulse.MassKg(c.Composition, c.VolumeL);
            float3 impulse = TryCasterPosition(ev.SourceId, out float3 source) ? ImpulseFor(ev, c, source, massKg) : float3.zero;
            GameObject woken = _objectPhysics.WokenRoot(ev.ObjectId);
            GameObject root = ObjectRoot(ev.ObjectId);
            float3 center = woken != null ? (float3)woken.GetComponent<Rigidbody>().worldCenterOfMass : c.Center;
            _objectPhysics.Shatter(ev.ObjectId, root, center, c.HitRadiusM, massKg, impulse, ev.Drop);
            if (root != null && !WorldObjects.IsBuilding(ev.ObjectId))
            {
                Destroy(root);
            }
        }

        private float3 ImpulseFor(in ObjectEvent ev, in DestructibleCandidate c, float3 source, float massKg)
        {
            int gust = (ev.Reactions & ObjectReaction.Gust) != 0 ? _envMaterials.GustImpulsePercent : 100;
            return ObjectImpulse.Compute(_rig.Config, source, c.Center, ev.Power, gust, massKg, _objectPhysics.Tuning);
        }

        // REQ: docs/design/destructibles.md#地上的素材 (Q-M6) — 1 m auto-pickup into run materials.
        private void CollectGroundPickups(float3 playerPosition)
        {
            if (_objectPhysics == null)
            {
                return;
            }

            _pickupBuffer.Clear();
            if (_objectPhysics.CollectPickups(playerPosition, _pickupBuffer) == 0)
            {
                return;
            }

            for (int i = 0; i < _pickupBuffer.Count; i++)
            {
                GroundDrop drop = _pickupBuffer[i];
                int tier = drop.Kind == GroundDropKind.Gem ? 3 : 1;
                _outcome.Materials.Add(new MaterialStack(new MaterialKey(drop.Element, tier), math.max(1, _utilityModifiers.PickupMultiplier)));
            }
        }

        // REQ: everyday-objects.md#擺設點 (Q-A17) — Floor props block creatures and can be hit like the dungeon's
        // wall-foot props; WallLean tools are registered too, so ids stay RunProps indices, but never hit or block.
        private void AttachSettlementProps(System.Func<float3, float> groundAltitude)
        {
            var bodies = new List<WorldObjects.PropBody>(_placedProps.Count);
            var settlementOf = new List<int>(_placedProps.Count);
            var solid = new List<bool>(_placedProps.Count);
            foreach (SettlementProps.Placed p in _placedProps)
            {
                bodies.Add(new WorldObjects.PropBody(p.Prop.Direction, groundAltitude(p.Prop.Direction), p.Prop.RadiusM,
                    p.HeightM, p.Substance, p.VolumeL, false, p.NameKey));
                settlementOf.Add(p.Prop.Settlement);
                solid.Add(RunProps.Blocks(p.Prop.Stance));
            }

            _worldObjects.AttachSettlementProps(bodies, settlementOf, solid);
        }

        // The drawn root of an object: its woken body, its building, or its scatter item (detached from streaming, since
        // the caller is about to turn it into a rigidbody or debris). Null when nothing is drawn there.
        private GameObject ObjectRoot(long id)
        {
            GameObject woken = _objectPhysics.WokenRoot(id);
            if (woken != null)
            {
                return woken;
            }

            if (WorldObjects.IsCrop(id)) return _cropView?.Root((int)(id - WorldObjects.CropIdBase));
            if (WorldObjects.IsWall(id))
            {
                int wall = (int)(id - WorldObjects.WallIdBase);
                return _settlementView != null && wall < _settlementView.WallSegments.Count ? _settlementView.WallSegments[wall] : null;
            }

            if (WorldObjects.IsSettlementProp(id)) return _propView?.Root((int)(id - WorldObjects.SettlementPropIdBase));
            if (WorldObjects.IsDungeonProp(id)) return TrialPropRoot(id);
            if (id >= WorldObjects.FieldIdBase) return _fieldView?.Root((int)(id - WorldObjects.FieldIdBase));
            if (WorldObjects.IsTreasure(id))
            {
                return _dungeonView?.MarkerFor((int)(id - WorldObjects.TreasureIdBase));
            }

            if (WorldObjects.IsBuilding(id))
            {
                GameObject b = _settlementView != null ? _settlementView.Buildings[(int)(id - WorldObjects.BuildingIdBase)] : null;
                return b != null && b.activeSelf ? b : null;
            }

            return _scatterField != null ? _scatterField.Detach(id) : null;
        }

        private bool TryCasterPosition(int sourceId, out float3 position)
        {
            if (sourceId < 0 || sourceId >= _encounter.Units.Count)
            {
                position = default;
                return false;
            }

            position = _encounter.Units[sourceId].Position;
            return true;
        }

        private bool IsNight(float3 direction)
        {
            // REQ: weather.md#時段 — the rule-layer sun (SolarClock), not the drawn light, so every client agrees.
            return SolarClock.SunElevationPermille(math.normalize(direction), _nowMs) < 0;
        }

        private void ApplyPlayerPush()
        {
            float3 push = _encounter.PlayerPush;
            if (math.all(push == float3.zero))
            {
                return;
            }

            Transform t = _rig.Character.transform;
            Vector3 moved = t.position + new Vector3(push.x, push.y, push.z);
            t.position = moved;
            _rig.Character.GetComponent<Rigidbody>().position = moved;
        }

        private float3 PlayerPosition()
        {
            Vector3 p = _rig.Character.transform.position;
            return new float3(p.x, p.y, p.z);
        }

        private float3 BesidePlayer(float3 player, int slot)
        {
            float3 up = _rig.Config.ToDirection(player);
            PlanetFrame f = PlanetFrame.FromUp(up);
            float side = slot == 0 ? 1.5f : -1.5f;
            return math.normalize(player + f.East * side - f.North * 1.5f);
        }

        private static Element ElementOfSurge(string affixId)
        {
            string name = affixId.Substring("affix_".Length, affixId.Length - "affix_".Length - "_surge".Length);
            return (Element)Enum.Parse(typeof(Element), name, true);
        }

        private static CreatureDef FindForm(IReadOnlyList<CreatureDef> pool, string id)
        {
            foreach (CreatureDef c in pool)
            {
                if (c.Id == id)
                {
                    return c;
                }
            }

            throw new InvalidOperationException("plan references a form outside the wild pool: " + id);
        }

        private void CreateView(EncounterUnit u, SpawnRole role)
        {
            // REQ: art-asset-pipeline.md#佔位模型 — the factory is the model-replacement seam; D0 uses placeholders.
            ICreatureView view = _viewFactory.Create(
                new CreatureViewRequest(u.Def, u.Side == EncounterSide.Player, role, u.BodyRadiusM, LookOf(u)));
            _views[u.Id] = view;
            _viewDefs[u.Id] = u.Def;
            _viewRoles[u.Id] = role;
            EnsureViewCacheCapacity(u.Id);
            _viewSynced[u.Id] = false;
            AttachUnitGearAndShield(u, view.Root);
            // Combat can attach the camera before the first render-frame pose update.
            view.Root.position = u.Position;
            view.Root.gameObject.SetActive(u.Fielded);
        }

        // REQ: planet-world.md#自然生物 — wild units show their drawn look, party creatures the look kept from capture.
        private IndividualLook LookOf(EncounterUnit u)
        {
            if (u.Individual != null)
            {
                return u.Individual.Look;
            }

            if (_setup.Owned != null && _unitSaveIds.TryGetValue(u.Id, out int saveId))
            {
                foreach (OwnedCreature o in _setup.Owned)
                {
                    if (o.InstanceId == saveId && o.Look.HasValue)
                    {
                        return o.Look.Value;
                    }
                }
            }

            return IndividualLook.Neutral;
        }

        // REQ: gear-looks.md#範圍, #宙獸格擋護盾 — party creatures carry their equipped weapons/shields in virtual big
        // hands, hang their charm in front, and show their armour-derived pattern on the block shield VFX.
        private void AttachUnitGearAndShield(EncounterUnit u, Transform root)
        {
            GearLookSpec upper = null;
            GearLookSpec lower = null;
            if (_unitSaveIds.TryGetValue(u.Id, out int saveId) && _setup.Equipment != null && _craftCatalog != null)
            {
                List<PaperdollGear> worn = CreatureGearAttachments.CollectFor(saveId, _setup.Equipment, _craftCatalog);
                if (worn.Count > 0)
                {
                    var gearRoot = new GameObject("CreatureGear").transform;
                    gearRoot.SetParent(root, false);
                    Bounds body = CreatureGearAttachments.ComputeBounds(root.gameObject);
                    for (int i = 0; i < worn.Count; i++)
                    {
                        PaperdollGear g = worn[i];
                        if (g.Slot == Crafting.EquipmentSlots.Upper) upper = g.Spec;
                        else if (g.Slot == Crafting.EquipmentSlots.Lower) lower = g.Spec;
                        else CreatureGearAttachments.AttachCreatureGear(root, gearRoot, g, _gearMaterial, _handMaterial, body, _gearMeshes);
                    }
                }
            }

            if (_gearMaterial != null)
            {
                BlockShieldSpec shieldSpec = GearLooks.BlockShieldFor(upper, lower, PlaceholderCreatureViewFactory.ColorOf(u.Def));
                _blockShields[u.Id] = CreatureGearAttachments.AttachBlockShield(root, shieldSpec, _gearMaterial, u.BodyRadiusM, _gearMeshes);
            }
        }

        private void SyncViews()
        {
            foreach (EncounterUnit u in _encounter.Units)
            {
                if (!_views.TryGetValue(u.Id, out ICreatureView view))
                {
                    continue;
                }

                if (_viewDefs.TryGetValue(u.Id, out CreatureDef shownDef) && shownDef != u.Def)
                {
                    view.Dispose();
                    CreateView(u, _viewRoles[u.Id]);
                    view = _views[u.Id];
                }

                Transform t = view.Root;
                bool wildGone = _wild.TryGetValue(u.Id, out WildInfo wi) && wi.Gone;
                bool visible = (u.Fielded || (_wild.ContainsKey(u.Id) && !wildGone)) && !wildGone && !u.IsHidden &&
                    !IsHiddenByTrial(u);

                _objectPhysics?.SyncPusher(u.Id, visible && !u.Combatant.IsFainted, u.Position, u.CollisionRadiusM);
                if (IsFleeing(u.Id))
                {
                    continue;
                }

                if (t.gameObject.activeSelf != visible)
                {
                    t.gameObject.SetActive(visible);
                    if (u.Id < _viewSynced.Length) _viewSynced[u.Id] = false;
                }

                if (!visible)
                {
                    continue;
                }

                EnsureViewCacheCapacity(u.Id);
                float3 up = _rig.Config.ToDirection(u.Position);
                if (HoldForHitstop(u, t))
                {
                    continue;
                }

                float3 viewPos = u.Position;
                bool overloaded = u.Combatant.IsOverloaded && u.Def == u.BaseDef;
                if (!_viewSynced[u.Id] ||
                    math.distancesq(_viewLastPos[u.Id], viewPos) > 1e-10f ||
                    math.distancesq(_viewLastFwd[u.Id], u.Forward) > 1e-10f)
                {
                    t.SetPositionAndRotation(viewPos, quaternion.LookRotationSafe(u.Forward, up));
                    _viewLastPos[u.Id] = viewPos;
                    _viewLastFwd[u.Id] = u.Forward;
                }

                if (!_viewSynced[u.Id] || _viewLastOverload[u.Id] != overloaded)
                {
                    t.localScale = overloaded ? new Vector3(1.15f, 1.15f, 1.15f) : Vector3.one;
                    _viewLastOverload[u.Id] = overloaded;
                }

                _viewSynced[u.Id] = true;
                if (u.Combatant.IsFainted)
                {
                    view.ShowFainted();
                }

                if (_blockShields.TryGetValue(u.Id, out GameObject shield) && shield != null)
                {
                    bool showShield = u.IsBlocking && !u.Combatant.IsFainted;
                    if (shield.activeSelf != showShield)
                    {
                        shield.SetActive(showShield);
                    }
                }
            }
        }

        private void EnsureViewCacheCapacity(int unitId)
        {
            if (unitId < _viewSynced.Length)
            {
                return;
            }

            int size = math.max(unitId + 1, math.max(_viewSynced.Length * 2, 16));
            Array.Resize(ref _viewHeld, size);
            Array.Resize(ref _heldViewPos, size);
            Array.Resize(ref _viewSynced, size);
            Array.Resize(ref _viewLastPos, size);
            Array.Resize(ref _viewLastFwd, size);
            Array.Resize(ref _viewLastOverload, size);
        }

        // REQ: combat-feel.md#分層 — hitstop holds only the view (pose + small jitter); u.Position and the tick keep running,
        // so the view snaps to the rule position when the hold ends. Fainted units are never held (ShowFainted must run).
        private bool HoldForHitstop(EncounterUnit u, Transform t)
        {
            EnsureViewCacheCapacity(u.Id);
            if (_hitFeel == null || u.Combatant.IsFainted || !_hitFeel.IsFrozen(u.Id))
            {
                if (_viewHeld[u.Id])
                {
                    _viewHeld[u.Id] = false;
                    _viewSynced[u.Id] = false;
                }

                return false;
            }

            if (!_viewHeld[u.Id])
            {
                _viewHeld[u.Id] = true;
                _heldViewPos[u.Id] = t.position;
                _viewSynced[u.Id] = false;
            }

            t.position = _heldViewPos[u.Id] + _hitFeel.Jitter(u.BodyRadiusM * 0.06f);
            return true;
        }

        private bool IsFleeing(int unitId)
        {
            for (int i = 0; i < _fleeing.Count; i++)
            {
                if (_fleeing[i].UnitId == unitId)
                {
                    return true;
                }
            }

            return false;
        }

        private void StartFleeing(int unitId)
        {
            if (!_views.TryGetValue(unitId, out ICreatureView view))
            {
                return;
            }

            EncounterUnit u = _encounter.Units[unitId];
            float3 pos = u.Position;
            float3 up = _rig.Config.ToDirection(pos);
            float3 away = pos - PlayerPosition();
            away -= up * math.dot(away, up);
            if (math.lengthsq(away) < 1e-6f)
            {
                away = u.Forward - up * math.dot(u.Forward, up);
            }

            if (math.lengthsq(away) < 1e-6f)
            {
                away = math.cross(up, math.abs(up.x) < 0.9f ? new float3(1f, 0f, 0f) : new float3(0f, 1f, 0f));
            }

            float3 dir = math.normalize(away);
            view.Root.gameObject.SetActive(true);
            _fleeing.Add(new FleeingView
            {
                UnitId = unitId,
                Position = pos,
                Direction = dir,
                BodyRadiusM = u.BodyRadiusM,
                RemainingSec = FleeDurationSec,
            });
        }

        private void UpdateFleeingViews(float dt)
        {
            if (_fleeing.Count == 0 || dt <= 0f)
            {
                return;
            }

            for (int i = _fleeing.Count - 1; i >= 0; i--)
            {
                FleeingView f = _fleeing[i];
                f.RemainingSec -= dt;
                if (!_views.TryGetValue(f.UnitId, out ICreatureView view))
                {
                    _fleeing.RemoveAt(i);
                    continue;
                }

                Transform t = view.Root;
                if (f.RemainingSec <= 0f)
                {
                    t.gameObject.SetActive(false);
                    _fleeing.RemoveAt(i);
                    continue;
                }

                float3 up = _rig.Config.ToDirection(f.Position);
                // Re-project the tangent direction onto the sphere as the creature runs across the curved surface.
                float3 dir = f.Direction - up * math.dot(f.Direction, up);
                dir = math.lengthsq(dir) > 1e-6f ? math.normalize(dir) : f.Direction;
                f.Direction = dir;

                float3 stepped = f.Position + dir * (FleeSpeedMps * dt);
                float3 surfaceDir = _rig.Config.ToDirection(stepped);
                float alt = _surface != null ? _surface.GroundAltitude(surfaceDir) : 0f;
                f.Position = _rig.Config.ToWorld(surfaceDir, alt + f.BodyRadiusM);

                t.SetPositionAndRotation(f.Position, quaternion.LookRotationSafe(dir, surfaceDir));
                float scale = f.RemainingSec < FleeFadeSec ? math.saturate(f.RemainingSec / FleeFadeSec) : 1f;
                t.localScale = new Vector3(scale, scale, scale);
            }
        }

        private void DispatchCombatFeedback(in EncounterEvent ev, float3 playerPos)
        {
            if (ev.Kind == EncounterEventKind.Struck || ev.Kind == EncounterEventKind.Scorched || ev.Kind == EncounterEventKind.Quaked)
            {
                StruckFeedback(ev, playerPos);
                // REQ: planet-world.md#地震噴發 — the ground splitting underfoot throws the player clear of the crack.
                if (ev.Kind == EncounterEventKind.Quaked && ev.TargetId == Encounter.PlayerCharacterId && _rig.Character != null)
                {
                    _rig.Character.Launch((Vector3)(_encounter.PlayerLaunchDirection * 4f), 6f);
                }

                return;
            }

            if (_feedback == null)
            {
                return;
            }

            bool playerSource = ev.SourceId == Encounter.PlayerCharacterId;
            if (!playerSource && (ev.SourceId < 0 || ev.SourceId >= _encounter.Units.Count))
            {
                return;
            }

            EncounterUnit src = playerSource
                ? (_mainId >= 0 && _mainId < _encounter.Units.Count ? _encounter.Units[_mainId] : null)
                : _encounter.Units[ev.SourceId];
            float3 srcPos = playerSource ? playerPos : src.Position;
            float3 srcFwd = playerSource
                ? (_rig.Character != null ? (float3)_rig.Character.transform.forward : new float3(0f, 0f, 1f))
                : src.Forward;
            MoveDef move = src != null && ev.Slot >= 0 && ev.Slot < src.Moves.Count ? src.MoveDefAt(ev.Slot) : null;
            Color elemColor = move != null ? PlaceholderCreatureViewFactory.ColorOf(move.Element) : Color.white;

            if (ev.Kind == EncounterEventKind.Cast)
            {
                float3 up = _rig.Config.ToDirection(srcPos);
                _feedback.ShowCast(srcPos, srcFwd, up, move, elemColor);
                _feelBatches[FeelBatchIndex(ev.SourceId, ev.Slot)].HadCast = true;
                return;
            }

            float3 targetPos;
            float3 targetFwd;
            float targetRadius;
            if (ev.TargetId == Encounter.PlayerCharacterId)
            {
                targetPos = playerPos;
                targetFwd = _rig.Character != null ? (float3)_rig.Character.transform.forward : srcFwd;
                targetRadius = _balance.Collision.CharacterMm * 0.001f;
            }
            else if (ev.TargetId >= 0 && ev.TargetId < _encounter.Units.Count)
            {
                EncounterUnit dst = _encounter.Units[ev.TargetId];
                targetPos = dst.Position;
                targetFwd = dst.Forward;
                targetRadius = dst.BodyRadiusM;
            }
            else
            {
                return;
            }

            float3 targetUp = _rig.Config.ToDirection(targetPos);
            if (ev.Kind == EncounterEventKind.Miss)
            {
                _feedback.ShowMiss(targetPos, targetFwd, targetUp, targetRadius);
            }
            else if (ev.Kind == EncounterEventKind.Hit)
            {
                if (ev.TargetId == Encounter.PlayerCharacterId)
                {
                    _feedback.ShowHit(targetPos, targetFwd, targetUp, targetRadius, ev.Amount, elemColor, HitTier.Light, false);
                    _hitFeel?.PlayPlayerHit();
                    return;
                }

                EncounterUnit dst = _encounter.Units[ev.TargetId];
                Element hitElement = src != null && ev.Slot >= 0 && ev.Slot < src.Moves.Count ? src.Moves[ev.Slot].Element : Element.Wood;
                int resist = dst.Combatant.EffectiveResistPercent(hitElement, _nowMs);
                bool knockedOut = dst.Combatant.IsFainted;
                HitTier tier = HitFeel.Classify(_hitFeel != null ? _hitFeel.Tuning : HitFeelTuning.Default, ev.Amount,
                    dst.Combatant.MaxHp, resist, knockedOut);
                _feedback.ShowHit(targetPos, targetFwd, targetUp, targetRadius, ev.Amount, elemColor, tier,
                    HitFeel.IsWeakness(resist, ev.Amount));
                AddFeelTarget(ev.SourceId, ev.Slot, ev.TargetId, tier, (src != null && src.IsBoss) || dst.IsBoss,
                    math.distance(targetPos, playerPos));
                if (knockedOut && dst.Side == EncounterSide.Wild)
                {
                    // Slow-mo marks the player's win; the player's own creature going down only gets the hitstop.
                    _hitFeel?.PlaySlowMo(dst.IsBoss);
                }

                if (dst.IsBoss)
                {
                    BossPhaseFeedback(dst, targetFwd, targetUp, elemColor);
                }
            }
            else if (ev.Kind == EncounterEventKind.Support)
            {
                _feedback.ShowSupport(targetPos, targetFwd, targetUp, targetRadius, ev.Amount);
            }
            else if (ev.Kind == EncounterEventKind.Blocked)
            {
                _feedback.ShowBlock(targetPos, targetFwd, targetUp, targetRadius, perfect: false);
            }
            else if (ev.Kind == EncounterEventKind.PerfectBlock)
            {
                _feedback.ShowBlock(targetPos, targetFwd, targetUp, targetRadius, perfect: true);
            }
            else if (ev.Kind == EncounterEventKind.GuardBroken)
            {
                _feedback.ShowGuardBreak(targetPos, targetFwd, targetUp, targetRadius);
            }
            else if (ev.Kind == EncounterEventKind.PerfectDodge)
            {
                _feedback.ShowPerfectDodge(targetPos, targetFwd, targetUp, targetRadius);
            }
            else if (ev.Kind == EncounterEventKind.Reflected)
            {
                _feedback.ShowHit(targetPos, targetFwd, targetUp, targetRadius, ev.Amount, elemColor, HitTier.Medium, false);
            }
            else if (ev.Kind == EncounterEventKind.Staggered)
            {
                _feedback.ShowStagger(targetPos, targetFwd, targetUp, targetRadius);
            }
        }

        // REQ: weather.md#落雷 — a strike has no caster, so it gets its own feedback: a heavy thunder-coloured hit.
        private void StruckFeedback(in EncounterEvent ev, float3 playerPos)
        {
            if (_feedback == null) return;
            // Scorched ticks every second while standing in flames: lighter feedback than a lightning strike.
            bool fire = ev.Kind == EncounterEventKind.Scorched;
            Element element = fire ? Element.Fire : ev.Kind == EncounterEventKind.Quaked ? Element.Earth : Element.Thunder;
            Color thunder = PlaceholderCreatureViewFactory.ColorOf(element);
            HitTier tier = fire ? HitTier.Light : HitTier.Heavy;
            if (ev.TargetId == Encounter.PlayerCharacterId)
            {
                float3 fwd = _rig.Character != null ? (float3)_rig.Character.transform.forward : new float3(0f, 0f, 1f);
                _feedback.ShowHit(playerPos, fwd, _rig.Config.ToDirection(playerPos), _balance.Collision.CharacterMm * 0.001f,
                    ev.Amount, thunder, tier, false);
                _hitFeel?.PlayPlayerHit();
                return;
            }

            if (ev.TargetId < 0 || ev.TargetId >= _encounter.Units.Count) return;
            EncounterUnit dst = _encounter.Units[ev.TargetId];
            _feedback.ShowHit(dst.Position, dst.Forward, _rig.Config.ToDirection(dst.Position), dst.BodyRadiusM, ev.Amount,
                thunder, tier, false);
        }

        private static int[][] NewFeelTargets()
        {
            var t = new int[MaxFeelBatches][];
            for (int i = 0; i < t.Length; i++)
            {
                t[i] = new int[MaxFeelTargets];
            }

            return t;
        }

        private int FeelBatchIndex(int sourceId, int slot)
        {
            for (int i = 0; i < _feelBatchCount; i++)
            {
                if (_feelBatches[i].SourceId == sourceId && _feelBatches[i].Slot == slot)
                {
                    return i;
                }
            }

            // Overflow (more than 16 distinct casts in one 50 ms tick) folds into the last batch: still one hitstop there.
            if (_feelBatchCount == MaxFeelBatches)
            {
                return MaxFeelBatches - 1;
            }

            _feelBatches[_feelBatchCount] = new CastFeelBatch
            {
                SourceId = sourceId, Slot = slot, Tier = HitTier.Miss, NearestM = float.MaxValue,
            };
            return _feelBatchCount++;
        }

        private void AddFeelTarget(int sourceId, int slot, int targetId, HitTier tier, bool boss, float distanceM)
        {
            int i = FeelBatchIndex(sourceId, slot);
            ref CastFeelBatch b = ref _feelBatches[i];
            if (tier > b.Tier)
            {
                b.Tier = tier;
            }

            b.Boss |= boss;
            b.NearestM = math.min(b.NearestM, distanceM);
            if (b.TargetCount < MaxFeelTargets)
            {
                _feelTargets[i][b.TargetCount++] = targetId;
            }
        }

        private void FlushHitFeel()
        {
            if (_hitFeel == null)
            {
                return;
            }

            for (int i = 0; i < _feelBatchCount; i++)
            {
                CastFeelBatch b = _feelBatches[i];
                if (b.TargetCount == 0)
                {
                    continue;
                }

                // No Cast event from this (source, slot) in the tick means a field tick (casts resolve in the tick they start).
                HitTier tier = b.HadCast ? b.Tier : HitFeel.CapForFieldTick(b.Tier);
                _hitFeel.PlayCast(b.SourceId, _feelTargets[i], b.TargetCount, tier, b.Boss, b.NearestM);
            }

            _feelBatchCount = 0;
        }

        // REQ: combat-feel.md#BOSS-戰加強 — shockwave at HP 66 % and 33 % (presentation only; behaviour change is Q-C48).
        private void BossPhaseFeedback(EncounterUnit boss, float3 forward, float3 up, Color elemColor)
        {
            long hp1000 = (long)boss.Combatant.Hp * 1000;
            int passed = hp1000 <= 333L * boss.Combatant.MaxHp ? 2 : hp1000 <= 666L * boss.Combatant.MaxHp ? 1 : 0;
            _bossPhaseLinesPassed.TryGetValue(boss.Id, out int before);
            if (passed <= before || boss.Combatant.IsFainted)
            {
                return;
            }

            _bossPhaseLinesPassed[boss.Id] = passed;
            _feedback.ShowBossPhase(boss.Position, forward, up, boss.BodyRadiusM, elemColor);
            _hitFeel?.PlayCast(boss.Id, _feelTargets[0], 0, HitTier.Knockout, true, 0f);
            // Scales with the body so a giant boss and its 9× shockwave ring both fit in frame (暫定).
            _hitFeel?.PlayPhasePullBack(math.clamp(boss.BodyRadiusM * 1.5f, 2f, 6f));
        }

        private void Toast(string text)
        {
            _toast = text;
            _toastUntilMs = _nowMs + 2500;
        }

        private void OnGUI()
        {
            if (_rig == null || _ended)
            {
                return;
            }

            _label ??= new GUIStyle(GUI.skin.label) { fontSize = 18, richText = true };
            _weatherLabel ??= new GUIStyle(_label) { fontSize = 14, wordWrap = true };
            _worldBarLabelStyle ??= new GUIStyle(_label) { fontSize = 14, alignment = TextAnchor.MiddleCenter };
            if (!_started)
            {
                return;
            }

            if (Event.current.type == EventType.Repaint)
            {
                DrawWorldBars();
                _feedback?.DrawFloatingTexts(_rig.Camera);
                _hitFeel?.DrawOverlay();
                DrawLockMarker();
            }

            if (_journal != null)
            {
                _journal.Draw(DrawJournal, CloseJournal);
            }
        }

        // REQ: combat.md#指定目標 (D0-W4). Drawn for idle targets too (DrawWorldBars skips those), above where the HP bar
        // and name sit, so the lock is visible before the fight starts.
        private void DrawLockMarker()
        {
            Vector3 head;
            if (_lockedObjectId >= 0)
            {
                // Over the top of the hit sphere: the drawn object roughly fills it.
                head = (Vector3)_lockedObject.Center +
                    (Vector3)_rig.Config.ToDirection(_lockedObject.Center) * (_lockedObject.HitRadiusM + 0.3f);
            }
            else if (_lockedTarget >= 0 && _views[_lockedTarget].Root.gameObject.activeSelf)
            {
                EncounterUnit u = _encounter.Units[_lockedTarget];
                head = (Vector3)u.Position + (Vector3)_rig.Config.ToDirection(u.Position) * (u.BodyRadiusM * 2.6f + 0.3f);
            }
            else
            {
                return;
            }

            Vector3 sp = _rig.Camera.WorldToScreenPoint(head);
            if (sp.z <= 0f)
            {
                return;
            }

            _markerStyle ??= new GUIStyle(_label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 28,
                normal = { textColor = new Color(1f, 0.85f, 0.2f) },
            };
            GUI.Label(new Rect(sp.x - 20, Screen.height - sp.y - 58, 40, 32), "▼", _markerStyle);
        }

        private string LockedTargetName() =>
            _lockedObjectId >= 0 ? _copy.Ui(_lockedObjectNameKey)
            : _lockedTarget >= 0 ? _copy.Name(_encounter.Units[_lockedTarget].Def.Id)
            : _copy.Ui("ui.hud.target_none");

        private void DrawInteraction()
        {
            var style = new GUIStyle(_label) { fontSize = 16, alignment = TextAnchor.MiddleCenter, wordWrap = true };
            if (_interactTarget < 0)
            {
                if (_interactable < 0)
                {
                    if (_trainers != null && (_team == null || !_team.InCombat) && !_encounter.HasActiveTrainerBattle &&
                        !HasActiveBeginnerTrainerBattle && _activeEncounterTrainerId < 0)
                    {
                        int nearTrainer = _trainers.NearestInteractable(_rig.Config.ToDirection(PlayerPosition()),
                            _rig.Config.Radius);
                        if (nearTrainer >= 0)
                        {
                            string tName = _copy.Ui("ui.trainer.prof." + _trainers.Trainers[nearTrainer].ProfessionId);
                            string tPrompt = _copy.Ui("ui.trainer.interact_prompt")
                                .Replace("{key}", BindingLabel(_interactAction))
                                .Replace("{trainer}", tName);
                            GUI.Box(new Rect(Screen.width / 2f - 180, Screen.height - 330, 360, 40), GUIContent.none);
                            GUI.Label(new Rect(Screen.width / 2f - 175, Screen.height - 328, 350, 36), tPrompt, style);
                        }
                    }

                    return;
                }

                string prompt = _copy.Ui("ui.hud.interact_prompt").Replace("{key}", BindingLabel(_interactAction))
                    .Replace("{target}", _copy.Name(_encounter.Units[_interactable].Def.Id));
                GUI.Box(new Rect(Screen.width / 2f - 180, Screen.height - 330, 360, 40), GUIContent.none);
                GUI.Label(new Rect(Screen.width / 2f - 175, Screen.height - 328, 350, 36), prompt, style);
                return;
            }

            var box = new Rect(Screen.width / 2f - 230, Screen.height * 0.35f, 460, 230);
            GUI.Box(box, GUIContent.none);
            GUI.Label(new Rect(box.x + 10, box.y + 8, box.width - 20, 30),
                "<b>" + _copy.Name(_encounter.Units[_interactTarget].Def.Id) + "</b>", style);
            bool standoff = _encounter.IsConfrontationStandoff(_interactTarget);
            string[] keys = { "ui.interact.observe", "ui.interact.provoke", "ui.interact.pet", "ui.interact.close" };
            for (int i = 0; i < keys.Length; i++)
            {
                string text = standoff && i == (int)InteractChoice.Pet ? "協助此方" : _copy.Ui(keys[i]);
                GUI.Label(new Rect(box.x + 10, box.y + 42 + i * 30, box.width - 20, 28),
                    (int)_interactChoice == i ? "▶ <b>" + text + "</b> ◀" : text, style);
            }

            if (_observeText != null)
            {
                GUI.Label(new Rect(box.x + 10, box.y + 164, box.width - 20, 60), _observeText,
                    new GUIStyle(style) { fontSize = 14 });
            }
        }

        private void DrawWorldBars()
        {
            Camera cam = _rig.Camera;
            foreach (EncounterUnit u in _encounter.Units)
            {
                // Units whose view was disposed (finished trainer and trial battles) stay in the encounter.
                if (!_views.TryGetValue(u.Id, out ICreatureView barView) || !barView.Root.gameObject.activeSelf)
                {
                    continue;
                }

                bool wild = u.Side == EncounterSide.Wild;
                string affixPlate = null;
                bool plated = wild && !u.Combatant.IsFainted && _trial != null &&
                    _trial.EliteAffixPlates.TryGetValue(u.Id, out affixPlate);
                // An affixed elite shows its plate before the fight too, so "推門 → 遇敵" reads what is waiting.
                if (wild && !u.Engaged && !u.Combatant.IsFainted && !plated)
                {
                    continue;
                }

                Vector3 head = (Vector3)u.Position + (Vector3)_rig.Config.ToDirection(u.Position) * (u.BodyRadiusM * 2.6f + 0.3f);
                Vector3 sp = cam.WorldToScreenPoint(head);
                if (sp.z <= 0f || sp.z > 60f)
                {
                    continue;
                }

                if (plated)
                {
                    _affixPlateStyle ??= new GUIStyle(_worldBarLabelStyle)
                    {
                        fontSize = 13,
                        fontStyle = FontStyle.Bold,
                        normal = { textColor = new Color(1f, 0.74f, 0.28f) },
                    };
                    GUI.Label(new Rect(sp.x - 160, Screen.height - sp.y - 44, 320, 20), affixPlate, _affixPlateStyle);
                    if (!u.Engaged)
                    {
                        GUI.Label(new Rect(sp.x - 120, Screen.height - sp.y - 24, 240, 22), _copy.Name(u.Def.Id),
                            _worldBarLabelStyle);
                        continue;
                    }
                }

                var rect = new Rect(sp.x - 40, Screen.height - sp.y, 80, 8);
                GUI.DrawTexture(rect, Texture2D.blackTexture);
                float frac = u.Combatant.Hp / (float)u.Combatant.MaxHp;
                Color old = GUI.color;
                GUI.color = wild ? new Color(0.9f, 0.25f, 0.2f) : new Color(0.3f, 0.85f, 0.35f);
                GUI.DrawTexture(new Rect(rect.x, rect.y, rect.width * frac, rect.height), Texture2D.whiteTexture);
                GUI.color = old;
                string name = _copy.Name(u.Def.Id);
                if (wild && RoleOf(_wild[u.Id]) == SpawnRole.Boss)
                {
                    name = _copy.Epithet(_plan.PlanetTypeId, (int)(_plan.Seed % 3)) + name;
                }

                if (u.Combatant.IsFainted)
                {
                    name += " · " + _copy.Ui("ui.hud.knocked_out");
                }

                GUI.Label(new Rect(sp.x - 120, Screen.height - sp.y - 24, 240, 22), name, _worldBarLabelStyle);
            }
        }

        private void DrawQuestPanel()
        {
            var box = new Rect(16, 16, 460, 260);
            GUI.Box(box, GUIContent.none);
            GUILayout.BeginArea(new Rect(box.x + 10, box.y + 6, box.width - 20, box.height - 12));
            GUILayout.Label("<b>" + _copy.ChainTitle(_plan.ChainId) + "</b>", _label);
            GUILayout.Label(WeatherStatusText(), _weatherLabel);
            GUILayout.Label(WeatherMovementText(), _weatherLabel);
            if (_setup.IsBeginnerQuest && _bqTracker != null)
            {
                DrawBeginnerQuestHud();
            }
            else if (!_quest.IsComplete)
            {
                RunQuestStep s = _quest.Current;
                string text = _copy.Step(StepType(s.Kind), (int)(_plan.Seed % 3))
                    .Replace("{count}", (s.Count - _quest.Progress).ToString())
                    .Replace("{element}", _copy.Element(s.Element.ToString()))
                    .Replace("{poi}", _copy.Theme(_plan.Regions[s.Region].ThemeId))
                    .Replace("{boss}", _copy.Name(_plan.Spawns[_plan.Quest[_plan.Quest.Count - 1].TargetSpawn].CreatureId));
                GUILayout.Label(_copy.Ui("ui.hud.quest_tracker") + "：" + text,
                    new GUIStyle(_label) { wordWrap = true });
                if (TryQuestTarget(s, out float3 target))
                {
                    float3 here = _rig.Config.ToDirection(PlayerPosition());
                    float meters = math.acos(math.clamp(math.dot(here, target), -1f, 1f)) * _rig.Config.Radius;
                    // The bearing follows the view on the local tangent plane, including beyond the horizon.
                    bool hasBearing = DemoNavigation.TryBearing(here, target, _rig.CameraRig.Heading, out float angle);
                    string bearing = !hasBearing ? _copy.Ui("ui.hud.bearing_unavailable")
                        : math.abs(angle) < 10f ? _copy.Ui("ui.hud.bearing_ahead")
                        : _copy.Ui(angle < 0f ? "ui.hud.bearing_left" : "ui.hud.bearing_right")
                            .Replace("{angle}", math.abs(angle).ToString("0"));
                    GUILayout.Label($"{bearing} · {meters:0} m", _label);
                }
                else
                {
                    GUILayout.Label(_copy.Ui("ui.hud.no_quest_target"),
                        new GUIStyle(_label) { fontSize = 14, wordWrap = true });
                }
            }
            else
            {
                GUILayout.Label(_copy.Ui("ui.hud.quest_complete").Replace("{capture}", BindingLabel(_captureAction)),
                    new GUIStyle(_label) { wordWrap = true });
            }

            if (_region >= 0)
            {
                RunRegion r = _plan.Regions[_region];
                GUILayout.Label(_copy.Theme(r.ThemeId) + (r.AffixId != null ? " · " + _copy.AffixName(r.AffixId) + "：" + _copy.AffixDesc(r.AffixId) : string.Empty),
                    new GUIStyle(_label) { fontSize = 14, wordWrap = true });
            }

            GUILayout.EndArea();
        }

        internal bool TryQuestTarget(RunQuestStep step, out float3 target)
        {
            target = float3.zero;
            if (step.Kind == QuestStepKind.ReachPoi)
            {
                target = _plan.Regions[step.Region].Center;
                return true;
            }

            int capture = step.Kind == QuestStepKind.CaptureOne ? FindCaptureTarget(float.MaxValue) : -1;
            if (capture >= 0)
            {
                target = _rig.Config.ToDirection(_encounter.Units[capture].Position);
                return true;
            }

            float3 here = _rig.Config.ToDirection(PlayerPosition());
            float bestDot = -2f;
            foreach (KeyValuePair<int, WildInfo> kv in _wild)
            {
                EncounterUnit unit = _encounter.Units[kv.Key];
                if (kv.Value.Gone || unit.Combatant.IsFainted || unit.IsHidden)
                {
                    continue;
                }

                if ((step.Kind == QuestStepKind.DefeatBoss || step.Kind == QuestStepKind.DefeatElite) &&
                    kv.Value.Spawn != step.TargetSpawn)
                {
                    continue;
                }

                if (step.Kind == QuestStepKind.DefeatWild && RunPlanner.MainElement(unit.Def) != step.Element)
                {
                    continue;
                }

                float3 direction = _rig.Config.ToDirection(unit.Position);
                float dot = math.dot(here, direction);
                if (dot > bestDot)
                {
                    bestDot = dot;
                    target = direction;
                }
            }

            return bestDot > -2f;
        }

        private void DrawControlsPanel()
        {
            var box = new Rect(Screen.width - 346, 16, 330, 260);
            GUI.Box(box, GUIContent.none);
            string help = _copy.Ui(_inputHints.UsesGamepad ? "ui.hud.gamepad_help" : "ui.hud.exploration_help")
                .Replace("{jump}", BindingLabel(_actions.FindAction("Player/Jump")))
                .Replace("{roll}", BindingLabel(_rollAction))
                .Replace("{view}", BindingLabel(_actions.FindAction("Player/ToggleView")))
                .Replace("{interact}", BindingLabel(_interactAction))
                .Replace("{target}", BindingLabel(_cycleTargetAction))
                .Replace("{journal}", BindingLabel(_journalAction)).Replace("{codex}", BindingLabel(_codexAction))
                .Replace("{capture}", BindingLabel(_captureAction)).Replace("{cycle}", BindingLabel(_cycleVesselAction))
                .Replace("{abandon}", BindingLabel(_abandonAction));
            GUI.Label(new Rect(box.x + 10, box.y + 6, box.width - 20, box.height - 12),
                help,
                new GUIStyle(_label) { fontSize = 14, wordWrap = true });

            if (_team == null || _team.InCombat)
            {
                return;
            }

            int capture = FindCaptureTarget(CaptureReachM);
            if (capture < 0)
            {
                return;
            }

            float seconds = math.max(0f, (KnockedOutWindowMs - (_nowMs - _wild[capture].KnockedOutAtMs)) / 1000f);
            string prompt = _copy.Ui("ui.hud.capture_available")
                .Replace("{capture}", BindingLabel(_captureAction)).Replace("{cycle}", BindingLabel(_cycleVesselAction))
                .Replace("{name}", _copy.Name(_encounter.Units[capture].Def.Id))
                .Replace("{seconds}", seconds.ToString("0.0"));
            GUI.Box(new Rect(Screen.width / 2f - 220, Screen.height - 280, 440, 50), GUIContent.none);
            GUI.Label(new Rect(Screen.width / 2f - 210, Screen.height - 277, 420, 44), prompt,
                new GUIStyle(_label) { fontSize = 16, alignment = TextAnchor.MiddleCenter, wordWrap = true });
        }

        private void DrawTeamPanel()
        {
            float y = Screen.height - 220;
            var box = new Rect(16, y, math.min(900, Screen.width - 32), 210);
            GUI.Box(box, GUIContent.none);
            GUILayout.BeginArea(new Rect(box.x + 10, box.y + 6, box.width - 20, box.height - 12));
            GUILayout.BeginHorizontal();
            long rollCdLeft = math.max(0L, _lastRollAtMs + math.max(_balance.Player.RollDurationMs,
                (long)Math.Ceiling(_balance.Player.RollCooldownMs * _playerWeather.PlayerRollCooldownMultiplier *
                    (100 + _foodBuffs.GetRollCooldownModPercent(_nowMs)) / 100d)) - _nowMs);
            string rollText = _copy.Ui("ui.hud.roll_prompt").Replace("{key}", BindingLabel(_rollAction)) +
                (rollCdLeft > 0 ? $" ({rollCdLeft / 1000f:0.0}s)" : $" {_copy.Ui("ui.hud.cd_ready")}");
            GUILayout.Label($"◆ {_copy.Ui("ui.hud.hp")} {_vitals.Hp}/{_vitals.MaxHp}\n{rollText}",
                new GUIStyle(_label) { fontSize = 13 }, GUILayout.Width(135));
            if (_team != null)
            {
                foreach (int id in _team.Pool)
                {
                    EncounterUnit u = _encounter.Units[id];
                    bool active = In(_team.Active, id);
                    string mark = id == _mainId ? "★" : active ? "●" : "○";
                    string overloadTag = u.Combatant.IsOverloaded ? $" {_copy.Ui("ui.hud.overload_active")}" : string.Empty;
                    string cd = string.Empty;
                    if (active)
                    {
                        int slots = u.Combatant.Cooldowns.SlotCount;
                        for (int s = 0; s < slots; s++)
                        {
                            if (s > 0)
                            {
                                cd += " ";
                            }

                            cd += u.Combatant.Cooldowns.IsReady(s, _nowMs)
                                ? $"S{s + 1}:{_copy.Ui("ui.hud.cd_ready")}"
                                : $"S{s + 1}:{(u.Combatant.Cooldowns.ReadyAtMs(s) - _nowMs) / 1000f:0.0}s";
                        }
                    }

                    string state = u.Combatant.IsFainted ? _copy.Ui("ui.hud.knocked_out") : $"{_copy.Ui("ui.hud.hp")} {u.Combatant.Hp}/{u.Combatant.MaxHp}";
                    string traitHint = id == _mainId && u.Def.Trait != null
                        ? "\n" + _copy.Ui("ui.hud.trait_label").Replace("{trait}", _copy.Name(u.Def.Trait.Id))
                        : string.Empty;
                    Texture2D portrait = _portraits != null ? _portraits.FindCreature(u.Def.LineId, u.Def.Stage) : null;
                    if (portrait != null)
                    {
                        GUILayout.BeginHorizontal(GUILayout.Width(185));
                        Rect iconRect = GUILayoutUtility.GetRect(36f, 36f, GUILayout.ExpandWidth(false));
                        GUI.DrawTexture(iconRect, portrait, ScaleMode.ScaleToFit, true);
                        GUILayout.Label($"{mark} {_copy.Name(u.Def.Id)} LV{u.Level}{overloadTag}\n{state}\n{cd}{traitHint}",
                            new GUIStyle(_label) { fontSize = 13 }, GUILayout.Width(145));
                        GUILayout.EndHorizontal();
                    }
                    else
                    {
                        GUILayout.Label($"{mark} {_copy.Name(u.Def.Id)} LV{u.Level}{overloadTag}\n{state}\n{cd}{traitHint}",
                            new GUIStyle(_label) { fontSize = 13 }, GUILayout.Width(155));
                    }
                }
            }

            GUILayout.EndHorizontal();
            long cdLeft = _team != null ? _team.SwitchCooldownRemainingMs(_nowMs) : 0L;
            string cmd = _command.Kind switch
            {
                AiCommandKind.Focus => _copy.Ui("ui.hud.command_focus"),
                AiCommandKind.Follow => _copy.Ui("ui.hud.command_follow"),
                AiCommandKind.Retreat => _copy.Ui("ui.hud.command_retreat"),
                _ => _copy.Ui("ui.hud.command_free"),
            };
            string commands = _copy.Ui("ui.hud.command_bindings")
                .Replace("{focus}", BindingLabel(_focusAction)).Replace("{free}", BindingLabel(_freeAction))
                .Replace("{follow}", BindingLabel(_followAction)).Replace("{retreat}", BindingLabel(_retreatAction));
            string overloadPrompt = _mainId >= 0 && _team != null && _team.InCombat && _encounter.Units[_mainId].Def.Stage == CreatureStage.Adult
                && _overloadUnlocked.Contains(_mainId)
                && !_encounter.Units[_mainId].Combatant.IsOverloaded && !_encounter.Units[_mainId].Combatant.IsFainted
                ? "  " + _copy.Ui("ui.hud.overload_prompt").Replace("{key}", BindingLabel(_overloadAction))
                : string.Empty;
            GUILayout.Label($"[{BindingLabel(_selectFirstAction)} / {BindingLabel(_selectSecondAction)}] ★ {_copy.Ui("ui.hud.select_active")}  " +
                $"[{BindingLabel(_switchAction)}] {_copy.Ui("ui.hud.switch")}{(cdLeft > 0 ? $" ({cdLeft / 1000f:0.0}s)" : string.Empty)}{overloadPrompt}\n" +
                $"{commands}（{cmd}）\n" +
                _copy.Ui("ui.hud.target_cycle").Replace("{key}", BindingLabel(_cycleTargetAction))
                    .Replace("{target}", LockedTargetName()) + "\n" +
                $"[{BindingLabel(_cycleVesselAction)}] {_copy.Ui("ui.hud.cycle_vessel")}：{_copy.Ui("ui.vessel." + VesselKey(_vessel))}  " +
                _copy.Ui("ui.hud.capture_prompt").Replace("{key}", BindingLabel(_captureAction)).Replace("{vessel}", _copy.Ui("ui.vessel." + VesselKey(_vessel))),
                new GUIStyle(_label) { fontSize = 13, wordWrap = true });
            GUILayout.EndArea();
        }

        private static bool In(IReadOnlyList<int> list, int id)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] == id)
                {
                    return true;
                }
            }

            return false;
        }

        private static string VesselKey(VesselKind v) => v == VesselKind.TalismanCard ? "talisman_card"
            : v == VesselKind.GlassBead ? "glass_bead" : "magic_cube";

        private static string StepType(QuestStepKind k) => k switch
        {
            QuestStepKind.ReachPoi => "reach_poi",
            QuestStepKind.DefeatWild => "defeat_wild",
            QuestStepKind.DefeatElite => "defeat_elite",
            QuestStepKind.CaptureOne => "capture_one",
            _ => "defeat_boss",
        };

        private void OnEnable()
        {
            _runInput?.Enable();
            _globalInput?.Enable();
            if (IsDirectControlling)
            {
                _combatInput?.Enable();
            }
        }

        private void OnDisable()
        {
            CloseServiceOverlay();
            CloseJournal();
            _globalInput?.Disable();
            _runInput?.Disable();
            _combatInput?.Disable();
            _menuInput?.Disable();
        }

        private void OnDestroy()
        {
            _weatherView?.Dispose();
            _vortexView?.Dispose();
            _lightning?.Dispose();
            _fireView?.Dispose();
            _quakeView?.Dispose();
            _spray?.Dispose();
            _underwater?.Dispose();
            if (_sea != null) SeaWaves.Clear();
            CloseServiceOverlay();
            _serviceOverlay?.Dispose();
            _serviceOverlay = null;
            CloseJournal();
            DisposeHud();
            _inputHints?.Dispose();
            _globalInput?.Dispose();
            _runInput?.Dispose();
            _combatInput?.Dispose();
            _menuInput?.Dispose();
            _feedback?.Dispose();
            _hitFeel?.Dispose();
            DisposeTrial();
            DisposeLobbyGatekeepers();
            DisposeMainWorldNpcs();
            DisposeStarRifts();
            DisposeBeginnerVillage();
            _rig?.Dispose();
            PlanetLook.ClearGeology();
            if (_terrainMaterial != null)
            {
                Destroy(_terrainMaterial);
            }

            if (_playerMaterial != null)
            {
                Destroy(_playerMaterial);
            }

            foreach (ICreatureView view in _views.Values)
            {
                view.Dispose();
            }

            for (int i = 0; i < _gearMeshes.Count; i++)
            {
                if (_gearMeshes[i] != null) Destroy(_gearMeshes[i]);
            }
            _gearMeshes.Clear();
            if (_gearMaterial != null) Destroy(_gearMaterial);
            if (_handMaterial != null) Destroy(_handMaterial);
        }
    }
}
