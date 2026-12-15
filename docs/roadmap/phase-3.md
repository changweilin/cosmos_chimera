# P3 世界生成

**出口條件**：選定 seed 與星球類型 → 生成含程序化地貌、道路與聚落、生物群系、區域圖、地城、BOSS 的星球；可從降落玩到 BOSS 結束。
讀：`../design/planet-world.md`、`../architecture/planet-tech.md`
**開工前需定案**：無

| ID | 項目 | 驗收條件 | 狀態 |
|---|---|---|---|
| P3-02 | 程序化地貌合成 `LandformSynth`（12 種地貌標籤 → 高程/水系格網，整數運算；取代 DEM 烘焙，ADR-0008） | 每種標籤可辨識；同輸入跨後端逐位元相同 | 🟨 |
| P3-03 | 地貌印章 gnomonic 投影拼貼 + 外緣混合 | 印章內地貌可辨識；接縫無斷崖 | 🟨 |
| P3-11 | 道路與建築：規則層 `SettlementPlanner`（生成樹道路、聚落地塊）＋表現層 | 每區域道路可達；建築不落海、不互相重疊；快照測試 | 🟨 |
| P3-04 | 生物群系（緯度×海拔×濕度×星球類型） | 6 種星球類型視覺差異明顯 | 🟦 |
| P3-04a | 當地環境接線：地貌印章對應地形移動修正；依 seed×地貌×180 秒時段輪替自然天氣，接入角色移速／衝刺／翻滾／視野與宙獸戰鬥規則，生活能力切換保留環境修正 | 地貌核心／印章外設定正確；天氣進入實際 RunSession；時段切換與晴天視野恢復有回歸；新增 API 契約須審查 | ✅ |
| P3-04b | 主動操縱天氣與戰術資訊（`design/field-utilities.md#主動操縱天氣`）：合格隊伍在手冊選八種天氣，覆寫施放區域至下一個自然時段，共用冷卻 180 秒；HUD／手冊顯示當地天氣、來源、倒數與戰鬥修正，繁中／英／日文案外部化 | 無能力／冷卻中拒絕且不改狀態；離區不攜帶、返回仍有效；到期回自然天氣且不清冷卻；API 契約與三語接線有回歸 | ✅ |
| P3-05 | 區域圖（Voronoi + 連通保證）+ 區域詞綴 | 1000 個 seed 測試：100% 可達 BOSS | ✅ |
| P3-06 | POI 佈置、宙獸棲地、野生宙獸生成（依 Q-M2） | POI 密度符合每 km² 預算 | ✅ |
| P3-07 | 暗黑式地城：房間模組 + 拼接規則 + 詞綴。**規則層已做**：`WorldGen.RoomDungeonPlanner` → `RoomDungeon`（每地形獨立亂數流、房間樹、守關房→BOSS 死路、寶藏死路、開放程度環路、菁英詞綴、模組外形＋旋轉）與 `AdvancedTerrains` 十地形表。**獨立場景已接線**：`RoomDungeonGeometry`（房間網格鋪在同半徑球面、牆＝`PlanetWalls` Voronoi 脊、門＝走廊缺口、競技場環形封印）＋ `RunSession` 進出切換（隱藏地表、暫停地表野生、平地 `PlanetTerrain`＋房間牆、出口墊回地表）。**室內氛圍已接**：`DungeonAtmosphere`（每地形 `DungeonMood`：壓暗環境光與太陽、短距霧、降飽和＋暗角 Volume、每房一盞燈＋點光源，`ToonTerrain` 點光源色階）。**牆與頂的美術已接（Q-W46）**：`RoomDungeonGeometry.WallRuns`（牆段＋門缺口）→ `DungeonDressing`（10 地形程序化牆板與裝飾、室內天花板、6 種燈造型），地表迷宮套地形色霧＋暗角；`ToonScenery`／`ToonOutlined` 也接點光源。**地城文化已接**：`DungeonCulture`（每座地城抽地區／年代／副風格／外觀變體／新舊毀損）→ 色調、年代物件、柱頂、毀損，地表迷宮牆面與牆頂的地形物件（附生植物、熔岩與凝結岩塊、冰柱雪簷、鎖鍊影晶）；牆腳物件是 `WorldObjects` 的可破壞物件。**寶藏房容器與菁英詞綴已接**：`DungeonDressing.PlanTreasureChests`／`BuildTreasureChest` 於每間寶藏房生成可破壞寶箱（Q-W3 分級掉落）；`DungeonAffixEffects`＋`Encounter.ApplyDungeonAffixes` 套用所有詞綴戰鬥效果（含 `affix_bounty` 額外掉落）與頭頂名牌 | 快照測試；無封死房間 | 🟨 |
| P3-08 | 任務鏈生成與 BOSS 戰框架 | 每星球至少 1 主線 + 1 BOSS | ✅ |
| P3-09 | 散佈系統（植被/岩石/互動物件 per biome） | 無浮空/穿地物件 | ✅ |
| P3-12 | 可破壞場景物件（`design/destructibles.md`、ADR-0009、ADR-0010）：規則層物件表／物質反應／破壞集合／素材與珠寶掉落／夜間影素材；散佈位置移到規則層，樹／灌木／岩石阻擋；表現層剛體喚醒、球面重力、碎片、地上素材；目標切換可鎖定物件；1 m 自動拾取（Q-M6）、休眠寫回規則層（Q-M7）、迷霧隱蔽（Q-C37）與草叢隱蔽已接線 | 每種物質與反應各有測試；十種屬性都有掉落來源；同 seed 破壞後 LOD 重建不復活；PlayMode：建築／樹破壞後角色與宙獸可通過 | 🟨 |
| P3-13 | 進階地形地城（原地表地牢調整）：僅 10 屬性進階地形為隨機程序化地城（地表封閉迷宮 `DungeonPlanner`＋`PlanetWalls` ∥ P3-07 獨立房間拼接），一般地表改為開放式程序化地形（依地貌設定障礙物密度與行動修正 `TerrainProfile`）；寶藏房依 Q-W3 定案（守關菁英＋可破壞容器、依區域階級分級）已接線 | 900 個 seed：地城模式每條道路可通行、每個房間可達；一般地表無全域牆體且依地貌區分障礙物密度與行動修正；快照測試 | 🟨 |
| P3-14 | 城牆（`design/settlement-structures.md#城牆`）：城邦石牆／小鎮木柵／村落籬笆／遺跡殘牆，規則層牆段與城門，可破壞 | 角色與宙獸只能由城門進出；牆段可被打壞後通行；快照測試（升 `GeneratorVersion`）；牆高石牆 3–10 m、木柵 2–3 m、籬笆 1.6 m（Q-W56） | ✅ |
| P3-15 | 工廠（`#工廠`）：`BuildingKind.Factory`（都市、城邦、遺跡廢棄工廠）；不接地城（Q-W62：機房入口仍是奇觀） | 都市必有工廠地塊（找不到平坦乾地則不放）且不重疊；快照測試 | ✅ |
| P3-16 | 隧道（`#隧道`，規格已補齊）：高山／峽谷地貌的洞口，傳送到獨立室內場景（依賴 P3-07） | 兩端洞口互通；宙獸隨行；無封死 | ⬜ |
| P3-17 | NPC 載具（`#交通工具`）：五類載具沿道路移動，規則層路徑與碰撞，可破壞掉素材；`FieldSpecimenView.ResolveBodyOverlap` 防止移動載具卡住角色 | 同 seed 各客戶端位置一致；可被打壞並掉落；不卡住角色與宙獸 | 🟨 |
| P3-18 | 路人 NPC：依地區×時代＋主／副風格程序化生成外觀，星球人口與職業基準、區域→聚落→個人織物有界常態抽樣（規格 `design/characters.md#路人-npc`；全面程序化）；受擊逃離（`RunPopulace.TriggerFlee`）已接線。**未做**：聚落居民互動（交易／回復／閒聊）與道路／營地 NPC | 同 seed 各客戶端路人一致；同聚落內個體差異可見且不離開風格 | 🟦 |
| P3-18a | 程序化 NPC 美術（體型輪廓、眉眼、服裝配色與靴型） | 保留種族與職業差異，眼部貼合、靴底接地，單人網格低於 45,000 頂點 | ✅ |
| P3-18b | 程序化 NPC 骨架步態與重心轉移 | 平地直行時支撐腳貼地、擺腿抬趾，停步回到站姿，保留職業動作 | ✅ |
| P3-19 | 自然生物：依環境生成，個體造型／年齡／健康有界常態抽樣（規格 `design/planet-world.md#自然生物`：植物年齡樹皮與樹幹比例＋健康褪黃／枯木、氛圍動物可被打壞掉纖維素材、野生宙獸個體差異含 GLB／程序傷疤缺角與傷病開場 HP −20%） | 同 seed 一致；每種地貌有可辨識的生物組合 | ✅ |
| P3-20 | 植被下層（`design/planet-world.md#散佈`）：`ScatterPlanner` 第二層（灌木／箭竹／芒草，依星球類型×海拔帶，`GeneratorVersion` 2，冠層逐位元不變）＋ `SceneryMeshes` 三種程序化網格 | 冠層快照不變；每種下層植被在其海拔帶出現；芒草不擋、灌木與箭竹擋；同 seed 一致 | 🟨 |
| P3-21 | 作物田（稻／麥／甘蔗／玉米／煙草／可可／咖啡／茶／樟／葡萄／蘋果／橄欖；規格 `design/planet-world.md#作物田`：規則層地塊、每聚落隨機、草原型可隱匿／樹林型給樹果） | 田地不落海、不與建築重疊；快照測試（升 `GeneratorVersion`）；作物分型與尺寸未定；田的外觀、收成與隱蔽未經目視 | ✅ |
| P3-22 | 火山地熱地物（熔岩流／火山灰／泥火山／間歇噴泉／硫磺／溫泉池／天然氣噴氣孔；規格 `#火山地熱`）＋地震噴發事件（`#地震噴發`）。**地震噴發與七種火山地熱地物規則／表現層皆已接線**（`QuakeSchedule`、`Encounter.Quake`、`QuakeView`；`GeothermalLayout`、`GeothermalPlanner`、`Encounter.Geothermal`、`GeothermalView`、`RunSession.Geothermal`；`GeothermalPlannerTests`、`EncounterGeothermalTests`、`GeothermalAndUnderwaterViewTests`） | 每種地物各有規則測試；同 seed 各客戶端位置與週期一致 | 🟨 |
| P3-23 | 海底地物（珊瑚礁／深海火山／鯨落／沉船／海草林）與水下系統（[underwater.md](../design/underwater.md)）。**潛水視覺、氧氣／缺氧浮力、水下戰鬥修正、五種海底地物規劃／表現與 HUD 皆已接線**（`UnderwaterView`、`UnderwaterLayout`、`UnderwaterPlanner`、`PlayerOxygen`、`UnderwaterCombatRules`、`Encounter.Underwater`、`UnderwaterFeaturesView`、`RunSession.Underwater`、`PlayerCameraRig.SetDistanceScale`；`UnderwaterPlannerTests`、`EncounterUnderwaterTests`、`GeothermalAndUnderwaterViewTests`） | 依 `underwater.md` 規則測試與 PlayMode 驗收 | 🟨 |
| P3-24 | 地質變體（洞穴／山谷／山脈的岩性；規格 `#地質變體`）：**(a)** 每塊印章抽基岩（`ScatterGeology`：喀斯特／玄武岩／花崗岩／板岩），只換一般岩石與地表岩色，`ScatterPlanner.GeneratorVersion` 5、新物種 `granite_tor`；**(b)** `LandformSynth` v2 四種基岩地貌 `karst`／`basalt_terrace`／`granite_domes`／`slate_cliffs`（基岩固定、各有地形設定與物種表），並補上 `grassland`／`desert`／`swamp`／`mountain` 的生成器；親和標籤（`TemplatePlanner.Kinds`） | (a) 每種地質可辨識（規則測試；實景未經目視）；(b) v1 十二種地貌逐位元不變、快照依版本重訂；形狀只看過離線 hillshade，實景未經目視 | 🟨 |
| P3-25 | 散佈依地貌印章：冠層密度依當地印章（`TemplatePlanner.ScatterDensity`）；**選種依地貌**（Q-W15：`ScatterBiomes` 物種目錄＋16 張地貌表、林型＝闊葉／針葉／混合／人工／次生、礦脈／石材／寒帶物種、下層密度依地貌；`TemplatePlanner.ScatterBiome`；`ScatterPlanner.GeneratorVersion` 4）＋ `SceneryMeshes` 11 個新造型 | 每個地貌只長自己表內的物種；林班內林型一致、人工林單一樹種樹齡；下層物種守海拔帶；同 seed 一致；快照依版本重訂；新造型未經目視 | ✅ |
| P3-26 | 季節（規格 `design/planet-world.md#季節` 已補齊：外觀＋天氣禁出＋冬季積雪行動修正＋物種與季節限定採集物）。**已做**：`WorldGen.Seasons`（規則層抽季節、`ForPlanet` 非季節星一致性）、四季外觀（`ScatterField` 葉色／冬季落葉與積雪、`PlanetLook` 草地變色）、天氣季節權重（`WeatherTables`）、HUD／手冊三語季節顯示。**未做**：天氣禁出表、冬季地面積雪行動修正、季節物種權重與 4 種限定食材資料 | 同 seed 各客戶端季節一致；四季外觀可辨識（`Logs/season-*.png`）；四季物件與碰撞相同 | 🟦 |
| P3-27 | 礦物與採礦（規格 `#礦物`，Q-W64～Q-W67 定案 2026-11-30：寶石↔十屬性珠寶、晶洞依星球屬性抽寶石、土／金屬性主動技採全部礦產、不新增生活技、掉落 `drops.mining` 暫定；天然氣併入 P3-22）。已接線 | 每種寶石掉對應屬性珠寶；採礦與一般主動技掉落量有別；晶洞十色辨識度、採礦 Toast 未經目視 | ✅ |
| P3-28 | 寒帶地形（`#寒帶地形`）：`LandformSynth` v2 `tundra`／`glacier`／`cirque`／`moraine`；冰晶星偏好＋所有星球寒帶（\|y\| > 0.7）改抽寒帶地貌；各有地形設定、物種表、天氣偏向；表現層每塊印章自己的雪線。**海上冰山等 P3-23** | 冰河地貌只在冰晶星與寒帶出現（規則測試）；快照依版本重訂；形狀只看過離線 hillshade，實景與雪線未經目視 | 🟨 |
| P3-29 | 奇觀地標（`design/planet-world.md#奇觀地標`）：規則層 `LandmarkPlanner`（八種：高塔／神廟／空島／太空電梯／太空站／迷宮／坑道／地城門；避開海、道路、建築、生成點；實心者擋角色與宙獸、散佈避開）＋表現層 `LandmarkMeshes`（地區×時代×功能×年齡的程序化網格）＋ `LandmarkView`，已接進 `RunSession`。v4 新增 5 種進階地形入口奇觀（運算中心／神木／海溝口／火山口／冰冠城堡，材質配色）與每星球恰好一個地城入口（`DungeonEntrance` 依星球屬性比例抽地形）。**未做**：內部與進入（P3-07、ADR-0011）、互動／破壞（Q-W25）、遠景 LOD 與霧外可見性 | 同 seed 一致（快照）；奇觀不落海、不壓道路建築生成點、彼此不重疊；每種造型可辨識（`Logs/landmark-*.png`）；實景未經目視 | 🟨 |
| P3-30 | 地城暗黑氛圍表現層（`design/combat-feel.md` 〈地城氛圍〉）：點光源照明、暗角、降飽和、音場、菁英詞綴名牌、擊倒爆散與掉落噴灑；只套進階地形地城。**已做**：光影／暗角／降飽和／地形霧（`DungeonAtmosphere`）、菁英詞綴名牌（交戰前也顯示）、擊倒屬性碎片爆散、掉落彈跳噴灑＋落地音（`CombatFeedback.Debris`）、房間首次進入視野收窄（`NarrowView`）、完整音場（`DungeonAudioDirector` 低頻環境循環／Cave 回音／定期遠處回音／腳步回響／菁英與 BOSS 房轉場音＋`BgmPlayer.SetTension`）。**未做**：Steam Deck 實機幀率與人工試玩 | 一般地表外觀不變；Steam Deck 幀率；人工試玩 | 🟨 |
| P3-31 | 野生宙獸生態（`design/creature-ecology.md`）：物種候選依出生環境抽棲位→習性；四種遊蕩模式與速度／移動／停留的個體間、行動間標準差；同棲位異種活動區不重疊；交戰上限 2 vs 2。資料草稿、importer、`RunEcology`、`Encounter`、觀察、存檔 v11（保留棲位／習性、進化重抽、舊存檔遷移）與 `ReproProbe` v7+ 已全數接線，待棲位草稿定審轉正 | 提案通過 schema 與語義檢查；正式資料、importer、生成、戰鬥領域、觀察、收服／存檔完整遷移，EditMode／PlayMode 與重現性驗收 | 🟨 |
| P3-32 | 戰鬥旅人（[trainer-battles.md](../design/trainer-battles.md)#戰鬥旅人）：10+ 職業資料（32 職業／14 職務／6 職能）、各星球生成（獨立亂數流、`maxStage` 限制、`TrainerPlanner.Hash` 鎖版）、強度介於野生與 BOSS、視線挑戰（`IsInSight`／`StepPursuit`）與 25 m 迴避、`Observant` 互動觸發；外觀用路人 NPC 程序化佔位（`NpcMeshes.SpecForTrainer`／`TrainerView`）；三語職業／職務／職能與 HUD 文案、已接線 `RunSession` | 同 seed 同結果；既有生成序列不變；等級夾在野生與 BOSS 之間 | 🟨 |
| P3-33 | 地形試煉（[trainer-battles.md](../design/trainer-battles.md)#地形試煉）：10 位試煉主（固定 seed 路人佔位）、引導入地城（免除免疫限制）→守關菁英→試煉主＋地城 BOSS 對玩家→必定收服 BOSS（P5-10 新物種，定稿前用現有持有物種替身）、進階器皿配方＋試煉章、再戰；依賴 P3-13／P3-07、P2-18。**規則層與資料已全數接線**：`TrialPlanner`、`TrialProgress`、`Encounter.AddTrialBoss`、室內 6 種＋地表迷宮型 4 種（Q-W45）接進 `RunSession`；10 屬性進階收服器皿（`craft_vessel_<element>`）與配方（`recipe_vessel_<element>`，由 `CompletedTrials` 推導解鎖、消耗 1★/2★/3★ 元素進化素材與珠寶、不綁生活技、可於背包選用並於同屬性進階地形／地城享 +25% 與同屬性地城 BOSS 必收）已寫入 `Data/` 並接線 | 每種進階地形一條完整流程 PlayMode 測試 | 🟨 |
| P3-34 | 天氣與時段改版（`design/weather.md`）：規則層 `DayPhase`（當地太陽仰角 → 清晨／白天／黃昏／夜晚）、`WeatherField`（整數擬布朗＋均值回歸的 8 基礎＋10 地形異象向量）、`WeatherDynamics`（75 門檻、主導天氣、強度縮放修正）；`WeatherKind` 加 10 異象、時段光／影修正與夜晚視野；地表累積（1 秒固定步長整數積分）影響移速與跳躍；天氣操縱改為 180 秒傾向覆寫並可召喚（限原生地貌）／驅散異象；表現層太陽與 `LocalWeatherView` 改吃向量。**未做**：異象特殊效果（傷害、落雷、漏斗、致盲等）、輻射塵的聚落周邊、晝夜活動性（待 Q-W36） | 同 (seed, 區域, timeMs) 跨後端逐位元相同；異象不出現在非指定地貌（規則測試）；時段由太陽方向推得且與畫面一致；`ReproProbe` 覆蓋；`GeneratorVersion` 遞增 | 🟨 |
| P3-35 | 風向與陣風（`design/weather.md#風向`）：規則層每區域風向＋陣風；表現層草／樹／雲／粒子吃風向；暴風碎片（樹葉、斷枝、破損人造物）與陣風同步 | 同 (seed, 區域, timeMs) 各客戶端一致；`ReproProbe` 覆蓋（v9）；截圖驗收（未拍） | 🟨 |
| P3-36 | 規則層落雷（`design/weather.md#落雷`）：雷暴與離子風暴依權重打高處／金屬／孤樹，預警圈、傷害、點燃 | 落點與時間各客戶端一致；預警圈內才受傷；雷抗 ≥ 100 % 免疫；`ReproProbe` 覆蓋 | 🟨 |
| P3-37 | 延燒與火的類型（`design/destructibles.md#延燒`）：鄰接延燒、風向、雨雪抑制、六種火的外觀、焦土 | 1 秒固定步長主機模擬；下風延燒較快；大雨熄火（EditMode）；截圖 `Logs/fire-kinds-{day,night}.png`（`COSMIMERA_CAPTURE=1` 跑 `FireCaptureTests`） | 🟨 |
| P3-38 | 風場 v2（`design/weather.md#風向`）：盛行風依緯度三圈環流＋空間擺動；塵捲風／龍捲風／渦流／颱風四種尺度渦流；著色器逐頂點旋轉、颱風螺旋雲帶與風眼、`VortexView` 粒子柱 | `WindFieldTests`；`ReproProbe` v11 只雜湊離散的渦流出生與旋向；未經目視 | 🟨 |
| P3-39 | 道路依坡度繞行與文化鋪面（`design/planet-world.md#道路與建築`）：`SettlementPlanner` v5 側向梯度下降＋蜿蜒（聚落段固定）；`ToonRoad` 程序鋪面依時代／地區，沼澤木棧道、沙雪落葉覆蓋、陡坡台階、不規則路肩 | 無高度時 v4 快照不變；有高度時端點與地塊不變、平均坡度下降；未經目視 | 🟨 |
| P3-40 | 緯度×海拔動植物（`design/planet-world.md#散佈`、`#自然生物`）：5 種氣候樹＋4 種下層（`ScatterPlanner` v7）；針葉林樹冠改為實心鋸齒針葉層（修正只剩枝條的錯誤）；路邊野生動物依地貌／緯度／海拔（`FieldSpecimen` v4，新增鹿、山羊、狐狸、蜥蜴、青蛙、螃蟹） | `ClimateFloraTests`、`SceneryMeshesTests`；快照依版本重訂；未經目視 | 🟨 |
| P3-41 | 劇情地理與據點擴充（對齊 [WORLD_MAP_ATLAS.md](../story/world_maps/WORLD_MAP_ATLAS.md)）：① 導入 9 座聚落專名與 10 座進階地形專名至 `Data/l10n/`；② 搖籃星補齊聚落北緣觀測站草坡、中央星海鍛爐廣場石台與外緣古星門 `((G))` 地標；③ 母星補齊 4 座黑洞黨據點入口（`#2` 靜默轉播窖、`#2–#3` 山道觀星台、`#3` 千鈞壓印場／墨潮封存庫入口、`#7` 赤焰號角堡）與 `#3` 青銅星憲廣場航標；④ `#9` 南極高空 `~1.25 R` 奇點穹宮遠景剪影＋暗影秘道傳送門切換 ADR-0011 三階段獨立場景；⑤ 聚落民間暗點／封鎖哨表現層道具與一週目「靜默天幕」高空銀弧（Ch.07 通關後消散） | 規則層不改動既有 `LobbyPlanetPlanner` 聚落／道路基礎拓撲或依版本重訂快照；所有地下／穹宮入口皆走 ADR-0011 獨立場景；EditMode／PlayMode 通過 | ⬜ |
| P3-10 | 生成可重現性測試（跨機器雜湊一致） | Windows 兩台機器 `tools/repro/compare.py --policy b` PASS（離散內容相同、高度差 ≤ 3 mm，ADR-0007） | 🟦 |
