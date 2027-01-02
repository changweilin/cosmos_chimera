#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.Capture;
using Cosmimera.Combat;
using Cosmimera.Creatures;
using Cosmimera.GameData;
using Cosmimera.Lobby;
using Cosmimera.Save;
using Cosmimera.WorldGen;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

namespace Cosmimera.Bootstrap.Tests
{
    /// <summary>
    /// End-to-end PlayMode verification for:
    /// - P4-05 Hatchery flow (legacy egg draw via EggCatalog, LV1 hatch, vessel/affix inheritance, save persistence)
    /// - P4-11 Field utility quest gating (locked before quest, immediate unlock on completion, persisted across reload)
    /// - P4-12 1–9 settlement main story, Black Hole 9-battle arc, NG+ polar mythic split, Gold/Silver roaming mythics,
    ///   and 7th mythic beast (Art of War) unlock chain.
    /// </summary>
    public sealed class Phase4StoryAndFieldUtilityPlayModeTests
    {
        private const string Copy = "Assets/_Project/Data/Copy/";
        private readonly List<GameObject> _live = new List<GameObject>();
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
            _tempDir = Path.Combine(Path.GetTempPath(), "cosmimera_p4_pm_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _live)
            {
                if (go != null) UnityEngine.Object.Destroy(go);
            }
            _live.Clear();
            if (!string.IsNullOrEmpty(_tempDir) && Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, true);
            }
        }

