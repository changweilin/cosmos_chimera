# Roadmap 索引

進度文件分三層，只讀到需要的那層：

| 層 | 檔案 | 內容 | 何時讀 |
|---|---|---|---|
| 1 | 本檔 | 階段總覽、**現在**該做什麼 | 每次開工 |
| 2 | `demo.md`、`phase-N.md` | 出口條件、項目表（驗收／狀態） | 被指派到某項目 ID 時 |
| 3 | `log/<同名>.md` | 未收尾工作（partial／blocked）；完成的歷史在 `git log` | 接手被標 🟦／⛔ 的項目時 |

任務由使用者指派；必審類別：`../ai-agents.md`。審查報告：`../reviews/`。延後項目：`../tech-debt.md`。待決問題：`../open-questions.html`。
狀態：⬜ 未開始 · 🟦 進行中 · 🟨 待審 · ✅ 完成 · ⛔ 阻塞

| 階段 | 目標（出口條件） | 狀態 | 檔案 |
|---|---|---|---|
| **D0 初始 demo** | 大廳→選星→程序化星球探索戰鬥收服→BOSS→結算存檔（**優先**） | 🟨 | [demo.md](demo.md) |
| P0 基礎建設 | Unity 專案、規範、資料 schema、CI 可跑測試 | 🟨 | [phase-0.md](phase-0.md) |
| P1 星球垂直切片 | 可在 R=640 m 的程序化 cube-sphere 上繞一圈，卡通渲染 | 🟦 | [phase-1.md](phase-1.md) |
| P2 宙獸與戰鬥核心 | 御三家可召喚、輪替、施招，對木樁/簡單敵人戰鬥 | 🟦 | [phase-2.md](phase-2.md) |
| P3 世界生成 | 程序化地貌/道路建築 + 區域/地城/BOSS，一場完整 run | 🟦 | [phase-3.md](phase-3.md) |
| P4 Meta 循環 | 地球大廳選星、圖鑑/各表、收服/蛋/進化、存檔 | 🟦 | [phase-4.md](phase-4.md) |
| P5 內容擴量 | AI 批次宙獸管線產出 ≥ 60 條進化線並平衡 | 🟦 | [phase-5.md](phase-5.md) |
| P6 多人 | LAN/自建伺服器 1–4 人合作 + 對抗 | ⬜ | [phase-6.md](phase-6.md) |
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

## 現在（2026-11-16）
D0 已可完整跑一場（EditMode 2114/2114、PlayMode 129/129）；瓶頸是**人工試玩**與待決問題，不是實作量。

