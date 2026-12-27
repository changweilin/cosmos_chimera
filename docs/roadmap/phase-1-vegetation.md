# 植被與背景美術｜第三輪後的分工清單

目標是讓玩家在步行、滑翔與戰鬥中，從剪影、林下光色及植被動態辨認地貌和季節。以《曠野之息》的環境可讀性與動態連貫性為參考，沿用 COSMIMERA 的原創資產與筆觸。用實機比較判斷進步，不以物件數量代替品質。

這是 [P1](phase-1.md) 的後續工作拆分，並銜接 [P3](phase-3.md) 與 [P7](phase-7.md)。編號供其他對話認領。狀態沿用 [路線圖](README.md)，已完成的母項維持原狀。下列是建議工作與驗收方式，沒有指派執行者或審查者。

## 在新對話執行

複製下段並替換編號。每次先讀指定列和共通驗收，確認前置成果仍適用。可從 V01、V02、V03、V04 任一項開始。

> 請在 cosmos_chimera 執行 docs/roadmap/phase-1-vegetation.md 的 V01。依 AGENTS.md 完成導讀，先核對目前 HEAD、工作樹、前置成果與檔案鎖。只處理該列，沿用既有工具與表現層。實作並跑相關測試，保留可重現的前後證據，更新該列狀態並提交。回報提交、證據位置、未驗證項目及後續依賴。若只欠指定硬體或人工選圖，明列限制並完成其他可做的驗證。

### 安排順序

- **先驗證**。V01–V04 建立對照，先解決已重現的穿幫、殘影與效能退化。V05–V08 依證據執行，沒有瓶頸或缺陷時記錄證據，避免無效重寫。
- **先做一片代表森林**。V09–V14 與 V15–V20 在同一片森林比較。建議先做 V09、V10、V15、V17、V18，再加 V21–V26 的動態效果。
- **擴展地形**。V27–V32 分區處理，每次只選一組，保留既有生長禁區。V33–V36 整合驗收。成本評估和實機量測可提早進行。
- **前置欄讀法**。編號代表要先參考的成果。若候選效果未採用，後續列以目前版本驗證相關行為即可，並註明未採用範圍，不必為了滿足依賴而新增效果。
- **避免衝突**。同一檔案一次交給一個對話。V09–V11 共用樹木網格，V12–V14 共用草地，V15–V16 與 V21 常改同一支著色器，V22–V24 共用天氣粒子。地形任務也可能同時改到這些檔案。跨對話先看未提交差異，勿覆蓋其他人的工作。
- **測試資源**。同一 Unity 專案的批次測試錯開執行。現有截圖會覆寫固定檔名，先備份，再把各次輸出分存到 `Logs/<任務編號>/<提交或版本>/`。不同工作樹不一定有相同的 `Logs/`。

### 入口與界線

- 表內 C# 檔名預設在 `Assets/_Project/Bootstrap/Demo/`，測試在 `Assets/_Project/Bootstrap/Tests/`，著色器在 `Assets/_Project/Art/Shaders/`。先搜尋現有類別與共用函式。
- 第三輪參照提交為 `70862131`。本機可看 `Logs/woodland-gallery.html`、`Logs/flora-round3/` 和第二輪的 `Logs/grove-gallery.html`。圖集為本機產物。跨機器請從參照版本重拍，保留當前未提交工作。
- 沿用 [美術方向](../design/vision.md)、[星球技術](../architecture/planet-tech.md)、[氣候](../design/weather.md) 和 [地形美術](terrain-art.md)。預設只改表現。若要動到物種規則、碰撞、採集、著火判定、季節限制、生成版本或存檔，拆出規則任務並依專案流程審查。
- 現有 `LocalWeatherView` 已有暴風碎葉、樹枝與殘骸，`VolumetricAtmosphere` 已有霧和光柱，`ToonScenery` 已有透光，`ForestFloor` 已有近距離遮蔽。優先改善現有實作。V22–V26 的新增效果屬候選擴充，依效能和美術選圖決定是否保留。

## A　先量測與修正

