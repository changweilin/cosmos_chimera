# P1 星球垂直切片

**出口條件**：在 R=640 m 程序化星球上以第三/第一人稱行走、跳躍、繞星球一圈回到原點；LOD 無裂縫；卡通渲染達到目標畫風雛形；60 fps @ 目標 PC，並每階段在 Steam Deck 實機量一次（目標 30 fps 以上）。
讀：`../architecture/planet-tech.md`、`../decisions/ADR-0001-cube-sphere.md`

| ID | 項目 | 驗收條件 | 狀態 |
|---|---|---|---|
| P1-01 | `PlanetConfig`、`PlanetFrame`（up/east/north）、方向↔座標轉換 | 單元測試：任一點三軸正交且 up 指離球心 | 🟦 |
| P1-02 | Cube-sphere 四叉樹 + 等面積映射 + LOD 分裂/合併 | 繞行一圈無裂縫、無跳變（錄影檢查） | 🟦 |
| P1-03 | 區塊網格生成（Jobs + Burst）、附近區塊 MeshCollider | 主執行緒每幀 < 2 ms；碰撞只存在 ~128 m 內 | ✅ |
| P1-04 | 高度函數 `height(dir)`：多層 3D 噪聲（暫不接真實地圖） | 快照測試；同 seed 同結果 | 🟦 |
| P1-05 | 球面角色控制器（Rigidbody 自訂重力、坡度、跳躍）+ Cinemachine 第三/第一人稱 | 在極點與面交界處行走無抖動、無翻轉 | 🟨 |
| P1-06 | 導航原型：局部 NavMesh vs steering（回答 Q-T1） | 比較報告 + 決定寫入 planet-tech.md | ✅ |
| P1-07 | URP 卡通著色（地形/角色）、角色反向外殼描邊、大氣霧 | 美術比對參考截圖通過 | 🟦 |
| P1-08 | 天空：日夜循環 + 星海 skybox（與大廳共用） | 日夜轉換無接縫 | 🟦 |
| P1-09 | 草/植被 GPU instancing + 風場 | 10 萬株草 60 fps | 🟨 |
| P1-10 | 不同 R（320/640/1280）參數切換測試 | 三種尺寸皆可繞行，地平線符合公式 | ✅ |
| P1-11 | 地形材質混合＋程式生成筆觸貼圖（`design/vision.md#美術投資` 第 2 項）：`StrokeTexture`（r 筆觸／g 長紋／b 顆粒，可拼接）、`CosmiBiome.hlsl` 三平面取樣；草地雙色筆觸、沙紋、岩面鑿痕與裂紋、雪堆、草與岩之間的裸土帶 | 測試台截圖由使用者挑選（Q-V15：用「後」）；草與地面同一筆觸場；`_StrokeStrength` 0 時無筆觸 | ✅ |
| P1-12 | GPU instancing 植被：草海密度 ×10（第 1 項）＋花海。已做（`GrassField`）：14 m 內加一圈密草（每格 16² 叢 × 30 葉，約 ×10 葉片／m²，只在近處花這個成本）；花海遮罩（約 80 m 一片、佔開闊草地約三分之一）內把基本草叢換成花叢、近圈草變稀，地形在同一遮罩上點染花色讓 30 m 外仍看得到花海；星球花色與強度依季節（`PlanetLook.Meadow`，春 1／夏 0.75／秋 0.3／冬 0）。未驗：Steam Deck 幀率（最壞約 2.5–3 M 草頂點） | Steam Deck 800p ≥ 30 fps；截圖驗收 | 🟨 |
| P1-13 | 水面：岸邊泡沫、折射、焦散（第 3 項）；風浪與浪花（`design/planet-world.md#海浪`：浪向＝風向、浪高 ∝ 風²、白頭浪、岸邊碎浪） | 風浪＋浪花已完成：`SeaWavesTests`（浪高 ∝ 風²、深水波速順風、轉向不跳）；截圖 `Logs/sea-{calm,gale,gale-cliff}.png`（`SeaCaptureTests`，`COSMIMERA_CAPTURE=1`）；折射＋焦散已做（`planet-world.md#海浪` 現行實作；Deck 無深度／不透明貼圖退回未折射水面，焦散不需貼圖）：截圖 `Logs/sea-{shallows,shore,deep}{,-norefract,-nodepth}.png`、`sea-water-<星球>.png`、`sea-shallows-gale.png` 待使用者挑 | 🟨 |
| P1-14 | 體積霧與光束（第 4 項）。已做：高度霧（`CosmiVolumetric.hlsl`，球面海拔衰減、谷地濃山脊清，掛在 `CosmiAtmosphere()`）＋光束 pass（`VolumetricAtmosphere`／`VolumetricShafts.shader`：低解析度沿視線步進主光陰影圖與雲影，beginCameraRendering 注入，潛水時讓給 `UnderwaterView`）；霧的濃度／高度／色調由有效天氣 `FogMedium.FromWeather`（沙、灰、孢子等染色並染地平線）；品質檔 Off／Deck／PC | 截圖驗收（`Logs/volfog-*.png`，`VolumetricCaptureTests`，`COSMIMERA_CAPTURE=1`）；Steam Deck ≥ 30 fps 未量 | 🟦 |
| P1-15 | 遠景 LOD／impostor（第 5 項）：`FarScenery` 把 90 m 外到霧裡（≤ 260 m）的樹／大岩／石柱／晶簇合併成低面數輪廓分塊網格（`FarSceneryMeshes`，每物件 10–42 面，每幀最多建 2 塊），`ToonScenery` `_FarFade` 在近景範圍與外緣縮回地面；建築原本就全星球常駐（`SettlementView`） | 90 m 外仍看得到樹與建築輪廓；截圖驗收（`Logs/geology-*-far{,-before}.png`）；Steam Deck 幀率未量 | ✅ |
| P1-16 | 匯入美術模型與貼圖取代程序網格（第 6 項；`design/art-asset-pipeline.md`，3D 工具選型已移交其他專案）。已做：`IAssetMeshProvider`／`AssetOverrideTable`／`AssetOverrideTableBuilder` 索引全部 144 個 `Art/WorldProps/` GLB（6 域含 `_lod1`），全部 6 域均已接線至執行期表現層（`ScatterField`、`CropFieldView`、`LandmarkView`、`SettlementView`、`DungeonDressing.TryInstantiateWallKit`＋`RunSession.Trial`、`CreatureGearAttachments.Mount`＋`PaperdollPreview`），保留規則層碰撞與無覆寫時的程序化 fallback，`AssetOverrideTableTests` 9/9 通過；待實機截圖與逐類美術驗收 | 逐類資產驗收 | 🟦 |
| P1-17 | 程序化器物外觀（`design/gear-looks.md`）：a 規則層 `GearLooks.Sample`；b 背包逐件實例＋外觀 seed 存檔遷移；c 佔位網格（NPC 穿戴、紙娃娃、虛擬大手、場景擺設）；d 格擋護盾特徵與宙獸飾品掛飾；e 手工部件庫（隨 P1-16，7 槽 GLB 已索引並接入 `CreatureGearAttachments.Mount`／`PaperdollPreview`，保留程序化 fallback） | a 同 seed 同結果且各軸可辨的 EditMode 測試；c 起截圖驗收 | 🟦（c 程序化裝備美術 ✅，a v5 快照 🟨） |
| P1-18 | 程序化地形與場景物件打磨：岩石造型擴充、樹種擴充、懸崖岩面、河床（卵石、沙洲、濕岸）。已做：樹種（樺、柳、松、棕櫚）、岩石造型（岩堆、板岩片、砂岩層、卵石堆、溶溝），河床（`../design/planet-world.md#河床`）、懸崖岩面（`#懸崖`） | 同 seed 同結果；測試台截圖由使用者挑選 | 🟨 |
| P1-19 | 程序化生活器物（`design/everyday-objects.md`、ADR-0016）：a 規則層 `ObjectLooks.Sample`＋105 個功能槽目錄（已完成）；b forge 部件產生器先導：鋤、鎚、十字鎬、通訊器、遊戲機、時計、桶、罐、木箱 × 8 時代（已交付，待挑截圖）；第二批家具 7、燈具 6、柄具 8、容器 8，第三批文件 7、軟件 7、工坊機械 7、3C 8，第四批載具 8、塑像 4、其餘機械 7、樂器與學術殼體器 8、柄具 6、容器 5（已交付，105 個功能槽全部到齊；待挑截圖）；c 執行期組裝與共用卡通材質（`ObjectKitTable`＋`ObjectMeshes`，已接線，`ObjectLineupTests` 105 張 `Logs/objects-runtime-*.png` 已產出待挑）；d NPC 職業道具取代 `NpcMeshes` 道具（已接線；待挑截圖 `Logs/npc-roles-*.png`）；e 聚落擺設點佈點（已接線：規則層 `PropPlanner`＋`WorldObjects` 落地容器擋路可破壞、`SettlementPropView`；待重現性審查與挑截圖 `Logs/settlement-props-*.png`）；f `DungeonDressing.Props` 併入（已接線；待挑截圖 `Logs/dungeon-*.png`）；g P3-17 載具與野外機械改用本系統外觀（已接線並通過 `FieldSpecimenTests.Vehicles_and_field_machines_use_the_part_kits`）；h 變體依圓潤度／裝飾量排序與毀損版底型（Q-A43／Q-A44，已通過 `ObjectKitImportTests` 與 `ObjectLineupTests` 105 張截圖驗證） | a 同 seed 同結果、範圍與時代錯置不變式的 EditMode 測試＋快照；b 起截圖驗收 | 🟨 |
| P1-20 | 同資源畫質提升（`design/vision.md#美術投資` 第 7 項）：A HDR 調色依星球×時段×天氣、B 賽璐璐著色（陰影帶色、交界暖帶、兩色環境光）、C Deck FXAA、D 描邊配色與距離 | 三畫風同場景截圖＋賽璐璐前／後截圖由使用者挑；Deck 幀時間除 C 外不增加 | 🟦 |
| P1-21 | [地形美術優化表](terrain-art.md) 01 冰晶星凍土 | 同 seed、同鏡位比較冰河近遠景與冰斗日照，記錄模型及完成時間 | ✅ |
| P1-22 | [冰河天氣](terrain-art.md#ice-02) | 八種基礎天氣預設、鑽石塵及退雪截圖，對照同幀地表材質 | ✅ |
| P1-23 | [搖籃星地表](terrain-art.md#cradle-03) | 固定種子的五種地表同幀近遠景對照、日照週期、四季地表配色及天氣模擬 | ✅ |
