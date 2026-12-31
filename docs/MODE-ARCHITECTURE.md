# Mode Architecture

## 1. Purpose and boundaries

A Game Mode owns the rules and gameplay Entities that make one Match variant different from another. The shared Round coordinator must not know which concrete Mode is active. Room workflows must also avoid depending on concrete Mode or Network types.

There are two separate integration boundaries:

- `IRoundMode` connects the selected Mode to the shared Round lifecycle and result commit.
- `IRoomModeIntegration` connects Room/Match setup and Room-facing lifecycle/network callbacks to the selected Mode's feature composition.

They are not a universal gameplay API. Mode-specific inputs such as Bomb Interact/drop, Payload push, Zombie abilities and Control Point capture remain in the concrete Mode's own feature boundary.

## 2. Round-to-Mode contract

The shared dependency is:

```text
RoundController
    │ IRoundMode
    ├── SetMatchActive
    ├── BeginRound(RoundModeStartContext)
    ├── Tick(RoundModeTickContext)
    ├── EndRound
    ├── NotifyParticipantUnavailable(MatchPlayerId)
    │
    └── accepts RoundResultReady(RoundResult)
             │
             ▼
       Concrete Mode
       ├── owns mode rules and gameplay Entities
       ├── owns its objective/Combat clocks
       ├── evaluates mode-specific terminal conditions
       └── emits a completed RoundResult
```

Round owns:
- Inactive / Prepare / Combat / Result phase transitions;
- shared Round participant elimination and Team-continuation facts;
- the lifecycle of one selected `IRoundMode`;
- the single sequential `RoundResult` acceptance/commit boundary.

A concrete Mode owns its rules and objective evaluation, then reports a completed result upward. Round validates that the result belongs to the active Combat Round and commits it once.

### Contract

```csharp
public interface IRoundMode
{
    event Action<RoundResult>? RoundResultReady;

    void SetMatchActive(bool active);
    void BeginRound(RoundModeStartContext context);
    void Tick(RoundModeTickContext context);
    void EndRound();
    void NotifyParticipantUnavailable(int matchPlayerId);
}
```

The interface is in `scripts/round/IRoundMode.cs`. Shared contexts are in:
- `scripts/round/RoundModeStartContext.cs`
- `scripts/round/RoundModeTickContext.cs`

| Member | Responsibility |
|---|---|
| `SetMatchActive` | Activates/releases Match-scoped Mode configuration and resources. |
| `BeginRound` | Starts Mode gameplay using the shared Round index, previous played-Round count and time limit. |
| `Tick` | Advances authoritative Mode logic with delta time and Team-continuation facts. It does not mutate Round participant state. |
| `EndRound` | Stops the active Mode Round and releases its Round-scoped state/projections. Safe to call when no Round is active. |
| `NotifyParticipantUnavailable` | Reports a MatchPlayer identity whose participation is no longer currently available. The Mode resolves actor-bound input and its own Entity consequences. |
| `RoundResultReady` | Reports a terminal result already determined by the Mode. Round alone commits the shared result. |

The result event communicates a completed fact, not a request routed into Round. Round directly calls the shared lifecycle/tick methods. A Room integration adapter may call `NotifyParticipantUnavailable` because the fact originates in Room/Match lifecycle; Round does not relay it.

Round rejects a result outside Combat, with a non-sequential Round index, or after another result has already ended the current Round. Round has no Bomb, Zombie, Payload or Control Point references.

## 3. Room-facing integration contract

Room controllers consume a single Room-facing port:

```csharp
public interface IRoomModeIntegration
{
    bool TryPrepareMatch(
        RoomModeSetupContext context,
        out MatchRuleset matchRuleset,
        out string error);

    bool CommitMatchSetup(out string error);
    void AbortMatchSetup();

    void SetNetworkSessionActive(bool active);
    void SetNetworkMatchActive(bool active);
    void NotifyParticipantUnavailable(int matchPlayerId);
    void ForgetPeer(int peerId);
    void BroadcastCurrentSnapshot();
    void ResetNetworkSession();
}
```

The contract is in `scripts/lobby/IRoomModeIntegration.cs`; its common setup facts are in `scripts/lobby/RoomModeSetupContext.cs`. Room supplies only shared facts such as the active map ID and configured timing. It does not construct a Bomb ruleset or pass a Bomb-specific setup object.

### Concrete composition

```text
Main (composition root)
    │ creates one adapter for the selected Mode
    ▼
BombRoomIntegrationAdapter : IRoomModeIntegration
    ├── BombMode : IRoundMode
    └── BombNetwork
         ▲
         │ IRoomModeIntegration
    ┌────┴───────────────────────────┐
    │                                │
RoomMatchIntegrationController   RoomPlayerIntegrationController
```

