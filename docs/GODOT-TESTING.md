# Godot Testing and Playtest Guide

Choose checks based on the changed boundary. Exact baseline commands and CI order are maintained in docs/VALIDATION.md.

## Current automated test harness

- `scenes/tests/network_session_lifecycle_test.tscn` runs `tests/NetworkSessionLifecycleTest.cs` as a Godot scene. CI executes it with `godot --headless`; it exercises real Godot nodes, scenes, signals and local session lifecycle.
- `scenes/tests/network_peer_integration_test.tscn` runs `tests/NetworkPeerIntegrationTest.cs` in two independent Godot processes. The Python standard-library runner `tools/run_multiplayer_e2e.py` starts the host and client, coordinates readiness, enforces timeouts, captures logs and cleans up both processes.
- The C# test scenes also check deterministic `RoomMembership` rules directly. Python tests under `tests/validators/` continue to cover repository validation tools only; they are not gameplay tests.

Keep extending these focused harnesses before introducing another test framework. A separate .NET test project is justified only if a meaningful engine-independent code boundary appears and the maintenance cost is lower than testing through the existing Godot project.

## Separate-process multiplayer integration

The automated loopback scenario verifies that:
1. A host process starts an ENet room and reports readiness.
2. A separate client process connects and joins as a Player.
3. Both peers observe the two-Player room membership.
4. The host locks the valid lineup and starts a Match.
5. Both processes observe two spawned Player nodes and the replicated Prepare phase.
6. The host disconnects and the client enters its connection-recovery state.

This is a real two-process ENet test on one CI machine, not a simulation inside one MultiplayerAPI. It does not prove behavior across physical machines, NAT/Radmin VPN, packet loss, reconnect reservation timing/races, rendered camera output, visual/UI behavior or game feel. Those still need targeted manual acceptance.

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
