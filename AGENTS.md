# Instructions for Coding Agents

These are mandatory agent rules. Subject-specific standards have one canonical home; do not copy them into this file.

## Required context check
Before proposing or changing anything, complete the Context Check in docs/WORKFLOW.md. That section is the canonical checklist for repository state, Issues/PRs, relevant documents, implementation evidence, scene/resource ownership and the affected player journey. This file adds agent-specific guardrails; it does not repeat the checklist.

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
Follow the verification and autonomous CI feedback-loop gates in docs/WORKFLOW.md, the acceptance criteria in docs/QUALITY-GATES.md, commands in docs/VALIDATION.md and playtest strategy in docs/GODOT-TESTING.md.
- Manual acceptance requiring the owner's machine, network or game-feel judgment remains outstanding until the owner supplies the result.
- Never claim an unrun check passed.

## Learning-first mode
Explain problem → responsibility → data flow → outcome. Explain why before syntax. Use short traces or diagrams when useful. AI-generated code is not evidence that the owner understands it.
