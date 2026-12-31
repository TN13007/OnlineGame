# Mode Architecture

## 1. Purpose and boundary

A Game Mode owns the rules and gameplay entities that make one Match variant different from another. The shared Round coordinator must not know which concrete Mode is active.

The required dependency direction is:

```text
Main / composition
    │ selects and configures one concrete Mode
    v
RoundController
    │ depends only on IRoundMode
    │
    ├── SetMatchActive
    ├── BeginRound(context)
    ├── Tick(context)
    ├── EndRound
    │
    <── RoundResultReady(RoundResult)
    │
    v
Concrete Mode (BombMode / ZombieMode / PayloadMode / ControlPointMode)
    ├── owns its rules and Round-specific clock
    ├── owns its gameplay entities
    ├── owns mode-specific state transitions and win conditions
    ├── integrates with world/Character/Match facts it needs
    └── uses its own Network/Input adapters where required
```

Round owns the shared Round lifecycle, participant elimination state and the single sequential `RoundResult` commit. A Mode owns the rules and objective evaluation for its variant, then reports a completed result upward. Round validates that the result belongs to the active Combat Round and commits it once.

## 2. Shared contract

The contract is deliberately small and is consumed by Round only:

| Type | Responsibility |
|---|---|
| `IRoundMode` | Match activation, Round begin/tick/end and the completed Round result notification |
| `RoundModeStartContext` | Shared Round facts at start: Round index, completed-Round count before it starts and time limit |
| `RoundModeTickContext` | Shared per-step facts: delta time and whether Team A / Team B can continue |
| `RoundResult` | Existing shared, immutable result accepted by Round and consumed by Match |

The interface is in `scripts/round/IRoundMode.cs`; contexts are in `scripts/round/RoundModeContext.cs`.

```csharp
public interface IRoundMode
{
    event Action<RoundResult>? RoundResultReady;

    void SetMatchActive(bool active);
    void BeginRound(RoundModeStartContext context);
    void Tick(RoundModeTickContext context);
    void EndRound();
}
```

### Contract semantics

- `SetMatchActive(true)` activates the Mode's Match-scoped configuration and resources. `false` resets/releases them.
- `BeginRound` starts a new Mode Round using the supplied shared facts. It must clear any previous Round-scoped state before creating the new state.
- `Tick` advances authoritative Mode logic for one simulation step. It receives team-continuation facts as inputs; it does not mutate Round participant state.
- `EndRound` stops that Mode Round and releases its Round-scoped state/projections. It must be safe to call when no active Mode Round remains.
- `RoundResultReady` is a notification that a terminal Mode result has already been determined. Round is the only object allowed to commit the result to the shared Round lifecycle.
- Round rejects a result outside Combat, with a non-sequential Round index, or after another result has already ended the current Round.

The event communicates a completed fact; it is not a way to route requests into Round. Round makes direct lifecycle/tick calls to the selected Mode. Mode-specific requests (interact, attack, push, capture, ability use) use the concrete Mode's own API and adapters.

## 3. Ownership

### RoundController

Round owns:
- Inactive / Prepare / Combat / Result phase transitions;
- the shared participant elimination and Team-continuation facts;
- the lifecycle of one selected `IRoundMode`;
- the single sequential `RoundResult` acceptance/commit boundary.

Round does not own:
- objective state, objective-specific timers or win conditions;
- Bomb-specific events, snapshots, Entities, rules or network contracts;
- Mode-specific interaction requests.

At runtime Round locates its configured child Node named `Mode`, verifies that it implements `IRoundMode`, and talks to it only through this interface. It has no `BombMode`, `ZombieMode`, `PayloadMode` or `ControlPointMode` dependency.

When there is no Mode child, the existing generic Round elimination/timeout behavior remains available. When a Mode is attached, that Mode determines the Round result.

### Concrete Mode

A concrete Mode owns:
- its immutable rules/configuration for the active Match;
- its Round-specific state, clocks and entities;
- its own conditions for victory, failure, draw or objective completion;
- validation that uses the facts supplied by shared systems;
- mode-specific presentation projections and feature Network/Input adapters, where needed.

It may call the relevant shared owners directly (for example MatchController, MatchCharacterManager or CharacterInventory) for the specific facts/capabilities it needs. It must not modify Round's canonical participant state or commit the shared RoundResult itself.

### Entity and world

An Entity owns one gameplay concept's coherent state and transitions. It should stay engine-independent when its rules do not require Godot. World Nodes provide physics/spatial facts and presentation; they are not an alternative owner of the Entity's canonical state.

