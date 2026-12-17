# Quality Gates

Quality gates are evidence requirements, not a fixed list of tools.

## QA and QC

- **QA (Quality Assurance):** prevent defects through clear requirements, acceptance criteria, design review, coding standards and risk-based test planning.
- **QC (Quality Control):** detect defects by running tests, importing scenes/resources, inspecting builds, reproducing bugs and performing acceptance checks.

QA starts before implementation; QC produces evidence about a specific change or build.

## Definition of Ready

A work item is ready when its outcome, scope, non-goals and observable acceptance criteria are clear; important dependencies and decisions are known; and a proportionate verification plan exists.

## Definition of Done

A tracked change is done when acceptance criteria are met; relevant automated checks pass or gaps are explicitly accepted; required manual acceptance is recorded; the diff is focused and reviewed; canonical documentation is synchronized; and the PR is merged and Issue closed when GitHub tracking is used.

## Verification levels

| Level | Establishes | Examples |
|---|---|---|
| Unit | Deterministic rules in isolation | Pure C# calculations, validators, state rules |
| Integration | Real collaborating components | Scene composition, resource loading, persistence boundary |
| Contract | Compatibility with a defined interface/data format | Save schema, resource contract |
| End-to-end | A complete player journey | Enter area → interact → receive result |
| Smoke | Critical entry point starts | Import, main scene startup, exported build startup |
| Manual acceptance | Human judgment | Input feel, visual readability, timing, animation, audio |

Choose levels by risk. Do not add tests merely to increase test count.

## Risk-based test design

Consider normal behavior, invalid/missing/unavailable input, boundaries, state invariants, regression cases and meaningful combinations of conditions. A test should fail when the intended behavior breaks.

## Bug triage

Severity describes impact; Priority describes urgency. A reproducible bug includes version/commit, platform, steps, expected and actual behavior, evidence and affected player journey. Track uncertain reproduction as an investigation rather than inventing a cause.

## Evidence

Record commit SHA, branch, exact command or manual scenario, Godot/.NET versions, platform, result, logs/screenshots and remaining limitations. Distinguish Passed, Failed, Blocked, Skipped and Not run.

A headless startup test does not prove interactive gameplay, visual quality or game feel. See docs/GODOT-TESTING.md.
