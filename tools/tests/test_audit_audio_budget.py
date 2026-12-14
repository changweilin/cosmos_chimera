"""Unit & integration tests for tools/audio/audit_audio_budget.py (SM-24 / P7-03)."""

from __future__ import annotations

import copy
import json
import sys
from pathlib import Path

import pytest

REPO_ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(REPO_ROOT / "tools" / "audio"))

import audit_audio_budget as auditor  # noqa: E402

MANIFEST_PATH = REPO_ROOT / "Data" / "audio" / "audio-manifest.json"
SCHEMA_PATH = REPO_ROOT / "Data" / "schemas" / "audio-manifest.schema.json"
BGM_PROMPTS_PATH = REPO_ROOT / "tools" / "audio" / "bgm_prompts.json"
CATALOG_DIR = REPO_ROOT / "Data" / "_catalog"


def _load_valid_manifest() -> dict:
    return json.loads(MANIFEST_PATH.read_text(encoding="utf-8"))


def _write_manifest(tmp_path: Path, data: dict) -> Path:
    p = tmp_path / "audio-manifest.json"
    p.write_text(json.dumps(data, ensure_ascii=False, indent=2), encoding="utf-8")
    return p


def test_repo_manifest_passes_strict_audit_and_cli_json_out(tmp_path: Path) -> None:
    report_out = tmp_path / "audit_report.json"
    rc = auditor.main(
        [
            "--manifest",
            str(MANIFEST_PATH),
            "--schema",
            str(SCHEMA_PATH),
            "--bgm-prompts",
            str(BGM_PROMPTS_PATH),
            "--catalog-dir",
            str(CATALOG_DIR),
            "--strict",
            "--json-out",
            str(report_out),
        ]
    )
    assert rc == 0
    assert report_out.exists()
    report = json.loads(report_out.read_text(encoding="utf-8"))
    assert report["status"] == "PASS"
    assert report["error_count"] == 0
    assert report["warning_count"] == 0

    m = report["metrics"]
    assert m["schema_valid"] is True
    assert m["elements_covered"] == 10
    assert m["element_sfx_slots"] == 30
    assert m["bgm_tracks_count"] == 25
    assert m["bgm_prompts_aligned"] is True
    assert m["planet_boss_tiers_covered"] == 4
    assert m["trial_boss_lines_covered"] == 10
    assert m["mythic_lines_covered"] == 6
    assert m["boss_mythic_encounters_count"] == 20
    assert m["memory_budget"]["within_budget"] is True
    assert m["memory_budget"]["total_estimated_ram_mb"] < m["memory_budget"]["total_budget_mb"]


def test_schema_violation_detected(tmp_path: Path) -> None:
    data = _load_valid_manifest()
    data["spec"] = "wrong-spec/99"
    p = _write_manifest(tmp_path, data)

    report = auditor.run_audit(p, SCHEMA_PATH, BGM_PROMPTS_PATH, CATALOG_DIR)
    assert report["status"] == "FAIL"
    assert any(e["code"] == "SCHEMA_VALIDATION_ERROR" for e in report["errors"])


def test_missing_element_fails_coverage(tmp_path: Path) -> None:
    data = _load_valid_manifest()
    data["element_sfx_profiles"] = [
        e for e in data["element_sfx_profiles"] if e["element"] != "shadow"
    ]
    p = _write_manifest(tmp_path, data)

    report = auditor.run_audit(p, SCHEMA_PATH, BGM_PROMPTS_PATH, CATALOG_DIR)
    assert report["status"] == "FAIL"
    codes = {e["code"] for e in report["errors"]}
    assert "MISSING_ELEMENTS" in codes


