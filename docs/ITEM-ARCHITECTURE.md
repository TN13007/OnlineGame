# Item Architecture

**Integrated baseline before the Player/Character rename:** `main` at `d4312128e8a52b0effa3ed1eba1b8fdee6681e1b` (2026-12-30).  
**Status:** the generic runtime/action split described here is integrated on main by PR #111. This document records the implemented item data, runtime and world-object boundaries.

This document separates authored item data, per-instance runtime behavior, carried Inventory entries and world-space representations. See [CHARACTER-ARCHITECTURE](CHARACTER-ARCHITECTURE.md), [INVENTORY-ARCHITECTURE](INVENTORY-ARCHITECTURE.md) and [DEPENDENCY-MATRIX](DEPENDENCY-MATRIX.md) for adjacent ownership.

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
- `WeaponDefinition` adds the weapon-family invariant: MaxStack must equal one, plus the authored IsPermanent policy used by future death-drop eligibility checks.
- `FirearmDefinition` owns IsAutomatic, Damage, Range, FireCooldown, base SpreadAngleDegrees, recoil accumulation/recovery, movement spread and presentation tint/audio.
- `MeleeWeaponDefinition` owns Damage, Reach, HitRadius and Cooldown. Its values must be explicitly authored; the Resource intentionally has no gameplay defaults.
- `WeaponCatalog` validates non-empty definitions, each definition's own rules and unique ItemIds. It provides lookup only. It does not spawn, cache or manage runtime Nodes.

The definitions are immutable configuration during a Match. Cooldowns, random-generator state, recoil accumulation, owner references and hit-resolution state belong to a concrete runtime.

## 2. Current authored weapon content on this branch

| Weapon | Definition | Damage | Fire interval | Other current values |
|---|---|---:|---:|---|
| Pistol | FirearmDefinition | 20 | 0.24 s | Range 700; base spread 1.3°; low recoil, low movement penalty; semi-automatic |
| Light Rifle | FirearmDefinition | 20 | 0.16 s | Range 850; base spread 2.2°; automatic, strong sustained-fire bloom and moderate movement penalty |
| Heavy Rifle | FirearmDefinition | 30 | 0.20 s | Range 700; base spread 0.8°; semi-automatic, stable standing bursts but a heavy movement penalty |
| Sniper | FirearmDefinition | 50 | 1.00 s | Range 1400; base spread 0.2°; accurate while stationary, very large movement penalty and slow recoil recovery |
| Dagger | MeleeWeaponDefinition | 40 | 0.65 s | Reach 56; HitRadius 10; permanent starting fallback; Host-authoritative ShapeCast2D |

Damage and cadence follow the approved #85 baseline. The remaining values are a provisional sample profile selected for the first implementation pass, not playtest-validated balance. The Pistol is the controllable fallback; Light Rifle trades sustained output for bloom; Heavy Rifle rewards stationary burst timing but punishes movement; Sniper rewards stationary precision and punishes repositioning. Dagger deals 40 damage every 0.65 s, so it needs three hits (1.30 s between first and third hit) to defeat a 100-HP unarmored Player. The same-direction 40-durability Armor case requires four hits (1.95 s). These calculations omit misses, latency and movement.

`resources/weapons/weapon_catalog.tres` contains all five definitions. The Dagger Resource sets `IsPermanent = true`; this flag makes the death-drop policy explicit for the future #89 drop flow, but this branch does not implement firearm world-drop or pickup lifecycle.

## 3. Runtime behavior and presentation

### Hitscan firearms

- `HitscanWeapon` is the shared Host-authoritative runtime for the hitscan family.
- It consumes a `FirearmDefinition`, has one stable InstanceId, binds to one Player owner, owns its cooldown and spread RNG, and resolves the Host raycast hit.
- It submits damage through `IDamageable.TakeDamage(DamageInfo)`.
- Each runtime owns transient recoil buildup and recovery. Host derives the movement-spread fraction from authoritative Player velocity; no mutable recoil state is stored in the shared Resource.
- `WeaponPresentation` remains a child adapter for muzzle, tracer, impact, light and audio effects. The definition supplies a tint, sample shot stream and pitch scale; presentation does not own damage, Inventory membership or balance configuration.
- `scenes/items/hitscan_weapon.tscn` owns the reusable Node structure. Pistol, Light Rifle and Sniper wrapper scenes only supply their definition and stable InstanceId.

This keeps a new hitscan variant out of Inventory code and avoids duplicating the runtime/presentation Node tree per firearm. A variant still needs its authored Resource and its instance identity/lifecycle to be supplied by the feature that creates or equips it.

### Melee

