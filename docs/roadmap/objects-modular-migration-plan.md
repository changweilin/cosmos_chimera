# `cosmos_chimera_forge/objects` 分流＋模組化修正計劃（多 Agent 並行對接版）

- **建立日期**：2026-12-28
- **適用範圍**：Google Drive `cosmos_chimera_forge/objects/` ↔ 本機專案 `cosmos_chimera`（`@Localwlchang`）
- **參考基線**：`objects_landmarks_modular/`（11 座奇觀 Track A/B 分流＋模組化已完成並整合至 `LandmarkModularKit.cs`、`LandmarkView.cs`、`AssetOverrideTableBuilder.cs`、`LandmarkModularKitTests.cs`）
- **核心原則**：
  1. **美術只進不退**：所有模組化與混合管線產物必須通過 5 項硬性品質門檻（`QA-G1`～`QA-G5`）與 Before/After 同鏡位比對，未達標不得啟用。
  2. **雲端雙軌保留、分開維護**：既有程序化目錄（`procedural_specs`、`procedural_source`、`WorldArt_v*`、`FloraRocks_v*`、`Gear_v*`、`objects_vehicle_v*` 等）**一律原地保留、禁止覆寫或刪除**；新產出全部落地於平行的 `*_modular/` 目錄。
  3. **多 Agent 零衝突並行**：依領域切分為 6 個獨立 Agent 工作流（`AG-01`～`AG-06`），明確鎖定各自的雲端輸出目錄、本機資產目錄與 C# 修改權限。

## 一、雲端與本機雙軌目錄隔離規範（禁止破壞原有程序化版本）

### 1. Google Drive 端分流維護規則（`cosmos_chimera_forge/objects/`）
- **保留區（Procedural / Legacy Read-Only）**：
  - `procedural_specs/`、`procedural_source/`（持續作為程序化規格與 Fallback 獨立維護）
  - 既有版本目錄：`WorldArt_v1`–`v10`、`FloraRocks_v3`–`v5`、`SeasonEcology_v1`–`v2`、`objects_ateliers_v1`–`v5`、`objects_vehicle` / `v3`–`v8` / `expansion_*` / `livery_v3` / `structures_v4`、`Fleet_Models_v6`、`objects_weapons_gear`、`Gear_Models_v1`–`v10`、`Gear_v13`–`v14`、`objects_hafted`、`objects_*_tools_supplement`、`objects_furniture`、`objects_vessel`、`objects_lamp`、`objects_machine`、`objects_device`、`objects_soft`、`objects_document`、`objects_figure`、`Items_v2`–`v3`、`Objects_Models_A6_F7` / `A7_F8`、`LifeFlow_v1`–`v5`、`BackgroundCreatures_*`、`NPC_BlackHole_v1`–`v2`
  - **規範**：Agent 僅可**唯讀引用**上述目錄做為 Before 基線或零件來源，嚴禁原地覆蓋、搬移或刪除。
- **模組化新建區（Modular Parallel Directories）**：
  - 比照已完成的 `objects_landmarks_modular/`，每個 Agent 在 `cosmos_chimera_forge/objects/` 下建立對應的獨立平行目錄：
    - `objects_flora_rocks_modular/`（AG-01）
    - `objects_world_settlements_modular/`（AG-02）
    - `objects_gear_tools_modular/`（AG-03）
    - `objects_vehicles_fleet_modular/`（AG-04）
    - `objects_props_furniture_modular/`（AG-05）
    - `objects_npc_ecology_rules/`（AG-06）
  - 每個 `*_modular/` 目錄強制統一內部結構：
    - `modules/`（拆分後 GLB 模組與共用配件）
    - `samples/`（代表性組裝成品 GLB）
    - `qa_previews/`（Before/After 同鏡位對比圖、多角度總覽圖、時代/區域變體圖）
    - `unity/`（對應的獨立組裝器腳本範本與 JSON 規格）
    - `*_spec.json`、`README.md`、`*_kit.zip`

