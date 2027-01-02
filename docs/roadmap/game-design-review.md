# 遊戲設計審查與優化待辦（非角色系統）

本清單追蹤遊戲設計審查提出之 **P0 / P1 / P2** 改善項目（排除正在設計中的角色相關項目），隸屬於 [路線圖總覽](README.md) 與 [P7-14](phase-7.md)。

> 凡涉及修改 `docs/design/` 規格或必審類別（`Api/` 契約、球面運算、生成重現性、網碼、存檔遷移、最終平衡），須依 `.claude/rules/docs-and-progress.md` 先經使用者確認後再實作。
> 狀態：⬜ 未開始 · 🟦 進行中 · 🟨 待必審 · ✅ 完成 · ⛔ 阻擋

| ID | 優先級 | 項目 | 影響檔案／系統 | 驗收重點 | 狀態 |
|---|---|---|---|---|---|
| `GD-01` | P0 | 收斂規格 SSoT 衝突並移除裝備耐久 | `combat-feel.md`, `crafting.md`, `field-utilities.md`, `combat.md`, `creatures.md`, `planet-world.md`, `lobby-meta.md`, `DamageModel.cs` | 移除武器／防具耐久與維修循環（維修技轉型為限時增益）；修正 `DamageModel` 雙重等級差；統一副手生活技器皿規則、角色獨立 HP 敘述與主線解鎖星球尺寸單一口徑。 | ✅ |
| `GD-02` | P0 | 重做戰鬥手感與風險報酬（格擋／AI／武器協同／天氣／閃避） | `combat.md`, `crafting.md`, `planet-world.md`, `Data/balance.json`, `Combat/` | 完美格擋改「命中前按下 150–180 ms」且免傷（或 ≤10% 擦傷）不扣架勢；AI 取消 45% 隨機完美閃避反致玩家失衡，改為可讀架招姿態博弈；武器距離／陰陽不匹配改軟性協同（基礎倍率與通用附魔常駐、匹配加共鳴獎金）；翻滾 CD 與天氣脫鉤；閃避 `MISS` 改擦傷（Graze）。 | ✅ |
| `GD-03` | P0 | 手把組合鍵消歧與 Steam Deck HUD 精簡 | `controls.md`, `ui.md`, `RunSession.Gui.cs`, `GameHudView` | 強化招式（Plus Move）改為點按 `RB` 切換「下一招強化（Arm Toggle）」，消除 `LB+RB+面鍵` 三鍵並按；解決探索 `Tab` 與 `LB+十字鍵` 衝突（安全區入口改單一互動或獨立捷徑）；依探索／戰鬥自動淡出非必要 HUD；殘留 IMGUI 互動選單遷入 UITK（註：重綁已於 P7-10 完成，保留實機 Deck 驗收）。 | ✅ |
| `GD-04` | P1 | 降低副手組隊與生活技「工具人」門檻、內建弱點記憶 | `creatures.md`, `field-utilities.md`, `field-utility-side-quests.md`, `PartnerLoadout` | 移除「副手 10 維先天元素 < 主力抗性×2」硬限制並提供進化前超階預警；命中或 `basic` 圖鑑永久在血條旁顯示已探明弱點／抗性（`scout_potential` 改為初見全透視＋詞綴／掉落預覽）；基礎通行／生活技持有即用、60 條支線改解鎖強化與配方；8 類製造技改綁聚落／家園解鎖。 | ✅ |
| `GD-05` | P1 | 壓平 3★ 裝備材料曲線、附魔可控化與料理跨場保留 | `crafting.md`, `cuisine.md`, `Food/`, `Save/` | 下修加工比（4:1–5:1）並移除 3★ 裝備疊 64 份 1★ 材需求；附魔改三選一或可保留原詞綴；食材與加工品常駐倉庫、出戰可攜帶上限（如 6 份）成品便當，野外現做保留品質／回血加成。 | ✅ |
| `GD-06` | P1 | 母星前期導航傳送提前與「母星 vs 星隙」分工 | `lobby-meta.md`, `planet-world.md`, `demo-runbook.md` | 抵達 2 號部落即開放聚落間傳送、4 號小鎮「候鳥歸途」升級為野外隨時回城＋跨天體往返搖籃星；補齊 `M` 鍵球面地圖（聚落／道路／海陸／圖釘）；星隙改免費入場並強化詞綴個體／稀有蛋／高階附魔材獨佔回報，進化素材改作選配加詞綴／定向掉落。 | ✅ |
| `GD-07` | P1 | 消除隱藏屬性傷害乘數、修正 `d=1` 開局等級與補齊 TTK 模擬 | `Data/balance.json`, `level-progression.md`, `derived-stats.md`, `tools/balance/` | 逐步將 `element_damage_permille` 與 `ailment_buildup_permille` 收斂回 `1000`；`d=1` 開局調為野生 LV7–9／菁英 LV10／BOSS LV11–12（或下調御三家起始等級）；明定目標 TTK（野生 8–15 s、菁英 25–40 s、BOSS 90–180 s）並擴充 `LV15 1v1`、`LV50 2v2+裝備`、`LV75 BOSS` 三切面模擬。 | ✅ |
| `GD-08` | P2 | 新手前 10 分鐘補入「球形曲率 × 化學互動」記憶點 | `beginner-quest.md`, `BeginnerQuestFlow.cs` | 搖籃星第 5 階段首次捕獲後，必須[點燃觀測站乾草並乘上升氣流](../design/beginner-quest.md#grass-updraft)，鏡頭從天頂母星轉向弧形地平線與 BOSS 光柱。 | ✅ |
| `GD-09` | P2 | 規則層局部繞障與己方夥伴單向讓位 | `Encounter.cs`, `RunSession.cs`, `tech-debt.md` (`D0-E3`/`D0-W2`) | 加入確定性切平面 3–5 射線／勢場繞障以改善海灣與密林卡位；己方夥伴與主控間改採夥伴單向讓位，避免推擠瞄準或格擋中的玩家。 | ✅ |
| `GD-10` | P2 | 多人合作（2–4P）動態縮放與跨玩家協同設計 | `multiplayer.md`, `Combat/`, `Net/` | 補齊 BOSS HP／失衡槽依人數縮放（如 `1.0/1.6/2.1/2.6×`）、跨玩家元素反應連攜提示與雙方超載充能、可中斷之隊友救援互動規則。 | ✅ |

> **結案紀錄（2027-01-02）**：`GD-01`–`GD-10` 全數完成必審與使用者平衡簽收（`✅`）。`GD-07` `v5_0`（`f6_t4_s-15`，72 隻幼年體零和修正／130 招威力更新）已升格入 `Data/_catalog/` 並重匯 `Assets/_Project/Data/`：**LV15 1v1** 雙 seed gap `8.00%`/`8.89%`（holdout `7.11%`）、**LV50 1v1** 雙 seed gap `7.56%`/`9.33%`（holdout `10.33%` / std `2.97%`）、三切面 **TTK** LV15 `14.9 s` / Elite `27.5 s` / BOSS `113.4 s`（皆在目標帶內，通關率 `71.67%`）。非阻擋 Med/Low 債務保留於 `docs/tech-debt.md`。

## 建議批次順序

1. **第一批（止血與統一口徑）**：`GD-01` – `GD-03`
2. **第二批（構築經濟與節奏平衡）**：`GD-04` – `GD-07`
3. **第三批（體驗打磨與多人深化）**：`GD-08` – `GD-10`
