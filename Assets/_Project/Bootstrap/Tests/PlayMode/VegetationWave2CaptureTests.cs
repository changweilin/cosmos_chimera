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
    // GPU visual proof suite for phase-1-vegetation.md wave 2 (V11-V14, V19-V20, V21-V26).
    // Gated behind COSMIMERA_CAPTURE=1 (requires GPU; never pass -nographics).
    public sealed class VegetationWave2CaptureTests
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

        private static string OutputDir()
        {
            string env = System.Environment.GetEnvironmentVariable("COSMIMERA_CAPTURE_DIR");
            string dir = string.IsNullOrWhiteSpace(env)
                ? Path.Combine(Application.dataPath, "..", "Logs", "V11-V26", "captures")
                : Path.IsPathRooted(env) ? env : Path.Combine(Application.dataPath, "..", env);
            Directory.CreateDirectory(dir);
            return dir;
        }

        private static void Shoot(Camera cam, string path)
        {
            const int w = 1280, h = 720;
            var rt = new RenderTexture(w, h, 24);
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            RenderTexture prevRt = cam.targetTexture;
            RenderTexture prevActive = RenderTexture.active;
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            cam.targetTexture = prevRt;
            RenderTexture.active = prevActive;
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            Object.DestroyImmediate(rt);
        }

        private static IEnumerator Frames(int n)
        {
            for (int i = 0; i < n; i++) yield return null;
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
            yield return Frames(10);
            while (!session.TerrainSettledForTests && Time.realtimeSinceStartup < deadline) yield return null;
            yield return Frames(extraFrames);
            session.PlaceCharacterForTests(target, 0f);
        }

        [UnityTest]
        [Timeout(1800000)]
        public IEnumerator Capture_v11_to_v26_proofs_when_requested()
        {
            if (System.Environment.GetEnvironmentVariable("COSMIMERA_CAPTURE") != "1")
                Assert.Ignore("visual proof only: set COSMIMERA_CAPTURE=1 and run without -nographics");

            string dir = OutputDir();
            var manifest = new List<string>();
            void Rec(string f) => manifest.Add(f);

            Shader scenery = Load<Shader>(Shaders + "ToonScenery.shader");
            Shader grassShader = Load<Shader>(Shaders + "ToonGrass.shader");
            Shader terrainShader = Load<Shader>(Shaders + "ToonTerrain.shader");
            Shader toonShader = Load<Shader>(Shaders + "ToonOutlined.shader");
            Shader starsShader = Load<Shader>(Shaders + "Stars.shader");
            Shader skyShader = Load<Shader>(Shaders + "ToonSky.shader");
            Shader waterShader = Load<Shader>(Shaders + "ToonWater.shader");

            // ---- Stage A: Isolated Lineups (V11 skeletons & living species, V12 flowers/ears, V19 surface kinds) ----
            var stage = new GameObject("Wave2LineupStage");
            var owned = new List<Object>();
            try
            {
                var configFlat = new PlanetConfig(8000f, new float3(0f, -8000f, 0f));
                Shader.SetGlobalVector("_CosmiPlanet", new Vector4(0f, -8000f, 0f, 8000f));
                Shader.SetGlobalVector("_CosmiPoleAxis", new Vector4(0f, 0f, 1f, 0f));
                Shader.SetGlobalColor("_CosmiSkyHorizon", new Color(0.60f, 0.78f, 0.94f, 1f));
                Shader.SetGlobalColor("_CosmiSkyZenith", new Color(0.24f, 0.48f, 0.88f, 1f));
                Shader.SetGlobalColor("_CosmiSunColor", new Color(1f, 0.96f, 0.88f, 1f));
                Shader.SetGlobalVector("_CosmiWind", new Vector4(0.3f, 0.25f, 9f, 0f));
                Shader.SetGlobalVector("_CosmiSceneryWeather", Vector4.zero);
                Shader.SetGlobalVector("_CosmiWeatherActive", Vector4.zero);
                Shader.SetGlobalVector("_CosmiSeason", new Vector4(0f, 1f, 0f, 0f));

                GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
                ground.transform.SetParent(stage.transform, false);
                ground.transform.localScale = new Vector3(14f, 1f, 14f);
                var gMat = PlanetLook.SceneryMaterial(scenery, new Color(0.30f, 0.46f, 0.24f), Color.white, 0f, 0f, 0f, 0f);
                owned.Add(gMat);
                ground.GetComponent<Renderer>().sharedMaterial = gMat;

                var sun = new GameObject("sun").AddComponent<Light>();
                sun.transform.SetParent(stage.transform, false);
                sun.type = LightType.Directional;
                sun.shadows = LightShadows.Soft;
                sun.intensity = 1.2f;
                sun.color = new Color(1f, 0.96f, 0.88f);
                sun.transform.rotation = Quaternion.Euler(34f, -32f, 0f);
                RenderSettings.ambientLight = new Color(0.55f, 0.72f, 0.88f) * 0.55f;
                RenderSettings.fog = false;

                var cam = new GameObject("cam").AddComponent<Camera>();
                cam.transform.SetParent(stage.transform, false);
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.56f, 0.76f, 0.94f);
                cam.fieldOfView = 42f;
                cam.nearClipPlane = 0.05f;
                cam.farClipPlane = 200f;

                Color bark = new Color(0.42f, 0.29f, 0.17f);
                Color birchBark = new Color(0.84f, 0.82f, 0.78f);
                Color leaf = new Color(0.26f, 0.52f, 0.22f);
                Color leafTop = new Color(0.62f, 0.76f, 0.30f);

                GameObject Spawn(Transform parent, string name, Mesh mesh, Vector3 pos, float scale, Color a, Color aTop,
                    bool twoSub = false, Color b = default, Color bTop = default, float trans = 0f, float surfaceKind = 0f, float glow = 0f)
                {
                    owned.Add(mesh);
                    var go = new GameObject(name);
                    go.transform.SetParent(parent, false);
                    go.transform.localPosition = pos;
                    go.transform.localScale = Vector3.one * scale;
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var m0 = PlanetLook.SceneryMaterial(scenery, a, aTop, 0.85f, 0.06f, twoSub ? 0f : trans, glow, surfaceKind);
                    owned.Add(m0);
                    if (twoSub && mesh.subMeshCount >= 2)
                    {
                        var m1 = PlanetLook.SceneryMaterial(scenery, b, bTop, 0.85f, 0.06f, 0.55f, 0f, 0f);
                        owned.Add(m1);
                        go.AddComponent<MeshRenderer>().sharedMaterials = new[] { m0, m1 };
                    }
                    else
                    {
                        go.AddComponent<MeshRenderer>().sharedMaterials = new[] { m0 };
                    }
                    return go;
                }

                // V11 living species lineup
                var v11Live = new GameObject("V11_Live");
                v11Live.transform.SetParent(stage.transform, false);
                Spawn(v11Live.transform, "Willow", SceneryMeshes.Build(SceneryArchetype.Willow, 0), new Vector3(-11f, 0f, 0f), 5.6f, bark, bark, true, leaf, leafTop);
                Spawn(v11Live.transform, "Birch", SceneryMeshes.Build(SceneryArchetype.Birch, 0), new Vector3(-6.5f, 0f, 0f), 5.6f, birchBark, bark, true, leaf, leafTop);
                Spawn(v11Live.transform, "Broadleaf", SceneryMeshes.Build(SceneryArchetype.Broadleaf, 0), new Vector3(-2f, 0f, 0f), 5.6f, bark, bark, true, leaf, leafTop);
                Spawn(v11Live.transform, "Conifer", SceneryMeshes.Build(SceneryArchetype.Conifer, 0), new Vector3(2.8f, 0f, 0f), 5.6f, bark, bark, true, new Color(0.16f, 0.34f, 0.24f), leafTop);
                Spawn(v11Live.transform, "Palm", SceneryMeshes.Build(SceneryArchetype.Palm, 0), new Vector3(7.2f, 0f, 0f), 5.6f, new Color(0.50f, 0.42f, 0.32f), bark, true, leaf, leafTop);
                Spawn(v11Live.transform, "Snag", SceneryMeshes.Build(SceneryArchetype.Snag, 0), new Vector3(11.4f, 0f, 0f), 5.6f, new Color(0.54f, 0.50f, 0.46f), bark, false);
                yield return Frames(2);
                cam.transform.position = new Vector3(0f, 3.6f, -20.5f);
                cam.transform.LookAt(new Vector3(0f, 2.9f, 0f));
                Shoot(cam, Path.Combine(dir, "v11-species-live.png"));
                Rec("v11-species-live.png");
                v11Live.SetActive(false);

                // V11 bare winter skeletons side-by-side vs Snag
                var v11Bare = new GameObject("V11_Bare");
                v11Bare.transform.SetParent(stage.transform, false);
                Color snow = new Color(0.92f, 0.96f, 1f);
                Shader.SetGlobalVector("_CosmiSceneryWeather", new Vector4(0.45f, 0f, 0f, 0f));
                Shader.SetGlobalVector("_CosmiSeason", new Vector4(0f, 0f, 0f, 1f));
                Spawn(v11Bare.transform, "BareWillow", SceneryMeshes.BuildBare(SceneryArchetype.Willow, 0), new Vector3(-7.5f, 0f, 0f), 5.6f, bark, snow);
                Spawn(v11Bare.transform, "BareBirch", SceneryMeshes.BuildBare(SceneryArchetype.Birch, 0), new Vector3(-2.5f, 0f, 0f), 5.6f, birchBark, snow);
                Spawn(v11Bare.transform, "BareBroadleaf", SceneryMeshes.BuildBare(SceneryArchetype.Broadleaf, 0), new Vector3(2.8f, 0f, 0f), 5.6f, bark, snow);
                Spawn(v11Bare.transform, "DeadSnag", SceneryMeshes.Build(SceneryArchetype.Snag, 0), new Vector3(7.8f, 0f, 0f), 5.6f, new Color(0.54f, 0.50f, 0.46f), snow);
                yield return Frames(2);
                cam.transform.position = new Vector3(0f, 3.3f, -16.5f);
                cam.transform.LookAt(new Vector3(0f, 2.8f, 0f));
                Shoot(cam, Path.Combine(dir, "v11-winter-skeletons.png"));
                Rec("v11-winter-skeletons.png");
                v11Bare.SetActive(false);

                var willows = new GameObject("V36_Willows");
                willows.transform.SetParent(stage.transform, false);
                for (int variant = 0; variant < 3; variant++)
                    Spawn(willows.transform, $"WinterWillow{variant}", SceneryMeshes.BuildBare(SceneryArchetype.Willow, variant),
                        new Vector3((variant - 1) * 5.6f, 0f, 0f), 5.6f, bark, snow);
                cam.transform.position = new Vector3(0f, 2.7f, -13.8f);
                cam.transform.LookAt(new Vector3(0f, 2.3f, 0f));
                Shoot(cam, Path.Combine(dir, "v36-winter-willows.png"));
                Rec("v36-winter-willows.png");
                willows.SetActive(false);

                // V12 close-up of 4 flower shapes + calyx + seed ears
                Shader.SetGlobalVector("_CosmiSceneryWeather", Vector4.zero);
                Shader.SetGlobalVector("_CosmiSeason", new Vector4(1f, 0f, 0f, 0f));
                Shader.SetGlobalVector("_CosmiMeadow", new Vector4(1f, 0f, 0f, 0f));
                Shader.SetGlobalVectorArray("_CosmiBloom", new[]
                {
                    new Vector4(0.95f, 0.78f, 0.22f, 1f),
                    new Vector4(0.96f, 0.94f, 0.90f, 1f),
                    new Vector4(0.92f, 0.40f, 0.56f, 1f),
                    new Vector4(0.54f, 0.42f, 0.88f, 1f),
                });
                var gFlowerMat = PlanetLook.GrassMaterial(grassShader, "verdant_planet", configFlat, 30f, 30f, Season.Spring);
                gFlowerMat.SetVector("_PoleAxis", Shader.GetGlobalVector("_CosmiPoleAxis"));
                owned.Add(gFlowerMat);
                Mesh fMesh = GrassField.BuildClumpMesh(10, 7, 0.4f, 0xF10Eul, "v12_flower_proof");
                Mesh eMesh = GrassField.BuildClumpMesh(12, 0, 0.42f, 0xC1A5Ful, "v12_ear_proof", simpleBlades: true);
                owned.Add(fMesh);
                owned.Add(eMesh);
                var v12Grp = new GameObject("V12");
                v12Grp.transform.SetParent(stage.transform, false);
                var fGo = new GameObject("Flowers");
                fGo.transform.SetParent(v12Grp.transform, false);
                fGo.transform.localPosition = new Vector3(-0.85f, 0f, 0f);
                fGo.transform.localScale = Vector3.one * 2.2f;
                fGo.AddComponent<MeshFilter>().sharedMesh = fMesh;
                fGo.AddComponent<MeshRenderer>().sharedMaterial = gFlowerMat;
                var eGo = new GameObject("Ears");
                eGo.transform.SetParent(v12Grp.transform, false);
                eGo.transform.localPosition = new Vector3(1.12f, 0f, 0f);
                eGo.transform.localScale = Vector3.one * 2.2f;
                eGo.AddComponent<MeshFilter>().sharedMesh = eMesh;
                eGo.AddComponent<MeshRenderer>().sharedMaterial = gFlowerMat;
                yield return Frames(2);
                cam.transform.position = new Vector3(0.05f, 1.72f, -3.65f);
                cam.transform.LookAt(new Vector3(0.05f, 1.08f, 0f));
                Shoot(cam, Path.Combine(dir, "v12-flowers-calyx-ears.png"));
                Rec("v12-flowers-calyx-ears.png");
                v12Grp.SetActive(false);

                // V19 material differentiation: boulder (organic=0), crystal (1), metal ore (2) across dry / rain / post-rain / snow / sand
                var v19Grp = new GameObject("V19");
                v19Grp.transform.SetParent(stage.transform, false);
                Spawn(v19Grp.transform, "Rock", SceneryMeshes.Build(SceneryArchetype.Boulder, 0), new Vector3(-3.0f, 0f, 0f), 2.1f, new Color(0.48f, 0.46f, 0.43f), new Color(0.32f, 0.50f, 0.24f), false, default, default, 0f, 0f);
                Spawn(v19Grp.transform, "Crystal", SceneryMeshes.Build(SceneryArchetype.CrystalCluster, 0), new Vector3(0f, 0f, 0f), 2.1f, new Color(0.48f, 0.85f, 0.92f), new Color(0.92f, 1f, 0.98f), false, default, default, 0f, 1f, 0.35f);
                Spawn(v19Grp.transform, "Metal", SceneryMeshes.Build(SceneryArchetype.Outcrop, 0), new Vector3(3.0f, 0f, 0f), 2.1f, new Color(0.84f, 0.68f, 0.28f), new Color(1f, 0.92f, 0.62f), false, default, default, 0f, 2f, 0.1f);
                cam.transform.position = new Vector3(0f, 1.9f, -6.4f);
                cam.transform.LookAt(new Vector3(0f, 0.9f, 0f));

                var v19States = new (string name, Vector4 cover, Vector4 active)[]
                {
                    ("v19-dry.png", Vector4.zero, Vector4.zero),
                    ("v19-rain.png", new Vector4(0f, 0.95f, 0f, 0f), new Vector4(1f, 0f, 0f, 0f)),
                    ("v19-postrain.png", new Vector4(0f, 0.85f, 0f, 0f), Vector4.zero),
                    ("v19-snow.png", new Vector4(0.85f, 0f, 0f, 0f), new Vector4(0f, 0.5f, 0f, 0f)),
                    ("v19-sand.png", new Vector4(0f, 0f, 0.88f, 0f), new Vector4(0f, 0f, 0.6f, 0f)),
                };
                foreach (var st in v19States)
                {
                    Shader.SetGlobalVector("_CosmiSceneryWeather", st.cover);
                    Shader.SetGlobalVector("_CosmiWeatherActive", st.active);
                    yield return Frames(2);
                    Shoot(cam, Path.Combine(dir, st.name));
                    Rec(st.name);
                }
                v19Grp.SetActive(false);
            }
            finally
            {
                Shader.SetGlobalVector("_CosmiSceneryWeather", Vector4.zero);
                Shader.SetGlobalVector("_CosmiWeatherActive", Vector4.zero);
                Shader.SetGlobalVector("_CosmiSeason", Vector4.zero);
                foreach (Object o in owned) if (o != null) Object.DestroyImmediate(o);
                Object.DestroyImmediate(stage);
            }

            // ---- Stage B: Live Planet Proofs (V13, V14, V20, V21, V22, V23, V24, V25, V26) ----
            var db = Load<GameDatabase>("Assets/_Project/Data/GameDatabase.asset");
            var wild = new List<CreatureDef>();
            var party = new List<CreatureDef>();
            PlanetTypeDef verdant = null, iceType = null;
            foreach (GameDef d in db.All)
            {
                if (d is CreatureDef c) (c.LineId.StartsWith("starter_") ? party : wild).Add(c);
                else if (d is PlanetTypeDef t)
                {
                    if (t.Id == "verdant_planet") verdant = t;
                    else if (t.Id == "ice_crystal_planet") iceType = t;
                }
            }
            party.RemoveAll(c => c.Stage != CreatureStage.Adult);
            string balanceJson = Load<TextAsset>(Copy + "balance.json").text;
            Progression progression = Progression.FromJson(balanceJson);
            var copy = new DemoCopy("zh-TW", Load<TextAsset>(Copy + "strings.json").text, Load<TextAsset>(Copy + "names.json").text,
                Load<TextAsset>(Copy + "affixes.json").text, Load<TextAsset>(Copy + "region-themes.json").text,
                Load<TextAsset>(Copy + "quest-templates.json").text, Load<TextAsset>(Copy + "boss-epithets.json").text);
            var config = new PlanetConfig(RadiusM, float3.zero);
            Assert.That(SeasonCaptureTests.FindForestStamp(config, verdant, out ulong seed, out float3 forestDir, out float3 toward, out _),
                Is.True);

            IEnumerator CaptureRun(PlanetTypeDef pType, ulong runSeed, Season season, string tag, System.Func<RunSession, IEnumerator> body)
            {
                var session = new GameObject($"Wave2_{tag}").AddComponent<RunSession>();
                session.Configure(copy, CombatBalance.FromJson(balanceJson),
                    Load<InputActionAsset>("Assets/_Project/Settings/Input/InputSystem_Actions.inputactions"),
                    Load<Material>("Assets/_Project/Bootstrap/SandboxTerrain.mat"),
                    new RunSetup
                    {
                        PlanetType = pType, Seed = runSeed, Season = season, Radius = RadiusM, BossStage = Stage, Party = party,
                        PartyIds = Enumerable.Range(1, party.Count).ToList(),
                        PartyExp = Enumerable.Repeat(progression.XpThreshold(progression.StarterLevel), party.Count).ToList(),
                        Progression = progression, Materials = MaterialDrops.FromJson(balanceJson),
                        EnvMaterials = EnvMaterials.FromJson(Load<TextAsset>(Copy + "env-materials.json").text),
                    }, wild, _ => { }, terrainShader, toonShader, starsShader,
                    new SceneryShaders(skyShader, grassShader, waterShader, scenery));
                float dl = Time.realtimeSinceStartup + 60f;
                while (!session.StartedForTests && Time.realtimeSinceStartup < dl) yield return null;
                Assert.That(session.StartedForTests, Is.True);
                session.SuspendCameraForTests();
                yield return body(session);
                session.PreviewClimateForTests(null);
                Object.Destroy(session.gameObject);
                yield return null;
            }

            long noonMs = SeasonCaptureTests.FindNoonMs(forestDir);
            long FindSunMs(RunSession session, float targetElevDeg, bool rising)
            {
                float3 up = session.DirectionForTests(session.PlayerPositionForTests);
                float target = math.sin(math.radians(targetElevDeg));
                long bestMs = noonMs;
                float bestScore = float.MaxValue;
                for (int i = 0; i < 720; i++)
                {
                    float a = i * (2f * math.PI / 720f);
                    float e = up.x * math.cos(a) + up.z * math.sin(a);
                    float r = -up.x * math.sin(a) + up.z * math.cos(a);
                    if (rising && r <= 0f) continue;
                    if (!rising && r >= 0f) continue;
                    float score = math.abs(e - target);
                    if (score < bestScore) { bestScore = score; bestMs = (long)(a / (2.0 * math.PI) * SolarClock.DayLengthMs); }
                }
                return bestMs;
            }

            long NextTimeOfDay(long afterMs, long todMs)
            {
                long candidate = todMs;
                while (candidate < afterMs) candidate += SolarClock.DayLengthMs;
                return candidate;
            }

            WeatherState clear = WeatherDynamics.Resolve(new int[WeatherField.AttrCount]);

            // Summer verdant forest: V13/V14 understory & litter, V20 twilight/night/day, V21 wind, V22/V23/V24, V26
            yield return CaptureRun(verdant, seed, Season.Summer, "summer", session => CoSummer(session));
            IEnumerator CoSummer(RunSession session)
            {
                yield return MoveAndSettle(session, forestDir, 40);
                session.AimGroundForTests(toward, 11f, 3.8f);
                long simMs = NextTimeOfDay(session.NowMsForTests, noonMs);
                session.SetSimulationTimeForTests(simMs);
                session.PreviewClimateForTests(clear, new int[4]);
                yield return Frames(6);
                RenderSettings.fogStartDistance = 80f;
                RenderSettings.fogEndDistance = 420f;

                // V13/V14 understory & micro-litter close-up
                // A cold shader cache can leave the terrain invisible after the fixed settling frames.
                bool asyncCompilation = ShaderUtil.allowAsyncCompilation;
                try
                {
                    ShaderUtil.allowAsyncCompilation = false;
                    session.CaptureGroundForTests(Path.Combine(dir, "v13-understory-edge.png"), toward, 11f, 3.8f);
                }
                finally { ShaderUtil.allowAsyncCompilation = asyncCompilation; }
                Rec("v13-understory-edge.png");
                session.CaptureGroundForTests(Path.Combine(dir, "v25-season-summer.png"), toward, 16f, 5.2f);
                Rec("v25-season-summer.png");
                var scatter = session.GetComponent<ScatterField>();
                Matrix4x4 twig = default;
                float canopy = 0f;
                foreach (var candidate in session.GetComponent<GrassField>().TwigsForTests())
                {
                    float3 root = (Vector3)candidate.GetColumn(3);
                    float density = scatter.CanopyDensityAt(root);
                    if (density <= 0.35f || math.abs(density - 0.50f) >= math.abs(canopy - 0.50f)
                        || math.distance(root, session.PlayerPositionForTests) < 2f) continue;
                    twig = candidate;
                    canopy = density;
                }
                Assert.That(canopy, Is.GreaterThan(0.35f), "V14 needs an actual, fully visible canopy twig");
                session.CaptureLitterForTests(Path.Combine(dir, "v14-litter-closeup.png"), twig);
                Rec("v14-litter-closeup.png");

                // V20: vary only the sky, keeping season and simulation state intact.
                foreach (var (label, elevation, rising) in new[] { ("dawn", 10f, true), ("dusk", 10f, false), ("night", -38f, false) })
                {
                    long solarMs = FindSunMs(session, elevation, rising);
                    session.AtmosphereForTests.SolarTimeForTests = solarMs;
                    session.AimGroundForTests(toward, 18f, 6f);
                    yield return Frames(6);
                    Vector3 sun = Shader.GetGlobalVector("_CosmiSunDir");
                    Assert.That(Vector3.Dot(sun, (Vector3)SolarClock.SunDirection(solarMs)), Is.GreaterThan(0.999f));
                    string file = $"v20-verdant-{label}.png";
                    session.CaptureGroundForTests(Path.Combine(dir, file), toward, 18f, 6f);
                    Rec(file);
                }
                session.AtmosphereForTests.SolarTimeForTests = null;

                // Keep one live tree, its shadow and the downwind meadow in the same frame.
                var trees = new List<(long key, float3 pos, ScatterShape shape, float size)>();
                scatter.CopyLiveItemsForTests(trees);
                var tree = trees.Where(t => t.shape == ScatterShape.Tree)
                    .OrderBy(t => math.distancesq(t.pos, session.PlayerPositionForTests)).First();
                float3 normal = config.ToDirection(tree.pos);
                float3 side = math.normalizesafe(math.cross(normal, tree.pos - session.PlayerPositionForTests),
                    PlanetFrame.FromUp(normal).East);
                float3 forward = math.cross(side, normal);
                float3 cameraPos = tree.pos - forward * 5f + side * 3f + normal * 1.8f;
                void TreeShot(string name)
                {
                    session.CapturePoseForTests(Path.Combine(dir, name), cameraPos, tree.pos + normal * 1.5f, normal);
                    Rec(name);
                }

                // V21 calm vs gale
                simMs = NextTimeOfDay(session.NowMsForTests, noonMs);
                session.AimGroundForTests(toward, 12f, 4.2f);
                session.SetSimulationTimeForTests(simMs);
                var galeVec = new int[WeatherField.AttrCount];
                galeVec[(int)WeatherAttr.Wind] = 1000;
                session.PreviewClimateForTests(clear, new int[4]);
                yield return Frames(4);
                // Clear weather still includes the planet's base wind. Isolate shader inputs for each clip.
                var eye = math.normalize(tree.pos + side * 3f);
                var eyeData = new Vector4[8];
                var flowData = new Vector4[8];
                eyeData[0] = new Vector4(eye.x, eye.y, eye.z, 3f);
                flowData[0] = new Vector4(12f, 1f, 0.18f, (float)VortexKind.Eddy);
                foreach (string mode in new[] { "calm", "breeze", "gust", "vortex", "reverse" })
                {
                    for (int frame = 0; frame < 12; frame++)
                    {
                        yield return null;
                        Vector4 saved = Shader.GetGlobalVector("_CosmiWind");
                        float count = Shader.GetGlobalFloat("_CosmiVortexCount");
                        bool vortex = mode == "vortex";
                        var a = vortex ? Shader.GetGlobalVectorArray("_CosmiVortexA") : null;
                        var b = vortex ? Shader.GetGlobalVectorArray("_CosmiVortexB") : null;
                        try
                        {
                            float force = mode switch
                            {
                                "breeze" => 0.32f,
                                "gust" => 0.32f + 1.4f * math.sin(frame * math.PI / 11f),
                                "reverse" => 1.2f,
                                _ => 0f
                            };
                            Shader.SetGlobalVector("_CosmiWind", new Vector4(force, 0.22f * (0.5f + force), 9f,
                                mode == "reverse" ? math.PI : 0f));
                            Shader.SetGlobalFloat("_CosmiVortexCount", vortex ? 1f : 0f);
                            if (vortex)
                            {
                                Shader.SetGlobalVectorArray("_CosmiVortexA", eyeData);
                                Shader.SetGlobalVectorArray("_CosmiVortexB", flowData);
                            }
                            string file = $"v21-{mode}{(frame == 0 ? "" : "-" + frame)}.png";
                            session.CapturePoseForTests(Path.Combine(dir, file), cameraPos, tree.pos + normal * 1.5f, normal);
                            if (frame == 0) Rec(file);
                        }
                        finally
                        {
                            Shader.SetGlobalVector("_CosmiWind", saved);
                            Shader.SetGlobalFloat("_CosmiVortexCount", count);
                            if (a?.Length > 0) Shader.SetGlobalVectorArray("_CosmiVortexA", a);
                            if (b?.Length > 0) Shader.SetGlobalVectorArray("_CosmiVortexB", b);
                        }
                    }
                }

                session.PreviewClimateForTests(WeatherDynamics.Resolve(galeVec), new int[4]);
                yield return new WaitForSeconds(0.25f);
                yield return Frames(4);
                session.CaptureSwardForTests(Path.Combine(dir, "v21-gale-0.png"), toward, 0.25f);
                Rec("v21-gale-0.png");
                yield return new WaitForSeconds(0.35f);
                yield return Frames(4);
                session.CaptureSwardForTests(Path.Combine(dir, "v21-gale-1.png"), toward, 0.25f);
                Rec("v21-gale-1.png");

                // V24 rain start vs post-rain deposit
                session.PreviewClimateForTests(clear, new int[4]);
                yield return Frames(6);
                session.CaptureGroundForTests(Path.Combine(dir, "v24-dry.png"), toward, 12f, 4.2f);
                Rec("v24-dry.png");
                var rainVec = new int[WeatherField.AttrCount];
                rainVec[(int)WeatherAttr.Rain] = 950;
                rainVec[(int)WeatherAttr.Clouds] = 900;
                session.PreviewClimateForTests(WeatherDynamics.Resolve(rainVec), new[] { 900, 0, 0, 0 });
                yield return new WaitForSeconds(0.35f);
                yield return Frames(4);
                session.CaptureGroundForTests(Path.Combine(dir, "v24-rain-active.png"), toward, 12f, 4.2f);
                Rec("v24-rain-active.png");

                session.PreviewClimateForTests(clear, new[] { 850, 0, 0, 0 });
                yield return new WaitForSeconds(0.25f);
                yield return Frames(4);
                session.CaptureGroundForTests(Path.Combine(dir, "v24-postrain-wet.png"), toward, 12f, 4.2f);
                Rec("v24-postrain-wet.png");

                // Presentation probes only. Use the live stand and the same emitters as the event handlers.
                session.PreviewClimateForTests(clear, new int[4]);
                yield return Frames(12);
                TreeShot("v22-canopy.png");
                float3 step = (Vector3)twig.GetColumn(3);
                float3 stepUp = config.ToDirection(step);
                float3 stepDir = math.normalize(math.cross((float3)(Vector3)twig.GetColumn(0), stepUp));
                void StepShot(string name)
                {
                    session.CapturePoseForTests(Path.Combine(dir, name), step - stepDir * 0.55f + stepUp * 1.15f,
                        step + stepUp * 0.18f, stepUp);
                    Rec(name);
                }
                StepShot("v23-before.png");
                session.WeatherViewForTests.EmitStepLeaves(step, stepUp, stepDir, Season.Summer);
                yield return new WaitForSeconds(0.16f);
                StepShot("v23-step.png");
                TreeShot("v26-before.png");
                scatter.Remove(tree.key);
                session.WeatherViewForTests.EmitTreeBurst(tree.pos, normal, true, Season.Summer);
                session.FireViewForTests.Scorch(tree.pos + normal * 0.1f, normal, tree.size * 0.3f, FireKind.Crown, tree.key);
                yield return new WaitForSeconds(0.25f);
                Assert.That(scatter.HasNearModel(tree.key), Is.False);
                Assert.That(scatter.TryGetFarItem(tree.key, out _, out _, out _, out _, out _), Is.False);
                TreeShot("v26-burnt.png");
            }

            // V25 seasonal phenology: Spring, Autumn, Winter on exact same seed & forest spot
            foreach (Season s in new[] { Season.Spring, Season.Autumn, Season.Winter })
            {
                string file = $"v25-season-{s.ToString().ToLowerInvariant()}.png";
                yield return CaptureRun(verdant, seed, s, s.ToString(), session => CoSeason(session, file));
            }
            IEnumerator CoSeason(RunSession session, string file)
            {
                yield return MoveAndSettle(session, forestDir, 35);
                session.AimGroundForTests(toward, 16f, 5.2f);
                session.SetSimulationTimeForTests(NextTimeOfDay(session.NowMsForTests, noonMs));
                session.PreviewClimateForTests(clear, new int[4]);
                yield return Frames(6);
                RenderSettings.fogStartDistance = 80f;
                RenderSettings.fogEndDistance = 420f;
                session.CaptureGroundForTests(Path.Combine(dir, file), toward, 16f, 5.2f);
                Rec(file);
            }

            // V20 ice_crystal_planet contrast
            yield return CaptureRun(iceType, 1, Season.Winter, "ice", session =>
            {
                float3 pDir = session.DirectionForTests(session.PlayerPositionForTests);
                return CoIce(session, pDir);
            });
            IEnumerator CoIce(RunSession session, float3 pDir)
            {
                yield return Frames(25);
                float3 ahead = PlanetFrame.FromUp(pDir).North;
                session.AimGroundForTests(ahead, 18f, 6f);
                session.SetSimulationTimeForTests(NextTimeOfDay(session.NowMsForTests, SeasonCaptureTests.FindNoonMs(pDir)));
                session.PreviewClimateForTests(clear, new int[4]);
                yield return Frames(6);
                session.CaptureGroundForTests(Path.Combine(dir, "v20-ice-day.png"), ahead, 18f, 6f);
                Rec("v20-ice-day.png");
            }

            var sb = new StringBuilder();
            sb.AppendLine("<!doctype html><html lang=\"zh-Hant\"><head><meta charset=\"utf-8\"><title>V11-V26 Proofs</title>");
            sb.AppendLine("<style>body{font-family:system-ui,sans-serif;background:#111;color:#eee;margin:20px}.grid{display:grid;grid-template-columns:repeat(auto-fill,minmax(360px,1fr));gap:12px}figure{margin:0;background:#1c1c1e;border:1px solid #333;border-radius:8px;padding:8px}img{width:100%;border-radius:4px}figcaption{font-size:12px;margin-top:6px}</style></head><body>");
            sb.AppendLine($"<h1>V11–V14, V19–V26 Proofs</h1><p>seed={seed} · R={RadiusM} m</p><div class=\"grid\">");
            foreach (string f in manifest)
                sb.AppendLine($"<figure><a href=\"{f}\"><img src=\"{f}\" loading=\"lazy\"></a><figcaption>{f}</figcaption></figure>");
            sb.AppendLine("</div><script>let frame=0;const clips=document.querySelectorAll('img[src^=v21]:not([src*=gale])');" +
                "setInterval(()=>{frame=(frame+1)%12;for(const img of clips)img.src=img.parentNode.href.replace('.png',(frame?'-'+frame:'')+'.png')},125)</script></body></html>");
            File.WriteAllText(Path.Combine(dir, "index.html"), sb.ToString(), new UTF8Encoding(false));
        }
    }
}
#endif
