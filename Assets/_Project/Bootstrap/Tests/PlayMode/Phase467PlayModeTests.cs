using System.Collections;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.Lobby;
using Cosmimera.Net;
using Cosmimera.WorldGen;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Cosmimera.Bootstrap.Tests
{
    public sealed class Phase467PlayModeTests
    {
        [UnityTest]
        public IEnumerator P7_01_RuntimePerformanceMonitor_tracks_frames_and_applies_deck_preset()
        {
            var go = new GameObject("PerfMonitorTest");
            RuntimePerformanceMonitor mon = go.AddComponent<RuntimePerformanceMonitor>();
            mon.ApplyPreset(PerformancePreset.SteamDeck800p);
            Assert.That(mon.ActivePreset, Is.EqualTo(PerformancePreset.SteamDeck800p));
            Assert.That(mon.ActiveBudget.TargetFps, Is.EqualTo(40));

            mon.ResetCounters();
            for (int i = 0; i < 8; i++)
            {
                yield return null;
            }

            Assert.That(mon.SampleCount, Is.GreaterThanOrEqualTo(5));
            Assert.That(mon.AverageFps, Is.GreaterThan(0f));
            Assert.That(mon.P95FrameMs, Is.GreaterThan(0f));

            mon.ApplyPreset(PerformancePreset.Desktop60);
            Assert.That(mon.ActiveBudget.TargetFps, Is.EqualTo(60));
            Object.Destroy(go);
            yield return null;
        }

        [UnityTest]
        public IEnumerator P6_02_HeadlessServerBootstrap_accepts_loopback_client()
        {
            var go = new GameObject("HeadlessBootstrapTest");
            HeadlessServerBootstrap server = go.AddComponent<HeadlessServerBootstrap>();
            var cfg = new HeadlessServerConfig("PlayModeDed", 0, 0, RoomGameMode.CoOp, "verdant_planet", 321UL, 4);
            server.StartServer(cfg, "demo-v1");
            Assert.That(server.Host, Is.Not.Null);
            Assert.That(server.Host.BoundPort, Is.GreaterThan(0));

            var req = new HandshakeRequest("Tester", NetRoomInfo.CurrentProtocolVersion, RunPlanner.GeneratorVersion, "demo-v1");
            Assert.That(NetRoomClient.TryConnect("127.0.0.1", server.Host.BoundPort, req, out NetRoomClient client, out string err), Is.True, err);
            using (client)
            {
                for (int i = 0; i < 30 && !client.HandshakeCompleted; i++)
                {
                    client.Poll();
                    yield return null;
                }

                Assert.That(client.HandshakeCompleted, Is.True);
                Assert.That(client.Handshake.Accepted, Is.True);
                Assert.That(client.Handshake.PlanetSeed, Is.EqualTo(321UL));
            }

            Object.Destroy(go);
            yield return null;
        }
    }
}
