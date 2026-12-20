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
    // V03: audits GrassField (14 m / 30 m), ScatterField (90 m) and FarScenery (72-96 m / outer ring) transitions
    // across walk, sprint and high-altitude glide round trips.
    public sealed class VegetationLodAuditTests
    {
        private const string Copy = "Assets/_Project/Data/Copy/";
        private const string Shaders = "Assets/_Project/Art/Shaders/";
        private const float RadiusM = 640f;
        private const CreatureStage Stage = CreatureStage.Adult;

        [System.Serializable]
        private sealed class ModeReport
        {
            public string mode;
            public float speedMps;
            public float heightAboveGroundM;
            public int samples;
            public int maxPendingNearCells;
            public int peakMissingNearWithin14m;
            public int peakNearCameraFocusMismatch;
            public int maxPendingBaseCells;
            public int peakBaseCameraFocusMismatch;
            public int maxScatterPendingCells;
            public int scatterBacklogSamples;
            public int peakHandoffGap72To90m;
            public int peakDoubleRenderOverlap;
            public float overlapMinDistM;
            public float overlapMaxDistM;
            public float maxHeightRatioMismatch;
            public float maxChordVsArcDeltaM;
            public int maxPendingFarTiles;
            public int farBacklogSamples;
        }

        [System.Serializable]
        private sealed class LodAuditReport
        {
            public string planetType;
            public string seed;
            public float radiusM;
            public float grassNearM;
            public float grassRadiusM;
            public float scatterRadiusM;
            public float farFadeInStartM;
            public float farFadeInEndM;
            public float farFadeOutStartM;
            public float farFadeOutEndM;
            public float farConfiguredRadiusM;
            public List<ModeReport> modes = new List<ModeReport>();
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
                ? Path.Combine(Application.dataPath, "..", "Logs", "V03", "baseline")
                : Path.IsPathRooted(env) ? env : Path.Combine(Application.dataPath, "..", env);
            Directory.CreateDirectory(dir);
            return dir;
        }

        [UnityTest]
        [Timeout(900000)]
        public IEnumerator Audit_vegetation_lod_seams_across_walk_sprint_and_glide()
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

            ulong seed = 0;
            float3 originDir = default, right = default;
            for (ulong s = 1; s <= 80 && seed == 0; s++)
            {
                using PlanetTemplates t = TemplatePlanner.Build(config, s, type.TerrainTags, BossDraw.SizeFor(Stage));
                for (int i = 0; i < t.StampIds.Count; i++)
                {
                    TemplateStamp st = t.View.Stamp(i);
                    if (LandformSynth.KindOf(t.StampIds[i]) == "forest" && math.abs(st.Center.y) < 0.5f && !t.View.IsSea(st.Center))
                    {
                        seed = s; originDir = st.Center; right = st.Right; break;
                    }
                }
            }
            Assert.That(seed, Is.Not.EqualTo(0UL), "no forest stamp found in seeds 1..80");

            var session = new GameObject("RunV03Audit").AddComponent<RunSession>();
            session.Configure(copy, CombatBalance.FromJson(balanceJson),
                Load<InputActionAsset>("Assets/_Project/Settings/Input/InputSystem_Actions.inputactions"),
                Load<Material>("Assets/_Project/Bootstrap/SandboxTerrain.mat"),
                new RunSetup
                {
                    PlanetType = type, Seed = seed, Season = Season.Summer, Radius = RadiusM, BossStage = Stage,
                    Party = party, PartyIds = Enumerable.Range(1, party.Count).ToList(),
                    PartyExp = Enumerable.Repeat(progression.XpThreshold(progression.StarterLevel), party.Count).ToList(),
                    Progression = progression, Materials = MaterialDrops.FromJson(balanceJson),
                    EnvMaterials = EnvMaterials.FromJson(Load<TextAsset>(Copy + "env-materials.json").text),
                }, wild, _ => { }, Load<Shader>(Shaders + "ToonTerrain.shader"),
                Load<Shader>(Shaders + "ToonOutlined.shader"), Load<Shader>(Shaders + "Stars.shader"),
                new SceneryShaders(Load<Shader>(Shaders + "ToonSky.shader"), Load<Shader>(Shaders + "ToonGrass.shader"),
                    Load<Shader>(Shaders + "ToonWater.shader"), Load<Shader>(Shaders + "ToonScenery.shader")));

            float deadline = Time.realtimeSinceStartup + 60f;
            while (!session.StartedForTests && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(session.StartedForTests, Is.True);
            session.SuspendCameraForTests();

            float3 cur = session.DirectionForTests(session.PlayerPositionForTests);
            for (int h = 0; h < 8 && math.dot(cur, originDir) < 0.9999f; h++)
            {
                float angle = math.acos(math.clamp(math.dot(cur, originDir), -1f, 1f));
                if (angle <= math.radians(40f)) cur = originDir;
                else
                {
                    float3 axis = math.cross(cur, originDir);
                    if (math.lengthsq(axis) < 1e-6f) axis = math.cross(cur, math.abs(cur.y) < 0.9f ? new float3(0, 1, 0) : new float3(1, 0, 0));
                    cur = math.normalize(math.mul(quaternion.AxisAngle(math.normalize(axis), math.radians(40f)), cur));
                }
                session.PlaceCharacterForTests(cur);
                yield return new WaitForFixedUpdate();
                yield return new WaitForFixedUpdate();
            }

            float settle = Time.realtimeSinceStartup + 30f;
            while (!session.TerrainSettledForTests && Time.realtimeSinceStartup < settle) yield return null;
            for (int f = 0; f < 60; f++) yield return null;

            GrassField grass = session.GetComponent<GrassField>();
            ScatterField scatter = session.GetComponent<ScatterField>();
            FarScenery far = session.GetComponent<FarScenery>();
            Assert.That(grass, Is.Not.Null);
            Assert.That(scatter, Is.Not.Null);
            Assert.That(far, Is.Not.Null);

            Vector4 farFade = far.FarFadeForTests;
            var audit = new LodAuditReport
            {
                planetType = type.Id,
                seed = seed.ToString(),
                radiusM = RadiusM,
                grassNearM = GrassField.NearM,
                grassRadiusM = GrassField.RadiusM,
                scatterRadiusM = ScatterField.RadiusM,
                farFadeInStartM = farFade.x,
                farFadeInEndM = farFade.y,
                farFadeOutStartM = farFade.z,
                farFadeOutEndM = farFade.w,
                farConfiguredRadiusM = far.RadiusMForTests,
            };

            float3 tangent = math.normalize(right - math.dot(right, originDir) * originDir);
            var cellBuf = new List<(float3 centre, bool nearBuilt, bool steep, int grassCount, int nearCount)>();
            var liveBuf = new List<(long key, float3 pos, ScatterShape shape, float size)>();
            var farBuf = new List<(long key, float3 world, float scaledSize, FarShape shape)>();
            var liveMap = new Dictionary<long, (float3 pos, float size)>();
            var farMap = new Dictionary<long, (float3 world, float scaledSize)>();

            (string name, float speed, float height)[] modes =
            {
                ("walk", 5.5f, 1.0f),
                ("sprint", 11.0f, 1.0f),
                ("glide", 22.0f, 14.0f),
            };

            const float travelM = 160f;
            const float dt = 1f / 60f;

            foreach (var mode in modes)
            {
                var rep = new ModeReport
                {
                    mode = mode.name,
                    speedMps = mode.speed,
                    heightAboveGroundM = mode.height,
                    overlapMinDistM = float.MaxValue,
                };
                int stepsPerLeg = math.max(12, Mathf.CeilToInt(travelM / (mode.speed * dt) / 4f));
                float stepM = travelM / stepsPerLeg;
                for (int leg = 0; leg < 2; leg++)
                {
                    for (int s = 0; s <= stepsPerLeg; s++)
                    {
                        float distAlong = leg == 0 ? s * stepM : (stepsPerLeg - s) * stepM;
                        float3 dir = math.normalize(originDir + tangent * (distAlong / RadiusM));
                        session.PlaceCharacterForTests(dir);
                        yield return null;
                        rep.samples++;

                        float3 playerPos = session.PlayerPositionForTests;
                        float3 camPos = session.SurfacePointForTests(dir, mode.height + 3f) - tangent * 6f;
                        float3 grassFocus = grass.LastFocusForTests;
                        float3 farFocus = far.LastFocusForTests;

                        rep.maxPendingNearCells = math.max(rep.maxPendingNearCells, grass.PendingNearCellCountForTests);
                        rep.maxPendingBaseCells = math.max(rep.maxPendingBaseCells, grass.PendingBaseCellCountForTests);
                        rep.maxScatterPendingCells = math.max(rep.maxScatterPendingCells, scatter.PendingCellCountForTests);
                        if (scatter.PendingCellCountForTests > 0) rep.scatterBacklogSamples++;
                        rep.maxPendingFarTiles = math.max(rep.maxPendingFarTiles, far.PendingTileCount);
                        if (far.PendingTileCount > 0) rep.farBacklogSamples++;

                        grass.CopyCellCentresForTests(cellBuf);
                        int missingNear = 0, nearMismatch = 0, baseMismatch = 0;
                        foreach (var c in cellBuf)
                        {
                            if (c.steep) continue;
                            float dPlayer = math.distance(c.centre, playerPos);
                            float dCam = math.distance(c.centre, camPos);
                            float dFocus = math.distance(c.centre, grassFocus);
                            if (dPlayer <= GrassField.NearM && !c.nearBuilt) missingNear++;
                            bool camInNear = dCam <= GrassField.NearM;
                            bool focusInNear = dFocus <= GrassField.NearM + 4f;
                            if (camInNear != focusInNear) nearMismatch++;
                            bool camInBase = dCam <= GrassField.RadiusM;
                            bool focusInBase = dFocus <= GrassField.RadiusM;
                            if (camInBase != focusInBase) baseMismatch++;
                        }
                        rep.peakMissingNearWithin14m = math.max(rep.peakMissingNearWithin14m, missingNear);
                        rep.peakNearCameraFocusMismatch = math.max(rep.peakNearCameraFocusMismatch, nearMismatch);
                        rep.peakBaseCameraFocusMismatch = math.max(rep.peakBaseCameraFocusMismatch, baseMismatch);

                        scatter.CopyLiveItemsForTests(liveBuf);
                        far.CopyBuiltTileItemsForTests(farBuf);
                        liveMap.Clear();
                        farMap.Clear();
                        foreach (var l in liveBuf) if (l.shape == ScatterShape.Tree) liveMap[l.key] = (l.pos, l.size);
                        foreach (var fItem in farBuf)
                            if (fItem.shape is FarShape.Broadleaf or FarShape.Birch or FarShape.Conifer or FarShape.Cypress or FarShape.Palm or FarShape.Umbrella or FarShape.Snag)
                                farMap[fItem.key] = (fItem.world, fItem.scaledSize);

                        int overlap = 0;
                        foreach (var kv in liveMap)
                        {
                            float dFar = math.distance(kv.Value.pos, farFocus);
                            if (farMap.TryGetValue(kv.Key, out var fi))
                            {
                                if (dFar > farFade.x)
                                {
                                    overlap++;
                                    rep.overlapMinDistM = math.min(rep.overlapMinDistM, dFar);
                                    rep.overlapMaxDistM = math.max(rep.overlapMaxDistM, dFar);
                                    float mismatch = math.abs(fi.scaledSize - kv.Value.size) / math.max(0.1f, kv.Value.size);
                                    rep.maxHeightRatioMismatch = math.max(rep.maxHeightRatioMismatch, mismatch);
                                }
                            }
                            float arc = math.acos(math.clamp(math.dot(session.DirectionForTests(kv.Value.pos), dir), -1f, 1f)) * RadiusM;
                            float chord = math.distance(kv.Value.pos, session.SurfacePointForTests(dir, mode.height));
                            rep.maxChordVsArcDeltaM = math.max(rep.maxChordVsArcDeltaM, math.abs(chord - arc));
                        }

                        int gap = 0;
                        foreach (var kv in farMap)
                        {
                            float d = math.distance(kv.Value.world, farFocus);
                            if (d >= farFade.x && d <= ScatterField.RadiusM && !liveMap.ContainsKey(kv.Key)) gap++;
                        }

                        rep.peakDoubleRenderOverlap = math.max(rep.peakDoubleRenderOverlap, overlap);
                        rep.peakHandoffGap72To90m = math.max(rep.peakHandoffGap72To90m, gap);
                    }
                }

                if (rep.overlapMinDistM == float.MaxValue) rep.overlapMinDistM = 0f;
                audit.modes.Add(rep);
            }

            string outDir = OutputDir();
            if (System.Environment.GetEnvironmentVariable("COSMIMERA_CAPTURE") == "1")
            {
                session.PlaceCharacterForTests(originDir);
                for (int f = 0; f < 40; f++) yield return null;
                while (!session.TerrainSettledForTests) yield return null;
                RenderSettings.fogStartDistance = 120f;
                RenderSettings.fogEndDistance = 700f;
                float3 player = session.PlayerPositionForTests;
                session.CapturePoseForTests(Path.Combine(outDir, "lod-14m.png"), player - tangent * 14f + originDir * 2.2f, player + tangent * 14f, originDir);
                session.CapturePoseForTests(Path.Combine(outDir, "lod-30m.png"), player - tangent * 30f + originDir * 6f, player + tangent * 20f, originDir);
                session.CapturePoseForTests(Path.Combine(outDir, "lod-80m-handoff.png"), player - tangent * 10f + originDir * 12f, player + tangent * 80f + originDir * 4f, originDir);
                session.CapturePoseForTests(Path.Combine(outDir, "lod-94m-handoff.png"), player - tangent * 10f + originDir * 16f, player + tangent * 94f + originDir * 4f, originDir);
                session.CapturePoseForTests(Path.Combine(outDir, "lod-outer-ring.png"), player - tangent * 20f + originDir * 28f, player + tangent * 180f, originDir);
                session.CapturePoseForTests(Path.Combine(outDir, "lod-glide-high.png"), player - tangent * 22f + originDir * 26f, player + tangent * 90f - originDir * 4f, originDir);
            }

            File.WriteAllText(Path.Combine(outDir, "lod-audit.json"), JsonUtility.ToJson(audit, true), new UTF8Encoding(false));
            var md = new StringBuilder();
            md.AppendLine("# V03 Vegetation LOD Seam Audit");
            md.AppendLine();
            md.AppendLine($"- Planet: `{audit.planetType}` · seed=`{audit.seed}` · R=`{audit.radiusM} m`");
            md.AppendLine($"- Grass: near `{audit.grassNearM} m`, outer `{audit.grassRadiusM} m`");
            md.AppendLine($"- Scatter: `{audit.scatterRadiusM} m` · FarScenery fade-in `{audit.farFadeInStartM}–{audit.farFadeInEndM} m`, fade-out `{audit.farFadeOutStartM}–{audit.farFadeOutEndM} m` (configured radius `{audit.farConfiguredRadiusM} m`)");
            md.AppendLine();
            md.AppendLine("| Mode | Speed (m/s) | Height (m) | Samples | Max Pend Near / Base | Peak Missing Near ≤14m | Cam/Focus Mismatch Near / Base | Scatter Backlog (max) | Handoff Gap 72–90m | Double-Render Peak (dist m) | Max Height Ratio Mismatch | Glide Chord−Arc Max (m) | Far Backlog (max) |");
            md.AppendLine("|---|---:|---:|---:|---|---:|---|---|---:|---|---:|---:|---|");
            foreach (var m in audit.modes)
            {
                md.AppendLine($"| `{m.mode}` | {m.speedMps:F1} | {m.heightAboveGroundM:F1} | {m.samples} | {m.maxPendingNearCells} / {m.maxPendingBaseCells} | {m.peakMissingNearWithin14m} | {m.peakNearCameraFocusMismatch} / {m.peakBaseCameraFocusMismatch} | {m.scatterBacklogSamples} ({m.maxScatterPendingCells}) | {m.peakHandoffGap72To90m} | {m.peakDoubleRenderOverlap} ({m.overlapMinDistM:F1}–{m.overlapMaxDistM:F1}) | {m.maxHeightRatioMismatch:P1} | {m.maxChordVsArcDeltaM:F2} | {m.farBacklogSamples} ({m.maxPendingFarTiles}) |");
            }
            File.WriteAllText(Path.Combine(outDir, "lod-audit.md"), md.ToString(), new UTF8Encoding(false));

            Object.Destroy(session.gameObject);
            yield return null;
            yield return null;
        }
    }
}
#endif
