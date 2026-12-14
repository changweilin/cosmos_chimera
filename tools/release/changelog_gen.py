#!/usr/bin/env python3
"""Keep-a-Changelog 1.1.0 generator from git log or structured JSON entries (SM-23 / P7-05).

Pure Python (zero Unity dependency). Generates or updates `CHANGELOG.md` sections
categorized into Added / Changed / Deprecated / Removed / Fixed / Security.
"""

from __future__ import annotations

import argparse
import dataclasses
import datetime as dt
import json
import re
import subprocess
import sys
from pathlib import Path
from typing import Any

CATEGORIES: tuple[str, ...] = (
    "Added",
    "Changed",
    "Deprecated",
    "Removed",
    "Fixed",
    "Security",
)

TYPE_TO_CATEGORY: dict[str, str] = {
    "feat": "Added",
    "add": "Added",
    "added": "Added",
    "change": "Changed",
    "changed": "Changed",
    "perf": "Changed",
    "refactor": "Changed",
    "docs": "Changed",
    "ci": "Changed",
    "build": "Changed",
    "chore": "Changed",
    "style": "Changed",
    "test": "Changed",
    "deprecate": "Deprecated",
    "deprecated": "Deprecated",
    "remove": "Removed",
    "removed": "Removed",
    "fix": "Fixed",
    "fixed": "Fixed",
    "bugfix": "Fixed",
    "hotfix": "Fixed",
    "security": "Security",
    "sec": "Security",
}

CONVENTIONAL_RE = re.compile(
    r"^(?P<type>[a-zA-Z]+)(?:\((?P<scope>[^)]+)\))?(?P<breaking>!)?:\s*(?P<desc>.+)$"
)

CHANGELOG_HEADER = """# Changelog

All notable changes to **Cosmos Chimera** will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).
"""


@dataclasses.dataclass(frozen=True)
class ChangelogEntry:
    category: str
    summary: str
    scope: str | None = None
    commit: str | None = None
    pr: str | None = None
    breaking: bool = False

    def format_bullet(self) -> str:
        prefix = "**BREAKING** " if self.breaking else ""
        scope_part = f"**{self.scope}**: " if self.scope else ""
        refs: list[str] = []
        if self.pr:
            pr_clean = self.pr if self.pr.startswith("#") else f"#{self.pr}"
            refs.append(pr_clean)
        if self.commit:
            refs.append(f"`{self.commit[:8]}`")
        ref_suffix = f" ({', '.join(refs)})" if refs else ""
        return f"- {prefix}{scope_part}{self.summary}{ref_suffix}"


def parse_commit_record(subject: str, body: str = "", commit_hash: str | None = None) -> ChangelogEntry:
    """Parse a single git commit subject/body into a Keep-a-Changelog entry."""
    clean_subject = subject.strip()
    breaking = "BREAKING CHANGE:" in body or "BREAKING-CHANGE:" in body

    match = CONVENTIONAL_RE.match(clean_subject)
    if match:
        ctype = match.group("type").lower()
        scope = match.group("scope").strip() if match.group("scope") else None
        if match.group("breaking"):
            breaking = True
        desc = match.group("desc").strip()
        category = TYPE_TO_CATEGORY.get(ctype, "Changed")
    else:
        scope = None
        desc = clean_subject
        lower = clean_subject.lower()
        if lower.startswith(("fix", "bug")):
            category = "Fixed"
        elif lower.startswith(("add", "feat")):
            category = "Added"
        elif lower.startswith(("sec", "cve")):
            category = "Security"
        elif lower.startswith(("remove", "delete", "drop")):
            category = "Removed"
        elif lower.startswith("deprecat"):
            category = "Deprecated"
        else:
            category = "Changed"

    # Extract trailing PR reference like (#123)
    pr: str | None = None
    pr_match = re.search(r"\s*\(#(\d+)\)\s*$", desc)
    if pr_match:
        pr = f"#{pr_match.group(1)}"
        desc = desc[: pr_match.start()].strip()

    return ChangelogEntry(
        category=category,
        summary=desc,
        scope=scope,
        commit=commit_hash[:8] if commit_hash else None,
        pr=pr,
        breaking=breaking,
    )


