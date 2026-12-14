#!/usr/bin/env python3
"""Pytest suite for SM-23 Release Preflight Pipeline, SemVer Bump, Changelog Gen,
SM-12 Dedicated Server Config Schema, Steam AutoCloud alignment, and CI workflow (P7-05).
"""

from __future__ import annotations

import json
import subprocess
import sys
from pathlib import Path
from typing import Any

import pytest
import yaml

REPO_ROOT = Path(__file__).resolve().parent.parent.parent
RELEASE_DIR = REPO_ROOT / "tools" / "release"
if str(RELEASE_DIR) not in sys.path:
    sys.path.insert(0, str(RELEASE_DIR))

import bump_version  # noqa: E402
import changelog_gen  # noqa: E402
import preflight  # noqa: E402


# ---------------------------------------------------------------------------
# 1. bump_version.py — SemVer parsing, bumping, dry-run & cross-file sync
# ---------------------------------------------------------------------------


@pytest.mark.parametrize(
    "raw,expected",
    [
        ("0.1.0", (0, 1, 0, None, None)),
        ("1.2.3", (1, 2, 3, None, None)),
        ("1.0.0-rc.1", (1, 0, 0, "rc.1", None)),
        ("2.3.4-beta.2+exp.sha.5114f85", (2, 3, 4, "beta.2", "exp.sha.5114f85")),
    ],
)
def test_parse_semver_valid(raw: str, expected: tuple[Any, ...]) -> None:
    sv = bump_version.parse_semver(raw)
    assert (sv.major, sv.minor, sv.patch, sv.prerelease, sv.build) == expected
    assert str(sv) == raw


@pytest.mark.parametrize("bad", ["", "1.0", "01.2.3", "1.2.3.4", "v1.2.3", "1.2.3-", "abc"])
def test_parse_semver_invalid(bad: str) -> None:
    with pytest.raises(ValueError):
        bump_version.parse_semver(bad, allow_v_prefix=False)


def test_bump_semver_transitions() -> None:
    base = bump_version.parse_semver("0.9.4-rc.1")
    assert str(bump_version.bump_semver(base, part="patch")) == "0.9.5"
    assert str(bump_version.bump_semver(base, part="minor")) == "0.10.0"
    assert str(bump_version.bump_semver(base, part="major")) == "1.0.0"
    assert str(bump_version.bump_semver(base, part="minor", prerelease="rc.1")) == "0.10.0-rc.1"
    assert str(bump_version.bump_semver(base, clear_prerelease=True)) == "0.9.4"


def test_bump_version_dry_run_and_apply(tmp_path: Path) -> None:
    (tmp_path / "VERSION").write_text("0.9.0\n", encoding="utf-8")
    ps_dir = tmp_path / "ProjectSettings"
    ps_dir.mkdir()
    ps_file = ps_dir / "ProjectSettings.asset"
    ps_file.write_text("%YAML 1.1\nPlayerSettings:\n  bundleVersion: 0.9.0\n  companyName: Cosmimera\n", encoding="utf-8")

    # Dry-run must not modify files
    rc = bump_version.main(["--repo-root", str(tmp_path), "--bump", "minor", "--prerelease", "rc.1", "--dry-run"])
    assert rc == 0
    assert (tmp_path / "VERSION").read_text(encoding="utf-8").strip() == "0.9.0"
    assert "bundleVersion: 0.9.0" in ps_file.read_text(encoding="utf-8")

    # Actual apply must sync both files
    rc = bump_version.main(["--repo-root", str(tmp_path), "--bump", "minor", "--prerelease", "rc.1"])
    assert rc == 0
    assert (tmp_path / "VERSION").read_text(encoding="utf-8").strip() == "0.10.0-rc.1"
    assert "bundleVersion: 0.10.0-rc.1" in ps_file.read_text(encoding="utf-8")

    # Consistency check with matching tag passes; mismatched tag fails
    ok = bump_version.check_version_consistency(tmp_path, expected_tag="v0.10.0-rc.1")
    assert ok["passed"] is True
    bad = bump_version.check_version_consistency(tmp_path, expected_tag="v1.0.0")
    assert bad["passed"] is False
    assert any("does not match" in e for e in bad["errors"])


