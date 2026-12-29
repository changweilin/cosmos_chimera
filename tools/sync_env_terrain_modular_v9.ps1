<#
.SYNOPSIS
  Best-Quality Environment & Terrain GLB Sync Script (Manifest v9 -> Local Unity Project).
.DESCRIPTION
  Extracts ONLY the highest-quality cloud v9 environment/terrain GLB upgrades into
  Assets/_Project/Art/WorldProps/ while preserving the 38 high-detail local L2
  flora_rocks/ GLBs (which already have 0 embedded images and full LOD0+LOD1 pairs).

  Upgrades applied from cloud v9 zips:
    1. AG-00 Landmarks (Part 1): 25 paired _lod1.glb modules + 11 zero-texture ToonScenery hero landmarks
    2. AG-01 Crops (Part 2): 3 differentiated crop silhouettes (crop_golden_rice, crop_star_wheat, crop_frost_berry)
    3. AG-02 Dungeon Walls (Part 2): 10-biome 3-slot MPB dungeon walls (zero embedded textures, 0.0% whiteout)

.PARAMETER Part1Zip
  Path to downloaded cosmos_objects_modular_v9_part1_landmarks.zip
.PARAMETER Part2Zip
  Path to downloaded cosmos_objects_modular_v9_part2_world_vehicles.zip
#>
param(
    [Parameter(Mandatory=$true)][string]$Part1Zip,
    [Parameter(Mandatory=$true)][string]$Part2Zip
)

$ErrorActionPreference = "Stop"
$RepoRoot = Split-Path -Parent $PSScriptRoot
$WorldProps = Join-Path $RepoRoot "Assets\_Project\Art\WorldProps"
$TempDir = Join-Path $env:TEMP ("cosmos_v9_sync_" + [Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $TempDir -Force | Out-Null

try {
    Write-Host "[1/4] Extracting Part 1 (Landmarks) & Part 2 (World Environment)..."
    Expand-Archive -Path $Part1Zip -DestinationPath $TempDir -Force
    Expand-Archive -Path $Part2Zip -DestinationPath $TempDir -Force
    $ModRoot = Join-Path $TempDir "Assets\CosmosChimera\ModularObjects"

    Write-Host "[2/4] Syncing AG-00 Landmarks (25 LOD1s + 11 ToonScenery zero-texture heroes)..."
    $LmSrc = Join-Path $ModRoot "AG00_Landmarks"
    $LmModDst = Join-Path $WorldProps "landmarks_modular"
    $LmHeroDst = Join-Path $WorldProps "landmarks"
    if (Test-Path (Join-Path $LmSrc "modules")) {
        Copy-Item -Path (Join-Path $LmSrc "modules\*") -Destination (Join-Path $LmModDst "modules") -Recurse -Force
    }
    if (Test-Path (Join-Path $LmSrc "samples_toon")) {
        Copy-Item -Path (Join-Path $LmSrc "samples_toon\*.glb") -Destination $LmHeroDst -Force
    }

    Write-Host "[3/4] Syncing AG-01 Differentiated Crops (preserving 38 local high-detail flora_rocks GLBs)..."
    $CropSrcDir = Join-Path $ModRoot "AG01_FloraRocks\modules"
    $CropDstDir = Join-Path $WorldProps "crops"
    $CropFiles = @(Get-ChildItem -Path $CropSrcDir -Filter "crop_*.glb" -ErrorAction SilentlyContinue)
    if ($CropFiles.Count -eq 0) {
        throw "No crop_*.glb files found under $CropSrcDir"
    }
    foreach ($f in $CropFiles) {
        $dstName = $f.Name -replace "_stages\.glb$", ".glb"
        $dstPath = Join-Path $CropDstDir $dstName
        Copy-Item -Path $f.FullName -Destination $dstPath -Force
        Write-Host "  Updated crops\$dstName (from $($f.Name))"
    }

    Write-Host "[4/4] Syncing AG-02 10-Biome 3-Slot MPB Dungeon Walls..."
    $DwSrc = Join-Path $ModRoot "AG02_Settlements_Dungeons"
    Get-ChildItem -Path $DwSrc -Filter "dungeon_*.glb" -Recurse | ForEach-Object {
        Copy-Item -Path $_.FullName -Destination (Join-Path $WorldProps "dungeon_walls") -Force
    }

    Write-Host "DONE! Next step in Unity Editor: Menu -> COSMIMERA / Build Asset Override Table" -ForegroundColor Green
}
finally {
    if (Test-Path $TempDir) { Remove-Item -Path $TempDir -Recurse -Force }
}
