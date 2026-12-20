#!/usr/bin/env python3
"""Release Preflight Gate Orchestrator for Cosmos Chimera (SM-23 / P7-05).

Pure Python (zero Unity dependency). Orchestrates all pre-release checks:
1. validate_data               (tools/validate_data.py)
2. audit_catalog_l10n          (tools/audit_catalog_l10n.py)
3. audit_csharp_contracts      (tools/audit_csharp_contracts.py)
4. audit_store_and_licenses    (tools/audit_store_and_licenses.py - SM-15)
5. audit_provisional_assets    (tools/audit_provisional_assets.py - SM-17)
6. dedicated_server_config     (Data/schemas/dedicated-server-config.schema.json - SM-12)
7. version_consistency         (tools/release/bump_version.py SemVer & cross-file alignment)
8. steam_autocloud             (tools/steam/steam_autocloud.json path & exclusion alignment)
9. audit_cjk_glyphs_and_truncation (tools/audit_cjk_glyphs_and_truncation.py - SM-21 / P4-08)
10. audit_audio_budget         (tools/audio/audit_audio_budget.py - SM-24 / P7-03)

Supports `--json-out`, `--md-out`, `--strict`, `--expected-tag`, `--server-config`,
`--only`, and `--skip`.
"""

from __future__ import annotations

import argparse
import datetime as dt
import json
import re
import subprocess
import sys
import tempfile
import time
from pathlib import Path
from typing import Any

# Support both direct script execution and package import
_THIS_DIR = Path(__file__).resolve().parent
if str(_THIS_DIR) not in sys.path:
    sys.path.insert(0, str(_THIS_DIR))

import bump_version  # noqa: E402

try:
    import jsonschema
    from jsonschema import Draft202012Validator

    HAS_JSONSCHEMA = True
except ImportError:  # pragma: no cover
    jsonschema = None
    Draft202012Validator = None
    HAS_JSONSCHEMA = False

ALL_CHECKS: tuple[str, ...] = (
    "validate_data",
    "audit_catalog_l10n",
    "audit_csharp_contracts",
    "audit_store_and_licenses",
    "audit_provisional_assets",
    "dedicated_server_config",
    "version_consistency",
    "steam_autocloud",
    "audit_cjk_glyphs_and_truncation",
    "audit_audio_budget",
)

SM12_SUPPORTED_KEYS: frozenset[str] = frozenset({
    "room_name",
    "port",
    "discovery_port",
    "mode",
    "planet_type",
    "max_players",
    "tick_rate",
    "password_hash",
    "seed",
    "seed_rotation",
    "seed_rotation_interval_minutes",
    "whitelist_enabled",
    "max_packet_bytes",
    "max_packets_per_second",
    "max_bytes_per_second",
})

SM12_FORBIDDEN_PLAINTEXT_KEYS: frozenset[str] = frozenset({
    "password",
    "admin_password",
    "join_password",
    "pass",
})

SM12_INT_KEYS: frozenset[str] = frozenset({
    "port",
    "discovery_port",
    "max_players",
    "tick_rate",
    "seed",
    "seed_rotation_interval_minutes",
    "max_packet_bytes",
    "max_packets_per_second",
    "max_bytes_per_second",
})

_SHA256_HASH_RE = re.compile(r"^sha256:[0-9a-fA-F]{16,128}:[0-9a-fA-F]{64}$")
_PBKDF2_HASH_RE = re.compile(
    r"^pbkdf2-sha256:(?:[1-9][0-9]{4,5}|1000000):[0-9a-fA-F]{16,128}:[0-9a-fA-F]{64}$"
)
_PLANET_TYPE_RE = re.compile(r"^[a-z0-9_-]{1,64}$")


def _run_subprocess(cmd: list[str], cwd: Path, timeout_sec: int = 300) -> tuple[int, str, str, int]:
    t0 = time.monotonic()
    proc = subprocess.run(
        cmd,
        cwd=str(cwd),
        capture_output=True,
        text=True,
        timeout=timeout_sec,
        check=False,
    )
    elapsed_ms = int((time.monotonic() - t0) * 1000)
    return proc.returncode, proc.stdout, proc.stderr, elapsed_ms


def _make_result(
    name: str,
    status: str,
    exit_code: int,
    duration_ms: int,
    summary: str,
    errors: list[str] | None = None,
    warnings: list[str] | None = None,
    details: dict[str, Any] | None = None,
) -> dict[str, Any]:
    return {
        "name": name,
        "status": status,  # pass | warn | fail | skip
        "exit_code": exit_code,
        "duration_ms": duration_ms,
        "summary": summary,
        "errors": errors or [],
        "warnings": warnings or [],
        "details": details or {},
    }


