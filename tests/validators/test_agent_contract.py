from __future__ import annotations

import json
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest

from tools.validators.agent_contract import (
    _load_config,
    _validate_domain_dependencies,
    _validate_forbidden_paths,
    _validate_pr_body,
    _validate_role_discipline,
)

ROOT = Path(__file__).resolve().parents[2]


class AgentContractTests(unittest.TestCase):
    def _config(self) -> dict:
        errors: list[str] = []
        config = _load_config(ROOT, errors)
        self.assertIsNotNone(config, errors)
        self.assertEqual(errors, [])
        return config

    def test_current_contract_configuration_loads(self) -> None:
        self._config()

    def test_generated_artifact_paths_are_blocked_but_main_is_not_protected(self) -> None:
        config = self._config()
        errors: list[str] = []
        _validate_forbidden_paths(
            ["scripts/Main.cs", ".godot/imported/cache.ctex", "bin/Game.dll", "obj/project.assets.json"],
            config,
            errors,
        )
        self.assertEqual(len(errors), 3)
        self.assertFalse(any("scripts/Main.cs" in error for error in errors))

    def test_current_role_markers_pass_against_source(self) -> None:
        config = self._config()
        errors: list[str] = []
        _validate_role_discipline(ROOT, config, errors)
        self.assertEqual(errors, [])

    def test_current_domain_dependencies_use_declared_bomb_edges(self) -> None:
        config = self._config()
        errors: list[str] = []
        _validate_domain_dependencies(ROOT, config, errors)
        self.assertEqual(errors, [])


    def test_role_discipline_rejects_godot_api_in_domain_scope(self) -> None:
        with TemporaryDirectory() as temporary_directory:
            root = Path(temporary_directory)
            domain = root / "scripts/character/domain"
            domain.mkdir(parents=True)
            (domain / "CharacterState.cs").write_text(
                "using Godot; public sealed class CharacterState { }",
                encoding="utf-8",
            )
            config = {
                "role_markers": {
                    "domain": {
                        "paths": ["scripts/character/domain/**"],
                        "forbidden_patterns": [r"\busing\s+Godot\s*;"],
                    }
                }
            }
            errors: list[str] = []
            _validate_role_discipline(root, config, errors)
            self.assertTrue(any("forbidden construct" in error for error in errors))

    def test_domain_dependency_rejects_undeclared_project_type_reference(self) -> None:
        with TemporaryDirectory() as temporary_directory:
            root = Path(temporary_directory)
            character = root / "scripts/character/domain"
            network = root / "scripts/network"
            character.mkdir(parents=True)
            network.mkdir(parents=True)
            (character / "CharacterState.cs").write_text(
                "public sealed class CharacterState { private NetworkConnection _connection; }",
                encoding="utf-8",
            )
            (network / "NetworkConnection.cs").write_text(
                "public sealed class NetworkConnection { }",
                encoding="utf-8",
            )
            config = {
                "subsystems": [
                    {"name": "Character", "paths": ["scripts/character/**"]},
                    {"name": "Network", "paths": ["scripts/network/**"]},
                ],
                "dependency_edges": [],
                "domain_dependency_scopes": [
                    {"subsystem": "Character", "paths": ["scripts/character/domain/**"]},
                ],
            }
            errors: list[str] = []
            _validate_domain_dependencies(root, config, errors)
            self.assertTrue(any("Character -> Network" in error for error in errors))

    def test_domain_dependency_ignores_comments_and_string_literals(self) -> None:
        with TemporaryDirectory() as temporary_directory:
            root = Path(temporary_directory)
            character = root / "scripts/character/domain"
            network = root / "scripts/network"
            character.mkdir(parents=True)
            network.mkdir(parents=True)
            (character / "CharacterState.cs").write_text(
                """public sealed class CharacterState {
                    // NetworkConnection is documentation only
                    private const string Example = "NetworkConnection";
                }""",
                encoding="utf-8",
            )
            (network / "NetworkConnection.cs").write_text(
                "public sealed class NetworkConnection { }",
                encoding="utf-8",
            )
            config = {
                "subsystems": [
                    {"name": "Character", "paths": ["scripts/character/**"]},
                    {"name": "Network", "paths": ["scripts/network/**"]},
                ],
                "dependency_edges": [],
                "domain_dependency_scopes": [
                    {"subsystem": "Character", "paths": ["scripts/character/domain/**"]},
                ],
            }
            errors: list[str] = []
            _validate_domain_dependencies(root, config, errors)
            self.assertEqual(errors, [])

    def test_pr_body_maps_acceptance_ids_without_test_name_prefixes(self) -> None:
        config = self._config()
        errors: list[str] = []
        _validate_pr_body(self._valid_pr_body(), config, False, errors)
        self.assertEqual(errors, [])

    def test_pr_body_rejects_an_acceptance_id_without_a_mapping_row(self) -> None:
        config = self._config()
        body = self._valid_pr_body().replace(
            "| AC1 | Acceptance is observable |",
            "| I1 | Acceptance is observable |",
        )
        errors: list[str] = []
        _validate_pr_body(body, config, False, errors)
        self.assertTrue(any("Acceptance criterion AC1 has no verification row" in error for error in errors))

    def test_pr_body_rejects_a_pending_required_design_approval(self) -> None:
        config = self._config()
        body = self._valid_pr_body().replace(
            "**Approval required:** No", "**Approval required:** Yes"
        ).replace(
            "**Approval status:** Not required", "**Approval status:** Pending"
        ).replace(
            "**Approval evidence:** Not applicable", "**Approval evidence:** Awaiting decision"
        )
        errors: list[str] = []
        _validate_pr_body(body, config, False, errors)
        self.assertTrue(any("must be Approved" in error for error in errors))

    def test_contract_config_change_requires_explicit_approval(self) -> None:
        config = self._config()
        body = self._valid_pr_body()
        errors: list[str] = []
        _validate_pr_body(body, config, True, errors)
        self.assertTrue(any("require explicit Approved design approval" in error for error in errors))

    def test_an_approved_contract_config_change_passes_approval_gate(self) -> None:
        config = self._config()
        body = self._valid_pr_body().replace(
            "**Approval required:** No", "**Approval required:** Yes"
        ).replace(
            "**Approval status:** Not required", "**Approval status:** Approved"
        ).replace(
            "**Approval evidence:** Not applicable",
            "**Approval evidence:** Explicit owner approval recorded in the related Issue.",
        )
        errors: list[str] = []
        _validate_pr_body(body, config, True, errors)
        self.assertEqual(errors, [])

    @staticmethod
    def _valid_pr_body() -> str:
        return """## Summary
Add a focused workflow enforcement improvement.

## Related Issues
Related to #200.

## Context and decisions
- Current behavior / evidence: Existing PRs already record acceptance-to-verification mapping.
- Player journey: No gameplay change.
- Owner decisions or approvals: This change enforces the existing workflow.

## Design approval
- **Approval required:** No
- **Approval status:** Not required
- **Approval scope:** None; no gameplay or runtime architecture decision changes.
- **Approval evidence:** Not applicable.

## Scope
### In scope
- Add mechanical validation for the documented repository workflow.

### Out of scope
- Runtime architecture changes; not planned.

## Implementation
The validator checks declared paths, scoped dependency references, marked source roles and PR traceability.

## Design traceability
### Ownership changes
| State / behavior | Previous authoritative owner | New authoritative owner | Design decision / approval reference |
|---|---|---|---|
| None | N/A | N/A | No runtime ownership change. |

### Invariant and acceptance → verification mapping
| ID | Invariant / acceptance criterion | Verification method and exact test / scenario | Result / evidence |
|---|---|---|---|
| AC1 | Acceptance is observable | AgentContractTests.test_pr_body_maps_acceptance_ids_without_test_name_prefixes | Pending CI |

### Protected / approval-sensitive paths touched
| Path | Classification (Protected / Approval-sensitive) | Exact basis (owner policy or WORKFLOW §6 category) | Approval evidence |
|---|---|---|---|
| None | N/A | No explicitly protected or approval-sensitive path changed. | Not required |

### Documentation changes
| Document path | Section / claim changed | Why the change is required | Related approved design / code / test |
|---|---|---|---|
| None | N/A | No canonical design claim changed. | N/A |

### Assumptions made during implementation
| Assumption | Why it was necessary | Why it does not change an owner decision or approved scope |
|---|---|---|
| None | N/A | No implementation assumptions. |

## Acceptance criteria
- [ ] AC1: Each acceptance ID has an exact verification method in the mapping table.

## Verification
| Check | Command / scenario | Result |
|---|---|---|
| Validator | python tools/validate_project.py | Pending CI |

## Implementation checks and assets
- [x] Canonical docs updated, or reason recorded.
- [x] No generated cache, secrets or unrelated files included.

## Risks / limitations
- Static source analysis does not prove the complete C# call graph or design correctness.
"""


if __name__ == "__main__":
    unittest.main()
