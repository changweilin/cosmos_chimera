using System;
using System.IO;
using Cosmimera.Core.Contracts;
using Cosmimera.Lobby;
using NUnit.Framework;
using Unity.Mathematics;

namespace Cosmimera.Lobby.Tests
{
    public sealed class UserSettingsAndUnstuckTests
    {
        private string _tempDir;

        [SetUp]
        public void SetUp()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "cosmimera_settings_tests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
        }

        [TearDown]
        public void TearDown()
        {
            if (!string.IsNullOrEmpty(_tempDir) && Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, recursive: true);
            }
        }

        [Test]
        public void UserSettings_ClampsValuesAndRoundTripsThroughDisk()
        {
            UserSettings s = UserSettings.CreateDefault(PerformancePreset.SteamDeck800p);
            s.DisplayMode = DisplayMode.Windowed;
            s.SetResolution(1280, 800);
            s.SetTargetFps(40);
            s.SetFieldOfView(120f);
            s.SetCameraSensitivity(5f);
            s.SetVolumes(1.5f, -0.2f, 0.5f, float.NaN);
            s.SetLocale("ja");
            s.SetActiveSaveSlot(99);
            s.InvertCameraY = true;
            s.ProHudEnabled = true;
            s.PhotosensitivityNoticeAccepted = true;
            s.Accessibility = new AccessibilitySettings(0.4f, false, 125);
            s.SetBindingOverride("Jump", "<Gamepad>/buttonSouth");

            Assert.AreEqual(95f, s.FieldOfViewDeg, 1e-4f);
            Assert.AreEqual(3f, s.CameraSensitivity, 1e-4f);
            Assert.AreEqual(1f, s.MasterVolume, 1e-4f);
            Assert.AreEqual(0f, s.BgmVolume, 1e-4f);
            Assert.AreEqual(0.5f, s.SfxVolume, 1e-4f);
            Assert.AreEqual(0.8f, s.AmbientVolume, 1e-4f);
            Assert.AreEqual(2, s.ActiveSaveSlot);

            string path = Path.Combine(_tempDir, "settings.json");
            s.Save(path);

            UserSettings loaded = UserSettings.Load(path);
            Assert.AreEqual(DisplayMode.Windowed, loaded.DisplayMode);
            Assert.AreEqual(1280, loaded.ResolutionWidth);
            Assert.AreEqual(800, loaded.ResolutionHeight);
            Assert.AreEqual(40, loaded.TargetFps);
            Assert.AreEqual("ja", loaded.LocaleCode);
            Assert.IsTrue(loaded.InvertCameraY);
            Assert.IsTrue(loaded.ProHudEnabled);
            Assert.IsTrue(loaded.PhotosensitivityNoticeAccepted);
            Assert.AreEqual(125, loaded.Accessibility.UiTextScalePercent);
            Assert.AreEqual("<Gamepad>/buttonSouth", loaded.BindingOverrides["Jump"]);

            loaded.ResetAllBindings();
            Assert.AreEqual(0, loaded.BindingOverrides.Count);
        }

        [Test]
        public void UserSettings_CorruptJsonFallsBackToDefaults()
        {
            UserSettings recovered = UserSettings.FromJson("{ broken json", PerformancePreset.LowSpec);
            Assert.NotNull(recovered);
            Assert.AreEqual(PerformancePreset.LowSpec, recovered.PerformancePreset);
            Assert.AreEqual("zh-TW", recovered.LocaleCode);
        }

        [Test]
        public void GamepadGlyphResolver_DetectsMajorControllerBrands()
        {
            Assert.AreEqual(GamepadGlyphStyle.SteamDeck, GamepadGlyphResolver.Resolve(GamepadGlyphStyle.Auto, "Xbox", isSteamDeck: true));
            Assert.AreEqual(GamepadGlyphStyle.PlayStation, GamepadGlyphResolver.Resolve(GamepadGlyphStyle.Auto, "DualSense Wireless Controller", false));
            Assert.AreEqual(GamepadGlyphStyle.Nintendo, GamepadGlyphResolver.Resolve(GamepadGlyphStyle.Auto, "Nintendo Switch Pro Controller", false));
            Assert.AreEqual(GamepadGlyphStyle.Xbox, GamepadGlyphResolver.Resolve(GamepadGlyphStyle.Auto, "XInput Controller", false));
            Assert.AreEqual(GamepadGlyphStyle.PlayStation, GamepadGlyphResolver.Resolve(GamepadGlyphStyle.PlayStation, "XInput", false));

            Assert.AreEqual("✕", GamepadGlyphResolver.FaceButtonLabel(GamepadGlyphStyle.PlayStation, 0));
            Assert.AreEqual("B", GamepadGlyphResolver.FaceButtonLabel(GamepadGlyphStyle.Nintendo, 0));
            Assert.AreEqual("A", GamepadGlyphResolver.FaceButtonLabel(GamepadGlyphStyle.Xbox, 0));
        }

        [Test]
        public void SphericalUnstuckRules_PicksNearestAnchorAndEnforcesCooldown()
        {
            var anchors = new[]
            {
                new float3(0f, 1f, 0f),
                new float3(0f, -1f, 0f),
                new float3(1f, 0f, 0f),
            };

            float3 nearest = SphericalUnstuckRules.FindNearestSafeAnchor(new float3(0.9f, 0.2f, 0f), anchors);
            Assert.Greater(math.dot(nearest, new float3(1f, 0f, 0f)), 0.999f);

            float3 pos = SphericalUnstuckRules.ComputeSafePosition(nearest, 640f, 12.5f);
            Assert.AreEqual(640f + 12.5f + SphericalUnstuckRules.DefaultClearanceM, math.length(pos), 1e-3f);

            Assert.IsTrue(SphericalUnstuckRules.CanUnstuck(0f, -1f, inLockedDuel: false));
            Assert.IsFalse(SphericalUnstuckRules.CanUnstuck(5f, 0f, inLockedDuel: false));
            Assert.IsTrue(SphericalUnstuckRules.CanUnstuck(10f, 0f, inLockedDuel: false));
            Assert.IsFalse(SphericalUnstuckRules.CanUnstuck(25f, 0f, inLockedDuel: true));

            Assert.Throws<ContractException>(() =>
                SphericalUnstuckRules.FindNearestSafeAnchor(float3.zero, anchors));
        }
    }
}
