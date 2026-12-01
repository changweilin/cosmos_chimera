# P0-07a（CI／PlanetWalls／ChunkQuadtree）、P7-01a（LandformSynth／SettlementPlanner v12）— Gemini 審查

2026-11-30 · Gemini · 受審 `56f0b78d`（P0-07a）、`f0a22a10`（P7-01a）。必審類別：球面數學（P0-07a）、生成重現性與 Api 契約變更（P7-01a）。未修改程式。

**結論：兩項皆 pass with debt（high 0；P0-07a med 1／low 2，P7-01a med 2／low 1）。** P7-01a 改 ✅（道路 v12 目視仍留 README 追蹤）；P0-07a 必審通過、因尚未推送跑遠端 GitHub Actions CI 而改 🟦；所有 med／low 記入 `../tech-debt.md`。

## P0-07a 球面數學與核心實作（必審通過）
- **`PlanetWalls.cs`**（`_borderNormals` 43/325/409–425、`StrengthSubset` 124–153、`IsBlocked` 162–204、`BorderDistance` 208–222、`RingStrength` 241–257、`CellWallStrength` 259–279、`Strength` 281–313、`Dispose` 445–454）：
  - `dot(dir, (sa - sk) / |sa - sk|)` 與原先 `dot(dir, sa - sk) / |sa - sk|` 在代數上等價（浮點末位差 ≤ 1–2 ulp，於 R = 1280 m 僅約 0.1 mm，遠小於 ADR-0007 的 3 mm 幾何容差），且 `len > 0f` 防護避免零向量產生 NaN。
  - `IsBlocked`（`RingStrength >= BlockStrength`、`wall < BlockStrength`、`d2 <= innerSq`）與 `Strength`／`StrengthSubset`（`d2 <= innerSq`）之提前結束條件精確無誤：`innerSq = inner > 0f ? inner * inner : -1f` 可避免在 `growRad >= _corridorInnerRad` 時誤觸發提前結束，且因 `smoothstep ∈ [0, 1]` 與 `ring >= 0`，`max(0, ring) == ring`。
  - `_borderNormals` 與 `_sites` 同步配置／釋放，並沿用 `[NativeDisableContainerSafetyRestriction]` 維持 Burst 相容性。
- **`ChunkQuadtree.cs`**（`_splitThresholds` 27/60–64/249、`Update` 133–138、`Refine` 228–244、`DistanceToNode` 260–276）：
  - `_splitThresholds` 與每次呼叫計算逐位元相同（`_config`／`_settings` 皆唯讀）。
  - 在覆蓋且不重疊不變量下，`ancestorWasLeaf` 搭配 `!ancestorWasLeaf && !isLeafNow` 與原 `IsCurrentlySplit` 邏輯完全等價（包含首次 `_leaves.Count == 0` 時傳入 `empty = true`）。
  - `DistanceToNode` 改為 `sqrt(max_i distancesq(dirMid, corner_i)) * r`：因 `r > 0` 且平方根單調遞增，結果等價；`maxSq ∈ [0, 4]` 無溢位或下溢風險，`camLocal` 提出迴圈外亦相同。
- **CI `-releaseCodeOptimization`**（`.github/workflows/ci.yml:194`）：`Contract.Requires`／`Contract.Ensures` 使用 `[Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]`（`Contract.cs:25,42`），EditMode 下恆定定義 `UNITY_EDITOR`，不會被剝除。

