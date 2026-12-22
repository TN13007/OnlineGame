# Match, Round and Game Mode Architecture

**Status:** Owner-reviewed architecture proposal. Gameplay rules for the first Bomb slice are settled; this document records the approved boundaries and implementation contract.  
**Baseline:** `main` at `85fe16991ad22bc4493c8be3c90cfb02f5c9daab` (2026-12-22).  
**Scope:** Architecture for reusable Match/Round orchestration and the first Bomb objective implementation. This document proposes contracts; it does not change gameplay behavior or authorize code implementation.

## 1. Decision summary

Adopt a small, typed composition of independent gameplay policies and a mode-specific objective. Do not make a Game Mode own every rule, and do not build a general-purpose scripting/rule DSL.

The proposed boundaries are:

1. **Game Mode** owns its objective state and legal objective transitions. Bomb owns carrier/drop/pickup/plant/defuse/detonation. It does not own Player life policy, general round clocks, Match score, or Match completion.
2. **Life and Ability policies** decide whether a Player can act now, can return later in the current Round, or has permanently left the Round. A team is unable to continue only when this subsystem says no eligible Player can act or legally return under the frozen rules.
3. **Round** owns one Round's lifecycle, participant participation state, clock progression, and one immutable RoundResult. It coordinates objective/life facts but does not implement a Bomb objective or infer team viability from a raw count of Players with positive HP.
4. **Match** owns the frozen roster, Match-scoped identity/team assignment, score, side assignment, Match completion, and the immutable ruleset snapshot used by all Rounds.
5. **Outcome rules** map a finite set of typed facts to a winning Team or a draw. They are configuration over known facts, not arbitrary expressions or executable scripts.
6. **Godot/ENet adapters** validate world/network inputs, drive the authoritative Host simulation, and replicate presentation state. Domain and Application code remain engine-independent C#, following the Player architecture.

A Match may use a Round-based format or a continuous format. Round is a reusable lifecycle component, not a mandatory part of every future mode.

## 2. Concepts that must stay separate

| Concept | Lifetime | Meaning | Example |
|---|---|---|---|
| Game Mode | Match | The objective/gameplay scenario | Bomb, Deathmatch, Control Points, Payload |
| Mutator / Loadout rule | Match | A constraint layered over a mode | Sniper-only weapons |
| Map | Match | Geometry, spawn markers, sites and world affordances | test_arena |
| Match format | Match | Whether play is round-based, score-to-target, timed, etc. | First-to-7 round wins |
| Life rules | Match, applied per Player/Round | Lives, respawn and revive eligibility | Configured life budget and return policy |
| Ability rules | Match | Which abilities are available and during which lifecycle windows | Revive available in a configured Round window |
| Timing rules | Match, consumed by relevant runtimes | Prepare, Round, Result, interaction and objective durations | Round clock, plant, defuse, fuse |
| Outcome rules | Round or Match | Which facts produce a win, loss or draw | Bomb defused → Defenders win |
| Scoring rules | Match | How a committed result changes score and ends the Match | One point per Round win |

“Sniper-only” is not automatically a separate Game Mode: it is a weapon/loadout rule unless its objective and round structure are genuinely different. Likewise, a Game Mode does not imply that respawn is disabled.

The following identifiers are deliberately distinct:

- **TeamId** is the persistent Match team identity used by MatchRoster and the scoreboard (currently Team A / Team B).
- **CombatRole** is the Round-scoped role used by objectives (for example, Attacker / Defender).
- **SpawnSide** is the physical side of the map used to choose spawn markers.

TeamId, CombatRole and SpawnSide remain distinct values. The opening TeamId → CombatRole assignment is supplied by RoleAssignmentRules and frozen for the Match; TeamId itself does not imply Attacker or Defender. After every three played Rounds, the teams exchange both CombatRole and physical SpawnSide as one side switch. Drawn Rounds count toward that schedule; TeamId never changes. The assignment is never inferred from a transient PeerId or hard-coded inside BombObjectiveRuntime.

