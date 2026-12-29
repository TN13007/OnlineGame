# Player Flow Contracts

**Status:** proposed target contracts; not implemented or approved for runtime refactoring.  
**As-built baseline:** `main` at `68bf32af5a4998b954cd3875a5af091eb7735d6c`.  
**Related:** [Player Architecture](PLAYER-ARCHITECTURE.md), [Architecture Map](ARCHITECTURE-MAP.md), [Dependency Matrix](DEPENDENCY-MATRIX.md), [System Lifecycle](SYSTEM-LIFECYCLE.md).

## 1. Objective and scope

Define the business contracts between the Player actor and its neighboring systems before extracting Flow Handlers or changing source dependencies.

The target is:
- A system sees only the Player capability required by its business flow, not Player scene internals.
- Each cross-system workflow has one explicit coordinator/owner.
- The Player remains the canonical owner of Player health, movement intent, carried Inventory and Player-local presentation state.
- Match, Room, Round, Bomb, Combat, Network and UI do not acquire ownership of Player state by calling a public child Node.
- Existing behavior, RPC semantics, replication paths and approved gameplay rules remain unchanged until separately approved and tested.

This document distinguishes **As-built** from **Proposed**. The contract names below are semantic names, not a claim that these interfaces already exist.

## 2. Communication rules

### 2.1 Direct calls and Flow Handlers

1. A cross-system business flow is coordinated by one named Flow Handler/Application Service in the feature that owns that workflow.
2. The Handler is active: it chooses the order of calls, evaluates workflow-level preconditions, handles results/failures and decides which capability to invoke next.
3. A Handler does not own another system's state or bypass that system's invariants. It calls narrow Ports/Contracts.
4. A system may expose a capability directly when the operation is a single cohesive command/query and no multi-system workflow exists. Do not add a Handler that only forwards one method call.
5. A Handler is named after the business use case (for example, Combat Shot or Item Pickup), never merely after a pair of classes (for example, PlayerToInventoryHandler).
6. Handlers belong to feature/application composition, not inside Player. Player implements capabilities but does not know which feature consumes them.

### 2.2 Events

Events are upward notifications only:
- A child reports a fact/request to its parent composition boundary.
- A subsystem reports an outcome or projection invalidation to its parent or a higher application/UI layer.
- A parent may handle the notification or forward it upward; it must not turn the event into an implicit peer-to-peer dependency.

Events are not:
- A substitute for a command that expects acceptance/rejection.
- A substitute for a query that needs an immediate answer.
- A way for one peer subsystem to discover and call another peer subsystem.
- A global event bus or hidden service locator.

Use a direct typed call for command/query/result within a business flow. Use an event only when a higher layer needs to be notified that something happened or a view should refresh.

### 2.3 Contract shape

A contract should make these explicit:
- **Command:** requested state transition; returns an acceptance/result when the caller needs to know whether it succeeded.
- **Query:** read-only facts needed by the caller.
- **Result:** confirmed outcome, not merely submitted intent.
- **Notification:** upward fact/invalidation for a parent or UI.
- **Authority:** who authenticates the caller and who owns the invariant.
- **Identity:** use MatchPlayerId for Match identity, PeerId only for current transport routing, ItemId for item type and InstanceId for a carried instance.

Do not expose Godot child Nodes, mutable collections, raw runtime objects or an entire PlayerController as a feature contract.

## 3. Player's canonical responsibilities

