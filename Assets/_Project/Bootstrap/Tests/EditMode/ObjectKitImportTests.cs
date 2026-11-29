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
                        Assert.That(names, Does.Contain($"{era.Name}_{slot}_v{k}"), asset);
                    Assert.That(names, Does.Contain($"{era.Name}_{slot}_dmg"), asset);
                }
            }
        }

        [Test]
        public void Manifest_matches_generator_budget_and_variant_count()
        {
            JObject m = Manifest();
            // 3: one file per (function, set) holding every era, with per-file geometry hashes (lighter delivery).
            Assert.That((int)m["generator_version"], Is.GreaterThanOrEqualTo(3));
            Assert.That(m["hashes"] is JObject h && h.Count > 0, Is.True, "hashes missing: rebuild with forge generator 3");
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
                {
                    Assert.That(((JArray)era.Value["tris"][slot]).Count, Is.EqualTo(ObjectLooks.VariantsPerSlot), $"{name}/{era.Name}/{slot}");
                    // Q-A43: the broken shape counts toward the same budget (max_assembled takes it into each slot's max).
                    Assert.That(era.Value["tris_dmg"]?[slot], Is.Not.Null, $"{name}/{era.Name}/{slot} broken shape");
                }
            }
        }

        // The kit FBX are a local, untracked import cache (.gitignore): a clone or CI without a forge build has none, and
        // the committed blobs are then the only geometry. Only the FBX-side checks are skipped.
        private static void RequireLocalFbx(string asset)
        {
            if (!File.Exists(asset)) Assert.Ignore($"{asset} absent: the kit FBX cache is local only; run forge tools/object-kit/build.py");
        }

        [TestCaseSource(nameof(Delivered))]
        public void Imported_fbx_has_every_slot_variant_mesh(string name)
        {
            JObject fn = (JObject)Manifest()["functions"][name];
            string[] slots = fn["slots"].Select(s => (string)s).ToArray();
            foreach (JProperty era in ((JObject)fn["eras"]).Properties())
            {
                string asset = $"{Root}/{(string)era.Value["file"]}";
                RequireLocalFbx(asset);
                Mesh[] meshes = AssetDatabase.LoadAllAssetsAtPath(asset).OfType<Mesh>().ToArray();
                Assert.That(meshes.Length, Is.GreaterThan(0), $"{asset} not imported");
                var names = new HashSet<string>(meshes.Select(x => x.name));
                foreach (string slot in slots)
                {
                    for (int k = 0; k < ObjectLooks.VariantsPerSlot; k++)
                        Assert.That(names, Does.Contain($"{era.Name}_{slot}_v{k}"), asset);
                    Assert.That(names, Does.Contain($"{era.Name}_{slot}_dmg"), asset);
                }

                // COLOR_0 carries the cavity / edge / damage masks the runtime material reads.
                foreach (Mesh mesh in meshes) Assert.That(mesh.colors.Length, Is.EqualTo(mesh.vertexCount), $"{asset}/{mesh.name}");
            }
        }

        // REQ: Q-A45 — the runtime reads geometry from the deflated set blobs instead of the FBX meshes; the art must not
        // change, so every blob array equals the imported mesh exactly (floats compared bit for bit).
        [TestCaseSource(nameof(Delivered))]
        public void Kit_blob_geometry_equals_the_imported_fbx(string name)
        {
            var function = (ObjectFunction)Enum.Parse(typeof(ObjectFunction), name);
            JObject fn = (JObject)Manifest()["functions"][name];
            string[] slots = fn["slots"].Select(s => (string)s).ToArray();
            ObjectKitTable kit = ObjectKitTable.Shared;
            Assert.That(kit, Is.Not.Null, "rebuild the object kit table");
            var files = new List<(ArchRegion? region, JProperty era)>();
            foreach (JProperty era in ((JObject)fn["eras"]).Properties()) files.Add((null, era));
            if (fn["regions"] is JObject regions)
            {
                foreach (JProperty region in regions.Properties())
                foreach (JProperty era in ((JObject)region.Value).Properties())
                    files.Add(((ArchRegion)Enum.Parse(typeof(ArchRegion), region.Name), era));
            }

            var pa = new List<Vector3>();
            var pb = new List<Vector3>();
            var ca = new List<Color>();
            var cb = new List<Color>();
            var ta = new List<int>();
            var tb = new List<int>();
            foreach ((ArchRegion? region, JProperty era) in files)
            {
                var archEra = (ArchEra)Enum.Parse(typeof(ArchEra), era.Name);
                string asset = $"{Root}/{(string)era.Value["file"]}";
                RequireLocalFbx(asset);
                Dictionary<string, Mesh> meshes = AssetDatabase.LoadAllAssetsAtPath(asset).OfType<Mesh>().ToDictionary(m => m.name);
                for (int s = 0; s < slots.Length; s++)
                {
                    for (int v = 0; v <= ObjectLooks.VariantsPerSlot; v++)
                    {
                        bool broken = v == ObjectLooks.VariantsPerSlot;
                        string meshName = broken ? $"{era.Name}_{slots[s]}_dmg" : $"{era.Name}_{slots[s]}_v{v}";
                        string label = $"{asset}/{meshName}";
                        ObjectKitPart part;
                        bool found = broken ? kit.TryGetDamaged(function, archEra, region, s, out part)
                            : kit.TryGet(function, archEra, region, s, v, out part);
                        Assert.That(found, Is.True, label);
                        Mesh mesh = meshes[meshName];
                        Assert.That(part.VertexCount, Is.EqualTo(mesh.vertexCount), label);
                        Assert.That(part.SubmeshCount, Is.EqualTo(mesh.subMeshCount), label);
                        mesh.GetVertices(pa);
                        part.GetVertices(pb);
                        AssertBits(pa, pb, label + " positions");
                        mesh.GetNormals(pa);
                        part.GetNormals(pb);
                        AssertBits(pa, pb, label + " normals");
                        mesh.GetColors(ca);
                        part.GetColors(cb);
                        Assert.That(cb.Count, Is.EqualTo(ca.Count), label + " colours");
                        for (int i = 0; i < ca.Count; i++)
                            Assert.That(cb[i].r == ca[i].r && cb[i].g == ca[i].g && cb[i].b == ca[i].b && cb[i].a == ca[i].a, Is.True, $"{label} colour {i}");
                        for (int sub = 0; sub < mesh.subMeshCount; sub++)
                        {
                            mesh.GetTriangles(ta, sub);
                            part.GetTriangles(tb, sub);
                            Assert.That(tb, Is.EqualTo(ta), $"{label} submesh {sub}");
                        }
                    }
                }
            }
        }

        private static void AssertBits(List<Vector3> expected, List<Vector3> actual, string label)
        {
            Assert.That(actual.Count, Is.EqualTo(expected.Count), label);
            for (int i = 0; i < expected.Count; i++)
                Assert.That(actual[i].x == expected[i].x && actual[i].y == expected[i].y && actual[i].z == expected[i].z, Is.True, $"{label} {i}");
        }
    }
}