## 3. Dependency architecture

Follow the same dependency direction as Player: source dependencies point inward; adapters translate engine and network details into application contracts.

    Godot scene / ENet / InputMap / Arena geometry
                         |
                         v
            Godot and network adapters
                         |
                         v
      Match / Round / Mode / Life Application runtimes
                         |
                         v
       Match / Round / Objective / Player Life Domain

The diagram represents source dependencies, not a claim that each box needs its own Godot Node, assembly, or framework.

### Domain

Plain C# state and rules. No Godot, SceneTree, ENet, PeerId, RPC, InputMap, Node, or presentation dependency.

Proposed domains:

- Match: immutable ruleset values, Match score/result, side/role assignment values, Match-scoped roster contracts.
- Round: Round phase/state, RoundParticipantState, RoundResult, and typed facts that may resolve a Round.
- Mode: objective state and transitions. BombObjectiveState knows the bomb lifecycle, not Team score or Godot Areas.
- Player Life: future life-state semantics needed for down/revive/respawn. This is not implemented by the current PlayerState, which currently models HP and IsAlive only.

### Application

Plain C# orchestration and use cases, analogous to PlayerRuntime.

- MatchRuntime coordinates Match start/end, one-time Round result consumption, scoring and Match completion.
- RoundRuntime coordinates Round lifecycle, the Round clock, participant status, mode/life facts and one-time result commit.
- BombObjectiveRuntime advances Bomb objective interactions and objective timers using injected settings and host-provided world facts.
- A bounded OutcomeEvaluator maps typed facts plus the frozen RoundContext and OutcomeRules to a RoundResult.
- A Life/Ability application boundary supplies the current Round's team-continuation facts. It must not make Round depend on concrete Godot Player nodes.

Contracts between runtimes should be small and typed. Do not add a generic event bus, plugin registry, arbitrary predicate evaluator or separate .NET project without a demonstrated need.

### Adapters

- Main remains the composition root: it creates/configures runtimes and routes their events. It must not count living Players or determine winners.
- MatchController and RoundController become Godot-facing composition/replication adapters around their corresponding runtimes. Their existing public facade can be preserved during migration.
- PlayerController continues composing Player adapters. PlayerRuntime remains responsible for Player-local use cases and motor output.
- Network adapters validate the actual RPC sender and resolve PeerId to the current MatchPlayerId before a command reaches an application runtime. PeerId is never a Domain identity.
- Arena adapters query authoritative geometry and actor facts (valid site, distance, stationary state, interaction held, and so on) and pass a source-neutral result to the Mode runtime.
- Replication adapters publish authoritative snapshots/events for Players and Spectators. They do not own the state they mirror.

## 4. State ownership and proposed contracts

### MatchRuleset

At successful Match start, convert the validated Room configuration into one immutable MatchRuleset snapshot. The active Match must not read mutable Lobby configuration on every tick.

The conceptual composition is:

    MatchRuleset
      - GameModeId + typed mode settings
      - MapId
      - LifeRules
      - AbilityRules
      - TimingRules
      - RoundFormatRules
      - ScoringRules
      - SideRotationRules
      - RoleAssignmentRules
      - OutcomeRules
      - optional typed Mutator / Loadout settings

Use validated, immutable value objects and copied collections. A runtime must not be able to mutate the configuration after Match start.

RoomConfigurationData remains a Room/Lobby DTO and validation input. It is not itself the runtime rules engine. Current RoomConfigurationData contains MapId, GameModeId, RoundTimeSeconds, RoundCount, SlotsPerTeam and SpectatorSlots. Main currently copies RoundTimeSeconds into RoundController at Match start; there is not yet a complete frozen MatchRuleset. RoundCount is presentation/configuration metadata only; it does not cap the Match. MatchResult remains first-to-7 and play continues until a Team reaches 7.

