#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.Combat;
using Cosmimera.Creatures;
using Cosmimera.GameData;
using Cosmimera.Planet;
using Cosmimera.Player;
using Cosmimera.WorldGen;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

namespace Cosmimera.Bootstrap.Tests
{
    // P1-18 visual proof (planet-world.md#懸崖): the steepest face a landform stamp makes on a real planet, seen from its
    // foot (Logs/cliff-<planet>-{near,far}.png).
    public sealed class CliffCaptureTests
    {
        private const string Copy = "Assets/_Project/Data/Copy/";
        private const string Shaders = "Assets/_Project/Art/Shaders/";
        private const float RadiusM = 640f;
        private const CreatureStage Stage = CreatureStage.Adult;
        private static readonly string[] PlanetTypes = { "twilight_planet", "mineral_planet", "storm_planet", "verdant_planet" };

        private static T Load<T>(string path) where T : Object
        {
            var a = AssetDatabase.LoadAssetAtPath<T>(path);
            Assert.That(a, Is.Not.Null, path);
            return a;
        }

        [UnityTest]
        [Timeout(900000)]
        public IEnumerator Capture_cliff_faces_when_requested() => TraverseCliff(true);

        [UnityTest]
        public IEnumerator Twilight_orbit_stays_above_rendered_cliff_during_LOD_changes() => TraverseCliff(false);

