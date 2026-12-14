#!/usr/bin/env python3
"""Trilingual (zh-TW / en / ja) 100% coverage, CJK glyph coverage, and Steam Deck 800p
UI truncation budget auditor for Cosmos Chimera (P4-08 / SM-21).

Scans:
  - Data/l10n/ (all {domain}.{zh-TW,en,ja}.json triples, including SM-13 traits/eggs
    and SM-16 achievements)
  - Assets/_Project/Data/Copy/ (strings.json, SM-15 credits.json, and all trilingual
    copy tables)
  - tools/steam/store_copy.json (SM-15 Steam store trilingual copy)

Pure Python 3 standard library only (zero external dependencies).

Usage:
    python3 tools/audit_cjk_glyphs_and_truncation.py \
        --strict \
        --json-out cjk_truncation_audit_report.json
"""
from __future__ import annotations

import argparse
import json
import re
import sys
import unicodedata
from collections import Counter, defaultdict
from dataclasses import asdict, dataclass
from datetime import datetime, timezone
from pathlib import Path
from typing import Any

REPO_ROOT = Path(__file__).resolve().parents[1]
SCHEMA_VERSION = "1.0.0"
TASK_ID = "SM-21"
SPEC_REF = "P4-08"

LOCALES: tuple[str, ...] = ("zh-TW", "en", "ja")
LOCALE_ALIASES: dict[str, tuple[str, ...]] = {
    "zh-TW": ("zh-TW", "zh", "zh_TW", "zh-Hant", "zh_Hant"),
    "en": ("en", "en-US", "en_US"),
    "ja": ("ja", "ja-JP", "ja_JP"),
}
ALL_LOCALE_KEYS: frozenset[str] = frozenset(
    alias for aliases in LOCALE_ALIASES.values() for alias in aliases
)

# Fields that may legitimately be empty across all three locales simultaneously
# (e.g. non-hidden achievements leave hidden_hint == "").
OPTIONAL_EMPTY_FIELDS: frozenset[str] = frozenset({"hidden_hint"})

# Intentional in-game strings that match generic placeholder heuristics but are verified
# legitimate gameplay copy (still surfaced transparently in report metadata).
INTENTIONAL_PLACEHOLDER_ALLOWLIST: dict[tuple[str, str], str] = {
    ("ui.hud.bearing_unavailable", "zh-TW"): "Gameplay text '方向未定' (bearing unavailable)",
    ("ui.skills.recipe_unknown", "en"): "Gameplay text '???' (undiscovered cooking recipe)",
}

PLACEHOLDER_PATTERNS: tuple[re.Pattern[str], ...] = (
    re.compile(r"\b(TODO|TBD|FIXME|WIP|XXX|PLACEHOLDER)\b", re.IGNORECASE),
    re.compile(r"(待補|待定|未定|暫定|佔位|未翻訳|仮テキスト)"),
    re.compile(r"\?{3,}"),
    re.compile(r"Lorem\s+ipsum", re.IGNORECASE),
)

FORMAT_VAR_RE = re.compile(r"\{[a-zA-Z0-9_]+\}")
RICH_TEXT_TAG_RE = re.compile(r"</?(?:color|b|i|size|align|sprite|link|u|s|mark|noparse)[^>]*>", re.IGNORECASE)

# Steam Deck 800p (1280x800, UI Toolkit 1280x720 ScaleWithScreenSize; docs/design/ui.md)
# Budgets are measured in halfwidth display units per line (1.0 = ASCII/narrow, 2.0 = CJK/fullwidth, 1.5 = ambiguous).
UI_SLOT_SPECS: dict[str, dict[str, Any]] = {
    "button": {
        "max_halfwidth": 24.0,
        "font_px": "13-14px",
        "ui_md_ref": "docs/design/ui.md §2-§3 (底緣情境按鍵膠囊 .key-pill / 右上系統捷徑 / 書籤分頁 / 5招式盤 / 選項鈕)",
        "description": "Compact buttons, key pills, tabs, sort/filter toggles, and battle move labels.",
    },
    "title": {
        "max_halfwidth": 36.0,
        "font_px": "16px",
        "ui_md_ref": "docs/design/ui.md §2-§3 (頂中 BOSS/教學標題 / 世界空間名牌 / 和紙說話者名牌 / 頁面與成就標題)",
        "description": "Panel headers, modal titles, creature/character/achievement/trait/egg/quest names.",
    },
    "hud": {
        "max_halfwidth": 64.0,
        "font_px": "13-14px",
        "ui_md_ref": "docs/design/ui.md §1-§2 (左上精簡任務卡 2行 / 狀態異常列 / 卷軸 Toast / 教學橫幅 / HUD 狀態提示)",
        "description": "Single-line HUD status bars, compact quest cards, toasts, and interaction prompts.",
    },
    "handbook": {
        "max_halfwidth": 160.0,
        "font_px": "16px",
        "ui_md_ref": "docs/design/ui.md §1,§3 (和紙書卷冒險手冊 AdventureHandbook / 宙獸盒子 / 圖鑑說明 / 和紙對話框)",
        "description": "Multi-line handbook descriptions, codex lore, move/trait/achievement details, and dialogues.",
    },
    "store": {
        "max_halfwidth": 120.0,
        "short_desc_max_chars": 300,
        "long_desc_max_chars": 8000,
        "font_px": "Steam Store UI",
        "ui_md_ref": "tools/steam/store_copy.json (Steam Store short/long description & feature highlights)",
        "description": "Steam store page localized copy (short/long description, feature highlights, metadata).",
    },
}


