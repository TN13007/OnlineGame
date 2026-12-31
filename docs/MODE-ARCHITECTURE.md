# Mode Architecture — Bomb

**Baseline at start of this refactor:** `main` at `7a9ef2a2e6d909cb3751fa8402e7154d4fc5e8ac` (2026-12-30; PRs #111 and #114 are integrated).
**Status:** as-built analysis of the only integrated mode, Bomb. This is not a generic mode framework design and does not authorize gameplay, scene or network changes.
**Related:** [MATCH-ARCHITECTURE.md](MATCH-ARCHITECTURE.md), [ROOM-ARCHITECTURE.md](ROOM-ARCHITECTURE.md), [CHARACTER-ARCHITECTURE.md](CHARACTER-ARCHITECTURE.md), [ITEM-ARCHITECTURE.md](ITEM-ARCHITECTURE.md), [INVENTORY-ARCHITECTURE.md](INVENTORY-ARCHITECTURE.md), [ROUND lifecycle](SYSTEM-LIFECYCLE.md), [NETWORKING.md](NETWORKING.md).

## 1. A Mode is a rules/workflow subsystem, not a world actor

A game Mode defines its own objective rules, objective state transitions, mode-specific outcome ordering and the map facts required to evaluate those rules. It is not a Player, a Match, a Round phase controller or a single physical object placed in the map.

In the integrated project, Bomb Mode is described through five responsibility layers:

| Category | Current owner | Responsibility |
|---|---|---|
| Domain / rules | `BombModeRuleset`, `BombObjectiveRules`, `BombObjectiveState`, `BombRoundOutcomeEvaluator` | Authored objective policy, canonical objective state and deterministic terminal outcome evaluation |
| Application / Host orchestration | `BombObjectiveRuntime`, `BombRoundRuntime`, `BombModeController`, `BombInteractionInputBuffer` | Objective use cases, ordered Round workflow, trusted Host integration and held-input timestamp state; plain C# collaborators are not Godot Nodes |
| World | `BombSiteArea`, `BombWorldObject`, map scene | Authored geometry, collision candidates, world position and presentation projection |
| Network | `BombNetwork`, `BombModeSnapshot` | Sender/epoch/Round validation, packet rate limiting and Host-produced snapshot transport |
| Composition | `Main` | Supplies dependencies and sequences Match/Room/Round integration without owning Bomb rules |

`BombInteractionInputBuffer` is the narrow Application state helper: it stores only the last Host-accepted held timestamp per MatchPlayerId. The owner supplies monotonic time and the timeout. It has no authorization, PeerId, Godot, World or objective-rule dependency. `BombModeController` owns its lifecycle.

These are responsibility layers, not a requirement to add a Node or interface for each row. Bomb does not own Match score, Player HP/alive state, Match identity, Room participants, Inventory capacity, wallet balance or the global Round lifecycle. It consumes contracts from those owners.

## 2. Current world composition

```text
Main : Node2D
├── TestArena : Node2D
│   ├── BombSpawnPoint : Marker2D
│   ├── BombSites : Node2D
│   │   ├── SiteA : BombSiteArea (Area2D + CollisionShape2D)
│   │   └── SiteB : BombSiteArea (Area2D + CollisionShape2D)
│   ├── BombWorldObject : BombWorldObject (Node2D)
│   │   ├── Sprite : Sprite2D
│   │   ├── Status : Label
│   │   ├── PickupArea : Area2D
│   │   └── DefuseArea : Area2D
│   └── SpawnedCharacters : Node2D
├── MatchController
├── MatchCharacterManager
├── RoundController
├── BombModeController
└── BombNetwork
```

`TestArena` owns the authored physical map setup: the Bomb spawn Marker2D, site Area2D shapes and one BombWorldObject scene. The BombWorldObject is present in the map scene on every peer. The Mode does not instantiate a new Bomb Node every time a Round begins; it resets/repositions the existing world object through snapshots.

The world object’s current authored pickup radius is 28 units; its defuse range Area radius is 80 units. Site geometry is provided by the map’s `BombSiteArea.SiteShape`. These are physical overlap contracts, separate from the duration values in BombObjectiveRules.

The world representation is not the objective truth. If a Sprite is hidden, a label changes or a Client Area2D is not monitoring, that does not change the canonical Bomb phase or carrier.

## 3. Pure logic and state ownership

### BombModeRuleset and BombObjectiveRules

`BombModeRuleset` composes one frozen `MatchRuleset` with one Bomb-only `BombObjectiveRules`. It validates `GameModeId == "bomb"`. MatchController receives only the shared MatchRules; BombModeController receives the Bomb rules.

Current default objective tuning is:

| Rule | Default |
|---|---:|
| Plant duration | 3 seconds |
| Defuse duration | 5 seconds |
| Fuse duration | 40 seconds |

`BombModeRuleset.CreatePreset` currently creates the first Bomb preset: one life, no respawn/revive, first Team to 7 points, one point per win, zero per draw, role/side rotation every three played Rounds, 20-second Prepare, configured Combat duration and 2-second Result. The Room supplies Combat duration. `Main` currently supplies the literal `test_arena`, rather than resolving a dynamic map catalog.

### BombObjectiveState and BombObjectiveRuntime

`BombObjectiveState` is plain C# and is the canonical objective state for the active Round. It owns:
- `Phase`: Inactive → Dropped → Carried → Planting → Planted → Defusing → Defused/Detonated (with cancellation back to Carried or Planted);
- `CarrierMatchPlayerId` and `ActiveInteractorMatchPlayerId`;
- last authoritative Bomb world position;
- plant/defuse progress, fuse remaining and successful-plant count.

`BombObjectiveRuntime` owns transitions and objective timing. Its public operations include spawn, pickup, drop, notify participant unavailable, tick objective interactions and reset for Round. It has no `Node`, collision, PeerId, Inventory, RPC or rendering dependency.

The runtime accepts `BombActorSnapshot` values rather than CharacterController nodes. The snapshot provides stable MatchPlayerId, CombatRole, alive/connected state, world position, stationary status, site/near-Bomb geometry and Interact-held state. The engine adapter is responsible for building trustworthy snapshots from Host-owned objects.

Important ownership rules:
- Pickup requires a valid MatchPlayer identity, Attacker role, alive and connected. Geometric overlap is detected outside the runtime; runtime still validates role/life/connection.
- Plant requires that the actor is the current carrier, Attacker, alive/connected, stationary, within a Bomb site and holding Interact for the configured duration.
- Defuse requires Defender, alive/connected, inside the defuse area and holding Interact for the configured duration.
- Plant/defuse progress cancels when the required facts stop being true. A disconnected/dead carrier drops the objective at its last Host-authoritative position; an unavailable active defuser cancels defuse.
- Bomb objective identity is MatchPlayerId, not PeerId or Player Node reference. PeerId is derived only when creating a client-facing snapshot.

### BombRoundOutcomeEvaluator and BombRoundRuntime

`BombRoundOutcomeEvaluator` resolves typed facts into a `RoundResult`. `BombRoundRuntime` owns one Bomb Combat clock and the exact order in which viability, objective updates, fuse and Round timeout are evaluated.

Current outcome ordering:

1. At the beginning of each Host simulation step, inspect whether Bomb was already planted at step start and ask RoundController whether each Team can continue.
2. **Before plant:** if neither Team can continue, return Draw; if only one cannot continue, the other Team wins. These viability outcomes take priority over the objective/timer fact later in the same tick.
3. **After plant:** Attacker survival is no longer required. If no Defender can continue, Attacker wins because the Bomb cannot be defused. Otherwise the Bomb continues; Defuse wins for Defender, detonation wins for Attacker.
4. If Bomb is not planted after objective processing, decrement the Bomb Round clock. If it expires, Defender wins.
5. A plant that completes on the clock boundary changes the active clock before timeout processing; defuse is evaluated before a same-step fuse expiry according to the current runtime/test contract.

The result is stored once inside BombRoundRuntime and returned to BombModeController. The mode then calls `RoundController.TryCommitRoundResult`; it does not directly mutate Match score.

## 4. Mode controller: Host adapter and workflow boundary

`BombModeController : Node` is the Godot adapter. It receives `MatchController`, `RoundController`, `MatchCharacterManager`, map BombSiteArea nodes, the spawn Marker2D and the BombWorldObject. It owns the active objective/round runtime instances and composes `BombInteractionInputBuffer` for short-lived Host-accepted Interact-held timestamps keyed by MatchPlayerId.

Its key responsibilities are:
- Validate that the current map has one BombSpawnPoint reference and at least one unique, valid BombSiteArea with a non-empty SiteId and SiteShape.
- Start/reset the objective runtime when Round phases change: Prepare resets; Combat constructs a new BombObjectiveRuntime and BombRoundRuntime; Result stops Host physics and publishes a terminal/inactive presentation; Inactive resets the session.
- Build trusted `BombActorSnapshot` values by iterating MatchRoster and looking up the associated Player Character through MatchCharacterManager.
- Query each Player’s world position, Velocity, alive/connected state, Match role, site overlap and defuse-area overlap. It also checks Forfeit and excludes missing/invalid Character mappings.
- Recheck Host/Match/Combat/Forfeit/Peer-binding eligibility before refreshing the Interact buffer. `BombInteractionInputBuffer` stores the timestamp and expires it on the Host tick using the configured 0.35-second default; `BombNetwork` separately retains its per-PeerId 15 ms packet rate limit.
- Choose the valid current carrier/defuser and tick the two pure runtimes on Host.
- On result, ask RoundController to commit exactly the next RoundResult. On snapshot, apply the projection locally and signal BombNetwork to broadcast it.
- Project Bomb carrier state back into CharacterInventory as a virtual Bomb entry. This is a one-way view of BombObjectiveRuntime state, not the objective owner.

The controller is a coordinator between Mode logic and the map/Player/Match/Round adapters. It is not itself the Domain rule source and it does not own Character lifetime.

## 5. Round boundary: Mode owns outcome ordering, Round owns Round lifecycle

Main enables `RoundController.SetCombatResolutionOwnedExternally(true)` while Match is active. Consequently:
- RoundController continues to own MatchPlayerId-keyed elimination state, phase transitions (Inactive/Prepare/Combat/Result), Prepare and Result timers, payout eligibility and acceptance of a sequential RoundResult.
- RoundController disables its generic Combat timeout and does not immediately resolve elimination from team viability while an external resolver is enabled.
- BombRoundRuntime owns the Bomb-specific Combat clock and outcome order. It reads `RoundController.CanTeamContinue(teamId)`; it does not calculate elimination from PeerId or a Client-reported HP value.
- BombModeController submits the resulting RoundResult to `RoundController.TryCommitRoundResult`. RoundController stops the phase timer, increments its completed-Round index, changes phase to Result and emits `RoundResultCommitted`.
- Main receives the committed result, commits Match score and then settles Economy using Round payout-eligible MatchPlayerIds.

The Mode does not replace RoundController, and RoundController does not interpret Bomb plant/defuse/fuse rules. Their integration seam is `CanTeamContinue` plus `TryCommitRoundResult`.

## 6. World object and site geometry are adapters, not rules

### BombWorldObject

`BombWorldObject : Node2D` is the physical/map representation. It owns Sprite2D, status Label, pickup/defuse Area2D nodes, Host-only overlap monitoring, pickup suppression-until-exit and planted-Bomb blink presentation.

- Host sets authority on the object. Only Host monitoring is enabled for pickup/defuse collision and only Host can raise pickup candidates from overlapping bodies.
- The object emits a raw `PickupCandidateDetected(Node2D)` signal. It does not decide if a body is a Player, Attacker, alive, connected, has an Inventory slot or owns the Match carrier identity; BombModeController validates those facts.
- On Client, the same object receives the Host snapshot and updates visibility, position, status text, fuse display and blink effect. Its Areas do not become an independent Client authority.
- The Bomb is visible in Carried/Dropped/Planting/Planted/Defusing phases. Defused, Detonated and Inactive phases hide the world representation.
- `DefuseArea` is monitored only while planted. `PickupArea` is monitored only while Dropped.

### BombSiteArea and map data

`BombSiteArea : Area2D` is an editor-authored geometry component with SiteId and Shape. It only answers whether a given PhysicsBody2D overlaps its site shape. It does not assign Attacker/Defender role, check Match phase or advance plant progress.

Map content owns site geometry and the spawn marker. BombModeController validates those authored references before allowing Match start and queries site overlap on Host. There is currently one integrated `test_arena` with Site A, Site B, BombSpawnPoint and one BombWorldObject. A generic map/mode content catalog is not yet implemented.

## 7. Inventory projection is not Bomb ownership

BombObjectiveRuntime owns `CarrierMatchPlayerId`. BombModeController applies the resulting snapshot to each CharacterInventory:
- when phase is Carried/Planting, only the Player mapped from `CarrierPeerId` receives the virtual `objective_bomb` entry;
- all other Players have the entry removed;
- the entry consumes one of the same four shared Inventory slots;
- pickup checks `CharacterInventory.HasFreeSlot` before committing the runtime pickup;
- drop/plant/defuse/round reset removes the entry when the next objective snapshot no longer reports the carrier.

The Bomb entry has no independent item-use runtime and does not control plant/defuse rules. A Client cannot create Bomb ownership by adding this entry locally. The Host objective runtime and Host snapshot remain canonical.

This is a specialized objective projection, not a general item pickup/drop implementation. It does not provide the generic world-to-Inventory instance transfer needed by firearm pickup or throwable lifecycle.

## 8. BombNetwork: request and projection boundary

Clients send only:
- Interact held/released state with Match epoch and Round index;
- Drop Bomb request with Match epoch and Round index.

They do not send authoritative position, role, MatchPlayerId, overlap facts, plant progress, defuse progress or RoundResult.

On Host, BombNetwork resolves sender PeerId into MatchPlayerId through MatchController, validates current Match epoch and current Bomb Round index, resolves the Player Character via MatchCharacterManager, checks connected/alive/current ownership and rate-limits held packets by PeerId. Release is always accepted to avoid a stale held key. BombModeController then rechecks Host/Match/Combat/Forfeit/Peer binding before refreshing `BombInteractionInputBuffer`; its timestamp expires on the Host physics tick after the configured heartbeat timeout.

Drop additionally checks that the Player is the objective carrier, has the projected Bomb entry, and has Bomb selected. BombModeController then validates Round phase and objective ownership before changing the objective runtime.

Host builds `BombModeSnapshot` from objective state. The snapshot carries RoundIndex, phase, Bomb world position, carrier/interactor **PeerIds**, progress and remaining clocks; MatchPlayerId does not cross the network boundary. Host broadcasts reliably. Clients reject older Match epochs and older Round snapshots before applying presentation.

BombNetwork owns the RPC boundary and stale snapshot filtering; it does not own Bomb state or decide the outcome. BombModeController does not implement network transport.

## 9. Cross-system events and authority flow

```text
Local input
  -> CharacterController Interact/Drop intent
  -> Main routing
  -> BombNetwork
       -> Host sender/epoch/Round validation
       -> MatchController resolves PeerId -> MatchPlayerId
       -> BombModeController rechecks Host/Match/Combat/Forfeit/Peer binding
       -> BombInteractionInputBuffer records held timestamp by MatchPlayerId
       -> BombModeController validates Drop request

Host World step
  -> BombWorldObject / BombSiteArea collision facts
  -> BombModeController builds BombActorSnapshot[]
  -> BombRoundRuntime
       -> BombRoundOutcomeEvaluator
       -> BombObjectiveRuntime
  -> RoundController.TryCommitRoundResult
       -> Main commits Match result and settles Economy

Bomb state projection
  -> BombModeSnapshot
       -> BombWorldObject visuals/Areas
       -> CharacterInventory virtual Bomb entry
       -> BombNetwork reliable snapshot
            -> Client BombWorldObject / local projection
```

Plant/defuse success is emitted with the actor MatchPlayerId captured before objective ownership/interactor fields are cleared. Main maps these trusted events to `MatchEconomyRuntime.TryRecordBombReward`. Mode does not know wallet prices or balances.

## 10. Findings and risks

| Finding | Evidence | Consequence | Direction to consider |
|---|---|---|---|
| Bomb logic and world actor are already separated | Pure C# Objective/Round runtimes; BombWorldObject only detects overlap and applies snapshots | Deterministic rules can be tested without running the full scene; the world adapter is not the outcome source | Preserve this division for new mode objectives; do not move plant/defuse timing into BombWorldObject |
| Interact heartbeat state has a narrow testable owner | `BombInteractionInputBuffer` stores only MatchPlayerId/timestamp; Host validation stays in BombNetwork/BombModeController | Refresh, release/removal, timeout and reset can be tested without the full Mode scene | Keep the buffer narrow; do not move authorization or objective rules into it |
| BombModeController still depends on several concrete Godot adapters | It receives CharacterController through MatchCharacterManager and reads Player position/velocity/alive/connected/Inventory | This is the expected integration boundary today, but tests of complete Host actor snapshot creation require Godot scene composition | Narrow the actor facts only when another implementation/test seam actually needs it; no need for a mega-interface by default |
| Mode configuration is composed by Main with literal map/mode values | Main passes `test_arena` and starting role into BombModeRuleset.CreatePreset | New maps/modes are not selectable through a generic catalog even though RoomConfiguration stores IDs | Design a real map/mode definition and selection path before adding a second Mode; do not create a speculative factory now |
| Bomb objective and Inventory are connected through a projection | BombModeController adds/removes a virtual Bomb item from snapshots | It is easy to misread the Inventory entry as Bomb ownership | Keep objective ownership canonical in BombObjectiveRuntime; treat Inventory only as capacity/UI projection |
| Combat clock belongs to BombRoundRuntime when external resolution is enabled | RoundController stops its Combat timer and BombRoundRuntime decrements its own Round clock | A second future Mode must explicitly own its own timeout/outcome sequence or choose the generic Round resolver | Preserve one active Combat outcome/clock owner per Mode; avoid running two timers that can independently commit results |
| Mode, Round and Match commit are sequential owners | Bomb submits RoundResult; Round accepts; Main commits Match score; Economy settles after Match acceptance | An accepted Bomb outcome is not itself a Match point or wallet settlement | Preserve the typed RoundResult handoff and exact-once checks at each owner |
| Bomb network acceptance is narrower than deterministic/runtime coverage | Unit assertions cover objective, round ordering and world scene behavior; NETWORKING.md records no dedicated two-process Bomb input journey | RPC/reconnect/snapshot race coverage is not established as fully as Match/Economy | Add process-level Bomb tests with the concrete feature/network work; do not label mode fully verified from pure runtime tests alone |


### Conditional `BombModeController` split review (2026-12-31)

**Decision: keep `BombModeController` as one Host integration adapter. No class extraction is justified by the current ownership and lifecycle boundaries.** This review used `main` at `ac17f16364b19117896b8bbc7e242f604d5ab86f`; the controller was 702 lines at that commit. Line count alone is not a responsibility boundary.

The controller coordinates one cohesive Bomb Host workflow: it receives Match/Round/Character and map references; creates and resets the per-Round objective/runtime; converts registered Character and Arena facts into `BombActorSnapshot`; advances `BombRoundRuntime`; submits its `RoundResult` to `RoundController`; and projects objective snapshots to the world object and Character Inventory. Its fields (`_objective`, `_roundRuntime`, frozen mode rules, snapshot timing/round flags and the input buffer lifetime) belong to that same Mode/Match/Round lifecycle.

The apparent sub-responsibilities already have clearer owners:

- `BombObjectiveRuntime` owns canonical objective state and transitions; `BombRoundRuntime` owns Bomb-specific Round ordering and its clock.
- `BombInteractionInputBuffer` owns only Host-accepted held timestamps keyed by MatchPlayerId. It has no Godot, clock, authorization or objective dependency and is already independently tested.
- `BombNetwork` owns RPC sender/epoch/Round validation, packet rate limiting and snapshot transport.
- `BombWorldObject` owns Area2D overlap candidates and world presentation; `BombSiteArea` exposes map geometry; `CharacterInventory` owns the shared slots. The Bomb entry is only a projection of objective ownership.
- `Main` composes the dependencies, routes phase/participant lifecycle and subscribes to the controller's completion/snapshot events; it does not reach through the controller's internals.

Extraction candidates were considered and rejected for this scope. Actor snapshot construction/selection depends on the live MatchCharacterManager, Character and map physics facts and is consumed only by this Host tick; it has no separate state/lifetime or second consumer. Snapshot-to-world/Inventory projection is a stateless integration step using existing owner APIs. Map-site validation is a one-time check of authored scene references. Moving any of these into another type would relocate orchestration without creating an independently owned capability or a stronger test seam.

One behavior should remain explicit if this code changes: `SelectInteractingActor` keeps a still-valid active Defuser, otherwise picks the eligible Defender in MatchPlayerId order. That deterministic arbitration currently belongs to the Host adapter input-selection step; do not change it as part of a structural extraction. Add focused coverage before changing the selection policy.

**Verification boundary:** `BombGameplayAssertions` covers the pure objective/Round runtimes, input buffer and local Bomb site/world overlap behavior. `NetworkSessionLifecycleTest` also checks map validation and snapshot-driven Bomb Inventory projection. The current tests do not exercise the complete Host `BombModeController` physics workflow (actor snapshot building through Round result commit) or a separate-process Bomb pickup/drop/plant/defuse RPC journey. These remain verification/acceptance gaps, not reasons to split the adapter. Any future boundary change should first add focused controller-level integration coverage; full two-process Bomb acceptance remains separate.

**Outcome:** review complete; no gameplay code, public contract, result ordering or selected-item behavior changed. Keep the adapter cohesive unless a future requirement creates an independently owned state/lifecycle or a real second consumer.

These are architectural boundaries and evidence limits, not claims that the existing Bomb plant/defuse rules are broken.

## 11. Verification evidence and limits

`tests/bomb/BombGameplayAssertions.cs` covers:
- `BombInteractionInputBuffer`: per-Player isolation, timestamp refresh, exact timeout boundary, stale expiry, invalid IDs, single-Player removal, clock-order guard and full clear;
- objective spawn, Attacker-only pickup, duplicate pickup rejection, correct carrier-only drop, pickup again, plant progress and cancellation;
- plant completion, fuse initialization, Defuse completion, Detonation completion, Defuse cancellation, defuser handoff and participant-unavailable paths;
- outcome evaluator priority for team viability, planted/unplanted outcomes, Defender/Attacker role rotation and terminal objective events;
- BombRoundRuntime timing boundaries: plant at Round-clock expiry, defuse/fuse tie, elimination at plant boundary, Defender elimination after plant, Attacker elimination after plant and unplanted timeout;
- BombSiteArea/BombWorldObject scene behavior, pickup candidate overlap, suppression-until-exit, and enabling/disabling physical areas by objective phase.

`NetworkSessionLifecycleTest` also invokes Bomb gameplay assertions as part of the lifecycle test scene. Automated current tests exercise pure runtimes and a local Godot map scene, not a separate Host/Client process performing the full Bomb pickup/drop/plant/defuse RPC flow. `NETWORKING.md` records that dedicated two-process Bomb interaction coverage as an outstanding acceptance gap.

Configured Bomb durations and map collision areas are current authored defaults, not proof of human game-feel or physical network acceptance. See [GODOT-TESTING.md](GODOT-TESTING.md), [NETWORKING.md](NETWORKING.md) and [QUALITY-GATES.md](QUALITY-GATES.md) for the remaining manual/network gates.

## 12. Non-goals

- No generic `IGameMode`, mode registry, dynamic mode factory or universal objective framework.
- No moving Bomb rules into BombWorldObject, CharacterInventory, RoundController or MatchRuntime.
- No change to plant/defuse/fuse timing, result precedence, role rotation or first-to-seven Match scoring.
- No second Bomb state authority on Client and no Client-authored world position or result payload.
- No dynamic map catalog, map-loading flow or new map authoring contract.
- No changes to other future throwable objects (HE, Flashbang, Smoke); their lifecycle is not the objective Bomb Mode.

Any change to Mode outcome ownership, Combat clock ownership, Bomb snapshot/RPC contract, Match/Round integration or map scene contract must follow [WORKFLOW.md](WORKFLOW.md) and receive owner approval.