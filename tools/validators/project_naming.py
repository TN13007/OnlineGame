"""Validate authored paths, C# names and InputMap action names."""
from __future__ import annotations
import re
from pathlib import Path

SNAKE_CASE = re.compile(r"^[a-z][a-z0-9]*(?:_[a-z0-9]+)*$")
PASCAL_CASE = re.compile(r"^[A-Z][A-Za-z0-9]*$")
INPUT_ACTION = re.compile(r"^([A-Za-z0-9_]+)\s*=")
CSHARP_TYPE = re.compile(r"\b(?:class|struct|interface|enum)\s+([A-Za-z_][A-Za-z0-9_]*)")
AUTHORED_ROOTS = ("scenes", "scripts", "resources", "assets", "tests", "tools")
GENERATED_DIRECTORIES = {".git", ".godot", "bin", "obj", "__pycache__"}

def validate_paths(root: Path) -> list[str]:
    errors: list[str] = []
    for root_name in AUTHORED_ROOTS:
        authored_root = root / root_name
        if not authored_root.exists():
            continue
        for path in authored_root.rglob("*"):
            if any(part in GENERATED_DIRECTORIES for part in path.relative_to(root).parts):
                continue
            if path.is_dir():
                if not SNAKE_CASE.fullmatch(path.name):
                    errors.append(f"Directory must use lowercase snake_case: {path.relative_to(root)}")
                continue
            if path.name == ".gitkeep" or path.suffix in {".uid", ".import"}:
                continue
            relative = path.relative_to(root)
            if path.suffix == ".cs":
                if not PASCAL_CASE.fullmatch(path.stem):
                    errors.append(f"C# filename must use PascalCase: {relative}")
                declared_types = CSHARP_TYPE.findall(path.read_text(encoding="utf-8"))
                if declared_types and path.stem not in declared_types:
                    errors.append(
                        f"C# filename '{path.stem}.cs' must match a declared type "
                        f"({', '.join(declared_types)}): {relative}"
                    )
            elif path.suffix in {".tscn", ".tres"} or root_name in {"resources", "assets"}:
                if not SNAKE_CASE.fullmatch(path.stem):
                    errors.append(f"Authored resource/asset filename must use lowercase snake_case: {relative}")
    return errors

def validate_input_actions(root: Path) -> list[str]:
    project_file = root / "project.godot"
    if not project_file.is_file():
        return ["Missing project.godot"]
    errors: list[str] = []
    in_input_section = False
    for line_number, line in enumerate(project_file.read_text(encoding="utf-8").splitlines(), start=1):
        stripped = line.strip()
        if stripped.startswith("[") and stripped.endswith("]"):
            in_input_section = stripped == "[input]"
            continue
        if in_input_section:
            match = INPUT_ACTION.match(stripped)
            if match and not SNAKE_CASE.fullmatch(match.group(1)):
                errors.append(
                    "InputMap action must use lowercase snake_case at "
                    f"project.godot:{line_number}: {match.group(1)}"
                )
    return errors
