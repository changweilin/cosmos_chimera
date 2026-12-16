# P7 打磨與發行

**出口條件**：目標硬體穩定 60 fps；新手引導完成；音效音樂到位；可安裝的發行建置。

| ID | 項目 | 驗收條件 | 狀態 |
|---|---|---|---|
| P7-01 | 效能剖析與最佳化（GPU/CPU/記憶體）：已補 `RuntimePerformanceMonitor`（零配置滾動幀時／P95／GC 監測）與 `PerformancePreset`（PC 60／Deck 800p 40／LowSpec 30 自動套用）；待 Steam Deck 實機量測 | PC 最低規格 60 fps；Steam Deck 800p 穩定 30–40 fps；無 GC 尖峰 | 🟦 |
| P7-01a | 星球載入生成平行化（P7-01 子項）：將 PR #14 的道路側向格點延遲取樣＋樣條鬆弛平行化與 `LandformSynth.GenerateAll` rebase 移植至 `SettlementPlanner` v11＋（含城牆／工廠／作物田整合） | R=1280 載入時間大幅縮短（參考 PR #14 1.6 s → 0.33 s）；`LandformSynth.GenerateAll` 逐位元一致；EditMode／PlayMode 全綠且道路外觀目視通過（球面數學必審過；道路 v12 目視留 `README.md` 追蹤） | ✅ |
| P7-07 | Steam Deck Verified 檢查（手把、字級、預設檔、Proton 相容）：已補 `SteamDeckCompliance`（SteamOS／`SteamDeck=1` 偵測、Valve 五項自動檢核、14 px 字級與 `AccessibilitySettings`）；待實機 Verified 驗收 | 通過 Valve Deck 相容性檢查清單 | 🟦 |
| P7-02 | 新手任務（規格 [beginner-quest.md](../design/beginner-quest.md)；子項 P7-02a～i） | 新玩家 10 分鐘內理解召喚與輪替 | 🟨 |
| P7-02a | 新手存檔與流程狀態機：角色／好友／宿敵／三御三家／`tutorial_done`、0～8 階段、大廳鎖定、舊存檔遷移 | 新存檔進新手、舊存檔直入大廳；遷移測試 | 🟨 |
| P7-02b | 新手小行星生成：新星球類型搖籃星 `cradle_planet`（隨機 seed、固定小行星、排除進階地形地城與奇觀地城、天氣固定晴朗、不出現在選星） | 同 seed 同結果；`ReproProbe` 覆蓋；無進階地形 POI；天氣序列全為 `Clear` | 🟨 |
| P7-02c | 選角畫面（三預設角色，背景為生成的星球；捏臉後置） | 三語、實體手把可選 | ✅ |
| P7-02d | 最低限度對話系統（對話框、說話者、文案 key、確認推進）＋好友世界觀佔位台詞 | 手把／鍵鼠推進；缺 key 時測試失敗 | 🟨 |
| P7-02e | 御三家選擇：玩家選日／月／星、好友／宿敵剋制分配、`vessel`＝主人類別幼年階 | 三種選擇的分配表測試 | ✅ |
| P7-02f | 與好友 1vs1 對戰＋對戰教學：沿用 P2-18 訓練家對戰；內嵌主控移動／出招／格擋閃避教學，勝敗皆續 | 勝／敗兩路 PlayMode 測試 | 🟨 |
| P7-02g | 好友教學任務鏈＋首次 2vs2 BOSS 戰：冒險操作、1vs1 野外戰、捕捉道具（交付器皿與收服、輪替）、治療道具教學、抵達巢穴；BOSS＋宿敵 vs 玩家＋好友（2vs2 教學）；全滅回營地 | 任務鏈與 2vs2 教學戰 PlayMode 測試；`RunPlan`／`Encounter` 契約變更 | 🟨 |
| P7-02h | 完成結算與主世界（大廳）入口：解鎖自身角色圖鑑、開放大廳（自由選擇隨機世界或下一個主線劇情）、移除大廳首次選御三家；更新 `demo-runbook.md` | 完成後大廳可選隨機世界或下一個主線劇情 | ✅ |
| P7-02i | 文案：好友／宿敵台詞、任務提示（世界觀後續待補） | `validate-data` 0 error | 🟨 |
| P7-03 | 音效與音樂整合、屬性音效辨識、AudioMixer 管線（`SfxTable` 83 音檔＋`BgmTable` 25 首、`AudioMixerPipeline` 六匯流排與對話／戰鬥／水下／暫停 Ducking 與低通、`SphericalAudioAttenuation` 球面 3D 空間衰減與切平面聲像、`AudioImportPolicy`／`AudioImportOptimizer` 全 108 音檔 ADPCM/Vorbis/Streaming 重匯入，估算常駐 5.13 MB / 64 MB） | 十屬性音效可區分；音量匯流排與記憶體占用達標 | 🟨 |
| P7-04 | 商店頁文案、署名/授權頁 | 授權條款全數滿足 | ⬜ |
| P7-05 | 發行建置管線與版本號：已補根目錄 `VERSION`（`0.1.0`）、`ReleaseBuild.cs`（Windows x64 Client / Linux & Windows Dedicated Server 與 `build-manifest.json`）、修正 `DedicatedServerBuild.cs` 場景路徑、`tools/release/package_release.py`（原子化版本 ZIP + SHA256SUMS + `_DoNotShip` 過濾）與 `.github/workflows/ci.yml`（`windows-client-build`、`nightly-dedicated-server-build`、`release-preflight`）；待 GitHub Actions 首次 Nightly / `v*.*.*` tag 實測產出 artifact | CI 產出可安裝建置 | 🟦 |
| P7-05a | D0 打包發布失敗回復（P7-05 子項） | checksum／目錄／ZIP 發布失敗後可重試；競態版本保留檔不被誤刪 | ✅ |
| P7-06 | 全域程式碼審查：契約、FENCE 標記、測試覆蓋 | 無未標記 workaround；public API 契約 100% | ⬜ |
| P7-06a | 程式碼維護性收斂（P7-06 子項）：比照 `RunSession.cs` 拆出 `NpcMeshes.cs`（~4,500 行）主題 partial，並核對／接線死碼掃描發現的 3 處未呼叫規格規則（`Ailments.OnMoveDistance`、`ArenaMatch.SetAiCommand`、`BgmResolver.IsTerrainUnlockedOnPlanet`） | `NpcMeshes` 拆檔逐行純搬移無行為變更；3 處規則確認接線或明確定案移除；EditMode／PlayMode 全綠 | ✅ |
| P7-08 | 資產按需載入與著色器預熱架構：已完成 `AssetResidencyBudget`/`AssetResidencyTracker`、`AssetBundlePartitioner`（144 演化線 576 GLB＋269 招 VFX 無硬參照 `AssetStreamingCatalog` 與 LZ4 分包 `AssetBundleBuilder`）、`OnDemandAssetLoader` 接線至 `GlbCreatureViewFactory`/`MoveVfxPlayer`/`DemoGame`/`RunSession` 與 `CosmimeraCoreShaders.shadervariants` 分幀預熱（PC 實機 PlayMode 量測：1 variant/幀暖快取 7.46 ms／maxStep 2.35 ms、12 LZ4 分包均 1.82 ms、LRU＋跨星淘汰 11/12、峰值增量 +14.4 MB）；待 Steam Deck 實機量測 | Steam Deck 16 GB 統一記憶體長時遊玩無 OOM；首次施招／進地城無明顯著色器編譯卡頓 | 🟨 |
| P7-09 | 臨時資產（Provisional）清點與退場閘門（[provisional-assets.md](../provisional-assets.md)）：3 主角升級 ADR-0013 ACG（`isProvisional=false`）、全目錄 144 線 576 GLB（現行 39/39 線 100%）與 269 招 VFX（現行戰鬥 236/236 招 100%）接入分包按需載入，40 招 `fu_move_*` 與 `NpcMeshes`（路人／試煉主／黑洞黨領導）核准沿用程序化，自動化閘門 `ProvisionalGateEvaluator`／`AssetStreamingAndProvisionalGateTests` 全綠 | `provisional-assets.md` 清零或逐項核准；無漏接佔位膠囊／方塊 | 🟨 |
| P7-10 | 完整系統設定 UI 與啟動／脫困流程：`UserSettings`、`GamepadGlyphResolver`、`SphericalUnstuckRules`、`SystemSettingsApplier`、`SystemSettingsPanel`（畫面／解析度／FPS／VSync／FOV／鏡頭靈敏度與反轉／四軌獨立音量／無障礙／互動式鍵鼠與手把按鍵重綁與跨廠牌鍵帽）、首次啟動流程（語系／光敏警語／標題畫面）與球面 Unstuck 緊急脫困全數接線 | 手把與鍵鼠皆可操作所有設定並持久化；Unstuck 可安全脫離地形／城牆卡點 | ✅ |
| P7-11 | 高影響技術債收斂（[tech-debt.md](../tech-debt.md)）：`D0-R1` 昏厥救援表現層（道具／NPC／營火）、`CE-O3` 分階器皿加減移入 `balance.json`、`CE-O5` 掉落規格對齊、`P3-25-S1/S2` 人工林倒木過濾與倒木規則／物理阻擋半徑同步 | 上述技術債全數關閉並通過 EditMode／PlayMode 回歸測試 | 🟨 |
| P7-12 | CI PlayMode／發行建置自動化與長時壓力測試（Soak Test）：已擴充 `.github/workflows/ci.yml`（Nightly／Release `nightly-playmode-tests` 排除 `!Soak`、`windows-client-build`、`nightly-dedicated-server-build`、手動 `soak-test` 2–4 小時 job）、純 C# `SoakMemoryTracker`（6/6 EditMode）、PlayMode `LongRunningSoakTests` 與 `tools/release/run_soak_test.py`；本機 2 小時實跑完成（1,805 輪跨星／地城／戰鬥，119.97 分鐘）：`Mesh`/`Texture`/`Material` 斜率均 `0.00/cycle`（5/282/64 恆定）、`NativeArray`/`PlayableGraph`/weakptr 洩漏皆 `0`、每輪增量 `+0.04 MB/cycle`（峰值 1.30x，終值 419 MB）；因高頻 900 星/小時放大 Editor 分配器階梯緩升（`35.23 MB/hr` > 24 MB/hr 門檻，主要為 Editor `AssetDatabase`/slab 保留），尚待 CI 首次 Nightly 實測與確認是否調整實機玩家步調或進一步壓低每輪 ~36 KB 原生增長 | CI 自動產出建置並跑過 PlayMode；Soak Test 記憶體曲線平穩無洩漏 | 🟦 |
| P7-13 | 平台整合（Steamworks）與本機診斷包工具：Steam 成就、Steam Input、好友大廳邀請、Steam Deck 螢幕虛擬鍵盤觸發（Seed／IP／搜尋輸入）；一鍵匯出本機除錯診斷包（`Player.log`、星球 seed、`GeneratorVersion`、存檔版本、硬體資訊） | Steam Deck 虛擬鍵盤與好友邀請實機通過；診斷包不含個資且可重現星球生成狀態 | ⬜ |
