# Wave 5 — `1f9a3a11` 5 份 Schema 合規回歸審查報告（Review 項目 A）

- **審查日期**：2026-12-15（+08:00）  
- **對應基準 Commit**：`1f9a3a11`（2026-12-14 更新之 5 份 Schema）  
- **驗證引擎**：Python `jsonschema` 4.23.0（Draft 2020-12）＋ `referencing.Registry` 完整載入 `_game_specs/schemas/` 相依基礎 Schema（含 `common.schema.json`、`creature.schema.json`、`move.schema.json`、`trait.schema.json`、`craft-grip.schema.json`）  
- **總體結論**：**PASS（適用既有資料檔 5 檔／1,738 筆全數 0 schema errors，無須對既有交付物產出破壞性修正補丁）**

## 1\. 五份 Schema 逐一驗證統計

| Schema（`1f9a3a11`） | 適用既有檔數 | 驗證筆數 | Schema 錯誤數 | 已修復數 | 審查結論 |
| :---- | :---: | :---: | :---: | :---: | :---- |
| `achievement.schema.json` | 1 | 36 | 0 | 0 | **PASS**（`sm16/achievements.json` 全數通過） |
| `audio-manifest.schema.json` | 1（另清查 6 份資產包清單） | 75（另含 83 筆 WAV 資產） | 0（資產包清單屬不同領域，詳見 §2.2） | 0 | **PASS（含領域分界備註）** |
| `craft-item.schema.json` | 2 | 835（792 裝備 \+ 43 素材） | 0 | 0 | **PASS**（`sm02/pa26--craft-items.json`、`pa26--craft-materials.json` 全數通過） |
| `craft-recipe.schema.json` | 1 | 792 | 0 | 0 | **PASS**（`sm02/pa26--craft-recipes.json` 全數通過，且 `costs`/`gains` 參照 0 缺漏） |
| `dedicated-server-config.schema.json` | 0（附 1 份參考範本） | 0（範本 1 筆） | 0 | 0 | **PASS（無既有 JSON；C\# 合約 15/15 欄位 1-to-1 吻合）** |

## 2\. 逐項審查明細

### 2.1 `achievement.schema.json`（`1cs_0zrI9gS4VPstdF7qcLOeTdEreRKY7`）

- **驗證目標**：`sm16_achievements_and_diagnostics_patch/achievements.json`（`1oPFEA-8CKPP6-8qtCicNkfzE1SqeEfIZ`）  
- **結果**：36 筆成就定義（`schema_version: 1`, `catalog_version: "1.0.0"`, `feature: "P7-13"`）全數通過 Draft 2020-12 驗證，**0 errors**。  
- **備註**：同資料夾內 `achievements.zh-TW.json`、`achievements.en.json`、`achievements.ja.json` 為三語本地化字串對照表，非成就結構定義檔；同目錄內 `achievement.schema.json` 檔案大小（4,979 bytes）與 `_game_specs/schemas/achievement.schema.json` 一致。

### 2.2 `audio-manifest.schema.json`（`1xr7vR6mSHVXIxEXMAO64ffFyfRvuQoDG`）

- **適用目標**：`sm24_audio_routing_and_budget_patch/audio-manifest.json`（`1Ghj-q__orPd2NZBDNdLNJjiGZLlvf2zC`）  
  - **結果**：1 份完整執行期音訊路由與記憶體預算清單（`schema_version: "1.0.0"`, `spec: "cosmimera-audio-manifest/1"`, `base_commit: "9df5573b"`），涵蓋 6 buses、7 routing\_states、10 element\_sfx\_profiles、25 bgm\_tracks、20 boss\_mythic\_encounters、7 shared\_sfx\_pools（合計 75 筆結構條目），**0 errors**。  
- **清查但屬不同領域之檔案**：`audio/{combat,creatures,dungeon,elements,ui,weather}/audio_manifest.json`（共 6 檔，合計 83 筆 WAV 資產：combat 14、creatures 11、dungeon 6、elements 36、ui 11、weather 5）。  
  - **差異說明**：這 6 份檔案於 2026-12-08 產出，用途為 **Track 03 WAV 資產包交付清單（pack inventory）**，頂層欄位為 `schema_version: "cosmimera-audio-manifest/1"`、`track`、`task_id`、`pack_id`、`audio_spec`、`total_count`、`missing`、`assets`（含 `measured_lufs`、`peak_dbfs`、`duration_ms`、`source_license`）。  
  - 若強行以 SM-24 `audio-manifest.schema.json` 驗證，每檔會產生 11 項結構不符（缺 9 個執行期路由必填鍵、`additionalProperties: false`、`schema_version` semver 格式），合計 66 項不符。  
  - **處置建議**：**不應**將這 6 份資產包清單改寫為執行期路由格式（會遺失 WAV 響度與授權盤點資訊）；建議後續為 `audio/*/audio_manifest.json` 另立專屬 `audio-pack-inventory.schema.json`，並將其 `schema_version` 區隔為 `cosmimera-audio-pack-inventory/1`，避免與 SM-24 的 `spec: "cosmimera-audio-manifest/1"` 混淆。

