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


## OnlineGame session and MatchPlayer Character lifecycle

This section records the integrated ownership boundaries. Main composes feature owners; it does not own individual Character nodes.

### Ownership boundaries

| Lifetime / responsibility | Owner | Created / registered | Released / unregistered |
|---|---|---|---|
| Main application composition | `Main` scene instance | Resolves scene references, constructs/attaches Room integration controllers, connects unrelated Player/UI/session events and supplies scene references | Disposes Room integration controllers before owner teardown, unsubscribes its own events and asks each owner to reset; does not free Character nodes directly |
| Network connection | `NetworkConnection` child | ENet peer, MultiplayerAPI attachment, connection state, signal subscriptions and retry timers | Disconnect / `_ExitTree` stops timers, detaches and closes the peer |
| Room membership and reservation | `RoomLobby` via `RoomMembership` | Room participants, ResumeToken, PeerId membership and 30-second reservation | Room leave, reservation expiry or session reset; never touches CharacterController |
| Room Lobby presentation | `RoomLobbyView`, owned by `RoomLobby` | Binds the existing controls, creates LobbySlot widgets, subscribes button/drag handlers and renders RoomLobbyViewState | `RoomLobby._ExitTree` detaches facade events; View.Dispose unsubscribes controls/slots |
| Room Lobby network adapter | `RoomLobbyNetwork`, owned by `RoomLobby` | Holds the existing RoomLobby RPC Node reference, RoomReplication and outgoing RPC/session identity methods | No independent subscriptions/timers; released with RoomLobby. Inbound RPC endpoints remain on RoomLobby to preserve NodePath |
| Room integration controllers | `Main` | Constructs controllers after dependencies exist and injects `IRoomModeIntegration`; Main creates `BombRoomIntegrationAdapter` from BombMode and BombNetwork | Main calls Dispose before owner teardown; controllers hold no canonical Room/Match/Character/Round/Mode state |
| Match identity | `MatchController` / `MatchRoster` | Frozen Team/Slot, match-local MatchPlayerId and current PeerId indexes | Forfeit releases the PeerId binding; Match end clears the roster |
| Match economy | `MatchController` owns `MatchEconomyRuntime` | Created after successful MatchRoster commit; initializes one $800 wallet per MatchPlayerId | Match end/session reset clears balances, pending rewards, loss streaks and settlement records |
| Private balance projection | `MatchEconomyNetwork` child | Main initializes it with MatchController; Host projects a balance to the owning current PeerId | Match end/session reset clears the local cache; no wallet data is placed in shared snapshots |
| Round state | `RoundController` | MatchPlayerId-keyed RoundParticipantState, phase/timer and outcome state | Prepare resets non-Forfeited Round state; Match/session end clears it |
| Character lifetime and per-process lookup | `MatchCharacterManager` child | Creates authoritative Characters, registers replicated client Characters, owns MatchPlayerId and derived PeerId indexes, and subscribes to actor events | Forfeit, Match end, local session reset or manager `_ExitTree`; unregisters and queues owned nodes for deletion |
| Character Domain | `CharacterState` | HP, alive/dead invariants, damage and restore rules | Godot, Input, PeerId, Match identity or presentation |
| Character Application | `CharacterRuntime` | Player use cases, movement command buffer, 300 ms stale-input timeout and `ICharacterMotor` port | InputMap, RPC, PeerId or SceneTree |
| Character scene composition | `CharacterController` | Composes adapters, exposes actor facade and forwards Player events | Raw Input, PeerId/local-owner detection, RPC or Character lifetime |
| Player Godot adapters | Character scene children | Input, ControlBinding, simulation tick, motor, health replication, collision, presentation and local camera | Own Character Domain rules or MatchPlayer identity |
| Movement communication | `CharacterMovementNetwork` child | Movement RPC endpoint, sender validation and Player resolution | Movement simulation or Character Domain state |
| Movement communication | `CharacterMovementNetwork` child | Movement RPC endpoint and resolver supplied by Main | Stateless adapter; no per-session buffer |

`Main` is the application composition root. It constructs and disposes `RoomPlayerIntegrationController`, `RoomMatchIntegrationController` and `RoomSpectatorIntegrationController`, and composes the selected Mode through `IRoomModeIntegration`; those controllers own the explicit Room-to-Player/Match/Character/Round/Mode workflows without owning state in those systems. The Character scene has its own narrower composition root: `CharacterController` wires Character Domain/Application to Godot child adapters. See [CHARACTER-ARCHITECTURE.md](CHARACTER-ARCHITECTURE.md) for the dependency and command contracts. Main still owns unrelated Player/session/HUD coordination and delegates every Character lifetime operation to `MatchCharacterManager`. The manager is the only system allowed to instantiate, register, reset, despawn or call `QueueFree` on a gameplay Character.

### MatchCharacterManager contract

