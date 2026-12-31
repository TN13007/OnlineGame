# Architecture Map — OnlineGame

**Integrated baseline before the Player/Character rename:** `main` at `d4312128e8a52b0effa3ed1eba1b8fdee6681e1b` (2026-12-30, including PRs #111, #114 and #115).
**Detailed contracts:** [Dependency and Foundation Matrix](DEPENDENCY-MATRIX.md) maps prerequisites and consumers; [Character Architecture](CHARACTER-ARCHITECTURE.md), [Item Architecture](ITEM-ARCHITECTURE.md), [Inventory Architecture](INVENTORY-ARCHITECTURE.md), [Match Architecture](MATCH-ARCHITECTURE.md), [Room Architecture](ROOM-ARCHITECTURE.md), [Mode Architecture](MODE-ARCHITECTURE.md), [Network Architecture](NETWORK-ARCHITECTURE.md) and [System Lifecycle](SYSTEM-LIFECYCLE.md) hold the deeper subsystem/lifecycle references; this map is the cross-subsystem overview.  
**Purpose:** record the implementation that exists today so future changes can preserve ownership and dependency direction. This is an as-built map, not a proposal to migrate the game to another architecture. The dependency classifications and feature prerequisite matrix live in [DEPENDENCY-MATRIX.md](DEPENDENCY-MATRIX.md).

## Terminology and identity boundary

- **Player** is a Room/Match participant identity and input/control source. `MatchPlayer` carries MatchPlayerId, Team and Slot; PeerId is a rebindable transport route.
- **Character** is the gameplay actor, rooted at `CharacterController : CharacterBody2D`. It owns transform, collision, HP/life, Armor, movement, Inventory and combat-facing actor capabilities.
- **Avatar** is only the visual child `CharacterAvatar : Node2D` under Character. It projects body, health label, animation and VFX; it does not own gameplay state or lifecycle.
- During a Match, each active Player identity is mapped to one Character by `MatchCharacterManager`. A Spectator has no gameplay Character. MatchCharacterManager owns Character node lifetime; it does not own the Avatar separately.



## 1. Architectural shape

OnlineGame is a **Modular Monolith** built on the Godot Scene Tree and C# component composition. A single Godot process hosts the application and its gameplay subsystems; the Host is authoritative for shared multiplayer state.

Clean Architecture is used selectively where isolating rules is valuable:

- **Character:** Domain / Application / Godot adapters, composed by `CharacterController`.
- **Match:** engine-independent `MatchRuntime` and domain rules behind `MatchController`.
- **Bomb:** engine-independent objective and round runtimes behind Godot/network adapters.
- **Vision:** geometry/profile calculation is separated from local rendering and Host visibility integration.

This is **not ECS**. Character is a `CharacterBody2D` composed from child Nodes and ordinary C# objects. There is no global Entity registry, archetype/sparse-set component store, or world-level system query loop. No ECS migration is needed for the current room size or gameplay.

## 2. Ownership map

| State / resource | Canonical owner | Other systems may do |
|---|---|---|
| ENet peer, local connection state, retry/timeout timers | `NetworkConnection` | Notify Room/Main of connect, disconnect and recovery events |
| Room participants, role, Team/Slot while in Room, ResumeToken and 30s reservation | `RoomLobby` via `RoomMembership`; configuration and lifecycle via their dedicated objects | Integration controllers translate Room events into Match/Character/Round/Spectator operations; snapshots project Room-owned state |
| Match-local identity, frozen Team/Slot, current PeerId binding and permanent Forfeit | `MatchController` / `MatchRoster` | Room validates a resume claim; `RoomPlayerIntegrationController` requests a rebind after that claim succeeds |
| Score, played-round count, role assignment and physical side rotation | `MatchRuntime` | `MatchRoundResultCoordinator` applies accepted RoundResult data and asks Room to end the Match when the target score is reached |
| Match-scoped wallets, personal reward accumulation, Team loss streaks and settlement records | `MatchEconomyRuntime`, owned by `MatchController` | `MatchKillRewardIntegration` and `BombEconomyIntegration` supply trusted action facts; `MatchRoundResultCoordinator` settles only after Match accepts the RoundResult |
| Owner-only wallet projection and local balance cache | `MatchEconomyNetwork` | `MatchRoundResultCoordinator` asks the adapter to send the current balance only to the owning Player's current PeerId; no shared Room/Player snapshot carries wallet data |
| Round phase/timer and MatchPlayerId-keyed elimination | `RoundController` / `RoundParticipantState` | `MatchRoundIntegrationController` coordinates existing Character resets on Prepare; Room integration owns Character release; Bomb mode owns ordered objective outcome calculation during an active Bomb Match |
| Character creation, registration, indexes, reset and release | `MatchCharacterManager` | `RoomMatchIntegrationController` requests Match start/end operations and `RoomPlayerIntegrationController` handles reconnect/Forfeit Character operations; other systems resolve Players through its Character indexes. On replicated OwnerPeerId rebind, it updates the PeerId index before emitting `CharacterChanged` so consumers can refresh against the new registry. |
| Character HP/alive invariant | `CharacterState` | `CharacterHealthService` coordinates health use cases and projects through `CharacterHealth`; `CharacterRuntime` observes depletion to stop movement |
| Character movement command buffering and stale-input timeout | `CharacterRuntime` | `CharacterSimulationAdapter` ticks it; `CharacterMovement` implements `ICharacterMotor` |
| Character's four shared carried-item slots, item instances, stack quantities and selected `InstanceId` | `CharacterInventory` | Accepts item intents and projects carried entries; it does not own Bomb objective state or network permission |
| Authored item identity, display name and stack limit | `InventoryItemDefinition` Resource | Shared item-type definition; it does not own per-Player quantity or slot membership |
| Authored weapon identity and non-stackable rule | `WeaponDefinition` Resource | Extends `InventoryItemDefinition`; behavior configuration lives in specialized definitions |
| Authored hitscan firearm configuration | `FirearmDefinition` Resource | Defines firing mode/damage/range/cadence/spread; no per-instance state |
| Authored melee configuration | `MeleeWeaponDefinition` Resource | Defines damage/reach/hit radius/cooldown; no per-instance state |
| Weapon definition lookup and duplicate-ID validation | `WeaponCatalog` Resource | Resolves authored definitions by ItemId; does not create or own runtime Nodes |
| Firearm runtime cooldown, spread RNG, raycast and hit resolution | Selected `HitscanWeapon` instance | Reads its `FirearmDefinition`; it does not own Inventory membership or selection |
| Melee cooldown, ShapeCast2D sweep and hit resolution | Selected `MeleeWeaponRuntime` instance | Reads its `MeleeWeaponDefinition`; nearest collision blocks anything behind it; Host submits damage through `IDamageable` |
| Player-local pending melee correlation | `CharacterMeleeActions` | Resolves the selected `IMeleeAction`; does not own Inventory membership or network sender validation |
| Bomb carrier/objective state and transitions | `BombObjectiveRuntime` / `BombObjectiveState` | BombModeController supplies trusted actor/map facts; Inventory mirrors carrier membership only |
| Host-accepted Interact held timestamps | `BombInteractionInputBuffer` (lifetime controlled by `BombModeController`) | Stores a per-MatchPlayerId timestamp only; controller removes, expires and clears it on the owning lifecycle |
| Bomb-specific ordered Round result and objective/clock priority | `BombRoundRuntime` / `BombRoundOutcomeEvaluator` | BombModeController passes team-continuation facts and commits the returned RoundResult to RoundController |

| Map collision geometry and Vision profile | Map scene / `VisionMapSettings` / `VisionProfile` | VisionOccluderSource reads existing colliders; it does not own a parallel collision database |
| Local viewport visibility frame and drawing | `LocalVisionAdapter`, `VisionController`, `VisibilityRenderer` | Main supplies the active camera observer |
| Per-recipient Host visibility policy | `HostPlayerVisibilityCoordinator` | Uses Room membership, Character manager and Vision geometry to set replication visibility |

### Composition and integration owners

- **Main** is the application composition root and Node adapter. It resolves scene references, initializes scene-owned subsystems, constructs integration/UI controllers, wires direct event-to-owner connections, retains the stable spectator RPC endpoint and pairs _Ready with _ExitTree. Its direct wires include CharacterChanged → Room presentation/spectator refresh, PlayerCameraActiveChanged → LocalVisionAdapter.SetObserverFromCameraChange, and Character intents → their Movement/Combat/Inventory adapters. It does not own session lifecycle or Match/Bomb/UI workflows.
- **SessionLifecycleCoordinator** owns the ordered reset workflow for 11 session-scoped owners, plus peer-disconnect, connection-loss and user-exit reactions. It isolates each reset failure and preserves the existing reset order. ISessionResettable defines the common parameterless reset contract; IResumeTokenPreservingSessionResettable adds the Room-only resume-token option.
- **MatchRoundIntegrationController** owns the Match-specific workflow around Round phases: begin the Economy Round on Host Combat, notify Bomb Mode of the phase, reset existing Characters on Prepare, then refresh elimination and spectator presentation.
- **MatchRoundResultCoordinator** owns the ordered workflow after RoundController commits a RoundResult: commit Match score, settle Economy exactly once, publish balances, log settlement/score and request Match end. It preserves fail-closed behavior if either commit or settlement fails.
- **MatchEliminationIntegrationController** orders Bomb participant-unavailable notification before Round elimination, because Round elimination may synchronously resolve the Round.
- **MatchKillRewardIntegration** maps authoritative Character-killed facts into the active Match Economy Round; Economy remains the balance/reward owner.
- **BombComposition** initializes the scene-owned Bomb Mode and Bomb Network nodes, wires snapshot/Interact/drop events and owns `BombEconomyIntegration`. `BombEconomyIntegration` translates successful Plant/Defuse events into Economy actions.
- **SessionUiController**, **MatchHudController** and **PauseMenuController** own Session controls, local HUD projection and local Escape-menu behavior respectively. They are C# helpers, not Godot Nodes; Main owns their lifetime.
- **RoomPlayerIntegrationController**, **RoomMatchIntegrationController** and **RoomSpectatorIntegrationController** keep the existing Room boundary and continue to own reconnect/Forfeit, Match start/end and spectator workflows. Their public contracts are unchanged by the Main extraction.
- **RoomLobby** is the Room scene facade and Host workflow coordinator. RoomMembership, RoomConfiguration and RoomLifecycle own canonical Room state/rules. RoomLobbyView owns the UI projection and user-intent subscriptions; RoomLobbyNetwork owns outgoing Room RPC dispatch and serialization. Inbound [Rpc] endpoint methods remain on RoomLobby to preserve the existing scene path and method names.
- **RoomPlayerIntegrationController** owns Player peer-disconnect, resume and reservation-expiry workflows across Room membership, Match identity, Character, Combat/Bomb network state, Host visibility and Round owners.
- **RoomMatchIntegrationController** bridges Room Match start/end/active lifecycle and Room resynchronization to Match, Character, Round, Bomb, Vision and feature-network owners.
- **RoomSpectatorIntegrationController** owns Room-driven spectator target selection, eligibility checks, camera activation and Host visibility target updates. Main retains the stable RPC endpoint wrapper and composes this controller.
- **CharacterController** is the Character scene composition root and actor facade. It wires Player domain/application objects to input, simulation, physics, health, presentation, camera and Inventory child nodes. It does not own Match identity or Character lifetime.
- **BombModeController** is a Host-side adapter/coordinator. It reads Player/Match/Round/map facts, owns snapshot cadence and the lifecycle of `BombInteractionInputBuffer`, drives BombObjectiveRuntime/BombRoundRuntime, and projects snapshots into the world object and Character Inventory. The buffer owns only accepted held timestamps keyed by MatchPlayerId; authorization remains in BombNetwork/BombModeController. Its size alone is not evidence that another coordinator is needed.

RoomLobbyView, RoomLobbyNetwork and the integration controllers are plain C# helpers; they do not need independent Godot scene nodes or a generic event bus. The four Room groups (UI, Network, Logic, Integration) are responsibility boundaries, not a mandatory four-class template.

## 3. Dependency direction

```text
Godot SceneTree / InputMap / Physics / Camera / UI
                 |
                 v
       Godot scene adapters and facades
          |                    |
          v                    v
   Application runtimes   Network RPC adapters
          |                    |
          v                    v
   Domain rules/state <--- validated Host facts
          |
          v
   results / state changes
          |
          v
Godot replication, presentation and other adapters
```

The sketch is conceptual, not a universal runtime call graph. The specific subsystem boundaries below are the contracts that matter.

### Cross-subsystem composition

```text
Main (application composition root)
├── Scene-owned subsystem Nodes
│   ├── NetworkConnection / RoomLobby
│   ├── MatchController / RoundController / MatchCharacterManager
│   ├── Combat / Movement / Inventory / Economy network adapters
│   ├── BombModeController / BombNetwork
│   └── LocalVisionAdapter / HostPlayerVisibilityCoordinator
├── Room integration controllers (existing contracts)
├── Match integration controllers
│   ├── MatchRoundIntegrationController
│   ├── MatchRoundResultCoordinator
│   ├── MatchEliminationIntegrationController
│   └── MatchKillRewardIntegration
├── BombComposition
│   └── BombEconomyIntegration
└── UI controllers
    ├── SessionUiController
    ├── MatchHudController
    └── PauseMenuController
```

### Character composition

```text
MatchCharacterManager (Character lifetime and indexes)
└── CharacterController : CharacterBody2D (scene composition / actor facade)
    ├── ControlBinding
    ├── PlayerInputAdapter
    ├── CharacterSimulationAdapter
    ├── CharacterMovement (ICharacterMotor)
    ├── CharacterPhysicsAdapter
    ├── CharacterHealth (replication adapter)
    ├── Avatar : CharacterAvatar
    ├── PlayerLocalViewAdapter
    └── CharacterInventory
        ├── AimOrigin / CharacterAim
        ├── ItemRuntimes (Pistol + permanent Dagger defaults; other firearm definitions are catalog content, with shared hitscan runtime)
        └── Four shared slots (firearms, stackable entries and optional virtual Bomb)
```

## 4. Important runtime flows

### Room join, reconnect and reservation expiry

1. NetworkConnection owns the ENet transport and reports the peer event. Main forwards peer-disconnected events to RoomPlayerIntegrationController, which clears peer-scoped Combat/Bomb/visibility state and asks RoomLobby to remove/reserve the participant; it then suspends or releases the existing Character.
2. RoomLobby validates join/role requests. A valid Player reconnect must claim the Room-owned ResumeToken and unexpired reservation; Room emits `PlayerResumed(oldPeerId, newPeerId)`.
3. RoomPlayerIntegrationController resolves the existing MatchPlayerId, rebinds MatchController's PeerId index, then asks MatchCharacterManager to rebind the same Character. A new Character/MatchPlayer identity is not created.
4. On reservation expiry, Room removes its reservation and emits the expired PeerId. RoomPlayerIntegrationController marks the MatchPlayer permanently Forfeited, clears dependent Bomb/visibility peer state, releases the Character through MatchCharacterManager, then marks Round elimination. Round only resolves immediately in Combat when its own outcome owner is active.
5. A Forfeit is not a Room disconnect flag and is not reset at Prepare.

### Match start, Round and Match end

1. RoomLobby validates the lineup and emits `MatchStartRequested`.
2. RoomMatchIntegrationController creates an uncommitted MatchRoster candidate, validates map-owned Bomb/Vision settings, and asks MatchCharacterManager to create all Characters.
3. The controller commits the candidate roster only after Character creation succeeds; failure releases the partial Character set and resets Match state.
4. RoundController activates with the committed roster. Prepare/Combat/Result phase and Round-scoped elimination remain Round-owned.
5. In Bomb mode, RoomMatchIntegrationController activates externally owned Combat resolution. BombModeController advances BombRoundRuntime and commits its ordered RoundResult into RoundController. MatchRuntime then scores the result.
6. Match completion is requested through RoomLobby. RoomMatchIntegrationController asks MatchCharacterManager to release all Characters, ends Match state and completes Room lifecycle. Session teardown resets each owner and closes NetworkConnection separately.

### Player input, movement, Inventory and combat

- Movement: PlayerInputAdapter → CharacterController event → MatchCharacterManager event forwarding → Main's direct method-group wiring → CharacterMovementNetwork. The adapter owns the connected-session guard and Host validates sender/Character before sending a normalized command to CharacterRuntime; SimulationAdapter ticks the runtime and CharacterMovement applies the motor output. MultiplayerSynchronizer replicates authoritative transforms.
- Inventory selection: local input produces a selected `InstanceId` intent. Main wires the event directly to CharacterInventoryNetwork; the adapter owns connected-session/Match admission, and Host validates match epoch, authenticated sender, alive/connected Player and current Inventory membership. `SelectedItemInstanceId` is replicated through the existing Player MultiplayerSynchronizer.
- Combat: Main wires local shot/melee intents directly to CombatNetwork's named local-request methods. CombatNetwork owns the connected-session/Match admission guard, request sequence/rate validation and RPC routing. Client sends shot ID and aim rotation, not a claimed weapon identity; Host resolves its currently selected Inventory firearm. `FirearmDefinition` supplies authored firing values; the selected `HitscanWeapon` instance owns runtime cooldown, spread RNG, raycast and hit resolution. Results/effects are replicated or presented.
- Melee (stacked weapon-content candidate): Client sends attack ID and aim rotation only. CombatNetwork authenticates the peer; CharacterController returns selected melee InstanceId, Host origin and result together; `CharacterMeleeActions` resolves the selected `IMeleeAction`; `MeleeWeaponRuntime` sweeps `ShapeCast2D`, stops at the nearest collider and submits damage through `IDamageable`. Test-only E2E verifies hit attribution, wall blocking and out-of-range rejection; production Dagger uses a separately authored provisional profile.
- CharacterState does not know PeerId, Room, Match, InputMap or Godot. Do not push those concerns inward to make an interaction shortcut.

### Bomb pickup, drop, plant and defuse

1. BombWorldObject reports a generic physics-body pickup candidate; it does not resolve Player identity or role.
2. BombModeController resolves the body to the registered Match Player and creates trusted BombActorSnapshot facts.
3. BombObjectiveRuntime validates role/life/connection and owns the canonical carrier/objective transition.
4. Bomb snapshot transport goes through BombNetwork; BombModeController projects the authoritative carrier into CharacterInventory as a virtual Bomb entry. Inventory cannot grant carrier ownership.
5. Drop requires the Bomb Inventory entry selected, but E plant/defuse progress is independent of selected item. BombRoundRuntime owns the ordering between viability, interaction completion, round clock and fuse; Match scoring stays outside Bomb mode.

### Vision and visibility

- The map owns existing collision geometry and selects a VisionProfile through VisionMapSettings.
- LocalVisionAdapter owns one local viewport pipeline and follows the active camera observer selected by Main.
- HostPlayerVisibilityCoordinator evaluates each connected recipient independently, using Room participant state, the registered Character set, the recipient's allowed observer/target and shared Vision geometry.
- Local pixel hiding is not by itself proof that every other replicated data channel or RPC is secure. Review new replicated properties and future data channels separately.

## 5. Authority and lifecycle invariants

- NetworkConnection owns transport; it does not decide Room membership or gameplay life.
- Room owns admission, ResumeToken and reservation deadline. Match owns stable MatchPlayerId, PeerId rebinding and permanent Forfeit. Round owns per-Round elimination. Do not substitute PeerId for MatchPlayerId in persistent Match/Round state.
- MatchCharacterManager is the sole owner allowed to instantiate, register, reset, release or queue-free gameplay Characters. CharacterController owns the actor facade and child composition, not the Character lifetime.
- CharacterState owns HP/alive rules. Connection status and life status remain independent.
- BombObjectiveRuntime is the only owner of objective carrier/phase/progress. CharacterInventory reflects carried membership; it cannot independently acquire/drop the objective.
- Host validates every gameplay-changing remote intent before it reaches authoritative state. Clients send intent, not claimed damage, weapon identity, Bomb carrier identity or Round results.
- In Bomb mode, BombRoundRuntime owns ordered outcome resolution; RoundController owns phase and accepts one sequential RoundResult. Do not run both independent Combat timeout/elimination resolvers at once.
- Every subscription, timer, ENet peer, Character and per-peer registry entry must have one clear lifecycle owner and an idempotent cleanup path.

## 6. Refactor hotspots and next seam

These are complexity indicators, not automatic extraction requests:

| Area | Current concentration | Safe next question |
|---|---|---|
| RoomLobby | Host request/validation workflows, pending reconnect handoff and snapshot coordination remain in the facade; UI and outgoing Network work are separated | Is any remaining workflow a distinct lifecycle/change reason, or is the facade now an acceptable Room coordinator? |
| Main | Scene composition, subsystem initialization, direct event-to-owner wiring, stable RPC endpoint and _ExitTree pairing | Does Main only compose/lifetime systems and adapt Node callbacks? |
| SessionLifecycleCoordinator | Ordered reset of the 11 session owners; peer disconnect, connection loss and user-requested exit | Are reset order, failure isolation and Room resume-token preservation explicit and tested? |
| Room integration | Three explicit controllers bridge Player reconnect/Forfeit, Match lifecycle and Spectator camera/visibility | Keep their contracts narrow; do not merge them into a generic GameSession/EventBus or split them further without new evidence |
| BombModeController | Host adapter, map/actor fact collection, objective/runtime tick and snapshot projection; `BombInteractionInputBuffer` owns held timestamps | Keep remaining integration cohesive; do not add another coordinator or split the adapter by line count. |
| HostPlayerVisibilityCoordinator | Per-recipient visibility calculation and replication presentation | Profile only after realistic 2v2/four-player evidence; do not optimize from line count. |

The current Room refactor preserves:
- RoomLobby's public methods/events and scene-facing contract.
- Host sender/role/phase validation and RPC names/semantics.
- RoomMembership, RoomConfiguration, RoomLifecycle, ResumeToken and reconnect behavior.
- Existing UI behavior; it does not bundle the #60 redesign.

Main remains the composition root and Node adapter. Match phase/result/elimination/reward workflows have explicit owners; BombComposition owns Bomb wiring; SessionLifecycleCoordinator owns ordered reset and session-exit workflows. The three Room integration APIs remain unchanged. Direct Character intent subscriptions stay one-hop to Movement, Combat, Inventory and LocalVision adapters. Do not add a generic session facade, registry, dependency bag or extra controller for a one-line forwarding call.

## 7. Known verification boundaries

Automated evidence currently covers Character Domain/Runtime, Room helper state, Match/Round logic, reconnect/Character lifecycle, Inventory selection replication, Bomb domain/scene/order boundaries, Vision geometry and a separate-process Host/Client Match journey.

Not established by those checks alone:
- Physical separate-machine/Radmin behavior, packet-loss/reordering and full configured room capacity.
- Dedicated two-process Bomb pickup/drop/plant/defuse input journey.
- Every manual eliminated-Player spectator camera/reassignment case.
- Four-player/2v2 visual and gameplay acceptance.
- Full-player-count Vision performance.

Keep these acceptance gaps open in their relevant Issues. CI/build is not manual gameplay acceptance.


## Match economy integration — Issue #86

- `MatchController` creates `MatchEconomyRuntime` only when a candidate MatchRoster is successfully committed. Each MatchPlayerId receives an independent $800 wallet. The runtime is not attached to CharacterController or Character and is cleared by EndMatch/ResetSession.
- `MatchEconomyRuntime` owns balances, pending personal rewards, Team loss streaks and settled Round identities. It does not own Match score, Round phase, Combat, Bomb, Inventory or UI.
- `RoundController.GetPayoutEligibleMatchPlayerIds()` supplies the active Round's non-Forfeited participant identities. Economy does not blindly pay the full MatchRoster. A valid disconnected reservation remains a participant; terminal Forfeit removes payout eligibility.
- `CombatNetwork` resolves the authenticated shooter to MatchPlayerId on the Host and passes that identity into the selected authoritative item. `HitscanWeapon` supplies its actual `FirearmDefinition.ItemId` in `DamageInfo`. `CharacterController` forwards lethal damage context before elimination; `MatchCharacterManager` maps the victim back to MatchPlayerId and `MatchKillRewardIntegration` records the reward against the active Round.
- `BombObjectiveRuntime` captures the successful Plant/Defuse actor before clearing carrier/interactor state. `BombModeController` forwards that action identity; `BombEconomyIntegration` maps it to the approved reward against the active Round. `BombComposition` owns the Snapshot, Interact, Drop and Bomb Economy event wiring.
- Main begins the Economy Round and coordinates Bomb phase/Character Prepare through `MatchRoundIntegrationController`. After `RoundController` commits a RoundResult, `MatchRoundResultCoordinator` calls `MatchController.RecordRoundResult(result)` first. Only an accepted result is passed with the RoundController participant list to Economy settlement. Duplicate result/action events and events after the active Round are rejected.
- `MatchEconomyNetwork` is a separate scene-level network adapter. It uses reliable Authority RPCs and `RpcId` to send each balance only to the owning current PeerId. Wallets are never placed in RoomSnapshot, Player MultiplayerSynchronizer state or a broadcast economy snapshot. A Match epoch rejects stale balance updates; reconnect republishes the same MatchPlayer wallet after PeerId rebinding.
