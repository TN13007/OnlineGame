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

| Lifetime / responsibility | Owner | Created / registered | Released / unregistered |
|---|---|---|---|
| Main application composition | `Main` scene instance | UI references, PlayerSpawner configuration, Player registry, RoomLobby/Round/Combat dependencies and UI/feature signal subscriptions | Main._ExitTree unsubscribes its own UI, spawner and feature events; resets local gameplay state |
| Network connection | `NetworkConnection` child | ENetMultiplayerPeer, cached ENetConnection wrapper, MultiplayerAPI assignment, connection state, Multiplayer signal subscriptions, timeout and reconnect timers | Disconnect or NetworkConnection._ExitTree stops timers, detaches MultiplayerAPI peer, disposes cached wrapper and closes ENet peer |
| Gameplay session on this process | `Main` coordinating feature owners | Player instances and registry; RoomLobby, RoundController and CombatNetwork local state | ResetLocalSession stops Players, resets feature state, unregisters Player events and queues Players for deletion |
| Movement communication | `PlayerMovementNetwork` child | Movement RPC endpoint and Player resolver dependency injected by Main | Stateless adapter; no per-session buffer or reset operation |

Main is the composition root, not the transport owner. NetworkConnection owns MultiplayerAPI connection signals and connection timers. Main subscribes to NetworkConnection events and coordinates the gameplay systems that participate in its local session.

### Paired operations

- `NetworkConnection.StartHost` and `StartClient` create a candidate ENet peer and attach it to MultiplayerAPI only after successful peer creation. The cached Host wrapper is captured while the peer is active.
- `NetworkConnection.Disconnect` and its `_ExitTree` path stop timers, clear owned peer references, detach MultiplayerAPI and close the peer. Cleanup is safe to repeat after the peer has already been cleared.
- `NetworkConnection` owns the connection attempt timeout and retry/backoff timers. Cancel stops the active timer and moves the connection state to Disconnected; late connection callbacks are ignored unless the state permits them.
- `Main` maintains a per-process derived index from positive `OwnerPeerId` to the corresponding Player replica. `OwnerPeerIdChanged` stays subscribed for the registered Player lifetime; every change removes stale keys for that exact instance, then indexes the current positive PeerId. PeerId 0 has no registry entry. Input, shot and elimination handlers are attached only while the Player has a positive PeerId.
- `UnregisterPlayer` removes Player event subscriptions and forgets its current combat lookup. Normal despawn, peer removal and local gameplay-session reset all use this teardown path.
- `Main.ResetLocalSession` resets only this process's RoomLobby, RoundController, CombatNetwork and Player state. It does not detach or close the network peer.
- `PlayerMovementNetwork` owns the unreliable-ordered movement RPC and validates the remote sender against the resolved Player. It has no retained session state, so it does not need a ResetSession method.

### Disconnect scopes

A remote participant disconnecting from the host and a client losing its connection to the host are different events:

- **One remote peer disconnects on the host:** NetworkConnection emits `PeerDisconnected(peerId)`; Main handles that participant through `RoomLobby.RemovePeer(peerId)`. This does not call ResetLocalSession, reset Round/Combat or close the host's ENet peer. Reconnect reservation belongs in RoomLobby membership handling.
- **A client loses its server connection:** NetworkConnection changes its own state to Reconnecting, stops timers and emits `ConnectionLost(reason)`. Main clears only that process's replicated gameplay state. NetworkConnection then closes its local peer and schedules a retry.
- **The local process explicitly disconnects or exits:** Main resets its local gameplay state, then calls `NetworkConnection.Disconnect()` to close its own transport. If this process is the host, that ends the authoritative room for everyone.

### Shutdown order

