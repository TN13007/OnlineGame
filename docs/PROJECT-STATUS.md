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

PR #6 was merged into `main`. Its code is part of the baseline; its local gameplay behavior should not be described as unmerged work. The active multiplayer branch has passed the automated CI checks recorded below, but has not yet completed manual multiplayer playtesting.

## Product direction

OnlineGame is a four-player top-down 2D tactical shooter prototype. The current product direction is a 2v2 bomb-plant/defuse mode with a pre-round buy phase, tactical movement/aiming and obstacle-based visibility. Detailed controls, weapon balance, economy values, bomb timings, match structure and delivery target remain exploratory. The full draft GDD and open decisions are maintained only in docs/PROJECT-VISION.md; the capability inventory and feature lifecycle are maintained only in docs/FEATURE-CATALOG.md.

## Active work — Issue #7

- **Issue:** https://github.com/TN13007/OnlineGame/issues/7
- **Branch:** `feat/7-host-authoritative-multiplayer`
- **Decision:** host-authoritative listen server; host is also a player.
- **Capacity:** one host plus at most three remote clients.
- **Transport:** Godot `ENetMultiplayerPeer` over UDP, direct IP and port 7000; Radmin VPN is the intended friend-playtest network.
- **Replication:** Godot `MultiplayerSpawner` and `MultiplayerSynchronizer`.
- **Input:** clients send movement direction and facing intent; server validates and simulates movement.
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

| Check | Command / evidence | Result |
|---|---|---|
| Repository validation | `py -3 tools/validate_project.py` | Passed — CI runs #36 and #37 (push), commit `3c395f5ec0dbc37090948879eb35526c0716d9a1` |
| Validator regression tests | `py -3 -m unittest discover -s tests -v` | Passed — 13 tests, CI runs #36 and #37 on the same commit |
| Godot import | `godot --headless --editor --path . --quit` | Passed — CI runs #36 and #37; non-fatal WAV import warning recorded below |
| C# build | `dotnet build Game.csproj --configuration Release` | Passed — CI runs #36 and #37 |
| Godot solution build | `godot --headless --build-solutions --path . --quit` | Passed — CI runs #36 and #37 |
| Main scene smoke | `godot --headless --path . --quit-after 3` | Passed — CI runs #36 and #37 |
| Two-instance manual test | Host + client on one machine | Not run |
| Radmin VPN manual test | Two or more machines, UDP 7000 | Not run |

CI runs #36 and #37 passed on commit `3c395f5ec0dbc37090948879eb35526c0716d9a1`: https://github.com/TN13007/OnlineGame/actions/runs/50130457698 and https://github.com/TN13007/OnlineGame/actions/runs/50130469561. During Godot import, the log reported that `pistol_shot.wav` was smaller than its expected size and emitted a seek error; the import command still exited successfully. Audio integrity has not been verified and should be checked separately. Headless checks do not establish network acceptance. Manual testing must record exact build/commit, machines, steps, observed results and evidence.

## Known limitations

- No network combat authority or replicated health/damage.
- No client prediction or custom interpolation; movement responsiveness must be judged in manual tests.
- Radmin/firewall setup is a private friend-playtest path, not public-client security.
- The current prototype has no matchmaking, lobby browser or dedicated server.
- The host's machine and network connection determine session availability.

## Next handoff

1. Review the complete diff and run the repository validator, Godot import, .NET Release build, solution build and headless startup.
2. Fix any concrete failures before calling the code ready.
3. Manually test host/client movement and facing with two local instances.
4. Test a separate machine over Radmin VPN, then disconnect/reconnect and capacity limits.
5. Record results before changing NET-01 or NET-02 to Verified.
