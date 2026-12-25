#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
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
    // P3-04 visual proof: captures all 10 planet types (6 core + 4 extended) from unobstructed open-biome vantage points
    // under identical seed, season, radius and side-lit daylight (Logs/biome-<planet_type_id>.png), then verifies
    // measurable colour separation across all 45 planet pairs.
    public sealed class BiomePlanetCaptureTests
    {
        private const string Copy = "Assets/_Project/Data/Copy/";
        private const string Shaders = "Assets/_Project/Art/Shaders/";
        private const float RadiusM = 640f;
        private const CreatureStage Stage = CreatureStage.Adult;

        private struct ImageStats
        {
            public string Id;
            public Color MeanRgb;
            public float MeanH;
            public float MeanS;
            public float MeanV;
            public float StdLuma;
        }

        private static T Load<T>(string path) where T : Object
        {
            var a = AssetDatabase.LoadAssetAtPath<T>(path);
            Assert.That(a, Is.Not.Null, path);
            return a;
        }

        [UnityTest]
        [Timeout(1800000)]
        public IEnumerator Capture_planet_biomes_when_requested()
        {
            string mode = System.Environment.GetEnvironmentVariable("COSMIMERA_CAPTURE");
            if (mode != "1" && mode != "biomes")
            {
                Assert.Ignore("visual proof only: set COSMIMERA_CAPTURE=biomes (or 1) and run without -nographics");
            }

            var db = Load<GameDatabase>("Assets/_Project/Data/GameDatabase.asset");
            var wild = new List<CreatureDef>();
            var party = new List<CreatureDef>();
            var planetTypes = new Dictionary<string, PlanetTypeDef>();
            foreach (GameDef d in db.All)
            {
                if (d is CreatureDef c) (c.LineId.StartsWith("starter_") ? party : wild).Add(c);
                else if (d is PlanetTypeDef t) planetTypes[t.Id] = t;
            }

            party.RemoveAll(c => c.Stage != CreatureStage.Adult);
            string balanceJson = Load<TextAsset>(Copy + "balance.json").text;
            Progression progression = Progression.FromJson(balanceJson);
            CombatBalance combatBalance = CombatBalance.FromJson(balanceJson);
            MaterialDrops drops = MaterialDrops.FromJson(balanceJson);
            EnvMaterials envMaterials = EnvMaterials.FromJson(Load<TextAsset>(Copy + "env-materials.json").text);
            var copy = new DemoCopy("zh-TW", Load<TextAsset>(Copy + "strings.json").text, Load<TextAsset>(Copy + "names.json").text,
                Load<TextAsset>(Copy + "affixes.json").text, Load<TextAsset>(Copy + "region-themes.json").text,
                Load<TextAsset>(Copy + "quest-templates.json").text, Load<TextAsset>(Copy + "boss-epithets.json").text);
            InputActionAsset input = Load<InputActionAsset>("Assets/_Project/Settings/Input/InputSystem_Actions.inputactions");
            Material sandbox = Load<Material>("Assets/_Project/Bootstrap/SandboxTerrain.mat");
            VolumeProfile volumeProfile = Load<VolumeProfile>("Assets/_Project/Settings/Rendering/BootstrapVolumeProfile.asset");
            Shader terrainShader = Load<Shader>(Shaders + "ToonTerrain.shader");
            Shader outlinedShader = Load<Shader>(Shaders + "ToonOutlined.shader");
            Shader starsShader = Load<Shader>(Shaders + "Stars.shader");
            var scenery = new SceneryShaders(
                Load<Shader>(Shaders + "ToonSky.shader"),
                Load<Shader>(Shaders + "ToonGrass.shader"),
                Load<Shader>(Shaders + "ToonWater.shader"),
                Load<Shader>(Shaders + "ToonScenery.shader"));

            string logs = Path.Combine(Application.dataPath, "..", "Logs");
            Directory.CreateDirectory(logs);
            var statsById = new Dictionary<string, ImageStats>();

            foreach (string id in PlanetBiome.AllPlanetTypeIds)
            {
                Assert.That(planetTypes.TryGetValue(id, out PlanetTypeDef pt), Is.True, $"missing PlanetTypeDef: {id}");
                var session = new GameObject("Run_" + id).AddComponent<RunSession>();
                try
                {
                    session.Configure(copy, combatBalance, input, sandbox,
                        new RunSetup
                        {
                            PlanetType = pt,
                            Seed = 1,
                            Season = Season.Summer,
                            Radius = RadiusM,
                            BossStage = Stage,
                            Party = party,
                            PartyIds = Enumerable.Range(1, party.Count).ToList(),
                            PartyExp = Enumerable.Repeat(progression.XpThreshold(progression.StarterLevel), party.Count).ToList(),
                            Progression = progression,
                            Materials = drops,
                            EnvMaterials = envMaterials,
                            VolumeProfile = volumeProfile,
                        }, wild, _ => { }, terrainShader, outlinedShader, starsShader, scenery);

                    float deadline = Time.realtimeSinceStartup + 60f;
                    while (!session.StartedForTests && Time.realtimeSinceStartup < deadline) yield return null;
                    Assert.That(session.StartedForTests, Is.True, id);
                    session.SuspendCameraForTests();
                    foreach (Behaviour b in Object.FindObjectsByType<Behaviour>(FindObjectsSortMode.None))
                    {
                        if (b.GetType().Name == "CinemachineBrain") b.enabled = false;
                    }

                    yield return Frames(16);
                    deadline = Time.realtimeSinceStartup + 30f;
                    while (!session.TerrainSettledForTests && Time.realtimeSinceStartup < deadline) yield return null;

                    if (TryFindOpenBiomePoint(session, out float3 openDir))
                    {
                        session.TeleportCharacterForTests(openDir, 1.2f);
                        yield return Frames(20);
                        deadline = Time.realtimeSinceStartup + 30f;
                        while (!session.TerrainSettledForTests && Time.realtimeSinceStartup < deadline) yield return null;
                    }
                    else
                    {
                        Debug.LogWarning($"BIOME {id}: no open site found outside settlements; using landing point");
                    }

                    yield return Frames(35);
                    yield return SetSun(session, 35f);

                    string file = Path.Combine(logs, $"biome-{id}.png");
                    float3 bearing = PickClearBearing(session, 12f, 4.8f);
                    session.CaptureGroundForTests(file, bearing, 12f, 4.8f);
                    yield return Frames(3);
                    session.CaptureGroundForTests(file, bearing, 12f, 4.8f);

                    ImageStats stats = AnalyzePng(id, file);
                    statsById[id] = stats;
                    Debug.Log(
                        $"BIOME {id}: rgb=({stats.MeanRgb.r:F3},{stats.MeanRgb.g:F3},{stats.MeanRgb.b:F3}) " +
                        $"hsv=({stats.MeanH * 360f:F1},{stats.MeanS:F3},{stats.MeanV:F3}) stdLuma={stats.StdLuma:F3}");

                    Assert.That(stats.MeanV, Is.GreaterThan(0.08f), $"{id} image too dark");
                    Assert.That(stats.StdLuma, Is.GreaterThan(0.04f), $"{id} image too flat");
                }
                finally
                {
                    if (session != null) Object.Destroy(session.gameObject);
                }

                yield return Frames(3);
            }

            IReadOnlyList<string> all = PlanetBiome.AllPlanetTypeIds;
            for (int i = 0; i < all.Count; i++)
            {
                for (int j = i + 1; j < all.Count; j++)
                {
                    ImageStats a = statsById[all[i]];
                    ImageStats b = statsById[all[j]];
                    float rgbDist = ColorDist(a.MeanRgb, b.MeanRgb);
                    float hueDiff = Mathf.Abs(a.MeanH - b.MeanH);
                    hueDiff = Mathf.Min(hueDiff, 1f - hueDiff) * 2f;
                    float satDiff = Mathf.Abs(a.MeanS - b.MeanS);
                    float hsDist = Mathf.Sqrt(hueDiff * hueDiff + satDiff * satDiff);
                    Debug.Log($"BIOME_PAIR {all[i]} vs {all[j]}: rgbDist={rgbDist:F3} hsDist={hsDist:F3}");
                    Assert.That(Mathf.Max(rgbDist, hsDist), Is.GreaterThanOrEqualTo(0.04f),
                        $"{all[i]} and {all[j]} are not visually distinct (rgb={rgbDist:F3}, hs={hsDist:F3})");
                }
            }
        }

        private static bool TryFindOpenBiomePoint(RunSession session, out float3 openDir)
        {
            var config = new PlanetConfig(RadiusM, float3.zero);
            RunLayout layout = session.LayoutForTests;
            LayoutClearance clearance = layout != null ? new LayoutClearance(config, layout, 2f) : null;
            float3 startDir = session.DirectionForTests(session.PlayerPositionForTests);
            float3 refAxis = math.abs(startDir.y) > 0.9f ? new float3(1f, 0f, 0f) : new float3(0f, 1f, 0f);
            float3 east = math.normalize(math.cross(startDir, refAxis));
            float3 north = math.cross(east, startDir);
            float minSea = PlanetLook.SeaLevelM + 1.0f;

            float[] radiiM = { 70f, 95f, 120f, 150f, 185f };
            for (int ri = 0; ri < radiiM.Length; ri++)
            {
                float arc = radiiM[ri] / RadiusM;
                for (int ai = 0; ai < 16; ai++)
                {
                    float theta = ai * (2f * math.PI / 16f);
                    float3 tangent = east * math.cos(theta) + north * math.sin(theta);
                    float3 dir = math.normalize(startDir * math.cos(arc) + tangent * math.sin(arc));
                    if (session.SurfaceHeightForTests(dir) <= minSea) continue;
                    if (clearance != null && clearance.IsInsideSettlement(dir, 16f)) continue;
                    if (!session.SurfaceOffWallsForTests(dir)) continue;
                    if (session.SurfaceBlockedForTests(dir, 4.5f)) continue;
                    openDir = dir;
                    return true;
                }
            }

            openDir = startDir;
            return false;
        }

        private static float3 PickClearBearing(RunSession session, float backM, float upM)
        {
            float3 player = session.PlayerPositionForTests;
            float3 up = session.DirectionForTests(player);
            float angle = (float)(session.NowMsForTests % SolarClock.DayLengthMs / (double)SolarClock.DayLengthMs * 2.0 * math.PI);
            var toSun = new float3(math.cos(angle), 0f, math.sin(angle));
            float3 flat = toSun - math.dot(toSun, up) * up;
            if (math.lengthsq(flat) < 1e-4f) flat = math.cross(up, new float3(0f, 1f, 0f));
            float3 across = math.normalize(math.cross(up, math.normalize(flat)));
            float3 side = math.cross(up, across);

            float[] degOffsets = { 0f, 30f, -30f, 60f, -60f, 90f, -90f, 180f };
            for (int i = 0; i < degOffsets.Length; i++)
            {
                float rad = math.radians(degOffsets[i]);
                float3 ahead = math.normalize(across * math.cos(rad) + side * math.sin(rad));
                Vector3 eye = (Vector3)(player - ahead * backM + up * upM);
                Vector3 target = (Vector3)(player + ahead * backM);
                Vector3 delta = target - eye;
                float dist = delta.magnitude;
                if (dist < 1e-3f) continue;

                bool blocked = false;
                Collider[] overlaps = Physics.OverlapSphere(eye, 0.7f);
                for (int oi = 0; oi < overlaps.Length; oi++)
                {
                    if (IsBlockingCollider(overlaps[oi])) { blocked = true; break; }
                }

                if (!blocked)
                {
                    RaycastHit[] hits = Physics.SphereCastAll(eye, 0.35f, delta / dist, 10f);
                    for (int hi = 0; hi < hits.Length; hi++)
                    {
                        if (IsBlockingCollider(hits[hi].collider)) { blocked = true; break; }
                    }
                }

                if (!blocked) return ahead;
            }

            return across;
        }

        private static bool IsBlockingCollider(Collider c)
        {
            if (c == null || c.isTrigger) return false;
            string n = c.gameObject.name;
            if (n == "Chunk" || n == "Terrain" || n.StartsWith("IceBridge_")) return false;
            if (c.GetComponentInParent<PlanetTerrain>() != null) return false;
            return true;
        }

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

        private static ImageStats AnalyzePng(string id, string path)
        {
            byte[] bytes = File.ReadAllBytes(path);
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                Assert.That(tex.LoadImage(bytes), Is.True, path);
                Color32[] pixels = tex.GetPixels32();
                double r = 0, g = 0, b = 0, lumaSum = 0, lumaSq = 0;
                int stride = Mathf.Max(1, pixels.Length / 16384);
                int count = 0;
                for (int i = 0; i < pixels.Length; i += stride)
                {
                    Color32 px = pixels[i];
                    float pr = px.r / 255f, pg = px.g / 255f, pb = px.b / 255f;
                    float l = pr * 0.299f + pg * 0.587f + pb * 0.114f;
                    r += pr; g += pg; b += pb;
                    lumaSum += l;
                    lumaSq += l * l;
                    count++;
                }

                var mean = new Color((float)(r / count), (float)(g / count), (float)(b / count), 1f);
                Color.RGBToHSV(mean, out float h, out float s, out float v);
                double meanL = lumaSum / count;
                float stdL = (float)System.Math.Sqrt(System.Math.Max(0.0, lumaSq / count - meanL * meanL));
                return new ImageStats { Id = id, MeanRgb = mean, MeanH = h, MeanS = s, MeanV = v, StdLuma = stdL };
            }
            finally
            {
                Object.DestroyImmediate(tex);
            }
        }

        private static float ColorDist(Color a, Color b)
        {
            float dr = a.r - b.r, dg = a.g - b.g, db = a.b - b.b;
            return Mathf.Sqrt(dr * dr + dg * dg + db * db);
        }

        private static IEnumerator Frames(int n)
        {
            for (int i = 0; i < n; i++) yield return null;
        }
    }
}
#endif
