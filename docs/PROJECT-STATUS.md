# Project Status

**Reviewed:** 2026-12-30  
**Latest integrated code baseline:** `main` implementation at `3e6c617dd4fb64a68f3bd4d82c5303bc37ee177a` (PR #110).  
**Documentation baseline checked:** `main` at `da6a9b287e42810361041b6d0c51e5e637debcdd` (docs-only PR #113, after RoomLobby synchronization).  
**Last verified main CI:** [Godot C# CI run #52755774452](https://github.com/TN13007/OnlineGame/actions/runs/52755774452), attempt 2 — full 16-step suite passed on exact main SHA `da6a9b287e42810361041b6d0c51e5e637debcdd`. Attempt 1 failed when a spectating process exited after printing its PASS markers; retry passed without code changes. Post-PR #110 merge CI [#52750730362](https://github.com/TN13007/OnlineGame/actions/runs/52750730362) also passed on the code merge commit.  
**Latest Room architecture integration:** [PR #110](https://github.com/TN13007/OnlineGame/pull/110) merged as `3e6c617dd4fb64a68f3bd4d82c5303bc37ee177a`; RoomLobby View/Network adapters and three explicit integration controllers are integrated.  
**Latest economy integration:** [PR #100](https://github.com/TN13007/OnlineGame/pull/100) merged; Match-scoped wallets, rewards, settlement and private balance projection are integrated.  
**Latest merged gameplay-design follow-up:** [PR #99](https://github.com/TN13007/OnlineGame/pull/99) — exploratory 2v2 balance simulation and approved v1 combat baseline documentation.

## Integrated baseline

- Godot 4.7.2 .NET / C# / .NET 10; top-down 2D tactical shooter.
- Host-authoritative ENet session over UDP. Room supports up to 12 Players and 6 Spectators (18 participants including the Host).
- Player movement/facing replication, server-authoritative hitscan combat, MatchPlayer identity, reconnect reservation and Avatar lifecycle are integrated.
- Match/Round loop: Prepare → Combat → Result; team elimination and timeout resolution; first to 7 points; physical spawn-side rotation every 3 played rounds.
- Match Economy: MatchPlayerId-scoped wallets, Host-confirmed personal rewards, Team Round payouts/loss streaks, exactly-once settlement and owner-only balance projection are integrated by PR #100.
- Bomb Objective: Host-authoritative world Bomb, pickup/drop, plant, defuse, fuse and ordered Round result. Integrated by [PR #54](https://github.com/TN13007/OnlineGame/pull/54).
- Player Inventory: four shared slots, stack quantities, item-definition identity and per-instance selection. The carried objective Bomb is projected from Bomb-owned state. Integrated by [PRs #67](https://github.com/TN13007/OnlineGame/pull/67), [#76](https://github.com/TN13007/OnlineGame/pull/76), [#79](https://github.com/TN13007/OnlineGame/pull/79) and [#81](https://github.com/TN13007/OnlineGame/pull/81).
- Vision: modular map-configured forward FOV and obstacle occlusion, with Host-authoritative per-recipient visibility. Integrated by [PRs #56](https://github.com/TN13007/OnlineGame/pull/56), [#63](https://github.com/TN13007/OnlineGame/pull/63), [#64](https://github.com/TN13007/OnlineGame/pull/64) and [#65](https://github.com/TN13007/OnlineGame/pull/65).
- Contextual connection/lobby controls, in-match status UI and Escape menu are integrated by [PR #61](https://github.com/TN13007/OnlineGame/pull/61).
- Tiered verification runner is integrated by [PR #102](https://github.com/TN13007/OnlineGame/pull/102); PRs select a conservative CI tier, while main pushes and manual runs use the full suite.
- Spectating teardown is stabilized by [PR #106](https://github.com/TN13007/OnlineGame/pull/106): Clients now leave sequentially while the Host observes each disconnect, and repeated transport teardown is idempotent. The six-process E2E and post-merge full CI passed.
- Player damage coordination is implemented by [PR #107](https://github.com/TN13007/OnlineGame/pull/107): PlayerDamageService applies directional Armor mitigation before PlayerHealthService applies remaining HP damage; PlayerRuntime now owns movement intent/timeout only. Armor equip/purchase, Armor replication and presentation remain future work.
- Architecture ownership/regression baseline is recorded in [ARCHITECTURE-MAP.md](ARCHITECTURE-MAP.md). Vision and Host capacity profiling are complete for their documented loopback workloads; the measured Host visibility optimization is in [PR #84](https://github.com/TN13007/OnlineGame/pull/84).
- Session/network lifecycle cleanup is integrated by [PR #109](https://github.com/TN13007/OnlineGame/pull/109). RoomLobby responsibility extraction is integrated by [PR #110](https://github.com/TN13007/OnlineGame/pull/110): `RoomLobbyView`, `RoomLobbyNetwork`, `RoomPlayerIntegrationController`, `RoomMatchIntegrationController` and `RoomSpectatorIntegrationController`. Main remains the composition root; this PR does not extract the separate Match/Round/Economy workflow.

## Acceptance and verification boundaries

- **Match/Round:** owner manually accepted the 1v1 Host/Client loop on 2026-12-22, including phase/score replication, real shooting, side switching and first-to-7 completion. This does not establish 2v2 or physical-network acceptance.
- **Bomb Objective and result ordering:** owner confirmed manual testing and acceptance of the gameplay delivered by PR #54 before merge. The exact per-case Host/Client matrix was not transcribed; do not invent additional test observations.
- **Vision and contextual UI:** owner manually tested and accepted the relevant merged PRs (#56/#65 and #61). This records acceptance of the tested scope, not a claim of full-capacity physical-network testing.
- **Room capacity/performance:** PR #77 profiled a real multi-process loopback ENet Host at 1v1 and configured maximum capacity (12 Players + 6 Spectators). This is not a Radmin, NAT or separate-machine performance test.
- **Spectating follow-up:** [PR #97](https://github.com/TN13007/OnlineGame/pull/97) merged as `2dfc4d6cea0359420fee4efbf74b48c2372f5b2c`. Push CI [#52138923963](https://github.com/TN13007/OnlineGame/actions/runs/52138923963) and PR CI [#52138930341](https://github.com/TN13007/OnlineGame/actions/runs/52138930341) both passed on exact head `305ae0a7e3904af8453e0748e9bb0b87fa063426`; main CI #52139200272 passed on the merge commit. The six-process loopback regression covers one Host and five Clients. Manual Previous/Next camera usability and physical two-machine/Radmin acceptance remain unverified.
- **Economy (#86 / PR #100):** automated Host/Client ENet coverage is 1v1 and exercises private wallet projection, Host-resolved Pistol damage/reward, Team payout and wallet preservation through reconnect. The owner reported a successful manual 2v2 test on 2026-12-29; the exact build SHA, machine/network setup and per-case logs were not recorded, so do not infer physical two-machine/Radmin acceptance or a fully reproducible test record.
- **Balance simulation:** [PR #99](https://github.com/TN13007/OnlineGame/pull/99) adds a synthetic 2v2 economy/combat model and tests. Its hit rates, encounter bands and directional hit distribution are assumptions, not telemetry. It does not simulate Bomb objectives or validate human balance, and it changes no runtime gameplay code or weapon Resources. Treat [BALANCE-SIMULATION.md](BALANCE-SIMULATION.md) as exploratory evidence only.
- **Other network acceptance:** manual Cancel during reconnect backoff and an in-progress retry remains unverified. Four-human 2v2 and physical two-machine/Radmin behavior are not established by the current 1v1 playtest.

## Active work and decisions

- [Epic #74 — Weapon, equipment and economy](https://github.com/TN13007/OnlineGame/issues/74) is the current gameplay track.
  - [#85](https://github.com/TN13007/OnlineGame/issues/85) records the owner-approved economy and v1 combat baseline: 100 HP; Pistol 20/0.24 s, Light Rifle 20/0.16 s, Heavy Rifle 30/0.20 s, Sniper 50/1.00 s; directional Armor 40 durability per equipped direction with 50% absorption. Remaining decisions are wallet cap, Armor price/hit-sector boundaries/replacement behavior, grenade stack/effect tuning and voluntary firearm drop controls. Forfeit payout eligibility is resolved: forfeited Players receive no later Team Round payouts.
  - [#86](https://github.com/TN13007/OnlineGame/issues/86) is integrated by [PR #100](https://github.com/TN13007/OnlineGame/pull/100); it is no longer an implementation candidate. Automated ENet coverage is 1v1; the owner-reported manual 2v2 result is recorded above with its evidence limits.
  - [#87](https://github.com/TN13007/OnlineGame/issues/87) Shop depends on the integrated wallet, Match/Round eligibility, authored item definitions and shared Inventory. [#88](https://github.com/TN13007/OnlineGame/issues/88) weapon handling proceeds independently of Shop/Economy. Draft PR #111 now contains the generic runtime/action split, weapon definition hierarchy/catalog, shared hitscan scene and authored firearm damage/cadence baseline; Dagger runtime/default loadout, remaining handling properties and owner playtest are still outstanding.
  - [#89](https://github.com/TN13007/OnlineGame/issues/89) implements firearm death-drop/looting/retention. [#90–#93](https://github.com/TN13007/OnlineGame/issues/90) cover utility lifecycle and HE/Flash/Smoke.
- [Epic #68](https://github.com/TN13007/OnlineGame/issues/68) remains open for the conditional BombModeController review (Phase 3), Main UI responsibility cleanup (Phase 4) and measurement-gated future work (Phase 5). RoomLobby extraction (Phase 2B) is complete in PR #110. The broader Match/Round/Economy workflow in Main is outside the completed RoomLobby refactor and is not included in Phase 4's UI-only scope.
- Item runtime/weapon-definition work is in Draft [PR #111](https://github.com/TN13007/OnlineGame/pull/111) for Issue #88 at head `36e1b30225f9dfb5f232043b8c950acf9452407f`, based on current main `da6a9b287e42810361041b6d0c51e5e637debcdd` (16 commits ahead / 0 behind). Exact-head pull_request CI [#52756394692](https://github.com/TN13007/OnlineGame/actions/runs/52756394692), attempt 2, passed the full selected 16-step suite. Attempt 1 failed at six-process spectating after assertions passed; the retry passed without code changes. PR #111 remains Draft and unmerged. It is a foundation/content increment, not completion of all five weapon archetypes; Dagger runtime/default loadout, remaining handling and manual weapon-feel acceptance remain outstanding.
- Core starting loadout, wallet lifetime, reward tables, buy-only Prepare shop direction, death/retention rules, initial utility prices and v1 combat/Armor numerical baseline are owner-approved and recorded in [PROJECT-VISION.md](PROJECT-VISION.md) and Issue #85. Armor price and remaining behavior choices are still TBD. The balance simulation is exploratory and does not change those runtime rules or settle Armor pricing.

## Canonical document routing

- Product intent and open design decisions: [PROJECT-VISION.md](PROJECT-VISION.md).
- Capability IDs and lifecycle status: [FEATURE-CATALOG.md](FEATURE-CATALOG.md).
- Current blockers, failures and unresolved decisions: [SESSION-LOG.md](SESSION-LOG.md).
- As-built subsystem ownership: [ARCHITECTURE-MAP.md](ARCHITECTURE-MAP.md).
- Cross-system prerequisites, consumers and dependency types: [DEPENDENCY-MATRIX.md](DEPENDENCY-MATRIX.md).
- Development approval/branch/PR process: [WORKFLOW.md](WORKFLOW.md).
- Network behavior and multiplayer procedure: [NETWORKING.md](NETWORKING.md).
- Test selection and manual acceptance: [GODOT-TESTING.md](GODOT-TESTING.md) and [QUALITY-GATES.md](QUALITY-GATES.md).
