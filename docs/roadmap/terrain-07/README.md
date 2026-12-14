# 07 晶礦星花崗岩圓丘

Unity 6000.3.28f1，`mineral_planet`，seed 7，R = 640 m，`granite_domes#5`，原生冬季。設定 `COSMIMERA_CAPTURE=granite_domes`，以圖形模式跑 PlayMode 的 `LandformCaptureTests`，可在 `Logs/granite_domes-granite_domes-*.png` 重現。

| 晴天正午，同幀切換 | 原材質 | 花崗岩 |
|---|---|---|
| 近景（退 8 m、升 6 m） | ![原地表](before.png) | ![長石與片狀剝落](Day.png) |
| 遠景（退 32 m、升 29 m） | ![原圓丘](vista-before.png) | ![冷灰岩壁與暖色丘頂](vista.png) |

沿球面海拔彎曲的剝落紋帶有一暗一亮的斷邊，遠處淡出細紋。雨水壓深裂縫，晶塵提亮岩緣。低窪處優先留沙、留雪。另見[日出](Dawn.png)、[黃昏](Dusk.png)、[午夜](Night.png)。

沿用 [05 的測法](../terrain-art.md#canyon-05)。每季 512 組輸入涵蓋雲、霧、風、雨、雪、沙、雷、熱及晶塵的開關組合。遊戲規則會合併部分結果。每季另拍 14 張 1280 × 720 實景，以下選錄。

| 季節 | 天氣矩陣 | 1280 × 720 抽查 |
|---|---|---|
| 春 | [矩陣](Spring-matrix.png) | [晴](Spring-clear.png)、[雨](Spring-rain.png)、[雨停](Spring-wet.png)、[霧](Spring-fog.png) |
| 夏 | [矩陣](Summer-matrix.png) | [熱浪](Summer-heat.png)、[雷](Summer-thunder.png)、[晶塵](Summer-crystal.png) |
| 秋 | [矩陣](Autumn-matrix.png) | [強風](Autumn-gale.png)、[揚沙](Autumn-drift.png)、[沙暴](Autumn-sand.png)、[風停積沙](Autumn-settled.png) |
| 冬 | [矩陣](Winter-matrix.png) | [陰](Winter-cloud.png)、[積雪](Winter-snow.png)、[退雪](Winter-thaw.png) |

強雪和沙暴的亮霧會遮住坡面，晶塵下局部反光偏白，坡腳仍可見鋸齒狀分界。矩陣只切換地表色票，未等待粒子穩定，也未窮舉連續強度、自然累積、植被換季或其他星球。
