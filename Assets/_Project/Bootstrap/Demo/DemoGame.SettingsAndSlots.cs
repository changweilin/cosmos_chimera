using System;
using System.IO;
using Cosmimera.Bootstrap.Demo.UI;
using Cosmimera.Creatures;
using Cosmimera.GameData;
using Cosmimera.Lobby;
using Cosmimera.Save;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    public sealed partial class DemoGame
    {
        private UserSettings _settings;
        private string _settingsPath;
        private RuntimePerformanceMonitor _perfMonitor;
        private SaveLoadOutcome _lastSaveLoadOutcome;
        private string _lastRecoveredFromPath;
        private int _pendingDeleteSlot = -1;

        internal UserSettings LiveSettings => _settings;
        internal UnityEngine.InputSystem.InputActionAsset LiveActions => _actions;
        internal SaveLoadOutcome LastSaveLoadOutcome => _lastSaveLoadOutcome;
        internal string LastRecoveredFromPath => _lastRecoveredFromPath;

        private void LoadUserSettingsAndActiveSlot()
        {
            string rootDir = Application.persistentDataPath;
            _settingsPath = Path.Combine(rootDir, SaveSlotStore.SteamCloudSettingsPattern);
            bool isDeck = SteamDeckCompliance.IsSteamDeckEnvironment(
                Environment.GetEnvironmentVariable("SteamDeck"),
                SystemInfo.operatingSystem,
                UnityEngine.Screen.width,
                UnityEngine.Screen.height);
            PerformancePreset defaultPreset = SteamDeckCompliance.DefaultPresetFor(isDeck);
            _settings = UserSettings.Load(_settingsPath, defaultPreset);
            _language = _settings.LocaleCode;

            SaveSlotStore.MigrateLegacySingleSaveIfNeeded(rootDir);
            LoadActiveSlotFromDisk(rootDir);
        }

        private void LoadActiveSlotFromDisk(string rootDir)
        {
            int slot = _settings != null ? _settings.ActiveSaveSlot : 0;
            _savePath = SaveSlotStore.SlotPath(rootDir, slot);
            _save = SaveSlotStore.LoadWithRecovery(
                _savePath,
                _progression,
                StageOfSpecies,
                out _lastSaveLoadOutcome,
                out _lastRecoveredFromPath);
        }

        private CreatureStage? StageOfSpecies(string id) =>
            _database != null && _database.TryGet(id, out CreatureDef d) ? d.Stage : (CreatureStage?)null;

        private void ApplyLoadedUserSettings()
        {
            if (_settings == null)
            {
                return;
            }

            if (_perfMonitor == null)
            {
                _perfMonitor = gameObject.GetComponent<RuntimePerformanceMonitor>();
                if (_perfMonitor == null)
                {
                    _perfMonitor = gameObject.AddComponent<RuntimePerformanceMonitor>();
                }
            }

            SystemSettingsApplier.ApplyAll(_settings, _perfMonitor, _actions);
            SystemSettingsApplier.ApplyAudioBuses(_settings, _bgm, pipeline: _audioPipeline);
            if (_menuHints != null)
            {
                _menuHints.GlyphStyle = _settings.GlyphStyle;
                _menuHints.InvalidateCache();
            }

            _run?.ApplyUserSettings(_settings);
        }

        internal void SaveAndApplySettings()
        {
            if (_settings == null)
            {
                return;
            }

            _language = _settings.LocaleCode;
            try
            {
                if (!string.IsNullOrEmpty(_settingsPath))
                {
                    _settings.Save(_settingsPath);
                }
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
            }

            ApplyLoadedUserSettings();
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (_settings != null)
            {
                SystemSettingsApplier.ApplyAudio(_settings, hasFocus);
            }
        }

        private void StartInitialFlow()
        {
            if (_settings != null && !_settings.PhotosensitivityNoticeAccepted)
            {
                OpenFirstRunOverlay();
                return;
            }

            if (_lastSaveLoadOutcome == SaveLoadOutcome.RecoveredFromBackup ||
                _lastSaveLoadOutcome == SaveLoadOutcome.CorruptedUnrecoverable)
            {
                OpenSaveRecoveryOverlay();
                return;
            }

            StartGameDirectly();
        }

        internal void OpenFirstRunOverlay()
        {
            _overlay ??= new GameOverlayView(transform);
            _overlay.Show(
                "宙獸紀 · COSMIMERA",
                "首次啟動設定 — 語系與光敏性警語");

            _overlay.AddCard(
                "1. 選擇介面語系 / Language / 言語",
                $"目前語系：{_language}",
                "切換語系 (zh-TW / en / ja)",
                () =>
                {
                    CycleLanguage();
                    OpenFirstRunOverlay();
                },
                primary: false);

            _overlay.AddDialogueBox(
                "2. 光敏性與視覺安全警語",
                "本遊戲包含戰鬥閃光與鏡頭震動效果。若您對強光或畫面震動敏感，可於系統設定「無障礙」分頁關閉受擊閃光或調降震動強度。");

            _overlay.AddFooterButton("我已閱讀並同意，進入標題畫面", () =>
            {
                if (_settings != null)
                {
                    _settings.PhotosensitivityNoticeAccepted = true;
                    SaveAndApplySettings();
                }

                if (_lastSaveLoadOutcome == SaveLoadOutcome.RecoveredFromBackup ||
                    _lastSaveLoadOutcome == SaveLoadOutcome.CorruptedUnrecoverable)
                {
                    OpenSaveRecoveryOverlay();
                }
                else
                {
                    OpenTitleOverlay();
                }
            });
        }

        internal void OpenTitleOverlay()
        {
            _overlay ??= new GameOverlayView(transform);
            int slotIndex = _settings != null ? _settings.ActiveSaveSlot : 0;
            bool hasExisting = _save != null && (_save.TutorialDone || !string.IsNullOrEmpty(_save.CharacterId) || _save.Owned.Count > 0);
            string slotSubtitle = hasExisting
                ? $"使用中存檔槽位 #{slotIndex + 1} · Lv.{_progression.LevelOf(_save.PlayerExp)} · 持有宙獸 {_save.Owned.Count}"
                : $"使用中存檔槽位 #{slotIndex + 1}（新冒險）";

            _overlay.Show("宙獸紀 · COSMIMERA", slotSubtitle);

            _overlay.AddCard(
                hasExisting ? "繼續冒險" : "開始新冒險",
                slotSubtitle,
                hasExisting ? "續關" : "開始新檔",
                () =>
                {
                    _overlay.Hide();
                    StartGameDirectly();
                },
                primary: true);

            _overlay.AddCard(
                "存檔槽位管理（3 槽位）",
                "切換槽位、開啟新檔或安全刪除既有存檔（支援 .bak 備份與 Steam Cloud）。",
                "管理存檔槽位",
                () => OpenSaveSlotsOverlay(),
                primary: false);

            _overlay.AddCard(
                "系統設定",
                "畫面、解析度、音量、無障礙與按鍵重綁設定。",
                "開啟系統設定",
                () =>
                {
                    _overlay.Hide();
                    OpenJournalAt(AdventurePanel.Page.System);
                },
                primary: false);

            _overlay.AddFooterButton(_copy.Ui("ui.lobby.quit"), () => Application.Quit());
        }

        internal void OpenSaveRecoveryOverlay()
        {
            _overlay ??= new GameOverlayView(transform);
            int slotNum = (_settings != null ? _settings.ActiveSaveSlot : 0) + 1;
            if (_lastSaveLoadOutcome == SaveLoadOutcome.RecoveredFromBackup)
            {
                string bakName = string.IsNullOrEmpty(_lastRecoveredFromPath)
                    ? ".bak1"
                    : Path.GetFileName(_lastRecoveredFromPath);
                _overlay.Show("存檔自動回復通知", $"槽位 #{slotNum} 主存檔損毀，已自動回退至備份");
                _overlay.AddDialogueBox(
                    "備份回復完成",
                    $"偵測到主存檔寫入中斷或格式損毀，已將損毀檔隔離為 .corrupt，並成功載入最新有效備份（{bakName}）。");
                _overlay.AddCard(
                    "使用回復的存檔繼續",
                    $"Lv.{_progression.LevelOf(_save.PlayerExp)} · 持有宙獸 {_save.Owned.Count}",
                    "確認並繼續",
                    () =>
                    {
                        _lastSaveLoadOutcome = SaveLoadOutcome.LoadedPrimary;
                        _overlay.Hide();
                        StartGameDirectly();
                    },
                    primary: true);
                _overlay.AddFooterButton("切換其他存檔槽位", () => OpenSaveSlotsOverlay());
                return;
            }

            _overlay.Show("存檔損毀警告", $"槽位 #{slotNum} 主檔與所有備份皆無法讀取");
            _overlay.AddDialogueBox(
                "無法自動回復",
                "此槽位的主存檔與 .bak1..3 備份皆已損毀。您可選擇重置此槽位開始新檔，或切換至其他存檔槽位。");
            _overlay.AddCard(
                "重置損毀槽位並開始新檔",
                "清除此槽位的損毀檔案並以全新進度啟動。",
                "重置此槽位",
                () =>
                {
                    int activeSlot = _settings != null ? _settings.ActiveSaveSlot : 0;
                    TryDeleteSaveSlot(activeSlot, reopenOverlay: false);
                    _lastSaveLoadOutcome = SaveLoadOutcome.Fresh;
                    _overlay.Hide();
                    StartGameDirectly();
                },
                primary: true);
            _overlay.AddFooterButton("開啟存檔槽位管理", () => OpenSaveSlotsOverlay());
        }

        internal void OpenSaveSlotsOverlay()
        {
            _overlay ??= new GameOverlayView(transform);
            string rootDir = Application.persistentDataPath;
            SaveSlotSummary[] slots = SaveSlotStore.ListSlots(rootDir, _progression, StageOfSpecies);
            int activeSlot = _settings != null ? _settings.ActiveSaveSlot : 0;

            _overlay.Show(
                "存檔槽位管理",
                $"共 {SaveSlotStore.MaxSlots} 個獨立槽位 · Steam Cloud 同步路徑：{SaveSlotStore.SteamCloudSavePattern}");

            for (int i = 0; i < slots.Length; i++)
            {
                SaveSlotSummary summary = slots[i];
                int capturedIndex = summary.SlotIndex;
                bool isActive = capturedIndex == activeSlot;
                string activeTag = isActive ? " [使用中]" : string.Empty;
                string heading = $"槽位 #{capturedIndex + 1}{activeTag}";

                if (!summary.Exists)
                {
                    _overlay.AddCard(
                        heading,
                        "空白槽位 — 可開始全新冒險",
                        "開始新檔",
                        () =>
                        {
                            _pendingDeleteSlot = -1;
                            TrySwitchSaveSlot(capturedIndex);
                        },
                        primary: isActive);
                    continue;
                }

                if (summary.IsCorrupted)
                {
                    if (_pendingDeleteSlot == capturedIndex)
                    {
                        _overlay.AddActionCard(
                            heading + " [損毀]",
                            "確定要永久刪除此損毀槽位及所有備份？此動作無法復原。",
                            ("確認刪除損毀檔", () => TryDeleteSaveSlot(capturedIndex, reopenOverlay: true), true, true),
                            ("取消", () => { _pendingDeleteSlot = -1; OpenSaveSlotsOverlay(); }, true, false));
                    }
                    else
                    {
                        _overlay.AddActionCard(
                            heading + " [損毀]",
                            "主檔與備份皆無法解析，請刪除重置後重新開始。",
                            ("刪除並重置", () => { _pendingDeleteSlot = capturedIndex; OpenSaveSlotsOverlay(); }, true, false));
                    }
                    continue;
                }

                string charName = string.IsNullOrEmpty(summary.CharacterId)
                    ? "未選角"
                    : BeginnerQuestRules.CharacterDisplayName(summary.CharacterId);
                int lv = _progression.LevelOf(summary.PlayerExp);
                string ngTag = summary.NgPlusUnlocked ? " · 二周目" : string.Empty;
                string savedTime = summary.LastWriteUtcTicks > 0
                    ? new DateTime(summary.LastWriteUtcTicks, DateTimeKind.Utc).ToLocalTime().ToString("yyyy-MM-dd HH:mm")
                    : "-";
                string body = $"{charName} · Lv.{lv} · 宙獸 {summary.CreatureCount} · 試煉 {summary.CompletedTrialsCount}{ngTag} · 存檔時間 {savedTime}";

                if (_pendingDeleteSlot == capturedIndex)
                {
                    _overlay.AddActionCard(
                        heading,
                        $"⚠ 確認永久刪除槽位 #{capturedIndex + 1}（含 .bak1..3 備份）？此動作無法復原。",
                        ("確認永久刪除", () => TryDeleteSaveSlot(capturedIndex, reopenOverlay: true), true, true),
                        ("取消刪除", () => { _pendingDeleteSlot = -1; OpenSaveSlotsOverlay(); }, true, false));
                }
                else
                {
                    _overlay.AddActionCard(
                        heading,
                        body,
                        (isActive ? "續關" : "切換並續關", () =>
                        {
                            _pendingDeleteSlot = -1;
                            TrySwitchSaveSlot(capturedIndex);
                        }, true, true),
                        ("刪除存檔", () =>
                        {
                            _pendingDeleteSlot = capturedIndex;
                            OpenSaveSlotsOverlay();
                        }, true, false));
                }
            }

            _overlay.AddFooterButton("返回", () =>
            {
                _pendingDeleteSlot = -1;
                _overlay.Hide();
            });
        }

        internal bool TrySwitchSaveSlot(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= SaveSlotStore.MaxSlots)
            {
                return false;
            }

            if (_journal != null)
            {
                CloseJournal();
            }

            if (_run != null)
            {
                Destroy(_run.gameObject);
                _run = null;
            }

            if (_lobbyCamera != null)
            {
                _lobbyCamera.gameObject.SetActive(true);
            }

            if (_settings != null)
            {
                _settings.SetActiveSaveSlot(slotIndex);
                SaveAndApplySettings();
            }

            LoadActiveSlotFromDisk(Application.persistentDataPath);
            _riftRefreshEpoch = 0;
            _clearedRiftIndices.Clear();
            _activeRiftIndex = -1;
            SyncRunPartyIdsFromSave();
            if (!string.IsNullOrEmpty(_save.CharacterId))
            {
                SyncSelectedCharacterModel(_save.CharacterId);
            }

            _overlay?.Hide();
            if (_lastSaveLoadOutcome == SaveLoadOutcome.RecoveredFromBackup ||
                _lastSaveLoadOutcome == SaveLoadOutcome.CorruptedUnrecoverable)
            {
                OpenSaveRecoveryOverlay();
            }
            else
            {
                StartGameDirectly();
            }

            return true;
        }

        internal bool TryDeleteSaveSlot(int slotIndex, bool reopenOverlay = true)
        {
            if (slotIndex < 0 || slotIndex >= SaveSlotStore.MaxSlots)
            {
                return false;
            }

            string rootDir = Application.persistentDataPath;
            SaveSlotStore.DeleteSlot(rootDir, slotIndex);
            _pendingDeleteSlot = -1;

            int activeSlot = _settings != null ? _settings.ActiveSaveSlot : 0;
            if (slotIndex == activeSlot)
            {
                if (_run != null)
                {
                    Destroy(_run.gameObject);
                    _run = null;
                }
                if (_lobbyCamera != null)
                {
                    _lobbyCamera.gameObject.SetActive(true);
                }

                _save = new LobbySave();
                _lastSaveLoadOutcome = SaveLoadOutcome.Fresh;
                _lastRecoveredFromPath = null;
                SyncRunPartyIdsFromSave();
            }

            if (reopenOverlay)
            {
                OpenSaveSlotsOverlay();
            }

            return true;
        }
    }
}
