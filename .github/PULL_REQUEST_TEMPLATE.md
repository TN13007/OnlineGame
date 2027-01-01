## Summary

What problem does this PR solve and what outcome does it deliver?

## Related Issues

Closes # / Part of # / Related to #

## Context and decisions

- Current behavior / evidence:
- Player journey:
- Owner decisions or approvals:

## Design approval

Complete this section independently of CI status.

- **Approval required:** Yes / No
- **Approval status:** Pending / Approved / Not required
- **Approval scope:** Identify the exact gameplay, ownership, architecture, public contract, scene/resource contract, persisted data, network protocol, dependency or scope decision being approved. Write None when approval is not required.
- **Approval evidence:** Link the explicit owner decision (Issue comment, PR review/comment, accepted ADR or other traceable owner instruction). Write Not applicable only when approval is not required.

Rules:

1. Determine whether approval is required using WORKFLOW §6. Do not infer approval from a passing CI run, a successful playtest, the existence of an Issue, or the fact that implementation has already started.
2. Use **Not required** only when WORKFLOW §6 does not require owner approval. State the reason and the applicable approval-matrix category.
3. Use **Approved** only when the required owner decision exists and its evidence is linked. The evidence must cover the exact scope implemented by this PR.
4. Use **Pending** when approval is required but has not been explicitly granted, or when the evidence does not cover the implemented scope.
5. While status is **Pending**, do not start or continue implementation that depends on the pending decision, and do not merge that change. Independent work that does not depend on the pending decision may continue if it remains within approved scope.
6. CI and design approval are independent gates. CI success never changes Pending to Approved and never proves that architecture or behavior has been accepted.

## Scope

### In scope
-

### Out of scope
-

## Implementation

Describe scene/script/resource changes, ownership, data flow and important decisions.

## Design traceability

### Ownership changes

List every mutable fact or behavior whose authoritative owner is added, moved, split, merged or removed by this PR. Do not report a read-only projection, cache or snapshot as an ownership transfer. Identify the owner before and after the change. If there is no ownership change, state that explicitly and briefly identify the boundary reviewed.

| State / behavior | Previous authoritative owner | New authoritative owner | Design decision / approval reference |
|---|---|---|---|
| None / no ownership change, or replace with each actual change | N/A | N/A | Explain why no ownership change applies, or link the approved decision |

### Invariant and acceptance → verification mapping

This table is a **review entry point**, not proof that a test passed or adequately verifies the requirement.

- Include every acceptance criterion listed below.
- Include every existing invariant materially affected by, or relied on by, this change.
- Name the actual test and/or exact manual, end-to-end, benchmark or fault-injection scenario.
- Test names do not need an ID prefix.
- Update Result / evidence after verification. A test name without a run result is not a Passed result.

| ID | Invariant / acceptance criterion | Verification method and exact test / scenario | Result / evidence |
|---|---|---|---|
| AC1 / I1 | Replace with the actual criterion or invariant | Name the test or exact scenario and verification type | Pending / link to evidence |

### Protected / approval-sensitive paths touched

List every changed path that falls into either category:

- **Protected:** The owner, task instructions or an existing repository policy explicitly designated this path as protected.
- **Approval-sensitive:** The change falls under an approval category in WORKFLOW §6, such as an architecture/ownership, public API/contract, scene/resource contract, persisted-data, network-protocol, compatibility or dependency change.

Do not infer that a path is protected from its filename, role, location or architectural importance. A path may be approval-sensitive without being designated protected. If no changed path falls into either category, state None. This disclosure is not an approval.

| Path | Classification (Protected / Approval-sensitive) | Exact basis (owner policy or WORKFLOW §6 category) | Approval evidence |
|---|---|---|---|
| None, or list each affected path | Select one classification | Link the explicit protected-path designation or name the exact WORKFLOW §6 category | Link the explicit approval, or state Pending / Not required with reason |

Any change requiring owner approval under WORKFLOW §6 must be approved before implementation. A path listed here does not grant approval. If approval is Pending, the Design approval section must also say Pending.

### Documentation changes

List every canonical document changed by this PR and the specific claim or section changed. If no documentation is changed, state None and explain why no canonical information needs updating.

| Document path | Section / claim changed | Why the change is required | Related approved design / code / test |
|---|---|---|---|
| None, or list each changed document | Identify the exact content | Explain which implementation or decision makes the update necessary | Link the relevant source, decision or verification |

**Documentation review is a separate review pass within this PR:**

1. The human reviewer reads the documentation diff separately from the code diff and checks its scope, wording and internal consistency.
2. The human reviewer then cross-checks every material claim against the approved design, implementation and relevant tests/evidence.
3. A documentation statement does not become correct merely because the implementation contains the same statement or because CI passes.

### Assumptions made during implementation

List only low-risk technical assumptions that preserve the approved behavior, ownership, invariants, dependency direction, public contracts, persisted data, network behavior and task scope. State why each assumption was necessary. If none, state None.

| Assumption | Why it was necessary | Why it does not change an owner decision or approved scope |
|---|---|---|
| None, or list each assumption | Explain the missing implementation detail | State the evidence supporting this boundary |

An assumption that could change gameplay behavior, ownership, an invariant, dependency direction, a public contract, persisted data, network behavior or scope is an owner decision. STOP and obtain approval before implementing it. Do not use this section to request retroactive approval.

## Acceptance criteria

List observable outcomes and assign stable IDs AC1, AC2, etc. Each criterion must have an appropriate verification method in the mapping above. Do not use broad claims such as "works correctly" without observable conditions.

- [ ] AC1: <observable outcome and expected result>
- [ ] AC2: <additional outcome, if applicable>

## Verification

| Check | Command / scenario | Result |
|---|---|---|
| Repository validation | python tools/validate_project.py | Not run |
| Validator regression tests | python -m unittest discover -s tests -v | Not run |
| Godot import | godot --headless --editor --path . --quit | Not run |
| C# build | dotnet build Game.csproj --configuration Release | Not run |
| Godot solution build | godot --headless --build-solutions --path . --quit | Not run |
| Runtime smoke | godot --headless --path . --quit-after 3 | Not run |
| Manual playtest | Exact scenario | Not run |

Record the exact PR head SHA and environment. A successful build is not proof of manual acceptance.

## Implementation checks and assets

- [ ] Canonical docs updated, or reason recorded.
- [ ] Asset provenance/license recorded for new assets.
- [ ] No generated cache, secrets or unrelated files included.

## Risks / limitations

Separate definite bugs, conditional risks and accepted limitations.
-