# P7-06-STATIC-AUDIT 靜態契約與規則層審查報告

- **任務代號**：`P7-06-STATIC-AUDIT`（P2）  
- **審查日期**：`2026-12-14`  
- **遊戲端規格基準**：`1f9a3a11`（`_game_specs/README.md`）  
- **全域程式碼鏡像版本**：`9df5573b`（`standalone_modules/Assets/`，共 11 個獨立規則模組、`392` 檔）  
- **對照基線**：`SM-06`（`83c06935`，`sm06_contract_audit_report/contract_audit_report.json`，原 340 檔）  
- **審查工具**：`standalone_modules/tools/audit_csharp_contracts.py` ＋ 補充靜態檢查（Tier 3/4 零 `UnityEngine`、`// FENCE:` 盤點、DbC 契約覆蓋率、Public API 命名／命名空間規範）

## 1\. 總覽比較：待審佇列（Wave 1）vs 全域程式碼（`standalone_modules`）

| 審查範圍 | 掃描檔數（直接掃描／總檔數） | 公開型別／方法數 | 官方 High | 官方 Med | 官方 Low | 官方總計 | 補充檢查（High/Med/Low） | `// FENCE:` 數 | 判定 |
| :---- | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---- |
| **待審佇列（Wave 1：`wave1_p4_11_p6_net_patch/`）** | 10 / 10（6 生產 \+ 4 測試） | 27 / 59 | **0** | **0** | **0** | **0** | 0 / 0 / 0 | 0 | **PASS（零違規）** |
| **全域 `standalone_modules`（`9df5573b`）** | 137 / 392（含 100% 變更檔與全部 63 個 SM-06 歷史問題檔） | 254 / 958（直接掃描集） | **0** | **19** | **15** | **34** | **1 / 1 / 3** | 1 | **官方 0 High；含 Tier 4 補充警示** |
| *對照基線：SM-06（`83c06935`）* | *340 / 340* | *370 / 1257* | *5* | *65* | *12* | *82* | *—* | *1* | *基線* |

> **覆蓋完整性說明**：`standalone_modules/Assets/` 在 `9df5573b` 共有 392 檔（較 SM-06 的 340 檔新增 52 檔）。本次直接下載並以 `audit_csharp_contracts.py` 與補充檢查完整掃描 **137 檔**（涵蓋 `83c06935 → 9df5573b` 所有新增與修改檔案，以及 SM-06 基線中全部 **63 個**含任何 High/Med/Low 發現之檔案，缺漏數 **0**）；其餘 **255 檔**經 Drive 修改時間戳比對自 SM-06 以來未變動且於 SM-06 已驗證為 0 違規。

## 2\. 待審佇列審查結果（`wave1_p4_11_p6_net_patch/`）

- **範圍**：6 個純 C\# 生產檔（`Codex` 1、`Save` 1、`Net` 4）與 4 個 EditMode NUnit 測試檔（共 25 個 `[Test]` 案例）。  
- **官方 `audit_csharp_contracts.py`**：**0 High / 0 Med / 0 Low**（27 個公開型別、59 個公開方法全數通過）。  
- **DbC 契約註解**：所有生產檔公開型別、方法與建構子均具備完整 `/// <summary>` 與 `Pre:` / `Post:` / `Side effects:` 三段式契約註解（覆蓋率 **100%**）。  
- **零 `UnityEngine` 依賴**：Tier 3（`Codex`）、Tier 4（`Net`）與 Tier 5（`Save`）之待審檔案均為 **0 `UnityEngine` 引用**（`Net` 僅用純 .NET 系統型別與規範允許範圍）。  
- **Public API 命名與命名空間**：全部位於 `Cosmimera.*` 命名空間下，公開型別與方法 100% 符合 `PascalCase` 規範，無全域命名空間洩漏。  
- **`// FENCE:` 保護**：未刪改既有 `// FENCE:` 標記，亦未引入不合規標記。

