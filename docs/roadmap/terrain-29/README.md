# 29 沙漠

沙丘迎風面用杏金色，凹地混入星球的季節底色。近看能分辨斷續亮脊和背風暗紋，拉遠後保留大塊明暗。強風、揚沙與龍捲風會在乾燥丘面帶起流沙，濕沙則沿低窪與紋溝加深。輻射塵點亮砂粒，熔岩星保留熔縫與火山灰。沙漠停用草坪和花海，仙人掌、灌木和岩石仍由原本的散布系統決定。

![海洋星春季，修正草坪前後](turf.webp)

上圖兩次執行使用同一種子和鏡位。下圖同幀切換地表上色，左關右開，上排近景、下排遠景。全域開關也影響鄰近地貌。膠囊是測試角色。

![疾風星春季近遠景](compare.webp)

## 九星實景

季節由上到下為春、夏、秋、冬。熔岩和鋼鐵兩星沒有季節。冰晶星的六個名額由寒帶地貌和峽灣占滿，[搖籃星固定種子](../terrain-art.md#cradle-03)沒有沙漠。

- **日照**每列依序為近景關閉／開啟、反向遠景關閉／開啟、清晨、黃昏、午夜。近景後退 8 m、升高 6 m，遠景後退 32 m、升高 29 m。
- **天氣**每季兩列，第一列為雲、霧、風、雨、雪，第二列為沙、雷、熱、龍捲風、輻射塵。另見[熔岩星晴天與火山灰](ash.webp)。
- **矩陣**每列 16 格，左上角編號 0。位元由低到高依天氣圖順序，熔岩星多一位火山灰。最後 10 或 11 列依序抽測各項 16 個強度，雨雪補滿雲量。[強度與覆蓋流程](../terrain-13/README.md#天氣與覆蓋)

| 星球 | 種子／地貌序號 | 實景 | 天氣矩陣 |
|---|---|---|---|
| 疾風星 | 3／#3 | [日照](gale.webp)・[天氣](gale-weather.webp) | [春](gale-Spring.webp)・[夏](gale-Summer.webp)・[秋](gale-Autumn.webp)・[冬](gale-Winter.webp) |
| 熔岩星 | 26／#3 | [日照](lava.webp)・[天氣](lava-weather.webp) | [固定](lava-fixed.webp) |
| 鋼鐵星 | 7／#5 | [日照](metal.webp)・[天氣](metal-weather.webp) | [固定](metal-fixed.webp) |
| 晶礦星 | 1／#0 | [日照](mineral.webp)・[天氣](mineral-weather.webp) | [春](mineral-Spring.webp)・[夏](mineral-Summer.webp)・[秋](mineral-Autumn.webp)・[冬](mineral-Winter.webp) |
| 海洋星 | 18／#4 | [日照](ocean.webp)・[天氣](ocean-weather.webp) | [春](ocean-Spring.webp)・[夏](ocean-Summer.webp)・[秋](ocean-Autumn.webp)・[冬](ocean-Winter.webp) |
| 日耀星 | 26／#3 | [日照](radiant.webp)・[天氣](radiant-weather.webp) | [春](radiant-Spring.webp)・[夏](radiant-Summer.webp)・[秋](radiant-Autumn.webp)・[冬](radiant-Winter.webp) |
| 風暴星 | 53／#4 | [日照](storm.webp)・[天氣](storm-weather.webp) | [春](storm-Spring.webp)・[夏](storm-Summer.webp)・[秋](storm-Autumn.webp)・[冬](storm-Winter.webp) |
| 晨昏星 | 26／#3 | [日照](twilight.webp)・[天氣](twilight-weather.webp) | [春](twilight-Spring.webp)・[夏](twilight-Summer.webp)・[秋](twilight-Autumn.webp)・[冬](twilight-Winter.webp) |
| 翠綠星 | 1／#4 | [日照](verdant.webp)・[天氣](verdant-weather.webp) | [春](verdant-Spring.webp)・[夏](verdant-Summer.webp)・[秋](verdant-Autumn.webp)・[冬](verdant-Winter.webp) |

## 地面累積與消退

下圖左側為召喚天氣後的覆蓋量，右側為轉晴或驅散後。依序為晶礦星春季的積水、積雪、積沙與熔岩星的積灰。四組覆蓋量依序為 17.2% → 0.4%、38% → 17.6%、17.6% → 3.6%、60% → 39.2%。使用遊戲累積規則快轉時間，日照隨時間改變。

![積水、積雪、積沙、積灰](cover.webp)

## 重現與限制

Unity 6000.3.28f1 圖形模式，半徑 640 m。設定 `COSMIMERA_CAPTURE=desert-all`，清除 `COSMIMERA_CAPTURE_PLANET`，執行 PlayMode [LandformCaptureTests](../../../Assets/_Project/Bootstrap/Tests/PlayMode/LandformCaptureTests.cs)。原始 PNG 在本機 `Logs/desert-*_planet-*.png`。

共 30 個場景、31,744 組開關與 4,816 格強度取樣。矩陣用遊戲規則解析輸入，地面覆蓋取有效強度的三分之一。不同輸入可能得到相同結果，輻射塵自然出現須鄰近未來聚落。快速換天氣會保留前一格粒子，未逐格等候粒子穩定或強制生成龍捲風漏斗。未窮舉連續強度、種子與時段的所有排列，也未量測 GPU 幀時間。疾風星天空的白弧在關閉地表上色時仍可見。
