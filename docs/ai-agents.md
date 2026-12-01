# AI Agent 分工與審查

## 分工
- **任務一律由使用者指派**：哪個 AI／工具做哪個項目、誰審查，都由使用者決定。不使用多模型路由。
- Agent 不自行挑選模型、不派工給其他 AI 或 CLI、不替項目預設主責或審查者；項目表不記主責與審查欄。
- 做完一個項目後，在 commit message 寫下一步建議即可（見 `AGENTS.md` §3），由使用者決定是否、交給誰。

## 審查政策（省 token、不阻塞）
- **必審**（完成後標 🟨）：ADR／Api 契約、球面數學、生成重現性、netcode、存檔格式／遷移、資安、數值定案。其餘項目測試全綠即 ✅。審查者由使用者指派。
- **一輪為原則**：只有 high 阻擋；med／low 進 `tech-debt.md`。修完 high 後的複核只看該 diff，最多再一輪。
- 突變測試只用於重現性與 netcode。
- 🟨 不阻擋下游項目開工；審查與實作平行。
- 一切涉及「定案」（ADR、數值、文化敏感）都要使用者最後確認。

## 交接格式
見 `AGENTS.md` §3（commit message 即交接）。

## Claude Code 執行建議
- 長任務用 `docs/roadmap/phase-N.md` 項目 ID 開新 session，只載入該項目需要的文件（遵循 CLAUDE.md 索引）。
- 平行工作：不同 feature 的項目可各開 session（各自 worktree），同一 feature 一次只有一個寫入者。
