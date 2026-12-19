# P2 宙獸與戰鬥核心

**出口條件**：攜帶御三家（各 3 階段）進場，可召喚、輪替、配副手、施放主動技，對木樁與 2 種簡單敵人戰鬥；所有數值來自 `Data/`。
讀：`../design/creatures.md`、`../design/combat.md`
**待定**：無（Q-C11、Q-C12 已定案）

| ID | 項目 | 驗收條件 | 狀態 |
|---|---|---|---|
| P2-01 | 宙獸/主動技/被動技/關係 資料模型（Api + DbC）與 schema 細化 | 契約審查通過；schema 與 C# 型別一致 | ✅ |
| P2-02 | 能力值→衍生值函數（HP、範圍、CD、移速、閃避）+ 上下限 | 曲線圖 + 不變式測試 | ✅ |
| P2-03 | 傷害計算（威力×專精×抗性，無相剋表、無攻防值） | EditMode 測試含邊界（免疫、弱點） | ✅ |
| P2-04 | 兩段命中（幾何→擲骰，evasion 上限、hit_floor）、MISS 回饋、九種主動技形狀與獨立突進位移（見 combat.md） | 固定 seed 下命中率統計誤差 < 1%；判定體與 STR 範圍縮放一致 | ✅ |
| P2-05 | 進化系統：等級門檻 + 屬性素材（P2-12 取代原經驗門檻），三階段切換、模型替換 | 等級或素材任一不足時拒絕並說明缺什麼（`EvolutionRules`＋`LobbyTransactions.Evolve`＋`RunSession.Views` 換模） | ✅ |
| P2-06 | 隊伍：6 主力 / 4 上場池 / 同時 2 隻在場、切換冷卻、退場規則；玩家角色 HP 與翻滾無敵幀 | 規則層測試涵蓋所有上限 | ✅ |
| P2-07 | 副手：從倉庫挑選、關係表資格檢查、每隻副手主動技/被動技二選一 | 無關係邊時拒絕並給 UI 理由 | ✅ |
| P2-08 | 御三家日月星概念與資料（9 隻） | 三條線定稿入 `Data/creatures/` | ✅ |
| P2-09 | 被動技系統：觸發條件 + 效果資料驅動 | 新增被動技只需改 JSON | ✅ |
| P2-10 | 宙獸戰鬥 AI（行為樹或效用 AI）+ 玩家指令（2 隻在場的指令分派，依 Q-C11） | 日=保距、月=繞背、星=突進，行為可辨識；8 隻同時 AI 仍達幀率預算 | ✅ |
| P2-11 | 戰鬥 HUD（HP、CD、輪替列、副手提示） | 4 隻輪替狀態一眼可讀 | ✅ |
| P2-12 | 宙獸 LV1–100：等級成長、御三家 LV10、進化與超載等級解鎖（分配細節 Q-C29／Q-C30） | 成長曲線與欄位定案；等級邊界、解鎖門檻、存檔遷移及戰鬥接線通過驗證 | ✅ |
| P2-13 | 打擊回饋表現層（`design/combat-feel.md`）：命中分級、局部頓幀（不動 `timeScale`）、震屏、閃白、傷害數字、手把震動、BOSS 頂部大血條與 ×1.5、66／33 % 衝擊波與拉鏡、終結慢動作、無障礙控制（`HitFeelDirector.ShakeIntensity`／`CombatFeedback.HitFlashEnabled`，設定選單接 P7-07；專屬咆哮音效接 P7-03） | 不改任何規則狀態（規則層測試不變）；多目標只頓一次、單位頓幀限額；`HitFeelTests`＋`Phase2PresentationPlayModeTests` 通過 | ✅ |
| P2-14 | 格擋（主控按住、支援自動、架勢條、完美格擋＝命中前 150 ms 內放開）與完美閃避（主控宙獸翻滾→攻擊者失衡），規則層＋表現（`combat.md#前搖與反應`）；按鍵已定（`controls.md`） | 規則層測試通過（`BlockRollTests`，含反傷與翻滾位移）；輸入接線、架勢條（`SetCharacterArcs`）、回饋與護盾（D0-U3）已完成，待必審 | 🟨 |
| P2-17 | 戰鬥中直接操作主控宙獸（Q-C55／Q-C58）：攝影機跟隨主控、移動與出招（`controls.md`）、角色自動跟隨且不被打、不能翻滾／投擲、收服延到戰鬥結束（倒地者留到區域卸載）、隨時收回逃跑、戰敗＝上場池全倒；四個戰鬥指令（切換主控／支援模式／快捷輪盤／回到角色）與瞄準；BOSS 倒地留到收服或離開區域；格擋／宙獸翻滾接線與表現；宙獸跳躍高度依身高（規則層支援模式已做：`Encounter.SetSupportMode`） | 人工試玩直接操作手感；PlayMode 測試涵蓋收服時機、回到角色、戰敗 | 🟨 |
| P2-15 | 失衡槽＋擊退（雙方宙獸）與 BOSS 階段（`combat.md#失衡與擊退`、`#BOSS-階段`）：BOSS HP ×3、狂暴、失衡槽（受傷 +25 %、不能施招、打斷前搖返還 CD）、重擊擊退 1.5 m（BOSS 免疫）；數值 `balance.json#stagger`／`#boss` 暫定 | 規則層測試通過；人工試玩失衡與擊退手感；完美閃避／格擋觸發的失衡屬 P2-14 | 🟨 |
| P2-16 | 主動技前搖：雙方所有主動技依 `windup_ms` 延後命中（schema／importer＋全部主動技初稿＋`Encounter` 排程；可移動、命中時追蹤目標、BOSS ×1.5）＋地面預警圈（`CombatFeedback.Telegraph`＋`RunSession.Views`） | 規則層測試與 `Phase2PresentationPlayModeTests` 通過；人工試玩出招節奏 | 🟨 |
| P2-18 | 訓練家對戰共用規則（[trainer-battles.md](../design/trainer-battles.md)#共用規則）：訓練家所有宙獸（野生 AI、不可收服／挑釁）、2 vs 2 遞補、不可脫戰、戰後全回復、`XpSource.Trainer`；供 P7-02f、P3-32、P3-33 共用 | 勝／敗／遞補測試；野生不加入 | 🟨 |
| P2-19 | Z-A 招式模式規則層（[combat.md](../design/combat.md#強化招式)）：前搖結束結算起算 CD（中斷不扣）、`OverloadGauge`（4 格 × 250）、Plus Move（+20%/弱點+30%、貫穿一般格擋 ≥25%、時長+35%、治療+30%、異常+30%、AoE/射程+20%）與超載自動免費 Plus Move | EditMode 測試涵蓋 Post-cast CD、量表增減與 Plus Move 各項契約 | 🟨 |
| P2-20 | PLA 遭遇與全時收服規則層（[combat.md](../design/combat.md#野生領域)、[CaptureRules](../../Assets/_Project/Features/Capture/Api/CaptureRules.cs)）：三段警戒（`Unaware`→`Suspicious ?`→`Alerted !`）、背刺必暴擊＋失衡、菁英 `×1.25` 升級、訓練家無縫 `BattleRing`、野生／菁英潛行＆戰鬥中活捉（BOSS 嚴禁活捉） | EditMode 測試涵蓋三段警戒、背刺角度、菁英體型、戰鬥圈與活捉例外 | 🟨 |
| P2-21 | BotW 進階化學引擎規則層（[destructibles.md](../design/destructibles.md#進階元素環境互動)）：雷電傳導（BFS ≤4 跳／6 m／-20% 衰減）、冰結水面（`IceBridge` 可步行＋火融化）、草火上升氣流（`UpdraftZone`＋2 s 殘留）、風力擴散（助燃／吹散蒸氣／異常擴散） | EditMode 測試涵蓋傳導拓撲、冰橋步行、上升氣流與風擴散 | 🟨 |
| P2-22 | 三合一戰鬥融合表現層與 Demo 接線：Z-A 量表／Plus Move 按鍵與特效、PLA `?`/`!` 警戒圖示／紅眼菁英外觀／戰鬥中投擲收服與 BOSS 禁捉提示、訓練家戰鬥圈、BotW 浮冰／氣流／導電視覺 | EditMode 3866/3866、`DirectCombatPlayModeTests`／`CreatureViewsTests`／`RunSessionSmokeTests` 12/12 通過；待人工實機手感試玩 | ✅ |
| P2-23 | GLB 宙獸載入工廠與 VFX FBX 實機掛載接線：`CreatureModelTable`（16 隻 GLB）、`GlbCreatureViewFactory`（`PlayableGraph` 骨架動畫、材質轉換/自發光/透明保留、fallback）、`MoveVfxTable`（6 招 VFX FBX）、`MoveVfxPlayer` 物件池接線至 `CombatFeedback`／`RunSession`／`PaperdollPreview`／`DemoGame` | EditMode `CreatureModelAndMoveVfxTableTests`｜`ConceptPortraitTableTests`｜`ArchitectureTests` 10/10、PlayMode `GlbCreatureAndMoveVfxTests` 等 19/19 通過 | ✅ |
| P2-24 | 角色追隨者與 2 vs 2 雙打系統（[combat.md#角色追隨者與雙打](../design/combat.md#角色追隨者與雙打)）：摯友圖鑑（`complete`）解鎖 2 vs 2、任意已達 `complete` 圖鑑角色加入常駐 AI 追隨者（原生宙獸＋武器裝備［動態縮放］／玩家自組二擇一）、單打 1v1→雙打 2v2（1 主控＋1 追隨者各帶 1 隻在場宙獸，探索與戰鬥可切換主控）、全場 4 組合額度（追隨者佔 1 額度）與兩角色獨立 HP 倒下自動遞補、對接生態位衝突／野生車輪戰／雙打 NPC／雙打競技場、存檔 v28、手冊「夥伴」介面、3D 角色追隨者球面常駐跟隨（`RunSession.Follower`）與 `GameHudView` 雙角色獨立 HP 條 | EditMode `Cosmimera.Save.Tests`＋`Cosmimera.Combat.Tests`＋PlayMode `Phase2PresentationPlayModeTests` 全通過；待必審（規則契約＋存檔格式 v28） | 🟨 |
