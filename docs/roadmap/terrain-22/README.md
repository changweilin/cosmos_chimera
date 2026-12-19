# 22 高山

山脊以冷藍岩面和暖灰岩肋分出大塊明暗，緩坡保留星球的季節底色。沿山脈彎折的岩層只有一側帶斷續亮邊，細紋在 40～90 m 淡出。雨水壓暗岩縫，低角度可見濕亮反光。強風與龍捲風削薄裸露處的覆蓋，凹處較容易留住積雪、積沙和火山灰。輻射塵在裂縫留下黃綠色，遇雨減淡。離子風暴沿用遊戲的天空與天氣演出。

## 鋼鐵星陡坡

![上排近景、中排遠景，左關閉地表上色、右開啟。下排為清晨與黃昏](compare.jpg)

鋼鐵星的地貌間底色也採用高山上色。補拍使用種子 2 的第 0 號地貌，沿山脊兩側搜尋落差最大的乾燥坡段。重現時設定 `COSMIMERA_CAPTURE=mountain-ridge` 與 `COSMIMERA_CAPTURE_PLANET=metal_planet`。另驗 [512 組開關與 144 格強度](ridge.jpg)，未重複計入下表。

## 同鏡位對照

每列由左至右為近景關閉／開啟地表上色、反向遠景關閉／開啟、清晨、黃昏、午夜。近景後退 8 m、升高 6 m，遠景後退 32 m、升高 29 m。開關也會影響周圍地貌。膠囊為測試角色。熔岩星和晨昏星的近景有樹木遮擋，疾風星與風暴星的遠景有白環。

四季由上至下為春、夏、秋、冬。熔岩星和鋼鐵星採固定氣候。冰晶星的六個地貌名額由寒帶地貌與峽灣占滿，[搖籃星固定種子](../terrain-art.md#cradle-03)沒有高山。

## 天氣矩陣

每列 16 格，左上角為 0。前八個位元由低至高為雲、霧、風、雨、雪、沙、雷、熱。一般星球第 256 格單獨輸入輻射塵，熔岩星另於第 512 格輸入火山灰。風暴星的第 256、512、1024 格依序為龍捲風、輻射塵、離子風暴。末尾每項各取 16 個強度，詳見[強度與地面覆蓋流程](../terrain-13/README.md#天氣與覆蓋)。

矩陣以遊戲規則解析各組輸入並檢查材質參數，多組輸入可能得到相同天氣。輻射塵採模擬輸入，自然發生還需鄰近未來聚落。未窮舉連續強度、等候每格粒子穩定或量測 GPU 幀時間。

Unity 6000.3.28f1 圖形模式，半徑 640 m。設定 `COSMIMERA_CAPTURE=mountain-all`，清除 `COSMIMERA_CAPTURE_PLANET`，執行 PlayMode [LandformCaptureTests](../../../Assets/_Project/Bootstrap/Tests/PlayMode/LandformCaptureTests.cs)。原始 PNG 存於 `Logs/`。擷取大圖時 D3D12 曾提示上傳緩衝區不足，逐張核對了矩陣尺寸與各格非全黑。


| 星球 | 種子／地貌序號 | 近遠景與日照 | 天氣矩陣 |
|---|---|---|---|
| 疾風星 | 1／#0 | [對照](gale.jpg) | [春](gale-Spring.jpg)、[夏](gale-Summer.jpg)、[秋](gale-Autumn.jpg)、[冬](gale-Winter.jpg) |
| 熔岩星 | 9／#5 | [對照](lava.jpg) | [無季節](lava-fixed.jpg) |
| 鋼鐵星 | 2／#0 | [對照](metal.jpg) | [無季節](metal-fixed.jpg) |
| 晶礦星 | 11／#4 | [對照](mineral.jpg) | [春](mineral-Spring.jpg)、[夏](mineral-Summer.jpg)、[秋](mineral-Autumn.jpg)、[冬](mineral-Winter.jpg) |
| 海洋星 | 7／#5 | [對照](ocean.jpg) | [春](ocean-Spring.jpg)、[夏](ocean-Summer.jpg)、[秋](ocean-Autumn.jpg)、[冬](ocean-Winter.jpg) |
| 日耀星 | 11／#3 | [對照](radiant.jpg) | [春](radiant-Spring.jpg)、[夏](radiant-Summer.jpg)、[秋](radiant-Autumn.jpg)、[冬](radiant-Winter.jpg) |
| 風暴星 | 1／#0 | [對照](storm.jpg) | [春](storm-Spring.jpg)、[夏](storm-Summer.jpg)、[秋](storm-Autumn.jpg)、[冬](storm-Winter.jpg) |
| 晨昏星 | 9／#5 | [對照](twilight.jpg) | [春](twilight-Spring.jpg)、[夏](twilight-Summer.jpg)、[秋](twilight-Autumn.jpg)、[冬](twilight-Winter.jpg) |
| 翠綠星 | 53／#4 | [對照](verdant.jpg) | [春](verdant-Spring.jpg)、[夏](verdant-Summer.jpg)、[秋](verdant-Autumn.jpg)、[冬](verdant-Winter.jpg) |

共 22,016 組開關、4,464 格強度取樣。

## 地面累積與消退

| 天氣 | 作用中 | 停止後 |
|---|---:|---:|
| VolcanicAsh | 60.0% | 39.2% |
| Rain | 17.2% | 0.4% |
| Sandstorm | 17.6% | 3.6% |
| Blizzard | 38.0% | 17.6% |

![依表格順序，左為作用中，右為停止後](cover.jpg)
