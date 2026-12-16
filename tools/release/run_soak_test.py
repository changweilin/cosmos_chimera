#!/usr/bin/env python3
"""2-4 hour Soak Test runner and report analyzer for COSMIMERA (P7-12).

Supports two modes:
1. Live execution (requires Unity Editor): invokes Unity batchmode PlayMode for
   `LongRunningSoakTests` with configurable `COSMIMERA_SOAK_MINUTES` (default 120,
   typical 120-240 for full soak, or `--smoke` for 3-cycle quick verification).
2. `--analyze-only <soak-report.json>`: pure Python report verification & Markdown
   trend summary generation (zero Unity dependency; used in CI & pytest).
"""

from __future__ import annotations

import argparse
import json
import os
import subprocess
import sys
from pathlib import Path
from typing import Any

DEFAULT_UNITY_WINDOWS = Path(r"C:\Program Files\Unity\Hub\Editor\6000.3.28f1\Editor\Unity.exe")


def load_report(path: Path) -> dict[str, Any]:
    data = json.loads(path.read_text(encoding="utf-8"))
    if not isinstance(data, dict) or "verdict" not in data or "samples" not in data:
        raise ValueError(f"Invalid soak report structure: {path}")
    return data


def render_markdown_summary(report: dict[str, Any]) -> str:
    verdict = report["verdict"]
    samples = report.get("samples", [])
    status = "PASS" if verdict.get("passed") else "FAIL"
    baseline_mb = verdict.get("baseline_allocated_bytes", 0) / (1024.0 * 1024.0)
    final_mb = verdict.get("final_allocated_bytes", 0) / (1024.0 * 1024.0)
    peak_mb = verdict.get("peak_allocated_bytes", 0) / (1024.0 * 1024.0)
    elapsed_min = verdict.get("total_elapsed_seconds", 0.0) / 60.0

    lines = [
        f"## P7-12 Soak Test Summary — **{status}**",
        "",
        "| Metric | Value |",
        "|---|---|",
        f"| Cycles (evaluated / total) | {verdict.get('evaluated_sample_count', 0)} / {verdict.get('sample_count', len(samples))} |",
        f"| Duration | {elapsed_min:.2f} min ({verdict.get('total_elapsed_seconds', 0.0):.1f} s) |",
        f"| Allocated Memory (baseline / final / peak) | {baseline_mb:.1f} MB / {final_mb:.1f} MB / {peak_mb:.1f} MB ({verdict.get('peak_to_baseline_ratio', 1.0):.2f}x) |",
        f"| Allocated Slope | {verdict.get('allocated_slope_mb_per_cycle', 0.0):.2f} MB/cycle ({verdict.get('allocated_slope_mb_per_hour', 0.0):.2f} MB/hr) |",
        f"| Live Mesh Slope | {verdict.get('mesh_slope_per_cycle', 0.0):.2f} / cycle |",
        f"| Live Texture Slope | {verdict.get('texture_slope_per_cycle', 0.0):.2f} / cycle |",
        f"| Live Material Slope | {verdict.get('material_slope_per_cycle', 0.0):.2f} / cycle |",
        f"| Leaked PlayableGraphs | {verdict.get('total_leaked_playable_graphs', 0)} |",
        f"| NativeArray Leak Logs | {verdict.get('total_native_leak_logs', 0)} |",
        "",
    ]

    reasons = verdict.get("failure_reasons") or []
    if reasons:
        lines.append("### Failure Reasons")
        for r in reasons:
            lines.append(f"- {r}")
        lines.append("")

    return "\n".join(lines)


def analyze_report(report_path: Path, md_out: Path | None = None) -> int:
    report = load_report(report_path)
    summary = render_markdown_summary(report)
    if md_out is not None:
        md_out.parent.mkdir(parents=True, exist_ok=True)
        md_out.write_text(summary, encoding="utf-8")
    print(summary)
    return 0 if report["verdict"].get("passed") is True else 1


def run_unity_soak(
    project_path: Path,
    unity_bin: str,
    minutes: float,
    smoke: bool,
    report_dir: Path,
    results_xml: Path,
    log_file: Path,
) -> int:
    report_dir.mkdir(parents=True, exist_ok=True)
    results_xml.parent.mkdir(parents=True, exist_ok=True)
    log_file.parent.mkdir(parents=True, exist_ok=True)

    test_filter = (
        "Cosmimera.Bootstrap.Tests.LongRunningSoakTests.P7_12_soak_short_cross_planet_dungeon_combat_releases_resources"
        if smoke
        else "Cosmimera.Bootstrap.Tests.LongRunningSoakTests.P7_12_soak_long_running_2_to_4_hours_cross_planet_dungeon_combat"
    )

    env = os.environ.copy()
    env["COSMIMERA_SOAK_MINUTES"] = f"{minutes:g}"
    env["COSMIMERA_SOAK_REPORT_DIR"] = str(report_dir.resolve())

    prefix = "smoke" if smoke else "soak"
    (report_dir / f"{prefix}-report.json").unlink(missing_ok=True)
    (report_dir / f"{prefix}-samples.csv").unlink(missing_ok=True)

    cmd = [
        unity_bin,
        "-batchmode",
        "-nographics",
        "-projectPath",
        str(project_path.resolve()),
        "-runTests",
        "-testPlatform",
        "PlayMode",
        "-testFilter",
        test_filter,
        "-releaseCodeOptimization",
        "-testResults",
        str(results_xml.resolve()),
        "-logFile",
        str(log_file.resolve()),
    ]
    proc = subprocess.run(cmd, env=env, check=False)
    return proc.returncode


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description="Run or analyze COSMIMERA P7-12 Soak Test")
    parser.add_argument("--analyze-only", type=Path, default=None, help="Analyze an existing soak-report.json without launching Unity")
    parser.add_argument("--md-out", type=Path, default=None, help="Write Markdown trend summary to this path")
    parser.add_argument("--project-path", type=Path, default=Path("."), help="Unity project path")
    parser.add_argument("--unity", type=str, default=str(DEFAULT_UNITY_WINDOWS), help="Path to Unity executable")
    parser.add_argument("--minutes", type=float, default=120.0, help="Soak duration in minutes (120-240 for full soak)")
    parser.add_argument("--smoke", action="store_true", help="Run the fast 3-cycle smoke soak test instead of 2-4h")
    parser.add_argument("--report-dir", type=Path, default=Path("Logs/soak"), help="Directory for soak JSON/CSV reports")
    parser.add_argument("--results-xml", type=Path, default=Path("Logs/soak/playmode-soak.xml"), help="NUnit XML path")
    parser.add_argument("--log-file", type=Path, default=Path("Logs/soak/unity-soak.log"), help="Unity log path")
    args = parser.parse_args(argv)

    if args.analyze_only is not None:
        return analyze_report(args.analyze_only, args.md_out)

    if args.minutes <= 0:
        raise ValueError("--minutes must be > 0")

    rc = run_unity_soak(
        project_path=args.project_path,
        unity_bin=args.unity,
        minutes=args.minutes,
        smoke=args.smoke,
        report_dir=args.report_dir,
        results_xml=args.results_xml,
        log_file=args.log_file,
    )

    prefix = "smoke" if args.smoke else "soak"
    report_json = args.report_dir / f"{prefix}-report.json"
    if report_json.is_file():
        analyze_rc = analyze_report(report_json, args.md_out)
        return rc if rc != 0 else analyze_rc
    return rc


if __name__ == "__main__":
    raise SystemExit(main())
