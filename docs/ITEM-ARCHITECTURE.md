# Item Architecture

**Integrated baseline reviewed:** `3a371db7c20b1b6ff0b4c103cb728dd3d1c05acc`  
**Status:** main remains the integrated baseline. The runtime/action separation below is implemented on branch `refactor/88-item-runtime-capabilities` and is pending PR review/merge.

This document describes the current Item-related contracts and distinguishes authored item data, per-instance runtime behavior, carried Inventory entries and world-space representations. For Player actor ownership, see [PLAYER-ARCHITECTURE](PLAYER-ARCHITECTURE.md). For the detailed carried-entry, capacity and selection owner, see [INVENTORY-ARCHITECTURE](INVENTORY-ARCHITECTURE.md). For cross-system prerequisites, see [DEPENDENCY-MATRIX](DEPENDENCY-MATRIX.md).

## 1. The word Item describes several different things

Do not use one `Item` object to represent all of these responsibilities:

| Concept | Current representation | Meaning / owner |
|---|---|---|
| Item type | `InventoryItemDefinition` Resource | Authored identity, display name and stack limit shared by a type |
| Weapon type | `WeaponDefinition` Resource | Weapon-specific authored firing values; derives from InventoryItemDefinition |
| Item instance | Runtime object plus `InstanceId` where a behavior object exists | One concrete owned/usable instance; current firearm runtime is `HitscanWeapon` |
| Carried entry | Private `PlayerInventory.Entry` | One Inventory slot, definition reference, InstanceId, quantity and optional `IInventoryItemRuntime` identity reference |
| Item behavior | Current `HitscanWeapon`; other item behaviors are not yet generalized | Runtime rules and state for one usable object |
| Item presentation | `WeaponPresentation` child | Muzzle, tracer, impact, light and audio effects |
| World representation | No generic world-item abstraction currently exists; Bomb has `BombWorldObject` | Physical world interaction/presentation for a specific feature |

`ItemId` identifies a type. `InstanceId` identifies one concrete inventory entry/runtime instance. They are not interchangeable: multiple firearms may share an ItemId while having different InstanceIds.

## 2. Current source dependency

```text
InventoryItemDefinition (Resource)
          ^
          |
WeaponDefinition (Resource)
          ^
          |
HitscanWeapon (Node2D, one runtime instance)
          |
          +---- WeaponPresentation (visual/audio adapter)

PlayerInventory.Entry
  - Definition
  - InstanceId
  - Quantity
  - optional IInventoryItemRuntime reference (identity only)

PlayerController
  - PlayerWeaponActions (ordinary C# application object)
      - selected IFirearmAction resolution
      - predicted-shot correlation / confirmation / rejection

Bomb:
InventoryItemDefinition (metadata only)
BombObjectiveRuntime (objective rules/state)
          |
          v
BombModeController (Host/world integration)
          |
          v
BombWorldObject (world collision + presentation from snapshots)
```

The diagram is conceptual, not a class inheritance tree. Bomb objective state is not owned by the Inventory entry or by the world node.

## 3. Authored data

### InventoryItemDefinition

Current fields:
- `ItemId`: stable type identity.
- `DisplayName`: player-facing label.
- `MaxStack`: maximum quantity in one carried stack.

`TryValidate` checks non-empty identity/display name and a positive stack limit. The Resource is shared type data; per-player quantity and membership live in PlayerInventory entries.

### WeaponDefinition

`WeaponDefinition` derives from InventoryItemDefinition and adds:
- `IsAutomatic`;
- `Damage`;
- `Range`;
- `FireCooldown`;
- `SpreadAngleDegrees`.

It validates finite/ranged values and requires `MaxStack == 1`. These values configure the current hitscan implementation. They do not represent every possible weapon behavior: melee, projectile, charge, burst, reload, ammunition or special effects are not modeled by this Resource contract today.

Treat loaded definitions as authored configuration during a Match. Do not mutate shared Resource values as per-instance runtime state; cooldown, random generator state and ownership belong to the runtime instance.

## 4. Runtime behavior and presentation

### HitscanWeapon

