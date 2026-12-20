# Cosmos Chimera — Steam 商店頁三語文案與發佈規格（P7-04 / SM-15）

- **任務代號**：`SM-15`（對應規格 `P7-04`）
- **基準 Commit**：`1f9a3a11`
- **結構化資料來源（SSOT）**：`tools/steam/store_copy.json`
- **Steam Auto-Cloud 規格**：`tools/steam/steam_autocloud.json`（Windows `WinAppDataLocalLow/Cosmimera/Cosmimera` 與 Linux/SteamOS Proton `LinuxXdgConfigHome/unity3d/Cosmimera/Cosmimera`，3 存檔槽位，排除 `.tmp` / `.bak1..3` / `.corrupt`）
- **支援語系**：繁體中文（`zh-TW`）、English（`en`）、日本語（`ja`）— 介面與字幕全三語支援
- **支援平台**：Windows 64-bit（Steam）、Steam Deck（透過 SteamOS Proton 執行 Windows 建置，目標 Steam Deck Verified）

---

## 1. 繁體中文（zh-TW）

### 商店標題
**宙獸紀 · COSMIMERA（Cosmos Chimera）**

### 短述（Short Description，上限 300 字元）
從搖籃星啟程，在無縫球面星球與母星世界攜手宙獸即時動作戰鬥、野外收服！結合十元素天候地形化學、符卡／琉璃珠／魔方器皿構築、雙角色 2vs2 追隨者協戰與四階超載進化；單機完整暢玩，亦支援 1–4 人合作與競技場對戰，針對 Steam Deck 800p 最佳化。

### 長述（About This Game）
從母星球的天然衛星「搖籃星」啟程，在無縫球面小星球與廣闊母星之間攜手宙獸夥伴探索、即時動作戰鬥、野外收服，透過星隙結晶踏進一場一星的奇幻星海。

**【一顆可以繞一圈的程序化球面星球】**
每顆星球皆為半徑 320 至 1,280 公尺的無縫球面世界，走到地平線盡頭將回到原點。每次透過星隙結晶出發，皆依星種與種子隨機生成海岸線、山脈、河系、十屬性進階地形地城與聚落紋理，結合日夜循環、體積光束與日系賽璐璐光影，帶來「一場一星」的高重玩探索節奏。

**【宙獸是並肩作戰的戰友】**
在即時動作戰鬥中直接操控主控宙獸走位、翻滾、舉盾完美格擋與施放 5 招式盤技能。水、冰、火、土、雷、金、木、風、光、影十種元素會與天氣及地形產生即時化學交互——水窪導電、急凍造橋、草火熱氣流皆能扭轉戰局。累積超載量表觸發 Plus Move 與四階段超載型態，或投擲符籙卡片（借主動技）、琉璃珠（借被動特性）與魔術方塊（超載與抗性增幅）三類收服器皿，決定每位夥伴的副手職能。

**【低干擾融合 HUD × 和紙書卷手冊】**
採暗墨古銅金低干擾 HUD 保留逾 70% 星球視野，搭配角色旁弧形計量環、球面雷達小地圖與「宙獸軌 ⇄ 器皿與工具軌」雙軌快選槽，並內建簡潔 HUD（Pro HUD）開關。冒險手冊與宙獸盒子以暖和紙書卷呈現，支援 7 吋 Steam Deck 800p 高可讀字級（HUD ≥ 13–14px、對話 16px）與完整手把導覽。

**【十屬性生活技能、雙打追隨者與三層圖鑑】**
在搖籃星完成好友與宿敵的新手試煉後降落母星球 1 號小鎮，逐步解鎖十屬性生活技能（垂釣、急凍保鮮、生火烹飪、電弧熔煉、鍛造無屬性通用武器、紡織裁縫無屬性防具與「候鳥歸途」跨天體傳送）、家園沙盒建造與角色／宙獸／技能三層分階圖鑑。完成好友返鄉終戰取得摯友圖鑑後，即解鎖 2 vs 2 雙打獨立血條協戰與常駐角色追隨者系統。

**【單機完整暢玩 × 1–4 人多人模式】**
所有主線、試煉主與圖鑑內容皆可單人完整離線體驗；亦支援區域網路（LAN）與玩家自建專用伺服器（Dedicated Server）最多 4 人同星合作探險（戰利品與收服各自獨立），以及競技場 1 vs 1 單打與 2 vs 2 雙打對戰。支援 Steam Auto-Cloud 3 槽位雲端存檔，並以 Steam Deck 800p 30–40 fps 為穩定效能下限。