This PR branch adds a reusable melee execution path without authoring a production Dagger balance profile:

- `IMeleeAction` is a separate capability for prediction, Host resolution and result reconciliation. It is not a generic `Use()` interface.
- `MeleeWeaponRuntime` consumes `MeleeWeaponDefinition`, owns per-instance cooldown and uses a `ShapeCast2D` sweep over configured Reach/HitRadius. The nearest collision stops the attack; a blocking wall prevents damage to anything behind it.
- The first `IDamageable` collision receives `DamageInfo` from the Host runtime. The melee runtime does not read or mutate the target's HP/Armor implementation.
- `CharacterMeleeActions` coordinates only the selected `IMeleeAction` and predicted-attack correlation. `CharacterMeleeAttackResolution` returns the selected InstanceId, authoritative origin and result together.
- Client requests contain only an attack sequence ID and aim rotation. Host resolves the sender to the current Player/MatchPlayerId, then resolves the Host-owned selected runtime and derives the attack origin, hit and damage. The Client does not submit a target, origin, item identity or damage claim.
- `MeleeWeaponPresentation` renders local prediction and Host-confirmed/remote swing feedback; it does not decide hits or apply damage.

The E2E regression still uses synthetic melee test values to isolate Host-authoritative hit attribution, wall occlusion and out-of-range rejection. Production Dagger now has a separate sample Resource and starting runtime; its numerical values are provisional and must be revisited after owner playtest.

### Runtime identity and action capabilities

- `IInventoryItemRuntime` exposes `ItemDefinition` and `InstanceId`; it has no universal use method.
- `ICharacterOwnedItemRuntime` is an optional owner-initialization capability.
- `IFirearmAction` contains only firearm-specific prediction, Host resolution and shot-presentation reconciliation.
- `CharacterWeaponActions` resolves the selected firearm action and owns pending-shot correlation.
- `IMeleeAction` is a separate close-range action capability; `MeleeWeaponRuntime` supplies its Host-authoritative collision/damage implementation.
- `CharacterMeleeActions` resolves the selected melee action and owns pending-attack correlation. It does not own Inventory membership or network sender validation.
- `CharacterMeleeAttackResolution` keeps Host-selected InstanceId, origin and result together so CombatNetwork does not read Inventory/Aim children to build a melee result.

Do not create a universal `Use()`, global ItemManager, runtime factory or event bus.

## 4. Inventory, world objects and Bomb

CharacterInventory owns four shared carried slots, membership, quantity and selected InstanceId. It stores generic runtime identity; it does not execute weapon behavior, own runtime cooldown or decide world-object lifetimes.

A carried entry and a world object are different things:
- an entry consumes a CharacterInventory slot;
- a world pickup owns world position, collision/interaction, availability and cleanup;
- an effect is not an item instance and cannot become the source of truth for ownership or gameplay.

The starting Pistol and permanent Dagger runtime Nodes are children of `Player/Inventory/ItemRuntimes`; other authored firearm wrapper scenes remain available as content/test templates and are not free-issued. The generic `TryAddInstance` operation changes Inventory membership only; it does not instantiate, reparent or free a runtime Node. Shop and pickup/drop features must own those transitions.

The Objective Bomb remains specialized:
- `RoundController` owns the generic IRoundMode lifecycle and sequential RoundResult commit;
- `BombMode` implements IRoundMode, owns Bomb-specific eligibility, Combat clock/outcome and validates Match/Character/map/input facts;
- `BombEntity` owns objective phase, carrier MatchPlayerId, position and plant/defuse/fuse clocks, then emits committed transition events to BombMode;
- `BombWorldObject` renders/interacts with the Host snapshot;
- the Inventory Bomb entry is only a projection of Entity carrier state.

BombEntity is not a universal throwable base class; HE/Flash/Smoke have separate future projectile/effect lifecycles.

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
| Heavy Rifle | Definition and shared hitscan wrapper authored with approved damage/cadence | Sample range, spread and firing-mode profile needs playtest review; not in starting loadout |
| Dagger | Production sample Resource/runtime, permanent Pistol + Dagger starting loadout and Host request validation are implemented on this stack | Playtest damage/cooldown/reach/hit shape; tune values after owner review |
| Recoil and movement handling | Data-authored recoil buildup/recovery and velocity-derived movement spread are implemented | Tune the sample profiles after comparative playtests |
| Dynamic purchase/drop/pickup | Not integrated | Remains in #87/#89 and must own Node transfer lifecycle |

The Player scene now starts with Pistol + permanent Dagger, as approved in #85. The actual death-drop/reissue/retention and world pickup transitions remain owned by #89 and are not implemented here.
