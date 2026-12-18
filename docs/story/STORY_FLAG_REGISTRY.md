# **L0｜全劇本系統旗標總表與三主角差分語法唯一契約（STORY\_FLAG\_REGISTRY.md）**

* **所屬目錄**：`cosmos_chimera_forge/story_chapters/`  
* **關聯總綱**：`STORY_CHAPTER_PLAN.md` ｜ `STORY_WORLDVIEW_TIMELINE.md` ｜ `CROSS_CHAPTER_INDEX.md`  
* **定位**：全作 78 份 L2 劇本（12 章主線 69 節＋跨章支線 4 份＋宿緣彩蛋 5 份）之機器可讀狀態旗標（`flag_`）與三主角差分語法唯一真源（SSOT），供遊戲引擎狀態機、任務腳本與劇本 Parser 統一對接。

# **一、三主角差分語法唯一契約（全庫強制統一）**

為避免多套語法導致遊戲劇本 Parser 解析失敗，全庫一律採以下單一標準格式，**全面廢止**舊版 `[若 {FRIEND} 為葉澄汐]`、套組式 `[葉澄汐差分]（主角：... × 摯友：...）` 與無標籤裸名式 `* 葉澄汐：`：

## **1\. 標準區塊結構**

* 頂層必以角色變數（`{PROTAGONIST}`、`{FRIEND}` 或 `{RIVAL}`）開頭，作為該段對話的角色槽位錨點；若該段無共用主體台詞，頂層僅寫角色變數＋情境簡述。  
* 縮排子項一律固定使用 `[葉澄汐差分]`、`[洛恩差分]`、`[雨森澄羽差分]` 三組標準標籤，順序固定為「葉澄汐 → 洛恩 → 雨森澄羽」。  
* 若同一場次需要「主角＋摯友／宿敵」雙人各有差分，須拆分為兩個獨立的頂層角色區塊（先 `{PROTAGONIST}` 區塊，再 `{FRIEND}` 或 `{RIVAL}` 區塊），絕不合併寫在同一組差分內。

## **2\. 標準範例**

* `{FRIEND}`（語氣輕快，朝草坡招手）：「\<共用主體台詞，無共用句時可省略\>」  
  * `[葉澄汐差分]`（壓住白色海軍水手帽緣）：「……」  
  * `[洛恩差分]`（輕扶青藍環頭戴式耳機）：「……」  
  * `[雨森澄羽差分]`（輕攏和服寬袖）：「……」

# **二、全域變數與系統解鎖旗標**

