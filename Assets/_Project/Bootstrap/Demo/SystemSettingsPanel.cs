using System;
using System.Collections.Generic;
using Cosmimera.Lobby;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// Shared System Settings UI rendered inside <see cref="AdventurePanel.Page.System"/> for both DemoGame and RunSession (P7-10).
    /// Covers display, camera, independent 4-bus audio volumes, accessibility, interactive KB+M/gamepad rebinding,
    /// cross-brand glyph selection, save slot management, and emergency spherical unstuck.
    /// </summary>
    internal sealed class SystemSettingsPanel : IDisposable
    {
        internal enum Section
        {
            Display = 0,
            Audio = 1,
            Accessibility = 2,
            Controls = 3,
            System = 4,
        }

        private readonly struct RebindableActionDef
        {
            internal RebindableActionDef(string actionPath, string displayName)
            {
                ActionPath = actionPath;
                DisplayName = displayName;
            }

            internal string ActionPath { get; }
            internal string DisplayName { get; }
        }

        private static readonly (int w, int h, string label)[] ResolutionPresets =
        {
            (0, 0, "原生解析度"),
            (1280, 800, "1280×800 (Deck 16:10)"),
            (1920, 1080, "1920×1080 (1080p)"),
            (2560, 1440, "2560×1440 (1440p)"),
        };

        private static readonly int[] FpsPresets = { 0, 30, 40, 60, 120, 144 };
        private static readonly float[] ShakeSteps = { 0f, 0.25f, 0.5f, 0.75f, 1f };
        private static readonly int[] TextScaleSteps = { 100, 110, 120, 135 };

        private static readonly RebindableActionDef[] RebindableActions =
        {
            new RebindableActionDef("Player/Jump", "跳躍 / 滑翔"),
            new RebindableActionDef("Player/Sprint", "衝刺 / 翻滾"),
            new RebindableActionDef("Player/Crouch", "潛行蹲伏"),
            new RebindableActionDef("Player/ToggleView", "切換第一／第三人稱視角"),
            new RebindableActionDef("DemoRun/Attack", "攻擊 / 施放招式"),
            new RebindableActionDef("DemoRun/Dodge", "閃避 / 格擋"),
            new RebindableActionDef("DemoRun/Capture", "投擲捕捉器皿"),
            new RebindableActionDef("DemoRun/Interact", "互動 / 對話"),
            new RebindableActionDef("DemoGlobal/Journal", "開啟冒險手冊"),
            new RebindableActionDef("DemoGlobal/Map", "開啟星球地圖"),
        };

        private Section _section = Section.Display;
        private InputActionRebindingExtensions.RebindingOperation _activeRebind;
        private string _rebindingLabel = string.Empty;
        private Action _onRebindChanged;

        internal Section CurrentSection => _section;
        internal bool IsRebinding => _activeRebind != null;

        internal void SetSection(Section section) => _section = section;

        internal void Draw(
            AdventurePanel ui,
            DemoCopy copy,
            UserSettings settings,
            InputActionAsset actions,
            Action saveAndApply,
            Action onCycleLanguage,
            Action onOpenSaveSlots,
            Action onOpenTitle,
            Action onOpenDevSaves,
            Action onQuit,
            bool showManualSave = false,
            Action onManualSave = null,
            bool showReturnToMainWorld = false,
            Action onReturnToMainWorld = null,
            bool showUnstuck = false,
            Func<string> onUnstuck = null,
            Action onOpenAchievements = null,
            Action onExportDiagnostics = null,
            Action onOpenCredits = null)
        {
            ui.Heading(copy.Ui("ui.journal.tab.System"));
            DrawSectionBar(ui);

            if (IsRebinding)
            {
                ui.DialogBox("按鍵重綁等待中", $"請為「{_rebindingLabel}」按下新的按鍵或手把按鈕（按 Esc 取消）。");
                if (ui.Button("取消重綁"))
                {
                    CancelRebind();
                    GUIUtility.ExitGUI();
                }
                return;
            }

            if (settings == null)
            {
                ui.Label("系統設定尚未初始化。");
                return;
            }

            switch (_section)
            {
                case Section.Display:
                    DrawDisplayAndCamera(ui, settings, saveAndApply);
                    break;
                case Section.Audio:
                    DrawAudio(ui, settings, saveAndApply);
                    break;
                case Section.Accessibility:
                    DrawAccessibility(ui, settings, saveAndApply);
                    break;
                case Section.Controls:
                    DrawControls(ui, settings, actions, saveAndApply);
                    break;
                case Section.System:
                    DrawSystemActions(
                        ui, copy, settings,
                        onCycleLanguage, onOpenSaveSlots, onOpenTitle, onOpenDevSaves, onQuit,
                        showManualSave, onManualSave, showReturnToMainWorld, onReturnToMainWorld,
                        showUnstuck, onUnstuck, onOpenAchievements, onExportDiagnostics, onOpenCredits);
                    break;
            }
        }

        private void DrawSectionBar(AdventurePanel ui)
        {
            ui.BeginRow();
            DrawSectionBtn(ui, Section.Display, "畫面／鏡頭");
            DrawSectionBtn(ui, Section.Audio, "音量");
            DrawSectionBtn(ui, Section.Accessibility, "無障礙");
            DrawSectionBtn(ui, Section.Controls, "按鍵重綁");
            DrawSectionBtn(ui, Section.System, "存檔／脫困");
            ui.EndRow();
        }

        private void DrawSectionBtn(AdventurePanel ui, Section target, string label)
        {
            string text = _section == target ? $"★ {label}" : label;
            if (ui.Button(text))
            {
                _section = target;
                GUIUtility.ExitGUI();
            }
        }

        private static void DrawDisplayAndCamera(AdventurePanel ui, UserSettings s, Action saveAndApply)
        {
            ui.Heading("畫面設定");
            ui.BeginCard();
            string modeLabel = s.DisplayMode switch
            {
                DisplayMode.ExclusiveFullscreen => "獨占全螢幕",
                DisplayMode.Windowed => "視窗化",
                _ => "無邊框全螢幕",
            };
            if (ui.Button($"顯示模式：{modeLabel}"))
            {
                s.DisplayMode = (DisplayMode)(((int)s.DisplayMode + 1) % 3);
                saveAndApply();
                GUIUtility.ExitGUI();
            }

            int resIdx = FindResolutionIndex(s.ResolutionWidth, s.ResolutionHeight);
            string resLabel = resIdx >= 0 ? ResolutionPresets[resIdx].label : $"{s.ResolutionWidth}×{s.ResolutionHeight}";
            if (ui.Button($"解析度：{resLabel}"))
            {
                int next = (resIdx + 1) % ResolutionPresets.Length;
                s.SetResolution(ResolutionPresets[next].w, ResolutionPresets[next].h);
                saveAndApply();
                GUIUtility.ExitGUI();
            }

            string presetLabel = s.PerformancePreset switch
            {
                PerformancePreset.SteamDeck800p => "Steam Deck 800p (40fps)",
                PerformancePreset.LowSpec => "低規省電 (30fps)",
                _ => "PC 標準 (60fps)",
            };
            if (ui.Button($"效能預設檔：{presetLabel}"))
            {
                s.PerformancePreset = (PerformancePreset)(((int)s.PerformancePreset + 1) % 3);
                saveAndApply();
                GUIUtility.ExitGUI();
            }

            string fpsLabel = s.TargetFps == 0 ? "依預設檔" : $"{s.TargetFps} FPS";
            if (ui.Button($"幀率上限：{fpsLabel}"))
            {
                int nextIdx = (Array.IndexOf(FpsPresets, s.TargetFps) + 1) % FpsPresets.Length;
                s.SetTargetFps(FpsPresets[nextIdx]);
                saveAndApply();
                GUIUtility.ExitGUI();
            }

            if (ui.Button($"垂直同步 (VSync)：{(s.VSyncEnabled ? "開" : "關")}"))
            {
                s.VSyncEnabled = !s.VSyncEnabled;
                saveAndApply();
                GUIUtility.ExitGUI();
            }

            ui.BeginRow();
            ui.Label($"視野角 (FOV)：{Mathf.RoundToInt(s.FieldOfViewDeg)}°");
            if (ui.Button("FOV -5°", s.FieldOfViewDeg > 55f))
            {
                s.SetFieldOfView(s.FieldOfViewDeg - 5f);
                saveAndApply();
                GUIUtility.ExitGUI();
            }
            if (ui.Button("FOV +5°", s.FieldOfViewDeg < 95f))
            {
                s.SetFieldOfView(s.FieldOfViewDeg + 5f);
                saveAndApply();
                GUIUtility.ExitGUI();
            }
            ui.EndRow();

            if (ui.Button($"簡潔 HUD (Pro HUD)：{(s.ProHudEnabled ? "開" : "關")}"))
            {
                s.ProHudEnabled = !s.ProHudEnabled;
                saveAndApply();
                GUIUtility.ExitGUI();
            }
            ui.EndCard();

            ui.Heading("鏡頭與靈敏度");
            ui.BeginCard();
            ui.BeginRow();
            ui.Label($"鏡頭靈敏度：{s.CameraSensitivity:0.00}x");
            if (ui.Button("靈敏度 -0.25", s.CameraSensitivity > 0.25f))
            {
                s.SetCameraSensitivity(s.CameraSensitivity - 0.25f);
                saveAndApply();
                GUIUtility.ExitGUI();
            }
            if (ui.Button("靈敏度 +0.25", s.CameraSensitivity < 3f))
            {
                s.SetCameraSensitivity(s.CameraSensitivity + 0.25f);
                saveAndApply();
                GUIUtility.ExitGUI();
            }
            ui.EndRow();

            ui.BeginRow();
            if (ui.Button($"反轉水平視角 (X)：{(s.InvertCameraX ? "開" : "關")}"))
            {
                s.InvertCameraX = !s.InvertCameraX;
                saveAndApply();
                GUIUtility.ExitGUI();
            }
            if (ui.Button($"反轉垂直視角 (Y)：{(s.InvertCameraY ? "開" : "關")}"))
            {
                s.InvertCameraY = !s.InvertCameraY;
                saveAndApply();
                GUIUtility.ExitGUI();
            }
            ui.EndRow();
            ui.EndCard();
        }

        private static void DrawAudio(AdventurePanel ui, UserSettings s, Action saveAndApply)
        {
            ui.Heading("獨立音量控制");
            ui.BeginCard();
            DrawVolumeRow(ui, "主音量 (Master)", s.MasterVolume, v =>
            {
                s.SetVolumes(v, s.BgmVolume, s.SfxVolume, s.AmbientVolume);
                saveAndApply();
            });
            DrawVolumeRow(ui, "音樂 (BGM)", s.BgmVolume, v =>
            {
                s.SetVolumes(s.MasterVolume, v, s.SfxVolume, s.AmbientVolume);
                saveAndApply();
            });
            DrawVolumeRow(ui, "音效 (SFX)", s.SfxVolume, v =>
            {
                s.SetVolumes(s.MasterVolume, s.BgmVolume, v, s.AmbientVolume);
                saveAndApply();
            });
            DrawVolumeRow(ui, "環境音 (Ambient)", s.AmbientVolume, v =>
            {
                s.SetVolumes(s.MasterVolume, s.BgmVolume, s.SfxVolume, v);
                saveAndApply();
            });

            if (ui.Button($"視窗失焦時靜音：{(s.MuteWhenUnfocused ? "開" : "關")}"))
            {
                s.MuteWhenUnfocused = !s.MuteWhenUnfocused;
                saveAndApply();
                GUIUtility.ExitGUI();
            }
            ui.EndCard();
        }

        private static void DrawVolumeRow(AdventurePanel ui, string label, float current, Action<float> setter)
        {
            int pct = Mathf.RoundToInt(current * 100f);
            ui.BeginRow();
            ui.Label($"{label}：{pct}%");
            if (ui.Button($"{label} -10%", pct > 0))
            {
                setter(Mathf.Max(0f, Mathf.Round((current - 0.1f) * 10f) / 10f));
                GUIUtility.ExitGUI();
            }
            if (ui.Button($"{label} +10%", pct < 100))
            {
                setter(Mathf.Min(1f, Mathf.Round((current + 0.1f) * 10f) / 10f));
                GUIUtility.ExitGUI();
            }
            ui.EndRow();
        }

        private static void DrawAccessibility(AdventurePanel ui, UserSettings s, Action saveAndApply)
        {
            AccessibilitySettings acc = s.Accessibility;
            ui.Heading("無障礙與視覺舒適度");
            ui.BeginCard();

            int shakePct = Mathf.RoundToInt(acc.ShakeIntensity * 100f);
            if (ui.Button($"鏡頭震動強度：{shakePct}%"))
            {
                int idx = 0;
                for (int i = 0; i < ShakeSteps.Length; i++)
                {
                    if (Mathf.Abs(ShakeSteps[i] - acc.ShakeIntensity) < 0.05f) { idx = i; break; }
                }
                float nextShake = ShakeSteps[(idx + 1) % ShakeSteps.Length];
                s.Accessibility = new AccessibilitySettings(nextShake, acc.HitFlashEnabled, acc.UiTextScalePercent);
                saveAndApply();
                GUIUtility.ExitGUI();
            }

            if (ui.Button($"戰鬥受擊閃光：{(acc.HitFlashEnabled ? "開" : "關")}"))
            {
                s.Accessibility = new AccessibilitySettings(acc.ShakeIntensity, !acc.HitFlashEnabled, acc.UiTextScalePercent);
                saveAndApply();
                GUIUtility.ExitGUI();
            }

            if (ui.Button($"介面字級縮放：{acc.UiTextScalePercent}%"))
            {
                int idx = Array.IndexOf(TextScaleSteps, acc.UiTextScalePercent);
                int nextScale = TextScaleSteps[(idx + 1) % TextScaleSteps.Length];
                s.Accessibility = new AccessibilitySettings(acc.ShakeIntensity, acc.HitFlashEnabled, nextScale);
                saveAndApply();
                GUIUtility.ExitGUI();
            }
            ui.EndCard();
        }

        private void DrawControls(
            AdventurePanel ui,
            UserSettings s,
            InputActionAsset actions,
            Action saveAndApply)
        {
            ui.Heading("手把鍵帽與按鍵重綁");
            ui.BeginCard();

            bool isDeck = SteamDeckCompliance.IsSteamDeckEnvironment(
                Environment.GetEnvironmentVariable("SteamDeck"),
                SystemInfo.operatingSystem,
                Screen.width,
                Screen.height);
            string padName = Gamepad.current != null ? (Gamepad.current.displayName ?? Gamepad.current.name) : string.Empty;
            GamepadGlyphStyle resolved = GamepadGlyphResolver.Resolve(s.GlyphStyle, padName, isDeck);
            string glyphPreview =
                $"{GamepadGlyphResolver.FaceButtonLabel(resolved, 0)} / {GamepadGlyphResolver.FaceButtonLabel(resolved, 1)} / " +
                $"{GamepadGlyphResolver.FaceButtonLabel(resolved, 2)} / {GamepadGlyphResolver.FaceButtonLabel(resolved, 3)}";

            if (ui.Button($"手把鍵帽樣式：{s.GlyphStyle}（目前顯示：{resolved} [{glyphPreview}]）"))
            {
                s.GlyphStyle = (GamepadGlyphStyle)(((int)s.GlyphStyle + 1) % 5);
                saveAndApply();
                GUIUtility.ExitGUI();
            }
            ui.EndCard();

            if (actions == null)
            {
                ui.Label("目前場景未載入 InputActionAsset，無法進行互動式按鍵重綁。");
                return;
            }

            for (int i = 0; i < RebindableActions.Length; i++)
            {
                RebindableActionDef def = RebindableActions[i];
                InputAction action = actions.FindAction(def.ActionPath, throwIfNotFound: false);
                if (action == null) continue;

                string kbBinding = action.GetBindingDisplayString(group: "Keyboard&Mouse");
                string padBinding = action.GetBindingDisplayString(group: "Gamepad");
                if (string.IsNullOrEmpty(kbBinding)) kbBinding = "-";
                if (string.IsNullOrEmpty(padBinding)) padBinding = "-";

                ui.BeginCard();
                ui.Label($"{def.DisplayName}  |  鍵鼠：{kbBinding}  |  手把：{padBinding}");
                ui.BeginRow();
                int kbIndex = FindBindingIndex(action, "Keyboard&Mouse");
                int padIndex = FindBindingIndex(action, "Gamepad");

                if (kbIndex >= 0 && ui.Button($"重綁鍵鼠 · {def.DisplayName}"))
                {
                    BeginInteractiveRebind(action, kbIndex, def.DisplayName + " (鍵鼠)", "Gamepad", s, actions, saveAndApply);
                    ui.EndRow();
                    ui.EndCard();
                    GUIUtility.ExitGUI();
                }

                if (padIndex >= 0 && ui.Button($"重綁手把 · {def.DisplayName}"))
                {
                    BeginInteractiveRebind(action, padIndex, def.DisplayName + " (手把)", "Keyboard", s, actions, saveAndApply);
                    ui.EndRow();
                    ui.EndCard();
                    GUIUtility.ExitGUI();
                }

                if (ui.Button($"還原 · {def.DisplayName}"))
                {
                    action.RemoveAllBindingOverrides();
                    s.ClearBindingOverride(def.ActionPath);
                    SystemSettingsApplier.CaptureInputBindings(s, actions);
                    saveAndApply();
                    ui.Message = $"已還原「{def.DisplayName}」為預設按鍵。";
                    ui.EndRow();
                    ui.EndCard();
                    GUIUtility.ExitGUI();
                }
                ui.EndRow();
                ui.EndCard();
            }

            if (ui.Button("全部按鍵還原為預設值"))
            {
                s.ResetAllBindings();
                SystemSettingsApplier.ApplyInputBindings(s, actions);
                saveAndApply();
                ui.Message = "已將所有鍵鼠與手把按鍵還原為預設值。";
                GUIUtility.ExitGUI();
            }
        }

        private static void DrawSystemActions(
            AdventurePanel ui,
            DemoCopy copy,
            UserSettings s,
            Action onCycleLanguage,
            Action onOpenSaveSlots,
            Action onOpenTitle,
            Action onOpenDevSaves,
            Action onQuit,
            bool showManualSave,
            Action onManualSave,
            bool showReturnToMainWorld,
            Action onReturnToMainWorld,
            bool showUnstuck,
            Func<string> onUnstuck,
            Action onOpenAchievements,
            Action onExportDiagnostics,
            Action onOpenCredits)
        {
            ui.Heading("語系、存檔與脫困");
            ui.BeginCard();

            if (showUnstuck && onUnstuck != null)
            {
                if (ui.Button("緊急脫困 (球面 Unstuck — 傳送至最近安全點)"))
                {
                    ui.Message = onUnstuck();
                    GUIUtility.ExitGUI();
                }
            }

            if (onCycleLanguage != null && ui.Button($"{copy.Ui("ui.lobby.language")}：{s.LocaleCode}"))
            {
                onCycleLanguage();
                return;
            }

            if (showManualSave && onManualSave != null && ui.Button("手動存檔"))
            {
                onManualSave();
                GUIUtility.ExitGUI();
            }

            if (onOpenSaveSlots != null && ui.Button($"存檔槽位管理（目前：槽位 #{s.ActiveSaveSlot + 1}）"))
            {
                onOpenSaveSlots();
                return;
            }

            if (onOpenTitle != null && ui.Button("返回標題畫面"))
            {
                onOpenTitle();
                return;
            }

            if (showReturnToMainWorld && onReturnToMainWorld != null && ui.Button("返回主世界"))
            {
                onReturnToMainWorld();
                return;
            }

            if (onOpenDevSaves != null && ui.Button("開發者測試存檔 (Dev F9)"))
            {
                onOpenDevSaves();
                return;
            }

            if (onOpenAchievements != null && ui.Button("成就進度"))
            {
                onOpenAchievements();
                return;
            }

            if (onExportDiagnostics != null && ui.Button("匯出診斷報告（不含個資）"))
            {
                onExportDiagnostics();
                return;
            }

            if (onOpenCredits != null && ui.Button("製作團隊與開源授權"))
            {
                onOpenCredits();
                return;
            }

            if (onQuit != null && ui.Button(copy.Ui("ui.lobby.quit")))
            {
                onQuit();
                return;
            }

            ui.EndCard();
        }

        private void BeginInteractiveRebind(
            InputAction action,
            int bindingIndex,
            string label,
            string excludeDevice,
            UserSettings settings,
            InputActionAsset actions,
            Action saveAndApply)
        {
            CancelRebind();
            bool wasEnabled = action.enabled;
            if (wasEnabled) action.Disable();

            _rebindingLabel = label;
            _onRebindChanged = saveAndApply;
            _activeRebind = action.PerformInteractiveRebinding(bindingIndex)
                .WithCancelingThrough("<Keyboard>/escape")
                .WithControlsExcluding(excludeDevice)
                .WithControlsExcluding("Mouse/position")
                .WithControlsExcluding("Mouse/delta")
                .OnCancel(op =>
                {
                    op.Dispose();
                    _activeRebind = null;
                    _rebindingLabel = string.Empty;
                    if (wasEnabled) action.Enable();
                })
                .OnComplete(op =>
                {
                    string overridePath = action.bindings[bindingIndex].effectivePath;
                    op.Dispose();
                    _activeRebind = null;
                    _rebindingLabel = string.Empty;
                    if (wasEnabled) action.Enable();
                    if (!string.IsNullOrEmpty(overridePath))
                    {
                        settings.SetBindingOverride($"{action.actionMap.name}/{action.name}", overridePath);
                    }
                    SystemSettingsApplier.CaptureInputBindings(settings, actions);
                    _onRebindChanged?.Invoke();
                })
                .Start();
        }

        private void CancelRebind()
        {
            if (_activeRebind != null)
            {
                _activeRebind.Cancel();
                _activeRebind.Dispose();
                _activeRebind = null;
                _rebindingLabel = string.Empty;
            }
        }

        private static int FindBindingIndex(InputAction action, string group)
        {
            for (int i = 0; i < action.bindings.Count; i++)
            {
                InputBinding b = action.bindings[i];
                if (b.isComposite || b.isPartOfComposite) continue;
                if (!string.IsNullOrEmpty(b.groups) &&
                    b.groups.IndexOf(group, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return i;
                }
            }
            return -1;
        }

        private static int FindResolutionIndex(int w, int h)
        {
            for (int i = 0; i < ResolutionPresets.Length; i++)
            {
                if (ResolutionPresets[i].w == w && ResolutionPresets[i].h == h) return i;
            }
            return -1;
        }

        /// <summary>Cancels any in-flight interactive rebinding operation.</summary>
        /// <remarks>Pre: none. Post: no active InputSystem rebind operation remains. Side effects: disposes rebinding op.</remarks>
        public void Dispose()
        {
            CancelRebind();
        }
    }
}
