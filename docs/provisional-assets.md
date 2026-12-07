# 臨時性資產清單（Provisional Assets）

本文件記錄自 `cosmos_chimera_forge` 整合進遊戲的「暫時採用（`provisional`）」資產與其替代狀態。定稿資產通過驗收後，依 `docs/design/art-asset-pipeline.md` 取代之。

## 1. 3D 角色模型（已整合）

來源為 `cosmos_chimera_forge/Art/_incoming/mdl-20261109-f048-1847-*`（`model-rig@4.3.0`，均標記 `provisional`）：

| 角色 ID | 顯示名稱 | 來源任務 | 資產路徑 | 狀態 |
|---|---|---|---|---|
| `chr_amemori_sumiha` | 雨森澄羽 | `mdl-20261109-f048-1847-chr_1286_1855` | `Assets/_Project/Art/Characters/chr_amemori_sumiha/` | 暫時採用（已接入 `CharacterModelTable`） |
| `chr_roen` | 羅恩 | `mdl-20261109-f048-1847-chr_3d04` | `Assets/_Project/Art/Characters/chr_roen/` | 暫時採用（已接入 `CharacterModelTable`） |
| `chr_yeh_chengxi` | 葉承熙 | `mdl-20261109-f048-1847-chr_1286` | `Assets/_Project/Art/Characters/chr_yeh_chengxi/` | 暫時採用（已接入 `CharacterModelTable`） |

- 每位角色包含：`.fbx` / `.glb` 模型、32 支 `.fbx` 動作、`Model/rig_spec.json`、`Anim/anim_spec.json`、`manifest.json`、立繪概念圖。
- Unity 整合產物：`Anim/<char_id>.controller`、`<char_id>_Provisional.prefab`、`Assets/_Project/Art/Characters/CharacterModelTable.asset`。
- 由 `Cosmimera.Bootstrap.Demo.CharacterModelTableBuilder.Build`（選單 `COSMIMERA/Build Provisional Character Assets`）產生，並在 `Demo.unity` 大廳提供切換（含退回佔位膠囊選項）。
- `PlanetRig.Build` 支援選用 `characterModelPrefab`，透過 `CharacterAnimatorDriver` 依 `SphericalCharacter` 切向速度與落地狀態驅動 `Idle` / `Walk` / `Run` / `Jump`。

## 2. 宙獸（已接入 `CreatureModelTable` 與 `GlbCreatureViewFactory`）

- 舊日線「鏡環天鷺」2D 概念立繪（`cr-20261107-4a9a-2022`）已自 `starter_sun_line/` 搬移至 `Assets/_Project/Art/Creatures/line_light_mirraheron/`。
- 自 Drive `cosmos_chimera_forge/creatures/` 匯入 4 條演化線 × 4 型態（共 16 個 `.glb`，`form1..4` 對應 `juvenile`/`adolescent`/`adult`/`overload`）：
  - `Assets/_Project/Art/Creatures/starter_sun_line/<stage>/Model/ch_starter_sun_line_model_form<1..4>.glb`
  - `Assets/_Project/Art/Creatures/starter_moon_line/<stage>/Model/ch_starter_moon_line_model_form<1..4>.glb`
  - `Assets/_Project/Art/Creatures/starter_star_line/<stage>/Model/ch_starter_star_line_model_form<1..4>.glb`
  - `Assets/_Project/Art/Creatures/line_fire_runepanda/<stage>/Model/ch_line_fire_runepanda_model_form<1..4>.glb`
- 由 `Cosmimera.Bootstrap.Demo.CreatureModelTableBuilder.Build`（選單 `COSMIMERA/Build Creature Model Table`）產生 `Assets/_Project/Bootstrap/Demo/CreatureModelTable.asset`，並透過 `GlbCreatureViewFactory`（`RunSession` 與大廳 `PaperdollPreview` 共用，`PlayableGraph` 驅動骨架動畫，缺漏物種自動回退 `ProceduralCreatureViewFactory`）於實機顯示。

## 3. 招式 VFX（已接入 `MoveVfxTable` 與 `MoveVfxPlayer`）

- 自 Drive `cosmos_chimera_forge/moves/` 匯入新御三家 6 招專屬招式資產（各含 `*_vfx.fbx`、`*_spec.json`、`*_manifest.json`，原檔經 Blender 5.2 以 `FBX_SCALE_UNITS` 重新匯出以補齊 Unity `FBXImporter` 所需標準 FBX 7.4 檔尾）：
  - `Assets/_Project/Art/VFX/light/light_wheatfield_foxfire/`、`light/light_nine_rose_helios/`
  - `Assets/_Project/Art/VFX/shadow/shadow_boa_devour/`、`shadow/shadow_ouroboros_eclipse/`
  - `Assets/_Project/Art/VFX/thunder/thunder_b612_starfall/`、`thunder/thunder_airavata_astral_storm/`
- 由 `Cosmimera.Bootstrap.Demo.MoveVfxTableBuilder.Build`（選單 `COSMIMERA/Build Move VFX Table`）產生 `Assets/_Project/Bootstrap/Demo/MoveVfxTable.asset`，並透過 `MoveVfxPlayer` 物件池掛載於 `CombatFeedback.ShowCast`（依施放者體型與 Plus Move 縮放，對齊星球切線座標，其餘招式回退 `SpawnPulse`）。
