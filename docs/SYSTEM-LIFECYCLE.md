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


## OnlineGame session and MatchPlayer Avatar lifecycle

This section records the integrated ownership boundaries. Main composes feature owners; it does not own individual Avatar nodes.

### Ownership boundaries

| Lifetime / responsibility | Owner | Created / registered | Released / unregistered |
|---|---|---|---|
| Main application composition | `Main` scene instance | Resolves child systems, connects UI/Room/Match/Round events and supplies scene references | Unsubscribes its own events and asks each owner to reset; does not free Avatar nodes directly |
| Network connection | `NetworkConnection` child | ENet peer, MultiplayerAPI attachment, connection state, signal subscriptions and retry timers | Disconnect / `_ExitTree` stops timers, detaches and closes the peer |
| Room membership and reservation | `RoomLobby` | Room participants, ResumeToken, PeerId membership and 30-second reservation | Room leave, reservation expiry or session reset; never touches PlayerController |
| Match identity | `MatchController` / `MatchRoster` | Frozen Team/Slot, match-local MatchPlayerId and current PeerId indexes | Forfeit releases the PeerId binding; Match end clears the roster |
| Round state | `RoundController` | MatchPlayerId-keyed RoundParticipantState, phase/timer and outcome state | Prepare resets non-Forfeited Round state; Match/session end clears it |
| Avatar lifetime and per-process lookup | `MatchAvatarManager` child | Creates authoritative Avatars, registers replicated client Avatars, owns MatchPlayerId and derived PeerId indexes, and subscribes to actor events | Forfeit, Match end, local session reset or manager `_ExitTree`; unregisters and queues owned nodes for deletion |
| Player Domain | `PlayerState` | HP, alive/dead invariants, damage and restore rules | Godot, Input, PeerId, Match identity or presentation |
| Player Application | `PlayerRuntime` | Player use cases, movement command buffer, 300 ms stale-input timeout and `IPlayerMotor` port | InputMap, RPC, PeerId or SceneTree |
| Player scene composition | `PlayerController` | Composes adapters, exposes actor facade and forwards Player events | Raw Input, PeerId/local-owner detection, RPC or Avatar lifetime |
| Player Godot adapters | Player scene children | Input, ControlBinding, simulation tick, motor, health replication, collision, presentation and local camera | Own Player Domain rules or MatchPlayer identity |
| Movement communication | `PlayerMovementNetwork` child | Movement RPC endpoint, sender validation and Player resolution | Movement simulation or Player Domain state |
| Movement communication | `PlayerMovementNetwork` child | Movement RPC endpoint and resolver supplied by Main | Stateless adapter; no per-session buffer |

`Main` is the application composition root. The Player scene has its own narrower composition root: `PlayerController` wires Player Domain/Application to Godot child adapters. See [PLAYER-ARCHITECTURE.md](PLAYER-ARCHITECTURE.md) for the dependency and command contracts. Main still wires Room/Match/Round events and delegates every Avatar lifetime operation to `MatchAvatarManager`. The manager is the only system allowed to instantiate, register, reset, despawn or call `QueueFree` on a gameplay Avatar.

### MatchAvatarManager contract

- The authoritative Host owns exactly one Avatar for every non-Forfeited MatchPlayer during that Player's valid Match participation.
- Host lookup is `MatchPlayerId → PlayerController`. Each process also has a derived `PeerId → PlayerController` index for routing input, combat and spectator camera targets. Clients do not receive or serialize MatchPlayerId; they reindex replicas when `PlayerControlBinding.OwnerPeerId` changes.
- `MultiplayerSpawner` remains the replication mechanism. MatchAvatarManager owns its Spawned/Despawned subscriptions and the registries around it.
- Match start creates all candidate Avatars transactionally. If creation fails, the manager releases only the Avatars created for that attempt; MatchController does not commit the candidate roster.
- Disconnect sets `PlayerControlBinding.IsOwnerConnected=false` and clears pending movement. It does not mutate `PlayerState`, health, collision or Avatar lifetime; a living disconnected Avatar remains stationary and vulnerable.
- Health depletion is resolved by `PlayerState`/`PlayerRuntime`. PlayerController projects the new state through PlayerHealth, PlayerPresentation and PlayerPhysicsAdapter, then reports elimination. It does not free its node; MatchAvatarManager retains the same instance for Prepare.
- Prepare resets Round state first. Main then asks the manager to reset the same Avatar from frozen Team/Slot and the current Room connection snapshot. An offline reserved Avatar is restored but remains owner-disconnected (`IsOwnerConnected=false`) and vulnerable.
- A valid resume rebinds the MatchPlayer's PeerId through `PlayerControlBinding.OwnerPeerId` and sets `IsOwnerConnected=true`, including when the Player remains eliminated. Player Domain rejects actions while dead; Prepare restores life. No new MatchPlayerId or Avatar is allocated.
- Reservation expiry is terminal Forfeit: Main marks Match Forfeit, releases that Avatar once, then records Round elimination. The Round excludes the Forfeited entry from future reset/alive calculations and reevaluates active Combat.
- Match end and local session reset call `ReleaseAll`; cleanup is idempotent and leaves no stale peer or MatchPlayer index.

