#!/usr/bin/env python3
"""Run a real host and client in separate headless Godot processes."""

from __future__ import annotations

import argparse
import shutil
import subprocess
import sys
import tempfile
import time
from pathlib import Path


TEST_SCENE = "res://scenes/tests/network_peer_integration_test.tscn"
STARTUP_TIMEOUT_SECONDS = 25
SCENARIO_TIMEOUT_SECONDS = 45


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


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--godot", default="godot", help="Godot executable")
    args = parser.parse_args()

    godot = shutil.which(args.godot)
    if godot is None:
        print(f"Godot executable not found: {args.godot}", file=sys.stderr)
        return 2

    project_root = Path(__file__).resolve().parents[1]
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
            TEST_SCENE,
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

            deadline = time.monotonic() + SCENARIO_TIMEOUT_SECONDS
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
                f"Scenario exceeded {SCENARIO_TIMEOUT_SECONDS} seconds "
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


if __name__ == "__main__":
    raise SystemExit(main())
