using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Cosmimera.Bootstrap.Demo;

namespace Cosmimera.Bootstrap.Tests
{
    public sealed class PropModularKitTests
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
        public void StreamForFamily_routes_all_three_streams_correctly()
        {
            Assert.AreEqual(PropModularStream.TrackA_Modular, PropModularKit.StreamForFamily("Machine"));
            Assert.AreEqual(PropModularStream.TrackA_Modular, PropModularKit.StreamForFamily("Furniture"));
            Assert.AreEqual(PropModularStream.TrackA_Modular, PropModularKit.StreamForFamily("Lamp"));
            Assert.AreEqual(PropModularStream.Parametric_Vessel, PropModularKit.StreamForFamily("Vessel"));
            Assert.AreEqual(PropModularStream.StaticPool_Grammar, PropModularKit.StreamForFamily("Device"));
            Assert.AreEqual(PropModularStream.StaticPool_Grammar, PropModularKit.StreamForFamily("Document"));
        }

        [Test]
        public void Glow_whitelist_enforces_Q_A28_and_damage_attenuation()
        {
            Assert.AreEqual(1.0f, PropModularKit.ComputeGlowFactor("Light", "Lantern", 0f), 1e-4f);
            Assert.AreEqual(0.2f, PropModularKit.ComputeGlowFactor("Machine", "Forge", 1f), 1e-4f);
            Assert.AreEqual(1.0f, PropModularKit.ComputeGlowFactor("Device", "Terminal", 0f), 1e-4f);
            Assert.AreEqual(0.0f, PropModularKit.ComputeGlowFactor("Machine", "Anvil", 0f), 1e-4f);
            Assert.AreEqual(0.0f, PropModularKit.ComputeGlowFactor("Furniture", "Table", 0f), 1e-4f);
        }

        [Test]
        public void Sink_and_EndSlot_rules_match_PA23_and_ObjectCatalog()
        {
            Assert.AreEqual(PropModularKit.FlatSinkM, PropModularKit.ComputeSinkM(0.10f, false), 1e-4f);
            Assert.AreEqual(PropModularKit.DefaultSinkM, PropModularKit.ComputeSinkM(0.60f, false), 1e-4f);
            Assert.AreEqual(PropModularKit.GroundedSinkM, PropModularKit.ComputeSinkM(1.50f, true), 1e-4f);

            Assert.AreEqual(-1, PropModularKit.EndSlotForFamily("Lamp"));
            Assert.AreEqual(2, PropModularKit.EndSlotForFamily("Vessel"));
            Assert.AreEqual(4, PropModularKit.EndSlotForFamily("Machine"));
        }

        [Test]
        public void TryAssembleProp_returns_false_cleanly_when_provider_is_null()
        {
            var host = new GameObject("PropHost");
            _tracked.Add(host);
            var palette = new PropTintPalette(Color.white, Color.gray, Color.yellow, 1.4f);

            Assert.IsFalse(PropModularKit.TryAssembleProp(null, "props.machine.forge", "Machine", "Forge", "verdant_planet", "AetherSteam", 1.2f, 0f, true, palette, host.transform, out var root, out var lod1));
            Assert.IsNull(root);
            Assert.IsNull(lod1);
        }
    }
}
