#!/usr/bin/env python3
"""
SM-06 Static Contract, FENCE, and Architecture Boundary Auditor
Date baseline: 2026-12-14 | game_base_commit: 83c06935

Reproducible static analyzer for the 11 standalone C# modules under Assets/_Project/:
  Core, Codex, Crafting, Food, Lobby, Net, WorldGen, Combat, Creatures, Capture, Save

Usage:
  python3 audit_csharp_contracts.py --src <path_to_src_root> --out <path_to_out_dir>
"""

import argparse
import json
import os
import re
from collections import Counter, defaultdict
from datetime import datetime, timezone
from pathlib import Path
from typing import Any, Dict, List, Optional, Tuple

TARGET_MODULES = [
    "Core",
    "Codex",
    "Crafting",
    "Food",
    "Lobby",
    "Net",
    "WorldGen",
    "Combat",
    "Creatures",
    "Capture",
    "Save",
]

PURE_DOTNET_MODULES = {"Core", "Codex", "Crafting", "Food"}
TIER4_MATH_ONLY_MODULES = {"Lobby", "Net", "WorldGen"}

# Regexes for C# parsing
TYPE_DECL_RE = re.compile(
    r"^(?P<indent>\s*)(?P<vis>public|internal|private|protected(?:\s+internal)?|file)\s+"
    r"(?P<mods>(?:(?:static|sealed|abstract|readonly|partial|ref|unsafe|new)\s+)*)"
    r"(?P<kind>class|struct|interface|record|enum)\s+"
    r"(?P<name>[A-Za-z_]\w*)"
)

METHOD_OR_CTOR_RE = re.compile(
    r"^(?P<indent>\s*)public\s+"
    r"(?P<mods>(?:(?:static|virtual|override|abstract|sealed|readonly|extern|unsafe|new|async|partial)\s+)*)"
    r"(?:(?P<ret>[A-Za-z_][\w<>,.\[\]\?\s]*?)\s+)?"
    r"(?P<name>[A-Za-z_]\w*)\s*(?:<[^>]+>)?\s*\("
)

NON_METHOD_KEYWORDS = {
    "if", "for", "foreach", "while", "switch", "using", "catch", "lock", "return", "fixed", "sizeof", "typeof", "nameof"
}

FORBIDDEN_UNITY_RANDOM_RE = re.compile(
    r"\bUnityEngine\.Random\b"
)
UNQUALIFIED_UNITY_RANDOM_RE = re.compile(
    r"\bRandom\.(Range|value|insideUnitSphere|insideUnitCircle|onUnitSphere|rotation|rotationUniform|InitState|state|ColorHSV)\b"
)
FORBIDDEN_VECTOR3_UP_RE = re.compile(r"\b(?:UnityEngine\.)?Vector3\.up\b")
FORBIDDEN_PHYSICS_GRAVITY_RE = re.compile(r"\b(?:UnityEngine\.)?Physics\.gravity\b")
USING_UNITY_RE = re.compile(r"^\s*using\s+(?:static\s+)?UnityEngine(?:\.[A-Za-z0-9_.]+)?\s*;")
CROSS_INTERNAL_USING_RE = re.compile(
    r"^\s*using\s+(?:[A-Za-z_]\w*\s*=\s*)?Cosmimera\.([A-Za-z_]\w*)\.Internal\b"
)
CROSS_INTERNAL_REF_RE = re.compile(
    r"\bCosmimera\.([A-Za-z_]\w*)\.Internal\b"
)
INTERNALS_VISIBLE_RE = re.compile(
    r'\[assembly:\s*InternalsVisibleTo\s*\(\s*"([^"]+)"\s*\)\s*\]'
)


