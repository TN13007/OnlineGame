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
- scripts/: C# scripts grouped by feature; `Main.cs` remains at the root as the scene composition entry point.
  - arena/: arena-specific helpers.
  - combat/: damage contracts, shot results and weapon behavior.
  - network/: ENet connection lifecycle and feature-specific network adapters.
  - character/: Character actor composition and Character-owned gameplay components.
  - player/: Player participant identity and control/view adapters that remain distinct from the Character actor.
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

### Class responsibility, encapsulation and naming

Class role is not the same as runtime form. A Godot Node may also be an Adapter, View, actor facade or Coordinator. Classify the primary responsibility first; record the Godot/network/presentation boundary separately.

| Role | Responsibility | Naming rule |
|---|---|---|
| Domain object / state owner | Owns coherent state and its invariants | Use the domain name (Inventory, Health, MatchRoster) |
| Service / operation | Performs one cohesive operation not naturally owned by a single state owner | Prefer a concrete name (DamageCalculator, ItemUseService); never use Service as a catch-all |
| Coordinator | Drives a multi-step workflow across owners, with explicit order and failure handling | ...Coordinator |
| Manager | Owns a collection's lifecycle and registry operations (create/register/lookup/release) | ...Manager; not a generic workflow owner |
| Adapter | Translates between a feature and an external boundary such as Godot, ENet or RPC | Name the boundary/capability (CharacterPhysicsAdapter, CombatNetwork) |
| View | Displays or projects state without deciding gameplay rules | ...View, MatchHud |
| Actor/subsystem facade | Stable entry point and composition boundary for one cohesive actor/subsystem | Existing ...Controller names are valid here; do not use Controller as a synonym for every coordinator |
| Composition root | Creates objects and wires dependencies/lifetimes | Main or the owning scene root |

Definition, Runtime, Command, Result, Event and Snapshot are semantic data/contract roles, not mandatory suffixes. Use them only when the type actually represents authored configuration, live instance state, request data, operation outcome, a completed fact or a read/transport projection respectively. A Snapshot/projection must not become a second source of truth.

- Use Action and Service only when they mean distinct roles. For new code, do not use Action as an interchangeable synonym for Service; prefer a concrete operation name, and use Service only when it adds clarity. Do not rename existing types only to normalize suffixes.
- Each mutable fact has exactly one authoritative owner. Protect it behind narrow commands/queries; do not expose mutable collections or concrete child objects for callers to reach through.
- Consumers depend on the capability they need, not the entire implementation of another subsystem. Add interfaces only for a real substitution, testing or dependency boundary.
- Use direct calls when a known caller requests an operation from its owner. Use events/signals to notify observers after a state change; do not chain event relays to route a request to a known destination.
- Identify the source of truth for every UI/network/cache projection. If copies are necessary, define who refreshes them and how stale data is invalidated.
- Group files by feature and ownership. Add domain/, application/ or other subfolders only when they represent real boundaries, not to fill a theoretical layer. Do not create empty folders.
- Avoid redundant name stacking and generic names such as Helper, Utils, Common, Data or System when they hide responsibility. Shorten names by removing duplicated context, not meaningful distinctions. Do not impose an arbitrary character limit.
- Keep namespaces and feature paths in mind: do not repeat scope in every class name when the containing namespace already supplies it, unless the qualifier is needed to avoid ambiguity across consumers.

Before adding, splitting or moving a class, identify its primary responsibility, authoritative state, allowed dependencies, public contract, lifecycle owner, file path and validation. The detailed design process and required class map are defined in [WORKFLOW.md](WORKFLOW.md#5-detailed-design-and-class-boundaries).


## Scene ownership and dependencies

- Keep a scene's internal node references inside the script that owns that scene. A script may use GetNode in _Ready for required children that are part of its own scene.
- Do not make a child component discover its owner through GetParent, or reach sideways/upward through hard-coded paths to find another component.
- Let the high-level scene root act as the composition point: it obtains its own child references and passes required dependencies through explicit initialization methods or exported references.
- Use signals for notifications about completed events/state changes. Use direct method calls when one component asks another to perform an action.
- Keep gameplay state separate from presentation. Health owns health values and emits changes; the player root coordinates UI/VFX responses and owns player removal.
- Use _Ready for child-node access after the scene tree is assembled. Use input callbacks for event-driven input and _PhysicsProcess for continuous movement/physics updates.
- Keep components focused; do not add a generic framework or a node for every small helper.

## Short-lived weapon effects

- Hitscan collision and damage stay independent from presentation effects.
- Use scene-authored light, polygon, line and audio nodes where designers need direct tuning.
- Keep the RayCast2D as the only source of hit detection; visual tracers never determine collision.
- Play a short positional shot sound and flash the muzzle light on each shot.
- Return a shot result from the usable-item contract so the caller can distinguish rejected use, a miss and a hit.
- Pass damage as a context value containing amount, source, hit position and hit normal.
- Emit local C# events for shot results and received damage when another component needs to react; do not add a global event bus.
- Show impact feedback for every collision; distinguish environment sparks from character hit feedback when their visual designs diverge.
- Use short tweens, kill an existing tween before replaying its nodes, preserve scene-authored base colors, and hide one-shot visuals after the fade.
- Keep the effect lightweight; do not add a particle framework for a single prototype pistol.

## Input and scene ownership
Define input actions in Project Settings or project.godot; keep action names consistent and trace references before renaming. Keep scene composition/wiring in scenes or composition scripts and place gameplay rules with the feature that owns them. Avoid global autoloads unless a true project-wide lifetime is required.

## Import and generated files
Godot imports source assets and writes generated cache under .godot/. Keep original source assets in version control when licensing permits. Commit .uid and .import metadata when they are part of the authored project's resource-reference workflow.

## Editor integration
Open the repository root in Godot and VS Code. Do not commit machine-specific absolute paths. Configure local executable paths in user-level settings or environment variables.

## Map authoring
See [MAP-AUTHORING.md](MAP-AUTHORING.md) for the reusable Bomb Site scene, its Inspector properties and the map container convention.
