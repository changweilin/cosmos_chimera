#!/usr/bin/env python3
"""Batch-upgrade P5-05 (30 cuisine + 30 batch_07) VFX FBXs to rev 86 via moves/fbx74_vfx_exporter.py.

Usage:
  python tools/upgrade_p5_05_vfx_rev86.py --dry-run
  python tools/upgrade_p5_05_vfx_rev86.py
"""

from __future__ import annotations

import argparse
import hashlib
import importlib.util
import json
import shutil
import sys
import tempfile
from datetime import datetime, timezone
from pathlib import Path
from typing import Any

DEFAULT_FORGE_ROOT = Path(r"G:\我的雲端硬碟\project\cosmos_chimera_forge")
DEFAULT_BACKUP_ROOT = Path(
    r"G:\我的雲端硬碟\project\cosmos_chimera_forge backup\rev88_p5_05_vfx_archive_20261230"
)
DEFAULT_REPO_ROOT = Path(__file__).resolve().parent.parent

P5_05_CUISINE_MOVES: tuple[str, ...] = (
    "fire_cui_cook_fire_prep",
    "fire_cui_cook_fire_infuse",
    "fire_cui_cook_fire_feast",
    "earth_cui_produce_milk_prep",
    "earth_cui_produce_milk_infuse",
    "earth_cui_produce_milk_feast",
    "water_cui_fishing_prep",
    "water_cui_fishing_infuse",
    "water_cui_fishing_feast",
    "wood_cui_forage_berries_prep",
    "wood_cui_forage_berries_infuse",
    "wood_cui_forage_berries_feast",
    "earth_cui_harvest_crops_prep",
    "earth_cui_harvest_crops_infuse",
    "earth_cui_harvest_crops_feast",
    "shadow_cui_forage_fungi_prep",
    "shadow_cui_forage_fungi_infuse",
    "shadow_cui_forage_fungi_feast",
    "ice_cui_freeze_prep_prep",
    "ice_cui_freeze_prep_infuse",
    "ice_cui_freeze_prep_feast",
    "wood_cui_ferment_cure_prep",
    "wood_cui_ferment_cure_infuse",
    "wood_cui_ferment_cure_feast",
    "wind_cui_smoke_dry_prep",
    "wind_cui_smoke_dry_infuse",
    "wind_cui_smoke_dry_feast",
    "ice_cui_chill_brew_prep",
    "ice_cui_chill_brew_infuse",
    "ice_cui_chill_brew_feast",
)

P5_05_BATCH_07_MOVES: tuple[str, ...] = (
    "metal_rivet_shatter",
    "metal_aegis_temper",
    "metal_overclock_rend",
    "wood_burl_bastion",
    "wood_resin_snare_shot",
    "wood_heartwood_pulse",
    "water_kelp_salve",
    "water_pressure_shear",
    "water_abyssal_undertow",
    "fire_kiln_overheat",
    "fire_thermite_lunge",
    "fire_concussive_flare",
    "earth_bedrock_brace",
    "earth_obsidian_shard_slash",
    "earth_tectonic_anvil_field",
    "ice_glaze_focus",
    "ice_serrated_icicle_sweep",
    "ice_cryo_shatter_nova",
    "wind_slipstream_assist",
    "wind_razor_crosswind",
    "wind_barometric_collapse",
    "thunder_capacitor_prime",
    "thunder_fulgurite_pierce",
    "thunder_arc_disruptor",
    "light_halo_purge_ward",
    "light_prism_saber",
    "light_solstice_beam_lance",
    "shadow_veil_clarity",
    "shadow_reaper_feint",
    "shadow_abyss_blood_pact",
)


