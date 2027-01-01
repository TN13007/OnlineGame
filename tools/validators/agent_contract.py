"""Enforce the repository-specific, mechanically verifiable AI workflow contract.

The companion .agent-contract.yaml is restricted to JSON-compatible YAML 1.2.
This keeps validation dependency-free by using Python's standard-library json parser.
"""

from __future__ import annotations

import fnmatch
import json
import re
import subprocess
from collections import defaultdict
from pathlib import Path
from typing import Any, Mapping

CONFIG_PATH = ".agent-contract.yaml"
HEADING = re.compile(r"^(#{1,6})\s+(.+?)\s*#*\s*$")
TYPE_DECLARATION = re.compile(
    r"\b(?:class|interface|enum|struct|record(?:\s+(?:class|struct))?)\s+([A-Za-z_]\w*)"
)
PLACEHOLDER = re.compile(
    r"<[^>]+>|replace with|select one|identify the exact|"
    r"name the actual|name the test|none, or list|"
    r"observable outcome and expected result",
    re.IGNORECASE,
)
ID_PATTERN = re.compile(r"\b(?:AC\d+|I\d+)\b")


def _matches_path(path: str, patterns: list[str]) -> bool:
    normalized = path.replace("\\", "/")
    if normalized.startswith("./"):
        normalized = normalized[2:]
    return any(fnmatch.fnmatchcase(normalized, pattern) for pattern in patterns)


def _subsystem_for_path(path: str, subsystems: list[dict[str, Any]]) -> str | None:
    matches = [
        subsystem["name"]
        for subsystem in subsystems
        if _matches_path(path, subsystem.get("paths", []))
    ]
    if len(matches) > 1:
        return "AMBIGUOUS:" + ",".join(sorted(matches))
    return matches[0] if matches else None


def _load_config(root: Path, errors: list[str]) -> dict[str, Any] | None:
    initial_error_count = len(errors)
    path = root / CONFIG_PATH
    try:
        config = json.loads(path.read_text(encoding="utf-8"))
    except FileNotFoundError:
        errors.append(f"Agent contract: required configuration file is missing: {CONFIG_PATH}.")
        return None
    except (OSError, json.JSONDecodeError) as error:
        errors.append(
            f"Agent contract: {CONFIG_PATH} must be valid JSON-compatible YAML 1.2: {error}."
        )
        return None

    if not isinstance(config, dict) or config.get("version") != 1:
        errors.append("Agent contract: configuration must be an object with version: 1.")
        return None

    required_sections = (
        "forbidden_paths",
        "subsystems",
        "dependency_edges",
        "domain_dependency_scopes",
        "role_markers",
        "ci_gates",
        "test_id_policy",
        "pr_template",
    )
    for section in required_sections:
        if section not in config:
            errors.append(f"Agent contract: configuration is missing '{section}'.")
    if len(errors) > initial_error_count:
        return None

    if not isinstance(config["forbidden_paths"], list):
        errors.append("Agent contract: 'forbidden_paths' must be a list.")

    if not isinstance(config["subsystems"], list) or not config["subsystems"]:
        errors.append("Agent contract: 'subsystems' must be a non-empty list.")
        return None

    names: set[str] = set()
    for subsystem in config["subsystems"]:
        if not isinstance(subsystem, dict):
            errors.append("Agent contract: each subsystem entry must be an object.")
            continue
        name = subsystem.get("name")
        if not isinstance(name, str) or not name.strip() or name in names:
            errors.append(f"Agent contract: invalid or duplicate subsystem name: {name!r}.")
            continue
        names.add(name)
        if not isinstance(subsystem.get("paths"), list) or not subsystem["paths"]:
            errors.append(f"Agent contract: subsystem '{name}' must declare at least one path.")
        if not isinstance(subsystem.get("owns"), list) or not subsystem["owns"]:
            errors.append(f"Agent contract: subsystem '{name}' must declare owned facts/behavior.")

    seen_edges: set[tuple[str, str]] = set()
    for edge in config["dependency_edges"]:
        if not isinstance(edge, dict):
            errors.append("Agent contract: each dependency edge must be an object.")
            continue
        source, target = edge.get("from"), edge.get("to")
        if source not in names or target not in names or source == target:
            errors.append(f"Agent contract: invalid dependency edge: {edge!r}.")
            continue
        pair = (source, target)
        if pair in seen_edges:
            errors.append(f"Agent contract: duplicate dependency edge: {source} -> {target}.")
        seen_edges.add(pair)

    for scope in config["domain_dependency_scopes"]:
        if not isinstance(scope, dict) or scope.get("subsystem") not in names or not scope.get("paths"):
            errors.append(f"Agent contract: invalid domain dependency scope: {scope!r}.")

    if not isinstance(config["role_markers"], dict) or not config["role_markers"]:
        errors.append("Agent contract: 'role_markers' must be a non-empty object.")
    else:
        for role, definition in config["role_markers"].items():
            if not isinstance(definition, dict) or not isinstance(definition.get("paths"), list):
                errors.append(f"Agent contract: role '{role}' must declare path patterns.")
                continue
            if not isinstance(definition.get("forbidden_patterns"), list):
                errors.append(f"Agent contract: role '{role}' must declare forbidden_patterns.")
                continue
            for pattern in definition["forbidden_patterns"]:
                try:
                    re.compile(pattern)
                except re.error as error:
                    errors.append(f"Agent contract: invalid regex for role '{role}': {error}.")

    required_gates = (
        "forbidden_paths",
        "dependency_direction",
        "role_discipline",
        "test_id_mapping",
        "pr_template_complete",
    )
    gates = config.get("ci_gates")
    if not isinstance(gates, dict):
        errors.append("Agent contract: 'ci_gates' must be an object.")
    else:
        for gate in required_gates:
            if gates.get(gate) is not True:
                errors.append(f"Agent contract: required CI gate '{gate}' must be enabled.")

    policy = config.get("test_id_policy")
    if not isinstance(policy, dict) or policy.get("require_mapped_verification") is not True:
        errors.append("Agent contract: test_id_policy must require mapped verification.")
    elif policy.get("require_test_name_prefix") is not False:
        errors.append(
            "Agent contract: test names must not require AC/I ID prefixes; "
            "the merged PR template records explicit test/scenario mappings."
        )

    return config if len(errors) == initial_error_count else None


