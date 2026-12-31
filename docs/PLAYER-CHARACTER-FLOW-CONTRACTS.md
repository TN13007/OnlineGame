# Player–Character Flow Contracts

**Status:** proposed target contracts; not implemented or approved for runtime refactoring.  
**As-built baseline before the current rename:** `main` at `d4312128e8a52b0effa3ed1eba1b8fdee6681e1b`.  
**Related:** [Character Architecture](CHARACTER-ARCHITECTURE.md), [Architecture Map](ARCHITECTURE-MAP.md), [Dependency Matrix](DEPENDENCY-MATRIX.md), [System Lifecycle](SYSTEM-LIFECYCLE.md).

## Terminology

- **Player** is the Room/Match participant identity and control source. It owns participation facts such as role, Team/Slot, stable MatchPlayerId, current PeerId binding, connection/reconnect and Forfeit state. PeerId is a rebindable transport address, not durable identity.
- **Character** is the in-world gameplay actor (`CharacterController : CharacterBody2D`) and owns gameplay state and physical interaction: movement, collision, health/life, Armor, Inventory and combat capabilities.
- **Avatar** is the visual child (`CharacterAvatar : Node2D`, scene node named `Avatar`) of Character. It only projects state into rendering; it is not an actor, identity, gameplay-state owner or lifecycle owner.

## 1. Objective and scope

Define the business contracts between Player identity/control, the Character gameplay actor and neighboring systems before extracting Flow Handlers or changing source dependencies.

The target is:
- A system sees only the Player capability required by its business flow, not Character scene internals.
- Each cross-system workflow has one explicit coordinator/owner.
- Character remains the canonical owner of health, movement, carried Inventory, combat and world-space gameplay state. Player owns participation identity and control binding.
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
6. Handlers belong to feature/application composition, not inside Character. Character implements gameplay capabilities but does not know which feature consumes them.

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

Do not expose Godot child Nodes, mutable collections, raw runtime objects or an entire CharacterController as a feature contract.

## 3. Character's canonical responsibilities

| Responsibility | Canonical owner | Contract exposed outside Character |
|---|---|---|
| HP, alive/dead and HP damage application | Character Domain: CharacterState through CharacterHealthService | Damage command and read-only life/health query |
| Movement intent validation, normalization, buffering and timeout | Character Application: CharacterRuntime | Movement command and movement/spatial query |
| Physical transform, collision and motor execution | Character Godot adapters | Read-only world-space facts; no external writes to motor internals |
| Aim origin/direction and local shot intent capture | CharacterAim / PlayerInputAdapter | Aim/spatial query and upward shot-intent notification |
| Carried-item membership, four shared slots, stack quantity and selection | CharacterInventory | Inventory commands and read-only inventory queries |
| Weapon cooldown, spread, raycast and shot presentation | Each weapon runtime instance | Combat capability; do not expose its Node or mutable internals |
| Local Player camera ownership and input/control binding | `PlayerLocalViewAdapter` / `PlayerControlBinding` | Read-only ownership facts and camera-activation notification |
| Character body, Avatar health-label and collision projection | `CharacterController` / `CharacterAvatar` / `CharacterPhysicsAdapter` | Narrow projection commands only where another owner has a legitimate reason |
| Match identity, Team/Slot policy, PeerId binding and Forfeit | MatchController / MatchRoster | Match owns stable Player identity and routing; resolve Characters through MatchCharacterManager |
| Character creation, registration, reset, rebind and release | MatchCharacterManager | Lifecycle operations on the Character actor facade; never transfer node lifetime to Player |
| Bomb carrier/objective state and objective rules | BombEntity | Bomb feature contract; Inventory only mirrors the carried objective |
| Network sender authentication and RPC transport | Feature Network adapters | Authenticated commands enter the relevant flow/Player contract |
| HUD formatting and local UI policy | UI/application presentation | Read-only Character HUD projection plus upward invalidation notification |

Character gameplay rules must not depend on Room, Match, Round, Economy, Bomb, CombatNetwork, PeerId, UI or global application composition. Player identity and control binding are supplied through the scene adapters.

## 4. Proposed Character-facing capability contracts

