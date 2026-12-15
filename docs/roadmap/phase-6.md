# P6 多人

**出口條件**：LAN 與自建 dedicated server 皆可 1–4 人合作完成一顆星球；對抗模式可玩；版本不符時拒絕連線。
讀：`../design/multiplayer.md`、`../architecture/netcode.md`、`../decisions/ADR-0002-netcode-framework.md`
**開工前需定案**：Q-N1（Q-N2 已暫定競技場）

| ID | 項目 | 驗收條件 | 狀態 |
|---|---|---|---|
| P6-01 | 網路框架比較並定案 ADR-0002（已接受：純 C# `Cosmimera.Net` TCP 幀＋UDP LAN 廣播） | ADR 狀態改為已接受 | 🟨 |
| P6-02 | 連線層：`NetRoomHost`（listen / headless dedicated server）、`DedicatedServerBuild`、`LanDiscoveryHost`/`Scanner`、`NetRoomClient` 直連與握手驗證、`GetLocalLanIPv4Address()` 真實 LAN IPv4 顯示與兩台 PC 實測檢核表 `tools/dedicated-server/README.md`（EditMode／PlayMode loopback 全綠；待實體兩台 PC LAN 實測） | 兩台 PC LAN 連線成功 | 🟨 |
| P6-03 | 握手：版本／資料雜湊／seed 同步與本地生成；`NetRoomHost`/`NetRoomClient` 接線 `WORLD_HASH`/`WORLD_SYNC` 與 `AuthoritativeWorldPlanHost`／`AuthoritativeWorldSyncCodec`，跨後端浮點門檻導致的聚落／生成點雜湊差異由主機選擇性下發權威計畫（對齊 `tech-debt.md` `Q-T12-R1`、`Q-T6-R1`） | 核心版本／資料雜湊不符時拒絕並給明確錯誤訊息；聚落／生成點差異可由主機計畫無縫對齊 | 🟨 |
| P6-04 | 合作：`NetRoomHost`/`NetRoomClient` 接線整數量化 `POSE`（10 Hz 防冒用中繼）與 `COOP_CMD`/`COOP_SNAP` 串接 `CoopBattleAuthority` 主機權威戰鬥與每人各自一份獎勵分配（Q-N1）；`RunSession.MultiplayerRoom.cs` 執行期接線 | 100 ms 模擬延遲下可玩 | 🟨 |
| P6-05 | 對抗模式（競技場，Q-N2 暫定）：`NetRoomHost`/`NetRoomClient` 接線 `ARENA_READY`/`ARENA_START`/`ARENA_ATK`/`ARENA_STATE` 串接 `ArenaMatch4P` 4 人 2v2／FFA 完整局與安全區內對戰支援 | 4 人對戰完整一局 | 🟨 |
| P6-06 | 房間 UI 與大廳整合（`RunSession.MultiplayerRoom.cs` 星界入口「多人房間」分頁：建立房間、LAN 掃描、直連 IP:port、握手拒絕碼提示、顯示真實 LAN IPv4、主機啟動／客戶端自動進入指定星球與 Arena Ready／JIP 同步狀態顯示） | 從大廳建立/加入房間 | 🟨 |
| P6-07 | 斷線重連與中途加入（Join-in-Progress）快照同步：`NetRoomHost`/`NetRoomClient` 接線 `JIP_REQ`/`JIP_PKG`/`JIP_DELTA`（`NetRoomReconnectCodec`）串接 `ReconnectSnapshotHostStore`/`ClientReplicator` 與 `AuthoritativeCooldownPermille` 整數千分比翻滾冷卻（收斂 `tech-debt.md` `P3-21-O4`、`P3-12-O2`、`P3-04b-O3`、`D0-U1-O2`） | 中途加入／斷線重連後世界狀態與主機一致；無幽靈物件或重複採集（必審：netcode） | 🟨 |
| P6-08 | Dedicated Server 運維與封包防護：`DedicatedServerBuild.BuildLinuxHeadless`（Linux64 Server subtarget）、`HeadlessServerBootstrap` 接線 `-config`（`DedicatedServerConfigParser` fail-closed）與 `ServerAdminCommandMachine`（kick/ban/seed/whitelist）、`NetRoomHost` 封包大小／速率／頻寬／密碼雜湊防護與 `tools/dedicated-server/` 運維腳本與範例設定檔 | Linux Headless 可獨立啟動穩定運行；畸形封包 fuzz 測試不崩潰（必審：資安／netcode） | 🟨 |
