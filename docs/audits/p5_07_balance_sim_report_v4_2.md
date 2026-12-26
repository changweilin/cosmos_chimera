# P5-07 v4.2 招式調桿與零和平衡驗證報告

- **任務 ID**：`P5-07-V4-2-ZERO-SUM-BALANCE`
- **日期**：2026-12-26
- **衍生自**：`p5_07_balance_tuning_patch_v4_1.json`
- **補丁檔**：`Data/_incoming/p5-07-balance-tuning/p5_07_balance_tuning_patch_v4_2.json`
- **狀態**：`🟨` 待人工審核（未合入 `Data/_catalog/`，未修改 `Data/balance.json`）

## 一、v4.1 抗性池反轉根因

v4.1 將 v4 的非零和 `stat_deltas` 以 `1 stat share = 5 resist pts` 硬做跨池零和補償，但 LV50 下兩池邊際效益嚴重不對稱：
- `hp` 經 `scaled_hp`（`×0.3125`）並疊加固定 `hp_base_flat = 600`；`atk`/`def`/`speed` 經 `scaled_stat`（`60/110 ≈ 0.545`）。
- `resist` **不隨等級縮放**，且同時進入傷害公式（每 50 點減傷一半，即 `+5 resist ≈ 6.7%` 減傷）與異常狀態累積公式。
- 結果原本應削弱的 `wind`（+140）、`light`（+240）、`thunder`（+135）暴漲至前 4；原本應強化的 `wood`（-80）、`fire`（-65）、`ice`（-125）、`earth`（-155）跌入後 4，雙 seed 平均極差從基準 `11.65%` 惡化至 **`28.59%`**。

## 二、`Data/_catalog/` 清理與全量驗證

已移除 4 份重複／廢棄舊檔（Drive 備份已確認存在），並依 `tools/demo-data/stage_catalog.py` 規則為 `p5_12_blackhole_19lines--creatures.json` 6 筆補齊 24 地貌 fallback 棲位（權重 1）：
- 移除：`creatures/p5_03_wave1_creatures.json`（32 schema + 24 niche_coverage 錯誤，0 引用）、`creatures/p5-13-black-hole-19lines--creatures.json`（48 重複 ID）、`moves/p5-13-black-hole-19lines--moves.json`（14 重複 ID）、`relations/p5-13-black-hole-19lines--edges.json`（24 重複邊）。
- 補齊棲位：`water_abyssal_tentacle`、`water_tidal_kraken`、`water_abyssal_kraken`、`water_overload_kraken_lord`（`niche_carrion_scavenger`）；`wind_chorus_sheep`、`earth_harness_steed`（`niche_opportunistic_omnivore`）。
- **驗證結果**：
  - `python tools/validate_data.py` → **`0 error(s), 0 warning(s)`**
  - `python tools/validate_data.py --root Data/_catalog` → **`0 error(s), 0 warning(s)`**
  - 清理後範圍：**334 隻宙獸（89 隻成年）／361 招主動技／175 項被動特性**

## 三、v4.2 調整策略與零和驗證

- **`creature_element_adjustments`**：**0 筆**（不再對全屬性套用抗性池補償）。
- **`move_adjustments`**：**53 筆**
  - 以招式 `power`、`cooldown_ms` 與異常 `buildup` 作為主要屬性平衡調桿，全部威力縮放落在 `[-11%, +21%]` 內，並同步對齊備選高 DPS 招式（`wind_gale_claw`、`wind_hurricane_sweep`）以避免 `build_loadout` 切換逃逸。
  - 保留 v4.1 有效修復（`thunder_fulgurite_pierce`、`metal_ratchet_sweep`、`shadow_nihilus_tesseract`、`earth_ration_seal_tribunal`、3 組 P5-05 去重，其中 `wood_cui_forage_berries_infuse` 治療調校為 `28%`、`ice_frostfall_impact` 改為 `resist_mod(ice, -14)` 以維持 `test_move_balance.py` 異常數量 `9..12` 與治療誤差範圍）。
  - 追加修復離群簽名技：`shadow_tidal_pendulum`（修正常規 `7` vs 降階 `48` 倒置，改 `22`/`15`）、`thunder_starblaze_charge`（自傷 `10%→3%`、`cd 1400→2000`）、`metal_rail_slug`（命中 `75→92`）、`earth_monolith_charge`、`earth_trial_cave_surge`、`fire_trial_volcano_surge`、`shadow_ouroboros_eclipse`。
