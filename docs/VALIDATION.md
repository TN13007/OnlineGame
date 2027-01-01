# Repository Validation

## Tiered test runner

Use the shared cross-platform runner for the common development loop:

    python tools/run_tests.py quick
    python tools/run_tests.py logic
    python tools/run_tests.py network
    python tools/run_tests.py full

Append `--dry-run` to print the selected command plan without executing it.

If Godot or .NET is not on `PATH`, pass its executable path with `--godot "<path>" --dotnet "<path>"`, or set `GODOT_BIN` / `DOTNET_BIN` in the environment.

| Mode | Checks | Use |
|---|---|---|
| `quick` | Repository validation and Python unittest suite | After documentation, tooling or small code edits; does not compile or run Godot |
| `logic` | Quick checks, Godot import/build/main-scene smoke, Vision contract/integration scenes and the in-process lifecycle test scene | After deterministic rules, scene composition or local lifecycle changes |
| `network` | All `logic` checks plus Host/Client Match E2E and six-process spectating E2E | After network, reconnect, replication or session lifecycle changes |
| `full` | Every check in the current CI workflow, including the Host visibility profile and three rendered smoke scenes | Before PR handoff, for unknown/broad changes, and on default-branch/manual runs |

The lifecycle scene contains several deterministic domain assertions, but it also starts a local Host and exercises session lifecycle. The current project does not expose all gameplay assertions as a standalone engine-free unit-test suite. Python unittest covers repository validators and the test-runner plan only; it does not replace Godot gameplay tests.

GitHub Actions automatically selects a tier for each PR changeset with `tools/select_test_mode.py`: documentation and validator-only changes use `quick`; known Vision changes use `logic`; known networking/session/room/match/bomb changes use `network`; unknown, mixed-risk, project/configuration, workflow, runner or other gameplay changes use `full`. Mixed changes select the strongest tier. An empty or unclassifiable changeset fails closed to `full`. Default-branch pushes and manual workflow runs always use `full`. The classifier is intentionally conservative; update its mapping and regression tests when subsystem boundaries change. The PR workflow runs only once per PR commit; feature-branch pushes do not start a second run.

The runner reuses the existing scripts and scenes. It fails fast on a non-zero subprocess exit or timeout and streams subprocess output. `logic`, `network` and `full` require the configured Godot 4.7.2 .NET executable and .NET SDK from `global.json`. On Linux, `full` also requires `xvfb-run` and Mesa software OpenGL; CI installs these before invoking the runner. On Windows/macOS, rendered smoke scenes launch Godot directly.

## Static validation

Run from the repository root:

    py -3 tools/validate_project.py

The compatibility entry point delegates to focused checks under tools/validators/:
- Project naming: authored directory/resource names, C# filenames and primary type names.
- InputMap: lowercase snake_case action names.
- Scenes: explicit res:// references and PascalCase node names.
- Markdown: balanced code fences and resolvable relative links.
- GitHub metadata: `docs/<kebab-case-description>` and `docs/<issue>-<kebab-case-description>` are valid documentation branch names. `feat/`, `fix/`, `test/`, `refactor/` and `chore/` branches require `<issue>-<kebab-case-description>`. These checks run on push and PR; PR titles must follow Conventional Commits.
- Workflow contract: the five numbered STOP trigger categories, task-level applicability and STOP handling in `AGENTS.md`; required PR-template sections, approval fields, traceability table columns, stable acceptance IDs and verification metadata. This check validates document structure only; it does not decide whether a design is correct, infer protected paths or grant owner approval.
- Agent contract: `.agent-contract.yaml` declares generated artifact paths, subsystem ownership/path baselines, explicitly accepted dependency edges, role markers, PR headings/tables, approval fields and AC/I verification mapping. CI rejects changes to declared forbidden paths, disallowed project-type references from the configured domain scopes, configured role violations and incomplete PR bodies.

The dependency gate is a bounded lexical scan of declared C# domain scopes, not a Roslyn call-graph analysis. It does not prove all dynamic calls, event flows, reflection or transitive runtime behavior. Role checks apply only to configured role paths; they do not infer a role for every source file. The gates do not judge architecture correctness, automatically designate protected source files or replace human diff review. Test names do not require AC/I prefixes; the PR mapping must instead identify a concrete test or manual scenario for each AC/invariant.

The PR validation also runs when a PR title or body is edited. This ensures a change to approval status or acceptance mapping is rechecked without requiring a code push.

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

Run the Host visibility pipeline performance profile:

    godot --headless --path . res://scenes/tests/host_visibility_pipeline_profile_test.tscn

Set `ONLINEGAME_PROFILE_COMMIT` and `ONLINEGAME_HOST_VISIBILITY_PROFILE_OUTPUT` to tag and persist the JSON report. The maximum scenario uses synthetic remote PeerIds: it measures coordinator CPU and synchronizer visibility state, not ENet throughput or total Host frame time. Production Host visibility checks opponent circles with target-sector polygon queries; it no longer builds or caches a full `VisionFrame` per observer. The report measures the actual full production stages, including Host target-sector visibility queries. The recipient-level diagnostic retains the original full-polygon path as a reference baseline; its polygon and frame-cache timings are not measurements of the optimized production algorithm.

Run the separate-process host/client integration test (Match-only; this remains the runner default):

    python tools/run_multiplayer_e2e.py --scenario match

Run the six-process eliminated-Player spectating regression:

    python tools/run_multiplayer_e2e.py --scenario spectating

Use `--scenario all` to run both scenarios sequentially. The six-process scenario uses one Host and five Clients, has a 120-second runner deadline and is wrapped by a 150-second CI watchdog. It is a same-machine loopback test; see docs/GODOT-TESTING.md for its coverage and manual-acceptance limits.

Run the opt-in real ENet Host capacity profile after import/build:

    python tools/run_host_capacity_profile.py --scenario all --output /tmp/host-capacity-profile.json

The dedicated GitHub Actions workflow **Host capacity profile** exposes `workflow_dispatch`; set `run_profile=true` and select `all`, `1v1` or `max`. The default is false. Before its file is on the default branch, the dedicated PR branch can run it only with an explicit commit message containing `[run-host-capacity-profile]`; ordinary commits and PR updates skip the job. Once integrated into the default branch, it can be started from Actions with the profile branch selected. Regular push/PR CI never starts 17 Client processes. The workflow uploads the versioned JSON report as a 30-day artifact. The profile uses a separate process for each real ENet peer and records normal Node `_Process`/`_PhysicsProcess` callback spans, total physics-frame count and actual tick rate, Godot's approximately one-second monitor peaks, Host process CPU time, managed allocations/Gen0, and Host-wide ENet byte/UDP-packet counters. Built-in monitor values are not treated as per-frame samples. Read docs/GODOT-TESTING.md for measurement scope and loopback limitations.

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

GitHub Actions runs the automatically selected verification tier on PRs targeting `main` and the full suite on pushes to `main` and manual workflow runs. Feature-branch pushes do not start a separate run; PR commits are classified once, avoiding duplicate push and pull-request runs. Before handoff, review the selected tier and run `full` for broad changes or whenever the classifier's coverage is insufficient. The default fallback is `full`, not `quick`.

The current MainProtect ruleset does not yet require a status check. See docs/QUALITY-GATES.md; a green CI run is currently verified evidence, not an enforced merge restriction.

Manual playtest strategy is defined in docs/GODOT-TESTING.md. Static validation, compilation and headless startup do not replace manual acceptance.