These are separate capabilities. A consumer receives only the one it needs; there is no universal `ICharacter` interface.

| Contract | Minimum business surface | Caller(s) | Character remains responsible for |
|---|---|---|---|
| `ICharacterMovementCommands` | Submit normalized movement intent; clear pending movement | CharacterMovementNetwork after Host authentication; local Player input adapter | Finite-value validation, normalization, stale-input policy, command buffer |
| `ICharacterLifeQuery` | IsAlive, current/max health | Combat, Bomb, Round integration, HUD | Canonical life/health state |
| `ICharacterDamageReceiver` | `DamageApplicationResult TakeDamage(DamageInfo)`; synchronous authoritative result | Host-authoritative damage source / Weapon runtime | Directional mitigation, HP application and upward depletion fact |
| `ICharacterCombatActions` | Resolve authoritative shot from aim input; confirm/reject local shot; show remote shot | Combat flow | Resolve through currently selected carried weapon; keep shot correlation and weapon runtime details private |
| `ICharacterSpatialQuery` | Position, velocity, facing/aim origin/direction, visibility bounds | Bomb/interaction and Vision | Return facts from the Character actor and Aim adapter; no Match policy |
| `ICharacterInventoryCommands` | Select a carried InstanceId; add/remove an entry or stack quantity through validated owner APIs | Inventory Network, item transfer or feature flow | Slot capacity, uniqueness, stack limits, selection invariants |
| `ICharacterInventoryQuery` | Free/used slots, item membership, selected InstanceId, quantity and immutable carried-item snapshot | Bomb, Shop/Item flows, HUD | Return read-only snapshots; never expose mutable Entry or live item runtime objects |
| `ICharacterLifecycle` | Reset for Prepare; stop local/simulation processing; apply owner-connection binding and approved actor presentation changes | MatchCharacterManager only | Apply the requested Character-local reset/projection; does not create/free itself |
| `ICharacterHudReadModel` | Immutable health/inventory display snapshot | Local HUD/UI | Produce a view-safe projection without transferring Inventory ownership |

### Contract constraints

- Split command and query interfaces when a caller needs only one side; a consumer should not receive mutation authority just to display data.
- `ICharacterDamageReceiver` reuses `DamageInfo` and the existing `IDamageable` boundary. Change the return contract to `DamageApplicationResult`; do not create a second damage vocabulary.
- `DamageInfo` must include the actual world-space hit travel direction, in addition to hit point and surface normal. The direction is produced by the authoritative weapon after spread; a surface normal is not a substitute for incoming direction.
- `DamageApplicationResult` is returned synchronously to the damage source. It reports requested, absorbed and HP-applied damage, previous/current HP and depletion. It does not expose Armor component internals or become a network payload.
- Inventory commands must distinguish all-or-nothing operations from partial stack acceptance. A purchase/transfer flow must not mistake partial `TryAddQuantity` acceptance for a successful full purchase.
- Inventory snapshots contain stable IDs and values, not Godot Nodes or live item runtime references.
- The Bomb entry is a projection of BombEntity's carrier state. Inventory membership must never grant or revoke objective ownership independently.
- Player ports must not accept caller-supplied MatchPlayerId/PeerId as proof of identity. The caller/Host resolves and authenticates identity before invoking a command.
- Replicated properties are projections, not public command APIs. In particular, setting `SelectedItemInstanceId` directly is not a substitute for validated selection.

## 5. Neighbor responsibilities and flow ownership

