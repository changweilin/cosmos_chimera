using System.Collections;
using System.Collections.Generic;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.Bootstrap.Demo.UI;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.TestTools;

namespace Cosmimera.Bootstrap.Tests
{
    public sealed class Phase2PresentationPlayModeTests
    {
        [UnityTest]
        public IEnumerator HitFeelDirector_shake_intensity_clamps_to_zero_one()
        {
            var go = new GameObject("HitFeelAccessibilityTestCam");
            Camera cam = go.AddComponent<Camera>();
            using (var director = new HitFeelDirector(cam, HitFeelTuning.Default))
            {
                Assert.That(director.ShakeIntensity, Is.EqualTo(1f));
                director.ShakeIntensity = -0.5f;
                Assert.That(director.ShakeIntensity, Is.EqualTo(0f));
                director.ShakeIntensity = 2.5f;
                Assert.That(director.ShakeIntensity, Is.EqualTo(1f));
                director.ShakeIntensity = 0.4f;
                Assert.That(director.ShakeIntensity, Is.EqualTo(0.4f).Within(1e-5f));
                director.PlayEnvironmentShake(0.2f);
                director.ShakeIntensity = 0f;
                yield return null;
            }

            Object.Destroy(go);
            yield return null;
        }

        [UnityTest]
        public IEnumerator CombatFeedback_windup_telegraphs_pool_and_clear_and_flash_toggles()
        {
            var host = new GameObject("CombatFeedbackTelegraphTestHost");
            using (var feedback = new CombatFeedback(host))
            {
                Assert.That(feedback.HitFlashEnabled, Is.True);
                feedback.HitFlashEnabled = false;
                Assert.That(feedback.HitFlashEnabled, Is.False);

                var snaps = new List<CombatFeedback.WindupTelegraphSnapshot>
                {
                    new CombatFeedback.WindupTelegraphSnapshot(new float3(0f, 640f, 0f), new float3(0f, 1f, 0f), 3.5f, 0.5f, true),
                    new CombatFeedback.WindupTelegraphSnapshot(new float3(640f, 0f, 0f), new float3(1f, 0f, 0f), 1.8f, 0.8f, false),
                };

                feedback.SyncWindupTelegraphs(snaps);
                Assert.That(feedback.ActiveWindupTelegraphCount, Is.EqualTo(2));
                yield return null;

                snaps.Clear();
                snaps.Add(new CombatFeedback.WindupTelegraphSnapshot(new float3(640f, 0f, 0f),
                    new float3(1f, 0f, 0f), 2.5f, 0f, true, terrain: true));
                feedback.SyncWindupTelegraphs(snaps);
                Transform ring = host.transform.Find("CombatWindupTelegraphRing");
                Assert.That(ring.localScale.x, Is.EqualTo(5f), "whole danger area visible from the first frame");
                Assert.That(ring.up.x, Is.EqualTo(1f).Within(0.001f));
                snaps[0] = new CombatFeedback.WindupTelegraphSnapshot(new float3(640f, 0f, 0f),
                    new float3(1f, 0f, 0f), 2.5f, 1f, true, terrain: true, safe: true);
                feedback.SyncWindupTelegraphs(snaps);
                Color safe = ring.GetComponent<Renderer>().sharedMaterial.color;
                Assert.That(safe.b, Is.GreaterThan(safe.r));
                snaps.Clear();
                feedback.SyncWindupTelegraphs(snaps);
                Assert.That(feedback.ActiveWindupTelegraphCount, Is.EqualTo(0));
            }

            Object.Destroy(host);
            yield return null;
        }