def test_invalid_element_frequency_band_fails(tmp_path: Path) -> None:
    data = _load_valid_manifest()
    data["element_sfx_profiles"][0]["primary_band_hz"] = {"min_hz": 5000, "max_hz": 1000}
    p = _write_manifest(tmp_path, data)

    report = auditor.run_audit(p, SCHEMA_PATH, BGM_PROMPTS_PATH, CATALOG_DIR)
    assert report["status"] == "FAIL"
    assert any(e["code"] == "INVALID_FREQUENCY_BAND" for e in report["errors"])


def test_missing_element_sustain_slot_fails(tmp_path: Path) -> None:
    data = _load_valid_manifest()
    del data["element_sfx_profiles"][0]["slots"]["sustain"]
    p = _write_manifest(tmp_path, data)

    report = auditor.run_audit(p, SCHEMA_PATH, BGM_PROMPTS_PATH, CATALOG_DIR)
    assert report["status"] == "FAIL"
    assert any(e["code"] == "MISSING_ELEMENT_SLOT" for e in report["errors"])


def test_bgm_alignment_mismatch_missing_track_fails(tmp_path: Path) -> None:
    data = _load_valid_manifest()
    data["bgm_tracks"] = [t for t in data["bgm_tracks"] if t["id"] != "bgm_temple"]
    p = _write_manifest(tmp_path, data)

    report = auditor.run_audit(p, SCHEMA_PATH, BGM_PROMPTS_PATH, CATALOG_DIR)
    assert report["status"] == "FAIL"
    assert any(e["code"] == "BGM_MISSING_FROM_MANIFEST" for e in report["errors"])


def test_bgm_non_streaming_load_type_fails(tmp_path: Path) -> None:
    data = _load_valid_manifest()
    data["bgm_tracks"][0]["load_type"] = "Vorbis"
    p = _write_manifest(tmp_path, data)

    report = auditor.run_audit(p, SCHEMA_PATH, BGM_PROMPTS_PATH, CATALOG_DIR)
    assert report["status"] == "FAIL"
    assert any(e["code"] == "BGM_NON_STREAMING" for e in report["errors"])


def test_missing_sm13_mythic_beast_fails(tmp_path: Path) -> None:
    data = _load_valid_manifest()
    data["boss_mythic_encounters"] = [
        enc
        for enc in data["boss_mythic_encounters"]
        if enc.get("line_id") != "line_mythic_water_kunpeng"
    ]
    p = _write_manifest(tmp_path, data)

    report = auditor.run_audit(p, SCHEMA_PATH, BGM_PROMPTS_PATH, CATALOG_DIR)
    assert report["status"] == "FAIL"
    codes = {e["code"] for e in report["errors"]}
    assert "MISSING_MYTHIC_ENCOUNTERS" in codes


def test_unknown_encounter_bgm_reference_fails(tmp_path: Path) -> None:
    data = _load_valid_manifest()
    data["boss_mythic_encounters"][0]["bgm_track_id"] = "bgm_does_not_exist"
    p = _write_manifest(tmp_path, data)

    report = auditor.run_audit(p, SCHEMA_PATH, BGM_PROMPTS_PATH, CATALOG_DIR)
    assert report["status"] == "FAIL"
    assert any(e["code"] == "UNKNOWN_ENCOUNTER_BGM" for e in report["errors"])


def test_load_type_budget_overflow_fails(tmp_path: Path) -> None:
    data = _load_valid_manifest()
    # Shrink Vorbis budget below actual resident Vorbis usage
    data["memory_budget_policy"]["load_type_policies"]["Vorbis"]["ram_budget_mb"] = 0.5
    p = _write_manifest(tmp_path, data)

    report = auditor.run_audit(p, SCHEMA_PATH, BGM_PROMPTS_PATH, CATALOG_DIR)
    assert report["status"] == "FAIL"
    assert any(e["code"] == "LOAD_TYPE_BUDGET_EXCEEDED" for e in report["errors"])


