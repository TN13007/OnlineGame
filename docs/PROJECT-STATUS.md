# Project Status and Handoff

**Project:** OnlineGame — 2D tactical shooter prototype  
**Status:** Product direction Draft; host-authoritative multiplayer slice in progress on Issue #7  
**Last reviewed:** 2026-12-18  
**Default branch:** main  
**Active branch:** feat/7-host-authoritative-multiplayer

## Implemented baseline

Verified from the current default-branch tree at `e2c320cb3b18978477ec993cd9f0541aaa283425`:
- Godot 4.7.2 .NET project using C# and .NET 10.
- Editor-authored top-down test arena and reusable circular Player scene.
- Local WASD movement relative to facing and horizontal mouse-driven facing.
- Local hitscan pistol, temporary 3 HP target, damage feedback and target removal.
- GitHub Actions validation, Godot import, C# build, solution build and headless smoke workflow.

PR #6 was merged into `main`. Its code is part of the baseline; its local gameplay behavior should not be described as unmerged work. The active multiplayer branch is still unmerged and has not completed manual multiplayer playtesting.

## Product direction

OnlineGame is a four-player top-down 2D tactical shooter prototype. The current product direction is a 2v2 bomb-plant/defuse mode with a pre-round buy phase, tactical movement/aiming and obstacle-based visibility. Detailed controls, weapon balance, economy values, bomb timings, match structure and delivery target remain exploratory. The full draft GDD and open decisions are maintained only in docs/PROJECT-VISION.md; the capability inventory and feature lifecycle are maintained only in docs/FEATURE-CATALOG.md.

## Active work — Issue #7

- **Issue:** https://github.com/TN13007/OnlineGame/issues/7
- **Branch:** `feat/7-host-authoritative-multiplayer`
- **Decision:** host-authoritative listen server; host is also a player.
- **Capacity:** one host plus at most three remote clients.
- **Transport:** Godot `ENetMultiplayerPeer` over UDP, direct IP and port 7000; Radmin VPN is the intended friend-playtest network.
- **Replication:** Godot `MultiplayerSpawner` and `MultiplayerSynchronizer`.
- **Input:** clients send movement direction and facing intent; server performs basic finite-value and movement-magnitude validation before simulating movement. This is prototype input validation, not public-client security hardening.
- **NET-01 / NET-02:** In Progress on this unmerged branch. NET-03/NET-04 movement and facing are included in the same Issue implementation slice.
- **Reconnect policy:** Clients automatically retry failed joins and lost host connections without an attempt limit. Each attempt times out after 10 seconds; retry backoff grows from about 1 second to a 15-second cap with ±20% jitter. Players can Cancel during connection attempts or backoff. This implementation is awaiting manual multiplayer verification.

The active branch is not merged. Do not treat its code as part of the default-branch baseline.

## Scope boundaries

Included:
- Host / Join / Disconnect flow and connection status.
- Server-owned Player spawn/despawn.
- Per-peer local camera and input ownership.
- Server-authoritative movement and facing replication.

Not included:
- Network-authoritative firing, damage, health or elimination.
- Client prediction or custom interpolation.
- Team assignment, buy phase, bomb objective, round flow or economy.
- Matchmaking, authentication, dedicated server or public Internet hosting.

Network firing is disabled in this slice because the current pistol applies damage locally and is not server-authoritative.

## Verification baseline

Recorded automated evidence: code commit `f290810ca1c4509d4149b72f709ac267dbfc4bd0` passed push CI run #42 (https://github.com/TN13007/OnlineGame/actions/runs/50134629095); the workflow/playtest documentation update at `90cbc1f7339c30e3a62733f10d9f28e6a6061d30` passed push CI run #44 (https://github.com/TN13007/OnlineGame/actions/runs/50135732502). Always check CI again on the exact current PR head.

| Check | Result on run #42 |
|---|---|
| Repository validator | Passed |
| Validator regression suite | Passed — 13 tests |
| Godot resource import | Passed, with the WAV warning below |
| .NET Release build | Passed — 0 warnings, 0 errors |
| Godot solution generation | Passed |
| Main-scene headless smoke | Passed |

Godot import reported that `assets/audio/pistol_shot.wav` was smaller than its expected size (5146 bytes vs 7541) and emitted a seek-position error. The import command still exited successfully; audio integrity remains unverified.

### Manual multiplayer feedback — 2026-12-18

User-tested on branch commit `72cbaac709186e51dd3eac4c3bc17fcef3669642`; detailed observations and next investigation are recorded in [SESSION-LOG.md](SESSION-LOG.md).

| Scenario | Result |
|---|---|
| Host plus one client connects | Passed |
| Each joining client creates exactly one Player with a distinct color | Passed |
| Client disconnect and rejoin repeatedly | Passed |
| Host closes room while client is connected | Latest retest: client pauses briefly, leaves the old room and begins automatic reconnect; client responsiveness during the pause and successful recovery remain to be verified |
| Join while no host is listening | Retry confirmed — client reports a 10-second timeout and continues retrying (screenshot shows attempt 3); Cancel and successful reconnection remain unverified |
| Host disconnects then tries to host again in the same instance | Previously failed with `Could not host: CantCreate`; paired teardown and repeated same-process regression coverage are now in PR #8. Owner retest pending |
| Radmin VPN test across machines | Not run |
| Four-player capacity and fifth-peer rejection | Not run |

The latest manual screenshot confirms the no-host timeout/retry path. It also reveals that the host cannot recreate its ENet server after Disconnect. The PR branch now uses paired `CreateSession` / `DestroySession` ownership paths, unregisters Player events before queued deletion, and releases the C# Host wrapper before `ENetMultiplayerPeer.Close()`. The lifecycle regression test now covers active Join cancellation, three Host/Disconnect cycles, repeated Disconnect, MultiplayerAPI ENet detachment and Player cleanup. Push CI #134 and PR CI #135 passed on `f4bde3802a7cde8dcffafda1612a5d138ce219d8`. The owner still needs to retest two-instance reconnect. Manual network acceptance remains incomplete.

## Known limitations

- No network combat authority or replicated health/damage.
- No client prediction or custom interpolation; movement responsiveness must be judged in manual tests.
- Radmin/firewall setup is a private friend-playtest path, not public-client security.
- The current prototype has no matchmaking, lobby browser or dedicated server.
- The host's machine and network connection determine session availability.
- The current GitHub ruleset requires PRs but does not require status checks or approving reviews; owner-only merge remains a process rule rather than technical enforcement.

## Next handoff

1. Read the reconnect checklist in docs/NETWORKING.md and open findings in docs/SESSION-LOG.md.
2. Verify host shutdown, host restart, no-host retry, Cancel during connection and Cancel during backoff on the latest PR build.
3. If the client freezes again, capture the diagnostic Output markers and exact elapsed time before changing teardown code.
4. Test a separate machine over Radmin VPN, then four-player capacity and fifth-peer rejection.
5. Record exact build/commit, machines, steps, observed results and evidence.
6. Record the outstanding WAV integrity result; do not silently replace the asset.
7. Change NET-01/NET-02 to Verified only after their acceptance criteria have actually been exercised.