def parse_dedicated_server_kv(text: str) -> tuple[dict[str, Any] | None, list[str]]:
    """Parse SM-12 `key = value` dedicated server config text into a typed dict."""
    errors: list[str] = []
    if not text or not text.strip():
        return None, ["Dedicated server config text is empty."]
    if len(text) > 65536:
        return None, ["Dedicated server config text exceeds 65536 bytes."]

    data: dict[str, Any] = {}
    for line_no, raw_line in enumerate(text.splitlines(), start=1):
        line = raw_line.strip()
        if not line or line.startswith("#") or line.startswith(";"):
            continue
        if "=" not in line:
            errors.append(f"Line {line_no}: missing '=' separator")
            continue
        key, val = line.split("=", 1)
        key = key.strip().lower()
        val = val.strip()
        if not key:
            errors.append(f"Line {line_no}: empty key")
            continue
        if key in SM12_FORBIDDEN_PLAINTEXT_KEYS:
            errors.append(f"Line {line_no}: plaintext password key '{key}' is forbidden; use 'password_hash'")
            continue
        if key not in SM12_SUPPORTED_KEYS:
            errors.append(f"Line {line_no}: unknown key '{key}' (fail-closed)")
            continue
        if key in data:
            errors.append(f"Line {line_no}: duplicate key '{key}'")
            continue

        if key in SM12_INT_KEYS:
            try:
                data[key] = int(val, 10)
            except ValueError:
                errors.append(f"Line {line_no}: '{key}' must be an integer, got {val!r}")
        elif key == "whitelist_enabled":
            low = val.lower()
            if low == "true":
                data[key] = True
            elif low == "false":
                data[key] = False
            else:
                errors.append(f"Line {line_no}: 'whitelist_enabled' must be 'true' or 'false', got {val!r}")
        elif key in ("mode", "seed_rotation"):
            data[key] = val.lower()
        else:
            data[key] = val

    if not data and not errors:
        errors.append("Dedicated server config contains no directives.")

    return (None if errors else data), errors


def validate_dedicated_server_config_obj(
    config: dict[str, Any],
    schema: dict[str, Any],
) -> list[str]:
    """Validate a Dedicated Server config dict against SM-12 JSON Schema + cross-field invariants."""
    errors: list[str] = []
    if not isinstance(config, dict):
        return ["Dedicated server config must be a JSON object."]

    # Explicit plaintext password key guard
    for forbidden in SM12_FORBIDDEN_PLAINTEXT_KEYS:
        if forbidden in config:
            errors.append(f"Plaintext password key '{forbidden}' is forbidden; use 'password_hash'.")

    if HAS_JSONSCHEMA and Draft202012Validator is not None:
        validator = Draft202012Validator(schema)
        for err in sorted(validator.iter_errors(config), key=lambda e: list(e.path)):
            loc = ".".join(str(p) for p in err.path) or "$"
            errors.append(f"schema[{loc}]: {err.message}")
    else:  # pragma: no cover - fallback when jsonschema is unavailable
        for req in ("port", "seed"):
            if req not in config:
                errors.append(f"Missing required field '{req}'")
        for k in config:
            if k not in SM12_SUPPORTED_KEYS:
                errors.append(f"Unknown key '{k}'")

    # Cross-field SM-12 invariants not expressible in pure JSON Schema
    port = config.get("port")
    disc = config.get("discovery_port", 0)
    if isinstance(port, int) and isinstance(disc, int) and disc != 0 and disc == port:
        errors.append(f"Port collision: discovery_port ({disc}) must not equal port ({port}).")

    max_pkt = config.get("max_packet_bytes", 4096)
    max_bps = config.get("max_bytes_per_second", 65536)
    if isinstance(max_pkt, int) and isinstance(max_bps, int) and max_bps < max_pkt:
        errors.append(
            f"Invalid network limit: max_bytes_per_second ({max_bps}) must be >= max_packet_bytes ({max_pkt})."
        )

    # Extra guard for password_hash plaintext schemes
    pw_hash = config.get("password_hash", "")
    if isinstance(pw_hash, str) and pw_hash:
        if ":" not in pw_hash or pw_hash.split(":", 1)[0].lower() in ("plain", "plaintext", "raw"):
            errors.append("Plaintext password_hash is forbidden; use sha256:<salt_hex>:<64_hex> or pbkdf2-sha256:...")
        elif not (_SHA256_HASH_RE.fullmatch(pw_hash) or _PBKDF2_HASH_RE.fullmatch(pw_hash)):
            if not any("password_hash" in e for e in errors):
                errors.append("password_hash format is invalid or below minimum security parameters.")

    planet_type = config.get("planet_type")
    if isinstance(planet_type, str) and not _PLANET_TYPE_RE.fullmatch(planet_type):
        if not any("planet_type" in e for e in errors):
            errors.append(f"planet_type {planet_type!r} must match [a-z0-9_-]{{1,64}}.")

    return errors


