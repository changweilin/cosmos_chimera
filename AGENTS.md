# AGENTS.md — AI 工作協定

專案概要、指令、硬性規則與文件索引在 `CLAUDE.md`；本檔只放工作協定。

## 1. 開工（只讀需要的）
1. `CLAUDE.md`
2. `docs/roadmap/README.md` 的「現在」→ 被指派項目所在的 `phase-N.md`／`demo.md` 那一列。歷史只在卡住時查 `git log -- <路徑>`。
3. 若 `docs/open-questions.answers.json` 有尚未消化的回答（對應 `docs/open-questions.html` 仍有該題，或殘留已定案舊題），先依 `docs-and-progress.md` §決策 寫入設計文件並清理兩者；有缺漏或新歧義則保留／開新題卡片。
4. 依改動路徑載入 `.claude/rules/`：
   `Assets/**/*.cs` → `code-contracts.md`、`unity-csharp.md`、`testing.md` · `Data/**`、`tools/**` → `data-content.md` · `docs/**` → `docs-and-progress.md`

所有任務與審查一律由使用者指派；不預設或指定模型，不自行派工。

## 2. 工作邊界
- 只改項目範圍內的檔案；diff 越小越好，不順手重構。
- 同一 feature 同時只有一個寫入者；不動標記 `🔒 <agent>` 的項目。
- 需求不明：查 `docs/open-questions.html`。有「暫定」且只影響 `Data/` 數值 → 照暫定做並在 commit 註明；否則新增問題、**只停該項目**，改做下一個不受影響的項目。

## 3. 完成定義與交接
完成 = 相關測試全綠（EditMode；動到場景／物理加 PlayMode；動到 `Data/` 加 `tools/validate-data`）。然後：
1. **commit message 就是交接**：做了什麼、為何、驗證數字、未做／下一步。
2. 項目表狀態欄改 `✅`；屬於必審類別（ADR／Api 契約、球面數學、生成重現性、netcode、存檔格式／遷移、資安、數值定案）才改 `🟨`，審查只由 high 阻擋（med／low 記進 `docs/tech-debt.md`），🟨 不阻擋下游項目開工；涉及定案須使用者確認。
3. 「下一步」或未收尾阻塞（`🟦`／`⛔`）有變動時，更新 `docs/roadmap/README.md`「現在」與項目表狀態。

## 4. 輸出
- 程式碼優先，只解釋非顯而易見的決策。
- 資料產出必須是符合 `Data/schemas/*.schema.json` 的 JSON，不輸出散文表格。
