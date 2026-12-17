# Instructions for Coding Agents

These instructions apply to coding agents working in this repository. Read the canonical project documents before making changes. The latest default branch is the implemented baseline; open Issues, plans and PRs are proposals until merged.

## Required context check

Before editing:
1. Read README.md, CONTRIBUTING.md, docs/WORKFLOW.md and docs/PROJECT-STATUS.md.
2. Read the active Issue, related PRs and only relevant design, architecture, testing and asset documents.
3. Inspect the actual branch, worktree, base commit, project configuration, affected scenes/resources, implementation and tests.
4. Trace the path from player input or external event through scene/script ownership to state change and presentation.
5. Confirm whether the requested behavior is implemented, partial or only proposed.

Do not assume that an Issue or design document proves behavior exists. If documentation and implementation disagree, verify against code, serialized scene/resource data, tests, configuration or runtime.

## Godot-specific discovery

Before changing Godot content:
- Locate the owning .tscn, .tres, script, input action, signal, resource UID and all relevant references.
- Inspect scene tree parent/child relationships, exported properties, node paths, signal connections, groups, collision layers/masks and input mappings when relevant.
- Treat .tscn, .tres, project.godot, .uid and .import files as structured project data.
- Preserve stable resource references and serialized identifiers. Renaming or moving a resource requires checking every affected reference.
- Do not edit generated import/cache content under .godot/ or build output under bin/ and obj/.
- Do not delete .uid or .import metadata as generic cleanup.
- Prefer Godot editor operations for complex scene/resource changes. Validate direct text edits by reopening/importing the project.

## Implementation guardrails

- Deliver a small, complete vertical slice rather than disconnected systems.
- Keep responsibilities cohesive and close to the feature that owns the behavior.
- Do not add managers, interfaces, factories, repositories, service locators, event buses or architecture layers without a concrete requirement.
- Do not prescribe a universal gameplay architecture. The template intentionally starts without GameSession, WorldClock, save system, inventory, event bus or global service.
- Preserve public contracts, scene paths, resource references, input actions and serialized IDs unless a deliberate migration is part of the task.
- Avoid unrelated refactoring, dependency changes and generated-file churn.
- Add tests for deterministic rules and meaningful integration boundaries.
- Update canonical documentation when behavior, setup, architecture, data, contracts, assets or workflow changes.

## Agent-owned execution

The agent owns repository exploration, technical implementation, debugging, automated tests, diff review, documentation synchronization, branch/PR maintenance and CI repair.

Ask the project owner only when a decision materially changes product intent, requires information unavailable in the repository/environment, or needs experiential judgment such as game feel or visual quality.

Never silently work on the default branch. Do not overwrite, reset or discard unrelated user changes. Do not merge a PR unless the repository owner explicitly authorizes it.

## Verification and reporting

Keep automated tests, Godot import/build/headless checks and manual playtesting distinct. Verify CI on the exact latest PR head SHA. If a check cannot run, state the concrete blocker and what remains unverified. Never claim success based only on code inspection or a successful compile.

## Learning mode

Context Check → Objective → Predict & Plan → Concept Walk → Implement → Verify → Reflect → Integrate / Document.

Explain code through problem → responsibility → data flow → outcome.
