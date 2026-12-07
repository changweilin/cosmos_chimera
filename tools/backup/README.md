# `cosmos_chimera` 角色／宙獸／招式模型雲端備份（rclone → Google Drive）

使用 `rclone` 直接將專案內的角色、宙獸、招式 VFX 模型與規則資料增量同步至 Google Drive（不經本機 `G:\` 桌面版快取），覆蓋或刪除的舊檔會依時間戳記保留於遠端 `archive/<yyyy-MM-dd_HHmmss>/`。

## 備份範圍（[rclone-filter.txt](rclone-filter.txt)）
- `Assets/_Project/Art/Characters/**`（角色 GLB/FBX、動作、立繪、`CharacterModelTable.asset` 與 `.meta`）
- `Assets/_Project/Art/Creatures/**`（宙獸 GLB、立繪與 `.meta`）
- `Assets/_Project/Art/VFX/**`（招式 VFX FBX、spec、manifest 與 `.meta`）
- `Assets/_Project/Bootstrap/Demo/{CreatureModelTable,MoveVfxTable,ConceptPortraitTable}.asset`（含 `.meta`）
- `Assets/_Project/Data/**`（已匯入 ScriptableObject 與 `GameDatabase.asset`）
- `Data/**`（`_catalog`、`_demo`、`_incoming`、`character-anims`、`creature-grip-anims`、`schemas`、`retired-ids.txt`）
- `docs/{forge-handoff,provisional-assets}.md` 與 `docs/design/{characters,creatures,art-asset-pipeline}.md`
- 自動排除 `Library/`、`Temp/`、`Logs/`、`Features/`、`.git/` 與暫存檔。

## 1. 首次授權設定（只需執行一次）

標準 Google Drive 備份：
```powershell
powershell -ExecutionPolicy Bypass -File tools\backup\setup-rclone-gdrive.ps1
```

若需啟用用戶端加密（`rclone crypt`，金鑰只存於本機使用者 `rclone.conf`）：
```powershell
powershell -ExecutionPolicy Bypass -File tools\backup\setup-rclone-gdrive.ps1 -EnableCrypt
```
若改用加密 remote，請同步更新排程目標：
```powershell
powershell -ExecutionPolicy Bypass -File tools\backup\register-backup-task.ps1 -Remote "gdrive_backup_crypt:"
```

## 2. 手動預覽與執行備份

先預覽（Dry-run，不上傳）：
```powershell
powershell -ExecutionPolicy Bypass -File tools\backup\backup-models-rclone.ps1 -DryRun
```

立即增量備份（記錄檔寫入 `Logs/rclone-backup-YYYYMMDD.log`，自動保留 14 天）：
```powershell
powershell -ExecutionPolicy Bypass -File tools\backup\backup-models-rclone.ps1
```

## 3. Windows 工作排程器管理

- 註冊／重設每日 `22:00` 自動備份（任務名稱 `CosmimeraModelCloudBackup`）：
  ```powershell
  powershell -ExecutionPolicy Bypass -File tools\backup\register-backup-task.ps1
  ```
- 立即手動觸發排程任務：
  ```powershell
  Start-ScheduledTask -TaskName CosmimeraModelCloudBackup
  ```
- 取消排程任務：
  ```powershell
  powershell -ExecutionPolicy Bypass -File tools\backup\register-backup-task.ps1 -Unregister
  ```

## 4. 還原資料
- **還原最新備份**：`rclone copy gdrive_backup:cosmos_chimera_backups/models_and_data/current .`
- **還原特定歷史版本**：`rclone copy gdrive_backup:cosmos_chimera_backups/models_and_data/archive/<yyyy-MM-dd_HHmmss> .`