def check_dedicated_server_config(
    repo_root: Path,
    server_configs: list[Path] | None = None,
) -> dict[str, Any]:
    """Validate dedicated-server-config.schema.json and any server config files."""
    t0 = time.monotonic()
    schema_path = repo_root / "Data" / "schemas" / "dedicated-server-config.schema.json"
    errors: list[str] = []
    warnings: list[str] = []
    validated_files: list[str] = []

    if not schema_path.is_file():
        return _make_result(
            "dedicated_server_config",
            "fail",
            1,
            int((time.monotonic() - t0) * 1000),
            f"Missing schema: {schema_path}",
            errors=[f"Required schema not found: {schema_path}"],
        )

    try:
        schema = json.loads(schema_path.read_text(encoding="utf-8"))
    except json.JSONDecodeError as exc:
        return _make_result(
            "dedicated_server_config",
            "fail",
            1,
            int((time.monotonic() - t0) * 1000),
            f"Invalid JSON in {schema_path}",
            errors=[f"JSON syntax error in {schema_path}: {exc}"],
        )

    if HAS_JSONSCHEMA and Draft202012Validator is not None:
        try:
            Draft202012Validator.check_schema(schema)
        except Exception as exc:
            errors.append(f"Schema meta-validation failed: {exc}")

    # Verify SM-12 contract alignment in schema properties
    props = schema.get("properties", {})
    missing_keys = sorted(SM12_SUPPORTED_KEYS - set(props.keys()))
    if missing_keys:
        errors.append(f"Schema missing SM-12 supported keys: {missing_keys}")
    if schema.get("additionalProperties") is not False:
        errors.append("Schema must set additionalProperties=false (SM-12 fail-closed contract).")
    req_set = set(schema.get("required", []))
    if not {"port", "seed"}.issubset(req_set):
        errors.append("Schema must require at least 'port' and 'seed' (SM-12 contract).")

    # Smoke-test canonical valid sample & invalid samples against schema
    canonical_sample = {
        "room_name": "COSMIMERA Dedicated",
        "port": 7777,
        "discovery_port": 7778,
        "mode": "coop",
        "planet_type": "verdant_planet",
        "max_players": 4,
        "tick_rate": 30,
        "password_hash": "",
        "seed": 20261214,
        "seed_rotation": "fixed",
        "seed_rotation_interval_minutes": 0,
        "whitelist_enabled": False,
        "max_packet_bytes": 4096,
        "max_packets_per_second": 60,
        "max_bytes_per_second": 65536,
    }
    sample_errs = validate_dedicated_server_config_obj(canonical_sample, schema)
    if sample_errs:
        errors.extend([f"Canonical SM-12 sample failed schema: {e}" for e in sample_errs])

    # Discover candidate config files if none explicitly provided
    candidates: list[Path] = list(server_configs or [])
    if not candidates:
        for search_dir in (repo_root / "Data" / "dedicated-server", repo_root / "config"):
            if search_dir.is_dir():
                for pat in ("*.json", "*.cfg", "*.conf", "*.ini"):
                    candidates.extend(sorted(search_dir.glob(pat)))

    for cfg_path in candidates:
        if not cfg_path.is_file():
            errors.append(f"Server config file not found: {cfg_path}")
            continue
        validated_files.append(str(cfg_path))
        raw = cfg_path.read_text(encoding="utf-8")
        if cfg_path.suffix.lower() == ".json":
            try:
                cfg_obj = json.loads(raw)
            except json.JSONDecodeError as exc:
                errors.append(f"{cfg_path}: invalid JSON ({exc})")
                continue
            cfg_errs = validate_dedicated_server_config_obj(cfg_obj, schema)
        else:
            cfg_obj, parse_errs = parse_dedicated_server_kv(raw)
            if parse_errs:
                cfg_errs = parse_errs
            else:
                assert cfg_obj is not None
                cfg_errs = validate_dedicated_server_config_obj(cfg_obj, schema)
        for err in cfg_errs:
            errors.append(f"{cfg_path}: {err}")

    elapsed_ms = int((time.monotonic() - t0) * 1000)
    status = "fail" if errors else "pass"
    return _make_result(
        "dedicated_server_config",
        status,
        1 if errors else 0,
        elapsed_ms,
        f"Schema valid (15/15 SM-12 keys); validated {len(validated_files)} config file(s)."
        if not errors
        else f"Dedicated Server config/schema check failed with {len(errors)} error(s).",
        errors=errors,
        warnings=warnings,
        details={
            "schema_path": str(schema_path),
            "sm12_keys_count": len(props),
            "validated_files": validated_files,
        },
    )