- The authoritative Host owns exactly one Character for every non-Forfeited MatchPlayer during that Player's valid Match participation.
- Host lookup is `MatchPlayerId → CharacterController`. Each process also has a derived `PeerId → CharacterController` index for routing input, combat and spectator camera targets. Clients do not receive or serialize MatchPlayerId; they reindex replicas when `PlayerControlBinding.OwnerPeerId` changes.
- `MultiplayerSpawner` remains the replication mechanism. MatchCharacterManager owns its Spawned/Despawned subscriptions and the registries around it.
- Match start creates all candidate Characters transactionally. If creation fails, the manager releases only the Characters created for that attempt; MatchController does not commit the candidate roster.
- Disconnect sets `PlayerControlBinding.IsOwnerConnected=false` and clears pending movement. It does not mutate `CharacterState`, health, collision or Character lifetime; a living disconnected Character remains stationary and vulnerable.
- Health depletion is resolved by `CharacterState`/`CharacterRuntime`. CharacterController projects the new state through CharacterHealth, CharacterAvatar and CharacterPhysicsAdapter, then reports elimination. It does not free its node; MatchCharacterManager retains the same instance for Prepare.
- Prepare resets Round state first. Main's existing Round/Character workflow asks the manager to reset the same Character from frozen Team/Slot and the current Room connection snapshot. An offline reserved Character is restored but remains owner-disconnected (`IsOwnerConnected=false`) and vulnerable.
- A valid resume rebinds the MatchPlayer's PeerId through `PlayerControlBinding.OwnerPeerId` and sets `IsOwnerConnected=true`, including when the Player remains eliminated. Character Domain rejects actions while dead; Prepare restores life. No new MatchPlayerId or Character is allocated.
- Reservation expiry is terminal Forfeit: `RoomPlayerIntegrationController` marks Match Forfeit, notifies the selected Mode through `IRoomModeIntegration`, releases that Character once, then records Round elimination. The Round excludes the Forfeited entry from future reset/alive calculations and reevaluates active Combat.
- Match end and local session reset call `ReleaseAll`; cleanup is idempotent and leaves no stale peer or MatchPlayer index.

### Disconnect scopes

- **One remote peer disconnects on the Host:** NetworkConnection emits `PeerDisconnected`; Main forwards the PeerId to RoomPlayerIntegrationController. The controller clears peer-scoped Combat/visibility state, sends the MatchPlayerId lifecycle fact through `IRoomModeIntegration.NotifyParticipantUnavailable` and peer-cache cleanup through `IRoomModeIntegration.ForgetPeer`, then asks RoomLobby to remove/reserve the participant. It suspends the same Character when a valid reservation exists or releases it otherwise. The selected Mode resolves objective consequences from its registered Character or its Entity's last authoritative position. This does not close the Host ENet peer.
- **A client loses its connection to the Host:** NetworkConnection enters Reconnecting and emits ConnectionLost. Main clears only that process's Room/Round/Combat/Match/Character state. NetworkConnection owns subsequent transport recovery.
- **The local process explicitly disconnects or exits:** Main asks MatchCharacterManager to release all local Character replicas, resets feature owners and then closes the transport via NetworkConnection.

### Shutdown order

1. Main disposes `RoomSpectatorIntegrationController`, `RoomMatchIntegrationController` and `RoomPlayerIntegrationController` so no Room events can enter cross-system workflows during teardown.
2. Main calls MatchCharacterManager.ReleaseAll. The manager unregisters lookups and actor signals, stops each Player and queues its node for deletion.
3. Main resets RoomLobby, RoundController, CombatNetwork and MatchController in isolated cleanup steps. Each feature owner clears only its own state.
4. NetworkConnection detaches and closes the local ENet peer after gameplay state has been released.
5. MatchCharacterManager._ExitTree repeats ReleaseAll safely; Room/Match/Round callbacks after reset are rejected by their inactive-session guards.
6. CharacterController._ExitTree releases its health/runtime/input event subscriptions. Each adapter releases only its own subscriptions and resources; PlayerInputAdapter changes global mouse capture only when that adapter owned local input.

NetworkConnection retains its established ENet teardown contract described below in the existing networking notes. Do not query an inactive ENet peer during teardown.

### Late callback rules

- Room validates ResumeToken and reservation before emitting PlayerResumed. `RoomPlayerIntegrationController` must find the existing MatchPlayerId and Character, rebind MatchController, then rebind the manager's existing Character. A missing Character is an invariant failure, not an instruction to spawn an ad-hoc replacement.
- A replicated `PlayerControlBinding.OwnerPeerId` change updates the manager's per-process PeerId index and removes every stale key for that exact Character.
- Health depletion on a dead Character is idempotent; RoundParticipantState records elimination once and CharacterController does not queue itself for deletion.
- Forfeit is committed before Character release and before Round reevaluation, so a synchronous Combat result or Match end cannot reset the forfeited identity.
- Cleanup exceptions are logged per operation and do not prevent unrelated owners from completing teardown.

### Verification boundaries

The lifecycle integration test covers transactional Match-start rollback, PeerId index rebind, retained elimination nodes, same-instance Prepare restoration, terminal Forfeit release, duplicate expiry and empty registries after teardown.

The separate-process E2E covers both offline-death/reset/reconnect and connected-death → Result disconnect → offline Prepare reset → reconnect-during-Prepare. It is loopback ENet, not Radmin/two-machine acceptance.


## RoomLobby ownership — Issue #24 / PR #25

This section records the refactored ownership contract. It supersedes the earlier Issue #12 implementation note in `docs/SESSION-LOG.md`, which described the original callback-based composition.

### Dependency tree

