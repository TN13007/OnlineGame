# Working Workflow

This document defines the end-to-end delivery process for this Godot C# project.

## 1. Establish context

Before changing anything:
- Read README.md, CONTRIBUTING.md, AGENTS.md, this file and docs/PROJECT-STATUS.md.
- Inspect branch, worktree, latest default-branch commit, open Issues and PRs.
- Read only relevant product, design, architecture, testing and asset documents.
- Inspect actual scripts, scenes, resources and tests. An Issue or unmerged PR is not proof of implementation.
- If documentation and implementation disagree, verify against project data, code, tests or runtime.

## 2. Define the outcome

For meaningful work, establish objective, current behavior, scope/non-goals, observable acceptance criteria, dependencies/risks and verification. Use GitHub Issues for work that needs tracking. Prioritize by player journey and risk. Do not create an Issue for every trivial edit.

## 3. Plan before implementation

For work with meaningful design or technical impact, write a short Implementation Brief in the Issue or PR:
1. Evidence about current behavior and relevant scenes/scripts/resources.
2. Proposed responsibilities and data flow.
3. Expected files, scenes, resources and components affected.
4. Acceptance criteria and failure behavior.
5. Test and documentation strategy.
6. Risks, dependencies and migration considerations.

Product/design documents explain what experience is intended and why. Implementation documents explain how the current system works and how to change it safely.

Prefer the smallest vertical slice that proves a meaningful outcome. Avoid speculative abstractions, oversized orchestrators, duplicated documentation and unrelated cleanup.

## 4. Branch and implement

- Never perform task work directly on the default branch.
- Start from the latest default branch unless a dependency requires another base.
- Use focused branch names and coherent commits.
- Preserve unrelated user changes.
- Follow existing Godot/C# conventions and resource ownership.
- Validate external input at system boundaries.
- Add/update tests with behavior changes.

## 5. Verify before review

Run focused tests, the relevant full suite, C# build, Godot resource import, headless smoke checks and applicable validators. Open the editor and manually exercise changed gameplay when automation cannot establish behavior. Inspect the final diff for scope creep, broken resource references, generated files, secrets and stale documentation.

Record exact commands, commit SHA, environment and observed results. Report Passed, Failed, Blocked, Skipped or Not run. A successful build is not proof that a feature behaves correctly.

## 6. Pull Request and integration

A PR explains the problem, outcome, implementation, important decisions, scope, non-goals, acceptance criteria, verification evidence, documentation changes and limitations.

Before merge:
- Review the complete diff.
- Check correctness, regressions, maintainability, security, tests, assets and documentation.
- Resolve feedback and rerun affected checks.
- Confirm required CI checks passed on the exact latest PR head SHA.
- Merge only when acceptance criteria are met and repository policy permits it.

Do not silently push to, rewrite or modify the default branch. Do not bypass failing required checks.

## 7. Synchronize documentation and close the loop

Update canonical documents in the same PR where practical:
- Product behavior and design decisions → design/product document.
- Responsibilities, data flow, contracts and schemas → technical document.
- Setup, configuration and usage → README or setup guide.
- Testing and acceptance rules → testing guide.
- Asset source, import and license → asset pipeline.
- Current implemented state, blockers and next handoff → docs/PROJECT-STATUS.md.

After merge, inspect the resulting default-branch tree and merge commit, verify docs match the merged behavior, update project status and close completed Issues. Remove obsolete branches when appropriate.

## 8. Learning-first mode

Context Check → Objective → Predict & Plan → Concept Walk → Implement → Verify → Reflect → Integrate / Document.

Explain code through problem → responsibility → data flow → outcome.

## Definition of Done

A tracked task is done when acceptance criteria are met; relevant checks pass or accepted gaps are recorded; required manual verification is complete or explicitly outstanding; the diff is focused and reviewed; documentation is synchronized; and the PR is merged and Issue closed when GitHub tracking is used.