def strip_comments_and_strings(line: str, in_block_comment: bool) -> Tuple[str, bool]:
    """Strip C# line/block comments and string/char literals for accurate code scanning."""
    out = []
    i = 0
    n = len(line)
    while i < n:
        if in_block_comment:
            end = line.find("*/", i)
            if end == -1:
                return "".join(out), True
            i = end + 2
            in_block_comment = False
            continue
        ch = line[i]
        nxt = line[i + 1] if i + 1 < n else ""
        if ch == "/" and nxt == "/":
            break
        if ch == "/" and nxt == "*":
            in_block_comment = True
            i += 2
            continue
        if ch == "@" and nxt == '"':
            i += 2
            while i < n:
                if line[i] == '"':
                    if i + 1 < n and line[i + 1] == '"':
                        i += 2
                        continue
                    i += 1
                    break
                i += 1
            out.append('""')
            continue
        if ch == '"':
            i += 1
            while i < n:
                if line[i] == "\\" and i + 1 < n:
                    i += 2
                    continue
                if line[i] == '"':
                    i += 1
                    break
                i += 1
            out.append('""')
            continue
        if ch == "'":
            i += 1
            while i < n:
                if line[i] == "\\" and i + 1 < n:
                    i += 2
                    continue
                if line[i] == "'":
                    i += 1
                    break
                i += 1
            out.append("''")
            continue
        out.append(ch)
        i += 1
    return "".join(out), in_block_comment


def get_module_name(rel_path: str) -> Optional[str]:
    parts = Path(rel_path).parts
    if len(parts) < 3 or parts[0] != "Assets" or parts[1] != "_Project":
        return None
    if parts[2] == "Core":
        return "Core"
    if parts[2] == "Features" and len(parts) >= 4:
        return parts[3]
    return None


def extract_xml_doc(lines: List[str], decl_idx: int) -> Tuple[str, Optional[int]]:
    """Extract contiguous /// XML doc block immediately above decl_idx (skipping attributes)."""
    j = decl_idx - 1
    while j >= 0:
        s = lines[j].strip()
        if s.startswith("[") and (s.endswith("]") or s.endswith(")]") or "[" in s):
            j -= 1
            continue
        # Handle multi-line attributes ending with ]
        if s.endswith("]") and not s.startswith("///"):
            j -= 1
            continue
        break
    doc_lines: List[str] = []
    start_line: Optional[int] = None
    while j >= 0 and lines[j].strip().startswith("///"):
        doc_lines.append(lines[j].strip())
        start_line = j + 1
        j -= 1
    doc_lines.reverse()
    return "\n".join(doc_lines), start_line


def analyze_contract_doc(doc_text: str) -> Dict[str, Any]:
    has_summary = "<summary>" in doc_text
    has_shorthand_all = bool(re.search(r"\bPre\s*/\s*Post\s*/\s*Side\s*effects?\b", doc_text, re.IGNORECASE))
    has_shorthand_prepost = bool(re.search(r"\bPre\s*/\s*Post\b", doc_text, re.IGNORECASE))
    has_pre = bool(re.search(r"\bPre\s*:", doc_text)) or has_shorthand_all or has_shorthand_prepost
    has_post = bool(re.search(r"\bPost\s*:", doc_text)) or has_shorthand_all or has_shorthand_prepost
    has_side = bool(re.search(r"\bSide\s*effects?\s*:", doc_text, re.IGNORECASE)) or has_shorthand_all
    missing = []
    if not has_pre:
        missing.append("Pre")
    if not has_post:
        missing.append("Post")
    if not has_side:
        missing.append("Side effects")
    return {
        "has_summary": has_summary,
        "has_pre": has_pre,
        "has_post": has_post,
        "has_side_effects": has_side,
        "uses_shorthand": has_shorthand_all or has_shorthand_prepost,
        "missing": missing,
    }


