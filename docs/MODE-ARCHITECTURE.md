# Mode Architecture — Bomb

This document describes the current Bomb Mode ownership and its integration with the shared Match/Round systems. The central rule is:

**Round owns the Mode runtime. The Mode owns its objective Entity. The Entity emits completed facts upward; it never resolves a Round.**

## 1. A Mode is a Round-owned rules subsystem

A Mode supplies one Round with its specialised gameplay rules and runtime. It is not a peer workflow coordinator beside RoundController and does not own a second Round clock or result workflow.

Current SceneTree ownership:

```text
Main
├── MatchController
├── MatchCharacterManager
├── RoundController
│   ├── ArenaState
│   └── BombMode
└── BombNetwork
```

The SceneTree parent reflects the ownership contract: RoundController creates, advances, ends and resets its BombMode child. Main composes shared systems and routes unrelated application workflows; it does not drive Bomb phase changes.

## 2. Three Bomb responsibilities

### BombMode

`BombMode` is the Round-owned adapter/runtime for Bomb-specific policy. It knows the trusted Host-side Match/Character facts and map geometry needed to decide whether an interaction is eligible.

It owns:
- Bomb-specific rules/configuration and the active BombEntity instance for the current Combat Round;
- Host pickup-candidate resolution from BombWorldObject into a registered MatchPlayer;
- Attacker/Defender, alive/connected, forfeiture, stationary, Bomb Site, defuse-range and held-Interact eligibility checks;
- the short-lived Host-accepted Interact heartbeat buffer;
- mapping an accepted action to a small command for BombEntity;
- the one-way Inventory Bomb projection and world/presentation snapshot.

It does not own Round phase, Round clock, team viability, Round outcome ordering, Match score or network transport. It has no RoundController reference: Round calls it through its narrow lifecycle/tick API.

### BombEntity

`BombEntity` represents one objective Bomb instance for one Round. It is plain C# and owns:
- canonical phase, carrier MatchPlayerId, active interactor, world position and progress;
- plant, defuse and fuse clocks;
- valid Bomb state transitions;
- typed events emitted after a transition has been committed.

The Entity receives only the facts/commands needed for a transition, such as a carrier identity and authoritative position, a Mode-approved `canPlant` decision, or an eligible defuser identity. It does not inspect Character, Match, Team, Role, Inventory, Area2D, PeerId, RPC, RoundController or Godot nodes.

Its event contract is `EventEmitted(BombEntityEvent, actorMatchPlayerId)`. Examples include `BombPickedUp`, `BombPlanted`, `BombDefused` and `BombExploded`. The actor ID is captured before the transition clears carrier/interactor fields. Progress is state, not a completed event; cancellation is emitted when a previously active interaction is cancelled.

### RoundController

RoundController is the owner and consumer of Bomb events. At Combat start it asks BombMode to create the Round's Entity and subscribes directly to that Entity's event. Each Host physics step it:
1. evaluates team continuation using the Bomb planted state at the start of the step;
2. advances BombMode, which validates actors and advances the Entity's own clocks;
3. reacts to the Entity's terminal events and resolves the Bomb-specific Round result;
4. advances the shared Round clock only while the Bomb is not planted;
5. commits one sequential `RoundResult` through its own result boundary.

RoundController owns the Combat clock and outcome order. `BombRoundOutcomeEvaluator` is a Round policy helper in `scripts/round/`; it converts Round-owned viability/clock facts and Bomb Entity terminal events into a shared `RoundResult`. It is not a second Round runtime and does not own a timer.

## 3. Configuration and timing

`BombModeRuleset` composes the frozen shared `MatchRuleset` with `BombEntityRules`. MatchController receives only MatchRules; the Round-owned Mode receives the Bomb Entity timing policy.

Current Bomb defaults:

| Rule | Default |
|---|---:|
| Plant duration | 3 seconds |
| Defuse duration | 5 seconds |
| Fuse duration | 40 seconds |

The shared Round Combat duration comes from Match timing and is owned/decremented by RoundController. Plant/defuse/fuse clocks live on BombEntity. When the Bomb is planted, Round's Combat clock stops; the Entity fuse continues. A successful Defuse is checked before fuse expiry when both deadlines are reached in one Entity tick.

## 4. Host interaction flow

### Pickup

1. BombWorldObject reports a raw overlapping `Node2D` candidate.
2. BombMode resolves that body to the currently registered Match Character and validates Host/Match/Forfeit/Role/alive/connected/Inventory capacity.
3. BombMode submits `TryPickup(matchPlayerId, position)` to BombEntity.
4. BombEntity changes Dropped → Carried and emits `BombPickedUp`.
5. Round receives the event. BombMode projects the resulting state into the world and Inventory and publishes the presentation snapshot.

### Plant and Defuse

