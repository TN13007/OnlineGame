# Project Status

**Reviewed:** 2026-12-23  
**Main HEAD at this review:** `85fe16991ad22bc4493c8be3c90cfb02f5c9daab`  
**Integrated gameplay baseline:** `a73f4723baf5613d30cb0c0d7a4ca7df1bcc35b2`  
**Latest gameplay integration before this review:** [PR #33](https://github.com/TN13007/OnlineGame/pull/33), merged 2026-12-20  
**Documentation foundation:** [PR #34](https://github.com/TN13007/OnlineGame/pull/34), merged 2026-12-21  
**Match/Round test and visual-smoke extension:** [PR #36](https://github.com/TN13007/OnlineGame/pull/36)  
**Latest PR CI evidence before this documentation update:** [PR run #50883561086](https://github.com/TN13007/OnlineGame/actions/runs/50883561086) and [push run #50883548133](https://github.com/TN13007/OnlineGame/actions/runs/50883548133), both passed on `e54eb0a`.

## Integrated baseline

- Godot 4.7.2 .NET, C# and .NET 10; top-down 2D tactical-shooter prototype.
- Host-authoritative ENet session over UDP; configurable room/lobby, Player and Spectator roles, replicated Player movement/facing, and server-authoritative hitscan combat.
- Application room limit: **18 participants total** — up to **12 Players** (6 per team) and **6 Spectators**. The host is included in the 18; transport accepts up to 17 remote clients.
- Client reconnect retries with a 10-second attempt timeout, exponential delay from about 1 to 15 seconds and jitter. An in-Match Player reservation lasts 30 seconds and can restore the existing character.
- PR #33 integrates the elimination-based Match/Round loop: Prepare → Combat → Result → Prepare; team elimination or timeout resolves a round; first to 7 points wins; physical spawn sides rotate every 3 played rounds; connected Players reset and waiting-room barriers follow the phase.
- PR #34 integrates the Phase 1 documentation foundation: AI entry point, risk-based document routing, canonical document ownership and current findings separated from history.
- PR #36 adds a separate-process host/client Match/Round E2E scenario and rendered UI smoke screenshots in CI. The E2E uses deterministic server-side elimination through PlayerHealth; it verifies production round/match resolution, replication, reset, side rotation, reconnect and first-to-7 cleanup, but does not simulate weapon input.
- Owner manual acceptance on 2026-12-22 confirms the elimination-based loop in a **1v1 Host/Client session**: phase transitions and scoring replicated, real shooting was exercised, side switching was checked, and the Match ended 7–2. This acceptance is scoped to 1v1; the exact build SHA and physical network topology were not included in the supplied log.

Canonical ownership: [FEATURE-CATALOG.md](FEATURE-CATALOG.md) tracks feature IDs/status; [NETWORKING.md](NETWORKING.md) owns host/client behavior and multiplayer procedures; [SYSTEM-LIFECYCLE.md](SYSTEM-LIFECYCLE.md) owns lifecycle contracts; [WORKFLOW.md](WORKFLOW.md) owns development process.

## Current focus

The elimination-based Match/Round loop is accepted for the tested 1v1 Host/Client scope. The next gameplay increment is the Bomb Objective. The gameplay rules are settled; Issues #21 and #22 remain open for implementation and verification, not owner decisions. The opening TeamId → CombatRole assignment is supplied by RoleAssignmentRules; CombatRole and physical SpawnSide switch after every three played Rounds. An unplanted Round timeout awards Defenders. Life/Ability/Timing/Outcome remain independent configuration described in MATCH-ROUND-MODE-ARCHITECTURE.md.

## Outstanding acceptance

- **Match/Round and combat:** 1v1 Host/Client manual acceptance is recorded above. Four independent Players / 2v2, Radmin or separate-machine network behavior, packet loss, full room capacity and reconnect boundary/race cases are not established by that playtest.
- **Networking/lobby:** configured capacity is 12 Players plus 6 Spectators, but full-capacity and overflow rejection still need playtest. Four-player movement/combat and late-join behavior remain unverified.
- **Spectating/reconnect:** teammate camera/switching acceptance and reconnect edge cases (5s/29s boundary, expiry fallback, pending-claim race, Cancel during backoff/retry and repeated reconnect) remain outstanding.
- **Arena:** five-zone visual/pathing acceptance remains outstanding.
- **Bomb mode:** the carrier, plant, defuse, fuse, drop/pickup, cancellation, outcome and side/role rotation rules are specified in Issues #16, #21 and #22 and the Match/Round architecture document. They are **not implemented or gameplay-accepted yet**. Remaining work is implementation, deterministic boundary tests, replication to Players/Spectators and manual two-instance acceptance. Do not treat open Issues #21/#22 as unresolved gameplay decisions.
- **Known CI warnings:** `assets/audio/pistol_shot.wav` import integrity/seek warning (5146 bytes versus expected 7541) and a MultiplayerAPI detach `NullReferenceException` cleanup warning. Neither is recorded as fixed.

## Settled gameplay rules baseline

| Rule | Settled value / behavior | Implementation state |
|---|---|---|
| Initial Bomb roles | Frozen TeamId → CombatRole assignment from RoleAssignmentRules | Not implemented |
| Role and physical side rotation | Teams exchange CombatRole and SpawnSide every 3 played Rounds; Draws count | Physical SpawnSide rotation exists; CombatRole rotation not implemented |
| Pre-plant elimination | If one Team cannot continue, the opposing CombatRole wins; mutual inability to continue is a Draw | Current elimination-only policy is implemented for the no-return baseline; Bomb-aware evaluator not implemented |
| After plant | If no Defender can continue, Attackers win immediately; Attacker elimination alone does not end the Round; defuse/detonation decide while a Defender can continue | Not implemented |
| Unplanted Round timeout | Defenders win | Not implemented; current generic elimination Round timeout remains Draw |
| Defuse / detonation | Defuse → Defenders; fuse expiry → Attackers | Not implemented |
| Bomb carrier / interaction | Random eligible Attacker; carrier death/disconnect drops; teammate pickup; valid-site stationary Interact plant; Defender Interact defuse; invalid/dead/disconnected interaction resets | Not implemented |
| Bomb timing preset | Plant 3s; defuse 5s; fuse 40s; Round clock 100s, all configurable | Not implemented; Room RoundTimeSeconds currently defaults to 120s and is the Room override |
| Life / Ability | Independent from Game Mode; current one-life baseline, but selected Life/Ability policies determine revive/respawn eligibility and Team continuation | HP/alive only exists; general Life/Ability policy not implemented |
| Match score | First to 7; win +1; Draw +0; no overtime or max Round count | Implemented for current elimination loop |
| Side/role schedule | Swap after every 3 played Rounds; Draws count | Side rotation implemented; role schedule awaits Bomb integration |
| Room RoundCount | Metadata only; it does not cap the Match | Not used by MatchResult |

The elimination-only mode's current Combat timeout with both Teams alive remains a Draw. Bomb uses its own settled timeout rule (unplanted clock expiry → Defenders); do not conflate the two mode policies.

**Next smallest step:** implement the first Bomb slice against this rules baseline, using the MatchRuleset architecture in [PR #49](https://github.com/TN13007/OnlineGame/pull/49), then add deterministic outcome-boundary tests and separate-instance/manual acceptance. No gameplay decision needs to be re-opened for that implementation.
