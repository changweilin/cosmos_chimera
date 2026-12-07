param(
    [string]$Remote = "gdrive_backup:cosmos_chimera_backups/models_and_data",
    [switch]$DryRun,
    [switch]$NoArchive,
    [int]$Transfers = 4,
    [int]$Checkers = 8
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
    Write-Error "rclone.exe was not found. Run: winget install --id Rclone.Rclone --exact"
    exit 2
}

$colonIdx = $Remote.IndexOf(':')
if ($colonIdx -le 0) {
    Write-Error "Invalid -Remote '$Remote'. Expected '<remoteName>:<path>'."
    exit 2
}
$remotePrefix = $Remote.Substring(0, $colonIdx + 1)
$baseRemote = $Remote.TrimEnd('/')

$prevEap = $ErrorActionPreference
$ErrorActionPreference = "Continue"
$remotesRaw = & $rclone listremotes 2>$null
$listExit = $LASTEXITCODE
$ErrorActionPreference = $prevEap
if ($listExit -ne 0) {
    [Console]::Error.WriteLine("Failed to list rclone remotes (ExitCode=$listExit).")
    exit $listExit
}
$configuredRemotes = @($remotesRaw | ForEach-Object { $_.ToString().Trim() } | Where-Object { $_ -ne "" })
if ($configuredRemotes -notcontains $remotePrefix) {
    [Console]::Error.WriteLine(("rclone remote '{0}' is not configured. Run: powershell -ExecutionPolicy Bypass -File tools\backup\setup-rclone-gdrive.ps1" -f $remotePrefix))
    exit 2
}

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
$filterPath = Join-Path $PSScriptRoot "rclone-filter.txt"
if (-not (Test-Path $filterPath)) {
    Write-Error "Filter file not found: $filterPath"
    exit 2
}

$logsDir = Join-Path $repoRoot "Logs"
if (-not (Test-Path $logsDir)) {
    New-Item -ItemType Directory -Force -Path $logsDir | Out-Null
}

# Prune backup logs older than 14 days
$cutoff = (Get-Date).AddDays(-14)
Get-ChildItem -Path $logsDir -Filter "rclone-backup-*.log" -File -ErrorAction SilentlyContinue |
    Where-Object { $_.LastWriteTime -lt $cutoff } |
    Remove-Item -Force -ErrorAction SilentlyContinue

$dayStamp = Get-Date -Format "yyyyMMdd"
$runStamp = Get-Date -Format "yyyy-MM-dd_HHmmss"
$logFile = Join-Path $logsDir ("rclone-backup-{0}.log" -f $dayStamp)
$currentTarget = "$baseRemote/current"

$args = @(
    "sync",
    $repoRoot,
    $currentTarget,
    "--filter-from", $filterPath,
    "--transfers", $Transfers.ToString(),
    "--checkers", $Checkers.ToString(),
    "--fast-list",
    "--drive-chunk-size", "64M",
    "--log-file", $logFile,
    "--log-level", "INFO"
)

if (-not $NoArchive) {
    $args += @("--backup-dir", "$baseRemote/archive/$runStamp")
}

if ($DryRun) {
    $args += "--dry-run"
}

Write-Output ("Running: {0} sync -> {1} (DryRun={2})" -f $rclone, $currentTarget, [bool]$DryRun)
& $rclone @args
$exitCode = $LASTEXITCODE

if ($exitCode -ne 0) {
    Write-Error ("rclone sync exited with code {0}. See log: {1}" -f $exitCode, $logFile)
} else {
    Write-Output ("Backup completed cleanly (ExitCode=0). Log: {0}" -f $logFile)
}

exit $exitCode
