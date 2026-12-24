#!/usr/bin/env python3
"""Run real ENet Host capacity profiles with independent Godot Client processes."""

from __future__ import annotations

import argparse
from datetime import datetime, timezone
import json
import os
import platform
import shutil
import subprocess
import sys
import tempfile
import time
from pathlib import Path
from typing import Any


TEST_SCENE = "res://scenes/tests/host_capacity_performance_test.tscn"
STARTUP_TIMEOUT_SECONDS = 60
CLIENT_ADMISSION_TIMEOUT_SECONDS = 120
MATCH_START_TIMEOUT_SECONDS = 120
SCENARIO_TIMEOUT_SECONDS = 360
PROCESS_EXIT_TIMEOUT_SECONDS = 60

SCENARIOS: dict[str, dict[str, int]] = {
    "1v1": {"players": 2, "spectators": 0},
    "max": {"players": 12, "spectators": 6},
}


def read_text(path: Path) -> str:
    try:
        return path.read_text(encoding="utf-8", errors="replace")
    except FileNotFoundError:
        return ""


def write_marker(directory: Path, name: str) -> None:
    (directory / name).write_text("ready", encoding="utf-8")


def stop_process(process: subprocess.Popen[bytes] | None) -> None:
    if process is None or process.poll() is not None:
        return
    process.terminate()
    try:
        process.wait(timeout=5)
    except subprocess.TimeoutExpired:
        process.kill()
        process.wait(timeout=5)


def stop_all(processes: list[subprocess.Popen[bytes]]) -> None:
    for process in reversed(processes):
        stop_process(process)


def apply_affinity(process: subprocess.Popen[bytes], cpu_id: int | None) -> dict[str, Any]:
    result: dict[str, Any] = {
        "pid": process.pid,
        "requestedCpuIds": [] if cpu_id is None else [cpu_id],
        "applied": False,
        "actualCpuIds": None,
    }
    if cpu_id is None or not hasattr(os, "sched_setaffinity"):
        return result

    try:
        os.sched_setaffinity(process.pid, {cpu_id})
        result["applied"] = True
        result["actualCpuIds"] = sorted(os.sched_getaffinity(process.pid))
    except (OSError, ProcessLookupError) as error:
        result["error"] = str(error)
        try:
            result["actualCpuIds"] = sorted(os.sched_getaffinity(process.pid))
        except OSError:
            pass
    return result


def available_cpu_ids() -> list[int]:
    if hasattr(os, "sched_getaffinity"):
        try:
            return sorted(os.sched_getaffinity(0))
        except OSError:
            pass
    return list(range(os.cpu_count() or 1))


def wait_for_file(
    path: Path,
    processes: list[subprocess.Popen[bytes]],
    timeout_seconds: int,
    description: str,
) -> None:
    deadline = time.monotonic() + timeout_seconds
    while time.monotonic() < deadline:
        if path.exists():
            return
        for process in processes:
            if process.poll() is not None:
                raise RuntimeError(
                    f"Process {process.pid} exited with code {process.returncode} "
                    f"before {description}."
                )
        time.sleep(0.1)
    raise TimeoutError(f"Timed out waiting for {description} ({timeout_seconds}s).")


def wait_for_processes(
    processes: list[subprocess.Popen[bytes]],
    timeout_seconds: int,
    description: str,
) -> None:
    deadline = time.monotonic() + timeout_seconds
    while time.monotonic() < deadline:
        pending = [process for process in processes if process.poll() is None]
        if not pending:
            failures = [
                (process.pid, process.returncode)
                for process in processes
                if process.returncode != 0
            ]
            if failures:
                raise RuntimeError(f"{description} had non-zero exits: {failures}.")
            return
        time.sleep(0.1)
    raise TimeoutError(
        f"Timed out waiting for {description}; still running PIDs: "
        f"{[process.pid for process in processes if process.poll() is None]}."
    )


