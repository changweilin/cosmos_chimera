# Roadmap 索引

進度文件分兩層，只讀到需要的那層：

| 層 | 檔案 | 內容 | 何時讀 |
|---|---|---|---|
| 1 | 本檔 | 階段總覽、**現在**該做什麼 | 每次開工 |
| 2 | `demo.md`、`phase-N.md` | 出口條件、項目表（驗收／狀態） | 被指派到某項目 ID 時 |

任務與審查由使用者指派（必審類別見 `../../AGENTS.md`）。延後項目：`../tech-debt.md`。待決問題：`../open-questions.html`。歷史查 `git log -- <路徑>`。
狀態：⬜ 未開始 · 🟦 進行中 · 🟨 待審 · ✅ 完成 · ⛔ 阻塞

| 階段 | 目標（出口條件） | 狀態 | 檔案 |
|---|---|---|---|
| **D0 初始 demo** | 大廳→選星→程序化星球探索戰鬥收服→BOSS→結算存檔（**優先**） | 🟨 | [demo.md](demo.md) |
| P0 基礎建設 | Unity 專案、規範、資料 schema、CI 可跑測試 | 🟨 | [phase-0.md](phase-0.md) |
| P1 星球垂直切片 | 可在 R=640 m 的程序化 cube-sphere 上繞一圈，卡通渲染 | 🟦 | [phase-1.md](phase-1.md) |
| P2 宙獸與戰鬥核心 | 御三家可召喚、輪替、施招，對木樁/簡單敵人戰鬥 | 🟨 | [phase-2.md](phase-2.md) |
| P3 世界生成 | 程序化地貌/道路建築 + 區域/地城/BOSS，一場完整 run | 🟦 | [phase-3.md](phase-3.md) |
| P4 Meta 循環 | 地球大廳選星、圖鑑/各表、收服/蛋/進化、存檔 | 🟦 | [phase-4.md](phase-4.md) |
| P5 內容擴量 | AI 批次宙獸管線產出 ≥ 60 條進化線並平衡 | 🟦 | [phase-5.md](phase-5.md) |
| P6 多人 | LAN/自建伺服器 1–4 人合作 + 對抗 | 🟨 | [phase-6.md](phase-6.md) |
| P7 打磨與發行 | 效能、音效、新手引導、建置發行 | 🟦 | [phase-7.md](phase-7.md) |

階段狀態 = 該檔項目表的最差非完成狀態；項目表才是真實來源，改項目時順手同步本表。

## 依賴
```
P0 ─▶ P1 ─▶ P3 ─▶ P4 ─▶ P7
  └─▶ P2 ─┘      ▲
        └─▶ P5 ──┘
P1+P2 ─▶ P6（可與 P4/P5 平行）
```
P1 與 P2 可平行（不同 feature、不同 session）。

## 現在（2026-12-15）
D0 已可完整跑一場；以下僅列尚未完成的實作、待必審項目與人工試玩／實機量測：

1. **人工實機試玩（`Bootstrap/Demo.unity`，流程見 `../demo-runbook.md`）**：
   - 探索與地形：十星球×15 時代色票與造型、季節外觀與雪線、地質變體與 12 種新地貌、`SettlementPlanner` v12 樣條道路與 R=1280 載入、遠景輪廓 90 m 交界、小物件與採礦／掉落／拾取。
   - 天氣與環境：P3-04a/b 天氣切換與雷暴閃電、P3-12 草叢隱蔽、P3-35/36/37/38 風場渦流／落雷／延燒與火、P1-13 風浪、P3-22 地震噴發與七種火山地熱地物、P3-23 潛水視覺／氧氣／水下戰鬥與五種海底地物、月亮／衛星切換。
   - 聚落與生物：城牆圍繞與繞城門、工廠、路人 NPC（碰撞、15 種族、職業道具）與路燈／門口／機械擺設、野外載具與役畜、野生生態（棲位遊蕩／2 vs 2）、P3-17/19 實景。
   - 戰鬥、地城與操作：P2-22 三合一融合（Z-A 量表／Plus Move、PLA 潛行／活捉／BOSS 禁捉、訓練家戰鬥圈、BotW 浮冰／氣流／導體）、P2-23 GLB 宙獸與 VFX FBX 動態銜接、P2-13/15/16 打擊感／失衡／前搖／BOSS 狂暴拉鏡、地形試煉與 10 種進階地城（質感／暗黑氛圍／名牌／掉落）、料理自由投料、採集／製作／穿戴、圖鑑分階解鎖、阿爾宙斯手把／三語排版。