def _strip_comments_and_literals(source: str) -> str:
    source = re.sub(r'\$?"""[\s\S]*?"""', '""', source)
    source = re.sub(r'@"(?:""|[^"])*"', '""', source)
    source = re.sub(r'\$?"(?:\\.|[^"\\])*"', '""', source)
    source = re.sub(r"'(?:\\.|[^'\\])*'", "''", source)
    source = re.sub(r"/\*[\s\S]*?\*/", " ", source)
    source = re.sub(r"//[^\n]*", " ", source)
    return source


def _source_files(root: Path) -> list[Path]:
    scripts = root / "scripts"
    return list(scripts.rglob("*.cs")) if scripts.exists() else []


def _validate_role_discipline(
    root: Path, config: dict[str, Any], errors: list[str]
) -> None:
    scripts_root = root / "scripts"
    for role, definition in config["role_markers"].items():
        patterns = definition.get("paths", [])
        forbidden = [re.compile(pattern) for pattern in definition.get("forbidden_patterns", [])]
        matched_files = [
            path for path in _source_files(root)
            if _matches_path(path.relative_to(root).as_posix(), patterns)
        ]
        if not matched_files:
            errors.append(f"Agent contract: role marker '{role}' matches no C# source files.")
            continue

        for path in matched_files:
            relative = path.relative_to(root).as_posix()
            source = _strip_comments_and_literals(path.read_text(encoding="utf-8"))
            for pattern in forbidden:
                match = pattern.search(source)
                if match:
                    errors.append(
                        f"Role discipline: {relative} is marked '{role}' but contains "
                        f"forbidden construct '{match.group(0).strip()}'."
                    )


