# P4 Meta 循環

**出口條件**：地球大廳 → 星海選星 → 遊玩 → 收服/得蛋 → 返回大廳孵化/進化/編隊 → 再出發，完整循環並可存讀檔。
讀：`../design/lobby-meta.md`、`../design/creatures.md`
**開工前需定案**：Q-M4（Q-M3 已定案）

| ID | 項目 | 驗收條件 | 狀態 |
|---|---|---|---|
| P4-01 | 地球大廳場景（母星 9 座聚落、1200 星銀河夜空 `StarField`、星界裂隙與星界入口；待沉浸感人工審查） | 沉浸感審查通過 | 🟨 |
| P4-02 | 星海選星 UI：`ConstellationCatalog` 十星座＝星球類型、3D 球面／季節／元素／BOSS 階級預覽、自訂 seed（Q-M1） | 選星到載入 < 15 s | 🟨 |
| P4-03 | 收服流程與蛋取得 | 任務完成/BOSS 擊敗皆觸發 | ✅ |
| P4-04 | 圖鑑、主動技表、被動技表、關係表（關係網視覺化） | 全部由 Data 自動生成 | ✅ |
| P4-05 | 孵蛋所（依 Q-M3 定案規則） | 孵化結果依資料表 | 🟨 |
| P4-06 | 存檔：格式、版本號、遷移（依 Q-M4） | 舊版存檔可遷移；ID 退役不壞檔 | 🟦 |
| P4-07 | 隊伍編成 UI：6 主力、4 輪替、副手配對提示 | 不合法配對有清楚理由 | 🟨 |
| P4-08 | UI 文案與本地化（繁中/英/日）：字串外部化、自動化三語 key 100% 覆蓋檢查、自帶 CJK 字型缺字掃描與 Steam Deck 800p 截斷檢核 | 字串全部外部化；三語覆蓋與 800p 排版檢查 0 錯誤 | 🟦 |
| P4-09 | 角色／宙獸／技能圖鑑內容與分階解鎖 | 與 Forge 共用結構、Drive 來源可追溯，遭遇／對話／目擊與捕獲／任務／取得分階解鎖 | 🟨 |
| P4-10 | 旅人職業圖鑑與試煉進度存檔（[trainer-battles.md](../design/trainer-battles.md)#旅人圖鑑）：`LobbySave` v15 每職業對戰計數（首戰 basic、累積 10 次 complete）、`completed_trials` 試煉章；結算寫回（放棄 run 不計）、v1–v14 舊存檔遷移與 `Clone()` 修復 | 計數跨 run 累積；放棄 run 不計；遷移測試 | 🟨 |
| P4-11 | 生活技任務解鎖（[creatures.md#嚴格1主1被](../design/creatures.md#嚴格1主1被)、[field-utility-side-quests.md](../design/field-utility-side-quests.md)）：80 項生活技各綁一條主線或支線任務，完成才開放場外效果；未解鎖前生活主動技／被動技只作一般戰鬥招式。存檔記錄已解鎖生活技 | 未解鎖時手冊「生活技能」、副手生活效果與被動場外效果皆不生效、戰鬥效果照常；完成任務後立即生效並重開存檔保留；舊存檔遷移（必審：存檔格式） | ⬜ |
| P4-12 | 一週目完整主線（1–9 號聚落）與二周目七神獸劇情鏈（[lobby-meta.md](../design/lobby-meta.md)#母星球、`#神獸劇情`）：摯友城內迎賓／宿敵城外前哨、食物／候鳥歸途與返鄉搖籃星／武器防具製造主線、兩極永晝永夜神獸一／二周目分流、風林火山跨區漫遊（保留殘血與圖鑑追蹤）、集齊六神獸解鎖第 7 隻「孫子兵法」（細節待 [open-questions.html#Q-M8](../open-questions.html#Q-M8)） | 10 條主線與神獸漫遊／追蹤／二周目分流通過 PlayMode 測試；存檔與進度解鎖遷移通過（必審：存檔格式） | ⬜ |
| P4-13 | 二周目星球家園系統驗收（[lobby-meta.md#星球家園系統](../design/lobby-meta.md#星球家園系統)）：**單機驗收已完成**——建造上限（3 顆 × 128 物件 × 24 駐守宙獸）、GPU 共用實例化材質快取（128 物件共用 ≤ 16 材質，`enableInstancing`）、128 m 距離剔除＋最多 64 個同時啟用 `BoxCollider` 預算（`RunSession.Homestead.cs`）、滿配存檔容量上限（< 512 KB）與超額 JSON 拒絕／解放保留宙獸回歸測試（`HomesteadSaveTests` 12/12、`HomesteadPerformanceTests` PlayMode 通過）。**未做**：多人模式訪問權限邊界（待 P6） | 滿配家園達目標幀率；存檔上限測試與多人訪問權限通過 | 🟦 |
| P4-14 | 存檔可靠性與多槽位管理：`SaveSlotStore`（flush-to-disk 原子寫入、3 代 `.bak1..3` 輪替備份、損毀自動回復與 `.corrupt` 隔離、3 槽位管理、舊 `lobby.json` 遷移與 Steam Auto-Cloud 路徑規格 `tools/steam/steam_autocloud.json`）已接入 `DemoGame`（多槽位管理／兩段確認刪除防呆／損毀回復 UI）與 `LobbySave.Write` | 模擬寫入中斷／JSON 截斷可自動回退備份不壞檔；多槽位隔離測試通過（必審：存檔格式） | 🟨 |
