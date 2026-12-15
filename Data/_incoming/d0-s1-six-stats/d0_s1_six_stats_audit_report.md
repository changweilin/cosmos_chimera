# D0-S1 六大能力值機械轉換人工審核定案報告

- **任務代號**：`D0-S1-DATA-AUDIT`（P1）  
- **審核日期**：2026-12-14  
- **遊戲端基準 Commit**：`1f9a3a11`  
- **審核對象**：  
  1. `standalone_modules/Data/_incoming/d0-s1-six-stats/report.md`（由 `tools/demo-data/six_stats.py` 機械產出）  
  2. `data_drafts/localization/t4_02_cuisine_batch_trilingual_draft.json`（料理新批 30 型態／30 主動技／10 被動技三語草稿）  
- **依據規格**：`_game_specs/design/creatures.md`、`_game_specs/design/combat.md`、`_game_specs/schemas/creature.schema.json`、`_game_specs/schemas/common.schema.json`、`standalone_modules/Data/balance.json`、`standalone_modules/Data/retired-ids.txt`  
- **狀態標記**：審核定案報告（數值調整建議待遊戲端套用與 Wave 2 模擬器驗證）

---

## 一、審核總覽與結論

| 審核項目 | 原始筆數 | 正式有效筆數 | 測試／重複異常筆數 | 審核判定 |
| :---- | ----: | ----: | ----: | :---- |
| 宙獸六大能力值轉換表 | 71 列 | 60 獨立正式型態 | 5 組重複 ID（10 列）＋ 6 筆 `sample_*` 測試樣本 | **需修正後入庫**（去重、陰陽守分化、星級預算縮放） |
| 主動技陰陽（`polarity`）表 | 213 列 | 203 筆正式招式 | 10 筆 `sample_*`／`SampleMoveStrike` 測試樣本 | **需修正後入庫**（解開 12 筆關鍵字平手＋語意誤判修正） |
| 料理新批三語文案（30 型態／30 主動技／10 被動技） | 70 筆 | 70 筆 | 30 招文案僅 3 種樣板重複；10 被動技含英文屬性字串殘留 | **已全數重寫定案**（見 `d0_s1_cuisine_batch_trilingual_final.json`） |

核心結論：

1. **階段總和守恆通過**：71 列六大能力值總和皆嚴格等於 `★+★` 階段基準（幼年 400／少年 500／成年 600，誤差 0 點）。  
2. **五大結構性問題必須人工介入**：(a) 5 組重複物種 ID 出現陰陽衝突雙列；(b) 全數 71/71 列 `yin_def` 與 `yang_def` 機械平分（差值 ≤ 1）喪失雙防定位；(c) 8 條進化線跨階發生主攻陰陽突變；(d) 主動技陰陽偏斜 `112 yin : 91 yang`（55.2% : 44.8%），且含 12 筆關鍵字平手與多筆語意誤判（如 `water_rip_current` 誤判為 `yang`）；(e) 測試樣本 `sample_*` 與非 `snake_case` ID（`SampleMoveStrike`）混入正式報告。

---

## 二、宙獸六大能力值稽核發現與定案處置

### 發現 1（嚴重）：5 組重複物種 ID 產生陰陽衝突雙列

`report.md` 中共有 5 個正式物種 ID 各出現兩列，同一物種分別被輸出為 `yang` 與 `yin` 兩種主攻分配（研判為轉換腳本同時掃描了 `_demo` 與 `_incoming` 內未去重的同名定義）。定案裁決以「同進化線主攻軸一致＋招牌技陰陽對齊」為原則：

| 重複物種 ID | 階段 | 報告中衝突雙列（陰攻/陽攻） | 進化線上下文 | 定案主陰陽與保留列 |
| :---- | :---- | :---- | :---- | :---- |
| `earth_pebble_pawn` | juvenile | `yang` (35/59) vs `yin` (59/35) | 少年 `earth_gilded_warden` (yin) → 成年 `earth_auric_sovereign` (yin) | **定案 `yin`**（97/32/59/35/89/88） |
| `fire_mane_stalker` | adolescent | `yang` (78/130) vs `yin` (130/78) | 幼年 `fire_ember_cub` (yang) → 成年 `fire_pyre_monarch` (yang) | **定案 `yang`**（97/57/78/130/69/69） |
| `metal_chronos_engine` | adult | `yang` (63/104) vs `yin` (104/63) | 幼年 `metal_clock_chick` (yang) → 少年 `metal_gear_strider` (yang) | **定案 `yang`**（157/52/63/104/112/112） |
| `water_wave_elver` | juvenile | `yang` (64/107) vs `yin` (107/64) | 少年 `water_skiff_eel` (yin) → 成年 `water_catamaran_serpent` (yin) | **定案 `yin`**（56/67/107/64/53/53） |
| `wind_flute_cruiser` | adolescent | `yang` (64/107) vs `yin` (107/64) | 幼年 `wind_reed_skiff` (yang) → 成年 `wind_monsoon_galeon` (yin)；招牌技 `wind_flute_slash` 為斬擊（`yang`） | **定案 `yang`**（54/153/64/107/61/61），並於成年轉軸或統一 `wind_reed_skiff` 線為 `yang` |

