# Godot Development Guide

## Supported baseline
- Godot 4.7.2 .NET.
- .NET SDK 10.0.403 (later patches in the same feature band are accepted).
- C# targeting net10.0.
- VS Code with C# Dev Kit.

global.json pins the .NET SDK and Godot.NET.Sdk MSBuild SDK. The csproj intentionally uses <Project Sdk="Godot.NET.Sdk"> without an inline version because the SDK version is resolved through global.json.

## Project structure and naming
- Directories: lowercase snake_case.
- Godot scene/resource files (.tscn/.tres): lowercase snake_case.
- Other authored asset/resource filenames: lowercase snake_case.
- C# source filenames: PascalCase, matching the primary C# type.
- C# types, methods, properties, events and constants: PascalCase.
- Interfaces: I + PascalCase.
- Private fields: _camelCase.
- Locals and parameters: camelCase.
- Godot scene node names: PascalCase.
- InputMap action names: lowercase snake_case.
- Canonical documentation filenames retain their established names.

Project layout:
- scenes/: authored .tscn files.
- scripts/: C# scripts.
- resources/: authored .tres and reusable resources.
- assets/: source/imported art, audio, fonts and other game assets.
- tests/: automated tests when deterministic rules or integration boundaries exist.
- tools/: project-specific validators and developer scripts.

This is a starting point, not mandatory architecture. Organize by feature when it improves ownership and discoverability. Do not create empty layers.

## Scene and resource workflow
- Treat .tscn and .tres as structured Godot data.
- Preserve resource UIDs and res:// references when moving or renaming files.
- Search references in scenes, resources, scripts, project settings and import configuration.
- Use the Godot editor for complex scene/resource edits where practical.
- After direct text edits, run headless import and open affected scenes in the editor.
- Do not commit .godot/ cache or .NET build output.
- Do not delete .uid or .import metadata as generic cleanup.

## C# conventions
Use explicit access modifiers. Prefer small cohesive scripts with one clear ownership responsibility. Use XML documentation for public APIs where it improves IntelliSense. Enable nullable reference types and treat compiler warnings as errors unless a documented exception is necessary. Avoid managers, interfaces, factories, service locators and event buses without a concrete use case.

## Scene ownership and dependencies

- Keep a scene's internal node references inside the script that owns that scene. A script may use `GetNode` in `_Ready` for required children that are part of its own scene.
- Do not make a child component discover its owner through `GetParent`, or reach sideways/upward through hard-coded paths to find another component.
- Let the high-level scene root act as the composition point: it obtains its own child references and passes required dependencies through explicit initialization methods or exported references.
- Use signals for notifications about completed events/state changes. Use direct method calls when one component asks another to perform an action.
- Keep gameplay state separate from presentation. Health owns health values and emits changes; the player root coordinates UI/VFX responses and owns player removal.
- Use `_Ready` for child-node access after the scene tree is assembled. Use input callbacks for event-driven input and `_PhysicsProcess` for continuous movement/physics updates.
- Keep components focused; do not add a generic framework or a node for every small helper.

## Short-lived weapon visuals

- Keep hitscan collision and damage independent from shot presentation.
- Use scene-authored CanvasItem nodes for simple weapon effects that need editor-visible tuning.
- Use a short-lived Tween for one-shot fade/scale effects; kill the previous effect tween before replaying the same visual nodes.
- Keep smoke/tracer visuals separate from the physics RayCast2D. Visual line points may be shaped for appearance, but must never affect hit detection.
- Prefer a small number of authored line points and subtle offsets over a particle system when the effect is a simple, deterministic muzzle-to-impact trace.
- Hide one-shot visuals when their fade finishes so they do not remain visible between shots.

## Input and scene ownership
Define input actions in Project Settings or project.godot; keep action names consistent and trace references before renaming. Keep scene composition/wiring in scenes or composition scripts and place gameplay rules with the feature that owns them. Avoid global autoloads unless a true project-wide lifetime is required.

## Import and generated files
Godot imports source assets and writes generated cache under .godot/. Keep original source assets in version control when licensing permits. Commit .uid and .import metadata when they are part of the authored project's resource-reference workflow.

## Editor integration
Open the repository root in Godot and VS Code. Do not commit machine-specific absolute paths. Configure local executable paths in user-level settings or environment variables.