## 3\. 全域程式碼審查結果與 SM-06（`83c06935` → `9df5573b`）演進對照

### 3.1 依規則對照（官方 `audit_csharp_contracts.py`）

| 規則代碼 | 嚴重度 | SM-06 (`83c06935`) | 全域 (`9df5573b`) | 變化量 | 說明 |
| :---- | :---: | :---: | :---: | :---: | :---- |
| `CONTRACT_DOC_SHORTHAND` | LOW | 3 | 0 | \-3 | 原 Capture 1、Combat 2 已全數補齊完整契約格式 |
| `CROSS_ASSEMBLY_IVT_TEST` | LOW | 1 | 1 | 0 | WorldGen/AssemblyInfo.cs:8 對 Bootstrap.Tests.EditMode 之既定例外 |
| `FENCE_FORMAT_INCOMPLETE` | MED | 1 | 1 | 0 | Combat/Tests/EditMode/EncounterObjectTests.cs:386 仍缺冒號 |
| `MISSING_CONTRACT_DOC` | MED | 64 | 18 | \-46 | SM-06 原 64 筆已清零／重分類；9df5573b 新增 18 筆（Lobby 7、Save 6、WorldGen 4、Combat 1） |
| `PARTIAL_TYPE_CONTINUATION_NO_DOC` | LOW | 0 | 13 | \+13 | 新版審查腳本將 partial 延伸檔（Encounter 11、SettlementPlanner 2）降級為 Low |
| `PURE_MODULE_ASMDEF_ENGINE_REFS_ENABLED` | LOW | 3 | 1 | \-2 | Codex 與 Food 已修正；僅餘 Cosmimera.Crafting.asmdef |
| `PURE_MODULE_USING_UNITYENGINE` | HIGH | 5 | 0 | \-5 | 原 Crafting 5 個測試檔已於 9df5573b 全數清零 |
| `UTF8_BOM_DETECTED` | LOW | 5 | 0 | \-5 | 原 Capture 1、Save 4 已全數清除 UTF-8 BOM |

### 3.2 各模組檔數與違規分布（`9df5573b`）

| 模組 | 層級 | 總檔數 (`9df5573b`) | 較 SM-06 新增 | 直接掃描檔數 | 官方 High | 官方 Med | 官方 Low |
| :---- | :---: | :---: | :---: | :---: | :---: | :---: | :---: |
| `Core` | Tier 3 | 7 | \+0 | 1 | 0 | 0 | 0 |
| `Codex` | Tier 3 | 8 | \+2 | 3 | 0 | 0 | 0 |
| `Crafting` | Tier 3 | 20 | \+0 | 13 | 0 | 0 | 1 |
| `Food` | Tier 3 | 18 | \+0 | 1 | 0 | 0 | 0 |
| `Lobby` | Tier 4 | 32 | \+12 | 12 | 0 | 7 | 0 |
| `Net` | Tier 4 | 16 | \+10 | 12 | 0 | 0 | 0 |
| `WorldGen` | Tier 4 | 105 | \+11 | 40 | 0 | 4 | 3 |
| `Combat` | Tier 5 | 109 | \+10 | 38 | 0 | 2 | 11 |
| `Creatures` | Tier 5 | 30 | \+0 | 0 | 0 | 0 | 0 |
| `Capture` | Tier 5 | 9 | \+0 | 4 | 0 | 0 | 0 |
| `Save` | Tier 5 | 38 | \+7 | 13 | 0 | 6 | 0 |

### 3.3 全域官方 Med（19 筆）與 Low（15 筆）細項

**Med（19 筆）**：

