param(
    [string]$RemoteName = "gdrive_backup",
    [switch]$EnableCrypt,
    [string]$CryptRemoteName = "gdrive_backup_crypt"
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

function Resolve-RcloneExe {
    $cmd = Get-Command rclone -ErrorAction SilentlyContinue
    if ($cmd) {
        return $cmd.Source
    }

    $wingetLink = Join-Path $env:LOCALAPPDATA "Microsoft\WinGet\Links\rclone.exe"
    if (Test-Path $wingetLink) {
        return $wingetLink
    }

    $pkgRoot = Join-Path $env:LOCALAPPDATA "Microsoft\WinGet\Packages"
    if (Test-Path $pkgRoot) {
        $found = Get-ChildItem -Path $pkgRoot -Filter "rclone.exe" -Recurse -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($found) {
            return $found.FullName
        }
    }

    return $null
}

$rclone = Resolve-RcloneExe
if (-not $rclone) {
    Write-Error "rclone.exe was not found. Install it first via: winget install --id Rclone.Rclone --exact"
    exit 1
}

$prevEap = $ErrorActionPreference
$ErrorActionPreference = "Continue"
$existingRaw = & $rclone listremotes 2>$null
$ErrorActionPreference = $prevEap
$existing = @($existingRaw | ForEach-Object { $_.ToString().Trim() } | Where-Object { $_ -ne "" })
$driveRemote = "${RemoteName}:"
if ($existing -notcontains $driveRemote) {
    Write-Output "Configuring Google Drive remote '$RemoteName' (a browser OAuth window will open)..."
    & $rclone config create $RemoteName drive scope=drive.file
    if ($LASTEXITCODE -ne 0) {
        Write-Warning "Retrying standard Google Drive OAuth setup via 'rclone config create $RemoteName drive'..."
        & $rclone config create $RemoteName drive
        if ($LASTEXITCODE -ne 0) {
            exit $LASTEXITCODE
        }
    }
} else {
    Write-Output "Google Drive remote '$driveRemote' is already configured."
}

$targetRemote = "${RemoteName}:cosmos_chimera_backups/models_and_data"

if ($EnableCrypt) {
    $prevEap = $ErrorActionPreference
    $ErrorActionPreference = "Continue"
    $existingAfterRaw = & $rclone listremotes 2>$null
    $ErrorActionPreference = $prevEap
    $existingAfter = @($existingAfterRaw | ForEach-Object { $_.ToString().Trim() } | Where-Object { $_ -ne "" })
    $cryptRemote = "${CryptRemoteName}:"
    if ($existingAfter -notcontains $cryptRemote) {
        Write-Output "Configuring encrypted crypt remote '$CryptRemoteName' wrapping '${RemoteName}:cosmos_chimera_backups/models_and_data_crypt'..."
        Write-Output "When prompted, choose to enter your own password (stored only in user's local rclone.conf, never in repo)."
        & $rclone config create $CryptRemoteName crypt remote="${RemoteName}:cosmos_chimera_backups/models_and_data_crypt" filename_encryption=standard directory_name_encryption=true
        if ($LASTEXITCODE -ne 0) {
            exit $LASTEXITCODE
        }
    } else {
        Write-Output "Encrypted remote '$cryptRemote' is already configured."
    }

    $targetRemote = "${CryptRemoteName}:"
}

Write-Output "Verifying connectivity with dry-run sync -> $targetRemote"
$backupScript = Join-Path $PSScriptRoot "backup-models-rclone.ps1"
& powershell.exe -NoProfile -ExecutionPolicy Bypass -File $backupScript -Remote $targetRemote -DryRun
exit $LASTEXITCODE
