# 20 玄武岩階地

不規則柱狀節理沿階面延伸到陡壁。平頂混合鐵鏽色與星球的季節底色，岩壁保留藍灰陰影。雨水加深裂隙，低角度可見濕亮岩緣。風削薄裸露處的積沙與火山灰，積雪優先遮住緩坡。未來聚落附近的輻射塵會在裂隙邊緣留下黃綠色，遇雨減弱。細節在 40～90 m 淡出。

## 同鏡位對照

每列由左至右為近景關閉／開啟地表上色、反向遠景關閉／開啟、清晨、黃昏、午夜。全域開關也會影響周圍地貌。近景後退 8 m、升高 6 m，遠景後退 32 m、升高 29 m。膠囊為測試角色。

七顆有季節的星球由上至下為春、夏、秋、冬。熔岩星與鋼鐵星為固定氣候。冰晶星的六個名額由峽灣和寒帶地貌占滿，搖籃星固定種子沒有玄武岩階地。

## 天氣矩陣

每列 16 格，從左上角的 0 開始。低位到高位依序為雲、霧、風、雨、雪、沙、雷、熱、火山灰、輻射塵。第 256 格為火山灰，第 512 格為輻射塵，第 768 格同時輸入兩者，由遊戲判定主導異象。後十列各取 16 個強度，詳見[強度與地面覆蓋流程](../terrain-13/README.md#天氣與覆蓋)。

每格以遊戲天氣規則解析輸入並檢查材質參數。輻射塵用模擬輸入，實際出現還須鄰近未來聚落。未窮舉連續強度、等候粒子穩定或量測 GPU 幀時間。

Unity 6000.3.28f1 圖形模式，半徑 640 m。設定 `COSMIMERA_CAPTURE=basalt-all`，清除 `COSMIMERA_CAPTURE_PLANET`，執行 PlayMode [LandformCaptureTests](../../../Assets/_Project/Bootstrap/Tests/PlayMode/LandformCaptureTests.cs)。原始 PNG 存於 `Logs/`。

翠綠星遠景與海洋星春季遠景右側可見白環，關閉與開啟地表上色時皆存在。草密處會遮住部分裂隙，可對照疾風星和熔岩星的裸岩。

| 星球 | 種子／地貌序號 | 近遠景與日照 | 天氣矩陣 |
|---|---|---|---|
| 疾風星 | 7／#5 | [對照](gale.jpg) | [春](gale-Spring.jpg)、[夏](gale-Summer.jpg)、[秋](gale-Autumn.jpg)、[冬](gale-Winter.jpg) |
| 熔岩星 | 2／#1 | [對照](lava.jpg) | [無季節](lava-fixed.jpg) |
| 鋼鐵星 | 4／#3 | [對照](metal.jpg) | [無季節](metal-fixed.jpg) |
| 晶礦星 | 6／#4 | [對照](mineral.jpg) | [春](mineral-Spring.jpg)、[夏](mineral-Summer.jpg)、[秋](mineral-Autumn.jpg)、[冬](mineral-Winter.jpg) |
| 海洋星 | 12／#4 | [對照](ocean.jpg) | [春](ocean-Spring.jpg)、[夏](ocean-Summer.jpg)、[秋](ocean-Autumn.jpg)、[冬](ocean-Winter.jpg) |
| 日耀星 | 7／#4 | [對照](radiant.jpg) | [春](radiant-Spring.jpg)、[夏](radiant-Summer.jpg)、[秋](radiant-Autumn.jpg)、[冬](radiant-Winter.jpg) |
| 風暴星 | 7／#5 | [對照](storm.jpg) | [春](storm-Spring.jpg)、[夏](storm-Summer.jpg)、[秋](storm-Autumn.jpg)、[冬](storm-Winter.jpg) |
| 晨昏星 | 3／#3 | [對照](twilight.jpg) | [春](twilight-Spring.jpg)、[夏](twilight-Summer.jpg)、[秋](twilight-Autumn.jpg)、[冬](twilight-Winter.jpg) |
| 翠綠星 | 6／#4 | [對照](verdant.jpg) | [春](verdant-Spring.jpg)、[夏](verdant-Summer.jpg)、[秋](verdant-Autumn.jpg)、[冬](verdant-Winter.jpg) |

共 30,720 組開關、4,800 格強度取樣。

## 地面累積與消退

| 天氣 | 作用中 | 停止後 |
|---|---:|---:|
| 火山灰 | 60.0% | 39.2% |
| 雨 | 17.2% | 0.4% |
| 沙暴 | 17.6% | 3.6% |
| 暴雪 | 38.0% | 17.6% |

![依表格順序，左為作用中，右為停止後](cover.jpg)
