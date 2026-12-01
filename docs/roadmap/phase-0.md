# P0 基礎建設

**出口條件**：Unity 專案可開啟；EditMode 測試在 CLI 可跑；資料 schema 與驗證工具可用；所有規範文件就位。

| ID | 項目 | 驗收條件 | 狀態 |
|---|---|---|---|
| P0-01 | 文件骨架（CLAUDE.md、AGENTS.md、rules、design、roadmap） | 本檔存在且使用者確認 | 🟨 |
| P0-02 | 建立 Unity 6 LTS + URP 專案（Windows x64 建置目標）、Input System（手把優先）、`git init`、`.gitignore`/`.gitattributes`（LFS）、鎖定版本；URP 品質分 `PC` 與 `SteamDeck` 兩組設定 | 專案可開；CLAUDE.md 指令已填入真實路徑；兩組品質設定存在 | ✅ |
| P0-03 | `.editorconfig` + Roslyn analyzers、asmdef 骨架（依 overview.md） | 編譯 0 警告；跨 feature 引用 `Internal/` 會編譯失敗 | ✅ |
| P0-04 | `Core/Contracts`（`Contract.Requires/Ensures`，Release 剝除）、`Core/Random/Pcg32` | 單元測試覆蓋；Pcg32 對照官方測試向量 | 🟨 |
| P0-05 | `Data/schemas/*.schema.json`（creature, move, trait, relation, planet-type）+ `tools/validate-data` | 範例資料通過，錯誤資料給出可讀錯誤訊息 | ✅ |
| P0-05a | 資料驗證器錯誤輸入防護（P0-05 子項） | 非標準常數與根層 null 不誤過；錯誤型別不崩潰且保留其他跨檔診斷；CLI 回傳資料錯誤碼 | ✅ |
| P0-06 | JSON → ScriptableObject importer（Editor） | 改 JSON 後重新匯入，registry 可依 id 查詢 | ✅ |
| P0-07 | CI（GitHub Actions + GameCI）跑 EditMode 測試與資料驗證 | PR 上自動跑；失敗會擋 | ✅ |
| P0-07a | CI EditMode 測試加速（P0-07 子項）：移植 PR #14 的 `-releaseCodeOptimization` 與 Library cache restore/save 拆分，並最佳化 `DungeonPlannerTests`（129.7 s）與 `ChunkQuadtreeTests`（94.6 s） | GitHub Actions `editmode-tests` 顯著縮短且全綠；失敗時仍保留 Library cache（球面數學必審過，見 `reviews/P0-07a-P7-01a-gemini.md`；遠端 CI run 46459878161 全綠 27m 21s、4793 passed / 0 failed / 215 skipped，並實測紅燈 run 46437299080 保留快取供下輪命中） | ✅ |

## 未收尾紀錄
[log/phase-0.md](log/phase-0.md)（partial／blocked 才寫；舊紀錄為封存）。
