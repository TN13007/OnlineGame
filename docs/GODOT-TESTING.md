# Godot Testing and Playtest Guide

Choose checks based on the changed boundary. Exact baseline commands and CI order are maintained in docs/VALIDATION.md.

## Current automated test harness

- `scenes/tests/network_session_lifecycle_test.tscn` runs `tests/NetworkSessionLifecycleTest.cs` as a Godot scene. CI executes it with `godot --headless`; it exercises real Godot nodes, scenes, signals and local session lifecycle.
- `scenes/tests/network_peer_integration_test.tscn` runs `tests/NetworkPeerIntegrationTest.cs` in two independent Godot processes. The Python standard-library runner `tools/run_multiplayer_e2e.py` starts the host and client, coordinates readiness, enforces timeouts, captures logs and cleans up both processes.
- `scenes/tests/visual_smoke_test.tscn` runs `tests/VisualSmokeTest.cs` in a virtual X11 display with Mesa software OpenGL. It captures the actual main scene before hosting and after the Host button opens the Lobby; GitHub Actions uploads both PNGs as a 14-day artifact.
- The C# test scenes also check deterministic `RoomMembership`, `RoundOutcome`, `MatchScore`, `SideRotation` and `MatchResult` rules directly. Python tests under `tests/validators/` continue to cover repository validation tools only; they are not gameplay tests.

Keep extending these focused harnesses before introducing another test framework. A separate .NET test project is justified only if a meaningful engine-independent code boundary appears and the maintenance cost is lower than testing through the existing Godot project.

## Separate-process multiplayer integration

The automated loopback scenario uses two actual Godot processes and verifies that:

1. A host process starts an ENet room and reports readiness.
2. A separate client process connects and joins as a Player; host and client receive Team A / Team B identities.
3. The host locks the valid lineup and starts a Match; both processes observe two spawned Players and the replicated Prepare phase.
4. Both peers observe Prepare → Combat → Result → Prepare, with barrier collision and visibility changing according to phase.
5. The host test harness applies a deterministic server-side elimination through the real Player health path. Main resolves the current PeerId to MatchPlayerId; Round owns the elimination, derives the alive counts and publishes the Result.
6. During an initial warm-up Combat, the client disconnects. The host eliminates that reserved Player while offline; the test verifies the same dead Avatar remains retained, then Prepare restores its health and spawn while it is still disconnected and non-controllable.
7. The client reconnects after that reset. The host verifies the same Avatar instance and MatchPlayerId are retained while the current PeerId binding is updated. No duplicate Avatar is created.
8. The test continues scripted elimination until one Team reaches seven points, checks the existing score/side-rotation behavior, and verifies Match completion and Player cleanup on both peers.
9. The host disconnects and the client enters its connection-recovery state.

The scripted eliminations are test inputs, not a simulation of weapon input or real combat. This is a real two-process ENet test on one CI machine, not a simulation inside one MultiplayerAPI. It does not prove behavior across physical machines, NAT/Radmin VPN, packet loss, four-player/full-capacity load, rendered camera output, visual/UI readability, controls, audio or game feel. Those still need targeted human acceptance.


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
