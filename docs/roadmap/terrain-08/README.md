# 08 晶礦星板岩斷崖

Unity 6000.3.28f1，`mineral_planet`，seed 3，R = 640 m，`slate_cliffs#4`，原生春季。設定 `COSMIMERA_CAPTURE=slate_cliffs`，以圖形模式執行 PlayMode 的 `LandformCaptureTests`。原圖輸出至 `Logs/slate_cliffs-slate_cliffs-*.png`。

| 晴天正午，同幀切換 | 原材質 | 板岩 |
|---|---|---|
| 近景（退 8 m、升 6 m） | ![原坡面](before.png) | ![鏽色緩坡與青灰崖壁](Day.png) |
| 遠景（退 32 m、升 29 m） | ![原斷崖](vista-before.png) | ![斷崖層次](vista.png) |

岩層沿單面山的緩坡方向抬升。近處用窄亮邊勾出劈理，雨後裂隙加深，晶塵在斷邊反光。遠處淡出細紋，保留冷色崖壁與暖色坡頂。另見[日出](Dawn.png)、[黃昏](Dusk.png)、[午夜](Night.png)。

每季 512 格，從左上逐列排列，每列 16 格。從 0 起算的格號以位元 0～8 表示雲、霧、風、雨、雪、沙、雷、熱、晶塵，各取 0 或 1000。遊戲規則會合併部分結果。積水、積雪、積沙各取有效強度的三分之一。

| 地表色票 | 天氣矩陣 | 每季另拍 14 張 1280 × 720 實景，以下選錄 |
|---|---|---|
| 春 | [矩陣](Spring-matrix.png) | [晴](Spring-clear.png)、[雨](Spring-rain.png)、[雨停](Spring-wet.png)、[霧](Spring-fog.png) |
| 夏 | [矩陣](Summer-matrix.png) | [熱浪](Summer-heat.png)、[雷](Summer-thunder.png)、[晶塵](Summer-crystal.png) |
| 秋 | [矩陣](Autumn-matrix.png) | [強風](Autumn-gale.png)、[揚沙](Autumn-drift.png)、[沙暴](Autumn-sand.png)、[風停積沙](Autumn-settled.png) |
| 冬 | [矩陣](Winter-matrix.png) | [陰](Winter-cloud.png)、[積雪](Winter-snow.png)、[退雪](Winter-thaw.png) |

強雪與沙暴時，亮霧會遮住遠崖。矩陣只替換地表季節色票，未等待粒子穩定。未窮舉連續強度、自然累積過程、植被換季或其他星球。
