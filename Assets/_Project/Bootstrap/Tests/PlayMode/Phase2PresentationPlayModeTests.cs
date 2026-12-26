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
