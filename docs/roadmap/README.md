# Roadmap Index

Two-layer progress tracking—read only the layer needed:

| Layer | File | Contents | When to Read |
|---|---|---|---|
| 1 | This file | Phase overview and active next steps | Session start |
| 2 | `demo.md`, `phase-N.md` | Exit criteria and item tables (acceptance/status) | Assigned an item ID |

Tasks and reviewers are user-assigned (mandatory-review categories in `../../AGENTS.md`). Deferred debt: `../tech-debt.md`. Open questions: `../open-questions.html`. History: `git log -- <path>`.
Status: ⬜ Not started · 🟦 In progress · 🟨 Pending review · ✅ Done · ⛔ Blocked

| Phase | Goal (Exit Criteria) | Status | File |
|---|---|---|---|
| **D0 Initial Demo** | Lobby -> star select -> procedural planet combat/capture -> BOSS -> results/save (priority) | 🟨 | [demo.md](demo.md) |
| P0 Foundation | Unity project, rules, data schemas, CI runs tests | 🟨 | [phase-0.md](phase-0.md) |
| P1 Planet Slice | Walk full loop on R=640 m procedural cube-sphere with toon rendering | 🟨 | [phase-1.md](phase-1.md) |
| P2 Creatures & Combat | Starters summon, switch, cast moves against dummy/enemies | 🟨 | [phase-2.md](phase-2.md) |
| P3 World Generation | Procedural landforms, roads/settlements, regions, dungeons, BOSS for full run | 🟦 | [phase-3.md](phase-3.md) |
| P4 Meta Loop | Earth lobby, star select, codex, capture/eggs/evolution, saves | 🟨 | [phase-4.md](phase-4.md) |
| P5 Content Scale | AI batch pipeline >= 60 evolution lines, balanced | 🟦 | [phase-5.md](phase-5.md) |
| P6 Multiplayer | 1–4P LAN / dedicated server co-op + arena | 🟨 | [phase-6.md](phase-6.md) |
| P7 Polish & Release | Performance, audio, onboarding, release builds | 🟦 | [phase-7.md](phase-7.md) |

Phase status equals the worst non-done status in its item table; tables are the source of truth.

## Dependencies
```
P0 -> P1 -> P3 -> P4 -> P7
  \-> P2 -/        ^
         \-> P5 ---/
P1+P2 -> P6 (parallel with P4/P5)
```
P1 and P2 can run in parallel (separate features).

## Now
D0 is playable end-to-end. Remaining open work:

