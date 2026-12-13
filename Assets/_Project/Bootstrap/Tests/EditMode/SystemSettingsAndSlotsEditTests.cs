using System;
using System.Collections.Generic;
using System.Reflection;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.Core.Contracts;
using Cosmimera.Lobby;
using Cosmimera.Player;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;
using Object = UnityEngine.Object;

namespace Cosmimera.Bootstrap.Tests
{
    public sealed class SystemSettingsAndSlotsEditTests
    {
        private readonly List<Object> _cleanup = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = _cleanup.Count - 1; i >= 0; i--)
            {
                if (_cleanup[i] != null) Object.DestroyImmediate(_cleanup[i]);
            }
            _cleanup.Clear();
            AudioListener.volume = 1f;
        }

        [Test]
        public void ApplyAudio_RespectsMasterVolumeAndUnfocusedMute()
        {
            UserSettings s = UserSettings.CreateDefault();
            s.SetVolumes(0.6f, 0.5f, 0.4f, 0.3f);
            s.MuteWhenUnfocused = true;

            SystemSettingsApplier.ApplyAudio(s, hasFocus: true);
            Assert.AreEqual(0.6f, AudioListener.volume, 1e-4f);

            SystemSettingsApplier.ApplyAudio(s, hasFocus: false);
            Assert.AreEqual(0f, AudioListener.volume, 1e-4f);

            s.MuteWhenUnfocused = false;
            SystemSettingsApplier.ApplyAudio(s, hasFocus: false);
            Assert.AreEqual(0.6f, AudioListener.volume, 1e-4f);
        }

        [Test]
        public void ApplyAudioBuses_AndAccessibility_PropagatesToRuntimeTargets()
        {
            var host = new GameObject("SettingsTestHost");
            _cleanup.Add(host);
            var camGo = new GameObject("SettingsTestCam");
            _cleanup.Add(camGo);
            Camera cam = camGo.AddComponent<Camera>();

            var bgm = host.AddComponent<BgmPlayer>();
            bgm.Initialize(null, 0.6f);
            var feedback = new CombatFeedback(host, null);
            using var hitFeel = new HitFeelDirector(cam, HitFeelTuning.Default);

            UserSettings s = UserSettings.CreateDefault();
            s.SetVolumes(1f, 0.3f, 0.45f, 0.2f);
            s.Accessibility = new AccessibilitySettings(0.25f, false, 120);

            SystemSettingsApplier.ApplyAudioBuses(s, bgm, feedback);
            SystemSettingsApplier.ApplyAccessibility(s, hitFeel, feedback);

            Assert.AreEqual(0.45f, feedback.SfxVolumeScale, 1e-4f);
            Assert.IsFalse(feedback.HitFlashEnabled);
            Assert.AreEqual(0.25f, hitFeel.ShakeIntensity, 1e-4f);
            feedback.Dispose();
        }

        [Test]
        public void PlayerCameraRig_ApplyCameraSettings_ScalesAndInvertsLookAndValidatesPreconditions()
        {
            var go = new GameObject("CameraRigTest");
            _cleanup.Add(go);
            var rig = go.AddComponent<PlayerCameraRig>();

            rig.ApplyCameraSettings(80f, 2f, invertX: true, invertY: false);
            rig.AddLook(new Vector2(10f, 10f), Vector2.zero, 0f);
            // Default _sensitivityDegrees = 0.12f; with scale=2 and invertX=true -> (-2.4, +2.4).
            float2 pending = (float2)typeof(PlayerCameraRig)
                .GetProperty("PendingLook", BindingFlags.NonPublic | BindingFlags.Instance)
                .GetValue(rig);
            Assert.AreEqual(-2.4f, pending.x, 1e-4f);
            Assert.AreEqual(2.4f, pending.y, 1e-4f);

            Assert.Throws<ContractException>(() => rig.ApplyCameraSettings(40f, 1f, false, false));
            Assert.Throws<ContractException>(() => rig.ApplyCameraSettings(110f, 1f, false, false));
            Assert.Throws<ContractException>(() => rig.ApplyCameraSettings(65f, 0.1f, false, false));
            Assert.Throws<ContractException>(() => rig.ApplyCameraSettings(65f, 5f, false, false));
        }

        [Test]
        public void TryExecuteUnstuck_TeleportsToNearestAnchorEnforcesCooldownAndDuelGuard()
        {
            var go = new GameObject("UnstuckBody");
            _cleanup.Add(go);
            Rigidbody body = go.AddComponent<Rigidbody>();
            body.position = new Vector3(640f, 10f, 0f);

            var anchors = new List<float3>
            {
                new float3(1f, 0f, 0f),
                new float3(0f, 1f, 0f),
            };

            float lastUnstuck = -100f;
            bool blockedDuel = SystemSettingsApplier.TryExecuteUnstuck(
                body, anchors, 640f, _ => 5f, 10f, ref lastUnstuck, inLockedDuel: true);
            Assert.IsFalse(blockedDuel);
            Assert.AreEqual(-100f, lastUnstuck, 1e-4f);

            bool ok = SystemSettingsApplier.TryExecuteUnstuck(
                body, anchors, 640f, _ => 5f, 10f, ref lastUnstuck, inLockedDuel: false);
            Assert.IsTrue(ok);
            Assert.AreEqual(10f, lastUnstuck, 1e-4f);
            Assert.AreEqual(640f + 5f + SphericalUnstuckRules.DefaultClearanceM, body.position.magnitude, 0.05f);
            Assert.Greater(Vector3.Dot(body.position.normalized, Vector3.right), 0.999f);

            // Cooldown blocks immediate second attempt.
            bool onCooldown = SystemSettingsApplier.TryExecuteUnstuck(
                body, anchors, 640f, _ => 5f, 15f, ref lastUnstuck, inLockedDuel: false);
            Assert.IsFalse(onCooldown);

            // Allowed again after 10 s.
            bool afterCooldown = SystemSettingsApplier.TryExecuteUnstuck(
                body, anchors, 640f, _ => 5f, 20.1f, ref lastUnstuck, inLockedDuel: false);
            Assert.IsTrue(afterCooldown);
        }

        [Test]
        public void ApplyInputBindings_RoundTripsOverridesAndResets()
        {
            var asset = ScriptableObject.CreateInstance<InputActionAsset>();
            _cleanup.Add(asset);
            InputActionMap map = asset.AddActionMap("TestMap");
            InputAction jump = map.AddAction("Jump", InputActionType.Button, "<Keyboard>/space");

            jump.ApplyBindingOverride(0, "<Keyboard>/k");
            UserSettings s = UserSettings.CreateDefault();
            SystemSettingsApplier.CaptureInputBindings(s, asset);
            Assert.IsFalse(string.IsNullOrEmpty(s.InputSystemOverridesJson));

            asset.RemoveAllBindingOverrides();
            Assert.AreEqual("<Keyboard>/space", jump.bindings[0].effectivePath);

            SystemSettingsApplier.ApplyInputBindings(s, asset);
            Assert.AreEqual("<Keyboard>/k", jump.bindings[0].effectivePath);

            s.ResetAllBindings();
            SystemSettingsApplier.ApplyInputBindings(s, asset);
            Assert.AreEqual("<Keyboard>/space", jump.bindings[0].effectivePath);
        }
    }
}
