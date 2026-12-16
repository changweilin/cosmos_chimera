#!/usr/bin/env python3
"""Atomic release packager for COSMIMERA Windows x64 Client & Dedicated Server (P7-05 / P7-12).

Pre: player/server build directory exists with required executable; version is valid SemVer.
Post: produces an immutable, verified `.zip` archive and `.zip.sha256` checksum under output dir,
      embedding `build-info.json` and `SHA256SUMS.txt`, or fails cleanly without stranding artifacts.
Side effects: reads build directory and optional repo metadata; writes staged & published package files.
"""

from __future__ import annotations

import argparse
import datetime as dt
import hashlib
import json
import os
import shutil
import stat
import subprocess
import sys
import tempfile
import zipfile
from pathlib import Path
from typing import Any

_THIS_DIR = Path(__file__).resolve().parent
if str(_THIS_DIR) not in sys.path:
    sys.path.insert(0, str(_THIS_DIR))

import bump_version  # noqa: E402

TARGET_SPECS: dict[str, dict[str, Any]] = {
    "win64-client": {
        "required_any": ("Cosmimera.exe", "CosmosChimera.exe"),
        "platform": "Windows x64",
        "kind": "client",
        "suffix": "win64",
    },
    "linux64-server": {
        "required_any": ("CosmimeraServer.x86_64", "CosmosChimeraServer.x86_64", "CosmosChimeraServer"),
        "platform": "Linux x64",
        "kind": "dedicated-server",
        "suffix": "linux64-server",
    },
    "win64-server": {
        "required_any": ("CosmimeraServer.exe", "CosmosChimeraServer.exe"),
        "platform": "Windows x64",
        "kind": "dedicated-server",
        "suffix": "win64-server",
    },
}

EXCLUDED_DIR_SUFFIXES = ("_DoNotShip", "_ButDontShipItWithYourGame")


def _is_junction(path: Path) -> bool:
    if hasattr(path, "is_junction"):
        return bool(path.is_junction())
    if os.name == "nt":
        try:
            if not path.is_symlink():
                attrs = getattr(os.lstat(path), "st_file_attributes", 0)
                return bool(attrs & getattr(stat, "FILE_ATTRIBUTE_REPARSE_POINT", 0x400))
        except OSError:
            return False
    return False


def sha256_file(path: Path) -> str:
    """Return lowercase SHA-256 hex digest of a file."""
    with path.open("rb") as fh:
        return hashlib.file_digest(fh, "sha256").hexdigest()


def _git_head(repo_root: Path) -> str:
    try:
        return subprocess.check_output(
            ["git", "rev-parse", "HEAD"],
            cwd=str(repo_root),
            text=True,
            stderr=subprocess.DEVNULL,
        ).strip()
    except Exception:
        return "unknown"


def _unity_version(repo_root: Path) -> str:
    pv = repo_root / "ProjectSettings" / "ProjectVersion.txt"
    if pv.is_file():
        for line in pv.read_text(encoding="utf-8").splitlines():
            if line.startswith("m_EditorVersion:"):
                return line.split(":", 1)[1].strip()
    return "unknown"


