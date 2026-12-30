# Current Findings and Session Log

This file contains only active unresolved findings and decisions. Resolved evidence is kept in [history/2026-12.md](history/2026-12.md); search that archive by Issue, error, commit or subsystem when needed.

## Recording rules

- Record meaningful failures, runtime/playtest findings, owner decisions and unresolved actions.
- Preserve exact commit, command/scenario, result and error text when available.
- Separate observations from hypotheses; do not infer a root cause.
- When a finding is resolved, move its evidence to history and add the resolving commit plus verification result.
- Do not copy ordinary chat or duplicate full Issue acceptance criteria here.

## Current unresolved findings

### TEST-E2E-02 — Intermittent six-process spectating process exit

- **First observed in this update:** 2026-12-30, after the PR #113 documentation-only merge.
- **Evidence:** main `da6a9b287e42810361041b6d0c51e5e637debcdd`, CI [#52755774452](https://github.com/TN13007/OnlineGame/actions/runs/52755774452) attempt 1: Host exited with code `-6` after all spectating PASS markers; logs reported leaked `PackedScene` and `SceneTreeTimer` references. Attempt 2 passed the full suite on the same SHA.
- **PR comparison:** PR #111 head `36e1b30225f9dfb5f232043b8c950acf9452407f`, CI [#52756394692](https://github.com/TN13007/OnlineGame/actions/runs/52756394692) attempt 1: `client-0` exited with code `-11` after the Host and clients printed their spectating PASS markers. Attempt 2 passed all 16 checks on the same SHA, including the six-process scenario.
- **Status:** intermittent process-exit symptom; root cause is not established. Both retries passed without source changes. Do not treat the retry as proof that teardown warnings or the underlying process-exit issue are fixed.
- **Next:** keep the six-process gate enabled. If it recurs, preserve the failing process logs and crash diagnostics and isolate the exact teardown path before changing gameplay/Room code.

### NET-LIFE-02 — Cancel behavior during reconnect is not manually confirmed

- **First reported:** 2026-12-18.
- **Status:** the 10-second attempt timeout and retry/backoff have been observed; successful reconnection after Host restart was manually confirmed. Active-Join cancellation is covered by CI.
- **Unverified:** press Cancel both while waiting in retry backoff and while a retry attempt is in progress. Confirm no stale timer/callback starts another attempt and the UI returns to Disconnected.
- **Scope:** a targeted manual check only; do not reopen the already accepted Host-loss recovery work unless a new failure is observed.

### MATCH-RULE-01 — Team A/B to Attacker/Defender mapping

- **Current behavior:** the normal elimination-based Combat timeout with both teams alive resolves as a Draw. The Bomb Round rule in [Issue #22](https://github.com/TN13007/OnlineGame/issues/22) awards Defenders when the unplanted Round clock expires.
- **Unresolved:** the product docs do not establish which Match team (A/B) receives the Attacker or Defender role. Physical spawn-side rotation does not define that mapping.
- **Next check:** obtain the owner's decision before changing team-role assignment or Bomb-mode behavior. Keep this as an explicit design discussion, not an implementation assumption.

## Approved product rules and remaining decisions

The owner approved the core starting loadout, Match wallet lifetime, $800 starting cash, Round payout/loss-streak and personal reward tables, buy-only Prepare shop direction, firearm death-drop/cross-Team looting/survival retention, utility retention after death, and separate non-slot Light Armor on 2026-12-27. The rules are recorded in [PROJECT-VISION.md](PROJECT-VISION.md) and [Issue #85](https://github.com/TN13007/OnlineGame/issues/85).

### ECON-EQUIPMENT-01 — Remaining balance and edge decisions

- **Approved core:** see PROJECT-VISION and Issue #85; do not revert to the former three-free-firearm starting loadout in new design work.
- **Still open:** maximum wallet balance; Light Armor price, starting/max points and damage conversion; utility MaxStack and exact grenade fuse/throw/range/radius/duration/effect parameters; voluntary/manual firearm drop controls.
- **Resolved:** a Forfeited Player receives no subsequent Team Round payout and cannot rejoin the Match; a valid temporary disconnect remains eligible while its reservation is active.
- **Also unresolved:** Team A/B to Attacker/Defender assignment. Physical side rotation does not define this mapping.
- **Implementation status:** #86 is integrated by [PR #100](https://github.com/TN13007/OnlineGame/pull/100); Match-scoped wallets, rewards and settlement are in `main`. Do not infer or invent the remaining wallet-cap, Armor or utility values while implementing features that depend on them.
