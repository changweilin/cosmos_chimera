# P6 多人

**出口條件**：LAN 與自建 dedicated server 皆可 1–4 人合作完成一顆星球；對抗模式可玩；版本不符時拒絕連線。
讀：`../design/multiplayer.md`、`../architecture/netcode.md`、`../decisions/ADR-0002-netcode-framework.md`
**開工前需定案**：Q-N1（Q-N2 已暫定競技場）

| ID | 項目 | 驗收條件 | 狀態 |
|---|---|---|---|
| P6-01 | 網路框架比較並定案 ADR-0002（已接受：純 C# `Cosmimera.Net` TCP 幀＋UDP LAN 廣播） | ADR 狀態改為已接受 | 🟨 |
| P6-02 | 連線層：`NetRoomHost`（listen / headless dedicated server）、`DedicatedServerBuild`、`LanDiscoveryHost`/`Scanner`、`NetRoomClient` 直連與握手驗證（EditMode／PlayMode loopback 全綠；待兩台 PC LAN 實測） | 兩台 PC LAN 連線成功 | 🟨 |
| P6-03 | 握手：版本/資料雜湊/seed 同步，本地生成 | 不符時明確錯誤訊息 | ⬜ |
| P6-04 | 合作：角色/宙獸同步、主機權威戰鬥、獎勵分配（Q-N1） | 100 ms 模擬延遲下可玩 | ⬜ |
| P6-05 | 對抗模式（競技場，Q-N2 暫定） | 4 人對戰完整一局 | ⬜ |
| P6-06 | 房間 UI 與大廳整合（`RunSession.MultiplayerRoom.cs` 星界入口「多人房間」分頁：建立房間、LAN 掃描、直連 IP:port、握手拒絕碼提示） | 從大廳建立/加入房間 | 🟨 |
