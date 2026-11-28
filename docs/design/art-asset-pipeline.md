# 美術資產外包管線（ChatGPT / Gemini 對話版）

用 `tools/prompt-forge/index.html` 產生「一鍵交付」的任務 prompt，貼到 ChatGPT 對話版或 Gemini Argon 任務模式執行，取回 zip 後解壓到固定位置，由 Claude/SONNET 驗證並搬入 Unity。

## 流程
```
prompt-forge（選/隨機概念 → 修改 → 複製 prompt）
   │  任務標頭帶 task_id、seed、各版本號
   ▼
ChatGPT / Gemini Argon（產圖、規格、腳本 → 打包 <task_id>.zip）
   ▼
下載 → 解壓到 Art/_incoming/  →  得到 Art/_incoming/<task_id>/manifest.json …
   ▼
Claude Code：「驗收 Art/_incoming/<task_id>」→ tools/validate-art 檢查 manifest、命名、尺寸
   ▼
人工定稿 → 搬入 Assets/_Project/Art/…（概念 JSON 進 Data/_incoming/<task_id>/）
```

驗收工具（P5-09）：`tools/validate-art Art/_incoming/<task_id>` 輸出報告（`--json` 給機器讀）；人工定稿後 `--apply` 一鍵搬移（先 `--dry-run` 看計畫）。只有完全合規才搬，任何目的地已存在就整包不動。圖片尺寸只報告，僅 `kind: texture` 強制正方 1024/2048。`model-rig`、`animation-set`、`move-vfx`、`passive-vfx` 與無階段的宙獸總覽圖（lineup/scale）在〈放置位置〉沒有足以決定資料夾的規則，工具拒絕自動搬移、需手動放置。

## 任務類型
| 任務 ID | 內容 | 建議平台 | 依賴 |
|---|---|---|---|
| `character-concept` | 角色概念、立繪、T-pose 三視圖、表情集、道具 | ChatGPT | — |
| `creature-concept` | 宙獸四型態（幼/少/成/超載）立繪、三視圖、進化排列、體型對照 | ChatGPT | — |
| `model-rig` | 單一管線：image-to-3D → Blender 清理 → 綁骨 → 骨架動作（建模參考圖、骨架/動作規格、Blender 腳本；L2：GLB/FBX 模型與動畫）。輸入/輸出走雲端硬碟，可批次（見下） | Gemini Argon | 雲端硬碟上的立繪包 |
| ~~`animation-set`~~ | 已併入 `model-rig@2`，forge 不再產生；驗收工具仍接受舊包 | — | — |
| `move-vfx` | 主動技特效分鏡、flipbook 序列圖、Unity 參數表；主動技是獨立圖鑑條目（`move_id`），宙獸只作示範施放者 | ChatGPT | 可選示範宙獸 |
| `passive-vfx` | 被動技效果提示動畫分鏡、圖層拆解、flipbook 序列圖與 Unity 參數表；僅於被動效果發揮影響力時短暫提示，不影響戰鬥系統、不連續重疊（`combat-feel.md#被動技效果視覺提示`） | ChatGPT | 可選示範宙獸 |
| `capture-vessel` | 三類收服道具外觀、圖示、投擲/收服分鏡與特效 | ChatGPT | — |
| `culture-research` | 文化原型考據（意象、敏感度、來源） | Gemini Argon | — |

**3D 管線（`model-rig@2`）**：角色/宙獸立繪包（`chr-*.zip` / `cr-*.zip`）放在 Google 雲端硬碟 `project/cosmos_chimera/image_in/`；Gemini Argon 任務模式讀取後在同一個 prompt 內做完 image-to-3D、Blender、綁骨與動作，每包打包成一個 zip 上傳到 `project/cosmos_chimera/3D_out/`。批次模式處理 `image_in` 內所有包（跳過 `3D_out` 已有相同 `source_pack` 者），每包 `task_id = <批次 task_id>-<subject-id>`、manifest 帶 `batch_id`（= 標頭 task_id）與 `source_pack`。主動技不在此管線：宙獸只做依形狀的通用主動技動作槽（`atk_*`／`sup_*`／`field_deploy`）。