2. **審查佇列（🟨，必審類別）**：
   - 規則／數學／契約：P0-04、P1-05、P1-09、P1-12/13/18/19、P2-14/15/16/17/18/19/20/21/24（`LobbySave` v28）、P3-02/03/07/11/12/13/16/17/18/20/22/23/24/28/29/30/31/32/33/34/35/36/37/38/39/40、P4-01/02/05/06/09/10/11/12/13/14、P6-01～08、D0-U3/U4（`LobbySave` v29）/S1、P7-02(a/b/d/f/g/i)、P7-03（`SphericalAudioAttenuation`／`AudioImportPolicy`）、P7-08（`AssetBundlePartitioner`／分包載入）、P7-09（`ProvisionalGateEvaluator`／退場核准）、P7-11（`ScatterPlanner` v8／`CaptureStageCurve`）、`LobbySave` v16 `discovered_recipes`、`Data/_incoming/p3-31-ecology-draft-01` 棲位草稿。
3. **效能與 Steam Deck 實機量測**：P1-12 草海（800p ≥ 30 fps）、P1-13/14/15/17/20（FXAA）、P3-18/20/25/29/30/38 與地城牆板、P7-08 全目錄 LZ4 分包按需載入與著色器預熱在 Steam Deck 的幀率與記憶體。
4. **未完／待續功能**：
   - **P7-02 新手任務**：P7-02a～i 最後串接（`BeginTutorial`／搖籃星 phase-0 續玩、`p7_02i` 文案併入 `strings.json`、`BeginnerQuestWorldviewDialogues` 與確認推進對話佇列、Stage 4/6 `BeginCombat()`、Stage 5 非 BOSS 捕獲與互動判定、`demo-runbook.md`）已完成並通過 EditMode／PlayMode 驗證，保留必審項目於 🟨 待審佇列，待人工實機手把試玩。
   - **世界細節與生態補完**：P1-16 匯入美術（隨 forge 交付）、P3-26 季節天氣禁出與物種／限定採集物（冬季積雪行動修正已接線）、P3-41 劇情地理與據點擴充（已完成搖籃星觀測站草坡／鍛爐廣場石台／古星門、`#9` 奇點穹宮 1.25 R 剪影＋暗影秘道＋ADR-0011 三階段獨立場景、靜默天幕銀弧與 Ch.07 消散；待補聚落與地形 l10n 專名、黑洞黨 4 據點入口／`#3` 青銅星憲廣場、聚落民間暗點／封鎖哨道具）、P5-10 依新規格重出 draft-02 試煉 BOSS 進化線。
   - **其他階段與打磨**：P5-11～13 神獸與黑洞黨／全目錄 130 線資料轉正（P5-12/13 Unity 表現層表 `VillainPresentationTable` 與 131 線動作表 `CreatureAnimTable` 已接線）、P6-02 實體兩台 PC LAN 實測與 P6-08 Linux Headless 實機打包驗收、P7-05/P7-12 CI Nightly／Release 建置與 2–4 小時 Soak Test 實跑驗收（管線與 3 輪煙霧 Soak 已就緒並通過）、P7-07 無障礙與 Deck Verified、P7-13 Steamworks 與診斷包。
   - **雲端 SM-01～SM-24 執行期接線**：純 C# 規則與資料已匯入；`LobbySaveRetiredIdSanitizer`（`SaveSlotStore`）、`AudioRoutingRules`（`BgmPlayer`/`RunSession`）、`HomesteadAccessSaveDto`（`LobbySave`/`RunSession.Homestead`）、`NpcDialogueSelector`（`RunSession.Populace`）、`TunnelConnectivityPlanner`（`RunSession.Tunnel`）、`FieldUtilityUnlockRules`（`RunSession`/`DemoGame`）、`BlackHoleMainStoryArcRules`／`NgPlusMythicEventRules`（`RunSession.Story`/`MainWorldNpcs`）與 Net P6 權威／重連／伺服器運維已接線；其餘模組（`AchievementEvaluator`、`DiagnosticBundleBuilder`、`SeasonEcologyRules`）及 `achievements.json`/`audio-manifest.json` 打包與 SM-02/13 目錄 `.asset` 匯入尚待接線。

此節只寫「下一步」，不寫歷史；完成後改寫或刪除該條（歷史在 commit）。
