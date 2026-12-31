#!/usr/bin/env python3
"""Run focused OnlineGame verification groups using the existing test harnesses."""

from __future__ import annotations

import argparse
import os
import platform
import shlex
import shutil
import subprocess
import sys
import tempfile
from dataclasses import dataclass, field
from pathlib import Path
from typing import Mapping


@dataclass(frozen=True)
class Step:
    name: str
    command: tuple[str, ...]
    timeout: int
    env: Mapping[str, str] = field(default_factory=dict)


def _scene(name: str, scene: str, godot: str, timeout: int = 30) -> Step:
    return Step(name, (godot, "--headless", "--path", ".", scene), timeout)


def _bootstrap(root: Path, godot: str, dotnet: str) -> list[Step]:
    return [
        Step("Import project resources", (godot, "--headless", "--editor", "--path", str(root), "--quit"), 180),
        Step("Build C# project", (dotnet, "build", "Game.csproj", "--configuration", "Release"), 180),
        Step("Generate Godot C# solution", (godot, "--headless", "--build-solutions", "--path", str(root), "--quit"), 120),
        Step("Smoke test main scene", (godot, "--headless", "--path", str(root), "--quit-after", "3"), 30),
    ]


def _logic(godot: str) -> list[Step]:
    return [
        _scene("Test visibility polygon occlusion", "res://scenes/tests/vision_polygon_test.tscn", godot),
        _scene("Test Vision module contracts and renderer composition", "res://scenes/tests/vision_module_integration_test.tscn", godot),
        _scene("Test production Character Vision integration", "res://scenes/tests/character_vision_integration_test.tscn", godot),
    ]


def _lifecycle(godot: str) -> Step:
    return _scene("Test multiplayer host shutdown and port reuse", "res://scenes/tests/network_session_lifecycle_test.tscn", godot, 60)


def _network() -> list[Step]:
    return [
        Step("Test host-client multiplayer across separate processes", (sys.executable, "tools/run_multiplayer_e2e.py", "--scenario", "match"), 60),
        Step("Test eliminated Player spectating across six processes", (sys.executable, "tools/run_multiplayer_e2e.py", "--scenario", "spectating"), 150),
    ]


def _profile(godot: str, environment: Mapping[str, str]) -> Step:
    artifacts = Path(environment.get("RUNNER_TEMP", tempfile.gettempdir())) / "onlinegame-test-artifacts"
    output = environment.get("ONLINEGAME_HOST_VISIBILITY_PROFILE_OUTPUT", str(artifacts / "host-visibility-pipeline.json"))
    commit = environment.get("ONLINEGAME_PROFILE_COMMIT") or environment.get("GITHUB_SHA", "local")
    return Step(
        "Profile complete Host visibility pipeline at representative and maximum recipient counts",
        (godot, "--headless", "--path", ".", "res://scenes/tests/host_visibility_pipeline_profile_test.tscn"),
        120,
        {"ONLINEGAME_PROFILE_COMMIT": commit, "ONLINEGAME_HOST_VISIBILITY_PROFILE_OUTPUT": output},
    )


def _visual(name: str, scene: str, godot: str, system: str, environment: Mapping[str, str]) -> Step:
    artifacts = Path(environment.get("RUNNER_TEMP", tempfile.gettempdir())) / "onlinegame-test-artifacts"
    output = environment.get("ONLINEGAME_SCREENSHOT_DIR", str(artifacts / "visual-smoke"))
    command = [godot, "--path", "."]
    step_env = {"ONLINEGAME_SCREENSHOT_DIR": output}
    if system == "Linux":
        command = ["xvfb-run", "-a", "-s", "-screen 0 1280x720x24", *command]
        step_env["LIBGL_ALWAYS_SOFTWARE"] = "1"
    command.extend(["--rendering-method", "gl_compatibility", "--audio-driver", "Dummy", "--resolution", "1280x720", scene])
    return Step(name, tuple(command), 60, step_env)


