#!/usr/bin/env python3
"""Semantic Versioning (SemVer) validation and synchronized version bump tool (SM-23 / P7-05).

Pure Python (zero Unity dependency). Validates and synchronizes version strings across:
- VERSION (plain-text canonical SemVer file at repo root)
- ProjectSettings/ProjectSettings.asset (`bundleVersion: <semver>`) if present
- tools/steam/store_copy.json (`app_metadata.release_version` or top-level `version` if present)
- CHANGELOG.md latest released heading (`## [X.Y.Z] - YYYY-MM-DD`, checked in consistency mode)

Supports `--check`, `--set <VERSION>`, `--bump {major,minor,patch}`, `--prerelease`,
`--clear-prerelease`, `--dry-run`, `--expected-tag`, and `--json-out`.
"""

from __future__ import annotations

import argparse
import dataclasses
import json
import re
import sys
from pathlib import Path
from typing import Any

# Official SemVer 2.0.0 grammar (MAJOR.MINOR.PATCH[-prerelease][+build])
SEMVER_RE = re.compile(
    r"^(?P<major>0|[1-9]\d*)\."
    r"(?P<minor>0|[1-9]\d*)\."
    r"(?P<patch>0|[1-9]\d*)"
    r"(?:-(?P<prerelease>(?:0|[1-9]\d*|\d*[a-zA-Z-][0-9a-zA-Z-]*)"
    r"(?:\.(?:0|[1-9]\d*|\d*[a-zA-Z-][0-9a-zA-Z-]*))*))?"
    r"(?:\+(?P<build>[0-9a-zA-Z-]+(?:\.[0-9a-zA-Z-]+)*))?$"
)

PRERELEASE_RE = re.compile(
    r"^(?:0|[1-9]\d*|\d*[a-zA-Z-][0-9a-zA-Z-]*)"
    r"(?:\.(?:0|[1-9]\d*|\d*[a-zA-Z-][0-9a-zA-Z-]*))*$"
)

BUNDLE_VERSION_RE = re.compile(r"^([ \t]*bundleVersion:[ \t]*)([^\r\n]+?)([ \t]*\r?\n?)$", re.MULTILINE)
CHANGELOG_RELEASE_RE = re.compile(r"^##\s+\[([^\]]+)\](?:\s+-\s+(\d{4}-\d{2}-\d{2}))?", re.MULTILINE)


@dataclasses.dataclass(frozen=True)
class SemVer:
    major: int
    minor: int
    patch: int
    prerelease: str | None = None
    build: str | None = None

    def __str__(self) -> str:
        base = f"{self.major}.{self.minor}.{self.patch}"
        if self.prerelease:
            base += f"-{self.prerelease}"
        if self.build:
            base += f"+{self.build}"
        return base

    def core(self) -> tuple[int, int, int]:
        return (self.major, self.minor, self.patch)


def normalize_tag(version_or_tag: str) -> str:
    """Strip optional leading 'v' or 'refs/tags/v' prefix from a version/tag string."""
    raw = version_or_tag.strip()
    if raw.startswith("refs/tags/"):
        raw = raw[len("refs/tags/") :]
    if raw.startswith(("v", "V")):
        raw = raw[1:]
    return raw


def parse_semver(text: str, allow_v_prefix: bool = False) -> SemVer:
    """Parse a SemVer 2.0.0 string, raising ValueError if invalid."""
    raw = normalize_tag(text) if allow_v_prefix else text.strip()
    match = SEMVER_RE.fullmatch(raw)
    if not match:
        raise ValueError(f"Invalid SemVer string: {text!r}")
    return SemVer(
        major=int(match.group("major")),
        minor=int(match.group("minor")),
        patch=int(match.group("patch")),
        prerelease=match.group("prerelease"),
        build=match.group("build"),
    )


def is_valid_semver(text: str, allow_v_prefix: bool = False) -> bool:
    try:
        parse_semver(text, allow_v_prefix=allow_v_prefix)
        return True
    except ValueError:
        return False