def _validate_domain_dependencies(
    root: Path, config: dict[str, Any], errors: list[str]
) -> None:
    type_owners: dict[str, set[str]] = defaultdict(set)
    for path in _source_files(root):
        relative = path.relative_to(root).as_posix()
        owner = _subsystem_for_path(relative, config["subsystems"])
        if owner is None or owner.startswith("AMBIGUOUS:"):
            continue
        source = _strip_comments_and_literals(path.read_text(encoding="utf-8"))
        for match in TYPE_DECLARATION.finditer(source):
            type_owners[match.group(1)].add(owner)

    allowed = {
        (edge["from"], edge["to"])
        for edge in config["dependency_edges"]
    }
    reported: set[tuple[str, str, str]] = set()

    for scope in config["domain_dependency_scopes"]:
        caller = scope["subsystem"]
        for pattern in scope["paths"]:
            for path in _source_files(root):
                relative = path.relative_to(root).as_posix()
                if not _matches_path(relative, [pattern]):
                    continue
                source = _strip_comments_and_literals(path.read_text(encoding="utf-8"))
                for type_name, owners in type_owners.items():
                    if len(owners) != 1:
                        continue
                    if not re.search(rf"\b{re.escape(type_name)}\b", source):
                        continue
                    target = next(iter(owners))
                    if target == caller or (caller, target) in allowed:
                        continue
                    key = (relative, type_name, target)
                    if key in reported:
                        continue
                    errors.append(
                        f"Dependency direction: {relative} references project type "
                        f"'{type_name}' owned by subsystem '{target}', but "
                        f"'{caller} -> {target}' is not declared in {CONFIG_PATH}."
                    )
                    reported.add(key)


def _event_payload(
    environment: Mapping[str, str], errors: list[str]
) -> dict[str, Any] | None:
    event_name = environment.get("GITHUB_EVENT_NAME", "")
    event_path = environment.get("GITHUB_EVENT_PATH")
    if not event_path:
        if event_name == "pull_request":
            errors.append("Agent contract: GITHUB_EVENT_PATH is required for pull_request validation.")
        return None
    try:
        payload = json.loads(Path(event_path).read_text(encoding="utf-8"))
    except (OSError, json.JSONDecodeError) as error:
        errors.append(f"Agent contract: cannot read GitHub event payload: {error}.")
        return None
    return payload if isinstance(payload, dict) else None


def _git_names(
    root: Path, arguments: list[str], errors: list[str]
) -> list[str] | None:
    try:
        result = subprocess.run(
            ["git", *arguments],
            cwd=root,
            check=True,
            capture_output=True,
            text=True,
        )
    except (OSError, subprocess.CalledProcessError) as error:
        errors.append(f"Agent contract: cannot inspect changed paths with git: {error}.")
        return None
    return [
        line.strip().replace("\\", "/")
        for line in result.stdout.splitlines()
        if line.strip()
    ]


def _changed_paths(
    root: Path,
    event_name: str,
    payload: dict[str, Any] | None,
    errors: list[str],
) -> list[str] | None:
    if payload is None:
        return None

    if event_name == "pull_request":
        pull_request = payload.get("pull_request", {})
        base = pull_request.get("base", {}).get("sha")
        head = pull_request.get("head", {}).get("sha")
        if not base or not head:
            errors.append("Agent contract: pull_request payload is missing base/head commit SHA.")
            return None
        return _git_names(
            root,
            ["diff", "--name-only", "--diff-filter=ACDMRTUXB", f"{base}...{head}"],
            errors,
        )

    if event_name == "push":
        before, after = payload.get("before"), payload.get("after")
        if not after:
            errors.append("Agent contract: push payload is missing the after SHA.")
            return None
        if before and set(before) == {"0"}:
            return _git_names(root, ["ls-tree", "-r", "--name-only", after], errors)
        if before:
            return _git_names(
                root,
                ["diff", "--name-only", "--diff-filter=ACDMRTUXB", before, after],
                errors,
            )
    return None


def _validate_forbidden_paths(
    paths: list[str] | None, config: dict[str, Any], errors: list[str]
) -> None:
    if paths is None:
        return
    for path in paths:
        if _matches_path(path, config["forbidden_paths"]):
            errors.append(
                f"Forbidden path: PR changes '{path}', which matches {CONFIG_PATH}."
            )


def _extract_sections(body: str, title: str, level: int) -> list[str]:
    lines = body.splitlines()
    starts = [
        index for index, line in enumerate(lines)
        if (match := HEADING.match(line))
        and len(match.group(1)) == level
        and match.group(2).strip() == title
    ]
    sections: list[str] = []
    for start in starts:
        end = len(lines)
        for index in range(start + 1, len(lines)):
            match = HEADING.match(lines[index])
            if match and len(match.group(1)) <= level:
                end = index
                break
        sections.append("\n".join(lines[start:end]))
    return sections


