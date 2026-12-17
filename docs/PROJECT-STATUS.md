# Project Status and Handoff

**Project:** OnlineGame — 2D tactical shooter prototype  
**Status:** Product direction Draft; gameplay implementation not started  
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

All candidate features remain Draft until the owner confirms detailed acceptance criteria. Do not treat this status page or a feature catalog entry as proof of implementation.

## Current milestone

- **Milestone:** Define and validate the first playable prototype.
- **MUST:** Agree on the core player experience and a smallest playable slice before implementing gameplay systems.
- **SHOULD:** Identify the critical player journey and the minimum evidence needed to evaluate whether the combat is engaging.
- **COULD:** Explore presentation, maps, weapons and online play options as separate decisions.
- **WON'T (for now):** Commit to ranked matchmaking, progression, cosmetics, dedicated servers, anti-cheat or production-scale infrastructure without an explicit product decision.

These are planning recommendations, not accepted feature commitments.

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

- **Next action:** Define the minimum control mapping, core combat tuning and remaining bomb interaction/timing rules for the 2v2 mode.
- **Reason:** The first mode and round win conditions are now confirmed; these remaining details are needed to create testable acceptance criteria for the first playable slice.
- **Acceptance:** The player journey from buy phase → combat → bomb plant → defuse/detonation → round result is specified clearly enough to test, including the pre-plant elimination rules.
- **Owner decisions required:** exact controls, movement/noise/hearing values, ADS and hip-fire tuning, weapon statistics and balance for the five initial weapon groups, lean weapon offset, camera shift and related visibility/hit-detection rules, item drop/throw rules, starting money, weapon prices and reward values, bomb-carrier selection timing, plant site/timers, match structure, initial visibility rule, session joining flow, and browser-vs-desktop itch.io build.