1. **Local client loses its connection:** `NetworkConnection` changes its state to `Reconnecting` synchronously and stops its timers before emitting `ConnectionLost`. This prevents late connection callbacks from treating the old peer as active.
2. **Main clears local gameplay state:** its `ConnectionLost` handler calls `ResetLocalSession`. Main stops Player processing, resets RoomLobby, RoundController and CombatNetwork as separate isolated cleanup steps, unregisters Players, queues valid Players for deletion and clears its Player registry. This affects only the current process; a host handling one remote `PeerDisconnected` does not call this method.
3. **Transport teardown is deferred:** after the synchronous gameplay cleanup callback returns, NetworkConnection's deferred recovery clears its owned peer references, detaches the peer from MultiplayerAPI, disposes the cached ENet host wrapper and calls `peer.Close()`. It then schedules the next reconnect attempt.
4. **Local manual Disconnect or Main scene exit:** Main calls `ResetLocalSession` first, then calls `NetworkConnection.Disconnect()`. NetworkConnection enters `Stopping`, stops its timers, detaches and closes its transport, then enters `Disconnected`.
5. **NetworkConnection exits:** its own `_ExitTree` unsubscribes Multiplayer signals and performs an idempotent transport cleanup. In the normal Main scene exit path, the peer has already been cleared by Main's explicit Disconnect.
6. **Godot completes queued Player deletion.** Each Player's own `_ExitTree` releases its health subscriptions and mouse capture.

NetworkConnection captures the `ENetConnection` wrapper immediately after successful peer creation. Teardown must not call the `peer.Host` getter: Godot's `get_host()` requires an active peer and can return an engine error after a disconnect callback has already made it inactive. In Godot 4.7.2, `ENetMultiplayerPeer.Close()` itself flushes and destroys the underlying `ENetConnection`; do not call `Host.Destroy()` and then `peer.Close()`, because that asks the engine to destroy the same host twice.

The cached `ENetConnection.Dispose()` handles the C# wrapper reference behavior documented in Godot issue #98365 without querying the peer during teardown. The engine's own `close()` implementation remains responsible for destroying the native ENet host. Candidate peers whose CreateServer/CreateClient call fails have no cached Host wrapper and are closed without accessing `peer.Host`. This is deliberately different from manually calling `Host.Destroy()` before `Close()`.

### Late callback rules

- NetworkConnection changes to `Reconnecting` synchronously when local connection loss is queued. Deferred transport recovery only runs if that queued transition is still current; a late connection-success callback is ignored unless the state is `Connecting`.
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
- NetworkConnection enters Connecting, Reconnecting and Disconnected at the expected points; hosting reports server ownership.

This verifies same-process ownership and cleanup. It does not prove host-loss responsiveness, successful remote reconnect, or Radmin connectivity; those remain manual two-instance acceptance cases.


## RoomLobby ownership — Issue #24 / PR #25

This section records the refactored ownership contract. It supersedes the earlier Issue #12 implementation note in `docs/SESSION-LOG.md`, which described the original callback-based composition.

### Dependency tree

```text
Main
├── RoomLobby
│   ├── RoomMembership
│   ├── RoomConfiguration
│   ├── RoomLifecycle
│   └── RoomReplication
├── Player lifecycle / registry
├── RoundController
├── CombatNetwork
└── NetworkConnection
```

The four RoomLobby subsystems are plain C# objects owned by RoomLobby; they do not need independent Godot scene lifetimes. RoomLobby's RPC methods remain on the existing RoomLobby node so the RPC node path does not change. RoomReplication owns snapshot/configuration serialization and payload validation; RoomLobby remains the network endpoint and coordinates when snapshots are sent.

### Responsibilities and dependency rules

| System | Owns | Must not know |
|---|---|---|
| Main | Composition, Player registry/spawn/despawn, cross-system Match coordination and Spectator camera targeting | Internal RoomMembership/RoomConfiguration/RoomLifecycle/RoomReplication objects |
| RoomLobby | Lobby requests, authority checks at the Lobby boundary, UI and coordination of its child systems | PlayerController, Player lookup, Player spawn/despawn, RoundController or CombatNetwork |
| RoomMembership | Participant collection, roles, Team/Slot allocation, lineup lock and validation | RoomConfiguration, RoomLifecycle, Player nodes or networking |
| RoomConfiguration | Room settings, configuration lock and validation | Membership internals, Player nodes or networking |
| RoomLifecycle | Session active flag, Lobby/Match phase and pending Start/End transitions | Membership, configuration, Player and gameplay systems |
| RoomReplication | Snapshot/configuration serialization and deserialization | Lobby UI, membership mutation and gameplay systems |

RoomLobby passes the relevant values or participant snapshots to child systems rather than making child systems depend on siblings. Main uses only RoomLobby's public API/events and does not reach into its child objects.

### Match transition flow

