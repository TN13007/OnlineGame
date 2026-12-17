# Contributing

Canonical process: docs/WORKFLOW.md. Product intent: docs/PROJECT-VISION.md. Feature inventory: docs/FEATURE-CATALOG.md. Verified handoff: docs/PROJECT-STATUS.md.

Context Check → Objective → Predict & Plan → Concept Walk → Preview / Risk Review → Owner Approval (when required) → Branch → Implement → Verify → Reflect → PR → Owner Review → Merge.

## Before starting
Read the active Issue, project status, workflow, project vision, feature catalog and relevant technical documents. Inspect the actual branch and worktree. Never work directly on the default branch.

## Branches
Use one focused branch per independently reviewable task, based on the latest default branch unless a documented dependency requires another base:
- feat/<issue>-<kebab-case-description>
- fix/<issue>-<kebab-case-description>
- docs/<issue>-<kebab-case-description>
- test/<issue>-<kebab-case-description>
- refactor/<issue>-<kebab-case-description>
- chore/<issue>-<kebab-case-description>

Example: feat/5-test-arena-player-camera.

## Commits and PR titles
Use Conventional Commits: type(scope): description or type: description. Common types: feat, fix, docs, test, refactor, chore, build and ci.

Examples:
- feat(player): add normalized movement
- fix(camera): clamp mouse offset in viewport space
- docs(workflow): complete preview and verification process
- test(scene): validate player scene references

Keep commits coherent. Do not bundle unrelated formatting, generated files, dependency updates or cleanup. Use the same Conventional Commit form for PR titles.

## Naming conventions
- Directories: lowercase snake_case.
- Godot scene/resource files (.tscn/.tres): lowercase snake_case.
- Other authored asset/resource filenames: lowercase snake_case.
- C# source filenames: PascalCase and match the primary C# type.
- C# types, methods, properties, events and constants: PascalCase.
- C# interfaces: I + PascalCase.
- C# private fields: _camelCase; locals and parameters: camelCase.
- Godot scene node names: PascalCase.
- InputMap action names: lowercase snake_case.
- Canonical documentation filenames retain their established names.

## Godot changes
Preserve resource UIDs and references. Search every scene, resource, script and project setting before renaming. Validate scene/resource edits by importing Godot. Do not commit .godot/, bin/, obj/ or machine-specific editor paths. Record asset provenance/license.

## Verification
Run README.md and docs/VALIDATION.md checks. For scene, resource, input, collision, animation, UI or transition changes, open Godot 4.7.2 .NET and exercise the affected player journey. Headless smoke is not manual acceptance. Record exact commands, environment, commit and results.

## Pull requests
Use the PR template. Explain outcome, scope, non-goals, implementation, acceptance criteria, verification evidence and documentation impact. Confirm CI passed on the exact latest PR head SHA. The owner reviews and merges; never merge without explicit authorization.

For this prototype, keep directly related workflow corrections in the active PR. Do not create a separate workflow-only PR unless the owner asks.
