# 宙獸（Creature）動作設計完整規格與手感指南

> **適用範圍**：`cosmos_chimera` Unity 遊戲專案（`docs/design/creature-actions.md`）與 `cosmos_chimera_forge/creatures/` 3D 宙獸資產管線  
> **對齊基準**：`combat.md`、`combat-feel.md`、`controls.md`、`field-utilities.md`、`creature-ecology.md`、`creature-eggs.md`、`creatures.md`、`art-asset-pipeline.md`、`GlbCreatureViewFactory.cs`、`CreatureModelTable.cs`，以及 Google Drive `creatures/_prompts/skeleton_actions.md`（2026-12-26）與 `mythic_epic_scoring_standard.md`（v2.1）  
> **更新日期**：2026-12-27

---

## 1. 專案定位與硬性技術契約（Hard Contracts）

在設計任何宙獸動作前，必須嚴格遵守以下五項專案底層規則，確保美術製作、骨架綁定與 Unity 程式邏輯完全一致：

1. **純肉體作戰鐵則（Pure Body Combat）**
   - 裝備系統（7 個裝備槽）為**玩家角色專屬**。宙獸以純肉體 AI 追隨者（每位出戰角色 1 隻；支援單打 1v1、雙打 2v2 搭檔、單場最多 4 組主副隊組合；4 人連線同場最多 8 隻玩家方宙獸）或 BOSS 主體（可率領第 2 追隨者與接力波次）參戰。
   - 無論對應哪一種 `grip_mode`（`two_handed`、`dual_wield`、`one_hand_shield`），宙獸一律採 `alternates_hands: false` 統一肉體攻擊，**嚴禁在宙獸模型上裝配武器、盾牌或虛擬巨手**。
2. **骨架與座標規格**
   - 幀率固定 **30 fps**，採 Unity **Generic Rig**（建議 ≤ 60 根骨骼，硬上限 120 根）。
   - 座標系為 Unity 標準（`+Y` 朝上、`+Z` 朝前、單位為公尺、原點 Pivot 位於腳底地面）。
   - 動畫命名統一格式：`cr_<stage>_<action_id>`（例如 `cr_form1_atk_melee_front`）。
3. **9 個標準掛點（7 必填 + 2 強制留空）**
   - 必填 7 個：`Socket_Mouth`（吐息/咆哮/進食）、`Socket_Head`（頭頂狀態/警戒標記）、`Socket_Front`（前方近戰/投射起點）、`Socket_Core_FX`（能量核心/共鳴/過載）、`Socket_PetTouch`（撫摸互動點，依 `size_class` XS/S/M/L/XL 對齊）、`Socket_Ground_FX`（腳底衝擊/場地展開）、`Socket_EggCore`（孵化蜷縮中心）。
   - 保留空掛點 2 個：`Socket_Weapon_R`、`Socket_Weapon_L`（**嚴格保持空白**，不掛載武器或盾牌）。
4. **21 種封閉體態原型（`body_plan`）**
   - `humanoid`、`beast`、`avian`、`saurian`、`serpent`、`amphibian`、`fish`、`insect`、`crustacean`、`mollusk`、`cephalopod`、`radial`、`plant`、`fungus`、`machine`、`artifact`、`matter`、`fluid`、`spirit`、`amorphous`、`swarm`。
   - 所有動作 ID 皆為語意統一，具體姿態與力學表現須依 `body_plan` 進行生物力學轉譯（見第 5 節）。
5. **多機同屏效能預算**
   - 4 人連線場景最多同時存在 8 隻玩家方宙獸與多隻敵方宙獸，須符合 Steam Deck 800p 效能目標，因此動作設計須兼顧簡潔骨骼層級與可分級降頻的待機/移動循環。

---

## 2. 現況落差盤點（Current Gap Analysis）

目前資產端、Unity 程式端與正式設計規格之間存在明顯斷層，整理如下：