1. **人工試玩** `Bootstrap/Demo.unity`（流程見 `../demo-runbook.md`）：小行星 R=320、海岸 BOSS、程序化地貌、道路與聚落外觀（P3-11 表現層剛接上，未經目視）、遊蕩與推擠手感、樹／岩石／建築被主動技打壞與阻擋宙獸（P3-12 規則層剛接上，掉落尚未可拾取）。**場景美術（草、海面、天空與雲、陰影，P1-07／08／09；只看過 verdant／lava／ice 白天）**：黃昏與夜晚的天色、其餘三種星球、草在 Steam Deck 的幀率。**場景物件（程序化樹／岩／晶簇網格與 `ToonScenery`，只在測試台截圖看過）**：星球實景的造型與配色、樹冠風擺、晶體夜間發光、打壞與滾動時的外觀。**聚落建築與橋（P3-11 表現層，程序化網格 `ArchitectureMeshes`，只在測試台截圖看過：`d0-shot-arch-*.png`，街景 `d0-shot-arch-street-*.png`）**：六種星球 × 八個時代（時代由 seed 抽）＋主／副風格混合在實景是否協調、同一聚落內造型／新舊／毀損的差異是否夠明顯又不雜亂、未來時代造型是否太素、屋簷會不會擋住攝影機、夜間門燈／亮窗／符文柱亮度、斜坡上的基座、橋體與海面及岸邊的接合、建築被打壞時的外觀。**地表地牢（P3-13，未經目視）**：區域牆是否擋得住角色（跳躍、衝刺）、隘口寬度與牆的外觀、跟隨的宙獸會不會卡在牆後、BOSS 競技場封印在擊倒菁英後解除、遠景牆的鋸齒。**植被下層（P3-20，灌木／箭竹叢／芒草，未經目視）**：密度是否太密或太疏、箭竹只在高地是否看得出來、芒草花穗風擺、灌木與箭竹擋路的手感、Steam Deck 幀率（90 m 內多約 300 個物件）。**依地貌選種（P3-25，未經目視）**：各地貌的物種組合是否一眼可辨（沙漠仙人掌、沼澤板根樹與蘆葦、峽谷礦脈與石筍、凍原冰柱與冰磧石）、林班邊界（約 60 m）是否太方、人工林行列是否自然、礦脈與寶石晶洞的辨識度與夜間發光、11 個新造型（`Logs/scenery-*.png` 可用 `COSMIMERA_CAPTURE=1` 重拍）、印章外緣物種交錯是否突兀、Steam Deck 幀率。**地質變體（P3-24 a，未經目視）**：同一顆星球不同印章的基岩（喀斯特石林、玄武岩柱、花崗岩圓丘、板岩）是否一眼可辨、地表岩色與散佈岩石是否同色、印章邊緣岩色交界是否突兀、`granite_tor`（最大 5 m）會不會擋路太多。**新地貌（P3-28／P3-24 b，`LandformSynth` v2；只看過離線 hillshade 與 `Logs/landform-*.png`，可用 `COSMIMERA_CAPTURE=1` 跑 `LandformCaptureTests` 重拍）**：12 種新地貌在實景是否一眼可辨（冰川 U 谷與冰舌、冰斗圍椅與冰斗湖、鼓丘與終磧弧、凍脹丘與融冰湖、天坑與石林、玄武岩階地、花崗岩圓丘、單面山斷崖、沙丘、沼澤水塘、山脊）；冰晶星全白時冰河地貌的輪廓是否看得出來；**非冰晶星寒帶印章的雪線（未經目視）**是否自然、與極地雪的交界；階地與斷崖能不能走上去；沼澤與凍原的水域會不會擋住道路或生成點太多；既有 seed 的地形全部改變。**季節外觀（P3-26，只看過 `Logs/season-*.png`，`SeasonCaptureTests` 可重拍）**：四季是否一眼可辨、秋色在各星球配色下是否協調（晨昏星紫葉、晶礦星黃葉）、冬季光禿闊葉樹與枯木是否分得出來、積雪頂面是否太白、草地與草葉顏色是否一致、玩家目前看不到季節名稱（HUD 未接）。**遠景輪廓（P1-15，只看過測試截圖）**：走動時 90 m 交界處近景物件與遠景輪廓的交接是否看得出跳變、外緣（≤ 260 m）淡出是否自然、晶簇遠景不發光是否突兀、Steam Deck 幀率。**小物件（程序化網格 `PropMeshes`，未經目視）**：破壞碎片、地上素材／寶石／光點的造型與夜間發光、寶藏房寶箱、競技場封印晶簇（是否看得出「被封住」、尖端是否超出碰撞圓柱）。
2. **審查佇列（🟨，必審類別）**：P3-02／P3-03／P3-11（規則＋表現）（ADR-0008 重現性）、P3-12（規則層；草叢接線已審 `../reviews/P3-12-grass-opus.md`）、P3-13（重現性、`Planet/Api` 契約）、P3-24 a（重現性、`TemplateView.Stamp` 契約）、P3-24 b／P3-28（`LandformSynth` v2 重現性、`TemplatePlanner.Kinds` 契約、`PlanetLook.SetGeology` 契約變更）、P0-04、P1-05；人工定稿：P0-01、P2-08、P4-07、P5-02／04／08。
3. **截圖定稿（2026-11-28）**：Q-V8～Q-V19 全部照現狀定稿（地形筆觸用「後」、光束 `ShaftGain` 2）；人工試玩仍照下列各項。
4. **城牆 P3-14／工廠 P3-15（🟨，Q-W55–62 定案 2026-11-27）**：規則層（`SettlementPlanner` v7）、物件與碰撞、外觀、宙獸繞城門（`WallRoutes`）已接線，只在 Unity 外編譯與模擬過（未執行 Unity）。EditMode（`SettlementPlannerTests`、`WorldObjectsTests`、`EncounterSafeZoneTests`、`PropPlannerTests`、`PopulacePlannerTests`）與 PlayMode `SettlementViewTests` 已在 Unity 通過（2026-11-28）；截圖已定稿（2026-11-28） `Logs/walls-citystate-<時代>.png`、`factory-citystate-<時代>.png`、`walls-{town,village,ruins}.png`、`factory-ruins.png`（`COSMIMERA_CAPTURE=1` 跑 `Capture_walls_and_factories_when_requested`）：石牆垛口與城門塔比例、木柵與籬笆在遊戲距離、各時代工廠造型（水車、煙囪、鍋爐、自動化光帶）是否一眼可辨。**待必審**：`SettlementPlanner` v7 重現性、`RunLayout`／`LayoutClearance.IsClear` 契約變更。人工試玩：跟隨宙獸繞城門是否自然、城牆擋路是否惱人、打破牆段的碎片與掉落。隧道 P3-16 仍等 P3-07、規格有未定細項。木柵與籬笆加高到至少一層樓（木柵 3–4.5 m、籬笆 3 m，`SettlementPlanner` v9，2026-11-28 使用者要求），截圖已定稿（2026-11-28） `Logs/walls-{town,village}.png`。
5. **天氣與環境臨場感（Q-W47～Q-W52 定案 2026-11-20）**，依序：P3-35 風向與暴風碎片（已接線、待重現性審查與人工試玩：轉向是否自然、跨區轉向過渡、碎片量與速度、陣風震屏）→ P3-36 規則層落雷（已接線、待審查與人工試玩：預警圈是否看得清、落雷頻率、引雷物件是否合理）→ P3-37 延燒與火（已接線，只看過測試台截圖 `Logs/fire-kinds-*.png`：火焰與煙的大小、夜間光池的硬邊、延燒速度是否太快、站在火裡的傷害、焦土與焦黑樹幹）→ P1-13 風浪（已接線，只看過測試台截圖 `Logs/sea-{calm,gale,gale-cliff}.png`：浪高與白頭浪量、岸邊碎浪泡沫是否太多、峭壁浪花高度、Steam Deck 無深度貼圖時只剩地形浪線）→ P3-23 潛水視覺（已接線，只看過測試台截圖 `Logs/dive-{seabed,looking-up,shallows-from-above}.png`：水下霧色與能見度、焦散亮紋是否太密、光束數量、Snell 窗亮度、入水過渡）→ P3-22 地震噴發（規則層已接線，只看過測試台截圖 `Logs/quake-*.png`：頻率、裂縫長度與傷害、被拋起的手感、火山彈密度、熔岩冷卻速度；待重現性審查）→ P1-18 地形打磨（樹種、岩石造型、河床已接線，只看過截圖 `Logs/scenery-{Birch,Willow,Pine,Palm,Tor,Slabs,Ledge,Cobbles,Fluted}.png`、`Logs/riverbed-{verdant,mineral}-{along,across,far}.png`、`Logs/cliff-{twilight,mineral,storm,verdant}-{near,far}.png`（前後對照 `Logs/cliff-before-after.png`）：各造型比例、河床卵石大小與水色、崖面切面是否太碎、節理只在近處看得到）→ P1-12 草海密度與花海（已接線，只看過截圖 `Logs/meadow-{verdant,twilight}-{near,low,far}.png`：花的大小與密度、遠處花色點染是否髒、近圈 14 m 邊界；**Steam Deck 800p 幀率未測**，最壞約 2.5–3 M 草頂點，不夠就降近圈密度）；P1-11 地形筆觸仍待挑截圖（第 3 項）。
   **風場渦流、道路與動植物（P3-38／39／40，2026-11-21，未經實景目視；測試台截圖 `Logs/road-*.png`（`SettlementViewTests.Capture_road_surfaces_when_requested`）與 `Logs/scenery-{Conifer,Baobab,TreeFern,Krummholz,Cypress,Mangrove,Succulent,Cushion}.png`，`COSMIMERA_CAPTURE=1` 重拍）**：颱風螺旋雲帶與風眼是否看得出、塵捲風與龍捲漏斗粒子量、渦流附近草樹旋轉方向是否自然；道路繞山是否自然、聚落段與郊外段的接合、各時代鋪面（卵石、紅磚、石板、木棧道、發光車道）近看與遠看、路肩草邊、陡坡台階；新針葉林樹冠、5 種氣候樹與 4 種下層、6 種路邊動物的造型；Steam Deck 幀率（著色器多 8 個渦流迴圈）。