| Flag / Var ID | 型別 | 寫入節點 | 讀取／依賴節點 | 說明 |
| :---- | :---- | :---- | :---- | :---- |
| `new_game_start` | bool | Ch.00-S01 | Ch.00-S01 | 新遊戲開局初始化 |
| `var_protagonist` / `var_friend` / `var_rival` | enum(yechengxi/luoen/yusen) | Ch.00-S01 | 全劇 78 份劇本 | 三主角環狀順位（葉澄汐 → 洛恩 → 雨森澄羽 → 葉澄汐） |
| `bq_01_awakening_observatory` | enum | Ch.00-S01 ～ S02 | Ch.00-S03 | 新手第 1–3 階段主線任務節點（保留既有 ID） |
| `flag_sys_asteroid_1star_unlocked` | bool | Ch.00-S06 | Ch.01-S02 | 解鎖 1★ 小行星（320 m）星隙偷渡 |
| `flag_sys_dwarf_2star_unlocked` | bool | Ch.01-S04 | Ch.02 全章 | 解鎖 2★ 矮行星（640 m）遠航與 1★ 裝備店 |
| `flag_sys_planet_3star_unlocked` | bool | Ch.03-S02 | Ch.04–Ch.06 | 雙鑰齊備（漏洞座標＋候鳥歸途），解鎖 3★ 行星（960 m）遠航 |
| `flag_sys_2v2_followers_unlocked` | bool | Ch.03-S03 | Ch.04–Ch.11、Egg-01～05 | 取得摯友圖鑑，正式解鎖 2vs2 戰鬥與 AI 追隨者系統 |
| `flag_sys_vessel_convert_unlocked` | bool | Ch.04-B2 | Ch.04–Ch.11 | 解鎖琉璃珠／魔術方塊／符籙卡片三系器皿轉換 |
| `story_part1_cleared` | bool | Ch.07-S05 | Ch.08–Ch.11、NG+ | 一週目通關主旗標（保留既有 ID）；解鎖宿敵圖鑑、4★ 超巨星（1280 m）、二週目與純外觀換裝 |
| `story_rival_finale` | enum(active/cleared) | Ch.07-S02 ～ S05 | Ch.07–Ch.08 | 奇點穹宮三階段連戰狀態（保留既有 ID） |
| `homestead_slot_1_unlocked` | bool | Ch.08-S03 | Ch.10-S04 | 星球家園第 1 格〈孤星共守契約〉 |
| `homestead_slot_2_unlocked` | bool | Ch.10-S04 | Ch.10-S05 | 星球家園第 2 格〈雙星潮汐共鳴〉（保留既有 ID；前置：`flag_ch10_s01_second_pole_captured` 且 `var_ch09_beacons_restored >= 2`） |
| `homestead_slot_3_unlocked` | bool | Ch.10-S05 | Ch.11 全章 | 星球家園第 3 格上限〈星帆共牧新紀元〉（保留既有 ID） |
| `flag_story_100_percent_complete` | bool | Ch.11-S04 | 標題畫面／成就 | 全劇 100% 完滿閉環（保留既有 ID） |

# **三、Part 1 一週目主線旗標總表（Ch.00 ～ Ch.07）**

