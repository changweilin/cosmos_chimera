# 技術債（未結案與待必審項目）

僅保留未結案與待必審（`🟨`）的工程與審查項目；已結案紀錄請查 `git log -- docs/tech-debt.md`。
每列：來源 · ID · 嚴重度 · 內容。

| 來源 | ID | 嚴重度 | 內容 |
|---|---|---|---|
| [草坡與暴風](open-questions.html#VP-TERRAIN-64) | T64-MEADOW-1 | low | RTX 3060、1080p 視窗模式花地三趟 GPU 中位數由 4.64 降至 4.16 ms，但 p95 由 7.19 升至 8.09 ms。以同路線比對 present 與 GPU 時序，確認較慢幀是否與桌面合成有關。 |
| 植被 V10／V17／V34 | V10-M1 | med | 已移除 `ProjectSettings/QualitySettings.asset` 與 `ProjectBaseline.cs` 中 `SteamDeck` 品質的 `Standalone` 排除項；`flower_meadow` 1080p 隔離結果 `SteamDeck` 1× MSAA med `6.59 ms`／p95 `13.87 ms`。仍待 Steam Deck 800p 實機驗證。 |
| `docs/decisions/ADR-0007-generation-reproducibility.md` | Q-T12-R1 | med | 聚落選址（地塊遷移、工廠、`FindFlatAnchor`、大廳星球）依浮點坡度門檻，跨後端可能翻轉（Q-T12 定案 D：ADR 例外）；P6 握手比對 `SettlementPlanner.Hash`，不一致時改用主機下發的版面 |
| `P0-07a` | P0-07a-G3 | low | `DungeonPlannerTests` 洪水測試以 `gateBoundSq` 跳過 `locksClosed` 查詢、耦合 `WallView` 單一門栓實作 |
| `P3-21 / P3-27` | P3-21-O2～O4／P3-27-O1 | low | 訓練家／生成點／區域牆不避作物田；煙草／樟樹田收成列只回 NoPool；收成紀錄只存本機（P6）；額外原礦依收成順序挑 |
| `P3-14 / P3-15` | P3-14-O4／O5 | low | 相鄰聚落圍牆可能相交（1／532）；`LayoutClearanceTests` 未測牆段邊界，`SettlementApronM` 4.5 與 `WallClearM` 4 兩常數未連動 |
| `P3-12 / P3-04b` | P3-12-O2／P3-04b-O3 | low | 隱蔽用的玩家速度取自表現層物理、天氣覆寫與冷卻只存本機；P6 須由權威端提供並同步 |
| `P1-15` | P1-15-O1／O2 | low | 遠景淡入用 3D 距離，大高差處與近景真物件疊畫；天氣縮短視野時霧中 tile 仍照常繪製（量 Steam Deck 幀率時一併看） |
| `Capture / WorldGen` | CE-O6 | low | `RunPlanner`／`SettlementPlanner` 以半徑反推尺寸（應用 `BossDraw.SizeFor`，下次升版時改） |
| `D0-U1 / Capture` | D0-U1-O1～O3／CE-O1～O2 | low | `LobbySave.FromJson` 契約未列 v6–v8 拒絕條件；翻滾冷卻用浮點倍率（P6 改 permille）；同名副手被動技靜默不生效；逃跑動畫不隨手冊暫停；`VisualVessel` 尚無讀取端、轉換後孵化承襲哪個類別未定 |
| `Combat/Runtime/Model/Encounter.cs` | D0-E3 | low | 局部探測可繞過短岸線與林木，深凹海灣或封閉障礙仍可能卡位，無全域尋路保證。 |
| `Combat/Runtime/Model/Encounter.cs` | D0-W2 | low | 推開在每 tick 全部移動與施招之後執行：本 tick 主動技用的是推開前位置（偏差 ≤ 一個身體寬）；推開不看地形起伏（海面已擋野生，玩家宙獸仍可被推入水面）；人群每 tick 只掃 2 輪，重疊靠後續 tick 收斂 |
| `Bootstrap/Demo/RunSession.cs` | D0-W2 | low | 野生碰撞仍由 RunSession 直接套用 Rigidbody／transform 位移，不經物理。己方夥伴單向讓位若受阻，可能暫時重疊。 |
| `Bootstrap/Demo/RunSession.cs` | D0-W3 | low | `GD-03` 已將互動選單與世界覆蓋層（血條、鎖定、氧氣、浮動數字、紅暈／眩光）全數遷入 UITK（移除 `RunSession.OnGUI()`）；互動選單開啟時停用角色移動輸入但戰鬥時間照走，目標遊蕩超過 2× 互動距離即自動關閉 |
| `Bootstrap/Demo/DemoGame.cs` | D0-B2 | low | BOSS 等級仍由固定 d=1 決定，不隨階段變化 |
| `Bootstrap/Demo/DemoGame.cs` | D0-U1 | med | 探索及大廳／選星／結算已支援手把；尚無遊戲內重綁，仍需實體手把與 Steam Deck／Proton 實機驗收（P7-07） |
| `Bootstrap/Demo/RunSession.cs` | D0-X3 | low | 星球難度 d 尚無資料欄（planet-type schema），D0 固定 d=1（BOSS LV5、普通野生 LV1）；等級公式已實作 |
| `docs/decisions/ADR-0007-generation-reproducibility.md` | Q-T6-R1 | med | 生成點選陸地（`IsSea(direction)`）與 Scatter 讀浮點方向，格界附近跨後端可能翻轉；P6 握手比對 `planDiscrete` 偵測，不一致時改以主機計畫下發 |
| `Q-D1` | Q-D1-R2 | low | 領地／脫戰以 3D 弦長量測（含高度差），非球面弧長；R=320、40 m 短 26 mm。若要精確弧距門檻須先定量測語意 |
| `Q-D1` | Q-D1-R5 | low | `RunPlanner` 最近陸地掃描成本 O(落海 Scatter 數 × 1.3e5 次 isLand)：R1280 極小陸地實測 5.4e6 次／88–295 ms（結構上界 5e7），尚無生成時間預算 |
| `P1-16` | P1-16-A1～A3 | med | 64 支含 2D UV 投影貼圖（`imgs > 0`）＋13 支無葉片細節整塊樹冠／灌木 GLB 已由 `AssetOverrideTableBuilder` 擋除（保留 67 支純幾何 GLB），待 Forge 重建為 `imgs == 0` 且具葉卡細節的多材質 GLB 後重新啟用；`gear_hands_gauntlet_pair.glb` 若需拆分左右手節點由 Forge 續追蹤 |
| `P5-12 / P5-13` | P5-12-A1～A2 | low | 外部 Forge 資產待續修：(1) `Assets/_Project/Art/VFX/Moves/` 尚有 7 招非反派 `SYNC-03` VFX FBX 缺 `NodeAttribute`（Unity 匯入 0 MeshRenderer）；(2) 5 條四足／肢端宙獸線輸出 `Socket_Right/Left{Hoof,Paw,Foot,Hand}` 而非 `Socket_Weapon_R/L`（已於 `GlbCreatureViewFactory.IndexSockets` 建立執行期別名） |
| `P7-09 / SM-02..13` | P7-09-VFX-1 | low | 3 份無下游引用且缺美術的檔案（`p5_03_wave1_creatures.json`、`p5_05_cuisine_moves_draft.json`、`p5_05_moves_batch_07_draft.json`）由 `tools/demo-data/stage_catalog.py#PENDING_ART_FILES` 暫排除，待美術到位後解除 |
| `Combat/Runtime/Model/Encounter.cs` (V39) | V39-STEER-1 | med (🟨 待必審) | `ScatterPlanner.IsBlockedLayer` 獨立半徑＋`CellRangeTight`、`Encounter.Steer/TrySlide` `EntersRestrictedAreaCached` 快取、`HeightSurface` 512 格乾燥高度快取已完成並通過 EditMode 114/114 與 Win64 1080p 零超時驗證；涉及決定性規則與球面查詢，留待必審後結案 |
| `Data/_incoming/p5-07-balance-tuning/` | P5-07-V4-1 | med (🟨 待必審) | v4.2 零和補丁 `p5_07_balance_tuning_patch_v4_2.json`（報告 `docs/audits/p5_07_balance_sim_report_v4_2.md`）已達 40,000 場雙 seed 平均極差 `3.34%`（基準 `11.65%`）；待人工確認最終平衡數值後合入 `Data/_catalog/` 並重匯 `Assets/_Project/Data/` |
| `Combat/Runtime/Model/Encounter.cs` / `WeatherService.cs` (V41) | V41-SIM-GC-1 | med (🟨 待必審) | 熱路徑零配置最佳化已完成（`storm_forest` `simAllocAvg` `-78.6%`、EditMode 337/337 通過；另有 1 筆無關既有 PlayMode 失敗 `VegetationV35LongRunTests.V35_cross_face_poles_orbit_teleport_and_recycled_cells`）；涉及 `Api/` 與決定性規則／球面查詢，留待必審後結案 |
| [首次輸入](roadmap/terrain-41/README.md) | V41-FIRST-INPUT-1 | low | UI Toolkit 面板首次更新與重繪共約 14.6 ms；預熱手冊按鈕焦點後熔岩星 fr=1 為 10.00–12.90 ms。待驗證其餘八星、實體鍵盤及手把（確認載入時按住確認鍵不開啟手冊）。 |
| GD-01～03 必審 | GD-01-M1～M3 | med | 整備提示（`RunSession.Journal.cs`）、強化不足／收服／情報標籤（`RunSession.DirectCombat.cs`／`RunSession.Gui.cs`）與搖籃星引導（`RunSession.CradleLandmarks.cs`／`BeginnerQuestFlow.cs`／`RunSession.Hud.cs`）尚有硬編碼繁中字串待抽入 `_copy.Ui`；`ArenaMatch` 缺 `ArenaEventKind.Graze`；`Graze+Blocked` 反傷仍以未擦傷威力計算；`CounterStance` 900/4000 ms 尚為常數；`CreateDualHpRow` 字級 `11f`；蹲下預排強化施招被拒仍清 `_plusMoveArmed`；`ShopAndRepairRules.cs:253` 金幣計算需 `long` 防溢位。 |
| GD-04～05 必審 | GD-04-M1～M2 | med | `DemoGame.Journal.DrawEvolutionWarningsInMenu` 若遇單一無效夥伴對會早退靜默全部進化預警（需對齊 `CreatureBoxView`）；`WeaknessMemory` 漏記 `Graze` 且延遲投射物／化學命中以當下 `_mainId` 推算屬性；`RunSession.Crafting.cs:348` 陷阱未傳 `_enhancedUtilities`；離線自動存檔 checkpoint 未快照 `_foodInventory`／`_craftInventory`；大廳便當「取出 1 份」直接刪除且未解析 `food_free_*` 名稱；`PotCookingRules.TryParseFreeDish` 非屬性家族回預設 `Metal` 且最長 ID 63/64 字元。 |
| GD-06～07 必審 | GD-06-L1～L3 | low | `SphericalWorldMapRenderer` 圖集查表半紋素偏移（`AtlasRes - 1` 宜改 `AtlasRes`）；`LobbySave.AddMapPin` 缺 `int.MaxValue` 溢位保護且負 `next_map_pin_id` 靜默鉗位；`WorldMapView.Dispose` 使用 `Destroy` 而非 EditMode 友善清理；`RunSession.WorldMap.cs` 追蹤圖釘雙重繪圈；`RunSession.cs:2588` 星隙掉落每 KO 配置小清單；`monte_carlo_sim.py` 尚缺 BOSS 專屬霜凍 `-40%/+40%`、`Turbulent` 遠距命中 `-15` 與 `1400` 節奏倍率說明。 |
| GD-08～10 必審 | GD-08-M1～M2 | med | `RunSession.Navigation.cs:271` `RotateTowards` 對蹠點任意軸宜改明確切平面 0.22 rad；`OnGrassUpdraftRidden` 未即刻寫 checkpoint；`Encounter.cs:5817` 繞障前瞻上限 `0.4 m`；`COOP_SNAP` 單幀只帶最後 1 筆連攜且以 `ServerTick` 去重；`NetRoomTransport.TryDecodeCoopSnapshot` 未限清單 `<= 4`／去重 `PeerId`；`CoopBattleAuthority` 丟棄 `_bossAilments.Step` DoT 且戰勝時未以 `BattleEnded` 清除救援通道，即時 `Encounter` 尚未寫入異常起手歸屬。 |
