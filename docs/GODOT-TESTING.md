# Godot Testing and Playtest Guide

Choose checks based on the changed boundary. Exact baseline commands and CI order are maintained in docs/VALIDATION.md.

## Current automated test harness

- `scenes/tests/network_session_lifecycle_test.tscn` runs `tests/NetworkSessionLifecycleTest.cs` as a Godot scene. CI executes it with `godot --headless`; it exercises real Godot nodes, scenes, signals and local session lifecycle.
- `scenes/tests/network_peer_integration_test.tscn` runs `tests/NetworkPeerIntegrationTest.cs` in two independent Godot processes. The Python standard-library runner `tools/run_multiplayer_e2e.py` starts the host and client, coordinates readiness, enforces timeouts, captures logs and cleans up both processes.
- `scenes/tests/visual_smoke_test.tscn` runs `tests/VisualSmokeTest.cs` in a virtual X11 display with Mesa software OpenGL. It captures the actual main scene before hosting and after the Host button opens the Lobby; GitHub Actions uploads both PNGs as a 14-day artifact.
- The C# test scenes also check deterministic `RoomMembership`, `RoundOutcome`, `MatchScore`, `SideRotation` and `MatchResult` rules directly. The lifecycle harness also checks the engine-independent Player Domain/Runtime contracts (HP rules, restore, command validation/normalization, stale-input timeout and round movement reset) with a fake `IPlayerMotor`; these are pure assertions executed by the existing Godot scene, not a separate .NET test project. Python tests under `tests/validators/` continue to cover repository validation tools only; they are not gameplay tests.

Keep extending these focused harnesses before introducing another test framework. A separate .NET test project is justified only if a meaningful engine-independent code boundary appears and the maintenance cost is lower than testing through the existing Godot project.

## Vision performance A/B benchmark

Run `godot --headless --path . res://scenes/tests/vision_performance_baseline_test.tscn` to compare the original allocating polygon calculation with an isolated candidate reused-scratch path (not enabled in production) against the authored `TestArena` collision geometry. It reports a 1v1 scenario and a configured maximum of 12 Player observers plus 6 Spectator observers. The Spectator samples reuse six live Player target poses, matching the current target model. Each variant warms up, then measures 100 visibility refreshes using the default Vision profile and the Host's configured 0.1-second refresh interval; scenario order alternates which variant runs first.

Before timing, the harness checks every observer's polygon point count, order and coordinates plus actual ray-query count between both variants. The candidate path reuses only the temporary angle-offset, unique-angle and polygon-staging lists; it is not wired into either production Vision consumer. It still returns a new polygon array because `VisionFrame` retains published results; the physics query algorithm and ray count are unchanged.

The report includes p50/p95/p99 calculation time per refresh, actual unique-angle ray-query count, polygon points, managed bytes allocated per refresh and Gen0 collections for both variants. `ONLINEGAME_VISION_PROFILE_OUTPUT` writes a JSON report; CI uploads it as a commit-specific artifact. The benchmark runs on the Godot physics thread against the authored arena scene, but is deliberately calculation-level: it excludes Host recipient filtering, Avatar intersection checks, replication writes, rendering and ENet. `GC.GetAllocatedBytesForCurrentThread` excludes native Godot allocations. Treat the result as a same-runner A/B comparison, not as full-game frame time or a measurement of a player's machine.

## Separate-process multiplayer integration

The loopback scenario uses two actual Godot processes and verifies that:

1. A Host starts an ENet room and a separate Client joins as a Player; both peers receive the correct Team assignment.
2. The Host starts a Match and MatchAvatarManager creates exactly one authoritative Avatar for each frozen MatchPlayerId. Both processes observe replicated Prepare.
3. The existing offline-reservation path runs: the Client disconnects during Combat, the Host eliminates that reserved Player while offline, and the same hidden Avatar remains allocated. Prepare restores health, spawn, visibility and collision on that same instance while the owner remains offline; the Client then reconnects and rebinds the same MatchPlayerId / Avatar to its new PeerId.
4. The previous P1 path runs separately: the connected Client Player is eliminated, both peers observe the hidden/non-collidable actor, the Client disconnects during Result, Prepare restores the same Avatar while the Client is offline, then the Client reconnects during that same Prepare and regains control before Combat.
5. The test continues the normal first-to-7 Match, verifies authoritative scripted eliminations, score changes, side rotation, phase/barrier replication, Match-end cleanup and host-loss detection.
6. Tests assert that no duplicate Avatar is created, no stale PeerId index remains and all manager indexes are empty after Match/session teardown.

