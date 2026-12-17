# Working Workflow

Canonical end-to-end process for OnlineGame. Keep it lightweight: make small, verified progress toward a playable prototype without creating process overhead.

## 1. Context Check
- Read README.md, CONTRIBUTING.md, AGENTS.md, this file, docs/PROJECT-STATUS.md and docs/SESSION-LOG.md.
- Read docs/PROJECT-VISION.md and docs/FEATURE-CATALOG.md.
- Inspect the active Issue, related PRs, branch, latest default-branch commit and actual worktree.
- Read only relevant design, architecture, testing, asset and decision documents.
- Inspect actual scripts, scenes, resources, project settings, input actions and tests. An Issue or unmerged PR is not proof of implementation.
- Trace input/event → ownership → state change → feedback/presentation.
- Review open failures, previous attempts, owner decisions and next steps in docs/SESSION-LOG.md before investigating. Do not repeat a failed attempt without new evidence or a changed hypothesis.
- If docs and implementation disagree, verify against project data, code, tests or runtime.

Use docs/templates/context-check.md when a durable record is useful. Do not repeat already verified context unless it may have changed.

## 2. Objective and player journey
For meaningful work, establish outcome, affected player journey, current behavior/evidence, scope, non-goals, observable acceptance criteria, dependencies, assumptions, risks and verification plan.

Use GitHub Issues for work needing tracking. Issue types, project fields, triage and backlog rules are owned by docs/PROJECT-MANAGEMENT.md. Do not create an Issue for every trivial edit.

After a playtest, use the feedback-capture and triage process in docs/GODOT-TESTING.md. Do not turn every opinion into a feature request; preserve observations and evidence before deciding what to change.

## 3. Predict & Plan
Before meaningful coding, predict current behavior, identify the smallest useful outcome and sequence, state assumptions and evidence that could disprove them, and prefer a small vertical slice over disconnected infrastructure. Use MoSCoW when useful; see docs/PROJECT-MANAGEMENT.md for prioritization guidance. Use docs/templates/predict-and-plan.md when it improves clarity; not for trivial edits.

## 4. System Lifecycle Design
When a task introduces or changes a system, long-lived node/object, resource ownership, subscriptions/callbacks, session, scene transition or start/stop boundary, design its lifecycle before implementation. Follow docs/SYSTEM-LIFECYCLE.md and use docs/templates/system-lifecycle.md when the work is non-trivial.

At minimum, identify:
- Each affected system's responsibility, runtime owner, owned vs borrowed resources and authority.
- Dependencies and the conditions under which each dependency becomes valid/invalid.
- Initialize/Ready/Active/Shutdown/Cleanup behavior, allowed transitions and invariants. Use only applicable phases; do not add enums or state-machine code without a runtime need.
- Startup and shutdown order, including engine-managed callbacks and queued deletion behavior.
- Event timing, duplicate/late callbacks, partial initialization failure and dependency loss.
- Failure scenarios and focused lifecycle/regression tests.

Implementation order follows dependency order: build stable lower-level dependencies first, then owners/composition, then entry points and feedback. Shutdown normally stops dependents before disposing dependencies, but verify Godot's actual scene-tree and multiplayer behavior rather than reversing startup mechanically.

Do not create a lifecycle design for a stateless helper or a trivial local change. Keep the artifact proportional and update it when implementation changes ownership, dependencies or failure behavior.

## 5. Concept Walk
For unfamiliar or non-trivial code, explain:
1. Problem: what needs to happen?
2. Responsibility: which node/script/resource owns it, and why?
3. Data flow: where input/event data goes, what state changes and who presents the result.
4. Execution: trace one concrete example.
5. Alternatives: only those that materially change complexity, behavior or future constraints.

Explain why before syntax. Use short traces or diagrams when useful. Keep the explanation proportional to the task.

## 6. Preview and Risk Review
For meaningful feature, bug, refactor or architecture work, provide a concise preview using docs/templates/code-preview.md:
1. Current reality: actual implementation, callers, scene/resource ownership and observed behavior.
2. Target outcome.
3. Definite bugs: demonstrably incorrect behavior with evidence.
4. Conditional risks: possible failures and their triggering conditions.
5. Optional improvements: non-blocking suggestions.
6. Smallest coherent plan and expected files/dependencies.
7. Exact verification checks.

For code changes, add a concrete implementation preview before editing: proposed method/signature or state changes, ownership and data flow, scene/resource changes when relevant, failure handling, and the focused regression checklist. Use a short code snippet or focused diff when that makes the proposal easier to review; do not dump entire files unnecessarily. Wait for the owner's go-ahead unless the owner has already explicitly authorized implementation of that scope. A preview is not permission to change gameplay rules, public contracts or architecture beyond the approved scope.

Use the review classifications defined in docs/QUALITY-GATES.md. Do not invent problems. If the current approach is sound, say so. Do not expand scope to solve hypothetical future problems.

