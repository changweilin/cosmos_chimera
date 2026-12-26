#if UNITY_EDITOR
using System;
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
using Object = UnityEngine.Object;

namespace Cosmimera.Bootstrap.Tests
{
    /// <summary>
    /// P3-49 visual acceptance capture: captures all 24 general landforms under identical planet look,
    /// summer season, fixed local noon lighting, and camera scale on the Lobby Planet:
    ///   - {id}-near.png (restored close-up with rock, vegetation, props)
    ///   - {id}-far.png (100-200 m vista, restored)
    ///   - {id}-silhouette-far.png (100-200 m vista, vegetation OFF, flat matte grey material)
    /// Plus generates Logs/landform-identity/index.html embedding the 276-pair overlap report.
    /// Run without -nographics and COSMIMERA_LANDFORM_AUDIT=1.
    /// </summary>
    public sealed class LandformIdentityAcceptanceTests
    {
        private const string Copy = "Assets/_Project/Data/Copy/";
        private const string Shaders = "Assets/_Project/Art/Shaders/";

        private static T Load<T>(string path) where T : Object
        {
            var a = AssetDatabase.LoadAssetAtPath<T>(path);
            Assert.That(a, Is.Not.Null, path);
            return a;
        }

        [UnityTest]
        [Timeout(900000)]
        public IEnumerator Capture_all_24_landforms_and_generate_review_html()
        {
            if (Environment.GetEnvironmentVariable("COSMIMERA_LANDFORM_AUDIT") != "1")
            {
                Assert.Ignore("visual proof only: set COSMIMERA_LANDFORM_AUDIT=1 and run without -nographics");
            }

            string outDir = Path.Combine(Application.dataPath, "..", "Logs", "landform-identity");
            Directory.CreateDirectory(outDir);

            var db = Load<GameDatabase>("Assets/_Project/Data/GameDatabase.asset");
            var wild = new List<CreatureDef>();
            var party = new List<CreatureDef>();
            PlanetTypeDef type = null;
            foreach (GameDef d in db.All)
            {
                if (d is CreatureDef c) (c.LineId.StartsWith("starter_") ? party : wild).Add(c);
                else if (d is PlanetTypeDef t && t.Id == LobbyPlanet.PlanetTypeId) type = t;
            }

            party.RemoveAll(c => c.Stage != CreatureStage.Adult);
            string balanceJson = Load<TextAsset>(Copy + "balance.json").text;
            Progression progression = Progression.FromJson(balanceJson);
            var copy = new DemoCopy("zh-TW", Load<TextAsset>(Copy + "strings.json").text,
                Load<TextAsset>(Copy + "names.json").text, Load<TextAsset>(Copy + "affixes.json").text,
                Load<TextAsset>(Copy + "region-themes.json").text, Load<TextAsset>(Copy + "quest-templates.json").text,
                Load<TextAsset>(Copy + "boss-epithets.json").text);

            var session = new GameObject("AuditRun").AddComponent<RunSession>();
            Shader matteShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var silhouetteMat = new Material(matteShader) { color = new Color(0.62f, 0.62f, 0.64f) };

            try
            {
                session.Configure(copy, CombatBalance.FromJson(balanceJson),
                    Load<InputActionAsset>("Assets/_Project/Settings/Input/InputSystem_Actions.inputactions"),
                    Load<Material>("Assets/_Project/Bootstrap/SandboxTerrain.mat"),
                    new RunSetup
                    {
                        PlanetType = type,
                        Seed = LobbyPlanet.Seed,
                        Radius = LobbyPlanet.RadiusM,
                        BossStage = CreatureStage.Adult,
                        IsLobbyPlanet = true,
                        Season = Season.Summer,
                        Party = party,
                        PartyIds = Enumerable.Range(1, party.Count).ToList(),
                        PartyExp = Enumerable.Repeat(progression.XpThreshold(progression.StarterLevel), party.Count).ToList(),
                        Progression = progression,
                        Materials = MaterialDrops.FromJson(balanceJson),
                        EnvMaterials = EnvMaterials.FromJson(Load<TextAsset>(Copy + "env-materials.json").text),
                    },
                    wild, _ => { },
                    Load<Shader>(Shaders + "ToonTerrain.shader"),
                    Load<Shader>(Shaders + "ToonOutlined.shader"),
                    Load<Shader>(Shaders + "Stars.shader"),
                    new SceneryShaders(
                        Load<Shader>(Shaders + "ToonSky.shader"),
                        Load<Shader>(Shaders + "ToonGrass.shader"),
                        Load<Shader>(Shaders + "ToonWater.shader"),
                        Load<Shader>(Shaders + "ToonScenery.shader")));

                float deadline = Time.realtimeSinceStartup + 90f;
                while (!session.StartedForTests && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(session.StartedForTests, Is.True);
                session.SuspendCameraForTests();

                PlanetTemplates templates = session.TemplatesForTests;
                Assert.That(templates.StampIds.Count, Is.EqualTo(24));

                var galleryRows = new List<(string id, string group, string cue)>();
                var clearWeather = WeatherDynamics.Resolve(new int[WeatherField.AttrCount]);

                for (int i = 0; i < templates.StampIds.Count; i++)
                {
                    string rawKind = LandformSynth.KindOf(templates.StampIds[i]);
                    string canonical = rawKind == "volcano" ? "volcano_foothills" : rawKind == "cave" ? "cavern_outer" : rawKind;
                    TemplateStamp stamp = templates.View.Stamp(i);

                    float3 dryAnchor = PickDryAnchor(templates.View, stamp);
                    yield return HopTo(session, dryAnchor);

                    long noonMs = SeasonCaptureTests.FindNoonMs(dryAnchor);
                    long delta = (noonMs - session.NowMsForTests) % SolarClock.DayLengthMs;
                    session.AdvanceNowMsForTests(delta < 0 ? delta + SolarClock.DayLengthMs : delta);
                    session.PreviewClimateForTests(clearWeather, new int[4]);
                    // Lock daylight elevation across all 24 shots so sky blending never leaks dusk/night between stamps.
                    session.AtmosphereForTests.SetFixedPhaseOverride(DayPhase.Day);
                    session.SyncSkyForTests();

                    // Push fog past 200 m so silhouettes stay sharp at 100-200 m inspection range.
                    RenderSettings.fogStartDistance = 260f;
                    RenderSettings.fogEndDistance = 900f;

                    float3 toward = stamp.Right;
                    Vector3 up = (Vector3)dryAnchor;
                    Vector3 fwd = (Vector3)math.normalize(toward - dryAnchor * math.dot(toward, dryAnchor));

                    Vector3 nearEye = (Vector3)session.SurfacePointForTests(dryAnchor, 3.2f) - fwd * 8.0f;
                    // Avoid spawning camera directly inside a rock pillar or shelf block.
                    for (int lift = 0; lift < 4 && Physics.OverlapSphere(nearEye, 1.0f).Length > 0; lift++)
                    {
                        nearEye += up * 2.0f + fwd * 1.5f;
                    }
                    Vector3 nearTarget = (Vector3)session.SurfacePointForTests(
                        math.normalize(dryAnchor + (float3)fwd * (14f / LobbyPlanet.RadiusM)), 0.8f);

                    Vector3 farEye = (Vector3)session.SurfacePointForTests(
                        math.normalize(dryAnchor - (float3)fwd * (145f / LobbyPlanet.RadiusM)), 42f);
                    Vector3 farTarget = (Vector3)session.SurfacePointForTests(dryAnchor, 4f);

                    yield return null;
                    yield return null;
                    session.AtmosphereForTests.SetFixedPhaseOverride(DayPhase.Day);
                    session.SyncSkyForTests();

                    session.SetCaptureActorsVisibleForTests(false);
                    try
                    {
                        session.CapturePoseForTests(Path.Combine(outDir, $"{canonical}-near.png"), nearEye, nearTarget, up);
                        session.CapturePoseForTests(Path.Combine(outDir, $"{canonical}-far.png"), farEye, farTarget, up);

                        session.SetVegetationAndMaterialForSilhouetteTests(false, silhouetteMat);
                        yield return null;
                        session.AtmosphereForTests.SetFixedPhaseOverride(DayPhase.Day);
                        session.SyncSkyForTests();
                        session.CapturePoseForTests(Path.Combine(outDir, $"{canonical}-silhouette-far.png"), farEye, farTarget, up);
                    }
                    finally
                    {
                        session.SetVegetationAndMaterialForSilhouetteTests(true, null);
                        session.SetCaptureActorsVisibleForTests(true);
                    }

                    GeneralLandformRules.TryGetProfile(canonical, out LandformRuleProfile prof);
                    galleryRows.Add((canonical, prof.Group.ToString(), prof.NavigationCue));
                }

                galleryRows.Sort((a, b) => string.CompareOrdinal(a.id, b.id));
                LandformOverlapReport report = LandformOverlapAudit.BuildFull276PairReport();
                WriteIndexHtml(Path.Combine(outDir, "index.html"), galleryRows, report);
            }
            finally
            {
                Object.Destroy(silhouetteMat);
                Object.Destroy(session.gameObject);
            }

            yield return null;
            yield return null;
        }

        private static float3 PickDryAnchor(in TemplateView view, in TemplateStamp stamp)
        {
            if (!view.IsSea(stamp.Center)) return stamp.Center;
            for (int r = 1; r <= 8; r++)
            {
                float rad = r * 0.08f;
                for (int k = 0; k < 12; k++)
                {
                    float a = k * (2f * math.PI / 12f);
                    float3 p = math.normalize(stamp.Center + (stamp.Right * math.cos(a) + stamp.Up * math.sin(a)) * (stamp.TanHalf * rad));
                    if (!view.IsSea(p)) return p;
                }
            }

            return stamp.Center;
        }

        private static IEnumerator HopTo(RunSession session, float3 targetDir)
        {
            float3 cur = session.DirectionForTests(session.PlayerPositionForTests);
            for (int h = 0; h < 10; h++)
            {
                float angle = math.acos(math.clamp(math.dot(cur, targetDir), -1f, 1f));
                if (angle <= math.radians(38f)) cur = targetDir;
                else
                {
                    float3 axis = math.cross(cur, targetDir);
                    if (math.lengthsq(axis) < 1e-6f)
                        axis = math.cross(cur, math.abs(cur.y) < 0.9f ? new float3(0f, 1f, 0f) : new float3(1f, 0f, 0f));
                    cur = math.normalize(math.mul(quaternion.AxisAngle(math.normalize(axis), math.radians(38f)), cur));
                }

                session.PlaceCharacterForTests(cur);
                yield return new WaitForFixedUpdate();
                if (math.dot(cur, targetDir) > 0.9999f) break;
            }

            float deadline = Time.realtimeSinceStartup + 30f;
            for (int f = 0; f < 10; f++) yield return null;
            while (!session.TerrainSettledForTests && Time.realtimeSinceStartup < deadline) yield return null;
            session.PlaceCharacterForTests(targetDir);
            for (int f = 0; f < 12; f++) yield return null;
        }

        private static void WriteIndexHtml(string path, List<(string id, string group, string cue)> rows, LandformOverlapReport report)
        {
            var sb = new StringBuilder(32768);
            sb.Append("<!doctype html><html lang='zh-TW'><head><meta charset='utf-8'>");
            sb.Append("<title>P3-49 General Landforms Identity &amp; 276-Pair Audit</title>");
            sb.Append("<style>body{font-family:system-ui,sans-serif;background:#111;color:#eee;margin:20px}h1,h2{color:#ffd27a}");
            sb.Append("table{border-collapse:collapse;width:100%;margin-bottom:24px}th,td{border:1px solid #333;padding:6px 8px;font-size:13px}");
            sb.Append("img{width:380px;height:auto;border:1px solid #444;background:#000}.card{border:1px solid #2c2c2c;padding:12px;margin:12px 0;background:#191919}");
            sb.Append(".imgs{display:flex;gap:10px;flex-wrap:wrap}.warn{color:#ff9b6a}</style></head><body>");
            sb.Append("<h1>P3-49 24 Landforms Identity &amp; 276-Pair Overlap Audit</h1>");
            sb.Append($"<p>Total pairs: <b>{report.Pairs.Count}</b> | Dual-layer &gt;65%: <b class='warn'>{report.DualLayerFlaggedCount}</b> | Single-layer high overlap: <b>{report.SingleLayerHighOverlapCount}</b></p>");
            sb.Append("<p>All 24 shots rendered on Lobby Planet (R=2560 m, verdant_planet, Summer, local noon, clear weather). Far shots at 145 m.</p>");

            sb.Append("<h2>Dual-Layer Flagged Pairs (&gt;650&#8240; both)</h2><table><tr><th>Pair</th><th>Canopy</th><th>Understory</th><th>Differentiation</th></tr>");
            foreach (LandformPairOverlap p in report.Pairs)
            {
                if (!p.DualLayerFlagged) continue;
                sb.Append($"<tr><td><code>{p.LandformA}</code> / <code>{p.LandformB}</code></td><td>{p.CanopyOverlapPermille}&#8240;</td><td>{p.UnderstoryOverlapPermille}&#8240;</td><td>{p.DifferentiationNote}</td></tr>");
            }
            sb.Append("</table>");

            sb.Append("<h2>Single-Layer High Overlap Pairs (canopy &ge;750&#8240; or understory &ge;800&#8240;)</h2><table><tr><th>Pair</th><th>Canopy</th><th>Understory</th><th>Differentiation</th></tr>");
            foreach (LandformPairOverlap p in report.Pairs)
            {
                if (!p.SingleLayerHighOverlap || p.DualLayerFlagged) continue;
                sb.Append($"<tr><td><code>{p.LandformA}</code> / <code>{p.LandformB}</code></td><td>{p.CanopyOverlapPermille}&#8240;</td><td>{p.UnderstoryOverlapPermille}&#8240;</td><td>{p.DifferentiationNote}</td></tr>");
            }
            sb.Append("</table>");

            sb.Append("<h2>24 Landforms Gallery (Near / 145 m Far / 145 m Bare Silhouette)</h2>");
            foreach ((string id, string group, string cue) in rows)
            {
                sb.Append($"<div class='card'><h3>{id} <small>({group})</small></h3><p>{cue}</p><div class='imgs'>");
                sb.Append($"<figure><img src='{id}-near.png'><figcaption>Near</figcaption></figure>");
                sb.Append($"<figure><img src='{id}-far.png'><figcaption>Far (145 m)</figcaption></figure>");
                sb.Append($"<figure><img src='{id}-silhouette-far.png'><figcaption>Bare Silhouette (145 m)</figcaption></figure>");
                sb.Append("</div></div>");
            }

            sb.Append("</body></html>");
            File.WriteAllText(path, sb.ToString());
        }
    }
}
#endif