def collect_entries_from_git(
    repo_root: Path,
    from_ref: str | None = None,
    to_ref: str = "HEAD",
    include_merges: bool = False,
) -> list[ChangelogEntry]:
    """Collect and classify changelog entries from git log."""
    rev_range = f"{from_ref}..{to_ref}" if from_ref else to_ref
    cmd = ["git", "-C", str(repo_root), "log", rev_range, "--format=%H%x1f%s%x1f%b%x1e"]
    if not include_merges:
        cmd.append("--no-merges")

    proc = subprocess.run(cmd, capture_output=True, text=True, check=False)
    if proc.returncode != 0:
        raise RuntimeError(f"git log failed ({proc.returncode}): {proc.stderr.strip()}")

    entries: list[ChangelogEntry] = []
    for raw_record in proc.stdout.split("\x1e"):
        record = raw_record.strip()
        if not record:
            continue
        parts = record.split("\x1f")
        if len(parts) < 2:
            continue
        commit_hash = parts[0].strip()
        subject = parts[1].strip()
        body = parts[2].strip() if len(parts) > 2 else ""
        if not subject:
            continue
        entries.append(parse_commit_record(subject, body=body, commit_hash=commit_hash))
    return entries


def load_entries_from_json(path: Path) -> list[ChangelogEntry]:
    """Load structured changelog entries from a JSON file."""
    data = json.loads(path.read_text(encoding="utf-8"))
    raw_items = data.get("entries", []) if isinstance(data, dict) else data
    if not isinstance(raw_items, list):
        raise ValueError(f"Expected list or {{'entries': [...]}} in {path}")

    entries: list[ChangelogEntry] = []
    for idx, item in enumerate(raw_items):
        if not isinstance(item, dict):
            raise ValueError(f"Entry[{idx}] in {path} must be an object")
        raw_cat = str(item.get("category") or item.get("type") or "Changed").strip()
        category = TYPE_TO_CATEGORY.get(raw_cat.lower(), raw_cat if raw_cat in CATEGORIES else "Changed")
        summary = str(item.get("summary") or item.get("description") or "").strip()
        if not summary:
            raise ValueError(f"Entry[{idx}] in {path} is missing non-empty summary/description")
        scope = str(item["scope"]).strip() if item.get("scope") else None
        commit = str(item["commit"]).strip() if item.get("commit") else None
        pr = str(item["pr"]).strip() if item.get("pr") else None
        breaking = bool(item.get("breaking", False))
        entries.append(
            ChangelogEntry(
                category=category,
                summary=summary,
                scope=scope,
                commit=commit,
                pr=pr,
                breaking=breaking,
            )
        )
    return entries


def render_section(
    version: str,
    entries: list[ChangelogEntry],
    release_date: str | None = None,
) -> str:
    """Render a single Keep-a-Changelog Markdown section."""
    clean_ver = version.strip()
    if clean_ver.lower() == "unreleased":
        heading = "## [Unreleased]"
    else:
        ver_label = clean_ver[1:] if clean_ver.startswith(("v", "V")) else clean_ver
        date_str = release_date or dt.date.today().isoformat()
        heading = f"## [{ver_label}] - {date_str}"

    grouped: dict[str, list[ChangelogEntry]] = {cat: [] for cat in CATEGORIES}
    for entry in entries:
        cat = entry.category if entry.category in grouped else "Changed"
        grouped[cat].append(entry)

    lines: list[str] = [heading, ""]
    has_any = False
    for cat in CATEGORIES:
        bucket = grouped[cat]
        if not bucket:
            continue
        has_any = True
        lines.append(f"### {cat}")
        lines.append("")
        for entry in bucket:
            lines.append(entry.format_bullet())
        lines.append("")

    if not has_any:
        lines.append("### Changed")
        lines.append("")
        lines.append("- Maintenance release with no user-facing changes.")
        lines.append("")

    return "\n".join(lines).rstrip() + "\n"


