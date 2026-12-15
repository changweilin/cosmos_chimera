# 16 峽灣

高地草葉與地表共用冷暖色塊。陡壁保留原生岩層與縱向裂痕，疊加斷續的冰蝕刻痕，細紋在 40–90 m 間淡出。近岸有深色濕帶、淺水反光與碎鹽白邊。鹽霧隨風升高，積沙、積雪與灰較易留在乾燥緩坡。熔岩岸保留熱裂紋，冰晶星保留冰雪底色。

## 同鏡位對照

每列從左至右為近景關閉與開啟地表上色、反向遠景關閉與開啟、清晨、黃昏、午夜。關閉上色供同場景比較，非舊版執行檔。近景後退 8 m、升高 6 m，遠景後退 32 m、升高 29 m。測試角色以膠囊顯示。七種有季節的星球由上至下為春、夏、秋、冬，另三種使用固定氣候。

## 天氣矩陣

每列 16 格，從左上起依序編號。開關由低位至高位為雲、霧、風、雨、雪、沙、雷、熱、鹽霧，熔岩星另加火山灰。末段每項各測 16 個強度，沿用[第 13 輪的強度與累積流程](../terrain-13/README.md#天氣與覆蓋)。雲量限制降水，異象只顯示最強者，多組輸入可能得到相同畫面。每格檢查天氣與材質參數，未等待粒子穩定或窮舉連續強度。

Unity 6000.3.28f1 圖形模式，半徑 640 m。設定 `COSMIMERA_CAPTURE=fjord-all`，清除 `COSMIMERA_CAPTURE_PLANET`，執行 PlayMode [LandformCaptureTests](../../../Assets/_Project/Bootstrap/Tests/PlayMode/LandformCaptureTests.cs)。原始 PNG 存於 `Logs/`。

晨昏星此鏡位的正午與午夜分別落在遊戲判定的黃昏與清晨，表中按拍攝時間排列。疾風星部分畫面可見白色環帶。

## 冰晶星水線

兩列由左至右皆為無鹽霧、滿強度鹽霧、滿強度鹽霧加強風。上列固定晴光，只切換地表的鹽霧和風力參數，方便比較濕線高度。下列使用完整天氣輸入，濃霧會遮住部分岩壁。

![冰晶星水線與鹽霧](shore.jpg)

## 十星實景


| 星球 | 種子／地貌序號 | 近遠景與日照 | 天氣矩陣 |
|---|---|---|---|
| 疾風星 | 16／#4 | [對照](gale.jpg) | [春](gale-Spring.jpg)、[夏](gale-Summer.jpg)、[秋](gale-Autumn.jpg)、[冬](gale-Winter.jpg) |
| 冰晶星 | 2／#2 | [對照](ice_crystal.jpg) | [無季節](ice_crystal-fixed.jpg) |
| 熔岩星 | 4／#5 | [對照](lava.jpg) | [無季節](lava-fixed.jpg) |
| 鋼鐵星 | 13／#4 | [對照](metal.jpg) | [無季節](metal-fixed.jpg) |
| 晶礦星 | 16／#4 | [對照](mineral.jpg) | [春](mineral-Spring.jpg)、[夏](mineral-Summer.jpg)、[秋](mineral-Autumn.jpg)、[冬](mineral-Winter.jpg) |
| 海洋星 | 13／#4 | [對照](ocean.jpg) | [春](ocean-Spring.jpg)、[夏](ocean-Summer.jpg)、[秋](ocean-Autumn.jpg)、[冬](ocean-Winter.jpg) |
| 日耀星 | 2／#3 | [對照](radiant.jpg) | [春](radiant-Spring.jpg)、[夏](radiant-Summer.jpg)、[秋](radiant-Autumn.jpg)、[冬](radiant-Winter.jpg) |
| 風暴星 | 16／#4 | [對照](storm.jpg) | [春](storm-Spring.jpg)、[夏](storm-Summer.jpg)、[秋](storm-Autumn.jpg)、[冬](storm-Winter.jpg) |
| 晨昏星 | 13／#5 | [對照](twilight.jpg) | [春](twilight-Spring.jpg)、[夏](twilight-Summer.jpg)、[秋](twilight-Autumn.jpg)、[冬](twilight-Winter.jpg) |
| 翠綠星 | 9／#5 | [對照](verdant.jpg) | [春](verdant-Spring.jpg)、[夏](verdant-Summer.jpg)、[秋](verdant-Autumn.jpg)、[冬](verdant-Winter.jpg) |

共 16,384 組開關、4,480 格強度取樣。

## 地面累積與消退

| 天氣 | 作用中 | 停止後 |
|---|---:|---:|
| VolcanicAsh | 60.0% | 39.2% |
| Rain | 17.2% | 0.4% |
| Sandstorm | 17.6% | 3.6% |
| Blizzard | 38.0% | 17.6% |

![依表格順序，左為作用中，右為停止後](cover.jpg)