### 2.3 `craft-item.schema.json`（`1chToAVeanFxtwa69vqdqwG4TAvGktsYd`）與 `craft-recipe.schema.json`（`162SMtVoClAgNR2WnOGgPasQt7Y0CoeRM`）

- **驗證目標（`sm02_catalog_promotion_patch/`）**：  
  - `pa26--craft-items.json`（`1CzyleUOwQ2yWALdccoK79vYycssIVKgY`）：792 筆裝備（792 unique IDs），**0 errors**。  
  - `pa26--craft-materials.json`（`1Ofl8qKDypEzatDy2q2HgZFWo-7qNU2Xj`）：43 筆素材（43 unique IDs），**0 errors**。  
  - `pa26--craft-recipes.json`（`1qYsQgmkFIjdNCQ2stpuGxxp9J6yUZ37J`）：792 筆配方（792 unique IDs），**0 errors**。  
- **跨檔參照完整性**：792 筆配方之所有 `costs[].itemId` 與 `gains[].itemId` 皆存在於 `pa26--craft-items.json` ∪ `pa26--craft-materials.json`（0 缺漏）。  
- **`wave4_consolidated_import_and_l10n_v3/merged_finals/`（`1L6pJhouDiYj6kp12l5QhjTGed4tyl2HW`）清查**：已逐一檢視全部 14 份檔案（`credits.final.json`、`p3_26_seasonal_{foods,ingredients,weather_exclusion}.final.json`、`p3_31_niches.final.json`、`p4_09_codex_l10n_tiered.final.json`、`p5_03_wave1_creatures.final.json`、`p5_10_trial_boss_v2--{l10n,skills_l10n}.final.json`、`p5_11_12_mythic_3star--l10n.final.json`、`p5_12_blackhole_and_amateurs--l10n.final.json`、`p5_13_catalog_131_trilingual_l10n.final.json`、`p7_02i_beginner_quest_copy.final.json`、`store_copy.final.json`），確認其中 **0 份**屬 `craft-item` 或 `craft-recipe` 資料檔。

### 2.4 `dedicated-server-config.schema.json`（`1fHqVgeBm9Oo1cTsyeV_kcC95F-ysPqSR`）

- **既有 JSON 清查**：`sm12_dedicated_server_ops_patch/`（`1QfgnjBFvd1qEJKyVt8PqwKVw1tJTiIUS`）內僅含 4 支 C\# 程式／測試檔（`DedicatedServerConfigContracts.cs`、`ServerAdminCommandMachine.cs`、`PacketFuzzGuard.cs`、`DedicatedServerOpsTests.cs`）、`.patch`、`audit_report.json`、`manifest.json` 與 `README.md`，**無既有伺服器設定 JSON 檔**。  
- **C\# 合約 1-to-1 一致性比對**：比對 `DedicatedServerConfigContracts.cs`（`1kkiq16wXmi84r-veMXl4oSl1Jh8MRHKH`）之 `IsSupportedKey` 與 `dedicated-server-config.schema.json` 全部 15 個屬性（`room_name`、`port`、`discovery_port`、`mode`、`planet_type`、`max_players`、`tick_rate`、`password_hash`、`seed`、`seed_rotation`、`seed_rotation_interval_minutes`、`whitelist_enabled`、`max_packet_bytes`、`max_packets_per_second`、`max_bytes_per_second`），達成 **15/15 完全吻合（0 缺漏、0 多餘）**，且數值邊界與預設值一致。  
- **參考範本交付**：已隨本次審查附產 `dedicated-server-config.reference.json`（依據 Schema 預設值與合法 `port: 7777`、`discovery_port: 7778`、`seed: 20261215`），並通過 Draft 2020-12 驗證（**0 errors**），可供 SM-12 實機部署與 `tools/release/preflight.py` 測試使用。

## 3\. 邊界合規聲明

- 本次審查全程僅讀取既有資料夾與 `_game_specs/schemas/`，**未修改**任何既有交付物、`_game_specs/`、`game_inbox.json`、`forge_outbox.json`、`GAME_SYNC_HANDOFF.md` 或 `CLOUD_AGENT_PLAN.md`。  
- 所有審查報告與參考範本均獨立交付於 `data_drafts/audits/wave5_schema_1f9a3a11_compliance/`。