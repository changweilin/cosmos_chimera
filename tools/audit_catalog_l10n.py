#!/usr/bin/env python3
"""Trilingual (zh-TW / en / ja) localization & retired-ID audit tool for Data/_catalog/.

Usage (from repository root):
    python3 tools/audit_catalog_l10n.py \
        --catalog Data/_catalog \
        --retired-ids Data/retired-ids.txt \
        --json-out catalog_l10n_audit_report.json \
        --md-out CATALOG_L10N_AUDIT_SUMMARY.md

Pure Python 3 standard library only (zero external dependencies).
"""
from __future__ import annotations

import argparse
import json
import re
import sys
from collections import Counter, defaultdict
from dataclasses import asdict, dataclass
from datetime import datetime, timezone
from pathlib import Path
from typing import Any

REPO_ROOT = Path(__file__).resolve().parents[1]
SCHEMA_VERSION = "1.1.0"

L10N_CATEGORY_FILENAMES: dict[str, str] = {
    "creatures": "creatures",
    "moves": "moves",
    "relations": "relations",
    "character_links": "characters",
}

LOCALES: tuple[str, ...] = ("zh-TW", "en", "ja")

LOCALE_ALIASES: dict[str, tuple[str, ...]] = {
    "zh-TW": ("zh-TW", "zh_TW", "zh-Hant", "zh_Hant", "zh", "zh-hant", "zh-tw"),
    "en": ("en", "en-US", "en_US", "en-GB", "en_GB"),
    "ja": ("ja", "ja-JP", "ja_JP", "jp"),
}

LOCALE_SUFFIXES: dict[str, tuple[str, ...]] = {
    "zh-TW": ("_zh_tw", "_zh_hant", "_zh", "_zh-TW", "_zh-Hant"),
    "en": ("_en", "_en_us", "_en-US"),
    "ja": ("_ja", "_ja_jp", "_ja-JP", "_jp"),
}

PLACEHOLDER_PATTERNS: tuple[re.Pattern[str], ...] = (
    re.compile(r"\b(TODO|TBD|FIXME|WIP|XXX|PLACEHOLDER)\b", re.IGNORECASE),
    re.compile(r"(待補|待定|未定|暫定|佔位)"),
    re.compile(r"\?{3,}"),
)


@dataclass(frozen=True)
class AuditIssue:
    code: str
    severity: str  # "error" | "warning" | "info"
    category: str
    file: str
    record_id: str
    field: str
    locale: str  # "zh-TW" | "en" | "ja" | "all"
    pointer: str
    message: str
    sample_value: str = ""


def load_retired_ids(retired_ids_path: Path | None) -> set[str]:
    """Load retired IDs from Data/retired-ids.txt (ignoring # comments and blank lines)."""
    retired: set[str] = set()
    if retired_ids_path is None or not retired_ids_path.exists():
        return retired
    for raw_line in retired_ids_path.read_text(encoding="utf-8").splitlines():
        cleaned = raw_line.split("#", 1)[0].strip()
        if cleaned:
            retired.add(cleaned)
    return retired


def detect_placeholder(text: str) -> str | None:
    """Return matched placeholder token if text contains TODO/TBD/待補/etc., else None."""
    for pattern in PLACEHOLDER_PATTERNS:
        m = pattern.search(text)
        if m:
            return m.group(0)
    return None


def _extract_from_locale_map(mapping: Any, locale: str) -> str | None:
    if not isinstance(mapping, dict):
        return None
    for alias in LOCALE_ALIASES[locale]:
        if alias in mapping and isinstance(mapping[alias], str):
            return mapping[alias]
    return None


def extract_localized_field(
    record: dict[str, Any],
    base_field: str,
    locale: str,
    nested_containers: tuple[str, ...] = (),
) -> tuple[str | None, str]:
    """Extract a localized text value for (base_field, locale) from a record.

    Checks, in order:
    1. Flat suffixed keys on record (e.g. name_zh, name_en, name_ja, quest_name_zh)
    2. Dict value at record[base_field] keyed by locale alias (e.g. name: {"zh-TW": ...})
    3. record["l10n"][base_field][locale] or record["i18n"][base_field][locale]
    4. Nested containers (e.g. record["concept"]["name_zh"])

    Returns (value_or_None, json_pointer_suffix).
    """
    # 1. Flat suffixed keys on record
    for suffix in LOCALE_SUFFIXES[locale]:
        key = f"{base_field}{suffix}"
        if key in record and isinstance(record[key], str):
            return record[key], f"/{key}"

    # 2. Dict at record[base_field]
    if base_field in record and isinstance(record[base_field], dict):
        val = _extract_from_locale_map(record[base_field], locale)
        if val is not None:
            return val, f"/{base_field}/{locale}"

    # 3. l10n / i18n container
    for l10n_key in ("l10n", "i18n", "localized"):
        l10n_obj = record.get(l10n_key)
        if isinstance(l10n_obj, dict):
            field_map = l10n_obj.get(base_field)
            val = _extract_from_locale_map(field_map, locale)
            if val is not None:
                return val, f"/{l10n_key}/{base_field}/{locale}"
            # Also support l10n[locale][base_field]
            for alias in LOCALE_ALIASES[locale]:
                loc_map = l10n_obj.get(alias)
                if isinstance(loc_map, dict) and isinstance(loc_map.get(base_field), str):
                    return loc_map[base_field], f"/{l10n_key}/{alias}/{base_field}"

    # 4. Nested containers (e.g., concept)
    for container_key in nested_containers:
        container = record.get(container_key)
        if not isinstance(container, dict):
            continue
        for suffix in LOCALE_SUFFIXES[locale]:
            key = f"{base_field}{suffix}"
            if key in container and isinstance(container[key], str):
                return container[key], f"/{container_key}/{key}"
        if base_field in container and isinstance(container[base_field], dict):
            val = _extract_from_locale_map(container[base_field], locale)
            if val is not None:
                return val, f"/{container_key}/{base_field}/{locale}"

    return None, f"/{base_field}({locale})"