| ID | 目標與修改入口 | 前置 | 驗收證據 | 狀態 |
|---|---|---|---|---|
| V01 | 建立可重跑的定鏡與動態路線。擴充 SeasonCaptureTests、MeadowCaptureTests，保存種子、鏡位、時間、天氣與品質設定 | 無 | 重跑能對齊角色和樹木位置。涵蓋樹根、逆光、林緣、遠景及移動路線，保留原始畫面和對照索引（`Logs/V01/verified/` 與 `Logs/V01/grounded/`，各 61 PNG + `season-manifest.json` + `meadow-manifest.json` + HTML 索引；圖集時間為固定日照，單張時間為實際模擬時刻） | ✅ |
| V02 | 建立 PC 成本基準。用 PerfProbeTests、RuntimePerformanceMonitor 量測密林、花海、暴風與高空移動 | 無 | 分開記錄冷啟動與暖機，列硬體、解析度、幀時間中位數與 p95、批次、記憶體、GC，能取得時分列 CPU / GPU（`Logs/V02/verified/v02-baseline.{md,json}` + 4 張 PNG；滑翔角色離地 14 m。RTX 3060 / 1080p Editor 相對基準；Deck 800p 實機待測） | ✅ |
| V03 | 追查 LOD 斷層。檢查 GrassField、ScatterField、FarScenery 的距離、更新步長和載入佇列 | 無 | 步行、衝刺、滑翔往返 14 m、30 m、72–96 m 及實際外圈，逐段記錄消失、雙影、忽大忽小與遮擋位置（`Logs/V03/grounded/` 內的 `lod-audit.{md,json}`、`lod-route.csv`、6 張邊界圖與 42 張連續幀。60 Hz 模擬，單程走到外圈 260 m。近遠模型重疊、僅有遠模與碰撞體命中是排查線索，需看原圖確認穿幫） | ✅ |
| V04 | 檢查接觸陰影生命週期。ForestFloor、ScatterFieldTests、RunSession | 無 | 追蹤移動重建、重疊樹石、砍倒、Detach、換星、停用重啟、坡地與球面接縫。無舊陰影、漂移或跨場景殘留（`Logs/V04/summary.md`、`Logs/V04/grounded/results.xml`；已補 NaN 初值防護、空值防護、`Form` 判定一致與 `OnDestroy` 釋放；接觸陰影 9 個測例全過） | ✅ |
| V05 | 修正林地遮蔽圖的抖動與更新成本。ForestFloor、CosmiBiome.hlsl | V02、V04 | 比較 3 m 更新點與 16–24 m 淡出區，量測紋理上傳次數、耗時及邊界變化。靜止無變化時不重傳（`Logs/V05/`、`Logs/V08/fade.csv`） | ✅ |
| V06 | 修正近距離浮草、穿坡和裸露帶。GrassField 的取樣、埋根及縮放 | V01、V03 | 以低視角跨坡、岸線、道路、岩腳與立方體面邊緣，草根貼地，路面、雪線與河床仍符合原限制（`Logs/V07/roots-control/` 與 `veg-final/root-*.png`，跨面坡度審查通過（0 high；med/low 見 tech-debt.md V06-M1／V06-L1～L3）） | ✅ |
| V07 | 修正中遠景輪廓交接。FarScenery、FarSceneryMeshes、ToonScenery.shader | V03 | 比較近遠樹冠寬高、枯樹分叉與樹種剪影。轉身和快速移動時無明顯空窗、重複樹冠或整排升降（`Logs/V07/veg-before/`、`veg-final/`，遮罩測例見 `Logs/veg-final.xml`。遠柳採下垂枝冠，白樺校正冠幅，活樹共用樹齡與健康配色。72–90 m 交接帶在步行與衝刺各有 5 幀單株僅載入遠景，滑翔為 0 幀，詳見 `Logs/V09-V18/forest-v7/lod-audit.md`） | ✅ |
| V08 | 依量測降低草地頂點、過度繪製與串流尖峰。GrassField、SceneryMeshes、FarScenery | V02、V03 | 同路線列改善前後 p95、批次與 GC。固定種子核對花叢分布、近景覆蓋及遠景輪廓，避免只靠縮短視距（`Logs/V08/comparison.md`、`Logs/V08/after-v08/`、`Logs/V08/after-lod/`；改用單一材質 `_CosmiFarMask` R8 消除 SetPass 迴歸，冷啟動 p95 -18%～-42%／GC max -71%～-81%，9,938 樣本無缺格。Deck 800p 與 GPU 像素重繪率待測） | ✅ |

## B　樹木與林下造型

