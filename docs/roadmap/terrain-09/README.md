# 09 板岩斷崖跨星球實景

延續 [08 的晶礦星近景](../terrain-08/README.md)。熔岩星先繪製冷色板岩與暖色風化面，再疊加發光裂縫。火山灰停留在緩坡與凹處，遇水加深，陡壁保留岩色。

![熔岩星板岩斷崖與發光裂縫](lava-vista.png)

## 生成範圍與同鏡位對照

[生成器](../../../Assets/_Project/Features/WorldGen/Runtime/Model/TemplatePlanner.cs)優先選取符合星球標籤的地貌。冰晶星的冰原、峽灣、凍原、冰河、冰斗與冰磧丘陵占滿最多六個名額。搖籃星的固定種子也沒有板岩。其餘九種星球都實際生成了板岩斷崖。

下表每張實景圖由左至右為正午近景原版、優化版、遠景原版、優化版、日出、黃昏與午夜。多季星球由上至下為春、夏、秋、冬。每季重建場景，保持種子、地點與鏡位一致。近景退 8 m、升 6 m，反向遠景退 32 m、升 29 m。

| 星球 | seed／地貌序號 | 同鏡位對照 | 天氣矩陣 |
|---|---|---|---|
| 疾風星 | 3／#4 | [實景](gale.jpg) | [春](gale-Spring.png)、[夏](gale-Summer.png)、[秋](gale-Autumn.png)、[冬](gale-Winter.png) |
| 熔岩星 | 4／#4 | [實景](lava.jpg) | [無季節](lava-fixed.png) |
| 鋼鐵星 | 3／#2 | [實景](metal.jpg) | [無季節](metal-fixed.png) |
| 晶礦星 | 3／#4 | [實景](mineral.jpg) | [春](mineral-Spring.png)、[夏](mineral-Summer.png)、[秋](mineral-Autumn.png)、[冬](mineral-Winter.png) |
| 海洋星 | 3／#2 | [實景](ocean.jpg) | [春](ocean-Spring.png)、[夏](ocean-Summer.png)、[秋](ocean-Autumn.png)、[冬](ocean-Winter.png) |
| 日耀星 | 4／#4 | [實景](radiant.jpg) | [春](radiant-Spring.png)、[夏](radiant-Summer.png)、[秋](radiant-Autumn.png)、[冬](radiant-Winter.png) |
| 風暴星 | 3／#4 | [實景](storm.jpg) | [春](storm-Spring.png)、[夏](storm-Summer.png)、[秋](storm-Autumn.png)、[冬](storm-Winter.png) |
| 晨昏星 | 2／#1 | [實景](twilight.jpg) | [春](twilight-Spring.png)、[夏](twilight-Summer.png)、[秋](twilight-Autumn.png)、[冬](twilight-Winter.png) |
| 翠綠星 | 3／#4 | [實景](verdant.jpg) | [春](verdant-Spring.png)、[夏](verdant-Summer.png)、[秋](verdant-Autumn.png)、[冬](verdant-Winter.png) |

## 如何讀矩陣

每列 16 格，從左上逐列讀取。前 16 列為雲、霧、風、雨、雪、沙、雷、熱的 256 組開關輸入。格號由 0 起算，上述順序對應位元 0～7。晶礦星與熔岩星各追加 16 列，分別開啟晶塵和火山灰。30 個場景共 8,960 組。雲量會限制雨雪，不同輸入可能得到相同有效天氣。

末段按相同順序每項一列，另含適用異象。由左至右輸入 0、500、749、750、751、800、825、849、850、851、875、900、925、950、975、1000，雨雪列固定厚雲。這 3,920 格涵蓋效果生效和主導天氣切換的門檻附近。

矩陣以正午為起點，每格 112 × 63，積水、積雪、積沙、積灰取有效強度的三分之一。逐格核對天氣與材質參數。快速切換不等待粒子消散，連續多維強度採抽樣。強霧、暴雪和沙暴會遮住遠崖。海洋星及鋼鐵星的遠景可見白色弧線，切換前後都存在。

## 遊戲內累積與消退

透過遊戲內天氣控制啟動降水、沙暴或火山灰，推進 150 秒，停止後再推進 90 秒。兩次各等待 5 秒讓粒子更新。地面覆蓋由遊戲逐秒積分，日照隨時間變動。

| 星球 | 地面覆蓋 | 作用中 | 停止後 |
|---|---|---:|---:|
| 晶礦 | 積水 | 17.2% | 0.4% |
| 晶礦 | 積沙 | 17.6% | 3.6% |
| 晶礦 | 積雪 | 38.0% | 17.6% |
| 熔岩 | 積灰 | 59.6% | 38.8% |

![依表格順序，左為作用中，右為停止後](deposits.jpg)

## 重現

Unity 6000.3.28f1，R = 640 m。設定 `COSMIMERA_CAPTURE=slate-all`，以圖形模式執行 PlayMode 的 [LandformCaptureTests](../../../Assets/_Project/Bootstrap/Tests/PlayMode/LandformCaptureTests.cs)。原圖輸出至 `Logs/slate-<星球 ID>-<季節或 fixed>-*.png`。
