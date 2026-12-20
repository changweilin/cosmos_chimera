#!/usr/bin/env python3
"""P7-09 Provisional Assets Retirement Audit Tool.

Parses docs/provisional-assets.md and cross-checks Data/_catalog/ (and optional
Data/retired-ids.txt) to inventory every registered provisional asset category
(protagonist 3D models, creature evolution-line GLBs, signature move VFX, and
historical migrations), emitting a machine-readable retirement progress &
release-blocker JSON report plus an optional Markdown summary.

Usage (from repository root):
    python3 tools/audit_provisional_assets.py \
        --doc docs/provisional-assets.md \
        --catalog Data/_catalog \
        --retired-ids Data/retired-ids.txt \
        --json-out provisional_assets_report.json \
        --md-out PROVISIONAL_ASSETS_SUMMARY.md \
        --strict

Pure Python 3 standard library only (zero external dependencies).
"""
from __future__ import annotations

import argparse
from collections import Counter
from dataclasses import asdict, dataclass
from datetime import datetime, timezone
import json
from pathlib import Path
import re
import sys
from typing import Any

REPO_ROOT = Path(__file__).resolve().parents[1]
SCHEMA_VERSION = "1.0.0"
TOOL_NAME = "tools/audit_provisional_assets.py"

STAGE_BY_FORM_INDEX: tuple[tuple[int, str], ...] = (
    (1, "juvenile"),
    (2, "adolescent"),
    (3, "adult"),
    (4, "overload"),
)

# Keywords indicating an entry has completed retirement/replacement/migration.
RETIRED_KEYWORDS: tuple[str, ...] = (
    "已定稿",
    "已取代",
    "已退場",
    "已移除",
    "已搬移",
    "已完成替換",
    "核准沿用程序化",
    "歷史封存",
    "finalized",
    "retired",
    "replaced",
    "migrated",
    "removed",
    "done",
)

# Keywords explicitly marking an entry as still provisional (not yet retired).
PROVISIONAL_KEYWORDS: tuple[str, ...] = (
    "暫時採用",
    "待取代",
    "待替換",
    "尚未定稿",
    "未定稿",
    "provisional",
    "placeholder",
    "wip",
    "pending",
)

# Regex patterns for parsing docs/provisional-assets.md
HEADING_RE = re.compile(r"^##\s+(.+?)\s*$")
TABLE_ROW_RE = re.compile(r"^\|(.+)\|\s*$")
TABLE_SEP_RE = re.compile(r"^\s*:?-{2,}:?\s*$")
BACKTICK_RE = re.compile(r"`([^`]+)`")

CREATURE_TEMPLATE_RE = re.compile(
    r"(Assets/_Project/Art/Creatures/([a-z0-9_]+)/<stage>/Model/ch_([a-z0-9_]+)_model_form<(\d+)\.\.(\d+)>\.glb)"
)
CREATURE_SINGLE_GLB_RE = re.compile(
    r"(Assets/_Project/Art/Creatures/([a-z0-9_]+)/([a-z0-9_]+)/Model/([^`\s]+\.glb))"
)
CREATURE_MIGRATED_RE = re.compile(
    r"Assets/_Project/Art/Creatures/([a-z0-9_]+)/"
)
VFX_FULL_RE = re.compile(
    r"Assets/_Project/Art/VFX/([a-z0-9_]+)/([a-z0-9_]+)/?"
)
VFX_SHORT_RE = re.compile(
    r"^([a-z0-9_]+)/([a-z0-9_]+)/?$"
)
TASK_REF_RE = re.compile(r"`((?:mdl|cr|mv|vfx)-[0-9a-zA-Z_-]+)`")


@dataclass(frozen=True)
class ProvisionalAssetRecord:
    asset_id: str
    category: str  # character_models | creature_models | move_vfx | creature_concept_art | other
    display_name: str
    path: str
    source_ref: str
    status: str  # provisional | retired
    blocking: bool
    raw_status: str
    doc_line: int
    catalog_matched: bool | None = None
    catalog_ref: dict[str, Any] | None = None
    exit_criteria: str = ""


