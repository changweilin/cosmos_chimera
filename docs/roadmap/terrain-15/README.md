# 15 河谷

河谷的草坡沿用星球的季節色票，草葉和地表共用冷暖色塊。近岸依河道遮罩混合青灰礫石、暖沙和斷續亮邊。雨後低角度可見濕岸反光，積雪、積沙與火山灰在較乾的岸肩留得較多。細筆觸在 40–90 m 間淡出。

## 同鏡位對照

七種有季節的星球由上而下為春、夏、秋、冬。熔岩星與鋼鐵星只有固定氣候。冰晶星的六個地貌名額由峽灣與寒帶地貌占滿，搖籃星固定種子沒有河谷。

每列依序為近景關閉與開啟地表上色、反向遠景關閉與開啟、清晨、黃昏、午夜。近景後退 8 m、升高 6 m，遠景後退 32 m、升高 29 m。測試角色以膠囊顯示。關閉上色供同一場景比對，並非舊版執行檔。

## 天氣矩陣

沿用[第 13 輪的格號、強度與累積流程](../terrain-13/README.md#天氣與覆蓋)。每列 16 格，開關從低位至高位為雲、霧、風、雨、雪、沙、雷、熱，僅熔岩星追加火山灰。末段每項各測 16 個強度。輸入經天氣規則解析，多組可能顯示相同結果。矩陣驗證材質參數，不等待粒子穩定，未窮舉連續強度。

Unity 6000.3.28f1 圖形模式，半徑 640 m。設定 `COSMIMERA_CAPTURE=river_valley-all`，清除 `COSMIMERA_CAPTURE_PLANET`，執行 PlayMode [LandformCaptureTests](../../../Assets/_Project/Bootstrap/Tests/PlayMode/LandformCaptureTests.cs)。原始 PNG 存於 `Logs/`。

| 星球 | 種子／地貌序號 | 近遠景與日照 | 天氣矩陣 |
|---|---|---|---|
| 疾風星 | 2／#5 | [對照](gale.jpg) | [春](gale-Spring.jpg)、[夏](gale-Summer.jpg)、[秋](gale-Autumn.jpg)、[冬](gale-Winter.jpg) |
| 熔岩星 | 2／#4 | [對照](lava.jpg) | [無季節](lava-fixed.jpg) |
| 鋼鐵星 | 3／#5 | [對照](metal.jpg) | [無季節](metal-fixed.jpg) |
| 晶礦星 | 2／#5 | [對照](mineral.jpg) | [春](mineral-Spring.jpg)、[夏](mineral-Summer.jpg)、[秋](mineral-Autumn.jpg)、[冬](mineral-Winter.jpg) |
| 海洋星 | 3／#5 | [對照](ocean.jpg) | [春](ocean-Spring.jpg)、[夏](ocean-Summer.jpg)、[秋](ocean-Autumn.jpg)、[冬](ocean-Winter.jpg) |
| 日耀星 | 1／#2 | [對照](radiant.jpg) | [春](radiant-Spring.jpg)、[夏](radiant-Summer.jpg)、[秋](radiant-Autumn.jpg)、[冬](radiant-Winter.jpg) |
| 風暴星 | 2／#5 | [對照](storm.jpg) | [春](storm-Spring.jpg)、[夏](storm-Summer.jpg)、[秋](storm-Autumn.jpg)、[冬](storm-Winter.jpg) |
| 晨昏星 | 2／#4 | [對照](twilight.jpg) | [春](twilight-Spring.jpg)、[夏](twilight-Summer.jpg)、[秋](twilight-Autumn.jpg)、[冬](twilight-Winter.jpg) |
| 翠綠星 | 3／#3 | [對照](verdant.jpg) | [春](verdant-Spring.jpg)、[夏](verdant-Summer.jpg)、[秋](verdant-Autumn.jpg)、[冬](verdant-Winter.jpg) |

共 7,936 組開關、3,856 格強度取樣。

## 地面累積與消退

| 天氣 | 作用中 | 停止後 |
|---|---:|---:|
| VolcanicAsh | 60.0% | 39.2% |
| Rain | 17.2% | 0.4% |
| Sandstorm | 17.6% | 3.6% |
| Blizzard | 38.0% | 17.6% |

![依表格順序，左為作用中，右為停止後](cover.jpg)
