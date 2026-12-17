# Project Status and Handoff

**Project:** OnlineGame — 2D tactical shooter prototype  
**Status:** Product direction Draft; local movement/combat prototype in progress on PR #6  
**Last reviewed:** 2026-12-17  
**Default branch:** main

## Implemented baseline

Verified from the current default-branch tree:
- Godot 4.7.2 .NET project using C# and .NET 10.
- Minimal main scene at scenes/main.tscn and starter script at scripts/main.cs.
- Repository-level agent instructions, contribution guide and general development/QA documentation.
- GitHub Actions workflow exists at .github/workflows/ci.yml.
- Issue and pull-request templates exist.

This is a repository inspection summary, not a claim that the project has been imported, built or playtested in this environment.

## Product direction

The owner has confirmed a top-down 2D online shooter for four players, intended for itch.io. The camera follows the player, using the view approach of the owner's earlier Dev3 robot prototype. The first mode is 2v2: two attackers versus two defenders, with a pre-round weapon-buy phase and a bomb plant/defuse objective. The attacking team chooses which player carries the bomb; the selection procedure and timing remain undecided. The economy will use CS:GO-style reward conditions: round outcomes, escalating loss-streak payouts, weapon-dependent kill rewards and bomb objective rewards; exact values remain undecided. Before the bomb is planted, eliminating the opposing team wins the round. After the bomb is planted, the round is decided by successful defuse or detonation; eliminating the opposing team alone does not end it. Players are simple circles with friendly/opponent color roles. Core combat direction: fast movement is audible at longer range and slow movement at shorter range; ADS improves accuracy but slows movement; hip-fire has wider spread without the ADS movement penalty; players can lean left/right by shifting the weapon toward the selected side while the camera shifts slightly in the same direction; the player remains represented as a circle. The initial weapon groups are pistol, dagger, light rifle, heavy rifle and sniper; detailed weapon statistics and balance are deferred. Players can drop or throw weapons and the bomb. Exact numeric tuning and detailed interactions remain open. Visibility is forward-facing and centered on each player: bright/outdoor maps use a 180-degree forward semicircle, while dark/night maps reduce both the field-of-view angle and vision radius. Obstacles block line of sight. Exact day/night values and unseen-area presentation remain open.

Canonical product documents:
- docs/PROJECT-VISION.md
- docs/FEATURE-CATALOG.md

Feature states follow the lifecycle in docs/FEATURE-CATALOG.md: confirmed product decisions may be Ready, work on an unmerged PR is In Progress, and implementation is not complete until it is merged and verified. Do not treat this status page or a feature catalog entry as proof of implementation.

## Active work — PR #6

Branch: feat/5-test-arena-player-camera

- Editor-authored top-down test arena and reusable circular Player scene.
- Local WASD movement relative to facing.
- Horizontal mouse-driven facing, attached rotating camera and mouse capture/release.
- User reported the camera/mouse-capture behavior works well in manual playtest.
- Basic local hitscan pistol, 3 HP target, 1 damage per hit, HP label and target removal at zero are committed on the PR branch.
- Existing solid arena geometry is used to block shots.
- PR #6 remains unmerged. Combat CI and manual pistol playtest are pending.

## Current milestone

- **Milestone:** Validate local combat foundations while preparing the intended online 2v2 playable slice.
- **MUST:** movement/facing, one basic pistol, hit detection, damage and target elimination feedback.
- **SHOULD:** verify static cover blocks shots, then define teams, bomb interaction and round resolution.
- **COULD:** add hit sound/effect after the basic loop is proven.
- **WON'T for this PR:** ammo/reload/recoil, full weapon roster, buy phase, round flow, bomb logic, team spawning, online transport, matchmaking and HUD.

## Verification baseline

| Check | Command / evidence | Result |
|---|---|---|
| Godot import | `godot --headless --editor --path . --quit` | Not run in this environment |
| C# build | `dotnet build Game.csproj --configuration Release` | Not run in this environment |
| Godot solution build | `godot --headless --build-solutions --path . --quit` | Not run in this environment |
| Main scene smoke | `godot --headless --path . --quit-after 3` | Not run in this environment |
| Manual editor/playtest | Open project in Godot 4.7.2 .NET and run main scene | Not run in this environment |

## Known limitations

- No gameplay feature is currently established by the starter scene/script.
- No multiplayer/networking implementation or architecture has been selected; the product target is a four-player online match.
- No test framework is configured; introduce one when deterministic gameplay rules justify it.
- CI configuration exists, but its current run status has not been checked as part of this handoff.
- Headless checks cannot establish input feel, visual readability, balance or online behavior.

## Next handoff

- **Next action:** Verify PR #6's new combat code on the exact head, then manually test pistol firing, hit feedback, target elimination and shot obstruction in Godot.
- **Reason:** The current local increment should prove basic combat before moving to four-player session and bomb-round implementation.
- **Owner decisions still open:** exact controls, combat tuning, economy values, bomb carrier selection and timers, round structure, network connection/authority strategy, visibility tuning and itch.io delivery target.