def sha256_of(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as f:
        for chunk in iter(lambda: f.read(1024 * 1024), b""):
            h.update(chunk)
    return h.hexdigest()


def load_exporter(exporter_path: Path) -> Any:
    if not exporter_path.exists():
        raise FileNotFoundError(f"Missing rev 86 exporter: {exporter_path}")
    spec = importlib.util.spec_from_file_location("fbx74_vfx_exporter", exporter_path)
    if spec is None or spec.loader is None:
        raise RuntimeError(f"Unable to load module spec from {exporter_path}")
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


def upgrade_move(
    exporter: Any,
    forge_root: Path,
    backup_root: Path,
    batch: str,
    move_id: str,
    dry_run: bool,
) -> dict[str, Any]:
    move_dir = forge_root / "moves" / move_id
    fbx_path = move_dir / f"{move_id}_vfx.fbx"
    manifest_path = move_dir / f"{move_id}_manifest.json"
    record: dict[str, Any] = {"batch": batch, "move_id": move_id}

    if not fbx_path.exists():
        record["status"] = "missing_fbx"
        return record

    pre = exporter.validate_fbx74_file(str(fbx_path), require_single_node_attribute=True)
    record["pre_valid"] = bool(pre.get("valid"))
    record["pre_bytes"] = fbx_path.stat().st_size

    if record["pre_valid"]:
        record["status"] = "already_valid"
        record["sha256"] = sha256_of(fbx_path)
        return record

    if dry_run:
        record["status"] = "needs_upgrade"
        record["failed_checks"] = [k for k, v in pre.items() if isinstance(v, bool) and not v]
        return record

    backup_root.mkdir(parents=True, exist_ok=True)
    fbx_backup = backup_root / f"{move_id}_vfx_pre_rev86.fbx"
    if not fbx_backup.exists():
        shutil.copy2(fbx_path, fbx_backup)

    with tempfile.TemporaryDirectory() as tmpdir:
        tmp_out = Path(tmpdir) / fbx_path.name
        upgrade_info = exporter.upgrade_fbx74_rev80(str(fbx_path), str(tmp_out))
        post = exporter.validate_fbx74_file(str(tmp_out), require_single_node_attribute=True)
        if not post.get("valid"):
            record["status"] = "upgrade_failed"
            record["post_failed_checks"] = [k for k, v in post.items() if isinstance(v, bool) and not v]
            return record
        shutil.copy2(tmp_out, fbx_path)

    record["post_valid"] = True
    record["post_bytes"] = fbx_path.stat().st_size
    record["footer_bytes"] = post.get("footer_bytes")
    record["node_attribute_count"] = post.get("node_attribute_count")
    record["sha256"] = sha256_of(fbx_path)
    record["applied_fixes"] = upgrade_info.get("applied_fixes", []) if isinstance(upgrade_info, dict) else []

    if manifest_path.exists():
        mf_backup = backup_root / f"{move_id}_manifest_pre_rev86.json"
        if not mf_backup.exists():
            shutil.copy2(manifest_path, mf_backup)
        try:
            mf = json.loads(manifest_path.read_text(encoding="utf-8"))
        except json.JSONDecodeError:
            mf = {}
        if isinstance(mf, dict):
            mf["fbx_bytes"] = record["post_bytes"]
            if record["footer_bytes"] is not None:
                mf["footer_bytes"] = record["footer_bytes"]
            if record["node_attribute_count"] is not None:
                mf["node_attribute_count"] = record["node_attribute_count"]
            mf["fbx_sha256"] = record["sha256"]
            mf["fbx_rev86_valid"] = True
            mf["rev86_upgraded_at"] = datetime.now(timezone.utc).isoformat()
            manifest_path.write_text(json.dumps(mf, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
            record["manifest_updated"] = True

    record["status"] = "upgraded"
    return record


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description="Upgrade all 60 P5-05 VFX FBXs to rev 86.")
    parser.add_argument("--forge-root", type=Path, default=DEFAULT_FORGE_ROOT)
    parser.add_argument("--backup-root", type=Path, default=DEFAULT_BACKUP_ROOT)
    parser.add_argument(
        "--report",
        type=Path,
        default=DEFAULT_REPO_ROOT / "Logs" / "upgrade_p5_05_vfx_rev86_report.json",
    )
    parser.add_argument("--dry-run", action="store_true")
    args = parser.parse_args(argv)

    exporter = load_exporter(args.forge_root / "moves" / "fbx74_vfx_exporter.py")
    all_moves = [("p5_05_cuisine", m) for m in P5_05_CUISINE_MOVES] + [
        ("p5_05_moves_batch_07", m) for m in P5_05_BATCH_07_MOVES
    ]

    results: list[dict[str, Any]] = []
    errors = 0
    for batch, move_id in all_moves:
        rec = upgrade_move(exporter, args.forge_root, args.backup_root, batch, move_id, args.dry_run)
        results.append(rec)
        status = rec["status"]
        if status in ("missing_fbx", "upgrade_failed"):
            errors += 1
        print(f"[{status.upper():14s}] {batch}/{move_id}")

    summary = {
        "generated_at": datetime.now(timezone.utc).isoformat(),
        "dry_run": args.dry_run,
        "total": len(results),
        "upgraded": sum(1 for r in results if r["status"] == "upgraded"),
        "already_valid": sum(1 for r in results if r["status"] == "already_valid"),
        "needs_upgrade": sum(1 for r in results if r["status"] == "needs_upgrade"),
        "errors": errors,
        "results": results,
    }
    if not args.dry_run:
        args.report.parent.mkdir(parents=True, exist_ok=True)
        args.report.write_text(json.dumps(summary, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        print(f"\nReport written to: {args.report}")

    print(
        f"Summary: total={summary['total']} upgraded={summary['upgraded']} "
        f"already_valid={summary['already_valid']} needs_upgrade={summary['needs_upgrade']} errors={errors}"
    )
    return 0 if errors == 0 else 1


if __name__ == "__main__":
    raise SystemExit(main())
