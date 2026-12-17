"""Validate explicit scene resource references and node names."""
from __future__ import annotations
import re
from pathlib import Path
from urllib.parse import unquote

PASCAL_CASE = re.compile(r"^[A-Z][A-Za-z0-9]*$")
SCENE_PATH = re.compile(r'path="res://([^"]+)"')
NODE_NAME = re.compile(r'^\[node name="([^"]+)"', re.MULTILINE)

def validate_scenes(root: Path) -> list[str]:
    errors: list[str] = []
    scenes_root = root / "scenes"
    if not scenes_root.is_dir():
        return errors
    for scene in scenes_root.rglob("*.tscn"):
        content = scene.read_text(encoding="utf-8")
        for referenced_path in SCENE_PATH.findall(content):
            target = root / unquote(referenced_path)
            if not target.is_file():
                errors.append(
                    f"Missing res:// reference in {scene.relative_to(root)}: "
                    f"res://{referenced_path}"
                )
        for node_name in NODE_NAME.findall(content):
            if not PASCAL_CASE.fullmatch(node_name):
                errors.append(
                    f"Scene node name must use PascalCase in "
                    f"{scene.relative_to(root)}: {node_name}"
                )
    return errors