@dataclass(frozen=True)
class TrilingualRecord:
    source_file: str
    domain: str
    key: str
    field: str
    slot: str
    values: dict[str, str | None]


@dataclass(frozen=True)
class AlignmentIssue:
    code: str
    severity: str  # "error" | "warning"
    source_file: str
    key: str
    locale: str
    message: str
    sample_value: str = ""


@dataclass(frozen=True)
class GlyphAlert:
    char: str
    codepoint: str
    unicode_name: str
    category: str
    severity: str  # "error" | "warning"
    locales: list[str]
    occurrences: int
    sample_keys: list[str]
    reason: str


@dataclass(frozen=True)
class TruncationAlert:
    source_file: str
    key: str
    locale: str
    slot: str
    max_line_width: float
    budget_width: float
    overflow_units: float
    line_count: int
    text: str
    overflowing_line: str
    suggested_abbreviation: str
    suggested_width: float


def visual_width(text: str) -> float:
    """Calculate display visual width in halfwidth units (CJK/Fullwidth=2.0, Ambiguous=1.5, Narrow=1.0).

    Strips Unity UI Toolkit / TMP rich-text tags before measurement.
    """
    cleaned = RICH_TEXT_TAG_RE.sub("", text)
    width = 0.0
    for ch in cleaned:
        if ch in ("\n", "\r"):
            continue
        if ch == "\t":
            width += 4.0
            continue
        eaw = unicodedata.east_asian_width(ch)
        if eaw in ("F", "W"):
            width += 2.0
        elif eaw == "A":
            width += 1.5
        else:
            width += 1.0
    return round(width, 2)


def max_line_visual_width(text: str) -> tuple[float, str, int]:
    """Return (max_single_line_width, widest_line, line_count)."""
    lines = text.splitlines() or [""]
    widest_line = ""
    max_w = 0.0
    for line in lines:
        w = visual_width(line)
        if w > max_w:
            max_w = w
            widest_line = line
    return max_w, widest_line, len(lines)


def classify_unicode_block(ch: str) -> str:
    """Classify a single Unicode character into a font-coverage block."""
    cp = ord(ch)
    cat = unicodedata.category(ch)
    if ch in ("\n", "\r", "\t"):
        return "Whitespace_Control"
    if cat in ("Cc", "Cf", "Cs", "Cn") or cp == 0xFFFD:
        return "Control_Or_Unassigned"
    if (0xE000 <= cp <= 0xF8FF) or (0xF0000 <= cp <= 0xFFFFD) or (0x100000 <= cp <= 0x10FFFD):
        return "Private_Use_Area"
    if 0x20000 <= cp <= 0x323AF:
        return "CJK_Extension_B_Plus"
    if 0x3400 <= cp <= 0x4DBF:
        return "CJK_Extension_A"
    if 0xF900 <= cp <= 0xFAFF:
        return "CJK_Compatibility_Ideographs"
    if 0x4E00 <= cp <= 0x9FFF:
        return "CJK_Unified_Ideographs_BMP"
    if 0x3040 <= cp <= 0x309F:
        return "Hiragana"
    if (0x30A0 <= cp <= 0x30FF) or (0x31F0 <= cp <= 0x31FF) or (0xFF65 <= cp <= 0xFF9F):
        return "Katakana"
    if (0x3000 <= cp <= 0x303F) or (0xFF00 <= cp <= 0xFFEF) or (0xFE30 <= cp <= 0xFE4F):
        return "CJK_Symbols_And_Punctuation"
    if 0x0020 <= cp <= 0x007E:
        return "ASCII_Printable"
    if (0x1F000 <= cp <= 0x1FAFF) or (0x2600 <= cp <= 0x27BF):
        return "Emoji_Or_Pictographs"
    if cp <= 0x2BFF:
        return "Latin_Extended_And_Symbols"
    return "Other"


def detect_placeholder(text: str) -> str | None:
    """Return matched placeholder token if text contains TODO/TBD/待補/???/etc., else None."""
    for pat in PLACEHOLDER_PATTERNS:
        m = pat.search(text)
        if m:
            return m.group(0)
    return None


