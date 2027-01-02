using System;
using System.Collections.Generic;
using Cosmimera.Capture;
using Cosmimera.Codex;
using Cosmimera.Combat;
using Cosmimera.Core;
using Cosmimera.Core.Audio;
using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Cosmimera.Creatures;
using Cosmimera.Crafting;
using Cosmimera.Food;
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

        /// <summary>Captured (species id, vessel, cumulative XP = T(encounter level), niche id, habit, diel, look, affix) in capture order.</summary>
        /// <remarks>
        /// Pre: none. Post: non-null; exp &gt;= 0; diel null only when the form has no ecology; look null only without an
        ///       individual (a capture heals: only the cosmetic look is kept, planet-world.md#自然生物); affix null for
        ///       ordinary wilds, non-null for BOSSes and mythics. Side effects: none.
        /// </remarks>
        public readonly List<(string speciesId, VesselKind vessel, int exp, string nicheId, Habit habit, DielActivity? diel,
            IndividualLook? look, CreatureAffix affix)> Captured =
            new List<(string, VesselKind, int, string, Habit, DielActivity?, IndividualLook?, CreatureAffix)>();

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

        /// <summary>Eggs acquired from boss victories or quests during this run, placed into open hatchery slots on settlement (P4-05).</summary>
        /// <remarks>Pre: none. Post: non-null list. Side effects: none.</remarks>
        public readonly List<IncubatingEgg> AcquiredEggs = new List<IncubatingEgg>();

        /// <summary>Final crafting stock including departure items; null for legacy outcomes.</summary>
        /// <remarks>Pre: non-null entries valid. Post: replaces departure stock at settlement. Side effects: none.</remarks>
        public IReadOnlyList<CraftStack> CraftStock;

        /// <summary>Final persistent ingredient &amp; processed food pantry; null for legacy outcomes.</summary>
        /// <remarks>REQ: docs/design/cuisine.md (GD-05). Pre: non-null entries valid. Post: replaces lobby pantry at settlement. Side effects: none.</remarks>
        public IReadOnlyList<FoodStack> FoodPantry;

        /// <summary>Final persistent departure bento box (capped at MaxBentoCarryCount); null for legacy outcomes.</summary>
        /// <remarks>REQ: docs/design/cuisine.md (GD-05). Pre: non-null entries valid, total &lt;= MaxBentoCarryCount. Post: replaces lobby bento box at settlement. Side effects: none.</remarks>
        public IReadOnlyList<FoodStack> BentoBox;

        /// <summary>Final tagged copy looks matching <see cref="CraftStock"/>; null for legacy outcomes.</summary>
        /// <remarks>REQ: gear-looks.md#外觀與數值. Pre: consistent with CraftStock. Post: replaces lobby looks at settlement. Side effects: none.</remarks>
        public IReadOnlyList<ItemLookList> CraftLooks;

        /// <summary>Final equipped items (preserving field enchants); null for legacy outcomes.</summary>
        /// <remarks>REQ: crafting.md#製造擴充 (D0-U4). Pre: valid EquippedItem entries. Post: replaces lobby equipment at settlement. Side effects: none.</remarks>
        public IReadOnlyList<EquippedItem> Equipment;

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

        /// <summary>Optional evolution-material offering chosen for <see cref="PendingStarRiftLaunch"/> (GD-06).</summary>
        /// <remarks>Pre: none. Post: StarRiftOffering.Free for free base entry. Side effects: none.</remarks>
        public StarRiftOffering PendingStarRiftOffering;

        /// <summary>Main-world Star Rift refresh epoch active when this session ended.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int NewRiftRefreshEpoch;

        /// <summary>Pending request to establish a Homestead planet from a captured BOSS upon settlement.</summary>
        /// <remarks>REQ: docs/design/lobby-meta.md#星球家園系統. Pre: none. Post: immutable record. Side effects: none.</remarks>
        public sealed class HomesteadClaimRequest
        {
            public HomesteadClaimRequest(
                ulong planetSeed,
                string planetTypeId,
                PlanetSize planetSize,
                CreatureStage bossStage,
                Element mainElement,
                string displayName,
                int capturedBossIndex,
                int liberateHomesteadId = 0)
            {
                PlanetSeed = planetSeed;
                PlanetTypeId = planetTypeId;
                PlanetSize = planetSize;
                BossStage = bossStage;
                MainElement = mainElement;
                DisplayName = displayName;
                CapturedBossIndex = capturedBossIndex;
                LiberateHomesteadId = liberateHomesteadId;
            }

            public ulong PlanetSeed { get; }
            public string PlanetTypeId { get; }
            public PlanetSize PlanetSize { get; }
            public CreatureStage BossStage { get; }
            public Element MainElement { get; }
            public string DisplayName { get; }
            public int CapturedBossIndex { get; }
            public int LiberateHomesteadId { get; }
        }

        /// <summary>Optional Homestead establishment request chosen after capturing a random-planet BOSS in NG+.</summary>
        /// <remarks>Pre: none. Post: null unless player chose to claim this planet. Side effects: none.</remarks>
        public HomesteadClaimRequest PendingHomesteadClaim;

        /// <summary>Optional Homestead id (> 0) chosen from the Safe-Zone Star Portal to visit immediately after settlement.</summary>
        /// <remarks>Pre: none. Post: 0 unless departing to a Homestead planet. Side effects: none.</remarks>
        public int PendingHomesteadVisitId;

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

        /// <summary>Optional character model registry for main-story NPC bodies; null uses fixed-seed procedural humans.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public CharacterModelTable CharacterModels;

        /// <summary>Optional 2D concept portrait table for HUD team slots; null omits portraits.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public ConceptPortraitTable Portraits;

        /// <summary>Optional imported creature GLB lookup table; null falls back to procedural creature views.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public CreatureModelTable CreatureModels;

        /// <summary>Optional 131-line creature animation &amp; grip-mode alignment table (P5-13).</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public CreatureAnimTable CreatureAnims;

        /// <summary>Optional imported move VFX FBX lookup table; null falls back to procedural cast pulses.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public MoveVfxTable MoveVfx;

        /// <summary>Optional on-demand AssetBundle streaming loader for full-catalog creature GLBs and move VFX (P7-08).</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public OnDemandAssetLoader StreamingLoader;

        /// <summary>Optional Black Hole Party &amp; amateur trainer presentation table (P5-12).</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public VillainPresentationTable VillainPresentation;

        /// <summary>Optional SFX and ambient audio table (P7-03); null falls back to procedural placeholder clips.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public SfxTable SfxTable;

        /// <summary>Optional egg catalog for hatchery draws and boss egg drops (P4-05); null falls back to default table.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public EggCatalog EggCatalog;

        /// <summary>Optional imported WorldProps GLB override provider (P1-16); null uses procedural meshes.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public IAssetMeshProvider AssetOverrides;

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

        /// <summary>Departure persistent ingredient &amp; processed food pantry; null or empty means none.</summary>
        /// <remarks>REQ: docs/design/cuisine.md (GD-05). Pre: valid stacks. Post: never mutated by the run. Side effects: none.</remarks>
        public IReadOnlyList<FoodStack> FoodPantry;

        /// <summary>Departure persistent bento box servings; null or empty means none.</summary>
        /// <remarks>REQ: docs/design/cuisine.md (GD-05). Pre: valid stacks. Post: never mutated by the run. Side effects: none.</remarks>
        public IReadOnlyList<FoodStack> BentoBox;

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

        /// <summary>Explicit habitat requirements of targeted quest spawns, keyed by plan spawn index.</summary>
        /// <remarks>Pre: null or valid targeted spawn indices. Post: unchanged during play. Side effects: none.</remarks>
        public IReadOnlyDictionary<int, QuestRequirement> QuestSiteRequirements;

        /// <summary>True when the beginner quest is already completed in the player's save (allows cross-body Migratory Return).</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public bool TutorialDone;

        /// <summary>True when this session is the fixed single-player lobby planet (R = 2560 m, 9 connected towns, all 24 landforms, all 10 dungeon masters).</summary>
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

        /// <summary>Optional evolution-material offering active for a Star Rift run (GD-06).</summary>
        /// <remarks>Pre: none. Post: StarRiftOffering.Free for base free runs. Side effects: none.</remarks>
        public StarRiftOffering RiftOffering;

        /// <summary>Persistent Homestead id (> 0) when visiting a claimed NG+ Homestead planet.</summary>
        /// <remarks>REQ: docs/design/lobby-meta.md#星球家園系統. Pre: &gt;= 0. Post: IsHomesteadPlanet iff &gt; 0. Side effects: none.</remarks>
        public int HomesteadId;

        /// <summary>True when this session is visiting a claimed NG+ Homestead planet.</summary>
        /// <remarks>Pre: none. Post: HomesteadId &gt; 0. Side effects: none.</remarks>
        public bool IsHomesteadPlanet => HomesteadId > 0;

        /// <summary>Optional test-only HomesteadPlanet snapshot used when Services is null in isolated PlayMode tests.</summary>
        internal HomesteadPlanet HomesteadOverrideForTests;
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
            private PlanetWalls _maze;

            public PlanetWalls Maze
            {
                get => _maze;
                set
                {
                    if (_maze != value)
                    {
                        _maze = value;
                        Array.Clear(_altCache, 0, _altCache.Length);
                    }
                }
            }

            private struct AltitudeCacheEntry
            {
                public float3 Direction;
                public float Altitude;
                public bool Valid;
            }

            private readonly AltitudeCacheEntry[] _altCache = new AltitudeCacheEntry[512];

            private static int AltCacheSlot(float3 dir)
            {
                int3 c = (int3)math.floor(dir * 512f);
                unchecked
                {
                    int h = (c.x * 73856093) ^ (c.y * 19349663) ^ (c.z * 83492791);
                    return h & 511;
                }
            }

            public bool TryGetCachedDryAltitude(float3 direction, float minDryAltM)
            {
                if (Interior != null)
                {
                    return false;
                }

                float3 dir = math.normalize(direction);
                AltitudeCacheEntry e = _altCache[AltCacheSlot(dir)];
                return e.Valid && math.distancesq(e.Direction, dir) <= 1e-10f && e.Altitude >= minDryAltM;
            }

            public RoomDungeonGeometry MazeArea { get; set; }
            internal float3? ClosedPassage;
            internal float PassageRadius;

            // Arena seal of the maze plaza (guard elite) and its outer door (until the master is talked to).
            public bool MazeSealed { get; set; } = true;

            public bool MazeOuterSealed { get; set; } = true;

            public float MazeOuterSealM { get; set; }

            // Capsule height is 1.8 m, so keeping feet 2 m below WallHeightM keeps the character's head below the wall ridge.
            private const float DungeonCeilingMarginM = 2f;

            // Same function the terrain mesh evaluates, so creatures stand on the rendered ground.
            public float GroundAltitude(float3 direction)
            {
                if (Interior != null)
                {
                    return Interior.View.Height(math.normalize(direction));
                }

                float3 dir = math.normalize(direction);
                float alt = (_templates != null ? _templates.Sample(_height, direction) : _height.Sample(direction)) +
                    (_walls != null ? _walls.View.Height(dir) : 0f) +
                    (_maze != null ? _maze.View.Height(dir) : 0f);
                _altCache[AltCacheSlot(dir)] = new AltitudeCacheEntry { Direction = dir, Altitude = alt, Valid = true };
                return alt;
            }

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
                Interior != null ? (ClosedPassage.HasValue && math.distance(direction, ClosedPassage.Value) * _radius <= PassageRadius + clearanceM) ||
                                   Interior.View.IsBlocked(math.normalize(direction), clearanceM / _radius, InteriorSealed) ||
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
                (ClosedPassage.HasValue && math.distance(dir, ClosedPassage.Value) * _radius <= PassageRadius + clearanceM) ||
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
            public PlanetSize BossTierSize;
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

#if UNITY_EDITOR || UNITY_INCLUDE_TESTS || COSMI_PERF
        private bool _forcedIndoorForTests;
#endif
        private bool IsInsideAnyInterior => TrialInside || TunnelInside || SingularityDomeInside || StrongholdInside
#if UNITY_EDITOR || UNITY_INCLUDE_TESTS || COSMI_PERF
            || _forcedIndoorForTests