def test_version_consistency_detects_drift(tmp_path: Path) -> None:
    (tmp_path / "VERSION").write_text("1.0.0\n", encoding="utf-8")
    ps_dir = tmp_path / "ProjectSettings"
    ps_dir.mkdir()
    (ps_dir / "ProjectSettings.asset").write_text("  bundleVersion: 0.9.9\n", encoding="utf-8")

    res = bump_version.check_version_consistency(tmp_path)
    assert res["passed"] is False
    assert any("Version mismatch" in e for e in res["errors"])


# ---------------------------------------------------------------------------
# 2. changelog_gen.py — Conventional Commits, JSON entries, git log & upsert
# ---------------------------------------------------------------------------


def test_changelog_parse_conventional_commits() -> None:
    e1 = changelog_gen.parse_commit_record("feat(release): add unified preflight runner (#42)", commit_hash="abcdef123456")
    assert e1.category == "Added"
    assert e1.scope == "release"
    assert e1.pr == "#42"
    assert e1.commit == "abcdef12"
    assert e1.breaking is False
    assert "- **release**: add unified preflight runner (#42, `abcdef12`)" == e1.format_bullet()

    e2 = changelog_gen.parse_commit_record("fix!: drop legacy plaintext server password", commit_hash="1234567890")
    assert e2.category == "Fixed"
    assert e2.breaking is True
    assert "**BREAKING**" in e2.format_bullet()

    e3 = changelog_gen.parse_commit_record("security(net): enforce salted pbkdf2-sha256 hash")
    assert e3.category == "Security"


def test_changelog_from_structured_json_and_idempotent_upsert(tmp_path: Path) -> None:
    entries_path = tmp_path / "entries.json"
    entries_path.write_text(
        json.dumps(
            {
                "entries": [
                    {"type": "feat", "scope": "release", "summary": "Add preflight pipeline", "pr": "101"},
                    {"category": "Fixed", "summary": "Prevent discovery port collision"},
                    {"category": "Security", "summary": "Reject plaintext dedicated server password"},
                ]
            }
        ),
        encoding="utf-8",
    )
    changelog_path = tmp_path / "CHANGELOG.md"
    json_out = tmp_path / "changelog_summary.json"

    rc = changelog_gen.main([
        "--repo-root", str(tmp_path),
        "--version", "1.0.0",
        "--date", "2026-12-14",
        "--entries", str(entries_path),
        "--changelog", str(changelog_path),
        "--write",
        "--json-out", str(json_out),
    ])
    assert rc == 0
    content = changelog_path.read_text(encoding="utf-8")
    assert "# Changelog" in content
    assert "## [1.0.0] - 2026-12-14" in content
    assert "### Added" in content
    assert "### Fixed" in content
    assert "### Security" in content

    summary = json.loads(json_out.read_text(encoding="utf-8"))
    assert summary["total_entries"] == 3
    assert summary["wrote_file"] is True

    # Re-running with same version must replace cleanly (idempotent)
    rc2 = changelog_gen.main([
        "--repo-root", str(tmp_path),
        "--version", "1.0.0",
        "--date", "2026-12-14",
        "--entries", str(entries_path),
        "--changelog", str(changelog_path),
        "--write",
    ])
    assert rc2 == 0
    content2 = changelog_path.read_text(encoding="utf-8")
    assert content2.count("## [1.0.0] - 2026-12-14") == 1


def test_changelog_from_real_git_repo(tmp_path: Path) -> None:
    subprocess.run(["git", "init", "-q"], cwd=tmp_path, check=True)
    subprocess.run(["git", "config", "user.email", "ci@cosmimera.local"], cwd=tmp_path, check=True)
    subprocess.run(["git", "config", "user.name", "CI Bot"], cwd=tmp_path, check=True)

    (tmp_path / "a.txt").write_text("v1\n", encoding="utf-8")
    subprocess.run(["git", "add", "a.txt"], cwd=tmp_path, check=True)
    subprocess.run(["git", "commit", "-q", "-m", "feat(ci): add release preflight gate"], cwd=tmp_path, check=True)

    (tmp_path / "b.txt").write_text("v2\n", encoding="utf-8")
    subprocess.run(["git", "add", "b.txt"], cwd=tmp_path, check=True)
    subprocess.run(["git", "commit", "-q", "-m", "fix(steam): align autocloud exclusion list"], cwd=tmp_path, check=True)

    entries = changelog_gen.collect_entries_from_git(tmp_path)
    assert len(entries) == 2
    categories = {e.category for e in entries}
    assert categories == {"Added", "Fixed"}


