#!/usr/bin/env python3
"""Batch-extract and sync Cosmos Chimera Forge objects Release/ archives into Assets/_Project/Art/.

Covers all 7 modular split-stream tracks (AG-00 through AG-06) released under:
  G:\\我的雲端硬碟\\project\\cosmos_chimera_forge\\objects

Usage examples:
  python tools/sync_objects_release_glbs.py --dry-run --verify-sha256
  python tools/sync_objects_release_glbs.py --tracks AG-02 AG-04 --verify-sha256
  python tools/sync_objects_release_glbs.py --include-ag00-pbr --json-out Logs/sync_objects_release_report.json
"""

from __future__ import annotations

import argparse
import hashlib
import json
import shutil
import sys
import tarfile
import zipfile
from dataclasses import dataclass, replace
from pathlib import Path
from typing import Iterable, Optional

DEFAULT_DRIVE_ROOT = Path(r"G:\我的雲端硬碟\project\cosmos_chimera_forge\objects")
DEFAULT_REPO_ROOT = Path(__file__).resolve().parent.parent

# Mirrors AssetOverrideTableBuilder.SolidBlobCanopyGlbNames (VP-P1-16).
SOLID_BLOB_CANOPY_GLB_NAMES = {
    "tree_temperate_oak.glb",
    "tree_pine_snow.glb",
    "tree_rainforest_banyan.glb",
    "tree_crystal_willow.glb",
    "tree_desert_baobab.glb",
    "bush_flowering_cluster.glb",
    "bush_flowering_cluster_lod1.glb",
    "landmark_world_banyan_pillar.glb",
    "landmark_world_banyan_pillar_lod1.glb",
    "landmark_world_banyan_pillar_core.glb",
    "landmark_world_banyan_pillar_core_lod1.glb",
    "crop_volt_citrus.glb",
    "crop_ember_pepper.glb",
    "crop_frost_berry.glb",
    "crop_gale_tea.glb",
}


@dataclass(frozen=True)
class SyncItem:
    track: str
    label: str
    src_rel: str
    dst_rel: str
    kind: str  # "zip" | "tar.xz" | "file"
    sha256: Optional[str] = None
    optional: bool = False
    pbr_only: bool = False
    strip_prefix: Optional[str] = None
    include_exact: Optional[tuple[str, ...]] = None