| ID | 目標與修改入口 | 前置 | 驗收證據 | 狀態 |
|---|---|---|---|---|
| V09 | 樹皮與年齡。SceneryMeshes 的 Tube、BarkColor 及 ScatterField 的樹齡著色，增加順幹紋理、枝節和根部苔色 | V01 | 同一樹種幼株、成熟、老樹的近照可辨。轉動與風擺時紋理不游移，折枝接點不露縫（`Logs/V09-V18/forest-v7/v09-ages-*.png`；隨螢幕像素覆蓋淡出的樹皮細裂紋、枝領內埋收斂無接縫、根部苔色漸層、三段樹齡與白樺深色皮孔保留；`Broadleaf_0` 5740 verts） | ✅ |
| V10 | 樹冠疏密與負空間。調整 EmitCrown、CrownBlade 的枝端分布、葉簇朝向和頂部外露枝條 | V01 | 正面、仰視、俯視及逆光下，樹冠有透光間隙，避免球殼、規則放射與重複片狀輪廓（`Logs/V09-V18/forest-v7/v10-{front,upward,topdown,backlit}.png`；保留細枝末端厚度，葉片與投影共用 UV3 曲線，PC 前向渲染以 AlphaToMask 平滑葉緣，圖集採用目前管線的 MSAA；`Birch_0` 4004 verts） | ✅ |
| V11 | 樹種剪影與冬季骨架。區分柳、樺、闊葉、針葉、棕櫚和枯木的分枝與下垂方式 | V09、V10 | 同比例樹種圖板加冬季近遠景。避免所有落葉樹共用同一枯幹外觀，保持原碰撞及樹種判定（`Logs/V11-14/captures/v11-{species-live,winter-skeletons}.png`、`v25-season-winter.png`；冬枝接至實際分叉點，`BuildBare` 與遠景 `BareBroadleaf`/`BareBirch`/`BareWillow`，冬季 6 槽對應原樹種並維持 `Birch`/`Snag` 近遠高比；Deck 800p 與人工選圖待後續） | ✅ |
| V12 | 草葉、花萼與花穗細化。GrassField、ToonGrass.shader，按距離分配曲面細節和葉脈 | V02、V06 | 低機位能看到不同花型及草葉弧度，強風時花心不脫節，外圈無閃爍且頂點成本有記錄（`Logs/V11-14/captures/v12-flowers-calyx-ears.png`、`v21-{calm,gale-0,gale-1}.png`；4 種花型＋3 萼片綠花萼緊貼花瓣無空隙、雙層 7 頂點花穗、外圈 `farSmooth` 降閃爍與冬季殘穗；莖與花穗共用風移和冬季縮放，基礎草叢 54 頂點、近圈每叢 42–70、花叢 190–210；Deck 800p 待測） | ✅ |
| V13 | 林下群落與林緣過渡。GrassField 的 CoverFor、BuildNear，混合蕨類、三葉草、耐陰矮叢與林窗 | V04、V06 | 穿越林外、樹下、空地和密林無方格邊界。同種子繞回分布一致，避免逐格增加昂貴地形查詢（`Logs/V11-14/captures/v13-understory-edge.png`；每格 4 次 `_terrainId` 查詢，依四角權重混合林緣、新增 `ShadeBush` 混合蕨類／三葉草與林窗，`ForestFloor.SampleCanopyAt` O(1) 零 GC；Deck 800p 待測） | ✅ |
| V14 | 近景落葉、枯枝、倒木碎屑與石縫苔。銜接 ForestLitter、ForestFloor 與近圈實例 | V05、V13 | 只在需要視差處加少量立體物件。貼地、無重影或閃面，地表與立體層淡化一致，不新增碰撞或可拾取物（`Logs/V11-14/captures/v14-litter-closeup.png`；剛性 `LitterTwig` (`-7`) 與 `RockMoss` (`-8`) 依 `floorMask`／距離／焦痕淡出，與 `ForestLitter` 共用 10–18 m 淡化，立體層另受 14 m 近圈限制且無風擺／無碰撞；Deck 800p 待測） | ✅ |

## C　材質、光影與空氣感

種子 1、R=640 m、夏季翠綠星森林，另拍材質台與冰晶星。下列圖檔位於 `Logs/V15-V20/verified/`，與 `4ade8eba` 的對照頁為 `Logs/V15-V20/comparison.html`。V16 改用能看清樹根的鏡位，V17 風量設為 550/1000。Deck 800p 與人工選圖仍待驗證。