        [UnityTest]
        public IEnumerator Terrain_warning_keeps_footprint_and_timing_with_sparse_frames_and_no_flash()
        {
            var host = new GameObject("SparseTerrainWarning");
            try
            {
                using var feedback = new CombatFeedback(host) { HitFlashEnabled = false };
                var up = math.normalize(new float3(1, -2, 3));
                var center = up * 640f;
                var snaps = new CombatFeedback.WindupTelegraphSnapshot[2];
                float previous = 0f;
                float renderedRed = 0f;
                // Sample a missed frame in the middle of a 10 fps presentation.
                for (int ms = 0; ms < 1500; ms += 100)
                {
                    if (ms == 700) continue;
                    snaps[0] = new CombatFeedback.WindupTelegraphSnapshot(center, up, 2.5f, ms / 1500f, true, terrain: true);
                    snaps[1] = new CombatFeedback.WindupTelegraphSnapshot(center + new float3(3, 0, -1),
                        up, 0.65f, 1f, false, terrain: true, safe: true);
                    feedback.SyncWindupTelegraphs(snaps);
                    yield return null;
                    Assert.That(feedback.ActiveWindupTelegraphCount, Is.EqualTo(2));
                    Transform danger = host.transform.Find("CombatWindupTelegraphRing");
                    Assert.That(danger.localScale.x, Is.EqualTo(5f));
                    Assert.That(math.distance((float3)danger.position, center), Is.LessThan(0.001f));
                    Assert.That(math.dot((float3)danger.up, up), Is.GreaterThan(0.999f));
                    Color color = danger.GetComponent<Renderer>().sharedMaterial.color;
                    Assert.That(color.r, Is.GreaterThan(color.b));
                    Assert.That(color.a, Is.GreaterThan(previous));
                    previous = color.a;
                    if (ms is 0 or 800 or 1400 && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                    {
                        float red = RenderWarning(snaps[0], snaps[1], ms);
                        Assert.That(red, Is.GreaterThan(renderedRed), "visible urgency must increase on screen");
                        renderedRed = red;
                    }
                }
            }
            finally
            {
                Object.Destroy(host);
            }
        }

        private static float RenderWarning(CombatFeedback.WindupTelegraphSnapshot danger,
            CombatFeedback.WindupTelegraphSnapshot refuge, int ms)
        {
            var camera = new GameObject("WarningCapture").AddComponent<Camera>();
            camera.enabled = false;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.gray;
            float3 right = math.normalize(refuge.Center - danger.Center);
            float3 forward = math.cross(right, danger.Up);
            camera.transform.position = danger.Center + danger.Up * 5f - forward * 6f;
            camera.transform.LookAt(danger.Center, danger.Up);
            var previous = RenderTexture.active;
            var target = RenderTexture.GetTemporary(640, 360, 24);
            var pixels = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            try
            {
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                pixels.Apply();
                System.IO.Directory.CreateDirectory("Logs/P3-63");
                System.IO.File.WriteAllBytes($"Logs/P3-63/warning-{ms}.png", pixels.EncodeToPNG());
                Vector3 safe = camera.WorldToViewportPoint(refuge.Center);
                Color blue = pixels.GetPixelBilinear(safe.x, safe.y);
                Color red = pixels.GetPixelBilinear(0.5f, 0.5f);
                Assert.That(blue.b, Is.GreaterThan(blue.r));
                Assert.That(red.r, Is.GreaterThan(red.b));
                return red.r;
            }
            finally
            {
                camera.targetTexture = null;
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(pixels);
                Object.Destroy(camera.gameObject);
            }
        }

        [UnityTest]
        public IEnumerator GameHudView_dual_character_hp_shows_both_bars_and_hides_cleanly()
        {
            var host = new GameObject("DualHudTestHost");
            using (var hud = new GameHudView(() => { }, host.transform))
            {
                hud.SetVisible(true);
                hud.SetDualCharacterHp(new GameHudView.DualCharacterHpDisplay(
                    visible: true,
                    leadName: "葉澄希",
                    leadHp: 180,
                    leadMaxHp: 200,
                    followerName: "羅恩",
                    followerHp: 145,
                    followerMaxHp: 190,
                    reserveCount: 2));
                yield return null;

                Assert.That(hud.DualCharacterHpVisibleForTests, Is.True);
                Assert.That(hud.DualLeadHpTextForTests, Does.Contain("葉澄希"));
                Assert.That(hud.DualLeadHpTextForTests, Does.Contain("180/200"));
                Assert.That(hud.DualFollowerHpTextForTests, Does.Contain("羅恩"));
                Assert.That(hud.DualFollowerHpTextForTests, Does.Contain("145/190"));

                hud.SetDualCharacterHp(default);
                yield return null;
                Assert.That(hud.DualCharacterHpVisibleForTests, Is.False);
            }

            Object.Destroy(host);
            yield return null;
        }
    }
}
