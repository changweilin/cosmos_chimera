# 生活技對應戰鬥效果（Field Utilities Combat Effects）

本文件定義全部 **80 項**生活技（40 主動技 Move＋40 被動技 Trait）對應的戰鬥效果規格。真實資料來源為 `Data/field-utilities/field-utilities.json`（schema：`Data/schemas/field-utility.schema.json`，由 `tools/validate-data` 驗證）；場外功能、器皿生效規則與屬性契合表見 [field-utilities.md](field-utilities.md)，十元素異常狀態定義見 [status-ailments.md](status-ailments.md)。

## 1. 設計與多維平衡規則

- **星級分布（生活技無 3 星，58 : 22 : 0）**：全 80 項分為 **★ 58（72.5%）／★★ 22（27.5%）／★★★ 0（0%）**（主動 28/12/0、被動 30/10/0；10 項進階地形被動皆為 ★★）。★★ 約 **1.18×** 預算，且均附 `downgraded`（★ 版 1.00×）供副手降格。
- **主動技配比與 1 主 1 被合一**：40 主動技包含 **16 純傷害 (`damage`)／16 傷害帶狀態 (`both`)／8 純狀態 (`effect`)**；32 招傷害型依象限精確均分為 **陽×近 8／陽×遠 8／陰×近 8／陰×遠 8**（近 16 / 中 8 / 遠 8），涵蓋全部 **10 種元素異常**。當宙獸或任務線持有生活技時，生活主動技直接佔據 `signature_move`（`fu_move_<utility>`）、生活被動技佔據 `trait`（`fu_trait_<utility>`），並補齊對應另一端戰鬥技（多屬性必不同屬）。
- **統一平衡模型**（見 [combat.md#主動技效果與代價](combat.md#主動技效果與代價) 與 `tools/tests/test_move_balance.py`）：
  - 基礎 eDPS：`melee`（`front` 32.0 ＞ `sweep` 27.0 ＞ `line+dash` 26.0 ＞ `burst(caster)` 23.5）＞ `mid`（`line` 21.0 ＞ `cone` 18.5 ＞ `line+dash` 17.5 ＞ `arc` 16.5 ＞ `burst(target)` 15.5 ＞ `field` 5.2）＞ `long`（`line` 14.5 ＞ `cone` 12.8 ＞ `line+dash` 12.2 ＞ `arc` 11.8 ＞ `burst(target)` 11.0 ＞ `field` 4.6）。
  - **反比修正**：命中率、射程、範圍越大，以及狀態附加越強／機率越接近 100%，基礎傷害依反比折算；支援 `effect_chance < 100` 機率判定。
  - **正比代價**：較長前搖（`windup_ms`）、自損 HP（`self_cost_hp_percent`）與自身負面 `self_effects`（狂戰士類）依正比補償 eDPS 或治療量；治療型 `heal_percent_max_hp` 與威力預算同源換算。

## 2. 生活主動技戰鬥效果（40 項，符籙卡片副手可提供）

| `utility` | 星 | 屬性 | 象限 | 型態／射程(m) | 威力 / CD(s) | 命中 | eDPS | 戰鬥效果（★★ 括號為副手 ★ 版） |
|---|---:|---|---|---|---:|---:|---:|---|
| `open_obstacle` | ★★ | 金 | 陽×近 | front 2.4 | 72 / 2.7 | 95 | 25.3 | **裂甲 `sunder`** +65；（★：P69 / **裂甲 `sunder`** +47） |
| `dive` | ★★ | 水 | 陰×近 | burst(self) 3.2 | 67 / 3.2 | 95 | 19.9 | 水抗 -16；4.5s；（★：P61 / 水抗 -12） |
| `fly` | ★★ | 光 | 陰×遠 | line+dash 16 | 74 / 3.5 | 95 | 20.1 | 純傷害；（★：P63） |
| `levitate` | ★★ | 風 | 陽×遠 | field(6s) 18 | 8 / 11.5 | 95 | 4.0 | **紊流 `turbulent`** +28；（★：P7 / **紊流 `turbulent`** +20） |
| `steal_item` | ★★ | 影 | 陽×近 | front 2.2 | 48 / 1.6 | 100 | 30.0 | 閃避 -18%；機率 75%；4.5s；（★：P44 / 閃避 -13%） |
| `quick_escape` | ★ | 雷 | 陰×近 | burst(self) 2.6 | 45 / 2.7 | 100 | 16.7 | **感電 `shock`** +50 |
| `mount` | ★ | 雷 | 陰×近 | line+dash 3.2 | 54 / 2.1 | 95 | 24.4 | 純傷害 |
| `return_village` | ★★ | 木 | 純輔助 | self 0 | 0 / 8 | 100 | — | 自身移速 +30%；6s；（★：9s / 移速 +20%） |
| `party_stealth` | ★ | 木 | 純輔助 | self 0 | 0 / 9.5 | 100 | — | 自身閃避 +18%；4s |
| `weather_control` | ★★ | 風 | 純輔助 | self 0 | 0 / 12 | 100 | — | 自身全CD -24%；8s；（★：13s / 全CD -16%） |
| `fishing` | ★ | 冰 | 陽×遠 | line 16 | 60 / 2.8 | 95 | 20.4 | 純傷害 |
| `cook_fire` | ★ | 火 | 陽×近 | burst(self) 2.8 | 48 / 2.6 | 95 | 17.5 | **灼燒 `burn`** +50 |
| `campfire_revive` | ★★ | 火 | 純輔助 | ally 12 | 0 / 12 | 100 | — | 隊友回復 29% 最大HP；自耗HP 8%；（★：回復 24% 最大HP） |
| `hunt_ground` | ★★ | 雷 | 陽×近 | line+dash 3 | 71 / 2.3 | 95 | 29.3 | 純傷害；（★：P60） |
| `hunt_sky` | ★★ | 風 | 陽×遠 | line 22 | 64 / 3.8 | 100 | 16.8 | 純傷害；（★：P54） |
| `set_trap` | ★★ | 土 | 純輔助 | field(6s) 12 | 0 / 10.5 | 95 | — | 目標移速 -32%；4s；（★：11.5s / 移速 -22%） |
| `cast_net` | ★ | 水 | 陽×遠 | arc 14 | 63 / 3.4 | 90 | 16.7 | 純傷害 |
| `harvest_crops` | ★ | 木 | 陽×近 | sweep 2.4 | 51 / 2.3 | 95 | 21.1 | **纏毒 `toxin`** +45 |
| `craft_smelt_metal` | ★ | 金 | 陰×近 | burst(self) 2.6 | 56 / 2.5 | 100 | 22.4 | 純傷害 |
| `craft_smelt_thunder` | ★ | 雷 | 陰×遠 | line 20 | 41 / 3.6 | 95 | 10.8 | **感電 `shock`** +50 |
| `craft_weave_wind` | ★ | 風 | 陽×遠 | line 20 | 52 / 3.4 | 95 | 14.5 | 純傷害 |
| `craft_weave_shadow` | ★ | 影 | 陽×遠 | cone 20 | 46 / 3.4 | 95 | 12.9 | 純傷害 |
| `craft_tailor_shadow` | ★ | 影 | 陰×近 | sweep 2.4 | 49 / 2.1 | 100 | 23.3 | 命中 -12；機率 75%；4s |
| `craft_tailor_light` | ★ | 光 | 陰×遠 | line 22 | 46 / 3.2 | 100 | 14.4 | 純傷害 |
| `craft_smith_fire` | ★ | 火 | 陽×遠 | arc 14 | 59 / 3.4 | 95 | 16.5 | 純傷害 |
| `craft_smith_earth` | ★ | 土 | 陰×近 | front 2.2 | 66 / 2.8 | 95 | 22.4 | **重壓 `weighted`** +55 |
| `craft_carpentry_earth` | ★ | 土 | 陽×近 | front 2.2 | 44 / 1.3 | 95 | 32.2 | 純傷害 |
| `craft_carpentry_wind` | ★ | 風 | 陽×遠 | cone 14 | 58 / 3 | 95 | 18.4 | 純傷害 |
| `craft_jewelcraft_earth` | ★ | 土 | 陰×遠 | burst(tgt) 14 | 69 / 4 | 90 | 15.5 | 純傷害 |
| `craft_jewelcraft_ice` | ★ | 冰 | 陰×遠 | arc 18 | 35 / 3.6 | 95 | 9.2 | **霜凍 `frostbite`** +45 |
| `craft_dye_water` | ★ | 水 | 陰×遠 | cone 13 | 49 / 3.2 | 95 | 14.5 | **潮濕 `soaked`** +55 |
| `craft_dye_light` | ★ | 光 | 陰×遠 | burst(tgt) 20 | 33 / 3.8 | 95 | 8.2 | **炫盲 `dazzle`** +55 |
| `craft_enchant_fire` | ★ | 火 | 陰×近 | burst(self) 2.8 | 49 / 2.8 | 95 | 16.6 | **灼燒 `burn`** +55；自:火專精 +14、火抗 -12 |
| `craft_enchant_shadow` | ★ | 影 | 純輔助 | field(5s) 16 | 0 / 11.5 | 95 | — | 目標**蝕影 `eclipse`** +32 |
| `swim` | ★ | 水 | 陽×近 | line+dash 2.8 | 49 / 2.3 | 95 | 20.2 | **潮濕 `soaked`** +50 |
| `chill_brew` | ★★ | 冰 | 陰×遠 | burst(tgt) 15 | 49 / 4.2 | 95 | 11.1 | **霜凍 `frostbite`** +70；（★：4.5s / **霜凍 `frostbite`** +50） |
| `repair_weapon` | ★ | 金 | 陽×近 | front 2.2 | 54 / 1.6 | 95 | 32.1 | 純傷害 |
| `repair_armor` | ★ | 木 | 純輔助 | self 0 | 0 / 9 | 100 | — | 自身格擋減免 +20；6s；自:失衡槽 +14% |
| `cliff_climb` | ★ | 冰 | 陰×近 | line+dash 3 | 63 / 2.4 | 95 | 24.9 | 純傷害 |
| `illuminate` | ★ | 光 | 純輔助 | cone 18 | 0 / 8.5 | 100 | — | 目標**炫盲 `dazzle`** +75 |

## 3. 生活被動技戰鬥效果（40 項，琉璃珠副手可提供）

| `utility` | 星 | 契合屬性 | 觸發條件 | 戰鬥效果（★★ 括號內為副手 ★ 版） |
|---|---:|---|---|---|
| `immune_laboratory` | ★★ | 金 | `always` | 金抗 +20、命中 +12（★：金抗 +14、命中 +8） |
| `immune_rainforest` | ★★ | 木 | `on_summon(duration_ms=1000)` | 回復 14% 最大HP（★：回復 9% 最大HP） |
| `immune_deep_sea` | ★★ | 水 | `always` | 水抗 +20、失衡槽 +18%（★：水抗 +14、失衡槽 +12%） |
| `immune_volcano` | ★★ | 火 | `on_hit_taken(element=fire, duration_ms=5000)` | 火專精 +30（★：火專精 +22） |
| `immune_cave` | ★★ | 土 | `always` | 土抗 +20、格擋減免 +12（★：土抗 +14、格擋減免 +8） |
| `immune_ice_cap` | ★★ | 冰 | `always` | 冰抗 +20、水抗 +12（★：冰抗 +14、水抗 +6） |
| `immune_tower` | ★★ | 雷 | `on_move_used(element=thunder, duration_ms=4000)` | 雷CD -14%、移速 +12%（★：雷CD -8%、移速 +6%） |
| `immune_space` | ★★ | 風 | `always` | 射程 +15%、閃避 +12%（★：射程 +9%、閃避 +6%） |
| `immune_labyrinth` | ★★ | 影 | `on_ally_swap(duration_ms=6000)` | 閃避 +20%、爆率 +12（★：閃避 +12%、爆率 +6） |
| `immune_temple` | ★★ | 光 | `on_hp_above(percent=65)` | 光專精 +20、全CD -10%（★：光專精 +14、全CD -6%） |
| `catch_rate_up` | ★ | 金/光/木 | `on_hp_below(percent=50)` | 命中 +15 |
| `prevent_escape` | ★ | 冰/影 | `on_move_used(element=ice, duration_ms=4000)` | 射程 +8%、命中 +6 |
| `drop_rate_up` | ★ | 土/金/影 | `on_move_used(element=earth, duration_ms=4000)` | 爆傷 +18 |
| `scout_potential` | ★ | 光/金/雷 | `on_summon(duration_ms=6000)` | 命中 +10、爆率 +6 |
| `egg_hatch_boost` | ★ | 火/光 | `on_hp_cross_below(percent=40, duration_ms=1000)` | 回復 12% 最大HP |
| `magnet_pickup_double` | ★ | 金/雷 | `on_hit_taken(element=any, duration_ms=4000)` | 金專精 +7、失衡槽 +6% |
| `forage_berries` | ★ | 木 | `on_ally_swap(duration_ms=1000)` | 回復 8% 最大HP |
| `produce_milk` | ★ | 木/土 | `on_hp_cross_below(percent=50, duration_ms=1000)` | 回復 12% 最大HP |
| `culinary_prep` | ★ | 冰/木/金/水 | `on_summon(duration_ms=5000)` | 全CD -12% |
| `gather_essence` | ★ | 土/冰/金 | `on_move_used(element=earth, duration_ms=4000)` | 土專精 +10 |
| `craft_smelt_fire` | ★ | 火 | `on_move_used(element=fire, duration_ms=4000)` | 火專精 +16 |
| `craft_weave_wood` | ★ | 木 | `always` | 閃避 +10%、移速 +6% |
| `craft_tailor_wood` | ★ | 木 | `always` | 木抗 +12、格擋減免 +6 |
| `craft_smith_metal` | ★ | 金 | `always` | 格擋減免 +12、失衡槽 +8% |
| `craft_carpentry_wood` | ★ | 木 | `always` | 射程 +12% |
| `craft_jewelcraft_light` | ★ | 光 | `always` | 爆傷 +16 |
| `craft_dye_wood` | ★ | 木 | `on_hit_taken(element=any, duration_ms=4000)` | 閃避 +16% |
| `craft_enchant_light` | ★ | 光 | `on_move_used(element=light, duration_ms=4000)` | 光CD -12% |
| `freeze_prep` | ★ | 冰 | `always` | 灼燒異常抗性 +35、火抗 +10 |
| `forage_fungi` | ★ | 影/土 | `on_hp_below(percent=45)` | 閃避 +18% |
| `ferment_cure` | ★ | 水/木/影 | `always` | 纏毒異常抗性 +35、水抗 +8 |
| `smoke_dry` | ★ | 風/火 | `on_hp_above(percent=70)` | 移速 +14% |
| `ice_stride` | ★ | 冰/水 | `always` | 移速 +12% |
| `sense_treasure` | ★ | 金/雷/光 | `always` | 爆率 +9 |
| `weather_ward` | ★ | 冰/雷/水 | `always` | 冰抗 +6、雷抗 +6、水抗 +6、全異常抗性 +12 |
| `camp_beacon` | ★ | 雷/火/金 | `on_ally_swap(duration_ms=5000)` | 格擋減免 +14 |
| `salvage_gear` | ★ | 金/火/冰 | `on_move_used(element=metal, duration_ms=4000)` | 爆傷 +16 |
| `merchant_haggle` | ★ | 水/風 | `on_ally_swap(duration_ms=5000)` | 全CD -10% |
| `vessel_salvage` | ★ | 影/雷 | `on_hp_below(percent=50)` | 閃避 +16% |
| `mentor_train` | ★ | 光/木 | `on_summon(duration_ms=5000)` | 光專精 +14 |