### 2. 本機 Unity 端對接規則（`C:\Users\user\Documents\app\cosmos_chimera`）
- **雙軌落位**：既有靜態資產維持在 `Assets/_Project/Art/WorldProps/<domain>/` 與 `Assets/_Project/Art/Objects/<category>/`；模組化拆件統一落地在平行的 `*_modular/` 子目錄（如 `Assets/_Project/Art/WorldProps/landmarks_modular/`、`flora_rocks_modular/`、`settlements_modular/`、`gear_modular/` 等）。
- **安全回退契約**：所有新建 `*ModularKit.cs` 必須遵循 `LandmarkModularKit.cs` 模式——當 `assetOverrides == null` 或模組缺件時，無縫退回原有靜態資產或程序化網格（`ObjectMeshes` / `GearMeshes` / `ArchitectureMeshes` / `LandmarkMeshes`），確保既有測試 100% 不受破壞。
- **對照註冊檔**：於 `Assets/_Project/Art/WorldProps/procedural_override_contract.json` 與 `Assets/_Project/Art/Objects/object-kit.json` 記錄「程序化版本 vs. 模組化版本」的切換鍵值，方便在 Unity 中一鍵切換 Before/After 驗收。

## 二、美術不退步硬性門檻（5 項 QA Hard Gates）

每個 Agent 交付前必須逐項通過並附上證據，任一項失敗即退回，不得合併至本機啟用：

1. **`QA-G1` 純幾何品質與葉簇細節（承繼 `VP-P1-16` 規範）**
   - 禁止低解析 2D 投影貼圖覆蓋（沿用 `docs/forge-handoff.md` 之 `VP-P1-16` 門檻：純幾何多材質 `imgs == 0` 或規範內高解析 Trim/Atlas）。
   - 樹冠、灌木與植物禁止整塊球狀／團塊幾何，必須具備真實葉片／葉卡層次並烘焙統一球面法線（Spherical Normal）。
2. **`QA-G2` Before / After 同鏡位目視比對**
   - 必須在相同相機角度、相同主光/補光與 `#D8D2C5` 中性亮背景產出 `*_before_after.png`（左：原程序化或舊版最新版；右：新分流模組化組裝成品）。
   - 剪影辨識度、細節銳利度與色彩層次必須等於或優於左側基線。
3. **`QA-G3` 幾何拓樸與玩法淨空檢查**
   - 零破面、零翻轉法線、零過曝白化（Highlight/Whiteout <= 0.2%）、零懸空穿模。
   - 必須通過互動淨空檢查（如建築入口 `+Z` 通道、載具輪軸/駕駛座、武器握柄原點與朝向、農作物種植槽底面貼地 `Y=0`）。
4. **`QA-G4` 時代×區域材質融合與零複製材質球**
   - 顏色/塗裝/季節變化統一透過 `MaterialPropertyBlock` 或世界座標 Triplanar Shader 驅動（如岩石朝上法線 `dot(N, Up)` 自動疊苔蘚/積雪/沙塵），不得為單一變體複製大量材質球。
5. **`QA-G5` 效能、LOD 與 EditMode 自動化驗證**
   - 拆件後需提供 LOD0／LOD1，並確認合批策略（GPU Instancing 或靜態合批）不造成 Draw Call 暴增。
   - 本機對接必須補齊對應的 `*ModularKitTests.cs` EditMode 單元測試（驗證組裝成功、缺件 Fallback、淨空/掛點存在與零例外）。

## 三、多 Agent 分工總表（`AG-00`～`AG-06`）

