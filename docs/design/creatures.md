# 宙獸系統

## 資料模型（schema：`Data/schemas/creature.schema.json`，P0-05 建立）
| 欄位 | 說明 |
|---|---|
| `id` | 全域唯一 snake_case |
| `line_id` / `stage` | 進化線 ID；資料契約目前為 `juvenile` 幼年 / `adolescent` 少年 / `adult` 成年；超載見〈超載〉（待 P2-05 接線） |
| `mythic` | 可選布林值（預設 `false`）；`true` 為七神獸（風林火山雷陰＋第 7 隻「孫子兵法」），豁免技能星級六能力扣減並提升抗性／元素總額（見〈綜合值預算與三池交換〉） |
| `size_class` | 體型級距 `XS` / `S` / `M` / `L` / `XL`（見〈體型級距〉） |
| `body_plan` | 形體（必填，21 種封閉清單），決定蛋殼型與破蛋演出；同一進化線各型態可不同。定義見 [creature-eggs.md#形體軸](creature-eggs.md#形體軸) |
| `ai_style` | 戰鬥 AI 走位風格 `keep_distance` / `flank` / `charge` / `hold`，逐階必填（Q-C21，見 [combat.md#戰鬥 AI](combat.md)） |
| `niches` | 生態棲位：每個形態提供候選棲位與正整數權重（`[{niche, weight}]`）；個體依出生環境選棲位，再抽習性。候選地貌聯集須涵蓋全部地貌。規格見 [creature-ecology.md](creature-ecology.md) |
| 習性（個體） | 不是物種欄位：生成時由棲位抽出，決定野生領域距離，見 [creature-ecology.md#習性](creature-ecology.md#習性) |
| `evolves_to` | 下一階段 ID（成年為 null） |
| `evolution` | 現行契約 `{exp, materials: [{element, tier, qty}]}`；P2-12 待改為等級門檻，成年仍為 null（見〈進化〉） |
| `resist` | 十屬性抗性：`{metal, wood, water, fire, earth, ice, wind, thunder, light, shadow}` 整數（單項 25–175，基準總和 1000；指數減傷見 [combat.md#傷害公式](combat.md#傷害公式)） |
| `mastery` | 十屬性元素攻擊：`{metal..shadow}` 整數（單項 0–125，基準總和 300；僅 3–5 項有值且至少一項 125，其餘為 0；指數增傷見 [combat.md#傷害公式](combat.md#傷害公式)） |
| `stats` | 六大能力值 `hp` / `speed` / `yin_atk` / `yang_atk` / `yin_def` / `yang_def`（LV100 基準，見〈六大能力值〉） |
| `signature_move` | 一個精通主動技 ID（主動技帶星級，見〈技能星級〉） |
| `trait` | 一個被動技 ID（被動技帶星級，見〈技能星級〉） |
| `field_utility` | 最多一個場外生活主動技／被動技（預設 `none`，規格見 [field-utilities.md](field-utilities.md)） |
| `affix_category` | 可選；指定進化線共用的個體詞綴類別（`weapon` / `armor` / `accessory`），省略時依成年型態三池分配與六圍推導（見〈個體詞綴〉） |
| `concept` | 外觀組合 + 文化原型（見 `creature-concept-pipeline.md`） |

## 十大屬性
金 metal · 木 wood · 水 water · 火 fire · 土 earth · 冰 ice · 風 wind · 雷 thunder · 光 light · 影 shadow
**沒有全域相剋表**：相剋完全由每隻宙獸自己的 `resist` 表達（< 100 ＝弱點、> 100 ＝抗性）。設計批次時以抗性分布檢查平衡，而不是查相剋表。（Q-C1 定案）

外觀意象、屬性專精與屬性抗性各自設計；外觀含某元素，不強制具有該屬性專精或正抗性；副專精也不強制伴隨同屬性正抗性（P5-08 A10／Q-C27）。金線成年保留土副專精，水線成年風抗 0、冰線成年金抗 0、日線成年水抗 −15 等現有數值均沿用。

## 六大能力值
取代舊四維（CON／STR／SPI／AGI）。現有資料由 `tools/demo-data/six_stats.py` 機械轉換（Q-C74，全部技能先設 ★），報告 `Data/_incoming/d0-s1-six-stats/report.md` 待人工審核。

| 能力 | 說明 |
|---|---|
| HP | 最大 HP ＝ HP 點 × 10（`Data/balance.json#hp.per_point`）；等級先縮放點數再乘 |
| 速度 | 移動速度、主動技 CD（[derived-stats.md](derived-stats.md)） |
| 陽攻 / 陽守 | **陽**＝由外而內的傷害：刀劍、抓擊、槍傷、燃燒、腐蝕等 |
| 陰攻 / 陰守 | **陰**＝由內而外的傷害：打擊、衝擊波、電擊、輻射、神經毒素等 |

攻守如何進入傷害見 [combat.md#傷害公式](combat.md#傷害公式)。

- 陰陽與屬性**非絕對對應，但有傾向**；每個傷害主動技必填 `polarity: yin|yang` 其一，不由屬性推導。
- 射程／判定範圍、閃避率、命中：所有宙獸**基礎值相同**，只由技能（主動技／被動技）與裝備強化。十屬性抗性與專精仍是物種資料（〈十大屬性〉）。
- 裝備各管哪一面見 [crafting.md#穿戴與數值](crafting.md#穿戴與數值)。
- **平衡**：技能星級越高的宙獸，六能力值綜合值越低，反之亦然。神獸例外，另行設計。

### 綜合值預算與三池交換（設計規格；現行程式／資料待遷移）
一隻宙獸的數值由三個池組成，採**份數**統一計價（成年 ★+★ 基準合計 **1000 份**）：

| 數值池 | 基準份數 | 換算比例 | 基準總點數 | 單項與分布限制（交換後亦須嚴格遵守） |
|---|---|---|---|---|
| **六大能力值** | 階段基準（成年 600） | **1 點 = 1 份** | 依階段與星級（見下表） | 非負整數 |
| **十屬性抗性** | 200 份 | **5 點 = 1 份** | 1000 | 10 項皆在 **25–175** |
| **十屬性元素攻擊** | 200 份 | **3 點 = 2 份**（1.5 點/份） | 300 | 10 項皆在 **0–125**；僅 **3–5 項**有值、**至少 1 項滿值 125**、其餘為 **0** |

六大能力值在交換前先套用技能星級預算：

```text
六能力星級預算 = 階段基準 × (1 − 0.10 × (精通主動技星數 + 被動技星數 − 2))
```

| 階段 | 幼年 | 少年 | 成年 | 超載 |
|---|---:|---:|---:|---:|
| 階段基準（★+★） | 400 | 500 | 600 | 720 |
| ★★★+★★★（×60%） | 240 | 300 | 360 | 432 |

- **跨池交換（最多 50 份）**：在物種基礎值設計階段（非遊戲內洗點），計算完六能力星級預算後，可在「六能力值 / 抗性 / 元素攻擊」三池之間任意交換最多 **50 份**：
  - 總份數守恆：$\Delta_{\text{stats}} + \Delta_{\text{resist}} + \Delta_{\text{elem}} = 0$，且總轉移份數 $\frac{1}{2}(|\Delta_{\text{stats}}| + |\Delta_{\text{resist}}| + |\Delta_{\text{elem}}|) \le 50$。
  - 為維持整數點數，涉及元素攻擊的交換須以 **2 份（= 3 點）** 為單位。
  - 交換後仍須嚴格滿足上表「單項與分布限制」（不可藉交換讓抗性超出 25–175 或元素超出 0–125）。
- 生活能力不計入。`tools/validate-data` 待遷移至本規格後硬性檢查三池份數守恆與單項／分布限制（現行僅檢查舊制六能力總和 ±5%）。階段基準與每星 10% 放 `Data/balance.json`。
- **神獸例外規則（風林火山雷陰＋第 7 隻「孫子兵法」，`mythic: true`）**：
  - 神獸天生持有獨有 `★★★` 主動技與 `★★★` 被動技（皆附副手降階 `★` 版），**豁免技能星級對六能力值的扣減**，四階段維持階段基準 `400 / 500 / 600 / 720`。
  - 抗性池基準提升為 **220 份（1100 點，+10%）**、元素攻擊池基準提升為 **220 份（330 點，+10%）**；單項與分布限制完全維持不變（抗性單項 `25–175`；元素攻擊單項 `0–125`、僅 `3–5` 項非零且至少一項 `125`），跨池交換守恆與 `≤ 50` 份上限亦同一般宙獸。
  - **劇情遭遇 vs 收服後流程**：神獸於劇情遭遇時，地圖／探索階段顯示成年型態（`adult`），進入戰鬥切換為超載型態（`overload`），擊倒後原地褪形為神獸蛋（BOSS 蛋規格，仍須投擲任一捕獲道具收納，成功率強制 **100%**，器皿決定 `vessel`）；收服並孵化後起點為 **LV1 幼年（`juvenile`）**，育成、進化（幼→少→成）與戰鬥超載流程完全同一般宙獸（具完整四型態）。一／二周目極點登場、組隊漫遊規則與第 7 隻神獸「孫子兵法」詳見 [lobby-meta.md#神獸劇情](lobby-meta.md#神獸劇情)。

## <a id="技能星級"></a>技能星級與 1 主 1 被搭配
- 技能（主動技與被動技）分 3 個星級，即稀有度：★ 一般 / ★★ 稀有 / ★★★ 獨有。一般池（主動 274 招＋被動 147 招，另加六神獸獨有各 6 招；第 7 隻「孫子兵法」專屬技能待補）依 **★ 70% / ★★ 28% / ★★★ 2%** 基準設計並補足十屬性一般池各 1 招 ★★★（主動 `189 / 75 / 10`、被動 `98 / 39 / 10`；**生活技無 ★★★**）。星級是技能本身固定的欄位 `star: 1|2|3`；傷害主動技另有必填 `polarity: yin|yang`。
- <a id="嚴格1主1被"></a>**嚴格 1 主 1 被**：每隻宙獸天生固定 1 主動技（`signature_move`）＋ 1 被動技（`trait`）。生活技（`field_utility`）最多一個，可佔主動（`fu_move_<utility>`）或被動（`fu_trait_<utility>`）其中一格；主動技是生活技時被動技必為非生活技，反之亦然。另一格是**補位戰鬥技**：取宙獸的專精屬性；專精 ≥ 2 種屬性時，主動技與被動技盡可能分屬不同的專精屬性。基礎通行與生活技持有即用，60 條對應支線（[field-utility-side-quests.md](field-utility-side-quests.md)）改解鎖強化倍率與專屬配方；10 種進階地形免疫仍由地形試煉解鎖；8 類製造技改綁母星球聚落／家園解鎖。**御三家（各階段）與劇情 BOSS（試煉主 BOSS）的主動技不可為純狀態招**（威力 &gt; 0；`tools/validate-data` 對 `starter_*` 線檢查）；野生宙獸允許。
- ★★★ 獨有：只有一個物種（含其進化線 `line_id`）可擁有；`validate-data` 檢查。★／★★ 可由多個物種共用。
- 技能**作為副手提供時，素質一律降格為 ★**：★★／★★★ 技能另存一份 ★ 版數值（`downgraded`），副手提供時改用該版本；★ 技能無此欄位。主動技的 `downgraded` 可覆寫 `power` / `cooldown_ms` / `accuracy` / `effect`（只能替換既有效果，且保持瞬間／計時同類）/ `effect_duration_ms` / `effect_chance` / `self_cost_hp_percent` / `self_effects` / `self_effect_duration_ms`；被動技的 `downgraded` 為整組 `effects`。`validate-data` 以合併後的 ★ 版重新驗證。
- 超載、生活能力與副手個體詞綴（25%，見〈個體詞綴〉）不受星級降格影響。

## <a id="個體詞綴"></a>個體詞綴（孵化／BOSS／神獸）
- **取得來源與格數**：固定為 **1 格**，於取得個體時決定性抽定並永久保留（進化、轉換器皿、預設套用皆保留，不可由玩家附魔覆寫）；一般野生宙獸與御三家不帶詞綴：
  - **宙獸蛋孵化**：星等遺傳自蛋／親代（`IncubatingEgg.AffixTier`，`1★–3★`，無親代預設 `1★`；神獸蛋固定 `3★`）。
  - **BOSS 捕捉（不限超載）**：星等依所在星球尺度決定——小行星／矮行星（`Asteroid` / `Moon`）`1★`、行星（`Planet`）`2★`、超巨星（`Supergiant`）`3★`（含地表 BOSS、母星巢穴 BOSS、地城／試煉 BOSS 與新手 BOSS）。
  - **神獸（`mythic: true`）**：不論直接捕捉或神獸蛋孵化，星等固定 **3★**。
- **物種三類擇一（武器／防具／飾品）**：每一進化線只屬於其中一類。可於物種資料 `affix_category` 顯式指定（同 `line_id` 須一致）；省略時由該進化線成年型態決定性推導：若元素／抗性三池份數高於基準（神獸 `6600`、一般 `6000`；`mastery×10 + resist×3`）或攻防差距在 ±10% 內（`|(陽攻+陰攻+速度) − (HP+陽守+陰守)| × 10 ≤ 總和`）為 **飾品**，否則防大於攻為 **防具**、餘為 **武器**。
- **詞綴池與星等強度**：沿用 [crafting.md#製造擴充](crafting.md#製造擴充) 之附魔詞彙（武器採單手 `1×` 規格：`1★/2★/3★` 基準 `3/6/10`；防具 `4/8/12`；飾品每格抽 1 項主屬性專精 `+4/+8/+12` 並附主戰 **100% 專精保底**，或 3 項不同屬性抗性各 `+3/+5/+8`）。
- **副手詞綴繼承 25%**：全部三類器皿副手（符籙卡片／琉璃珠／魔術方塊，含第 1 隻魔術方塊）皆將自身個體詞綴的數值以 **25%（向上取整遠離 0：`ceil(|delta| × 25 / 100)`）** 轉移給主力；第 2 隻起魔術方塊副手與既有固定元素／抗性加成並存疊加。飾品類詞綴的 **100% 專精保底** 僅作用於主力自身，**不隨副手轉移**。
- **存檔**：於 `LobbySave` **v24** 起保存（`creature.affix`、`egg.affix_tier`）；v1–v23 舊存檔載入為無詞綴與蛋 `1★`。實作：`CreatureAffix`（`GameData`）、`CreatureAffixRules`（`Crafting`）。

## 等級與成長
等級範圍、御三家起始等級、HP／速度線性成長、各物種解鎖區間及指數經驗曲線統一定義於 [level-progression.md](level-progression.md)。僅 HP 與速度隨等級縮放；陰陽攻守、屬性、基礎抗性、元素攻擊與主動技威力不隨等級線性縮放（等級差僅由共用的 `LevelCurve` `10^((L_atk − L_def) / 99)` 表達，見 [combat.md#傷害公式](combat.md#傷害公式)）。

數值取整、經驗係數與分配（Q-C28～Q-C30）已定案並接入資料契約與執行期，見 [level-progression.md](level-progression.md)。超載規則見〈超載〉（Q-C12 定案）。

## 主動技（`Data/moves/`）
`id, element, kind(damage|effect|both), power, effect{...}, cooldown_ms, accuracy(%), range_class(melee|mid|long), shape, base_range_mm, movement?, origin?, effect_chance?, self_cost_hp_percent?, self_effects?, self_effect_duration_ms?`

主動技依 `range_class` 區分近攻（`melee`）與遠攻（`mid`／`long`），傷害技另有 `polarity`（`yin`／`yang`）；武器須與之匹配才有加成（見 [crafting.md#武器數值模型](crafting.md#武器數值模型)）。

形狀、爆發中心、位移與每招基礎範圍契約統一定義於 `combat.md#主動技形狀（動畫與特效分類用）` 及〈力量 → 範圍/射程〉；`power` 與 `mastery` 的表示域見〈傷害公式〉，其餘非負整數受 C# Int32 上限約束。

（P5-08 A2）草稿主動技 ID `water_aqua_cutter` → `water_crest_slicer`、`wind_air_slash` → `wind_zephyr_cutter`，避開既有作品主動技名稱；舊 ID 登記於 `Data/retired-ids.txt`，不得重用。

## 被動技（`Data/traits/`）
被動效果；以「觸發條件 + 效果」資料描述（例：`on_hp_below:30 → mastery.shadow +20`），不寫死在程式碼。
資料形狀：`{id, trigger: {type, params}, effects: [{type, params}]}`；`type` 詞彙於 P2 收斂為 enum。主動技 `effect` 用同一形狀。
P2-01 封閉詞彙：觸發 `always` / `on_hp_below{percent}` / `on_hp_above{percent}` / `on_summon{duration_ms}` / `on_hit_taken{element|any, duration_ms}` / `on_move_used{element, duration_ms}` / `on_ally_swap{duration_ms}` / `on_hp_cross_below{percent, duration_ms}`（Q-C18）；效果 `mastery_mod{element, delta}` / `resist_mod{element, delta}` / `cd_mod_percent{element|any, delta}` / `evasion_mod_percent{delta}` / `move_speed_mod_percent{delta}` / `range_mod_percent{delta}` / `heal_percent_max_hp{percent}`；D0-S1 追加裝備／技能面 `accuracy_mod{delta}`（命中百分點）/ `crit_rate_mod{delta}` / `crit_damage_mod{delta}`（暴擊百分點）/ `stagger_capacity_mod_percent{delta}`（失衡槽容量相對 %）/ `block_reduction_mod{delta}`（格擋減免百分點）。正式定義在 `common.schema.json#/$defs/trigger`、`#/$defs/effect`；新增一種 = schema + `GameData` enum + P2-09 處理器。觸發與疊加的判定見 `combat.md#被動技觸發`、`#效果疊加`（P2-09）。

純瞬間治療被動技（`effects` 全為 `heal_percent_max_hp`）的 `trigger.params.duration_ms` 統一填 `1000`，僅滿足事件觸發的 schema 必填條件，不代表治療持續時間或冷卻；玩家文案不得寫成「持續 N 秒回血」或顯示這個佔位秒數（P5-08 A17）。混合持續效果的被動技保留實際效果時長。

## 隊伍規則
- 一場遊戲身上宙獸攜帶上限為 **6 × 5 = 30 隻**（`主力上限 6 × (1 + 副手上限 4)`，實務隨解鎖副手格縮放為 `6 × (1 + unlockedSubsPerMain)`，`FieldCarriedRoster`）；其中最多 **6 隻主力**，而一場戰鬥上場池最多 **4 個「主力＋副手」組合**（隊伍前 4 格 `#1–#4`）。單打（1 vs 1）由 1 位主控角色帶 1 隻在場宙獸；取得摯友圖鑑並編入角色追隨者後解鎖雙打（2 vs 2），由 2 位角色出場、各自帶 1 隻在場宙獸且**各自獨立計算 HP**（等於該角色目前所帶在場宙獸的 MaxHP＋該角色裝備 HP 加成，詳見 [combat.md#角色追隨者與雙打](combat.md#角色追隨者與雙打)）。
- 每隻主力可帶最多 **4 隻副手**，副手於安全區域從宙獸盒子挑選（野外則僅限身上攜帶宙獸），不佔 6 隻主力名額（Q-C5 定案）。4 個副手欄位隨主線進度依序解鎖：**進入母星（1 格）／解鎖矮行星（2 格）／解鎖行星（3 格）／解鎖超巨星（4 格）**（新手任務期間未進入母星前為 0 格；`StarSelectRules.UnlockedPartnerSlots`）。
- **非戰鬥時 0 HP 宙獸可更換至副手**：於非戰鬥期間（含野外與安全區），0 HP（昏厥）的主力可移入其他主力的副手位置（或留在後備格），並保留 0 HP 狀態直到治療；副手技能／詞綴加成仍依副手規則提供，經驗結算則依 [level-progression.md#獎勵量](level-progression.md#獎勵量) 不領取死亡份額。重新排列、移作副手或移出隊伍時，出戰池（`#1–#4`）必須保留至少 1 隻尚有 HP 的主力（若原本存在存活出戰主力）。
- **野外組隊／配裝邊界**：於野外時只能以目前身上攜帶的宙獸（`FieldCarriedRoster`，最多 `6 × 5`）進行手動調整、隨機組隊或套用預設；存取宙獸盒子內其他宙獸須回到有人聚落安全區域。
- 副手提供給主力的內容由它的**收服道具類別**決定（符籙卡片→主動技／琉璃珠→被動技／魔術方塊→第 1 隻解鎖超載、第 2 隻起提供元素／抗性加成，見 [crafting.md#魔術方塊副手](crafting.md#魔術方塊副手)），每隻副手只提供一項；裝備全為玩家專屬，副手不穿戴亦不轉移裝備加成。場外生活能力（`field_utility`）不限制副手器皿：主力與任意器皿副手（符籙卡片／琉璃珠／魔術方塊）皆可對隊伍生效各自的 `field_utility`，器皿限制僅適用於戰鬥功能（詳見 [field-utilities.md](field-utilities.md)）。規則細節見 `lobby-meta.md#收服道具`。
- **只有關係表有連線**的兩隻宙獸才能成為主/副搭配。
- 同一隻宙獸不能同時是主力與副手，也不能同時當兩隻主力的副手；副手現在可取得經驗與升級，經驗以所屬主力的 1/2 為基準，分配細節見 [level-progression.md#經驗分配](level-progression.md#經驗分配)（取代 Q-C10 的不成長規則）。
- **副手階段 ≤ 主力階段**（三種收服道具皆適用，P5-08 N3 方案 c）：傷害只看主動技威力 × 專精 × 抗性，不擋的話幼年主力可直接借成年 95–120 威力招。等級提升不會自動切換型態；副手或主力進化前，UI 須預警是否導致超階或失去關係連線（`PartnerLoadout.PreviewEvolutionImpact`），進化後亦須重新檢查階段與關係限制。
- **已移除先天元素抗性硬限制（GD-04）**：不再限制副手 10 維先天元素攻擊必須 `< 主力抗性 × 2`，讓玩家可自由以關係表與階段規則組建副手。
- 符籙卡片副手提供的主動技＝副手物種的 `signature_move`（資料中唯一的主動技欄位）。關係邊以型態 id 為準，進化後原搭配可能失效：系統列出失效配對，不自動移除，由玩家在大廳處理。規則層：`Features/Creatures`（`PartnerLoadout`、`Provision`）、`Features/Save`（`FieldCarriedRoster`、`FieldLoadoutRules`）。

## 進化（Q-C3 定案；新增等級條件見〈等級與成長〉）
- 幼年 → 少年 → 成年，每段需要：**等級達該物種門檻** ＋ **屬性素材**。
- 素材由星球掉落，屬性對應星球類型的屬性偏好（見 `planet-world.md`），所以玩家要去不同類型的星球才能讓不同宙獸進化。
- 掉落規則（Q-C32，方案 B）：**擊倒野生**時判定，每個 spawn 一次、角色不疊加——普通 tier1 10%、精英 tier2 60%、BOSS tier3 100%，成功各給 1 個；屬性依該星球主／副屬性比例加權抽出（見 [planet-world.md#星球屬性](planet-world.md#星球屬性)）。另一個來源是**破壞場景物件**：tier1 素材與 tier3 珠寶，屬性依物件的物質（見 [destructibles.md#破壞與掉落](destructibles.md)）；節奏模型需把這個來源算進去重估。收服、任務不給素材。素材為整份大廳存檔共用的庫存，與經驗、收服一樣在 run 結束（勝、敗、放棄）時帶回；可提早囤積高 tier。數值在 `Data/balance.json#materials`，提案與節奏模型見 `Data/_incoming/p2-05-material-proposal/proposal.md`。
- 庫存上限（Q-C34）：每種素材上限 int.MaxValue。結算時若任一種會超過上限，**整場獎勵（經驗、收服、素材）都不入帳**，不截斷、不丟棄超量；結算頁停留並指出哪種素材已滿，可重試。正常流程不可達。實作：`LobbySave.WouldOverflow`、`Bootstrap/Demo/LobbyTransactions.Settle`。
- 所需素材屬性＝該宙獸的專精屬性，`tier` 隨階段提高；**只在大廳執行**（Q-C9）。
- 進化保留等級與經驗，不消耗經驗；素材在成功時才扣除，任一不足時一次列出所有缺少項（等級差額、每種素材的持有/需求），不扣任何東西。高階素材不能代替低階。規則層：`Features/Creatures`（`EvolutionRules`、`MaterialDrops`）。

## 超載
- 第四型態，**只在戰鬥中短暫進化**，結束後回到原階段；不在 `evolves_to` 鏈上，以 `overload_of` 指向來源階段。
- 主力需要至少一隻以**魔術方塊**收服的副手，才能解鎖**自己的**超載型態。
- **僅成年**（暫定）可超載，由**玩家指令**（暫定）觸發，**持續至戰鬥結束**、每場戰鬥一次（暫定）（Q-C12 定案）。

## 體型級距
| 級距 | 身高/身長 | 典型階段 | 用途 |
|---|---|---|---|
| XS | < 0.3 m | 幼年（手掌／昆蟲級） | 角色托在掌心輕撫（`chr_pet_xs`）；面數 3–5k、貼圖 512² |
| S | 0.3–0.6 m | 幼年 | 撫摸動作配對（角色蹲下）、模型面數預算 |
| M | 0.6–1.4 m | 少年 | 角色彎腰撫摸 |
| L | 1.4–2.5 m | 成年 | 角色抬手撫摸 |
| XL | > 2.5 m | 成年大型 / 超載 | 角色抬手撫摸前肢或頭部降低的宙獸 |

美術規格（面數、骨架、動作清單）見 `art-asset-pipeline.md`。
上表界線是唯一來源（P5-08 A9）；forge `catalog.js` 的 `SIZE_CLASSES` 身長範圍跟隨本表（catalog@2.2.0），改界線時兩邊同步。
御三家月／星線的少年固定為 M、1.4 m，成年固定為 L、2.5 m（Q-C24 方案 1）；forge `gen_designed.py` 的 `adult_dims` 與 `stage_dims` 採相同尺寸。

`size_class` 必填，JSON 使用大寫 XS／S／M／L／XL（XS：上限 0.3 m、面數與撫摸動作取自 forge `catalog.js`）；御三家三線三階段（幼／少／成）分別為 S／M／L、超載 XL（日線狐狸・月線黃金蟒・星線雷象一致）。體型由內容指定，不由階段自動推算；超載欄位留給 P2-05（Q-C12 已定案）。

## 關係表（`Data/relations/edges.json`）
無向圖：`{a, b, kind, note}`；`kind` 為封閉 enum：`evolution_family` 同進化線、`myth_kin` 神話同源、`rival_symbiosis` 天敵共生、`tool_kin` 同工具系、`mentor` 師徒；新增種類需改 `relation.schema.json`。用途：副手資格、圖鑑關係網、劇情台詞。
`note` 是**開發考據備註**（P5-08 N1）：不顯示給玩家，可寫原型真名、地球族名／地名與設計術語；理由必須與兩端宙獸的現行設定相符，引用未採用的母題要明講。玩家端關係描述與劇情台詞另寫在文案檔，不從 `note` 生成。

## 御三家「日月星」（Q-C6 定案；2026-12-03 Drive 重構遷移）
| 代號 | 專精（成年副軸） | 形體 `body_plan` | 武器持有模式 | 特長 | 戰鬥定位 |
|---|---|---|---|---|---|
| 日 `starter_sun_line` | 光（木） | `beast`（九尾耳廓狐） | `one_hand_shield`（單手＋盾） | 幼／少：中距扇形金麥狐火＋炫盲（`light_wheatfield_foxfire`）；成／超載：周身九尾天陽玫瑰爆發（`light_nine_rose_helios`） | 後排輸出、控距；成年轉爆發 |
| 月 `starter_moon_line` | 影（水） | `serpent`（黃金銜尾蟒） | `dual_wield`（雙持單手） | 幼／少：直線突進噬咬並削弱影抗（`shadow_boa_devour`）；成／超載：周身永夜銜尾月蝕坍縮＋蝕影（`shadow_ouroboros_eclipse`） | 刺客、貼身纏鬥（P5-08 A6：戰鬥無潛行／自動後撤機制） |
| 星 `starter_star_line` | 雷（土） | `beast`（四牙雷雲白象） | `two_handed`（雙手武器） | 幼／少：指定區域 B-612 雷隕星墜＋感電（`thunder_b612_starfall`）；成／超載：周身四牙雷象星舟怒雷暴（`thunder_airavata_astral_storm`） | 遠距落雷控場；成年近身雷暴 |

三隻各有完整四型態（幼／少／成／超載），`S / M / L / XL`；概念由 Drive `cosmos_chimera_forge` 產出定案，遊戲端 `p2-08b-starters-v2-redesign` 批次載入。
舊御三家（鏡環天鷺 `sun_mirror_chick`～`sun_array_skyheron`、夜痕霜狼 `moon_night_pup`～`moon_longnight_wolf`、星蹄天驥 `star_blaze_foal`～`star_skyhoof_steed`）降轉為一般單屬性線（`line_light_mirraheron`／`line_ice_frostwolf`／`line_wind_skyhoof`），保留原有物種 ID 以維持存檔相容。

## 英文命名

- **新御三家（2026-12-03 定案）**：日線 `Solpip → Trisol → Hexarose → Solakitsune`；月線 `Umbraboa → Lunaveil → Ouroshade → Noctoboros`；星線 `Hatcalf → Volttusk → Tetracloud → Astrodra`。火系補位紅熊貓 `line_fire_runepanda`：`Emberkit → Blazepanda → Pyropanda → Solapanda`（取代退役之 `line_fire_runefox`）。
- （P5-08 A3／A4、Q-C25）水線成年 `water_catamaran_serpent` 英文名採 `Brinamar`，冰線成年 `ice_tundra_dreadnought` 採 `Rimbragard`，星蹄線（原星線，現 `line_wind_skyhoof`）少年 `star_storm_colt` 採 `Voltrmane`（`Voltfoal → Voltrmane → Voltrazent`），鏡環天鷺線（現 `line_light_mirraheron`）採 `Mirrill → Mirravel → Mirravault`，夜痕霜狼線（現 `line_ice_frostwolf`）採 `Nivetch → Niverren → Nivervast`；其餘名稱與 ID 沿用，允許不同 ID 共用 `_strider` 字尾。

## 各種表（遊戲內 UI，P4）
圖鑑、主動技表、被動技表、宙獸關係表 — 全部由 `Data/` 生成，不另外維護內容。宙獸、主動技、被動技是**各自獨立的圖鑑**：主動技/被動技不屬於任何宙獸，多隻宙獸可引用同一個 `signature_move` / `trait` ID。
