# Project Status and Handoff

**Project:** OnlineGame — 2D tactical shooter prototype  
**Status:** Product direction Draft; host-authoritative multiplayer slice Implemented; server-authoritative combat and room lobby In Progress  
**Last reviewed:** 2026-12-18  
**Default branch:** main  
**Active implementation branch:** `feat/12-configurable-room-lobby` (Issue #12; PR #13 open; based on PR #11)

## Implemented baseline

Verified from the current default-branch tree at `5715e0ffcae9810a02eb2c2577fdd3a0091006d7`:

- Godot 4.7.2 .NET project using C# and .NET 10.
- Editor-authored top-down test arena and reusable circular Player scene.
- Local WASD movement relative to facing and horizontal mouse-driven facing.
- Local hitscan pistol, temporary 3 HP target, damage feedback and target removal.
- Host-authoritative ENet listen server for up to four peers (host + three clients).
- Server-owned Player spawning/despawning and replicated Player movement/facing.
- Client retry after failed Join or host loss, with per-attempt timeout, exponential backoff, jitter and Cancel.
- GitHub Actions validation, validator regression tests, Godot import, C# build, solution generation, main-scene smoke and multiplayer lifecycle integration test.

PR #8 and cleanup PR #9 are merged into `main`. The current baseline includes the reorganized `scripts/combat/` and `scripts/player/` folders. Issue #10 is being implemented on a focused branch; it is not part of `main`.

## Product direction

OnlineGame is a top-down 2D tactical shooter prototype. Room capacity is up to 12 Player slots and 6 Spectator slots across two teams. The first intended bomb mode remains 2v2; the 6v6 room capacity is a ceiling, not a claim that the current mode supports 6v6. Detailed controls, weapon balance, economy values, bomb timings, match structure and delivery target remain exploratory. The full draft GDD and open decisions are maintained in `docs/PROJECT-VISION.md`; the capability inventory and feature lifecycle are maintained in `docs/FEATURE-CATALOG.md`.

## Multiplayer implementation

- **Issue:** https://github.com/TN13007/OnlineGame/issues/7
- **Merged PR:** https://github.com/TN13007/OnlineGame/pull/8
- **Merge commit:** `e502219ba1d0ed0766cb9889e1918eea72db8ce3`
- **Authority:** host-authoritative listen server; host is also a player.
- **Capacity:** configured for one host plus at most three remote clients.
- **Transport:** Godot `ENetMultiplayerPeer` over UDP, direct IP and port 7000; Radmin VPN is the intended friend-playtest network.
- **Replication:** Godot `MultiplayerSpawner` and `MultiplayerSynchronizer`.
- **Input:** clients send movement direction and facing intent; server performs basic finite-value and movement-magnitude validation before simulating movement. This is prototype input validation, not public-client security hardening.
- **Reconnect:** clients automatically retry failed joins and lost host connections without an attempt limit. Each attempt times out after 10 seconds; retry backoff grows from about 1 second to a 15-second cap with ±20% jitter. Players can Cancel during connection attempts or backoff.
- **Feature status:** NET-01 and NET-02 are Implemented, not fully Verified. Radmin two-machine testing and four-player capacity/fifth-peer rejection remain deferred.

## Combat implementation in progress — Issue #10

- **Branch:** `feat/10-server-authoritative-combat`.
- **Architecture:** server-authoritative simulation, client-side presentation prediction, reliable shot request/result events.
- **Responsibilities:** `Pistol` resolves cooldown/spread/raycast; `PistolPresentation` owns effects/audio; `CombatNetwork` owns RPC routing; `PlayerHealth` owns HP and is replicated by `MultiplayerSynchronizer`.
- **Security boundary:** client sends only shot ID and aim angle. Server derives origin, target, hit and damage.
- **Automated coverage added:** local authoritative wall raycast, weapon cooldown, server-owned HP mutation and MultiplayerSpawner elimination in the existing headless lifecycle test.
- **CI evidence:** PR CI #203 passed on implementation SHA `16029f77c10c49182df58d46dfde823267a2fd66`: repository validation, 13 validator tests, Godot import, .NET Release build, solution generation, main-scene smoke and multiplayer lifecycle integration test.
- **Manual acceptance still pending:** separate-peer shot replication, hit/HP consistency, forged/replayed requests, late-join HP snapshot and visual de-duplication. CI does not replace these tests.

## Room lobby implementation in progress — Issue #12

- **Branch / PR:** `feat/12-configurable-room-lobby`, PR #13. It is based on PR #11 head `d71cc5bcab062acfc2e7feb11b6da9ff02c05e44`; merge PR #11 first, then retarget PR #13 to `main`.
- **Room capacity:** 17 remote ENet clients plus the host; up to 12 Player slots and 6 Spectator slots.
- **Authority:** RoomLobby owns participant roles, Team A/B slot assignments, room configuration, separate locks and Lobby/Match phase. The server validates requests and broadcasts snapshots.
- **Lifecycle:** No Player character exists during Lobby. The server spawns Player scenes when the host starts a valid locked lineup and despawns them when the host ends the match. Spectators never receive a Player scene.
- **Configuration:** Test Arena and the draft Bomb objective are the only available entries. Round time, round count, slots/team and Spectator slots are configurable. Bomb/round gameplay is not implemented here.
- **Spectators:** May join during Match and follow/cycle active Player cameras. Player late-join is rejected. Reconnect does not restore a previous role/slot.
- **Verification:** CI run #211 passed on exact head SHA `f8120a53e9a98799db16ffd6e676ca693cc6ddb5`. Separate-peer/Radmin and visual acceptance remain outstanding. The verified `main` baseline remains four peers until these changes are merged.

## Scope boundaries

Included:
- Host / Join / Disconnect flow and connection status.
- Server-owned Player spawn/despawn.
- Per-peer local camera and input ownership.
- Server-authoritative movement and facing replication.
- Client reconnect after failed Join or host loss.

Not included:
- On `main`, network-authoritative firing, damage, health or elimination remain unmerged; Issue #10 is implementing them on the active branch.
- Client prediction or custom interpolation.
- Buy phase, bomb objective, round flow or economy.
- Matchmaking, authentication, dedicated server or public Internet hosting.

Network firing is disabled in this slice because the current pistol applies damage locally and is not server-authoritative.

## Verification

The latest main-branch CI run is [Push CI #50155064697](https://github.com/TN13007/OnlineGame/actions/runs/50155064697), passed on exact merge commit `e502219ba1d0ed0766cb9889e1918eea72db8ce3`.

Passed steps:
- Repository validator.
- Validator regression suite — 13 tests.
- Godot 4.7.2 resource import.
- .NET Release build.
- Godot solution generation.
- Main-scene headless smoke test.
- Multiplayer host shutdown and port reuse integration test.

### Manual multiplayer evidence

The owner reported the following results during two-instance testing:

| Scenario | Result |
|---|---|
| Host plus one client connects | Passed |
| Each joining client creates exactly one Player with a distinct color | Passed |
| Client disconnect and rejoin repeatedly | Passed |
| Host closes while a client is connected | Client pauses briefly, leaves the old room and starts retrying |
| Host restarts at the same address | Client reconnects successfully; owner reports no error |
| Join while no host is listening | 10-second timeout and retry loop observed |
| Radmin VPN test across separate machines | Not run |
| Four-player capacity and fifth-peer rejection | Not run |
| Movement/facing replication after reconnect and duplicate-Player check | Not explicitly confirmed in the latest retest |

The latest reconnect retest confirms that the client can recover after the host is restarted. It does not establish that the brief pause is eliminated or complete every networking acceptance criterion. Keep the remaining manual checks deferred rather than claiming full multiplayer acceptance.

### Known asset warning

An earlier Godot import reported that `assets/audio/pistol_shot.wav` was smaller than its expected size (5146 bytes vs 7541) and emitted a seek-position error. The import command still exited successfully. Audio integrity remains unverified; do not silently replace the asset.

## Known limitations

- Network combat is not yet merged to `main`; Issue #10 implementation and CI are in progress.
- No client prediction or custom interpolation; movement responsiveness must be judged in manual tests.
- Radmin/firewall setup is a private friend-playtest path, not public-client security.
- The current prototype has no matchmaking, lobby browser or dedicated server.
- The host's machine and network connection determine session availability.
- The current GitHub ruleset requires PRs but does not require status checks or approving reviews; owner-only merge remains a process rule rather than technical enforcement.

## Next handoff

1. Owner completes manual acceptance on PR #13; merge PR #11 first and retarget PR #13 to `main` before merging.
2. Owner playtest Player/Spectator join, team slot drag/drop, host permissions, locks, configuration validation, match start/end and spectator camera.
3. Test 12 Players + 6 Spectators and rejection of the 19th connection; test Player late-join rejection and Spectator late-join acceptance.
4. Keep Radmin two-machine testing, reconnect role/slot restoration and the existing WAV integrity warning as separate follow-ups.