A Mode can own several Entities and coordinate their relationships. Entity events report completed transitions to the Mode that owns them. The Mode then decides whether those facts produce a terminal RoundResult.

## 4. Bomb implementation

Bomb is the first implementation of `IRoundMode`.

```text
RoundController
    │ IRoundMode
    v
BombMode
    ├── BombEntity
    │    ├── BombEntityState
    │    ├── BombEntityRules
    │    └── BombEntityEvent
    ├── BombSiteArea
    ├── BombWorldObject
    ├── BombInteractionInputBuffer
    └── BombRoundOutcomeEvaluator
          │
          └── RoundResultReady(RoundResult) ──> RoundController
```

**BombEntity** owns one objective Bomb's phase, carrier MatchPlayerId, active interactor, position, plant/defuse progress and fuse clock. It receives minimal validated facts/commands and emits events after committing transitions. It has no Godot, Character, Match, Inventory, Network or Round dependency.

**BombMode** implements the shared Round contract. It validates Host-side Match/Character/map/input eligibility, advances BombEntity, owns Bomb's plant/defuse/fuse and Combat-timeout/outcome policy, manages the held-Interact timestamp buffer, and projects authoritative state into the world and CharacterInventory.

**BombRoundOutcomeEvaluator** is a Bomb-specific policy helper under `scripts/modes/bomb/domain/`. It resolves Bomb's asymmetric planted/unplanted rules using the shared Team-continuation facts and the active Match role assignment. It is not a second Round coordinator.

**BombWorldObject** owns Area2D overlaps and world presentation. **BombSiteArea** supplies authored site geometry and overlap facts. Neither decides Round results.

**BombNetwork** validates sender, Match epoch and Round index, then talks directly to BombMode. It transports Bomb-specific intents and `BombModeSnapshot`; it does not access Round internals or own objective state.

Main and Room integration configure the BombMode and connect its feature events/snapshots to Economy and Network. That wiring is feature composition; Round remains ignorant of those Bomb-specific contracts.

## 5. Adding another Mode

A new round-based Mode follows the same boundary:

1. Implement `IRoundMode` on its runtime Node.
2. Put its rules, Entities, objective timers and outcome policy inside that Mode's feature boundary.
3. Use `RoundModeStartContext` and `RoundModeTickContext` for shared Round facts.
4. Emit `RoundResultReady` only after the Mode has determined a terminal result.
5. Put its world, input and Network adapters beside that Mode; connect them in the composition layer.
6. Add a focused contract test proving Round can start/end/tick the Mode and commit one sequential result.

Examples:

- **Zombie:** `ZombieMode` owns zombie spawning, infected/player rules, survival objective and any Zombie entities.
- **Payload:** `PayloadMode` owns the cart entity, route/progress, attackers/defenders push rules and checkpoint outcome.
- **Control Point:** `ControlPointMode` owns capture zones, progress/contestation, ownership and score/round terminal conditions.

Those Modes can use different Entities, timers, inputs and rules. None should require a new branch or concrete type reference in RoundController.

## 6. What this contract does not promise

This is a lifecycle/result contract, not a universal gameplay API.

- It does not unify every Mode's input, abilities, teams, score rules, entities, snapshots or RPCs.
- It does not introduce a mode registry, plugin framework, generic Entity hierarchy, global event bus or universal objective service.
- It does not dynamically select or instantiate every Mode from a lobby `GameModeId`. The current scene/composition selects the concrete child Node named `Mode`; mode-specific setup and adapters remain composition concerns. Adding multiple selectable Modes later will require a small composition/scene-selection change, not changes to RoundController or IRoundMode.
- It does not force non-round-based modes to use this contract. A continuous or Match-level mode should be evaluated separately rather than incorrectly treated as a Round mode.

## 7. Verification boundaries

The generic contract test uses a Passive test Mode to prove that:
- Round activates and begins a child implementing `IRoundMode`;
- Round does not resolve elimination itself while a Mode owns the objective outcome;
- the Mode's result is accepted only for the current sequential Round;
- a stale or duplicate result cannot commit another Round result.

Bomb Host workflow assertions continue to prove Bomb pickup/drop/plant/defuse, actor attribution, objective projection and Round handoff. They use synthetic PeerIds in one process. A separate-process Bomb RPC journey and physical two-machine/Radmin acceptance remain explicit gaps.
