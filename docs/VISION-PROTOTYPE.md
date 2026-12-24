# Vision Prototype

This is a standalone visual and physics prototype for VISION-01. It instances the existing TestArena and does not start a network session.

## Run

Open scenes/tests/vision_prototype.tscn in Godot 4.7.2 .NET and run the scene.

- WASD moves the local observer.
- The mouse controls the observer's facing direction.
- The initial field of view is 180 degrees.
- Vision radius, field-of-view angle, ray count and the physics collision mask are exported on the Visibility node.

The darkness outside the visible polygon is drawn with an inverted Polygon2D. Visibility uses PhysicsDirectSpaceState2D raycasts against physics bodies. Additional rays are cast around RectangleShape2D and ConvexPolygonShape2D vertices to preserve sharp wall corners.

## Automated test

Run:

~~~powershell
godot --headless --path . res://scenes/tests/vision_polygon_test.tscn
~~~

The focused test checks that a forward ray stops at the near face of a rectangle wall, an unobstructed 30-degree ray reaches the configured radius, and the result remains inside the 180-degree field. CI also captures a rendered Vision Prototype screenshot and checks that both polygons are active.

## Current limitations

- This is local presentation only. It does not integrate into the networked Player scene.
- It does not prevent the server from sending hidden enemy information to a client. Network information authority must be addressed separately before this becomes competitive gameplay.
- Obstacle vertices are collected once when the view enters the scene. The prototype assumes static map geometry.
- Rectangle and convex-polygon shapes provide precise corner samples. Other physics shapes can block rays, but do not yet contribute corner samples.
- Day/night profiles, persistent fog-of-war and minimap behavior are not included.