| 章節小節 | 核心寫入旗標 | 前置／分支依賴 | 里程碑說明 |
| :---- | :---- | :---- | :---- |
| Ch.00-S01 ～ S06 | `flag_ch00_s01_awakened` → `flag_ch00_s02_starter_picked` → `flag_ch00_s03_spar_done` → `flag_ch00_s04_capture_done` → `flag_ch00_s05_ridge_2v2_done` → `flag_ch00_s06_landed_shiomi` | `new_game_start` | 新手 9 階段完結、降落 \#1 潮見宿場、宿敵失散暗線啟動 |
| Ch.01-S01 ～ S06 | `flag_ch01_s01_shiomi_arrived` → `flag_ch01_s02_rift_dived` → `flag_ch01_s03_food_quest_done` → `flag_ch01_s04_fjord_spar_done` → `flag_ch01_s05_baiye_defeated` → `flag_ch01_s06_noah_test1_done` | `flag_ch00_s06_landed_shiomi` | 食物主線、核心戰役 ①②、解鎖 2★ 矮行星 |
| Ch.02-S01 ～ S08 | `flag_ch02_s01_andes_rival_met`、`flag_ch02_s02_barba_defeated`、`flag_ch02_s03_trial_metal`、`flag_ch02_s04_trial_wood`、`flag_ch02_s05_trial_water`、`flag_ch02_s06_trial_fire`、`flag_ch02_s07_trial_earth`、`flag_ch02_s08_evelyn_defeated`（同步寫入 `flag_key_veil_coords = true`） | `flag_ch01_s06_noah_test1_done` | 1v1 五試煉通關、核心戰役 ③④、取得行星雙鑰之一「天幕漏洞座標」 |
| Ch.03-S01 ～ S03 | `flag_ch03_s01_windwatch_arrived` → `flag_ch03_s02_migratory_learned`（同步寫入 `flag_key_migratory_return = true`）→ `flag_ch03_s03_cradle_reunion_done` | `flag_ch02_s08_evelyn_defeated` | 雙鑰齊備解鎖 3★ 行星、返鄉摯友戰解鎖 2vs2 與 AI 追隨者 |
| Ch.04-A1 ～ A2（\#5 線，自由順序） | `flag_ch04_a1_iron_hearth_rival` → `flag_ch04_a2_weapon_chain_done` | `flag_ch03_s03_cradle_reunion_done；收束分支檢查 flag_ch04_b2_armor_chain_done` | \#5 鐵爐高牆武器鍛造主線 |
| Ch.04-B1 ～ B2（\#6 線，自由順序） | `flag_ch04_b1_bloom_loom_spar` → `flag_ch04_b2_armor_chain_done` | `flag_ch03_s03_cradle_reunion_done；收束分支檢查 flag_ch04_a2_weapon_chain_done` | \#6 織花彩庭防具主線與器皿轉換解鎖 |
| Ch.05-S01 ～ S06 | `flag_ch05_s01_port_rival_met`、`flag_ch05_s02_trial_wind`、`flag_ch05_s03_trial_ice`、`flag_ch05_s04_trial_thunder`（同步寫入 `flag_item_dawit_beacon = true`）、`flag_ch05_s05_raid_evidence`、`flag_ch05_s06_sara_defeated` | `flag_ch04_a2_weapon_chain_done 且 flag_ch04_b2_armor_chain_done` | 2v2 三試煉、錄下掠奪鐵證、核心戰役 ⑤ 摧毀假警報塔 |
| Ch.06-A1 ～ A2（北極 \#8，自由順序） | `flag_ch06_a1_solstice_visited`、`flag_ch06_a2_trial_light`（首抵極點時寫入 `var_ch06_first_pole = "north"` 與 `flag_mythic_thunder_captured = true`） | `flag_ch05_s06_sara_defeated；動態防呆檢查 var_ch06_first_pole` | 北極永晝光試煉（阿爾俊）；先抵北極收服神獸「雷」並喚醒「風＋火」漫遊 |
| Ch.06-B1 ～ B2（南極 \#9，自由順序） | `flag_ch06_b1_polar_night_visited`、`flag_ch06_b2_trial_shadow`（首抵極點時寫入 `var_ch06_first_pole = "south"` 與 `flag_mythic_shadow_captured = true`；通關後同步寫入 `flag_item_shadow_passage_coords = true`） | `flag_ch05_s06_sara_defeated；動態防呆檢查 var_ch06_first_pole` | 南極永夜影試煉（納迪亞）；先抵南極收服神獸「陰」並喚醒「山＋林」漫遊 |
| Ch.06-S05 | `flag_ch06_s05_noah_test2_done` | `flag_ch06_a2_trial_light 且 flag_ch06_b2_trial_shadow（全 10 試煉通關）` | 核心戰役 ⑥ 灰袍諾亞最後勸降與全域奇點回收 |
| Ch.07-S01 ～ S05 | `flag_ch07_s01_dome_infiltrated` → `flag_ch07_s02_phase1_cleared` → `flag_ch07_s03_phase2_cleared` → `flag_ch07_s04_nox_revealed` → `flag_ch07_s05_veil_shattered`（同步寫入 `story_part1_cleared = true`） | `flag_ch06_s05_noah_test2_done` | 核心戰役 ⑦⑧⑨ 三階段 2vs2、諾克斯卸偽裝、宿敵反水共破天幕 |

# **四、Part 2 二週目後日談旗標總表（Ch.08 ～ Ch.11）**

