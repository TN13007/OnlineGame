# Project Status and Handoff

**Project:** OnlineGame — 2D tactical shooter prototype  
**Status:** Host-authoritative multiplayer, server-authoritative combat, RoomLobby ownership refactor and RoundController phase/timer split are Implemented; Player reconnect reservation is In Progress  
**Last reviewed:** 2026-12-19  
**Default branch:** main  
**Active implementation branch:** `feat/18-player-reconnect-reservation` (Issue #18; [PR #27](https://github.com/TN13007/OnlineGame/pull/27) open)

## Implemented baseline

Verified from the current default-branch tree at `6c0ed245bd33c70a62db9a412015bf766fea23ad`:

- Godot 4.7.2 .NET project using C# and .NET 10.
- Editor-authored top-down test arena and reusable circular Player scene.
- Local WASD movement relative to facing and horizontal mouse-driven facing.
- Server-authoritative hitscan pistol, cooldown, damage, replicated health and Player elimination.
- Host-authoritative ENet listen server for up to 18 room participants (12 Players and 6 Spectators).
- Server-owned Player spawning/despawning and replicated Player movement/facing.
- Configurable room settings, Team A/B lineup slots, separate lineup/config locks, host-controlled Match start/end and Spectator follow/cycle.
- Client retry after failed Join or host loss, with per-attempt timeout, exponential backoff, jitter and Cancel.
- GitHub Actions validation, validator regression tests, Godot import, C# build, solution generation, main-scene smoke and multiplayer lifecycle integration test.

PR #8, #9, #11, #13, #15, #23, #25 and #26 are merged into `main`. Issue #16 tracks the remaining round/reconnect lifecycle work; Issue #18 implements the next Player reconnect increment.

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
- **Ownership refactor:** [Issue #24](https://github.com/TN13007/OnlineGame/issues/24) / [PR #25](https://github.com/TN13007/OnlineGame/pull/25), merged into `main` at `5cfff355`.
- **RoomLobby:** coordinates `RoomMembership`, `RoomConfiguration`, `RoomLifecycle` and `RoomReplication`. It owns Lobby presentation and remains the RPC endpoint to preserve the existing RPC node path.
- **Child responsibilities:** RoomMembership owns participants, roles, Team/Slot and lineup rules; RoomConfiguration owns settings, validation and config lock; RoomLifecycle owns Lobby/Match state and pending transitions; RoomReplication owns snapshot/configuration serialization and validation.
- **Main:** coordinates Match start/end with Player Lifecycle, RoundController and CombatNetwork. It owns Player spawning/despawning and Spectator camera targeting. RoomLobby has no PlayerController references, Player resolver, or Player lifecycle callbacks.
- **Match start:** RoomLobby validates the host request and lineup, emits a participant snapshot to Main, then commits Match state only after Main reports whether all Players spawned successfully. Main rolls back already spawned Players if a later spawn fails.
- **Match end:** RoomLobby requests completion; Main despawns registered Players and reports completion before RoomLobby returns to Lobby.
- **Networking contract:** room RPC endpoints remain on the RoomLobby node. Existing snapshot fields are preserved; `isConnected` and `isEliminated` are added to participant snapshots. Resume tokens are sent only to the owning peer through an authority RPC and never appear in snapshots.
- **Manual acceptance:** separate-peer role requests, 12 Player + 6 Spectator capacity, late-join Spectator behavior, drag/drop, spectator camera and Radmin remain pending.

## Completed increment — Issue #14 / PR #15

- **Branch:** `feat/14-five-zone-round-prepare` (merged into `main` through PR #15).
- **Map:** two waiting rooms at opposite ends, Mid between them, A/B sites near Team B's waiting room, and corridors connecting the five areas. Team spawn markers are moved into their waiting rooms.
- **Round state:** `GameState` stores the current phase and the local monotonic timestamp of its latest transition. Systems read `CurrentPhase` and `PhaseElapsedSeconds`. `RoundController` owns authority/RPC coordination and composes `RoundPhase` and `RoundTimer`; `RoundPhase` applies shared phase changes and `RoundTimer` owns the Prepare countdown. PR #26 is merged at `6c0ed245`. Its Pull Request workflow #330 and rerun of the transient checkout failure in #329 both passed; main push run [#331](https://github.com/TN13007/OnlineGame/actions/runs/50377731904) passed on the merge commit. Host phase changes replicate reliably; each peer records its own local observation time when applying a phase.
- **Lifecycle:** Match start begins Prepare; timer expiry begins Combat; `CompleteRound()` remains an explicit hook to begin the next Prepare. No gameplay condition calls it yet.
- **Current gaps:** no round result/win condition, round summary, active-round timeout, scoring, side switching, respawn/reset or bomb objective. These require the outcome-producing gameplay systems and are tracked under Issue #16.
- **Automated coverage:** the headless multiplayer lifecycle test asserts phase timestamps, Prepare-to-Combat timing, explicit round completion followed by another Prepare-to-Combat cycle, Match-end reset and session-teardown reset.
- **CI:** Main push run [#322](https://github.com/TN13007/OnlineGame/actions/runs/50374322813) passed on exact SHA `5cfff355111b335451d9bdd53de21750bdd876e2`: repository validation, validator tests, Godot import, .NET Release build, solution generation, main-scene smoke and multiplayer lifecycle integration test.
- **Manual acceptance:** owner visual/pathing review of all five areas and two-instance phase synchronization remain required.

## Completed fix — Issue #17 / PR #23

- **Branch:** `fix/17-safe-session-teardown`, stacked on the unmerged PR #15 branch. PR #15 remains unchanged.
- **Outcome:** Session teardown must finish even when a late Multiplayer callback or cleanup event subscriber throws. Connection loss enters Reconnecting synchronously; local round/room/combat callbacks are disabled before deferred peer cleanup; each cleanup step logs failures and continues.
- **Automated coverage:** the multiplayer lifecycle test injects a throwing `MatchActiveChanged` subscriber and verifies teardown continuation; it also frees Main during an active Match and verifies a replacement Main can bind UDP 7000.
- **Verification:** CI run [#50359327617](https://github.com/TN13007/OnlineGame/actions/runs/50359327617) passed on exact code/test head SHA `b1eab4a270583fc070e2c11e681d7e770e7d9c7b`. Manual two-instance reconnect acceptance has not been performed.

## Player reconnect reservation — Issue #18 (In Progress)

- **Branch / PR:** `feat/18-player-reconnect-reservation` / [PR #27](https://github.com/TN13007/OnlineGame/pull/27); based on main commit `6c0ed245`.
- **Behavior:** a Player disconnecting during Match retains their Team/Slot for exactly 30 seconds. The server issues a cryptographically random, session-scoped bearer token when a Player joins; the client sends it with its next Join request. The token is not included in room snapshots.
- **Reconnect:** a valid token rebinds the same participant to the new PeerId and preserves Team, Slot and eliminated state. The existing living Player node is rebound rather than respawned. A connected flag prevents a second connection from claiming the same reservation while it is already active. If Join arrives before the old PeerDisconnected callback, one pending claim waits up to 30 seconds and resumes automatically when the old peer is released.
- **Control and expiry:** Main sets the replicated PlayerController.IsControllable flag false immediately on disconnect. Movement and combat RPCs reject input from that character, but damage remains enabled. At or after the 30-second deadline, the reservation and token are removed. Main detaches the old PeerId from any surviving character but leaves that character in the world, stationary and still vulnerable. A later Match join is admitted as Spectator if capacity allows, otherwise rejected.
- **Elimination:** PlayerController reports authoritative elimination; Main records it in RoomMembership so a reconnect does not turn an eliminated Player back into a living character.
- **Cleanup:** Match end clears disconnected reservations; session teardown and host/Lobby reset clear all session tokens.
- **Automated coverage:** deterministic tests cover reconnect at 5 and 29 seconds, Team/Slot and elimination preservation, duplicate claim rejection, exact 30-second expiry, fixed deadline across repeated disconnect notifications, same-PeerId reuse, token exclusion from snapshots and Match-end reservation cleanup. Push run [#391](https://github.com/TN13007/OnlineGame/actions/runs/50381702794) and PR run [#392](https://github.com/TN13007/OnlineGame/actions/runs/50381712949) both passed on exact head SHA `60c9f5244507ebffb40133cc097c1765fcf88162`.
- **Manual acceptance still required:** two-instance host/client disconnect/reconnect at 5 and 29 seconds; kill a disconnected Player before reconnect; verify old character remains stationary/vulnerable; reconnect after expiry and test Spectator capacity; repeat reconnect cycles and verify no duplicate Player nodes or stale input ownership.
- **Security boundary:** the token is an unguessable session bearer credential, not account identity. ENet transport is not encrypted; this remains a private friend-playtest prototype, not public-client authentication.

## Verification

The current main-branch CI evidence is recorded in the GitHub Actions history. This branch must pass the exact validation commands in `docs/VALIDATION.md` and CI on its exact latest PR head SHA before handoff.

Passed checks on main include repository validation, validator regression tests, Godot 4.7.2 import, .NET Release build, Godot solution generation, main-scene smoke and multiplayer host shutdown/port reuse integration test.

## Known limitations

- No bomb plant/defuse, round result/summary, active-round timeout, scoring, side switching or next-round reset.
- No buy phase or match economy.
- Existing asset warning remains: `assets/audio/pistol_shot.wav` is smaller than its expected size (5146 bytes vs 7541); import logs a seek-position error. The asset was not changed in this increment.
- Radmin/firewall setup is a private friend-playtest path, not public-client security.
- The host's machine and network connection determine session availability.
- The current GitHub ruleset requires PRs but does not require status checks or approving reviews; owner-only merge remains a process rule rather than technical enforcement.

## Next handoff

1. Owner reviews [PR #27](https://github.com/TN13007/OnlineGame/pull/27) for Issue #18 and performs separate-instance reconnect acceptance.
2. Implement eliminated-Player spectating and next-round reset under Issues #19–#20.
3. Add Bomb Objective and one-time round result resolution under Issues #21–#22; Match scoring and side rotation remain outside RoundController.
4. Keep Radmin, late-join and reconnect edge cases outstanding until manually exercised.
