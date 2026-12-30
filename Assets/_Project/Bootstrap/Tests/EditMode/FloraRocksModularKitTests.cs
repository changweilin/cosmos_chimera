using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Cosmimera.Bootstrap.Demo;

namespace Cosmimera.Bootstrap.Tests
{
    public sealed class FloraRocksModularKitTests
    {
        private readonly List<UnityEngine.Object> _tracked = new List<UnityEngine.Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = _tracked.Count - 1; i >= 0; i--)
            {
                if (_tracked[i] != null)
                    UnityEngine.Object.DestroyImmediate(_tracked[i]);
            }
            _tracked.Clear();
        }

        [Test]
        public void StreamForKey_routes_all_four_hybrid_streams_cleanly()
        {
            Assert.AreEqual(FloraRocksModularStream.StreamB_TrunkLeafCardTree, FloraRocksModularKit.StreamForKey("flora_tree_broadleaf"));
            Assert.AreEqual(FloraRocksModularStream.StreamC_TriplanarRockLandform, FloraRocksModularKit.StreamForKey("rock_boulder"));
            Assert.AreEqual(FloraRocksModularStream.StreamC_TriplanarRockLandform, FloraRocksModularKit.StreamForKey("landform_rock_shelf"));
            Assert.AreEqual(FloraRocksModularStream.StreamD_CropOrGatherable, FloraRocksModularKit.StreamForKey("crop_golden_rice"));
            Assert.AreEqual(FloraRocksModularStream.StreamD_CropOrGatherable, FloraRocksModularKit.StreamForKey("gather_berry"));
            Assert.AreEqual(FloraRocksModularStream.StreamA_GpuInstancing, FloraRocksModularKit.StreamForKey("flora_fern"));
        }

        [Test]
        public void GrassExclusion_and_VP_P1_16_solid_blob_guards_hold()
        {
            Assert.IsFalse(FloraRocksModularKit.IsGrassAllowedOnTerrain("ice_field"));
            Assert.IsFalse(FloraRocksModularKit.IsGrassAllowedOnTerrain("glacier"));
            Assert.IsTrue(FloraRocksModularKit.IsGrassAllowedOnTerrain("forest"));

            Assert.IsTrue(FloraRocksModularKit.IsSolidBlobCanopyKey("landmark_world_banyan_pillar_core"));
            Assert.IsTrue(FloraRocksModularKit.IsSolidBlobCanopyKey("custom_blob_canopy_v1"));
            Assert.IsFalse(FloraRocksModularKit.IsSolidBlobCanopyKey("flora_tree_pine"));
        }

        [Test]
        public void RockShelf_clearance_and_ForestFloor_footprint_respect_contract_floors()
        {
            Assert.IsFalse(FloraRocksModularKit.IsValidRockShelfClearance(2.89f));
            Assert.IsTrue(FloraRocksModularKit.IsValidRockShelfClearance(2.90f));

            float tiny = FloraRocksModularKit.ComputeForestFloorFootprint(FloraRocksModularStream.StreamB_TrunkLeafCardTree, 0.2f);
            Assert.AreEqual(FloraRocksModularKit.ForestFloorMinRadiusM, tiny, 1e-4f);

            float bare = FloraRocksModularKit.ComputeForestFloorFootprint(FloraRocksModularStream.StreamB_TrunkLeafCardTree, 4.0f, isBareTree: true);
            float full = FloraRocksModularKit.ComputeForestFloorFootprint(FloraRocksModularStream.StreamB_TrunkLeafCardTree, 4.0f, isBareTree: false);
            Assert.Less(bare, full);
        }

        [Test]
        public void TryAssemble_returns_false_cleanly_when_provider_is_null()
        {
            var host = new GameObject("Host");
            _tracked.Add(host);
            var palette = new FloraRocksTintPalette(Color.white, Color.green, Color.yellow, Color.cyan, 0f);

            Assert.IsFalse(FloraRocksModularKit.TryAssembleTree(null, "flora_tree_birch", "verdant_planet", "MythicDawn", palette, host.transform, out var treeRoot, out var treeLod1));
            Assert.IsNull(treeRoot);
            Assert.IsNull(treeLod1);

            Assert.IsFalse(FloraRocksModularKit.TryAssembleRockOrLandform(null, "rock_slabs", "verdant_planet", "MythicDawn", palette, host.transform, out var rockRoot, out var rockLod1));
            Assert.IsNull(rockRoot);
            Assert.IsNull(rockLod1);

            Assert.IsFalse(FloraRocksModularKit.TryAssembleCrop(null, "crop_volt_citrus", "Stage_Mature", "verdant_planet", "MythicDawn", true, 3.2f, palette, host.transform, out var cropRoot));
            Assert.IsNull(cropRoot);
        }
    }
}
