# Drive `cosmos_chimera_forge` 雙向對接窗口

- **最後同步日期**：2026-12-28（雙向溝通已遷移至 **`gemini-local-mcp`**；舊版 `game_inbox.json`／`forge_outbox.json` 已停用並封存至 Drive `cosmos_chimera_forge backup/deprecated_inbox_outbox_20261228/`。先前基準：`game_base_commit: 866d5f14`／rev 87 簽收完成、`7953e781` 正規化 121 支 VFX FBX 根旋轉、`f2e304a9` 合入 P5-07 v4、`866d5f14` 同步 rev 62 穿模修復＋`style05/` 優先索引）
- **雲端 ⇄ 本地溝通通道**：**`gemini-local-mcp`**（取代舊版 `game_inbox.json` 與 `forge_outbox.json`）
- **Drive 交接窗口**：`GAME_SYNC_HANDOFF.md`（Google Doc，File ID：`10QzLpZyplkg2gYtYlzfovEMruHKT2ugPv47zDxqWT-A`，[開啟檔案](https://docs.google.com/document/d/10QzLpZyplkg2gYtYlzfovEMruHKT2ugPv47zDxqWT-A/edit)）
- **本專案職責邊界**：本專案維護 Unity 規則層、骨架／Animator／Socket 契約、`Data/` 與實機匯入；Drive 端維護角色／宙獸／招式模型、立繪、動作預覽與 QA。

## 一、Drive 核心資源與規範索引

| 名稱 | File / Folder ID | 用途 | 連結 |
|---|---|---|---|
| `cosmos_chimera_forge/` | `1AQR7UfEk7lL85rHHiZTK9PBOHc4GcEC0` | Drive 專案根目錄 | [開啟](https://drive.google.com/drive/folders/1AQR7UfEk7lL85rHHiZTK9PBOHc4GcEC0) |
| `cosmos_chimera_forge backup/` | `166t1Srpn8VzNK8ocIR3VvEvTErQE2fit` | 舊版資產與歷史備份區 | [開啟](https://drive.google.com/drive/folders/166t1Srpn8VzNK8ocIR3VvEvTErQE2fit) |
| `GAME_SYNC_HANDOFF.md` | `10QzLpZyplkg2gYtYlzfovEMruHKT2ugPv47zDxqWT-A` | Drive 端雙向交接窗口（Google Doc；勿以純文字 `gdrive mutate update` 覆蓋以免破壞格式） | [開啟](https://docs.google.com/document/d/10QzLpZyplkg2gYtYlzfovEMruHKT2ugPv47zDxqWT-A/edit) |
| `_game_specs/` | `1OJCpQSK8zIM6heO9WMP45j-1Vw8GE53h` | 遊戲端唯讀規格 SSOT 快照（24 schemas + 2 anim JSON + 26 design docs，基準 `170c2e9d`） | [開啟](https://drive.google.com/drive/folders/1OJCpQSK8zIM6heO9WMP45j-1Vw8GE53h) |
| `CLOUD_AGENT_PLAN.md` | `16e5UPrfd3v2ttGRUKOmt6MjxDplgN7Nt` | 雲端 Agent 漸進式揭露 L0 總入口計畫（路由表＋全域契約） | [開啟](https://drive.google.com/file/d/16e5UPrfd3v2ttGRUKOmt6MjxDplgN7Nt/view) |
| `_cloud_plan/` | `1J4ZRlI9wk_Fd0WloJD7ovocs0PZrhDiL` | 雲端 Agent L1 五軌子計畫目錄（`00_sync_prereqs`～`04_lore_l10n_data`） | [開啟](https://drive.google.com/drive/folders/1J4ZRlI9wk_Fd0WloJD7ovocs0PZrhDiL) |
| `DIRECTORY.md` | `1sIl3kDjMX-06AMSYLmfds39MRx58uY2ui0jsvDDhgrQ` | 單一管線扁平化目錄結構規範 | [開啟](https://docs.google.com/document/d/1sIl3kDjMX-06AMSYLmfds39MRx58uY2ui0jsvDDhgrQ/edit) |
| `FILE_NAMING_CONTRACT.md` | `14szX8nNm5v8HFiSKKt1KgaMu6AZur22bk9aM9UHlJn8` | 個別 ID 目錄檔案命名契約（無版本／管線詞綴，保留 `form1..4`） | [開啟](https://docs.google.com/document/d/14szX8nNm5v8HFiSKKt1KgaMu6AZur22bk9aM9UHlJn8/edit) |
| `AGENT_QUICKSTART.md` | `15GI1fYOd_cgHp2T7OQFfv33-NpAfoOdmBXEehWgLMKc` | Drive 端 AI Agent 快速執行指南 | [開啟](https://docs.google.com/document/d/15GI1fYOd_cgHp2T7OQFfv33-NpAfoOdmBXEehWgLMKc/edit) |
| 御三家歷史交接文件（2026-12-03） | `1oCVs5J3hxELQNd1LAGTALr_W1UI0_nEjN9XikWDg2HA` | 新御三家重構、火系補位與 6 招專屬招式定案 | [開啟](https://docs.google.com/document/d/1oCVs5J3hxELQNd1LAGTALr_W1UI0_nEjN9XikWDg2HA/edit) |
| 宙獸 3D 模型六維評分總表 | `1bsCUkSemeMyiY4BPQGvSxJuU-mU9pec-CLoV96p03Ro` | 全目錄 110 隻宙獸 / 440 模型評分主表 | [開啟](https://docs.google.com/spreadsheets/d/1bsCUkSemeMyiY4BPQGvSxJuU-mU9pec-CLoV96p03Ro/edit) |
| 招式 3D 動畫六維評分總表 | `1MgA96_w0V0r4JOybL8u8Tz3x9qoiaFsSDJ4yx6RnZGo` | 全目錄 347 招式評分主表 | [開啟](https://docs.google.com/spreadsheets/d/1MgA96_w0V0r4JOybL8u8Tz3x9qoiaFsSDJ4yx6RnZGo/edit) |
| `moves/README_AGENT_INDEX.md` | `1g_UuntOnBEf9KX-u2fGexay19T_8jp_6HRwqqG5-B0c` | `moves/` v2.4.0 SSOT 與 361 目錄索引 | [開啟](https://docs.google.com/document/d/1g_UuntOnBEf9KX-u2fGexay19T_8jp_6HRwqqG5-B0c/edit) |
| `characters/.../全角色接手索引.md` | `1qbqYZBkfchdd741J4Oh-nuCV2oIsDicP` | 2026-12-07 角色修模與驗收狀態索引 | [開啟](https://drive.google.com/file/d/1qbqYZBkfchdd741J4Oh-nuCV2oIsDicP/view) |

## 二、雙向更新與拉取 SOP

1. **Drive → Game（拉取新資產）**：
   - 透過 **`gemini-local-mcp`** 與 Drive `GAME_SYNC_HANDOFF.md` 對接確認交付清單與 QA 狀態（不再讀寫 `forge_outbox.json`／`game_inbox.json`），確認資產符合單一管線命名契約（無中間子目錄、無 `_vN` 詞綴，宙獸分型態保留 `_form1..4`）且通過 QA（Grade A · P3）。
   - 下載落位至 `Assets/_Project/Art/Characters/<char_id>/`、`Assets/_Project/Art/Creatures/<line_id>/<stage>/` 或 `Assets/_Project/Art/VFX/<element>/<move_id>/`。
   - 若改動設計概念、`body_plan`、招式或關係表，同步更新 `Data/` 與 `docs/design/`，執行 `tools/validate-data` 與對應 Unity EditMode／PlayMode 測試，並透過 **`gemini-local-mcp`** 回報完成簽收與同步更新 Drive `GAME_SYNC_HANDOFF.md`（`10QzLpZyplkg2gYtYlzfovEMruHKT2ugPv47zDxqWT-A`）。
2. **Game → Drive（推送規格更新與派工）**：
   - 凡改動 `Data/character-anims/`、`Data/creature-grip-anims/`、Socket 掛點、Animator 參數、體型級距或元素／戰鬥演出需求，須於本檔更新摘要，同步 `_game_specs/`（唯讀 SSOT），並透過 **`gemini-local-mcp`** 通知雲端 Agent 與同步 Drive `GAME_SYNC_HANDOFF.md`（不再使用 `game_inbox.json`）。

## 三、最新批次（2026-12-07）雙方更新摘要

### A. Drive → Game（本次重點：新御三家重構＋單一管線精簡）

1. **新御三家定案（2026-12-03，《小王子》× 世界神話，方案 B｜日・光／月・影／星・雷，0% 主物種重複）**：
   - **日 `ch_starter_sun_line`（v7，光／成年副木）**：沙漠耳廓狐 × 東亞九尾妖狐（1→3→6→9 尾）× 金色麥田與玫瑰花瓣耳（84.3 分 A·P3，4 GLB + 4 GIF）。
   - **月 `ch_starter_moon_line`（v6，影／成年副水）**：沙漠黃金蟒 × 北歐塵世巨蟒／古埃及銜尾蛇 × 蛇吞象透視腹與開顎大嘴（84.3 分 A·P3，4 GLB + 4 GIF）。
   - **星 `ch_starter_star_line`（v5，雷／成年副土）**：非洲草原象 × 印度四牙雷雲白象艾拉瓦塔（2→2→4→4 牙）× 星夜紳士帽、金黃圍巾、金玫瑰與 B-612 火山（84.3 分 A·P3，4 GLB + 4 GIF）。
2. **舊線轉一般＆火系補位（2026-12-07 已依命名契約更名）**：
   - 舊御三家轉一般單屬性線：鏡環天鷺 → `ch_line_light_mirraheron`（光）、夜痕霜狼 → `ch_line_ice_frostwolf`（冰）、星蹄天驥 → `ch_line_wind_skyhoof`（風）。
   - 舊火狐 `ch_line_fire_runefox` 封存至 `creatures/_archive/` → 原位新建紅熊貓 `ch_line_fire_runepanda`（v8，85.8 分 A·P3，4 GLB + 4 GIF）。
3. **新御三家 6 招專屬招式（全 7 檔齊備，Grade A·P3，招式總表 Rows 343–348）**：
   - 日：`light_wheatfield_foxfire`（★2 陰攻 80 / 14.0 m 扇形）、`light_nine_rose_helios`（★3 陰攻 112 / 3.6 m 爆發）。
   - 月：`shadow_boa_devour`（★2 陽攻 85 / 4.2 m 突襲）、`shadow_ouroboros_eclipse`（★3 陰攻 115 / 3.8 m 坍縮）。
   - 星：`thunder_b612_starfall`（★2 陰攻 82 / 15.0 m 落雷）、`thunder_airavata_astral_storm`（★3 陽攻 114 / 3.6 m 雷暴）。
4. **單一管線扁平化＆角色修模現況（2026-12-07）**：
   - `creatures/`（110 隻 / 440 模型）與 `moves/`（361 目錄）已完成扁平化與無版本詞綴命名。
   - 角色（雨森澄羽、洛恩、葉澄汐、十名關主）仍在修模驗收迭代中（見 `全角色接手索引.md`），本專案暫維持 `provisional` 模型。
5. **✅ 本專案資料與資產遷移現況（2026-12-07 已完成規則資料／GLB／FBX 落位）**：
   - `Data/_catalog/`、`Data/_demo/` 與 `Assets/_Project/Data/` 已完成 `p2-08b-starters-v2-redesign` 批次遷移（6 招專屬招式＋16 隻新宙獸＋12 條演化邊＋三語名稱＋握持表），舊御三家 9 物種保留 ID 降轉一般線，`line_fire_runefox` 列入 `Data/retired-ids.txt` 並由 `line_fire_runepanda` 取代；`DevTestSaves` 與 `Data/TestSaves/*.json` 同步更新。
   - 16 個宙獸 `.glb` 已置入 `Assets/_Project/Art/Creatures/{starter_sun_line,starter_moon_line,starter_star_line,line_fire_runepanda}/<stage>/Model/`，6 招 VFX `.fbx`＋`spec`＋`manifest` 已置入 `Assets/_Project/Art/VFX/{light,shadow,thunder}/<move_id>/`（舊天鷺立繪搬移至 `line_light_mirraheron/`）。
   - 驗證：`tools/validate_data.py --root Data/_demo` 0 error／0 warning、`pytest tools/tests` 154 passed（151 subtests）、Unity `DataImporter` created 22 / updated 554、EditMode 相關套件 198/198 passed。**✅ P2-23 已完成接線（2026-12-07）**：`CreatureModelTable`（16 GLB）＋`GlbCreatureViewFactory` 與 `MoveVfxTable`（6 FBX）＋`MoveVfxPlayer` 已接入 `RunSession`／`CombatFeedback`／`PaperdollPreview`／`DemoGame`。

### B. Game → Drive（2026-11-29 ～ 2026-12-07）

1. **角色 158 動作＋36 Animator 參數＋實機骨架接線**（`c099fe95`、`4ffd72d4`、`62386ca1`）：
   - `Data/character-anims/character-anims.json`（catalog `v2.19.0`）擴至 158 支動作（含 7 支四向跳躍／翻滾）；`CharacterAnimatorDriver` 擴至 36 參數／38 狀態；`CharacterModelTableBuilder` 優先讀 `Model/<char_id>.glb`；`SpringBones.UsePlanet` 取球面重力；聚落 NPC／一般訓練家維持程序化 13 骨 `NpcMeshes`（不需 Drive 建模）。
   - **待 Drive 同步**：`characters/_prompts/skeleton_actions.md`（停在 2026-11-28）與 `AGENT_QUICKSTART.md`（仍寫 142 動作 / 16 參數）。
2. **宙獸本體無武器規範＋實機演出需求**（`c099fe95`、`5978dab8`、`f84589ee`、`406c1422`、`52e2c948`）：
   - `Data/creature-grip-anims/creature-grip-anims.json` 共 69 支動作（51 實裝、18 `unused: true`），嚴禁繪製武器／盾牌／虛擬大手（`Socket_Weapon_R/L` 僅留空掛點）。
   - 新增實機演出需求：`FieldUtility.Fly` 展翼抓舉滑翔（`GliderView`）、PLA 菁英 1.25×／BOSS 1.5×、Z-A 超載切換 `form4`、七神獸主線探索 `form3`／進戰 `form4`／孵化 `form1`。
   - **待 Drive 同步**：`creatures/_prompts/skeleton_actions.md`（停在 2026-11-28）。
3. **招式十元素化學＋Plus Move 視覺需求**（`40161eae`、`5978dab8`）：
   - 實機已上線十元素化學反應與 10 種異常粒子；招式需具清楚前搖辨識度（Z-A `windup_ms` 起算冷卻）、屬性主色明確及 Plus Move 強化放大空間。
4. **VFX FBX 7.4 檔尾與前向軸回報（`P2-23` 實機匯入發現）**：
   - 6 招 `*_vfx.fbx` 原檔由自製 Python FBX writer 輸出時缺少標準 163-byte FBX 7.4 檔尾（僅寫入 24 bytes 零值），導致 Unity `FBXImporter` 報 `File is corrupted`；遊戲端已透過 Blender 5.2 以 `apply_unit_scale=True, apply_scale_options="FBX_SCALE_UNITS", axis_forward="-Z", axis_up="Y"` 重新匯出補齊（`MoveVfxPlayer` 並補 +90° 朝向對齊 Blender `+X` 彈道至 Unity `+Z`）。建議 Drive 端後續 `01b_vfx` 腳本改經 Blender 匯出或補齊標準 FBX 7.4 檔尾。

## 四、交接追蹤表

| 日期 | 方向 | 項目 | 狀態 | 下一步 |
|---|---|---|---|---|
| 2026-12-03 | Drive → Game | 新御三家重構＋舊線轉一般＋火熊貓補位＋6 專屬招式＋16 GLB / 6 FBX | ✅ 已完成資料、匯入、P2-23 實機接線與 GPU 截圖驗收 | EditMode 10/10 與 PlayMode 19/19 全綠，`Logs/glb-lineup-*.png`／`Logs/vfx-peak-*.png` 目視確認貼地、材質與 +Z 前向無誤；後續為 `Demo.unity` 遊玩手感試玩 |
| 2026-12-07 | Drive → Game | 單一管線目錄扁平化與命名契約 | 已收悉對齊 | 後續匯入依 `FILE_NAMING_CONTRACT.md` 執行 |
| 2026-12-07 | Drive → Game | 主角與關主修模（`20261207_全角色接手備份`） | Drive 修模中 | 維持 `provisional` 模型，待驗收通過後替換 |
| 2026-12-07 | Game → Drive | 角色 158 動作／36 參數＋宙獸無武器／滑翔／七神獸＋招式化學＋VFX FBX 7.4 檔尾規格 | ✅ 已補推至 Drive（`GAME_SYNC_HANDOFF.md`＋`_game_specs/`） | `GAME_SYNC_HANDOFF.md` 已原地更新並上架 `_game_specs/` SSOT 規格包；待 Drive 端依此同步 `characters/_prompts/skeleton_actions.md`、`creatures/_prompts/skeleton_actions.md`、`AGENT_QUICKSTART.md` 與 `01b_vfx` FBX 7.4 檔尾 |
| 2026-12-10 | Game → Drive | 60 素人戰鬥家（30M/30F）＋40 黑洞黨隊員（4部門×10屬性，男女各半）＋5 領導主席 `prompt.md`＋12 反派宙獸線／14 招式 | ✅ 已同步 Drive（`_game_specs/design/trainer-battles.md`＋`GAME_SYNC_HANDOFF.md`） | 60 素人＋40 黑洞黨隊員維持遊戲端 `NpcMeshes` 程序化生成不需建模；待 Drive 端產出 5 位黑洞黨領導／主席與 `p5-13` 反派宙獸／招式 VFX |
| 2026-12-13 | Drive ↔ Game | 清理 Drive 17 份重複 `forge_outbox.json`（僅保留 `1qrF_E8B-zGzeEtpK-LM0bfNf0aNcEm-W`）；補收 `PA-25 rev 18`（接回 `SpecForTrainer` 性別／原型）、`PA-26 rev 5`（35 `GearKind`）、`P5-13-BLACK-HOLE-EXPANSION`（定案採用 19 線含舊淵古神章／綿羊／挽馬＋22 招 VFX）、`P5-14-CATALOG-130-AND-LOCOMOTION`（15 線含鐵砧裝甲犀牛與狐獴替換）；回覆 `AUD-05` 保留 `line_shadow_needlebat` | ✅ 已匯入、EditMode 624/624 全綠並回寫 `game_inbox.json` | 遊戲端待將 `Data/_incoming/p5-13-black-hole-19lines/`、`Data/_incoming/pa26/` 與 `line_metal_anvil_rhino` 轉入正式 `Data/_catalog/`；Forge 端依 `AUD-05` 補跑 `line_shadow_needlebat` v4＋7-Socket 並更新 `aligned_game_commit` |
| 2026-12-14 | Game → Drive | 派發 20 項非 Unity 任務（資料／文案／平衡模擬／概念圖／純 C# 規則與審查）至 `game_inbox.json`，並單向同步 `2e171b52..1f9a3a11` 規格差異至 `_game_specs/` | ✅ `forge_rev 40–43` 已於 `eae1f069` 匯入 | 見 `eae1f069` 與下方 2026-12-15 批次 |
| 2026-12-15 | Drive ↔ Game | 接收並整合 `forge_rev: 44`（`STORY-01..04` 共 35 檔匯入 `docs/story/`）；落實 `POLICY-3D-PIPELINE-20261215`（移除 `P5-04` 宙獸概念圖與 image-to-3D 路線）；實機地圖地理比對：將可擴充項目寫入 `docs/roadmap/phase-3.md#P3-41`，空間矛盾（緯度帶／城牆有無與 7–10 m 尺度／ADR-0001+0011 單值高度場與獨立場景／搖籃星聚落邊界／BOSS-1 圈層）原地更新 Drive 9 份 ASCII 地圖並於 `game_inbox.json` 回覆 `decision_responses` 與派發 `STORY-03-GEO-FIX-SYNC` | ✅ 已整合並同步回 Drive | 待雲端 Neon 依新版 ASCII 地圖校正受影響章節總綱與 `ch00_s01` 後，批次展開 Ch.00-S02 起之後續 L2 劇本 |
| 2026-12-18 | Drive → Game | 接收並簽收 `forge_rev 45–61`：`story_chapters/`（114 檔，78 份 L2 劇本＋`STORY_FLAG_REGISTRY.md`／`STORY_DE_AI_STYLE_GUIDE.md`＋角色聖經＋地圖）整包匯入 `docs/story/`（沿用本機 `chapters/` 版型）；`game_inbox.json` 於 `imported_revs` 簽收 15 項 | ✅ 已匯入（`42fcbf7c`）、`validate_data` 0 error／0 warning、pytest 241 passed／9 failed（乾淨 HEAD 同樣 9 failed，與本批無關） | 待排程：`STORY_FLAG_REGISTRY` 旗標／差分語法 Parser 接線；處理 9 個既有 pytest 失敗（`test_audit_*`、`test_move_balance`） |
| 2026-12-19 | Game → Drive | 派發 5 項非 Unity 任務至 `game_inbox.json`：`P5-10-TRIAL-BOSS-DRAFT-02`、`P5-11-MYTHIC-THREESTAR-L10N-RELATIONS`、`P5-12-13-VILLAIN-CATALOG-CLOSEOUT`、`P3-26-SEASON-DATA-DRAFT`、`P3-41-SETTLEMENT-TERRAIN-L10N`；單向同步規格 `1f9a3a11..8e31ce9a`：新增 `schemas/story-script.schema.json`、`design/art-asset-pipeline.md`（`POLICY-3D-PIPELINE-20261215`）、`design/creature-concept-pipeline.md`；`forge_outbox.json` `decisions_needed` 為空，無 `decision_responses` | ✅ 已派發並同步 Drive | 本機等待雲端 Neon 交付；`P0-04`～`P7-11` 等審查佇列與 Unity 實機項目維持本機處理，不派發 |
| 2026-12-20 | Drive ↔ Game | 接收並簽收 Forge `forge_rev 63–71` 共 15 項（`P3-26`、`P3-41`、`P5-12-13` closeout/manifest、`P5-10` 6 項、`P5-11` 5 項，暫存 `Data/_incoming/` 維持 `Data/` 乾淨）；套用 `LOCAL-HANDOFF-02`（`SeasonEcologyRules` `GeneratorVersion` 1→2 零化禁出權重、統一 `盛夏漿果`／`冬霜冰葉`）；確認 `line_trial_*` 與 `p5_11_12_mythic_3star--l10n.json`；原地更新 `game_inbox.json` | 🟨 部分簽收（15/22） | `P5-13-BH-LEADERS-EXPANSION-*`（6 項）因 7 個非官方生態位 ID 未過 `validate-data`，已退回並派發 `P5-13-BH-LEADERS-NICHE-FIX`；`CREATURES-CLIPPING-QA-AND-STYLE05-SYNC`（rev 62）留待下批限速拉取 |
| 2026-12-20 | Game → Drive | 派發 6 項非 Unity／Forge 任務至 `game_inbox.json`（基準 `25048de4`，保留 `P5-13-BH-LEADERS-NICHE-FIX` 共 7 項）：`P7-09-PENDING-VFX-32-MOVES`（P1）、`P5-12-A1-A2-VFX-SYNC03-AND-SOCKETS`（P2）、`P4-08-P5-05-MISSING-L10N-BACKFILL`（P2）、`P5-07-BALANCE-SIM-V4-FULL-CATALOG`（P2）、`P1-16-A1-A3-PROPS-LOD1-GAUNTLET-FIX`（P3）、`P5-03-05-PENDING-ART-WAVE1-AND-60-MOVES`（P3）；`8e31ce9a..25048de4` `_game_specs/` 零異動（未覆寫）；`GAME_SYNC_HANDOFF.md` 第二節已補第 5 點；`forge_outbox.json` 唯讀未動 | ✅ 已派發並同步 Drive | 本機等待雲端 Neon 交付前不動；`P0-04`～`P7-11` 審查佇列、`P7-06`、`P3-31` 與 `Q-M8` 維持本機處理 |
| 2026-12-26 | Drive → Game | 接收並簽收 Forge rev 72–81 其餘 9 項（累計 15/16 項，含先前 `af08775f`/`0dedf4a4`/`0d09f4b7`/`6180d67d` 之 6 項）：P5-13、99 支招式 VFX FBX、移除 `PendingForgeVfxMoves` 白名單 | ✅ 已簽收 | 見下列 2026-12-26 收斂批次 |
| 2026-12-26 | Drive ↔ Game | 交付對接全面收斂（16/16 全數簽收）：(1) `7953e781` Blender 5.2 正規化 121 支非零根旋轉 VFX FBX 至 `(0,0,0)`（361/361 一致、62 份 manifest 刷新，EditMode 3/3）；(2) `f2e304a9` 合入 P5-07 v4 `move_adjustments` (13)＋`trait_adjustments` (8) 並重匯 Unity (`updated 908`)，非零和 `stat_deltas` 保留未套用以維持 `stat_budget` 並登記 `tech-debt.md#P5-07-V4-1`，`pytest tools/tests` 250/250 全綠（🟨 平衡必審）；(3) `866d5f14` 擴充 `AssetBundlePartitioner`／`AssetStreamingCatalogBuilder` 優先索引 `style05/`（🟨 `Api/` 必審），同步 rev 62 113 個對應目錄（335 base + 400 `style05` GLB；目錄 428/600 GLB 指向 `/style05/`，EditMode 87/87）；(4) `GAME_SYNC_HANDOFF.md` 連結更新至 rev 81、清理 Drive `__pycache__`、回填 `game_inbox.json` 16/16 簽收 | ✅ 16/16 已簽收（待必審） | 待 Forge 端處理：`ch_line_ice_frostbeast` GLB 索引缺陷（`form4` 與 `style05/`）、`ch_line_earth_petrifiedelk` Node 26 無名（本機已重匯）、30 個更名未對應目錄 ID 映照、及 `P5-07-V4-1` 零和平衡調整 |
| 2026-12-26 | Game → Drive | `VP-P1-16` 64 支含 2D 投影貼圖（`imgs > 0`）＋13 支整塊樹冠／灌木 WorldProps GLB 退回重建 | ⬜ 待派發 Forge 重建 | 遊戲端已於 `AssetOverrideTableBuilder` 暫排除（保留 67 支 `imgs == 0` 且具細節門檻的純幾何 GLB：52 LOD0 + 15 LOD1；缺項回退至具葉片細節的程序化網格），待 Forge 重建為純幾何多材質＋葉卡細節後重新啟用 |
| 2026-12-26 | Game → Drive | 針對「三、其他」派發 6 項非 Unity／資料／平衡／文件同步任務至 `game_inbox.json`（基準 `9366c042`） | ✅ 已派發 | `P5-07-V4-1-ZERO-SUM-BALANCE`（P1）、`P5-05-MOVES-TRAITS-DEDUP-BATCH`（P2）、`P5-10-TRIAL-BOSS-DRAFT-02-CLOSEOUT`（P2）、`P5-11-MYTHIC-THREESTAR-PROMOTION-PACK`（P2）、`P5-13-CATALOG-130-AND-LOCOMOTION-CLOSEOUT`（P2）、`FORGE-DOCS-SYNC-158-ANIMS-AND-VFX-FBX74`（P2）；`_game_specs/` 基準 `8e31ce9a..9366c042` 零異動（無須重同步）；必審佇列、`P7-06`、`P3-10`、`P7-13`、`P3-31`、`STORY_FLAG_REGISTRY` Parser 與 C# 技術債維持本機處理，未派發 |
| 2026-12-26 | Game → Drive | 派發 `P3-42..P3-62` 非 Unity／純 C# 規則層與資料報告任務（8 項，基準 `170c2e9d`）＋單向同步 5 份設計規格至 `_game_specs/design/` | ✅ 已派發並同步 Drive | 新增/更新 `_game_specs/design/`：`landform-identity.md`、`terrain-challenges.md`、`field-utilities.md`、`weather.md`、`planet-world.md`（共 26 份）；`game_inbox.json` 新增 `P3-42-ENV-COMPATIBILITY-RULES`、`P3-50-EXPOSURE-IMMUNITY-MATRIX`、`P3-51-HAZARD-CYCLE-REACHABILITY`、`P3-49-BIOME-OVERLAP-REPORT-TOOL`、`P3-43-48-GENERAL-LANDFORM-RULES`、`P3-52-56-DUNGEON-RULES-WAVE1`、`P3-57-61-DUNGEON-RULES-WAVE2`、`P3-62-DUNGEON-SYNC-DATA-RULES`（保留既有 6 項）；雲端交付後須回本機跑 Unity EditMode/PlayMode 驗收；`P3-49` 截圖/實走與 `P3-63` 跨階整合/平衡維持本機處理；`forge_outbox.json` 唯讀未動 |
| 2026-12-26 | Drive → Game | 接收並簽收 Forge rev 87（全部 16/16 `ready_for_game` 項目，12 份 manifest `missing: []`） | ✅ 已簽收 | 匯入 P3-42/50/51/43-48/52-56/57-61（`WorldGen`）與 P3-62（`Net/Api`）共 7 套純 C# 規則與 EditMode 測試（修復 `DungeonRulesWave1.HasReachableSafeZone` ActiveLava 起點與 6 支 rev 87 邊界測試 API 簽名，EditMode 577/577 全綠）、P3-49 工具並重產 `p3_49_biome_overlap_report.md`（pytest 8/8）、P5-05/10/11/13 與 P5-07 v4.1 零和補丁＋報告（`validate_data.py` 0 error / 0 warning、`pytest tools/tests` 250/250）、6 支修復後 `frostbeast`/`petrifiedelk` GLB（SHA-256 一致）；`game_inbox.json` 已原地簽收，`forge_outbox.json` 唯讀未動 |
