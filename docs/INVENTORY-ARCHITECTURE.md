# Inventory Architecture

**Integrated baseline reviewed:** `main` at `da6a9b287e42810361041b6d0c51e5e637debcdd` (2026-12-30).
**Status:** main remains the integrated baseline. Draft PR #111 separates generic runtime identity from firearm and melee action capabilities while retaining Inventory's membership/quantity/selection ownership; none of that candidate code is integrated until the PR is reviewed and merged.
**Related:** [PLAYER-ARCHITECTURE.md](PLAYER-ARCHITECTURE.md), [ITEM-ARCHITECTURE.md](ITEM-ARCHITECTURE.md), [SUBSYSTEM-ARCHITECTURE-REVIEW.md](SUBSYSTEM-ARCHITECTURE-REVIEW.md).

## 1. Inventory boundary

Inventory answers: what entries does this Player currently carry, how many units are in each stack, which entry is selected, and whether another entry can fit within the shared capacity.

Inventory does **not** define what an item does, own Match identity or money, decide Bomb carrier eligibility, authorize network requests, simulate world pickups, or decide what happens to equipment on death. Those responsibilities belong to Item runtimes, Match/Economy, the Bomb mode, Network adapters and the lifecycle/application workflow respectively.

| Responsibility | Current owner | Inventory relationship |
|---|---|---|
| Authored item identity, display name and MaxStack | `InventoryItemDefinition` Resource | Reads definition data |
| Firearm behavior/cooldown/hit resolution | `HitscanWeapon` | Inventory stores an optional `IInventoryItemRuntime` identity reference; `PlayerWeaponActions` invokes firearm actions separately |
| Melee behavior/cooldown/hit resolution (PR #111 candidate) | `MeleeWeaponRuntime` plus `PlayerMeleeActions` | Inventory stores only the runtime identity; the melee capability and Player-local coordinator own behavior and attack correlation |
| Carried entry membership, quantity, selection and slot count | `PlayerInventory` | Canonical owner |
| Stable Match participant identity and Team/Slot | `MatchRoster` / `MatchController` | Does not own or store it as Inventory identity |
| Wallet and purchase eligibility | Match Economy + Shop use case (Shop planned) | Purchase caller must coordinate with Inventory; Inventory only enforces capacity/membership |
| Objective Bomb carrier and objective state | `BombObjectiveRuntime` | Holds a virtual Bomb entry as a projection |
| Firearm dropped/pickup world lifetime | Not integrated; planned in Issue #89 | Future transfer must update Inventory and world item state together |
| Utility projectile/effect lifetime | Not integrated; planned in Issues #90–#93 | Consumes carried quantity after Host accepts use |
| HUD text | `Main` displays; `PlayerInventory.GetHudText()` currently formats it | Current implementation leaks a view-formatting responsibility into Inventory |

## 2. Current data model and slot rules

`PlayerInventory` stores a private `Entry` for each occupied slot:

| Field | Meaning |
|---|---|
| `Definition` | Shared authored type data (`ItemId`, `DisplayName`, `MaxStack`) |
| `InstanceId` | Unique identity for this carried entry/runtime instance |
| `Quantity` | Number of units in this entry; normally 1 for non-stackable entries |
| `Runtime` | Optional `IInventoryItemRuntime` identity reference; it does not provide a universal use API |

Identity rules:
- `ItemId` identifies a type. Multiple entries may have the same `ItemId`.
- `InstanceId` identifies one concrete entry. Two firearms of the same type are valid if their `InstanceId` values differ.
- A stack has one `InstanceId` for that stack entry; its quantity is held by that entry.
- A Bomb Inventory entry uses the fixed `PlayerInventory.BombInstanceId` and has no per-instance runtime. It is not a second objective state.

Capacity rules:
- Capacity is exactly four shared slots across all carried entry types.
- `UsedSlots` is `_items.Count`, not the sum of quantities.
- A non-stackable entry consumes one slot. Each stack consumes one slot up to its definition `MaxStack`.
- `TryAddInstance` accepts only valid definitions with `MaxStack == 1`, a non-empty unique InstanceId and an available slot. Duplicate ItemIds are allowed; duplicate InstanceIds are rejected.
- `TryAddQuantity` accepts only stackable definitions (`MaxStack > 1`), fills existing matching stacks first, then allocates additional stacks in free slots. It reports `acceptedQuantity` and can partially accept the requested quantity when capacity runs out.
- `TryRemoveQuantity` rejects zero/negative amounts, missing entries and over-removal. Removing the complete quantity removes the entry and frees its slot.
- `RemoveItem` selects a fallback entry if the removed entry was selected.

`TryAddQuantity` requires the same `InventoryItemDefinition` Resource reference when it finds an existing entry with the same ItemId. It rejects a different Resource object with that same ItemId rather than merging potentially conflicting authored definitions. This is an intentional current guard, and tests cover it.

## 3. Current scene composition: state plus runtime nodes

```text
PlayerController : CharacterBody2D
└── Inventory : PlayerInventory (Node2D)
    ├── AimOrigin : PlayerAim (Marker2D)
    └── ItemRuntimes : Node2D
        ├── Pistol : HitscanWeapon scene
        ├── LightRifle : HitscanWeapon scene
        └── Sniper : HitscanWeapon scene

PlayerController
├── Health / Movement / ControlBinding / Presentation / LocalView
└── MultiplayerSynchronizer

BombModeController
├── BombObjectiveRuntime (canonical objective state)
└── BombWorldObject (world collision and presentation)
```

This tree exposes two structural qualifications:

1. `PlayerInventory` is a `Node2D`, not a plain data object. It both owns the Inventory collection and acts as a scene container for item runtime Nodes.
2. `AimOrigin` is nested under `Inventory`, but aiming/facing is an actor capability rather than carried-item membership. The current path works; it couples PlayerAim lookup to the Inventory scene structure (`PlayerController.Aim` resolves `Inventory/AimOrigin`). Do not move it without a scoped scene/API proposal.

Pistol, Light Rifle and Sniper wrapper scenes under `Player/Inventory/ItemRuntimes` instance the shared `scenes/items/hitscan_weapon.tscn` and supply their `FirearmDefinition` plus stable `InstanceId`. They remain equipped/runtime nodes created with each Player Avatar, not dropped pickup scenes, and do not have a generic world-item lifecycle.

## 4. Logic, world representation and presentation

| Layer | Current implementation | What it owns | What it does not prove/own |
|---|---|---|---|
| Inventory state | Private `Entry` list and InstanceId dictionary in `PlayerInventory` | Carried membership, quantity, order and selection | Item use rules, world transforms or network permission |
| Firearm action | `HitscanWeapon` plus `PlayerWeaponActions` | Runtime owns firearm mechanics; PlayerWeaponActions owns selected-firearm routing and shot correlation | Inventory membership or Match ownership |
| Melee action (PR #111 candidate) | `MeleeWeaponRuntime` plus `PlayerMeleeActions` | Runtime owns melee mechanics; PlayerMeleeActions owns selected-melee routing and attack correlation | Inventory membership or Match ownership |
| Inventory scene/container | `PlayerInventory : Node2D` and its `ItemRuntimes` child | Node composition and the current parent path for carried runtime Nodes (currently firearm instances in the main baseline) | Generic world pickup/drop transfer |
| Actor spatial capability | `PlayerAim` under `AimOrigin` | Shot origin/direction from the Player transform | Inventory membership, despite its current scene-tree parent |
| Objective projection | `BombModeController` adds/removes a virtual Bomb entry from authoritative snapshots | Keeps the carried slot display aligned with the Bomb owner | Canonical Bomb carrier/phase/progress |
| World object | `BombWorldObject` | Bomb Area2D interaction surface and visual/world projection | Inventory membership or objective eligibility rules |
| HUD presentation | `PlayerInventory.GetHudText()` called by `Main` | Current formatted string for the local Inventory bar | A reusable structured Inventory snapshot or authoritative gameplay state |

### Important transition limitation

`TryAddInstance` and `RemoveItem` mutate the Inventory collection. They do not reparent, spawn, unparent, queue-free or otherwise transfer the lifetime of an `IInventoryItemRuntime` Node. That is adequate for the current statically composed firearm children and virtual Bomb entry, but it is not a complete world-to-Inventory transfer contract.

For Issue #89, the exact firearm InstanceId must move between a Host-owned world representation and the Player carried collection without creating a duplicate. The transfer coordinator must define both sides of the lifecycle; calling `TryAddInstance` alone does not accomplish that transfer.

## 5. Current runtime flows

### Player scene initialization

1. Godot instantiates the Player scene and its three firearm child scenes.
2. `PlayerController._Ready()` resolves `PlayerInventory` and calls `Initialize(this)`.
3. `PlayerInventory.Initialize` scans children of `Inventory/ItemRuntimes`, validates each `IInventoryItemRuntime` and its Definition/InstanceId, then invokes the optional `IPlayerOwnedItemRuntime` initialization capability.
4. Each valid runtime is added as one carried entry. The first runtime-backed entry is selected; PlayerWeaponActions resolves `IFirearmAction` for firearm input, while the PR #111 candidate's PlayerMeleeActions resolves `IMeleeAction` for melee input.

The integrated Player scene therefore starts with Pistol, Light Rifle and Sniper entries in this baseline. `NetworkSessionLifecycleTest` asserts three ordered firearm InstanceIds, Pistol selected and `UsedSlots == 3`.

### Selection

```text
PlayerInputAdapter
  -> PlayerController.InventoryItemSelectionRequested
  -> MatchAvatarManager event relay
  -> Main
  -> PlayerInventoryNetwork.SubmitSelection
  -> Host ProcessSelection
  -> PlayerInventory.TrySelectItem
  -> SelectedItemInstanceId replication
```

The Host-side `PlayerInventoryNetwork` checks active Match epoch, authenticated remote sender, current Avatar binding, connected state and alive state before calling `TrySelectItem`. Inventory validates that the requested InstanceId is currently carried.

`Player.tscn` replicates `Inventory.SelectedItemInstanceId`. This is a selection projection, not a full membership/quantity snapshot.

### Bomb projection

1. `BombObjectiveRuntime` owns the canonical carrier MatchPlayerId and objective transitions.
2. `BombModeController` resolves the carrier and projects the Bomb entry into that Player Inventory from Host snapshots.
3. The entry consumes one of the four shared slots. Bomb pickup is rejected when the Player has no free slot.
4. Dropping, planting, defusing or Round cleanup removes the virtual entry when the objective snapshot says the Player no longer carries it.

Inventory cannot independently grant or transfer Bomb ownership. `BombWorldObject` and `BombObjectiveRuntime` retain their separate world and rules responsibilities.

### HUD

`Main` calls `PlayerInventory.GetHudText()` and assigns the returned string to the local Inventory label. This means display formatting is currently implemented in the Inventory owner rather than a dedicated read-only presentation projection.

## 6. Authority and replication boundary

- `PlayerInventory` methods do not authenticate a peer or check Host authority. They are state operations, not a network security boundary.
- `PlayerInventoryNetwork` currently handles **selection only**. It does not add/remove arbitrary item entries, transfer firearms, consume utility, purchase items or spawn world objects.
- The Player MultiplayerSynchronizer includes `SelectedItemInstanceId`; the whole entry collection and stack quantities are not currently replicated as a generic Inventory snapshot.
- Initial firearm membership is reproduced from the same Player scene on each process. The Bomb entry is projected by the specialized Bomb snapshot flow.
- Dynamic purchased/picked-up/stacked items will need an authoritative replication path for membership and quantity. Do not assume selection replication automatically provides it.
- Inventory must validate local state invariants (membership/capacity/quantity). The Host-facing feature boundary must validate sender, Match/Round/life/phase and the right to perform the transition before calling those operations.

### Public operation and notification contract

| Kind | Current surface | Semantics / boundary |
|---|---|---|
| Mutations | `TryAddInstance`, `TryAddQuantity`, `TryRemoveQuantity`, `RemoveItem`, `AddBombItem`, `RemoveBombItem`, `ResetForRound`, `TrySelectItem` | Public state operations; none authenticates a peer or independently proves Host authority |
| Queries | `UsedSlots`, `FreeSlots`, `HasFreeSlot`, `HasBombItem`, `IsBombSelected`, `GetInstanceIdAt`, `GetQuantity`, `GetCycledInstanceId` | Read the local collection; internal runtime lookup is used by PlayerWeaponActions and (in PR #111 candidate) PlayerMeleeActions. No public immutable full-membership/quantity snapshot exists |
| Notification | `InventoryChanged` | Payload-free invalidation signal, not a typed delta or transaction result |
| Selection intent | Player input → `InventoryItemSelectionRequested` → `PlayerInventoryNetwork` | Separate from the collection notification; Host validates participant and then calls `TrySelectItem` |

`InventoryChanged` is emitted for more than membership changes: changing `SelectedItemInstanceId` also emits it. PlayerController forwards it without additional data, MatchAvatarManager relays it, and Main uses it to refresh the local HUD. Consumers must therefore re-query the Inventory; they cannot infer whether a slot, quantity or selection changed from the event itself.

The exported `SelectedItemInstanceId` setter is also the property replicated by Godot. It accepts any string and does not enforce membership. The current network request path does not use that setter: `PlayerInventoryNetwork.ProcessSelection` calls `TrySelectItem`, which checks membership. Treat the exported property as a replication-facing state field, not as the public selection command API. This is a local API/invariant risk for direct callers, not evidence that a remote client can write the Host's authoritative property.

### Dynamic stack identity and replication

When `TryAddQuantity` creates a new stack entry, it generates its `InstanceId` with `Guid.NewGuid()`. This is appropriate for a Host-created runtime entry, but it means clients must not independently replay the same add operation and expect matching IDs. A future dynamic Inventory replication contract must send Host-authored entry identity, definition/type, quantity, ordering and selection (as needed); clients should apply the authoritative projection rather than regenerate it locally. The current selection-only synchronizer does not provide this contract.

## 7. Round and Match lifecycle: current behavior vs approved rules

### As-built behavior

- `PlayerController.ResetForRound` calls `PlayerInventory.ResetForRound` on the existing Avatar.
- `ResetForRound` removes the virtual Bomb entry and selects the first runtime-backed entry (or first remaining entry). PlayerWeaponActions clears pending shot correlations; PlayerMeleeActions also clears pending predicted attacks in PR #111.
- It does not perform firearm death-drop, preserve-vs-drop decisions, free Pistol reissue, Dagger protection or utility retention logic.
- `RemoveItem` removes carried membership but does not release or transfer the runtime Node. PlayerController forwards InventoryChanged to PlayerWeaponActions, which rejects pending shots, and to PlayerMeleeActions (PR #111), which rejects pending melee predictions when their runtime is removed.
- The Inventory remains attached to the Player Avatar. Reconnect reuses the Avatar and therefore the same Inventory object; Match/Avatar release ends its lifetime.

### Approved product contract that is not yet implemented here

Issue [#85](https://github.com/TN13007/OnlineGame/issues/85) approves a new Match starting loadout of Pistol + permanent Dagger, each using one shared slot. On death, all carried firearms drop; Dagger never drops; a free Pistol is issued at the next Prepare; survivors retain their firearms; unused utility remains carried across death and Rounds. Objective Bomb still uses one shared slot.

Issue [#89](https://github.com/TN13007/OnlineGame/issues/89) defines Host-authoritative firearm death-drop, exact-InstanceId pickup, cross-Team looting, survivor retention and Round-end cleanup. Manual/voluntary firearm drop is not in the approved scope.

Issue [#90](https://github.com/TN13007/OnlineGame/issues/90) defines stackable throwable lifecycle: Host-approved use consumes exactly one unit; unused utility stacks survive death and persist across Rounds. HE, Flashbang and Smoke behavior is split into #91–#93.

The current integrated Player scene and Inventory initialization do not yet match those rules: the scene contains Pistol, LightRifle and Sniper, initialization carries all three, and there is no production Dagger-specific Resource or Dagger instance/entry. Draft PR #111 adds a reusable generic melee runtime scene and capability, but does not instantiate a configured Dagger in the production Player loadout. The existing lifecycle test explicitly asserts the three-firearm starting Inventory. This remains an as-built vs approved-design mismatch; do not silently rewrite the test or claim the approved loadout is implemented.

## 8. Inventory-to-Shop transaction seam

Issue [#87](https://github.com/TN13007/OnlineGame/issues/87) requires a Host-authoritative buy transaction: validate the entire request, price, wallet, phase and Inventory capacity before mutation; successful purchase must commit wallet deduction and Inventory addition together; a rejection must leave both unchanged; duplicate/replayed requests must not charge or add twice.

Current Inventory APIs are immediate mutations:
- `TryAddInstance` adds one entry and raises `InventoryChanged` immediately.
- `TryAddQuantity` can partially accept and reports the accepted amount; it does not promise all-or-nothing behavior.
- There is no current preflight/transaction API that coordinates Inventory mutation with a Wallet mutation.

The future Shop owner should coordinate the transaction with Match Economy and use Inventory as the capacity/membership authority. Do not move wallet, catalog, Prepare eligibility or purchase rules into PlayerInventory. If existing APIs cannot provide the required all-or-nothing operation, define the smallest Inventory API change as part of the approved Shop design rather than adding a generic transaction framework now.

## 9. Verified findings and risks

| Finding | Evidence | Consequence | Direction to consider |
|---|---|---|---|
| Inventory combines collection state with Godot scene composition | `PlayerInventory : Node2D` owns entries and scans `ItemRuntimes` children | Pure Inventory rules are harder to run independently of the Player scene; item Node lifetime is coupled to the subtree | Keep current composition until a concrete consumer needs an engine-independent state boundary; then separate collection rules from Node hosting without moving item behavior into Inventory |
| Aim is structurally nested under Inventory | `Player.tscn` path `Inventory/AimOrigin`; `PlayerController.Aim` resolves that path | An actor capability is coupled to a carried-item container path | Consider a sibling actor capability only when an approved scene/API change touches this boundary |
| HUD formatting lives in Inventory | `GetHudText()` builds labels and selection glyph; `Main` assigns it to a Label | Inventory owns a presentation string rather than exposing a structured read-only view | Move formatting to a view/projection only when Inventory HUD changes or a second consumer needs structured data |
| Firearm shot correlation lives in PlayerWeaponActions | PlayerWeaponActions stores shotId → IFirearmAction and prunes removed runtimes on InventoryChanged | Inventory remains membership/quantity/selection only | Keep other mechanism correlation in its own action owner, not PlayerInventory |
| Entry membership does not own Node lifecycle | Add/remove methods update collections but do not reparent/free usable Nodes | Future pickup/death-drop cannot be implemented by calling these APIs alone | Define one Host-side transfer owner for world Node and carried entry lifecycle in #89 |
| Dynamic membership is not a replication contract yet | Player synchronizer replicates selection; no generic entry/quantity snapshot exists | Future purchase, pickup and utility stack updates need explicit authoritative replication | Define membership/quantity replication with the concrete feature; do not broadcast client-authored Inventory state |
| Public selection property can bypass membership validation | Exported `SelectedItemInstanceId` setter stores arbitrary strings; safe operation is `TrySelectItem` | Callers can create an invalid selected ID if they bypass the validated method | Keep authoritative mutation behind `TrySelectItem`; review setter scope if the replication contract is changed |
| Approved starting loadout differs from integrated scene | #85 says Pistol + Dagger; Player scene and test currently assert Pistol + LightRifle + Sniper | Gameplay acceptance and current implementation are not aligned | Resolve under the approved weapon/loadout work; keep source facts and design acceptance distinct |

These are structural findings or documented mismatches, not assertions that the currently tested Inventory functions are malfunctioning.

## 10. Verification evidence and limits

`NetworkSessionLifecycleTest` currently covers:
- duplicate firearm ItemIds with distinct InstanceIds and rejection of duplicate InstanceId;
- the four shared slots and rejection of Bomb addition when full;
- Bomb entry idempotence, selection and slot release after removal;
- invalid firearm stacking, stack creation up to MaxStack, multiple stack entries, partial acceptance, removal and freed capacity;
- rejection of a different Resource object with the same ItemId when a stack already exists.

The same in-process lifecycle scene asserts the initial three-firearm scene membership and Bomb snapshot projection. Separate-process Host/Client tests exercise selection through the network adapter; they do not establish general dynamic membership/quantity replication for purchases, firearm pickups or throwable stacks.

CI and these tests do not prove the approved Pistol + Dagger starting loadout, death-drop/looting, Shop purchase, utility consumption/retention or a full multiplayer Inventory transfer lifecycle. Those remain feature acceptance gates in #87–#93.

## 11. What this document does not authorize

- It does not change the four-slot capacity, stack semantics, ItemId/InstanceId rules or Bomb ownership.
- It does not introduce an InventoryManager, ItemManager, global registry, generic transaction framework or universal item API.
- It does not move AimOrigin, rewrite the Player scene, or make PlayerInventory a plain C# object.
- It does not add dynamic Inventory replication, Shop transactions, firearm transfer, throwable use or death-drop code.
- It does not approve voluntary/manual firearm dropping or unresolved utility MaxStack/effect values.

Any implementation that changes the Inventory public contract, Player scene structure, replication or lifecycle must be scoped under its owning feature and follow [WORKFLOW.md](WORKFLOW.md) approval requirements.