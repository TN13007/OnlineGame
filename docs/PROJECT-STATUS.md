# Project Status and Handoff

**Project:** OnlineGame — 2D top-down tactical shooter prototype  
**Status:** Product direction partly confirmed; first local combat slice in progress on PR #6  
**Last reviewed:** 2026-12-17  
**Default branch:** main

## Confirmed product direction

- 2D top-down tactical shooter.
- 2v2 bomb plant/defuse mode; maximum four players.
- Attackers win by eliminating defenders before plant or by bomb detonation.
- Defenders win by eliminating attackers before plant or by defusing the planted bomb.
- After plant, eliminating the opposing team alone does not automatically end the round.
- Intended weapon roster: pistol, dagger, light rifle, heavy rifle and sniper.
- Economy is Counter-Strike-inspired; exact rules and values are open.
- Online play for up to four players is the product goal. Network transport, topology, authority and replication are not selected.

See docs/PROJECT-VISION.md for the complete direction and remaining decisions.

## Default branch baseline

The current main branch contains the repository scaffold, product/workflow documentation, a minimal main scene and starter C# script. The test arena and player prototype described below are still in an unmerged pull request; do not describe them as implemented on main.

## Active work — PR #6

Branch: feat/5-test-arena-player-camera

- Editor-authored top-down test arena and reusable circular Player scene.
- Local WASD movement relative to facing.
- Horizontal mouse-driven facing and attached rotating camera with a fixed upward offset.
- Mouse capture/release and focus handling.
- User reported the camera and mouse-capture behavior works well in manual playtest.
- GitHub Actions run #19 passed on commit 3756f9229aed07d1623cfa816a747ab7e58157e6.
- Basic pistol hitscan, damage and elimination feedback are committed to the same PR at head 0639fc85f4c2789adf3f419fc0ac4a6e43f4f877; CI and manual combat verification are pending.

PR #6 is open and must not be merged without explicit owner authorization.

## Current milestone: local combat slice

- **MUST:** movement/facing, one basic pistol, hit detection, damage and target elimination feedback.
- **SHOULD:** static arena geometry blocks shots as well as movement.
- **COULD:** simple hit effects or sound after the basic interaction is proven.
- **WON'T for this slice:** ammo, reload, recoil, multiple weapons, round flow, bomb logic, team assignment, networking, matchmaking and HUD.

Current pistol test values are temporary: one hit per left click, 1 damage and a 3 HP test target.

## Verification

| Check | Evidence | Result |
|---|---|---|
| Repository validator | GitHub Actions run #19 on commit 3756f9229aed07d1623cfa816a747ab7e58157e6 | Passed |
| Godot resource import | Same CI run | Passed |
| C# Release build | Same CI run | Passed |
| Godot solution generation | Same CI run | Passed |
| Headless main-scene smoke | Same CI run | Passed |
| Manual camera/mouse-capture playtest | Owner report | Passed |
| Combat implementation CI | New PR head after combat changes | Pending |
| Manual pistol/hit/damage playtest | Not yet run | Not run |
| Two-client online playtest | No network harness yet | Not run |

## Known limitations

- PR #6 is unmerged; its work is not part of main.
- Combat is a local prototype. Damage is not server-authoritative.
- No team filtering, team assignment, player spawning, bomb objective, round scoring or reset flow exists yet.
- No ammo, reload, recoil, rate-of-fire tuning or weapon selection.
- No transport, replication, prediction, matchmaking or production networking decision.
- The headless smoke test cannot establish game feel or manual combat behavior.

## Next handoff

1. Run the new CI checks on the exact latest PR head.
2. Open the project in Godot 4.7.2 .NET and test:
   - Left mouse fires only while captured.
   - The shot follows the current facing direction.
   - The test target loses one HP per hit and visibly updates its label.
   - The target disappears after three hits.
   - Existing solid cover blocks shots.
   - WASD, camera rotation, mouse release and recapture still work.
3. Record the manual result. Do not mark combat Verified until these checks are exercised.
