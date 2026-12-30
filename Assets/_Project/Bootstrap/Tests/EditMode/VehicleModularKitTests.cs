using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Cosmimera.Bootstrap.Demo;

namespace Cosmimera.Bootstrap.Tests
{
    public sealed class VehicleModularKitTests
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
        public void AxisCorrection_aligns_v8_plusX_and_livery_minusZ_to_Unity_plusZ()
        {
            Vector3 fromPlusX = VehicleModularKit.AxisCorrectionFor(VehicleSourceAxis.PlusXForwardYUp) * Vector3.right;
            Assert.AreEqual(0f, fromPlusX.x, 1e-4f);
            Assert.AreEqual(0f, fromPlusX.y, 1e-4f);
            Assert.AreEqual(1f, fromPlusX.z, 1e-4f);

            Vector3 fromMinusZ = VehicleModularKit.AxisCorrectionFor(VehicleSourceAxis.MinusZForwardYUp) * Vector3.back;
            Assert.AreEqual(0f, fromMinusZ.x, 1e-4f);
            Assert.AreEqual(0f, fromMinusZ.y, 1e-4f);
            Assert.AreEqual(1f, fromMinusZ.z, 1e-4f);
        }

        [Test]
        public void NormalizeDomainSlug_and_CoatTileKey_match_F8_and_FleetKit_contracts()
        {
            Assert.AreEqual("Sky", VehicleModularKit.NormalizeDomainSlug("Air"));
            Assert.AreEqual("Sky", VehicleModularKit.NormalizeDomainSlug("Sky"));
            Assert.AreEqual("Land", VehicleModularKit.NormalizeDomainSlug("Land"));

            // paint=0, number=1, style=0 => coat_0_0; paint=-1 (era=7), number=4, style=2 => (8+7)*4+3 = 63 => coat_63_2
            Assert.AreEqual("Tiles/coat_0_0", VehicleModularKit.CoatTileKey(era: 0, paint: 0, number: 1, style: 0));
            Assert.AreEqual("Tiles/coat_63_2", VehicleModularKit.CoatTileKey(era: 7, paint: -1, number: 4, style: 2));
        }

        [Test]
        public void EndSlot_damage_drop_respects_threshold_and_bounds()
        {
            Assert.IsFalse(VehicleModularKit.ShouldDropEndSlot(0.49f, 0.0f));
            Assert.IsTrue(VehicleModularKit.ShouldDropEndSlot(1.0f, 0.99f));
            Assert.IsFalse(VehicleModularKit.ShouldDropEndSlot(0.50f, 0.0f));
        }

        [Test]
        public void TryAssembleVehicle_returns_false_cleanly_when_provider_is_null()
        {
            var host = new GameObject("VehicleHost");
            _tracked.Add(host);
            var livery = new VehicleLiverySpec(Color.white, Color.gray);

            Assert.IsFalse(VehicleModularKit.TryAssembleVehicle(null, "vehicle.cart", VehicleSourceAxis.PlusXForwardYUp, "twilight_planet", "DieselIron", 0f, 0.5f, livery, host.transform, out var root, out var lod1));
            Assert.IsNull(root);
            Assert.IsNull(lod1);
        }
    }
}
