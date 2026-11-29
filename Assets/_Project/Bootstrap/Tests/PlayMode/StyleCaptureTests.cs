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
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace Cosmimera.Bootstrap.Tests
{
    // P1-20 visual proof (vision.md#美術投資 第 7 項): one landing scene drawn in each shading style, in side light by day
    // and at dusk (Logs/style-<style>-<sun>.png), with the game's post-processing profile on so the colour grade shows.
    // Also logs the mean frame time per style over 120 frames: an Editor number, only good for comparing the styles
    // with each other, not for the Steam Deck budget.
    public sealed class StyleCaptureTests
    {
        private const string Copy = "Assets/_Project/Data/Copy/";
        private const string Shaders = "Assets/_Project/Art/Shaders/";
        private const float RadiusM = 640f;
        private const CreatureStage Stage = CreatureStage.Adult;

        private static T Load<T>(string path) where T : Object
        {
            var a = AssetDatabase.LoadAssetAtPath<T>(path);
            Assert.That(a, Is.Not.Null, path);
            return a;
        }

        [UnityTest]
        [Timeout(1200000)]
        public IEnumerator Capture_styles_when_requested()
        {
            if (System.Environment.GetEnvironmentVariable("COSMIMERA_CAPTURE") != "1")
            {
                Assert.Ignore("visual proof only: set COSMIMERA_CAPTURE=1 and run without -nographics");
            }

            var db = Load<GameDatabase>("Assets/_Project/Data/GameDatabase.asset");
            var wild = new List<CreatureDef>();
            var party = new List<CreatureDef>();
            PlanetTypeDef verdant = null;
            foreach (GameDef d in db.All)
            {
                if (d is CreatureDef c) (c.LineId.StartsWith("starter_") ? party : wild).Add(c);
                else if (d is PlanetTypeDef t && t.Id == "verdant_planet") verdant = t;
            }

            Assert.That(verdant, Is.Not.Null);
            party.RemoveAll(c => c.Stage != CreatureStage.Adult);
            string balanceJson = Load<TextAsset>(Copy + "balance.json").text;
            Progression progression = Progression.FromJson(balanceJson);
            var copy = new DemoCopy("zh-TW", Load<TextAsset>(Copy + "strings.json").text, Load<TextAsset>(Copy + "names.json").text,
                Load<TextAsset>(Copy + "affixes.json").text, Load<TextAsset>(Copy + "region-themes.json").text,
                Load<TextAsset>(Copy + "quest-templates.json").text, Load<TextAsset>(Copy + "boss-epithets.json").text);
            string logs = System.IO.Path.Combine(Application.dataPath, "..", "Logs");

            var session = new GameObject("Run").AddComponent<RunSession>();
            session.Configure(copy, CombatBalance.FromJson(balanceJson),
                Load<InputActionAsset>("Assets/_Project/Settings/Input/InputSystem_Actions.inputactions"),
                Load<Material>("Assets/_Project/Bootstrap/SandboxTerrain.mat"),
                new RunSetup
                {
                    PlanetType = verdant, Seed = 1, Season = Season.Summer, Radius = RadiusM, BossStage = Stage, Party = party,
                    PartyIds = Enumerable.Range(1, party.Count).ToList(),
                    PartyExp = Enumerable.Repeat(progression.XpThreshold(progression.StarterLevel), party.Count).ToList(),
                    Progression = progression, Materials = MaterialDrops.FromJson(balanceJson),
                    EnvMaterials = EnvMaterials.FromJson(Load<TextAsset>(Copy + "env-materials.json").text),
                    VolumeProfile = Load<VolumeProfile>("Assets/_Project/Settings/Rendering/BootstrapVolumeProfile.asset"),
                }, wild, _ => { }, Load<Shader>(Shaders + "ToonTerrain.shader"), Load<Shader>(Shaders + "ToonOutlined.shader"),
                Load<Shader>(Shaders + "Stars.shader"),
                new SceneryShaders(Load<Shader>(Shaders + "ToonSky.shader"), Load<Shader>(Shaders + "ToonGrass.shader"),
                    Load<Shader>(Shaders + "ToonWater.shader"), Load<Shader>(Shaders + "ToonScenery.shader")));

            float deadline = Time.realtimeSinceStartup + 60f;
            while (!session.StartedForTests && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(session.StartedForTests, Is.True);
            session.SuspendCameraForTests();
            foreach (Behaviour b in Object.FindObjectsByType<Behaviour>(FindObjectsSortMode.None))
            {
                if (b.GetType().Name == "CinemachineBrain") b.enabled = false;
            }

            yield return Frames(20);
            deadline = Time.realtimeSinceStartup + 30f;
            while (!session.TerrainSettledForTests && Time.realtimeSinceStartup < deadline) yield return null;
            yield return Frames(60);

            ShadingStyle before = ToonStyle.Current;
            try
            {
                // 35° up: high enough for full daylight, low enough that the terminator crosses rounded shapes.
                foreach ((string sun, float elevDeg) in new[] { ("day", 35f), ("dusk", 8f) })
                {
                    yield return SetSun(session, elevDeg);
                    foreach (ShadingStyle style in new[] { ShadingStyle.Watercolor, ShadingStyle.Cel, ShadingStyle.Storybook })
                    {
                        ToonStyle.Apply(style);
                        yield return Frames(3);
                        string name = "style-" + style.ToString().ToLowerInvariant() + "-" + sun;
                        Shoot(session, logs, name);
                        yield return Frames(3);
                        Shoot(session, logs, name);
                        float sum = 0f;
                        for (int f = 0; f < 120; f++)
                        {
                            yield return null;
                            sum += Time.unscaledDeltaTime;
                        }

                        Debug.Log($"STYLE {name}: mean frame {sum / 120f * 1000f:F2} ms (Editor, relative only)");
                    }
                }
            }
            finally
            {
                ToonStyle.Apply(before);
            }

            Object.Destroy(session.gameObject);
            yield return null;
        }

        // Side light: look across the sun's bearing so the lit and shaded halves of every shape are both in frame.
        private static void Shoot(RunSession session, string logs, string name)
        {
            float3 up = session.DirectionForTests(session.PlayerPositionForTests);
            float angle = (float)(session.NowMsForTests % SolarClock.DayLengthMs / (double)SolarClock.DayLengthMs * 2.0 * math.PI);
            var toSun = new float3(math.cos(angle), 0f, math.sin(angle));
            float3 flat = toSun - math.dot(toSun, up) * up;
            if (math.lengthsq(flat) < 1e-4f) flat = math.cross(up, new float3(0f, 1f, 0f));
            float3 across = math.normalize(math.cross(up, math.normalize(flat)));
            session.CaptureGroundForTests(System.IO.Path.Combine(logs, name + ".png"), across, 9f, 3f);
        }

        // AtmosphereDriver's sun: angle = 2π · simMs / day, toward (cos, 0, sin). Pick the afternoon/evening angle with
        // the wanted elevation at the player and advance the clock to it (forward only).
        private static IEnumerator SetSun(RunSession session, float elevDeg)
        {
            float3 up = session.DirectionForTests(session.PlayerPositionForTests);
            float target = math.sin(math.radians(elevDeg));
            float best = 0f, bestScore = float.MaxValue;
            for (int i = 0; i < 1440; i++)
            {
                float a = i * (2f * math.PI / 1440f);
                float e = up.x * math.cos(a) + up.z * math.sin(a);
                float rising = -up.x * math.sin(a) + up.z * math.cos(a);
                float score = rising < 0f ? math.abs(e - target) : float.MaxValue;
                if (score < bestScore)
                {
                    bestScore = score;
                    best = a;
                }
            }

            double day = SolarClock.DayLengthMs;
            double now = session.NowMsForTests % day;
            double want = best / (2.0 * math.PI) * day;
            session.AdvanceNowMsForTests((long)((want - now + day) % day));
            yield return new WaitForSeconds(0.4f);
            yield return Frames(5);
        }

        private static IEnumerator Frames(int n)
        {
            for (int i = 0; i < n; i++) yield return null;
        }
    }
}
#endif
