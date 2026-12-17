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

The owner intends to build a 2D prototype inspired by Counter-Strike. The exact camera/presentation, game mode, team size, online requirements, networking model, round economy and weapon rules are not yet confirmed.

Canonical product documents:
- docs/PROJECT-VISION.md
- docs/FEATURE-CATALOG.md

All candidate features remain Draft until the owner confirms scope. Do not treat this status page or a feature catalog entry as proof of implementation.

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
- No multiplayer/networking implementation or architecture has been selected.
- No test framework is configured; introduce one when deterministic gameplay rules justify it.
- CI configuration exists, but its current run status has not been checked as part of this handoff.
- Headless checks cannot establish input feel, visual readability, balance or online behavior.

## Next handoff

- **Next action:** Review docs/PROJECT-VISION.md and docs/FEATURE-CATALOG.md; confirm the key product decisions listed there.
- **Reason:** Avoid implementing the wrong shooter format or prematurely committing to a networking model.
- **Acceptance:** The first prototype objective and its minimum player journey are agreed and represented in the feature catalog.
- **Owner decisions required:** camera/perspective, core mode/objective, team/player count, whether the first playable slice must already be online, and intended multiplayer scope.