def upsert_changelog_section(existing_text: str | None, section_md: str, version: str) -> str:
    """Insert or replace a version section in a Keep-a-Changelog document."""
    ver_label = version.strip()
    if ver_label.lower() != "unreleased" and ver_label.startswith(("v", "V")):
        ver_label = ver_label[1:]

    if not existing_text or not existing_text.strip():
        return f"{CHANGELOG_HEADER.rstrip()}\n\n{section_md.rstrip()}\n"

    escaped = re.escape(ver_label)
    section_pattern = re.compile(
        rf"^##\s+\[{escaped}\][^\n]*\n.*?(?=^##\s+\[|\Z)",
        re.MULTILINE | re.DOTALL | re.IGNORECASE,
    )
    if section_pattern.search(existing_text):
        updated = section_pattern.sub(section_md.rstrip() + "\n\n", existing_text, count=1)
        return re.sub(r"\n{3,}", "\n\n", updated).rstrip() + "\n"

    # Insert right after [Unreleased] section if present, else before first ## [..] heading.
    unreleased_match = re.search(
        r"^##\s+\[Unreleased\][^\n]*\n.*?(?=^##\s+\[|\Z)",
        existing_text,
        re.MULTILINE | re.DOTALL | re.IGNORECASE,
    )
    if unreleased_match and ver_label.lower() != "unreleased":
        pos = unreleased_match.end()
        before = existing_text[:pos].rstrip()
        after = existing_text[pos:].lstrip()
        if after:
            return f"{before}\n\n{section_md.rstrip()}\n\n{after.rstrip()}\n"
        return f"{before}\n\n{section_md.rstrip()}\n"

    first_heading = re.search(r"^##\s+\[", existing_text, re.MULTILINE)
    if first_heading:
        pos = first_heading.start()
        before = existing_text[:pos].rstrip()
        after = existing_text[pos:].lstrip()
        return f"{before}\n\n{section_md.rstrip()}\n\n{after.rstrip()}\n"

    return f"{existing_text.rstrip()}\n\n{section_md.rstrip()}\n"


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(
        description="Generate Keep-a-Changelog sections from git log or structured JSON (SM-23)."
    )
    parser.add_argument(
        "--repo-root",
        type=Path,
        default=Path(__file__).resolve().parent.parent.parent,
        help="Repository root directory.",
    )
    parser.add_argument(
        "--version",
        type=str,
        default="Unreleased",
        help="Release version label (e.g. 1.0.0 or Unreleased).",
    )
    parser.add_argument(
        "--date",
        type=str,
        default=None,
        help="Release date in YYYY-MM-DD (defaults to today's UTC date).",
    )
    parser.add_argument(
        "--from-ref",
        type=str,
        default=None,
        help="Start git ref (exclusive) for git log range.",
    )
    parser.add_argument(
        "--to-ref",
        type=str,
        default="HEAD",
        help="End git ref (inclusive) for git log range.",
    )
    parser.add_argument(
        "--entries",
        type=Path,
        default=None,
        help="Optional structured JSON entries file (skips git log unless --git-log is also set).",
    )
    parser.add_argument(
        "--git-log",
        action="store_true",
        help="Force collecting entries from git log (default when --entries is omitted).",
    )
    parser.add_argument(
        "--changelog",
        type=Path,
        default=None,
        help="Target CHANGELOG.md path (defaults to <repo-root>/CHANGELOG.md).",
    )
    parser.add_argument(
        "--write",
        action="store_true",
        help="Write the updated section into CHANGELOG.md.",
    )
    parser.add_argument(
        "--dry-run",
        action="store_true",
        help="Print the generated section without modifying CHANGELOG.md.",
    )
    parser.add_argument(
        "--json-out",
        type=Path,
        default=None,
        help="Optional JSON summary output path.",
    )
    args = parser.parse_args(argv)

    repo_root = args.repo_root.resolve()
    changelog_path = args.changelog if args.changelog is not None else (repo_root / "CHANGELOG.md")
    release_date = args.date or dt.datetime.now(dt.timezone.utc).date().isoformat()

    entries: list[ChangelogEntry] = []
    sources_used: list[str] = []

    if args.entries is not None:
        entries.extend(load_entries_from_json(args.entries))
        sources_used.append(f"json:{args.entries}")

    if args.git_log or args.entries is None:
        entries.extend(
            collect_entries_from_git(
                repo_root=repo_root,
                from_ref=args.from_ref,
                to_ref=args.to_ref,
            )
        )
        sources_used.append(f"git:{args.from_ref or '<root>'}..{args.to_ref}")

    section_md = render_section(args.version, entries, release_date=release_date)

    wrote_file = False
    if args.write and not args.dry_run:
        existing = changelog_path.read_text(encoding="utf-8") if changelog_path.is_file() else None
        updated = upsert_changelog_section(existing, section_md, args.version)
        changelog_path.parent.mkdir(parents=True, exist_ok=True)
        changelog_path.write_text(updated, encoding="utf-8")
        wrote_file = True
    else:
        sys.stdout.write(section_md)

    by_category: dict[str, int] = {cat: 0 for cat in CATEGORIES}
    for e in entries:
        by_category[e.category if e.category in by_category else "Changed"] += 1

    summary: dict[str, Any] = {
        "version": args.version,
        "date": release_date,
        "sources": sources_used,
        "total_entries": len(entries),
        "by_category": by_category,
        "changelog_path": str(changelog_path),
        "wrote_file": wrote_file,
        "dry_run": args.dry_run or not args.write,
    }
    if args.json_out:
        args.json_out.parent.mkdir(parents=True, exist_ok=True)
        args.json_out.write_text(json.dumps(summary, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")

    return 0


if __name__ == "__main__":
    raise SystemExit(main())
