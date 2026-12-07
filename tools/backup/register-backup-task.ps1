param(
    [string]$TaskName = "CosmimeraModelCloudBackup",
    [string]$Time = "04:00",
    [string]$Remote = "gdrive_backup:cosmos_chimera_backups/models_and_data",
    [switch]$Unregister
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

if ($Unregister) {
    $existing = Get-ScheduledTask -TaskName $TaskName -ErrorAction SilentlyContinue
    if ($existing) {
        Unregister-ScheduledTask -TaskName $TaskName -Confirm:$false
        Write-Output "Unregistered scheduled task '$TaskName'."
    } else {
        Write-Output "Scheduled task '$TaskName' was not registered."
    }
    exit 0
}

$backupScript = (Resolve-Path (Join-Path $PSScriptRoot "backup-models-rclone.ps1")).Path
$argString = ('-NoProfile -NonInteractive -WindowStyle Hidden -ExecutionPolicy Bypass -File "{0}" -Remote "{1}"' -f $backupScript, $Remote)

$action = New-ScheduledTaskAction -Execute "powershell.exe" -Argument $argString
$trigger = New-ScheduledTaskTrigger -Daily -At $Time
$settings = New-ScheduledTaskSettingsSet `
    -StartWhenAvailable `
    -AllowStartIfOnBatteries `
    -DontStopIfGoingOnBatteries `
    -ExecutionTimeLimit (New-TimeSpan -Hours 2)
$principal = New-ScheduledTaskPrincipal `
    -UserId $env:USERNAME `
    -LogonType Interactive `
    -RunLevel Limited

Register-ScheduledTask `
    -TaskName $TaskName `
    -Action $action `
    -Trigger $trigger `
    -Settings $settings `
    -Principal $principal `
    -Description "Daily incremental rclone Google Drive backup for cosmos_chimera character, creature, and move VFX models/data." `
    -Force | Out-Null

$task = Get-ScheduledTask -TaskName $TaskName
$info = Get-ScheduledTaskInfo -TaskName $TaskName
Write-Output ("Registered '{0}': State={1}, Trigger=Daily {2}, NextRunTime={3}, Remote={4}" -f $task.TaskName, $task.State, $Time, $info.NextRunTime, $Remote)
