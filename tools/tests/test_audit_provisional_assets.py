"""Unit tests for tools/audit_provisional_assets.py (P7-09) and CI workflow (P7-12)."""
from __future__ import annotations

import json
from pathlib import Path
import sys

import pytest

TOOLS_DIR = Path(__file__).resolve().parents[1]
REPO_ROOT = TOOLS_DIR.parent
if str(TOOLS_DIR) not in sys.path:
    sys.path.insert(0, str(TOOLS_DIR))

import audit_provisional_assets as apa  # noqa: E402


SAMPLE_CATALOG_CREATURES = [
    {"id": "sun_solpip_fox", "line_id": "starter_sun_line", "stage": "juvenile", "concept": {"name_zh": "曦芽狐"}},
    {"id": "sun_trisol_fox", "line_id": "starter_sun_line", "stage": "adolescent", "concept": {"name_zh": "三曜狐"}},
    {"id": "sun_hexarose_fox", "line_id": "starter_sun_line", "stage": "adult", "concept": {"name_zh": "六瓣瑰陽狐"}},
    {"id": "sun_solakitsune_overload", "line_id": "starter_sun_line", "stage": "overload", "concept": {"name_zh": "赤冠九曜狐"}},
]

SAMPLE_CATALOG_MOVES = [
    {"id": "light_wheatfield_foxfire", "element": "light", "star": 2, "kind": "ranged", "power": 65},
    {"id": "light_nine_rose_helios", "element": "light", "star": 3, "kind": "aoe", "power": 110},
]


def _write_minimal_catalog(tmp_path: Path) -> tuple[Path, Path]:
    catalog_dir = tmp_path / "Data" / "_catalog"
    (catalog_dir / "creatures").mkdir(parents=True)
    (catalog_dir / "moves").mkdir(parents=True)
    (catalog_dir / "creatures" / "starters.json").write_text(
        json.dumps(SAMPLE_CATALOG_CREATURES, ensure_ascii=False),
        encoding="utf-8",
    )
    (catalog_dir / "moves" / "moves.json").write_text(
        json.dumps(SAMPLE_CATALOG_MOVES, ensure_ascii=False),
        encoding="utf-8",
    )
    retired_path = tmp_path / "Data" / "retired-ids.txt"
    retired_path.write_text("# retired\nline_fire_runefox\n", encoding="utf-8")
    return catalog_dir, retired_path


def test_parse_repo_provisional_assets_counts() -> None:
    """Real repo docs/provisional-assets.md reflects P7-09 retirement: 3 characters + 1 concept art retired, 0 blockers."""
    doc_path = REPO_ROOT / "docs" / "provisional-assets.md"
    catalog_dir = REPO_ROOT / "Data" / "_catalog"
    retired_path = REPO_ROOT / "Data" / "retired-ids.txt"

    report = apa.audit_provisional_assets(doc_path, catalog_dir, retired_path)
    summary = report["summary"]
    by_cat = summary["by_category"]

    assert summary["total_tracked"] == 4
    assert summary["provisional_remaining"] == 0
    assert summary["blocking_count"] == 0
    assert summary["retired_count"] == 4
    assert summary["catalog_anomalies"] == 0
    assert summary["release_gate_ready"] is True
    assert summary["strict_exit_code"] == 0

    assert by_cat["character_models"]["retired"] == 3
    assert by_cat["creature_concept_art"]["retired"] == 1
    assert len(report["blockers"]) == 0


