# 10 花崗岩圓丘跨星球實景

延續 [07 的剝落岩片](../terrain-07/README.md)。石英亮邊沿著長石岩片斷續出現，掠角看濕岩時反光較強，遠處隨岩片細紋淡出。熔岩星的橙色裂縫穿過冷灰斜坡，灰燼先填滿緩坡上的凹槽，凸緣仍露出岩色。

![熔岩星花崗岩圓丘與發光裂縫](lava-vista.png)

## 同鏡位比較

每列由左至右為正午近景關閉地表上色、開啟上色、正午遠景關閉、開啟、日出、黃昏及午夜。前後圖比較完整地表著色效果。要單看本輪與 07 的差別，可對照晶礦星冬季和 [07 正午近景](../terrain-07/Day.png)。

近景退 8 m、升 6 m，沿圓丘側面取景。遠景退 32 m、升 29 m。四季星球由上至下為春、夏、秋、冬，各季使用同一種子重建植被、雪線與氣候。冰晶星六個地貌名額由冰雪地貌與峽灣占滿，搖籃星固定種子沒有花崗岩圓丘。

| 星球 | seed／地貌序號 | 近遠景與日照 | 天氣矩陣 |
|---|---|---|---|
| 疾風星 | 1／#2 | [實景](gale.jpg) | [春](gale-Spring.png)、[夏](gale-Summer.png)、[秋](gale-Autumn.png)、[冬](gale-Winter.png) |
| 熔岩星 | 3／#3 | [實景](lava.jpg) | [無季節](lava-fixed.png) |
| 鋼鐵星 | 1／#0 | [實景](metal.jpg) | [無季節](metal-fixed.png) |
| 晶礦星 | 7／#5 | [實景](mineral.jpg) | [春](mineral-Spring.png)、[夏](mineral-Summer.png)、[秋](mineral-Autumn.png)、[冬](mineral-Winter.png) |
| 海洋星 | 4／#3 | [實景](ocean.jpg) | [春](ocean-Spring.png)、[夏](ocean-Summer.png)、[秋](ocean-Autumn.png)、[冬](ocean-Winter.png) |
| 日耀星 | 3／#3 | [實景](radiant.jpg) | [春](radiant-Spring.png)、[夏](radiant-Summer.png)、[秋](radiant-Autumn.png)、[冬](radiant-Winter.png) |
| 風暴星 | 1／#2 | [實景](storm.jpg) | [春](storm-Spring.png)、[夏](storm-Summer.png)、[秋](storm-Autumn.png)、[冬](storm-Winter.png) |
| 晨昏星 | 4／#4 | [實景](twilight.jpg) | [春](twilight-Spring.png)、[夏](twilight-Summer.png)、[秋](twilight-Autumn.png)、[冬](twilight-Winter.png) |
| 翠綠星 | 7／#5 | [實景](verdant.jpg) | [春](verdant-Spring.png)、[夏](verdant-Summer.png)、[秋](verdant-Autumn.png)、[冬](verdant-Winter.png) |

矩陣沿用 [09 的格序、門檻與限制](../terrain-09/README.md#如何讀矩陣)。30 個場景各測 256 組一般天氣開關，晶礦星四季與熔岩星另測晶塵或火山灰，共 8,960 組。另有 3,920 格單項強度取樣。遊戲會合併部分天氣輸入，快速切換未等待粒子消散，連續強度未窮舉。鋼鐵星遠景的白色環線在關閉與開啟地表上色時都可見，來源尚未確認。

## 地表覆蓋

在晶礦星春季及熔岩星啟動天氣，推進 150 秒，停止後再推進 90 秒。每次推進後等待 5 秒。表內數值來自遊戲的累積量，實際著色還受坡度與岩縫位置影響。

| 測項 | 作用中 | 停止後 |
|---|---:|---:|
| 晶礦星積水 | 17.2% | 0.4% |
| 晶礦星積沙 | 17.6% | 3.6% |
| 晶礦星積雪 | 38.0% | 17.6% |
| 熔岩星積灰 | 60.0% | 39.2% |

![依上表順序，左為作用中，右為停止後](deposits.jpg)

## 重現

Unity 6000.3.28f1，R = 640 m。設定 `COSMIMERA_CAPTURE=granite-all`，以圖形模式執行 PlayMode 的 [LandformCaptureTests](../../../Assets/_Project/Bootstrap/Tests/PlayMode/LandformCaptureTests.cs)。輸出位於 `Logs/granite-<星球 ID>-<季節或 fixed>-*.png`。
