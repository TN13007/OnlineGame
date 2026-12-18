# Project Status and Handoff

**Project:** OnlineGame — 2D tactical shooter prototype  
**Status:** Host-authoritative multiplayer, server-authoritative combat and configurable room lobby are Implemented; arena/round preparation increment In Progress  
**Last reviewed:** 2026-12-19  
**Default branch:** main  
**Active implementation branch:** `refactor/24-split-room-lobby-systems` (Issue #24; PR #25 open)

## Implemented baseline

Verified from the current default-branch tree at `dc1e57bcda7c43d551e97091b9f3f1f03f95ff17`:

- Godot 4.7.2 .NET project using C# and .NET 10.
- Editor-authored top-down test arena and reusable circular Player scene.
- Local WASD movement relative to facing and horizontal mouse-driven facing.
- Server-authoritative hitscan pistol, cooldown, damage, replicated health and Player elimination.
- Host-authoritative ENet listen server for up to 18 room participants (12 Players and 6 Spectators).
- Server-owned Player spawning/despawning and replicated Player movement/facing.
- Configurable room settings, Team A/B lineup slots, separate lineup/config locks, host-controlled Match start/end and Spectator follow/cycle.
- Client retry after failed Join or host loss, with per-attempt timeout, exponential backoff, jitter and Cancel.
- GitHub Actions validation, validator regression tests, Godot import, C# build, solution generation, main-scene smoke and multiplayer lifecycle integration test.

PR #8, #9, #11, #13 and #15 are merged into `main`; PR #23's safe session teardown fix is also included in `main`. Issue #16 tracks the next complete round/reconnect lifecycle increment. Issue #24 / PR #25 is the current RoomLobby ownership refactor.

## Product direction

OnlineGame is a tactical top-down 2D multiplayer shooter prototype. The first intended mode remains a 2v2 bomb-plant/defuse mode. Detailed controls, weapon balance, economy values, bomb timings, match structure and delivery target remain exploratory. The full draft GDD and open decisions are maintained in `docs/PROJECT-VISION.md`; the capability inventory and feature lifecycle are maintained in `docs/FEATURE-CATALOG.md`.

## Multiplayer implementation

- **Issue:** https://github.com/TN13007/OnlineGame/issues/7
- **Merged PR:** https://github.com/TN13007/OnlineGame/pull/8
- **Authority:** host-authoritative listen server; host is also a player.
- **Capacity:** one host plus up to 17 remote clients, with application capacity of 12 Players and 6 Spectators.
- **Transport:** Godot `ENetMultiplayerPeer` over UDP, direct IP and port 7000; Radmin VPN is the intended friend-playtest network.
- **Replication:** Godot `MultiplayerSpawner`, `MultiplayerSynchronizer` and reliable authority RPCs for discrete state changes.
- **Reconnect:** clients retry failed joins and lost host connections. Each attempt times out after 10 seconds; retry backoff grows from about 1 second to a 15-second cap with ±20% jitter.
- **Feature status:** NET-01, NET-02 and NET-04 are Implemented, not fully Verified. Radmin two-machine, full capacity and separate-peer acceptance remain deferred.

## Combat implementation

- **Issue / PR:** [Issue #10](https://github.com/TN13007/OnlineGame/issues/10) / [PR #11](https://github.com/TN13007/OnlineGame/pull/11), merged.
- **Architecture:** server-authoritative simulation and client-side presentation prediction.
- **Responsibilities:** `Pistol` resolves cooldown/spread/raycast; `PistolPresentation` owns effects/audio; `CombatNetwork` owns RPC routing; `PlayerHealth` owns HP and is replicated by `MultiplayerSynchronizer`.
- **Manual acceptance:** separate-peer shot replication, hit/HP consistency, late-join HP snapshot and visual de-duplication remain pending.

## Room lobby implementation

- **Feature:** [Issue #12](https://github.com/TN13007/OnlineGame/issues/12) / [PR #13](https://github.com/TN13007/OnlineGame/pull/13), merged.
- **Ownership refactor:** [Issue #24](https://github.com/TN13007/OnlineGame/issues/24) / [PR #25](https://github.com/TN13007/OnlineGame/pull/25), in review.
- **RoomLobby:** coordinates `RoomMembership`, `RoomConfiguration`, `RoomLifecycle` and `RoomReplication`. It owns Lobby presentation and remains the RPC endpoint to preserve the existing RPC node path.
- **Child responsibilities:** RoomMembership owns participants, roles, Team/Slot and lineup rules; RoomConfiguration owns settings, validation and config lock; RoomLifecycle owns Lobby/Match state and pending transitions; RoomReplication owns snapshot/configuration serialization and validation.
- **Main:** coordinates Match start/end with Player Lifecycle, RoundController and CombatNetwork. It owns Player spawning/despawning and Spectator camera targeting. RoomLobby has no PlayerController references, Player resolver, or Player lifecycle callbacks.
- **Match start:** RoomLobby validates the host request and lineup, emits a participant snapshot to Main, then commits Match state only after Main reports whether all Players spawned successfully. Main rolls back already spawned Players if a later spawn fails.
- **Match end:** RoomLobby requests completion; Main despawns registered Players and reports completion before RoomLobby returns to Lobby.
- **Networking contract:** room RPC endpoints remain on the RoomLobby node; JSON snapshot field names and data shape remain unchanged.
- **Manual acceptance:** separate-peer role requests, 12 Player + 6 Spectator capacity, late-join Spectator behavior, drag/drop, spectator camera and Radmin remain pending.

## Completed increment — Issue #14 / PR #15

- **Branch:** `feat/14-five-zone-round-prepare` (merged into `main` through PR #15).
- **Map:** two waiting rooms at opposite ends, Mid between them, A/B sites near Team B's waiting room, and corridors connecting the five areas. Team spawn markers are moved into their waiting rooms.
- **Round state:** `GameState` stores the current phase and the local monotonic timestamp of its latest transition. Systems read `CurrentPhase` and `PhaseElapsedSeconds`; `RoundController` owns transitions and the host-only 20-second Prepare timer. Host phase changes replicate reliably; each peer records its own local observation time when applying a phase.
- **Lifecycle:** Match start begins Prepare; timer expiry begins Combat; `CompleteRound()` lets the future round-resolution system start the next Prepare; Match end/session teardown returns to Inactive. No gameplay condition calls `CompleteRound()` yet.
- **Non-goals:** bomb plant/defuse, scoring, round resolution/win conditions, side switching, respawn, economy and Prepare action restrictions.
- **Automated coverage:** the headless multiplayer lifecycle test asserts phase timestamps, Prepare-to-Combat timing, explicit round completion followed by another Prepare-to-Combat cycle, Match-end reset and session-teardown reset.
- **CI:** [Run #231](https://github.com/TN13007/OnlineGame/actions/runs/50342343086) passed on exact PR head SHA `457b88eba21827872d576be74220eaa4a1a97bf2`, including the new Output diagnostics: repository validation, 13 validator tests, Godot import, .NET Release build, solution generation, main-scene smoke and multiplayer lifecycle integration test.
- **Manual acceptance:** owner visual/pathing review of all five areas and two-instance phase synchronization remain required.

## Completed fix — Issue #17 / PR #23

- **Branch:** `fix/17-safe-session-teardown`, stacked on the unmerged PR #15 branch. PR #15 remains unchanged.
- **Outcome:** Session teardown must finish even when a late Multiplayer callback or cleanup event subscriber throws. Connection loss enters Reconnecting synchronously; local round/room/combat callbacks are disabled before deferred peer cleanup; each cleanup step logs failures and continues.
- **Automated coverage:** the multiplayer lifecycle test injects a throwing `MatchActiveChanged` subscriber and verifies teardown continuation; it also frees Main during an active Match and verifies a replacement Main can bind UDP 7000.
- **Verification:** CI run [#50359327617](https://github.com/TN13007/OnlineGame/actions/runs/50359327617) passed on exact code/test head SHA `b1eab4a270583fc070e2c11e681d7e770e7d9c7b`. Manual two-instance reconnect acceptance has not been performed.

## Verification

The current main-branch CI evidence is recorded in the GitHub Actions history. This branch must pass the exact validation commands in `docs/VALIDATION.md` and CI on its exact latest PR head SHA before handoff.

Passed checks on main include repository validation, validator regression tests, Godot 4.7.2 import, .NET Release build, Godot solution generation, main-scene smoke and multiplayer host shutdown/port reuse integration test.

## Known limitations

- No bomb plant/defuse, scoring, round-end condition, side switching or next-round reset.
- No buy phase or match economy.
- Existing asset warning remains: `assets/audio/pistol_shot.wav` is smaller than its expected size (5146 bytes vs 7541); import logs a seek-position error. The asset was not changed in this increment.
- Radmin/firewall setup is a private friend-playtest path, not public-client security.
- The host's machine and network connection determine session availability.
- The current GitHub ruleset requires PRs but does not require status checks or approving reviews; owner-only merge remains a process rule rather than technical enforcement.

## Next handoff

1. Owner tests the five-zone map visually and verifies all corridors are traversable and cover placement is sensible.
2. Owner tests host + client phase synchronization: Prepare starts immediately, Combat begins after 20 seconds, and Match end returns to Inactive.
3. Owner joins as a Spectator during an active Match and confirms the current phase is received.
4. Keep Radmin two-machine, full room capacity and late-join/reconnect edge cases as separate multiplayer acceptance checks.
