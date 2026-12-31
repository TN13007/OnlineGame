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
| Score, played-round count, role assignment and physical side rotation | `MatchRuntime` | Main reads results and asks Room to end the Match when the target score is reached |
| Match-scoped wallets, personal reward accumulation, Team loss streaks and settlement records | `MatchEconomyRuntime`, owned by `MatchController` | Main supplies Host-confirmed action facts and settles only after MatchController accepts a RoundResult |
| Owner-only wallet projection and local balance cache | `MatchEconomyNetwork` | Host sends the current balance only to the owning Player's current PeerId; no shared Room/Player snapshot carries wallet data |
| Round phase, shared Combat clock, MatchPlayerId-keyed elimination and sequential result commitment | `RoundController` / `RoundParticipantState` | Main requests Character reset/release; Round owns and advances the active Mode runtime and consumes its completed result event |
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
| Bomb state, carrier and plant/defuse/fuse clocks | `BombEntity` / private mutable state exposed through `IBombEntityState` | BombMode submits accepted actor/world facts; Entity emits committed transitions to its owning BombMode |
| Bomb-specific eligibility and world/Inventory projection | `BombMode` (implements `IRoundMode`) | Reads Host Match/Character/map/input facts; submits small commands to BombEntity; mirrors carrier state into Inventory and presentation |
| Bomb Round outcome policy and Bomb Combat clock | `BombMode` / `BombRoundOutcomeEvaluator` | BombMode resolves terminal objective/team/time facts and emits one shared RoundResult through IRoundMode |
| Host-accepted Interact held timestamps | `BombInteractionInputBuffer` (lifetime controlled by `BombMode`) | Stores per-MatchPlayerId timestamps only; BombMode validates requests and clears/expires the buffer on its lifecycle |

| Map collision geometry and Vision profile | Map scene / `VisionMapSettings` / `VisionProfile` | VisionOccluderSource reads existing colliders; it does not own a parallel collision database |
| Local viewport visibility frame and drawing | `LocalVisionAdapter`, `VisionController`, `VisibilityRenderer` | Main supplies the active camera observer |
| Per-recipient Host visibility policy | `HostPlayerVisibilityCoordinator` | Uses Room membership, Character manager and Vision geometry to set replication visibility |

### Composition and integration owners

- **Main** is the application composition root. It resolves scene references, creates and disposes the Room integration controllers, routes unrelated Player intents and owns session/HUD workflows that still belong at the application level. It no longer implements Room-to-Match start/end, Player reconnect/Forfeit or spectator-target selection details.
- **RoomLobby** is the Room scene facade and Host workflow coordinator. RoomMembership, RoomConfiguration and RoomLifecycle own canonical Room state/rules. RoomLobbyView owns the UI projection and user-intent subscriptions; RoomLobbyNetwork owns outgoing Room RPC dispatch and serialization. Inbound [Rpc] endpoint methods remain on RoomLobby to preserve the existing scene path and method names.
- **RoomPlayerIntegrationController** owns Player peer-disconnect, resume and reservation-expiry workflows across Room membership, Match identity, Character, Combat, the selected Mode via `IRoomModeIntegration`, Host visibility and Round owners.
- **RoomMatchIntegrationController** bridges Room Match start/end/active lifecycle and Room resynchronization to Match, Character, Round, Vision and the selected Mode through `IRoomModeIntegration`.
- **RoomSpectatorIntegrationController** owns Room-driven spectator target selection, eligibility checks, camera activation and Host visibility target updates. Main retains the stable RPC endpoint wrapper and composes this controller.
- **CharacterController** is the Character scene composition root and actor facade. It wires Player domain/application objects to input, simulation, physics, health, presentation, camera and Inventory child nodes. It does not own Match identity or Character lifetime.
- **RoundController** owns Round phase, participant state and the generic `IRoundMode` lifecycle/result boundary. It has no concrete Mode dependency. The selected Mode owns its rules, Entities, clocks and terminal outcome; it emits `RoundResultReady(RoundResult)` for Round to validate/commit. BombMode is the current implementation. Room controllers use `IRoomModeIntegration`; Main composes `BombRoomIntegrationAdapter` with BombMode and BombNetwork.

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
Main (composition root)
├── NetworkConnection
├── RoomLobby : CanvasLayer
│   ├── RoomLobbyView
│   ├── RoomLobbyNetwork
│   ├── RoomMembership
│   ├── RoomConfiguration
│   └── RoomLifecycle
├── RoomPlayerIntegrationController ── IRoomModeIntegration ─┐
├── RoomMatchIntegrationController ── IRoomModeIntegration ──┤
│                                                           ▼
│                                              BombRoomIntegrationAdapter
├── RoomSpectatorIntegrationController
├── MatchController
│   ├── MatchRuntime + MatchRoster
│   └── MatchEconomyRuntime
├── RoundController
│   ├── GameState + RoundParticipantState + RoundTimer + ArenaState
│   └── BombMode
│       └── BombEntity (active Combat Round)
├── MatchCharacterManager
├── CombatNetwork
├── CharacterMovementNetwork
├── CharacterInventoryNetwork
├── MatchEconomyNetwork
├── BombNetwork
└── LocalVisionAdapter + HostPlayerVisibilityCoordinator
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

