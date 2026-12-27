using System;
using System.Collections.Generic;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.Core.Contracts;
using Cosmimera.WorldGen;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Cosmimera.Bootstrap.Tests
{
    // Split-stream + modular dungeon entrance landmark assembly tests.
    public sealed class LandmarkModularKitTests
    {
        private readonly List<Object> _cleanup = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = _cleanup.Count - 1; i >= 0; i--)
            {
                if (_cleanup[i] != null)
                {
                    Object.DestroyImmediate(_cleanup[i]);
                }
            }

            _cleanup.Clear();
        }

        private GameObject Track(GameObject go)
        {
            _cleanup.Add(go);
            return go;
        }

        private AssetOverrideTable MakeTable(List<AssetOverrideEntry> entries)
        {
            var table = ScriptableObject.CreateInstance<AssetOverrideTable>();
            table.SetEntries(entries);
            _cleanup.Add(table);
            return table;
        }

        private GameObject MakeBoxPrefab(string name, bool withCollider = false)
        {
            GameObject go = withCollider
                ? GameObject.CreatePrimitive(PrimitiveType.Cube)
                : new GameObject(name);
            if (!withCollider)
            {
                var mesh = new Mesh { name = name + "_Mesh" };
                mesh.vertices = new[] { Vector3.zero, Vector3.right, Vector3.up };
                mesh.triangles = new[] { 0, 1, 2 };
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                _cleanup.Add(mesh);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>();
            }
            else
            {
                go.name = name;
            }

            return Track(go);
        }

        [Test]
        public void TrackFor_covers_all_defined_landmark_kinds_and_rejects_undefined()
        {
            var trackB = new HashSet<LandmarkKind>
            {
                LandmarkKind.GiantTree,
                LandmarkKind.Labyrinth,
                LandmarkKind.SkyIsland,
                LandmarkKind.Crater,
                LandmarkKind.TrenchMouth,
            };

            foreach (LandmarkKind kind in Enum.GetValues(typeof(LandmarkKind)))
            {
                LandmarkModularTrack expected = trackB.Contains(kind)
                    ? LandmarkModularTrack.TrackB_OrganicCorePlusAttachments
                    : LandmarkModularTrack.TrackA_ArchitecturalModular;
                Assert.That(LandmarkModularKit.TrackFor(kind), Is.EqualTo(expected), kind.ToString());
            }

            Assert.Throws<ContractException>(() => LandmarkModularKit.TrackFor((LandmarkKind)999));
        }

        [Test]
        public void IsInEntranceCorridor_guards_positive_z_axis_and_rejects_non_finite()
        {
            Assert.That(LandmarkModularKit.IsInEntranceCorridor(math.PI * 0.5f, true), Is.True);
            Assert.That(LandmarkModularKit.IsInEntranceCorridor(math.PI * 0.5f, false), Is.True);
            Assert.That(LandmarkModularKit.IsInEntranceCorridor(-math.PI * 0.5f, true), Is.False);
            Assert.That(LandmarkModularKit.IsInEntranceCorridor(0f, false), Is.False);

            Assert.Throws<ContractException>(() => LandmarkModularKit.IsInEntranceCorridor(float.NaN, true));
            Assert.Throws<ContractException>(() => LandmarkModularKit.IsInEntranceCorridor(float.PositiveInfinity, false));
        }

        [Test]
        public void TryAssemble_rejects_invalid_preconditions_and_handles_null_or_missing_provider()
        {
            GameObject host = Track(new GameObject("Host"));
            var renderers = new List<Renderer>();
            var meshes = new List<Mesh>();
            var materials = new List<Material>();
            var spec = new LandmarkSpec(LandmarkKind.Tower, 0, ArchRegion.Verdant, ArchEra.Ancient, 0.1f, 6f, 12f, 11UL);
            AssetOverrideTable emptyTable = MakeTable(new List<AssetOverrideEntry>());

            Assert.Throws<ContractException>(() => LandmarkModularKit.TryAssemble(
                emptyTable, "Observatory", spec, true, 0f, 11UL, 12f, 60f, null, null,
                null, renderers, meshes, materials, out _, out _));
            Assert.Throws<ContractException>(() => LandmarkModularKit.TryAssemble(
                emptyTable, "Observatory", spec, true, 0f, 11UL, 12f, 60f, null, null,
                host.transform, null, meshes, materials, out _, out _));
            Assert.Throws<ContractException>(() => LandmarkModularKit.TryAssemble(
                emptyTable, "Observatory", spec, true, 0f, 11UL, 12f, 60f, null, null,
                host.transform, renderers, null, materials, out _, out _));
            Assert.Throws<ContractException>(() => LandmarkModularKit.TryAssemble(
                emptyTable, "Observatory", spec, true, 0f, 11UL, 12f, 60f, null, null,
                host.transform, renderers, meshes, null, out _, out _));
            Assert.Throws<ContractException>(() => LandmarkModularKit.TryAssemble(
                emptyTable, "Observatory", spec, true, 0f, 11UL, 0f, 60f, null, null,
                host.transform, renderers, meshes, materials, out _, out _));
            Assert.Throws<ContractException>(() => LandmarkModularKit.TryAssemble(
                emptyTable, "Observatory", spec, true, float.NaN, 11UL, 12f, 60f, null, null,
                host.transform, renderers, meshes, materials, out _, out _));
            Assert.Throws<ContractException>(() => LandmarkModularKit.TryAssemble(
                emptyTable, "Observatory", spec, true, 0f, 11UL, 12f, float.PositiveInfinity, null, null,
                host.transform, renderers, meshes, materials, out _, out _));

            Assert.That(LandmarkModularKit.TryAssemble(
                null, "Observatory", spec, true, 0f, 11UL, 12f, 60f, null, null,
                host.transform, renderers, meshes, materials, out GameObject nullProviderCrown, out GameObject nullProviderMid), Is.False);
            Assert.That(nullProviderCrown, Is.Null);
            Assert.That(nullProviderMid, Is.Null);

            Assert.That(LandmarkModularKit.TryAssemble(
                emptyTable, "Missing", spec, true, 0f, 11UL, 12f, 60f, null, null,
                host.transform, renderers, meshes, materials, out GameObject missingCrown, out GameObject missingMid), Is.False);
            Assert.That(missingCrown, Is.Null);
            Assert.That(missingMid, Is.Null);
        }

        [Test]
        public void TryAssemble_trackA_split_stacks_modules_under_radius_clamp_and_places_era_crown()
        {
            GameObject basePrefab = MakeBoxPrefab("BasePrefab", withCollider: true);
            GameObject midPrefab = MakeBoxPrefab("MidPrefab", withCollider: true);
            GameObject crownPrefab = MakeBoxPrefab("CrownPrefab", withCollider: true);
            GameObject ornPrefab = MakeBoxPrefab("OrnPrefab", withCollider: true);

            // Wide naturalRadiusM forces radius clamping; non-zero naturalMinY verifies grounding offset preservation.
            var entryBase = new AssetOverrideEntry(AssetDomain.Landmarks, "SunAltar_Base", "any", "any", 0, basePrefab, 4f, 10f, -0.5f);
            var entryMid = new AssetOverrideEntry(AssetDomain.Landmarks, "SunAltar_Mid", "any", "any", 0, midPrefab, 6f, 9f, -1.0f);
            var entryCrown = new AssetOverrideEntry(AssetDomain.Landmarks, "SunAltar_Crown", "any", "any", 0, crownPrefab, 5f, 8f, -0.25f);
            var entryBaseLod1 = new AssetOverrideEntry(AssetDomain.Landmarks, "SunAltar_Base", "any", "any", 1, MakeBoxPrefab("BaseLod1"), 4f, 10f, -0.5f);
            var entryMidLod1 = new AssetOverrideEntry(AssetDomain.Landmarks, "SunAltar_Mid", "any", "any", 1, MakeBoxPrefab("MidLod1"), 6f, 9f, -1.0f);
            var entryCrownLod1 = new AssetOverrideEntry(AssetDomain.Landmarks, "SunAltar_Crown", "any", "any", 1, MakeBoxPrefab("CrownLod1"), 5f, 8f, -0.25f);
            var entryOrnWrong = new AssetOverrideEntry(AssetDomain.Landmarks, "EraOrnament", "any", "Primal", 0, MakeBoxPrefab("WrongOrn"), 2f, 1f, 0f);
            var entryOrnRight = new AssetOverrideEntry(AssetDomain.Landmarks, "EraOrnament", "any", "Steampunk", 0, ornPrefab, 2f, 1f, -0.5f);

            AssetOverrideTable table = MakeTable(new List<AssetOverrideEntry>
            {
                entryBase, entryMid, entryCrown, entryBaseLod1, entryMidLod1, entryCrownLod1, entryOrnWrong, entryOrnRight,
            });

            GameObject host = Track(new GameObject("TrackAHost"));
            var renderers = new List<Renderer>();
            var meshes = new List<Mesh>();
            var materials = new List<Material>();
            Shader shader = Shader.Find("Standard");
            var spec = new LandmarkSpec(LandmarkKind.Temple, 0, ArchRegion.Radiant, ArchEra.Steampunk, 0.2f, 6f, 18f, 4242UL);

            bool ok = LandmarkModularKit.TryAssemble(table, "SunAltar", spec, true, 0f, 4242UL, 18f, 60f, shader, null,
                host.transform, renderers, meshes, materials, out GameObject crownRoot, out GameObject midLodRoot);
            foreach (Mesh m in meshes) _cleanup.Add(m);
            foreach (Material mat in materials) _cleanup.Add(mat);

            Assert.That(ok, Is.True);
            Assert.That(crownRoot, Is.Not.Null);
            Assert.That(crownRoot.transform.parent, Is.SameAs(host.transform), "EraCrown must sit on root so Far LOD & SetSurveyed control it");
            AssertMidLodValid(midLodRoot, host.transform, renderers, new[] { "Part_Base", "Part_Mid", "Part_Crown" });
            Assert.That(host.GetComponentsInChildren<Collider>(true).Length, Is.EqualTo(0));

            Transform model = host.transform.Find("Model");
            Assert.That(model, Is.Not.Null);
            Transform partBase = model.Find("Part_Base");
            Transform partMid = model.Find("Part_Mid");
            Transform partCrown = model.Find("Part_Crown");
            Assert.That(partBase, Is.Not.Null);
            Assert.That(partMid, Is.Not.Null);
            Assert.That(partCrown, Is.Not.Null);

            // Verify contiguous stacking from actual scaled heights (no gap or overlap despite radius clamp & minY offset).
            float baseMinY = partBase.localPosition.y + entryBase.naturalMinY * partBase.localScale.y;
            float baseTopY = baseMinY + entryBase.naturalHeightM * partBase.localScale.y;
            float midMinY = partMid.localPosition.y + entryMid.naturalMinY * partMid.localScale.y;
            float midTopY = midMinY + entryMid.naturalHeightM * partMid.localScale.y;
            float crownMinY = partCrown.localPosition.y + entryCrown.naturalMinY * partCrown.localScale.y;
            float crownTopY = crownMinY + entryCrown.naturalHeightM * partCrown.localScale.y;

            Assert.That(baseMinY, Is.EqualTo(0f).Within(1e-3f));
            Assert.That(midMinY, Is.EqualTo(baseTopY).Within(1e-3f));
            Assert.That(crownMinY, Is.EqualTo(midTopY).Within(1e-3f));
            Assert.That(crownTopY, Is.LessThan(18f), "radius clamp must shorten assembled stack below unclamped target");

            // EraCrown sits at 96% of actualTopY (not unclamped 18 m) and uses the Steampunk era ornament.
            float ornMinY = crownRoot.transform.localPosition.y + entryOrnRight.naturalMinY * crownRoot.transform.localScale.y;
            Assert.That(ornMinY, Is.EqualTo(crownTopY * 0.96f).Within(1e-3f));
            Assert.That(renderers.Contains(crownRoot.GetComponentInChildren<Renderer>(true)), Is.False);

            // Footprint XZ stays within CapsuleCollider radius.
            Assert.That(entryBase.naturalRadiusM * partBase.localScale.x, Is.LessThanOrEqualTo(spec.FootprintRadiusM + 1e-3f));
            Assert.That(entryMid.naturalRadiusM * partMid.localScale.x, Is.LessThanOrEqualTo(spec.FootprintRadiusM + 1e-3f));
            Assert.That(entryCrown.naturalRadiusM * partCrown.localScale.x, Is.LessThanOrEqualTo(spec.FootprintRadiusM + 1e-3f));

            // MidLod transforms match LOD0 stack identically.
            Assert.That(midLodRoot.transform.Find("Part_Base").localPosition, Is.EqualTo(partBase.localPosition));
            Assert.That(midLodRoot.transform.Find("Part_Base").localScale, Is.EqualTo(partBase.localScale));
            Assert.That(midLodRoot.transform.Find("Part_Mid").localPosition, Is.EqualTo(partMid.localPosition));
            Assert.That(midLodRoot.transform.Find("Part_Mid").localScale, Is.EqualTo(partMid.localScale));
            Assert.That(midLodRoot.transform.Find("Part_Crown").localPosition, Is.EqualTo(partCrown.localPosition));
            Assert.That(midLodRoot.transform.Find("Part_Crown").localRotation, Is.EqualTo(partCrown.localRotation));
            Assert.That(midLodRoot.transform.Find("Part_Crown").localScale, Is.EqualTo(partCrown.localScale));

            // All spawned perimeter pylons must stay outside the +Z entrance corridor and inside FootprintRadiusM.
            for (int i = 0; i < model.childCount; i++)
            {
                Transform child = model.GetChild(i);
                if (!child.name.StartsWith("Pylon_")) continue;
                Vector3 p = child.localPosition;
                float ang = math.atan2(p.z, p.x);
                Assert.That(LandmarkModularKit.IsInEntranceCorridor(ang, true), Is.False, child.name);
                Assert.That(math.length(new float2(p.x, p.z)), Is.LessThan(spec.FootprintRadiusM));
            }
        }

        [Test]
        public void TryAssemble_trackB_split_and_fallback_stay_within_footprint_clear_entrance_and_share_procedural_assets()
        {
            GameObject corePrefab = MakeBoxPrefab("CorePrefab", withCollider: true);
            GameObject attPrefab = MakeBoxPrefab("AttPrefab", withCollider: true);
            Shader shader = Shader.Find("Standard");
            var spec = new LandmarkSpec(LandmarkKind.GiantTree, 0, ArchRegion.Radiant, ArchEra.Agrarian, 0.2f, 8.0f, 20f, 3314UL);

            // 1. Track B procedural fallback: shares exactly 1 Mesh and 1 Material across all perimeter slots.
            AssetOverrideTable fallbackTable = MakeTable(new List<AssetOverrideEntry>
            {
                new AssetOverrideEntry(AssetDomain.Landmarks, "WorldTreePillar", "any", "any", 0, corePrefab, 18f, 7f, 0f),
            });
            GameObject hostFallback = Track(new GameObject("TrackBFallback"));
            var renderersFallback = new List<Renderer>();
            var meshesFallback = new List<Mesh>();
            var matsFallback = new List<Material>();
            bool okFallback = LandmarkModularKit.TryAssemble(fallbackTable, "WorldTreePillar", spec, true, 0f, 3314UL, 20f, 60f,
                shader, null, hostFallback.transform, renderersFallback, meshesFallback, matsFallback, out GameObject crownFallback, out GameObject midFallback);
            foreach (Mesh m in meshesFallback) _cleanup.Add(m);
            foreach (Material mat in matsFallback) _cleanup.Add(mat);

            Assert.That(okFallback, Is.True);
            Assert.That(crownFallback, Is.Null);
            Assert.That(midFallback, Is.Null, "no lodLevel = 1 entries registered");
            Assert.That(meshesFallback.Count, Is.EqualTo(1), "procedural Track B accents should share a single mesh");
            Assert.That(matsFallback.Count, Is.EqualTo(1), "procedural Track B accents should share a single material");
            Assert.That(hostFallback.GetComponentsInChildren<Collider>(true).Length, Is.EqualTo(0));
            AssertPerimeterAttachmentsValid(hostFallback.transform.Find("Model"), spec.FootprintRadiusM);

            // 2. Track B split modules: _Core (LOD0 + LOD1) + _Att0..2.
            AssetOverrideTable splitTable = MakeTable(new List<AssetOverrideEntry>
            {
                new AssetOverrideEntry(AssetDomain.Landmarks, "WorldTreePillar_Core", "any", "any", 0, corePrefab, 18f, 7f, 0f),
                new AssetOverrideEntry(AssetDomain.Landmarks, "WorldTreePillar_Core", "any", "any", 1, MakeBoxPrefab("CoreLod1", withCollider: true), 18f, 7f, 0f),
                new AssetOverrideEntry(AssetDomain.Landmarks, "WorldTreePillar_Att0", "any", "any", 0, attPrefab, 3f, 2f, -0.5f),
                new AssetOverrideEntry(AssetDomain.Landmarks, "WorldTreePillar_Att1", "any", "any", 0, attPrefab, 4f, 3f, 0f),
                new AssetOverrideEntry(AssetDomain.Landmarks, "WorldTreePillar_Att2", "any", "any", 0, attPrefab, 2.5f, 1.5f, 0f),
            });
            GameObject hostSplit = Track(new GameObject("TrackBSplit"));
            var renderersSplit = new List<Renderer>();
            var meshesSplit = new List<Mesh>();
            var matsSplit = new List<Material>();
            bool okSplit = LandmarkModularKit.TryAssemble(splitTable, "WorldTreePillar", spec, true, 0f, 3314UL, 20f, 60f,
                shader, null, hostSplit.transform, renderersSplit, meshesSplit, matsSplit, out GameObject crownSplit, out GameObject midSplit);
            foreach (Mesh m in meshesSplit) _cleanup.Add(m);
            foreach (Material mat in matsSplit) _cleanup.Add(mat);

            Assert.That(okSplit, Is.True);
            Assert.That(crownSplit, Is.Null);
            AssertMidLodValid(midSplit, hostSplit.transform, renderersSplit, new[] { "Hero_Core" });
            Assert.That(midSplit.transform.Find("Hero_Core").localPosition, Is.EqualTo(hostSplit.transform.Find("Model/Hero_Core").localPosition));
            Assert.That(midSplit.transform.Find("Hero_Core").localScale, Is.EqualTo(hostSplit.transform.Find("Model/Hero_Core").localScale));
            Assert.That(meshesSplit.Count, Is.EqualTo(0));
            Assert.That(matsSplit.Count, Is.EqualTo(0));
            Assert.That(hostSplit.GetComponentsInChildren<Collider>(true).Length, Is.EqualTo(0));
            AssertPerimeterAttachmentsValid(hostSplit.transform.Find("Model"), spec.FootprintRadiusM);
        }

        [Test]
        public void TryAssemble_is_deterministic_culls_high_altitude_shadows_and_tints_materials()
        {
            Shader std = Shader.Find("Standard");
            var stdMat = new Material(std) { name = "ancient_stone_mid", color = Color.white };
            _cleanup.Add(stdMat);

            GameObject prefab = MakeBoxPrefab("HeroBox");
            prefab.GetComponent<MeshRenderer>().sharedMaterial = stdMat;
            AssetOverrideTable table = MakeTable(new List<AssetOverrideEntry>
            {
                new AssetOverrideEntry(AssetDomain.Landmarks, "Stargate", "any", "any", 0, prefab, 10f, 5f, 0f),
            });

            var spec = new LandmarkSpec(LandmarkKind.DungeonGate, 0, ArchRegion.Ice, ArchEra.Steampunk, 0.2f, 7f, 13f, 7319UL);
            GameObject host1 = Track(new GameObject("Host1"));
            GameObject host2 = Track(new GameObject("Host2"));
            var r1 = new List<Renderer>();
            var r2 = new List<Renderer>();
            var meshes = new List<Mesh>();
            var mats = new List<Material>();

            Assert.That(LandmarkModularKit.TryAssemble(table, "Stargate", spec, false, 80f, 7319UL, 13f, 60f, std, null,
                host1.transform, r1, meshes, mats, out GameObject crown1, out GameObject mid1), Is.True);
            Assert.That(LandmarkModularKit.TryAssemble(table, "Stargate", spec, false, 80f, 7319UL, 13f, 60f, std, null,
                host2.transform, r2, meshes, mats, out GameObject crown2, out GameObject mid2), Is.True);
            foreach (Mesh m in meshes) _cleanup.Add(m);
            foreach (Material mat in mats) _cleanup.Add(mat);

            Assert.That(crown1, Is.Not.Null);
            Assert.That(crown2, Is.Not.Null);
            Assert.That(mid1, Is.Null);
            Assert.That(mid2, Is.Null);
            Assert.That(r1.Count, Is.EqualTo(r2.Count));
            for (int i = 0; i < r1.Count; i++)
            {
                Assert.That(r1[i].shadowCastingMode, Is.EqualTo(ShadowCastingMode.Off));
                Assert.That(r1[i].transform.localPosition, Is.EqualTo(r2[i].transform.localPosition));
                Assert.That(r1[i].transform.localScale, Is.EqualTo(r2[i].transform.localScale));
            }

            var block = new MaterialPropertyBlock();
            r1[0].GetPropertyBlock(block, 0);
            Assert.That(block.isEmpty, Is.False, "MaterialPropertyBlock tint should be applied");

#if UNITY_EDITOR
            // Also verify glTFast baseColorFactor tinting when an imported landmark GLB is present.
            AssetOverrideTable realTable = UnityEditor.AssetDatabase.LoadAssetAtPath<AssetOverrideTable>(
                AssetOverrideTableBuilder.TableAssetPath);
            if (realTable != null &&
                realTable.TryResolve(AssetDomain.Landmarks, "Observatory", "Metropolis", "Future", 0, out AssetOverrideEntry obs))
            {
                GameObject glbHost = Track(new GameObject("GlbHost"));
                var glbRenderers = new List<Renderer>();
                var glbMeshes = new List<Mesh>();
                var glbMats = new List<Material>();
                var obsSpec = new LandmarkSpec(LandmarkKind.Tower, 0, ArchRegion.Metropolis, ArchEra.Future, 0.2f, 6f, 16f, 99UL);
                Assert.That(LandmarkModularKit.TryAssemble(realTable, "Observatory", obsSpec, true, 0f, 99UL, 16f, 60f,
                    std, null, glbHost.transform, glbRenderers, glbMeshes, glbMats, out _, out GameObject glbMidLod), Is.True);
                foreach (Mesh m in glbMeshes) _cleanup.Add(m);
                foreach (Material mat in glbMats) _cleanup.Add(mat);
                AssertMidLodValid(glbMidLod, glbHost.transform, glbRenderers, new[] { "Hero_Core" });

                int baseColorFactorId = Shader.PropertyToID("baseColorFactor");
                bool checkedGltf = false;
                foreach (Renderer gr in glbRenderers)
                {
                    Material[] shared = gr.sharedMaterials;
                    for (int i = 0; i < shared.Length; i++)
                    {
                        if (shared[i] != null && shared[i].HasProperty(baseColorFactorId))
                        {
                            var glbBlock = new MaterialPropertyBlock();
                            gr.GetPropertyBlock(glbBlock, i);
                            Assert.That(glbBlock.isEmpty, Is.False, "glTFast baseColorFactor material must receive MPB tint");
                            checkedGltf = true;
                        }
                    }
                }

                Assert.That(checkedGltf, Is.True, "Expected at least one glTFast baseColorFactor material on Observatory GLB");
            }
#endif
        }