# ---------------------------------------------------------------------------
# 3. Dedicated Server Config Schema (SM-12) & cross-field invariants
# ---------------------------------------------------------------------------


def _load_server_schema() -> dict[str, Any]:
    schema_path = REPO_ROOT / "Data" / "schemas" / "dedicated-server-config.schema.json"
    return json.loads(schema_path.read_text(encoding="utf-8"))


def test_dedicated_server_schema_valid_configs() -> None:
    schema = _load_server_schema()
    valid_public = {
        "room_name": "COSMIMERA EU-1",
        "port": 7777,
        "discovery_port": 7778,
        "mode": "coop",
        "planet_type": "verdant_planet",
        "max_players": 4,
        "tick_rate": 30,
        "password_hash": "",
        "seed": 987654321,
        "seed_rotation": "interval_minutes",
        "seed_rotation_interval_minutes": 60,
        "whitelist_enabled": True,
        "max_packet_bytes": 4096,
        "max_packets_per_second": 60,
        "max_bytes_per_second": 65536,
    }
    assert preflight.validate_dedicated_server_config_obj(valid_public, schema) == []

    valid_sha256 = dict(valid_public)
    valid_sha256["password_hash"] = "sha256:" + ("a1b2c3d4" * 2) + ":" + ("0f" * 32)
    assert preflight.validate_dedicated_server_config_obj(valid_sha256, schema) == []

    valid_pbkdf2 = dict(valid_public)
    valid_pbkdf2["password_hash"] = "pbkdf2-sha256:100000:" + ("deadbeef" * 2) + ":" + ("ab" * 32)
    assert preflight.validate_dedicated_server_config_obj(valid_pbkdf2, schema) == []


def test_dedicated_server_schema_rejects_sm12_violations() -> None:
    schema = _load_server_schema()

    # Plaintext password key forbidden
    bad_pw_key = {"port": 7777, "seed": 42, "password": "secret"}
    errs = preflight.validate_dedicated_server_config_obj(bad_pw_key, schema)
    assert errs and any("password" in e.lower() for e in errs)

    # Plaintext password_hash value forbidden
    bad_pw_val = {"port": 7777, "seed": 42, "password_hash": "plain:secret"}
    errs = preflight.validate_dedicated_server_config_obj(bad_pw_val, schema)
    assert errs

    # Port collision (discovery_port == port)
    bad_collision = {"port": 7777, "discovery_port": 7777, "seed": 42}
    errs = preflight.validate_dedicated_server_config_obj(bad_collision, schema)
    assert any("collision" in e.lower() for e in errs)

    # Interval policy requires 5..10080; fixed requires 0
    bad_interval = {"port": 7777, "seed": 42, "seed_rotation": "interval_minutes", "seed_rotation_interval_minutes": 0}
    assert preflight.validate_dedicated_server_config_obj(bad_interval, schema)

    bad_fixed_interval = {"port": 7777, "seed": 42, "seed_rotation": "fixed", "seed_rotation_interval_minutes": 30}
    assert preflight.validate_dedicated_server_config_obj(bad_fixed_interval, schema)

    # Network limit invariant: max_bytes_per_second < max_packet_bytes
    bad_net = {"port": 7777, "seed": 42, "max_packet_bytes": 4096, "max_bytes_per_second": 2048}
    assert any("max_bytes_per_second" in e for e in preflight.validate_dedicated_server_config_obj(bad_net, schema))


def test_dedicated_server_kv_parser_fail_closed() -> None:
    valid_kv = "\n".join([
        "# SM-12 sample",
        "port = 7777",
        "discovery_port = 7778",
        "seed = 20261214",
        "mode = pvp",
        "whitelist_enabled = true",
    ])
    obj, errs = preflight.parse_dedicated_server_kv(valid_kv)
    assert errs == []
    assert obj is not None
    assert obj["port"] == 7777
    assert obj["whitelist_enabled"] is True
    assert preflight.validate_dedicated_server_config_obj(obj, _load_server_schema()) == []

    _, bad_errs = preflight.parse_dedicated_server_kv("port = 7777\nseed = 1\nunknown_flag = 123\n")
    assert any("unknown key" in e.lower() for e in bad_errs)