| 層級 | 目前數量 | 具體內容 | 現況問題與缺口 |
| :--- | :---: | :--- | :--- |
| **現有 GLB 內嵌動作** | 10 支 | `Idle`, `Walk`, `Run`, `Crouch`, `Jump`, `Attack`, `Cast`, `Guard`, `Roll`, `Down` | `Crouch` 與 `Jump` 僅用於 4 合 1 QA GIF 預覽，在正式玩法規格中屬於 `unused: true`（玩家專屬）。 |
| **Unity `CreatureModelTable.cs`** | 10 欄 | `idleClip`～`downClip`（10 欄位） | 缺少細分攻擊、受擊、失衡、格擋反饋、原野移動（飛/游/潛/騎/爬/潛行）、生態與 BOSS 欄位。 |
| **Unity `GlbCreatureViewFactory.cs`** | 8 槽 | PlayableGraph 僅接通 `SlotIdle`, `SlotWalk`, `SlotRun`, `SlotGuard`, `SlotAttack`, `SlotCast`, `SlotRoll`, `SlotDown` | 1. 所有混融寫死 `dt * 10f`（約 0.1s），未區分起手急切度。<br>2. 攻擊僅靠 `TriggerAttack(isRangedOrCast)` 二分近戰/施法。<br>3. 缺乏 `hit_react`、`stagger`、`guard_break`、`perfect_block` 等關鍵戰鬥回饋槽。 |
| **正式骨架規格（`skeleton_actions.md`）** | 51 支啟用<br>（總計 69 支） | 涵蓋移動/探索、防禦/受擊/BOSS、統一肉體攻擊、輔助/生態/孵化/過載、追隨者/共鳴（另有 18 支 `unused: true`） | 尚有 **43 支**正式規格動作未接通至 Unity 執行期與量產 GLB。 |

---

## 3. 宙獸必備動作總覽（51 支正式啟用動作，依開發優先級 P0–P4）

為確保開發節奏由核心戰鬥平滑推進至完整生態體驗，將 `skeleton_actions.md` 規範的 51 支正式啟用動作分為 5 個優先級（P0–P4）。

> **事件標記說明**：`ev_footstep`（腳步音效/塵土）、`ev_hit`（近戰/衝擊判定幀，須對齊規則層結算）、`ev_spawn_fx`（招式 VFX / 投射物 / 警戒標記生成幀）、`ev_end_lock`（硬直解除與取消窗口開放幀）、`RM`（採 Root Motion 驅動位移，其餘循環移動採 In-Place）。

### P0｜核心運行與基礎戰鬥（MVP 必備，10 支）

任何宙獸進入可遊玩原型（Vertical Slice）前必須具備的最小閉環集合。

| Action ID | 建議幀數 (30fps) | 循環 / 位移 | 關鍵事件點 | 對應遊戲機制與設計要點 |
| :--- | :---: | :---: | :--- | :--- |
| `idle` | 60f (2.0s) | Loop / In-Place | — | 基礎呼吸待機，重心穩定、次級部位輕微律動，確保切回待機不突兀。 |
| `idle_long` | 120f (4.0s) | Loop / In-Place | — | 長待機個性演出（張望、理毛、展翅、微震等），消除原地久站僵硬感。 |
| `walk` | 32f (1.07s) | Loop / In-Place | `ev_footstep@8, 24` | 對應 `GlbCreatureView` 速度 `>= 0.35 m/s`；步頻須與程式移動速度匹配以防滑步。 |
| `run` | 20–22f (0.7s) | Loop / In-Place | `ev_footstep@5` | 對應速度 `>= 4.2 m/s`；身體前傾、步幅放大，展現衝刺動量。 |
| `roll_dodge` | 18f (0.6s) | One-shot / **RM** | `ev_end_lock@14` | 對齊 600ms 總長、400ms 無敵幀與 150ms 精準閃避窗口；第 14 幀開放接招取消。 |
| `block` | 30f (1.0s) | Loop / Hold | — | 舉肢/縮殼/核心護盾防禦姿態；需能在前搖期間即時取消切入。 |
| `hit_react` | 15f (0.5s) | One-shot / In-Place | — | 輕/中受擊瞬間退縮反饋，讓玩家明確感知命中打擊感。 |
| `faint` | 40f (1.33s) | One-shot (鎖尾幀) | — | 戰敗倒地，**停留在最後一幀不回彈**，供戰後捕捉流程使用。 |
| `atk_melee_front` | 30f (1.0s) | One-shot / In-Place | `ev_hit@14`, `ev_end_lock@24` | 前方單體近戰（啃咬/爪擊/撞擊），基礎普攻主力。 |
| `atk_ranged_line` | 30f (1.0s) | One-shot / In-Place | `ev_spawn_fx@14`, `ev_end_lock@22` | 直線遠程發射（光束/吐息/能量彈），對齊 `Socket_Mouth` 或 `Socket_Front`。 |

