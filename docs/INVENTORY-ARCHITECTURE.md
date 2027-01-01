# Inventory Architecture

**Integrated baseline before the Player/Character rename:** `main` at `d4312128e8a52b0effa3ed1eba1b8fdee6681e1b` (2026-12-30).
**Status:** as-built reference. The generic runtime identity and firearm/melee action capability split was integrated by PR #111; CharacterInventory remains the owner of carried membership, quantity, slots and selection.
**Related:** [CHARACTER-ARCHITECTURE.md](CHARACTER-ARCHITECTURE.md), [ITEM-ARCHITECTURE.md](ITEM-ARCHITECTURE.md), [SUBSYSTEM-ARCHITECTURE-REVIEW.md](SUBSYSTEM-ARCHITECTURE-REVIEW.md).

## 1. Inventory boundary

Inventory answers: what entries does this Player currently carry, how many units are in each stack, which entry is selected, and whether another entry can fit within the shared capacity.

Inventory does **not** define what an item does, own Match identity or money, decide Bomb carrier eligibility, authorize network requests, simulate world pickups, or decide what happens to equipment on death. Those responsibilities belong to Item runtimes, Match/Economy, the Bomb mode, Network adapters and the lifecycle/application workflow respectively.

| Responsibility | Current owner | Inventory relationship |
|---|---|---|
| Authored item identity, display name and MaxStack | `InventoryItemDefinition` Resource | Reads definition data |
| Firearm behavior/cooldown/hit resolution | `HitscanWeapon` | Inventory stores an optional `IInventoryItemRuntime` identity reference; `CharacterWeaponActions` invokes firearm actions separately |
| Melee behavior/cooldown/hit resolution (PR #111 candidate) | `MeleeWeaponRuntime` plus `CharacterMeleeActions` | Inventory stores only the runtime identity; the melee capability and Player-local coordinator own behavior and attack correlation |
| Carried entry membership, quantity, selection and slot count | `CharacterInventory` | Canonical owner |
| Stable Match participant identity and Team/Slot | `MatchRoster` / `MatchController` | Does not own or store it as Inventory identity |
| Wallet and purchase eligibility | Match Economy + Shop use case (Shop planned) | Purchase caller must coordinate with Inventory; Inventory only enforces capacity/membership |
| Objective Bomb carrier and objective state | `BombObjectiveRuntime` | Holds a virtual Bomb entry as a projection |
| Firearm dropped/pickup world lifetime | Not integrated; planned in Issue #89 | Future transfer must update Inventory and world item state together |
| Utility projectile/effect lifetime | Not integrated; planned in Issues #90–#93 | Consumes carried quantity after Host accepts use |
| HUD text | `Main` displays; `CharacterInventory.GetHudText()` currently formats it | Current implementation leaks a view-formatting responsibility into Inventory |

## 2. Current data model and slot rules

`CharacterInventory` stores a private `Entry` for each occupied slot:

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
- A Bomb Inventory entry uses the fixed `CharacterInventory.BombInstanceId` and has no per-instance runtime. It is not a second objective state.

Capacity rules:
- Capacity is exactly four shared slots across all carried entry types.
- `UsedSlots` is `_items.Count`, not the sum of quantities.
- A non-stackable entry consumes one slot. Each stack consumes one slot up to its definition `MaxStack`.
- `TryAddInstance` accepts only valid definitions with `MaxStack == 1`, a non-empty unique InstanceId and an available slot. Duplicate ItemIds are allowed; duplicate InstanceIds are rejected.
- `TryAddQuantity` accepts only stackable definitions (`MaxStack > 1`), fills existing matching stacks first, then allocates additional stacks in free slots. It reports `acceptedQuantity` and can partially accept the requested quantity when capacity runs out.
- `ContentChanged` is raised only when entry membership or stack quantity changes. Selection changes continue to raise `InventoryChanged` for existing action/UI consumers but do not raise `ContentChanged`. Shop loadout replication listens to the content event.
- `TryRemoveQuantity` rejects zero/negative amounts, missing entries and over-removal. Removing the complete quantity removes the entry and frees its slot.
- `RemoveItem` selects a fallback entry if the removed entry was selected.

`TryAddQuantity` requires the same `InventoryItemDefinition` Resource reference when it finds an existing entry with the same ItemId. It rejects a different Resource object with that same ItemId rather than merging potentially conflicting authored definitions. This is an intentional current guard, and tests cover it.

## 3. Current scene composition: state plus runtime nodes

```text
CharacterController : CharacterBody2D
└── Inventory : CharacterInventory (Node2D)
    ├── AimOrigin : CharacterAim (Marker2D)
    └── ItemRuntimes : Node2D
        ├── Pistol : HitscanWeapon scene
        └── Dagger : MeleeWeaponRuntime scene

CharacterController
├── Health / Movement / ControlBinding / Presentation / LocalView
└── MultiplayerSynchronizer

BombModeController
├── BombObjectiveRuntime (canonical objective state)
└── BombWorldObject (world collision and presentation)
```

This tree exposes two structural qualifications:

1. `CharacterInventory` is a `Node2D`, not a plain data object. It both owns the Inventory collection and acts as a scene container for item runtime Nodes.
2. `AimOrigin` is nested under `Inventory`, but aiming/facing is an actor capability rather than carried-item membership. The current path works; it couples CharacterAim lookup to the Inventory scene structure (`CharacterController.Aim` resolves `Inventory/AimOrigin`). Do not move it without a scoped scene/API proposal.

The Player scene starts with Pistol and permanent Dagger. Firearm wrapper scenes instance the shared `scenes/items/hitscan_weapon.tscn`; the Dagger wrapper instances `scenes/items/melee_weapon.tscn`. All supply a specialized definition and stable `InstanceId`. Non-default firearms remain catalog content/test fixtures; they are not free-issued by the Player scene.

## 4. Logic, world representation and presentation

| Layer | Current implementation | What it owns | What it does not prove/own |
|---|---|---|---|
| Inventory state | Private `Entry` list and InstanceId dictionary in `CharacterInventory` | Carried membership, quantity, order and selection | Item use rules, world transforms or network permission |
| Firearm action | `HitscanWeapon` plus `CharacterWeaponActions` | Runtime owns firearm mechanics; CharacterWeaponActions owns selected-firearm routing and shot correlation | Inventory membership or Match ownership |
| Melee action (PR #111 candidate) | `MeleeWeaponRuntime` plus `CharacterMeleeActions` | Runtime owns melee mechanics; CharacterMeleeActions owns selected-melee routing and attack correlation | Inventory membership or Match ownership |
| Inventory scene/container | `CharacterInventory : Node2D` and its `ItemRuntimes` child | Node composition and the current parent path for carried runtime Nodes (currently firearm instances in the main baseline) | Generic world pickup/drop transfer |
| Actor spatial capability | `CharacterAim` under `AimOrigin` | Shot origin/direction from the Player transform | Inventory membership, despite its current scene-tree parent |
| Objective projection | `BombModeController` adds/removes a virtual Bomb entry from authoritative snapshots | Keeps the carried slot display aligned with the Bomb owner | Canonical Bomb carrier/phase/progress |
| World object | `BombWorldObject` | Bomb Area2D interaction surface and visual/world projection | Inventory membership or objective eligibility rules |
| HUD presentation | `CharacterInventory.GetHudText()` called by `Main` | Current formatted string for the local Inventory bar | A reusable structured Inventory snapshot or authoritative gameplay state |

### Important transition limitation

`TryAddInstance` and `RemoveItem` mutate the Inventory collection. They do not reparent, spawn, unparent, queue-free or otherwise transfer the lifetime of an `IInventoryItemRuntime` Node. That is adequate for the current statically composed firearm children and virtual Bomb entry, but it is not a complete world-to-Inventory transfer contract.

For Issue #89, the exact firearm InstanceId must move between a Host-owned world representation and the Player carried collection without creating a duplicate. The transfer coordinator must define both sides of the lifecycle; calling `TryAddInstance` alone does not accomplish that transfer.

## 5. Current runtime flows

### Player scene initialization

1. Godot instantiates the Player scene and its Pistol and Dagger runtime child scenes.
2. `CharacterController._Ready()` resolves `CharacterInventory` and calls `Initialize(this)`.
3. `CharacterInventory.Initialize` scans children of `Inventory/ItemRuntimes`, validates each `IInventoryItemRuntime` and its Definition/InstanceId, then invokes the optional `ICharacterOwnedItemRuntime` initialization capability.
4. Each valid runtime is added as one carried entry. The first runtime-backed entry is selected; CharacterWeaponActions resolves `IFirearmAction` for firearm input, while the PR #111 candidate's CharacterMeleeActions resolves `IMeleeAction` for melee input.

The stacked Player scene starts with Pistol and permanent Dagger. `NetworkSessionLifecycleTest` asserts these two ordered runtime InstanceIds, Pistol selected and `UsedSlots == 2`; the multiplayer Inventory RPC test adds Light Rifle and Sniper only as synthetic test fixtures.

### Selection

```text
PlayerInputAdapter
  -> CharacterController.InventoryItemSelectionRequested
  -> MatchCharacterManager event relay
  -> Main
  -> CharacterInventoryNetwork.SubmitSelection
  -> Host ProcessSelection
  -> CharacterInventory.TrySelectItem
  -> SelectedItemInstanceId replication
```

The Host-side `CharacterInventoryNetwork` checks active Match epoch, authenticated remote sender, current Character binding, connected state and alive state before calling `TrySelectItem`. Inventory validates that the requested InstanceId is currently carried.

`character.tscn` replicates `Inventory.SelectedItemInstanceId`. This is a selection projection, not a full membership/quantity snapshot.

### Bomb projection

1. `BombObjectiveRuntime` owns the canonical carrier MatchPlayerId and objective transitions.
2. `BombModeController` resolves the carrier and projects the Bomb entry into that Player Inventory from Host snapshots.
3. The entry consumes one of the four shared slots. Bomb pickup is rejected when the Player has no free slot.
4. Dropping, planting, defusing or Round cleanup removes the virtual entry when the objective snapshot says the Player no longer carries it.

Inventory cannot independently grant or transfer Bomb ownership. `BombWorldObject` and `BombObjectiveRuntime` retain their separate world and rules responsibilities.

### HUD

`Main` calls `CharacterInventory.GetHudText()` and assigns the returned string to the local Inventory label. This means display formatting is currently implemented in the Inventory owner rather than a dedicated read-only presentation projection.

## 6. Authority and replication boundary

- `CharacterInventory` methods do not authenticate a peer or check Host authority. They are state operations, not a network security boundary.
- `CharacterInventoryNetwork` currently handles **selection only**. It does not add/remove arbitrary item entries, transfer firearms, consume utility, purchase items or spawn world objects.
- The Player MultiplayerSynchronizer includes `SelectedItemInstanceId`; the whole entry collection and stack quantities are not currently replicated as a generic Inventory snapshot.
- Initial firearm membership is reproduced from the same Player scene on each process. The Bomb entry is projected by the specialized Bomb snapshot flow.
- Dynamic purchased/picked-up/stacked items will need an authoritative replication path for membership and quantity. Do not assume selection replication automatically provides it.
- Inventory must validate local state invariants (membership/capacity/quantity). The Host-facing feature boundary must validate sender, Match/Round/life/phase and the right to perform the transition before calling those operations.

### Public operation and notification contract

| Kind | Current surface | Semantics / boundary |
|---|---|---|
| Mutations | `TryAddInstance`, `TryAddQuantity`, `TryRemoveQuantity`, `RemoveItem`, `AddBombItem`, `RemoveBombItem`, `ResetForRound`, `TrySelectItem` | Public state operations; none authenticates a peer or independently proves Host authority |
| Queries | `UsedSlots`, `FreeSlots`, `HasFreeSlot`, `HasBombItem`, `IsBombSelected`, `GetInstanceIdAt`, `GetQuantity`, `GetCycledInstanceId` | Read the local collection; internal runtime lookup is used by CharacterWeaponActions and (in PR #111 candidate) CharacterMeleeActions. No public immutable full-membership/quantity snapshot exists |
| Notification | `InventoryChanged` / `ContentChanged` | `InventoryChanged` covers selection and content for existing consumers; `ContentChanged` is raised only for membership/quantity changes and feeds Shop loadout replication |
| Selection intent | Player input → `InventoryItemSelectionRequested` → `CharacterInventoryNetwork` | Separate from the collection notification; Host validates participant and then calls `TrySelectItem` |

`InventoryChanged` is emitted for selection and content changes. `ContentChanged` is emitted only for membership/quantity mutations. CharacterController forwards both without additional data; consumers re-query Inventory rather than infer a typed delta. This lets Shop avoid publishing loadouts when only `SelectedItemInstanceId` changes.

The exported `SelectedItemInstanceId` setter is also the property replicated by Godot. It accepts any string and does not enforce membership. The current network request path does not use that setter: `CharacterInventoryNetwork.ProcessSelection` calls `TrySelectItem`, which checks membership. Treat the exported property as a replication-facing state field, not as the public selection command API. This is a local API/invariant risk for direct callers, not evidence that a remote client can write the Host's authoritative property.

### Dynamic stack identity and replication

When `TryAddQuantity` creates a new stack entry, it generates its `InstanceId` with `Guid.NewGuid()`. This is appropriate for a Host-created runtime entry, but it means clients must not independently replay the same add operation and expect matching IDs. A future dynamic Inventory replication contract must send Host-authored entry identity, definition/type, quantity, ordering and selection (as needed); clients should apply the authoritative projection rather than regenerate it locally. The current selection-only synchronizer does not provide this contract.

## 7. Round and Match lifecycle: current behavior vs approved rules

### As-built behavior

- `CharacterController.ResetForRound` calls `CharacterInventory.ResetForRound` on the existing Character.
- `ResetForRound` removes the virtual Bomb entry and selects the first runtime-backed entry (or first remaining entry). CharacterWeaponActions clears pending shot correlations; CharacterMeleeActions also clears pending predicted attacks in PR #111.
- It does not perform firearm death-drop, preserve-vs-drop decisions, free Pistol reissue, Dagger protection or utility retention logic.
- `RemoveItem` removes carried membership but does not release or transfer the runtime Node. CharacterController forwards InventoryChanged to CharacterWeaponActions, which rejects pending shots, and to CharacterMeleeActions (PR #111), which rejects pending melee predictions when their runtime is removed.
- The Inventory remains attached to the Player Character. Reconnect reuses the Character and therefore the same Inventory object; Match/Character release ends its lifetime.

### Approved product contract and remaining Inventory integration

Issue [#85](https://github.com/TN13007/OnlineGame/issues/85) approves a new Match starting loadout of Pistol + permanent Dagger, each using one shared slot. On death, all carried firearms drop; Dagger never drops; a free Pistol is issued at the next Prepare; survivors retain their firearms; unused utility remains carried across death and Rounds. Objective Bomb still uses one shared slot.

Issue [#89](https://github.com/TN13007/OnlineGame/issues/89) defines Host-authoritative firearm death-drop, exact-InstanceId pickup, cross-Team looting, survivor retention and Round-end cleanup. Manual/voluntary firearm drop is not in the approved scope.

Issue [#90](https://github.com/TN13007/OnlineGame/issues/90) defines stackable throwable lifecycle: Host-approved use consumes exactly one unit; unused utility stacks survive death and persist across Rounds. HE, Flashbang and Smoke behavior is split into #91–#93.

The stacked branch now matches the approved Pistol + permanent Dagger starting loadout and records the Dagger persistence policy. Actual death-drop, free Pistol reissue, survivor retention, world pickup/looting and utility persistence remain separate #87–#93 integration work; do not claim those transitions are implemented by this weapon-content change.

## 8. Shop purchase ownership and transaction seam

Issue [#87](https://github.com/TN13007/OnlineGame/issues/87) is implemented as a Host-authoritative purchase path.

| Concern | Owner | Responsibility |
|---|---|---|
| Purchasable definitions and price | `InventoryItemDefinition.ShopPrice` + existing `WeaponCatalog` | The authored definition carries its price. A zero price means it is not sold. Shop filters valid non-permanent `FirearmDefinition` entries; it does not maintain a second price catalog. |
| Wallet balance and debit | `MatchEconomyRuntime` | Owns the balance and exposes `TrySpend`. It does not know about Inventory or Shop UI. |
| Item membership and slot capacity | `CharacterInventory` | Owns the four shared slots. `TryAddRuntimeNode` registers a runtime-backed item and can defer `InventoryChanged` until the coordinating operation commits. |
| Purchase workflow | `ShopPurchaseCoordinator` | Validates sender-derived MatchPlayer, current Character, Prepare deadline, trusted definition, funds and free slot; then adds the Host-created runtime and debits the wallet synchronously. |
| RPC and replication | `ShopNetwork` | Derives remote sender from RPC context, scopes request IDs by Match epoch/MatchPlayer for the entire Match, returns the result privately and sends Host-authored Shop firearm snapshots to peers. |
| Local presentation | `ShopViewController` | Displays cash, the current Prepare countdown, four-slot contents and authored items. It sends intent only; it has no gameplay authority. |
| Composition | `ShopCompositionRoot` | Resolves sibling owners and creates the three Shop objects. It is a scene child under `CanvasLayer`; `Main.cs` does not call or wire Shop methods. |

Transaction order is synchronous on the Host:
1. Resolve authenticated sender `PeerId` to the current stable `MatchPlayerId`; reject disconnected, forfeited, dead or otherwise unbound Players.
2. Validate the existing `RoundController` Prepare phase and elapsed Prepare deadline, the catalog definition, wallet and one free Inventory slot.
3. Create the runtime using the shared hitscan scene and add its Inventory entry without publishing a change.
4. Debit the exact `ShopPrice` through `MatchEconomyRuntime.TrySpend`. If that unexpectedly fails, remove the unannounced entry and free the runtime; no success projection is emitted.
5. Publish `InventoryChanged`; `ShopNetwork` observes the committed Inventory change and sends the current Shop-firearm snapshot to peers. Publish the buyer's private wallet balance through `MatchEconomyNetwork` and return the purchase result privately.

The Inventory add and wallet debit occur in one synchronous Host call with no await or externally visible Inventory notification between them. A request replay within the same Match epoch and MatchPlayer returns the cached result rather than performing the transaction again.

The current v1 catalog intentionally exposes only Light Rifle ($2,700), Heavy Rifle ($3,300) and Sniper ($4,500). Pistol and Dagger remain free-issued; HE, Flashbang, Smoke and Armor remain unavailable until their definitions, runtime behavior or approved price rules exist. No Shop placeholder entries are created for unfinished items.

This is a firearm purchase path, not a generic transaction framework. Stack purchases should be added when the relevant utility definitions and runtime behavior are integrated; the existing partial-acceptance `TryAddQuantity` must not be used as an all-or-nothing purchase operation.

## 9. Verified findings and risks

| Finding | Evidence | Consequence | Direction to consider |
|---|---|---|---|
| Inventory combines collection state with Godot scene composition | `CharacterInventory : Node2D` owns entries and scans `ItemRuntimes` children | Pure Inventory rules are harder to run independently of the Player scene; item Node lifetime is coupled to the subtree | Keep current composition until a concrete consumer needs an engine-independent state boundary; then separate collection rules from Node hosting without moving item behavior into Inventory |
| Aim is structurally nested under Inventory | `character.tscn` path `Inventory/AimOrigin`; `CharacterController.Aim` resolves that path | An actor capability is coupled to a carried-item container path | Consider a sibling actor capability only when an approved scene/API change touches this boundary |
| HUD formatting lives in Inventory | `GetHudText()` builds labels and selection glyph; `Main` assigns it to a Label | Inventory owns a presentation string rather than exposing a structured read-only view | Move formatting to a view/projection only when Inventory HUD changes or a second consumer needs structured data |
| Firearm shot correlation lives in CharacterWeaponActions | CharacterWeaponActions stores shotId → IFirearmAction and prunes removed runtimes on InventoryChanged | Inventory remains membership/quantity/selection only | Keep other mechanism correlation in its own action owner, not CharacterInventory |
| Entry membership does not own Node lifecycle | Add/remove methods update collections but do not reparent/free usable Nodes | Future pickup/death-drop cannot be implemented by calling these APIs alone | Define one Host-side transfer owner for world Node and carried entry lifecycle in #89 |
| Dynamic Inventory membership is feature-specific | Player synchronizer replicates selection; ShopNetwork sends a Host-authored snapshot of current Shop-priced firearms to every peer after Match start, peer reconnect, Character identity/visibility changes, or any Character Inventory change. Clients reconcile only those Shop-priced firearm entries; the generic Inventory membership/quantity protocol remains separate; there is still no generic entry/quantity snapshot for pickup or stack updates | Shop-priced firearms reconcile additions and removals, including drop/death outcomes. Other item types and their mutable quantities still need their own authoritative replication contract | Extend the concrete feature's replication path; do not broadcast client-authored Inventory state |
| Public selection property can bypass membership validation | Exported `SelectedItemInstanceId` setter stores arbitrary strings; safe operation is `TrySelectItem` | Callers can create an invalid selected ID if they bypass the validated method | Keep authoritative mutation behind `TrySelectItem`; review setter scope if the replication contract is changed |
| Starting loadout | #85 says Pistol + Dagger; stacked branch now has those two ordered defaults | Death-drop and reissue transitions are not implemented in this branch | Keep Dagger permanent; let #89 own firearm/world transfer and free Pistol reissue |

These are structural findings or documented mismatches, not assertions that the currently tested Inventory functions are malfunctioning.

## 10. Verification evidence and limits

`NetworkSessionLifecycleTest` currently covers:
- duplicate firearm ItemIds with distinct InstanceIds and rejection of duplicate InstanceId;
- the four shared slots and rejection of Bomb addition when full;
- Bomb entry idempotence, selection and slot release after removal;
- invalid firearm stacking, stack creation up to MaxStack, multiple stack entries, partial acceptance, removal and freed capacity;
- rejection of a different Resource object with the same ItemId when a stack already exists.

The same in-process lifecycle scene asserts the two-item Pistol + Dagger scene membership and Bomb snapshot projection. Separate-process Host/Client tests exercise selection through the network adapter; they do not establish general dynamic membership/quantity replication for purchases, firearm pickups or throwable stacks.

CI and these tests do not prove the approved Pistol + Dagger starting loadout, death-drop/looting, Shop purchase, utility consumption/retention or a full multiplayer Inventory transfer lifecycle. Those remain feature acceptance gates in #87–#93.

## 11. What this document does not authorize

- It does not change the four-slot capacity, stack semantics, ItemId/InstanceId rules or Bomb ownership.
- It does not introduce an InventoryManager, ItemManager, global registry, generic transaction framework or universal item API.
- It does not move AimOrigin, rewrite the Player scene, or make CharacterInventory a plain C# object.
- It does not add dynamic Inventory replication, Shop transactions, firearm transfer, throwable use or death-drop code.
- It does not approve voluntary/manual firearm dropping or unresolved utility MaxStack/effect values.

Any implementation that changes the Inventory public contract, Player scene structure, replication or lifecycle must be scoped under its owning feature and follow [WORKFLOW.md](WORKFLOW.md) approval requirements.
