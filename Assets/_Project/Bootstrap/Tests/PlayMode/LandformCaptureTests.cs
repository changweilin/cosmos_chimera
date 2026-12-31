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
    // P3-28 / P3-24(b) visual proof: screenshots of each LandformSynth v2 landform on a real planet
    // (Logs/landform-<kind>-<planet>-{near,far}.png).
    public sealed class LandformCaptureTests
    {
        private const string Copy = "Assets/_Project/Data/Copy/";
        private const string Shaders = "Assets/_Project/Art/Shaders/";
        private const float RadiusM = 640f;
        private const CreatureStage Stage = CreatureStage.Adult;

        // Planet type → the v2 landforms its affinity tags prefer, so a few seeds are enough to find them.
        private static readonly (string type, string[] kinds)[] Wanted =
        {
            ("ice_crystal_planet", new[] { "tundra", "glacier", "cirque", "moraine" }),
            ("verdant_planet", new[] { "grassland", "swamp" }),
            ("mineral_planet", new[] { "desert", "karst" }),
            ("storm_planet", new[] { "mountain", "granite_domes" }),
            ("lava_planet", new[] { "basalt_terrace" }),
            ("twilight_planet", new[] { "slate_cliffs" }),
        };

        private static T Load<T>(string path) where T : Object
        {
            var a = AssetDatabase.LoadAssetAtPath<T>(path);
            Assert.That(a, Is.Not.Null, path);
            return a;
        }

        private static bool GaleProbe(string planet, string kind) => planet == "gale_planet" &&
            kind is "desert" or "plateau" && System.Environment.GetEnvironmentVariable("COSMIMERA_GALE_PROBE") == "1";

        private static bool StormProbe(string planet, string kind) => planet == "storm_planet" &&
            kind is "plateau" or "archipelago" && System.Environment.GetEnvironmentVariable("COSMIMERA_STORM_PROBE") == "1";

        private static bool IsMineralCapture(string kind) => kind is "desert" or "canyon" or "karst" or "granite_domes" or "slate_cliffs";

        private static bool IsBlockingCollider(Collider c)
        {
            if (c == null || c.isTrigger) return false;
            string n = c.gameObject.name;
            if (n == "Chunk" || n == "Terrain" || n.StartsWith("IceBridge_")) return false;
            if (c.GetComponentInParent<PlanetTerrain>() != null) return false;
            return true;
        }

        private static bool IsNearRoadOrBridge(RunSession session, float3 dir, float clearanceM)
        {
            RunLayout layout = session.LayoutForTests;
            if (layout?.Roads == null) return false;
            float r = session.RadiusForTests;
            for (int ri = 0; ri < layout.Roads.Count; ri++)
            {
                RunRoad road = layout.Roads[ri];
                if (road?.Points == null || road.Points.Count < 2) continue;
                float pad = road.WidthM * 0.5f + clearanceM;
                for (int pi = 0; pi < road.Points.Count - 1; pi++)
                {
                    float3 a = road.Points[pi];
                    float3 b = road.Points[pi + 1];
                    float3 ab = b - a;
                    float lenSq = math.lengthsq(ab);
                    float t = lenSq > 1e-8f ? math.saturate(math.dot(dir - a, ab) / lenSq) : 0f;
                    float3 closest = math.normalize(a + ab * t);
                    if (math.distance(closest, dir) * r < pad) return true;
                }
            }
            return false;
        }

        private static bool IsFloorPoseClear(RunSession session, Vector3 eye, Vector3 target, out float minClearanceM)
        {
            minClearanceM = float.PositiveInfinity;
            float3 eyeDir = session.DirectionForTests(eye);
            float3 targetDir = session.DirectionForTests(target);
            float minSea = PlanetLook.SeaLevelM + 0.15f;
            if (session.SurfaceHeightForTests(eyeDir) < minSea || session.SurfaceHeightForTests(targetDir) < minSea)
            {
                minClearanceM = 0f;
                return false;
            }

            if (IsNearRoadOrBridge(session, eyeDir, 1.5f) || IsNearRoadOrBridge(session, targetDir, 1.5f))
            {
                minClearanceM = 0f;
                return false;
            }

            Collider[] overlaps = Physics.OverlapSphere(eye, 0.55f);
            for (int i = 0; i < overlaps.Length; i++)
            {
                if (!IsBlockingCollider(overlaps[i])) continue;
                minClearanceM = 0f;
                return false;
            }

            Vector3 delta = target - eye;
            float dist = delta.magnitude;
            if (dist < 1e-3f) return true;
            Vector3 fwd = delta / dist;
            RaycastHit[] hits = Physics.SphereCastAll(eye, 0.32f, fwd, dist * 0.9f);
            for (int i = 0; i < hits.Length; i++)
            {
                if (!IsBlockingCollider(hits[i].collider)) continue;
                if (hits[i].distance < minClearanceM) minClearanceM = hits[i].distance;
            }

            return !float.IsFinite(minClearanceM);
        }

        private static bool TryPickClearFloorPose(RunSession session, float3 originDir, float3 preferredForward,
            float eyeOffsetM, float eyeHeightM, float lookAheadM, float targetHeightM,
            float[] lateralShiftsM, float[] azimuthDegs, out Vector3 eye, out Vector3 target, out Vector3 up,
            bool requireDry = true)
        {
            float3 baseUp = originDir;
            float3 baseFwd = math.normalize(preferredForward - baseUp * math.dot(preferredForward, baseUp));
            float3 baseRight = math.normalize(math.cross(baseUp, baseFwd));
            float bestClearance = -1f;
            eye = default;
            target = default;
            up = baseUp;

            for (int ai = 0; ai < azimuthDegs.Length; ai++)
            {
                float rad = math.radians(azimuthDegs[ai]);
                float3 fwd = math.normalize(baseFwd * math.cos(rad) + baseRight * math.sin(rad));
                float3 right = math.normalize(math.cross(baseUp, fwd));
                for (int li = 0; li < lateralShiftsM.Length; li++)
                {
                    float shift = lateralShiftsM[li];
                    float3 anchor = math.normalize(originDir + right * (shift / RadiusM));
                    float3 localFwd = math.normalize(fwd - anchor * math.dot(fwd, anchor));
                    float3 eyeDir = math.normalize(anchor + localFwd * (eyeOffsetM / RadiusM));
                    float3 targetDir = math.normalize(anchor + localFwd * (lookAheadM / RadiusM));
                    Vector3 candEye = session.SurfacePointForTests(eyeDir, eyeHeightM);
                    Vector3 candTarget = session.SurfacePointForTests(targetDir, targetHeightM);
                    float clearance;
                    bool clear = requireDry
                        ? IsFloorPoseClear(session, candEye, candTarget, out clearance)
                        : IsFloorPoseClearIgnoreWater(session, candEye, candTarget, out clearance);
                    if (clear)
                    {
                        eye = candEye;
                        target = candTarget;
                        up = anchor;
                        return true;
                    }

                    if (clearance > bestClearance)
                    {
                        bestClearance = clearance;
                        eye = candEye;
                        target = candTarget;
                        up = anchor;
                    }
                }
            }

            return false;
        }

        private static bool IsFloorPoseClearIgnoreWater(RunSession session, Vector3 eye, Vector3 target, out float minClearanceM)
        {
            minClearanceM = float.PositiveInfinity;
            float3 eyeDir = session.DirectionForTests(eye);
            float3 targetDir = session.DirectionForTests(target);
            if (IsNearRoadOrBridge(session, eyeDir, 1.5f) || IsNearRoadOrBridge(session, targetDir, 1.5f))
            {
                minClearanceM = 0f;
                return false;
            }

            Collider[] overlaps = Physics.OverlapSphere(eye, 0.55f);
            for (int i = 0; i < overlaps.Length; i++)
            {
                if (!IsBlockingCollider(overlaps[i])) continue;
                minClearanceM = 0f;
                return false;
            }

            Vector3 delta = target - eye;
            float dist = delta.magnitude;
            if (dist < 1e-3f) return true;
            Vector3 fwd = delta / dist;
            RaycastHit[] hits = Physics.SphereCastAll(eye, 0.32f, fwd, dist * 0.9f);
            for (int i = 0; i < hits.Length; i++)
            {
                if (!IsBlockingCollider(hits[i].collider)) continue;
                if (hits[i].distance < minClearanceM) minClearanceM = hits[i].distance;
            }

            return !float.IsFinite(minClearanceM);
        }

        [UnityTest]
        [Timeout(1800000)]
        public IEnumerator Capture_each_new_landform_when_requested()
        {
            string capture = System.Environment.GetEnvironmentVariable("COSMIMERA_CAPTURE");
            if (capture == "verdant-art")
            {
                yield return CaptureLandforms("forest-all", "verdant_planet");
                yield return CaptureLandforms("river_valley-all", "verdant_planet");
                yield break;
            }
            if (capture == "radiant-art")
            {
                yield return CaptureLandforms("eternal_day-all", "radiant_planet");
                yield return CaptureLandforms("river_valley-all", "radiant_planet");
                yield break;
            }
            if (capture == "ocean-art")
            {
                yield return CaptureLandforms("archipelago-shore", "ocean_planet");
                yield return CaptureLandforms("swamp-all", "ocean_planet");
                yield break;
            }
            if (capture == "metal-art")
            {
                yield return CaptureLandforms("mountain-all", "metal_planet");
                yield return CaptureLandforms("granite-all", "metal_planet");
                yield break;
            }
            if (capture == "mineral-art")
            {
                yield return CaptureLandforms("canyon-all", "mineral_planet");
                yield return CaptureLandforms("cave-rock", "mineral_planet");
                yield break;
            }
            yield return CaptureLandforms(capture);
        }

        private static IEnumerator CaptureLandforms(string capture, string artPlanet = null)
        {
            bool iceWeather = capture == "ice-weather";
            bool edges = capture == "habitat-edges";
            bool habitats = capture == "habitats" || edges;
            bool cradle = capture == "cradle";
            bool mineral = IsMineralCapture(capture);
            var (targetKind, paintId, prefix) = capture switch
            {
                "grassland-all" => ("grassland", 1f, "grassland"),
                "forest-all" => ("forest", 2f, "forest"),
                "swamp-all" => ("swamp", 3f, "swamp"),
                "mountain-ridge" => ("mountain", 21f, "mountain-ridge"),
                "eternal_day-all" => ("eternal_day", 23f, "eternal_day"),
                "eternal_night-all" => ("eternal_night", 24f, "eternal_night"),
                "archipelago-all" => ("archipelago", 22f, "archipelago"),
                "archipelago-shore" => ("archipelago", 22f, "archipelago-shore"),
                "mountain-all" => ("mountain", 21f, "mountain"),
                "plateau-all" => ("plateau", 20f, "plateau"),
                "basalt-all" => ("basalt_terrace", 19f, "basalt_terrace"),
                "volcano-all" => ("volcano", 17f, "volcano"),
                "cave-all" => ("cave", 18f, "cave"),
                "cave-rock" => ("cave", 18f, "cave-rock"),
                "rift_valley-all" => ("rift_valley", 16f, "rift_valley"),
                "fjord-all" => ("fjord", 15f, "fjord"),
                "river_valley-all" => ("river_valley", 14f, "river_valley"),
                "slate-all" => ("slate_cliffs", 10f, "slate"),
                "granite-all" => ("granite_domes", 9f, "granite"),
                "karst-all" => ("karst", 8f, "karst"),
                "desert-all" => ("desert", 6f, "desert"),
                "canyon-all" => ("canyon", 7f, "canyon"),
                "ice_field-all" => ("ice_field", 11f, "ice_field"),
                "glacier-all" => ("glacier", 12f, "glacier"),
                "moraine-all" => ("moraine", 13f, "moraine"),
                "cirque-all" => ("cirque", 4f, "cirque"),
                "tundra-all" => ("tundra", 5f, "tundra"),
                _ => (null, 0f, null),
            };
            bool allPlanets = targetKind != null;
            if (capture != "1" && !habitats && !iceWeather && !cradle && !mineral && !allPlanets)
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
            var stage = cradle ? CreatureStage.Juvenile : Stage;
            var config = new PlanetConfig(cradle ? DemoGame.RadiusFor(PlanetSize.Asteroid) : RadiusM, float3.zero);
            var targets = Wanted;
            if (allPlanets)
            {
                // Ice field, fjord and four glacial affinities fill all six slots on ice crystals.
                bool cold = IsCold(targetKind) || targetKind == "fjord";
                targets = types.Keys.Where(id => cold || id != "ice_crystal_planet").OrderBy(id => id)
                    .Select(id => (id, new[] { targetKind })).ToArray();
                Assert.That(targets.Length, Is.EqualTo(cold ? 10 : 9));
                string planet = artPlanet ?? System.Environment.GetEnvironmentVariable("COSMIMERA_CAPTURE_PLANET");
                if (!string.IsNullOrEmpty(planet))
                    targets = new[] { targets.Single(t => t.Item1 == planet) };
            }
            if (mineral) targets = new[] { ("mineral_planet", new[] { capture }) };
            if (cradle)
            {
                var host = new GameObject("Cradle definition");
                host.SetActive(false);
                var definition = host.AddComponent<DemoGame>().ResolveCradlePlanetType();
                types[definition.Id] = definition;
                targets = new[] { (definition.Id, TemplatePlanner.Kinds(DemoGame.BeginnerQuestSeed,
                    definition.TerrainTags, TemplatePlanner.CountFor(BossDraw.SizeFor(stage)), out _)) };
                Object.Destroy(host);
            }
            string logs = System.IO.Path.Combine(Application.dataPath, "..", "Logs");
            if (artPlanet == "verdant_planet") logs = MeadowCaptureTests.OutputDir();
            if (habitats)
            {
                logs = MeadowCaptureTests.OutputDir();
                targets = edges ? new[]
                {
                    ("verdant_planet", new[] { "grassland", "swamp" }),
                    ("storm_planet", new[] { "mountain", "granite_domes" }),
                    ("mineral_planet", new[] { "desert" }),
                    ("metal_planet", new[] { "plateau" }),
                } : new[]
                {
                    ("verdant_planet", new[] { "forest", "swamp" }),
                    ("storm_planet", new[] { "mountain", "granite_domes" }),
                    ("mineral_planet", new[] { "canyon" }),
                    ("lava_planet", new[] { "basalt_terrace" }),
                    ("twilight_planet", new[] { "eternal_night" }),
                    ("metal_planet", new[] { "plateau" }),
                    ("verdant_planet", new[] { "grassland", "ice_field" }),
                    ("mineral_planet", new[] { "desert", "karst" }),
                    ("ice_crystal_planet", new[] { "tundra", "glacier", "cirque", "moraine" }),
                    ("verdant_planet", new[] { "cave" }),
                    ("ocean_planet", new[] { "river_valley" }),
                    ("ocean_planet", new[] { "archipelago" }),
                    ("ice_crystal_planet", new[] { "fjord" }),
                    ("gale_planet", new[] { "rift_valley" }),
                    ("radiant_planet", new[] { "eternal_day" }),
                    ("lava_planet", new[] { "volcano" }),
                    ("twilight_planet", new[] { "slate_cliffs" }),
                };
                string planet = System.Environment.GetEnvironmentVariable("COSMIMERA_CAPTURE_PLANET");
                if (!string.IsNullOrEmpty(planet))
                {
                    targets = targets.Where(t => t.type == planet).ToArray();
                    Assert.That(targets, Is.Not.Empty, planet);
                }
            }

            // Rebuild vegetation, snow line and weather with the same terrain and camera in each season.
            foreach ((string typeId, string[] kinds) in targets)
            foreach (Season? season in allPlanets && Seasons.ForPlanet(0, typeId).HasValue
                ? System.Enum.GetValues(typeof(Season)).Cast<Season?>() : new Season?[] { null })
            {
                if (iceWeather && typeId != "ice_crystal_planet") continue;
                if (artPlanet is "mineral_planet" or "ocean_planet" or "radiant_planet" && season != Season.Summer) continue;
                if (capture == "cave-rock" && season.HasValue && season != Season.Summer) continue;
                if (StormProbe(typeId, targetKind) && season != Season.Summer) continue;
                if (GaleProbe(typeId, targetKind) && season != Season.Summer) continue;
                bool twilight = typeId == "twilight_planet" && targetKind is "eternal_day" or "eternal_night"
                    && System.Environment.GetEnvironmentVariable("COSMIMERA_TWILIGHT_PROBE") == "1";
                if (twilight && season != Season.Summer) continue;
                Assert.That(types.ContainsKey(typeId), Is.True, typeId);
                PlanetTypeDef type = types[typeId];
                int count = TemplatePlanner.CountFor(BossDraw.SizeFor(stage));
                ulong seed = cradle ? DemoGame.BeginnerQuestSeed : 0;
                int most = -1;
                for (ulong s = 1; !cradle && s <= 80; s++)
                {
                    string[] drawn = TemplatePlanner.Kinds(s, type.TerrainTags, count, out var placements);
                    int found = drawn.Intersect(kinds).Count();
                    // Leave enough solar elevation for both full daylight and night at the camera.
                    if ((IsCold(targetKind) || targetKind is "river_valley" or "fjord" or "rift_valley" or "volcano" or "cave" or "basalt_terrace" or "plateau" or "desert" or "mountain" or "archipelago" or "eternal_day" or "eternal_night") && found > 0 && math.abs(placements[System.Array.IndexOf(drawn, targetKind)].Center.y) > 0.91f)
                        continue;
                    if (found > most)
                    {
                        most = found;
                        seed = s;
                    }
                }

                var shots = new List<(string landform, float3 dir, float3 toward)>();
                using (PlanetTemplates t = TemplatePlanner.Build(config, seed, type.TerrainTags, BossDraw.SizeFor(stage)))
                {
                    Debug.Log($"LANDFORM {typeId} seed={seed} ids={string.Join(",", t.StampIds)}");
                    TemplateView view = t.View;
                    if (cradle)
                    {
                        for (int k = 0; k < 64; k++)
                        {
                            float3 dir = math.normalize(new float3(math.cos(k), 0.15f, math.sin(k)));
                            if (view.IsSea(dir) || view.TryGetStamp(dir, out _, out _)) continue;
                            shots.Add(("grassland", dir, new float3(-dir.z, 0, dir.x)));
                            break;
                        }
                    }
                    var seen = new HashSet<string>();
                    for (int i = 0; i < t.StampIds.Count; i++)
                    {
                        string kind = LandformSynth.KindOf(t.StampIds[i]);
                        if (System.Array.IndexOf(kinds, kind) < 0 || !seen.Add(kind))
                        {
                            continue;
                        }

                        if (edges)
                        {
                            var profile = TemplatePlanner.SurfaceProfile(t, typeId);
                            var stampEdge = view.Stamp(i);
                            var noise = PlanetHeight.ForPlanet(config, seed);
                            float best = float.PositiveInfinity;
                            float3 point = default, outward = default;
                            for (int j = 0; j < 48; j++)
                            {
                                float angle = j * math.PI / 24f;
                                float3 axis = stampEdge.Right * math.cos(angle) + stampEdge.Up * math.sin(angle);
                                for (int k = 1; k <= 96; k++)
                                {
                                    float3 p = math.normalize(stampEdge.Center + axis * (stampEdge.TanHalf * k / 56f));
                                    if (profile(p).Id == kind) continue;
                                    float3 inside = math.normalize(p - axis * (7f / RadiusM));
                                    if (profile(inside).Id != kind || view.IsSea(p) || view.IsSea(inside)) break;
                                    float a = view.Apply(inside, noise.Sample(inside));
                                    float b = view.Apply(p, noise.Sample(p));
                                    if (math.min(a, b) > 2.5f && math.abs(a - b) < best)
                                    {
                                        best = math.abs(a - b);
                                        point = p;
                                        outward = axis;
                                    }
                                    break;
                                }
                            }
                            Assert.That(math.isfinite(best), Is.True, kind);
                            Debug.Log($"HABITAT {kind} / {profile(point).Id} at {point}");
                            shots.Add((kind, point, math.normalize(math.cross(point, outward) - outward * 0.48f)));
                            continue;
                        }
                        if ((allPlanets || habitats) && (kind == "river_valley" || capture == "cave-all"))
                        {
                            Assert.That(RiverbedCaptureTests.FindRiver(view, out var channel, out var along, i), Is.True, typeId);
                            shots.Add((kind, channel, along));
                            continue;
                        }
                        TemplateStamp stamp = view.Stamp(i);
                        if (capture == "mountain-ridge" || artPlanet == "metal_planet")
                        {
                            // A central shot often lands on a meadow. Look across the steepest dry flank.
                            float rise = 0f;
                            for (int u = -10; u <= 10; u++)
                            for (int v = -8; v <= 8; v++)
                            {
                                float3 p = stamp.Center + (stamp.Right * u + stamp.Up * v) * (stamp.TanHalf / 20f);
                                float3 a = math.normalize(p);
                                float3 b = math.normalize(p + stamp.Up * (10f / RadiusM));
                                if (view.IsSea(a) || view.IsSea(b)) continue;
                                float dh = view.Apply(b, 0f) - view.Apply(a, 0f);
                                if (math.abs(dh) <= rise) continue;
                                rise = math.abs(dh);
                                shots.Clear();
                                shots.Add((kind, dh > 0 ? a : b, math.normalize(stamp.Right + math.sign(dh) * stamp.Up * 0.72f)));
                            }
                            continue;
                        }
                        if (allPlanets && kind == "plateau")
                        {
                            // Look along the lip so the cap and the exposed beds share the frame.
                            for (int k = 1; k <= 80; k++)
                            {
                                float3 lip = math.normalize(stamp.Center + stamp.Right * (stamp.TanHalf * k / 100f));
                                if (view.Apply(lip, 0f) > stamp.Amplitude * 0.76f) continue;
                                Assert.That(view.IsSea(lip), Is.False, typeId);
                                shots.Add((kind, lip, math.normalize(stamp.Up + stamp.Right * 0.32f)));
                                break;
                            }
                            continue;
                        }
                        if ((allPlanets || habitats) && kind == "volcano")
                        {
                            // Look across the cone so the crater rim and the apron both break the skyline.
                            float3 flank = math.normalize(stamp.Center + stamp.Right * (stamp.TanHalf * 0.43f));
                            Assert.That(view.IsSea(flank), Is.False, typeId);
                            shots.Add((kind, flank, math.normalize(stamp.Up - stamp.Right * 0.62f)));
                            continue;
                        }
                        if (allPlanets && (kind is "rift_valley" or "basalt_terrace" || capture == "cave-rock"))
                        {
                            // The channel can be submerged. Find a dry scarp above the water or lava.
                            for (int k = 1; k <= 48 && shots.Count == 0; k++)
                            for (int j = 0; j < 16; j++)
                            {
                                float angle = j * (2f * math.PI / 16f);
                                float3 across = stamp.Right * math.cos(angle) + stamp.Up * math.sin(angle);
                                float3 slope = math.normalize(stamp.Center + across * (stamp.TanHalf * k / 96f));
                                if (view.IsSea(slope) || view.Apply(slope, 0f) < stamp.Amplitude * 0.27f) continue;
                                shots.Add((kind, slope, math.normalize(math.cross(slope, across) + across * 0.52f)));
                                break;
                            }
                            continue;
                        }
                        if ((allPlanets || habitats) && kind == "fjord")
                        {
                            // Frame a dry bank across the inlet, inside the full-weight core.
                            for (int k = 0; k < 96; k++)
                            {
                                float angle = k * (2f * math.PI / 96f);
                                float3 radial = stamp.Right * math.cos(angle) + stamp.Up * math.sin(angle);
                                float3 sea = math.normalize(stamp.Center + radial * (stamp.TanHalf * 0.46f));
                                if (!view.IsSea(sea)) continue;
                                float3 across = math.normalize(math.cross(sea, radial));
                                for (int m = 1; m <= 28; m++)
                                {
                                    float3 bank = math.normalize(sea + across * (m / RadiusM));
                                    if (view.IsSea(bank)) continue;
                                    float3 inland = math.normalize(bank + across * (3f / RadiusM));
                                    if (view.IsSea(inland)) continue;
                                    shots.Add((kind, inland, math.normalize(across + radial * 0.85f)));
                                    break;
                                }
                                if (shots.Count > 0) break;
                            }
                            continue;
                        }
                        bool polarCoast = kind is "eternal_day" or "eternal_night";
                        if (capture == "archipelago-shore" || polarCoast || ((habitats || StormProbe(typeId, kind)) && kind == "archipelago"))
                        {
                            // Check the rendered height too: shallow bays can be dry after noise blending.
                            var noise = PlanetHeight.ForPlanet(config, seed);
                            float best = float.PositiveInfinity;
                            int steps = polarCoast ? 24 : 12;
                            float spacing = stamp.TanHalf / (polarCoast ? 40f : 24f);
                            float3 offshore = polarCoast ? -stamp.Right : stamp.Up;
                            float3 coast = polarCoast ? stamp.Up : stamp.Right;
                            for (int u = -steps; u <= steps; u++)
                            for (int v = -steps; v <= steps; v++)
                            {
                                float3 p = math.normalize(stamp.Center + (stamp.Right * u + stamp.Up * v) * spacing);
                                if (view.IsSea(p)) continue;
                                float height = view.Apply(p, noise.Sample(p));
                                float3 sea = math.normalize(p + offshore * ((polarCoast ? 13f : 10f) / RadiusM));
                                float score = math.abs(height - 2.8f) + (view.IsSea(sea) ? 0f : 1f);
                                if (polarCoast && view.Apply(sea, noise.Sample(sea)) > PlanetLook.SeaLevelM - 0.6f) score += 8f;
                                if (height < 1f || score >= best) continue;
                                best = score;
                                shots.Clear();
                                shots.Add((kind, p, math.normalize(coast + offshore * (polarCoast ? 0.68f : 0.42f))));
                            }
                            continue;
                        }
                        float highest = float.NegativeInfinity;
                        float3 dry = default;
                        for (int k = 0; k < 24; k++)
                        {
                            float a = k * 2.4f;
                            float r = stamp.TanHalf * 0.5f * k / 24f;
                            float3 dir = math.normalize(stamp.Center + (stamp.Right * math.cos(a) + stamp.Up * math.sin(a)) * r);

                            if (!view.IsSea(dir))
                            {
                                float h = view.Apply(dir, 0f);
                                // Keep the camera above the interpolated waterline with a beach to its right.
                                if (allPlanets && kind == "archipelago")
                                {
                                    float3 sea = math.normalize(dir + stamp.Up * (12f / RadiusM));
                                    h = -math.abs(h - 3f) + (h > 1f && view.IsSea(sea) ? 2f : 0f);
                                }
                                if (h > highest) (highest, dry) = (h, dir);
                                if (kind is not ("swamp" or "archipelago") || !(cradle || allPlanets)) break;
                            }
                        }
                        if (math.isfinite(highest)) shots.Add((kind, dry, kind == "canyon" ? stamp.Up : stamp.Right));
                    }
                }

                if (mineral || allPlanets) Assert.That(shots.Count, Is.EqualTo(1), typeId);
                if (habitats) Assert.That(shots.Select(s => s.landform), Is.EquivalentTo(kinds), typeId);
                if (iceWeather)
                {
                    shots.RemoveAll(s => s.landform != "glacier");
                    Assert.That(shots.Count, Is.EqualTo(1));
                }
                if (cradle) Assert.That(shots.Select(s => s.landform), Is.EquivalentTo(kinds.Append("grassland")));

                var session = new GameObject("Run").AddComponent<RunSession>();
                session.Configure(copy, CombatBalance.FromJson(balanceJson),
                    Load<InputActionAsset>("Assets/_Project/Settings/Input/InputSystem_Actions.inputactions"),
                    Load<Material>("Assets/_Project/Bootstrap/SandboxTerrain.mat"),
                    new RunSetup
                    {
                        PlanetType = type, Seed = seed, Radius = config.Radius, BossStage = stage, Party = party,
                        WeatherControlCooldownMs = iceWeather || allPlanets ? 1 : WeatherField.OverrideHoldMs,
                        Season = season,
                        PartyIds = Enumerable.Range(1, party.Count).ToList(),
                        PartyExp = Enumerable.Repeat(progression.XpThreshold(progression.StarterLevel), party.Count).ToList(),
                        Progression = progression, Materials = MaterialDrops.FromJson(balanceJson),
                        EnvMaterials = EnvMaterials.FromJson(Load<TextAsset>(Copy + "env-materials.json").text),
                    }, wild, _ => { }, Load<Shader>(Shaders + "ToonTerrain.shader"), Load<Shader>(Shaders + "ToonOutlined.shader"),
                    Load<Shader>(Shaders + "Stars.shader"),
                    new SceneryShaders(Load<Shader>(Shaders + "ToonSky.shader"), Load<Shader>(Shaders + "ToonGrass.shader"),
                        Load<Shader>(Shaders + "ToonWater.shader"), Load<Shader>(Shaders + "ToonScenery.shader")));

                float deadline = Time.realtimeSinceStartup + 60f;
                while (!session.StartedForTests && Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                }

                Assert.That(session.StartedForTests, Is.True);
                session.SuspendCameraForTests();
                if (artPlanet == "mineral_planet" && targetKind == "cave")
                {
                    var mouth = session.SurfaceFeaturesForTests.Features.First(f => f.Kind == SurfaceFeatureKind.OrdinaryCaveMouth);
                    shots[0] = ("cave", mouth.Center, -mouth.Facing);
                }
                foreach ((string landform, float3 dir, float3 toward) in shots)
                {
                    // The motor's contract allows less than 90° of travel per physics step: cross the planet in short hops.
                    // Rotate 40° at a time about the great-circle axis: a straight lerp between near-antipodal points
                    // passes close to the centre and would jump most of the way in one hop.
                    float3 cur = session.DirectionForTests(session.PlayerPositionForTests);
                    for (int h = 0; h < 8; h++)
                    {
                        float angle = math.acos(math.clamp(math.dot(cur, dir), -1f, 1f));
                        if (angle <= math.radians(40f))
                        {
                            cur = dir;
                        }
                        else
                        {
                            float3 axis = math.cross(cur, dir);
                            if (math.lengthsq(axis) < 1e-6f)
                            {
                                axis = math.cross(cur, math.abs(cur.y) < 0.9f ? new float3(0f, 1f, 0f) : new float3(1f, 0f, 0f));
                            }

                            cur = math.normalize(math.mul(quaternion.AxisAngle(math.normalize(axis), math.radians(40f)), cur));
                        }

                        session.PlaceCharacterForTests(cur);
                        yield return new WaitForFixedUpdate();
                        yield return new WaitForFixedUpdate();
                        if (math.dot(cur, dir) > 0.9999f)
                        {
                            break;
                        }
                    }

                    deadline = Time.realtimeSinceStartup + 30f;
                    for (int f = 0; f < 20; f++)
                    {
                        yield return null;
                    }

                    while (!session.TerrainSettledForTests && Time.realtimeSinceStartup < deadline)
                    {
                        yield return null;
                    }

                    // The first hop can precede the local collider. Re-anchor on the loaded surface.
                    if (IsCold(targetKind) || targetKind is "grassland" or "forest" or "swamp" or "river_valley" or "fjord" or "rift_valley" or "volcano" or "cave" or "basalt_terrace" or "plateau" or "desert" or "mountain" or "archipelago" or "eternal_day" or "eternal_night") session.PlaceCharacterForTests(dir);

                    for (int f = 0; f < 60; f++)
                    {
                        yield return null;
                    }

                    if (habitats)
                    {
                        string stem = System.IO.Path.Combine(logs, $"{landform}-{typeId}-{seed}");
                        long midday = SeasonCaptureTests.FindNoonMs(dir);
                        if (edges)
                        {
                            session.PlaceCharacterForTests(dir);
                            yield return null;
                            float3 along = math.normalize(toward - dir * math.dot(dir, toward));
                            bool clear = TryPickClearFloorPose(session, dir, along,
                                3.5f, 1.45f, 8f, 0.4f,
                                new[] { 0f, 2f, -2f, 4f, -4f, 6f, -6f, 8f, -8f },
                                new[] { 0f, 15f, -15f, 30f, -30f },
                                out Vector3 eye, out Vector3 target, out Vector3 poseUp);
                            Assert.That(clear, Is.True, $"no clear edge floor pose for {landform} on {typeId}");
                            var weather = landform switch
                            {
                                "mountain" => WeatherAttr.Snow,
                                "desert" => WeatherAttr.Sand,
                                "plateau" => WeatherAttr.Fog,
                                _ => WeatherAttr.Rain,
                            };
                            foreach (bool adverse in new[] { false, true })
                            {
                                long delta = (midday - session.NowMsForTests) % SolarClock.DayLengthMs;
                                session.AdvanceNowMsForTests(delta < 0 ? delta + SolarClock.DayLengthMs : delta);
                                var attrs = new int[WeatherField.AttrCount];
                                if (adverse)
                                {
                                    attrs[(int)weather] = 900;
                                    attrs[(int)WeatherAttr.Clouds] = 850;
                                    attrs[(int)WeatherAttr.Wind] = 800;
                                }
                                session.PreviewClimateForTests(WeatherDynamics.Resolve(attrs), new int[4]);
                                session.AimGroundForTests(toward, 10f, 4f);
                                session.SyncSkyForTests();
                                yield return new WaitForSeconds(0.5f);
                                string label = adverse ? weather.ToString() : "clear";
                                session.CaptureGroundForTests($"{stem}-edge-{label}.png", toward, 10f, 4f);
                                session.SetCaptureActorsVisibleForTests(false);
                                try
                                {
                                    session.CapturePoseForTests($"{stem}-edge-floor-{label}.png", eye, target, poseUp);
                                }
                                finally
                                {
                                    session.SetCaptureActorsVisibleForTests(true);
                                }
                            }
                            continue;
                        }
                        bool floorClear = TryPickClearFloorPose(session, dir, toward,
                            1.5f, 0.75f, 4.0f, 0.05f,
                            new[] { 0f, 2f, -2f, 4f, -4f, 6f, -6f, 8f, -8f },
                            new[] { 0f, 25f, -25f, 50f, -50f, 85f, -85f, 120f, -120f, 155f, -155f, 180f },
                            out Vector3 floorEye, out Vector3 floorTarget, out Vector3 floorUp);
                        if (!floorClear)
                        {
                            floorClear = TryPickClearFloorPose(session, dir, toward,
                                1.5f, 0.75f, 4.0f, 0.05f,
                                new[] { 0f, 2f, -2f, 4f, -4f, 6f, -6f, 8f, -8f },
                                new[] { 0f, 25f, -25f, 50f, -50f, 85f, -85f, 120f, -120f, 155f, -155f, 180f },
                                out floorEye, out floorTarget, out floorUp, requireDry: false);
                        }
                        Assert.That(floorClear, Is.True, $"no clear floor pose for {landform} on {typeId}");
                        foreach (long hour in new[] { midday, midday + SolarClock.DayLengthMs / 2 })
                        {
                            long offset = (hour - session.NowMsForTests) % SolarClock.DayLengthMs;
                            session.AdvanceNowMsForTests(offset < 0 ? offset + SolarClock.DayLengthMs : offset);
                            session.PreviewClimateForTests(WeatherDynamics.Resolve(new int[WeatherField.AttrCount]), new int[4]);
                            session.AimGroundForTests(toward, 6f, 2f);
                            session.SyncSkyForTests();
                            yield return null;
                            yield return null;
                            string light = hour == midday ? "day" : "night";
                            session.CaptureGroundForTests($"{stem}-{light}-near.png", toward, 6f, 2f);
                            session.CaptureGroundForTests($"{stem}-{light}-far.png", toward, 30f, 12f);
                            session.SetCaptureActorsVisibleForTests(false);
                            try
                            {
                                session.CapturePoseForTests($"{stem}-{light}-floor.png", floorEye, floorTarget, floorUp);
                            }
                            finally
                            {
                                session.SetCaptureActorsVisibleForTests(true);
                            }
                            if (hour != midday) continue;
                            var deposits = landform switch
                            {
                                "swamp" or "archipelago" or "river_valley" => new[] { 680, 0, 0, 0 },
                                "mountain" => new[] { 0, 420, 0, 0 },
                                "canyon" => new[] { 0, 0, 580, 0 },
                                "basalt_terrace" => new[] { 0, 0, 0, 320 },
                                _ => null,
                            };
                            if (deposits == null) continue;
                            var climate = new int[WeatherField.AttrCount];
                            if (landform == "canyon") climate[(int)WeatherAttr.Wind] = 900;
                            if (landform == "archipelago") climate[(int)WeatherAttr.Wind] = 1000;
                            session.PreviewClimateForTests(WeatherDynamics.Resolve(climate), deposits);
                            yield return null;
                            yield return null;
                            session.SetCaptureActorsVisibleForTests(false);
                            try
                            {
                                session.CapturePoseForTests($"{stem}-deposit.png", floorEye, floorTarget, floorUp);
                            }
                            finally
                            {
                                session.SetCaptureActorsVisibleForTests(true);
                            }
                        }
                        continue;
                    }
                    if (iceWeather)
                    {
                        yield return CaptureIceWeather(session, toward, logs);
                        continue;
                    }

                    if (allPlanets)
                    {
                        Assert.That(Shader.GetGlobalVectorArray("_CosmiGeoSnow").Any(v => v.y == paintId), Is.True);
                        Assert.That(session.PlanetSeason, Is.EqualTo(season));
                        string path = System.IO.Path.Combine(logs, $"{prefix}-{typeId}-{season?.ToString() ?? "fixed"}");
                        if (artPlanet != null)
                        {
                            Assert.That(Shader.GetGlobalFloat("_CosmiVerdant"), Is.EqualTo(artPlanet == "verdant_planet" ? 1f : 0f));
                            yield return CaptureNoonArt(session, dir, toward, path, artPlanet);
                            if (artPlanet == "verdant_planet" && targetKind == "river_valley" && season == Season.Summer)
                                yield return CaptureStorm(session, targetKind, path, toward, toward);
                        }
                        else if (twilight) yield return CaptureTwilight(session, dir, path);
                        else yield return CaptureSurface(session, dir, toward, landform, path, typeId);
                        continue;
                    }

                    if (cradle || mineral)
                    {
                        yield return CaptureSurface(session, dir, toward, landform, System.IO.Path.Combine(logs, $"{capture}-{landform}"));
                        continue;
                    }

                    // Local weather (blizzard, sandstorm, fog) caps visibility to a few tens of metres; the shots are
                    // about the ground's shape, so push the fog out for the synchronous renders below.
                    RenderSettings.fogStartDistance = 120f;
                    RenderSettings.fogEndDistance = 700f;
                    string name = $"landform-{landform}-{typeId.Replace("_planet", "")}";
                    session.CaptureGroundForTests(System.IO.Path.Combine(logs, name + "-near.png"), toward, 14f, 7f);
                    session.CaptureGroundForTests(System.IO.Path.Combine(logs, name + "-far.png"), -toward, 70f, 55f);
                }

                Object.Destroy(session.gameObject);
                yield return null;
                yield return null;
            }
        }

        private static IEnumerator CaptureTwilight(RunSession session, float3 dir, string path)
        {
            long dawn = (long)((math.atan2(dir.z, dir.x) / (2 * math.PI) - 0.25) * SolarClock.DayLengthMs);
            long delta = (dawn - session.NowMsForTests) % SolarClock.DayLengthMs;
            session.AdvanceNowMsForTests(delta < 0 ? delta + SolarClock.DayLengthMs : delta);
            float3 sun = SolarClock.SunDirection(session.NowMsForTests);
            Assert.That(math.abs(math.dot(dir, sun)), Is.LessThan(0.001f));
            session.AimGroundForTests(sun, 12f, 4f);
            try
            {
                foreach (bool fog in new[] { false, true })
                {
                    var attrs = new int[WeatherField.AttrCount];
                    if (fog) attrs[(int)WeatherAttr.Fog] = 1000;
                    session.PreviewClimateForTests(WeatherDynamics.Resolve(attrs), new int[4]);
                    session.SyncSkyForTests();
                    yield return null;
                    yield return null;
                    Assert.That(session.CaptureWeatherForTests.BaseKind, Is.EqualTo(fog ? WeatherKind.Fog : WeatherKind.Clear));
                    session.CaptureGroundForTests(path + (fog ? "-backlit-fog.png" : "-backlit.png"), sun, 12f, 4f);
                }
            }
            finally
            {
                session.PreviewClimateForTests(null);
            }
        }

        private static IEnumerator CaptureNoonArt(RunSession session, float3 dir, float3 toward, string path, string planet)
        {
            long noon = (long)(math.atan2(dir.z, dir.x) / (2 * math.PI) * SolarClock.DayLengthMs);
            long delta = (noon - session.NowMsForTests) % SolarClock.DayLengthMs;
            session.AdvanceNowMsForTests(delta < 0 ? delta + SolarClock.DayLengthMs : delta);
            session.SyncSkyForTests();
            bool metal = planet == "metal_planet";
            bool ocean = planet == "ocean_planet";
            bool radiant = planet == "radiant_planet";
            bool verdant = planet == "verdant_planet";
            // A cold shader compile can exhaust the travel timeout before the first tile loads.
            float deadline = Time.realtimeSinceStartup + 60f;
            while (!session.TerrainSettledForTests && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(session.TerrainSettledForTests, Is.True);
            session.PlaceCharacterForTests(dir);
            float3 center = dir * (RadiusM + session.GroundAltitudeForTests(dir));
            float3 side = math.normalize(math.cross(dir, toward));
            var attrs = new int[WeatherField.AttrCount];
            try
            {
                foreach (int strength in verdant ? new[] { 0 } : new[] { 0, 1000 })
                {
                    var deposits = new int[4];
                    if (metal) deposits[0] = strength;
                    else if (radiant) attrs[(int)WeatherKind.SolarFlare] = strength;
                    else if (!verdant) attrs[(int)(ocean ? WeatherKind.SaltSpray : WeatherKind.CrystalDust)] = strength;
                    session.PreviewClimateForTests(WeatherDynamics.Resolve(attrs), deposits);
                    session.AimGroundForTests(toward, 9f, 3f);
                    yield return new WaitForSeconds(2f);
                    if (metal) Assert.That(session.CaptureWeatherForTests.RainPermille, Is.Zero);
                    float cover = verdant ? session.CaptureWeatherForTests.RainPermille : radiant ? session.SolarFlareForTests :
                        ocean ? session.SaltSprayForTests : metal ? session.IceWeatherForTests.y : session.DuneWeatherForTests.w;
                    Assert.That(cover, Is.EqualTo(strength * 0.001f).Within(0.001f));
                    session.CapturePoseForTests($"{path}-{strength}-near.png", center - toward * 9f + side * 2f + dir * 3f, center + dir * 2f, dir);
                    session.CapturePoseForTests($"{path}-{strength}-wide.png", center - toward * 24f + dir * 13f, center + toward * 9f, dir);
                    session.CapturePoseForTests($"{path}-{strength}-reverse.png", center + toward * 15f + dir * 6f, center - toward * 10f, dir);
                    if ((radiant && strength == 0) || (ocean && strength > 0) ||
                        (verdant && session.PlanetSeason == Season.Summer))
                    {
                        session.AimGroundForTests(toward, 24f, 13f);
                        yield return MeasureView(session, $"{(ocean ? "SaltSpray" : "Noon")} {path}");
                    }
                    if (metal && strength > 0)
                    {
                        Assert.That(session.MetalPlanetForTests, Is.EqualTo(1f));
                        session.AimGroundForTests(toward, 24f, 13f);
                        try
                        {
                            session.MetalPlanetForTests = 0f;
                            yield return MeasureView(session, $"WetRock {path} before");
                        }
                        finally
                        {
                            session.MetalPlanetForTests = 1f;
                        }
                        yield return MeasureView(session, $"WetRock {path} after");
                    }
                }
            }
            finally
            {
                session.PreviewClimateForTests(null);
            }
        }

        private static IEnumerator CaptureGale(RunSession session, string path, float3 toward)
        {
            var attrs = new int[WeatherField.AttrCount];
            attrs[(int)WeatherAttr.Wind] = 1000;
            try
            {
                foreach (var (name, sand, cover) in new[] { ("scour", 0, 0), ("drift", 0, 520), ("dust", 900, 520) })
                {
                    attrs[(int)WeatherAttr.Sand] = sand;
                    var state = WeatherDynamics.Resolve(attrs);
                    session.PreviewClimateForTests(state, new[] { 0, 0, cover, 0 });
                    yield return new WaitForSeconds(0.5f);
                    Assert.That(session.CaptureWeatherForTests, Is.EqualTo(state));
                    Assert.That(session.DuneWeatherForTests.x, Is.EqualTo(1f).Within(0.001f));
                    Vector4 travel = Shader.GetGlobalVectorArray("_CosmiWaveDir")[0];
                    Assert.That(travel.w, Is.Positive, "downwind drift must be active");
                    Assert.That(((Vector3)travel).sqrMagnitude, Is.EqualTo(1f).Within(0.001f));
                    Assert.That(session.IceWeatherForTests.z, Is.EqualTo(cover * 0.001f).Within(0.004f));
                    session.CaptureGroundForTests($"{path}-{name}.png", toward, 8f, 6f);
                    session.CaptureGroundForTests($"{path}-{name}-ridge.png", -toward, 18f, 9f);
                    session.AimGroundForTests(toward, 8f, 6f);
                }
            }
            finally
            {
                session.PreviewClimateForTests(null);
            }
        }

        private static IEnumerator MeasureView(RunSession session, string label)
        {
            var frames = new float[180];
            var camera = session.StormCameraForTests;
            var previous = camera.targetTexture;
            var rt = RenderTexture.GetTemporary(1920, 1080, 24);
            try
            {
                camera.targetTexture = rt;
                for (int i = -45; i < frames.Length; i++)
                {
                    camera.Render();
                    yield return null;
                    if (i >= 0) frames[i] = Time.unscaledDeltaTime * 1000f;
                }
            }
            finally
            {
                camera.targetTexture = previous;
                RenderTexture.ReleaseTemporary(rt);
            }
            System.Array.Sort(frames);
            Debug.Log($"{label} 1920x1080 median={frames[90]:F2} p95={frames[170]:F2} ms");
        }

        private static IEnumerator CaptureStorm(RunSession session, string kind, string path, float3 toward, float3 vista)
        {
            var storm = new int[WeatherField.AttrCount];
            storm[(int)WeatherAttr.Wind] = storm[(int)WeatherAttr.Clouds] = 1000;
            storm[(int)WeatherAttr.Thunder] = 1000;
            storm[(int)WeatherAttr.Rain] = 950;
            try
            {
                session.PreviewClimateForTests(WeatherDynamics.Resolve(storm), new[] { 900, 0, 0, 0 });
                // Clear the shoreline canopy to frame the bay and its opposite bank.
                float distance = kind == "archipelago" ? 32f : 20f;
                float elevation = kind == "archipelago" ? 29f : 10f;
                session.AimGroundForTests(vista, distance, elevation);
                yield return new WaitForSeconds(2f);
                Assert.That(session.CaptureWeatherForTests.BaseKind, Is.EqualTo(WeatherKind.Thunderstorm));
                Assert.That(Shader.GetGlobalVector("_CosmiWeatherActive").x, Is.Positive);
                yield return MeasureView(session, $"StormFrame {kind}");
                foreach (var (label, flash) in new[] { ("rain", 0f), ("flash", 1f), ("fade", 0.18f) })
                {
                    // Override after Update so LateUpdate sees the same pulse on every run.
                    session.SetFlashForTests(flash);
                    yield return null;
                    session.CaptureGroundForTests($"{path}-{label}.png", vista, distance, elevation);
                }
                if (kind == "archipelago")
                {
                    // The panorama looks through the full storm. Inspect the surf inside the visibility cap too.
                    float3 player = session.PlayerPositionForTests;
                    float3 up = session.DirectionForTests(player);
                    float3 forward = math.normalize(vista - up * math.dot(vista, up));
                    float3 right = math.cross(up, forward);
                    float3 eye = player + forward * 16f + right * 11f + up * 12f;
                    float3 target = player + forward * 29f - right * 4f;
                    session.CapturePoseForTests(path + "-wet.png", eye, target, up);
                }
                else session.CaptureGroundForTests(path + "-wet.png", toward, 8f, 6f);
                if (kind == "river_valley") yield break;
                storm[(int)WeatherKind.IonStorm] = 1000;
                session.PreviewClimateForTests(WeatherDynamics.Resolve(storm), new[] { 900, 0, 0, 0 });
                session.AimGroundForTests(vista, 32f, 29f);
                yield return new WaitForSeconds(1f);
                Assert.That(session.CaptureWeatherForTests.Exotic, Is.EqualTo(WeatherKind.IonStorm));
                session.SetFlashForTests(0f);
                yield return null;
                session.CaptureGroundForTests(path + "-ion.png", vista, 32f, 29f);
                System.Array.Clear(storm, 0, storm.Length);
                session.PreviewClimateForTests(WeatherDynamics.Resolve(storm), new[] { 900, 0, 0, 0 });
                session.AimGroundForTests(vista, distance, elevation);
                yield return new WaitForSeconds(2f);
                session.CaptureGroundForTests(path + "-clearing.png", vista, distance, elevation);
            }
            finally
            {
                session.SetFlashForTests(0f);
                session.PreviewClimateForTests(null);
            }
        }

        private static IEnumerator CaptureSurface(RunSession session, float3 dir, float3 toward, string kind, string path,
            string capturePlanet = null)
        {
            bool mineral = IsMineralCapture(kind);
            bool preview = mineral || capturePlanet != null;
            if (capturePlanet == null) Assert.That(session.PlanetSeason.HasValue, Is.EqualTo(mineral));
            float paint = Shader.GetGlobalFloat("_CosmiGeoSurface");
            if (!preview) Assert.That(paint, Is.Positive);
            // The atmosphere reads the camera's local up in LateUpdate.
            if (kind == "forest") toward = -toward;
            float3 vista = -toward;
            // The seed 7 palm straddles the original camera axis. Look across the slope for the close-up.
            if (kind == "granite_domes") toward = math.normalize(math.cross(dir, toward));
            if (kind == "ice_field" && capturePlanet == "gale_planet") toward = math.normalize(math.cross(dir, toward));
            foreach (DayPhase phase in System.Enum.GetValues(typeof(DayPhase)))
            {
                long noon = (long)(math.atan2(dir.z, dir.x) / (2 * math.PI) * SolarClock.DayLengthMs);
                long target = noon + ((int)phase - 1) * SolarClock.DayLengthMs / 4;
                long delta = (target - session.NowMsForTests) % SolarClock.DayLengthMs;
                session.AdvanceNowMsForTests(delta < 0 ? delta + SolarClock.DayLengthMs : delta);
                if (preview) session.PreviewClimateForTests(WeatherDynamics.Resolve(new int[WeatherField.AttrCount]), new int[4]);
                session.AimGroundForTests(toward, 8f, 6f);
                session.SyncSkyForTests();
                yield return null;
                yield return null;
                Vector3 sun = Shader.GetGlobalVector("_CosmiSunDir");
                Assert.That(math.dot((float3)sun, SolarClock.SunDirection(session.NowMsForTests)), Is.GreaterThan(0.999f));
                // At polar sites even the highest sun can remain inside the twilight band.
                var actual = SolarClock.SunPhaseAt(dir, session.NowMsForTests);
                float3 playerUp = session.DirectionForTests(session.PlayerPositionForTests);
                Assert.That(math.dot(playerUp, dir), Is.GreaterThan(0.999f));
                float light = Shader.GetGlobalVector("_CosmiSunDisc").w;
                if (phase == DayPhase.Day) Assert.That(light, Is.EqualTo(1f));
                if (phase == DayPhase.Night) Assert.That(light, Is.Zero);
                Debug.Log($"SURFACE {kind} season={session.PlanetSeason} light={light} quarter={phase} phase={actual} elevation={SolarClock.SunElevationPermille(dir, session.NowMsForTests)}");
                Assert.That(session.CaptureWeatherForTests.BaseKind, Is.EqualTo(WeatherKind.Clear));
                Assert.That(session.IceWeatherForTests, Is.EqualTo(Vector4.zero));
                session.CaptureGroundForTests($"{path}-{phase}.png", toward, 8f, 6f);
                if (kind == "eternal_night" && phase == DayPhase.Night)
                {
                    yield return CaptureMatrix(session, toward, path, WeatherKind.Miasma, true, WeatherKind.RadDust,
                        capturePlanet == "lava_planet" ? WeatherKind.VolcanicAsh : WeatherKind.Clear);
                }
                if (phase != DayPhase.Day) continue;
                session.CaptureGroundForTests(path + "-vista.png", vista, 32f, 29f);
                if (GaleProbe(capturePlanet, kind))
                {
                    yield return CaptureGale(session, path, toward);
                    yield break;
                }
                if (StormProbe(capturePlanet, kind))
                {
                    yield return CaptureStorm(session, kind, path, toward, vista);
                    yield break;
                }
                if (kind == "forest" && capturePlanet == "verdant_planet" && session.PlanetSeason == Season.Spring)
                {
                    // Translate the vista camera without tracking the player. No simulation ticks between poses.
                    float3 player = session.PlayerPositionForTests;
                    float3 forward = math.normalize(vista - math.dot(vista, playerUp) * playerUp);
                    float3 right = math.normalize(math.cross(playerUp, forward));
                    for (int frame = 0; frame <= 24; frame++)
                    {
                        float3 centre = player + right * ((frame - 12) * 0.5f);
                        session.CapturePoseForTests($"{path}-track-{frame:D2}.png",
                            centre - forward * 32f + playerUp * 29f, centre + forward * 32f, playerUp);
                    }
                    // Hold the sky, wind and camera fixed. Only the cloud shadow changes between renders.
                    Vector4 original = Shader.GetGlobalVector("_CosmiCloud");
                    Vector4 motion = Shader.GetGlobalVector("_CosmiSkyMotion");
                    try
                    {
                        Vector4 cloud = original;
                        cloud.x = 0.52f;
                        cloud.y = 0f;
                        Shader.SetGlobalVector("_CosmiCloud", cloud);
                        session.CaptureGroundForTests(path + "-unshadowed.png", vista, 32f, 29f);
                        cloud.y = original.y;
                        Shader.SetGlobalVector("_CosmiCloud", cloud);
                        session.CaptureGroundForTests(path + "-shadowed.png", vista, 32f, 29f);
                        // Sweep only cloud phase, independent of simulation and render frame rate.
                        for (int frame = 0; frame <= 24; frame++)
                        {
                            Vector4 phaseSample = motion;
                            phaseSample.x += frame * 0.025f;
                            Shader.SetGlobalVector("_CosmiSkyMotion", phaseSample);
                            session.CaptureGroundForTests($"{path}-drift-{frame:D2}.png", vista, 32f, 29f);
                        }
                    }
                    finally
                    {
                        Shader.SetGlobalVector("_CosmiCloud", original);
                        Shader.SetGlobalVector("_CosmiSkyMotion", motion);
                    }
                }
                try
                {
                    Shader.SetGlobalFloat("_CosmiGeoSurface", -1);
                    session.CaptureGroundForTests(path + "-before.png", toward, 8f, 6f);
                    session.CaptureGroundForTests(path + "-vista-before.png", vista, 32f, 29f);
                }
                finally
                {
                    Shader.SetGlobalFloat("_CosmiGeoSurface", paint);
                }
                if (kind == "eternal_night") continue;
                if (capturePlanet != null)
                {
                    WeatherKind exotic = capturePlanet switch
                    {
                        "storm_planet" when kind == "mountain" => WeatherKind.Tornado,
                        _ when kind == "mountain" => WeatherKind.RadDust,
                        _ when kind == "eternal_day" => WeatherKind.SolarFlare,
                        _ when kind is "plateau" or "desert" => WeatherKind.Tornado,
                        _ when IsCold(kind) && kind != "moraine" => WeatherKind.DiamondDust,
                        _ when kind is "rift_valley" or "volcano" or "basalt_terrace" => WeatherKind.VolcanicAsh,
                        _ when kind is "fjord" or "archipelago" => WeatherKind.SaltSpray,
                        "mineral_planet" when kind == "cave" => WeatherKind.RadDust,
                        _ when kind == "swamp" => WeatherKind.Miasma,
                        "verdant_planet" when kind == "forest" => WeatherKind.SporeHaze,
                        "lava_planet" => WeatherKind.VolcanicAsh,
                        "mineral_planet" when mineral => WeatherKind.CrystalDust,
                        _ => WeatherKind.Clear,
                    };
                    WeatherKind second = capturePlanet switch
                    {
                        // Future-era settlements can add radiation dust to the local weather.
                        "storm_planet" when kind == "mountain" => WeatherKind.RadDust,
                        _ when kind is "basalt_terrace" or "plateau" or "desert" or "archipelago" or "eternal_day" => WeatherKind.RadDust,
                        "lava_planet" when exotic != WeatherKind.VolcanicAsh => WeatherKind.VolcanicAsh,
                        "verdant_planet" when kind == "swamp" => WeatherKind.SporeHaze,
                        _ => WeatherKind.Clear,
                    };
                    WeatherKind third = (kind, capturePlanet) switch
                    {
                        ("plateau" or "mountain" or "archipelago", "storm_planet") => WeatherKind.IonStorm,
                        ("plateau" or "desert" or "archipelago" or "eternal_day", "lava_planet") => WeatherKind.VolcanicAsh,
                        _ => WeatherKind.Clear,
                    };
                    yield return CaptureMatrix(session, toward, path, exotic, true, second, third, desert: kind == "desert",
                        deposits: kind is "glacier" or "volcano");
                    if (kind == "forest" && capturePlanet == "verdant_planet" && session.PlanetSeason == Season.Autumn)
                    {
                        // Match the storm forest probe and let the cloud deck close before comparing silhouettes.
                        var storm = new int[WeatherField.AttrCount];
                        storm[(int)WeatherAttr.Wind] = storm[(int)WeatherAttr.Clouds] = 1000;
                        storm[(int)WeatherAttr.Rain] = 900;
                        try
                        {
                            session.PreviewClimateForTests(WeatherDynamics.Resolve(storm), new[] { 420, 0, 0, 0 });
                            session.AimGroundForTests(vista, 32f, 29f);
                            yield return new WaitForSeconds(2f);
                            Assert.That(Shader.GetGlobalVector("_CosmiCloud").x, Is.GreaterThan(0.90f));
                            Assert.That(Shader.GetGlobalVector("_CosmiWeatherActive").x, Is.Positive);
                            session.CaptureGroundForTests(path + "-storm.png", vista, 32f, 29f);
                            session.CaptureSkyForTests(path + "-storm-sky.png", vista, 19f);
                        }
                        finally
                        {
                            session.PreviewClimateForTests(null);
                        }
                    }
                    continue;
                }
                if (mineral) yield return CaptureMatrix(session, toward, path,
                    kind == "desert" ? WeatherKind.Tornado : WeatherKind.CrystalDust);
                yield return CaptureClimates(session, toward, kind, path);
            }
            if (preview) session.PreviewClimateForTests(null);
            if (kind == "grassland" && session.PlanetSeason == Season.Spring &&
                capturePlanet is "mineral_planet" or "verdant_planet")
            {
                // The dry mineral grassland lacks moisture for summoned rain and snow.
                if (capturePlanet == "mineral_planet")
                    Assert.That(session.SummonForCapture(WeatherKind.Rain), Is.EqualTo(WeatherControlResult.NotHere));
                yield return CaptureDeposits(session, toward, path, capturePlanet,
                    capturePlanet == "mineral_planet" ? new[] { WeatherKind.Sandstorm }
                        : new[] { WeatherKind.Rain, WeatherKind.Blizzard });
            }
            else if (capturePlanet == "lava_planet" ||
                (capturePlanet == "mineral_planet" && session.PlanetSeason == Season.Spring))
                yield return CaptureDeposits(session, toward, path, capturePlanet);
        }

        private static bool IsCold(string kind) => kind is "ice_field" or "glacier" or "cirque" or "tundra" or "moraine";

        private static IEnumerator CaptureDeposits(RunSession session, float3 toward, string path, string planet,
            WeatherKind[] events = null)
        {
            // Exercise the live one-second integrator with no preview cover or palette overrides.
            events ??= planet == "lava_planet" ? new[] { WeatherKind.VolcanicAsh }
                : new[] { WeatherKind.Rain, WeatherKind.Sandstorm, WeatherKind.Blizzard };
            foreach (var kind in events)
            {
                float Cover() => kind switch
                {
                    WeatherKind.VolcanicAsh => session.AshCoverForTests,
                    WeatherKind.Rain => session.IceWeatherForTests.y,
                    WeatherKind.Sandstorm => session.IceWeatherForTests.z,
                    _ => session.IceWeatherForTests.x,
                };
                Assert.That(session.SummonForCapture(kind), Is.EqualTo(WeatherControlResult.Applied));
                session.AdvanceNowMsForTests(150000);
                yield return new WaitForSeconds(5f);
                float peak = Cover();
                Assert.That(peak, Is.Positive, kind.ToString());
                session.CaptureGroundForTests($"{path}-{kind}.png", toward, 8f, 6f);
                var result = kind == WeatherKind.VolcanicAsh ? session.DispelForCapture()
                    : session.SummonForCapture(WeatherKind.Clear);
                Assert.That(result, Is.EqualTo(WeatherControlResult.Applied));
                session.AdvanceNowMsForTests(90000);
                yield return new WaitForSeconds(5f);
                Debug.Log($"SURFACE {planet} {kind} cover={peak:F3} remaining={Cover():F3}");
                Assert.That(Cover(), Is.LessThan(peak));
                session.CaptureGroundForTests($"{path}-{kind}-after.png", toward, 8f, 6f);
            }
        }

        internal static IEnumerator CaptureMatrix(RunSession session, float3 toward, string path, WeatherKind exotic,
            bool nativeSeason = false, WeatherKind second = WeatherKind.Clear, WeatherKind third = WeatherKind.Clear,
            bool desert = false, bool compactMaze = false, bool deposits = false)
        {
            int attributes = third != WeatherKind.Clear ? 11 : second != WeatherKind.Clear ? 10 : exotic == WeatherKind.Clear ? 8 : 9;
            int count = 1 << attributes;
            int rows = count / 16 + (nativeSeason ? attributes : 0);
            int Attribute(int bit) => bit switch { 8 => (int)exotic, 9 => (int)second, 10 => (int)third, _ => bit };
            var tile = new RenderTexture(112, 63, 24);
            // Check every input, but render a contact strip for each maze climate.
            int[] samples = compactMaze ? new[] { 0, 1, 2, 4, 9, 17, 21, 32, 36, 73, 128, 256, 265, 273, 512, 1023 } : null;
            var sheet = new Texture2D(tile.width * 16, tile.height * (compactMaze ? 1 : rows), TextureFormat.RGB24, false);
            var vector = new int[WeatherField.AttrCount];
            int[] levels = { 0, 500, 749, 750, 751, 800, 825, 849, 850, 851, 875, 900, 925, 950, 975, 1000 };
            try
            {
                var seasons = nativeSeason ? new[] { session.PlanetSeason ?? Season.Summer }
                    : (Season[])System.Enum.GetValues(typeof(Season));
                foreach (Season season in seasons)
                {
                    for (int mask = 0; mask < rows * 16; mask++)
                    {
                        if (mask < count)
                        {
                            for (int bit = 0; bit < attributes; bit++) vector[Attribute(bit)] = (mask >> bit & 1) * 1000;
                        }
                        else
                        {
                            // Bracket the effective and dominant thresholds on both sides in each transition row.
                            System.Array.Clear(vector, 0, vector.Length);
                            int attr = (mask - count) / 16;
                            if (attr == (int)WeatherAttr.Rain || attr == (int)WeatherAttr.Snow)
                                vector[(int)WeatherAttr.Clouds] = 1000;
                            vector[Attribute(attr)] = levels[mask % 16];
                        }
                        var state = WeatherDynamics.Resolve(vector);
                        session.PreviewClimateForTests(state, new[] { state.RainPermille / 3, state.SnowPermille / 3,
                            state.SandPermille / 3, state.AshPermille / 3 });
                        Assert.That(session.CaptureWeatherForTests, Is.EqualTo(state));
                        Vector4 dune = session.DuneWeatherForTests;
                        Assert.That(dune.x, Is.EqualTo(state.WindPermille * 0.001f).Within(0.001f));
                        Assert.That(dune.y, Is.EqualTo(state.SandPermille * 0.001f).Within(0.001f));
                        float strength = state.ExoticStrengthPermille * 0.001f;
                        Assert.That(session.SaltSprayForTests, Is.EqualTo(state.Exotic == WeatherKind.SaltSpray ? strength : 0f).Within(0.001f));
                        Vector4 surface = session.SurfaceWeatherForTests;
                        Assert.That(session.SolarFlareForTests, Is.EqualTo(state.Exotic == WeatherKind.SolarFlare ? strength : 0f).Within(0.001f));
                        Assert.That(session.RadDustForTests, Is.EqualTo(state.Exotic == WeatherKind.RadDust ? strength : 0f).Within(0.001f));
                        Assert.That(surface.z, Is.EqualTo(state.Exotic == WeatherKind.SporeHaze ? strength : 0f).Within(0.001f));
                        Assert.That(surface.w, Is.EqualTo(state.Exotic == WeatherKind.Miasma ? strength : 0f).Within(0.001f));
                        Assert.That(session.IceWeatherForTests.w, Is.EqualTo(state.Exotic == WeatherKind.DiamondDust ? strength : 0f).Within(0.001f));
                        Assert.That(dune.w, Is.EqualTo(state.Exotic == WeatherKind.CrystalDust ? strength : 0f).Within(0.001f));
                        Assert.That(dune.z, Is.EqualTo(state.Exotic == WeatherKind.Tornado ? strength : 0f).Within(0.001f));
                        Assert.That(session.IceWeatherForTests.x, Is.EqualTo(state.SnowPermille / 3000f).Within(0.004f));
                        Assert.That(session.IceWeatherForTests.y, Is.EqualTo(state.RainPermille / 3000f).Within(0.004f));
                        Assert.That(session.IceWeatherForTests.z, Is.EqualTo(state.SandPermille / 3000f).Within(0.004f));
                        Assert.That(session.AshCoverForTests, Is.EqualTo(state.AshPermille / 3000f).Within(0.004f));
                        if (desert && mask < count && mask is 1 or 2 or 4 or 9 or 17 or 32 or 64 or 128 or 256 or 512 or 1024)
                            session.CaptureGroundForTests($"{path}-weather-{mask}.png", toward, 8f, 6f);
                        if (exotic is WeatherKind.SolarFlare or WeatherKind.Miasma && mask is 0 or 256)
                            session.CaptureGroundForTests($"{path}-polar-{mask}.png", toward, 8f, 6f);
                        if (exotic == WeatherKind.SaltSpray && mask is 0 or 256 or 260)
                        {
                            session.CaptureShoreForTests($"{path}-shore-{mask}.png", toward);
                            if (mask == 0) session.CaptureSaltDetailForTests(path, toward);
                        }
                        if (compactMaze)
                        {
                            Assert.That(session.MazeExoticForTests, Is.EqualTo(state.Exotic == exotic ? strength : 0f).Within(0.001f));
                            int sample = System.Array.IndexOf(samples, mask);
                            if (sample >= 0) session.CaptureSurfaceForTests(null, toward, season, tile, sheet, sample);
                            if (mask % 128 == 127) yield return null;
                            continue;
                        }
                        session.CaptureSurfaceForTests(null, toward, season, tile, sheet, mask);
                        // Keep the full storm in the matrix. Isolate its deposits once visibility returns.
                        if (deposits && mask == (exotic == WeatherKind.DiamondDust ? 17 : 256))
                        {
                            session.CaptureGroundForTests($"{path}-weather-{mask}.png", toward, 8f, 6f);
                            int snow = state.SnowPermille / 3;
                            int ash = state.AshPermille / 3;
                            Assert.That(snow + ash, Is.Positive);
                            session.PreviewClimateForTests(WeatherDynamics.Resolve(new int[WeatherField.AttrCount]),
                                new[] { 0, snow, 0, ash });
                            Assert.That(session.IceWeatherForTests.x, Is.EqualTo(snow * 0.001f).Within(0.004f));
                            Assert.That(session.AshCoverForTests, Is.EqualTo(ash * 0.001f).Within(0.004f));
                            session.CaptureGroundForTests($"{path}-deposits.png", toward, 8f, 6f);
                        }
                        if (mask % 16 == 15) yield return null;
                    }
                    sheet.Apply();
                    string prefix = nativeSeason ? path : $"{path}-{season}";
                    System.IO.File.WriteAllBytes($"{prefix}-matrix.png", sheet.EncodeToPNG());
                }
            }
            finally
            {
                session.PreviewClimateForTests(null);
                Object.Destroy(sheet);
                Object.Destroy(tile);
            }
        }

        // Exercise shared materials without changing the fixed climate of the tutorial moon.
        private static IEnumerator CaptureClimates(RunSession session, float3 toward, string kind, string path)
        {
            IEnumerator Render(string name, int attr = -1, int water = 0, int snow = 0, int sand = 0, int strength = 1000)
            {
                var v = new int[WeatherField.AttrCount];
                if (attr >= 0) v[attr] = strength;
                if (water > 0 || snow > 0 || attr == (int)WeatherAttr.Thunder) v[(int)WeatherAttr.Clouds] = 1000;
                var state = WeatherDynamics.Resolve(v);
                session.PreviewClimateForTests(state, new[] { water, snow, sand, 0 });
                yield return new WaitForSeconds(0.5f);
                Assert.That(session.CaptureWeatherForTests, Is.EqualTo(state));
                Vector4 deposits = session.IceWeatherForTests;
                Assert.That(deposits.x, Is.EqualTo(snow * 0.001f).Within(0.004f));
                Assert.That(deposits.y, Is.EqualTo(water * 0.001f).Within(0.004f));
                Assert.That(deposits.z, Is.EqualTo(sand * 0.001f).Within(0.004f));
                if (name == "dust") Assert.That(deposits.w, Is.Positive);
                foreach (Season season in System.Enum.GetValues(typeof(Season)))
                {
                    session.CaptureSurfaceForTests($"{path}-{season}-{name}.png", toward, season);
                }
            }

            try
            {
                yield return Render("clear");
                yield return Render("cloud", (int)WeatherAttr.Clouds);
                yield return Render("fog", (int)WeatherAttr.Fog);
                yield return Render("gale", (int)WeatherAttr.Wind);
                yield return Render("thunder", (int)WeatherAttr.Thunder);
                yield return Render("rain", (int)WeatherAttr.Rain, water: 420);
                yield return Render("snow", (int)WeatherAttr.Snow, snow: 580);
                yield return Render("thaw", water: 160, snow: 120);
                yield return Render("sand", (int)WeatherAttr.Sand, sand: 400);
                yield return Render("heat", (int)WeatherAttr.Heat);
                if (IsMineralCapture(kind))
                {
                    if (kind != "desert")
                    {
                        yield return Render("crystal", (int)WeatherKind.CrystalDust);
                        yield return Render("wet", water: 320);
                    }
                    else yield return Render("tornado", (int)WeatherKind.Tornado);
                    yield return Render("drift", (int)WeatherAttr.Sand, sand: 200, strength: 875);
                    yield return Render("settled", sand: 400);
                }
                if (kind is "forest" or "swamp") yield return Render("spores", (int)WeatherKind.SporeHaze);
                if (kind == "swamp") yield return Render("miasma", (int)WeatherKind.Miasma);
                if (kind is "cirque" or "tundra") yield return Render("dust", (int)WeatherKind.DiamondDust);
            }
            finally
            {
                session.PreviewClimateForTests(null);
            }
        }

        private static IEnumerator CaptureIceWeather(RunSession session, float3 toward, string logs)
        {
            Assert.That(session.PlanetSeason, Is.Null);
            float snow = 0f;
            foreach (var (kind, seconds, name) in new[]
            {
                (WeatherKind.Clear, 0, "clear"),
                (WeatherKind.Fog, 0, "fog"),
                (WeatherKind.Gale, 0, "gale"),
                (WeatherKind.Thunderstorm, 0, "thunderstorm"),
                (WeatherKind.Heatwave, 0, "heatwave"),
                (WeatherKind.DiamondDust, 0, "diamond-dust"),
                (WeatherKind.Rain, 100, "rain"),
                (WeatherKind.Sandstorm, 150, "sandstorm"),
                (WeatherKind.Blizzard, 165, "blizzard"),
                (WeatherKind.Clear, 165, "thaw"),
            })
            {
                Assert.That(session.SummonForCapture(kind), Is.EqualTo(WeatherControlResult.Applied), name);
                session.AdvanceNowMsForTests(seconds * 1000L);
                // Let particles from the previous preset expire even when the simulation clock jumps.
                yield return new WaitForSeconds(5f);
                WeatherState state = session.CaptureWeatherForTests;
                Vector4 ice = session.IceWeatherForTests;
                Debug.Log($"ICE-WEATHER {name} base={state.BaseKind} rain={state.RainPermille} exotic={state.Exotic} cover={ice:F3}");
                // Effective rain is cloud-scaled and can fall just below the primary label threshold.
                if (kind == WeatherKind.Rain)
                {
                    Assert.That(state.RainPermille, Is.Positive);
                    Assert.That(ice.y, Is.Positive);
                }
                else if (kind == WeatherKind.DiamondDust)
                {
                    Assert.That(state.Exotic, Is.EqualTo(kind));
                    Assert.That(ice.w, Is.Positive);
                }
                else Assert.That(state.BaseKind, Is.EqualTo(kind));

                if (kind == WeatherKind.Sandstorm) Assert.That(ice.z, Is.Positive);
                if (kind == WeatherKind.Blizzard)
                {
                    snow = ice.x;
                    Assert.That(snow, Is.Positive);
                }
                if (name == "thaw") Assert.That(ice.x, Is.LessThan(snow));
                if (ice != Vector4.zero)
                {
                    session.CaptureBareIceForTests(System.IO.Path.Combine(logs, $"ice-weather-{name}-before.png"), toward);
                }
                session.CaptureGroundForTests(System.IO.Path.Combine(logs, $"ice-weather-{name}.png"), toward, 14f, 7f);
            }
        }
    }
}
#endif