### Disconnect scopes

- **One remote peer disconnects on the Host:** NetworkConnection emits `PeerDisconnected`; Main asks RoomLobby to remove/reserve the participant. A valid reservation means MatchAvatarManager suspends that Avatar; no reservation means the manager releases that peer's Avatar. This does not close the Host ENet peer.
- **A client loses its connection to the Host:** NetworkConnection enters Reconnecting and emits ConnectionLost. Main clears only that process's Room/Round/Combat/Match/Avatar state. NetworkConnection owns subsequent transport recovery.
- **The local process explicitly disconnects or exits:** Main asks MatchAvatarManager to release all local Avatar replicas, resets feature owners and then closes the transport via NetworkConnection.

### Shutdown order

1. Main calls MatchAvatarManager.ReleaseAll. The manager unregisters lookups and actor signals, stops each Player and queues its node for deletion.
2. Main resets RoomLobby, RoundController, CombatNetwork and MatchController in isolated cleanup steps. Each feature owner clears only its own state.
3. NetworkConnection detaches and closes the local ENet peer after gameplay state has been released.
4. MatchAvatarManager._ExitTree repeats ReleaseAll safely; Room/Match/Round callbacks after reset are rejected by their inactive-session guards.
5. PlayerController._ExitTree releases its health/runtime/input event subscriptions. Each adapter releases only its own subscriptions and resources; PlayerInputAdapter changes global mouse capture only when that adapter owned local input.

NetworkConnection retains its established ENet teardown contract described below in the existing networking notes. Do not query an inactive ENet peer during teardown.

### Late callback rules

- Room validates ResumeToken and reservation before emitting PlayerResumed. Main must find the existing MatchPlayerId and Avatar, rebind the MatchRoster, then rebind the manager's existing Avatar. A missing Avatar is an invariant failure, not an instruction to spawn an ad-hoc replacement.
- A replicated `PlayerControlBinding.OwnerPeerId` change updates the manager's per-process PeerId index and removes every stale key for that exact Avatar.
- Health depletion on a dead Avatar is idempotent; RoundParticipantState records elimination once and PlayerController does not queue itself for deletion.
- Forfeit is committed before Avatar release and before Round reevaluation, so a synchronous Combat result or Match end cannot reset the forfeited identity.
- Cleanup exceptions are logged per operation and do not prevent unrelated owners from completing teardown.

### Verification boundaries

The lifecycle integration test covers transactional Match-start rollback, PeerId index rebind, retained elimination nodes, same-instance Prepare restoration, terminal Forfeit release, duplicate expiry and empty registries after teardown.

