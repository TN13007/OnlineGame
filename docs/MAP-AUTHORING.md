# Map Authoring

This guide covers the reusable Bomb planting region. It is deliberately independent from art assets.

## Add a Bomb Site

1. Open the map scene (for example, `scenes/arena/test_arena.tscn`).
2. Keep site instances under the map's `BombSites` Node2D container.
3. Drag `res://scenes/modes/bomb/bomb_site.tscn` from the FileSystem dock into `BombSites`.
4. Select the instance root and set its `SiteId` to a unique, stable value such as `A` or `B`.
5. Move the root to the desired location.
6. Expand `SiteShape` in the Inspector and edit its shape resource to fit the area. The default is a 220 × 220 RectangleShape2D. The resource is local to each scene instance, so resizing one site does not resize the others.

The site can use any Godot `Shape2D` resource supported by `CollisionShape2D`; it is not restricted to a rectangle. Keep the `CollisionShape2D` child in place because the scene script binds `SiteShape` to it.

## Runtime contract

- The scene root is an `Area2D`, not a solid wall. It does not block Player movement.
- Its collision mask detects the Player body's current collision layer (layer 1 in the existing Player scene). If the Player collision layer changes, update the Bomb Site scene mask with it.
- `BombSiteArea.ContainsPlayer(player)` reports the current physics overlap. The future Bomb Host adapter must call it on the Host and use that result to populate `BombActorSnapshot.IsInsideBombSite`. Never accept a site ID or inside/outside flag from a client RPC.
- `SiteId` is map/editor identity for authoring, diagnostics and future objective presentation. Use unique, non-empty IDs within one map.
- This scene contains no sprite, mesh, particles, sound or other final art. Add/replace presentation as child nodes later; keep the detection shape separate from visual geometry.

The reusable scene and test-arena instances establish the map-authoring contract. They do not by themselves make Bomb Mode playable; Interact input, Host objective orchestration, networking and objective presentation are separate integration work.
