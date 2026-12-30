# Current Findings and Session Log

This file contains only active unresolved findings and decisions. Resolved evidence is kept in [history/2026-12.md](history/2026-12.md); search that archive by Issue, error, commit or subsystem when needed.

## Recording rules

- Record meaningful failures, runtime/playtest findings, owner decisions and unresolved actions.
- Preserve exact commit, command/scenario, result and error text when available.
- Separate observations from hypotheses; do not infer a root cause.
- When a finding is resolved, move its evidence to history and add the resolving commit plus verification result.
- Do not copy ordinary chat or duplicate full Issue acceptance criteria here.

## Current unresolved findings

### TEST-E2E-01 — Six-process spectating process exit in CI

- **First observed:** 2026-12-29.
- **Evidence:** baseline `main` SHA `9e79865dd76cc92b0fa99aae5186c7c751da256e`, push run [#52507920306](https://github.com/TN13007/OnlineGame/actions/runs/52507920306); repeated on branch SHA `d342297404c8959e73cf6faf60e6fa380d94b371`, push run [#52508315606](https://github.com/TN13007/OnlineGame/actions/runs/52508315606).
- **Observed result:** six-process spectating reached the elimination, target-death and reconnect PASS markers, then one Client exited with code `-6`. Logs also reported `ERROR: Unable to send packet on channel 0, max channels: 0` and teardown warnings from `NetworkConnection.DestroyTransport`.
- **Status:** cause not established. These runs used the existing spectating harness and occurred before the final #101 runner change; no gameplay/network code was changed in #101.
- **Additional evidence (2026-12-29, PR #100):** on exact head `09b456cd28625a12f02feee6077cb2eff64a1e3e`, CI run [#52521138657](https://github.com/TN13007/OnlineGame/actions/runs/52521138657) first failed because `client-3` exited with code `-6` after spectating PASS output. The same job was rerun on the same commit and passed the full suite, including the six-process spectating scenario, economy Host/Client Match E2E, Host visibility profile and rendered smoke tests.
- **Additional evidence (2026-12-29, PR #100 head `eca389e68b70355b9081e44ce0ea5b927940a2fa`):** CI run [#52521972719](https://github.com/TN13007/OnlineGame/actions/runs/52521972719) selected `full`. Stages 1–12 passed, including the C# build, Host visibility checks/profile, Host shutdown/port reuse and separate-process Host/Client Match test. Stage 13, `python tools/run_multiplayer_e2e.py --scenario spectating`, failed because `client-1` exited with code `-6`. The Host emitted all three scenario markers: `E2E_SPECTATE_ELIMINATION_PASS`, `E2E_SPECTATE_TARGET_DEATH_PASS` and `E2E_SPECTATE_RECONNECT_PASS`; all logged Host/Client participants later printed their E2E PASS message.
- **Observed teardown errors in run #52521972719:** the failing Client logged `NetworkConnection.DestroyTransport` detach warning with `System.NullReferenceException` at line 336, `ERROR: FATAL: Condition "!rc_owner" is true.` in Godot Mono `modules/mono/csharp_script.cpp:1264`, 108 leaked ObjectDB instances and 60 resources still in use. The Host also attempted Room, Round, Bomb and inventory RPC broadcasts from the peer-disconnect callback after ENet reported `Unable to send packet on channel 0, max channels: 0`. These observations are correlated with teardown; the logs do not yet prove which event causes the Client process abort.
- **Baseline comparison:** `scripts/network/NetworkConnection.cs`, `scripts/lobby/RoomLobby.cs`, `tests/SpectatingE2ETest.cs` and `tools/run_multiplayer_e2e.py` have identical blob SHAs on `main` and PR #100. Their current teardown/test implementation is therefore not introduced by the wallet PR.
- **Manual economy check:** the owner reported the 2v2 manual test was successful on 2026-12-29. No build SHA, machine/network details or test logs were supplied in this report; keep this as owner-reported manual evidence, separate from the failing spectating CI gate.
- **Persistent teardown observations from earlier runs:** a successful rerun on the same `09b456...` commit still reported repeated `ERROR: Condition "!peers_info.has(p_peer)" is true. Returning: ERR_INVALID_PARAMETER` and `NetworkConnection.DestroyTransport` cleanup warnings at line 336. The owner-only balance RPC rejection in the economy test was expected; the Client attempt was denied by RPC authority.
- **Additional evidence (2026-12-29, PR #106 head `c32b513ccb931f3e39f3444646c96eee065e9929`):** CI run [#52567355630](https://github.com/TN13007/OnlineGame/actions/runs/52567355630) selected `network` and failed during `dotnet build`, before running the spectating E2E. `tests/SpectatingE2ETest.cs` referenced `ConnectionState.Disconnected` twice without qualifying the nested enum declared by `NetworkConnection`; compiler errors were CS0103 at lines 60 and 112. This is a confirmed test-code compile error, not evidence about the original teardown hypothesis. PR #106 corrects both references in commit `90d68babd4a0aa909ecfe9837ab8ca1a2c4c9227`; network CI must be rerun before evaluating teardown behavior.
- **Next:** isolate the peer-detach/teardown path separately. Keep the six-process gate enabled; do not treat a successful retry as proof that the cleanup warning is fixed.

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
- **Implementation candidate:** #86 is being implemented on `feat/86-match-economy-rewards`; the code is not integrated into `main` until its PR is reviewed and merged. Keep shop, Armor and grenade value tuning dependent on their explicit decisions.
