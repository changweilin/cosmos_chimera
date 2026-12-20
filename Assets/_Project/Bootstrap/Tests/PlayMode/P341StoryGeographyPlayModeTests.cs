#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.Capture;
using Cosmimera.Combat;
using Cosmimera.Creatures;
using Cosmimera.GameData;
using Cosmimera.Lobby;
using Cosmimera.Save;
using Cosmimera.WorldGen;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

namespace Cosmimera.Bootstrap.Tests
{
    /// <summary>
    /// End-to-end PlayMode verification for P3-41:
    /// - South Pole #9 Singularity Dome ~1.25 R silhouette, shadow-passage portal, 10-trial lock,
    ///   ADR-0011 3-stage interior scene, barrier progression, and Silent Canopy dissipation after Ch.07.
    /// - Cradle Moon Observation Hill [O], Star-Sea Forge Plaza [F] with starter pedestals,
    ///   Ancient Star Gate ((G)) travel to Mother Planet #1, and Loop 1 Silent Canopy visibility.
    /// </summary>
    public sealed class P341StoryGeographyPlayModeTests
    {
        private const string Copy = "Assets/_Project/Data/Copy/";
        private readonly List<GameObject> _live = new List<GameObject>();
        private readonly List<UnityEngine.Object> _createdAssets = new List<UnityEngine.Object>();
        private string _tempDir;

        private static T Load<T>(string path) where T : UnityEngine.Object
        {
            var a = AssetDatabase.LoadAssetAtPath<T>(path);
            Assert.That(a, Is.Not.Null, path);
            return a;
        }