Mode-specific durations are still configuration. For Bomb, the initial preset is plant 3 seconds, defuse 5 seconds, fuse 40 seconds and Round clock 100 seconds. These are configurable defaults, not constants embedded in BombObjectiveRuntime. General Prepare/Round/Result durations belong to TimingRules (the current Prepare and Result defaults are 20 and 2 seconds). RoomConfigurationData.RoundTimeSeconds is a Room-level override and currently defaults to 120 seconds; the resolved Room value is copied into the frozen MatchRuleset at Match start. Therefore a newly created Room currently runs with its 120-second setting unless the Host changes it to the Bomb preset's 100 seconds. Runtime logic consumes only the frozen resolved value.

### MatchRuntime

Owns Match-scoped progression:

- The frozen MatchRuleset and committed MatchRoster.
- Stable TeamId and MatchPlayerId assignments for the Match.
- Score, played-Round count, physical SpawnSide rotation and the Match result.
- A one-time operation that consumes a committed RoundResult and returns whether the Match has completed.

It does not own Avatar nodes, Player HP, Round objective state, PeerId authorization or Arena geometry.

MatchRoster remains the identity source: MatchPlayerId is stable within a Match; PeerId is a mutable connection binding; Team/Slot are frozen; Forfeit is terminal for the Match. Preserve the existing MatchAvatarManager ownership of Avatar creation, registration, reset and release.

### RoundRuntime

Owns one Round lifecycle and the authoritative Round state:

- Prepare / Active (Combat) / Result / Inactive transitions.
- Round-scoped participant participation state keyed by MatchPlayerId.
- Round clock and Round result.
- The transaction that gathers facts, evaluates outcomes and commits exactly one RoundResult.
- Reset of Round-scoped state at Prepare, without resetting Match score, roster, Team assignment or Match completion.

It does not know how a Bomb is planted, how a Control Point scores, or how a Player's revive skill works. It consumes typed facts and queries the relevant application boundary.

### RoundParticipantState and Player Life

Keep the ownership distinction explicit:

- PlayerState currently owns HP and the derived IsAlive value.
- RoundParticipantState owns whether that MatchPlayer has permanently exited participation in this Round.
- These are not interchangeable. A Player may have zero HP / be downed but still be recoverable under an enabled revive or respawn policy. Only when the Life/Ability rules determine that the Player cannot return to this Round should the Round receive the terminal participation-ended fact.
- Under the current one-life/no-revive behavior, Player depletion maps immediately to that terminal fact, preserving current gameplay.
- Disconnect alone is not elimination. A reserved disconnected Avatar remains stationary and vulnerable. Reservation expiry becomes Match Forfeit under the existing Match contract.

Do not extend PlayerState with speculative lifecycle states now. When revive/respawn is implemented, first define the Player Life state machine and its application contract; then let it publish whether a participant remains eligible to return. RoundParticipantState must not become a second copy of HP or revive cooldowns.

### Life and team continuation

A raw alive-player count is insufficient. The Life/Ability boundary produces a typed team-continuation fact from the frozen roster and current life/ability states.

A team can continue when at least one non-forfeited participant can currently participate or can legally return within the current Round under the frozen rules (for example, a pending respawn or a permitted revive). A team cannot continue only when none of its participants can do so.

This calculation must account for:
- Current active / downed / eliminated / pending-respawn states, once those states exist.
- Remaining lives or respawn budget.
- Available revive abilities, allowed lifecycle window, charges/cooldowns and pending effects.
- Match Forfeit status.
- The objective state when a mode explicitly changes when team viability is relevant (Bomb after plant is the current example).

The first Bomb implementation can use the current one-life behavior: depleted Player → terminal Round participation exit. The abstraction must not hard-code “alive count equals zero” as the permanent definition of TeamCannotContinue.

### Game Mode and BombObjectiveRuntime

A Mode runtime owns only objective state and its legal transitions.

For Bomb, its state includes the current carrier or dropped-bomb location, whether it has been planted, active plant/defuse progress, and the fuse state. It emits facts such as BombPickedUp, BombDropped, BombPlanted, BombDefused and BombDetonated.

