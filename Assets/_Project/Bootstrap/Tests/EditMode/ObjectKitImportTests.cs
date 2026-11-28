using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Cosmimera.Bootstrap.Demo;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Cosmimera.Bootstrap.Tests
{
    // REQ: docs/decisions/ADR-0016-forge-procedural-part-kits.md (後果: 匯入門檻) — the forge part kits must match the
    // catalogue's part layout, ship every era and every variant, and stay inside the triangle budget once imported.
    public sealed class ObjectKitImportTests
    {
        private const string Root = "Assets/_Project/Art/Objects";
        private static readonly string[] Eras = Enum.GetNames(typeof(ArchEra));

        private static JObject Manifest()
        {
            string path = Path.Combine(Application.dataPath, "_Project/Art/Objects/object-kit.json");
            Assert.That(File.Exists(path), Is.True, "object-kit.json missing: run forge tools/object-kit/build.py");
            return JObject.Parse(File.ReadAllText(path));
        }

        private static IEnumerable<TestCaseData> Delivered()
        {
            string path = Path.Combine(Application.dataPath, "_Project/Art/Objects/object-kit.json");
            if (!File.Exists(path)) yield break;
            foreach (JProperty fn in ((JObject)JObject.Parse(File.ReadAllText(path))["functions"]).Properties())
                yield return new TestCaseData(fn.Name).SetName($"Kit_{fn.Name}");
        }

        private static IEnumerable<TestCaseData> Regional()
        {
            string path = Path.Combine(Application.dataPath, "_Project/Art/Objects/object-kit.json");
            if (!File.Exists(path)) yield break;
            foreach (JProperty fn in ((JObject)JObject.Parse(File.ReadAllText(path))["functions"]).Properties())
            {
                if (!(fn.Value["regions"] is JObject regions)) continue;
                foreach (JProperty region in regions.Properties())
                    yield return new TestCaseData(fn.Name, region.Name).SetName($"Kit_{fn.Name}_{region.Name}");
            }
        }

        // REQ: everyday-objects.md#四星球形體 — same slots, variants and budget as the shared form, every era delivered.
        [TestCaseSource(nameof(Regional))]
        public void Regional_kit_follows_the_shared_layout_and_budget(string name, string region)
        {
            JObject m = Manifest();
            JObject fn = (JObject)m["functions"][name];
            Assert.That(Enum.TryParse(region, out ArchRegion r) && (int)r >= ArchitectureMeshes.LookRegionCount, Is.True,
                $"{region} is not a newer planet's own tradition");
            string[] slots = fn["slots"].Select(s => (string)s).ToArray();
            int budget = (int)m["budget"][(string)fn["size"]];
            JObject eras = (JObject)fn["regions"][region];
            Assert.That(eras.Properties().Select(p => p.Name), Is.EquivalentTo(Eras));
            foreach (JProperty era in eras.Properties())
            {
                Assert.That((int)era.Value["max_assembled"], Is.LessThanOrEqualTo(budget), $"{name}/{era.Name}/{region}");
                string asset = $"{Root}/{(string)era.Value["file"]}";
                var names = new HashSet<string>(AssetDatabase.LoadAllAssetsAtPath(asset).OfType<Mesh>().Select(x => x.name));
                foreach (string slot in slots)
                {
                    Assert.That(((JArray)era.Value["tris"][slot]).Count, Is.EqualTo(ObjectLooks.VariantsPerSlot), $"{name}/{era.Name}/{region}/{slot}");
                    for (int k = 0; k < ObjectLooks.VariantsPerSlot; k++)
                        Assert.That(names, Does.Contain($"{slot}_v{k}"), asset);
                }
            }
        }

        [Test]
        public void Manifest_matches_generator_budget_and_variant_count()
        {
            JObject m = Manifest();
            Assert.That((int)m["variants"], Is.EqualTo(ObjectLooks.VariantsPerSlot));
            Assert.That(((JObject)m["functions"]).Count, Is.GreaterThan(0));
        }

        [TestCaseSource(nameof(Delivered))]
        public void Kit_follows_the_catalogue_layout_and_budget(string name)
        {
            JObject m = Manifest();
            JObject fn = (JObject)m["functions"][name];
            Assert.That(Enum.TryParse(name, out ObjectFunction function), Is.True, $"{name} is not an ObjectFunction");
            ObjectEntry entry = ObjectCatalog.Get(function);
            Assert.That((string)fn["family"], Is.EqualTo(entry.Family.ToString()));
            string[] slots = fn["slots"].Select(s => (string)s).ToArray();
            Assert.That(slots.Length, Is.EqualTo(ObjectCatalog.SlotCount(entry.Family)));
            int budget = (int)m["budget"][(string)fn["size"]];
            JObject eras = (JObject)fn["eras"];
            Assert.That(eras.Properties().Select(p => p.Name), Is.EquivalentTo(Eras));
            foreach (JProperty era in eras.Properties())
            {
                Assert.That((int)era.Value["max_assembled"], Is.LessThanOrEqualTo(budget), $"{name}/{era.Name}");
                foreach (string slot in slots)
                    Assert.That(((JArray)era.Value["tris"][slot]).Count, Is.EqualTo(ObjectLooks.VariantsPerSlot), $"{name}/{era.Name}/{slot}");
            }
        }

        [TestCaseSource(nameof(Delivered))]
        public void Imported_fbx_has_every_slot_variant_mesh(string name)
        {
            JObject fn = (JObject)Manifest()["functions"][name];
            string[] slots = fn["slots"].Select(s => (string)s).ToArray();
            foreach (JProperty era in ((JObject)fn["eras"]).Properties())
            {
                string asset = $"{Root}/{(string)era.Value["file"]}";
                Mesh[] meshes = AssetDatabase.LoadAllAssetsAtPath(asset).OfType<Mesh>().ToArray();
                Assert.That(meshes.Length, Is.GreaterThan(0), $"{asset} not imported");
                var names = new HashSet<string>(meshes.Select(x => x.name));
                foreach (string slot in slots)
                {
                    for (int k = 0; k < ObjectLooks.VariantsPerSlot; k++)
                        Assert.That(names, Does.Contain($"{slot}_v{k}"), asset);
                }

                // COLOR_0 carries the cavity / edge / damage masks the runtime material reads.
                foreach (Mesh mesh in meshes) Assert.That(mesh.colors.Length, Is.EqualTo(mesh.vertexCount), $"{asset}/{mesh.name}");
            }
        }
    }
}
