# 18 火山外圍

冷卻熔岩沿火口向外形成弧形皺褶。遠處保留藍紫玄武岩和鐵紅火山渣的大片色塊，近處可見斷續的硫黃沉積。雨水加深沖溝，斜視時岩緣映出冷光。積灰、沙與雪優先留在緩坡凹處，強風下裸露岩脊先露出來。熔岩星保留既有的熱裂隙。

## 同鏡位對照

每張由左至右依序為近景關閉／開啟地表上色、反向遠景關閉／開啟、清晨、黃昏、午夜。關閉上色使用全域開關，會一併停用周圍地貌的專項上色。近景後退 8 m、升高 6 m，遠景後退 32 m、升高 29 m。測試角色以膠囊顯示。

有季節的星球由上至下為春、夏、秋、冬。熔岩星、鋼鐵星為固定氣候。冰晶星的六個地貌名額由峽灣與寒帶地貌占滿，搖籃星固定種子沒有火山外圍。

## 天氣矩陣

每列 16 格，左上角為 0。低位至高位依序是雲、霧、風、雨、雪、沙、雷、熱、火山灰。第 256 格為降灰，第 265 格為厚雲、雨與灰。末九列依序取樣各項的 16 個強度，詳見[強度與地面覆蓋流程](../terrain-13/README.md#天氣與覆蓋)。每格檢查天氣和材質輸入，雲量會限制降水。未窮舉連續強度、等待粒子穩定或追蹤隨機塵捲風。

Unity 6000.3.28f1 圖形模式，半徑 640 m。設定 `COSMIMERA_CAPTURE=volcano-all`，清除 `COSMIMERA_CAPTURE_PLANET`，執行 PlayMode [LandformCaptureTests](../../../Assets/_Project/Bootstrap/Tests/PlayMode/LandformCaptureTests.cs)。原始 PNG 存於 `Logs/`。


| 星球 | 種子／地貌序號 | 近遠景與日照 | 天氣矩陣 |
|---|---|---|---|
| 疾風星 | 4／#4 | [對照](gale.jpg) | [春](gale-Spring.jpg)、[夏](gale-Summer.jpg)、[秋](gale-Autumn.jpg)、[冬](gale-Winter.jpg) |
| 熔岩星 | 1／#2 | [對照](lava.jpg) | [無季節](lava-fixed.jpg) |
| 鋼鐵星 | 1／#3 | [對照](metal.jpg) | [無季節](metal-fixed.jpg) |
| 晶礦星 | 4／#4 | [對照](mineral.jpg) | [春](mineral-Spring.jpg)、[夏](mineral-Summer.jpg)、[秋](mineral-Autumn.jpg)、[冬](mineral-Winter.jpg) |
| 海洋星 | 1／#3 | [對照](ocean.jpg) | [春](ocean-Spring.jpg)、[夏](ocean-Summer.jpg)、[秋](ocean-Autumn.jpg)、[冬](ocean-Winter.jpg) |
| 日耀星 | 2／#4 | [對照](radiant.jpg) | [春](radiant-Spring.jpg)、[夏](radiant-Summer.jpg)、[秋](radiant-Autumn.jpg)、[冬](radiant-Winter.jpg) |
| 風暴星 | 4／#4 | [對照](storm.jpg) | [春](storm-Spring.jpg)、[夏](storm-Summer.jpg)、[秋](storm-Autumn.jpg)、[冬](storm-Winter.jpg) |
| 晨昏星 | 1／#4 | [對照](twilight.jpg) | [春](twilight-Spring.jpg)、[夏](twilight-Summer.jpg)、[秋](twilight-Autumn.jpg)、[冬](twilight-Winter.jpg) |
| 翠綠星 | 8／#4 | [對照](verdant.jpg) | [春](verdant-Spring.jpg)、[夏](verdant-Summer.jpg)、[秋](verdant-Autumn.jpg)、[冬](verdant-Winter.jpg) |

共 15,360 組開關、4,320 格強度取樣。晨昏星近景與部分遠景在開關上色時都可見白色環帶，晶礦星退雪時也有局部遮擋。

## 地面累積與消退

| 天氣 | 作用中 | 停止後 |
|---|---:|---:|
| VolcanicAsh | 59.6% | 38.8% |
| Rain | 16.8% | 0.4% |
| Sandstorm | 17.6% | 3.6% |
| Blizzard | 38.0% | 17.6% |

![依表格順序，左為作用中，右為停止後](cover.jpg)