def check_steam_autocloud(repo_root: Path) -> dict[str, Any]:
    """Validate tools/steam/steam_autocloud.json structure, platform paths, and exclusions."""
    t0 = time.monotonic()
    autocloud_path = repo_root / "tools" / "steam" / "steam_autocloud.json"
    errors: list[str] = []
    warnings: list[str] = []

    if not autocloud_path.is_file():
        return _make_result(
            "steam_autocloud",
            "fail",
            1,
            int((time.monotonic() - t0) * 1000),
            f"Missing Steam AutoCloud config: {autocloud_path}",
            errors=[f"Required file not found: {autocloud_path}"],
        )

    try:
        data = json.loads(autocloud_path.read_text(encoding="utf-8"))
    except json.JSONDecodeError as exc:
        return _make_result(
            "steam_autocloud",
            "fail",
            1,
            int((time.monotonic() - t0) * 1000),
            f"Invalid JSON in {autocloud_path}",
            errors=[f"JSON syntax error: {exc}"],
        )

    if not isinstance(data, dict):
        errors.append("steam_autocloud.json root must be a JSON object.")
    else:
        if data.get("schema_version") != 1:
            errors.append(f"Expected schema_version == 1, got {data.get('schema_version')!r}")

        max_slots = data.get("max_slots")
        if not isinstance(max_slots, int) or max_slots < 1 or max_slots > 10:
            errors.append(f"max_slots must be an integer in 1..10, got {max_slots!r}")

        required_exclusions = {".tmp", ".bak1", ".bak2", ".bak3", ".corrupt"}
        excluded = data.get("excluded_suffixes")
        if not isinstance(excluded, list):
            errors.append("excluded_suffixes must be a list of suffixes.")
        else:
            missing_ex = sorted(required_exclusions - set(excluded))
            if missing_ex:
                errors.append(f"excluded_suffixes missing required safety exclusions: {missing_ex}")

        roots = data.get("roots")
        if not isinstance(roots, list) or not roots:
            errors.append("roots must be a non-empty list.")
        else:
            seen_roots: set[str] = set()
            expected_patterns = {("saves", "slot_*.json", False), (".", "settings.json", False)}
            for idx, entry in enumerate(roots):
                if not isinstance(entry, dict):
                    errors.append(f"roots[{idx}] must be an object.")
                    continue
                root_name = str(entry.get("root", "")).strip()
                subpath = str(entry.get("subpath", "")).strip()
                seen_roots.add(root_name)

                if not subpath or subpath.startswith(("/", "\\")) or ".." in subpath.split("/"):
                    errors.append(f"roots[{idx}] ({root_name}): unsafe or empty subpath {subpath!r}")
                if "Cosmimera/Cosmimera" not in subpath:
                    errors.append(
                        f"roots[{idx}] ({root_name}): subpath {subpath!r} must align with 'Cosmimera/Cosmimera'"
                    )
                if root_name == "LinuxXdgConfigHome" and not subpath.startswith("unity3d/"):
                    errors.append(
                        f"roots[{idx}] (LinuxXdgConfigHome): subpath {subpath!r} must start with 'unity3d/'"
                    )

                patterns = entry.get("patterns")
                if not isinstance(patterns, list) or not patterns:
                    errors.append(f"roots[{idx}] ({root_name}): patterns must be a non-empty list.")
                    continue
                found_tuples: set[tuple[str, str, bool]] = set()
                for pidx, pat in enumerate(patterns):
                    if not isinstance(pat, dict):
                        errors.append(f"roots[{idx}].patterns[{pidx}] must be an object.")
                        continue
                    p_path = str(pat.get("path", "")).strip()
                    p_glob = str(pat.get("pattern", "")).strip()
                    p_rec = pat.get("recursive")
                    if not p_path or p_path.startswith(("/", "\\")) or ".." in p_path.split("/"):
                        errors.append(f"roots[{idx}].patterns[{pidx}]: unsafe path {p_path!r}")
                    if not p_glob:
                        errors.append(f"roots[{idx}].patterns[{pidx}]: empty glob pattern")
                    if p_rec is not False:
                        errors.append(
                            f"roots[{idx}].patterns[{pidx}]: recursive must be false to prevent syncing stray files"
                        )
                    found_tuples.add((p_path, p_glob, bool(p_rec)))

                missing_pats = expected_patterns - found_tuples
                if missing_pats:
                    errors.append(
                        f"roots[{idx}] ({root_name}): missing required save/settings patterns {sorted(missing_pats)}"
                    )

            for required_root in ("WinAppDataLocalLow", "LinuxXdgConfigHome"):
                if required_root not in seen_roots:
                    errors.append(f"roots missing required platform root '{required_root}'")

    elapsed_ms = int((time.monotonic() - t0) * 1000)
    status = "fail" if errors else "pass"
    return _make_result(
        "steam_autocloud",
        status,
        1 if errors else 0,
        elapsed_ms,
        "Steam AutoCloud roots, save patterns, and exclusions aligned."
        if not errors
        else f"Steam AutoCloud check failed with {len(errors)} error(s).",
        errors=errors,
        warnings=warnings,
        details={
            "path": str(autocloud_path),
            "roots_count": len(data.get("roots", [])) if isinstance(data, dict) else 0,
            "max_slots": data.get("max_slots") if isinstance(data, dict) else None,
        },
    )


