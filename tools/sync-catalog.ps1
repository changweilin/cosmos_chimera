<#
.SYNOPSIS
Mirror Data/_catalog to Google Drive for Desktop (G:\我的雲端硬碟\project\cosmos_chimera).
#>
param(
    [string]$Source = (Join-Path (Split-Path -Parent $PSScriptRoot) "Data\_catalog"),
    [string]$Destination = "G:\我的雲端硬碟\project\cosmos_chimera"
)

$ErrorActionPreference = "Stop"

if (-not (Test-Path -LiteralPath $Source -PathType Container)) {
    Write-Error "Source catalog directory not found: $Source"
    exit 1
}
if (-not (Test-Path -LiteralPath $Destination -PathType Container)) {
    Write-Error "Google Drive destination not mounted or missing: $Destination"
    exit 1
}

# /MIR mirrors files and subdirectories; /FFT tolerates DriveFS timestamp granularity; /XD skips temp/hidden state.
$args = @(
    $Source,
    $Destination,
    "/MIR",
    "/FFT",
    "/R:2",
    "/W:2",
    "/NP",
    "/NDL",
    "/NJH",
    "/NJS",
    "/XD", ".tmp", "__pycache__"
)

& robocopy @args | Out-Host
$code = $LASTEXITCODE
if ($code -ge 8) {
    Write-Error "robocopy failed with exit code $code"
    exit $code
}
exit 0
