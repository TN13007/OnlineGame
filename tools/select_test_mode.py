#!/usr/bin/env python3
"""Select the narrowest safe CI verification tier from changed repository paths."""

from __future__ import annotations

import argparse
import os
import subprocess
import sys
from pathlib import PurePosixPath


def classify_paths(paths: list[str]) -> str:
    """Classify a changeset; unknown or mixed changes always choose the strongest tier."""
    if not paths:
        return "full"

    tiers = {"quick": 0, "logic": 1, "network": 2, "full": 3}
    selected = "quick"

    for raw_path in paths:
        path = raw_path.replace("\\", "/").lstrip("./")
        lowered = path.lower()
        parts = PurePosixPath(lowered).parts

        if (
            lowered.startswith("docs/")
            or lowered in {"agents.md", "contributing.md", "readme.md", "license", "license.md"}
            or lowered.startswith(("tools/validators/", "tests/validators/"))
        ):
            tier = "quick"
        elif any(token in lowered for token in (
            "network", "session", "spectat", "reconnect", "room", "match", "bomb",
            "multiplayer", "transport", "replication",
        )):
            tier = "network"
        elif "vision" in lowered and (
            lowered.startswith(("scripts/", "tests/", "scenes/tests/"))
            or lowered.endswith((".cs", ".tscn", ".tres", ".res"))
        ):
            tier = "logic"
        else:
            # Workflow, project configuration, runner, gameplay code and unknown files
            # require the complete suite unless a narrower boundary is explicitly known.
            tier = "full"

        if tiers[tier] > tiers[selected]:
            selected = tier

    return selected


def changed_paths(base: str, head: str) -> list[str]:
    result = subprocess.run(
        ["git", "diff", "--name-only", "--diff-filter=ACDMRTUXB", f"{base}...{head}"],
        check=True,
        capture_output=True,
        text=True,
    )
    return [line for line in result.stdout.splitlines() if line.strip()]


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--base", required=True, help="Base commit SHA")
    parser.add_argument("--head", required=True, help="Head commit SHA")
    args = parser.parse_args()

    try:
        paths = changed_paths(args.base, args.head)
    except (OSError, subprocess.CalledProcessError) as error:
        print(f"Could not determine changed files: {error}", file=sys.stderr)
        return 2

    mode = classify_paths(paths)
    print(f"Selected test mode: {mode}")
    for path in paths:
        print(f"  {path}")
    output = os.environ.get("GITHUB_OUTPUT")
    if output:
        with open(output, "a", encoding="utf-8") as stream:
            stream.write(f"mode={mode}\n")
    else:
        print(mode)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