### P1｜戰鬥手感深化與完整招式反饋（14 支）

直接決定《cosmos_chimera》「高可讀性、強打擊感、防反爽快度」的核心動作群。

| Action ID | 建議幀數 (30fps) | 循環 / 位移 | 關鍵事件點 | 對應遊戲機制與設計要點 |
| :--- | :---: | :---: | :--- | :--- |
| `block_hit` | 16f (0.53s) | One-shot / In-Place | `ev_spawn_fx@2` | 格擋受擊瞬間震動與微後仰，回饋防禦成功重量感。 |
| `perfect_block` | 22f (0.73s) | One-shot / In-Place | `ev_spawn_fx@4`, `ev_hit@6`, `ev_end_lock@16` | 對應 150ms 精準格擋/彈反釋放窗，具明顯彈開張力與反擊起手。 |
| `guard_break` | 45f (1.5s) | One-shot / In-Place | — | 破防大硬直（對應 1.5s 眩暈），雙臂/身體大幅敞開提供視覺處決信號。 |
| `stagger` | 45f (1.5s+) | One-shot / Loopable | — | 失衡狀態（對應 2.0s 失衡且承受傷害 +25%），姿勢低伏搖晃。 |
| `dodge_miss` | 14f (0.47s) | One-shot / **RM** | — | 對應 RNG 閃避（Miss）時的側身/縮頭閃開動作，避免站樁飄「MISS」字樣出戲。 |
| `victory` | 60f (2.0s) | One-shot / Hold | — | 戰勝歡呼/咆哮演出，強化收尾情緒回饋。 |
| `atk_melee_sweep` | 34f (1.13s) | One-shot / In-Place | `ev_hit@16`, `ev_end_lock@27` | 橫掃範圍近戰（甩尾/雙爪橫劈），視覺掃掠弧線須清楚呈現覆蓋角。 |
| `atk_melee_burst` | 34f (1.13s) | One-shot / In-Place | `ev_spawn_fx@16`, `ev_hit@18` | 自身周圍爆發近戰（震地/環狀衝擊波），對齊 `Socket_Ground_FX`。 |
| `atk_dash` | 30f (1.0s) | One-shot / **RM** | `ev_hit@14`, `ev_end_lock@24` | 突進撞擊/撲擊，前搖明確壓低重心後直線爆發。 |
| `atk_ranged_cone` | 30f (1.0s) | One-shot / In-Place | `ev_spawn_fx@14`, `ev_end_lock@22` | 扇形遠程噴吐/掃射（火焰/音波/毒霧），頭部或軀幹由左至右橫掃。 |
| `atk_ranged_arc` | 34f (1.13s) | One-shot / In-Place | `ev_spawn_fx@18`, `ev_end_lock@26` | 拋物線投擲/落雷祈求，仰頭或上揚蓄力後拋出。 |
| `atk_burst_target` | 34f (1.13s) | One-shot / In-Place | `ev_spawn_fx@16`, `ev_hit@18`, `ev_end_lock@26` | 鎖定目標處引爆（遠距核爆/柱狀衝擊），強調遙控引爆手勢或核心脈衝。 |
| `sup_self` | 36f (1.2s) | One-shot / In-Place | `ev_spawn_fx@18` | 自我強化/回血/淨化（鼓氣、收斂核心光輝）。 |
| `sup_ally` | 36f (1.2s) | One-shot / In-Place | `ev_spawn_fx@18` | 隊友/主人支援（祈禱、振翅播撒粒子、朝搭檔傳導能量）。 |