It does not:
- Decide which persistent TeamId wins.
- Modify Match score or finish the Match.
- Choose the Match's life/respawn policy.
- Own Prepare/Result phase or general Match clocks.
- Read PeerId, Godot Nodes, Area2D or the local input device.

BombObjectiveRuntime receives Bomb settings from MatchRuleset. It receives validated world facts from the Host Arena adapter and normalized actor commands from the network/input adapters. The runtime decides whether those facts satisfy the objective's rules and advances its own progress using the host tick delta.

The server adapter remains responsible for sender authorization and for obtaining trustworthy world facts. A client-provided “I am in the site” boolean is never authoritative.

### OutcomeEvaluator and result contracts

Use a finite typed set of outcome triggers, for example:

- Objective outcome: BombDefused, BombDetonated, ControlPointCaptured, PayloadDelivered.
- Clock outcome: RoundClockExpired, ObjectiveClockExpired.
- Team viability: TeamCannotContinue, DefendersCannotContinueAfterPlant.
- Explicit result: Draw or a mode-specific terminal objective result.

An OutcomeRule maps one supported trigger and its applicability gate to a winner target (TeamId, CombatRole, opposing role, or Draw). The evaluator resolves CombatRole through the frozen RoundContext to a persistent TeamId before creating a RoundResult.

Conceptual result contract:

    RoundResult
      - RoundIndex
      - Outcome: TeamWin | Draw
      - WinningTeamId (absent for Draw)
      - Reason: typed OutcomeReason

MatchRuntime consumes RoundResult once and produces MatchResult only when ScoringRules say the Match is complete. The RoundResult and MatchResult are different values with different owners. New APIs should use explicit result types rather than a magic integer such as -1; a compatibility adapter may translate the current integer winnerTeam during migration.

Do not make the evaluator execute arbitrary strings, serialized lambdas or user-authored scripts. Add a new typed trigger when a genuinely new gameplay outcome requires it. Validate at Match start that a selected Mode has all the settings and outcome mappings it requires.

## 5. Bomb example under this architecture

The following table records the settled first-Bomb outcome contract. Bomb owns objective transitions; Life/Ability rules provide team-continuation facts; OutcomeEvaluator maps those facts to the round's winning CombatRole.

| Fact / condition | Applicability | Outcome target |
|---|---|---|
| BombDefused | Bomb is planted and a valid defuse completes | Defenders |
| BombDetonated | Fuse expires before a valid defuse | Attackers |
| DefendersCannotContinueAfterPlant | Bomb is planted and no Defender can continue | Attackers |
| TeamCannotContinue | Before plant; only one side cannot continue | Opposing CombatRole |
| BothTeamsCannotContinue | Before plant | Draw |
| RoundClockExpired | Bomb is not planted | Defenders |

After BombPlanted, team viability is asymmetric: if the Defender team can no longer continue under the frozen Life/Ability rules, Attackers win immediately because no one can defuse. Attacker elimination alone does not end the Round; the bomb continues toward defuse or detonation. If neither team can continue after plant, Attackers still win because no Defender can defuse. A dead or disconnected carrier before planting drops the Bomb; another eligible Attacker may pick it up. Disconnect itself is not a kill or a terminal Life event.

Plant success is not a Round win: it changes the objective state and switches which clock is active. Defuse/detonation are terminal objective facts. The OutcomeEvaluator maps their CombatRole targets through RoundContext; BombObjectiveRuntime never writes Team A or Team B score.

The Bomb preset uses configurable starting values of 3 seconds to plant, 5 seconds to defuse, 40 seconds for the fuse and 100 seconds for the Round clock. The carrier is randomly selected from eligible Attackers at Round start. The Room timing configuration may override the Round clock; the resolved values are frozen into MatchRuleset and passed to the runtimes.

## 6. Authoritative simulation order

The current code uses a Godot Timer callback and resolves immediately inside RoundController.TryMarkEliminated. That is too implicit for Bomb's same-tick boundaries and mutual-elimination behavior. The proposed design uses one Host-owned simulation transaction for Round, objective progress and outcome evaluation.

