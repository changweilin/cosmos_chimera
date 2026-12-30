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

- **岩壁近景** — [第 71 輪懸岩礦斑、植群與接觸陰影](../open-questions.html#VP-TERRAIN-71)、[第 70 輪懸挑岩階與實體植被](../open-questions.html#VP-TERRAIN-70)、[第 69 輪岩層錯位、雨蝕與苔斑](../open-questions.html#VP-TERRAIN-69)待判讀。另需在 Player 比較崖腳近景的 GPU 幀時間。

- **極端地形** — [第 68 輪天坑與板岩侵蝕](../open-questions.html#VP-TERRAIN-68)、[第 67 輪陡坡岩面](../open-questions.html#VP-TERRAIN-67)、[第 66 輪風暴星高原、群島與雷雨](../open-questions.html#VP-TERRAIN-66)、[第 65 輪火山與冰河](../open-questions.html#VP-TERRAIN-65)待判讀。依[十星美術清單](planet-art.md)，下一站是晨昏星的逆光與霧中交界。

- **草原遠景** — [第 64 輪葉片翻轉、山口與暴風雲底](../open-questions.html#VP-TERRAIN-64)、[第 63 輪草坡色塊、山腰霧帶與低雲明暗](../open-questions.html#VP-TERRAIN-63)、[第 62 輪葉片弧度、岩階陰影與蕨叢高低](../open-questions.html#VP-TERRAIN-62)、[第 61 輪樹梢、岩壁裂隙與林下植群](../open-questions.html#VP-TERRAIN-61)、[第 60 輪遠林葉色、枝葉弧度與山壁節理](../open-questions.html#VP-TERRAIN-60)、[第 59 輪春葉花簇、濕岸與溪水深淺](../open-questions.html#VP-TERRAIN-59)、[第 58 輪林緣疏密、主峰與雲團輪廓](../open-questions.html#VP-TERRAIN-58)、[第 57 輪遠林樹形、山脊與低雲](../open-questions.html#VP-TERRAIN-57)、[第 56 輪樹冠、冬枝、草坡與山光](../open-questions.html#VP-TERRAIN-56)、[第 55 輪林地明暗、砂洲與淺水波紋](../open-questions.html#VP-TERRAIN-55)、[第 54 輪河岸曲線、溪心與林隙](../open-questions.html#VP-TERRAIN-54)、[第 53 輪溪心、淺灘與岸邊花地](../open-questions.html#VP-TERRAIN-53)、[第 52 輪樹冠折面、林緣與山間霧帶](../open-questions.html#VP-TERRAIN-52)、[第 51 輪左坡樹冠、林群疏密與山腰霧](../open-questions.html#VP-TERRAIN-51)、[第 50 輪中景林隙、傘形樹冠與岩層](../open-questions.html#VP-TERRAIN-50)、[第 49 輪林帶、樹冠與山脊剪影](../open-questions.html#VP-TERRAIN-49)、[第 48 輪林密度、樹冠與山勢](../open-questions.html#VP-TERRAIN-48)、[第 47 輪岩層、林深與雲影](../open-questions.html#VP-TERRAIN-47)、[第 46 輪山體視差與枝葉](../open-questions.html#VP-TERRAIN-46)、[第 45 輪遠山、林群與雲影](../open-questions.html#VP-TERRAIN-45)、[第 44 輪林緣與雙冠](../open-questions.html#VP-TERRAIN-44)、[第 43 輪冬季遠坡與側枝](../open-questions.html#VP-TERRAIN-43)、[第 42 輪向陽谷霧與柏樹剪影](../open-questions.html#VP-TERRAIN-42)、[第 41 輪谷霧與樹冠](../open-questions.html#VP-TERRAIN-41)、[第 40 輪](../open-questions.html#VP-TERRAIN-40)、[第 39 輪](../open-questions.html#VP-TERRAIN-39)待判讀。[第 42 輪](terrain-42/README.md)已收斂首次交戰／命中（≤ 16.67 ms）、短測 6/6 穩定交戰並定位視窗模式 DWM 59.9959 Hz VBlank 搶佔；待補 Steam Deck 800p、實體鍵盤／手把與玩家連招／多對手測試。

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
   - Measure 800p framerate and memory on Steam Deck for P1-12 grass (target >= 30 fps), P1-13/14/15/17/20 (FXAA), P3-18/20/25/29/30/38 + dungeon walls, and P7-08 LZ4 bundle streaming/shader warmup.
4. **Remaining Implementation**:
   - **[一般地貌與進階挑戰](phase-3.md#terrain)**：P3-42 待審局部環境取樣與任務選址；P3-43–49 待審 API 契約與球面地表特徵（`VP-P3-49` 選圖已通過）。P3-51 待審球面避難取樣與動態封路判定。P3-62 待審權威同步與戰前重載（網碼／存檔邊界／API 契約）。P3-52–56 待審球面避難路徑、雨林斷橋回程、礦坑與深海來源配置及入口安全。P3-57–59 待審雷塔導電範圍、研究室磁力掩體與無光迷宮伏擊方位的球面判定，待實機確認靜音提示可讀性。P3-60–61 待審神廟光路與球面命中、旋轉艙失壓、軌道擊退與回收落點。P3-63 已補齊遠端預警落點同步（`CodecVersion` v2）與 2–4 人實戰通關驗收，待必審（網碼／API 契約）、低效能裝置實機靜音判讀（[地面預警](../open-questions.html#VP-P3-63)）及使用者確認最終平衡。
   - **P7-02 Beginner Quest**: Manual gamepad playtest and `🟨` review.
   - **World & ecology**: P5-10 re-emit draft-02 3-stage trial BOSS lines.
   - **Content, MP & release**: P5-11..13 promote draft data into `Data/_catalog/`; P6-02 two-PC LAN test & P6-08 Linux headless build test; P7-05/P7-12 first CI Nightly/Release & soak threshold tuning; P7-07 Deck Verified & accessibility; P7-13 Steamworks SDK native bindings.

Keep this section future-only; rewrite or delete items once done.
