#!/usr/bin/env python3
"""Validate Cosmos Chimera achievement definitions, schema, and trilingual l10n parity (SM-16 / P7-13)."""

from __future__ import annotations

import argparse
import json
import re
import sys
from pathlib import Path
from typing import Any, Dict, List

import jsonschema

PLACEHOLDER_PATTERN = re.compile(
    r"(?:\bTODO\b|\bTBD\b|\bFIXME\b|\bXXX\b|\?\?\?|placeholder|lorem\s+ipsum|\[insert)",
    re.IGNORECASE,
)

LOCALES = ("zh-TW", "en", "ja")


def load_json_no_bom(path: Path) -> Any:
    raw = path.read_bytes()
    if raw.startswith(b"\xef\xbb\xbf"):
        raise ValueError(f"UTF-8 BOM detected in {path}")
    return json.loads(raw.decode("utf-8"))


def validate_all(root: Path) -> Dict[str, Any]:
    schema_path = root / "Data" / "schemas" / "achievement.schema.json"
    catalog_path = root / "Data" / "achievements" / "achievements.json"
    l10n_paths = {loc: root / "Data" / "l10n" / f"achievements.{loc}.json" for loc in LOCALES}

    errors: List[str] = []

    schema = load_json_no_bom(schema_path)
    catalog = load_json_no_bom(catalog_path)

    validator_cls = jsonschema.validators.validator_for(schema)
    validator_cls.check_schema(schema)
    validator = validator_cls(schema)
    schema_errors = sorted(validator.iter_errors(catalog), key=lambda e: list(e.path))
    for err in schema_errors:
        loc_str = ".".join(str(p) for p in err.path) or "<root>"
        errors.append(f"Schema error at {loc_str}: {err.message}")

    achievements = catalog.get("achievements", [])
    seen_ids = set()
    seen_steam = set()
    seen_orders = set()
    hidden_ids = set()

    for entry in achievements:
        aid = entry["id"]
        steam_name = entry["steam_api_name"]
        order = entry["display_order"]
        if aid in seen_ids:
            errors.append(f"Duplicate achievement id: {aid}")
        seen_ids.add(aid)
        if steam_name in seen_steam:
            errors.append(f"Duplicate steam_api_name: {steam_name}")
        seen_steam.add(steam_name)
        if order in seen_orders:
            errors.append(f"Duplicate display_order: {order}")
        seen_orders.add(order)
        if entry.get("hidden"):
            hidden_ids.add(aid)

    l10n_counts: Dict[str, int] = {}
    placeholder_hits = 0
    for loc, path in l10n_paths.items():
        data = load_json_no_bom(path)
        if not isinstance(data, dict):
            errors.append(f"L10n file {path} must be a JSON object")
            continue
        l10n_counts[loc] = len(data)
        loc_keys = set(data.keys())
        missing = sorted(seen_ids - loc_keys)
        extra = sorted(loc_keys - seen_ids)
        if missing:
            errors.append(f"[{loc}] Missing achievement keys: {missing}")
        if extra:
            errors.append(f"[{loc}] Extra unknown achievement keys: {extra}")

        for aid, fields in data.items():
            if not isinstance(fields, dict):
                errors.append(f"[{loc}] Entry {aid} must be an object")
                continue
            for req_field in ("name", "description", "hidden_hint"):
                if req_field not in fields or not isinstance(fields[req_field], str):
                    errors.append(f"[{loc}] Entry {aid} missing string field '{req_field}'")
                    continue
                val = fields[req_field]
                if req_field in ("name", "description") and not val.strip():
                    errors.append(f"[{loc}] Entry {aid}.{req_field} is empty")
                if req_field == "hidden_hint" and aid in hidden_ids and not val.strip():
                    errors.append(f"[{loc}] Hidden achievement {aid} must have non-empty hidden_hint")
                if PLACEHOLDER_PATTERN.search(val):
                    placeholder_hits += 1
                    errors.append(f"[{loc}] Placeholder token found in {aid}.{req_field}: {val!r}")

    return {
        "passed": len(errors) == 0,
        "schema_valid": len(schema_errors) == 0,
        "achievement_count": len(achievements),
        "hidden_count": len(hidden_ids),
        "l10n_counts": l10n_counts,
        "trilingual_key_parity_pct": 100.0 if len(errors) == 0 else 0.0,
        "placeholder_hits": placeholder_hits,
        "error_count": len(errors),
        "errors": errors,
    }


def main() -> int:
    parser = argparse.ArgumentParser(description="Validate SM-16 achievements schema and trilingual parity.")
    parser.add_argument("--root", type=Path, default=Path("."), help="Repository root containing Data/")
    parser.add_argument("--out", type=Path, default=None, help="Optional path to write JSON report")
    args = parser.parse_args()

    result = validate_all(args.root)
    if args.out is not None:
        args.out.parent.mkdir(parents=True, exist_ok=True)
        args.out.write_text(json.dumps(result, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")

    print(json.dumps(result, ensure_ascii=False, indent=2))
    return 0 if result["passed"] else 1


if __name__ == "__main__":
    sys.exit(main())