5. **月亮與月光（Q-V17 定案 2026-11-28，`../design/weather.md#月亮`）**：母星球天上的月亮＝搖籃星、搖籃星天上掛母星球，夜晚月光接手主光（陰影、光束）；EditMode `SkyMoonTests` 與截圖已跑，截圖已定稿（2026-11-28） `Logs/volfog-verdant-moon-{cradle,mother}.png`。**下一步**：星海隨機星球依 seed 抽 0～2 顆岩質衛星（Q-A39，`../design/weather.md#月亮`）；母星球／搖籃星實際存檔路線上未目視。
5. **新定案待開工（2026-11-15）**：美術投資 P1-12～P1-14、P1-16（`../design/vision.md#美術投資`）；作物田 P3-21、火山地熱 P3-22（含天然氣噴氣孔）、礦物與採礦 P3-27（規格 `../design/planet-world.md#世界細節`，各有「未定」細項）；海底潛水 P3-23 要先立水下系統設計文件。

6. **冒險手冊與輸入人工試玩**（`../demo-runbook.md#選單操作`、`../design/controls.md`）：副手裝備／卸下與重開存檔、道具使用、採集／料理、圖鑑搜尋與關係網；以阿爾宙斯優先配置確認實體手把／Steam Deck 的確認／返回、L 組合指令、捲動、文字輸入與鍵鼠交替提示。未開放生活能力依需求另行定規格。
7. **P3-12 草叢隱蔽人工試玩**：在芒草內靜止／輕推類比搖桿緩行時確認偵測距離減半；出草、加速或打壞草後恢復偵測。己方宙獸依各自位置與速度判斷，進草不直接脫戰。