At each Host physics step:

1. Collect and validate commands and connection changes. Network adapters resolve PeerId to MatchPlayerId. Disconnected Players receive no new input; disconnect alone does not eliminate them.
2. Apply the complete batch of combat results for the step. Do not commit a winner after the first elimination callback while another same-step elimination is still pending; evaluate mutual elimination only after the batch is applied.
3. Resolve allowed Life/Ability transitions for this step and publish the resulting participant/team-continuation facts. With the current no-revive/no-respawn policy, a depleted Player becomes terminal immediately. If a future ability can revive in the same step as lethal damage, its precedence must be an explicit LifeRules policy and covered by a boundary test.
4. Evaluate team viability using the objective state at the start of the step. Before plant, one Team that cannot continue loses and mutual inability to continue is a Draw. After plant, only Defender viability is decisive: if no Defender can continue, Attackers win immediately; Attacker elimination is ignored. If this resolves the Round, stop processing the step.
5. Cancel invalid plant/defuse interactions and reset progress where required.
6. Advance valid interactions. Plant completion is applied before the Round clock is advanced. Defuse completion is applied before the fuse is advanced.
7. Advance exactly one applicable clock: the Round clock while Bomb is unplanted, or the Bomb fuse after it is planted. Never advance both clocks in parallel. A plant that completes on the Round-clock boundary therefore switches to BombPlanted before the Round timeout is considered; a defuse completing on the fuse boundary wins before detonation.
8. Evaluate remaining typed outcome facts and commit at most one immutable RoundResult. Reject all late combat, objective, timeout and RPC events for that Round.
9. MatchRuntime consumes that RoundResult once, updates score/played-round/side-and-role rotation and commits MatchResult if complete. Do not begin another Prepare after Match completion.

This order preserves the key boundary decisions in Issue #22 while inserting a Life/Ability resolution stage before team-continuation evaluation. It also closes the current immediate-callback gap for same-step mutual eliminations. Any future change to this order is a gameplay decision and requires updated acceptance tests.

“Deterministic” here means deterministic ordering inside the Host's simulation step. It does not promise cross-machine lockstep determinism or identical results under arbitrary packet arrival schedules. Network input is accepted and ordered by the Host.

The first implementation should retain Godot physics as the Host step source and pass its fixed delta to pure C# runtimes. Do not introduce several independent Godot Timer callbacks for Round, plant, defuse and fuse. Verify that combat/depletion events are queued into the same transaction rather than resolving a Round synchronously from an arbitrary Node callback.

## 7. Lifecycle and cleanup

| Owner | Creates / starts | Stops / releases |
|---|---|---|
| Main composition root | Resolves scene dependencies; creates ruleset/runtime composition; wires event routing | Stops composition and unsubscribes its own events |
| MatchController / MatchRuntime | Freezes rules, commits MatchRoster, owns Match progression | Stops new Match work, ends Match, clears runtime and roster |
| RoundController / RoundRuntime | Starts Prepare/Round, owns Round state and tick transaction | Rejects late events, stops clocks, resets Round state or disposes on Match end |
| Mode adapter / BombObjectiveRuntime | Creates/resets objective state for each Round; consumes objective commands | Cancels interactions, stops fuse, rejects late commands, clears state |
| Life / Player runtimes | Maintain their respective per-Player life/health facts | Stop their work at Round/Match lifecycle boundaries; Player Avatar disposal remains MatchAvatarManager's job |
| MatchAvatarManager | Creates/registers/resets/rebinds/releases Avatar nodes and indexes | Owns Avatar teardown; no Mode or Round runtime may call QueueFree |
| Network/Arena adapters | Validate sender and resolve authoritative scene/world facts | Unsubscribe and reject work when Round/Match/session stops |

Startup order: validate Room settings and roster; construct the immutable MatchRuleset; create/commit MatchRuntime; create Round and Mode runtimes; create/initialize Avatars and scene adapters; only then activate the Match/Prepare flow.

