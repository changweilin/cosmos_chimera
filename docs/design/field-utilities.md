# 生活主動技與被動技（Field Utilities）

每隻宙獸型態最多擁有 **1 個**場外生活能力（`field_utility`，可為 `none`），分為**生活主動技（Move）**與**生活被動技（Trait）**。設計核心為「**生活 × 屬性 × 戰鬥**」三位一體契合：生活能力不獨立於戰鬥之外，而是順應屬性的物理與生態法則，透過**副手器皿配對**與**天氣／地形／物質反應**回饋戰鬥決策。

> 規則層實作：`Creatures.FieldUtilityRules`（`Assets/_Project/Features/Creatures/Api/FieldUtilityRules.cs`）；資料列舉：`Data/schemas/common.schema.json#/$defs/fieldUtility`；全部 80 項對應戰鬥效果規格見 [field-utilities-combat.md](field-utilities-combat.md)（資料：`Data/field-utilities/field-utilities.json`）。

採礦、纖維採集、原料加工、工具／器皿／裝備製作與穿戴見 [crafting.md](crafting.md)；延伸既有生活能力，不增加每型態可持有的能力數量。製造擴充（D0-U4）改以製造專屬 `field_utility` 提供裁縫／鍛造／木工／珠寶／附魔（含採集＞加工＞附魔循環）等資格，見 [crafting.md#製造擴充](crafting.md#製造擴充)。

## 1. 隊伍與副手生效規則
- **主力（6 隻）**：直接貢獻各自的 `field_utility`（不論 Move 或 Trait）。
- **副手**：**生活／探險功能（`field_utility`）不限制副手器皿**，無論裝備**符籙卡片**（`talisman_card`）、**琉璃珠**（`glass_bead`）或**魔術方塊**（`magic_cube`），皆可對隊伍生效各自的 `field_utility`（`FieldUtilityRules.CollectTeamUtilities`）。
- **器皿限制僅限戰鬥功能**：副手的器皿僅規範其**戰鬥提供項目**——
  - **符籙卡片**（`talisman_card`）→ 生效戰鬥 `signature_move`（及生活技對應戰鬥 Move）
  - **琉璃珠**（`glass_bead`）→ 生效戰鬥 `trait`（及生活技對應戰鬥 Trait）
  - **魔術方塊**（`magic_cube`）→ 僅解鎖主力超載與魔術方塊固定元素／抗性加成，不提供戰鬥主動技／被動技
- **設計意圖**：玩家挑選副手時，生活與探險功能可自由搭配任一器皿副手；戰鬥層則仍須權衡「關係表連線 × 跨屬性戰鬥主動技／被動技／超載器皿分工」。

## 2. 十大屬性「生活—戰鬥—環境」定位
| 屬性 | 生活與生態核心 | 戰鬥／環境聯動契合點 |
|---|---|---|
| **金** `metal` | 磁力回收、精密鎖定、機械設施適應 | 粉碎易碎物（×2）→ 磁吸雙倍拾取素材；高抗控場配合收服鎖定 |
| **木** `wood` | 植物採集、乳品補給、雨林適應 | 雨天威力+10%／CD−10%；進場回血配採集／料理提供無損續航 |
| **水** `water` | 釣魚、游泳、潛水、深海適應 | 降雨天氣（+20%/−15%）主場；滅火（屬性環境互動，非獨立 `field_utility`）；水面過河／登島與 > 1 m 水下資源開拓 |
| **火** `fire` | 烹飪料理、恆溫孵蛋、營火復甦、火山適應 | 點燃可燃物與煤油爆燃；將採集／釣魚食材轉為**戰前食物 Buff** |
| **土** `earth` | 破除路障、地質尋寶、礦坑適應 | 粉碎岩石／結晶（×2）＋掉落率提升，構成破壞開路與資源引擎 |
| **冰** `ice` | 凍結留敵、冰原騎乘／疾行、冰冠適應 | 凍結物件變易碎（配土／金粉碎）；暴雪天防止稀有野生逃逸 |
| **風** `wind` | 天氣操縱、平流層飛行、浮空（突破平流層）、太空適應 | **主動切換天氣**（改寫雙方威力/CD/領域/彈道），吹飛輕物件 |
| **雷** `thunder` | 高速騎乘、瞬步脫戰、高塔適應 | 騎乘高速切入接 `charge` 突進開戰；雷暴天移動／導電物質雙加成 |
| **光** `light` | 潛力偵查、光翼飛翔、村落傳送、神廟適應 | **戰前洞察弱點抗性與潛力**，指導換手與投擲收服道具決策 |
| **影** `shadow` | 隊伍隱身、暗影偷竊、迷宮適應 | 迷霧天氣隱蔽疊加；繞過雜魚或偷襲繞背（`flank`）先手掠奪素材 |

## 3. 進階地形免疫（Trait × 10）
<a id="terrain-immunity"></a>

[進階地形挑戰](terrain-challenges.md)中的實體障礙、直接命中與機關對已免疫隊伍仍生效。
對應 [planet-world.md#進階地形與通行限制](planet-world.md#進階地形與通行限制) 的 10 種屬性進階地形地城，皆屬 **Trait（主力或任意器皿副手皆可提供場外免疫；戰鬥 Trait 則須琉璃珠副手）**，必須嚴格匹配對應屬性物種：

| `field_utility` ID | 屬性 | 解除進入限制之進階地形 | 建議階級 | D0 持有物種 |
|---|---|---|---|---|
| `immune_laboratory` | 金 | 機房／工廠／研究室 | 矮行星（少年+） | `metal_gear_strider` |
| `immune_rainforest` | 木 | 雨林 | 矮行星（少年+） | `wood_plume_peafowl` |
| `immune_deep_sea` | 水 | 深海 | 矮行星（少年+） | `water_skiff_eel` |
| `immune_volcano` | 火 | 火山／火山口 | 矮行星（少年+） | `fire_mane_stalker` |
| `immune_cave` | 土 | 礦坑／地底／洞穴 | 矮行星（少年+） | `earth_gilded_warden` |
| `immune_ice_cap` | 冰 | 冰棚／冰冠／永久凍土 | 行星（成年+） | `ice_tundra_dreadnought` |
| `immune_tower` | 雷 | 高塔／摩天樓層 | 行星（成年+） | `star_skyhoof_steed` |
| `immune_space` | 風 | 太空設施／浮空島 | 行星（成年+） | `wind_monsoon_galeon` |
| `immune_labyrinth` | 影 | 迷宮 | 超巨星（超載） | `moon_longnight_wolf` |
| `immune_temple` | 光 | 神廟 | 超巨星（超載） | `sun_array_skyheron` |

> **與空間通行生活技之分工**：本節 10 項進階地形免疫（Trait）負責解除進階地形地城的極端環境限制與軟性危害；水域深度與垂直高度的可達性（`swim`／`dive`／`fly`／`levitate`）與攀崖（`cliff_climb`）則屬生活主動技（Move），見〈[水域與垂直空間通行](#水域與垂直空間通行)〉。場外探索機能由主力與任一器皿副手共同提供。

## 4. 主動生活主動技（Move × 14，場外不限副手器皿；戰鬥 Move 須符籙卡片）
數值與冷卻為設計暫定值，實作時收斂至 `Data/balance.json`。

| ID | 契合屬性 | 場外生活效果 | 與戰鬥／環境／屬性之契合聯動 | D0 持有物種 |
|---|---|---|---|---|
| `weather_control` | 風（／水／火） | 主動切換當前區域天氣至目標天氣，持續至下一個自然天氣時段；共用冷卻 180 秒（見下節） | **核心戰術橋樑**：戰前切至雷暴/降雨/高溫/暴雪/迷霧，直接套用 `WeatherProfiles` 的威力（+15~25%）、CD（−10~15%）與迷霧隱蔽 | `wind_reed_skiff` |
| `party_stealth` | 影（／木／風） | 開啟隊伍隱身，野生領域偵測距離大幅縮小 | 結合 `Fog` 迷霧減半規則可零距離繞背先手；適合 `flank` 繞背刺客避開無謂消耗、直取目標 | `cr_shadow_eye_juvenile` |
| `steal_item` | 影（／雷／風） | 對未開戰或開戰中目標發動竊取，取得 1 個屬性素材或消耗品 | 不擊倒目標即可先掠奪素材，適合與 `prevent_escape` 搭配「先偷再收服」 | `moon_shade_wolf` |
| `cook_fire` | 火 | 消耗採集／釣魚食材現場生火料理 | 回復隊伍 HP 並賦予**限時戰前食物 Buff**（如對應屬性專精/抗性或翻滾 CD 減免），串起採集與戰鬥 | `fire_ember_cub` |
| `campfire_revive` | 火／光 | 紮營點燃營火，復甦 1 隻昏厥的主力宙獸（每場 run 限次或耗材） | 解決 D0-R1「昏厥持續整場 run」的續航痛點；僅限火/光療癒系持有，不跨屬硬塞 | *(預留 P5 火/光療癒種)* |
| `open_obstacle` | 土（／金／火） | 直接破壞阻擋道路或捷徑的巨岩／封鎖物 | 與 `destructibles.md` 土/金粉碎易碎物同源；打通地城捷徑並依物質觸發素材掉落 | `earth_auric_sovereign` |
| `mount` | 雷／冰／土／風 | 騎乘宙獸高速移動，免疫地貌基礎移動懲罰 | 縮短大星球（640–1280 m）趕路時間；遇敵解鞍立即銜接衝鋒/進場觸發（`on_summon`） | `star_storm_colt`、`ice_rime_strider` |
| `fly` | 風／光／火 | 空中飛行／滑翔（`1250` permille / 1.25×，`FlySpeedPermille`），飛越地形高低差與水域；**上限為平流層（`≤ 1.0 R`）**，可抵達空島與空島部落；另提供被動**乘風滑翔**能力（於空中按跳躍或入上升氣流由該宙獸帶飛滑翔） | 跨越峽谷、裂谷、水域與空島的立體機動，搶佔遠程高地視線 | `sun_heliostat_heron` |
| `levitate` | 風（／光／雷） | **浮空（懸浮）**（`1000` permille / 1.00×）：近地無視沼澤、深沙與冰原低摩擦打滑；高空可穿越 `≤ 1.0 R` 並**不受平流層限制**，前往太空站（`1.25 R`；探索上限 `1.6 R`） | 反制地表懲罰並解鎖大氣層外探索（進階太空地城另須 `immune_space`） | `wind_flute_cruiser` |
| `swim` | 水（／冰／木） | **游泳**（`1150` permille / 1.15×）：協助隊伍於水面快速移動，**過河**或**登入島嶼**；限水面與水深 `≤ 1 m`，不可下潛 `> 1 m`（待補入 schema／`FieldUtility`） | 銜接河谷與群島探索動線，不繞橋即可涉渡水域登島切入戰鬥或採集水岸資源 | *(預留 P5 水／兩棲／極地泳行種)* |
| `dive` | 水 | **潛水**：**水面慢速通行（`850` permille / 0.85×，慢於 `swim`）**；**下水超過 `1 m` 必備**（水下 `1000` permille / 1.00×），前往**深海城市**與海底資源 | 開放海底與深海聚落動線，取得稀有水屬性素材（進階深海地城另須 `immune_deep_sea`） | `water_catamaran_serpent` |
| `fishing` | 水／冰 | 於海面或河流釣取單隻高階水產食材與低階素材（含極地冰釣） | 供給 `cook_fire`／`freeze_prep` 高品質食材，將水系地形轉為穩定補給站 | `water_wave_elver` |
| `cast_net` | 水 | 於水域撒網批次撈捕水產食材（張網捕撈） | 適合快速累積大量平價魚貝食材，與 `fishing` 單點高星等互補 | `water_ivory_calf`（P5-03 草稿 02，demo 池） |
| `hunt_ground` | 火／土／影／雷 | 狩獵陸棲野生生物取得地面肉類食材 | 供給高回復肉類料理；火屬性擊倒可聯動熟肉直出 | `fire_ember_crocodilian`（P5-03 草稿 02，demo 池） |
| `hunt_sky` | 風／雷 | 狩獵空域飛禽取得禽肉與蛋類食材 | 補足高空／懸崖地形的蛋白與蛋類來源 | `wind_crossbow_fledgling`（P5-03 草稿 02，demo 池） |
| `set_trap` | 土／影 | 於地表設置動物／昆蟲陷阱，探索期間定時收成食材（巧陷採獲） | 被動補給肉類與蟲類食材；道具陷阱不強制要求此技，持有時提升收成 | `earth_pillar_chimera`（P5-03 草稿 02，demo 池） |
| `harvest_crops` | 木／土／水 | 於聚落農田或野生作物區收割穀物、塊莖與油料作物（農田收穫） | 搭配 `culinary_prep` 磨粉／榨油，構成聚落與田野補給線 | `wood_betel_sprout`（P5-03 草稿 02，demo 池） |
| `chill_brew` | 冰／水 | 不需生火即可調製冰沙與冷湯特調（冰鎮特調） | 讓水／冰隊伍擁有獨立料理主動技，提供降溫、火抗與狀態免疫 | `ice_hull_cutter`（P5-03 草稿 02，demo 池） |
| `quick_escape` | 雷／風／影 | 強制脫離野生戰鬥並拉開安全距離（BOSS 戰不可用） | 遇見屬性嚴重不利或高階菁英時保命止損，保留已獲素材與收服成果 | `star_blaze_foal` |
| `return_village`（候鳥歸途） | 風／光／木 | **候鳥歸途**（4 號小鎮風屬性主線技能）：自由傳送至所有已實際抵達過的城鎮／聚落，並可跨天體傳送回**搖籃星**家園營地（深海城市仍須 `dive`） | 大星球探索滿載後快速回補、跨地區串連 1～9 號城鎮動線與返鄉觸發搖籃星劇情 | `wood_canopy_regent` |
| `repair_weapon` | 金／火 | 依武器製作素材與**損壞率的 25%** 現場維修武器（`ceil(製作需求 × 0.25 × 損壞率)`，各項至少 1 份；無此技時為 50%） | 大幅降低長途探索攜帶 2★／3★ 武器耗損後的維修原料壓力，維持武器詞綴與基礎倍率輸出 | *(預留 P5 武器工匠種)* |
| `repair_armor` | 金／木／土 | 依防具（盾／上身／下身）製作素材與**損壞率的 25%** 現場維修防具（`ceil(製作需求 × 0.25 × 損壞率)`，各項至少 1 份；無此技時為 50%） | 保障持久戰格擋盾牌與上下身防具續航，避免耐久歸零失去防禦與陰陽守加成 | *(預留 P5 護甲修繕種)* |
| `cliff_climb` | 土／風／冰 | 未取得飛行前攀爬陡峭斷崖與岩壁，開啟立體探索捷徑 | 與 `fly` 分層接力，縮短早期地形繞路並搶佔高地視野 | *(預留 P5 攀岩種)* |
| `illuminate` | 光 | 擴大夜晚、洞穴、地城與深海的照明與可視範圍 | 消除昏暗環境視野盲區，配合遠程光屬性先手壓制 | *(預留 P5 提燈種)* |

### <a id="食物多路線"></a>食物多路線（參考《曠野之息》）
> 加工品、料理判定（自由投料、效果疊加／抵銷）、路線組合與招牌料理表見 [cuisine.md](cuisine.md)。
- **設計原則**：[encyclopedia.md](encyclopedia.md#十屬性生活技能組合角色任務食物武器防具路線飛行) 的「釣魚 → 冷凍 → 清蒸鱸魚」作為主線示範路線；一般探索與 `Food` 系統採**多路線網狀結構**，同一目標食材與料理可由不同生活技組合達成：
  1. **採集端多路線**：水產（`fishing` 高星等單釣 vs `cast_net` 批次撒網）、肉類（`hunt_ground`／`hunt_sky` 主動狩獵 vs `set_trap` 定時收成）、植蔬與菌類（`forage_berries` 野外採果 vs `harvest_crops` 農田收割 vs `forage_fungi` 洞穴／沼澤採菇）。
  2. **備料／加工端四線並存**：
     - **生火直烹**（火 `cook_fire`）：解鎖 `Grill`／`Stew`／`StirFry`／`DeepFry`／`Steam`，快手產出高回復與攻防 Buff。
     - **急凍保鮮**（冰 `freeze_prep`）：將生鮮急凍保鮮並作為冷製／精製料理基底，兼顧耐熱抗性與主線精製路線。
     - **精細備料**（冰／木／金／水 `culinary_prep`）：負責 `ColdMix`（涼拌）／`Grind`（研磨）與 `Steam`，讓無火屬性的隊伍也能在野外製備功能性冷食與拉高料理品質。
     - **發酵與燻製**（水／木／影 `ferment_cure`、風／火 `smoke_dry`）：將肉／魚／乳品發酵熟成以延長 Buff 時效，或風乾燻製為便攜乾糧。
  3. **料理端雙線與一材多做分流**：除火系 `cook_fire` 外，水／冰系可透過 `chill_brew` 調製冷湯與冰沙特調；同一食材（如生鱸魚）可直烤（`cook_fire`）、急凍後蒸煮（`freeze_prep` + `cook_fire`）、冷拌／特調（`culinary_prep`／`chill_brew`）或醃漬風乾（`ferment_cure`／`smoke_dry`）。

### <a id="主動操縱天氣"></a>主動操縱天氣
- 在冒險手冊「生活技能」選擇八種天氣之一（含晴天）；須有生效的 `weather_control`，依主力／副手器皿規則授予資格。
- 覆寫**施放時所在的區域**，到下一個自然天氣 180 秒時段邊界結束；同區域內各地貌及雙方宙獸皆使用覆寫。離開區域不把天氣帶往其他區域，同時段返回仍有效。
- 每次成功施放後，共用冷卻 **180 秒**（`Data/balance.json#field_utilities.weather_control_cooldown_ms`）；切換區域、選擇其他天氣均不重置冷卻。沒有能力或冷卻未到時拒絕，且不改變天氣或冷卻。
- 覆寫到期後回到當地地貌與當前時段的自然天氣。所有時間沿用 run 模擬時鐘；手冊暫停時不計時。覆寫與冷卻不跨 run／不存檔。

### <a id="水域與垂直空間通行"></a>水域與垂直空間通行
| 空間層級 | 高度／深度定義 | 可出現之聚落／地物範例 | 所需生活技（Move） | 對應進階地城免疫（Trait） |
|---|---|---|---|---|
| **平流層以上（太空／高軌道）** | 高度 **> `1.0 R`**（太空站位於 `1.25 R`，探索上限 `1.6 R`） | 太空站（`SpaceStation`）、高軌道設施 | `levitate`（`1000` permille；`fly` 無法到達） | `immune_space` |
| **平流層以下高空** | 地表以上至 **≤ `1.0 R`**（空島上限 = 星球半徑 `R`） | 空島（`SkyIsland`）、**空島部落**（行星 `R ≥ 960` 以上） | `fly`（`1250` permille，首選）或 `levitate`（`1000` permille） | `immune_space`（浮空島地城） |
| **陸地與淺水** | 陸地，及水深 **≤ 1 m** 之淺灘／淺溪 | **起始城鎮（必在陸地）**、村落、遺跡、巢穴 | 無（陸地 `1000`；涉水 `800`，持任一水域／浮空／飛行技可免除涉水減速） | 依進階地形（見 §3） |
| **水面（河川／海域表面）** | 河川、海峽與海域水面（不下潛） | 過河動線、離岸島嶼、隔水海島聚落（行星 `R ≥ 960` 以上） | `swim`（`1150` permille，最佳）或 `dive`（`850` permille，較慢）；亦可由 `fly`／`levitate` 空中越過 | — |
| **水下／深海** | 下水深度 **> 1 m** | **深海城市**（行星 `R ≥ 960` 以上）、海底地物（P3-23） | `dive`（`1000` permille；`swim` 無法下潛 `> 1 m`） | `immune_deep_sea`（深海地城） |

- **平流層、空島與太空站高度**：平流層高度 = `1.0 R`（`PlanetConfig.Radius`），為空島（含空島部落）存在上限；太空電梯與太空站規格高度定為 **`1.25 R`**（高於平流層 `0.25 R`，探索上限 `1.6 R`）。同時持有 `fly` 與 `levitate` 時，`≤ 1.0 R` 採 `fly` 速度（`1250`），突破 `1.0 R` 無縫轉 `levitate`（`1000`）。
- **水深 1 m 分界與泳速分工**：水深 `≤ 1 m` 可步行涉水（`800`）；水面過河／登島以 `swim` 最快（`1150`，契合屬性 `水／冰／木`），`dive` 亦可於水面通行但較慢（`850`），同時持有時水面取較高者（`1150`）；**下水超過 `1 m`** 僅能使用 `dive`（水下 `1000`）。以上速度倍率已收斂於 `Data/balance.json#field_utilities` 與 `FieldUtilityRules`／`SpatialTraversalRules`。
- **起始城鎮與非大陸聚落**：起始城鎮必在陸地（`SettlementDomain.Land`）；空島部落（`SkyTribe`）、深海城市（`DeepSeaCity`）與隔水海島聚落（`IslandSettlement`）僅於**行星以上（`R ≥ 960`）**生成且規模較大陸聚落小（見 [planet-world.md#道路與建築](planet-world.md#道路與建築)）。`return_village`（候鳥歸途）僅限傳送至**已抵達登錄**的城鎮／聚落或**搖籃星**；傳送至深海城市時仍須隊伍具備 `dive`（防卡死），空島部落與搖籃星不限。
- **實作現況**：`swim` 已補入 `common.schema.json`、`GameDataEnums.cs`、`FieldUtilityRules.cs`、`SpatialTraversalRules.cs` 與三語文案；`SettlementPlanner` v4 與 `LandmarkPlanner` v2 已實作 `1.25 R` 太空電梯／太空站與行星以上非大陸聚落；`SphericalCharacter`（`TraversalEnvelope`）與 `RunSession` 已接線水深 `1 m` 門檻、`swim`／`dive` 水面與水下移動、`fly` `1.0 R` 平流層上限、`levitate` `1.6 R` 浮空與 `ReturnVillage` 已發現聚落傳送。P5 正式物種分配待後續內容批次補齊。

## 5. 被動生活被動技（Trait × 8，場外不限副手器皿；戰鬥 Trait 須琉璃珠）
| ID | 契合屬性 | 場外生活效果 | 與戰鬥／環境／屬性之契合聯動 | D0 持有物種 |
|---|---|---|---|---|
| `scout_potential` | 光（／金／雷） | 接近未開戰野生時顯示詳細弱點抗性、個體潛力與掉落預覽 | **戰前情報決策**：針對目標負抗性切換主力／副手屬性，並判斷該「擊倒刷素材」或「留手收服」 | `sun_mirror_chick` |
| `catch_rate_up` | 金／光／木 | 提升投擲三類收服道具的基礎收服成功率 | 搭配 `prevent_escape` 與控血戰術，顯著降低稀有菁英／BOSS 捕獲失敗風險 | `metal_chronos_engine` |
| `prevent_escape` | 冰／土／影 | 凍結／封鎖野生宙獸退路，大幅降低其脫戰或逃跑機率 | 與冰屬性控場意象一致；確保高價值目標不因拉扯過遠（>40 m）而脫戰重置 | `ice_frost_fledgling` |
| `drop_rate_up` | 土（／金／影） | 提升擊倒野生與破壞物件時的素材／珠寶掉落率 | 與 `destructibles.md` 破壞掉落聯動，加速進化素材與 Tier 3 珠寶累積 | `earth_pebble_pawn` |
| `magnet_pickup_double` | 金（／雷） | 自動磁吸周圍掉落物，並機率／固定使拾取的碎片素材數量雙倍 | 戰鬥中順帶打壞建築／岩石後無須繞場撿取，直接擴大破壞經濟收益 | `metal_clock_chick` |
| `forage_berries` | 木 | 經過森林／草叢散佈物時自動或互動採集回復漿果 | 提供戰間低成本 HP 回復與 `cook_fire` 基礎食材來源 | `wood_fern_chick` |
| `produce_milk` | 木／土（草食哺乳系） | 定期產出營養乳品（可直接使用或作為料理基底） | 提供高回復量戰間補給，僅限符合生態原型的草食哺乳類宙獸持有 | `earth_temple_tuskbeast`（P5-03 草稿 02，demo 池） |
| `freeze_prep` | 冰 | 將生鮮食材急凍保鮮並轉為冷製／精製料理基底 | 串接水產採集與高階蒸煮，並為火熱環境提供冷製食譜基底 | `ice_sled_buoy`（P5-03 草稿 02，demo 池） |
| `culinary_prep` | 冰／木／金／水 | 解鎖野外 `ColdMix`／`Grind`／`Steam` 並提升料理品質（精細備料） | 與 `cook_fire` 同時在隊時可達成 `Masterwork` 最高品質料理 | `metal_gate_calf`（P5-03 草稿 02，demo 池） |
| `forage_fungi` | 影／土 | 於洞穴、沼澤與林蔭採集菌菇與松露食材 | 補足地下與陰暗地形的食材獲取來源 | `earth_lotus_cub`（P5-03 草稿 02，demo 池） |
| `ferment_cure` | 水／木／影 | 將肉類、魚類與乳品發酵熟成 | 延長料理增益持續時間，解鎖發酵系配方 | `shadow_tundra_foal`（P5-03 草稿 02，demo 池） |
| `smoke_dry` | 風／火 | 將肉類與水果風乾燻製為便攜乾糧 | 提供戰間低門檻快速回復補給 | `fire_spark_barkling`（P5-03 草稿 02，demo 池） |
| `gather_essence` | 土／冰／金 | 從晶簇、靈苔與異象節點採萃附魔靈質素材（星塵採萃） | 供給武器／防具附魔媒介原料（P5 前暫由 `drop_rate_up`／`scout_potential` 代行） | *(預留 P5 萃靈種)* |
| `ice_stride` | 冰／水 | 於水面凝結臨時冰道步行並免除冰原雪地打滑減速 | 反制冰原打滑與淺水／過河減速，提供非 `swim` 的水域通行解方 | *(預留 P5 冰行種)* |
| `sense_treasure` | 金／雷／光 | 擴大寶箱、礦脈、晶簇與遺跡隱藏節點的偵測半徑 | 強化大星球探圖尋寶與採集效率 | *(預留 P5 尋寶種)* |
| `weather_ward` | 冰／雷／水 | 減半暴雪、雷暴、沙塵與濃霧造成的視野與翻滾冷卻懲罰 | 提升惡劣天氣探索與閃避穩定度 | *(預留 P5 極境適應種)* |
| `camp_beacon` | 雷／火／金 | 紮營料理時驅離低階野生並建立一個野外臨時返回信標 | 保障野外整備安全並擴充 `return_village` 的臨時返回點 | *(預留 P5 營地守衛種)* |
| `egg_hatch_boost` | 火（／光） | 縮短大廳孵蛋所需的場次或步數條件 | 恆溫孵化意象；讓火屬性主力／副手兼具高爆發與育成加速價值 | `fire_pyre_monarch` |
| `salvage_gear` | 金／火／冰 | 拆解多餘或淘汰裝備，回收 **25%** 加工素材（`max(1, 製作需求 / 4)`） | 將淘汰與過渡裝備轉化為高階鍛造／維修原料循環 | *(預留 P5 拆解工匠種)* |
| `merchant_haggle` | 水／風 | 商店購買裝備享 **15% 折扣**，出售素材與加工品金幣 **+20%** | 放大金幣經濟循環效率，加速購入 1★ 裝備與累積資金 | *(預留 P5 商貿交涉種)* |
| `vessel_salvage` | 影／雷 | 收服失敗時有 **35% 機率**回收消耗的製作收服器皿 | 降低高階野生捕獲失敗時的製作器皿損耗 | *(預留 P5 器皿回收種)* |
| `mentor_train` | 光／木 | 戰鬥結束時提升隊伍與副手經驗共享比例 **15%** | 加速新收服副手與低階進化線練等追趕 | *(預留 P5 協同教習種)* |

> **總量與屬性平衡**：全系統共 **80** 項生活技，**主動技（Move）40 項／被動技（Trait）40 項**（各半 50/50）；十大屬性 `IsElementAligned` 可用總量皆收斂於 **14～15 項**（冰/水/風/影/雷 14、金/火/土/木/光 15），且製造類（含 `craft_tailor_wood`）與主線綁定項目皆維持不變。

## 6. 多屬性戰鬥與生活搭配範例（Multi-Element Combat-Paired）
以下展示如何透過「主力（戰鬥核心）+ 副手（跨屬性主動技/被動技 + 生活能力）」組成高契合隊伍：

1. **風雷極速控場組**：主力 `star_storm_colt`（雷+風，高突進 `charge` + `mount` 騎乘）＋ 符籙副手 `wind_reed_skiff`（風，`weather_control` + 風主動技）。戰前切**雷暴**天氣，騎乘高速切入開戰，享雷招 +25% 威力／−15% CD；遇雷抗敵人則改用副手風招。
2. **光影情報掠奪組**：主力 `moon_longnight_wolf`（影+冰，`flank` 繞背 + `immune_labyrinth`）＋ 琉璃珠副手 `sun_mirror_chick`（光，`scout_potential` + 光射程被動技）或 `metal_chronos_engine`（金+土，`catch_rate_up`）。先偵查弱點、迷霧隱身繞背偷襲，高潛力目標直接提昇捕獲率收服。
3. **火木永續烹飪組**：主力 `fire_ember_cub`（火，`cook_fire` + 燃燒反應）＋ 琉璃珠副手 `wood_fern_chick`（木，`forage_berries` + `trait_wood_photosynthesis` 進場回血）。木補火打水/土盲區，森林採果現場生火料理轉化為戰前 Buff。
4. **土金破障尋寶組**：主力 `earth_auric_sovereign`（土，`open_obstacle` + 粉碎易碎物）＋ 琉璃珠副手 `metal_clock_chick`（金，`magnet_pickup_double` + 合金抗性）。大範圍重擊轟碎岩石建築，自動磁吸雙倍進化素材。