| Responsibility | Canonical owner | Contract exposed outside Player |
|---|---|---|
| HP, alive/dead and damage application | Player Domain: PlayerState through PlayerRuntime | Damage command and read-only life/health query |
| Movement intent validation, normalization, buffering and timeout | Player Application: PlayerRuntime | Movement command and movement/spatial query |
| Physical transform, collision and motor execution | Player Godot adapters | Read-only world-space facts; no external writes to motor internals |
| Aim origin/direction and local shot intent capture | PlayerAim / PlayerInputAdapter | Aim/spatial query and upward shot-intent notification |
| Carried-item membership, four shared slots, stack quantity and selection | PlayerInventory | Inventory commands and read-only inventory queries |
| Weapon cooldown, spread, raycast and shot presentation | Each weapon runtime instance | Combat capability; do not expose its Node or mutable internals |
| Player local camera, body, health-label and physics projection | Player adapters | Narrow presentation commands only where another owner has a legitimate reason |
| Match identity, Team/Slot policy, PeerId binding and Forfeit | MatchController / MatchRoster | Not Player-owned; resolve through Match/Avatar boundary |
| Avatar creation, registration, reset, rebind and release | MatchAvatarManager | Lifecycle operations on the Player actor facade; never transfer node lifetime to Player |
| Bomb carrier/objective state and objective rules | BombObjectiveRuntime | Bomb feature contract; Inventory only mirrors the carried objective |
| Network sender authentication and RPC transport | Feature Network adapters | Authenticated commands enter the relevant flow/Player contract |
| HUD formatting and local UI policy | UI/application presentation | Read-only Player HUD projection plus upward invalidation notification |

Player must not depend on Room, Match, Round, Economy, Bomb, CombatNetwork, PeerId, UI or global application composition.

## 4. Proposed Player-facing capability contracts

These are separate capabilities. A consumer receives only the one it needs; there is no universal `IPlayer` interface.

| Contract | Minimum business surface | Caller(s) | Player remains responsible for |
|---|---|---|---|
| `IPlayerMovementCommands` | Submit normalized movement intent; clear pending movement | PlayerMovementNetwork after Host authentication; local Player input adapter | Finite-value validation, normalization, stale-input policy, command buffer |
| `IPlayerLifeQuery` | IsAlive, current/max health | Combat, Bomb, Round integration, HUD | Canonical life/health state |
| `IPlayerDamageReceiver` | Apply typed `DamageInfo`; return/notify confirmed damage outcome as appropriate | Authoritative damage source / Combat | Applying Player HP rules and emitting depletion facts |
| `IPlayerCombatActions` | Resolve authoritative shot from aim input; confirm/reject local shot; show remote shot | Combat flow | Resolve through currently selected carried weapon; keep shot correlation and weapon runtime details private |
| `IPlayerSpatialQuery` | Position, velocity, facing/aim origin/direction, visibility bounds | Bomb/interaction and Vision | Return facts from the Player actor and Aim adapter; no Match policy |
| `IPlayerInventoryCommands` | Select a carried InstanceId; add/remove an entry or stack quantity through validated owner APIs | Inventory Network, item transfer or feature flow | Slot capacity, uniqueness, stack limits, selection invariants |
| `IPlayerInventoryQuery` | Free/used slots, item membership, selected InstanceId, quantity and immutable carried-item snapshot | Bomb, Shop/Item flows, HUD | Return read-only snapshots; never expose mutable Entry or IUsableItem |
| `IPlayerAvatarLifecycle` | Reset for Prepare; stop local/simulation processing; apply owner-connection binding and approved actor presentation changes | MatchAvatarManager only | Apply the requested Player-local reset/projection; does not create/free itself |
| `IPlayerHudReadModel` | Immutable health/inventory display snapshot | Local HUD/UI | Produce a view-safe projection without transferring Inventory ownership |

### Contract constraints

- Split command and query interfaces when a caller needs only one side; a consumer should not receive mutation authority just to display data.
- `IPlayerDamageReceiver` should reuse the existing typed `DamageInfo` concept and `IDamageable` boundary where possible; do not create a second damage vocabulary.
- Inventory commands must distinguish all-or-nothing operations from partial stack acceptance. A purchase/transfer flow must not mistake partial `TryAddQuantity` acceptance for a successful full purchase.
- Inventory snapshots contain stable IDs and values, not Godot Nodes or live `IUsableItem` references.
- The Bomb entry is a projection of BombObjectiveRuntime's carrier state. Inventory membership must never grant or revoke objective ownership independently.
- Player ports must not accept caller-supplied MatchPlayerId/PeerId as proof of identity. The caller/Host resolves and authenticates identity before invoking a command.
- Replicated properties are projections, not public command APIs. In particular, setting `SelectedItemInstanceId` directly is not a substitute for validated selection.

