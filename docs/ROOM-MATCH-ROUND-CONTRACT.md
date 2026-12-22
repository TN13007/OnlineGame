# Room–Match–Round Ownership Contract

> **Status:** Proposed design; owner approval required before implementation.
> **Baseline:** `main` at `b54cae13ea2f5976be93a8b0fb449ab61c11e8bf` (2026-12-21).
> **Scope:** Private host/client friend-playtest prototype. This document defines target ownership and migration boundaries; it does not change gameplay, code or the network protocol.

## 1. Decision summary

The current implementation has a working elimination-based Match/Round loop, but participant state is split across the wrong lifetime boundary:

- RoomMembership owns Role, Team, Slot, connection/reservation state **and** IsEliminated.
- Main reads Room snapshots, counts living Players, coordinates spawn/reset and asks RoundController to resolve.
- RoundController owns phase/timer/authority, but not the participant state needed to answer who remains in the current round.
- IsEliminated is also used by RoomLobby and Main for eliminated-player spectating, so removing it from RoomParticipant without a replacement read model would break an existing feature.

**Recommended target:** Room owns membership and editable Lobby lineup; MatchController owns an immutable MatchSettings snapshot and a frozen MatchRoster; RoundController owns per-round participant state and phase lifecycle. Main remains the composition root and Player-node coordinator, not the owner of Match/Round rules.

Keep the existing MatchController, RoundController, RoomLobby and plain C# helper pattern. Add only the minimum domain data types and one read-only Round/Match snapshot needed by existing spectator consumers. Do not create a generic gameplay framework.

## 2. Verified current baseline

The integrated baseline is main commit `b54cae13ea2f5976be93a8b0fb449ab61c11e8bf`.

| Area | Current implementation |
|---|---|
| Room | RoomLobby coordinates RoomMembership, RoomConfiguration, RoomLifecycle and RoomReplication. RoomParticipant is keyed by PeerId and contains Role, Team, Slot, IsConnected and IsEliminated. |
| Match | MatchController owns MatchScore, SideRotation and MatchResult. Score is first-to-7. A draw awards no point, but still counts as a played round for the three-round side rotation. |
| Round | RoundController owns phase, host timer, RoundOutcome, RoundReset and ArenaState. It sends reliable phase RPCs; only the host runs timers and commits results. |
| Orchestration | Main handles Player spawn/despawn, registry, elimination callbacks, alive-player counting, Round reset and the hand-off from RoundResolved to MatchController. |
| Spectating | RoomLobby reads IsEliminated from RoomParticipant; Main uses it to find living teammate camera targets. |
| Replication | RoomSnapshot includes RoomParticipant fields. Round phase is separately replicated by RoundController. A room change causes Main to ask the host to broadcast the current phase to support late joiners. |

Relevant implementation references:

