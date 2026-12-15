# 11 喀斯特九星實景

[第 06 輪](../terrain-art.md#karst-06)的縱向溶溝沿坑壁向下延伸。本輪沿等高線加上斷續的方解石亮邊和下方的冷色凹槽。雨水穿過的地方亮邊中斷，斜看濕岩時反光變強。遠處淡出細紋，保留石林剪影與大片明暗。

| 晶礦星春季正午，seed 1 | 第 06 輪 | 第 11 輪 |
|---|---|---|
| 看右側天坑壁 | ![縱向溶溝](../terrain-06/Day.png) | ![橫向岩層與縱向溶溝](mineral-Day.png) |

熔岩星原先跳過喀斯特材質。本輪讓淺色石灰岩露出地表，火山灰先沉積在緩坡凹處，橙色裂縫仍穿過灰白岩面。

![熔岩星正午遠景](lava-vista.png)

## 同鏡位比較

每張圖從左到右依序為正午近景關閉與開啟地表上色、正午遠景關閉與開啟、清晨、黃昏、午夜。近景退 8 m、升 6 m，遠景從反向退 32 m、升 29 m。四季星球由上至下為春、夏、秋、冬，同種子重建植被、雪線與氣候。冰晶星六個名額由冰雪地貌與峽灣占滿，搖籃星固定種子沒有喀斯特。

| 星球 | seed／地貌序號 | 近遠景與日照 | 天氣矩陣 |
|---|---|---|---|
| 疾風星 | 6／#4 | [實景](gale.jpg) | [春](gale-Spring.png)、[夏](gale-Summer.png)、[秋](gale-Autumn.png)、[冬](gale-Winter.png) |
| 熔岩星 | 7／#4 | [實景](lava.jpg) | [無季節](lava-fixed.png) |
| 鋼鐵星 | 12／#4 | [實景](metal.jpg) | [無季節](metal-fixed.png) |
| 晶礦星 | 1／#2 | [實景](mineral.jpg) | [春](mineral-Spring.png)、[夏](mineral-Summer.png)、[秋](mineral-Autumn.png)、[冬](mineral-Winter.png) |
| 海洋星 | 1／#4 | [實景](ocean.jpg) | [春](ocean-Spring.png)、[夏](ocean-Summer.png)、[秋](ocean-Autumn.png)、[冬](ocean-Winter.png) |
| 日耀星 | 9／#5 | [實景](radiant.jpg) | [春](radiant-Spring.png)、[夏](radiant-Summer.png)、[秋](radiant-Autumn.png)、[冬](radiant-Winter.png) |
| 風暴星 | 6／#4 | [實景](storm.jpg) | [春](storm-Spring.png)、[夏](storm-Summer.png)、[秋](storm-Autumn.png)、[冬](storm-Winter.png) |
| 晨昏星 | 7／#4 | [實景](twilight.jpg) | [春](twilight-Spring.png)、[夏](twilight-Summer.png)、[秋](twilight-Autumn.png)、[冬](twilight-Winter.png) |
| 翠綠星 | 11／#4 | [實景](verdant.jpg) | [春](verdant-Spring.png)、[夏](verdant-Summer.png)、[秋](verdant-Autumn.png)、[冬](verdant-Winter.png) |

沿用[第 09 輪的矩陣格序與門檻](../terrain-09/README.md#如何讀矩陣)。30 個場景各測 256 組一般天氣開關，晶礦星四季與熔岩星另測晶塵或火山灰，共 8,960 組。另有 3,920 格單項強度取樣。連續強度未窮舉，快速切換未等待粒子消散。鋼鐵星黃昏與晶礦星春季午夜可見白色弧帶，來源未確認。

## 地表覆蓋

晶礦星春季測水、沙、雪，熔岩星測灰。每項啟動後推進 150 秒，停止後推進 90 秒，各等待 5 秒取樣。百分比為遊戲累積量，實際覆蓋範圍受坡度與岩面凹凸影響。

| 測項 | 作用中 | 停止後 |
|---|---:|---:|
| 積水 | 17.2% | 0.4% |
| 積沙 | 17.6% | 3.6% |
| 積雪 | 38.0% | 17.6% |
| 積灰 | 60.0% | 39.2% |

![依上表順序，左為作用中，右為停止後](deposits.jpg)

## 重現

Unity 6000.3.28f1，R = 640 m。設定 `COSMIMERA_CAPTURE=karst-all`，以圖形模式執行 PlayMode 的 [LandformCaptureTests](../../../Assets/_Project/Bootstrap/Tests/PlayMode/LandformCaptureTests.cs)。輸出位於 `Logs/karst-<星球 ID>-<季節或 fixed>-*.png`。