**Start:** RoomLobby validates Host permission, locked lineup and lineup validity. It starts a pending transition and emits `MatchStartRequested` with a copied Player participant list. Main spawns the lineup in deterministic peer order. If a spawn fails, Main removes the Players spawned during that attempt and calls `CompleteMatchStart(false)`; otherwise it calls `CompleteMatchStart(true)`. Only then does RoomLifecycle commit Lobby → Match and RoomLobby publish the snapshot/event.

**End:** RoomLobby validates Host permission and begins a pending end transition. Main removes its registered Players and calls `CompleteMatchEnd(true)`. RoomLifecycle commits Match → Lobby, lineup/config locks are released and the room snapshot is broadcast.

**Remote peer disconnect:** Main calls `RoomLobby.RemovePeer(peerId)` to update room membership, then independently removes the Player from its own registry if one exists. RoomLobby never invokes Player cleanup.

**Spectator camera:** RoomLobby exposes participant role/peer IDs and emits a target-cycle intent. Main resolves Player instances and toggles their cameras. RoomLobby does not resolve or retain PlayerController references.

### Lifecycle and failure invariants

- A Start/End request is accepted only when the matching phase is active and no transition is already pending.
- Match phase is not committed until Main reports successful Player spawn. A failed spawn leaves the room in Lobby and unlocks no additional state.
- A failed End completion leaves the room in Match; it does not falsely advertise Lobby while Player cleanup failed.
- ResetSession clears room-owned state and pending transitions; it does not clean up Player nodes. Main owns that cleanup sequence.
- Room snapshots preserve the existing JSON field names and values. RoomConfigurationData is the serialized DTO; RoomConfiguration is the state/validation owner.
- The existing RPC node path is unchanged. All peers still need the same application build, as before.

### Verification

The Issue #24 integration test adds direct assertions for membership allocation/capacity/role changes, duplicate slot rejection, configuration validation, transition gating and snapshot round-trip. The existing headless lifecycle test continues to exercise Host → lineup lock → Match start → Prepare/Combat/Result/Prepare → Match end and session teardown. CI evidence must be checked against the exact latest PR head SHA. Separate-peer Spectator camera and Radmin acceptance remain manual.


## Player reconnect reservation — Issue #18

### Ownership and dependencies

| Owner | Responsibility | Must not do |
|---|---|---|
| RoomMembership (RoomLobby child) | Participant connection state, Role, editable Team/Slot lineup, token-to-participant mapping and reservation deadline | Store Round elimination, access Player nodes, network peers or Main |
| RoomLobby | Issue/validate targeted resume-token RPCs, accept Join requests, expire reservations, publish membership plus a Round-derived presentation projection and emit lifecycle events | Resolve, spawn, despawn or mutate PlayerController; own Round state |
| Main | Translate current PeerId to MatchPlayerId, coordinate Room/Match/Round events, reset existing Avatar nodes and request snapshot presentation refresh | Store resume tokens or inspect RoomMembership internals |
| PlayerController | Enforce its server-controlled IsControllable flag, stop movement when disabled, and emit authoritative elimination before despawn | Own room membership or reconnect identity |

RoomMembership stores the token in memory only. The server creates a 256-bit cryptographically random token for a Player and sends it only to that peer. The client keeps it in RoomLobby across a local transport-loss reset; explicit Disconnect/session teardown clears it. Join requests carry the token, but room snapshots never do. The token is a session-scoped bearer credential, not an account identity.

### Identity model — current implementation

These concepts have different jobs and must not be substituted for one another:

| Concept | Meaning | Lifetime / authority |
|---|---|---|
| `PeerId` | Current ENet connection address used to route RPCs and input. | Transient; assigned by the active Multiplayer peer and may change on reconnect. |
| `RoomParticipant` | Server-owned room membership state: Role, current PeerId, Team/Slot while in the Lobby and connection/reservation status. | Lives in `RoomMembership` for the room session; membership is keyed by current PeerId. It does not own Round elimination. |
| `MatchPlayerId` | Stable identity for one Player in the current Match; MatchRoster freezes Team/Slot and tracks terminal Forfeit. | Match-scoped; stable across PeerId rebinds and discarded when Match ends. |
| `ResumeToken` | Random bearer credential proving that a reconnecting connection may reclaim a reserved Player. | Secret, in-memory and session-scoped. It is not a participant ID and is never sent in RoomSnapshot. |
| `PlayerController` | Gameplay Avatar / character node, distinct from Room membership and network connection. | The server retains the same Avatar during a valid reservation, including when eliminated; each process has its own replicated node. |
| `OwnerPeerId` | The current PeerId bound to an Avatar for ownership/input validation. | Mutable binding; not a durable Player identity. |