def _walk_l10n_key_retired_checks(
    table: dict[str, Any],
    rel_file: str,
    category: str,
    retired_ids: set[str],
    issues: list[AuditIssue],
) -> None:
    """Check external l10n table keys themselves against retired IDs."""
    if not retired_ids:
        return
    for rec_key in table.keys():
        if not isinstance(rec_key, str):
            continue
        stripped = rec_key.strip()
        if stripped in retired_ids:
            issues.append(
                AuditIssue(
                    code="retired_id_residual",
                    severity="error",
                    category=category,
                    file=rel_file,
                    record_id=stripped,
                    field="(key)",
                    locale="all",
                    pointer=f"/{stripped}",
                    message=f"Retired ID '{stripped}' found as key in external l10n table.",
                    sample_value=stripped,
                )
            )
            continue
        for rid in sorted(retired_ids):
            if re.search(rf"(?<![A-Za-z0-9_]){re.escape(rid)}(?![A-Za-z0-9_])", rec_key):
                issues.append(
                    AuditIssue(
                        code="retired_id_residual",
                        severity="error",
                        category=category,
                        file=rel_file,
                        record_id=stripped,
                        field="(key)",
                        locale="all",
                        pointer=f"/{stripped}",
                        message=f"Retired ID '{rid}' referenced in external l10n key '{stripped}'.",
                        sample_value=stripped[:120],
                    )
                )
                break


def load_external_l10n_tables(
    l10n_dir: Path | None,
    retired_ids: set[str],
    issues: list[AuditIssue],
) -> tuple[dict[str, dict[str, dict[str, dict[str, str]]]], list[str]]:
    """Load externalized Data/l10n/ trilingual JSON tables if l10n_dir is provided.

    Expected layout:
        {l10n_dir}/{creatures,moves,relations,characters}.{zh-TW,en,ja}.json
    Each JSON maps record_id -> {field: localized_text, ...}.
    All loaded tables also undergo universal empty-string, placeholder, and retired-ID checks.
    """
    tables: dict[str, dict[str, dict[str, dict[str, str]]]] = {
        cat: {loc: {} for loc in LOCALES} for cat in L10N_CATEGORY_FILENAMES
    }
    loaded_files: list[str] = []
    if l10n_dir is None:
        return tables, loaded_files

    for category, prefix in L10N_CATEGORY_FILENAMES.items():
        for loc in LOCALES:
            candidate: Path | None = None
            for alias in LOCALE_ALIASES[loc]:
                p = l10n_dir / f"{prefix}.{alias}.json"
                if p.exists():
                    candidate = p
                    break
            if candidate is None:
                continue
            rel_str = f"l10n/{candidate.name}"
            try:
                raw = json.loads(candidate.read_text(encoding="utf-8"))
            except Exception as exc:
                issues.append(
                    AuditIssue(
                        code="invalid_json",
                        severity="error",
                        category=category,
                        file=rel_str,
                        record_id="(file)",
                        field="",
                        locale=loc,
                        pointer="/",
                        message=f"Failed to parse external l10n JSON: {exc}",
                    )
                )
                continue
            if not isinstance(raw, dict):
                issues.append(
                    AuditIssue(
                        code="invalid_json",
                        severity="error",
                        category=category,
                        file=rel_str,
                        record_id="(file)",
                        field="",
                        locale=loc,
                        pointer="/",
                        message="External l10n JSON root must be an object mapping record IDs to field objects.",
                    )
                )
                continue
            loaded_files.append(candidate.name)
            _walk_l10n_key_retired_checks(raw, rel_str, category, retired_ids, issues)
            _walk_universal_checks(raw, rel_str, category, retired_ids, issues)
            parsed: dict[str, dict[str, str]] = {}
            for rec_id, entry in raw.items():
                if isinstance(rec_id, str) and isinstance(entry, dict):
                    parsed[rec_id] = {
                        k: v for k, v in entry.items() if isinstance(k, str) and isinstance(v, str)
                    }
            tables[category][loc] = parsed

    return tables, sorted(loaded_files)


