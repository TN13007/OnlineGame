# Development Workflow

Canonical end-to-end process for OnlineGame. Apply it in proportion to task risk. [AGENTS.md](../AGENTS.md) is the only mandatory AI entry point; this document supplies detail when planning, approval or verification requires it.

## 1. Task levels

| Level | Typical work | Required process |
|---|---|---|
| **Small** | Typo/link fix, one documentation paragraph, clearly local reversible change | Read AGENTS and the target. Make the minimal change and validate relevant links/conventions. No Issue, preview or unrelated project documents required. |
| **Normal** | A scoped bug or feature inside an established domain and contract | Read the related Issue/PR, affected source/tests and relevant domain document. Check branch/worktree/baseline. State outcome, scope, plan and tests. Preview behavior changes before implementation. |
| **Architectural** | Ownership/lifecycle, public contract, persisted data, network protocol, dependency, scene/resource contract or hard-to-reverse choice | Read this workflow, SYSTEM-LIFECYCLE, relevant ADR/domain docs and targeted historical evidence. Compare alternatives, preview risks and obtain owner approval before implementation. |

Do not read README, PROJECT-STATUS, FEATURE-CATALOG or the full SESSION-LOG for every task. Retrieve them only when their canonical information is needed.

## 2. Context and evidence

- Before changing files, inspect repository, branch, worktree, remote, related Issue/PR and actual latest \`main\` HEAD. Recheck \`main\` immediately before creating a branch; never rely only on a user-supplied SHA.
- Preserve existing/uncommitted work. If no local checkout is available, state that limitation; do not claim the working tree is clean.
- Code, scenes and resources on \`main\` prove integrated implementation. Issues define requested scope; unmerged branches/PRs are proposals; Vision/GDD records intent; test/log/playtest evidence proves only what was actually exercised.
- Read **Current unresolved findings** in SESSION-LOG only when the task touches the relevant subsystem. Search history by Issue, error, commit or subsystem when earlier evidence is needed; do not read the full archive by default.
- Trace the affected flow: input/event → owner → state change → feedback/presentation. When docs disagree with code, verify against source/tests/runtime. Do not silently rewrite an ADR or infer an unrecorded design decision.

## 3. Objective and plan

For Normal tasks, establish:
- Observable outcome and affected player journey.
- Current behavior and evidence from code/tests.
- Scope, non-goals, assumptions, dependencies and acceptance criteria.
- Smallest coherent steps and exact verification scenarios/commands.

Small tasks do not need an Implementation Brief or Concept Walk. For Normal tasks that change behavior, preview responsibilities, data flow, expected files, failure behavior and regression coverage before editing. Do not request approval again for the exact scope the owner has already approved.

For Architectural tasks, use [SYSTEM-LIFECYCLE.md](SYSTEM-LIFECYCLE.md) to identify responsibility, runtime owner, owned/borrowed resources, dependency validity, startup/shutdown order, late callbacks, failures and lifecycle tests. Design the boundary before code. Do not introduce enums, state machines or frameworks without a runtime need.

## 4. Approval matrix

| Change | Owner approval before implementation |
|---|---|
| Inspection, explanation, test planning, typo or local docs correction inside approved scope | Not required |
| Bug/feature preserving approved gameplay rules, ownership, public contracts and persisted format | No renewed approval; use proportional plan/preview |
| Gameplay rules, player-facing behavior or feature scope | Required |
| Architecture, ownership, public API/contract or scene/resource contract | Required |
| Persisted data/save format, network protocol or compatibility behavior | Required |
| New dependency, hard-to-reverse choice or material scope expansion | Required |
| Merge or any change to the default branch | Always requires explicit owner authorization |

When approval is needed, state proposal, reason, meaningful alternative, risks, affected files/scope and verification. The owner retains merge authority.

## 5. Branch and implementation

- Use one focused branch per independently reviewable outcome, based on latest verified \`main\`. Never work directly on the default branch.
- Follow [CONTRIBUTING.md](../CONTRIBUTING.md) for branch names, Conventional Commits and PR conventions. Documentation-only changes may use \`docs/<kebab-case-description>\` without an Issue number; other branch types require an Issue number. Never force-push or rewrite history.
- Use [PROJECT-MANAGEMENT.md](PROJECT-MANAGEMENT.md) for Issue/Epic/backlog tracking when useful; do not create an Issue for every trivial edit.
- Make the smallest coherent change. Do not bundle generated churn, cleanup, dependency changes or unrelated refactors. Do not add multiplayer infrastructure or abstractions solely for hypothetical future needs.
- Preserve resource UIDs, serialized identifiers, scene paths and public contracts unless an approved migration requires a change.

## 6. Verification

Choose checks for the actual changed boundary. [VALIDATION.md](VALIDATION.md) owns exact commands; [GODOT-TESTING.md](GODOT-TESTING.md) owns test/manual-playtest strategy; [QUALITY-GATES.md](QUALITY-GATES.md) owns evidence and Ready/Done criteria.

- Documentation: validate Markdown/internal links and run relevant repository validation.
- Code: run repository validation, focused regression/unit/integration tests, and import/build/smoke checks when the changed boundary requires them.
- Networking/lifecycle: test the correct process/peer and failure path. A single-process test does not establish multi-process replication.
- Record exact commands, environment, commit SHA and result: Passed, Failed, Blocked, Skipped or Not run.
- After a push, inspect CI for the exact latest branch SHA. A missing, pending or skipped run is not Passed.
- CI/build does not prove game feel or manual acceptance. Mark Verified only after acceptance criteria are exercised and evidence is recorded.

If the same defect remains after two focused correction attempts, stop patching. Record assumptions, reproduction, logs, both attempted changes, ruled-out hypotheses and missing evidence.

## 7. Reflection, handoff and PR

Handoff records what changed and why; checks, commit SHA and results; remaining manual acceptance; open risks/owner decisions; and the next smallest step. Update SESSION-LOG during the same work session when there is a failure, failed attempt, playtest finding or durable decision.

A PR states outcome, scope/non-goals, implementation, acceptance criteria, verification evidence and limitations. Review the complete diff, confirm links and scope, verify CI on the exact latest head SHA, and state outstanding manual gates. Never merge without owner authorization.
