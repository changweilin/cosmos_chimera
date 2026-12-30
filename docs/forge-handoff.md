# Drive `cosmos_chimera_forge` 雙向對接窗口

- **最後整理日期**：2026-12-30（雙向溝通統一使用 **`gemini-local-mcp`**；歷史批次簽收紀錄請查 `git log -- docs/forge-handoff.md`）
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
| Drive → Game | 主角與十名關主修模驗收 | 🟦 修模中 | 本專案暫維持 `provisional` 模型，待驗收後替換 |
| Game → Drive | `VP-P1-16` 64 支含 2D 投影貼圖＋13 支整塊樹冠／灌木 WorldProps GLB 重建 | ⬜ 待派發重建 | 已於 `AssetOverrideTableBuilder` 暫排除（見 `docs/tech-debt.md#P1-16-A1～A3`） |
| Drive → Game | `P5-12-A1` 7 招非反派 `SYNC-03` VFX FBX 缺 `NodeAttribute` 重匯 | ⬜ 待補交 | 需經 Blender 5.2 重匯並更新 `01b_vfx` 匯出器（補齊 FBX 7.4 檔尾） |
| Drive → Game | 3 份無下游引用缺美術資料檔（`p5_03_wave1`、`p5_05_cuisine`/`batch_07`） | ⬜ 待美術到位 | 暫由 `stage_catalog.py#PENDING_ART_FILES` 排除（`P7-09-VFX-1`） |
| Drive ↔ Game | 30 個更名未對應目錄 ID 映照＋Drive 舊提示文件同步 | ⬜ 待清理 | 同步 `characters/_prompts/skeleton_actions.md`、`creatures/_prompts/skeleton_actions.md`、`AGENT_QUICKSTART.md` 至 158 動作／36 參數 |
| Game 本機 | `STORY_FLAG_REGISTRY` 旗標／差分語法 Parser 接線 | ✅ 已完成 | 已由 `tools/story/compile_story_scripts.py`、`StoryFlagRegistry.cs`、`StoryScriptCatalog.cs` 與 `StoryScriptRuntime.cs` 完成編譯與執行期接線（78 份劇本驗證通過） |
