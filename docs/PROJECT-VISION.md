# Project Vision — OnlineGame

- **Status:** Draft — core product direction is confirmed; detailed rules and tuning remain exploratory
- **Owner:** Project owner
- **Last updated:** 2026-12-17
- **Genre:** 2D top-down tactical shooter
- **Primary reference:** Counter-Strike
- **Engine:** Godot 4.7.2 .NET / C# / .NET 10

## One-line vision

Create a readable, skill-driven 2D tactical shooter where positioning, aim, information and teamwork decide short, high-stakes encounters.

Counter-Strike is a reference for tactical structure, not a requirement to reproduce every system or asset.

## Confirmed product direction

These are owner-confirmed decisions, not open questions:

| Decision | Direction |
|---|---|
| Presentation | 2D top-down |
| Main mode | 2v2 bomb plant / defuse |
| Match size | Maximum 4 players: 2 attackers versus 2 defenders |
| Online intent | Players should eventually be able to play together online |
| Player appearance | Simple circular bodies; teammate and enemy colors distinguish teams |
| Economy | Inspired by Counter-Strike; values and buy rules are not set |
| Weapon roster | Pistol, dagger, light rifle, heavy rifle and sniper |
| Excluded weapons | No shotgun, SMG or grenade in the planned roster |

### Round outcome

- Attackers win by eliminating all defenders before the bomb is planted, or by planting the bomb and allowing it to detonate.
- Defenders win by eliminating all attackers before the bomb is planted, or by defusing the planted bomb.
- After the bomb is planted, eliminating the opposing team alone does not automatically end the round. The bomb objective still decides the outcome.

### Intended player controls and combat

- WASD movement is relative to the player's facing direction.
- Horizontal mouse movement rotates the player; the attached camera rotates with the player.
- The current prototype keeps the player below viewport center with a fixed upward camera offset.
- Firing follows the player's facing direction. Vertical aiming is not part of the current control prototype.
- Fast and slow movement are intended to differ in noise and tactical exposure.
- ADS and hip-fire are intended aiming states.
- Lean is intended to keep the circular body shape while shifting the weapon visual sideways and slightly offsetting the camera. Firing origin should follow the weapon visual.
- Dropping and throwing items are candidate interactions for later implementation.

### Visibility direction

- Daytime vision is intended to use a wider field of view (approximately 180 degrees) and longer range.
- Nighttime vision is intended to use a narrower angle and shorter range.
- Solid obstacles block line of sight.
- Exact angles, distances, lighting and interaction with cover remain to be tuned.

These are product directions. They are not claims that the systems above are implemented.

## Intended player experience

Players should:
- Read the arena and anticipate threats.
- Use positioning, movement, aim and timing rather than button-mashing.
- Coordinate with one teammate to control space and complete or deny the objective.
- Understand shots, hits, damage and round outcomes quickly.
- See meaningful tactical differences between weapons without needing a large roster.

## Prototype objective

Prove that a small arena can create readable, tense and repeatable tactical encounters before investing in production-scale infrastructure or content.

The first local combat slice is deliberately smaller than the final 2v2 mode:
1. Move and turn a circular player in a compact test arena.
2. Fire one basic pistol using a simple hitscan check.
3. Damage a test target and show its remaining health.
4. Remove the target when health reaches zero.
5. Verify that solid arena obstacles block shots.

This local slice is a gameplay test only. It does not implement a match, teams, bomb objective or network session.

## Current prototype controls

The active prototype branch is testing:
- WASD: move relative to facing.
- Mouse horizontal movement: rotate player and camera.
- Escape: release mouse; click: capture mouse again.
- Left mouse button: fire the test pistol while the mouse is captured.

Values used by this prototype are temporary test values, not balance decisions.

## Product principles

1. **Gameplay before infrastructure:** prove the combat loop before investing in online systems.
2. **Readable over realistic:** aim, threats, cover, hits and outcomes must be understandable in 2D.
3. **Skill expression:** positioning, timing, aim and information should matter.
4. **Small vertical slices:** each increment should be playable and answer a concrete question.
5. **Evidence over assumptions:** use playtests and observable criteria.
6. **Simple until complexity is earned:** avoid speculative architecture and systems.

## Scope boundaries

### Current local prototype

- One compact editor-authored test arena.
- Local movement, facing and camera behavior.
- One test pistol, hit detection, damage and target elimination.
- Static arena geometry blocks movement and shots.

### Later product capabilities

- Two teams of two, team assignment and spawn rules.
- Bomb pickup/plant/defuse, round timer and round transitions.
- Full weapon handling, ammo, reload, recoil, accuracy and tuning.
- Economy and buy phase.
- Fast/slow movement noise, ADS/hip-fire, lean and item interactions.
- Day/night visibility and field-of-view rules.
- Online sessions for up to four players.

### Deliberately outside the current prototype

- Network transport, server/client authority selection, replication, prediction, matchmaking and production backend.
- Ranked matchmaking, progression, cosmetics and monetization.
- Dedicated-server operations and anti-cheat.
- Multiple polished maps or a full Counter-Strike feature set.

Radmin VPN may be used later as a convenient virtual-LAN environment for friend playtests. It is not the game's transport layer and does not decide network architecture.

## Open decisions

The following remain unresolved and must not be silently assumed:

1. Network topology, transport, server authority, replication and latency strategy.
2. Lobby/session creation and how players join a 2v2 match.
3. Round timer, bomb timer, plant duration and defuse duration.
4. Weapon damage, rate of fire, accuracy, recoil, ammo and reload values.
5. Exact fast/slow movement speeds, noise rules, ADS/hip-fire and lean tuning.
6. Exact day/night visibility values and how visibility interacts with smoke or other future effects.
7. Team assignment, spawn locations and map layout rules.

## Success signals

The prototype should eventually demonstrate:
- Players can understand where they are facing and what they can hit.
- Cover and positioning can change the result of an encounter.
- Hits and eliminations are immediately readable.
- Teamwork and the bomb objective create decisions beyond simple elimination.
- Players want to replay and improve.
