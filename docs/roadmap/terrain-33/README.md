# 33 北極神廟的日輪鑲嵌

母星北極神廟，種子 20261121，半徑 2560 公尺。春季同鏡位，左側關閉神廟專用材質，右側開啟。上排為近景，下排為隊伍視角。白色膠囊是測試角色。

![神廟入口改動前後](compare.jpg)

象牙色石板接續原有的金色壁燈。青金石色圓盤以八瓣寶石圍住日輪，兩道金邊沿房間軸線延伸，不代表出口方向。遠處淡出接縫和細金線，入口陡面則露出岩色。

## 四季與太陽閃焰

圖集從上到下為春、夏、秋、冬。由左至右為 0、850、875、1000‰ 輸入，分別對應 0%、40%、50%、100% 有效強度。光波由中央向外移動，截圖亮度也受波峰位置影響。

![四季閃焰近景](flare.jpg)

![四季閃焰隊伍視角](party.jpg)

[神廟](../../../Assets/_Project/Features/WorldGen/Api/AdvancedTerrain.cs)需要超巨星規格，目前一般星球的 [BossDraw](../../../Assets/_Project/Features/WorldGen/Runtime/Model/BossDraw.cs) 最大抽到行星級。母星由固定配置生成神廟，翠綠星型種子對應秋季。測試在相同母星上指定四季，沒有改動生成規則。

依[天氣表](../../../Assets/_Project/Features/WorldGen/Runtime/Model/WeatherTables.cs)，神廟專屬異象為白天的太陽閃焰。室內不套用戶外八維天氣或地表累積。材質讀取神廟氣候，戰鬥規則維持原狀。

## 重現

Unity 6000.3.28f1 圖形模式，設定 `COSMIMERA_CAPTURE=temple`，執行 PlayMode [RunSessionTrialTests.Temple_interior_across_seasons](../../../Assets/_Project/Bootstrap/Tests/PlayMode/RunSessionTrialTests.cs)。測試移至北極神廟，略過極點劇情，直接呼叫入室流程。每季逐一注入 0 至 1000‰，共 4,004 組，核對解析後強度與材質參數。另在關閉預覽後以區域天氣指定閃焰，離場檢查材質停用及地表光照復原。未測自然觸發頻率、完整劇情流程或 GPU 幀時間。
