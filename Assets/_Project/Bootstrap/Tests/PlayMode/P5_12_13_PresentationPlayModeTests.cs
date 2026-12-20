using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.Capture;
using Cosmimera.Combat;
using Cosmimera.Creatures;
using Cosmimera.GameData;
using Cosmimera.Lobby;
using Cosmimera.Planet;
using Cosmimera.Save;
using Cosmimera.WorldGen;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor;
#endif
using Object = UnityEngine.Object;

namespace Cosmimera.Bootstrap.Tests
{
    /// <summary>
    /// PlayMode verification and optional GPU visual captures for P5-12 (VillainPresentationTable)
    /// and P5-13 (CreatureAnimTable + full 131-line streaming/socket wiring).
    /// </summary>
    public sealed class P5_12_13_PresentationPlayModeTests
    {
        private const BindingFlags PrivateInstance = BindingFlags.NonPublic | BindingFlags.Instance;
        private const string Copy = "Assets/_Project/Data/Copy/";
        private readonly List<Object> _owned = new List<Object>();
        private GameObject _stage;
        private string _tempDir;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_stage != null)
            {
                Object.Destroy(_stage);
                _stage = null;
            }

            for (int i = _owned.Count - 1; i >= 0; i--)
            {
                if (_owned[i] != null)
                {
                    Object.Destroy(_owned[i]);
                }
            }

            _owned.Clear();

            if (!string.IsNullOrEmpty(_tempDir) && Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, true);
                _tempDir = null;
            }

            yield return null;
        }

        [UnityTest]
        public IEnumerator DemoScene_HasP5_12_13_TablesAndStreamingCatalogWired()
        {
            SceneManager.LoadScene("Demo");
            yield return null;

            DemoGame game = Object.FindFirstObjectByType<DemoGame>();
            Assert.That(game, Is.Not.Null, "DemoGame not found in Demo scene");

            var creatureAnims = (CreatureAnimTable)Field(game, "_creatureAnims");
            var villainTable = (VillainPresentationTable)Field(game, "_villainPresentation");
            var streamingCatalog = (AssetStreamingCatalog)Field(game, "_streamingCatalog");
            var assetLoader = (OnDemandAssetLoader)Field(game, "_assetLoader");

            Assert.That(creatureAnims, Is.Not.Null, "DemoGame._creatureAnims must be wired in Demo.unity");
            Assert.That(villainTable, Is.Not.Null, "DemoGame._villainPresentation must be wired in Demo.unity");
            Assert.That(streamingCatalog, Is.Not.Null, "DemoGame._streamingCatalog must be wired in Demo.unity");
            Assert.That(assetLoader, Is.Not.Null, "DemoGame._assetLoader must be initialized");

            Assert.That(creatureAnims.Lines.Count, Is.EqualTo(131));
            Assert.That(creatureAnims.TotalFormCount, Is.EqualTo(524));
            Assert.That(villainTable.Leaders.Count, Is.EqualTo(5));
            Assert.That(villainTable.VillainLines.Count, Is.EqualTo(19));
            Assert.That(villainTable.VillainMoves.Count, Is.EqualTo(22));
            Assert.That(villainTable.TrainerArchetypes.Count, Is.EqualTo(100));

            for (int i = 0; i < villainTable.VillainLines.Count; i++)
            {
                string lineId = villainTable.VillainLines[i].lineId;
                for (int s = 0; s < 4; s++)
                {
                    var stage = (CreatureStage)s;
                    Assert.That(streamingCatalog.TryFindCreature(lineId, stage, out _),
                        Is.True, $"Streaming catalog missing villain line {lineId} stage {stage}");
                }
            }

            for (int i = 0; i < villainTable.VillainMoves.Count; i++)
            {
                string moveId = villainTable.VillainMoves[i].moveId;
                Assert.That(streamingCatalog.TryFindMoveVfx(moveId, out _),
                    Is.True, $"Streaming catalog missing villain move VFX {moveId}");
            }
        }

