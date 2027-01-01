# Quality Gates

Quality gates define the evidence needed to accept work. They are not a fixed list of tools; apply the smallest set that proves the changed behavior.

## QA and QC
- QA (Quality Assurance): prevent defects through requirements, acceptance criteria, design review, coding standards and risk-based test planning.
- QC (Quality Control): detect defects through tests, imports, builds, reproduction and acceptance checks.

## Definition of Ready
- Intended outcome and affected player journey are clear.
- Scope and non-goals are explicit.
- Acceptance criteria describe observable, testable behavior.
- Dependencies, assumptions and owner decisions are known or tracked.
- A proportionate verification plan exists.

## Definition of Done
- Acceptance criteria are met.
- Relevant automated checks pass or gaps are explicitly accepted.
- Required manual acceptance is recorded; unrun checks remain visible.
- Full diff is focused and reviewed.
- Canonical documentation and feature status are synchronized.
- PR is merged and Issue closed when GitHub tracking is used.

A successful build alone does not establish that a feature is done.

## Verification levels
| Level | Establishes | Examples |
|---|---|---|
| Static validation | Repository conventions and structure | Naming, Markdown links, scene references, InputMap keys |
| Unit | Deterministic rules in isolation | Pure calculations and validator rules |
| Integration | Real collaborating components | Scene composition, resource loading, lifecycle |
| Contract | Compatibility with a defined interface/data format | Save schema, resource contract, network message |
| End-to-end | A complete player journey | Enter area → interact → receive result |
| Smoke | Critical entry point starts | Import, main scene startup, exported build startup |
| Manual acceptance | Human judgment | Input feel, visual readability, timing, audio, multiplayer behavior |

Do not create placeholder tests that assert nothing. docs/VALIDATION.md owns commands; docs/GODOT-TESTING.md owns test selection and manual playtest strategy.

## Review classifications
- Definite bug: incorrect behavior demonstrated by code, test, reproduction or runtime evidence.
- Conditional risk: plausible failure under a stated condition, not yet observed.
- Optional improvement: non-blocking quality or maintainability suggestion.

Do not present optional improvements as blockers or invent hypothetical defects.

## Bug triage and recovery
Severity, Priority and bug-report requirements are defined in docs/PROJECT-MANAGEMENT.md. The recovery procedure after repeated failed attempts is defined in docs/WORKFLOW.md.

## Evidence
Record commit SHA, branch, exact command/scenario, Godot/.NET/Python versions, platform, result, logs/screenshots and remaining limitations. Allowed result values: Passed, Failed, Blocked, Skipped, Not run.

A headless startup test does not prove gameplay, visual quality, game feel or multiplayer correctness.

## Current GitHub enforcement snapshot
Checked against the active repository ruleset on 2026-12-18:
- MainProtect is active for the default branch.
- Pull requests are required; branch deletion and non-fast-forward updates are blocked.
- Required status checks are currently empty, and the ruleset requires zero approving reviews.
- Therefore CI passing is a documented process gate, not yet a GitHub-enforced merge gate. The owner-only merge rule is also process-level, not technically enforced by this ruleset.
- The CI workflow also runs the repository's mechanical agent-contract checks for declared generated-artifact paths, configured domain type references, configured role constraints and PR-body approval/traceability completeness. These checks fail the CI job when violated, but they are not merge-blocking status checks until MainProtect requires the corresponding check.

Do not describe CI or owner-only merge as technically enforced until the repository settings actually enforce them.
