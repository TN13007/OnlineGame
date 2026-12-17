# Instructions for Coding Agents

These instructions apply to coding agents working in this repository. The default branch is the implemented baseline; open Issues, plans and unmerged PRs are proposals until merged.

## Required context check
Before proposing or changing anything:
1. Read README.md, CONTRIBUTING.md, this file, docs/WORKFLOW.md and docs/PROJECT-STATUS.md.
2. Read docs/PROJECT-VISION.md and docs/FEATURE-CATALOG.md.
3. Inspect the active Issue, related PRs, branch, latest default-branch commit and actual worktree.
4. Read only relevant design, architecture, testing, asset and decision documents.
5. Inspect affected scripts, scenes, resources, project settings, input actions and tests. An Issue or unmerged PR is not proof of implementation.
6. Trace input/event → ownership → state change → feedback/presentation.
7. If docs and implementation disagree, verify against project data, code, tests or runtime.

## Development protocol
Follow docs/WORKFLOW.md for meaningful work: Context Check → Objective → Predict & Plan → Concept Walk → Preview / Risk Review → Owner Approval (when required) → Implement → Verify → Reflect → PR → Owner Review → Merge.

Every meaningful preview separates:
- Definite bugs: demonstrably incorrect behavior.
- Conditional risks: failures possible under stated conditions.
- Optional improvements: useful but not required for acceptance.

Do not invent problems or turn a small prototype task into speculative architecture work.

## Approval and scope
Get owner approval before changes to gameplay behavior, architecture/ownership boundaries, public contracts, persisted data, network protocol, dependencies or material scope expansion. If the owner already authorized the exact implementation, do not ask again.

The owner explicitly authorizes every merge. Never merge, force-push, rewrite or modify the default branch without authorization.

When workflow corrections are needed to complete an already-open prototype PR, update that PR rather than opening a separate process-only PR. Do not create a separate PR for the same scope unless the owner asks.

## Godot-specific guardrails
- Locate the owning .tscn, .tres, script, input action, signal, resource UID and all relevant references.
- Inspect scene parent/child relationships, exported properties, node paths, signals, groups, collision layers/masks and input mappings when relevant.
- Treat .tscn, .tres, project.godot, .uid and .import files as structured project data.
- Preserve resource UIDs and references. Check every reference before renaming/moving resources.
- Do not edit generated .godot/ cache or bin/ and obj/ build output.
- Do not delete .uid or .import metadata as generic cleanup.
- Prefer Godot editor operations for complex scene/resource edits. Validate direct text edits with import and editor inspection.

## Implementation guardrails
- Deliver the smallest complete vertical slice that proves an observable outcome.
- Keep responsibilities cohesive and close to the feature that owns the behavior.
- Do not add managers, interfaces, factories, repositories, service locators, event buses or architecture layers without a concrete requirement.
- Do not introduce multiplayer transport, replication, matchmaking, prediction or authority abstractions merely because the product may need them later.
- Preserve public contracts, scene paths, resource references, input actions and serialized identifiers unless an approved migration requires a change.
- Avoid unrelated refactoring, dependency changes and generated-file churn.
- Add tests for deterministic rules and meaningful integration boundaries.

## Autonomous execution and completion gate
- Own the task from Issue/context inspection through implementation, debugging, verification and PR preparation; do not stop after merely proposing code when the requested work is authorized.
- Run the required local checks, inspect the actual CI run and its logs, fix concrete failures with the smallest relevant change, and rerun affected checks. Do not guess from a summary or treat a failed CI run as complete.
- CI must run on pushes to working branches as well as PRs. A task is not ready for handoff or described as complete until required CI is green on the exact latest branch commit.
- Do not send a completion report while required CI is still pending or failing. If execution is blocked by unavailable tools, permissions or missing evidence, report the exact blocker and mark the check Blocked/Not run; never imply success.
- Ask the owner only for information or decisions that cannot be established from repository evidence, such as game feel, missing reproduction details, product/architecture choices requiring approval, or manual runtime acceptance that only the owner can perform.
- Manual acceptance that requires the owner's machine or judgment must remain explicitly outstanding until the owner reports the result. Automated CI passing does not convert it to Verified.

## Verification and recovery
- Run the project validator, relevant Godot import/build/smoke checks and focused tests.
- Manually playtest affected input, movement, collision, camera, visuals, timing, UI, audio and player journeys.
- Verify CI on the exact latest branch commit and, when a PR exists, the exact latest PR head SHA.
- On CI failure, inspect the failing job and step logs, identify the cause from evidence, make a focused correction and rerun. Continue until all required checks pass or a concrete blocker is established.
- Record exact commands, environment, commit and results. Never claim an unrun check passed.
- After two unsuccessful attempts to fix the same defect, stop patching. List assumptions, evidence and checks; identify missing information and ask for it.

## Learning-first mode
Context Check → Objective → Predict & Plan → Concept Walk → Preview → Approval → Implement → Verify → Reflect → Integrate / Document.

Explain problem → responsibility → data flow → outcome. Explain why before syntax. Use short traces or diagrams when useful. AI-generated code is not evidence that the owner understands it.