The separate-process E2E covers both offline-death/reset/reconnect and connected-death → Result disconnect → offline Prepare reset → reconnect-during-Prepare. It is loopback ENet, not Radmin/two-machine acceptance.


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
├── MatchController
│   └── MatchRoster
├── RoundController
├── MatchAvatarManager
│   └── PlayerController instances
├── CombatNetwork
└── NetworkConnection
```

The four RoomLobby subsystems are plain C# objects owned by RoomLobby; they do not need independent Godot scene lifetimes. RoomLobby's RPC methods remain on the existing RoomLobby node so the RPC node path does not change. RoomReplication owns snapshot/configuration serialization and payload validation; RoomLobby remains the network endpoint and coordinates when snapshots are sent.

### Responsibilities and dependency rules

| System | Owns | Must not know |
|---|---|---|
| Main | Composition, event wiring, cross-system Match/Round coordination and Spectator camera targeting | Avatar creation/destruction and private Room subsystem state |
| MatchAvatarManager | PlayerController creation, per-process Avatar registry, reset, suspension, Forfeit release and Match cleanup | ResumeToken validation, RoomMembership internals or Round outcome rules |
| RoomLobby | Lobby requests, authority checks at the Lobby boundary, UI and coordination of its child systems | PlayerController, Avatar lookup/spawn/despawn, RoundController or CombatNetwork |
| RoomMembership | Participant collection, roles, Team/Slot allocation, lineup lock and validation | RoomConfiguration, RoomLifecycle, Player nodes or networking |
| RoomConfiguration | Room settings, configuration lock and validation | Membership internals, Player nodes or networking |
| RoomLifecycle | Session active flag, Lobby/Match phase and pending Start/End transitions | Membership, configuration, Player and gameplay systems |
| RoomReplication | Snapshot/configuration serialization and deserialization | Lobby UI, membership mutation and gameplay systems |

RoomLobby passes the relevant values or participant snapshots to child systems rather than making child systems depend on siblings. Main uses only RoomLobby's public API/events and does not reach into its child objects.

### Match transition flow

**Start:** RoomLobby validates Host permission, locked lineup and lineup validity. It starts a pending transition and emits `MatchStartRequested` with a copied Player participant list. Main spawns the lineup in deterministic peer order. If a spawn fails, Main removes the Players spawned during that attempt and calls `CompleteMatchStart(false)`; otherwise it calls `CompleteMatchStart(true)`. Only then does RoomLifecycle commit Lobby → Match and RoomLobby publish the snapshot/event.

**End:** RoomLobby validates Host permission and begins a pending end transition. Main removes its registered Players and calls `CompleteMatchEnd(true)`. RoomLifecycle commits Match → Lobby, lineup/config locks are released and the room snapshot is broadcast.

**Remote peer disconnect:** Main calls `RoomLobby.RemovePeer(peerId)`. A valid reservation makes Main ask MatchAvatarManager to suspend the existing Avatar; otherwise the manager releases that peer's Avatar. RoomLobby never invokes Player cleanup.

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


## Player reconnect reservation — Issue #18 / MatchPlayer Avatar lifecycle

### Ownership and identity

| Owner / concept | Responsibility | Must not do |
|---|---|---|
| RoomMembership / RoomLobby | Room membership, Role, editable Lobby lineup, ResumeToken and per-Player 30-second reservation deadline | Store Round elimination, access PlayerController or own Avatar nodes |
| MatchRoster | MatchPlayerId, frozen Team/Slot, current PeerId binding and terminal Forfeit | Store ResumeToken or retain PlayerController references |
| RoundController | RoundParticipantState keyed by MatchPlayerId, elimination/reset and alive/outcome calculation | Store PeerId or manipulate PlayerController nodes |
| MatchAvatarManager | One authoritative Host Avatar per valid MatchPlayer; client replica registry; stable MatchPlayerId and derived PeerId lookup; suspend/reset/release | Validate ResumeToken, decide Forfeit or calculate Round results |
| PlayerState / PlayerRuntime | Player health rules and source-neutral movement processing | Godot nodes, PeerId, Match identity or local devices |
| PlayerController | Player scene composition, actor facade and event forwarding | Raw input, local peer detection, RPC, or own node lifetime |
| Player adapters | Godot Input, motor, health replication, collision, presentation, local camera and ControlBinding projection | Own Domain rules, MatchPlayer identity or Avatar lifetime |
| Main | Compose Room/Match/Round/Avatar owners and route events | Own Avatar instance registry or directly add/free Player nodes |

| Concept | Meaning | Lifetime / authority |
|---|---|---|
| `PeerId` | Current ENet routing address. | Transient; changes on reconnect. |
| `RoomParticipant` | Room membership/role/connection state. | Room-session scoped; RoomMembership uses current PeerId as its key. |
| `MatchPlayerId` | Stable identity and frozen Team/Slot inside one Match. | Match-scoped; unchanged across reconnect; never serialized to RoomSnapshot. |
| `ResumeToken` | Bearer credential authorizing a valid reservation claim. | Secret, in-memory and session-scoped; never an identity or snapshot field. |
| `PlayerController` Avatar | Godot actor/facade instance associated with one MatchPlayer. | Owned by MatchAvatarManager for that MatchPlayer's valid Match participation. |
| `PlayerControlBinding.OwnerPeerId` | Current PeerId used for Host routing and local-owner projection. | Mutable; reindexed by MatchAvatarManager on every replicated change. |
| `PlayerControlBinding.IsOwnerConnected` | Replicated projection of whether the bound owner is currently connected. | Room/Match lifecycle sets it; not a synonym for alive or gameplay permission. |

### Avatar lifecycle

| Event | Room / Match / Round state | Avatar behavior |
|---|---|---|
| Match start | MatchRoster commits one MatchPlayerId per Player | MatchAvatarManager creates exactly one Avatar per MatchPlayer transactionally |
| Remote disconnect | Room reserves the existing RoomParticipant and token for 30 seconds; MatchPlayerId mapping remains | `IsOwnerConnected=false`; same Avatar stays at its current position, stationary and vulnerable. Player Domain life state is unchanged |
| Elimination | Round marks the MatchPlayerId eliminated once | Player Domain becomes dead; presentation is hidden and collision disabled. Peer connection projection remains independent; its node remains allocated |
| Prepare | Round clears elimination for every non-Forfeited MatchPlayer before notifying Main | Manager resets the same Avatar instance to frozen Team/Slot spawn and restores health/presentation; offline reservation remains owner-disconnected (`IsOwnerConnected=false`) and cannot receive gameplay commands |
| Valid resume before expiry | Room claims the token; MatchRoster rebinds old PeerId to new PeerId | Manager rebinds the existing Avatar; MatchPlayerId and Avatar instance remain unchanged. If still eliminated, `IsOwnerConnected=true` while Player Domain continues to reject gameplay actions until Prepare |
| Reservation expiry | Room removes member/token and emits expiry; Match marks terminal Forfeit; Round marks current elimination | Manager immediately releases that Avatar exactly once; no later Prepare/count includes the identity |
| Match end / local session reset | Match/Round/session state is cleared | Manager releases every remaining Avatar and empties its indexes |

Disconnect alone is not elimination. A disconnected Avatar remains where its owner left and can still take damage. A health-depleted Avatar is not freed by PlayerController: its hidden/non-interactive state represents Round elimination while MatchAvatarManager retains the node for Prepare.

### Ordering and race rules

- RoomLobby processes reservation expiry before a new Join claim. At the exact 30-second boundary, expiry wins; the old identity cannot be reclaimed.
- If a new connection requests resume before the old peer's disconnect callback, RoomLobby may queue one pending claim; it remains the sole authority for token validation and reservation timing.
- A successful resume moves the Room participant to the new PeerId before PlayerResumed is emitted. Main first rebinds the existing MatchRoster entry, then asks MatchAvatarManager to rebind that MatchPlayer's existing Avatar.
- The Host manager indexes each active Avatar by MatchPlayerId and current PeerId. Each client maintains only its derived PeerId index because MatchPlayerId is not part of the replication contract.
- Forfeit removes the old PeerId from MatchRoster before the Avatar is released. Main records Round elimination after Forfeit; if Combat is active, Round reevaluates immediately. A synchronous RoundResolved/Match-end callback therefore cannot reset or count the forfeited identity.
- Repeated disconnect/resume/expiry callbacks must be idempotent. Match end and session reset can call ReleaseAll more than once without double-freeing.
- No missing-Avatar respawn fallback is permitted in OnPlayerResumed. A valid MatchPlayer must already own one Avatar; a missing reference is an invariant failure to diagnose.

### Verification

The headless lifecycle test checks stable PeerId indexing, retained elimination nodes, same-instance Prepare reset, idempotent Forfeit release and empty registries after session cleanup.

The two-process E2E runs both reservation journeys: disconnect during Combat, eliminate while offline, reset the same Avatar and reconnect; then eliminate while connected, disconnect during Result, reset while offline in Prepare and reconnect during that same Prepare.

Both are loopback ENet scenarios. They do not prove Radmin/two-machine behavior or manual acceptance.

## Match and Round systems — current ownership contract

### Dependency tree

```text
Main
├── RoomLobby
├── MatchController
│   └── MatchRoster
├── RoundController
│   ├── RoundPhase
│   ├── RoundTimer
│   ├── RoundParticipantState
│   ├── RoundOutcome
│   └── ArenaState
└── MatchAvatarManager
    ├── PlayerController instances
    ├── MatchPlayerId → Avatar (Host)
    └── PeerId → Avatar (derived per-process index)
