# 21 開闊台地

台頂用順著地貌延展的金褐草帶襯托季節底色。陡坡改用依海拔彎折的赭色岩層與藍紫暗面，細紋在 40～90 m 淡出。強風和龍捲風提亮風蝕邊緣，裸露處較難留住沙、雪與灰。雨水壓暗凹處，低角度能看見濕亮岩緣。輻射塵在溝紋留下黃綠斑點，遇雨減淡。離子風暴沿用遊戲的天氣演出。

## 同鏡位對照

沿台緣取景。每列由左至右為近景關閉／開啟地表上色、反向遠景關閉／開啟、清晨、黃昏、午夜。近景後退 8 m、升高 6 m，遠景後退 32 m、升高 29 m。全域開關也影響鄰近地貌。風暴星的地貌間底色同樣採用台地上色。膠囊為測試角色。

季節由上至下為春、夏、秋、冬，熔岩星和鋼鐵星為固定氣候。冰晶星的六個名額由寒帶地貌和峽灣占滿，[搖籃星固定種子](../terrain-art.md#cradle-03)未生成台地。

## 天氣矩陣

每列 16 格，左上角為 0。低位到高位依序為雲、霧、風、雨、雪、沙、雷、熱、龍捲風、輻射塵。風暴星另加離子風暴，熔岩星另加火山灰。單獨輸入三種異象的格號依序為 256、512、1024。最後 10 或 11 列每項各取 16 個強度，詳見[強度與地面覆蓋流程](../terrain-13/README.md#天氣與覆蓋)。

矩陣以遊戲天氣規則解析手動輸入並檢查材質參數。多種輸入可得到相同天氣，輻射塵自然出現還需鄰近未來聚落。未窮舉連續強度、等候粒子穩定或量測 GPU 幀時間。

Unity 6000.3.28f1 圖形模式，半徑 640 m。設定 `COSMIMERA_CAPTURE=plateau-all`，清除 `COSMIMERA_CAPTURE_PLANET`，執行 PlayMode [LandformCaptureTests](../../../Assets/_Project/Bootstrap/Tests/PlayMode/LandformCaptureTests.cs)。原始 PNG 存於 `Logs/`。

疾風星與晶礦星等鏡位有白環，關閉地表上色時也看得到。強雪和濃霧會遮住遠處崖壁。矩陣快速換天氣時可能保留前一格的粒子，適合檢查地表覆蓋，粒子演出需另看連續畫面。

![疾風星春季，上排近景、下排遠景，左為關閉地表上色、右為開啟](compare.jpg)

| 星球 | 種子／地貌序號 | 近遠景與日照 | 天氣矩陣 |
|---|---|---|---|
| 疾風星 | 1／#3 | [對照](gale.jpg) | [春](gale-Spring.jpg)、[夏](gale-Summer.jpg)、[秋](gale-Autumn.jpg)、[冬](gale-Winter.jpg) |
| 熔岩星 | 11／#4 | [對照](lava.jpg) | [無季節](lava-fixed.jpg) |
| 鋼鐵星 | 3／#3 | [對照](metal.jpg) | [無季節](metal-fixed.jpg) |
| 晶礦星 | 3／#5 | [對照](mineral.jpg) | [春](mineral-Spring.jpg)、[夏](mineral-Summer.jpg)、[秋](mineral-Autumn.jpg)、[冬](mineral-Winter.jpg) |
| 海洋星 | 3／#3 | [對照](ocean.jpg) | [春](ocean-Spring.jpg)、[夏](ocean-Summer.jpg)、[秋](ocean-Autumn.jpg)、[冬](ocean-Winter.jpg) |
| 日耀星 | 16／#3 | [對照](radiant.jpg) | [春](radiant-Spring.jpg)、[夏](radiant-Summer.jpg)、[秋](radiant-Autumn.jpg)、[冬](radiant-Winter.jpg) |
| 風暴星 | 1／#3 | [對照](storm.jpg) | [春](storm-Spring.jpg)、[夏](storm-Summer.jpg)、[秋](storm-Autumn.jpg)、[冬](storm-Winter.jpg) |
| 晨昏星 | 3／#4 | [對照](twilight.jpg) | [春](twilight-Spring.jpg)、[夏](twilight-Summer.jpg)、[秋](twilight-Autumn.jpg)、[冬](twilight-Winter.jpg) |
| 翠綠星 | 2／#4 | [對照](verdant.jpg) | [春](verdant-Spring.jpg)、[夏](verdant-Summer.jpg)、[秋](verdant-Autumn.jpg)、[冬](verdant-Winter.jpg) |

共 35,840 組開關、4,880 格強度取樣。

## 地面累積與消退

| 天氣 | 作用中 | 停止後 |
|---|---:|---:|
| VolcanicAsh | 60.0% | 39.2% |
| Rain | 17.2% | 0.4% |
| Sandstorm | 17.6% | 3.6% |
| Blizzard | 38.0% | 17.6% |

![依表格順序，左為作用中，右為停止後](cover.jpg)
