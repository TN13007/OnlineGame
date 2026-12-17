# Instructions for Coding Agents

These are mandatory agent rules. Subject-specific standards have one canonical home; do not copy them into this file.

## Required context check
Before proposing or changing anything:
1. Read README.md, CONTRIBUTING.md, this file, docs/WORKFLOW.md and docs/PROJECT-STATUS.md.
2. Read docs/PROJECT-VISION.md and docs/FEATURE-CATALOG.md.
3. Inspect the active Issue, related PRs, branch, latest default-branch commit and actual worktree.
4. Read only the technical, testing, asset and decision documents relevant to the task.
5. Inspect affected scripts, scenes, resources, project settings, input actions and tests. An Issue or unmerged PR is not proof of implementation.
6. Trace input/event → ownership → state change → feedback/presentation.
7. If documentation and implementation disagree, verify against project data, code, tests or runtime.

## Required workflow
Follow docs/WORKFLOW.md for meaningful work. It owns the end-to-end lifecycle, preview, approval matrix, implementation, verification, recovery and integration process.

Every meaningful preview must separate:
- Definite bugs supported by evidence.
- Conditional risks with their triggering conditions.
- Optional improvements that are not acceptance blockers.

Do not invent problems or expand a small prototype task into speculative architecture work.

## Scope and approval
- Get owner approval before changing gameplay behavior, architecture/ownership boundaries, public contracts, persisted data, network protocol, dependencies or materially expanding scope.
- If the owner already authorized the exact implementation, do not ask again.
- Never merge, force-push, rewrite or modify the default branch without explicit owner authorization.
- Keep directly related workflow corrections inside the active prototype PR. Do not create a separate process-only PR unless the owner asks.
- Prefer the smallest complete vertical slice that proves an observable outcome.
- Do not add managers, interfaces, factories, repositories, service locators, event buses or architecture layers without a concrete requirement.
- Avoid unrelated refactoring, dependency changes and generated-file churn.

## Godot project rules
Follow docs/GODOT-DEVELOPMENT.md for C#, project structure, scene/resource ownership, naming, UID/reference preservation and editor workflow.
- Treat .tscn, .tres, project.godot, .uid and .import files as structured project data.
- Search all references before moving or renaming resources.
- Do not edit generated .godot/ cache or bin/ and obj/ build output.
- Do not delete .uid or .import metadata as generic cleanup.
- Validate direct scene/resource text edits with Godot import and editor inspection where applicable.

## Verification and completion
Follow docs/QUALITY-GATES.md, docs/VALIDATION.md and docs/GODOT-TESTING.md.
- Run the required local checks, inspect the actual CI run and its logs, and fix concrete failures with the smallest relevant change.
- CI must run on working-branch pushes and PRs. A task is not ready for handoff until required CI is green on the exact latest branch commit and exact PR head.
- A missing workflow run is not a pass. Do not report completion while required CI is pending or failing.
- Manual acceptance requiring the owner's machine, network or game-feel judgment remains outstanding until the owner supplies the result.
- Record exact commands, environment, commit and results. Never claim an unrun check passed.
- After two unsuccessful focused attempts to fix the same defect, stop patching. List assumptions, logs, reproduction steps, hypotheses and missing evidence; ask for the smallest missing information.

## Learning-first mode
Explain problem → responsibility → data flow → outcome. Explain why before syntax. Use short traces or diagrams when useful. AI-generated code is not evidence that the owner understands it.
