# 42 首次命中尖峰、短測未交戰與長測 60 Hz GPU 波動

[第 41 輪基準](../terrain-41/README.md) · [第 40 輪基準](../terrain-40/README.md)

沿用 Win64 Mono Release（`Builds/V41/Probe.exe`）、RTX 3060、D3D11、Desktop60、1920 × 1080、3840 × 2160 @ 59.9959 Hz 桌面、半徑 640 m、seed 1、`lava_planet` 草原 #3。每趟獨立程序與工作目錄。

## 1. 短測偶發未交戰

### 根因
- `RunSession.StageOpponent`（`VegetationPlayerProbe.cs`）原本直接挑選 `_wild` 中第一隻 `SpawnRole.Normal` + `Habit.Aggressive` 的野生個體（`cr_ink_stele_adolescent`，棲位 `niche_patrol_hunter` 只含 `crepuscular / nocturnal / diurnal`，無 `cathemeral`），未核對該方向與模擬時刻的晝夜相位。
- `RunSession.StepCombat()` 在 `_encounter.Tick()` **之前** 每 500 ms 執行一次 `StepWildPresence()`。當載入／等待時序恰好在放置對手後的第一個 tick 觸發 `StepWildPresence()` 且相位不符時，對手會立刻被 `Hide`，導致短測全程無法交戰。

### 修正
- `StageOpponent` 改先取 `WildPresence.IsActive(source.Individual.Diel, _weather.PhaseAt(direction, _nowMs))` 為真的普通主動攻擊型個體（實測選定 `trial_thunder_coil_bell`，`diel=Crepuscular`、`phase=Dawn`）；若該星該相位完全沒有相符個體，才以 `DielActivity.Cathemeral` 複製個體退回。保留 `StepWildPresence()` 運作，不關閉真實模擬負載。

### 驗證（`COSMI_COMBAT=1 COSMI_CYCLES=10`，6 趟連續）
- 6 / 6 皆讀到施放與命中事件（`cast` 索引 4–15，`hit` 索引 126–197），未再出現未交戰。

## 2. 首次交戰與首次命中尖峰

### 拆解（`Logs/T42/diag`，`COSMI_COMBAT=1 COSMI_CYCLES=20`）
- **早期交戰（`fr=9`，24.09 ms）**：`toR=10.15 ms` + `R=2.22 ms` + `pR=11.73 ms`
  - `SyncHud` 2.42 ms（`SyncCombatHud` 2.03 ms）＋ UI Toolkit 首次布局／重繪約 7 ms。
  - `StepCombat` 10.49 ms：`_encounter.Tick` 4.97 ms、`BeginCombat` 1.37 ms、`evLoop` 4.07 ms（`AlertStateChanged` 2.22 ms、`Cast` 1.53 ms）。
- **首次命中（`fr=162`，28.40 ms，`gc0=0`）**：`toR=1.96 ms` + `R=1.00 ms` + `pR=25.44 ms`
  - `StepCombat` 24.60 ms：`_encounter.Tick` 15.55 ms（`ResolveWindup` 14.55 ms，其中 `ResolveVolume` 9.51 ms：`ReceiveHostile` 2.17、`HitPlayer` 1.61、`ResolveObjects` 2.47、`ResolveVolumeChemistry` 1.98）、`ApplyObjectEvents` 5.99 ms、`evLoop` 2.54 ms（`Capsule` `CreatePrimitive` 1.34 ms）、`FlushHitFeel` 0.43 ms。

### 修正（零 `Features/Combat/` 規則與 RNG 變動）
- **Mono JIT 預熱（`CombatMonoWarmup.cs`，僅 `#if ENABLE_MONO && !UNITY_EDITOR`）**：實測 `RuntimeHelpers.PrepareMethod` 在 Unity Mono2x 近似無效（僅 +187 ms，尖峰仍在）；改以 `MethodHandle.GetFunctionPointer()` 在載入畫面期間預先編譯戰鬥／命中／物件／化學／回饋／HUD 相關型別與巢狀型別共 `2,559` 個方法（跳過 `1` 個無 IL 方法，耗時 `255.7–261.4 ms`）。
- **戰鬥 HUD 預熱（`GameHudView.cs`）**：建構時預建 5 組 `_moveSlotItems`、5 組 `_frozenPipItems`、6 組 `_keyPromptItems`；`PrepareHudGlyphs` 補齊粗體字形與全部屬性徽章快取，並在 `_loadingOverlay` 下以 `opacity=0` 讓 `_combatSkillPanel` 及其子元件執行一次完整布局／重繪後還原（不碰焦點）。
- **戰鬥回饋與物件反應池（`CombatFeedback.cs`、`ObjectReactionView.cs`、`ObjectPhysics.cs`）**：快取四種內建基本幾何 `Mesh` 並預建 6 個 `PulseVfx` 槽位（移除戰鬥中 `CreatePrimitive` 與 Collider 建立／銷毀）；`ObjectReactionView` 預建 2 組冰殼與 2 組電火花槽位；`ObjectPhysics.Configure` 預建碎片／礦塊／寶石／光影微粒網格。

### 前後對照（`COSMI_COMBAT=1`，單位 ms）

