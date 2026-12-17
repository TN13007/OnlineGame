# Project Status and Handoff

> Replace placeholders before treating the repository as initialized. This is the single living status and handoff document.

**Project:** Godot C# Template  
**Status:** Template / Active  
**Last reviewed:** YYYY-MM-DD  
**Default branch:** main

## Implemented baseline

- Godot 4.7.2 .NET starter project.
- C# project targeting .NET 10.
- Minimal main scene and script.
- Generic workflow, AI instructions, project management and QA/QC guidance.
- Godot-specific development, testing, asset and release guides.
- GitHub Issue/PR templates and baseline CI.

## Current milestone

- **Milestone:** Initial template validation
- **MUST:** Clone, import, build and launch successfully.
- **SHOULD:** Add target-platform export presets when a project chooses its target.
- **COULD:** Add test framework after deterministic gameplay logic exists.
- **WON'T:** Prescribe a gameplay architecture or ship sample game systems.

## Verification baseline

| Check | Command / evidence | Result |
|---|---|---|
| Godot import | `godot --headless --editor --path . --quit` | Not run in this environment |
| C# build | `dotnet build Game.csproj --configuration Release` | Not run in this environment |
| Godot solution build | `godot --headless --build-solutions --path . --quit` | Not run in this environment |
| Main scene smoke | `godot --headless --path . --quit-after 3` | Not run in this environment |
| Manual editor/playtest | Open main scene and run | Not run in this environment |

## Known limitations

- Export presets and export templates are not included because target platforms are project-specific.
- No unit-test framework is preconfigured; add one when there is meaningful deterministic logic to test.
- CI headless checks do not verify input feel, visual quality, animation, audio or interactive gameplay.

## Next handoff

- **Next action:** Clone the template with Godot 4.7.2 .NET and run the four validation commands in README.
- **Reason:** Confirm the exact engine/.NET combination on a real editor installation.
- **Acceptance:** Import, build, solution generation and main-scene smoke all pass; manual editor launch is clean.
- **Owner decision required:** Choose export platform(s) when the project needs release packaging.
