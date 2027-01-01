using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.Crafting;
using Cosmimera.GameData;
using Cosmimera.Planet;
using Cosmimera.WorldGen;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Cosmimera.Bootstrap.Tests
{
    /// <summary>
    /// PlayMode verification and GPU screenshot capture for P1-16 (WorldProps 80 clean-geometry GLB override pipeline).
    /// </summary>
    public sealed class WorldPropsCaptureTests
    {
        private const BindingFlags PrivateInstance = BindingFlags.NonPublic | BindingFlags.Instance;
        private readonly List<Object> _owned = new List<Object>();
        private GameObject _stage;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_stage != null)
            {
                Object.Destroy(_stage);
                _stage = null;
            }

            for (int i = _owned.Count - 1; i >= 0; i--)
            {
                if (_owned[i] != null)
                {
                    Object.Destroy(_owned[i]);
                }
            }

            _owned.Clear();
            yield return null;
        }

        [UnityTest]
        public IEnumerator DemoScene_HasAssetOverrideTableWiredWithAllSixDomains()
        {
            SceneManager.LoadScene("Demo");
            yield return null;

            DemoGame game = Object.FindFirstObjectByType<DemoGame>();
            Assert.That(game, Is.Not.Null, "DemoGame not found in Demo scene");

            var table = (AssetOverrideTable)typeof(DemoGame).GetField("_assetOverrides", PrivateInstance)?.GetValue(game);
            Assert.That(table, Is.Not.Null, "DemoGame._assetOverrides must be wired in Demo.unity");
            Assert.That(table.Entries.Count, Is.GreaterThanOrEqualTo(67), "Expected at least the 67 clean-geometry WorldProps GLB override entries");

            var domains = new HashSet<AssetDomain>();
            for (int i = 0; i < table.Entries.Count; i++)
            {
                domains.Add(table.Entries[i].domain);
                Assert.That(table.Entries[i].prefab, Is.Not.Null,
                    $"Missing prefab for {table.Entries[i].domain}/{table.Entries[i].key} (lod {table.Entries[i].lodLevel})");
            }

            foreach (AssetDomain d in Enum.GetValues(typeof(AssetDomain)))
            {
                Assert.That(domains.Contains(d), Is.True, $"Missing domain {d} in DemoGame._assetOverrides");
            }
        }

        [UnityTest]
        public IEnumerator Capture_world_props_catalog_and_live_views_when_requested()
        {
            if (Environment.GetEnvironmentVariable("COSMIMERA_CAPTURE") != "1")
            {
                Assert.Ignore("visual proof only: set COSMIMERA_CAPTURE=1 and run without -nographics");
            }

            SceneManager.LoadScene("Demo");
            yield return null;

            DemoGame game = Object.FindFirstObjectByType<DemoGame>();
            Assert.That(game, Is.Not.Null, "DemoGame not found in Demo scene");
            var table = (AssetOverrideTable)Field(game, "_assetOverrides");
            Assert.That(table, Is.Not.Null);

            string outDir = Path.Combine(Application.dataPath, "..", "Logs");
            Directory.CreateDirectory(outDir);

            // Disable Demo camera/canvas while capturing isolated catalog sheets and live testbeds.
            var demoRootGo = game.gameObject;
            var prevCameras = Object.FindObjectsByType<Camera>(FindObjectsSortMode.None);
            var prevCamEnabled = new bool[prevCameras.Length];
            for (int i = 0; i < prevCameras.Length; i++)
            {
                prevCamEnabled[i] = prevCameras[i].enabled;
                prevCameras[i].enabled = false;
            }

            var prevAmbient = RenderSettings.ambientLight;
            var prevAmbientMode = RenderSettings.ambientMode;
            var prevFog = RenderSettings.fog;
            try
            {
                // 1. Per-category catalog contact sheets.
                List<AssetOverrideEntry> floraLod0 = Filter(table, AssetDomain.FloraRocks, 0);
                int half = (floraLod0.Count + 1) / 2;
                yield return CaptureSheet(floraLod0.GetRange(0, half), 5, 4f,
                    Path.Combine(outDir, "p1-16-catalog-flora_rocks-1.png"), 0f);
                yield return CaptureSheet(floraLod0.GetRange(half, floraLod0.Count - half), 5, 4f,
                    Path.Combine(outDir, "p1-16-catalog-flora_rocks-2.png"), 0f);

                yield return CaptureSheet(Filter(table, AssetDomain.DungeonWalls, 0), 5, 10f,
                    Path.Combine(outDir, "p1-16-catalog-dungeon_walls.png"), 0f);

                yield return CaptureSheet(Filter(table, AssetDomain.Landmarks, 0), 4, 14f,
                    Path.Combine(outDir, "p1-16-catalog-landmarks.png"), 0f);

                yield return CaptureSheet(Filter(table, AssetDomain.Gear, 0), 4, 1.8f,
                    Path.Combine(outDir, "p1-16-catalog-gear.png"), 0.9f);

                yield return CaptureSheet(Filter(table, AssetDomain.Crops, 0), 5, 1.6f,
                    Path.Combine(outDir, "p1-16-catalog-crops.png"), 0f, "Stage_Mature");

                yield return CaptureSheet(Filter(table, AssetDomain.Settlements, 0), 4, 8f,
                    Path.Combine(outDir, "p1-16-catalog-settlements.png"), 0f);

                yield return CaptureLodComparison(table, Path.Combine(outDir, "p1-16-catalog-lod0-vs-lod1.png"));

                // 2. Live integration shots.
                yield return CaptureLiveFlora(table, game, Path.Combine(outDir, "p1-16-live-flora-verdant.png"));
                yield return CaptureLiveDungeon(table, Path.Combine(outDir, "p1-16-live-dungeon.png"));
                yield return CaptureLiveCrops(table, game, Path.Combine(outDir, "p1-16-live-crops.png"));
                yield return CaptureLivePaperdollGear(game, table, Path.Combine(outDir, "p1-16-live-gear-paperdoll.png"));
            }
            finally
            {
                RenderSettings.ambientLight = prevAmbient;
                RenderSettings.ambientMode = prevAmbientMode;
                RenderSettings.fog = prevFog;
                for (int i = 0; i < prevCameras.Length; i++)
                {
                    if (prevCameras[i] != null) prevCameras[i].enabled = prevCamEnabled[i];
                }
                _ = demoRootGo;
            }
        }

        private IEnumerator CaptureSheet(
            List<AssetOverrideEntry> items,
            int columns,
            float targetHeightM,
            string filePath,
            float pedestalLiftM,
            string activeChildNode = null)
        {
            ClearStage();
            SetupStudioStage(new Color(0.68f, 0.74f, 0.80f), pedestalLiftM == 0f);

            int rows = Mathf.Max(1, Mathf.CeilToInt(items.Count / (float)columns));
            float cell = targetHeightM * 1.45f;
            float widthM = columns * cell;
            float depthM = rows * cell;

            for (int i = 0; i < items.Count; i++)
            {
                int col = i % columns;
                int row = i / columns;
                float x = (col - (columns - 1) * 0.5f) * cell;
                float z = ((rows - 1) * 0.5f - row) * cell;

                var slot = new GameObject($"Cell_{i}_{items[i].key}");
                slot.transform.SetParent(_stage.transform, false);
                slot.transform.localPosition = new Vector3(x, pedestalLiftM, z);
                slot.transform.localRotation = Quaternion.Euler(0f, 200f, 0f);

                float maxFootprint = cell * 0.42f;
                AssetOverrideTable.InstantiateVisual(items[i], slot.transform, "Model",
                    targetHeightM, maxFootprint, activeChildNode);
            }

            Camera cam = CreateStageCamera(32f, new Color(0.58f, 0.72f, 0.86f));
            float span = Mathf.Max(widthM * 0.65f, depthM * 1.15f);
            float dist = Mathf.Max(span * 1.15f, targetHeightM * 2.2f) * 1.22f;
            cam.transform.position = new Vector3(widthM * 0.08f, targetHeightM * 0.65f + dist * 0.52f, -dist * 0.88f);
            cam.transform.LookAt(new Vector3(0f, targetHeightM * 0.30f + pedestalLiftM * 0.5f, 0f));

            yield return null;
            ScatterFieldTests.Shoot(cam, filePath);
            Assert.That(File.Exists(filePath) && new FileInfo(filePath).Length > 1024, Is.True, $"Empty capture: {filePath}");
        }

        private IEnumerator CaptureLodComparison(AssetOverrideTable table, string filePath)
        {
            ClearStage();
            SetupStudioStage(new Color(0.70f, 0.75f, 0.80f), true);

            (AssetDomain domain, string key, string region, float targetH)[] pairs =
            {
                (AssetDomain.Landmarks, "Spire", "Ice", 6f),
                (AssetDomain.FloraRocks, "TreeFern", "Verdant", 2.5f),
                (AssetDomain.DungeonWalls, "cave", "any", 4f),
                (AssetDomain.DungeonWalls, "laboratory", "any", 4f),
                (AssetDomain.Landmarks, "Observatory", "Metropolis", 6f),
                (AssetDomain.Landmarks, "SunAltar", "Radiant", 5f),
            };

            const float pairSpacing = 11f;
            const float rowSpacing = 10f;
            int cols = 3;
            int rows = 2;

            for (int i = 0; i < pairs.Length; i++)
            {
                int col = i % cols;
                int row = i / cols;
                float cx = (col - (cols - 1) * 0.5f) * pairSpacing;
                float cz = ((rows - 1) * 0.5f - row) * rowSpacing;

                for (int lod = 0; lod <= 1; lod++)
                {
                    if (!table.TryResolve(pairs[i].domain, pairs[i].key, pairs[i].region,
                            AssetOverrideTable.AnyHint, lod, out AssetOverrideEntry entry))
                    {
                        continue;
                    }

                    var slot = new GameObject($"{pairs[i].key}_lod{lod}");
                    slot.transform.SetParent(_stage.transform, false);
                    slot.transform.localPosition = new Vector3(cx + (lod == 0 ? -2.2f : 2.2f), 0f, cz);
                    slot.transform.localRotation = Quaternion.Euler(0f, 200f, 0f);
                    AssetOverrideTable.InstantiateVisual(entry, slot.transform, "Model", pairs[i].targetH, 2.0f);
                }
            }

            Camera cam = CreateStageCamera(34f, new Color(0.58f, 0.72f, 0.86f));
            cam.transform.position = new Vector3(0f, 16f, -24f);
            cam.transform.LookAt(new Vector3(0f, 2f, 0f));

            yield return null;
            ScatterFieldTests.Shoot(cam, filePath);
            Assert.That(File.Exists(filePath) && new FileInfo(filePath).Length > 1024, Is.True, $"Empty capture: {filePath}");
        }

        private IEnumerator CaptureLiveFlora(AssetOverrideTable table, DemoGame game, string filePath)
        {
            ClearStage();
            SetupSunlightOnly();

            var config = new PlanetConfig(640f, float3.zero);
            float3 up = math.normalize(new float3(0f, 1f, 0.15f));
            PlanetFrame frame = PlanetFrame.FromUp(up);

            // Curved patch ground under the flora.
            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            ground.name = "SphereGround";
            ground.transform.SetParent(_stage.transform, false);
            ground.transform.position = Vector3.zero;
            ground.transform.localScale = Vector3.one * (config.Radius * 2f);
            Shader scenery = (Shader)Field(game, "_sceneryShader");
            ground.GetComponent<Renderer>().sharedMaterial =
                PlanetLook.SceneryMaterial(scenery, new Color(0.36f, 0.58f, 0.28f), new Color(0.42f, 0.64f, 0.31f), 0f, 0f, 0f, 0f);

            var planner = new ScatterPlanner(config, 42UL, "verdant_planet", _ => 0f, null, null);
            var scatterGo = new GameObject("LiveScatter");
            scatterGo.transform.SetParent(_stage.transform, false);
            ScatterField field = scatterGo.AddComponent<ScatterField>();
            field.enabled = false;
            field.Configure(config, planner, "verdant_planet", () => config.ToWorld(up, 0f),
                (Shader)Field(game, "_toonShader"), _ => false, scenery, Season.Summer, null, table);

            typeof(ScatterField).GetMethod("Refresh", PrivateInstance)
                ?.Invoke(field, new object[] { config.ToWorld(up, 0f) });
            yield return null;

            Camera cam = CreateStageCamera(48f, new Color(0.55f, 0.78f, 0.94f));
            float3 camPos = config.ToWorld(up, 12f) - frame.North * 26f + frame.East * 8f;
            float3 lookAt = config.ToWorld(up, 2f) + frame.North * 8f;
            cam.transform.position = camPos;
            cam.transform.LookAt(lookAt, frame.Up);

            yield return null;
            ScatterFieldTests.Shoot(cam, filePath);
            Assert.That(File.Exists(filePath) && new FileInfo(filePath).Length > 1024, Is.True, $"Empty capture: {filePath}");
        }

        private IEnumerator CaptureLiveDungeon(AssetOverrideTable table, string filePath)
        {
            ClearStage();
            SetupSunlightOnly();

            var config = new PlanetConfig(640f, float3.zero);
            var dungeonGo = new GameObject("LiveDungeon");
            dungeonGo.transform.SetParent(_stage.transform, false);

            // Spawn two dungeon wall kits side-by-side: laboratory (north hemisphere) and cave (shifted east).
            float3 upLab = math.normalize(new float3(0f, 1f, 0f));
            RoomDungeon lab = RoomDungeonPlanner.Generate(12345UL, "laboratory", PlanetSize.Moon, new[] { "swift" });
            RoomDungeonGeometry labGeo = RoomDungeonGeometry.Build(lab, config.Radius, upLab);
            Assert.That(DungeonDressing.TryInstantiateWallKit(labGeo, "laboratory", config, _ => 0f,
                dungeonGo.transform, table, _owned), Is.True, "laboratory GLB wall kit failed to instantiate");

            // Curved spherical ground matching the dungeon's R=640 m planet radius.
            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            ground.name = "SphereGround";
            ground.transform.SetParent(_stage.transform, false);
            ground.transform.position = Vector3.zero;
            ground.transform.localScale = Vector3.one * (config.Radius * 2f);
            var gMat = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"))
            {
                color = new Color(0.24f, 0.27f, 0.30f)
            };
            _owned.Add(gMat);
            ground.GetComponent<Renderer>().sharedMaterial = gMat;

            // Place camera above the entrance looking across the laboratory wall runs.
            WallRun first = labGeo.WallRuns[0];
            float3 wallCenterDir = labGeo.LocalToDirection((first.From + first.To) * 0.5f);
            PlanetFrame camFrame = PlanetFrame.FromUp(wallCenterDir);
            Camera cam = CreateStageCamera(50f, new Color(0.14f, 0.17f, 0.22f));
            cam.transform.position = config.ToWorld(wallCenterDir, 32f) - camFrame.North * 36f + camFrame.East * 24f;
            cam.transform.LookAt(config.ToWorld(wallCenterDir, 2f), camFrame.Up);

            yield return null;
            ScatterFieldTests.Shoot(cam, filePath);
            Assert.That(File.Exists(filePath) && new FileInfo(filePath).Length > 1024, Is.True, $"Empty capture: {filePath}");
        }

        private IEnumerator CaptureLiveCrops(AssetOverrideTable table, DemoGame game, string filePath)
        {
            ClearStage();
            SetupSunlightOnly();

            var config = new PlanetConfig(640f, float3.zero);
            float3 up = math.normalize(new float3(0f, 1f, 0f));
            PlanetFrame frame = PlanetFrame.FromUp(up);

            // Curved spherical ground matching the crops' R=640 m planet radius.
            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            ground.name = "SphereGround";
            ground.transform.SetParent(_stage.transform, false);
            ground.transform.position = Vector3.zero;
            ground.transform.localScale = Vector3.one * (config.Radius * 2f);
            var soilMat = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"))
            {
                color = new Color(0.32f, 0.24f, 0.16f)
            };
            _owned.Add(soilMat);
            ground.GetComponent<Renderer>().sharedMaterial = soilMat;

            ConstructorInfo ctor = typeof(RunCropField).GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic)[0];
            CropKind[] kinds = { CropKind.Wheat, CropKind.Rice, CropKind.Maize, CropKind.Grape };
            var fields = new List<RunCropField>();
            for (int i = 0; i < kinds.Length; i++)
            {
                float offsetX = (i - 1.5f) * 14f;
                float3 dir = math.normalize(up * config.Radius + frame.East * offsetX);
                float3 facing = math.normalize(frame.North - dir * math.dot(frame.North, dir));
                fields.Add((RunCropField)ctor.Invoke(new object[] { i, kinds[i], dir, facing, 8f }));
            }

            var cropGo = new GameObject("LiveCrops");
            cropGo.transform.SetParent(_stage.transform, false);
            CropFieldView view = cropGo.AddComponent<CropFieldView>();
            view.Configure(config, fields, _ => 0f, (Shader)Field(game, "_sceneryShader"), table);

            Camera cam = CreateStageCamera(44f, new Color(0.55f, 0.78f, 0.94f));
            cam.transform.position = config.ToWorld(up, 12f) - frame.North * 24f + frame.East * 6f;
            cam.transform.LookAt(config.ToWorld(up, 0.8f), frame.Up);

            yield return null;
            ScatterFieldTests.Shoot(cam, filePath);
            Assert.That(File.Exists(filePath) && new FileInfo(filePath).Length > 1024, Is.True, $"Empty capture: {filePath}");
        }

        private IEnumerator CaptureLivePaperdollGear(DemoGame game, AssetOverrideTable table, string filePath)
        {
            ClearStage();
            var models = (CharacterModelTable)Field(game, "_characterModels");
            Assert.That(models != null && models.Entries.Count > 0, Is.True, "CharacterModelTable missing in Demo");

            var origin = new GearOrigin("verdant_planet", 42);
            PaperdollGear Gear(string slot, GearKind kind, ulong seed) =>
                new PaperdollGear(slot, slot + kind + seed, GearLooks.ForCopy(kind, new ItemLook(origin, seed)));

            var worn = new[]
            {
                Gear(EquipmentSlots.MainHand, GearKind.Sword, 1),
                Gear(EquipmentSlots.OffHand, GearKind.Shield, 2),
                Gear(EquipmentSlots.Head, GearKind.Headwear, 3),
                Gear(EquipmentSlots.Upper, GearKind.Upper, 4),
                Gear(EquipmentSlots.Hands, GearKind.Gloves, 5),
                Gear(EquipmentSlots.Lower, GearKind.Lower, 6),
                Gear(EquipmentSlots.Accessory, GearKind.Accessory, 7),
            };

            using (var preview = new PaperdollPreview(
                       (Shader)Field(game, "_toonShader"),
                       (Shader)Field(game, "_sceneryShader"),
                       (CreatureModelTable)Field(game, "_creatureModels"),
                       table))
            {
                CharacterModelEntry entry = models.Entries[0];
                preview.SetPlayerTarget(entry.prefab, entry.animatorController, entry.id, worn);
                preview.Rotate(205f);
                preview.SyncPose();
                for (int f = 0; f < 4; f++) yield return null;
                SaveTexture(preview.Texture, filePath);

                string backPath = Path.Combine(Path.GetDirectoryName(filePath) ?? "", "p1-16-live-gear-paperdoll-back.png");
                preview.Rotate(180f);
                preview.SyncPose();
                for (int f = 0; f < 4; f++) yield return null;
                SaveTexture(preview.Texture, backPath);
                Assert.That(File.Exists(backPath) && new FileInfo(backPath).Length > 1024, Is.True, $"Empty capture: {backPath}");
            }

            Assert.That(File.Exists(filePath) && new FileInfo(filePath).Length > 1024, Is.True, $"Empty capture: {filePath}");
        }

        private void ClearStage()
        {
            if (_stage != null)
            {
                Object.DestroyImmediate(_stage);
            }

            _stage = new GameObject("WorldPropsCaptureStage");
        }

        private void SetupStudioStage(Color groundColor, bool addGround)
        {
            SetupSunlightOnly();
            if (!addGround) return;

            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "StudioGround";
            ground.transform.SetParent(_stage.transform, false);
            ground.transform.localScale = Vector3.one * 30f;
            var mat = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"))
            {
                color = groundColor
            };
            _owned.Add(mat);
            ground.GetComponent<Renderer>().sharedMaterial = mat;
        }

        private void SetupSunlightOnly()
        {
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.transform.SetParent(_stage.transform, false);
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;
            sun.intensity = 1.35f;
            sun.color = new Color(1f, 0.96f, 0.90f);
            sun.transform.rotation = Quaternion.Euler(42f, -35f, 0f);

            var fill = new GameObject("Fill").AddComponent<Light>();
            fill.transform.SetParent(_stage.transform, false);
            fill.type = LightType.Directional;
            fill.shadows = LightShadows.None;
            fill.intensity = 0.45f;
            fill.color = new Color(0.70f, 0.84f, 1f);
            fill.transform.rotation = Quaternion.Euler(25f, 145f, 0f);

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.62f, 0.74f, 0.88f) * 0.65f;
            RenderSettings.fog = false;
        }

        private Camera CreateStageCamera(float fov, Color bg)
        {
            var cam = new GameObject("CaptureCamera").AddComponent<Camera>();
            cam.transform.SetParent(_stage.transform, false);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = bg;
            cam.fieldOfView = fov;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 2000f;
            return cam;
        }

        private static List<AssetOverrideEntry> Filter(AssetOverrideTable table, AssetDomain domain, int lodLevel)
        {
            var list = new List<AssetOverrideEntry>();
            for (int i = 0; i < table.Entries.Count; i++)
            {
                AssetOverrideEntry e = table.Entries[i];
                if (e.domain == domain && e.lodLevel == lodLevel && e.prefab != null)
                {
                    list.Add(e);
                }
            }

            return list;
        }

        private static object Field(object obj, string name) =>
            obj.GetType().GetField(name, PrivateInstance)?.GetValue(obj);

        private static void SaveTexture(Texture texture, string path)
        {
            var rt = (RenderTexture)texture;
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = rt;
            var image = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            image.Apply();
            RenderTexture.active = previous;
            File.WriteAllBytes(path, image.EncodeToPNG());
            Object.Destroy(image);
        }
    }
}