def scan_cs_file(
    rel_path: str,
    full_path: Path,
    module: str,
    findings: List[Dict[str, Any]],
    fence_inventory: List[Dict[str, Any]],
    public_api_records: List[Dict[str, Any]],
    partial_type_docs: Dict[Tuple[str, str], bool],
) -> Dict[str, int]:
    is_test = "/Tests/" in rel_path.replace("\\", "/")
    is_assembly_info = full_path.name == "AssemblyInfo.cs"
    raw_bytes = full_path.read_bytes()
    has_bom = raw_bytes.startswith(b"\xef\xbb\xbf")
    text = raw_bytes.decode("utf-8-sig", errors="replace")
    lines = text.splitlines()

    stats = {"lines": len(lines), "public_types": 0, "public_methods": 0}
    has_unity_using = False
    in_block_comment = False

    # Pass 1: line-level checks (forbidden calls, using UnityEngine, cross-feature Internal, FENCE, InternalsVisibleTo)
    for idx, raw_line in enumerate(lines, 1):
        # FENCE check on raw comments
        if re.search(r"//\s*FENCE\b", raw_line):
            strict_colon = bool(re.search(r"//\s*FENCE\s*:", raw_line))
            fence_inventory.append({
                "module": module,
                "file": rel_path,
                "line": idx,
                "is_test": is_test,
                "strict_colon_format": strict_colon,
                "text": raw_line.strip(),
            })
            if not strict_colon:
                findings.append({
                    "severity": "med",
                    "rule": "FENCE_FORMAT_INCOMPLETE",
                    "module": module,
                    "file": rel_path,
                    "line": idx,
                    "symbol": None,
                    "message": "FENCE comment does not follow standard `// FENCE:` prefix format (found `// FENCE ...` without colon).",
                    "snippet": raw_line.strip(),
                })

        code, in_block_comment = strip_comments_and_strings(raw_line, in_block_comment)
        if not code.strip():
            continue

        if USING_UNITY_RE.match(code):
            has_unity_using = True
            if module in PURE_DOTNET_MODULES:
                findings.append({
                    "severity": "high",
                    "rule": "PURE_MODULE_USING_UNITYENGINE",
                    "module": module,
                    "file": rel_path,
                    "line": idx,
                    "symbol": None,
                    "message": (
                        f"Pure .NET module '{module}' contains `using UnityEngine` "
                        f"({'EditMode test file' if is_test else 'production file'})."
                    ),
                    "snippet": raw_line.strip(),
                })
            elif module in TIER4_MATH_ONLY_MODULES:
                if not is_test:
                    findings.append({
                        "severity": "high",
                        "rule": "TIER4_PROD_USING_UNITYENGINE",
                        "module": module,
                        "file": rel_path,
                        "line": idx,
                        "symbol": None,
                        "message": (
                            f"Tier 4 math-only production module '{module}' contains `using UnityEngine` "
                            "(only `Unity.Mathematics` is allowed; must have zero `UnityEngine` dependency)."
                        ),
                        "snippet": raw_line.strip(),
                    })
                else:
                    findings.append({
                        "severity": "low",
                        "rule": "TIER4_TEST_USING_UNITYENGINE",
                        "module": module,
                        "file": rel_path,
                        "line": idx,
                        "symbol": None,
                        "message": (
                            f"Tier 4 EditMode test in '{module}' contains `using UnityEngine` "
                            "(prefer pure .NET tests unless ScriptableObject fixtures are required)."
                        ),
                        "snippet": raw_line.strip(),
                    })

        if FORBIDDEN_UNITY_RANDOM_RE.search(code):
            findings.append({
                "severity": "high",
                "rule": "FORBIDDEN_UNITY_RANDOM",
                "module": module,
                "file": rel_path,
                "line": idx,
                "symbol": None,
                "message": "Forbidden call to `UnityEngine.Random` (must use deterministic Pcg32).",
                "snippet": raw_line.strip(),
            })
        elif has_unity_using and UNQUALIFIED_UNITY_RANDOM_RE.search(code):
            findings.append({
                "severity": "high",
                "rule": "FORBIDDEN_UNITY_RANDOM",
                "module": module,
                "file": rel_path,
                "line": idx,
                "symbol": None,
                "message": "Forbidden unqualified `UnityEngine.Random.*` call while `using UnityEngine` is active.",
                "snippet": raw_line.strip(),
            })

        if FORBIDDEN_VECTOR3_UP_RE.search(code):
            findings.append({
                "severity": "high",
                "rule": "FORBIDDEN_VECTOR3_UP",
                "module": module,
                "file": rel_path,
                "line": idx,
                "symbol": None,
                "message": "Forbidden reference to `Vector3.up` (spherical planet must use radial normal).",
                "snippet": raw_line.strip(),
            })

        if FORBIDDEN_PHYSICS_GRAVITY_RE.search(code):
            findings.append({
                "severity": "high",
                "rule": "FORBIDDEN_PHYSICS_GRAVITY",
                "module": module,
                "file": rel_path,
                "line": idx,
                "symbol": None,
                "message": "Forbidden reference to `Physics.gravity` (spherical planet must use radial gravity).",
                "snippet": raw_line.strip(),
            })

        # Cross-feature Internal namespace references
        m_int = CROSS_INTERNAL_USING_RE.match(code) or CROSS_INTERNAL_REF_RE.search(code)
        if m_int:
            target_mod = m_int.group(1)
            if target_mod != module:
                findings.append({
                    "severity": "high",
                    "rule": "CROSS_FEATURE_INTERNAL_REF",
                    "module": module,
                    "file": rel_path,
                    "line": idx,
                    "symbol": f"Cosmimera.{target_mod}.Internal",
                    "message": f"Cross-feature reference to another module's Internal namespace (`Cosmimera.{target_mod}.Internal`).",
                    "snippet": raw_line.strip(),
                })

        # InternalsVisibleTo checks in AssemblyInfo.cs
        if is_assembly_info:
            m_ivt = INTERNALS_VISIBLE_RE.search(raw_line)
            if m_ivt:
                target_asm = m_ivt.group(1)
                expected_prefix = f"Cosmimera.{module}."
                if not target_asm.startswith(expected_prefix):
                    if ".Tests." in target_asm:
                        findings.append({
                            "severity": "low",
                            "rule": "CROSS_ASSEMBLY_IVT_TEST",
                            "module": module,
                            "file": rel_path,
                            "line": idx,
                            "symbol": target_asm,
                            "message": f"InternalsVisibleTo grants internal visibility to external test assembly `{target_asm}` (documented exception; review periodically).",
                            "snippet": raw_line.strip(),
                        })
                    else:
                        findings.append({
                            "severity": "high",
                            "rule": "CROSS_FEATURE_IVT_PRODUCTION",
                            "module": module,
                            "file": rel_path,
                            "line": idx,
                            "symbol": target_asm,
                            "message": f"InternalsVisibleTo exposes internal types to another production assembly `{target_asm}`.",
                            "snippet": raw_line.strip(),
                        })

    if has_bom:
        findings.append({
            "severity": "low",
            "rule": "UTF8_BOM_DETECTED",
            "module": module,
            "file": rel_path,
            "line": 1,
            "symbol": None,
            "message": "File starts with UTF-8 BOM (recommend UTF-8 without BOM for consistency).",
            "snippet": "",
        })

    # Pass 2: Public API contract documentation check (production files only)
    if is_test or is_assembly_info:
        return stats

    in_block_comment = False
    brace_depth = 0
    # Stack of (open_brace_depth, type_name, visibility, is_public_chain)
    type_stack: List[Tuple[int, str, str, bool]] = []
    pending_type: Optional[Tuple[str, str, bool]] = None

    for idx0, raw_line in enumerate(lines):
        lineno = idx0 + 1
        code, in_block_comment = strip_comments_and_strings(raw_line, in_block_comment)
        stripped = code.strip()

        # Pop exited types if brace_depth dropped below their entry depth
        while type_stack and brace_depth < type_stack[-1][0]:
            type_stack.pop()

        enclosing_is_public = all(t[3] for t in type_stack) if type_stack else True

        m_type = TYPE_DECL_RE.match(code) if stripped else None
        if m_type and not stripped.startswith("delegate ") and " delegate " not in code:
            vis = m_type.group("vis")
            mods = m_type.group("mods") or ""
            kind = m_type.group("kind")
            name = m_type.group("name")
            is_partial = "partial" in mods.split()
            is_pub = (vis == "public") and enclosing_is_public
            pending_type = (name, vis, is_pub)

            if is_pub and kind != "enum":
                stats["public_types"] += 1
                doc_text, doc_start = extract_xml_doc(lines, idx0)
                doc_info = analyze_contract_doc(doc_text)
                if is_partial and not doc_info["missing"]:
                    partial_type_docs[(module, name)] = True
                public_api_records.append({
                    "module": module,
                    "file": rel_path,
                    "line": lineno,
                    "kind": kind,
                    "name": name,
                    "enclosing_type": type_stack[-1][1] if type_stack else None,
                    "is_partial": is_partial,
                    "doc_start_line": doc_start,
                    "doc_info": doc_info,
                    "signature": raw_line.strip(),
                })
            elif is_pub and kind == "enum":
                doc_text, _ = extract_xml_doc(lines, idx0)
                if "<summary>" not in doc_text:
                    findings.append({
                        "severity": "low",
                        "rule": "PUBLIC_ENUM_MISSING_SUMMARY",
                        "module": module,
                        "file": rel_path,
                        "line": lineno,
                        "symbol": name,
                        "message": f"Public enum `{name}` is missing `<summary>` XML documentation.",
                        "snippet": raw_line.strip(),
                    })
        elif (
            stripped
            and enclosing_is_public
            and type_stack
            and " delegate " not in code
            and " event " not in code
            and not re.match(r"^\s*public\s+(?:const|readonly|static\s+readonly)\b", code)
        ):
            m_meth = METHOD_OR_CTOR_RE.match(code)
            if m_meth:
                name = m_meth.group("name")
                ret = (m_meth.group("ret") or "").strip()
                # Exclude operators like `public static implicit operator ...` or `public static Foo operator +(`
                if name not in NON_METHOD_KEYWORDS and "operator" not in ret.split() and name != "operator":
                    # Exclude property/indexer or delegate
                    stats["public_methods"] += 1
                    doc_text, doc_start = extract_xml_doc(lines, idx0)
                    doc_info = analyze_contract_doc(doc_text)
                    is_ctor = (ret == "" or name == type_stack[-1][1])
                    public_api_records.append({
                        "module": module,
                        "file": rel_path,
                        "line": lineno,
                        "kind": "constructor" if is_ctor else "method",
                        "name": f"{type_stack[-1][1]}.{name}",
                        "enclosing_type": type_stack[-1][1],
                        "is_partial": False,
                        "doc_start_line": doc_start,
                        "doc_info": doc_info,
                        "signature": raw_line.strip(),
                    })

        # Update brace depth & type stack
        opens = code.count("{")
        closes = code.count("}")
        if opens > 0 and pending_type is not None:
            type_stack.append((brace_depth + 1, pending_type[0], pending_type[1], pending_type[2]))
            pending_type = None
        brace_depth += opens - closes
        while type_stack and brace_depth < type_stack[-1][0]:
            type_stack.pop()

    return stats