## 5. Neighbor responsibilities and flow ownership

| Neighbor | What it needs from Player | What it must not do | Flow / contract owner |
|---|---|---|---|
| **PlayerMovementNetwork** | Movement command capability | Read InputMap, change PlayerRuntime state directly or inspect Player child Nodes | Network adapter authenticates sender; PlayerRuntime owns movement command semantics. A separate Flow Handler is unnecessary while this remains a single-Player command. |
| **CombatNetwork** | Combat action capability, life/owner facts and shot result | Reach Inventory/Aim/Weapon child Nodes or decide Player HP rules | Proposed `CombatShotFlowHandler` owns accepted-shot workflow; CombatNetwork owns RPC, sender validation, request sequencing and transport. Weapon runtime still owns its firing mechanics and submits typed damage to `IDamageable`. |
| **PlayerInventoryNetwork** | Inventory selection command | Mutate SelectedItemInstanceId directly or own slot/stack rules | Network adapter authenticates sender and epoch; PlayerInventory owns membership/selection invariant. A separate Handler is unnecessary for the current one-command flow. |
| **BombModeController / Bomb flow** | Life and spatial facts; narrow Inventory query/command for projecting the Bomb entry | Own Player movement/HP/Inventory rules or infer Bomb carrier from Inventory | BombObjectiveRuntime owns objective truth. The Bomb integration flow owns objective transitions and projection into Inventory. BombModeController currently performs this coordination; do not add a second coordinator until responsibilities are separated by evidence. |
| **MatchAvatarManager** | Actor lifecycle capability and actor registration facts | Own Player health/movement/Inventory rules | MatchAvatarManager remains the Avatar lifecycle/registry owner. It is already the explicit lifecycle coordinator; do not wrap it in another pass-through Handler. |
| **MatchController / MatchRoster** | No direct Player component access | Store PlayerController as Match identity or depend on Player scene structure | Match owns MatchPlayerId, Team/Slot, PeerId binding and Forfeit. MatchAvatarManager bridges Match identity to the world Avatar. |
| **RoomLobby** | No Player contract | Read or mutate Player actor state | Room owns Room membership, role, reservation and reconnect claim. It communicates Match participant facts, not Player scene references. |
| **RoundController** | No direct Player component access | Own Player HP or Avatar Node lifetime | Round owns phase, elimination/result and payout eligibility by MatchPlayerId. Main/application composition asks MatchAvatarManager to apply lifecycle operations. |
| **Vision** | Spatial/aim query and replication-visibility capability | Inspect arbitrary Player child nodes or own Player transform | Vision owns visibility policy and geometry; Player supplies facts and the narrow per-recipient presentation/replication operation. |
| **HUD/UI** | Immutable HUD read model and upward change notification | Read `Player.Inventory`, `Player.Health` or child Nodes directly | UI owns display policy. Main/composition may bind the local Player projection to the HUD. |
| **Item runtime / damage source** | Existing typed damage-receiver capability on target | Mutate PlayerState or Health adapter directly | Damage source owns hit/source facts; Player owns HP application. `IDamageable.TakeDamage(DamageInfo)` is already the right kind of narrow contract. |
| **Shop / purchase (future)** | Inventory capacity/membership commands and read queries | Mutate Inventory directly or let Player own Wallet/prices | A future PurchaseFlowHandler would coordinate Shop rules, Match wallet and Inventory; not implemented or needed for this task. |

## 6. Flow ownership: which Handlers are justified?

A Handler is justified when a business operation coordinates multiple owners or has a meaningful ordered workflow. It is not required for every call edge.