### 核心特色條列
- **無縫球面星球探索**：從搖籃星到母星與星隙微星，半徑 320–1,280 m 真球面程序生成世界，每場海岸、河系與地城皆異。
- **十元素 × 天氣 × 地形即時化學**：水窪導電、急凍造橋、草火熱氣流，將環境化為即時動作戰術武器。
- **即時動作戰鬥 × 2vs2 追隨者協戰**：親手操縱翻滾、150 ms 完美格擋、5 招式盤與 Plus Move，解鎖摯友圖鑑開啟雙角色獨立 HP條雙打。
- **三類收服器皿決定隊伍構築**：符籙卡片借招、琉璃珠借被動、魔術方塊解鎖超載與屬性增幅，四階段進化含獨立蛋殼孵化。
- **低干擾融合 HUD × 和紙書卷選單**：球面雷達小地圖、宙獸⇄器皿雙軌快選槽、簡潔 HUD 開關與暖和紙冒險手冊。
- **十屬性生活技能與三層圖鑑**：垂釣、急凍、料理、熔煉鍛造無屬性武裝、紡織裁縫、「候鳥歸途」跨星傳送與角色／宙獸／技能分階圖鑑。
- **單機完整 × 1–4 人多人 × Steam Deck 800p**：LAN／自建專用伺服器合作與競技場對戰、3 槽雲端存檔與 7 吋高可讀 UI。

---

## 2. English（en）

### Store Title
**Cosmos Chimera (COSMIMERA)**

### Short Description (Max 300 Characters)
Embark from Cradle Planet across seamless spherical worlds—battle in real-time with Cosmimera partners and capture wild species! Master 10-element weather chemistry, vessel builds, 2v2 companion followers, and 4-stage Overload evolutions—solo or 1–4P co-op & PvP, tuned for Steam Deck 800p.

### About This Game
Begin on Cradle Planet, the Mother Planet's natural moon, and venture across seamless spherical worlds—exploring, fighting in real-time alongside your Cosmimera squad, capturing wild species, and stepping through Star Rifts into a new planet every expedition.

**[Seamless Spherical Planets You Can Walk Around]**
Every world is a true spherical globe (radius 320–1,280 m) where walking past the horizon brings you full circle. Each Star Rift expedition procedurally generates coastlines, mountain ranges, river networks, ten elemental advanced-terrain dungeons, and settlements under dynamic day-night skies, volumetric god rays, and crisp Japanese cel-shading.

**[Cosmimera Are Comrades, Not Tools]**
Take direct control of your lead Cosmimera in real-time action combat—reposition, dodge-roll, time 150 ms Perfect Blocks, and unleash your 5-move combat wheel. Ten elements (Water, Ice, Fire, Earth, Thunder, Metal, Wood, Wind, Light, and Shadow) react live with weather and terrain: electrify puddles, freeze walkable ice bridges, and ride wildfire updrafts. Build Overload gauges for Plus Moves and 4-stage Overload forms, and choose among three Capture Vessels—Talisman Cards (active moves), Glass Beads (passive traits), and Magic Cubes (Overload & elemental boosts)—to define every partner's role.

**[Low-Noise Hybrid HUD & Washi Scroll Handbook]**
A translucent dark-ink and antique-bronze HUD keeps over 70% of the planetary horizon clear, pairing contextual radial gauges, a spherical radar minimap, a dual-track Cosmimera/Vessel quick-select bar, and an optional Pro HUD mode. The Adventure Handbook and Creature Box use warm Washi Scroll tabs engineered for full gamepad focus and 7-inch Steam Deck 800p readability.

**[10 Elemental Field Utilities, 2v2 Followers & Three-Tier Codex]**
Clear the Cradle Planet Friend & Rival tutorial to land at Mother Planet Settlement #1, then unlock ten elemental field utilities—fishing, freeze-prep, campfire cooking, arc smelting, non-elemental weapon forging, weaving, tailoring, and 'Migratory Return' cross-planet fast travel—plus homestead sandbox building and a three-tier Character, Cosmimera, and Skill Codex. Completing your Friend's homecoming duel unlocks permanent 2v2 tag battles with dual independent HP bars and recruitable character followers.

**[Solo-Complete + 1–4 Player LAN & Dedicated Server Multiplayer]**
Experience the full campaign offline in single-player, or team up with 2–4 players over LAN or self-hosted Dedicated Servers for shared-planet co-op (with per-player capture and loot instancing) and 1v1 / 2v2 Arena PvP. Includes 3-slot Steam Auto-Cloud saves and a verified Steam Deck 800p 30–40 fps performance baseline.

