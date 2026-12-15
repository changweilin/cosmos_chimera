# 臨時性資產清單與退場閘門（Provisional Assets — P7-09）

本文件記錄自 `cosmos_chimera_forge` 整合進遊戲的「暫時採用（`provisional`）」資產清點與退場結果。自動化閘門由 `Cosmimera.Lobby.ProvisionalGateEvaluator` 與 EditMode 測試 `ProvisionalAssetGateTests` 持續驗證，確保無漏接佔位膠囊／方塊。

## 總結狀態（2026-12-15 清點）

| 類別 | 規模與覆蓋率 | 退場狀態 | 載入／表現方式 |
|---|---|---|---|
| 主角 3D 模型（3 名） | `3 / 3`（100%）已替換為 ADR-0013 MPFB＋Blender ACG 模型 | **已退場**（`isProvisional = false`） | `CharacterModelTable.asset`（`ACG/<char_id>_acg.fbx`） |
| 宙獸 3D GLB | `144` 演化線 × 4 階 = `576` GLB；現行 `GameDatabase` `39 / 39` 線（100%）覆蓋 | **已退場** | `CreatureModelTable.asset`（16 常駐）＋`AssetStreamingCatalog.asset`／`OnDemandAssetLoader` 分包按需載入 |
| 主動招式 VFX | `269` 招式 FBX；現行戰鬥 `MoveDef` `236 / 236` 招（100%）覆蓋；另含 `114` 被動技 VFX | **已退場** | `MoveVfxTable.asset`（6 常駐）＋`AssetStreamingCatalog.asset`／`OnDemandAssetLoader` 分包按需載入 |
| 生活主動技 VFX（`fu_move_*`） | `40` 招生活技 | **核准沿用程序化** | `CombatFeedback` 球面光環／脈衝特效 |
| 路人 NPC／試煉主／黑洞黨領導 | 聚落 15 種族路人、地形試煉主、黑洞黨領導 | **核准沿用程序化** | `NpcMeshes` 程序化角色網格（依 `docs/design/art-asset-pipeline.md` 規格） |

---

## 1. 主角 3D 模型（已退場）

三位主角的舊 `model-rig@4.3.0` 暫時模型已全面由 ADR-0013（Blender 5.2＋MPFB）日系 ACG 模型（`ACG/<char_id>_acg.fbx`）取代，`CharacterModelTable.asset` 全數改為 `isProvisional: false`：

| 角色 ID | 顯示名稱 | 現行模型來源 | 資產路徑 | 狀態 |
|---|---|---|---|---|
| `chr_amemori_sumiha` | 雨森澄羽 | ADR-0013 `ACG/chr_amemori_sumiha_acg.fbx` | `Assets/_Project/Art/Characters/chr_amemori_sumiha/` | **已退場**（ACG 定案） |
| `chr_roen` | 羅恩 | ADR-0013 `ACG/chr_roen_acg.fbx` | `Assets/_Project/Art/Characters/chr_roen/` | **已退場**（ACG 定案） |
| `chr_yeh_chengxi` | 葉承熙 | ADR-0013 `ACG/chr_yeh_chengxi_acg.fbx` | `Assets/_Project/Art/Characters/chr_yeh_chengxi/` | **已退場**（ACG 定案） |

- `CharacterModelTableBuilder.Build` 會在偵測到 `ACG/<char_id>_acg.fbx` 時自動設 `isProvisional = false`；原有 prefab GUID 保持不變以避免場景參考斷裂。

## 2. 宙獸 GLB（全目錄 144 線 / 576 GLB 已接入分包按需載入）

- `Assets/_Project/Art/Creatures/` 共收錄 **144 條去重演化線 × 4 型態（`juvenile`／`adolescent`／`adult`／`overload`）= 576 個 `.glb`**（含全部 39 條現行 `GameDatabase` 演化線與 105 條擴充目錄演化線；`line_fire_runepanda` 與 `ch_line_fire_runepanda` 正規化後自動去重）。
- 16 個核心御三家／示範型態保留於 `Assets/_Project/Bootstrap/Demo/CreatureModelTable.asset` 作為常駐快取；全目錄 576 GLB 透過無硬參照索引 `Assets/_Project/Bootstrap/Demo/AssetStreamingCatalog.asset`（`AssetStreamingCatalogBuilder.Build`）以**每條演化線 1 個 LZ4 AssetBundle**（`creatures/<line_id>.bundle`）分包，由 `OnDemandAssetLoader` 配合 `AssetResidencyTracker` 按需載入與 LRU 淘汰。
- 舊日線「鏡環天鷺」2D 概念圖資料夾（`Assets/_Project/Art/Creatures/line_light_mirraheron/`）非可遊玩物種，保留作歷史封存，不列入遊戲資料庫。

## 3. 招式 VFX（全目錄 269 招已接入分包按需載入）

- `Assets/_Project/Art/VFX/Moves/` 共收錄 **269 招主動技 `*_vfx.fbx`**，覆蓋現行 `GameDatabase` 全數 **236 / 236 招戰鬥主動技（100%）**；另 `Assets/_Project/Art/VFX/Passives/` 收錄 **114 支被動技 VFX**。
- 6 招御三家代表招保留於 `Assets/_Project/Bootstrap/Demo/MoveVfxTable.asset`；全目錄 269 招透過 `AssetStreamingCatalog.asset` 以**每招 1 個 LZ4 AssetBundle**（`vfx/<move_id>.bundle`）分包，由 `OnDemandAssetLoader` 與 `MoveVfxPlayer` 按需載入與淘汰。
- 40 招 `fu_move_*` 生活主動技明確定案沿用 `CombatFeedback` 程序化特效（非戰鬥招式）。

## 4. 核准沿用程序化外觀項目

- **路人 NPC、試煉主、黑洞黨領導**：依 `docs/design/art-asset-pipeline.md` 規格沿用程序化 `NpcMeshes`（15 種族＋職業道具），不屬於佔位膠囊／方塊。
- **未實裝外部美術之環境道具**：由 `ProceduralCreatureViewFactory`／`WorldGen` 程序化幾何與 `AssetOverrideTable` 覆蓋機制處理，無裸露 Unity 預設白模膠囊或方塊。

## 5. 自動化退場閘門

- `Assets/_Project/Features/Lobby/Api/AssetBundlePartitioner.cs`：`ProvisionalGateEvaluator.Evaluate(...)`。
- `Assets/_Project/Bootstrap/Tests/EditMode/AssetStreamingAndProvisionalGateTests.cs`：每次 EditMode 測試自動驗證 `CharacterModelTable` 零 `isProvisional`、`GameDatabase` 全數宙獸演化線（39/39）與全數戰鬥主動技（236/236）皆已在 `AssetStreamingCatalog` 完成索引。