| Flow | Proposed owner | Reason |
|---|---|---|
| Authoritative shot | `CombatShotFlowHandler` | Combines authenticated shot intent, Player's selected weapon capability, shot result, target damage and result feedback. Keep weapon-specific cooldown/spread/raycast in the weapon runtime. |
| Bomb pickup/drop/plant/defuse | Existing Bomb integration flow (currently `BombModeController`, with `BombObjectiveRuntime` as rule owner) | Coordinates map/actor facts, objective transitions, Round ordering, network snapshot and Player Inventory projection. |
| Avatar create/reset/rebind/release | `MatchAvatarManager` | One cohesive lifecycle/registry owner already exists. |
| Purchase | Future `PurchaseFlowHandler` | Will coordinate Shop eligibility, Match wallet and Player Inventory atomically when Shop is implemented. |
| Movement command | `PlayerRuntime` plus feature Network adapter | One Player-owned command, not a multi-owner business workflow. |
| Inventory selection | `PlayerInventory` plus feature Network adapter | One Player-owned invariant after sender validation. |
| Vision evaluation | Vision coordinator | It is a read/policy calculation, not a Player-owned gameplay workflow. |
| HUD refresh | UI/application presentation | A view projection, not a gameplay Flow Handler. |

Do not create `PlayerToCombatHandler`, `PlayerToInventoryHandler` or a universal `PlayerFlowHandler`. The Handler name and location follow the business capability being orchestrated.

## 7. Event contract and upward propagation

The intended notification path is:

```text
Player child adapter
      | upward event within Player composition
      v
PlayerController
      | actor-level notification
      v
MatchAvatarManager (identity/lifecycle boundary; may relay)
      | upward notification
      v
Main / application composition
      | handles or forwards to UI / feature entry point
      v
HUD or other higher-level presentation
```

Rules:
- A Player event reports a typed fact or intent, for example shot requested, eliminated, inventory projection changed or camera state changed.
- The event does not mean the requested gameplay action was accepted. The receiving feature flow returns/records the authoritative result separately.
- UI events should invalidate or update a view projection; UI must query the current immutable snapshot rather than reconstruct domain state from event ordering.
- Peer-to-peer feature coordination must use direct Handler/Port calls, not event subscription chains.
- Do not add a global EventBus. Keep subscriptions explicit and owned by the subscribing parent; unsubscribe at the existing lifecycle boundary.

## 8. As-built coupling to remove from public use

The following are verified implementation facts at the stated baseline. They are not an authorization to change them in this documentation task.

| Current access/path | Problem | Proposed contract replacement |
|---|---|---|
| External callers use `PlayerController.Inventory`, `Aim` or `ControlBinding` | Exposes scene composition and child implementation details | Capability-specific command/query ports on the Player actor facade |
| Combat calls Player shot methods while other code can inspect Inventory/Aim | Combat consumer knows more than its business need | `IPlayerCombatActions` and `IPlayerLifeQuery` |
| Movement adapter resolves a concrete `PlayerController` | Transport boundary depends on actor class | Resolver returns the movement capability for the authenticated actor |
| Inventory Network reaches `player.Inventory.TrySelectItem` | Network feature knows the Inventory child path/API | `IPlayerInventoryCommands` |
| Bomb Mode reads Player fields and directly adds/removes Bomb entry | Mode integration knows Player scene and Inventory API | `IPlayerSpatialQuery` plus narrow Inventory projection capability |
| Vision reads Player/Aim and controls replication visibility | Vision knows actor internals in addition to visibility policy | `IPlayerSpatialQuery` and `IPlayerReplicationVisibility` |
| Main reads Health/Inventory child state for HUD | UI/composition reaches through the actor into implementation | `IPlayerHudReadModel` plus upward projection-changed notification |
| MatchAvatarManager relays Player actor events as well as owning lifecycle | Lifecycle registry also acts as a broad event relay | Keep lifecycle ownership; later assess a dedicated actor-notification bridge only if it reduces coupling without adding a second registry |

