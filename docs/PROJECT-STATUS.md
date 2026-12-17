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

The owner has confirmed a 2D online shooter prototype supporting up to four players. Players are represented as circles and use guns; multiple game modes may be explored. itch.io is the intended distribution platform. The first game mode, camera/perspective, four-player team arrangement, connection flow and browser-vs-desktop itch.io build remain undecided.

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
- No multiplayer/networking implementation or architecture has been selected; the product target is an online session for up to four players.
- No test framework is configured; introduce one when deterministic gameplay rules justify it.
- CI configuration exists, but its current run status has not been checked as part of this handoff.
- Headless checks cannot establish input feel, visual readability, balance or online behavior.

## Next handoff

- **Next action:** Choose the first game mode and the player arrangement for four players; then settle perspective, connection flow and itch.io export target.
- **Reason:** The online four-player target is now confirmed, but these remaining choices define the smallest complete playable slice.
- **Acceptance:** One mode has clear rules and victory conditions, and its player journey is represented in the feature catalog.
- **Owner decisions required:** perspective, first mode, free-for-all vs teams (for example 2v2), session joining flow, and browser vs downloadable itch.io build.
