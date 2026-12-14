# 地形美術優化表

以超越《曠野之息》的地形美術為目標。每輪以相同種子與鏡位比較近景材質、遠景層次和不同光照下的辨識度。完成時間採台北時間（UTC+8）。

| 編號 | 完成日期時間 | 優化模型與版本 | 地形與範圍 | 改動 | 實景比對 |
|---|---|---|---|---|---|
| 01 | 2026-12-14 17:25 | OpenAI GPT-6（Codex，次版本未提供） | 冰晶星凍土，以冰河為主景 | 雪緣冷色陰影、藍冰裂隙與單側斷續霜邊，遠處淡出細紋 | [冰河與冰斗](#ice-01) |
| 02 | 2026-12-14 18:02 | OpenAI GPT-6（Codex，次版本未提供） | 冰晶星凍土，以冰河驗證 | 降雪遮蓋冰隙、退雪露冰、濕冰反差、積沙染色、鑽石塵霜邊 | [天氣與退雪](#ice-02) |

每輪填寫實際執行模型的名稱與可確認版本（例如 Astra 6.3），另記天氣、季節與未驗證範圍。

## 待優化清單

依 [地貌生成器](../../Assets/_Project/Features/WorldGen/Runtime/Model/LandformSynth.cs)與[進階地形目錄](../../Assets/_Project/Features/WorldGen/Api/AdvancedTerrain.cs)列出 24 種地表、10 種地城。狀態只追蹤本表的專項優化。「部分」表示第 01 輪有冰晶星實景比對或檢視，仍缺其他環境的驗證。「待優化」表示尚無專項紀錄。

### 一般地表（24）

地表使用遊戲內地形 ID。生成器的 `volcano`、`cave` 在地表分別對應火山外圍、岩洞外圍，與地城分開追蹤。

| 地形 | ID | 地形異象 | 狀態 |
|---|---|---|---|
| 林地 | `forest` | 孢子霧（翠綠星） | 待優化 |
| 河谷 | `river_valley` | — | 待優化 |
| 火山外圍 | `volcano_foothills` | 火山灰 | 待優化 |
| 裂谷 | `rift_valley` | 火山灰 | 待優化 |
| 冰原 | `ice_field` | 鑽石塵 | 待優化 |
| 峽灣 | `fjord` | 鹽霧 | 待優化 |
| 台地 | `plateau` | 龍捲風、離子風暴（風暴星） | 待優化 |
| 群島 | `archipelago` | 鹽霧、離子風暴（風暴星） | 待優化 |
| 峽谷 | `canyon` | 晶塵（晶礦星） | 待優化 |
| 岩洞外圍 | `cavern_outer` | 輻射塵（晶礦星） | 待優化 |
| 永晝海岸 | `eternal_day` | 太陽閃焰 | 待優化 |
| 永夜海岸 | `eternal_night` | 瘴氣 | 待優化 |
| 草原 | `grassland` | — | 待優化 |
| 沙漠 | `desert` | 龍捲風 | 待優化 |
| 沼澤 | `swamp` | 孢子霧（翠綠星）、瘴氣 | 待優化 |
| 高山 | `mountain` | 龍捲風與離子風暴（均限風暴星） | 待優化 |
| 凍原 | `tundra` | 鑽石塵 | 部分（01） |
| 冰河 | `glacier` | 鑽石塵 | 部分（01、02） |
| 冰斗 | `cirque` | 鑽石塵 | 部分（01） |
| 冰磧丘陵 | `moraine` | — | 部分（01） |
| 喀斯特 | `karst` | 晶塵（晶礦星） | 待優化 |
| 玄武岩階地 | `basalt_terrace` | 火山灰 | 待優化 |
| 花崗岩圓丘 | `granite_domes` | 晶塵（晶礦星） | 待優化 |
| 板岩斷崖 | `slate_cliffs` | 晶塵（晶礦星） | 待優化 |

### 進階地形地城（10）

| 地城 | ID | 形式 | 地形異象 | 狀態 |
|---|---|---|---|---|
| 機房／工廠／研究室 | `laboratory` | 室內 | 輻射塵 | 待優化 |
| 雨林 | `rainforest` | 地表迷宮 | 孢子霧（翠綠星） | 待優化 |
| 深海 | `deep_sea` | 室內 | 鹽霧 | 待優化 |
| 火山口 | `volcano` | 地表迷宮 | 火山灰 | 待優化 |
| 礦坑／洞穴 | `cave` | 室內 | 輻射塵與晶塵（均限晶礦星） | 待優化 |
| 冰棚／冰冠／永久凍土 | `ice_cap` | 地表迷宮 | 鑽石塵 | 待優化 |
| 高塔 | `tower` | 室內 | 離子風暴 | 待優化 |
| 太空設施／浮空島 | `space` | 室內 | 龍捲風、離子風暴、太陽閃焰 | 待優化 |
| 迷宮 | `labyrinth` | 地表迷宮 | 瘴氣 | 待優化 |
| 神廟 | `temple` | 室內 | 太陽閃焰 | 待優化 |

### 天氣與季節驗證範圍

- 地表與戶外迷宮依[天氣規則](../design/weather.md)檢查晴朗基準、雲、霧、風、雨、雪、沙、雷、熱的可達組合、轉場與地面累積。室內地城只檢查適用異象。
- 異象欄依 [WeatherTables](../../Assets/_Project/Features/WorldGen/Runtime/Model/WeatherTables.cs) 列地形偏向。另計熔岩星全域火山灰。「—」表示沒有地形專屬異象。
- [季節規則](../../Assets/_Project/Features/WorldGen/Api/Season.cs)只讓翠綠、風暴、晨昏、晶礦、海洋、疾風、日耀七種星球依種子抽春夏秋冬，整場固定。冰晶、熔岩、鋼鐵星無季節。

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

本次材質輸入的積雪覆蓋值由暴風雪時的 41.2% 降至轉晴後的 10.8%。沙暴截圖左側有白色弧線，開關材質效果時皆可見，來源待查。