The first migration target should be removing external child-component access, not splitting PlayerController or replacing all existing classes.

## 9. Composition and dependency rules

- PlayerController remains the Player scene composition root and actor facade. It implements/adapts the Player-facing capability ports and hides child Nodes.
- Feature Handlers are constructed by the application/scene composition root and receive only the required ports. They do not locate nodes by path or query a global registry.
- Network adapters authenticate sender/epoch and resolve stable Match identity before invoking a feature flow. A Player port is not an authorization mechanism.
- MatchAvatarManager remains the only owner of gameplay Avatar Node creation, registration, reset/rebind orchestration and release.
- Main wires dependencies, handles upward application notifications and connects UI projections. It should not become the owner of Combat, Inventory, Bomb or Player business rules.
- Keep direct dependencies one-way. Player does not call upward into Main/Match/Room. Match/Room/Round do not reach into Player children.
- Use typed immutable command/result/snapshot objects at boundaries. Avoid stringly typed commands except where the current serialized ItemId/InstanceId contract requires strings.

## 10. Migration order and acceptance criteria

This is a proposed sequence, not an implementation plan approval.

1. **Freeze business ownership:** confirm the responsibility table and unresolved contracts below.
2. **Define typed contracts:** command/query/result/snapshot types and authority rules; add contract-level tests before changing callers.
3. **Hide Player child components:** keep current PlayerController behavior while exposing only approved capability ports.
4. **Migrate one consumer at a time:** Inventory Network, Movement Network, Combat, Bomb, Vision, then HUD/lifecycle as appropriate. Avoid a broad simultaneous rewrite.
5. **Extract only justified Handlers:** begin with Combat Shot if its ordered workflow can be separated from RPC transport without moving weapon mechanics or damage ownership.
6. **Remove obsolete public child accessors** only after all consumers/tests migrate.
7. **Verify:** domain/unit tests, Godot scene tests, Host/Client process tests for RPC/replication, and manual 2v2 acceptance where presentation or gameplay behavior changes.

Acceptance criteria:
- No feature outside Player reads or writes Player child components directly.
- Every cross-system gameplay workflow has one named owner and explicit entry point.
- Every Player-facing dependency is a narrow, typed capability; no universal `IPlayer` interface.
- Commands return an acceptance/result where the caller must branch on success.
- Queries return immutable values/snapshots, not mutable internal objects.
- Events only propagate upward and carry facts/invalidation, not hidden commands.
- Host authentication and Match/Peer identity resolution remain outside Player Domain and before mutation.
- Existing gameplay, replication, RPC and reconnect behavior remains unchanged unless separately approved.
- Tests prove rejection, duplicate/stale requests, invalid identity, missing capability and cleanup/lifecycle paths.

## 11. Open decisions before implementation

1. **Combat boundary:** Should authoritative hit resolution remain inside the selected weapon runtime (current behavior), or should the weapon return a hit candidate and let CombatShotFlowHandler apply damage? This changes damage ownership and test seams; do not choose silently.
2. **Damage result contract:** Should `IDamageable.TakeDamage(DamageInfo)` remain void plus upward elimination notification, or return a typed `DamageResult` synchronously? The choice affects kill attribution and reward ordering.
3. **Inventory transfer semantics:** Which commands must be all-or-nothing (purchase, pickup, drop) versus partial (stack fill)? Existing `TryAddQuantity` can partially accept.
4. **HUD projection shape:** Which values are actually needed by the current HUD? Keep the first snapshot minimal; do not expose the whole Inventory.
5. **Avatar lifecycle surface:** Which operations should remain direct methods on PlayerController versus a dedicated lifecycle capability implemented by it? Preserve MatchAvatarManager as the sole node-lifetime owner either way.

No code or runtime contract has been changed by this proposal. Each open decision that changes ownership, public API, replication, or behavior requires owner approval under [WORKFLOW.md](WORKFLOW.md).