        private (RunSession session, MainWorldServices services, GameDatabase db, Progression progression, string savePath)
            CreateLobbySession(LobbySave save, CreatureDef partyCreature, EggCatalog eggCatalog = null)
        {
            var db = Load<GameDatabase>("Assets/_Project/Data/GameDatabase.asset");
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

            var wild = new List<CreatureDef>();
            PlanetTypeDef planetType = null;
            foreach (GameDef d in db.All)
            {
                if (d is CreatureDef c && !c.LineId.StartsWith("starter_", StringComparison.Ordinal))
                {
                    wild.Add(c);
                }
                else if (d is PlanetTypeDef t && (planetType == null || t.Id == "verdant_planet"))
                {
                    planetType = t;
                }
            }

            string savePath = Path.Combine(_tempDir, "slot_0.json");
            save.Write(savePath);
            MainWorldServices services = MainWorldServices.CreateForTests(save, savePath, db, progression);

            var go = new GameObject("P4PlayModeSession");
            _live.Add(go);
            var session = go.AddComponent<RunSession>();
            session.Configure(copy, balance, actions,
                Load<Material>("Assets/_Project/Bootstrap/SandboxTerrain.mat"),
                new RunSetup
                {
                    PlanetType = planetType,
                    Seed = LobbyPlanet.Seed,
                    Radius = 640f,
                    BossStage = CreatureStage.Juvenile,
                    Party = new List<CreatureDef> { partyCreature },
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
                    EggCatalog = eggCatalog ?? EggCatalog.FromJson(Load<TextAsset>(Copy + "eggs.json").text),
                },
                wild,
                _ => { },
                Load<Shader>("Assets/_Project/Art/Shaders/ToonTerrain.shader"),
                Load<Shader>("Assets/_Project/Art/Shaders/ToonOutlined.shader"),
                Load<Shader>("Assets/_Project/Art/Shaders/Stars.shader"));

            return (session, services, db, progression, savePath);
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
        public IEnumerator P4_05_Hatchery_hatches_ready_egg_and_legacy_egg_at_lv1_and_persists()
        {
            var db = Load<GameDatabase>("Assets/_Project/Data/GameDatabase.asset");
            CreatureDef starter = null;
            foreach (GameDef d in db.All)
            {
                if (d is CreatureDef c && c.Stage == CreatureStage.Juvenile && c.LineId == "starter_sun_line")
                {
                    starter = c;
                    break;
                }
            }
            Assert.That(starter, Is.Not.Null);

            var save = new LobbySave();
            save.Add(starter.Id, VesselKind.TalismanCard, 0);
            save.CompleteTutorial("ye_chengxi", "luo_en", "star_blaze_foal", "yumori_sumiha", "moon_night_pup");
            save.SetEggs(new[]
            {
                // Fixed-species ready egg (v21+)
                new IncubatingEgg("egg_sun", "sun_mirror_chick", (int)VesselKind.MagicCube, HatchConfig.FullProgressPpm, 2),
                // Legacy v6-v20 egg (null species, drawn once from EggCatalog via DrawLegacySpecies)
                new IncubatingEgg("egg_moon", null, (int)VesselKind.GlassBead, HatchConfig.FullProgressPpm, 1),
            });

            (RunSession session, MainWorldServices services, _, Progression progression, string savePath) =
                CreateLobbySession(save, starter);
            yield return WaitForSessionStart(session);

            Assert.That(session.HatchEggAtForTests(0), Is.True);
            Assert.That(services.Save.Eggs.Count, Is.EqualTo(1));
            OwnedCreature hatchedSun = services.Save.Owned[1];
            Assert.That(hatchedSun.SpeciesId, Is.EqualTo("sun_mirror_chick"));
            Assert.That(hatchedSun.Vessel, Is.EqualTo(VesselKind.MagicCube));
            Assert.That(hatchedSun.Exp, Is.EqualTo(0), "Hatched juvenile must start at LV1 (exp 0)");

            Assert.That(session.HatchEggAtForTests(0), Is.True);
            Assert.That(services.Save.Eggs.Count, Is.EqualTo(0));
            OwnedCreature hatchedMoon = services.Save.Owned[2];
            Assert.That(hatchedMoon.SpeciesId, Is.EqualTo("moon_night_pup"));
            Assert.That(hatchedMoon.Vessel, Is.EqualTo(VesselKind.GlassBead));
            Assert.That(hatchedMoon.Exp, Is.EqualTo(0));

            LobbySave reloaded = LobbySave.Load(savePath, progression,
                id => db.TryGet(id, out CreatureDef def) ? def.Stage : (CreatureStage?)null);
            Assert.That(reloaded.Owned.Count, Is.EqualTo(3));
            Assert.That(reloaded.Eggs.Count, Is.EqualTo(0));
        }

        [UnityTest]
        public IEnumerator P4_11_FieldUtility_locked_until_quest_completed_then_immediate_and_persisted()
        {
            var db = Load<GameDatabase>("Assets/_Project/Data/GameDatabase.asset");
            CreatureDef utilityCarrier = null;
            SideQuestSpec boundQuest = default;
            foreach (GameDef d in db.All)
            {
                if (d is CreatureDef c && c.FieldUtility != FieldUtility.None &&
                    FieldUtilityUnlockRules.TryGetSideQuest(c.FieldUtility, out SideQuestSpec sq) &&
                    sq.RequiredMinSize == PlanetSize.Asteroid)
                {
                    utilityCarrier = c;
                    boundQuest = sq;
                    break;
                }
            }
            Assert.That(utilityCarrier, Is.Not.Null, "Expected a creature carrying an Asteroid-tier side-quest FieldUtility");

            var save = new LobbySave();
            save.Add(utilityCarrier.Id, VesselKind.TalismanCard, 0);
            save.CompleteTutorial("ye_chengxi", "luo_en", "star_blaze_foal", "yumori_sumiha", "moon_night_pup");

            (RunSession session, MainWorldServices services, _, Progression progression, string savePath) =
                CreateLobbySession(save, utilityCarrier);
            yield return WaitForSessionStart(session);

            // GD-04: base side-quest utility is active immediately upon ownership; side quest unlocks enhancement.
            Assert.That(session.HasActiveUtilityForTests(utilityCarrier.FieldUtility), Is.True);
            Assert.That(session.HasLockedUtilityForTests(utilityCarrier.FieldUtility), Is.False);
            Assert.That(session.HasEnhancedUtilityForTests(utilityCarrier.FieldUtility), Is.False);

            // Completing the quest unlocks enhancement immediately and persists to disk.
            Assert.That(session.CompleteSideQuestForTests(boundQuest.Id, out string err), Is.True, err);
            Assert.That(session.HasActiveUtilityForTests(utilityCarrier.FieldUtility), Is.True);
            Assert.That(session.HasEnhancedUtilityForTests(utilityCarrier.FieldUtility), Is.True);
            Assert.That(session.HasLockedUtilityForTests(utilityCarrier.FieldUtility), Is.False);
            Assert.That(services.Save.HasCompletedSideQuest(boundQuest.Id), Is.True);

            // Reload save from disk and verify enhancement persists.
            LobbySave reloaded = LobbySave.Load(savePath, progression,
                id => db.TryGet(id, out CreatureDef def) ? def.Stage : (CreatureStage?)null);
            Assert.That(reloaded.HasCompletedSideQuest(boundQuest.Id), Is.True);
            StoryProgressSnapshot reloadedSnap = new StoryProgressSnapshot(
                reloaded.TutorialDone, reloaded.FoodQuestDone, reloaded.MigratoryReturnDone,
                reloaded.CradleFriendDuelDone, reloaded.WeaponQuestDone, reloaded.ArmorQuestDone,
                reloaded.RivalQuestDone, reloaded.NgPlusUnlocked,
                reloaded.CompletedTrialsSnapshot().Count,
                null,
                completedTrials: reloaded.CompletedTrialsSnapshot(),
                completedSideQuests: reloaded.CompletedSideQuestsSnapshot());
            Assert.That(FieldUtilityUnlockRules.IsUnlocked(utilityCarrier.FieldUtility, reloadedSnap), Is.True);
            Assert.That(FieldUtilityUnlockRules.IsEnhanced(utilityCarrier.FieldUtility, reloadedSnap), Is.True);
        }

        [UnityTest]
        public IEnumerator P4_12_MainStory_BlackHoleArc_PolarSplit_RoamingPersistence_and_ArtOfWar_chain()
        {
            var db = Load<GameDatabase>("Assets/_Project/Data/GameDatabase.asset");
            CreatureDef starter = null;
            foreach (GameDef d in db.All)
            {
                if (d is CreatureDef c && c.Stage == CreatureStage.Juvenile && c.LineId == "starter_sun_line")
                {
                    starter = c;
                    break;
                }
            }
            Assert.That(starter, Is.Not.Null);

            var save = new LobbySave();
            save.Add(starter.Id, VesselKind.TalismanCard, 0);
            save.CompleteTutorial("ye_chengxi", "luo_en", "star_blaze_foal", "yumori_sumiha", "moon_night_pup");

            (RunSession session, MainWorldServices services, _, Progression progression, string savePath) =
                CreateLobbySession(save, starter);
            yield return WaitForSessionStart(session);

            // 1. Settlements #2, #3, #4, #5, #6, #7 main story + Black Hole 1..5
            BlackHoleEncounterPlan b1 = session.EvaluateBlackHoleBattleAtSettlement(1);
            Assert.That(b1, Is.Not.Null);
            Assert.That(b1.BattleId, Is.EqualTo(BlackHoleCoreBattleId.LeaderDuel1_BaiyeCang));
            Assert.That(session.CompleteBlackHoleBattle(b1), Is.True);

            Assert.That(session.CompleteFoodQuestStory(), Is.True);
            BlackHoleEncounterPlan b2 = session.EvaluateBlackHoleBattleAtSettlement(2);
            Assert.That(b2, Is.Not.Null);
            Assert.That(b2.BattleId, Is.EqualTo(BlackHoleCoreBattleId.ChairmanProbe1_DisguisedInformant));
            Assert.That(session.CompleteBlackHoleBattle(b2), Is.True);

            BlackHoleEncounterPlan b3 = session.EvaluateBlackHoleBattleAtSettlement(2);
            Assert.That(b3, Is.Not.Null);
            Assert.That(b3.BattleId, Is.EqualTo(BlackHoleCoreBattleId.LeaderDuel2_BarbaNgu));
            Assert.That(session.CompleteBlackHoleBattle(b3), Is.True);

            // Record 5 trials to unlock Battle 4 (Evelyn) and #4/#5/#6 main quests
            LobbySave withTrials = services.Save.Clone();
            string[] firstFive = { "laboratory", "rainforest", "deep_sea", "volcano", "cave" };
            foreach (string t in firstFive) withTrials.RecordTrialCompleted(t);
            Assert.That(services.CommitSave(withTrials, out _), Is.True);

            BlackHoleEncounterPlan b4 = session.EvaluateBlackHoleBattleAtSettlement(2);
            Assert.That(b4, Is.Not.Null);
            Assert.That(b4.BattleId, Is.EqualTo(BlackHoleCoreBattleId.LeaderDuel3_EvelynKovacs));
            Assert.That(session.CompleteBlackHoleBattle(b4), Is.True);

            Assert.That(session.CompleteMigratoryReturnStory(), Is.True);
            session.CompleteCradleFriendDuel();
            Assert.That(session.CompleteWeaponQuestStory(), Is.True);
            Assert.That(session.CompleteArmorQuestStory(), Is.True);

            BlackHoleEncounterPlan b5 = session.EvaluateBlackHoleBattleAtSettlement(6);
            Assert.That(b5, Is.Not.Null);
            Assert.That(b5.BattleId, Is.EqualTo(BlackHoleCoreBattleId.LeaderDuel4_SaraMoretti));
            Assert.That(session.CompleteBlackHoleBattle(b5), Is.True);

            // 2. Loop 1 Polar Mythic split: capture North Pole (#8 Thunder) first -> releases Wind & Fire roamers
            StoryEncounterPlan northLoop1 = NgPlusMythicEventRules.EvaluatePolarMythicFullEncounter(
                session.BuildStorySnapshot(), 7, "洛恩", "湯森澄葉");
            Assert.That(northLoop1.Kind, Is.EqualTo(StoryEncounterKind.PolarMythic));
            Assert.That(northLoop1.PrimaryMythic, Is.EqualTo(MythicBeastId.Thunder));
            session.CompletePolarMythicBattle(MythicBeastId.Thunder);

            // Opposite pole (#9 Shadow) must be blocked in Loop 1 until NG+ unlocks
            StoryEncounterPlan southBlockedInLoop1 = NgPlusMythicEventRules.EvaluatePolarMythicFullEncounter(
                session.BuildStorySnapshot(), 8, "洛恩", "湯森澄葉");
            Assert.That(southBlockedInLoop1.Kind, Is.EqualTo(StoryEncounterKind.None));

            // 3. Roaming mythic Gold/Silver flee persistence (retains HP & status, relocates)
            StoryProgressSnapshot afterThunder = session.BuildStorySnapshot();
            Assert.That(afterThunder.RoamingMythics.Count, Is.EqualTo(2));
            RoamingMythicState windBefore = afterThunder.RoamingMythics[0];
            Assert.That(session.ResolveRoamingMythicEncounter(windBefore.Beast, 420, "paralyze", captured: false), Is.True);
            StoryProgressSnapshot afterFlee = session.BuildStorySnapshot();
            RoamingMythicState windAfterFlee = afterFlee.RoamingMythics.First(r => r.Beast == windBefore.Beast);
            Assert.That(windAfterFlee.HpPermille, Is.EqualTo(420));
            Assert.That(windAfterFlee.StatusAilmentId, Is.EqualTo("paralyze"));
            Assert.That(
                windAfterFlee.Planet != windBefore.Planet || windAfterFlee.RegionIndex != windBefore.RegionIndex,
                Is.True,
                "Fleeing roaming mythic must relocate across regions/planets");

            // Capture both Wind & Fire roamers
            Assert.That(session.ResolveRoamingMythicEncounter(MythicBeastId.Wind, 1, "paralyze", captured: true), Is.True);
            Assert.That(session.ResolveRoamingMythicEncounter(MythicBeastId.Fire, 1, string.Empty, captured: true), Is.True);
            Assert.That(session.BuildStorySnapshot().RoamingMythics.Count, Is.EqualTo(0));

            // 4. Complete remaining trials (9 -> Probe 2, 10 -> Singularity Palace 3-Phase Finale -> NG+!)
            LobbySave nineTrials = services.Save.Clone();
            string[] nextFour = { "ice_cap", "tower", "space", "labyrinth" };
            foreach (string t in nextFour) nineTrials.RecordTrialCompleted(t);
            Assert.That(services.CommitSave(nineTrials, out _), Is.True);

            BlackHoleEncounterPlan b6 = session.EvaluateBlackHoleBattleAtSettlement(7);
            Assert.That(b6, Is.Not.Null);
            Assert.That(b6.BattleId, Is.EqualTo(BlackHoleCoreBattleId.ChairmanProbe2_DisguisedInformant));
            Assert.That(session.CompleteBlackHoleBattle(b6), Is.True);

            LobbySave tenTrials = services.Save.Clone();
            tenTrials.RecordTrialCompleted("temple");
            Assert.That(services.CommitSave(tenTrials, out _), Is.True);

            BlackHoleEncounterPlan b7 = session.EvaluateBlackHoleBattleAtSettlement(8);
            Assert.That(b7.BattleId, Is.EqualTo(BlackHoleCoreBattleId.SingularityPalace_Phase1_OuterCurtain));
            Assert.That(session.CompleteBlackHoleBattle(b7), Is.True);

            BlackHoleEncounterPlan b8 = session.EvaluateBlackHoleBattleAtSettlement(8);
            Assert.That(b8.BattleId, Is.EqualTo(BlackHoleCoreBattleId.SingularityPalace_Phase2_InnerVault));
            Assert.That(session.CompleteBlackHoleBattle(b8), Is.True);

            BlackHoleEncounterPlan b9 = session.EvaluateBlackHoleBattleAtSettlement(8);
            Assert.That(b9.BattleId, Is.EqualTo(BlackHoleCoreBattleId.SingularityPalace_Phase3_ChessboardFinale));
            Assert.That(session.CompleteBlackHoleBattle(b9), Is.True);
            Assert.That(services.Save.RivalQuestDone, Is.True);
            Assert.That(services.Save.NgPlusUnlocked, Is.True);

            // 5. NG+: Opposite pole (#9 Shadow) is now unlocked -> releases Mountain & Forest -> capture all 6 -> Art of War!
            StoryEncounterPlan southNgPlus = NgPlusMythicEventRules.EvaluatePolarMythicFullEncounter(
                session.BuildStorySnapshot(), 8, "洛恩", "湯森澄葉");
            Assert.That(southNgPlus.Kind, Is.EqualTo(StoryEncounterKind.PolarMythic));
            Assert.That(southNgPlus.PrimaryMythic, Is.EqualTo(MythicBeastId.Shadow));
            session.CompletePolarMythicBattle(MythicBeastId.Shadow);

            Assert.That(session.ResolveRoamingMythicEncounter(MythicBeastId.Mountain, 1, string.Empty, captured: true), Is.True);
            Assert.That(session.ResolveRoamingMythicEncounter(MythicBeastId.Forest, 1, string.Empty, captured: true), Is.True);

            StoryEncounterPlan artOfWar = NgPlusMythicEventRules.EvaluateArtOfWarFinale(
                session.BuildStorySnapshot(), "洛恩", "湯森澄葉");
            Assert.That(artOfWar.Kind, Is.EqualTo(StoryEncounterKind.ArtOfWar));
            session.CompleteArtOfWarCapture();

            // Verify persistence across reload and Homestead 3-slot story unlock
            LobbySave reloaded = LobbySave.Load(savePath, progression,
                id => db.TryGet(id, out CreatureDef def) ? def.Stage : (CreatureStage?)null);
            Assert.That(reloaded.NgPlusUnlocked, Is.True);
            Assert.That(reloaded.HasCapturedMythic("art_of_war"), Is.True);
            Assert.That(reloaded.UnlockedHomesteadSlotCount(), Is.EqualTo(3));
        }
    }
}
#endif