| ID | 目標與修改入口 | 前置 | 驗收證據 | 狀態 |
|---|---|---|---|---|
| V15 | 葉片透光與冷暖分層。ToonScenery.shader、ToonGrass.shader，區分葉緣、葉背、冠內和厚枝 | V01、V10 | 順光、逆光、陰天、月夜同機位可辨葉簇，樹幹和岩石不透光，亮色葉片不過曝（`v15-{frontlit,backlit,overcast,moonlit}.png`；依裁切輪廓加強薄葉緣透光，遠處淡出細節，以太陽日照控制葉背冷暖，透光限制於 `_Translucency > 0.001` 與草葉尖端，並含柔和亮度上限防護；Deck 800p 與人工選圖待後續） | ✅ |
| V16 | 接觸陰影與主光陰影融合。ForestFloor、ToonTerrain、ToonGrass、ToonScenery | V05、V15 | 樹根接地且保留暗部細節，避免雙重壓黑、岩石下漏光、影子偏移。比較不同陰影品質（`v16-{soft,hard,noshadow}-roots.png`；`CosmiFloorMask` 移至 `CosmiAtmosphere.hlsl` 並以 `CosmiFloorShadowBlend` 融合主光陰影與接地 AO） | ✅ |
| V17 | 樹隙斑駁光。讓林床與草葉共用樹冠遮蔽及風相位，區分雲影和林蔭 | V15、V16 | 定鏡逆光錄影可見緩慢光斑變化。無樹、無直射光或室內不出現假斑點，移動時不黏鏡頭（`v17-dapple-00..03.png`、`v17-night-control.png`；光斑與樹冠共用 `CosmiCrownSway`，無風時停止漂移。草葉與地表共用冷色半影與暖色光斑，依樹冠開口分層，完全遮蔽時略過光斑取樣，以實際日照與即時陰影限制光斑，逐次核對天空方向，夜間核對日照低於門檻） | ✅ |
| V18 | 林間體積光與晨霧。沿用 VolumetricAtmosphere、CosmiVolumetric.hlsl、VolumetricShafts.shader | V02、V17 | 黎明、正午、雨霧、夜間可辨前中後景。光柱不穿山、不洗白暗部，保留關閉選項與成本對照（`v18-*.png`、成本基準 `Logs/V09-V18/perf-v7/v02-baseline.md`；5 點雙邊上採樣先比較原始深度，再混合光量，缺少同深度樣本時淡出。保留 `VolumetricTier.Off`，Deck 800p 待測） | ✅ |
| V19 | 岩石、樹根、苔蘚與濕潤材質。ScatterField、ToonScenery、ToonTerrain | V09、V16 | 同一處乾燥、降雨、雨後、積雪和沙塵可辨。凹處留濕、凸面積雪，晶體和金屬維持材質差異（`v19-{dry,rain,postrain,snow,sand}.png`；`_SurfaceKind` 區分有機／石材 `0`、晶體 `1`、金屬礦 `2`，雨後濕度上限為降雨時的水膜覆蓋率，凹處留濕而凸面先乾，晶體與金屬抗黯沉並保留高光；Deck 800p 待測） | ✅ |
| V20 | 統一星球色調與景深層次。PlanetLook、CosmiAtmosphere、FarScenery，核對霧色與遠景烘色 | V07、V18 | 晨昏、翠綠和冰晶星的天空與遠林對照。夜間不發灰，遠景不重複染霧，角色與互動標記仍醒目（`v20-{verdant-dawn,verdant-dusk,verdant-night,ice-day}.png`；固定太陽角度並核對實際天空方向，遠景與霧色的日照權重用 `_CosmiSunDisc.a` 排除月光。`FarScenery` 改中性明暗 `BakeNeutralRidgeValue`、`ToonScenery` 遠層霧化降至 0.06×晝光、`CosmiFogColor`／`AtmosphereDriver` 保留夜間色度不發灰；Deck 800p 待測） | ✅ |

## D　風場、季節與互動

