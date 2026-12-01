# 宙獸紀 · COSMIMERA

開放世界宙獸收集動作 RPG。每場遊戲依 seed 程序化生成一顆**球形星球**（地貌、植被、道路、聚落、地城與 BOSS），玩家召喚宙獸輔助戰鬥、採集料理與收服培育；單機為主，並規劃 LAN／玩家自建伺服器 1–4 人合作或對抗。

## 技術棧與環境需求

- **引擎**：Unity 6 LTS（`6000.3.28f1`，見 [`ProjectSettings/ProjectVersion.txt`](ProjectSettings/ProjectVersion.txt)）
- **渲染與語言**：URP（卡通渲染）· C#
- **工具腳本**：Python（資料驗證與匯入工具，相依套件見 [`tools/requirements.txt`](tools/requirements.txt)）、Unity CLI（`unity`，選用）
- **關聯專案**：`../cosmos_chimera_forge`（角色、宙獸與器物的外觀設計、建模與烘焙腳本，產物交付至本專案）

## 快速開始

1. 使用 Unity Hub（`6000.3.28f1`）開啟本專案根目錄，或執行：
   ```bash
   unity open .
   ```
2. 開啟場景 `Assets/_Project/Bootstrap/Demo.unity` 進入遊玩／展示流程（操作說明見 [`docs/demo-runbook.md`](docs/demo-runbook.md)）。
3. 若修改了 `Data/` 下的 JSON 資料，請先驗證後再於 Unity Editor 執行選單 `Cosmimera/Data/Import All` 產生對應的 `.asset`。

## 常用指令

> Batchmode 指令執行前，請先關閉正在開啟本專案的 Unity Editor（同一專案僅能有一個 Editor 實例）。

```bash
# 開啟專案
unity open .

# 執行 EditMode / PlayMode 測試
unity test . --mode EditMode --output Logs/editmode.xml
unity test . --mode PlayMode --output Logs/playmode.xml

# 使用 Unity.exe 執行測試（Windows 預設安裝路徑）
"C:\Program Files\Unity\Hub\Editor\6000.3.28f1\Editor\Unity.exe" -batchmode -nographics -projectPath . -runTests -testPlatform EditMode -testResults Logs/editmode.xml -logFile Logs/editmode.log

# 匯入資料（batchmode）
"C:\Program Files\Unity\Hub\Editor\6000.3.28f1\Editor\Unity.exe" -batchmode -nographics -projectPath . -executeMethod Cosmimera.GameData.Editor.DataImporter.ImportAllBatch -quit -logFile Logs/import.log

# 重新套用專案基準設定
"C:\Program Files\Unity\Hub\Editor\6000.3.28f1\Editor\Unity.exe" -batchmode -nographics -projectPath . -executeMethod Cosmimera.EditorTools.ProjectBaseline.Apply -quit -logFile Logs/baseline.log

# 驗證 Data/*.json 與 schemas
tools/validate-data
```

## 專案結構與架構

```text
Assets/_Project/
├── Core/           # 無遊戲語意的基礎型別：Contracts、Random(Pcg32)、Math、Events
├── GameData/       # 資料定義型別、GameDatabase registry 與 Editor importer
├── Features/       # Feature-first 模組（各附獨立 .asmdef）
│   ├── Planet/     # cube-sphere、區塊 LOD、球面重力、PlanetFrame
│   ├── WorldGen/   # 地貌、生物群系、道路、聚落、地城與程序化配置
│   ├── Player/     # 角色控制、攝影機
│   ├── Creatures/  # 宙獸模型、進化、隊伍、副手規則
│   ├── Combat/     # 傷害、CD、命中、主動技執行、AI 行為
│   ├── Capture/    # 收服、蛋、孵化
│   ├── Food/       # 食材、料理、食用與 Buff 規則
│   ├── Crafting/   # 原料背包、採集／加工／製作、裝備與穿戴規則
│   ├── Lobby/      # 大廳、星隙選星與 Meta 規則
│   ├── Codex/      # 圖鑑、招式表、關係網 UI
│   ├── Net/        # 多人連線、同步與房間
│   └── Save/       # 存檔與版本遷移
├── Data/           # Importer 產出的 ScriptableObject（勿手改）
└── Bootstrap/      # 組合根場景與 DI 接線
Data/               # JSON 資料真實來源與 schemas
tools/              # 資料驗證、合併匯入與輔助腳本
docs/               # 架構、設計規格、路線圖與測試／試玩文件
```

### 核心設計原則

- **模組封裝**：每個 Feature 僅透過 `Api/` 對外公開介面與事件，禁止跨模組引用 `Internal/`。
- **規則與表現分離**：戰鬥、屬性計算與程序化生成皆為純 C# 規則層，不繼承 `MonoBehaviour`，以利 EditMode 測試與決定性模擬。
- **球面座標與可重現性**：球面「上方」與重力一律透過 `PlanetFrame` 取得，禁止使用 `Vector3.up`／`Physics.gravity`；生成邏輯禁止使用 `UnityEngine.Random`，確保同 seed 與 `GeneratorVersion` 產生一致結果。

## 文件索引

| 文件 | 說明 |
|---|---|
| [`CLAUDE.md`](CLAUDE.md) | 專案規範、硬性規則與完整設計文件索引 |
| [`AGENTS.md`](AGENTS.md) | 跨 AI agent 工作協定與完成定義 |
| [`docs/architecture/overview.md`](docs/architecture/overview.md) | 模組邊界、依賴方向與資料流 |
| [`docs/roadmap/README.md`](docs/roadmap/README.md) | 開發階段總覽與目前進度 |
| [`docs/demo-runbook.md`](docs/demo-runbook.md) | Demo 啟動、操作對照與展示流程 |
