"""Validate Markdown code fences and relative links."""
from __future__ import annotations
import re
from pathlib import Path
from urllib.parse import unquote, urlparse

MARKDOWN_LINK = re.compile(r"\[[^\]]*\]\(([^)]+)\)")
FENCE = re.compile(r"^\s*(\x60{3,}|~{3,})")
IGNORED_DIRECTORIES = {".git", ".godot", "bin", "obj", "__pycache__"}

def validate_markdown(root: Path) -> list[str]:
    errors: list[str] = []
    for markdown in root.rglob("*.md"):
        if any(part in IGNORED_DIRECTORIES for part in markdown.relative_to(root).parts):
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
            errors.append(f"Unclosed Markdown code fence: {markdown.relative_to(root)}")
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
                errors.append(
                    f"Broken relative Markdown link in "
                    f"{markdown.relative_to(root)}: {destination}"
                )
    return errors