#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator All19VillainLines_And_P5_13_KeyLines_StreamInstantiateAnimateAndExposeSockets()
        {
            var streamCatalog = Load<AssetStreamingCatalog>(AssetStreamingCatalogBuilder.CatalogAssetPath);
            var animTable = Load<CreatureAnimTable>(CreatureAnimTableBuilder.TableAssetPath);
            var villainTable = Load<VillainPresentationTable>(VillainPresentationTableBuilder.TableAssetPath);
            var toon = Load<Shader>("Assets/_Project/Art/Shaders/ToonOutlined.shader");

            var runtime = new AssetStreamingRuntime(PerformancePreset.Desktop60);
            using var loader = new OnDemandAssetLoader(streamCatalog, runtime, allowEditorAssetDatabaseFallback: true);
            var factory = new GlbCreatureViewFactory(
                table: null,
                fallback: new ProceduralCreatureViewFactory(toon),
                toonShader: toon,
                streamingLoader: loader,
                animTable: animTable);

            var targets = new List<(string lineId, CreatureStage stage)>(27);
            for (int i = 0; i < villainTable.VillainLines.Count; i++)
            {
                targets.Add((villainTable.VillainLines[i].lineId, CreatureStage.Adult));
            }

            string[] keyLines = { "line_metal_anvil_rhino", "line_shadow_needlebat" };
            for (int k = 0; k < keyLines.Length; k++)
            {
                for (int s = 0; s < 4; s++)
                {
                    targets.Add((keyLines[k], (CreatureStage)s));
                }
            }

            foreach ((string lineId, CreatureStage stage) in targets)
            {
                CreatureSizeClass size = SizeForStage(stage);
                float radiusM = RadiusForSize(size);
                CreatureDef def = MakeCreatureDef($"{lineId}_{stage}", lineId, stage, size);
                ICreatureView view = null;
                GameObject root = null;
                try
                {
                    view = factory.Create(new CreatureViewRequest(def, false, SpawnRole.Normal, radiusM));
                    root = view.Root.gameObject;
                    yield return null;

                    Assert.That(view, Is.InstanceOf<IAnimatedCreatureView>(), $"{lineId} {stage} must animate");
                    Assert.That(view, Is.InstanceOf<ICreatureSocketView>(), $"{lineId} {stage} must expose sockets");
                    Assert.That(root.GetComponentsInChildren<Collider>(true), Is.Empty, $"{lineId} {stage} colliders");

                    var socketView = (ICreatureSocketView)view;
                    Assert.That(socketView.GripMode, Is.Not.Empty, $"{lineId} {stage} grip mode");
                    Assert.That(socketView.BodyPlan, Is.Not.Empty, $"{lineId} {stage} body plan");
                    Assert.That(socketView.TryGetSocket("Socket_EggCore", out Transform sEgg) && sEgg != null,
                        Is.True, $"{lineId} {stage} missing Socket_EggCore");
                    Assert.That(socketView.TryGetSocket("Socket_Mouth", out Transform sMouth) && sMouth != null,
                        Is.True, $"{lineId} {stage} missing Socket_Mouth");
                    Assert.That(socketView.TryGetSocket("Socket_Weapon_R", out Transform sWepR) && sWepR != null,
                        Is.True, $"{lineId} {stage} missing Socket_Weapon_R");
                    Assert.That(socketView.TryGetSocket("Socket_Weapon_L", out Transform sWepL) && sWepL != null,
                        Is.True, $"{lineId} {stage} missing Socket_Weapon_L");

                    SkinnedMeshRenderer smr = root.GetComponentInChildren<SkinnedMeshRenderer>(true);
                    Assert.That(smr, Is.Not.Null, $"{lineId} {stage} missing SkinnedMeshRenderer");
                    Transform[] bones = smr.bones;
                    Assert.That(bones, Is.Not.Null.And.Not.Empty, $"{lineId} {stage} empty bones");

                    var baseRots = new Quaternion[bones.Length];
                    var basePoss = new Vector3[bones.Length];
                    for (int b = 0; b < bones.Length; b++)
                    {
                        baseRots[b] = bones[b] != null ? bones[b].localRotation : Quaternion.identity;
                        basePoss[b] = bones[b] != null ? bones[b].localPosition : Vector3.zero;
                    }

                    var animView = (IAnimatedCreatureView)view;
                    animView.SyncMotion(6.0f, isBlocking: false, isFainted: false, dt: 0.2f);
                    for (int f = 0; f < 3; f++) yield return null;
                    animView.TriggerAttack(isRangedOrCast: false);
                    for (int f = 0; f < 3; f++) yield return null;

                    bool poseChanged = false;
                    for (int b = 0; b < bones.Length; b++)
                    {
                        if (bones[b] == null) continue;
                        if (Quaternion.Angle(baseRots[b], bones[b].localRotation) > 0.1f ||
                            Vector3.Distance(basePoss[b], bones[b].localPosition) > 0.001f)
                        {
                            poseChanged = true;
                            break;
                        }
                    }

                    Assert.That(poseChanged, Is.True, $"{lineId} {stage} skeletal pose did not change");

                    view.ShowFainted();
                }
                finally
                {
                    view?.Dispose();
                    Object.Destroy(def);
                }

                yield return null;
                Assert.That(root == null, Is.True, $"{lineId} {stage} root was not destroyed on Dispose");
            }
        }

        [UnityTest]
        public IEnumerator All22VillainMoveVfx_StreamPlayAnimateAndCleanupViaCombatFeedback()
        {
            var streamCatalog = Load<AssetStreamingCatalog>(AssetStreamingCatalogBuilder.CatalogAssetPath);
            var villainTable = Load<VillainPresentationTable>(VillainPresentationTableBuilder.TableAssetPath);

            var runtime = new AssetStreamingRuntime(PerformancePreset.Desktop60);
            using var loader = new OnDemandAssetLoader(streamCatalog, runtime, allowEditorAssetDatabaseFallback: true);
            var host = new GameObject("VillainVfxHost");
            var feedback = new CombatFeedback(host, moveVfx: null, streamingLoader: loader);
            var emptyFields = new List<ActiveFieldSnapshot>();
            var planet = new PlanetConfig(320f, float3.zero);

            try
            {
                Assert.That(villainTable.VillainMoves.Count, Is.EqualTo(22));
                for (int i = 0; i < villainTable.VillainMoves.Count; i++)
                {
                    string moveId = villainTable.VillainMoves[i].moveId;
                    MoveDef move = MakeMoveDef(moveId, Element.Shadow, MoveShape.Burst);
                    var castPos = new float3(12f, 3f, -7f);
                    var castPosVec = new Vector3(12f, 3f, -7f);
                    try
                    {
                        feedback.ShowCast(
                            castPos,
                            new float3(0f, 0f, 1f),
                            new float3(0f, 1f, 0f),
                            move,
                            Color.magenta,
                            CreatureSizeClass.M,
                            isPlusMove: false);

                        Assert.That(feedback.ActiveMoveVfxCount, Is.GreaterThanOrEqualTo(1),
                            $"{moveId} failed to spawn via OnDemandAssetLoader");
                        yield return null;

                        Transform vfxRoot = host.transform.Find("MoveVfxRoot");
                        Assert.That(vfxRoot, Is.Not.Null, $"{moveId} missing MoveVfxRoot");
                        Transform slotGo = vfxRoot.Find("MoveVfx_" + moveId);
                        Assert.That(slotGo, Is.Not.Null, $"{moveId} missing MoveVfx_{moveId} child");
                        Assert.That(slotGo.GetComponentsInChildren<Collider>(true), Is.Empty, $"{moveId} colliders");
                        Assert.That(slotGo.GetComponentsInChildren<Camera>(true), Is.Empty, $"{moveId} cameras");
                        Assert.That(slotGo.GetComponentsInChildren<Light>(true), Is.Empty, $"{moveId} lights");
                        MeshRenderer[] renderers = slotGo.GetComponentsInChildren<MeshRenderer>(true);
                        Assert.That(renderers.Length, Is.GreaterThanOrEqualTo(1),
                            $"{moveId} missing MeshRenderer");

                        feedback.Update(0.5f, emptyFields, planet);
                        Assert.That(Vector3.Distance(slotGo.position, castPosVec), Is.LessThan(0.01f),
                            $"{moveId} anchor snapped away from castPos during playback");
                        bool nearCastPos = false;
                        for (int r = 0; r < renderers.Length; r++)
                        {
                            if (Vector3.Distance(renderers[r].bounds.center, castPosVec) < 15f)
                            {
                                nearCastPos = true;
                                break;
                            }
                        }

                        Assert.That(nearCastPos, Is.True,
                            $"{moveId} animated child meshes snapped away from castPos during playback");
                        feedback.Update(3.0f, emptyFields, planet);
                        Assert.That(feedback.ActiveMoveVfxCount, Is.EqualTo(0),
                            $"{moveId} did not deactivate after duration elapsed");
                    }
                    finally
                    {
                        Object.Destroy(move);
                    }
                }
            }
            finally
            {
                feedback.Dispose();
                Object.Destroy(host);
            }
        }

        [UnityTest]
        public IEnumerator BlackHoleLeaders_Trainers_And_RunSessionEncounterPrewarm_WorkEndToEnd()
        {
            var streamCatalog = Load<AssetStreamingCatalog>(AssetStreamingCatalogBuilder.CatalogAssetPath);
            var animTable = Load<CreatureAnimTable>(CreatureAnimTableBuilder.TableAssetPath);
            var villainTable = Load<VillainPresentationTable>(VillainPresentationTableBuilder.TableAssetPath);
            var toon = Load<Shader>("Assets/_Project/Art/Shaders/ToonOutlined.shader");

            // Part A: All 5 Black Hole leaders build via StoryCharacterView with cursor, stride, and valid mesh.
            for (int i = 0; i < villainTable.Leaders.Count; i++)
            {
                BlackHoleLeaderPresentationEntry leader = villainTable.Leaders[i];
                var localOwned = new List<Object>();
                StoryCharacterView.Result built = StoryCharacterView.Build(
                    leader.characterId, $"Leader_{leader.characterId}", null, toon, localOwned);
                try
                {
                    Assert.That(built.Root, Is.Not.Null, $"{leader.characterId} root null");
                    Assert.That(built.Root.transform.Find("StoryCursor"), Is.Not.Null, $"{leader.characterId} cursor");
                    Assert.That(built.Stride, Is.Not.Null, $"{leader.characterId} stride");
                    var smr = built.Root.GetComponentInChildren<SkinnedMeshRenderer>(true);
                    Assert.That(smr != null && smr.sharedMesh != null, Is.True, $"{leader.characterId} SMR/mesh");
                    Assert.That(smr.sharedMesh.vertexCount, Is.GreaterThan(0), $"{leader.characterId} vertices");
                    Assert.That(smr.sharedMesh.subMeshCount > 0 && smr.sharedMesh.GetIndexCount(0) > 0,
                        Is.True, $"{leader.characterId} indices");
                }
                finally
                {
                    Object.Destroy(built.Root);
                    for (int o = 0; o < localOwned.Count; o++)
                    {
                        if (localOwned[o] != null) Object.Destroy(localOwned[o]);
                    }
                }
            }

            // Part B: All 100 procedural trainers (60 AmateurBattler + 40 VillainGrunt) build valid meshes & combat profiles.
            Assert.That(villainTable.TrainerArchetypes.Count, Is.EqualTo(100));
            for (int i = 0; i < villainTable.TrainerArchetypes.Count; i++)
            {
                TrainerArchetypePresentationEntry tr = villainTable.TrainerArchetypes[i];
                var archetype = new NpcArchetype(
                    tr.archetypeKind, tr.professionId, tr.primaryElement, tr.secondaryElement,
                    tr.department, tr.assignedSex);
                NpcRole role = tr.archetypeKind == NpcArchetypeKind.VillainGrunt ? NpcRole.Guard : NpcRole.Forager;
                var spec = new NpcSpec(
                    NpcRace.Human, role, tr.assignedSex, 0.32f, 1f, 0f, 0f,
                    ArchRegion.Twilight, ArchEra.Industrial, ArchRegion.Twilight, ArchEra.Steampunk,
                    0.2f, (ulong)(i + 1) * 97UL, 0.5f, 0x5151UL, NpcHeritage.Pure, archetype);

                var trRoot = new GameObject($"Trainer_{tr.professionId}");
                Mesh builtMesh = null;
                try
                {
                    builtMesh = NpcMeshes.Build(spec, trRoot.transform, out ResidentStride stride);
                    Assert.That(builtMesh, Is.Not.Null, $"{tr.professionId} mesh null");
                    Assert.That(builtMesh.vertexCount, Is.GreaterThan(0), $"{tr.professionId} vertices");
                    Assert.That(builtMesh.subMeshCount > 0 && builtMesh.GetIndexCount(0) > 0,
                        Is.True, $"{tr.professionId} indices");
                    Assert.That(stride, Is.Not.Null, $"{tr.professionId} stride null");
                    NpcSkeletonProfile expectedProfile = tr.archetypeKind == NpcArchetypeKind.AmateurBattler
                        ? NpcSkeletonProfile.AmateurCombat
                        : NpcSkeletonProfile.VillainCombat;
                    Assert.That(stride.SkeletonProfile, Is.EqualTo(expectedProfile), $"{tr.professionId} profile");
                }
                finally
                {
                    if (builtMesh != null) Object.Destroy(builtMesh);
                    Object.Destroy(trRoot);
                }
            }

            // Part C: RunSession.OpenBlackHoleEncounterOverlay pre-warms all 5 leaders' symbolic lines & 10 paired VFX.
            _tempDir = Path.Combine(Path.GetTempPath(), "cosmimera_p5_12_13_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);

            var db = Load<GameDatabase>("Assets/_Project/Data/GameDatabase.asset");
            CreatureDef starter = null;
            var wild = new List<CreatureDef>();
            PlanetTypeDef planetType = null;
            foreach (GameDef d in db.All)
            {
                if (d is CreatureDef c)
                {
                    if (starter == null && c.Stage == CreatureStage.Juvenile && c.LineId == "starter_sun_line")
                    {
                        starter = c;
                    }
                    else if (!c.LineId.StartsWith("starter_", StringComparison.Ordinal))
                    {
                        wild.Add(c);
                    }
                }
                else if (d is PlanetTypeDef pt && (planetType == null || pt.Id == "verdant_planet"))
                {
                    planetType = pt;
                }
            }

            Assert.That(starter, Is.Not.Null);
            var save = new LobbySave();
            save.Add(starter.Id, VesselKind.TalismanCard, 0);
            save.CompleteTutorial("ye_chengxi", "luo_en", "star_blaze_foal", "yumori_sumiha", "moon_night_pup");

            var copy = new DemoCopy("zh-TW",
                Load<TextAsset>(Copy + "strings.json").text,
                Load<TextAsset>(Copy + "names.json").text,
                Load<TextAsset>(Copy + "affixes.json").text,
                Load<TextAsset>(Copy + "region-themes.json").text,
                Load<TextAsset>(Copy + "quest-templates.json").text,
                Load<TextAsset>(Copy + "boss-epithets.json").text);
            CombatBalance balance = CombatBalance.FromJson(Load<TextAsset>(Copy + "balance.json").text);
            Progression progression = Progression.FromJson(Load<TextAsset>(Copy + "balance.json").text);
            var actions = Load<InputActionAsset>("Assets/_Project/Settings/Input/InputSystem_Actions.inputactions");

            string savePath = Path.Combine(_tempDir, "slot_0.json");
            save.Write(savePath);
            MainWorldServices services = MainWorldServices.CreateForTests(save, savePath, db, progression);

            var runtime = new AssetStreamingRuntime(PerformancePreset.Desktop60);
            using var loader = new OnDemandAssetLoader(streamCatalog, runtime, allowEditorAssetDatabaseFallback: true);

            var sessionGo = new GameObject("P5_12_13_RunSession");
            _owned.Add(sessionGo);
            var session = sessionGo.AddComponent<RunSession>();
            session.Configure(copy, balance, actions,
                Load<Material>("Assets/_Project/Bootstrap/SandboxTerrain.mat"),
                new RunSetup
                {
                    PlanetType = planetType,
                    Seed = LobbyPlanet.Seed,
                    Radius = 640f,
                    BossStage = CreatureStage.Juvenile,
                    Party = new List<CreatureDef> { starter },
                    PartyIds = new List<int> { save.Party[0] },
                    PartyExp = new List<int> { save.Get(save.Party[0]).Exp },
                    Progression = progression,
                    Materials = MaterialDrops.FromJson(Load<TextAsset>(Copy + "balance.json").text),
                    EnvMaterials = EnvMaterials.FromJson(Load<TextAsset>(Copy + "env-materials.json").text),
                    Database = db,
                    Owned = new List<OwnedCreature>(save.Owned),
                    IsLobbyPlanet = true,
                    TutorialDone = save.TutorialDone,
                    FriendId = "luo_en",
                    RivalId = "yumori_sumiha",
                    Services = services,
                    CreatureAnims = animTable,
                    VillainPresentation = villainTable,
                    StreamingLoader = loader,
                    EggCatalog = EggCatalog.FromJson(Load<TextAsset>(Copy + "eggs.json").text),
                },
                wild,
                _ => { },
                Load<Shader>("Assets/_Project/Art/Shaders/ToonTerrain.shader"),
                toon,
                Load<Shader>("Assets/_Project/Art/Shaders/Stars.shader"));

            float deadline = Time.realtimeSinceStartup + 60f;
            while (!session.StartedForTests && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }
            Assert.That(session.StartedForTests, Is.True, "RunSession did not finish startup within timeout");

            var verifiedLeaderIds = new HashSet<string>(StringComparer.Ordinal);
            var battleLeadersScratch = new List<BlackHoleLeaderPresentationEntry>(2);
            void AssertBattleLeadersResident(BlackHoleCoreBattleId battleId)
            {
                battleLeadersScratch.Clear();
                villainTable.GetLeadersForBattle(battleId, battleLeadersScratch);
                for (int i = 0; i < battleLeadersScratch.Count; i++)
                {
                    BlackHoleLeaderPresentationEntry leader = battleLeadersScratch[i];
                    verifiedLeaderIds.Add(leader.characterId);
                    Assert.That(runtime.Tracker.IsResident(StreamAssetDomain.CreatureModel, leader.symbolicLineId),
                        Is.True, $"Leader symbolic line not resident after {battleId}: {leader.symbolicLineId}");
                    for (int m = 0; m < leader.pairedMoveIds.Length; m++)
                    {
                        Assert.That(runtime.Tracker.IsResident(StreamAssetDomain.MoveVfx, leader.pairedMoveIds[m]),
                            Is.True, $"Leader paired move VFX not resident after {battleId}: {leader.pairedMoveIds[m]}");
                    }
                }
            }

            // 1. LeaderDuel1 (Scout: Baiye Cang)
            BlackHoleEncounterPlan duel1 = session.EvaluateBlackHoleBattleAtSettlement(1);
            Assert.That(duel1, Is.Not.Null);
            Assert.That(duel1.BattleId, Is.EqualTo(BlackHoleCoreBattleId.LeaderDuel1_BaiyeCang));
            session.OpenBlackHoleEncounterOverlay(duel1);
            AssertBattleLeadersResident(duel1.BattleId);
            yield return null;

            // Advance story state directly to unlock Singularity Palace Phase 1..3.
            LobbySave palaceSave = services.Save.Clone();
            string[] allTenTrials =
            {
                "laboratory", "rainforest", "deep_sea", "volcano", "cave",
                "ice_cap", "tower", "space", "labyrinth", "temple",
            };
            foreach (string t in allTenTrials) palaceSave.RecordTrialCompleted(t);
            StoryFlagLedger.RecordEvent(palaceSave, duel1.EventId);
            palaceSave.CompleteFoodQuest();
            palaceSave.CompleteMigratoryReturn();
            palaceSave.CompleteCradleFriendDuel();
            palaceSave.CompleteWeaponQuest();
            palaceSave.CompleteArmorQuest();
            Assert.That(services.CommitSave(palaceSave, out _), Is.True);

            BlackHoleEncounterPlan phase1 = BlackHoleMainStoryArcRules.EvaluateSingularityPalacePhase(
                session.BuildStorySnapshot(), "洛恩", "湯森澄葉");
            Assert.That(phase1 != null && phase1.BattleId == BlackHoleCoreBattleId.SingularityPalace_Phase1_OuterCurtain,
                Is.True, "Expected SingularityPalace Phase 1");
            session.OpenBlackHoleEncounterOverlay(phase1);
            AssertBattleLeadersResident(phase1.BattleId);
            Assert.That(session.CompleteBlackHoleBattle(phase1), Is.True);
            yield return null;

            BlackHoleEncounterPlan phase2 = BlackHoleMainStoryArcRules.EvaluateSingularityPalacePhase(
                session.BuildStorySnapshot(), "洛恩", "湯森澄葉");
            Assert.That(phase2 != null && phase2.BattleId == BlackHoleCoreBattleId.SingularityPalace_Phase2_InnerVault,
                Is.True, "Expected SingularityPalace Phase 2");
            session.OpenBlackHoleEncounterOverlay(phase2);
            AssertBattleLeadersResident(phase2.BattleId);
            Assert.That(session.CompleteBlackHoleBattle(phase2), Is.True);
            yield return null;

            BlackHoleEncounterPlan phase3 = BlackHoleMainStoryArcRules.EvaluateSingularityPalacePhase(
                session.BuildStorySnapshot(), "洛恩", "湯森澄葉");
            Assert.That(phase3 != null && phase3.BattleId == BlackHoleCoreBattleId.SingularityPalace_Phase3_ChessboardFinale,
                Is.True, "Expected SingularityPalace Phase 3");
            session.OpenBlackHoleEncounterOverlay(phase3);
            AssertBattleLeadersResident(phase3.BattleId);
            yield return null;

            Assert.That(verifiedLeaderIds.Count, Is.EqualTo(villainTable.Leaders.Count),
                "Expected all 5 Black Hole leaders verified across encounter prewarms.");

            Assert.That(loader.EditorFallbackLoadCount + loader.BundleLoadCount, Is.GreaterThanOrEqualTo(15),
                "Expected at least 5 leader GLBs + 10 paired move VFX cold loads");
        }

        [UnityTest]
        public IEnumerator Capture_P5_12_13_Presentation_Proof_WhenRequested()
        {
            if (Environment.GetEnvironmentVariable("COSMIMERA_CAPTURE") != "1")
            {
                Assert.Ignore("visual proof only: set COSMIMERA_CAPTURE=1 and run without -nographics");
            }

            ShaderUtil.allowAsyncCompilation = false;
            var streamCatalog = Load<AssetStreamingCatalog>(AssetStreamingCatalogBuilder.CatalogAssetPath);
            var animTable = Load<CreatureAnimTable>(CreatureAnimTableBuilder.TableAssetPath);
            var villainTable = Load<VillainPresentationTable>(VillainPresentationTableBuilder.TableAssetPath);
            var toon = Load<Shader>("Assets/_Project/Art/Shaders/ToonOutlined.shader");

            var runtime = new AssetStreamingRuntime(PerformancePreset.Desktop60);
            using var loader = new OnDemandAssetLoader(streamCatalog, runtime, allowEditorAssetDatabaseFallback: true);
            var factory = new GlbCreatureViewFactory(null, new ProceduralCreatureViewFactory(toon), toon, loader, animTable);

            string outDir = Path.Combine(Application.dataPath, "..", "Logs");
            Directory.CreateDirectory(outDir);

            // Disable any existing scene cameras during studio captures.
            Camera[] prevCams = Object.FindObjectsByType<Camera>(FindObjectsSortMode.None);
            var prevEnabled = new bool[prevCams.Length];
            for (int i = 0; i < prevCams.Length; i++)
            {
                prevEnabled[i] = prevCams[i].enabled;
                prevCams[i].enabled = false;
            }

            try
            {
                yield return CaptureLeadersAndSymbolicCreatures(
                    villainTable, factory, toon, Path.Combine(outDir, "p5-12-leaders-and-symbolic-creatures.png"));
                yield return CaptureVillain19LinesSheet(
                    villainTable, factory, Path.Combine(outDir, "p5-12-villain-19-lines-sheet.png"));
                yield return CaptureVillainVfxSample(
                    loader, Path.Combine(outDir, "p5-12-villain-vfx-sample.png"));
                yield return CaptureAnvilRhinoAndNeedlebat(
                    factory, Path.Combine(outDir, "p5-13-anvil-rhino-and-needlebat.png"));
            }
            finally
            {
                for (int i = 0; i < prevCams.Length; i++)
                {
                    if (prevCams[i] != null) prevCams[i].enabled = prevEnabled[i];
                }
            }
        }

        private IEnumerator CaptureLeadersAndSymbolicCreatures(
            VillainPresentationTable villainTable,
            GlbCreatureViewFactory factory,
            Shader toon,
            string filePath)
        {
            ClearStage();
            SetupStudioStage(new Color(0.56f, 0.60f, 0.66f), addGround: true);

            var activeViews = new List<ICreatureView>();
            var createdDefs = new List<CreatureDef>();
            var localOwned = new List<Object>();
            try
            {
                const float pairSpacing = 4.6f;
                for (int i = 0; i < villainTable.Leaders.Count; i++)
                {
                    BlackHoleLeaderPresentationEntry leader = villainTable.Leaders[i];
                    float cx = (i - 2) * pairSpacing;

                    StoryCharacterView.Result built = StoryCharacterView.Build(
                        leader.characterId, $"Leader_{i}", null, toon, localOwned);
                    built.Root.transform.SetParent(_stage.transform, false);
                    built.Root.transform.localPosition = new Vector3(cx - 0.85f, 0f, 0f);
                    built.Root.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);

                    CreatureDef def = MakeCreatureDef($"{leader.symbolicLineId}_Adult", leader.symbolicLineId,
                        CreatureStage.Adult, CreatureSizeClass.L);
                    createdDefs.Add(def);
                    ICreatureView view = factory.Create(new CreatureViewRequest(def, false, SpawnRole.Normal, 1.1f));
                    view.Root.SetParent(_stage.transform, false);
                    view.Root.localPosition = new Vector3(cx + 0.95f, 0f, 0f);
                    view.Root.localRotation = Quaternion.Euler(0f, 200f, 0f);
                    activeViews.Add(view);
                }

                yield return null;
                yield return null;

                Camera cam = CreateStageCamera(34f, new Color(0.22f, 0.27f, 0.36f));
                cam.transform.position = new Vector3(0f, 5.2f, -23.5f);
                cam.transform.LookAt(new Vector3(0f, 1.4f, 0f));

                ScatterFieldTests.Shoot(cam, filePath);
                Assert.That(File.Exists(filePath) && new FileInfo(filePath).Length > 1024, Is.True, $"Empty capture: {filePath}");
            }
            finally
            {
                for (int i = 0; i < activeViews.Count; i++) activeViews[i].Dispose();
                for (int i = 0; i < createdDefs.Count; i++) Object.Destroy(createdDefs[i]);
                for (int i = 0; i < localOwned.Count; i++) if (localOwned[i] != null) Object.Destroy(localOwned[i]);
            }
        }

        private IEnumerator CaptureVillain19LinesSheet(
            VillainPresentationTable villainTable,
            GlbCreatureViewFactory factory,
            string filePath)
        {
            ClearStage();
            SetupStudioStage(new Color(0.58f, 0.62f, 0.68f), addGround: true);

            var activeViews = new List<ICreatureView>();
            var createdDefs = new List<CreatureDef>();
            try
            {
                const int cols = 5;
                const int rows = 4;
                const float cellX = 4.6f;
                const float cellZ = 4.8f;

                for (int i = 0; i < villainTable.VillainLines.Count; i++)
                {
                    int col = i % cols;
                    int row = i / cols;
                    float x = (col - (cols - 1) * 0.5f) * cellX;
                    float z = ((rows - 1) * 0.5f - row) * cellZ;

                    string lineId = villainTable.VillainLines[i].lineId;
                    CreatureDef def = MakeCreatureDef($"{lineId}_Adult", lineId, CreatureStage.Adult, CreatureSizeClass.L);
                    createdDefs.Add(def);
                    ICreatureView view = factory.Create(new CreatureViewRequest(def, false, SpawnRole.Normal, 1.0f));
                    view.Root.SetParent(_stage.transform, false);
                    view.Root.localPosition = new Vector3(x, 0f, z);
                    view.Root.localRotation = Quaternion.Euler(0f, 200f, 0f);
                    activeViews.Add(view);
                }

                yield return null;
                yield return null;

                Camera cam = CreateStageCamera(34f, new Color(0.24f, 0.30f, 0.40f));
                cam.transform.position = new Vector3(0f, 17f, -26f);
                cam.transform.LookAt(new Vector3(0f, 1.0f, 0f));

                ScatterFieldTests.Shoot(cam, filePath);
                Assert.That(File.Exists(filePath) && new FileInfo(filePath).Length > 1024, Is.True, $"Empty capture: {filePath}");
            }
            finally
            {
                for (int i = 0; i < activeViews.Count; i++) activeViews[i].Dispose();
                for (int i = 0; i < createdDefs.Count; i++) Object.Destroy(createdDefs[i]);
            }
        }

        private IEnumerator CaptureVillainVfxSample(OnDemandAssetLoader loader, string filePath)
        {
            ClearStage();
            SetupStudioStage(new Color(0.14f, 0.16f, 0.22f), addGround: true);

            string[] sampleMoves =
            {
                "shadow_nihilus_tesseract",
                "fire_mobilization_siren_edict",
                "earth_ration_seal_tribunal",
                "water_archive_developer_mist",
                "wind_panoptic_night_veil",
            };

            var feedback = new CombatFeedback(_stage, moveVfx: null, streamingLoader: loader);
            var createdMoves = new List<MoveDef>();
            var emptyFields = new List<ActiveFieldSnapshot>();
            var planet = new PlanetConfig(320f, float3.zero);
            try
            {
                const float spacing = 6.5f;
                for (int i = 0; i < sampleMoves.Length; i++)
                {
                    float x = (i - 2) * spacing;
                    MoveDef move = MakeMoveDef(sampleMoves[i], Element.Shadow, MoveShape.Burst);
                    createdMoves.Add(move);
                    feedback.ShowCast(
                        new float3(x, 0f, 0f),
                        new float3(0f, 0f, -1f),
                        new float3(0f, 1f, 0f),
                        move,
                        Color.white,
                        CreatureSizeClass.L,
                        isPlusMove: false);
                }

                feedback.Update(0.75f, emptyFields, planet);
                yield return null;
                yield return null;

                Camera cam = CreateStageCamera(38f, new Color(0.06f, 0.08f, 0.14f));
                cam.transform.position = new Vector3(0f, 9.5f, -24f);
                cam.transform.LookAt(new Vector3(0f, 1.5f, 0f));

                ScatterFieldTests.Shoot(cam, filePath);
                Assert.That(File.Exists(filePath) && new FileInfo(filePath).Length > 1024, Is.True, $"Empty capture: {filePath}");
            }
            finally
            {
                feedback.Dispose();
                for (int i = 0; i < createdMoves.Count; i++) Object.Destroy(createdMoves[i]);
            }
        }

        private IEnumerator CaptureAnvilRhinoAndNeedlebat(GlbCreatureViewFactory factory, string filePath)
        {
            ClearStage();
            SetupStudioStage(new Color(0.58f, 0.62f, 0.68f), addGround: true);

            var activeViews = new List<ICreatureView>();
            var createdDefs = new List<CreatureDef>();
            string[] lines = { "line_metal_anvil_rhino", "line_shadow_needlebat" };
            try
            {
                const float cellX = 5.2f;
                const float cellZ = 8.5f;

                for (int row = 0; row < lines.Length; row++)
                {
                    float z = row == 0 ? cellZ * 0.5f : -cellZ * 0.5f;
                    for (int s = 0; s < 4; s++)
                    {
                        var stage = (CreatureStage)s;
                        CreatureSizeClass size = SizeForStage(stage);
                        float x = (s - 1.5f) * cellX;

                        CreatureDef def = MakeCreatureDef($"{lines[row]}_{stage}", lines[row], stage, size);
                        createdDefs.Add(def);
                        ICreatureView view = factory.Create(
                            new CreatureViewRequest(def, false, SpawnRole.Normal, RadiusForSize(size)));
                        view.Root.SetParent(_stage.transform, false);
                        view.Root.localPosition = new Vector3(x, 0f, z);
                        view.Root.localRotation = Quaternion.Euler(0f, 200f, 0f);
                        activeViews.Add(view);
                    }
                }

                yield return null;
                yield return null;

                Camera cam = CreateStageCamera(34f, new Color(0.24f, 0.30f, 0.40f));
                cam.transform.position = new Vector3(0f, 11.5f, -23.0f);
                cam.transform.LookAt(new Vector3(0f, 1.3f, 0f));

                ScatterFieldTests.Shoot(cam, filePath);
                Assert.That(File.Exists(filePath) && new FileInfo(filePath).Length > 1024, Is.True, $"Empty capture: {filePath}");
            }
            finally
            {
                for (int i = 0; i < activeViews.Count; i++) activeViews[i].Dispose();
                for (int i = 0; i < createdDefs.Count; i++) Object.Destroy(createdDefs[i]);
            }
        }

        private void ClearStage()
        {
            if (_stage != null)
            {
                Object.DestroyImmediate(_stage);
            }

            _stage = new GameObject("P5_12_13_CaptureStage");
        }

        private void SetupStudioStage(Color groundColor, bool addGround)
        {
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.transform.SetParent(_stage.transform, false);
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;
            sun.intensity = 1.3f;
            sun.color = new Color(1f, 0.96f, 0.90f);
            sun.transform.rotation = Quaternion.Euler(42f, -35f, 0f);

            var fill = new GameObject("Fill").AddComponent<Light>();
            fill.transform.SetParent(_stage.transform, false);
            fill.type = LightType.Directional;
            fill.shadows = LightShadows.None;
            fill.intensity = 0.5f;
            fill.color = new Color(0.72f, 0.85f, 1f);
            fill.transform.rotation = Quaternion.Euler(25f, 145f, 0f);

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.62f, 0.72f, 0.86f) * 0.65f;
            RenderSettings.fog = false;

            if (!addGround) return;

            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "StudioGround";
            Object.DestroyImmediate(ground.GetComponent<Collider>());
            ground.transform.SetParent(_stage.transform, false);
            ground.transform.localScale = Vector3.one * 20f;
            var mat = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"))
            {
                color = groundColor,
            };
            _owned.Add(mat);
            ground.GetComponent<Renderer>().sharedMaterial = mat;
        }

        private Camera CreateStageCamera(float fov, Color bg)
        {
            var cam = new GameObject("CaptureCamera").AddComponent<Camera>();
            cam.transform.SetParent(_stage.transform, false);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = bg;
            cam.fieldOfView = fov;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 500f;
            return cam;
        }

        private static T Load<T>(string path) where T : Object
        {
            T asset = AssetDatabase.LoadAssetAtPath<T>(path);
            Assert.That(asset, Is.Not.Null, path);
            return asset;
        }

        private static CreatureSizeClass SizeForStage(CreatureStage stage) => stage switch
        {
            CreatureStage.Juvenile => CreatureSizeClass.S,
            CreatureStage.Adolescent => CreatureSizeClass.M,
            CreatureStage.Adult => CreatureSizeClass.L,
            _ => CreatureSizeClass.XL,
        };

        private static float RadiusForSize(CreatureSizeClass size) => size switch
        {
            CreatureSizeClass.S => 0.4f,
            CreatureSizeClass.M => 0.7f,
            CreatureSizeClass.L => 1.1f,
            _ => 1.6f,
        };

        private static CreatureDef MakeCreatureDef(string id, string lineId, CreatureStage stage, CreatureSizeClass sizeClass)
        {
            var def = ScriptableObject.CreateInstance<CreatureDef>();
            var so = new SerializedObject(def);
            so.FindProperty("id").stringValue = id;
            so.FindProperty("lineId").stringValue = lineId;
            so.FindProperty("stage").enumValueIndex = (int)stage;
            so.FindProperty("sizeClass").enumValueIndex = (int)sizeClass;
            SerializedProperty mastery = so.FindProperty("mastery");
            mastery.arraySize = 1;
            mastery.GetArrayElementAtIndex(0).FindPropertyRelative("element").enumValueIndex = (int)Element.Shadow;
            mastery.GetArrayElementAtIndex(0).FindPropertyRelative("value").intValue = 100;
            so.ApplyModifiedPropertiesWithoutUndo();
            return def;
        }

        private static MoveDef MakeMoveDef(string id, Element element, MoveShape shape)
        {
            var move = ScriptableObject.CreateInstance<MoveDef>();
            var so = new SerializedObject(move);
            so.FindProperty("id").stringValue = id;
            so.FindProperty("element").enumValueIndex = (int)element;
            so.FindProperty("shape").enumValueIndex = (int)shape;
            so.FindProperty("baseRangeMm").intValue = 4000;
            so.ApplyModifiedPropertiesWithoutUndo();
            return move;
        }
#endif

        private static object Field(object obj, string name) =>
            obj.GetType().GetField(name, PrivateInstance)?.GetValue(obj);
    }
}
