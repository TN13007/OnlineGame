# Room–Match–Round Ownership Contract

> **Status:** Owner-approved design (2026-12-22). Implementation is authorized within the three-PR scope below.
> **Baseline:** `main` at `b54cae13ea2f5976be93a8b0fb449ab61c11e8bf` (2026-12-21).
> **Scope:** Private host/client friend-playtest prototype. This document defines target ownership and migration boundaries; it does not change gameplay, code or the network protocol.

## 1. Decision summary

The current implementation has a working elimination-based Match/Round loop, but participant state is split across the wrong lifetime boundary:

- RoomMembership owns Role, Team, Slot, connection/reservation state and IsEliminated.
- Main reads Room snapshots, counts living Players, coordinates spawn/reset and asks RoundController to resolve.
- RoundController owns phase/timer/authority, but not the participant state needed to answer who remains in the current round.
- IsEliminated is also used by RoomLobby and Main for eliminated-player spectating, so removing it without preserving a client-facing presentation projection would break an existing feature.

**Recommended target:** Room owns membership, connection and editable Lobby lineup; Match owns MatchPlayerId, a frozen MatchRoster, score/side rotation and permanent Match participation/forfeit; Round owns per-Round elimination state, phase, timer and outcome. Reconnect is authenticated by Room but rebinds the stable MatchPlayerId in Match. Round never keys its state by PeerId.

Use **three focused implementation PRs** under the owner-approved contract: (1) MatchPlayerId identity and PeerId mapping; (2) move elimination and Prepare reset to MatchRoster/Round; (3) reservation expiry as forfeit + immediate Round reevaluation. Preserve the current gameplay rules. Do not add a new RoundSnapshot/countdown protocol in this migration.

Keep existing MatchController, RoundController, RoomLobby and plain C# helper pattern. Add only the minimum domain data types needed by those boundaries; do not create a generic gameplay framework.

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
│   │   └── MatchPlayer
│   │       ├── MatchPlayerId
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

### 3.2 Match owns identity, a frozen roster and immutable settings

MatchController owns:

- MatchSettings captured from the accepted Room setup.
- A frozen MatchRoster of Player participants only; Spectators are not roster members.
- A stable MatchPlayerId allocated once for each Player when Match starts successfully.
- A current mapping between MatchPlayerId and PeerId. PeerId is the current transport binding and can change on reconnect.
- Match score, physical side rotation, match-completion rule and permanent forfeit status.

MatchPlayer contains its stable MatchPlayerId, frozen Team/Slot and Match participation status. It does not own a Player node, ResumeToken or transport object.

Room continues to own the reconnect credential and reservation validation. On a valid resume, Room validates the ResumeToken and resolves the reserved room member; it then notifies Match to rebind that same MatchPlayerId to the new PeerId. **ResumeToken is not the MatchPlayerId and is not itself an identity.** It is a bearer credential that authorizes reclaiming a reservation.

Do not create another generic ParticipantId alongside MatchPlayerId. MatchPlayerId is the only stable player key needed for the lifetime of this Match. It is match-scoped and discarded when the Match ends.

### 3.3 Round owns state that resets at the Round boundary

RoundController owns:

- RoundIndex, starting at 1 for each Match.
- RoundPhase and phase transition rules.
- RoundParticipantState keyed only by MatchPlayerId.
- The authoritative elimination state for the current Round.
- Round timer, outcome and reset coordination.

Round never reads RoomMembership or looks up participants by PeerId. It receives MatchPlayerId values and asks Match for the immutable Team/Slot and current connection binding only when Main needs to act on a Player node.

Prepare reset is initiated from the frozen MatchRoster, not from the set of currently connected Room participants. All non-forfeited MatchPlayers are reset, including disconnected reserved Players. Their server-side Avatar is reset to the normal spawn position and health, but remains non-controllable until reconnect. Main still performs the actual PlayerController operations; it does not decide who is eligible for reset or calculate alive counts.

## 4. Identity contract

Do not conflate these concepts:

| Concept | Meaning | Lifetime |
|---|---|---|
| PeerId | Current ENet connection identifier used for RPC routing and Player ownership. | Transient; may change on reconnect. |
| ResumeToken | Secret bearer credential authorizing a valid reservation claim. | Secret and session-scoped; never a participant identifier. |
| MatchPlayerId | Stable key for one Player in one active Match. | Created when MatchRoster is committed; survives PeerId rebind; discarded when Match ends. |
| PlayerController | Avatar/character node in the scene tree. | Server may retain the same node through a valid reconnect; elimination can destroy it while the MatchPlayer remains. |
| RoomParticipant | Server-owned record of room membership. | Exists while membership/reservation exists; currently stored by PeerId. |

**Recommendation:** create exactly one MatchPlayerId per Player when the Match begins. Use a server-generated match-local integer for this prototype. Keep the identity internal to host Match/Round runtime; do not add an account ID, global participant ID or new RoomSnapshot identity field.

On reconnect, Room validates ResumeToken, then Match changes only the mapping MatchPlayerId → PeerId. RoundParticipantState remains keyed by the same MatchPlayerId and is not reset merely because the connection changed.

ResumeToken does not replace MatchPlayerId: it proves possession of the session-scoped credential required to reclaim a reservation; it is resolved server-side to the reserved member and then to the existing MatchPlayerId.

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

- **Eliminated:** Round-scoped. A Player can be eliminated once in a Round. It stays eliminated until the next Prepare reset.
- **Disconnected but reserved:** Room connection state only. The MatchPlayer remains in MatchRoster during the 30-second reservation. Its Avatar stays stationary and vulnerable; it can still be eliminated while disconnected.
- **Forfeited:** Match-scoped terminal state. When reservation expires, mark the MatchPlayer Forfeited so it cannot be reset or reintroduced in a later Round. Also mark its RoundParticipantState eliminated for the current Round and immediately reevaluate the Round if the current phase is Combat.

Forfeited and Eliminated must not be conflated. Eliminated resets each Prepare; Forfeited does not. This two-level state is necessary because the frozen MatchRoster survives after Room membership/reservation is removed. Without the Match-scoped terminal state, a later Prepare that iterates the roster could accidentally revive a participant whose reservation expired.

If reservation expires during Prepare or Result, mark the MatchPlayer Forfeited immediately; the next Combat uses the updated eligible roster. If it expires during Combat and removes the final eligible Player from a Team, reevaluate and resolve immediately rather than waiting for another elimination or the Combat timer.

The current expiry path removes Room membership, sets the retained Avatar OwnerPeerId to 0 and leaves the node until normal Match-end cleanup. Preserve that scene cleanup behavior in this migration unless a separate gameplay decision changes it.

### 5.4 Prepare reset and reconnect

Prepare reset iterates the frozen MatchRoster, not only connected RoomMembership entries:

- Reset every non-forfeited MatchPlayer's elimination state, health and spawn position, including Players currently disconnected but still within the reservation grace period.
- A disconnected Player's retained server-side Avatar is reset to its normal spawn/health but remains non-controllable. The Player does not receive input while offline.
- Reconnect in Prepare or Combat rebinds MatchPlayerId to the new PeerId. It does not mutate RoundParticipantState or cause an extra reset.
- If reconnect occurs after Prepare reset has already run, the Player has already been reset with the rest of MatchRoster and can resume the current Round from the reset state. There is no stale previous-Round health/position to carry forward.
- If reservation has expired, the MatchPlayer is Forfeited and cannot reconnect into the active Match.

This owner-approved decision deliberately supersedes the earlier disconnected-player reset policy recorded in Issues #16 and #20: if a disconnected-but-reserved Player was killed during the previous Round, that Player is reset for the next Round even while still offline. The same retained Avatar is restored; no controllable duplicate is created. It remains non-controllable and stationary until a valid reconnect. A reservation that expires before the Prepare reset is terminally Forfeited and is not reset. Add tests for this policy, reconnect during Prepare, after the Prepare reset, and during Combat.

### 5.5 Round outcome and Match scoring

Preserve the existing elimination slice:

- If Team A has no eligible non-eliminated participant and Team B has at least one, Team B wins; vice versa for Team A.
- If both teams have no eligible participant, the result is Draw.
- If the Combat timer expires while both teams still have participants, result is Draw.
- A Draw awards no MatchScore point but counts as a played Round for SideRotation.
- SideRotation swaps physical sides after every three played rounds.
- MatchResult ends the Match when a team reaches seven points.

“Eligible participant” means a non-forfeited MatchPlayer whose RoundParticipantState is not eliminated. A disconnected participant with a valid reservation still counts; a forfeited participant does not.

