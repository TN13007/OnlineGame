# Project Management

Use GitHub Issues and Projects as the operational source of truth. Keep the process lightweight. Product intent lives in docs/PROJECT-VISION.md; the canonical capability inventory and feature lifecycle live in docs/FEATURE-CATALOG.md. GitHub tracks work and evidence, not duplicate copies of the whole design.

## Product documentation
- Project Vision is the draft GDD: intended player experience, boundaries, assumptions and open decisions.
- Feature Catalog is the canonical inventory of candidate capabilities, stable IDs, priorities, dependencies and lifecycle.
- Use the Feature Catalog as the single source for feature status definitions and capability-level lifecycle rules.
- Keep implementation details in technical docs, Issues and decision records rather than duplicating them throughout the Vision or Catalog.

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
- Severity describes impact: Blocker, Critical, Major, Minor, Trivial.
- Priority describes urgency: Critical, High, Medium, Low.

A reproducible bug includes version/commit, platform, steps, expected/actual behavior, evidence and affected player journey. Track uncertain reproduction as an investigation, not an assumed cause.

Update docs/PROJECT-STATUS.md with verified progress, blockers and the next handoff. Do not add sprint ceremonies or velocity tracking unless coordination needs justify them.