def build_steps(
    mode: str,
    root: Path,
    godot: str = "godot",
    dotnet: str = "dotnet",
    system: str | None = None,
    environment: Mapping[str, str] | None = None,
) -> list[Step]:
    """Return the deterministic command plan for a selected verification mode."""
    system = system or platform.system()
    environment = environment or {}
    steps = [
        Step("Validate repository conventions and references", (sys.executable, "tools/validate_project.py"), 60),
        Step("Test repository validators", (sys.executable, "-m", "unittest", "discover", "-s", "tests", "-v"), 60),
        Step(
            "Run engine-free Bomb domain tests",
            (dotnet, "test", "tests/unit/BombDomain.Tests.csproj", "--configuration", "Release", "--verbosity", "minimal"),
            120,
        ),
    ]
    if mode == "quick":
        return steps
    if mode not in {"logic", "network", "full"}:
        raise ValueError(f"Unknown test mode: {mode}")

    steps.extend(_bootstrap(root, godot, dotnet))
    if mode in {"logic", "network", "full"}:
        steps.extend(_logic(godot))
    if mode == "logic":
        steps.append(_lifecycle(godot))
    elif mode == "network":
        steps.append(_lifecycle(godot))
        steps.extend(_network())
    else:
        steps.append(_profile(godot, environment))
        steps.append(_lifecycle(godot))
        steps.extend(_network())
        steps.extend([
            _visual("Capture rendered UI smoke screenshots", "res://scenes/tests/visual_smoke_test.tscn", godot, system, environment),
            _visual("Capture rendered vision prototype", "res://scenes/tests/vision_visual_smoke_test.tscn", godot, system, environment),
            _visual("Capture rendered production Character Vision integration", "res://scenes/tests/character_vision_integration_test.tscn", godot, system, environment),
        ])
    return steps


def run_steps(steps: list[Step], root: Path, dry_run: bool = False) -> int:
    for index, step in enumerate(steps, 1):
        print(f"[{index}/{len(steps)}] {step.name}", flush=True)
        print(f"  {subprocess.list2cmdline(list(step.command)) if os.name == 'nt' else shlex.join(step.command)}", flush=True)
        if dry_run:
            continue
        environment = os.environ.copy()
        # CI exports artifact destinations for the runner process; pass each one only
        # to the test that owns that artifact (headless scenes must not capture screenshots).
        for key in (
            "ONLINEGAME_PROFILE_COMMIT",
            "ONLINEGAME_HOST_VISIBILITY_PROFILE_OUTPUT",
            "ONLINEGAME_SCREENSHOT_DIR",
        ):
            environment.pop(key, None)
        environment.update(step.env)
        profile_output = environment.get("ONLINEGAME_HOST_VISIBILITY_PROFILE_OUTPUT")
        screenshot_dir = environment.get("ONLINEGAME_SCREENSHOT_DIR")
        if profile_output:
            Path(profile_output).parent.mkdir(parents=True, exist_ok=True)
        if screenshot_dir:
            Path(screenshot_dir).mkdir(parents=True, exist_ok=True)
        try:
            result = subprocess.run(step.command, cwd=root, env=environment, timeout=step.timeout, check=False)
        except FileNotFoundError as error:
            print(f"ERROR: executable not found: {error}", file=sys.stderr)
            return 2
        except subprocess.TimeoutExpired:
            print(f"FAIL: {step.name} exceeded {step.timeout}s.", file=sys.stderr)
            return 1
        if result.returncode:
            print(f"FAIL: {step.name} exited with code {result.returncode}.", file=sys.stderr)
            return result.returncode
    return 0


def _resolve(value: str) -> str | None:
    path = Path(value)
    return str(path.resolve()) if path.is_file() else shutil.which(value)


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("mode", choices=("quick", "logic", "network", "full"))
    parser.add_argument("--godot", default=os.environ.get("GODOT_BIN", "godot"))
    parser.add_argument("--dotnet", default=os.environ.get("DOTNET_BIN", "dotnet"))
    parser.add_argument("--dry-run", action="store_true", help="Print commands without executing them")
    args = parser.parse_args()

    root = Path(__file__).resolve().parents[1]
    godot, dotnet = _resolve(args.godot), _resolve(args.dotnet)
    if not args.dry_run and args.mode != "quick" and godot is None:
        print(f"Godot executable not found: {args.godot}", file=sys.stderr)
        return 2
    if not args.dry_run and dotnet is None:
        print(f".NET executable not found: {args.dotnet}", file=sys.stderr)
        return 2
    if not args.dry_run and args.mode == "full" and platform.system() == "Linux" and shutil.which("xvfb-run") is None:
        print("xvfb-run is required for full visual smoke tests on Linux.", file=sys.stderr)
        return 2
    steps = build_steps(args.mode, root, godot or args.godot, dotnet or args.dotnet, environment=os.environ)
    return run_steps(steps, root, args.dry_run)


if __name__ == "__main__":
    raise SystemExit(main())