# ---------------------------------------------------------------------------
# 4. Steam AutoCloud alignment check
# ---------------------------------------------------------------------------


def test_steam_autocloud_check_valid_and_invalid(tmp_path: Path) -> None:
    # Real repo steam_autocloud.json (if present) must pass
    real_autocloud = REPO_ROOT / "tools" / "steam" / "steam_autocloud.json"
    if real_autocloud.is_file():
        res = preflight.check_steam_autocloud(REPO_ROOT)
        assert res["status"] == "pass", res["errors"]

    # Broken config missing Linux root and using recursive: true must fail
    steam_dir = tmp_path / "tools" / "steam"
    steam_dir.mkdir(parents=True)
    (steam_dir / "steam_autocloud.json").write_text(
        json.dumps({
            "schema_version": 1,
            "roots": [
                {
                    "platform": "Windows",
                    "root": "WinAppDataLocalLow",
                    "subpath": "../Cosmimera/Cosmimera",
                    "patterns": [{"path": "saves", "pattern": "slot_*.json", "recursive": True}],
                }
            ],
            "excluded_suffixes": [".tmp"],
            "max_slots": 3,
        }),
        encoding="utf-8",
    )
    bad = preflight.check_steam_autocloud(tmp_path)
    assert bad["status"] == "fail"
    assert any("LinuxXdgConfigHome" in e for e in bad["errors"])
    assert any("unsafe" in e.lower() for e in bad["errors"])
    assert any("recursive" in e.lower() for e in bad["errors"])


# ---------------------------------------------------------------------------
# 5. End-to-end preflight.py orchestration (non-strict vs --strict & --json-out)
# ---------------------------------------------------------------------------


