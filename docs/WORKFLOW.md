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

- Before changing files, inspect repository, branch, worktree, remote, related Issue/PR and actual latest `main` HEAD. Recheck `main` immediately before creating a branch; never rely only on a user-supplied SHA.
- Preserve existing/uncommitted work. If no local checkout is available, state that limitation; do not claim the working tree is clean.
- Code, scenes and resources on `main` prove integrated implementation. Issues define requested scope; unmerged branches/PRs are proposals; Vision/GDD records intent; test/log/playtest evidence proves only what was actually exercised.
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



## 4. System & Architecture Analysis

Run this analysis before detailed design when a task creates a subsystem or materially changes architecture, ownership, lifecycle, data flow, dependencies, public contracts, persistence, network behavior or a hard-to-reverse technical choice.

- **Architectural tasks:** use the complete workflow below before proposing implementation. Research and analysis do not themselves authorize implementation; apply the Approval Matrix after the proposal is clear.
- **Normal tasks:** apply only the lenses affected by the task. A local bug fix does not need a full architecture study unless evidence shows a broader boundary or quality problem.
- **Small tasks:** skip this section.
- Do not fill every table or invent scores merely to complete a template. Record "not relevant", "unknown" or "not measured" where appropriate, with a short reason.

### 4.1 Frame the system and problem

Establish:
- The outcome and user/business behavior the system must support.
- Actors, external systems, integration points and trust boundaries.
- Functional requirements: inputs, outputs, rules, main flows, edge cases and observable acceptance.
- Existing implementation and constraints: platform/runtime, repository conventions, current owners/contracts, dependencies, data compatibility, team/tooling limits and delivery constraints.
- Evidence separating current behavior, approved requirements, assumptions and open decisions.

Do not start from a preferred pattern or technology. First state the problem and the conditions a solution must satisfy.

### 4.2 Inspect the system through 12 analysis lenses

These are analysis lenses, not 12 equally weighted quality attributes. Some describe requirements; others inspect architecture and implementation structure. Apply the lenses that can materially affect the task.

| # | Lens | Questions to answer |
|---:|---|---|
| 1 | Functional requirements | Are required behaviors, inputs/outputs, business rules, edge cases and acceptance conditions explicit? |
| 2 | Structure & decomposition | What are the system boundaries and cohesive components? Is the split justified by distinct responsibility or change/lifecycle needs? |
| 3 | Responsibility & ownership | Who owns each mutable fact, invariant, resource and lifecycle? Are ownership and write authority unambiguous? |
| 4 | Dependency management | Which components depend on which capabilities? Are dependency direction, coupling and integration boundaries appropriate? |
| 5 | Data architecture | What are the data models, canonical sources, identity, storage, flow, validation, synchronization and compatibility needs? |
| 6 | Behavior & lifecycle | What are the states, transitions, initialization, reset, shutdown, timeout, retry and cleanup paths? |
| 7 | Correctness & consistency | Which invariants must always hold? How are ordering, concurrency, duplicate/stale requests, atomicity and consistency handled? |
| 8 | Performance & scalability | What latency, throughput, memory, CPU, bandwidth and workload/capacity targets matter? Where are likely bottlenecks? |
| 9 | Reliability & resilience | How does the system handle partial failure, unavailable dependencies, retries, recovery, degraded operation and resource exhaustion? |
| 10 | Security | What are the trust boundaries, identities, permissions, validation, secrets and data-exposure risks? |
| 11 | Maintainability & evolvability | How easy is it to understand and change the system? What is the likely change impact, migration cost and compatibility burden? |
| 12 | Testability & operability | Can important behavior be tested at the right boundaries? What logs, metrics, diagnostics and operational controls are needed? |

For each relevant lens, record the concern, why it matters, evidence or uncertainty, and the acceptance/verification method. Do not confuse a proposed structure with a proven quality outcome.

### 4.3 Classify priorities and measurable constraints

Classify relevant requirements:

- **Critical:** mandatory constraints. A candidate that violates one is rejected, regardless of its weighted score.
- **Priority:** outcomes the solution should optimize after all Critical constraints are satisfied.
- **Secondary:** legitimate trade-offs and tie-breakers; they may receive less investment but must not create unacceptable risk.
- **Out of Scope:** explicitly excluded from this task or decision.

Turn vague terms into verifiable scenarios where practical. State the workload and conditions, the expected response and the metric/threshold. Examples include P95/P99 latency, throughput, memory budget, recovery time, supported concurrency, data-loss tolerance, invariant checks and test coverage of critical transitions.

Correctness, data integrity, security and safety constraints often belong in Critical, but do not label them automatically: derive classification from the actual system and owner-approved requirements. Maintainability or readability may be Secondary, but must not be treated as zero-cost if neglect creates correctness, security or operational risk.

### 4.4 Identify conflicts and trade-offs

Record where objectives compete, for example:
- Latency/throughput versus allocation, synchronization or implementation complexity.
- Consistency/atomicity versus availability or recovery behavior.
- Flexibility/extensibility versus simplicity and delivery cost.
- Strong isolation/security versus operational overhead.
- Abstraction/reuse versus directness and runtime cost.

State which objective wins, under what conditions, and what downside is accepted. Do not claim all attributes can be maximized simultaneously.

### 4.5 Decompose the problem and research solutions

Break the problem into the smallest meaningful causes or responsibilities before selecting a solution. For a reported quality issue, distinguish the symptom from the bottleneck or root cause using code, tests, profiling, logs or reproducible evidence.

Research viable approaches and record:
- The mechanism and problem it solves.
- Preconditions and workload where it is appropriate.
- Benefits and disadvantages.
- Runtime, implementation, migration and operational costs.
- Failure modes, security implications and compatibility constraints.
- Evidence quality: measured in this system, documented in a reliable source, or only a hypothesis.

Architecture styles, design patterns and principles (for example SOLID, separation of concerns, cohesion/coupling, dependency inversion, composition, Functional Core/Imperative Shell, modular monolith, hexagonal architecture, CQRS or event-driven design) are candidate tools, not mandatory recipes or acceptance criteria. Use one only when it addresses a demonstrated requirement. Avoid introducing microservices, frameworks, generic abstractions or extra layers without a concrete need.

For OnlineGame subsystem facts, use [SUBSYSTEM-ARCHITECTURE-REVIEW.md](SUBSYSTEM-ARCHITECTURE-REVIEW.md) and its linked as-built documents as evidence about current boundaries. That review describes the integrated baseline; it is not a target architecture and does not authorize refactoring.

### 4.6 Build and compare candidate solutions

Create enough materially different candidates to make a real choice; do not manufacture alternatives when only one viable option exists. For each candidate, describe:
- Main components and boundaries.
- Responsibility and canonical state ownership.
- Data and control flows, dependencies and public contracts.
- Lifecycle, authority and failure handling.
- How the Critical and Priority requirements will be met and verified.
- Implementation/migration cost, risks and unresolved assumptions.

Evaluate in this order:
1. Reject candidates that violate a Critical constraint.
2. Compare evidence-backed performance against Priority requirements.
3. Compare Secondary qualities and total delivery/operational cost.
4. Record uncertainty and what measurement or experiment could change the result.

A weighted matrix may help compare surviving candidates, but explain the scale and evidence behind each score. Do not score unknowns as if they were facts. A single aggregate score must never hide failure of a mandatory constraint or a severe risk.

### 4.7 Analyze failure modes and risks

For the selected candidate, inspect only material risks for this system and task:
- Invalid, duplicated, delayed, reordered or stale inputs.
- Concurrent access, race conditions, deadlocks and partial updates.
- Initialization failure, partial startup, shutdown, cleanup and late callbacks.
- Dependency/network/storage outage, timeout, retry loops and resource exhaustion.
- Unauthorized actions, identity confusion, data leakage or corruption.
- Migration, rollback and compatibility failure.

