# 十元素、天氣與地形環境交互作用設計（Elemental & Environmental Interactions）

本文件統一規範十大屬性（`Metal`／`Wood`／`Water`／`Fire`／`Earth`／`Ice`／`Wind`／`Thunder`／`Light`／`Shadow`）、天氣系統（基礎 8 維＋10 地形異象＋時段＋風場渦流）、地形／可破壞場景物件與乘風滑翔之間的確定性化學引擎及表現動畫規則。

> 細項異常數值見 [status-ailments.md](status-ailments.md)，天氣向量與異象生成見 [weather.md](weather.md)，可破壞物件材質見 [destructibles.md](destructibles.md)。

## 1. 十元素 × 地形／環境／物件化學矩陣

| 元素 | 對可破壞物件／材質 | 對地形／水面／空氣場 | 連鎖／複合反應 |
|---|---|---|---|
| **金** `metal` | 對易碎／凍結物件觸發 `Shattered`（×2.0 傷） | 自身為高導電流體節點 | 擊碎凍結目標造成粉碎爆裂與失衡；金屬物件與金屬宙獸在 `SaltSpray` 受鏽蝕（受傷 +10%） |
| **木** `wood` | 潮濕物件觸發 `Overgrown`（植物／木質附生催發） | 接觸海面、水窪（`WaterPuddle`）或 `Rain` 時產生過生長湧動 | 對水窪／海中／`Soaked`／雨中目標命中追加 `+35` `Toxin` 累積並釋放木屬孢子爆裂 |
| **水** `water` | 熄滅燃燒中物件（`Extinguished`）；濕潤非冰物件 `8 s`（`Wetted`） | 陸地著彈點生成半徑 `2.5 m`、壽命 `15 s` 之 `WaterPuddle` | 滅火同時生成 `3 m` `SteamCloud`；水窪與水面可被冰凍結、被雷傳導、被火蒸發；僅水窪可被土轉成泥地 |
| **火** `fire` | 點燃可燃物（`Ignited`）；煤油觸發 `4 m` 爆燃（`Blasted`）；融化冰塊（`Melted`） | 融化重疊 `IceBridge`、蒸發重疊 `WaterPuddle`（皆產生 `SteamCloud`） | 草原型火焰產生 `4 m` 上升熱氣流（熄滅後殘留 `2 s`）；`SporeHaze` 中引發 `3 m` 孢子引燃爆炸 |
| **土** `earth` | 潮濕物件裹泥，燃燒物件掩埋（見 [物質反應](destructibles.md#物質反應)） | 命中水窪將整灘轉為泥地，沿用原半徑與剩餘壽命；地面移速沿用泥火山倍率（×0.75） | 對一般目標累積重壓，對紊流目標觸發重墜；不解除凍結 |
| **冰** `ice` | 凍結非冰非玻璃物件 `5 s`（`Froze`）；濕潤物件凍結時間 ×1.5 | 命中海面或 `WaterPuddle` 生成半徑 `2.5 m`、壽命 `20 s` 之可步行 `IceBridge` | `Soaked` 目標受 `Frostbite` 累積 ×1.5（急凍）；泥地受冰化為堅硬凍土，解除減速，持續時間沿用冰橋；凍結目標怕金粉碎與火融爆 |
| **風** `wind` | 衝量加倍（`Gust`，×2.0 擊飛輕物件） | 吹散 `SteamCloud`；下風 `6 m` 推送 `+600`‰ 熱量助燃並生成 `4 s` 風力上升氣流 | 將 `Burn`/`Toxin`/`Soaked`/`Frostbite`/`Shock` 向下風 `6 m` 擴散 50% 累積值；增強滑翔乘風 |
| **雷** `thunder` | 導電或濕潤物件觸發 `Conducted`（×1.5 傷） | 以確定性 BFS（半徑 `6 m`，雷暴／離子風暴 `+2 m`；最多 `4` 跳，每跳 `-20%`）傳導 | 經金屬、電線、晶片、燈泡、濕潤物件、海面、`WaterPuddle`、`Soaked` 單位跳電並附加 `45` `Shock` |
| **光** `light` | 命中 `crystal`／`glass`／`ice` 觸發 `Refracted`（稜鏡折射） | 折射次級光束至 `8 m` 內最近敵方單位（50% 威力光傷＋`35` `Dazzle`） | 與 `Eclipse` 互觸引發 `LightShadowClash`；在 `CrystalDust` 下射程 `+15%` |
| **影** `shadow` | 命中 `bulb`／`fiber` 觸發 `ShadowDimmed`（×1.5 傷） | 擊破燈泡時於 `4 m` 內釋放暗影脈衝（`+40` `Eclipse` 累積） | 夜晚與霧／瘴氣延長 `Eclipse` 25%；與 `Dazzle` 互觸引發對沖爆發 |

## 2. 天氣 × 異常 × 異象特殊效果

1. **基礎天氣與地表累積**：
   - 站在海面或 `WaterPuddle` 中每 `1 s` 獲得 `+25` `Soaked` 累積並立即撲滅 `Burn`（生成 `SteamCloud`）。
   - 有效 `Rain` ≥ `400`‰ 時，室外單位每 `1 s` 獲得 `+12` `Soaked`、`Burn` 剩餘時間縮短 `500 ms`；施放 `Soaked` 累積 ×1.25、`Burn` 時長 ×0.75。
   - 有效 `Snow` ≥ `600`‰ 時，室外單位每 `1 s` 獲得 `+8` `Frostbite`；`Blizzard`／`DiamondDust` 下 `Frostbite` 累積 ×1.3。
   - `Heatwave`／`VolcanicAsh` 下 `Burn` 時長 ×1.25、`Frostbite` 累積 ×0.75；`Fog`／`Miasma`／夜晚延長 `Eclipse` 時長 ×1.25。
   - `SteamCloud` 內施法與受擊命中率 −15。
2. **十種地形限定異象特殊效果（全數於確定性 1 s 步長結算，不消耗戰鬥 RNG）**：
   - `RadDust`：每 `3 s` 對玩家與非金屬性宙獸造成 1% MaxHP 金屬環境傷（有效雨 > 0 時減半為 0.5%）。
   - `SporeHaze`：火屬主動技命中時在錨點產生 `3 m` 孢子引燃爆炸（8% MaxHP 火環境傷＋點燃可燃物）。
   - `SaltSpray`：金屬性宙獸受擊傷害 +10%（鏽蝕）。
   - `VolcanicAsh`：視野 `25 m`、與雨同時出現於表現層呈現泥雨（Mud Rain）。
   - `CrystalDust`：光屬主動技射程 +15%。
   - `DiamondDust`：衝刺 ×0.9、`Frostbite` 累積 ×1.3。
   - `Tornado`：外圈（0.7×外徑）產生上升氣流供滑翔；核心 `6 m` 捲入單位造成位移＋`+45` `Turbulent`，並將玩家拋起。
   - `IonStorm`：落雷序列＋`Shock` 與雷電傳導半徑擴大（`7 m`／`+2 m`）。
   - `SolarFlare`：每 `20 s` 觸發 `0.5 s` 全畫面強光，面向太陽者獲得 `1 s` `Dazzle` 致盲。
   - `Miasma`：僅影屬性宙獸享有迷霧式隱蔽；非影屬性每 `5 s` 獲得 `+35` `Toxin` 累積。

## 3. 乘風滑翔（Wind-Riding & Gliding）

- **能力來源與資格（`FieldUtilityRules.CanGlide`）**：滑翔功能由**持有飛行生活技（`FieldUtility.Fly`）的隊伍宙獸**提供（含主力與任何器皿配戴的副手，生活功能不限制器皿）；隊伍中無 `fly` 生活技時無法展開滑翔。若同時主動開啟主動飛行／浮空（`AerialActive`）時，由主動 3D 飛行覆寫接管、不與滑翔並存。
- **操作與啟動**：具備飛行生活技的宙獸在隊時，空中離地 ≥ `0.6 m` 按跳躍鍵切換由該飛行宙獸抓舉／展開雙翼滑翔或收合；身處上升氣流且長按跳躍時自動展開滑翔。觸地、翻滾、進入水域、失去飛行資格或飛行覆寫時自動收合。
- **物理表現（`SphericalMotor` 球面切平面計算）**：
  - 滑翔時重力降為 `0.28×`、最大下沉速度限制為 `1.8 m/s`；空中水平控制速度 `7.5 m/s`。
  - **乘風**：由 `WeatherService.WindAt` 取樣當地盛行風＋渦流向量，以 `0.65×` 風速疊加至空中水平目標速度（順風加速、側風飄移）。
  - **上升氣流**：處於草火上升氣流（`UpdraftZone`）或龍捲風外圈氣流時，垂直速度平滑加速爬升（上限 `7.2 m/s`）。

## 4. 動畫與視覺表現規格（`Cosmimera.Bootstrap.Demo`）

- **`GliderView`**：由隊伍中持有 `FieldUtility.Fly` 的宙獸模型／屬性色調在玩家上方展翼抓舉滑翔，含彈力出現／收合、拍翼／滑翔翼動態、轉向側傾角（±28°）、氣流爬升仰角與翼尖風軌跡拖尾（`TrailRenderer`）。
- **`ChemistryView`**：六角晶面浮冰 emergence 動畫與融化縮放、多股螺旋上升氣流粒子帶、蒸氣翻湧雲團、水窪漣漪、BFS 鋸齒電弧（`LightningBolt`）與棱鏡折射光束、反應爆裂環與太陽閃焰全屏閃白。
- **`ObjectReactionView`**：物件凍結冰殼包覆、碎裂冰晶飛散、融化蒸氣噴發、導電環繞火花、風壓切痕與暗影內爆。
- **`AilmentVfxView`**：十元素異常狀態專屬粒子／光環（灼燒火舌、感電脈衝弧、潮濕水滴、纏毒孢子、裂甲斬環、重壓重力圈、霜凍寒霧、紊流風帶、炫盲光冕、蝕影暗環）及凍結實體半透明冰柱封鎖與碎裂特效。
- **`LocalWeatherView` & `CombatFeedback`**：補齊十異象專屬微粒與泥雨著色，並以中文浮動字樣與程序化音效（碎裂、電擊、蒸氣）即時回饋異常觸發與元素反應。