def classify_ui_slot(source_file: str, domain: str, key: str, field: str) -> str:
    """Map a localization key/file to its docs/design/ui.md UI slot."""
    norm_src = source_file.replace("\\", "/")
    k_lower = key.lower()
    f_lower = field.lower()

    if "store_copy.json" in norm_src:
        return "store"

    # Data/l10n domains
    if norm_src.startswith("Data/l10n/"):
        if domain == "moves" and f_lower == "name":
            return "button"  # 5-move combat bar label
        if f_lower in ("name", "title", "quest_name"):
            return "title"
        return "handbook"

    # Copy/ files
    if norm_src.endswith("names.json") or norm_src.endswith("boss-epithets.json"):
        return "title"
    if norm_src.endswith("affixes.json") or norm_src.endswith("region-themes.json"):
        return "title" if f_lower == "name" else "handbook"
    if norm_src.endswith("quest-templates.json"):
        if ".title" in k_lower:
            return "title"
        if ".steps" in k_lower:
            return "hud"
        return "handbook"
    if norm_src.endswith("npc_dialogue_corpus_trilingual.json"):
        return "handbook"
    if norm_src.endswith("credits.json"):
        if "title" in k_lower and "subtitle" not in k_lower:
            return "title"
        return "handbook"

    # strings.json classification
    if norm_src.endswith("strings.json"):
        parts = k_lower.split(".")
        tail = parts[-1] if parts else ""
        # Descriptions, long hints, help text, narrative -> handbook
        if any(
            tok in k_lower
            for tok in (
                ".desc",
                "_desc",
                ".hint",
                "_hint",
                ".help",
                "_help",
                ".intro",
                ".summary",
                "_summary",
                ".footer",
                ".detail",
                "_detail",
                ".subtitle",
                ".body",
                ".message",
                ".notice",
                ".warning",
                ".confirm_body",
                ".abandon_run",
                ".save_failed",
                ".stock_full",
                ".run_stock",
                "utility.desc.",
                "story.",
                "npc.bh.",
                "creature.line.",
            )
        ):
            return "handbook"

        # Buttons / tabs / toggles / action labels
        if (
            tail in ("confirm", "cancel", "close", "back", "quit", "start", "start_run", "team", "all", "owned_only", "apply", "reset", "retry", "ok", "yes", "no", "edit", "delete", "rename", "move", "sort", "filter", "search")
            or any(seg in parts for seg in ("btn", "button", "tab", "toggle", "action"))
            or k_lower.startswith(("ui.codex.", "dish.method.", "process.kind.", "habit."))
        ):
            return "button"

        # Titles / headers / names
        if tail in ("title", "header", "name", "label", "heading") or k_lower.startswith(
            ("trial.master.", "dish.theme.", "dish.family.", "ingredient.category.", "ui.constellation.")
        ):
            return "title"

        # HUD / compact status / prompts
        if k_lower.startswith(
            (
                "ui.hud.",
                "ui.interact.",
                "ui.weather.",
                "ui.field.",
                "ui.net.",
                "ui.portal.",
                "ui.star_select.",
                "ui.results.",
                "ui.lobby.",
                "gather.reason.",
                "system.combat.",
            )
        ):
            return "hud"

        # Default for handbook/box/homestead/trainer/quests/skills/partner/niche/arch/bq/object
        return "handbook"

    return "handbook"


def suggest_abbreviation(text: str, budget_width: float, locale: str) -> str:
    """Produce a concrete, locale-aware abbreviation suggestion that fits within budget_width."""
    # Work on the widest line if multiline
    lines = text.splitlines() or [text]
    widest_idx = 0
    widest_w = -1.0
    for idx, line in enumerate(lines):
        w = visual_width(line)
        if w > widest_w:
            widest_w = w
            widest_idx = idx
    candidate = lines[widest_idx].strip()

    if visual_width(candidate) <= budget_width:
        return candidate

    # Step 1: Strip parenthetical annotations / ruby readings if present
    stripped = re.sub(r"\s*[（(][^）)]{1,24}[）)]", "", candidate).strip()
    if stripped and visual_width(stripped) <= budget_width:
        return stripped
    if stripped and visual_width(stripped) < visual_width(candidate):
        candidate = stripped

    # Step 2: Locale-specific concise phrasing replacements
    if locale == "en":
        replacements = [
            (" and ", " & "),
            ("Configuration", "Config"),
            ("Character", "Char."),
            ("Available", "Avail."),
            ("Information", "Info"),
            ("Recommended", "Rec."),
            ("Requirements", "Reqs"),
            ("Description", "Desc."),
            ("Production", "Prod."),
            ("Development", "Dev."),
            ("Engineering", "Eng."),
            ("Adolescent", "Adol."),
            ("Cosmimera", "Chimera"),
            ("Press ", ""),
            ("Select ", "Pick "),
            ("Choose ", "Pick "),
            ("please ", ""),
            ("Please ", ""),
        ]
    elif locale == "zh-TW":
        replacements = [
            ("請選擇", "選擇"),
            ("目前尚未", "尚未"),
            ("無法進行", "無法"),
            ("已達到上限", "已達上限"),
            ("（切換）", ""),
            ("，請稍後再試", "，稍後再試"),
            ("將會", "將"),
            ("進行", ""),
        ]
    else:  # ja
        replacements = [
            ("してください", "下さい"),
            ("（切替）", ""),
            ("することができます", "できます"),
            ("もう一度お試しください", "再試行してください"),
            ("しばらくしてから", "時間をおいて"),
            ("・サードパーティ", "・外部"),
        ]

    for old, new in replacements:
        if old in candidate:
            candidate = candidate.replace(old, new).strip()
            candidate = re.sub(r"\s{2,}", " ", candidate)
            if visual_width(candidate) <= budget_width:
                return candidate

    # Step 3: Clean boundary truncation with ellipsis '…' (width 1.5)
    ellipsis = "…"
    ellipsis_w = visual_width(ellipsis)
    target = max(4.0, budget_width - ellipsis_w)

    # Keep format variables intact if possible by not slicing mid-{var}
    acc = []
    w = 0.0
    i = 0
    n = len(candidate)
    while i < n:
        if candidate[i] == "{":
            end = candidate.find("}", i)
            if end != -1:
                token = candidate[i : end + 1]
                tw = visual_width(token)
                if w + tw <= target:
                    acc.append(token)
                    w += tw
                    i = end + 1
                    continue
                else:
                    break
        ch = candidate[i]
        cw = visual_width(ch)
        if w + cw > target:
            break
        acc.append(ch)
        w += cw
        i += 1

    trimmed = "".join(acc).rstrip(" ,.;:、。・｜|／/-—–")
    if locale == "en" and " " in trimmed and i < n and candidate[i] != " ":
        # Snap back to last word boundary if it retains >= 60% of the string
        last_sp = trimmed.rfind(" ")
        if last_sp >= int(len(trimmed) * 0.6):
            trimmed = trimmed[:last_sp].rstrip(" ,.;:-—–")

    return f"{trimmed}{ellipsis}" if trimmed else ellipsis


