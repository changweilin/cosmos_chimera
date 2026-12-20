#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.Capture;
using Cosmimera.Codex;
using Cosmimera.Combat;
using Cosmimera.Creatures;
using Cosmimera.GameData;
using Cosmimera.Lobby;
using Cosmimera.Save;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

namespace Cosmimera.Bootstrap.Tests
{
    public sealed class SmRuntimeWiringPlayModeTests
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
            _tempDir = Path.Combine(Path.GetTempPath(), "cosmimera_sm_pm_" + Guid.NewGuid().ToString("N"));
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
            if (!string.IsNullOrEmpty(_tempDir) && Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, true);
            }
        }

        [UnityTest]
        public IEnumerator DemoScene_has_sm_runtime_json_text_assets_wired()
        {
            UnityEngine.SceneManagement.SceneManager.LoadScene("Demo");
            yield return null;

            DemoGame game = UnityEngine.Object.FindFirstObjectByType<DemoGame>();
            Assert.That(game, Is.Not.Null, "DemoGame not found in Demo.unity");
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            foreach (string fieldName in new[]
                     {
                         "_achievements",
                         "_achievementsZhTw",
                         "_achievementsEn",
                         "_achievementsJa",
                         "_audioManifest",
                         "_credits",
                     })
            {
                var val = typeof(DemoGame).GetField(fieldName, flags)?.GetValue(game) as TextAsset;
                Assert.That(val, Is.Not.Null, $"DemoGame.{fieldName} is not wired in Demo.unity");
            }
        }

        [UnityTest]
        public IEnumerator DemoGame_overlays_diagnostics_and_RunSession_season_ecology_work()
        {
            var go = new GameObject("SM_DemoGame_Test");
            go.SetActive(false);
            _live.Add(go);
            var game = go.AddComponent<DemoGame>();

            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(DemoGame).GetField("_achievements", flags)?.SetValue(game, Load<TextAsset>(Copy + "achievements.json"));
            typeof(DemoGame).GetField("_achievementsZhTw", flags)?.SetValue(game, Load<TextAsset>(Copy + "achievements.zh-TW.json"));
            typeof(DemoGame).GetField("_achievementsEn", flags)?.SetValue(game, Load<TextAsset>(Copy + "achievements.en.json"));
            typeof(DemoGame).GetField("_achievementsJa", flags)?.SetValue(game, Load<TextAsset>(Copy + "achievements.ja.json"));
            typeof(DemoGame).GetField("_audioManifest", flags)?.SetValue(game, Load<TextAsset>(Copy + "audio-manifest.json"));
            typeof(DemoGame).GetField("_credits", flags)?.SetValue(game, Load<TextAsset>(Copy + "credits.json"));
            typeof(DemoGame).GetField("_database", flags)?.SetValue(game, Load<GameDatabase>("Assets/_Project/Data/GameDatabase.asset"));
            typeof(DemoGame).GetField("_save", flags)?.SetValue(game, new LobbySave());

            game.LoadOptionalSmRuntimeData();
            Assert.That(game.LiveAchievementCatalog, Is.Not.Null);
            Assert.That(game.LiveAudioManifest, Is.Not.Null);
            Assert.That(game.LiveCreditsDocument, Is.Not.Null);

            AchievementEvaluationResult eval = game.EvaluateAchievements(notifyNew: false);
            Assert.That(eval, Is.Not.Null);
            Assert.That(eval.TotalCount, Is.EqualTo(36));

            game.LiveDiagnosticErrors.Record(new DiagnosticErrorEntry(
                DateTime.UtcNow.ToString("o"),
                DiagnosticSeverity.Warning,
                "Test",
                "Path C:\\Users\\TestUser\\doc.json email test@example.com"));
            Assert.That(game.ExportDiagnosticBundle(out string diagPath, out DiagnosticBundleResult diagResult, _tempDir), Is.True);
            Assert.That(File.Exists(diagPath), Is.True);
            Assert.That(diagResult.JsonPayload, Does.Not.Contain("test@example.com"));
            Assert.That(diagResult.JsonPayload, Does.Not.Contain("TestUser"));

            game.OpenAchievementsOverlay();
            game.OpenCreditsAndLicensesOverlay();

            // Verify RunSession resolves SeasonEcologyProfile on a live planet.
            var db = Load<GameDatabase>("Assets/_Project/Data/GameDatabase.asset");
            CreatureDef starter = null;
            var wild = new List<CreatureDef>();
            PlanetTypeDef verdant = null;
            foreach (GameDef d in db.All)
            {
                if (d is CreatureDef c)
                {
                    if (starter == null && c.Stage == CreatureStage.Juvenile && c.LineId.StartsWith("starter_", StringComparison.Ordinal))
                        starter = c;
                    else if (!c.LineId.StartsWith("starter_", StringComparison.Ordinal))
                        wild.Add(c);
                }
                else if (d is PlanetTypeDef pt && pt.Id == "verdant_planet")
                {
                    verdant = pt;
                }
            }

            var copy = new DemoCopy("zh-TW",
                Load<TextAsset>(Copy + "strings.json").text,
                Load<TextAsset>(Copy + "names.json").text,
                Load<TextAsset>(Copy + "affixes.json").text,
                Load<TextAsset>(Copy + "region-themes.json").text,
                Load<TextAsset>(Copy + "quest-templates.json").text,
                Load<TextAsset>(Copy + "boss-epithets.json").text);
            string balanceText = Load<TextAsset>(Copy + "balance.json").text;

            var runGo = new GameObject("SM_RunSession_Test");
            _live.Add(runGo);
            var session = runGo.AddComponent<RunSession>();
            session.Configure(
                copy,
                CombatBalance.FromJson(balanceText),
                Load<InputActionAsset>("Assets/_Project/Settings/Input/InputSystem_Actions.inputactions"),
                Load<Material>("Assets/_Project/Bootstrap/SandboxTerrain.mat"),
                new RunSetup
                {
                    PlanetType = verdant,
                    Seed = 42UL,
                    Radius = 320f,
                    BossStage = CreatureStage.Juvenile,
                    Party = new List<CreatureDef> { starter },
                    PartyIds = new List<int> { 1 },
                    PartyExp = new List<int> { 0 },
                    Progression = Progression.FromJson(balanceText),
                    Materials = MaterialDrops.FromJson(balanceText),
                    EnvMaterials = EnvMaterials.FromJson(Load<TextAsset>(Copy + "env-materials.json").text),
                    Database = db,
                },
                wild,
                _ => { },
                Load<Shader>("Assets/_Project/Art/Shaders/ToonTerrain.shader"),
                Load<Shader>("Assets/_Project/Art/Shaders/ToonOutlined.shader"),
                Load<Shader>("Assets/_Project/Art/Shaders/Stars.shader"));

            float deadline = Time.realtimeSinceStartup + 60f;
            while (!session.StartedForTests && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            Assert.That(session.StartedForTests, Is.True);
            Assert.That(session.ActiveSeasonEcologyForTests, Is.Not.Null);
            Assert.That(session.ActiveSeasonEcologyForTests.Season.HasValue, Is.True);
            Assert.That(session.ActiveSeasonEcologyForTests.WeatherWeights.TotalWeightPermille, Is.EqualTo(1000));
        }
    }
}
#endif
