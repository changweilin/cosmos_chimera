# ADR-0017：安裝 `com.unity.meshopt.decompress` 支援 Forge 輕量化 GLB 匯入

## 狀態
已採納。適用 `docs/forge-handoff.md` 與 `tools/sync_objects_release_glbs.py`。

## 背景
- `cosmos_chimera_forge/objects` 2026-12-31 發行批次中，多條軌道採用 `EXT_meshopt_compression` + `KHR_mesh_quantization` 作為預設（且 AG-02 V14 Ultra、AG-03 R1 Micro 無未壓縮備援檔）：
  - AG-02：`AG02_Settlements_v2026.12.31_Core.zip`（765 GLB，需 `EXT_meshopt_compression` + `KHR_mesh_quantization`）
  - AG-03：`AG03_R1_Micro_v2026.12.31/AG03_Micro_GLB.zip`（2,637 GLB，需 `EXT_meshopt_compression` + `KHR_mesh_quantization`）
  - AG-04：`AG04_v13_Micro_Meshopt.zip`（30 GLB，需 `EXT_meshopt_compression` + `KHR_mesh_quantization`）
- 專案已安裝 `com.unity.cloud.gltfast@6.21.0`，其原生支援 `KHR_mesh_quantization`，且只要安裝 `com.unity.meshopt.decompress`（>= `0.2.0-exp.1`）即透過 `MESHOPT_IS_RECENT` 自動啟用 `EXT_meshopt_compression`（`MESHOPT_IS_ENABLED`）。
- 專案規則（`.claude/rules/unity-csharp.md`）要求新增 UPM 套件前須先建立 ADR。

## 決定
1. 透過 Unity Package Manager 安裝 `com.unity.meshopt.decompress@0.3.0-exp.1`（不手改 `Packages/manifest.json`）。
2. 各軌道匯入格式定案：
   - **AG-00（地標 4.2）**：採用標準 glTF 2.0 + PNG 的 `AG00_4.2_Core.tar.xz`（避免 `AG00_4.2_Micro.tar.xz` 的 `EXT_texture_webp`，`glTFast@6.21.0` 尚未支援 WebP 解碼）。
   - **AG-01（植群岩石 v12）**：維持 `AG01_FloraRocks_v12_Release.zip`（未變動）。
   - **AG-02 / AG-03 / AG-04**：統一採用 `EXT_meshopt_compression` + `KHR_mesh_quantization` 版本。
   - **AG-05（道具家具 Visual 1）**：採用標準 GLB 的 `AG05_Visual_GLB.tar.xz`（零額外解碼依賴）。
   - **AG-06（背景生物 Lite 3）**：採用僅需 `KHR_mesh_quantization` 的共用 glTF 包 `AG06_Native3.zip`，搭配既有 `NPC_Modular_v18.zip`、`NPC_Unity_30_v18.zip` 與 `AG06_NpcArchetypes_v12_Release.zip`。

## 後果
- `Packages/manifest.json` 新增 `com.unity.meshopt.decompress@0.3.0-exp.1`；無需安裝 Draco 或 KTX/WebP 解碼套件。
- 匯入階段與執行期由 `glTFast` + `meshoptimizer` 解碼 `EXT_meshopt_compression` 與 `KHR_mesh_quantization`，保留量化節點縮放與原點。
- 建置與 CI 環境須同步拉取該套件（`packages-lock.json` 一併提交）。

## 替代方案
- 安裝 `com.unity.cloud.draco` 搭配 AG-04 Draco 版：AG-02 與 AG-03 仍強制需要 Meshopt，額外引入 Draco 只增加套件與原生二進位體積，未採用。
- 離線將 AG-02 / AG-03 全數解壓轉存未壓縮 GLB：增加維護腳本與倉庫／磁碟體積，且偏離 Forge 官方發行契約，未採用。
- 改用 AG-00 `Micro` 版：需額外自寫 `EXT_texture_webp` 解碼器，`glTFast@6.21.0` 不原生支援，未採用。