        private static IEnumerator TraverseCliff(bool capture)
        {
            if (capture && System.Environment.GetEnvironmentVariable("COSMIMERA_CAPTURE") != "1")
            {
                Assert.Ignore("visual proof only: set COSMIMERA_CAPTURE=1 and run without -nographics");
            }

            var db = Load<GameDatabase>("Assets/_Project/Data/GameDatabase.asset");
            var wild = new List<CreatureDef>();
            var party = new List<CreatureDef>();
            var types = new Dictionary<string, PlanetTypeDef>();
            foreach (GameDef d in db.All)
            {
                if (d is CreatureDef c)
                {
                    (c.LineId.StartsWith("starter_") ? party : wild).Add(c);
                }
                else if (d is PlanetTypeDef t)
                {
                    types[t.Id] = t;
                }
            }

            party.RemoveAll(c => c.Stage != CreatureStage.Adult);
            string balanceJson = Load<TextAsset>(Copy + "balance.json").text;
            Progression progression = Progression.FromJson(balanceJson);
            var copy = new DemoCopy("zh-TW", Load<TextAsset>(Copy + "strings.json").text, Load<TextAsset>(Copy + "names.json").text,
                Load<TextAsset>(Copy + "affixes.json").text, Load<TextAsset>(Copy + "region-themes.json").text,
                Load<TextAsset>(Copy + "quest-templates.json").text, Load<TextAsset>(Copy + "boss-epithets.json").text);
            var config = new PlanetConfig(RadiusM, float3.zero);
            string logs = System.IO.Path.Combine(Application.dataPath, "..", "Logs");
            int shotsTaken = 0;

            foreach (string typeId in PlanetTypes)
            {
                if (!capture && typeId != "twilight_planet") continue;
                PlanetTypeDef type = types[typeId];
                ulong seed = 0;
                float3 foot = default, uphill = default;
                for (ulong s = 1; s <= 60 && seed == 0; s++)
                {
                    using PlanetTemplates t = TemplatePlanner.Build(config, s, type.TerrainTags, BossDraw.SizeFor(Stage));
                    if (FindCliff(t.View, out foot, out uphill)) seed = s;
                }

                if (seed == 0)
                {
                    Debug.Log($"CLIFF {typeId}: no cliff in seeds 1–60");
                    continue;
                }

                Debug.Log($"CLIFF {typeId} seed={seed}");
                var session = new GameObject("Run").AddComponent<RunSession>();
                session.Configure(copy, CombatBalance.FromJson(balanceJson),
                    Load<InputActionAsset>("Assets/_Project/Settings/Input/InputSystem_Actions.inputactions"),
                    Load<Material>("Assets/_Project/Bootstrap/SandboxTerrain.mat"),
                    new RunSetup
                    {
                        PlanetType = type, Seed = seed, Radius = RadiusM, BossStage = Stage, Party = party,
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
                if (capture)
                {
                    session.SuspendCameraForTests();
                    // Batch mode otherwise submits no landing frame at all. Exercise the same
                    // URP camera and vertex layouts as gameplay before crossing the planet.
                    var camera = Camera.main;
                    var previous = camera.targetTexture;
                    var preview = RenderTexture.GetTemporary(320, 180, 24);
                    try
                    {
                        camera.targetTexture = preview;
                        yield return null;
                        while (ShaderUtil.anythingCompiling) yield return null;
                    }
                    finally
                    {
                        camera.targetTexture = previous;
                        RenderTexture.ReleaseTemporary(preview);
                    }
                }
                bool formations = capture && System.Environment.GetEnvironmentVariable("COSMIMERA_BEDROCK") == "1";
                float3 formationCentre = default;
                if (formations)
                {
                    var terrain = Object.FindFirstObjectByType<PlanetTerrain>();
                    Transform target = terrain.transform.Find("Bedrock_" + (typeId == "mineral_planet" ? "Arch" :
                        typeId == "twilight_planet" ? "Shelf" : "Range"));
                    if (target == null)
                    {
                        Object.Destroy(session.gameObject);
                        yield return null;
                        continue;
                    }
                    formationCentre = target.position;
                    uphill = target.forward;
                    foot = math.normalize(formationCentre - uphill * 14f);
                }

                // Short hops: the motor allows less than 90° of travel per physics step.
                float3 cur = session.DirectionForTests(session.PlayerPositionForTests);
                for (int h = 0; h < 8 && math.dot(cur, foot) < 0.9999f; h++)
                {
                    float angle = math.acos(math.clamp(math.dot(cur, foot), -1f, 1f));
                    if (angle <= math.radians(40f))
                    {
                        cur = foot;
                    }
                    else
                    {
                        float3 axis = math.cross(cur, foot);
                        if (math.lengthsq(axis) < 1e-6f) axis = math.cross(cur, math.abs(cur.y) < 0.9f ? new float3(0f, 1f, 0f) : new float3(1f, 0f, 0f));
                        cur = math.normalize(math.mul(quaternion.AxisAngle(math.normalize(axis), math.radians(40f)), cur));
                    }

                    session.PlaceCharacterForTests(cur);
                    yield return new WaitForFixedUpdate();
                    yield return new WaitForFixedUpdate();
                }

                deadline = Time.realtimeSinceStartup + 30f;
                for (int f = 0; f < 20; f++) yield return null;
                while (!session.TerrainSettledForTests && Time.realtimeSinceStartup < deadline) yield return null;
                for (int f = 0; f < 60; f++) yield return null;

                if (!capture)
                {
                    try
                    {
                        var rig = Object.FindFirstObjectByType<PlayerCameraRig>();
                        var terrain = Object.FindFirstObjectByType<PlanetTerrain>();
                        Assert.That(session.TerrainSettledForTests, Is.True);
                        for (int i = 0; i < 180; i++)
                        {
                            float3 dir = math.normalize(foot + uphill * (Mathf.PingPong(i * 0.25f, 22f) / RadiusM));
                            session.PlaceCharacterForTests(dir);
                            rig.AddLook(new Vector2(48f, 0f), Vector2.zero, 1f / 60f);
                            yield return null;
                            Vector3 cameraEye = session.CameraPositionForTests;
                            Vector3 up = cameraEye.normalized;
                            var hits = Physics.RaycastAll(cameraEye + up * 80f, -up, 160f);
                            var ground = hits.FirstOrDefault(h => h.transform.parent == terrain.transform &&
                                !h.transform.name.StartsWith("Bedrock_"));
                            Assert.That(ground.collider, Is.Not.Null, $"missing terrain at frame {i}");
                            Assert.That(ground.transform.GetComponent<MeshRenderer>().enabled, Is.True);
                            Assert.That(ground.distance, Is.GreaterThan(80f), $"camera below cliff at frame {i}");
                        }
                    }
                    finally
                    {
                        Object.Destroy(session.gameObject);
                    }
                    yield return null;
                    yield break;
                }
                if (formations)
                {
                    bool range = typeId is "storm_planet" or "verdant_planet";
                    float distance = range ? 78f : 32f;
                    float3 centre = formationCentre;
                    float3 viewpoint = centre - uphill * distance + foot * (range ? 12f : 4f) +
                        math.cross(foot, uphill) * (range ? 21f : 7f);
                    float3 radial = config.ToDirection(viewpoint);
                    float clearance = config.Altitude(viewpoint) - session.SurfaceHeightForTests(radial);
                    Debug.Log($"BEDROCK {typeId} eye clearance {clearance:F2} m");
                    viewpoint += radial * math.max(0f, 1.2f - clearance);
                    float3 look = centre + foot * distance * 0.15f + math.cross(foot, uphill) * (range ? 8f : 0f);
                    string path = System.IO.Path.Combine(logs, "bedrock-" + typeId + ".png");
                    try
                    {
                        session.CapturePoseForTests(path, viewpoint, look, foot);
                        if (typeId == "twilight_planet")
                        {
                            AssertTerrainVisible(session, path, viewpoint, look, foot);
                            float3 up = config.ToDirection(centre);
                            float3 right = math.cross(up, uphill);
                            session.CapturePoseForTests(System.IO.Path.Combine(logs, "bedrock-talus.png"),
                                centre - right * 11f - uphill * 13f + up * 4.5f,
                                centre - right * 7f - uphill * 5f + up * 1f, up);
                            session.CapturePoseForTests(System.IO.Path.Combine(logs, "bedrock-shelf-close.png"),
                                centre + right * 13f - uphill * 12f + up * 6f,
                                centre + right * 4f - uphill * 4f + up * 8f, up);
                            // Both player and eye must enter the vegetation ring. The vista pose
                            // leaves upper colonies beyond the low-spec fade even with a close camera.
                            session.PlaceCharacterForTests(config.ToDirection(centre + right * 3f - uphill * 9f), 8f);
                            yield return new WaitForFixedUpdate();
                            yield return null;
                            session.CapturePoseForTests(System.IO.Path.Combine(logs, "bedrock-shelf-plants.png"),
                                centre + right * 7f - uphill * 10f + up * 13f,
                                centre + right * 3f - uphill * 5f + up * 9f, up);
                            if (System.Environment.GetEnvironmentVariable("COSMIMERA_PERF") == "1")
                                CompareShelfFinish(session.StormCameraForTests);
                        }
                        shotsTaken++;
                    }
                    finally
                    {
                        Object.Destroy(session.gameObject);
                    }
                    yield return null;
                    yield return null;
                    continue;
                }
                RenderSettings.fogStartDistance = 120f;
                RenderSettings.fogEndDistance = 700f;
                string name = "cliff-" + typeId.Replace("_planet", "");
                session.CaptureGroundForTests(System.IO.Path.Combine(logs, name + "-near.png"), uphill, 7f, 2.5f);
                session.CaptureGroundForTests(System.IO.Path.Combine(logs, name + "-far.png"), uphill, 30f, 10f);
                float3 eye = (float3)session.PlayerPositionForTests + foot * 24f;
                float3 downhill = math.normalize(foot * math.dot(uphill, foot) - uphill);
                session.CapturePoseForTests(System.IO.Path.Combine(logs, name + "-vista.png"),
                    eye, eye + downhill - foot * 0.23f, foot);
                shotsTaken++;
                Object.Destroy(session.gameObject);
                yield return null;
                yield return null;
            }

            Assert.That(shotsTaken, Is.GreaterThan(0), "no planet type had a cliff within the searched seeds");
        }

        // Same pose and vegetation, alternating draw order. Includes Editor submission and a readback fence.
        private static void CompareShelfFinish(Camera camera)
        {
            var shelf = Object.FindFirstObjectByType<PlanetTerrain>().transform.Find("Bedrock_Shelf");
            Material stone = shelf.GetComponent<MeshRenderer>().sharedMaterial;
            float finish = stone.GetFloat("_StoneFinish");
            Assert.That(finish, Is.EqualTo(9f));
            var target = RenderTexture.GetTemporary(1280, 720, 24);
            var readback = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            var active = RenderTexture.active;
            var previous = camera.targetTexture;
            var samples = new[] { new List<double>(31), new List<double>(31) };
            var watch = new System.Diagnostics.Stopwatch();
            float fade = stone.GetFloat("_GrassFade");
            Debug.Log($"Shelf fade {fade} roots {stone.GetMatrix("_ShelfRoots")}");
            try
            {
                camera.targetTexture = target;
                // Verify the GPU receives the root positions, independently of the mineral finish.
                Color32[] ReadContact(float distance)
                {
                    stone.SetFloat("_GrassFade", distance);
                    camera.Render();
                    RenderTexture.active = target;
                    readback.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0, false);
                    return readback.GetPixels32();
                }
                var bare = ReadContact(0f);
                var planted = ReadContact(fade);
                int darker = 0;
                for (int i = 0; i < bare.Length; i++)
                    if (bare[i].g - planted[i].g > 4) darker++;
                Debug.Log($"Shelf contact darkened {darker} pixels");
                Assert.That(darker, Is.GreaterThan(100));
                for (int pair = 0; pair < 35; pair++)
                for (int pass = 0; pass < 2; pass++)
                {
                    int enabled = (pair + pass) & 1;
                    stone.SetFloat("_StoneFinish", enabled * finish);
                    watch.Restart();
                    camera.Render();
                    RenderTexture.active = target;
                    readback.ReadPixels(new Rect(0, 0, 1, 1), 0, 0, false);
                    watch.Stop();
                    if (pair >= 4) samples[enabled].Add(watch.Elapsed.TotalMilliseconds);
                }
                foreach (var timings in samples) timings.Sort();
                Debug.Log($"Shelf finish 720p Editor median ms off={samples[0][15]:F3} on={samples[1][15]:F3}");
            }
            finally
            {
                stone.SetFloat("_StoneFinish", finish);
                stone.SetFloat("_GrassFade", fade);
                camera.targetTexture = previous;
                RenderTexture.active = active;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(readback);
            }
        }

        // Live colliders and renderer flags alone cannot catch an absent forward pass.
        private static void AssertTerrainVisible(RunSession session, string path, float3 eye, float3 look, float3 up)
        {
            var terrain = Object.FindFirstObjectByType<PlanetTerrain>();
            var chunks = terrain.GetComponentsInChildren<MeshRenderer>()
                .Where(r => r.sharedMaterial.shader.name == "Cosmimera/ToonTerrain" && !r.forceRenderingOff).ToArray();
            Assert.That(chunks.Length, Is.EqualTo(terrain.ShownCount));
            var image = new Texture2D(2, 2);
            try
            {
                Assert.That(image.LoadImage(System.IO.File.ReadAllBytes(path)), Is.True);
                var visible = image.GetPixels32();
                foreach (var chunk in chunks) chunk.forceRenderingOff = true;
                string control = System.IO.Path.ChangeExtension(path, "hidden.png");
                session.CapturePoseForTests(control, eye, look, up);
                Assert.That(image.LoadImage(System.IO.File.ReadAllBytes(control)), Is.True);
                var hidden = image.GetPixels32();
                int changed = 0;
                for (int i = 0; i < visible.Length; i++)
                    if (math.abs(visible[i].g - hidden[i].g) > 12) changed++;
                Debug.Log($"Twilight terrain contribution {changed}/{visible.Length} pixels");
                Assert.That(changed, Is.GreaterThan(visible.Length / 20), "ground missing from the first rendered frame");
            }
            finally
            {
                foreach (var chunk in chunks) chunk.forceRenderingOff = false;
                Object.Destroy(image);
            }
        }

        // A point ~10 m out from the foot of the steepest face (rise/run >= 1.2) in a stamp's full-weight core, and the
        // uphill heading toward that face. Templates only: the procedural noise adds little at this scale.
        private static bool FindCliff(TemplateView view, out float3 foot, out float3 uphill)
        {
            foot = uphill = default;
            float best = 1.2f;
            for (int i = 0; i < view.Count; i++)
            {
                TemplateStamp s = view.Stamp(i);
                float step = s.TanHalf * 0.55f / 40f;
                float runM = step * RadiusM * 2f;
                for (int gy = -39; gy <= 39; gy++)
                {
                    for (int gx = -39; gx <= 39; gx++)
                    {
                        float3 d = math.normalize(s.Center + (s.Right * gx + s.Up * gy) * step);
                        if (view.IsSea(d)) continue;
                        float3 e = math.normalize(d + s.Right * step), w = math.normalize(d - s.Right * step);
                        float3 n = math.normalize(d + s.Up * step), so = math.normalize(d - s.Up * step);
                        float dx = (view.Apply(e, 0f) - view.Apply(w, 0f)) / runM;
                        float dy = (view.Apply(n, 0f) - view.Apply(so, 0f)) / runM;
                        float rise = math.sqrt(dx * dx + dy * dy);
                        if (rise <= best) continue;
                        float3 up = math.normalize(s.Right * dx + s.Up * dy);
                        float3 at = math.normalize(d - up * (10f / RadiusM));
                        if (view.IsSea(at)) continue;
                        best = rise;
                        foot = at;
                        uphill = up;
                    }
                }
            }

            return best > 1.2f;
        }
    }
}
#endif