| ID | 目標與修改入口 | 前置 | 驗收證據 | 狀態 |
|---|---|---|---|---|
| V21 | 分層風擺。共用 CosmiAtmosphere 的風場，區分樹幹、枝梢、葉片、花穗及背風草 | V10、V12 | 無風、微風、陣風、渦旋和反向風錄影。枝葉不脫節、根部不移動，投影和本體同步，檢查極區及面接縫（`Logs/V21-V26/captures/index.html` 的五組固定鏡位風場序列；共用四點雙線性取樣的 `CosmiWindGust`、極區平滑 `CosmiWindDir`、鎖根 `y <= 0` 與背風 `shelter`；`ScatterFieldTests` / `WindFieldTests` 全過；Deck 800p 待測） | ✅ |
| V22 | 日常飄葉與花瓣。擴充 LocalWeatherView 的風暴碎屑，從適合的冠層或花海生成 | V14、V21 | 區分日常與暴風，展示飄落、翻轉、落地衰減及回收。避免室內、水下、荒地憑空飄葉，與靜態落葉不重複堆積（`Logs/V21-V26/captures/v22-canopy.png`、`Logs/V21-V26/finalplay.xml` 的 `V22_V24_*` 驗證室內／水下即時清空與冠層／花海閘門；`LocalWeatherView` 擴充 `_ambientLeaves`/`_ambientPetals` 與 `_treeBurst`；Deck 800p 與人工選圖待後續） | ✅ |
| V23 | 角色與宙獸撥草、枝葉回彈、踩葉。GrassField、ToonGrass、現有角色視覺入口 | V08、V21 | 步行、奔跑、多人同畫面及離場時自然回彈。限制影響源與更新成本，不改碰撞、潛行或同步資料（`Logs/V21-V26/captures/v23-{before,step}.png`、`V23_benders_*`；`GrassField.SetBenders` 最多 8 影響源＋阻尼回彈發布至 `_CosmiBenders`/`_CosmiBenderVel`，林地步行每 1.2 m 觸發 `_stepLeaves`，不改碰撞／潛行；Deck 800p 待測） | ✅ |
| V24 | 雨滴、枝頭滴水、雪壓、抖雪和風沙附著。RunSession.Environment、LocalWeatherView、ToonScenery | V19、V21 | 天氣開始、穩定與停止各留證據。沿用實際沉積量，觀察消融和乾燥，切換星球後清空效果（`Logs/V21-V26/captures/v24-{dry,rain-active,postrain-wet}.png`、`v19-{rain,postrain,snow,sand}.png`；`_rainSplashes`/`_canopyDrips`/`_snowShake` 依實際沉積與 `_CosmiWeatherActive` 驅動，切星／室內／水下歸零；Deck 800p 待測） | ✅ |
| V25 | 季節物候。PlanetLook、ScatterField、GrassField，補春芽、夏葉、秋果色與冬季殘穗 | V11、V12 | 同種子四季重建比較，常綠與落葉樹差異明確。無季節星球維持設定，不讓裝飾果實誤導採集（`Logs/V21-V26/captures/v25-season-{spring,summer,autumn,winter}.png`；`_CosmiSeason` 僅對有季節星球發布，秋葉平光暗紅果斑不發光，冬季落葉樹換骨架並保留殘穗；`V11_V25_*` 全過；Deck 800p 待測） | ✅ |
| V26 | 火災、砍伐與風災後的視覺一致性。FireView、ScatterField、FarScenery、ForestFloor | V04、V14、V22 | 既有事件觸發後，焦痕、落葉、近遠景及陰影狀態一致。離開再返回、滅火與重載不出現幽靈樹，不改火勢規則（`Logs/V21-V26/captures/v26-{before,burnt}.png` 為表現層對照，`Logs/V21-V26/finalplay.xml` 的 `V26_removed_tree_stays_gone_without_isDestroyed_and_scorch_deduplicates`；`ScatterField._removed` 防幽靈樹、`FarScenery` 維持 `255` 遮罩至重建完成、`FireView` 焦痕依 `objectId` 去重並同步 `_CosmiScorch[8]` 壓制草葉與立體落葉；Deck 800p 待測） | ✅ |

## E　地形與背景物件

各組沿用現有地形 ID、散佈遮罩與季節規則。先查 [地表圖集](terrain-art.md) 和 ScatterBiomes，再決定補足哪些局部造型。每組至少保留代表地形、相鄰地形交界及一種不利天氣的對照。

V27–V32 本機對照見 `Logs/V27-32/index.html`（審查修正與無遮擋近景重拍於 `rev2-borders/`、`rev2-habitats/`，人工選圖通過）。重拍時依下方共通流程設定獨立的 `COSMIMERA_CAPTURE_DIR`，以 `LandformCaptureTests` 執行兩次 PlayMode。將 `COSMIMERA_CAPTURE` 設為 `habitats` 拍攝日夜、遠近與地表，再設為 `habitat-edges` 拍攝交界晴天與不利天氣。檔名包含地形、星球與種子。

