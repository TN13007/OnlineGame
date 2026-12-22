# Repository Validation

## Static validation

Run from the repository root:

    py -3 tools/validate_project.py

The compatibility entry point delegates to focused checks under tools/validators/:
- Project naming: authored directory/resource names, C# filenames and primary type names.
- InputMap: lowercase snake_case action names.
- Scenes: explicit res:// references and PascalCase node names.
- Markdown: balanced code fences and resolvable relative links.
- GitHub metadata: `docs/<kebab-case-description>` and `docs/<issue>-<kebab-case-description>` are valid documentation branch names. `feat/`, `fix/`, `test/`, `refactor/` and `chore/` branches require `<issue>-<kebab-case-description>`. These checks run on push and PR; PR titles must follow Conventional Commits.

## Validator regression tests

Run the standard-library test suite:

    py -3 -m unittest discover -s tests -v

The tests exercise valid and invalid examples for each validator and the combined validation entry point. Add a regression test whenever a validator bug is fixed or a new rule is introduced. No third-party Python test dependency is required.

## Godot and .NET validation

Run after static validation and Python tests:

    godot --headless --editor --path . --quit
    dotnet build Game.csproj --configuration Release
    godot --headless --build-solutions --path . --quit
    godot --headless --path . --quit-after 3

Run the multiplayer lifecycle integration test separately:

    godot --headless --path . res://scenes/tests/network_session_lifecycle_test.tscn

Run the separate-process host/client integration test:

    python tools/run_multiplayer_e2e.py

Run the six-process eliminated-Player reconnect/spectating integration test on Linux with Xvfb and Mesa software OpenGL:

    mkdir -p /tmp/spectator-reconnect
    ONLINEGAME_SPECTATOR_ARTIFACT_DIR=/tmp/spectator-reconnect LIBGL_ALWAYS_SOFTWARE=1 \
      xvfb-run -a -s "-screen 0 1280x720x24" \
      python tools/run_spectator_reconnect_e2e.py

The runner starts one Host and five independent Clients. One Client uses rendered Godot under Xvfb to capture actual spectator-camera screenshots; other Clients and the Host run headless. It verifies reconnect after elimination, Team/Slot preservation, no replacement Player, target disconnect/death reassignment, waiting, target recovery, and server-side rejection of movement/shot RPC attempts. It saves one log per process and a scenario summary in ONLINEGAME_SPECTATOR_ARTIFACT_DIR. CI runs this after installing Xvfb/Mesa and uploads the directory as a 14-day artifact, even when the test fails.

Run the rendered UI smoke screenshot test on Linux with Xvfb and Mesa software OpenGL:

    mkdir -p /tmp/visual-smoke
    ONLINEGAME_SCREENSHOT_DIR=/tmp/visual-smoke LIBGL_ALWAYS_SOFTWARE=1 \
      xvfb-run -a -s "-screen 0 1280x720x24" \
      godot --path . --rendering-method gl_compatibility --audio-driver Dummy \
        --resolution 1280x720 res://scenes/tests/visual_smoke_test.tscn

The test captures the disconnected main screen and hosted Lobby into the output directory, then verifies Host/Disconnect lifecycle cleanup. CI installs Xvfb/Mesa and uploads the PNGs as a workflow artifact.

The single-process test scene exits itself after its assertions. Do not add a short `--quit-after` frame limit; it can terminate the process before the asynchronous lifecycle checks finish. The separate-process runner starts two Godot processes, coordinates them through a temporary readiness file, captures both logs and terminates remaining processes on failure. CI wraps each integration command in a 60-second watchdog.

These establish resource import, C# compilation, Godot solution generation and basic main-scene startup.

## CI expectations

GitHub Actions runs repository validation, validator regression tests, Godot import, C# build, solution generation and main-scene smoke checks on working-branch pushes and PRs targeting main. A PR is not ready for handoff until checks pass on its exact latest head SHA.

The current MainProtect ruleset does not yet require a status check. See docs/QUALITY-GATES.md; a green CI run is currently verified evidence, not an enforced merge restriction.

Manual playtest strategy is defined in docs/GODOT-TESTING.md. Static validation, compilation and headless startup do not replace manual acceptance.