The scripted eliminations are test inputs, not a simulation of weapon input or real combat. This is a real two-process ENet test on one CI machine, not a simulation inside one MultiplayerAPI. It does not prove behavior across physical machines, NAT/Radmin VPN, packet loss, full capacity, rendered camera output, visual/UI readability, controls, audio or human game feel. Those remain targeted human acceptance cases.

## Rendered UI smoke screenshots

The visual smoke scene mounts the real `scenes/main.tscn`, waits for rendered frames, captures the disconnected entry screen, emits the same Host button signal used by the UI, waits for the actual hosted Lobby, captures it, then disconnects and asserts the connection returns to Disconnected. The test writes PNGs to `ONLINEGAME_SCREENSHOT_DIR`; the CI workflow runs it under Xvfb with Mesa software OpenGL and uploads the screenshots.

These are rendered snapshots for inspection, not golden-image comparisons. They catch startup/render-surface failures and exercise one real UI-to-host-to-Lobby-to-disconnect path. They do not prove visual quality, responsive layout across resolutions, input feel, actual combat, animations/audio, platform GPU behavior or multiplayer across physical machines. The screenshots must not be used to mark manual acceptance complete.

## Unit tests

Test deterministic rules in isolation where that can be done through their existing public API. Prefer meaningful input/output assertions; do not create placeholder tests that assert nothing.

## Integration tests

Use real Godot nodes/resources when correctness depends on scene composition, signals, resource loading, node paths, lifecycle or persistence integration. Keep a test close to the actual boundary it claims to verify; a test of a membership query does not prove the Main camera orchestration works.

## Manual playtest

Manual acceptance is required when a change affects input/focus, movement/collision/physics/camera, animation/timing/visual readability, UI/dialogue, audio, scene transitions, pause/resume or multiplayer behavior.

Record the exact build/commit, platform, preconditions, steps, expected result, observed result and evidence. State what was not tested. A headless startup test is not manual acceptance.

## Playtest feedback capture and triage

For a playtest that is intended to guide development, record:
- Build/commit, platform, session date and relevant player/setup context.
- The player journey or situation being tested and the question the test should answer.
- Direct observations: what the player did, what happened, where they hesitated or failed, and any exact feedback worth preserving.
- Interpretation separately from observation. Do not present a guess about the cause as an observed fact.
- Evidence where practical: short recording, screenshot, log, reproduction steps or measured result.

Then classify each finding:
- **Bug:** actual behavior contradicts an existing requirement or acceptance criterion. Record version/commit, platform, reproduction steps, expected/actual behavior, evidence and affected journey; create or update a Bug Issue.
- **Usability/readability problem:** the player cannot reliably understand or operate an intended behavior. Record the observed confusion and context; link it to the affected feature.
- **Game-feel/balance feedback:** the behavior works but its timing, responsiveness, difficulty or impact is not satisfactory. Keep the feedback distinct from a correctness bug; create a Feature/Task only after the owner accepts a change.
- **New idea:** a possible capability outside the current agreed behavior. Put it in the Vision/backlog for triage; do not silently expand the active Issue.

Prioritize findings by player impact and urgency, not by how emphatically they were reported. If the cause or reproduction is uncertain, create a time-boxed Spike or gather more evidence instead of assigning a speculative fix. After a change, replay the affected journey and record whether the original observation improved, stayed the same or regressed. Update the Feature Catalog only when its lifecycle criteria are met.

## Regression selection

Re-test the changed journey and nearby systems that share its input, scene, resource, state or lifecycle boundaries. Avoid unrelated content unless a broad integration boundary changed.

## Export validation

For release candidates, install matching export templates, export the configured target platform and launch the exported build. Editor startup and headless smoke tests do not prove exported builds work.