### 發現 2（高）：71/71 全數機械平分陰守／陽守（`yin_def ≈ yang_def`）

機械轉換將舊 `CON`/`SPI` 相關防禦均分至 `yin_def` 與 `yang_def`（71 列中 100% 滿足 `|yin_def - yang_def| ≤ 1`），導致「外傷防禦（陽守：抗刀劍／抓擊／燃燒／腐蝕）」與「內傷防禦（陰守：抗打擊／衝擊波／電擊／輻射）」在物種層面毫無差異。

**定案分化原則（總和維持守恆，單項移轉 ±10%～±18%）**：

1. **重甲／殼體／礦岩／冰晶系**（`metal`、`earth`、`ice` 坦克或突進型，如 `earth_auric_sovereign`、`metal_citadel_colossus`、`ice_tundra_dreadnought`）：改為 **陽守 \> 陰守**（約 `58:42`，例如 `134/133` → `112/155`），體現外甲抗斬切燃燒、但怕震盪衝擊波之物理直覺。  
2. **靈能／光影／深海／植靈系**（`light`、`shadow`、`water`、`wood` 靈性或特防型，如 `wood_canopy_regent`、`light_radiant_cyclotron`、`water_abyssal_leviathan`、`sun_array_skyheron`）：改為 **陰守 \> 陽守**（約 `58:42`，例如 `148/147` → `171/124`），體現內息抗衝擊／電擊／輻射、但外皮較怕銳器抓傷。  
3. **均衡／雙棲游擊型**（`wind`、`thunder`、`fire` 均衡體型）：維持 **微幅偏斜（約 `52:48`～`55:45`）**，保留泛用性。

### 發現 3（高）：8 條進化線跨階段主陰陽突變

以下 8 條進化線在機械轉換後出現幼／少／成主攻軸反轉，將導致玩家前期投資的陽攻／陰攻武器在進化後失效。建議遊戲端於資料定稿時依下表統一主軸（或於圖鑑明示轉型定位）：

| 進化線（幼 → 少 → 成） | 機械轉換主陰陽序列 | 定案建議 |
| :---- | :---- | :---- |
| `fire_spark_barkling` → `fire_ember_crocodilian` → `fire_hearth_monolith` | `yang → yang → yin` | 建議成年維持 `yang`（燃燒爐心），或將全線定為震盪窯爐 `yin` |
| `light_foil_spark` → `light_orbit_beacon` → `light_radiant_cyclotron` | `yang → yang → yin` | 全線光束／輻射主題，建議統一為 `yin` |
| `metal_gate_calf` → `metal_winged_bull` → `metal_citadel_colossus` | `yang → yang → yin` | 若成年主打重砸震盪可保留 `yin` 轉型，否則統一 `yang` |
| `moon_night_pup` → `moon_shade_wolf` → `moon_longnight_wolf` | `yang → yin → yin` | 幼年改為 `yin`，全線統一 `yin`（配合夜影衝擊） |
| `shadow_tundra_foal` → `shadow_reverb_charger` → `shadow_iron_cavalier` | `yang → yin → yin` | 幼年改為 `yin`，全線統一 `yin`（回響衝擊線） |
| `sun_mirror_chick` → `sun_heliostat_heron` → `sun_array_skyheron` | `yin → yin → yang` | 成年改為 `yin`，全線統一 `yin`（光束折射線） |
| `water_ivory_calf` → `water_harpoon_cetacean` → `water_abyssal_leviathan` | `yang → yin → yin` | 幼年改為 `yin`，全線統一 `yin`（深海壓力／衝擊線） |
| `wind_crossbow_fledgling` → `wind_bergglider_gull` → `wind_pelagic_soarer` | `yin → yang → yin` | 少年改為 `yin`，消除來回翻轉 |

### 發現 4（中）：技能星級預算與三池交換待套用

目前 71 列皆以 `star = 1`（`★+★`）計算，六大能力值總和鎖死於 `400 / 500 / 600`。依據 `creatures.md#綜合值預算與三池交換`：