def test_total_steam_deck_budget_overflow_fails(tmp_path: Path) -> None:
    data = _load_valid_manifest()
    data["memory_budget_policy"]["total_audio_ram_budget_mb"] = 1.0
    p = _write_manifest(tmp_path, data)

    report = auditor.run_audit(p, SCHEMA_PATH, BGM_PROMPTS_PATH, CATALOG_DIR)
    assert report["status"] == "FAIL"
    assert any(e["code"] == "TOTAL_RAM_BUDGET_EXCEEDED" for e in report["errors"])


def test_clip_duration_exceeding_load_type_cap_fails(tmp_path: Path) -> None:
    data = _load_valid_manifest()
    # ADPCM cap is 4.0s; push an ADPCM slot to 12.0s
    data["element_sfx_profiles"][0]["slots"]["windup"]["duration_sec"] = 12.0
    p = _write_manifest(tmp_path, data)

    report = auditor.run_audit(p, SCHEMA_PATH, BGM_PROMPTS_PATH, CATALOG_DIR)
    assert report["status"] == "FAIL"
    assert any(e["code"] == "CLIP_DURATION_EXCEEDS_LOAD_TYPE_CAP" for e in report["errors"])


def test_ram_estimate_drift_warns_and_fails_in_strict_mode(tmp_path: Path) -> None:
    data = _load_valid_manifest()
    data["element_sfx_profiles"][0]["slots"]["windup"]["estimated_ram_kb"] = 999.0
    p = _write_manifest(tmp_path, data)

    report = auditor.run_audit(p, SCHEMA_PATH, BGM_PROMPTS_PATH, CATALOG_DIR)
    assert report["status"] == "PASS"
    assert report["warning_count"] >= 1
    assert any(w["code"] == "RAM_ESTIMATE_DRIFT" for w in report["warnings"])

    # Non-strict succeeds, --strict fails
    rc_non_strict = auditor.main(
        ["--manifest", str(p), "--schema", str(SCHEMA_PATH), "--bgm-prompts", str(BGM_PROMPTS_PATH), "--catalog-dir", str(CATALOG_DIR)]
    )
    rc_strict = auditor.main(
        ["--manifest", str(p), "--schema", str(SCHEMA_PATH), "--bgm-prompts", str(BGM_PROMPTS_PATH), "--catalog-dir", str(CATALOG_DIR), "--strict"]
    )
    assert rc_non_strict == 0
    assert rc_strict == 1


def test_compute_clip_ram_kb_formulas() -> None:
    data = _load_valid_manifest()
    policies = data["memory_budget_policy"]["load_type_policies"]

    # ADPCM: 1.0s * 44100 * 1ch * 0.5B * 2var / 1024 = 43.07 KiB
    adpcm_kb = auditor.compute_clip_ram_kb(
        {"load_type": "ADPCM", "duration_sec": 1.0, "sample_rate_hz": 44100, "channels": 1, "variations": 2},
        policies,
    )
    assert adpcm_kb == pytest.approx(43.07, abs=0.01)

    # Vorbis: 4.0s * (128000 / 8) * 1var / 1024 = 62.5 KiB
    vorbis_kb = auditor.compute_clip_ram_kb(
        {"load_type": "Vorbis", "duration_sec": 4.0, "bitrate_kbps": 128, "variations": 1},
        policies,
    )
    assert vorbis_kb == pytest.approx(62.5, abs=0.01)

    # Streaming: constant header overhead (8.0 KiB per clip)
    stream_kb = auditor.compute_clip_ram_kb(
        {"load_type": "Streaming", "duration_sec": 180.0},
        policies,
    )
    assert stream_kb == 8.0


def test_missing_manifest_file_returns_fail(tmp_path: Path) -> None:
    missing = tmp_path / "nope.json"
    report = auditor.run_audit(missing, SCHEMA_PATH, BGM_PROMPTS_PATH, CATALOG_DIR)
    assert report["status"] == "FAIL"
    assert report["errors"][0]["code"] == "MANIFEST_NOT_FOUND"
