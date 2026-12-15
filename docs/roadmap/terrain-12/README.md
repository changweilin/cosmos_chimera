# 12 峽谷九星實景

[第 05 輪](../terrain-art.md#canyon-05)的赤褐色岩層沿著河道延伸。這次讓垂直裂隙切斷岩緣的暖色亮帶，並在下方加深陰影。看對岸右側，從河床到台地的高度差更容易辨認。雨水會加深裂隙，斜看濕岩時，岩緣和礦脈帶有冷色反光。

| 晶礦星春季正午，seed 1 | 第 05 輪 | 第 12 輪 |
|---|---|---|
| 河道兩側的砂岩 | ![原有岩層](../terrain-05/Day.png) | ![斷續岩緣與裂隙](mineral-Day.png) |

熔岩星也套用峽谷材質。緩坡和裂隙較容易留灰，橙色熔岩裂縫仍清晰可見。

![熔岩星峽谷遠景](lava-vista.png)

## 九星對照

每列由左至右為正午近景關閉與開啟地表上色、反向遠景關閉與開啟、清晨、黃昏、午夜。近景退 8 m、升 6 m，遠景退 32 m、升 29 m。四季星球由上至下依序為春、夏、秋、冬，每季用相同種子重建。冰晶星的六個地貌名額已由冰雪地貌和峽灣占滿，搖籃星固定種子沒有峽谷。

| 星球 | seed／地貌序號 | 近遠景與日照 | 天氣矩陣 |
|---|---|---|---|
| 疾風星 | 14／#4 | [實景](gale.jpg) | [春](gale-Spring.png)、[夏](gale-Summer.png)、[秋](gale-Autumn.png)、[冬](gale-Winter.png) |
| 熔岩星 | 3／#4 | [實景](lava.jpg) | [無季節](lava-fixed.png) |
| 鋼鐵星 | 2／#5 | [實景](metal.jpg) | [無季節](metal-fixed.png) |
| 晶礦星 | 1／#3 | [實景](mineral.jpg) | [春](mineral-Spring.png)、[夏](mineral-Summer.png)、[秋](mineral-Autumn.png)、[冬](mineral-Winter.png) |
| 海洋星 | 2／#4 | [實景](ocean.jpg) | [春](ocean-Spring.png)、[夏](ocean-Summer.png)、[秋](ocean-Autumn.png)、[冬](ocean-Winter.png) |
| 日耀星 | 2／#5 | [實景](radiant.jpg) | [春](radiant-Spring.png)、[夏](radiant-Summer.png)、[秋](radiant-Autumn.png)、[冬](radiant-Winter.png) |
| 風暴星 | 3／#5 | [實景](storm.jpg) | [春](storm-Spring.png)、[夏](storm-Summer.png)、[秋](storm-Autumn.png)、[冬](storm-Winter.png) |
| 晨昏星 | 5／#5 | [實景](twilight.jpg) | [春](twilight-Spring.png)、[夏](twilight-Summer.png)、[秋](twilight-Autumn.png)、[冬](twilight-Winter.png) |
| 翠綠星 | 3／#5 | [實景](verdant.jpg) | [春](verdant-Spring.png)、[夏](verdant-Summer.png)、[秋](verdant-Autumn.png)、[冬](verdant-Winter.png) |

疾風星春季正午的白色弧帶會遮住部分河岸，關閉地表上色後仍可見。清晨和午夜可看見完整河岸。

## 天氣與堆積

沿用[第 09 輪的矩陣順序與門檻](../terrain-09/README.md#如何讀矩陣)。30 個場景各測 256 組一般天氣開關，晶礦星四季另測晶塵，熔岩星另測火山灰，合計 8,960 組。另取樣 3,920 格單項強度。快速切換時未等待粒子消散，連續強度未窮舉。

晶礦星春季測水、沙、雪，熔岩星測灰。啟動後推進 150 秒，停止後推進 90 秒，兩次各等待 5 秒取樣。數值為遊戲累積量，畫面覆蓋範圍還受坡度和岩面起伏影響。

| 測項 | 作用中 | 停止後 |
|---|---:|---:|
| 積水 | 17.2% | 0.4% |
| 積沙 | 17.6% | 3.6% |
| 積雪 | 38.0% | 17.6% |
| 積灰 | 60.0% | 39.2% |

![由上至下為水、沙、雪、灰，左為作用中，右為停止後](deposits.jpg)

## 重現

Unity 6000.3.28f1，R = 640 m。設定 `COSMIMERA_CAPTURE=canyon-all`，以圖形模式執行 PlayMode 的 [LandformCaptureTests](../../../Assets/_Project/Bootstrap/Tests/PlayMode/LandformCaptureTests.cs)。原圖位於 `Logs/canyon-<星球 ID>-<季節或 fixed>-*.png`。
