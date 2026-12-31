# Map Authoring

This guide covers the map-authored pieces of Bomb Mode. Bomb gameplay rules live in the Bomb feature package; maps supply geometry and spawn placement.

## Add Bomb Sites

1. Open the arena scene (currently `scenes/arena/test_arena.tscn`).
2. Keep every site instance under the arena's `BombSites` Node2D container.
3. Instance `res://scenes/modes/bomb/bomb_site.tscn` under that container.
4. Set a unique, non-empty `SiteId` such as `A` or `B`.
5. Position the root and edit its `SiteShape` resource. The default is a 220 × 220 RectangleShape2D; each scene instance owns its local shape resource.

`BombSiteArea` is an Area2D, not a wall. It does not block movement. Its collision mask must include the Player physics body's collision layer (layer 1 in the current Character scene). `ContainsBody` reports only the current physics overlap; Bomb Mode separately decides whether the body belongs to an eligible Attacker.

## Author the Bomb spawn and world object

Every Bomb Mode arena must contain exactly one `Marker2D` named `BombSpawnPoint` directly under the arena root. At each Combat start the Host creates one unclaimed Bomb in Dropped state at that marker. There is no random initial carrier or fallback position.

Instance `res://scenes/modes/bomb/bomb_world_object.tscn` once under the arena root as `BombWorldObject`. The current scene contains the C4 Sprite, status Label, PickupArea and DefuseArea. Its CircleShape2D defaults are:

- PickupArea radius: **28 px**.
- DefuseArea radius: **80 px**.

These radii are authored on the CollisionShape2D resources in `bomb_world_object.tscn`, not exported properties on `BombMode`. Change those scene resources when adjusting the shared defaults. Both Areas use collision mask 1 in the current Player setup.

## Runtime ownership and authority

- `BombSiteArea` and `BombWorldObject` report raw physics overlaps only. They do not resolve Team, role, Player identity or objective transitions.
- `BombWorldObject.PickupCandidateDetected` emits a raw Node2D overlap candidate. The selected `BombMode` resolves it to a registered Match Character and validates the Host-side pickup conditions.
- `BombEntity` owns the canonical phase, carrier, position, plant/defuse progress and fuse clocks. It has no Character, Match, Round, Godot or Network dependency.
- `RoundController` owns only the generic `IRoundMode` contract. It begins/ticks/ends the selected Mode and commits a valid `RoundResultReady`; BombMode advances BombEntity, owns Bomb's Combat time limit and resolves Bomb-specific outcomes.
- `BombMode` validates role, alive/connected/forfeiture, Inventory capacity, site/range and held-Interact facts, then submits small commands to the Entity. It projects Entity state into BombWorldObject and CharacterInventory.
- `BombNetwork` validates sender PeerId, Match epoch and active Bomb Round index, then forwards accepted Bomb-specific intent to BombMode. Clients never decide pickup, site occupancy, defuse range or winners.
- Client Bomb scenes are presentation-only. Host PickupArea monitors only while Dropped; Host DefuseArea monitors only while Planted/Defusing. Both are inactive on clients.

## Controls and gameplay

- **E — Interact:** hold to plant or defuse.
- **1 — Primary:** select the primary weapon.
- **2 — Bomb:** select the Bomb slot while carrying it.
- **G — Drop:** drop the carried Bomb at the Host-authoritative Player position, only while slot 2 is selected. There is no throw velocity.
- Any living, connected, non-forfeited Attacker automatically picks up a Dropped Bomb by entering PickupArea. The previous carrier cannot immediately pick it up again until leaving the Area.
- Planting requires the current Attacker carrier to stand still inside any valid Bomb Site and hold E for **3 seconds** by default. The selected slot does not matter and switching slots does not interrupt the plant. Movement, leaving all valid sites, releasing E, death or disconnect cancels and resets progress.
- A living, connected Defender inside DefuseArea holds E for **5 seconds** by default. Only one Defender can own progress at a time. Releasing E, leaving range, death or disconnect cancels and resets progress to zero; another Defender starts from zero.
- After a successful plant, the **40-second** default fuse runs and the Round clock stops. Defuse wins if it completes on the same simulation step as the fuse deadline.

The default unplanted Round clock is **100 seconds**, unless the Room supplies an override. Plant, defuse and fuse durations are configurable in `BombEntityRules`; defaults are not hard-coded into the transition algorithm. BombMode clears a stale held-Interact state after `InteractionTimeoutSeconds` (default **0.35 seconds**) if client heartbeats stop arriving.

Weapon drop/throw, buy-economy implementation, final audio playback and visual polish are outside the current Bomb gameplay refactor.


## Vision occluders

- Solid map blockers keep the existing physics layer 1 and also belong to physics layer 2, named `VisionOccluder` in Project Settings. In authored map scenes this is `collision_layer = 3` (bits 1 + 2); do not replace layer 1 with layer 2.
- Player bodies remain on layer 1 only. Vision queries use the VisionOccluder mask and exclude the current observer body; movement and combat queries continue using their existing masks.
- Vision reads the map's existing `PhysicsBody2D` / `CollisionShape2D` nodes. It does not author a second collision map and does not change a body's collision settings.
- Rectangle and convex-polygon shapes provide corner samples. Physics raycasts remain the source of truth for actual obstruction; unsupported shapes can still block a ray but do not currently add corner samples.
- Moving or rotating a cached body is read from its current transform. After adding/removing a collider or changing its shape geometry, the map/composition owner must call `VisionController.RefreshMapGeometry()`. Collision-layer changes are read live.


## Configure map Vision

Each arena owns a `VisionSettings` child with the `VisionMapSettings` script and one assigned `VisionProfile` Resource.

1. Create or duplicate a `.tres` resource based on `VisionProfile`.
2. Tune `VisionRadius`, `FieldOfViewDegrees`, `RayCount`, `OccluderCollisionMask` and the presentation colors in the Inspector.
3. Assign that Resource to `TestArena/VisionSettings.Profile` (or the corresponding map-root child in another arena).

Use the Resource to describe the map's visibility rules. For example, an outdoor map can use a longer radius and a 180-degree field of view, while a dark map can use a shorter radius and a narrower field of view. These are authored values, not branches on a map name in runtime code.

The selected profile is validated before a Match starts. A missing or invalid profile must reject Match start rather than silently fall back to a global default. The profile changes Vision calculation and its local presentation only; it does not change projectile collision or network replication.
