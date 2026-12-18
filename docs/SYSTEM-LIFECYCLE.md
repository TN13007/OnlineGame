# System Lifecycle Design

This document defines how to design and implement the lifecycle of systems in OnlineGame. It complements the end-to-end process in [WORKFLOW.md](WORKFLOW.md); it does not create a second development workflow.

## When this is required

Create or update a lifecycle design before implementing a meaningful change that introduces or changes:
- A system, scene-level coordinator or long-lived gameplay object.
- Resource ownership, initialization order or shutdown behavior.
- Signal/event subscriptions, timers, tasks, callbacks or other work that can outlive a caller.
- Network sessions, connections, spawned objects or reconnect/disconnect behavior.
- Save/load, scene transitions, pause/resume or other start/stop boundaries.

A small stateless helper or isolated calculation does not need a lifecycle document. Keep the design proportional; do not add lifecycle classes, enums or state machines unless runtime behavior needs them.

## 1. Inventory systems and responsibilities

For each affected system, record:
- **Purpose:** the behavior it owns and the boundary of that responsibility.
- **Runtime owner:** the node/object that creates, starts and disposes it.
- **Owned resources:** nodes, peers, subscriptions, timers, tasks, collections and other resources it must release.
- **External dependencies:** systems/resources it needs, and what it expects from each.
- **Public interactions:** signals, methods, messages and callbacks crossing the boundary.
- **Authority:** which peer/process is allowed to create, mutate or destroy the relevant state.

Avoid duplicate ownership. Every disposable resource must have one clear owner. A system may use a dependency without owning or disposing it.

## 2. Define lifecycle phases

For each relevant system, describe the behavior at these phases:

| Phase | Design question |
|---|---|
| Construct / Initialize | What is allocated or connected? What can fail? |
| Ready | What dependencies and invariants must hold before use? |
| Active | Which events and operations are accepted? |
| Stop / Shutdown | How is new work rejected and in-flight work handled? |
| Cleanup / Disposed | Which resources are released, and who releases them? |

Use only the phases that apply. These are design concepts, not a mandate to implement an enum or a generic lifecycle framework.

State the allowed transitions and invariants. For example, a stopped session must not accept new player spawns; a disposed object must not process callbacks that reference released resources. Specify whether Start/Stop can be called more than once and whether cleanup is idempotent.

## 3. Map dependencies and execution order

Draw or list the dependency graph between systems. For startup, initialize dependencies before dependents. For shutdown, normally stop dependents before disposing the dependencies they use.

Do not apply reverse ordering mechanically. Account for engine-managed behavior such as Godot scene-tree notifications, MultiplayerSpawner/MultiplayerSynchronizer callbacks, queued deletion, signal delivery and peer teardown. Verify the actual engine contract and current call sites before choosing an order.

For each edge, state what the dependent needs and when that dependency becomes valid or invalid. If dependencies form a cycle, resolve the ownership/coordination problem explicitly instead of hiding it with arbitrary initialization order.

## 4. Specify event and failure behavior

For each event crossing a lifecycle boundary, define:
- Who emits it and who handles it.
- Whether it may arrive during initialization or shutdown.
- Whether it may arrive more than once or out of order.
- How stale/late callbacks are ignored safely.
- What happens if initialization partially fails.
- What happens when a dependency disappears unexpectedly.

Include the relevant failure paths: startup failure, normal shutdown, remote disconnect, host/server loss, reconnect, scene exit and repeated start/stop where applicable.

Keep observed failures separate from hypotheses. A possible race or callback-order issue is a conditional risk until logs, source behavior or a reproduction establish it.

## 5. Plan implementation order

Implement in dependency order, not in the order files happen to be listed:
1. Stable data/resource contracts and lowest-level dependencies.
2. Systems that own those dependencies.
3. Coordinators that compose the systems.
4. Player-facing entry points and UI feedback.
5. Failure handling and integration/regression coverage.

This is a planning default, not a requirement to split every step into separate commits. Prefer the smallest coherent change that preserves clear ownership.

## 6. Verify the lifecycle

Choose checks for the actual boundaries changed. Consider:
- Successful initialization and readiness.
- Initialization failure and partial cleanup.
- Events received before Ready or during shutdown.
- Normal stop and cleanup.
- Repeated stop/cleanup.
- Late or duplicate callbacks.
- Disconnect/reconnect and owner loss.
- Scene exit while work or subscriptions are active.
- No leaked peer, node, subscription, timer, task or stale registry entry.

Use unit tests for deterministic state rules, integration tests for collaborating Godot nodes/resources/signals, and manual tests for actual multiplayer/network behavior. Record exact build/commit, reproduction steps, expected and observed results, logs and untested cases in [GODOT-TESTING.md](GODOT-TESTING.md) and [SESSION-LOG.md](SESSION-LOG.md) as appropriate.

## 7. Keep the design current

