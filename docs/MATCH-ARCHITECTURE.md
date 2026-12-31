# Match Architecture

**Integrated baseline reviewed:** `main` at `3a371db7c20b1b6ff0b4c103cb728dd3d1c05acc` (2026-12-30).
**Status:** as-built analysis. The proposals below do not authorize code, scene, network or gameplay changes.
**Related:** [SUBSYSTEM-ARCHITECTURE-REVIEW.md](SUBSYSTEM-ARCHITECTURE-REVIEW.md), [CHARACTER-ARCHITECTURE.md](CHARACTER-ARCHITECTURE.md), [INVENTORY-ARCHITECTURE.md](INVENTORY-ARCHITECTURE.md), [DEPENDENCY-MATRIX.md](DEPENDENCY-MATRIX.md).

## 1. Match is a logical lifetime, not a world object

A Match is the bounded logical competition between the Player participants accepted from a Room. It owns Match-scoped identity, frozen lineup assignments, accumulated score/played-Round count, win completion and Match-scoped Economy.

There is no `MatchWorldObject`, physical Match actor or Match sprite in the integrated scene. `MatchController : Node` is a scene-level facade/composition owner, not an entity moving or colliding in the map. The visible Player Characters are world actors created by `MatchCharacterManager`; they represent Match participants but are not the Match state itself.

| Concern | Current owner | Kind |
|---|---|---|
| Match configuration snapshot | `MatchRuleset` and nested rule objects | Engine-independent authored/frozen data |
| Stable identity and frozen Team/Slot | `MatchRoster` / `MatchPlayer` | Engine-independent Match state |
| Current PeerId binding and permanent Forfeit | `MatchRoster` | Match-local identity/routing state; Room owns admission/reservation |
| Score, completed Rounds, winning Team, role and physical side | `MatchRuntime` | Engine-independent Match runtime |
| Wallets, personal rewards, Team loss streaks and settlement | `MatchEconomyRuntime` | Engine-independent Match runtime |
| Composition of Roster, Runtime and Economy lifetime | `MatchController` | Godot scene facade / lifecycle owner |
| World Player nodes and ID-to-Character lookup | `MatchCharacterManager` | Godot world-spawn/registry adapter adjacent to Match |
| Round phase, timer, elimination and result acceptance | `RoundController` | Separate Round subsystem |
| Mode-specific objective and ordered outcome | Mode runtime, currently Bomb | Separate mode subsystem |
| Private wallet transport | `MatchEconomyNetwork` | Network projection adapter |
| UI/log output | `Main` and its Control nodes | Presentation/composition |

## 2. Identity: MatchPlayerId is not PeerId or Character identity

`MatchRoster.CreateCandidate` consumes validated Room Player participants as `MatchPlayerSeed(PeerId, Team, Slot)`. It sorts seeds by Team, Slot and PeerId, validates unique positive PeerIds and unique Team/Slot assignments, then assigns positive Match-local IDs.

| Identifier/value | Scope and meaning | Owner |
|---|---|---|
| `PeerId` | Current ENet peer route; may change after a valid reconnect | Network/Room; MatchRoster keeps a current binding index |
| `MatchPlayerId` | Stable identity for one participant during one Match | MatchRoster |
| `Team` / `Slot` | Frozen lineup assignment copied from Room when Match starts | MatchPlayer in MatchRoster |
| `CharacterController` instance | One world Character Node representing a MatchPlayer in a process | MatchCharacterManager |
| `ResumeToken` / Room reservation | Proof and time window for reclaiming a Room participant | RoomLobby |

The stable key for score-independent Match state and wallet balances is `MatchPlayerId`, not PeerId or the Player Node reference.

Reconnect flow is deliberately split: Room validates the token/reservation and emits the successful resume; Main resolves the existing MatchPlayerId; MatchRoster rebinds the current PeerId; MatchCharacterManager rebinds the same Character. No new MatchPlayerId or Character is created for a valid resume.

Forfeit is terminal within the Match. MatchRoster keeps the MatchPlayer record and its Forfeit marker, but removes its current PeerId index. Round and Economy consult that marker to exclude future eligibility. Forfeit does not delete Match history or reassign the frozen Team/Slot.