| Neighbor | What it needs from Player | What it must not do | Flow / contract owner |
|---|---|---|---|
| **CharacterMovementNetwork** | Movement command capability | Read InputMap, change CharacterRuntime state directly or inspect Player child Nodes | Network adapter authenticates sender; CharacterRuntime owns movement command semantics. A separate Flow Handler is unnecessary while this remains a single-Player command. |
| **CombatNetwork** | Authenticated combat intents, narrow owner/life facts and immutable action results | Reach Inventory/Aim/Weapon child Nodes or decide Character HP rules | PR #111 melee path uses Player's narrow owner query and atomic `CharacterMeleeAttackResolution`; CombatNetwork owns RPC, sender validation, request sequencing and transport. The legacy firearm query remains a separate follow-up boundary. Weapon runtimes own hit mechanics and submit typed damage to `IDamageable`. |
| **CharacterInventoryNetwork** | Inventory selection command | Mutate SelectedItemInstanceId directly or own slot/stack rules | Network adapter authenticates sender and epoch; CharacterInventory owns membership/selection invariant. A separate Handler is unnecessary for the current one-command flow. |
| **RoundController / concrete Mode** | The selected Mode reads the Host life/spatial facts and queries the narrow Character/Inventory capabilities it needs | Own Character movement/HP/Inventory rules or infer objective ownership from an Inventory projection | RoundController owns generic Round lifecycle and accepts one sequential result through IRoundMode. The concrete Mode owns feature-specific eligibility, Entities, clocks and rules; its Entities emit events to that Mode. |
| **MatchCharacterManager** | Actor lifecycle capability and actor registration facts | Own Character health/movement/Inventory rules | MatchCharacterManager remains the Character lifecycle/registry owner. It is already the explicit lifecycle coordinator; do not wrap it in another pass-through Handler. |
| **MatchController / MatchRoster** | No direct Player component access | Store CharacterController as Match identity or depend on Character scene structure | Match owns MatchPlayerId, Team/Slot, PeerId binding and Forfeit. MatchCharacterManager bridges Match identity to the world Character. |
| **RoomLobby** | No Player contract | Read or mutate Character actor state | Room owns Room membership, role, reservation and reconnect claim. It communicates Match participant facts, not Character scene references. |
| **RoundController** | No direct Player component access | Own Character HP or Character Node lifetime | Round owns phase, elimination/result and payout eligibility by MatchPlayerId. Main/application composition asks MatchCharacterManager to apply lifecycle operations. |
| **Vision** | Spatial/aim query and replication-visibility capability | Inspect arbitrary Player child nodes or own Player transform | Vision owns visibility policy and geometry; Player supplies facts and the narrow per-recipient presentation/replication operation. |
| **HUD/UI** | Immutable HUD read model and upward change notification | Read `Player.Inventory`, `Player.Health` or child Nodes directly | UI owns display policy. Main/composition may bind the local Player projection to the HUD. |
| **Item runtime / damage source** | Typed damage-receiver capability on target, returning `DamageApplicationResult` | Mutate CharacterState, Armor or Health adapter directly | Damage source owns hit/source facts; Player owns mitigation and HP application. `IDamageable` is the narrow target contract. |
| **Shop / purchase (future)** | Inventory capacity/membership commands and read queries | Mutate Inventory directly or let Player own Wallet/prices | A future PurchaseFlowHandler would coordinate Shop rules, Match wallet and Inventory; not implemented or needed for this task. |

## 6. Flow ownership: which Handlers are justified?

A Handler is justified when a business operation coordinates multiple owners or has a meaningful ordered workflow. It is not required for every call edge.

| Flow | Proposed owner | Reason |
|---|---|---|
| Authoritative shot | `CombatShotFlowHandler` | Combines authenticated shot intent, Player's selected weapon capability, shot result, target damage and result feedback. Keep weapon-specific cooldown/spread/raycast in the weapon runtime. |
| Bomb pickup/drop/plant/defuse | BombMode (implements IRoundMode) | BombMode validates map/actor facts and projects snapshots; BombEntity owns objective transitions and clocks; BombNetwork routes Bomb-specific intent directly to BombMode. RoundController only owns the generic lifecycle and accepts RoundResultReady. |
| Character create/reset/rebind/release | `MatchCharacterManager` | One cohesive lifecycle/registry owner already exists. |
| Purchase | Future `PurchaseFlowHandler` | Will coordinate Shop eligibility, Match wallet and Character Inventory atomically when Shop is implemented. |
| Movement command | `CharacterRuntime` plus feature Network adapter | One Character-owned command, not a multi-owner business workflow. |
| Inventory selection | `CharacterInventory` plus feature Network adapter | One Character-owned invariant after sender validation. |
| Vision evaluation | Vision coordinator | It is a read/policy calculation, not a Character-owned gameplay workflow. |
| HUD refresh | UI/application presentation | A view projection, not a gameplay Flow Handler. |