## P7-01a 重現性、平行安全與契約（必審通過）
- **`LandformSynth.GenerateAll`**（`LandformSynth.cs:86–100`）：純整數合成，靜態查表（`Cos16`／`Sin16`／`KindIds`）皆唯讀無共享可變狀態；各執行緒以獨立 `Pcg32(seed, 0x4C460000UL + (ulong)i)` 寫入互斥索引 `result[i]`，與循序 `Generate` 逐位元一致，無需升版；前置條件於 `Parallel.For` 前驗證，違規直接拋出 `ContractException`。`TemplatePlanner.Build` 與 `LobbyPlanetPlanner.BuildTemplates` 皆保留原有 `rng` 抽樣順序、`kinds` 與 `placements`。
- **`SettlementPlanner` v12**（`SettlementPlanner.cs:506–590`，`FollowTerrain`）：
  - Catmull-Rom 多項式（`c1`、`c2`、`c3`）與精確導數 `0.5f * (c1 + f * (2f * c2 + f * 3f * c3)) / RelaxNodeM` 在節點交界處維持 C¹ 連續（於 `f = 0` 與 `f = 1` 皆對齊中央差分斜率），符合 ADR-0007 §補充（2026-11-21）連續幾何不引入離散跳變之要求。
  - 格點邊界：`|x[i]| <= maxShift`，`halfNodes = ceil(maxShift / 1.5) + 3` 保證 `[k0 - 1, k0 + 2]` 嚴格落在 `[-halfNodes, +halfNodes]` 內且兩端至少各有 1 格餘裕。
  - 各頂點寫入互斥記憶體（`h[i]`、`slope[i]`、`lattice`／`filled` 的第 `i` 列），`bool[]` 依 ECMA-335 具位元組粒度無撕裂風險，步驟間經 `Parallel.For` 完整屏障同步並由主執行緒執行 Jacobi 更新，結果與執行緒數無關且逐位元可重現。
  - 盤點所有傳入非 null `groundAltitude` 之呼叫端（`RunSession.cs:882–885` 的 `PlanetTemplates.Sample`／`PlanetHeight.Sample`、`LobbyPlanetPlannerTests`、`PopulacePlannerTests`、`SettlementPlannerTests`）：皆為無副作用且對唯讀 `NativeArray`／struct 平行安全，符合更新後的前置契約。
- **技術債 `P3-21-O1` 已消除**：`RingRadiusM` 自 `SettlementPlanner.Walls.cs:138–151` 與 `SettlementPlanner.Crops.cs:122–123` 抽出共用，數值逐位元相同。

## 發現

### P0-07a-G1（med）Save Library cache 缺少前置成功守衛與容錯
- **位置**：`.github/workflows/ci.yml:195–200`
- **問題**：`if: ${{ !cancelled() && steps.library-cache.outputs.cache-hit != 'true' }}` 僅檢查 `!cancelled()`，若前置 `checkout`、`Read Unity version` 或 `Restore Library cache` 失敗，仍會執行 save 并產生「key 為空／找不到 `Library`」的次生錯誤；且 `actions/cache/save@v4` 為一般 step（非警告性 post-action），GitHub Cache API 暫時異常時會使已通過的 `editmode-tests` 整 job 轉紅並擋下 `ci-required`。
- **建議**：補上 `steps.library-cache.outcome == 'success'` 與 `continue-on-error: true`。

### P0-07a-G2（low）DungeonPlannerTests 浮點熱迴圈斷言改寫漏攔 NaN
- **位置**：`Assets/_Project/Features/WorldGen/Tests/EditMode/DungeonPlannerTests.cs:157,180,185,190,210,404,416`
- **問題**：將 `Assert.That(x, Is.LessThan(y))`／`Is.GreaterThan(y)`／`Within` 改寫為 `if (x >= y) Assert.Fail(...)` 等反向比較，當數值為 `NaN` 時條件為 `false` 而靜默放行。
- **建議**：改為否定正向比較（例如 `if (!(x < y))`、`if (!(x > y))`）。

### P0-07a-G3（low）洪水測試耦合 WallView 內部鎖實作
- **位置**：`Assets/_Project/Features/WorldGen/Tests/EditMode/DungeonPlannerTests.cs:436,452`
- **問題**：`gateBoundSq` 假設 `locksClosed == true` 僅在 `ArenaRadiusM`（36 m ≥ `ArenaGateOuterM` 13 m）範圍內與開放狀態有別；目前成立，但未來若 `WallView` 新增第二道鎖或調整鎖範圍，測試會漏抓回歸。