SYNC_MANIFEST: tuple[SyncItem, ...] = (
    # AG-00 Landmarks (4.2 Core: standard glTF 2.0 + PNG, avoids EXT_texture_webp)
    SyncItem(
        track="AG-00",
        label="AG00_4.2_Core_Modules",
        src_rel="objects_landmarks_modular/Release/AG00_4.2_Release/AG00_4.2_Core.tar.xz",
        dst_rel="Assets/_Project/Art/WorldProps/landmarks_modular",
        kind="tar.xz",
        sha256="0e4c374ad7ca5e156836af9ac67db00d6810699bba618b10a455c3789bcef908",
        strip_prefix="AG00_4.2_Core/AG00/Assets/CosmosChimera/ModularObjects/AG00_Landmarks/",
    ),
    SyncItem(
        track="AG-00",
        label="AG00_4.2_Core_Meta",
        src_rel="objects_landmarks_modular/Release/AG00_4.2_Release/AG00_4.2_Core.tar.xz",
        dst_rel="Assets/_Project/Art/WorldProps/landmarks_modular",
        kind="tar.xz",
        sha256="0e4c374ad7ca5e156836af9ac67db00d6810699bba618b10a455c3789bcef908",
        strip_prefix="AG00_4.2_Core/AG00/",
        include_exact=(
            "AG00_4.2_Core/AG00/README.md",
            "AG00_4.2_Core/AG00/era_wings.json",
            "AG00_4.2_Core/AG00/manifest.json",
        ),
    ),
    SyncItem(
        track="AG-00",
        label="AG00_4.2_Core_Optional",
        src_rel="objects_landmarks_modular/Release/AG00_4.2_Release/AG00_4.2_Core.tar.xz",
        dst_rel="Assets/_Project/Art/WorldProps/landmarks_modular/Optional",
        kind="tar.xz",
        sha256="0e4c374ad7ca5e156836af9ac67db00d6810699bba618b10a455c3789bcef908",
        strip_prefix="AG00_4.2_Core/AG00/Optional/Assets/CosmosChimera/ModularObjects/",
    ),
    SyncItem(
        track="AG-00",
        label="AG00_4.2_Core_PBR_batched",
        src_rel="objects_landmarks_modular/Release/AG00_4.2_Release/AG00_4.2_Core.tar.xz",
        dst_rel="Assets/_Project/Art/WorldProps/landmarks_modular_pbr_alt/batched",
        kind="tar.xz",
        sha256="0e4c374ad7ca5e156836af9ac67db00d6810699bba618b10a455c3789bcef908",
        strip_prefix="AG00_4.2_Core/batched/",
        optional=True,
        pbr_only=True,
    ),
    SyncItem(
        track="AG-00",
        label="AG00_4.2_Core_PBR_samples",
        src_rel="objects_landmarks_modular/Release/AG00_4.2_Release/AG00_4.2_Core.tar.xz",
        dst_rel="Assets/_Project/Art/WorldProps/landmarks_modular_pbr_alt/samples",
        kind="tar.xz",
        sha256="0e4c374ad7ca5e156836af9ac67db00d6810699bba618b10a455c3789bcef908",
        strip_prefix="AG00_4.2_Core/samples/",
        optional=True,
        pbr_only=True,
    ),
    # AG-01 Flora & Rocks (unchanged at v12)
    SyncItem(
        track="AG-01",
        label="AG01_FloraRocks_v12_Release",
        src_rel="objects_flora_rocks_modular/Release/AG01_FloraRocks_v12_Release.zip",
        dst_rel="Assets/_Project/Art/WorldProps/flora_rocks",
        kind="zip",
        sha256="2c8a6c024b2fdbb0480f3df55f160e1b751b71dc4e68f5f51c441455c8bee237",
    ),
    # AG-02 World Settlements (V14 Ultra, EXT_meshopt_compression + KHR_mesh_quantization)
    SyncItem(
        track="AG-02",
        label="AG02_Settlements_v2026.12.31_Core",
        src_rel="objects_world_settlements_modular/Release/AG02_Settlements_v2026.12.31_Core.zip",
        dst_rel="Assets/_Project/Art/WorldProps/objects_world_settlements_modular",
        kind="zip",
        sha256="5238c0ab3a0bdaf4310982b157d79a435d7fbee590c0bce7fdd4b5e45d5fb418",
    ),
    # AG-03 Gear & Tools (R1 Micro, EXT_meshopt_compression + KHR_mesh_quantization)
    SyncItem(
        track="AG-03",
        label="AG03_Gear_Modular_v17_R1_Micro",
        src_rel="objects_gear_tools_modular/Release/AG03_R1_Micro_v2026.12.31/AG03_Micro_GLB.zip",
        dst_rel="Assets/_Project/Art/WorldProps/gear/Gear_Modular_v17",
        kind="zip",
        sha256="2d1d52d51309fa95e7226722d710b85d958f6eba980e8acdf750e8c5f9e365d6",
        strip_prefix="AG03_GearTools/Gear_Modular_v17/",
    ),
    SyncItem(
        track="AG-03",
        label="AG03_Tools_v12_R1_Micro",
        src_rel="objects_gear_tools_modular/Release/AG03_R1_Micro_v2026.12.31/AG03_Micro_GLB.zip",
        dst_rel="Assets/_Project/Art/WorldProps/gear/tools_v12",
        kind="zip",
        sha256="2d1d52d51309fa95e7226722d710b85d958f6eba980e8acdf750e8c5f9e365d6",
        strip_prefix="AG03_Tools_v12/",
    ),
    # AG-04 Vehicles & Fleet (v13 Micro Meshopt)
    SyncItem(
        track="AG-04",
        label="AG04_v13_Micro_Meshopt",
        src_rel="objects_vehicles_fleet_modular/Release/AG04_v13_Micro_Meshopt.zip",
        dst_rel="Assets/_Project/Art/WorldProps/vehicles",
        kind="zip",
        sha256="6dd95a96c2219baedfbe4f44db59ef7470599aaf9adc7c503a2fb8d8e1d09b3d",
    ),
    # AG-05 Props, Furniture & Crops (Visual 1 Standard GLB)
    SyncItem(
        track="AG-05",
        label="AG05_Visual_Harvest",
        src_rel="objects_props_furniture_modular/Release/AG05_PropsFurniture_v2026.12.31_Release/AG05_Visual_GLB.tar.xz",
        dst_rel="Assets/_Project/Art/WorldProps/crops/aurora_runtime",
        kind="tar.xz",
        sha256="3e101aca3a25bebff36f14231221888a9041aaceeb7856dbebc65efd8e19d49a",
        strip_prefix="Harvest/",
    ),
    SyncItem(
        track="AG-05",
        label="AG05_Visual_Props_Main",
        src_rel="objects_props_furniture_modular/Release/AG05_PropsFurniture_v2026.12.31_Release/AG05_Visual_GLB.tar.xz",
        dst_rel="Assets/_Project/Art/WorldProps/props_furniture",
        kind="tar.xz",
        sha256="3e101aca3a25bebff36f14231221888a9041aaceeb7856dbebc65efd8e19d49a",
        strip_prefix="Props/",
    ),
    SyncItem(
        track="AG-05",
        label="AG05_Visual_Props_Tier0",
        src_rel="objects_props_furniture_modular/Release/AG05_PropsFurniture_v2026.12.31_Release/AG05_Visual_GLB.tar.xz",
        dst_rel="Assets/_Project/Art/WorldProps/props_furniture/Tier0",
        kind="tar.xz",
        sha256="3e101aca3a25bebff36f14231221888a9041aaceeb7856dbebc65efd8e19d49a",
        strip_prefix="Tier0/",
    ),
    SyncItem(
        track="AG-05",
        label="AG05_Visual_Props_Tier1",
        src_rel="objects_props_furniture_modular/Release/AG05_PropsFurniture_v2026.12.31_Release/AG05_Visual_GLB.tar.xz",
        dst_rel="Assets/_Project/Art/WorldProps/props_furniture/Tier1",
        kind="tar.xz",
        sha256="3e101aca3a25bebff36f14231221888a9041aaceeb7856dbebc65efd8e19d49a",
        strip_prefix="Tier1/",
    ),
    SyncItem(
        track="AG-05",
        label="AG05_Visual_Props_Index",
        src_rel="objects_props_furniture_modular/Release/AG05_PropsFurniture_v2026.12.31_Release/AG05_Visual_GLB.tar.xz",
        dst_rel="Assets/_Project/Art/WorldProps/props_furniture",
        kind="tar.xz",
        sha256="3e101aca3a25bebff36f14231221888a9041aaceeb7856dbebc65efd8e19d49a",
        include_exact=("props_index.json",),
    ),
    # AG-06 NPCs & Background Creatures (Lite 3 Native3, KHR_mesh_quantization)
    SyncItem(
        track="AG-06",
        label="NPC_Modular_v18",
        src_rel="objects_npc_ecology_rules/Release/NPC_Modular_v18.zip",
        dst_rel="Assets/_Project/Art/NPC/npc_modular_v18",
        kind="zip",
    ),
    SyncItem(
        track="AG-06",
        label="NPC_Unity_30_v18",
        src_rel="objects_npc_ecology_rules/Release/NPC_Unity_30_v18.zip",
        dst_rel="Assets/_Project/Art/NPC/npc_unity_30_v18",
        kind="zip",
    ),
    SyncItem(
        track="AG-06",
        label="AG06_Native3_Lite3",
        src_rel="objects_npc_ecology_rules/Release/BackgroundCreatures_Lite3_Release/AG06_Native3.zip",
        dst_rel="Assets/_Project/Art/Creatures/background_lite3",
        kind="zip",
        sha256="333255be535765b501e79e48c2c65abd0ea3944908211dc336855c817e0262fc",
    ),
    SyncItem(
        track="AG-06",
        label="AG06_NpcArchetypes_v12_Release",
        src_rel="objects_npc_ecology_rules/Release/AG06_NpcArchetypes_v12_Release.zip",
        dst_rel="Assets/_Project/Art/WorldProps/npc_archetypes",
        kind="zip",
        sha256="ac43c9fb1e9e6c33dd6083a7c9c9257618540e0056a6758413d8a364c6c9bf42",
    ),
)