def _walk_universal_checks(
    obj: Any,
    rel_file: str,
    category: str,
    retired_ids: set[str],
    issues: list[AuditIssue],
    pointer: str = "",
    record_id: str = "",
) -> None:
    """Recursively check every string value for empty strings, placeholders, and retired IDs."""
    if isinstance(obj, dict):
        cur_id = record_id
        if not cur_id:
            for id_key in ("id", "character_id", "creature_id", "line_id"):
                if isinstance(obj.get(id_key), str) and obj[id_key].strip():
                    cur_id = obj[id_key].strip()
                    break
        for k, v in obj.items():
            _walk_universal_checks(
                v, rel_file, category, retired_ids, issues, f"{pointer}/{k}", cur_id
            )
    elif isinstance(obj, list):
        for idx, item in enumerate(obj):
            _walk_universal_checks(
                item, rel_file, category, retired_ids, issues, f"{pointer}/{idx}", record_id
            )
    elif isinstance(obj, str):
        stripped = obj.strip()
        field_name = pointer.rsplit("/", 1)[-1] if pointer else ""
        if stripped == "":
            issues.append(
                AuditIssue(
                    code="empty_string",
                    severity="warning",
                    category=category,
                    file=rel_file,
                    record_id=record_id or "(root)",
                    field=field_name,
                    locale="all",
                    pointer=pointer or "/",
                    message=f"Field '{field_name}' is an empty or whitespace-only string.",
                    sample_value="",
                )
            )
            return

        placeholder = detect_placeholder(obj)
        if placeholder is not None:
            issues.append(
                AuditIssue(
                    code="placeholder_text",
                    severity="warning",
                    category=category,
                    file=rel_file,
                    record_id=record_id or "(root)",
                    field=field_name,
                    locale="all",
                    pointer=pointer or "/",
                    message=f"Field '{field_name}' contains placeholder token '{placeholder}'.",
                    sample_value=obj[:120],
                )
            )

        if stripped in retired_ids:
            issues.append(
                AuditIssue(
                    code="retired_id_residual",
                    severity="error",
                    category=category,
                    file=rel_file,
                    record_id=record_id or stripped,
                    field=field_name,
                    locale="all",
                    pointer=pointer or "/",
                    message=f"Retired ID '{stripped}' found in catalog (listed in Data/retired-ids.txt).",
                    sample_value=stripped,
                )
            )
        else:
            for rid in sorted(retired_ids):
                if re.search(rf"(?<![A-Za-z0-9_]){re.escape(rid)}(?![A-Za-z0-9_])", obj):
                    issues.append(
                        AuditIssue(
                            code="retired_id_residual",
                            severity="error",
                            category=category,
                            file=rel_file,
                            record_id=record_id or rid,
                            field=field_name,
                            locale="all",
                            pointer=pointer or "/",
                            message=f"Retired ID '{rid}' referenced inside text field '{field_name}'.",
                            sample_value=obj[:120],
                        )
                    )
                    break


def _check_trilingual_field(
    record: dict[str, Any],
    *,
    rel_file: str,
    category: str,
    record_id: str,
    base_pointer: str,
    base_field: str,
    issue_code: str,
    nested_containers: tuple[str, ...],
    issues: list[AuditIssue],
    locale_hits: dict[str, int],
    locale_totals: dict[str, int],
    external_l10n: dict[str, dict[str, dict[str, dict[str, str]]]] | None = None,
) -> bool:
    """Verify zh-TW, en, ja presence & non-emptiness for one logical text field.

    Checks inline catalog fields first, then falls back to external Data/l10n/ tables
    when --l10n-dir is provided. Returns True iff all 3 locales are non-empty.
    """
    all_present = True
    for loc in LOCALES:
        locale_totals[loc] += 1
        val, suffix = extract_localized_field(
            record, base_field, loc, nested_containers=nested_containers
        )
        if (val is None or val.strip() == "") and external_l10n is not None:
            ext_entry = external_l10n.get(category, {}).get(loc, {}).get(record_id)
            if isinstance(ext_entry, dict):
                ext_val = ext_entry.get(base_field)
                if isinstance(ext_val, str) and ext_val.strip() != "":
                    val = ext_val
        if val is None or val.strip() == "":
            all_present = False
            issues.append(
                AuditIssue(
                    code=issue_code,
                    severity="warning" if loc == "ja" else "error",
                    category=category,
                    file=rel_file,
                    record_id=record_id,
                    field=base_field,
                    locale=loc,
                    pointer=f"{base_pointer}{suffix}",
                    message=f"Missing '{loc}' localization for '{base_field}' on record '{record_id}'.",
                )
            )
        else:
            locale_hits[loc] += 1
    return all_present