Bomb plant/defuse, Defender timeout wins and Team A/B-to-Attacker/Defender mapping are outside this migration. The current UI label “Bomb objective (draft)” is not proof that Bomb rules are implemented.

## 6. Replication and presentation contract

Do **not** add a new RoundSnapshot, synchronized countdown timestamp or full Round replication protocol as part of this refactor. There is no concrete HUD/countdown consumer yet, and the current reliable phase RPC plus BroadcastCurrentPhase() on Room changes is enough for the existing phase presentation.

However, eliminated-player spectating is an existing client feature. Moving authoritative IsEliminated out of RoomMembership must not silently break it.

For this migration:

- RoundRuntime is the sole authoritative owner of elimination state, keyed by MatchPlayerId.
- Preserve the existing client-facing elimination presentation through the current RoomSnapshot delivery path as a **compatibility projection** generated from Match/Round state. It is a presentation copy only, not a RoomMembership field or source of truth.
- Client-side RoomLobby/UI may consume a read-only participant-presentation view to decide whether the local Player is eliminated and which teammates are alive. It must not write elimination state back to Room or Round.
- A late-joining Spectator must receive the current elimination presentation as part of the existing full RoomSnapshot projection, in addition to the current phase broadcast.
- Do not add MatchPlayerId or ResumeToken to RoomSnapshot. PeerId remains the current connection projection.

This keeps the existing spectator behavior and avoids a new network contract during the ownership migration. A dedicated RoundSnapshot may be reconsidered later when a concrete HUD, scoreboard, round history or late-join consumer needs data beyond the existing phase and participant presentation. If the compatibility projection cannot preserve the feature without coupling Room back to Round ownership, pause the migration and redesign the presentation hand-off rather than dropping spectating silently.

## 7. Configuration ownership and RoundCount

Split the current RoomConfigurationData conceptually:

| Current field | Target owner | Notes |
|---|---|---|
| MapId | MatchSettings | Currently effectively fixed to TestArena; dynamic map loading is not part of this design. |
| GameModeId | MatchSettings | “bomb” is a draft label; current integrated behavior is elimination-based. |
| RoundTimeSeconds | MatchSettings | Currently consumed as CombatDurationSeconds. |
| RoundCount | Presentation/configuration metadata only | Does not decide when Match ends. First-to-7 remains authoritative. |
| SlotsPerTeam | RoomPolicy / Lobby lineup | Capacity/admission policy. |
| SpectatorSlots | RoomPolicy | Capacity/admission policy. |

RoundCount is currently accepted and replicated by Room configuration but unused by runtime. For this migration, preserve it only as presentation/configuration metadata; do not map it to best-of-N, a hard round limit or target score. MatchResult continues to end the Match when a team reaches seven points. A Draw does not award a point but counts as a played Round for SideRotation.

If the UI later presents RoundCount as a functional competition rule, define that rule separately and rename the field to match its actual semantics. Do not combine that gameplay change with this refactor.

## 8. Alternatives considered

| Option | Benefits | Costs / risks |
|---|---|---|
| A. Keep IsEliminated on RoomParticipant and keep Main counting alive Players | Smallest code diff; no new snapshot. | Room continues to own Round state; Main remains coupled to Room internals; MatchRoster cannot become the stable source of Match identity. |
| B. Frozen MatchRoster + RoundParticipantState + existing RoomSnapshot compatibility projection | Correct lifetimes; reconnect does not change Match/Round identity; spectator presentation remains available without a new RPC/snapshot contract. | Requires a match-local key, a read-only projection boundary and focused migration/testing of UI consumers. |

**Recommend B.** It solves the ownership problem without introducing a global account/participant system. Build it incrementally and preserve the current gameplay rules.

## 9. Migration plan

The owner approved this target contract on 2026-12-22. Use three focused PRs in dependency order; each PR must stay within its scope and pass the acceptance gates below.

### PR 1 — MatchPlayerId identity and PeerId mapping