```text
Main (composition root)
├── RoomLobby : CanvasLayer
│   ├── RoomLobbyView
│   ├── RoomLobbyNetwork
│   │   └── RoomReplication
│   ├── RoomMembership
│   ├── RoomConfiguration
│   └── RoomLifecycle
├── RoomPlayerIntegrationController
├── RoomMatchIntegrationController
├── RoomSpectatorIntegrationController
├── MatchController
│   └── MatchRoster
├── RoundController
├── MatchCharacterManager
│   └── CharacterController instances
├── CombatNetwork
└── NetworkConnection
```

RoomMembership, RoomConfiguration, RoomLifecycle, RoomLobbyView and RoomLobbyNetwork are plain C# objects owned by RoomLobby; they do not need independent Godot scene lifetimes. RoomLobbyView binds/renders the UI and raises user intents. RoomLobbyNetwork owns outgoing RPC calls, session/sender identity queries and serialization through RoomReplication. Inbound RPC methods remain on the existing RoomLobby node so the peer-visible RPC path and method names do not change. RoomLobby remains the Host request/validation facade and coordinates when Room snapshots are sent.

### Responsibilities and dependency rules

| System | Owns | Must not know |
|---|---|---|
| Main | Composition, construction/disposal of Room integration controllers, unrelated event wiring and remaining Player/session/HUD coordination | Character creation/destruction and private Room subsystem state |
| MatchCharacterManager | CharacterController creation, per-process Character registry, reset, suspension, Forfeit release and Match cleanup | ResumeToken validation, RoomMembership internals or Round outcome rules |
| RoomLobby | Lobby requests, Host validation, Room state/workflow coordination and snapshot composition | CharacterController, Character lookup/spawn/despawn, RoundController or CombatNetwork |
| RoomLobbyView | UI control binding, local interaction state, rendering and typed user intents | RoomMembership mutation, Host authority decisions or RPC transport |
| RoomLobbyNetwork | Outgoing Room RPC dispatch, sender/session identity queries and snapshot/configuration serialization | Room membership rules, Host authorization or external gameplay state |
| RoomPlayerIntegrationController | Peer disconnect, Player resume and reservation-expiry workflow across Room, Match identity, Character, Combat, selected Mode via `IRoomModeIntegration`, visibility and Round owners | Canonical Room membership/token state or canonical Match/Character/Round state |
| RoomMatchIntegrationController | Room-driven Match start/end/active workflow and Match projection resync through `IRoomModeIntegration` | Canonical Match/Round/Character/Mode state |
| RoomSpectatorIntegrationController | Spectator eligibility, target selection, Player camera toggles and Host visibility target requests | Room role mutation or Character node lifetime |
| RoomMembership | Participant collection, roles, Team/Slot allocation, lineup lock and validation | RoomConfiguration, RoomLifecycle, Player nodes or networking |
| RoomConfiguration | Room settings, configuration lock and validation | Membership internals, Player nodes or networking |
| RoomLifecycle | Session active flag, Lobby/Match phase and pending Start/End transitions | Membership, configuration, Player and gameplay systems |
| RoomReplication | Snapshot/configuration serialization and deserialization | Lobby UI, membership mutation and gameplay systems |

RoomLobby passes the relevant values or participant snapshots to child adapters rather than making them depend on sibling helpers. Main uses only RoomLobby's public API/events and does not reach into RoomLobby's private state; it owns the three integration controllers and passes them the specific capabilities they need.

### Match transition flow

**Start:** RoomLobby validates Host permission, locked lineup and lineup validity. It starts a pending transition and emits `MatchStartRequested` with a copied Player participant list. `RoomMatchIntegrationController` builds the candidate MatchRoster and calls `IRoomModeIntegration.TryPrepareMatch` with shared map/timing facts. The selected adapter validates its authored setup and returns shared MatchRules before Match preparation. After Character creation and MatchRoster commit, the controller applies shared Round timing and calls `CommitMatchSetup`; only then does RoomLobby complete Match start. Every failure aborts pending Mode setup and leaves the Room in Lobby.

**End:** RoomLobby validates Host permission and begins a pending end transition. `RoomMatchIntegrationController` clears Host visibility, releases Characters, clears local Vision, ends Match state and calls `CompleteMatchEnd(true)`. RoomLifecycle commits Match → Lobby, lineup/config locks are released and the room snapshot is broadcast.

**Remote peer disconnect:** Main forwards the NetworkConnection event to `RoomPlayerIntegrationController`. The controller sends participant-unavailable and peer-cache cleanup through `IRoomModeIntegration`, then asks RoomLobby to reserve or remove the participant and suspends/releases the Character. RoomLobby never invokes Player cleanup.

**Spectator camera:** RoomLobby exposes participant role/peer IDs and emits a target-cycle intent. `RoomSpectatorIntegrationController` resolves available targets, toggles Player cameras and sends target intent through the unchanged Main RPC endpoint. RoomLobby does not resolve or retain CharacterController references.

### Lifecycle and failure invariants

- A Start/End request is accepted only when the matching phase is active and no transition is already pending.
- Match phase is not committed until `RoomMatchIntegrationController` reports successful Player spawn. A failed spawn leaves the room in Lobby and unlocks no additional state.
- A failed End completion leaves the room in Match; it does not falsely advertise Lobby while Player cleanup failed.
- ResetSession clears room-owned state and pending transitions; it does not clean up Player nodes. Main owns that cleanup sequence.
- Room snapshots preserve the existing JSON field names and values. RoomConfigurationData is the serialized DTO; RoomConfiguration is the state/validation owner.
- The existing RPC node path is unchanged. All peers still need the same application build, as before.