def bump_semver(
    current: SemVer,
    part: str | None = None,
    prerelease: str | None = None,
    clear_prerelease: bool = False,
) -> SemVer:
    """Compute the next SemVer given bump part and/or prerelease options."""
    major, minor, patch = current.major, current.minor, current.patch
    next_pre = current.prerelease

    if part == "major":
        major += 1
        minor = 0
        patch = 0
        next_pre = None
    elif part == "minor":
        minor += 1
        patch = 0
        next_pre = None
    elif part == "patch":
        patch += 1
        next_pre = None
    elif part is not None:
        raise ValueError(f"Unsupported bump part: {part!r} (expected major, minor, or patch)")

    if clear_prerelease:
        next_pre = None
    if prerelease is not None:
        pre_clean = prerelease.strip()
        if not pre_clean or not PRERELEASE_RE.fullmatch(pre_clean):
            raise ValueError(f"Invalid SemVer prerelease identifier: {prerelease!r}")
        next_pre = pre_clean

    return SemVer(major=major, minor=minor, patch=patch, prerelease=next_pre, build=None)


def read_version_file(path: Path) -> str | None:
    if not path.is_file():
        return None
    for line in path.read_text(encoding="utf-8").splitlines():
        stripped = line.strip()
        if stripped and not stripped.startswith("#"):
            return stripped
    return ""


def read_unity_bundle_version(path: Path) -> str | None:
    if not path.is_file():
        return None
    text = path.read_text(encoding="utf-8", errors="replace")
    match = BUNDLE_VERSION_RE.search(text)
    if not match:
        return None
    return match.group(2).strip().strip("'\"")


def read_store_copy_version(path: Path) -> str | None:
    if not path.is_file():
        return None
    try:
        data = json.loads(path.read_text(encoding="utf-8"))
    except json.JSONDecodeError:
        return None
    if not isinstance(data, dict):
        return None
    app_meta = data.get("app_metadata")
    if isinstance(app_meta, dict) and isinstance(app_meta.get("release_version"), str):
        return app_meta["release_version"].strip()
    if isinstance(data.get("release_version"), str):
        return data["release_version"].strip()
    return None


def read_changelog_latest_version(path: Path) -> str | None:
    if not path.is_file():
        return None
    text = path.read_text(encoding="utf-8")
    for match in CHANGELOG_RELEASE_RE.finditer(text):
        label = match.group(1).strip()
        if label.lower() == "unreleased":
            continue
        return normalize_tag(label)
    return None


def discover_version_sources(repo_root: Path) -> dict[str, dict[str, Any]]:
    """Inspect all known version-bearing files under repo_root."""
    root = Path(repo_root)
    sources: dict[str, dict[str, Any]] = {}

    version_path = root / "VERSION"
    if version_path.is_file():
        val = read_version_file(version_path)
        sources["VERSION"] = {
            "path": "VERSION",
            "version": val,
            "valid_semver": bool(val and is_valid_semver(val)),
            "writable": True,
        }

    project_settings = root / "ProjectSettings" / "ProjectSettings.asset"
    if project_settings.is_file():
        val = read_unity_bundle_version(project_settings)
        if val is not None:
            sources["ProjectSettings/ProjectSettings.asset"] = {
                "path": "ProjectSettings/ProjectSettings.asset",
                "version": val,
                "valid_semver": is_valid_semver(val),
                "writable": True,
            }

    store_copy = root / "tools" / "steam" / "store_copy.json"
    if store_copy.is_file():
        val = read_store_copy_version(store_copy)
        if val is not None:
            sources["tools/steam/store_copy.json"] = {
                "path": "tools/steam/store_copy.json",
                "version": val,
                "valid_semver": is_valid_semver(val),
                "writable": True,
            }

    changelog = root / "CHANGELOG.md"
    if changelog.is_file():
        val = read_changelog_latest_version(changelog)
        if val is not None:
            sources["CHANGELOG.md"] = {
                "path": "CHANGELOG.md",
                "version": val,
                "valid_semver": is_valid_semver(val),
                "writable": False,
            }

    return sources


