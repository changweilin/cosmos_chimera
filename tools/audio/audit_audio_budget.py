#!/usr/bin/env python3
"""
SM-24 Audio Manifest & Steam Deck Memory Budget Auditor (P7-03)

Validates Data/audio/audio-manifest.json against Data/schemas/audio-manifest.schema.json,
verifies 10-element SFX recognition coverage, 25 BGM prompt alignment, full-catalog
BOSS/Mythic encounter slot coverage (including SM-13's 6 mythic beasts), mixer bus &
routing state completeness, and Steam Deck resident RAM budgets per LoadType
(ADPCM / Vorbis / Streaming).

Usage:
  python3 tools/audio/audit_audio_budget.py --strict --json-out audit_report.json
"""

from __future__ import annotations

import argparse
import json
import sys
from datetime import datetime, timezone
from pathlib import Path
from typing import Any

import jsonschema

CANONICAL_ELEMENTS = (
    "metal",
    "wood",
    "water",
    "fire",
    "earth",
    "ice",
    "wind",
    "thunder",
    "light",
    "shadow",
)

CANONICAL_BUSES = ("Master", "BGM", "SFX", "Ambient", "UI", "Voice")

CANONICAL_ROUTING_STATES = (
    "Exploration",
    "Dialogue",
    "NormalCombat",
    "Boss",
    "Mythic",
    "Underwater",
    "Paused",
)

CANONICAL_PLANET_BOSS_TIERS = ("asteroid", "dwarf_planet", "planet", "supergiant")

REQUIRED_ELEMENT_SLOTS = ("windup", "impact", "sustain")

REQUIRED_SM13_MYTHIC_LINES = (
    "line_mythic_earth_triceratops",
    "line_mythic_fire_tyrannosaur",
    "line_mythic_thunder_garuda",
    "line_mythic_water_kunpeng",
    "line_mythic_wind_pterosaur",
    "line_mythic_wood_sauropod",
)


def compute_clip_ram_kb(clip: dict[str, Any], load_type_policies: dict[str, Any]) -> float:
    """Deterministically estimate resident RAM in KiB for a single audio clip."""
    load_type = clip.get("load_type")
    policy = load_type_policies.get(load_type, {})
    dur = float(clip.get("duration_sec", 0.0))
    sr = int(clip.get("sample_rate_hz", policy.get("default_sample_rate_hz", 44100)))
    ch = int(clip.get("channels", policy.get("default_channels", 1)))
    variations = int(clip.get("variations", 1))

    if load_type == "ADPCM":
        bits_per_sample = int(policy.get("adpcm_bits_per_sample", 4))
        bytes_total = dur * sr * ch * (bits_per_sample / 8.0) * variations
        return round(bytes_total / 1024.0, 2)

    if load_type == "Vorbis":
        bitrate_kbps = float(clip.get("bitrate_kbps", policy.get("default_bitrate_kbps", 128.0)))
        bytes_total = dur * (bitrate_kbps * 1000.0 / 8.0) * variations
        return round(bytes_total / 1024.0, 2)

    if load_type == "Streaming":
        return float(policy.get("header_overhead_kb_per_clip", 8.0))

    raise ValueError(f"Unsupported load_type: {load_type!r}")


def _load_json(path: Path) -> Any:
    return json.loads(path.read_text(encoding="utf-8"))


def _collect_all_clips(manifest: dict[str, Any]) -> list[tuple[str, dict[str, Any]]]:
    """Collect (origin_label, clip_dict) for every audio asset in the manifest."""
    clips: list[tuple[str, dict[str, Any]]] = []

    for prof in manifest.get("element_sfx_profiles", []):
        elem = prof.get("element", "unknown")
        slots = prof.get("slots", {})
        for phase, slot in slots.items():
            clips.append((f"element:{elem}.{phase}", slot))

    for track in manifest.get("bgm_tracks", []):
        clips.append((f"bgm:{track.get('id', 'unknown')}", track))

    for enc in manifest.get("boss_mythic_encounters", []):
        eid = enc.get("encounter_id", "unknown")
        for key in ("intro_stinger_slot", "enrage_stinger_slot", "overload_stinger_slot"):
            if key in enc:
                clips.append((f"encounter:{eid}.{key}", enc[key]))

    for slot in manifest.get("shared_sfx_pools", []):
        clips.append((f"shared:{slot.get('slot_id', 'unknown')}", slot))

    return clips