### P2｜探索移動與原野能力（Field Utilities，10 支）

對應 `field-utilities.md` 的海陸空探索與地形互動，依宙獸所擁有的原野能力按需實作。

| Action ID | 建議幀數 (30fps) | 循環 / 位移 | 關鍵事件點 | 對應遊戲機制與設計要點 |
| :--- | :---: | :---: | :--- | :--- |
| `sneak` | 40f (1.33s) | Loop / In-Place | — | 對應 `party_stealth` 潛行；壓低重心、放輕落腳，減少視覺與聲音存在感。 |
| `climb` | 32f (1.07s) | Loop / In-Place | `ev_footstep@5` | 對應 `cliff_climb` 攀岩；四肢交替抓握垂直岩壁。 |
| `swim` | 36f (1.2s) | Loop / In-Place | — | 對應水面游泳（水深 ≤ 1m）；頭部維持水面以上，四肢划水或尾鰭擺動。 |
| `dive` | 36f (1.2s) | Loop / In-Place | — | 對應水下潛游（水深 > 1m）；身體呈流線型水平/斜向推進。 |
| `fly_idle` | 60f (2.0s) | Loop / In-Place | — | 空中懸停待機；同時支援滑翔 `GliderView` 的 **±28° 滾轉傾斜（Bank）**。 |
| `fly_move` | 32f (1.07s) | Loop / In-Place | — | 對應 `FieldUtility.Fly`（≤ 1.0R 滑翔/飛行）與 `levitate`（> 1.0R 至 1.6R 懸浮推進）。 |
| `mount_idle` | 60f (2.0s) | Loop / In-Place | — | 騎乘待機；背部騎乘區域保持平穩，避免玩家角色過度上下晃動。 |
| `mount_run` | 22f (0.73s) | Loop / In-Place | `ev_footstep@5` | 騎乘疾馳；兼顧奔跑速度感與鞍部（騎乘點）穩定度。 |
| `field_deploy` | 48f (1.6s) | One-shot / In-Place | `ev_spawn_fx@28` | 原野領域展開（`weather_control`、`cook_fire`、光環結界等），對齊 `Socket_Ground_FX`。 |
| `field_utility` | 42f (1.4s) | One-shot / In-Place | `ev_spawn_fx@20` | 原野機關互動（`open_obstacle` 碎石/斬樹/搬運/啟動開關）。 |

### P3｜野外生態、羈絆互動與生命週期（10 支）

對應 `creature-ecology.md` 與 `creature-eggs.md`，建立世界「活著的感覺」與玩家情感連結。

| Action ID | 建議幀數 (30fps) | 循環 / 位移 | 關鍵事件點 | 對應遊戲機制與設計要點 |
| :--- | :---: | :---: | :--- | :--- |
| `wild_alert` | 36f (1.2s) | One-shot / In-Place | `ev_spawn_fx@12` | 對應 PLA 三段警戒（`Unaware` → `Suspicious ?` → `Alerted !`），於 `Socket_Head` 彈出標記。 |
| `sleep_rest` | 90f (3.0s) | Loop / In-Place | — | 野外睡眠/營地休息，深緩呼吸起伏，配合晝夜與 14 種生態位行為。 |
| `eat_feed` | 48f (1.6s) | One-shot / In-Place | `ev_spawn_fx@24` | 進食/餵食互動（咀嚼、吞嚥、滿足晃動），對齊 `Socket_Mouth`。 |
| `petted` | 60f (2.0s) | One-shot / Loopable | — | 撫摸互動，頭部或身體微傾迎合，依 `size_class`（XS/S/M/L/XL）對齊 `Socket_PetTouch`。 |
| `summon_appear` | 36f (1.2s) | One-shot / In-Place | — | 召喚登場（落地緩衝 + 亮相威儀），銜接粒子化顯形。 |
| `recall_vanish` | 24f (0.8s) | One-shot / In-Place | — | 收回消失（收斂姿態、蓄勢光化），節奏須俐落不拖泥帶水。 |
| `capture_struggle` | 45f (1.5s) | Loop / In-Place | — | 收服掙扎（對抗光束/球體拉扯），強化捕捉瞬間緊張感。 |
| `hatch_emerge` | 210f (7.0s) | One-shot / In-Place | `ev_spawn_fx@120` | 對應蛋孵化第 ③–⑤ 節拍：自 `Socket_EggCore` 蜷縮破殼而出、甩落蛋殼並初次睜眼張望。 |
| `overload_enter` | 60f (2.0s) | One-shot / In-Place | `ev_spawn_fx@20` | 過載變身演出，觸發切換至 `form4` 形態，能量由 `Socket_Core_FX` 爆發。 |
| `overload_exit` | 36f (1.2s) | One-shot / In-Place | — | 過載結束解除變身，展現短暫泄力與姿態回穩。 |