# Stale directories/files replaced by the 2026-12-31 / 2027-01-01 releases.
LEGACY_CLEANUP_PATHS: dict[str, tuple[str, ...]] = {
    "AG-00": (
        "Assets/_Project/Art/WorldProps/landmarks_modular/Assets",
        "Assets/_Project/Art/WorldProps/landmarks_modular/Assets.meta",
        "Assets/_Project/Art/WorldProps/landmarks_modular/Optional",
        "Assets/_Project/Art/WorldProps/landmarks_modular/Optional.meta",
    ),
    "AG-06": (
        "Assets/_Project/Art/Creatures/background_v25_2",
        "Assets/_Project/Art/Creatures/background_v25_2.meta",
    ),
}

# Target roots safe to clean completely when --clean-target is passed (excludes flora_rocks root!).
CLEAN_SAFE_TARGETS: set[str] = {
    "Assets/_Project/Art/WorldProps/objects_world_settlements_modular",
    "Assets/_Project/Art/WorldProps/gear/Gear_Modular_v17",
    "Assets/_Project/Art/WorldProps/gear/tools_v12",
    "Assets/_Project/Art/WorldProps/vehicles",
    "Assets/_Project/Art/WorldProps/crops/aurora_runtime",
    "Assets/_Project/Art/WorldProps/props_furniture",
    "Assets/_Project/Art/Creatures/background_lite3",
}