def test_creature_and_move_catalog_cross_reference(tmp_path: Path) -> None:
    """Real repo reports 0 provisional GLBs/VFX; synthetic doc verifies template & VFX cross-reference parsing."""
    report = apa.audit_provisional_assets(
        REPO_ROOT / "docs" / "provisional-assets.md",
        REPO_ROOT / "Data" / "_catalog",
        REPO_ROOT / "Data" / "retired-ids.txt",
    )
    cov = report["catalog_coverage"]
    assert cov["provisional_creature_line_count"] == 0
    assert cov["provisional_creature_glb_count"] == 0
    assert cov["provisional_move_vfx_count"] == 0

    catalog_dir, retired_path = _write_minimal_catalog(tmp_path)
    doc = tmp_path / "provisional-assets.md"
    doc.write_text(
        """# 臨時性資產清單

## 2. 宙獸 GLB

- `Assets/_Project/Art/Creatures/starter_sun_line/<stage>/Model/ch_starter_sun_line_model_form<1..4>.glb` — 暫時採用

## 3. 招式 VFX

- `Assets/_Project/Art/VFX/light/light_wheatfield_foxfire/` — 暫時採用
- `light/light_nine_rose_helios` — 暫時採用
""",
        encoding="utf-8",
    )
    syn = apa.audit_provisional_assets(doc, catalog_dir, retired_path)
    creature_assets = [a for a in syn["assets"] if a["category"] == "creature_models"]
    move_assets = [a for a in syn["assets"] if a["category"] == "move_vfx"]

    assert len(creature_assets) == 4
    assert all(a["catalog_matched"] is True and a["catalog_ref"] is not None for a in creature_assets)
    assert len(move_assets) == 2
    assert all(a["catalog_matched"] is True and a["catalog_ref"] is not None for a in move_assets)
    assert syn["catalog_coverage"]["provisional_creature_line_count"] == 1
    assert syn["catalog_coverage"]["provisional_creature_glb_count"] == 4
    assert syn["catalog_coverage"]["provisional_move_vfx_count"] == 2
    assert syn["catalog_coverage"]["total_creature_forms"] == 4


def test_strict_mode_nonzero_exit_when_provisional_remain(tmp_path: Path) -> None:
    """CLI exits 0 under --strict for retired real repo; exits 1 under --strict when blockers remain."""
    json_out = tmp_path / "report.json"
    md_out = tmp_path / "summary.md"

    repo_args = [
        "--doc",
        str(REPO_ROOT / "docs" / "provisional-assets.md"),
        "--catalog",
        str(REPO_ROOT / "Data" / "_catalog"),
        "--retired-ids",
        str(REPO_ROOT / "Data" / "retired-ids.txt"),
        "--json-out",
        str(json_out),
        "--md-out",
        str(md_out),
    ]
    assert apa.main([*repo_args, "--strict"]) == 0
    assert json_out.is_file()
    assert md_out.is_file()

    catalog_dir, retired_path = _write_minimal_catalog(tmp_path)
    doc = tmp_path / "provisional-blocking.md"
    doc.write_text(
        """# 臨時性資產清單

## 1. 主角 3D 模型

| 角色 ID | 名稱 | 來源 | 路徑 | 狀態 |
|---|---|---|---|---|
| `chr_amemori_sumiha` | 雨森澄羽 | model-rig | `Assets/_Project/Art/Characters/chr_amemori_sumiha/` | 暫時採用 |
""",
        encoding="utf-8",
    )
    syn_args = [
        "--doc",
        str(doc),
        "--catalog",
        str(catalog_dir),
        "--retired-ids",
        str(retired_path),
        "--json-out",
        str(tmp_path / "syn.json"),
        "--md-out",
        str(tmp_path / "syn.md"),
    ]
    assert apa.main(syn_args) == 0
    assert apa.main([*syn_args, "--strict"]) == 1


def test_strict_mode_zero_exit_when_all_retired(tmp_path: Path) -> None:
    """When all registered assets are marked finalized/retired, --strict returns 0."""
    catalog_dir, retired_path = _write_minimal_catalog(tmp_path)
    doc = tmp_path / "provisional-assets.md"
    doc.write_text(
        """# 臨時性資產清單（Provisional Assets）

## 1. 3D 角色模型（已定稿）

| 角色 ID | 顯示名稱 | 來源任務 | 資產路徑 | 狀態 |
|---|---|---|---|---|
| `chr_amemori_sumiha` | 雨森澄羽 | `mdl-final-01` | `Assets/_Project/Art/Characters/chr_amemori_sumiha/` | 已定稿（已取代臨時模型） |

## 2. 宙獸（已定稿）

- `Assets/_Project/Art/Creatures/starter_sun_line/<stage>/Model/ch_starter_sun_line_model_form<1..4>.glb`（已定稿退場）

## 3. 招式 VFX（已定稿）

- `Assets/_Project/Art/VFX/light/light_wheatfield_foxfire/`、`light/light_nine_rose_helios/`（已定稿取代）
""",
        encoding="utf-8",
    )

    json_out = tmp_path / "clean_report.json"
    rc = apa.main(
        [
            "--doc",
            str(doc),
            "--catalog",
            str(catalog_dir),
            "--retired-ids",
            str(retired_path),
            "--json-out",
            str(json_out),
            "--strict",
        ]
    )
    assert rc == 0

    payload = json.loads(json_out.read_text(encoding="utf-8"))
    assert payload["summary"]["total_tracked"] == 7
    assert payload["summary"]["provisional_remaining"] == 0
    assert payload["summary"]["blocking_count"] == 0
    assert payload["summary"]["retired_count"] == 7
    assert payload["summary"]["retirement_progress_pct"] == 100.0
    assert payload["summary"]["release_gate_ready"] is True
    assert payload["blockers"] == []