@dataclass(frozen=True)
class CatalogAnomaly:
    code: str
    severity: str  # error | warning
    category: str
    asset_id: str
    message: str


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


def load_catalog_index(catalog_dir: Path | None) -> dict[str, Any]:
    """Scan Data/_catalog/ for creatures, moves, and character-creature links."""
    index: dict[str, Any] = {
        "catalog_available": False,
        "creatures_by_id": {},
        "creatures_by_line_stage": {},
        "creature_lines": set(),
        "moves_by_id": {},
        "character_links_loaded": False,
        "character_links_summary": {},
        "source_files": [],
    }
    if catalog_dir is None or not catalog_dir.exists():
        return index

    index["catalog_available"] = True

    creatures_dir = catalog_dir / "creatures"
    if creatures_dir.is_dir():
        for json_file in sorted(creatures_dir.glob("*.json")):
            index["source_files"].append(json_file.name)
            try:
                payload = json.loads(json_file.read_text(encoding="utf-8"))
            except json.JSONDecodeError:
                continue
            if not isinstance(payload, list):
                continue
            for item in payload:
                if not isinstance(item, dict):
                    continue
                cid = item.get("id")
                line_id = item.get("line_id")
                stage = item.get("stage")
                if isinstance(cid, str):
                    concept = item.get("concept") if isinstance(item.get("concept"), dict) else {}
                    rec = {
                        "id": cid,
                        "line_id": line_id,
                        "stage": stage,
                        "name_zh": concept.get("name_zh", ""),
                        "name_en": concept.get("name_en", ""),
                        "file": json_file.name,
                    }
                    index["creatures_by_id"][cid] = rec
                    if isinstance(line_id, str):
                        index["creature_lines"].add(line_id)
                        if isinstance(stage, str):
                            index["creatures_by_line_stage"][(line_id, stage)] = rec

    moves_dir = catalog_dir / "moves"
    if moves_dir.is_dir():
        for json_file in sorted(moves_dir.glob("*.json")):
            index["source_files"].append(json_file.name)
            try:
                payload = json.loads(json_file.read_text(encoding="utf-8"))
            except json.JSONDecodeError:
                continue
            if not isinstance(payload, list):
                continue
            for item in payload:
                if not isinstance(item, dict):
                    continue
                mid = item.get("id")
                if isinstance(mid, str):
                    index["moves_by_id"][mid] = {
                        "id": mid,
                        "element": item.get("element", ""),
                        "star": item.get("star"),
                        "kind": item.get("kind", ""),
                        "power": item.get("power"),
                        "file": json_file.name,
                    }

    links_file = catalog_dir / "character-creature-links.json"
    if links_file.is_file():
        index["source_files"].append(links_file.name)
        try:
            payload = json.loads(links_file.read_text(encoding="utf-8"))
            if isinstance(payload, dict):
                index["character_links_loaded"] = True
                index["character_links_summary"] = {
                    "trial_wardens": len(payload.get("trial_wardens", []))
                    if isinstance(payload.get("trial_wardens"), list)
                    else 0,
                    "field_utility_quests": len(payload.get("field_utility_quests", []))
                    if isinstance(payload.get("field_utility_quests"), list)
                    else 0,
                    "side_field_utility_quests": len(payload.get("side_field_utility_quests", []))
                    if isinstance(payload.get("side_field_utility_quests"), list)
                    else 0,
                }
        except json.JSONDecodeError:
            pass

    return index


def _classify_section(heading: str) -> str:
    lower = heading.lower()
    if "總結" in heading or "summary" in lower:
        return "summary"
    if "角色" in heading or "主角" in heading or "character" in lower:
        return "character_models"
    if "宙獸" in heading or "creature" in lower:
        return "creature_models"
    if "vfx" in lower or "招式" in heading or "move" in lower:
        return "move_vfx"
    return "other"


def _infer_status(text: str, default_provisional: bool = True) -> str:
    lower = text.lower()
    has_retired = any(kw in text or kw in lower for kw in RETIRED_KEYWORDS)
    has_provisional = any(kw in text or kw in lower for kw in PROVISIONAL_KEYWORDS)
    if has_retired and not has_provisional:
        return "retired"
    if has_provisional:
        return "provisional"
    return "provisional" if default_provisional else "retired"