def _is_locale_dict(obj: Any) -> bool:
    """Return True if obj looks like a localized mapping (contains locale keys mapping to str/list[str])."""
    if not isinstance(obj, dict) or not obj:
        return False
    keys = set(obj.keys())
    matched_locales = set()
    for loc, aliases in LOCALE_ALIASES.items():
        if any(a in keys for a in aliases):
            matched_locales.add(loc)
    if not matched_locales:
        return False
    # All non-id keys must be locale aliases, or at least 2 canonical locales are present
    non_id_keys = keys - {"id", "key", "type"}
    if not (non_id_keys <= ALL_LOCALE_KEYS or len(matched_locales) >= 2):
        return False
    for loc, aliases in LOCALE_ALIASES.items():
        for a in aliases:
            if a in obj:
                v = obj[a]
                if not (isinstance(v, str) or (isinstance(v, list) and all(isinstance(x, str) for x in v))):
                    return False
    return True


def _resolve_locale_value(mapping: dict[str, Any], locale: str) -> Any:
    for alias in LOCALE_ALIASES[locale]:
        if alias in mapping:
            return mapping[alias]
    return None


def _extract_recursive_trilingual(
    obj: Any,
    source_file: str,
    domain: str,
    path: str = "",
) -> list[TrilingualRecord]:
    records: list[TrilingualRecord] = []
    if _is_locale_dict(obj):
        resolved = {loc: _resolve_locale_value(obj, loc) for loc in LOCALES}
        if any(isinstance(v, list) for v in resolved.values() if v is not None):
            max_len = max((len(v) for v in resolved.values() if isinstance(v, list)), default=0)
            for idx in range(max_len):
                vals: dict[str, str | None] = {}
                for loc in LOCALES:
                    lv = resolved[loc]
                    if isinstance(lv, list) and idx < len(lv):
                        vals[loc] = lv[idx]
                    else:
                        vals[loc] = None
                rec_key = f"{path}[{idx}]"
                field = path.split(".")[-1] if path else ""
                slot = classify_ui_slot(source_file, domain, rec_key, field)
                records.append(TrilingualRecord(source_file, domain, rec_key, field, slot, vals))
        else:
            vals = {loc: (resolved[loc] if isinstance(resolved[loc], str) else None) for loc in LOCALES}
            field = path.split(".")[-1] if path else ""
            slot = classify_ui_slot(source_file, domain, path, field)
            records.append(TrilingualRecord(source_file, domain, path, field, slot, vals))
        return records

    if isinstance(obj, dict):
        for k, v in obj.items():
            sub_path = f"{path}.{k}" if path else str(k)
            records.extend(_extract_recursive_trilingual(v, source_file, domain, sub_path))
    elif isinstance(obj, list):
        for idx, item in enumerate(obj):
            sub_id = None
            if isinstance(item, dict):
                sub_id = item.get("id") or item.get("key") or item.get("planet_type") or item.get("type")
            tag = str(sub_id) if sub_id else str(idx)
            sub_path = f"{path}[{tag}]"
            records.extend(_extract_recursive_trilingual(item, source_file, domain, sub_path))
    return records


def load_l10n_dir_records(
    l10n_dir: Path,
    repo_root: Path,
    issues: list[AlignmentIssue],
) -> tuple[list[TrilingualRecord], list[str]]:
    """Load all {domain}.{locale}.json triples from Data/l10n/."""
    records: list[TrilingualRecord] = []
    scanned_files: list[str] = []
    if not l10n_dir.exists():
        issues.append(
            AlignmentIssue(
                code="MISSING_DIRECTORY",
                severity="error",
                source_file=str(l10n_dir),
                key="",
                locale="all",
                message=f"l10n directory not found: {l10n_dir}",
            )
        )
        return records, scanned_files

    domain_files: dict[str, dict[str, Path]] = defaultdict(dict)
    for p in sorted(l10n_dir.glob("*.json")):
        parts = p.name.split(".")
        if len(parts) < 3:
            continue
        dom = parts[0]
        loc = ".".join(parts[1:-1])
        if loc in LOCALES:
            domain_files[dom][loc] = p

    for dom in sorted(domain_files):
        loc_map = domain_files[dom]
        loaded: dict[str, dict[str, Any]] = {}
        rel_dom = f"Data/l10n/{dom}.*.json"
        for loc in LOCALES:
            if loc not in loc_map:
                issues.append(
                    AlignmentIssue(
                        code="MISSING_LOCALE_FILE",
                        severity="error",
                        source_file=rel_dom,
                        key=dom,
                        locale=loc,
                        message=f"Missing locale file Data/l10n/{dom}.{loc}.json",
                    )
                )
                loaded[loc] = {}
            else:
                p = loc_map[loc]
                try:
                    rel_p = str(p.relative_to(repo_root))
                except ValueError:
                    rel_p = str(p)
                scanned_files.append(rel_p)
                loaded[loc] = json.loads(p.read_text(encoding="utf-8"))

        all_rec_ids = sorted(set().union(*(d.keys() for d in loaded.values())))
        for rec_id in all_rec_ids:
            rec_objs = {loc: loaded[loc].get(rec_id) for loc in LOCALES}
            if any(isinstance(v, dict) for v in rec_objs.values() if v is not None):
                all_fields = sorted(
                    set().union(*(v.keys() for v in rec_objs.values() if isinstance(v, dict)))
                )
                for field in all_fields:
                    vals: dict[str, str | None] = {}
                    for loc in LOCALES:
                        ro = rec_objs[loc]
                        if isinstance(ro, dict) and field in ro and isinstance(ro[field], str):
                            vals[loc] = ro[field]
                        else:
                            vals[loc] = None
                    full_key = f"{dom}.{rec_id}.{field}"
                    slot = classify_ui_slot(f"Data/l10n/{dom}.json", dom, full_key, field)
                    records.append(TrilingualRecord(rel_dom, dom, full_key, field, slot, vals))
            else:
                vals = {loc: (rec_objs[loc] if isinstance(rec_objs[loc], str) else None) for loc in LOCALES}
                full_key = f"{dom}.{rec_id}"
                slot = classify_ui_slot(f"Data/l10n/{dom}.json", dom, full_key, "")
                records.append(TrilingualRecord(rel_dom, dom, full_key, "", slot, vals))

    return records, scanned_files