### Verification

The Issue #24 integration test adds direct assertions for membership allocation/capacity/role changes, duplicate slot rejection, configuration validation, transition gating and snapshot round-trip. The existing headless lifecycle test continues to exercise Host → lineup lock → Match start → Prepare/Combat/Result/Prepare → Match end and session teardown. CI evidence must be checked against the exact latest PR head SHA. Separate-peer Spectator camera and Radmin acceptance remain manual.


## Player reconnect reservation — Issue #18 / MatchPlayer Character lifecycle

### Ownership and identity

| Owner / concept | Responsibility | Must not do |
|---|---|---|
| RoomMembership / RoomLobby | Room membership, Role, editable Lobby lineup, ResumeToken and per-Player 30-second reservation deadline | Store Round elimination, access CharacterController or own Character nodes |
| MatchRoster | MatchPlayerId, frozen Team/Slot, current PeerId binding and terminal Forfeit | Store ResumeToken or retain CharacterController references |
| RoundController | RoundParticipantState keyed by MatchPlayerId, elimination/reset and alive/outcome calculation | Store PeerId or manipulate CharacterController nodes |
| MatchCharacterManager | One authoritative Host Character per valid MatchPlayer; client replica registry; stable MatchPlayerId and derived PeerId lookup; suspend/reset/release | Validate ResumeToken, decide Forfeit or calculate Round results |
| CharacterState / CharacterRuntime | Character health rules and source-neutral movement processing | Godot nodes, PeerId, Match identity or local devices |
| CharacterController | Character scene composition, actor facade and event forwarding | Raw input, local peer detection, RPC, or own node lifetime |
| Player adapters | Godot Input, motor, health replication, collision, presentation, local camera and ControlBinding projection | Own Domain rules, MatchPlayer identity or Character lifetime |
| Main | Compose Room/Match/Round/Character owners and route events | Own Character instance registry or directly add/free Player nodes |

| Concept | Meaning | Lifetime / authority |
|---|---|---|
| `PeerId` | Current ENet routing address. | Transient; changes on reconnect. |
| `RoomParticipant` | Room membership/role/connection state. | Room-session scoped; RoomMembership uses current PeerId as its key. |
| `MatchPlayerId` | Stable identity and frozen Team/Slot inside one Match. | Match-scoped; unchanged across reconnect; never serialized to RoomSnapshot. |
| `ResumeToken` | Bearer credential authorizing a valid reservation claim. | Secret, in-memory and session-scoped; never an identity or snapshot field. |
| `CharacterController` Character | Godot actor/facade instance associated with one MatchPlayer. | Owned by MatchCharacterManager for that MatchPlayer's valid Match participation. |
| `PlayerControlBinding.OwnerPeerId` | Current PeerId used for Host routing and local-owner projection. | Mutable; reindexed by MatchCharacterManager on every replicated change. |
| `PlayerControlBinding.IsOwnerConnected` | Replicated projection of whether the bound owner is currently connected. | Room/Match lifecycle sets it; not a synonym for alive or gameplay permission. |

### Character lifecycle

| Event | Room / Match / Round state | Character behavior |
|---|---|---|
| Match start | MatchRoster commits one MatchPlayerId per Player | MatchCharacterManager creates exactly one Character per MatchPlayer transactionally |
| Remote disconnect | Room reserves the existing RoomParticipant and token for 30 seconds; MatchPlayerId mapping remains | `IsOwnerConnected=false`; same Character stays at its current position, stationary and vulnerable. Character Domain life state is unchanged |
| Elimination | Round marks the MatchPlayerId eliminated once | Character Domain becomes dead; presentation is hidden and collision disabled. Peer connection projection remains independent; its node remains allocated |
| Prepare | Round clears elimination for every non-Forfeited MatchPlayer before notifying Main | Manager resets the same Character instance to frozen Team/Slot spawn and restores health/presentation; offline reservation remains owner-disconnected (`IsOwnerConnected=false`) and cannot receive gameplay commands |
| Valid resume before expiry | Room claims the token; MatchRoster rebinds old PeerId to new PeerId | Manager rebinds the existing Character; MatchPlayerId and Character instance remain unchanged. If still eliminated, `IsOwnerConnected=true` while Character Domain continues to reject gameplay actions until Prepare |
| Reservation expiry | Room removes member/token and emits expiry; Match marks terminal Forfeit; Round marks current elimination | Manager immediately releases that Character exactly once; no later Prepare/count includes the identity |
| Match end / local session reset | Match/Round/session state is cleared | Manager releases every remaining Character and empties its indexes |

Disconnect alone is not elimination. A disconnected Character remains where its owner left and can still take damage. A health-depleted Character is not freed by CharacterController: its hidden/non-interactive state represents Round elimination while MatchCharacterManager retains the node for Prepare.

### Ordering and race rules