1. BombNetwork authenticates sender, Match epoch and Round index, then forwards held/released intent through RoundController.
2. BombMode stores accepted held-Interact timestamps and reads them on its Host tick.
3. For planting, BombMode verifies the current Attacker carrier is alive, connected, stationary, inside a valid Bomb Site and still holding Interact. It submits the eligibility result and authoritative position to BombEntity.
4. For defusing, BombMode selects a living, connected Defender inside the DefuseArea who is holding Interact, retaining the active eligible defuser before considering another candidate.
5. BombEntity advances its own timer and emits completed/cancelled transitions.
6. RoundController receives those events. Plant/Defuse success is forwarded as a Round-owned action event for Economy attribution; Defuse terminal event also resolves the Round.

### Drop, death and disconnect

- A voluntary drop is admitted through RoundController and BombMode, which checks the current carrier, alive/connected state, selected Bomb inventory entry and current Combat phase before calling Entity.
- Character elimination, participant disconnect or Forfeit is reported to RoundController. It forwards the unavailable participant and last Host-authoritative position to BombMode; Mode clears that participant's held input and asks Entity to drop/cancel the affected interaction.
- Character lifetime remains owned by MatchCharacterManager. Bomb never creates, frees or owns a Character.

## 5. Round outcome order

Bomb's asymmetric rules remain:

1. Before plant, if neither Team can continue the Round is a Draw; if only one Team can continue, that Team wins. This check uses the objective state at the beginning of the simulation step and takes priority over a plant completing during the same step.
2. After plant, Attacker survival is no longer required. If no Defender can continue, Attacker wins because the objective cannot be defused.
3. If a living Defender completes Defuse while a Defender can continue, Defender wins.
4. If the fuse expires while a Defender can continue, Attacker wins.
5. If the Bomb remains unplanted when the shared Round clock expires, Defender wins.
6. Plant completion on the Round-clock boundary changes the active clock before timeout processing. Defuse completion takes priority over a same-step fuse expiry.

RoundController commits the resulting `RoundResult`. Main receives the accepted result and updates Match score; Economy settles only after Match acceptance and uses Round's payout-eligible participant IDs. Bomb does not award Match points or wallet balances.

## 6. World, Inventory and Network boundaries

### World

`BombWorldObject` owns the physical Area2D overlaps and presentation (Sprite, status, fuse blink, pickup suppression). `BombSiteArea` owns map-authored site geometry. Neither owns objective state or chooses a Round outcome. Clients render Host snapshots; they do not run authoritative Bomb rules.

### Inventory

BombEntity is the canonical carrier owner. BombMode adds/removes the virtual `objective_bomb` entry as a one-way projection of that ownership. The entry consumes one shared Inventory slot; Inventory cannot grant Bomb ownership. Pickup is rejected before Entity ownership changes when the carrier has no free slot. Planting is independent of selected slot; voluntary G drop requires the Bomb entry to be selected.

### Network

BombNetwork owns RPC sender/epoch/Round validation, packet cadence and reliable snapshot transport. Clients send held/released intent or a drop request, never authoritative position, role, overlap, progress, carrier identity or RoundResult. Network forwards accepted intent through RoundController; it never accesses BombEntity directly.

`BombModeSnapshot` is a client-facing projection. It contains Round index, phase, world position, carrier/interactor PeerIds, progress and displayed clocks. Stable MatchPlayerId remains inside the Host simulation.

## 7. Dependencies and non-goals

```text
Main / Room integration
   │ configures and activates shared Match/Round
   v
RoundController
   ├── owns phase, elimination, Combat clock and RoundResult
   ├── owns BombMode lifecycle and tick
   ├── subscribes directly to BombEntity.EventEmitted
   └── BombMode
        ├── validates Host Match/Character/map/input facts
        ├── BombEntity (state + plant/defuse/fuse clocks)
        ├── BombWorldObject / BombSiteArea (world facts and presentation)
        └── CharacterInventory (one-way Bomb membership projection)

BombNetwork ── validated intent/snapshots ──> RoundController
RoundController ── accepted RoundResult ──> Main ──> Match / Economy
```

- No generic `IGameMode`, mode registry, dynamic factory, universal objective framework or global event bus.
- No Bomb Entity dependency on Godot, Match, Character, Inventory, Network or Round.
- No Bomb-owned Round clock or second Round outcome runtime.
- No change to planting/defusing/fuse durations, outcome priority, role rotation, Inventory slot count, Match scoring or RPC payload intent.
- No changes to HE, Flashbang or Smoke lifecycles; those are separate future utility entities.

## 8. Verification boundaries

Current automated coverage includes BombEntity lifecycle/timers/events, Host Bomb pickup/drop/re-pick/plant/defuse and defuser arbitration, Round-result handoff, Bomb world/site overlap and session lifecycle. CI does not by itself establish the physical two-machine/Radmin experience.

A dedicated separate-process Bomb interaction journey (remote pickup/drop/plant/defuse RPC and snapshot acceptance) remains an explicit coverage gap. Do not claim it is covered by pure Entity tests or the Host one-process workflow.
