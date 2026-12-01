using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.Core.Contracts;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Cosmimera.Bootstrap.Tests
{
    // REQ: docs/design/everyday-objects.md#美術路線 (step 3), ADR-0016 決定 3 — the runtime only assembles forge parts:
    // one base shape per slot from the FormEra kit, merged, coloured from the spec, inside the triangle budget.
    public sealed class ObjectMeshesTests
    {
        private static ObjectKitTable Kit()
        {
            var kit = AssetDatabase.LoadAssetAtPath<ObjectKitTable>(ObjectKitTableBuilder.TableAssetPath);
            Assert.That(kit, Is.Not.Null, "run COSMIMERA/Build Object Kit Table");
            return kit;
        }

        private static JObject Manifest() => JObject.Parse(File.ReadAllText(
            Path.Combine(Application.dataPath, "_Project/Art/Objects/object-kit.json")));

        private static IEnumerable<TestCaseData> Delivered()
        {
            string path = Path.Combine(Application.dataPath, "_Project/Art/Objects/object-kit.json");
            if (!File.Exists(path)) yield break;
            foreach (JProperty fn in ((JObject)JObject.Parse(File.ReadAllText(path))["functions"]).Properties())
                yield return new TestCaseData(fn.Name).SetName($"Assemble_{fn.Name}");
        }

        private static ObjectLookSpec SampleWithForm(ObjectFunction fn, ArchEra era, ArchMix mix, ulong start = 1)
        {
            for (ulong seed = start; seed < start + 4000; seed++)
            {
                ObjectLookSpec spec = ObjectLooks.Sample(fn, ArchRegion.Verdant, era, mix, seed);
                if (spec.FormEra == era && spec.Anachronism == Anachronism.None) return spec;
            }

            Assert.Fail($"no {fn}/{era} spec");
            return null;
        }

        [Test]
        public void Table_lists_every_manifest_slot_variant()
        {
            ObjectKitTable kit = Kit();
            foreach (JProperty fn in ((JObject)Manifest()["functions"]).Properties())
            {
                var function = (ObjectFunction)Enum.Parse(typeof(ObjectFunction), fn.Name);
                foreach (ArchEra era in Enum.GetValues(typeof(ArchEra)))
                    Assert.That(kit.Has(function, era), Is.True, $"{fn.Name}/{era}: rebuild the table after a forge delivery");
            }

            foreach (ObjectKitPart part in kit.Parts)
            {
                string label = $"{part.Function}/{part.Era}/{part.Region}/{part.Slot}/{part.Variant}";
                Assert.That(part.Materials.Count, Is.EqualTo(part.SubmeshCount), label);
            }
        }

        [TestCaseSource(nameof(Delivered))]
        public void Every_era_assembles_within_budget_at_life_size(string name)
        {
            ObjectKitTable kit = Kit();
            JObject manifest = Manifest();
            string size = (string)manifest["functions"][name]["size"];
            int budget = (int)manifest["budget"][size];
            // Field machines and vehicles (windpump, crane, airship) stand 3-5 m before the 1.25 size draw.
            float maxDiagonal = size == "machine" ? 9f : 6f;
            var function = (ObjectFunction)Enum.Parse(typeof(ObjectFunction), name);
            foreach (ArchEra era in Enum.GetValues(typeof(ArchEra)))
            {
                for (ulong seed = 1; seed <= 6; seed++)
                {
                    ObjectLookSpec spec = ObjectLooks.Sample(function, (ArchRegion)(seed % 6), era,
                        new ArchMix(ArchRegion.Lava, ArchEra.Steampunk, 0.4f, 0.5f, 0.5f), seed);
                    Assert.That(ObjectMeshes.TryBuild(spec, kit, out Mesh mesh), Is.True, $"{name}/{spec.FormEra}");
                    try
                    {
                        Assert.That(mesh.subMeshCount, Is.EqualTo(2));
                        int tris = (mesh.GetTriangles(0).Length + mesh.GetTriangles(1).Length) / 3;
                        // Budget is per unscaled kit; Size only scales, so the count is the kit's own.
                        Assert.That(tris, Is.InRange(1, budget), $"{name}/{spec.FormEra}");
                        Assert.That(mesh.bounds.size.magnitude, Is.InRange(0.05f, maxDiagonal), $"{name}/{spec.FormEra}: life size in metres");
                        Assert.That(mesh.colors.All(c => c.a == 1f), Is.True, "alpha 1 = no ToonScenery accent mask");
                    }
                    finally
                    {
                        Object.DestroyImmediate(mesh);
                    }
                }
            }
        }

        [Test]
        public void Same_spec_builds_identical_mesh()
        {
            ObjectKitTable kit = Kit();
            ObjectLookSpec spec = ObjectLooks.Sample(ObjectFunction.Barrel, ArchRegion.Ice, ArchEra.Mercantile,
                new ArchMix(ArchRegion.Crystal, ArchEra.Agrarian, 0.5f, 0.6f, 0.4f), 77);
            ObjectMeshes.TryBuild(spec, kit, out Mesh a);
            ObjectMeshes.TryBuild(spec, kit, out Mesh b);
            Assert.That(a.vertices, Is.EqualTo(b.vertices));
            Assert.That(a.colors, Is.EqualTo(b.colors));
            Assert.That(a.triangles, Is.EqualTo(b.triangles));
            Object.DestroyImmediate(a);
            Object.DestroyImmediate(b);
        }

        [Test]
        public void Kits_stand_up_in_unity_axes()
        {
            ObjectKitTable kit = Kit();
            ArchMix mix = ArchMix.Pure(ArchRegion.Verdant, ArchEra.Agrarian);
            ObjectMeshes.TryBuild(SampleWithForm(ObjectFunction.Hoe, ArchEra.Agrarian, mix), kit, out Mesh hoe);
            ObjectMeshes.TryBuild(SampleWithForm(ObjectFunction.Barrel, ArchEra.Agrarian, mix), kit, out Mesh barrel);
            // A hoe is a long vertical haft; a barrel stands on its ground point.
            Assert.That(hoe.bounds.size.y, Is.GreaterThan(Mathf.Max(hoe.bounds.size.x, hoe.bounds.size.z)));
            Assert.That(barrel.bounds.min.y, Is.InRange(-0.05f, 0.05f));
            Assert.That(barrel.bounds.size.y, Is.GreaterThan(0.2f));
            Object.DestroyImmediate(hoe);
            Object.DestroyImmediate(barrel);
        }

        [Test]
        public void Glow_parts_follow_spec_glow()
        {
            ObjectKitTable kit = Kit();
            ObjectLookSpec spec = SampleWithForm(ObjectFunction.Communicator, ArchEra.Future, ArchMix.Pure(ArchRegion.Storm, ArchEra.Future));
            Assert.That(spec.Glow, Is.GreaterThan(0.5f));
            ObjectMeshes.TryBuild(spec, kit, out Mesh mesh);
            int[] glow = mesh.GetTriangles(ObjectMeshes.GlowSubmesh);
            Assert.That(glow.Length, Is.GreaterThan(0), "a future communicator has a lit screen");
            Color[] colours = mesh.colors;
            float lit = glow.Max(i => colours[i].maxColorComponent);
            Assert.That(lit, Is.GreaterThan(0.5f));
            Object.DestroyImmediate(mesh);

            ObjectLookSpec plain = SampleWithForm(ObjectFunction.Barrel, ArchEra.Agrarian, ArchMix.Pure(ArchRegion.Storm, ArchEra.Agrarian));
            ObjectMeshes.TryBuild(plain, kit, out Mesh barrel);
            Assert.That(barrel.GetTriangles(ObjectMeshes.GlowSubmesh), Is.Empty, "an agrarian barrel has nothing lit");
            Object.DestroyImmediate(barrel);
        }

        [Test]
        public void Ruined_objects_darken_where_the_damage_mask_is_high()
        {
            ObjectKitTable kit = Kit();
            ObjectLookSpec fresh = SampleWithForm(ObjectFunction.Crate, ArchEra.Agrarian, new ArchMix(ArchRegion.Verdant, ArchEra.Agrarian, 0f, 0f, 0f));
            ObjectLookSpec ruin = SampleWithForm(ObjectFunction.Crate, ArchEra.Agrarian, new ArchMix(ArchRegion.Verdant, ArchEra.Agrarian, 0f, 0.8f, 0.9f));
            Assert.That(fresh.Damage, Is.Zero);
            Assert.That(ruin.Damage, Is.GreaterThan(0.5f));
            ObjectMeshes.TryBuild(fresh, kit, out Mesh a);
            ObjectMeshes.TryBuild(ruin, kit, out Mesh b);
            float Mean(Mesh m) => m.colors.Average(c => (c.r + c.g + c.b) / 3f);
            Assert.That(Mean(b), Is.LessThan(Mean(a)));
            Object.DestroyImmediate(a);
            Object.DestroyImmediate(b);
        }

        // REQ: everyday-objects.md#抽樣 (Q-A43) — past the threshold every slot takes its broken base shape and the
        // end slot may be gone entirely; the broken shapes stay inside the same budget.
        [Test]
        public void Broken_objects_use_the_broken_shapes_and_may_lose_their_end_slot()
        {
            ObjectKitTable kit = Kit();
            Assert.That(kit.HasDamaged(ObjectFunction.Barrel, ArchEra.Agrarian, null), Is.True, "rebuild the kit after the forge delivery");
            var ruin = new ArchMix(ArchRegion.Verdant, ArchEra.Agrarian, 0f, 0.6f, 0.9f);
            ObjectLookSpec whole = null, lost = null;
            for (ulong seed = 1; seed < 4000 && (whole == null || lost == null); seed++)
            {
                ObjectLookSpec s = ObjectLooks.Sample(ObjectFunction.Barrel, ArchRegion.Verdant, ArchEra.Agrarian, ruin, seed);
                if (!s.Damaged || s.FormEra != ArchEra.Agrarian || s.Anachronism != Anachronism.None) continue;
                if (s.MissingSlot < 0) whole ??= s;
                else lost ??= s;
            }

            Assert.That(whole, Is.Not.Null);
            Assert.That(lost, Is.Not.Null);
            int Tris(ObjectLookSpec s)
            {
                Assert.That(ObjectMeshes.TryBuild(s, kit, out Mesh m), Is.True);
                int t = (m.GetTriangles(ObjectMeshes.BodySubmesh).Length + m.GetTriangles(ObjectMeshes.GlowSubmesh).Length) / 3;
                Object.DestroyImmediate(m);
                return t;
            }

            int expected = 0;
            for (int slot = 0; slot < ObjectCatalog.SlotCount(ObjectFamily.Vessel); slot++)
            {
                Assert.That(kit.TryGetDamaged(ObjectFunction.Barrel, ArchEra.Agrarian, null, slot, out ObjectKitPart part), Is.True);
                Assert.That(part.Damaged, Is.True);
                for (int sub = 0; sub < part.SubmeshCount; sub++) expected += part.IndexCount(sub) / 3;
            }

            Assert.That(Tris(whole), Is.EqualTo(expected));
            Assert.That(Tris(lost), Is.LessThan(expected));
            Assert.That(expected, Is.LessThanOrEqualTo((int)Manifest()["budget"]["scene"]));
        }

        [Test]
        public void Missing_kit_is_reported_not_faked()
        {
            // Every catalogue function is delivered now, so an empty table stands in for a missing kit.
            ObjectKitTable kit = ScriptableObject.CreateInstance<ObjectKitTable>();
            try
            {
                ObjectLookSpec spec = ObjectLooks.Sample(ObjectFunction.Hoe, ArchRegion.Verdant, ArchEra.Agrarian,
                    ArchMix.Pure(ArchRegion.Verdant, ArchEra.Agrarian), 1);
                Assert.That(ObjectMeshes.TryBuild(spec, kit, out Mesh mesh), Is.False);
                Assert.That(mesh, Is.Null);
            }
            finally
            {
                Object.DestroyImmediate(kit);
            }
        }

        [Test]
        public void Retrofit_swaps_craft_materials_but_keeps_glow()
        {
            Assert.That(ObjectMeshes.KitMaterial("shell", ArchEra.Future, ArchEra.Agrarian), Is.EqualTo("wood"));
            Assert.That(ObjectMeshes.KitMaterial("rubber", ArchEra.Future, ArchEra.Primal), Is.EqualTo("hide"));
            Assert.That(ObjectMeshes.KitMaterial("brass", ArchEra.Steampunk, ArchEra.Steampunk), Is.EqualTo("brass"));
            Assert.That(ObjectMeshes.KitMaterial("glow_cyan", ArchEra.Future, ArchEra.Agrarian), Is.EqualTo("glow_cyan"));
            Assert.That(ObjectMeshes.KitMaterial("glass", ArchEra.Future, ArchEra.Agrarian), Is.EqualTo("glass"));
        }

        // REQ: everyday-objects.md#四星球形體 — a newer planet's Parts region takes its own form where delivered.
        [Test]
        public void Table_lists_every_regional_delivery()
        {
            ObjectKitTable kit = Kit();
            int regional = 0;
            foreach (JProperty fn in ((JObject)Manifest()["functions"]).Properties())
            {
                if (!(fn.Value["regions"] is JObject regions)) continue;
                var function = (ObjectFunction)Enum.Parse(typeof(ObjectFunction), fn.Name);
                foreach (JProperty region in regions.Properties())
                {
                    var r = (ArchRegion)Enum.Parse(typeof(ArchRegion), region.Name);
                    Assert.That((int)r, Is.GreaterThanOrEqualTo(ArchitectureMeshes.LookRegionCount), region.Name);
                    foreach (ArchEra era in Enum.GetValues(typeof(ArchEra)))
                        Assert.That(kit.Has(function, era, r), Is.True, $"{fn.Name}/{era}/{r}: rebuild the table after a forge delivery");
                    regional++;
                }
            }

            Assert.That(regional, Is.GreaterThan(0), "Q-A38 pilot delivers the four-planet forms");
        }

        [Test]
        public void Newer_planet_parts_assemble_from_their_own_form()
        {
            ObjectKitTable kit = Kit();
            foreach (ArchRegion region in new[] { ArchRegion.Ocean, ArchRegion.Gale, ArchRegion.Radiant, ArchRegion.Metropolis })
            {
                ObjectLookSpec spec = null;
                for (ulong seed = 1; seed < 4000 && spec == null; seed++)
                {
                    ObjectLookSpec s = ObjectLooks.Sample(ObjectFunction.Barrel, region, ArchEra.Agrarian, ArchMix.Pure(region, ArchEra.Agrarian), seed);
                    if (s.Parts.Region == region && s.Anachronism == Anachronism.None) spec = s;
                }

                Assert.That(spec, Is.Not.Null, $"no pure {region} barrel");
                Assert.That(ObjectMeshes.KitRegion(spec, kit), Is.EqualTo(region));
                Assert.That(ObjectMeshes.TryBuild(spec, kit, out Mesh mesh), Is.True);
                int expected = 0;
                for (int slot = 0; slot < spec.PartVariants.Count; slot++)
                {
                    Assert.That(kit.TryGet(spec.Function, spec.FormEra, region, slot, spec.PartVariants[slot], out ObjectKitPart part), Is.True);
                    expected += part.VertexCount;
                }

                Assert.That(mesh.vertexCount, Is.EqualTo(expected), $"{region}: vertices come from the regional parts");
                Object.DestroyImmediate(mesh);
            }

            ObjectLookSpec verdant = SampleWithForm(ObjectFunction.Barrel, ArchEra.Agrarian, ArchMix.Pure(ArchRegion.Verdant, ArchEra.Agrarian));
            Assert.That(ObjectMeshes.KitRegion(verdant, kit), Is.Null, "the six first regions share one form");
        }

        [Test]
        public void Regional_retrofit_swaps_through_the_region_craft()
        {
            Assert.That(ObjectMeshes.KitMaterial("bamboo", ArchEra.Primal, ArchEra.Agrarian, ArchRegion.Ocean), Is.EqualTo("teak"));
            Assert.That(ObjectMeshes.KitMaterial("clay", ArchEra.Future, ArchEra.Primal, ArchRegion.Gale), Is.EqualTo("gourd"));
            Assert.That(ObjectMeshes.KitMaterial("glow_green", ArchEra.Future, ArchEra.Primal, ArchRegion.Ocean), Is.EqualTo("glow_green"));
            Assert.That(ObjectMeshes.KitMaterial("shell", ArchEra.Future, ArchEra.Agrarian, null), Is.EqualTo("wood"));
            Assert.Throws<ContractException>(() => ObjectMeshes.KitMaterial("wood", ArchEra.Primal, ArchEra.Agrarian, ArchRegion.Verdant));
        }

        [Test]
        public void Contracts_reject_missing_inputs()
        {
            Assert.Throws<ContractException>(() => ObjectMeshes.KitMaterial(null, ArchEra.Future, ArchEra.Agrarian));
            Assert.Throws<ContractException>(() => ObjectMeshes.CreateMaterials(null));
            Assert.Throws<ContractException>(() => ObjectMeshes.TryBuild(null, Kit(), out _));
            Assert.Throws<ContractException>(() => Kit().TryGet(ObjectFunction.Hoe, ArchEra.Agrarian, 0, ObjectLooks.VariantsPerSlot, out _));
        }

        [Test]
        public void Shared_materials_are_body_then_glow()
        {
            Material[] m = ObjectMeshes.CreateMaterials(Shader.Find("Cosmimera/ToonScenery"));
            Assert.That(m.Length, Is.EqualTo(2));
            Assert.That(m[ObjectMeshes.BodySubmesh].GetFloat("_Glow"), Is.Zero);
            Assert.That(m[ObjectMeshes.GlowSubmesh].GetFloat("_Glow"), Is.EqualTo(ObjectMeshes.GlowMaterialStrength));
            Assert.That(m.All(x => x.enableInstancing), Is.True);
            foreach (Material x in m) Object.DestroyImmediate(x);
        }
    }
}
