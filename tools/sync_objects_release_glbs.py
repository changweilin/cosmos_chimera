#!/usr/bin/env python3
"""Batch-extract and sync Cosmos Chimera Forge objects Release/ archives into Assets/_Project/Art/.

Covers all 7 modular split-stream tracks (AG-00 through AG-06) released under:
  G:\\我的雲端硬碟\\project\\cosmos_chimera_forge\\objects

Usage examples:
  python tools/sync_objects_release_glbs.py --dry-run --verify-sha256
  python tools/sync_objects_release_glbs.py --tracks AG-01 AG-04 --verify-sha256
  python tools/sync_objects_release_glbs.py --include-ag00-pbr --json-out sync_report.json
"""

from __future__ import annotations

import argparse
import hashlib
import json
import os
import shutil
import sys
import tarfile
import zipfile
from dataclasses import dataclass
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


SYNC_MANIFEST: tuple[SyncItem, ...] = (
    # AG-00 Landmarks
    SyncItem(
        track="AG-00",
        label="AG00_v9_lite",
        src_rel="objects_landmarks_modular/Release/ten_realms_v4_lite/AG00_v9_lite.zip",
        dst_rel="Assets/_Project/Art/WorldProps/landmarks_modular",
        kind="zip",
        sha256="31fbbe11708980afc869a523e9e741f0cfaab2974b34c03db0131fad32a6d65d",
    ),
    SyncItem(
        track="AG-00",
        label="AG00_PBR_modular",
        src_rel="objects_landmarks_modular/Release/PBR_modular.zip",
        dst_rel="Assets/_Project/Art/WorldProps/landmarks_modular_pbr_alt/modular",
        kind="zip",
        optional=True,
        pbr_only=True,
    ),
    SyncItem(
        track="AG-00",
        label="AG00_PBR_batched",
        src_rel="objects_landmarks_modular/Release/PBR_batched.zip",
        dst_rel="Assets/_Project/Art/WorldProps/landmarks_modular_pbr_alt/batched",
        kind="zip",
        optional=True,
        pbr_only=True,
    ),
    # AG-01 Flora & Rocks
    SyncItem(
        track="AG-01",
        label="AG01_FloraRocks_v12_Release",
        src_rel="objects_flora_rocks_modular/Release/AG01_FloraRocks_v12_Release.zip",
        dst_rel="Assets/_Project/Art/WorldProps/flora_rocks",
        kind="zip",
        sha256="2c8a6c024b2fdbb0480f3df55f160e1b751b71dc4e68f5f51c441455c8bee237",
    ),
    # AG-02 World Settlements
    SyncItem(
        track="AG-02",
        label="AG02_v13",
        src_rel="objects_world_settlements_modular/Release/AG02_v13.zip",
        dst_rel="Assets/_Project/Art/WorldProps/objects_world_settlements_modular",
        kind="zip",
    ),
    # AG-03 Gear & Tools
    SyncItem(
        track="AG-03",
        label="AG03_01_Weapons_v17",
        src_rel="objects_gear_tools_modular/Release/Gear_Modular_v17/AG03_01_Weapons_v17.tar.xz",
        dst_rel="Assets/_Project/Art/WorldProps/gear/Gear_Modular_v17",
        kind="tar.xz",
    ),
    SyncItem(
        track="AG-03",
        label="AG03_02_Shields_v17",
        src_rel="objects_gear_tools_modular/Release/Gear_Modular_v17/AG03_02_Shields_v17.tar.xz",
        dst_rel="Assets/_Project/Art/WorldProps/gear/Gear_Modular_v17",
        kind="tar.xz",
    ),
    SyncItem(
        track="AG-03",
        label="AG03_03_Armor_v17",
        src_rel="objects_gear_tools_modular/Release/Gear_Modular_v17/AG03_03_Armor_v17.tar.xz",
        dst_rel="Assets/_Project/Art/WorldProps/gear/Gear_Modular_v17",
        kind="tar.xz",
    ),
    SyncItem(
        track="AG-03",
        label="AG03_04_Accessories_v17",
        src_rel="objects_gear_tools_modular/Release/Gear_Modular_v17/AG03_04_Accessories_v17.tar.xz",
        dst_rel="Assets/_Project/Art/WorldProps/gear/Gear_Modular_v17",
        kind="tar.xz",
    ),
    SyncItem(
        track="AG-03",
        label="AG03_Tools_v12_Release",
        src_rel="objects_gear_tools_modular/Release/AG03_Tools_v12_Release.zip",
        dst_rel="Assets/_Project/Art/WorldProps/gear/tools_v12",
        kind="zip",
        sha256="0df66bf02eb711ec5c16ec07bcfbb219dbca32875f222748314d770b0105e8d7",
    ),
    # AG-04 Vehicles & Fleet
    SyncItem(
        track="AG-04",
        label="AG04_Vehicles_v12_Release",
        src_rel="objects_vehicles_fleet_modular/Release/AG04_Vehicles_v12_Release.zip",
        dst_rel="Assets/_Project/Art/WorldProps/vehicles",
        kind="zip",
        sha256="b80876d2a5753b895e6680385a441fe375e377df9a046129cb9aad16905afbfd",
    ),
    # AG-05 Props, Furniture & Crops
    SyncItem(
        track="AG-05",
        label="Aurora_Runtime",
        src_rel="objects_props_furniture_modular/Release/Aurora_Runtime.zip",
        dst_rel="Assets/_Project/Art/WorldProps/crops/aurora_runtime",
        kind="zip",
    ),
    SyncItem(
        track="AG-05",
        label="Aurora_Runtime_index",
        src_rel="objects_props_furniture_modular/Release/index.json",
        dst_rel="Assets/_Project/Art/WorldProps/crops/aurora_runtime/index.json",
        kind="file",
        optional=True,
    ),
    SyncItem(
        track="AG-05",
        label="AG05_PropsFurniture_v12_Release",
        src_rel="objects_props_furniture_modular/Release/AG05_PropsFurniture_v12_Release.zip",
        dst_rel="Assets/_Project/Art/WorldProps/props_furniture",
        kind="zip",
        sha256="e9b208563c4a897f3c238a3a76c5eb98f0eca1d3b73eb3a0f8753f5850763cf6",
    ),
    # AG-06 NPCs & Background Creatures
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
        label="BackgroundCreatures_v25.2_Merged_Release",
        src_rel="objects_npc_ecology_rules/Release/BackgroundCreatures_v25.2_Merged_Release.zip",
        dst_rel="Assets/_Project/Art/Creatures/background_v25_2",
        kind="zip",
        sha256="3abbd9af175d0a1e788373b5d55eb581cf105e51d2c6ce5cc5f0b6cd40e18847",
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


def compute_sha256(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as f:
        for chunk in iter(lambda: f.read(1024 * 1024), b""):
            h.update(chunk)
    return h.hexdigest()


def safe_resolve_member(dst_dir: Path, member_name: str) -> Optional[Path]:
    clean = member_name.replace("\\", "/").lstrip("/")
    if not clean or clean.endswith("/"):
        return None
    parts = [p for p in Path(clean).parts if p not in ("", ".")]
    if any(p == ".." for p in parts):
        raise ValueError(f"Unsafe archive member path traversal: {member_name}")
    target = (dst_dir / Path(*parts)).resolve()
    dst_resolved = dst_dir.resolve()
    if dst_resolved not in target.parents and target != dst_resolved:
        raise ValueError(f"Archive member escapes target root: {member_name}")
    return target


def should_skip_member(member_name: str, skip_solid_blob: bool) -> bool:
    base = Path(member_name.replace("\\", "/")).name.lower()
    if not base or base.startswith("._") or base == ".ds_store":
        return True
    # Never extract stray C# sources/projects into Assets/_Project/Art/ (breaks Unity compilation).
    if base.endswith((".cs", ".csproj", ".sln", ".asmdef")):
        return True
    if skip_solid_blob and base in SOLID_BLOB_CANOPY_GLB_NAMES:
        return True
    return False


def extract_zip(src: Path, dst_dir: Path, dry_run: bool, skip_solid_blob: bool) -> tuple[int, int]:
    extracted = 0
    skipped = 0
    with zipfile.ZipFile(src, "r") as zf:
        for info in zf.infolist():
            if info.is_dir():
                continue
            if should_skip_member(info.filename, skip_solid_blob):
                skipped += 1
                continue
            target = safe_resolve_member(dst_dir, info.filename)
            if target is None:
                continue
            if not dry_run:
                target.parent.mkdir(parents=True, exist_ok=True)
                with zf.open(info, "r") as src_stream, target.open("wb") as dst_stream:
                    shutil.copyfileobj(src_stream, dst_stream)
            extracted += 1
    return extracted, skipped


def extract_tar_xz(src: Path, dst_dir: Path, dry_run: bool, skip_solid_blob: bool) -> tuple[int, int]:
    extracted = 0
    skipped = 0
    with tarfile.open(src, "r:xz") as tf:
        for member in tf.getmembers():
            if not member.isfile():
                continue
            if should_skip_member(member.name, skip_solid_blob):
                skipped += 1
                continue
            target = safe_resolve_member(dst_dir, member.name)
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


def main(argv: Optional[list[str]] = None) -> int:
    parser = argparse.ArgumentParser(description="Sync Cosmos Chimera Forge objects Release/ GLBs into Unity Art/")
    parser.add_argument("--drive-root", type=Path, default=DEFAULT_DRIVE_ROOT, help="Local Google Drive objects/ directory")
    parser.add_argument("--repo-root", type=Path, default=DEFAULT_REPO_ROOT, help="Local cosmos_chimera Unity repo root")
    parser.add_argument("--tracks", nargs="*", help="Optional subset of tracks (e.g. AG-01 AG-04)")
    parser.add_argument("--include-ag00-pbr", action="store_true", help="Also sync optional AG-00 PBR_modular/PBR_batched archives")
    parser.add_argument("--include-solid-blob", action="store_true", help="Include the 15 VP-P1-16 solid-blob canopy GLBs (skipped by default)")
    parser.add_argument("--verify-sha256", action="store_true", help="Verify SHA-256 checksums for archives with pinned digests")
    parser.add_argument("--clean-target", action="store_true", help="Remove existing target directories before extracting")
    parser.add_argument("--dry-run", action="store_true", help="Inspect archives and report planned actions without writing files")
    parser.add_argument("--json-out", type=Path, help="Write structured JSON sync summary to this path")
    args = parser.parse_args(argv)

    items = select_items(args.tracks, args.include_ag00_pbr)
    skip_solid_blob = not args.include_solid_blob
    cleaned_dirs: set[Path] = set()
    report: list[dict[str, object]] = []
    errors = 0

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
            actual = compute_sha256(src)
            entry["sha256_actual"] = actual
            entry["sha256_expected"] = item.sha256
            if actual.lower() != item.sha256.lower():
                entry["status"] = "error_sha256_mismatch"
                errors += 1
                print(f"[ERROR]    {item.track} {item.label}: SHA-256 mismatch ({actual} != {item.sha256})", file=sys.stderr)
                report.append(entry)
                continue

        if args.clean_target and item.kind != "file" and dst not in cleaned_dirs:
            if not args.dry_run and dst.exists():
                shutil.rmtree(dst)
            cleaned_dirs.add(dst)

        try:
            if item.kind == "zip":
                extracted, skipped = extract_zip(src, dst, args.dry_run, skip_solid_blob)
            elif item.kind == "tar.xz":
                extracted, skipped = extract_tar_xz(src, dst, args.dry_run, skip_solid_blob)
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
