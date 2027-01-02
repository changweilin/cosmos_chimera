#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.Combat;
using Cosmimera.Core.Random;
using Cosmimera.Creatures;
using Cosmimera.GameData;
using Unity.Mathematics;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

namespace Cosmimera.Bootstrap.Tests
{
    public sealed class BeginnerQuestPlayModeTests
    {
        private const string Copy = "Assets/_Project/Data/Copy/";

        private static T Load<T>(string path) where T : Object
        {
            var a = AssetDatabase.LoadAssetAtPath<T>(path);
            Assert.That(a, Is.Not.Null, path);
            return a;
        }

        [UnityTest]
        public IEnumerator Stage4_friend_1v1_loss_heals_grants_supplies_and_continues_to_stage5()
        {
            RunOutcome outcome = null;
            var db = Load<GameDatabase>("Assets/_Project/Data/GameDatabase.asset");
            var copy = new DemoCopy("zh-TW", Load<TextAsset>(Copy + "strings.json").text,
                Load<TextAsset>(Copy + "names.json").text, Load<TextAsset>(Copy + "affixes.json").text,
                Load<TextAsset>(Copy + "region-themes.json").text, Load<TextAsset>(Copy + "quest-templates.json").text,
                Load<TextAsset>(Copy + "boss-epithets.json").text);
            CombatBalance balance = CombatBalance.FromJson(Load<TextAsset>(Copy + "balance.json").text);
            Progression progression = Progression.FromJson(Load<TextAsset>(Copy + "balance.json").text);
            var actions = Load<InputActionAsset>("Assets/_Project/Settings/Input/InputSystem_Actions.inputactions");

            var wild = new List<CreatureDef>();
            CreatureDef sun = null, moon = null, star = null;
            PlanetTypeDef planetType = null;
            foreach (GameDef d in db.All)
            {
                if (d is CreatureDef c)
                {
                    if (c.Stage == CreatureStage.Juvenile && c.LineId == "starter_sun_line") sun = c;
                    else if (c.Stage == CreatureStage.Juvenile && c.LineId == "starter_moon_line") moon = c;
                    else if (c.Stage == CreatureStage.Juvenile && c.LineId == "starter_star_line") star = c;
                    else if (!c.LineId.StartsWith("starter_")) wild.Add(c);
                }
                else if (d is PlanetTypeDef t && (planetType == null || t.Id == "verdant_planet"))
                {
                    planetType = t;
                }
            }

            var go = new GameObject("BeginnerQuestLossRun");
            var session = go.AddComponent<RunSession>();
            try
            {
                int starterExp = progression.XpThreshold(progression.StarterLevel);
                session.Configure(copy, balance, actions,
                    Load<Material>("Assets/_Project/Bootstrap/SandboxTerrain.mat"),
                    new RunSetup
                    {
                        PlanetType = planetType,
                        Seed = DemoGame.BeginnerQuestSeed,
                        Radius = 320f,
                        BossStage = CreatureStage.Juvenile,
                        Party = new List<CreatureDef> { sun },
                        PartyIds = new List<int> { 1 },
                        PartyExp = new List<int> { starterExp },
                        Progression = progression,
                        Materials = MaterialDrops.FromJson(Load<TextAsset>(Copy + "balance.json").text),
                        EnvMaterials = EnvMaterials.FromJson(Load<TextAsset>(Copy + "env-materials.json").text),
                        IsBeginnerQuest = true,
                        FriendId = "luo_en",
                        FriendStarter = star,
                        RivalId = "yumori_sumiha",
                        RivalStarter = moon,
                        PlayerStarterVessel = VesselKind.GlassBead,
                    }, wild, o => outcome = o,
                    Load<Shader>("Assets/_Project/Art/Shaders/ToonTerrain.shader"),
                    Load<Shader>("Assets/_Project/Art/Shaders/ToonOutlined.shader"),
                    Load<Shader>("Assets/_Project/Art/Shaders/Stars.shader"));

                float deadline = Time.realtimeSinceStartup + 60f;
                while (!session.StartedForTests && Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                }

                Assert.That(session.StartedForTests, Is.True);
                Assert.That(session.BeginnerTrackerForTests.Stage, Is.EqualTo(BeginnerQuestStage.FriendBattleTutorial));
                Assert.That(session.BeginnerFriendBattleTrainerIdForTests, Is.GreaterThanOrEqualTo(0));
                Assert.That(session.VesselForTests, Is.EqualTo(VesselKind.GlassBead));

                // Lose Stage 4 by fainting the player's starter.
                Kill(session, balance, session.PartyUnitsForTests[0]);
                session.StepCombatForTests();

                Assert.That(session.EndedForTests, Is.False, "Stage 4 loss must continue rather than end the run");
                Assert.That(outcome, Is.Null);
                Assert.That(session.BeginnerTrackerForTests.Stage, Is.EqualTo(BeginnerQuestStage.FriendFieldTutorial));
                Assert.That(session.BeginnerTrackerForTests.FriendBattleWon, Is.False);
                Assert.That(session.BeginnerVesselsRemainingForTests, Is.EqualTo(0), "capture items are granted when the capture step starts");
                Assert.That(session.BeginnerHealFoodCountForTests, Is.EqualTo(BeginnerQuestRules.TutorialHealGrantCount));
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [UnityTest]
        public IEnumerator Full_beginner_quest_stage4_win_stage5_steps_stage6_wipeout_and_2v2_victory()
        {
            RunOutcome outcome = null;
            var db = Load<GameDatabase>("Assets/_Project/Data/GameDatabase.asset");
            var copy = new DemoCopy("zh-TW", Load<TextAsset>(Copy + "strings.json").text,
                Load<TextAsset>(Copy + "names.json").text, Load<TextAsset>(Copy + "affixes.json").text,
                Load<TextAsset>(Copy + "region-themes.json").text, Load<TextAsset>(Copy + "quest-templates.json").text,
                Load<TextAsset>(Copy + "boss-epithets.json").text);
            CombatBalance balance = CombatBalance.FromJson(Load<TextAsset>(Copy + "balance.json").text);
            Progression progression = Progression.FromJson(Load<TextAsset>(Copy + "balance.json").text);
            var actions = Load<InputActionAsset>("Assets/_Project/Settings/Input/InputSystem_Actions.inputactions");

            var wild = new List<CreatureDef>();
            CreatureDef sun = null, moon = null, star = null;
            PlanetTypeDef planetType = null;
            foreach (GameDef d in db.All)
            {
                if (d is CreatureDef c)
                {
                    if (c.Stage == CreatureStage.Juvenile && c.LineId == "starter_sun_line") sun = c;
                    else if (c.Stage == CreatureStage.Juvenile && c.LineId == "starter_moon_line") moon = c;
                    else if (c.Stage == CreatureStage.Juvenile && c.LineId == "starter_star_line") star = c;
                    else if (!c.LineId.StartsWith("starter_")) wild.Add(c);
                }
                else if (d is PlanetTypeDef t && (planetType == null || t.Id == "verdant_planet"))
                {
                    planetType = t;
                }
            }

            var go = new GameObject("BeginnerQuestFullRun");
            var session = go.AddComponent<RunSession>();
            try
            {
                int starterExp = progression.XpThreshold(progression.StarterLevel);
                session.Configure(copy, balance, actions,
                    Load<Material>("Assets/_Project/Bootstrap/SandboxTerrain.mat"),
                    new RunSetup
                    {
                        PlanetType = planetType,
                        Seed = DemoGame.BeginnerQuestSeed,
                        Radius = 320f,
                        BossStage = CreatureStage.Juvenile,
                        Party = new List<CreatureDef> { sun },
                        PartyIds = new List<int> { 1 },
                        PartyExp = new List<int> { starterExp },
                        Progression = progression,
                        Materials = MaterialDrops.FromJson(Load<TextAsset>(Copy + "balance.json").text),
                        EnvMaterials = EnvMaterials.FromJson(Load<TextAsset>(Copy + "env-materials.json").text),
                        IsBeginnerQuest = true,
                        FriendId = "luo_en",
                        FriendStarter = star,
                        RivalId = "yumori_sumiha",
                        RivalStarter = moon,
                        PlayerStarterVessel = VesselKind.GlassBead,
                    }, wild, o => outcome = o,
                    Load<Shader>("Assets/_Project/Art/Shaders/ToonTerrain.shader"),
                    Load<Shader>("Assets/_Project/Art/Shaders/ToonOutlined.shader"),
                    Load<Shader>("Assets/_Project/Art/Shaders/Stars.shader"));

                float deadline = Time.realtimeSinceStartup + 60f;
                while (!session.StartedForTests && Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                }

                Assert.That(session.StartedForTests, Is.True);

                // Stage 4 win: faint friend's opponent.
                int friendOppId = session.BeginnerFriendOpponentUnitIdForTests;
                Assert.That(friendOppId, Is.GreaterThanOrEqualTo(0));
                Kill(session, balance, friendOppId);
                session.StepCombatForTests();

                Assert.That(session.BeginnerTrackerForTests.Stage, Is.EqualTo(BeginnerQuestStage.FriendFieldTutorial));
                Assert.That(session.BeginnerTrackerForTests.FriendBattleWon, Is.True);

                // Stage 5: heal -> adventure -> capture -> thermal -> lair.
                session.CompleteThroughCaptureForTests();
                yield return RideTutorialThermal(session);
                Assert.That(session.BeginnerTrackerForTests.FieldStep, Is.EqualTo(BeginnerFieldStep.ReachBossLair));

                // Stage 6: Boss + Rival vs Player + Friend (2vs2).
                session.TriggerBeginnerBoss2v2ForTests();
                Assert.That(session.BeginnerTrackerForTests.Stage, Is.EqualTo(BeginnerQuestStage.BossAndRival2v2));
                Assert.That(session.BeginnerBossTrainerIdForTests, Is.GreaterThanOrEqualTo(0));
                Assert.That(session.BeginnerFriendAllyUnitIdForTests, Is.GreaterThanOrEqualTo(0));
                Assert.That(session.BeginnerBossUnitIdForTests, Is.GreaterThanOrEqualTo(0));
                Assert.That(session.BeginnerRivalUnitIdForTests, Is.GreaterThanOrEqualTo(0));

                // Wipeout during Stage 6 recovers at camp without ending the run.
                Kill(session, balance, session.PartyUnitsForTests[0]);
                session.StepCombatForTests();
                Assert.That(session.EndedForTests, Is.False);
                Assert.That(session.BeginnerTrackerForTests.Stage, Is.EqualTo(BeginnerQuestStage.FriendFieldTutorial));
                Assert.That(session.BeginnerTrackerForTests.FieldStep, Is.EqualTo(BeginnerFieldStep.ReachBossLair));

                // Re-trigger Stage 6 and defeat both Boss and Rival.
                session.TriggerBeginnerBoss2v2ForTests();
                Assert.That(session.BeginnerTrackerForTests.Stage, Is.EqualTo(BeginnerQuestStage.BossAndRival2v2));
                Kill(session, balance, session.BeginnerBossUnitIdForTests);
                Kill(session, balance, session.BeginnerRivalUnitIdForTests);
                session.StepCombatForTests();

                Assert.That(session.EndedForTests, Is.True);
                Assert.That(outcome, Is.Not.Null);
                Assert.That(outcome.Victory, Is.True);
                Assert.That(outcome.Captured.Count, Is.GreaterThanOrEqualTo(1), "juvenile BOSS must be captured on Stage 6 victory");
                Assert.That(session.BeginnerTrackerForTests.Stage, Is.EqualTo(BeginnerQuestStage.MainWorldLobby));
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [UnityTest]
        public IEnumerator Village_tour_locks_boundary_spawns_three_starters_and_starts_stage4_on_confirm()
        {
            RunOutcome outcome = null;
            var db = Load<GameDatabase>("Assets/_Project/Data/GameDatabase.asset");
            var copy = new DemoCopy("zh-TW", Load<TextAsset>(Copy + "strings.json").text,
                Load<TextAsset>(Copy + "names.json").text, Load<TextAsset>(Copy + "affixes.json").text,
                Load<TextAsset>(Copy + "region-themes.json").text, Load<TextAsset>(Copy + "quest-templates.json").text,
                Load<TextAsset>(Copy + "boss-epithets.json").text);
            CombatBalance balance = CombatBalance.FromJson(Load<TextAsset>(Copy + "balance.json").text);
            Progression progression = Progression.FromJson(Load<TextAsset>(Copy + "balance.json").text);
            var actions = Load<InputActionAsset>("Assets/_Project/Settings/Input/InputSystem_Actions.inputactions");

            var wild = new List<CreatureDef>();
            CreatureDef sun = null, moon = null, star = null;
            PlanetTypeDef planetType = null;
            foreach (GameDef d in db.All)
            {
                if (d is CreatureDef c)
                {
                    if (c.Stage == CreatureStage.Juvenile && c.LineId == "starter_sun_line") sun = c;
                    else if (c.Stage == CreatureStage.Juvenile && c.LineId == "starter_moon_line") moon = c;
                    else if (c.Stage == CreatureStage.Juvenile && c.LineId == "starter_star_line") star = c;
                    else if (!c.LineId.StartsWith("starter_")) wild.Add(c);
                }
                else if (d is PlanetTypeDef t && (planetType == null || t.Id == "verdant_planet"))
                {
                    planetType = t;
                }
            }

            var go = new GameObject("BeginnerVillageTourRun");
            var session = go.AddComponent<RunSession>();
            try
            {
                session.Configure(copy, balance, actions,
                    Load<Material>("Assets/_Project/Bootstrap/SandboxTerrain.mat"),
                    new RunSetup
                    {
                        PlanetType = planetType,
                        Seed = DemoGame.BeginnerQuestSeed,
                        Radius = 320f,
                        BossStage = CreatureStage.Juvenile,
                        Party = new List<CreatureDef>(),
                        PartyIds = new List<int>(),
                        PartyExp = new List<int>(),
                        Progression = progression,
                        Materials = MaterialDrops.FromJson(Load<TextAsset>(Copy + "balance.json").text),
                        EnvMaterials = EnvMaterials.FromJson(Load<TextAsset>(Copy + "env-materials.json").text),
                        IsBeginnerQuest = true,
                        InitialBeginnerStage = BeginnerQuestStage.FriendWorldIntro,
                        StarterChoices = new[] { sun, moon, star },
                        PlayerCharacterId = "ye_chengxi",
                        FriendId = "luo_en",
                        RivalId = "yumori_sumiha",
                        PlayerStarterVessel = VesselKind.GlassBead,
                    }, wild, o => outcome = o,
                    Load<Shader>("Assets/_Project/Art/Shaders/ToonTerrain.shader"),
                    Load<Shader>("Assets/_Project/Art/Shaders/ToonOutlined.shader"),
                    Load<Shader>("Assets/_Project/Art/Shaders/Stars.shader"));

                float deadline = Time.realtimeSinceStartup + 60f;
                while (!session.StartedForTests && Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                }

                Assert.That(session.StartedForTests, Is.True);
                Assert.That(session.BeginnerTrackerForTests.Stage, Is.EqualTo(BeginnerQuestStage.FriendWorldIntro));
                Assert.That(session.BeginnerTrackerForTests.IsVillageBoundaryLocked, Is.True);
                Assert.That(session.PartyUnitsForTests.Count, Is.EqualTo(0));

                // Advance all 3 Friend village tour stops -> transitions to StarterSelect and spawns 3 pedestals.
                Assert.That(session.AdvanceBeginnerVillageTourForTests(), Is.True);
                Assert.That(session.AdvanceBeginnerVillageTourForTests(), Is.True);
                Assert.That(session.AdvanceBeginnerVillageTourForTests(), Is.True);
                Assert.That(session.BeginnerTrackerForTests.Stage, Is.EqualTo(BeginnerQuestStage.StarterSelect));
                Assert.That(session.BeginnerStarterStationCountForTests, Is.EqualTo(3));
                Assert.That(session.StarterStationUsesCreatureViewForTests(0), Is.True);
                Assert.That(session.StarterStationUsesCreatureViewForTests(1), Is.True);
                Assert.That(session.StarterStationUsesCreatureViewForTests(2), Is.True);
                Assert.That(session.OpenStarterChoiceForTests(sun), Is.True);
                Assert.That(session.ServiceOverlayOpenForTests, Is.True);

                // Confirming starter fields player's creature and launches Stage 4 friend 1vs1.
                Assert.That(session.ConfirmBeginnerStarterForTests(sun), Is.True);
                Assert.That(session.BeginnerTrackerForTests.Stage, Is.EqualTo(BeginnerQuestStage.FriendBattleTutorial));
                Assert.That(session.BeginnerTrackerForTests.IsVillageBoundaryLocked, Is.False);
                Assert.That(session.PartyUnitsForTests.Count, Is.EqualTo(1));
                Assert.That(session.BeginnerFriendBattleTrainerIdForTests, Is.GreaterThanOrEqualTo(0));
                Assert.That(session.BeginnerStarterStationCountForTests, Is.EqualTo(0));
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        private static IEnumerator RideTutorialThermal(RunSession session)
        {
            var tracker = session.BeginnerTrackerForTests;
            Assert.That(tracker.FieldStep, Is.EqualTo(BeginnerFieldStep.GrassUpdraft));
            session.TriggerBeginnerBoss2v2ForTests();
            Assert.That(session.BeginnerBossTrainerIdForTests, Is.EqualTo(-1));

            var hill = session.CradleLandmarksPlanForTests.ObservationHill;
            float3 patch = math.normalize(hill.Direction + hill.Facing * 0.005f);
            session.TeleportCharacterForTests(patch);
            session.StepCombatForTests();
            Assert.That(tracker.FieldStep, Is.EqualTo(BeginnerFieldStep.GrassUpdraft));
            session.OpenInteractForTests();
            session.OpenInteractForTests();
            Assert.That(tracker.FieldStep, Is.EqualTo(BeginnerFieldStep.GrassUpdraft));

            float deadline = Time.realtimeSinceStartup + 15f;
            while (tracker.FieldStep == BeginnerFieldStep.GrassUpdraft && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.That(tracker.FieldStep, Is.EqualTo(BeginnerFieldStep.ReachBossLair));
            Assert.That(math.distance(session.PlayerPositionForTests, session.SurfacePointForTests(patch, 0f)), Is.GreaterThan(3f));

            Vector3 mother = SkyMoon.MotherDirection(session.CradleLandmarksPlanForTests.VillageCenter, new float3(0f, 1f, 0f));
            bool sawMother = false;
            bool sawBeam = false;
            long start = session.NowMsForTests;
            while (session.NowMsForTests - start < 2700 && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
                if (Vector3.Dot(session.CameraForwardForTests, mother) > 0.98f)
                    sawMother = true;
                if (!sawMother || session.NowMsForTests - start < 1400)
                    continue;

                GameObject beam = GameObject.Find("QuestNavigationBeacon/BeaconBeam");
                if (beam == null)
                    continue;

                Vector3 center = beam.GetComponent<Renderer>().bounds.center;
                Vector3 screen = session.StormCameraForTests.WorldToViewportPoint(center);
                sawBeam |= screen.z > 0f && screen.x > 0f && screen.x < 1f && screen.y > 0f && screen.y < 1f;
            }
            Assert.That(sawMother, Is.True, "pan starts at the mother planet");
            Assert.That(sawBeam, Is.True, "pan brings the lair beacon into view");
        }

        [UnityTest]
        public IEnumerator Cradle_planet_full_onboarding_resume_phase0_and_dialogue_queue()
        {
            RunOutcome outcome = null;
            var db = Load<GameDatabase>("Assets/_Project/Data/GameDatabase.asset");
            var copy = new DemoCopy("zh-TW", Load<TextAsset>(Copy + "strings.json").text,
                Load<TextAsset>(Copy + "names.json").text, Load<TextAsset>(Copy + "affixes.json").text,
                Load<TextAsset>(Copy + "region-themes.json").text, Load<TextAsset>(Copy + "quest-templates.json").text,
                Load<TextAsset>(Copy + "boss-epithets.json").text);
            CombatBalance balance = CombatBalance.FromJson(Load<TextAsset>(Copy + "balance.json").text);
            Progression progression = Progression.FromJson(Load<TextAsset>(Copy + "balance.json").text);
            var actions = Load<InputActionAsset>("Assets/_Project/Settings/Input/InputSystem_Actions.inputactions");

            var wild = new List<CreatureDef>();
            CreatureDef sun = null, moon = null, star = null;
            foreach (GameDef d in db.All)
            {
                if (d is CreatureDef c)
                {
                    if (c.Stage == CreatureStage.Juvenile && c.LineId == "starter_sun_line") sun = c;
                    else if (c.Stage == CreatureStage.Juvenile && c.LineId == "starter_moon_line") moon = c;
                    else if (c.Stage == CreatureStage.Juvenile && c.LineId == "starter_star_line") star = c;
                    else if (!c.LineId.StartsWith("starter_")) wild.Add(c);
                }
            }

            var cradleType = ScriptableObject.CreateInstance<PlanetTypeDef>();
            const System.Reflection.BindingFlags flags =
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            typeof(GameDef).GetField("id", flags)?.SetValue(cradleType, "cradle_planet");
            typeof(PlanetTypeDef).GetField("terrainTags", flags)?.SetValue(
                cradleType, new List<string> { "forest", "river_valley", "plateau" });
            typeof(PlanetTypeDef).GetField("elementBias", flags)?.SetValue(
                cradleType, new List<Element> { Element.Wood, Element.Water, Element.Wind });

            // Phase 1: Full village tour -> starter select -> Stage 4 -> Stage 5 HealItem (phase 0) -> emit checkpoint.
            Cosmimera.Save.RunCheckpointSave savedCp = null;
            var go1 = new GameObject("CradleOnboardingRun1");
            var s1 = go1.AddComponent<RunSession>();
            try
            {
                s1.CheckpointTriggered += cp => savedCp = cp;
                s1.Configure(copy, balance, actions,
                    Load<Material>("Assets/_Project/Bootstrap/SandboxTerrain.mat"),
                    new RunSetup
                    {
                        PlanetType = cradleType,
                        Seed = DemoGame.BeginnerQuestSeed,
                        Radius = 320f,
                        BossStage = CreatureStage.Juvenile,
                        Party = new List<CreatureDef>(),
                        PartyIds = new List<int>(),
                        PartyExp = new List<int>(),
                        Progression = progression,
                        Materials = MaterialDrops.FromJson(Load<TextAsset>(Copy + "balance.json").text),
                        EnvMaterials = EnvMaterials.FromJson(Load<TextAsset>(Copy + "env-materials.json").text),
                        IsBeginnerQuest = true,
                        InitialBeginnerStage = BeginnerQuestStage.FriendWorldIntro,
                        StarterChoices = new[] { sun, moon, star },
                        PlayerCharacterId = "ye_chengxi",
                        FriendId = "luo_en",
                        RivalId = "yumori_sumiha",
                        PlayerStarterVessel = VesselKind.GlassBead,
                    }, wild, _ => { },
                    Load<Shader>("Assets/_Project/Art/Shaders/ToonTerrain.shader"),
                    Load<Shader>("Assets/_Project/Art/Shaders/ToonOutlined.shader"),
                    Load<Shader>("Assets/_Project/Art/Shaders/Stars.shader"));

                float deadline = Time.realtimeSinceStartup + 60f;
                while (!s1.StartedForTests && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(s1.StartedForTests, Is.True);

                Assert.That(s1.AdvanceBeginnerVillageTourForTests(), Is.True);
                Assert.That(s1.AdvanceBeginnerVillageTourForTests(), Is.True);
                Assert.That(s1.AdvanceBeginnerVillageTourForTests(), Is.True);
                Assert.That(s1.ConfirmBeginnerStarterForTests(sun), Is.True);
                Assert.That(s1.BeginnerTrackerForTests.Stage, Is.EqualTo(BeginnerQuestStage.FriendBattleTutorial));

                Kill(s1, balance, s1.BeginnerFriendOpponentUnitIdForTests);
                s1.StepCombatForTests();
                Assert.That(s1.BeginnerTrackerForTests.Stage, Is.EqualTo(BeginnerQuestStage.FriendFieldTutorial));
                Assert.That(s1.BeginnerTrackerForTests.FieldStep, Is.EqualTo(BeginnerFieldStep.HealItem));
                Assert.That(s1.DialogueQueueCountForTests, Is.EqualTo(1));
                Assert.That(s1.AdvanceBeginnerDialogueForTests(), Is.True);
                Assert.That(s1.DialogueQueueCountForTests, Is.EqualTo(0));

                Assert.That(s1.TryEmitCheckpoint(Cosmimera.Save.SaveCheckpointKind.OverworldAuto), Is.True);
                Assert.That(savedCp, Is.Not.Null);
                Assert.That(savedCp.WorldKind, Is.EqualTo(Cosmimera.Save.SaveWorldKind.CradlePlanet));
                Assert.That(savedCp.BeginnerQuestPhase, Is.EqualTo(0));
            }
            finally
            {
                Object.DestroyImmediate(go1);
            }

            // Phase 2: Resume directly from the phase-0 checkpoint -> must NOT re-trigger Stage 4, must grant heal supplies.
            var go2 = new GameObject("CradleOnboardingRun2");
            var s2 = go2.AddComponent<RunSession>();
            try
            {
                int starterExp = progression.XpThreshold(progression.StarterLevel);
                s2.Configure(copy, balance, actions,
                    Load<Material>("Assets/_Project/Bootstrap/SandboxTerrain.mat"),
                    new RunSetup
                    {
                        PlanetType = cradleType,
                        Seed = savedCp.PlanetSeed,
                        Radius = 320f,
                        BossStage = CreatureStage.Juvenile,
                        Party = new List<CreatureDef> { sun },
                        PartyIds = new List<int> { 1 },
                        PartyExp = new List<int> { starterExp },
                        Progression = progression,
                        Materials = MaterialDrops.FromJson(Load<TextAsset>(Copy + "balance.json").text),
                        EnvMaterials = EnvMaterials.FromJson(Load<TextAsset>(Copy + "env-materials.json").text),
                        IsBeginnerQuest = true,
                        FriendId = "luo_en",
                        FriendStarter = star,
                        RivalId = "yumori_sumiha",
                        RivalStarter = moon,
                        PlayerStarterVessel = VesselKind.GlassBead,
                        ResumeCheckpoint = savedCp,
                    }, wild, o => outcome = o,
                    Load<Shader>("Assets/_Project/Art/Shaders/ToonTerrain.shader"),
                    Load<Shader>("Assets/_Project/Art/Shaders/ToonOutlined.shader"),
                    Load<Shader>("Assets/_Project/Art/Shaders/Stars.shader"));

                float deadline = Time.realtimeSinceStartup + 60f;
                while (!s2.StartedForTests && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(s2.StartedForTests, Is.True);
                Assert.That(s2.BeginnerTrackerForTests.Stage, Is.EqualTo(BeginnerQuestStage.FriendFieldTutorial),
                    "resuming from phase 0 checkpoint must restore Stage 5 instead of restarting Stage 4");
                Assert.That(s2.BeginnerTrackerForTests.FieldStep, Is.EqualTo(BeginnerFieldStep.HealItem));
                Assert.That(s2.BeginnerFriendBattleTrainerIdForTests, Is.EqualTo(-1));
                Assert.That(s2.BeginnerHealFoodCountForTests, Is.EqualTo(BeginnerQuestRules.TutorialHealGrantCount));

                // Complete field steps -> Stage 6 2vs2 -> confirm dialogue queue -> win.
                s2.CompleteThroughCaptureForTests();
                yield return RideTutorialThermal(s2);
                s2.TriggerBeginnerBoss2v2ForTests();
                Assert.That(s2.BeginnerTrackerForTests.Stage, Is.EqualTo(BeginnerQuestStage.BossAndRival2v2));
                Assert.That(s2.DialogueQueueCountForTests, Is.EqualTo(1), "Stage 6 intro must queue both rival and friend lines");
                Assert.That(s2.AdvanceBeginnerDialogueForTests(), Is.True);
                Assert.That(s2.DialogueQueueCountForTests, Is.EqualTo(0));

                Kill(s2, balance, s2.BeginnerBossUnitIdForTests);
                Kill(s2, balance, s2.BeginnerRivalUnitIdForTests);
                s2.StepCombatForTests();
                Assert.That(s2.EndedForTests, Is.True);
                Assert.That(outcome, Is.Not.Null);
                Assert.That(outcome.Victory, Is.True);
                Assert.That(s2.BeginnerTrackerForTests.Stage, Is.EqualTo(BeginnerQuestStage.MainWorldLobby));
            }
            finally
            {
                Object.DestroyImmediate(go2);
                Object.DestroyImmediate(cradleType);
            }
        }

        private static void Kill(RunSession s, CombatBalance balance, int unitId)
        {
            long now = s.NowMsForTests;
            var mastery = new int[10];
            for (int i = 0; i < mastery.Length; i++)
            {
                mastery[i] = DamageModel.MaxMasteryPercent;
            }

            Pcg32 rng = new Pcg32(99UL, 'T');
            for (int e = 0; e < 10 && !s.UnitForTests(unitId).IsFainted; e++)
            {
                var attacker = new Combatant(balance.Stats, balance.Effects, new CreatureStats(0, 0, 10000, 10000, 0, 0),
                    mastery, new int[10], new EffectBook(), 1);
                var move = new CastMove("test_nuke", (Element)e, MoveKind.Damage, DamageModel.MaxPower, 100, 0, false, default, 0);
                Assert.That(attacker.BeginCast(0, move, now, out CastContext cast), Is.EqualTo(CastResult.Accepted));
                for (int hit = 0; hit < 64 && !s.UnitForTests(unitId).IsFainted; hit++)
                {
                    s.ReceiveHostileForTests(unitId, cast, ref rng);
                }
            }

            Assert.That(s.UnitForTests(unitId).IsFainted, Is.True, "unit " + unitId + " taken to 0 HP");
        }
    }
}
#endif