- RoomLobby processes reservation expiry before a new Join claim. At the exact 30-second boundary, expiry wins; the old identity cannot be reclaimed.
- If a new connection requests resume before the old peer's disconnect callback, RoomLobby may queue one pending claim; it remains the sole authority for token validation and reservation timing.
- A successful resume moves the Room participant to the new PeerId before PlayerResumed is emitted. RoomPlayerIntegrationController rebinds the existing MatchController/MatchPlayer entry, then asks MatchCharacterManager to rebind that MatchPlayer's existing Character.
- The Host manager indexes each active Character by MatchPlayerId and current PeerId. Each client maintains only its derived PeerId index because MatchPlayerId is not part of the replication contract.
- Forfeit removes the old PeerId from MatchController before the Character is released. RoomPlayerIntegrationController records Round elimination after Forfeit; if Combat is active, Round reevaluates immediately. A synchronous RoundResolved/Match-end callback therefore cannot reset or count the forfeited identity.
- Repeated disconnect/resume/expiry callbacks must be idempotent. Match end and session reset can call ReleaseAll more than once without double-freeing.
- No missing-Character respawn fallback is permitted in OnPlayerResumed. A valid MatchPlayer must already own one Character; a missing reference is an invariant failure to diagnose.

### Verification

The headless lifecycle test checks stable PeerId indexing, retained elimination nodes, same-instance Prepare reset, idempotent Forfeit release and empty registries after session cleanup.

The two-process E2E runs both reservation journeys: disconnect during Combat, eliminate while offline, reset the same Character and reconnect; then eliminate while connected, disconnect during Result, reset while offline in Prepare and reconnect during that same Prepare.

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
└── MatchCharacterManager
    ├── CharacterController instances
    ├── MatchPlayerId → Character (Host)
    └── PeerId → Character (derived per-process index)
```

### Responsibilities and ownership

| System | Owns / coordinates | Must not know |
|---|---|---|
| Main | Scene composition, integration-controller construction/disposal, unrelated event routing and remaining Player/HUD workflows | Character instance creation/destruction or private subsystem state |
| MatchController / MatchRoster | Match score, side rotation, first-to-7 result, frozen MatchPlayer identity/Team/Slot, current PeerId bindings and Forfeit | CharacterController, Room token or Round timer |
| RoundController | Phase/timer, MatchPlayerId-keyed elimination, Prepare state reset, alive counts and outcome | PeerId, RoomMembership internals, CharacterController or Character registry |
| MatchCharacterManager | Character instantiate/register, stable Host lookup, PeerId derived index, suspend, reset and release | ResumeToken validation, Forfeit policy or Round scoring/outcomes |
| CharacterState / CharacterRuntime | Character health/life rules and source-neutral movement processing | Godot nodes, PeerId, Match identity or local devices |
| CharacterController | Character scene composition, actor facade and event forwarding | Raw input, local peer detection, RPC, or own node lifetime |
| Player adapters | Godot Input, motor, health replication, collision, presentation, local camera and ControlBinding projection | Own Domain rules, MatchPlayer identity or Character lifetime |
| RoomLobby | Participant membership, reservation, configuration, snapshot projection and RPC endpoint | CharacterController or gameplay state ownership |

RoundParticipantState contains domain state only. It does not retain an Character reference and does not call actor reset methods. On Prepare, RoundController clears non-Forfeited elimination state before raising PhaseChanged; Main uses that event and the Room snapshot to instruct MatchCharacterManager to reset each existing Character.

### Match transitions

**Start:** RoomMatchIntegrationController builds an uncommitted MatchRoster candidate from the validated Room lineup, validates map settings and asks MatchCharacterManager to create one Character for every candidate MatchPlayerId. The manager rolls back partial creation on failure. The controller commits the roster only after the full Character set exists; only then does RoomLobby complete Lobby → Match and activate RoundController.

**Reconnect:** RoomLobby validates the bearer token and reservation, then emits PlayerResumed with the old/new PeerIds. RoomPlayerIntegrationController resolves the old peer to the existing MatchPlayerId, verifies that the manager still owns that identity's Character, rebinds MatchController, then rebinds the manager's Character. No new identity or Character is allocated. Control is restored only when Round state permits it.

**Forfeit:** Room removes the expired membership/reservation first. RoomPlayerIntegrationController resolves the retained MatchPlayer mapping and marks Forfeit, MatchController releases the old PeerId mapping, MatchCharacterManager releases the Character, then Round marks current elimination and reevaluates Combat. Forfeited state never clears at Prepare and is excluded from alive counts and resets.

**End:** RoomMatchIntegrationController asks MatchCharacterManager to ReleaseAll before clearing MatchController and allowing RoomLobby to complete the transition. Session reset uses the same idempotent manager cleanup.

### Round and actor behavior

- Elimination is host-authoritative and keyed only by MatchPlayerId. The manager forwards the Character's depletion event with its stable ID so Main does not infer identity from a transient PeerId.
- On depletion, CharacterState becomes dead. CharacterRuntime rejects movement; CharacterHealth/CharacterAvatar/CharacterPhysicsAdapter project HP, visibility and collision. A connected Peer binding remains connected, but gameplay actions are rejected. CharacterController does not call QueueFree.
- Disconnect changes `PlayerControlBinding.IsOwnerConnected` to false and clears movement input/velocity, but does not change CharacterState or disable health/collision; the offline Character remains vulnerable and stationary.
- Prepare restores health, visibility, collision, position and movement on the same node. `IsOwnerConnected` is projected from the Room participant snapshot; Character Domain life state separately decides whether gameplay actions are accepted.
- A late Player/Spectator receives the existing RoomSnapshot projection and current phase RPC. No MatchPlayerId or ResumeToken is added to the snapshot; no new RPC, RoundSnapshot or countdown protocol is introduced.
- Timeout draw, first-to-7, side rotation every three played rounds and current spectator rules remain unchanged.

### Verification boundaries

Automated lifecycle tests and separate-process E2E exercise these ownership and event paths. Loopback Host/Client CI does not establish Radmin/two-machine networking, packet-loss behavior, full room capacity or human game feel. These remain separate manual acceptance gates.


## Game Mode and Round lifecycle

Every round-based Game Mode implements `IRoundMode`. RoundController owns Round phase, shared participant/elimination state and one sequential RoundResult commit. It locates one child Node named `Mode` and knows only the shared lifecycle/result contract; the concrete Mode owns its gameplay rules, entities, clocks and terminal conditions.

### Shared contract

| Type | Responsibility | Owner / consumer |
|---|---|---|
| `IRoundMode` | Match activation, Round begin/tick/end and completed result notification | Defined by the Round boundary; implemented by the selected Mode |
| `RoundModeStartContext` | Round index, played-Round count before start and time limit | Created by Round; read by Mode |
| `RoundModeTickContext` | Delta and Team A/Team B continuation facts | Created by Round each Host physics step; read by Mode |
| `RoundResult` | Immutable terminal result | Created by Mode; validated/committed only by Round; consumed by Match |

Round calls `SetMatchActive`, `BeginRound`, `Tick` and `EndRound` directly. Mode emits `RoundResultReady` only after deciding a terminal outcome. Round rejects results unless it is the active Host Combat Round and the result index is the next sequential Round. Duplicate/stale results cannot overwrite an accepted result.

Mode-specific commands and notifications are not part of `IRoundMode`. For example, Bomb Interact/drop requests and Bomb action/snapshot events remain in BombMode/BombNetwork; a Payload Mode may have cart/push commands; a ControlPoint Mode may have capture progress. Round does not route those feature-specific APIs.

### Responsibility and ownership

| Responsibility | Owner | Boundary |
|---|---|---|
| Round phase, participant elimination, Team continuation, lifecycle and shared result commitment | `RoundController` | Knows `IRoundMode` only; begins/ticks/ends the selected Mode and accepts its completed RoundResult. A Room adapter may send participant-unavailable facts directly through the shared contract |
| Mode rules, objective state, Mode-owned clocks and terminal outcome | Concrete Mode | Implements `IRoundMode`; may call the shared owners it needs, but cannot mutate Round participant state or commit RoundResult |
| Gameplay entity state and transitions | Entity owned by its Mode | Owns one cohesive gameplay concept; emits committed transition facts to its Mode |
| World collision/spatial facts and presentation | Feature world adapters | Reports physics facts and displays projections; does not become canonical gameplay state |
| Feature RPC/input | Feature Network adapters | Authenticates/validates transport intent, then calls the specific Mode; does not depend on Round internals |
| Composition/configuration | Main / Room integration | Selects/initializes concrete Mode and connects its feature-specific adapters/events; does not absorb gameplay rules |

### Current Bomb implementation

```text
RoundController
   │ IRoundMode
   v
