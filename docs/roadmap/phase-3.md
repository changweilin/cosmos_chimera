# P3 World Generation

**Exit Criteria**: Seed + planet type generates landforms, roads/settlements, biomes, region graph, dungeons, and BOSS playable from landing to BOSS clear.
Docs: `../design/planet-world.md`, `../architecture/planet-tech.md`

新增地形工作見[一般地貌與進階挑戰](#terrain)。依賴以項目編號表示，🟨 可供下游使用。

| ID | Item | Acceptance Criteria | Status |
|---|---|---|---|
| P3-02 | Procedural landform synth `LandformSynth` (12 integer-math tags, ADR-0008) | All tags distinct; bit-identical across backends (mandatory review) | 🟨 |
| P3-03 | Gnomonic landform stamp tiling + edge blending | Stamps recognizable; seamless borders (mandatory review) | 🟨 |
| P3-11 | Roads & settlements (`SettlementPlanner` spanning tree, plots, views) | Regions reachable by road; no sea/overlapping buildings; snapshot | 🟨 |
| P3-04 | Biomes (latitude x elevation x moisture x planet type; `WorldGen.PlanetBiome`, `_MoistureBias` in `CosmiBiome.hlsl`, `PlanetLook.PaintFor` fix covering all 10 planets; EditMode/PlayMode green; `Logs/biome-planets-review.html`, 10 open-vista `Logs/biome-*.png`, 45/45 pairs distinct, visual pick accepted after 8-variant `SceneryMeshes`, 4–6 variant `CropMeshes`, 50/50 GLB mix & 4-variant `FarSceneryMeshes`). Pending: mandatory `Api/` review | 10 planet types visually distinct | 🟨 |
| P3-04a | Local environment wiring (landform speed mods, 180 s weather rotation) | Accurate core/outside mods; regressions for transitions | ✅ |
| P3-04b | Active weather manipulation (8 kinds, 180 s CD, HUD/journal info) | Rejects invalid/CD casts; region-scoped; trilingual strings | ✅ |
| P3-05 | Region graph (Voronoi + connectivity) & affixes | 1000 seeds: 100% reach BOSS | ✅ |
| P3-06 | POIs, creature habitats, wild spawning | POI density meets per-km² budget | ✅ |
| P3-07 | Diablo-style room dungeons (`RoomDungeonPlanner`, independent scene, atmosphere, wall dressing, culture, chests, affixes) | Snapshot tests; no sealed rooms (mandatory review) | 🟨 |
| P3-08 | Quest chain generation & BOSS encounter framework | >= 1 main quest + 1 BOSS per planet | ✅ |
| P3-09 | Biome scatter (flora/rocks/interactables) | No floating or clipped objects | ✅ |
| P3-12 | Destructible world props (ADR-0009/0010, materials, drops, sleep writeback, stealth) | Per-material tests; all 10 elements drop; no LOD respawn; PlayMode pass-through | 🟨 |
| P3-13 | Advanced terrain dungeons (10 elemental terrains only; general surface stays open) | 900 seeds: dungeon paths/rooms reachable; no global walls on open surface; snapshot | 🟨 |
| P3-14 | Settlement walls & gates (destructible; stone/palisade/fence/ruin) | Gate-only entry until breached; snapshot | ✅ |
| P3-15 | Factories (`BuildingKind.Factory`, dry flat plot) | Cities include non-overlapping factory when space permits; snapshot | ✅ |
| P3-16 | Tunnels linking mountain/canyon entrances via independent interior scene (ADR-0011) | Bidirectional travel; party follows; no dead-end seals; refuses entry in combat | 🟨 |
| P3-17 | Destructible road vehicles (5 types, deterministic paths, body overlap resolution) | Consistent positions per seed; drops materials; never traps actors | 🟨 |
| P3-18 | Settlement/road/camp NPCs (procedural looks, bounded sampling, flee, dialogues/services) | Consistent per seed; visible individual variation within style | 🟨 |
| P3-18a | Procedural NPC art (silhouette, face, outfit, boots) | Race/role distinct; grounded boots; < 45k verts | ✅ |
| P3-18b | Procedural NPC skeletal gait & weight shift | Planted stance foot, toe lift, clean idle return | ✅ |
| P3-19 | Natural fauna/flora (age/health variation, destructible ambient critters, wild scars/wounds) | Consistent per seed; recognizable biome mix | ✅ |
| P3-20 | Understory scatter layer (`ScatterPlanner` v2: shrubs, bamboo, silvergrass) | Canopy snapshot unchanged; elevation bands respected; collision flags correct | 🟨 |
| P3-21 | Crop fields (12 crops, grass stealth / orchard fruit) | Dry, non-overlapping plots; snapshot | ✅ |
| P3-22 | Geothermal features (7 kinds) + seismic eruption schedule (`Logs/quake-*.png` visual pick accepted) | Rule tests per feature; deterministic positions & timing | 🟨 |
| P3-23 | Seabed features (5 kinds) + underwater diving/oxygen/combat (`underwater.md`; `Logs/dive-*.png`, visual pick accepted) | Rule tests and PlayMode verification | 🟨 |
| P3-24 | Geological variants (4 bedrocks + `LandformSynth` v3 [karst and slate erosion](../open-questions.html#VP-TERRAIN-68), basalt/granite, 8 stone finishes, chipped basalt columns; `Logs/geology-*.png` & `Logs/stone-*.png` visual pick accepted) | [Surface relief](../open-questions.html#VP-TERRAIN-81), recognizable bedrocks and weathering at landscape and prop scale, v1 12 landforms bit-identical | 🟨 |
| P3-25 | Landform-driven scatter density and species tables (`ScatterPlanner.GeneratorVersion` 9) | Species restricted to table, deterministic wild groves and riverbank clearance, [visual review](../open-questions.html#VP-TERRAIN-54) | 🟨 |
| P3-26 | Seasons (visuals, winter snow movement mods, weather ban table in `WeatherField` v3, seasonal species weights in `RunPlanner`, 4 seasonal ingredients/foods in `FoodCatalog` + `strings.json`, HUD/journal done; `Logs/season-*.png` visual pick accepted) | Consistent season per seed; distinct visuals (`Logs/season-*.png`); identical collisions (mandatory review) | 🟨 |
| P3-27 | Minerals & mining (10 element jewels, geode pools, earth/metal move bonus) | Gems drop matching jewels; mining vs normal bonus verified | ✅ |
| P3-28 | Polar landforms (`tundra`/`glacier`/`cirque`/`moraine`, per-stamp snowline) & floating sea icebergs (`SeaIcebergPlanner`/`SeaIcebergView`, 3 variants, colliders, polar belt rule; `Logs/iceberg-polar-sea.png` visual pick accepted). Pending: mandatory review | Restricted to ice planet / polar belt; deterministic tests & PlayMode view pass | 🟨 |
| P3-29 | Landmarks & dungeon entrances (8 + 5 advanced kinds; `Logs/landmark-*.png`, 17 visual pick accepted; P3-07 interior wiring + multi-trial lobby dressing/props/mood fix + entrance portals; `LandmarkInteractionRules`/`LandmarkDiscoveryState` tower survey map reveal, walkable floating decks, orbital tether, trilingual prompts, minimap markers; `LandmarkLodRules` + `BuildFarSilhouette` spherical horizon LOD scaled by perf preset). Pending: mandatory `Api/` & spherical math review | Snapshot; dry/non-overlapping; distinct silhouettes | 🟨 |
| P3-30 | Dungeon dark atmosphere, lighting, vignette, audio, affix plates, loot bursts. Pending: Steam Deck perf & manual playtest | Open surface unchanged; Deck fps; manual playtest | 🟨 |
| P3-31 | Wild creature ecology (niches, habits, wandering variance, 2v2 cap, save v11). Pending: draft promotion | Schema/semantic checks; migration & repro verified | 🟨 |
| P3-32 | Battle travelers (32 jobs, independent RNG, sightline pursuit, 25 m dodge) | Deterministic; existing gen untouched; level between wild and BOSS | 🟨 |
| P3-33 | Terrain trials (10 masters, dungeon guide, guaranteed BOSS capture, vessel recipes) | Full PlayMode flow per advanced terrain (mandatory review) | 🟨 |
| P3-34 | Weather & day-phase overhaul (integer fBM 8+10 vector, surface accumulation, anomalies, diurnal activity) | Bit-identical cross-backend; anomalies locked to landforms; `ReproProbe` covered | 🟨 |
| P3-35 | Wind direction, gusts & storm debris (`Logs/wind-gale-debris.png` visual pick accepted) | Deterministic; `ReproProbe` v9 covered; screenshots | 🟨 |
| P3-36 | Deterministic lightning strikes (high/metal/lone-tree weights, telegraphs, ignite) | Identical strikes/times; dmg inside ring only; elec resist >= 100% immune | 🟨 |
| P3-37 | Fire spread & 6 fire kinds (1 s fixed step, rain extinguish, scorched earth; `Logs/fire-kinds-*.png` & `lightning-strike-night.png` visual pick accepted) | Downwind spreads faster; heavy rain extinguishes; `Logs/fire-kinds-*.png` | 🟨 |
| P3-38 | Wind field v2 (3-cell circulation, 4 vortex scales, spiral typhoon; `WindVortex.shader` helical ribbons + vapor/cloud collar + tangential streaks + 3D natural & man-made debris in `VortexView`, `Logs/wind-vortices.png` visual pick accepted) | `WindFieldTests`; `ReproProbe` v11 hashes discrete spawns/spin | 🟨 |
| P3-39 | Slope-avoiding roads & cultural paving (`SettlementPlanner` v5, `ToonRoad`; `Logs/road-*.png`, `arch-*.png`, `walls-*.png`, `factory-*.png` visual pick accepted) | v4 unchanged without height; lower avg slope with height | 🟨 |
| P3-40 | Latitude x elevation flora & roadside fauna (`ScatterPlanner` v7, `FieldSpecimen` v4; `Logs/scenery-*.png` & `field-*.png` visual pick accepted) | `ClimateFloraTests` / `SceneryMeshesTests`; snapshot updated | 🟨 |
| P3-41 | Story geography & strongholds (`WORLD_MAP_ATLAS.md`). Done: Cradle landmarks, Singularity Dome (`#9`), Silent Canopy, 4 Black Hole strongholds (ADR-0011), `#3` Bronze Star-Charter Plaza, 9x2 settlement blockade/civil hidden props, 64 trilingual settlement/terrain/stronghold/landmark l10n keys wired (`strings.json`, `SettlementDisplayName`, `CradleLandmarks`) | Preserve base `LobbyPlanetPlanner` topology or re-baseline snapshot; interiors use ADR-0011 (mandatory review) | 🟨 |
| P3-10 | Cross-machine generation reproducibility (local Mono vs IL2CPP `Q-T6(b) PASS`: 0/150 discrete diffs, max height diff 1.63 mm, landing disp 0.21 mm) | Two Windows machines pass `tools/repro/compare.py --policy b` (ADR-0007) | 🟦 |

## <a id="terrain"></a>一般地貌與進階挑戰

設計依據：[一般地貌辨識與通行](../design/landform-identity.md)、[進階地形挑戰](../design/terrain-challenges.md)。前置欄省略 P3-。42、50、51 為共用基礎；一般地表與地城可分線實作。

共通驗收：規則跑 EditMode，場景、碰撞與移動加 PlayMode，改 Data 加 `tools/validate-data`。涉及生成版本、球面數學、API、連線、存檔或最終平衡按 AGENTS.md 必審。生成異動更新對應快照及重現性驗證。每種地城均須覆蓋帶隊、持免疫、母星硬闖與試煉後重訪，驗證敵我互動、預警、可行反制及 BOSS 安全區。

| ID | 一般地貌 | 前置 | 驗收 | 狀態 |
|---|---|---|---|---|
| P3-42 | 環境相容與天氣來源 | 24、28、34 | 現存與古地貌分開；無大氣、無液水、永暗、新熔岩反例通過；自然與召喚異象同判定，母星與任務可達 | 🟨 |
| P3-43 | 火山外圍、玄武岩階地、裂谷 | 42 | 冷卻脊、柱階、湖盆橫渡各有路線；階地無灰源時無灰，有鄰近火山或熔岩星背景時可降灰 | 🟨 |
| P3-44 | 冰原、冰川、凍原、冰斗、冰磧丘陵 | 42 | 冰穹連續、坡折裂隙可繞、融湖有乾丘、冰斗有出口、鼓丘有礫帶；冰面無植被 | 🟨 |
| P3-45 | 岩洞外圍與喀斯特 | 42 | 泉口水平深入與天坑垂直回程可辨；普通洞口不進地城，岩棚有碰撞 | 🟨 |
| P3-46 | 草原、花崗岩圓丘、高山、台地、板岩斷崖 | 42 | 去植被後仍辨低坡、裸圓頂、尖脊、平頂、單面山；分別實走並驗證坡度與碰撞 | 🟨 |
| P3-47 | 群島、峽灣、永晝與永夜海岸 | 42 | 礁盤渡水與峽灣登陸不同；鹽殼、海冰與地熱開水區依條件出現，照明符合時鐘 | 🟨 |
| P3-48 | 河谷、森林、沼澤、沙漠、峽谷 | 42 | 驗證改渡、林窗遮蔽、泥地繞行、背風坡與狹谷避洪；漲水不封死主線 | 🟨 |
| P3-49 | 24 地貌辨識與交界驗收 | 43–48 | 276 對重疊報告、雙層超過 65% 與單層高重疊複核、同條件近景及 100–200 m 剪影；核對交界通行與實際棲地 | 🟨 |

| ID | 地城共用規則與專屬挑戰 | 前置 | 驗收 | 狀態 |
|---|---|---|---|---|
| P3-50 | 暴露、免疫與直接命中分離 | 07、13 | 十地形准入矩陣覆蓋主力、器皿副手與試煉豁免；無重複傷害，保留地表倍率、抗性及移動技限制 | ✅ |
| P3-51 | 場地週期、可達性與敵我判定 | 50 | 固定 seed 重現；預警、觸發、恢復可追蹤；過門保護、延後無解攻擊、墜落回收、跟隨者改道與防秒殺測試 | 🟨 |
| P3-52 | 火山口｜噴發與熔岩改道 | 51、43 | C 字口緣、入口守關、無第二封印；結殼破裂、火山彈與 BOSS 重擊後可換位 | 🟨 |
| P3-53 | 冰棚｜承載與崩解 | 51、44 | 體型、重擊、融冰及補橋有效；海上浮冰與陸地冰隙分流，崩解後可返回厚冰 | 🟨 |
| P3-54 | 雨林｜專屬植被與垂直狩獵 | 51、42 | 清空一般散佈後四層可辨；藤網捕敵、暴雨改道、斷橋回程與地面反擊可行 | 🟨 |
| P3-55 | 礦坑｜岩盤失穩 | 51、45 | 支柱、落石、地下水與氣源條件生效；引敵撞柱可開側路，連續破壞不困隊員 | 🟨 |
| P3-56 | 深海｜三維洋流 | 51、42 | 獨立房不計氧氣；上下預警、泥幕、側流與熱液上升流可反制，門口可脫流 | 🟨 |
| P3-57 | 高塔｜導電網路 | 51、42 | 金屬連通、積水、接地、絕緣切換後重畫預警；能引雷使護盾過載 | 🟨 |
| P3-58 | 研究室｜生產線 | 51 | 壓床、輸送帶、鐵磁物、導電液與斷電連動；手動出口可用，停機可通關 | 🟨 |
| P3-59 | 迷宮｜光聲感知 | 51 | 強光與聲響影響追蹤；隔牆改道與標記有效，靜音下可辨伏擊方向並通關 | 🟨 |
| P3-60 | 神廟｜聚光與遮蔽 | 51、42 | 轉鏡、斷能、移柱、掩體破壞與餘熱生效；可阻斷充能，無煙也有預警 | 🟨 |
| P3-61 | 太空｜高空與軌道動量 | 51、42 | 高空滑翔、反推抓附、旋轉艙、壓差消失與漂移回收；真空無龍捲與空氣傳聲 | 🟨 |
| P3-62 | 權威同步與戰前重載 | 51、P6-01 | 主機與專服同步週期、破壞及機關，晚加入、重連和戰前讀檔後無重複命中或永久封路 | 🟨 |
| P3-63 | 十地城跨階整合與平衡 | 52–62 | 各允許尺寸、多 seed、單人及 2–4 人跑通；驗證逐階組合、守關與重訪、重現性、無指定物種通關及低效能裝置預警可讀性；最終平衡待使用者確認 | 🟨 |