def _strip_code_ticks(cell: str) -> str:
    s = cell.strip()
    if len(s) >= 2 and s.startswith("`") and s.endswith("`"):
        return s[1:-1].strip()
    return s


def parse_provisional_assets_doc(
    doc_path: Path,
    catalog_index: dict[str, Any],
) -> tuple[list[ProvisionalAssetRecord], list[CatalogAnomaly]]:
    """Parse docs/provisional-assets.md into structured asset records and catalog anomalies."""
    text = doc_path.read_text(encoding="utf-8")
    lines = text.splitlines()

    records: list[ProvisionalAssetRecord] = []
    anomalies: list[CatalogAnomaly] = []
    seen_asset_ids: set[str] = set()

    current_section = "other"
    section_heading = ""
    table_headers: list[str] | None = None

    creatures_by_line_stage: dict[tuple[str, str], dict[str, Any]] = catalog_index.get(
        "creatures_by_line_stage", {}
    )
    moves_by_id: dict[str, dict[str, Any]] = catalog_index.get("moves_by_id", {})
    catalog_available: bool = bool(catalog_index.get("catalog_available", False))

    for lineno, raw_line in enumerate(lines, start=1):
        line = raw_line.strip()
        if not line:
            table_headers = None
            continue

        heading_match = HEADING_RE.match(line)
        if heading_match:
            section_heading = heading_match.group(1)
            current_section = _classify_section(section_heading)
            table_headers = None
            continue

        # 1. Markdown table rows (character models or any tabular section)
        table_match = TABLE_ROW_RE.match(line)
        if table_match:
            if current_section == "summary":
                continue
            cells = [c.strip() for c in table_match.group(1).split("|")]
            if all(TABLE_SEP_RE.match(c) for c in cells):
                continue
            if table_headers is None:
                table_headers = cells
                continue
            if len(cells) >= 4:
                asset_id = _strip_code_ticks(cells[0])
                display_name = _strip_code_ticks(cells[1])
                source_ref = _strip_code_ticks(cells[2])
                asset_path = _strip_code_ticks(cells[3])
                raw_status = cells[4].strip() if len(cells) >= 5 else "暫時採用"
                status = _infer_status(raw_status, default_provisional=True)
                if asset_id and asset_id not in seen_asset_ids:
                    seen_asset_ids.add(asset_id)
                    records.append(
                        ProvisionalAssetRecord(
                            asset_id=asset_id,
                            category=current_section,
                            display_name=display_name,
                            path=asset_path,
                            source_ref=source_ref,
                            status=status,
                            blocking=(status == "provisional"),
                            raw_status=raw_status,
                            doc_line=lineno,
                            catalog_matched=None,
                            catalog_ref=None,
                            exit_criteria="定稿角色模型與動畫通過 docs/design/art-asset-pipeline.md 驗收並取代 CharacterModelTable 條目",
                        )
                    )
            continue

        table_headers = None

        # 2. Creature section parsing
        if current_section == "creature_models":
            tmpl_match = CREATURE_TEMPLATE_RE.search(line)
            if tmpl_match:
                line_id = tmpl_match.group(2)
                model_line_id = tmpl_match.group(3)
                start_idx = int(tmpl_match.group(4))
                end_idx = int(tmpl_match.group(5))
                status = _infer_status(line, default_provisional=True)
                for form_idx in range(start_idx, end_idx + 1):
                    stage = dict(STAGE_BY_FORM_INDEX).get(form_idx, f"form{form_idx}")
                    expanded_path = (
                        f"Assets/_Project/Art/Creatures/{line_id}/{stage}/Model/"
                        f"ch_{model_line_id}_model_form{form_idx}.glb"
                    )
                    asset_id = f"{line_id}:form{form_idx}:{stage}"
                    cat_rec = creatures_by_line_stage.get((line_id, stage))
                    matched = (cat_rec is not None) if catalog_available else None
                    if catalog_available and cat_rec is None:
                        anomalies.append(
                            CatalogAnomaly(
                                code="CREATURE_CATALOG_MISSING",
                                severity="error",
                                category="creature_models",
                                asset_id=asset_id,
                                message=(
                                    f"Provisional creature line '{line_id}' stage '{stage}' "
                                    f"not found in Data/_catalog/creatures/."
                                ),
                            )
                        )
                    display = (
                        f"{cat_rec.get('name_zh') or cat_rec.get('id')} ({stage})"
                        if cat_rec
                        else f"{line_id} ({stage})"
                    )
                    if asset_id not in seen_asset_ids:
                        seen_asset_ids.add(asset_id)
                        records.append(
                            ProvisionalAssetRecord(
                                asset_id=asset_id,
                                category="creature_models",
                                display_name=display,
                                path=expanded_path,
                                source_ref=f"cosmos_chimera_forge/creatures/{line_id}",
                                status=status,
                                blocking=(status == "provisional"),
                                raw_status=(
                                    "已定稿/已退場"
                                    if status == "retired"
                                    else "暫時採用（已接入 CreatureModelTable）"
                                ),
                                doc_line=lineno,
                                catalog_matched=matched,
                                catalog_ref=cat_rec,
                                exit_criteria="正式定稿 GLB 通過 7 維度品質閘門與 PlayableGraph 動畫驗收並更新 CreatureModelTable",
                            )
                        )
                continue

            single_glb = CREATURE_SINGLE_GLB_RE.search(line)
            if single_glb:
                full_path, line_id, stage, filename = single_glb.groups()
                status = _infer_status(line, default_provisional=True)
                asset_id = f"{line_id}:{stage}:{filename}"
                cat_rec = creatures_by_line_stage.get((line_id, stage))
                matched = (cat_rec is not None) if catalog_available else None
                if catalog_available and cat_rec is None:
                    anomalies.append(
                        CatalogAnomaly(
                            code="CREATURE_CATALOG_MISSING",
                            severity="error",
                            category="creature_models",
                            asset_id=asset_id,
                            message=(
                                f"Provisional creature '{line_id}' stage '{stage}' "
                                f"not found in Data/_catalog/creatures/."
                            ),
                        )
                    )
                if asset_id not in seen_asset_ids:
                    seen_asset_ids.add(asset_id)
                    records.append(
                        ProvisionalAssetRecord(
                            asset_id=asset_id,
                            category="creature_models",
                            display_name=f"{line_id} ({stage})",
                            path=full_path,
                            source_ref=f"cosmos_chimera_forge/creatures/{line_id}",
                            status=status,
                            blocking=(status == "provisional"),
                            raw_status="已定稿/已退場" if status == "retired" else "暫時採用",
                            doc_line=lineno,
                            catalog_matched=matched,
                            catalog_ref=cat_rec,
                            exit_criteria="正式定稿 GLB 通過驗收並更新 CreatureModelTable",
                        )
                    )
                continue

            # Historical migration entry (e.g., 舊日線「鏡環天鷺」2D 概念立繪已搬移 / 歷史封存)
            mig_match = CREATURE_MIGRATED_RE.search(line)
            if mig_match and (
                "搬移" in line
                or "migrated" in line.lower()
                or "立繪" in line
                or "概念圖" in line
                or "歷史封存" in line
            ):
                line_id = mig_match.group(1)
                task_match = TASK_REF_RE.search(line)
                source_ref = task_match.group(1) if task_match else ""
                status = _infer_status(line, default_provisional=False)
                asset_id = f"{line_id}:concept_art"
                if asset_id not in seen_asset_ids:
                    seen_asset_ids.add(asset_id)
                    records.append(
                        ProvisionalAssetRecord(
                            asset_id=asset_id,
                            category="creature_concept_art",
                            display_name=f"{line_id} 2D 概念立繪（歷史搬移）",
                            path=f"Assets/_Project/Art/Creatures/{line_id}/",
                            source_ref=source_ref,
                            status=status,
                            blocking=(status == "provisional"),
                            raw_status="已搬移（已退場）" if status == "retired" else "暫時採用",
                            doc_line=lineno,
                            catalog_matched=(line_id in catalog_index.get("creature_lines", set()))
                            if catalog_available
                            else None,
                            catalog_ref={"line_id": line_id} if catalog_available else None,
                            exit_criteria="已完成舊日線搬移至獨立目錄",
                        )
                    )
                continue

        # 3. Move VFX section parsing
        if current_section == "move_vfx":
            tokens = BACKTICK_RE.findall(line)
            vfx_entries: list[tuple[str, str]] = []
            for tok in tokens:
                m_full = VFX_FULL_RE.fullmatch(tok.strip())
                if m_full:
                    vfx_entries.append((m_full.group(1), m_full.group(2)))
                    continue
                m_short = VFX_SHORT_RE.fullmatch(tok.strip())
                if m_short and not tok.startswith("Assets/"):
                    elem, move_id = m_short.group(1), m_short.group(2)
                    # Guard against non-VFX tokens like "Idle/Walk"
                    if "_" in move_id:
                        vfx_entries.append((elem, move_id))

            if vfx_entries:
                status = _infer_status(line, default_provisional=True)
                for elem, move_id in vfx_entries:
                    if move_id in seen_asset_ids:
                        continue
                    seen_asset_ids.add(move_id)
                    cat_rec = moves_by_id.get(move_id)
                    matched = (cat_rec is not None) if catalog_available else None
                    if catalog_available and cat_rec is None:
                        anomalies.append(
                            CatalogAnomaly(
                                code="MOVE_VFX_CATALOG_MISSING",
                                severity="error",
                                category="move_vfx",
                                asset_id=move_id,
                                message=(
                                    f"Provisional move VFX '{move_id}' (element '{elem}') "
                                    f"not found in Data/_catalog/moves/."
                                ),
                            )
                        )
                    elif catalog_available and cat_rec is not None:
                        cat_elem = str(cat_rec.get("element", "")).lower()
                        if cat_elem and cat_elem != elem.lower():
                            anomalies.append(
                                CatalogAnomaly(
                                    code="MOVE_VFX_ELEMENT_MISMATCH",
                                    severity="warning",
                                    category="move_vfx",
                                    asset_id=move_id,
                                    message=(
                                        f"VFX path element '{elem}' disagrees with catalog "
                                        f"element '{cat_elem}' for move '{move_id}'."
                                    ),
                                )
                            )
                    records.append(
                        ProvisionalAssetRecord(
                            asset_id=move_id,
                            category="move_vfx",
                            display_name=f"{move_id} ({elem} VFX)",
                            path=f"Assets/_Project/Art/VFX/{elem}/{move_id}/",
                            source_ref=f"cosmos_chimera_forge/moves/{move_id}",
                            status=status,
                            blocking=(status == "provisional"),
                            raw_status=(
                                "已定稿/已退場"
                                if status == "retired"
                                else "暫時採用（已接入 MoveVfxTable）"
                            ),
                            doc_line=lineno,
                            catalog_matched=matched,
                            catalog_ref=cat_rec,
                            exit_criteria="正式定稿招式 VFX 通過 CombatFeedback 與 Plus Move 縮放驗收並取代 MoveVfxTable 條目",
                        )
                    )

    return records, anomalies