def _build_fixture_repo(
    tmp_path: Path,
    provisional_remaining: int = 0,
    cjk_errors: int = 0,
    cjk_glyph_warnings: int = 0,
    cjk_truncation_warnings: int = 0,
    audio_errors: int = 0,
    audio_warnings: int = 0,
) -> Path:
    """Create a self-contained minimal repo fixture exercising all 10 preflight checks."""
    tools = tmp_path / "tools"
    (tools / "steam").mkdir(parents=True)
    (tools / "audio").mkdir(parents=True)
    (tmp_path / "Data" / "schemas").mkdir(parents=True)
    (tmp_path / "Data" / "_catalog").mkdir(parents=True)
    (tmp_path / "Data" / "audio").mkdir(parents=True)
    (tmp_path / "docs").mkdir(parents=True)

    # Copy real SM-23 schema
    schema_src = REPO_ROOT / "Data" / "schemas" / "dedicated-server-config.schema.json"
    (tmp_path / "Data" / "schemas" / "dedicated-server-config.schema.json").write_text(
        schema_src.read_text(encoding="utf-8"), encoding="utf-8"
    )

    # Valid Steam AutoCloud config
    (tools / "steam" / "steam_autocloud.json").write_text(
        json.dumps({
            "schema_version": 1,
            "roots": [
                {
                    "platform": "Windows",
                    "root": "WinAppDataLocalLow",
                    "subpath": "Cosmimera/Cosmimera",
                    "patterns": [
                        {"path": "saves", "pattern": "slot_*.json", "recursive": False},
                        {"path": ".", "pattern": "settings.json", "recursive": False},
                    ],
                },
                {
                    "platform": "Linux / SteamOS (Proton)",
                    "root": "LinuxXdgConfigHome",
                    "subpath": "unity3d/Cosmimera/Cosmimera",
                    "patterns": [
                        {"path": "saves", "pattern": "slot_*.json", "recursive": False},
                        {"path": ".", "pattern": "settings.json", "recursive": False},
                    ],
                },
            ],
            "excluded_suffixes": [".tmp", ".bak1", ".bak2", ".bak3", ".corrupt"],
            "max_slots": 3,
        }),
        encoding="utf-8",
    )

    # Version & CHANGELOG
    (tmp_path / "VERSION").write_text("1.0.0\n", encoding="utf-8")
    (tmp_path / "CHANGELOG.md").write_text("# Changelog\n\n## [1.0.0] - 2026-12-14\n\n### Added\n\n- Initial release.\n", encoding="utf-8")
    (tmp_path / "Data" / "retired-ids.txt").write_text("", encoding="utf-8")
    (tmp_path / "docs" / "provisional-assets.md").write_text("# Provisional\n", encoding="utf-8")

    # Stub upstream scripts returning realistic JSON reports and exit codes
    (tools / "validate_data.py").write_text("import sys; print('validate_data OK'); sys.exit(0)\n", encoding="utf-8")
    (tools / "audit_catalog_l10n.py").write_text(
        "import argparse, json, pathlib, sys\n"
        "p = argparse.ArgumentParser()\n"
        "p.add_argument('--catalog'); p.add_argument('--retired-ids'); p.add_argument('--l10n-dir', default=None)\n"
        "p.add_argument('--json-out'); p.add_argument('--fail-on-error', action='store_true')\n"
        "a = p.parse_args()\n"
        "pathlib.Path(a.json_out).write_text(json.dumps({'summary': {'errors': 0, 'warnings': 0}}))\n"
        "sys.exit(0)\n",
        encoding="utf-8",
    )
    (tools / "audit_csharp_contracts.py").write_text(
        "import argparse, sys\n"
        "p = argparse.ArgumentParser(); p.add_argument('--src'); p.add_argument('--out'); p.parse_args()\n"
        "print('csharp contracts OK'); sys.exit(0)\n",
        encoding="utf-8",
    )
    (tools / "audit_store_and_licenses.py").write_text(
        "import argparse, json, pathlib, sys\n"
        "p = argparse.ArgumentParser(); p.add_argument('--repo-root'); p.add_argument('--output')\n"
        "p.add_argument('--strict', action='store_true'); a = p.parse_args()\n"
        "pathlib.Path(a.output).write_text(json.dumps({'passed': True, 'error_count': 0, 'warning_count': 0}))\n"
        "sys.exit(0)\n",
        encoding="utf-8",
    )
    (tools / "audit_provisional_assets.py").write_text(
        "import argparse, json, pathlib, sys\n"
        "p = argparse.ArgumentParser(); p.add_argument('--doc'); p.add_argument('--catalog')\n"
        "p.add_argument('--retired-ids'); p.add_argument('--json-out'); p.add_argument('--strict', action='store_true')\n"
        "a = p.parse_args()\n"
        f"rem = {provisional_remaining}\n"
        "rep = {'summary': {'provisional_remaining': rem, 'release_gate_ready': rem == 0}}\n"
        "pathlib.Path(a.json_out).write_text(json.dumps(rep))\n"
        "sys.exit(1 if (a.strict and rem > 0) else 0)\n",
        encoding="utf-8",
    )
    (tools / "audit_cjk_glyphs_and_truncation.py").write_text(
        "import argparse, json, pathlib, sys\n"
        "p = argparse.ArgumentParser()\n"
        "p.add_argument('--repo-root'); p.add_argument('--json-out')\n"
        "p.add_argument('--strict', action='store_true'); p.add_argument('--fail-on-truncation', action='store_true')\n"
        "a = p.parse_args()\n"
        f"errs = {cjk_errors}; gw = {cjk_glyph_warnings}; tw = {cjk_truncation_warnings}\n"
        "rep = {'summary': {'status': 'PASS' if errs == 0 else 'FAIL', 'total_errors': errs, 'glyph_warnings': gw, 'truncation_800p_warnings': tw}}\n"
        "pathlib.Path(a.json_out).write_text(json.dumps(rep))\n"
        "sys.exit(1 if (a.strict and errs > 0) else 0)\n",
        encoding="utf-8",
    )
    (tools / "audio" / "audit_audio_budget.py").write_text(
        "import argparse, json, pathlib, sys\n"
        "p = argparse.ArgumentParser()\n"
        "p.add_argument('--manifest'); p.add_argument('--schema')\n"
        "p.add_argument('--bgm-prompts'); p.add_argument('--catalog-dir')\n"
        "p.add_argument('--json-out'); p.add_argument('--strict', action='store_true')\n"
        "a = p.parse_args()\n"
        f"errs = {audio_errors}; warns = {audio_warnings}\n"
        "rep = {'status': 'PASS' if errs == 0 else 'FAIL', 'error_count': errs, 'warning_count': warns, 'metrics': {'memory_budget': {'within_budget': errs == 0}}}\n"
        "pathlib.Path(a.json_out).write_text(json.dumps(rep))\n"
        "if errs > 0 or (a.strict and warns > 0):\n"
        "    sys.exit(1)\n"
        "sys.exit(0)\n",
        encoding="utf-8",
    )
    return tmp_path