#if UNITY_EDITOR
        [Test]
        public void Builder_TryParseEraOrnamentFileName_parses_all_15_forge_slugs_and_rejects_invalid()
        {
            (string File, string ExpectedHint)[] cases =
            {
                ("era_01_mythic_ornament.glb",        "MythicDawn/Primal/Ancient"),
                ("era_02_stone_ornament.glb",         "StoneTotem/Primal"),
                ("era_03_bronze_ornament.glb",        "BronzeHeroic/Agrarian"),
                ("era_04_feudal_ornament.glb",        "ClassicalEmpire/Agrarian"),
                ("era_05_medieval_ornament.glb",      "MedievalHighFantasy/Mercantile"),
                ("era_06_nautical_ornament.glb",      "AgeOfSail/Mercantile"),
                ("era_07_aether_steam_ornament.glb",  "AetherSteam/Steampunk"),
                ("era_08_diesel_ornament.glb",        "DieselIron/Industrial"),
                ("era_09_neon_electric_ornament.glb", "ElectricNeon/Industrial"),
                ("era_10_crystal_cyber_ornament.glb", "CrystalCyber/Future"),
                ("era_11_solarpunk_ornament.glb",     "Solarpunk/Future"),
                ("era_12_near_future_ornament.glb",   "NearOrbit/Future"),
                ("era_13_space_opera_ornament.glb",   "SpaceOpera/Future"),
                ("era_14_void_string_ornament.glb",   "VoidAscension/Future"),
                ("era_15_post_apoc_ornament.glb",     "PostApocalypse/Wasteland"),
            };

            foreach ((string file, string expected) in cases)
            {
                Assert.That(AssetOverrideTableBuilder.TryParseEraOrnamentFileName(file, out string hint), Is.True, file);
                Assert.That(hint, Is.EqualTo(expected), file);
            }

            Assert.That(AssetOverrideTableBuilder.TryParseEraOrnamentFileName("era_steampunk_ornament.glb", out string archHint), Is.True);
            Assert.That(archHint, Is.EqualTo("Steampunk"));

            Assert.That(AssetOverrideTableBuilder.TryParseEraOrnamentFileName("era_05_ornament.glb", out _), Is.False);
            Assert.That(AssetOverrideTableBuilder.TryParseEraOrnamentFileName("era_99_ornament.glb", out _), Is.False);
            Assert.That(AssetOverrideTableBuilder.TryParseEraOrnamentFileName("era_unknown_ornament.glb", out _), Is.False);
            Assert.That(AssetOverrideTableBuilder.TryParseEraOrnamentFileName("random_prop.glb", out _), Is.False);
        }

        [Test]
        public void RebuiltTable_indexes_modular_kits_15_eras_and_excludes_banyan_core()
        {
            AssetOverrideTable realTable = UnityEditor.AssetDatabase.LoadAssetAtPath<AssetOverrideTable>(
                AssetOverrideTableBuilder.TableAssetPath);
            Assert.That(realTable, Is.Not.Null);

            // All 15 WorldEra values plus ArchEra.Ancient resolve an EraOrnament.
            foreach (WorldEra we in Enum.GetValues(typeof(WorldEra)))
            {
                Assert.That(realTable.TryResolve(AssetDomain.Landmarks, "EraOrnament",
                    AssetOverrideTable.AnyHint, we.ToString(), 0, out AssetOverrideEntry orn), Is.True, we.ToString());
                Assert.That(orn.prefab, Is.Not.Null, we.ToString());
            }

            Assert.That(realTable.TryResolve(AssetDomain.Landmarks, "EraOrnament",
                AssetOverrideTable.AnyHint, ArchEra.Ancient.ToString(), 0, out _), Is.True);

            // Track A split kits resolve Base/Mid/Crown and retain MidLod via hero LOD1 fallback.
            foreach (string key in new[] { "Observatory", "Stargate", "SunAltar", "Spire", "Obelisk" })
            {
                Assert.That(realTable.TryResolve(AssetDomain.Landmarks, key + "_Base",
                    AssetOverrideTable.AnyHint, AssetOverrideTable.AnyHint, 0, out _), Is.True, key + "_Base");
                Assert.That(realTable.TryResolve(AssetDomain.Landmarks, key + "_Mid",
                    AssetOverrideTable.AnyHint, AssetOverrideTable.AnyHint, 0, out _), Is.True, key + "_Mid");
                Assert.That(realTable.TryResolve(AssetDomain.Landmarks, key + "_Crown",
                    AssetOverrideTable.AnyHint, AssetOverrideTable.AnyHint, 0, out _), Is.True, key + "_Crown");
            }

            // Track B modular kits resolve Core + Att0..2 (banyan core remains blacklisted under 1A).
            foreach (string key in new[] { "VolcanicCrater", "AbyssTrench", "OutpostArch" })
            {
                Assert.That(realTable.TryResolve(AssetDomain.Landmarks, key + "_Core",
                    AssetOverrideTable.AnyHint, AssetOverrideTable.AnyHint, 0, out _), Is.True, key + "_Core");
                for (int a = 0; a < 3; a++)
                {
                    Assert.That(realTable.TryResolve(AssetDomain.Landmarks, $"{key}_Att{a}",
                        AssetOverrideTable.AnyHint, AssetOverrideTable.AnyHint, 0, out _), Is.True, $"{key}_Att{a}");
                }
            }

            Assert.That(realTable.TryResolve(AssetDomain.Landmarks, "WorldTreePillar_Core",
                AssetOverrideTable.AnyHint, AssetOverrideTable.AnyHint, 0, out _), Is.False);
            Assert.That(AssetOverrideTableBuilder.IsSolidBlobCanopyGlb(
                "Assets/_Project/Art/WorldProps/landmarks_modular/modules/landmark_world_banyan_pillar/landmark_world_banyan_pillar_core.glb"),
                Is.True);
        }