| 測試 | 幀數 | 首次交戰 (`cast+1`) | 首次命中 (`hit+1`) | 最大 | 超時幀 (>16.67) | 備註 |
|---|---:|---:|---:|---:|---:|---|
| `diag`（修正前） | 2,400 | 24.09 | 28.40 | 28.40 | 2 | 未啟用預熱 |
| `combat-check` | 2,400 | 22.31 | 25.17 | 25.17 | 2 | 誤用 `PrepareMethod` |
| `combat-check2` | 2,400 | 12.91 | 9.17 | 12.91 | 0 | `GetFunctionPointer` + HUD 預熱 |
| `combat-short-1` | 1,200 | 11.65 | 8.80 | 11.65 | 0 | |
| `combat-short-2` | 1,200 | 11.94 | 8.47 | 11.94 | 0 | |
| `combat-short-3` | 1,200 | 11.62 | 10.01 | 49.95 | 5 | `fr=56–60` 發生在視窗 `focus=False→True` 切換（56 幀失焦） |
| `combat-short-4` | 1,200 | 12.32 | 8.42 | 12.32 | 0 | |
| `combat-short-5` | 1,200 | 13.04 | 8.43 | 13.04 | 0 | |
| `combat-short-6` | 1,200 | 12.43 | 9.48 | 12.43 | 0 | |
| `combat-long` | 2,400 | 12.07 | 9.08 | 12.07 | 0 | |
| `move-check` | 720 | — | — | 14.01 | 0 | `fr=1` = 10.71 ms |

## 3. 長測 GPU 60 Hz 波動

在 `VegetationPlayerProbe.cs` 新增僅在 `COSMI_GPU_TRACE=1` 啟用的 `gpu-trace.csv`（同步記錄 `FrameTimingManager` 與 `DwmGetCompositionTimingInfo` 292-byte 結構，預設關閉不影響 `input.csv`）。三趟各 10,800 幀（`COSMI_CYCLES=90`）同步以 `nvidia-smi -lms 250` 取樣。

| 模式 | `p95` ms | `p99` ms | 最大 ms | `gpu p95` ms | `gpu p99` ms | `gpu max` ms | `gpu > 6 ms` | `presentWait p95` | 時脈中位數 MHz | GPU 使用率中位數 | 功耗中位數 W | 最高溫 °C | 超時幀 |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| 視窗 (`win-clean`) | 8.007 | 8.730 | 19.878 | 7.487 | 8.480 | 9.330 | **961** | 5.401 | 1,897 | 85% | 158.7 | 75 | 1 |
| 無邊框全螢幕 (`fullscreen`) | 5.283 | 6.408 | 14.263 | 4.636 | 5.024 | 5.814 | **0** | 2.581 | 1,860 | 96% | 169.4 | 77 | 0 |
| 獨佔全螢幕 (`exclusive`) | 5.466 | 6.581 | 15.175 | 4.654 | 5.051 | 6.014 | **1** | 2.520 | 1,845 | 96% | 169.2 | 78 | 0 |

### 結論
- **排除降頻／過熱**：三趟皆維持 `P0` 且節流遮罩集合完全相同（`0x0`／`0x1` gpu_idle／`0x4` sw_power_cap）。視窗模式時脈更高（1,897 vs 1,845–1,860 MHz）、溫度更低（75 vs 77–78°C），但 GPU 使用率從 **96% 掉到 85%**、功耗從 **169.4 W 掉到 158.7 W**。
- **鎖定 DWM 60 Hz 合成搶佔**：桌面 `DwmGetCompositionTimingInfo` 實際更新率為 **59.9959 Hz**（週期 `16.6678 ms`）。視窗模式 961 筆 `gpu > 6 ms` 樣本的累積時間 60 Hz 圓形集中度 `R = 0.909`（82.2% 落在 ±1 ms 內），且直接對齊 DWM VBlank（`lag=0`：`firstSubmitTs` `R=0.921`、平均 `16.03 ms`；`presentCalledTs` `R=0.907`、平均 `0.51 ms`），跨過 VBlank 後 `presentWaitMs` 於 2 幀後同步拉高（相關係數 `0.705`）。
- 切至無邊框全螢幕或獨佔全螢幕後，60 Hz GPU 波動與超時幀幾乎歸零（`961 → 0 / 1`，`gpu p95` 降 38%）。

## 4. 自動化測試與未涵蓋項目
- EditMode（`WildPresence|CombatFeedback|GameHud|FarSceneryMeshesTests|ObjectPhysics`）：`52/52` 通過（`Logs/T42/edit.xml`）。
- PlayMode（`CombatFeedback|GameHud|ObjectPhysics|RunSession`）：54 通過、7 略過、0 失敗（`Logs/T42/play.xml`；先前唯一失敗 `RunSessionProgressionTests.W4_cycle_locks_by_distance_and_focus_attacks_the_lock` 已修正測試選種與 `PackPair` 對齊 `RunEcology.Apply` 後的實際距離並排除對峙個體，單跑 `Logs/T42/play-w4.xml` 1/1 通過）。
- 未涵蓋：Steam Deck 800p 實機、實體鍵盤／手把、玩家手動連招與多對手連戰。
