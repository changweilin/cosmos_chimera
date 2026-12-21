#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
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
    // P3-26 / V01 visual proof: deterministic seasonal forest shots, backlit/edge views and movement route.
    public sealed class SeasonCaptureTests
    {
        private const string Copy = "Assets/_Project/Data/Copy/";
        private const string Shaders = "Assets/_Project/Art/Shaders/";
        private const float RadiusM = 640f;
        private const CreatureStage Stage = CreatureStage.Adult;

        [System.Serializable]
        private sealed class ShotRecord
        {
            public string file;
            public string season;
            public string label;
            public string weather;
            public long simTimeMs;
            public float[] playerPos;
            public float[] cameraPos;
            public float[] cameraRot;
            public float fov;
            public float[] targetTreePos;
        }

        [System.Serializable]
        private sealed class CaptureManifest
        {
            public string unityVersion;
            public string planetType;
            public string seed;
            public float radiusM;
            public int qualityLevel;
            public string qualityName;
            public string resolution;
            public long simTimeMs;
            public float[] sunForward;
            public float fogStart;
            public float fogEnd;
            public string weather;
            public List<ShotRecord> shots = new List<ShotRecord>();
        }

        private static T Load<T>(string path) where T : Object
        {
            var a = AssetDatabase.LoadAssetAtPath<T>(path);
            Assert.That(a, Is.Not.Null, path);
            return a;
        }

        private static string OutputDir()
        {
            string env = System.Environment.GetEnvironmentVariable("COSMIMERA_CAPTURE_DIR");
            string dir = string.IsNullOrWhiteSpace(env)
                ? Path.Combine(Application.dataPath, "..", "Logs")
                : Path.IsPathRooted(env) ? env : Path.Combine(Application.dataPath, "..", env);
            Directory.CreateDirectory(dir);
            return dir;
        }

        internal static long FindNoonMs(float3 dir)
        {
            long bestMs = 0;
            int bestElev = int.MinValue;
            for (int step = 0; step < 48; step++)
            {
                long t = (long)step * SolarClock.DayLengthMs / 48;
                int elev = SolarClock.SunElevationPermille(dir, t);
                if (elev > bestElev)
                {
                    bestElev = elev;
                    bestMs = t;
                }
            }

            return bestMs;
        }

        private static float[] Arr(Vector3 v) => new[] { v.x, v.y, v.z };
        private static float[] Arr(float3 v) => new[] { v.x, v.y, v.z };
        private static float[] Arr(Quaternion q) => new[] { q.x, q.y, q.z, q.w };

        internal static bool FindForestStamp(PlanetConfig config, PlanetTypeDef type, out ulong seed, out float3 dir,
            out float3 toward, out float tanHalf)
        {
            seed = 0;
            dir = default;
            toward = default;
            tanHalf = 0f;
            for (ulong s = 1; s <= 80; s++)
            {
                using PlanetTemplates t = TemplatePlanner.Build(config, s, type.TerrainTags, BossDraw.SizeFor(Stage));
                for (int i = 0; i < t.StampIds.Count; i++)
                {
                    TemplateStamp stamp = t.View.Stamp(i);
                    if (LandformSynth.KindOf(t.StampIds[i]) == "forest" && math.abs(stamp.Center.y) < 0.5f &&
                        !t.View.IsSea(stamp.Center))
                    {
                        seed = s;
                        dir = stamp.Center;
                        toward = stamp.Right;
                        tanHalf = stamp.TanHalf;
                        return true;
                    }
                }
            }

            return false;
        }

        private static IEnumerator MoveAndSettle(RunSession session, float3 target, int extraFrames)
        {
            float3 cur = session.DirectionForTests(session.PlayerPositionForTests);
            for (int h = 0; h < 8; h++)
            {
                float angle = math.acos(math.clamp(math.dot(cur, target), -1f, 1f));
                if (angle <= math.radians(40f)) cur = target;
                else
                {
                    float3 axis = math.cross(cur, target);
                    if (math.lengthsq(axis) < 1e-6f)
                        axis = math.cross(cur, math.abs(cur.y) < 0.9f ? new float3(0f, 1f, 0f) : new float3(1f, 0f, 0f));
                    cur = math.normalize(math.mul(quaternion.AxisAngle(math.normalize(axis), math.radians(40f)), cur));
                }

                session.PlaceCharacterForTests(cur);
                yield return new WaitForFixedUpdate();
                yield return new WaitForFixedUpdate();
                if (math.dot(cur, target) > 0.9999f) break;
            }

            float deadline = Time.realtimeSinceStartup + 30f;
            for (int f = 0; f < 10; f++) yield return null;
            while (!session.TerrainSettledForTests && Time.realtimeSinceStartup < deadline) yield return null;
            // AtmosphereDriver samples camera-local up in LateUpdate, even with Cinemachine suspended.
            session.AimGroundForTests(PlanetFrame.FromUp(target).North, 5f, 2f);
            for (int f = 0; f < extraFrames; f++) yield return null;
            // Streaming waits consume a variable number of physics and simulation ticks.
            session.PlaceCharacterForTests(target, 0f);
        }

        private static void WriteHtmlIndex(string dir, CaptureManifest manifest)
        {
            var sb = new StringBuilder();
            sb.AppendLine("<!doctype html><html lang=\"zh-Hant\"><head><meta charset=\"utf-8\"><title>V01 Season Capture Index</title>");
            sb.AppendLine("<style>body{font-family:system-ui,sans-serif;background:#111;color:#eee;margin:20px}h1,h2{margin:12px 0}");
            sb.AppendLine(".meta{color:#bbb;font-size:13px;margin-bottom:16px}.grid{display:grid;grid-template-columns:repeat(auto-fill,minmax(320px,1fr));gap:12px}");
            sb.AppendLine("figure{margin:0;background:#1c1c1e;border:1px solid #333;border-radius:8px;padding:8px}img{width:100%;border-radius:4px}");
            sb.AppendLine("figcaption{font-size:12px;color:#ccc;margin-top:6px;word-break:break-word}</style></head><body>");
            sb.AppendLine("<h1>V01 Season &amp; Route Capture Index</h1>");
            sb.AppendLine($"<div class=\"meta\">Unity {manifest.unityVersion} · {manifest.planetType} · seed={manifest.seed} · R={manifest.radiusM} m · " +
                          $"quality={manifest.qualityName} ({manifest.qualityLevel}) · simTimeMs={manifest.simTimeMs} · weather={manifest.weather} · " +
                          $"fog={manifest.fogStart:F0}–{manifest.fogEnd:F0} m · {manifest.resolution}</div>");
            sb.AppendLine("<div class=\"grid\">");
            foreach (ShotRecord s in manifest.shots)
            {
                sb.AppendLine($"<figure><a href=\"{s.file}\"><img src=\"{s.file}\" loading=\"lazy\"></a>" +
                              $"<figcaption><b>{s.season} / {s.label}</b><br>{s.file}</figcaption></figure>");
            }

            sb.AppendLine("</div></body></html>");
            File.WriteAllText(Path.Combine(dir, "index.html"), sb.ToString(), new UTF8Encoding(false));
        }

        [UnityTest]
        [Timeout(1800000)]
        public IEnumerator Capture_each_season_when_requested()
        {
            if (System.Environment.GetEnvironmentVariable("COSMIMERA_CAPTURE") != "1")
            {
                Assert.Ignore("visual proof only: set COSMIMERA_CAPTURE=1 and run without -nographics");
            }

            var db = Load<GameDatabase>("Assets/_Project/Data/GameDatabase.asset");
            var wild = new List<CreatureDef>();
            var party = new List<CreatureDef>();
            PlanetTypeDef type = null;
            foreach (GameDef d in db.All)
            {
                if (d is CreatureDef c) (c.LineId.StartsWith("starter_") ? party : wild).Add(c);
                else if (d is PlanetTypeDef t && t.Id == "verdant_planet") type = t;
            }

            Assert.That(type, Is.Not.Null);
            party.RemoveAll(c => c.Stage != CreatureStage.Adult);
            string balanceJson = Load<TextAsset>(Copy + "balance.json").text;
            Progression progression = Progression.FromJson(balanceJson);
            var copy = new DemoCopy("zh-TW", Load<TextAsset>(Copy + "strings.json").text, Load<TextAsset>(Copy + "names.json").text,
                Load<TextAsset>(Copy + "affixes.json").text, Load<TextAsset>(Copy + "region-themes.json").text,
                Load<TextAsset>(Copy + "quest-templates.json").text, Load<TextAsset>(Copy + "boss-epithets.json").text);
            var config = new PlanetConfig(RadiusM, float3.zero);

            Assert.That(FindForestStamp(config, type, out ulong seed, out float3 dir, out float3 toward, out float tanHalf),
                Is.True, "no temperate forest stamp in 80 seeds");
            long simTimeMs = FindNoonMs(dir);
            string logs = OutputDir();
            var manifest = new CaptureManifest
            {
                unityVersion = Application.unityVersion,
                planetType = type.Id,
                seed = seed.ToString(),
                radiusM = RadiusM,
                qualityLevel = QualitySettings.GetQualityLevel(),
                qualityName = QualitySettings.names[QualitySettings.GetQualityLevel()],
                resolution = "1280x720",
                simTimeMs = simTimeMs,
                fogStart = 120f,
                fogEnd = 700f,
                weather = "Clear",
            };

            WeatherState clear = WeatherDynamics.Resolve(new int[WeatherField.AttrCount]);
            foreach (Season season in System.Enum.GetValues(typeof(Season)))
            {
                var session = new GameObject("Run").AddComponent<RunSession>();
                session.Configure(copy, CombatBalance.FromJson(balanceJson),
                    Load<InputActionAsset>("Assets/_Project/Settings/Input/InputSystem_Actions.inputactions"),
                    Load<Material>("Assets/_Project/Bootstrap/SandboxTerrain.mat"),
                    new RunSetup
                    {
                        PlanetType = type, Seed = seed, Season = season, Radius = RadiusM, BossStage = Stage, Party = party,
                        PartyIds = Enumerable.Range(1, party.Count).ToList(),
                        PartyExp = Enumerable.Repeat(progression.XpThreshold(progression.StarterLevel), party.Count).ToList(),
                        Progression = progression, Materials = MaterialDrops.FromJson(balanceJson),
                        EnvMaterials = EnvMaterials.FromJson(Load<TextAsset>(Copy + "env-materials.json").text),
                    }, wild, _ => { }, Load<Shader>(Shaders + "ToonTerrain.shader"), Load<Shader>(Shaders + "ToonOutlined.shader"),
                    Load<Shader>(Shaders + "Stars.shader"),
                    new SceneryShaders(Load<Shader>(Shaders + "ToonSky.shader"), Load<Shader>(Shaders + "ToonGrass.shader"),
                        Load<Shader>(Shaders + "ToonWater.shader"), Load<Shader>(Shaders + "ToonScenery.shader")));

                float deadline = Time.realtimeSinceStartup + 60f;
                while (!session.StartedForTests && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(session.StartedForTests, Is.True);
                session.SuspendCameraForTests();
                session.SetSimulationTimeForTests(simTimeMs);
                session.PreviewClimateForTests(clear, new int[4]);
                yield return MoveAndSettle(session, dir, 60);

                // Local weather caps visibility; push the fog out for deterministic colour comparisons.
                RenderSettings.fogStartDistance = 120f;
                RenderSettings.fogEndDistance = 700f;
                manifest.sunForward = Arr(session.SunDirectionForTests);

                void Record(string file, string label, Transform targetTree = null)
                {
                    manifest.shots.Add(new ShotRecord
                    {
                        file = file,
                        season = season.ToString(),
                        label = label,
                        weather = session.CaptureWeatherForTests.BaseKind.ToString(),
                        simTimeMs = session.NowMsForTests,
                        playerPos = Arr(session.PlayerPositionForTests),
                        cameraPos = Arr(session.CameraPositionForTests),
                        cameraRot = Arr(session.CameraRotationForTests),
                        fov = session.CameraFovForTests,
                        targetTreePos = targetTree != null ? Arr(targetTree.position) : null,
                    });
                }

                string name = "season-" + season.ToString().ToLowerInvariant();
                session.CaptureSwardForTests(Path.Combine(logs, name + "-floor.png"), toward, 0.82f);
                Record(name + "-floor.png", "floor");
                session.CaptureSwardForTests(Path.Combine(logs, name + "-sward.png"), toward);
                Record(name + "-sward.png", "sward");
                session.CaptureGroundForTests(Path.Combine(logs, name + "-near.png"), toward, 14f, 7f);
                Record(name + "-near.png", "near");
                session.CaptureGroundForTests(Path.Combine(logs, name + "-far.png"), -toward, 40f, 24f);
                Record(name + "-far.png", "far");

                var tree = session.GetComponent<ScatterField>().GetComponentsInChildren<MeshFilter>()
                    .Where(m => m.transform.parent.name == "Scatter_Tree")
                    .OrderBy(m => Vector3.SqrMagnitude(m.transform.position - (Vector3)session.PlayerPositionForTests))
                    .First();
                session.CaptureTreeForTests(Path.Combine(logs, name), tree.transform);
                Record(name + "-tree.png", "tree", tree.transform.parent);
                session.CaptureRootsForTests(Path.Combine(logs, name), tree.transform);
                Record(name + "-roots.png", "roots", tree.transform.parent);
                session.CaptureBacklitTreeForTests(Path.Combine(logs, name + "-backlit.png"), tree.transform);
                Record(name + "-backlit.png", "backlit", tree.transform.parent);

                // Forest edge shot near 0.85 * stamp half-width.
                float3 tangent = math.normalize(toward - math.dot(toward, dir) * dir);
                float3 edgeDir = math.normalize(dir + tangent * (tanHalf * 0.85f));
                yield return MoveAndSettle(session, edgeDir, 25);
                RenderSettings.fogStartDistance = 120f;
                RenderSettings.fogEndDistance = 700f;
                session.CaptureGroundForTests(Path.Combine(logs, name + "-edge.png"), -tangent, 16f, 6f);
                Record(name + "-edge.png", "edge");

                // 6-frame movement route on Summer crossing from forest interior across edge into open ground.
                if (season == Season.Summer)
                {
                    float startArc = math.max(0.02f, tanHalf * 0.5f);
                    for (int i = 0; i < 6; i++)
                    {
                        float3 wp = math.normalize(dir + tangent * (startArc + i * (12f / RadiusM)));
                        yield return MoveAndSettle(session, wp, 15);
                        RenderSettings.fogStartDistance = 120f;
                        RenderSettings.fogEndDistance = 700f;
                        string file = $"{name}-route-{i:00}.png";
                        session.CaptureGroundForTests(Path.Combine(logs, file), tangent, 9f, 3.6f);
                        Record(file, $"route-{i:00}");
                    }
                }

                session.PreviewClimateForTests(null);
                Object.Destroy(session.gameObject);
                yield return null;
                yield return null;
            }

            File.WriteAllText(Path.Combine(logs, "season-manifest.json"), JsonUtility.ToJson(manifest, true), new UTF8Encoding(false));
            WriteHtmlIndex(logs, manifest);
        }

        [UnityTest]
        [Timeout(600000)]
        public IEnumerator Repeat_capture_aligns_character_and_tree_positions()
        {
            var db = Load<GameDatabase>("Assets/_Project/Data/GameDatabase.asset");
            var wild = new List<CreatureDef>();
            var party = new List<CreatureDef>();
            PlanetTypeDef type = null;
            foreach (GameDef d in db.All)
            {
                if (d is CreatureDef c) (c.LineId.StartsWith("starter_") ? party : wild).Add(c);
                else if (d is PlanetTypeDef t && t.Id == "verdant_planet") type = t;
            }

            Assert.That(type, Is.Not.Null);
            party.RemoveAll(c => c.Stage != CreatureStage.Adult);
            string balanceJson = Load<TextAsset>(Copy + "balance.json").text;
            Progression progression = Progression.FromJson(balanceJson);
            var copy = new DemoCopy("zh-TW", Load<TextAsset>(Copy + "strings.json").text, Load<TextAsset>(Copy + "names.json").text,
                Load<TextAsset>(Copy + "affixes.json").text, Load<TextAsset>(Copy + "region-themes.json").text,
                Load<TextAsset>(Copy + "quest-templates.json").text, Load<TextAsset>(Copy + "boss-epithets.json").text);
            var config = new PlanetConfig(RadiusM, float3.zero);
            Assert.That(FindForestStamp(config, type, out ulong seed, out float3 dir, out _, out _), Is.True);
            long simTimeMs = FindNoonMs(dir);

            var playerPositions = new List<float3>(2);
            var treePositions = new List<Vector3>(2);
            for (int run = 0; run < 2; run++)
            {
                var session = new GameObject($"RunAlign_{run}").AddComponent<RunSession>();
                session.Configure(copy, CombatBalance.FromJson(balanceJson),
                    Load<InputActionAsset>("Assets/_Project/Settings/Input/InputSystem_Actions.inputactions"),
                    Load<Material>("Assets/_Project/Bootstrap/SandboxTerrain.mat"),
                    new RunSetup
                    {
                        PlanetType = type, Seed = seed, Season = Season.Summer, Radius = RadiusM, BossStage = Stage, Party = party,
                        PartyIds = Enumerable.Range(1, party.Count).ToList(),
                        PartyExp = Enumerable.Repeat(progression.XpThreshold(progression.StarterLevel), party.Count).ToList(),
                        Progression = progression, Materials = MaterialDrops.FromJson(balanceJson),
                        EnvMaterials = EnvMaterials.FromJson(Load<TextAsset>(Copy + "env-materials.json").text),
                    }, wild, _ => { }, Load<Shader>(Shaders + "ToonTerrain.shader"), Load<Shader>(Shaders + "ToonOutlined.shader"),
                    Load<Shader>(Shaders + "Stars.shader"),
                    new SceneryShaders(Load<Shader>(Shaders + "ToonSky.shader"), Load<Shader>(Shaders + "ToonGrass.shader"),
                        Load<Shader>(Shaders + "ToonWater.shader"), Load<Shader>(Shaders + "ToonScenery.shader")));

                float deadline = Time.realtimeSinceStartup + 60f;
                while (!session.StartedForTests && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(session.StartedForTests, Is.True);
                session.SuspendCameraForTests();
                session.SetSimulationTimeForTests(simTimeMs);
                yield return MoveAndSettle(session, dir, 30);

                var tree = session.GetComponent<ScatterField>().GetComponentsInChildren<MeshFilter>()
                    .Where(m => m.transform.parent.name == "Scatter_Tree")
                    .OrderBy(m => Vector3.SqrMagnitude(m.transform.position - (Vector3)session.PlayerPositionForTests))
                    .First();
                playerPositions.Add(session.PlayerPositionForTests);
                treePositions.Add(tree.transform.parent.position);
                Object.Destroy(session.gameObject);
                yield return null;
                yield return null;
            }

            Assert.That(math.distance(playerPositions[0], playerPositions[1]), Is.LessThan(1e-3f), "player position aligned across reruns");
            Assert.That(Vector3.Distance(treePositions[0], treePositions[1]), Is.LessThan(1e-3f), "nearest tree position aligned across reruns");
        }
    }
}
#endif