def _audit_creatures_file(
    data: Any,
    rel_file: str,
    issues: list[AuditIssue],
    locale_hits: dict[str, int],
    locale_totals: dict[str, int],
    external_l10n: dict[str, dict[str, dict[str, dict[str, str]]]] | None = None,
) -> int:
    if not isinstance(data, list):
        return 0
    count = 0
    for idx, item in enumerate(data):
        if not isinstance(item, dict):
            continue
        count += 1
        rec_id = str(item.get("id") or f"index_{idx}")
        base_ptr = f"/{idx}"
        name_ok = _check_trilingual_field(
            item,
            rel_file=rel_file,
            category="creatures",
            record_id=rec_id,
            base_pointer=base_ptr,
            base_field="name",
            issue_code="missing_locale_name",
            nested_containers=("concept",),
            issues=issues,
            locale_hits=locale_hits,
            locale_totals=locale_totals,
            external_l10n=external_l10n,
        )
        desc_ok = _check_trilingual_field(
            item,
            rel_file=rel_file,
            category="creatures",
            record_id=rec_id,
            base_pointer=base_ptr,
            base_field="description",
            issue_code="missing_locale_description",
            nested_containers=("concept",),
            issues=issues,
            locale_hits=locale_hits,
            locale_totals=locale_totals,
            external_l10n=external_l10n,
        )
        concept = item.get("concept")
        if isinstance(concept, dict) and not (external_l10n is not None and name_ok and desc_ok):
            for prose_key in ("stage_look", "gameplay_note"):
                prose_val = concept.get(prose_key)
                if isinstance(prose_val, str) and prose_val.strip():
                    issues.append(
                        AuditIssue(
                            code="unexternalized_prose",
                            severity="info",
                            category="creatures",
                            file=rel_file,
                            record_id=rec_id,
                            field=f"concept.{prose_key}",
                            locale="all",
                            pointer=f"{base_ptr}/concept/{prose_key}",
                            message=f"Inline unlocalized prose in 'concept.{prose_key}' should be externalized to trilingual copy.",
                            sample_value=prose_val[:100],
                        )
                    )
    return count


def _audit_moves_file(
    data: Any,
    rel_file: str,
    issues: list[AuditIssue],
    locale_hits: dict[str, int],
    locale_totals: dict[str, int],
    external_l10n: dict[str, dict[str, dict[str, dict[str, str]]]] | None = None,
) -> int:
    if not isinstance(data, list):
        return 0
    count = 0
    for idx, item in enumerate(data):
        if not isinstance(item, dict):
            continue
        count += 1
        rec_id = str(item.get("id") or f"index_{idx}")
        base_ptr = f"/{idx}"
        _check_trilingual_field(
            item,
            rel_file=rel_file,
            category="moves",
            record_id=rec_id,
            base_pointer=base_ptr,
            base_field="name",
            issue_code="missing_locale_name",
            nested_containers=(),
            issues=issues,
            locale_hits=locale_hits,
            locale_totals=locale_totals,
            external_l10n=external_l10n,
        )
        _check_trilingual_field(
            item,
            rel_file=rel_file,
            category="moves",
            record_id=rec_id,
            base_pointer=base_ptr,
            base_field="description",
            issue_code="missing_locale_description",
            nested_containers=(),
            issues=issues,
            locale_hits=locale_hits,
            locale_totals=locale_totals,
            external_l10n=external_l10n,
        )
    return count


def _audit_relations_file(
    data: Any,
    rel_file: str,
    issues: list[AuditIssue],
    locale_hits: dict[str, int],
    locale_totals: dict[str, int],
    external_l10n: dict[str, dict[str, dict[str, dict[str, str]]]] | None = None,
) -> int:
    if not isinstance(data, list):
        return 0
    count = 0
    for idx, item in enumerate(data):
        if not isinstance(item, dict):
            continue
        count += 1
        a = item.get("a", "?")
        b = item.get("b", "?")
        kind = item.get("kind", "?")
        rec_id = f"{a}--{kind}--{b}"
        base_ptr = f"/{idx}"
        note_ok = _check_trilingual_field(
            item,
            rel_file=rel_file,
            category="relations",
            record_id=rec_id,
            base_pointer=base_ptr,
            base_field="note",
            issue_code="missing_locale_relation_note",
            nested_containers=(),
            issues=issues,
            locale_hits=locale_hits,
            locale_totals=locale_totals,
            external_l10n=external_l10n,
        )
        raw_note = item.get("note")
        if isinstance(raw_note, str) and raw_note.strip() and not (external_l10n is not None and note_ok):
            issues.append(
                AuditIssue(
                    code="unexternalized_prose",
                    severity="info",
                    category="relations",
                    file=rel_file,
                    record_id=rec_id,
                    field="note",
                    locale="all",
                    pointer=f"{base_ptr}/note",
                    message="Relation edge 'note' is stored as a single raw string instead of trilingual copy.",
                    sample_value=raw_note[:100],
                )
            )
    return count