| ID | 目標與修改入口 | 前置 | 驗收證據 | 狀態 |
|---|---|---|---|---|
| V27 | 溫帶森林、草原、喀斯特與洞口。林窗、蕨叢、菌菇、枯木及迎光花帶 | V13、V14 | 林內外密度和色溫漸變，菌菇與可採集素材能分辨，洞內不長露天花海 | ✅ |
| V28 | 沼澤、河谷、河口與群島。水位帶、蘆葦、板根、漂流木、潮線碎屑 | V06、V19 | 岸邊、浪湧與雨後近照，避免水面穿插、河床堵塞、潮線漂浮和整圈等距排列 | ✅ |
| V29 | 山地、峽灣、凍原、冰磧與雪線。風剪矮樹、地衣、蓮座與殘雪斑塊 | V11、V24 | 高差與迎背風面有區別。冰原、冰川和冰斗保留禁草規則，積雪不把整座岩壁刷白 | ✅ |
| V30 | 高原、峽谷、裂谷、沙漠與日照地區。乾草、耐旱灌叢、礫石與枯枝群 | V12、V19 | 綠洲與乾地交界自然，保留沙漠禁草規則。辨識沙暴方向、沉積面與背風碎屑 | ✅ |
| V31 | 火山麓、玄武岩台地、花崗岩丘及板岩崖。焦木、石隙、碎石裙和灰燼斑 | V19、V26 | 熔岩旁不長普通草，岩種尺度與風化方向可讀，灰燼和降雪有區別，陡坡物件不懸空 | ✅ |
| V32 | 晨昏、晶礦、永夜、鋼鐵等特殊環境。用剪影、礦脈共生、低亮度發光與稀疏帶建立辨識度 | V15、V20 | 日夜與遠近對照可辨星球。發光不掩蓋技能、可採集礦脈或敵人，不把無季節環境套上四季 | ✅ |

## F　整合、效能與交付

