#!/usr/bin/env python3
"""Pull ready-for-game Forge assets (P1-16-A3 split gauntlet + P5-12-A1 7/7 rev 86 VFX FBXs) into Unity Art/.

Usage:
  python tools/sync_ready_forge_assets.py --dry-run
  python tools/sync_ready_forge_assets.py --verify-sha256
"""

from __future__ import annotations

import argparse
import hashlib
import shutil
import sys
from pathlib import Path

DEFAULT_FORGE_ROOT = Path(r"G:\我的雲端硬碟\project\cosmos_chimera_forge")
DEFAULT_REPO_ROOT = Path(__file__).resolve().parent.parent

P5_12_A1_MOVES: tuple[str, ...] = (
    "light_photon_flash",
    "shadow_abyssal_shroud",
    "shadow_nightmare_cleave",
    "shadow_shade_dart",
    "shadow_twilight_phase",
    "thunder_draining_bolt",
    "wind_monsoon_domain",
)

PINNED_SHA256: dict[str, str] = {
    "moves/light_photon_flash/light_photon_flash_vfx.fbx": "c0c076800e02de3f39edafee2aca68f0684b11fa8f1132a6fd691c988be4a8b3",
    "moves/wind_monsoon_domain/wind_monsoon_domain_vfx.fbx": "c4ce09ac2454624ce38e13f772e82f4482cbc510e453d4de8438a48f527fc071",
}


def sha256_of(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as f:
        for chunk in iter(lambda: f.read(1024 * 1024), b""):
            h.update(chunk)
    return h.hexdigest()


def sync_file(src: Path, dst: Path, rel_key: str, dry_run: bool, verify_sha256: bool) -> bool:
    if not src.exists():
        print(f"[ERROR] Missing source: {src}", file=sys.stderr)
        return False
    expected = PINNED_SHA256.get(rel_key)
    if verify_sha256 and expected:
        actual = sha256_of(src)
        if actual.lower() != expected.lower():
            print(f"[ERROR] SHA-256 mismatch for {rel_key}: {actual} != {expected}", file=sys.stderr)
            return False
    if dry_run:
        print(f"[DRY-RUN] {rel_key} -> {dst}")
        return True
    dst.parent.mkdir(parents=True, exist_ok=True)
    shutil.copy2(src, dst)
    print(f"[SYNCED]  {rel_key} -> {dst}")
    return True


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description="Pull P1-16-A3 split gauntlet and P5-12-A1 7/7 rev 86 VFX FBXs.")
    parser.add_argument("--forge-root", type=Path, default=DEFAULT_FORGE_ROOT)
    parser.add_argument("--repo-root", type=Path, default=DEFAULT_REPO_ROOT)
    parser.add_argument("--dry-run", action="store_true")
    parser.add_argument("--verify-sha256", action="store_true")
    args = parser.parse_args(argv)

    ok = True
    # 1. P1-16-A3 split gauntlet GLB (Gauntlet_L / Gauntlet_R, imgs=0)
    ok &= sync_file(
        args.forge_root / "world_props/gear/gear_hands_gauntlet_pair.glb",
        args.repo_root / "Assets/_Project/Art/WorldProps/gear/gear_hands_gauntlet_pair.glb",
        "world_props/gear/gear_hands_gauntlet_pair.glb",
        args.dry_run,
        args.verify_sha256,
    )

    # 2. P5-12-A1 7/7 rev 86 VFX FBXs + specs + manifests
    for move_id in P5_12_A1_MOVES:
        for suffix in ("_vfx.fbx", "_spec.json", "_manifest.json"):
            rel_key = f"moves/{move_id}/{move_id}{suffix}"
            ok &= sync_file(
                args.forge_root / rel_key,
                args.repo_root / f"Assets/_Project/Art/VFX/Moves/{move_id}/{move_id}{suffix}",
                rel_key,
                args.dry_run,
                args.verify_sha256,
            )

    return 0 if ok else 1


if __name__ == "__main__":
    raise SystemExit(main())