For each important risk, state trigger, impact, mitigation or detection, and remaining exposure. Distinguish demonstrated defects from conditional risks and optional improvements.

### 4.8 Record the decision and validation plan

The analysis output must contain:
1. Problem, scope and functional requirements.
2. Relevant system characteristics and the 12-lens findings.
3. Critical/Priority/Secondary/Out-of-Scope classification and measurable acceptance.
4. Trade-offs and assumptions.
5. Candidate solutions and comparison evidence.
6. Selected direction and why alternatives were rejected.
7. Risks, unresolved owner decisions and reconsideration triggers.
8. Validation plan mapped to the requirements and changed boundaries.

Use an ADR for durable, cross-cutting or hard-to-reverse architecture decisions. For a scoped task, a concise Implementation Brief or PR plan is sufficient. Architecture analysis selects direction and boundaries; detailed design later specifies concrete classes, interfaces, schemas, sequence and error semantics. Do not prematurely turn analysis into a class-by-class design.

The validation plan should choose only relevant evidence: deterministic/unit tests for rules and invariants; integration/contract tests for boundaries and data formats; end-to-end or multi-process tests for complete journeys and network authority; performance/load tests for stated workload targets; fault injection for recovery claims; security checks for trust boundaries; and manual acceptance where human judgment is required. CI/build alone does not prove untested gameplay or operational behavior.

## 5. Approval matrix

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

## 6. Branch and implementation

- Use one focused branch per independently reviewable outcome, based on latest verified `main`. Never work directly on the default branch.
- Follow [CONTRIBUTING.md](../CONTRIBUTING.md) for branch names, Conventional Commits and PR conventions. Documentation-only changes may use `docs/<kebab-case-description>` without an Issue number; other branch types require an Issue number. Never force-push or rewrite history.
- Use [PROJECT-MANAGEMENT.md](PROJECT-MANAGEMENT.md) for Issue/Epic/backlog tracking when useful; do not create an Issue for every trivial edit.
- Make the smallest coherent change. Do not bundle generated churn, cleanup, dependency changes or unrelated refactors. Do not add multiplayer infrastructure or abstractions solely for hypothetical future needs.
- Preserve resource UIDs, serialized identifiers, scene paths and public contracts unless an approved migration requires a change.

## 7. Verification

Choose checks for the actual changed boundary. [VALIDATION.md](VALIDATION.md) owns exact commands; [GODOT-TESTING.md](GODOT-TESTING.md) owns test/manual-playtest strategy; [QUALITY-GATES.md](QUALITY-GATES.md) owns evidence and Ready/Done criteria.

- Documentation: validate Markdown/internal links and run relevant repository validation.
- Code: run repository validation, focused regression/unit/integration tests, and import/build/smoke checks when the changed boundary requires them.
- Networking/lifecycle: test the correct process/peer and failure path. A single-process test does not establish multi-process replication.
- Record exact commands, environment, commit SHA and result: Passed, Failed, Blocked, Skipped or Not run.
- After a push, inspect CI for the exact latest branch SHA. A missing, pending or skipped run is not Passed.
- CI/build does not prove game feel or manual acceptance. Mark Verified only after acceptance criteria are exercised and evidence is recorded.

If the same defect remains after two focused correction attempts, stop patching. Record assumptions, reproduction, logs, both attempted changes, ruled-out hypotheses and missing evidence.

## 8. Reflection, handoff and PR

Handoff records what changed and why; checks, commit SHA and results; remaining manual acceptance; open risks/owner decisions; and the next smallest step. Update SESSION-LOG during the same work session when there is a failure, failed attempt, playtest finding or durable decision.

A PR states outcome, scope/non-goals, implementation, acceptance criteria, verification evidence and limitations. Review the complete diff, confirm links and scope, verify CI on the exact latest head SHA, and state outstanding manual gates. Never merge without owner authorization.