def audit_provisional_assets(
    doc_path: Path,
    catalog_dir: Path | None = None,
    retired_ids_path: Path | None = None,
) -> dict[str, Any]:
    """Run full provisional asset retirement audit and return structured JSON report."""
    catalog_index = load_catalog_index(catalog_dir)
    retired_ids = load_retired_ids(retired_ids_path)
    records, anomalies = parse_provisional_assets_doc(doc_path, catalog_index)

    # Check if any tracked asset references a retired ID
    for rec in records:
        candidate_ids = {rec.asset_id, rec.asset_id.split(":", 1)[0]}
        if rec.catalog_ref and isinstance(rec.catalog_ref.get("id"), str):
            candidate_ids.add(rec.catalog_ref["id"])
        for cid in sorted(candidate_ids):
            if cid in retired_ids:
                anomalies.append(
                    CatalogAnomaly(
                        code="RETIRED_ID_REFERENCED",
                        severity="error",
                        category=rec.category,
                        asset_id=rec.asset_id,
                        message=(
                            f"Tracked provisional asset '{rec.asset_id}' references "
                            f"retired ID '{cid}' from Data/retired-ids.txt."
                        ),
                    )
                )

    total_tracked = len(records)
    provisional_records = [r for r in records if r.blocking]
    retired_records = [r for r in records if not r.blocking]

    provisional_remaining = len(provisional_records)
    retired_count = len(retired_records)
    retirement_progress_pct = (
        100.0 if total_tracked == 0 else round((retired_count / total_tracked) * 100.0, 2)
    )

    error_anomalies = [a for a in anomalies if a.severity == "error"]
    release_gate_ready = (provisional_remaining == 0) and (len(error_anomalies) == 0)

    # Per-category breakdown
    cat_totals: Counter[str] = Counter()
    cat_prov: Counter[str] = Counter()
    cat_ret: Counter[str] = Counter()
    for r in records:
        cat_totals[r.category] += 1
        if r.blocking:
            cat_prov[r.category] += 1
        else:
            cat_ret[r.category] += 1

    by_category: dict[str, dict[str, Any]] = {}
    for cat in sorted(cat_totals.keys()):
        tot = cat_totals[cat]
        prov = cat_prov[cat]
        ret = cat_ret[cat]
        by_category[cat] = {
            "total": tot,
            "provisional": prov,
            "retired": ret,
            "retirement_progress_pct": 100.0 if tot == 0 else round((ret / tot) * 100.0, 2),
        }

    # Build blocker list
    blockers: list[dict[str, Any]] = []
    for idx, r in enumerate(provisional_records, start=1):
        blockers.append(
            {
                "blocker_id": f"PROV-{idx:03d}",
                "category": r.category,
                "asset_id": r.asset_id,
                "display_name": r.display_name,
                "path": r.path,
                "source_ref": r.source_ref,
                "status": r.status,
                "raw_status": r.raw_status,
                "doc_line": r.doc_line,
                "catalog_matched": r.catalog_matched,
                "exit_criteria": r.exit_criteria,
            }
        )

    provisional_creature_lines = sorted(
        {
            r.asset_id.split(":", 1)[0]
            for r in provisional_records
            if r.category == "creature_models"
        }
    )

    report: dict[str, Any] = {
        "schema_version": SCHEMA_VERSION,
        "tool": TOOL_NAME,
        "generated_at_utc": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
        "inputs": {
            "doc_path": str(doc_path),
            "catalog_dir": str(catalog_dir) if catalog_dir is not None else None,
            "retired_ids_path": str(retired_ids_path) if retired_ids_path is not None else None,
        },
        "summary": {
            "total_tracked": total_tracked,
            "provisional_remaining": provisional_remaining,
            "blocking_count": provisional_remaining,
            "retired_count": retired_count,
            "retirement_progress_pct": retirement_progress_pct,
            "catalog_anomalies": len(anomalies),
            "catalog_error_anomalies": len(error_anomalies),
            "release_gate_ready": release_gate_ready,
            "strict_exit_code": 0 if release_gate_ready else 1,
            "by_category": by_category,
        },
        "catalog_coverage": {
            "catalog_available": catalog_index["catalog_available"],
            "total_creature_lines": len(catalog_index["creature_lines"]),
            "total_creature_forms": len(catalog_index["creatures_by_id"]),
            "provisional_creature_lines": provisional_creature_lines,
            "provisional_creature_line_count": len(provisional_creature_lines),
            "provisional_creature_glb_count": cat_prov.get("creature_models", 0),
            "total_moves": len(catalog_index["moves_by_id"]),
            "provisional_move_vfx_count": cat_prov.get("move_vfx", 0),
            "retired_ids_loaded": len(retired_ids),
            "character_links_summary": catalog_index["character_links_summary"],
        },
        "blockers": blockers,
        "anomalies": [asdict(a) for a in anomalies],
        "assets": [asdict(r) for r in records],
    }
    return report


