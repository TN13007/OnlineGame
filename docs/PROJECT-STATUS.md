# Project Status

**Reviewed:** 2026-12-29  
**Integrated baseline:** `main` at `9e79865dd76cc92b0fa99aae5186c7c751da256e`  
**Current implementation candidate:** `feat/86-match-economy-rewards` (not yet integrated into `main`).  
**Latest merged follow-up:** [PR #97](https://github.com/TN13007/OnlineGame/pull/97) — six-process eliminated-Player spectating regression and PeerId rebind refresh.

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
- **Spectating follow-up:** [PR #97](https://github.com/TN13007/OnlineGame/pull/97) merged as `2dfc4d6cea0359420fee4efbf74b48c2372f5b2c`. Push CI [#52138923963](https://github.com/TN13007/OnlineGame/actions/runs/52138923963) and PR CI [#52138930341](https://github.com/TN13007/OnlineGame/actions/runs/52138930341) both passed on exact head `305ae0a7e3904af8453e0748e9bb0b87fa063426`; main CI #52139200272 passed on the merge commit. The six-process loopback regression covers one Host and five Clients. Manual Previous/Next camera usability and physical two-machine/Radmin acceptance remain unverified.
- **Other network acceptance:** manual Cancel during reconnect backoff and an in-progress retry remains unverified. Four-human 2v2 and physical two-machine/Radmin behavior are not established by the current 1v1 playtest.

## Active work and decisions

- [Epic #74 — Weapon, equipment and economy](https://github.com/TN13007/OnlineGame/issues/74) is the next gameplay track.
  - [#85](https://github.com/TN13007/OnlineGame/issues/85) records the owner-approved core economy/equipment rules from 2026-12-27. Remaining decisions are wallet cap, Light Armor price/points/mitigation, grenade stack/effect tuning and voluntary firearm drop controls. Forfeit permanently excludes a Player from subsequent Team Round payouts.
  - [#86](https://github.com/TN13007/OnlineGame/issues/86) is in implementation on `feat/86-match-economy-rewards`: Match-scoped wallets, Host-confirmed personal rewards, Team loss streaks, exactly-once settlement and private balance projection. It remains a PR candidate until CI and review complete.
  - [#88](https://github.com/TN13007/OnlineGame/issues/88) can develop the approved firearm roster and default Dagger melee. [#87](https://github.com/TN13007/OnlineGame/issues/87) shop depends on wallet and item/Armor definitions.
  - [#89](https://github.com/TN13007/OnlineGame/issues/89) implements firearm death-drop/looting/retention. [#90–#93](https://github.com/TN13007/OnlineGame/issues/90) cover utility lifecycle and HE/Flash/Smoke.
- [Epic #68](https://github.com/TN13007/OnlineGame/issues/68) remains open for later RoomLobby/Main maintainability work and conditional review. It is not the immediate gameplay path.
- Core starting loadout, wallet lifetime, reward tables, buy-only Prepare shop direction, death/retention rules and initial utility prices are owner-approved and recorded in [PROJECT-VISION.md](PROJECT-VISION.md) and Issue #85. Remaining tuning values are explicitly marked TBD. The #86 implementation candidate adds only the approved wallet/reward behavior; shop, Armor and utility tuning remain out of scope.

## Canonical document routing

- Product intent and open design decisions: [PROJECT-VISION.md](PROJECT-VISION.md).
- Capability IDs and lifecycle status: [FEATURE-CATALOG.md](FEATURE-CATALOG.md).
- Current blockers, failures and unresolved decisions: [SESSION-LOG.md](SESSION-LOG.md).
- As-built ownership/dependencies: [ARCHITECTURE-MAP.md](ARCHITECTURE-MAP.md).
- Development approval/branch/PR process: [WORKFLOW.md](WORKFLOW.md).
- Network behavior and multiplayer procedure: [NETWORKING.md](NETWORKING.md).
- Test selection and manual acceptance: [GODOT-TESTING.md](GODOT-TESTING.md) and [QUALITY-GATES.md](QUALITY-GATES.md).
