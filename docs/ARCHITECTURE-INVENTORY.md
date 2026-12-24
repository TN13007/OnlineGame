# Architecture Inventory & Evidence

- **Snapshot date:** 2026-12-24
- **Code baseline:** [main at `5b3445d`](https://github.com/TN13007/OnlineGame/commit/5b3445dfe0a292170f931540f84556d24ac0c3c1)
- **Purpose:** Evidence-backed snapshot of the repository's existing architecture, not a required design guide.
- **When to read:** Only when a task depends on an existing subsystem, needs a cross-system comparison, or needs source/test evidence. Do not read this file for an unrelated new system.

This file is deliberately separate from the templates. Its source links and current-system observations describe one code baseline and may become stale as implementation changes. The design templates do not depend on this inventory.

## Evidence conventions

### Evidence and confidence rules

| Label | Meaning | What it proves |
|---|---|---|
| **[MAIN]** | Source, scene, or resource exists on the reviewed main commit | Integrated implementation and current ownership |
| **[TEST]** | A named automated test exercises a behavior | Only the exact rule, boundary, and scenario asserted |
| **[CI]** | CI completed successfully on an exact commit | The checks shown in that workflow ran; not general gameplay quality |
| **[MANUAL]** | Owner explicitly reported a playtest result | Only the scope and detail actually reported |
| **[PROPOSAL]** | Open Issue, unmerged PR, or branch | Candidate design, not integrated behavior |
| **[UNKNOWN]** | No source or reliable evidence was found | Do not infer implementation |

#### Baseline evidence

- **[MAIN]** PR #54 is integrated in the reviewed baseline. The exact main commit is linked in the metadata above.
- **[MANUAL]** The owner reported on 2026-12-24 that Bomb gameplay is broadly successful. A full peer-count and edge-case acceptance matrix was not recorded; this map does not upgrade every Bomb behavior to manually Verified.
- **[TEST]/[CI]** Bomb domain, overlap, authority setup, and Round-boundary assertions exist in the test suite. The general two-process Match/session E2E is not a dedicated Bomb input/plant/defuse E2E.
- **[PROPOSAL]** Vision is being modularized in Issue #55 / PR #56. At this review PR #56 is open and Draft. Its current refactor head is c63f139476c5ddb9a36d17d8eabad46d3e0cbc7a. Issue #55 records CI run [#818](https://github.com/TN13007/OnlineGame/actions/runs/51545149522) as passed; manual visual acceptance remains pending.
- **[UNKNOWN]** No durable match-history or save subsystem was found in the reviewed source tree. Searches for common Godot file/config persistence and SQLite usage returned no implementation. This is an inventory finding, not a request to add storage.

#### Evidence discipline

- A class name or folder name is not proof of responsibility. Read its methods and callers.
- A test name is not proof that every path in a system is tested. Read the assertions.
- A passing build does not prove authority, game feel, visual quality, or real-world network conditions.
- An Issue defines intent; an open PR defines a proposal; source on main defines integrated implementation.
- When documentation and code disagree, verify code/tests first. Do not treat an old status document as current implementation truth.

## Existing-system snapshot

### Current repository architecture map

The diagram is conceptual, not a literal Godot scene tree. Arrows mean “uses a public contract or is composed by”; they do not mean every object owns the target.

~~~text
Main — application composition root
|
+-- NetworkConnection — ENet transport / connection resource owner
|
+-- RoomLobby — Room coordinator + Lobby UI / RPC boundary
|   +-- RoomMembership — membership and reservation state/rules
|   +-- RoomConfiguration — validated Room configuration
|   +-- RoomLifecycle — Room session / Lobby-Match transition state
|   +-- RoomReplication — snapshot/config serialization adapter
|
+-- MatchController — Match lifecycle coordinator
|   +-- MatchRoster — Match identity, frozen Team/Slot, Forfeit, PeerId rebind
|   +-- MatchRuntime — score, played rounds, role/side rotation, Match completion
|
+-- MatchAvatarManager — Avatar lifecycle owner and indexes
|
+-- RoundController — Round lifecycle coordinator / Host phase and timer
|   +-- GameState / RoundPhase — phase snapshot and transition notification
|   +-- RoundParticipantState — per-MatchPlayer elimination state
|   +-- RoundTimer — Godot Timer wrapper
|   +-- RoundOutcome — elimination outcome rule
|   +-- ArenaState — waiting-room barrier projection
|
+-- CombatNetwork — shot-request gateway
|   +-- Pistol — Host hitscan and weapon cooldown/spread
|   +-- PistolPresentation — prediction / confirmation / remote effects
|
+-- PlayerMovementNetwork — movement gateway
|   +-- PlayerController — per-Avatar composition root / facade
|       +-- PlayerState — health/life Domain
|       +-- PlayerRuntime — health use cases and movement intent
|       +-- Input / ControlBinding / Simulation / Physics adapters
|       +-- Health replication / Presentation / LocalView
|       +-- Equipment / Aim / equipped item
|
+-- BombNetwork — Bomb request and snapshot gateway
    +-- BombModeController — Host mode coordinator / trusted world facts
    +-- BombObjectiveRuntime — per-Round Bomb transitions
    +-- BombRoundRuntime — ordered Bomb Round outcome and clocks
    +-- BombWorldObject / BombSiteArea — physics facts + Bomb presentation
~~~

#### Composition and cross-system coordination

**Main** may connect Room, Match, Round, Avatar, Combat, Network, and Bomb events. It must remain a composition/routing layer. Put a rule in the owner that can test and explain that rule, not in Main just because Main can see every node.

**PlayerController** is a narrower composition root. It joins Player Domain/Application objects to scene-owned adapters and exposes an actor facade. It does not own Match identity or Avatar lifetime.

**RoomLobby** is more hybrid than the Player subsystem: it coordinates Room children and owns Lobby presentation, and it also forms the Room network boundary. The Room child objects isolate membership, configuration, lifecycle, and serialization rules. Avoid adding unrelated Match/Player gameplay policy to RoomLobby.

**RoundController** coordinates Godot phase/timer callbacks and Host Round behavior. Its pure helpers keep deterministic rules testable. Do not create a second generic Round framework unless a second mode demonstrates the need.

### System inventory with evidence

Links point to the reviewed main baseline unless a row is explicitly marked Proposal.

| System / components | Classification | Owned state or resource | Lifetime / authority | Evidence and current boundary |
|---|---|---|---|---|
| Main | Composition Root / cross-system coordinator | Event wiring and references to scene-owned system nodes | Main scene lifetime; Host performs authoritative orchestration | [Main.cs](https://github.com/TN13007/OnlineGame/blob/5b3445dfe0a292170f931540f84556d24ac0c3c1/scripts/Main.cs#L60-L123). Initializes dependencies and routes Room/Match/Round/Player/Bomb events. |
| NetworkConnection | Transport Gateway + transport Resource Owner | ENet peer, connection state, reconnect/timeout timers | Process/session; local process owns its peer | [NetworkConnection.cs](https://github.com/TN13007/OnlineGame/blob/5b3445dfe0a292170f931540f84556d24ac0c3c1/scripts/network/NetworkConnection.cs). Owns peer creation/destruction and reconnect; does not own Room membership or gameplay cleanup. |
| PlayerMovementNetwork | Inbound movement Gateway | Movement RPC endpoint and resolver dependency | Session; Host validates sender and routes to Avatar | [PlayerMovementNetwork.cs](https://github.com/TN13007/OnlineGame/blob/5b3445dfe0a292170f931540f84556d24ac0c3c1/scripts/network/PlayerMovementNetwork.cs). Networking is not movement policy or Player state ownership. |
| RoomLobby | Room Application Coordinator + Lobby Presentation + RPC boundary | Room child objects, lobby controls, pending resume requests, session coordination | Room session; Host mutates shared membership | [RoomLobby.cs](https://github.com/TN13007/OnlineGame/blob/5b3445dfe0a292170f931540f84556d24ac0c3c1/scripts/lobby/RoomLobby.cs). Documented hybrid; keep child responsibilities explicit. |
| RoomMembership | Domain / state owner | Participants, PeerId membership, ResumeToken indexes, reservations | Room session; Host-authoritative | [RoomMembership.cs](https://github.com/TN13007/OnlineGame/blob/5b3445dfe0a292170f931540f84556d24ac0c3c1/scripts/lobby/RoomMembership.cs). Owns add/remove/resume/reservation transitions. |
| RoomConfiguration | Domain/configuration | Current validated Room configuration and lock state | Room session; Host decides, clients receive a projection | [RoomConfiguration.cs](https://github.com/TN13007/OnlineGame/blob/5b3445dfe0a292170f931540f84556d24ac0c3c1/scripts/lobby/RoomConfiguration.cs). Returns a clone rather than exposing mutable internal configuration. |
| RoomLifecycle | Application state machine / lifecycle rules | Session-active, Lobby/Match phase, pending transition state | Room session; Host controls transition | [RoomLifecycle.cs](https://github.com/TN13007/OnlineGame/blob/5b3445dfe0a292170f931540f84556d24ac0c3c1/scripts/lobby/RoomLifecycle.cs). Coordinates start/end transition guards. |
| RoomReplication | Inbound/Outbound serialization Adapter | JSON serializer options and payload conversion | Per call; no durable ownership | [RoomReplication.cs](https://github.com/TN13007/OnlineGame/blob/5b3445dfe0a292170f931540f84556d24ac0c3c1/scripts/lobby/RoomReplication.cs). JSON here is replication serialization, not a file/database write. |
| MatchController | Match lifecycle coordinator / facade | Current MatchRuntime and MatchRoster references; last scoreboard projection | Match lifetime, then post-match display fields; Host authoritative | [MatchController.cs](https://github.com/TN13007/OnlineGame/blob/5b3445dfe0a292170f931540f84556d24ac0c3c1/scripts/match/MatchController.cs). Prepares/commits Match start, records typed RoundResult, and ends Match. |
| MatchRoster | Domain / identity owner | MatchPlayerId, frozen Team/Slot, forfeiture, current PeerId indexes | Match lifetime; Host-owned identity | [MatchRoster.cs](https://github.com/TN13007/OnlineGame/blob/5b3445dfe0a292170f931540f84556d24ac0c3c1/scripts/match/MatchRoster.cs). PeerId can be rebound without allocating a new MatchPlayerId. |
| MatchRuntime | Application / Match rules | Score, played-round count, winner, frozen ruleset | Match lifetime; Host authoritative | [MatchRuntime.cs](https://github.com/TN13007/OnlineGame/blob/5b3445dfe0a292170f931540f84556d24ac0c3c1/scripts/match/application/MatchRuntime.cs#L3-L60). Consumes sequential RoundResult once and applies scoring/Match completion. |
| MatchAvatarManager | Lifecycle / Resource Owner + registry | Avatar nodes, MatchPlayerId and derived PeerId indexes | Match lifetime; Host creates/releases authoritative Avatars; clients index replicas | [MatchAvatarManager.cs](https://github.com/TN13007/OnlineGame/blob/5b3445dfe0a292170f931540f84556d24ac0c3c1/scripts/match/MatchAvatarManager.cs). Creation is transactional; release and registry cleanup belong here. |
| RoundController | Round Application Coordinator + Godot lifecycle adapter | Phase, Round participant state, timer and Round progression | Match/Round lifetime; Host resolves outcomes | [RoundController.cs](https://github.com/TN13007/OnlineGame/blob/5b3445dfe0a292170f931540f84556d24ac0c3c1/scripts/round/RoundController.cs). Coordinates phase/timer and exposes result events. |
| GameState / RoundPhase | State projection + transition adapter | Current phase snapshot and transition notifications | Match/Round lifetime; Host writes replicated phase | [GameState.cs](https://github.com/TN13007/OnlineGame/blob/5b3445dfe0a292170f931540f84556d24ac0c3c1/scripts/round/GameState.cs), [RoundPhase.cs](https://github.com/TN13007/OnlineGame/blob/5b3445dfe0a292170f931540f84556d24ac0c3c1/scripts/round/RoundPhase.cs). RoundController owns orchestration; consumers read shared phase. |
| RoundParticipantState / RoundOutcome | Domain / Rule | Per-MatchPlayer elimination and elimination-only outcome calculation | One Match / one Round state map; Host writes | [RoundParticipantState.cs](https://github.com/TN13007/OnlineGame/blob/5b3445dfe0a292170f931540f84556d24ac0c3c1/scripts/round/RoundParticipantState.cs), [RoundOutcome.cs](https://github.com/TN13007/OnlineGame/blob/5b3445dfe0a292170f931540f84556d24ac0c3c1/scripts/round/RoundOutcome.cs). Bomb mode uses its own outcome evaluator and shared RoundResult. |
| RoundTimer / ArenaState | Engine Resource Wrapper / Presentation-World Adapter | Godot Timer subscription and waiting-room barriers | Round lifetime; Host drives | [RoundTimer.cs](https://github.com/TN13007/OnlineGame/blob/5b3445dfe0a292170f931540f84556d24ac0c3c1/scripts/round/RoundTimer.cs), [ArenaState.cs](https://github.com/TN13007/OnlineGame/blob/5b3445dfe0a292170f931540f84556d24ac0c3c1/scripts/round/ArenaState.cs). Timer wrapper disposes its signal; ArenaState projects phase to collision/visuals. |
| PlayerState | Domain / Rule | HP and alive/dead invariant | Avatar lifetime; Host authoritative | [PlayerState.cs](https://github.com/TN13007/OnlineGame/blob/5b3445dfe0a292170f931540f84556d24ac0c3c1/scripts/player/domain/PlayerState.cs). Does not need Godot, PeerId, or view state. |
| PlayerRuntime | Application / Runtime | Player use cases, movement command buffer, stale-input timeout | Avatar lifetime; Host simulation | [PlayerRuntime.cs](https://github.com/TN13007/OnlineGame/blob/5b3445dfe0a292170f931540f84556d24ac0c3c1/scripts/player/application/PlayerRuntime.cs). Applies health use cases and feeds the IPlayerMotor port. |
| PlayerController | Player Composition Root / actor facade | Player Domain/Runtime instances and event wiring among child adapters | Avatar lifetime; does not own Match Avatar allocation | [PlayerController.cs](https://github.com/TN13007/OnlineGame/blob/5b3445dfe0a292170f931540f84556d24ac0c3c1/scripts/player/PlayerController.cs). Bridges Player state to scene adapters. |
| PlayerControlBinding | Identity / connection projection adapter | Current OwnerPeerId and IsOwnerConnected | Avatar lifetime; replicated binding, local owner derived per process | [PlayerControlBinding.cs](https://github.com/TN13007/OnlineGame/blob/5b3445dfe0a292170f931540f84556d24ac0c3c1/scripts/player/adapters/PlayerControlBinding.cs). Must not decide alive/dead or own Match identity. |
| PlayerInputAdapter / PlayerSimulationAdapter | Inbound Input Adapter / Host simulation adapter | Local input intent and adapter processing state | Local input or Avatar lifetime; only local owner reads input, only Host simulates | [PlayerInputAdapter.cs](https://github.com/TN13007/OnlineGame/blob/5b3445dfe0a292170f931540f84556d24ac0c3c1/scripts/player/adapters/PlayerInputAdapter.cs), [PlayerSimulationAdapter.cs](https://github.com/TN13007/OnlineGame/blob/5b3445dfe0a292170f931540f84556d24ac0c3c1/scripts/player/adapters/PlayerSimulationAdapter.cs). Same PlayerRuntime accepts local or remote source-neutral commands. |
| PlayerHealth / PlayerPhysicsAdapter | Replication Adapter / world projection | Replicated HP property; collision enabled/disabled projection | Avatar lifetime; Host writes gameplay health, every peer projects it | [PlayerHealth.cs](https://github.com/TN13007/OnlineGame/blob/5b3445dfe0a292170f931540f84556d24ac0c3c1/scripts/player/PlayerHealth.cs), [PlayerPhysicsAdapter.cs](https://github.com/TN13007/OnlineGame/blob/5b3445dfe0a292170f931540f84556d24ac0c3c1/scripts/player/adapters/PlayerPhysicsAdapter.cs). Project Runtime state; do not own HP rules. |
| PlayerPresentation / PlayerLocalViewAdapter | Presentation | Health label, colors/VFX, local/spectator camera selection | Avatar/local process; local visuals | [PlayerPresentation.cs](https://github.com/TN13007/OnlineGame/blob/5b3445dfe0a292170f931540f84556d24ac0c3c1/scripts/player/adapters/PlayerPresentation.cs), [PlayerLocalViewAdapter.cs](https://github.com/TN13007/OnlineGame/blob/5b3445dfe0a292170f931540f84556d24ac0c3c1/scripts/player/adapters/PlayerLocalViewAdapter.cs). No gameplay outcome ownership. |
| PlayerEquipment / PlayerAim | Scene Adapter / equipment presentation | Selected slot, available Bomb slot, aim transform | Avatar lifetime; Host validates authoritative slot/drop requests | [PlayerEquipment.cs](https://github.com/TN13007/OnlineGame/blob/5b3445dfe0a292170f931540f84556d24ac0c3c1/scripts/player/PlayerEquipment.cs). It is a two-slot adapter, not a general Inventory framework. |
| CombatNetwork | Inbound/Outbound Combat Gateway | Request sequence and per-peer rate-limit bookkeeping | Match/session; Host-authoritative request resolution | [CombatNetwork.cs](https://github.com/TN13007/OnlineGame/blob/5b3445dfe0a292170f931540f84556d24ac0c3c1/scripts/combat/CombatNetwork.cs). Validates sender and delegates shot resolution. |
| Pistol | Engine-bound weapon behavior / gameplay adapter | Weapon cooldown, spread RNG, RayCast2D and owner reference | Avatar/weapon lifetime; Host resolves hit | [Pistol.cs](https://github.com/TN13007/OnlineGame/blob/5b3445dfe0a292170f931540f84556d24ac0c3c1/scripts/combat/Pistol.cs). Godot-bound because actual hitscan uses engine physics; not a pure Domain calculator. |
| PistolPresentation | Presentation / prediction reconciliation | Temporary muzzle/tracer/impact state and pending predicted shot effects | Local process; effects end after playback | [PistolPresentation.cs](https://github.com/TN13007/OnlineGame/blob/5b3445dfe0a292170f931540f84556d24ac0c3c1/scripts/combat/PistolPresentation.cs). Confirms/rejects presentation without deciding hit or damage. |
| BombObjectiveRules / BombObjectiveState | Domain / configuration and state | Bomb phase, carrier, active interactor, position, progress, fuse | One Round; Host-authoritative in integrated mode | [BombObjectiveRules.cs](https://github.com/TN13007/OnlineGame/blob/5b3445dfe0a292170f931540f84556d24ac0c3c1/scripts/modes/bomb/domain/BombObjectiveRules.cs), [BombObjectiveState.cs](https://github.com/TN13007/OnlineGame/blob/5b3445dfe0a292170f931540f84556d24ac0c3c1/scripts/modes/bomb/domain/BombObjectiveState.cs). No Node, PeerId, or physics geometry ownership. |
| BombObjectiveRuntime | Application / objective state machine | Spawn, pickup, drop, plant, defuse, fuse and typed objective events | One Round; Host drives | [BombObjectiveRuntime.cs](https://github.com/TN13007/OnlineGame/blob/5b3445dfe0a292170f931540f84556d24ac0c3c1/scripts/modes/bomb/application/BombObjectiveRuntime.cs). Canonical Bomb state transitions. |
| BombRoundRuntime / BombRoundOutcomeEvaluator | Application ordering + Domain outcome rule | Round clock, terminal Bomb result, ordered winner decision | One Round; Host-authoritative | [BombRoundRuntime.cs](https://github.com/TN13007/OnlineGame/blob/5b3445dfe0a292170f931540f84556d24ac0c3c1/scripts/modes/bomb/application/BombRoundRuntime.cs), [BombRoundOutcomeEvaluator.cs](https://github.com/TN13007/OnlineGame/blob/5b3445dfe0a292170f931540f84556d24ac0c3c1/scripts/modes/bomb/domain/BombRoundOutcomeEvaluator.cs). Keeps Bomb result ordering separate from shared Match scoring. |
| BombModeController | Host-side Application Coordinator + Godot/physics Adapter | Interaction heartbeat state, trusted actor snapshots, references to sites/spawn/objective | Match/Round; Host only | [BombModeController.cs](https://github.com/TN13007/OnlineGame/blob/5b3445dfe0a292170f931540f84556d24ac0c3c1/scripts/modes/bomb/adapters/BombModeController.cs). Combines Match/Player/physics facts and drives engine-independent Runtimes. |
| BombNetwork | Inbound/Outbound Bomb Gateway | Match epoch, received Round index, per-peer interaction packet timing | Match/session; Host validates requests and sends snapshots | [BombNetwork.cs](https://github.com/TN13007/OnlineGame/blob/5b3445dfe0a292170f931540f84556d24ac0c3c1/scripts/modes/bomb/adapters/BombNetwork.cs). Clients send intent only. |
| BombWorldObject / BombSiteArea | Physics Adapter + Presentation hybrid | Overlap tracking, pickup suppression, local visual/blink state; site geometry reference | Map/scene lifetime; Host enables authoritative overlap checks | [BombWorldObject.cs](https://github.com/TN13007/OnlineGame/blob/5b3445dfe0a292170f931540f84556d24ac0c3c1/scripts/modes/bomb/adapters/BombWorldObject.cs), [BombSiteArea.cs](https://github.com/TN13007/OnlineGame/blob/5b3445dfe0a292170f931540f84556d24ac0c3c1/scripts/modes/bomb/adapters/BombSiteArea.cs). They report raw bodies; BombModeController resolves identity/eligibility. |
| Arena / map scenes | Authored world and geometry owner | Static bodies, collision shapes, spawn markers, authored Bomb areas | Scene/map lifetime; designer-authored data | [TestArena](https://github.com/TN13007/OnlineGame/blob/5b3445dfe0a292170f931540f84556d24ac0c3c1/scenes/arena/test_arena.tscn), [Map Authoring](https://github.com/TN13007/OnlineGame/blob/5b3445dfe0a292170f931540f84556d24ac0c3c1/docs/MAP-AUTHORING.md). Map owns geometry; feature systems read it through explicit references. |
| Vision module | **[PROPOSAL]** Calculation + coordinator + profile/resource + map adapter + renderer | Proposed profile, observer input contract, occluder source, frame, polygon calculation, rendering | Standalone prototype; production integration not part of PR #56 | [Issue #55](https://github.com/TN13007/OnlineGame/issues/55), [PR #56](https://github.com/TN13007/OnlineGame/pull/56). Proposed contracts: VisionProfile, VisionObserverState, VisionOccluderSource, VisibilityPolygonCalculator, VisionController, VisionFrame, VisibilityRenderer, and a scene composition root. Do not treat as integrated main code until merged. |
| Tests / validators / CI | Verification infrastructure | Test fixtures, validator rules, CI steps and artifacts | Developer workflow lifetime | [tests](https://github.com/TN13007/OnlineGame/tree/5b3445dfe0a292170f931540f84556d24ac0c3c1/tests), [CI workflow](https://github.com/TN13007/OnlineGame/blob/5b3445dfe0a292170f931540f84556d24ac0c3c1/.github/workflows/ci.yml). Evidence is limited to checks actually run. |

### End-to-end data flows

#### Movement

~~~text
Local Input
  -> PlayerInputAdapter
  -> PlayerController event
  -> Main routes to PlayerMovementNetwork
  -> Client RPC or local Host path
  -> Host validates PeerId / current binding / connected / alive
  -> PlayerRuntime.ReceiveMovement
  -> Host PlayerSimulationAdapter ticks Runtime
  -> PlayerMovement applies CharacterBody2D motion
  -> MultiplayerSynchronizer replicates authoritative transform
~~~

Player Runtime must not know whether its command originated from local input or an RPC. Disconnect handling belongs outside Player Domain: the network/Match lifecycle clears or stops input while the same Avatar remains alive and vulnerable according to the current contract.

Evidence: [Player Architecture](https://github.com/TN13007/OnlineGame/blob/5b3445dfe0a292170f931540f84556d24ac0c3c1/docs/PLAYER-ARCHITECTURE.md), [PlayerRuntime](https://github.com/TN13007/OnlineGame/blob/5b3445dfe0a292170f931540f84556d24ac0c3c1/scripts/player/application/PlayerRuntime.cs), [PlayerMovementNetwork](https://github.com/TN13007/OnlineGame/blob/5b3445dfe0a292170f931540f84556d24ac0c3c1/scripts/network/PlayerMovementNetwork.cs).

#### Damage and elimination

~~~text
Client shot intent
  -> CombatNetwork validates sender / sequence / cooldown boundary
  -> Host Pistol resolves raycast, spread, cooldown and hit
  -> IDamageable / PlayerController
  -> PlayerRuntime
  -> PlayerState.ApplyDamage
  -> PlayerHealth replication projection
  -> PlayerPhysicsAdapter + PlayerPresentation
  -> MatchAvatarManager / Main / RoundController elimination path
~~~

Pistol hit detection is engine-bound; Player health policy is not. Presentation and collision react to Player state but do not decide it.

Evidence: [CombatNetwork](https://github.com/TN13007/OnlineGame/blob/5b3445dfe0a292170f931540f84556d24ac0c3c1/scripts/combat/CombatNetwork.cs), [Pistol](https://github.com/TN13007/OnlineGame/blob/5b3445dfe0a292170f931540f84556d24ac0c3c1/scripts/combat/Pistol.cs), [PlayerState](https://github.com/TN13007/OnlineGame/blob/5b3445dfe0a292170f931540f84556d24ac0c3c1/scripts/player/domain/PlayerState.cs).

#### Bomb

~~~text
Interact / slot / drop intent
  -> PlayerInputAdapter
  -> Main
  -> BombNetwork validates sender, Match epoch, Round index
  -> BombModeController resolves registered Player and trusted facts
  -> BombWorldObject / BombSiteArea provide Host physics overlap
  -> BombObjectiveRuntime applies objective transition
  -> BombRoundRuntime orders elimination, plant/defuse, fuse and Round clock
  -> RoundResult
  -> MatchController / MatchRuntime commits scoring
  -> Bomb snapshot + Round/Match presentation
~~~

Bomb gameplay rules must not depend on the Visibility Polygon algorithm. Vision may later consume map geometry and publish a local VisionFrame, but production visibility authority and hidden-enemy network filtering are separate decisions.

Evidence: [Issue #21](https://github.com/TN13007/OnlineGame/issues/21), [Bomb tests](https://github.com/TN13007/OnlineGame/blob/5b3445dfe0a292170f931540f84556d24ac0c3c1/tests/bomb/BombGameplayAssertions.cs), [BombModeController](https://github.com/TN13007/OnlineGame/blob/5b3445dfe0a292170f931540f84556d24ac0c3c1/scripts/modes/bomb/adapters/BombModeController.cs).

#### Room, Match, Avatar startup

~~~text
Room participants / configuration
  -> Host validates Room and lineup
  -> MatchController prepares MatchRuntime
  -> MatchRoster creates frozen MatchPlayer identities
  -> MatchAvatarManager creates/registers Avatars transactionally
  -> MatchController commits candidate roster
  -> RoundController activates Round state
  -> Main wires feature owners to phase / result / connection events
~~~

On failure, the creator of each resource rolls back only what it created. Room membership does not create Player nodes; Match identity does not own the transport; Avatar lifetime does not own Player health rules.

### Current architecture observations and debt

These are observations, not an automatic refactor list.

| Observation | Evidence | Assessment | Recommended response |
|---|---|---|---|
| Main has many dependencies and event routes | Main initializes most root systems and wires their events | Expected of a Composition Root today; risk grows if gameplay policy moves into it | Keep it as wiring/routing. Extract a coordinator only when one workflow becomes independently complex and testable. |
| RoomLobby is a hybrid of coordinator, UI, and RPC boundary | RoomLobby owns UI references and Room child objects; RoomReplication and membership/config/lifecycle are separated | Acceptable for current Lobby scope, but a likely growth boundary | Keep policy in Room child objects. Split presentation/RPC only when independent change/lifetime/test needs justify it. |
| RoundController combines Godot timer/phase lifecycle and Host coordination | RoundController owns timer/phase integration while pure helper classes hold some rules | Practical engine coordinator, not a pure Domain class | Keep deterministic outcome and participant rules out of it. Avoid a generic Round framework for one implementation. |
| BombModeController combines Host facts and workflow coordination | It assembles Player/roster/Area facts and calls engine-independent Runtimes | Correct adapter/coordinator boundary; monitor size as Bomb grows | Move a responsibility only when it has its own state/lifetime or independent test boundary. |
| BombWorldObject detects overlaps and displays the Bomb | Same scene node owns Area2D tracking plus sprite/label/blink | Small documented hybrid | Keep for now. Split BombPresentation only if presentation changes independently or physics tests become difficult. |
| Pistol is Godot-bound | Pistol uses RayCast2D, owner collision exception, engine time and spread RNG | Appropriate for a weapon that performs physical hitscan; not a pure Domain example | Keep damage rules in Player, hit detection in weapon execution, effects in PistolPresentation. |
| PlayerEquipment is currently two slots | It handles primary/Bomb selection and item visibility/availability | Appropriate for current contract, not a general inventory | Do not generalize until additional equipment types and independent rules exist. |
| Visibility is not integrated into production Player/network path | Issue #55 / PR #56 says production integration and server-side information authority are out of scope | Correctly separate as a local reusable module first | Preserve Map/Player/Combat/Bomb ownership; do not add another Player registry or MapManager. |

#### Documentation consistency warning

The reviewed main code is newer than some status text:

- PROJECT-STATUS still says Bomb gameplay is not implemented and is marked reviewed on 2026-12-22. That snapshot predates PR #54 and must not be used as current Bomb implementation truth without refresh.
- FEATURE-CATALOG has capability lifecycle entries, but its Bomb rows were not refreshed by the PR #54 merge because the PR intentionally removed the overlapping catalog edit before integration. Treat the catalog as a product inventory requiring a status update, not proof that Bomb code is absent.
- PLAYER-ARCHITECTURE remains useful for Player boundaries, but its metadata header should be refreshed when its tracking/status details are next maintained.

This inventory does not silently rewrite those canonical documents. It records the discrepancy so the next documentation pass can reconcile each document according to its ownership.