def _table(section: str) -> tuple[list[str], list[list[str]]]:
    lines = section.splitlines()
    start = next(
        (index for index, line in enumerate(lines) if line.strip().startswith("|")),
        None,
    )
    if start is None:
        return [], []

    def cells(line: str) -> list[str]:
        return [cell.strip() for cell in line.strip().strip("|").split("|")]

    header = cells(lines[start])
    rows: list[list[str]] = []
    for line in lines[start + 1:]:
        if not line.strip().startswith("|"):
            if rows:
                break
            continue
        values = cells(line)
        if values and all(re.fullmatch(r"[\s:|-]+", value or "-") for value in values):
            continue
        rows.append(values)
    return header, rows


def _normalise(value: str) -> str:
    return re.sub(r"\s+", " ", value.strip().lower())


def _has_placeholder(value: str) -> bool:
    return PLACEHOLDER.search(value) is not None


def _validate_pr_table(
    body: str,
    section_name: str,
    level: int,
    required_headers: list[str],
    errors: list[str],
) -> tuple[list[str], list[list[str]]]:
    sections = _extract_sections(body, section_name, level)
    if len(sections) != 1:
        errors.append(
            f"PR template: expected exactly one section '{section_name}', found {len(sections)}."
        )
        return [], []
    header, rows = _table(sections[0])
    actual = {_normalise(value) for value in header}
    missing = [
        value for value in required_headers
        if _normalise(value) not in actual
    ]
    if missing:
        errors.append(
            f"PR template: table '{section_name}' is missing columns: {', '.join(missing)}."
        )
    if not rows:
        errors.append(
            f"PR template: table '{section_name}' must contain at least one explicit data row."
        )
    return header, rows