1. `[Combat]` `MISSING_CONTRACT_DOC` — `Assets/_Project/Features/Combat/Runtime/Model/UnderwaterOxygen.cs:17` (`PlayerOxygen`)  
2. `[Combat]` `FENCE_FORMAT_INCOMPLETE` — `Assets/_Project/Features/Combat/Tests/EditMode/EncounterObjectTests.cs:386`  
3. `[Lobby]` `MISSING_CONTRACT_DOC` — `Assets/_Project/Features/Lobby/Api/Companion2v2UnlockRules.cs:54` (`FollowerPartnerSelection.FollowerPartnerSelection`)  
4. `[Lobby]` `MISSING_CONTRACT_DOC` — `Assets/_Project/Features/Lobby/Api/Companion2v2UnlockRules.cs:67` (`Companion2v2UnlockRules`)  
5. `[Lobby]` `MISSING_CONTRACT_DOC` — `Assets/_Project/Features/Lobby/Api/NgPlusMythicEventRules.cs:29` (`ArtOfWarStoryConfig.ArtOfWarStoryConfig`)  
6. `[Lobby]` `MISSING_CONTRACT_DOC` — `Assets/_Project/Features/Lobby/Api/NgPlusMythicEventRules.cs:228` (`NgPlusAftermathLoreCatalog`)  
7. `[Lobby]` `MISSING_CONTRACT_DOC` — `Assets/_Project/Features/Lobby/Api/NgPlusMythicEventRules.cs:261` (`NgPlusDeepProgressionRules`)  
8. `[Lobby]` `MISSING_CONTRACT_DOC` — `Assets/_Project/Features/Lobby/Api/NgPlusMythicEventRules.cs:299` (`ArtOfWarFinalSpec`)  
9. `[Lobby]` `MISSING_CONTRACT_DOC` — `Assets/_Project/Features/Lobby/Api/StoryTypes_SM07_Extension.cs:148` (`BlackHoleEncounterPlan.BlackHoleEncounterPlan`)  
10. `[Save]` `MISSING_CONTRACT_DOC` — `Assets/_Project/Features/Save/Api/LobbySaveRetiredIdSanitizer.cs:36` (`RetiredIdSanitizeReport.RetiredIdSanitizeReport`)  
11. `[Save]` `MISSING_CONTRACT_DOC` — `Assets/_Project/Features/Save/Api/LobbySaveRetiredIdSanitizer.cs:78` (`LobbySaveRetiredIdSanitizer.ParseRetiredIds`)  
12. `[Save]` `MISSING_CONTRACT_DOC` — `Assets/_Project/Features/Save/Api/LobbySaveRetiredIdSanitizer.cs:110` (`LobbySaveRetiredIdSanitizer.SanitizeStarterLineInJson`)  
13. `[Save]` `MISSING_CONTRACT_DOC` — `Assets/_Project/Features/Save/Api/LobbySaveRetiredIdSanitizer.cs:146` (`LobbySaveRetiredIdSanitizer.SanitizeCodex`)  
14. `[Save]` `MISSING_CONTRACT_DOC` — `Assets/_Project/Features/Save/Api/LobbySaveRetiredIdSanitizer.cs:183` (`LobbySaveRetiredIdSanitizer.SanitizeOwnedSpecies`)  
15. `[Save]` `MISSING_CONTRACT_DOC` — `Assets/_Project/Features/Save/Api/LobbySaveRetiredIdSanitizer.cs:217` (`LobbySaveRetiredIdSanitizer.LoadAndSanitize`)  
16. `[WorldGen]` `MISSING_CONTRACT_DOC` — `Assets/_Project/Features/WorldGen/Api/NpcDialogueSelector.cs:24` (`NpcDialogueContext.NpcDialogueContext`)  
17. `[WorldGen]` `MISSING_CONTRACT_DOC` — `Assets/_Project/Features/WorldGen/Api/NpcDialogueSelector.cs:57` (`NpcDialogueEntry.NpcDialogueEntry`)  
18. `[WorldGen]` `MISSING_CONTRACT_DOC` — `Assets/_Project/Features/WorldGen/Runtime/Model/GeothermalPlanner.cs:18` (`GeothermalPlanner`)  
19. `[WorldGen]` `MISSING_CONTRACT_DOC` — `Assets/_Project/Features/WorldGen/Runtime/Model/UnderwaterPlanner.cs:18` (`UnderwaterPlanner`)

