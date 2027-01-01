"""Run all repository validation checks."""
from __future__ import annotations

import os
import sys
from collections.abc import Mapping
from pathlib import Path

from .agent_contract import validate_agent_contract
from .github_metadata import validate_github_metadata
from .markdown import validate_markdown
from .project_naming import validate_input_actions, validate_paths
from .scenes import validate_scenes
from .workflow_contract import validate_workflow_contract

ROOT = Path(__file__).resolve().parents[2]


def validate_project(
    root: Path, environment: Mapping[str, str] | None = None
) -> list[str]:
    selected_environment = os.environ if environment is None else environment
    checks = (
        validate_paths(root),
        validate_input_actions(root),
        validate_scenes(root),
        validate_markdown(root),
        validate_github_metadata(root, selected_environment),
        validate_workflow_contract(root),
        validate_agent_contract(root, selected_environment),
    )
    return [error for check_errors in checks for error in check_errors]


def main() -> int:
    errors = validate_project(ROOT)
    if errors:
        print("Repository validation failed:")
        for error in errors:
            print(f"- {error}")
        return 1
    print("Repository validation passed.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
