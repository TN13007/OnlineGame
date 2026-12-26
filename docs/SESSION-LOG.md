# Current Findings and Session Log

This file contains only active unresolved findings and decisions. Resolved evidence is kept in [history/2026-12.md](history/2026-12.md); search that archive by Issue, error, commit or subsystem when needed.

## Recording rules

- Record meaningful failures, runtime/playtest findings, owner decisions and unresolved actions.
- Preserve exact commit, command/scenario, result and error text when available.
- Separate observations from hypotheses; do not infer a root cause.
- When a finding is resolved, move its evidence to history and add the resolving commit plus verification result.
- Do not copy ordinary chat or duplicate full Issue acceptance criteria here.

## Current unresolved findings

### SPECTATING-E2E-01 — Six-process eliminated-Player spectator regression

- **Recorded:** 2026-12-25.
- **Tracking:** [Draft PR #95](https://github.com/TN13007/OnlineGame/pull/95); it references [Issue #19](https://github.com/TN13007/OnlineGame/issues/19), which is currently closed.
- **Head:** `0619d5cffd817e34dd202ce79f872b647f0eadc4`, based on main `f3fcfe01a7fb530f530a369b6d70c7148bdb60f1`.
- **CI:** [Run #51839439089](https://github.com/TN13007/OnlineGame/actions/runs/51839439089) failed at the six-process spectating step. Repository validation, validator tests, resource import, C# build, solution generation, main-scene smoke, Vision checks/profile, Host shutdown/port reuse and the existing two-process Host/Client test passed in that run.
- **Coverage intended:** one Host + five Clients; target selection/reassignment, zero-target camera clearing, reconnect/PeerId rebind, per-process SceneTree/registry agreement and eliminated-Player input gating.
- **Limitations:** the CI run is loopback on one machine. It does not prove physical two-machine/Radmin behavior or manual Previous/Next camera usability. The local shot-request probe is not an adversarial RPC/security test.
- **Next check:** inspect the failed step's captured output, fix the demonstrated cause and rerun the same scenario plus full CI on the new exact head. Reconcile the closed Issue #19 with PR #95 before closing/marking the follow-up accepted.

### NET-LIFE-02 — Cancel behavior during reconnect is not manually confirmed

- **First reported:** 2026-12-18.
- **Status:** the 10-second attempt timeout and retry/backoff have been observed; successful reconnection after Host restart was manually confirmed. Active-Join cancellation is covered by CI.
- **Unverified:** press Cancel both while waiting in retry backoff and while a retry attempt is in progress. Confirm no stale timer/callback starts another attempt and the UI returns to Disconnected.
- **Scope:** a targeted manual check only; do not reopen the already accepted Host-loss recovery work unless a new failure is observed.

### MATCH-RULE-01 — Team A/B to Attacker/Defender mapping

- **Current behavior:** the normal elimination-based Combat timeout with both teams alive resolves as a Draw. The Bomb Round rule in [Issue #22](https://github.com/TN13007/OnlineGame/issues/22) awards Defenders when the unplanted Round clock expires.
- **Unresolved:** the product docs do not establish which Match team (A/B) receives the Attacker or Defender role. Physical spawn-side rotation does not define that mapping.
- **Next check:** obtain the owner's decision before changing team-role assignment or Bomb-mode behavior. Keep this as an explicit design discussion, not an implementation assumption.

## Pending product decision

[Issue #85](https://github.com/TN13007/OnlineGame/issues/85) is the decision gate for starting loadout, wallet/rewards, shop rules, weapon retention/drop and grenade behavior. The proposals in that Issue are not approved rules; do not implement or copy them into PROJECT-VISION until the owner accepts them.