def check_version_consistency(
    repo_root: Path,
    expected_tag: str | None = None,
) -> dict[str, Any]:
    """Verify SemVer validity and consistency across discovered repo version sources."""
    root = Path(repo_root)
    sources = discover_version_sources(root)
    errors: list[str] = []
    warnings: list[str] = []

    if not sources:
        warnings.append(
            "No version source files found (checked VERSION, ProjectSettings/ProjectSettings.asset, "
            "tools/steam/store_copy.json, CHANGELOG.md)."
        )

    observed: dict[str, str] = {}
    for name, info in sources.items():
        ver = info["version"]
        if not ver or not info["valid_semver"]:
            errors.append(f"{name}: invalid SemVer value {ver!r}")
        else:
            observed[name] = str(parse_semver(ver))

    distinct_versions = sorted(set(observed.values()))
    if len(distinct_versions) > 1:
        detail = ", ".join(f"{k}={v}" for k, v in sorted(observed.items()))
        errors.append(f"Version mismatch across files: {detail}")

    normalized_expected: str | None = None
    if expected_tag:
        try:
            normalized_expected = str(parse_semver(expected_tag, allow_v_prefix=True))
        except ValueError as exc:
            errors.append(f"Invalid expected tag {expected_tag!r}: {exc}")
        else:
            if distinct_versions and distinct_versions != [normalized_expected]:
                errors.append(
                    f"Expected release tag {expected_tag!r} ({normalized_expected}) does not match "
                    f"repository version(s) {distinct_versions}"
                )
            elif not distinct_versions:
                warnings.append(
                    f"Expected release tag {expected_tag!r} ({normalized_expected}) provided, "
                    "but no repository version file was found to compare against."
                )

    canonical_version = distinct_versions[0] if len(distinct_versions) == 1 else (
        normalized_expected if not distinct_versions else None
    )

    return {
        "passed": len(errors) == 0,
        "canonical_version": canonical_version,
        "expected_tag": expected_tag,
        "sources": sources,
        "distinct_versions": distinct_versions,
        "errors": errors,
        "warnings": warnings,
    }


