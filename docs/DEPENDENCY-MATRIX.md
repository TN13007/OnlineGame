# Dependency and Foundation Matrix

**Reviewed:** 2026-12-31  
**As-built baseline before the Player/Character rename:** main at d4312128e8a52b0effa3ed1eba1b8fdee6681e1b.  
**Purpose:** identify the foundations that make other capabilities possible, the contracts they provide, and the systems that own their state and lifecycle. This is an evidence-based map of the integrated implementation, not a proposal to migrate the architecture.

Related references: [Architecture Map](ARCHITECTURE-MAP.md), [System Lifecycle](SYSTEM-LIFECYCLE.md), [Character Architecture](CHARACTER-ARCHITECTURE.md), [Networking](NETWORKING.md), [Godot Testing](GODOT-TESTING.md).

## 1. How to read the matrix

OnlineGame does not have one universal foundation. It has several foundations that are partly independent and meet at explicit contracts:

- **Player foundation:** actor state and use cases can exist without a Room, Match or network connection.
- **Session foundation:** transport and Room membership make multiplayer participation possible, but do not own Player gameplay state.
- **Match identity and Character foundation:** converts accepted Room participants into stable Match identities and managed Player scene instances.
- **Round foundation:** owns the repeated Prepare/Combat/Result lifecycle and per-Round eligibility.
- **Item and damage foundations:** provide reusable contracts for firearms, melee, equipment and consumables; they are not themselves Shop or Bomb systems.
- **Feature foundations:** Economy, Bomb and Vision are specialized owners. Their dependents need them only when the feature uses that capability.

Dependency labels used below:

| Label | Meaning |
|---|---|
| **Direct** | The source code stores or receives the dependency through a field, constructor, initializer or direct method call. |
| **Workflow** | A state transition or event is coordinated across owners; the caller does not become the owner of the callee's state. |
| **Data/contract** | A consumer reads a Resource, immutable value, ID or typed result without owning it. |
| **Projection** | A system displays or replicates another owner's state; it is not an alternative source of truth. |
| **Independent** | The subsystem's core rules can run without the other subsystem. An integration adapter may still connect them in the full game. |

The word *foundation* describes a reusable prerequisite, not a reason to make every feature depend on it. For example, Combat can produce damage without Economy; Economy consumes trusted combat outcomes to award money.

## 2. Foundation and ownership matrix