#endif
            ;

        internal float SilentCanopyTargetForTests => _atmosphere != null ? _atmosphere.SilentCanopyTarget : 0f;
        internal float SilentCanopyStrengthForTests => _atmosphere != null ? _atmosphere.SilentCanopyStrength : 0f;

        private void SyncSilentCanopyState(bool immediate)
        {
            if (_atmosphere == null || _setup == null)
            {
                return;
            }

            bool isCradle = _setup.PlanetType != null &&
                            string.Equals(_setup.PlanetType.Id, SilentCanopyRules.CradlePlanetTypeId, StringComparison.Ordinal);
            bool active = SilentCanopyRules.IsCanopyActive(
                _setup.IsLobbyPlanet,
                _setup.PlanetType?.Id,
                _setup.IsHomesteadPlanet,
                BuildStorySnapshot());
            float target = SilentCanopyRules.EvaluateTargetStrength(active, IsInsideAnyInterior);
            _atmosphere.SetSilentCanopy(target > 0f, isCradle, immediate);
        }

        private SeasonEcologyProfile _seasonEcology;
        internal SeasonEcologyProfile ActiveSeasonEcologyForTests => _seasonEcology;

        private bool IsStarRiftRun => _setup != null && !_setup.IsLobbyPlanet && !IsOverworldCradle &&
                                      !_setup.IsBeginnerQuest && !_setup.IsHomesteadPlanet;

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
        private InputAction _selectThirdAction;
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
        private InputAction _quickSummonAction;
        private InputAction _quickUseAction;
        private InputAction _cycleItemPrevAction;
        private float _recallHoldSeconds;
        private bool _rollRequested;
        private long _lastRollAtMs = -1_000_000;
        private bool _overloadRequested;
        private int _pendingCastSlot = -1;
        private int _pendingCastTargetId = CombatAi.NoTarget;
        private bool _pendingCastPlusMove;
        private bool _plusMoveArmed;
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
        private WeatherService _roomWeather;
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
        private LayoutClearance _clearance;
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
        private GrassField _grassField;
        private float _grassMeadowStrength;
        private Color[] _grassBlooms;
        private readonly List<GrassField.GrassBender> _bendersBuffer = new List<GrassField.GrassBender>(8);
        private float3 _lastStepPos = new float3(float.NaN);
        private float _stepAccumM;
        private ObjectPhysics _objectPhysics;
        private EnvMaterials _envMaterials;
        private PlayerVitals _vitals;
        private TeamState _team;
        private Shader _toonShader;
        private Shader _sceneryShader;
        private PreviewThumbnailStudio _localThumbnails;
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
#if UNITY_EDITOR || UNITY_INCLUDE_TESTS || COSMI_PERF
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
        private int _lastVegetationDeferral = -2;
        private static readonly Unity.Profiling.ProfilerMarker SimulationMarker = new("RunSession.Simulation");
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
        private InputAction _plusMoveAction;
        private InputAction _combatCaptureAction;
        private ChemistryView _chemistryView;
        private AilmentVfxView _ailmentVfxView;
        private ObjectReactionView _objectReactionView;
        private GliderView _gliderView;
        private long _lastUpdraftLaunchMs = -1_000_000;
        private Vector3 _playerWindWorld;
        private float3 _playerDownwind;
        private float _playerWindSpeed01;
        private bool _playerInUpdraft;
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
        internal enum QuickDockTrack
        {
            Creature = 0,
            Vessel = 1,
            Tool = 2,
        }

        private AiCommand _command = new AiCommand(AiCommandKind.Free, CombatAi.NoTarget);
        private VesselKind _vessel = VesselKind.TalismanCard;
        private QuickDockTrack _dockTrack = QuickDockTrack.Vessel;
        private int _dockCreatureIdx;
        private int _dockToolIdx;
        private bool _dockAutoFocusedCapture;
        private long _perfectBlockFlashUntilMs = -1_000_000;
        private bool _proHudMode;
        private int _region = -1;
        private bool _started;
        private Season? _planetSeason;

        /// <summary>Active season of this planet, or null on non-seasonal planets (lava/ice_crystal/metal; P3-26).</summary>
        /// <remarks>Pre: none. Post: deterministic from seed and planet type. Side effects: none.</remarks>
        public Season? PlanetSeason => _planetSeason;

        private bool _ended;
        private long _bossDownAtMs = -1;
        private long _abandonArmedUntilMs = -1;
        private string _toast = string.Empty;
        private long _toastUntilMs;
        private ConceptPortraitTable _portraits;
        private Material _terrainMaterial;
        private Material _playerMaterial;

#if UNITY_EDITOR || UNITY_INCLUDE_TESTS || COSMI_PERF
        internal bool StartedForTests => _started;

        internal VesselKind VesselForTests => _vessel;

        internal QuickDockTrack DockTrackForTests => _dockTrack;

        internal void SetProHudForTests(bool enabled)
        {
            _proHudMode = enabled;
            _hud?.SetProHud(enabled);
        }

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