### P4｜追隨者協同與 BOSS 專屬機制（7 支）

對應 `cosmos_chimera` 獨有的追隨者共鳴戰鬥與 BOSS 階段轉換系統。

| Action ID | 建議幀數 (30fps) | 循環 / 位移 | 關鍵事件點 | 對應遊戲機制與設計要點 |
| :--- | :---: | :---: | :--- | :--- |
| `follow_idle` | 60f (2.0s) | Loop / In-Place | — | 追隨者待機/隨行警戒姿態，掛點 `Socket_Core_FX` 維持微弱共鳴感。 |
| `follow_dash` | 22f (0.73s) | One-shot / **RM** | — | 追隨者高速瞬步補位/貼近目標，對齊 `Socket_Ground_FX` 揚塵或殘影。 |
| `link_channel` | 40f (1.33s) | Loop / In-Place | `ev_spawn_fx@10` | 與主角/搭檔進行連結共鳴引導（Plus Move / 協同技蓄能），對齊 `Socket_Core_FX`。 |
| `relay_enter` | 32f (1.07s) | One-shot / In-Place | `ev_spawn_fx@14` | 接力換手進場（衝入戰場、接替前排位置），對齊 `Socket_Ground_FX`。 |
| `boss_enrage` | 48f (1.6s) | One-shot / In-Place | `ev_spawn_fx@18` | BOSS（`×1.5` 體型）於 **66% 與 33% HP** 觸發之狂暴咆哮與範圍震波；菁英（`×1.25` 紅眼猩紅氣場）亦可複用。 |
| `boss_moveset_switch` | 26f (0.87s) | One-shot / In-Place | `ev_spawn_fx@10`, `ev_end_lock@18` | BOSS 切換招式組/戰鬥架勢時的姿態轉換提示，提供明確的視覺讀招信號。 |
| `boss_summon_follower` | 36f (1.2s) | One-shot / In-Place | `ev_spawn_fx@16` | BOSS 召喚第 2 追隨者或接力波次時的號令演出，對齊 `Socket_Front` / `Socket_Ground_FX`。 |

### 明確淘汰清單（18 支 `unused: true`，新資產禁止製作）

以下 18 支動作在 `skeleton_actions.md` 中已正式廢棄，**請勿再為新宙獸投入美術工時**：

- **玩家專屬蹲伏與跳躍（5 支）**：`crouch_move`、`crouch_roll`、`crouch_jump`、`crouch_block`、`jump`。（註：目前 4 合 1 QA 預覽 GIF 仍含 `Crouch`/`Jump`，建議後續將 QA 腳本改為檢核 `HitReact`/`Stagger` 或 `Summon`/`FieldUtility` 等正式啟用動作，避免美術重工。）
- **舊版孵化（1 支）**：`hatch`（已全面由 210f 的 `hatch_emerge` 取代）。
- **雙持左右手交替攻擊（12 支）**：`atk_melee_front_r/l`、`atk_melee_sweep_r/l`、`atk_dash_r/l`、`atk_ranged_line_r/l`、`atk_ranged_cone_r/l`、`atk_ranged_arc_r/l`（依純肉體統一攻擊原則取消）。