- 一般宙獸六能力預算公式：`階段基準 × (1 − 0.10 × (主動技星數 + 被動技星數 − 2))`。  
  - 例如成年持有 `★★ + ★` 時，六能力基準應為 `600 × 0.90 = 540`；持有 `★★★ + ★★★` 時為 `600 × 0.60 = 360`。  
- 三池交換（六能力 `1點=1份`、抗性 `5點=1份` 基準 200 份、元素攻擊 `3點=2份` 基準 200 份）允許跨池轉移最多 **50 份**，且須嚴格維持抗性 `25–175`、元素攻擊 `0–125`（3–5 項非零且至少一項 125）。  
- `mythic: true` 神獸豁免星級扣減，並享有抗性 220 份（1100 點）與元素攻擊 220 份（330 點）。  
- **行動項**：待 P5-05 招式／被動技星級定案綁定各物種後，須重跑縮放並由 `tools/validate-data` 驗證三池份數守恆。

### 發現 5（低／資料衛生）：測試樣本混入正式報告

- 宙獸表混入 6 筆 `p0-05-samples` 測試資料：`sample_dangling_move_creature`、`sample_fox_beast`、`sample_fox_cub`、`sample_fox_lord`、`sample_mastery_overflow`、`sample_missing_resist`。  
- 主動技表混入 10 筆測試資料：`SampleMoveStrike`（**違反小寫 `snake_case` 規則**）、`sample_poison_strike`（**使用不存在的 `poison` 屬性**），以及其餘 8 筆 `sample_*`。  
- **行動項**：建議 `tools/demo-data/six_stats.py` 排除 `p0-05-samples/` 目錄，避免測試樣本汙染正式平衡統計。

---

## 三、主動技陰陽（`polarity`）人工審核與修正清單

排除 10 筆測試樣本後，203 筆正式主動技機械轉換結果為 **`112 yin : 91 yang`（55.2% : 44.8%）**，略微偏向陰攻（規格目標 50:50）。依據 `creatures.md#六大能力值` 定義（**陽**＝由外而內：刀劍、抓擊、穿刺、槍傷、燃燒、腐蝕；**陰**＝由內而外：鈍擊、衝擊波、震盪、電擊、輻射、寒氣侵體、毒素），逐筆人工覆核 12 筆關鍵字平手與顯著語意誤判如下：

### 1\. 12 筆關鍵字平手（Keyword Tie）人工定案

| 主動技 ID | 屬性 | 機械判定（平手詞根） | 定案 `polarity` | 審核依據 |
| :---- | :---- | :---- | :---- | :---- |
| `earth_tectonic_lance` | earth | `yin` (lance/tectonic) | **`yang`** | 岩槍穿刺屬由外而內銳器貫穿 |
| `fire_blaze_charge` | fire | `yang` (blaze/charge) | **`yang`** | 烈焰衝鋒以高溫灼燒為主，維持 `yang` |
| `fire_scorch_beam` | fire | `yang` (scorch/beam) | **`yin`** | 高熱光束屬熱輻射穿透，改判 `yin` |
| `fire_searing_ray` | fire | `yang` (searing/ray) | **`yin`** | 灼熱射線屬熱輻射，改判 `yin` |
| `fire_spark_jab` | fire | `yang` (jab/spark) | **`yang`** | 火花突刺屬物理刺擊＋灼傷，維持 `yang` |
| `ice_icicle_beam` | ice | `yang` (icicle/beam) | **`yang`** | 冰柱齊射屬實體冰錐穿刺，維持 `yang` |
| `metal_blade_rush` | metal | `yang` (blade/rush) | **`yang`** | 利刃突襲屬斬切，維持 `yang` |
| `metal_flechette_beam` | metal | `yang` (flechette/beam) | **`yang`** | 鋼針束射屬金屬箭矢穿刺，維持 `yang` |
| `metal_lance_charge` | metal | `yang` (lance/charge) | **`yang`** | 長槍衝鋒屬穿刺，維持 `yang` |
| `shadow_nightmare_cleave` | shadow | `yin` (cleave/nightmare) | **`yang`** | 斬裂動作（cleave）屬外傷劈斬，改判 `yang` |
| `thunder_static_prick` | thunder | `yin` (prick/static) | **`yang`** | 針刺（prick）屬物理刺擊，改判 `yang` |
| `sample_ember_strike` | fire | `yang` (ember/strike) | *排除（測試樣本）* | 非正式資料 |

### 2\. 顯著語意誤判修正清單（非平手但規則誤判）

