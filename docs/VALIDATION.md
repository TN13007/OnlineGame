# Repository Validation

## Static project validation
Run from the repository root:

    py -3 tools/validate_project.py

The standard-library-only validator checks:
- C# source filenames use PascalCase and match a declared primary type.
- Authored directories and Godot scene/resource filenames use lowercase snake_case.
- Godot scene node names use PascalCase.
- InputMap action names use lowercase snake_case.
- Explicit res:// references in scenes point to existing files.
- Markdown code fences are balanced and relative links resolve.
- PR branch names follow the Issue-based convention and PR titles follow Conventional Commits.

This does not replace Godot import, C# compilation, runtime checks or manual playtesting.

## Godot and .NET validation
Run after static validation:

    godot --headless --editor --path . --quit
    dotnet build Game.csproj --configuration Release
    godot --headless --build-solutions --path . --quit
    godot --headless --path . --quit-after 3

These establish resource import, C# compilation, Godot solution generation and basic main-scene startup.

## Manual acceptance
Open the project in Godot 4.7.2 .NET and test the affected player journey whenever changes affect input/focus, movement/collision/aim/camera, scene/resource composition, animation/timing/visual readability, UI/audio/transitions or multiplayer/network behavior.

Record preconditions, exact steps, expected/observed result, build/commit and evidence. A headless smoke test is not manual acceptance.

## CI expectations
GitHub Actions runs static validation before Godot import/build/smoke checks. A PR is not ready to merge until required checks pass on its exact latest head SHA and required manual acceptance is complete or explicitly outstanding.
