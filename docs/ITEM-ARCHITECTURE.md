# Item Architecture

**Integrated baseline reviewed:** `main` at `da6a9b287e42810361041b6d0c51e5e637debcdd` (2026-12-30).  
**Branch status:** PR #111 candidate. The runtime/action split and weapon-definition changes described here are not yet integrated into main.

This document separates authored item data, per-instance runtime behavior, carried Inventory entries and world-space representations. See [PLAYER-ARCHITECTURE](PLAYER-ARCHITECTURE.md), [INVENTORY-ARCHITECTURE](INVENTORY-ARCHITECTURE.md) and [DEPENDENCY-MATRIX](DEPENDENCY-MATRIX.md) for adjacent ownership.

## 1. Weapon definition model

A weapon type has common identity and one behavior-specific definition. Shared Resource data must never hold mutable per-instance state.

```text
InventoryItemDefinition
    └── WeaponDefinition
          ├── FirearmDefinition
          └── MeleeWeaponDefinition

WeaponCatalog
    └── references WeaponDefinition resources by ItemId
```

- `InventoryItemDefinition` owns ItemId, DisplayName and MaxStack.
- `WeaponDefinition` adds the weapon-family invariant: MaxStack must equal one.
- `FirearmDefinition` owns IsAutomatic, Damage, Range, FireCooldown and SpreadAngleDegrees.
- `MeleeWeaponDefinition` owns Damage, Reach, HitRadius and Cooldown. Its values must be explicitly authored; the Resource intentionally has no gameplay defaults.
- `WeaponCatalog` validates non-empty definitions, each definition's own rules and unique ItemIds. It provides lookup only. It does not spawn, cache or manage runtime Nodes.

The definitions are immutable configuration during a Match. Cooldowns, random-generator state, recoil accumulation, owner references and hit-resolution state belong to a concrete runtime.

## 2. Current authored weapon content on this branch

| Weapon | Definition | Damage | Fire interval | Other current values |
|---|---|---:|---:|---|
| Pistol | FirearmDefinition | 20 | 0.24 s | Range 700; spread 1.5°; semi-automatic |
| Light Rifle | FirearmDefinition | 20 | 0.16 s | Range 850; spread 4.5°; automatic |
| Heavy Rifle | FirearmDefinition | 30 | 0.20 s | Range 700 and spread 1.5° are provisional defaults; firing mode is also provisional |
| Sniper | FirearmDefinition | 50 | 1.00 s | Range 1400; spread 0.2°; semi-automatic |
| Dagger | MeleeWeaponDefinition | TBD | TBD | Reusable melee runtime/action exists on PR #111; production Dagger resource, starting instance, Reach and HitRadius remain TBD |

Damage and cadence above follow the approved #85 baseline. Existing Pistol/Light Rifle/Sniper Range and Spread values are retained from the previous implementation; they remain open for #88 tuning. Heavy Rifle's unapproved values are explicitly provisional and must be reviewed before the weapon is used as a balanced shop item. No recoil or movement-penalty model is claimed implemented by this increment.

`resources/weapons/weapon_catalog.tres` currently lists the four authored firearm definitions. Dagger is deliberately absent until its gameplay values are approved and a production Dagger Resource/loadout instance is authored.

## 3. Runtime behavior and presentation

### Hitscan firearms

- `HitscanWeapon` is the shared Host-authoritative runtime for the hitscan family.
- It consumes a `FirearmDefinition`, has one stable InstanceId, binds to one Player owner, owns its cooldown and spread RNG, and resolves the Host raycast hit.
- It submits damage through `IDamageable.TakeDamage(DamageInfo)`.
- `WeaponPresentation` remains a child adapter for muzzle, tracer, impact, light and audio effects. It does not own damage, Inventory membership or balance configuration.
- `scenes/items/hitscan_weapon.tscn` owns the reusable Node structure. Pistol, Light Rifle and Sniper wrapper scenes only supply their definition and stable InstanceId.

This keeps a new hitscan variant out of Inventory code and avoids duplicating the runtime/presentation Node tree per firearm. A variant still needs its authored Resource and its instance identity/lifecycle to be supplied by the feature that creates or equips it.

### Melee

This PR branch adds a reusable melee execution path without authoring a production Dagger balance profile:

