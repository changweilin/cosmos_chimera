using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.WorldGen;

namespace Cosmimera.Bootstrap.Tests
{
    public sealed class GearModularKitTests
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
        public void ComputeUniformScale_clamps_within_bounds_for_extreme_races()
        {
            float baseScale = GearModularKit.ComputeUniformScale(GearModularKit.BaseHeightM, 1.0f);
            Assert.AreEqual(1.0f, baseScale, 1e-4f);

            float tinyScale = GearModularKit.ComputeUniformScale(0.50f, 0.35f);
            Assert.GreaterOrEqual(tinyScale, GearModularKit.MinUniformScale);
            Assert.LessOrEqual(tinyScale, 1.0f);

            float giantScale = GearModularKit.ComputeUniformScale(3.50f, 2.50f);
            Assert.LessOrEqual(giantScale, GearModularKit.MaxUniformScale);
            Assert.GreaterOrEqual(giantScale, 1.0f);
        }

        [Test]
        public void Race_stow_and_clearance_hooks_delegate_to_GearNpcFitting_SSOT()
        {
            Assert.IsTrue(GearModularKit.ShouldStowAtHip(NpcRace.Angel));
            Assert.IsTrue(GearModularKit.ShouldStowAtHip(NpcRace.Demon));
            Assert.IsTrue(GearModularKit.ShouldStowAtHip(NpcRace.Avian));
            Assert.IsTrue(GearModularKit.ShouldStowAtHip(NpcRace.Tengu));
            Assert.IsTrue(GearModularKit.ShouldStowAtHip("Angel"));
            Assert.IsFalse(GearModularKit.ShouldStowAtHip(NpcRace.Human));
            Assert.IsFalse(GearModularKit.ShouldStowAtHip("UnknownRace"));

            Assert.AreEqual(GearModularKit.CarapaceBackStowMultiplier, GearModularKit.BackStowMultiplierForRace(NpcRace.Crabfolk), 1e-4f);
            Assert.AreEqual(GearModularKit.CarapaceBackStowMultiplier, GearModularKit.BackStowMultiplierForRace(NpcRace.Shrimpfolk), 1e-4f);
            Assert.AreEqual(GearModularKit.CarapaceBackStowMultiplier, GearModularKit.BackStowMultiplierForRace("Crabfolk"), 1e-4f);
            Assert.AreEqual(GearModularKit.DefaultBackStowMultiplier, GearModularKit.BackStowMultiplierForRace(NpcRace.Human), 1e-4f);
            Assert.AreEqual(GearModularKit.DefaultBackStowMultiplier, GearModularKit.BackStowMultiplierForRace("UnknownRace"), 1e-4f);

            Assert.IsTrue(GearModularKit.HasPincerClearancePad(NpcRace.Crabfolk));
            Assert.IsTrue(GearModularKit.HasPincerClearancePad(NpcRace.Mantid));
            Assert.IsTrue(GearModularKit.HasPincerClearancePad("Mantid"));
            Assert.IsFalse(GearModularKit.HasPincerClearancePad(NpcRace.Human));
            Assert.IsFalse(GearModularKit.HasPincerClearancePad("UnknownRace"));
        }

        [Test]
        public void ResolveForwardCorrection_flips_only_GearV14_plusZ_weapons_by_name()
        {
            Assert.AreEqual(GearModularKit.PlusZToObjectFrontCorrection, GearModularKit.ResolveForwardCorrection("Blowgun", isGearV14Source: true));
            Assert.AreEqual(GearModularKit.PlusZToObjectFrontCorrection, GearModularKit.ResolveForwardCorrection("HarpoonGun", isGearV14Source: true));
            Assert.AreEqual(GearModularKit.PlusZToObjectFrontCorrection, GearModularKit.ResolveForwardCorrection("blowgun", isGearV14Source: true));

            Assert.AreEqual(Quaternion.identity, GearModularKit.ResolveForwardCorrection("Blowgun", isGearV14Source: false));
            Assert.AreEqual(Quaternion.identity, GearModularKit.ResolveForwardCorrection("HarpoonGun", isGearV14Source: false));
            Assert.AreEqual(Quaternion.identity, GearModularKit.ResolveForwardCorrection("Sword", isGearV14Source: true));
            Assert.AreEqual(Quaternion.identity, GearModularKit.ResolveForwardCorrection((string)null, isGearV14Source: true));
        }

        [Test]
        public void TryAssembleHeldGear_returns_false_cleanly_when_provider_or_socket_is_null()
        {
            var host = new GameObject("GearSocketHost");
            _tracked.Add(host);
            var palette = new GearTintPalette(Color.white, Color.gray, Color.black, Color.yellow, Color.cyan, 1.4f);

            Assert.IsFalse(GearModularKit.TryAssembleHeldGear(
                null,
                "gear.sword.iron",
                "Sword",
                isGearV14Source: false,
                "verdant_planet",
                "AetherSteam",
                palette,
                host.transform,
                out var root,
                out var lod1));
            Assert.IsNull(root);
            Assert.IsNull(lod1);

            Assert.IsFalse(GearModularKit.TryAssembleHeldGear(
                null,
                "gear.sword.iron",
                "Sword",
                isGearV14Source: false,
                "verdant_planet",
                "AetherSteam",
                palette,
                null,
                out root,
                out lod1));
            Assert.IsNull(root);
            Assert.IsNull(lod1);
        }
    }
}