**Low（15 筆）**：

- `PARTIAL_TYPE_CONTINUATION_NO_DOC`（13 筆）：`Combat` `Encounter.*.cs` 11 檔（`CharacterFollower`, `Chemistry`, `ComputerAi`, `Fire`, `Geothermal`, `Lightning`, `Master`, `PlayerHpPool`, `Quake`, `Underwater`, `WeatherInteractions`）與 `WorldGen` `SettlementPlanner.{Crops,Walls}.cs` 2 檔。  
- `PURE_MODULE_ASMDEF_ENGINE_REFS_ENABLED`（1 筆）：`Assets/_Project/Features/Crafting/Cosmimera.Crafting.asmdef`（`noEngineReferences: false`）。  
- `CROSS_ASSEMBLY_IVT_TEST`（1 筆）：`Assets/_Project/Features/WorldGen/AssemblyInfo.cs:8`（`InternalsVisibleTo("Cosmimera.Bootstrap.Tests.EditMode")`）。

## 4\. 補充靜態檢查（超出官方腳本覆蓋之風險）

| 嚴重度 | 規則代碼 | 模組 / 層級 | 檔案與行號 | 說明 |
| :---: | :---- | :---: | :---- | :---- |
| **HIGH** | `TIER4_PROD_USING_UNITYENGINE` | `Lobby` | `Assets/_Project/Features/Lobby/Api/UserSettings.cs:7` | Tier 4 production module (Lobby) imports `using UnityEngine;` and calls `JsonUtility.ToJson`/`JsonUtility.FromJson` (L214, L228). Per standalone\_modules/README.md, Tier 4 allows `Unity.Mathematics` only and must have zero `UnityEngine` dependency. |
| **MED** | `TIER4_TEST_USING_UNITYENGINE` | `Lobby` | `Assets/_Project/Features/Lobby/Tests/EditMode/ConstellationAndDeckTests.cs:4` | Tier 4 EditMode test imports `using UnityEngine;` to access `Application.dataPath` (L18). |
| **LOW** | `TIER4_TEST_USING_UNITYENGINE` | `WorldGen` | `Assets/_Project/Features/WorldGen/Tests/EditMode/PopulacePlannerTests.cs:7` | Tier 4 EditMode test contains `using UnityEngine;` import (unnecessary for pure math/planner unit tests). |
| **LOW** | `TIER4_ASMDEF_ENGINE_REFS_ENABLED` | `Net` | `Assets/_Project/Features/Net/Cosmimera.Net.asmdef:1` | Tier 4 production assembly `Cosmimera.Net` has `noEngineReferences: false`. |
| **LOW** | `TIER4_ASMDEF_ENGINE_REFS_ENABLED` | `WorldGen` | `Assets/_Project/Features/WorldGen/Cosmimera.WorldGen.asmdef:1` | Tier 4 production assembly `Cosmimera.WorldGen` has `noEngineReferences: false`. |

- **Public API 命名與命名空間檢查**：待審佇列（0 違規）與全域直接掃描集（0 違規）皆無非 `Cosmimera.*` 命名空間、無全域命名空間公開型別、無違反 `PascalCase` 之公開型別或方法。

## 5\. `// FENCE:` 標記全域盤點

- **待審佇列（Wave 1）**：`0` 筆（未觸碰、刪除或破壞任何既定 `// FENCE:` 標記）。  
- **全域 `standalone_modules`（`9df5573b`）**：`1` 筆（與 SM-06 基線一致，無新增或遺失）：  
  - `Assets/_Project/Features/Combat/Tests/EditMode/EncounterObjectTests.cs:386`（測試檔、`strict_colon_format: false`）  
  - 原文：`// FENCE check for FillObjectEnemy: reach counts from the hit sphere's surface. The footprint keeps the main 5 m`

## 6\. 風險摘要與建議修復優先序

### RISK-01（High）— Tier 4 模組 Lobby 生產檔 UserSettings.cs 殘留 UnityEngine.JsonUtility 依賴

