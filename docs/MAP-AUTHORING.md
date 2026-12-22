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
- `BombSiteArea.ContainsPlayer(player)` reports the current physics overlap. The Host's `BombModeController` uses that fact to populate `BombActorSnapshot.IsInsideBombSite`. Never accept a site ID or inside/outside flag from a client RPC.
- `SiteId` is map/editor identity for authoring and diagnostics. IDs must be unique and non-empty within one map.
- The Host resolves pickup overlap and defuse range using exported `PickupRadiusPixels` (default 28) and `DefuseRadiusPixels` (default 80) on `BombModeController`. Tune those separately from the visual art.
- The objective marker under `BombObjectivePresentation` is a placeholder. Replace its child presentation nodes with sprites, meshes, VFX or audio later; do not couple those assets to the site detection shape.

## Play controls

- Hold **E** to Interact. The client sends only held/released intent; the Host resolves the Player, role, alive/connected state, site overlap and distance.
- Planting requires the carrier to stand still inside any valid Bomb Site. Releasing E, moving, dying, disconnecting or leaving all valid sites cancels plant progress.
- Defenders hold E near the planted marker to defuse. The Host only accepts one defuser at a time.
- If an interaction packet stops arriving, the Host clears held state after the configurable `InteractionTimeoutSeconds` (default 0.35s). This avoids a lost release packet leaving the key logically held.

The Bomb objective is now connected to the Match/Round lifecycle and has an asset-free placeholder. Final art, manual Godot Editor map acceptance and multi-instance gameplay acceptance remain separate gates.


## Bomb spawn point

Every Bomb Mode map must contain exactly one `Marker2D` named `BombSpawnPoint` under the Arena root. It defines the initial world position for the unclaimed Bomb at every Combat start. Missing the marker makes the map invalid; runtime code does not calculate a fallback position.