| 章節小節 | 核心寫入旗標 | 前置／分支依賴 | 里程碑說明 |
| :---- | :---- | :---- | :---- |
| Ch.08-S01 ～ S03 | `flag_ch08_s01_world_tour_done` → `flag_ch08_s02_cradle_sunrise_done` → `flag_ch08_s03_homestead1_done`（同步寫入 `homestead_slot_1_unlocked = true`） | `story_part1_cleared` | 天幕後巡禮、三人日出閉環、孤星契約解鎖家園第 1 格 |
| Ch.09-A1 ～ A3（伊芙琳線，自由順序） | `flag_ch09_a1_scrolls_salvaged` → `flag_ch09_a2_phantoms_cleared` → `flag_ch09_a3_broken_tide_truth`（`var_ch09_beacons_restored += 1`） | `flag_ch08_s01_world_tour_done` | 揭開斷潮真相、獲得《星帆原典殘卷》（解鎖 E 線前置）、解鎖伊芙琳追隨者 |
| Ch.09-B1 ～ B3（巴爾巴線，自由順序） | `flag_ch09_b1_pylons_cleared` → `flag_ch09_b2_viraj_duel_done` → `flag_ch09_b3_leyline_restored`（`var_ch09_beacons_restored += 1`） | `flag_ch08_s01_world_tour_done` | 拆重力樁、與維拉吉 2v2 和解、解鎖巴爾巴追隨者 |
| Ch.09-C1 ～ C3（白夜線，自由順序） | `flag_ch09_c1_wiretap_purged` → `flag_ch09_c2_warning_grid_live` → `flag_ch09_c3_double_trial_done`（`var_ch09_beacons_restored += 1`） | `flag_ch08_s01_world_tour_done` | 改建神獸預警網（連動 Ch.10）、解鎖白夜·蒼追隨者 |
| Ch.09-D1 ～ D3（薩拉線，自由順序） | `flag_ch09_d1_lighthouse_rebuilt` → `flag_ch09_d2_microplanet_saved` → `flag_ch09_d3_escort_oath_done`（`var_ch09_beacons_restored += 1`） | `flag_ch08_s01_world_tour_done` | 號角塔改燈塔、解鎖薩拉追隨者 |
| Ch.09-E1 ～ E2（諾克斯線） | `flag_ch09_e1_homeworld_scar` → `flag_ch09_e2_zero_light_secret` | E1 須 flag\_ch09\_a3\_broken\_tide\_truth；E2 須 flag\_ch09\_e1\_homeworld\_scar 且隊伍攜帶光屬性宙獸 | 揭露故鄉微星解體創傷與「零光鐵則」高頻顯影秘密 |
| Ch.10-S01 ～ S05 | `flag_ch10_s01_second_pole_captured`、`flag_ch10_s02_wind_fire_captured`、`flag_ch10_s03_mountain_forest_captured`（六象齊聚時寫入 `flag_ch10_six_mythics_collected = true`）、`flag_ch10_s04_homestead2_done`（`homestead_slot_2_unlocked = true`）、`flag_ch10_s05_homestead3_done`（`homestead_slot_3_unlocked = true`） | S04 須 flag\_ch10\_s01\_second\_pole\_captured 且 var\_ch09\_beacons\_restored \>= 2；S05 須 homestead\_slot\_2\_unlocked 且（四漫遊神獸齊全或首次 4★ 超巨星探勘） | 補完另一極點神獸、風林火山漫遊追獵、解鎖家園第 2／3 格 |
| Ch.11-S01 ～ S04 | `flag_ch11_s01_astrolabe_opened` → `flag_ch11_s02_art_of_war_defeated` → `flag_ch11_s03_art_of_war_captured`、`flag_ch11_s03_epilogue_completed`、`flag_ch11_s04_nox_invitation_ready` → `flag_ch11_s04_nox_exhibition_cleared`、`flag_story_100_percent_complete` | `flag_ch10_six_mythics_collected（保留全部既有 ID）` | 第七神獸「孫子兵法」三幕終章與諾克斯紀念巔峰戰 |

# **五、跨章掛載層旗標總表（Side-A ～ Side-D、Egg-01 ～ Egg-05）**