```

### Responsibilities and ownership

| System | Owns / coordinates | Must not know |
|---|---|---|
| Main | Scene composition, event routing and spectator camera intent | Avatar instance creation/destruction or private subsystem state |
| MatchController / MatchRoster | Match score, side rotation, first-to-7 result, frozen MatchPlayer identity/Team/Slot, current PeerId bindings and Forfeit | PlayerController, Room token or Round timer |
| RoundController | Phase/timer, MatchPlayerId-keyed elimination, Prepare state reset, alive counts and outcome | PeerId, RoomMembership internals, PlayerController or Avatar registry |
| MatchAvatarManager | Avatar instantiate/register, stable Host lookup, PeerId derived index, suspend, reset and release | ResumeToken validation, Forfeit policy or Round scoring/outcomes |
| PlayerState / PlayerRuntime | Player health/life rules and source-neutral movement processing | Godot nodes, PeerId, Match identity or local devices |
| PlayerController | Player scene composition, actor facade and event forwarding | Raw input, local peer detection, RPC, or own node lifetime |
| Player adapters | Godot Input, motor, health replication, collision, presentation, local camera and ControlBinding projection | Own Domain rules, MatchPlayer identity or Avatar lifetime |
| RoomLobby | Participant membership, reservation, configuration, snapshot projection and RPC endpoint | PlayerController or gameplay state ownership |

RoundParticipantState contains domain state only. It does not retain an Avatar reference and does not call actor reset methods. On Prepare, RoundController clears non-Forfeited elimination state before raising PhaseChanged; Main uses that event and the Room snapshot to instruct MatchAvatarManager to reset each existing Avatar.

### Match transitions

**Start:** Main builds an uncommitted MatchRoster candidate from the validated Room lineup. It resets score/side rotation, then asks MatchAvatarManager to create one Avatar for every candidate MatchPlayerId. The manager rolls back partial creation on failure. Main commits the roster only after the full Avatar set exists; only then does RoomLobby complete Lobby → Match and activate RoundController.

**Reconnect:** RoomLobby validates the bearer token and reservation, then emits PlayerResumed with the old/new PeerIds. Main resolves the old peer to the existing MatchPlayerId, verifies that the manager still owns that identity's Avatar, rebinds MatchRoster, then rebinds the manager's Avatar. No new identity or Avatar is allocated. Control is restored only when Round state permits it.

**Forfeit:** Room removes the expired membership/reservation first. Main resolves the retained MatchPlayer mapping and marks Forfeit, MatchRoster releases the old PeerId mapping, MatchAvatarManager releases the Avatar, then Round marks current elimination and reevaluates Combat. Forfeited state never clears at Prepare and is excluded from alive counts and resets.

**End:** Main asks MatchAvatarManager to ReleaseAll before clearing MatchController and allowing RoomLobby to complete the transition. Session reset uses the same idempotent manager cleanup.

### Round and actor behavior

- Elimination is host-authoritative and keyed only by MatchPlayerId. The manager forwards the Avatar's depletion event with its stable ID so Main does not infer identity from a transient PeerId.
- On depletion, PlayerState becomes dead. PlayerRuntime rejects movement; PlayerHealth/PlayerPresentation/PlayerPhysicsAdapter project HP, visibility and collision. A connected Peer binding remains connected, but gameplay actions are rejected. PlayerController does not call QueueFree.
- Disconnect changes `PlayerControlBinding.IsOwnerConnected` to false and clears movement input/velocity, but does not change PlayerState or disable health/collision; the offline Avatar remains vulnerable and stationary.
- Prepare restores health, visibility, collision, position and movement on the same node. `IsOwnerConnected` is projected from the Room participant snapshot; Player Domain life state separately decides whether gameplay actions are accepted.
- A late Player/Spectator receives the existing RoomSnapshot projection and current phase RPC. No MatchPlayerId or ResumeToken is added to the snapshot; no new RPC, RoundSnapshot or countdown protocol is introduced.
- Timeout draw, first-to-7, side rotation every three played rounds and current spectator rules remain unchanged.

### Verification boundaries

Automated lifecycle tests and separate-process E2E exercise these ownership and event paths. Loopback Host/Client CI does not establish Radmin/two-machine networking, packet-loss behavior, full room capacity or human game feel. These remain separate manual acceptance gates.


## Bomb objective and world-object lifecycle

The Bomb has one canonical gameplay state owner and a separate Godot world adapter.

| Responsibility | Owner | Notes |
|---|---|---|
| Bomb phase, carrier MatchPlayerId, position, plant/defuse progress and fuse | `BombObjectiveRuntime` | Engine-independent; only Host Bomb Mode invokes state transitions |
| Initial position | Map `BombSpawnPoint` Marker2D | Exactly one marker is required; missing marker blocks Match start |
| Pickup/defuse overlap geometry | `BombWorldObject` | PickupArea monitors only while Dropped; DefuseArea monitors only while Planted/Defusing, Host-only; clients never infer overlaps |
| Objective coordination/outcomes | `BombModeController` / `BombRoundRuntime` | Validates Host actor facts, consumes domain events and feeds generic Round result |
| Input and equipment slot | Player Input Adapter / `PlayerEquipment` | Host validates replicated SelectedSlot; it controls Bomb presentation and G drop, while held-E planting is slot-independent |
| Transport and presentation replication | `BombNetwork` | Requests carry Match epoch and Round index; snapshots expose PeerIds, never MatchPlayerIds |

### Event and authority contract

- `BombWorldObject.PickupRequested` means only that a Player body overlaps the Host pickup Area2D. It is a candidate, not successful ownership.
- `BombObjectiveRuntime.EventEmitted` reports completed transitions such as BombSpawned, BombPickedUp, BombDropped, BombPlanted, BombDefused and BombDetonated. Bomb Mode consumes those events and publishes the authoritative snapshot.
- Domain state is never copied into a second mutable state machine inside the Node. The world object derives visibility, pickup availability, position and shader animation from snapshots.
- Clients instantiate the same authored scene but disable Area2D monitoring. The Host enables PickupArea only while Dropped and DefuseArea only while Planted/Defusing. Clients apply Host snapshots only; no client can infer range or decide an outcome.
- Slot selection and drop requests are Host-validated against sender PeerId, MatchPlayerId mapping, Match epoch, current Round, life/connection, carrier and selected slot. Stale Round requests are ignored.

### Lifecycle

1. Scene Ready resolves Sprite, Status, PickupArea and DefuseArea; the object is hidden and non-authoritative until Match activation.
2. Match activation enables only the Host's relevant Area2D. Prepare resets the objective and clears pickup suppression.
3. Combat creates the Round runtime and spawns one unclaimed Bomb at BombSpawnPoint. A valid pickup candidate triggers the domain transition and event.
4. Carried position follows Host Player simulation. Manual drop, death or disconnect returns the Bomb to Dropped; the former carrier is suppressed until exiting PickupArea.
5. Plant/defuse/fuse progression remains in the domain/runtime. Defuse requires a living, connected Defender inside DefuseArea while holding E; one active defuser owns progress. Releasing E, leaving range, death or disconnect cancels and resets progress. Planted visual flash and status prompt are presentation driven by replicated state, not gameplay timing.
6. Result, Prepare, Match end and session teardown stop objective processing, clear Player Bomb-slot availability and hide/reset the world object. Event subscriptions are detached before the objective is discarded.

### Failure behavior and verification

- Missing/invalid BombSpawnPoint or no valid Bomb Sites rejects Match start.
- Duplicate/late overlap requests are idempotent because the domain accepts pickup only from Dropped and allows one carrier.
- Failed/invalid slot or drop requests leave domain state unchanged.
- DefuseArea is unavailable before plant and after terminal resolution; the Host overlap query is covered by the scene integration test.
- Two-process multiplayer and owner manual pickup/slot/drop/plant/defuse acceptance remain required; headless tests and CI do not establish visual quality or physical-network acceptance.
