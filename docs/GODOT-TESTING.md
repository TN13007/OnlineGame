# Godot Testing and Playtest Guide

Choose checks based on the changed boundary. Exact baseline commands and CI order are maintained in docs/VALIDATION.md.

## Unit tests
Add a separate .NET test project when the game has deterministic rules that can be tested without rendering or a live scene tree. Prefer public behavior and domain rules. Do not create placeholder tests that assert nothing. Python repository-tool tests live under tests/ and use the standard library.

## Integration tests
Use real Godot nodes/resources when correctness depends on scene composition, signals, resource loading, node paths, lifecycle or persistence integration.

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