### P7-01a-G1（med）LobbyPlanetPlanner.GeneratorVersion 未隨道路 v12 遞增
- **位置**：`Assets/_Project/Features/WorldGen/Runtime/Model/LobbyPlanetPlanner.cs:25,273,289`
- **問題**：`BuildLayout` 呼叫 `SettlementPlanner.Road(..., groundAltitude, ...)`，在 `groundAltitude != null`（如 `RunSession.cs:882–883`）時已套用 v12 `FollowTerrain` 改變母星球道路幾何，但 `LobbyPlanetPlanner.GeneratorVersion` 仍維持 `4`，未符合其契約（「Bump when any lobby planet output changes」）。
- **建議**：下次編修時將 `LobbyPlanetPlanner.GeneratorVersion` 升為 `5`。

### P7-01a-G2（med）缺少 FollowTerrain v12（ground != null、n ≥ 32）道路頂點逐位元重現性測試
- **位置**：`Assets/_Project/Features/WorldGen/Tests/EditMode/SettlementPlannerTests.cs:371,1018–1025`
- **問題**：第 371 行僅比對 `SettlementPlanner.Hash`（該雜湊不收錄浮點頂點座標，且 `isLand == null` 時 `Bridge` 全為 false）；v12 快照測試（1018–1025）亦僅測 `groundAltitude == null`。
- **建議**：新增帶 `ground != null` 且含 `Points.Count >= 32` 道路之測試，重複執行並逐點比對 `Points[i]` 逐位元一致。

### P7-01a-G3（low）LobbyPlanetPlanner.BuildTemplates 多配一次 List 與 XML doc 細節
- **位置**：`Assets/_Project/Features/WorldGen/Runtime/Model/LobbyPlanetPlanner.cs:144,157`、`TemplatePlanner.cs:61`
- **問題**：`LobbyPlanetPlanner.BuildTemplates` 不必要地將 `LandformSynth.GenerateAll` 回傳的陣列再包進 `new List<TemplateSource>`（對照 `TemplatePlanner.Build:77` 直接傳入陣列）；另 `TemplatePlanner.Build` 與 `LobbyPlanetPlanner.BuildTemplates` 之 `Side effects:` 可補註會使用 thread-pool。

## 驗證
- 依 `c6fa6000` 記錄：本機 EditMode 5007/5007 通過、PlayMode 193 通過／29 略過／0 失敗。
- 遠端 CI 實測（`P0-07a` 改 `✅`）：
  - `46437299080`（失敗 run）：`editmode-tests` 由 32m 12s（1931.7 s）縮短至 23m 13s（1393.3 s，−28%），`Save Library cache` 在紅燈後成功上傳 1.2 GB 快取。
  - `46459878161`（全綠 run）：`Restore Library cache` 命中上輪失敗快取，`ObjectKitImportTests` 215.0 s → 0.76 s，EditMode 4,793 通過／0 失敗／215 略過，`editmode-tests` 27m 21s、`ci-required` 通過。
- 待補驗證：
  - `P7-01a`：遊戲內道路 v12 外觀目視與 R=1280 實機載入時間確認。

## 修正（2026-11-30）
- **P0-07a-G1**：`.github/workflows/ci.yml` `Save Library cache` 加上 `steps.library-cache.outcome == 'success'` 與 `continue-on-error: true`；同步更新 `docs/architecture/ci.md`。
- **P0-07a-G2**：`DungeonPlannerTests.cs` 7 處浮點比較改為 `!(...)` 正向否定，不再漏攔 `NaN`。
- **P7-01a-G1**：`LobbyPlanetPlanner.GeneratorVersion` 由 `4` 升為 `5`。
- **P7-01a-G2**：`SettlementPlannerTests.cs` 新增 `Terrain_following_parallel_roads_are_bit_identical_across_runs`（R=1280 帶地形 `Points.Count >= 32` 逐位元比對）。
- **P7-01a-G3**：`LobbyPlanetPlanner.BuildTemplates` 改為直接傳入 `LandformSynth.GenerateAll` 結果，並於 `BuildTemplates`／`TemplatePlanner.Build` 的 `Side effects:` 補註使用 thread-pool。
- **仍留技術債**：`P0-07a-G3`（`docs/tech-debt.md`）。
- **驗證**：`ci.yml` YAML 檢查通過；Unity EditMode `Cosmimera.WorldGen.Tests` 379/379 通過（0 警告於改動檔）。
