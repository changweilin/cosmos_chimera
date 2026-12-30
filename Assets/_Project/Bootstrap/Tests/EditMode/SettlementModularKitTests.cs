using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Cosmimera.Bootstrap.Demo;

namespace Cosmimera.Bootstrap.Tests
{
    public sealed class SettlementModularKitTests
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
        public void EraOrnamentSlug_reconciles_all_15_eras_including_era13_14_reversal()
        {
            Assert.IsTrue(SettlementModularKit.TryResolveEraOrnamentSlug("MythicDawn", out var s01));
            Assert.AreEqual("01_mythic", s01);

            Assert.IsTrue(SettlementModularKit.TryResolveEraOrnamentSlug("VoidAscension", out var s14a));
            Assert.IsTrue(SettlementModularKit.TryResolveEraOrnamentSlug("VoidSuperstring", out var s14b));
            Assert.AreEqual("14_void_string", s14a);
            Assert.AreEqual("14_void_string", s14b);

            Assert.IsTrue(SettlementModularKit.TryResolveEraOrnamentSlug("PostApocalypse", out var s15));
            Assert.AreEqual("15_post_apoc", s15);

            Assert.IsFalse(SettlementModularKit.TryResolveEraOrnamentSlug("UnknownEra", out _));
        }

        [Test]
        public void EntranceClearance_overhang_and_dungeon_wall_margin_enforce_contract()
        {
            Assert.IsTrue(SettlementModularKit.IsInEntranceClearanceZone(0.0f, 1.0f, 0.0f, SettlementModularKit.HallDoorWidthM));
            Assert.IsFalse(SettlementModularKit.IsInEntranceClearanceZone(2.5f, 1.0f, 0.0f, SettlementModularKit.HallDoorWidthM));
            Assert.IsFalse(SettlementModularKit.IsInEntranceClearanceZone(0.0f, -0.5f, 0.0f, SettlementModularKit.HallDoorWidthM));

            Assert.IsTrue(SettlementModularKit.IsValidOverhang(2.2f));
            Assert.IsFalse(SettlementModularKit.IsValidOverhang(2.25f));

            Assert.IsTrue(SettlementModularKit.IsValidDungeonPropMargin(3.8f));
            Assert.IsFalse(SettlementModularKit.IsValidDungeonPropMargin(3.75f));
        }

        [Test]
        public void A7_forward_correction_rotates_negative_z_to_positive_z()
        {
            Vector3 flipped = SettlementModularKit.A7ObjectForwardCorrection * Vector3.back;
            Assert.AreEqual(0f, flipped.x, 1e-4f);
            Assert.AreEqual(0f, flipped.y, 1e-4f);
            Assert.AreEqual(1f, flipped.z, 1e-4f);
        }

        [Test]
        public void TryAssemble_methods_return_false_cleanly_when_provider_is_null()
        {
            var host = new GameObject("SettlementHost");
            _tracked.Add(host);
            var palette = new SettlementTintPalette(Color.gray, Color.red, Color.yellow, Color.cyan, 1.4f);

            Assert.IsFalse(SettlementModularKit.TryAssembleBuilding(null, "settlement_guild_hall", "verdant_planet", "AetherSteam", palette, host.transform, out var bRoot, out var bLod1));
            Assert.IsNull(bRoot);
            Assert.IsNull(bLod1);

            Assert.IsFalse(SettlementModularKit.TryAssembleWorkshopSlot(null, "Forge", "verdant_planet", "AetherSteam", palette, host.transform, out var pRoot));
            Assert.IsNull(pRoot);

            Assert.IsFalse(SettlementModularKit.TryAssembleDungeonWall(null, "dungeon_wall_temple", "verdant_planet", "AetherSteam", palette, host.transform, out var wRoot));
            Assert.IsNull(wRoot);
        }
    }
}
