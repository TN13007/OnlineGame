# Project Status

**Reviewed:** 2026-12-26  
**Integrated baseline:** `main` at `f3fcfe01a7fb530f530a369b6d70c7148bdb60f1`  
**Main CI:** [Godot C# CI run #51838948467](https://github.com/TN13007/OnlineGame/actions/runs/51838948467) — Passed on this exact commit.  
**Active follow-up:** [Draft PR #95](https://github.com/TN13007/OnlineGame/pull/95), based on this main commit.

## Integrated baseline

- Godot 4.7.2 .NET / C# / .NET 10; top-down 2D tactical shooter.
- Host-authoritative ENet session over UDP. Room supports up to 12 Players and 6 Spectators (18 participants including the Host).
- Player movement/facing replication, server-authoritative hitscan combat, MatchPlayer identity, reconnect reservation and Avatar lifecycle are integrated.
- Match/Round loop: Prepare → Combat → Result; team elimination and timeout resolution; first to 7 points; physical spawn-side rotation every 3 played rounds.
- Bomb Objective: Host-authoritative world Bomb, pickup/drop, plant, defuse, fuse and ordered Round result. Integrated by [PR #54](https://github.com/TN13007/OnlineGame/pull/54).
- Player Inventory: four shared slots, stack quantities, item-definition identity and per-instance selection. The carried objective Bomb is projected from Bomb-owned state. Integrated by [PRs #67](https://github.com/TN13007/OnlineGame/pull/67), [#76](https://github.com/TN13007/OnlineGame/pull/76), [#79](https://github.com/TN13007/OnlineGame/pull/79) and [#81](https://github.com/TN13007/OnlineGame/pull/81).
- Vision: modular map-configured forward FOV and obstacle occlusion, with Host-authoritative per-recipient visibility. Integrated by [PRs #56](https://github.com/TN13007/OnlineGame/pull/56), [#63](https://github.com/TN13007/OnlineGame/pull/63), [#64](https://github.com/TN13007/OnlineGame/pull/64) and [#65](https://github.com/TN13007/OnlineGame/pull/65).
- Contextual connection/lobby controls, in-match status UI and Escape menu are integrated by [PR #61](https://github.com/TN13007/OnlineGame/pull/61).
- Architecture ownership/regression baseline is recorded in [ARCHITECTURE-MAP.md](ARCHITECTURE-MAP.md). Vision and Host capacity profiling are complete for their documented loopback workloads; the measured Host visibility optimization is in [PR #84](https://github.com/TN13007/OnlineGame/pull/84).

## Acceptance and verification boundaries

- **Match/Round:** owner manually accepted the 1v1 Host/Client loop on 2026-12-22, including phase/score replication, real shooting, side switching and first-to-7 completion. This does not establish 2v2 or physical-network acceptance.
- **Bomb Objective and result ordering:** owner confirmed manual testing and acceptance of the gameplay delivered by PR #54 before merge. The exact per-case Host/Client matrix was not transcribed; do not invent additional test observations.
- **Vision and contextual UI:** owner manually tested and accepted the relevant merged PRs (#56/#65 and #61). This records acceptance of the tested scope, not a claim of full-capacity physical-network testing.
- **Room capacity/performance:** PR #77 profiled a real multi-process loopback ENet Host at 1v1 and configured maximum capacity (12 Players + 6 Spectators). This is not a Radmin, NAT or separate-machine performance test.
- **Spectating follow-up:** [PR #95](https://github.com/TN13007/OnlineGame/pull/95) is Draft. Its six-process test step failed on head `0619d5cffd817e34dd202ce79f872b647f0eadc4` in [CI run #51839439089](https://github.com/TN13007/OnlineGame/actions/runs/51839439089); earlier validation, import, build, smoke and two-process steps passed. The cause is not recorded here. PR #95 does not establish manual Previous/Next camera usability or physical two-machine acceptance. Issue #19 is currently closed although PR #95 still references it; reconcile tracking when reviewing that PR. Do not mark this follow-up Verified from the failed run.
- **Other network acceptance:** manual Cancel during reconnect backoff and an in-progress retry remains unverified. Four-human 2v2 and physical two-machine/Radmin behavior are not established by the current 1v1 playtest.

## Active work and decisions

- [Epic #74 — Weapon, equipment and economy](https://github.com/TN13007/OnlineGame/issues/74) is the next gameplay track.
  - [#85](https://github.com/TN13007/OnlineGame/issues/85) is the decision gate. Starting loadout, wallet/rewards, prices, selling, death/drop and grenade rules are still proposals/open decisions.
  - [#86](https://github.com/TN13007/OnlineGame/issues/86) economy and [#88](https://github.com/TN13007/OnlineGame/issues/88) weapon archetypes can proceed after the relevant #85 decisions are accepted.
  - [#87](https://github.com/TN13007/OnlineGame/issues/87) shop depends on the approved economy and item catalog. [#89](https://github.com/TN13007/OnlineGame/issues/89) covers firearm pickup/drop. [#90–#93](https://github.com/TN13007/OnlineGame/issues/90) cover throwable lifecycle and HE/Flash/Smoke.
- [Epic #68](https://github.com/TN13007/OnlineGame/issues/68) remains open for later RoomLobby/Main maintainability work and conditional review. It is not the immediate gameplay path.
- No economy/loadout/grenade rules were changed during this documentation reconciliation. Keep [PROJECT-VISION.md](PROJECT-VISION.md) unchanged until the owner accepts the relevant decisions.

## Canonical document routing

- Product intent and open design decisions: [PROJECT-VISION.md](PROJECT-VISION.md).
- Capability IDs and lifecycle status: [FEATURE-CATALOG.md](FEATURE-CATALOG.md).
- Current blockers, failures and unresolved decisions: [SESSION-LOG.md](SESSION-LOG.md).
- As-built ownership/dependencies: [ARCHITECTURE-MAP.md](ARCHITECTURE-MAP.md).
- Development approval/branch/PR process: [WORKFLOW.md](WORKFLOW.md).
- Network behavior and multiplayer procedure: [NETWORKING.md](NETWORKING.md).
- Test selection and manual acceptance: [GODOT-TESTING.md](GODOT-TESTING.md) and [QUALITY-GATES.md](QUALITY-GATES.md).