## 3. Configuration: MatchRuleset is a frozen snapshot

`MatchRuleset` holds:
- `GameModeId` and `MapId` metadata;
- timing (Prepare, Combat/Round and Result duration);
- Player life policy (`LivesPerRound`, `AllowRespawn`, `AllowRevive`);
- ability allow-list and allowed Match windows;
- scoring values and side-switch interval;
- starting Attacker Team and role-switch interval.

The constructor validates identifiers, finite positive durations, valid life/scoring inputs and a matching side-switch interval between scoring and role assignment. The stated purpose is to convert mutable Room/configuration values into a frozen Match snapshot so running systems do not keep reading changing Lobby configuration.

The integrated preset is currently composed by `Main` through `BombModeRuleset.CreatePreset`, with `GameModeId = "bomb"`, `MapId = "test_arena"`, the configured Room round time, Prepare/Result durations, one life, no respawn/revive, first-to-seven scoring, one point per win, zero points per draw and side/role rotation every three played Rounds. Bomb-only objective values stay in `BombObjectiveRules`, not in Match scoring.

Important qualification: the MatchRuleset type is broader than what the current runtime consumes. In production source, timing, scoring and role assignment have direct consumers. `Life` and `Abilities` are constructed/validated and asserted in tests, but no current Player/Round/ability enforcement consumer was found. `GameModeId` is checked by Bomb integration; `MapId` is currently carried as metadata rather than selecting/loading a map at runtime. Do not describe these data fields as fully integrated gameplay policy yet.

## 4. Match logic and its invariants

### MatchRuntime

`MatchRuntime` is plain C# and has no Godot, SceneTree, ENet or UI dependency. It owns:
- Team A and Team B score;
- count of accepted/played Round results;
- winning Team / Match completion;
- the frozen MatchRuleset used for scoring and role/side calculations.

`TryCommitRoundResult` accepts only the next sequential `RoundIndex` and rejects a completed Match or a duplicate/out-of-order result. A Team win adds `PointsPerWin`; a Draw adds each side `PointsPerDraw`. It increments `PlayedRounds` even when the score gained is zero. Match completes when either Team reaches `WinningScore`.

Role and physical spawn side are derived from completed Rounds, not stored in Player or Room. The current preset swaps role and physical side after every three played Rounds; Draws count as played Rounds for this interval.

### MatchEconomyRuntime

`MatchController.CommitMatchStart` creates one `MatchEconomyRuntime` for the committed roster. It initializes one independent wallet at **$800** per MatchPlayerId. The runtime also owns pending personal rewards, per-Team consecutive-loss streaks, duplicate reward-event keys and settled Round indices.

- Personal reward events are recorded during an active Round using MatchPlayerId and trusted action facts. Kill reward lookup uses the actual weapon ItemId; Bomb plant/defuse reward attribution uses the MatchPlayerId captured by the Mode.
- Team payouts and personal rewards are calculated into temporary credit/balance collections before applying a settlement. Overflow or invalid participant data rejects the settlement without partially changing that Economy settlement.
- Each Round can begin and settle once, in order. Duplicate or late events are rejected. Only the participant IDs supplied by RoundController and not marked Forfeit receive Team Round payout.
- As-built edge case: a personal reward recorded before a participant becomes Forfeited remains in `_pendingPersonalRewards` and is included in settlement even if that participant is absent from Round's Team-payout participant list. #85 explicitly excludes later Team Round payouts for Forfeit, but does not separately state whether an already-earned pending personal reward should be withheld. Treat this as an open product-policy edge, not an assumed bug.
- Wallets remain keyed to MatchPlayerId, so death, Character reset and PeerId rebind do not create a new wallet. EndMatch/ResetSession disposes the runtime and all wallets.
- The maximum wallet balance is still an open decision in #85; current runtime uses `long` and checked overflow but does not enforce a product wallet cap.

