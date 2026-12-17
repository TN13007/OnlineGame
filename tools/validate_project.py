#!/usr/bin/env python3
"""Validate lightweight repository conventions and Godot scene references."""

from __future__ import annotations

import json
import os
import re
import sys
from pathlib import Path
from urllib.parse import unquote, urlparse

ROOT = Path(__file__).resolve().parents[1]
SNAKE_CASE = re.compile(r"^[a-z][a-z0-9]*(?:_[a-z0-9]+)*$")
PASCAL_CASE = re.compile(r"^[A-Z][A-Za-z0-9]*$")
BRANCH_NAME = re.compile(
    r"^(feat|fix|docs|test|refactor|chore)/[0-9]+-[a-z0-9]+(?:-[a-z0-9]+)*$"
)
PR_TITLE = re.compile(
    r"^(feat|fix|docs|test|refactor|chore|build|ci)(\([a-z0-9._/-]+\))?: .+$"
)
SCENE_PATH = re.compile(r'path="res://([^"]+)"')
NODE_NAME = re.compile(r'^\[node name="([^"]+)"')
INPUT_ACTION = re.compile(r"^([A-Za-z0-9_]+)\s*=")
CSHARP_TYPE = re.compile(r"\b(?:class|struct|interface|enum)\s+([A-Za-z_][A-Za-z0-9_]*)")
MARKDOWN_LINK = re.compile(r"\[[^\]]*\]\(([^)]+)\)")
FENCE = re.compile(r"^\s*(\x60{3,}|~{3,})")


def report(errors: list[str], message: str) -> None:
    errors.append(message)


def validate_paths(errors: list[str]) -> None:
    authored_roots = ("scenes", "scripts", "resources", "assets", "tests", "tools")

    for root_name in authored_roots:
        root = ROOT / root_name
        if not root.exists():
            continue

        for path in root.rglob("*"):
            if path.is_dir():
                if not SNAKE_CASE.fullmatch(path.name):
                    report(errors, f"Directory must use lowercase snake_case: {path.relative_to(ROOT)}")
                continue

            if path.name == ".gitkeep" or path.suffix in {".uid", ".import"}:
                continue

            relative = path.relative_to(ROOT)
            if path.suffix == ".cs":
                if not PASCAL_CASE.fullmatch(path.stem):
                    report(errors, f"C# filename must use PascalCase: {relative}")
                declared_types = CSHARP_TYPE.findall(path.read_text(encoding="utf-8"))
                if declared_types and path.stem not in declared_types:
                    report(
                        errors,
                        f"C# filename '{path.stem}.cs' must match a declared type "
                        f"({', '.join(declared_types)}): {relative}",
                    )
            elif path.suffix in {".tscn", ".tres"} or root_name in {"resources", "assets"}:
                if not SNAKE_CASE.fullmatch(path.stem):
                    report(errors, f"Authored resource/asset filename must use lowercase snake_case: {relative}")


def validate_scenes(errors: list[str]) -> None:
    for scene in (ROOT / "scenes").rglob("*.tscn"):
        content = scene.read_text(encoding="utf-8")
        for referenced_path in SCENE_PATH.findall(content):
            target = ROOT / unquote(referenced_path)
            if not target.is_file():
                report(errors, f"Missing res:// reference in {scene.relative_to(ROOT)}: res://{referenced_path}")

        for node_name in NODE_NAME.findall(content):
            if not PASCAL_CASE.fullmatch(node_name):
                report(errors, f"Scene node name must use PascalCase in {scene.relative_to(ROOT)}: {node_name}")


def validate_input_actions(errors: list[str]) -> None:
    project_file = ROOT / "project.godot"
    if not project_file.is_file():
        report(errors, "Missing project.godot")
        return

    in_input_section = False
    for line_number, line in enumerate(project_file.read_text(encoding="utf-8").splitlines(), start=1):
        stripped = line.strip()
        if stripped.startswith("[") and stripped.endswith("]"):
            in_input_section = stripped == "[input]"
            continue
        if in_input_section:
            match = INPUT_ACTION.match(stripped)
            if match and not SNAKE_CASE.fullmatch(match.group(1)):
                report(errors, f"InputMap action must use lowercase snake_case at project.godot:{line_number}: {match.group(1)}")


def validate_markdown(errors: list[str]) -> None:
    for markdown in ROOT.rglob("*.md"):
        if any(part in {".git", ".godot", "bin", "obj"} for part in markdown.parts):
            continue

        content = markdown.read_text(encoding="utf-8")
        active_fence: tuple[str, int] | None = None

        for line in content.splitlines():
            match = FENCE.match(line)
            if not match:
                continue
            marker = match.group(1)
            marker_char = marker[0]
            marker_length = len(marker)
            if active_fence is None:
                active_fence = (marker_char, marker_length)
            elif marker_char == active_fence[0] and marker_length >= active_fence[1]:
                active_fence = None

        if active_fence is not None:
            report(errors, f"Unclosed Markdown code fence: {markdown.relative_to(ROOT)}")

        for match in MARKDOWN_LINK.findall(content):
            destination = match.strip().split(maxsplit=1)[0].strip("<>")
            parsed = urlparse(destination)
            if not destination or destination.startswith("#") or parsed.scheme or parsed.netloc:
                continue
            target_text = unquote(parsed.path)
            if not target_text:
                continue
            target = (markdown.parent / target_text).resolve()
            if not target.exists():
                report(errors, f"Broken relative Markdown link in {markdown.relative_to(ROOT)}: {destination}")


def validate_pull_request_metadata(errors: list[str]) -> None:
    if os.environ.get("GITHUB_EVENT_NAME") != "pull_request":
        return

    branch = os.environ.get("GITHUB_HEAD_REF", "")
    if branch and not BRANCH_NAME.fullmatch(branch):
        report(errors, f"PR branch must follow <type>/<issue>-<kebab-case-description>: {branch}")

    event_path = os.environ.get("GITHUB_EVENT_PATH")
    if not event_path:
        return

    try:
        event = json.loads(Path(event_path).read_text(encoding="utf-8"))
        title = event.get("pull_request", {}).get("title", "")
    except (OSError, json.JSONDecodeError) as error:
        report(errors, f"Could not read GitHub pull_request event metadata: {error}")
        return

    if title and not PR_TITLE.fullmatch(title):
        report(errors, f"PR title must follow Conventional Commits: {title}")


def main() -> int:
    errors: list[str] = []
    validate_paths(errors)
    validate_scenes(errors)
    validate_input_actions(errors)
    validate_markdown(errors)
    validate_pull_request_metadata(errors)

    if errors:
        print("Repository validation failed:")
        for error in errors:
            print(f"- {error}")
        return 1

    print("Repository validation passed.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
