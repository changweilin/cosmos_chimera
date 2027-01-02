# 支線生活招式任務、角色與宙獸完整設計總表（共 60 支線 + 20 主線 = 80 項全覆蓋）

本表補齊 `Data/field-utilities/field-utilities.json` 全部 **60 項支線生活招式** 對應的任務、角色（含地區文化／年代文化／外觀風格／年齡與正面圖／三視圖／主立繪 Prompt）、1–3 屬性宙獸（無需立繪），並依**嚴格 1 主 1 被合一（多屬性主動與被動必不同屬）**為全 80 項補齊另一端戰鬥技。
所有設計已寫入 `Data/_catalog/character-creature-links.json#side_field_utility_quests`、`Drive/characters/_designed_prompts/` 與 `Drive/creatures/_designed_prompts/_lines/`。

> **GD-04 解鎖定位調整**：46 項基礎通行／生活技改為**持有即用**，本表 60 項支線任務改為解鎖對應生活技的**強化倍率與專屬配方**（`FieldUtilityUnlockRules.IsEnhanced`）；10 項進階地形免疫維持由試煉解鎖，8 類製造技改綁母星球聚落／家園解鎖。

## 1. 主線 + 支線（全 80 項）平衡與星等統計
- **生活技主動 vs 被動**：主動 `move` = **40** ｜ 被動 `trait` = **40**（皆直接佔用該隻宙獸對應的 `signature_move` 或 `trait`）
- **全 80 隻招牌主動技陰陽**：陽 `yang` = **37** ｜ 陰 `yin` = **34** ｜ 純輔助 `none` = **9**
- **全 80 隻招牌主動技距離**：近戰 `melee` = **37** ｜ 遠攻／輔助 `mid+long` = **43**
- **支線主屬性分布（60 項）**：`{'earth': 7, 'fire': 6, 'ice': 6, 'light': 6, 'metal': 7, 'shadow': 6, 'thunder': 3, 'water': 6, 'wind': 7, 'wood': 6}`
- **支線總屬性出現次數（含 1–3 屬性）**：`{'earth': 13, 'fire': 13, 'ice': 10, 'light': 12, 'metal': 14, 'shadow': 12, 'thunder': 10, 'water': 11, 'wind': 11, 'wood': 14}`
- **支線生活技星等（生活技無 3 星）**：1★ **49** ／ 2★ **11** ／ 3★ **0**
- **支線補齊戰鬥技星等（共 60 招）**：1★ **51** ／ 2★ **8** ／ 3★ **1**（獨有）
- **支線 1 主 1 被合計（60 主 + 60 被 = 120 招）**：1★ **100** ／ 2★ **19** ／ 3★ **1**

