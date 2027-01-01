"""Validate the structural contract of the repository AI workflow documents."""

from __future__ import annotations

import re
from pathlib import Path

HEADING = re.compile(r"^(#{1,6})\s+(.+?)\s*#*\s*$")
NUMBERED_BOLD_ITEM = re.compile(r"^\s*(\d+)\.\s+\*\*(.+?)\*\*")
ACCEPTANCE_ITEM = re.compile(r"^\s*-\s+\[ \]\s+AC\d+:", re.IGNORECASE)

STOP_TRIGGER_TITLES = (
    "Required design information is missing",
    "No suitable verification method can be identified",
    "The proposed change conflicts with an accepted decision",
    "A protected path/boundary is touched or approval is required but missing",
    "The implementation would exceed the approved scope",
)

AGENT_SECTIONS = (
    ("STOP triggers and handling", 2),
    ("Applicability by task level", 3),
    ("Mandatory STOP conditions", 3),
    ("Required action when STOP is triggered", 3),
    ("Limits on implementation assumptions", 3),
)

PR_SECTIONS = (
    ("Design approval", 2),
    ("Design traceability", 2),
    ("Ownership changes", 3),
    ("Invariant and acceptance → verification mapping", 3),
    ("Protected / approval-sensitive paths touched", 3),
    ("Documentation changes", 3),
    ("Assumptions made during implementation", 3),
    ("Acceptance criteria", 2),
    ("Verification", 2),
)


def _section(
    content: str,
    title: str,
    level: int,
    source: str,
    errors: list[str],
) -> str | None:
    lines = content.splitlines()
    matches: list[int] = []
    for index, line in enumerate(lines):
        match = HEADING.match(line)
        if match and len(match.group(1)) == level and match.group(2).strip() == title:
            matches.append(index)

    if len(matches) != 1:
        errors.append(
            f"Workflow contract: {source} must contain exactly one "
            f"{'#' * level} {title} heading; found {len(matches)}."
        )
        return None

    start = matches[0]
    end = len(lines)
    for index in range(start + 1, len(lines)):
        match = HEADING.match(lines[index])
        if match and len(match.group(1)) <= level:
            end = index
            break
    return "\n".join(lines[start:end])


def _normalise_cell(value: str) -> str:
    return re.sub(r"\s+", " ", value.strip().lower())


def _validate_table_headers(
    section: str | None,
    required_headers: tuple[str, ...],
    section_name: str,
    errors: list[str],
) -> None:
    if section is None:
        return

    header_line = next(
        (line for line in section.splitlines() if line.strip().startswith("|")),
        None,
    )
    if header_line is None:
        errors.append(
            f"Workflow contract: PR template section '{section_name}' "
            "must contain a Markdown table."
        )
        return

    actual = {
        _normalise_cell(cell)
        for cell in header_line.strip().strip("|").split("|")
    }
    missing = [
        header
        for header in required_headers
        if _normalise_cell(header) not in actual
    ]
    if missing:
        errors.append(
            f"Workflow contract: PR template table '{section_name}' "
            f"is missing required columns: {', '.join(missing)}."
        )


def _read_document(root: Path, relative_path: str, errors: list[str]) -> str | None:
    path = root / relative_path
    try:
        return path.read_text(encoding="utf-8")
    except OSError as error:
        errors.append(
            f"Workflow contract: cannot read {relative_path}: {error}."
        )
        return None


