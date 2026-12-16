#!/usr/bin/env python3
"""Pytest suite for P7-05 / P7-12 release packaging and soak report tooling."""

from __future__ import annotations

import hashlib
import json
import sys
import zipfile
from pathlib import Path

import pytest

REPO_ROOT = Path(__file__).resolve().parent.parent.parent
RELEASE_DIR = REPO_ROOT / "tools" / "release"
if str(RELEASE_DIR) not in sys.path:
    sys.path.insert(0, str(RELEASE_DIR))

import package_release  # noqa: E402
import run_soak_test  # noqa: E402
import yaml  # noqa: E402


def _make_win64_build(root: Path) -> Path:
    build = root / "build_win64"
    build.mkdir(parents=True)
    (build / "Cosmimera.exe").write_bytes(b"MZ-fake-win64-client")
    (build / "UnityPlayer.dll").write_bytes(b"fake-unity-player")
    data = build / "Cosmimera_Data"
    data.mkdir()
    (data / "globalgamemanagers").write_bytes(b"ggm")
    # _DoNotShip must be stripped automatically
    donotship = build / "Cosmimera_BurstDebugInformation_DoNotShip"
    donotship.mkdir()
    (donotship / "symbols.pdb").write_bytes(b"debug-symbols")
    return build


def _make_linux_server_build(root: Path) -> Path:
    build = root / "build_linux_server"
    build.mkdir(parents=True)
    (build / "CosmimeraServer.x86_64").write_bytes(b"\x7fELF-fake-linux-server")
    data = build / "CosmimeraServer_Data"
    data.mkdir()
    (data / "boot.config").write_text("headless=1\n", encoding="utf-8")
    return build


def test_package_win64_client_strips_donotship_and_verifies_checksums(tmp_path: Path) -> None:
    build = _make_win64_build(tmp_path)
    out = tmp_path / "dist"

    archive = package_release.package_release(
        build_dir=build,
        output_dir=out,
        target="win64-client",
        version="v1.2.3",
        repo_root=REPO_ROOT,
    )

    assert archive == out / "COSMIMERA-1.2.3-win64.zip"
    assert archive.is_file()
    checksum_file = out / "COSMIMERA-1.2.3-win64.zip.sha256"
    assert checksum_file.is_file()

    expected_digest = hashlib.sha256(archive.read_bytes()).hexdigest()
    assert checksum_file.read_text(encoding="utf-8").strip() == f"{expected_digest}  {archive.name}"

    with zipfile.ZipFile(archive, "r") as zf:
        names = set(zf.namelist())
        assert "COSMIMERA-1.2.3-win64/Cosmimera.exe" in names
        assert "COSMIMERA-1.2.3-win64/build-info.json" in names
        assert "COSMIMERA-1.2.3-win64/SHA256SUMS.txt" in names
        assert not any("_DoNotShip" in n for n in names)

        info = json.loads(zf.read("COSMIMERA-1.2.3-win64/build-info.json").decode("utf-8"))
        assert info["version"] == "1.2.3"
        assert info["target"] == "win64-client"
        assert info["kind"] == "client"


def test_package_linux_server_includes_ops_scripts(tmp_path: Path) -> None:
    build = _make_linux_server_build(tmp_path)
    out = tmp_path / "dist"

    archive = package_release.package_release(
        build_dir=build,
        output_dir=out,
        target="linux64-server",
        version="0.1.0",
        repo_root=REPO_ROOT,
    )

    with zipfile.ZipFile(archive, "r") as zf:
        names = set(zf.namelist())
        assert "COSMIMERA-0.1.0-linux64-server/CosmimeraServer.x86_64" in names
        assert "COSMIMERA-0.1.0-linux64-server/server.cfg.example" in names
        assert "COSMIMERA-0.1.0-linux64-server/run-linux-server.sh" in names


def test_package_refuses_overwrite_without_flag(tmp_path: Path) -> None:
    build = _make_win64_build(tmp_path)
    out = tmp_path / "dist"

    package_release.package_release(build, out, "win64-client", "0.1.0")
    with pytest.raises(FileExistsError):
        package_release.package_release(build, out, "win64-client", "0.1.0")

    # Overwrite succeeds when explicitly requested
    archive = package_release.package_release(build, out, "win64-client", "0.1.0", overwrite=True)
    assert archive.is_file()