| Foundation / owner | State or responsibility it owns | Requires / depends on | Provides to other systems | Lifecycle and authority |
|---|---|---|---|---|
| **Player Domain — CharacterState / ArmorService** | HP, alive/dead invariant and restore rules; four directional Armor durability pools and mitigation | Player configuration and typed values only | Deterministic health/death and Armor mitigation rules | Composed by CharacterController through CharacterHealthService and CharacterDamageService; no Room, Match, PeerId, RPC or SceneTree dependency |
| **Player Application — CharacterHealthService / CharacterDamageService / CharacterRuntime / action coordinators** | Health use cases, directional Armor-before-HP coordination, movement command buffer, stale-input timeout/simulation tick, plus selected firearm/melee action prediction correlation | CharacterState, ArmorService, ICharacterMotor, CharacterInventory | Synchronous damage result and Player-local action use cases to Player adapters | Composed by CharacterController; authoritative mutation remains Host-only |
| **Player scene — CharacterController and child adapters** | Godot actor composition, input/view/physics/health/presentation projection, Inventory component integration | Player Domain/Application, Godot CharacterBody2D and child-node contracts | Actor facade and typed Player events to Character/gameplay systems | CharacterController owns its child composition, but not Match identity or Character node lifetime |
| **Session transport — NetworkConnection** | ENet peer, connection state, connection timeout and reconnect timers | Godot Multiplayer API and transport configuration | Connection / peer lifecycle events to the application | Owns the local transport and disposes it on disconnect/ExitTree; does not own Room membership or Match cleanup |
| **Room — RoomLobby, RoomLobbyView, RoomLobbyNetwork and Room helpers** | RoomLobby coordinates requests; RoomMembership/Configuration/Lifecycle own canonical Room facts; View owns the UI projection; Network owns outgoing RPC dispatch and serialization | Existing RoomLobby scene/RPC endpoints, Godot Multiplayer API, Room snapshot/configuration contracts | Validated Room snapshots and Match start/end, resume and reservation-expiry events | RoomLobby remains the scene facade and Host validation boundary; integration controllers bridge Room events to other owners. No Room component owns Player state or MatchPlayer identity |
| **Match identity and rules — MatchController, MatchRoster, MatchRuntime** | Stable MatchPlayerId, frozen Match Team/Slot, current PeerId binding, Forfeit, score, played rounds, role and side rotation | Candidate seeds from accepted Room participants; MatchRuleset; sequential RoundResult | Stable Match identity and Match scoring/role facts | MatchController owns roster/runtime lifecycle; PeerId is a replaceable routing key, not the stable identity |
| **Character lifecycle — MatchCharacterManager** | Player scene creation/registration, per-process Character registry, MatchPlayerId/PeerId indexes, reset, rebind, release | Player PackedScene, MultiplayerSpawner/container, candidate MatchRoster and spawn positions | Player resolution to network, mode, combat and spectator adapters | Sole owner of gameplay Character node lifetime; it does not own Player HP/movement rules or Match roster policy |
| **Application composition — Main** | Scene-node discovery, initialization order, controller construction/Attach/Dispose, direct event-to-owner wiring, stable spectator RPC endpoint and _ExitTree pairing | Scene-owned subsystem Nodes and scene-authored map/UI references | Explicit composition and lifetime of subsystem integrations; no gameplay state | Main is a Godot Node composition root and Node adapter. It does not own Round/Match/Economy/Bomb/UI/session workflows. |
| **Session lifecycle — SessionLifecycleCoordinator** | Ordered reset of 11 session owners; peer-disconnect, connection-loss and user-requested exit coordination; per-owner failure isolation | Ordered ISessionResettable array, NetworkConnection lifecycle events, RoomPlayerIntegrationController and Session/Pause UI | Reset workflow; Room-only resume-token preservation via IResumeTokenPreservingSessionResettable | C# IDisposable coordinator with idempotent Attach/Dispose. It copies the supplied array and preserves its order. |
| **Match integration — MatchRoundIntegrationController / MatchRoundResultCoordinator / MatchEliminationIntegrationController / MatchKillRewardIntegration** | Cross-owner workflow order for phase-driven Economy/Character reset, accepted RoundResult settlement, elimination and kill rewards | RoundController, MatchController, MatchCharacterManager, RoomLobby, relevant feature adapters | Ordered calls into the canonical Round, Match, Character and Economy owners | C# IDisposable controllers with idempotent Attach()/Dispose(); they own integration workflow, not canonical subsystem data. |
| **Round — GameState, RoundController, RoundParticipantState** | Round phase/time, per-Round elimination, result commitment and payout eligibility | GameState; committed MatchRoster; map barriers and Round timing rules | Prepare/Combat/Result transitions, sequential RoundResult and eligible MatchPlayer IDs | RoundController owns Round lifecycle; Bomb mode may own ordered Bomb outcome calculation but commits through RoundController |
| **Item definitions — InventoryItemDefinition, WeaponDefinition, FirearmDefinition, MeleeWeaponDefinition, WeaponCatalog** | Authored item/weapon identity, specialized firearm/melee configuration and catalog lookup | Godot Resource authoring and validation | Data consumed by Inventory, Shop (planned), weapon runtimes and utility runtimes | Shared authored Resources; no per-Player quantity, ownership, cooldown or runtime state |
| **Player Inventory — CharacterInventory** | Four shared slots, item instances, quantities and selected InstanceId | Item definitions and Player scene composition | Carried-item membership, selection and HUD projection | Per-Player owner; does not own Bomb carrier state, weapon firing state, prices or network authorization |
| **Damage contract — DamageInfo, IDamageable, Player damage path** | Typed damage amount/source/context; CharacterDamageService coordinates ArmorService and CharacterHealthService | A damage source and an IDamageable target | Shared damage input for firearms and future damage-producing features | Player Domain owns HP mutation; each Host-authoritative damage source decides whether and when to submit damage |
| **Firearm runtime — HitscanWeapon** | Per-instance cooldown, spread RNG, raycast/hit resolution and weapon presentation requests | FirearmDefinition, owner Player/Aim, Inventory selection and damage contract | Authoritative shot result and damage attribution | Runtime instance is associated with its Player; Host resolves actual hit/damage |
| **Melee runtime — MeleeWeaponRuntime** (integrated in PR #111) | Per-instance cooldown, ShapeCast2D sweep, nearest-collider blocking, melee result and damage submission | MeleeWeaponDefinition, owner Player, selected `IMeleeAction` and damage contract | Host-authoritative melee result and damage attribution | Runtime instance is associated with its Player; Host resolves hit/damage; shared definition is not mutated |
| **Feature RPC boundaries — Combat, Movement, Inventory, Bomb and Economy adapters** | Request validation, sender/epoch checks, transport and selected state projections for one feature | Godot Multiplayer API plus the specific feature owner/resolver it was initialized with | Authenticated intent to the owning runtime and replicated result/snapshot | Each adapter owns only its RPC boundary/cache. They are not one generic gameplay authority or global message bus |
| **Economy — MatchEconomyRuntime** | MatchPlayer wallets, personal rewards, Team loss streaks and exactly-once Round settlements | MatchRoster identity; active Round index; accepted RoundResult and payout-eligible MatchPlayer IDs; trusted action attribution | Authoritative balances and settlement breakdown | Created/cleared with MatchController Match lifecycle; mutation is Host-only |
| **Bomb objective and mode — BombObjectiveRuntime, BombRoundRuntime, BombModeController, BombInteractionInputBuffer** | Objective phase/carrier/position/progress/fuse, ordered outcome and Host-accepted Interact held timestamps | Bomb rules; trusted Player/Match/Round facts; map Bomb Sites/spawn/world object | Objective events/snapshots, a committed RoundResult and a testable held-input state boundary | BombObjectiveRuntime owns objective state; BombInteractionInputBuffer owns timestamps only; BombModeController owns buffer lifetime/eligibility checks; BombNetwork owns RPC validation/snapshots |
| **Bomb composition — BombComposition / BombEconomyIntegration** | Bomb Mode/Network initialization and feature-specific Snapshot, Interact, Drop and Bomb reward wiring | Scene-owned BombModeController/BombNetwork; Character, Match, Round, Room, NetworkConnection | One composition boundary for Bomb feature connections | C# composition helper; does not create or own the Godot Nodes or objective state. |
| **Map and Vision — map scene, VisionMapSettings, VisionProfile and visibility systems** | Map collision geometry/settings; Vision configuration; local viewport and per-recipient visibility policy | Map-owned colliders/profile; active observer; Host Room/Character facts for multiplayer visibility | Local FOV rendering and Host replication visibility decisions | Map owns geometry; Vision profiles are authored data; local and Host visibility pipelines have separate runtime responsibilities |
| **Presentation — SessionUiController, Room UI, MatchHudController and PauseMenuController** | Local Session control state, Room UI projection, local HP/wallet/Inventory HUD and Escape-menu presentation/input suspension | Read-only or event-driven projections from connection, Room, Player, Inventory, Economy and spectator state | User feedback and local intents | C# UI controllers are composed by Main; they do not own gameplay, price, wallet, Inventory or visibility state. |

### Evidence in source

The ownership claims above are reflected in these implementation files:

- Character: [CharacterState](../scripts/character/domain/CharacterState.cs), [CharacterRuntime](../scripts/character/application/CharacterRuntime.cs), [CharacterController](../scripts/character/CharacterController.cs), [CharacterInventory](../scripts/character/CharacterInventory.cs).
- Session and Room: [NetworkConnection](../scripts/network/NetworkConnection.cs), [RoomLobby](../scripts/lobby/RoomLobby.cs).
- Match and Round: [MatchController](../scripts/match/MatchController.cs), [MatchRoster](../scripts/match/MatchRoster.cs), [MatchRuntime](../scripts/match/application/MatchRuntime.cs), [MatchCharacterManager](../scripts/match/MatchCharacterManager.cs), [RoundController](../scripts/round/RoundController.cs), [GameState](../scripts/round/GameState.cs), [MatchRoundIntegrationController](../scripts/match/integration/MatchRoundIntegrationController.cs), [MatchRoundResultCoordinator](../scripts/match/integration/MatchRoundResultCoordinator.cs), [MatchEliminationIntegrationController](../scripts/match/integration/MatchEliminationIntegrationController.cs), [MatchKillRewardIntegration](../scripts/match/integration/MatchKillRewardIntegration.cs).
- Items and combat: [InventoryItemDefinition](../scripts/items/InventoryItemDefinition.cs), [WeaponDefinition](../scripts/combat/WeaponDefinition.cs), [FirearmDefinition](../scripts/combat/FirearmDefinition.cs), [HitscanWeapon](../scripts/combat/HitscanWeapon.cs), [DamageInfo](../scripts/combat/DamageInfo.cs), [IDamageable](../scripts/combat/IDamageable.cs), [CombatNetwork](../scripts/combat/CombatNetwork.cs).
- Other feature boundaries: [CharacterMovementNetwork](../scripts/network/CharacterMovementNetwork.cs), [CharacterInventoryNetwork](../scripts/network/CharacterInventoryNetwork.cs), [MatchEconomyRuntime](../scripts/match/MatchEconomyRuntime.cs), [MatchEconomyNetwork](../scripts/network/MatchEconomyNetwork.cs), [BombObjectiveRuntime](../scripts/modes/bomb/application/BombObjectiveRuntime.cs), [BombModeController](../scripts/modes/bomb/adapters/BombModeController.cs), [BombInteractionInputBuffer](../scripts/modes/bomb/application/BombInteractionInputBuffer.cs), [BombNetwork](../scripts/modes/bomb/adapters/BombNetwork.cs), [BombComposition](../scripts/modes/bomb/integration/BombComposition.cs), [BombEconomyIntegration](../scripts/modes/bomb/integration/BombEconomyIntegration.cs), [SessionUiController](../scripts/ui/SessionUiController.cs), [MatchHudController](../scripts/ui/MatchHudController.cs), [PauseMenuController](../scripts/ui/PauseMenuController.cs), [HostPlayerVisibilityCoordinator](../scripts/HostPlayerVisibilityCoordinator.cs).

## 3. Dependency graph: current integrated implementation

The following flows separate independent foundations from the workflows that join them. They are logical dependencies, not SceneTree nesting.

| Flow | Current dependency path | Boundary |
|---|---|---|
| Player core | CharacterState → CharacterHealthService; ArmorService + CharacterHealthService → CharacterDamageService; CharacterRuntime + ICharacterMotor → CharacterController and its adapters | Player Domain/Application is independent of Room, Match and ENet. The Player scene composes it with Godot input, physics, view and Inventory. |
| Transport and Room | Godot Multiplayer API → NetworkConnection (ENet transport); RoomLobbyNetwork uses the existing RoomLobby Node for RPC dispatch and sender/session identity. | RoomLobby does not own or wrap NetworkConnection. Main handles connection events and constructs Room integration controllers. |
| Room admission to Match | RoomLobby validated participant snapshot → RoomMatchIntegrationController → MatchRoster candidate → MatchController commit | Room identity/role/reservation is not MatchPlayer identity. |
| Match identity to Character | RoomMatchIntegrationController + committed MatchRoster + Player PackedScene/spawner → MatchCharacterManager → CharacterController instances | MatchCharacterManager owns Character nodes and lookup indexes; MatchController owns Match identity and rules. The integration controller coordinates Room-driven start/end and Character operations. |
| Match and Round | MatchRoster → RoundController; RoundController commits RoundResult → MatchRoundResultCoordinator → MatchController.RecordRoundResult → MatchRuntime | Round owns phase/elimination/result commitment; MatchRuntime owns score/side rotation. |
| Economy settlement | MatchController creates MatchEconomyRuntime from MatchRoster; MatchKillRewardIntegration/BombEconomyIntegration pass trusted action facts; RoundController supplies eligible MatchPlayerIds; MatchRoundResultCoordinator settles accepted RoundResult | Economy is Match-scoped and does not own Combat, Bomb, Inventory or Round state. MatchEconomyNetwork only projects private balances. |
| Item and combat | InventoryItemDefinition → WeaponDefinition → FirearmDefinition/MeleeWeaponDefinition; WeaponCatalog validates type IDs; CharacterInventory owns carried instances/selection; firearm and melee use distinct action capabilities/runtimes before DamageInfo/IDamageable → Player damage path | Item definitions, Inventory membership, action coordination, runtime hit resolution and HP mutation have distinct owners. |
| Bomb mode | Match/Round/Player/map facts → BombModeController → BombObjectiveRuntime/BombRoundRuntime; BombComposition wires BombNetwork intents/snapshots and BombEconomyIntegration | BombObjectiveRuntime owns objective state. BombComposition owns only feature wiring; the Inventory Bomb entry is a projection, not the objective source of truth. |
| Vision | Map collision/settings + VisionProfile → LocalVisionAdapter; Room/Character/observer facts + Vision geometry → HostPlayerVisibilityCoordinator | Local camera visibility and Host-authoritative per-recipient replication policy are separate pipelines. |

Important qualifications: these are conceptual dependency paths supported by current initializers and call sites. Main remains the composition root; the Match integration controllers own the explicit phase, RoundResult, elimination and reward workflows. BombComposition owns Bomb-specific wiring. RoomPlayerIntegrationController, RoomMatchIntegrationController and RoomSpectatorIntegrationController continue to own the Room-to-Player/Match/Character/Round/Spectator workflows. No generic GameSession facade or dependency bag is introduced.

## 4. Feature dependency matrix

| Capability | Required foundations | Optional / feature-specific dependency | Must not depend on |
|---|---|---|---|
| Local Player movement and HP | Player Domain/Application and Player scene adapters | None for local deterministic rules | Room, Match, Economy or Bomb |
| Online movement | Player + NetworkConnection + Room/Match admission + Character lookup | CharacterMovementNetwork and transform replication | Economy, CombatNetwork or Bomb |
| Firearm combat | Player + Character lookup + Inventory/Weapon runtime + damage contract | CombatNetwork for remote intent and result transport | Economy or Shop |
| Elimination and Round reset | Player alive/dead state + MatchPlayerId + Character lifecycle + Round | Mode-specific outcome owner | Wallet/Shop |
| Reconnect | NetworkConnection + Room reservation + MatchRoster rebind + Character rebind | Visibility/spectator refresh | Player Domain identity being replaced by PeerId |
| Spectating | Room role/elimination eligibility + Character registry + local camera | Host visibility policy and spectator target transport | Economy, Inventory transaction or Bomb state |
| Bomb objective | Player facts + Match identity/roles + Round + map sites/spawn + Bomb runtime | BombNetwork and one-way Inventory Bomb projection | General throwable lifecycle; Shop; firearm pickup system |
| Match economy | MatchRoster + RoundResult + payout eligibility + trusted kill/plant/defuse facts | MatchEconomyNetwork for private balance projection | CharacterInventory or Shop as a prerequisite |
| Shop (#87) | Match identity + Round Prepare state + Economy + Item definitions + CharacterInventory | UI presentation and a Host purchase use case | Bomb carrier ownership or a second slot/catalog authority |
| Weapon handling (#88) | Item/Weapon definitions + Player Inventory selection + Player aim + damage contract; capability-specific firearm/melee runtime | CombatNetwork for online input/results | Wallet/Shop; weapon handling can be developed independently of them |
| Firearm pickup/drop (#89) | Player + Inventory + Weapon runtime/InstanceId + Match/Round lifecycle | Host network adapter and world-item presentation | BombObjectiveRuntime |
| Throwable lifecycle (#90) | Item definitions + shared Inventory stacks + Player intent + Match/Round lifecycle + Host authority | A focused projectile/effect runtime and network adapter | Objective Bomb state or a generic all-items framework |
| HE (#91) | Throwable lifecycle + damage contract + Host target validation | World collision/occlusion and effect presentation | Vision as a mandatory prerequisite for basic damage |
| Flashbang (#92) | Throwable lifecycle + Match/Player identity + a timed Player-effect owner (not yet integrated) + Vision/observer effect contract | Audio/visual presentation | HP damage pipeline unless the approved design adds damage |
| Smoke (#93) | Throwable lifecycle + Map/Vision + Host visibility policy | Replicated cloud presentation; projectile collision only if separately specified | Local-only visual hiding as the authority |
| Directional Armor | Player damage path + facing/transform contract + death/Prepare lifecycle | Host-authoritative purchase/equip boundary when Shop exists | Shared Inventory slots; aim/rotation duplication |
| New map | Map scene/resource authoring and validated required feature settings | Bomb/Vision settings where that mode requires them | Economy or weapon runtime for basic geometry |

The table states feature prerequisites, not an implementation order that every project change must follow. A feature may be implemented independently when it consumes only a subset of the foundations. Rows for Shop, firearm pickup/drop, Throwable, HE, Flashbang, Smoke and directional Armor describe planned dependencies; those feature owners are not claimed to exist in the current integrated code.

## 5. Critical contracts and dependency rules

### Stable identity is not transport identity

- MatchPlayerId is the stable identity inside one Match.
- PeerId is the current network route to a participant and can change after a valid reconnect.
- Room owns reservation/admission; MatchController/MatchRoster owns Match identity and rebind; MatchCharacterManager owns Character lookup/lifetime.
- Round and Economy key their participant state by MatchPlayerId, not by a PeerId that can be replaced.

Evidence: [MatchRoster](../scripts/match/MatchRoster.cs), [Networking](NETWORKING.md), and the reconnect assertions in [NetworkSessionLifecycleTest](../tests/NetworkSessionLifecycleTest.cs).

### Round state, Match state and mode outcome are different owners

- RoundController owns phase, timer, elimination and acceptance of one sequential RoundResult.
- MatchRuntime consumes the accepted result and owns score, played-Round count, role and side rotation.
- BombRoundRuntime owns the ordering of Bomb-specific objective/clock/viability facts before it submits a RoundResult.
- Economy settles only after Match accepts the RoundResult and Round supplies payout-eligible MatchPlayerIds.

No one of these should mutate another owner's canonical state directly.

### Inventory membership is not item behavior

- CharacterInventory owns slot membership, quantity and selected InstanceId.
- InventoryItemDefinition / WeaponDefinition / FirearmDefinition / MeleeWeaponDefinition / WeaponCatalog own authored type/configuration and lookup data.
- HitscanWeapon owns runtime firing state and hit resolution for its firearm instance.
- MeleeWeaponRuntime owns its melee cooldown, ShapeCast2D sweep, nearest blocking collision and Host damage submission.
- BombObjectiveRuntime owns objective carrier/phase/progress; the Inventory Bomb entry is only a projection.
- Future projectile/utility owners should own their own flight/effect lifecycle and use the shared Inventory contract only for carried quantity.

### Network is cross-cutting, not one giant gameplay dependency

- NetworkConnection owns transport and local connection/reconnect lifecycle.
- RoomLobby remains the Room admission/Host validation and inbound RPC endpoint facade; RoomLobbyNetwork handles outgoing Room RPC dispatch, sender/session identity queries and serialization.
- CombatNetwork, CharacterMovementNetwork, CharacterInventoryNetwork, BombNetwork and MatchEconomyNetwork are feature-specific RPC/projection adapters.
- A feature should depend on the network boundary that transports its intent/state, not on unrelated network adapters.
- Host validates intent using its authoritative owner/runtime state. Client-supplied PeerId, MatchPlayerId, ItemId, InstanceId, damage or result is not proof of authority.

### Vision, Economy and Bomb are specialized foundations

- Economy is required by Shop, but not by Combat.
- Vision is required by effects that alter observation, such as Flashbang and Smoke, but not by ordinary Inventory or wallet logic.
- Bomb is a game mode feature with its own objective/outcome runtime; it is not the universal foundation for all throwable items.
- Map data owns collision and authored site/spawn configuration; feature adapters consume it rather than maintaining duplicate geometry or site registries.

## 6. Current composition boundary and architectural gap

At this integrated baseline, Main remains the scene-level application composition root and Node adapter. It resolves and initializes scene siblings; constructs, attaches and disposes Room, Match, Bomb, UI and SessionLifecycle controllers; retains direct event-to-owner wiring and the stable spectator RPC endpoint; and delegates ordered session teardown to SessionLifecycleCoordinator. RoomPlayerIntegrationController owns reconnect/reservation-expiry/Forfeit integration; SessionLifecycleCoordinator coordinates peer-disconnect with Session status and owns connection-loss/user-exit reset workflows. RoomMatchIntegrationController owns Room-driven Match start/end/active integration; RoomSpectatorIntegrationController owns spectator targeting/camera/visibility integration. MatchRoundIntegrationController, MatchRoundResultCoordinator, MatchEliminationIntegrationController and MatchKillRewardIntegration own their named Match workflows. BombComposition owns Bomb-specific event/network wiring. SessionUiController, MatchHudController and PauseMenuController own local UI behavior.

This is an **as-built implementation fact**, not a claim that a general GameSession façade exists. These controllers own integration workflow ordering, not Room, Match, Character, Round, Bomb or Economy canonical state. The implementation preserves the existing scene/RPC composition and does not add a generic event bus, registry or dependency bag.

## 7. Verification evidence and limits

| Evidence | What it supports | What it does not establish |
|---|---|---|
| [NetworkSessionLifecycleTest](../tests/NetworkSessionLifecycleTest.cs) and [GODOT-TESTING](GODOT-TESTING.md) | In-process Godot lifecycle, Player Domain/Runtime, Room helper, Match/Round, Inventory, Economy and Bomb assertions; scene-level lifecycle wiring | Physical networking, human game feel or every remote request path |
| [NetworkPeerIntegrationTest](../tests/NetworkPeerIntegrationTest.cs) | Two independent Godot processes over loopback ENet; Match flow, reconnect, Host hitscan damage/reward, private wallet projection and wallet preservation | Four independent human Players, Radmin/two-machine network, packet loss, Client-originated shot RPC |
| Spectating E2E documented in [GODOT-TESTING](GODOT-TESTING.md) | One Host + five Client processes; spectator eligibility, registry/rebind and movement-input gating | Actual rendered camera usability, physical network or firing authorization |
| [Host visibility pipeline profile](GODOT-TESTING.md) | Current Host visibility coordinator production path under documented synthetic loopback workload | General game frame-time guarantee or all real-network workloads |
| PR #100 test report | Automated 1v1 economy ENet path; owner reported a successful manual 2v2 test on 2026-12-29 | Exact manual build SHA, machine/network setup and per-case logs were not recorded; this is not proof of Radmin or four-machine acceptance |

Tests are evidence for their described paths, not proof that all consumers or future features are complete. Use [VALIDATION](VALIDATION.md) to choose the check tier for a change and [QUALITY-GATES](QUALITY-GATES.md) for acceptance status.

## 8. Using this matrix when planning a feature

Before starting a feature:

1. Identify which rows it consumes. Do not make it depend on an unrelated feature merely because a shared coordinator currently connects them.
2. Identify the canonical owner for every state the feature reads or mutates.
3. Classify each connection as Direct, Workflow, Data/contract or Projection.
4. Define how a request is validated on Host and how its accepted result is returned or replicated.
5. Define the owning Match/Round/Room/Player lifecycle and cleanup rule.
6. Add tests at the lowest deterministic boundary and at the integration/network boundary the feature actually crosses.
7. Update this matrix only when verified implementation changes a dependency or owner; proposals belong in Issues/PR design text until integrated.
