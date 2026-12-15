using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using Cosmimera.Core.Contracts;
using Cosmimera.Lobby;
using NUnit.Framework;

namespace Cosmimera.Lobby.Tests
{
    /// <summary>
    /// Pure .NET EditMode unit tests verifying the hand-written JSON serializer,
    /// deserializer, and <c>JsonReader</c> inside <see cref="UserSettings"/> (Wave 5 / Review C).
    /// </summary>
    /// <remarks>
    /// Pre: zero engine runtime dependencies; uses only .NET BCL and NUnit.
    /// Post: verifies round-trip fidelity, culture invariance, escaping, unknown-field skipping,
    /// missing-field defaults, corrupt-input fallback, and numeric clamping.
    /// Side effects: creates and removes an isolated temporary directory for disk I/O tests.
    /// </remarks>
    public sealed class UserSettingsPureJsonTests
    {
        private string _tempDir;

        /// <summary>Creates an isolated temporary directory for atomic Save/Load tests.</summary>
        /// <remarks>Pre: none. Post: _tempDir exists on disk. Side effects: creates directory.</remarks>
        [SetUp]
        public void SetUp()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "cosmimera_pure_json_tests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
        }

        /// <summary>Removes the temporary directory created during <see cref="SetUp"/>.</summary>
        /// <remarks>Pre: none. Post: _tempDir deleted if present. Side effects: deletes files on disk.</remarks>
        [TearDown]
        public void TearDown()
        {
            if (!string.IsNullOrEmpty(_tempDir) && Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, recursive: true);
            }
        }

        /// <summary>Verifies default settings round-trip losslessly through ToJson and FromJson.</summary>
        /// <remarks>Pre: none. Post: all 27 serialized fields match default values. Side effects: none.</remarks>
        [Test]
        public void ToJson_FromJson_DefaultSettingsRoundTrip_PreservesAllFields()
        {
            UserSettings original = UserSettings.CreateDefault(PerformancePreset.Desktop60);
            string json = original.ToJson();

            Assert.IsNotNull(json);
            Assert.IsTrue(json.StartsWith("{", StringComparison.Ordinal));
            Assert.IsTrue(json.EndsWith("}", StringComparison.Ordinal));
            StringAssert.Contains("\"version\": 1", json);

            UserSettings restored = UserSettings.FromJson(json, PerformancePreset.LowSpec);

            Assert.IsNotNull(restored);
            Assert.AreEqual(DisplayMode.FullscreenWindow, restored.DisplayMode);
            Assert.AreEqual(0, restored.ResolutionWidth);
            Assert.AreEqual(0, restored.ResolutionHeight);
            Assert.AreEqual(0, restored.TargetFps);
            Assert.IsTrue(restored.VSyncEnabled);
            Assert.AreEqual(PerformancePreset.Desktop60, restored.PerformancePreset);
            Assert.AreEqual(65f, restored.FieldOfViewDeg, 1e-5f);
            Assert.IsFalse(restored.ProHudEnabled);
            Assert.AreEqual(1f, restored.CameraSensitivity, 1e-5f);
            Assert.IsFalse(restored.InvertCameraX);
            Assert.IsFalse(restored.InvertCameraY);
            Assert.AreEqual(1f, restored.MasterVolume, 1e-5f);
            Assert.AreEqual(0.8f, restored.BgmVolume, 1e-5f);
            Assert.AreEqual(1f, restored.SfxVolume, 1e-5f);
            Assert.AreEqual(0.8f, restored.AmbientVolume, 1e-5f);
            Assert.IsTrue(restored.MuteWhenUnfocused);
            Assert.AreEqual(1f, restored.Accessibility.ShakeIntensity, 1e-5f);
            Assert.IsTrue(restored.Accessibility.HitFlashEnabled);
            Assert.AreEqual(100, restored.Accessibility.UiTextScalePercent);
            Assert.AreEqual(GamepadGlyphStyle.Auto, restored.GlyphStyle);
            Assert.AreEqual(string.Empty, restored.InputSystemOverridesJson);
            Assert.AreEqual(0, restored.BindingOverrides.Count);
            Assert.AreEqual("zh-TW", restored.LocaleCode);
            Assert.IsFalse(restored.PhotosensitivityNoticeAccepted);
            Assert.AreEqual(0, restored.ActiveSaveSlot);
        }

        /// <summary>Verifies fully customized settings round-trip accurately across all field types.</summary>
        /// <remarks>Pre: none. Post: every customized property survives serialization and parsing. Side effects: none.</remarks>
        [Test]
        public void ToJson_FromJson_FullyPopulatedSettings_PreservesAllCustomValues()
        {
            UserSettings original = UserSettings.CreateDefault(PerformancePreset.SteamDeck800p);
            original.DisplayMode = DisplayMode.ExclusiveFullscreen;
            original.SetResolution(3840, 2160);
            original.SetTargetFps(144);
            original.VSyncEnabled = false;
            original.SetFieldOfView(82.5f);
            original.ProHudEnabled = true;
            original.SetCameraSensitivity(2.125f);
            original.InvertCameraX = true;
            original.InvertCameraY = true;
            original.SetVolumes(0.95f, 0.45f, 0.72f, 0.33f);
            original.MuteWhenUnfocused = false;
            original.Accessibility = new AccessibilitySettings(0.65f, false, 130);
            original.GlyphStyle = GamepadGlyphStyle.PlayStation;
            original.InputSystemOverridesJson = "{\"maps\":[{\"name\":\"Player\",\"bindings\":[]}]}";
            original.SetBindingOverride("Jump", "<Keyboard>/space");
            original.SetBindingOverride("Dash", "<Gamepad>/rightTrigger");
            original.SetBindingOverride("Interact", "<Keyboard>/e");
            original.SetLocale("en");
            original.PhotosensitivityNoticeAccepted = true;
            original.SetActiveSaveSlot(2);

            string json = original.ToJson();
            UserSettings restored = UserSettings.FromJson(json, PerformancePreset.LowSpec);

            Assert.AreEqual(DisplayMode.ExclusiveFullscreen, restored.DisplayMode);
            Assert.AreEqual(3840, restored.ResolutionWidth);
            Assert.AreEqual(2160, restored.ResolutionHeight);
            Assert.AreEqual(144, restored.TargetFps);
            Assert.IsFalse(restored.VSyncEnabled);
            Assert.AreEqual(PerformancePreset.SteamDeck800p, restored.PerformancePreset);
            Assert.AreEqual(82.5f, restored.FieldOfViewDeg, 1e-4f);
            Assert.IsTrue(restored.ProHudEnabled);
            Assert.AreEqual(2.125f, restored.CameraSensitivity, 1e-4f);
            Assert.IsTrue(restored.InvertCameraX);
            Assert.IsTrue(restored.InvertCameraY);
            Assert.AreEqual(0.95f, restored.MasterVolume, 1e-4f);
            Assert.AreEqual(0.45f, restored.BgmVolume, 1e-4f);
            Assert.AreEqual(0.72f, restored.SfxVolume, 1e-4f);
            Assert.AreEqual(0.33f, restored.AmbientVolume, 1e-4f);
            Assert.IsFalse(restored.MuteWhenUnfocused);
            Assert.AreEqual(0.65f, restored.Accessibility.ShakeIntensity, 1e-4f);
            Assert.IsFalse(restored.Accessibility.HitFlashEnabled);
            Assert.AreEqual(130, restored.Accessibility.UiTextScalePercent);
            Assert.AreEqual(GamepadGlyphStyle.PlayStation, restored.GlyphStyle);
            Assert.AreEqual("{\"maps\":[{\"name\":\"Player\",\"bindings\":[]}]}", restored.InputSystemOverridesJson);
            Assert.AreEqual(3, restored.BindingOverrides.Count);
            Assert.AreEqual("<Keyboard>/space", restored.BindingOverrides["Jump"]);
            Assert.AreEqual("<Gamepad>/rightTrigger", restored.BindingOverrides["Dash"]);
            Assert.AreEqual("<Keyboard>/e", restored.BindingOverrides["Interact"]);
            Assert.AreEqual("en", restored.LocaleCode);
            Assert.IsTrue(restored.PhotosensitivityNoticeAccepted);
            Assert.AreEqual(2, restored.ActiveSaveSlot);
        }

        /// <summary>Verifies float serialization and parsing stay InvariantCulture under comma-decimal locales.</summary>
        /// <remarks>Pre: none. Post: decimal dot emitted and parsed accurately under de-DE culture. Side effects: temporarily changes and restores thread culture.</remarks>
        [Test]
        public void ToJson_FromJson_InvariantCultureFloats_WorksUnderCommaDecimalCulture()
        {
            CultureInfo prevCulture = Thread.CurrentThread.CurrentCulture;
            CultureInfo prevUiCulture = Thread.CurrentThread.CurrentUICulture;
            try
            {
                CultureInfo german = CultureInfo.GetCultureInfo("de-DE");
                Thread.CurrentThread.CurrentCulture = german;
                Thread.CurrentThread.CurrentUICulture = german;

                UserSettings settings = UserSettings.CreateDefault();
                settings.SetFieldOfView(72.5f);
                settings.SetCameraSensitivity(1.75f);
                settings.SetVolumes(0.625f, 0.375f, 0.875f, 0.125f);
                settings.Accessibility = new AccessibilitySettings(0.55f, true, 115);

                string json = settings.ToJson();
                StringAssert.Contains("\"fov\": 72.5", json);
                StringAssert.Contains("\"cam_sens\": 1.75", json);
                StringAssert.DoesNotContain("72,5", json);
                StringAssert.DoesNotContain("1,75", json);

                UserSettings roundTripped = UserSettings.FromJson(json);
                Assert.AreEqual(72.5f, roundTripped.FieldOfViewDeg, 1e-5f);
                Assert.AreEqual(1.75f, roundTripped.CameraSensitivity, 1e-5f);
                Assert.AreEqual(0.625f, roundTripped.MasterVolume, 1e-5f);
                Assert.AreEqual(0.375f, roundTripped.BgmVolume, 1e-5f);
                Assert.AreEqual(0.875f, roundTripped.SfxVolume, 1e-5f);
                Assert.AreEqual(0.125f, roundTripped.AmbientVolume, 1e-5f);
                Assert.AreEqual(0.55f, roundTripped.Accessibility.ShakeIntensity, 1e-5f);

                const string sciJson =
                    "{\"version\":1,\"fov\":6.55e+1,\"cam_sens\":1.5e0,\"vol_master\":5.0E-1,\"vol_bgm\":2.5e-1,\"vol_sfx\":1E0,\"vol_ambient\":0.0e0}";
                UserSettings sciParsed = UserSettings.FromJson(sciJson);
                Assert.AreEqual(65.5f, sciParsed.FieldOfViewDeg, 1e-4f);
                Assert.AreEqual(1.5f, sciParsed.CameraSensitivity, 1e-4f);
                Assert.AreEqual(0.5f, sciParsed.MasterVolume, 1e-4f);
                Assert.AreEqual(0.25f, sciParsed.BgmVolume, 1e-4f);
                Assert.AreEqual(1.0f, sciParsed.SfxVolume, 1e-4f);
                Assert.AreEqual(0.0f, sciParsed.AmbientVolume, 1e-4f);
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = prevCulture;
                Thread.CurrentThread.CurrentUICulture = prevUiCulture;
            }
        }

        /// <summary>Verifies JSON string escaping, control characters, and Unicode \uXXXX decoding.</summary>
        /// <remarks>Pre: none. Post: escaped control chars and Unicode code units round-trip identically. Side effects: none.</remarks>
        [Test]
        public void ToJson_FromJson_StringEscapesAndUnicode_RoundTripCorrectly()
        {
            const string specialPayload = "quote:\" slash:\\ bs:\b ff:\f nl:\n cr:\r tab:\t ctrl:\u0001\u001f CJK:宙獸キメラ";
            UserSettings settings = UserSettings.CreateDefault();
            settings.InputSystemOverridesJson = specialPayload;
            settings.SetBindingOverride("Action\"\\\t1", "<Keyboard>/\u0041\nLine2");

            string json = settings.ToJson();
            StringAssert.Contains("\\\"", json);
            StringAssert.Contains("\\\\", json);
            StringAssert.Contains("\\b", json);
            StringAssert.Contains("\\f", json);
            StringAssert.Contains("\\n", json);
            StringAssert.Contains("\\r", json);
            StringAssert.Contains("\\t", json);
            StringAssert.Contains("\\u0001", json);
            StringAssert.Contains("\\u001f", json);

            UserSettings roundTripped = UserSettings.FromJson(json);
            Assert.AreEqual(specialPayload, roundTripped.InputSystemOverridesJson);
            Assert.AreEqual("<Keyboard>/A\nLine2", roundTripped.BindingOverrides["Action\"\\\t1"]);

            const string escapedUnicodeJson =
                "{\"version\":1,\"input_overrides_json\":\"path\\/dir\\u0020\\u5b99\\u7378\\u0041\",\"locale\":\"\\u006a\\u0061\"}";
            UserSettings decoded = UserSettings.FromJson(escapedUnicodeJson);
            Assert.AreEqual("path/dir 宙獸A", decoded.InputSystemOverridesJson);
            Assert.AreEqual("ja", decoded.LocaleCode);
        }

        /// <summary>Verifies booleans, null strings, null arrays, mismatched array lengths, and empty entries.</summary>
        /// <remarks>Pre: none. Post: null/empty entries handled without exception and valid pairs preserved. Side effects: none.</remarks>
        [Test]
        public void FromJson_BooleansNullStringsAndStringArrays_HandledCorrectly()
        {
            const string nullFieldsJson =
                "{" +
                "\"version\": 1," +
                "\"vsync\": false," +
                "\"pro_hud\": true," +
                "\"inv_x\": true," +
                "\"inv_y\": false," +
                "\"mute_unfocused\": false," +
                "\"hit_flash\": false," +
                "\"notice_accepted\": true," +
                "\"input_overrides_json\": null," +
                "\"locale\": null," +
                "\"override_keys\": null," +
                "\"override_vals\": null" +
                "}";

            UserSettings parsedNulls = UserSettings.FromJson(nullFieldsJson);
            Assert.IsFalse(parsedNulls.VSyncEnabled);
            Assert.IsTrue(parsedNulls.ProHudEnabled);
            Assert.IsTrue(parsedNulls.InvertCameraX);
            Assert.IsFalse(parsedNulls.InvertCameraY);
            Assert.IsFalse(parsedNulls.MuteWhenUnfocused);
            Assert.IsFalse(parsedNulls.Accessibility.HitFlashEnabled);
            Assert.IsTrue(parsedNulls.PhotosensitivityNoticeAccepted);
            Assert.AreEqual(string.Empty, parsedNulls.InputSystemOverridesJson);
            Assert.AreEqual("zh-TW", parsedNulls.LocaleCode);
            Assert.AreEqual(0, parsedNulls.BindingOverrides.Count);

            const string mixedArraysJson =
                "{" +
                "\"version\": 1," +
                "\"override_keys\": [\"Jump\", null, \"\", \"Guard\", \"ExtraKey\"]," +
                "\"override_vals\": [\"<Keyboard>/space\", \"<Keyboard>/x\", \"<Keyboard>/y\", \"<Gamepad>/leftShoulder\"]" +
                "}";

            UserSettings parsedArrays = UserSettings.FromJson(mixedArraysJson);
            Assert.AreEqual(2, parsedArrays.BindingOverrides.Count);
            Assert.AreEqual("<Keyboard>/space", parsedArrays.BindingOverrides["Jump"]);
            Assert.AreEqual("<Gamepad>/leftShoulder", parsedArrays.BindingOverrides["Guard"]);
            Assert.IsFalse(parsedArrays.BindingOverrides.ContainsKey("ExtraKey"));

            const string emptyArraysJson = "{\"version\": 1, \"override_keys\": [], \"override_vals\": []}";
            UserSettings parsedEmptyArrays = UserSettings.FromJson(emptyArraysJson);
            Assert.AreEqual(0, parsedEmptyArrays.BindingOverrides.Count);
        }

        /// <summary>Verifies unknown JSON fields of every value type are cleanly skipped.</summary>
        /// <remarks>Pre: none. Post: nested objects, arrays, literals, strings, and numbers skipped without corrupting known fields. Side effects: none.</remarks>
        [Test]
        public void FromJson_UnknownFieldsOfAllJsonTypes_AreSafelySkipped()
        {
            const string jsonWithUnknowns =
                "{" +
                "\"future_str\": \"hello \\\"world\\\" [1,2,3]\"," +
                "\"future_empty_obj\": {}," +
                "\"future_empty_arr\": []," +
                "\"version\": 1," +
                "\"future_nested_obj\": {\"a\": 123, \"b\": -4.5e-2, \"c\": [true, false, null, {\"deep\": \"ok\"}]}," +
                "\"display_mode\": 2," +
                "\"future_bool_t\": true," +
                "\"future_bool_f\": false," +
                "\"future_null\": null," +
                "\"future_nested_arr\": [[1, 2], {\"k\": \"v\"}, \"tail\"]," +
                "\"locale\": \"en\"," +
                "\"active_slot\": 1" +
                "}";

            UserSettings parsed = UserSettings.FromJson(jsonWithUnknowns, PerformancePreset.LowSpec);
            Assert.AreEqual(DisplayMode.Windowed, parsed.DisplayMode);
            Assert.AreEqual("en", parsed.LocaleCode);
            Assert.AreEqual(1, parsed.ActiveSaveSlot);
        }

        /// <summary>Verifies missing fields retain safe clamped DTO defaults and missing version falls back to CreateDefault.</summary>
        /// <remarks>Pre: none. Post: minimal versioned JSON yields valid clamped fields; empty object returns CreateDefault(fallbackPreset). Side effects: none.</remarks>
        [Test]
        public void FromJson_MissingFields_RetainSafeDefaultsAndFallbackWhenVersionAbsent()
        {
            UserSettings minimal = UserSettings.FromJson("{\"version\": 1}", PerformancePreset.SteamDeck800p);
            Assert.IsNotNull(minimal);
            Assert.AreEqual(DisplayMode.FullscreenWindow, minimal.DisplayMode);
            Assert.AreEqual(0, minimal.ResolutionWidth);
            Assert.AreEqual(0, minimal.ResolutionHeight);
            Assert.AreEqual(0, minimal.TargetFps);
            Assert.AreEqual(PerformancePreset.Desktop60, minimal.PerformancePreset);
            Assert.AreEqual(55f, minimal.FieldOfViewDeg, 1e-5f);
            Assert.AreEqual(0.25f, minimal.CameraSensitivity, 1e-5f);
            Assert.AreEqual(0f, minimal.MasterVolume, 1e-5f);
            Assert.AreEqual(100, minimal.Accessibility.UiTextScalePercent);
            Assert.AreEqual(GamepadGlyphStyle.Auto, minimal.GlyphStyle);
            Assert.AreEqual(string.Empty, minimal.InputSystemOverridesJson);
            Assert.AreEqual(0, minimal.BindingOverrides.Count);
            Assert.AreEqual("zh-TW", minimal.LocaleCode);
            Assert.AreEqual(0, minimal.ActiveSaveSlot);

            UserSettings emptyObj = UserSettings.FromJson("{}", PerformancePreset.SteamDeck800p);
            Assert.AreEqual(PerformancePreset.SteamDeck800p, emptyObj.PerformancePreset);
            Assert.AreEqual(65f, emptyObj.FieldOfViewDeg, 1e-5f);
            Assert.IsTrue(emptyObj.VSyncEnabled);
            Assert.AreEqual(0.8f, emptyObj.BgmVolume, 1e-5f);
            Assert.IsTrue(emptyObj.MuteWhenUnfocused);
            Assert.AreEqual("zh-TW", emptyObj.LocaleCode);

            UserSettings zeroVersion = UserSettings.FromJson("{\"version\": 0, \"locale\": \"en\"}", PerformancePreset.LowSpec);
            Assert.AreEqual(PerformancePreset.LowSpec, zeroVersion.PerformancePreset);
            Assert.AreEqual("zh-TW", zeroVersion.LocaleCode);
            Assert.AreEqual(65f, zeroVersion.FieldOfViewDeg, 1e-5f);
        }

        /// <summary>Verifies corrupt, truncated, or structurally invalid JSON gracefully falls back to CreateDefault.</summary>
        /// <remarks>Pre: none. Post: none of the malformed payloads throw; all yield CreateDefault(fallbackPreset). Side effects: none.</remarks>
        [Test]
        public void FromJson_CorruptOrTruncatedJson_FallsBackToCreateDefaultWithFallbackPreset()
        {
            string[] malformedPayloads =
            {
                null,
                string.Empty,
                "   \t\r\n  ",
                "{",
                "{\"version\": 1, \"fov\": 70",
                "{\"version\": 1, \"locale\": \"en",
                "{\"version\": 1, \"locale\": \"a\\",
                "{\"version\": 1, \"locale\": \"\\q\"}",
                "{\"version\": 1, \"locale\": \"\\u12ZZ\"}",
                "{\"version\": 1, \"locale\": \"\\u12\"}",
                "{\"version\": 1, \"locale\": \"line1\nline2\"}",
                "{\"version\": 1, \"vsync\": \"yes\"}",
                "{\"version\": 1, \"fov\": \"not_a_number\"}",
                "{\"version\": true}",
                "{\"version\": 1, \"override_keys\": 123}",
                "{\"version\": 1} trailing",
                "[1, 2, 3]",
                "{\"version\": 1,}",
                "{\"version\" 1}",
                "{\"version\": -3}",
                "{} extra",
            };

            for (int i = 0; i < malformedPayloads.Length; i++)
            {
                PerformancePreset expectedPreset = (i % 2 == 0)
                    ? PerformancePreset.LowSpec
                    : PerformancePreset.SteamDeck800p;

                UserSettings recovered = UserSettings.FromJson(malformedPayloads[i], expectedPreset);
                Assert.IsNotNull(recovered, $"Payload index {i} returned null");
                Assert.AreEqual(expectedPreset, recovered.PerformancePreset, $"Payload index {i} lost fallbackPreset");
                Assert.AreEqual(65f, recovered.FieldOfViewDeg, 1e-5f, $"Payload index {i} did not return default FOV");
                Assert.AreEqual("zh-TW", recovered.LocaleCode, $"Payload index {i} did not return default locale");
                Assert.IsTrue(recovered.VSyncEnabled, $"Payload index {i} did not return default VSync");
            }
        }

        /// <summary>Verifies extreme numeric values in JSON are clamped to safe domain bounds.</summary>
        /// <remarks>Pre: none. Post: oversized/undersized numbers clamp without throwing; float-formatted ints parse cleanly. Side effects: none.</remarks>
        [Test]
        public void FromJson_ExtremeNumericBoundaries_ClampedToSafeRanges()
        {
            const string highExtremesJson =
                "{" +
                "\"version\": 1," +
                "\"res_w\": 999999," +
                "\"res_h\": 999999," +
                "\"target_fps\": 999," +
                "\"fov\": 1e20," +
                "\"cam_sens\": 1e10," +
                "\"vol_master\": 50.0," +
                "\"vol_bgm\": 1.0," +
                "\"vol_sfx\": 100.5," +
                "\"vol_ambient\": 2.5," +
                "\"shake_intensity\": 10.0," +
                "\"ui_text_scale\": 500," +
                "\"active_slot\": 999" +
                "}";

            UserSettings high = UserSettings.FromJson(highExtremesJson);
            Assert.AreEqual(7680, high.ResolutionWidth);
            Assert.AreEqual(4320, high.ResolutionHeight);
            Assert.AreEqual(240, high.TargetFps);
            Assert.AreEqual(95f, high.FieldOfViewDeg, 1e-4f);
            Assert.AreEqual(3f, high.CameraSensitivity, 1e-4f);
            Assert.AreEqual(1f, high.MasterVolume, 1e-4f);
            Assert.AreEqual(1f, high.BgmVolume, 1e-4f);
            Assert.AreEqual(1f, high.SfxVolume, 1e-4f);
            Assert.AreEqual(1f, high.AmbientVolume, 1e-4f);
            Assert.AreEqual(1f, high.Accessibility.ShakeIntensity, 1e-4f);
            Assert.AreEqual(135, high.Accessibility.UiTextScalePercent);
            Assert.AreEqual(2, high.ActiveSaveSlot);

            const string lowExtremesJson =
                "{" +
                "\"version\": 1," +
                "\"res_w\": -500," +
                "\"res_h\": -1," +
                "\"target_fps\": 5," +
                "\"fov\": -1e20," +
                "\"cam_sens\": -99.5," +
                "\"vol_master\": -5.0," +
                "\"vol_bgm\": 0.0," +
                "\"vol_sfx\": -0.01," +
                "\"vol_ambient\": -999.0," +
                "\"shake_intensity\": -2.0," +
                "\"ui_text_scale\": 10," +
                "\"active_slot\": -99" +
                "}";

            UserSettings low = UserSettings.FromJson(lowExtremesJson);
            Assert.AreEqual(0, low.ResolutionWidth);
            Assert.AreEqual(0, low.ResolutionHeight);
            Assert.AreEqual(30, low.TargetFps);
            Assert.AreEqual(55f, low.FieldOfViewDeg, 1e-4f);
            Assert.AreEqual(0.25f, low.CameraSensitivity, 1e-4f);
            Assert.AreEqual(0f, low.MasterVolume, 1e-4f);
            Assert.AreEqual(0f, low.BgmVolume, 1e-4f);
            Assert.AreEqual(0f, low.SfxVolume, 1e-4f);
            Assert.AreEqual(0f, low.AmbientVolume, 1e-4f);
            Assert.AreEqual(0f, low.Accessibility.ShakeIntensity, 1e-4f);
            Assert.AreEqual(100, low.Accessibility.UiTextScalePercent);
            Assert.AreEqual(0, low.ActiveSaveSlot);

            const string floatFormattedIntsJson =
                "{\"version\": 1.0, \"res_w\": 1920.0, \"res_h\": 1080.0, \"target_fps\": 1.2e2, \"active_slot\": 2.0}";
            UserSettings floatInts = UserSettings.FromJson(floatFormattedIntsJson);
            Assert.AreEqual(1920, floatInts.ResolutionWidth);
            Assert.AreEqual(1080, floatInts.ResolutionHeight);
            Assert.AreEqual(120, floatInts.TargetFps);
            Assert.AreEqual(2, floatInts.ActiveSaveSlot);
        }

        /// <summary>Verifies out-of-range enum integers and unsupported locale strings fall back safely.</summary>
        /// <remarks>Pre: none. Post: undefined enums revert to safe defaults or fallbackPreset; locale reverts to zh-TW. Side effects: none.</remarks>
        [Test]
        public void FromJson_OutOfRangeEnumsAndUnsupportedLocale_FallbackSafely()
        {
            const string json =
                "{" +
                "\"version\": 1," +
                "\"display_mode\": 999," +
                "\"preset\": -42," +
                "\"glyph_style\": 77," +
                "\"locale\": \"fr-FR\"" +
                "}";

            UserSettings parsed = UserSettings.FromJson(json, PerformancePreset.SteamDeck800p);
            Assert.AreEqual(DisplayMode.FullscreenWindow, parsed.DisplayMode);
            Assert.AreEqual(PerformancePreset.SteamDeck800p, parsed.PerformancePreset);
            Assert.AreEqual(GamepadGlyphStyle.Auto, parsed.GlyphStyle);
            Assert.AreEqual("zh-TW", parsed.LocaleCode);
        }

        /// <summary>Verifies integer overflow and malformed number tokens trigger graceful default fallback.</summary>
        /// <remarks>Pre: none. Post: invalid numeric tokens never throw and return CreateDefault(fallbackPreset). Side effects: none.</remarks>
        [Test]
        public void FromJson_IntegerOverflowAndInvalidNumberTokens_FallsBackToDefault()
        {
            string[] badNumbers =
            {
                "{\"version\": 1, \"res_w\": 99999999999999999999}",
                "{\"version\": 1, \"res_h\": -99999999999999999999}",
                "{\"version\": 1, \"fov\": 1.}",
                "{\"version\": 1, \"fov\": 1e}",
                "{\"version\": 1, \"fov\": 1e+}",
                "{\"version\": 1, \"fov\": -}",
            };

            for (int i = 0; i < badNumbers.Length; i++)
            {
                UserSettings recovered = UserSettings.FromJson(badNumbers[i], PerformancePreset.LowSpec);
                Assert.AreEqual(PerformancePreset.LowSpec, recovered.PerformancePreset, $"Bad number index {i} failed fallback");
                Assert.AreEqual(65f, recovered.FieldOfViewDeg, 1e-5f, $"Bad number index {i} did not reset FOV");
            }
        }

        /// <summary>Verifies atomic Save writes UTF-8 without BOM, supports overwrite, and Load handles missing/corrupt files.</summary>
        /// <remarks>Pre: _tempDir exists. Post: no BOM prefix, no lingering .tmp file, clean overwrite and fallback. Side effects: reads and writes temp files.</remarks>
        [Test]
        public void Save_And_Load_AtomicWriteUtf8NoBom_AndCorruptDiskFileFallback()
        {
            string settingsPath = Path.Combine(_tempDir, "nested", "user_settings.json");

            UserSettings first = UserSettings.CreateDefault(PerformancePreset.SteamDeck800p);
            first.SetLocale("ja");
            first.SetBindingOverride("Menu", "<Gamepad>/start");
            first.Save(settingsPath);

            Assert.IsTrue(File.Exists(settingsPath));
            Assert.IsFalse(File.Exists(settingsPath + ".tmp"));

            byte[] rawBytes = File.ReadAllBytes(settingsPath);
            Assert.Greater(rawBytes.Length, 3);
            bool hasBom = rawBytes[0] == 0xEF && rawBytes[1] == 0xBB && rawBytes[2] == 0xBF;
            Assert.IsFalse(hasBom, "Saved settings JSON must not contain a UTF-8 BOM");

            first.SetLocale("en");
            first.SetFieldOfView(80f);
            first.Save(settingsPath);

            Assert.IsFalse(File.Exists(settingsPath + ".tmp"));
            UserSettings reloaded = UserSettings.Load(settingsPath, PerformancePreset.LowSpec);
            Assert.AreEqual("en", reloaded.LocaleCode);
            Assert.AreEqual(80f, reloaded.FieldOfViewDeg, 1e-4f);
            Assert.AreEqual("<Gamepad>/start", reloaded.BindingOverrides["Menu"]);

            string missingPath = Path.Combine(_tempDir, "does_not_exist.json");
            UserSettings fromMissing = UserSettings.Load(missingPath, PerformancePreset.LowSpec);
            Assert.AreEqual(PerformancePreset.LowSpec, fromMissing.PerformancePreset);

            string corruptPath = Path.Combine(_tempDir, "corrupt.json");
            File.WriteAllText(corruptPath, "{\"version\": 1, \"fov\": ", new UTF8Encoding(false));
            UserSettings fromCorrupt = UserSettings.Load(corruptPath, PerformancePreset.SteamDeck800p);
            Assert.AreEqual(PerformancePreset.SteamDeck800p, fromCorrupt.PerformancePreset);
            Assert.AreEqual(65f, fromCorrupt.FieldOfViewDeg, 1e-5f);
        }

        /// <summary>Verifies DbC preconditions and binding override lifecycle mutations.</summary>
        /// <remarks>Pre: none. Post: invalid arguments throw ContractException; clear/reset behave deterministically. Side effects: none.</remarks>
        [Test]
        public void BindingOverrides_AndContracts_EnforcePreconditionsAndRoundTrip()
        {
            UserSettings settings = UserSettings.CreateDefault();
            settings.SetBindingOverride("Attack", "<Mouse>/leftButton");
            settings.SetBindingOverride("Dodge", "<Keyboard>/leftShift");

            Assert.IsTrue(settings.ClearBindingOverride("Attack"));
            Assert.IsFalse(settings.ClearBindingOverride("Attack"));
            Assert.AreEqual(1, settings.BindingOverrides.Count);

            UserSettings roundTripped = UserSettings.FromJson(settings.ToJson());
            Assert.AreEqual(1, roundTripped.BindingOverrides.Count);
            Assert.AreEqual("<Keyboard>/leftShift", roundTripped.BindingOverrides["Dodge"]);

            roundTripped.ResetAllBindings();
            Assert.AreEqual(0, roundTripped.BindingOverrides.Count);
            Assert.AreEqual(string.Empty, roundTripped.InputSystemOverridesJson);

            Assert.Throws<ContractException>(() => settings.SetBindingOverride(string.Empty, "<Keyboard>/a"));
            Assert.Throws<ContractException>(() => settings.SetBindingOverride("Jump", string.Empty));
            Assert.Throws<ContractException>(() => settings.ClearBindingOverride(string.Empty));
            Assert.Throws<ContractException>(() => settings.SetResolution(-1, 720));
            Assert.Throws<ContractException>(() => settings.SetTargetFps(-10));
            Assert.Throws<ContractException>(() => UserSettings.Load(string.Empty));
            Assert.Throws<ContractException>(() => settings.Save(string.Empty));
        }

        /// <summary>Verifies compact minified JSON and CRLF/tab-padded JSON parse identically.</summary>
        /// <remarks>Pre: none. Post: whitespace layout has zero impact on parsed UserSettings state. Side effects: none.</remarks>
        [Test]
        public void FromJson_WhitespaceVariationsAndMinifiedJson_ParsesIdentically()
        {
            const string minified =
                "{\"version\":1,\"display_mode\":2,\"res_w\":1600,\"res_h\":900,\"target_fps\":60," +
                "\"vsync\":false,\"preset\":1,\"fov\":77.5,\"pro_hud\":true,\"cam_sens\":1.25," +
                "\"inv_x\":false,\"inv_y\":true,\"vol_master\":0.9,\"vol_bgm\":0.7,\"vol_sfx\":0.8," +
                "\"vol_ambient\":0.6,\"mute_unfocused\":false,\"shake_intensity\":0.5,\"hit_flash\":false," +
                "\"ui_text_scale\":120,\"glyph_style\":3,\"input_overrides_json\":\"{}\"," +
                "\"override_keys\":[\"Map\"],\"override_vals\":[\"<Keyboard>/m\"]," +
                "\"locale\":\"ja\",\"notice_accepted\":true,\"active_slot\":1}";

            const string paddedCrlf =
                "\r\n\t { \r\n" +
                "\t\"version\" \t : \r\n 1 , \r\n" +
                "\t\"display_mode\" : 2 , \"res_w\" : 1600 , \"res_h\" : 900 , \"target_fps\" : 60 ,\r\n" +
                "\t\"vsync\" : false , \"preset\" : 1 , \"fov\" : 77.5 , \"pro_hud\" : true , \"cam_sens\" : 1.25 ,\r\n" +
                "\t\"inv_x\" : false , \"inv_y\" : true , \"vol_master\" : 0.9 , \"vol_bgm\" : 0.7 , \"vol_sfx\" : 0.8 ,\r\n" +
                "\t\"vol_ambient\" : 0.6 , \"mute_unfocused\" : false , \"shake_intensity\" : 0.5 , \"hit_flash\" : false ,\r\n" +
                "\t\"ui_text_scale\" : 120 , \"glyph_style\" : 3 , \"input_overrides_json\" : \"{}\" ,\r\n" +
                "\t\"override_keys\" : [ \r\n\t \"Map\" \r\n ] , \"override_vals\" : [ \"<Keyboard>/m\" ] ,\r\n" +
                "\t\"locale\" : \"ja\" , \"notice_accepted\" : true , \"active_slot\" : 1 \r\n" +
                " } \r\n\t";

            UserSettings a = UserSettings.FromJson(minified);
            UserSettings b = UserSettings.FromJson(paddedCrlf);

            Assert.AreEqual(a.ToJson(), b.ToJson());
            Assert.AreEqual(DisplayMode.Windowed, a.DisplayMode);
            Assert.AreEqual(1600, a.ResolutionWidth);
            Assert.AreEqual(900, a.ResolutionHeight);
            Assert.AreEqual(60, a.TargetFps);
            Assert.AreEqual(PerformancePreset.SteamDeck800p, a.PerformancePreset);
            Assert.AreEqual(77.5f, a.FieldOfViewDeg, 1e-4f);
            Assert.AreEqual(GamepadGlyphStyle.Nintendo, a.GlyphStyle);
            Assert.AreEqual("<Keyboard>/m", a.BindingOverrides["Map"]);
            Assert.AreEqual("ja", a.LocaleCode);
            Assert.AreEqual(1, a.ActiveSaveSlot);
        }
    }
}
