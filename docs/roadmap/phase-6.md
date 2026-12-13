# P6 多人

**出口條件**：LAN 與自建 dedicated server 皆可 1–4 人合作完成一顆星球；對抗模式可玩；版本不符時拒絕連線。
讀：`../design/multiplayer.md`、`../architecture/netcode.md`、`../decisions/ADR-0002-netcode-framework.md`
**開工前需定案**：Q-N1（Q-N2 已暫定競技場）

| ID | 項目 | 驗收條件 | 狀態 |
|---|---|---|---|
| P6-01 | 網路框架比較並定案 ADR-0002（已接受：純 C# `Cosmimera.Net` TCP 幀＋UDP LAN 廣播） | ADR 狀態改為已接受 | 🟨 |
| P6-02 | 連線層：`NetRoomHost`（listen / headless dedicated server）、`DedicatedServerBuild`、`LanDiscoveryHost`/`Scanner`、`NetRoomClient` 直連與握手驗證（EditMode／PlayMode loopback 全綠；待兩台 PC LAN 實測） | 兩台 PC LAN 連線成功 | 🟨 |
| P6-03 | 握手：版本／資料雜湊／seed 同步與本地生成；跨後端浮點門檻導致的聚落／生成點雜湊差異改由主機下發權威計畫（對齊 `tech-debt.md` `Q-T12-R1`、`Q-T6-R1`） | 核心版本／資料雜湊不符時拒絕並給明確錯誤訊息；聚落／生成點差異可由主機計畫無縫對齊 | ⬜ |
| P6-04 | 合作：角色/宙獸同步、主機權威戰鬥、獎勵分配（Q-N1） | 100 ms 模擬延遲下可玩 | ⬜ |
| P6-05 | 對抗模式（競技場，Q-N2 暫定） | 4 人對戰完整一局 | ⬜ |
| P6-06 | 房間 UI 與大廳整合（`RunSession.MultiplayerRoom.cs` 星界入口「多人房間」分頁：建立房間、LAN 掃描、直連 IP:port、握手拒絕碼提示） | 從大廳建立/加入房間 | 🟨 |
| P6-07 | 斷線重連與中途加入（Join-in-Progress）快照同步：已破壞物件、已採集作物／礦脈、區域天氣覆寫與冷卻、翻滾冷卻 permille 權威化（收斂 `tech-debt.md` `P3-21-O4`、`P3-12-O2`、`P3-04b-O3`、`D0-U1-O2`） | 中途加入／斷線重連後世界狀態與主機一致；無幽靈物件或重複採集（必審：netcode） | ⬜ |
| P6-08 | Dedicated Server 運維與封包防護：設定檔（port、密碼、人數上限、tick rate）、管理指令（kick／ban／seed 切換）、Linux Headless 打包與畸形封包／頻寬上限防護 | Linux Headless 可獨立啟動穩定運行；畸形封包 fuzz 測試不崩潰（必審：資安／netcode） | ⬜ |