On successful resume, `RoomMembership.TryResumePlayer` removes the old PeerId dictionary entry, updates the existing server-side `RoomParticipant.PeerId`, and inserts that same object under the new PeerId. Snapshot/query APIs return copies, so clients currently identify snapshot rows by PeerId rather than holding that server object.

`Main._playersByPeer` is a separate, per-process lookup index from current PeerId to the local Avatar replica. It is derived state, not the authoritative RoomParticipant store. Because a replica can receive a changed `OwnerPeerId` through replication without receiving the host's local `PlayerResumed` event, Main must keep its owner-change subscription alive and reindex the same replica when the property changes.

There is no global or Room-wide `ParticipantId`. A match-scoped `MatchPlayerId` now serves consumers that need stable identity across PeerId changes: MatchRoster and RoundParticipantState use it for the lifetime of one Match. It is not an account or persistence key and is not serialized to RoomSnapshot. ResumeToken remains a separate bearer credential that authorizes the Room reconnect claim.

### Lifecycle

| State / event | Server behavior | Participant / Player result |
|---|---|---|
| Player joins in Lobby | Create participant and assign resume token | Connected Player identity is established; Player node is spawned only when Match starts |
| Player disconnects during Match | Mark Room participant disconnected and set deadline to disconnect time + 30,000 ms; Main sets PlayerController.IsControllable=false | Keep Room membership and frozen MatchPlayer identity; keep the same Avatar stationary and vulnerable |
| Reservation active | Check deadline using monotonic server ticks | Existing Avatar receives no owner input; it remains vulnerable |
| Valid token before deadline | Rebind Room participant and MatchPlayerId to the new PeerId; clear deadline | Preserve MatchPlayerId, Team/Slot and current Round elimination. If still eliminated, remain non-controllable until Prepare; otherwise regain control. Reuse the same Avatar, never spawn a duplicate |
| Character dies while disconnected | Main resolves PeerId through MatchController and asks RoundController to eliminate the MatchPlayerId | Keep the same dead Avatar node while its reservation is valid; the Player remains eliminated and non-controllable. RoomSnapshot projects that state for UI/spectating without storing it in RoomMembership |
| Prepare while reservation remains valid | Round clears elimination for every non-Forfeited MatchPlayer; Main resets the retained Avatar through MatchPlayerId → PeerId | Restore health and spawn position even while offline; keep IsControllable=false and reuse the same Avatar. Reconnection after Prepare then restores control |
| Deadline reached | Room removes membership/token and emits expiry event; Main marks the MatchPlayer Forfeited, which also releases its obsolete PeerId mapping, before unbinding the Avatar | Forfeit is terminal for the Match; no future Round reset or alive count includes that MatchPlayer. A dead retained Avatar is removed; a living detached Avatar remains non-controllable until Match cleanup. Immediate Round reevaluation is the next Issue (#44) |

| Join with expired/invalid token during Match | Attempt Spectator admission | Admit only if Spectator capacity allows; otherwise reject |
| Match ends | Main removes every spawned Player node; RoomLobby clears disconnected reservations | Connected room participants remain in Lobby; disconnected reservation slots are released |
| Session/Lobby reset | Reset RoomMembership and client token as appropriate | All session-scoped tokens and reservations are invalidated |

### Ordering and race rules

- RoomLobby calls reservation expiry before processing a Join request. At the exact 30-second boundary, expiry wins; the old Player slot cannot be reclaimed.
- If the new connection requests resume before the old peer's disconnect callback arrives, RoomLobby queues one pending request against that old peer for up to 30 seconds. When the old peer disconnects, the server reserves and resumes in the same callback path. A second claimant is rejected; if the old peer does not disconnect before the pending wait expires, the client is told to retry Join.
- A successful resume changes IsConnected from false to true synchronously before another Join request can claim the same token. A second simultaneous claim therefore cannot create a second Player.
- Repeated disconnect notifications do not extend the original deadline.
- On disconnect, IsControllable=false and the host marks the Avatar to be retained if it is eliminated while the reservation remains valid. This is replicated and checked by movement/combat RPCs, so a reused PeerId cannot control or fire from the reserved character. A dead reserved Avatar remains in the world until Prepare resets it or the reservation expires. On expiry, Main removes the old PeerId from movement/combat lookup, clears the retention flag and sets OwnerPeerId to 0; a dead Avatar is then despawned, while a living forfeited Avatar remains non-controllable until Match cleanup.
- Main handles PlayerResumed and PlayerReservationExpired events. RoomLobby never calls PlayerController or accesses the Main registry.
- Match-end cleanup iterates all spawned Player nodes, not only registered peer IDs, so expired/disconnected orphan characters are also removed at normal Match cleanup.

### Verification

Automated lifecycle assertions cover reservation creation/resume/expiry, duplicate claim rejection, MatchPlayerId rebind, Match Forfeit idempotence, RoundParticipantState elimination/reset idempotence and RoomSnapshot token/identity privacy. The separate-process E2E scenario now disconnects a Player during Combat, eliminates the Player offline, verifies the same dead Avatar is retained and restored during Prepare while still offline, then reconnects and checks the stable MatchPlayerId mapping. CI status for the current Issue #43 head is recorded in SESSION-LOG after the workflow completes.

Manual acceptance still required with separate host/client instances: reconnect at 5 and 29 seconds, kill while disconnected, verify the surviving character is stationary and vulnerable, reconnect after expiry with both available/full Spectator capacity, and repeat reconnect cycles while checking for duplicate Player nodes and stale PeerId input. ENet is not encrypted; the bearer token is suitable only for the current private playtest scope.


## Match and round systems — PR #33 (merged)

This section documents the Match/Round contract integrated on `main`. PR #33 merged on 2026-12-20 as commit `a73f4723baf5613d30cb0c0d7a4ca7df1bcc35b2`; this is implementation documentation, not a draft proposal.

### Dependency tree

```text
Main
├── RoomLobby
├── MatchController
│   ├── MatchScore
│   ├── SideRotation
│   └── MatchResult
└── RoundController
    ├── RoundPhase
    ├── RoundTimer
    ├── RoundOutcome
    ├── RoundReset
    └── ArenaState
```

`Main` is the composition root and coordinates the peer systems. `RoomLobby` owns Room membership and exposes copied Player snapshots; it does not reference PlayerController or RoundController. `Main` translates a current PeerId into MatchPlayerId for Round events and applies Round reset instructions to Avatar nodes. RoundController derives alive counts and commits the outcome directly from MatchRoster plus its own RoundParticipantState; Main does not count living Players.

### Responsibilities and ownership

| System | Owns / coordinates | Must not know |
|---|---|---|
| Main | Scene composition, Player registry/spawn/despawn, cross-system Match/Round coordination | Private state of MatchController or RoundController child systems |
| MatchController | MatchRoster / MatchPlayerId lookup and current PeerId bindings, MatchScore, SideRotation and MatchResult | Player nodes, RoomLobby internals, ResumeToken or round-phase timer details |
| MatchScore | Persistent Team A/B points; draws award no point | Physical spawn-side mapping |
| SideRotation | Persistent Team-to-physical-side mapping; swaps after every 3 played rounds | Player spawn nodes |
| MatchResult | First-to-7 completion rule | Round phases and Player state |
| RoundController | RoundPhase, RoundTimer, RoundParticipantState keyed by MatchPlayerId, alive counts, RoundOutcome, RoundReset and ArenaState; host-authoritative phase/result coordination | RoomMembership internals or Player registry |
| RoundParticipantState | Current-Round elimination for one MatchPlayerId; idempotent elimination and Prepare reset | PeerId, Room membership, ResumeToken or Avatar nodes |
| RoundOutcome | Converts Round-derived alive counts into Team A, Team B or draw | Room membership and Player nodes |
| RoundReset | Applies reset to an existing Avatar supplied by Main, including a disconnected-but-reserved Player | RoomLobby and Match score |
| ArenaState | Opens/closes the two waiting-room barriers | Match score and Player lifecycle |
| GameState | Shared phase and local phase-transition timestamp | Match/Room internals |

The low-level score, rotation, result, outcome and reset helpers are plain C# objects because they have no independent scene lifetime. ArenaState is a child Node because it binds editor-authored barrier nodes. RoundPhase and RoundTimer retain their existing ownership pattern.

### Prepare/reset behavior

- Main invokes the reset path only on the host when a new Prepare phase is applied.
- RoundController resets RoundParticipantState for every non-Forfeited MatchPlayerId when Prepare begins, including disconnected-but-reserved Players.
- Main iterates the frozen MatchRoster and uses the current MatchPlayerId → PeerId binding to reset each retained Avatar at its frozen Team/Slot spawn. Health and movement state reset; Team identity and equipped loadout remain.
- A disconnected-but-reserved Player's same server Avatar is restored while offline, remains stationary and non-controllable, and is vulnerable. Main must not create a duplicate Avatar for the disconnected reservation.
- A Forfeited MatchPlayer is excluded from Prepare reset and alive counts; Forfeit never clears during the Match.
- ArenaState closes both barriers in Prepare and Result; it opens them in Combat.
- MatchScore and SideRotation are not reset between rounds. SideRotation advances after every played round, including draws.

### Lifecycle and authority

- Main builds an uncommitted MatchRoster candidate from the Player-only Room snapshot. MatchPlayerIds are positive match-local integers allocated in deterministic Team/Slot order; each MatchPlayer stores immutable Team/Slot copies. MatchController resets score/side rotation before spawn so the first spawn uses the correct physical side, but the candidate is not committed yet.
- Main spawns every Player. On any spawn failure it removes the Players created by that attempt and calls MatchController.ResetSession; no MatchRoster is active and RoomLifecycle remains in Lobby. Only after every spawn succeeds does Main call MatchController.CommitMatchStart, followed by RoomLobby.CompleteMatchStart(true), which commits Lobby → Match and activates RoundController.
- MatchController owns the committed roster and both directions of the current MatchPlayerId ↔ PeerId lookup. A MatchPlayerId is stable for this Match; PeerId is a mutable ENet binding. MatchPlayer Team/Slot are frozen and are not copied back from later Room snapshots.
- RoomLobby continues to validate ResumeToken and reservation expiry. It emits PlayerResumed only after a valid claim has updated RoomMembership. Main then rebinds MatchController's existing MatchPlayerId before looking up the Avatar, so an eliminated Player without a live Avatar still retains the same Match identity. MatchController never stores or inspects ResumeToken.
- Main's _playersByPeer remains a separate per-process Avatar lookup, updated by the PR #40 OwnerPeerIdChanged fix. It is derived registry state and is not the Match identity store.
- MatchController.EndMatch clears the MatchRoster after Player cleanup; ResetSession also clears score and side rotation during local session teardown. No MatchPlayerId is written to RoomSnapshot.
- RoundController caches host/client role when Match becomes active. The host receives the committed MatchRoster and creates one RoundParticipantState per MatchPlayerId. Clients retain only the existing reliable phase replication and read the elimination presentation from RoomSnapshot.
- RoundController alone marks elimination, resets Round state and derives team-alive counts from frozen MatchRoster Team assignments plus Forfeit/IsEliminated. A PeerId change does not change the Round state key.
- RoomSnapshot keeps the exact existing participant fields, including `isEliminated`, but the value is a read-only projection built from MatchRoster + RoundController. RoomMembership never stores or mutates it.
- RoundController owns and disposes RoundPhase/RoundTimer subscriptions. Main owns its subscriptions to RoundController events and removes them in `_ExitTree`.
- A committed result transitions Combat → Result once. If Match is not complete, Result timer transitions to Prepare. If a Team reaches 7 points, Main asks RoomLobby to end the Match instead of starting another round.
- Bomb plant/defuse and the Defender timeout rule are outside this vertical slice. Timeout with both Teams alive currently resolves as a draw; the full mode's Defender mapping remains open.

### Verification boundary

The deterministic tests cover RoundOutcome, MatchScore, SideRotation, MatchResult, RoundParticipantState and Match Forfeit. The separate-process Host/Client E2E test now exercises a complete first-to-7 Match and the disconnected-elimination → retained Avatar → Prepare reset → reconnect path. It runs over loopback on one machine; Radmin/separate-machine play, packet loss, four-player play and full room capacity remain manual acceptance.