**交付層級**：`L1` 對話式 AI 必定做得到（圖、JSON、腳本），未交付即任務失敗；`L2` 視平台能力（3D 網格、FBX 動畫），做不到時列入 `manifest.missing`，不得以假檔充數。3D 工具選型已移交其他專案，本專案不做。

## 放置位置
| 階段 | 路徑 | Git |
|---|---|---|
| 下載的 zip | `%USERPROFILE%\Downloads\<task_id>.zip` | — |
| 解壓（待驗收） | `Art/_incoming/<task_id>/` | 忽略（只提交 README） |
| 角色定稿 | `Assets/_Project/Art/Characters/<char_id>/{Concept,Model,Anim}/` | LFS |
| 宙獸定稿 | `Assets/_Project/Art/Creatures/<line_id>/<stage>/{Concept,Model,Anim}/` | LFS |
| 主動技特效 | `Assets/_Project/Art/VFX/<element>/<move_id>/` | LFS |
| 被動技特效 | `Assets/_Project/Art/VFX/Passives/<element>/<trait_id>/` | LFS |
| 收服道具 | `Assets/_Project/Art/Vessels/<vessel_id>/` | LFS |
| 概念/考據 JSON | `Data/_incoming/<task_id>/` → 驗證後進 `Data/` | 提交 |

`Art/_incoming/` 放在 `Assets/` 外，因為未驗收的檔案若進 `Assets/` 會被 Unity 匯入並產生 `.meta`，污染專案。

