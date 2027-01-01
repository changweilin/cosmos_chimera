# 第 85 輪岩階與山脈 Player GPU 測試

Win64 Mono Release，RTX 3060，驅動 32.0.16.1088，D3D11，Desktop60，1920 × 1080 視窗，VSync 關閉。兩版使用相同的測量程式。每個機位各啟動一次 Player，地形就緒且至少暖機 180 幀後收集 600 筆。下表為整個畫面的 GPU 時間，單位為 ms。

| 機位 | 生成版本 | 中位數 | P95 | P99 | 最大 | 超過 16.67 ms |
|---|---|---:|---:|---:|---:|---:|
| 晨昏星岩階，seed 2 | v4 | 3.643 | 4.070 | 4.334 | 4.679 | 0 |
| 晨昏星岩階，seed 2 | v5 | 3.679 | 4.101 | 4.473 | 5.254 | 0 |
| 風暴星山脈，seed 1 | v4 | 3.959 | 4.680 | 4.846 | 5.339 | 0 |
| 風暴星山脈，seed 1 | v5 | 4.064 | 4.462 | 4.627 | 5.010 | 0 |

兩個機位的中位數略升，遠景 P95 下降。單次短測包含風、粒子與場景其他物件的波動，無法分離個別材質成本或代表移動串流、戰鬥與 Steam Deck 表現。

## 重現

1. 以 Unity 6000.3.28f1 的 `-batchmode -nographics -projectPath . -executeMethod Cosmimera.Bootstrap.Demo.VegetationPlayerProbe.Build -quit` 建立 `Builds/V41/Probe.exe`。
2. 設定 `COSMI_CYCLES=5`，分別用 `COSMI_BEDROCK=Shelf` 與 `COSMI_BEDROCK=Range` 在獨立工作目錄啟動前景 Player，參數為 `-force-d3d11 -screen-fullscreen 0 -screen-width 1920 -screen-height 1080 -logFile player.log`。不啟用其他測試路線。
3. 讀取 `FrameTimingManager` 的 `gpuFrameTime`，只採正值且幀起始時間戳嚴格遞增的樣本。P95、P99 取排序後第 570 與 594 筆。測量後確認鏡頭位移不超過 1 cm、場景仍在執行、相機啟用且目標可見。截圖在採樣後另行渲染。

本機原始資料位於 `Logs/rock85/{baseline,final}/{Shelf,Range}/`。視覺對照見 [VP-TERRAIN-85](../../open-questions.html#VP-TERRAIN-85)。
