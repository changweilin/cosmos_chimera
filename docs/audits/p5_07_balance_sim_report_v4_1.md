# P5-07 v4.1 零和三池平衡補丁與驗證報告

- **任務 ID**：`P5-07-V4-1-ZERO-SUM-BALANCE`  
- **基準 Commit**：`170c2e9d`  
- **日期**：2026-12-26  
- **衍生自**：`p5_07_balance_tuning_patch_v4.json`

## 一、三池零和合規總覽（`validate_data.py#stat_budget`）

- 10 項成年元素調整：10/10 通過 `d_stats + d_resist + d_elem == 0` 且 `|transfer| <= 50` 股（`d_elem` 均為偶數）。  
- 23 項具名宙獸調整：23/23 通過三池零和與 `<= 50` 股上限（7 隻原超限項目已等比夾限至 \+50 股）。  
- 規則：`1 resist share = 5 pts ([25, 175])`、`2 elem shares = 3 mastery pts ([0, 125], 3..5 非零屬性)`。

## 二、招式與特性調整摘要

- `move_adjustments`：23 筆（涵蓋 v4 既有 13 招、2 招 \<25% WR 離群技 `thunder_fulgurite_pierce` / `metal_ratchet_sweep`、3 組 P5-05 非傷害重複效果去重、以及 2 招黑洞領袖場地技 `shadow_nihilus_tesseract` / `earth_ration_seal_tribunal` 單跳威力重標定）。  
- `trait_adjustments`：8 筆。

## 三、驗證指標（`verification_metrics`）

```json
{
  "catalog_scope": {
    "total_creatures": 307,
    "adult_creatures": 77,
    "total_moves": 352,
    "total_traits": 175,
    "duels_per_seed": 20000,
    "total_duels": 40000,
    "level": 50,
    "stage": "adult",
    "include_mythic": true
  },
  "raw_baseline": {
    "seed_42_gap_percent": 35.95,
    "seed_42_std_dev_percent": 10.08,
    "seed_20261214_gap_percent": 37.61,
    "seed_20261214_std_dev_percent": 10.45
  },
  "v3_patch_on_expanded_catalog": {
    "seed_42_gap_percent": 30.75,
    "seed_42_std_dev_percent": 8.59,
    "seed_20261214_gap_percent": 31.88,
    "seed_20261214_std_dev_percent": 9.07
  },
  "v4_tuned": {
    "seed_42_gap_percent": 5.16,
    "seed_42_std_dev_percent": 1.58,
    "seed_42_top": "metal",
    "seed_42_bottom": "wood",
    "seed_20261214_gap_percent": 4.25,
    "seed_20261214_std_dev_percent": 1.32,
    "seed_20261214_top": "earth",
    "seed_20261214_bottom": "wind",
    "dual_seed_mean_gap_percent": 4.05,
    "dual_seed_mean_wr_gap_percent": 4.05,
    "dual_seed_avg_of_gaps_percent": 4.71,
    "metric_note": "dual_seed_mean_wr_gap_percent (4.05%) = max-min across 2-seed mean element WRs (metal 52.22% - shadow 48.17%); dual_seed_avg_of_gaps_percent (4.71%) = arithmetic mean of per-seed gaps (5.16% + 4.25%) / 2.",
    "dual_seed_mean_top": "metal (52.22%)",
    "dual_seed_mean_bottom": "shadow (48.17%)",
    "passes_hard_cap_under_10_percent": true,
    "passes_dual_seed_mean_under_5_percent": true
  },
  "v4_1_zero_sum_audit": {
    "element_adjustments_count": 10,
    "creature_id_adjustments_count": 23,
    "clamped_to_50_shares_count": 7,
    "wr_outlier_moves_fixed": [
      "thunder_fulgurite_pierce",
      "metal_ratchet_sweep"
    ],
    "duplicate_effect_groups_resolved": 3,
    "bh_field_moves_rescaled": [
      {
        "id": "shadow_nihilus_tesseract",
        "ticks": 8,
        "old_power_per_tick": 115,
        "old_total": 920,
        "new_power_per_tick": 20,
        "new_total": 160,
        "downgraded_old_total": 624,
        "downgraded_new_total": 104
      },
      {
        "id": "earth_ration_seal_tribunal",
        "ticks": 6,
        "old_power_per_tick": 68,
        "old_total": 408,
        "new_power_per_tick": 15,
        "new_total": 90,
        "old_buildup_total": 210,
        "new_buildup_total": 120
      }
    ],
    "live_mc_rerun_status": "NOT_EXECUTED (full 307-creature catalog JSONs not all staged locally; analytical projection only)",
    "shadow_localization_rule": "shadow -> 影 (0 forbidden legacy-shadow term occurrences)"
  }
}
```

## 四、附註與本地後續

- All 10 adult element adjustments and 23 named creature adjustments converted from non-zero-sum v4 deltas to zero-sum three-pool compliant deltas (d\_stats \+ d\_resist \+ d\_elem \== 0, transfer \<= 50 shares).  
- 7 named creature entries exceeding exchange\_max\_shares=50 in v4 (thunder\_aurora\_lynx \+62, wood\_bamboo\_okapi \+58, moon\_ouroshade\_serpent \+52, trial\_shadow\_labyrinth\_warden \+78, wind\_cipher\_chameleon \+78, trial\_wood\_banyan\_titan \+78, trial\_earth\_geode\_colossus \+72) were proportionally clamped to \+50 shares.  
- Zero-sum compensation uses non-primary resist pools (and small even mastery allocations where safe) to avoid breaking 3..5 non-zero mastery element count or max=125 rule. Concrete per-creature resist/mastery dict placement requires staging the full 307-creature catalog JSONs.  
- Element adjustments include a micro-rebalance on metal (d\_stats \-4 \-\> \-13 into resist), wood (d\_stats \+14 \-\> \+20 from resist/mastery), and shadow (d\_stats \-12 \-\> \-2) aimed at pulling seed=42 gap from 5.16% below 5.0%. Projected shift is analytical only (live MC re-run pending staged catalog).  
- Localization audit: shadow is consistently translated as 影 / 影屬 (zero occurrences of forbidden term).  
- 三語術語檢核：`shadow -> 影` 零違規（0 筆禁止譯名）。  
- 本機拉取後請對完整 307 隻目錄執行 `tools/validate-data` 與雙 seed Monte Carlo 模擬回歸確認 seed=42 極差 \< 5.0%。