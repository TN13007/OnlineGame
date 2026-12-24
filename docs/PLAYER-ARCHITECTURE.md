# Player Architecture

**Tracking:** [Issue #47](https://github.com/TN13007/OnlineGame/issues/47)  
**Implementation branch:** `refactor/47-player-clean-architecture`  
**Baseline:** `750cc637489bed1ffca60cce8d05b367f8ceedfd`  
**Status:** implementation is on the branch; CI and manual acceptance are pending.

This document describes the Player subsystem's Clean Architecture boundaries. It is a practical Godot composition, not a requirement to turn every Node into a separate layer.

## 1. Dependency rule

Source dependencies point inward:

```text
Godot / ENet / InputMap / SceneTree
             |
             v
Player Godot adapters
             |
             v
Player Application (PlayerRuntime, commands, ports)
             |
             v
Player Domain (PlayerState, configuration, results)
```

- **Domain** owns Player gameplay facts and rules. It has no Godot, ENet, PeerId, InputMap, Match or presentation dependency.
- **Application** coordinates Player use cases and transient command processing. It depends on Domain and an output port, not on Godot.
- **Adapters** translate engine input, authoritative network messages, replicated properties, physics and presentation into or out of Player contracts.
- **PlayerController** is the Godot scene composition root/facade. It wires adapters to PlayerRuntime and exposes a narrow actor API to external systems.
- **Main / MatchAvatarManager / Network systems** remain outside the Player scene and own cross-Player identity, admission, routing and lifetime.

The arrows describe source-code dependencies. Input, damage, state changes and presentation events can flow in both runtime directions through the defined contracts.

## 2. Runtime composition

```text
MatchAvatarManager (owns Avatar lifetime and indexes)
  |
  +-- PlayerController : CharacterBody2D (composition root/facade)
        |
        +-- ControlBinding : PlayerControlBinding
        +-- PlayerInput : PlayerInputAdapter
        +-- Simulation : PlayerSimulationAdapter
        +-- Movement : PlayerMovement (IPlayerMotor implementation)
        +-- Physics : PlayerPhysicsAdapter
        +-- Health : PlayerHealth (replication adapter)
        +-- Presentation : PlayerPresentation
        |     +-- HealthLabel
        |     +-- Body
        +-- LocalView : PlayerLocalViewAdapter
        |     +-- PlayerCamera
        +-- Inventory : PlayerInventory
        |     +-- AimOrigin : PlayerAim
        |     +-- Weapons : runtime Pistol, LightRifle, Sniper nodes
        |           each references one authored WeaponDefinition Resource
        |     +-- Four shared slots: firearm instances, stackable items and optional Bomb
        +-- MultiplayerSynchronizer
```

The Domain and Application objects are ordinary C# objects, not Godot Nodes:

- `PlayerConfiguration`: immutable maximum-health and movement-speed configuration (current defaults: 3 HP and 240 px/s).
- `PlayerState`: current/max health and alive/dead rules.
- `PlayerDamageResult`: the result of applying damage.
- `PlayerMovementCommand`: source-neutral X/Y direction and target rotation.
- `IPlayerMotor`: Application output port for movement/stop; receives speed as configuration rather than reading a Godot export.
- `PlayerRuntime`: application coordinator for health use cases, movement intent, timeout and simulation tick.

## 3. Ownership and responsibilities

| Component | Owns / does | Must not do |
|---|---|---|
| `PlayerState` | HP, alive/dead invariant, damage and restore rules | Read Godot, network, input, Match or view state |
| `PlayerRuntime` | Player use cases, pending movement command, stale-input timeout, calls `IPlayerMotor` | Read devices, PeerId, RPC or SceneTree |
| `PlayerController` | Compose child adapters, expose Player facade, forward events and coordinate state projection | Read raw Input, decide local peer identity, perform RPC or own Match lifetime |
| `PlayerControlBinding` | Replicated `OwnerPeerId`, `IsOwnerConnected`, local-owner projection | Decide whether the Player is alive or owns Match identity |
| `PlayerInputAdapter` | Keyboard/mouse InputMap, aim delta, predicted shot request, local mouse capture | Perform network authorization or mutate Player Domain directly |
| `PlayerMovementNetwork` | Client RPC submission and Host sender/PeerId validation | Implement movement rules or own Player state |
| `PlayerSimulationAdapter` | Tick PlayerRuntime on authoritative Host | Read local input or own movement state |
| `PlayerMovement` | Godot CharacterBody2D motor implementation of `IPlayerMotor` | Read Input, PeerId or Match state |
| `PlayerPhysicsAdapter` | Project alive/dead to CollisionShape2D | Decide whether the Player is alive |
| `PlayerHealth` | Replicated Godot-facing HP property; project snapshots to/from PlayerRuntime | Own damage rules or check Host/Client authority |
| `PlayerPresentation` | Health label, team/body color and VFX projection | Decide HP or elimination |
| `PlayerLocalViewAdapter` | Enable local Player/spectator Camera2D | Decide PeerId binding or Player life state |
| `InventoryItemDefinition` | Authored item identity and MaxStack shared by every instance of one type | Own per-Player quantity, slot membership or runtime state |
| `WeaponDefinition` | Immutable firearm identity and firing configuration; inherits InventoryItemDefinition | Own cooldown, RNG, owner, raycast or presentation state |
| `HitscanWeapon` | One runtime firearm instance with a stable InstanceId; owns cooldown timestamps, spread RNG, RayCast2D hit resolution and WeaponPresentation calls | Own authored balance/configuration or Inventory membership |
| `PlayerInventory` / `PlayerAim` | Own four shared slots, ordered item instances, stack quantities and selected InstanceId; Aim supplies shot origin/direction | Own Bomb objective state, Player identity or network permission |
| `MatchAvatarManager` | Create/register/reset/rebind/release Avatar nodes; MatchPlayerId and derived PeerId indexes | Implement Player health/movement rules |
| `Main` | Compose systems and route lifecycle/gameplay events | Own Player child state or manipulate Avatar lifetime directly |

## 4. Movement command flow

### Local Host

1. `PlayerInputAdapter` reads device state and emits direction/rotation.
2. `PlayerController` forwards the normalized command event.
3. `Main` routes it through `PlayerMovementNetwork`.
4. Since Host owns the authoritative process, `PlayerMovementNetwork` passes the command to `PlayerController.ReceiveMovementCommand`.
5. `PlayerRuntime` validates finite values, clamps vector magnitude and stores the latest intent.
6. `PlayerSimulationAdapter` ticks the Runtime; `PlayerMovement` applies it to CharacterBody2D.

### Remote Client

1. Client InputAdapter emits the same source-neutral direction/rotation.
2. Main routes it to `PlayerMovementNetwork`, which sends the existing UnreliableOrdered RPC.
3. Host obtains `GetRemoteSenderId()`, resolves that sender through MatchAvatarManager and validates the current PeerId binding, owner-connected flag and alive state.
4. Host forwards only the validated command to PlayerRuntime.
5. Host simulates movement; MultiplayerSynchronizer replicates authoritative position/rotation.

PlayerRuntime does not know whether a command came from local input or from an RPC.

## 5. Damage and elimination flow

1. CombatNetwork validates shot ownership, request sequence/cooldown and sender.
2. The Host resolves the firearm selected in that Player's Inventory. Its `WeaponDefinition` supplies immutable identity and firing values; the runtime `HitscanWeapon` owns cooldown, random spread state and raycast hit resolution, then calls `IDamageable.TakeDamage` on the hit actor.
3. PlayerController forwards damage amount to PlayerRuntime; PlayerState applies the HP rule.
4. Runtime state change is mirrored by PlayerHealth for MultiplayerSynchronizer and projected to presentation/collision adapters.
5. When health reaches zero, Runtime emits one depletion event after the state projection.
6. PlayerController forwards elimination; MatchAvatarManager resolves MatchPlayerId and informs Main/Round.
7. The Avatar remains allocated. MatchAvatarManager, not PlayerController, decides when the node is released.

Authority belongs to the Combat/network boundary. The Domain health calculation itself is deterministic and authority-agnostic.

## 6. Distinct connection and gameplay state

Do not recreate a single `IsControllable` flag that conflates connection and gameplay life.

| `IsOwnerConnected` | `PlayerState.IsAlive` | Meaning |
|---|---|---|
| true | true | Connected living Player; valid input can be admitted |
| false | true | Disconnected reservation; same Avatar remains stationary and vulnerable |
| true | false | Connected eliminated Player; binding remains, but Domain rejects gameplay movement/damage-after-death |
| false | false | Disconnected and eliminated reservation; same Avatar is retained until Prepare/expiry |

- `OwnerPeerId` is the current/transient routing identifier and can change after a valid resume.
- `IsOwnerConnected` is a replicated connection projection maintained by the Match/connection lifecycle.
- `PlayerState.IsAlive` is Player Domain state.
- `PlayerLocalViewAdapter` computes local camera ownership from ControlBinding and can separately receive spectator-camera intent.
- A resumed eliminated Player becomes owner-connected again, but cannot move or fire while Domain says dead. Prepare restores the Player state on the same Avatar.
- Reservation expiry remains Match Forfeit and releases the Avatar through MatchAvatarManager.

## 7. Replication contract

The Player scene keeps MultiplayerSpawner/MultiplayerSynchronizer. Current replicated properties are:

| Property | Path | Meaning |
|---|---|---|
| Position / Rotation | root | Host-authoritative transform |
| OwnerPeerId | `ControlBinding:OwnerPeerId` | Current peer routing binding |
| IsOwnerConnected | `ControlBinding:IsOwnerConnected` | Replicated owner connection projection |
| TeamId / BodyColor | root | Match assignment and presentation projection |
| CurrentHealth | `Health:CurrentHealth` | Health snapshot mirrored into PlayerRuntime on replicas |

| SelectedItemInstanceId | `Inventory:SelectedItemInstanceId` | Host-selected Inventory entry identity |

MatchPlayerId and ResumeToken are not added to the Player replication contract. MatchPlayerId remains Host MatchRoster identity. Inventory selection is replicated through this existing Player synchronizer; client selection requests are separately validated by `PlayerInventoryNetwork`.

## 8. Lifecycle

- **Construct:** Godot instantiates the Player scene and child adapters.
- **Ready:** child adapters resolve their required sibling/parent nodes; PlayerController creates PlayerState/Runtime, initializes motor/Inventory and wires events. Inventory scans the three scene-owned firearm children, validates each WeaponDefinition and stable InstanceId, and starts with Pistol selected.
- **Active:** local InputAdapter only reads when this replica is the connected local owner and the Player is alive. SimulationAdapter only ticks on Host.
- **Disconnect:** MatchAvatarManager sets `IsOwnerConnected=false` and clears pending movement; health, collision and life state remain unchanged.
- **Elimination:** Domain transitions to zero HP; PlayerHealth/Presentation/Physics adapters update; MatchAvatarManager retains the Avatar.
- **Prepare:** MatchAvatarManager projects current Room connection state, then PlayerController resets Team/position/rotation, removes any Bomb inventory entry, selects Pistol and resets Runtime health/movement state.
- **Inventory selection:** local input emits an InstanceId; Main routes it to PlayerInventoryNetwork. Host validates sender ownership, alive/connected state and Inventory membership. SelectedItemInstanceId replicates through the existing Player synchronizer.
- **Inventory capacity:** the four slots are shared by firearms, Bomb and all equipment. Each entry consumes one slot; stackable definitions set MaxStack and each stack consumes one slot. ItemId identifies a type; InstanceId identifies one carried entry.
- **Bomb membership:** BombModeController adds/removes one non-stackable Bomb entry from authoritative Bomb snapshots. Bomb pickup is rejected before objective state changes when the carrier has no free slot; BombObjectiveRuntime remains the only source of truth for carrier identity. E planting stays independent of selection; G drop is admitted only while Bomb is selected.
- **Resume:** MatchAvatarManager changes OwnerPeerId and sets IsOwnerConnected=true, including for a still-eliminated Player. Domain state continues to gate actions.
- **Release:** MatchAvatarManager stops Input/Simulation/View processing, unregisters indexes/events and queues the Avatar node for deletion.
- **ExitTree:** PlayerController unsubscribes its own health/runtime/input events; adapters unsubscribe their binding events and release only locally owned mouse/camera resources.

## 9. Verification status

The existing `NetworkSessionLifecycleTest` harness now includes deterministic Domain/Runtime assertions for configuration, damage, depletion, restore, replicated-health clamping, movement normalization, stale-input timeout, invalid command rejection and movement reset.

The existing separate-process `NetworkPeerIntegrationTest` is updated for the moved binding/health/presentation nodes and explicitly distinguishes connected-dead from disconnected-alive states. It remains the integration gate for reconnect, Prepare, elimination and replication.

CI must pass on the exact final branch head. Because this refactor changes input, camera, physics and multiplayer boundaries, owner manual acceptance is still required after CI; CI does not prove Radmin/two-machine behavior or game feel.