Do not create `PlayerToCombatHandler`, `PlayerToInventoryHandler` or a universal `PlayerFlowHandler`. The Handler name and location follow the business capability being orchestrated.

## 7. Event contract and upward propagation

The intended notification path is:

```text
Player child adapter
      | upward event within Player composition
      v
CharacterController
      | actor-level notification
      v
MatchCharacterManager (identity/lifecycle boundary; may relay)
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
| External callers use `CharacterController.Inventory`, `Aim` or `ControlBinding` | Exposes scene composition and child implementation details | Capability-specific command/query ports on the Character actor facade |
| Combat calls Player shot methods while other code can inspect Inventory/Aim | Combat consumer knows more than its business need | `ICharacterCombatActions` and `ICharacterLifeQuery` |
| Movement adapter resolves a concrete `CharacterController` | Transport boundary depends on actor class | Resolver returns the movement capability for the authenticated actor |
| Inventory Network reaches `player.Inventory.TrySelectItem` | Network feature knows the Inventory child path/API | `ICharacterInventoryCommands` |
| Bomb Mode reads Player fields and directly adds/removes Bomb entry | Mode integration knows Character scene and Inventory API | `ICharacterSpatialQuery` plus narrow Inventory projection capability |
| Vision reads Player/Aim and controls replication visibility | Vision knows actor internals in addition to visibility policy | `ICharacterSpatialQuery` and `ICharacterReplicationVisibility` |
| Main reads Health/Inventory child state for HUD | UI/composition reaches through the actor into implementation | `ICharacterHudReadModel` plus upward projection-changed notification |
| MatchCharacterManager relays Character actor events as well as owning lifecycle | Lifecycle registry also acts as a broad event relay | Keep lifecycle ownership; later assess a dedicated actor-notification bridge only if it reduces coupling without adding a second registry |

The first migration target should be removing external child-component access, not splitting CharacterController or replacing all existing classes.

## 9. Composition and dependency rules

- CharacterController remains the Character scene composition root and actor facade. It implements/adapts the Character-facing capability ports and hides child Nodes.
- Feature Handlers are constructed by the application/scene composition root and receive only the required ports. They do not locate nodes by path or query a global registry.
- Network adapters authenticate sender/epoch and resolve stable Match identity before invoking a feature flow. A Player port is not an authorization mechanism.
- MatchCharacterManager remains the only owner of gameplay Character Node creation, registration, reset/rebind orchestration and release.
- Main wires dependencies, handles upward application notifications and connects UI projections. It should not become the owner of Combat, Inventory, Bomb or Player business rules.
- Keep direct dependencies one-way. Player does not call upward into Main/Match/Room. Match/Room/Round do not reach into Player children.
- Use typed immutable command/result/snapshot objects at boundaries. Avoid stringly typed commands except where the current serialized ItemId/InstanceId contract requires strings.

## 10. Migration order and acceptance criteria

This is a proposed sequence, not an implementation plan approval.

1. **Freeze business ownership:** confirm the responsibility table and unresolved contracts below.
2. **Define typed contracts:** command/query/result/snapshot types and authority rules; add contract-level tests before changing callers.
3. **Hide Player child components:** keep current CharacterController behavior while exposing only approved capability ports.
4. **Migrate one consumer at a time:** Inventory Network, Movement Network, Combat, Bomb, Vision, then HUD/lifecycle as appropriate. Avoid a broad simultaneous rewrite.
5. **Extract only justified Handlers:** begin with Combat Shot if its ordered workflow can be separated from RPC transport without moving weapon mechanics or damage ownership.
6. **Remove obsolete public child accessors** only after all consumers/tests migrate.
7. **Verify:** domain/unit tests, Godot scene tests, Host/Client process tests for RPC/replication, and manual 2v2 acceptance where presentation or gameplay behavior changes.

Acceptance criteria:
- No feature outside Character reads or writes Character child components directly.
- Every cross-system gameplay workflow has one named owner and explicit entry point.
- Every Player-facing dependency is a narrow, typed capability; no universal `ICharacter` interface.
- Commands return an acceptance/result where the caller must branch on success.
- Queries return immutable values/snapshots, not mutable internal objects.
- Events only propagate upward and carry facts/invalidation, not hidden commands.
- Host authentication and Match/Peer identity resolution remain outside Character Domain and before mutation.
- Existing gameplay, replication, RPC and reconnect behavior remains unchanged unless separately approved.
- Tests prove rejection, duplicate/stale requests, invalid identity, missing capability and cleanup/lifecycle paths.


## 11. Combat and damage contract decision

**Decision status:** recommended target design based on accepted ADR 0002, current source and owner-approved Issue #85. This section defines the boundary; it does not claim the runtime API has already changed.

### 11.1 Preserve the existing authority split

Keep the existing server-authoritative weapon responsibilities from [ADR 0002](decisions/0002-server-authoritative-combat.md):

- Host validates and resolves the shot using the Host-selected Inventory weapon. A Client sends only shot ID and aim angle; it never selects a weapon or submits a hit/damage claim.
- The selected weapon runtime owns authoritative cooldown, spread, raycast and hit detection.
- The weapon runtime initiates damage by calling the target's narrow `IDamageable` contract.
- The target Player owns defensive mitigation and HP mutation. The weapon must not know the target's Health, Armor, CharacterState or Character scene structure.
- Client prediction remains presentation-only. Host-confirmed shot results reconcile the shooter and render remote shots.

Do **not** move raycast/hit detection into a generic Combat service or make CombatShotFlowHandler apply HP directly. That would split the accepted weapon authority boundary and make every weapon depend on a central damage implementation.

### 11.2 Explicit shot flow

Target call flow:

```text
Local input
  -> upward ShotRequested notification
  -> application composition / CombatNetwork
  -> sender authentication, request shape, replay and rate-limit checks
  -> CombatShotFlowHandler
  -> ICharacterCombatActions.ResolveAuthoritativeShot(...)
  -> Host-selected weapon runtime
  -> raycast / hit detection
  -> IDamageable.TakeDamage(DamageInfo)
  -> CharacterDamageService
  -> Armor mitigation -> Character HP application
  <- DamageApplicationResult (synchronous)
  <- ShotResolution / ShotResult
  -> CombatNetwork sends confirmed shot presentation result
  -> client presentation reconciles prediction