Shutdown order: stop accepting gameplay commands; commit or stop the current Round according to the existing Match-end policy; stop all clocks/interactions and detach Mode/Life event subscriptions; release Avatars through MatchAvatarManager; clear Match/Round runtimes and roster; return Room to Lobby. Cleanup must be idempotent, and queued callbacks after stop must be ignored.

Do not add a new RoundSnapshot or change the existing Room replication payload as part of the clean-architecture extraction. Bomb's current acceptance requires the authoritative objective state to reach connected Players and late Spectators; design the smallest explicit Mode/objective replication contract for that feature rather than turning RoomSnapshot into a generic gameplay state bag. Do not expose ResumeToken. Keep MatchPlayerId Host-scoped unless a separately approved replication contract proves that clients need it.

## 8. Migration plan

Implement incrementally. Preserve the existing elimination Match while moving ownership; do not replace the whole scene or Match/Round system in one change.

1. **Ruleset and result contracts.** Add immutable typed MatchRuleset and RoundResult/MatchResult contracts. Adapt RoomConfigurationData at successful Match start. Keep existing defaults and gameplay behavior. Tests: invalid configuration rejected; active Match is unaffected by later Lobby edits; TeamId/CombatRole/SpawnSide are not conflated.
2. **Match Application extraction.** Move score, first-to-target evaluation and physical side rotation behind MatchRuntime. MatchRoster identity/PeerId rebind/Forfeit semantics remain unchanged. Tests cover one-time result consumption, Draw scoring, side rotation and immediate Match completion.
3. **Round Application extraction.** Move phase, Round clock, participant state and result commit behind RoundRuntime. Replace immediate result decisions with a queued Host-step transaction. Tests cover duplicate/stale events, mutual elimination in one step, timeout and idempotent Prepare/reset.
4. **Life continuation boundary.** Preserve current behavior by mapping Player depletion to terminal Round participation under the existing one-life policy. Do not add revive/respawn mechanics in this step. Add the typed continuation query so a future Life/Ability implementation can replace the current adapter without rewriting Bomb or OutcomeEvaluator.
5. **Bomb Domain/Application.** Add pure C# BombObjectiveState/BombObjectiveRuntime with injected settings and typed events. Test carrier selection, drop/pickup, invalid plant/defuse, cancellation, one plant, plant/defuse/fuse boundaries and reset.
6. **Outcome policies and role assignment.** Implement the settled Team A/B ↔ CombatRole mapping, three-Round role/SpawnSide swap, pre-/post-plant outcome rules and Defender timeout outcome as typed policies. The current Life/Ability policy is applied before team-continuation evaluation; if a future ability introduces revive/respawn races, its own policy and boundary tests must define the same-step resolution before that ability ships.
7. **Godot integration.** Add Interact and Arena site adapters, Host-side validation, objective presentation/replication including late Spectators, and two-process E2E. Keep Network/Room/Player public contracts unchanged unless separately approved.

Reuse the existing tests/NetworkSessionLifecycleTest.cs harness for deterministic pure C# assertions and tests/NetworkPeerIntegrationTest.cs for separate-process Host/Client behavior. Do not introduce another test framework by default. Build/CI does not replace manual playtest for actual planting, defusing, controls, visual feedback and network behavior.

## 9. Existing code facts and migration risks

Verified at the baseline commit:

- Player Domain/Application separation is documented in [PLAYER-ARCHITECTURE.md](PLAYER-ARCHITECTURE.md). [PlayerState.cs](../scripts/player/domain/PlayerState.cs) owns HP/IsAlive; [PlayerRuntime.cs](../scripts/player/application/PlayerRuntime.cs) owns Player use cases and a Tick(deltaSeconds) loop through IPlayerMotor.
- [RoundController.cs](../scripts/round/RoundController.cs) currently owns phase/timer wiring, RoundParticipantState, living-player counting, and calls RoundOutcome to choose winner.
- [RoundOutcome.cs](../scripts/round/RoundOutcome.cs) resolves only from Team A/B living counts. It has no Bomb facts, CombatRole mapping, Life/Ability snapshot or timeout policy.
- [RoundParticipantState.cs](../scripts/round/RoundParticipantState.cs) tracks a Round-scoped IsEliminated flag keyed by MatchPlayerId.
- [MatchController.cs](../scripts/match/MatchController.cs) owns MatchRoster and delegates score/side/result to helper objects; RecordRoundResult currently accepts an integer winnerTeam.
- [Main.cs](../scripts/Main.cs) currently routes Player elimination directly to RoundController.TryMarkEliminated and records score in OnRoundResolved. It also builds MatchRoster and passes RoomLobby.RoundTimeSeconds to RoundController at Match start.
- [RoomParticipant.cs](../scripts/lobby/RoomParticipant.cs) contains RoomConfigurationData. Its RoundTimeSeconds default is 120 and RoundCount default is 13. RoomConfiguration validates the editable Room settings; the complete immutable MatchRuleset does not exist yet.
- [SideRotation.cs](../scripts/match/SideRotation.cs) rotates physical spawn sides after three played Rounds. It does not assign Attacker/Defender roles.
- docs/PROJECT-STATUS.md records that Bomb objective work is not integrated; Section 10 below is the settled role/outcome baseline that the implementation must follow. The current code does not yet implement CombatRole.

Important migration risks and implementation constraints:

- Immediate elimination resolution from a single callback can prevent a same-step mutual elimination from becoming a Draw. The Host-step transaction must apply the complete combat batch before checking whether both teams can continue.
- The existing elimination-only mode keeps its current timeout-as-Draw behavior. Bomb has its own outcome policy: an unplanted Round clock expiry awards Defenders; after plant, loss of all Defender continuation awards Attackers immediately, otherwise defuse or detonation decides the Round.
- The Bomb preset Round clock is 100 seconds, but the current RoomConfigurationData default is 120 seconds. Room-level configuration overrides the preset and the resolved duration is frozen at Match start; neither value is hard-coded into Bomb or Round outcome logic.
- RoomConfigurationData.RoundCount is metadata only, not a Match cap. Match completion remains first-to-7, with no overtime and no maximum Round count.
- The current Player life model has only HP and IsAlive. The first ruleset's one-life behavior maps depletion to Round elimination, while the architecture keeps LifeRules/AbilityRules independent so future revive/respawn abilities can participate without changing Bomb. The Bomb Mode itself must not prohibit those abilities.
- Bomb's late-Spectator objective replication is a new feature requirement. Existing Player replication intentionally does not expose MatchPlayerId or ResumeToken.

## 10. Settled gameplay rules and implementation contract

The following decisions are the baseline for the first Bomb implementation. They are not blockers awaiting another owner confirmation:

1. **Team roles and side changes:** the opening TeamId → CombatRole assignment is a frozen RoleAssignmentRules value. After every three played Rounds, both CombatRole and physical SpawnSide switch between the two Teams. A Draw counts as a played Round. TeamId and MatchPlayerId remain stable.
2. **Bomb outcomes:** before planting, a Team that cannot continue loses to the opposing CombatRole; if neither Team can continue, the Round is a Draw. After planting, if the Defender team cannot continue, Attackers win immediately, even if the Attacker team is also eliminated; there is no one left to defuse. Attacker elimination alone does not end the Round while a Defender can continue. Defuse completion awards Defenders; fuse expiry awards Attackers. If the Round clock expires while the Bomb is unplanted, Defenders win.
3. **Bomb interactions:** one eligible Attacker is randomly selected as carrier. Death or disconnect drops the Bomb at the carrier's stationary position; another eligible Attacker can pick it up. Only the carrier can plant in a valid site while stationary and holding Interact. Invalid movement/site/eligibility cancels and resets plant progress. A Defender defuses near the planted Bomb while holding Interact; only one active defuser is allowed. Death, disconnect or invalid conditions cancel interaction progress. At most one plant succeeds per Round.
4. **Independent Life/Ability rules:** the first ruleset preserves the current one-life-per-Round behavior, but LifeRules and AbilityRules are independent from Game Mode. The selected policies decide whether a depleted Player is terminal, can be revived, or can respawn; a Team cannot be declared unable to continue while a Player still has an eligible return path under those policies. Bomb must not impose a blanket no-revive/no-respawn restriction. The Life/Ability stage is resolved before the TeamCannotContinue outcome gate. A future ability that creates a new same-step race must add an explicit policy and boundary tests as part of that ability feature; this is not a blocker for the first Bomb slice.
5. **Timing:** Bomb defaults are plant 3s, defuse 5s, fuse 40s and Round clock 100s. All are configurable. The current Room RoundTimeSeconds default of 120s is a Room-level value and overrides the Bomb Round-clock preset unless changed by the Host. Prepare/Result remain independent phase settings (current defaults 20s/2s).
6. **Match format and scoring:** first Team to 7 Round-win points wins immediately; a win awards 1 point and a Draw awards 0. There is no overtime and no maximum Round count. Both physical SpawnSide and CombatRole switch every 3 played Rounds. Room RoundCount remains presentation/configuration metadata only and does not stop the Match.

The exact Host-step boundary rules are listed in Section 6 and align with Issue #22: process combat as a batch; resolve Life/Ability before team-continuation; check pre-plant elimination before interaction completion; plant before Round-clock advancement; defuse before fuse advancement; after a result is committed, reject later events.

## 11. Alternatives considered

### Keep all rules inside each Game Mode

Rejected. Bomb, Deathmatch, Capture Points and Payload would each reimplement lives, respawn, clocks, score, Match ending and phase/reset logic. A future revive rule would need edits in every mode and would make the meaning of a Mode unpredictable.

### Build a general rule engine / serialized expression DSL

Rejected for the current scope. Arbitrary conditions and action graphs introduce parsing, validation, editor UX, debugging, serialization and network-compatibility costs before the game has enough modes to justify them. A bounded set of typed facts and policies is sufficient and testable.

### Keep RoundController as both Godot node and gameplay rule owner

Rejected as the target architecture. It is convenient for the current vertical slice, but Godot Timer callbacks and immediate Node events cannot express Bomb's same-step precedence as clearly as a pure C# runtime with one explicit Host tick. Retain the Node as an adapter/facade during migration, not as the long-term owner of every gameplay rule.

## 12. Non-goals

- No implementation of Bomb, Deathmatch, Capture Points, Payload, respawn or revive in this documentation change.
- No change to the settled Team/CombatRole assignment or the three-Round role/SpawnSide rotation.
- No change to ResumeToken, MatchPlayerId generation, PeerId rebinding, MatchRoster identity or MatchAvatarManager Avatar ownership.
- No new network protocol, RoomSnapshot schema, persistence/save system, host migration, matchmaking or dedicated server.
- No general-purpose plugin framework, expression language, generic event bus or new test framework.
- No direct changes to main, no merge, and no claims of gameplay or network verification.

## References

- [AGENTS.md](../AGENTS.md)
- [WORKFLOW.md](WORKFLOW.md)
- [SYSTEM-LIFECYCLE.md](SYSTEM-LIFECYCLE.md)
- [PLAYER-ARCHITECTURE.md](PLAYER-ARCHITECTURE.md)
- [PROJECT-STATUS.md](PROJECT-STATUS.md)
- [GODOT-TESTING.md](GODOT-TESTING.md)
- [Issue #20 — Round reset](https://github.com/TN13007/OnlineGame/issues/20)
- [Issue #21 — Bomb objective](https://github.com/TN13007/OnlineGame/issues/21)
- [Issue #22 — Round outcome/tick order](https://github.com/TN13007/OnlineGame/issues/22)
- [PR #41 — Room–Match–Round ownership contract](https://github.com/TN13007/OnlineGame/pull/41)