BombMode
   ├── BombEntity (Domain state + plant/defuse/fuse clocks)
   ├── BombRoundOutcomeEvaluator (Bomb-specific win/timeout policy)
   ├── BombSiteArea (authored site geometry / overlap)
   ├── BombWorldObject (pickup/defuse overlaps and presentation)
   └── BombInteractionInputBuffer (Host-accepted held timestamps)

BombNetwork ── validated Bomb requests/snapshots ──> BombMode
BombMode ── RoundResultReady(RoundResult) ──> RoundController
BombMode ── action/snapshot facts ──> Main / Economy / Network

RoomPlayerIntegrationController / RoomMatchIntegrationController
    └── IRoomModeIntegration ──> BombRoomIntegrationAdapter
                                  ├── BombMode
                                  └── BombNetwork
```

- `BombEntity` owns Bomb phase, carrier MatchPlayerId, active interactor, position, progress and plant/defuse/fuse clocks. It is plain C# in `scripts/modes/bomb/domain/`, has no Godot/Match/Character/Inventory/Network/Round dependency, and exposes state through getter-only `IBombEntityState` backed by a private nested mutable implementation.
- `BombMode` validates Host Match/Character/map/input conditions, commands BombEntity, owns Bomb outcome ordering and its Combat time limit, and projects carrier state into BombWorldObject and CharacterInventory.
- `BombRoundOutcomeEvaluator` is Bomb-specific policy under `scripts/modes/bomb/domain/`. It consumes Round context and Bomb terminal events to produce a shared RoundResult; it is not a second Round controller.
- `BombWorldObject` owns physical Area2D overlaps and presentation. `BombSiteArea` reports authored site geometry/overlap. Neither decides a Round result.
- `BombNetwork` validates sender PeerId, Match epoch and Bomb Round index, then calls BombMode directly. It transports Bomb-specific intent/snapshots and does not know RoundController APIs.
- Main composes BombMode, BombNetwork and `BombRoomIntegrationAdapter`; Room controllers consume only `IRoomModeIntegration`. Main connects Bomb action events to MatchEconomy. This is a feature composition path, not a dependency from RoundController to Bomb.

### Bomb outcome order

1. At the start of a Mode tick, Bomb captures whether the objective was already planted and checks Team continuation from `RoundModeTickContext`.
2. Before plant, Draw/team-elimination outcomes take priority over a plant completing during the same simulation step.
3. BombMode validates Host actor/map/input conditions and advances BombEntity's plant/defuse/fuse clocks.
4. After plant, if no Defender can continue, Attackers win before the next fuse/defuse update. Attacker survival is no longer required.
5. Defuse completion wins for Defenders if they can continue; detonation wins for Attackers if Defenders can continue.
6. If the Bomb remains unplanted, BombMode decrements its own Combat time limit and awards Defenders on timeout. Plant completion on the time-limit boundary stops the clock before decrement; Entity checks Defuse completion before same-step fuse expiry.

BombMode emits one `RoundResultReady`; RoundController owns validation/commit. Main then commits Match score; Economy settles only after Match accepts the result and supplies payout-eligible MatchPlayerIds.

### Lifecycle and verification

1. Main resolves BombWorldObject, Bomb Sites and BombSpawnPoint and initializes BombMode with MatchController and MatchCharacterManager.
2. RoomMatchIntegrationController calls `IRoomModeIntegration.TryPrepareMatch` before Match preparation; the Bomb adapter validates the map and prepares the frozen BombModeRuleset, then commits it only after MatchRoster commit.
3. RoundController activates its `IRoundMode` child. Prepare ends Mode Round state; Combat calls `BeginRound`; each Host physics step calls `Tick`; Result/Inactive and Match teardown call `EndRound`.
4. BombNetwork routes authenticated Interact/drop requests directly to BombMode and applies Host snapshots. RoomPlayerIntegrationController reports participant-unavailable through `IRoomModeIntegration`; the Bomb adapter forwards it to BombMode. Round elimination remains a separate Round operation.
5. BombMode resets held-input state, objective state, pickup restrictions and the Inventory projection when its Round ends.

Automated coverage includes a Passive test Mode proving the generic IRoundMode lifecycle/result boundary, Bomb Entity transitions/timers/actor attribution, and the Host Bomb workflow through real Character/Area2D nodes. Host workflow uses synthetic PeerIds in one process. A dedicated separate-process Bomb RPC journey and physical two-machine/Radmin acceptance remain open.
 
## Vision module — ownership and data contracts

### Ownership

| Responsibility | Owner | Boundary |
|---|---|---|
| Map collision geometry | Map scene / map composition owner | Authors and changes existing PhysicsBody2D + CollisionShape2D nodes. Vision borrows these nodes; it does not create or mutate them. |
| Observer position and facing | Existing actor aim adapter wired by the scene composition root; for Player this is `CharacterController/Equipment/AimOrigin : CharacterAim` | Supplies `VisionObserverState` from `CharacterAim.GetOrigin()` / `GetDirection()`; Vision does not derive a duplicate aim direction or locate/own Player/Bot actors. |
| Vision profile | Resource asset selected by the composition root | Holds tunable radius, field of view, ray count, occluder mask and presentation colors. |
| Map geometry read/cache | VisionOccluderSource, owned by VisionController | Reads supported CollisionShape2D geometry and current transforms; refreshes membership/shape data only when the map owner requests it. |
| Visibility calculation | VisibilityPolygonCalculator | Accepts observer/configuration/geometry data and returns a world-space polygon; physics raycasts decide actual obstruction. |
| Current result and coordination | VisionController | Owns the current VisionFrame, calls the source/calculator and publishes the result. |
| Visual projection | VisibilityRenderer | Converts world-space points into its local coordinates and updates only its own Polygon2D nodes. |
| Scene wiring / lifetime | The scene root that composes the observer, map, VisionController and renderer | Initializes dependencies, forwards observer data, connects/disconnects events and asks Vision to refresh after map geometry changes. |

### Input and output contracts

- The composition root supplies `VisionObserverState(Position, FacingDirection, ExcludedBody)`; position and direction are world-space. For Player, resolve the existing `CharacterAim` at `Equipment/AimOrigin` relative to the `CharacterController` actor root, call `GetOrigin()` / `GetDirection()`, and pass the actor root as the optional borrowed exclusion body.
- The composition root supplies the existing map root and a `VisionProfile` during initialization. Vision does not search the global scene tree or use hard-coded paths to find external systems.
- VisionOccluderSource reads existing map collision shapes selected by the profile's physics layer mask. It caches local corner data for supported shapes, then applies each shape's current GlobalTransform when producing world-space corners.
- PhysicsDirectSpaceState2D raycasts determine the nearest actual hit. Corner samples improve polygon edge fidelity; they do not replace collision queries.
- VisionController publishes `FrameUpdated(VisionFrame)` once per physics update when observer input is available. Consumers may subscribe to this event or query `CurrentFrame` / `IsPointVisible(worldPosition)`. These APIs share one calculation; consumers must not recalculate visibility independently.
- VisionFrame polygon coordinates are always world-space. VisibilityRenderer owns the conversion into its own local-space Polygon2D coordinates.
- FrameUpdated is a synchronous local C# event, not a network message or global event bus. Consumers own their subscriptions and must unsubscribe before their lifetime ends.

### Map refresh and lifecycle

- Initialize only after the map and Vision nodes are inside the scene tree and share a World2D. Failed initialization returns an error and does not start processing.
- Existing collider movement/rotation and collision-layer changes are read live. Add/remove operations and changes to shape dimensions/type require the map owner to call `RefreshMapGeometry()`; no parallel map database or automatic polling system is introduced.
- On map/scene teardown, Vision stops processing, clears its current frame, releases borrowed references and clears event subscriptions.
- Unsupported shape types remain physical blockers through raycasts but contribute no corner samples. This limitation is reported once until map geometry is refreshed.
- Current implementation is local calculation/presentation only. It does not authorize gameplay visibility, filter replicated Player state or change the host-authoritative network protocol.

## Local Vision runtime — Issue #62 / PR #64

- `VisionMapSettings` is authored under the map root and selects the map's `VisionProfile`. The map owns its collider geometry; Vision borrows the map root and never changes its collision objects.
- `RoomMatchIntegrationController` reads and validates the map profile before Match start, then initializes one `LocalVisionAdapter` for this process's game viewport. The adapter may apply a new profile for the same map on a later Match.
- `PlayerLocalViewAdapter` remains the camera owner. It emits `CameraActiveChanged` only when its Camera2D toggles. CharacterController forwards the event; MatchCharacterManager subscribes/unsubscribes with Character registration and forwards the active Player camera to Main.
- `LocalVisionAdapter` borrows the active CharacterAim, actor body and map root. It owns one VisionController/VisibilityRenderer pair for the viewport and updates the neutral `VisionObserverState` from CharacterAim. It does not own Player, camera, map, Character lookup or Character lifetime.
- Because each process has one active game camera, there is one map-geometry cache and one visibility renderer per process, not one copy per replicated Character. Switching to a Spectator/eliminated-player target replaces the observer; camera deactivation clears the polygons, and MatchCharacterManager always revokes an Character as a possible observer before unregistering it. Late camera-off events from an old target cannot clear the new target.
- MatchCharacterManager remains the only Character registry/lifetime owner. Main remains the composition root and only routes the manager's camera event into LocalVisionAdapter.
- This runtime is local presentation only. MultiplayerSynchronizer continues replicating Player transforms to connected peers; the overlay is not server authority and does not hide replicated information. Host-side visibility filtering requires a separate network design and acceptance matrix.


## Match economy and private wallet lifecycle — Issue #86

### Ownership and initialization

- `MatchController.CommitMatchStart` creates `MatchEconomyRuntime` from the exact committed `MatchRoster`. Each MatchPlayerId receives $800. Failed/uncommitted Match starts do not create wallets.
- `MatchEconomyRuntime` owns wallet balances, pending personal reward totals, per-Team loss streaks, active Round identity and settled Round identities. It borrows the MatchRoster for stable identity and Forfeit eligibility; it does not own the roster or Match score.
- `MatchEconomyNetwork` is a scene child initialized by Main with MatchController. It owns only the local projected balance cache and the RPC/epoch boundary, not wallet state.
- Main starts the Economy Round when the Host enters Combat. It forwards Host-resolved kill and successful Bomb action facts; it does not calculate reward values or mutate wallet balances directly.

### Reward and settlement order

1. On a successful Combat shot, CombatNetwork resolves the sender's Player and MatchPlayerId on the Host. The selected authoritative item supplies its WeaponDefinition ItemId; DamageInfo carries both facts through CharacterController.
2. On lethal damage, CharacterController emits the damage context before its normal elimination event. MatchCharacterManager resolves the victim MatchPlayerId and Main records a deduplicated kill reward against the active Economy Round.
3. BombEntity emits the successful Plant/Defuse event with the actor MatchPlayerId before clearing carrier/interactor. BombMode consumes the Entity event and forwards the trusted action fact to Main.
4. RoundController commits its RoundResult. Main calls MatchController.RecordRoundResult first; only after acceptance does it pass the RoundController's non-Forfeited participant IDs to MatchEconomyRuntime.TrySettleRound.
5. Economy calculates Team payouts and personal credits without changing Match score. A Round identity can settle once; stale action callbacks after settlement are rejected.
6. After settlement, MatchEconomyNetwork sends each connected owner only their own current balance. Host reads its own authoritative wallet locally.

### Disconnect, Forfeit and cleanup

- A valid disconnected reservation remains in the active Round participant set and keeps its wallet. On successful resume, RoomPlayerIntegrationController rebinds the existing MatchPlayerId to the new PeerId and MatchEconomyNetwork republishes that wallet.
- Terminal Forfeit removes the Player from subsequent Round payout eligibility. No later Team payout is awarded. Personal rewards already earned before Forfeit remain earned; no new action reward can be recorded for a Forfeited actor.
- Death, Prepare reset and Character replacement do not touch MatchEconomyRuntime.
- Match end clears Economy with MatchController.EndMatch. Session reset calls MatchEconomyNetwork.ResetSession and MatchController.ResetSession before transport teardown. Cleanup is idempotent; the network cache is not an alternate source of wallet truth.


### Match economy settlement failure and traceability

- `MatchEconomyRuntime.TrySettleRound` validates participants and prepares every resulting balance before mutating any wallet. A rejected settlement leaves balances, loss streaks and the active Round unchanged.
- `Main` invokes settlement only after `MatchController.RecordRoundResult` accepts the result. If a Round cannot begin its economy window, the Match rejects the result, or settlement fails, the Host ends the active Match rather than allowing another Round to continue with score/wallet divergence.
- A successful settlement returns a per-Player breakdown (previous balance, Team payout, personal reward and resulting balance) plus the Team loss-streak transition. Main logs this once after the authoritative mutation and then publishes owner-only balances.
- This is a fail-closed invariant path, not a retry queue or persistent transaction system. A failure ends the current Match and is visible in the Host log; no automatic replay is attempted.