def test_preflight_all_green_strict(tmp_path: Path) -> None:
    repo = _build_fixture_repo(tmp_path, provisional_remaining=0)
    json_out = tmp_path / "out" / "preflight.json"
    md_out = tmp_path / "out" / "preflight.md"

    rc = preflight.main([
        "--repo-root", str(repo),
        "--expected-tag", "v1.0.0",
        "--json-out", str(json_out),
        "--md-out", str(md_out),
        "--strict",
    ])
    assert rc == 0
    report = json.loads(json_out.read_text(encoding="utf-8"))
    assert report["summary"]["total_checks"] == 10
    assert report["summary"]["passed"] == 10
    check_names = {c["name"] for c in report["checks"]}
    assert "audit_cjk_glyphs_and_truncation" in check_names
    assert "audit_audio_budget" in check_names
    assert report["summary"]["failed"] == 0
    assert report["summary"]["release_ready"] is True
    assert "Cosmos Chimera Release Preflight (PASS / strict)" in md_out.read_text(encoding="utf-8")


def test_preflight_advisory_vs_strict_with_provisional_assets(tmp_path: Path) -> None:
    repo = _build_fixture_repo(tmp_path, provisional_remaining=5)
    json_advisory = tmp_path / "advisory.json"
    json_strict = tmp_path / "strict.json"

    # Non-strict mode: advisory warn -> exit 0
    rc_adv = preflight.main(["--repo-root", str(repo), "--json-out", str(json_advisory)])
    assert rc_adv == 0
    rep_adv = json.loads(json_advisory.read_text(encoding="utf-8"))
    assert rep_adv["summary"]["warned"] == 1
    assert rep_adv["summary"]["release_ready"] is True

    # Strict mode: fails release gate -> exit 1
    rc_strict = preflight.main(["--repo-root", str(repo), "--json-out", str(json_strict), "--strict"])
    assert rc_strict == 1
    rep_strict = json.loads(json_strict.read_text(encoding="utf-8"))
    assert rep_strict["summary"]["failed"] >= 1
    assert rep_strict["summary"]["release_ready"] is False


# ---------------------------------------------------------------------------
# 6. .github/workflows/ci.yml PyYAML validation & job preservation
# ---------------------------------------------------------------------------


def test_ci_workflow_yaml_valid_and_preserves_legacy_jobs() -> None:
    ci_path = REPO_ROOT / ".github" / "workflows" / "ci.yml"
    assert ci_path.is_file(), f"Missing CI workflow at {ci_path}"

    data = yaml.safe_load(ci_path.read_text(encoding="utf-8"))
    assert isinstance(data, dict)

    # PyYAML parses top-level `on:` as boolean True in YAML 1.1
    triggers = data.get("on") or data.get(True)
    assert isinstance(triggers, dict)
    assert "push" in triggers and "v*.*.*" in triggers["push"].get("tags", [])
    assert "workflow_dispatch" in triggers

    jobs = data.get("jobs", {})
    expected_legacy = [
        "validate-data",
        "fast-pr-gate",
        "ci-scope",
        "unity-license",
        "editmode-tests",
        "ci-required",
        "nightly-playmode-tests",
        "nightly-dedicated-server-build",
    ]
    for job_name in expected_legacy:
        assert job_name in jobs, f"Legacy job '{job_name}' missing from ci.yml"

    assert "release-preflight" in jobs
    rp = jobs["release-preflight"]
    assert "refs/tags/v" in str(rp.get("if", ""))
    assert "workflow_dispatch" in str(rp.get("if", ""))
    steps_blob = json.dumps(rp.get("steps", []))
    assert "tools/release/preflight.py" in steps_blob
    assert "test_release_preflight.py" in steps_blob