| ID | 目標與修改入口 | 前置 | 驗收證據 | 狀態 |
|---|---|---|---|---|
| V33 | 路旁、聚落、遺跡與戰鬥區的背景物件。檢查 isOpenGround、建築邊界、匯入模型和程序化替代品 | V01–V32 現行版本，地形候選待審 | 徒步和戰鬥鏡頭驗證路口、門、採集點、敵人與導引可讀，無近景遮滿鏡頭或模型重疊。入口正面、戰鬥與模型對照見 `shots/v33-*.png`、`shots/v33-audit.json` | ✅ |
| V34 | PC、Deck 與低畫質分級。RuntimePerformanceMonitor、既有品質預設、串流及材質初始化 | V02、V08，採用效果後重測 | 相同路線比較分級成本、冷啟動、首次施放與進出森林。先降非必要細節，不改世界分布或碰撞。每幀確認一次 URP 渲染（`warmCameraSubmissions: 120`）。2026-12-23 最佳化後（`Logs/V34/20261223-211122/v34-tiers.md`）：`Desktop60` 1080p `high_altitude_glide` med `8.49 ms`／p95 `16.42 ms`／`>16.67` `3/120`（基準 `17.34 ms`／`9/120`）；`SteamDeck800p` glide med `7.12 ms`／p95 `15.75 ms`／`3/120`；`LowSpec` glide `0/120`；`forest_transit` p95 `22.27 ms`／max `25.30 ms`（`27/120` >16.67）。待獨立 Player 驗證、`forest_transit` 進一步評估、Steam Deck 800p 實機與必審 | 🟨 |
| V35 | 長時間回歸。跨面、兩極、高速繞行、傳送、切星、進出室內、摧毀物件、讀檔與連線 | V03、V04、V26、V34 | 無持續記憶體成長、舊遮蔽圖、粒子殘留或失效物件。相同種子與生成版本的規則快照一致。見 `shots/v35-report.md`、`shots/results.xml`。連線為獨立模擬測試（`edit/results.xml`），未做跨機長測 | ✅ |
| V36 | 最終美術選圖與實機驗收。整理已採用項目的原圖、移動證據、測試與效能報告 | V01、V33–V35 | 同機位比較第三輪與最終版，附已知限制、未測裝置及待使用者決定的風格選項，依母項規則送審。冬柳三變體、近遠冠幅與移動對照見 `index.html`、`acceptance-report.md`、`shots/lod-audit.md`。人工選圖通過；待必審與 Deck 實機驗收 | 🟨 |
| V37 | 雨後積水的主角與樹木輪廓、森林穿越及晴雨轉換 | V24、V34、V35 | 固定機位比較 `Logs/front-pools{-sky,-player,-forest}.png`（`COSMIMERA_CAPTURE=elements`）。V34 的 Desktop60 穿林路線於第 10 幀降雨、第 72 幀放晴，核對 `v34-forest-transit.csv` 的雨量、地表濕度與幀時間。實景見 `Logs/wetforest3/v34-forest-after-rain.png`。人工選圖通過；待實機驗收 | 🟨 |
| V38 | 高速穿林與滑翔的串流排程、折返快取、積水中的四肢與分層樹冠 | V34、V37 | Desktop60 1080p 沿用 V34 的 120 幀滑翔與晴雨穿林路線。檢查 16.67 ms 超時幀、模擬與植被建置耗時，並以固定機位對照 V37。見 `Logs/V38-motion/index.html`。獨立 Player 短程驗證見 V39，人工選圖通過；待跨面快取必審 | 🟦 |
| V39 | 首雨字形預載、冷網格排程、骨架與分層樹木倒影、獨立 Player 量測 | V38 | V39 舊版四段各 120 幀，現行獨立建置見 V41。對照及步態圖見 `Logs/V39/index.html`。`V39-STEER-1` 已收斂 `ScatterPlanner.IsBlockedLayer`、`Encounter.Steer/TrySlide` `from` 快取與 `HeightSurface` 乾燥高度快取（`storm_forest` max `12.02→8.94 ms`／top-8 mean `8.73→7.91 ms`，四段全 `0/120` 超 16.67 ms，EditMode `114/114`；`Logs/V39/v39-steer-1/frames.csv`），待必審；實際角色滑翔見 V40；人工選圖通過 | 🟦 |
| V40 | 雨森澄羽 Humanoid 全身動畫、滑翔伸臂、動態手足與風動樹冠倒影、暴雨森林長測 | V39 | V40 舊版 Windows x64 以 `-executeMethod Cosmimera.Bootstrap.Demo.VegetationPlayerProbe.Build` 建置。在獨立工作目錄設 `COSMI_CYCLES=100`，執行 `Builds/V40/Probe.exe -screen-width 1920 -screen-height 1080 -screen-fullscreen 0 -force-d3d11`，保持視窗可見。四段各 12,000 幀，逐幀核對 Animator 狀態、滑翔與骨架，檢查 25 輪晴雨、p95 與超過 1000/60 ms 的幀數。固定路線每幀位移 0.8 m，滑翔 0.333 m，指定 Run／Idle／Jump。見 `Logs/V40/summary.md` 與 `Logs/V40/index.html`；人工選圖通過，待 Deck 實機驗收 | 🟦 |
| V41 | 暴雨折返、自由移動與滑翔轉場 | V40 | 沿用 V40 建置方法與視窗參數，執行 `Builds/V41/Probe.exe`。各輪使用獨立工作目錄。固定壓測設 `COSMI_CYCLES=20`，折返取每 60 幀後第 1 幀（索引 1、61…）。`COSMI_INPUT=1 COSMI_CYCLES=600` 透過 Input System 操作 WASD、Shift 與空白鍵，`COSMI_INPUT=manual` 使用實體鍵盤，兩者每 12 秒切換晴雨。每輪幀數為 `COSMI_CYCLES × 120`。檢查 `input.csv` 的移動、滑翔、動畫、焦點與超過 1000/60 ms 的幀數。截圖另設 `COSMI_PROOF=1`，不納入計時。2026-12-27 跟進：`diag-fixed` 4 路線皆 `0/2400` 超時；已於 `GameHudView.PrepareHudGlyphs` 補齊潛行標籤字形預載，並將行進中冷網格建置（`V41-COLD-MESH-1`）、`fr=1` [UI Toolkit 初次更新與重繪](terrain-41/README.md)（`V41-FIRST-INPUT-1`）及閒置模擬 tick GC（`V41-SIM-GC-1`）歸因登錄於 `docs/tech-debt.md`。見 `Logs/V41/summary.md` | 🟦 |
| V42 | 風雨雲底、遠方雨帶與冰、水、上升氣流的天候反應 | V37 | 設 `COSMIMERA_CAPTURE=elements` 執行 `ElementalVfxAndGlidePlayModeTests`，比較多雲、降雨、降雪下的裂紋、反光與霧氣。固定機位對照見 `Logs/V42/index.html`，人工選圖通過。2026-12-27 實景效能驗收通過（`Logs/V42/perf-summary.md`、`Logs/V42/perf-proof/`）：RTX 3060 1080p `Desktop60` 四路線 `0/4,800` >16.67 ms（p95 `5.51–5.91 ms`，`ElementSurface` A/B GPU 差值 `+0.087 ms` avg / `+0.104 ms` p95）；PC 模擬 800p `SteamDeck800p` 預設 p95 `3.28–3.89 ms`。Steam Deck 800p 實機量測另於母項追蹤 | ✅ |

