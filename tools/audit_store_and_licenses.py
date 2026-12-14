#!/usr/bin/env python3
"""Audit Steam store trilingual copy, tags/specs, and third-party license notices (SM-15 / P7-04).

Validates:
1. tools/steam/store_copy.json: trilingual (zh-TW / en / ja) completeness, short_description <= 300 chars,
   Steam tags & categories, Steam Deck 800p baseline, zero TODO/TBD placeholders.
2. docs/release/steam-store-copy.md: exists, synced with trilingual short descriptions, mentions Steam Deck 800p,
   zero TODO/TBD placeholders.
3. THIRD_PARTY_NOTICES.md: covers 100% of Packages/manifest.json and tools/requirements.txt packages plus font licenses,
   zero TODO/TBD placeholders.
4. Assets/_Project/Data/Copy/credits.json: trilingual titles/section keys, covers 100% of Packages/manifest.json,
   tools/requirements.txt, and font licenses, zero TODO/TBD placeholders.
"""

from __future__ import annotations

import argparse
import json
import re
import sys
from pathlib import Path
from typing import Any

REQUIRED_LOCALES = ("zh-TW", "en", "ja")
MAX_SHORT_DESC_CHARS = 300

_ASCII_PLACEHOLDER_RE = re.compile(r"\b(TODO|TBD|FIXME|PLACEHOLDER|XXX)\b", re.IGNORECASE)
_CJK_PLACEHOLDERS = ("待補", "待定", "文案待補", "台詞文案待補")


def find_placeholders(text: str) -> list[str]:
    """Return any forbidden placeholder tokens found in text."""
    hits: list[str] = []
    for match in _ASCII_PLACEHOLDER_RE.finditer(text):
        hits.append(match.group(0))
    for token in _CJK_PLACEHOLDERS:
        if token in text:
            hits.append(token)
    return hits


def _walk_strings(obj: Any, prefix: str = "") -> list[tuple[str, str]]:
    """Recursively collect (json_path, string_value) pairs."""
    items: list[tuple[str, str]] = []
    if isinstance(obj, str):
        items.append((prefix or "$", obj))
    elif isinstance(obj, dict):
        for k, v in obj.items():
            sub = f"{prefix}.{k}" if prefix else str(k)
            items.extend(_walk_strings(v, sub))
    elif isinstance(obj, list):
        for idx, v in enumerate(obj):
            sub = f"{prefix}[{idx}]"
            items.extend(_walk_strings(v, sub))
    return items


def parse_manifest_packages(manifest_path: Path) -> dict[str, str]:
    """Parse Unity Packages/manifest.json dependencies mapping."""
    data = json.loads(manifest_path.read_text(encoding="utf-8"))
    deps = data.get("dependencies", {})
    if not isinstance(deps, dict):
        raise ValueError(f"Invalid dependencies block in {manifest_path}")
    return {str(k): str(v) for k, v in deps.items()}


def parse_requirements_packages(req_path: Path) -> list[str]:
    """Parse package names from tools/requirements.txt."""
    packages: list[str] = []
    for raw in req_path.read_text(encoding="utf-8").splitlines():
        line = raw.split("#", 1)[0].strip()
        if not line or line.startswith("-"):
            continue
        match = re.match(r"^([A-Za-z0-9_.-]+)", line)
        if match:
            packages.append(match.group(1))
    return packages


def _check_trilingual_map(
    mapping: Any,
    field_path: str,
    errors: list[str],
    allow_list: bool = False,
) -> None:
    if not isinstance(mapping, dict):
        errors.append(f"{field_path}: expected trilingual object, got {type(mapping).__name__}")
        return
    missing = [loc for loc in REQUIRED_LOCALES if loc not in mapping]
    if missing:
        errors.append(f"{field_path}: missing locale keys {missing}")
        return
    if allow_list:
        counts = {}
        for loc in REQUIRED_LOCALES:
            val = mapping[loc]
            if not isinstance(val, list) or not val:
                errors.append(f"{field_path}.{loc}: must be a non-empty list")
                continue
            for idx, item in enumerate(val):
                if not isinstance(item, str) or not item.strip():
                    errors.append(f"{field_path}.{loc}[{idx}]: must be a non-empty string")
            counts[loc] = len(val)
        if len(set(counts.values())) > 1:
            errors.append(f"{field_path}: feature list lengths mismatch across locales {counts}")
    else:
        for loc in REQUIRED_LOCALES:
            val = mapping[loc]
            if not isinstance(val, str) or not val.strip():
                errors.append(f"{field_path}.{loc}: must be a non-empty string")


