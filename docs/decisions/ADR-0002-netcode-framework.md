# ADR-0002 網路框架

**狀態**：已接受（2026-12-13，P6-01 定案）

## 背景
需要 LAN listen server + 玩家自建 headless dedicated server，1–4 人，不依賴官方雲端。主機權威，角色移動需客戶端預測。本專案所有核心規則（`Combat`、`WorldGen`、`Save`、`Net.ArenaMatch`）皆已寫成純 C#，不依賴 `MonoBehaviour`。

## 候選
| 選項 | 優點 | 風險 |
|---|---|---|
| **自研純 C# Socket 傳輸層（`Cosmimera.Net`，TCP 訊息幀＋UDP LAN 廣播）** | 零外部套件依賴、與純 C# 規則層天然契合、EditMode loopback 直接全測、`-batchmode -nographics` headless server 無縫相容、Proton／Steam Deck 零原生插件風險 | 進階快照插值與狀態壓縮需按需補齊 |
| Netcode for GameObjects + Unity Transport | 官方、文件多 | 強制引入 `NetworkBehaviour` 與 `Packages/manifest.json` 依賴，與純 C# 規則層重疊 |
| FishNet | 內建預測/回滾 | 第三方、單一維護者、需引入外部套件 |
| Mirror | 社群成熟 | 架構較舊、仍綁 `MonoBehaviour` |

## 決定
採用 **純 C# `System.Net.Sockets` 權威傳輸層（`Cosmimera.Net`）**：
1. **LAN 探索**：UDP 廣播信標（預設埠 `27778`），由主機定期廣播房間資訊，客戶端掃描即時呈現於大廳房間 UI。
2. **房間與連線**：長度前綴 TCP 幀（預設埠 `27777`），支援 Listen Server（LAN 主機兼玩家）與 Headless Dedicated Server（`-batchmode -nographics -dedicatedServer`）共用同一套主機邏輯。
3. **強制握手**：連線時檢驗 `{protocol_version, generator_version, data_hash, planet_seed, planet_type}`，任一不符立即回傳明確拒絕碼並斷線。
4. **人數與規模**：針對 1–4 人合作／競技場對抗設計，不需第三方 MMO 框架或官方 Relay 雲端；日後若有需要可替換底層傳輸實作而不改上層規則。

## 後果
- 不改動 `Packages/manifest.json`，零第三方授權與原生庫風險。
- 連線層、握手與 LAN 探索可於 EditMode 直接跑 `127.0.0.1` loopback 自動化測試。
- 後續 P6-03／P6-04／P6-05 直接在 `Cosmimera.Net` 上擴充狀態同步封包即可。