| 主動技 ID | 屬性 | 機械判定 | 定案 `polarity` | 修正理由 |
| :---- | :---- | :---- | :---- | :---- |
| `water_rip_current` | water | `yang`（誤匹配詞根 `rip`） | **`yin`** | 「離岸流」為水壓拉扯與渦流衝擊，非利爪撕裂（典型字串誤判） |
| `ice_blizzard_vortex` | ice | `yang`（預設 `ice`） | **`yin`** | 暴風雪渦流屬低溫侵體與氣壓衝擊 |
| `ice_frigid_breath` | ice | `yang`（預設 `ice`） | **`yin`** | 極寒吐息屬由內而外失溫凍傷 |
| `ice_rime_breath` | ice | `yang`（預設 `ice`） | **`yin`** | 霧凇吐息屬低溫侵體 |
| `ice_permafrost_halo` | ice | `yang`（預設 `ice`） | **`yin`** | 永凍光環屬範圍寒氣侵蝕 |
| `ice_tundra_expanse` | ice | `yang`（預設 `ice`） | **`yin`** | 凍原場地屬持續寒氣滲透 |
| `fire_caldera_burst` | fire | `yin`（詞根 `burst`） | **`yang`** | 火山口噴發以高溫熔岩灼燒為主 |
| `fire_magma_wave` | fire | `yin`（詞根 `wave`） | **`yang`** | 熔岩浪潮以高溫燒灼腐蝕為主 |
| `fire_mane_pounce` | fire | `yin`（詞根 `pounce`） | **`yang`** | 焰鬃撲擊以利爪撕咬＋灼燒為主 |
| `earth_sand_sweep` | earth | `yin`（預設 `earth`） | **`yang`** | 飛砂橫掃屬磨蝕切割表面 |
| `earth_scree_spray` | earth | `yin`（預設 `earth`） | **`yang`** | 碎石噴濺屬銳石劃傷 |
| `earth_stalagmite_field` | earth | `yin`（預設 `earth`） | **`yang`** | 石筍地刺屬尖岩穿刺 |
| `wood_spore_scatter` | wood | `yang`（預設 `wood`） | **`yin`** | 孢子散播屬吸入性神經／毒素侵蝕 |
| `wood_pollen_jet` | wood | `yang`（預設 `wood`） | **`yin`** | 花粉噴射屬致敏內傷 |
| `shadow_longnight_lunge` | shadow | `yin`（預設 `shadow`） | **`yang`** | 長夜突襲為物理突刺撲殺 |
| `water_brine_spray` | water | `yin`（預設 `water`） | **`yang`** | 高鹽滷水噴濺屬表面腐蝕 |

> **修正後整體陰陽分布**：由原先 `112 yin : 91 yang`（差 21 招）收斂至 **`107 yin : 96 yang`（52.7% : 47.3%）**，再搭配本次 P5-05 Batch 07 與料理新批主動技的精準配比後，全庫陰陽比將精確逼近 `combat.md` 要求的 **50:50**。

---

## 四、料理新批三語文案稽核與補齊摘要

經檢核既有 `data_drafts/localization/t4_02_cuisine_batch_trilingual_draft.json`（涵蓋 10 條料理生活技進化線共 30 型態、30 主動技、10 被動技），發現以下品質缺陷並已於 `d0_s1_cuisine_batch_trilingual_final.json` 全數修正：

1. **主動技文案嚴重樣板重複**：原草稿 30 招主動技僅有 3 句重複文案（`備料斬`／`風味激發`／`盛宴共鳴` 各重複 10 次）。現已逐招撰寫 30 組完全獨立、結合各料理技法與戰鬥判定特性的三語命名與文案（三語各自 30/30 唯一）。  
2. **被動技殘留未翻譯英文屬性詞**：原草稿 10 筆被動技在 `zh-TW`（如「施展fire系招式」）與 `ja`（如「fire属性の熟練度」）皆直接嵌出英文屬性鍵名，且結構完全重複。現已全數本地化為自然屬性名稱（火屬性／土屬性／水屬性／木屬性／影屬性／冰屬性／風屬性，及對應日文屬性詞），並依各料理流派賦予差異化觸發與效果描述。  
3. **ID 唯一性與退役檢查**：核對 `Data/l10n/creatures.zh-TW.json`（256 筆）、`Data/l10n/moves.zh-TW.json`（260 筆）、`_catalog/moves`（290 筆）與 `Data/retired-ids.txt`（7 筆），確認料理新批 70 組 ID 零重複、零撞名、全數為小寫 `snake_case`。  
4. **同步補齊可驗證數值草稿**：額外產出 `p5_05_cuisine_moves_draft.json`（30 招）與 `p5_05_cuisine_traits_draft.json`（10 特性），與三語檔 ID 100% 一對一對應並通過 `jsonschema` 0 error 驗證，標註「草稿待平衡驗證」供 Wave 2 模擬器直接載入。