def load_copy_and_store_records(
    copy_dir: Path,
    store_copy_path: Path | None,
    repo_root: Path,
    issues: list[AlignmentIssue],
) -> tuple[list[TrilingualRecord], list[str]]:
    """Load trilingual records from Assets/_Project/Data/Copy/ and tools/steam/store_copy.json."""
    records: list[TrilingualRecord] = []
    scanned_files: list[str] = []

    if copy_dir.exists():
        for p in sorted(copy_dir.glob("*.json")):
            try:
                rel_p = str(p.relative_to(repo_root))
            except ValueError:
                rel_p = str(p)
            data = json.loads(p.read_text(encoding="utf-8"))
            dom = p.stem
            extracted = _extract_recursive_trilingual(data, rel_p, dom)
            if extracted:
                scanned_files.append(rel_p)
                records.extend(extracted)
    else:
        issues.append(
            AlignmentIssue(
                code="MISSING_DIRECTORY",
                severity="error",
                source_file=str(copy_dir),
                key="",
                locale="all",
                message=f"Copy directory not found: {copy_dir}",
            )
        )

    if store_copy_path is not None and store_copy_path.exists():
        try:
            rel_p = str(store_copy_path.relative_to(repo_root))
        except ValueError:
            rel_p = str(store_copy_path)
        data = json.loads(store_copy_path.read_text(encoding="utf-8"))
        extracted = _extract_recursive_trilingual(data, rel_p, "store_copy")
        if extracted:
            scanned_files.append(rel_p)
            records.extend(extracted)

    return records, scanned_files