#if UNITY_EDITOR || UNITY_INCLUDE_TESTS || COSMI_PERF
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
            _sceneryShader = scenery?.Props;
            _progression = setup.Progression;
            _seasonEcology = SeasonEcologyRuntime.ResolveProfile(setup.Season, setup.Seed, setup.PlanetType?.Id);
            _drops = setup.Materials;
            _wildPool = wildPool;
            _partyExp = setup.PartyExp.ToArray();
            _playerExp = setup.PlayerExp;
            _balance = balance;
            _actions = actions;
            _runInput = runMap.Clone();
            _selectFirstAction = _runInput.FindAction("SelectFirst", true);
            _selectSecondAction = _runInput.FindAction("SelectSecond", true);
            _selectThirdAction = _runInput.FindAction("SelectThird", throwIfNotFound: false);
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
            _quickSummonAction = _runInput.FindAction("QuickSummon", throwIfNotFound: false);
            _quickUseAction = _runInput.FindAction("QuickUse", throwIfNotFound: false);
            _cycleItemPrevAction = _runInput.FindAction("CycleItemPrev", throwIfNotFound: false);
            _feedback = new CombatFeedback(gameObject, setup.MoveVfx, setup.SfxTable, AudioMixerPipeline.Instance, setup.StreamingLoader);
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
            _plusMoveAction = _combatInput.FindAction("PlusMove", throwIfNotFound: false);
            _combatCaptureAction = _combatInput.FindAction("CombatCapture", throwIfNotFound: false);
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
                    setup.Dungeon ? DungeonPlanner.SpawnBorderClearanceRad(config) : 0f, _seasonEcology?.Season);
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
            SyncDiscoveredSettlementsFromSave();
            SyncVisitedMotherSettlementsFromSave();
            // 1.5 m keeps tree crowns and rocks off the road edge and out of doorways (scatter only; creature collision
            // passes its own body radius to IsInsideBuilding).
            var clearance = new LayoutClearance(config, _layout, 1.5f);
            _clearance = clearance;
            // REQ: creature-ecology.md — niche, habit, wander means and out-of-settlement relocation per spawn.
            _habitatAt = TemplatePlanner.HabitatAt(templates, setup.PlanetType.Id);
            var resourcesAt = TemplatePlanner.ResourcesAt(templates, setup.Seed, setup.PlanetType.Id, _habitatAt);
            _plan = RunEcology.Apply(_plan, wildPool, config.Radius, _habitatAt, isLand, clearance.IsInsideSettlement,
                setup.QuestSiteRequirements, resourcesAt);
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
            RunLayout weatherLayout = _layout;
            float weatherRadius = config.Radius;
            // REQ: weather.md#屬性 (P3-34) — RadDust can form around future-era inhabited settlements.
            bool isFutureEraPlanet = !setup.IsLobbyPlanet && !setup.IsBeginnerQuest &&
                ArchitectureMeshes.PlanetStyleFor(setup.PlanetType.Id, setup.Seed).Era == ArchEra.Future;
            System.Func<float3, bool> futureVicinity = isFutureEraPlanet && clearance != null
                ? (System.Func<float3, bool>)(d => clearance.IsInsideSettlement(d, 35f))
                : null;
            _weather = new WeatherService(setup.Seed, config.Radius, setup.PlanetType.Id, weatherSeason,
                d => RunPlanner.RegionAt(weatherPlan, d), r => weatherPlan.Regions[r].Center, d => _terrainAt(d).Id,
                _weatherControl, futureVicinity,
                d => (_mazeGeometry?.Dungeon.TerrainId == "volcano" && _mazeGeometry.Contains(d)) ||
                     (templates != null && TemplatePlanner.HasNearbyVolcanicAshSource(templates, d, config.Radius)),
                resourcesAt);
            // Rule layer (destructibles.md#實作分層): creatures are blocked by and moves hit the same items ScatterField draws,
            // whether or not anything is drawn.
            // REQ: planet-world.md#奇觀地標 — wonders go on land that no wall band owns; scatter then keeps the same
            // 1.5 m off their footprints as it does off buildings.
            LandmarkLayout landmarks = setup.IsLobbyPlanet
                ? LobbyPlanetPlanner.BuildLandmarks(config, _plan, _layout,
                    d => (isLand != null ? isLand(d) : surface.GroundAltitude(d) >= LobbyPlanetPlanner.MinDryAltitudeM) &&
                         surface.IsOffWalls(d))
                : LandmarkPlanner.Generate(config, _plan, _layout,
#if UNITY_EDITOR || UNITY_INCLUDE_TESTS || COSMI_PERF
                    // The isolated surface-maze fixture has no ocean. Negative altitude is traversable there.
                    DryMazeFixtureForTests && !_hasOcean ? null :
#endif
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
            Func<int, PopulaceSettlementOverride?> populaceOverride = setup.IsLobbyPlanet
                ? idx =>
                {
                    if (idx < 0 || idx >= LobbyPlanet.SettlementCultures.Count) return null;
                    LobbySettlementCulture culture = LobbyPlanet.CultureForSettlement(idx);
                    PopulaceTemper ct = NpcMeshes.TemperFor(culture.PrimaryEra);
                    return new PopulaceSettlementOverride(ct.AgeShiftPermille, ct.HealthShiftPermille, culture.RaceShares);
                }
                : null;
            _populace = PopulacePlanner.Generate(config, _plan, _layout,
                NpcMeshes.TemperFor(ArchitectureMeshes.PlanetStyleFor(setup.PlanetType.Id, setup.Seed).WorldEra),
                standable, populaceOverride);
            surface.Populace = _populace;
            // REQ: everyday-objects.md#擺設點 (Q-A17) — props stand where people live, so they are planned from the
            // populace and residents walk round them; what fills a spot is limited to the delivered kits.
            ObjectKitTable kit = ObjectKitTable.Shared;
            // REQ: Q-A45 — a planet only reads the shared kit forms and its own region's; a previous planet's set is dropped.
            if (!setup.IsLobbyPlanet)
            {
                kit?.ReleaseSetsExcept(ArchitectureMeshes.PlanetStyleFor(setup.PlanetType.Id, setup.Seed).Region);
            }

            Func<int, (ArchPlanetStyle style, ArchMix mix)?> lobbyStyleOverride = setup.IsLobbyPlanet
                ? idx =>
                {
                    if (idx < 0 || idx >= _layout.Settlements.Count || idx >= LobbyPlanet.SettlementCultures.Count)
                    {
                        return null;
                    }

                    RunSettlement settlement = _layout.Settlements[idx];
                    string theme = _plan != null && settlement.Region < _plan.Regions.Count
                        ? _plan.Regions[settlement.Region].ThemeId
                        : null;
                    ArchitectureMeshes.LobbySettlementStyleFor(LobbyPlanet.CultureForSettlement(idx), settlement.Kind,
                        theme, out ArchPlanetStyle sStyle, out ArchMix sMix);
                    return (sStyle, sMix);
                }
                : null;
            RunProps props = PropPlanner.Generate(config, _layout, _populace, _plan.Seed,
                (site, stance) => SettlementProps.Stocked(site, stance, kit), standable);
            _populace.AttachProps(props);
            _placedProps = SettlementProps.Fill(props, _layout, _plan, setup.PlanetType.Id, setup.Seed, kit,
                lobbyStyleOverride);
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

            _surfaceFeatureLayout = !setup.IsBeginnerQuest && templates != null
                ? SurfaceFeaturePlanner.Plan(config, setup.Seed, setup.PlanetType.Id, templates, surface.GroundAltitude,
                    d => clearance.IsInsideSettlement(d, 2f) || clearance.IsOnRoad(d, 2f) || landmarks.IsBlocked(d, 2f),
                    geothermal: null, seaLevelM: PlanetLook.SeaLevelM, landingDirection: landingAt)
                : SurfaceFeatureLayout.Empty;

            ScatterPlanner scatter = templates != null
                ? new ScatterPlanner(config, setup.Seed, setup.PlanetType.Id, surface.GroundAltitude, isSea,
                    isOpenGround, TemplatePlanner.ScatterDensity(templates, terrainProfile.ScatterDensity),
                    TemplatePlanner.ScatterBiome(templates, setup.PlanetType.Id),
                    TemplatePlanner.ScatterGeologyAt(templates, geologies, baseGeology),
                    TemplatePlanner.SubstrateAt(templates, setup.Seed, setup.PlanetType.Id, config.Radius,
                        surface.GroundAltitude, geothermal: null, surfaceFeatures: _surfaceFeatureLayout),
                    d => TemplatePlanner.IsNearIceDomeCenter(templates, d), templates.View.RiverCoverage, groupWildTrees: true,
                    seaLevelM: PlanetLook.SeaLevelM)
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
            _viewFactory ??= (setup.CreatureModels != null || setup.StreamingLoader != null)
                ? (ICreatureViewFactory)new GlbCreatureViewFactory(
                    setup.CreatureModels,
                    new ProceduralCreatureViewFactory(toonShader),
                    toonShader,
                    setup.StreamingLoader,
                    setup.CreatureAnims)
                : new ProceduralCreatureViewFactory(toonShader);
            _gearMaterial ??= CreatureGearAttachments.CreateGearMaterial(scenery?.Props ?? Shader.Find("Cosmimera/ToonScenery"), toonShader);
            _handMaterial ??= CreatureGearAttachments.CreateHandMaterial(toonShader);
            float relief = height.MaxAbsHeight + config.Radius * PlanetTemplates.AmplitudeFractionOfRadius * 0.5f;
            // REQ: planet-world.md#季節 — one season per vegetated planet, from the seed, for the whole run.
            _planetSeason = setup.Season ?? Seasons.ForPlanet(setup.Seed, setup.PlanetType.Id);
            Season season = _planetSeason ?? Season.Summer;
            if (terrainShader != null)
            {
                _terrainMaterial = PlanetLook.TerrainMaterial(terrainShader, setup.PlanetType.Id, config, relief, season);
                ConfigureMazeFloor(_terrainMaterial);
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
            if (scenery != null)
            {
                _chemistryView = new ChemistryView(transform);
                _ailmentVfxView = new AilmentVfxView(transform);
                _objectReactionView = new ObjectReactionView(transform);
                if (_rig != null && _rig.Character != null)
                {
                    _gliderView = new GliderView(_rig.Character.transform);
                    SyncGliderCarrier();
                }
            }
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
                    _grassMeadowStrength = PlanetLook.Meadow(setup.PlanetType.Id, season, out _grassBlooms);
                    _grassField = gameObject.AddComponent<GrassField>();
                    _grassField.ViewCamera = _rig.Camera;
                    _grassField.ExcludeBarrenTemplates = templates != null;
                    _grassField.Configure(config, setup.Seed, surface.GroundAltitude, isTurf,
                        PlayerPosition,
                        PlanetLook.GrassMaterial(scenery.Grass, setup.PlanetType.Id, config, relief, GrassField.RadiusM, season),
                        grassDensity, relief * math.max(0.05f, snowLine - 0.08f), math.clamp(polarLat - 0.03f, 0.05f, 1f),
                        _grassMeadowStrength, _grassBlooms, d => _terrainAt(d).Id);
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
                    setup.PlanetType.Id, setup.Seed, _plan, d => _terrainAt(d).Id, lobbyStyleOverride,
                    setup.AssetOverrides);
                Shader fieldShader = scenery?.Props ?? Shader.Find("Cosmimera/ToonScenery");
                if (field != null && fieldShader != null)
                {
                    var fieldRoot = new GameObject("FieldSpecimens");
                    fieldRoot.transform.SetParent(transform, false);
                    _fieldView = fieldRoot.AddComponent<FieldSpecimenView>();
                    _fieldView.Configure(field, fieldShader, ObjectKitTable.Shared, setup.AssetOverrides, setup.PlanetType.Id);
                }
                BuildCropView(config, surface.GroundAltitude, fieldShader);
                var landmarkRoot = new GameObject("Landmarks");
                landmarkRoot.transform.SetParent(transform, false);
                _landmarkView = landmarkRoot.AddComponent<LandmarkView>();
                _landmarkView.Configure(config, landmarks, surface.GroundAltitude, toonShader, scenery?.Props,
                    setup.PlanetType.Id, setup.Seed, setup.AssetOverrides);
                var populaceRoot = new GameObject("Populace");
                populaceRoot.transform.SetParent(transform, false);
                _populaceView = populaceRoot.AddComponent<PopulaceView>();
                _populaceView.Configure(config, _populace, _layout, surface.GroundAltitude, toonShader, scenery?.Props,
                    setup.PlanetType.Id, setup.Seed, _plan, PlayerPosition, lobbyStyleOverride, setup.AssetOverrides);
                if (_placedProps.Count > 0 && fieldShader != null)
                {
                    var propRoot = new GameObject("SettlementProps");
                    propRoot.transform.SetParent(transform, false);
                    _propView = propRoot.AddComponent<SettlementPropView>();
                    _propView.Configure(config, _placedProps, surface.GroundAltitude, kit, fieldShader, setup.AssetOverrides, setup.PlanetType.Id);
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
                if (_grassField != null) _grassField.Scatter = _scatterField;
                _scatterField.Configure(config, scatter, setup.PlanetType.Id, PlayerPosition, toonShader,
                    objects != null ? objects.IsDestroyed : (System.Func<long, bool>)null, scenery?.Props, season,
                    key => MineralGems.ElementFor(_plan.Seed, key, _plan.Elements), setup.AssetOverrides);
                if (scenery?.Props != null)
                {
                    // REQ: vision.md#美術投資 第 5 項 (P1-15) — tree and rock silhouettes past the near field. Ends
                    // inside the linear fog so the outer edge fades instead of ending on a line.
                    if (templates != null && !setup.IsLobbyPlanet && !setup.IsBeginnerQuest)
                        PlaceFormations(config, templates, setup, scenery.Props, landingAt, clearance, isLand, isOpenGround);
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

            ConfigureRoadCampNpcs(config, isLand, surface.GroundAltitude, toonShader, scenery?.Props);
            ConfigureTunnels(config, isLand, _terrainMaterial, toonShader);
            ConfigureSingularityDome(config, isLand, _terrainMaterial, toonShader, scenery?.Props);
            ConfigureStoryStrongholds(config, isLand, _terrainMaterial, toonShader, scenery?.Props);
            if (setup.Services?.Settings != null)
            {
                ApplyPerformancePreset(setup.Services.Settings.PerformancePreset);
            }
            SyncSilentCanopyState(immediate: true);

            if (_rig != null && _rig.Character != null)
            {
                _rig.Character.SetTerrainModifiers(terrainProfile.MoveSpeedMultiplier,
                    terrainProfile.SprintSpeedMultiplier, terrainProfile.GroundAccelerationMultiplier);
            }

            _encounter = new Encounter(config, balance, surface, setup.Seed);
            _encounter.SetTerrainMoveSpeedMultiplier(d => _terrainAt(d).MoveSpeedMultiplier);
            _encounter.SetSettlementCheck(clearance.IsInsideSettlement);
            // REQ: settlement-structures.md#城牆 — the party's creatures come and go through the gates.
            var outdoorRoutes = new WallRoutes(config, _layout);
            _encounter.SetRouteWaypoint((from, to) =>
            {
                if (_trial == null || (!_trial.Inside && !_trial.Maze)) return outdoorRoutes.Via(from, to);
                var geometry = _trial.Geometry;
                int origin = geometry.RoomAt(from);
                int goal = geometry.RoomAt(to);
                if (origin < 0 || goal < 0) return _trial.Inside ? from : outdoorRoutes.Via(from, to);
                if (origin == goal) return to;
                return geometry.TryRoute(origin, goal, _trial.Maze ? _surface.MazeSealed : _trial.Progress.ArenaSealed,
                    null, out float3 waypoint,
                    doorBlocked: _encounter.HazardBlocksDoor)
                    ? waypoint : from;
            });
            _nearSettlement = d => clearance.IsInsideSettlement(d, DebrisSettlementMarginM);
            _encounter.SetWeatherProvider(WeatherAt);
            // REQ: weather.md#落雷 — region radius from the region count: a cap holding 1/N of the sphere has arc 2R/√N.
            _encounter.AttachLightning(setup.Seed, _weather.RegionAt, r => weatherPlan.Regions[r].Center,
                2f * config.Radius / math.sqrt(math.max(1, weatherPlan.Regions.Count)), StormAt);
            // REQ: destructibles.md#延燒 — spreading fire follows the rule-layer wind and is held back by rain and snow.
            _encounter.SetFireEnvironment(setup.Seed, FireWindAt, FireWetAt);
            // REQ: elemental-interactions.md#2 — rich weather-state, solar flare glare, vortex suction, and night stealth context.
            _encounter.SetWeatherInteractionContext(WeatherStateAt, SunDirectionAt, VorticesAt, IsNightAt);
            // REQ: planet-world.md#地震噴發 — same regions as the weather; cracks only open on volcanic ground.
            _encounter.AttachQuakes(setup.Seed, _weather.RegionAt, r => weatherPlan.Regions[r].Center,
                2f * config.Radius / math.sqrt(math.max(1, weatherPlan.Regions.Count)), setup.PlanetType.Id == "lava_planet", VolcanicAt);
            InitGeothermal(config, clearance, scenery != null);
            InitUnderwater(config, clearance, scenery != null);
            InitSurfaceFeatureView(config, surface.GroundAltitude, scenery != null);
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

                if ((_setup.IsLobbyPlanet || _setup.IsHomesteadPlanet) && spawn.Role == SpawnRole.Boss)
                {
                    // Mother Planet uses 4 tiered fixed wild BOSS lairs; Homestead planets already had their BOSS captured.
                    continue;
                }

                EncounterUnit u;
                if (spawn.Role == SpawnRole.Boss)
                {
                    PlanetSize size = IsOverworldCradle ? PlanetSize.Asteroid : CurrentPlanetSize();
                    int bossLevel = IsOverworldCradle ? LobbyPlanet.CradleWildBossLevel : level;
                    EnemyDeploymentLoadout bossLoadout = BuildEnemyLoadout(
                        def, (ulong)(s + 1) * 0x9E3779B97F4A7C15UL, size, ComputerAiTier.BossMythic);
                    u = _encounter.AddBoss(def, bossLoadout.PartnerMoves, bossLoadout.PartnerTraits, spawn.Direction, bossLevel, spawn.Individual);
                    ApplyEnemyLoadout(u, bossLoadout, isStoryBoss: false);
                    _bossUnitIds.Add(u.Id);
                    _wild[u.Id] = new WildInfo { Spawn = s, Level = bossLevel, IsBoss = true, BossGroupId = 0, BossTierSize = size };

                    // REQ: 行星/超巨星的BOSS戰是雙打，捕捉時只能2擇1.
                    if (!IsOverworldCradle && size >= PlanetSize.Planet && wildPool.Count > 0)
                    {
                        CreatureDef buddyDef = PickSecondBossDef(wildPool, def);
                        float3 buddyDir = BesidePlayer(spawn.Direction, 1);
                        WildIndividual buddyInd = WildIndividual.Draw(buddyDef, _habitatAt(buddyDir),
                            WildIndividual.KeyFor(setup.Seed, (ulong)(_plan.Spawns.Count + 1000)));
                        EnemyDeploymentLoadout buddyLoadout = BuildEnemyLoadout(
                            buddyDef, (ulong)(s + 2) * 0x9E3779B97F4A7C15UL, size, ComputerAiTier.BossMythic);
                        EncounterUnit u2 = _encounter.AddBossFollower(u.Id, buddyDef, buddyLoadout.PartnerMoves, buddyLoadout.PartnerTraits,
                            buddyDir, bossLevel, buddyInd, waveOrder: 0);
                        ApplyEnemyLoadout(u2, buddyLoadout, isStoryBoss: false);
                        _wild[u2.Id] = new WildInfo { Spawn = s, Level = bossLevel, IsBoss = true, BossGroupId = 0, BossTierSize = size };
                        _bossUnitIds.Add(u2.Id);
                        CreateView(u2, SpawnRole.Normal);
                    }
                    CreateView(u, spawn.Role);
                    continue;
                }
                else if (spawn.Role == SpawnRole.Elite && spawn.ConfrontationId < 0)
                {
                    u = _encounter.AddElite(def, null, spawn.Direction, level, spawn.Individual);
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
                    EnemyDeploymentLoadout loadout = BuildEnemyLoadout(
                        def, (ulong)(b + 1) * 0x9E3779B97F4A7C15UL, spec.TierSize, ComputerAiTier.BossMythic);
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
                        BossTierSize = spec.TierSize,
                    };
                    _bossUnitIds.Add(boss.Id);
                    CreateView(boss, SpawnRole.Boss);

                    if (spec.IsDoubleBattle && !string.IsNullOrEmpty(spec.BuddyCreatureId))
                    {
                        CreatureDef buddyDef = FindForm(wildPool, spec.BuddyCreatureId);
                        float3 buddyDir = BesidePlayer(spec.Direction, 1);
                        WildIndividual buddyInd = WildIndividual.Draw(buddyDef, _habitatAt(buddyDir),
                            WildIndividual.KeyFor(setup.Seed, (ulong)(_plan.Spawns.Count + 2000 + b * 2 + 1)));
                        EnemyDeploymentLoadout buddyLoadout = BuildEnemyLoadout(
                            buddyDef, (ulong)(b + 10) * 0x9E3779B97F4A7C15UL, spec.TierSize, ComputerAiTier.BossMythic);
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
                            BossTierSize = spec.TierSize,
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
                    EncounterUnit guard = _encounter.AddElite(guardDef, null, guardDir, guardLevel, guardEco);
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
                ConfigureCharacterFollowerFormation();
                ConfigureCharacterFollowerView(toonShader);
            }
            ConfigureJournal();
            ConfigureBeginnerQuest();
            ConfigureCradleLandmarks(config, isLand, toonShader, scenery?.Props);
            ConfigureBeginnerVillage(toonShader);
            ConfigureTrial(wildPool, terrainMaterial, toonShader, scenery?.Props);
            if (_trial?.Spec.Id is "space" or "temple" or "labyrinth" or "ice_cap" or "rainforest" or "volcano" || _lobbyTrials.Exists(trial => trial.Spec.Id is "space" or "temple" or "labyrinth"))
            {
                // The floor samples the room's climate without changing outdoor simulation or combat.
                _roomWeather = new WeatherService(setup.Seed, config.Radius, setup.PlanetType.Id, weatherSeason,
                    _weather.RegionAt, r => weatherPlan.Regions[r].Center, _ => _trial.Spec.Id, _weatherControl, futureVicinity);
            }

            ConfigureLobbyGatekeepers(toonShader);
            ConfigureMainWorldNpcs(toonShader);
            ConfigureStarRifts(toonShader);
            ConfigureHomestead(toonShader, scenery?.Props);
            if (_rig != null && _rig.Character != null)
            {
                _rig.Character.SetCeilingProvider(surface.CeilingAltitude);
            }

            UpdateEnvironment(PlayerPosition());
            CombatMonoWarmup.WarmOnce();
        }

        private void Update()
        {
            TickMultiplayerRoom();
            if (_ended || _rig == null)
            {
                return;
            }

            if (!_started)
            {
                if (_rig.TrySpawn(_actions))
                {
                    _started = true;
                    if (_setup.Services?.Settings != null)
                    {
                        ApplyUserSettings(_setup.Services.Settings);
                    }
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
            if (StepTrialTransit() || RecoverInteriorFall())
            {
                SyncViews();
                return;
            }
            if (ReadJournalInput()) return;
            ReadInput();
            StepHomestead(Time.deltaTime);
            TickLightning(Time.deltaTime);
            TickSea(Time.deltaTime);
            TickDive(Time.deltaTime);
            TickVegetationInteraction();
            _accumulator += Time.deltaTime * 1000f;
            // Let stationary and newly teleported players finish loading at full speed.
            // TrackWalk stores the previous tick's position. Never defer twice in a row.
            if (_accumulator >= TickMs && _hasWalkLast && Time.frameCount - _lastVegetationDeferral > 1)
            {
                float travelSq = math.distancesq(PlayerPosition(), _walkLast);
                if (travelSq > 0.1f * 0.1f && travelSq < 12f * 12f)
                {
                    _lastVegetationDeferral = Time.frameCount;
                    if (_grassField != null) _grassField.DeferBuildFrame = Time.frameCount;
                    if (_scatterField != null) _scatterField.DeferBuildFrame = Time.frameCount;
                }
            }
            int steps = 0;
            using (SimulationMarker.Auto())
            {
                while (_accumulator >= TickMs && steps++ < 5)
                {
                    _accumulator -= TickMs;
                    StepCombat();
                    if (_ended)
                    {
                        return;
                    }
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

            if (_chemistryView != null && _encounter != null)
            {
                _groundAltitudeAt ??= BoltGround;
                _chemistryView.Sync(_encounter.ActiveIceBridges, _encounter.ActiveUpdrafts,
                    _encounter.ActiveWaterPuddles, _encounter.ActiveSteamClouds,
                    _encounter.ActiveConductionArcs, _encounter.ActiveRefractionBeams,
                    _encounter.ActiveReactionBursts, _encounter.ActiveBattleRing,
                    _rig.Config, _groundAltitudeAt, _playerDownwind, _encounter.IsSolarFlareFlashing,
                    _nowMs, Time.deltaTime, _encounter.ActiveMud);
            }

            if (_ailmentVfxView != null && _encounter != null)
            {
                _ailmentVfxView.Sync(_encounter.Units, _rig.Config, _nowMs, Time.deltaTime);
            }

            if (_objectReactionView != null)
            {
                _objectReactionView.Update(_rig.Config, _nowMs, Time.deltaTime);
            }

            if (_gliderView != null && _rig != null && _rig.Character != null)
            {
                _gliderView.Sync(_rig.Character.IsGliding, _rig.Character.GlideBankAngleDeg,
                    _playerInUpdraft, _playerWindSpeed01, Time.deltaTime);
            }

            SyncViews();
            UpdateFleeingViews(Time.deltaTime);
            Vector3 playerWorld = PlayerPosition();
            StepNavigationBeacon(_rig.Config.ToDirection(playerWorld));
            if (_trial != null)
            {
                SyncTrialMaster();
            }

            TickMainWorldNpcAnimations(_serviceOverlayOpen ? Time.unscaledDeltaTime : Time.deltaTime, playerWorld);
            TickBeginnerNpcAnimations(_serviceOverlayOpen ? Time.unscaledDeltaTime : Time.deltaTime, playerWorld);
            _characterAnimDriver?.SetTalking(_serviceOverlayOpen || _nowMs < _dialogueUntilMs);
        }

        private void ConfigureCharacterFollowerFormation()
        {
            LobbySave save = _setup.Services?.Save;
            if (save == null || _team == null || _team.Pool.Count == 0)
            {
                return;
            }

            if (save.IsDoubleBattleUnlocked && save.ActiveFollower.HasFollower && _team.Pool.Count >= 2)
            {
                int primaryUnitId = _team.Pool[0];
                int followerUnitId = _team.Pool[1];
                if (save.ActiveFollower.LoadoutMode == FollowerLoadoutMode.Custom &&
                    save.ActiveFollower.CustomCreatureInstanceId > 0)
                {
                    // Prefer the player's explicitly assigned custom creature if it is in the battle pool.
                    for (int i = 0; i < _team.Pool.Count && i < save.Party.Count; i++)
                    {
                        if (save.Party[i] == save.ActiveFollower.CustomCreatureInstanceId && _team.Pool[i] != primaryUnitId)
                        {
                            followerUnitId = _team.Pool[i];
                            break;
                        }
                    }
                }

                _encounter.ConfigureCharacterFollower(
                    save.ActiveFollower.CharacterId,
                    save.ActiveFollower.LoadoutMode == FollowerLoadoutMode.Native,
                    _team.Pool,
                    primaryUnitId,
                    followerUnitId);
            }
            else if (!save.IsDoubleBattleUnlocked || !save.ActiveFollower.HasFollower)
            {
                _encounter.ConfigureSingleCharacterFormation(_team.Pool, _team.Pool[0]);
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
            int openingSlots = _encounter.HasCharacterFollower ? 2 : 1;
            for (int i = 0; i < _team.Pool.Count && _team.Active.Count < openingSlots; i++)
            {
                int id = _team.Pool[i];
                if (_encounter.Units[id].Combatant.IsFainted)
                {
                    continue;
                }
                if (_team.Summon(id, _nowMs) == TeamResult.Ok)
                {
                    _encounter.Field(id, BesidePlayer(player, _team.Active.Count), false, _nowMs);
                }
            }

            _mainId = _team.Active.Count > 0 ? _team.Active[0] : CombatAi.NoTarget;
            if (_mainId != CombatAi.NoTarget)
            {
                _characterAnimDriver?.TriggerSummon();
            }
            if (_setup.IsBeginnerQuest && _bqTracker != null && _bqTracker.Stage == BeginnerQuestStage.FriendBattleTutorial)
            {
                StartBeginnerFriendBattle(player);
            }
        }

        private void StepCombat()
        {
            _nowMs += TickMs;
            _worldObjects?.StepField(_nowMs);
            float3 player = PlayerPosition();
            _fieldView?.Sync(_nowMs, player, 180f);
            if (_fieldView != null && _rig.Character != null)
            {
                _fieldView.ResolveBodyOverlap(_rig.Character.transform, _rig.Character.GetComponent<Collider>());
            }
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
            StepTunnel();
            StepSingularityDome(player);
            StepStoryStrongholds(player);
            StepCradleLandmarks(player);
            StepLandmarks(player);
            StepRoadCampNpcs(TickMs / 1000f);
            if (_nowMs >= _nextAffixMs)
            {
                _nextAffixMs = _nowMs + AffixRefreshMs;
                ApplyAffixes(player);
            }

            // SOL P2-12 R3-01: XP earned out of combat (capture input, region step) must level up before a new battle
            // can start this tick; otherwise the growth would wait for that battle to end.
            ApplyLevelUps();
#if UNITY_EDITOR || UNITY_INCLUDE_TESTS || COSMI_PERF
            BeforeTickForTests?.Invoke();
#endif
            // REQ: combat.md (Q-C33) — Space / Gamepad West triggers player roll.
            if (_rollRequested)
            {
                _rollRequested = false;
                bool playerFrozen = _encounter.PlayerCombatant != null && _encounter.PlayerCombatant.Ailments.IsFrozen(_nowMs);
                int rollCdMod = math.clamp(_foodBuffs.GetRollCooldownModPercent(_nowMs) + _geothermalRollCdPercent + _winterSnowRollCdPercent, -100, 100);
                if (!playerFrozen && _vitals.TryRoll(_nowMs, _playerWeather, rollCdMod, _utilityModifiers.CanWeatherWard) == RollResult.Ok)
                {
                    _lastRollAtMs = _nowMs;
                    _encounter.NotifyPlayerRolled(_nowMs);
                    if (_rig != null && _rig.Character != null)
                    {
                        // REQ: combat.md#完美閃避 — player roll moves by player height (1.7 m) * distance_height_permille.
                        const float PlayerHeightM = 1.7f;
                        float rollDistM = PlayerHeightM * _balance.CreatureRoll.DistanceHeightPermille / 1000f;
                        if (_encounter.PlayerCombatant != null && _encounter.PlayerCombatant.Ailments.IsActive(Ailment.Weighted, _nowMs))
                        {
                            rollDistM *= 0.5f;
                        }

                        _rig.Character.StartRoll(rollDistM, _balance.CreatureRoll.DurationMs / 1000f);
                    }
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
                        _trainerView?.SetTrainerPose(trainerIdx, NpcPoseMode.Combat);
                        _trainerView?.TriggerTrainerAction(trainerIdx, NpcAction.Attack);
                        _trainerView?.SetTrainerLookTarget(trainerIdx, player);
                        string profName = _copy.Ui("ui.trainer.prof." + _trainers.Trainers[trainerIdx].ProfessionId);
                        Toast(_copy.Ui("ui.trainer.spotted").Replace("{trainer}", profName));
                    }
                    else if (pursuit == TrainerPursuitResult.Evaded && trainerIdx >= 0)
                    {
                        _trainerView?.SetTrainerPose(trainerIdx, NpcPoseMode.Idle);
                        _trainerView?.SetTrainerLookTarget(trainerIdx, null);
                        string profName = _copy.Ui("ui.trainer.prof." + _trainers.Trainers[trainerIdx].ProfessionId);
                        Toast(_copy.Ui("ui.trainer.evaded").Replace("{trainer}", profName));
                    }
                    else if (pursuit == TrainerPursuitResult.Engaged && trainerIdx >= 0)
                    {
                        StartWanderingTrainerBattle(trainerIdx);
                    }
                    else if (_trainers.PursuingTrainer >= 0)
                    {
                        _trainerView?.SetTrainerLookTarget(_trainers.PursuingTrainer, player);
                    }
                }
                else if (_trainers.PursuingTrainer >= 0)
                {
                    int cancelled = _trainers.PursuingTrainer;
                    _trainers.CancelPursuit();
                    if (_activeWanderingTrainerIndex != cancelled)
                    {
                        _trainerView?.SetTrainerPose(cancelled, NpcPoseMode.Idle);
                        _trainerView?.SetTrainerLookTarget(cancelled, null);
                    }
                }

                if (_activeWanderingTrainerIndex >= 0)
                {
                    _trainerView?.SetTrainerLookTarget(_activeWanderingTrainerIndex, player);
                }
            }
            _encounter.SetPlayerMoveSpeedMs(math.length(velocity - playerUp * math.dot(velocity, playerUp)));
            _encounter.PlayerAirborne = _rig != null && _rig.Character != null &&
                !_rig.Character.IsGrounded && !_rig.Character.IsInWater;
            _encounter.SetPlayerCrouching(_rig != null && _rig.Character != null && _rig.Character.IsCrouching);
            if (_rig != null && _rig.Character != null &&
                _rig.Character.TickStandUpAction(_nowMs, out PostureActionKind readyAction))
            {
                if (readyAction == PostureActionKind.Attack && _pendingCastSlot >= 0)
                {
                    int slot = _pendingCastSlot;
                    int targetId = _pendingCastTargetId;
                    bool plusMove = _pendingCastPlusMove;
                    _pendingCastSlot = -1;
                    _pendingCastPlusMove = false;
                    float3 fwd = (float3)_rig.Character.transform.forward;
                    _encounter.TryPlayerCast(slot, targetId, player, fwd, _nowMs, plusMove);
                }
                else if (readyAction == PostureActionKind.Capture && _pendingCaptureAfterStandUp)
                {
                    _pendingCaptureAfterStandUp = false;
                    TryCapture();
                }
            }

            int lift = UpdateSpaceMotion(playerUp);
            int updraft = InVacuum ? 0 : math.max(lift, _encounter.SampleUpdraftPermille(player, _nowMs));
            _playerInUpdraft = updraft > 0;
            if (_rig != null && _rig.Character != null)
            {
                float liftSpeed = 0f;
                if (updraft > 0)
                {
                    float groundAlt = _surface != null ? _surface.GroundAltitude(playerUp) : 0f;
                    if (_playerAltitudeM - groundAlt < 14f)
                    {
                        liftSpeed = 4.5f + 4.0f * (updraft / 1000f);
                    }

                    // Keep initial launch boost for ground-level entry into strong fire/tornado updrafts.
                    if (_rig.Character.IsGrounded && _nowMs - _lastUpdraftLaunchMs >= 350L && !InTutorialThermal(player))
                    {
                        _rig.Character.Launch(Vector3.zero, 6.2f);
                        _lastUpdraftLaunchMs = _nowMs;
                    }
                }

                _rig.Character.SetAirflow(InVacuum ? Vector3.zero : _playerWindWorld, liftSpeed);
                if (_encounter.ConsumePlayerTornadoLaunch(out float3 tornadoVel, out float tornadoUp) && !InVacuum)
                {
                    _rig.Character.Launch((Vector3)tornadoVel, tornadoUp);
                }
            }

            if (_rig != null && _rig.Character != null)
            {
                _encounter.SetPlayerForward((float3)_rig.Character.transform.forward);
                bool maze = _trial?.Maze == true;
                _encounter.SetHazardNavigation(TrialInside || maze ? _trial.Geometry : null,
                    maze ? _surface.MazeSealed : TrialInside && _trial.Progress.ArenaSealed, _rig.Character.WalkSpeedMps,
                    _setup.IsLobbyPlanet && _trial != null ? _trial.Spec.MinSize : CurrentPlanetSize());
                _encounter.SetLabyrinthLight(_utilityModifiers.CanIlluminate);
                WarnActiveRoom(player);
            }
            _encounter.Tick(_nowMs, TickMs, player, _command, _mainId);
            SyncActiveDungeonWarningToHost();
            SyncCoopDungeonBossAuthority();
            SyncMovingBarrier();
            // REQ: combat.md#格擋 (Q-A41) — a planted pavise (or frozen ailment synced from the selected creature) roots the character.
            bool rooted = _encounter.IsPlayerRooted || _encounter.IsDungeonRestrained ||
                (_encounter.PlayerCombatant != null && _encounter.PlayerCombatant.Ailments.IsFrozen(_nowMs));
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
            UpdateGeothermalModifiers(_rig.Config.ToDirection(player));
            DrawGeothermal(player);
            UpdateUnderwaterState(player);
            _landformFeatureView?.Sync(_rig.Config, player, _nowMs * 0.001f);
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
            IReadOnlyList<EncounterEvent> encounterEvents = _encounter.Events;
            for (int ei = 0; ei < encounterEvents.Count; ei++)
            {
                EncounterEvent ev = encounterEvents[ei];
                DispatchCombatFeedback(ev, player);
                if (ev.Kind == EncounterEventKind.Cast)
                {
                    if (ev.SourceId == Encounter.PlayerCharacterId)
                    {
                        bool isFieldDeploy = false;
                        if (_mainId >= 0 && _mainId < _encounter.Units.Count)
                        {
                            EncounterUnit activeSrc = _encounter.Units[_mainId];
                            if (ev.Slot >= 0 && ev.Slot < activeSrc.Moves.Count)
                            {
                                MoveDef castMove = activeSrc.MoveDefAt(ev.Slot);
                                isFieldDeploy = castMove.Shape == MoveShape.Field;
                                _outcome.Codex.Record(CodexEvent.SkillSeen, castMove.Id);
                            }
                        }
                        if (_characterAnimDriver != null)
                        {
                            _characterAnimDriver.SetWeaponAnimGroup((int)_encounter.LastPlayerCastAnimGroup);
                            if (isFieldDeploy)
                            {
                                _characterAnimDriver.TriggerFieldDeploy();
                            }
                            else if (_encounter.LastPlayerCastWasGuardAttack)
                            {
                                _characterAnimDriver.TriggerBlockAttack();
                            }
                            else
                            {
                                _characterAnimDriver.TriggerAttack();
                            }
                        }
                    }
                    else if (ev.SourceId >= 0 && ev.SourceId < _encounter.Units.Count)
                    {
                        EncounterUnit caster = _encounter.Units[ev.SourceId];
                        if (math.distancesq(caster.Position, player) <= Encounter.DisengageRadiusM * Encounter.DisengageRadiusM)
                            _outcome.Codex.Record(CodexEvent.SkillSeen, caster.Moves[ev.Slot].Id);
                        TriggerEnemyTrainerCastPose(ev.SourceId);
                    }
                }
                else if (ev.Kind == EncounterEventKind.Hit)
                {
                    if (ev.TargetId >= 0 && ev.TargetId < _encounter.Units.Count)
                    {
                        bool fromPlayerSide = ev.SourceId == Encounter.PlayerCharacterId ||
                            (ev.SourceId >= 0 && ev.SourceId < _encounter.Units.Count &&
                             _encounter.Units[ev.SourceId].Side == EncounterSide.Player);
                        if (fromPlayerSide)
                        {
                            EncounterUnit moveOwner = ev.SourceId == Encounter.PlayerCharacterId
                                ? (_mainId >= 0 && _mainId < _encounter.Units.Count ? _encounter.Units[_mainId] : null)
                                : _encounter.Units[ev.SourceId];
                            if (moveOwner != null && ev.Slot >= 0 && ev.Slot < moveOwner.Moves.Count)
                            {
                                Element moveEl = moveOwner.MoveDefAt(ev.Slot).Element;
                                _weaknessMemory.RecordElementHit(_encounter.Units[ev.TargetId].Def.Id, (int)moveEl);
                            }
                        }
                    }

                    if (ev.TargetId == Encounter.PlayerCharacterId && ev.Amount > 0)
                    {
                        _characterAnimDriver?.TriggerHitReact();
                    }
                    else if (ev.TargetId >= 0 && ev.TargetId < _encounter.Units.Count && _populaceView != null)
                    {
                        int nearRes = _populaceView.NearestResidentIndex(_encounter.Units[ev.TargetId].Position, 4f);
                        if (nearRes >= 0)
                        {
                            _populaceView.TriggerResidentAction(nearRes, NpcAction.HitReact);
                            _populace?.TriggerFlee(nearRes, _rig.Config.ToDirection(_encounter.Units[ev.TargetId].Position), _nowMs);
                        }
                    }
                }
                else if (ev.Kind == EncounterEventKind.GuardBroken && ev.TargetId == Encounter.PlayerCharacterId)
                {
                    _characterAnimDriver?.TriggerHitReact();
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
                    TriggerEnemyTrainerHitPose(ev.TargetId);
                    OnFaint(ev.TargetId);
                }
                else if (ev.Kind == EncounterEventKind.PlayerDowned)
                {
                    playerDowned = true;
                    _characterAnimDriver?.SetDowned(true);
                    _characterAnimDriver?.TriggerDefeated();
                }
            }

            FlushHitFeel();

#if UNITY_EDITOR || UNITY_INCLUDE_TESTS || COSMI_PERF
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

                if (_team != null && !_team.IsRetired(unitId))
                {
                    _team.Faint(unitId);
                }
                if (_unitSaveIds.TryGetValue(unitId, out int faintedSaveId))
                {
                    _carriedHpBySaveId[faintedSaveId] = 0;
                    _carriedMaxHpBySaveId[faintedSaveId] = u.Combatant.MaxHp;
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
                        TryAcquireBossEgg(w.BossGroupId);
                    }
                    TryDropEnemyEquipment(unitId);
                }

                IReadOnlyList<Element> dropElements = _plan.Elements.Elements;
                IReadOnlyList<int> dropPercents = _plan.Elements.Percents;
                int extraDropRolls = 0;
                if (IsStarRiftRun)
                {
                    StarRiftRewardRules.ResolveDirectedMaterialDrop(role, _setup.RiftOffering,
                        out bool isDirected, out Element dirElem, out extraDropRolls);
                    if (isDirected)
                    {
                        dropElements = new[] { dirElem };
                        dropPercents = new[] { 100 };
                    }
                }

                int dropBonus = _utilityModifiers.DropRateBonusPercent + _foodBuffs.GetDropRateBonusPercent(_nowMs);
                int pickupMul = math.max(1, _utilityModifiers.PickupMultiplier);
                bool droppedMaterial = false;
                for (int r = 0; r <= extraDropRolls; r++)
                {
                    if (_drops.TryRoll(role, dropElements, dropPercents, ref _materialRng,
                            dropBonus, pickupMul, out MaterialStack drop))
                    {
                        _outcome.Materials.Add(drop);
                        droppedMaterial = true;
                        if (dungeonFx)
                        {
                            _feedback.ShowLootSpray(u.Position, u.Forward, koUp, u.BodyRadiusM, 2 + drop.Qty,
                                new Color(1f, 0.8f, 0.32f));
                        }

                        if (r == 0)
                        {
                            string msg = _copy.Ui("ui.hud.material_drop").Replace("{material}", _copy.Material(drop.Key));
                            // One toast slot: keep the boss knock-out line visible instead of overwriting it.
                            Toast(role == SpawnRole.Boss ? _copy.Ui("ui.hud.knocked_out") + "  " + msg : msg);
                        }
                    }
                }

                if (IsStarRiftRun && (role == SpawnRole.Elite || role == SpawnRole.Boss))
                {
                    var enchantDrops = new List<StarRiftCraftDrop>(4);
                    StarRiftRewardRules.RollRiftEnchantMaterialDrops(CurrentPlanetSize(), role, _setup.RiftOffering,
                        ref _materialRng, enchantDrops);
                    for (int ed = 0; ed < enchantDrops.Count; ed++)
                    {
                        StarRiftCraftDrop item = enchantDrops[ed];
                        if (_craftInventory.TryExchange(Array.Empty<CraftStack>(), new[] { new CraftStack(item.ItemId, item.Quantity) }))
                        {
                            if (!droppedMaterial && ed == 0)
                            {
                                Toast($"星隙掉落附魔材：{_copy.Ui(item.ItemId)} ×{item.Quantity}");
                            }
                        }
                    }
                }

                // REQ: P3-07 — dungeon elites with affix_bounty grant an additional drop roll on KO.
                if (_trial != null && _trial.BountyUnits.Remove(unitId) &&
                    _drops.TryRoll(role, dropElements, dropPercents, ref _materialRng,
                        dropBonus, pickupMul, out MaterialStack bonusDrop))
                {
                    _outcome.Materials.Add(bonusDrop);
                    if (dungeonFx)
                    {
                        _feedback.ShowLootSpray(u.Position, u.Forward, koUp, u.BodyRadiusM, 2 + bonusDrop.Qty,
                            new Color(1f, 0.85f, 0.35f));
                    }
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
                        _trainerView?.SetTrainerLookTarget(wIdx, null);
                        if (won)
                        {
                            _characterAnimDriver?.TriggerVictory();
                            _trainerView?.SetTrainerPose(wIdx, NpcPoseMode.Defeated);
                            _trainerView?.TriggerTrainerAction(wIdx, NpcAction.Defeat);
                            _trainers.MarkDefeated(wIdx);
                            _outcome.GoldEarned += ShopAndRepairRules.TrainerVictoryGoldReward(trainerUnitCount);
                            RestoreTrialParty();
                            RefillField(PlayerPosition());
                            Toast(_copy.Ui("ui.trainer.victory").Replace("{trainer}", profName));
                            return;
                        }

                        _characterAnimDriver?.TriggerDefeated();
                        _trainerView?.SetTrainerPose(wIdx, NpcPoseMode.Idle);
                        _trainerView?.TriggerTrainerAction(wIdx, NpcAction.Victory);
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

            if (_setup.IsLobbyPlanet || IsOverworldCradle || _setup.IsHomesteadPlanet)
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
            if (_bossDownAtMs >= 0 && !_serviceOverlayOpen)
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

            // Reset chord-consumed state BEFORE reading any actions on the same frame LB is pressed.
            if (_commandModifierAction != null && _commandModifierAction.WasPressedThisFrame())
            {
                _commandChordConsumedWhileHeld = false;
            }

            if (_interactAction.WasPressedThisFrame())
            {
                OpenInteract();
            }

            TryClickBeginnerStarterInWorld();

            if (PressedWithoutCommand(_selectFirstAction))
            {
                if (_selectFirstAction.activeControl?.device is Gamepad)
                {
                    CycleDockTrack(-1);
                }
                else
                {
                    _dockTrack = QuickDockTrack.Creature;
                }
            }

            if (PressedWithoutCommand(_selectSecondAction))
            {
                if (_selectSecondAction.activeControl?.device is Gamepad)
                {
                    CycleDockTrack(1);
                }
                else
                {
                    _dockTrack = QuickDockTrack.Vessel;
                }
            }

            if (_selectThirdAction != null && PressedWithoutCommand(_selectThirdAction))
            {
                _dockTrack = QuickDockTrack.Tool;
            }

            if (_switchAction.WasPressedThisFrame())
            {
                if (_switchAction.activeControl?.device is Gamepad && _commandModifierAction != null && _commandModifierAction.IsPressed())
                {
                    _commandChordConsumedWhileHeld = true;
                }
                if (_encounter != null && _encounter.HasCharacterFollower)
                {
                    if (_encounter.TrySwitchLeadCharacter(_nowMs))
                    {
                        _mainId = _encounter.CurrentLeadUnitId;
                        _characterAnimDriver?.TriggerMoveSetSwitch();
                    }
                    else if (_encounter.LeadSwitchCooldownRemainingMs(_nowMs) > 0)
                    {
                        Toast(_copy.Ui("ui.hud.switch_cooldown"));
                    }
                }
                else
                {
                    SwitchMain();
                }
            }

            if (_focusAction.WasPressedThisFrame())
            {
                FocusNearest();
            }

            if (PressedWithoutCommand(_cycleTargetAction))
            {
                CycleTarget();
            }

            if (_freeAction.WasPressedThisFrame())
            {
                _command = new AiCommand(AiCommandKind.Free, CombatAi.NoTarget);
                _characterAnimDriver?.TriggerCommandAttack();
            }

            if (_followAction.WasPressedThisFrame())
            {
                _command = new AiCommand(AiCommandKind.Follow, CombatAi.NoTarget);
                _characterAnimDriver?.TriggerCommandPoint();
            }

            if (_retreatAction.WasPressedThisFrame())
            {
                _command = new AiCommand(AiCommandKind.Retreat, CombatAi.NoTarget);
                _characterAnimDriver?.TriggerCommandRecall();
            }

            if (PressedWithoutCommand(_cycleVesselAction))
            {
                if (_cycleVesselAction.activeControl?.device is Keyboard)
                {
                    _dockTrack = QuickDockTrack.Vessel;
                    _vessel = (VesselKind)(((int)_vessel + 1) % 3);
                    _craftedVessel = null;
                }
                else
                {
                    CycleActiveDockItem(1);
                }
            }

            if (_commandModifierAction != null && _commandModifierAction.IsPressed())
            {
                if ((_cycleTargetAction != null && _cycleTargetAction.WasPressedThisFrame()) ||
                    (_focusAction != null && _focusAction.WasPressedThisFrame()) ||
                    (_overloadAction != null && _overloadAction.WasPressedThisFrame()) ||
                    (_freeAction != null && _freeAction.WasPressedThisFrame()) ||
                    (_followAction != null && _followAction.WasPressedThisFrame()) ||
                    (_retreatAction != null && _retreatAction.WasPressedThisFrame()))
                {
                    _commandChordConsumedWhileHeld = true;
                }
            }

            if (_cycleItemPrevAction != null && !(_cycleItemPrevAction.activeControl?.device is Gamepad) &&
                _cycleItemPrevAction.WasPressedThisFrame())
            {
                CycleActiveDockItem(-1);
            }

            if (_commandModifierAction != null && _commandModifierAction.WasReleasedThisFrame())
            {
                if (!_commandChordConsumedWhileHeld && (_team == null || !_team.InCombat))
                {
                    CycleActiveDockItem(-1);
                }
                _commandChordConsumedWhileHeld = false;
            }

            if (_quickSummonAction != null && PressedWithoutCommand(_quickSummonAction))
            {
                ToggleExplorationFollowers();
            }

            if (_quickUseAction != null && PressedWithoutCommand(_quickUseAction))
            {
                TriggerExplorationQuickUse();
            }

            if (PressedWithoutCommand(_captureAction))
            {
                bool blockedByHud = _captureAction.activeControl?.device is Mouse &&
                    _hud != null && _hud.IsPointerOverInteractiveButton;
                if (!blockedByHud)
                {
                    if ((_team != null && _team.InCombat) || _dockTrack == QuickDockTrack.Vessel || FindCaptureTarget(CaptureReachM) >= 0)
                    {
                        TryCapture();
                    }
                    else if (_dockTrack == QuickDockTrack.Creature)
                    {
                        UseQuickDockCreature();
                    }
                    else
                    {
                        UseQuickDockTool();
                    }
                }
            }

            bool shiftTapRoll = _rig != null && _rig.Input != null && _rig.Input.ConsumeTapRoll();
            bool padRoll = _rollAction.WasPressedThisFrame() &&
                _rollAction.activeControl?.device is Gamepad && !_commandModifierAction.IsPressed();
            if (shiftTapRoll || padRoll)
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

        private void ToggleExplorationFollowers()
        {
            if (_team == null || _team.InCombat || _team.Pool.Count == 0)
            {
                return;
            }

            if (_team.Active.Count > 0)
            {
                for (int i = _team.Active.Count - 1; i >= 0; i--)
                {
                    _encounter.Unfield(_team.Active[i]);
                }

                _team.RecallAll(_nowMs);
                _mainId = CombatAi.NoTarget;
                _characterAnimDriver?.TriggerRecall();
                Toast("已收回隨行宙獸");
                return;
            }

            float3 player = PlayerPosition();
            for (int i = 0; i < _team.Pool.Count && _team.Active.Count < TeamState.MaxActive; i++)
            {
                int id = _team.Pool[i];
                if (_encounter.Units[id].Combatant.IsFainted || _team.IsRetired(id))
                {
                    continue;
                }

                if (_team.Summon(id, _nowMs) == TeamResult.Ok)
                {
                    _encounter.Field(id, BesidePlayer(player, _team.Active.Count), false, _nowMs);
                }
            }

            _mainId = _team.Active.Count > 0 ? _team.Active[0] : CombatAi.NoTarget;
            if (_mainId != CombatAi.NoTarget)
            {
                _characterAnimDriver?.TriggerSummon();
                Toast("已召喚隨行宙獸");
            }
        }

        private bool _commandChordConsumedWhileHeld;

        private bool PressedWithoutCommand(InputAction action) => action.WasPressedThisFrame() &&
            (!(action.activeControl?.device is Gamepad) || !_commandModifierAction.IsPressed());

        private void CycleDockTrack(int delta)
        {
            int next = ((int)_dockTrack + delta) % 3;
            if (next < 0) next += 3;
            _dockTrack = (QuickDockTrack)next;
        }

        private void CycleActiveDockItem(int delta)
        {
            switch (_dockTrack)
            {
                case QuickDockTrack.Vessel:
                    int nextVessel = ((int)_vessel + delta) % 3;
                    if (nextVessel < 0) nextVessel += 3;
                    _vessel = (VesselKind)nextVessel;
                    _craftedVessel = null;
                    break;
                case QuickDockTrack.Creature:
                    int poolCount = _team != null ? _team.Pool.Count : 0;
                    if (poolCount > 0)
                    {
                        _dockCreatureIdx = (_dockCreatureIdx + delta) % poolCount;
                        if (_dockCreatureIdx < 0) _dockCreatureIdx += poolCount;
                    }
                    break;
                case QuickDockTrack.Tool:
                    int toolCount = CountQuickDockTools();
                    if (toolCount > 0)
                    {
                        _dockToolIdx = (_dockToolIdx + delta) % toolCount;
                        if (_dockToolIdx < 0) _dockToolIdx += toolCount;
                    }
                    break;
            }
        }

        private void UseQuickDockCreature()
        {
            if (_team == null || _team.Pool.Count == 0)
            {
                Toast("隊伍無可用宙獸");
                return;
            }

            int idx = math.clamp(_dockCreatureIdx, 0, _team.Pool.Count - 1);
            int unitId = _team.Pool[idx];
            if (_encounter.Units[unitId].Combatant.IsFainted || _team.IsRetired(unitId))
            {
                Toast("該宙獸無法出戰");
                return;
            }

            if (In(_team.Active, unitId))
            {
                _mainId = unitId;
                UpdateDirectControlState();
                Toast("已設為主力：" + _copy.Name(_encounter.Units[unitId].Def.Id));
                return;
            }

            if (_team.Active.Count < TeamState.MaxActive)
            {
                if (_team.Summon(unitId, _nowMs) == TeamResult.Ok)
                {
                    _encounter.Field(unitId, BesidePlayer(PlayerPosition(), _team.Active.Count), false, _nowMs);
                    _mainId = unitId;
                    UpdateDirectControlState();
                    _characterAnimDriver?.TriggerSummon();
                    Toast("已召喚：" + _copy.Name(_encounter.Units[unitId].Def.Id));
                }
                else
                {
                    Toast(_copy.Ui("ui.hud.switch_cooldown"));
                }
                return;
            }

            if (_mainId != CombatAi.NoTarget)
            {
                TeamResult r = _team.Switch(_mainId, unitId, _nowMs);
                if (r == TeamResult.Ok)
                {
                    float3 at = _encounter.Units[_mainId].Position;
                    _encounter.Unfield(_mainId);
                    _encounter.Field(unitId, _rig.Config.ToDirection(at), true, _nowMs);
                    _mainId = unitId;
                    UpdateDirectControlState();
                    Toast("已切換：" + _copy.Name(_encounter.Units[unitId].Def.Id));
                }
                else if (r == TeamResult.SwitchOnCooldown)
                {
                    Toast(_copy.Ui("ui.hud.switch_cooldown"));
                }
            }
        }

        private static readonly FieldUtility[] s_quickToggleUtilities =
        {
            FieldUtility.Mount,
            FieldUtility.Fly,
            FieldUtility.Levitate,
            FieldUtility.Swim,
            FieldUtility.Dive,
            FieldUtility.PartyStealth,
        };

        private int CountQuickDockTools()
        {
            int count = 0;
            if (_foodCatalog != null && _foodInventory != null)
            {
                foreach (FoodItemSpec f in _foodCatalog.Foods)
                {
                    if (_foodInventory.CountFood(f.Id) > 0) count++;
                }
            }
            if (_utilities != null)
            {
                for (int i = 0; i < s_quickToggleUtilities.Length; i++)
                {
                    if (_utilities.Contains(s_quickToggleUtilities[i])) count++;
                }
            }
            return count;
        }

        private bool TryGetQuickDockTool(int index, out FoodItemSpec food, out FieldUtility utility)
        {
            food = null;
            utility = FieldUtility.None;
            int cursor = 0;
            if (_foodCatalog != null && _foodInventory != null)
            {
                foreach (FoodItemSpec f in _foodCatalog.Foods)
                {
                    if (_foodInventory.CountFood(f.Id) <= 0) continue;
                    if (cursor == index)
                    {
                        food = f;
                        return true;
                    }
                    cursor++;
                }
            }
            if (_utilities != null)
            {
                for (int i = 0; i < s_quickToggleUtilities.Length; i++)
                {
                    FieldUtility u = s_quickToggleUtilities[i];
                    if (!_utilities.Contains(u)) continue;
                    if (cursor == index)
                    {
                        utility = u;
                        return true;
                    }
                    cursor++;
                }
            }
            return false;
        }

        private void UseQuickDockTool()
        {
            int total = CountQuickDockTools();
            if (total == 0)
            {
                TriggerExplorationQuickUse();
                return;
            }
            int idx = math.clamp(_dockToolIdx, 0, total - 1);
            if (!TryGetQuickDockTool(idx, out FoodItemSpec food, out FieldUtility utility))
            {
                TriggerExplorationQuickUse();
                return;
            }
            if (food != null)
            {
                if (TryEatFoodQuick(food, out ConsumeRefusalReason reason, out ConsumeOutcome outcome, out _))
                {
                    Toast(_copy.Ui("ui.items.consumed")
                        .Replace("{player}", outcome.PlayerHpRestored.ToString())
                        .Replace("{creature}", outcome.CreatureHpRestored.ToString())
                        .Replace("{revived}", outcome.CreaturesRevived.ToString()));
                }
                else if (reason != ConsumeRefusalReason.None)
                {
                    Toast(_copy.Ui("consume." + reason));
                }
                return;
            }

            if (utility != FieldUtility.None)
            {
                bool wasEnabled = _enabledUtilities.Contains(utility);
                if (wasEnabled) _enabledUtilities.Remove(utility);
                else _enabledUtilities.Add(utility);
                ApplyUtilities();
                Toast((wasEnabled ? "已停用 " : "已啟用 ") + _copy.Ui("utility." + utility));
            }
        }

        private int ComputeCaptureChancePercent(int wildUnitId, int craftBonus, CraftCaptureSpec captureSpec)
        {
            WildInfo w = _wild[wildUnitId];
            EncounterUnit u = _encounter.Units[wildUnitId];
            SpawnRole role = RoleOf(w);
            int region = RegionOf(w);
            bool bounty = region >= 0 && region < _plan.Regions.Count && _plan.Regions[region].AffixId == "affix_bounty";
            int friendlyBonus = u.IsFriendlyAfterConfrontation
                ? _balance.CaptureFriendlyBonusPercent
                : 0;
            int bonusTotal = _utilityModifiers.CatchRateBonusPercent + _foodBuffs.GetCatchRateBonusPercent(_nowMs) + craftBonus + friendlyBonus;
            bool isKnockedOut = w.KnockedOutAtMs >= 0 || u.Combatant.IsFainted;

            bool inAdvancedTerrain = w.IsDungeonBoss || TrialInside;
            Element terrainElement = w.IsDungeonBoss
                ? w.DungeonElement
                : (TrialInside && _trial != null ? _trial.Spec.Element : Element.Metal);

            var stageCurve = new CaptureStageCurve(
                _balance.CaptureStageHigherBonusPercent,
                _balance.CaptureStageLowerPenaltyPercent);

            if (!isKnockedOut && !u.IsFriendlyAfterConfrontation)
            {
                CaptureTarget liveTarget = w.IsDungeonBoss
                    ? CaptureTarget.DungeonBoss(w.DungeonBossStage, w.DungeonElement)
                    : (role == SpawnRole.Boss ? CaptureTarget.PlanetBoss(w.BossTierSize) : CaptureTarget.Wild(u.Def.Stage));
                CaptureVesselSpec liveVessel = captureSpec != null && captureSpec.Mode == "advanced"
                    ? CaptureVesselSpec.Advanced(captureSpec.TerrainElement, captureSpec.BasePercent, captureSpec.AdvancedBonusPercent)
                    : captureSpec != null
                        ? CaptureVesselSpec.Basic(captureSpec.Tier, captureSpec.BasePercent)
                        : CaptureVesselSpec.Basic(u.Def.Stage, role == SpawnRole.Boss ? _balance.CaptureBossPercent : _balance.CaptureBasePercent);
                CaptureEnvironment env = new CaptureEnvironment(bounty, bonusTotal, inAdvancedTerrain, terrainElement);
                CaptureSituation situation = u.Engaged
                    ? CaptureSituation.InBattle
                    : (u.AlertState == AlertState.Suspicious ? CaptureSituation.StealthSuspicious : CaptureSituation.StealthUnaware);
                int hpPermille = (int)((long)u.Combatant.Hp * 1000L / math.max(1, u.Combatant.MaxHp));
                bool isBackstrike = u.AlertState != AlertState.Alerted && _rig != null &&
                    AlertRules.IsBackstrikeAngle(_rig.Config, u.Position, u.Forward, PlayerPosition(), _balance.StealthEncounter.BackstrikeHalfAngleDeg);
                var ctx = new LiveCaptureContext(situation, hpPermille, isBackstrike, HasAnyActiveAilment(u.Combatant, _nowMs),
                    u.IsStaggered(_nowMs), u.IsElite);
                return CaptureRules.LiveChancePercent(liveVessel, liveTarget, env, ctx, stageCurve);
            }

            if (w.IsDungeonBoss)
            {
                CaptureVesselSpec vesselSpec = captureSpec != null && captureSpec.Mode == "advanced"
                    ? CaptureVesselSpec.Advanced(captureSpec.TerrainElement, captureSpec.BasePercent, captureSpec.AdvancedBonusPercent)
                    : captureSpec != null
                        ? CaptureVesselSpec.Basic(captureSpec.Tier, captureSpec.BasePercent)
                        : CaptureVesselSpec.Basic(CreatureStage.Juvenile, _balance.CaptureBossPercent);
                return CaptureRules.ChancePercent(
                    vesselSpec,
                    CaptureTarget.DungeonBoss(w.DungeonBossStage, w.DungeonElement),
                    new CaptureEnvironment(bounty, bonusTotal, true, w.DungeonElement),
                    stageCurve);
            }

            if (captureSpec != null)
            {
                CaptureTarget koTarget = role == SpawnRole.Boss
                    ? CaptureTarget.PlanetBoss(w.BossTierSize)
                    : CaptureTarget.Wild(u.Def.Stage);
                CaptureVesselSpec koSpec = captureSpec.Mode == "advanced"
                    ? CaptureVesselSpec.Advanced(captureSpec.TerrainElement, captureSpec.BasePercent, captureSpec.AdvancedBonusPercent)
                    : CaptureVesselSpec.Basic(captureSpec.Tier, captureSpec.BasePercent);
                return CaptureRules.ChancePercent(koSpec, koTarget,
                    new CaptureEnvironment(bounty, bonusTotal, inAdvancedTerrain, terrainElement),
                    stageCurve);
            }

            return CaptureRules.ChancePercent(role == SpawnRole.Boss, bounty, _balance.CaptureBasePercent,
                _balance.CaptureBossPercent, bonusTotal);
        }

        private static bool HasAnyActiveAilment(Combatant combatant, long nowMs)
        {
            for (int a = 0; a < AilmentTuning.Count; a++)
            {
                if (combatant.Ailments.IsActive((Ailment)a, nowMs))
                {
                    return true;
                }
            }

            return false;
        }

        private int EstimateCaptureChancePercent(int wildUnitId)
        {
            if (!_wild.TryGetValue(wildUnitId, out WildInfo _)) return 0;
            int craftBonus = 0;
            CraftCaptureSpec captureSpec = null;
            if (_craftedVessel != null && _craftCatalog != null &&
                _craftCatalog.TryGetItem(_craftedVessel, out CraftItem craftedItem) &&
                craftedItem.Category == "capture" &&
                (craftedItem.Capture != null || _craftedVessel == CraftedVesselId(_vessel)))
            {
                craftBonus = craftedItem.CaptureBonusPercent;
                captureSpec = craftedItem.Capture;
            }

            return ComputeCaptureChancePercent(wildUnitId, craftBonus, captureSpec);
        }

        internal static InputActionMap RequireRunMap(InputActionAsset actions)
        {
            Core.Contracts.Contract.Requires(actions != null, "actions are required");
            InputActionMap map = actions.FindActionMap("DemoRun");
            Core.Contracts.Contract.Requires(map != null, "actions must contain the DemoRun map");
            foreach (string name in new[] { "SelectFirst", "SelectSecond", "SelectThird", "Switch", "Focus", "CycleTarget", "Free", "Follow",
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
                EnemyDeploymentLoadout loadout = BuildEnemyLoadout(
                    def, (ulong)(trainerIndex * 16 + m + 100), CurrentPlanetSize(), ComputerAiTier.GeneralPlayer);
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
            _trainerView?.SetTrainerPose(trainerIndex, NpcPoseMode.Combat);
            _trainerView?.TriggerTrainerAction(trainerIndex, NpcAction.Attack);
            _trainerView?.SetTrainerLookTarget(trainerIndex, player);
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

        private EnemyDeploymentLoadout BuildEnemyLoadout(CreatureDef def, ulong key, PlanetSize size, ComputerAiTier aiTier)
        {
            var relations = _setup.Database != null ? new GameDatabaseRelationGraph(_setup.Database) : null;
            Func<string, string, bool> areRelated = relations != null ? (a, b) => relations.AreRelated(a, b) : (Func<string, string, bool>)null;
            return EnemyLoadoutRules.Build(_setup.Seed ^ key, def, aiTier, size, _wildPool, _craftCatalog, areRelated,
                def.IsMythic, _balance.Grips);
        }

        private void ApplyEnemyLoadout(EncounterUnit unit, EnemyDeploymentLoadout loadout, bool isStoryBoss)
        {
            if (loadout.EquipmentEffects.Count > 0) unit.Combatant.Book.SetEquipmentEffects(loadout.EquipmentEffects);
            if (loadout.Weapons.HandCount > 0 || loadout.Weapons.HasShield) unit.Combatant.SetWeapons(loadout.Weapons);
            for (int i = 0; i < loadout.MasteryFloorElements.Count; i++)
            {
                unit.Combatant.SetElementMasteryFloor(loadout.MasteryFloorElements[i], true);
            }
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
            if (_rig != null && _rig.Character != null &&
                _rig.Character.PrepareActionFromCrouch(PostureActionKind.Capture, _nowMs))
            {
                _characterAnimDriver?.TriggerStandUp();
                _pendingCaptureAfterStandUp = true;
                return;
            }

            if (_lockedTarget >= 0 && _wild.TryGetValue(_lockedTarget, out WildInfo lockedWild) && !lockedWild.Gone)
            {
                EncounterUnit lockedUnit = _encounter.Units[_lockedTarget];
                if (math.distance(lockedUnit.Position, PlayerPosition()) <= CaptureReachM &&
                    (RoleOf(lockedWild) == SpawnRole.Boss || lockedUnit.Def.IsMythic) &&
                    (lockedWild.KnockedOutAtMs < 0 || (_team != null && _team.InCombat)))
                {
                    Toast("BOSS 與神獸僅能在擊倒並脫戰後收服");
                    return;
                }
            }

            int best = FindCaptureTarget(CaptureReachM);
            if (best < 0)
            {
                if (HasNearbyBossOrMythic(CaptureReachM))
                {
                    Toast("BOSS 與神獸僅能在擊倒並脫戰後收服");
                    return;
                }

                Toast(_copy.Ui("ui.hud.capture_no_target").Replace("{capture}", BindingLabel(_captureAction)));
                return;
            }

            WildInfo w = _wild[best];
            EncounterUnit u = _encounter.Units[best];
            SpawnRole role = RoleOf(w);
            bool knockedOut = w.KnockedOutAtMs >= 0 || u.Combatant.IsFainted;
            if ((role == SpawnRole.Boss || u.Def.IsMythic) && (!knockedOut || (_team != null && _team.InCombat)))
            {
                Toast("BOSS 與神獸僅能在擊倒並脫戰後收服");
                return;
            }

            bool doubleBoss = role == SpawnRole.Boss && IsDoubleBossGroup(w.BossGroupId);
            if (doubleBoss && _claimedBossGroups.Contains(w.BossGroupId))
            {
                Toast("雙打 BOSS 僅能 2 擇 1 收服");
                return;
            }

            string usedCraftedVessel = _craftedVessel;
            if (!TryConsumeCraftedVessel(out int craftBonus, out CraftCaptureSpec captureSpec))
            {
                Toast(_copy.Ui("craft.result.MissingMaterials"));
                return;
            }
            _characterAnimDriver?.SetVesselKind((int)_vessel);
            _characterAnimDriver?.TriggerThrowCapture();
            CreatureDef capturedDef = u.Def;
            string creatureId = capturedDef.Id;
            int chance = ComputeCaptureChancePercent(best, craftBonus, captureSpec);
            bool liveAttempt = !knockedOut && !u.IsFriendlyAfterConfrontation;
            if (!liveAttempt)
            {
                w.Gone = true; // one throw per knocked-out creature: a miss lets it escape (no re-roll farming)
                _encounter.Remove(best);
            }

            if (CaptureRules.Roll(chance, ref _captureRng))
            {
                if (liveAttempt)
                {
                    w.Gone = true;
                    _encounter.Remove(best);
                    if (_lockedTarget == best)
                    {
                        _lockedTarget = -1;
                    }
                }

                // A capture keeps its form, level and individual ecology (creature-ecology.md); it joins the reward roster only in the lobby.
                WildIndividual ind = u.Individual;
                CreatureAffix rolledAffix = null;
                if (capturedDef.IsMythic)
                {
                    ulong affixSeed = _setup.Seed
                        ^ ((ulong)(best + 1) * 0x9E3779B97F4A7C15UL)
                        ^ ((ulong)_outcome.Captured.Count * 0xBF58476D1CE4E5B9UL);
                    rolledAffix = CreatureAffixRules.RollForSpecies(capturedDef, CreatureAffixRules.MythicAffixTier, affixSeed);
                }
                else if (IsStarRiftRun)
                {
                    if (StarRiftRewardRules.TryRollRiftCaptureAffixTier(CurrentPlanetSize(), role, _setup.RiftOffering,
                            ref _captureRng, out int riftTier))
                    {
                        ulong affixSeed = _setup.Seed
                            ^ ((ulong)(best + 1) * 0x9E3779B97F4A7C15UL)
                            ^ ((ulong)_outcome.Captured.Count * 0xBF58476D1CE4E5B9UL);
                        rolledAffix = CreatureAffixRules.RollForSpecies(capturedDef, riftTier, affixSeed);
                    }
                }
                else if (role == SpawnRole.Boss)
                {
                    int affixTier = CreatureAffixRules.BossTierFor(w.BossTierSize);
                    ulong affixSeed = _setup.Seed
                        ^ ((ulong)(best + 1) * 0x9E3779B97F4A7C15UL)
                        ^ ((ulong)_outcome.Captured.Count * 0xBF58476D1CE4E5B9UL);
                    rolledAffix = CreatureAffixRules.RollForSpecies(capturedDef, affixTier, affixSeed);
                }
                int capturedIndex = _outcome.Captured.Count;
                _outcome.Captured.Add((creatureId, _vessel, _progression.XpThreshold(w.Level),
                    ind != null ? ind.Niche.Id : null, ind != null ? ind.Habit : Habit.Tolerant, ind?.Diel, ind?.Look, rolledAffix));
                EncyclopediaCatalog.RecordOwned(_outcome.Codex, capturedDef);
                HashSet<int> battle = w.AppearedAtKnockout ?? new HashSet<int>(_appeared);
                Reward(XpSource.Capture, w.Level, false, battle);
                _quest.OnCaptured();
                PayQuest(battle);
                // REQ: docs/design/beginner-quest.md — Stage 5 capture step requires a non-boss wild creature.
                if (role != SpawnRole.Boss)
                {
                    NotifyBeginnerWildCaptured();
                }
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
                Toast(rolledAffix != null && IsStarRiftRun && role != SpawnRole.Boss
                    ? $"{_copy.Ui("ui.hud.capture_success")} {_copy.Name(creatureId)}（{rolledAffix.Tier}★ 詞綴）"
                    : _copy.Ui("ui.hud.capture_success") + " " + _copy.Name(creatureId));
                if (role == SpawnRole.Boss &&
                    !_setup.IsLobbyPlanet &&
                    !IsOverworldCradle &&
                    !_setup.IsBeginnerQuest &&
                    !_setup.IsHomesteadPlanet &&
                    _setup.Services?.Save != null &&
                    _setup.Services.Save.NgPlusUnlocked &&
                    _setup.Services.Save.FindHomesteadByPlanet(_setup.Seed, _setup.PlanetType.Id) == null)
                {
                    OpenHomesteadClaimPrompt(capturedIndex, capturedDef, w);
                }
            }
            else if (liveAttempt)
            {
                // PLA break-out: creature alerts and enters battle rather than vanishing.
                _encounter.Provoke(best);
                _feedback?.ShowAlertCue(u.Position, _rig.Config.ToDirection(u.Position), u.BodyRadiusM, AlertState.Alerted);
                Toast(_copy.Name(creatureId) + " 掙脫了！");
                TrySalvageCraftedVessel(usedCraftedVessel);
            }
            else
            {
                StartFleeing(best);
                Toast(_copy.Ui("ui.hud.capture_fail"));
                TrySalvageCraftedVessel(usedCraftedVessel);
            }
        }

        private void TrySalvageCraftedVessel(string usedCraftedVessel)
        {
            if (string.IsNullOrEmpty(usedCraftedVessel) || !_utilityModifiers.HasVesselSalvage)
            {
                return;
            }

            int salvageChance = _utilityModifiers.VesselSalvageChancePercentValue > 0
                ? _utilityModifiers.VesselSalvageChancePercentValue
                : FieldUtilityRules.VesselSalvageChancePercent;
            if (_captureRng.NextInt(0, 100) < salvageChance &&
                _craftInventory.TryExchange(Array.Empty<CraftStack>(), new[] { new CraftStack(usedCraftedVessel, 1) }))
            {
                Toast($"【器皿餘韻】回收了 1 個 {_copy.Ui(usedCraftedVessel)}！");
            }
        }

        private bool HasNearbyBossOrMythic(float reach)
        {
            float3 player = PlayerPosition();
            foreach (KeyValuePair<int, WildInfo> kv in _wild)
            {
                if (kv.Value.Gone) continue;
                EncounterUnit u = _encounter.Units[kv.Key];
                if (!u.IsActive) continue;
                if ((RoleOf(kv.Value) == SpawnRole.Boss || u.Def.IsMythic) && math.distance(u.Position, player) <= reach)
                {
                    return true;
                }
            }

            return false;
        }

        private int FindCaptureTarget(float reach)
        {
            float3 player = PlayerPosition();
            int bestKnocked = -1;
            float bestKnockedDist = reach;
            int bestLive = -1;
            float bestLiveDist = reach;
            bool inCombat = _team != null && _team.InCombat;

            if (_lockedTarget >= 0 && _wild.TryGetValue(_lockedTarget, out WildInfo lw) && !lw.Gone)
            {
                EncounterUnit lu = _encounter.Units[_lockedTarget];
                bool lBoss = RoleOf(lw) == SpawnRole.Boss || lu.Def.IsMythic;
                bool lKnocked = lw.KnockedOutAtMs >= 0;
                bool lFriendly = lu.IsFriendlyAfterConfrontation && lu.IsActive;
                bool lLiveEligible = lu.IsActive && !lu.IsTrainerOwned && !lBoss;
                bool lPostBattleEligible = (lKnocked || lFriendly) && (!lBoss || !inCombat);
                if ((lPostBattleEligible || lLiveEligible) && math.distance(lu.Position, player) <= reach)
                {
                    return _lockedTarget;
                }
            }

            foreach (KeyValuePair<int, WildInfo> kv in _wild)
            {
                if (kv.Value.Gone)
                {
                    continue;
                }

                EncounterUnit u = _encounter.Units[kv.Key];
                bool isBoss = RoleOf(kv.Value) == SpawnRole.Boss || u.Def.IsMythic;
                bool friendly = u.IsFriendlyAfterConfrontation && u.IsActive;
                // REQ: combat.md#收服時機 (Q-C55 / PLA) — knocked-out wilds remain capturable until captured or region unload;
                // Wild and Elite also allow live stealth / mid-battle capture. BOSS/Mythic remain post-battle KO-only.
                bool knocked = kv.Value.KnockedOutAtMs >= 0;
                float d = math.distance(u.Position, player);
                if (knocked || friendly)
                {
                    if ((!isBoss || !inCombat) && d <= bestKnockedDist)
                    {
                        bestKnockedDist = d;
                        bestKnocked = kv.Key;
                    }
                }
                else if (u.IsActive && !u.IsTrainerOwned && !isBoss && d <= bestLiveDist)
                {
                    bestLiveDist = d;
                    bestLive = kv.Key;
                }
            }

            return bestKnocked >= 0 ? bestKnocked : bestLive;
        }

        private void ApplyAffixes(float3 player)
        {
            IReadOnlyList<EncounterUnit> units = _encounter.Units;
            for (int ui = 0; ui < units.Count; ui++)
            {
                EncounterUnit u = units[ui];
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
                    // FENCE: Friend welcome duels (#2/#4/#6/#8) stay gated in _discoveredSettlements so StepLobbyGatekeepers
                    // keeps firing; track visited Mother settlements separately to unlock early fast travel at #2 (GD-06).
                    bool gated = _setup.IsLobbyPlanet && i < LobbyPlanet.SettlementRoster.Count &&
                                 LobbyPlanet.GatekeeperForSettlement(i) != LobbyGatekeeper.None;
                    if (!gated && !_discoveredSettlements.Contains(i) && IsWithinSettlement(_layout.Settlements[i], player))
                    {
                        _discoveredSettlements.Add(i);
                        TryEmitCheckpoint(CurrentWorldKind == SaveWorldKind.RandomPlanet
                            ? SaveCheckpointKind.RandomVillage
                            : SaveCheckpointKind.OverworldAuto);
                    }

                    if (_setup.IsLobbyPlanet && i < LobbyPlanet.SettlementRoster.Count &&
                        LobbyPlanet.GatekeeperForSettlement(i) != LobbyGatekeeper.Rival &&
                        !_visitedMotherSettlements.Contains(i) &&
                        IsWithinSettlement(_layout.Settlements[i], player))
                    {
                        _visitedMotherSettlements.Add(i);
                        LobbySave save = _setup.Services?.Save;
                        if (save != null && !save.HasVisitedMotherSettlement(i))
                        {
                            LobbySave candidate = save.Clone();
                            candidate.RecordMotherSettlementVisited(i);
                            _setup.Services.CommitSave(candidate, out _);
                        }

                        if (i == 1)
                        {
                            Toast("抵達 2 號部落！已開放聚落間傳送（按 M 開啟球面星圖）。");
                        }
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
                if (previousRegion >= 0 && (_setup.IsLobbyPlanet || IsOverworldCradle))
                {
                    StepRoamingMythics();
                }
                // No battle produced this step: use the battle in progress, if any (Q-C31: same record as a battle).
                PayQuest(_team != null && _team.InCombat ? new HashSet<int>(_appeared) : new HashSet<int>());
                if (_plan != null && region >= 0 && region < _plan.Regions.Count)
                {
                    RunRegion nextRegion = _plan.Regions[region];
                    if (!BgmResolver.CanPartyEnterAdvancedTerrain(nextRegion.ThemeId, _utilities, out Element req))
                    {
                        FieldUtility reqImmunity = FieldUtilityRules.ImmunityForTerrain(req);
                        Toast($"需隊伍（含副手）持有【{_copy.Ui("utility." + reqImmunity)}】才能免疫此區域環境危害");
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

            if (AudioMixerPipeline.Instance != null && _rig != null && _rig.Character != null && _setup != null && _setup.Radius > 0f)
            {
                AudioMixerPipeline.Instance.SetSpatialContext(_rig.Character.transform, _setup.Radius);
            }

            int region = _region >= 0 ? _region : _plan.LandingRegion;
            if (region < 0 || region >= _plan.Regions.Count)
            {
                return;
            }

            bool isUnderwater = _encounter != null && _encounter.IsPlayerUnderwater;
            bool inCombat = _team != null && _team.InCombat;

            if (region == _plan.BossRegion && _bossDownAtMs < 0)
            {
                PlanetSize size = BossDraw.SizeFor(BossDraw.Stage(_plan.Seed, CreatureStage.Adult));
                string bossTrack = BgmResolver.ResolveBossBgm(size);
                var bossCtx = new AudioRoutingContext(AudioGameState.Boss, bossTrack, isUnderwaterOverride: isUnderwater);
                BgmPlayer.Instance.ApplyRouting(bossCtx);
                AudioMixerPipeline.Instance?.ApplyRoutingState(bossCtx);
                UpdateWeatherAmbient(region, isUnderwater);
                return;
            }

            RunRegion r = _plan.Regions[region];
            IReadOnlyList<string> tags = (_setup != null && _setup.PlanetType != null) ? _setup.PlanetType.TerrainTags : null;
            string track = BgmResolver.ResolveRegionBgm(r.ThemeId, tags);
            AudioGameState state = isUnderwater
                ? AudioGameState.Underwater
                : (inCombat ? AudioGameState.NormalCombat : AudioGameState.Exploration);
            var ctx = new AudioRoutingContext(state, track, isUnderwaterOverride: isUnderwater);
            BgmPlayer.Instance.ApplyRouting(ctx);
            AudioMixerPipeline.Instance?.ApplyRoutingState(ctx);
            UpdateWeatherAmbient(region, isUnderwater);
        }

        private void UpdateWeatherAmbient(int region, bool isUnderwater)
        {
            AudioMixerPipeline pipeline = AudioMixerPipeline.Instance;
            if (pipeline == null)
            {
                return;
            }

            if (isUnderwater)
            {
                pipeline.SetWeatherAmbient("amb_weather_underwater", 0.32f, 0.8f);
                return;
            }

            if (_weather != null)
            {
                WeatherKind wk = (WeatherKind)_weather.RegionAt(region);
                string ambId = wk switch
                {
                    WeatherKind.Thunderstorm => "amb_weather_thunderstorm",
                    WeatherKind.Gale => "amb_weather_gale",
                    WeatherKind.Blizzard => "amb_weather_gale",
                    WeatherKind.Rain => "amb_weather_ocean_waves",
                    _ => null,
                };
                pipeline.SetWeatherAmbient(ambId, 0.24f, 1.2f);
            }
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
            if (victory)
            {
                _characterAnimDriver?.TriggerVictory();
            }
            else if (!abandoned)
            {
                _characterAnimDriver?.TriggerDefeated();
            }
            CloseCreatureBox();
            CloseWorldMap();
            EndBeginnerVista();
            _outcome.PartyExp.AddRange(_partyExp);
            _outcome.PlayerExp = _playerExp;
            _outcome.Victory = victory;
            _outcome.Abandoned = abandoned;
            _outcome.NewRiftRefreshEpoch = _riftRefreshEpoch;
            _outcome.CraftStock = _craftInventory.Snapshot();
            _outcome.CraftLooks = _craftInventory.LookSnapshot();
            _outcome.FoodPantry = _foodInventory.SnapshotIngredients();
            _outcome.BentoBox = FoodPantryRules.TrimToBentoCap(_foodInventory.SnapshotFoods(), _foodCatalog);
            _outcome.Equipment = _runEquipment.Snapshot();
            _onEnd(_outcome);
        }

        private void TriggerEnemyTrainerCastPose(int unitId)
        {
            if (_activeWanderingTrainerIndex >= 0 && _activeTrainerUnitIds.Contains(unitId))
            {
                _trainerView?.TriggerTrainerAction(_activeWanderingTrainerIndex, NpcAction.Attack);
            }
            if (_activeGatekeeperSettlementIndex >= 0 && _activeTrainerUnitIds.Contains(unitId))
            {
                for (int i = 0; i < _lobbyGatekeepers.Count; i++)
                {
                    if (_lobbyGatekeepers[i].SettlementIndex == _activeGatekeeperSettlementIndex)
                    {
                        _lobbyGatekeepers[i].Stride?.TriggerAction(NpcAction.Attack);
                        break;
                    }
                }
            }
            if (_trial != null && _trial.TrainerId >= 0 && _trial.FinalUnits.Contains(unitId))
            {
                _trial.MasterStride?.TriggerAction(NpcAction.Attack);
            }
        }

        private void TriggerEnemyTrainerHitPose(int unitId)
        {
            if (_activeWanderingTrainerIndex >= 0 && _activeTrainerUnitIds.Contains(unitId))
            {
                _trainerView?.TriggerTrainerAction(_activeWanderingTrainerIndex, NpcAction.HitReact);
            }
            if (_activeGatekeeperSettlementIndex >= 0 && _activeTrainerUnitIds.Contains(unitId))
            {
                for (int i = 0; i < _lobbyGatekeepers.Count; i++)
                {
                    if (_lobbyGatekeepers[i].SettlementIndex == _activeGatekeeperSettlementIndex)
                    {
                        _lobbyGatekeepers[i].Stride?.TriggerAction(NpcAction.HitReact);
                        break;
                    }
                }
            }
            if (_trial != null && _trial.TrainerId >= 0 && _trial.FinalUnits.Contains(unitId))
            {
                _trial.MasterStride?.TriggerAction(NpcAction.HitReact);
            }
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
            _buildInput?.Disable();
        }

        private PreviewThumbnailStudio Thumbnails()
        {
            if (_setup?.Services != null) return _setup.Services.Thumbnails;
            return _localThumbnails ??= new PreviewThumbnailStudio(
                _toonShader,
                _sceneryShader,
                null,
                _portraits,
                _setup?.CreatureModels);
        }

        private readonly List<Mesh> _formationMeshes = new();
        private Material _formationMaterial;
        private Material _shelfMaterial;

        private void PlaceFormations(PlanetConfig config, PlanetTemplates templates, RunSetup setup, Shader shader,
            float3 landing, LayoutClearance clearance, Func<float3, bool> dry, Func<float3, bool> open)
        {
            float scale = config.Radius / 640f;
            var occupied = new List<float3> { landing };
            var view = templates.View;
            // Reserve all original sites first. Flanking ridges may use only the remaining clear ground.
            var crests = new float3[view.Count];
            for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < view.Count; i++)
            for (int slot = pass == 0 ? 0 : 3; slot < (pass == 0 ? 3 : 5); slot++)
            {
                bool flank = pass == 1;
                if (flank && math.lengthsq(crests[i]) == 0f) continue;
                string id = LandformSynth.KindOf(templates.StampIds[i]);
                if (id is not ("mountain" or "karst" or "slate_cliffs" or "granite_domes" or "basalt_terrace" or "canyon" or "plateau" or "cave" or "eternal_day" or "rift_valley"))
                    continue;

                TemplateStamp stamp = view.Stamp(i);
                ulong stream = flank ? (ulong)(3 * view.Count + 2 * i + slot - 3) : (ulong)(3 * i + slot);
                var rng = new Pcg32(setup.Seed ^ 0xC11FFUL, stream);
                var kind = flank || slot == 1 ? SceneryMeshes.Formation.Range :
                    slot == 2 ? SceneryMeshes.Formation.Shelf :
                    id is "mountain" or "granite_domes" ? SceneryMeshes.Formation.Range :
                    id is "karst" or "canyon" or "cave" ? SceneryMeshes.Formation.Arch : SceneryMeshes.Formation.Shelf;
                bool ridge = kind == SceneryMeshes.Formation.Range;
                float margin = (ridge ? 19f : 13f) * scale;
                float best = float.NegativeInfinity;
                float3 anchor = default, forward = default;
                for (int j = 0; j < 16; j++)
                {
                    float3 d = math.normalize(stamp.Center + stamp.TanHalf * 0.6f *
                        (stamp.Right * (2f * rng.NextFloat() - 1f) + stamp.Up * (2f * rng.NextFloat() - 1f)));
                    if (flank)
                    {
                        // Stagger the two shoulders in depth and leave a valley between silhouettes.
                        float side = slot == 3 ? -1f : 1f;
                        float run = 33f + rng.NextFloat() * 28f;
                        float depth = (slot == 3 ? 32f : 72f) + rng.NextFloat() * 28f;
                        d = math.normalize(crests[i] + (stamp.Right * side * run - stamp.Up * depth) * scale / config.Radius);
                    }
                    if (!dry(d) || !open(d) || clearance.IsOnRoad(d, margin) || clearance.IsInsideSettlement(d, margin)) continue;
                    bool clear = true;
                    foreach (float3 other in occupied)
                        if (math.distance(other, d) * config.Radius < 42f * scale) clear = false;
                    if (!clear) continue;

                    float3 right = math.normalize(math.cross(stamp.Up, d));
                    float3 front = math.cross(right, d);
                    float h = _surface.GroundAltitude(d);
                    float relief = 0f;
                    for (int k = 0; k < 8; k++)
                    {
                        float angle = k * (math.PI / 4f);
                        float3 edge = math.normalize(d + (right * math.cos(angle) + front * math.sin(angle)) * margin / config.Radius);
                        if (!dry(edge) || !open(edge)) { clear = false; break; }
                        relief = math.max(relief, math.abs(_surface.GroundAltitude(edge) - h));
                    }
                    // Seek high ridges, but keep the arch feet buried and its opening exposed.
                    float score = ridge ? h : h * 0.2f - relief;
                    if (!clear || relief > (ridge ? 7f : 3f) * scale || score <= best) continue;
                    best = score;
                    anchor = d;
                    forward = front;
                }
                if (best == float.NegativeInfinity) continue;
                if (ridge && !flank && math.lengthsq(crests[i]) == 0f) crests[i] = anchor;
                occupied.Add(anchor);
                if (_formationMaterial == null)
                    _formationMaterial = PlanetLook.SceneryMaterial(shader, PlanetLook.RoadColor(setup.PlanetType.Id, true),
                        PlanetLook.GroundColor(setup.PlanetType.Id), 0.7f, 0f, 0f, 0f);
                float radius = config.Radius;
                float baseRadius = radius + _surface.GroundAltitude(anchor);
                float3 lateral = math.cross(anchor, forward);
                float Ground(float x, float z)
                {
                    float3 dir = math.normalize(anchor * baseRadius + (lateral * x + forward * z) * scale);
                    return ((radius + _surface.GroundAltitude(dir)) * math.dot(dir, anchor) - baseRadius) / scale;
                }
                Mesh mesh = SceneryMeshes.BuildFormation(kind, setup.Seed ^ stream, Ground,
                    flank ? (slot == 3 ? 0.65f : 1.28f) : 1f);
                _formationMeshes.Add(mesh);
                var go = new GameObject("Bedrock_" + kind);
                go.transform.SetParent(_rig.Terrain.transform, false);
                go.transform.SetPositionAndRotation(config.Center + anchor * baseRadius,
                    Quaternion.LookRotation(forward, anchor));
                go.transform.localScale = Vector3.one * scale;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var rock = go.AddComponent<MeshCollider>();
                rock.sharedMesh = mesh;
                Material stone = _formationMaterial;
                if (kind == SceneryMeshes.Formation.Shelf)
                {
                    if (_shelfMaterial == null)
                    {
                        _shelfMaterial = new Material(_formationMaterial);
                        _shelfMaterial.SetFloat("_StoneFinish", 9f); // Bedded overhang in CosmiStoneFinish.
                    }
                    stone = _shelfMaterial;
                    if (_grassField != null)
                    {
                        Matrix4x4 contacts = _grassField.PlantShelf(rock, stream);
                        if (contacts != Matrix4x4.zero) stone = _grassField.ShelfMaterial(stone, contacts);
                    }
                }
                go.AddComponent<MeshRenderer>().sharedMaterial = stone;
            }
        }

        private void OnDestroy()
        {
            foreach (Mesh mesh in _formationMeshes) Destroy(mesh);
            if (_formationMaterial != null) Destroy(_formationMaterial);
            if (_shelfMaterial != null) Destroy(_shelfMaterial);
            Shader.SetGlobalVector(SceneryWeatherId, Vector4.zero);
            Shader.SetGlobalVector(WeatherActiveId, Vector4.zero);
            DisposeMultiplayerRoom();
            _weatherView?.Dispose();
            _vortexView?.Dispose();
            _lightning?.Dispose();
            _fireView?.Dispose();
            _quakeView?.Dispose();
            _geothermalView?.Dispose();
            _chemistryView?.Dispose();
            _ailmentVfxView?.Dispose();
            _objectReactionView?.Dispose();
            _gliderView?.Dispose();
            _spray?.Dispose();
            _underwater?.Dispose();
            _underwaterFeaturesView?.Dispose();
            _seaIcebergView?.Dispose();
            _landformFeatureView?.Dispose();
            Shader.SetGlobalFloat(CoastalSaltCrustId, 0f);
            if (_sea != null) SeaWaves.Clear();
            CloseServiceOverlay();
            _serviceOverlay?.Dispose();
            _serviceOverlay = null;
            CloseCreatureBox();
            CloseWorldMap();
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
            DisposeTunnels();
            DisposeSingularityDome();
            DisposeStoryStrongholds();
            EndBeginnerVista();
            DisposeCradleLandmarks();
            DisposeCharacterFollowerView();
            DisposeStarRifts();
            DisposeWorldMap();
            DisposeHarvestPileViews();
            _localThumbnails?.Dispose();
            _localThumbnails = null;
            DisposeHomestead();
            DisposeNavigationBeacon();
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
