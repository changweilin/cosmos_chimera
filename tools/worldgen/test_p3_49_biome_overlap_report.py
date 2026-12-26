"""Pytest suite for out/p3_49_biome_overlap_report.py (P3-49-BIOME-OVERLAP-REPORT-TOOL)."""

from __future__ import annotations

import json
import math
from pathlib import Path
import sys

import pytest

# Ensure sibling module in out/ is importable regardless of pytest CWD.
OUT_DIR = Path(__file__).resolve().parent
if str(OUT_DIR) not in sys.path:
    sys.path.insert(0, str(OUT_DIR))

import p3_49_biome_overlap_report as tool  # noqa: E402


def test_canonical_landforms_count_and_uniqueness() -> None:
    ids = [lf.landform_id for lf in tool.CANONICAL_LANDFORMS]
    assert len(ids) == 24
    assert len(set(ids)) == 24
    for lf in tool.CANONICAL_LANDFORMS:
        assert lf.canopy_weights, f"{lf.landform_id} canopy empty"
        assert lf.understory_weights, f"{lf.landform_id} understory empty"
        assert all(w > 0 for w in lf.canopy_weights.values())
        assert all(w > 0 for w in lf.understory_weights.values())


def test_normalization_sums_to_one_and_rejects_invalid() -> None:
    for lf in tool.CANONICAL_LANDFORMS:
        c_norm = tool.normalize_weights(lf.canopy_weights)
        u_norm = tool.normalize_weights(lf.understory_weights)
        assert math.isclose(sum(c_norm.values()), 1.0, rel_tol=0.0, abs_tol=1e-12)
        assert math.isclose(sum(u_norm.values()), 1.0, rel_tol=0.0, abs_tol=1e-12)
        assert all(0.0 <= v <= 1.0 for v in c_norm.values())
        assert all(0.0 <= v <= 1.0 for v in u_norm.values())

    with pytest.raises(ValueError):
        tool.normalize_weights({})
    with pytest.raises(ValueError):
        tool.normalize_weights({"a": -1, "b": 2})
    with pytest.raises(ValueError):
        tool.normalize_weights({"a": 0, "b": 0})


def test_pair_count_is_276_and_no_self_or_duplicate_pairs() -> None:
    report = tool.build_report()
    assert report["parameters"]["landform_count"] == 24
    assert report["parameters"]["pair_count"] == 276
    assert len(report["pairs"]) == 276

    seen = set()
    for pair in report["pairs"]:
        a, b = pair["landform_a"], pair["landform_b"]
        assert a != b, f"Self-pair found: {a}"
        key = tuple(sorted((a, b)))
        assert key not in seen, f"Duplicate pair found: {key}"
        seen.add(key)


def test_symmetry_and_identity() -> None:
    for lf in tool.CANONICAL_LANDFORMS:
        p = tool.normalize_weights(lf.canopy_weights)
        assert math.isclose(tool.schoeners_d(p, p), 1.0, abs_tol=1e-12)
        assert math.isclose(tool.cosine_similarity(p, p), 1.0, abs_tol=1e-12)
        assert math.isclose(tool.weighted_jaccard(p, p), 1.0, abs_tol=1e-12)
        assert math.isclose(tool.species_jaccard(p, p), 1.0, abs_tol=1e-12)

    a = tool.normalize_weights(tool.CANONICAL_LANDFORMS[0].canopy_weights)
    b = tool.normalize_weights(tool.CANONICAL_LANDFORMS[3].canopy_weights)
    assert math.isclose(tool.schoeners_d(a, b), tool.schoeners_d(b, a), abs_tol=1e-12)
    assert math.isclose(tool.cosine_similarity(a, b), tool.cosine_similarity(b, a), abs_tol=1e-12)
    assert math.isclose(tool.weighted_jaccard(a, b), tool.weighted_jaccard(b, a), abs_tol=1e-12)
    assert math.isclose(tool.species_jaccard(a, b), tool.species_jaccard(b, a), abs_tol=1e-12)


def test_threshold_flagging_strict_greater_than() -> None:
    assert tool.classify_pair(0.65, 0.65, 0.65) == "below_threshold"
    assert tool.classify_pair(0.650001, 0.65, 0.65) == "canopy_only_flagged"
    assert tool.classify_pair(0.65, 0.650001, 0.65) == "understory_only_flagged"
    assert tool.classify_pair(0.650001, 0.650001, 0.65) == "dual_layer_flagged"
    assert tool.classify_pair(0.90, 0.10, 0.65) == "canopy_only_flagged"
    assert tool.classify_pair(0.10, 0.90, 0.65) == "understory_only_flagged"


def test_report_flag_counts_match_pair_records() -> None:
    threshold = 0.65
    report = tool.build_report(threshold=threshold)
    s = report["summary"]
    pairs = report["pairs"]

    expected_dual = [p for p in pairs if p["canopy"]["schoeners_d"] > threshold and p["understory"]["schoeners_d"] > threshold]
    expected_canopy_only = [p for p in pairs if p["canopy"]["schoeners_d"] > threshold and p["understory"]["schoeners_d"] <= threshold]
    expected_under_only = [p for p in pairs if p["understory"]["schoeners_d"] > threshold and p["canopy"]["schoeners_d"] <= threshold]

    assert s["dual_layer_flagged_count"] == len(expected_dual)
    assert s["canopy_only_flagged_count"] == len(expected_canopy_only)
    assert s["understory_only_flagged_count"] == len(expected_under_only)
    assert s["any_layer_flagged_count"] == len(expected_dual) + len(expected_canopy_only) + len(expected_under_only)


def test_deterministic_json_and_markdown_output() -> None:
    r1 = tool.build_report()
    r2 = tool.build_report()
    j1 = json.dumps(r1, indent=2, ensure_ascii=False)
    j2 = json.dumps(r2, indent=2, ensure_ascii=False)
    assert j1 == j2
    assert tool.render_markdown(r1) == tool.render_markdown(r2)


def test_parse_scatter_biomes_cs_snippet() -> None:
    snippet = '''
    B("alpha", 0.25f,
        C(("tree", 3), ("granite", 1)),
        C(("tall_grass", 2), ("shrub", 2))),
    B("beta", 0.5f,
        C(("tree", 2), ("granite", 2)),
        C(("tall_grass", 3), ("shrub", 1))),
    '''
    parsed = tool.parse_scatter_biomes_cs(snippet)
    assert len(parsed) == 2
    assert parsed[0].landform_id == "alpha"
    assert parsed[0].under_chance == 0.25
    assert parsed[0].canopy_weights == {"tree": 3, "granite": 1}
    assert parsed[1].understory_weights == {"tall_grass": 3, "shrub": 1}