| 模組／檔案 | 系統旗標（保留既有 ID） | 掛載章節 | 觸發／獎勵說明 |
| :---- | :---- | :---- | :---- |
| Side-A（`side_a_seafood_and_loom.md`） | `flag_side_a_stage1_packed` → `flag_side_a_stage2_whalebone_transit` → `flag_side_a_completed` | Ch.01 → Ch.04 | 湧升流冰鮮換星麻帆布；解鎖魚湯食譜與防風帆布折扣 |
| Side-B（`side_b_wall_tax_and_ore.md`） | `flag_side_b_stage1_stele_damaged` → `flag_side_b_stage2_tax_forged` → `flag_side_b_completed` | Ch.02 → Ch.04 | 高牆抗稅偷渡星碑礦材；解鎖星紋青銅錠配方與鍛造減免 |
| Side-C（`side_c_wind_postman_cipher.md`） | `flag_side_c_stage1_cipher_packed` → `flag_side_c_stage2_window_crossed` → `flag_side_c_completed` | Ch.03 → Ch.05 | 候鳥遷徙日誌加密傳遞；解鎖探索氣象預報與傳送減耗 |
| Side-D（`side_d_polar_watchers.md`） | `flag_side_d_north_lamp_lit` ＋ `flag_side_d_south_tide_echoed` → `flag_side_d_completed` | Ch.06（自由順序） | 兩極油燈與極光訊號；解鎖極地抗寒與光影減損 Buff |
| Egg-01（`egg_01_licuiyun_vs_baiye.md`） | `flag_egg_01_licuiyun_baiye_seen` | Ch.07-S02 / 競技場 | 黎翠雲 vs 白夜·蒼（完成 Ch.09-C3 後競技場切換和解版） |
| Egg-02（`egg_02_viraj_vs_barba.md`） | `flag_egg_02_viraj_barba_seen` | Ch.07-S03 / 競技場 | 維拉吉 vs 巴爾巴（完成 Ch.09-B2／B3 後競技場切換和解版） |
| Egg-03（`egg_03_dawit_vs_sara.md`） | `flag_egg_03_ch05_triggered`、`flag_egg_03_dawit_sara_seen` | Ch.05-S06 / Ch.07-S02 | 達維特 vs 薩拉（Ch.05 支援 A-1 遠端信標與 A-2 隨行雙路徑；Ch.07 依 `flag_egg_03_ch05_triggered` 動態分岐） |
| Egg-04（`egg_04_nadia_at_dome.md`） | `flag_egg_04_nadia_dome_seen` | Ch.07-S01 / S02 / S05 | 納迪亞出戰奇點穹宮三段式演出 |
| Egg-05（`egg_05_former_foes_vs_nox.md`） | `flag_egg_05_rival_seen`、`flag_egg_05_evelyn_seen`、`flag_egg_05_barba_seen`、`flag_egg_05_baiye_seen`、`flag_egg_05_sara_seen` | Ch.11-S04 / 競技場 | 宿敵與前黑洞四統領出戰諾克斯紀念戰專屬連攜 |

# **六、2vs2 AI 追隨者池解鎖旗標（共 16 位）**

## **1\. 宿敵**

* `flag_follower_rival_unlocked`（Ch.07-S05／Ch.08-S01 解鎖）

## **2\. 十位試煉主（須具備 `flag_sys_2v2_followers_unlocked == true` 且通關對應試煉）**

* **五行試煉（Ch.02 通關、Ch.03-S03 啟用）**：  
  * `flag_follower_kassim_unlocked`  
  * `flag_follower_licuiyun_unlocked`  
  * `flag_follower_tarani_unlocked`  
  * `flag_follower_kaldu_unlocked`  
  * `flag_follower_viraj_unlocked`  
* **三象試煉（Ch.05）**：  
  * `flag_follower_sierra_unlocked`  
  * `flag_follower_astrid_unlocked`  
  * `flag_follower_dawit_unlocked`  
* **極點試煉（Ch.06）**：  
  * `flag_follower_arjun_unlocked`  
  * `flag_follower_nadia_unlocked`

## **3\. 前黑洞黨五巨頭**

* `flag_follower_evelyn_unlocked`（Ch.09-A3）  
* `flag_follower_barba_unlocked`（Ch.09-B3）  
* `flag_follower_baiye_unlocked`（Ch.09-C3）  
* `flag_follower_sara_unlocked`（Ch.09-D3）  
* `flag_follower_nox_unlocked`（Ch.11-S04 紀念戰後解鎖）