---

## 4. 動作順暢度、操作感與沉浸感設計原則（Game Feel & Animation Craft）

僅有「動作數量齊全」不足以構成優秀的操作手感。結合《cosmos_chimera》的 `combat-feel.md`、`mythic_epic_scoring_standard.md`（v2.1）與主流動作遊戲動畫原則，所有宙獸動作須遵循以下六大工程與美術規範：

### 4.1 英雄四幕式動作曲線（4-Act Heroic Combat Arc）

所有攻擊與強勢技能禁止線性勻速播放，必須嚴格遵守四幕節奏（對齊 v2.1 評分標準）：

1. **蓄勢前搖（Anticipation，0–28%，約 0.00–0.38s）**：反向蓄力、壓低重心、張開輪廓，讓玩家在 200–700ms 內清楚辨識招式類型（近戰/遠程/範圍）。
2. **頂點停頓（Apex Hold，28–42%，約 0.38–0.78s）**：蓄力至極致時形成短暫「蓄滿張力」，**速度對比須達 ≥ 1.35×**，為精準格擋（150ms 窗）與精準閃避（150ms 窗）提供公平且爽快的讀招節點。
3. **爆發釋放（Explosive Release，42–72%）**：極速揮擊/發射，**命中幀（`ev_hit` / `ev_spawn_fx`）須精確對齊 `moves/` 招式 VFX 與 2 幀視覺頓幀**。
4. **後坐力回穩（Recoil / Settle，72–100%）**：依質量呈現慣性過衝與重心收回，並於 **`ev_end_lock`** 精確切出取消窗口。

### 4.2 命中幀對齊、頓幀（Hitstop）與取消窗口（Cancel Windows）

- **規則層優先對齊**：依 `combat-feel.md`，傷害結算由規則層驅動；動畫 `ev_hit` 必須對齊結算時刻（若招式前搖過長，**應由程式加速壓縮前搖，絕不可延後傷害結算**）。
- **單體分級頓幀**：僅凍結攻擊者與受擊者動畫速度（不卡攝影機與全場），分級為輕擊 `0ms`、中擊 `50ms`、重擊 `90ms`、擊倒 KO `150ms`（Token Bucket 上限 `200ms`，防止多人連擊導致畫面停滯）。
- **Z-A 後冷卻與高響應取消**：
  - 前搖期間（`200–700ms`）必須允許被 `stagger`、`guard_break`、`roll_dodge`、`block` 即時中斷。
  - 釋放後於 `ev_end_lock` 立即開放閃避、格擋或銜接下一招，消除「按鍵無反應」的黏手感。

### 4.3 形態節奏縮放與二級物理（Form Tempo & Secondary Motion）

- **形態節奏差異化**：同一套動作骨架須隨進化階段展現體重感差異——`form1`（幼體）採 **`0.78×` 輕快靈動節奏**，`form2/3` 為標準力量感，`form4`（過載/神話期）拉長蓄勢與收勢至 **`1.35×` 沉重威壓節奏**。
- **軟性部位二級動態（Secondary Motion）**：尾巴、披風、觸鬚、鰭、耳羽、火焰束等附屬骨骼須具備 **2–3 節相位延遲（Phase-lagged chains）**，在軀幹急停後仍自然延續 4–8 幀擺動，大幅消除「塑膠玩具感」。

### 4.4 防滑步、位移控制與微過渡策略（避免資產爆炸）

- **In-Place vs Root Motion 分工**：
  - 循環移動（`walk`、`run`、`sneak`、`swim`、`dive`、`fly_move`、`mount_run`、`climb`）一律採 **In-Place**，由 Unity 程式控制位移並依實時速度動態微調 `Playable.SetSpeed()`，徹底杜絕滑步。
  - 爆發性位移（`roll_dodge`、`dodge_miss`、`atk_dash`、`follow_dash`）採 **Root Motion（RM）**，由動畫曲線主導加減速質感，並與碰撞體同步。
