# Project Status and Handoff

**Project:** OnlineGame — 2D tactical shooter prototype  
**Status:** Host-authoritative multiplayer, server-authoritative combat, RoomLobby ownership refactor, RoundController phase/timer split and Player reconnect reservation are Implemented; eliminated-Player spectating is implemented in PR #30; the elimination-based Match/Round vertical slice is in progress under Draft PR #33  
**Last reviewed:** 2026-12-19  
**Default branch:** main  
**Active feature implementation:** elimination-based Match/Round vertical slice under [Draft PR #33](https://github.com/TN13007/OnlineGame/pull/33)

## Implemented baseline

Verified from the current default-branch tree at `eb070769e27c8c07f90749f30a7a9d7cca5b5466`:

- Godot 4.7.2 .NET project using C# and .NET 10.
- Editor-authored top-down test arena and reusable circular Player scene.
- Local WASD movement relative to facing and horizontal mouse-driven facing.
- Server-authoritative hitscan pistol, cooldown, damage, replicated health and Player elimination.
- Host-authoritative ENet listen server for up to 18 room participants (12 Players and 6 Spectators).
- Server-owned Player spawning/despawning and replicated Player movement/facing.
- Configurable room settings, Team A/B lineup slots, separate lineup/config locks, host-controlled Match start/end and Spectator follow/cycle.
- Client retry after failed Join or host loss, with per-attempt timeout, exponential backoff, jitter and Cancel.
- GitHub Actions validation, validator regression tests, Godot import, C# build, solution generation, main-scene smoke, single-process multiplayer lifecycle integration and separate-process host/client integration tests.

PR #8, #9, #11, #13, #15, #23, #25, #26, #27, #30 and #32 are merged into `main`. Issues #7, #10, #12, #14, #17, #18 and #24 are closed as implemented. Issue #16 remains the parent tracker for unfinished round/bomb work in #19–#22.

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

## Player reconnect reservation — Issue #18 / PR #27 (Implemented)

- **Merge:** PR #27 merged into `main` at `9d832cd9f42cdeca854c6288f1f80d8efae27236`; implementation head was `ef19cc1a2ffa7201a86b5a934b1253e2bba9dbc2`.
- **Behavior:** a Player disconnecting during Match retains their Team/Slot for exactly 30 seconds. The server issues a cryptographically random, session-scoped bearer token; it is sent only to its owner and is excluded from room snapshots.
- **Reconnect:** a valid token rebinds the same participant to the new PeerId and preserves Team, Slot and eliminated state. A living Player resumes the existing character; no duplicate is spawned. A connected flag prevents simultaneous duplicate claims. A pending claim handles Join arriving before the old PeerDisconnected callback.
- **Control and expiry:** Main disables control on disconnect while leaving the character stationary and vulnerable. Movement/combat input is rejected, but incoming damage remains enabled. At expiry, the reservation/token is removed and the old PeerId is detached from any surviving character. A later Match join falls back to Spectator if capacity allows, otherwise it is rejected.
- **Elimination and cleanup:** authoritative Player elimination is recorded in RoomMembership. Match end clears disconnected reservations; session teardown and host/Lobby reset clear session tokens.
- **Automated verification:** deterministic tests cover 5s/29s resume, Team/Slot and eliminated-state preservation, duplicate claim rejection, exact 30s expiry, no deadline extension, same-PeerId reuse, token exclusion from snapshots and Match-end cleanup. CI passed on exact PR head `ef19cc1a2ffa7201a86b5a934b1253e2bba9dbc2`: [push run](https://github.com/TN13007/OnlineGame/actions/runs/50383653048) and [PR run](https://github.com/TN13007/OnlineGame/actions/runs/50383657537).
- **Owner manual retest:** in two separate game instances, used the in-game Disconnect during Match, moved around, then reconnected. The same character resumed at its exact previous position. While disconnected it remained stationary and vulnerable; after being killed while disconnected, reconnect preserved the eliminated/dead state. This confirms the primary reconnect path.
- **Remaining manual edge checks:** exact 5s/29s reconnect windows, reconnect after reservation expiry with and without Spectator capacity, pending-claim race, repeated reconnect cycles and duplicate/stale ownership checks have not all been manually exercised. Do not mark NET-05 fully Verified yet.
- **Security boundary:** the token is an unguessable session bearer credential, not account identity. ENet transport is not encrypted; this remains a private friend-playtest prototype, not public-client authentication.

## Match/Round vertical slice — Draft PR #33

- **Branch:** `feat/16-match-round-vertical-slice`, based on main `eb070769e27c8c07f90749f30a7a9d7cca5b5466`.
- **Architecture:** Main composes RoomLobby, MatchController and RoundController. MatchController coordinates MatchScore, SideRotation and MatchResult. RoundController coordinates the existing RoundPhase/RoundTimer and the focused RoundOutcome, RoundReset and ArenaState systems. RoomLobby remains independent of Player nodes.
- **Playable loop:** Prepare (20s) → Combat (configured round timer) → Result (2s) → next Prepare. Combat resolves on team elimination or timer expiry. A draw gives no point but counts as a played round. First team to 7 points wins; physical spawn sides rotate after every 3 played rounds.
- **Reset:** connected Players are restored at their Team/Slot spawn markers with health and movement state reset. Team identity and current loadout are retained. Disconnected reservations and their existing characters keep their state and position; eliminated disconnected Players are not respawned until they reconnect and a later Prepare occurs.
- **Arena:** two waiting-room barriers close during Prepare/Result and open during Combat.
- **Deferred:** bomb plant/defuse, shop/economy, skill purchases and a full match/result UI. Timeout with both teams alive currently resolves as a draw in this prototype slice; the full bomb-mode Defender timeout rule still needs an explicit Attack/Defend side mapping.
- **Verification:** Initial PR head `f7aeba951b317098ee904ecb4227c737551a34d2` passed CI run #462. The disconnected-state correction on `42b8c7e9894365cb332ecdbd0a25a5eba9e4293f` passed push run #463 and PR run #464. The documentation follow-up is on `f488699021cf61c11e6d833d1511fde26e343543`; its exact-head CI is checked before handoff.
- **Manual acceptance outstanding:** two-instance full round cycle, elimination and respawn, side rotation after round 3, first-to-7 Match end, barrier collision/visibility and reconnect across Prepare.

## Verification

Main branch CI passed for PR #27's exact implementation head `ef19cc1a2ffa7201a86b5a934b1253e2bba9dbc2` (push and PR workflows). The merge commit is `9d832cd9f42cdeca854c6288f1f80d8efae27236`. CI evidence is not a substitute for the outstanding manual edge checks listed above.

Passed checks on main include repository validation, validator regression tests, Godot 4.7.2 import, .NET Release build, Godot solution generation, main-scene smoke and multiplayer host shutdown/port reuse integration test.

## Known limitations

- No bomb plant/defuse, round result/summary, active-round timeout, scoring, side switching or next-round reset.
- No buy phase or match economy.
- Existing asset warning remains: `assets/audio/pistol_shot.wav` is smaller than its expected size (5146 bytes vs 7541); import logs a seek-position error. The asset was not changed in this increment.
- Radmin/firewall setup is a private friend-playtest path, not public-client security.
- The host's machine and network connection determine session availability.
- The current GitHub ruleset requires PRs but does not require status checks or approving reviews; owner-only merge remains a process rule rather than technical enforcement.

## Next handoff

1. Review and manually accept the elimination-based Match/Round vertical slice in Draft PR #33.
2. After that foundation is accepted, implement the Bomb Objective as a separate increment using the existing RoundOutcome contract.
3. Resolve the Attack/Defend side mapping and timeout rule before integrating bomb-mode round outcomes.
4. Keep reconnect edge cases, Radmin, late-join and full-capacity acceptance outstanding until manually exercised.
