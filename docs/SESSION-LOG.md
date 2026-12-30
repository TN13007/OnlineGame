# Current Findings and Session Log

This file contains only active unresolved findings and decisions. Resolved evidence is kept in [history/2026-12.md](history/2026-12.md); search that archive by Issue, error, commit or subsystem when needed.

## Recording rules

- Record meaningful failures, runtime/playtest findings, owner decisions and unresolved actions.
- Preserve exact commit, command/scenario, result and error text when available.
- Separate observations from hypotheses; do not infer a root cause.
- When a finding is resolved, move its evidence to history and add the resolving commit plus verification result.
- Do not copy ordinary chat or duplicate full Issue acceptance criteria here.

## Current unresolved findings

### ITEM-FOUNDATION-PR-01 — Latest CI failure for Item runtime PR #111

- **First observed:** 2026-12-30.
- **Evidence:** Draft PR #111 is open at head `bd83d6804ca0f2ac8cbfd47f0ec76396a65496f6`; pull_request CI [#52755235185](https://github.com/TN13007/OnlineGame/actions/runs/52755235185) completed with conclusion `failure`. Earlier run [#52754371476](https://github.com/TN13007/OnlineGame/actions/runs/52754371476) passed on the older head `5fbc259baf3c984745f7d199cb27b2c512329eef` and does not validate the newer commit.
- **Root cause:** not investigated in this documentation synchronization. Do not infer a cause or treat the older green run as evidence for the current head.
- **Next check:** re-evaluate the exact latest head and its CI after the Item/Inventory work is updated or the failure is triaged. No code changes for PR #111 are included here.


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