One `HitscanWeapon : Node2D` currently:
- references one WeaponDefinition;
- carries one stable InstanceId;
- binds to one CharacterBody2D owner;
- owns predicted and authoritative cooldown timestamps;
- owns spread RNG state and RayCast2D hit resolution;
- calls `IDamageable.TakeDamage(DamageInfo)` on a valid hit;
- delegates visual/audio feedback to WeaponPresentation.

The Host performs authoritative hit resolution. A local Client may predict presentation, but prediction does not authorize damage or mutate shared gameplay state.

### WeaponPresentation

`WeaponPresentation` is a child adapter for the firearm's visual/audio feedback. It does not own damage, hit validation, Inventory membership or weapon balance values. Its current responsibilities include tracer/smoke line, muzzle flash/light, impact flash/light and shot audio.

This is already a useful separation: weapon rules/runtime are not implemented inside the presentation component. It is not yet a fully engine-independent weapon runtime because HitscanWeapon itself is a Godot Node2D and uses RayCast2D/Multiplayer.

### Runtime identity and action capabilities

The runtime contracts separate carried identity from item behavior:

- `IInventoryItemRuntime` exposes the authored `ItemDefinition` and stable `InstanceId` for one concrete runtime. It has no universal use method.
- `IPlayerOwnedItemRuntime` is an optional initialization capability for a runtime that needs its owning Player.
- `IFirearmAction` contains only firearm-specific prediction, authoritative resolution and shot-presentation reconciliation.
- `PlayerWeaponActions` resolves the selected runtime's firearm capability and owns pending-shot correlation. `PlayerInventory` retains membership, quantity and selection but no longer stores shot IDs or invokes firearm methods.

`HitscanWeapon` implements runtime identity, optional Player initialization and the firearm action capability. A melee or deployable runtime can implement the identity contract plus its own action capability. A stackable consumable can remain a Definition + Quantity entry and let the relevant gameplay feature create a world runtime when used.

This is a capability boundary, not a complete plugin framework. A new mechanic still needs an authoritative action flow and any required integration with Damage, Vision, world lifecycle, Network transport or Presentation. Those integrations are added when that mechanic is implemented; they do not belong in Inventory merely because the item is carried there.

Do not create a universal `Use()` method, ItemManager, global registry or factory for hypothetical reuse.

## 5. World objects are not automatically Inventory items

A carried item and a world object have different lifetimes and responsibilities.

- A carried entry is owned by one PlayerInventory and consumes one of its shared slots.
- A world pickup must have a world position, collision/interaction behavior, availability/ownership transition and a cleanup owner.
- A visual effect is not an item instance and must not become the source of truth for item ownership or gameplay state.

The current firearm scenes (`scenes/items/pistol.tscn`, `light_rifle.tscn`, `sniper.tscn`) instantiate HitscanWeapon nodes under `Player/Inventory/ItemRuntimes`. The proposed branch scans children exposing `IInventoryItemRuntime`, invokes optional Player initialization and adds their identity as carried entries. These scenes are equipped/runtime weapon nodes, not standalone dropped-pickup scenes.

There is no generic firearm world-pickup object in the integrated baseline. Death-drop and looting belong to the planned firearm lifecycle work, not to the current InventoryItemDefinition or WeaponPresentation.

### Bomb is a specialized example

- `BombObjectiveRuntime` owns objective phase, carrier MatchPlayerId, position, plant/defuse progress and fuse state.
- `BombModeController` integrates objective rules with Match/Round, trusted Player facts and map-authored sites.
- `BombWorldObject` detects raw Area2D candidates and renders the supplied BombModeSnapshot. It does not decide the authoritative carrier or objective result.
- `resources/items/bomb.tres` provides Inventory display/stack metadata only.
- PlayerInventory's Bomb entry is a projection of the objective carrier state, not a second Bomb ownership authority.

This separation should remain explicit. BombObjectiveRuntime is not a base class for every throwable; the objective has Match/Round outcome rules that ordinary grenades do not share.

## 6. Current lifecycle and authority

### Firearm runtime

