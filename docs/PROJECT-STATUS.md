# Project Status

**Reviewed:** 2026-12-22  
**Current `main` HEAD:** `94bdb321d58fc06b5383348e22a79a52496acc65`  
**Integrated gameplay baseline:** `a73f4723baf5613d30cb0c0d7a4ca7df1bcc35b2`  
**Latest gameplay integration:** [PR #33](https://github.com/TN13007/OnlineGame/pull/33), merged 2026-12-20  
**Latest documentation integration:** [PR #34](https://github.com/TN13007/OnlineGame/pull/34), merged 2026-12-21  
**Main CI evidence:** [run #50874312490](https://github.com/TN13007/OnlineGame/actions/runs/50874312490) passed on the exact current `main` HEAD.

## Integrated baseline

- Godot 4.7.2 .NET, C# and .NET 10; top-down 2D tactical-shooter prototype.
- Host-authoritative ENet session over UDP; configurable room/lobby, Player and Spectator roles, replicated Player movement/facing, and server-authoritative hitscan combat.
- Application room limit: **18 participants total** — up to **12 Players** (6 per team) and **6 Spectators**. The host is included in the 18; transport accepts up to 17 remote clients.
- Client reconnect retries with a 10-second attempt timeout, exponential delay from about 1 to 15 seconds and jitter. An in-Match Player reservation lasts 30 seconds and can restore the existing character.
- PR #33 integrates the elimination-based Match/Round loop: Prepare → Combat → Result → Prepare; team elimination or timeout resolves a round; first to 7 points wins; physical spawn sides rotate every 3 played rounds; connected Players reset and waiting-room barriers follow the phase.
- PR #34 integrates the Phase 1 documentation foundation on `main`: a concise AI entry point, risk-based document routing, canonical document ownership, current findings separated from historical records, and consistent documentation branch policy.
- Automated coverage includes repository validators, Python regression tests, Godot import/build/smoke, single-process multiplayer lifecycle integration and a separate-process host/client integration scenario.

Canonical ownership: [FEATURE-CATALOG.md](FEATURE-CATALOG.md) tracks feature IDs/status; [NETWORKING.md](NETWORKING.md) owns network behavior and multiplayer procedures; [SYSTEM-LIFECYCLE.md](SYSTEM-LIFECYCLE.md) owns system lifecycle contracts; [WORKFLOW.md](WORKFLOW.md) owns the end-to-end development process.

## Active work

No pull request was open when this status was reviewed on 2026-12-22. PR #34's documentation foundation is merged into `main`; no gameplay implementation PR is currently open.

## Outstanding acceptance

- **Match/Round:** the single-process lifecycle test exercises Prepare/Combat/Result/Prepare, deterministic round/match helpers, Player reset and barrier state. The separate-process test covers host + one client joining, Match start/Prepare replication and host-loss detection only. A complete two-instance round cycle, elimination/respawn, round-3 side rotation, first-to-7 completion, barrier collision and reconnect across Prepare still need owner playtest.
- **Networking/lobby/combat:** owner evidence covers local two-instance host + one client and the primary reconnect path. Radmin two-machine play, separate-peer combat/late-join behavior, four-player play, full 12 Player + 6 Spectator capacity and overflow rejection are not established by that evidence.
- **Spectating/reconnect:** teammate camera/switching acceptance and reconnect edge cases (5s/29s boundary, expiry fallback, pending-claim race, Cancel during backoff/retry and repeated reconnect) remain outstanding.
- **Arena:** five-zone visual/pathing acceptance remains outstanding.
- **Known warning:** `assets/audio/pistol_shot.wav` has an import integrity/seek warning (5146 bytes versus the expected 7541). This is a recorded limitation, not proof of a gameplay blocker.

## Owner decisions and next handoff

The current elimination-based slice resolves a Combat timeout with both teams alive as a draw. Issue #22 records that a live Bomb-mode timeout awards Defenders, but the Team A/B to Attack/Defend mapping is not established. Do not silently map a team or change the rule. Confirm the mapping and timeout behavior before integrating Bomb Objective.

**Next smallest step:** owner manually accepts the integrated Match/Round loop in two game instances, then confirms the Attack/Defend mapping and timeout rule before Bomb Objective work.
