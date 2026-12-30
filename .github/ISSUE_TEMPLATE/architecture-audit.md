---
name: Architecture Audit Finding
about: Track one evidence-backed architecture, contract, lifecycle or quality finding
title: "[ARCH] "
labels: []
assignees: []
---

## Finding

Describe one specific finding. Avoid combining unrelated subsystems or proposing a broad rewrite.

- **Audit ID:** (for example, AA-01; leave blank if this is a new finding)
- **Classification:** Confirmed defect / Conditional risk / Maintainability concern / Coverage gap / Open decision
- **Priority:** P0 / P1 / P2 / P3
- **Subsystems / boundaries:**

## Current implementation and evidence

Describe the as-built behavior, not the intended design.

- **Baseline commit / branch:**
- **Source files / scenes / Resources:**
- **Relevant Issue / PR / ADR / docs:**
- **Evidence:** code path, test name, CI run, log, reproduction or measured data
- **Confidence:** Confirmed / Conditional / Unverified

## Impact and failure scenario

What can go wrong, under which conditions, and who or what is affected?

- **Invariant or quality attribute affected:**
- **Trigger / preconditions:**
- **Observed result or plausible consequence:**
- **Player / system impact:**

## Current contract and ownership

- **Canonical state owner:**
- **Request / command source:**
- **Validation point:**
- **Result / notification / projection path:**
- **Lifecycle owner and cleanup path:**
- **Dependencies that must remain unchanged:**

## Desired outcome

State the smallest observable outcome that resolves the finding. Do not prescribe a class split or pattern unless it is necessary to satisfy the outcome.

## Scope

### In scope
-

### Out of scope
-

## Alternatives and trade-offs

| Option | Benefit | Cost / risk | Reason to choose or reject |
|---|---|---|---|
| Current behavior | | | |
| Minimal correction | | | |
| Broader structural change (only if justified) | | | |

## Acceptance criteria

- [ ] The affected invariant / contract is explicit.
- [ ] The issue is reproduced or the conditional risk is tested under its stated preconditions.
- [ ] The smallest correction is implemented without unrelated refactoring.
- [ ] Relevant unit / integration / multi-process regression tests pass.
- [ ] Lifecycle cleanup, stale/duplicate input and failure behavior are covered where applicable.
- [ ] CI passes on the exact latest PR head SHA.
- [ ] Relevant architecture and lifecycle documentation is synchronized.
- [ ] Remaining manual acceptance or limitations are recorded.

## Verification plan

| Scenario | Expected result | Test / evidence | Result |
|---|---|---|---|
| Normal flow | | | Not run |
| Failure / stale / duplicate flow | | | Not run |
| Disconnect / reconnect / teardown (if relevant) | | | Not run |

## Owner decisions required

List only decisions that cannot be safely inferred from approved rules. Include the meaningful alternatives and their consequences.

## Related work

Link existing Issues, PRs, Epic and audit matrix rows. Check for duplicates before opening a new Issue.