- **影響範圍**：Global (Lobby / Tier 4\)  
- **風險說明**：Assets/\_Project/Features/Lobby/Api/UserSettings.cs:7 引用 `using UnityEngine;` 並於 L214/L228 呼叫 `JsonUtility`。因官方 `audit_csharp_contracts.py` 僅將 Tier 3（Core/Codex/Crafting/Food）納入 `PURE_DOTNET_MODULES`，此違規未被官方腳本攔截，若未來於獨立純 .NET Dedicated Server 或編譯期啟用 `noEngineReferences: true` 將導致編譯失敗。  
- **建議處置**：將 UserSettings 的 JSON 序列化抽出至 Tier 5 Save 層或改用純 .NET JSON 解析器，並擴充 `audit_csharp_contracts.py` 加入 Tier 4 零 `UnityEngine` 檢查。

### RISK-02（Med）— 9df5573b 新增檔案引入 18 筆 MISSING\_CONTRACT\_DOC（DbC 契約缺口）

- **影響範圍**：Global (Lobby / Save / WorldGen / Combat)  
- **風險說明**：雖然 SM-06（83c06935）原有的 64 筆 MISSING\_CONTRACT\_DOC 已全數修正或降級，但 9df5573b 新合入的 Lobby（7 筆）、Save/LobbySaveRetiredIdSanitizer.cs（6 筆）、WorldGen（4 筆）與 Combat/UnderwaterOxygen.cs（1 筆）缺少完整 Pre/Post/Side effects 契約註解。  
- **建議處置**：為上述 8 個檔案共 18 個公開類別／方法／建構子補齊三段式 DbC XML 註解（Pre / Post / Side effects）。

### RISK-03（Med）— 唯一 // FENCE: 標記仍未符合嚴格冒號格式

- **影響範圍**：Global (Combat Tests)  
- **風險說明**：Assets/\_Project/Features/Combat/Tests/EditMode/EncounterObjectTests.cs:386 為 `// FENCE check for FillObjectEnemy: ...`，缺少標準 `// FENCE:` 冒號前綴，觸發 FENCE\_FORMAT\_INCOMPLETE（Med）。  
- **建議處置**：在遊戲端主線將註解調整為 `// FENCE: check for FillObjectEnemy — ...`（維持測試語意不變）。

### RISK-04（Low）— Tier 3 Crafting 與 Tier 4 Net/WorldGen 之 .asmdef 尚未鎖定 noEngineReferences: true

- **影響範圍**：Global (Crafting / Net / WorldGen .asmdef)  
- **風險說明**：Cosmimera.Crafting.asmdef（Tier 3）、Cosmimera.Net.asmdef（Tier 4）與 Cosmimera.WorldGen.asmdef（Tier 4）目前皆為 `noEngineReferences: false`，無法在 Unity 編譯期強制防堵誤用 UnityEngine。  
- **建議處置**：將上述 3 個生產 .asmdef 改為 `"noEngineReferences": true`（Cosmimera.Codex 與 Cosmimera.Food 已於 9df5573b 完成修正）。

### RISK-05（Low）— standalone\_modules 鏡像（9df5573b）與遊戲端基準（1f9a3a11）版本差

- **影響範圍**：Cross-Version (9df5573b vs 1f9a3a11)  
- **風險說明**：目前 standalone\_modules/ 鏡像停留於 9df5573b，而 \_game\_specs/ 基準為 1f9a3a11。Wave 1 待審佇列（P4-11 與 P6-NET）已於 10 檔全面通過 0 High / 0 Med / 0 Low 靜態審查，但合併回遊戲端前仍需於 1f9a3a11 工作樹執行 Unity EditMode TestRunner 與組件參考驗證。  
- **建議處置**：由遊戲端整合者於 1f9a3a11 套用 Wave 1 `.patch` 後執行 EditMode NUnit 測試（25 個案例）並同步刷新 standalone\_modules 鏡像。