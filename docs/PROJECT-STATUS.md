# Project Status

**Reviewed:** 2026-12-22  
**Main HEAD at review start (before PR #36):** `94bdb321d58fc06b5383348e22a79a52496acc65`  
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

The elimination-based Match/Round loop is accepted for 1v1. The next gameplay increment is the Bomb Objective, after the remaining Team A/B to Attacker/Defender mapping and timeout decision is confirmed. Do not silently infer that mapping from physical spawn-side rotation.

## Outstanding acceptance

- **Match/Round and combat:** 1v1 Host/Client manual acceptance is recorded above. Four independent Players / 2v2, Radmin or separate-machine network behavior, packet loss, full room capacity and reconnect boundary/race cases are not established by that playtest.
- **Networking/lobby:** configured capacity is 12 Players plus 6 Spectators, but full-capacity and overflow rejection still need playtest. Four-player movement/combat and late-join behavior remain unverified.
- **Spectating/reconnect:** teammate camera/switching acceptance and reconnect edge cases (5s/29s boundary, expiry fallback, pending-claim race, Cancel during backoff/retry and repeated reconnect) remain outstanding.
- **Arena:** five-zone visual/pathing acceptance remains outstanding.
- **Bomb mode:** planting, bomb countdown, defusing, detonation and authoritative bomb-mode timeout outcomes are not implemented/accepted. Team A/B to Attacker/Defender mapping remains an owner decision.
- **Known CI warnings:** `assets/audio/pistol_shot.wav` import integrity/seek warning (5146 bytes versus expected 7541) and a MultiplayerAPI detach `NullReferenceException` cleanup warning. Neither is recorded as fixed.

## Owner decisions and next handoff

The current elimination-based slice resolves a Combat timeout with both teams alive as a draw. Issue #22 records that a live Bomb-mode timeout awards Defenders, but the Team A/B to Attack/Defend mapping is not established. Confirm the mapping and timeout behavior before implementing the Bomb Objective tracked by [Issue #21](https://github.com/TN13007/OnlineGame/issues/21) and [Issue #22](https://github.com/TN13007/OnlineGame/issues/22).

**Next smallest step:** confirm Team A/B to Attacker/Defender mapping and the Bomb-mode timeout rule; then proceed with the focused Bomb Objective work.