The current concrete adapter is `scripts/modes/bomb/integration/BombRoomIntegrationAdapter.cs`. It composes BombMode and BombNetwork:
- BombMode handles Mode rules, setup validation, participant lifecycle and objective consequences.
- BombNetwork handles Bomb RPC/session/snapshot behavior.
- The adapter implements the Room-facing use-cases without exposing either concrete type to Room controllers.

`RoomMatchIntegrationController` and `RoomPlayerIntegrationController` depend only on `IRoomModeIntegration`. They do not import `BombMode`, `BombNetwork`, Bomb rulesets or Bomb snapshots. Main remains the composition root and is allowed to know the concrete types to create the adapter and connect feature events such as Bomb action rewards.

### Match setup transaction

The setup contract separates validation/preparation from commitment:

1. Room supplies `RoomModeSetupContext`.
2. `TryPrepareMatch` lets the selected adapter validate its authored map/setup and compose its Mode-specific rules. It returns only the shared `MatchRuleset`.
3. Room calls `MatchController.PrepareMatchStart`, creates Characters and commits the candidate MatchRoster.
4. Room applies the shared Round timing from the returned MatchRuleset.
5. `CommitMatchSetup` transfers the prepared Mode-specific configuration to the concrete Mode.
6. Only after all steps succeed does Room complete Match start and activate the Match.
7. Every failure after preparation calls `AbortMatchSetup` so pending Mode configuration is discarded.

Mode setup validation therefore happens before Match commit and Character activation, not lazily in the first Combat tick.

### Participant and peer lifecycle

Participant lifecycle and transport cleanup are different facts:

- When a Player disconnects or a reservation expires, RoomPlayerIntegrationController resolves the stable MatchPlayerId and calls `NotifyParticipantUnavailable` through the Room adapter.
- BombMode derives the last authoritative position from its registered Character when available, otherwise from the BombEntity's last stored position. Room does not send a guessed `Vector2.Zero`.
- The Mode drops/cancels only the actor-bound objective interaction it owns. A temporary disconnect does not itself mean Round elimination or permanent Forfeit.
- Peer-specific network cleanup is sent separately through `ForgetPeer`; Room does not need to know which feature Network adapter owns that cache.

This is an integration facade for Room workflows, not a global EventBus or universal gameplay-command API. A Mode adapter may compose the feature Network capabilities required by its Room workflows.

## 4. Ownership

### Concrete Mode

A concrete Mode owns:
- immutable rules/configuration for its active Match;
- its Round-specific state, clocks and Entities;
- conditions for victory, failure, draw or objective completion;
- validation using facts supplied by shared systems;
- its feature-specific presentation projections and input/Network adapters.

It may query shared owners such as MatchController, MatchCharacterManager or CharacterInventory for facts/capabilities. It must not modify Round's canonical participant state or commit the shared RoundResult itself.

### Entity and world

An Entity owns one gameplay concept's canonical state and valid transitions. It should remain engine-independent when its rules do not require Godot. World Nodes supply physics/spatial facts and presentation; they are not a second owner of the Entity's canonical state.

Entity events report transitions after the Entity has committed them. The owning Mode consumes those facts and decides whether they cause a terminal RoundResult.

## 5. Bomb implementation

Bomb is the first implementation of `IRoundMode`.

```text
RoundController
    │ IRoundMode
    ▼
BombMode
    ├── BombEntity (Domain)
    │    ├── IBombEntityState (getter-only view)
    │    ├── BombEntityPhase
    │    ├── BombEntityRules
    │    └── BombEntityEvent
    ├── BombSiteArea
    ├── BombWorldObject
    ├── BombInteractionInputBuffer
    └── BombRoundOutcomeEvaluator

Main
    └── BombRoomIntegrationAdapter
         ├── BombMode
         └── BombNetwork
```

**BombEntity** is in `scripts/modes/bomb/domain/BombEntity.cs`. It owns phase, carrier MatchPlayerId, active interactor, position, plant/defuse progress and fuse time. It receives validated actor/world facts, applies transitions and emits events. It has no Godot, Character, Match, Inventory, Network or Round dependency.

Its canonical state is held by a private nested mutable implementation. Public callers receive the same object through `IBombEntityState`, which exposes getters only. This avoids a new snapshot allocation on every state read while preventing other classes from naming the private implementation or mutating it through the public contract. The old standalone `BombEntityState` class has been removed.