1. NetworkConnection owns the ENet transport and reports the peer event. Main forwards peer-disconnected events to RoomPlayerIntegrationController, which clears Combat/visibility caches, sends participant-unavailable and peer-cleanup facts through `IRoomModeIntegration`, then asks RoomLobby to remove/reserve the participant; it suspends or releases the existing Character.
2. RoomLobby validates join/role requests. A valid Player reconnect must claim the Room-owned ResumeToken and unexpired reservation; Room emits `PlayerResumed(oldPeerId, newPeerId)`.
3. RoomPlayerIntegrationController resolves the existing MatchPlayerId, rebinds MatchController's PeerId index, then asks MatchCharacterManager to rebind the same Character. A new Character/MatchPlayer identity is not created.
4. On reservation expiry, Room removes its reservation and emits the expired PeerId. RoomPlayerIntegrationController marks the MatchPlayer permanently Forfeited, clears dependent Bomb/visibility peer state, releases the Character through MatchCharacterManager, then marks Round elimination. Round only resolves immediately in Combat when its own outcome owner is active.
5. A Forfeit is not a Room disconnect flag and is not reset at Prepare.

### Match start, Round and Match end

1. RoomLobby validates the lineup and emits `MatchStartRequested`.
2. RoomMatchIntegrationController creates the MatchRoster candidate and asks `IRoomModeIntegration.TryPrepareMatch` to validate the selected Mode's setup and return shared Match rules before Match preparation. It validates Vision settings and asks MatchCharacterManager to create all Characters.
3. The controller commits the candidate roster only after Character creation succeeds; failure releases the partial Character set and resets Match state.
4. RoundController activates with the committed roster. Prepare/Combat/Result phase and Round-scoped elimination remain Round-owned.
5. The Room integration commits the prepared Mode configuration before Match activation. RoundController begins/ticks/ends the selected `IRoundMode`. BombMode owns BombEntity, Bomb-specific outcome policy and its Combat time limit; it emits one RoundResult. Round validates/commits it, then MatchRuntime scores it.
6. Match completion is requested through RoomLobby. RoomMatchIntegrationController asks MatchCharacterManager to release all Characters, ends Match state and completes Room lifecycle. Session teardown resets each owner and closes NetworkConnection separately.

### Player input, movement, Inventory and combat

- Movement: PlayerInputAdapter → CharacterController event → MatchCharacterManager event forwarding → Main → CharacterMovementNetwork. Host validates sender/Character and sends a normalized command to CharacterRuntime; SimulationAdapter ticks the runtime and CharacterMovement applies the motor output. MultiplayerSynchronizer replicates authoritative transforms.
- Inventory selection: local input produces a selected `InstanceId` intent. Main routes it to CharacterInventoryNetwork. Host validates match epoch, authenticated sender, alive/connected Player and current Inventory membership. `SelectedItemInstanceId` is replicated through the existing Player MultiplayerSynchronizer.
- Combat: client sends shot ID and aim rotation, not a claimed weapon identity. CombatNetwork validates sender/request sequence/rate and asks the Host Player to resolve its currently selected Inventory firearm. `FirearmDefinition` supplies authored firing values; the selected `HitscanWeapon` instance owns runtime cooldown, spread RNG, raycast and hit resolution. Results/effects are replicated or presented.
- Melee (stacked weapon-content candidate): Client sends attack ID and aim rotation only. CombatNetwork authenticates the peer; CharacterController returns selected melee InstanceId, Host origin and result together; `CharacterMeleeActions` resolves the selected `IMeleeAction`; `MeleeWeaponRuntime` sweeps `ShapeCast2D`, stops at the nearest collider and submits damage through `IDamageable`. Test-only E2E verifies hit attribution, wall blocking and out-of-range rejection; production Dagger uses a separately authored provisional profile.
- CharacterState does not know PeerId, Room, Match, InputMap or Godot. Do not push those concerns inward to make an interaction shortcut.

### Bomb pickup, drop, plant and defuse

