using System.Collections;
using System.Collections.Generic;
using Cosmimera.Bootstrap.Demo;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.TestTools;

namespace Cosmimera.Bootstrap.Tests
{
    // REQ: combat-feel.md#地城氛圍 — 擊倒爆散、掉落彈跳噴灑、房間入口視野收窄.
    public sealed class DungeonFeelTests
    {
        // Tilted on purpose: on the planet "up" is never the world axis.
        private static readonly float3 Up = math.normalize(new float3(0.4f, 0.8f, -0.45f));
        private static readonly float3 Ground = Up * 640f;

        private GameObject _host;
        private CombatFeedback _feedback;
        private readonly List<Object> _owned = new List<Object>();

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            _feedback?.Dispose();
            _feedback = null;
            if (_host != null)
            {
                Object.Destroy(_host);
            }

            foreach (Object o in _owned)
            {
                if (o != null)
                {
                    Object.Destroy(o);
                }
            }

            _owned.Clear();
            yield return null;
        }

        [UnityTest]
        public IEnumerator Loot_chips_hop_out_and_come_to_rest_on_the_ground_then_fade()
        {
            Setup();
            float3 forward = math.normalize(math.cross(Up, new float3(0f, 0f, 1f)));
            _feedback.ShowLootSpray(Ground, forward, Up, 0.6f, 4, Color.yellow);
            List<Transform> chips = Shards();
            Assert.That(chips.Count, Is.EqualTo(4));

            float maxHeight = 0f;
            for (float t = 0f; t < 1.6f; t += 0.05f)
            {
                yield return Step(0.05f);
                foreach (Transform c in chips)
                {
                    float h = math.dot((float3)c.position - Ground, Up);
                    maxHeight = math.max(maxHeight, h);
                    Assert.That(h, Is.GreaterThan(-1e-3f), "a chip sank below the ground plane");
                }
            }

            Assert.That(maxHeight, Is.GreaterThan(0.6f), "chips should hop, not slide");
            foreach (Transform c in chips)
            {
                Assert.That(math.dot((float3)c.position - Ground, Up), Is.LessThan(0.05f), "chips rest on the ground");
                Assert.That(math.distance((float3)c.position, Ground), Is.LessThan(4f), "spray stays near the body");
            }

            yield return Step(0.45f);
            Assert.That(Shards().Count, Is.Zero, "chips fade out");
        }

        [UnityTest]
        public IEnumerator Knockout_burst_flies_outward_and_is_gone_within_a_second()
        {
            Setup();
            _feedback.ShowKnockoutBurst(Ground, math.normalize(math.cross(Up, new float3(1f, 0f, 0f))), Up, 0.8f,
                Color.cyan);
            List<Transform> shards = Shards();
            Assert.That(shards.Count, Is.EqualTo(16));
            yield return Step(0.3f);
            float3 center = Ground + Up * 0.48f;
            int far = 0;
            foreach (Transform s in shards)
            {
                far += math.distance((float3)s.position, center) > 0.5f ? 1 : 0;
            }

            Assert.That(far, Is.GreaterThanOrEqualTo(14), "shards spread out from the body");
            yield return Step(0.7f);
            Assert.That(Shards().Count, Is.Zero);
        }

        [UnityTest]
        public IEnumerator Entering_a_room_narrows_the_fog_briefly_then_restores_it()
        {
            var camGo = new GameObject("Cam");
            _owned.Add(camGo);
            Camera cam = camGo.AddComponent<Camera>();
            var sunGo = new GameObject("Sun");
            _owned.Add(sunGo);
            Light sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            _host = new GameObject("Mood");
            DungeonAtmosphere mood = _host.AddComponent<DungeonAtmosphere>();
            DungeonMood look = DungeonMood.For("cave");
            mood.Configure(cam, sun, camGo.transform, look);
            mood.SetInside(true);
            yield return new WaitForSecondsRealtime(0.8f);
            Assert.That(RenderSettings.fogEndDistance, Is.EqualTo(look.FogEndM).Within(0.01f));

            mood.NarrowView();
            yield return new WaitForSecondsRealtime(0.17f);
            float narrowed = RenderSettings.fogEndDistance;
            Assert.That(narrowed, Is.LessThan(look.FogEndM * 0.75f));
            Assert.That(RenderSettings.fogStartDistance, Is.LessThan(narrowed));

            yield return new WaitForSecondsRealtime(1.1f);
            Assert.That(RenderSettings.fogEndDistance, Is.EqualTo(look.FogEndM).Within(0.01f));
        }

        private void Setup()
        {
            _host = new GameObject("Feedback");
            _feedback = new CombatFeedback(_host);
        }

        // Drives the pool directly: frame timing in batch mode is too uneven to integrate bounces against.
        private IEnumerator Step(float seconds)
        {
            const float dt = 1f / 60f;
            for (float t = 0f; t < seconds; t += dt)
            {
                _feedback.Update(dt, System.Array.Empty<Cosmimera.Combat.ActiveFieldSnapshot>(), default);
            }

            yield return null;
        }

        private List<Transform> Shards()
        {
            var list = new List<Transform>();
            foreach (Transform c in _host.transform)
            {
                if (c.name == "CombatShardVfx" && c.gameObject.activeSelf)
                {
                    list.Add(c);
                }
            }

            return list;
        }
    }
}
