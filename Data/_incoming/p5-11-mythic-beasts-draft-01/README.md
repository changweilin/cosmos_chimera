# P5-11 風林火山雷陰六神獸初稿 01 (p5-11-mythic-beasts-draft-01)

依 `docs/design/creatures.md#綜合值預算與三池交換`、`docs/design/lobby-meta.md#收服與蛋` 與 `Data/schemas/creature.schema.json` 產出之六神獸（`mythic: true`）完整四型態演化線、獨有 `★★★` 主動／被動技、神獸蛋與圖鑑資料。

## 1. 六神獸規格總覽

| 神獸 | `line_id` | 屬性 | 主原型 (`body_plan`) | 戰鬥定位 (`ai_style`) | 成年六圍 (600) | 超載六圍 (720) | 元素攻擊 (330) | 弱點抗性 (45) | ★★★ 主動 / 被動 |
|---|---|---|---|---|---|---|---|---|---|
| 風 | `line_mythic_wind_pterosaur` | `wind` | 巨冠風神翼龍 (`avian`) | 極速繞背 (`flank`) | 75/165/60/145/75/80 | 90/198/72/174/90/96 | `wind 125, thunder 110, ice 55, light 40` | `ice` | `wind_sovereign_gale_rend` / `trait_thunder_swift_squall` |
| 林 | `line_mythic_wood_sauropod` | `wood` | 古林長頸腕龍 (`saurian`) | 領域續航 (`keep_distance`) | 135/85/105/65/115/95 | 162/102/126/78/138/114 | `wood 125, water 110, earth 55, light 40` | `fire` | `wood_sovereign_canopy_domain` / `trait_water_verdant_tide` |
| 火 | `line_mythic_fire_tyrannosaur` | `fire` | 赤炎霸王龍 (`saurian`) | 爆發破陣 (`charge`) | 105/110/85/165/65/70 | 126/132/102/198/78/84 | `fire 125, earth 110, metal 55, thunder 40` | `water` | `fire_sovereign_caldera_rend` / `trait_earth_molten_rampage` |
| 山 | `line_mythic_earth_triceratops` | `earth` | 磐岩三角龍 (`saurian`) | 定點反擊 (`hold`) | 150/45/100/55/125/125 | 180/54/120/66/150/150 | `earth 125, metal 110, fire 55, wood 40` | `wood` | `earth_sovereign_tectonic_bastion` / `trait_metal_immovable_peak` |
| 雷 | `line_mythic_thunder_garuda` | `thunder`/`light` | 大鵬金翅鳥 (`avian`) | 極陽迅襲 (`charge`) | 90/130/75/145/70/90 | 108/156/90/174/84/108 | `thunder 125, light 125, wind 80` | `shadow` | `thunder_sovereign_garuda_dive` / `trait_light_zenith_thunder` |
| 陰 | `line_mythic_water_kunpeng` | `water`/`shadow` | 玄潮鯤鵬 (`fish`) | 極陰詭制 (`keep_distance`) | 130/90/145/75/90/70 | 156/108/174/90/108/84 | `water 125, shadow 125, ice 80` | `light` | `water_sovereign_abyssal_maelstrom` / `trait_shadow_unfathomable_abyss` |

## 2. 劇情遭遇與收服後流程
- 劇情遭遇：地圖顯示成年（`adult`）→ 開戰切換為超載（`overload`）→ 擊倒原地褪形為神獸蛋（BOSS 蛋規格），投擲任一收服器皿 100% 收納並銘刻 `vessel`。
- 收服孵化：起點為 LV1 幼年（`juvenile`），進化（幼→少→成）與戰鬥超載流程完全同一般宙獸。