def run_audit(
    manifest_path: Path,
    schema_path: Path,
    bgm_prompts_path: Path | None = None,
    catalog_dir: Path | None = None,
) -> dict[str, Any]:
    """Run all SM-24 audio manifest & memory budget checks and return a structured report."""
    errors: list[dict[str, Any]] = []
    warnings: list[dict[str, Any]] = []

    def add_error(code: str, message: str, path: str = "") -> None:
        errors.append({"code": code, "severity": "error", "path": path, "message": message})

    def add_warning(code: str, message: str, path: str = "") -> None:
        warnings.append({"code": code, "severity": "warning", "path": path, "message": message})

    # 1. Load & validate JSON Schema
    if not manifest_path.exists():
        add_error("MANIFEST_NOT_FOUND", f"Audio manifest not found: {manifest_path}")
        return _finalize_report(manifest_path, schema_path, errors, warnings, {})

    if not schema_path.exists():
        add_error("SCHEMA_NOT_FOUND", f"Audio schema not found: {schema_path}")
        return _finalize_report(manifest_path, schema_path, errors, warnings, {})

    try:
        manifest = _load_json(manifest_path)
    except json.JSONDecodeError as exc:
        add_error("MANIFEST_INVALID_JSON", f"Failed to parse manifest JSON: {exc}")
        return _finalize_report(manifest_path, schema_path, errors, warnings, {})

    try:
        schema = _load_json(schema_path)
    except json.JSONDecodeError as exc:
        add_error("SCHEMA_INVALID_JSON", f"Failed to parse schema JSON: {exc}")
        return _finalize_report(manifest_path, schema_path, errors, warnings, {})

    jsonschema.Draft202012Validator.check_schema(schema)
    validator = jsonschema.Draft202012Validator(schema)
    schema_errs = sorted(validator.iter_errors(manifest), key=lambda e: list(e.path))
    for err in schema_errs:
        loc = ".".join(str(p) for p in err.path)
        add_error("SCHEMA_VALIDATION_ERROR", err.message, loc)

    # 2. Check Buses & Routing States completeness
    bus_ids = [b.get("id") for b in manifest.get("buses", [])]
    missing_buses = [b for b in CANONICAL_BUSES if b not in bus_ids]
    if missing_buses:
        add_error("MISSING_BUSES", f"Missing canonical audio buses: {missing_buses}", "buses")
    if len(bus_ids) != len(set(bus_ids)):
        add_error("DUPLICATE_BUSES", "Duplicate bus IDs found in buses.", "buses")

    state_ids = [s.get("state_id") for s in manifest.get("routing_states", [])]
    missing_states = [s for s in CANONICAL_ROUTING_STATES if s not in state_ids]
    if missing_states:
        add_error("MISSING_ROUTING_STATES", f"Missing canonical routing states: {missing_states}", "routing_states")
    if len(state_ids) != len(set(state_ids)):
        add_error("DUPLICATE_ROUTING_STATES", "Duplicate state_id found in routing_states.", "routing_states")

    # 3. Check 10-Element SFX profiles
    elem_profiles = manifest.get("element_sfx_profiles", [])
    seen_elements: list[str] = []
    seen_transients: set[str] = set()
    element_slot_count = 0
    for prof in elem_profiles:
        elem = prof.get("element", "")
        seen_elements.append(elem)
        band = prof.get("primary_band_hz", {})
        if band.get("min_hz", 0) >= band.get("max_hz", 0):
            add_error(
                "INVALID_FREQUENCY_BAND",
                f"Element '{elem}' has min_hz ({band.get('min_hz')}) >= max_hz ({band.get('max_hz')}).",
                f"element_sfx_profiles.{elem}.primary_band_hz",
            )
        transient = prof.get("transient_character", "")
        if transient in seen_transients:
            add_warning(
                "DUPLICATE_TRANSIENT_CHARACTER",
                f"Element '{elem}' shares transient_character '{transient}' with another element.",
                f"element_sfx_profiles.{elem}.transient_character",
            )
        seen_transients.add(transient)

        slots = prof.get("slots", {})
        for phase in REQUIRED_ELEMENT_SLOTS:
            if phase not in slots:
                add_error(
                    "MISSING_ELEMENT_SLOT",
                    f"Element '{elem}' is missing required '{phase}' slot.",
                    f"element_sfx_profiles.{elem}.slots",
                )
            else:
                element_slot_count += 1

    missing_elements = [e for e in CANONICAL_ELEMENTS if e not in seen_elements]
    if missing_elements:
        add_error("MISSING_ELEMENTS", f"Missing canonical elements: {missing_elements}", "element_sfx_profiles")
    if len(seen_elements) != len(set(seen_elements)):
        add_error("DUPLICATE_ELEMENTS", "Duplicate element entries found in element_sfx_profiles.", "element_sfx_profiles")

    # 4. Check 25 BGM tracks alignment with bgm_prompts.json
    bgm_tracks = manifest.get("bgm_tracks", [])
    bgm_by_id: dict[str, dict[str, Any]] = {}
    for track in bgm_tracks:
        tid = track.get("id", "")
        if tid in bgm_by_id:
            add_error("DUPLICATE_BGM_ID", f"Duplicate BGM track ID: {tid}", f"bgm_tracks.{tid}")
        bgm_by_id[tid] = track
        if track.get("load_type") != "Streaming":
            add_error(
                "BGM_NON_STREAMING",
                f"BGM track '{tid}' must use LoadType 'Streaming', got {track.get('load_type')!r}.",
                f"bgm_tracks.{tid}.load_type",
            )
        if track.get("loop_end_sec", 0) <= track.get("loop_start_sec", 0):
            add_error(
                "INVALID_BGM_LOOP",
                f"BGM track '{tid}' has loop_end_sec <= loop_start_sec.",
                f"bgm_tracks.{tid}",
            )

    bgm_alignment_checked = False
    if bgm_prompts_path is not None and bgm_prompts_path.exists():
        bgm_alignment_checked = True
        prompts_data = _load_json(bgm_prompts_path)
        prompt_tracks = prompts_data.get("tracks", [])
        prompt_by_id = {t["id"]: t for t in prompt_tracks}
        missing_bgm = sorted(set(prompt_by_id) - set(bgm_by_id))
        extra_bgm = sorted(set(bgm_by_id) - set(prompt_by_id))
        if missing_bgm:
            add_error("BGM_MISSING_FROM_MANIFEST", f"BGM tracks in bgm_prompts.json missing from manifest: {missing_bgm}", "bgm_tracks")
        if extra_bgm:
            add_error("BGM_EXTRA_IN_MANIFEST", f"BGM tracks in manifest not in bgm_prompts.json: {extra_bgm}", "bgm_tracks")
        for tid, ptrack in prompt_by_id.items():
            if tid in bgm_by_id:
                mtrack = bgm_by_id[tid]
                if mtrack.get("mood") != ptrack.get("mood"):
                    add_error(
                        "BGM_MOOD_MISMATCH",
                        f"BGM '{tid}' mood '{mtrack.get('mood')}' != bgm_prompts.json mood '{ptrack.get('mood')}'.",
                        f"bgm_tracks.{tid}.mood",
                    )
                if mtrack.get("scene") != ptrack.get("scene"):
                    add_warning(
                        "BGM_SCENE_LABEL_MISMATCH",
                        f"BGM '{tid}' scene '{mtrack.get('scene')}' != bgm_prompts.json scene '{ptrack.get('scene')}'.",
                        f"bgm_tracks.{tid}.scene",
                    )

    # 5. Check BOSS & Mythic encounters coverage (4 planet tiers + 10 trial bosses + 6 SM-13 mythic beasts)
    encounters = manifest.get("boss_mythic_encounters", [])
    seen_enc_ids: set[str] = set()
    planet_tiers_covered: set[str] = set()
    trial_boss_lines_covered: set[str] = set()
    mythic_lines_covered: set[str] = set()

    for enc in encounters:
        eid = enc.get("encounter_id", "")
        if eid in seen_enc_ids:
            add_error("DUPLICATE_ENCOUNTER_ID", f"Duplicate encounter_id: {eid}", f"boss_mythic_encounters.{eid}")
        seen_enc_ids.add(eid)

        for field in ("bgm_track_id", "phase2_bgm_track_id"):
            ref = enc.get(field, "")
            if ref not in bgm_by_id:
                add_error(
                    "UNKNOWN_ENCOUNTER_BGM",
                    f"Encounter '{eid}' references unknown {field} '{ref}'.",
                    f"boss_mythic_encounters.{eid}.{field}",
                )

        kind = enc.get("kind")
        if kind == "planet_boss" and enc.get("boss_scale_tier"):
            planet_tiers_covered.add(enc["boss_scale_tier"])
        elif kind == "trial_boss" and enc.get("line_id"):
            trial_boss_lines_covered.add(enc["line_id"])
        elif kind == "mythic_beast" and enc.get("line_id"):
            mythic_lines_covered.add(enc["line_id"])

    missing_planet_tiers = [t for t in CANONICAL_PLANET_BOSS_TIERS if t not in planet_tiers_covered]
    if missing_planet_tiers:
        add_error("MISSING_PLANET_BOSS_TIERS", f"Missing planet boss tiers: {missing_planet_tiers}", "boss_mythic_encounters")

    missing_mythics = [m for m in REQUIRED_SM13_MYTHIC_LINES if m not in mythic_lines_covered]
    if missing_mythics:
        add_error("MISSING_MYTHIC_ENCOUNTERS", f"Missing SM-13 mythic lines: {missing_mythics}", "boss_mythic_encounters")

    # Optional cross-check against Data/_catalog/
    catalog_crosscheck = {"checked": False, "expected_trial_bosses": 0, "expected_mythic_lines": len(REQUIRED_SM13_MYTHIC_LINES)}
    if catalog_dir is not None and catalog_dir.exists():
        catalog_crosscheck["checked"] = True
        links_file = catalog_dir / "character-creature-links.json"
        if links_file.exists():
            links_data = _load_json(links_file)
            expected_trial_lines = {w["trial_boss_line_id"] for w in links_data.get("trial_wardens", [])}
            catalog_crosscheck["expected_trial_bosses"] = len(expected_trial_lines)
            missing_trials = sorted(expected_trial_lines - trial_boss_lines_covered)
            if missing_trials:
                add_error(
                    "MISSING_TRIAL_BOSS_ENCOUNTERS",
                    f"Trial boss lines from character-creature-links.json missing from audio manifest: {missing_trials}",
                    "boss_mythic_encounters",
                )
        mythic_file = catalog_dir / "creatures" / "p5-11-mythic-beasts-draft-01--creatures.json"
        if mythic_file.exists():
            mraw = _load_json(mythic_file)
            mlist = mraw if isinstance(mraw, list) else mraw.get("creatures", [])
            expected_mythic = {c["line_id"] for c in mlist if c.get("mythic")}
            catalog_crosscheck["expected_mythic_lines"] = len(expected_mythic)
            missing_cat_mythics = sorted(expected_mythic - mythic_lines_covered)
            if missing_cat_mythics:
                add_error(
                    "MISSING_CATALOG_MYTHIC_LINES",
                    f"Mythic lines from catalog missing from audio manifest: {missing_cat_mythics}",
                    "boss_mythic_encounters",
                )

    # 6. Global slot_id uniqueness & Steam Deck Memory Budget calculation
    budget_policy = manifest.get("memory_budget_policy", {})
    load_type_policies = budget_policy.get("load_type_policies", {})
    total_budget_mb = float(budget_policy.get("total_audio_ram_budget_mb", 64.0))
    warn_pct = float(budget_policy.get("warning_threshold_percent", 85.0))

    all_clips = _collect_all_clips(manifest)
    seen_slot_ids: set[str] = set()
    kb_by_load_type: dict[str, float] = {"ADPCM": 0.0, "Vorbis": 0.0, "Streaming": 0.0}
    clip_count_by_load_type: dict[str, int] = {"ADPCM": 0, "Vorbis": 0, "Streaming": 0}

    for origin, clip in all_clips:
        slot_id = clip.get("slot_id") or clip.get("id")
        if slot_id:
            if slot_id in seen_slot_ids:
                add_error("DUPLICATE_SLOT_ID", f"Duplicate audio slot/track ID '{slot_id}' at {origin}.", origin)
            seen_slot_ids.add(slot_id)

        lt = clip.get("load_type")
        if lt not in kb_by_load_type:
            add_error("UNKNOWN_LOAD_TYPE", f"Unknown load_type {lt!r} at {origin}.", origin)
            continue

        policy = load_type_policies.get(lt, {})
        max_dur = float(policy.get("max_clip_duration_sec", 9999.0))
        dur = float(clip.get("duration_sec", 0.0))
        if dur > max_dur:
            add_error(
                "CLIP_DURATION_EXCEEDS_LOAD_TYPE_CAP",
                f"Clip '{slot_id}' ({lt}) duration {dur}s exceeds LoadType cap {max_dur}s.",
                origin,
            )

        computed_kb = compute_clip_ram_kb(clip, load_type_policies)
        declared_kb = float(clip.get("estimated_ram_kb", 0.0))
        if abs(declared_kb - computed_kb) > max(1.0, computed_kb * 0.05):
            add_warning(
                "RAM_ESTIMATE_DRIFT",
                f"Clip '{slot_id}' declared estimated_ram_kb={declared_kb} differs from computed {computed_kb} KiB.",
                origin,
            )

        kb_by_load_type[lt] += computed_kb
        clip_count_by_load_type[lt] += 1

    # Add active streaming ring buffers for Streaming LoadType
    streaming_policy = load_type_policies.get("Streaming", {})
    stream_buf_kb = float(streaming_policy.get("stream_buffer_kb_per_active_track", 256.0))
    max_streams = int(streaming_policy.get("max_concurrent_streams", 2))
    active_streaming_buffer_kb = stream_buf_kb * max_streams
    kb_by_load_type["Streaming"] += active_streaming_buffer_kb

    load_type_summary: dict[str, Any] = {}
    total_used_kb = 0.0
    for lt in ("ADPCM", "Vorbis", "Streaming"):
        used_kb = round(kb_by_load_type[lt], 2)
        used_mb = round(used_kb / 1024.0, 4)
        cap_mb = float(load_type_policies.get(lt, {}).get("ram_budget_mb", 0.0))
        util_pct = round((used_mb / cap_mb) * 100.0, 2) if cap_mb > 0 else 0.0
        total_used_kb += used_kb

        load_type_summary[lt] = {
            "clip_count": clip_count_by_load_type[lt],
            "estimated_ram_kb": used_kb,
            "estimated_ram_mb": used_mb,
            "budget_mb": cap_mb,
            "utilization_pct": util_pct,
            "within_budget": used_mb <= cap_mb if cap_mb > 0 else False,
        }
        if cap_mb > 0 and used_mb > cap_mb:
            add_error(
                "LOAD_TYPE_BUDGET_EXCEEDED",
                f"LoadType '{lt}' resident RAM {used_mb:.4f} MB exceeds budget {cap_mb:.2f} MB.",
                f"memory_budget_policy.load_type_policies.{lt}",
            )
        elif cap_mb > 0 and util_pct >= warn_pct:
            add_warning(
                "LOAD_TYPE_BUDGET_WARNING",
                f"LoadType '{lt}' resident RAM utilization {util_pct:.2f}% >= warning threshold {warn_pct:.0f}%.",
                f"memory_budget_policy.load_type_policies.{lt}",
            )

    total_used_mb = round(total_used_kb / 1024.0, 4)
    total_util_pct = round((total_used_mb / total_budget_mb) * 100.0, 2) if total_budget_mb > 0 else 0.0
    if total_used_mb > total_budget_mb:
        add_error(
            "TOTAL_RAM_BUDGET_EXCEEDED",
            f"Total audio resident RAM {total_used_mb:.4f} MB exceeds Steam Deck cap {total_budget_mb:.2f} MB.",
            "memory_budget_policy.total_audio_ram_budget_mb",
        )
    elif total_util_pct >= warn_pct:
        add_warning(
            "TOTAL_RAM_BUDGET_WARNING",
            f"Total audio resident RAM utilization {total_util_pct:.2f}% >= warning threshold {warn_pct:.0f}%.",
            "memory_budget_policy.total_audio_ram_budget_mb",
        )

    metrics = {
        "schema_valid": len(schema_errs) == 0,
        "buses_count": len(bus_ids),
        "routing_states_count": len(state_ids),
        "elements_covered": len(set(seen_elements) & set(CANONICAL_ELEMENTS)),
        "elements_expected": len(CANONICAL_ELEMENTS),
        "element_sfx_slots": element_slot_count,
        "bgm_tracks_count": len(bgm_by_id),
        "bgm_prompts_aligned": bgm_alignment_checked and not any(
            e["code"].startswith("BGM_") for e in errors
        ),
        "boss_mythic_encounters_count": len(encounters),
        "planet_boss_tiers_covered": len(planet_tiers_covered),
        "trial_boss_lines_covered": len(trial_boss_lines_covered),
        "mythic_lines_covered": len(mythic_lines_covered),
        "shared_sfx_pools_count": len(manifest.get("shared_sfx_pools", [])),
        "total_audio_clips": len(all_clips),
        "catalog_crosscheck": catalog_crosscheck,
        "memory_budget": {
            "target_platform": budget_policy.get("target_platform", "steam_deck"),
            "total_estimated_ram_kb": round(total_used_kb, 2),
            "total_estimated_ram_mb": total_used_mb,
            "total_budget_mb": total_budget_mb,
            "total_utilization_pct": total_util_pct,
            "warning_threshold_percent": warn_pct,
            "active_streaming_buffer_kb": active_streaming_buffer_kb,
            "within_budget": total_used_mb <= total_budget_mb,
            "by_load_type": load_type_summary,
        },
    }

    return _finalize_report(manifest_path, schema_path, errors, warnings, metrics)