8. **P3-04a 當地環境人工試玩**：跨地貌確認移速與冰原轉向；等待 180 秒時段切換，確認天氣造成視野、衝刺／翻滾與屬性主動技差異；切換生活能力後環境效果仍保留。確認雨線、暴雪與沙塵隨天氣切換，**雷暴閃電（`LightningView`，未經目視）**的頻率、枝狀閃電粗細與遠近、閃白是否刺眼、雷聲延遲震屏、暴雨時天色壓暗是否太暗，火山灰與火星在晴天持續；實機觀察冰晶星雪坡與裸冰、橫坡路肩、近景逐葉樹冠到遠景輪廓的銜接與 Steam Deck 幀率。

9. **P3-04b 天氣操縱人工試玩**：主力或符籙副手提供 `weather_control` 時，在手冊「生活技能」選天氣，確認 HUD／雙方宙獸立即生效；跨區及同時段返回、時段到期與共用冷卻；三語排版與實體手把捲動／確認。

10. **P3-29 奇觀地標人工試玩（未經實景目視；造型只看過測試台截圖 `Logs/landmark-*.png`，`COSMIMERA_CAPTURE=1` 跑 `LandmarkViewTests` 可重拍）**：高塔／神廟／空島／太空電梯與太空站／迷宮／坑道／地城門在實景的比例與配色、遠處是否看得到（霧與攝影機遠裁面；太空電梯高 0.75 R）、夜間發光、圓形地基的空氣牆手感、斜坡上的基座、與散佈物件及地形的接合、Steam Deck 幀率。審查：`LandmarkPlanner` 重現性與 `WorldGen/Api/LandmarkLayout` 契約（🟨）。

11. **D0-U2 採集／製作與穿戴人工試玩**（`../design/crafting.md`）：靠近完整礦脈／植物採集、同物件限採一次與破壞後不可採；紡織／熔煉／工具／器皿／陷阱／裝備配方；陷阱回收絲繭與羽絨；有效收服才消耗製作器皿；大廳角色／宙獸換裝、同一成品不能重複穿戴、出發時加成及脫戰／超載後保留；結算後與重開存檔的原料、成品、裝備；繁中／英／日及實體手把操作。場景物件與穿戴外觀維持現狀。

12. **P3-18 路人 NPC（🟦，規格 `../design/characters.md#路人-npc`）**：Q-A5～Q-A9 已定案（`../design/characters.md`）。**人工試玩（未經實景目視；只看過測試台截圖 `Logs/npc-*.png`，`COSMIMERA_CAPTURE=1` 單跑 `PopulaceViewTests` 可重拍）**：聚落內人數與站位是否擋路、路人碰撞與跟隨宙獸繞行的手感、15 種族剪影是否一眼可辨、服裝與建築風格是否協調、跨區時衣褶／織邊與染色的變化是否可辨、實景斜坡落腳與走停過渡、第三風格讓同一聚落的建築差異是否太雜、夜間發光（光環、礦燈）、Steam Deck 幀率（140 m 內全部繪製）。審查：`PopulacePlanner` 重現性與 `WorldGen/Api/RunPopulace` 契約。未做：道路與野外營地的路人、職業工作動作、互動。**描邊（路人與戰鬥旅人，反向外殼隨距離變寬：每公尺 2 mm、上限 3 cm，推後 4 cm）**：測試已過、截圖已拍（`Logs/npc-*.png`，無描邊舊圖 `Logs/npc-before/`），衣服下沒有透出黑線、近景細線、人群距離輪廓清楚；**未看**：遠處（140 m）剪影、翅膀羽片變暗、Steam Deck 幀率（每人多一個 draw）。路人全面維持程序化生成（ADR-0015 已撤回，NPC 的 UMA 路線已刪除）。

