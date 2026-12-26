#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.Combat;
using Cosmimera.Creatures;
using Cosmimera.GameData;
using Cosmimera.Planet;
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
    /// End-to-end PlayMode verification of P3-29: landmark survey &amp; minimap reveal, multi-trial indoor dressing
    /// on the fixed lobby planet, and regular-dungeon doorway reentry without a trial master NPC.
    /// REQ: docs/design/planet-world.md#奇觀地標, docs/decisions/ADR-0011-interior-dungeon-sphere.md.
    /// </summary>
    public sealed class LandmarkIntegrationPlayModeTests
    {
        private const string Copy = "Assets/_Project/Data/Copy/";
        private const string Shaders = "Assets/_Project/Art/Shaders/";
        private readonly List<GameObject> _live = new List<GameObject>();

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            foreach (GameObject go in _live)
            {
                if (go != null)
                {
                    Object.Destroy(go);
                }
            }

            _live.Clear();
            yield return null;
        }

        private static T Load<T>(string path) where T : Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            Assert.That(asset, Is.Not.Null, path);
            return asset;
        }

        private static DemoCopy LoadCopy() => new DemoCopy(
            "zh-TW",
            Load<TextAsset>(Copy + "strings.json").text,
            Load<TextAsset>(Copy + "names.json").text,
            Load<TextAsset>(Copy + "affixes.json").text,
            Load<TextAsset>(Copy + "region-themes.json").text,
            Load<TextAsset>(Copy + "quest-templates.json").text,
            Load<TextAsset>(Copy + "boss-epithets.json").text);

        [UnityTest, Timeout(120000)]
        public IEnumerator Non_entrance_tower_surveys_and_expands_minimap_range()
        {
            var db = Load<GameDatabase>("Assets/_Project/Data/GameDatabase.asset");
            string balanceJson = Load<TextAsset>(Copy + "balance.json").text;
            CombatBalance balance = CombatBalance.FromJson(balanceJson);
            Progression progression = Progression.FromJson(balanceJson);
            var wild = db.All.OfType<CreatureDef>().Where(c => !c.LineId.StartsWith("starter_")).ToList();
            var party = db.All.OfType<CreatureDef>().Where(c => c.LineId.StartsWith("starter_") && c.Stage == CreatureStage.Adult).ToList();
            var type = db.All.OfType<PlanetTypeDef>().First(t => t.Id == "verdant_planet");

            RunSession s = null;
            int towerIdx = -1;
            for (ulong seed = 1; seed < 80 && s == null; seed++)
            {
                var session = new GameObject("LandmarkSurveyTest").AddComponent<RunSession>();
                _live.Add(session.gameObject);
                session.Configure(LoadCopy(), balance, Load<InputActionAsset>("Assets/_Project/Settings/Input/InputSystem_Actions.inputactions"),
                    Load<Material>("Assets/_Project/Bootstrap/SandboxTerrain.mat"),
                    new RunSetup
                    {
                        PlanetType = type,
                        Seed = seed,
                        Radius = 640f,
                        BossStage = CreatureStage.Adolescent,
                        Party = party,
                        Landforms = false,
                        PartyIds = Enumerable.Range(1, party.Count).ToList(),
                        PartyExp = Enumerable.Repeat(progression.XpThreshold(40), party.Count).ToList(),
                        Progression = progression,
                        Materials = MaterialDrops.FromJson(balanceJson),
                    },
                    wild, _ => { },
                    Load<Shader>(Shaders + "ToonTerrain.shader"),
                    Load<Shader>(Shaders + "ToonOutlined.shader"),
                    null,
                    new SceneryShaders(
                        Load<Shader>(Shaders + "ToonSky.shader"),
                        Load<Shader>(Shaders + "ToonGrass.shader"),
                        Load<Shader>(Shaders + "ToonWater.shader"),
                        Load<Shader>(Shaders + "ToonScenery.shader")));

                LandmarkLayout layout = session.LandmarksForTests;
                for (int i = 0; i < layout.Landmarks.Count; i++)
                {
                    if (layout.Landmarks[i].Kind == LandmarkKind.Tower &&
                        LandmarkInteractionRules.Classify(layout, i) == LandmarkInteractionKind.TowerSurvey)
                    {
                        s = session;
                        towerIdx = i;
                        break;
                    }
                }

                if (s == null)
                {
                    Object.Destroy(session.gameObject);
                    yield return null;
                }
            }

            Assert.That(s, Is.Not.Null, "expected a seed with a non-entrance Tower");
            yield return WaitUntil(() => s.StartedForTests, 60f, "landing");
            s.SuspendCameraForTests();

            RunLandmark tower = s.LandmarksForTests.Landmarks[towerIdx];
            float3 doorDir = LandmarkInteractionRules.EntrancePoint(tower, s.RadiusForTests, 1.8f);
            s.PlaceOnCurrentGroundForTests(doorDir);
            yield return null;
            yield return WaitUntil(() => !s.InCombatForTests, 20f, "quiet near tower");
            s.StepLandmarksForTests();

            Assert.That(s.NearestLandmarkForTests, Is.EqualTo(towerIdx));
            Assert.That(s.NearestLandmarkKindForTests, Is.EqualTo(LandmarkInteractionKind.TowerSurvey));
            Assert.That(s.LandmarkPromptForTests, Is.Not.Null.And.Not.Empty);
            Assert.That(s.IsLandmarkSurveyedForTests(towerIdx), Is.False);
            Assert.That(s.MinimapRangeForTests, Is.EqualTo(110f));

            Assert.That(s.InteractLandmarkForTests(), Is.True);
            Assert.That(s.IsLandmarkSurveyedForTests(towerIdx), Is.True);
            Assert.That(s.LandmarkViewForTests.IsSurveyed(towerIdx), Is.True);
            Assert.That(s.MinimapRangeForTests, Is.GreaterThan(110f));
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator Lobby_planet_dresses_each_indoor_dungeon_separately()
        {
            var db = Load<GameDatabase>("Assets/_Project/Data/GameDatabase.asset");
            string balanceJson = Load<TextAsset>(Copy + "balance.json").text;
            CombatBalance balance = CombatBalance.FromJson(balanceJson);
            Progression progression = Progression.FromJson(balanceJson);
            var wild = db.All.OfType<CreatureDef>().Where(c => !c.LineId.StartsWith("starter_")).ToList();
            var party = db.All.OfType<CreatureDef>().Where(c => c.LineId.StartsWith("starter_") && c.Stage == CreatureStage.Adult).ToList();
            var type = db.All.OfType<PlanetTypeDef>().First(t => t.Id == "verdant_planet");

            party.RemoveAll(c => c.FieldUtility is FieldUtility.ImmuneLaboratory or FieldUtility.ImmuneCave);
            var s = new GameObject("LobbyMultiDungeonTest").AddComponent<RunSession>();
            _live.Add(s.gameObject);
            s.Configure(LoadCopy(), balance, Load<InputActionAsset>("Assets/_Project/Settings/Input/InputSystem_Actions.inputactions"),
                Load<Material>("Assets/_Project/Bootstrap/SandboxTerrain.mat"),
                new RunSetup
                {
                    PlanetType = type,
                    Seed = LobbyPlanet.Seed,
                    Radius = LobbyPlanet.RadiusM,
                    IsLobbyPlanet = true,
                    TrialBadges = new[] { "laboratory" },
                    Landforms = true,
                    BossStage = CreatureStage.Adult,
                    Party = party,
                    PartyIds = Enumerable.Range(1, party.Count).ToList(),
                    PartyExp = Enumerable.Repeat(progression.XpThreshold(60), party.Count).ToList(),
                    Progression = progression,
                    Materials = MaterialDrops.FromJson(balanceJson),
                    EnvMaterials = EnvMaterials.FromJson(Load<TextAsset>(Copy + "env-materials.json").text),
                },
                wild, _ => { },
                Load<Shader>(Shaders + "ToonTerrain.shader"),
                Load<Shader>(Shaders + "ToonOutlined.shader"),
                null,
                new SceneryShaders(
                    Load<Shader>(Shaders + "ToonSky.shader"),
                    Load<Shader>(Shaders + "ToonGrass.shader"),
                    Load<Shader>(Shaders + "ToonWater.shader"),
                    Load<Shader>(Shaders + "ToonScenery.shader")));

            yield return WaitUntil(() => s.StartedForTests, 90f, "lobby landing");
            s.SuspendCameraForTests();

            // Enter two distinct indoor room dungeons (laboratory and cave) sequentially.
            foreach (string terrain in new[] { "laboratory", "cave" })
            {
                float3 masterDir = s.PolarMasterForTests(terrain);
                s.PlaceOnCurrentGroundForTests(masterDir);
                yield return WaitUntil(() => s.TrialTerrainForTests == terrain, 10f, "switch trial " + terrain);
                yield return WaitUntil(() => !s.InCombatForTests, 20f, "quiet at " + terrain);

                Assert.That(s.InteractTrialForTests(), Is.True, "enter " + terrain);
                Assert.That(s.TrialInsideForTests, Is.True, terrain + " inside");
                yield return WaitUntil(() => !s.TrialTransitPendingForTests, 60f, terrain + " floor colliders");
                bool revisit = terrain == "laboratory";
                Assert.That(s.TrialModeForTests, Is.EqualTo(revisit ? DungeonBossMode.RegularDungeonBoss : DungeonBossMode.StoryTrial));
                Assert.That(s.ActiveTerrainHazardForTests, Is.EqualTo(revisit ? terrain : null),
                    "A badge opens the regular boss route but only guidance waives exposure for this party.");
                Assert.That(s.DungeonDressingMeshesForTests, Is.GreaterThan(0), terrain + " must have its own wall/ceiling dressing");
                yield return WaitUntil(() => s.DungeonMoodWeightForTests >= 0.8f, 5f, terrain + " mood faded in");
                (int planned, int drawn) = s.DungeonPropsForTests;
                Assert.That(planned, Is.GreaterThan(0), terrain + " props planned");
                Assert.That(drawn, Is.EqualTo(planned), terrain + " props drawn");

                s.DropBelowInteriorForTests();
                yield return null;
                yield return WaitUntil(() => !s.TrialTransitPendingForTests &&
                    s.AltitudeForTests(s.PlayerPositionForTests) >= 0f, 10f, terrain + " fall recovery");
                Assert.That(s.TrialInsideForTests, Is.True);
                Assert.That(s.TrialGeometryForTests.RoomAt(s.DirectionForTests(s.PlayerPositionForTests)),
                    Is.EqualTo(s.TrialGeometryForTests.Dungeon.EntranceRoom));

                s.PlaceOnCurrentGroundForTests(s.TrialGeometryForTests.Exit);
                yield return null;
                Assert.That(s.InteractTrialForTests(), Is.True, "exit " + terrain);
                Assert.That(s.TrialInsideForTests, Is.False, terrain + " exited");
                yield return WaitUntil(() => !s.TrialTransitPendingForTests, 60f, terrain + " surface colliders");
                yield return WaitUntil(() => s.DungeonMoodWeightForTests <= 0f, 5f, terrain + " mood faded out");
            }
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator Regular_dungeon_entrance_shows_prompt_and_enters_without_master_npc()
        {
            var db = Load<GameDatabase>("Assets/_Project/Data/GameDatabase.asset");
            string balanceJson = Load<TextAsset>(Copy + "balance.json").text;
            CombatBalance balance = CombatBalance.FromJson(balanceJson);
            Progression progression = Progression.FromJson(balanceJson);
            var wild = db.All.OfType<CreatureDef>().Where(c => !c.LineId.StartsWith("starter_")).ToList();
            var type = db.All.OfType<PlanetTypeDef>().First(t => t.Id == "mineral_planet");

            RunSession s = null;
            AdvancedTerrainSpec chosenSpec = default;
            for (ulong seed = 11; seed < 80 && s == null; seed++)
            {
                PlanetSize size = BossDraw.SizeFor(CreatureStage.Adolescent);
                PlanetElements elements = PlanetElementDraw.Draw(seed, size, type.ElementBias);
                if (!DungeonEntrance.TryDraw(seed, size, elements, out AdvancedTerrainSpec spec) ||
                    spec.Form != AdvancedDungeonForm.Rooms)
                {
                    continue;
                }

                CreatureDef immune = wild.FirstOrDefault(c => c.FieldUtility == spec.Immunity && c.Stage <= CreatureStage.Adolescent);
                if (immune == null)
                {
                    continue;
                }

                var party = new List<CreatureDef> { immune };
                var session = new GameObject("RegularDungeonDoorTest").AddComponent<RunSession>();
                _live.Add(session.gameObject);
                session.Configure(LoadCopy(), balance, Load<InputActionAsset>("Assets/_Project/Settings/Input/InputSystem_Actions.inputactions"),
                    Load<Material>("Assets/_Project/Bootstrap/SandboxTerrain.mat"),
                    new RunSetup
                    {
                        PlanetType = type,
                        Seed = seed,
                        Radius = DemoGame.RadiusFor(size),
                        BossStage = CreatureStage.Adolescent,
                        Party = party,
                        Landforms = false,
                        TrialBadges = new List<string> { spec.Id },
                        PartyIds = new List<int> { 1 },
                        PartyExp = new List<int> { progression.XpThreshold(40) },
                        Progression = progression,
                        Materials = MaterialDrops.FromJson(balanceJson),
                    },
                    wild, _ => { },
                    Load<Shader>(Shaders + "ToonTerrain.shader"),
                    Load<Shader>(Shaders + "ToonOutlined.shader"),
                    null,
                    new SceneryShaders(
                        Load<Shader>(Shaders + "ToonSky.shader"),
                        Load<Shader>(Shaders + "ToonGrass.shader"),
                        Load<Shader>(Shaders + "ToonWater.shader"),
                        Load<Shader>(Shaders + "ToonScenery.shader")));

                if (session.HasTrialForTests && session.TrialModeForTests == DungeonBossMode.RegularDungeonBoss)
                {
                    s = session;
                    chosenSpec = spec;
                }
                else
                {
                    Object.Destroy(session.gameObject);
                    yield return null;
                }
            }

            Assert.That(s, Is.Not.Null, "expected a room-dungeon seed with matching immunity holder");
            yield return WaitUntil(() => s.StartedForTests, 60f, "landing");
            s.SuspendCameraForTests();

            int entranceIdx = s.LandmarksForTests.EntranceIndex;
            RunLandmark gate = s.LandmarksForTests.Landmarks[entranceIdx];
            float3 doorDir = LandmarkInteractionRules.EntrancePoint(gate, s.RadiusForTests, 1.8f);
            s.PlaceOnCurrentGroundForTests(doorDir);
            yield return null;
            yield return WaitUntil(() => !s.InCombatForTests, 20f, "quiet at entrance portal");
            s.StepLandmarksForTests();

            Assert.That(s.LandmarkPromptForTests, Is.Not.Null.And.Not.Empty, chosenSpec.Id + " prompt at entrance doorway");
            Assert.That(s.InteractTrialForTests(), Is.True, "enter via doorway without master NPC");
            Assert.That(s.TrialInsideForTests, Is.True);
        }

        private static IEnumerator WaitUntil(System.Func<bool> condition, float seconds, string what)
        {
            float deadline = Time.realtimeSinceStartup + seconds;
            while (!condition() && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            Assert.That(condition(), Is.True, what + " within " + seconds + " s");
        }
    }
}
#endif