def scan_asmdef_file(rel_path: str, full_path: Path, module: str, findings: List[Dict[str, Any]]) -> Dict[str, Any]:
    raw_bytes = full_path.read_bytes()
    has_bom = raw_bytes.startswith(b"\xef\xbb\xbf")
    if has_bom:
        findings.append({
            "severity": "low",
            "rule": "UTF8_BOM_DETECTED",
            "module": module,
            "file": rel_path,
            "line": 1,
            "symbol": full_path.name,
            "message": "Assembly definition (.asmdef) starts with UTF-8 BOM (recommend UTF-8 without BOM).",
            "snippet": "",
        })
    data = json.loads(raw_bytes.decode("utf-8-sig"))
    asm_name = data.get("name", "")
    refs = data.get("references") or []
    no_engine = data.get("noEngineReferences", False)
    is_test = "/Tests/" in rel_path.replace("\\", "/")

    # Check references for .Internal or Test assembly leakage
    for ref in refs:
        if ".Internal" in ref:
            findings.append({
                "severity": "high",
                "rule": "ASMDEF_INTERNAL_REFERENCE",
                "module": module,
                "file": rel_path,
                "line": 1,
                "symbol": ref,
                "message": f"Assembly `{asm_name}` references an Internal assembly `{ref}`.",
                "snippet": ref,
            })
        if not is_test and ".Tests." in ref:
            findings.append({
                "severity": "high",
                "rule": "ASMDEF_PROD_REFS_TESTS",
                "module": module,
                "file": rel_path,
                "line": 1,
                "symbol": ref,
                "message": f"Production assembly `{asm_name}` references test assembly `{ref}`.",
                "snippet": ref,
            })

    # Pure .NET / Tier 4 math-only module production asmdef should set noEngineReferences: true
    if not is_test and module in PURE_DOTNET_MODULES and not no_engine:
        findings.append({
            "severity": "low",
            "rule": "PURE_MODULE_ASMDEF_ENGINE_REFS_ENABLED",
            "module": module,
            "file": rel_path,
            "line": 1,
            "symbol": asm_name,
            "message": (
                f"Pure .NET module production assembly `{asm_name}` has `noEngineReferences: false` "
                "(setting `noEngineReferences: true` enforces pure .NET isolation at compile time)."
            ),
            "snippet": f'"noEngineReferences": {str(no_engine).lower()}',
        })
    elif not is_test and module in TIER4_MATH_ONLY_MODULES and not no_engine:
        findings.append({
            "severity": "low",
            "rule": "TIER4_ASMDEF_ENGINE_REFS_ENABLED",
            "module": module,
            "file": rel_path,
            "line": 1,
            "symbol": asm_name,
            "message": (
                f"Tier 4 production assembly `{asm_name}` has `noEngineReferences: false` "
                "(setting `noEngineReferences: true` enforces zero UnityEngine dependency at compile time)."
            ),
            "snippet": f'"noEngineReferences": {str(no_engine).lower()}',
        })

    return {
        "module": module,
        "file": rel_path,
        "name": asm_name,
        "is_test": is_test,
        "references": refs,
        "noEngineReferences": no_engine,
        "has_bom": has_bom,
    }