- `IMeleeAction` is a separate capability for prediction, Host resolution and result reconciliation. It is not a generic `Use()` interface.
- `MeleeWeaponRuntime` consumes `MeleeWeaponDefinition`, owns per-instance cooldown and uses a `ShapeCast2D` sweep over configured Reach/HitRadius. The nearest collision stops the attack; a blocking wall prevents damage to anything behind it.
- The first `IDamageable` collision receives `DamageInfo` from the Host runtime. The melee runtime does not read or mutate the target's HP/Armor implementation.
- `PlayerMeleeActions` coordinates only the selected `IMeleeAction` and predicted-attack correlation. `PlayerMeleeAttackResolution` returns the selected InstanceId, authoritative origin and result together.
- Client requests contain only an attack sequence ID and aim rotation. Host resolves the sender to the current Player/MatchPlayerId, then resolves the Host-owned selected runtime and derives the attack origin, hit and damage. The Client does not submit a target, origin, item identity or damage claim.
- `MeleeWeaponPresentation` renders local prediction and Host-confirmed/remote swing feedback; it does not decide hits or apply damage.

The E2E regression uses synthetic test-only definition values to verify a Host-applied hit, wall occlusion and out-of-range rejection. Those test values are not Dagger balance decisions. No production Dagger Resource, starting Player instance or Pistol + permanent Dagger loadout is authored by this increment. Dagger Damage, Cooldown, Reach and HitRadius remain owner decisions.

### Runtime identity and action capabilities

- `IInventoryItemRuntime` exposes `ItemDefinition` and `InstanceId`; it has no universal use method.
- `IPlayerOwnedItemRuntime` is an optional owner-initialization capability.
- `IFirearmAction` contains only firearm-specific prediction, Host resolution and shot-presentation reconciliation.
- `PlayerWeaponActions` resolves the selected firearm action and owns pending-shot correlation.
- `IMeleeAction` is a separate close-range action capability; `MeleeWeaponRuntime` supplies its Host-authoritative collision/damage implementation.
- `PlayerMeleeActions` resolves the selected melee action and owns pending-attack correlation. It does not own Inventory membership or network sender validation.
- `PlayerMeleeAttackResolution` keeps Host-selected InstanceId, origin and result together so CombatNetwork does not read Inventory/Aim children to build a melee result.

Do not create a universal `Use()`, global ItemManager, runtime factory or event bus.

## 4. Inventory, world objects and Bomb

PlayerInventory owns four shared carried slots, membership, quantity and selected InstanceId. It stores generic runtime identity; it does not execute weapon behavior, own runtime cooldown or decide world-object lifetimes.

A carried entry and a world object are different things:
- an entry consumes a PlayerInventory slot;
- a world pickup owns world position, collision/interaction, availability and cleanup;
- an effect is not an item instance and cannot become the source of truth for ownership or gameplay.

The current static firearm runtime Nodes are children of `Player/Inventory/ItemRuntimes`. The generic `TryAddInstance` operation changes Inventory membership only; it does not instantiate, reparent or free a runtime Node. Shop and pickup/drop features must own those transitions.

The Objective Bomb remains specialized:
- `BombObjectiveRuntime` owns objective phase, carrier MatchPlayerId, position, plant/defuse progress and fuse state;
- `BombModeController` integrates objective rules with Match/Round and map sites;
- `BombWorldObject` renders/interacts with the Host snapshot;
- the Inventory Bomb entry is only a projection of objective carrier state.

BombObjectiveRuntime is not a universal throwable base class.

## 5. Authority and lifecycle

1. Authored definition data is configuration, not proof that a Player may use an item.
2. Host resolves the authenticated Player and their selected InstanceId against its own Inventory.
3. The selected action capability's Host runtime validates eligibility/cadence and resolves the mechanic.
4. Damage goes through the shared DamageInfo/IDamageable contract; presentation follows accepted results.
5. Per-instance state is discarded with that runtime's lifecycle. Shared Resource definitions are not mutated.

A new mechanic may still require integration with Damage, Vision, world lifecycle, Network or Presentation. Inventory should remain unchanged unless the carried-item contract itself changes.

## 6. Remaining work and known limits

| Area | Current state | Remaining work |
|---|---|---|
| Generic carried runtime identity | Implemented on PR #111 branch | Merge after review/CI |
| Shared hitscan runtime/content scene | Implemented on PR #111 branch | Validate scene import and exact-head CI |
| Weapon definition hierarchy/catalog | Implemented on PR #111 branch | Content/runtime tests and owner review |
| Heavy Rifle | Definition authored with approved damage/cadence | Range, spread and firing mode need review; weapon is not in starting loadout |
| Dagger | Reusable melee runtime/action, Host request validation and presentation are implemented on PR #111 | Approve Damage/Cooldown/Reach/HitRadius, author the production Dagger Resource and permanent starting instance, then playtest melee feel |
| Recoil and movement handling | Not implemented | Design only the handling parameters needed by the #88 playtest |
| Dynamic purchase/drop/pickup | Not integrated | Remains in #87/#89 and must own Node transfer lifecycle |

The Player scene still reflects the old three-firearm test loadout; it does not yet implement the approved Pistol + permanent Dagger starting loadout. Do not describe the approved death/drop/retention rules as implemented by this definition/runtime work.