def _audit_character_links_file(
    data: Any,
    rel_file: str,
    issues: list[AuditIssue],
    locale_hits: dict[str, int],
    locale_totals: dict[str, int],
    external_l10n: dict[str, dict[str, dict[str, dict[str, str]]]] | None = None,
) -> int:
    if not isinstance(data, dict):
        return 0
    count = 0

    for idx, item in enumerate(data.get("trial_wardens", []) or []):
        if not isinstance(item, dict):
            continue
        count += 1
        rec_id = str(item.get("character_id") or f"trial_warden_{idx}")
        _check_trilingual_field(
            item,
            rel_file=rel_file,
            category="character_links",
            record_id=rec_id,
            base_pointer=f"/trial_wardens/{idx}",
            base_field="name",
            issue_code="missing_locale_name",
            nested_containers=(),
            issues=issues,
            locale_hits=locale_hits,
            locale_totals=locale_totals,
            external_l10n=external_l10n,
        )

    for idx, item in enumerate(data.get("field_utility_quests", []) or []):
        if not isinstance(item, dict):
            continue
        count += 1
        rec_id = str(item.get("character_id") or f"field_utility_quest_{idx}")
        _check_trilingual_field(
            item,
            rel_file=rel_file,
            category="character_links",
            record_id=rec_id,
            base_pointer=f"/field_utility_quests/{idx}",
            base_field="name",
            issue_code="missing_locale_name",
            nested_containers=(),
            issues=issues,
            locale_hits=locale_hits,
            locale_totals=locale_totals,
            external_l10n=external_l10n,
        )

    for idx, item in enumerate(data.get("side_field_utility_quests", []) or []):
        if not isinstance(item, dict):
            continue
        count += 1
        rec_id = str(item.get("character_id") or f"side_quest_{idx}")
        base_ptr = f"/side_field_utility_quests/{idx}"
        _check_trilingual_field(
            item,
            rel_file=rel_file,
            category="character_links",
            record_id=rec_id,
            base_pointer=base_ptr,
            base_field="name",
            issue_code="missing_locale_name",
            nested_containers=(),
            issues=issues,
            locale_hits=locale_hits,
            locale_totals=locale_totals,
            external_l10n=external_l10n,
        )
        _check_trilingual_field(
            item,
            rel_file=rel_file,
            category="character_links",
            record_id=rec_id,
            base_pointer=base_ptr,
            base_field="quest_name",
            issue_code="missing_locale_quest_text",
            nested_containers=(),
            issues=issues,
            locale_hits=locale_hits,
            locale_totals=locale_totals,
            external_l10n=external_l10n,
        )
        _check_trilingual_field(
            item,
            rel_file=rel_file,
            category="character_links",
            record_id=rec_id,
            base_pointer=base_ptr,
            base_field="quest_goal",
            issue_code="missing_locale_quest_text",
            nested_containers=(),
            issues=issues,
            locale_hits=locale_hits,
            locale_totals=locale_totals,
            external_l10n=external_l10n,
        )

    return count


def classify_catalog_file(rel_path: Path) -> str:
    parts = rel_path.parts
    if len(parts) >= 2 and parts[0] in ("creatures", "moves", "relations"):
        return parts[0]
    if rel_path.name == "character-creature-links.json":
        return "character_links"
    return "other"