## 2. 全部 60 項支線生活招式任務明細（1 主 1 被合一 + 星等）
| # | 任務線 | 生活招式 (類別/星等) | 屬性 (1–3) | 關主角色 (文化／年代／風格／年齡) | 對應宙獸 | 招牌主動技 (星／陰陽／距離) | 被動技 (星／屬性) |
|---:|---|---|---|---|---|---|---|
| 1 | 探索與地形通行 | `open_obstacle` (開山破壁, move, 2★) | earth / metal / fire | `chr_quest_open_obstacle` 羅克·鐵砧（晶礦星峽谷／工業／礦場爆破工裝／44歲） | `line_earth_pillarbeast` | `fu_move_open_obstacle` (2★/yang/melee) | `trait_earth_tectonic_rebound` (1★/earth) |
| 2 | 探索與地形通行 | `dive` (深淵潛行, move, 2★) | water / shadow | `chr_quest_dive` 莫阿娜·卡伊（風暴星海岸／商貿／南島傳統潛水機能服／22歲） | `line_water_whalemaelstrom` | `fu_move_dive` (2★/yin/melee) | `trait_shadow_nightfall_creed` (1★/shadow) |
| 3 | 探索與地形通行 | `swim` (破浪渡礁, move, 1★) | water / ice | `chr_quest_swim` 汐音·浪矢（風暴星群島／商貿／海港競速水手服／17歲） | `ch_1st_batch_frostblade_penguin` | `fu_move_swim` (1★/yang/melee) | `trait_ice_glacial_patience` (1★/ice) |
| 4 | 探索與地形通行 | `fly` (乘風登島, move, 2★) | wind / light / fire | `chr_quest_fly` 伊卡洛·索爾（風暴星高地／蒸汽龐克／古典飛艇領航裝／19歲） | `ch_1st_batch_wind_bird` | `fu_move_fly` (2★/yin/mid) | `trait_wind_reed_harmonics` (1★/wind) |
| 5 | 探索與地形通行 | `levitate` (星軌浮空, move, 2★) | wind / light / thunder | `chr_quest_levitate` 莉拉·星軌（風暴星高軌道／未來／太空／輕量宇航觀測服／24歲） | `line_wind_fluteglider` | `fu_move_levitate` (2★/yang/long) | `trait_light_halo_rebound` (1★/light) |
| 6 | 探索與地形通行 | `mount` (疾馳草原, move, 1★) | thunder / earth | `chr_quest_mount` 巴圖·風蹄（晶礦星草原／農耕／游牧遊騎兵服飾／29歲） | `line_thunder_redburrower` | `fu_move_mount` (1★/yin/melee) | `trait_earth_grounding_mantle` (1★/earth) |
| 7 | 探索與地形通行 | `quick_escape` (電光脫身, move, 1★) | thunder / shadow / wind | `chr_quest_quick_escape` 影丸·疾風（晨昏星密林／商貿／現代街頭忍者機能裝／16歲） | `line_thunder_arclynx` | `fu_move_quick_escape` (1★/yin/melee) | `trait_shadow_fade_step` (1★/shadow) |
| 8 | 探索與地形通行 | `party_stealth` (無聲潛行, move, 1★) | shadow / wood / wind | `chr_quest_party_stealth` 薇拉·暮紗（晨昏星古林／商貿／林間斥候潛行服／26歲） | `line_shadow_ironsteed` | `fu_move_party_stealth` (1★/none/control) | `trait_shadow_fade_step` (1★/shadow) |
| 9 | 戰鬥與收服輔助 | `catch_rate_up` (精準收服, trait, 1★) | metal / light / wood | `chr_quest_catch_rate_up` 奧利佛·鐘擺（晶礦星都市／蒸汽龐克／精密時計師禮裝／34歲） | `ch_1st_batch_chrono_beetle` | `light_glint_jab` (1★/yang/melee) | `fu_trait_catch_rate_up` (1★/metal) |
| 10 | 戰鬥與收服輔助 | `steal_item` (暗影探囊, move, 2★) | shadow / thunder | `chr_quest_steal_item` 菲利克斯·夜鑰（晨昏星市集／商貿／義賊貴公子便裝／21歲） | `line_shadow_magpie` | `fu_move_steal_item` (2★/yang/melee) | `trait_thunder_grounding_circuit` (1★/thunder) |
| 11 | 戰鬥與收服輔助 | `prevent_escape` (霜封退路, trait, 1★) | ice / shadow | `chr_quest_prevent_escape` 希芙·凍鎖（冰晶星苔原／工業／極地雪原追蹤者裝束／31歲） | `line_ice_frostbeast` | `shadow_dusk_fang` (1★/yang/melee) | `fu_trait_prevent_escape` (1★/ice) |
| 12 | 戰鬥與收服輔助 | `scout_potential` (真視洞察, trait, 1★) | light / metal / thunder | `chr_quest_scout_potential` 納比勒·星盤（晶礦星觀星台／未來／太空／光學數據學者長袍／39歲） | `ch_1st_batch_light_khepri` | `metal_magnet_strike` (1★/yin/melee) | `fu_trait_scout_potential` (1★/light) |
| 13 | 戰鬥與收服輔助 | `egg_hatch_boost` (恆溫育雛, trait, 1★) | fire / light | `chr_quest_egg_hatch_boost` 梅琳·育雛（翠綠星牧場／農耕／溫暖牧場保育員圍裙裝／27歲） | `line_fire_hearthhen` | `light_glint_jab` (1★/yang/melee) | `fu_trait_egg_hatch_boost` (1★/fire) |
| 14 | 戰鬥與收服輔助 | `weather_control` (呼風喚雨, move, 2★) | wind / water / fire | `chr_quest_weather_control` 阿娜伊·雲巫（風暴星高原／原始／現代融合高原觀象祭司服／52歲） | `line_wind_mistwing` | `fu_move_weather_control` (2★/none/control) | `trait_fire_furnace_escalation` (1★/fire) |
| 15 | 戰鬥與收服輔助 | `ice_stride` (冰面踏行, trait, 1★) | ice / water | `chr_quest_ice_stride` 尤里·冰刃（冰晶星冰湖／商貿／花式競速冰舞服／18歲） | `line_ice_skateray` | `water_bubble_pop` (1★/yin/melee) | `fu_trait_ice_stride` (1★/ice) |
| 16 | 戰鬥與收服輔助 | `weather_ward` (天象庇護, trait, 1★) | ice / thunder / water | `chr_quest_weather_ward` 索菲亞·避雷（冰晶星海岸燈塔／工業／燈塔守望員防水長外套／35歲） | `line_water_auroraturtle` | `thunder_piercing_needle` (1★/yang/mid) | `fu_trait_weather_ward` (1★/ice) |
| 17 | 採集與生態補給 | `cast_net` (千網豐收, move, 1★) | water | `chr_quest_cast_net` 馬可·漁網（風暴星漁港／農耕／傳統地中海漁夫服飾／48歲） | `line_water_netpelican` | `fu_move_cast_net` (1★/yang/mid) | `trait_water_cleansing_tide` (2★/water) |
| 18 | 採集與生態補給 | `hunt_ground` (原野追獵, move, 2★) | fire / earth / shadow | `chr_quest_hunt_ground` 肯亞·獅心（熔岩星草原／原始／薩瓦納草原現代獵手裝／25歲） | `ch_1st_batch_solmane_lion` | `fu_move_hunt_ground` (2★/yang/melee) | `trait_fire_heat_exhaust` (1★/fire) |
| 19 | 採集與生態補給 | `hunt_sky` (蒼穹獵羽, move, 2★) | wind / thunder | `chr_quest_hunt_sky` 亞爾·鷹眼（風暴星懸崖／商貿／草原馴鷹人皮甲裝／32歲） | `line_wind_crossbowhawk` | `fu_move_hunt_sky` (2★/yang/long) | `trait_thunder_lightning_pivot` (1★/thunder) |
| 20 | 採集與生態補給 | `set_trap` (巧陷採獲, move, 2★) | earth / shadow | `chr_quest_set_trap` 托比·巧手（翠綠星林緣／原始／少年林間設陷手服裝／14歲） | `line_earth_trapspider` | `fu_move_set_trap` (2★/none/control) | `trait_shadow_longnight_stalker` (3★/shadow) |
| 21 | 採集與生態補給 | `harvest_crops` (豐饒農田, move, 1★) | wood / earth / water | `chr_quest_harvest_crops` 穗乃果·實（翠綠星梯田／農耕／明亮田園農耕作業服／20歲） | `line_wood_crownvine` | `fu_move_harvest_crops` (1★/yang/melee) | `trait_earth_monolith_posture` (1★/earth) |
| 22 | 採集與生態補給 | `produce_milk` (晨露鮮乳, trait, 1★) | wood / earth | `chr_quest_produce_milk` 海蒂·牧鈴（翠綠星高山牧場／農耕／阿爾卑斯牧童洋裝／12歲） | `line_earth_milkyak` | `earth_dust_cloud` (1★/yin/melee) | `fu_trait_produce_milk` (1★/wood) |
| 23 | 採集與生態補給 | `forage_fungi` (幽谷尋菇, trait, 1★) | shadow / earth | `chr_quest_forage_fungi` 默林·菌叟（晨昏星洞穴／農耕／隱世森林採菇長者袍／64歲） | `line_shadow_shroomtapir` | `earth_pebble_shot` (2★/yang/mid) | `fu_trait_forage_fungi` (1★/shadow) |
| 24 | 採集與生態補給 | `gather_essence` (晶脈萃靈, trait, 1★) | earth / ice / metal | `chr_quest_gather_essence` 瑟蕾娜·晶脈（晶礦星礦脈／工業／地質結晶萃取師機能裝／33歲） | `ch_1st_batch_earth_golem` | `ice_brittle_strike` (1★/yin/melee) | `fu_trait_gather_essence` (1★/earth) |
| 25 | 採集與生態補給 | `sense_treasure` (尋寶脈衝, trait, 1★) | metal / thunder / light | `chr_quest_sense_treasure` 傑克·尋金（晶礦星遺跡／廢土／廢土遺跡尋寶獵人裝／23歲） | `line_metal_radarhound` | `thunder_piercing_needle` (1★/yang/mid) | `fu_trait_sense_treasure` (1★/metal) |
| 26 | 料理與加工 | `campfire_revive` (營火復甦, move, 2★) | fire / light | `chr_quest_campfire_revive` 諾拉·星火（熔岩星營地／農耕／溫暖守夜營火看護裝／38歲） | `line_fire_baobabhearth` | `fu_move_campfire_revive` (2★/none/control) | `trait_light_halo_rebound` (1★/light) |
| 27 | 料理與加工 | `culinary_prep` (精細備料, trait, 1★) | ice / metal / wood | `chr_quest_culinary_prep` 克萊兒·備膳（翠綠星小鎮／商貿／精緻法式旅途副廚裝／26歲） | `line_metal_citadelbull` | `metal_magnet_strike` (1★/yin/melee) | `fu_trait_culinary_prep` (1★/ice) |
| 28 | 料理與加工 | `chill_brew` (冰鎮特調, move, 2★) | ice / water | `chr_quest_chill_brew` 夏露·冰飲（冰晶星市集／商貿／清爽冰菓飲品師服／19歲） | `ch_1st_batch_ice_snowman` | `fu_move_chill_brew` (2★/yin/mid) | `trait_water_keel_momentum` (1★/water) |
| 29 | 料理與加工 | `ferment_cure` (歲月發酵, trait, 1★) | water / wood / shadow | `chr_quest_ferment_cure` 高田·麴翁（翠綠星山村／農耕／傳統釀造職人和風作務衣／59歲） | `line_wood_kegbadger` | `shadow_abyssal_shroud` (1★/yang/mid) | `fu_trait_ferment_cure` (1★/water) |
| 30 | 料理與加工 | `smoke_dry` (風乾燻製, trait, 1★) | wind / fire | `chr_quest_smoke_dry` 比約恩·燻肉（冰晶星木屋／農耕／北歐獵屋燻製匠裝／41歲） | `line_wind_smokekestrel` | `fire_magma_wave` (1★/yin/melee) | `fu_trait_smoke_dry` (1★/wind) |
| 31 | 鍛造與冶煉 | `craft_smelt_fire` (烈焰高爐, trait, 1★) | fire | `chr_quest_craft_smelt_fire` 伊格納·熾爐（熔岩星冶煉場／工業／重工業高爐冶煉工裝／46歲） | `ch_1st_batch_fire_wisp` | `fire_ash_fan` (1★/yang/mid) | `fu_trait_craft_smelt_fire` (1★/fire) |
| 32 | 鍛造與冶煉 | `craft_smelt_metal` (精煉壓鑄, move, 1★) | metal | `chr_quest_craft_smelt_metal` 漢斯·壓鑄（晶礦星精煉廠／工業／精密機械壓鑄技師裝／50歲） | `ch_1st_batch_metal_vault` | `fu_move_craft_smelt_metal` (1★/yin/melee) | `trait_metal_tempered_edge` (1★/metal) |
| 33 | 鍛造與冶煉 | `craft_smith_metal` (千錘百鍛, trait, 1★) | metal | `chr_quest_craft_smith_metal` 芙蕾雅·銀砧（晶礦星鐵匠鋪／商貿／北歐女鍛造師皮甲圍裙裝／28歲） | `line_metal_anvilram` | `metal_magnet_strike` (1★/yin/melee) | `fu_trait_craft_smith_metal` (1★/metal) |
| 34 | 鍛造與冶煉 | `craft_smith_fire` (炎紋鍛造, move, 1★) | fire / metal | `chr_quest_craft_smith_fire` 剛藏·炎鍛（熔岩星鍛刀坊／農耕／東亞傳統鑄劍師服飾／54歲） | `line_fire_bellowsboar` | `fu_move_craft_smith_fire` (1★/yang/mid) | `trait_metal_dense_alloy` (1★/metal) |
| 35 | 鍛造與冶煉 | `craft_smith_earth` (岩骨重鍛, move, 1★) | earth / metal | `chr_quest_craft_smith_earth` 達里奧·岩錘（晶礦星采石場／工業／重裝石鐵雙修工匠裝／37歲） | `line_earth_slagarmadillo` | `fu_move_craft_smith_earth` (1★/yin/melee) | `trait_metal_magnetic_recoil` (1★/metal) |
| 36 | 紡織與染製 | `craft_weave_wood` (蔓藤編織, trait, 1★) | wood | `chr_quest_craft_weave_wood` 阿莉婭·麻織（翠綠星林村／農耕／植物纖維手工織娘服飾／45歲） | `line_wood_loomweaver` | `wood_acorn_bombard` (1★/yang/mid) | `fu_trait_craft_weave_wood` (1★/wood) |
| 37 | 紡織與染製 | `craft_weave_wind` (御風紡紗, move, 1★) | wind | `chr_quest_craft_weave_wind` 瑟琳·雲紗（風暴星風車鎮／商貿／輕盈飄逸的風車織坊少女裝／24歲） | `line_wind_silksparrow` | `fu_move_craft_weave_wind` (1★/yang/long) | `trait_wind_aloft_vigilance` (2★/wind) |
| 38 | 紡織與染製 | `craft_tailor_wood` (葉脈剪裁, trait, 1★) | wood | `chr_quest_craft_tailor_wood` 菲奧娜·葉裁（翠綠星林園／商貿／森系高級訂製服裁縫師裝／29歲） | `line_wood_tailormantis` | `wood_acorn_bombard` (1★/yang/mid) | `fu_trait_craft_tailor_wood` (1★/wood) |
| 39 | 紡織與染製 | `craft_tailor_shadow` (夜幕縫製, move, 1★) | shadow | `chr_quest_craft_tailor_shadow` 卡米拉·夜針（晨昏星夜街／蒸汽龐克／哥德風高級夜裝裁縫師／31歲） | `line_shadow_needlebat` | `fu_move_craft_tailor_shadow` (1★/yin/melee) | `trait_shadow_smoke_veil` (1★/shadow) |
| 40 | 紡織與染製 | `craft_dye_wood` (草木染坊, trait, 1★) | wood | `chr_quest_craft_dye_wood` 茜草·染月（翠綠星染坊街／農耕／日式藍染草木染職人裝／23歲） | `line_wood_dyeslug` | `wood_bamboo_surge` (1★/yang/melee) | `fu_trait_craft_dye_wood` (1★/wood) |
| 41 | 紡織與染製 | `craft_dye_water` (水拓流彩, move, 1★) | water | `chr_quest_craft_dye_water` 達尼·流彩（風暴星水都／商貿／峇迪水拓染藝術家服裝／25歲） | `line_water_marblingkoi` | `fu_move_craft_dye_water` (1★/yin/mid) | `trait_water_undertow_escape` (1★/water) |
| 42 | 紡織與染製 | `craft_dye_light` (星輝金箔染, move, 1★) | light | `chr_quest_craft_dye_light` 奧羅拉·金箔（晨昏星神殿區／商貿／古典金箔聖衣染藝師裝／30歲） | `line_light_foilprism` | `fu_move_craft_dye_light` (1★/yin/long) | `trait_light_dawn_renewal` (2★/light) |
| 43 | 木工與珠寶 | `craft_carpentry_wood` (榫卯木藝, trait, 1★) | wood | `chr_quest_craft_carpentry_wood` 良太·榫卯（翠綠星木工坊／農耕／日式宮大工木匠服裝／35歲） | `ch_1st_batch_wood_puppet` | `wood_bramble_whip` (1★/yang/melee) | `fu_trait_craft_carpentry_wood` (1★/wood) |
| 44 | 木工與珠寶 | `craft_carpentry_earth` (鐵木重構, move, 1★) | earth / wood | `chr_quest_craft_carpentry_earth` 加雷斯·硬木（晶礦星古木區／工業／粗獷重木伐木雕匠裝／49歲） | `line_earth_petrifiedelk` | `fu_move_craft_carpentry_earth` (1★/yang/melee) | `trait_wood_crest_resilience` (1★/wood) |
| 45 | 木工與珠寶 | `craft_carpentry_wind` (風笛雕木, move, 1★) | wind / wood | `chr_quest_craft_carpentry_wind` 盧卡·風笛（翠綠星風谷／商貿／吟遊木笛樂器匠服裝／22歲） | `line_wind_lyrebird` | `fu_move_craft_carpentry_wind` (1★/yang/mid) | `trait_wood_overgrowth_surge` (1★/wood) |
| 46 | 木工與珠寶 | `craft_jewelcraft_light` (聚光琢玉, trait, 1★) | light | `chr_quest_craft_jewelcraft_light` 瓦萊麗·鑽切（晶礦星珠寶街／商貿／優雅宮廷珠寶鑑定師裝／28歲） | `line_light_gempeacock` | `light_corona_sweep` (1★/yin/mid) | `fu_trait_craft_jewelcraft_light` (1★/light) |
| 47 | 木工與珠寶 | `craft_jewelcraft_earth` (大地鑲嵌, move, 1★) | earth | `chr_quest_craft_jewelcraft_earth` 玉琳·琢翠（晶礦星玉雕坊／商貿／新中式玉石雕刻師服裝／34歲） | `line_earth_jadeantelope` | `fu_move_craft_jewelcraft_earth` (1★/yin/mid) | `trait_earth_shattered_carapace` (1★/earth) |
| 48 | 木工與珠寶 | `craft_jewelcraft_ice` (永凍冰雕, move, 1★) | ice | `chr_quest_craft_jewelcraft_ice` 艾爾莎·冰琢（冰晶星寶石窟／商貿／高冷北歐冰晶珠寶師禮服／25歲） | `line_ice_crystalermine` | `fu_move_craft_jewelcraft_ice` (1★/yin/long) | `trait_ice_hoarfrost_tread` (1★/ice) |
| 49 | 附魔與秘儀 | `craft_enchant_light` (聖光銘刻, trait, 1★) | light | `chr_quest_craft_enchant_light` 賽義德·光銘（晶礦星神廟書庫／遠古遺跡／神殿光紋銘刻學者長袍／43歲） | `line_light_runecat` | `light_beacon_lunge` (1★/yin/melee) | `fu_trait_craft_enchant_light` (1★/light) |
| 50 | 附魔與秘儀 | `craft_enchant_fire` (熾焰附魔, move, 1★) | fire | `chr_quest_craft_enchant_fire` 緋村·朱印（熔岩星神社遺址／商貿／現代和風神道附魔師裝／21歲） | `line_fire_runepanda` | `fu_move_craft_enchant_fire` (1★/yin/melee) | `trait_fire_conflagration_flare` (2★/fire) |
| 51 | 附魔與秘儀 | `craft_enchant_shadow` (幽影密契, move, 1★) | shadow | `chr_quest_craft_enchant_shadow` 莫甘娜·墨契（晨昏星秘儀塔／遠古遺跡／神秘學秘契占星師長袍／32歲） | `ch_1st_batch_shadow_eye` | `fu_move_craft_enchant_shadow` (1★/none/control) | `trait_shadow_abyssal_haste` (2★/shadow) |
| 52 | 探索與地形通行 | `camp_beacon` (遠征烽火, trait, 1★) | thunder / fire / metal | `chr_quest_camp_beacon` 雷歐·烽火（風暴星邊境哨站／蒸汽龐克／邊境先遣信號兵裝／31歲） | `line_thunder_beaconowl` | `fire_mane_pounce` (2★/yin/mid) | `fu_trait_camp_beacon` (1★/thunder) |
| 53 | 鍛造與冶煉 | `repair_weapon` (礪鋒整備, move, 1★) | metal / fire | `chr_quest_repair_weapon` 鍛冶·鋒（晶礦星鐵匠街／工業／重鍛機械技師護甲／38歲） | `line_metal_whethound` | `fu_move_repair_weapon` (1★/yang/melee) | `trait_fire_furnace_escalation` (1★/fire) |
| 54 | 鍛造與冶煉 | `repair_armor` (盾甲加固, move, 1★) | metal / wood / earth | `chr_quest_repair_armor` 布蘭卡·補甲（晶礦星堡壘／商貿／重裝防具修補工匠裝／36歲） | `line_earth_rivetarmadillo` | `fu_move_repair_armor` (1★/none/control) | `trait_earth_grounding_mantle` (1★/earth) |
| 55 | 鍛造與冶煉 | `salvage_gear` (餘料再生, trait, 1★) | metal / fire / ice | `chr_quest_salvage_gear` 蓋爾·拆解（晶礦星回收場／廢土／廢鐵拆解分解工裝／42歲） | `line_metal_scrapmantis` | `fire_magma_wave` (1★/yin/melee) | `fu_trait_salvage_gear` (1★/metal) |
| 56 | 探索與地形通行 | `merchant_haggle` (商路議價, trait, 1★) | water / wind | `chr_quest_merchant_haggle` 賽琳娜·算盤（風暴星自由港／商貿／海上商會女執事套裝／27歲） | `line_water_pearlcrab` | `wind_zephyr_cutter` (1★/yang/mid) | `fu_trait_merchant_haggle` (1★/water) |
| 57 | 探索與地形通行 | `cliff_climb` (絕壁攀登, move, 1★) | earth / wind / ice | `chr_quest_cliff_climb` 凱伊·岩壁（風暴星大斷崖／原始／高山攀岩繩索輕裝／24歲） | `line_wind_cliffibex` | `fu_move_cliff_climb` (1★/yin/melee) | `trait_wind_slipstream_dodge` (1★/wind) |
| 58 | 戰鬥與收服輔助 | `vessel_salvage` (器皿餘韻, trait, 1★) | shadow / thunder | `chr_quest_vessel_salvage` 諾克斯·回籠（晨昏星暗巷／蒸汽龐克／秘器修復偵探風衣／30歲） | `line_shadow_vesselcrow` | `thunder_conductive_grid` (1★/yin/melee) | `fu_trait_vessel_salvage` (1★/shadow) |
| 59 | 戰鬥與收服輔助 | `mentor_train` (戰技傳習, trait, 1★) | light / wood | `chr_quest_mentor_train` 艾莉絲·教習（翠綠星學院／現代／旅團教官作戰常服／33歲） | `line_light_mentorgriffin` | `wood_pollen_jet` (1★/yang/mid) | `fu_trait_mentor_train` (1★/light) |
| 60 | 探索與地形通行 | `illuminate` (深闇破曉, move, 1★) | light | `chr_quest_illuminate` 盧米埃·提燈（晶礦星深坑／蒸汽龐克／地底探照提燈技師裝／29歲） | `line_light_lanternmoth` | `fu_move_illuminate` (1★/none/control) | `trait_light_guiding_beam` (2★/light) |
