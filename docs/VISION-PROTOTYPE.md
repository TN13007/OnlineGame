# Vision Module

This is a standalone composition of the Vision module against the existing TestArena. It does not start a network session and does not integrate with the production Player scene.

## Responsibility boundaries

- `VisionProfile` (`resources/vision/default.tres`) is data only: vision radius, field-of-view angle, ray count, physics occluder mask and presentation colors. The profile validates itself before use.
- `VisionObserverState` is the input contract. The scene composition root supplies world position, world facing direction and an optional physics body to exclude from queries. Vision does not find or control the actor.
- `VisionOccluderSource` borrows the map root and reads its existing PhysicsBody2D / CollisionShape2D data. It does not create or change map collision objects.
- `VisibilityPolygonCalculator` calculates a world-space polygon from physics raycasts and corner samples. It has no Player, Map, profile-resource or renderer ownership.
- `VisionController` coordinates inputs, map data and calculation. It stores the latest `VisionFrame`, publishes `FrameUpdated` and exposes `IsPointVisible(worldPosition)`.
- `VisibilityRenderer` consumes the shared frame and converts world coordinates into its own local Polygon2D coordinates.
- `VisionPrototypeComposition` is only the composition root for this standalone test. Production integration should supply data from existing actor/map owners rather than cloning their responsibilities.

## Data flow

```text
Actor owner ── VisionObserverState ─┐
Map root ───── VisionOccluderSource ├─ VisionController ── VisionFrame
Profile .tres ──────────────────────┘                         ├─ VisibilityRenderer
                                                              └─ other local consumers
```

Consumers can subscribe to `FrameUpdated(VisionFrame)`, read `CurrentFrame`, or call `IsPointVisible`. These paths share the same calculated frame; consumers should not run a second visibility calculation. The event is local and synchronous, not an event bus or network message. Subscribers must unsubscribe when their own lifetime ends.

## Map contract

- The map remains the owner of its PhysicsBody2D and CollisionShape2D nodes.
- Solid blockers use the existing physics layer 1 plus the new layer 2 named `VisionOccluder`; in the authored TestArena this is `collision_layer = 3`. Do not replace layer 1 with layer 2.
- Player bodies remain on layer 1. The Vision profile queries layer 2 and passes the current observer body as an exclusion.
- The PhysicsDirectSpaceState2D raycast is the source of truth for the nearest obstruction. The map reader supplies only additional supported shape corners to refine the polygon boundary.
- RectangleShape2D and ConvexPolygonShape2D provide corner samples. Other selected shapes still block raycasts but do not currently contribute corner samples.
- Body/shape transforms and collision-layer membership are read live. After adding/removing a collider or changing its shape type/dimensions, the map owner must call `VisionController.RefreshMapGeometry()`. No second map registry or collision database is maintained.

## Run

Open `res://scenes/tests/vision_prototype.tscn` in Godot 4.7.2 .NET and run it.

- WASD moves the local observer.
- Mouse controls facing.
- Default profile: 650 world units, 180 degrees, 128 base rays.

Focused tests:

```powershell
godot --headless --path . res://scenes/tests/vision_polygon_test.tscn
godot --headless --path . res://scenes/tests/vision_module_integration_test.tscn
```

The first test checks dedicated layer filtering, transform updates, explicit map refresh, wall occlusion and an open sightline. The second checks profile validation/replacement, observer input, event and query output, plus rendering when the renderer has a non-zero transform. CI also captures a rendered screenshot; it is not a substitute for manual visual acceptance in Godot.

## Lifecycle and current limits

- Initialize Vision only after the controller, map and renderer are in the scene tree and share a World2D.
- The composition root owns event subscription and unsubscribes on exit. Vision releases borrowed map references and clears its current frame on exit.
- Dynamic body transforms and layer changes are reflected each physics tick. Collider membership and local shape geometry require explicit refresh after map-owned edits.
- The algorithm currently adds corner samples only for rectangles and convex polygons. Raycasts still respect other collision shapes, but curved/concave shapes may have a less precise polygon edge.
- This is local presentation and a local geometry query only. It does not filter server replication, authorize hidden-target actions or alter the host-authoritative networking contract. Competitive visibility authority needs a separate server-side design.
- It recalculates each physics frame. Performance at full player count has not yet been benchmarked; optimize update frequency or allocation only after profiling.