def package_release(
    build_dir: Path,
    output_dir: Path,
    target: str,
    version: str,
    repo_root: Path | None = None,
    overwrite: bool = False,
) -> Path:
    """Package a built player or dedicated server into an immutable verified ZIP + SHA256."""
    if target not in TARGET_SPECS:
        raise ValueError(f"Unsupported target: {target!r} (expected one of {sorted(TARGET_SPECS)})")

    sv = bump_version.parse_semver(version, allow_v_prefix=True)
    clean_version = str(sv)
    spec = TARGET_SPECS[target]

    build_dir = build_dir.resolve()
    output_dir = output_dir.resolve()
    if not build_dir.is_dir():
        raise FileNotFoundError(f"Build directory does not exist: {build_dir}")

    package_name = f"COSMIMERA-{clean_version}-{spec['suffix']}"
    archive = output_dir / f"{package_name}.zip"
    checksum = output_dir / f"{package_name}.zip.sha256"

    if not overwrite and (archive.exists() or checksum.exists()):
        raise FileExistsError(f"Refusing to overwrite existing release archive: {archive}")

    files: list[tuple[Path, str]] = []
    for path in sorted(build_dir.rglob("*")):
        rel = path.relative_to(build_dir)
        if any(part.endswith(EXCLUDED_DIR_SUFFIXES) for part in rel.parts):
            continue
        if path.is_symlink() or _is_junction(path):
            raise ValueError(f"Build directory contains symlink/junction: {rel.as_posix()}")
        if path.is_file():
            files.append((path, rel.as_posix()))

    if not files:
        raise ValueError(f"Build directory is empty after filtering: {build_dir}")

    rel_names = {rel for _, rel in files}
    top_names = {Path(rel).name for rel in rel_names}
    required_any: tuple[str, ...] = spec["required_any"]
    if not any(req in rel_names or req in top_names for req in required_any):
        raise ValueError(
            f"Missing required executable for {target}; expected one of {required_any} in {build_dir}"
        )

    reserved = {"build-info.json", "SHA256SUMS.txt"}
    lowered = [rel.casefold() for _, rel in files]
    if len(lowered) != len(set(lowered)) or (set(lowered) & {r.casefold() for r in reserved}):
        raise ValueError("Duplicate or reserved filename encountered in build directory")

    # Include server runbook & example config for dedicated server packages if repo_root is provided.
    extra_attachments: list[tuple[Path, str]] = []
    if repo_root is not None and spec["kind"] == "dedicated-server":
        ds_dir = repo_root / "tools" / "dedicated-server"
        for fname in ("README.md", "server.cfg.example", "run-linux-server.sh"):
            candidate = ds_dir / fname
            if candidate.is_file() and fname.casefold() not in set(lowered):
                extra_attachments.append((candidate, fname))

    info: dict[str, Any] = {
        "product": "COSMIMERA",
        "version": clean_version,
        "target": target,
        "platform": spec["platform"],
        "kind": spec["kind"],
        "package_name": package_name,
        "packaged_at_utc": dt.datetime.now(dt.timezone.utc).isoformat(),
        "file_count": len(files) + len(extra_attachments),
    }
    if repo_root is not None:
        info["git_commit"] = _git_head(repo_root)
        info["unity_version"] = _unity_version(repo_root)

    output_dir.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(prefix=".release-pkg-", dir=output_dir) as tmp:
        staging = Path(tmp) / package_name
        staging.mkdir()

        for src, rel in files + extra_attachments:
            dst = staging / rel
            dst.parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(src, dst)

        (staging / "build-info.json").write_text(json.dumps(info, indent=2) + "\n", encoding="utf-8")

        hashes = {
            p.relative_to(staging).as_posix(): sha256_file(p)
            for p in sorted(staging.rglob("*"))
            if p.is_file()
        }
        (staging / "SHA256SUMS.txt").write_text(
            "".join(f"{digest}  {rel}\n" for rel, digest in hashes.items()),
            encoding="utf-8",
        )

        staged_zip = Path(tmp) / archive.name
        with zipfile.ZipFile(staged_zip, "w", zipfile.ZIP_DEFLATED, compresslevel=6) as zf:
            for p in sorted(staging.rglob("*")):
                if p.is_file():
                    zf.write(p, f"{package_name}/{p.relative_to(staging).as_posix()}")

        with zipfile.ZipFile(staged_zip, "r") as zf:
            if zf.testzip() is not None:
                raise ValueError("ZIP CRC integrity check failed")
            if len(zf.namelist()) != len(hashes) + 1:
                raise ValueError("ZIP entry count mismatch")
            for rel, expected in hashes.items():
                actual = hashlib.sha256(zf.read(f"{package_name}/{rel}")).hexdigest()
                if actual != expected:
                    raise ValueError(f"ZIP payload checksum mismatch: {rel}")

        zip_digest = sha256_file(staged_zip)

        # Atomic reservation + publish with rollback on failure (P7-05a pattern).
        if overwrite:
            archive.unlink(missing_ok=True)
            checksum.unlink(missing_ok=True)

        reserved_checksum = False
        try:
            with checksum.open("x", encoding="utf-8") as fh:
                reserved_checksum = True
                fh.write(f"{zip_digest}  {archive.name}\n")
            staged_zip.rename(archive)
        except BaseException:
            if archive.exists():
                archive.unlink(missing_ok=True)
            if reserved_checksum:
                checksum.unlink(missing_ok=True)
            raise

    return archive


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description="Package COSMIMERA release build into verified ZIP + SHA256")
    parser.add_argument("--build-dir", type=Path, required=True, help="Directory containing built player/server")
    parser.add_argument("--output-dir", type=Path, required=True, help="Destination directory for ZIP + SHA256")
    parser.add_argument("--target", choices=sorted(TARGET_SPECS), required=True, help="Build target kind")
    parser.add_argument("--version", type=str, default=None, help="SemVer string (defaults to repo VERSION file)")
    parser.add_argument("--repo-root", type=Path, default=Path("."), help="Repository root for metadata")
    parser.add_argument("--overwrite", action="store_true", help="Replace existing archive of the same version")
    args = parser.parse_args(argv)

    repo_root = args.repo_root.resolve()
    version = args.version
    if not version:
        vfile = repo_root / "VERSION"
        if vfile.is_file():
            version = vfile.read_text(encoding="utf-8").strip()
        else:
            version = bump_version.check_version_consistency(repo_root).get("canonical_version") or "0.1.0"

    archive = package_release(
        build_dir=args.build_dir,
        output_dir=args.output_dir,
        target=args.target,
        version=version,
        repo_root=repo_root,
        overwrite=args.overwrite,
    )
    print(f"[package_release] Created {archive} (+ {archive.name}.sha256)")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