### Key Features
- **Seamless Spherical Planets**: Journey from Cradle Planet to Mother Planet and Star Rift globes (320–1,280 m radius) with procedural coastlines, rivers, and dungeons.
- **10-Element × Weather × Terrain Chemistry**: Electrify puddles, freeze walkable ice bridges, and ride wildfire updrafts mid-battle.
- **Real-Time Action & 2v2 Companion Followers**: Direct dodge-rolls, 150 ms Perfect Blocks, 5-skill wheels, Plus Moves, and dual-HP 2v2 tag battles via the Friend Codex.
- **Vessel-Driven Loadouts & 4-Stage Evolution**: Talisman Cards lend skills, Glass Beads lend passives, and Magic Cubes unlock Overload across 4 visual stages.
- **Low-Noise Hybrid HUD & Washi Scroll Menus**: Spherical radar minimap, dual-track Cosmimera/Vessel quick bar, Pro HUD toggle, and warm Washi Scroll Handbook.
- **10 Elemental Field Utilities & Three-Tier Codex**: Fish, freeze-prep, cook, smelt & forge non-elemental gear, weave, tailor, warp across worlds, and complete the 3-tier Codex.
- **Solo-Complete + 1–4P Multiplayer + Steam Deck 800p**: LAN / Dedicated Server co-op & arena PvP, 3-slot Steam Auto-Cloud, and 7-inch legible gamepad UI.

---

## 3. 日本語（ja）

### ストアタイトル
**コスモス・キメラ · COSMIMERA（Cosmos Chimera）**

### 短い説明（Short Description・300 文字以内）
ゆりかご星から旅立ち、シームレスな球面惑星と母惑星で宙獣とリアルタイム戦闘・野外捕獲を満喫！10属性×天候地形化学、3種の器皿ビルド、2vs2追従者共闘、4段階の過負荷進化を搭載。ソロ完結に加え1〜4人協力・対戦、Steam Deck 800p基準対応。

### このゲームについて（About This Game）
母惑星の天然衛星「ゆりかご星」から旅立ち、シームレスな球面小惑星と母惑星を駆け巡るアクションRPG。宙獣（ちゅうじゅう）の仲間と共に探索・リアルタイム戦闘・野外捕獲を繰り広げ、星隙結晶から毎回異なる星海へ踏み出そう。

**【ぐるりと一周できる自動生成の球面惑星】**
半径 320〜1,280 m の球体フィールドは地平線の彼方まで切れ目なく繋がり、歩き続ければ出発点へ戻ってきます。星隙結晶から挑むたびに海岸線・山脈・河川・10属性の上級地形ダンジョン・集落が自動生成され、昼夜サイクルとボリューム光、日本風セルシェーディングで「1プレイ1惑星」の冒険を描きます。

**【宙獣は道具ではなく、共に戦う相棒】**
リアルタイムアクションバトルでは主力宙獣を直接操作し、回避ロール、150msジャストガード、5技パレットを駆使して戦います。水・氷・火・土・雷・金・木・風・光・影の10属性が天候や地形とリアルタイムに化学反応——水たまり感電、氷橋生成、草火の上昇気流を戦術に組み込めます。過負荷ゲージで Plus Move や第4段階の過負荷進化を解き放ち、符籙カード（技継承）・琉璃珠（パッシブ継承）・魔術方塊（過負荷＆耐性強化）の3種器皿で副手ビルドを構築しましょう。

**【低ノイズ融合HUD × 和紙書巻の冒険手帳】**
視界の70%以上を保つ暗墨＆古銅金の低干渉HUDに、キャラ横の弧形ゲージ、球面ミニマップ、「宙獣枠⇄器皿・ツール枠」2レーンクイックバー、簡潔HUD（Pro HUD）切替を統合。暖色和紙の冒険手帳と宙獣ボックスは、フルコントローラー操作と7インチ Steam Deck 800p 視認性を両立します。

**【10属性の生活スキル・2vs2追従者・三層図鑑】**
ゆりかご星での親友・宿敵との初心者試練を経て母惑星1番町へ降下。釣り・急凍保鮮・料理・電弧精錬・無属性武器鍛造・紡織裁縫・惑星間転送「渡り鳥の帰途」の10属性生活スキルやホームステッド建築、キャラクター／宙獣／技の三層図鑑を解放します。親友の帰郷決戦を制して親友図鑑を完成させると、独立HPバーによる2vs2タッグ戦と常駐キャラクター追従者システムが開放されます。

**【ソロ完全完結 × 1〜4人 LAN／専用サーバーマルチプレイ】**
全ストーリーと図鑑要素はオフラインのソロプレイで完結。さらに LAN や自前ホストの Dedicated Server による最大4人の協力探索（捕獲・ドロップ個別分配）および 1vs1／2vs2 アリーナ対戦に対応。3スロットの Steam Auto-Cloud と Steam Deck 800p（30〜40 fps）基準を標準搭載しています。