        [SetUp]
        public void SetUp()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "cosmimera_p341_pm_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _live)
            {
                if (go != null) UnityEngine.Object.DestroyImmediate(go);
            }
            _live.Clear();
            foreach (UnityEngine.Object obj in _createdAssets)
            {
                if (obj != null) UnityEngine.Object.DestroyImmediate(obj);
            }
            _createdAssets.Clear();
            if (!string.IsNullOrEmpty(_tempDir) && Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, true);
            }
        }

        private (GameDatabase db, DemoCopy copy, CombatBalance balance, Progression progression, MaterialDrops drops,
            EnvMaterials env, InputActionAsset actions, List<CreatureDef> wild, List<CreatureDef> starters,
            PlanetTypeDef verdant, PlanetTypeDef cradle) LoadFixtures()
        {
            var db = Load<GameDatabase>("Assets/_Project/Data/GameDatabase.asset");
            var copy = new DemoCopy("zh-TW",
                Load<TextAsset>(Copy + "strings.json").text,
                Load<TextAsset>(Copy + "names.json").text,
                Load<TextAsset>(Copy + "affixes.json").text,
                Load<TextAsset>(Copy + "region-themes.json").text,
                Load<TextAsset>(Copy + "quest-templates.json").text,
                Load<TextAsset>(Copy + "boss-epithets.json").text);
            string balanceText = Load<TextAsset>(Copy + "balance.json").text;
            var balance = CombatBalance.FromJson(balanceText);
            var progression = Progression.FromJson(balanceText);
            var drops = MaterialDrops.FromJson(balanceText);
            var env = EnvMaterials.FromJson(Load<TextAsset>(Copy + "env-materials.json").text);
            var actions = Load<InputActionAsset>("Assets/_Project/Settings/Input/InputSystem_Actions.inputactions");

            var wild = new List<CreatureDef>();
            var starters = new List<CreatureDef>();
            PlanetTypeDef verdant = null;
            PlanetTypeDef cradle = null;
            foreach (GameDef d in db.All)
            {
                if (d is CreatureDef c)
                {
                    if (c.LineId.StartsWith("starter_", StringComparison.Ordinal))
                    {
                        if (c.Stage == CreatureStage.Juvenile) starters.Add(c);
                    }
                    else
                    {
                        wild.Add(c);
                    }
                }
                else if (d is PlanetTypeDef t)
                {
                    if (t.Id == "verdant_planet") verdant = t;
                    else if (t.Id == "cradle_planet") cradle = t;
                }
            }

            if (cradle == null)
            {
                cradle = ScriptableObject.CreateInstance<PlanetTypeDef>();
                _createdAssets.Add(cradle);
                var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                typeof(GameDef).GetField("id", flags)?.SetValue(cradle, "cradle_planet");
                typeof(PlanetTypeDef).GetField("terrainTags", flags)?.SetValue(
                    cradle, new List<string> { "forest", "river_valley", "plateau" });
                typeof(PlanetTypeDef).GetField("elementBias", flags)?.SetValue(
                    cradle, new List<Element> { Element.Wood, Element.Water, Element.Wind });
            }

            return (db, copy, balance, progression, drops, env, actions, wild, starters, verdant, cradle);
        }

        private static IEnumerator WaitForSessionStart(RunSession session)
        {
            float deadline = Time.realtimeSinceStartup + 60f;
            while (!session.StartedForTests && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }
            Assert.That(session.StartedForTests, Is.True, "RunSession did not finish startup within timeout");
        }

        [UnityTest]
        public IEnumerator P3_41_SingularityDome_silhouette_portal_gate_three_stage_interior_and_silent_canopy_dissipation()
        {
            var f = LoadFixtures();
            CreatureDef starter = f.starters[0];
            var save = new LobbySave();
            save.Add(starter.Id, VesselKind.TalismanCard, 0);
            save.CompleteTutorial("ye_chengxi", "luo_en", "star_blaze_foal", "yumori_sumiha", "moon_night_pup");
            string savePath = Path.Combine(_tempDir, "slot_dome.json");
            save.Write(savePath);
            MainWorldServices services = MainWorldServices.CreateForTests(save, savePath, f.db, f.progression);

            const float radius = 640f;
            var go = new GameObject("P341_DomeSession");
            _live.Add(go);
            var session = go.AddComponent<RunSession>();
            session.Configure(
                f.copy,
                f.balance,
                f.actions,
                Load<Material>("Assets/_Project/Bootstrap/SandboxTerrain.mat"),
                new RunSetup
                {
                    PlanetType = f.verdant,
                    Seed = LobbyPlanet.Seed,
                    Radius = radius,
                    BossStage = CreatureStage.Juvenile,
                    Party = new List<CreatureDef> { starter },
                    PartyIds = new List<int> { save.Party[0] },
                    PartyExp = new List<int> { save.Get(save.Party[0]).Exp },
                    Progression = f.progression,
                    Materials = f.drops,
                    EnvMaterials = f.env,
                    Database = f.db,
                    Owned = new List<OwnedCreature>(save.Owned),
                    IsLobbyPlanet = true,
                    TutorialDone = true,
                    FriendId = "luo_en",
                    RivalId = "yumori_sumiha",
                    Services = services,
                },
                f.wild,
                _ => { },
                Load<Shader>("Assets/_Project/Art/Shaders/ToonTerrain.shader"),
                Load<Shader>("Assets/_Project/Art/Shaders/ToonOutlined.shader"),
                Load<Shader>("Assets/_Project/Art/Shaders/Stars.shader"));

            yield return WaitForSessionStart(session);

            // 1. Silhouette hangs at ~1.25 R, portal sits near #9, Silent Canopy is active in Loop 1.
            Assert.That(session.SingularityDomeConfiguredForTests, Is.True);
            Assert.That(session.SingularityDomeSilhouetteRootForTests, Is.Not.Null);
            Assert.That(session.SingularityDomePortalRootForTests, Is.Not.Null);
            float silDist = session.SingularityDomeSilhouetteRootForTests.transform.position.magnitude;
            Assert.That(silDist, Is.EqualTo(radius * 1.25f).Within(1f));
            Assert.That(session.SilentCanopyTargetForTests, Is.EqualTo(1f));
            yield return null;
            Assert.That(Shader.GetGlobalVector("_CosmiSilentCanopy").x, Is.GreaterThan(0f),
                "Silent Canopy shader global must be uploaded on Loop 1 Mother Planet");

            // 2. Locked before completing all 10 trials.
            Assert.That(session.EnterSingularityDomeForTests(), Is.False);
            Assert.That(session.SingularityDomeInsideForTests, Is.False);

            // 3. Complete all 10 trials -> portal unlocks -> enter independent ADR-0011 interior scene.
            LobbySave unlocked = services.Save.Clone();
            foreach (AdvancedTerrainSpec spec in AdvancedTerrains.All)
            {
                unlocked.RecordTrialCompleted(spec.Id);
            }
            Assert.That(services.CommitSave(unlocked, out _), Is.True);

            Assert.That(session.EnterSingularityDomeForTests(), Is.True);
            Assert.That(session.SingularityDomeInsideForTests, Is.True);
            Assert.That(session.SingularityDomeInteriorRootForTests, Is.Not.Null);
            Assert.That(session.SingularityDomeInteriorRootForTests.activeSelf, Is.True);
            Assert.That(session.SilentCanopyTargetForTests, Is.EqualTo(0f), "Silent Canopy must suppress indoors");
            yield return null;

            // 4. Stage gating & progression inside dome: Phase 2 locked before Phase 1, then Phase 1 -> 2 -> 3 -> NG+!
            Assert.That(session.TriggerSingularityDomeStageForTests(SingularityDomeStage.InnerVault), Is.True);
            Assert.That(session.ServiceOverlayOpenForTests, Is.False,
                "InnerVault encounter overlay must not open before Phase 1 is cleared");

            BlackHoleEncounterPlan p1 = session.EvaluateBlackHoleBattleAtSettlement(8);
            Assert.That(p1.BattleId, Is.EqualTo(BlackHoleCoreBattleId.SingularityPalace_Phase1_OuterCurtain));
            Assert.That(session.CompleteBlackHoleBattle(p1), Is.True);

            BlackHoleEncounterPlan p2 = session.EvaluateBlackHoleBattleAtSettlement(8);
            Assert.That(p2.BattleId, Is.EqualTo(BlackHoleCoreBattleId.SingularityPalace_Phase2_InnerVault));
            Assert.That(session.CompleteBlackHoleBattle(p2), Is.True);

            BlackHoleEncounterPlan p3 = session.EvaluateBlackHoleBattleAtSettlement(8);
            Assert.That(p3.BattleId, Is.EqualTo(BlackHoleCoreBattleId.SingularityPalace_Phase3_ChessboardFinale));
            Assert.That(session.CompleteBlackHoleBattle(p3), Is.True);
            Assert.That(services.Save.NgPlusUnlocked, Is.True);

            // 5. Exit dome -> back to surface, and Silent Canopy remains permanently dissipated (0f)!
            Assert.That(session.ExitSingularityDomeForTests(), Is.True);
            Assert.That(session.SingularityDomeInsideForTests, Is.False);
            Assert.That(session.SilentCanopyTargetForTests, Is.EqualTo(0f), "Silent Canopy must dissipate after Ch.07 finale");
        }

        [UnityTest]
        public IEnumerator P3_41_CradleMoon_forge_plaza_observation_hill_ancient_star_gate_and_canopy()
        {
            var f = LoadFixtures();
            const float radius = 320f;

            // 1. Beginner quest StarterSelect: verify [O], [F], ((G)), pedestal alignment, and Loop 1 canopy.
            var goBq = new GameObject("P341_CradleBeginner");
            _live.Add(goBq);
            var bqSession = goBq.AddComponent<RunSession>();
            bqSession.Configure(
                f.copy,
                f.balance,
                f.actions,
                Load<Material>("Assets/_Project/Bootstrap/SandboxTerrain.mat"),
                new RunSetup
                {
                    PlanetType = f.cradle,
                    Seed = 20261117UL,
                    Radius = radius,
                    BossStage = CreatureStage.Juvenile,
                    Party = new List<CreatureDef>(),
                    PartyIds = new List<int>(),
                    PartyExp = new List<int>(),
                    Progression = f.progression,
                    Materials = f.drops,
                    EnvMaterials = f.env,
                    Database = f.db,
                    IsBeginnerQuest = true,
                    InitialBeginnerStage = BeginnerQuestStage.StarterSelect,
                    StarterChoices = f.starters.GetRange(0, math.min(3, f.starters.Count)),
                    FriendId = "luo_en",
                    RivalId = "yumori_sumiha",
                },
                f.wild,
                _ => { },
                Load<Shader>("Assets/_Project/Art/Shaders/ToonTerrain.shader"),
                Load<Shader>("Assets/_Project/Art/Shaders/ToonOutlined.shader"),
                Load<Shader>("Assets/_Project/Art/Shaders/Stars.shader"));

            yield return WaitForSessionStart(bqSession);

            CradleLandmarksPlan plan = bqSession.CradleLandmarksPlanForTests;
            Assert.That(plan, Is.Not.Null);
            Assert.That(bqSession.CradleForgePlazaRootForTests, Is.Not.Null);
            Assert.That(bqSession.CradleObservationHillRootForTests, Is.Not.Null);
            Assert.That(bqSession.CradleAncientStarGateRootForTests, Is.Not.Null);
            Assert.That(plan.StarterPedestalDirections.Count, Is.EqualTo(3));

            float hillDist = math.acos(math.clamp(math.dot(plan.VillageCenter, plan.ObservationHill.Direction), -1f, 1f)) * radius;
            float gateDist = math.acos(math.clamp(math.dot(plan.VillageCenter, plan.AncientStarGate.Direction), -1f, 1f)) * radius;
            Assert.That(hillDist, Is.LessThan(CradleLandmarksPlanner.VillageBoundaryLockRadiusM));
            Assert.That(gateDist, Is.GreaterThan(CradleLandmarksPlanner.VillageBoundaryLockRadiusM));
            Assert.That(bqSession.SilentCanopyTargetForTests, Is.EqualTo(1f));

            UnityEngine.Object.DestroyImmediate(goBq);
            _live.Remove(goBq);
            yield return null;

            // 2. Overworld Cradle Moon (tutorial complete): interacting with Ancient Star Gate travels to Mother Planet #1.
            RunOutcome capturedOutcome = null;
            var goOw = new GameObject("P341_CradleOverworld");
            _live.Add(goOw);
            var owSession = goOw.AddComponent<RunSession>();
            owSession.Configure(
                f.copy,
                f.balance,
                f.actions,
                Load<Material>("Assets/_Project/Bootstrap/SandboxTerrain.mat"),
                new RunSetup
                {
                    PlanetType = f.cradle,
                    Seed = 20261117UL,
                    Radius = radius,
                    BossStage = CreatureStage.Juvenile,
                    Party = new List<CreatureDef> { f.starters[0] },
                    PartyIds = new List<int> { 1 },
                    PartyExp = new List<int> { 0 },
                    Progression = f.progression,
                    Materials = f.drops,
                    EnvMaterials = f.env,
                    Database = f.db,
                    IsBeginnerQuest = false,
                    TutorialDone = true,
                },
                f.wild,
                outcome => capturedOutcome = outcome,
                Load<Shader>("Assets/_Project/Art/Shaders/ToonTerrain.shader"),
                Load<Shader>("Assets/_Project/Art/Shaders/ToonOutlined.shader"),
                Load<Shader>("Assets/_Project/Art/Shaders/Stars.shader"));

            yield return WaitForSessionStart(owSession);

            Assert.That(owSession.InteractCradleLandmarkForTests(CradleLandmarkKind.AncientStarGate), Is.True);
            Assert.That(owSession.EndedForTests, Is.True);
            Assert.That(capturedOutcome, Is.Not.Null);
            Assert.That(capturedOutcome.TravelToLobbyPlanet, Is.True);
        }

        [UnityTest]
        public IEnumerator P3_41_BlackHoleStrongholds_bronze_plaza_and_settlement_story_props_lifecycle()
        {
            var f = LoadFixtures();
            CreatureDef starter = f.starters[0];
            var save = new LobbySave();
            save.Add(starter.Id, VesselKind.TalismanCard, 0);
            save.CompleteTutorial("ye_chengxi", "luo_en", "star_blaze_foal", "yumori_sumiha", "moon_night_pup");
            string savePath = Path.Combine(_tempDir, "slot_strongholds.json");
            save.Write(savePath);
            MainWorldServices services = MainWorldServices.CreateForTests(save, savePath, f.db, f.progression);

            const float radius = 640f;
            var go = new GameObject("P341_StrongholdsSession");
            _live.Add(go);
            var session = go.AddComponent<RunSession>();
            session.Configure(
                f.copy,
                f.balance,
                f.actions,
                Load<Material>("Assets/_Project/Bootstrap/SandboxTerrain.mat"),
                new RunSetup
                {
                    PlanetType = f.verdant,
                    Seed = LobbyPlanet.Seed,
                    Radius = radius,
                    BossStage = CreatureStage.Juvenile,
                    Party = new List<CreatureDef> { starter },
                    PartyIds = new List<int> { save.Party[0] },
                    PartyExp = new List<int> { save.Get(save.Party[0]).Exp },
                    Progression = f.progression,
                    Materials = f.drops,
                    EnvMaterials = f.env,
                    Database = f.db,
                    Owned = new List<OwnedCreature>(save.Owned),
                    IsLobbyPlanet = true,
                    TutorialDone = true,
                    FriendId = "luo_en",
                    RivalId = "yumori_sumiha",
                    Services = services,
                },
                f.wild,
                _ => { },
                Load<Shader>("Assets/_Project/Art/Shaders/ToonTerrain.shader"),
                Load<Shader>("Assets/_Project/Art/Shaders/ToonOutlined.shader"),
                Load<Shader>("Assets/_Project/Art/Shaders/Stars.shader"));

            yield return WaitForSessionStart(session);

            // 1. Plan & surface visuals created for 4 strongholds, #3 Bronze Charter Plaza, and 9x2 settlement props.
            MotherPlanetStoryPlan plan = session.StoryStrongholdsPlanForTests;
            Assert.That(plan, Is.Not.Null);
            Assert.That(plan.Strongholds.Count, Is.EqualTo(4));
            foreach (BlackHoleStrongholdKind kind in Enum.GetValues(typeof(BlackHoleStrongholdKind)))
            {
                Assert.That(session.StrongholdPortalRootForTests(kind), Is.Not.Null, kind.ToString());
            }

            Assert.That(session.BronzeCharterPlazaRootForTests, Is.Not.Null);
            Assert.That(session.BronzeCharterAstrolabeRootForTests, Is.Not.Null);
            Assert.That(session.BronzeCharterAstrolabeRootForTests.activeSelf, Is.False, "Astrolabe stays dormant in Loop 1.");

            for (int i = 0; i < StoryStrongholdsPlanner.MotherSettlementCount; i++)
            {
                Assert.That(session.BlockadePropRootForTests(i), Is.Not.Null, $"Blockade S{i + 1}");
                Assert.That(session.BlockadeActiveVisualForTests(i).activeSelf, Is.True, $"Blockade S{i + 1} enforced in Loop 1");
                Assert.That(session.CivilHiddenPointRootForTests(i), Is.Not.Null, $"HiddenPoint S{i + 1}");
            }

            // 2. Locked strongholds refuse entry before prerequisites.
            Assert.That(session.EnterStrongholdForTests(BlackHoleStrongholdKind.ThousandTonPressYard), Is.False);
            Assert.That(session.EnterStrongholdForTests(BlackHoleStrongholdKind.InkTideArchiveVault), Is.False);
            Assert.That(session.EnterStrongholdForTests(BlackHoleStrongholdKind.CrimsonHornBastion), Is.False);
            Assert.That(session.StrongholdInsideForTests, Is.False);

            // 3. Interact with #3 Bronze Charter Plaza, blockade prop, and civil hidden point on surface.
            Assert.That(session.InteractBronzeCharterPlazaForTests(), Is.True);
            Assert.That(session.InteractStoryPropForTests(SettlementStoryPropKind.BlockadeProp, 0), Is.True);
            Assert.That(session.InteractStoryPropForTests(SettlementStoryPropKind.CivilHiddenPoint, 2), Is.True);

            // 4. Enter SilentRelayCellar (unlocked by TutorialDone), verify interior switching, trigger boss altar, exit cleanly.
            Assert.That(session.EnterStrongholdForTests(BlackHoleStrongholdKind.SilentRelayCellar), Is.True);
            Assert.That(session.StrongholdInsideForTests, Is.True);
            Assert.That(session.ActiveStrongholdKindForTests, Is.EqualTo(BlackHoleStrongholdKind.SilentRelayCellar));
            Assert.That(session.StrongholdInteriorRootForTests, Is.Not.Null);
            Assert.That(session.StrongholdInteriorRootForTests.activeSelf, Is.True);
            Assert.That(session.SilentCanopyTargetForTests, Is.EqualTo(0f), "Silent Canopy hidden indoors.");
            Assert.That(session.TriggerStrongholdBossForTests(), Is.True);
            yield return null;

            Assert.That(session.ExitStrongholdForTests(), Is.True);
            Assert.That(session.StrongholdInsideForTests, Is.False);
            Assert.That(session.ActiveStrongholdKindForTests, Is.Null);
            Assert.That(session.StrongholdInteriorRootForTests, Is.Null);
            Assert.That(session.SilentCanopyTargetForTests, Is.EqualTo(1f), "Silent Canopy restored on surface.");

            // 5. Completing the Ch.07 finale / NG+ unlock awakens #3 Sky Astrolabe and lifts all 9 settlement blockades.
            session.CompleteRivalFinale();
            yield return null;

            Assert.That(session.BronzeCharterAstrolabeRootForTests.activeSelf, Is.True, "Astrolabe awakens after Ch.07 finale.");
            for (int i = 0; i < StoryStrongholdsPlanner.MotherSettlementCount; i++)
            {
                Assert.That(session.BlockadeActiveVisualForTests(i).activeSelf, Is.False, $"Blockade S{i + 1} lifted after finale");
            }
            Assert.That(StoryStrongholdsPlanner.CanEnterStronghold(
                BlackHoleStrongholdKind.CrimsonHornBastion, false, false, 0, false, true), Is.True,
                "NG+ unlocks CrimsonHornBastion.");
            Assert.That(session.EnterStrongholdForTests(BlackHoleStrongholdKind.InkTideArchiveVault), Is.True,
                "NG+ unlocks InkTideArchiveVault (#3, within 90 deg of #2).");
            Assert.That(session.ExitStrongholdForTests(), Is.True);
        }
    }
}
#endif
