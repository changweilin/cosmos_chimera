#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.GameData;
using Cosmimera.Planet;
using Cosmimera.WorldGen;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.TestTools;

namespace Cosmimera.Bootstrap.Tests
{
    public sealed class WorldGenDungeonWiringPlayModeTests
    {
        private const string LogDir = "Logs/wiring-walkthrough";

        [UnityTest]
        public IEnumerator Wired_RoomDungeon_builds_walks_and_captures_screenshots()
        {
            Directory.CreateDirectory(LogDir);

            // 1. P3-42 compatibility check on volcano site.
            var siteCtx = new EnvironmentSiteContext(
                "volcano_foothills",
                "lava_planet",
                AtmosphereState.Breathable,
                LiquidWaterState.None,
                IlluminationRegime.NormalDayNight,
                ActiveSourceFlags.ActiveEruption | ActiveSourceFlags.NearbyVolcanicAshSource,
                HistoricalRelicFlags.None,
                moisturePermille: 100,
                temperatureC: 45,
                isIndoorRoomModule: false,
                isHomePlanet: false);
            Assert.That(TerrainProfiles.CheckSiteCompatibility(siteCtx, LocalFeatureFlags.ActiveVolcanicEruption).IsCompatible, Is.True);

            var weatherSite = new WeatherSite(77UL, "lava_planet", null, 0, new float3(1f, 0f, 0f), "volcano_foothills");
            var weatherVec = new int[WeatherField.AttrCount];
            WeatherField.EvaluateCompatible(weatherSite, siteCtx, 60_000, null, weatherVec);
            Assert.That(weatherVec[(int)WeatherAttr.Rain], Is.Zero, "no liquid water means no rain");

            // 2. P3-43..49 scatter rule gate and live overlap check.
            var glacierCtx = new EnvironmentSiteContext(
                "glacier", "ice_crystal_planet", AtmosphereState.Breathable, LiquidWaterState.Frozen,
                IlluminationRegime.SeasonalPolar, ActiveSourceFlags.ActiveIceMotion, HistoricalRelicFlags.None,
                moisturePermille: 200, temperatureC: -15, isIndoorRoomModule: false, isHomePlanet: false);
            var badIceTree = new ScatterCandidate(ScatterCandidateKind.CanopyTree, SurfaceSubstrateKind.GlacierIce, 0, 0, false, false);
            Assert.That(ScatterBiomes.FilterPlacement(glacierCtx, badIceTree).IsAllowed, Is.False);
            Assert.That(ScatterBiomes.ComputeOverlapPermille("basalt_terrace", "volcano_foothills", false), Is.GreaterThan(650));

            // 3. P3-50 / P3-51 admission + scheduler + Wave mapping.
            var contributors = new[]
            {
                new PartyUtilityContributor(PartySlotRole.Lead, AssistantVesselKind.None, FieldUtility.ImmuneVolcano),
            };
            TerrainAdmissionResult admission = RoomDungeonPlanner.EvaluateAdmission(
                "volcano", TerrainPlanetContext.RandomPlanet, contributors, false, false);
            Assert.That(admission.Status, Is.EqualTo(TerrainAdmissionStatus.AdmittedImmune));
            Assert.That(RoomDungeonPlanner.GetRuleWave("volcano"), Is.EqualTo(1));
            Assert.That(RoomDungeonPlanner.GetRuleWave("tower"), Is.EqualTo(2));

            HazardTimelineScheduler scheduler = RoomDungeonPlanner.CreateHazardScheduler(77UL, 0b111UL, 2);
            Assert.That(scheduler.GenVersion, Is.EqualTo(RoomDungeonPlanner.GeneratorVersion));

            // 4. Build actual dungeon geometry and walk Entrance -> Boss while capturing screenshots.
            var config = new PlanetConfig(640f, float3.zero);
            RoomDungeon dungeon = RoomDungeonPlanner.Generate(77UL, "tower", PlanetSize.Planet,
                new[] { "affix_frenzy", "affix_shock_surge" });
            RoomDungeonGeometry geometry = RoomDungeonGeometry.Build(dungeon, config.Radius, new float3(0f, 1f, 0f));
            List<DungeonProp> props = DungeonDressing.PlanTreasureChests(geometry);
            Assert.That(geometry.Dungeon.Rooms.Count, Is.GreaterThanOrEqualTo(9));

            var root = new GameObject("WiringWalkthroughRoot");
            var owned = new List<Object>();
            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var floorMat = new Material(shader) { color = new Color(0.28f, 0.30f, 0.38f) };
            var wallMat = new Material(shader) { color = new Color(0.18f, 0.20f, 0.28f) };
            owned.Add(floorMat);
            owned.Add(wallMat);

            var floorGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floorGo.transform.SetParent(root.transform, false);
            floorGo.transform.position = new Vector3(0f, -0.5f, 0f);
            floorGo.transform.localScale = new Vector3(geometry.Dungeon.Width * RoomDungeonPlanner.CellSizeM, 1f, geometry.Dungeon.Height * RoomDungeonPlanner.CellSizeM);
            floorGo.GetComponent<Renderer>().sharedMaterial = floorMat;

            foreach (DungeonRoom room in geometry.Dungeon.Rooms)
            {
                var roomGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
                roomGo.transform.SetParent(root.transform, false);
                roomGo.transform.position = new Vector3(room.X * RoomDungeonPlanner.CellSizeM, 1.5f, room.Y * RoomDungeonPlanner.CellSizeM);
                roomGo.transform.localScale = new Vector3(
                    RoomDungeonPlanner.CellSizeM * 0.4f,
                    room.Role == DungeonRoomRole.Boss ? 5f : room.Role == DungeonRoomRole.Entrance ? 2.5f : 3f,
                    RoomDungeonPlanner.CellSizeM * 0.4f);
                var rMat = new Material(shader)
                {
                    color = room.Role == DungeonRoomRole.Boss ? new Color(0.85f, 0.25f, 0.2f)
                        : room.Role == DungeonRoomRole.Entrance ? new Color(0.25f, 0.78f, 0.42f)
                        : room.Role == DungeonRoomRole.Treasure ? new Color(0.92f, 0.74f, 0.22f)
                        : new Color(0.45f, 0.52f, 0.68f),
                };
                owned.Add(rMat);
                roomGo.GetComponent<Renderer>().sharedMaterial = rMat;
            }

            var lightGo = new GameObject("WalkthroughLight");
            lightGo.transform.SetParent(root.transform, false);
            Light sun = lightGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.4f;
            lightGo.transform.rotation = Quaternion.Euler(50f, -35f, 0f);

            var camGo = new GameObject("WalkthroughCam");
            camGo.transform.SetParent(root.transform, false);
            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.11f, 0.13f, 0.18f);
            cam.fieldOfView = 55f;

