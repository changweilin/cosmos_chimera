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
| P4 Meta Loop | Earth lobby, star select, codex, capture/eggs/evolution, saves | 🟦 | [phase-4.md](phase-4.md) |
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

- **Vegetation follow-up** — [植被與背景美術](phase-1-vegetation.md)。V39 的 `V39-STEER-1` 已收斂野生 `Encounter.Steer` 與 `ScatterPlanner.IsBlockedLayer` 熱路徑並快取乾燥高度（`storm_forest` max `12.02→8.94 ms`，四段全 `0/120` 超 16.67 ms，待必審，見 `../tech-debt.md`）；仍待實際角色滑翔與人工選圖（V27–V32 `Logs/V27-32/index.html`、V36 冬柳 `Logs/V36/willow60/index.html`、V37／V38 積水倒影 `Logs/V38-motion/index.html`、V39 `Logs/V39/index.html`）、跨面快取必審與 Steam Deck 800p 30／40 fps 實機驗收。

1. **Manual Playtest (`Bootstrap/Demo.unity`, see `../demo-runbook.md`)**:
   - P1-02/03/13/18 · Check full-loop LOD transitions for cracks or popping (P1-02), verify ocean frame pacing and GPU time in Player during coastal traversal, review `Logs/bedrock-*_planet.png` and check twilight cliff orbits on a cold start (seed 2 and additional seeds). Check navigation around the new talus and flanking ridges.
   - World & visuals: 10 planet types x 15 eras, seasons/snowlines, geology & 12 landforms, `SettlementPlanner` v12 roads, R=1280 load, far scenery, props/mining/pickups.
   - Weather & hazards: review cloud contours, wet ground, firelit grass and rainbows in `Logs/WeatherLight/index.html`, then rain shafts, steam dissipation and fire growth (`Logs/front-*.png`, `Logs/front-fire/spread-*.png`), ice, updraft and puddle readability (`Logs/elements-*.png`), check Deck frame time during storms, weather cycling/lightning, bush stealth, wind vortices/fire spread, sea waves, seismic/geothermal features, underwater diving/oxygen/combat, moons.
   - Settlements & life: walls/gates, factories, NPCs/props, vehicles, wild ecology.
   - Combat, dungeons & UX: Z-A/PLA/BotW mechanics, GLB creatures & VFX, hit feel/stagger/telegraphs/BOSS phases, trials & 10 advanced dungeons, cooking/crafting/codex, gamepad & trilingual UI.
2. **Mandatory Review Queue (`🟨`)**:
   - P0-04 · P1-01, P1-02, P1-04, P1-05, P1-07, P1-08, P1-09, P1-12/13/14/17/18/19/20 · P2-14..21, P2-24 (`LobbySave` v28) · P3-02/03/04/07/11/12/13/16/17/18/20/22/23/24/26/28..41 · P4-01/02/05/06/09..14 · P6-01..08 · D0-U3/U4 (`LobbySave` v29)/S1 · P7-02(a/b/d/f/g/i), P7-03, P7-08, P7-09, P7-11 · `LobbySave` v16 `discovered_recipes` · `Data/_incoming/p3-31-ecology-draft-01`.
3. **Steam Deck & Performance Profiling**:
   - Measure 800p framerate and memory on Steam Deck for P1-12 grass (target >= 30 fps), P1-13/14/15/17/20 (FXAA), P3-18/20/25/29/30/38 + dungeon walls, and P7-08 LZ4 bundle streaming/shader warmup.
4. **Remaining Implementation**:
   - **Visual proof ready for pick (`Logs/`)**: P1-07/08/14/20 `Logs/volfog-review.html` (`style-*` 6, `volfog-*` 21), P3-04 `Logs/biome-planets-review.html` (`biome-*.png`, 10 planet types), P1-12 `meadow-*` (14, including clear/rain/snow/sand) and `cover-*` (5 isolated groundcover meshes), P1-13 `sea-*` (18), P1-16 `p1-16-*` (13), P1-17 `Logs/gear-review.html` (`gear-*` 56/`paperdoll-*` 6), P1-18 `cliff-*.png` (12, `cliff-compare.html`)/`riverbed-*` (6)/`prop-*` (6), P1-19 `objects-runtime-*` (105)/`npc-*` (53)/`settlement-props-*` (7)/`dungeon-*` (14), P2-23 `glb-lineup-*` (4)/`vfx-peak-*` (6), P3-22 `quake-*` (4), P3-23 `dive-*` (3), P3-24 `geology-*` (8) and `stone-*.png` close-ups, P3-26 `season-*` (24, including tree, root, forest floor and grass close-ups), P3-28 `iceberg-polar-sea.png` (1), P3-29 `landmark-*` (17), P3-35/38 `wind-*` (2), P3-37 `fire-kinds-*` (2)/`lightning-strike-night.png` (1), P3-39 `road-*` (7)/`arch-*` (40)/`walls-*` (10)/`factory-*` (8), P3-40 `scenery-*` (35)/`field-*` (1).
   - **P7-02 Beginner Quest**: Manual gamepad playtest and `🟨` review.
   - **World & ecology**: P5-10 re-emit draft-02 3-stage trial BOSS lines.
   - **Content, MP & release**: P5-11..13 promote draft data into `Data/_catalog/`; P6-02 two-PC LAN test & P6-08 Linux headless build test; P7-05/P7-12 first CI Nightly/Release & soak threshold tuning; P7-07 Deck Verified & accessibility; P7-13 Steamworks SDK native bindings.

Keep this section future-only; rewrite or delete items once done.