def audit_catalog(
    catalog_dir: Path,
    retired_ids_path: Path | None = None,
    l10n_dir: Path | None = None,
) -> dict[str, Any]:
    """Run full trilingual localization & retired-ID audit on Data/_catalog/.

    When l10n_dir is provided, externalized Data/l10n/ trilingual JSON tables are
    loaded, validated for empty strings/placeholders/retired IDs, and used as
    fallback sources during trilingual coverage checks.
    """
    retired_ids = load_retired_ids(retired_ids_path)
    all_issues: list[AuditIssue] = []
    external_l10n: dict[str, dict[str, dict[str, dict[str, str]]]] | None = None
    l10n_files_loaded: list[str] = []
    if l10n_dir is not None:
        external_l10n, l10n_files_loaded = load_external_l10n_tables(
            l10n_dir, retired_ids, all_issues
        )
    file_reports: list[dict[str, Any]] = []

    total_locale_hits = {loc: 0 for loc in LOCALES}
    total_locale_slots = {loc: 0 for loc in LOCALES}
    category_stats: dict[str, dict[str, Any]] = defaultdict(
        lambda: {
            "files": 0,
            "records": 0,
            "locale_hits": {loc: 0 for loc in LOCALES},
            "locale_slots": {loc: 0 for loc in LOCALES},
            "issue_counts": Counter(),
        }
    )

    json_files = sorted(catalog_dir.rglob("*.json"))
    for json_path in json_files:
        rel_path = json_path.relative_to(catalog_dir)
        rel_str = rel_path.as_posix()
        category = classify_catalog_file(rel_path)
        file_issues: list[AuditIssue] = []
        file_hits = {loc: 0 for loc in LOCALES}
        file_slots = {loc: 0 for loc in LOCALES}

        try:
            data = json.loads(json_path.read_text(encoding="utf-8"))
        except Exception as exc:
            file_issues.append(
                AuditIssue(
                    code="invalid_json",
                    severity="error",
                    category=category,
                    file=rel_str,
                    record_id="(file)",
                    field="",
                    locale="all",
                    pointer="/",
                    message=f"Failed to parse JSON: {exc}",
                )
            )
            all_issues.extend(file_issues)
            file_reports.append(
                {
                    "file": rel_str,
                    "category": category,
                    "records": 0,
                    "locale_coverage": {
                        loc: {"present": 0, "total": 0, "pct": 0.0} for loc in LOCALES
                    },
                    "issue_counts": dict(Counter(i.code for i in file_issues)),
                }
            )
            continue

        # 1. Universal checks (empty strings, placeholders, retired IDs)
        _walk_universal_checks(data, rel_str, category, retired_ids, file_issues)

        # 2. Category-specific trilingual checks
        if category == "creatures":
            rec_count = _audit_creatures_file(
                data, rel_str, file_issues, file_hits, file_slots, external_l10n=external_l10n
            )
        elif category == "moves":
            rec_count = _audit_moves_file(
                data, rel_str, file_issues, file_hits, file_slots, external_l10n=external_l10n
            )
        elif category == "relations":
            rec_count = _audit_relations_file(
                data, rel_str, file_issues, file_hits, file_slots, external_l10n=external_l10n
            )
        elif category == "character_links":
            rec_count = _audit_character_links_file(
                data, rel_str, file_issues, file_hits, file_slots, external_l10n=external_l10n
            )
        else:
            rec_count = len(data) if isinstance(data, list) else 1

        all_issues.extend(file_issues)
        file_issue_counts = Counter(i.code for i in file_issues)

        cat = category_stats[category]
        cat["files"] += 1
        cat["records"] += rec_count
        cat["issue_counts"].update(file_issue_counts)
        for loc in LOCALES:
            total_locale_hits[loc] += file_hits[loc]
            total_locale_slots[loc] += file_slots[loc]
            cat["locale_hits"][loc] += file_hits[loc]
            cat["locale_slots"][loc] += file_slots[loc]

        file_reports.append(
            {
                "file": rel_str,
                "category": category,
                "records": rec_count,
                "locale_coverage": {
                    loc: {
                        "present": file_hits[loc],
                        "total": file_slots[loc],
                        "pct": round((file_hits[loc] / file_slots[loc] * 100.0), 2)
                        if file_slots[loc]
                        else 100.0,
                    }
                    for loc in LOCALES
                },
                "issue_counts": dict(sorted(file_issue_counts.items())),
            }
        )

    issue_by_code = dict(sorted(Counter(i.code for i in all_issues).items()))
    issue_by_severity = dict(sorted(Counter(i.severity for i in all_issues).items()))
    issue_by_locale = dict(sorted(Counter(i.locale for i in all_issues).items()))

    by_category_out: dict[str, Any] = {}
    for cat_name, st in sorted(category_stats.items()):
        by_category_out[cat_name] = {
            "files": st["files"],
            "records": st["records"],
            "locale_coverage": {
                loc: {
                    "present": st["locale_hits"][loc],
                    "total": st["locale_slots"][loc],
                    "pct": round((st["locale_hits"][loc] / st["locale_slots"][loc] * 100.0), 2)
                    if st["locale_slots"][loc]
                    else 100.0,
                }
                for loc in LOCALES
            },
            "issue_counts": dict(sorted(st["issue_counts"].items())),
        }

    remediation_plan = _build_remediation_plan(file_reports, issue_by_code)

    return {
        "schema_version": SCHEMA_VERSION,
        "generated_at_utc": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
        "catalog_dir": str(catalog_dir),
        "l10n_dir": str(l10n_dir) if l10n_dir is not None else None,
        "l10n_files_loaded": l10n_files_loaded,
        "retired_ids_count": len(retired_ids),
        "retired_ids": sorted(retired_ids),
        "summary": {
            "total_files": len(file_reports),
            "total_records": sum(f["records"] for f in file_reports),
            "total_issues": len(all_issues),
            "locale_coverage": {
                loc: {
                    "present": total_locale_hits[loc],
                    "total": total_locale_slots[loc],
                    "missing": total_locale_slots[loc] - total_locale_hits[loc],
                    "pct": round((total_locale_hits[loc] / total_locale_slots[loc] * 100.0), 2)
                    if total_locale_slots[loc]
                    else 100.0,
                }
                for loc in LOCALES
            },
            "issues_by_code": issue_by_code,
            "issues_by_severity": issue_by_severity,
            "issues_by_locale": issue_by_locale,
        },
        "by_category": by_category_out,
        "files": file_reports,
        "remediation_plan": remediation_plan,
        "issues": [asdict(i) for i in all_issues],
    }