Approved prices/reward tables and gameplay rules remain in [Issue #85](https://github.com/TN13007/OnlineGame/issues/85). The code implementation is separate from the future Shop use case: MatchEconomy owns balances/reward settlement; Shop must coordinate purchases and CharacterInventory without moving either ownership into MatchController or Inventory.

## 5. Round and Mode are collaborators, not sub-objects of Match

```text
RoomLobby
  └─ validated Player participant snapshot
       └─ Main creates MatchPlayerSeed[]
            └─ MatchRoster candidate

Main / MatchController
  ├─ MatchRuleset -> MatchRuntime
  ├─ MatchCharacterManager creates world Player Characters
  └─ CommitMatchStart -> MatchRoster + MatchEconomyRuntime

RoundController
  ├─ owns Inactive / Prepare / Combat / Result and Round timer
  ├─ owns MatchPlayerId-keyed elimination and payout eligibility
  └─ accepts one ordered RoundResult
         └─ Main -> MatchRuntime.TryCommitRoundResult
                └─ MatchEconomyRuntime.TrySettleRound

RoundController
  └─ owns child BombMode
       └─ owns BombEntity state/timers
            └─ emits completed Bomb events directly to RoundController
```

The authority boundaries are distinct:
- RoundController owns phase, timer, current-Round elimination and acceptance of one sequential RoundResult.
- The active Mode owns objective-specific eligibility and emits facts upward. In Bomb mode, RoundController owns the Combat clock and outcome order, subscribes directly to BombEntity events and commits the resulting RoundResult.
- MatchRuntime consumes an accepted RoundResult to update Match score and completion. It does not decide Bomb plant/defuse outcomes or Round phase.
- MatchEconomyRuntime settles rewards after Match accepts the result and Round supplies payout-eligible MatchPlayerIds.

Do not let Match score infer a Round result from Player health, Bomb snapshots or disconnect state. Those facts belong to Player, Mode, Room and Round owners; they are supplied through the appropriate boundary.

## 6. Match start, Forfeit and end lifecycle

### Start

Current Host start flow in Main:
1. Receive RoomLobby `MatchStartRequested` with the participant snapshot.
2. Validate active map Vision settings and Bomb site authoring.
3. Build a candidate MatchRoster from Room Player participants; Spectators are not seeded into the Match roster.
4. Build the current BombModeRuleset/MatchRuleset snapshot and call `MatchController.PrepareMatchStart` to create MatchRuntime.
5. Initialize Host visibility and ask MatchCharacterManager to create all Characters from the uncommitted roster. Partial creation failure releases created Characters and resets Match state.
6. Commit the candidate roster; this creates MatchEconomyRuntime. If commit fails, release Characters and reset Match.
7. Configure Round timing and Bomb mode rules, then tell RoomLobby Match start succeeded. Room lifecycle subsequently activates Round and related network/mode adapters.

This is a staged transaction across multiple owners coordinated by Main. It has rollback paths for failures before commit; it is not a single atomic constructor call.

### During Match

- A valid reconnect rebinds PeerId on the existing MatchPlayer and same Character. Team, Slot, MatchPlayerId and wallet remain stable.
- Reservation expiry makes Forfeit terminal, releases the PeerId mapping, removes future payout eligibility and releases the Character through MatchCharacterManager. Round records elimination so the team-continuation decision can resolve when the current outcome owner permits it.
- Round Prepare resets existing Characters through MatchCharacterManager; it does not allocate new MatchPlayer identities or a new wallet.

### Round result and settlement

Current Main order is important:
1. `MatchController.RecordRoundResult(result)` asks MatchRuntime to commit the next sequential result.
2. Only after acceptance does Main call `MatchEconomyRuntime.TrySettleRound(result, RoundController.GetPayoutEligibleMatchPlayerIds())`.
3. After settlement succeeds, MatchEconomyNetwork publishes owner-only balances and Main logs the score/settlement.
4. If MatchRuntime rejects the result or Economy settlement fails, Main aborts/ends the active Match rather than continue with inconsistent state.

The score commit and Economy settlement are two sequential owner mutations, not one cross-owner atomic transaction. Economy settlement itself is guarded against partial balance mutation; if that second step fails after Match score commits, the current recovery is fail-stop Match termination, not rollback of the score.

### End

- Main asks MatchCharacterManager to release all Character Nodes and clears Host/local Vision state.
- `MatchController.EndMatch` copies final score, played-Round count and winner into cached post-Match values, then clears active Roster, MatchRuntime and Economy.
- `MatchController.ResetSession` additionally clears the cached post-Match scoreboard. Thus an ended Match has no active participants or wallets even though read-only score properties can retain the final result until the next session reset.
- RoomLobby owns the surrounding Room/MatchActive lifecycle and completes the end request separately.

## 7. Logic, world representation, presentation and transport

| Layer | Current implementation | Boundary |
|---|---|---|
| Logical Match rules/config | `MatchRuleset`, `MatchScoringRules`, `RoleAssignmentRules`, `MatchRuntime` | No Node, world transform or transport dependency |
| Match identity/state | `MatchRoster`, `MatchPlayer` | No Character Node ownership; holds Match-local identity and PeerId lookup |
| Match Economy rules/state | `MatchEconomyRules`, `MatchEconomyRuntime` | No CharacterInventory or UI ownership; wallets keyed by MatchPlayerId |
| Scene facade/lifecycle | `MatchController : Node` | Composes Runtime, Roster and Economy lifetimes; exposes current values and runtime references |
| World actor bridge | `MatchCharacterManager : Node` | Creates/indexes/resets/releases CharacterController world Characters; it does not own Match score or wallet |
| Character lookup semantics | `MatchCharacterManager` per process | Host keeps MatchPlayerId and PeerId indexes; remote Clients register replicated Characters by PeerId because MatchPlayerId is not part of the Player replication contract |
| Round/mode world behavior | RoundController and Mode adapters | Consume Match identity/config facts; own their distinct phase/objective responsibilities |
| Personal wallet projection | `MatchEconomyNetwork : Node` | Reliable Authority RPC to only the current PeerId for that MatchPlayer; Match epoch rejects stale balance messages |
| UI/log projection | `Main` | Local HUD shows HP, Inventory and own cash; Match result/score is currently written to Host log |

As inspected at this baseline, there is no Match-score RPC or Match-score snapshot projection. `MatchController` and `MatchRuntime` hold the score on the Host flow; the client-facing Match HUD update path renders HP, Inventory and the local wallet, not Team score. Do not assume Match score is replicated just because the score is present in MatchRuntime. A future scoreboard needs an explicit read-only Match projection and a transport policy; it must not be placed in Player Domain or the private wallet message.

`MatchEconomyNetwork` does not transport the entire Economy state. It sends only each Player their own balance. Team loss streaks, reward breakdown and settlement records remain Host-side state/log output.

`MatchCharacterManager` has two adjacent responsibilities in the current implementation: it owns Character creation/registration/rebind/reset/release and also subscribes to each CharacterController's camera, input, shot, Interact, Inventory, drop and elimination events before forwarding them to Main. This makes it both a world-lifecycle registry and an actor-event relay. The event forwarding is local C# composition, not a global event bus or a network protocol. Keep this distinction explicit: Main currently receives many Player intents through the manager, while the manager remains the only Character lifetime/registry owner. On remote Clients, replicated Characters are indexed by their current `OwnerPeerId`; the Host-only `MatchPlayerId` lookup must not be assumed to exist on every process.

## 8. Current findings and risks

| Finding | Evidence | Consequence | Direction to consider |
|---|---|---|---|
| MatchController exposes concrete mutable internals | Public `Roster`, `Runtime` and `Economy` getters return concrete runtime objects | Main, Round, MatchCharacterManager, Mode and network adapters can reach into Match internals instead of using only the facade | Keep current API while documenting; if coupling grows, add only the narrow query/command seam required by an actual consumer |
| Main coordinates several Match workflows | Main builds the roster/ruleset, rolls back Character creation, commits Match, configures Round/Mode, rebinds Forfeit/reconnect and sequences score/Economy settlement | Cross-system orchestration is concentrated in Main; this is a maintainability concern, not proof of an incorrect Match rule | Later evaluate a focused GameSession/application coordinator after Room and Mode contracts are documented; do not create a generic EventBus |
| RoundResult scoring and Economy settlement are sequential | Main commits MatchRuntime first, then calls Economy settlement | A failed settlement cannot roll the score back; current response ends the Match | Preserve fail-stop behavior unless a real recovery requirement justifies an approved cross-owner transaction contract |
| Match score has no network projection | No Match score RPC/snapshot consumer found; client HUD path renders health, Inventory and local balance | Remote clients do not receive a Match score view from this Match subsystem at this baseline | Add a dedicated read-only Match scoreboard projection only when the product/UI requires it |
| MatchRuleset contains policies not yet enforced by runtime | `Life` and `Abilities` are constructed and tested, but no production enforcement consumer was found | The snapshot schema is broader than current behavior | Wire each policy to a real owner/consumer before claiming it changes gameplay; otherwise mark it as reserved configuration |
| MatchCharacterManager combines lifecycle and actor-event forwarding | It owns Character registry/lifetime and forwards multiple CharacterController events to Main | Lifecycle changes and input-routing changes meet in one class; this is a coupling hotspot, not evidence that the registry is incorrect | If this becomes difficult to maintain, separate the event-routing seam without creating a second Character registry or moving Character lifetime out of the manager |
| Legacy `RecordRoundResult(int)` has different return semantics | The typed `RoundResult` overload returns acceptance; the integer compatibility overload returns true only when the accepted result also completes the Match | A caller may interpret `false` as a rejected Round even though a non-final Round was committed | Prefer the typed `RoundResult` contract for new callers; remove the compatibility overload only after references/tests are migrated |
| Legacy score/rotation helper types remain | `MatchScore`, `MatchResult` and `SideRotation` are still present and referenced by deterministic tests/docs, while production MatchController composes MatchRuntime | Two representations of similar concepts can confuse future readers | Audit/migrate their tests and references before deleting; no cleanup is included here |

These are structural findings or capability gaps, not evidence that the current sequential scoring, identity rebind or Economy tests are failing.

## 9. Verification evidence and limits

Current deterministic/integration evidence includes:
- `NetworkSessionLifecycleTest`: MatchRuleset validation, sequential MatchRuntime scoring/first-to-seven completion, side/role rotation, MatchController lifecycle reset and Forfeit interaction.
- `MatchEconomyAssertions`: $800 starting balances, approved personal reward mapping, Team payout/loss-streak progression, Draw behavior, exactly-once settlement, rejected duplicate/late actions, Forfeit payout exclusion and Bomb actor attribution.
- `MatchForfeitPhaseAssertions`: Forfeit/elimination during Prepare, Combat and Result; Round preserves permanent Forfeit across Prepare; Bomb external outcome ownership prevents RoundController from resolving Combat independently.
- `NetworkPeerIntegrationTest`: two separate Godot processes over loopback ENet; Host/Client Match flow, reconnect to same MatchPlayer/Character, owner-private wallet, Host-confirmed rewards and first-to-seven Match completion.
- `GODOT-TESTING.md` and `NETWORKING.md`: clarify that current separate-process automated coverage is a 1v1 loopback scenario, not four-human or physical Radmin/two-machine acceptance.

The automated tests prove the listed paths only. They do not establish full-room capacity, four-player gameplay, physical-network stability, a client-visible Match scoreboard or a UI/game-feel acceptance for post-Match presentation.

## 10. Non-goals

- No changes to Match scoring, side/role rotation, starting wallet, rewards, Forfeit policy or Room/Match lifecycle.
- No moving Round phase/elimination or Bomb objective/outcome state into Match.
- No `MatchWorldObject`, Match character/presentation object, GameSession facade, global event bus or generic Match manager.
- No Match score RPC, scoreboard UI, wallet cap or persistence added.
- No deletion of legacy MatchScore/MatchResult/SideRotation types.
- No widening Match identity into account/player identity across multiple Matches.

Any change to Match identity, Roster lifecycle, scoring/result contract, Economy settlement, Match ruleset schema, scene composition or network projection must be scoped and approved under [WORKFLOW.md](WORKFLOW.md).