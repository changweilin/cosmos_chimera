"""Pytest suite for tools/audit_store_and_licenses.py (SM-15 / P7-04)."""

from __future__ import annotations

import json
import shutil
import sys
from pathlib import Path

import pytest

TOOLS_DIR = Path(__file__).resolve().parent.parent
REPO_ROOT = TOOLS_DIR.parent
if str(TOOLS_DIR) not in sys.path:
    sys.path.insert(0, str(TOOLS_DIR))

import audit_store_and_licenses as auditor  # noqa: E402


def _copy_fixture_repo(tmp_path: Path) -> Path:
    """Create an isolated copy of the SM-15 audited files in tmp_path."""
    rel_paths = [
        Path("Packages/manifest.json"),
        Path("tools/requirements.txt"),
        Path("tools/steam/store_copy.json"),
        Path("docs/release/steam-store-copy.md"),
        Path("THIRD_PARTY_NOTICES.md"),
        Path("Assets/_Project/Data/Copy/credits.json"),
    ]
    for rel in rel_paths:
        src = REPO_ROOT / rel
        dst = tmp_path / rel
        dst.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(src, dst)
    return tmp_path


def test_real_repo_passes_strict_audit(tmp_path: Path) -> None:
    report = auditor.run_audit(REPO_ROOT)
    assert report["passed"] is True, f"Unexpected audit errors: {report['errors']}"
    assert report["error_count"] == 0
    assert report["warning_count"] == 0

    for loc in ("zh-TW", "en", "ja"):
        assert 0 < report["short_description_chars"][loc] <= 300

    cov = report["license_coverage"]
    assert cov["manifest_total"] >= 52
    assert cov["notices_manifest_covered"] == cov["manifest_total"]
    assert cov["credits_manifest_covered"] == cov["manifest_total"]
    assert cov["requirements_total"] >= 2
    assert cov["notices_requirements_covered"] == cov["requirements_total"]
    assert cov["credits_requirements_covered"] == cov["requirements_total"]
    assert cov["notices_has_fonts"] is True
    assert cov["credits_font_entries"] >= 2

    out_json = tmp_path / "audit_out.json"
    exit_code = auditor.main(["--repo-root", str(REPO_ROOT), "--strict", "--output", str(out_json)])
    assert exit_code == 0
    written = json.loads(out_json.read_text(encoding="utf-8"))
    assert written["passed"] is True


@pytest.mark.parametrize("locale", ["zh-TW", "en", "ja"])
def test_short_description_over_300_chars_fails(tmp_path: Path, locale: str) -> None:
    root = _copy_fixture_repo(tmp_path)
    store_path = root / "tools/steam/store_copy.json"
    data = json.loads(store_path.read_text(encoding="utf-8"))
    data["short_description"][locale] = "X" * 301
    store_path.write_text(json.dumps(data, ensure_ascii=False, indent=2), encoding="utf-8")

    report = auditor.run_audit(root)
    assert report["passed"] is False
    assert any(f"short_description.{locale}" in e and "301" in e for e in report["errors"])
    assert auditor.main(["--repo-root", str(root), "--strict"]) == 1


@pytest.mark.parametrize("token", ["TODO", "TBD", "文案待補"])
def test_placeholder_detection_in_store_copy_and_notices(tmp_path: Path, token: str) -> None:
    root = _copy_fixture_repo(tmp_path)
    notices = root / "THIRD_PARTY_NOTICES.md"
    notices.write_text(notices.read_text(encoding="utf-8") + f"\nNote: {token}\n", encoding="utf-8")

    report = auditor.run_audit(root)
    assert report["passed"] is False
    assert any("THIRD_PARTY_NOTICES.md" in e and "placeholder" in e for e in report["errors"])


def test_missing_locale_key_fails(tmp_path: Path) -> None:
    root = _copy_fixture_repo(tmp_path)
    store_path = root / "tools/steam/store_copy.json"
    data = json.loads(store_path.read_text(encoding="utf-8"))
    del data["long_description"]["ja"]
    store_path.write_text(json.dumps(data, ensure_ascii=False, indent=2), encoding="utf-8")

    report = auditor.run_audit(root)
    assert report["passed"] is False
    assert any("long_description" in e and "ja" in e for e in report["errors"])


def test_missing_manifest_package_in_notices_and_credits_fails(tmp_path: Path) -> None:
    root = _copy_fixture_repo(tmp_path)
    manifest_path = root / "Packages/manifest.json"
    manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
    manifest["dependencies"]["com.example.undeclared.pkg"] = "1.2.3"
    manifest_path.write_text(json.dumps(manifest, indent=2), encoding="utf-8")

    report = auditor.run_audit(root)
    assert report["passed"] is False
    assert any("THIRD_PARTY_NOTICES.md" in e and "com.example.undeclared.pkg" in e for e in report["errors"])
    assert any("credits.json" in e and "com.example.undeclared.pkg" in e for e in report["errors"])


def test_missing_requirements_package_fails(tmp_path: Path) -> None:
    root = _copy_fixture_repo(tmp_path)
    req_path = root / "tools/requirements.txt"
    req_path.write_text(req_path.read_text(encoding="utf-8") + "\nrequests>=2.31\n", encoding="utf-8")

    report = auditor.run_audit(root)
    assert report["passed"] is False
    assert any("THIRD_PARTY_NOTICES.md" in e and "requests" in e for e in report["errors"])
    assert any("credits.json" in e and "requests" in e for e in report["errors"])


def test_missing_steam_deck_800p_baseline_fails(tmp_path: Path) -> None:
    root = _copy_fixture_repo(tmp_path)
    store_path = root / "tools/steam/store_copy.json"
    data = json.loads(store_path.read_text(encoding="utf-8"))
    data["system_requirements"]["steam_deck"]["resolution"] = "1080p"
    for loc in ("zh-TW", "en", "ja"):
        data["system_requirements"]["steam_deck"]["notes"][loc] = "Portable handheld mode."
    store_path.write_text(json.dumps(data, ensure_ascii=False, indent=2), encoding="utf-8")

    report = auditor.run_audit(root)
    assert report["passed"] is False
    assert any("steam_deck" in e and "800p" in e for e in report["errors"])


def test_credits_missing_trilingual_section_title_fails(tmp_path: Path) -> None:
    root = _copy_fixture_repo(tmp_path)
    credits_path = root / "Assets/_Project/Data/Copy/credits.json"
    credits = json.loads(credits_path.read_text(encoding="utf-8"))
    del credits["sections"][0]["title"]["en"]
    credits_path.write_text(json.dumps(credits, ensure_ascii=False, indent=2), encoding="utf-8")

    report = auditor.run_audit(root)
    assert report["passed"] is False
    assert any("credits.sections[0].title" in e and "en" in e for e in report["errors"])
