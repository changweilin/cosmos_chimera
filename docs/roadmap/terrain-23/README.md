# 23 群島

島上草地和草葉共用季節色，迎光面偏金綠，背光面偏青。向海依序露出貝砂、深色礁盤和濕亮的潮間帶。寬色塊保留到遠景，斷續的礁緣和潮痕在 40～90 m 淡出。

![左關閉地表上色，右開啟。由上至下為晶礦星春季、海洋星夏季、日耀星秋季](compare.jpg)

## 潮間帶

鹽霧隨風爬升，固定的退潮線仍留在低處。潮濕處少留積雪、積沙和火山灰。熔岩海岸不生成白色鹽痕。未來聚落附近的輻射塵會染亮礁緣，遇雨減淡。離子風暴沿用天空與天氣演出。

由上至下為晶礦星、海洋星、鋼鐵星、熔岩星。前三欄固定晴天光照，單獨切換地表參數，後兩欄加入天氣演出。熔岩星前三欄的原始像素完全一致。

![同鏡位的晴天、鹽霧材質、鹽霧加風材質、完整鹽霧與完整鹽霧加風](salt.jpg)

## 九星對照

每列從左至右為近景關閉／開啟地表上色、反向遠景關閉／開啟、清晨、黃昏、午夜。開關也影響周圍地貌。膠囊為測試角色。由上至下為春、夏、秋、冬。熔岩星和鋼鐵星使用固定氣候。冰晶星的六個名額已由寒帶地貌和峽灣占滿，搖籃星固定種子沒有群島。

疾風星原鏡位多為水面。另以 `COSMIMERA_CAPTURE=archipelago-shore`、`COSMIMERA_CAPTURE_PLANET=gale_planet` 計入星球高度雜訊後[補拍岸線](gale-shore.jpg)，四季各測 1,024 組開關與 160 格強度，未重複計入下表。

## 天氣矩陣

每列 16 格，從左上角第 0 格起算。前八個位元由低到高為雲、霧、風、雨、雪、沙、雷、熱。第 256、512 格分別單獨輸入鹽霧和輻射塵。第 1024 格在風暴星為離子風暴，在熔岩星為火山灰。末尾每項另測 16 個強度，詳見[取樣與覆蓋流程](../terrain-13/README.md#天氣與覆蓋)。

測試用遊戲規則解析輸入並檢查材質參數。多組輸入可能解析成相同天氣，輻射塵以模擬輸入觸發。未窮舉連續強度、等待每格粒子穩定或量測 GPU 幀時間。

以 Unity 6000.3.28f1 圖形模式、半徑 640 m 重現。設定 `COSMIMERA_CAPTURE=archipelago-all`，清除 `COSMIMERA_CAPTURE_PLANET`，執行 PlayMode [LandformCaptureTests](../../../Assets/_Project/Bootstrap/Tests/PlayMode/LandformCaptureTests.cs)。原始 PNG 存於 `Logs/`。


| 星球 | 種子／地貌序號 | 近遠景與日照 | 天氣矩陣 |
|---|---|---|---|
| 疾風星 | 3／#5 | [對照](gale.jpg) | [春](gale-Spring.jpg)、[夏](gale-Summer.jpg)、[秋](gale-Autumn.jpg)、[冬](gale-Winter.jpg) |
| 熔岩星 | 16／#3 | [對照](lava.jpg) | [無季節](lava-fixed.jpg) |
| 鋼鐵星 | 2／#4 | [對照](metal.jpg) | [無季節](metal-fixed.jpg) |
| 晶礦星 | 14／#4 | [對照](mineral.jpg) | [春](mineral-Spring.jpg)、[夏](mineral-Summer.jpg)、[秋](mineral-Autumn.jpg)、[冬](mineral-Winter.jpg) |
| 海洋星 | 2／#0 | [對照](ocean.jpg) | [春](ocean-Spring.jpg)、[夏](ocean-Summer.jpg)、[秋](ocean-Autumn.jpg)、[冬](ocean-Winter.jpg) |
| 日耀星 | 3／#4 | [對照](radiant.jpg) | [春](radiant-Spring.jpg)、[夏](radiant-Summer.jpg)、[秋](radiant-Autumn.jpg)、[冬](radiant-Winter.jpg) |
| 風暴星 | 3／#3 | [對照](storm.jpg) | [春](storm-Spring.jpg)、[夏](storm-Summer.jpg)、[秋](storm-Autumn.jpg)、[冬](storm-Winter.jpg) |
| 晨昏星 | 2／#5 | [對照](twilight.jpg) | [春](twilight-Spring.jpg)、[夏](twilight-Summer.jpg)、[秋](twilight-Autumn.jpg)、[冬](twilight-Winter.jpg) |
| 翠綠星 | 23／#4 | [對照](verdant.jpg) | [春](verdant-Spring.jpg)、[夏](verdant-Summer.jpg)、[秋](verdant-Autumn.jpg)、[冬](verdant-Winter.jpg) |

共 35,840 組開關、4,880 格強度取樣。

## 地面累積與消退

| 天氣 | 作用中 | 停止後 |
|---|---:|---:|
| VolcanicAsh | 60.0% | 39.2% |
| Rain | 17.2% | 0.4% |
| Sandstorm | 17.6% | 3.6% |
| Blizzard | 38.0% | 17.6% |

![依表格順序，左為作用中，右為停止後](cover.jpg)