def _validate_agents_document(content: str, errors: list[str]) -> None:
    sections = {
        title: _section(content, title, level, "AGENTS.md", errors)
        for title, level in AGENT_SECTIONS
    }

    applicability = sections["Applicability by task level"]
    if applicability is not None:
        for task_level in ("**Small:**", "**Normal:**", "**Architectural:**"):
            if task_level not in applicability:
                errors.append(
                    "Workflow contract: AGENTS.md task-level applicability "
                    f"must define {task_level.strip('*').rstrip(':')} tasks."
                )

    stop_section = sections["Mandatory STOP conditions"]
    if stop_section is not None:
        actual_titles = [
            match.group(2).strip().rstrip(".")
            for line in stop_section.splitlines()
            if (match := NUMBERED_BOLD_ITEM.match(line))
        ]
        actual_numbers = [
            int(match.group(1))
            for line in stop_section.splitlines()
            if (match := NUMBERED_BOLD_ITEM.match(line))
        ]
        if actual_numbers != [1, 2, 3, 4, 5]:
            errors.append(
                "Workflow contract: AGENTS.md Mandatory STOP conditions "
                f"must be numbered 1 through 5; found {actual_numbers}."
            )
        if tuple(actual_titles) != STOP_TRIGGER_TITLES:
            errors.append(
                "Workflow contract: AGENTS.md STOP trigger titles or order "
                "do not match the five defined trigger categories."
            )

    action_section = sections["Required action when STOP is triggered"]
    if action_section is not None:
        required_actions = (
            "Stop the implementation work that depends",
            "Identify the trigger number",
            "Continue independent work only",
            "Do not ask for information that can already be verified",
        )
        for action in required_actions:
            if action not in action_section:
                errors.append(
                    "Workflow contract: AGENTS.md STOP handling is missing "
                    f"the required action '{action}'."
                )

    assumptions = sections["Limits on implementation assumptions"]
    if assumptions is not None:
        if "owner decision" not in assumptions or "STOP" not in assumptions:
            errors.append(
                "Workflow contract: AGENTS.md must distinguish low-risk "
                "implementation assumptions from owner decisions and require STOP."
            )


def _validate_pr_template(content: str, errors: list[str]) -> None:
    sections = {
        title: _section(content, title, level, ".github/PULL_REQUEST_TEMPLATE.md", errors)
        for title, level in PR_SECTIONS
    }

    approval = sections["Design approval"]
    if approval is not None:
        required_fields = (
            "Approval required:",
            "Approval status:",
            "Approval scope:",
            "Approval evidence:",
        )
        for field in required_fields:
            if field not in approval:
                errors.append(
                    "Workflow contract: PR template Design approval "
                    f"section is missing '{field}'."
                )
        if "CI and design approval are independent gates." not in approval:
            errors.append(
                "Workflow contract: PR template must keep CI and design approval "
                "as independent gates."
            )

    _validate_table_headers(
        sections["Ownership changes"],
        (
            "State / behavior",
            "Previous authoritative owner",
            "New authoritative owner",
            "Design decision / approval reference",
        ),
        "Ownership changes",
        errors,
    )
    _validate_table_headers(
        sections["Invariant and acceptance → verification mapping"],
        (
            "ID",
            "Invariant / acceptance criterion",
            "Verification method and exact test / scenario",
            "Result / evidence",
        ),
        "Invariant and acceptance → verification mapping",
        errors,
    )
    _validate_table_headers(
        sections["Protected / approval-sensitive paths touched"],
        (
            "Path",
            "Classification (Protected / Approval-sensitive)",
            "Exact basis (owner policy or WORKFLOW §6 category)",
            "Approval evidence",
        ),
        "Protected / approval-sensitive paths touched",
        errors,
    )
    _validate_table_headers(
        sections["Documentation changes"],
        (
            "Document path",
            "Section / claim changed",
            "Why the change is required",
            "Related approved design / code / test",
        ),
        "Documentation changes",
        errors,
    )
    _validate_table_headers(
        sections["Assumptions made during implementation"],
        (
            "Assumption",
            "Why it was necessary",
            "Why it does not change an owner decision or approved scope",
        ),
        "Assumptions made during implementation",
        errors,
    )

    acceptance = sections["Acceptance criteria"]
    if acceptance is not None and not any(
        ACCEPTANCE_ITEM.match(line) for line in acceptance.splitlines()
    ):
        errors.append(
            "Workflow contract: PR template Acceptance criteria must include "
            "at least one unchecked criterion with a stable AC ID."
        )

    verification = sections["Verification"]
    if verification is not None:
        if "exact PR head SHA" not in verification or "environment" not in verification:
            errors.append(
                "Workflow contract: PR template Verification section must record "
                "the exact PR head SHA and environment."
            )


def validate_workflow_contract(root: Path) -> list[str]:
    """Validate required structure without judging the semantic correctness of a design."""
    errors: list[str] = []

    agents = _read_document(root, "AGENTS.md", errors)
    if agents is not None:
        _validate_agents_document(agents, errors)

    template = _read_document(root, ".github/PULL_REQUEST_TEMPLATE.md", errors)
    if template is not None:
        _validate_pr_template(template, errors)

    return errors
