using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Cosmimera.Core.Contracts;
using Unity.Mathematics;

namespace Cosmimera.Lobby
{
    /// <summary>Window / fullscreen display mode (P7-10).</summary>
    /// <remarks>Pre: none. Post: stable enum values. Side effects: none.</remarks>
    public enum DisplayMode
    {
        FullscreenWindow = 0,
        ExclusiveFullscreen = 1,
        Windowed = 2,
    }

    /// <summary>Controller button glyph style (P7-10).</summary>
    /// <remarks>Pre: none. Post: stable enum values. Side effects: none.</remarks>
    public enum GamepadGlyphStyle
    {
        Auto = 0,
        Xbox = 1,
        PlayStation = 2,
        Nintendo = 3,
        SteamDeck = 4,
    }

    /// <summary>
    /// Persistent user settings covering display, camera, audio buses, accessibility, input rebinding,
    /// locale, first-run notice, and active save slot (P7-10).
    /// </summary>
    /// <remarks>
    /// Pre: constructed via <see cref="CreateDefault"/> or <see cref="FromJson"/>.
    /// Post: all numeric fields stay within validated safe bounds.
    /// Side effects: <see cref="Save"/> writes UTF-8 JSON atomically to disk.
    /// </remarks>
    public sealed class UserSettings
    {
        public const int CurrentVersion = 1;
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);

        private readonly Dictionary<string, string> _bindingOverrides =
            new Dictionary<string, string>(StringComparer.Ordinal);

        public DisplayMode DisplayMode { get; set; } = DisplayMode.FullscreenWindow;
        public int ResolutionWidth { get; private set; }
        public int ResolutionHeight { get; private set; }
        public int TargetFps { get; private set; }
        public bool VSyncEnabled { get; set; } = true;
        public PerformancePreset PerformancePreset { get; set; } = PerformancePreset.Desktop60;
        public float FieldOfViewDeg { get; private set; } = 65f;
        public bool ProHudEnabled { get; set; }

        public float CameraSensitivity { get; private set; } = 1f;
        public bool InvertCameraX { get; set; }
        public bool InvertCameraY { get; set; }

        public float MasterVolume { get; private set; } = 1f;
        public float BgmVolume { get; private set; } = 0.8f;
        public float SfxVolume { get; private set; } = 1f;
        public float AmbientVolume { get; private set; } = 0.8f;
        public bool MuteWhenUnfocused { get; set; } = true;

        public AccessibilitySettings Accessibility { get; set; } = AccessibilitySettings.Default;
        public GamepadGlyphStyle GlyphStyle { get; set; } = GamepadGlyphStyle.Auto;
        public string InputSystemOverridesJson { get; set; } = string.Empty;

        public string LocaleCode { get; private set; } = "zh-TW";
        public bool PhotosensitivityNoticeAccepted { get; set; }
        public int ActiveSaveSlot { get; private set; }

        /// <summary>Read-only view of action-to-binding overrides.</summary>
        public IReadOnlyDictionary<string, string> BindingOverrides => _bindingOverrides;

        /// <summary>Creates default user settings tailored to <paramref name="preset"/>.</summary>
        /// <remarks>Pre: preset defined. Post: valid defaults. Side effects: none.</remarks>
        public static UserSettings CreateDefault(PerformancePreset preset = PerformancePreset.Desktop60)
        {
            return new UserSettings { PerformancePreset = preset };
        }

        /// <summary>Sets target resolution (0, 0 = native display resolution).</summary>
        /// <remarks>Pre: width &gt;= 0; height &gt;= 0. Post: stored clamped to [0, 7680] x [0, 4320]. Side effects: mutates this.</remarks>
        public void SetResolution(int width, int height)
        {
            Contract.Requires(width >= 0 && height >= 0, "resolution must be non-negative");
            ResolutionWidth = width > 7680 ? 7680 : width;
            ResolutionHeight = height > 4320 ? 4320 : height;
        }

        /// <summary>Sets target FPS cap (0 = use active <see cref="PerformancePreset"/> default, else clamped 30..240).</summary>
        /// <remarks>Pre: fps &gt;= 0. Post: TargetFps == 0 or in [30, 240]. Side effects: mutates this.</remarks>
        public void SetTargetFps(int fps)
        {
            Contract.Requires(fps >= 0, "fps must be non-negative");
            TargetFps = fps == 0 ? 0 : (fps < 30 ? 30 : fps > 240 ? 240 : fps);
        }