**BombMode** implements `IRoundMode`. It validates Host-side Match/Character/map/input eligibility, advances BombEntity, owns Bomb plant/defuse/fuse and Combat-timeout/outcome policy, manages held-Interact timestamps, and projects authoritative state to the World and CharacterInventory.

**BombRoundOutcomeEvaluator** is a Bomb-specific domain policy helper. It resolves asymmetric planted/unplanted outcomes from terminal objective facts, role assignment and shared Team-continuation facts. It does not own lifecycle or commit the Round result.

**BombWorldObject** owns Area2D overlap queries and visual presentation. **BombSiteArea** supplies map-authored site geometry and overlap facts. Neither decides Round results.

**BombNetwork** validates sender, Match epoch and Round index, then calls BombMode directly for Bomb-specific intent. It transports Bomb-specific requests and snapshots; it does not own objective state.

**BombRoomIntegrationAdapter** is the only Room-facing adapter for the current Bomb implementation. Main constructs it and injects it into Room controllers. Room controllers do not know Bomb classes.

## 6. Cohesion and performance review triggers

Do not split `BombMode` by line count. Split only when a coherent responsibility has an independent change/lifecycle boundary or when multiple Modes duplicate the same semantics.

Use these triggers during implementation of later Modes:

- **Participant resolver:** consider shared extraction only after a second Mode needs materially the same participant-identity/eligibility rules and duplicated code becomes substantial. Roughly 200 duplicated lines is a review trigger, not an automatic quota. Similar-looking queries with different gameplay rules are not enough.
- **Inventory projector:** consider extraction only when at least three Modes maintain the same Entity-to-Inventory invariant and changing it requires synchronized edits. Modes that do not carry objective items should not inherit Bomb-specific projection logic.
- **Mode clock:** consider extraction only after at least two Modes duplicate the same pause/resume/countdown semantics and a policy change must otherwise be implemented twice. A shared delta decrement alone is not sufficient.
- **Mode helpers:** extract when the helper owns a coherent policy or resource with its own test/lifecycle boundary. The Bomb outcome evaluator already qualifies; a class split only to reduce LOC does not.

Performance observations from source are hypotheses, not measured bottlenecks:

- State access returns the same object through a getter-only interface; it does not copy or allocate a snapshot per read. `TickPlant` parameters are value types and do not box.
- Defuser selection returns immediately while the current defuser remains eligible. Candidate-list, LINQ ordering and overlap-list allocations occur during initial/replacement arbitration or when no defuser is eligible, not on every steady-state tick with a valid active defuser.
- During no-defuser/re-arbitration, the code may enumerate DefuseArea overlaps and re-check each candidate against the same Area. This is the path worth measuring before optimizing.

A Bomb-specific profile should run a Host at the maximum supported Match roster with a planted Bomb and multiple Defenders inside DefuseArea. Exercise no-defuser, valid active-defuser and replacement transitions. Record Mode.Tick P95/P99, allocated bytes per tick, overlap-query count and candidate count. The existing Host-capacity profile does not measure this Bomb workflow; no Bomb performance pass is claimed.

## 7. Adding another Mode

A new round-based Mode should:

1. Implement `IRoundMode` and own its rules, Entities, clocks and terminal outcome.
2. Use `RoundModeStartContext` and `RoundModeTickContext` for shared Round facts.
3. Implement a Room-facing `IRoomModeIntegration` adapter for setup and the Room lifecycle/feature-network operations it needs.
4. Return the shared `MatchRuleset` from preparation; keep Mode-specific configuration inside its adapter/Mode.
5. Emit `RoundResultReady` only after determining a terminal result.
6. Add focused tests for its lifecycle contract, setup rollback and feature workflow.

Zombie, Payload and Control Point may have different Entities, clocks, inputs and rules. None should require concrete references or new branches in RoundController, RoomMatchIntegrationController or RoomPlayerIntegrationController. Main's composition changes to select the new concrete Mode and adapter; dynamic lobby-driven scene selection is not implemented yet.

## 8. Explicit limits and verification

This design does not introduce a Mode registry, plugin framework, generic Entity hierarchy, global EventBus or universal gameplay-input API. It does not force continuous Match-level modes into `IRoundMode`; those need a separate contract if required.

Tests are divided by boundary:
- `tests/unit/BombDomain.Tests.csproj` runs the existing BombEntity transition assertions through `dotnet test`. It links only engine-independent Bomb domain source; it has no project reference to Game.csproj or Godot.
- Godot lifecycle assertions cover real Character/Area2D composition, Bomb Host workflow, Inventory projection and Round handoff.
- Passive Mode assertions cover the generic Round lifecycle/result contract.
- Separate-process Bomb Network RPC and physical two-machine/Radmin acceptance remain unverified.