- **流暢轉場不靠「硬堆 100 支過渡動畫」**：
  - 若為 21 種體態額外製作 `walk_start`、`run_stop`、`turn_l/r` 等過渡檔，會導致資產量倍增。
  - 建議優先於程式端導入：**差異化混融時間矩陣（見第 6 節）+ 轉向程序化傾斜（Procedural Lean/Bank，尤其飛行/奔跑）+ 頭部/視線追蹤（Procedural LookAt IK）+ 受擊疊加抖動（Additive Hit Flinch）**；僅對看板神獸、主角搭檔或 BOSS 視需求追加客製起跑/急停過渡。

### 4.5 野外生態沉浸感補強建議（可透過既有動作分段與混合達成）

對照 `creature-ecology.md` 的三段警戒、逃跑、領地對峙與 14 種生態位：
- **三段警戒表現**：`wild_alert` 可設計為前半段（0–12f）「豎耳回頭/警覺停步（`Suspicious ?`）」、後半段（13–36f）「低伏威嚇/咆哮（`Alerted !`）」，由程式依警戒階段決定只播前半或完整播放。
- **膽小型（`avoidant`）逃跑與領地對峙**：逃跑可直接複用加速版 `run`（搭配頻繁回頭 LookAt）；野生對峙則由 `wild_alert` 銜接 `follow_idle` 與 `atk_melee_front` 威嚇動作達成，無需額外新增專屬 Clip。

---

## 5. 21 種體態原型（`body_plan`）的生物力學轉譯原則

雖然動作 ID 跨體態統一，但不同 `body_plan` 必須呈現符合直覺的生物力學特徵，避免「所有宙獸都像人類在動」：

| 體態群組 | 包含 `body_plan` | 移動（`walk`/`run`）特徵 | 防禦（`block`）特徵 | 攻擊（`atk_*`）特徵 |
| :--- | :--- | :--- | :--- | :--- |
| **兩足/人形** | `humanoid`、`saurian`（直立） | 交叉擺臂、重心左右微移、衝刺大幅前傾 | 雙臂交疊護胸或側身格架 | 揮拳、掌擊、迴旋踢、胸口聚能 |
| **四足走獸** | `beast`、`amphibian`、`saurian`（伏地） | 對角步態（Trot）→ 奔騰躍步（Gallop） | 低伏收頸、肩甲/前肢斜頂 | 撲咬、爪擊、甩尾橫掃、衝撞 |
| **翼行/飛禽** | `avian` | 地面跳躍或輕步；空中拍翅律動與滑翔展翼 | 雙翼合攏包覆軀幹 | 俯衝啄擊、振翅風刃、利爪前抓 |
| **蛇行/水生** | `serpent`、`fish`、`cephalopod` | 正弦波 S 形蜿蜒推進或尾鰭/觸手推進 | 盤捲縮身或觸手交織成盾 | 彈射噬咬、捲尾橫掃、噴射水柱 |
| **節肢/甲殼** | `insect`、`crustacean`、`mollusk` | 多足波浪步態、高頻微震或緩步滑移 | 巨螯交叉護前或縮入硬殼 | 鉗夾突刺、複肢連斬、震殼衝擊 |
| **植菌/放射** | `plant`、`fungus`、`radial` | 根鬚步進、彈跳或旋轉推進 | 葉片/傘蓋合攏包覆核心 | 藤蔓鞭抽、孢子扇形噴發、震地 |
| **機械/造物** | `machine`、`artifact` | 齒輪/推進器平穩巡航，帶微幅機械頓點 | 裝甲板展開或能量護盾投影 | 推進衝撞、砲口光束、核心過載 |
| **靈體/非定形** | `spirit`、`matter`、`fluid`、`amorphous`、`swarm` | 懸浮漂移、流體蠕動或群體聚散流動 | 凝結能量壁或分散洩力 | 形態拉伸穿刺、群體席捲、核心爆發 |

