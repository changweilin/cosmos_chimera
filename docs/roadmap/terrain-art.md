# 地形美術優化表

以超越《曠野之息》的地形美術為目標。每輪以相同種子與鏡位比較近景材質、遠景層次和不同光照下的辨識度。完成時間採台北時間（UTC+8）。

| 編號 | 完成日期時間 | 優化模型與版本 | 地形與範圍 | 改動 | 實景比對 |
|---|---|---|---|---|---|
| 01 | 2026-12-14 17:25 | OpenAI GPT-6（Codex，次版本未提供） | 冰晶星凍土，以冰河為主景 | 雪緣冷色陰影、藍冰裂隙與單側斷續霜邊，遠處淡出細紋 | [冰河與冰斗](#ice-01) |
| 02 | 2026-12-14 18:02 | OpenAI GPT-6（Codex，次版本未提供） | 冰晶星凍土，以冰河驗證 | 降雪遮蓋冰隙、退雪露冰、濕冰反差、積沙染色、鑽石塵霜邊 | [天氣與退雪](#ice-02) |
| 03 | 2026-12-14 18:35 | OpenAI GPT-6（Codex，次版本未提供） | 搖籃星全部五種實際地表 | 林地苔色、草原穗緣、沼澤泥炭與水色、冰斗藍冰、凍原殘雪，另測四季和天氣 | [搖籃星實景與模擬](#cradle-03) |
| 04 | 2026-12-14 22:49 | OpenAI GPT-6（Codex，次版本未提供） | 晶礦星沙漠 | 順丘脊的斷續沙紋、背風陰影、濕沙與低窪積雪，四季各測 512 組天氣輸入 | [沙丘與四季](#desert-04) |
| 05 | 2026-12-14 23:23 | OpenAI GPT-6（Codex，次版本未提供） | 晶礦星峽谷 | 赤褐岩層、斷續礦脈與晶塵反光，四季各測 512 組天氣輸入 | [階地與四季](#canyon-05) |
| 06 | 2026-12-15 00:26 | OpenAI GPT-6（Codex，次版本未提供） | 晶礦星喀斯特 | 石灰岩溶溝、暖色岩緣、雨痕與晶塵反光，四季各測 512 組天氣輸入 | [天坑與四季](#karst-06) |
| 07 | 2026-12-15 01:01 | OpenAI GPT-6（Codex，次版本未提供） | 晶礦星花崗岩圓丘 | 暖粉長石、冷灰坡面、剝落岩緣與晶塵反光，四季各測 512 組天氣輸入 | [圓丘與四季](terrain-07/README.md) |
| 08 | 2026-12-15 08:47 | OpenAI GPT-6（Codex，次版本未提供） | 晶礦星板岩斷崖 | 青灰崖壁、鏽色緩坡、斜向劈理與晶塵反光，四季各測 512 組天氣輸入 | [斷崖與四季](terrain-08/README.md) |
| 09 | 2026-12-15 09:04 | OpenAI GPT-6（Codex，次版本未提供） | 板岩斷崖全部九種可生成星球 | 熔岩裂縫與積灰、四季重建和無季節場景、8,960 組開關與 3,920 格強度取樣、四種累積與消退 | [九星實景與矩陣](terrain-09/README.md) |
| 10 | 2026-12-15 09:19 | OpenAI GPT-6（Codex，次版本未提供） | 花崗岩圓丘全部九種可生成星球 | 石英岩緣反光、熔岩裂縫與凹槽積灰，30 個場景、8,960 組天氣開關及 3,920 格強度取樣 | [九星實景與矩陣](terrain-10/README.md) |
| 11 | 2026-12-15 09:36 | OpenAI GPT-6（Codex，次版本未提供） | 喀斯特全部九種可生成星球 | 方解石岩緣、溶蝕凹槽、濕岩反光與熔岩星積灰，30 個場景、8,960 組天氣開關及 3,920 格強度取樣 | [九星實景與矩陣](terrain-11/README.md) |
| 12 | 2026-12-15 10:17 | OpenAI GPT-6（Codex，次版本未提供） | 峽谷全部九種可生成星球 | 砂岩裂隙、斷續亮邊、濕岩反光與熔岩星積灰，30 個場景、8,960 組天氣開關及 3,920 格強度取樣 | [九星實景與矩陣](terrain-12/README.md) |
| 13 | 2026-12-15 13:43 | OpenAI GPT-6（Codex，次版本未提供） | 冰原、冰河、冰斗、凍原、冰磧丘陵 | 風刻雪脊、藍冰裂隙、冰窪霜邊、苔原與碎礫殘雪，十星 155 個場景、73,728 組天氣開關與 21,904 格強度取樣，另驗搖籃星 | [五種地貌實景與矩陣](terrain-13/README.md) |
| 14 | 2026-12-15 15:04 | OpenAI GPT-6（Codex，次版本未提供） | 搖籃星林地、草原、沼澤與可生成三者的九星 | 苔床落葉、金色穗緣、泥炭淺灘與浮萍，草葉跟隨地表明暗。九星 90 個場景、34,816 組天氣開關、12,176 格強度取樣，另驗搖籃星五種地表 | [搖籃星前後對照與九星矩陣](terrain-14/README.md) |
| 15 | 2026-12-15 17:38 | OpenAI GPT-6（Codex，次版本未提供） | 河谷全部九種可生成星球 | 季節草坡、沖積砂礫、斷續岸緣與濕岸反光。30 個場景、7,936 組天氣開關、3,856 格強度取樣及四種地面累積與消退 | [河谷實景與九星矩陣](terrain-15/README.md) |
| 16 | 2026-12-15 18:30 | OpenAI GPT-6（Codex，次版本未提供） | 峽灣全部十種可生成星球 | 冰蝕岩層、季節草坡、鹽霧濕線與冰岸反光。31 個場景、16,384 組天氣開關、4,480 格強度取樣及四種地面累積與消退 | [峽灣水線、十星實景與矩陣](terrain-16/README.md) |
| 17 | 2026-12-15 18:53 | OpenAI GPT-6（Codex，次版本未提供） | 裂谷全部九種可生成星球 | 錯動岩層、金色岩緣、季節草坡與濕岩反光。30 個場景、15,360 組天氣開關、4,320 格強度取樣及四種地面累積與消退 | [九星裂谷與四季](terrain-17/README.md) |
| 18 | 2026-12-15 19:06 | OpenAI GPT-6（Codex，次版本未提供） | 火山外圍全部九種可生成星球 | 弧形熔岩皺褶、玄武岩與火山渣、硫黃沉積和濕岩反光。30 個場景、15,360 組天氣開關、4,320 格強度取樣及四種地面累積與消退 | [九星火山外圍與四季](terrain-18/README.md) |
| 19 | 2026-12-15 19:22 | OpenAI GPT-6（Codex，次版本未提供） | 岩洞外圍全部九種可生成星球 | 石林明暗、溪岸鈣華、季節苔床與輻射塵。河道與岩坡共 39 組場景與鏡位、11,776 組天氣開關、5,104 格強度取樣及四種地面累積與消退 | [九星岩洞外圍與四季](terrain-19/README.md) |
| 20 | 2026-12-19 16:19 | OpenAI GPT-6（Codex，次版本未提供） | 玄武岩階地全部九種可生成星球 | 柱狀節理、鐵鏽色階面、冷灰岩壁與濕岩亮邊。30 個場景、30,720 組天氣開關、4,800 格強度取樣及四種地面累積與消退 | [九星階地與四季](terrain-20/README.md) |
| 21 | 2026-12-19 16:40 | OpenAI GPT-6（Codex，次版本未提供） | 台地全部九種可生成星球 | 台頂風紋、赭色岩層、藍紫崖影與濕亮岩緣。30 個場景、35,840 組天氣開關、4,880 格強度取樣及四種地面累積與消退 | [九星台地與四季](terrain-21/README.md) |
| 22 | 2026-12-19 16:57 | OpenAI GPT-6（Codex，次版本未提供） | 高山全部九種可生成星球 | 冷暖岩肋、折曲岩層、季節草坡與濕亮岩緣。30 個場景、22,016 組天氣開關、4,464 格強度取樣及四種地面累積與消退，另驗鋼鐵星陡坡 | [九星高山與四季](terrain-22/README.md) |
| 23 | 2026-12-19 18:51 | OpenAI GPT-6（Codex，次版本未提供） | 群島全部九種可生成星球 | 季節草坡、貝砂、礁緣潮痕與隨風爬升的鹽霧。30 個場景、35,840 組天氣開關、4,880 格強度取樣及四種地面累積與消退，另驗疾風星岸線 | [九星群島與四季](terrain-23/README.md) |
| 24 | 2026-12-19 21:29 | OpenAI GPT-6（Codex，次版本未提供） | 永晝、永夜海岸各九種可生成星球 | 金砂與藍灰砂、冰蝕溝、季節草坡、閃焰亮邊與瘴氣染色。60 個場景、63,488 組天氣開關、9,632 格強度取樣及四種地面累積與消退 | [雙海岸實景與四季](terrain-24/README.md) |
| 25 | 2026-12-19 22:04 | OpenAI GPT-6（Codex，次版本未提供） | 深海地城 | 分枝珊瑚燈、貝砂岩板、四季發光礦縫與鹽晶。海洋星四季與冰晶星固定氣候共 85 次鹽霧取樣，另驗離場材質復原 | [深海入口與鹽霧](terrain-25/README.md) |
| 26 | 2026-12-19 22:53 | OpenAI GPT-6（Codex，次版本未提供） | 機房／工廠／研究室 | 拉絲鋼板、八角檢修環、季節燈帶與牆腳通風柵。晶礦星四季與鋼鐵星固定氣候共 85 次輻射塵取樣，另驗離場材質復原 | [研究室入口與輻射塵](terrain-26/README.md) |
| 27 | 2026-12-20 00:01 | OpenAI GPT-6（Codex，次版本未提供） | 高塔 | 八芒星盤、季節光軌、菱形嵌燈與離子風暴脈光。晶礦星四季與鋼鐵星固定氣候共驗 5,005 組輸入，另驗離場復原 | [高塔入口與離子風暴](terrain-27/README.md) |
| 28 | 2026-12-20 00:38 | OpenAI GPT-6（Codex，次版本未提供） | 礦坑／洞穴 | 季節礦脈、赭色礦砂、牆腳晶簇與兩種塵光。晶礦星四季與鋼鐵星固定氣候共驗 10,010 組輸入，另驗離場復原 | [礦坑入口與雙塵異象](terrain-28/README.md) |
| 29 | 2026-12-20 02:21 | OpenAI GPT-6（Codex，次版本未提供） | 沙漠全部九種可生成星球 | 乾沙飄移、濕沙暗溝、熔岩星沙丘與沙漠草坪修正。30 個場景、31,744 組開關、4,816 格強度取樣與四種地表累積消退 | [沙丘、四季與天氣](terrain-29/README.md) |
| 30 | 2026-12-20 02:39 | OpenAI GPT-6（Codex，次版本未提供） | 九星沙漠 | 迎光金坡與背光紫褐坡、分岔沙紋、乾鹽邊與雨後水痕、背風溝槽積雪積沙。重驗 30 個場景與 36,560 格天氣輸入 | [前後對照與四季實景](terrain-30/README.md) |
| 31 | 2026-12-20 09:21 | OpenAI GPT-6（Codex，次版本未提供） | 九星沙漠 | 乾鹽殼裂紋、退水線反光與沙丘冷暖分層。重驗 30 個場景與 36,560 格天氣輸入 | [晴雨對照與九星天氣圖集](terrain-31/README.md) |
| 32 | 2026-12-20 10:25 | OpenAI GPT-6（Codex，次版本未提供） | 太空設施／浮空島 | 分片甲板、季節星圖與動態星環光效。晶礦星四季、鋼鐵星與熔岩星固定氣候，五種異象共 30,030 組輸入 | [入口對照與異象圖集](terrain-32/README.md) |
| 33 | 2026-12-20 10:42 | OpenAI GPT-6（Codex，次版本未提供） | 母星北極神廟 | 石脈地坪、八瓣日輪、季節寶石與太陽閃焰光波。四季共驗 4,004 組輸入、區域天氣與離場復原 | [入口對照與四季閃焰](terrain-33/README.md) |
| 34 | 2026-12-20 13:45 | OpenAI GPT-6（Codex，次版本未提供） | 冰棚／冰冠／永久凍土 | 藍冰裂隙、單側霜邊、季節覆霜與鑽石塵。十星 31 個迷宮測試場景、32,768 組天氣開關、4,976 格強度與四種地表累積取樣 | [同鏡位對照與天氣圖集](terrain-34/README.md) |
| 35 | 2026-12-20 17:21 | OpenAI GPT-6（Codex，次版本未提供） | 雨林地表迷宮 | 分岔根脈、四季苔床與落葉、濕痕和孢子光。十星 31 個場景、18,432 組天氣開關、4,544 格強度與四種地表累積取樣 | [雨林對照與天氣圖集](terrain-35/README.md) |
| 36 | 2026-12-20 18:27 | OpenAI GPT-6（Codex，次版本未提供） | 火山口環形競技場 | 冷卻岩殼、斷續熔光、四季礦物色與火山灰。十星 31 個場景、31,744 組天氣開關、4,960 格強度與四種地表累積取樣 | [火山口對照與天氣圖集](terrain-36/README.md) |
| 37 | 2026-12-20 18:49 | OpenAI GPT-6（Codex，次版本未提供） | 母星南極迷宮 | 月蝕石盤、折線嵌金、四季寶石與瘴氣脈光。4,004 組瘴氣輸入，另模擬 4,096 組天氣開關、640 格強度與四種地表覆蓋 | [迷宮入口與四季瘴氣](terrain-37/README.md) |
| 38 | 2026-12-27 19:09 | OpenAI GPT-6（Codex，次版本未提供） | 翠綠星草原 | 草葉與地表共用草叢分色、斷續穗光。四季晨晝昏夜與遠景，1,024 組天氣開關、512 格強度取樣 | [四季同鏡位對照](terrain-38/README.md) |
| 39 | 2026-12-27 20:30 | OpenAI GPT-6（Codex，次版本未提供） | 九星草原 | 遠坡草色分層，30 組場景、7,936 組天氣開關、3,856 格強度。1080p 首測 64,800 幀及複測 32,400 幀，熔岩星尖峰待查 | [九星對照與移動效能](terrain-39/README.md) |
| 40 | 2026-12-27 21:11 | OpenAI GPT-6（Codex，次版本未提供） | 熔岩星、翠綠星草原 | ✅ 修正移動測試隊伍定位、分幀預熱樹木網格，調整遠坡霧量與針闊葉樹冠 | [實景與分段量測](terrain-40/README.md) |

每輪填寫實際執行模型的名稱與可確認版本（例如 Astra 6.3），另記天氣、季節與未驗證範圍。

## 待優化清單

依 [地貌生成器](../../Assets/_Project/Features/WorldGen/Runtime/Model/LandformSynth.cs)與[進階地形目錄](../../Assets/_Project/Features/WorldGen/Api/AdvancedTerrain.cs)列出 24 種地表、10 種地城。狀態只追蹤本表的專項優化。「部分」表示已完成所列輪次的專項檢視，仍缺其他環境的實景驗證。「待優化」表示尚無專項紀錄。

### 一般地表（24）

地表使用遊戲內地形 ID。生成器的 `volcano`、`cave` 在地表分別對應火山外圍、岩洞外圍，與地城分開追蹤。

| 地形 | ID | 地形異象 | 狀態 |
|---|---|---|---|
| 林地 | `forest` | 孢子霧（翠綠星）、火山灰（熔岩星全域） | ✅ 完成（03、14） |
| 河谷 | `river_valley` | 火山灰（熔岩星全域） | ✅ 完成（15） |
| 火山外圍 | `volcano_foothills` | 火山灰 | ✅ 完成（18） |
| 裂谷 | `rift_valley` | 火山灰 | ✅ 完成（17） |
| 冰原 | `ice_field` | 鑽石塵、火山灰（熔岩星全域） | ✅ 完成（13） |
| 峽灣 | `fjord` | 鹽霧、火山灰（熔岩星全域） | ✅ 完成（16） |
| 台地 | `plateau` | 龍捲風、離子風暴（風暴星）、火山灰（熔岩星）、輻射塵（未來聚落附近） | ✅ 完成（21） |
| 群島 | `archipelago` | 鹽霧、離子風暴（風暴星）、火山灰（熔岩星）、輻射塵（未來聚落附近） | ✅ 完成（23） |
| 峽谷 | `canyon` | 晶塵（晶礦星）、火山灰（熔岩星全域） | ✅ 完成（05、12） |
| 岩洞外圍 | `cavern_outer` | 輻射塵（晶礦星）、火山灰（熔岩星全域） | ✅ 完成（19） |
| 永晝海岸 | `eternal_day` | 太陽閃焰、火山灰（熔岩星）、輻射塵（未來聚落附近） | ✅ 完成（24） |
| 永夜海岸 | `eternal_night` | 瘴氣、火山灰（熔岩星）、輻射塵（未來聚落附近） | ✅ 完成（24） |
| 草原 | `grassland` | 火山灰（熔岩星全域） | ✅ 完成（03、14、38、39） |
| 沙漠 | `desert` | 龍捲風、火山灰（熔岩星）、輻射塵（未來聚落附近） | ✅ 完成（04、29、30、31） |
| 沼澤 | `swamp` | 孢子霧（翠綠星）、瘴氣、火山灰（熔岩星全域） | ✅ 完成（03、14） |
| 高山 | `mountain` | 龍捲風與離子風暴（均限風暴星）、火山灰（熔岩星）、輻射塵（未來聚落附近） | ✅ 完成（22） |
| 凍原 | `tundra` | 鑽石塵、火山灰（熔岩星全域） | ✅ 完成（01、03、13） |
| 冰河 | `glacier` | 鑽石塵、火山灰（熔岩星全域） | ✅ 完成（01、02、13） |
| 冰斗 | `cirque` | 鑽石塵、火山灰（熔岩星全域） | ✅ 完成（01、03、13） |
| 冰磧丘陵 | `moraine` | 火山灰（熔岩星全域） | ✅ 完成（01、13） |
| 喀斯特 | `karst` | 晶塵（晶礦星）、火山灰（熔岩星全域） | ✅ 完成（06、11） |
| 玄武岩階地 | `basalt_terrace` | 火山灰、輻射塵（未來聚落附近） | ✅ 完成（20） |
| 花崗岩圓丘 | `granite_domes` | 晶塵（晶礦星）、火山灰（熔岩星全域） | ✅ 完成（07、10） |
| 板岩斷崖 | `slate_cliffs` | 晶塵（晶礦星）、火山灰（熔岩星全域） | ✅ 完成（08、09） |

### 進階地形地城（10）

| 地城 | ID | 形式 | 地形異象 | 狀態 |
|---|---|---|---|---|
| 機房／工廠／研究室 | `laboratory` | 室內 | 輻射塵 | ✅ 完成（26） |
| 雨林 | `rainforest` | 地表迷宮 | 孢子霧（翠綠星）、火山灰（熔岩星）、輻射塵（未來聚落附近） | ✅ 完成（35） |
| 深海 | `deep_sea` | 室內 | 鹽霧 | ✅ 完成（25） |
| 火山口 | `volcano` | 地表迷宮 | 火山灰、輻射塵（未來聚落附近） | ✅ 完成（36） |
| 礦坑／洞穴 | `cave` | 室內 | 輻射塵與晶塵（均限晶礦星） | ✅ 完成（28） |
| 冰棚／冰冠／永久凍土 | `ice_cap` | 地表迷宮 | 鑽石塵、火山灰（熔岩星全域） | ✅ 完成（34） |
| 高塔 | `tower` | 室內 | 離子風暴 | ✅ 完成（27） |
| 太空設施／浮空島 | `space` | 室內 | 龍捲風、離子風暴、太陽閃焰、火山灰（熔岩星）、輻射塵（未來聚落附近） | ✅ 完成（32） |
| 迷宮 | `labyrinth` | 地表迷宮（母星為室內） | 瘴氣 | ✅ 完成（37，母星實景，地表版模擬） |
| 神廟 | `temple` | 室內 | 太陽閃焰 | ✅ 完成（33） |

### 天氣與季節驗證範圍

- 地表與戶外迷宮依[天氣規則](../design/weather.md)檢查晴朗基準、雲、霧、風、雨、雪、沙、雷、熱的可達組合、轉場與地面累積。室內地城只檢查適用異象。
- 異象欄依 [WeatherTables](../../Assets/_Project/Features/WorldGen/Runtime/Model/WeatherTables.cs) 列地形偏向。另計熔岩星全域火山灰。「—」表示沒有地形專屬異象。
- [季節規則](../../Assets/_Project/Features/WorldGen/Api/Season.cs)只讓翠綠、風暴、晨昏、晶礦、海洋、疾風、日耀七種星球依種子抽春夏秋冬，整場固定。冰晶、熔岩、鋼鐵星及搖籃星無季節。

## <a id="ice-01"></a>01 冰晶星凍土

Unity 6000.3.28f1 · `LandformCaptureTests` · `ice_crystal_planet` · seed 1 · R = 640 m

**天氣未完整驗證，季節不適用。** 第 01 輪只改冰晶星共用凍土材質。測試台將霧距調至 120～700 m，未逐項記錄天氣強度，也未驗證暴風雪、鑽石塵、積雪消退與時段切換。其他星球的冰河、冰斗、凍原與冰磧仍待獨立檢查，冰冠地城另計。

| 鏡位 | 優化前 | 優化後 |
|---|---|---|
| 冰河近景 | ![原冰河近景](terrain-01/before-near.png) | ![冰河近景的積雪與裸冰](terrain-01/after-near.png) |
| 冰河遠景 | ![原冰河遠景](terrain-01/before-far.png) | ![霧中的冰雪分區](terrain-01/after-far.png) |
| 冰斗日照 | ![原冰斗近景](terrain-01/before-cirque.png) | ![日照下的冰裂與霜邊](terrain-01/after-cirque.png) |

冰斗亮部可辨識積雪與裸冰。冰河遠景仍受濃霧影響。截圖中央為測試台角色膠囊。

第 01 輪截圖暫時保留城牆網格的 CPU 副本。第 02 輪已修正 `ArchitectureMeshes.BuildWalls` 過早釋放網格的問題，讓 `SettlementView` 能讀取 UV2 與頂點。

## <a id="ice-02"></a>02 冰河天氣

冰晶星 · seed 1 · 冰河近景 · 無季節。設 `COSMIMERA_CAPTURE=ice-weather`，以圖形模式執行 PlayMode 的 `LandformCaptureTests`。測試縮短召喚冷卻、快轉模擬時間累積沉積物，保留實際天氣霧距。完整輸出在本機 `Logs/ice-weather-*.png`。

下列各組固定同一幀、鏡位與光照，只切換地表天氣參數。不同列之間的日照隨模擬時間推進。

| 情境 | 關閉地表天氣效果 | 開啟地表天氣效果 |
|---|---|---|
| 暴風雪積雪 | [原地表](terrain-02/blizzard-before.png) | [暴風雪積雪](terrain-02/blizzard.png) |
| 轉晴退雪 | [原地表](terrain-02/thaw-before.png) | [轉晴退雪](terrain-02/thaw.png) |
| 雨中濕冰 | [原地表](terrain-02/rain-before.png) | [雨後濕冰](terrain-02/rain.png) |
| 風積沙 | [原地表](terrain-02/sandstorm-before.png) | [風積沙](terrain-02/sandstorm.png) |
| 鑽石塵 | [原地表](terrain-02/diamond-dust-before.png) | [鑽石塵](terrain-02/diamond-dust.png) |

另檢查[晴朗](terrain-02/clear.png)、[霧](terrain-02/fog.png)、[強風](terrain-02/gale.png)、[雷暴](terrain-02/thunderstorm.png)、[熱浪](terrain-02/heatwave.png)。這些情境沿用既有光照、霧與粒子。測試覆蓋可召喚的八種基礎預設、原生鑽石塵與一次退雪，未窮舉連續強度、時段及跨區組合。

地表材質使用玩家所在區域的天氣數值，遠處地表不會逐區分開呈現。降雨預設經雲量折算後有效雨量為 395‰，低於主要天氣標籤的 400‰ 門檻，因此以有效雨量與積水驗證。

本次材質輸入的積雪覆蓋值由暴風雪時的 41.2% 降至轉晴後的 10.8%。沙暴截圖左側的白色弧線來自舊版風渦環帶，開關材質效果時皆可見。

## <a id="cradle-03"></a>03 搖籃星地表

Unity 6000.3.28f1，`cradle_planet`，新手任務種子 `20261117`，R = 320 m。以圖形模式設定 `COSMIMERA_CAPTURE=cradle` 執行 PlayMode 的 `LandformCaptureTests`，輸出至 `Logs/cradle-*.png`。

[搖籃星的地形偏好](../design/planet-world.md)為林地、河谷、台地。固定種子經地貌抽選與寒帶替換後，實際生成 `swamp#0`、`cirque#1`、`tundra#2`、`forest#3`，地貌之間使用草原。河谷與台地未生成，河谷另見[第 15 輪](terrain-15/README.md)。

### 原生晴天

搖籃星固定晴朗，無季節，採用夏季基色。下表每對圖片在當地正午同幀切換地表效果，保留實際霧距。近景相機後退 8 m、升高 6 m，遠景反向後退 32 m、升高 29 m。膠囊為測試角色。

| 地表 | 畫面重點 | 近景 | 遠景 |
|---|---|---|---|
| 草原 | 黃綠草帶與斷續的淺色穗緣 | [前](terrain-03/grassland-before.png)／[後](terrain-03/grassland-Day.png) | [前](terrain-03/grassland-vista-before.png)／[後](terrain-03/grassland-vista.png) |
| 林地 | 冷色苔地與暖色落葉斑塊 | [前](terrain-03/forest-before.png)／[後](terrain-03/forest-Day.png) | [前](terrain-03/forest-vista-before.png)／[後](terrain-03/forest-vista.png) |
| 沼澤 | 低窪泥炭、苔島與較弱的岸邊白沫 | [前](terrain-03/swamp-before.png)／[後](terrain-03/swamp-Day.png) | [前](terrain-03/swamp-vista-before.png)／[後](terrain-03/swamp-vista.png) |
| 冰斗 | 藍色冰窪與窄亮雪緣 | [前](terrain-03/cirque-before.png)／[後](terrain-03/cirque-Day.png) | [前](terrain-03/cirque-vista-before.png)／[後](terrain-03/cirque-vista.png) |
| 凍原 | 赭色植被斑塊與冷色殘雪 | [前](terrain-03/tundra-before.png)／[後](terrain-03/tundra-Day.png) | [前](terrain-03/tundra-vista-before.png)／[後](terrain-03/tundra-vista.png) |

每處另取日出、日落、午夜。例見[林地日出](terrain-03/forest-Dawn.png)、[草原日落](terrain-03/grassland-Dusk.png)、[沼澤午夜](terrain-03/swamp-Night.png)。冰斗鏡位的太陽仰角正弦最大約 0.497，未跨越遊戲白天門檻。檔名 `Day`、`Night` 代表最高與最低日照，實際時段依 `SolarClock` 判定。

### 跨星球材質模擬

固定上述地形與正午鏡位，測試台套入翠綠星春夏秋冬的地表配色，並注入天氣向量和地表累積量。四季各拍晴、陰、霧、強風、雷、雨、雪、退雪、沙、熱十組，另按地形測異象。五種地表共 220 張。搖籃星本身不會輪替季節或變天。

- [春季林地孢子霧](terrain-03/forest-Spring-spores.png)、[夏季沼澤瘴氣](terrain-03/swamp-Summer-miasma.png)、[秋季凍原雨水](terrain-03/tundra-Autumn-rain.png)、[冬季冰斗鑽石塵](terrain-03/cirque-Winter-dust.png)。
- [草原積雪](terrain-03/grassland-Winter-snow.png)與[退雪](terrain-03/grassland-Winter-thaw.png)分別指定 58% 積雪、12% 殘雪加 16% 積水。雨與沙分別指定 42% 積水、40% 積沙。

草原退雪圖右側橘色區域與地面疊在一起，來源未確認。季節預覽只換地表配色，樹冠、草葉及物種維持搖籃星原貌。天氣切換後等待 0.5 秒，可能留有前一組粒子。地表使用玩家所在地的天氣，未逐區繪製。未窮舉連續強度、混合天氣及其他星球實景，冰晶星與熔岩地表沿用專用材質。

## <a id="desert-04"></a>04 晶礦星沙漠

Unity 6000.3.28f1，`mineral_planet`，seed 1，R = 640 m，`desert#0`，原生春季。以 `COSMIMERA_CAPTURE=desert` 執行圖形模式 PlayMode 的 `LandformCaptureTests`，輸出至 `Logs/desert-desert-*.png`。

| 晴天正午 | 原材質 | 沙丘材質 |
|---|---|---|
| 近景（退 8 m、升 6 m） | ![原沙地](terrain-04/before.png) | ![斷續的迎風亮邊和背風陰影](terrain-04/Day.png) |
| 反向遠景（退 32 m、升 29 m） | ![原遠景](terrain-04/vista-before.png) | ![杏黃丘面與赤褐低地](terrain-04/vista.png) |

同幀切換地表效果，保留霧距。另拍[日出](terrain-04/Dawn.png)、[黃昏](terrain-04/Dusk.png)、[午夜](terrain-04/Night.png)。強降雪時遠處丘脊仍受亮霧遮蔽。前後圖中的白色弧線來自舊版風渦環帶。

### 四季與天氣

固定晶礦星正午鏡位，只替換地表的季節色票。下列每張由左至右、由上至下排列 512 格，每列 16 格。編號從 0 起，雲、霧、風、雨、雪、沙、雷、熱、龍捲風依序占第 0～8 位元。各輸入取 0 或 1000，經 `WeatherDynamics.Resolve` 解析，積水、積雪、積沙各取有效強度的三分之一。無厚雲時雨雪無效，因此 2,048 格包含相同結果。

| 季節 | 全組合 | 1280 × 720 抽查 |
|---|---|---|
| 春 | [矩陣](terrain-04/Spring-matrix.png) | [晴](terrain-04/Spring-clear.png)、[雨](terrain-04/Spring-rain.png)、[霧](terrain-04/Spring-fog.png) |
| 夏 | [矩陣](terrain-04/Summer-matrix.png) | [熱浪](terrain-04/Summer-heat.png)、[雷](terrain-04/Summer-thunder.png)、[龍捲風](terrain-04/Summer-tornado.png) |
| 秋 | [矩陣](terrain-04/Autumn-matrix.png) | [強風](terrain-04/Autumn-gale.png)、[半強度揚沙](terrain-04/Autumn-drift.png)、[沙暴](terrain-04/Autumn-sand.png)、[風停積沙](terrain-04/Autumn-settled.png) |
| 冬 | [矩陣](terrain-04/Winter-matrix.png) | [陰](terrain-04/Winter-cloud.png)、[積雪](terrain-04/Winter-snow.png)、[退雪](terrain-04/Winter-thaw.png) |

每季另拍上述 13 種狀態。積雪與退雪分別指定 58% 積雪、12% 殘雪加 16% 積水。揚沙與風停分別指定 20%、40% 積沙。矩陣驗證地表材質輸入，未等待粒子穩定，也不強制生成龍捲風漏斗。未窮舉連續強度、自然累積過程與其他星球實景。

## <a id="canyon-05"></a>05 晶礦星峽谷

Unity 6000.3.28f1，`mineral_planet`，seed 1，R = 640 m，`canyon#3`，原生春季。設定 `COSMIMERA_CAPTURE=canyon` 後以圖形模式執行 PlayMode 的 `LandformCaptureTests`，輸出至 `Logs/canyon-canyon-*.png`。

| 晴天正午，同幀切換 | 原材質 | 峽谷材質 |
|---|---|---|
| 近景（退 8 m、升 6 m） | ![原河岸](terrain-05/before.png) | ![赤褐岩床與青綠河道](terrain-05/Day.png) |
| 反向遠景（退 32 m、升 29 m） | ![原階地](terrain-05/vista-before.png) | ![斷續礦脈與三層階地](terrain-05/vista.png) |

岩層沿球面海拔起伏，遠處淡出細脈。迎風處露出淺色砂礫，低窪處保留濕色和積雪。另見[日出](terrain-05/Dawn.png)、[黃昏](terrain-05/Dusk.png)、[午夜](terrain-05/Night.png)。

### 四季與天氣

每季 512 格，沿用 [04 的排列和強度](#desert-04)，第 8 位改為晶塵。固定正午，依序切換地表季節色票。另拍每季 14 種狀態，雨停時指定 32% 積水，退雪時指定 12% 殘雪與 16% 積水。

| 季節 | 天氣矩陣 | 1280 × 720 抽查 |
|---|---|---|
| 春 | [矩陣](terrain-05/Spring-matrix.png) | [晴](terrain-05/Spring-clear.png)、[雨](terrain-05/Spring-rain.png)、[雨停](terrain-05/Spring-wet.png)、[霧](terrain-05/Spring-fog.png) |
| 夏 | [矩陣](terrain-05/Summer-matrix.png) | [熱浪](terrain-05/Summer-heat.png)、[雷](terrain-05/Summer-thunder.png)、[晶塵](terrain-05/Summer-crystal.png) |
| 秋 | [矩陣](terrain-05/Autumn-matrix.png) | [強風](terrain-05/Autumn-gale.png)、[揚沙](terrain-05/Autumn-drift.png)、[沙暴](terrain-05/Autumn-sand.png)、[風停積沙](terrain-05/Autumn-settled.png) |
| 冬 | [矩陣](terrain-05/Winter-matrix.png) | [陰](terrain-05/Winter-cloud.png)、[積雪](terrain-05/Winter-snow.png)、[退雪](terrain-05/Winter-thaw.png) |

矩陣覆蓋八項一般天氣與晶塵的開關組合，經天氣規則解析後有重複結果。僅驗證地表，未窮舉連續強度、自然累積、植被換季或其他星球。強降雪時亮霧會遮住遠岸，部分畫面可見白色弧線。矩陣未等待粒子穩定。

## <a id="karst-06"></a>06 晶礦星喀斯特

Unity 6000.3.28f1，`mineral_planet`，seed 1，R = 640 m，`karst#2`，原生春季。設定 `COSMIMERA_CAPTURE=karst`，以圖形模式執行 PlayMode 的 `LandformCaptureTests`，輸出至 `Logs/karst-karst-*.png`。

| 晴天正午，同幀切換 | 原材質 | 喀斯特材質 |
|---|---|---|
| 近景（退 8 m、升 6 m） | ![原天坑](terrain-06/before.png) | ![冷灰溶溝與暖白岩緣](terrain-06/Day.png) |
| 反向遠景（退 32 m、升 29 m） | ![原石林](terrain-06/vista-before.png) | ![石林與石灰岩台地](terrain-06/vista.png) |

雨水加深溶溝，晶塵在岩緣留下青色反光。遠處淡出細溝，保留大片石灰岩與季節底色。另見[日出](terrain-06/Dawn.png)、[黃昏](terrain-06/Dusk.png)、[午夜](terrain-06/Night.png)。

沿用 [05 的四季與天氣測法](#canyon-05)，每季 512 組開關輸入及 14 張正午抽查。天氣規則會合併部分組合。

| 季節 | 天氣矩陣 | 1280 × 720 抽查 |
|---|---|---|
| 春 | [矩陣](terrain-06/Spring-matrix.png) | [晴](terrain-06/Spring-clear.png)、[雨](terrain-06/Spring-rain.png)、[雨停](terrain-06/Spring-wet.png)、[霧](terrain-06/Spring-fog.png) |
| 夏 | [矩陣](terrain-06/Summer-matrix.png) | [熱浪](terrain-06/Summer-heat.png)、[雷](terrain-06/Summer-thunder.png)、[晶塵](terrain-06/Summer-crystal.png) |
| 秋 | [矩陣](terrain-06/Autumn-matrix.png) | [強風](terrain-06/Autumn-gale.png)、[揚沙](terrain-06/Autumn-drift.png)、[沙暴](terrain-06/Autumn-sand.png)、[風停積沙](terrain-06/Autumn-settled.png) |
| 冬 | [矩陣](terrain-06/Winter-matrix.png) | [陰](terrain-06/Winter-cloud.png)、[積雪](terrain-06/Winter-snow.png)、[退雪](terrain-06/Winter-thaw.png) |

強雪與沙暴時亮霧遮住部分坑壁，午夜截圖有白色弧線。矩陣未等待粒子穩定。僅驗證晶礦星地表，未窮舉連續強度、自然累積或植被換季。
