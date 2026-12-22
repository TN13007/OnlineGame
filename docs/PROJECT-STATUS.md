# Project Status

**Reviewed:** 2026-12-23  
**Main HEAD at this review:** `85fe16991ad22bc4493c8be3c90cfb02f5c9daab`  
**Integrated gameplay baseline:** `a73f4723baf5613d30cb0c0d7a4ca7df1bcc35b2`  
**Latest gameplay integration before this review:** [PR #33](https://github.com/TN13007/OnlineGame/pull/33), merged 2026-12-20  
**Documentation foundation:** [PR #34](https://github.com/TN13007/OnlineGame/pull/34), merged 2026-12-21  
**Match/Round test and visual-smoke extension:** [PR #36](https://github.com/TN13007/OnlineGame/pull/36)  
**Latest integrated-baseline CI evidence:** [PR run #50883561086](https://github.com/TN13007/OnlineGame/actions/runs/50883561086) and [push run #50883548133](https://github.com/TN13007/OnlineGame/actions/runs/50883548133), both passed on `e54eb0a`.  
**Candidate Bomb stack (not merged):** PR #50 `c99c0b3` (CI passed), PR #51 `236df9f` (CI passed), PR #52 `5321920` (CI passed), PR #53 `c042b31` (CI running when last checked). PR #49 holds this architecture/status documentation. Main remains `85fe169`; none of these candidate changes are integrated.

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

The elimination-based Match/Round loop is accepted for the tested 1v1 Host/Client scope. The first Bomb implementation now exists as a stacked candidate PR sequence (#50 → #51 → #52 → #53), but is **not integrated into main**. Gameplay rules are settled; Issues #21 and #22 remain open for exact-head CI, integration and manual two-instance acceptance, not for further gameplay decisions. The current candidate separates generic MatchRuleset from BombModeRuleset and keeps Bomb round simulation/outcome policy inside the Bomb package. CombatRole/SpawnSide rotation and Bomb outcomes are implemented in the candidate stack; Life/Ability remains a one-life adapter rather than a general revive/respawn runtime.

## Outstanding acceptance

- **Match/Round and combat:** 1v1 Host/Client manual acceptance is recorded above. Four independent Players / 2v2, Radmin or separate-machine network behavior, packet loss, full room capacity and reconnect boundary/race cases are not established by that playtest.
- **Networking/lobby:** configured capacity is 12 Players plus 6 Spectators, but full-capacity and overflow rejection still need playtest. Four-player movement/combat and late-join behavior remain unverified.
- **Spectating/reconnect:** teammate camera/switching acceptance and reconnect edge cases (5s/29s boundary, expiry fallback, pending-claim race, Cancel during backoff/retry and repeated reconnect) remain outstanding.
- **Arena:** five-zone visual/pathing acceptance remains outstanding.
- **Bomb mode:** candidate implementation is present on PRs #50–#53 (not in main). PR #50/#51/#52 CI passed on their exact listed heads; PR #53 CI was still running on `c042b31` at last check. Deterministic tests cover pre-plant elimination/draw, timeout, plant/defuse/fuse ordering, post-plant Defender elimination, Attacker-only elimination, mutual post-plant unavailability and role rotation. The remaining acceptance is actual two-instance gameplay of carrier selection, drop/pickup, plant/cancel, defuse, detonation, and current-state replication to Players/Spectators. Keep Issues #21/#22 open until this manual evidence is recorded; open Issues do not represent unresolved gameplay decisions.
- **Known CI warnings:** `assets/audio/pistol_shot.wav` import integrity/seek warning (5146 bytes versus expected 7541) and a MultiplayerAPI detach `NullReferenceException` cleanup warning. Neither is recorded as fixed.

## Settled gameplay rules baseline

| Rule | Settled value / behavior | Implementation state |
|---|---|---|
| Initial Bomb roles | Frozen TeamId → CombatRole assignment from RoleAssignmentRules | Implemented on candidate PR stack #50–#53; not in main |
| Role and physical side rotation | Teams exchange CombatRole and SpawnSide every 3 played Rounds; Draws count | Physical SpawnSide exists in main; CombatRole rotation is in candidate PR stack #50–#53 |
| Pre-plant elimination | If one Team cannot continue, the opposing CombatRole wins; mutual inability to continue is a Draw | Bomb-aware policy and deterministic tests in candidate PR stack #50–#53; not in main |
| After plant | If no Defender can continue, Attackers win immediately; Attacker elimination alone does not end the Round; if both teams cannot continue, Attacker wins | Implemented and deterministically tested on candidate PR stack; manual acceptance pending |
| Unplanted Round timeout | Defenders win | Implemented and deterministically tested on candidate PR stack; not in main |
| Defuse / detonation | Defuse → Defenders; fuse expiry → Attackers | Implemented and deterministically tested on candidate PR stack; manual acceptance pending |
| Bomb carrier / interaction | Random eligible Attacker; carrier death/disconnect drops; teammate pickup; valid-site stationary Interact plant; Defender Interact defuse; invalid/dead/disconnected interaction resets | Candidate implementation/replication in PR #52; actual two-instance acceptance pending |
| Bomb timing preset | Plant 3s; defuse 5s; fuse 40s; Round clock 100s, all configurable | Bomb values in candidate BombModeRuleset; generic Prepare/Round/Result timing frozen in MatchRuleset; Room RoundTimeSeconds remains the override (120s default) |
| Life / Ability | Independent from Game Mode; current one-life baseline, but selected policies determine revive/respawn eligibility and Team continuation | One-life behavior is active; Life/Ability configuration exists in candidate ruleset, but generalized revive/respawn continuation runtime is not implemented |
| Match score | First to 7; win +1; Draw +0; no overtime or max Round count | Implemented in main baseline |
| Side/role schedule | Swap after every 3 played Rounds; Draws count | Physical side rotation in main; CombatRole assignment/rotation in candidate PR stack |
| Room RoundCount | Metadata only; it does not cap the Match | Implemented in MatchRuntime |


The elimination-only mode's current Combat timeout with both Teams alive remains a Draw. Bomb uses its own settled timeout rule (unplanted clock expiry → Defenders); do not conflate the two mode policies.

**Next smallest step:** finish CI on PR #53, review the architecture/documentation diff, then perform the outstanding two-instance Bomb gameplay acceptance. After acceptance, integrate in dependency order: documentation PR #49, then code PRs #50 → #51 → #52 → #53 (subject to final owner review and explicit merge authorization). Keep #21/#22 open until manual evidence is attached.