def _build_remediation_plan(
    file_reports: list[dict[str, Any]],
    issue_by_code: dict[str, int],
) -> list[dict[str, Any]]:
    plan: list[dict[str, Any]] = []
    if issue_by_code.get("retired_id_residual", 0) > 0:
        plan.append(
            {
                "priority": "P0",
                "action": "Purge retired ID residuals from Data/_catalog/.",
                "count": issue_by_code["retired_id_residual"],
            }
        )
    if issue_by_code.get("empty_string", 0) + issue_by_code.get("placeholder_text", 0) > 0:
        plan.append(
            {
                "priority": "P0",
                "action": "Replace empty strings and TODO/TBD/待補 placeholders.",
                "count": issue_by_code.get("empty_string", 0)
                + issue_by_code.get("placeholder_text", 0),
            }
        )
    for cat, label, prio in (
        ("creatures", "Externalize creature trilingual names & descriptions (zh-TW/en/ja).", "P1"),
        ("moves", "Externalize move trilingual names & descriptions (zh-TW/en/ja).", "P1"),
        ("character_links", "Complete character & side-quest trilingual names/titles/goals (zh-TW/en/ja).", "P1"),
        ("relations", "Externalize relation edge notes into trilingual copy (zh-TW/en/ja).", "P2"),
    ):
        cat_files = [f for f in file_reports if f["category"] == cat]
        missing_slots = sum(
            (f["locale_coverage"][loc]["total"] - f["locale_coverage"][loc]["present"])
            for f in cat_files
            for loc in LOCALES
        )
        if missing_slots > 0:
            plan.append(
                {
                    "priority": prio,
                    "category": cat,
                    "action": label,
                    "affected_files": len(cat_files),
                    "missing_locale_slots": missing_slots,
                }
            )
    return plan