def apply_version_bump(
    repo_root: Path,
    target_version: SemVer,
    dry_run: bool = False,
    create_version_file: bool = True,
) -> dict[str, Any]:
    """Synchronize target_version across VERSION and any present writable version files."""
    root = Path(repo_root)
    new_str = str(target_version)
    changes: list[dict[str, Any]] = []

    # 1. VERSION file
    version_path = root / "VERSION"
    old_ver = read_version_file(version_path)
    if version_path.is_file() or create_version_file:
        action = "create" if not version_path.is_file() else ("unchanged" if old_ver == new_str else "update")
        changes.append({
            "path": "VERSION",
            "action": action,
            "before": old_ver,
            "after": new_str,
        })
        if not dry_run and action != "unchanged":
            version_path.write_text(f"{new_str}\n", encoding="utf-8")

    # 2. ProjectSettings/ProjectSettings.asset
    project_settings = root / "ProjectSettings" / "ProjectSettings.asset"
    if project_settings.is_file():
        raw_bytes = project_settings.read_bytes()
        text = raw_bytes.decode("utf-8", errors="replace")
        match = BUNDLE_VERSION_RE.search(text)
        if match:
            old_bundle = match.group(2).strip().strip("'\"")
            action = "unchanged" if old_bundle == new_str else "update"
            changes.append({
                "path": "ProjectSettings/ProjectSettings.asset",
                "action": action,
                "before": old_bundle,
                "after": new_str,
            })
            if not dry_run and action == "update":
                updated = BUNDLE_VERSION_RE.sub(rf"\g<1>{new_str}\g<3>", text, count=1)
                project_settings.write_text(updated, encoding="utf-8", newline="")

    # 3. tools/steam/store_copy.json (only if it explicitly carries release_version)
    store_copy = root / "tools" / "steam" / "store_copy.json"
    if store_copy.is_file():
        old_store_ver = read_store_copy_version(store_copy)
        if old_store_ver is not None:
            action = "unchanged" if old_store_ver == new_str else "update"
            changes.append({
                "path": "tools/steam/store_copy.json",
                "action": action,
                "before": old_store_ver,
                "after": new_str,
            })
            if not dry_run and action == "update":
                data = json.loads(store_copy.read_text(encoding="utf-8"))
                if isinstance(data.get("app_metadata"), dict) and "release_version" in data["app_metadata"]:
                    data["app_metadata"]["release_version"] = new_str
                elif "release_version" in data:
                    data["release_version"] = new_str
                store_copy.write_text(json.dumps(data, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")

    return {
        "target_version": new_str,
        "dry_run": dry_run,
        "changes": changes,
    }


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(
        description="SemVer validation and synchronized version bump utility for Cosmos Chimera (SM-23)."
    )
    parser.add_argument(
        "--repo-root",
        type=Path,
        default=Path(__file__).resolve().parent.parent.parent,
        help="Repository root directory.",
    )
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument(
        "--check",
        action="store_true",
        help="Validate SemVer format and cross-file version consistency without modifying files.",
    )
    mode.add_argument(
        "--set",
        dest="set_version",
        type=str,
        default=None,
        help="Set an explicit SemVer version (e.g. 1.0.0 or 1.0.0-rc.1).",
    )
    mode.add_argument(
        "--bump",
        choices=("major", "minor", "patch"),
        default=None,
        help="Bump current repository version by major, minor, or patch.",
    )
    parser.add_argument(
        "--prerelease",
        type=str,
        default=None,
        help="Attach or replace prerelease identifier (e.g. rc.1, beta.2).",
    )
    parser.add_argument(
        "--clear-prerelease",
        action="store_true",
        help="Remove prerelease identifier when bumping or promoting to stable.",
    )
    parser.add_argument(
        "--expected-tag",
        type=str,
        default=None,
        help="Optional Git tag (e.g. v1.0.0) to verify against repository version in --check mode.",
    )
    parser.add_argument(
        "--dry-run",
        action="store_true",
        help="Preview planned version updates without writing files.",
    )
    parser.add_argument(
        "--json",
        action="store_true",
        help="Print JSON output to stdout.",
    )
    parser.add_argument(
        "--json-out",
        type=Path,
        default=None,
        help="Write JSON output to the specified path.",
    )
    args = parser.parse_args(argv)

    repo_root = args.repo_root.resolve()

    if args.check or (args.set_version is None and args.bump is None and args.prerelease is None and not args.clear_prerelease):
        result = check_version_consistency(repo_root, expected_tag=args.expected_tag)
        if args.json_out:
            args.json_out.parent.mkdir(parents=True, exist_ok=True)
            args.json_out.write_text(json.dumps(result, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        if args.json:
            print(json.dumps(result, ensure_ascii=False, indent=2))
        else:
            status = "PASS" if result["passed"] else "FAIL"
            print(f"[bump_version --check: {status}] canonical={result['canonical_version']} sources={len(result['sources'])}")
            for err in result["errors"]:
                print(f"  ERROR: {err}", file=sys.stderr)
            for warn in result["warnings"]:
                print(f"  WARN: {warn}", file=sys.stderr)
        return 0 if result["passed"] else 1

    try:
        if args.set_version is not None:
            target = parse_semver(args.set_version, allow_v_prefix=True)
            if args.prerelease is not None or args.clear_prerelease:
                target = bump_semver(target, part=None, prerelease=args.prerelease, clear_prerelease=args.clear_prerelease)
        else:
            check = check_version_consistency(repo_root)
            if not check["passed"]:
                print(f"error: cannot bump from inconsistent version state: {check['errors']}", file=sys.stderr)
                return 1
            current_str = check["canonical_version"] or "0.0.0"
            current = parse_semver(current_str)
            target = bump_semver(
                current,
                part=args.bump,
                prerelease=args.prerelease,
                clear_prerelease=args.clear_prerelease,
            )
    except ValueError as exc:
        print(f"error: {exc}", file=sys.stderr)
        return 2

    result = apply_version_bump(repo_root, target, dry_run=args.dry_run)
    if args.json_out:
        args.json_out.parent.mkdir(parents=True, exist_ok=True)
        args.json_out.write_text(json.dumps(result, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    if args.json:
        print(json.dumps(result, ensure_ascii=False, indent=2))
    else:
        tag = "DRY-RUN" if args.dry_run else "APPLIED"
        print(f"[bump_version: {tag}] target={result['target_version']}")
        for item in result["changes"]:
            print(f"  {item['action']:9s} {item['path']}: {item['before']!r} -> {item['after']!r}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