```

Responsibilities:

| Owner | Owns | Must not own |
|---|---|---|
| `CombatNetwork` | RPC endpoints, sender identity, request validation, monotonic shot IDs, rate limiting, session gate, result transport | Player child Nodes, weapon selection rules, raycast, HP or Armor |
| `CombatShotFlowHandler` | The authoritative shot use case after transport authentication: resolve the Player combat capability, invoke it once, classify fired/rejected result and return the resolution | RPC attributes, peer authentication, anti-replay storage, weapon cooldown/spread/raycast, damage/HP rules |
| `CharacterController` / `ICharacterCombatActions` | Hide Aim and Inventory composition; resolve current Host-selected weapon and return a stable shot resolution | Network sender validation, Match rules, RPC |
| `HitscanWeapon` | Host cooldown, spread, raycast, hit facts and construction of `DamageInfo` | Target HP/Armor implementation or Match reward policy |
| Target `IDamageable` / Player damage pipeline | Validate and apply damage to the target's own Armor/HP; return exact result | Shooter Inventory, shooter input, Match economy or Network transport |
| `MatchCharacterManager` / Match identity boundary | Map actor to stable MatchPlayerId and relay lethal fact upward | Resolve weapon hit or mutate Character HP |
| `Main` / Match Economy | Consume upward lethal fact and record the accepted personal reward | Participate in the synchronous damage call or infer damage from UI events |

`CombatShotFlowHandler` is justified only as the application use-case boundary between the authenticated Network request and Player combat capability. It must own the shot execution/result mapping, not merely wrap an arbitrary one-line call. If implementation proves that it only forwards without owning any workflow rule, keep that orchestration in the existing focused Combat feature instead of adding a pass-through class.

### 11.3 Player combat capability

Replace the current broad call pattern (`CombatNetwork` reading `ControlBinding`, `Inventory.SelectedItemInstanceId`, `GetShotOrigin()` and then calling shot methods) with two narrow capabilities:

- `ICharacterCombatActions.ResolveAuthoritativeShot(AuthoritativeShotCommand)` returns an immutable `AuthoritativeShotResolution` containing the Host-selected `WeaponInstanceId`, authoritative shot origin and `ShotResult`.
- `ICharacterCombatPresentation` exposes only `ConfirmShot`, `ShowRemoteShot` and `RejectShot` for presentation reconciliation.

The client request does not contain `WeaponInstanceId`; the Host-selected Inventory entry supplies it. Returning the selected InstanceId and origin as part of one resolution prevents CombatNetwork from reaching into Inventory/Aim and guarantees that the broadcast presentation metadata corresponds to the weapon actually used.

The Issue #88 candidate applies the same boundary to melee: `CharacterController.ResolveAuthoritativeMeleeAttack` returns `CharacterMeleeAttackResolution` containing the Host-selected runtime InstanceId, attack origin and `MeleeAttackResult`. CombatNetwork validates peer and sequence, then broadcasts this atomic result without reaching into CharacterInventory or CharacterAim. `CharacterMeleeActions` owns pending melee prediction; `MeleeWeaponRuntime` owns cooldown, ShapeCast2D hit resolution and damage submission. This is a narrow melee path, not a generic `Use()` abstraction. The existing firearm path is not migrated by this increment.

The transport adapter still authenticates PeerId and resolves the current Character actor before calling the Handler. The Player capability itself is not an authentication mechanism. Expose a narrow owner/connection query only if the resolver cannot already guarantee that the returned actor belongs to the authenticated sender; never expose the `PlayerControlBinding` child.

### 11.4 Damage receiver contract

Change the target contract from a fire-and-forget call to a synchronous command/result:

```csharp
public interface IDamageable
{
    DamageApplicationResult TakeDamage(DamageInfo damageInfo);
}
```

The result should contain only stable outcome facts:

- `RequestedDamage`
- `AbsorbedDamage`
- `HealthDamageApplied`
- `PreviousHealth`
- `CurrentHealth`
- `WasDepleted`
- `WasApplied` (true when Armor durability or HP actually changed)

The exact type name may follow repository naming conventions, but the semantics must remain explicit. Do not return a CharacterHealth Node, Armor object, mutable CharacterState or a generic success boolean.

Why synchronous result:
- The hit source needs to know whether the target accepted any damage; the current `HitscanWeapon` sets `ShotResult.DamagedTarget=true` merely because the collider implements `IDamageable`, even if the target is already dead or rejects the call.
- `CharacterDamageService` now returns `DamageApplicationResult` synchronously through `IDamageable`; `CharacterController` retains the original `DamageInfo` for upward lethal attribution.
- The result is part of the same authoritative hit call. An event would introduce ordering ambiguity and would be the wrong mechanism for a caller that needs an immediate answer.

Set `ShotResult.DamagedTarget` from `DamageApplicationResult.WasApplied`, not from interface presence. A wall/non-damageable collider remains a hit but not a damaged target. A dead/stopping target may be hit but returns no applied damage.

### 11.5 Character-owned damage pipeline and directional Armor

The target Player is the only owner allowed to decide how incoming damage changes its own defense and HP.

- `DamageInfo` carries source identity/item identity, hit position, hit normal, requested damage and **actual world-space hit travel direction**.
- The authoritative weapon supplies hit travel direction after spread. It points from source toward target. Do not infer it from the source Node position, requested aim angle or hit normal.
- The Player adapter converts the incoming vector (`-HitDirection`, pointing from target toward source) into the Player root's local facing frame. Armor orientation follows the character root rotation as approved in Issue #85; do not use a separately computed Aim rotation.
- `CharacterController` adapts the Godot/combat-facing `DamageInfo` into an engine-independent `CharacterDamageCommand` containing requested amount and target-local incoming direction. Do not pass `Node2D Source`, MatchPlayerId or ItemId into `CharacterState`.
- `CharacterDamageService` coordinates `ArmorService` and `CharacterHealthService`; `CharacterState` remains the HP invariant owner. It returns `DamageApplicationResult` to the damage source while preserving the original `DamageInfo` for the upward lethal-attribution notification.
- Armor owns its four independent durability pools. It is not part of Inventory and does not expose its mutable state to Weapon or Combat.
- The HP domain continues to own HP bounds, alive/dead transition and depletion. Armor mitigation happens before the HP mutation.
- Under the approved rule, the matched direction absorbs 50% of incoming damage, capped by that direction's remaining durability; the absorbed amount reduces only that direction's durability and the unabsorbed remainder reaches HP. No Armor/broken direction means all incoming damage reaches HP.
- The current implementation uses four equal 90-degree sectors; exact diagonal ties resolve to Front/Back. These are temporary test conventions, not a final balance decision. The local facing basis is fixed by the Player root.
- Damage/Armor mutation is Host-authoritative. Clients receive existing HP state replication and the future Armor state projection; do not replicate the `DamageApplicationResult` as a per-hit state stream.

Keep `CharacterDamageService` inside the Player subsystem. It is not a Combat handler: it enforces the target Player's own defensive and HP invariants. Weapon calls the target's `IDamageable` capability; it does not call Armor or HP separately.

### 11.6 Lethal notification and economy attribution

Keep the current upward fact path:

```text
CharacterHealthService detects HP depletion
  -> CharacterController emits EliminatedBy(DamageInfo)
  -> MatchCharacterManager resolves victim MatchPlayerId and relays PlayerKilled
  -> Main checks Host / active Match / active Combat
  -> MatchEconomyRuntime.TryRecordKillReward(
       roundIndex,
       SourceMatchPlayerId,
       victimMatchPlayerId,
       SourceItemId)