def render_markdown_summary(report: dict[str, Any]) -> str:
    """Render a concise Markdown progress & release-blocker summary."""
    s = report["summary"]
    cov = report["catalog_coverage"]
    gate_badge = "PASS (Ready for Release)" if s["release_gate_ready"] else "BLOCKED (Provisional Assets Remaining)"

    lines: list[str] = [
        "# Provisional Assets Retirement Audit Report",
        "",
        f"- **Release Gate (`--strict`)**: `{gate_badge}`",
        f"- **Tracked Assets**: {s['total_tracked']} (Provisional Remaining: **{s['provisional_remaining']}**, Retired: **{s['retired_count']}**)",
        f"- **Retirement Progress**: `{s['retirement_progress_pct']:.2f}%`",
        f"- **Catalog Anomalies**: {s['catalog_anomalies']} (Errors: {s['catalog_error_anomalies']})",
        f"- **Catalog Coverage**: {cov['provisional_creature_line_count']}/{cov['total_creature_lines']} creature lines ({cov['provisional_creature_glb_count']}/{cov['total_creature_forms']} forms), {cov['provisional_move_vfx_count']}/{cov['total_moves']} move VFX",
        "",
        "## Category Breakdown",
        "",
        "| Category | Total | Provisional (Blocking) | Retired | Progress |",
        "|---|---:|---:|---:|---:|",
    ]
    for cat, stats in s["by_category"].items():
        lines.append(
            f"| `{cat}` | {stats['total']} | {stats['provisional']} | {stats['retired']} | {stats['retirement_progress_pct']:.2f}% |"
        )

    lines.extend(["", "## Release Blockers", ""])
    if not report["blockers"]:
        lines.append("No provisional asset blockers remain. Ready for release.")
    else:
        lines.append("| Blocker ID | Category | Asset ID | Path | Catalog Match |")
        lines.append("|---|---|---|---|---|")
        for b in report["blockers"]:
            cm = "N/A" if b["catalog_matched"] is None else ("Yes" if b["catalog_matched"] else "MISSING")
            lines.append(
                f"| `{b['blocker_id']}` | `{b['category']}` | `{b['asset_id']}` | `{b['path']}` | {cm} |"
            )

    if report["anomalies"]:
        lines.extend(["", "## Catalog Anomalies", ""])
        for a in report["anomalies"]:
            lines.append(f"- **[{a['severity'].upper()}] `{a['code']}`** (`{a['asset_id']}`): {a['message']}")

    lines.append("")
    return "\n".join(lines)


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(
        description="Audit docs/provisional-assets.md and Data/_catalog/ for provisional asset retirement progress and release blockers."
    )
    parser.add_argument(
        "--doc",
        type=Path,
        default=REPO_ROOT / "docs" / "provisional-assets.md",
        help="Path to docs/provisional-assets.md.",
    )
    parser.add_argument(
        "--catalog",
        type=Path,
        default=REPO_ROOT / "Data" / "_catalog",
        help="Path to Data/_catalog directory.",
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
        help="Optional output path for Markdown retirement summary.",
    )
    parser.add_argument(
        "--strict",
        action="store_true",
        help="Release gate mode: exit with code 1 if any provisional assets remain or catalog errors exist.",
    )
    args = parser.parse_args(argv)

    if not args.doc.exists():
        print(f"error: provisional assets doc not found: {args.doc}", file=sys.stderr)
        return 2

    catalog_dir = args.catalog if args.catalog.exists() else None
    retired_ids_path = args.retired_ids if args.retired_ids.exists() else None

    report = audit_provisional_assets(
        doc_path=args.doc,
        catalog_dir=catalog_dir,
        retired_ids_path=retired_ids_path,
    )
    json_text = json.dumps(report, ensure_ascii=False, indent=2) + "\n"

    if args.json_out is not None:
        args.json_out.parent.mkdir(parents=True, exist_ok=True)
        args.json_out.write_text(json_text, encoding="utf-8")
    else:
        sys.stdout.write(json_text)

    if args.md_out is not None:
        args.md_out.parent.mkdir(parents=True, exist_ok=True)
        args.md_out.write_text(render_markdown_summary(report), encoding="utf-8")

    if args.strict and not report["summary"]["release_gate_ready"]:
        return 1
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