13. **十星球 × 15 時代（2026-11-26 定案，`../design/planet-world.md#十星球`）**：種族規則（每個星球 × 時代組有主要種族，`PopulacePlanner` v4）與時代（`WorldEra`，造型借用 7 種）已接線；海洋／疾風／日耀／鋼鐵四星球已開放選擇（地貌、天氣、季節、色票、散佈主題、三語名稱與詞綴）。**人工試玩（未經目視）**：四星球的色票、花海、草量與天氣在實景是否協調、鋼鐵星近乎無草是否太空。表現層逐項補新地區與新時代造型：**建築**已有四星球自己的傳統（`ArchitectureMeshes.TraditionFor`：海洋高腳屋＋角形鞍頂、疾風夯土樑頭＋尖柱、日耀屋頂圓頂亭、鋼鐵玻璃直鰭；`../design/settlement-structures.md#建築造型`），EditMode `ArchitectureMeshesTests` 已通過，截圖已定稿（2026-11-28） `Logs/arch-{Ocean,Gale,Radiant,Metropolis}-*.png`（`COSMIMERA_CAPTURE=1` 跑 `SettlementViewTests.Capture_architecture_lineup_when_requested`）：高腳屋的樁柱與前梯在斜坡上、角形屋脊會不會擋攝影機、樑頭與尖柱的密度、屋頂亭在遠處是否看得出、玻璃直鰭立面是否太素；四星球的時代造型各自設計（Q-A33～Q-A37，`planet-world.md#四星球時代造型`）：**建築與服裝已接線**（`ArchitectureMeshes.PlanetEra` 與各時代配色、海洋未來浮筒；`NpcMeshes` 各時代帽子、招牌配件、剪裁與布色），截圖已定稿（2026-11-28） `Logs/arch-{Ocean,Gale,Radiant,Metropolis}-*.png`、`Logs/npc-planet-eras-*.png`；**器物**：105 個功能 × 8 時代都做四星球形體（Q-A38，`../design/everyday-objects.md#四星球形體`），forge 分批交付：**先導 9 個功能已交付**（forge `forms_region_pilot.py`，288 個 `<功能>_<時代>_<地區>.fbx`，預覽 `Logs/objects-<功能>-<地區>.png`；遊戲端 `ObjectKitTable` 依地區索引、`ObjectMeshes.KitRegion` 取部件地區的形體、`RegionCraft` 供仿製換材質，Unity 外已編譯）→ 家具／燈具／柄具／容器（**柄具 14 個功能已交付**：forge `forms_region_hafted.py`（8 個手工具）＋`forms_region_rods.py`（釣竿、紡錘、筆刷、手杖、笛、號角），448 個 FBX；**家具 7 個功能已交付**：`forms_region_furniture.py`，224 個 FBX；**燈具 6 個功能已交付**：`forms_region_lamp.py`，192 個 FBX；**容器 13 個功能已交付**：`forms_region_vessel.py`，416 個 FBX；預覽 `Logs/objects-<功能>-<地區>.png`）→ 文件（**7 個功能已交付**：`forms_region_document.py`，224 個 FBX）／軟件／工坊機械／3C → 其餘。**待夜間 Unity**：匯入 FBX、`ObjectKitTableBuilder.Build` 重建表、EditMode `ObjectKitImportTests`／`ObjectMeshesTests`、`ObjectLineupTests` 截圖；之後挑截圖（海洋鞍頂木箱的角、疾風樑頭密度、日耀圓頂蓋、鋼鐵直鰭在遊戲距離是否看得出）。**服裝、裝備、器物（Q-A30）已接線，未編譯以外的驗證**：居民、訓練家、聚落擺設與玩家成品改用 `TraditionFor`；NPC 四組染色、剪裁權重與招牌配件（程序化），裝備／器物四組配色與兩式紋樣。EditMode 與截圖已跑（`Logs/gear-*.png`、`paperdoll-*.png`），截圖已定稿（2026-11-28）：四個招牌配件的比例（日耀長巾偏厚）、紋樣在遊戲距離是否看得出。骷髏、蟹將、機械人的四星球地區配件已接線（機械人不再落到晨昏燈籠），EditMode 已通過，截圖已定稿（2026-11-28） `Logs/npc-trappings-{Skeleton,Crabfolk,Automaton}.png`（`PopulaceViewTests`）：日耀日輪與疾風鴕鳥羽的大小、海星與藤壺在遊戲距離是否看得出、太陽能板會不會穿過披風。**地城、奇觀、野外載具與役畜**也改用四星球自己的傳統（`DungeonCulture`／`LandmarkMeshes.SpecFor`／`FieldSpecimen` 取 `Tradition`；`FieldSpecimen.GeneratorVersion` 5：鋼鐵星不再出雪橇），新增四種地城柱頂、四種奇觀屋頂與水牛／駱駝／瘤牛／機械馬役畜，EditMode 已通過，截圖已定稿（2026-11-28） `Logs/landmark-{tower,temple}-new-regions.png`（`LandmarkViewTests`）、`Logs/field-draft-beasts.png`（`FieldSpecimenTests.Capture_draft_beasts_when_requested`）、`Logs/dungeon-<planet>-*.png`（`COSMIMERA_DUNGEON_PLANET=ocean_planet` 等跑 `DungeonDressingTests` 截圖）：海洋鞍頂角會不會超出奇觀高度、疾風樑頭密度、日耀小亭頂是否擁擠、鋼鐵直鰭與信標、駱駝高度相對車轅、機械馬是否看得出是機械。