1. Godot instantiates the Player scene and its authored firearm child scenes.
2. PlayerInventory validates each runtime's definition and InstanceId, invokes the optional Player-owned initialization capability, and adds its identity to a carried Inventory entry.
3. Input produces a shot intent; the network boundary validates sender, sequence/rate and current actor binding.
4. PlayerWeaponActions resolves the selected IFirearmAction; the Host executes authoritative hit/damage while the local Client may predict presentation.
5. Local prediction is confirmed or rejected; remote peers receive the accepted shot presentation result.
6. The runtime node currently lives under the Player Inventory subtree. Its lifecycle therefore follows the Player Avatar; it is not independently spawned as a world pickup.

### Authority rules

- Authored definitions are configuration, not proof that an action is allowed.
- Client-supplied ItemId/InstanceId is a selection/request value. Host must resolve it against the authoritative Inventory.
- Host validates use eligibility and executes authoritative behavior.
- World presentation and client prediction never become canonical ownership, damage or objective state.

## 7. Current gaps and design direction

| Finding | Evidence | Consequence | Direction to consider |
|---|---|---|---|
| Runtime identity and action capability are separate | `IInventoryItemRuntime` carries Definition + InstanceId; `IFirearmAction` carries firearm-specific methods | Inventory can hold a runtime without implementing firearm APIs, but each new mechanism still needs its own action flow | Add capability contracts only with their concrete behavior; keep Inventory generic |
| Firearm scene composition is repeated per type | Pistol/LightRifle/Sniper scenes share HitscanWeapon and WeaponPresentation structure with different definitions/InstanceIds | A new firearm currently requires both definition data and a scene instance resource | Evaluate a small authored weapon-scene/template or factory only if duplication becomes a real content-authoring cost; keep per-instance identity explicit |
| WeaponDefinition covers only hitscan tuning | Current fields are automatic, damage, range, cooldown and spread | It cannot express melee/projectile/reload/charge behaviors without adding unrelated fields or branching | Keep common item identity/stack data in the base Resource; keep behavior-specific configuration in a type-specific definition |
| Mechanism action contracts are intentionally distinct | `IFirearmAction` describes only shot behavior | Melee, projectile, throwable and deployable mechanics have different lifecycles and validation | Add a separate capability and flow for each behavior family; do not add branches to Inventory |
| No generic world pickup lifecycle | Current weapon scenes are children of Player Inventory; Bomb has a dedicated objective world object | Dropped firearms need a distinct world owner, pickup validation and cleanup path | Design world pickup separately from carried entry and runtime weapon; preserve InstanceId/type data during transfer as required by the approved feature |
| Item display is not a gameplay owner | WeaponPresentation and BombWorldObject consume results/snapshots | Presentation changes must not mutate canonical item/objective state | Keep presentation as a projection of the owning runtime/state |

## 8. Recommended dependency rules

1. Item definitions depend on no Player, Inventory, Match, Room, Mode or Network state.
2. Item runtime behavior may depend on narrow actor capabilities (owner position/aim, damage receiver, Inventory use request) but must not own Player identity, Match roster or wallet state.
3. PlayerInventory owns carried membership, quantity, slot accounting and selection. It should not become the owner of every item's behavior.
4. A world pickup/object owns its world-space lifecycle and interaction surface; the authoritative feature validates transfer into/out of Inventory.
5. Presentation reads accepted state/results and renders them. It does not authorize actions.
6. Match/Round/Mode lifetimes may start or end an item runtime, but the item must not independently decide Match or Round outcomes.
7. Network adapters transport intents and accepted results. Item behavior should not contain peer admission or sender-validation logic.

## 9. Non-goals and unresolved design decisions

This document does not:
- create a generic Item base class, ItemManager, ItemFactory or global item registry;
- change Inventory capacity or slot/stack rules;
- implement firearm death-drop, looting, voluntary drop or world pickups;
- define Dagger/melee, grenade, Armor or passive-equipment APIs;
- change WeaponDefinition values, damage rules, RPC payloads or authority;
- decide whether every item needs a separate scene or whether some can be composed from data plus a shared runtime scene.

Those choices should be made while analyzing the corresponding behavior and lifecycle, with the Inventory and Match dependencies visible. See [WORKFLOW](WORKFLOW.md) for approval requirements before changing public contracts or ownership.