---

## 6. Unity 執行期架構升級建議（`GlbCreatureViewFactory.cs` & `CreatureModelTable.cs`）

為將 51 支正式動作平順接通至 Unity，同時維持低效能開銷與優異操作手感，建議對現行 8 槽架構進行以下升級：

### 6.1 改採「三層 PlayableGraph」取代扁平槽位

現有 `GlbCreatureViewFactory.cs` 將所有動作塞在同一層 `AnimationMixerPlayable`（8 槽）。若直接擴充為 51 槽會造成權重遍歷與記憶體浪費。建議重構為三層結構：

1. **Layer 0 — Base Locomotion Layer（基礎移動層）**：僅常駐當前環境所需的循環組（地面 `idle/idle_long/walk/run/sneak`；水中 `swim/dive`；空中 `fly_idle/fly_move`；騎乘 `mount_idle/mount_run`；隨行 `follow_idle`），動態切換子圖。
2. **Layer 1 — Full-Body Action Override Layer（單次行動覆寫層）**：採雙槽 Ping-Pong（Slot A / Slot B）動態掛載並交叉淡入淡出，承載所有單次招式（`atk_*`、`roll_dodge`、`block*`、`hit_react`、`stagger`、`guard_break`、`sup_*`、`field_*`、`boss_*`、`hatch_emerge`、`overload_*` 等）。
3. **Layer 2 — Procedural / Additive Polish Layer（程序化微調層）**：疊加頭部 LookAt 視線追蹤、轉向傾斜（含滑翔 `±28°` Bank）、受擊瞬間微震與呼吸引導，以極低成本大幅拉升沉浸感。

### 6.2 差異化混融時間矩陣（取代寫死的 `dt * 10f`）

目前 `SyncMotion` 所有切換統一使用 `~0.10s` 混融，建議改依狀態轉換語意設定不同淡入時間：

| 狀態轉換類型 | 建議 Blend Time | 設計目的 |
| :--- | :---: | :--- |
| 待機 ↔ 移動（`idle` ↔ `walk` / `run`） | `0.12 – 0.18s` | 保持起步與煞車的質量感，不突兀瞬切。 |
| 任意狀態 → 攻擊 / 閃避 / 格擋 | **`0.04 – 0.08s`** | 確保玩家下令與 AI 反應零延遲、極致跟手。 |
| 任意狀態 → 受擊 / 破防 / 失衡 / 精準格擋 | **`0.02 – 0.05s`** | 命中與防反瞬間立即切入，強化打擊與彈反衝擊力。 |
| 攻擊 / 技能收招 → 待機 / 移動 | `0.15 – 0.22s` | 在 `ev_end_lock` 後平滑回穩，消除回彈僵硬感。 |
| 狀態轉換 → 瀕死（`faint`） | `0.08 – 0.12s` | 順暢倒地並精準鎖定於 `length - 0.001s` 尾幀。 |

### 6.3 資料表與事件驅動對齊

- **`CreatureModelTable.cs`**：將原本寫死的 10 個 `AnimationClip` 欄位改為以標準 `action_id` 為鍵的序列化字典或清單（搭配 fallback 機制：例如尚未製作 `atk_melee_sweep` 時自動退回 `atk_melee_front`，確保全期開發不報錯）。
- **事件管線統一**：直接讀取各 Clip 內嵌之 `ev_footstep`、`ev_hit`、`ev_spawn_fx`、`ev_end_lock`，並透過 7 個標準必填 Socket 生成對應 VFX 與音效，取代現有僅靠 `isRangedOrCast` 布林值分流的簡化邏輯。
- **4 合 1 QA GIF 管線同步**：建議後續將 `render_4in1_actions_gif.py` 中已淘汰的 `Crouch`、`Jump` 預覽格位，調整為檢核高價值正式動作（例如 `HitReact` + `Stagger` 或 `Summon` + `WildAlert`），讓 QA 審查直接覆蓋正式遊戲體驗。