- Create one MatchPlayerId for each Player when Match start is committed.
- Build the frozen MatchRoster from the validated Room lineup, assigning stable MatchPlayerId, Team and Slot.
- Maintain MatchPlayerId-to-PeerId mapping at Match level.
- Room continues to validate ResumeToken and reservation ownership; a successful resume triggers Match to rebind the same MatchPlayerId to the new PeerId.
- Do not change Round elimination ownership in this PR.
- Preserve transactional spawn rollback.
- Tests: unique ID allocation, initial mapping, positive-to-positive PeerId rebind, repeated reconnect, invalid/duplicate claims and Match-start rollback.

### PR 2 — Move elimination ownership to Round and reset from MatchRoster

- Add RoundParticipantState keyed by MatchPlayerId.
- Route authoritative Player elimination from Main to Round using MatchPlayerId.
- Move alive-player/team counting and RoundOutcome input out of Main; Round derives eligible alive counts from its own state plus frozen Match team assignments.
- Move IsEliminated out of RoomMembership and remove its mutation/reset APIs after all consumers are migrated.
- Prepare reset iterates all non-forfeited MatchRoster entries, including disconnected reserved Players; reset their server-side Avatar health/position while keeping them non-controllable.
- Preserve eliminated-player spectating through the existing RoomSnapshot compatibility projection, generated from Round state. Do not introduce a separate RoundSnapshot/countdown protocol.
- Tests: normal elimination, elimination idempotency, disconnected Player reset, reconnect during Prepare, reconnect after Prepare reset, reconnect during Combat, current and late-joining Spectator presentation.

### PR 3 — Reservation expiry becomes forfeit + Round reevaluation

- When Room reservation expires, map the removed membership to its MatchPlayerId.
- Mark the MatchPlayer Forfeited (terminal for this Match) and mark it eliminated in the current Round.
- If Combat is active, reevaluate Round immediately; if a Team has no eligible Player left, resolve without waiting for another event or timer expiry.
- If expiry occurs during Prepare or Result, exclude the Forfeited MatchPlayer from future reset and Round alive counts.
- Preserve the current retained-Avatar cleanup policy unless separately approved.
- Tests: expiry with another teammate alive, expiry of the last eligible Player on a Team during Combat, expiry in Prepare and Result, no resurrection at next Prepare, repeated expiry callback and Match end cleanup.

Do not combine Bomb objective rules, attacker/defender mapping, new Match-end scoring rules or UI/countdown work with these PRs.

## 10. Acceptance criteria for the completed migration

### Ownership and identity

- RoomMembership contains no authoritative Round-scoped IsEliminated state.
- MatchRoster freezes Team/Slot at successful Match start and assigns exactly one stable MatchPlayerId per Player.
- Match maintains the current MatchPlayerId-to-PeerId binding; reconnect changes only that binding.
- ResumeToken remains a secret authorization credential and is never used as a primary key or exposed in snapshots.
- RoundParticipantState is keyed by MatchPlayerId and cannot be rekeyed by PeerId changes.
- Forfeited participants are terminal for the Match and cannot be reset or counted in future Rounds.
- Main no longer calculates alive counts or owns Match/Round outcomes.
- Spawn failure rolls back without leaving Room/Match/Round partially active.

### Player-visible and network behavior

- Existing Prepare → Combat → Result flow, elimination, first-to-7 score and three-round side rotation remain unchanged.
- Prepare resets every non-forfeited MatchPlayer, including disconnected reserved Players; offline Avatars remain non-controllable.
- Valid reconnect in Prepare/Combat/Result preserves MatchPlayerId and resumes with the correct current-Round state.
- Reservation expiry marks the MatchPlayer Forfeited, eliminates them from the current Round and reevaluates Combat immediately when relevant.
- Eliminated-player spectating and ordinary Spectator target selection continue to work.
- Late-joining Spectators receive current phase and elimination presentation through existing replication; no new RoundSnapshot/countdown is required for this migration.
- Clients cannot mutate authoritative Match/Round state.
- Match end despawns all Player nodes, clears Match/Round runtime and returns Room to Lobby.

### Required automated evidence

- Unit tests: MatchRoster identity/rebind, RoundParticipantState reset, RoundOutcome, MatchScore, SideRotation, MatchResult and forfeit semantics.
- Single-process lifecycle: start rollback, full phase loop, duplicate/stale callbacks, all-phase cleanup and reconnect policies.
- Separate-process Host/Client E2E: phase and elimination presentation, disconnected reset, reconnect in Prepare/Combat/Result, reservation expiry, late Spectator and Match completion.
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