def test_strict_mode_zero_exit_when_doc_empty_of_provisional(tmp_path: Path) -> None:
    """A document with zero remaining provisional entries passes --strict with 100% progress."""
    catalog_dir, retired_path = _write_minimal_catalog(tmp_path)
    doc = tmp_path / "provisional-assets.md"
    doc.write_text(
        "# 臨時性資產清單（Provisional Assets）\n\n所有臨時資產均已退場清空。\n",
        encoding="utf-8",
    )
    rc = apa.main(
        [
            "--doc",
            str(doc),
            "--catalog",
            str(catalog_dir),
            "--retired-ids",
            str(retired_path),
            "--strict",
        ]
    )
    assert rc == 0


def test_partial_retirement_progress_calculation(tmp_path: Path) -> None:
    """Mixed provisional and retired assets compute exact blocking counts and progress percentage."""
    catalog_dir, retired_path = _write_minimal_catalog(tmp_path)
    doc = tmp_path / "provisional-assets.md"
    doc.write_text(
        """# 臨時性資產清單

## 1. 3D 角色模型

| 角色 ID | 顯示名稱 | 來源任務 | 資產路徑 | 狀態 |
|---|---|---|---|---|
| `chr_amemori_sumiha` | 雨森澄羽 | `mdl-1` | `Assets/_Project/Art/Characters/chr_amemori_sumiha/` | 已定稿 |
| `chr_roen` | 羅恩 | `mdl-2` | `Assets/_Project/Art/Characters/chr_roen/` | 暫時採用 |

## 3. 招式 VFX

- `Assets/_Project/Art/VFX/light/light_wheatfield_foxfire/`（已取代）
- `Assets/_Project/Art/VFX/light/light_nine_rose_helios/`（暫時採用）
""",
        encoding="utf-8",
    )

    report = apa.audit_provisional_assets(doc, catalog_dir, retired_path)
    s = report["summary"]
    assert s["total_tracked"] == 4
    assert s["retired_count"] == 2
    assert s["provisional_remaining"] == 2
    assert s["retirement_progress_pct"] == 50.0
    assert s["release_gate_ready"] is False
    assert {b["asset_id"] for b in report["blockers"]} == {"chr_roen", "light_nine_rose_helios"}


def test_missing_catalog_entries_trigger_error_anomalies(tmp_path: Path) -> None:
    """Unmatched creature line or move VFX emits error anomalies and fails --strict even if retired."""
    catalog_dir, retired_path = _write_minimal_catalog(tmp_path)
    doc = tmp_path / "provisional-assets.md"
    doc.write_text(
        """# 臨時性資產清單

## 2. 宙獸

- `Assets/_Project/Art/Creatures/nonexistent_line/<stage>/Model/ch_nonexistent_line_model_form<1..4>.glb`（已定稿）

## 3. 招式 VFX

- `Assets/_Project/Art/VFX/fire/fire_missing_move/`（已定稿）
""",
        encoding="utf-8",
    )

    report = apa.audit_provisional_assets(doc, catalog_dir, retired_path)
    codes = [a["code"] for a in report["anomalies"]]
    assert codes.count("CREATURE_CATALOG_MISSING") == 4
    assert codes.count("MOVE_VFX_CATALOG_MISSING") == 1
    assert report["summary"]["release_gate_ready"] is False
    assert apa.main(["--doc", str(doc), "--catalog", str(catalog_dir), "--strict"]) == 1


def test_retired_id_reference_triggers_anomaly(tmp_path: Path) -> None:
    """Referencing a retired ID from Data/retired-ids.txt produces RETIRED_ID_REFERENCED."""
    catalog_dir, retired_path = _write_minimal_catalog(tmp_path)
    doc = tmp_path / "provisional-assets.md"
    doc.write_text(
        """# 臨時性資產清單

## 2. 宙獸

- `Assets/_Project/Art/Creatures/line_fire_runefox/juvenile/Model/ch_line_fire_runefox_model_form1.glb`
""",
        encoding="utf-8",
    )
    report = apa.audit_provisional_assets(doc, catalog_dir, retired_path)
    assert any(a["code"] == "RETIRED_ID_REFERENCED" for a in report["anomalies"])