def _finalize_report(
    manifest_path: Path,
    schema_path: Path,
    errors: list[dict[str, Any]],
    warnings: list[dict[str, Any]],
    metrics: dict[str, Any],
) -> dict[str, Any]:
    return {
        "tool": "tools/audio/audit_audio_budget.py",
        "spec": "cosmimera-audio-audit/1",
        "audited_at_utc": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
        "manifest_path": str(manifest_path),
        "schema_path": str(schema_path),
        "status": "PASS" if len(errors) == 0 else "FAIL",
        "error_count": len(errors),
        "warning_count": len(warnings),
        "metrics": metrics,
        "errors": errors,
        "warnings": warnings,
    }


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(
        description="Audit Cosmos Chimera audio manifest schema, coverage, and Steam Deck RAM budget."
    )
    parser.add_argument(
        "--manifest",
        type=Path,
        default=Path("Data/audio/audio-manifest.json"),
        help="Path to audio-manifest.json",
    )
    parser.add_argument(
        "--schema",
        type=Path,
        default=Path("Data/schemas/audio-manifest.schema.json"),
        help="Path to audio-manifest.schema.json",
    )
    parser.add_argument(
        "--bgm-prompts",
        type=Path,
        default=Path("tools/audio/bgm_prompts.json"),
        help="Path to tools/audio/bgm_prompts.json for 25-track alignment check",
    )
    parser.add_argument(
        "--catalog-dir",
        type=Path,
        default=Path("Data/_catalog"),
        help="Path to Data/_catalog for BOSS/Mythic cross-check",
    )
    parser.add_argument(
        "--strict",
        action="store_true",
        help="Fail with exit code 1 on any error or warning (CI gate mode)",
    )
    parser.add_argument(
        "--json-out",
        type=Path,
        default=None,
        help="Write structured JSON audit report to this path",
    )
    args = parser.parse_args(argv)

    report = run_audit(
        manifest_path=args.manifest,
        schema_path=args.schema,
        bgm_prompts_path=args.bgm_prompts,
        catalog_dir=args.catalog_dir,
    )

    if args.json_out is not None:
        args.json_out.parent.mkdir(parents=True, exist_ok=True)
        args.json_out.write_text(
            json.dumps(report, ensure_ascii=False, indent=2) + "\n",
            encoding="utf-8",
        )

    mem = report.get("metrics", {}).get("memory_budget", {})
    print(
        f"[audit_audio_budget] status={report['status']} "
        f"errors={report['error_count']} warnings={report['warning_count']} "
        f"ram={mem.get('total_estimated_ram_mb', 0):.4f}/{mem.get('total_budget_mb', 0):.1f} MB "
        f"({mem.get('total_utilization_pct', 0):.2f}%)"
    )

    if report["error_count"] > 0:
        for err in report["errors"]:
            print(f"  ERROR [{err['code']}] {err['path']}: {err['message']}", file=sys.stderr)
        return 1

    if args.strict and report["warning_count"] > 0:
        for warn in report["warnings"]:
            print(f"  WARN  [{warn['code']}] {warn['path']}: {warn['message']}", file=sys.stderr)
        return 1

    return 0


if __name__ == "__main__":
    raise SystemExit(main())