def run_audit(
    repo_root: Path,
    l10n_dir: Path | None = None,
    copy_dir: Path | None = None,
    store_copy_path: Path | None = None,
) -> dict[str, Any]:
    """Execute the full P4-08 / SM-21 audit and return the structured report dict."""
    l10n_path = l10n_dir or (repo_root / "Data" / "l10n")
    copy_path = copy_dir or (repo_root / "Assets" / "_Project" / "Data" / "Copy")
    store_path = store_copy_path if store_copy_path is not None else (repo_root / "tools" / "steam" / "store_copy.json")

    alignment_issues: list[AlignmentIssue] = []
    allowlisted_placeholders: list[dict[str, str]] = []

    l10n_records, l10n_files = load_l10n_dir_records(l10n_path, repo_root, alignment_issues)
    copy_records, copy_files = load_copy_and_store_records(copy_path, store_path, repo_root, alignment_issues)
    all_records = l10n_records + copy_records
    scanned_files = sorted(set(l10n_files + copy_files))

    # 1. Trilingual alignment, emptiness, format-var parity, and placeholder audit
    fully_aligned_keys = 0
    domain_key_counts: Counter[str] = Counter()
    slot_key_counts: Counter[str] = Counter()

    for rec in all_records:
        domain_key_counts[rec.domain] += 1
        slot_key_counts[rec.slot] += 1
        missing_locs = [loc for loc in LOCALES if rec.values.get(loc) is None]
        if missing_locs:
            for loc in missing_locs:
                alignment_issues.append(
                    AlignmentIssue(
                        code="MISSING_LOCALE",
                        severity="error",
                        source_file=rec.source_file,
                        key=rec.key,
                        locale=loc,
                        message=f"Missing locale '{loc}' for key '{rec.key}'",
                    )
                )
        else:
            # Check emptiness
            empties = [loc for loc in LOCALES if (rec.values[loc] or "").strip() == ""]
            if empties:
                if len(empties) == len(LOCALES) and rec.field in OPTIONAL_EMPTY_FIELDS:
                    fully_aligned_keys += 1
                else:
                    for loc in empties:
                        alignment_issues.append(
                            AlignmentIssue(
                                code="EMPTY_VALUE" if len(empties) == len(LOCALES) else "EMPTY_MISMATCH",
                                severity="error",
                                source_file=rec.source_file,
                                key=rec.key,
                                locale=loc,
                                message=f"Empty localization string in '{loc}' for key '{rec.key}'",
                            )
                        )
            else:
                fully_aligned_keys += 1

            # Check format variable parity across locales (only when non-empty)
            if not empties:
                var_sets = {loc: set(FORMAT_VAR_RE.findall(rec.values[loc] or "")) for loc in LOCALES}
                if not (var_sets["zh-TW"] == var_sets["en"] == var_sets["ja"]):
                    alignment_issues.append(
                        AlignmentIssue(
                            code="FORMAT_VAR_MISMATCH",
                            severity="error",
                            source_file=rec.source_file,
                            key=rec.key,
                            locale="all",
                            message=(
                                f"Format variable mismatch across locales for '{rec.key}': "
                                f"zh-TW={sorted(var_sets['zh-TW'])}, en={sorted(var_sets['en'])}, ja={sorted(var_sets['ja'])}"
                            ),
                        )
                    )

        # Placeholder scan
        for loc in LOCALES:
            txt = rec.values.get(loc)
            if not isinstance(txt, str) or not txt:
                continue
            hit = detect_placeholder(txt)
            if hit is not None:
                allow_reason = INTENTIONAL_PLACEHOLDER_ALLOWLIST.get((rec.key, loc))
                if allow_reason:
                    allowlisted_placeholders.append(
                        {
                            "source_file": rec.source_file,
                            "key": rec.key,
                            "locale": loc,
                            "token": hit,
                            "reason": allow_reason,
                            "sample_value": txt[:80],
                        }
                    )
                else:
                    alignment_issues.append(
                        AlignmentIssue(
                            code="PLACEHOLDER_TOKEN",
                            severity="error",
                            source_file=rec.source_file,
                            key=rec.key,
                            locale=loc,
                            message=f"Placeholder token '{hit}' detected in '{loc}' for key '{rec.key}'",
                            sample_value=txt[:80],
                        )
                    )

    # 2. Unique Unicode character set statistics & CJK glyph / rare char scan
    char_counts: Counter[str] = Counter()
    char_counts_by_locale: dict[str, Counter[str]] = {loc: Counter() for loc in LOCALES}
    char_locales: dict[str, set[str]] = defaultdict(set)
    char_sample_keys: dict[str, list[str]] = defaultdict(list)

    for rec in all_records:
        for loc in LOCALES:
            txt = rec.values.get(loc)
            if not isinstance(txt, str):
                continue
            for ch in txt:
                char_counts[ch] += 1
                char_counts_by_locale[loc][ch] += 1
                char_locales[ch].add(loc)
                if len(char_sample_keys[ch]) < 5 and rec.key not in char_sample_keys[ch]:
                    char_sample_keys[ch].append(rec.key)

    block_unique_counts: Counter[str] = Counter()
    glyph_alerts: list[GlyphAlert] = []

    zh_bmp_ideographs: set[str] = set()
    zh_cp950_covered: set[str] = set()
    ja_bmp_ideographs: set[str] = set()
    ja_cp932_covered: set[str] = set()

    for ch, occ in sorted(char_counts.items(), key=lambda kv: (-kv[1], ord(kv[0]))):
        block = classify_unicode_block(ch)
        block_unique_counts[block] += 1
        cp_str = f"U+{ord(ch):04X}"
        uname = unicodedata.name(ch, "<UNNAMED>")
        locs_sorted = sorted(char_locales[ch])

        if block in ("Control_Or_Unassigned", "Private_Use_Area", "CJK_Extension_B_Plus"):
            reason_map = {
                "Control_Or_Unassigned": "Undefined control, invisible format (Cf), surrogate, or unassigned character",
                "Private_Use_Area": "Private Use Area (PUA) codepoint will render as missing glyph across standard CJK fonts",
                "CJK_Extension_B_Plus": "Supplementary-plane CJK Extension B+ ideograph is absent from standard BMP TMP font atlases",
            }
            glyph_alerts.append(
                GlyphAlert(
                    char=ch,
                    codepoint=cp_str,
                    unicode_name=uname,
                    category=block,
                    severity="error",
                    locales=locs_sorted,
                    occurrences=occ,
                    sample_keys=char_sample_keys[ch],
                    reason=reason_map[block],
                )
            )
        elif block in ("CJK_Compatibility_Ideographs", "CJK_Extension_A", "Emoji_Or_Pictographs"):
            reason_map = {
                "CJK_Compatibility_Ideographs": "CJK Compatibility Ideograph; normalize to canonical BMP unified ideograph to avoid fallback issues",
                "CJK_Extension_A": "CJK Extension A ideograph; verify inclusion in subsetted TMP font atlas",
                "Emoji_Or_Pictographs": "Pictograph/Emoji symbol; verify TMP sprite or fallback glyph coverage",
            }
            glyph_alerts.append(
                GlyphAlert(
                    char=ch,
                    codepoint=cp_str,
                    unicode_name=uname,
                    category=block,
                    severity="warning",
                    locales=locs_sorted,
                    occurrences=occ,
                    sample_keys=char_sample_keys[ch],
                    reason=reason_map[block],
                )
            )
        elif block == "CJK_Unified_Ideographs_BMP":
            if "zh-TW" in char_locales[ch]:
                zh_bmp_ideographs.add(ch)
                try:
                    ch.encode("cp950")
                    zh_cp950_covered.add(ch)
                except UnicodeEncodeError:
                    glyph_alerts.append(
                        GlyphAlert(
                            char=ch,
                            codepoint=cp_str,
                            unicode_name=uname,
                            category="RARE_CJK_OUTSIDE_CP950_ZH_TW",
                            severity="warning",
                            locales=locs_sorted,
                            occurrences=char_counts_by_locale["zh-TW"][ch],
                            sample_keys=char_sample_keys[ch],
                            reason="BMP CJK ideograph outside Big5/CP950 common Traditional Chinese set; ensure Noto Sans CJK TC / dynamic TMP atlas includes glyph",
                        )
                    )
            if "ja" in char_locales[ch]:
                ja_bmp_ideographs.add(ch)
                try:
                    ch.encode("cp932")
                    ja_cp932_covered.add(ch)
                except UnicodeEncodeError:
                    glyph_alerts.append(
                        GlyphAlert(
                            char=ch,
                            codepoint=cp_str,
                            unicode_name=uname,
                            category="RARE_CJK_OUTSIDE_CP932_JA",
                            severity="warning",
                            locales=locs_sorted,
                            occurrences=char_counts_by_locale["ja"][ch],
                            sample_keys=char_sample_keys[ch],
                            reason="BMP CJK ideograph in ja locale outside JIS X 0208 (CP932); verify Noto Sans CJK JP fallback or replace Traditional variant",
                        )
                    )

    total_cjk_ideographs = (
        block_unique_counts["CJK_Unified_Ideographs_BMP"]
        + block_unique_counts["CJK_Extension_A"]
        + block_unique_counts["CJK_Compatibility_Ideographs"]
        + block_unique_counts["CJK_Extension_B_Plus"]
    )
    bmp_cjk_coverage_pct = (
        round(100.0 * block_unique_counts["CJK_Unified_Ideographs_BMP"] / total_cjk_ideographs, 2)
        if total_cjk_ideographs > 0
        else 100.0
    )

    # 3. Steam Deck 800p UI slot width budget & truncation check
    truncation_alerts: list[TruncationAlert] = []
    truncation_by_slot: Counter[str] = Counter()
    truncation_by_locale: Counter[str] = Counter()

    for rec in all_records:
        slot = rec.slot
        spec = UI_SLOT_SPECS[slot]
        for loc in LOCALES:
            txt = rec.values.get(loc)
            if not isinstance(txt, str) or not txt.strip():
                continue

            if slot == "store":
                if rec.key == "short_description" or rec.key.endswith(".notes"):
                    char_len = float(len(txt))
                    budget = float(spec["short_desc_max_chars"])
                    if char_len > budget:
                        sugg = suggest_abbreviation(txt, budget, loc)
                        truncation_alerts.append(
                            TruncationAlert(
                                source_file=rec.source_file,
                                key=rec.key,
                                locale=loc,
                                slot=slot,
                                max_line_width=char_len,
                                budget_width=budget,
                                overflow_units=round(char_len - budget, 2),
                                line_count=len(txt.splitlines()) or 1,
                                text=txt,
                                overflowing_line=txt,
                                suggested_abbreviation=sugg,
                                suggested_width=float(len(sugg)),
                            )
                        )
                        truncation_by_slot[slot] += 1
                        truncation_by_locale[loc] += 1
                    continue
                elif rec.key == "long_description":
                    char_len = float(len(txt))
                    budget = float(spec["long_desc_max_chars"])
                    if char_len > budget:
                        sugg = suggest_abbreviation(txt, budget, loc)
                        truncation_alerts.append(
                            TruncationAlert(
                                source_file=rec.source_file,
                                key=rec.key,
                                locale=loc,
                                slot=slot,
                                max_line_width=char_len,
                                budget_width=budget,
                                overflow_units=round(char_len - budget, 2),
                                line_count=len(txt.splitlines()) or 1,
                                text=txt[:200],
                                overflowing_line=txt[:200],
                                suggested_abbreviation=sugg,
                                suggested_width=float(len(sugg)),
                            )
                        )
                        truncation_by_slot[slot] += 1
                        truncation_by_locale[loc] += 1
                    continue

            budget = float(spec["max_halfwidth"])
            max_w, widest_line, line_count = max_line_visual_width(txt)
            if max_w > budget:
                sugg = suggest_abbreviation(widest_line, budget, loc)
                truncation_alerts.append(
                    TruncationAlert(
                        source_file=rec.source_file,
                        key=rec.key,
                        locale=loc,
                        slot=slot,
                        max_line_width=max_w,
                        budget_width=budget,
                        overflow_units=round(max_w - budget, 2),
                        line_count=line_count,
                        text=txt,
                        overflowing_line=widest_line,
                        suggested_abbreviation=sugg,
                        suggested_width=visual_width(sugg),
                    )
                )
                truncation_by_slot[slot] += 1
                truncation_by_locale[loc] += 1

    # Sort truncation alerts by highest overflow first
    truncation_alerts.sort(key=lambda a: (-a.overflow_units, a.slot, a.key, a.locale))

    alignment_error_count = sum(1 for i in alignment_issues if i.severity == "error")
    glyph_error_count = sum(1 for g in glyph_alerts if g.severity == "error")
    glyph_warning_count = sum(1 for g in glyph_alerts if g.severity == "warning")
    total_error_count = alignment_error_count + glyph_error_count

    total_keys = len(all_records)
    coverage_pct = round(100.0 * fully_aligned_keys / total_keys, 2) if total_keys > 0 else 100.0

    report: dict[str, Any] = {
        "schema_version": SCHEMA_VERSION,
        "task_id": TASK_ID,
        "spec_ref": SPEC_REF,
        "generated_at_utc": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
        "scanned_files_count": len(scanned_files),
        "scanned_files": scanned_files,
        "summary": {
            "status": "PASS" if total_error_count == 0 else "FAIL",
            "total_trilingual_keys": total_keys,
            "fully_aligned_keys": fully_aligned_keys,
            "trilingual_coverage_pct": coverage_pct,
            "total_localized_strings": total_keys * len(LOCALES),
            "alignment_errors": alignment_error_count,
            "placeholder_errors": sum(1 for i in alignment_issues if i.code == "PLACEHOLDER_TOKEN"),
            "allowlisted_placeholder_hits": len(allowlisted_placeholders),
            "unique_unicode_chars": len(char_counts),
            "unique_chars_by_locale": {loc: len(char_counts_by_locale[loc]) for loc in LOCALES},
            "total_char_occurrences": sum(char_counts.values()),
            "cjk_bmp_coverage_pct": bmp_cjk_coverage_pct,
            "zh_tw_cp950_coverage_pct": (
                round(100.0 * len(zh_cp950_covered) / len(zh_bmp_ideographs), 2)
                if zh_bmp_ideographs
                else 100.0
            ),
            "ja_cp932_coverage_pct": (
                round(100.0 * len(ja_cp932_covered) / len(ja_bmp_ideographs), 2)
                if ja_bmp_ideographs
                else 100.0
            ),
            "glyph_errors": glyph_error_count,
            "glyph_warnings": glyph_warning_count,
            "truncation_800p_warnings": len(truncation_alerts),
            "truncation_by_slot": dict(sorted(truncation_by_slot.items())),
            "truncation_by_locale": dict(sorted(truncation_by_locale.items())),
            "total_errors": total_error_count,
        },
        "domain_key_counts": dict(sorted(domain_key_counts.items())),
        "slot_key_counts": dict(sorted(slot_key_counts.items())),
        "ui_slot_budgets": UI_SLOT_SPECS,
        "unicode_block_distribution": dict(sorted(block_unique_counts.items())),
        "alignment_issues": [asdict(i) for i in alignment_issues],
        "allowlisted_placeholder_hits": allowlisted_placeholders,
        "glyph_alerts": [asdict(g) for g in glyph_alerts],
        "truncation_alerts": [asdict(t) for t in truncation_alerts],
    }
    return report