def test_preflight_cjk_and_audio_advisory_vs_strict(tmp_path: Path) -> None:
    repo = _build_fixture_repo(tmp_path, cjk_truncation_warnings=3, audio_warnings=2)
    json_adv = tmp_path / "adv_cjk_audio.json"
    json_strict = tmp_path / "strict_cjk_audio.json"

    rc_adv = preflight.main([
        "--repo-root", str(repo),
        "--only", "audit_cjk_glyphs_and_truncation",
        "--only", "audit_audio_budget",
        "--json-out", str(json_adv),
    ])
    assert rc_adv == 0
    rep_adv = json.loads(json_adv.read_text(encoding="utf-8"))
    assert rep_adv["summary"]["total_checks"] == 2
    assert rep_adv["summary"]["warned"] == 2
    assert rep_adv["summary"]["release_ready"] is True

    rc_strict = preflight.main([
        "--repo-root", str(repo),
        "--only", "audit_cjk_glyphs_and_truncation",
        "--only", "audit_audio_budget",
        "--json-out", str(json_strict),
        "--strict",
    ])
    assert rc_strict == 1
    rep_strict = json.loads(json_strict.read_text(encoding="utf-8"))
    assert rep_strict["summary"]["release_ready"] is False
    statuses = {c["name"]: c["status"] for c in rep_strict["checks"]}
    assert statuses["audit_cjk_glyphs_and_truncation"] == "warn"
    assert statuses["audit_audio_budget"] == "fail"


def test_preflight_cjk_and_audio_hard_errors_fail(tmp_path: Path) -> None:
    repo = _build_fixture_repo(tmp_path, cjk_errors=1, audio_errors=1)
    json_out = tmp_path / "hard_fail.json"
    rc = preflight.main([
        "--repo-root", str(repo),
        "--only", "audit_cjk_glyphs_and_truncation",
        "--only", "audit_audio_budget",
        "--json-out", str(json_out),
        "--strict",
    ])
    assert rc == 1
    rep = json.loads(json_out.read_text(encoding="utf-8"))
    assert rep["summary"]["failed"] == 2
    assert rep["summary"]["release_ready"] is False


def test_ci_workflow_fast_pr_gate_and_job_dag() -> None:
    ci_path = REPO_ROOT / ".github" / "workflows" / "ci.yml"
    data = yaml.safe_load(ci_path.read_text(encoding="utf-8"))
    jobs = data["jobs"]

    # Validate fast-pr-gate wires SM-15, SM-21, and SM-24
    fast_steps = json.dumps(jobs["fast-pr-gate"].get("steps", []))
    assert "tools/audit_store_and_licenses.py" in fast_steps
    assert "tools/audit_cjk_glyphs_and_truncation.py" in fast_steps
    assert "tools/audio/audit_audio_budget.py" in fast_steps

    # Validate all job `needs` references exist and form a valid acyclic DAG
    graph: dict[str, list[str]] = {}
    for job_name, job_cfg in jobs.items():
        needs = job_cfg.get("needs", [])
        if isinstance(needs, str):
            needs = [needs]
        for dep in needs:
            assert dep in jobs, f"Job '{job_name}' depends on unknown job '{dep}'"
        graph[job_name] = list(needs)

    visiting: set[str] = set()
    visited: set[str] = set()

    def dfs(node: str) -> None:
        assert node not in visiting, f"Cycle detected involving job '{node}'"
        if node in visited:
            return
        visiting.add(node)
        for dep in graph[node]:
            dfs(dep)
        visiting.remove(node)
        visited.add(node)

    for job_name in graph:
        dfs(job_name)


