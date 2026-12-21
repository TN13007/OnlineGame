"""Validate branch names and pull-request titles in GitHub Actions."""
from __future__ import annotations
import json
import re
from collections.abc import Mapping
from pathlib import Path

BRANCH_NAME = re.compile(
    r"^(?:(?:feat|fix|test|refactor|chore)/[0-9]+-[a-z0-9]+(?:-[a-z0-9]+)*"
    r"|docs/(?:[0-9]+-)?[a-z0-9]+(?:-[a-z0-9]+)*)$"
)
PR_TITLE = re.compile(
    r"^(feat|fix|docs|test|refactor|chore|build|ci)(\([a-z0-9._/-]+\))?: .+$"
)

def validate_github_metadata(root: Path, environment: Mapping[str, str]) -> list[str]:
    event_name = environment.get("GITHUB_EVENT_NAME", "")
    if event_name not in {"push", "pull_request"}:
        return []
    branch = (
        environment.get("GITHUB_HEAD_REF", "")
        if event_name == "pull_request"
        else environment.get("GITHUB_REF_NAME", "")
    )
    errors: list[str] = []
    if branch and branch != "main" and not BRANCH_NAME.fullmatch(branch):
        errors.append(
            "Branch must follow docs/<kebab-case-description> "
            "(optional issue prefix) or <type>/<issue>-<kebab-case-description>: "
            f"{branch}"
        )
    if event_name != "pull_request":
        return errors
    event_path = environment.get("GITHUB_EVENT_PATH")
    if not event_path:
        return errors
    try:
        event = json.loads(Path(event_path).read_text(encoding="utf-8"))
        title = event.get("pull_request", {}).get("title", "")
    except (OSError, json.JSONDecodeError) as error:
        errors.append(f"Could not read GitHub pull_request event metadata: {error}")
        return errors
    if title and not PR_TITLE.fullmatch(title):
        errors.append(f"PR title must follow Conventional Commits: {title}")
    return errors