def _validate_pr_body(
    body: str,
    config: dict[str, Any],
    config_changed: bool,
    errors: list[str],
) -> None:
    template = config["pr_template"]
    extracted: dict[str, str] = {}

    for heading in template["required_headings"]:
        sections = _extract_sections(body, heading["text"], heading["level"])
        if len(sections) != 1:
            errors.append(
                f"PR template: expected exactly one heading "
                f"{'#' * heading['level']} {heading['text']}, found {len(sections)}."
            )
        else:
            extracted[heading["text"]] = sections[0]

    for name in ("Summary", "Context and decisions", "Implementation", "Risks / limitations"):
        content = extracted.get(name, "")
        if not content or _has_placeholder(content):
            errors.append(f"PR template: section '{name}' is empty or contains a placeholder.")

    approval = extracted.get("Design approval", "")
    approval_fields: dict[str, str] = {}
    for label in ("Approval required", "Approval status", "Approval scope", "Approval evidence"):
        match = re.search(
            rf"(?im)^\s*-\s*\*\*{re.escape(label)}:\*\*\s*(.*?)\s*$",
            approval,
        )
        if match:
            approval_fields[label] = match.group(1).strip()
        else:
            errors.append(f"PR template: Design approval is missing '{label}'.")

    required = approval_fields.get("Approval required", "")
    status = approval_fields.get("Approval status", "")
    if required not in {"Yes", "No"}:
        errors.append("PR template: Approval required must be exactly Yes or No.")
    if required == "No" and status != "Not required":
        errors.append("PR template: Approval required = No requires Approval status = Not required.")
    if required == "Yes" and status != "Approved":
        errors.append("PR template: approval-required changes must be Approved before merge.")
    for label in ("Approval scope", "Approval evidence"):
        value = approval_fields.get(label, "")
        if not value or _has_placeholder(value):
            errors.append(f"PR template: Design approval field '{label}' is empty or unresolved.")
    if required == "Yes" and approval_fields.get("Approval evidence", "").lower() in {
        "not applicable", "n/a", "none"
    }:
        errors.append("PR template: Approved changes must include explicit approval evidence.")

    scope = extracted.get("Scope", "")
    for label in ("In scope", "Out of scope"):
        sections = _extract_sections(scope, label, 3)
        if len(sections) != 1:
            errors.append(f"PR template: Scope must contain exactly one '{label}' section.")
            continue
        content = "\n".join(
            line.strip() for line in sections[0].splitlines()[1:] if line.strip()
        )
        if not content or _has_placeholder(content):
            errors.append(f"PR template: Scope '{label}' is empty or contains a placeholder.")
        if label == "Out of scope":
            for line in content.splitlines():
                if line.startswith("-") and not re.search(
                    r"#\d+|\bnot planned\b|\bnone\b", line, re.IGNORECASE
                ):
                    errors.append(
                        "PR template: each out-of-scope item must reference an Issue "
                        "or state 'not planned'."
                    )

    acceptance_section = extracted.get("Acceptance criteria", "")
    acceptance_ids = re.findall(
        r"(?im)^\s*-\s*\[[ xX]\]\s*(AC\d+)\s*:",
        acceptance_section,
    )
    if not acceptance_ids:
        errors.append("PR template: Acceptance criteria must contain at least one AC<n> item.")
    if len(acceptance_ids) != len(set(acceptance_ids)):
        errors.append("PR template: Acceptance criteria contains duplicate AC IDs.")

    table_levels = {
        "Ownership changes": 3,
        "Invariant and acceptance → verification mapping": 3,
        "Protected / approval-sensitive paths touched": 3,
        "Documentation changes": 3,
        "Assumptions made during implementation": 3,
        "Verification": 2,
    }
    parsed: dict[str, tuple[list[str], list[list[str]]]] = {}
    for section_name, required_headers in template["table_headers"].items():
        parsed[section_name] = _validate_pr_table(
            body,
            section_name,
            table_levels[section_name],
            required_headers,
            errors,
        )

    mapping_header, mapping_rows = parsed.get(
        "Invariant and acceptance → verification mapping", ([], [])
    )
    if mapping_header:
        normalised_header = [_normalise(value) for value in mapping_header]
        try:
            id_index = normalised_header.index("id")
            method_index = normalised_header.index(
                "verification method and exact test / scenario"
            )
            result_index = normalised_header.index("result / evidence")
        except ValueError:
            id_index = method_index = result_index = -1

        mapped_ids: set[str] = set()
        if min(id_index, method_index, result_index) >= 0:
            for row in mapping_rows:
                if max(id_index, method_index, result_index) >= len(row):
                    continue
                ids = ID_PATTERN.findall(row[id_index])
                method = row[method_index]
                result = row[result_index]
                if not ids:
                    if not _has_placeholder(row[id_index]):
                        errors.append(
                            "Test ID mapping: each verification row must declare an AC<n> "
                            "or I<n> identifier, or use an explicit placeholder row."
                        )
                    continue
                if not method or _has_placeholder(method):
                    errors.append(
                        f"Test ID mapping: {', '.join(ids)} has no exact test or scenario."
                    )
                else:
                    markers = config["test_id_policy"]["accepted_verification_markers"]
                    has_marker = any(marker.lower() in method.lower() for marker in markers)
                    has_path = bool(re.search(
                        r"(?:tests?/|scenes/tests?/|[A-Za-z0-9_./-]+\.(?:cs|py|tscn))",
                        method,
                        re.IGNORECASE,
                    ))
                    has_named_test = bool(re.search(r"\b[A-Za-z_]\w*(?:Test|Tests)\b", method))
                    if not (has_marker or has_path or has_named_test):
                        errors.append(
                            f"Test ID mapping: {', '.join(ids)} must name a test or "
                            "an explicit manual/scenario verification."
                        )
                if not result or _has_placeholder(result):
                    errors.append(
                        f"Test ID mapping: {', '.join(ids)} must record a result state or evidence."
                    )
                mapped_ids.update(ids)

        for acceptance_id in acceptance_ids:
            if acceptance_id not in mapped_ids:
                errors.append(
                    f"Test ID mapping: Acceptance criterion {acceptance_id} has no verification row."
                )

    if config_changed and (required != "Yes" or status != "Approved"):
        errors.append(
            f"PR template: changes to {CONFIG_PATH} require explicit Approved design approval."
        )


def validate_agent_contract(
    root: Path, environment: Mapping[str, str] | None = None
) -> list[str]:
    """Run repository-specific mechanical workflow gates.

    Full C# call-graph analysis, design correctness, protected-path intent and owner
    judgment remain human-review responsibilities.
    """
    errors: list[str] = []
    selected_environment = {} if environment is None else environment
    config = _load_config(root, errors)
    if config is None:
        return errors

    _validate_role_discipline(root, config, errors)
    _validate_domain_dependencies(root, config, errors)

    event_name = selected_environment.get("GITHUB_EVENT_NAME", "")
    payload = _event_payload(selected_environment, errors)
    changed_paths = _changed_paths(root, event_name, payload, errors)
    _validate_forbidden_paths(changed_paths, config, errors)

    if event_name == "pull_request" and payload is not None:
        pull_request = payload.get("pull_request", {})
        body = pull_request.get("body") or ""
        config_changed = bool(changed_paths and CONFIG_PATH in changed_paths)
        _validate_pr_body(body, config, config_changed, errors)

    return errors