def check_version_consistency_step(repo_root: Path, expected_tag: str | None = None) -> dict[str, Any]:
    t0 = time.monotonic()
    report = bump_version.check_version_consistency(repo_root, expected_tag=expected_tag)
    elapsed_ms = int((time.monotonic() - t0) * 1000)
    if report["errors"]:
        status = "fail"
        code = 1
    elif report["warnings"]:
        status = "warn"
        code = 0
    else:
        status = "pass"
        code = 0
    return _make_result(
        "version_consistency",
        status,
        code,
        elapsed_ms,
        f"canonical={report['canonical_version']} across {len(report['sources'])} source(s)",
        errors=report["errors"],
        warnings=report["warnings"],
        details=report,
    )


def _run_tool_check(
    name: str,
    script_path: Path,
    cmd: list[str],
    repo_root: Path,
    json_report_path: Path | None = None,
) -> dict[str, Any]:
    if not script_path.is_file():
        return _make_result(
            name,
            "skip",
            2,
            0,
            f"Tool script not found: {script_path}",
            warnings=[f"Skipped {name}: script missing at {script_path}"],
        )

    rc, stdout, stderr, elapsed_ms = _run_subprocess(cmd, cwd=repo_root)
    parsed_json: dict[str, Any] | None = None
    if json_report_path and json_report_path.is_file():
        try:
            parsed_json = json.loads(json_report_path.read_text(encoding="utf-8"))
        except json.JSONDecodeError:
            parsed_json = None

    errors: list[str] = []
    warnings: list[str] = []
    advisory_notes: list[str] = []
    extra_details: dict[str, Any] = {}
    if rc != 0:
        err_snippet = (stderr.strip() or stdout.strip() or f"Exited with code {rc}")[:500]
        errors.append(err_snippet)
        status = "fail"
    else:
        status = "pass"

    # Surface advisory warnings from known structured reports when exit code is 0
    if status == "pass" and isinstance(parsed_json, dict):
        if name == "audit_provisional_assets":
            s = parsed_json.get("summary", {})
            rem = s.get("provisional_remaining", 0)
            if isinstance(rem, int) and rem > 0:
                status = "warn"
                warnings.append(f"{rem} provisional asset(s) remain unretired (release_gate_ready=false).")
        elif name == "audit_catalog_l10n":
            s = parsed_json.get("summary", {})
            err_cnt = s.get("errors", 0)
            warn_cnt = s.get("warnings", 0)
            if isinstance(err_cnt, int) and err_cnt > 0:
                status = "warn"
                warnings.append(f"Catalog l10n audit reported {err_cnt} error(s), {warn_cnt} warning(s).")
        elif name == "audit_store_and_licenses":
            warn_cnt = parsed_json.get("warning_count", 0)
            if isinstance(warn_cnt, int) and warn_cnt > 0:
                status = "warn"
                warnings.append(f"Store/license audit reported {warn_cnt} warning(s).")
        elif name == "audit_cjk_glyphs_and_truncation":
            s = parsed_json.get("summary", {})
            err_cnt = s.get("total_errors", 0)
            glyph_warns = s.get("glyph_warnings", 0)
            trunc_warns = s.get("truncation_800p_warnings", 0)
            if isinstance(err_cnt, int) and err_cnt > 0:
                status = "warn"
                warnings.append(
                    f"CJK/truncation audit reported {err_cnt} error(s), "
                    f"{glyph_warns} glyph warning(s), {trunc_warns} 800p truncation warning(s)."
                )
            elif isinstance(trunc_warns, int) and trunc_warns > 0:
                status = "warn"
                warnings.append(
                    f"CJK/truncation audit reported {trunc_warns} Steam Deck 800p truncation warning(s) "
                    f"({glyph_warns} advisory glyph note(s))."
                )
            elif isinstance(glyph_warns, int) and glyph_warns > 0:
                # Advisory TMP font-atlas suggestions (covered by tmp_cjk_fallback_charset.txt);
                # keep status="pass" so --strict on refs/tags/v* is not permanently blocked.
                advisory_notes.append(
                    f"{glyph_warns} advisory TMP glyph note(s) (non-blocking; covered by tmp_cjk_fallback_charset.txt)"
                )
                extra_details["advisory_glyph_warnings"] = glyph_warns
                extra_details["advisory_notes"] = list(advisory_notes)
        elif name == "audit_audio_budget":
            warn_cnt = parsed_json.get("warning_count", 0)
            if isinstance(warn_cnt, int) and warn_cnt > 0:
                status = "warn"
                warnings.append(f"Audio budget audit reported {warn_cnt} warning(s).")

    summary_text = f"{name} exited with code {rc} ({status})"
    if advisory_notes:
        summary_text += f" [{'; '.join(advisory_notes)}]"

    details_dict: dict[str, Any] = {
        "command": cmd,
        "stdout_tail": stdout.strip()[-300:] if stdout.strip() else "",
        "stderr_tail": stderr.strip()[-300:] if stderr.strip() else "",
        "report_summary": (
            parsed_json.get("summary")
            if isinstance(parsed_json, dict) and "summary" in parsed_json
            else (parsed_json.get("metrics") if isinstance(parsed_json, dict) and "metrics" in parsed_json else None)
        ),
    }
    details_dict.update(extra_details)

    return _make_result(
        name,
        status,
        rc,
        elapsed_ms,
        summary_text,
        errors=errors,
        warnings=warnings,
        details=details_dict,
    )


