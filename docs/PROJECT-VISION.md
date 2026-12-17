# Project Vision — OnlineGame

- **Status:** Draft — exploration, not a locked specification
- **Owner:** Project owner
- **Last updated:** 2026-12-17
- **Genre direction:** 2D online multiplayer shooter, inspired by Counter-Strike
- **Engine:** Godot 4.7.2 .NET / C#

## One-line vision

Create a small 2D online shooter prototype for up to four players. Players control simple circular characters and shoot one another in compact arenas. Counter-Strike is an inspiration for tactical combat, but the prototype may explore multiple game modes rather than committing to a single mode.

This is a direction to explore, not a claim that the prototype already has these systems.

## Intended player experience

The intended experience is built around:
- Reading the arena and anticipating opponents.
- Positioning, movement, aim and timing mattering more than button-mashing.
- Weapons having distinct tactical roles and meaningful trade-offs.
- Team coordination and objective pressure creating decisions beyond simply eliminating opponents.
- Short, understandable combat encounters where mistakes and successful plays have clear consequences.

The camera is confirmed as top-down. The pace, match format and level of simulation remain open decisions. The player representation is intentionally minimal: circles stand in for players so movement, aiming, shooting and multiplayer behavior can be tested before investing in character art. Use two clear color roles to distinguish friendly players from opponents; in Free-for-all, the local player is distinguished from all other players, while in 2v2 teammates share the friendly role.

## Inspiration and boundaries

Counter-Strike is a reference for tactical structure and combat tension, not a requirement to reproduce every system or asset.

Potential reference areas:
- Team-based competitive encounters.
- Round-based match flow.
- Weapon identity and tactical shooting.
- Map control, sightlines, cover and positioning.
- Economy and equipment decisions.
- Objective-driven victory conditions.

Do not assume all of these belong in the first prototype. Select features by whether they help prove the core 2D combat experience.

## Prototype objective

The prototype should answer one central question:

**Can a small 2D arena produce readable, tense and skill-driven tactical encounters that are fun to play repeatedly?**

A first playable slice should be small enough to build and test quickly, but complete enough to evaluate the intended player experience. It should not become a collection of disconnected movement, weapon or networking demos.

Candidate ingredients for that slice:
- A compact top-down arena with obstacles that block visibility.
- Circular players with clear friendly/opponent colors.
- Player movement and aiming.
- Picking up at least one weapon, firing it and reloading it.
- A clear hit/damage/elimination feedback loop.
- Online opponents sufficient to create tactical pressure.
- A clear encounter start and end condition.

These are candidate ingredients, not yet an approved implementation scope. The confirmed target is an online session supporting up to four human players. The first playable slice is expected to exercise online multiplayer, not only local combat. The first mode and whether it uses Free-for-all or 2v2 remain open.

## Product principles

1. **Gameplay before infrastructure:** prove the combat and decision loop before investing in production-scale systems.
2. **Readable over realistic:** a 2D player must understand aim direction, threats, cover, hits and outcomes quickly.
3. **Skill expression:** positioning, timing, aim and information should create meaningful decisions.
4. **Small vertical slices:** each increment should be playable and answer a concrete question.
5. **Evidence over assumptions:** use playtests and observable criteria to decide whether a feature works.
6. **Simple until complexity is earned:** avoid speculative architecture, networking layers and content pipelines.

## Scope boundaries

### In exploration
- Exact arena dimensions, movement speed and collision feel.
- Aim model: mouse-directed, movement-relative or another scheme.
- Round structure and match objective.
- Team size and local test setup.
- Detailed online session flow, connection method and networking authority model.
- Weapon handling, recoil, spread, reload and equipment depth.
- Economy and buy phase.
- Exact friendly/opponent colors and map scale.
- How much of the map is visible at once and the detailed visibility/lighting implementation.

### Not assumed for the first prototype
- Ranked matchmaking, skill rating or competitive seasons.
- Dedicated servers or production-scale matchmaking unless later required.
- Accounts, progression, cosmetics or monetization.
- Dedicated server operations, anti-cheat or production-scale backend.
- Large weapon roster or many maps.
- Full Counter-Strike feature parity.

## Success signals

The prototype should eventually be evaluated through play, not feature count:
- Players can understand where they are aiming and what hit them.
- Positioning and timing can change the outcome of an encounter.
- Weapons feel meaningfully different if multiple weapons are included.
- A complete match/encounter has a clear beginning, stakes and conclusion.
- Players want to replay and improve rather than merely inspect the mechanics.

Specific metrics and acceptance thresholds will be defined after the first playable scope is agreed.

## Open product decisions

These decisions materially affect the first slice and must not be silently assumed:

1. **First game mode:** should Free-for-all or 2v2 be implemented first? The other remains a later mode.
2. **Connection flow:** how should players join a session (for example, room code, lobby browser or direct invite)?
3. **Combat controls:** what exact inputs should control movement, aiming, firing, weapon pickup and reload?
4. **Combat feel:** what movement speed, weapon behavior and time-to-kill should the first weapon use?
5. **Visibility rules:** should visibility be a circular radius around each player, line-of-sight visibility, or another simple rule for the first slice?
6. **itch.io delivery:** browser build or downloadable desktop build first?

Record accepted answers in this document or a decision record, then update the feature catalog and relevant Issues.
