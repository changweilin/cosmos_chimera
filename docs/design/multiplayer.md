# 多人模式

## 模式
| 模式 | 人數 | 說明 |
|---|---|---|
| 單機 | 1 | 主要體驗，完整內容 |
| 合作 | 2–4 | 同一顆星球一起探索、打 BOSS；收服/掉落分配：每人各自一份 |
| 對抗 | 2–4 | 宙獸隊伍對戰（**競技場**，暫定；Q-N2）：支援 **1 vs 1 單打**與 **2 vs 2 雙打競技場對戰**（單機／人機雙打為 1 主控＋1 角色追隨者［可切換主控］，多人對抗可 2 vs 2 組隊；見 [combat.md#角色追隨者與雙打](combat.md#角色追隨者與雙打)）；即使身處聚落安全區域內仍可進行玩家對戰（[planet-world.md#聚落安全區](planet-world.md#聚落安全區)） |

## 連線方式
- **區域網路**：主機兼玩家（listen server），LAN 廣播探索房間。
- **玩家自建伺服器**：同一程式的 headless dedicated server build，直連 IP:port。
- 不依賴官方雲端服務（Relay/大廳）；日後可選配。

## 同步原則（技術細節見 `architecture/netcode.md`）
- 主機權威：戰鬥結算、掉落、收服由主機計算。
- 星球不傳地形：只傳 `seed + PlanetType + GeneratorVersion`，各端本地生成 → 生成必須可重現。
- 版本不符（GeneratorVersion / 資料雜湊）直接拒絕加入。

## 防作弊
單機與私人伺服器為主，不做反作弊；只確保主機權威避免客戶端直接改血量。

## 合作動態縮放（2–4P，GD-10，暫定數值）
BOSS 的最大 HP 與失衡槽容量依場上有效合作人數線性縮放（`Data/balance.json#coop`，以單人基準 `SoloMaxHp` 與 `StaggerTuning.CapacityHp(SoloMaxHp)` 各自計算，避免失衡槽二次乘算）：

| 有效人數 | BOSS 最大 HP 倍率 | BOSS 失衡槽倍率 |
|---:|---:|---:|
| 1 人 | `1.0×`（`1000‰`） | `1.0×`（`1000‰`） |
| 2 人 | `1.6×`（`1600‰`） | `1.6×`（`1600‰`） |
| 3 人 | `2.1×`（`2100‰`） | `2.1×`（`2100‰`） |
| 4 人 | `2.6×`（`2600‰`） | `2.6×`（`2600‰`） |

- **動態進出**：戰鬥中途有玩家加入或離線時，主機即時依有效人數（夾在 `1..4`）重新縮放 BOSS 最大 HP 與失衡槽上限，並等比例保留當前 HP 與失衡累積率（存活 BOSS 最低 `1 HP`），同步廣播 `BossScalingUpdated`／`COOP_SNAP`。
- **百分比異常正規化**：BOSS 受到的百分比異常傷害（如 `toxin`、`light_shadow_clash`）與失衡傷害（`shatter`、`heavy_slam`）同時除以 `boss_hp_multiplier` 與合作縮放倍率，避免多人縮放放大百分比 DoT。

## 跨玩家元素反應連攜（GD-10）
- 每個異常狀態記錄最後施加者的 `ownerId`（合作模式為 `peerId`）；當兩名不同玩家先後鋪墊與引爆[十元素異常交互反應](status-ailments.md#3-元素異常交互反應與-destructiblesmd-統一法則)時（含 BOSS 在觸發霜凍狀態下的金屬粉碎／火焰融爆），判定為跨玩家連攜。
- **獎勵與提示**：主機向雙方各發放 `cross_player_overload_gain`（預設 `120`）超載槽充能、累計雙方連攜次數，並透過 `CrossPlayerElementalSynergy` 與擴充版 `COOP_SNAP` 同步提示 `ui.net.synergy_prompt` 及反應特效。同一玩家自行觸發之反應不發放跨玩家連攜充能。

## 可中斷之隊友救援（GD-10）
- 倒下隊友不得自我救援；由存活隊友在互動距離內（`rescue_interaction_range_mm` = `3500 mm`）發起救援引導（權威回合制預設 `3` ticks；即時制 `3000 ms`）。
- 引導完成後將目標以 `rescue_revive_hp_permille`（`500‰` = `50%` MaxHP）拉起，並廣播 `RescueChannelCompleted`。
- 以下任一條件會立即中斷救援並廣播 `RescueChannelInterrupted`（附 `AllyRescueInterruptReason`）：救援者受單擊傷害 ≥ 最大 HP 的 `5%`（`rescue_interrupt_damage_hp_permille` = `50‰`）、受到控場（失衡／凍結／破防）、移動或執行其他動作、倒下、超出距離、手動取消（`CancelRescue`，可略過指令冷卻立即執行）、離線，或目標已被其他方式拉起／戰鬥結束。
