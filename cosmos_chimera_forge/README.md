# cosmos_chimera_forge 搬移暫存區

這裡放要搬到相鄰 `../cosmos_chimera_forge` 的檔案，目錄結構與 forge 相同。另有 `_base/` 三方合併基準快照與 [manifest.json](manifest.json)。搬移時間由使用者決定；agent 只更新暫存區，不直接改 forge。

做法與 forge 的 `cosmos_chimera/` 暫存區（`tools/migrate_cosmos_chimera_staging.ps1`）相同，方向相反。腳本是本專案的 [tools/migrate_cosmos_chimera_forge_staging.ps1](../tools/migrate_cosmos_chimera_forge_staging.ps1)。

## 本批內容（`forge-sync-qa40-qa42-weapons-shields`）

- `catalog.js` 由 2.17.0 升到 2.18.0：
  - `WEAPON_ANIM_GROUPS` 併入 Q-A40 的 8 種新武器，仍為 10 組。
  - `ACTIONS.character` 由 142 支增為 151 支：Q-A42 新增 9 支非常規武器專屬 clip，帶 `weaponType`。
  - Animator 參數由 16 個增為 17 個（新增 `WeaponType`）。
- `tasks.js` 的 `character-model-rig` 由 5.4.0 升到 5.5.0。
- 同步以下檔案：
  - `Data/schemas/craft-item.schema.json`（新增武器類型、`equipment.shield_type`）；
  - `Data/schemas/character-anim.schema.json`（clip 新增 `weapon_type`）；
  - `Data/character-anims`、`Data/creature-grip-anims`。
- 更新 `docs/pipeline` 內的動作清單、提示詞與目錄，以及 `CHANGELOG.md`。測試裡固定寫的版本號與數量同步更新。
- 未含：`Drive/` 與遠端 Google Drive 鏡像。

## 防護

- **Pre-flight**：
  - 驗證每個暫存檔的 `staged_sha256`；
  - forge 不能有 merge、rebase 或 cherry-pick 進行中；
  - 目標路徑不能有未提交修改（`-Force` 略過；`-RequireCleanRepo` 要求整個 repo 乾淨）；
  - `-Commit` 時 index 不能混有其他檔案。
- **三方合併**：forge 的檔案若已偏離 `expected_base_sha256`，會以 `_base/` 為基準執行 `git merge-file`；修改重疊時中止，不寫入任何檔案。
- **換行**：forge 工作目錄是 CRLF，暫存檔是 LF。比對雜湊與合併時一律先把 CRLF 折成 LF。`-Format` 只統一換行與檔尾換行，不重排 JSON、不修剪行尾空白，所以 diff 只會有本批修改。
- **自動回滾**：寫入、格式化或檢查失敗時，還原所有備份並刪除新建檔案。
- **檢查**（`-RunChecks`，`-Commit` 時自動執行）：forge `tools/tests/*.cjs` 全部，加上 `tools/tests/test_validate_data.py`（約 4 分鐘）。

## 使用方式（在本專案根目錄執行）

```powershell
# 1. 預覽：只檢查衝突並列出預定的 commit 訊息，不寫入
powershell -ExecutionPolicy Bypass -File tools/migrate_cosmos_chimera_forge_staging.ps1 -DryRun -Commit

# 2. 複製到 ../cosmos_chimera_forge 並跑檢查，不建 commit
powershell -ExecutionPolicy Bypass -File tools/migrate_cosmos_chimera_forge_staging.ps1 -RunChecks

# 3. 複製、檢查，並只對 manifest 內的檔案建立 Conventional Commit
powershell -ExecutionPolicy Bypass -File tools/migrate_cosmos_chimera_forge_staging.ps1 -Commit

# 4. 同 3，成功後清掉本暫存區已搬走的檔案與 _base/
powershell -ExecutionPolicy Bypass -File tools/migrate_cosmos_chimera_forge_staging.ps1 -Move -Commit
```