def main() -> None:
    parser = argparse.ArgumentParser(description="SM-06 C# Contract, FENCE & Boundary Static Auditor")
    parser.add_argument("--src", required=True, help="Root directory containing Assets/_Project/...")
    parser.add_argument("--out", required=True, help="Output directory for JSON and Markdown reports")
    args = parser.parse_args()

    src_root = Path(args.src).resolve()
    out_dir = Path(args.out).resolve()
    out_dir.mkdir(parents=True, exist_ok=True)

    findings: List[Dict[str, Any]] = []
    fence_inventory: List[Dict[str, Any]] = []
    public_api_records: List[Dict[str, Any]] = []
    partial_type_docs: Dict[Tuple[str, str], bool] = {}
    asmdef_inventory: List[Dict[str, Any]] = []

    module_stats: Dict[str, Dict[str, int]] = {
        m: {
            "total_files": 0,
            "cs_prod_files": 0,
            "cs_test_files": 0,
            "asmdef_files": 0,
            "public_types": 0,
            "public_methods": 0,
            "high": 0,
            "med": 0,
            "low": 0,
        }
        for m in TARGET_MODULES
    }

    all_files: List[Tuple[str, Path, str]] = []
    for root, _, fnames in os.walk(src_root):
        for fname in sorted(fnames):
            if not (fname.endswith(".cs") or fname.endswith(".asmdef")):
                continue
            full_path = Path(root) / fname
            rel_path = full_path.relative_to(src_root).as_posix()
            mod = get_module_name(rel_path)
            if mod not in module_stats:
                continue
            all_files.append((rel_path, full_path, mod))

    all_files.sort(key=lambda x: x[0])

    for rel_path, full_path, mod in all_files:
        module_stats[mod]["total_files"] += 1
        if rel_path.endswith(".asmdef"):
            module_stats[mod]["asmdef_files"] += 1
            asmdef_inventory.append(scan_asmdef_file(rel_path, full_path, mod, findings))
        else:
            is_test = "/Tests/" in rel_path
            if is_test:
                module_stats[mod]["cs_test_files"] += 1
            else:
                module_stats[mod]["cs_prod_files"] += 1
            fstats = scan_cs_file(
                rel_path, full_path, mod, findings, fence_inventory, public_api_records, partial_type_docs
            )
            module_stats[mod]["public_types"] += fstats["public_types"]
            module_stats[mod]["public_methods"] += fstats["public_methods"]

    # Convert public_api_records into findings after partial_type_docs is complete
    for rec in public_api_records:
        info = rec["doc_info"]
        missing = info["missing"]
        if not missing:
            if info["uses_shorthand"]:
                findings.append({
                    "severity": "low",
                    "rule": "CONTRACT_DOC_SHORTHAND",
                    "module": rec["module"],
                    "file": rec["file"],
                    "line": rec["line"],
                    "symbol": rec["name"],
                    "kind": rec["kind"],
                    "message": f"Public {rec['kind']} `{rec['name']}` uses shorthand contract notation (`Pre/Post/...`); explicit `Pre:` / `Post:` / `Side effects:` clauses recommended.",
                    "snippet": rec["signature"],
                })
            continue

        # Partial type continuation whose primary partial already documents the contract
        if rec["is_partial"] and partial_type_docs.get((rec["module"], rec["name"]), False):
            findings.append({
                "severity": "low",
                "rule": "PARTIAL_TYPE_CONTINUATION_NO_DOC",
                "module": rec["module"],
                "file": rec["file"],
                "line": rec["line"],
                "symbol": rec["name"],
                "kind": rec["kind"],
                "message": f"Partial {rec['kind']} continuation `{rec['name']}` has no local contract doc (primary partial already documents Pre/Post/Side effects).",
                "snippet": rec["signature"],
            })
            continue

        findings.append({
            "severity": "med",
            "rule": "MISSING_CONTRACT_DOC",
            "module": rec["module"],
            "file": rec["file"],
            "line": rec["line"],
            "symbol": rec["name"],
            "kind": rec["kind"],
            "missing_clauses": missing,
            "has_summary": info["has_summary"],
            "message": f"Public {rec['kind']} `{rec['name']}` is missing contract clause(s): {', '.join(missing)}.",
            "snippet": rec["signature"],
        })

    # Sort findings deterministically: severity (high, med, low), file, line
    sev_order = {"high": 0, "med": 1, "low": 2}
    findings.sort(key=lambda x: (sev_order[x["severity"]], x["file"], x["line"], x["rule"]))

    for f in findings:
        module_stats[f["module"]][f["severity"]] += 1

    totals = Counter(f["severity"] for f in findings)
    rule_counts = Counter((f["severity"], f["rule"]) for f in findings)

    report = {
        "audit_metadata": {
            "task_id": "SM-06",
            "title": "P7-06 純 C# 獨立模組契約、FENCE 與架構邊界全域審查",
            "date_baseline": "2026-12-14",
            "game_base_commit": "83c06935",
            "generated_at_utc": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
            "scanned_modules": TARGET_MODULES,
            "pure_dotnet_modules": sorted(PURE_DOTNET_MODULES),
            "tier4_math_only_modules": sorted(TIER4_MATH_ONLY_MODULES),
        },
        "summary": {
            "total_files_scanned": len(all_files),
            "cs_prod_files": sum(v["cs_prod_files"] for v in module_stats.values()),
            "cs_test_files": sum(v["cs_test_files"] for v in module_stats.values()),
            "asmdef_files": sum(v["asmdef_files"] for v in module_stats.values()),
            "public_types_audited": sum(v["public_types"] for v in module_stats.values()),
            "public_methods_audited": sum(v["public_methods"] for v in module_stats.values()),
            "fence_markers_found": len(fence_inventory),
            "severity_counts": {
                "high": totals.get("high", 0),
                "med": totals.get("med", 0),
                "low": totals.get("low", 0),
                "total": len(findings),
            },
            "rule_counts": [
                {"severity": sev, "rule": rule, "count": cnt}
                for (sev, rule), cnt in sorted(rule_counts.items(), key=lambda x: (sev_order[x[0][0]], -x[1], x[0][1]))
            ],
        },
        "module_stats": module_stats,
        "fence_inventory": fence_inventory,
        "asmdef_inventory": asmdef_inventory,
        "findings": {
            "high": [f for f in findings if f["severity"] == "high"],
            "med": [f for f in findings if f["severity"] == "med"],
            "low": [f for f in findings if f["severity"] == "low"],
        },
    }

    json_path = out_dir / "contract_audit_report.json"
    json_path.write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")

    # Build Markdown summary
    md_lines: List[str] = [
        "# SM-06 純 C# 獨立模組契約、FENCE 與架構邊界全域審查摘要",
        "",
        f"- **任務編號**：SM-06（P2）",
        f"- **日期基準**：`2026-12-14`",
        f"- **基準 Commit**：`83c06935`",
        f"- **掃描範圍**：11 個獨立 C# 模組，共 **{len(all_files)}** 份檔案（生產 `.cs`：{report['summary']['cs_prod_files']}、EditMode 測試 `.cs`：{report['summary']['cs_test_files']}、`.asmdef`：{report['summary']['asmdef_files']}）",
        f"- **已審查 Public API**：{report['summary']['public_types_audited']} 個 public 型別（class/struct/interface/record）、{report['summary']['public_methods_audited']} 個 public 方法／建構子",
        "",
        "## 嚴重度總覽",
        "",
        "| 嚴重度 | 問題數 | 主要規則 |",
        "| --- | ---: | --- |",
        f"| **High** | {totals.get('high', 0)} | 禁用 API、跨模組 Internal 引用、Tier 3/4 模組 `using UnityEngine` |",
        f"| **Med** | {totals.get('med', 0)} | Public API 缺漏 `Pre/Post/Side effects` 契約註解、`// FENCE:` 格式完整性 |",
        f"| **Low** | {totals.get('low', 0)} | 契約簡寫、partial 續檔無註解、純 .NET `.asmdef` `noEngineReferences`、UTF-8 BOM 等 |",
        f"| **合計** | **{len(findings)}** | — |",
        "",
        "## 規則統計",
        "",
        "| 嚴重度 | 規則代碼 | 數量 |",
        "| --- | --- | ---: |",
    ]
    for item in report["summary"]["rule_counts"]:
        md_lines.append(f"| `{item['severity']}` | `{item['rule']}` | {item['count']} |")

    md_lines += [
        "",
        "## 各模組統計",
        "",
        "| 模組 | 檔案總數 | 生產 `.cs` | 測試 `.cs` | `.asmdef` | Public 型別 | Public 方法 | High | Med | Low |",
        "| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |",
    ]
    for m in TARGET_MODULES:
        s = module_stats[m]
        md_lines.append(
            f"| `{m}` | {s['total_files']} | {s['cs_prod_files']} | {s['cs_test_files']} | {s['asmdef_files']} | "
            f"{s['public_types']} | {s['public_methods']} | {s['high']} | {s['med']} | {s['low']} |"
        )

    md_lines += [
        "",
        "## High 嚴重度問題明細",
        "",
    ]
    high_list = report["findings"]["high"]
    if not high_list:
        md_lines.append("無 High 嚴重度問題。")
    else:
        md_lines.append("| 模組 | 檔案與行號 | 規則 | 說明 |")
        md_lines.append("| --- | --- | --- | --- |")
        for f in high_list:
            md_lines.append(f"| `{f['module']}` | `{f['file']}:{f['line']}` | `{f['rule']}` | {f['message']} |")

    md_lines += [
        "",
        "## FENCE 標記清冊",
        "",
    ]
    if not fence_inventory:
        md_lines.append("11 個模組中未檢出 `// FENCE` 標記。")
    else:
        md_lines.append("| 模組 | 檔案與行號 | 標準 `// FENCE:` 格式 | 原文 |")
        md_lines.append("| --- | --- | --- | --- |")
        for fi in fence_inventory:
            fmt = "是" if fi["strict_colon_format"] else "否（缺少冒號）"
            md_lines.append(f"| `{fi['module']}` | `{fi['file']}:{fi['line']}` | {fmt} | `{fi['text']}` |")

    md_lines += [
        "",
        "## Med 嚴重度問題明細（缺漏契約註解與 FENCE 格式）",
        "",
    ]
    med_list = report["findings"]["med"]
    if not med_list:
        md_lines.append("無 Med 嚴重度問題。")
    else:
        md_lines.append("| 模組 | 檔案與行號 | 規則 | 符號 | 說明 |")
        md_lines.append("| --- | --- | --- | --- | --- |")
        for f in med_list:
            sym = f"`{f['symbol']}`" if f.get("symbol") else "—"
            md_lines.append(f"| `{f['module']}` | `{f['file']}:{f['line']}` | `{f['rule']}` | {sym} | {f['message']} |")

    md_lines += [
        "",
        "## Low 嚴重度提醒摘要",
        "",
    ]
    low_list = report["findings"]["low"]
    if not low_list:
        md_lines.append("無 Low 嚴重度提醒。")
    else:
        low_by_rule = defaultdict(list)
        for f in low_list:
            low_by_rule[f["rule"]].append(f)
        for rule, items in sorted(low_by_rule.items()):
            md_lines.append(f"### `{rule}`（{len(items)} 筆）")
            md_lines.append("")
            for f in items:
                sym = f" (`{f['symbol']}`)" if f.get("symbol") else ""
                md_lines.append(f"- `{f['file']}:{f['line']}`{sym} — {f['message']}")
            md_lines.append("")

    md_path = out_dir / "CONTRACT_AUDIT_SUMMARY.md"
    md_path.write_text("\n".join(md_lines).rstrip() + "\n", encoding="utf-8")

    print(json.dumps(report["summary"], ensure_ascii=False, indent=2))


if __name__ == "__main__":
    main()
