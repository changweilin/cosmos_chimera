#!/usr/bin/env python3
"""Unit and integration tests for tools/audit_cjk_glyphs_and_truncation.py (P4-08 / SM-21)."""
from __future__ import annotations

import json
import sys
from pathlib import Path

import pytest

TOOLS_DIR = Path(__file__).resolve().parents[1]
REPO_ROOT = Path(__file__).resolve().parents[2]
if str(TOOLS_DIR) not in sys.path:
    sys.path.insert(0, str(TOOLS_DIR))

import audit_cjk_glyphs_and_truncation as auditor


def _write_json(path: Path, payload: object) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(payload, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")


def _make_minimal_fixture(tmp_path: Path) -> Path:
    """Create a minimal valid trilingual repository fixture under tmp_path."""
    _write_json(
        tmp_path / "Data" / "l10n" / "traits.zh-TW.json",
        {"trait_test": {"name": "星輝護盾", "description": "受到攻擊時回復生命。"}},
    )
    _write_json(
        tmp_path / "Data" / "l10n" / "traits.en.json",
        {"trait_test": {"name": "Starlight Ward", "description": "Restores HP when hit."}},
    )
    _write_json(
        tmp_path / "Data" / "l10n" / "traits.ja.json",
        {"trait_test": {"name": "星輝の盾", "description": "攻撃を受けるとHPを回復する。"}},
    )
    _write_json(
        tmp_path / "Data" / "l10n" / "achievements.zh-TW.json",
        {"ach_1": {"name": "初遇", "description": "完成新手教學。", "hidden_hint": ""}},
    )
    _write_json(
        tmp_path / "Data" / "l10n" / "achievements.en.json",
        {"ach_1": {"name": "First Steps", "description": "Complete the tutorial.", "hidden_hint": ""}},
    )
    _write_json(
        tmp_path / "Data" / "l10n" / "achievements.ja.json",
        {"ach_1": {"name": "初遭遇", "description": "チュートリアルを完了する。", "hidden_hint": ""}},
    )
    _write_json(
        tmp_path / "Assets" / "_Project" / "Data" / "Copy" / "strings.json",
        {
            "ui.lobby.start_run": {"zh-TW": "開始探索", "en": "Start Run", "ja": "探索開始"},
            "ui.hud.hp_label": {"zh-TW": "生命 {hp}", "en": "HP {hp}", "ja": "HP {hp}"},
        },
    )
    _write_json(
        tmp_path / "Assets" / "_Project" / "Data" / "Copy" / "credits.json",
        {
            "page_title": {"zh-TW": "製作團隊", "en": "Credits", "ja": "クレジット"},
        },
    )
    _write_json(
        tmp_path / "tools" / "steam" / "store_copy.json",
        {
            "short_description": {
                "zh-TW": "星海奇幻宙獸冒險。",
                "en": "A cosmic creature adventure.",
                "ja": "星海の宙獣アドベンチャー。",
            }
        },
    )
    return tmp_path


class TestVisualWidthAndAbbreviation:
    def test_visual_width_cjk_and_rich_text(self) -> None:
        assert auditor.visual_width("ABC") == 3.0
        assert auditor.visual_width("宙獸") == 4.0
        assert auditor.visual_width("<color=#FFD700>宙獸</color> <b>HP</b>") == 7.0

    def test_multiline_max_line_width(self) -> None:
        max_w, widest, count = auditor.max_line_visual_width("Short\nThis is a longer line\nMid")
        assert count == 3
        assert widest == "This is a longer line"
        assert max_w == 21.0

    def test_suggest_abbreviation_respects_budget_and_preserves_vars(self) -> None:
        long_en = "Configuration & Recommended Character Selection ({slot})"
        sugg = auditor.suggest_abbreviation(long_en, 24.0, "en")
        assert auditor.visual_width(sugg) <= 24.0

        long_zh = "請選擇目前尚未進行編組的宙獸（切換）"
        sugg_zh = auditor.suggest_abbreviation(long_zh, 24.0, "zh-TW")
        assert auditor.visual_width(sugg_zh) <= 24.0

        long_ja = "ゲームエンジン・サードパーティパッケージ（自動検出）"
        sugg_ja = auditor.suggest_abbreviation(long_ja, 36.0, "ja")
        assert auditor.visual_width(sugg_ja) <= 36.0


class TestAlignmentAndPlaceholders:
    def test_minimal_fixture_passes_strict(self, tmp_path: Path) -> None:
        root = _make_minimal_fixture(tmp_path)
        out_json = tmp_path / "report.json"
        rc = auditor.main(["--repo-root", str(root), "--strict", "--json-out", str(out_json)])
        assert rc == 0
        report = json.loads(out_json.read_text(encoding="utf-8"))
        assert report["summary"]["status"] == "PASS"
        assert report["summary"]["trilingual_coverage_pct"] == 100.0
        assert report["summary"]["total_errors"] == 0
        assert report["summary"]["truncation_800p_warnings"] == 0

    def test_detects_missing_locale_file(self, tmp_path: Path) -> None:
        root = _make_minimal_fixture(tmp_path)
        (root / "Data" / "l10n" / "traits.ja.json").unlink()
        rc = auditor.main(["--repo-root", str(root), "--strict"])
        assert rc == 1
        report = auditor.run_audit(root)
        codes = {i["code"] for i in report["alignment_issues"]}
        assert "MISSING_LOCALE_FILE" in codes

    def test_detects_missing_locale_key_and_format_var_mismatch(self, tmp_path: Path) -> None:
        root = _make_minimal_fixture(tmp_path)
        _write_json(
            root / "Assets" / "_Project" / "Data" / "Copy" / "strings.json",
            {
                "ui.lobby.start_run": {"zh-TW": "開始", "en": "Start"},
                "ui.hud.hp_label": {"zh-TW": "生命 {hp}", "en": "HP {value}", "ja": "HP {hp}"},
            },
        )
        report = auditor.run_audit(root)
        codes = {i["code"] for i in report["alignment_issues"]}
        assert "MISSING_LOCALE" in codes
        assert "FORMAT_VAR_MISMATCH" in codes
        assert auditor.main(["--repo-root", str(root), "--strict"]) == 1

    def test_detects_empty_mismatch_on_hidden_hint(self, tmp_path: Path) -> None:
        root = _make_minimal_fixture(tmp_path)
        _write_json(
            root / "Data" / "l10n" / "achievements.en.json",
            {"ach_1": {"name": "First Steps", "description": "Complete.", "hidden_hint": "Secret hint"}},
        )
        report = auditor.run_audit(root)
        codes = {i["code"] for i in report["alignment_issues"]}
        assert "EMPTY_MISMATCH" in codes

    def test_detects_placeholder_tokens_and_respects_allowlist(self, tmp_path: Path) -> None:
        root = _make_minimal_fixture(tmp_path)
        _write_json(
            root / "Assets" / "_Project" / "Data" / "Copy" / "strings.json",
            {
                "ui.hud.bearing_unavailable": {
                    "zh-TW": "目標距離（方向未定）",
                    "en": "Distance (bearing unavailable)",
                    "ja": "距離（方位不明）",
                },
                "ui.lobby.bad_copy": {
                    "zh-TW": "待補文案",
                    "en": "TODO fill me",
                    "ja": "未翻訳テキスト",
                },
            },
        )
        report = auditor.run_audit(root)
        assert report["summary"]["allowlisted_placeholder_hits"] == 1
        assert report["summary"]["placeholder_errors"] == 3
        assert auditor.main(["--repo-root", str(root), "--strict"]) == 1


class TestGlyphCoverageAndRareChars:
    def test_detects_ext_b_pua_and_control_as_errors(self, tmp_path: Path) -> None:
        root = _make_minimal_fixture(tmp_path)
        _write_json(
            root / "Assets" / "_Project" / "Data" / "Copy" / "strings.json",
            {
                "ui.lobby.extb": {"zh-TW": "測試𠀀字", "en": "Test\u200bZWSP", "ja": "私用\ue001領域"},
            },
        )
        report = auditor.run_audit(root)
        categories = {g["category"]: g["severity"] for g in report["glyph_alerts"]}
        assert categories["CJK_Extension_B_Plus"] == "error"
        assert categories["Control_Or_Unassigned"] == "error"
        assert categories["Private_Use_Area"] == "error"
        assert report["summary"]["glyph_errors"] == 3
        assert auditor.main(["--repo-root", str(root), "--strict"]) == 1

    def test_detects_ext_a_compat_and_non_cp932_as_warnings(self, tmp_path: Path) -> None:
        root = _make_minimal_fixture(tmp_path)
        _write_json(
            root / "Assets" / "_Project" / "Data" / "Copy" / "strings.json",
            {
                "ui.lobby.rare": {"zh-TW": "擴展㐀字", "en": "Rare", "ja": "傳統籙字"},
            },
        )
        report = auditor.run_audit(root)
        categories = {g["category"]: g["severity"] for g in report["glyph_alerts"]}
        assert categories["CJK_Extension_A"] == "warning"
        assert categories["RARE_CJK_OUTSIDE_CP932_JA"] == "warning"
        assert report["summary"]["glyph_errors"] == 0
        assert auditor.main(["--repo-root", str(root), "--strict"]) == 0


class TestTruncationBudget800p:
    def test_detects_button_truncation_and_fail_on_truncation_flag(self, tmp_path: Path) -> None:
        root = _make_minimal_fixture(tmp_path)
        _write_json(
            root / "Assets" / "_Project" / "Data" / "Copy" / "strings.json",
            {
                "ui.lobby.confirm": {
                    "zh-TW": "請選擇目前尚未進行編組的超級長按鈕文字",
                    "en": "Confirm Very Long Steam Deck Button Label",
                    "ja": "確認用の非常に長いボタンテキスト設定",
                }
            },
        )
        report = auditor.run_audit(root)
        assert report["summary"]["truncation_800p_warnings"] == 3
        for alert in report["truncation_alerts"]:
            assert alert["slot"] == "button"
            assert alert["overflow_units"] > 0
            assert alert["suggested_width"] <= alert["budget_width"]

        # Without --fail-on-truncation, --strict passes (warnings only)
        assert auditor.main(["--repo-root", str(root), "--strict"]) == 0
        # With --fail-on-truncation, --strict returns 1
        assert auditor.main(["--repo-root", str(root), "--strict", "--fail-on-truncation"]) == 1


class TestLiveRepoIntegration:
    def test_full_repo_audit_passes_strict_and_covers_upstreams(self, tmp_path: Path) -> None:
        if not (REPO_ROOT / "Data" / "l10n" / "achievements.zh-TW.json").exists():
            pytest.skip("Upstream SM-16 achievements l10n not present in repository checkout")
        out_json = tmp_path / "live_report.json"
        rc = auditor.main(["--repo-root", str(REPO_ROOT), "--strict", "--json-out", str(out_json)])
        assert rc == 0
        report = json.loads(out_json.read_text(encoding="utf-8"))
        summary = report["summary"]
        assert summary["status"] == "PASS"
        assert summary["trilingual_coverage_pct"] == 100.0
        assert summary["alignment_errors"] == 0
        assert summary["placeholder_errors"] == 0
        assert summary["glyph_errors"] == 0
        assert summary["unique_unicode_chars"] > 2000

        # Verify SM-13 (traits, eggs), SM-15 (credits, store_copy), SM-16 (achievements) are all scanned
        domains = report["domain_key_counts"]
        for expected in ("traits", "eggs", "achievements", "strings", "credits", "store_copy"):
            assert expected in domains and domains[expected] > 0

        # Every truncation alert must provide a valid abbreviation fitting within its slot budget
        for alert in report["truncation_alerts"]:
            assert alert["suggested_abbreviation"]
            assert alert["suggested_width"] <= alert["budget_width"]
