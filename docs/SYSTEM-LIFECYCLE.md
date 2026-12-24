## Local Vision runtime — Issue #62 / PR #64

- `VisionMapSettings` is authored under the map root and selects the map's `VisionProfile`. The map owns its collider geometry; Vision borrows the map root and never changes its collision objects.
- `Main` reads and validates the map profile before Match start, then initializes one `LocalVisionAdapter` for this process's game viewport. The adapter may apply a new profile for the same map on a later Match.
- `PlayerLocalViewAdapter` remains the camera owner. It emits `CameraActiveChanged` only when its Camera2D toggles. PlayerController forwards the event; MatchAvatarManager subscribes/unsubscribes with Avatar registration and forwards the active Player camera to Main.
- `LocalVisionAdapter` borrows the active PlayerAim, actor body and map root. It owns one VisionController/VisibilityRenderer pair for the viewport and updates the neutral `VisionObserverState` from PlayerAim. It does not own Player, camera, map, Avatar lookup or Avatar lifetime.
- Because each process has one active game camera, there is one map-geometry cache and one visibility renderer per process, not one copy per replicated Avatar. Switching to a Spectator/eliminated-player target replaces the observer; camera deactivation or Avatar removal clears the observer and polygons.
- MatchAvatarManager remains the only Avatar registry/lifetime owner. Main remains the composition root and only routes the manager's camera event into LocalVisionAdapter.
- This runtime is local presentation only. MultiplayerSynchronizer continues replicating Player transforms to connected peers; the overlay is not server authority and does not hide replicated information. Host-side visibility filtering requires a separate network design and acceptance matrix.