13. **P2-13 打擊感與 BOSS 狂暴人工試玩（🟦，規格 `../design/combat-feel.md`、`../design/combat.md#BOSS-階段`）**：BOSS HP ×3 後戰鬥長度是否合適、66／33 % 狂暴的加速與出招頻率是否看得出來又不過難；**主動技前搖（P2-16）**後出招節奏是否太慢、目前沒有前搖動作與預警圈時是否看得懂；**失衡與擊退（P2-15）**是否太頻繁、擊退 1.5 m 會不會把野生推出鎖定範圍；輕／中／重／擊倒的頓幀與震屏是否夠重又不卡、弱點與免疫「×0」是否一眼可辨、AoE 與場地連段是否卡頓、擊倒野生的慢動作、BOSS ×1.5 與 66／33 % 衝擊波、玩家受擊紅暈、實體手把震動、Steam Deck 幀率。頂部大血條（66／33 % 刻度）與狂暴階段攝影機拉遠已接（未經目視：拉遠 2–6 m 會不會穿牆、大血條在試煉最終戰的試煉主剩餘宙獸列）。未做：咆哮音效、無障礙開關。

14. **P3-31 野生宙獸生態（🟦，規格 `../design/creature-ecology.md`）**：生成、四模式遊蕩、個體習性領域、同棲位異種排他、交戰上限 2 vs 2、觀察、存檔 v11（收服保留棲位／習性、進化重抽、舊存檔遷移）與 `ReproProbe` v7 已接線。**待審（agent 草擬、使用者事後審，Q-C64）**：`Data/_incoming/p3-31-ecology-draft-01` 的地貌擴充與無限制棲位排他半徑、60 個形態的候選棲位。人工試玩：各棲位遊蕩節奏、包群被排他拆散後的觀感、第 3 隻野生在旁等待的表現。

15. **P4-09 圖鑑內容與分階解鎖（🟨）**：審查存檔 v10／解鎖 API、補寫設定與 60 個 cr_* 型態數值；選定同名 GLB 版本。人工驗收未知／基本／完整資料遮蔽、繁中／英／日與實體手把排版；Forge 登入頁點擊持續逾時，尚待完成登入後的瀏覽器驗收。雨森澄羽保留對話／任務接口，這次不新增劇情任務。規格 `../design/encyclopedia.md`。

16. **P7-02 新手任務（規格 `../design/beginner-quest.md`，子項見 `phase-7.md`）**：先做 P7-02b 搖籃星生成、P7-02c 選角、P7-02d 對話系統；P7-02a 存檔／狀態機定好後接 e→f→g→h；P7-02i 文案可平行。
17. **地形試煉與進階地城（規格 `../design/trainer-battles.md`、`../design/planet-world.md#進階地形地城`、ADR-0011）**：P2-18／P3-32／P4-10 待必審（🟨）。規則層已完成：房間拼接 P3-07、試煉 P3-33、每星球一個入口奇觀（P3-29 v4）。10 種進階地形的試煉皆已接進 `RunSession`：室內 6 種走獨立場景、地表 4 種（雨林／火山／冰棚／迷宮）是圍著入口奇觀的地表迷宮（PlayMode `RunSessionTrialTests` 各走一條完整流程，未經目視）。下一步：①**人工試玩**：進出地城的切換是否突兀、房間牆高度與門寬、封印水晶、試煉主跟隨、地城內野生密度；地表迷宮的大小（雨林約 200 m、火山 250 m、冰棚 280 m）、每種地形的開闊程度（`AdvancedTerrains.GridStyle` 暫定值）、廣場內圍著奇觀打最終戰的空間、Steam Deck 幀率（迷宮牆在地形網格每頂點多約 100 個站點）；②**地城牆板／天花板／燈與氛圍（Q-W46，只看過測試台截圖 `Logs/dungeon-*.png`，`COSMIMERA_CAPTURE=1` 跑 `DungeonDressingTests` 重拍）**：10 種地形牆板造型是否一眼可辨、室內天花板會不會擋攝影機（牆頂 8 m）、燈的光池（硬邊兩階色階）是否太像圓盤、神廟砂岩在壓暗後偏灰、地表迷宮的地形色霧與暗角、牆頂寬 7.4 m 從高處看是否太厚、Steam Deck 幀率（牆板網格、點光源）；地城文化（`DungeonCulture`）的年代物件與地表迷宮牆面物件是否雜亂、牆腳可破壞物件會不會擋路或卡住宙獸、打壞後碎片與素材（室內離開再回來時）是否正常，截圖另有 `Logs/dungeon-*-close.png`；③**P3-30 地城手感（未在 Unity 執行；PlayMode `DungeonFeelTests` 待夜間跑）**：菁英頭上詞綴名牌（琥珀色，交戰前也顯示）是否擋視線、擊倒碎片爆散的量與屬性色、掉落碎晶彈跳兩次後停在地上的時間（1.9 s）與落地音、首次進入房間時霧收窄（約 1.1 s，霧距 −45 %）會不會頻繁到惱人；音場（環境音、回音、音樂轉緊）未做；④寶藏房容器、進階器皿配方。P5-10 需依新 prompt 重出 draft-02（四型態進化線）。

