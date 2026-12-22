#!/usr/bin/env python3
"""Run a host and five independent clients for eliminated-Player spectating E2E."""

from __future__ import annotations

import argparse
import os
import signal
import shutil
import subprocess
import sys
import time
from pathlib import Path

TEST_SCENE = "res://scenes/tests/spectator_reconnect_integration_test.tscn"
STARTUP_TIMEOUT_SECONDS = 35
SCENARIO_TIMEOUT_SECONDS = 150
CLIENT_ROLES = (
    "target-disconnect",
    "ally-a1",
    "victim",
    "ally-a2",
    "target-death",
)
SCREENSHOTS = (
    "01-victim-reconnected-spectating.png",
    "02-target-disconnect-reassigned.png",
    "03-no-living-teammate-waiting.png",
    "04-teammate-returned-camera-restored.png",
)


def read_log(path: Path) -> str:
    try:
        return path.read_text(encoding="utf-8", errors="replace")
    except FileNotFoundError:
        return ""


def wait_for_log_marker(
    process: subprocess.Popen[bytes],
    log_path: Path,
    marker: str,
    timeout_seconds: int,
) -> None:
    deadline = time.monotonic() + timeout_seconds
    while time.monotonic() < deadline:
        if marker in read_log(log_path):
            return
        if process.poll() is not None:
            raise RuntimeError(
                f"{log_path.name} exited with code {process.returncode} before {marker}."
            )
        time.sleep(0.1)
    raise TimeoutError(f"Timed out waiting for {marker} in {log_path.name}.")


def stop_process(process: subprocess.Popen[bytes] | None) -> None:
    if process is None or process.poll() is not None:
        return
    process.terminate()
    try:
        process.wait(timeout=5)
    except subprocess.TimeoutExpired:
        process.kill()
        process.wait(timeout=5)


def launch_process(
    godot: str,
    project_root: Path,
    scene: str,
    role: str,
    state_dir: Path,
    artifact_dir: Path,
    log_path: Path,
    rendered: bool,
) -> subprocess.Popen[bytes]:
    command = [godot]
    if not rendered:
        command.append("--headless")
    else:
        command.extend(
            [
                "--rendering-method",
                "gl_compatibility",
                "--audio-driver",
                "Dummy",
                "--resolution",
                "1280x720",
            ]
        )
    command.extend(
        [
            "--path",
            str(project_root),
            scene,
            "--",
            f"--role={role}",
            f"--state-dir={state_dir}",
            f"--artifact-dir={artifact_dir}",
        ]
    )
    with log_path.open("wb") as output:
        return subprocess.Popen(
            command,
            stdout=output,
            stderr=subprocess.STDOUT,
            cwd=project_root,
        )


def print_all_logs(logs: dict[str, Path], stream) -> None:
    for role, path in logs.items():
        print(f"--- {role} log ({path.name}) ---", file=stream)
        print(read_log(path), file=stream)


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--godot", default="godot", help="Godot executable")
    args = parser.parse_args()

    godot = shutil.which(args.godot)
    if godot is None:
        print(f"Godot executable not found: {args.godot}", file=sys.stderr)
        return 2

    project_root = Path(__file__).resolve().parents[1]
    artifact_value = os.environ.get("ONLINEGAME_SPECTATOR_ARTIFACT_DIR", "").strip()
    if not artifact_value:
        print(
            "ONLINEGAME_SPECTATOR_ARTIFACT_DIR must point to the artifact output directory.",
            file=sys.stderr,
        )
        return 2

    artifact_dir = Path(artifact_value).resolve()
    artifact_dir.mkdir(parents=True, exist_ok=True)
    state_dir = artifact_dir / "state"
    state_dir.mkdir(parents=True, exist_ok=True)

    processes: dict[str, subprocess.Popen[bytes]] = {}
    logs = {role: artifact_dir / f"{role}.log" for role in ("host", *CLIENT_ROLES)}

    def handle_termination(signum, _frame) -> None:
        for process in reversed(list(processes.values())):
            stop_process(process)
        raise SystemExit(128 + signum)

    signal.signal(signal.SIGTERM, handle_termination)
    signal.signal(signal.SIGINT, handle_termination)

    try:
        processes["host"] = launch_process(
            godot,
            project_root,
            TEST_SCENE,
            "host",
            state_dir,
            artifact_dir,
            logs["host"],
            rendered=False,
        )
        wait_for_log_marker(
            processes["host"],
            logs["host"],
            "SPECTATOR_E2E_HOST_READY",
            STARTUP_TIMEOUT_SECONDS,
        )

        for role in CLIENT_ROLES:
            processes[role] = launch_process(
                godot,
                project_root,
                TEST_SCENE,
                role,
                state_dir,
                artifact_dir,
                logs[role],
                rendered=(role == "victim"),
            )
            wait_for_log_marker(
                processes[role],
                logs[role],
                f"SPECTATOR_E2E_CLIENT_JOINED role={role}",
                STARTUP_TIMEOUT_SECONDS,
            )

        deadline = time.monotonic() + SCENARIO_TIMEOUT_SECONDS
        while time.monotonic() < deadline:
            failed = {
                role: process.returncode
                for role, process in processes.items()
                if process.poll() not in (None, 0)
            }
            if failed:
                raise RuntimeError(f"Godot processes exited unsuccessfully: {failed}")
            if all(process.poll() == 0 for process in processes.values()):
                break
            time.sleep(0.2)
        else:
            statuses = {role: process.poll() for role, process in processes.items()}
            raise TimeoutError(f"Spectator E2E exceeded {SCENARIO_TIMEOUT_SECONDS}s: {statuses}")

        missing = [name for name in SCREENSHOTS if not (artifact_dir / name).is_file()]
        if missing:
            raise RuntimeError(f"Required rendered screenshots are missing: {missing}")
        for name in SCREENSHOTS:
            if (artifact_dir / name).stat().st_size < 1_024:
                raise RuntimeError(f"Rendered screenshot is unexpectedly small: {name}")

        summary = artifact_dir / "scenario-summary.txt"
        if not summary.is_file() or "RESULT PASS:" not in read_log(summary):
            raise RuntimeError("The Host did not write a successful scenario summary.")

        required_log_markers = (
            "SPECTATOR_E2E_VICTIM_RESERVED",
            "SPECTATOR_E2E_VICTIM_RESUMED",
            "INPUT_GUARD movement_rpc_attempted=true",
        )
        host_output = read_log(logs["host"])
        missing_markers = [marker for marker in required_log_markers if marker not in host_output]
        if missing_markers:
            raise RuntimeError(f"Host log is missing required evidence markers: {missing_markers}")

        print("PASS: six separate Godot processes completed spectator reconnect E2E.")
        print(f"Artifact directory: {artifact_dir}")
        print_all_logs(logs, sys.stdout)
        return 0
    except Exception as error:
        (artifact_dir / "runner-failure.txt").write_text(
            f"{type(error).__name__}: {error}\n",
            encoding="utf-8",
        )
        print(f"FAIL: {type(error).__name__}: {error}", file=sys.stderr)
        print_all_logs(logs, sys.stderr)
        return 1
    finally:
        for process in reversed(list(processes.values())):
            stop_process(process)


if __name__ == "__main__":
    raise SystemExit(main())
