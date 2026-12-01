using System;
using System.Collections;
using Cosmimera.Bootstrap.Demo;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Cosmimera.Bootstrap.Tests
{
    // REQ: docs/design/everyday-objects.md#美術路線 (step 3) — test-bench screenshots of runtime-assembled objects with the
    // in-game toon materials (Logs/objects-runtime-<function>.png) for the user to pick from.
    public sealed class ObjectLineupTests
    {
        private GameObject _stage;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_stage != null) Object.Destroy(_stage);
            yield return null;
        }

        [UnityTest]
        public IEnumerator Capture_runtime_objects_when_requested()
        {
            if (Environment.GetEnvironmentVariable("COSMIMERA_CAPTURE") != "1")
            {
                Assert.Ignore("visual proof only: set COSMIMERA_CAPTURE=1 and run without -nographics");
            }

#if UNITY_EDITOR
            var kit = UnityEditor.AssetDatabase.LoadAssetAtPath<ObjectKitTable>(ObjectKitTableBuilder.TableAssetPath);
#else
            ObjectKitTable kit = null;
#endif
            Assert.That(kit, Is.Not.Null);
            _stage = new GameObject("object-lineup");
            var sun = new GameObject("sun").AddComponent<Light>();
            sun.transform.SetParent(_stage.transform, false);
            sun.type = LightType.Directional;
            sun.intensity = 1.2f;
            sun.color = new Color(1f, 0.96f, 0.88f);
            sun.transform.rotation = Quaternion.Euler(35f, -30f, 0f);
            RenderSettings.ambientLight = new Color(0.55f, 0.7f, 0.85f) * 0.65f;
            Material[] materials = ObjectMeshes.CreateMaterials(Shader.Find("Cosmimera/ToonScenery"));

            var camera = new GameObject("camera").AddComponent<Camera>();
            camera.transform.SetParent(_stage.transform, false);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.62f, 0.74f, 0.84f);
            camera.fieldOfView = 30f;
            string dir = System.IO.Path.Combine(Application.dataPath, "..", "Logs");

            // Columns: the eight eras. Rows: pristine pure style, a mixed worn settlement, a ruin.
            ArchEra[] eras = (ArchEra[])Enum.GetValues(typeof(ArchEra));
            ArchMix[] rows =
            {
                new ArchMix(ArchRegion.Verdant, ArchEra.Agrarian, 0f, 0f, 0f),
                new ArchMix(ArchRegion.Crystal, ArchEra.Industrial, 0.45f, 0.45f, 0.2f),
                new ArchMix(ArchRegion.Storm, ArchEra.Wasteland, 0.3f, 0.85f, 0.8f),
            };
            int sheetIndex = 0;
            foreach (ObjectFunction fn in Enum.GetValues(typeof(ObjectFunction)))
            {
                if (!kit.Has(fn, ArchEra.Agrarian)) continue;
                var sheet = new GameObject(fn.ToString());
                sheet.transform.SetParent(_stage.transform, false);
                sheet.transform.localPosition = new Vector3(0f, 0f, ++sheetIndex * 200f);
                float extent = 0f;
                var built = new (GameObject go, Bounds b)[eras.Length * rows.Length];
                for (int row = 0; row < rows.Length; row++)
                {
                    for (int e = 0; e < eras.Length; e++)
                    {
                        ObjectLookSpec spec = ObjectLooks.Sample(fn, (ArchRegion)((e + row) % 6), eras[e], rows[row], (ulong)(e * 31 + row * 7 + 1));
                        if (!ObjectMeshes.TryBuild(spec, kit, out Mesh mesh)) continue;
                        var go = new GameObject($"{eras[e]}_{row}");
                        go.transform.SetParent(sheet.transform, false);
                        go.transform.localRotation = Quaternion.Euler(0f, 160f, 0f);
                        go.AddComponent<MeshFilter>().sharedMesh = mesh;
                        go.AddComponent<MeshRenderer>().sharedMaterials = materials;
                        built[row * eras.Length + e] = (go, mesh.bounds);
                        extent = Mathf.Max(extent, mesh.bounds.size.x, mesh.bounds.size.y, mesh.bounds.size.z);
                    }
                }

                float cell = extent * 1.35f;
                for (int i = 0; i < built.Length; i++)
                {
                    if (built[i].go == null) continue;
                    int row = i / eras.Length, e = i % eras.Length;
                    built[i].go.transform.localPosition = new Vector3((e - 3.5f) * cell, -row * cell - built[i].b.center.y, 0f);
                }

                yield return null;
                Vector3 centre = sheet.transform.position + new Vector3(0f, -cell, 0f);
                float distance = cell * 8.6f / (2f * Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad)) / camera.aspect * 0.8f;
                camera.transform.position = centre + new Vector3(0f, cell * 0.35f, -distance);
                camera.transform.LookAt(centre);
                ScatterFieldTests.Shoot(camera, System.IO.Path.Combine(dir, "objects-runtime-" + fn + ".png"));
            }
        }
    }
}
