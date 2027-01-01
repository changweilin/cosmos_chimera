#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.Combat;
using Cosmimera.Crafting;
using Cosmimera.Creatures;
using Cosmimera.GameData;
using Cosmimera.Planet;
using Cosmimera.WorldGen;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Cosmimera.Bootstrap.Tests
{
    /// <summary>
    /// PlayMode runtime integration verification across all 7 Forge object tracks (AG-00 through AG-06)
    /// using the real imported AssetOverrideTable.asset and synced disk assets.
    /// </summary>
    public sealed class ForgeObjectsRuntimeIntegrationTests
    {
        private const string TablePath = "Assets/_Project/Bootstrap/Demo/AssetOverrideTable.asset";
        private const string CopyDir = "Assets/_Project/Data/Copy/";
        private const string ShaderDir = "Assets/_Project/Art/Shaders/";
        private const float PlanetRadius = 640f;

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

        private static T Load<T>(string path) where T : Object
        {
            T asset = AssetDatabase.LoadAssetAtPath<T>(path);
            Assert.That(asset, Is.Not.Null, $"Missing asset: {path}");
            return asset;
        }

        private static AssetOverrideTable LoadTable() => Load<AssetOverrideTable>(TablePath);

        private static DemoCopy LoadCopy() => new DemoCopy(
            "zh-TW",
            Load<TextAsset>(CopyDir + "strings.json").text,
            Load<TextAsset>(CopyDir + "names.json").text,
            Load<TextAsset>(CopyDir + "affixes.json").text,
            Load<TextAsset>(CopyDir + "region-themes.json").text,
            Load<TextAsset>(CopyDir + "quest-templates.json").text,
            Load<TextAsset>(CopyDir + "boss-epithets.json").text);

        private static bool IsFinite(Vector3 v) =>
            !float.IsNaN(v.x) && !float.IsInfinity(v.x) &&
            !float.IsNaN(v.y) && !float.IsInfinity(v.y) &&
            !float.IsNaN(v.z) && !float.IsInfinity(v.z);

        private static void AssertValidHierarchy(GameObject root, string label, out int totalVerts, out Bounds combined)
        {
            totalVerts = 0;
            combined = default;
            bool hasBounds = false;

            MeshFilter[] mfs = root.GetComponentsInChildren<MeshFilter>(true);
            for (int i = 0; i < mfs.Length; i++)
            {
                Mesh mesh = mfs[i].sharedMesh;
                Assert.That(mesh, Is.Not.Null, $"{label}: null MeshFilter.sharedMesh on {mfs[i].name}");
                Assert.That(mesh.vertexCount, Is.GreaterThan(0), $"{label}: zero vertices on {mfs[i].name}");
                totalVerts += mesh.vertexCount;
            }

            SkinnedMeshRenderer[] smrs = root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            for (int i = 0; i < smrs.Length; i++)
            {
                Mesh mesh = smrs[i].sharedMesh;
                Assert.That(mesh, Is.Not.Null, $"{label}: null SkinnedMeshRenderer.sharedMesh on {smrs[i].name}");
                Assert.That(mesh.vertexCount, Is.GreaterThan(0), $"{label}: zero vertices on skinned {smrs[i].name}");
                totalVerts += mesh.vertexCount;
            }

            Assert.That(totalVerts, Is.GreaterThan(0), $"{label}: hierarchy has zero total vertices");

            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            Assert.That(renderers.Length, Is.GreaterThan(0), $"{label}: no renderers found");
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                Assert.That(IsFinite(r.bounds.center) && IsFinite(r.bounds.size), Is.True,
                    $"{label}: non-finite bounds on {r.name}");
                if (!hasBounds)
                {
                    combined = r.bounds;
                    hasBounds = true;
                }
                else
                {
                    combined.Encapsulate(r.bounds);
                }

                Material[] mats = r.sharedMaterials;
                Assert.That(mats.Length, Is.GreaterThan(0), $"{label}: zero materials on {r.name}");
                for (int m = 0; m < mats.Length; m++)
                {
                    Material mat = mats[m];
                    Assert.That(mat, Is.Not.Null, $"{label}: null material slot {m} on {r.name}");
                    Assert.That(mat.shader, Is.Not.Null, $"{label}: null shader on {mat.name}");
                    Assert.That(mat.shader.name, Is.Not.EqualTo("Hidden/InternalErrorShader"),
                        $"{label}: error shader on {mat.name}");
                    Assert.That(mat.shader.isSupported, Is.True,
                        $"{label}: unsupported shader {mat.shader.name} on {mat.name}");
                }
            }

            Assert.That(hasBounds && combined.size.sqrMagnitude > 1e-6f, Is.True, $"{label}: degenerate bounds");
        }

        private static Bounds ComputeLocalBounds(Transform localFrame, GameObject target)
        {
            bool hasBounds = false;
            Bounds combined = default;
            MeshFilter[] mfs = target.GetComponentsInChildren<MeshFilter>(true);
            for (int i = 0; i < mfs.Length; i++)
            {
                Mesh mesh = mfs[i].sharedMesh;
                if (mesh == null) continue;
                Matrix4x4 m = localFrame.worldToLocalMatrix * mfs[i].transform.localToWorldMatrix;
                Bounds lb = mesh.bounds;
                Vector3 c = lb.center;
                Vector3 e = lb.extents;
                for (int sx = -1; sx <= 1; sx += 2)
                for (int sy = -1; sy <= 1; sy += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    Vector3 pt = m.MultiplyPoint3x4(c + new Vector3(e.x * sx, e.y * sy, e.z * sz));
                    if (!hasBounds) { combined = new Bounds(pt, Vector3.zero); hasBounds = true; }
                    else combined.Encapsulate(pt);
                }
            }
            return combined;
        }

        private static RunPlan MakePlan(PlanetConfig planet, ulong seed, string planetTypeId)
        {
            var db = Load<GameDatabase>("Assets/_Project/Data/GameDatabase.asset");
            var wild = db.All.OfType<CreatureDef>().Where(c => !c.LineId.StartsWith("starter_")).ToList();
            var type = db.All.OfType<PlanetTypeDef>().First(t => t.Id == planetTypeId);
            var vocab = new RunPlanVocabulary(new[] { "ruins", "forest" }, new[] { "affix_pack" }, new[] { "chain_a" });
            return RunPlanner.Generate(planet, seed, type, CreatureStage.Adult, wild, vocab, null);
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator All667AssetOverrides_HaveValidMeshesNonErrorShadersAndFiniteBounds()
        {
            AssetOverrideTable table = LoadTable();
            Assert.That(table.Entries.Count, Is.GreaterThanOrEqualTo(667));
            _stage = new GameObject("AllOverridesValidation");

            for (int i = 0; i < table.Entries.Count; i++)
            {
                AssetOverrideEntry e = table.Entries[i];
                string label = $"[{i}] {e.domain}/{e.key} (lod={e.lodLevel}, era={e.eraHint})";
                Assert.That(e.prefab, Is.Not.Null, $"{label}: null prefab");

                GameObject inst = Object.Instantiate(e.prefab, _stage.transform, false);
                AssertValidHierarchy(inst, label, out _, out _);
                Object.Destroy(inst);
            }

            yield return null;
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator RuntimeViews_InstantiateRealForgeAssetsAcrossAllTracksWithoutErrors()
        {
            AssetOverrideTable table = LoadTable();
            Shader toon = Shader.Find("Cosmimera/ToonOutlined");
            Shader scenery = Shader.Find("Cosmimera/ToonScenery");
            Assert.That(toon != null && scenery != null, Is.True);

            _stage = new GameObject("RuntimeViewsStage");
            var planet = new PlanetConfig(PlanetRadius, float3.zero);
            RunPlan plan = MakePlan(planet, 7UL, "verdant_planet");
            RunLayout layout = SettlementPlanner.Generate(planet, plan, null);

            // AG-00: LandmarkView with real AssetOverrideTable
            var lmGo = new GameObject("LandmarkView");
            lmGo.transform.SetParent(_stage.transform, false);
            LandmarkLayout lmLayout = LandmarkPlanner.Generate(planet, plan, layout, _ => true);
            LandmarkView lmView = lmGo.AddComponent<LandmarkView>();
            lmView.Configure(planet, lmLayout, _ => 0f, toon, scenery, "verdant_planet", 7UL, table);
            Assert.That(lmView.Landmarks.Count, Is.GreaterThan(0));
            int modularLmCount = 0;
            for (int i = 0; i < lmView.Landmarks.Count; i++)
            {
                GameObject r = lmView.Landmarks[i];
                if (r.transform.Find("Model/Part_Base") != null || r.transform.Find("Model/Hero_Core") != null)
                {
                    modularLmCount++;
                    AssertValidHierarchy(r, "AG-00 Landmark " + i, out _, out _);
                }
            }
            Assert.That(modularLmCount, Is.GreaterThan(0), "Expected at least one modular AG-00 landmark");

            // AG-01: FloraRocksModularKit preserves authored baseColorFactor when tinted with white
            var treeHost = new GameObject("AG01_Tree");
            treeHost.transform.SetParent(_stage.transform, false);
            bool treeOk = FloraRocksModularKit.TryAssembleTree(
                table, "flora_tree_broadleaf", AssetOverrideTable.AnyHint, AssetOverrideTable.AnyHint,
                new FloraRocksTintPalette(Color.white, Color.white, Color.white, Color.black, 0f),
                treeHost.transform, out GameObject treeGo, out GameObject treeLod1);
            Assert.That(treeOk && treeGo != null, Is.True, "AG-01 broadleaf tree failed to assemble");
            AssertValidHierarchy(treeGo, "AG-01 Broadleaf", out _, out _);
            var mpb = new MaterialPropertyBlock();
            Renderer[] treeRends = treeGo.GetComponentsInChildren<Renderer>(true);
            bool foundNonWhiteAuthoredColor = false;
            int baseColorFactorId = Shader.PropertyToID("baseColorFactor");
            foreach (Renderer tr in treeRends)
            {
                for (int s = 0; s < tr.sharedMaterials.Length; s++)
                {
                    Material mat = tr.sharedMaterials[s];
                    if (mat != null && mat.HasProperty(baseColorFactorId))
                    {
                        tr.GetPropertyBlock(mpb, s);
                        Color c = mpb.GetColor(baseColorFactorId);
                        Color authored = mat.GetColor(baseColorFactorId);
                        Assert.AreEqual(authored, c, "White palette must preserve the imported material factor");
                        if (authored != Color.white) foundNonWhiteAuthoredColor = true;
                    }
                }
            }
            Assert.That(foundNonWhiteAuthoredColor, Is.True,
                "AG-01 authored baseColorFactor was bleached to pure white!");
            if (treeLod1 != null) Object.Destroy(treeLod1);

            // AG-01: CropFieldView has no double CapsuleCollider on orchard plants
            ConstructorInfo cropCtor = typeof(RunCropField).GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic)[0];
            float3 up = new float3(0f, 1f, 0f);
            float3 fwd = new float3(0f, 0f, 1f);
            var fields = new List<RunCropField>
            {
                (RunCropField)cropCtor.Invoke(new object[] { 0, CropKind.Wheat, up, fwd, 6f }),
                (RunCropField)cropCtor.Invoke(new object[] { 1, CropKind.Rice, math.normalize(up + new float3(0.03f, 0f, 0f)), fwd, 6f }),
            };
            var cropGo = new GameObject("CropFieldView");
            cropGo.transform.SetParent(_stage.transform, false);
            CropFieldView cropView = cropGo.AddComponent<CropFieldView>();
            var cropTimer = System.Diagnostics.Stopwatch.StartNew();
            cropView.Configure(planet, fields, _ => 0f, scenery, table);
            cropTimer.Stop();
            Debug.Log($"AG01 crops plants={cropView.Plants.Count} ms={cropTimer.Elapsed.TotalMilliseconds:F3} " +
                $"renderers={cropGo.GetComponentsInChildren<Renderer>(true).Length} objects={cropGo.GetComponentsInChildren<Transform>(true).Length}");
            Assert.That(cropView.Plants.Count, Is.GreaterThan(0));
            for (int i = 0; i < cropView.Plants.Count; i++)
            {
                var group = cropView.Plants[i].GetComponentInChildren<LODGroup>();
                Assert.IsNotNull(group);
                Assert.AreEqual(2, group.GetLODs().Length);
                Assert.AreEqual(2, group.GetComponentsInChildren<Renderer>(true).Length);
                Assert.That(cropView.Plants[i].GetComponentsInChildren<CapsuleCollider>(true).Length, Is.LessThanOrEqualTo(1),
                    $"Crop plant {i} has duplicate CapsuleCollider");
            }

            // AG-02: SettlementView across multiple eras with real AssetOverrideTable
            var svGo = new GameObject("SettlementView");
            svGo.transform.SetParent(_stage.transform, false);
            SettlementView sv = svGo.AddComponent<SettlementView>();
            sv.Configure(planet, layout, _ => 0f, toon, scenery, "verdant_planet", 7UL, plan, assetOverrides: table);
            int modularBuildings = 0;
            for (int i = 0; i < sv.Buildings.Count; i++)
            {
                GameObject bGo = sv.Buildings[i];
                Transform modChild = null;
                for (int c = 0; c < bGo.transform.childCount; c++)
                {
                    if (bGo.transform.GetChild(c).name.StartsWith("ModularSettlement_", StringComparison.Ordinal))
                    {
                        modChild = bGo.transform.GetChild(c);
                        break;
                    }
                }
                if (modChild == null) continue;
                modularBuildings++;
                Assert.That(modChild.GetComponentsInChildren<Collider>(true).Length, Is.EqualTo(0),
                    $"AG-02 {modChild.name} must not carry extra colliders");
                AssertValidHierarchy(modChild.gameObject, "AG-02 " + modChild.name, out _, out _);
                Bounds bBounds = ComputeLocalBounds(bGo.transform, modChild.gameObject);
                BoxCollider box = bGo.GetComponent<BoxCollider>();
                Assert.That(box, Is.Not.Null);
                Assert.That(bBounds.size.y, Is.LessThanOrEqualTo(box.size.y * 1.15f + 0.1f),
                    $"AG-02 {modChild.name} local height {bBounds.size.y:F2} exceeds collider {box.size.y:F2}");
            }
            Assert.That(modularBuildings, Is.GreaterThan(0), "Expected AG-02 modular buildings to instantiate");

            // AG-03: CreatureGearAttachments assembles Sword, Dagger, Greatsword + all other slots
            var modelRoot = new GameObject("GearModelRoot");
            modelRoot.transform.SetParent(_stage.transform, false);
            var gearRoot = new GameObject("GearRoot");
            gearRoot.transform.SetParent(modelRoot.transform, false);
            var ownedMeshes = new List<Mesh>();
            var mix = new ArchMix(ArchRegion.Verdant, ArchEra.Mercantile, 0f, 0f, 0f);
            foreach (GearKind kind in new[] { GearKind.Sword, GearKind.Dagger, GearKind.Greatsword })
            {
                GearLookSpec spec = GearLooks.Sample(kind, GearContext.Combat, ArchRegion.Verdant, ArchEra.Mercantile, mix, 42UL);
                GameObject wGo = CreatureGearAttachments.Mount(modelRoot.transform, gearRoot.transform, spec, null,
                    Vector3.zero, Quaternion.identity, Vector3.one, null, ownedMeshes, table, EquipmentSlots.MainHand);
                Assert.That(wGo, Is.Not.Null);
                Assert.That(wGo.name, Is.EqualTo("Gear_" + EquipmentSlots.MainHand));
                Assert.That(wGo.transform.Find(kind + "_Grip"), Is.Not.Null, $"Expected AG-03 {kind}_Grip");
                Assert.That(wGo.transform.Find(kind + "_Grip/socket_guard/" + kind + "_Guard"), Is.Not.Null,
                    $"Expected AG-03 {kind}_Guard snapped to socket_guard");
                Assert.That(wGo.GetComponentsInChildren<Collider>(true).Length, Is.EqualTo(0));
                AssertValidHierarchy(wGo, "AG-03 " + kind, out _, out _);
                Object.Destroy(wGo);
            }
            Assert.That(ownedMeshes.Count, Is.EqualTo(0), "AG-03 modular weapons should not allocate procedural meshes");

            // AG-04: FieldSpecimenView resolves all 6 vehicle FieldForms via VehicleModularKit
            FieldForm[] vehForms = { FieldForm.Wagon, FieldForm.Sled, FieldForm.MineCart, FieldForm.SteamCar, FieldForm.Skiff, FieldForm.Balloon };
            ConstructorInfo fsCtor = typeof(FieldSpecimen).GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic)[0];
            var culture = ArchitectureMeshes.PlanetStyleFor("verdant_planet", 7UL);
            var vehMix = new ArchMix(culture.Tradition, culture.Era, 0f, 0f, 0f);
            var specimens = new List<FieldSpecimen>(vehForms.Length);
            for (int i = 0; i < vehForms.Length; i++)
            {
                float3 p0 = math.normalize(new float3(i * 0.01f, 1f, 0f));
                float3 p1 = math.normalize(new float3(i * 0.01f, 1f, 0.02f));
                specimens.Add((FieldSpecimen)fsCtor.Invoke(new object[]
                {
                    vehForms[i], culture, vehMix, i * 100, 100, 0, 0, culture.Era,
                    planet, new[] { p0, p1 }, new[] { 0f, 0f }, 12f, 0, false
                }));
            }
            var fvGo = new GameObject("FieldSpecimenView");
            fvGo.transform.SetParent(_stage.transform, false);
            FieldSpecimenView fv = fvGo.AddComponent<FieldSpecimenView>();
            fv.Configure(specimens, scenery, ObjectKitTable.Shared, table, "verdant_planet", "Steampunk");
            for (int i = 0; i < vehForms.Length; i++)
            {
                GameObject r = fv.Root(i);
                Transform modVeh = r.transform.Find("ModularVehicle_" + vehForms[i]);
                Assert.That(modVeh, Is.Not.Null, $"AG-04 missing ModularVehicle_{vehForms[i]}");
                Assert.That(modVeh.GetComponentsInChildren<Collider>(true).Length, Is.EqualTo(0));
                AssertValidHierarchy(modVeh.gameObject, "AG-04 " + vehForms[i], out _, out _);
                Bounds vb = ComputeLocalBounds(r.transform, modVeh.gameObject);
                Assert.That(vb.size.y, Is.InRange(0.2f, 10f), $"AG-04 {vehForms[i]} unexpected local height {vb.size.y}");
                if (specimens[i].Solid)
                {
                    Assert.That(r.GetComponent<BoxCollider>(), Is.Not.Null, $"AG-04 solid {vehForms[i]} missing BoxCollider");
                }
            }

            // AG-05: SettlementPropView normalizes modular props to placed[i].HeightM
            RunPopulace populace = PopulacePlanner.Generate(planet, plan, layout, default, null);
            ObjectKitTable kit = ObjectKitTable.Shared;
            RunProps runProps = PropPlanner.Generate(planet, layout, populace, 7UL,
                (site, stance) => SettlementProps.Stocked(site, stance, kit), null);
            List<SettlementProps.Placed> placed = SettlementProps.Fill(runProps, layout, plan, "verdant_planet", 7UL, kit);
            var pvGo = new GameObject("SettlementPropView");
            pvGo.transform.SetParent(_stage.transform, false);
            SettlementPropView pv = pvGo.AddComponent<SettlementPropView>();
            pv.Configure(planet, placed, _ => 0f, kit, scenery, table, "Verdant", "Medieval");
            int modularProps = 0;
            for (int i = 0; i < placed.Count; i++)
            {
                GameObject pr = pv.Root(i);
                Transform mp = null;
                for (int c = 0; c < pr.transform.childCount; c++)
                {
                    if (pr.transform.GetChild(c).name.StartsWith("ModularProp_", StringComparison.Ordinal))
                    {
                        mp = pr.transform.GetChild(c);
                        break;
                    }
                }
                if (mp == null) continue;
                modularProps++;
                Assert.That(mp.GetComponentsInChildren<Collider>(true).Length, Is.EqualTo(0));
                AssertValidHierarchy(mp.gameObject, "AG-05 " + mp.name, out _, out _);
                Bounds pb = ComputeLocalBounds(pr.transform, mp.gameObject);
                Assert.That(pb.size.y, Is.EqualTo(placed[i].HeightM).Within(Mathf.Max(0.08f, placed[i].HeightM * 0.15f)),
                    $"AG-05 {mp.name} local height {pb.size.y:F3} != target {placed[i].HeightM:F3}");
            }
            Assert.That(modularProps, Is.GreaterThan(0), "Expected AG-05 modular props to instantiate");

            yield return null;
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator SyncedNonTableAssets_LoadWithValidMeshesShadersAndClips()
        {
            _stage = new GameObject("NonTableAssetsStage");

            // AG-06 background_lite3: sample 1 .gltf from every planet folder (10/10)
            string[] planetFolders = { "verdant", "gale", "ice_crystal", "lava", "metal", "mineral", "ocean", "radiant", "storm", "twilight" };
            foreach (string pf in planetFolders)
            {
                string dir = $"Assets/_Project/Art/Creatures/background_lite3/modules/{pf}";
                Assert.That(Directory.Exists(dir), Is.True, $"Missing AG-06 folder: {dir}");
                string first = Directory.GetFiles(dir, "*_LOD0.gltf", SearchOption.TopDirectoryOnly)
                    .OrderBy(p => p, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
                Assert.That(first, Is.Not.Null, $"No LOD0.gltf in {dir}");
                string assetPath = first.Replace('\\', '/');
                GameObject prefab = Load<GameObject>(assetPath);
                GameObject inst = Object.Instantiate(prefab, _stage.transform, false);
                AssertValidHierarchy(inst, "AG-06 " + pf, out _, out _);
                Object.Destroy(inst);

                Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(assetPath);
                int clipCount = subAssets.OfType<AnimationClip>().Count(c => c.length > 0f);
                Assert.That(clipCount, Is.GreaterThan(0), $"AG-06 {assetPath}: expected valid AnimationClips");
            }

            // AG-06 NPCs (json specs / .bytes meshes) & static archetypes (.glb)
            string npcModDir = "Assets/_Project/Art/NPC/npc_modular_v18";
            Assert.That(Directory.Exists(npcModDir), Is.True, npcModDir);
            Assert.That(Directory.GetFiles(npcModDir, "*.json", SearchOption.AllDirectories).Length, Is.GreaterThan(0),
                $"No JSON recipe files in {npcModDir}");

            string npcUnityDir = "Assets/_Project/Art/NPC/npc_unity_30_v18";
            Assert.That(Directory.Exists(npcUnityDir), Is.True, npcUnityDir);
            string[] npcBytes = Directory.GetFiles(npcUnityDir, "*.bytes", SearchOption.AllDirectories);
            Assert.That(npcBytes.Length, Is.EqualTo(30), $"Expected 30 NPC .bytes meshes in {npcUnityDir}");
            foreach (string bf in npcBytes)
            {
                Assert.That(new FileInfo(bf).Length, Is.GreaterThan(0), $"Empty NPC .bytes file: {bf}");
            }

            string archDir = "Assets/_Project/Art/WorldProps/npc_archetypes";
            Assert.That(Directory.Exists(archDir), Is.True, archDir);
            string[] archSamples = Directory.GetFiles(archDir, "*.glb", SearchOption.AllDirectories)
                .OrderBy(p => p, StringComparer.OrdinalIgnoreCase).Take(3).ToArray();
            Assert.That(archSamples.Length, Is.GreaterThan(0), $"No GLBs in {archDir}");
            foreach (string s in archSamples)
            {
                GameObject inst = Object.Instantiate(Load<GameObject>(s.Replace('\\', '/')), _stage.transform, false);
                AssertValidHierarchy(inst, "AG-06 " + Path.GetFileName(s), out _, out _);
                Object.Destroy(inst);
            }

            // AG-05 Harvest aurora_runtime & Tier0 props
            foreach (string dir in new[]
            {
                "Assets/_Project/Art/WorldProps/crops/aurora_runtime/LOD0",
                "Assets/_Project/Art/WorldProps/props_furniture/Tier0",
            })
            {
                Assert.That(Directory.Exists(dir), Is.True, dir);
                string[] samples = Directory.GetFiles(dir, "*.glb", SearchOption.AllDirectories)
                    .OrderBy(p => p, StringComparer.OrdinalIgnoreCase).Take(3).ToArray();
                Assert.That(samples.Length, Is.GreaterThan(0), $"No GLBs in {dir}");
                foreach (string s in samples)
                {
                    GameObject inst = Object.Instantiate(Load<GameObject>(s.Replace('\\', '/')), _stage.transform, false);
                    AssertValidHierarchy(inst, "AG-05 " + Path.GetFileName(s), out _, out _);
                    Object.Destroy(inst);
                }
            }

            // AG-03 Gear_Modular_v17 release sample (Meshopt)
            string gearRelDir = "Assets/_Project/Art/WorldProps/gear/Gear_Modular_v17/release";
            Assert.That(Directory.Exists(gearRelDir), Is.True, gearRelDir);
            string[] gearSamples = Directory.GetFiles(gearRelDir, "*.glb", SearchOption.AllDirectories)
                .OrderBy(p => p, StringComparer.OrdinalIgnoreCase).Take(4).ToArray();
            Assert.That(gearSamples.Length, Is.GreaterThan(0), $"No GLBs in {gearRelDir}");
            foreach (string s in gearSamples)
            {
                GameObject inst = Object.Instantiate(Load<GameObject>(s.Replace('\\', '/')), _stage.transform, false);
                AssertValidHierarchy(inst, "AG-03 " + Path.GetFileName(s), out _, out _);
                Object.Destroy(inst);
            }

            yield return null;
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator LiveRunSession_BootsWithRealAssetOverrideTableAndZeroExceptions()
        {
            var errors = new List<string>();
            void OnLog(string condition, string stackTrace, LogType type)
            {
                if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                {
                    errors.Add($"[{type}] {condition}");
                }
            }

            Application.logMessageReceived += OnLog;
            try
            {
                var db = Load<GameDatabase>("Assets/_Project/Data/GameDatabase.asset");
                string balanceJson = Load<TextAsset>(CopyDir + "balance.json").text;
                CombatBalance balance = CombatBalance.FromJson(balanceJson);
                Progression progression = Progression.FromJson(balanceJson);
                var wild = db.All.OfType<CreatureDef>().Where(c => !c.LineId.StartsWith("starter_")).ToList();
                var party = db.All.OfType<CreatureDef>().Where(c => c.LineId.StartsWith("starter_") && c.Stage == CreatureStage.Adult).ToList();
                var type = db.All.OfType<PlanetTypeDef>().First(t => t.Id == "verdant_planet");

                var sessionGo = new GameObject("LiveRunSessionVerify");
                _owned.Add(sessionGo);
                RunSession session = sessionGo.AddComponent<RunSession>();
                session.Configure(
                    LoadCopy(),
                    balance,
                    Load<InputActionAsset>("Assets/_Project/Settings/Input/InputSystem_Actions.inputactions"),
                    Load<Material>("Assets/_Project/Bootstrap/SandboxTerrain.mat"),
                    new RunSetup
                    {
                        PlanetType = type,
                        Seed = 42UL,
                        Radius = PlanetRadius,
                        BossStage = CreatureStage.Adolescent,
                        Party = party,
                        Landforms = true,
                        PartyIds = Enumerable.Range(1, party.Count).ToList(),
                        PartyExp = Enumerable.Repeat(progression.XpThreshold(40), party.Count).ToList(),
                        Progression = progression,
                        Materials = MaterialDrops.FromJson(balanceJson),
                        AssetOverrides = LoadTable(),
                    },
                    wild,
                    _ => { },
                    Load<Shader>(ShaderDir + "ToonTerrain.shader"),
                    Load<Shader>(ShaderDir + "ToonOutlined.shader"),
                    null,
                    new SceneryShaders(
                        Load<Shader>(ShaderDir + "ToonSky.shader"),
                        Load<Shader>(ShaderDir + "ToonGrass.shader"),
                        Load<Shader>(ShaderDir + "ToonWater.shader"),
                        Load<Shader>(ShaderDir + "ToonScenery.shader")));

                for (int f = 0; f < 5; f++) yield return null;
                if (Environment.GetEnvironmentVariable("COSMIMERA_CAPTURE_AG01") == "1")
                {
                    string output = Ag01GraphicsTests.Output;
                    Directory.CreateDirectory(output);
                    for (int frame = 0; frame < 100; frame++) yield return null;
                    var camera = session.StormCameraForTests;
                    var target = new RenderTexture(1280, 720, 24);
                    var previousTarget = camera.targetTexture;
                    var frameTimes = new List<double>();
                    try
                    {
                        camera.targetTexture = target;
                        for (int frame = 0; frame < 100; frame++)
                        {
                            double start = Time.realtimeSinceStartupAsDouble;
                            yield return null;
                            if (frame >= 20) frameTimes.Add((Time.realtimeSinceStartupAsDouble - start) * 1000);
                        }
                        frameTimes.Sort();
                        Debug.Log($"AG01 live frame p50={frameTimes[40]:F3} p95={frameTimes[75]:F3} ms " +
                            $"draws={UnityStats.drawCalls} batches={UnityStats.batches} setPass={UnityStats.setPassCalls} tris={UnityStats.triangles}");
                    }
                    finally
                    {
                        camera.targetTexture = previousTarget;
                        Object.Destroy(target);
                    }
                    var groups = session.ScatterFieldForTests.GetComponentsInChildren<LODGroup>()
                        .Where(g => g.name.StartsWith("Modular", StringComparison.Ordinal) &&
                            g.GetLODs()[0].renderers[0].sharedMaterial.HasProperty("_ModularPart"))
                        .OrderBy(g => Vector3.Distance(g.transform.position, session.PlayerPositionForTests)).ToArray();
                    Debug.Log($"AG01 live scatter groups {groups.Length}");
                    Assert.IsNotEmpty(groups);
                    foreach (var tree in groups.Where(g => g.name.StartsWith("ModularTree", StringComparison.Ordinal)))
                        Assert.Greater(session.SurfaceHeightForTests(tree.transform.parent.up), PlanetLook.SeaLevelM);
                    ScatterFieldTests.Shoot(camera, output + "landing.png");
                    session.SuspendCameraForTests();
                    foreach (var group in groups.GroupBy(g => g.name).Select(g => g.OrderByDescending(t => session.AltitudeForTests(t.transform.position)).First()))
                    {
                        var model = group.transform;
                        var centre = model.TransformPoint(group.localReferencePoint);
                        var size = group.size * model.lossyScale.y;
                        var up = model.parent.up;
                        var toward = Vector3.ProjectOnPlane((Vector3)session.PlayerPositionForTests - centre, up).normalized;
                        var eye = centre + (toward * 1.85f + up * 0.52f) * size;
                        var dir = session.DirectionForTests(eye);
                        float raise = Mathf.Max(0, session.SurfaceHeightForTests(dir)) + 1.5f - session.AltitudeForTests(eye);
                        if (raise > 0) eye += (Vector3)dir * raise;
                        Debug.Log($"AG01 live {group.name} ground={session.SurfaceHeightForTests(up)} altitude={session.AltitudeForTests(model.position)}");
                        session.CapturePoseForTests(output + group.name + ".png", eye, centre, up);
                    }
                }

                Assert.That(session.SettlementViewForTests, Is.Not.Null);
                Assert.That(session.LandmarkViewForTests, Is.Not.Null);
                Assert.That(session.ScatterFieldForTests, Is.Not.Null);
                Assert.That(session.PopulaceViewForTests, Is.Not.Null);
                Assert.That(errors, Is.Empty, "Unexpected runtime errors:\n" + string.Join("\n", errors));
            }
            finally
            {
                Application.logMessageReceived -= OnLog;
            }
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator Capture_forge_objects_live_verification_when_requested()
        {
            if (Environment.GetEnvironmentVariable("COSMIMERA_CAPTURE") != "1")
            {
                Assert.Ignore("visual proof only: set COSMIMERA_CAPTURE=1 and run without -nographics");
            }

            AssetOverrideTable table = LoadTable();
            string outDir = Path.Combine(Application.dataPath, "..", "Logs", "forge_objects_verify");
            Directory.CreateDirectory(outDir);

            var prevAmbient = RenderSettings.ambientLight;
            var prevAmbientMode = RenderSettings.ambientMode;
            var prevFog = RenderSettings.fog;
            try
            {
                // 01: AG-00 4.2 Core landmarks
                Shader toonShader = Shader.Find("Cosmimera/ToonOutlined");
                Shader sceneryShader = Shader.Find("Cosmimera/ToonScenery");
                yield return CaptureLineup(outDir, "01_ag00_landmarks_4_2.png", 12f, 52f, stage =>
                {
                    string[] keys = { "Stargate", "Observatory", "Spire", "Obelisk" };
                    for (int i = 0; i < keys.Length; i++)
                    {
                        var slot = new GameObject("LM_" + keys[i]);
                        slot.transform.SetParent(stage.transform, false);
                        slot.transform.localPosition = new Vector3((i - 1.5f) * 14f, 0f, 0f);
                        var spec = new LandmarkSpec(i == 0 ? LandmarkKind.DungeonGate : LandmarkKind.Tower, i,
                            ArchRegion.Metropolis, ArchEra.Future, 0.2f, 6f, 12f, (ulong)(100 + i));
                        LandmarkModularKit.TryAssemble(table, keys[i], spec, true, 0f, (ulong)(100 + i), 12f, 60f,
                            toonShader, sceneryShader, slot.transform, new List<Renderer>(), new List<Mesh>(),
                            new List<Material>(), out _, out _, WorldEra.AetherSteam);
                    }
                });

                // 02: AG-01 modular trees + rocks (confirm non-bleached bark & foliage!)
                yield return CaptureLineup(outDir, "02_ag01_flora_rocks.png", 6f, 12f, stage =>
                {
                    var pal = new FloraRocksTintPalette(Color.white, Color.white, Color.white, Color.black, 0f);
                    string[] trees = { "flora_tree_broadleaf", "flora_tree_pine", "flora_tree_willow" };
                    for (int i = 0; i < trees.Length; i++)
                    {
                        var slot = new GameObject(trees[i]);
                        slot.transform.SetParent(stage.transform, false);
                        slot.transform.localPosition = new Vector3((i - 2.5f) * 5.5f, 0f, 0f);
                        FloraRocksModularKit.TryAssembleTree(table, trees[i], AssetOverrideTable.AnyHint, AssetOverrideTable.AnyHint,
                            pal, slot.transform, out _, out GameObject lod1);
                        if (lod1 != null) Object.Destroy(lod1);
                    }
                    string[] rocks = { "rock_boulder", "rock_columns", "rock_tor" };
                    for (int i = 0; i < rocks.Length; i++)
                    {
                        var slot = new GameObject(rocks[i]);
                        slot.transform.SetParent(stage.transform, false);
                        slot.transform.localPosition = new Vector3((i + 0.5f) * 5.5f, 0f, 0f);
                        FloraRocksModularKit.TryAssembleRockOrLandform(table, rocks[i], AssetOverrideTable.AnyHint, AssetOverrideTable.AnyHint,
                            pal, slot.transform, out _, out GameObject lod1);
                        if (lod1 != null) Object.Destroy(lod1);
                    }
                });

                // 03: AG-02 Meshopt settlements across eras
                yield return CaptureLineup(outDir, "03_ag02_settlements_eras.png", 6f, 38f, stage =>
                {
                    string[] eras = { "Primal", "Medieval", "Steampunk", "Future", "Wasteland" };
                    var pal = new SettlementTintPalette(Color.white, Color.white, Color.white, Color.white, 0f);
                    for (int i = 0; i < eras.Length; i++)
                    {
                        var slot = new GameObject("GuildHall_" + eras[i]);
                        slot.transform.SetParent(stage.transform, false);
                        slot.transform.localPosition = new Vector3((i - 2f) * 9f, 0f, 0f);
                        SettlementModularKit.TryAssembleBuilding(table, "GuildHall", AssetOverrideTable.AnyHint, eras[i],
                            pal, slot.transform, out _, out GameObject lod1, targetHeightM: 6f, maxFootprintRadiusM: 4f);
                        if (lod1 != null) Object.Destroy(lod1);
                    }
                });

                // 04: AG-03 Meshopt assembled Sword/Dagger/Greatsword + 2 tools
                yield return CaptureLineup(outDir, "04_ag03_gear_modular.png", 1.8f, 3.6f, stage =>
                {
                    var pal = new GearTintPalette(Color.white, Color.white, Color.white, Color.white, Color.white, 0f);
                    string[] kinds = { "Dagger", "Sword", "Greatsword" };
                    for (int i = 0; i < kinds.Length; i++)
                    {
                        var slot = new GameObject("Weapon_" + kinds[i]);
                        slot.transform.SetParent(stage.transform, false);
                        slot.transform.localPosition = new Vector3((i - 1.5f) * 1.4f, 0.4f, 0f);
                        GearModularKit.TryAssembleHeldGear(table, kinds[i], kinds[i], false,
                            AssetOverrideTable.AnyHint, AssetOverrideTable.AnyHint, pal, slot.transform, out _, out GameObject lod1);
                        if (lod1 != null) Object.Destroy(lod1);
                    }
                    string[] tools = { "tryon_tool_iceaxe_t3", "tryon_tool_lantern" };
                    for (int i = 0; i < tools.Length; i++)
                    {
                        if (table.TryResolve(AssetDomain.Gear, tools[i], AssetOverrideTable.AnyHint, AssetOverrideTable.AnyHint, 0, out AssetOverrideEntry ov))
                        {
                            var slot = new GameObject("Tool_" + tools[i]);
                            slot.transform.SetParent(stage.transform, false);
                            slot.transform.localPosition = new Vector3((1.5f + i) * 1.4f, 0.4f, 0f);
                            AssetOverrideTable.InstantiateVisual(ov, slot.transform, "Tool", 1.0f);
                        }
                    }
                });

                // 05: AG-04 Meshopt vehicles (all 6 FieldForms)
                yield return CaptureLineup(outDir, "05_ag04_vehicles_meshopt.png", 2.0f, 24f, stage =>
                {
                    string[] keys = { "Wagon", "Sled", "MineCart", "SteamCar", "Skiff", "Balloon" };
                    var livery = new VehicleLiverySpec(Color.white, Color.clear);
                    for (int i = 0; i < keys.Length; i++)
                    {
                        var slot = new GameObject("Veh_" + keys[i]);
                        slot.transform.SetParent(stage.transform, false);
                        slot.transform.localPosition = new Vector3((i - 2.5f) * 4.5f, 0f, 0f);
                        VehicleModularKit.TryAssembleVehicle(table, keys[i], VehicleSourceAxis.PlusXForwardYUp,
                            AssetOverrideTable.AnyHint, AssetOverrideTable.AnyHint, 0f, 0.5f, livery, slot.transform,
                            out _, out GameObject lod1);
                        if (lod1 != null) Object.Destroy(lod1);
                    }
                });

                // 06: AG-05 scaled props next to 1m reference cube + Harvest sample
                yield return CaptureLineup(outDir, "06_ag05_props_scaled.png", 1.2f, 11.5f, stage =>
                {
                    // 1m reference cube at far left
                    GameObject refCube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    refCube.transform.SetParent(stage.transform, false);
                    refCube.transform.localPosition = new Vector3(-4.5f, 0.5f, 0f);
                    Material refMat = PlanetLook.SceneryMaterial(sceneryShader, new Color(0.85f, 0.35f, 0.25f), Color.white, 0f, 0f, 0f, 0f);
                    refCube.GetComponent<Renderer>().sharedMaterial = refMat;
                    _owned.Add(refMat);

                    (string key, float h)[] props = { ("props.Book", 0.30f), ("props.Table", 0.85f), ("props.Barrel", 0.95f), ("props.Lantern", 0.45f), ("props.Forge", 1.35f) };
                    var pal = new PropTintPalette(Color.white, Color.white, Color.yellow, 0f);
                    for (int i = 0; i < props.Length; i++)
                    {
                        var slot = new GameObject(props[i].key);
                        slot.transform.SetParent(stage.transform, false);
                        slot.transform.localPosition = new Vector3(-2.5f + i * 1.6f, 0f, 0f);
                        PropModularKit.TryAssembleProp(table, props[i].key, "Furniture", "Table",
                            AssetOverrideTable.AnyHint, AssetOverrideTable.AnyHint, props[i].h, 0f, false, pal,
                            slot.transform, out _, out GameObject lod1);
                        if (lod1 != null) Object.Destroy(lod1);
                    }

                    string[] harvests = Directory.GetFiles("Assets/_Project/Art/WorldProps/crops/aurora_runtime/LOD0", "*.glb")
                        .OrderBy(p => p, StringComparer.OrdinalIgnoreCase).Take(2).ToArray();
                    for (int i = 0; i < harvests.Length; i++)
                    {
                        GameObject go = Object.Instantiate(Load<GameObject>(harvests[i].Replace('\\', '/')), stage.transform, false);
                        go.transform.localPosition = new Vector3(5.8f + i * 1.5f, 0f, 0f);
                    }
                });

                // 07: AG-06 background_lite3 creatures + npc_archetypes
                yield return CaptureLineup(outDir, "07_ag06_background_creatures_npcs.png", 1.8f, 18f, stage =>
                {
                    string[] planets = { "verdant", "ice_crystal", "lava", "ocean", "twilight" };
                    for (int i = 0; i < planets.Length; i++)
                    {
                        string gltf = Directory.GetFiles($"Assets/_Project/Art/Creatures/background_lite3/modules/{planets[i]}", "*_LOD0.gltf")
                            .OrderBy(p => p, StringComparer.OrdinalIgnoreCase).First();
                        GameObject go = Object.Instantiate(Load<GameObject>(gltf.Replace('\\', '/')), stage.transform, false);
                        go.transform.localPosition = new Vector3((i - 3f) * 3.0f, 0f, 0f);
                        go.transform.localRotation = Quaternion.Euler(0f, 200f, 0f);
                    }
                    string[] archGlbs = Directory.GetFiles("Assets/_Project/Art/WorldProps/npc_archetypes", "*satchel.glb", SearchOption.AllDirectories)
                        .Concat(Directory.GetFiles("Assets/_Project/Art/WorldProps/npc_archetypes", "*platter.glb", SearchOption.AllDirectories))
                        .OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToArray();
                    for (int i = 0; i < archGlbs.Length; i++)
                    {
                        GameObject prop = Object.Instantiate(Load<GameObject>(archGlbs[i].Replace('\\', '/')), stage.transform, false);
                        prop.transform.localPosition = new Vector3(6.2f + i * 2.0f, 0f, 0f);
                        prop.transform.localRotation = Quaternion.Euler(0f, 200f, 0f);
                    }
                });
            }
            finally
            {
                RenderSettings.ambientLight = prevAmbient;
                RenderSettings.ambientMode = prevAmbientMode;
                RenderSettings.fog = prevFog;
            }
        }

        private IEnumerator CaptureLineup(string outDir, string fileName, float lookAtYFactor, float dist, Action<GameObject> populate)
        {
            if (_stage != null) Object.DestroyImmediate(_stage);
            _stage = new GameObject("Capture_" + fileName);

            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.transform.SetParent(_stage.transform, false);
            ground.transform.localScale = Vector3.one * 20f;
            var gMat = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard")) { color = new Color(0.62f, 0.67f, 0.72f) };
            _owned.Add(gMat);
            ground.GetComponent<Renderer>().sharedMaterial = gMat;

            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.transform.SetParent(_stage.transform, false);
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;
            sun.intensity = 1.4f;
            sun.color = new Color(1f, 0.96f, 0.90f);
            sun.transform.rotation = Quaternion.Euler(40f, -35f, 0f);

            var fill = new GameObject("Fill").AddComponent<Light>();
            fill.transform.SetParent(_stage.transform, false);
            fill.type = LightType.Directional;
            fill.shadows = LightShadows.None;
            fill.intensity = 0.55f;
            fill.color = new Color(0.76f, 0.86f, 1f);
            fill.transform.rotation = Quaternion.Euler(20f, 145f, 0f);

            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.68f, 0.74f, 0.82f) * 0.70f;
            RenderSettings.fog = false;

            populate(_stage);

            var cam = new GameObject("Cam").AddComponent<Camera>();
            cam.transform.SetParent(_stage.transform, false);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.58f, 0.72f, 0.86f);
            cam.fieldOfView = 38f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 500f;
            cam.transform.position = new Vector3(0f, lookAtYFactor * 0.65f + dist * 0.32f, -dist * 1.15f);
            cam.transform.LookAt(new Vector3(0f, lookAtYFactor * 0.35f, 0f));

            yield return null;
            yield return null;

            string fullPath = Path.Combine(outDir, fileName);
            ScatterFieldTests.Shoot(cam, fullPath);
            Assert.That(File.Exists(fullPath) && new FileInfo(fullPath).Length > 2048, Is.True, $"Empty capture: {fullPath}");
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator Capture_ag01_harmony_multi_planet_when_requested()
        {
            if (Environment.GetEnvironmentVariable("COSMIMERA_CAPTURE_HARMONY") != "1")
            {
                Assert.Ignore("visual proof only: set COSMIMERA_CAPTURE_HARMONY=1 and run without -nographics");
            }

            string outDir = Path.Combine(Directory.GetCurrentDirectory(), "Logs", "AG01", "Harmony");
            Directory.CreateDirectory(outDir);
            var db = Load<GameDatabase>("Assets/_Project/Data/GameDatabase.asset");
            string balanceJson = Load<TextAsset>(CopyDir + "balance.json").text;
            CombatBalance balance = CombatBalance.FromJson(balanceJson);
            Progression progression = Progression.FromJson(balanceJson);
            var wild = db.All.OfType<CreatureDef>().Where(c => !c.LineId.StartsWith("starter_")).ToList();
            var party = db.All.OfType<CreatureDef>().Where(c => c.LineId.StartsWith("starter_") && c.Stage == CreatureStage.Adult).ToList();
            AssetOverrideTable table = LoadTable();
            string[] planetIds = { "verdant_planet", "twilight_planet", "ice_crystal_planet", "mineral_planet" };

            foreach (string planetId in planetIds)
            {
                var type = db.All.OfType<PlanetTypeDef>().First(t => t.Id == planetId);
                var sessionGo = new GameObject("Harmony_" + planetId);
                RunSession session = sessionGo.AddComponent<RunSession>();
                session.Configure(
                    LoadCopy(),
                    balance,
                    Load<InputActionAsset>("Assets/_Project/Settings/Input/InputSystem_Actions.inputactions"),
                    Load<Material>("Assets/_Project/Bootstrap/SandboxTerrain.mat"),
                    new RunSetup
                    {
                        PlanetType = type,
                        Seed = 42UL,
                        Radius = PlanetRadius,
                        BossStage = CreatureStage.Adolescent,
                        Party = party,
                        Landforms = true,
                        PartyIds = Enumerable.Range(1, party.Count).ToList(),
                        PartyExp = Enumerable.Repeat(progression.XpThreshold(40), party.Count).ToList(),
                        Progression = progression,
                        Materials = MaterialDrops.FromJson(balanceJson),
                        AssetOverrides = table,
                    },
                    wild,
                    _ => { },
                    Load<Shader>(ShaderDir + "ToonTerrain.shader"),
                    Load<Shader>(ShaderDir + "ToonOutlined.shader"),
                    null,
                    new SceneryShaders(
                        Load<Shader>(ShaderDir + "ToonSky.shader"),
                        Load<Shader>(ShaderDir + "ToonGrass.shader"),
                        Load<Shader>(ShaderDir + "ToonWater.shader"),
                        Load<Shader>(ShaderDir + "ToonScenery.shader")));

                for (int f = 0; f < 60; f++) yield return null;
                var camera = session.StormCameraForTests;
                ScatterFieldTests.Shoot(camera, Path.Combine(outDir, $"{planetId}_landing.png"));
                Debug.Log($"HARMONY {planetId} landing draws={UnityStats.drawCalls} batches={UnityStats.batches} setPass={UnityStats.setPassCalls} tris={UnityStats.triangles}");

                var groups = session.ScatterFieldForTests.GetComponentsInChildren<LODGroup>()
                    .Where(g => g.name.StartsWith("Modular", StringComparison.Ordinal) &&
                        g.GetLODs()[0].renderers[0].sharedMaterial.HasProperty("_ModularPart"))
                    .OrderBy(g => Vector3.Distance(g.transform.position, session.PlayerPositionForTests)).ToArray();
                session.SuspendCameraForTests();
                foreach (var kind in groups.GroupBy(g => g.name.StartsWith("ModularRock", StringComparison.Ordinal) ? "rock" : "tree"))
                {
                    var group = kind.OrderByDescending(t => session.AltitudeForTests(t.transform.position)).First();
                    var model = group.transform;
                    var centre = model.TransformPoint(group.localReferencePoint);
                    var size = Mathf.Max(1.5f, group.size * model.lossyScale.y);
                    var up = model.parent.up;
                    var baseToward = Vector3.ProjectOnPlane((Vector3)session.PlayerPositionForTests - centre, up).normalized;
                    if (baseToward.sqrMagnitude < 1e-4f) baseToward = Vector3.ProjectOnPlane(Vector3.forward, up).normalized;
                    Vector3 eye = centre;
                    float bestClear = -1f;
                    for (int s = 0; s < 8; s++)
                    {
                        var toward = Quaternion.AngleAxis(s * 45f, up) * baseToward;
                        var candidate = centre + (toward * 2.1f + up * 0.55f) * size;
                        var dir = session.DirectionForTests(candidate);
                        float raise = Mathf.Max(0, session.SurfaceHeightForTests(dir)) + 1.5f - session.AltitudeForTests(candidate);
                        if (raise > 0) candidate += (Vector3)dir * raise;
                        float dist = Vector3.Distance(centre, candidate);
                        bool blocked = Physics.Linecast(candidate, centre + up * (size * 0.35f), out RaycastHit hit)
                            && !hit.transform.IsChildOf(model.parent);
                        float clear = blocked ? hit.distance : dist + 100f;
                        if (clear > bestClear)
                        {
                            bestClear = clear;
                            eye = candidate;
                        }
                        if (!blocked) break;
                    }
                    session.CapturePoseForTests(Path.Combine(outDir, $"{planetId}_{kind.Key}.png"), eye, centre, up);
                }

                Object.Destroy(sessionGo);
                yield return null;
                yield return null;
            }
        }
    }
}
#endif