def parse_args(argv: list[str] | None = None) -> argparse.Namespace:
    parser = argparse.ArgumentParser(
        description="Cosmos Chimera P4-08 trilingual coverage, CJK glyph coverage, and Steam Deck 800p truncation auditor."
    )
    parser.add_argument(
        "--repo-root",
        type=Path,
        default=REPO_ROOT,
        help="Repository root directory (default: auto-detected from script location).",
    )
    parser.add_argument(
        "--l10n-dir",
        type=Path,
        default=None,
        help="Override Data/l10n directory path.",
    )
    parser.add_argument(
        "--copy-dir",
        type=Path,
        default=None,
        help="Override Assets/_Project/Data/Copy directory path.",
    )
    parser.add_argument(
        "--store-copy",
        type=Path,
        default=None,
        help="Override tools/steam/store_copy.json file path.",
    )
    parser.add_argument(
        "--json-out",
        type=Path,
        default=None,
        help="Write full JSON audit report to this path.",
    )
    parser.add_argument(
        "--strict",
        action="store_true",
        help="Return non-zero exit code (1) if any error (alignment, placeholder, format-var, or hard glyph error) is detected.",
    )
    parser.add_argument(
        "--fail-on-truncation",
        action="store_true",
        help="Also return exit code (1) under --strict if any Steam Deck 800p truncation warning is detected.",
    )
    return parser.parse_args(argv)