Update the lifecycle design when implementation changes ownership, dependencies, transitions or failure behavior. The design must describe verified implementation, not an intended architecture that code does not follow.

Use [templates/system-lifecycle.md](templates/system-lifecycle.md) for non-trivial lifecycle work. The completed design may live in an Issue/PR implementation brief or a focused architecture document when it needs to persist beyond the task.


## OnlineGame Main session lifecycle

This section records the current implementation contract for `Main`, not a generic framework.

### Ownership boundaries

| Lifetime | Owner | Created / registered | Released / unregistered |
|---|---|---|---|
| Main application | `Main` scene instance | UI references; `MultiplayerSpawner` configuration and its signals; MultiplayerAPI signals; UI button signals; reconnect and connection-timeout Timer nodes and their Timeout signals | `Main._ExitTree` disconnects application-lifetime signals; `DestroySession` stops both timers; the scene tree frees the Timer child nodes when Main is freed |
| Session | `Main` | Configured `ENetMultiplayerPeer`; assignment to `Multiplayer.MultiplayerPeer`; Player instances; Player-to-peer and peer-to-spawn-slot registry entries; Player event subscriptions | `DestroySession` stops session timers, unregisters Player events, queues Players for deletion, clears registries, detaches the MultiplayerAPI peer, releases the C# Host wrapper and closes the ENet peer |
| Connection attempt | `Main`, using an application-owned timeout Timer | A fresh ENet peer per attempt; assignment to MultiplayerAPI; active timeout | The shared `DestroySession` path stops the timeout and closes the attempt peer before retry or Cancel |

The reconnect and timeout Timer nodes are application-lifetime children, not per-session allocations. A session starts/stops their work; Main owns their node lifetime. MultiplayerAPI, MultiplayerSpawner and UI signal subscriptions are also Main-lifetime subscriptions, so they are disconnected in `_ExitTree`, not on every reconnect.

### Paired operations

- `CreateSession(peer)` accepts ownership only when Main has no session peer. Godot's MultiplayerAPI may already expose an engine-managed `OfflineMultiplayerPeer` while disconnected; that is a valid baseline, not a conflicting active session. If Main already owns a session peer, it closes the candidate and reports failure.
- Host and client paths create/configure their candidate peer first. Only a successfully configured peer is passed to `CreateSession`.
- Player registration pairs `OwnerPeerIdChanged` and `InputUpdated` subscriptions with `UnregisterPlayer`. Normal despawn, peer removal and full session teardown all use the same unregistration helper.
- `DestroySession` is safe to call when there is no active peer and may be called by Cancel, reconnect recovery or `_ExitTree`. It does not change the caller's session state or UI; those callers own their transition and feedback.

### Disconnect scopes

A remote participant disconnecting from the host and a client losing its connection to the host are different events:

- **One remote peer disconnects on the host:** Main.OnPeerDisconnected calls RoomLobby.RemovePeer(peerId). This updates only that participant and, in the current implementation, despawns that participant's Player during Match. It does not call local connection recovery, reset Round/Combat, or destroy the host's ENet session. Reconnect reservation belongs in RoomLobby membership handling; it must not become a whole-room teardown.
- **A client loses its server connection:** OnConnectionFailed, OnServerDisconnected or the connection timeout enters QueueLocalConnectionRecovery. It stops and clears that client's local replicated session state, detaches its local peer, then retries. These resets affect only the client process; they do not send a command to reset the host's authoritative room.
- **The host cancels or exits:** the host calls DestroySession to release its authoritative room, match, Players and ENet resources. This is the full host-session teardown.

QueueLocalConnectionRecovery is deliberately named for the local client path. Do not route PeerDisconnected through it.
### Shutdown order

1. A caller changes the session state to `Stopping` or `Reconnecting` before teardown. On a connection-loss signal, `QueueLocalConnectionRecovery` changes the state synchronously, stops both timers and stops Player processing before scheduling deferred cleanup. This prevents later input, peer and room callbacks from treating the disconnected peer as active.
2. `DestroySession` stops reconnect and connection-timeout timers and stops every still-valid Player before invoking session-reset callbacks.
3. Main resets `RoomLobby`, `RoundController` and `CombatNetwork` as separate cleanup steps. Each step is isolated: if an event subscriber throws, the failure is logged and later cleanup steps still run. `RoundController.ResetSession()` is local-only and does not query Multiplayer or publish an RPC.
4. Main unregisters each Player's event handlers and queues each still-valid Player for deletion independently. One failing Player cleanup does not prevent other Players from being released.
5. Main clears the Player registry.
6. Main clears its owned peer references so late callbacks cannot treat the old peer as current.
7. Main attempts to detach the peer from MultiplayerAPI.
8. Main disposes the C# `ENetConnection` wrapper captured immediately after successful peer creation, then calls `peer.Close()` in a `finally` block. Teardown must not call the `peer.Host` getter: Godot's `get_host()` requires an active peer and can return an engine error after a disconnect callback has already made it inactive. In Godot 4.7.2, `ENetMultiplayerPeer.Close()` itself flushes and destroys the underlying `ENetConnection`; do not call `Host.Destroy()` and then `peer.Close()`, because that asks the engine to destroy the same host twice.
9. Godot completes queued Player deletion. Each Player's own `_ExitTree` releases its health subscriptions and mouse capture.

