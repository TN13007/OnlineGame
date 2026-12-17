# Project Status and Handoff

**Project:** OnlineGame — 2D tactical shooter prototype  
**Status:** Product direction Draft; host-authoritative multiplayer slice Implemented and merged  
**Last reviewed:** 2026-12-18  
**Default branch:** main  
**Active implementation branch:** None

## Implemented baseline

Verified from the current default-branch tree at `e502219ba1d0ed0766cb9889e1918eea72db8ce3`:

- Godot 4.7.2 .NET project using C# and .NET 10.
- Editor-authored top-down test arena and reusable circular Player scene.
- Local WASD movement relative to facing and horizontal mouse-driven facing.
- Local hitscan pistol, temporary 3 HP target, damage feedback and target removal.
- Host-authoritative ENet listen server for up to four peers (host + three clients).
- Server-owned Player spawning/despawning and replicated Player movement/facing.
- Client retry after failed Join or host loss, with per-attempt timeout, exponential backoff, jitter and Cancel.
- GitHub Actions validation, validator regression tests, Godot import, C# build, solution generation, main-scene smoke and multiplayer lifecycle integration test.

PR #8 was merged into `main`. Its implementation is now part of the baseline. There are no open pull requests or active feature branches.

## Product direction

OnlineGame is a four-player top-down 2D tactical shooter prototype. The current product direction is a 2v2 bomb-plant/defuse mode with a pre-round buy phase, tactical movement/aiming and obstacle-based visibility. Detailed controls, weapon balance, economy values, bomb timings, match structure and delivery target remain exploratory. The full draft GDD and open decisions are maintained in `docs/PROJECT-VISION.md`; the capability inventory and feature lifecycle are maintained in `docs/FEATURE-CATALOG.md`.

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

## Scope boundaries

Included:
- Host / Join / Disconnect flow and connection status.
- Server-owned Player spawn/despawn.
- Per-peer local camera and input ownership.
- Server-authoritative movement and facing replication.
- Client reconnect after failed Join or host loss.

Not included:
- Network-authoritative firing, damage, health or elimination.
- Client prediction or custom interpolation.
- Team assignment, buy phase, bomb objective, round flow or economy.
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

- No network combat authority or replicated health/damage.
- No client prediction or custom interpolation; movement responsiveness must be judged in manual tests.
- Radmin/firewall setup is a private friend-playtest path, not public-client security.
- The current prototype has no matchmaking, lobby browser or dedicated server.
- The host's machine and network connection determine session availability.
- The current GitHub ruleset requires PRs but does not require status checks or approving reviews; owner-only merge remains a process rule rather than technical enforcement.

## Next handoff

1. Start the next approved gameplay feature from the current `main` baseline.
2. Keep Radmin two-machine testing, four-player capacity/fifth-peer rejection and post-reconnect movement/duplicate checks as deferred multiplayer acceptance work.
3. Revisit networking only when one of those checks is needed or a new defect is observed.
4. Investigate the existing WAV integrity warning separately; do not replace the asset without inspecting its source.