### 主な特徴
- **シームレス球面惑星探索**：ゆりかご星から母惑星・星隙小惑星まで、半径 320〜1,280 m の自動生成球体ワールドを自在に冒険。
- **10属性×天候×地形のリアルタイム化学**：水たまり感電、氷橋生成、草火の上昇気流など環境そのものを戦術に活用。
- **リアルタイムアクション＆2vs2追従者共闘**：回避ロール・150msジャストガード・5技パレット・Plus Move に加え、親友図鑑で独立HPの2vs2タッグ戦を解放。
- **3種の捕獲器皿と4段階進化**：符籙カードで技、琉璃珠でパッシブ、魔術方塊で過負荷を解放し、固有孵化演出と4形態進化を収録。
- **低干渉融合HUD＆和紙書巻メニュー**：球面ミニマップ、宙獣⇄器皿2レーンクイックバー、Pro HUD切替、和紙の冒険手帳を搭載。
- **10属性生活スキル＆三層図鑑**：釣り・急凍・料理・無属性武具クラフト・惑星間転送「渡り鳥の帰途」とキャラクター／宙獣／技の段階解放図鑑。
- **ソロ完結×1〜4人マルチ×Steam Deck 800p**：LAN／専用サーバー協力＆競技場対戦、3スロットクラウド同期、7インチ高視認UI対応。

---

## 4. Steam 標籤與分類規格（Tags & Store Categories）

### 類型（Genres）
| Tag ID | 繁體中文 | English | 日本語 |
|---|---|---|---|
| `action` | 動作 | Action | アクション |
| `adventure` | 冒險 | Adventure | アドベンチャー |
| `rpg` | 角色扮演 | RPG | RPG |
| `indie` | 獨立 | Indie | インディー |

### 核心推薦標籤（Primary Top 5 Tags）
| Tag ID | 繁體中文 | English | 日本語 |
|---|---|---|---|
| `creature_collector` | 生物收集 | Creature Collector | クリーチャーコレクター |
| `action_rpg` | 動作角色扮演 | Action RPG | アクションRPG |
| `exploration` | 探索 | Exploration | 探索 |
| `procedural_generation` | 程序化生成 | Procedural Generation | 自動生成 |
| `online_coop` | 線上合作 | Online Co-Op | オンライン協力プレイ |

### 延伸標籤（Secondary Tags）
`Stylized`（風格化）、`Anime`（日本動畫）、`Third Person`（第三人稱）、`Crafting`（工藝製作）、`PvP`（玩家對戰）、`Roguelite`（輕度 Rogue）、`Controller`（支援控制器）、`Sci-fi`（科幻奇幻）、`Singleplayer`（單人）、`LAN Co-Op`（區域網路合作）。

### Steam 商店功能分類（Store Categories）
- Single-player（單人）
- Online Co-op（線上合作）
- LAN Co-op（區域網路合作）
- Online PvP（線上玩家對戰）
- LAN PvP（區域網路玩家對戰）
- Full controller support（完整控制器支援）
- Steam Cloud（3 存檔槽位自動雲端同步）
- Family Sharing（家庭共享）

---

## 5. 系統需求（含 Steam Deck 800p 效能基準）

| 項目 | 最低配備（Minimum） | 建議配備（Recommended） | Steam Deck 效能基準（800p） |
|---|---|---|---|
| **作業系統** | Windows 10 64-bit (22H2+) | Windows 11 64-bit | SteamOS（Proton 執行 Windows 建置） |
| **處理器** | Intel Core i5-8400 / AMD Ryzen 5 2600 | Intel Core i5-12400 / AMD Ryzen 5 5600 | Steam Deck Custom AMD APU |
| **記憶體** | 8 GB RAM | 16 GB RAM | 16 GB Unified LPDDR5 |
| **顯示卡** | NVIDIA GTX 1060 (6 GB) / AMD RX 580 (8 GB) | NVIDIA RTX 2060 Super / AMD RX 6600 XT | Steam Deck Integrated RDNA 2 GPU |
| **DirectX** | Version 11 | Version 11 | DirectX 11 via DXVK / Proton |
| **儲存空間** | 8 GB 可用空間（建議 SSD） | 8 GB 可用空間（NVMe SSD） | 8 GB 可用空間 |
| **網路** | 寬頻網路或區域網路（僅多人模式需要） | 寬頻網路或區域網路（2–4 人合作／專用伺服器） | 離線完整單機；支援 LAN／Wi-Fi 多人 |
| **目標效能** | 1080p 低～中畫質 30–60 fps | 1080p／1440p 高畫質 60 fps（MSAA 4x） | **原生 1280×800（800p）穩定 30–40 fps**（Deck 預設檔：FXAA、1/4 解析度 12 步 60 m 體積光束、7 吋螢幕 HUD ≥ 13–14 px、完整手把操作） |

### 內容分級與說明
- **zh-TW**：包含輕度奇幻風格的即時動作戰鬥，無寫實血腥或賭博機制。
- **en**：Contains mild fantasy real-time action combat with no realistic gore or gambling mechanics.
- **ja**：軽度なファンタジー風のリアルタイムアクション戦闘を含みます。写実的な暴力表現や賭博要素はありません。
