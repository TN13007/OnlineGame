#!/usr/bin/env python3
"""Run separate-process multiplayer scenarios for OnlineGame."""

from __future__ import annotations

import argparse
import shutil
import subprocess
import sys
import tempfile
import time
from pathlib import Path


MATCH_SCENE = "res://scenes/tests/network_peer_integration_test.tscn"
SPECTATING_SCENE = "res://scenes/tests/spectating_e2e_test.tscn"
STARTUP_TIMEOUT_SECONDS = 25
MATCH_TIMEOUT_SECONDS = 45
SPECTATING_CLIENT_COUNT = 5
SPECTATING_TIMEOUT_SECONDS = 120


def read_log(path: Path) -> str:
    try:
        return path.read_text(encoding="utf-8", errors="replace")
    except FileNotFoundError:
        return ""


def wait_for_marker(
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
                f"Godot process exited with code {process.returncode} before {marker}."
            )
        time.sleep(0.1)

    raise TimeoutError(f"Timed out waiting for {marker}.")


def stop_process(process: subprocess.Popen[bytes] | None) -> None:
    if process is None or process.poll() is not None:
        return

    process.terminate()
    try:
        process.wait(timeout=5)
    except subprocess.TimeoutExpired:
        process.kill()
        process.wait(timeout=5)


def run_match(godot: str, project_root: Path) -> int:
    host_process = None
    client_process = None

    with tempfile.TemporaryDirectory(prefix="onlinegame-multiplayer-test-") as temp_dir:
        temp_path = Path(temp_dir)
        host_log = temp_path / "host.log"
        client_log = temp_path / "client.log"
        client_ready = temp_path / "client-ready"

        common_command = [
            godot,
            "--headless",
            "--path",
            str(project_root),
            MATCH_SCENE,
            "--",
        ]

        try:
            with host_log.open("w", encoding="utf-8") as output:
                host_process = subprocess.Popen(
                    common_command + ["--role=host", f"--ready-file={client_ready}"],
                    stdout=output,
                    stderr=subprocess.STDOUT,
                )

            wait_for_marker(
                host_process,
                host_log,
                "E2E_HOST_READY",
                STARTUP_TIMEOUT_SECONDS,
            )

            with client_log.open("w", encoding="utf-8") as output:
                client_process = subprocess.Popen(
                    common_command + ["--role=client", f"--ready-file={client_ready}"],
                    stdout=output,
                    stderr=subprocess.STDOUT,
                )

            deadline = time.monotonic() + MATCH_TIMEOUT_SECONDS
            while time.monotonic() < deadline:
                if host_process.poll() not in (None, 0):
                    raise RuntimeError(
                        f"Host process failed with exit code {host_process.returncode}."
                    )
                if client_process.poll() not in (None, 0):
                    raise RuntimeError(
                        f"Client process failed with exit code {client_process.returncode}."
                    )
                if host_process.poll() == 0 and client_process.poll() == 0:
                    host_output = read_log(host_log)
                    client_output = read_log(client_log)
                    invalid_camera_error = 'Condition "!enabled || !is_inside_tree()" is true.'
                    for role, output in (("host", host_output), ("client", client_output)):
                        if invalid_camera_error in output:
                            raise RuntimeError(
                                f"{role} reported Camera2D.MakeCurrent during node teardown."
                            )
                    print("PASS: host and client completed the separate-process scenario.")
                    print("--- Host log ---")
                    print(host_output)
                    print("--- Client log ---")
                    print(client_output)
                    return 0
                time.sleep(0.1)

            raise TimeoutError(
                f"Match scenario exceeded {MATCH_TIMEOUT_SECONDS} seconds "
                f"(host={host_process.poll()}, client={client_process.poll()})."
            )
        except Exception as error:
            print(f"FAIL: {error}", file=sys.stderr)
            print("--- Host log ---", file=sys.stderr)
            print(read_log(host_log), file=sys.stderr)
            print("--- Client log ---", file=sys.stderr)
            print(read_log(client_log), file=sys.stderr)
            return 1
        finally:
            stop_process(client_process)
            stop_process(host_process)


def run_spectating(godot: str, project_root: Path) -> int:
    """Run one Host and five Clients through a real ENet session."""
    processes: dict[str, subprocess.Popen[bytes]] = {}

    with tempfile.TemporaryDirectory(prefix="onlinegame-spectating-test-") as temp_dir:
        temp_path = Path(temp_dir)

        def start(name: str, arguments: list[str]) -> None:
            log_path = temp_path / f"{name}.log"
            with log_path.open("w", encoding="utf-8") as output:
                processes[name] = subprocess.Popen(
                    [
                        godot,
                        "--headless",
                        "--path",
                        str(project_root),
                        SPECTATING_SCENE,
                        "--",
                    ]
                    + arguments
                    + [f"--directory={temp_path}"],
                    stdout=output,
                    stderr=subprocess.STDOUT,
                )

        def print_logs(stream) -> None:
            for name in processes:
                print(f"--- {name} log ---", file=stream)
                print(read_log(temp_path / f"{name}.log"), file=stream)

        try:
            start("host", ["--role=host"])
            wait_for_marker(
                processes["host"],
                temp_path / "host.log",
                "E2E_HOST_READY",
                STARTUP_TIMEOUT_SECONDS,
            )

            for index in range(SPECTATING_CLIENT_COUNT):
                start(f"client-{index}", ["--role=client", f"--index={index}"])

            deadline = time.monotonic() + SPECTATING_TIMEOUT_SECONDS
            while time.monotonic() < deadline:
                exit_codes = {name: process.poll() for name, process in processes.items()}
                failed = {
                    name: code
                    for name, code in exit_codes.items()
                    if code not in (None, 0)
                }
                if failed:
                    raise RuntimeError(f"Spectating processes failed: {failed}.")

                if len(exit_codes) == SPECTATING_CLIENT_COUNT + 1 and all(
                    code == 0 for code in exit_codes.values()
                ):
                    print("PASS: six-process spectating scenario.")
                    print_logs(sys.stdout)
                    return 0

                time.sleep(0.1)

            raise TimeoutError(
                f"Spectating scenario exceeded {SPECTATING_TIMEOUT_SECONDS} seconds."
            )
        except Exception as error:
            print(f"FAIL: {error}", file=sys.stderr)
            print_logs(sys.stderr)
            return 1
        finally:
            for process in processes.values():
                stop_process(process)


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--godot", default="godot", help="Godot executable")
    parser.add_argument(
        "--scenario",
        choices=("match", "spectating", "all"),
        default="match",
        help="Scenario to run; the default preserves the existing Match-only behavior.",
    )
    args = parser.parse_args()

    godot = shutil.which(args.godot)
    if godot is None:
        print(f"Godot executable not found: {args.godot}", file=sys.stderr)
        return 2

    project_root = Path(__file__).resolve().parents[1]
    if args.scenario == "spectating":
        return run_spectating(godot, project_root)

    match_exit_code = run_match(godot, project_root)
    if match_exit_code != 0 or args.scenario == "match":
        return match_exit_code

    return run_spectating(godot, project_root)


if __name__ == "__main__":
    raise SystemExit(main())