The cached `ENetConnection.Dispose()` handles the C# wrapper reference behavior documented in Godot issue #98365 without querying the peer during teardown. The engine's own `close()` implementation remains responsible for destroying the native ENet host. Candidate peers whose CreateServer/CreateClient call fails have no cached Host wrapper and are closed without accessing `peer.Host`. This is deliberately different from manually calling `Host.Destroy()` before `Close()`.

### Late callback rules

- Main changes to `Reconnecting` synchronously when connection loss is queued. Deferred recovery only runs if that queued transition is still current; a late connection-success callback is ignored unless the state is `Connecting`.
- The round controller caches whether the active Match belongs to the host or a client. Its timer and phase callbacks use that cached role; Match/session reset clears it before applying `Inactive`, so phase listeners never query an inactive Multiplayer peer.
- Room snapshots, room messages, room UI actions and incoming room request RPCs are ignored after `RoomLobby.ResetSession()` marks the room inactive. Room RPC handlers check the active flag before querying server authority; snapshot/message publishing also checks it before Multiplayer access.
- Combat shot-request/result/rejection RPCs are ignored after `CombatNetwork.ResetSession()` clears its active flag. A stopped Player's depletion callback cannot query Multiplayer.
- Cleanup exceptions are not silently swallowed: each failed step emits a warning containing the operation and exception, then teardown continues. The code does not introduce a generic lifecycle framework or suppress exceptions outside cleanup boundaries.

### Verification boundaries

The headless lifecycle test covers:
- Join to a local address and Cancel while the connection attempt is active.
- Join with no server listening; enter reconnect recovery and clean up the now-inactive ENet peer without querying `peer.Host`.
- Host → immediate Cancel while the local Player is still in the scene tree; assert Player processing stops before the next frame.
- Three Host → Disconnect cycles on UDP 7000.
- An injected exception from a `MatchActiveChanged` subscriber during `RoomLobby.ResetSession()`; assert the remaining teardown still detaches the peer and releases Players.
- Free the Main scene during an active Match, instantiate it again and Host on UDP 7000 to verify the `_ExitTree` cleanup path releases the socket.
- Repeated Disconnect after the previous cleanup has completed.
- No MultiplayerAPI peer and no spawned Player remaining after each teardown.

This verifies same-process ownership and cleanup. It does not prove host-loss responsiveness, successful remote reconnect, or Radmin connectivity; those remain manual two-instance acceptance cases.


### Network ownership after extraction

- `NetworkConnection` owns the local ENet peer, cached ENet host wrapper, connection state, Multiplayer connection-signal subscriptions, timeout/retry timers and reconnect backoff. It reports connection loss but does not reset RoomLobby, RoundController, CombatNetwork or Players.
- `Main` remains the scene composition root. It coordinates local gameplay cleanup when its own client loses the server or when the local process explicitly disconnects/exits. This cleanup affects only that process.
- A remote peer disconnect on the host remains a participant-level event: NetworkConnection emits PeerDisconnected, and Main asks RoomLobby to remove that peer. It does not invoke local session cleanup.
- `PlayerMovementNetwork` owns the movement RPC and validates the remote sender against the resolved Player. Main only forwards the PlayerController input event to this adapter.
- `CombatNetwork` remains a separate feature adapter; its RPC path and shot validation are unchanged.
- The movement RPC now lives at the scene path `Main/PlayerMovementNetwork`. Host and clients must run the same scene/script version because Godot RPC routing uses matching node paths.


### Network ownership after extraction

- `NetworkConnection` owns the local ENet peer, cached ENet host wrapper, connection state, Multiplayer connection-signal subscriptions, timeout/retry timers and reconnect backoff. It reports connection loss but does not reset RoomLobby, RoundController, CombatNetwork or Players.
- `Main` remains the scene composition root. It coordinates local gameplay cleanup when its own client loses the server or when the local process explicitly disconnects/exits. This cleanup affects only that process.
- A remote peer disconnect on the host remains a participant-level event: NetworkConnection emits PeerDisconnected, and Main asks RoomLobby to remove that peer. It does not invoke local session cleanup.
- `PlayerMovementNetwork` owns the movement RPC and validates the remote sender against the resolved Player. Main only forwards the PlayerController input event to this adapter.
- `CombatNetwork` remains a separate feature adapter; its RPC path and shot validation are unchanged.
- The movement RPC now lives at the scene path `Main/PlayerMovementNetwork`. Host and clients must run the same scene/script version because Godot RPC routing uses matching node paths.