        /// <summary>Sets camera vertical field of view in degrees, clamped to [55, 95].</summary>
        /// <remarks>Pre: none. Post: FieldOfViewDeg in [55, 95]. Side effects: mutates this.</remarks>
        public void SetFieldOfView(float degrees)
        {
            FieldOfViewDeg = float.IsNaN(degrees) ? 65f : math.clamp(degrees, 55f, 95f);
        }

        /// <summary>Sets camera look sensitivity multiplier, clamped to [0.25, 3.0].</summary>
        /// <remarks>Pre: none. Post: CameraSensitivity in [0.25, 3.0]. Side effects: mutates this.</remarks>
        public void SetCameraSensitivity(float sensitivity)
        {
            CameraSensitivity = float.IsNaN(sensitivity) ? 1f : math.clamp(sensitivity, 0.25f, 3f);
        }

        /// <summary>Sets all four audio bus volumes, each clamped to [0, 1].</summary>
        /// <remarks>Pre: none. Post: each volume in [0, 1]. Side effects: mutates this.</remarks>
        public void SetVolumes(float master, float bgm, float sfx, float ambient)
        {
            MasterVolume = Clamp01Safe(master, 1f);
            BgmVolume = Clamp01Safe(bgm, 0.8f);
            SfxVolume = Clamp01Safe(sfx, 1f);
            AmbientVolume = Clamp01Safe(ambient, 0.8f);
        }

        /// <summary>Sets UI locale code (<c>zh-TW</c>, <c>en</c>, or <c>ja</c>).</summary>
        /// <remarks>Pre: none. Post: LocaleCode is one of the supported locales. Side effects: mutates this.</remarks>
        public void SetLocale(string localeCode)
        {
            LocaleCode = localeCode switch
            {
                "en" => "en",
                "ja" => "ja",
                _ => "zh-TW",
            };
        }

        /// <summary>Sets active save slot index (clamped to [0, 2]).</summary>
        /// <remarks>Pre: none. Post: ActiveSaveSlot in [0, 2]. Side effects: mutates this.</remarks>
        public void SetActiveSaveSlot(int slotIndex)
        {
            ActiveSaveSlot = slotIndex < 0 ? 0 : slotIndex > 2 ? 2 : slotIndex;
        }

        /// <summary>Registers a custom input binding override for <paramref name="actionName"/>.</summary>
        /// <remarks>Pre: actionName and bindingPath non-empty. Post: override stored. Side effects: mutates overrides.</remarks>
        public void SetBindingOverride(string actionName, string bindingPath)
        {
            Contract.Requires(!string.IsNullOrEmpty(actionName), "actionName must not be empty");
            Contract.Requires(!string.IsNullOrEmpty(bindingPath), "bindingPath must not be empty");
            _bindingOverrides[actionName] = bindingPath;
        }

        /// <summary>Removes a single action binding override.</summary>
        /// <remarks>Pre: actionName non-empty. Post: actionName absent from overrides. Side effects: mutates overrides.</remarks>
        public bool ClearBindingOverride(string actionName)
        {
            Contract.Requires(!string.IsNullOrEmpty(actionName), "actionName must not be empty");
            return _bindingOverrides.Remove(actionName);
        }

        /// <summary>Resets all custom input binding overrides to default bindings.</summary>
        /// <remarks>Pre: none. Post: BindingOverrides.Count == 0; InputSystemOverridesJson empty. Side effects: mutates overrides.</remarks>
        public void ResetAllBindings()
        {
            _bindingOverrides.Clear();
            InputSystemOverridesJson = string.Empty;
        }

        /// <summary>Serializes settings to UTF-8 JSON.</summary>
        /// <remarks>Pre: none. Post: non-empty valid JSON string. Side effects: none.</remarks>
        public string ToJson()
        {
            var keys = new string[_bindingOverrides.Count];
            var vals = new string[_bindingOverrides.Count];
            int idx = 0;
            foreach (KeyValuePair<string, string> kv in _bindingOverrides)
            {
                keys[idx] = kv.Key;
                vals[idx] = kv.Value;
                idx++;
            }

            var dto = new SettingsDto
            {
                version = CurrentVersion,
                display_mode = (int)DisplayMode,
                res_w = ResolutionWidth,
                res_h = ResolutionHeight,
                target_fps = TargetFps,
                vsync = VSyncEnabled,
                preset = (int)PerformancePreset,
                fov = FieldOfViewDeg,
                pro_hud = ProHudEnabled,
                cam_sens = CameraSensitivity,
                inv_x = InvertCameraX,
                inv_y = InvertCameraY,
                vol_master = MasterVolume,
                vol_bgm = BgmVolume,
                vol_sfx = SfxVolume,
                vol_ambient = AmbientVolume,
                mute_unfocused = MuteWhenUnfocused,
                shake_intensity = Accessibility.ShakeIntensity,
                hit_flash = Accessibility.HitFlashEnabled,
                ui_text_scale = Accessibility.UiTextScalePercent,
                glyph_style = (int)GlyphStyle,
                input_overrides_json = InputSystemOverridesJson ?? string.Empty,
                override_keys = keys,
                override_vals = vals,
                locale = LocaleCode,
                notice_accepted = PhotosensitivityNoticeAccepted,
                active_slot = ActiveSaveSlot,
            };
            return SerializeDto(dto);
        }

