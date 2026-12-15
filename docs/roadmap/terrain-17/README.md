# 17 裂谷

斜向岩層在縱向節理兩側錯開。冷紫岩面與鐵鏽色岩帶在遠處保留，細裂紋與金色岩緣在 40–90 m 淡出。谷底草地沿用星球的季節色票，碎石灘穿插其間。雨水加深裂隙，斜視可見濕岩亮邊。緩坡凹處比裸岩更容易留灰、積沙與積雪，強風會減少裸露處的覆蓋。

## 同鏡位對照

每張由左至右為近景關閉與開啟地表上色、反向遠景關閉與開啟、清晨、黃昏、午夜。近景後退 8 m、升高 6 m，遠景後退 32 m、升高 29 m。關閉上色使用同幀全域開關。測試角色以膠囊顯示。

七種有季節的星球由上至下為春、夏、秋、冬。熔岩星、鋼鐵星使用固定氣候。冰晶星的六個地貌名額由峽灣與寒帶地貌占滿，搖籃星固定種子沒有裂谷。

## 天氣矩陣

每列 16 格，從左上角的 0 開始。開關由低位至高位為雲、霧、風、雨、雪、沙、雷、熱、火山灰。第 256 格為單獨降灰，第 265 格為厚雲、雨與灰。最後九列依序各測 16 個強度，沿用[第 13 輪的強度與累積流程](../terrain-13/README.md#天氣與覆蓋)。每格驗證天氣與材質輸入。雲量限制降水，多組輸入可能得到相同畫面。未窮舉連續強度、等待粒子穩定或追蹤隨機塵捲風。

Unity 6000.3.28f1 圖形模式，半徑 640 m。設定 `COSMIMERA_CAPTURE=rift_valley-all`，清除 `COSMIMERA_CAPTURE_PLANET`，執行 PlayMode [LandformCaptureTests](../../../Assets/_Project/Bootstrap/Tests/PlayMode/LandformCaptureTests.cs)。原始 PNG 存於 `Logs/`。

| 星球 | 種子／地貌序號 | 近遠景與日照 | 天氣矩陣 |
|---|---|---|---|
| 疾風星 | 9／#5 | [對照](gale.jpg) | [春](gale-Spring.jpg)、[夏](gale-Summer.jpg)、[秋](gale-Autumn.jpg)、[冬](gale-Winter.jpg) |
| 熔岩星 | 1／#0 | [對照](lava.jpg) | [固定](lava-fixed.jpg) |
| 鋼鐵星 | 9／#3 | [對照](metal.jpg) | [固定](metal-fixed.jpg) |
| 晶礦星 | 9／#5 | [對照](mineral.jpg) | [春](mineral-Spring.jpg)、[夏](mineral-Summer.jpg)、[秋](mineral-Autumn.jpg)、[冬](mineral-Winter.jpg) |
| 海洋星 | 9／#3 | [對照](ocean.jpg) | [春](ocean-Spring.jpg)、[夏](ocean-Summer.jpg)、[秋](ocean-Autumn.jpg)、[冬](ocean-Winter.jpg) |
| 日耀星 | 1／#4 | [對照](radiant.jpg) | [春](radiant-Spring.jpg)、[夏](radiant-Summer.jpg)、[秋](radiant-Autumn.jpg)、[冬](radiant-Winter.jpg) |
| 風暴星 | 9／#5 | [對照](storm.jpg) | [春](storm-Spring.jpg)、[夏](storm-Summer.jpg)、[秋](storm-Autumn.jpg)、[冬](storm-Winter.jpg) |
| 晨昏星 | 13／#4 | [對照](twilight.jpg) | [春](twilight-Spring.jpg)、[夏](twilight-Summer.jpg)、[秋](twilight-Autumn.jpg)、[冬](twilight-Winter.jpg) |
| 翠綠星 | 2／#5 | [對照](verdant.jpg) | [春](verdant-Spring.jpg)、[夏](verdant-Summer.jpg)、[秋](verdant-Autumn.jpg)、[冬](verdant-Winter.jpg) |

共 15,360 組開關與 4,320 格強度取樣。部分星球遠景可見白色環帶，晨昏星近景有半透明特效遮住角色。

## 地面累積與消退

| 天氣 | 作用中 | 停止後 |
|---|---:|---:|
| VolcanicAsh | 60.0% | 39.2% |
| Rain | 17.2% | 0.4% |
| Sandstorm | 17.6% | 3.6% |
| Blizzard | 38.0% | 17.6% |

![依表格順序，左為作用中，右為停止後](cover.jpg)