- **`creature_id_adjustments`**：**12 筆**，100% 符合三池零和與 `<= 50` 股上限：
  - 8 隻純池內轉移（`d_stats == 0`）：將浪費的異極性攻擊轉入 `hp`/`yin_def`/`yang_def`。
  - 4 隻低抗性總和宙獸採**反向微量抗性回收**（`d_stats = -6, d_resist = +6`，`shadow_obsidian_king` `750→780`、`moon_longnight_wolf`、`ice_tundra_dreadnought`、`earth_temple_tuskbeast`）。
- **`trait_adjustments`**：沿用 v4.1 8 筆。
- **實體化驗證**：套用 v4.2 補丁至 `Data/_catalog/` 暫存複本後執行 `validate_data.py` → **`12/12` 宙獸、`53/53` 招式、`8/8` 特性，`0 error(s), 0 warning(s)`**。

## 四、40,000 場雙 Seed 模擬對照（LV50 / `adult` / `trials=200`）

| 版本 | `seed=42` 極差（標準差） | `seed=20261214` 極差（標準差） | 雙 Seed 平均極差 | 兩 Seed 極差均值 | `< 5%` 雙 Seed |
|---|---:|---:|---:|---:|:---:|
| Clean Baseline（未套補丁） | `12.28%` (`3.86%`) `wind` 57.06% / `fire` 44.78% | `11.03%` (`3.70%`) `wind` 55.78% / `fire` 44.75% | `11.65%` | `11.65%` | FAIL |
| v4.1（抗性池硬零和） | `28.34%` (`9.64%`) `wind` 66.67% / `earth` 38.33% | `29.28%` (`10.02%`) `wind` 66.86% / `ice` 37.58% | `28.59%` | `28.81%` | FAIL |
| **v4.2（招式調桿＋零和）** | **`3.92%`** (`1.20%`) `metal` 52.25% / `wood` 48.33% | **`3.47%`** (`0.98%`) `metal` 52.58% / `water` 49.11% | **`3.34%`** | **`3.70%`** | **PASS** |

### 十屬性勝率明細（Clean Baseline vs v4.1 vs v4.2 雙 Seed 均值）

| 屬性 | Clean Baseline | v4.1 | v4.2 `seed=42` | v4.2 `seed=20261214` | **v4.2 雙 Seed 均值** |
|---|---:|---:|---:|---:|---:|
| 金 (`metal`) | 53.20% | 56.18% | 52.25% | 52.58% | **52.41%** |
| 土 (`earth`) | 46.12% | 39.11% | 51.25% | 49.72% | **50.48%** |
| 雷 (`thunder`) | 48.29% | 55.20% | 50.28% | 50.33% | **50.30%** |
| 冰 (`ice`) | 47.25% | 38.18% | 50.72% | 49.28% | **50.00%** |
| 光 (`light`) | 53.95% | 62.95% | 50.58% | 49.19% | **49.88%** |
| 風 (`wind`) | 56.42% | 66.77% | 48.53% | 50.69% | **49.61%** |
| 火 (`fire`) | 44.77% | 38.75% | 49.36% | 49.69% | **49.52%** |
| 水 (`water`) | 53.45% | 50.73% | 49.86% | 49.11% | **49.48%** |
| 影 (`shadow`) | 47.28% | 50.09% | 48.83% | 49.58% | **49.20%** |
| 木 (`wood`) | 49.27% | 42.04% | 48.33% | 49.81% | **49.07%** |

## 五、離群診斷（89 成年體 × 40 場 × 2 seeds）

| 指標 | Clean Baseline | v4.2 |
|---|---:|---:|
| 成年體平均勝率 `< 25%` | 11 | **7**（`cr_verdant_aquila_adult`, `metal_chronos_engine`, `wind_pelagic_soarer`, `wood_bamboo_okapi`, `fire_hearth_monolith`, `wind_cipher_chameleon`, `earth_standard_stamp`） |
| 招式任一 seed `< 25%` | 9 | **5**（`wind_hurricane_sweep`, `fire_solar_crucible`, `fire_ash_fan`, `shadow_tidal_pendulum`, `thunder_starblaze_charge`） |
| 特性任一 seed `< 25%` | 12 | **6**（`trait_light_halo_rebound`, `trait_thunder_storm_gallop`, `trait_bh_panoptic_stealth`, `trait_bh_ration_lock`, `trait_metal_aegis_resonance`, `trait_ice_glacial_sightline`） |

## 六、術語與後續

- **術語合規**：`shadow` 統一譯為 **影**（0 筆禁止舊譯名）。
- **後續步驟**：待人工審核確認 v4.2 數值後，再合入 `Data/_catalog/` 並重匯 `Assets/_Project/Data/`；其餘 5 招／6 特性 `< 25%` 離群（多源自 `fu_trait_*` 或非戰鬥型態配裝）可列為 v4.3 細修或維持現狀。
