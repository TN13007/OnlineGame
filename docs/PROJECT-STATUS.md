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
| Host closes room while client is connected | Failed — client window remains open but becomes unresponsive; no Godot Output/Debugger error was reported |
| Join while no host is listening | Inconclusive — no Player appears and the client cannot move; Disconnect remains available. Wait duration and connection-failure callback were not recorded |
| Radmin VPN test across machines | Not run |
| Four-player capacity and fifth-peer rejection | Not run |

The client freeze and no-host connection feedback are open findings, not diagnosed causes. Do not change teardown order based only on a hypothesis. Manual network acceptance remains incomplete.

## Known limitations

- No network combat authority or replicated health/damage.
- No client prediction or custom interpolation; movement responsiveness must be judged in manual tests.
- Radmin/firewall setup is a private friend-playtest path, not public-client security.
- The current prototype has no matchmaking, lobby browser or dedicated server.
- The host's machine and network connection determine session availability.
- The current GitHub ruleset requires PRs but does not require status checks or approving reviews; owner-only merge remains a process rule rather than technical enforcement.

## Next handoff

1. Read the open findings in docs/SESSION-LOG.md before further debugging.
2. Inventory multiplayer system ownership/dependencies and document session, peer, player-spawn and player lifecycles using docs/SYSTEM-LIFECYCLE.md.
3. Trace host-disconnect and failed-join callbacks against the documented lifecycle and actual Godot behavior; collect logs/timing before editing.
4. After the cause is established, preview the smallest code change and focused lifecycle regression tests.
5. Test a separate machine over Radmin VPN, then capacity limits.
6. Record exact build/commit, machines, steps, observed results and evidence.
7. Record the outstanding WAV integrity result; do not silently replace the asset.
8. Change NET-01/NET-02 to Verified only after their acceptance criteria have actually been exercised.