- **AG-01** — [植栽岩石 v13 美術審閱](../open-questions.html#VP-AG01-13) · [輕量版比對](../open-questions.html#VP-AG01-LITE) · [繪製比對](../open-questions.html#VP-AG01-DRAW) · [協調與輕量化](../open-questions.html#VP-AG01-HARMONY)，待確認季節用色、岩面覆層、多星調色與散佈生成版本 10 的水岸變化。

- **地表與山脊** — [第 85 輪風化岩緣、植群與山稜](../open-questions.html#VP-TERRAIN-85)、[第 84 輪岩階缺口、岩縫植群與山脊沖蝕溝](../open-questions.html#VP-TERRAIN-84)、[第 83 輪岩壁風化、沉積與植被](../open-questions.html#VP-TERRAIN-83)、[第 82 輪斷裂岩盤、半埋碎岩與遠景](../open-questions.html#VP-TERRAIN-82)、[第 81 輪裂隙與土壤受光](../open-questions.html#VP-TERRAIN-81)、[第 71 輪懸岩礦斑、植群與接觸陰影](../open-questions.html#VP-TERRAIN-71)、[第 70 輪懸挑岩階與實體植被](../open-questions.html#VP-TERRAIN-70)、[第 69 輪岩層錯位、雨蝕與苔斑](../open-questions.html#VP-TERRAIN-69)待判讀。

- **視覺判讀（極端地形與草原遠景）** — [第 80 輪十星極端天氣高速折返](../open-questions.html#VP-TERRAIN-80)、[第 79 輪十星移動對照](../open-questions.html#VP-TERRAIN-79)、[第 78 輪翠綠星四季森林與暴雨溪谷](../open-questions.html#VP-TERRAIN-78)、[第 77 輪日耀星永晝、河谷與水面亮斑](../open-questions.html#VP-TERRAIN-77)、[第 76 輪海洋星鹽霧、群島與沼澤水色](../open-questions.html#VP-TERRAIN-76)、[第 75 輪鋼鐵星山脈、花崗岩圓丘與雨後反光](../open-questions.html#VP-TERRAIN-75)、[第 74 輪晶礦星峽谷、洞口與晶塵](../open-questions.html#VP-TERRAIN-74) 及先前待判讀卡片統一收斂於 [visual-proofs 總覽](../open-questions.html#visual-proofs)。依[十星美術清單](planet-art.md)，待判讀暴雨雲底、濃霧分層與細葉閃爍，另驗冰晶星自然跨區、海洋星貼岸和 Player 幀尖峰；[第 42 輪](terrain-42/README.md)已收斂首次交戰／命中（≤ 16.67 ms），待補 Steam Deck 800p、實體鍵盤／手把與連招／多對手實測。

- **Vegetation follow-up** — [植被與背景美術](phase-1-vegetation.md)。V42 已完成 Desktop60 1080p 實景效能驗收（`✅`，`Logs/V42/perf-summary.md`）；`V41-COLD-MESH-1` 已結案（`Logs/V41/summary.md`）。待必審 `V41-SIM-GC-1`（`🟨`）、`V39-STEER-1`（`🟨`）與跨面快取；待續解 `V41-FIRST-INPUT-1`（見 `../tech-debt.md`）與 Steam Deck 800p 30／40 fps 實機驗收。

1. **Manual Playtest (`Bootstrap/Demo.unity`, see `../demo-runbook.md`)**:
   - P1-02/03/13/18 · Check full-loop LOD transitions for cracks or popping (P1-02), verify ocean frame pacing and GPU time in Player during coastal traversal, review `Logs/bedrock-*_planet.png` and check twilight cliff orbits on a cold start (seed 2 and additional seeds). Check navigation around the new talus and flanking ridges.
   - World & visuals: 10 planet types x 15 eras, seasons/snowlines, geology & 24 landforms, `SettlementPlanner` v12 roads, R=1280 load, far scenery, props/mining/pickups.
   - Weather & hazards: review snow banks, ice, updrafts, puddles and steam in `Logs/Squall/index.html`, then cloud contours, wet ground, firelit grass and rainbows in `Logs/WeatherLight/index.html`, then rain shafts, steam dissipation and fire growth (`Logs/front-*.png`, `Logs/front-fire/spread-*.png`), ice, updraft and puddle readability (`Logs/elements-*.png`), check Deck frame time during storms, weather cycling/lightning, bush stealth, wind vortices/fire spread, sea waves, seismic/geothermal features, underwater diving/oxygen/combat, moons.
   - Settlements & life: walls/gates, factories, NPCs/props, vehicles, wild ecology.
   - Combat, dungeons & UX: Z-A/PLA/BotW mechanics, GLB creatures & VFX, hit feel/stagger/telegraphs/BOSS phases, trials & 10 advanced dungeons, cooking/crafting/codex, gamepad & trilingual UI.
2. **Mandatory Review Queue (`🟨`)**:
   - P0-04 · P1-01, P1-02, P1-04, P1-05, P1-07, P1-08, P1-09, P1-12/13/14/17/18/19/20 · P2-14..21, P2-24 (`LobbySave` v28) · P3-02/03/04/07/11/12/13/16/17/18/20/22/23/24/26/28..49, P3-62/63 · P4-01/02/05/06/09..14 · P6-01..08 · D0-U3/U4 (`LobbySave` v29)/S1 · P7-02(a/b/d/f/g/i), P7-03, P7-08, P7-09, P7-11 · `LobbySave` v16 `discovered_recipes` · `Data/_incoming/p3-31-ecology-draft-01`.
3. **Steam Deck & Performance Profiling**:
   - [森林陰影與體積光同幀對照](../open-questions.html#VP-P7-SHADOW)待判讀樹根接地、草叢受光與晨霧光束。
   - Measure 800p framerate and memory on Steam Deck for P1-12 grass (target >= 30 fps), P1-13/14/15/17/20 (FXAA), P3-18/20/25/29/30/38 + dungeon walls, and P7-08 LZ4 bundle streaming/shader warmup.
4. **Remaining Implementation**:
   - **[一般地貌與進階挑戰](phase-3.md#terrain)**：P3-42 待審局部環境取樣與任務選址；P3-43–49 待審 API 契約與球面地表特徵（`VP-P3-49` 選圖已通過）。P3-51 待審球面避難取樣與動態封路判定。P3-62 待審權威同步與戰前重載（網碼／存檔邊界／API 契約）。P3-52–56 待審球面避難路徑、雨林斷橋回程、礦坑與深海來源配置及入口安全。P3-57–59 待審雷塔導電範圍、研究室磁力掩體與無光迷宮伏擊方位的球面判定，待實機確認靜音提示可讀性。P3-60–61 待審神廟光路與球面命中、旋轉艙失壓、軌道擊退與回收落點。P3-63 已補齊遠端預警落點同步（`CodecVersion` v2）與 2–4 人實戰通關驗收，待必審（網碼／API 契約）、低效能裝置實機靜音判讀（[地面預警](../open-questions.html#VP-P3-63)）及使用者確認最終平衡。
   - **P7-02 Beginner Quest**: Manual gamepad playtest and `🟨` review.
   - **World & ecology**: P5-10 re-emit draft-02 3-stage trial BOSS lines.
   - **Content, MP & release**: P5-11..13 promote draft data into `Data/_catalog/`; P6-02 two-PC LAN test & P6-08 Linux headless build test; P7-05/P7-12 first CI Nightly/Release & soak threshold tuning; P7-07 Deck Verified & accessibility; P7-13 Steamworks SDK native bindings.
- **Game design review backlog**: [遊戲設計審查與優化待辦](game-design-review.md)（`GD-01`–`GD-10` 皆已實作並待必審 `🟨`，涵蓋 P0 規格收斂／戰鬥手感／手把 HUD、P1 構築經濟／母星與星隙節奏／TTK 平衡、P2 [GD-08 新手氣流與框景](../design/beginner-quest.md#grass-updraft)／GD-09 局部繞障與單向讓位／[GD-10 多人合作縮放與協同](../design/multiplayer.md)）。

Keep this section future-only; rewrite or delete items once done.