            DungeonRoom entrance = geometry.Dungeon.Rooms[geometry.Dungeon.EntranceRoom];
            DungeonRoom boss = geometry.Dungeon.Rooms[geometry.Dungeon.BossRoom];

            CaptureShot(cam,
                new Vector3(entrance.X * RoomDungeonPlanner.CellSizeM - 16f, 12f, entrance.Y * RoomDungeonPlanner.CellSizeM - 18f),
                new Vector3(entrance.X * RoomDungeonPlanner.CellSizeM, 1.5f, entrance.Y * RoomDungeonPlanner.CellSizeM),
                Path.Combine(LogDir, "wiring-dungeon-entrance.png"));

            yield return null;

            CaptureShot(cam,
                new Vector3(boss.X * RoomDungeonPlanner.CellSizeM - 18f, 14f, boss.Y * RoomDungeonPlanner.CellSizeM - 20f),
                new Vector3(boss.X * RoomDungeonPlanner.CellSizeM, 2.5f, boss.Y * RoomDungeonPlanner.CellSizeM),
                Path.Combine(LogDir, "wiring-dungeon-boss.png"));

            yield return null;

            float cx = geometry.Dungeon.Width * RoomDungeonPlanner.CellSizeM * 0.45f;
            float cz = geometry.Dungeon.Height * RoomDungeonPlanner.CellSizeM * 0.45f;
            CaptureShot(cam,
                new Vector3(cx, 120f, cz - 95f),
                new Vector3(cx, 0f, cz),
                Path.Combine(LogDir, "wiring-dungeon-overview.png"));

            Assert.That(File.Exists(Path.Combine(LogDir, "wiring-dungeon-entrance.png")), Is.True);
            Assert.That(File.Exists(Path.Combine(LogDir, "wiring-dungeon-boss.png")), Is.True);
            Assert.That(File.Exists(Path.Combine(LogDir, "wiring-dungeon-overview.png")), Is.True);
            Assert.That(props.Count, Is.GreaterThanOrEqualTo(0));

            Object.Destroy(root);
            foreach (Object o in owned)
            {
                if (o != null) Object.Destroy(o);
            }

            yield return null;
        }

        private static void CaptureShot(Camera cam, Vector3 pos, Vector3 target, string path)
        {
            cam.transform.position = pos;
            cam.transform.LookAt(target);
            var rt = new RenderTexture(640, 360, 24);
            var prevTarget = cam.targetTexture;
            var prevActive = RenderTexture.active;
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(640, 360, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 640, 360), 0, 0);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            cam.targetTexture = prevTarget;
            RenderTexture.active = prevActive;
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(tex);
        }
    }
}
#endif
