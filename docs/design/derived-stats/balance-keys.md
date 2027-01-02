# `Data/balance.json` 鍵值說明

完整公式、曲線與原因見 [derived-stats.md](../derived-stats.md)。

JSON 所有葉節點均為整數。率採千分比（1000=100%），主動技 accuracy 保留整數百分比；距離 mm、速度 mm/s、時間 ms。版本與統計點數也為整數。

| Key | 說明 |
|---|---|
| `model_version` | 公式 / 取整規約版本，現為 1；不是隨機 seed |
| `stat_effective_cap` | 每個 stat 進曲線前的飽和值；接受更大原始輸入但結果相同 |
| `hp.base` | CON=0 的底血 |
| `hp.gain` | 曲線可增加的漸近 HP，最大 HP 不超過 base+gain |
| `hp.half_stat` | HP 增益達一半時的 CON |
| `melee_volume.gain_permille` | 近戰體積在基礎 1000 之上的漸近增益，不是線性尺寸增益 |
| `melee_volume.half_stat` | 近戰體積增益達一半時的 STR |
| `ranged_distance.gain_permille` | 遠程距離在基礎 1000 之上的漸近增益 |
| `ranged_distance.half_stat` | 遠程距離增益達一半時的 STR |
| `ranged_distance.cap_mm` | 乘完倍率後的最終距離硬上限；包含過大的基礎射程 |
| `ranged_distance.horizon_factor_permille` | 星球射程上限 K：可及距離占眼高地平線的千分比（1..1000，定案 775）；見 [星球射程上限](../derived-stats.md#星球射程上限) |
| `ranged_distance.horizon_eye_height_mm` | 星球射程上限 H：平衡基準眼高（1..10000 mm，定案 1700），非即時攝影機高度 |
| `cd.min_permille` | SPI 很大時 CD 倍率的下界；不是固定減掉的毫秒數 |
| `cd.half_stat` | CD 倍率減少量達一半時的 SPI |
| `cd.floor_ms` | 乘完倍率、向上取整後的絕對 CD 下限，原始 CD=0 也適用 |
| `speed.base_mm_s` | AGI=0 的移速 |
| `speed.gain_mm_s` | 移速可增加的漸近量 |
| `speed.half_stat` | 移速增益達一半時的 AGI |
| `evasion.cap_permille` | 閃避漸近上限，400 表 40% |
| `evasion.half_stat` | 閃避達上限一半時的 AGI |
| `hit.floor_permille` | 幾何命中後擲骰的最低機率；50 表 5% |
| `reference_move.cooldown_ms` | 工具預設 / 範例用主動技 CD，正式執行時須傳主動技自己的值 |
| `reference_move.accuracy_percent` | 工具預設 / 範例用主動技命中百分比，100 表 100% |
| `reference_move.base_range_mm` | 工具預設 / 範例用遠程基礎距離，非現有 schema 的新欄位 |
| `stat_budget.base.<stage>` | 六能力值總和的階段基準（★+★）：幼年 400／少年 500／成年 600／超載 720 |
| `stat_budget.per_extra_star_percent` | 精通主動技＋被動技星數每超過 2 一星，預算扣的百分比（10） |
| `stat_budget.tolerance_percent` | validate-data 容許的預算誤差（±5%） |
| `hp.per_point` | 最大 HP ＝ HP 點 × 此值（Q-C72，10）；`hp.base/gain/half_stat` 為舊 CON 曲線，執行期不再使用 |
| `shared_base_stat` | 射程／判定範圍與閃避曲線的共同輸入（全宙獸相同，暫定 100） |
| `damage.ratio_min_permille` / `ratio_max_permille` | 攻守比上下限（250 = ×0.25、4000 = ×4）；守為 0 時取上限 |

| `hit_volume.height_mm` | 所有判定體的總高度（melee 乘線性倍率）；下限 2，讓半高至少 1 mm |
| `hit_volume.front_width_mm` / `line_width_mm` | front / line 矩形寬度 |
| `hit_volume.sweep_angle_deg` / `cone_angle_deg` | 扇形全角（度） |
| `hit_volume.arc_landing_radius_mm` / `field_radius_mm` | arc 落點與 field 的圓半徑 |
| `hit_volume.target_cast_mid_mm` / `target_cast_long_mm` | 目標點爆發的基礎施法距離，再乘 g(STR) |

`hit_volume` 為 P2-04 的全域預設，規則見 [combat.md#判定體](../combat.md)。

`stage` 為 `juvenile / adolescent / adult`。階段不參與衍生值計算，避免進化時再乘一次倍率。半飽和值不必與軟設計帶上界相等。
`P=1000` 與百分比單位 `100` 是移植協定，非可調平衡係數。參考實作對可移植係數範圍與正下限有明確檢查，見設計文件。

重產黃金向量：`python tools/balance/derived_stats.py --write-golden`。
測試：`python -m unittest discover -s tools/balance -p "test_*.py"`。
繪圖：`python tools/balance/plot_curves.py`（直接寫 SVG，僅標準函式庫）。

`python tools/validate_data.py` 不掃描 `balance.json`；係數型別 / 算術包絡由參考 loader（`tools/balance` 測試）與 C# `DerivedStatsCoefficients` 建構子檢查。
| `field.tick_ms` | Q-C17：場地兩次結算的間隔；放置當下即結算第一次 |
| `effects.multiplier_min_percent` / `multiplier_max_percent` | P2-09：相對百分比效果（cd/evasion/speed/range）加總後的倍率 100+Σ 夾在此區間（暫定 10–300） |
| `crit.base_rate_permille` / `base_damage_percent` | 暴擊基礎爆率（50 = 5%）與爆傷倍率（150 = ×1.5）；`crit_rate_mod`／`crit_damage_mod` 以百分點加上去（[combat.md#暴擊](../combat.md#暴擊)） |
| `team.switch_cooldown_ms` | P2-06 共用切換冷卻：換手或主動收回後開始；開場召喚與倒下後補位不觸發，但會等冷卻結束 |
| `player.max_hp` | 玩家角色固定 HP，不由能力值推導（P2-06 暫定） |
| `player.roll_duration_ms` | 一次翻滾全長 |
| `player.roll_invulnerable_ms` | 從翻滾開始算的無敵幀長度，≤ 翻滾全長；區間 [開始, 開始+長度) |
| `player.roll_cooldown_ms` | 兩次翻滾開始的最短間隔，≥ 翻滾全長（避免連滾得到永久無敵） |
| `ai.keep_distance_permille` | P2-10 保距站位 = 最長敵對可及距離 × 此值 / 1000（1–1000） |
| `ai.close_in_permille` | P2-10 突進 / 繞背站位 = 最短敵對可及距離 × 此值 / 1000（1–1000） |
| `ai.hold_permille` | P2-10 站樁：目標在最長可及距離 × 此值 / 1000 內不移動（1–1000） |
| `ai.follow_leash_mm` | P2-10 跟隨待命：離玩家超過此地表距離才往回走（> 0） |
| `ai.territory_mm.{avoidant,vigilant,tolerant,territorial,aggressive,dominant}` | D0-E2 野生領域半徑（依個體習性取 0/4/8/14/20/28 m）；入侵者進入即開戰；0＝不主動開戰（Q-C35；0 ≤ 值 < 40 m 脫戰距離） |
| `stagger.*` | 失衡與擊退（[combat.md#失衡與擊退](../combat.md)，暫定）：`gauge_hp_permille` 失衡槽容量（最大 HP 千分比，1–10000）、`regen_delay_ms` 最後受傷後多久開始回復、`regen_permille_per_s` 每秒回復容量千分比、`duration_ms` 失衡時間、`damage_taken_bonus_percent` 失衡中受傷加成、`knockback_hp_permille` 單擊達此最大 HP 千分比即擊退、`knockback_mm` 擊退距離（0–36000） |
| `block.*` | 格擋（[combat.md#格擋](../combat.md)，暫定）：`base_permille` 無盾格擋減傷千分比（0–1000）、`stance_hp_permille` 架勢條容量（最大 HP 千分比，1–10000）、`stance_regen_delay_ms` 最後一次格擋後多久開始回復、`stance_regen_permille_per_s` 每秒回復容量千分比、`guard_break_ms` 破防硬直（1–600000）、`perfect_window_ms` 完美格擋窗口（命中前按下，0–1000）、`perfect_cooldown_ms` 未成功招架防連點冷卻（成功完美格擋立即重置，0–10000，預設 450）、`move_speed_permille` 格擋中移速千分比、`reflect_percent` 完美格擋反傷（被擋主動技傷害的百分比，0–1000）、`shield_permille` 持盾格擋減傷千分比（base_permille–1000）、`thorns_percent` 棘盾每次格擋反彈（0–1000）、`mirror_reflect_percent` 鏡盾完美格擋投射物的反傷（0–1000）、`planted_front_half_angle_deg` 立盾正面全擋半角（1–180）、`spiked_shield_permille`／`mirror_shield_permille`／`pavise_shield_permille` 特殊盾格擋值（base_permille–shield_permille；未填同 shield_permille） |
| `weapon_traits.*` | 非常規武器效果（[crafting.md#武器數值模型](../crafting.md#武器數值模型)，Q-A42，暫定）：`bleed_chance_percent` 鐮刀／大鐮出血機率（0–100）、`bleed_tick_percent` 每層每秒傷害占該次命中的百分比（1–100）、`bleed_duration_ms` 最後一層後的持續時間（1000–60000）、`bleed_max_stacks` 層數上限（1–20）、`ailment_buildup_bonus_percent` 吹箭筒異常累積加成（0–1000）、`buff_bonus_percent` 軍旗持續效果強度加成（0–1000）、`block_pierce_points` 連枷降低格擋值點數（0–100）、`stagger_bonus_percent` 投石索失衡值加成（0–1000）、`pull_mm` 魚叉槍拉近距離（0–20000） |
| `equipment.*` | 持握加成（[crafting.md#穿戴與數值](../crafting.md#穿戴與數值)，暫定）：`two_handed_damage_percent` 雙手武器傷害加成、`dual_wield_speed_percent` 雙持攻速加成（各 0–500） |
| `creature_roll.*` | 主控宙獸翻滾（[combat.md#完美閃避](../combat.md)，暫定，與 `player` 翻滾同值）：`duration_ms`、`invulnerable_ms`（≤ duration）、`cooldown_ms`（≥ duration，從開始算）、`perfect_dodge_ms` 完美閃避窗口（≤ invulnerable）、`distance_height_permille` 翻滾距離（身高千分比，身高＝2 × `ai.body_mm`，0–10000） |
| `boss.windup_permille` | BOSS 主動技前搖倍率（1500＝×1.5；[combat.md#前搖](../combat.md)） |
| `boss.enrage[]` | BOSS 狂暴階段（[combat.md#BOSS-階段](../combat.md)，暫定 Q-C53）：`hp_below_percent`（1–99，嚴格遞減，HP·100 < 值·MaxHP 時成立）、`move_speed_percent`（0–100，相對移速）、`cd_reduction_percent`（0–100，全屬性 CD 相對縮短；程式內取負值）；1–8 段，後段取代前段 |

## progression

P2-12（Q-C28 曲線、Q-C29／Q-C30 方案 A）。規則與公式見 [level-progression.md](../level-progression.md)；C# `Creatures/Api/Progression.cs`。

| Key | 說明 |
|---|---|
| `progression.level_max` | 最高等級（100）；累計經驗上限 T(level_max) |
| `progression.starter_level` | 新取得御三家的等級（10），初始經驗 T(10) |
| `progression.xp_first_level_cost` / `xp_growth_numerator` / `xp_growth_denominator` | C(L) = ceil(first × (num/den)^(L−1))，以精確整數計算 |
| `progression.evolution_level_bands` | 進化等級門檻允許區間（含端點）；schema 與 `CreatureDef.EvolutionLevelMin/Max` 鏡像，測試檢查一致 |
| `progression.migration_stage_floor_levels` | 存檔格式 1→2 遷移：幼年／少年／成年改為 T(10／20／35) |
| `progression.appeared_weight` / `reserve_weight` | 主力分配權重：出場 4、後備 2；死亡 0 且移出分母 |
| `progression.rewards.base_xp.*` | 來源基數：wild／capture／quest_step／quest_chain／boss |
| `progression.rewards.reference_level` | E = floor(base × C(min(L,99)) × r / C(reference_level)) 的分母等級（10） |
| `progression.rewards.elite_multiplier` | 擊倒菁英的 r（2）；只用於野戰擊倒 |
| `progression.rewards.wild_level.*` | BOSS 等級 B(d) = 12 + 7×(d−1)（`boss_level_min=12`, `boss_level_max=75`）；野生等級 = clamp(B(d) − role_bonus.boss − per_tier×(2−tier) + role_bonus, 1, 100)，`per_tier=1`、`role_bonus={normal:0, elite:2, boss:3}`（GD-07） |
| `progression.rewards.sidekick_share_divisor` | 副手組共分 floor(主力實得 / 此值)；目前只支援 2 |
| `progression.player.xp_multiplier` | 玩家等級曲線 = 此值 × T(L)（6；D0-B2，[level-progression.md#玩家等級](../level-progression.md#玩家等級)） |
| `progression.player.boss_stage_unlock_levels` | `[1, 少年解鎖, 成年解鎖]` = `[1, 20, 35]`；已解鎖 BOSS 階段均等抽（[planet-world.md#boss-尺寸](../planet-world.md#boss-尺寸)） |

## materials

P2-05（Q-C32 方案 B）。規則見 [creatures.md#進化](../creatures.md#進化)；C# `Creatures/Api/MaterialDrops.cs`。

| Key | 說明 |
|---|---|
| `materials.normal` / `elite` / `boss` | 擊倒該角色野生時：`tier`（1–3）、`chance_percent`（0–100）、成功時 `qty`（1–1000）。屬性從星球類型 `element_bias` 等機率抽一種；每個 spawn 只結算一次，角色不疊加 |

## combat_balance

整數戰鬥平衡覆寫與目標 TTK（GD-07）。C# 載入器：`Combat/Runtime/Model/CombatBalance.cs`；模擬器：`tools/balance/monte_carlo_sim.py`。

| Key | 說明 |
|---|---|
| `combat_balance.hp_base_flat` | 基礎 HP 下限補償（依 `LevelCurve` 縮放，2400） |
| `combat_balance.elite_hp_multiplier` | 野外菁英 MaxHP 倍率（4；v1 預設 1） |
| `combat_balance.boss_hp_multiplier` | 星球／副本 BOSS MaxHP 倍率與百分比異常（`toxin`、`light_shadow_clash`）正規化除數（14；v1 預設 3） |
| `combat_balance.speed_crit_permille_per_100` | 速度高於 100 時每 100 點增加的暴擊率千分比（200） |
| `combat_balance.frostbite_phase1_permille` / `frostbite_freeze_duration_ms` / `frostbite_cd_penalty_percent` | 凍傷第一階段門檻（750‰）、凍結時長（1100 ms）與冷卻懲罰（10%） |
| `combat_balance.burn_dot_power` / `burn_attack_penalty` | 灼傷 DoT 威力（12）與攻擊減益（5） |
| `combat_balance.turbulent_all_resist_penalty` | 亂流全抗性減益（20） |
| `combat_balance.element_damage_permille.*` | 屬性傷害千分比覆寫；GD-07 已全十屬性收斂回 `1000`（×1.0，保留鍵值以維持相容） |
| `combat_balance.ailment_buildup_permille.*` | 異常累積千分比覆寫；GD-07 已全十屬性收斂回 `1000`（×1.0，保留鍵值以維持相容） |
| `combat_balance.ttk_targets_s.{wild,elite,boss}_{min,max}` | 三切面基準的目標 TTK 帶（秒）：野生 8–15、菁英 25–40、BOSS 90–180 |

## coop

2–4 人合作動態縮放、跨玩家連攜超載充能與可中斷救援規則（GD-10）。設計見 [multiplayer.md](../multiplayer.md)；C# 載入器：`Combat/Runtime/Model/CombatBalance.cs`（`CoopTuning`）。

| Key | 說明 |
|---|---|
| `coop.boss_hp_permille[]` | 1–4 人合作 BOSS 最大 HP 倍率千分比（`[1000, 1600, 2100, 2600]`，須單調不減且 1P=1000） |
| `coop.boss_stagger_permille[]` | 1–4 人合作 BOSS 失衡槽容量倍率千分比（`[1000, 1600, 2100, 2600]`，套用至 `SoloMaxHp` 基準不二次乘算） |
| `coop.cross_player_overload_gain` | 跨玩家元素反應連攜時雙方各獲得的超載槽點數（120） |
| `coop.rescue_channel_ticks` | 權威回合制隊友救援引導 ticks（3；0=相容舊版瞬間復活） |
| `coop.rescue_channel_ms` | 即時制隊友救援引導毫秒數（3000） |
| `coop.rescue_interrupt_damage_hp_permille` | 中斷救援引導的單擊傷害門檻（救援者最大 HP 千分比，50=5%） |
| `coop.rescue_revive_hp_permille` | 救援完成回復 HP（目標最大 HP 千分比，500=50%） |
| `coop.rescue_interaction_range_mm` | 隊友救援互動最大距離 mm（3500） |
