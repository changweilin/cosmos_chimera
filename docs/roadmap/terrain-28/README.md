# 28 礦坑／洞穴

## 入口與隊伍

晶礦星春季，種子 11，無異象。左為原版，右為新版。上排看火盆下的赭色礦砂與青綠礦脈，下排看牆腳琥珀晶簇與隊伍輪廓。白色膠囊是測試角色。

![兩組同鏡位對照](compare.jpg)

## 四季與異象

由上至下為晶礦星春、夏、秋、冬與鋼鐵星固定氣候（種子 12）。由左至右為無異象、輻射塵 50%、100%、晶塵 50%、100%。輻射塵在礦砂和裂隙留下黃綠色，晶塵使外露晶面泛起冰藍光。鋼鐵星只有第一欄是自然條件，其餘四欄為強制注入。

![近景](climate.jpg)

![隊伍視角](climate-wide.jpg)

## 驗證

依[室內規則](../../design/weather.md)，洞穴無基礎八維天氣與地面累積。晶礦星的輻射塵不限時段，晶塵限白天。天氣解析器每次只選一種異象。

Unity 6000.3.28f1 圖形模式設定 `COSMIMERA_CAPTURE=cave`，執行 PlayMode [RunSessionTrialTests.Cave_interior_across_seasons](../../../Assets/_Project/Bootstrap/Tests/PlayMode/RunSessionTrialTests.cs)。五場各對兩種異象逐一注入 0 至 1000‰ 整數輸入，核對兩個材質參數。在 0、850、875、1000‰ 拍攝兩種鏡位，另驗[離場地表](exit.jpg)與礦脈停用。未測自然發生頻率、所有種子或 GPU 幀時間。
