# AGENTS.md

This is the repository's single AI entry point. Read this file once at the start of a task. Then navigate to the relevant source code and documentation using the rules below.

## Sources of truth and decision authority

- The repository owner decides gameplay, architecture, acceptance criteria and merge approval. AI may implement only the approved scope.
- Code, scenes and resources on \`main\` represent the integrated implementation. An Issue describes a requirement; an unmerged PR or branch is a proposal; Vision describes product intent.
- When documentation conflicts with code, inspect the relevant source, scene and tests. Do not modify an ADR or infer an owner decision that has not been confirmed.
- A test or log proves only the scenario that was actually executed. Passing CI does not replace manual playtesting.
- Never claim to have read, changed, run or verified anything without evidence.

## Task levels

| Level | Examples | Reading procedure |
|---|---|---|
| **Small** | Typo, link, one documentation passage, an obvious local fix | Read only the target file and the relevant validator. |
| **Normal** | Bug or feature with clear scope inside an existing boundary | Read the Issue/PR and locate affected source/tests first. Open a domain document only when needed to confirm a contract, ownership, invariant or lifecycle that the source does not establish. |
| **Architectural** | Change to ownership/lifecycle, API, persisted data, network protocol, dependency, scene contract or a difficult-to-reverse decision | Perform Analysis (§4) and Detailed Design (§5) in WORKFLOW; read only the relevant sections of SYSTEM-LIFECYCLE, ADRs and domain documents; investigate and compare alternatives, risks and validation; obtain owner approval before implementation. |

## Reading workflow

1. Classify the task, identify the subsystem and locate affected code first (search classes/methods under \`scripts/\`, related scenes/resources and \`tests/\`).
2. Open **one** domain document from the table below when ownership, invariants, lifecycle or contracts need clarification. Find the relevant heading first, then read only the applicable section.
3. Open additional documents only when the task actually crosses another boundary. State which dependency or question requires the additional source.
4. Do not read these by default: \`docs/history/\`, \`SESSION-LOG\`, \`PROJECT-STATUS\`, \`FEATURE-CATALOG\`, \`PROJECT-VISION\`.
5. Stop reading when sufficient evidence exists for the scope and acceptance criteria. Do not reload unchanged files or files already fully available in the current context.

| Task area | Source to inspect first | Primary domain document |
|---|---|---|
| Character, health, movement, Player control | \`scripts/character/\`, \`scripts/player/\` | [CHARACTER](docs/CHARACTER-ARCHITECTURE.md) |
| Inventory, slots, stacks, item selection | \`scripts/character/CharacterInventory.cs\` | [INVENTORY](docs/INVENTORY-ARCHITECTURE.md) |
| Items, firearms, melee weapons and item runtimes | \`scripts/items/\`, \`scripts/combat/\` | [ITEM](docs/ITEM-ARCHITECTURE.md) |
| Match, Round, score, economy | \`scripts/match/\`, \`scripts/round/\` | [MATCH](docs/MATCH-ARCHITECTURE.md) |
| Room, lobby, reconnect | \`scripts/lobby/\` | [ROOM](docs/ROOM-ARCHITECTURE.md) |
| Bomb and objective mode | \`scripts/modes/\` | [MODE](docs/MODE-ARCHITECTURE.md) |
| RPC, authority, replication | \`scripts/network/\`, \`*Network.cs\` | [NETWORK](docs/NETWORK-ARCHITECTURE.md) |
| Vision, FOV, production visibility | \`scripts/vision/\` | [ARCHITECTURE-MAP – Vision and visibility](docs/ARCHITECTURE-MAP.md#vision-and-visibility); detailed lifecycle: [SYSTEM-LIFECYCLE](docs/SYSTEM-LIFECYCLE.md) |
| Standalone Vision prototype | \`scripts/vision/\`, \`scenes/tests/\` | [VISION-PROTOTYPE](docs/VISION-PROTOTYPE.md) |

### Open additional references only when needed

- C# naming, class responsibilities, encapsulation, folder/scene conventions: [GODOT-DEVELOPMENT](docs/GODOT-DEVELOPMENT.md).
- Analysis, Detailed Design, approval and workflow: [WORKFLOW](docs/WORKFLOW.md); branches, commits and PRs: [CONTRIBUTING](CONTRIBUTING.md).
- Ownership, startup/shutdown, reset, disconnect, reconnect and late callbacks: [SYSTEM-LIFECYCLE](docs/SYSTEM-LIFECYCLE.md), relevant sections only.
- Overall orchestration or cross-subsystem dependencies: [ARCHITECTURE-MAP](docs/ARCHITECTURE-MAP.md), [DEPENDENCY-MATRIX](docs/DEPENDENCY-MATRIX.md).
- Proposed Player/Character contracts: [PLAYER-CHARACTER-FLOW-CONTRACTS](docs/PLAYER-CHARACTER-FLOW-CONTRACTS.md). This is a proposal; inspect source to determine the current implementation.
- Test strategy/manual playtesting: [GODOT-TESTING](docs/GODOT-TESTING.md); commands/validators: [VALIDATION](docs/VALIDATION.md); evidence/Ready/Done: [QUALITY-GATES](docs/QUALITY-GATES.md).
- Audit/refactor prioritization: [ARCHITECTURE-AUDIT-MATRIX](docs/ARCHITECTURE-AUDIT-MATRIX.md), [SUBSYSTEM-ARCHITECTURE-REVIEW](docs/SUBSYSTEM-ARCHITECTURE-REVIEW.md). These are review baselines, not automatically the target architecture.
- Product intent/feature state/backlog: [PROJECT-VISION](docs/PROJECT-VISION.md), [FEATURE-CATALOG](docs/FEATURE-CATALOG.md), [PROJECT-MANAGEMENT](docs/PROJECT-MANAGEMENT.md); open only the source required for the task.
- Briefs/templates: [PRODUCT-BRIEF-TEMPLATE](docs/PRODUCT-BRIEF-TEMPLATE.md), [IMPLEMENTATION-BRIEF-TEMPLATE](docs/IMPLEMENTATION-BRIEF-TEMPLATE.md). Use the template appropriate to the task type.
- Map authoring: [MAP-AUTHORING](docs/MAP-AUTHORING.md); asset/license: [ASSET-PIPELINE](docs/ASSET-PIPELINE.md); release/export: [RELEASE](docs/RELEASE.md); balance: [BALANCE-SIMULATION](docs/BALANCE-SIMULATION.md).
- ADRs: [Decision Records](docs/decisions/README.md) and the specific relevant ADR; do not read every ADR by default.
- Findings/handoff: [SESSION-LOG](docs/SESSION-LOG.md); consult archives only for a specific Issue, subsystem, defect or commit.
- \`docs/ai/\` is a shared reference workflow kit. It is not an entry point or a second canonical source. Open it only when a shared topic is not defined by the OnlineGame documentation.

## Phase navigation

| Phase | Objective | Source/output |
|---|---|---|
| **Context Check** | Understand the request, scope, baseline, Issue/PR and relevant source | AGENTS + request/Issue/PR + necessary source/tests. |
| **System & Architecture Analysis** | Understand the problem, research alternatives, compare solutions and assess risks | [WORKFLOW §4](docs/WORKFLOW.md#4-system-architecture-analysis). Architectural tasks require the full phase; Normal tasks apply only relevant analysis lenses. Record the problem, evidence and alternatives. Do not design every class yet. |
| **Detailed Design** | Specify class responsibilities, state owners, contracts, dependencies, flows, lifecycle and file placement | [WORKFLOW §5](docs/WORKFLOW.md#5-detailed-design-and-class-boundaries) and [GODOT-DEVELOPMENT](docs/GODOT-DEVELOPMENT.md). Architectural tasks require a class map; Normal tasks apply the relevant parts when changing a boundary. |
| **Owner Approval** | Obtain approval for changes that require owner decision authority | [WORKFLOW §6](docs/WORKFLOW.md#6-approval-matrix). |
| **Implementation** | Implement only the approved scope and design | [WORKFLOW §7](docs/WORKFLOW.md#7-branch-and-implementation), [CONTRIBUTING](CONTRIBUTING.md). |
| **Verification** | Verify acceptance criteria and affected boundaries | [WORKFLOW §8](docs/WORKFLOW.md#8-verification), GODOT-TESTING, VALIDATION. |
| **Handoff / PR** | Record changes, evidence, limitations and remaining work | [WORKFLOW §9](docs/WORKFLOW.md#9-reflection-handoff-and-pr). Update status/log only when a status or finding actually changes. |

Analysis selects **the solution direction**. Detailed Design specifies **who owns the data, who calls whom, which contracts cross boundaries and which files contain each responsibility**. Do not merge the two phases or run the full architectural workflow for a Small task.

## Mandatory boundaries

- Verify the branch, worktree, remote and latest \`main\`; do not overwrite unverified work.
- Do not modify or push to \`main\`, rewrite history, force-push or merge on your own.
- Create branches from the latest \`main\`. Docs-only work may use \`docs/<kebab-case-description>\`; other branches must include an Issue ID as required by CONTRIBUTING.
- Obtain owner approval before changing gameplay, ownership/architecture, public contracts, persisted data, network protocols, dependencies or materially expanding scope.
- Do not add abstractions/frameworks, interfaces, layers or cleanup without a demonstrated need.
- Each mutable fact has exactly one authoritative owner. A projection/cache/snapshot is not a second source of truth.
- Use a direct call for a request to a known owner. Use an event/signal to announce something that has already happened. Do not relay events through multiple layers merely to route a request.
- Do not mark work **Verified** without acceptance evidence.
- Read the repository enforcement configuration [`.agent-contract.yaml`](.agent-contract.yaml) before changing code or preparing a PR. It declares subsystem path/ownership baselines, the currently accepted domain dependency edges, explicitly classified role checks, generated artifact paths and PR traceability requirements.
- Treat `.agent-contract.yaml` as a mechanical baseline, not a substitute for source review or owner decisions. Do not add ownership, dependency, role or protected-path entries by inference; changes to this configuration require explicit design approval recorded in the PR.

## STOP triggers and handling

The STOP conditions below apply in proportion to the task level and risk. A task is not required to provide every design artifact when that artifact is irrelevant to the task.

### Applicability by task level

- **Small:** Require only the information needed to identify the local change and validate the target file. Do not require separate Ownership, Invariant, Detailed Design or Acceptance Criteria artifacts when they are not relevant.
- **Normal:** Require enough information to establish affected behavior, owner, contract, invariants and acceptance criteria. Require design detail only for the boundaries affected by the change.
- **Architectural:** Complete Analysis, Detailed Design and all required Owner Approval decisions under WORKFLOW before implementation.

### Mandatory STOP conditions

1. **Required design information is missing.** After inspecting the Issue, source, scenes/resources, tests and relevant documentation, the AI still cannot establish information required to implement the approved scope correctly. Examples include the authoritative owner, current contract, behavior that must be preserved or a decision assigned to the owner by the Approval Matrix. Do not treat an irrelevant design artifact as missing required information.
2. **No suitable verification method can be identified.** An affected invariant or acceptance criterion has no identifiable verification method. Valid methods may include unit, integration, contract, end-to-end, manual playtest, benchmark or fault-injection scenarios, depending on the requirement. Automated tests are not mandatory for every requirement. If a method is defined but has not yet been executed, record it as Not run/Blocked; that alone is not a reason to stop design work.
3. **The proposed change conflicts with an accepted decision.** A requirement or proposed design conflicts with an ADR whose status is accepted or with a design decision previously approved by the owner. Identify the decision and supporting evidence. Do not choose on your own which decision is superseded. If documentation conflicts with implementation, investigate according to the repository's source-of-truth rules; do not automatically conclude that the ADR has been superseded.
4. **A protected path/boundary is touched or approval is required but missing.** The task requires modifying a path explicitly designated as protected by the owner, or making a change that requires Owner Approval under WORKFLOW §6, and the corresponding approval has not been granted. Do not infer that \`Main.cs\` or any other file is protected unless it has been explicitly designated. Listing a file in the PR does not constitute approval.
5. **The implementation would exceed the approved scope.** Completing the task requires additional behavior, a change to ownership, dependencies, public contracts, persisted data, network behavior or files outside the approved scope. Do not silently include the additional work in the current implementation.

### Required action when STOP is triggered

- Stop the implementation work that depends on the missing information or decision. Do not continue by selecting an option on your own.
- Identify the trigger number, specific evidence (file, symbol, Issue/PR, ADR or test), the impact of continuing and the exact information or decision that is missing.
- Suggest only genuinely viable resolution paths when doing so helps the owner decide. Do not present an assumption as an approved decision.
- Continue independent work only when it does not depend on the blocked issue and remains within the approved scope.
- Do not ask for information that can already be verified from the repository or the current conversation.

### Limits on implementation assumptions

The AI may make assumptions only about low-risk technical implementation details that do not change approved behavior, ownership, invariants, dependency direction, public contracts, persisted data, network behavior or task scope. List each such assumption in the PR and explain why it was necessary.

If an assumption could change any of those items, it is an owner decision, not an implementation assumption. STOP and obtain approval before implementation. Do not use the PR Assumptions section to justify a decision retroactively after coding.

## Execution loop and verification

- Read AGENTS once; classify the task; verify the baseline/branch/PR; locate source/tests before opening documentation.
- Normal tasks: record the outcome, scope/non-goals, acceptance criteria and a concise test plan; preview the flow before changing behavior.
- Architectural tasks: complete Analysis → Detailed Design → Owner Approval before Implementation.
- When multiple independent sources need inspection, query them in parallel; prefer specific symbols/headings. Do not read archives in bulk.
- Group changes that serve one objective into one independently reviewable PR. Do not create one commit per file merely to split work serving the same objective.
- Use \`python tools/run_tests.py <mode>\` according to the affected boundary: \`quick\` for documentation/validators, \`logic\` for local logic/scene/lifecycle changes, \`network\` for network/session/reconnect/replication changes, and \`full\` for broad or unclassified changes. For mixed changes, use the highest applicable tier. The CI selector is the source of truth for PR tier selection; do not lower the tier yourself.
- If the local toolchain is unavailable, record local checks as Blocked/Not run and use CI as evidence. Never report an unexecuted test as executed.
- After pushing, inspect CI for the exact latest head SHA. On failure, read the logs and identify the cause. Rerun only when there is evidence of an infrastructure/transient failure.
- Do not run a higher tier unless a new change/risk demonstrates that it is necessary. Do not omit mandatory acceptance tests to save time.

## Verification and handoff

Select tests according to the affected boundary; exact commands are documented in VALIDATION/GODOT-TESTING. Record the commit, command, environment and result accurately. Handoff must identify the changes, missing acceptance evidence, risks and next steps.