18. **P3-17／19 實景驗收**（役畜、整路折返、環狀道路與繞行、礦車軌道、枯木轉換與病樹褪色皆未經目視）：沿道路檢查地區間的機械與載具剪影、陸地與橋側動物的動線、角色阻擋與主動技破壞掉落；檢查 Steam Deck 表現與遠距辨識。

19. **P1-17 程序化器物外觀（🟦，`../design/gear-looks.md`）**：a 規則層、b 每件外觀標記、c 佔位網格 `GearMeshes`（大廳紙娃娃、關卡內宙獸虛擬大手／飾品與 `NpcMeshes` 職業道具）與 d 格擋護盾特徵（`BlockShieldSpec`／`BuildBlockShield`）已接線（截圖 `Logs/paperdoll-*.png`、`Logs/gear-*.png`，`COSMIMERA_CAPTURE=1` 跑 `GearLineupTests` 重拍），截圖已定稿（2026-11-28）：佔位網格 v2 每槽 6 個底型、地區紋樣與 3 組配色，看同星球成品之間差異是否夠大、紋樣在遊戲距離是否看得出、NPC 人群多出的三角形（每件上限 2400）在 Steam Deck 的幀率；e 手工部件庫隨 P1-16。人工試玩：手冊「道具」同 id 多件切換、製作地顯示、紙娃娃外觀、關卡內虛擬大手／格擋護盾（三語、實體手把）。

20. **料理多路線（規格 `../design/cuisine.md`）**：12 項食物生活技的持有者（`p5-03-creatures-draft-02` 12 個型態）已入 demo 池。審查：該批 30 型態／30 主動技／10 被動技的三語命名與圖鑑文案（agent 初稿，`copy-terra.json`、`names-ja.json`）；`LobbySave` v16 `discovered_recipes`（存檔格式必審）。人工試玩：自由投料發現招牌料理、「？？？」提示、帶入投料、圖鑑「食譜」分頁與重開存檔、4 道新料理與醃漬（三語、實體手把）。