def test_vfx_element_mismatch_warning(tmp_path: Path) -> None:
    """Mismatched element directory in VFX path vs catalog produces a warning anomaly."""
    catalog_dir, retired_path = _write_minimal_catalog(tmp_path)
    doc = tmp_path / "provisional-assets.md"
    doc.write_text(
        """# 臨時性資產清單

## 3. 招式 VFX

- `Assets/_Project/Art/VFX/fire/light_wheatfield_foxfire/`
""",
        encoding="utf-8",
    )
    report = apa.audit_provisional_assets(doc, catalog_dir, retired_path)
    assert any(
        a["code"] == "MOVE_VFX_ELEMENT_MISMATCH" and a["severity"] == "warning"
        for a in report["anomalies"]
    )


def test_missing_doc_returns_exit_code_2(tmp_path: Path) -> None:
    """Missing --doc file exits with code 2."""
    rc = apa.main(["--doc", str(tmp_path / "does-not-exist.md")])
    assert rc == 2


def test_markdown_summary_renders_sections(tmp_path: Path) -> None:
    """Markdown summary renders release-ready state for real repo and blocker table for provisional docs."""
    report = apa.audit_provisional_assets(
        REPO_ROOT / "docs" / "provisional-assets.md",
        REPO_ROOT / "Data" / "_catalog",
        REPO_ROOT / "Data" / "retired-ids.txt",
    )
    md = apa.render_markdown_summary(report)
    assert "# Provisional Assets Retirement Audit Report" in md
    assert "PASS (Ready for Release)" in md
    assert "## Category Breakdown" in md
    assert "## Release Blockers" in md
    assert "No provisional asset blockers remain" in md

    catalog_dir, retired_path = _write_minimal_catalog(tmp_path)
    doc = tmp_path / "provisional-blockers.md"
    doc.write_text(
        """# 臨時性資產清單

## 1. 主角 3D 模型

| 角色 ID | 名稱 | 來源 | 路徑 | 狀態 |
|---|---|---|---|---|
| `chr_amemori_sumiha` | 雨森澄羽 | model-rig | `Assets/_Project/Art/Characters/chr_amemori_sumiha/` | 暫時採用 |

## 3. 招式 VFX

- `Assets/_Project/Art/VFX/light/light_wheatfield_foxfire/` — 暫時採用
""",
        encoding="utf-8",
    )
    syn_md = apa.render_markdown_summary(apa.audit_provisional_assets(doc, catalog_dir, retired_path))
    assert "chr_amemori_sumiha" in syn_md
    assert "light_wheatfield_foxfire" in syn_md


def test_ci_workflow_yaml_valid_and_preserves_existing_jobs() -> None:
    """Validate .github/workflows/ci.yml with PyYAML and verify P7-12 additions & preservation."""
    yaml = pytest.importorskip("yaml")
    ci_path = REPO_ROOT / ".github" / "workflows" / "ci.yml"
    assert ci_path.is_file()

    parsed = yaml.safe_load(ci_path.read_text(encoding="utf-8"))
    assert isinstance(parsed, dict)

    triggers = parsed.get(True) or parsed.get("on")
    assert isinstance(triggers, dict)
    for expected_trigger in ("pull_request", "push", "schedule", "workflow_dispatch"):
        assert expected_trigger in triggers

    jobs = parsed["jobs"]
    # All 5 original jobs preserved
    for legacy_job in ("validate-data", "ci-scope", "unity-license", "editmode-tests", "ci-required"):
        assert legacy_job in jobs

    # New P7-12 jobs present
    for new_job in ("fast-pr-gate", "nightly-playmode-tests", "nightly-dedicated-server-build"):
        assert new_job in jobs

    fast_gate_text = json.dumps(jobs["fast-pr-gate"])
    for expected_tool in (
        "tools/validate-data",
        "tools/audit_catalog_l10n.py",
        "tools/audit_csharp_contracts.py",
        "tools/balance/monte_carlo_sim.py",
        "tools/audit_provisional_assets.py",
    ):
        assert expected_tool in fast_gate_text

    assert "fast-pr-gate" in jobs["ci-required"]["needs"]