def test_ci_scope_non_unity_classifier_and_fail_closed() -> None:
    ci_path = REPO_ROOT / ".github" / "workflows" / "ci.yml"
    data = yaml.safe_load(ci_path.read_text(encoding="utf-8"))
    scope_step = data["jobs"]["ci-scope"]["steps"][0]
    run_script = scope_step["run"]

    # Extract embedded Python snippet up to is_non_unity_path definition
    start = run_script.index("import json, os, re, subprocess")
    end = run_script.index("def emit(")
    snippet = run_script[start:end]
    # Dedent embedded script
    import textwrap
    ns: dict[str, Any] = {}
    exec(textwrap.dedent(snippet), ns)
    is_non_unity_path = ns["is_non_unity_path"]

    # Paths that should skip Unity EditMode (fast-pr-gate + ci-required only)
    for safe_path in (
        "docs/architecture/ci.md",
        "docs/release/steam-store-copy.md",
        "README.md",
        "CHANGELOG.md",
        "THIRD_PARTY_NOTICES.md",
        "tools/release/preflight.py",
        "tools/demo/package.py",
        "tools/tests/test_release_preflight.py",
        "tools/audio/audit_audio_budget.py",
    ):
        assert is_non_unity_path(safe_path) is True, f"Expected non-Unity path: {safe_path}"

    # Paths that MUST fail-closed and trigger Unity EditMode
    for unity_path in (
        "Assets/_Project/Scripts/Combat.cs",
        "Assets/_Project/Bootstrap/Demo.unity",
        "tools/UnityHelper.cs",
        "tools/Sub/Demo.unity",
        "tools/Sub/Item.prefab",
        "tools/Sub/Item.asset",
        "tools/Sub/script.py.meta",
        "tools/Sub/native.dll",
        "Data/audio/audio-manifest.json",
        "Packages/manifest.json",
        ".github/workflows/ci.yml",
        "docs/../Assets/Foo.cs",
        "/etc/passwd",
        "",
    ):
        assert is_non_unity_path(unity_path) is False, f"Expected Unity/fail-closed path: {unity_path}"
def test_preflight_cjk_advisory_glyph_warnings_pass_strict(tmp_path: Path) -> None:
    """P0-2: 21 advisory TMP glyph_warnings with 0 errors and 0 800p truncation warnings must PASS under --strict."""
    repo = _build_fixture_repo(
        tmp_path,
        cjk_errors=0,
        cjk_glyph_warnings=21,
        cjk_truncation_warnings=0,
    )
    json_out = tmp_path / "strict_glyph_advisory.json"
    rc = preflight.main([
        "--repo-root", str(repo),
        "--only", "audit_cjk_glyphs_and_truncation",
        "--json-out", str(json_out),
        "--strict",
    ])
    assert rc == 0
    rep = json.loads(json_out.read_text(encoding="utf-8"))
    assert rep["summary"]["passed"] == 1
    assert rep["summary"]["warned"] == 0
    assert rep["summary"]["failed"] == 0
    assert rep["summary"]["release_ready"] is True
    chk = rep["checks"][0]
    assert chk["name"] == "audit_cjk_glyphs_and_truncation"
    assert chk["status"] == "pass"
    assert "21 advisory TMP glyph note(s)" in chk["summary"]
    assert chk["details"]["advisory_glyph_warnings"] == 21


def test_preflight_cjk_truncation_warning_blocks_strict(tmp_path: Path) -> None:
    """P0-2: truncation_800p_warnings >= 1 must still downgrade to warn and block --strict."""
    repo = _build_fixture_repo(
        tmp_path,
        cjk_errors=0,
        cjk_glyph_warnings=21,
        cjk_truncation_warnings=1,
    )
    json_out = tmp_path / "strict_trunc_warn.json"
    rc = preflight.main([
        "--repo-root", str(repo),
        "--only", "audit_cjk_glyphs_and_truncation",
        "--json-out", str(json_out),
        "--strict",
    ])
    assert rc == 1
    rep = json.loads(json_out.read_text(encoding="utf-8"))
    assert rep["summary"]["warned"] == 1
    assert rep["summary"]["release_ready"] is False
    chk = rep["checks"][0]
    assert chk["name"] == "audit_cjk_glyphs_and_truncation"
    assert chk["status"] == "warn"


def test_ci_workflow_unity_license_and_ci_required_messages() -> None:
    """P1-5: unity-license summary must be neutral; ci-required must distinguish docs/tools pass vs Unity block."""
    ci_path = REPO_ROOT / ".github" / "workflows" / "ci.yml"
    data = yaml.safe_load(ci_path.read_text(encoding="utf-8"))
    jobs = data["jobs"]

    lic_run = jobs["unity-license"]["steps"][0]["run"]
    assert "未執行 Unity 測試，不能視為通過。ci-required 將失敗。" not in lic_run
    assert "ci-scope" in lic_run and "ci-required" in lic_run

    req_run = jobs["ci-required"]["steps"][0]["run"]
    assert 'if [[ "$NEEDS_UNITY" == false ]]' in req_run
    assert 'elif [[ "$UNITY_RESULT" != success ]]' in req_run
    assert "免執行 Unity EditMode 測試" in req_run
    assert "阻擋合併" in req_run
