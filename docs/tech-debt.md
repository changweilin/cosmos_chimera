# 技術債（D0 期間延後的審查項目）

延後處理的 med／low 審查與工程項目；每列：模組／來源 · ID · 嚴重度 · 內容。

| 來源 | ID | 嚴重度 | 內容 |
|---|---|---|---|
| 山壁截圖（CliffCaptureTests.cs） | P1-18-M1 | closed (2026-12-23) | 已於 `f346a703` 補首幀渲染預熱、`AssertTerrainVisible` 與近圈碰撞同步；2026-12-23 實跑 PlayMode `CliffCaptureTests.Twilight_orbit_stays_above_rendered_cliff_during_LOD_changes` 通過（`Logs/step2-playmode.xml`、`Logs/step3-leak-verify.xml`）。 |
| 植被 V06（GrassField.cs） | V06-M1 | closed (2026-12-21, V35) | 已於 `GrassField.BuildCell()` 開頭補齊 `CoverCount = 0; TwigCount = 0; MossCount = 0;`，並由 `VegetationV35LongRunTests.V35_cross_face_poles_orbit_teleport_and_recycled_cells` 回歸驗證水下早退回收格零殘留。 |
| 植被 V06（GrassField.cs / SceneryTests.cs） | V06-L1～L3 | closed (2026-12-23) | (L1) `GrassField.BuildCell()` 已改用格中心弦向量建雙對偶基；(L2) `SceneryTests.Grass_footprints_follow_slope_across_axis_swap_seam_and_tri_corner` 補測 `PosX↔PosY` 軸互換縫、120° 三面角點斜坡及 `NaN`／`-Radius` 退化高度；(L3) 於 `ToWorld` 前檢查有限性與 `(-Radius, MaxSupportedRadius]` 範圍，並於 `denom`（`!isfinite \|\| abs <= 1e-6f`）及 `Ground()`（`!isfinite(altitude) \|\| !all(isfinite(slope))`）補齊防護。驗證：`Logs/v06-scenery.xml`（25/25 通過，0 leaks）。 |
| 植被 V10／V17／V34 | V10-M1 | med | 已移除 `ProjectSettings/QualitySettings.asset` 與 `ProjectBaseline.cs` 中 `SteamDeck` 品質的 `Standalone` 排除項，並於 `PerfProbeTests` 未鎖幀（`targetFrameRate = -1`）重測（`Logs/V34/post-v27-32/v34-tiers.md`）。`flower_meadow` 1080p 隔離結果：`PC` 4× MSAA med `7.53 ms`／p95 `15.78 ms`／batches `1274`／SetPass `82` vs `SteamDeck` 1× MSAA med `6.59 ms`／p95 `13.87 ms`／batches `1132`／SetPass `68`（-0.94 ms med／-1.91 ms p95／-142 batches／-14 SetPass）。仍待 Steam Deck 800p 實機驗證。 |
| 植被 PlayMode | V01–V04-M1 | closed (2026-12-23) | 根因為 `RunSession.Tunnel.cs`、`RunSession.SingularityDome.cs`、`RunSession.StoryStrongholds.cs` 未以 `DestroyImmediate` 銷毀 `InteriorRoot` 且未呼叫 `PlanetWalls.Dispose()`（每個 `PlanetWalls` 配置 4 筆 `Allocator.Persistent` `NativeArray`）。補齊後重跑 PlayMode `Logs/step3-leak-verify.log`（2/2 通過）及 12+ 場次 `Logs/V34/20261223-200958/run.log` 均 **0 筆** `Leak Detected`，關閉摘要已無 `NativeArray` 殘留。 |
| `RunSession.Checkpoint.cs` / `PlayerCameraRig.cs` | V35-CP-1 | closed (2026-12-23) | 已於 `PlayerCameraRig.cs` 新增 `ResetOrbit()`（附契約檢查）並於 `RunSession.Checkpoint.cs`、`RunSession.Journal.cs`、`RunSession.Revive.cs` 遠距 `Teleport` 後呼叫。補齊 `PlayerCameraRigTests`（`320m`/`640m` 對跖點重設與未初始化例外）並改 `VegetationV35LongRunTests` 為 180° 對跖點讀檔，EditMode 3279/3279、PlayMode 10/10 通過（`Logs/step2-editmode.xml`、`Logs/step2-playmode.xml`）。 |
| `docs/decisions/ADR-0007-generation-reproducibility.md` | Q-T12-R1 | med | 聚落選址（地塊遷移、工廠、`FindFlatAnchor`、大廳星球）依浮點坡度門檻，跨後端可能翻轉（Q-T12 定案 D：ADR 例外）；P6 握手比對 `SettlementPlanner.Hash`，不一致時改用主機下發的版面 |
| `P0-07a` | P0-07a-G3 | low | `DungeonPlannerTests` 洪水測試以 `gateBoundSq` 跳過 `locksClosed` 查詢、耦合 `WallView` 單一門栓實作 |
| `P3-21 / P3-27` | P3-21-O2～O4／P3-27-O1 | low | 訓練家／生成點／區域牆不避作物田；煙草／樟樹田收成列只回 NoPool；收成紀錄只存本機（P6）；額外原礦依收成順序挑 |
| `P3-14 / P3-15` | P3-14-O4／O5 | low | 相鄰聚落圍牆可能相交（1／532）；`LayoutClearanceTests` 未測牆段邊界，`SettlementApronM` 4.5 與 `WallClearM` 4 兩常數未連動 |
| `P3-12 / P3-04b` | P3-12-O2／P3-04b-O3 | low | 隱蔽用的玩家速度取自表現層物理、天氣覆寫與冷卻只存本機；P6 須由權威端提供並同步 |
| `P1-15` | P1-15-O1／O2 | low | 遠景淡入用 3D 距離，大高差處與近景真物件疊畫；天氣縮短視野時霧中 tile 仍照常繪製（量 Steam Deck 幀率時一併看） |
| `Capture / WorldGen` | CE-O6 | low | `RunPlanner`／`SettlementPlanner` 以半徑反推尺寸（應用 `BossDraw.SizeFor`，下次升版時改） |
| `D0-U1 / Capture` | D0-U1-O1～O3／CE-O1～O2 | low | `LobbySave.FromJson` 契約未列 v6–v8 拒絕條件；翻滾冷卻用浮點倍率（P6 改 permille）；同名副手被動技靜默不生效；逃跑動畫不隨手冊暫停；`VisualVessel` 尚無讀取端、轉換後孵化承襲哪個類別未定 |
| `Combat/Runtime/Model/Encounter.cs` | D0-E3 | low | steering 為直線大圓移動，無障礙迴避：野生遇海只停在岸邊，不繞行海灣（2026-11-11 已接 move_speed 效果、野生只在陸地） |
| `Combat/Runtime/Model/Encounter.cs` | D0-W2 | low | 推開在每 tick 全部移動與施招之後執行：本 tick 主動技用的是推開前位置（偏差 ≤ 一個身體寬）；推開不看地形起伏（海面已擋野生，玩家宙獸仍可被推入水面）；人群每 tick 只掃 2 輪，重疊靠後續 tick 收斂 |
| `Bootstrap/Demo/RunSession.cs` | D0-W2 | low | 角色被推開是直接改 Rigidbody／transform 位置（瞬移），不經物理；夥伴 Follow 貼身時角色可能被持續推擠，待人工試玩確認手感 |
| `Bootstrap/Demo/RunSession.cs` | D0-W3 | low | 互動選單為 IMGUI，開啟時停用角色移動輸入但戰鬥時間照走；目標遊蕩超過 2× 互動距離即自動關閉 |
| `Bootstrap/Demo/DemoGame.cs` | D0-B2 | low | BOSS 等級仍由固定 d=1 決定，不隨階段變化（小行星已於 2026-11-11 改以 R=320 遊玩，Q-D1） |
| `Data/balance.json#capture` | D0-B1 | closed (2026-12-14, SM-19) | 已定案為 `model_version=2` 整數千分比收服曲線（含血量比例、十屬性異常狀態加成、階級／星級／精英／神獸修正、器皿倍率與 BOSS 戰中不可收／擊倒蛋 100% 規則），驗證工具見 `tools/balance/capture_curve.py` |
| `Bootstrap/Demo/DemoGame.cs` | D0-U1 | med | 探索及大廳／選星／結算已支援手把；尚無遊戲內重綁，仍需實體手把與 Steam Deck／Proton 實機驗收（P7-07） |
| `Bootstrap/Demo/PlanetLook.cs` | D0-V1 | low | 生物群系地表配色仍由 shader 依高度/坡度/緯度決定；完整生物群系規則仍待 P3-04（散佈已由 `ScatterPlanner`／`ScatterBiomes` 實作，P3-09 完成） |
| `Bootstrap/Demo/RunSession.cs` | D0-X3 | low | 星球難度 d 尚無資料欄（planet-type schema），D0 固定 d=1（BOSS LV5、普通野生 LV1）；等級公式已實作 |
| `docs/decisions/ADR-0007-generation-reproducibility.md` | Q-T6-R1 | med | 生成點選陸地（`IsSea(direction)`）與 Scatter 讀浮點方向，格界附近跨後端可能翻轉；P6 握手比對 `planDiscrete` 偵測，不一致時改以主機計畫下發 |
| `Q-D1` | Q-D1-R2 | low | 領地／脫戰以 3D 弦長量測（含高度差），非球面弧長；R=320、40 m 短 26 mm。若要精確弧距門檻須先定量測語意 |
| `Q-D1` | Q-D1-R5 | low | `RunPlanner` 最近陸地掃描成本 O(落海 Scatter 數 × 1.3e5 次 isLand)：陸地稀少時整份計畫可達數百萬次呼叫（實測 R1280 極小陸地 5.4e6 次／88–295 ms，結構上界 5e7）；Demo 遮罩海面有限、未量測原生 TemplateView，尚無生成時間預算 |
| `P1-16` | P1-16-A1～A3 | low | 外部 Forge 資產待續修：(1) `flora_rocks` Batch 2（`proc05`）內嵌暗藍／近黑貼圖與 Batch 1 柔和粉彩風格落差；(2) `_lod1.glb` 與 LOD0 配色／輪廓落差大（目前實機僅查詢 `lodLevel=0`）；(3) `gear_hands_gauntlet_pair.glb` 為未拆分左右手單一剛體，`PaperdollPreview` 暫以程序化雙手套回退，待 Forge 拆為獨立左右手節點 |
| `P5-12 / P5-13` | P5-12-A1～A2 | low | 外部 Forge 資產待續修：(1) `Assets/_Project/Art/VFX/Moves/` 尚有 7 招非反派 `SYNC-03` VFX FBX 缺 `NodeAttribute`（Unity 匯入 0 MeshRenderer），待比照 P2-23／P5-12 經 Blender 5.2 重匯並更新 Drive `01b_vfx` 匯出器；(2) 5 條四足／肢端宙獸線（含 `line_earth_yoke_steed`、`line_shadow_event_horizon_hyena`、`line_wind_chorus_sheep`、`line_metal_anvil_rhino` 及 1 條 `Right/LeftHand` 線）輸出 `Socket_Right/Left{Hoof,Paw,Foot,Hand}` 而非 `Socket_Weapon_R/L`，目前已於 `GlbCreatureViewFactory.IndexSockets` 建立執行期別名 |
| `P7-09 / SM-02..13` | P7-09-VFX-1 | low | 全目錄 `.asset` 匯入（324 宙獸／340 招式／207 特性）已達成 100% 宙獸 GLB 覆蓋；尚有 32 招已引用招式（`p5_10_trial_boss_v2` 30 招試煉 BOSS 專屬技＋`p5_12_blackhole_missing` 2 招 `earth_tunnel_collapse`/`wind_razor_broadcast`）待 Forge 交付 VFX FBX，暫列於 `AssetStreamingAndProvisionalGateTests.PendingForgeVfxMoves` 白名單；另有 3 份無下游引用且缺美術的檔案（`p5_03_wave1_creatures.json` 8 線／32 隻、`p5_05_cuisine_moves_draft.json` 30 招、`p5_05_moves_batch_07_draft.json` 30 招）由 `tools/demo-data/stage_catalog.py#PENDING_ART_FILES` 暫排除，待美術到位後解除 |
| `PlayMode full sweep` | PM-STALE-24 | closed (2026-12-20) | 已修復全數 24 筆失敗並重跑無頭全量 PlayMode（239 passed / 0 failed / 43 skipped，827.9 s）：`AssetStreamingRuntime` 補 `GraphicsDeviceType.Null` 無頭預熱防護（附 `FENCE`）；`SceneryMeshes.MeshData`／`DungeonView`／`FarScenery`／`SettlementView` 補 `#if UNITY_EDITOR \|\| UNITY_INCLUDE_TESTS` 讀回測試接縫；更新 `CreatureViewsTests` (5)、`GlbCreatureAndMoveVfxTests` (1)、`DemoMenuPlayTests` (1，54＋60＝114)、`SettlementViewTests` (4，含 PA-23 路緣抬升範圍)、`RunSessionProgressionTests` (10，季節解析／聚落閃避預篩／P2-24 補位步驟／晴天無遮蔽草叢／線性色票誤差) |
