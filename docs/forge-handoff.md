# Drive `cosmos_chimera_forge` 雙向對接窗口

- **最後整理日期**：2027-01-01（雙向溝通統一使用 **`gemini-local-mcp`**；歷史批次簽收紀錄請查 `git log -- docs/forge-handoff.md`）
- **Drive 交接窗口**：`GAME_SYNC_HANDOFF.md`（Google Doc，File ID：`10QzLpZyplkg2gYtYlzfovEMruHKT2ugPv47zDxqWT-A`，[開啟檔案](https://docs.google.com/document/d/10QzLpZyplkg2gYtYlzfovEMruHKT2ugPv47zDxqWT-A/edit)）
- **職責邊界**：本專案維護 Unity 規則層、骨架／Animator／Socket 契約、`Data/` 與實機匯入；Drive 端維護角色／宙獸／招式模型、立繪、動作預覽與 QA。

## 一、Drive 核心資源與規範索引

| 名稱 | File / Folder ID | 用途 |
|---|---|---|
| `cosmos_chimera_forge/` | `1AQR7UfEk7lL85rHHiZTK9PBOHc4GcEC0` | Drive 專案根目錄 |
| `GAME_SYNC_HANDOFF.md` | `10QzLpZyplkg2gYtYlzfovEMruHKT2ugPv47zDxqWT-A` | Drive 端雙向交接窗口（Google Doc，勿以純文字覆寫） |
| `_game_specs/` | `1OJCpQSK8zIM6heO9WMP45j-1Vw8GE53h` | 遊戲端唯讀規格 SSOT 快照 |
| `CLOUD_AGENT_PLAN.md` | `16e5UPrfd3v2ttGRUKOmt6MjxDplgN7Nt` | 雲端 Agent L0 總入口計畫 |
| `DIRECTORY.md` | `1sIl3kDjMX-06AMSYLmfds39MRx58uY2ui0jsvDDhgrQ` | 單一管線扁平化目錄規範 |
| `FILE_NAMING_CONTRACT.md` | `14szX8nNm5v8HFiSKKt1KgaMu6AZur22bk9aM9UHlJn8` | 個別 ID 目錄檔案命名契約（保留 `form1..4`） |
| 宙獸 3D 模型六維評分總表 | `1bsCUkSemeMyiY4BPQGvSxJuU-mU9pec-CLoV96p03Ro` | 全目錄宙獸模型評分主表 |
| 招式 3D 動畫六維評分總表 | `1MgA96_w0V0r4JOybL8u8Tz3x9qoiaFsSDJ4yx6RnZGo` | 全目錄招式評分主表 |

## 二、現行雙向對接 SOP

1. **Drive → Game（拉取新資產）**：透過 `gemini-local-mcp` 與 `GAME_SYNC_HANDOFF.md` 確認交付與 QA（Grade A · P3）及命名契約 → 落位至 `Assets/_Project/Art/{Characters,Creatures,VFX}/` → 同步 `Data/` 與 `docs/design/` → 跑 `tools/validate-data` 與對應 Unity 測試 → 回報簽收並更新 `GAME_SYNC_HANDOFF.md`。
2. **Game → Drive（推送規格與派工）**：凡改動 `Data/character-anims/`、`Data/creature-grip-anims/`、Socket 掛點、Animator 參數或演出需求，同步 `_game_specs/` 並透過 `gemini-local-mcp` 通知與更新 `GAME_SYNC_HANDOFF.md`。

## 三、未完待辦與外部待交付項目

| 方向 | 項目 | 狀態 | 備註 |
|---|---|---|---|
| Drive → Game | 主角與十名關主修模驗收 | 🟦 待人工美術審核 | `_studio_20261230` 已全數技術交付（3 主角 `T1-01` + 10 關主 `T1-02` 皆具 `20261230_review/index.html` 與 `03_final.glb`；主角動畫為 158 條 vs 舊版 163–164 條），目前維持 `adoption: false`，待人工審核通過後再替換 `目前採用版本.json` 與本機 `provisional` 模型 |
| Game → Drive | `VP-P1-16` 52 支 `flora_rocks/` 內嵌貼圖（`imgs=1`）＋14 支整塊樹冠／灌木 WorldProps GLB 重建 | 🟦 部分完成 | 2026-12-30 二進位抽樣檢驗：52 支 `proc05` 皆為 512×512 不透明 RGB PNG（0 alpha-cutout），Python 烘焙 `COLOR_0`＋移除貼圖可立即瘦身 95–98% 但高對比瓦片有色階扁平化（最差 `tree_tall_pine_lod1` `MAE=0.1484`）；`AG-01 v12`（`imgs=0`）已直接覆蓋其中 4 對／8 支（`tree_tall_pine`、`rock_granite_tor`、`rock_hex_columns`、`rock_sandstone_ledge`）及 8 支核心 `world_props/`，餘 22 對 `proc05` 與 14 支整塊樹冠／作物／地標待擇一採 Python 瘦身或 Blender 重建 |
| Drive → Game | `P5-12-A1` 7 招非反派 `SYNC-03` VFX FBX rev 86 對齊 | ✅ 7/7 rev 86 就緒 | `moves/fbx74_vfx_exporter.py`（rev 86）已完成 `light_photon_flash`、`wind_monsoon_domain` 無損 AST 升級並驗證 `valid: true`（舊 rev 80 已備份至 `rev88_sync_archive_20261230`）；7/7 招與 `gear_hands_gauntlet_pair.glb` 可直接執行 `python tools/sync_ready_forge_assets.py --verify-sha256` 拉回本機 |
| Drive → Game | 3 份無下游引用缺美術資料檔（`p5_03_wave1`、`p5_05_cuisine`/`batch_07`） | 🟦 批次升級腳本就緒 | 2026-12-30 實測 `fbx74_vfx_exporter.py --upgrade-fbx` 可單次無損修補全部 6 項 rev 86 缺陷（4 抽樣 `valid: true`、頂點／法線／材質／關鍵幀 bit-identical，無需重跑 Blender），已新增 `tools/upgrade_p5_05_vfx_rev86.py` 可一鍵升級 60 招＋刷新 manifest＋自動備份舊檔；`p5_03_wave1` 7/8 活躍就緒（`_deprecated/line_wood_rafflesia_walker` 技術上 12 檔完整但暫維持封存待確認棄用原因） |
| Drive ↔ Game | 宙獸目錄 ID 映照重建＋Drive 提示文件與動作規格同步 | ✅ 已完成 | 3 份 Drive 提示文件（158 動作／36 參數／69 宙獸動作）與 `_game_specs/anims/creature-grip-anims.json` 皆已與本機對齊；Drive `folder_to_game_id_mapping.json` 已升級至 v2.0（146 筆：含 27 條更名＋19 條 P5-13＋10 條試煉 BOSS＋5 條 Wave1 活躍線，舊版已歸檔至 `rev88_sync_archive_20261230`） |
| Game 本機 | `STORY_FLAG_REGISTRY` 旗標／差分語法 Parser 接線 | ✅ 已完成 | 已由 `tools/story/compile_story_scripts.py`、`StoryFlagRegistry.cs`、`StoryScriptCatalog.cs` 與 `StoryScriptRuntime.cs` 完成編譯與執行期接線（78 份劇本驗證通過） |
| Drive → Game | `objects` 7 條軌道（`AG-00`～`AG-06`）2026-12-31／2027-01-01 `Release/` 更新同步與 `AssetOverrideTable` 重建 | ✅ 已完成 | 依 ADR-0017 安裝 `com.unity.meshopt.decompress@0.3.0-exp.1` 並同步更新 `THIRD_PARTY_NOTICES.md`／`credits.json`；`sync_objects_release_glbs.py` 支援 `strip_prefix`／`include_exact` 與舊目錄清理，17/17 項同步完成（SHA-256 全過、0 錯誤）。修復 5 套 `ModularKit` 材質漂白（改 `orig * tint`）、量化 GLB 根節點縮放（`MeasureBounds`／`InstantiateVisual` 保留 `KHR_mesh_quantization` 縮放，修 AG-02 `32.767` 與 AG-04 節點縮放）、AG-01/02/05 執行期歸一化與重複 `CapsuleCollider`、並接通 AG-03 主手武器模組組裝（`Sword`/`Dagger`/`Greatsword`）。重建 `AssetOverrideTable.asset`（667 overrides）。驗證：EditMode 43/43、PlayMode 15/15（含 `ForgeObjectsRuntimeIntegrationTests` 掃描全部 667 筆 override、6 View 實例化、`background_lite3` 10 星 `.gltf`+`AnimationClip` 與 `RunSession` 零例外；5 capture skip）、GPU 截圖 `COSMIMERA_CAPTURE=1` 7/7 輸出並目視驗收通過（`Logs/forge_objects_verify/01..07_*.png`）、`validate_data.py` 0 錯誤 0 警告。備註：`npc_modular_v18`／`npc_unity_30_v18` 為 JSON＋30 支 `.bytes`（非 `.glb`），尚未接入執行期 loader |
| Game 本機 | 6 支 `ModularKit` EditMode 測試驗收 | ✅ 已完成 | Unity EditMode 實跑通過：6 支套件 24/24 全綠（`FloraRocks`/`Gear`/`LifeFlowGrammarAssembler`/`Prop`/`Settlement`/`Vehicle` 各 4/4；另含 `AssetOverrideTableTests` 10/10 與 `LandmarkModularKitTests` 9/9，合併驗證 43/43 通過） |
| Game 本機 | 其餘物件軌道執行期 View 接線（`Vehicle`／`Gear`／`LifeFlow`／`FloraRocks`／`Settlement`） | ✅ 已完成 | 已以 fallback-safe 模式完成接線：`FieldSpecimenView`+`RunSession`（`VehicleModularKit`）、`CreatureGearAttachments`（`GearModularKit`，保留 `Gear_<slotKey>` 命名契約）、`PopulaceView`+`RunSession`（`LifeFlowGrammarAssembler`）、`ScatterField`/`CropFieldView`/`LandformFeatureView`+`RunSession.Environment`（`FloraRocksModularKit`）、`SettlementView`/`DungeonDressing`（`SettlementModularKit`） |