def test_package_rejects_missing_executable(tmp_path: Path) -> None:
    build = tmp_path / "empty_build"
    build.mkdir()
    (build / "readme.txt").write_text("no exe here\n", encoding="utf-8")

    with pytest.raises(ValueError, match="Missing required executable"):
        package_release.package_release(build, tmp_path / "dist", "win64-client", "0.1.0")


def test_package_rejects_invalid_semver(tmp_path: Path) -> None:
    build = _make_win64_build(tmp_path)
    with pytest.raises(ValueError, match="Invalid SemVer"):
        package_release.package_release(build, tmp_path / "dist", "win64-client", "not-a-version")


def test_run_soak_test_analyze_pass_and_fail(tmp_path: Path) -> None:
    pass_report = tmp_path / "pass.json"
    pass_report.write_text(
        json.dumps(
            {
                "schema_version": 1,
                "verdict": {
                    "passed": True,
                    "sample_count": 10,
                    "evaluated_sample_count": 8,
                    "total_elapsed_seconds": 7200.0,
                    "baseline_allocated_bytes": 256 * 1024 * 1024,
                    "final_allocated_bytes": 260 * 1024 * 1024,
                    "peak_allocated_bytes": 270 * 1024 * 1024,
                    "peak_to_baseline_ratio": 1.05,
                    "allocated_slope_mb_per_hour": 2.0,
                    "allocated_slope_mb_per_cycle": 0.4,
                    "mesh_slope_per_cycle": 0.0,
                    "texture_slope_per_cycle": 0.0,
                    "material_slope_per_cycle": 0.0,
                    "total_leaked_playable_graphs": 0,
                    "total_native_leak_logs": 0,
                    "failure_reasons": [],
                },
                "samples": [],
            }
        ),
        encoding="utf-8",
    )
    md_out = tmp_path / "pass.md"
    assert run_soak_test.main(["--analyze-only", str(pass_report), "--md-out", str(md_out)]) == 0
    md_text = md_out.read_text(encoding="utf-8")
    assert "PASS" in md_text
    assert "120.00 min" in md_text

    fail_report = tmp_path / "fail.json"
    fail_report.write_text(
        json.dumps(
            {
                "schema_version": 1,
                "verdict": {
                    "passed": False,
                    "sample_count": 6,
                    "evaluated_sample_count": 4,
                    "total_elapsed_seconds": 3600.0,
                    "baseline_allocated_bytes": 200 * 1024 * 1024,
                    "final_allocated_bytes": 380 * 1024 * 1024,
                    "peak_allocated_bytes": 380 * 1024 * 1024,
                    "peak_to_baseline_ratio": 1.9,
                    "allocated_slope_mb_per_hour": 180.0,
                    "allocated_slope_mb_per_cycle": 45.0,
                    "mesh_slope_per_cycle": 12.0,
                    "texture_slope_per_cycle": 0.0,
                    "material_slope_per_cycle": 0.0,
                    "total_leaked_playable_graphs": 0,
                    "total_native_leak_logs": 1,
                    "failure_reasons": ["Detected 1 NativeArray/NativeContainer leak log(s)"],
                },
                "samples": [],
            }
        ),
        encoding="utf-8",
    )
    assert run_soak_test.main(["--analyze-only", str(fail_report)]) == 1


def test_ci_workflow_wires_p7_05_and_p7_12_jobs() -> None:
    ci_path = REPO_ROOT / ".github" / "workflows" / "ci.yml"
    data = yaml.safe_load(ci_path.read_text(encoding="utf-8"))
    jobs = data["jobs"]

    assert "nightly-playmode-tests" in jobs
    assert "windows-client-build" in jobs
    assert "nightly-dedicated-server-build" in jobs
    assert "soak-test" in jobs
    assert "release-preflight" in jobs

    playmode_steps = json.dumps(jobs["nightly-playmode-tests"]["steps"])
    assert "!Soak" in playmode_steps

    win_steps = json.dumps(jobs["windows-client-build"]["steps"])
    assert "StandaloneWindows64" in win_steps
    assert "ReleaseBuild.BuildWindowsClientForCi" in win_steps
    assert "package_release.py" in win_steps

    srv_steps = json.dumps(jobs["nightly-dedicated-server-build"]["steps"])
    assert "ReleaseBuild.BuildDedicatedServerLinux" in srv_steps
    assert "package_release.py" in srv_steps

    soak_steps = json.dumps(jobs["soak-test"]["steps"])
    assert "LongRunningSoakTests" in soak_steps
    assert "run_soak_test.py" in soak_steps