def run_audit(repo_root: Path) -> dict[str, Any]:
    """Run all SM-15 store copy and third-party license compliance checks."""
    repo_root = Path(repo_root)
    errors: list[str] = []
    warnings: list[str] = []

    manifest_path = repo_root / "Packages" / "manifest.json"
    req_path = repo_root / "tools" / "requirements.txt"
    store_json_path = repo_root / "tools" / "steam" / "store_copy.json"
    store_md_path = repo_root / "docs" / "release" / "steam-store-copy.md"
    notices_md_path = repo_root / "THIRD_PARTY_NOTICES.md"
    credits_json_path = repo_root / "Assets" / "_Project" / "Data" / "Copy" / "credits.json"

    manifest_pkgs: dict[str, str] = {}
    if manifest_path.is_file():
        manifest_pkgs = parse_manifest_packages(manifest_path)
    else:
        errors.append(f"Missing reference file: {manifest_path}")

    req_pkgs: list[str] = []
    if req_path.is_file():
        req_pkgs = parse_requirements_packages(req_path)
    else:
        errors.append(f"Missing reference file: {req_path}")

    short_desc_lengths: dict[str, int] = {}
    long_desc_lengths: dict[str, int] = {}
    store_data: dict[str, Any] | None = None

    # 1. Audit store_copy.json
    if not store_json_path.is_file():
        errors.append(f"Missing required file: {store_json_path}")
    else:
        try:
            store_data = json.loads(store_json_path.read_text(encoding="utf-8"))
        except json.JSONDecodeError as exc:
            errors.append(f"Invalid JSON in {store_json_path}: {exc}")

    if isinstance(store_data, dict):
        # Zero placeholders across all strings
        for path, text in _walk_strings(store_data):
            hits = find_placeholders(text)
            if hits:
                errors.append(f"store_copy.json:{path}: forbidden placeholder(s) {hits}")

        # Trilingual checks
        app_meta = store_data.get("app_metadata", {})
        _check_trilingual_map(app_meta.get("title"), "store_copy.app_metadata.title", errors)
        _check_trilingual_map(store_data.get("short_description"), "store_copy.short_description", errors)
        _check_trilingual_map(store_data.get("long_description"), "store_copy.long_description", errors)
        _check_trilingual_map(
            store_data.get("feature_highlights"),
            "store_copy.feature_highlights",
            errors,
            allow_list=True,
        )
        _check_trilingual_map(store_data.get("content_descriptors"), "store_copy.content_descriptors", errors)

        # Short description <= 300 chars strict check
        short_map = store_data.get("short_description", {})
        if isinstance(short_map, dict):
            for loc in REQUIRED_LOCALES:
                val = short_map.get(loc, "")
                if isinstance(val, str):
                    char_len = len(val)
                    short_desc_lengths[loc] = char_len
                    if char_len > MAX_SHORT_DESC_CHARS:
                        errors.append(
                            f"store_copy.short_description.{loc}: length {char_len} exceeds limit {MAX_SHORT_DESC_CHARS}"
                        )

        long_map = store_data.get("long_description", {})
        if isinstance(long_map, dict):
            for loc in REQUIRED_LOCALES:
                val = long_map.get(loc, "")
                if isinstance(val, str):
                    long_desc_lengths[loc] = len(val)

        # Steam tags trilingual check
        tags = store_data.get("steam_tags", {})
        if not isinstance(tags, dict):
            errors.append("store_copy.steam_tags: missing or invalid object")
        else:
            for group in ("genres", "primary_tags", "secondary_tags"):
                entries = tags.get(group)
                if not isinstance(entries, list) or not entries:
                    errors.append(f"store_copy.steam_tags.{group}: must be a non-empty list")
                    continue
                for idx, entry in enumerate(entries):
                    _check_trilingual_map(entry, f"store_copy.steam_tags.{group}[{idx}]", errors)
            cats = tags.get("store_categories")
            if not isinstance(cats, list) or not cats:
                errors.append("store_copy.steam_tags.store_categories: must be a non-empty list")

        # System requirements & Steam Deck 800p baseline
        sys_req = store_data.get("system_requirements", {})
        if not isinstance(sys_req, dict):
            errors.append("store_copy.system_requirements: missing or invalid object")
        else:
            for tier in ("minimum", "recommended", "steam_deck"):
                tier_obj = sys_req.get(tier)
                if not isinstance(tier_obj, dict):
                    errors.append(f"store_copy.system_requirements.{tier}: missing object")
                else:
                    _check_trilingual_map(
                        tier_obj.get("notes"), f"store_copy.system_requirements.{tier}.notes", errors
                    )
            deck = sys_req.get("steam_deck", {})
            if isinstance(deck, dict):
                deck_blob = json.dumps(deck, ensure_ascii=False)
                if "800p" not in deck_blob and "1280x800" not in deck_blob:
                    errors.append("store_copy.system_requirements.steam_deck: missing 800p / 1280x800 baseline")
                if "30" not in str(deck.get("framerate_target", "")):
                    errors.append("store_copy.system_requirements.steam_deck: missing 30 fps baseline target")

    # 2. Audit docs/release/steam-store-copy.md
    if not store_md_path.is_file():
        errors.append(f"Missing required file: {store_md_path}")
    else:
        md_text = store_md_path.read_text(encoding="utf-8")
        md_hits = find_placeholders(md_text)
        if md_hits:
            errors.append(f"steam-store-copy.md: forbidden placeholder(s) {md_hits}")
        if "800p" not in md_text:
            errors.append("steam-store-copy.md: missing Steam Deck 800p baseline reference")
        if isinstance(store_data, dict) and isinstance(store_data.get("short_description"), dict):
            for loc in REQUIRED_LOCALES:
                expected_short = store_data["short_description"].get(loc, "")
                if expected_short and expected_short not in md_text:
                    errors.append(f"steam-store-copy.md: missing exact {loc} short_description from store_copy.json")

    # 3. Audit THIRD_PARTY_NOTICES.md
    notices_manifest_covered = 0
    notices_req_covered = 0
    notices_missing_manifest: list[str] = []
    notices_missing_req: list[str] = []
    notices_has_fonts = False

    if not notices_md_path.is_file():
        errors.append(f"Missing required file: {notices_md_path}")
    else:
        notices_text = notices_md_path.read_text(encoding="utf-8")
        n_hits = find_placeholders(notices_text)
        if n_hits:
            errors.append(f"THIRD_PARTY_NOTICES.md: forbidden placeholder(s) {n_hits}")
        for pkg in manifest_pkgs:
            if pkg in notices_text:
                notices_manifest_covered += 1
            else:
                notices_missing_manifest.append(pkg)
        if notices_missing_manifest:
            errors.append(
                f"THIRD_PARTY_NOTICES.md: missing {len(notices_missing_manifest)} manifest.json package(s): "
                f"{notices_missing_manifest[:5]}"
            )
        for pkg in req_pkgs:
            if re.search(rf"\b{re.escape(pkg)}\b", notices_text):
                notices_req_covered += 1
            else:
                notices_missing_req.append(pkg)
        if notices_missing_req:
            errors.append(
                f"THIRD_PARTY_NOTICES.md: missing requirements.txt package(s): {notices_missing_req}"
            )
        notices_has_fonts = ("SIL OFL" in notices_text) and (
            "Liberation Sans" in notices_text or "Noto Sans CJK" in notices_text
        )
        if not notices_has_fonts:
            errors.append("THIRD_PARTY_NOTICES.md: missing font license notice (SIL OFL / Liberation Sans / Noto Sans CJK)")

    # 4. Audit Assets/_Project/Data/Copy/credits.json
    credits_manifest_covered = 0
    credits_req_covered = 0
    credits_missing_manifest: list[str] = []
    credits_missing_req: list[str] = []
    credits_font_count = 0

    if not credits_json_path.is_file():
        errors.append(f"Missing required file: {credits_json_path}")
    else:
        try:
            credits_data = json.loads(credits_json_path.read_text(encoding="utf-8"))
        except json.JSONDecodeError as exc:
            credits_data = None
            errors.append(f"Invalid JSON in {credits_json_path}: {exc}")

        if isinstance(credits_data, dict):
            for path, text in _walk_strings(credits_data):
                hits = find_placeholders(text)
                if hits:
                    errors.append(f"credits.json:{path}: forbidden placeholder(s) {hits}")

            _check_trilingual_map(credits_data.get("page_title"), "credits.page_title", errors)
            _check_trilingual_map(credits_data.get("page_subtitle"), "credits.page_subtitle", errors)
            _check_trilingual_map(credits_data.get("footer_notice"), "credits.footer_notice", errors)

            sections = credits_data.get("sections", [])
            if not isinstance(sections, list) or not sections:
                errors.append("credits.sections: must be a non-empty list")
                sections = []

            entry_by_id: dict[str, dict[str, Any]] = {}
            for idx, sec in enumerate(sections):
                if not isinstance(sec, dict):
                    errors.append(f"credits.sections[{idx}]: must be an object")
                    continue
                if not isinstance(sec.get("key"), str) or not sec["key"].strip():
                    errors.append(f"credits.sections[{idx}].key: must be a non-empty string")
                _check_trilingual_map(sec.get("title"), f"credits.sections[{idx}].title", errors)
                entries = sec.get("entries", [])
                if not isinstance(entries, list) or not entries:
                    errors.append(f"credits.sections[{idx}].entries: must be a non-empty list")
                    continue
                if sec.get("key") == "credits.section.fonts":
                    credits_font_count = len(entries)
                for e_idx, entry in enumerate(entries):
                    if isinstance(entry, dict) and isinstance(entry.get("id"), str):
                        entry_by_id[entry["id"]] = entry
                        if sec.get("key") != "credits.section.studio":
                            if not str(entry.get("license", "")).strip():
                                errors.append(f"credits.sections[{idx}].entries[{e_idx}]: missing license")

            for pkg in manifest_pkgs:
                if pkg in entry_by_id:
                    credits_manifest_covered += 1
                else:
                    credits_missing_manifest.append(pkg)
            if credits_missing_manifest:
                errors.append(
                    f"credits.json: missing {len(credits_missing_manifest)} manifest.json package(s): "
                    f"{credits_missing_manifest[:5]}"
                )

            for pkg in req_pkgs:
                if pkg in entry_by_id:
                    credits_req_covered += 1
                else:
                    credits_missing_req.append(pkg)
            if credits_missing_req:
                errors.append(f"credits.json: missing requirements.txt package(s): {credits_missing_req}")

            if credits_font_count == 0:
                errors.append("credits.json: missing font license entries under credits.section.fonts")

    passed = len(errors) == 0
    return {
        "task_id": "SM-15",
        "spec_ref": "P7-04",
        "passed": passed,
        "error_count": len(errors),
        "warning_count": len(warnings),
        "short_description_chars": short_desc_lengths,
        "short_description_limit": MAX_SHORT_DESC_CHARS,
        "long_description_chars": long_desc_lengths,
        "license_coverage": {
            "manifest_total": len(manifest_pkgs),
            "notices_manifest_covered": notices_manifest_covered,
            "credits_manifest_covered": credits_manifest_covered,
            "requirements_total": len(req_pkgs),
            "notices_requirements_covered": notices_req_covered,
            "credits_requirements_covered": credits_req_covered,
            "notices_has_fonts": notices_has_fonts,
            "credits_font_entries": credits_font_count,
        },
        "errors": errors,
        "warnings": warnings,
    }


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(
        description="Audit Cosmos Chimera Steam store trilingual copy and third-party license notices (SM-15)."
    )
    parser.add_argument(
        "--repo-root",
        type=Path,
        default=Path(__file__).resolve().parent.parent,
        help="Path to repository root (defaults to parent of tools/).",
    )
    parser.add_argument(
        "--strict",
        action="store_true",
        help="Exit non-zero on any error or warning.",
    )
    parser.add_argument(
        "--json",
        action="store_true",
        help="Print JSON report to stdout.",
    )
    parser.add_argument(
        "--output",
        type=Path,
        default=None,
        help="Optional path to write JSON audit report.",
    )
    args = parser.parse_args(argv)

    report = run_audit(args.repo_root)

    if args.output is not None:
        args.output.parent.mkdir(parents=True, exist_ok=True)
        args.output.write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")

    if args.json:
        print(json.dumps(report, ensure_ascii=False, indent=2))
    else:
        cov = report["license_coverage"]
        status = "PASS" if report["passed"] else "FAIL"
        print(
            f"[SM-15 Audit: {status}] short_desc_chars={report['short_description_chars']} "
            f"(limit<={report['short_description_limit']}) | "
            f"manifest={cov['notices_manifest_covered']}/{cov['manifest_total']} (notices), "
            f"{cov['credits_manifest_covered']}/{cov['manifest_total']} (credits) | "
            f"requirements={cov['notices_requirements_covered']}/{cov['requirements_total']} (notices), "
            f"{cov['credits_requirements_covered']}/{cov['requirements_total']} (credits) | "
            f"fonts={cov['credits_font_entries']} | errors={report['error_count']} warnings={report['warning_count']}"
        )
        for err in report["errors"]:
            print(f"  ERROR: {err}", file=sys.stderr)
        for warn in report["warnings"]:
            print(f"  WARN: {warn}", file=sys.stderr)

    if report["error_count"] > 0:
        return 1
    if args.strict and report["warning_count"] > 0:
        return 1
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
