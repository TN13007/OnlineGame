# Architecture Map — OnlineGame

- **Document type:** Canonical architecture inventory and system-design guide
- **Reviewed:** 2026-12-24
- **Code baseline:** [main at 5b3445d](https://github.com/TN13007/OnlineGame/commit/5b3445dfe0a292170f931540f84556d24ac0c3c1)
- **Purpose:** Describe verified current ownership and give future contributors repeatable criteria for designing systems. This is not a mandate to rewrite every system into identical layers.

## 1. The central model

Systems with the same responsibility and constraints should follow the same architectural pattern. They should not be forced into the same structure merely because they both use RAM, contain state, or live in the same folder.

Architecture is decided from independent dimensions:

1. **Responsibility:** what decision or work the system owns.
2. **State ownership:** which facts it is allowed to change.
3. **Authority:** who is trusted to make that change.
4. **Lifetime:** how long the system and its state exist.
5. **Boundary:** which external technology or process it communicates with.
6. **Durability:** whether information must survive the process ending.

These dimensions must not be collapsed. MatchRuntime is an Application Runtime that stores volatile Match state in RAM. RoomReplication is a serialization adapter that also uses RAM. Neither becomes a Domain system or a Persistence system because of where its data resides.

## 2. Evidence and confidence rules

| Label | Meaning | What it proves |
|---|---|---|
| **[MAIN]** | Source, scene, or resource exists on the reviewed main commit | Integrated implementation and current ownership |
| **[TEST]** | A named automated test exercises a behavior | Only the exact rule, boundary, and scenario asserted |
| **[CI]** | CI completed successfully on an exact commit | The checks shown in that workflow ran; not general gameplay quality |
| **[MANUAL]** | Owner explicitly reported a playtest result | Only the scope and detail actually reported |
| **[PROPOSAL]** | Open Issue, unmerged PR, or branch | Candidate design, not integrated behavior |
| **[UNKNOWN]** | No source or reliable evidence was found | Do not infer implementation |

### Baseline evidence

- **[MAIN]** PR #54 is integrated in the reviewed baseline. The exact main commit is linked in the metadata above.
- **[MANUAL]** The owner reported on 2026-12-24 that Bomb gameplay is broadly successful. A full peer-count and edge-case acceptance matrix was not recorded; this map does not upgrade every Bomb behavior to manually Verified.
- **[TEST]/[CI]** Bomb domain, overlap, authority setup, and Round-boundary assertions exist in the test suite. The general two-process Match/session E2E is not a dedicated Bomb input/plant/defuse E2E.
- **[PROPOSAL]** Vision is being modularized in Issue #55 / PR #56. At this review PR #56 is open and Draft. Its current refactor head is c63f139476c5ddb9a36d17d8eabad46d3e0cbc7a. Issue #55 records CI run [#818](https://github.com/TN13007/OnlineGame/actions/runs/51545149522) as passed; manual visual acceptance remains pending.
- **[UNKNOWN]** No durable match-history or save subsystem was found in the reviewed source tree. Searches for common Godot file/config persistence and SQLite usage returned no implementation. This is an inventory finding, not a request to add storage.

### Evidence discipline

- A class name or folder name is not proof of responsibility. Read its methods and callers.
- A test name is not proof that every path in a system is tested. Read the assertions.
- A passing build does not prove authority, game feel, visual quality, or real-world network conditions.
- An Issue defines intent; an open PR defines a proposal; source on main defines integrated implementation.
- When documentation and code disagree, verify code/tests first. Do not treat an old status document as current implementation truth.

## 3. System taxonomy: responsibility types

These are responsibility patterns, not mandatory base classes. A subsystem may contain several small components, each with one primary role. A component may be a documented hybrid when splitting it would add more coordination than value.

| Type | Primary question | Owns | Must not become |
|---|---|---|---|
| **Domain / Rule** | Is this action or state transition valid? | Gameplay/membership invariants and the state those rules govern | Godot node, RPC endpoint, UI controller, or storage client |
| **Application / Runtime** | What sequence of use cases produces the requested outcome? | Workflow state, ordering, and application coordination | Global manager that owns every feature or a raw device/network reader |
| **Inbound Adapter / Gateway** | How does an external request enter safely? | Protocol parsing, sender/context validation, normalization, rate limiting, translation | Authoritative owner of gameplay rules |
| **Outbound Adapter** | How is an internal result represented outside its owner? | Serialization, replication, or projection contracts | A second writable source of truth |
| **Lifecycle / Resource Owner** | Who creates, registers, suspends, resets, and releases this resource? | Object/peer/timer/subscription lifetime and registries | Place to put unrelated domain rules |
| **Presentation** | How should an already-decided state be shown or heard? | Visual/audio/UI projection and temporary effects | Authority that decides health, winner, pickup eligibility, or visibility rights |
| **Composition Root / Coordinator** | Which existing components are connected for this scene/application? | Dependency construction, event wiring, high-level routing | Second implementation of child-owned rules |
| **Configuration / Profile Data** | Which values tune behavior without changing its algorithm? | Immutable or validated configuration/resource values | Mutable duplicate runtime state |

### 3.1 Domain / Rule

A Domain system owns the answer to a narrow policy question and the state governed by that policy.

Examples:
- Player health and alive/dead invariants.
- Match roster identity and forfeiture.
- Bomb objective transitions.
- Round participant elimination.
- Room membership and reservation rules.

Expected contract:

~~~text
Trusted facts + command
        |
        v
Check current state and invariants
        |
        v
Apply one valid transition (or reject)
        |
        v
Typed result / domain event
~~~

Rules:
- Inputs are source-neutral facts. A Domain rule should not need to know whether a fact came from a keyboard, RPC, test, replay, or another Runtime.
- The component that owns a state is the only normal writer of that state.
- Invalid commands return a clear failure/result; they must not partially mutate state.
- Emit typed results/events when another owner needs to react. Do not make consumers inspect private mutable fields.
- Keep Domain deterministic and testable where practical.
- Do not put PeerId, RPC, InputMap, SceneTree, UI, file paths, or database-specific types into a pure Domain model.

A Domain may use collections or timer values in RAM. That does not change its classification.

### 3.2 Application / Runtime

An Application Runtime coordinates a complete use case or sequence of rules.

Examples:
- PlayerRuntime stores the latest validated movement intent and ticks Player use cases.
- MatchRuntime consumes one sequential RoundResult, updates score, advances played-round count, and determines Match completion.
- BombObjectiveRuntime advances one Bomb state machine.
- BombRoundRuntime enforces ordering between elimination, plant/defuse, fuse, and the unplanted Round clock.

Rules:
- Make workflow and ordering explicit.
- Give the Runtime a clear scope: one Player, one Match, one Round, or one operation.
- Receive facts and commands through methods; return results or raise typed events.
- If time matters, accept a delta/clock input or document the clock owner. Do not hide an unrelated global timer inside a rule.
- Make repeated, late, or out-of-order input behavior explicit.
- Compose Domain rules; do not duplicate their invariants.
- Prefer engine-independent C# when the workflow does not require Godot.

Application does not mean “a class that uses a database.” It means coordinating an application use case.

### 3.3 Inbound Adapter / Gateway

An inbound adapter translates an external request into an application command.

Examples:
- PlayerInputAdapter translates local input into Player intent.
- NetworkConnection translates ENet callbacks into connection lifecycle events.
- PlayerMovementNetwork, CombatNetwork, and BombNetwork receive network requests.
- BombWorldObject and BombSiteArea report physics-overlap facts to the Host-side coordinator.

Rules:
- Validate what belongs to the boundary: sender, connection, role binding, request sequence, epoch, round, payload shape, finite values, rate limits, and stale messages.
- Normalize external data into a small internal contract.
- Resolve untrusted peer identity into a trusted domain identity through the owning roster/registry.
- Do not trust client-supplied position, role, winner, overlap flag, or “inside site” assertion when the Host can derive it.
- Do not implement the full gameplay outcome in the RPC handler.
- Keep inbound and outbound contracts separate when their trust and failure rules differ.

### 3.4 Outbound Adapter

An outbound adapter converts an owned result/state snapshot into a protocol or external representation.

Examples:
- RoomReplication serializes Room snapshots and configuration payloads.
- PlayerHealth exposes a Godot-facing replicated property that projects authoritative Player health.
- BombNetwork broadcasts Host-created Bomb snapshots.
- MultiplayerSynchronizer handles authored replicated properties on the Player scene.

Rules:
- The source owner remains authoritative.
- A received replica is a projection, not permission to mutate authoritative state.
- Validate payloads and reject malformed/stale data before projecting them.
- Serialization is not persistence. A JSON payload sent over the network is not a saved record.

### 3.5 Lifecycle / Resource Owner

A Resource Owner is responsible for objects or external resources whose lifetime spans multiple calls.

Examples:
- NetworkConnection owns the local ENet peer, timers, connection state, and teardown.
- MatchAvatarManager owns Player Avatar creation, indexes, rebind, reset, and release.
- RoundController owns its Round timer wrapper and Match-scoped Round state.
- RoomLobby owns its Room child subsystems and Room session collections.

Rules:
- One clear owner per disposable resource.
- State who owns, borrows, and may mutate each dependency.
- Startup must handle partial failure and rollback.
- Shutdown rejects new work before releasing resources.
- Unsubscribe events/callbacks before the dependency they reference is destroyed.
- Cleanup should be safe when called more than once where the lifecycle can produce repeated stop paths.
- Registries are indexes for routing and lookup, not alternative owners of the underlying entity.

### 3.6 Presentation

Presentation consumes a state or result and turns it into visual, audio, UI, camera, or feedback output.

Examples:
- PlayerPresentation and PlayerVfx.
- PistolPresentation.
- Lobby controls and labels.
- Bomb sprite, label, and blink effect inside BombWorldObject.
- A future VisibilityRenderer.

Rules:
- Presentation reflects state; it does not decide state.
- Temporary animation/tween state may be local and disposable.
- A local visual prediction must be reconcilable with the authoritative result.
- Keep hit detection and gameplay geometry separate from tracers, flashes, and other effects.
- If a component both detects world facts and renders output, document the hybrid and split only when those responsibilities need independent lifetimes or tests.

### 3.7 Composition Root / Coordinator

A Composition Root creates objects, supplies dependencies, and connects events.

Examples:
- Main composes Room, Match, Round, Network, Combat, Avatar, and Bomb feature owners.
- PlayerController is the narrower composition root/facade inside the Player scene.
- VisionPrototypeComposition is the composition root for the proposed standalone Vision prototype.

Rules:
- Dependencies enter through explicit initialization or exported scene references.
- Cross-system routing is allowed; cross-system policy duplication is not.
- Do not let a composition root become the hidden owner of every child state.
- Do not introduce a global service locator or event bus to avoid explicit composition code.

## 4. The second axis: data lifetime and durability

Data lifetime is independent of responsibility type. Select the lifetime from the gameplay invariant, not from the convenience of the current container.

| Lifetime | Typical examples | Owner / reset boundary |
|---|---|---|
| **Input / tick** | Latest movement command, held-interact heartbeat, temporary shot request ID | Player Runtime or relevant network/input adapter; expire or clear quickly |
| **Entity / Avatar** | Health, alive/dead state, aim/equipment presentation, current owner binding | Player Domain and Player scene; persists while the Avatar exists |
| **Round** | Elimination state, Bomb carrier, plant/defuse progress, fuse, Round timer | RoundController or Bomb Round/Objective Runtime; reset at Round boundary |
| **Match** | Frozen roster, MatchPlayerId, team/slot, score, played-round count, forfeit | MatchRoster / MatchRuntime; release at Match end |
| **Room session** | Membership, role, ResumeToken, disconnected reservation, room configuration | RoomLobby and Room subsystems; release at Room/session end or expiry |
| **Process / transport** | ENet peer, reconnect timers, local camera ownership, input capture | NetworkConnection or corresponding local adapter; release on disconnect/tree exit |
| **Durable** | Match history, account progression, persistent settings | **Not currently implemented** in the reviewed repo |

Important distinctions:
- PeerId is a transport routing identity. It can change after reconnect.
- MatchPlayerId is stable only within a Match. It is not a database/account identifier.
- Team and Slot are frozen in the MatchRoster.
- ResumeToken belongs to Room reconnect/reservation behavior; it is not MatchPlayerId.
- MatchRuntime score exists only while the Match Runtime exists. MatchController copies a completed scoreboard into local fields for post-match presentation, but ResetSession clears it. This is not durable storage.
- Bomb objective state is scoped to a Round, not to the lifetime of the Player carrying it.
- A 30-second session reservation is still volatile. Duration alone does not make data persistent.

### 4.1 Hot state vs durable state

Use these terms for data, not as architectural system types.

**Hot state** is mutable working state required to run the current process/session/match/round. It is usually held in memory and owned by a Domain or Runtime.

**Durable state** must survive process termination or be recoverable later. It needs a persistence boundary, schema/version strategy, failure policy, and a clear authoritative writer.

Do not introduce a database because a system contains a Dictionary. Conversely, do not keep important results only in RAM when the product requirement says they must survive a crash or restart.

## 5. Authority and identity are a third independent axis

OnlineGame uses a Host-authoritative model. Authority must be explicit at the boundary where data enters and at the system that owns the state.

| Concern | Current owner / rule | Architectural consequence |
|---|---|---|
| Transport peer and connection | NetworkConnection / Multiplayer API | PeerId identifies the current network route, not durable Player identity |
| Room membership | Host RoomLobby / RoomMembership | Client requests are validated before membership changes |
| Match identity | Host MatchController / MatchRoster | MatchPlayerId is internal and Match-scoped; PeerId is a rebindable index |
| Avatar lifetime | Host MatchAvatarManager; clients own local replicated projections | No parallel Player registry or ad-hoc node deletion in feature systems |
| Player simulation and health | Host PlayerSimulationAdapter / PlayerRuntime / PlayerState | Clients submit intent; Host owns simulation and health transitions |
| Combat result | Host CombatNetwork / Pistol | Client prediction is presentation-only |
| Bomb objective and Round outcome | Host BombModeController / BombObjectiveRuntime / BombRoundRuntime | Clients send held/released intent; Host derives role, health, overlap, range, and result |
| Local view | Each peer's PlayerLocalViewAdapter | Camera ownership is local presentation, not gameplay authority |

Identity must be translated at the boundary. Do not pass PeerId deep into a rule that needs a stable Match participant. Do not invent a second Match identity in a feature subsystem.

## 6. Decision criteria: choosing an architecture

Run this decision sequence before creating folders, Nodes, interfaces, or managers.

### Step 1 — Name the one thing this system owns

Write one sentence: “This system is the authority for ______.”

Good:
- PlayerState is the authority for health and alive/dead invariants.
- MatchRuntime is the authority for score and Match completion.
- MatchAvatarManager is the authority for Avatar node lifetime and lookup indexes.
- BombObjectiveRuntime is the authority for Bomb phase and progress.

Bad:
- GameManager handles the game.
- PlayerService handles Player stuff.
- VisionManager finds players, reads maps, calculates visibility, and draws polygons.

If the sentence needs several unrelated verbs, split the responsibility or document why one owner must coordinate them.

### Step 2 — Ask what kind of decision/work it performs

| Question | Choose this pattern |
|---|---|
| Does it decide whether a gameplay/membership transition is legal? | Domain / Rule |
| Does it coordinate a multi-step use case, ordered ticks, timers, or several rule owners? | Application / Runtime |
| Does it receive Input, ENet/RPC, Godot physics, file, or another external API? | Inbound Adapter / Gateway |
| Does it serialize, replicate, or project an owned result outward? | Outbound Adapter |
| Does it create, register, suspend, rebind, reset, or dispose long-lived objects/resources? | Lifecycle / Resource Owner |
| Does it only draw, animate, play audio, update HUD, or choose a local camera? | Presentation |
| Does it only connect existing components and route public contracts? | Composition Root / Coordinator |
| Must information survive process termination? | Add a Persistence boundary; do not put storage into Domain rules |

A subsystem can contain more than one pattern. Still identify one owner for each state/resource and make boundaries explicit.

### Step 3 — Define state and lifetime

For every mutable field, answer:
- Who is the only normal writer?
- Who may read it?
- Which identity keys it?
- When is it created?
- Which event ends or resets it?
- Can it be reconstructed from another authoritative source?
- Must it survive a crash/restart?

A field with no clear owner is an architecture defect waiting to happen. Two independently writable copies of the same gameplay fact are usually a bug waiting to happen.

### Step 4 — Define authority and trust

- Is the caller local, remote, Host, or an engine callback?
- What can the caller lie about?
- Which facts can the Host derive itself?
- Which sender/identity/epoch/round checks are required?
- Is the output authoritative state, a replica, a prediction, or presentation only?

### Step 5 — Define dependencies and failure behavior

- Which dependencies are owned and which are borrowed?
- When are they valid?
- What happens if initialization fails halfway?
- What happens if a callback arrives late, twice, or after shutdown?
- Can reconnect or scene reload produce the same event again?
- Is cleanup idempotent?
- What must be tested in a separate process or manually?

### Step 6 — Choose the smallest useful structure

Prefer:
- Plain C# for deterministic rules/workflows that do not need scene-tree lifetime.
- Godot Nodes for components that genuinely need engine callbacks, signals, scene resources, physics, replication, or editor configuration.
- Resources for reusable authored configuration/profile data.
- Explicit initialization and direct method calls for commands; signals/events for completed notifications.

Do not add:
- A base class just because two systems both have Tick().
- A generic Manager that owns unrelated features.
- An interface with only one trivial implementation and no meaningful boundary.
- A node for every helper method.
- A global event bus or service locator to avoid explicit dependency wiring.
- A persistence framework before a persistence requirement exists.

### 6.1 When should similar systems share a design?

Use the same **pattern** when they share:
- The same kind of authority (rule owner, workflow coordinator, gateway, resource owner, or presenter).
- Similar state ownership and lifetime.
- Similar failure and ordering requirements.
- Similar external dependencies and test boundaries.

Do not force the same **implementation** when:
- One is per-Avatar and another is per-Round.
- One owns a Godot node/peer/timer and the other is a stateless calculation.
- One is Host-authoritative and the other is local-only presentation.
- Their failure modes or update frequencies differ.

The goal is consistent boundaries, not identical class trees.

## 7. Standard design blueprints

These are reusable templates, not required class names or mandatory folder layouts.

### 7.1 Rule / Domain component

~~~text
Inputs:
  - validated command
  - trusted, source-neutral facts
  - current owned state

Process:
  - validate preconditions and invariants
  - apply one atomic transition
  - do not call external systems

Outputs:
  - typed success/rejection result
  - typed event when another owner must react
  - updated state exposed read-only

Forbidden dependencies:
  - Godot scene tree, InputMap, RPC, PeerId, UI, persistence technology
~~~

Acceptance:
- Deterministic unit tests cover valid transition, invalid transition, duplicate command, boundary values, and state invariants.
- Tests prove no mutation occurs on rejection.
- No second component writes the same state.

### 7.2 Application / Runtime component

~~~text
Inputs:
  - use-case command or simulation facts
  - explicit time delta / clock input when time matters
  - dependencies on Domain owners or ports

Process:
  - run operations in a documented order
  - coordinate state owners
  - commit one result or reject stale/late work
  - handle cancellation and terminal state

Outputs:
  - typed result / event
  - read-only current snapshot where required

Forbidden dependencies:
  - direct device input
  - raw RPC sender lookup
  - presentation nodes
  - concrete database client
~~~

Acceptance:
- Unit tests cover step ordering, event boundaries, exact-deadline ties, repeated calls, and terminal behavior.
- Time is controllable in tests.
- A completed Runtime cannot overwrite its result with a late event.

### 7.3 Inbound Gateway / Adapter

~~~text
External event (Input / RPC / physics callback)
        |
        v
Validate source, authority, identity, epoch, payload, rate
        |
        v
Normalize into an internal command or trusted facts
        |
        v
Call the owning Runtime / Domain
        |
        v
Return or publish the result through an explicit contract
~~~

Acceptance:
- Wrong peer, disconnected owner, wrong phase, stale epoch/round, malformed payload, and rate abuse are rejected at the boundary.
- Client input communicates intent, not a claimed authoritative outcome.
- Gateway tests do not need to duplicate every Domain rule test.

### 7.4 Lifecycle / Resource Owner

~~~text
Initialize dependencies
        |
        v
Acquire/create resources transactionally
        |
        v
Register owned identities and subscriptions
        |
        v
Active use
        |
        v
Stop new work -> invalidate callbacks -> unregister -> release
~~~

Acceptance:
- One owner is named for every created node, peer, timer, subscription, task, registry entry, and temporary resource.
- Partial startup rolls back only resources created by that attempt.
- Repeated cleanup is safe where repeated shutdown can happen.
- Tests check stale lookup removal and no late callback into released resources.

### 7.5 Presentation component

~~~text
Authoritative snapshot / local presentation state
        |
        v
Map values to visual, audio, UI, or camera properties
        |
        v
Temporary effects with explicit start/stop/reset
~~~

Acceptance:
- Presentation can refresh from a snapshot without mutating gameplay truth.
- Prediction can be confirmed or rejected.
- Temporary effects and subscriptions stop when their owner exits.
- Hit detection and gameplay outcomes do not depend on presentation geometry.

### 7.6 Composition Root

~~~text
Resolve scene-owned dependencies
        |
        v
Construct / initialize feature owners
        |
        v
Connect explicit public events and command routes
        |
        v
Delegate behavior to the owner of each responsibility
~~~

Acceptance:
- No gameplay invariant is implemented only in the root.
- No child discovers unrelated dependencies through global searches or arbitrary scene paths.
- The root can be read as a dependency map.
- The root asks each owner to clean up its own resources.

### 7.7 Optional Persistence boundary

No persistence implementation is currently present. When a real product requirement is accepted, use a separate flow:

~~~text
Completed Match / Round result
        |
        v
Recorder builds an immutable record
        |
        v
Storage contract (for example, IMatchResultStore)
        |
        v
Persistence adapter (file / SQLite / remote service)
~~~

Rules:
- Persist immutable records or explicit snapshots, not a live mutable Runtime object.
- Domain and Application rules must not know whether the record is stored in JSON, SQLite, or a remote backend.
- Decide whether to record per Round or only at Match completion from the loss/recovery requirement.
- Define schema version, duplicate/idempotency key, retry, failure handling, and whether saving blocks gameplay.
- If the process can crash after a result but before a final write, decide whether checkpointing or another durable commit is necessary.
- Network snapshot serialization is not saving. RoomReplication JSON payloads are transport data, not durable storage.

## 8. Current repository architecture map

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

### 8.1 Composition and cross-system coordination

**Main** may connect Room, Match, Round, Avatar, Combat, Network, and Bomb events. It must remain a composition/routing layer. Put a rule in the owner that can test and explain that rule, not in Main just because Main can see every node.

**PlayerController** is a narrower composition root. It joins Player Domain/Application objects to scene-owned adapters and exposes an actor facade. It does not own Match identity or Avatar lifetime.

**RoomLobby** is more hybrid than the Player subsystem: it coordinates Room children and owns Lobby presentation, and it also forms the Room network boundary. The Room child objects isolate membership, configuration, lifecycle, and serialization rules. Avoid adding unrelated Match/Player gameplay policy to RoomLobby.

**RoundController** coordinates Godot phase/timer callbacks and Host Round behavior. Its pure helpers keep deterministic rules testable. Do not create a second generic Round framework unless a second mode demonstrates the need.

## 9. System inventory with evidence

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

## 10. Important end-to-end data flows

### 10.1 Movement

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

### 10.2 Damage and elimination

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

### 10.3 Bomb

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

### 10.4 Room, Match, Avatar startup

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

## 11. Current architecture observations and debt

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

### 11.1 Documentation consistency warning

The reviewed main code is newer than some status text:

- PROJECT-STATUS still says Bomb gameplay is not implemented and is marked reviewed on 2026-12-22. That snapshot predates PR #54 and must not be used as current Bomb implementation truth without refresh.
- FEATURE-CATALOG has capability lifecycle entries, but its Bomb rows were not refreshed by the PR #54 merge because the PR intentionally removed the overlapping catalog edit before integration. Treat the catalog as a product inventory requiring a status update, not proof that Bomb code is absent.
- PLAYER-ARCHITECTURE remains useful for Player boundaries, but its metadata header should be refreshed when its tracking/status details are next maintained.

This map does not silently rewrite those canonical documents. It records the discrepancy so the next documentation pass can reconcile each document according to its ownership.

## 12. New-system design record template

Copy this into an Issue or implementation brief whenever a non-trivial subsystem is proposed.

### System identity
- **Name / feature ID:**
- **Player or developer outcome:**
- **Primary responsibility (one sentence):**
- **Responsibility type(s):** Domain / Application / Inbound Adapter / Outbound Adapter / Resource Owner / Presentation / Composition / Persistence
- **Non-goals:**

### State and lifetime
- **Authoritative state owned:**
- **Read-only inputs / borrowed state:**
- **Identity key:**
- **Lifetime:** tick / entity / Round / Match / Room session / process / durable
- **Creation point / runtime owner:**
- **Reset and disposal event:**
- **Must survive process restart?** Yes / No, with reason
- **Can it be rebuilt from another owner?**

### Contracts and authority
- **Commands / input facts:**
- **Who validates transport/source identity:**
- **Public methods / events / snapshots:**
- **Who may mutate the state:**
- **Which facts are trusted vs derived:**
- **Stale, duplicate, reordered, or late input behavior:**

### Dependencies and lifecycle
- **Dependencies owned:**
- **Dependencies borrowed:**
- **Initialization order / readiness condition:**
- **Partial-start failure and rollback:**
- **Shutdown and cleanup behavior:**
- **Repeated Start/Stop/Cleanup behavior:**
- **Callback/subscription/timer/task ownership:**

### Verification
- **Domain unit tests:**
- **Application ordering/boundary tests:**
- **Adapter/authority tests:**
- **Lifecycle/resource tests:**
- **Multi-process tests required:**
- **Manual visual/gameplay/network acceptance:**
- **Exact evidence and commit SHA:**
- **Known unverified assumptions:**

### Architecture decision
- **Chosen design:**
- **Alternative considered:**
- **Why the chosen option wins:**
- **Cost / risk / migration path:**
- **What evidence would make us revisit this decision:**

## 13. Pull-request architecture review checklist

A PR that adds or changes a subsystem should answer these questions proportionally to risk.

- [ ] One clear owner is named for every mutable gameplay state.
- [ ] One clear owner is named for every disposable node, peer, timer, task, subscription, and registry entry.
- [ ] Domain rules receive trusted source-neutral facts and do not depend on Godot/network/persistence unnecessarily.
- [ ] Application ordering and clock ownership are explicit.
- [ ] Inbound gateways validate sender, identity, phase, epoch, sequence, payload, and rate where relevant.
- [ ] Client intent is not confused with authoritative state or outcome.
- [ ] Replicated snapshots are projections, not second writable sources of truth.
- [ ] Presentation does not decide gameplay.
- [ ] Composition roots wire systems without duplicating their rules.
- [ ] State lifetime and reset boundary are explicit.
- [ ] Failure, partial startup, late callbacks, duplicate input, reconnect, and shutdown are covered where applicable.
- [ ] Tests prove the changed boundary; CI and manual acceptance are reported separately.
- [ ] Resource paths, UIDs, scene contracts, and public/network contracts are preserved or migrated deliberately.
- [ ] No abstraction, event bus, database, or framework was added without an evidenced need.

## 14. How to maintain this map

- Update the **system inventory** when ownership, authority, lifetime, or dependency boundaries change.
- Update **evidence** when a feature moves from proposal to main, or when a test/acceptance boundary changes.
- Keep detailed per-system lifecycles in SYSTEM-LIFECYCLE or a focused domain document; this map is the index and decision guide, not a replacement for every subsystem design.
- Keep player-facing feature status in FEATURE-CATALOG. Do not duplicate the entire roadmap here.
- Record difficult-to-reverse decisions in docs/decisions as ADRs.
- When a system is removed, update its row rather than leaving a ghost architecture.
- Do not update a status to Verified from CI alone.
- Review this document when adding a new top-level runtime system or introducing persistent data.

### Canonical companion documents

- [AGENTS.md](../AGENTS.md): AI entry point and required boundaries.
- [SYSTEM-LIFECYCLE.md](SYSTEM-LIFECYCLE.md): ownership, startup/shutdown, dependencies, callbacks, and failure handling.
- [PLAYER-ARCHITECTURE.md](PLAYER-ARCHITECTURE.md): concrete Player Domain/Application/Adapter design.
- [NETWORKING.md](NETWORKING.md): Host/Client authority, identity, replication, and manual network procedures.
- [GODOT-DEVELOPMENT.md](GODOT-DEVELOPMENT.md): Godot/C# structure and engine-specific conventions.
- [GODOT-TESTING.md](GODOT-TESTING.md): test types and manual acceptance boundaries.
- [QUALITY-GATES.md](QUALITY-GATES.md): evidence and completion gates.
- [FEATURE-CATALOG.md](FEATURE-CATALOG.md): product capability IDs and feature status.
- [WORKFLOW.md](WORKFLOW.md): task level, approval, implementation, and verification procedure.