解壓（PowerShell，工具內會產生帶好 task_id 的版本）：
```powershell
Expand-Archive -Path "$HOME\Downloads\<task_id>.zip" -DestinationPath ".\Art\_incoming\" -Force
```
zip 內頂層必須是 `<task_id>/` 資料夾；若 AI 打包時少了這層，改解壓到 `.\Art\_incoming\<task_id>\`。

## 交付包結構
```
<task_id>/
├── manifest.json      # 必要，格式見下
├── concept.json       # 概念（AI 補完名稱、配色 hex、背景）
├── images/            # PNG；檔名見〈命名〉
├── rig/               # rig_spec.json、build_rig.py
├── anims/             # anim_spec.json、keyframes.py、（L2）*.fbx
├── models/            # （L2）*.glb / *.fbx
└── vfx/               # vfx_spec.json、flipbook PNG
```
```json
{
  "spec": "cosmimera-art-task/1",
  "task_header": "<原樣抄回 prompt 第一行>",
  "task_id": "cr-20261106-7f3a",
  "task_type": "creature-concept",
  "subject_id": "line_7f3a",
  "produced_by": "ChatGPT | Gemini Argon",
  "files": [{"path": "images/cr_line_7f3a_adult_front.png", "kind": "turnaround", "level": "L1"}],
  "missing": [{"item": "models/*.glb", "level": "L2", "reason": "平台無 3D 生成"}],
  "notes": ""
}
```
若平台無法把生成的圖片放進 zip：zip 只含文字檔，`manifest.files` 照樣列出完整檔名，使用者手動以該檔名存入 `images/`。

## 命名
全部小寫 snake_case，前綴：角色 `chr_`、宙獸 `cr_`、主動技特效 `fx_`、被動技特效 `pfx_`、道具 `vsl_`。
- 圖：`cr_<line_id>_<stage>_<view>.png`，`view ∈ main | front | side | back | three_quarter | lineup | scale`
- 動作 clip：`chr_<action>`、`cr_<stage>_<action>`
- 主動技特效：`fx_<element>_<shape>_<tier>_<phase>.png`
- 被動技特效：`pfx_<element>_<impact_moment>_<style>_<phase>.png`

## 技術規格
| 項目 | 角色 | 宙獸 |
|---|---|---|
| 畫風 | 柔和卡通著色 2–3 階明暗、邊緣光、深色描邊（`vision.md`） | 同左 |
| 三視圖 | T-pose，正/側/背/3/4，正交、中性灰底、無陰影透視 | 自然站姿（四足/飛行依身形），其餘同左 |
| 面數（LOD0） | 15–25k tris | XS 3–5k · S 5–8k · M 8–15k · L 15–25k · XL/超載 25–35k |
| 貼圖 | 2048² base color（+ emissive mask 選用） | 512²（XS）· 1024²（S/M）· 2048²（L/XL） |
| 座標 | Unity：Y 向上、面向 +Z、公尺、腳底中心為 pivot | 同左 |
| 骨架 | Unity Humanoid 相容命名（支援 MPFB `game_engine` 命名），T-pose 綁定、`sw_*` 彈簧骨鏈與獨立 `Idle_Art` 擺拍 clip；路人 NPC 維持純程序化 `NpcMeshes`（ADR-0015 已撤回） | Generic（≤ 120 骨骼，推薦 ≤ 60），`Root` 在地面，依 21 類封閉 `body_plan` 建立 |
| 動畫 | 30 fps；移動類 in-place，閃避/突進類 root motion | 同左 |

Steam Deck 是效能下限（`vision.md`），面數上限以 4 人 × 2 隻宙獸同場為準。

### 插槽骨（特效與互動掛點，必備）
- 角色（7 個掛點，對應七槽角色專屬裝備）：`Socket_HandR_Prop`、`Socket_HandL_Prop`、`Socket_Head_Armor`、`Socket_Hands_Armor`、`Socket_Back_Pack`、`Socket_Throw`、`Socket_Head_FX`
- 宙獸：`Socket_Mouth`、`Socket_Head`、`Socket_Core_FX`、`Socket_Front`（射擊出口）、`Socket_PetTouch`（被撫摸點）、`Socket_Ground_FX`、`Socket_EggCore`（破蛋孵化對位核心點）、`Socket_Weapon_R`／`Socket_Weapon_L`（預留空掛點，不繪製武器或虛擬大手網格）

## 動作
clip ID、幀數、迴圈與事件的唯一來源是 `../cosmos_chimera_forge/catalog.js`（v2.17.0）的 `ACTIONS`（含擴充後的角色 142 支動作：立體移動潛水／飛行／攀爬／主控戰鬥／格擋／劍盾格擋中攻擊／10 類共用武器動作組／招式組切換／蹲下動作，與宙獸 69 支攀爬 `climb`／追隨者／共鳴供招／車輪戰／BOSS 主控／蹲下／`hatch_emerge` 動作）；改動時同步 bump catalog 版本（見 `tools/prompt-forge/README.md`）。
- 事件名：`ev_hit`（傷害判定幀）、`ev_spawn_fx`、`ev_release`（投擲離手）、`ev_footstep`、`ev_end_lock`（可接下一動作）。
- 撫摸：角色依宙獸 `size_class` 播 `chr_pet_xs|s|m|l|xl`（XS：托在掌心輕撫）；宙獸播對應的 `cr_<stage>_petted`，兩者以 `Socket_PetTouch` 對位。
- 攻擊動作依 `combat.md#主動技形狀` 分類命名；相似武器共用 `weapon_anim_groups`（10 組，空手與拳套／拳劍 `fist_katar` 共用 `unarmed_fist`；Q-A40 的 8 種非常規武器併入既有組；動作讀不出武器特徵的另做 9 支帶 `weapon_type` 的專屬 clip，由 Animator 參數 `WeaponType` 選用，見 `crafting.md#武器數值模型`）。
- **蹲下動作與起身銜接規範**：角色與宙獸於蹲下狀態僅各自提供 `crouch_move`、`crouch_roll`、`crouch_jump`、`crouch_block` 四支低姿動作（保留角色 7 槽裝備與宙獸空掛點安全間距）；蹲下時發動攻擊、使用道具、投擲或捕獲等動作，**須先站立回歸站姿（角色經 120 ms `StandUp`／`CrouchPosture` 過渡）再執行標準站立 clip**，不另製作獨立蹲下攻擊／道具／投擲／捕獲動畫（規範寫入 `pose_rules.crouch_rule`）。
- **角色主控與武器持有動作格式（角色 GLB 生成動作動畫用）**：全部 7 個裝備槽位（`main_hand`、`off_hand`、`head`、`upper`、`hands`、`lower`、`accessory`）由玩家角色穿戴與持握，支援全持握模式或依 `grip_mode`（`two_handed`／`dual_wield`／`one_hand_shield`）過濾 `_r`/`_l`、通用攻擊與 10 類共用武器動作組（`WeaponAnimGroup`，含空手／拳劍共用與劍盾格擋同步攻擊 `BlockAttack`），含 `bind_pose`（`t_pose`）、`showcase_clip`（`Idle_Art`）、`rig_conventions`（`unity_humanoid`／`mpfb_game_engine`）、`sw_*`/`_end` 彈簧骨與 17 個 `CharacterAnimatorDriver` `animator_parameters`（含 `WeaponType`），規格與動作清單定義於 `Data/character-anims/character-anims.json`（schema：`Data/schemas/character-anim.schema.json`、`cosmimera-character-anim/1`）。
- <a id="武器持有動作格式"></a>**宙獸本體、追隨者／BOSS 主控與武器持有動作格式（宙獸 GLB 生成動作動畫用）**：每隻宙獸維持對應持有模式節奏（`two_handed`／`dual_wield`／`one_hand_shield`），含 `rig_type`（`unity_generic`）、`max_bones`（120）、`egg_alignment_socket`（`Socket_EggCore`）、21 類封閉 `body_plans`、三種模式各自的空掛點規則、追隨者供招／車輪戰／BOSS 主控與破殼孵化規範（`follower_rule`、`boss_master_rule`、`pose_rules.hatch_rule`）與含 4 支蹲下／追隨者／BOSS／`climb`／`hatch_emerge` 動作之 clip 格式定義於 `Data/creature-grip-anims/creature-grip-anims.json`（schema：`Data/schemas/creature-grip-anim.schema.json`、`cosmimera-creature-grip-anim/1`）：
  - **純粹本體作戰鐵則（`virtual_hand_rule`）**：裝備改為角色專屬，玩家於 `Socket_HandR_Prop`／`Socket_HandL_Prop` 持握武器與盾牌，宙獸無個人裝備改為純粹本體追隨與 BOSS 主控作戰；技能一律由宙獸本體發出（`Socket_Front`／`Socket_Mouth`／`Socket_Core_FX`）。**宙獸本體模型與骨架動畫不繪製、不包含任何武器、盾牌或虛擬大手**；`Socket_Weapon_R`／`Socket_Weapon_L` 僅作為空掛點預留。
  - **組合追蹤**：生成單一宙獸動作時依其 `grip_mode`（及可用武器距離 `weapon_distance`）過濾 clip，只產出該宙獸允許組合的動作，避免設計無用動作。
  - `two_handed`：`Socket_Weapon_R`（主手）與 `Socket_Weapon_L`（雙手輔助）共同承托；支援雙手近攻（重型前搖／橫掃／突進）與雙手遠攻（`atk_ranged_line`／`cone`／`arc`／`atk_burst_target`）。
  - `dual_wield`：`Socket_Weapon_R`（主手）與 `Socket_Weapon_L`（副手）各自獨立；近戰、突進與遠程射擊／擲射依左右輪流規則拆為 `_r`／`_l`（`atk_melee_front_r`/`_l`、`atk_melee_sweep_r`/`_l`、`atk_dash_r`/`_l`、`atk_ranged_line_r`/`_l`、`atk_ranged_cone_r`/`_l`、`atk_ranged_arc_r`/`_l`）。
  - `one_hand_shield`：`Socket_Weapon_R`（主手單手近攻／遠攻武器）與 `Socket_Weapon_L`（副手盾牌）；舉盾格擋與盾反為主，遠攻自盾側探出擊發。

## 版本
- prompt 第一行為任務標頭：`[COSMIMERA-TASK spec=… tool=… catalog=… template=<id>@<ver> task_id=… seed=…]`，manifest 必須原樣抄回，日後可追溯是哪一版規格產出的。
- 規則與變更紀錄：`tools/prompt-forge/README.md`、`CHANGELOG.md`。

## 佔位模型（D0）
3D 模型交付前，宙獸/角色以卡通著色幾何體 + 主屬性色 + 體型尺寸（`creatures.md` 體型表）佔位；表現層透過模型替換介面載入，真模型到位後只換資源不改程式。