def compute_sha256(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as f:
        for chunk in iter(lambda: f.read(1024 * 1024), b""):
            h.update(chunk)
    return h.hexdigest()


def normalize_member(raw_name: str) -> str:
    clean = raw_name.replace("\\", "/")
    while clean.startswith("./"):
        clean = clean[2:]
    return clean.lstrip("/")


def map_member_relpath(raw_name: str, item: SyncItem) -> Optional[str]:
    clean = normalize_member(raw_name)
    if not clean or clean.endswith("/"):
        return None
    if item.include_exact is not None and clean not in item.include_exact:
        return None
    if item.strip_prefix:
        if not clean.startswith(item.strip_prefix):
            return None
        clean = clean[len(item.strip_prefix):]
    if not clean:
        return None
    return clean


def safe_resolve_member(dst_dir: Path, member_rel: str) -> Optional[Path]:
    parts = [p for p in Path(member_rel).parts if p not in ("", ".")]
    if not parts:
        return None
    if any(p == ".." for p in parts):
        raise ValueError(f"Unsafe archive member path traversal: {member_rel}")
    target = (dst_dir / Path(*parts)).resolve()
    dst_resolved = dst_dir.resolve()
    if dst_resolved not in target.parents and target != dst_resolved:
        raise ValueError(f"Archive member escapes target root: {member_rel}")
    return target


def should_skip_member(member_rel: str, skip_solid_blob: bool) -> bool:
    base = Path(member_rel.replace("\\", "/")).name.lower()
    if not base or base.startswith("._") or base == ".ds_store":
        return True
    # Never extract stray C# sources/projects into Assets/_Project/Art/ (breaks Unity compilation).
    if base.endswith((".cs", ".csproj", ".sln", ".asmdef")):
        return True
    if skip_solid_blob and base in SOLID_BLOB_CANOPY_GLB_NAMES:
        return True
    return False


def extract_zip(src: Path, dst_dir: Path, item: SyncItem, dry_run: bool, skip_solid_blob: bool) -> tuple[int, int]:
    extracted = 0
    skipped = 0
    with zipfile.ZipFile(src, "r") as zf:
        for info in zf.infolist():
            if info.is_dir():
                continue
            rel = map_member_relpath(info.filename, item)
            if rel is None:
                continue
            if should_skip_member(rel, skip_solid_blob):
                skipped += 1
                continue
            target = safe_resolve_member(dst_dir, rel)
            if target is None:
                continue
            if not dry_run:
                target.parent.mkdir(parents=True, exist_ok=True)
                with zf.open(info, "r") as src_stream, target.open("wb") as dst_stream:
                    shutil.copyfileobj(src_stream, dst_stream)
            extracted += 1
    return extracted, skipped


def extract_tar_xz(src: Path, dst_dir: Path, item: SyncItem, dry_run: bool, skip_solid_blob: bool) -> tuple[int, int]:
    extracted = 0
    skipped = 0
    with tarfile.open(src, "r:xz") as tf:
        for member in tf.getmembers():
            if not member.isfile():
                continue
            rel = map_member_relpath(member.name, item)
            if rel is None:
                continue
            if should_skip_member(rel, skip_solid_blob):
                skipped += 1
                continue
            target = safe_resolve_member(dst_dir, rel)
            if target is None:
                continue
            if not dry_run:
                target.parent.mkdir(parents=True, exist_ok=True)
                src_stream = tf.extractfile(member)
                if src_stream is None:
                    continue
                with src_stream, target.open("wb") as dst_stream:
                    shutil.copyfileobj(src_stream, dst_stream)
            extracted += 1
    return extracted, skipped


def select_items(tracks: Optional[Iterable[str]], include_ag00_pbr: bool) -> list[SyncItem]:
    track_set = {t.upper() for t in tracks} if tracks else None
    out: list[SyncItem] = []
    for item in SYNC_MANIFEST:
        if item.pbr_only and not include_ag00_pbr:
            continue
        if track_set is not None and item.track.upper() not in track_set:
            continue
        out.append(item)
    return out


def remove_legacy_paths(repo_root: Path, tracks: set[str], dry_run: bool) -> None:
    for track in sorted(tracks):
        for rel in LEGACY_CLEANUP_PATHS.get(track, ()):
            path = repo_root / Path(rel)
            if not path.exists():
                continue
            if dry_run:
                print(f"[DRY-RUN] CLEAN legacy {rel}")
                continue
            if path.is_dir():
                shutil.rmtree(path)
            else:
                path.unlink()
            print(f"[CLEAN]   removed legacy {rel}")


def main(argv: Optional[list[str]] = None) -> int:
    parser = argparse.ArgumentParser(description="Sync Cosmos Chimera Forge objects Release/ GLBs into Unity Art/")
    parser.add_argument("--drive-root", type=Path, default=DEFAULT_DRIVE_ROOT, help="Local Google Drive objects/ directory")
    parser.add_argument("--repo-root", type=Path, default=DEFAULT_REPO_ROOT, help="Local cosmos_chimera Unity repo root")
    parser.add_argument("--tracks", nargs="*", help="Optional subset of tracks (e.g. AG-01 AG-04)")
    parser.add_argument("--ag01-v13", action="store_true", help="Use the AG-01 v13 review archive instead of the v12 release")
    parser.add_argument("--include-ag00-pbr", action="store_true", help="Also sync optional AG-00 Core PBR batched/samples")
    parser.add_argument("--include-solid-blob", action="store_true", help="Include the 15 VP-P1-16 solid-blob canopy GLBs (skipped by default)")
    parser.add_argument("--verify-sha256", action="store_true", help="Verify SHA-256 checksums for archives with pinned digests")
    parser.add_argument("--clean-target", action="store_true", help="Remove existing safe target directories before extracting")
    parser.add_argument("--skip-legacy-cleanup", action="store_true", help="Keep superseded legacy folders (e.g. background_v25_2)")
    parser.add_argument("--dry-run", action="store_true", help="Inspect archives and report planned actions without writing files")
    parser.add_argument("--json-out", type=Path, help="Write structured JSON sync summary to this path")
    args = parser.parse_args(argv)

    items = select_items(args.tracks, args.include_ag00_pbr)
    if args.ag01_v13:
        items = [
            replace(it, label="AG01_FloraRocks_v13_Review",
                    src_rel="objects_flora_rocks_modular/Review_v13/AG01_FloraRocks_v13_Review.zip",
                    sha256="4505cadc45b0d86afef1d8d1f1d0bc4cd051c4b251e374a5e137ace7fe700a78")
            if it.track == "AG-01" else it for it in items
        ]
    selected_tracks = {it.track.upper() for it in items}
    skip_solid_blob = not args.include_solid_blob
    sha_cache: dict[Path, str] = {}
    cleaned_dirs: set[Path] = set()
    report: list[dict[str, object]] = []
    errors = 0

    if not args.skip_legacy_cleanup:
        remove_legacy_paths(args.repo_root, selected_tracks, args.dry_run)

    for item in items:
        src = args.drive_root / Path(item.src_rel)
        dst = args.repo_root / Path(item.dst_rel)
        entry: dict[str, object] = {
            "track": item.track,
            "label": item.label,
            "src": str(src),
            "dst": str(dst),
            "status": "pending",
            "extracted": 0,
            "skipped": 0,
        }

        if not src.exists():
            if item.optional:
                entry["status"] = "skipped_optional_missing"
                print(f"[SKIP-OPT] {item.track} {item.label}: not found ({src})")
            else:
                entry["status"] = "error_missing"
                errors += 1
                print(f"[ERROR]    {item.track} {item.label}: missing ({src})", file=sys.stderr)
            report.append(entry)
            continue

        if args.verify_sha256 and item.sha256:
            actual = sha_cache.get(src)
            if actual is None:
                actual = compute_sha256(src)
                sha_cache[src] = actual
            entry["sha256_actual"] = actual
            entry["sha256_expected"] = item.sha256
            if actual.lower() != item.sha256.lower():
                entry["status"] = "error_sha256_mismatch"
                errors += 1
                print(f"[ERROR]    {item.track} {item.label}: SHA-256 mismatch ({actual} != {item.sha256})", file=sys.stderr)
                report.append(entry)
                continue

        if args.clean_target and item.kind != "file" and item.dst_rel in CLEAN_SAFE_TARGETS and dst not in cleaned_dirs:
            if not args.dry_run and dst.exists():
                shutil.rmtree(dst)
            cleaned_dirs.add(dst)

        try:
            if item.kind == "zip":
                extracted, skipped = extract_zip(src, dst, item, args.dry_run, skip_solid_blob)
            elif item.kind == "tar.xz":
                extracted, skipped = extract_tar_xz(src, dst, item, args.dry_run, skip_solid_blob)
            elif item.kind == "file":
                if not args.dry_run:
                    dst.parent.mkdir(parents=True, exist_ok=True)
                    shutil.copy2(src, dst)
                extracted, skipped = 1, 0
            else:
                raise ValueError(f"Unsupported kind: {item.kind}")

            entry["status"] = "dry_run_ok" if args.dry_run else "synced"
            entry["extracted"] = extracted
            entry["skipped"] = skipped
            mode = "DRY-RUN" if args.dry_run else "SYNCED "
            print(f"[{mode}]  {item.track} {item.label}: {extracted} file(s), {skipped} skipped -> {item.dst_rel}")
        except Exception as exc:  # noqa: BLE001
            entry["status"] = f"error: {exc}"
            errors += 1
            print(f"[ERROR]    {item.track} {item.label}: {exc}", file=sys.stderr)

        report.append(entry)

    if args.json_out:
        args.json_out.parent.mkdir(parents=True, exist_ok=True)
        args.json_out.write_text(json.dumps({"errors": errors, "items": report}, indent=2, ensure_ascii=False), encoding="utf-8")

    print(f"Summary: {len(report)} item(s) processed, {errors} error(s).")
    return 1 if errors else 0


if __name__ == "__main__":
    raise SystemExit(main())