21. **P1-19 程序化生活器物（🟦，規格 `../design/everyday-objects.md`、ADR-0016）**：規則層、105 個功能槽目錄，以及 forge 部件產生器先導（9 個功能 × 8 時代，`Art/Objects/`）已完成。截圖已定稿（2026-11-28）：`Logs/objects-<功能>.png`（forge `tools/object-kit/build.py --render` 重拍）：各時代等價形體是否一眼可辨、遠古「石殼符文」與未來是否分得開、變體差異是否夠大、卡通三階色階在 12 段圓周上的分面感。c 執行期組裝已接線（`ObjectMeshes.TryBuild`：形制時代的部件、仿製換成外觀時代工藝、地區配色、新舊、毀損門檻、發光子網格；共用兩個 `ToonScenery` 材質），截圖已定稿（2026-11-28） `Logs/objects-runtime-<功能>.png`（`COSMIMERA_CAPTURE=1` 跑 `ObjectLineupTests` 重拍；列＝純風格全新／混合半舊／廢墟）：毀損只有變暗與生鏽、沒有缺口斷件是否足夠，地區色在桶與木箱上是否太淡。d NPC 職業道具已接線（`NpcMeshes.Carry`：從 `CarriedBy` 抽 1–2 件已交付的器物；農夫／礦工／工匠／商人／小孩手持，其他職業掛腰或斜背，搬運工的木箱扛在肩上；未交付的職業仍用舊道具），截圖已定稿（2026-11-28） `Logs/npc-roles-*.png`（`PopulaceViewTests`）：工具大小相對身高（以 1.72 m 縮放）、斜背的鎬與鎚會不會穿過披風、腰掛通訊器與時計的大小。e 聚落擺設點已接線（規則層 `PropPlanner`：大廳與商人門口擺容器、工匠門口靠牆放柄具、搬運工與領袖門口擺木箱；落地容器擋角色與宙獸、可打壞，住戶繞行），**待必審**（`RunProps`／`PropPlanner` 重現性、`WorldObjects` 物件 id 範圍）；截圖已定稿（2026-11-28） `Logs/settlement-props-<時代>.png`（`COSMIMERA_CAPTURE=1` 跑 `SettlementPropViewTests` 重拍）：容器大小相對門與窗、靠牆柄具是否看得到、實景中擋路是否惱人。f 地城擺設已接線（牆腳物件改為已交付容器，外觀取牆面年代並照擲時代錯置，Q-A19），截圖已定稿（2026-11-28） `Logs/dungeon-*.png`（`COSMIMERA_CAPTURE=1` 跑 `DungeonDressingTests` 重拍）：牆腳只剩桶、箱、罐後，各年代地城是否還分得出來、容器在 8 m 高牆前是否太小。第二批 29 個功能（家具 7、燈具 6、柄具 8、容器 8）與第三批 29 個（文件 7、軟件 7、工坊機械 7、3C 殼體器 8）已交付（forge `forms_<組>.py`），截圖已定稿（2026-11-28） `Logs/objects-<功能>.png`：新容器與柄具已自動進入 NPC 道具、攤位／街道落地擺設、工坊靠牆與地城牆腳；長柄的鏟、草叉、掃帚靠牆時頭朝上（同鋤）是否彆扭。第四批 38 個（載具 8、塑像 4、其餘機械 7、樂器與學術殼體器 8、柄具 6、容器 5，forge `forms_{vehicle,figure,works,instrument,rods,ware}.py`）已交付，105 個功能槽全部到齊，截圖已定稿（2026-11-28） `Logs/objects-<功能>.png` 與 `Logs/objects-runtime-<功能>.png`：針線包、實驗器材、箭筒、茶具、碗盤已自動進入 NPC 道具與落地擺設（茶具、碗盤、實驗器材也進地城牆腳），釣竿、紡錘、畫筆、手杖、笛、號角進入 NPC 道具（紡錘也進工坊靠牆）；載具與塑像只交付外觀，原點與尺寸照 P3-17 野外載具（行進 +X、側面 -Y，役畜不在部件內），撥弦琴、面具、人偶等非柄具的手持件依現行規則掛腰（長 0.8 m 的撥弦琴掛腰是否彆扭待目視）。家具、燈具、機械、載具已交付但尚未佈點；NPC 行囊改背在背上（商人不再畫自帶背包）、旗幟當長桿拿或斜背（`Logs/npc-roles-*.png`、`npc-backs.png`）。家具與路燈佈點（Q-A29，`RunProps` v2：攤位／招牌／工作台占牆角、聚落段道路每 14 m 一盞路燈，擋路可打壞）、發光只留燈具／爐火／3C 螢幕（Q-A28，`ObjectLooks` v3）與 g P3-17 載具改用部件（Q-A27，整台靜態、役畜照舊）已接線，測試已通過、**待必審**（`PropPlanner` v2 重現性、`RunProp.Building` 契約 -1）與截圖已定稿（2026-11-28） `Logs/settlement-props-*.png`、野外載具（`FieldSpecimenTests` 的 `COSMIMERA_CAPTURE`）：攤位縮進 0.9 m 後的大小、路燈密度與夜間亮度、載具部件的朝向（行進 +X 轉成 Facing）與役畜是否接上車轅。`ObjectKitTable` 已重建（21 600 部件）、`ObjectKitImportTests` 通過。住家門口與工坊機械佈點（Q-A31，`RunProps` v3：有人住的建築多一個門口炊具或樂器、工匠住家側牆旁一台機械 1.6 m）已接線，`PropPlannerTests` 已通過、`SettlementPropViewTests` 與截圖已定稿（2026-11-28） `Logs/settlement-props-*.png`：機械在側牆旁的大小與是否擋路、門口擺設是否太滿。

此節只寫「下一步」，不寫歷史；完成後改寫或刪除該條（歷史在 commit）。