```

This is an upward notification, not the return channel for damage. The damage source gets `DamageApplicationResult` synchronously; Match/Economy receives the lethal fact through the existing upward event path. Keep both channels because they serve different consumers.

Preserve `SourceMatchPlayerId` and `SourceItemId` from the Host-selected weapon in `DamageInfo`; the Economy must not infer the killer or weapon from PeerId, currently selected client UI or the later Inventory state. The victim identity is resolved by MatchCharacterManager from the actual target Character.

### 11.7 Required regression coverage before source migration

Add focused assertions before changing the contract:
- Non-damageable hit: `Hit=true`, `DamagedTarget=false`.
- Damageable live target: result reports exact applied damage.
- Dead/stopping target: result reports no mutation and `DamagedTarget=false`.
- Lethal hit: exactly one upward `EliminatedBy` and `Eliminated` fact; correct MatchPlayerId and source ItemId reach Economy.
- Weapon metadata: resolution returns the Host-selected WeaponInstanceId and shot origin used for the raycast.
- Direction: `DamageInfo.HitDirection` equals the actual post-spread ray direction; hit normal is not substituted.
- Armor: no Armor, empty direction, partial durability, exact durability depletion, remaining HP damage and independent directions. Sector-boundary cases remain blocked until the owner approves cutoffs.
- Duplicate/stale shot request and rejected cooldown preserve current replay/rate-limit behavior.
- Host/Client test confirms only Host mutates HP/Armor and clients only reconcile presentation.

## 12. Remaining decisions before implementation

1. **Inventory transfer semantics:** Which commands must be all-or-nothing (purchase, pickup, drop) versus partial (stack fill)? Existing `TryAddQuantity` can partially accept.
2. **HUD projection shape:** Which values are actually needed by the current HUD? Keep the first snapshot minimal; do not expose the whole Inventory.
3. **Character lifecycle surface:** Which operations should remain direct methods on CharacterController versus a dedicated lifecycle capability implemented by it? Preserve MatchCharacterManager as the sole node-lifetime owner either way.
4. **Armor rounding:** Approved Armor absorbs 50% of damage, but the conversion of odd integer damage values to absorbed/HP damage is not specified. Do not invent floor/ceil/rounding behavior; settle it before Armor implementation.

No code or runtime contract has been changed by this proposal. Each open decision that changes ownership, public API, replication, or behavior requires owner approval under [WORKFLOW.md](WORKFLOW.md).