def launch_godot(
    godot: str,
    project_root: Path,
    role: str,
    arguments: list[str],
    log_path: Path,
    max_fps: int | None,
) -> tuple[subprocess.Popen[bytes], Any]:
    command = [godot, "--headless", "--disable-vsync"]
    if max_fps is not None:
        command.extend(["--max-fps", str(max_fps)])
    command.extend(["--path", str(project_root), TEST_SCENE, "--"])
    command.extend([f"--role={role}", *arguments])

    output = log_path.open("wb")
    try:
        process = subprocess.Popen(
            command,
            cwd=project_root,
            stdout=output,
            stderr=subprocess.STDOUT,
            start_new_session=True,
        )
    except Exception:
        output.close()
        raise
    return process, output


def run_scenario(
    scenario_name: str,
    godot: str,
    project_root: Path,
    commit: str,
) -> dict[str, Any]:
    specification = SCENARIOS[scenario_name]
    expected_players = specification["players"]
    expected_spectators = specification["spectators"]
    player_clients = expected_players - 1
    remote_clients = player_clients + expected_spectators
    cpu_ids = available_cpu_ids()
    host_cpu = cpu_ids[0] if cpu_ids else None
    client_cpu_ids = cpu_ids[1:] or cpu_ids

    processes: list[subprocess.Popen[bytes]] = []
    output_handles: list[Any] = []
    clients: list[dict[str, Any]] = []

    with tempfile.TemporaryDirectory(prefix=f"onlinegame-capacity-{scenario_name}-") as temp_dir:
        ready_dir = Path(temp_dir)
        host_log = ready_dir / "host.log"
        raw_report_path = ready_dir / "host-report.json"
        host_arguments = [
            f"--scenario={scenario_name}",
            f"--ready-dir={ready_dir}",
            f"--host-output={raw_report_path}",
            f"--expected-remote-clients={remote_clients}",
            f"--expected-players={expected_players}",
            f"--expected-spectators={expected_spectators}",
        ]

        try:
            host, host_output = launch_godot(
                godot,
                project_root,
                "host",
                host_arguments,
                host_log,
                max_fps=None,
            )
            processes.append(host)
            output_handles.append(host_output)
            host_affinity = apply_affinity(host, host_cpu)

            wait_for_file(
                ready_dir / "host-ready",
                [host],
                STARTUP_TIMEOUT_SECONDS,
                f"{scenario_name} Host becoming ready",
            )

            client_index = 0
            for participant_role, count in (
                ("Player", player_clients),
                ("Spectator", expected_spectators),
            ):
                for _ in range(count):
                    client_index += 1
                    client_id = f"{client_index:02d}"
                    client_log = ready_dir / f"client-{client_id}.log"
                    client_arguments = [
                        f"--scenario={scenario_name}",
                        f"--ready-dir={ready_dir}",
                        f"--client-id={client_id}",
                        f"--participant-role={participant_role}",
                        f"--expected-remote-clients={remote_clients}",
                        f"--expected-players={expected_players}",
                        f"--expected-spectators={expected_spectators}",
                    ]
                    client, client_output = launch_godot(
                        godot,
                        project_root,
                        "client",
                        client_arguments,
                        client_log,
                        max_fps=60,
                    )
                    processes.append(client)
                    output_handles.append(client_output)
                    cpu_id = client_cpu_ids[(client_index - 1) % len(client_cpu_ids)] if client_cpu_ids else None
                    affinity = apply_affinity(client, cpu_id)
                    clients.append({
                        "clientId": client_id,
                        "role": participant_role,
                        "pid": client.pid,
                        "affinity": affinity,
                    })

            for client in clients:
                wait_for_file(
                    ready_dir / f"client-admitted-{client['clientId']}",
                    processes,
                    CLIENT_ADMISSION_TIMEOUT_SECONDS,
                    f"Client {client['clientId']} joining as {client['role']}",
                )

            write_marker(ready_dir, "all-clients-ready")
            wait_for_file(
                ready_dir / "match-ready",
                processes,
                MATCH_START_TIMEOUT_SECONDS,
                f"{scenario_name} Host starting a full Match",
            )

            for client in clients:
                wait_for_file(
                    ready_dir / f"client-match-ready-{client['clientId']}",
                    processes,
                    MATCH_START_TIMEOUT_SECONDS,
                    f"Client {client['clientId']} receiving Match state",
                )

            write_marker(ready_dir, "measurement-start")
            wait_for_file(
                ready_dir / "host-report-ready",
                processes,
                SCENARIO_TIMEOUT_SECONDS,
                f"{scenario_name} Host completing warm-up and measurement",
            )

            if not raw_report_path.exists():
                raise RuntimeError(f"Host did not write its JSON report: {raw_report_path}")
            host_report = json.loads(raw_report_path.read_text(encoding="utf-8"))
            host_cpu_one_core = host_report["host"]["hostProcessCpuPercentOfOneLogicalCpu"]
            host_report["host"]["hostProcessCpuPercentOfAllocatedRunner"] = (
                host_cpu_one_core / max(1, len(cpu_ids))
            )
            write_marker(ready_dir, "scenario-finished")
            client_input_reports = []
            for client in clients:
                input_report_path = ready_dir / f"client-input-report-{client['clientId']}.json"
                wait_for_file(
                    input_report_path,
                    processes,
                    30,
                    f"Client {client['clientId']} movement input report",
                )
                input_report = json.loads(input_report_path.read_text(encoding="utf-8"))
                if client["role"] == "Player" and input_report.get("movementInputCount", 0) <= 0:
                    raise RuntimeError(
                        f"Client {client['clientId']} sent no real PlayerMovementNetwork input."
                    )
                client_input_reports.append(input_report)

            wait_for_file(
                ready_dir / f"client-done-{clients[-1]['clientId']}",
                processes,
                PROCESS_EXIT_TIMEOUT_SECONDS,
                "final Client cleaning up",
            )
            for client in clients[:-1]:
                wait_for_file(
                    ready_dir / f"client-done-{client['clientId']}",
                    processes,
                    PROCESS_EXIT_TIMEOUT_SECONDS,
                    f"Client {client['clientId']} cleaning up",
                )

            wait_for_processes(processes, PROCESS_EXIT_TIMEOUT_SECONDS, f"{scenario_name} Host/Clients")
            host_output_text = read_text(host_log)
            if "CAPACITY_PROFILE_PASS" not in host_output_text:
                raise RuntimeError(f"Host did not log its profile pass marker.\n{host_output_text}")

            return {
                **host_report,
                "clientMovementInputs": client_input_reports,
                "runner": {
                    "platform": platform.platform(),
                    "system": platform.system(),
                    "release": platform.release(),
                    "machine": platform.machine(),
                    "pythonVersion": platform.python_version(),
                    "logicalProcessorCount": os.cpu_count(),
                    "availableCpuIds": cpu_ids,
                    "hostAffinity": host_affinity,
                    "clientAffinities": clients,
                    "godotExecutable": godot,
                    "commit": commit,
                    "transport": "loopback ENet over 127.0.0.1; one independent Godot process per remote peer",
                    "targetPlayerMovementInputRateHz": 20,
                },
            }
        except Exception as error:
            print(f"FAIL: scenario={scenario_name}: {error}", file=sys.stderr)
            print("--- Host log ---", file=sys.stderr)
            print(read_text(host_log), file=sys.stderr)
            for client in clients:
                client_log = ready_dir / f"client-{client['clientId']}.log"
                output = read_text(client_log)
                if output:
                    print(f"--- Client {client['clientId']} log ---", file=sys.stderr)
                    print(output, file=sys.stderr)
            raise
        finally:
            stop_all(processes)
            for output in output_handles:
                output.close()


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--godot", default="godot", help="Godot executable")
    parser.add_argument(
        "--scenario",
        choices=("all", *SCENARIOS.keys()),
        default="all",
        help="Run 1v1, maximum capacity, or both sequentially.",
    )
    parser.add_argument(
        "--output",
        default="host-capacity-profile.json",
        help="Path for the combined versioned JSON report.",
    )
    args = parser.parse_args()

    godot = shutil.which(args.godot)
    if godot is None:
        print(f"Godot executable not found: {args.godot}", file=sys.stderr)
        return 2

    project_root = Path(__file__).resolve().parents[1]
    commit = (
        os.environ.get("ONLINEGAME_PROFILE_COMMIT")
        or os.environ.get("GITHUB_SHA")
        or "unknown"
    )
    scenario_names = list(SCENARIOS) if args.scenario == "all" else [args.scenario]

    try:
        results = [
            run_scenario(name, godot, project_root, commit)
            for name in scenario_names
        ]
        report = {
            "schemaVersion": 1,
            "generatedAtUtc": datetime.now(timezone.utc).isoformat(),
            "commit": commit,
            "scenarios": results,
            "limitations": [
                "Loopback CI ENet measures a real multi-process Host/Client session, not physical-network latency, NAT, packet loss across machines or Radmin VPN.",
                "ENet byte and UDP packet totals are Host-wide PopStatistic counters aggregated across all peers; they are not per-peer or complete Ethernet/IP wire measurements.",
                "Godot TIME_PROCESS/TIME_PHYSICS_PROCESS monitors report the maximum measured step in approximately one-second windows; per-frame percentiles come from ordered Node callback timing markers instead.",
                "Node callback timing markers measure the wall-clock span between the first and last normal Node _Process/_PhysicsProcess callbacks; they exclude PhysicsServer stepping, internal callbacks and other process thread groups.",
                "Host process CPU time is measured from System.Diagnostics.Process.TotalProcessorTime; CPU percentages are normalized against one logical CPU and the whole runner.",
                "Managed allocation includes the small measurement harness overhead and excludes native Godot allocations.",
            ],
        }
        output_path = Path(args.output).resolve()
        output_path.parent.mkdir(parents=True, exist_ok=True)
        output_path.write_text(json.dumps(report, indent=2), encoding="utf-8")
        print(f"PASS: Host capacity profile written to {output_path}")
        for result in results:
            host = result["host"]
            print(
                f"{result['scenario']}: players={result['expected']['players']} "
                f"spectators={result['expected']['spectators']} "
                f"physics_node_p95={host['physicsNodeCallbackTimeP95Ms']:.3f}ms "
                f"physics_ticks={host['actualPhysicsTicksPerSecond']:.1f}/"
                f"{host['targetPhysicsTicksPerSecond']}Hz "
                f"physics_callback_coverage={host['physicsNodeCallbackCoveragePercent']:.1f}% "
                f"process_node_p95={host['processNodeCallbackTimeP95Ms']:.3f}ms "
                f"godot_physics_peak={host['godotPhysicsMonitorReportedPeakMaxMs']:.3f}ms "
                f"cpu={host['hostProcessCpuPercentOfOneLogicalCpu']:.1f}% one-core/"
                f"{host['hostProcessCpuPercentOfAllocatedRunner']:.1f}% runner "
                f"sent={host['enetBytesSentPerSecond']:.0f} B/s "
                f"received={host['enetBytesReceivedPerSecond']:.0f} B/s "
                f"host_input={host['hostMovementInputRateHz']:.1f} Hz"
            )
            for client in result["clientMovementInputs"]:
                print(
                    f"  client {client['clientId']} role={client['role']} "
                    f"movement_inputs={client['movementInputCount']} "
                    f"rate={client['movementInputRateHz']:.1f} Hz"
                )
        return 0
    except Exception as error:
        print(f"FAIL: Host capacity profile: {error}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    raise SystemExit(main())
