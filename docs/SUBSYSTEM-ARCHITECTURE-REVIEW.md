# Subsystem Architecture Review

**Purpose:** shared method and index for the subsystem-by-subsystem architecture review. This is a review framework, not a target architecture or an authorization to refactor code. The cross-system findings and priority register are tracked in [ARCHITECTURE-AUDIT-MATRIX.md](ARCHITECTURE-AUDIT-MATRIX.md).
**Baseline at start of current refactor:** `main` at `7a9ef2a2e6d909cb3751fa8402e7154d4fc5e8ac` (2026-12-30, PRs #111 and #114 merged).
**Room implementation:** PR #110 integrates the Room UI/Network split and explicit Player/Match/Spectator integration controllers.
**Detailed current Player analysis:** [CHARACTER-ARCHITECTURE.md](CHARACTER-ARCHITECTURE.md).

## 1. What this review is trying to separate

OnlineGame has Godot Nodes, plain C# state/runtime objects, Resources, replicated properties and UI. A Node in the scene tree is not automatically the owner of every rule associated with the thing it displays. Conversely, a plain C# object is not automatically the right owner for physics or world interaction.

For each subsystem, identify these roles separately. A subsystem may combine a few roles when that is cohesive; this list is a way to inspect ownership, not a requirement to create one class per row.

| Role | Meaning | Typical responsibility |
|---|---|---|
| Identity | Which participant or instance is this, and for which lifetime? | Stable IDs, membership, ownership and identity mapping |
| Definition / content data | What type of thing is authored? | Immutable or authored configuration such as item IDs, tuning and resource references |
| Domain state | Which facts and invariants are authoritative? | Health, quantity, objective phase, score or wallet balance |
| Runtime / application logic | Which use cases and transitions operate on that state? | Validation, calculations, cooldowns, commands and ordered workflows |
| World actor / physical object | Which object exists in the scene and participates in the world? | Transform, collision, physics queries, pickup detection and spatial lifetime |
| Presentation / view | How is state shown to a local or remote observer? | Sprite/mesh, animation, VFX, audio, camera, labels and HUD projections |
| Transport / replication | How do requests and projections cross process boundaries? | RPC, sender authentication, snapshots, synchronizers and recipient filtering |
| Composition / coordination | Who wires owners together for a workflow? | Scene composition, lifecycle sequencing and explicit cross-system routing |

### The distinctions that must remain explicit

- **Definition is not an instance.** A Resource describing a weapon type must not become the mutable magazine/cooldown/ownership state of every copy of that weapon.
- **An inventory entry is not necessarily a world object.** A carried item can exist as data/runtime state without a pickup Node. A dropped item needs a world representation with its own spatial lifecycle.
- **A world object is not automatically the rule owner.** An Area2D detecting overlap can report a pickup candidate; the authoritative inventory/objective owner decides whether the transition is valid.
- **Presentation is a projection.** Hiding a sprite, disabling a camera or changing a HUD label must not silently mutate authoritative gameplay state.
- **Stable identity is not a network route.** MatchPlayerId, PeerId, item type ID and item instance ID answer different questions and must not be substituted for one another.
- **Replication is not ownership.** A replicated field is a view of state. Its canonical owner still decides who may mutate it and how it changes.

## 2. Dependency and authority rules

1. Every mutable fact has one canonical owner. Other systems may query it or receive a projection, but should not maintain a competing copy that can independently decide outcomes.
2. A system should depend on the narrow capability it needs, not on the entire scene tree or unrelated feature controllers.
3. Domain rules should not import Godot, ENet, InputMap, UI, Match or Room merely to receive data. Adapters translate engine/network facts into the owning system contract.
4. World actors may own world-space concerns such as transform and collision. They call into the appropriate rule owner rather than duplicating its eligibility or outcome rules.
5. A remote client submits intent. The Host authenticates the sender, resolves the current identity and validates against authoritative state before applying a gameplay change.
6. Intent submitted, command accepted/rejected and state changed are different events. A request event is not evidence that an action succeeded.
7. Cross-system workflows belong at an explicit composition boundary. Do not add a global EventBus, generic manager or mega-interface to avoid drawing the real dependency.
8. Ownership, startup/shutdown and cleanup must be documented alongside data flow. A correct method call can still be wrong if it arrives after its owner has ended.

## 3. Review template for each subsystem

Each detailed subsystem document should answer the following questions from current source, scene, Resources, tests and existing decisions:

| Area | Questions to answer |
|---|---|
| Purpose and boundary | What behavior belongs here? What is explicitly outside the subsystem? |
| Identity and lifetime | What identifies the logical entity/instance? Is the ID stable across reconnect, round reset, drop/pickup or scene replacement? Who allocates and releases it? |
| Canonical state | Which facts are owned here? Which fields are merely projections or cached lookup data? |
| Logic vs world object | Which rules can run without a Node? Which operations truly require Transform2D, physics, collision, SceneTree or an authored scene? |
| Presentation | Which visuals/UI/camera/audio are read-only projections? What can be hidden or replaced without changing gameplay? |
| Public contract | What commands, queries, results and notifications cross the boundary? Which are intent versus confirmed outcome? |
| Dependencies | Which systems call this subsystem, what facts do they need, and which dependencies are forbidden? Classify each edge as direct call, workflow, data contract or projection. |
| Authority | Which process may create/mutate/release state? Where are sender identity and permissions validated? |
| Lifecycle | What happens on create, ready, active, reset, round end, reconnect, scene exit and full teardown? Who owns subscriptions, timers, nodes and registries? |
| Failure and idempotency | What happens on invalid input, partial initialization, duplicate requests, stale callbacks and missing dependencies? |
| Verification | Which deterministic tests, Godot integration tests, multi-process tests and manual acceptance cases prove each boundary? What remains unverified? |

## 4. Required output format

For each subsystem, produce:

1. **As-built map:** current classes, scenes, Resources, data/state ownership and lifecycle owners, with source paths.
2. **Logic/world/presentation split:** an explicit diagram showing what runs as plain logic, what exists as a world Node and what only displays or replicates it.
3. **Contract map:** commands, queries, results and events, including who validates each request.
4. **Consumer/dependency matrix:** direct consumers and the minimum capability each needs; also list dependencies that must not point inward.
5. **Findings:** evidence, consequence and risk. Mark structural concerns separately from demonstrated bugs.
6. **Target direction:** the smallest boundary improvement that solves an evidenced problem. Keep it a proposal until the owner approves code changes.
7. **Verification and open decisions:** exact tests/evidence, limitations and decisions that still belong to the owner.

Use these labels consistently:
- **As-built:** verified in integrated source/scene/test at the stated baseline.
- **Approved rule:** explicitly accepted gameplay or architecture decision.
- **Proposal:** a possible improvement, not implemented or approved.
- **Open decision:** unresolved and must not be filled in by assumption.
- **Unverified:** not proven by the available automated or manual evidence.

## 5. Review order

The order below is the requested review sequence. It is an analysis order, not a claim that every subsystem must directly depend on the previous one.

| Order | Subsystem | Main boundary to inspect | Status |
|---:|---|---|---|
| 1 | Player | Logical Player state/runtime vs in-world Character, movement/damage capabilities, identity boundary and visual/physics adapters | Documented in [CHARACTER-ARCHITECTURE.md](CHARACTER-ARCHITECTURE.md); findings remain proposals unless separately approved |
| 2 | Item | Definition/content data vs per-instance runtime behavior vs world pickup/drop representation and presentation | Documented in [ITEM-ARCHITECTURE.md](ITEM-ARCHITECTURE.md); detailed Inventory boundary cross-linked below |
| 3 | Inventory | Carried instance membership, shared capacity, stacks, selection and transitions between carried/world states | Documented in [INVENTORY-ARCHITECTURE.md](INVENTORY-ARCHITECTURE.md); future transfer/replication features remain unimplemented |
| 4 | Match | Stable Match identity, roster, result/score, economy and relationship to Character/Room/Round | Documented in [MATCH-ARCHITECTURE.md](MATCH-ARCHITECTURE.md); client score projection, Character event-relay coupling and the legacy result-overload contract remain noted |
| 5 | Room | Participant admission, role/slot configuration, reservation/reconnect and Room snapshot/UI projection | [ROOM-ARCHITECTURE.md](ROOM-ARCHITECTURE.md) documents the integrated RoomLobbyView/RoomLobbyNetwork adapters and Player/Match/Spectator integration controllers; RoundCount remains unused by Match runtime; Client membership is a snapshot read model, not reservation authority |
| 6 | Mode (including Bomb) | Mode-specific objectives, world objects, rule runtimes and ordered Round-result integration | Documented in [MODE-ARCHITECTURE.md](MODE-ARCHITECTURE.md); duplicate Match-active notifications no longer clear Bomb snapshot watermarks after PR #109; dedicated two-process Bomb RPC acceptance remains open |
| 7 | Network | Transport/session lifecycle vs feature RPC boundaries, authentication, replication and recipient projections | Documented in [NETWORK-ARCHITECTURE.md](NETWORK-ARCHITECTURE.md); Inventory epoch reset and Combat per-PeerId cleanup were resolved by PR #109; Client-originated Combat and full Bomb RPC process coverage remain open |

RoundController and Round state will be traced where Match and Mode cross them. They remain distinct owners in the as-built architecture; this sequence does not merge Round into Match or Mode.

### Cross-subsystem pattern confirmed

- **Logical state/rules:** CharacterState/Runtime, RoomMembership/Configuration/Lifecycle, MatchRoster/Runtime/Economy, RoundController and concrete IRoundMode implementations own their respective facts. Round owns only the shared Round lifecycle/result commit; BombMode owns Bomb rules/outcome and BombEntity owns objective state/timers. A UI or world Node is not the canonical owner merely because it displays them.
- **World actors:** CharacterController is the Character actor facade; MatchCharacterManager owns its SceneTree lifetime. BombWorldObject and BombSiteArea report world facts and render projections; BombEntity owns the objective while BombMode evaluates actor/map eligibility. Room has no world actor.
- **Presentation and replication:** RoomSnapshot, Player MultiplayerSynchronizer fields, Round phase, Bomb snapshot and private wallet updates are different projections with different authority/recipient rules. None is a complete replicated game state.
- **Composition:** Main is the application composition/routing root. The integrated Room refactor gives UI, outgoing Network work and Room-to-feature integration explicit owners while retaining RoomLobby's facade and existing RPC endpoints. These controllers do not own canonical Room/Match/Character/Round state. No global EventBus, generic NetworkManager or universal coordinator is needed.
- **Current highest-value follow-up:** Main UI/HUD responsibility cleanup (Phase 4) remains the next scoped review. `IRoundMode` is the shared lifecycle/result boundary; feature-specific commands and Network adapters remain inside each concrete Mode. Bomb's held-Interact timestamp state has a narrow owner in `BombInteractionInputBuffer` within BombMode. The separate-process Bomb RPC acceptance gap remains open.

## 6. Scope and change control

- This review documents the integrated implementation. Unmerged branches, issues and design notes are evidence of proposals or intent, not proof of runtime behavior.
- A finding does not automatically authorize extraction, interface creation, scene restructuring, RPC changes or gameplay changes.
- Before a code change that changes ownership, public contracts, scene composition, replication, network protocol or lifecycle, follow [WORKFLOW.md](WORKFLOW.md) and obtain owner approval.
- Prefer documenting a real mismatch over designing a generic framework for hypothetical future features.
- Update the detailed subsystem document and [DEPENDENCY-MATRIX.md](DEPENDENCY-MATRIX.md) when verified implementation changes owners or dependency edges.

## 7. Related references

- [ARCHITECTURE-MAP.md](ARCHITECTURE-MAP.md): current cross-subsystem ownership and runtime flows.
- [CHARACTER-ARCHITECTURE.md](CHARACTER-ARCHITECTURE.md): Character Domain/Application, world Character and actor contracts.
- [ITEM-ARCHITECTURE.md](ITEM-ARCHITECTURE.md): definitions, item runtime, presentation and world representation.
- [INVENTORY-ARCHITECTURE.md](INVENTORY-ARCHITECTURE.md): carried entries, shared capacity, stacks, selection and transfer boundary.
- [MATCH-ARCHITECTURE.md](MATCH-ARCHITECTURE.md): Match identity, roster, scoring, Economy and Match lifecycle.
- [ROOM-ARCHITECTURE.md](ROOM-ARCHITECTURE.md): Room membership, role/slot, reconnect reservation, snapshot and Lobby UI boundary.
- [MODE-ARCHITECTURE.md](MODE-ARCHITECTURE.md): Bomb Mode rules/runtime, Bomb world object, site geometry, Round-result and network projection.
- [DEPENDENCY-MATRIX.md](DEPENDENCY-MATRIX.md): foundation prerequisites and feature consumers.
- [SYSTEM-LIFECYCLE.md](SYSTEM-LIFECYCLE.md): lifecycle, subscriptions, cleanup and failure handling.
- [NETWORKING.md](NETWORKING.md): current network behavior and multiplayer acceptance limits.
- [WORKFLOW.md](WORKFLOW.md): approval, branch, implementation and verification process.