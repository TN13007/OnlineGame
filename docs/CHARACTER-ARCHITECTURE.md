# Character Architecture

**Tracking:** [Issue #47](https://github.com/TN13007/OnlineGame/issues/47)  
**Integrated baseline reviewed:** `3e6c617dd4fb64a68f3bd4d82c5303bc37ee177a`  
**Status:** as-built architecture reference for the integrated baseline, including the Player damage-service refactor from PR #107. Draft PR #111 additionally contains an unmerged firearm/melee runtime candidate; current main remains unchanged until that PR is reviewed and merged. This document separates verified implementation from proposed boundary improvements.  
**Proposed cross-system contracts:** see [Player Flow Contracts](PLAYER-CHARACTER-FLOW-CONTRACTS.md) for capability ports, Handler ownership and upward-only event rules.

This document describes Character gameplay ownership and its boundary with Player identity. Its Clean Architecture split is selective and does not require turning every Node into a separate layer. It is a practical Godot composition, not a requirement to turn every Node into a separate layer.

## 1. Dependency rule

Source dependencies point inward:

```text
Godot / ENet / InputMap / SceneTree
             |
             v
Player Godot adapters
             |
             v
Character Application (CharacterHealthService, CharacterDamageService, CharacterRuntime, CharacterWeaponActions, CharacterMeleeActions, commands, ports)
             |
             v
Character Domain (CharacterState, configuration, results)
```

- **Domain** owns Player gameplay facts and rules. It has no Godot, ENet, PeerId, InputMap, Match or presentation dependency.
- **Application** coordinates Player use cases and transient command processing. It depends on Domain and an output port, not on Godot.
- **Adapters** translate engine input, authoritative network messages, replicated properties, physics and presentation into or out of Player contracts.
- **CharacterController** is the Godot scene composition root/facade. It composes CharacterRuntime, CharacterHealthService, CharacterDamageService and ArmorService with Godot adapters, then exposes the actor API to external systems.
- **Main / MatchCharacterManager / Network systems** remain outside the Character scene and own cross-Player identity, admission, routing and lifetime.

The arrows describe source-code dependencies. Input, damage, state changes and presentation events can flow in both runtime directions through the defined contracts.

## 2. Runtime composition

```text
MatchCharacterManager (owns Character lifetime and indexes)
  |
  +-- CharacterController : CharacterBody2D (composition root/facade)
        |
        +-- ControlBinding : PlayerControlBinding
        +-- PlayerInput : PlayerInputAdapter
        +-- Simulation : CharacterSimulationAdapter
        +-- Movement : CharacterMovement (ICharacterMotor implementation)
        +-- Physics : CharacterPhysicsAdapter
        +-- Health : CharacterHealth (replication adapter)
        +-- Avatar : CharacterAvatar
        |     +-- HealthLabel
        |     +-- Body
        +-- LocalView : PlayerLocalViewAdapter
        |     +-- PlayerCamera
        +-- Inventory : CharacterInventory
        |     +-- AimOrigin : CharacterAim
        |     +-- ItemRuntimes : runtime item nodes (starting Pistol and permanent Dagger)
        |           each references its specialized WeaponDefinition Resource
        |     +-- Four shared slots: firearm instances, stackable items and optional Bomb
        +-- MultiplayerSynchronizer
```

The Domain and Application objects are ordinary C# objects, not Godot Nodes:

- `CharacterConfiguration`: immutable maximum-health and movement-speed configuration (current defaults: 100 HP and 240 px/s).
- `CharacterState`: current/max health and alive/dead rules.
- `CharacterDamageResult`: the result of applying HP damage.
- `DamageApplicationResult`: synchronous damage outcome returned to the damage source.
- `CharacterDamageCommand`: engine-independent damage amount and target-local incoming direction.
- `ArmorService`: four directional durability pools and directional mitigation.
- `CharacterHealthService`: owns CharacterState health use cases and health/depletion notifications.
- `CharacterDamageService`: coordinates Armor mitigation before HP application.
- `CharacterMovementCommand`: source-neutral X/Y direction and target rotation.
- `ICharacterMotor`: Application output port for movement/stop; receives speed as configuration rather than reading a Godot export.
- `CharacterRuntime`: application coordinator for movement intent, stale-input timeout and simulation tick; it observes health changes to stop movement.
- `CharacterWeaponActions`: ordinary C# Character-local coordinator for selected firearm actions and predicted-shot correlation.
- `CharacterMeleeActions`: ordinary C# Player-local coordinator for the selected `IMeleeAction`, predicted-attack correlation and cleanup when a runtime leaves Inventory.
- `CharacterMeleeAttackResolution`: immutable Player-facade result containing selected runtime identity, Host query origin and melee result together.

## 3. Ownership and responsibilities

| Component | Owns / does | Must not do |
|---|---|---|
| `CharacterState` | HP, alive/dead invariant, damage and restore rules | Read Godot, network, input, Match or view state |
| `CharacterRuntime` | Pending movement command, stale-input timeout and calls `ICharacterMotor`; clears movement when health is depleted | Read devices, PeerId, RPC or SceneTree |
| `CharacterHealthService` | Coordinates CharacterState HP, restore, replicated-value validation and health/depletion notifications | Read Godot, network, Match or presentation state |
| `CharacterDamageService` | Applies target-local directional Armor mitigation, then passes remaining damage to CharacterHealthService | Read weapon, Inventory, Match or Network state |
| `ArmorService` | Owns four directional durability pools and damage absorption | Read Character scene, Shop, Economy or weapon state |
| `CharacterController` | Compose child adapters, expose Player facade, forward events and coordinate state projection | Read raw Input, decide local peer identity, perform RPC or own Match lifetime |
| `PlayerControlBinding` | Replicated `OwnerPeerId`, `IsOwnerConnected`, local-owner projection | Decide whether the Player is alive or owns Match identity |
| `PlayerInputAdapter` | Keyboard/mouse InputMap, aim delta, local capture; routes `fire` to the selected firearm or melee capability for prediction/request | Perform network authorization or mutate Character Domain directly |
| `CharacterMovementNetwork` | Client RPC submission and Host sender/PeerId validation | Implement movement rules or own Character state |
| `CharacterSimulationAdapter` | Tick CharacterRuntime on authoritative Host | Read local input or own movement state |
| `CharacterMovement` | Godot CharacterBody2D motor implementation of `ICharacterMotor` | Read Input, PeerId or Match state |
| `CharacterPhysicsAdapter` | Project alive/dead to CollisionShape2D | Decide whether the Player is alive |
| `CharacterHealth` | Replicated Godot-facing HP property; project snapshots to/from CharacterHealthService | Own damage rules or check Host/Client authority |
| `CharacterAvatar` | Health label, team/body color and VFX projection | Decide HP or elimination |
| `PlayerLocalViewAdapter` | Enable local Player/spectator Camera2D | Decide PeerId binding or Player life state |
| `InventoryItemDefinition` | Authored item identity and MaxStack shared by every instance of one type | Own per-Player quantity, slot membership or runtime state |
| `WeaponDefinition` | Common weapon identity and non-stackable rule; inherits InventoryItemDefinition | Own behavior-specific tuning or runtime state |
| `FirearmDefinition` | Authored hitscan firing mode, damage, range, cadence and spread | Own per-instance cooldown, RNG or hit-resolution state |
| `MeleeWeaponDefinition` | Authored melee damage, reach, hit radius and cooldown | Own runtime cooldown or world hit resolution |
| `WeaponCatalog` | Validates unique ItemIds and resolves authored weapon definitions | Create or own weapon runtime Nodes |
| `HitscanWeapon` | One runtime firearm instance implementing `IInventoryItemRuntime` and `IFirearmAction`; owns cooldown timestamps, spread RNG, RayCast2D hit resolution and WeaponPresentation calls | Own authored balance/configuration or Inventory membership |
| `CharacterInventory` / `CharacterAim` | Inventory owns shared slots, carried entry identity, stack quantities and selected InstanceId; Aim supplies shot origin/direction | Own item-use mechanics, Bomb objective state, Player identity or network permission |
| `CharacterWeaponActions` | Resolves the selected `IFirearmAction` and correlates predicted/confirmed/rejected shots | Own Inventory membership, item definitions or network sender validation |
| `CharacterMeleeActions` | Resolves the selected `IMeleeAction`; correlates prediction, confirmation/rejection and runtime-removal cleanup | Own Inventory membership, item definitions or network sender validation |
| `MeleeWeaponRuntime` | Per-instance melee cooldown, ShapeCast2D sweep, nearest-collider blocking, Host damage submission and presentation requests | Own shared definition values, Inventory membership or target HP/Armor internals |
| `MatchCharacterManager` | Create/register/reset/rebind/release Character nodes; MatchPlayerId and derived PeerId indexes | Implement Character health/movement rules |
| `Main` | Compose systems and route lifecycle/gameplay events | Own Player child state or manipulate Character lifetime directly |

## 4. Movement command flow

### Local Host

1. `PlayerInputAdapter` reads device state and emits direction/rotation.
2. `CharacterController` forwards the normalized command event.
3. `Main` routes it through `CharacterMovementNetwork`.
4. Since Host owns the authoritative process, `CharacterMovementNetwork` passes the command to `CharacterController.ReceiveMovementCommand`.
5. `CharacterRuntime` validates finite values, clamps vector magnitude and stores the latest intent.
6. `CharacterSimulationAdapter` ticks the Runtime; `CharacterMovement` applies it to CharacterBody2D.

### Remote Client

1. Client InputAdapter emits the same source-neutral direction/rotation.
2. Main routes it to `CharacterMovementNetwork`, which sends the existing UnreliableOrdered RPC.
3. Host obtains `GetRemoteSenderId()`, resolves that sender through MatchCharacterManager and validates the current PeerId binding, owner-connected flag and alive state.
4. Host forwards only the validated command to CharacterRuntime.
5. Host simulates movement; MultiplayerSynchronizer replicates authoritative position/rotation.

CharacterRuntime does not know whether a command came from local input or from an RPC.

## 5. Damage and elimination flow

1. CombatNetwork validates shot ownership, request sequence/cooldown and sender.
2. CharacterWeaponActions resolves the selected runtime identity from Inventory and invokes its `IFirearmAction`. `FirearmDefinition` supplies immutable firing values; `HitscanWeapon` owns cooldown, random spread state and raycast hit resolution, then calls `IDamageable.TakeDamage` on the hit actor.
3. CharacterController enforces Host-only mutation, converts the actual post-spread hit direction into the Player-local facing frame, and calls CharacterDamageService.
4. CharacterDamageService applies the matched Armor pool first, then sends the unabsorbed remainder to CharacterHealthService; CharacterState remains the HP/alive invariant owner.
5. CharacterHealthService projects health changes through CharacterHealth and emits one depletion notification; CharacterRuntime clears movement when it observes the depleted state.
6. CharacterController forwards elimination; MatchCharacterManager resolves MatchPlayerId and informs Main/Round.
7. The Character remains allocated. MatchCharacterManager, not CharacterController, decides when the node is released.

Authority belongs to the Combat/network boundary. The Domain health calculation itself is deterministic and authority-agnostic.

## 6. Distinct connection and gameplay state

Do not recreate a single `IsControllable` flag that conflates connection and gameplay life.

| `IsOwnerConnected` | `CharacterState.IsAlive` | Meaning |
|---|---|---|
| true | true | Connected living Player; valid input can be admitted |
| false | true | Disconnected reservation; same Character remains stationary and vulnerable |
| true | false | Connected eliminated Player; binding remains, but Domain rejects gameplay movement/damage-after-death |
| false | false | Disconnected and eliminated reservation; same Character is retained until Prepare/expiry |

- `OwnerPeerId` is the current/transient routing identifier and can change after a valid resume.
- `IsOwnerConnected` is a replicated connection projection maintained by the Match/connection lifecycle.
- `CharacterState.IsAlive` is Character Domain state.
- `PlayerLocalViewAdapter` computes local camera ownership from ControlBinding and can separately receive spectator-camera intent.
- A resumed eliminated Player becomes owner-connected again, but cannot move or fire while Domain says dead. Prepare restores the Player state on the same Character.
- Reservation expiry remains Match Forfeit and releases the Character through MatchCharacterManager.

## 7. Replication contract

The Character scene keeps MultiplayerSpawner/MultiplayerSynchronizer. Current replicated properties are:

| Property | Path | Meaning |
|---|---|---|
| Position / Rotation | root | Host-authoritative transform |
| OwnerPeerId | `ControlBinding:OwnerPeerId` | Current peer routing binding |
| IsOwnerConnected | `ControlBinding:IsOwnerConnected` | Replicated owner connection projection |
| TeamId / BodyColor | root | Match assignment and presentation projection |
| CurrentHealth | `Health:CurrentHealth` | Health snapshot mirrored into CharacterHealthService on replicas |

| SelectedItemInstanceId | `Inventory:SelectedItemInstanceId` | Host-selected Inventory entry identity |

MatchPlayerId and ResumeToken are not added to the Player replication contract. MatchPlayerId remains Host MatchRoster identity. Inventory selection is replicated through this existing Player synchronizer; client selection requests are separately validated by `CharacterInventoryNetwork`.

## 8. Lifecycle

- **Construct:** Godot instantiates the Character scene and child adapters.
- **Ready:** child adapters resolve their required sibling/parent nodes; CharacterController creates CharacterState, CharacterHealthService, ArmorService, CharacterDamageService and the movement-only CharacterRuntime; it initializes motor/Inventory and wires events. Inventory scans scene-owned children exposing `IInventoryItemRuntime`; CharacterWeaponActions is composed after Inventory initialization and routes firearm-specific behavior.
- **Active:** local InputAdapter only reads when this replica is the connected local owner and the Player is alive. SimulationAdapter only ticks on Host.
- **Disconnect:** MatchCharacterManager sets `IsOwnerConnected=false` and clears pending movement; health, collision and life state remain unchanged.
- **Elimination:** CharacterHealthService observes CharacterState reaching zero HP and emits depletion once; CharacterHealth/CharacterAvatar/CharacterPhysicsAdapter adapters update; CharacterRuntime clears movement; MatchCharacterManager retains the Character.
- **Prepare:** MatchCharacterManager projects current Room connection state, then CharacterController resets Team/position/rotation, removes any Bomb inventory entry, selects Pistol and resets Runtime health/movement state.
- **Inventory selection:** local input emits an InstanceId; Main routes it to CharacterInventoryNetwork. Host validates sender ownership, alive/connected state and Inventory membership. SelectedItemInstanceId replicates through the existing Player synchronizer.
- **Inventory capacity:** the four slots are shared by firearms, Bomb and all equipment. Each entry consumes one slot; stackable definitions set MaxStack and each stack consumes one slot. ItemId identifies a type; InstanceId identifies one carried entry.
- **Bomb membership:** BombModeController adds/removes one non-stackable Bomb entry from authoritative Bomb snapshots. Bomb pickup is rejected before objective state changes when the carrier has no free slot; BombObjectiveRuntime remains the only source of truth for carrier identity. E planting stays independent of selection; G drop is admitted only while Bomb is selected.
- **Resume:** MatchCharacterManager changes OwnerPeerId and sets IsOwnerConnected=true, including for a still-eliminated Player. Domain state continues to gate actions.
- **Release:** MatchCharacterManager stops Input/Simulation/View processing, unregisters indexes/events and queues the Character node for deletion.
- **ExitTree:** CharacterController unsubscribes its own health/runtime/input events; adapters unsubscribe their binding events and release only locally owned mouse/camera resources.

## 9. Verification status

The existing `NetworkSessionLifecycleTest` harness now includes deterministic Domain/Runtime assertions for configuration, damage, depletion, restore, replicated-health clamping, movement normalization, stale-input timeout, invalid command rejection and movement reset.

The existing separate-process `NetworkPeerIntegrationTest` is updated for the moved binding/health/presentation nodes and explicitly distinguishes connected-dead from disconnected-alive states. It remains the integration gate for reconnect, Prepare, elimination and replication.

CI must pass on the exact final branch head. Because this refactor changes input, camera, physics and multiplayer boundaries, owner manual acceptance is still required after CI; CI does not prove Radmin/two-machine behavior or game feel.


## 10. Player identity, Character actor and Character visual

These names identify three different things and must not be used interchangeably.

| Concept | Current representation | Owns |
|---|---|---|
| **Player** | `RoomParticipant`, `MatchPlayer`, `PlayerControlBinding` | Room/Match participation, stable MatchPlayerId, Team/Slot, current PeerId binding, connection/reconnect and Forfeit state |
| **Character** | `CharacterController : CharacterBody2D` | The in-world gameplay actor: transform, movement, collision, HP/alive state, Armor, damage, Inventory and combat capabilities |
| **Character** | `CharacterAvatar : Node2D`, child named `Character` under Character | Visual projection only: body rendering, health label, animation and VFX. It does not own HP, collision, movement, Inventory, identity or network authority |
| **Character lifecycle** | `MatchCharacterManager` | Creates/registers/resolves/resets/rebinds/releases Character nodes and indexes Character by MatchPlayerId and PeerId |

A Player participating as a Match player is mapped to one Character for that Match. A Room Spectator has no gameplay Character. MatchPlayer remains the durable Match identity; PeerId is only the current transport route.

The Character is the physical `CharacterBody2D` root and scene composition root. The Character is a visual child whose lifetime is naturally bounded by its Character. Camera ownership stays in `PlayerLocalViewAdapter` because it follows the current local Player/control binding; collision and transform stay on Character. There is no Character manager and no independent Character lifecycle.

The current implementation has two related but distinct concepts. Do not treat them as the same ownership boundary.

| Concept | Current representation | Owns |
|---|---|---|
| Character Domain | Engine-independent `CharacterState` and `ArmorService` | Health value, alive/dead invariant, HP amount application/restore and four directional Armor durability pools |
| Character Application | `CharacterHealthService`, `CharacterDamageService`, `CharacterRuntime` | Health/depletion use cases, directional mitigation coordination, movement command buffer, stale-input timeout and calls to `ICharacterMotor` |
| Character actor facade | `CharacterController` | Composition of one Character scene, public actor operations and forwarding local/confirmed events |
| World Character | Instantiated `CharacterController : CharacterBody2D` in the world | Transform, collision body, visible body/presentation, camera subtree, Inventory subtree and replication properties |
| Match identity | `MatchRoster` / `MatchController` | Stable MatchPlayerId, frozen Team/Slot, current PeerId binding and Forfeit state |
| Character lifetime/lookup | `MatchCharacterManager` | Spawn/register/rebind/reset/release and indexes between MatchPlayerId, PeerId and CharacterController |

**Important as-built qualification:** the logical Domain/Application objects are separate from Godot, but the world Character is not a separate presentation-only object. The same `CharacterController` node is the physical `CharacterBody2D`, scene composition root and actor facade. A future split between a logical Player entity and a replaceable world representation is not required by the current design and should only be introduced if a concrete use case needs multiple representations, character replacement, persistence across scene transitions or headless simulation.

The word *Player* can therefore refer to:
- a participant identity in Room;
- a stable Match participant (`MatchPlayerId`);
- the per-actor Domain/Application state;
- the in-world Character node;
- a human-controlled local or remote participant.

Use the specific term in APIs and documents. In particular, do not use PeerId as a durable Player identity.

## 11. Character's outward communication contract

Character is a foundational gameplay capability provider. It should not know which feature consumes a capability. Feature owners depend on Character-facing operations; Player does not import Room, Match, Bomb, Shop, CombatNetwork or other feature controllers.

### Commands and requests

| Intent / command | Current entry point | Validation / execution owner |
|---|---|---|
| Movement command | `ReceiveMovementCommand` | CharacterRuntime validates finite values, normalizes direction and buffers intent; CharacterMovement applies it on Host |
| Damage received | `TakeDamage(DamageInfo)` / `IDamageable` | CharacterController validates Host authority and adapts hit direction; CharacterDamageService coordinates ArmorService and CharacterHealthService; CharacterState applies the remaining HP amount |
| Restore / Prepare reset | `RestoreHealth`, `ResetForRound` | Character Domain owns health restore; MatchCharacterManager invokes Character reset as part of Round lifecycle |
| Item selection | Input event → `InventoryItemSelectionRequested` | CharacterInventoryNetwork validates sender and Inventory membership |
| Fire request | `ShotRequested` | CombatNetwork validates sender, sequence/rate and current actor binding; weapon runtime resolves authoritative shot |
| Interaction hold | `InteractUpdated` | Consumed by the relevant interaction/mode adapter |
| Drop request | `DropItemRequested` | Currently routed by Main to BombNetwork; this is objective-Bomb behavior, not a generic item-drop contract |

These are not interchangeable categories. An input/request says a participant wants an action; a confirmed state change says the authoritative owner accepted and applied it. Host validation must not be delegated to a client-side Player event.

### Queries and facts

Current consumers read facts such as:
- alive/dead and health;
- world position, velocity, facing/aim origin and visibility bounds;
- current owner binding/connection projection;
- carried entries, selected InstanceId and stack quantity;
- camera/presentation state.

Some are exposed through `CharacterController`; others are reached through public child accessors such as `Inventory`, `Aim` and `ControlBinding`. That is an implementation fact, not a recommended permanent API. Prefer explicit actor-level queries or narrow capability ports when a real consumer requires them. Do not create one large `IPlayer` interface containing every property and operation.

### Notifications

The current CharacterController events are:
- intent/request events: `InputUpdated`, `ShotRequested`, `InteractUpdated`, `InventoryItemSelectionRequested`, `DropItemRequested`;
- state/observation events: `InventoryChanged`, `Eliminated`, `EliminatedBy`, `CameraActiveChanged`.

`MatchCharacterManager` subscribes to Player events and republishes manager-level events, adding MatchPlayerId where needed for elimination/kill attribution. This makes it a current event relay as well as the Character registry/lifecycle owner. It must not become the owner of Player rules or feature workflows.

A future contract should preserve the semantic difference between:
1. **Intent submitted** — untrusted request from local input or a remote participant.
2. **Command accepted/rejected** — authoritative decision by the owning feature boundary.
3. **State changed** — notification emitted by the system that owns the changed state.

Do not introduce a global EventBus. Direct C# events or explicit method calls at the existing composition boundary are sufficient unless a demonstrated lifecycle/scale problem requires another mechanism.

## 12. External consumers and dependency direction

| Consumer | Player capability it needs | Player must not know about |
|---|---|---|
| CharacterMovementNetwork | movement intent receiver and alive/owner validation facts | RPC transport, sender lookup or ENet |
| CombatNetwork / weapon runtime | aim origin/direction, selected usable item, damage receiver and shot presentation feedback | sender validation, Match roster lookup or network RPC |
| CharacterInventoryNetwork | authoritative selection operation and inventory membership query | RPC transport and sender identity |
| Bomb mode adapter | position/velocity, alive/connected facts, Inventory Bomb projection and interaction intent | Bomb objective phase, plant/defuse rules or BombNetwork |
| RoundController | elimination fact associated with MatchPlayerId | Round score, phase, timer or result rules inside Player |
| MatchController / MatchRoster | no direct Character Domain dependency; MatchCharacterManager maps Character to MatchPlayerId | Character HP/movement internals |
| Vision | observer position/facing and world collision bounds | visibility policy ownership inside Player |
| HUD / local presentation | read-only health, Inventory and local view projections | authority over gameplay state |
| Shop (planned) | purchase result applied to Inventory, plus eligibility supplied by Match/Round/Economy owners | wallet balance/rules or shop catalog ownership |
| ArmorService (implemented foundation) | directional mitigation and four durability pools; currently initialized with zero durability in the Character scene | Armor purchase/equip, durability replication and presentation remain future work; Armor is not an Inventory slot |
| Flashbang (planned) | timed Player effect/status capability if approved | projectile flight or throwable inventory ownership |

Dependency rule:
- Player owns its actor-level facts and the operations that mutate them.
- Match owns participant identity and team/slot assignment.
- Room owns admission, role and reconnect reservation.
- Network adapters own transport and sender validation.
- Mode owns objective-specific rules and outcome evaluation.
- World objects own their world-space lifecycle and collision/presentation.
- UI observes projections; it does not become a gameplay state owner.

## 13. Verified gaps and proposed improvements

The following are observations against the current source, not approved implementation tasks.

| Finding | Current evidence | Why it matters | Proposed direction (approval required before code) |
|---|---|---|---|
| Actor facade exposes child internals | `CharacterController.ControlBinding`, `Inventory` and `Aim` are public | External consumers can couple to scene structure and adapter implementation | Introduce only narrow actor/capability methods for proven consumers; keep child nodes private where practical |
| Firearm action correlation is separated from Inventory | CharacterWeaponActions owns pending shot IDs and invokes `IFirearmAction`; Inventory provides only internal runtime lookup | Inventory no longer owns firearm behavior or predicted-shot correlation | Add distinct action capabilities for new mechanisms without putting their behavior into Inventory |
| Player damage pipeline now owns mitigation before HP mutation | `CharacterController.TakeDamage(DamageInfo)` adapts `HitDirection`; `CharacterDamageService` calls `ArmorService` and then `CharacterHealthService` | The synchronous result now distinguishes absorbed Armor damage from HP damage and preserves lethal attribution | Keep the current service boundary; treat sector tie-breaking and odd-damage rounding as temporary test conventions until the owner approves final Armor balance |
| Generic-looking drop event has one objective-specific consumer | `DropItemRequested` is forwarded to `BombNetwork.SubmitDropBomb` | Name suggests any carried item can be dropped although current behavior is Bomb-specific | Rename or narrow the intent when the relevant approved drop feature is implemented; do not imply voluntary firearm drop exists |
| Manager relays most Player events | `MatchCharacterManager` exposes Player input, shot, interaction, Inventory and elimination events | Registry/lifecycle and event routing are combined, increasing its knowledge of actor event details | Keep identity mapping and Character lifecycle there; consider a small explicit application boundary for cross-feature routing rather than adding more feature logic to the manager |
| Main routes cross-feature Player workflows | Main subscribes to manager events and routes movement, combat, Inventory and Bomb requests | Top-level app composition currently knows feature-level message wiring | A GameSession/Gameplay coordinator may own those workflows, while Main remains at NetworkConnection, RoomLobby, GameSession and UI level. This is a separate architectural proposal, not an existing class |

### Implemented Player-owned damage pipeline

The safe ownership direction is:

```text
DamageInfo
   |
   v
Player damage intake
   |
   v
CharacterDamageService + ArmorService
   |  reads Player facing + hit position/normal
   |  applies equipped defensive state
   v
effective damage
   |
   v
CharacterHealthService → CharacterState.ApplyDamage(remainingDamage)
   |
   v
health projection / elimination notification
```

The resolver belongs on the Player side because Player owns the HP mutation boundary. Armor's durability and mitigation rules can be a separate capability/state owner composed by Player; the Character Domain should not depend on Shop, Economy, Network or a specific weapon. Preserve the approved Armor design (four independently equipped directions, 40 durability per piece, 50% absorption) while keeping unresolved hit-sector boundaries and replacement behavior explicitly undecided.

### What this document does not authorize

- It does not authorize changing CharacterController's public API or scene tree.
- It does not authorize moving MatchPlayerId into Player.
- It does not authorize a generic EventBus, global PlayerManager or monolithic PlayerNetworkController.
- It does not authorize changing Inventory capacity, item behavior, weapon lifecycle or voluntary drop rules.
- It does not create GameSession or move Main wiring.
- It does not change gameplay, replication properties, RPC payloads or persisted data.

Any such implementation needs a separate scoped proposal, owner approval and lifecycle/network regression plan.