1. BombWorldObject reports a raw physics-body pickup candidate; it does not resolve Player identity or role.
2. BombMode resolves the candidate to the registered Match Character and validates role, life/connection, forfeiture and Inventory capacity.
3. BombMode sends a small pickup command to BombEntity. The Entity changes state and emits `BombPickedUp`; BombMode consumes it and updates its projection.
4. During Combat, RoundController advances the selected Mode through `IRoundMode.Tick`. BombMode checks plant/defuse eligibility from Host Character and map facts; BombEntity owns interaction/fuse clocks and emits completed/cancelled transitions to BombMode.
5. BombMode owns Bomb outcome ordering and Combat time limit. It emits a shared RoundResult; RoundController validates and commits that result once.
6. BombMode projects Entity state to BombWorldObject and CharacterInventory. Inventory mirrors carrier membership only and cannot grant Bomb ownership. BombNetwork routes Bomb-specific intent/snapshots directly through BombMode.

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
- BombEntity is the only owner of objective carrier/phase/progress and its plant/defuse/fuse clocks. RoundController owns the Mode lifecycle and Round outcome; CharacterInventory reflects carried membership and cannot independently acquire/drop the objective.
- Host validates every gameplay-changing remote intent before it reaches authoritative state. Clients send intent, not claimed damage, weapon identity, Bomb carrier identity or Round results.
- RoundController never owns a Mode-specific Combat clock or outcome evaluator. Each concrete Mode owns its Round-specific clock/terminal policy and reports one shared RoundResult through IRoundMode. For Bomb, BombMode owns its Combat time limit and BombRoundOutcomeEvaluator.
- Every subscription, timer, ENet peer, Character and per-peer registry entry must have one clear lifecycle owner and an idempotent cleanup path.

## 6. Refactor hotspots and next seam

These are complexity indicators, not automatic extraction requests:

| Area | Current concentration | Safe next question |
|---|---|---|
| RoomLobby | Host request/validation workflows, pending reconnect handoff and snapshot coordination remain in the facade; UI and outgoing Network work are separated | Is any remaining workflow a distinct lifecycle/change reason, or is the facade now an acceptable Room coordinator? |
| Main | Composition, unrelated Player routing, session lifecycle, HUD/menu and Vision wiring remain | Which remaining workflow has an independently verifiable owner, rather than just a long handler? |
| Room integration | Three explicit controllers bridge Player reconnect/Forfeit, Match lifecycle and Spectator camera/visibility | Keep their contracts narrow; do not merge them into a generic GameSession/EventBus or split them further without new evidence |
| IRoundMode / concrete Mode / Entity | RoundController knows only IRoundMode; a concrete Mode owns its rules/entities/clocks and emits RoundResultReady; its Entities emit completed facts to their owning Mode | Preserve Round→IRoundMode and Entity→Mode boundaries; do not add sibling coordinators or route feature-specific commands through Round. |
| HostPlayerVisibilityCoordinator | Per-recipient visibility calculation and replication presentation | Profile only after realistic 2v2/four-player evidence; do not optimize from line count. |

The current Room refactor preserves:
- RoomLobby's public methods/events and scene-facing contract.
- Host sender/role/phase validation and RPC names/semantics.
- RoomMembership, RoomConfiguration, RoomLifecycle, ResumeToken and reconnect behavior.
- Existing UI behavior; it does not bundle the #60 redesign.

Main remains the composition root. Do not split every Main event handler into a new orchestrator. The Interact heartbeat state seam is now extracted; keep remaining Bomb adapter responsibilities cohesive unless a separate lifecycle or acceptance need is evidenced.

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
- `CombatNetwork` resolves the authenticated shooter to MatchPlayerId on the Host and passes that identity into the selected authoritative item. `HitscanWeapon` supplies its actual `FirearmDefinition.ItemId` in `DamageInfo`. `CharacterController` forwards lethal damage context before elimination; `MatchCharacterManager` maps the victim back to MatchPlayerId and Main records the reward against the active Round.
- `BombEntity` emits the successful Plant/Defuse event with its actor MatchPlayerId before clearing transient carrier/interactor state. BombMode forwards that trusted action fact to Main for the approved Economy reward.
- Main calls `MatchController.RecordRoundResult(result)` first. Only an accepted result is passed with the RoundController participant list to Economy settlement. Duplicate result/action events and events after the active Round are rejected.
- `MatchEconomyNetwork` is a separate scene-level network adapter. It uses reliable Authority RPCs and `RpcId` to send each balance only to the owning current PeerId. Wallets are never placed in RoomSnapshot, Player MultiplayerSynchronizer state or a broadcast economy snapshot. A Match epoch rejects stale balance updates; reconnect republishes the same MatchPlayer wallet after PeerId rebinding.
