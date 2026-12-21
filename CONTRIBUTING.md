# Contributing

Canonical development process: docs/WORKFLOW.md. Product intent: docs/PROJECT-VISION.md. Feature inventory and lifecycle: docs/FEATURE-CATALOG.md. Verified handoff: docs/PROJECT-STATUS.md.

## Before starting
Follow the task-level process in docs/WORKFLOW.md. Inspect the actual branch and worktree. Never work directly on the default branch.

## Branches
Use one focused branch per independently reviewable task, based on the latest default branch unless a documented dependency requires another base:
- `feat/<issue>-<kebab-case-description>`
- `fix/<issue>-<kebab-case-description>`
- `test/<issue>-<kebab-case-description>`
- `refactor/<issue>-<kebab-case-description>`
- `chore/<issue>-<kebab-case-description>`
- `docs/<kebab-case-description>` for documentation changes; an Issue prefix is optional: `docs/<issue>-<kebab-case-description>`

All non-docs branch types require an Issue number. CI enforces these formats.

Example: feat/5-test-arena-player-camera or docs/phase-1-documentation-foundation.

## Commits and PR titles
Use Conventional Commits: type(scope): description or type: description. Common types: feat, fix, docs, test, refactor, chore, build and ci.

Examples:
- feat(player): add normalized movement
- fix(camera): clamp mouse offset in viewport space
- docs(workflow): complete preview and verification process
- test(scene): validate player scene references

Keep commits coherent. Do not bundle unrelated formatting, generated files, dependency updates or cleanup. Use the same Conventional Commit form for PR titles.

## Code and project conventions
Use docs/GODOT-DEVELOPMENT.md as the single source for C#, naming, project structure, scene/resource ownership and Godot-specific changes. Use docs/ASSET-PIPELINE.md for asset provenance, licenses and import workflow.

## Verification
Use docs/VALIDATION.md for exact commands and static checks. Use docs/GODOT-TESTING.md to select unit, integration, regression and manual acceptance coverage. Record exact commands, environment, commit and results.

## Pull requests
Use the PR template. Explain outcome, scope, non-goals, implementation, acceptance criteria, verification evidence and documentation impact. Confirm CI passed on the exact latest PR head SHA. The owner reviews and merges; never merge without explicit authorization.

For this prototype, keep directly related workflow corrections in the active PR. Do not create a separate workflow-only PR unless the owner asks.
