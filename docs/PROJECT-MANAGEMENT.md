# Project Management

Use GitHub Issues and Projects as the operational source of truth. Keep the process lightweight.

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

An Epic describes the outcome, scope, success criteria, dependencies and child Issues. It is not a giant implementation checklist. Use GitHub sub-issues when available; otherwise link child Issues explicitly.

## GitHub Projects

Recommended views:
- Board by Status.
- Backlog table by Priority, Type, Area and Milestone.
- Roadmap by milestone/release when dates are meaningful.

Recommended fields:
- Status: Backlog, Ready, In Progress, In Review, Blocked, Done.
- Priority: Critical, High, Medium, Low.
- Type: Epic, Feature, Task, Bug, Spike, QA, Product Decision.
- Area: Gameplay, UI, Audio, Art, Tools, Build or project-specific areas.
- Milestone: target release or delivery increment.
- Assignee: directly responsible person.

Use native GitHub Issue types, parent/sub-issue relationships and milestones where available. Otherwise use consistent labels and links. Do not duplicate built-in fields.

## Backlog and triage

Prioritize by player journey, risk reduction and dependencies. Split oversized Issues. Add a Spike when an important assumption is unknown. Close duplicates and obsolete requests. Reassess priority when evidence or scope changes.

Keep Severity separate from Priority:
- Severity: Blocker, Critical, Major, Minor, Trivial.
- Priority: Critical, High, Medium, Low.

Review active work regularly. Update docs/PROJECT-STATUS.md with verified progress, blockers and the next handoff. Do not add sprint ceremonies or velocity tracking unless coordination needs justify them.
