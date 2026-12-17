# Contributing

Use docs/WORKFLOW.md as the end-to-end delivery process and docs/PROJECT-STATUS.md as the current verified handoff.

**Issue → Branch → Focused commits → Local verification → Pull Request / CI → Owner review → Merge**

## Before starting

Read the active Issue, project status, workflow and relevant technical/design documents. Inspect the actual branch and worktree. Do not start from stale assumptions or work directly on the default branch.

## Branches

Use one focused branch per independently reviewable task:
- feat/<issue>-<description>
- fix/<issue>-<description>
- docs/<issue>-<description>
- test/<issue>-<description>
- refactor/<issue>-<description>
- chore/<issue>-<description>

## Commits

Use Conventional Commits and keep each commit coherent. Do not bundle unrelated formatting, generated files, dependency updates or cleanup into a feature.

## Godot project changes

- Keep scene and resource names consistent with project conventions.
- Use PascalCase for C# types and members; see docs/GODOT-DEVELOPMENT.md.
- Preserve resource UIDs and references. Validate scene/resource edits by importing the project in Godot.
- Do not commit .godot/, bin/, obj/ or machine-specific editor paths.
- Keep authored asset source files and licensing/provenance information.

## Verification

Run the local checks in README.md and docs/GODOT-TESTING.md. For scene, resource, input, collision, animation, UI or transition changes, open the project in Godot 4.7.2 .NET and exercise the affected journey. A headless smoke test does not prove gameplay behavior or game feel.

Record exact commands, environment, commit and results. Distinguish automated checks from manual acceptance.

## Pull Requests

Use the PR template. Explain the problem, outcome, scope, non-goals, implementation, acceptance criteria, verification evidence and documentation impact. Link Issues accurately. The repository owner reviews and merges PRs.