#endif

        [Test]
        public void TryAssemble_trackA_shared_origin_split_preserves_overlap_proportions_and_crown()
        {
            // Mirrors ancient_stargates native bounds: overlapping Y ranges sharing origin (0,0,0).
            var entryBase = new AssetOverrideEntry(AssetDomain.Landmarks, "Stargate_Base", "any", "any", 0, MakeBoxPrefab("SG_Base"), 4.25f, 10.30f, 0f);
            var entryMid = new AssetOverrideEntry(AssetDomain.Landmarks, "Stargate_Mid", "any", "any", 0, MakeBoxPrefab("SG_Mid"), 11.52f, 9.24f, 0.98f);
            var entryCrown = new AssetOverrideEntry(AssetDomain.Landmarks, "Stargate_Crown", "any", "any", 0, MakeBoxPrefab("SG_Crown"), 3.52f, 4.19f, 9.78f);
            var entryOrn = new AssetOverrideEntry(AssetDomain.Landmarks, "EraOrnament", "any", "VoidAscension/Future", 0, MakeBoxPrefab("SG_Orn"), 3.6f, 3.23f, 0.30f);

            AssetOverrideTable table = MakeTable(new List<AssetOverrideEntry> { entryBase, entryMid, entryCrown, entryOrn });
            GameObject host = Track(new GameObject("SharedOriginHost"));
            var renderers = new List<Renderer>();
            var meshes = new List<Mesh>();
            var materials = new List<Material>();
            var spec = new LandmarkSpec(LandmarkKind.DungeonGate, 0, ArchRegion.Metropolis, ArchEra.Future, 0.2f, 8.0f, 13.3f, 7319UL);

            bool ok = LandmarkModularKit.TryAssemble(table, "Stargate", spec, true, 0f, 7319UL, 13.3f, 60f,
                Shader.Find("Standard"), null, host.transform, renderers, meshes, materials,
                out GameObject crownRoot, out _, WorldEra.VoidAscension);
            foreach (Mesh m in meshes) _cleanup.Add(m);
            foreach (Material mat in materials) _cleanup.Add(mat);

            Assert.That(ok, Is.True);
            Assert.That(crownRoot, Is.Not.Null);
            Transform model = host.transform.Find("Model");
            Transform partBase = model.Find("Part_Base");
            Transform partMid = model.Find("Part_Mid");
            Transform partCrown = model.Find("Part_Crown");

            float baseScale = partBase.localScale.y;
            Assert.That(partCrown.localScale.y, Is.EqualTo(baseScale).Within(1e-4f));
            Assert.That(partBase.localPosition.y, Is.EqualTo(0f).Within(1e-4f));

            // Mid bottom stays anchored at 0.98 * baseScale regardless of midScaleY.
            float midBottomY = partMid.localPosition.y + entryMid.naturalMinY * partMid.localScale.y;
            Assert.That(midBottomY, Is.EqualTo(entryMid.naturalMinY * baseScale).Within(1e-3f));

            // Crown shifts by exact dyCrown matching Mid's scaled top delta.
            float midScaleY = partMid.localScale.y / baseScale;
            float dyCrown = entryMid.naturalHeightM * (midScaleY - 1f) * baseScale;
            Assert.That(partCrown.localPosition.y, Is.EqualTo(dyCrown).Within(1e-3f));

            // Combined footprint stays inside CapsuleCollider radius and EraCrown tracks actual top.
            Assert.That(entryBase.naturalRadiusM * partBase.localScale.x, Is.LessThanOrEqualTo(spec.FootprintRadiusM + 1e-3f));
            float actualTopY = 13.30f * baseScale + dyCrown;
            float ornBottomY = crownRoot.transform.localPosition.y + entryOrn.naturalMinY * crownRoot.transform.localScale.y;
            Assert.That(ornBottomY, Is.EqualTo(actualTopY * 0.96f).Within(1e-2f));
        }

        private static void AssertMidLodValid(GameObject midLod, Transform host, List<Renderer> detailList,
            string[] expectedChildren)
        {
            Assert.That(midLod, Is.Not.Null, "expected MidLod hierarchy");
            Assert.That(midLod.transform.parent, Is.SameAs(host));
            Assert.That(midLod.activeSelf, Is.False, "MidLod starts hidden until SyncLod enters Mid band");
            Assert.That(midLod.GetComponentsInChildren<Collider>(true).Length, Is.EqualTo(0));
            foreach (string childName in expectedChildren)
            {
                Assert.That(midLod.transform.Find(childName), Is.Not.Null, childName);
            }

            foreach (Renderer r in midLod.GetComponentsInChildren<Renderer>(true))
            {
                Assert.That(r.shadowCastingMode, Is.EqualTo(ShadowCastingMode.Off));
                Assert.That(detailList.Contains(r), Is.False, "MidLod renderers must not be in detailList");
            }
        }

        private static void AssertPerimeterAttachmentsValid(Transform model, float footprintRadiusM)
        {
            Assert.That(model, Is.Not.Null);
            int attCount = 0;
            for (int i = 0; i < model.childCount; i++)
            {
                Transform child = model.GetChild(i);
                if (!child.name.StartsWith("Att_")) continue;
                attCount++;
                Vector3 p = child.localPosition;
                float ang = math.atan2(p.z, p.x);
                Assert.That(LandmarkModularKit.IsInEntranceCorridor(ang, false), Is.False, child.name);
                Assert.That(math.length(new float2(p.x, p.z)), Is.LessThan(footprintRadiusM));
            }

            Assert.That(attCount, Is.GreaterThanOrEqualTo(3));
        }
    }
}