def render_markdown_summary(report: dict[str, Any]) -> str:
    """Render a human-readable Markdown summary & remediation checklist."""
    s = report["summary"]
    cov = s["locale_coverage"]
    codes = s["issues_by_code"]

    lines: list[str] = [
        "# Data/_catalog 三語資料文案外部化稽核報告（P4-08）",
        "",
        f"- **Schema Version**：`{report['schema_version']}`",
        f"- **掃描檔案數**：`{s['total_files']}` 份 JSON",
        f"- **稽核紀錄數**：`{s['total_records']}` 筆",
        f"- **退役 ID 規則數**：`{report['retired_ids_count']}` 筆（`Data/retired-ids.txt`）",
        f"- **總檢出項目**：`{s['total_issues']}` 項（`error`: {s['issues_by_severity'].get('error', 0)}、`warning`: {s['issues_by_severity'].get('warning', 0)}、`info`: {s['issues_by_severity'].get('info', 0)}）",
        "",
        "## 1. 三語覆蓋率總覽",
        "",
        "| 語系 | 已填寫欄位 | 應有欄位總數 | 缺漏數 | 覆蓋率 |",
        "| --- | ---: | ---: | ---: | ---: |",
    ]
    for loc in LOCALES:
        lc = cov[loc]
        lines.append(
            f"| `{loc}` | {lc['present']} | {lc['total']} | {lc['missing']} | {lc['pct']:.2f}% |"
        )

    lines.extend(
        [
            "",
            "## 2. 問題類型統計",
            "",
            "| 問題代碼 | 數量 | 說明 |",
            "| --- | ---: | --- |",
            f"| `retired_id_residual` | {codes.get('retired_id_residual', 0)} | `retired-ids.txt` 退役 ID 殘留 |",
            f"| `empty_string` | {codes.get('empty_string', 0)} | 空字串或純空白欄位 |",
            f"| `placeholder_text` | {codes.get('placeholder_text', 0)} | 佔位詞（TODO/TBD/FIXME/待補/待定） |",
            f"| `missing_locale_name` | {codes.get('missing_locale_name', 0)} | 缺少三語顯示名稱（zh-TW / en / ja） |",
            f"| `missing_locale_description` | {codes.get('missing_locale_description', 0)} | 缺少三語說明文案（zh-TW / en / ja） |",
            f"| `missing_locale_quest_text` | {codes.get('missing_locale_quest_text', 0)} | 缺少三語任務名稱或目標文案 |",
            f"| `missing_locale_relation_note` | {codes.get('missing_locale_relation_note', 0)} | 缺少三語關係邊註解文案 |",
            f"| `unexternalized_prose` | {codes.get('unexternalized_prose', 0)} | 尚未外部化之單語內嵌敘述欄位 |",
            "",
            "## 3. 分類覆蓋率明細",
            "",
            "| 分類 | 檔案數 | 紀錄數 | `zh-TW` | `en` | `ja` |",
            "| --- | ---: | ---: | ---: | ---: | ---: |",
        ]
    )
    for cat_name, st in report["by_category"].items():
        cc = st["locale_coverage"]
        lines.append(
            f"| `{cat_name}` | {st['files']} | {st['records']} | "
            f"{cc['zh-TW']['present']}/{cc['zh-TW']['total']} ({cc['zh-TW']['pct']:.1f}%) | "
            f"{cc['en']['present']}/{cc['en']['total']} ({cc['en']['pct']:.1f}%) | "
            f"{cc['ja']['present']}/{cc['ja']['total']} ({cc['ja']['pct']:.1f}%) |"
        )

    lines.extend(
        [
            "",
            "## 4. 逐檔稽核矩陣（全量 27 檔）",
            "",
            "| 檔案 | 分類 | 紀錄數 | `zh-TW` | `en` | `ja` | 缺漏/告警總數 |",
            "| --- | --- | ---: | ---: | ---: | ---: | ---: |",
        ]
    )
    for f in report["files"]:
        fc = f["locale_coverage"]
        total_f_issues = sum(f["issue_counts"].values())
        lines.append(
            f"| `{f['file']}` | `{f['category']}` | {f['records']} | "
            f"{fc['zh-TW']['present']}/{fc['zh-TW']['total']} | "
            f"{fc['en']['present']}/{fc['en']['total']} | "
            f"{fc['ja']['present']}/{fc['ja']['total']} | {total_f_issues} |"
        )

    lines.extend(["", "## 5. 修補優先順序清單", ""])
    for idx, step in enumerate(report["remediation_plan"], 1):
        extra = ""
        if "missing_locale_slots" in step:
            extra = f"（影響 {step['affected_files']} 檔、缺漏 {step['missing_locale_slots']} 格）"
        elif "count" in step:
            extra = f"（共 {step['count']} 項）"
        lines.append(f"{idx}. **[{step['priority']}]** {step['action']}{extra}")

    lines.extend(
        [
            "",
            "## 6. 建議外部化落地格式",
            "",
            "為維持既有遊戲資料 schema 向後相容，建議於 `Data/l10n/` 建立外部化語系表（`creatures.{zh-TW,en,ja}.json`、`moves.{zh-TW,en,ja}.json`、`characters.{zh-TW,en,ja}.json`、`relations.{zh-TW,en,ja}.json`），或於各 catalog 紀錄補齊 `l10n: { \"zh-TW\": {...}, \"en\": {...}, \"ja\": {...} }` 區塊後，再執行本腳本配合 `--fail-on-error` 納入 CI 門禁。",
            "",
        ]
    )
    return "\n".join(lines)


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(
        description="Audit Data/_catalog/ for trilingual (zh-TW/en/ja) l10n coverage, placeholders, empty strings, and retired IDs."
    )
    parser.add_argument(
        "--catalog",
        type=Path,
        default=REPO_ROOT / "Data" / "_catalog",
        help="Path to Data/_catalog directory.",
    )
    parser.add_argument(
        "--l10n-dir",
        type=Path,
        default=None,
        help="Optional path to externalized Data/l10n/ directory containing trilingual JSON tables.",
    )
    parser.add_argument(
        "--retired-ids",
        type=Path,
        default=REPO_ROOT / "Data" / "retired-ids.txt",
        help="Path to Data/retired-ids.txt.",
    )
    parser.add_argument(
        "--json-out",
        type=Path,
        default=None,
        help="Optional output path for machine-readable JSON report (prints to stdout if omitted).",
    )
    parser.add_argument(
        "--md-out",
        type=Path,
        default=None,
        help="Optional output path for Markdown summary & remediation checklist.",
    )
    parser.add_argument(
        "--fail-on-error",
        action="store_true",
        help="Exit with code 1 if any severity=='error' issue is found.",
    )
    parser.add_argument(
        "--fail-on-issues",
        action="store_true",
        help="Exit with code 1 if any issue (error/warning/info) is found.",
    )
    args = parser.parse_args(argv)

    if not args.catalog.exists():
        print(f"error: catalog directory not found: {args.catalog}", file=sys.stderr)
        return 2
    if args.l10n_dir is not None and not args.l10n_dir.exists():
        print(f"error: l10n directory not found: {args.l10n_dir}", file=sys.stderr)
        return 2

    report = audit_catalog(args.catalog, args.retired_ids, l10n_dir=args.l10n_dir)
    json_text = json.dumps(report, ensure_ascii=False, indent=2) + "\n"

    if args.json_out is not None:
        args.json_out.parent.mkdir(parents=True, exist_ok=True)
        args.json_out.write_text(json_text, encoding="utf-8")
    else:
        sys.stdout.write(json_text)

    if args.md_out is not None:
        args.md_out.parent.mkdir(parents=True, exist_ok=True)
        args.md_out.write_text(render_markdown_summary(report), encoding="utf-8")

    if args.fail_on_issues and report["summary"]["total_issues"] > 0:
        return 1
    if args.fail_on_error and report["summary"]["issues_by_severity"].get("error", 0) > 0:
        return 1
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
