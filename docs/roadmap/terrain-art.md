# 地形美術優化表

以超越《曠野之息》的地形美術為目標。每輪以相同種子與鏡位比較近景材質、遠景層次和不同光照下的辨識度。完成時間採台北時間（UTC+8）。

| 編號 | 完成日期時間 | 優化模型 | 地形與範圍 | 改動 | 實景比對 |
|---|---|---|---|---|---|
| 01 | 2026-12-14 17:25 | GPT-6（Codex） | 冰晶星凍土，以冰河為主景 | 雪緣冷色陰影、藍冰裂隙與單側斷續霜邊，遠處淡出細紋 | [冰河與冰斗](#ice-01) |

## <a id="ice-01"></a>01 冰晶星凍土

Unity 6000.3.28f1 · `LandformCaptureTests` · `ice_crystal_planet` · seed 1 · R = 640 m

| 鏡位 | 優化前 | 優化後 |
|---|---|---|
| 冰河近景 | ![原冰河近景](terrain-01/before-near.png) | ![冰河近景的積雪與裸冰](terrain-01/after-near.png) |
| 冰河遠景 | ![原冰河遠景](terrain-01/before-far.png) | ![霧中的冰雪分區](terrain-01/after-far.png) |
| 冰斗日照 | ![原冰斗近景](terrain-01/before-cirque.png) | ![日照下的冰裂與霜邊](terrain-01/after-cirque.png) |

冰斗亮部可辨識積雪與裸冰。冰河遠景仍受濃霧影響。截圖中央為測試台角色膠囊。

前後截圖均暫時保留城牆網格的 CPU 副本。原版 `ArchitectureMeshes.BuildWalls` 過早釋放網格，導致 `SettlementView` 讀取 UV2 與頂點失敗。截圖後已還原，原版 PlayMode 截圖流程仍受此問題阻擋。
