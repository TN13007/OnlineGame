# Vision Module

This is a standalone composition of the Vision module against the existing TestArena. It does not start a network session or attach Vision to production Player instances.

## Responsibility boundaries

- `VisionProfile` (`resources/vision/default.tres`) is data only: vision radius, field-of-view angle, ray count, physics occluder mask and presentation colors. The profile validates itself before use.
- `VisionObserverState` is the input contract. The composition root supplies world position, world facing direction and an optional actor physics body to exclude. Vision does not find, move or control the actor.
- `VisionOccluderSource` borrows the map root and reads its existing PhysicsBody2D / CollisionShape2D data. It does not create or change map collision objects.
- `VisibilityPolygonCalculator` calculates a world-space polygon from physics raycasts and corner samples. It has no Player, Map, profile-resource or renderer ownership.
- `VisionController` coordinates inputs, map data and calculation. It stores the latest `VisionFrame`, publishes `FrameUpdated` and exposes `IsPointVisible(worldPosition)`.
- `VisibilityRenderer` consumes the shared frame and converts world coordinates into its own local Polygon2D coordinates.
- `VisionPrototypeComposition` is only the composition root for this standalone test. It resolves the observer actor and its existing `CharacterAim` node, then passes a source-neutral `VisionObserverState` to Vision.

## Player structure contract

The current Character scene has this relevant hierarchy:

```text
CharacterController : CharacterBody2D
└── Equipment : PlayerEquipment
    └── AimOrigin : CharacterAim
```

- The composition root resolves the actor root as the observer body and resolves `Equipment/AimOrigin` relative to that actor.
- It obtains world origin and facing from `CharacterAim.GetOrigin()` / `CharacterAim.GetDirection()`. It does not derive a second aim direction from Player rotation.
- The observer body is borrowed only as the optional raycast exclusion. Player identity and Character lifetime remain owned by `MatchCharacterManager`.
- The standalone test actor uses the same `Equipment/AimOrigin` child and actual `CharacterAim` adapter, so the prototype exercises the current Player aim contract.
- Production integration remains separate: the production composition root must resolve each current Character and supply these values. Vision does not locate Characters, own Player nodes or change Player replication.

## Data flow

```text
Player / actor owner
  └── Equipment/AimOrigin : CharacterAim
        └── GetOrigin() + GetDirection()
              └── VisionObserverState
Map root ── VisionOccluderSource ─┐
Profile .tres ────────────────────┼─ VisionController ── VisionFrame
                                 ├─ VisibilityRenderer
                                 └─ other local consumers
```

Consumers can subscribe to `FrameUpdated(VisionFrame)`, read `CurrentFrame`, or call `IsPointVisible`. These paths share the same calculated frame; consumers should not run a second visibility calculation. The event is local and synchronous, not an event bus or network message. Subscribers must unsubscribe when their own lifetime ends.

## Map contract

- The map remains the owner of its PhysicsBody2D and CollisionShape2D nodes.
- Solid blockers use the existing physics layer 1 plus the new layer 2 named `VisionOccluder`; in the authored TestArena this is `collision_layer = 3`. Do not replace layer 1 with layer 2.
- Player bodies remain on layer 1. The Vision profile queries layer 2; the actor root is still supplied as the optional exclusion.
- The PhysicsDirectSpaceState2D raycast is the source of truth for the nearest obstruction. The map reader supplies only additional supported shape corners to refine the polygon boundary.
- RectangleShape2D and ConvexPolygonShape2D provide corner samples. Other selected shapes still block raycasts but do not currently contribute corner samples.
- Body/shape transforms and collision-layer membership are read live. After adding/removing a collider or changing its shape type/dimensions, the map owner must call `VisionController.RefreshMapGeometry()`. No second map registry or collision database is maintained.

## Run

Open `res://scenes/tests/vision_prototype.tscn` in Godot 4.7.2 .NET and run it.

- WASD moves the local observer.
- Mouse controls the observer root; `Equipment/AimOrigin` inherits that transform and supplies Vision's aim data through `CharacterAim`.
- Default profile: 650 world units, 180 degrees, 128 base rays.

Focused tests:

```powershell
godot --headless --path . res://scenes/tests/vision_polygon_test.tscn
godot --headless --path . res://scenes/tests/vision_module_integration_test.tscn
```

The first test checks layer filtering, wall occlusion, translation/rotation, shape-size cache behavior, explicit add/remove refresh, and an open sightline. The second checks profile validation/replacement, observer input, event/query output and renderer world/local coordinates. The rendered Vision smoke also starts the standalone scene with the current CharacterAim node path; CI screenshots are not a substitute for manual visual acceptance in Godot.

## Lifecycle and current limits

- Initialize Vision only after the controller, map and renderer are in the scene tree and share a World2D.
- The composition root owns event subscription and unsubscribes on exit. Vision releases borrowed map references and clears its current frame on exit.
- Dynamic body transforms and layer changes are reflected each physics tick. Collider membership and local shape geometry require explicit refresh after map-owned edits.
- The algorithm currently adds corner samples only for rectangles and convex polygons. Raycasts still respect other collision shapes, but curved/concave shapes may have a less precise polygon edge.
- This is local presentation and a local geometry query only. It does not filter server replication, authorize hidden-target actions or alter the host-authoritative networking contract. Competitive visibility authority needs a separate server-side design.
- It recalculates each physics frame. The renderer no longer clones the frame polygon before projecting it; full-player-count performance is not benchmarked.