V33–V36 本機證據根目錄為 `Logs/V36/willow60/`。保留 `Logs/flora-round3/`、`Logs/V11-14/captures/v11-winter-skeletons.png` 與報告列出的分次輸出，以 `python tools/repro/vegetation_gallery.py Logs/V36/willow60` 重建選圖頁。舊版 `Logs/V36/3ed2ed89/` 的 V34 重複渲染，勿直接與單次渲染比較。

## 共通驗收與重拍

1. 固定種子、星球、半徑、季節、鏡位、時間、天氣和畫質。晨昏星與翠綠星花海可從種子 1 開始。森林採 SeasonCaptureTests 選出的溫帶森林，另外記錄實際種子。用原始截圖比對，動態項目另留影片或連續幀。
2. 視工作範圍執行相關 EditMode 與 PlayMode。網格關注退化三角形、邊界、風權重和可重現性，場景關注串流、物件移除及資源釋放。跳過的截圖測試不算實景驗證。
3. 以下 PowerShell 命令由專案根目錄執行。圖形測試需可用的圖形設備，批次模式先關閉同專案的 Editor。按任務選擇篩選器，別覆寫其他對話的成果。

```powershell
unity test . --mode EditMode --filter 'SceneryMeshesTests;FarSceneryMeshesTests;ClimateFloraTests;ScatterPlannerTests;WindFieldTests;VolumetricFogTests' --output Logs/veg-edit.xml -- -nographics
unity test . --mode PlayMode --filter 'SceneryTests;FarSceneryTests;ScatterFieldTests' --output Logs/veg-play.xml
$env:COSMIMERA_CAPTURE='1'
$run = Get-Date -Format 'yyyyMMdd-HHmmss'
$env:COSMIMERA_CAPTURE_DIR="Logs/V01/$run"
unity test . --mode PlayMode --filter 'MeadowCaptureTests;SeasonCaptureTests' --output "Logs/V01-$run.xml"
$env:COSMIMERA_CAPTURE_DIR="Logs/V03/$run"
unity test . --mode PlayMode --filter 'VegetationLodAuditTests' --output "Logs/V03-$run.xml"
Remove-Item Env:COSMIMERA_CAPTURE_DIR
Remove-Item Env:COSMIMERA_CAPTURE
$env:COSMIMERA_PERF='1'
$env:COSMIMERA_PERF_DIR="Logs/V02/$run"
unity test . --mode PlayMode --filter 'Measure_vegetation_pc_baseline_when_requested' --output "Logs/V02-$run.xml"
Remove-Item Env:COSMIMERA_PERF_DIR
Remove-Item Env:COSMIMERA_PERF

# 其他任務的擴充驗證
$env:COSMIMERA_CAPTURE='1'
unity test . --mode PlayMode --filter 'MeadowCaptureTests;SeasonCaptureTests;WindCaptureTests;VolumetricCaptureTests' --output Logs/veg-capture.xml
Remove-Item Env:COSMIMERA_CAPTURE
$env:COSMIMERA_PERF='1'
unity test . --mode PlayMode --filter 'PerfProbeTests' --output Logs/veg-perf.xml
Remove-Item Env:COSMIMERA_PERF
```

4. 效能依 P1-09、P1-12、P7-01。PC 目標 60 fps，Deck 800p 至少 30 fps，另檢查 40 fps 預設。植被壓力測試的 10 萬草葉與草叢實例數分開統計。PerfProbeTests 的 Editor 資料只供相對比較，缺實機時僅報已測平台。
5. 提交訊息寫明原因、測試數字、畫面或效能證據及剩餘限制。僅更新自己認領的列與必要的母項；人工美術選圖、必審項目及未完成硬體驗證不得自行宣布通過。
