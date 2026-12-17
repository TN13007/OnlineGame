# Project Management

Use GitHub Issues and Projects as the operational source of truth. Keep the process lightweight. Canonical product intent lives in docs/PROJECT-VISION.md; the canonical feature inventory lives in docs/FEATURE-CATALOG.md. GitHub tracks work and evidence, not duplicate copies of the whole design.

## Product documentation
- Project Vision is the draft GDD: intended player experience, boundaries, assumptions and open decisions.
- Feature Catalog is the canonical inventory of candidate capabilities, stable IDs, priorities, dependencies and lifecycle.
- Features under exploration remain Draft. Do not promote a candidate to Ready until the owner accepts its outcome and acceptance criteria.
- Implemented behavior requires merged repository evidence. Verified behavior additionally requires exercised acceptance criteria and recorded results.
- Keep implementation details in technical docs, Issues and decision records rather than duplicating them throughout the Vision.

## Work item types
| Type | Purpose |
|---|---|
| Epic | A meaningful product/technical outcome spanning multiple deliverables |
| Feature | A coherent player-visible capability or behavior |
| Task | A bounded implementation, documentation or maintenance activity |
| Bug | Incorrect or unexpected behavior with reproduction evidence |
| Spike | Time-boxed investigation to reduce uncertainty |
| QA | A defined verification, regression or acceptance pass |
| Product Decision | A choice requiring explicit product-owner judgment |

An Epic describes outcome, scope, success criteria, dependencies and child Issues. It is not a giant implementation checklist. Use GitHub sub-issues when available; otherwise link child Issues explicitly.

## Feature catalog and GitHub
- Every meaningful player-facing feature has a stable ID in docs/FEATURE-CATALOG.md.
- Keep one stable ID per capability; do not renumber IDs when titles change.
- Split a feature when it contains independently testable player outcomes or separate dependencies.
- Merge duplicate entries rather than creating parallel names for the same behavior.
- Link Issues/PRs in the catalog when work begins.
- Use an Issue when work needs ownership, discussion, implementation or verification.
- Do not create an Issue solely because a catalog row exists or for every trivial edit.
- Update the catalog when a feature materially changes state; it is not a second task board.
- Status values: Draft, Ready, In Progress, Implemented, Verified, Deferred, Rejected.
- Implemented means code/content is merged into default branch; Verified means acceptance criteria have been exercised with recorded evidence.

## Prioritization
Prioritize by player journey, gameplay value, risk reduction and dependency. Use MoSCoW when defining a release/prototype slice:
- MUST: required to evaluate the core player experience.
- SHOULD: valuable, but the slice remains testable without it.
- COULD: optional if time and risk allow.
- WON'T (this release): explicitly deferred to protect scope.

MoSCoW labels are scope decisions, not estimates or promises. Keep priorities provisional while Vision and feature details remain Draft.

## GitHub Projects
Recommended views: Board by Status; Backlog table by Priority, Type, Area and Milestone; Roadmap by milestone/release when dates are meaningful.

Recommended fields:
- Status: Backlog, Ready, In Progress, In Review, Blocked, Done.
- Priority: Critical, High, Medium, Low.
- Type: Epic, Feature, Task, Bug, Spike, QA, Product Decision.
- Area: Gameplay, UI, Audio, Art, Tools, Build, Networking or project-specific areas.
- Milestone: target release or delivery increment.
- Assignee: directly responsible person.

Use native GitHub Issue types, parent/sub-issue relationships and milestones where available. Otherwise use consistent labels and links. Do not duplicate built-in fields.

## Backlog and triage
Split oversized Issues. Add a Spike when an important assumption is unknown. Close duplicates and obsolete requests. Reassess priority when evidence or scope changes.

Keep Severity separate from Priority:
- Severity: Blocker, Critical, Major, Minor, Trivial.
- Priority: Critical, High, Medium, Low.

Update docs/PROJECT-STATUS.md with verified progress, blockers and the next handoff. Do not add sprint ceremonies or velocity tracking unless coordination needs justify them.
