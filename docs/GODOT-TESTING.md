# Godot Testing and Playtest Guide

Choose checks based on the changed boundary. Exact baseline commands and CI order are maintained in docs/VALIDATION.md.

## Unit tests
Add a separate .NET test project when the game has deterministic rules that can be tested without rendering or a live scene tree. Prefer public behavior and domain rules. Do not create placeholder tests that assert nothing. Python repository-tool tests live under tests/ and use the standard library.

## Integration tests
Use real Godot nodes/resources when correctness depends on scene composition, signals, resource loading, node paths, lifecycle or persistence integration.

## Manual playtest
Manual acceptance is required when a change affects input/focus, movement/collision/physics/camera, animation/timing/visual readability, UI/dialogue, audio, scene transitions, pause/resume or multiplayer behavior.

Record the exact build/commit, platform, preconditions, steps, expected result, observed result and evidence. State what was not tested. A headless startup test is not manual acceptance.

## Regression selection
Re-test the changed journey and nearby systems that share its input, scene, resource, state or lifecycle boundaries. Avoid unrelated content unless a broad integration boundary changed.

## Export validation
For release candidates, install matching export templates, export the configured target platform and launch the exported build. Editor startup and headless smoke tests do not prove exported builds work.
