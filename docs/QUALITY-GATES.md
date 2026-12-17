# Quality Gates

Quality gates are evidence requirements, not a fixed list of tools. Apply the smallest set that proves changed behavior.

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
| Unit | Deterministic rules in isolation | Pure C# calculations, state rules |
| Integration | Real collaborating components | Scene composition, resource loading, lifecycle |
| Contract | Compatibility with a defined interface/data format | Save schema, resource contract, network message |
| End-to-end | A complete player journey | Enter area → interact → receive result |
| Smoke | Critical entry point starts | Import, main scene startup, exported build startup |
| Manual acceptance | Human judgment | Input feel, visual readability, timing, audio, multiplayer behavior |

Do not create placeholder tests that assert nothing.

## Risk-based test design
Consider normal behavior, invalid/missing input, boundaries, state invariants, nearby regressions and meaningful combinations. A test should fail when intended behavior breaks.

## Review classifications
- Definite bug: incorrect behavior demonstrated by code, test, reproduction or runtime evidence.
- Conditional risk: plausible failure under a stated condition, not yet observed.
- Optional improvement: non-blocking quality or maintainability suggestion.

Do not present optional improvements as blockers or invent hypothetical defects.

## Bug triage
Severity describes impact; Priority describes urgency.
- Severity: Blocker, Critical, Major, Minor, Trivial.
- Priority: Critical, High, Medium, Low.

A reproducible bug includes version/commit, platform, steps, expected/actual behavior, evidence and affected player journey. Track uncertain reproduction as an investigation, not an assumed cause.

## Recovery after repeated failure
After two unsuccessful focused attempts to fix the same defect, stop patching. Preserve logs/test evidence, list assumptions and hypotheses checked, then request missing information or a new diagnostic experiment.

## Evidence
Record commit SHA, branch, exact command/scenario, Godot/.NET/Python versions, platform, result, logs/screenshots and remaining limitations. Allowed results: Passed, Failed, Blocked, Skipped, Not run.

A headless startup test does not prove gameplay, visual quality, game feel or multiplayer correctness. See docs/GODOT-TESTING.md and docs/VALIDATION.md.