        /// <summary>Deserializes settings from JSON; falls back cleanly to defaults if corrupt or empty.</summary>
        /// <remarks>Pre: none. Post: non-null valid UserSettings. Side effects: none.</remarks>
        public static UserSettings FromJson(string json, PerformancePreset fallbackPreset = PerformancePreset.Desktop60)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return CreateDefault(fallbackPreset);
            }

            try
            {
                SettingsDto dto = DeserializeDto(json);
                if (dto == null || dto.version <= 0)
                {
                    return CreateDefault(fallbackPreset);
                }

                var s = new UserSettings
                {
                    DisplayMode = Enum.IsDefined(typeof(DisplayMode), dto.display_mode)
                        ? (DisplayMode)dto.display_mode
                        : DisplayMode.FullscreenWindow,
                    VSyncEnabled = dto.vsync,
                    PerformancePreset = Enum.IsDefined(typeof(PerformancePreset), dto.preset)
                        ? (PerformancePreset)dto.preset
                        : fallbackPreset,
                    ProHudEnabled = dto.pro_hud,
                    InvertCameraX = dto.inv_x,
                    InvertCameraY = dto.inv_y,
                    MuteWhenUnfocused = dto.mute_unfocused,
                    Accessibility = new AccessibilitySettings(dto.shake_intensity, dto.hit_flash, dto.ui_text_scale),
                    GlyphStyle = Enum.IsDefined(typeof(GamepadGlyphStyle), dto.glyph_style)
                        ? (GamepadGlyphStyle)dto.glyph_style
                        : GamepadGlyphStyle.Auto,
                    InputSystemOverridesJson = dto.input_overrides_json ?? string.Empty,
                    PhotosensitivityNoticeAccepted = dto.notice_accepted,
                };

                s.SetResolution(dto.res_w < 0 ? 0 : dto.res_w, dto.res_h < 0 ? 0 : dto.res_h);
                s.SetTargetFps(dto.target_fps < 0 ? 0 : dto.target_fps);
                s.SetFieldOfView(dto.fov);
                s.SetCameraSensitivity(dto.cam_sens);
                s.SetVolumes(dto.vol_master, dto.vol_bgm, dto.vol_sfx, dto.vol_ambient);
                s.SetLocale(dto.locale);
                s.SetActiveSaveSlot(dto.active_slot);

                if (dto.override_keys != null && dto.override_vals != null)
                {
                    int n = math.min(dto.override_keys.Length, dto.override_vals.Length);
                    for (int i = 0; i < n; i++)
                    {
                        if (!string.IsNullOrEmpty(dto.override_keys[i]) && !string.IsNullOrEmpty(dto.override_vals[i]))
                        {
                            s._bindingOverrides[dto.override_keys[i]] = dto.override_vals[i];
                        }
                    }
                }

                return s;
            }
            catch (Exception)
            {
                return CreateDefault(fallbackPreset);
            }
        }

        /// <summary>Loads settings from <paramref name="path"/>, returning defaults if missing or corrupted.</summary>
        /// <remarks>Pre: path non-empty. Post: non-null valid UserSettings. Side effects: reads disk.</remarks>
        public static UserSettings Load(string path, PerformancePreset fallbackPreset = PerformancePreset.Desktop60)
        {
            Contract.Requires(!string.IsNullOrEmpty(path), "path must not be empty");
            if (!File.Exists(path)) return CreateDefault(fallbackPreset);
            try
            {
                return FromJson(File.ReadAllText(path, Utf8NoBom), fallbackPreset);
            }
            catch (Exception)
            {
                return CreateDefault(fallbackPreset);
            }
        }

        /// <summary>Atomically writes settings to <paramref name="path"/>.</summary>
        /// <remarks>Pre: path non-empty. Post: file written atomically. Side effects: creates directory and writes file.</remarks>
        public void Save(string path)
        {
            Contract.Requires(!string.IsNullOrEmpty(path), "path must not be empty");
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, ToJson(), Utf8NoBom);
            if (File.Exists(path))
            {
                File.Replace(tmp, path, null);
            }
            else
            {
                File.Move(tmp, path);
            }
        }

        private static float Clamp01Safe(float v, float fallback) =>
            float.IsNaN(v) ? fallback : math.clamp(v, 0f, 1f);

        private static string SerializeDto(SettingsDto dto)
        {
            var sb = new StringBuilder(1024);
            sb.Append("{\n");
            AppendIntField(sb, "version", dto.version, trailingComma: true);
            AppendIntField(sb, "display_mode", dto.display_mode, trailingComma: true);
            AppendIntField(sb, "res_w", dto.res_w, trailingComma: true);
            AppendIntField(sb, "res_h", dto.res_h, trailingComma: true);
            AppendIntField(sb, "target_fps", dto.target_fps, trailingComma: true);
            AppendBoolField(sb, "vsync", dto.vsync, trailingComma: true);
            AppendIntField(sb, "preset", dto.preset, trailingComma: true);
            AppendFloatField(sb, "fov", dto.fov, trailingComma: true);
            AppendBoolField(sb, "pro_hud", dto.pro_hud, trailingComma: true);
            AppendFloatField(sb, "cam_sens", dto.cam_sens, trailingComma: true);
            AppendBoolField(sb, "inv_x", dto.inv_x, trailingComma: true);
            AppendBoolField(sb, "inv_y", dto.inv_y, trailingComma: true);
            AppendFloatField(sb, "vol_master", dto.vol_master, trailingComma: true);
            AppendFloatField(sb, "vol_bgm", dto.vol_bgm, trailingComma: true);
            AppendFloatField(sb, "vol_sfx", dto.vol_sfx, trailingComma: true);
            AppendFloatField(sb, "vol_ambient", dto.vol_ambient, trailingComma: true);
            AppendBoolField(sb, "mute_unfocused", dto.mute_unfocused, trailingComma: true);
            AppendFloatField(sb, "shake_intensity", dto.shake_intensity, trailingComma: true);
            AppendBoolField(sb, "hit_flash", dto.hit_flash, trailingComma: true);
            AppendIntField(sb, "ui_text_scale", dto.ui_text_scale, trailingComma: true);
            AppendIntField(sb, "glyph_style", dto.glyph_style, trailingComma: true);
            AppendStringField(sb, "input_overrides_json", dto.input_overrides_json ?? string.Empty, trailingComma: true);
            AppendStringArrayField(sb, "override_keys", dto.override_keys, trailingComma: true);
            AppendStringArrayField(sb, "override_vals", dto.override_vals, trailingComma: true);
            AppendStringField(sb, "locale", dto.locale ?? string.Empty, trailingComma: true);
            AppendBoolField(sb, "notice_accepted", dto.notice_accepted, trailingComma: true);
            AppendIntField(sb, "active_slot", dto.active_slot, trailingComma: false);
            sb.Append("}");
            return sb.ToString();
        }

        private static void AppendIntField(StringBuilder sb, string name, int value, bool trailingComma)
        {
            sb.Append("    \"");
            sb.Append(name);
            sb.Append("\": ");
            sb.Append(value.ToString(CultureInfo.InvariantCulture));
            sb.Append(trailingComma ? ",\n" : "\n");
        }

        private static void AppendBoolField(StringBuilder sb, string name, bool value, bool trailingComma)
        {
            sb.Append("    \"");
            sb.Append(name);
            sb.Append("\": ");
            sb.Append(value ? "true" : "false");
            sb.Append(trailingComma ? ",\n" : "\n");
        }

        private static void AppendFloatField(StringBuilder sb, string name, float value, bool trailingComma)
        {
            sb.Append("    \"");
            sb.Append(name);
            sb.Append("\": ");
            float safe = float.IsNaN(value) || float.IsInfinity(value) ? 0f : value;
            sb.Append(safe.ToString("G9", CultureInfo.InvariantCulture));
            sb.Append(trailingComma ? ",\n" : "\n");
        }

        private static void AppendStringField(StringBuilder sb, string name, string value, bool trailingComma)
        {
            sb.Append("    \"");
            sb.Append(name);
            sb.Append("\": ");
            AppendJsonString(sb, value);
            sb.Append(trailingComma ? ",\n" : "\n");
        }

        private static void AppendStringArrayField(StringBuilder sb, string name, string[] values, bool trailingComma)
        {
            sb.Append("    \"");
            sb.Append(name);
            sb.Append("\": [");
            if (values != null && values.Length > 0)
            {
                sb.Append('\n');
                for (int i = 0; i < values.Length; i++)
                {
                    sb.Append("        ");
                    AppendJsonString(sb, values[i] ?? string.Empty);
                    sb.Append(i + 1 < values.Length ? ",\n" : "\n");
                }
                sb.Append("    ]");
            }
            else
            {
                sb.Append(']');
            }
            sb.Append(trailingComma ? ",\n" : "\n");
        }

        private static void AppendJsonString(StringBuilder sb, string s)
        {
            sb.Append('"');
            if (s != null)
            {
                for (int i = 0; i < s.Length; i++)
                {
                    char c = s[i];
                    switch (c)
                    {
                        case '"': sb.Append("\\\""); break;
                        case '\\': sb.Append("\\\\"); break;
                        case '\b': sb.Append("\\b"); break;
                        case '\f': sb.Append("\\f"); break;
                        case '\n': sb.Append("\\n"); break;
                        case '\r': sb.Append("\\r"); break;
                        case '\t': sb.Append("\\t"); break;
                        default:
                            if (c < 0x20)
                            {
                                sb.Append("\\u");
                                sb.Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                            }
                            else
                            {
                                sb.Append(c);
                            }
                            break;
                    }
                }
            }
            sb.Append('"');
        }

        private static SettingsDto DeserializeDto(string json)
        {
            var reader = new JsonReader(json);
            var dto = new SettingsDto();
            reader.SkipWhitespace();
            reader.Expect('{');
            reader.SkipWhitespace();

            if (reader.TryConsume('}'))
            {
                reader.SkipWhitespace();
                if (!reader.IsAtEnd) throw new FormatException("Trailing characters after JSON object.");
                return dto;
            }

            while (true)
            {
                reader.SkipWhitespace();
                string key = reader.ReadString();
                reader.SkipWhitespace();
                reader.Expect(':');
                reader.SkipWhitespace();

                switch (key)
                {
                    case "version": dto.version = reader.ReadInt(); break;
                    case "display_mode": dto.display_mode = reader.ReadInt(); break;
                    case "res_w": dto.res_w = reader.ReadInt(); break;
                    case "res_h": dto.res_h = reader.ReadInt(); break;
                    case "target_fps": dto.target_fps = reader.ReadInt(); break;
                    case "vsync": dto.vsync = reader.ReadBool(); break;
                    case "preset": dto.preset = reader.ReadInt(); break;
                    case "fov": dto.fov = reader.ReadFloat(); break;
                    case "pro_hud": dto.pro_hud = reader.ReadBool(); break;
                    case "cam_sens": dto.cam_sens = reader.ReadFloat(); break;
                    case "inv_x": dto.inv_x = reader.ReadBool(); break;
                    case "inv_y": dto.inv_y = reader.ReadBool(); break;
                    case "vol_master": dto.vol_master = reader.ReadFloat(); break;
                    case "vol_bgm": dto.vol_bgm = reader.ReadFloat(); break;
                    case "vol_sfx": dto.vol_sfx = reader.ReadFloat(); break;
                    case "vol_ambient": dto.vol_ambient = reader.ReadFloat(); break;
                    case "mute_unfocused": dto.mute_unfocused = reader.ReadBool(); break;
                    case "shake_intensity": dto.shake_intensity = reader.ReadFloat(); break;
                    case "hit_flash": dto.hit_flash = reader.ReadBool(); break;
                    case "ui_text_scale": dto.ui_text_scale = reader.ReadInt(); break;
                    case "glyph_style": dto.glyph_style = reader.ReadInt(); break;
                    case "input_overrides_json": dto.input_overrides_json = reader.ReadNullableString(); break;
                    case "override_keys": dto.override_keys = reader.ReadStringArray(); break;
                    case "override_vals": dto.override_vals = reader.ReadStringArray(); break;
                    case "locale": dto.locale = reader.ReadNullableString(); break;
                    case "notice_accepted": dto.notice_accepted = reader.ReadBool(); break;
                    case "active_slot": dto.active_slot = reader.ReadInt(); break;
                    default: reader.SkipValue(); break;
                }

                reader.SkipWhitespace();
                if (reader.TryConsume(','))
                {
                    continue;
                }

                reader.Expect('}');
                break;
            }

            reader.SkipWhitespace();
            if (!reader.IsAtEnd)
            {
                throw new FormatException("Trailing characters after JSON object.");
            }

            return dto;
        }

        private struct JsonReader
        {
            private readonly string _src;
            private int _pos;

            public JsonReader(string src)
            {
                _src = src ?? string.Empty;
                _pos = 0;
            }

            public bool IsAtEnd => _pos >= _src.Length;

            public void SkipWhitespace()
            {
                while (_pos < _src.Length)
                {
                    char c = _src[_pos];
                    if (c == ' ' || c == '\t' || c == '\r' || c == '\n')
                    {
                        _pos++;
                    }
                    else
                    {
                        break;
                    }
                }
            }

            public void Expect(char expected)
            {
                if (_pos >= _src.Length || _src[_pos] != expected)
                {
                    throw new FormatException($"Expected '{expected}' at position {_pos}.");
                }
                _pos++;
            }

            public bool TryConsume(char c)
            {
                if (_pos < _src.Length && _src[_pos] == c)
                {
                    _pos++;
                    return true;
                }
                return false;
            }

            public string ReadNullableString()
            {
                if (TryConsumeLiteral("null")) return null;
                return ReadString();
            }

            public string ReadString()
            {
                Expect('"');
                var sb = new StringBuilder();
                while (_pos < _src.Length)
                {
                    char c = _src[_pos++];
                    if (c == '"')
                    {
                        return sb.ToString();
                    }
                    if (c == '\\')
                    {
                        if (_pos >= _src.Length) throw new FormatException("Unterminated escape sequence.");
                        char esc = _src[_pos++];
                        switch (esc)
                        {
                            case '"': sb.Append('"'); break;
                            case '\\': sb.Append('\\'); break;
                            case '/': sb.Append('/'); break;
                            case 'b': sb.Append('\b'); break;
                            case 'f': sb.Append('\f'); break;
                            case 'n': sb.Append('\n'); break;
                            case 'r': sb.Append('\r'); break;
                            case 't': sb.Append('\t'); break;
                            case 'u':
                                if (_pos + 4 > _src.Length) throw new FormatException("Invalid unicode escape.");
                                string hex = _src.Substring(_pos, 4);
                                if (!int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int codeUnit))
                                {
                                    throw new FormatException("Invalid unicode escape hex.");
                                }
                                sb.Append((char)codeUnit);
                                _pos += 4;
                                break;
                            default:
                                throw new FormatException($"Invalid escape character '{esc}'.");
                        }
                    }
                    else if (c < 0x20)
                    {
                        throw new FormatException("Unescaped control character in JSON string.");
                    }
                    else
                    {
                        sb.Append(c);
                    }
                }
                throw new FormatException("Unterminated JSON string.");
            }

            public bool ReadBool()
            {
                if (TryConsumeLiteral("true")) return true;
                if (TryConsumeLiteral("false")) return false;
                throw new FormatException($"Expected boolean at position {_pos}.");
            }

            public int ReadInt()
            {
                string token = ReadNumberToken();
                if (int.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out int iv))
                {
                    return iv;
                }
                if (double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out double dv) &&
                    !double.IsNaN(dv) && !double.IsInfinity(dv) &&
                    dv >= int.MinValue && dv <= int.MaxValue)
                {
                    return (int)dv;
                }
                throw new FormatException($"Invalid integer token '{token}'.");
            }

            public float ReadFloat()
            {
                string token = ReadNumberToken();
                if (float.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out float fv))
                {
                    return fv;
                }
                throw new FormatException($"Invalid float token '{token}'.");
            }

            public string[] ReadStringArray()
            {
                if (TryConsumeLiteral("null")) return null;
                Expect('[');
                SkipWhitespace();
                if (TryConsume(']')) return Array.Empty<string>();

                var list = new List<string>();
                while (true)
                {
                    SkipWhitespace();
                    list.Add(ReadNullableString());
                    SkipWhitespace();
                    if (TryConsume(',')) continue;
                    Expect(']');
                    break;
                }
                return list.ToArray();
            }

            public void SkipValue()
            {
                SkipWhitespace();
                if (_pos >= _src.Length) throw new FormatException("Unexpected end of JSON.");
                char c = _src[_pos];
                if (c == '"')
                {
                    ReadString();
                }
                else if (c == '{')
                {
                    _pos++;
                    SkipWhitespace();
                    if (TryConsume('}')) return;
                    while (true)
                    {
                        SkipWhitespace();
                        ReadString();
                        SkipWhitespace();
                        Expect(':');
                        SkipValue();
                        SkipWhitespace();
                        if (TryConsume(',')) continue;
                        Expect('}');
                        break;
                    }
                }
                else if (c == '[')
                {
                    _pos++;
                    SkipWhitespace();
                    if (TryConsume(']')) return;
                    while (true)
                    {
                        SkipValue();
                        SkipWhitespace();
                        if (TryConsume(',')) continue;
                        Expect(']');
                        break;
                    }
                }
                else if (c == 't')
                {
                    if (!TryConsumeLiteral("true")) throw new FormatException("Invalid literal.");
                }
                else if (c == 'f')
                {
                    if (!TryConsumeLiteral("false")) throw new FormatException("Invalid literal.");
                }
                else if (c == 'n')
                {
                    if (!TryConsumeLiteral("null")) throw new FormatException("Invalid literal.");
                }
                else
                {
                    ReadNumberToken();
                }
            }

            private string ReadNumberToken()
            {
                int start = _pos;
                if (_pos < _src.Length && _src[_pos] == '-') _pos++;
                int digitsStart = _pos;
                while (_pos < _src.Length && _src[_pos] >= '0' && _src[_pos] <= '9') _pos++;
                if (_pos == digitsStart) throw new FormatException($"Expected number at position {start}.");

                if (_pos < _src.Length && _src[_pos] == '.')
                {
                    _pos++;
                    int fracStart = _pos;
                    while (_pos < _src.Length && _src[_pos] >= '0' && _src[_pos] <= '9') _pos++;
                    if (_pos == fracStart) throw new FormatException($"Expected fractional digits at position {_pos}.");
                }

                if (_pos < _src.Length && (_src[_pos] == 'e' || _src[_pos] == 'E'))
                {
                    _pos++;
                    if (_pos < _src.Length && (_src[_pos] == '+' || _src[_pos] == '-')) _pos++;
                    int expStart = _pos;
                    while (_pos < _src.Length && _src[_pos] >= '0' && _src[_pos] <= '9') _pos++;
                    if (_pos == expStart) throw new FormatException($"Expected exponent digits at position {_pos}.");
                }

                return _src.Substring(start, _pos - start);
            }

            private bool TryConsumeLiteral(string literal)
            {
                if (_pos + literal.Length > _src.Length) return false;
                for (int i = 0; i < literal.Length; i++)
                {
                    if (_src[_pos + i] != literal[i]) return false;
                }
                _pos += literal.Length;
                return true;
            }
        }

        [Serializable]
        private sealed class SettingsDto
        {
            public int version;
            public int display_mode;
            public int res_w;
            public int res_h;
            public int target_fps;
            public bool vsync;
            public int preset;
            public float fov;
            public bool pro_hud;
            public float cam_sens;
            public bool inv_x;
            public bool inv_y;
            public float vol_master;
            public float vol_bgm;
            public float vol_sfx;
            public float vol_ambient;
            public bool mute_unfocused;
            public float shake_intensity;
            public bool hit_flash;
            public int ui_text_scale;
            public int glyph_style;
            public string input_overrides_json;
            public string[] override_keys;
            public string[] override_vals;
            public string locale;
            public bool notice_accepted;
            public int active_slot;
        }
    }

    /// <summary>Resolves controller brand glyph style and face-button labels (P7-10).</summary>
    /// <remarks>Pre: none. Post: pure. Side effects: none.</remarks>
    public static class GamepadGlyphResolver
    {
        /// <summary>Resolves the effective glyph style from user preference and connected device description.</summary>
        /// <remarks>Pre: none. Post: never returns Auto. Side effects: none.</remarks>
        public static GamepadGlyphStyle Resolve(GamepadGlyphStyle preference, string deviceName, bool isSteamDeck)
        {
            if (preference != GamepadGlyphStyle.Auto) return preference;
            if (isSteamDeck) return GamepadGlyphStyle.SteamDeck;
            if (string.IsNullOrEmpty(deviceName)) return GamepadGlyphStyle.Xbox;

            if (deviceName.IndexOf("DualSense", StringComparison.OrdinalIgnoreCase) >= 0 ||
                deviceName.IndexOf("DualShock", StringComparison.OrdinalIgnoreCase) >= 0 ||
                deviceName.IndexOf("PlayStation", StringComparison.OrdinalIgnoreCase) >= 0 ||
                deviceName.IndexOf("PS4", StringComparison.OrdinalIgnoreCase) >= 0 ||
                deviceName.IndexOf("PS5", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return GamepadGlyphStyle.PlayStation;
            }

            if (deviceName.IndexOf("Nintendo", StringComparison.OrdinalIgnoreCase) >= 0 ||
                deviceName.IndexOf("Switch", StringComparison.OrdinalIgnoreCase) >= 0 ||
                deviceName.IndexOf("Joy-Con", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return GamepadGlyphStyle.Nintendo;
            }

            if (deviceName.IndexOf("Steam", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return GamepadGlyphStyle.SteamDeck;
            }

            return GamepadGlyphStyle.Xbox;
        }

        /// <summary>Returns the display glyph label for south/east/west/north face buttons.</summary>
        /// <remarks>Pre: slot in 0..3 (0=South, 1=East, 2=West, 3=North). Post: non-empty label. Side effects: none.</remarks>
        public static string FaceButtonLabel(GamepadGlyphStyle style, int slot)
        {
            Contract.Requires(slot >= 0 && slot <= 3, "slot must be 0..3");
            return style switch
            {
                GamepadGlyphStyle.PlayStation => slot switch { 0 => "✕", 1 => "○", 2 => "□", _ => "△" },
                GamepadGlyphStyle.Nintendo => slot switch { 0 => "B", 1 => "A", 2 => "Y", _ => "X" },
                _ => slot switch { 0 => "A", 1 => "B", 2 => "X", _ => "Y" },
            };
        }
    }

    /// <summary>Pure-C# spherical emergency unstuck target resolver and cooldown guard (P7-10).</summary>
    /// <remarks>Pre: unit-sphere directions and positive planet radius. Post: pure. Side effects: none.</remarks>
    public static class SphericalUnstuckRules
    {
        /// <summary>Minimum seconds between consecutive emergency unstuck teleports.</summary>
        public const float CooldownSeconds = 10f;

        /// <summary>Default vertical clearance above terrain surface in metres to avoid re-embedding.</summary>
        public const float DefaultClearanceM = 1.5f;

        /// <summary>Returns true if emergency unstuck is currently allowed.</summary>
        /// <remarks>Pre: nowSec &gt;= 0. Post: pure predicate. Side effects: none.</remarks>
        public static bool CanUnstuck(float nowSec, float lastUnstuckSec, bool inLockedDuel)
        {
            Contract.Requires(nowSec >= 0f, "nowSec must be non-negative");
            if (inLockedDuel) return false;
            return lastUnstuckSec < 0f || (nowSec - lastUnstuckSec) >= CooldownSeconds;
        }

        /// <summary>
        /// Selects the nearest safe anchor direction on the unit sphere to <paramref name="currentDir"/>.
        /// Maximizing dot product is strictly monotonic with minimizing great-circle arc distance.
        /// </summary>
        /// <remarks>
        /// Pre: safeAnchors non-null and non-empty; currentDir non-zero.
        /// Post: returned vector is unit length.
        /// Side effects: none.
        /// </remarks>
        public static float3 FindNearestSafeAnchor(float3 currentDir, IReadOnlyList<float3> safeAnchors)
        {
            Contract.Requires(math.lengthsq(currentDir) > 1e-6f, "currentDir must be non-zero");
            Contract.Requires(safeAnchors != null && safeAnchors.Count > 0, "safeAnchors must be non-empty");

            float3 cur = math.normalize(currentDir);
            float bestDot = -2f;
            float3 best = math.normalize(safeAnchors[0]);

            for (int i = 0; i < safeAnchors.Count; i++)
            {
                float3 cand = safeAnchors[i];
                if (math.lengthsq(cand) <= 1e-6f) continue;
                float3 n = math.normalize(cand);
                float d = math.dot(cur, n);
                if (d > bestDot)
                {
                    bestDot = d;
                    best = n;
                }
            }

            return best;
        }

        /// <summary>Computes a safe world-space respawn position above <paramref name="anchorDir"/>.</summary>
        /// <remarks>
        /// Pre: planetRadiusM &gt; 0; clearanceM &gt;= 0.5f; anchorDir non-zero.
        /// Post: length(result) == planetRadiusM + groundHeightM + clearanceM.
        /// Side effects: none.
        /// </remarks>
        public static float3 ComputeSafePosition(
            float3 anchorDir,
            float planetRadiusM,
            float groundHeightM,
            float clearanceM = DefaultClearanceM)
        {
            Contract.Requires(math.lengthsq(anchorDir) > 1e-6f, "anchorDir must be non-zero");
            Contract.Requires(planetRadiusM > 0f, "planetRadiusM must be positive");
            Contract.Requires(clearanceM >= 0.5f, "clearanceM must be >= 0.5 m");
            return math.normalize(anchorDir) * (planetRadiusM + groundHeightM + clearanceM);
        }
    }
}