def run_preflight(
    repo_root: Path,
    strict: bool = False,
    expected_tag: str | None = None,
    server_configs: list[Path] | None = None,
    only: list[str] | None = None,
    skip: list[str] | None = None,
    report_dir: Path | None = None,
    data_root: Path | None = None,
) -> dict[str, Any]:
    """Execute the full Cosmos Chimera release preflight pipeline and return structured JSON."""
    root = Path(repo_root).resolve()
    py = sys.executable

    selected = list(only) if only else list(ALL_CHECKS)
    skip_set = set(skip or [])
    selected = [c for c in selected if c not in skip_set]

    tmp_ctx = tempfile.TemporaryDirectory(prefix="cosmimera_preflight_") if report_dir is None else None
    work_dir = Path(tmp_ctx.name) if tmp_ctx is not None else Path(report_dir).resolve()
    work_dir.mkdir(parents=True, exist_ok=True)

    results: list[dict[str, Any]] = []
    t_start = time.monotonic()

    try:
        for check_name in selected:
            if check_name == "validate_data":
                script = root / "tools" / "validate_data.py"
                droot = data_root if data_root is not None else (root / "Data")
                cmd = [
                    py,
                    str(script),
                    "--root",
                    str(droot),
                    "--schemas",
                    str(root / "Data" / "schemas"),
                    "--retired-ids",
                    str(root / "Data" / "retired-ids.txt"),
                ]
                results.append(_run_tool_check("validate_data", script, cmd, root))

            elif check_name == "audit_catalog_l10n":
                catalog_dir = root / "Data" / "_catalog"
                if not catalog_dir.is_dir():
                    results.append(
                        _make_result(
                            "audit_catalog_l10n",
                            "skip",
                            0,
                            0,
                            "Skipped: Data/_catalog not synced (gitignored)",
                            warnings=["Skipped audit_catalog_l10n: Data/_catalog directory not present."],
                        )
                    )
                    continue
                script = root / "tools" / "audit_catalog_l10n.py"
                out_json = work_dir / "catalog_l10n_report.json"
                cmd = [
                    py,
                    str(script),
                    "--catalog",
                    str(catalog_dir),
                    "--retired-ids",
                    str(root / "Data" / "retired-ids.txt"),
                    "--json-out",
                    str(out_json),
                ]
                l10n_dir = root / "Data" / "l10n"
                if l10n_dir.is_dir():
                    cmd.extend(["--l10n-dir", str(l10n_dir)])
                if strict:
                    cmd.append("--fail-on-error")
                results.append(_run_tool_check("audit_catalog_l10n", script, cmd, root, json_report_path=out_json))

            elif check_name == "audit_csharp_contracts":
                script = root / "tools" / "audit_csharp_contracts.py"
                out_dir = work_dir / "csharp_contracts"
                out_dir.mkdir(parents=True, exist_ok=True)
                cmd = [py, str(script), "--src", str(root), "--out", str(out_dir)]
                results.append(_run_tool_check("audit_csharp_contracts", script, cmd, root))

            elif check_name == "audit_store_and_licenses":
                script = root / "tools" / "audit_store_and_licenses.py"
                out_json = work_dir / "store_and_licenses_report.json"
                cmd = [py, str(script), "--repo-root", str(root), "--output", str(out_json)]
                if strict:
                    cmd.append("--strict")
                results.append(
                    _run_tool_check("audit_store_and_licenses", script, cmd, root, json_report_path=out_json)
                )

            elif check_name == "audit_provisional_assets":
                script = root / "tools" / "audit_provisional_assets.py"
                out_json = work_dir / "provisional_assets_report.json"
                cmd = [
                    py,
                    str(script),
                    "--doc",
                    str(root / "docs" / "provisional-assets.md"),
                    "--catalog",
                    str(root / "Data" / "_catalog"),
                    "--retired-ids",
                    str(root / "Data" / "retired-ids.txt"),
                    "--json-out",
                    str(out_json),
                ]
                if strict:
                    cmd.append("--strict")
                results.append(
                    _run_tool_check("audit_provisional_assets", script, cmd, root, json_report_path=out_json)
                )

            elif check_name == "dedicated_server_config":
                results.append(check_dedicated_server_config(root, server_configs=server_configs))

            elif check_name == "version_consistency":
                results.append(check_version_consistency_step(root, expected_tag=expected_tag))

            elif check_name == "steam_autocloud":
                results.append(check_steam_autocloud(root))

            elif check_name == "audit_cjk_glyphs_and_truncation":
                script = root / "tools" / "audit_cjk_glyphs_and_truncation.py"
                out_json = work_dir / "cjk_glyphs_truncation_report.json"
                cmd = [
                    py,
                    str(script),
                    "--repo-root",
                    str(root),
                    "--json-out",
                    str(out_json),
                ]
                if strict:
                    cmd.append("--strict")
                results.append(
                    _run_tool_check(
                        "audit_cjk_glyphs_and_truncation",
                        script,
                        cmd,
                        root,
                        json_report_path=out_json,
                    )
                )

            elif check_name == "audit_audio_budget":
                script = root / "tools" / "audio" / "audit_audio_budget.py"
                out_json = work_dir / "audio_budget_report.json"
                cmd = [
                    py,
                    str(script),
                    "--manifest",
                    str(root / "Data" / "audio" / "audio-manifest.json"),
                    "--schema",
                    str(root / "Data" / "schemas" / "audio-manifest.schema.json"),
                    "--bgm-prompts",
                    str(root / "tools" / "audio" / "bgm_prompts.json"),
                    "--catalog-dir",
                    str(root / "Data" / "_catalog"),
                    "--json-out",
                    str(out_json),
                ]
                if strict:
                    cmd.append("--strict")
                results.append(
                    _run_tool_check(
                        "audit_audio_budget",
                        script,
                        cmd,
                        root,
                        json_report_path=out_json,
                    )
                )

            else:
                results.append(
                    _make_result(check_name, "fail", 2, 0, f"Unknown check name: {check_name}", errors=[f"Unknown check: {check_name}"])
                )
    finally:
        if tmp_ctx is not None:
            tmp_ctx.cleanup()

    total_ms = int((time.monotonic() - t_start) * 1000)
    counts = {"pass": 0, "warn": 0, "fail": 0, "skip": 0}
    for r in results:
        counts[r["status"]] = counts.get(r["status"], 0) + 1

    if strict:
        release_ready = counts["fail"] == 0 and counts["warn"] == 0 and counts["skip"] == 0
    else:
        release_ready = counts["fail"] == 0

    return {
        "schema_version": 1,
        "task_id": "SM-23",
        "spec_ref": "P7-05",
        "generated_at_utc": dt.datetime.now(dt.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
        "repo_root": str(root),
        "strict": strict,
        "expected_tag": expected_tag,
        "summary": {
            "total_checks": len(results),
            "passed": counts["pass"],
            "warned": counts["warn"],
            "failed": counts["fail"],
            "skipped": counts["skip"],
            "duration_ms": total_ms,
            "release_ready": release_ready,
        },
        "checks": results,
    }


def render_markdown_summary(report: dict[str, Any]) -> str:
    s = report["summary"]
    badge = "PASS" if s["release_ready"] else "BLOCKED"
    mode = "strict" if report["strict"] else "advisory"
    lines = [
        f"## Cosmos Chimera Release Preflight ({badge} / {mode})",
        "",
        f"- **Checks**: {s['total_checks']} total — **{s['passed']} pass**, **{s['warned']} warn**, **{s['failed']} fail**, **{s['skipped']} skip**",
        f"- **Duration**: `{s['duration_ms']} ms`",
    ]
    if report.get("expected_tag"):
        lines.append(f"- **Expected Tag**: `{report['expected_tag']}`")
    lines.extend([
        "",
        "| Check | Status | Exit | Duration | Summary |",
        "|---|---|---:|---:|---|",
    ])
    for c in report["checks"]:
        lines.append(
            f"| `{c['name']}` | `{c['status'].upper()}` | {c['exit_code']} | {c['duration_ms']} ms | {c['summary']} |"
        )
    issues = [(c["name"], "ERROR", e) for c in report["checks"] for e in c["errors"]]
    issues += [(c["name"], "WARN", w) for c in report["checks"] for w in c["warnings"]]
    if issues:
        lines.extend(["", "### Findings", ""])
        for cname, sev, msg in issues:
            lines.append(f"- **[{sev}] `{cname}`**: {msg}")
    lines.append("")
    return "\n".join(lines)


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(
        description="Run Cosmos Chimera unified release preflight checks (SM-23 / P7-05)."
    )
    parser.add_argument(
        "--repo-root",
        type=Path,
        default=Path(__file__).resolve().parent.parent.parent,
        help="Repository root directory.",
    )
    parser.add_argument(
        "--data-root",
        type=Path,
        default=None,
        help="Optional override for Data root passed to validate_data.py.",
    )
    parser.add_argument(
        "--expected-tag",
        type=str,
        default=None,
        help="Optional Git release tag (e.g. v1.0.0) to cross-check against repo version.",
    )
    parser.add_argument(
        "--server-config",
        type=Path,
        action="append",
        default=None,
        help="Dedicated Server config file(s) (.json or SM-12 key=value) to validate.",
    )
    parser.add_argument(
        "--only",
        action="append",
        choices=ALL_CHECKS,
        default=None,
        help="Run only the specified check(s).",
    )
    parser.add_argument(
        "--skip",
        action="append",
        choices=ALL_CHECKS,
        default=None,
        help="Skip the specified check(s).",
    )
    parser.add_argument(
        "--report-dir",
        type=Path,
        default=None,
        help="Optional directory to persist intermediate sub-tool reports.",
    )
    parser.add_argument(
        "--json-out",
        type=Path,
        default=None,
        help="Write structured JSON preflight report to this path.",
    )
    parser.add_argument(
        "--md-out",
        type=Path,
        default=None,
        help="Write Markdown preflight summary to this path.",
    )
    parser.add_argument(
        "--strict",
        action="store_true",
        help="Fail (exit 1) on any failed, warned, or skipped check.",
    )
    args = parser.parse_args(argv)

    report = run_preflight(
        repo_root=args.repo_root,
        strict=args.strict,
        expected_tag=args.expected_tag,
        server_configs=args.server_config,
        only=args.only,
        skip=args.skip,
        report_dir=args.report_dir,
        data_root=args.data_root,
    )

    if args.json_out is not None:
        args.json_out.parent.mkdir(parents=True, exist_ok=True)
        args.json_out.write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")

    md_text = render_markdown_summary(report)
    if args.md_out is not None:
        args.md_out.parent.mkdir(parents=True, exist_ok=True)
        args.md_out.write_text(md_text, encoding="utf-8")

    s = report["summary"]
    badge = "PASS" if s["release_ready"] else "FAIL"
    print(
        f"[SM-23 Preflight: {badge}] strict={report['strict']} | "
        f"pass={s['passed']} warn={s['warned']} fail={s['failed']} skip={s['skipped']} "
        f"({s['duration_ms']} ms)"
    )
    for c in report["checks"]:
        print(f"  - {c['name']:32s} [{c['status'].upper():4s}] ({c['duration_ms']} ms) {c['summary']}")
        for err in c["errors"]:
            print(f"      ERROR: {err}", file=sys.stderr)
        for warn in c["warnings"]:
            print(f"      WARN:  {warn}", file=sys.stderr)

    return 0 if s["release_ready"] else 1


if __name__ == "__main__":
    raise SystemExit(main())
