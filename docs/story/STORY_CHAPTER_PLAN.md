# Cosmos Chimera — 故事章節分類與劇本開發總計畫（L0 漸進式揭露入口）

- **建立日期**：2026-12-15  
- **專案根目錄**：[cosmos\_chimera\_forge/](https://drive.google.com/drive/folders/1AQR7UfEk7lL85rHHiZTK9PBOHc4GcEC0)  
- **故事章節根目錄**：[story\_chapters/](https://drive.google.com/drive/folders/1nM6ZDVHESe11wsX4dhssB7IriMy_J0ap)  
- **唯一世界觀與劇情真源（SSOT）**：[COSMOS\_CHIMERA\_WORLDVIEW\_AND\_STORY\_v2\_UNIFIED.md](https://docs.google.com/document/d/1odtX3JXBmw5fAUrwyABv-6bjvCYnB_OBiidtOz3i1lM/edit)（v3.0 Final Lock）  
- **全角色聲線與肢體總聖經（88 位角色）**：[CHARACTER\_VOICE\_BIBLE.md](https://docs.google.com/document/d/15GYPPKUTirPAP3elhbXjRlO1JE6aKHwZA2DYKM9qQzw/edit?usp=drivesdk&ouid=111480244562734483115)（含 18 位主線核心＋70 位生活技能 NPC）  
- **漸進式 ASCII 字元地圖總圖（星球 → 地區 → 聚落）**：[WORLD\_MAP\_ATLAS.md](https://docs.google.com/document/d/1NQFudTJSl6r1QD3xUqAfW5irE2lDeSW2yedcvX8SArY/edit?usp=drivesdk&ouid=111480244562734483115)（收錄雙天體軌道總圖、5 大地區圖與 10 座聚落平面圖）  
- **世界觀與全劇情高密度總時間軸**：[STORY\_WORLDVIEW\_TIMELINE.md](https://docs.google.com/document/d/1kwauwvhwm4SSeGN-2iOOHWS-k9hSNep_w14Cg1WKzV0/edit?usp=drivesdk&ouid=111480244562734483115)（五大紀元、官方口徑 vs 真實歷史、一／二週目四軌並行時序、伏筆總帳與 88 角色世代斷代）  
- **全劇本系統旗標總表與三主角差分語法契約**：**`STORY_FLAG_REGISTRY.md`**（收錄 78 份 L2 劇本之機器可讀 `flag_` 總表、16 位 AI 追隨者解鎖旗標與統一差分語法規範）  
- **敘事基調**：清澈、輕盈、帶手繪星圖質感的少年寓言視角；不以仇恨復仇驅動，而是以「被恐懼關在玻璃罩裡的安全」對照「推開門、迎向未知微風的自由」。

## 一、三層漸進式揭露作業協定（L0 → L1 → L2）

為避免單一文件過於龐大導致上下文膨脹，本劇本庫採用三層漸進式揭露架構：

1. **L0 總入口（本檔 `STORY_CHAPTER_PLAN.md`）**：僅讀取本檔確認全域命名契約、三主角變數規則、劇本格式與目標章節路由，**不要一次預載全部 12 章內容**。  
2. **L1 大章總綱（各章目錄內 `CHAPTER.md`）**：僅進入本次要動工的大章資料夾，開啟其 `CHAPTER.md` 取得舞台風土、核心戰役、系統解鎖與 L2 小節槽位表。  
3. **L2 小節劇本（各章目錄內 `chXX_sYY_<slug>.md`）**：依 L1 路由表於該章目錄下逐一建立或補寫小節劇本，填入完整的人物對話、三主角差分語氣、劇情旁白與演出動作，完成後回填該章 `CHAPTER.md` 狀態欄。

## 二、全劇 12 大章路由表（L1 入口）

### Part 1：一週目主線（[part1\_main\_story/](https://drive.google.com/drive/folders/1cYCgvhmSUqtzrrCg18txaH1U3eYBVCkG)）

| 大章 | 章節名稱 | L1 總綱文件 | 章節資料夾 | 狀態 | 核心里程碑 |
| :---- | :---- | :---- | :---- | :---- | :---- |
| **Ch.00** | 序章｜搖籃星啟程：風起草坡 | [CH00 CHAPTER.md](https://docs.google.com/document/d/1MH7_Tkr6vORcMxw-9B0_MgJQq37KZ_7Mln4u7BBglkw/edit) | [ch00\_prologue/](https://drive.google.com/drive/folders/1RNWNvuwVkXLUIZKHpZ5sV6BctVl4z47H) | ✅ 序章全 6 節已完稿（S01–S06） | 新手 9 階段、環狀選角、宿敵暗線伏筆、降落 \#1 |
| **Ch.01** | 第一章｜潮見與寒峽：裂縫中的微風 | [CH01 CHAPTER.md](https://docs.google.com/document/d/18OIgWc_Cyg7e2WUxHnhdtqx4fUe4yrXh55jlgqcnu1I/edit) | [ch01\_shiomi\_and\_cold\_fjord/](https://drive.google.com/drive/folders/1ezm2aGqPkP7SA2nUNqo1-A6sJ6CRtPaQ) | ✅ 第一章全 6 節已完稿（S01–S06） | 食物主線、核心戰役 ①②（白夜·蒼／諾亞初試探）、解鎖矮行星 |
| **Ch.02** | 第二章｜白原古都與墨潮：被抹去的星圖 | [CH02 CHAPTER.md](https://docs.google.com/document/d/1OSMWCc0Y5H27tZYoj83fNPG8Wu1dJDD3C1J70xPq7Uw/edit) | [ch02\_andes\_citadel\_and\_ink\_tide/](https://drive.google.com/drive/folders/1W1pBtPXWbXh3YnBSLITT9tNVlG28hbAV) | ✅ 第二章全 8 節已完稿（S01–S08） | 1vs1 五試煉主、核心戰役 ③④（巴爾巴／伊芙琳）、漏洞座標 |
| **Ch.03** | 第三章｜候風歸途與重逢：雙星之間的承諾 | [CH03 CHAPTER.md](https://docs.google.com/document/d/1v8GvSc_sWHRGl8-dAFkHrzfZKL1E8BlFr7_Ha6XsZSI/edit) | [ch03\_windwatch\_and\_reunion/](https://drive.google.com/drive/folders/1dDcmSOap4O091ewxOU_yrCwTEwnnZ8aO) | ✅ 第三章全 3 節已完稿（S01–S03） | 「候鳥歸途」解鎖行星、返鄉摯友戰、解鎖 2vs2 與 AI 追隨者 |
| **Ch.04** | 第四章｜鐵爐與彩庭：高牆下的暗火 | [CH04 CHAPTER.md](https://docs.google.com/document/d/1rf0tFBoD_AqS3F4GgBSH76-eorpq31AwWRveGWzRTWc/edit) | [ch04\_iron\_hearth\_and\_bloom\_loom/](https://drive.google.com/drive/folders/12BKHcsdw6ryWSrxGvQuQX6Fq8akcs4mF) | ✅ 第四章全 4 節已完稿（A1–A2 ∥ B1–B2） | \#5/\#6 雙線自由順序、武防製造主線、收服器皿工藝文化 |
| **Ch.05** | 第五章｜沉星雜港與假警報：戳破天幕的謊言 | [CH05 CHAPTER.md](https://docs.google.com/document/d/1ASgosWofloZ42KAjmyzjTdE3nLTHa3cb3kqq6bxPHqU/edit) | [ch05\_sunken\_star\_port/](https://drive.google.com/drive/folders/1WFfVXCKpD54zI4MrNFrKrJ0dtySFvsjB) | ✅ 第五章全 6 節已完稿（S01–S06） | 2vs2 三試煉主、核心戰役 ⑤（薩拉·莫雷蒂）、揭穿假警報 |
| **Ch.06** | 第六章｜極晝與極夜：兩極神獸與最後的勸降 | [CH06 CHAPTER.md](https://docs.google.com/document/d/1d7_rF10dMk9RTE67bJbeSl6MPtH1vbPhSM97p-pZO44/edit) | [ch06\_solstice\_and\_polar\_night/](https://drive.google.com/drive/folders/1OU5hCaArrnpjNI9RRHQwxG6RQvsfuzDp) | ✅ 第六章全 5 節已完稿（A1–A2 ∥ B1–B2 → S05） | 首座極點神獸（雷或陰）、光影試煉、核心戰役 ⑥（動態防呆） |
| **Ch.07** | 第七章｜奇點穹宮：推開玻璃罩的門 | [CH07 CHAPTER.md](https://docs.google.com/document/d/1Qi29OIIixIePIWoy2wE6LlNQtOwDfvdyhaGtbYihLcU/edit) | [ch07\_singularity\_dome/](https://drive.google.com/drive/folders/1l9gX_HenK2rwSvlzUDyaFU2-Qi4_PAnm) | ✅ 第七章全 5 節已完稿（S01–S05） | 核心戰役 ⑦⑧⑨ 三階段 2vs2、諾克斯卸偽裝、宿敵反水、破天幕 |

### Part 2：二週目後日談（[part2\_ng\_plus/](https://drive.google.com/drive/folders/119dDhlM5VR6EyHhpEoVI0_5BsGEi3KPO)）

| 大章 | 章節名稱 | L1 總綱文件 | 章節資料夾 | 狀態 | 核心里程碑 |
| :---- | :---- | :---- | :---- | :---- | :---- |
| **Ch.08** | 第八章｜天幕之後的微風：三人日出與孤星契約 | [CH08 CHAPTER.md](https://docs.google.com/document/d/1lYSikL_5lAAmcg7LMx0SWN0DYsaLhJOMrpyYo6S1lwA/edit) | [ch08\_breeze\_after\_veil/](https://drive.google.com/drive/folders/1kAlROlwo__WbHO6MRhksFKzEfayHQ8G0) | ✅ 第八章全 3 節已完稿（S01–S03） | 戰後巡禮、《三人再看搖籃星日出》、星球家園第 1 格 |
| **Ch.09** | 第九章｜解封的星史：黑洞黨五巨頭贖罪錄 | [CH09 CHAPTER.md](https://docs.google.com/document/d/1eRKGE4ENPD3H_w2sYdL6bITCuOvur6-Eeiz-HYN9w-4/edit) | [ch09\_five\_leaders\_redemption/](https://drive.google.com/drive/folders/1aYj-iMCSep_ao0ImaBMUUjd0H95CIPnQ) | ✅ 第九章全 14 節已完稿（A1–E2 五線並行） | 五巨頭並行贖罪短線、斷潮真相與零光秘密、解鎖統領追隨者 |
| **Ch.10** | 第十章｜風林火山雷陰：另一極點與六神獸追獵 | [CH10 CHAPTER.md](https://docs.google.com/document/d/1E33khuG46mBl72_momZkNStKi0W7a_O62SVd4M9Hi0Q/edit) | [ch10\_six\_mythics\_and\_homestead/](https://drive.google.com/drive/folders/1XAXlopsJckh5AOJWO_NLuJIDLgFfAdMT) | ✅ 第十章全 5 節已完稿（S01–S05） | 另一極點神獸、風林火山漫遊追獵、星球家園第 2／3 格 |
| **Ch.11** | 終章｜星潮總律：孫子兵法與未完的草坡 | [CH11 CHAPTER.md](https://docs.google.com/document/d/1tMyPLjTSirLk9aO89V2FfB9naYeu5OoyPgfxfOdl3OU/edit) | [ch11\_art\_of\_war\_epilogue/](https://drive.google.com/drive/folders/1JTZGssvm_dVaINi4lRXDK_En6ryN4pio) | ✅ 終章全 4 節已完稿（S01–S04，forge\_rev 59）｜Part 2 二週目（Ch.08–Ch.11，26/26 節）與全作 12 章主線（Ch.00–Ch.11，共 69 節 L2 劇本）已 100% 完稿交付 | 第七神獸「孫子兵法」三幕終章、諾克斯紀念巔峰戰、全劇收束 |

### 跨章掛載層（[cross\_chapter\_hooks/](https://drive.google.com/drive/folders/1KEB-O-umYGmMG6BEIM82dmU4ebrhg4QI)）

| 模組 | 索引文件 | 涵蓋範圍 | 狀態 |
| :---- | :---- | :---- | :---- |
| **跨區支線＆宿緣彩蛋** | [CROSS\_CHAPTER\_INDEX.md](https://docs.google.com/document/d/1n2tJAvFuFHkIW6ddJRKfDA3tIPralL7DWaPRSrmGNsQ/edit) | 4 條跨聚落生活技支線（`Side-A`～`Side-D`）與 5 組 2vs2 追隨者宿緣彩蛋（`Egg-01`～`Egg-05`） | ✅ 全 9 份已完稿（forge\_rev 60）｜全作劇本（12 章主線 Ch.00–Ch.11 共 69 節＋跨章支線與宿緣彩蛋 9 份，總計 78 份 L2 劇本）已 100% 完整交付 |

## 三、全域寫作與命名硬性契約

1. **三主角環狀順位（強制統一）**：`葉澄汐 → 洛恩 → 雨森澄羽 → 葉澄汐`。任何劇本皆不可將單一角色寫死為唯一主角，須使用角色變數：  
   - `{PROTAGONIST}`（玩家選角）  
   - `{FRIEND}`（下一順位摯友）  
   - `{RIVAL}`（再下一順位宿敵）  
   - 三主角核心語氣與器皿：葉澄汐（開朗直率・風向航路・「風向對了，就別猶豫！」・琉璃珠）、洛恩（冷靜俐落・軌跡破局・「先看清軌跡，再決定怎麼破局。」・魔術方塊）、雨森澄羽（溫潤堅定・節拍古諺・「萬物皆有其節拍，聽見了就能並肩前行。」・符籙卡片）。  
2. **全庫命名合約**：  
   - 聚落：`#<編號> <聚落專名> <類型>`（例：`#3 安地斯高地古都 城市`）  
   - 試煉主：`<姓名> <terrain>試煉主`（例：`黎翠雲 雨林試煉主`）  
   - 進階地形：`<地標專名> <terrain>`（例：`古樹 雨林`）  
3. **ASCII 檔名規範**：L2 小節劇本檔名一律使用小寫 ASCII 與底線：`ch<NN>_s<MM>_<slug>.md`（並行支線為 `ch<NN>_<branch><M>_<slug>.md`）。

## 四、L2 小節劇本標準格式範本（供第三階段填寫對話與旁白）

```
# Ch.XX-SYY｜<小節標題>

- **所屬大章**：Ch.XX
- **場景與氛圍**：<聚落／地標、時間光線、環境音效與風土細節>
- **觸發條件／順序防呆**：<前置旗標、自由順序條件>
- **出場角色**：`{PROTAGONIST}`、`{FRIEND}` / `{RIVAL}`、<NPC 姓名>
- **戰鬥／系統標記**：<無戰鬥 / 1vs1 / 2vs2 / 解鎖旗標>

## 【場次一：<場次名>】

> **【旁白】**
> <環境描寫、星圖意象與角色動作敘述>

- **{FRIEND}**（語氣／表情）：「<共用主體台詞>」
  - *[葉澄汐差分]*：「...」
  - *[洛恩差分]*：「...」
  - *[雨森澄羽差分]*：「...」

- **<NPC 姓名>**（動作）：「<對話>」

> **【內心獨白｜<角色名或變數>】**
> （<不出口的心理拉扯、動搖或未說破的念頭；若為三主角則於下方縮排 *[葉澄汐差分]*／*[洛恩差分]*／*[雨森澄羽差分]*>）

- **[演出／系統動作]**：<鏡頭推進、切換 2vs2 戰鬥、發放圖鑑／道具、更新任務旗標>
```

**三主角差分語法與系統旗標強制規範（對齊 `STORY_FLAG_REGISTRY.md`）**：所有 L2 劇本（含 `side_*` 與 `egg_*`）之三主角差分一律統一採用 `*[葉澄汐差分]*`／`*[洛恩差分]*`／`*[雨森澄羽差分]*` 縮排於 `{PROTAGONIST}`／`{FRIEND}`／`{RIVAL}` 說話者行下（禁止再使用 `[若 {VAR} 為...]`、雙人套組式或裸名式）；所有前置條件與節點完成狀態須對應 `STORY_FLAG_REGISTRY.md` 之標準 `flag_` ID。  
**內心獨白與對話輪數規範**：關鍵靜場、立場動搖或反派表裡反差處應適度配置 1–2 段 `【內心獨白】`，呈現角色未說出口的心理拉扯與真實顧慮；每場次主對話建議維持 5–6 輪以上，避免模板化過場，並確保 `{PROTAGONIST}` 保有主動發話與完整三主角差分（`*[葉澄汐差分]*`／`*[洛恩差分]*`／`*[雨森澄羽差分]*`）。

## 五、L2 劇本撰寫「四維一致性強制稽核契約」

每撰寫或修訂任一 L2 小節劇本（`chXX_sYY_*.md` 或 `side_*.md` / `egg_*.md`），**開寫前必先調用對應 L1 檔案，完稿時必於檔尾附上四維自檢結果**，缺一不可：

4. **時間軸一致性（對齊 [STORY\_WORLDVIEW\_TIMELINE.md](https://docs.google.com/document/d/1kwauwvhwm4SSeGN-2iOOHWS-k9hSNep_w14Cg1WKzV0/edit?usp=drivesdk&ouid=111480244562734483115)）**  
   - 嚴格遵守當前章節的「認知邊界」：一週目不得提前洩漏二週目真相（斷潮舊星閥反噬、0 光顯影記憶、諾克斯真身）；自由順序章節（Ch.04 `#5/#6`、Ch.06 `#8/#9`）嚴禁假設另一條支線已先通關。  
   - 嚴格遵守「世代斷代」：45–64 歲長輩知曉斷潮餘波與舊星名；12–23 歲新生代從未見過無天幕的真實星空。  
5. **地理與動線一致性（對齊 [WORLD\_MAP\_ATLAS.md](https://docs.google.com/document/d/1NQFudTJSl6r1QD3xUqAfW5irE2lDeSW2yedcvX8SArY/edit?usp=drivesdk&ouid=111480244562734483115) 及其 L1/L2 分圖）**  
   - 場景描寫、進出方向、氣候光影（永晝／永夜／西風／峽灣／赤道沙海）與建築地標（廣場 6 職能 NPC、黑洞封鎖哨、民間反抗暗點）須與對應地區圖及聚落平面圖完全吻合。  
   - 夥伴相遇位置須遵守規則：偶數聚落（`#2/#4/#6/#8`）為摯友**城內迎賓地標**、奇數聚落（`#3/#5/#7/#9`）為宿敵**聚落外緣前哨營火**（僅 `#5` 鐵爐高牆具 7–10 m 石牆城門，`#3/#7/#9` 皆無城牆；絕不於入口突襲攔截）。  
   - 實機地理契約對齊（2026-12-15 STORY-03-GEO-FIX-SYNC）：緯度帶依 LobbyPlanetPlanner v7（`#6` 織花彩庭歸屬地區 02 中緯溫帶、`#3` 為非極區最高 \|y\| 中高緯樞紐、`#4` 為中緯西風帶 \|y\| ∈ \[0.30, 0.70\]、僅 `#5/#7` 屬赤道／中低緯 \|y\| \< 0.35，採南北兩半球分布與主路生成樹＋6 環路拓撲）；聚落牆體僅 `#5` 為石牆城邦（7–10 m）與 `#1/#4/#6` 為木柵（3–4.5 m），`#3/#7` 城市與 `#2/#8/#9` 部落皆無城牆；單值高度場（ADR-0001／ADR-0011）下不描寫垂直懸空千層或挖穿地底長階，`#7` 採高台主街＋裂谷側低地暗巷與室內黑市入口，黑洞據點（`#2` 轉播窖／`#3` 封存庫／`#7` 號角堡／`#9` 奇點穹宮）皆經地表入口傳送切換獨立室內場景（穹宮本體為南極高空 \~1.25 R 遠景剪影）；搖籃星 \[O\]/\[F\] 位於 \[S0\] 聚落邊界鎖定區內（45–60 m 尺度）；BOSS-1 歸位至 `#1–#2` 圈層。  
6. **角色關係與陣營立場一致性（對齊各章 `CHAPTER.md` 與 `CROSS_CHAPTER_INDEX.md`）**  
   - 三主角嚴格維持環狀順位變數（`{PROTAGONIST}` / `{FRIEND}` / `{RIVAL}`），宿敵在一週目係受灰袍諾亞感召出於「守護執念」攔路，直到 Ch.07「誤差論」才徹底反水。  
   - 十位試煉主須精準維持當下章節立場（虛與委蛇／堅決反抗／見風轉舵後覺醒／忍辱負重／雙面諜／隱姓埋名）；黑洞五巨頭須區分一週目壓迫態與二週目贖罪態。  
   - 追隨者解鎖與 Ch.07 出戰規則：十試煉主通關即解鎖 2vs2 AI 追隨者資格，且 Ch.07 戰役⑦／⑧允許於戰前編組切換試煉主出戰以觸發 Egg-01～04，過場與終局三人破天幕仍由 `{FRIEND}` 隨行演出。  
   - 嚴守撞名防線：晨昏星暗巷修復師 `#58 諾克斯·回籠` 在劇本中一律簡稱「回籠／老回籠」，絕不與黑洞委員長赫利俄斯·諾克斯混淆。  
7. **角色聖經一致性（對齊 [CHARACTER\_VOICE\_BIBLE.md](https://docs.google.com/document/d/15GYPPKUTirPAP3elhbXjRlO1JE6aKHwZA2DYKM9qQzw/edit?usp=drivesdk&ouid=111480244562734483115) 與 [QUEST\_NPCS\_BIBLE.md](https://docs.google.com/document/d/12VEwnrybVAKGcFAvC9xrIE8eX57xR2JpLOVln7DWG88/edit?usp=drivesdk&ouid=111480244562734483115)）**  
   - **遮名盲測**：遮掉說話者姓名後，仍能憑句長節奏、比喻域與口頭禪立刻辨識角色，且不得觸犯該角色「絕不說的話」紅線。  
   - 道具錨點鎖定：動作描寫所及之帽飾、耳機、懷錶、魔方、符卡、單片鏡、六分儀、半面具與掛載左右側，必須 100% 符合其 `.prompt.md` 設定（嚴禁憑空新增不存在配件）。