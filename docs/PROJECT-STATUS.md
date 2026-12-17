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

The owner has confirmed a top-down 2D online shooter for up to four players, intended for itch.io. The first mode is 2v2: two attackers versus two defenders, with a pre-round weapon-buy phase and a bomb plant/defuse objective. The attacking team chooses which player carries the bomb; the selection procedure and timing remain undecided. The economy uses CS:GO-style reward conditions: round outcomes, escalating loss-streak payouts, weapon-dependent kill rewards and bomb objective rewards; exact values remain undecided. Before the bomb is planted, eliminating the opposing team wins the round. After the bomb is planted, the round is decided by successful defuse or detonation; eliminating the opposing team alone does not end it. Players are represented by simple circles with friendly/opponent color roles. Core combat direction: fast movement is audible at longer range and slow movement at shorter range; ADS improves accuracy but slows movement; hip-fire has wider spread without the ADS movement penalty; players can lean left/right by shifting the weapon toward the selected side while the camera shifts slightly in the same direction. Initial weapon groups are pistol, dagger, light rifle, heavy rifle and sniper. Players can drop or throw weapons and the bomb. Visibility is forward-facing and centered on each player; bright/outdoor maps use a 180-degree forward semicircle, while dark/night maps reduce both the field-of-view angle and vision radius. Obstacles block line of sight. Exact numeric tuning and detailed interactions remain open.

Canonical product documents:
- `docs/PROJECT-VISION.md`
- `docs/FEATURE-CATALOG.md`

Feature states follow the lifecycle in `docs/FEATURE-CATALOG.md`: merged code is Implemented; Verified requires exercised acceptance criteria and recorded evidence.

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
| Repository validation | `py -3 tools/validate_project.py` | Passed — CI run #25, commit `2cc2d84` |
| Godot import | `godot --headless --editor --path . --quit` | Passed — non-fatal WAV import warning recorded below |
| C# build | `dotnet build Game.csproj --configuration Release` | Passed — CI run #25 |
| Godot solution build | `godot --headless --build-solutions --path . --quit` | Passed — CI run #25 |
| Main scene smoke | `godot --headless --path . --quit-after 3` | Passed — CI run #25 |
| Two-instance manual test | Host + client on one machine | Not run |
| Radmin VPN manual test | Two or more machines, UDP 7000 | Not run |

CI run #25 passed on commit `2cc2d84b704bd7a3aac97c77e7be73e7f1a1350f`: https://github.com/TN13007/OnlineGame/actions/runs/50125002571. During Godot import, the log reported that `pistol_shot.wav` was smaller than its expected size and emitted a seek error; the import command still exited successfully. Audio integrity has not been verified and should be checked separately. Headless checks do not establish network acceptance. Manual testing must record exact build/commit, machines, steps, observed results and evidence.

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
