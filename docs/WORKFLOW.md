# Working Workflow

This document defines the end-to-end delivery process for this Godot C# game. It is deliberately lightweight: the goal is to make small, verified progress toward a playable prototype, not to create process overhead.

## 1. Context Check

Before proposing or changing anything:
- Read README.md, CONTRIBUTING.md, AGENTS.md, this file and docs/PROJECT-STATUS.md.
- Read docs/PROJECT-VISION.md and docs/FEATURE-CATALOG.md to understand intent and current feature status.
- Inspect the active Issue, related PRs, branch, latest default-branch commit and actual worktree.
- Read only relevant product, design, architecture, testing and asset documents.
- Inspect actual scripts, scenes, resources, project settings, input actions and tests. An Issue or unmerged PR is not proof of implementation.
- Trace the affected player journey from input/event → ownership → state change → feedback/presentation.
- If documentation and implementation disagree, verify against project data, code, tests or runtime.

## 2. Define the outcome

For meaningful work, establish:
- The player-visible or technical outcome.
- Current behavior and evidence.
- Scope and explicit non-goals.
- Observable acceptance criteria.
- Dependencies, assumptions and risks.
- How the result will be verified.

Use GitHub Issues for work that needs tracking. Use Epics for outcomes spanning multiple deliverables; Features for coherent player-visible capabilities; Tasks for bounded work; Bugs for reproducible defects; Spikes for time-boxed uncertainty; QA Issues for acceptance/regression passes; Product Decision Issues for choices requiring owner judgment.

Prioritize by player journey, gameplay value, risk reduction and dependency. Use MoSCoW for release scope when it helps. Do not create an Issue for every trivial edit.

## 3. Preview before implementation

For meaningful feature, bug, refactor or architecture work, do not jump straight into code. First provide a concise preview containing:

1. **Current reality:** relevant implementation, callers, scene/resource ownership and observed behavior.
2. **Target outcome:** what should change from the player's perspective.
3. **Review:** definite bugs, conditional risks and optional improvements, clearly separated.
4. **Smallest plan:** the minimum coherent vertical slice, expected files and dependencies.
5. **Verification:** exact automated and manual checks that can prove acceptance.

Do not invent problems to fill a review. If the current approach is sound, say so. Do not expand scope to solve hypothetical future problems.

## 4. Approval gate

Wait for the project owner's approval before implementing when the change:
- Alters gameplay behavior or player-facing rules.
- Changes architecture, ownership boundaries or public contracts.
- Changes persisted data, save formats, network protocol or compatibility.
- Adds dependencies or makes a difficult-to-reverse technical choice.
- Materially expands the agreed scope.

If the owner has already explicitly authorized implementation, continue without asking again. For low-risk, reversible maintenance within an explicitly authorized task, state the assumption and proceed.

Never treat a proposed plan, draft feature or unmerged PR as approved product behavior.

## 5. Plan and branch

For meaningful work, record an Implementation Brief in the Issue or PR:
- Evidence about current behavior and relevant scenes/scripts/resources.
- Proposed responsibilities and data flow.
- Expected files, scenes, resources and components affected.
- Acceptance criteria and failure behavior.
- Test and documentation strategy.
- Risks, dependencies and migration considerations.

Start a focused branch from the latest default branch unless a dependency requires another base. Never perform task work directly on the default branch. Use the branch and commit conventions in CONTRIBUTING.md.

Prefer the smallest vertical slice that proves a meaningful outcome. Avoid speculative abstractions, oversized orchestrators, duplicated documentation and unrelated cleanup.

## 6. Implement

- Keep responsibilities cohesive and close to the feature that owns the behavior.
- Follow existing Godot/C# conventions and resource ownership.
- Preserve stable resource references, serialized identifiers and existing contracts unless migration is part of the approved task.
- Validate external input at system boundaries.
- Add/update tests with behavior changes.
- Keep gameplay, networking and presentation concerns no more abstract than current requirements justify.
- Do not add multiplayer infrastructure, managers, event buses or generic frameworks merely because the game may need them later.

## 7. Verify before review

Choose checks based on the changed boundary:
- Focused unit tests for deterministic rules.
- Integration tests for real collaborating components and scene/resource composition.
- Godot import and C# build.
- Headless startup smoke checks.
- Manual playtest for input, movement, aiming, shooting, collisions, timing, visual readability, UI, audio and complete player journeys.

Run the relevant full suite when appropriate. Inspect the final diff for scope creep, broken resource references, generated files, secrets and stale documentation.

Record exact commands, commit SHA, environment and observed results. Report each check as Passed, Failed, Blocked, Skipped or Not run. A successful build is not proof that a feature behaves correctly. See docs/GODOT-TESTING.md and docs/QUALITY-GATES.md.

## 8. Pull Request and integration

A PR explains the problem, outcome, implementation, important decisions, scope, non-goals, acceptance criteria, verification evidence, documentation changes and limitations.

Before merge:
- Review the complete diff.
- Check correctness, regressions, maintainability, security, tests, assets and documentation.
- Resolve feedback and rerun affected checks.
- Confirm required CI checks passed on the exact latest PR head SHA.
- Confirm acceptance criteria are met.
- Wait for explicit project-owner merge authorization.

Do not silently push to, rewrite or modify the default branch. Do not bypass failing required checks.

## 9. Synchronize documentation and close the loop

Update canonical documents in the same PR where practical:
- Product intent, player experience and scope → docs/PROJECT-VISION.md.
- Feature inventory and lifecycle → docs/FEATURE-CATALOG.md.
- Responsibilities, data flow, contracts and schemas → relevant technical document.
- Setup, configuration and usage → README or setup guide.
- Testing and acceptance rules → docs/GODOT-TESTING.md / docs/QUALITY-GATES.md.
- Asset source, import and license → docs/ASSET-PIPELINE.md.
- Current implemented state, blockers and next handoff → docs/PROJECT-STATUS.md.

After merge, inspect the resulting default-branch tree and merge commit, verify docs match the merged behavior, update project status and close completed Issues. Remove obsolete branches when appropriate.

## 10. Learning-first mode

Context Check → Objective → Predict & Plan → Concept Walk → Implement → Verify → Reflect → Integrate / Document.

Explain code through problem → responsibility → data flow → outcome. Prefer small execution traces, diagrams or timelines when they clarify behavior. Explain why a decision is made before presenting syntax when the owner is learning a concept. State what is complete, incomplete and how to verify it. AI-generated code is not evidence that the project owner understands it.

## Definition of Ready

A work item is ready when the outcome, scope, non-goals and observable acceptance criteria are clear; important dependencies and decisions are known; and a proportionate verification plan exists.

## Definition of Done

A tracked task is done when acceptance criteria are met; relevant checks pass or gaps are explicitly accepted; required manual acceptance is complete or explicitly outstanding; the diff is focused and reviewed; canonical documentation is synchronized; and the PR is merged and Issue closed when GitHub tracking is used.
