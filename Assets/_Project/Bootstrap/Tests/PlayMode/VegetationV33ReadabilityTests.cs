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
    public sealed class VegetationV33ReadabilityTests
    {
        private const string Copy = "Assets/_Project/Data/Copy/";
        private const string Shaders = "Assets/_Project/Art/Shaders/";
        private const float RadiusM = 640f;
        private readonly List<GameObject> _created = new List<GameObject>();

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            for (int i = 0; i < _created.Count; i++)
            {
                if (_created[i] != null) Object.Destroy(_created[i]);
            }
            _created.Clear();
            yield return null;
            yield return null;
        }

        private static long NextNoonMs(RunSession session, float3 dir)
        {
            long target = FindNoonMs(dir);
            long cur = session.NowMsForTests;
            while (target < cur) target += SolarClock.DayLengthMs;
            return target;
        }

        [Serializable]
        private sealed class AuditReport
        {
            public string seed;
            public string planetType;
            public bool glbOverridesActive;
            public int liveScatterAudited;
            public int grassRootsAudited;
            public int modelsAudited;
            public int roadViolations;
            public int buildingViolations;
            public int wallViolations;
            public int landmarkViolations;
            public int cropViolations;
            public int glbColliderViolations;
            public int glbOversizeViolations;
            public int sightlineBlocks;
            public List<string> notes = new List<string>();
        }

        private static T Load<T>(string path) where T : Object
        {
            var a = AssetDatabase.LoadAssetAtPath<T>(path);
            Assert.That(a, Is.Not.Null, path);
            return a;
        }

        private static string OutputDir()
        {
            string env = Environment.GetEnvironmentVariable("COSMIMERA_CAPTURE_DIR");
            string dir = string.IsNullOrWhiteSpace(env)
                ? Path.Combine(Directory.GetCurrentDirectory(), "Logs", "V33", "final")
                : Path.IsPathRooted(env) ? env : Path.Combine(Directory.GetCurrentDirectory(), env);
            Directory.CreateDirectory(dir);
            return dir;
        }

        private static long FindNoonMs(float3 dir)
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

        private static IEnumerator HopTo(RunSession session, float3 targetDir)
        {
            float3 cur = session.DirectionForTests(session.PlayerPositionForTests);
            for (int h = 0; h < 8 && math.dot(cur, targetDir) < 0.9999f; h++)
            {
                float angle = math.acos(math.clamp(math.dot(cur, targetDir), -1f, 1f));
                if (angle <= math.radians(40f)) cur = targetDir;
                else
                {
                    float3 axis = math.cross(cur, targetDir);
                    if (math.lengthsq(axis) < 1e-6f)
                    {
                        axis = math.cross(cur, math.abs(cur.y) < 0.9f ? new float3(0, 1, 0) : new float3(1, 0, 0));
                    }

                    cur = math.normalize(math.mul(quaternion.AxisAngle(math.normalize(axis), math.radians(40f)), cur));
                }

                session.TeleportCharacterForTests(cur);
                yield return new WaitForFixedUpdate();
                yield return new WaitForFixedUpdate();
            }

            float deadline = Time.realtimeSinceStartup + 20f;
            while (!session.TerrainSettledForTests && Time.realtimeSinceStartup < deadline) yield return null;
            for (int f = 0; f < 16; f++) yield return null;
        }

        private static bool SightlineBlocked(RunSession session, float3 from, float3 to, float nearLimitM, out string hitName)
        {
            hitName = null;
            Vector3 delta = (Vector3)(to - from);
            float dist = delta.magnitude;
            if (dist < 0.5f) return false;
            RaycastHit[] hits = Physics.RaycastAll((Vector3)from, delta / dist, math.min(dist * 0.85f, nearLimitM));
            for (int i = 0; i < hits.Length; i++)
            {
                Collider c = hits[i].collider;
                if (c == null || c.isTrigger) continue;
                string n = c.gameObject.name;
                if (n == "Block")
                {
                    hitName = c.transform.parent != null ? c.transform.parent.name + "/Block" : n;
                    return true;
                }
            }

            return false;
        }

        [UnityTest]
        [Timeout(900000)]
        public IEnumerator V33_open_ground_clearance_overrides_and_camera_readability()
        {
            bool capture = Environment.GetEnvironmentVariable("COSMIMERA_CAPTURE") == "1";
            string outDir = OutputDir();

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
            var actions = Load<InputActionAsset>("Assets/_Project/Settings/Input/InputSystem_Actions.inputactions");
            var terrainMat = Load<Material>("Assets/_Project/Bootstrap/SandboxTerrain.mat");
            var overrides = Load<AssetOverrideTable>("Assets/_Project/Bootstrap/Demo/AssetOverrideTable.asset");
            var scenery = new SceneryShaders(Load<Shader>(Shaders + "ToonSky.shader"), Load<Shader>(Shaders + "ToonGrass.shader"),
                Load<Shader>(Shaders + "ToonWater.shader"), Load<Shader>(Shaders + "ToonScenery.shader"));

            const ulong seed = 20261221UL;
            var report = new AuditReport
            {
                seed = seed.ToString(),
                planetType = type.Id,
                glbOverridesActive = true,
            };

            RunSession CreateSession(string name, AssetOverrideTable ovTable)
            {
                var go = new GameObject(name);
                _created.Add(go);
                var s = go.AddComponent<RunSession>();
                s.Configure(copy, CombatBalance.FromJson(balanceJson), actions, terrainMat,
                    new RunSetup
                    {
                        PlanetType = type,
                        Seed = seed,
                        Season = Season.Summer,
                        Radius = RadiusM,
                        BossStage = CreatureStage.Adult,
                        Party = party,
                        PartyIds = Enumerable.Range(1, party.Count).ToList(),
                        PartyExp = Enumerable.Repeat(progression.XpThreshold(progression.StarterLevel), party.Count).ToList(),
                        Progression = progression,
                        Materials = MaterialDrops.FromJson(balanceJson),
                        EnvMaterials = EnvMaterials.FromJson(Load<TextAsset>(Copy + "env-materials.json").text),
                        AssetOverrides = ovTable,
                    }, wild, _ => { }, Load<Shader>(Shaders + "ToonTerrain.shader"),
                    Load<Shader>(Shaders + "ToonOutlined.shader"), Load<Shader>(Shaders + "Stars.shader"), scenery);
                return s;
            }

            RunSession session = CreateSession("RunV33_Glb", overrides);
            float3 combatDir = default;
            try
            {
                float deadline = Time.realtimeSinceStartup + 60f;
                while (!session.StartedForTests && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(session.StartedForTests, Is.True, "RunSession failed to land");
                session.SuspendCameraForTests();
                session.PreviewClimateForTests(WeatherDynamics.Resolve(new int[WeatherField.AttrCount]), new int[4]);

                RunLayout layout = session.LayoutForTests;
                LayoutClearance clearance = session.ClearanceForTests;
                LandmarkLayout landmarks = session.LandmarksForTests;
                ScatterField scatter = session.GetComponent<ScatterField>();
                GrassField grass = session.GetComponent<GrassField>();
                Assert.That(layout, Is.Not.Null);
                Assert.That(clearance, Is.Not.Null);

                // Pick representative POIs: inhabited settlement, ruins/lair (if any), road midpoint, wild spawn.
                RunSettlement inhabited = null;
                RunSettlement ruins = null;
                for (int i = 0; i < layout.Settlements.Count; i++)
                {
                    RunSettlement st = layout.Settlements[i];
                    if (inhabited == null && LayoutClearance.IsInhabited(st.Kind) && st.BuildingCount > 0) inhabited = st;
                    if (ruins == null && !LayoutClearance.IsInhabited(st.Kind)) ruins = st;
                }
                RunRoad road = layout.Roads.Count > 0 ? layout.Roads[0] : null;
                float3 roadDir = road != null && road.Points.Count > 2
                    ? math.normalize(road.Points[road.Points.Count / 2])
                    : session.LandingDirectionForTests;
                float3 roadFwd = road != null && road.Points.Count > 2
                    ? math.normalize(road.Points[math.min(road.Points.Count - 1, road.Points.Count / 2 + 1)] - roadDir)
                    : PlanetFrame.FromUp(roadDir).North;

                var stops = new List<(string label, float3 dir, float3 fwd, float dist, float height, string png)>
                {
                    ("roadside", roadDir, roadFwd, 9f, 4.2f, "v33-roadside-walk.png"),
                };
                if (inhabited != null)
                {
                    float3 gateDir = inhabited.Center;
                    if (inhabited.BuildingCount > 0 && inhabited.FirstBuilding < layout.Buildings.Count)
                    {
                        RunBuilding b = layout.Buildings[inhabited.FirstBuilding];
                        float3 side = math.normalize(math.cross(b.Direction, b.Facing));
                        gateDir = math.normalize(b.Direction + (b.Facing * (b.DepthM * 0.5f + 5f) + side * 2f) / RadiusM);
                        // AimGround places the camera behind the subject. Approach from outside the door.
                        stops.Add(("settlement-gate", gateDir, -b.Facing, 6f, 2.4f, "v33-settlement-gate.png"));
                    }
                    else
                    {
                        stops.Add(("settlement-gate", gateDir, PlanetFrame.FromUp(gateDir).North, 11f, 5.5f, "v33-settlement-gate.png"));
                    }
                }
                if (ruins != null)
                {
                    stops.Add(("ruins", ruins.Center, PlanetFrame.FromUp(ruins.Center).North, 11f, 5.2f, "v33-ruins-walk.png"));
                }
                else
                {
                    report.notes.Add("No Ruins/Lair settlement present on seed 20261221; skipped ruins shot.");
                }

                // Wild combat spawn POI.
                IReadOnlyList<RunSpawn> spawns = session.SpawnsForTests;
                for (int i = 0; i < spawns.Count; i++)
                {
                    if (spawns[i].Role == SpawnRole.Normal)
                    {
                        combatDir = spawns[i].Direction;
                        break;
                    }
                }
                Assert.That(math.lengthsq(combatDir), Is.Positive, "Missing normal combat spawn");
                stops.Add(("combat-zone", combatDir, PlanetFrame.FromUp(combatDir).East, 11f, 4.5f, "v33-combat-zone.png"));

                // Gathering / guidance pickup POI.
                FieldSpecimenView fieldView = session.FieldViewForTests;
                if (fieldView != null && fieldView.transform.childCount > 0)
                {
                    Transform child = fieldView.transform.GetChild(0);
                    float3 pDir = session.DirectionForTests(child.position);
                    stops.Add(("pickup-guidance", pDir, PlanetFrame.FromUp(pDir).North, 8.5f, 3.8f, "v33-pickup-guidance.png"));
                }
                else
                {
                    report.notes.Add("No FieldSpecimen child found; skipped pickup-guidance shot.");
                }

                var scatterItems = new List<(long key, float3 pos, ScatterShape shape, float size)>();
                var auditedKeys = new HashSet<long>();
                float3 overrideShotDir = roadDir;
                float3 overrideShotFwd = roadFwd;

                foreach (var stop in stops)
                {
                    yield return HopTo(session, stop.dir);
                    session.SetSimulationTimeForTests(NextNoonMs(session, stop.dir));
                    session.AimGroundForTests(stop.fwd, stop.dist, stop.height);
                    yield return null;

                    if (scatter != null)
                    {
                        scatter.CopyLiveItemsForTests(scatterItems);
                        for (int i = 0; i < scatterItems.Count; i++)
                        {
                            var it = scatterItems[i];
                            if (!auditedKeys.Add(it.key)) continue;
                            float3 d = math.normalize(it.pos);
                            if (clearance.IsOnRoad(d, 0f)) report.roadViolations++;
                            if (clearance.IsInsideBuilding(d, 0f)) report.buildingViolations++;
                            if (clearance.IsOnWall(d, 0f)) report.wallViolations++;
                            if (landmarks != null && landmarks.IsBlocked(d, 0f)) report.landmarkViolations++;
                            if (clearance.IsOnCropField(d, 0f)) report.cropViolations++;
                            report.liveScatterAudited++;
                        }

                        // Inspect live scatter GameObjects for GLB collider removal and footprint clamping.
                        foreach (Transform child in scatter.transform)
                        {
                            if (!child.gameObject.activeInHierarchy) continue;
                            Transform model = child.Find("Model");
                            if (model == null)
                            {
                                var group = child.GetComponentInChildren<LODGroup>();
                                if (group != null) model = group.transform;
                            }
                            if (model == null) continue;
                            if (model.GetComponentsInChildren<Collider>(true).Length > 0)
                            {
                                report.glbColliderViolations++;
                            }

                            Renderer[] rs = model.GetComponentsInChildren<Renderer>(true);
                            if (rs.Length > 0)
                            {
                                report.modelsAudited++;
                                Bounds b = rs[0].bounds;
                                for (int r = 1; r < rs.Length; r++) b.Encapsulate(rs[r].bounds);
                                // Soft upper sanity bound against runaway unscaled GLBs (largest scatter trees ~14m).
                                float horizRadius = math.max(b.extents.x, b.extents.z);
                                if (horizRadius > 14f)
                                {
                                    report.glbOversizeViolations++;
                                    report.notes.Add($"{child.name} {model.name} radius={horizRadius:F1} m, scale={model.localScale}");
                                }
                            }
                        }
                    }

                    if (grass != null)
                    {
                        int checkedHere = 0;
                        foreach (Matrix4x4 m in grass.RootsForTests())
                        {
                            float3 pos = ((Vector3)m.GetColumn(3));
                            float3 d = session.DirectionForTests(pos);
                            if (clearance.IsOnRoad(d, 0f)) report.roadViolations++;
                            if (clearance.IsInsideBuilding(d, 0f)) report.buildingViolations++;
                            if (clearance.IsOnWall(d, 0f)) report.wallViolations++;
                            if (landmarks != null && landmarks.IsBlocked(d, 0f)) report.landmarkViolations++;
                            if (clearance.IsOnCropField(d, 0f)) report.cropViolations++;
                            report.grassRootsAudited++;
                            if (++checkedHere >= 1500) break;
                        }
                    }

                    float3 subjectPos = session.SurfacePointForTests(stop.dir, 1.2f);
                    float3 camPos = session.CameraPositionForTests;
                    if (SightlineBlocked(session, camPos, subjectPos, math.min(5f, stop.dist * 0.45f), out string hit))
                    {
                        report.sightlineBlocks++;
                        report.notes.Add($"Near-camera occlusion at {stop.label}: {hit}");
                    }

                    if (capture)
                    {
                        session.CaptureGroundForTests(Path.Combine(outDir, stop.png), stop.fwd, stop.dist, stop.height);
                        if (stop.label == "combat-zone")
                            session.CaptureFightForTests(Path.Combine(outDir, "v33-fight.png"));
                    }
                }

                if (capture)
                {
                    yield return HopTo(session, overrideShotDir);
                    session.SetSimulationTimeForTests(NextNoonMs(session, overrideShotDir));
                    session.AimGroundForTests(overrideShotFwd, 14f, 6f);
                    yield return null;
                    session.CaptureGroundForTests(Path.Combine(outDir, "v33-override-glb.png"), overrideShotFwd, 14f, 6f);
                }
            }
            finally
            {
                if (session != null)
                {
                    session.PreviewClimateForTests(null);
                    Object.Destroy(session.gameObject);
                }
            }
            yield return null;
            yield return null;

            // Procedural fallback verification run (AssetOverrides = null).
            RunSession procSession = CreateSession("RunV33_Proc", null);
            try
            {
                float deadline = Time.realtimeSinceStartup + 60f;
                while (!procSession.StartedForTests && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(procSession.StartedForTests, Is.True, "procedural fallback RunSession failed to land");
                procSession.SuspendCameraForTests();
                procSession.PreviewClimateForTests(WeatherDynamics.Resolve(new int[WeatherField.AttrCount]), new int[4]);
                RunLayout procLayout = procSession.LayoutForTests;
                float3 procDir = procLayout.Roads.Count > 0 && procLayout.Roads[0].Points.Count > 2
                    ? math.normalize(procLayout.Roads[0].Points[procLayout.Roads[0].Points.Count / 2])
                    : procSession.LandingDirectionForTests;
                float3 procFwd = procLayout.Roads.Count > 0 && procLayout.Roads[0].Points.Count > 2
                    ? math.normalize(procLayout.Roads[0].Points[math.min(procLayout.Roads[0].Points.Count - 1, procLayout.Roads[0].Points.Count / 2 + 1)] - procDir)
                    : PlanetFrame.FromUp(procDir).North;
                yield return HopTo(procSession, procDir);
                procSession.SetSimulationTimeForTests(NextNoonMs(procSession, procDir));
                if (capture)
                {
                    procSession.AimGroundForTests(procFwd, 14f, 6f);
                    yield return null;
                    procSession.CaptureGroundForTests(Path.Combine(outDir, "v33-override-proc.png"), procFwd, 14f, 6f);
                    yield return HopTo(procSession, combatDir);
                    procSession.SetSimulationTimeForTests(NextNoonMs(procSession, combatDir));
                    procSession.AimGroundForTests(PlanetFrame.FromUp(combatDir).East, 11f, 4.5f);
                    yield return null;
                    procSession.CaptureGroundForTests(Path.Combine(outDir, "v33-combat-proc.png"),
                        PlanetFrame.FromUp(combatDir).East, 11f, 4.5f);
                }
            }
            finally
            {
                if (procSession != null)
                {
                    procSession.PreviewClimateForTests(null);
                    Object.Destroy(procSession.gameObject);
                }
            }
            yield return null;
            yield return null;

            File.WriteAllText(Path.Combine(outDir, "v33-audit.json"), JsonUtility.ToJson(report, true), new UTF8Encoding(false));
            var md = new StringBuilder();
            md.AppendLine("# V33 Integration Readability & Clearance Audit");
            md.AppendLine();
            md.AppendLine($"- Seed: `{report.seed}` · Planet: `{report.planetType}` · GLB Overrides: `{report.glbOverridesActive}`");
            md.AppendLine($"- Live scatter audited: `{report.liveScatterAudited}` · Grass roots audited: `{report.grassRootsAudited}`");
            md.AppendLine($"- Violations: road `{report.roadViolations}`, building `{report.buildingViolations}`, wall `{report.wallViolations}`, landmark `{report.landmarkViolations}`, crop `{report.cropViolations}`");
            md.AppendLine($"- GLB checks: retained colliders `{report.glbColliderViolations}`, oversize (>14 m radius) `{report.glbOversizeViolations}`");
            md.AppendLine($"- Near-camera sightline blocks: `{report.sightlineBlocks}`");
            if (report.notes.Count > 0)
            {
                md.AppendLine();
                md.AppendLine("## Notes");
                foreach (string n in report.notes) md.AppendLine($"- {n}");
            }
            File.WriteAllText(Path.Combine(outDir, "v33-report.md"), md.ToString(), new UTF8Encoding(false));

            Assert.That(report.liveScatterAudited, Is.Positive);
            Assert.That(report.grassRootsAudited, Is.Positive);
            Assert.That(report.modelsAudited, Is.Positive);
            Assert.That(report.sightlineBlocks, Is.Zero, string.Join("; ", report.notes));
            Assert.That(report.roadViolations, Is.EqualTo(0), "scatter/grass entered road");
            Assert.That(report.buildingViolations, Is.EqualTo(0), "scatter/grass entered building");
            Assert.That(report.wallViolations, Is.EqualTo(0), "scatter/grass entered wall");
            Assert.That(report.landmarkViolations, Is.EqualTo(0), "scatter/grass entered landmark");
            Assert.That(report.cropViolations, Is.EqualTo(0), "scatter/grass entered crop field");
            Assert.That(report.glbColliderViolations, Is.EqualTo(0), "imported GLB Model retained colliders");
            Assert.That(report.glbOversizeViolations, Is.EqualTo(0), "scatter model exceeded footprint sanity cap");
        }
    }
}
#endif