| 代號 | 狀態 | 負責雲端來源（唯讀） | 雲端新建輸出目錄 | 本機資產目錄 | 採用路線 | 優先序 |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| **AG-00** | ✅ 已完成 | `world_props/landmarks/` | `objects_landmarks_modular/` | `WorldProps/landmarks_modular/` | 分流＋模組化（Track A 6座 + Track B 5座） | 基線 |
| **AG-01** | 🟨 [v13 美術待審](../open-questions.html#VP-AG01-13) · [輕量版比對](../open-questions.html#VP-AG01-LITE) · [繪製比對](../open-questions.html#VP-AG01-DRAW) | `FloraRocks_v5`、`SeasonEcology_v2` | `objects_flora_rocks_modular/` | `WorldProps/flora_rocks_modular/`、`crops_modular/` | 混合管線（草/碎石程序化 Instancing＋樹幹/葉簇模組＋六面岩石 Triplanar＋作物階段模組） | **P0** |
| **AG-02** | ⬜ 待派發 | `WorldArt_v10`、`objects_ateliers_v5`、`objects_vehicle_structures_v4` | `objects_world_settlements_modular/` | `WorldProps/settlements_modular/`、`dungeon_walls_modular/` | Track A 規則模組化（建築模數＋工坊機能槽位＋15 時代頂飾/材質） | **P0** |
| **AG-03** | ⬜ 待派發 | `Gear_v14`、`objects_weapons_gear`、`objects_hafted`、`objects_*_tools_supplement` | `objects_gear_tools_modular/` | `WorldProps/gear_modular/`、`Objects/Hafted_modular/` | Track A 零件模組化（握柄×護手/接頭×刃身/工具頭標準掛點） | **P1** |
| **AG-04** | ⬜ 待派發 | `objects_vehicle_v8`、`objects_vehicle_expansion_v5`、`objects_vehicle_livery_v3`、`Fleet_Models_v6` | `objects_vehicles_fleet_modular/` | `Objects/Vehicle_modular/` | Track B 分流模組化（Hero Core 車體/艦體＋輪胎/砲塔/貨架掛點＋Livery 塗裝層） | **P1** |
| **AG-05** | ⬜ 待派發 | `objects_furniture`、`objects_vessel`、`objects_lamp`、`objects_machine`、`objects_device`、`objects_soft`、`objects_document`、`Items_v3`、`Objects_Models_A7_F8` | `objects_props_furniture_modular/` | `Objects/{Furniture,Vessel,Lamp,Machine,Device}_modular/` | 分流：機械/家具/燈具走 Track A 模組；容器走參數變形；小道具走靜態池＋擺放語法 | **P2** |
| **AG-06** | ⬜ 待派發 | `LifeFlow_v5`、`BackgroundCreatures_*_v4`、`objects_figure`、`NPC_BlackHole_v2` | `objects_npc_ecology_rules/` | `Data/ecology/`、`Assets/_Project/Art/Objects/Figure/` | 規則語法＋固定精雕（不拆模型；LifeFlow 場景語法、VAT 群體行為、Hero Core 配件覆寫） | **P2** |

## 四、各 Agent 獨立執行任務卡（含檔案所有權，避免衝突）

### AG-01｜植被、地質與農作物（`FloraRocks` + `SeasonEcology` + `Crops`）
- **任務目標**：解決 `VP-P1-16` 退回的整塊樹冠與 2D 投影貼圖問題，建立全地形植被與岩石的混合模組管線。
- **拆件與策略**：
  - **草皮／苔蘚／小花／碎石**：維持純程序化散佈＋GPU Instancing（低面數草片卡＋風場 Vertex Shader）。
  - **喬木／灌木／蕨類**：拆為「主幹骨架（3–4 種曲率變體）」＋「手雕葉簇模組（含球面法線）」，禁止球狀團塊。
  - **大岩塊／礦脈／崖壁**：製作「六面皆可朝上」的無縫精雕石塊，搭配世界座標 Triplanar Shader 依 `dot(N, Up)` 自動套用青苔、積雪、黃沙或熔岩灰。
  - **農作物（`Crops`）**：拆為 3–4 個生長階段固定 Mesh＋果實/花朵獨立掛點開關。
- **本機 C# 檔案所有權**：
  - 新增：`Assets/_Project/Bootstrap/Demo/FloraRocksModularKit.cs`、`Assets/_Project/Bootstrap/Tests/EditMode/FloraRocksModularKitTests.cs`
  - 掛接：`CropFieldView.cs`、`ForestFloor.cs`、`GrassField.cs`、`LandformFeatureView.cs`
  - （共用的 `AssetOverrideTableBuilder.cs` 僅在最後整合階段由單一索引補丁統一合入，避免與其他 Agent 衝突）
- **驗收門檻**：通過 `QA-G1`～`QA-G5`，並產出「春夏秋冬 × 苔/雪/沙」Triplanar 切換對比圖。

### AG-02｜世界建築、聚落工坊與地城牆體（`WorldArt` + `Ateliers` + `VehicleStructures`）
- **任務目標**：將聚落建築、工坊與載具整備棚標準化為 Track A 模數化套件，對齊 10 區域 × 15 時代風格。
- **拆件與策略**：
  - 建築主體拆為標準模數（地基、牆段、轉角柱、屋頂、門廊），確保拼接無縫與 `+Z` 入口淨空。
  - 工坊（`objects_ateliers_v5`）與整備棚（`objects_vehicle_structures_v4`）採「統一地基骨架＋機能槽位（熔爐、車床、吊臂、招牌、頂棚）」。
  - 共用 `objects_landmarks_modular` 的 15 時代調色與頂飾語彙。
- **本機 C# 檔案所有權**：
  - 新增：`Assets/_Project/Bootstrap/Demo/SettlementModularKit.cs`、`Assets/_Project/Bootstrap/Tests/EditMode/SettlementModularKitTests.cs`
  - 掛接：`ArchitectureMeshes.cs`（與 `.Factory.cs`、`.Walls.cs`）、`DungeonView.cs`、`DungeonDressing.cs`
- **驗收門檻**：通過 `QA-G1`～`QA-G5`，驗證 10 區域 × 代表時代（原始/中世紀/蒸汽/未來）拼裝無穿模與懸空。

### AG-03｜武器、防具與場域工具（`Gear` + `Hafted` + `Tools`）
- **任務目標**：建立裝備與長柄工具的標準接點模組系統，取代大量重複整件模型。
- **拆件與策略**：
  - 近戰武器與長柄工具（`objects_hafted`、`objects_*_tools_supplement`）拆為 `Grip（握柄）` × `Guard/Collar（護手/箍環）` × `Head/Blade（刃身/工具頭）`，所有接點對齊 `Socket_Weapon_R/L` 基準原點。
  - 裝備防具（`Gear_v14`）維持部位 Hero Core（頭/身/手/腿/飾品），透過材質稀有度與附魔 Emissive 參數擴展階級外觀。
- **本機 C# 檔案所有權**：
  - 新增：`Assets/_Project/Bootstrap/Demo/GearModularKit.cs`、`Assets/_Project/Bootstrap/Tests/EditMode/GearModularKitTests.cs`
  - 掛接：`GearMeshes.cs`（`.Parts.cs` / `.Arms.cs` / `.TierSilhouettes.cs`）、`GearLooks.cs`、`GearNpcFitting.cs`
- **驗收門檻**：通過 `QA-G1`～`QA-G5`，在 `PaperdollPreview` 與角色手持測試中零手部穿模與軸向翻轉。

### AG-04｜載具與艦隊（`Vehicle` + `Expansion` + `Livery` + `Fleet`）
- **任務目標**：守住載具與艦隊的工業剪影品質，將輪組、推進器、掛載模組與塗裝完全資料驅動化。
- **拆件與策略**：
  - 車體與船殼固定為不可程序化拆毀的 **Track B Hero Core**。
  - 輪胎/履帶/浮空引擎、貨架、砲塔與擴充件（`objects_vehicle_expansion_v5`）走標準 Socket 掛點。
  - 全部塗裝收斂為 `objects_vehicle_livery_v3` 對應的 `MaterialPropertyBlock` / 貼花層。
- **本機 C# 檔案所有權**：
  - 新增：`Assets/_Project/Bootstrap/Demo/VehicleModularKit.cs`、`Assets/_Project/Bootstrap/Tests/EditMode/VehicleModularKitTests.cs`
  - 掛接：`ObjectCatalog.cs`、`ObjectLooks.cs`（僅限 Vehicle 類別路由）
- **驗收門檻**：通過 `QA-G1`～`QA-G5`，輪軸/推進器對位誤差 <= 0.01 m，Livery 切換零材質複製。

### AG-05｜室內家具、容器、機械裝置與小道具（`Furniture` + `Vessel` + `Lamp` + `Machine` + `Device` + `Items`）
- **任務目標**：依視覺權重分流大量室內與工業物件，兼顧畫面豐富度與效能。
- **拆件與策略**：
  - `objects_machine`、`objects_device`、`objects_furniture`、`objects_lamp`：走 Track A 2–3 段模組（框體/底座＋面板/燈罩＋動態指示燈 Emissive）。
  - `objects_vessel`：走輕量參數變形（高度/寬度/材質釉色微調）。
  - `objects_soft`、`objects_document`、`Items_v3`、`Objects_Models_A7_F8`：不拆模型，維持低面數靜態資產池，改由桌面/貨架群聚擺放規則驅動。
- **本機 C# 檔案所有權**：
  - 新增：`Assets/_Project/Bootstrap/Demo/PropModularKit.cs`、`Assets/_Project/Bootstrap/Tests/EditMode/PropModularKitTests.cs`
  - 掛接：`ObjectMeshes.cs`、`ItemMeshes.cs`、`PropMeshes.cs`
- **驗收門檻**：通過 `QA-G1`～`QA-G5`，確認室內多物件場景 Draw Call 持平或下降。

### AG-06｜生活動線語法、環境生物與雕像／NPC（`LifeFlow` + `BackgroundCreatures` + `Figure` + `NPC`）
- **任務目標**：將 `LifeFlow_v5` 提升為跨模組場景佈局語法層，並鎖定人形／環境生物的保護邊界。
- **拆件與策略**：
  - `LifeFlow_v1`–`v5`：轉為 JSON 場景群組語法（定義工坊、市集、營地如何自動組合 AG-02 建築＋AG-05 家具道具＋NPC 互動點）。
  - `BackgroundCreatures_*`：模型保持固定低面數精雕＋VAT 動畫，程序化僅控管 Boids 群聚、移動路徑與體型微調。
  - `objects_figure`、`NPC_BlackHole_v2`：嚴禁程序化幾何建模，僅允許底座、塗裝材質與配件槽位覆寫（聚落一般 NPC 維持既有機制 `NpcMeshes`）。
- **本機 C# 檔案所有權**：
  - 新增：`Assets/_Project/Bootstrap/Demo/LifeFlowGrammarAssembler.cs`、`Assets/_Project/Bootstrap/Tests/EditMode/LifeFlowGrammarTests.cs`
  - 掛接：`PopulaceView.cs`、`RoadCampNpcView.cs`、`ResidentStride.cs`
- **驗收門檻**：通過 `QA-G2`、`QA-G3`、`QA-G5`，驗證生態動線與互動點無阻擋。

## 五、整合與合流 SOP（避免多 Agent 衝突）

1. **獨立開發階段（雲端＋本機分支隔離）**：
   - 每個 Agent 僅能寫入自己對應的 `cosmos_chimera_forge/objects/objects_*_modular/` 雲端目錄與上表分配的本機檔案。
   - **禁止**多個 Agent 同時修改 `AssetOverrideTableBuilder.cs`、`ObjectKitTableBuilder.cs` 或 `docs/forge-handoff.md`。
2. **單一索引合流（Integration Pass）**：
   - 當任一 Agent 通過 `QA-G1`～`QA-G5` 並由人工確認 `qa_previews/*_before_after.png` 美術無退步後，再由整合步驟將其目錄索引加入 `AssetOverrideTableBuilder.cs`／`ObjectKitTableBuilder.cs`（參照 `IndexModularLandmarks(...)` 寫法）。
3. **本機回歸測試與交接**：
   - 於 Unity Editor 執行 EditMode 全套測試（含既有測試＋新建 `*ModularKitTests`）及實機截圖抽驗。
   - 更新 `docs/forge-handoff.md` 與雲端 `GAME_SYNC_HANDOFF.md`，記錄已簽收的 `*_modular/` 版本，並維持原有程序化目錄完整可追溯。

## 六、派發給個別 Agent 的標準提示詞範本

開啟獨立 Agent 時，可直接貼上以下範本並填入代號（例如 `AG-01`）：

> 請依 `docs/roadmap/objects-modular-migration-plan.md` 執行 **[AG-0X]** 任務。
> 1. 雲端唯讀來源：`<來源目錄>`，**嚴禁修改或覆蓋原有程序化版本**。
> 2. 雲端新輸出全部建立於 `cosmos_chimera_forge/objects/<對應 _modular 目錄>/`（含 `modules/`、`samples/`、`qa_previews/`、`unity/`、`*_spec.json`、`README.md`）。
> 3. 必須產出同鏡位 `#D8D2C5` 背景的 Before/After 對比圖並逐項回報 `QA-G1`～`QA-G5` 結果，確保美術品質不退步。
> 4. 本機 `@Localwlchang` 端僅修改該任務卡指定的 C# 與 EditMode 測試檔，保留缺件自動 Fallback 機制，勿更動其他 Agent 檔案與共用 Builder。