- [RoomParticipant and RoomConfigurationData](../scripts/lobby/RoomParticipant.cs)
- [RoomMembership](../scripts/lobby/RoomMembership.cs)
- [RoomLobby](../scripts/lobby/RoomLobby.cs)
- [MatchController and Match helpers](../scripts/match/MatchController.cs)
- [RoundController](../scripts/round/RoundController.cs)
- [GameState and Round helpers](../scripts/round/GameState.cs)
- [Main coordination](../scripts/Main.cs)
- [Lifecycle and current disconnected-player policy](SYSTEM-LIFECYCLE.md#match-and-round-systems--pr-33-merged)
- [Current test and acceptance limits](NETWORKING.md#automated-test-coverage)

### Evidence boundaries

The current test suite covers deterministic outcome/score/rotation rules, one-process lifecycle, and a separate-process Host/Client loopback scenario. The two-process scenario injects server-side damage through PlayerHealth; it does not simulate real weapon input. Owner manual acceptance is recorded for 1v1 only. Four-player play, separate-machine/Radmin behavior, packet-loss behavior and full room capacity remain unverified.

PR #40 is open and unmerged at the time of this proposal. Its focused PeerId rebind fix does not introduce ParticipantId and does not change the Room/Match/Round ownership described above. This proposal does not depend on or replace PR #40.

## 3. Target ownership model

~~~text
Main (composition root)
├── NetworkConnection
│   └── ENet transport and connection lifecycle
├── RoomLobby / RoomRuntime
│   ├── RoomPolicy
│   │   ├── SlotsPerTeam
│   │   └── SpectatorSlots
│   ├── RoomMembership
│   │   └── RoomParticipant
│   │       ├── PeerId (current connection binding)
│   │       ├── Role
│   │       └── IsConnected / reservation state
│   ├── RoomLineup
│   │   └── Team / Slot (editable only in Lobby)
│   └── RoomLifecycle / RoomSnapshot
├── MatchController / MatchRuntime
│   ├── MatchSettings (immutable for this Match)
│   ├── MatchRoster
│   │   └── MatchParticipant
│   │       ├── MatchParticipantId
│   │       ├── Team / Slot (frozen)
│   │       └── Active / Forfeited
│   ├── MatchScore
│   ├── SideRotation
│   └── MatchResult
└── RoundController / RoundRuntime
    ├── RoundIndex / RoundPhase
    ├── RoundParticipantState
    │   └── IsEliminated (scoped to this Round)
    ├── RoundTimer
    ├── RoundOutcome
    ├── RoundReset
    └── ArenaState
~~~

The names in this diagram describe responsibility boundaries, not a requirement to create a new Node or class for every box. Reuse the current owners where possible. A separate RoomPolicy or RoomLineup class is justified only if it gives independently validated behavior or a genuinely separate lifetime; do not split data into classes merely to match the drawing.

### 3.1 Room owns membership, policy and editable lineup

Room owns:

- Whether a participant belongs to the current room and their Role.
- The current PeerId binding and IsConnected state.
- Resume-token lookup, reservation deadline and pending reconnect claim.
- Room capacity: SlotsPerTeam and SpectatorSlots.
- Editable Team/Slot assignment while in Lobby.
- Room session lifecycle and the RoomSnapshot projection.

Room does **not** own:

- Whether a participant is eliminated in the current Round.
- Match score, side rotation, Match winner or Round phase.
- PlayerController nodes, health or spawn/reset operations.

Team and Slot may remain on RoomParticipant as the current Lobby-lineup representation. At successful Match start, copy them into MatchRoster and treat the copy as immutable. A future RoomLineup type is optional, not a prerequisite.

### 3.2 Match owns a frozen roster and immutable settings

MatchController owns:

- MatchSettings captured from the accepted Room setup.
- A frozen MatchRoster of Player participants only; Spectators are not roster members.
- Match score, physical side rotation and match-completion rule.
- Match-wide participation status, including permanent forfeiture after a reservation expires.

MatchParticipant contains its stable MatchParticipantId, frozen Team/Slot and Match participation status. It does not own a Player node, ResumeToken or current transport connection.

A MatchRoster maintains a separate current PeerId-to-MatchParticipantId index. PeerId is only a mutable lookup key. On successful reconnect, rebind the old PeerId to the new PeerId without creating a new MatchParticipant or RoundParticipantState.

### 3.3 Round owns state that resets at the Round boundary

RoundController owns:

- RoundIndex, starting at 1 for each Match.
- RoundPhase and phase transition rules.
- RoundParticipantState keyed by MatchParticipantId.
- The authoritative elimination state for the current Round.
- Round timer, outcome and reset coordination.
- Round-phase and participant-state replication to clients.

RoundParticipantState is deliberately separate from RoomParticipant and MatchParticipant. IsEliminated resets between rounds according to the reconnect policy; it must not change Role, membership or the frozen Match roster.

Main continues to resolve a Player node from its current PeerId, and coordinates the actual spawn/despawn and PlayerController calls. Main must not calculate team-alive counts or own elimination truth.

## 4. Identity contract

Do not conflate these concepts:

| Concept | Meaning | Lifetime |
|---|---|---|
| PeerId | Current ENet connection identifier used for RPC routing and Player ownership. | Transient; may change on reconnect. |
| ResumeToken | Secret bearer credential authorizing a valid reservation claim. | Secret and session-scoped; never a participant identifier. |
| MatchParticipantId | Internal stable key for one participant in one active Match. | Created when MatchRoster is committed; survives PeerId rebind; discarded when Match ends. |
| PlayerController | Avatar/character node in the scene tree. | Server may retain the same living node through a valid reconnect; elimination can destroy it while the MatchParticipant remains. |
| RoomParticipant | Server-owned record of room membership. | Exists while membership/reservation exists; currently stored by PeerId. |

**Recommendation:** introduce MatchParticipantId only when MatchRoster is extracted. Use a match-local server-generated identifier (an integer allocated once per committed roster is sufficient for this prototype). Keep it internal to the host's Match/Round runtime in the first migration.

Do not add an account ID, persistent/global participant ID or a new RoomSnapshot field. Do not transmit MatchParticipantId unless a concrete client-side feature later requires stable cross-process references. The client-facing snapshot can project MatchParticipantId to the participant's current PeerId.

This is consistent with PR #40's narrower decision: no Room-wide ParticipantId is needed to fix the current Player registry rebind defect. The new MatchParticipantId solves a different problem created by separating Match/Round state from RoomParticipant.

## 5. Match and Round state semantics

These rules preserve the currently integrated elimination-based vertical slice unless an owner decision below explicitly changes them.

### 5.1 Match start is transactional

1. RoomLobby validates host permission, locked lineup and valid Team/Slot assignments.
2. Create a candidate MatchSettings and MatchRoster from a copied Room lineup.
3. Main attempts to spawn all Player characters.
4. If any spawn fails, remove the Players created by this attempt and discard/reset the candidate Match. Room stays in Lobby; Round stays Inactive.
5. Only after all spawns succeed does the Room transition commit to Match and Round enter Prepare.

The current rollback invariant is mandatory: a partial spawn must never leave Room in Match, Round in Prepare or a partially committed Match roster.

### 5.2 Round phase transitions

Allowed transitions:

| From | To | Trigger |
|---|---|---|
| Inactive | Prepare | Match start successfully commits. |
| Prepare | Combat | Host Prepare timer expires. |
| Combat | Result | Host resolves elimination or Combat timeout. |
| Result | Prepare | Match is not complete and host Result timer expires. |
| Any active phase | Inactive | Match end or local session teardown. |

No other transition is accepted. A duplicate/stale phase notification must not restart a timer or resolve a result again. Host is the only authority that changes phase, evaluates timeout and commits round results. Clients apply the latest authoritative state for presentation.

RoundIndex increments once for every committed Round result before the next Prepare, including a Draw. The Match's existing first-to-7 rule remains independent of RoundIndex.

### 5.3 Elimination, disconnect and forfeit are different states

- **Eliminated:** Round-scoped. A Player can be eliminated once in a Round. It stays eliminated until the applicable Prepare reset.
- **Disconnected but reserved:** Room connection state only. The MatchParticipant remains Active during the 30-second reservation. Under current behavior, the disconnected character remains stationary and vulnerable; it can still be eliminated while disconnected.
- **Forfeited:** Match-scoped. When the Room reservation expires and membership is removed, mark the corresponding MatchParticipant Forfeited. It remains in the frozen roster for the rest of the Match's record, but it is excluded from current and future Round alive counts. It cannot reclaim the Player role in this Match.

Forfeit is not the same as elimination: elimination resets between rounds; forfeit does not. If reservation expiry happens during Combat, reevaluate the Round immediately. If it happens during Prepare or Result, the updated MatchRoster is used by the next Combat resolution.

The current Player avatar is made non-controllable and OwnerPeerId is set to 0 at reservation expiry; the node currently remains until normal Match-end cleanup. The first migration should preserve that cleanup behavior unless the owner separately approves an avatar-despawn behavior change.

### 5.4 Prepare reset and reconnect

Current documented behavior is:

- At Prepare, reset elimination state and reset/respawn connected Players.
- Skip disconnected reserved Players. Their existing character and elimination state remain unchanged.
- If a disconnected Player was eliminated, do not silently create a replacement while they remain disconnected.
- A resumed participant is rebound to the same MatchParticipantId. Under the current policy, a participant who reconnects after the Prepare reset has already passed is not retroactively reset; the next Prepare is the next reset boundary.

This behavior is documented in SYSTEM-LIFECYCLE.md and must either be preserved by the refactor or explicitly changed by an owner decision. Add tests for reconnect during Prepare and after Prepare; the existing two-process test reconnects during Result before the next Prepare and does not cover these boundaries.

### 5.5 Round outcome and Match scoring

Preserve the existing elimination slice:

- If Team A has no eligible non-eliminated participant and Team B has at least one, Team B wins; vice versa for Team A.
- If both teams have no eligible participant, the result is Draw.
- If the Combat timer expires while both teams still have participants, result is Draw.
- A Draw awards no MatchScore point but counts as a played Round for SideRotation.
- SideRotation swaps physical sides after every three played rounds.
- MatchResult ends the Match when a team reaches seven points.

“Eligible participant” means a non-forfeited MatchParticipant whose RoundParticipantState is not eliminated. A disconnected participant with a valid reservation still counts; a forfeited participant does not.

Bomb plant/defuse, Defender timeout wins and Team A/B-to-Attacker/Defender mapping are outside this migration. The current UI label “Bomb objective (draft)” is not proof that Bomb rules are implemented.

## 6. Replication and presentation contract

Moving IsEliminated out of RoomParticipant must not regress eliminated-player spectating.

### RoomSnapshot

Continue to represent Room-owned facts only:

- PeerId, Role, Team/Slot lineup, connection/reservation presentation and Room configuration/lifecycle.
- Never include ResumeToken.
- Do not store or authoritatively derive IsEliminated here.

### RoundSnapshot (new read-only client projection)

Add one small, reliable, host-authoritative full-state snapshot for the active Match/Round. The suggested minimum fields are:

- Current Match active flag, RoundIndex and RoundPhase.
- Participant presentation rows containing current PeerId, frozen Team and IsEliminated.
- Only current non-forfeited Match participants are projected; current PeerId is a transport-facing projection, not the internal MatchParticipantId.

Do not include ResumeToken or other credentials. Do not add synchronized countdown timestamps, Match score replication or a general-purpose replication framework until a real consumer requires them.

The host publishes the full snapshot after Match start, every elimination/reset, PeerId rebind, reservation expiry/forfeit, phase change and Match end. A newly accepted late-joining Spectator receives the current full snapshot, not only future deltas. Reliable delivery and idempotent application are required.

Main composes the presentation data from Room membership and Match/Round state. RoomLobby receives a read-only presentation model for its local eliminated status and controls; it must not query or mutate RoundParticipantState. Main remains responsible for resolving actual Player nodes and selecting the camera target.

This snapshot is a network-contract change and therefore requires explicit owner approval before implementation. It replaces the accidental use of RoomSnapshot as a carrier for Round-owned elimination state.

### Timer and clock

The host remains the sole timer authority. GameState.PhaseStartedAtTicks is a local process timestamp, not a shared host clock. Do not present it as synchronized time. A client countdown is a separate feature that must use an explicitly designed host-authoritative remaining-time or clock-offset contract.

## 7. Configuration ownership and unresolved RoundCount

Split the current RoomConfigurationData conceptually:

| Current field | Target owner | Notes |
|---|---|---|
| MapId | MatchSettings | Currently effectively fixed to TestArena; dynamic map loading is not part of this design. |
| GameModeId | MatchSettings | “bomb” is a draft label; current integrated behavior is elimination-based. |
| RoundTimeSeconds | MatchSettings | Currently consumed as CombatDurationSeconds. |
| RoundCount | Owner decision required | It is accepted and replicated by Room configuration but unused by runtime. Do not silently map it to first-to-7. |
| SlotsPerTeam | RoomPolicy / Lobby lineup | Capacity/admission policy. |
| SpectatorSlots | RoomPolicy | Capacity/admission policy. |

The UI currently defaults RoundCount to 13 while MatchResult independently ends at first-to-7. Do not assume that RoundCount means best-of-13, a hard maximum number of rounds, or a target score. Draws make those meanings observably different.

Before implementation, the owner must decide one of:

1. Remove/defer RoundCount from the current UI/config until a rule exists.
2. Define it as a hard maximum played-round limit, including a precise tie/draw policy.
3. Define it as another explicit competition rule and rename the field to match that meaning.

Recommendation: option 1 for the first ownership migration. Preserve first-to-7 and avoid presenting an inert setting as functional.

## 8. Alternatives considered

| Option | Benefits | Costs / risks |
|---|---|---|
| A. Keep IsEliminated on RoomParticipant and keep Main counting alive Players | Smallest code diff; no new snapshot. | Room continues to own Round state; Main remains coupled to Room internals; MatchRoster cannot become the stable source of Match identity. |
| B. Frozen MatchRoster + RoundParticipantState + RoundSnapshot | Correct lifetimes; reconnect does not change Match/Round identity; RoomSnapshot becomes semantically clean; spectator state remains available through a purpose-built projection. | Requires a new internal match-local key, a read-only network snapshot and focused migration/testing of UI consumers. |

**Recommend B.** It solves the ownership problem without introducing a global account/participant system. Build it incrementally and preserve the current gameplay rules.

## 9. Migration plan

No implementation is authorized by this proposal. After owner approval, use focused PRs in dependency order:

### Phase 0 — Owner decisions and approved contract

- Confirm MatchParticipantId is match-scoped/internal.
- Confirm reservation expiry means permanent Match forfeit.
- Confirm the current reconnect-after-Prepare policy.
- Decide how to remove or redefine RoundCount.
- Approve the RoundSnapshot network contract and spectator presentation hand-off.
- Keep Bomb rules and Team-to-side mapping explicitly out of scope.

### Phase 1 — Separate Room policy from Match settings

- Introduce distinct RoomPolicy and immutable MatchSettings data models.
- Move SlotsPerTeam and SpectatorSlots to Room policy.
- Copy MapId, GameModeId and CombatDurationSeconds into MatchSettings when Match begins.
- Do not wire RoundCount until its meaning is approved.
- Preserve the current Room start transaction and RoomSnapshot behavior where possible.

### Phase 2 — Extract MatchRoster and stable Match identity

- Create MatchParticipant and MatchParticipantId at committed Match start.
- Freeze Team/Slot from the validated Room lineup.
- Maintain a current PeerId-to-MatchParticipantId index.
- Rebind that index on valid resume; do not create a new Match participant or Round state.
- Discard the roster on Match end or local session reset.
- Add tests for unique IDs, duplicate/unknown PeerIds, rebind, repeated rebind and failed Match-start rollback.

### Phase 3 — Move elimination into RoundRuntime

- Add RoundParticipantState keyed by MatchParticipantId.
- Route authoritative Player elimination from Main to RoundController using the mapped MatchParticipantId.
- Move alive-count calculation and RoundOutcome input out of Main.
- Remove IsEliminated and its mutation/reset APIs from RoomMembership only after all consumers are migrated.
- Add RoundSnapshot and update RoomLobby's eliminated-player presentation/spectating inputs.
- Preserve the current Player node lifecycle and connected/disconnected Prepare behavior.

### Phase 4 — Round index, forfeit and edge-case lifecycle

- Add RoundIndex and enforce the phase transition table.
- Mark MatchParticipant Forfeited on reservation expiry; reevaluate Combat immediately.
- Add tests for timeout, both-empty draw, expiry of the last participant on one Team, expiry in each phase, reconnect in Prepare/Combat/Result and late Spectator snapshot.
- Verify duplicate elimination/timeout callbacks cannot commit two results.

### Phase 5 — Remove compatibility paths and close documentation gaps

- Remove old Room elimination APIs and unused compatibility fields.
- Verify no RoomSnapshot, UI or test still assumes Room owns elimination.
- Update SYSTEM-LIFECYCLE.md, NETWORKING.md and tests to describe the implemented design, not this proposal.
- Keep manual multiplayer acceptance separate from CI evidence.

## 10. Acceptance criteria for the completed migration

### Ownership and invariants

- RoomMembership contains no Round-scoped IsEliminated state.
- MatchRoster freezes Team/Slot at successful Match start and remains stable across PeerId changes.
- RoundParticipantState is keyed by MatchParticipantId and resets only at the approved Round boundary.
- ResumeToken remains an authorization credential and is never used as a primary key.
- Forfeited participants remain represented in Match history but are excluded from alive counts and future rounds.
- Main no longer calculates alive counts or owns Match/Round outcomes.
- Spawn failure rolls back without leaving Room/Match/Round partially active.

### Player-visible and network behavior

- Existing Prepare → Combat → Result flow, elimination, first-to-7 score and three-round side rotation remain unchanged.
- Valid reconnect preserves the same Match participant and applies the approved per-phase reset policy.
- Eliminated-player spectating and ordinary Spectator target selection continue to work.
- A late-joining Spectator receives the current phase and elimination presentation state.
- Clients cannot mutate authoritative Match/Round state.
- Match end despawns all Player nodes, clears Match/Round runtime and returns Room to Lobby.

### Required automated evidence

- Unit tests: MatchRoster identity/rebind, RoundParticipantState reset, RoundOutcome, MatchScore, SideRotation, MatchResult and forfeit semantics.
- Single-process lifecycle: start rollback, full phase loop, duplicate/stale callbacks, all-phase cleanup and reconnect policies.
- Separate-process Host/Client E2E: phase/state snapshot, elimination, reset, side rotation, reconnect in each phase, reservation expiry and late Spectator.
- CI must pass on the exact PR head SHA. CI does not replace separate-machine/manual acceptance.

## 11. Non-goals

- No account identity, persistent user profile, database or cross-session Player identity.
- No change to ResumeToken format or reconnect security model.
- No host migration, matchmaking, dedicated server or custom generic replication framework.
- No Bomb objective implementation, attacker/defender mapping or new timeout gameplay rule.
- No client movement prediction, synchronized countdown/HUD or scoreboard UI.
- No blanket rewrite of Main, RoomLobby, MatchController or RoundController.
- No merge or direct change to main.

## 12. Source map

- [AGENTS.md](../AGENTS.md)
- [WORKFLOW.md](WORKFLOW.md)
- [SYSTEM-LIFECYCLE.md](SYSTEM-LIFECYCLE.md)
- [NETWORKING.md](NETWORKING.md)
- [RoomParticipant.cs](../scripts/lobby/RoomParticipant.cs)
- [RoomMembership.cs](../scripts/lobby/RoomMembership.cs)
- [RoomLobby.cs](../scripts/lobby/RoomLobby.cs)
- [MatchController.cs](../scripts/match/MatchController.cs)
- [RoundController.cs](../scripts/round/RoundController.cs)
- [GameState.cs](../scripts/round/GameState.cs)
- [Main.cs](../scripts/Main.cs)
- [NetworkSessionLifecycleTest.cs](../tests/NetworkSessionLifecycleTest.cs)
- [NetworkPeerIntegrationTest.cs](../tests/NetworkPeerIntegrationTest.cs)