## 7. Approval Matrix

| Change type | Approval before implementation |
|---|---|
| Repository inspection, explanation, preview or test planning | Not required |
| Reversible maintenance or documentation correction inside an already approved scope | Not required; state the assumption |
| Gameplay rules, player-facing behavior or feature scope | Required |
| Architecture, ownership boundaries, public APIs/contracts or scene/resource contracts | Required |
| Persisted data, save format, network protocol or compatibility behavior | Required |
| New dependency, difficult-to-reverse technical choice or material scope expansion | Required |
| PR merge or any change to the default branch | Explicit owner authorization always required |

If the owner already authorized the exact implementation, do not ask again. When uncertain whether a change crosses an approval boundary, show the smallest decision and its consequences before proceeding.

The owner always retains merge authority. Never merge without explicit authorization.

## 8. Plan, Track and Branch
For meaningful work, record an Implementation Brief in the Issue or PR: current evidence, responsibilities/data flow, expected files/scenes/resources, acceptance/failure behavior, tests/docs, risks/dependencies/migration.

Start a focused branch from latest default branch unless a dependency requires another base. Never work directly on default. Follow CONTRIBUTING.md for branch names, Conventional Commits and PR conventions.

Use one PR per independently reviewable outcome. Keep directly related workflow corrections inside the active prototype PR when needed to complete it; do not open a separate process-only PR unless the owner requests it.

## 9. Implement
Keep responsibilities cohesive. Follow docs/GODOT-DEVELOPMENT.md for Godot/C# and resource ownership conventions. Preserve resource UIDs, paths, serialized identifiers and contracts unless an approved migration requires change. Validate external input at boundaries. Add tests for behavior changes and meaningful integration boundaries. Do not add multiplayer infrastructure, managers, event buses or generic frameworks merely because the game may need them later. Avoid unrelated refactors, generated churn and speculative polish.

## 10. Verify Before Review
Choose checks by the changed boundary. docs/VALIDATION.md owns exact static and CI commands; docs/GODOT-TESTING.md owns unit, integration, regression, manual and export test strategy; docs/QUALITY-GATES.md owns evidence requirements and Ready/Done criteria.

Inspect the full diff for scope creep, broken references, generated files, secrets and stale docs. Record exact commands, commit SHA, environment and results in docs/templates/verification.md. Allowed results: Passed, Failed, Blocked, Skipped, Not run.

### Autonomous CI feedback loop
- CI runs on every working-branch push and on pull requests targeting main.
- After each relevant push, inspect the workflow run for that exact commit. A missing run is not a pass.
- If a check fails, open the actual job/step log, diagnose from the error, make the smallest correction and rerun the affected checks. Do not stop at the first failed run or report completion while required checks are pending/failing.
- Do not hand off a task as complete until required CI is green on the latest branch commit. If a required check cannot run, record it as Blocked or Not run with the exact reason.
- Manual acceptance requiring the owner's machine, network or game-feel judgment is a separate gate. It remains outstanding until the owner supplies the result; CI success alone does not mark the feature Verified.

### Recovery rule
If the same defect remains after two focused correction attempts, stop patching. Do not continue by guessing. List assumptions, logs, reproduction steps, changes from both attempts, hypotheses ruled out and missing evidence. Ask for the smallest missing information; resume when the cause or next experiment is clear.

## 11. Reflect and Handoff
Summarize what changed and why, what was learned or disproved, complete/incomplete/deferred work, test results and unrun manual checks, remaining risks, docs/catalog updates and the next smallest step. Use docs/templates/reflect-and-handoff.md. Update docs/SESSION-LOG.md during the same work session when there are new errors, failed checks, runtime/playtest findings, owner decisions or unresolved work. Do not rely on chat history as the only record. Do not mark a feature Verified until acceptance criteria have actually been exercised.

## 12. Pull Request and Integration
A PR explains problem, outcome, implementation, decisions, scope, non-goals, acceptance criteria, verification evidence, documentation and limitations.

Before review: inspect the complete diff; check correctness, regressions, maintainability, security, tests, assets and docs; resolve feedback; rerun affected checks; confirm CI on exact latest head SHA; confirm acceptance criteria or clearly state outstanding manual acceptance; wait for explicit owner merge authorization.

Do not silently modify default branch or bypass failing checks. An open PR is not merged work.

After merge, inspect the default-branch tree and merge commit, synchronize docs/PROJECT-STATUS.md and docs/FEATURE-CATALOG.md from evidence, close completed Issues and remove obsolete branches when appropriate.

## 13. Quality Gates
Definition of Ready, Definition of Done and verification evidence are defined only in docs/QUALITY-GATES.md. Apply those criteria without duplicating their definitions here.

Implemented means code/content is merged. Verified means acceptance criteria have been exercised with recorded evidence.