def main(argv: list[str] | None = None) -> int:
    args = parse_args(argv)
    report = run_audit(
        repo_root=args.repo_root,
        l10n_dir=args.l10n_dir,
        copy_dir=args.copy_dir,
        store_copy_path=args.store_copy,
    )

    if args.json_out is not None:
        args.json_out.parent.mkdir(parents=True, exist_ok=True)
        args.json_out.write_text(
            json.dumps(report, indent=2, ensure_ascii=False) + "\n",
            encoding="utf-8",
        )

    s = report["summary"]
    print(
        f"[SM-21 / P4-08] Status={s['status']} | Keys={s['total_trilingual_keys']} "
        f"({s['trilingual_coverage_pct']}% aligned) | UniqueChars={s['unique_unicode_chars']} "
        f"(zh-TW={s['unique_chars_by_locale']['zh-TW']}, en={s['unique_chars_by_locale']['en']}, ja={s['unique_chars_by_locale']['ja']}) | "
        f"Errors={s['total_errors']} | GlyphWarnings={s['glyph_warnings']} | 800pTruncationWarnings={s['truncation_800p_warnings']}"
    )

    if args.strict:
        if s["total_errors"] > 0:
            return 1
        if args.fail_on_truncation and s["truncation_800p_warnings"] > 0:
            return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
