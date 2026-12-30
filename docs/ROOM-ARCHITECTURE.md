# Room Architecture

**Integrated baseline reviewed:** `main` at `76b8a85918399e7bd9d6329d628c61889d8feb19` (2026-12-29).
**Status:** as-built analysis. Recommendations are proposals only; this document does not authorize a Room/Main refactor or network/protocol changes.
**Related:** [SUBSYSTEM-ARCHITECTURE-REVIEW.md](SUBSYSTEM-ARCHITECTURE-REVIEW.md), [MATCH-ARCHITECTURE.md](MATCH-ARCHITECTURE.md), [NETWORKING.md](NETWORKING.md), [SYSTEM-LIFECYCLE.md](SYSTEM-LIFECYCLE.md), [DEPENDENCY-MATRIX.md](DEPENDENCY-MATRIX.md).

## 1. Room is a logical session boundary, not a World object

Room owns who is currently admitted to one running game session, each participant’s Room role and Lobby Team/Slot assignment, the Room configuration, lineup/configuration locks, reconnect reservations and the Lobby/Match lifecycle transition. It is not a spatial entity in the map and has no world transform, collision or physical representation.

The current visible Room interface is `RoomLobby : CanvasLayer`, authored in `scenes/ui/room_lobby.tscn`. It is a screen-space Lobby panel. It displays Room state and accepts user requests; hiding or replacing this CanvasLayer must not erase the authoritative Room membership or reservations.

| Concern | Current owner | Kind |
|---|---|---|
| Participant membership keyed by current PeerId | `RoomMembership` | Plain C# Room state |
| Role, Team and Slot during Room/Lobby | `RoomMembership` / `RoomParticipant` | Plain C# Room state |
| ResumeToken and 30-second disconnected Player reservation | `RoomMembership` | Plain C# Room state |
| Pending reconnect while the previous PeerId is still connected | `RoomLobby` | Host-side connection handoff workflow |
| Room map/mode/time/round-count/slot capacities and config lock | `RoomConfiguration` | Plain C# configuration state |
| Session active, Lobby/Match phase and pending start/end transitions | `RoomLifecycle` | Plain C# lifecycle state |
| RoomSnapshot/config JSON serialization | `RoomReplication` | Plain C# serialization adapter |
| RPC endpoints, sender validation, orchestration, UI state and messages | `RoomLobby` | Godot scene facade/coordinator with mixed responsibilities |
| Lobby controls, slot widgets, spectator list and status text | `RoomLobby` + `LobbySlot` Controls | Presentation |
| MatchPlayerId, frozen Match identity, score and wallet | `MatchController` / `MatchRoster` / Match runtimes | Separate Match subsystem; Room does not own these |
| Player Avatar creation and lifecycle | `MatchAvatarManager` | Separate world-spawn/registry owner |
| Round elimination and phase | `RoundController` | Separate Round subsystem; Room receives only a presentation projection where needed |

## 2. Room state model

### RoomParticipant

`RoomParticipant` records:
- `PeerId`: the current connection route for this Room participant;
- `Role`: `Player` or `Spectator`;
- `Team` and `Slot`: valid for Players, `-1` for Spectators;
- `IsConnected`: whether the current Room participant is connected.

RoomParticipant is a mutable data object internally. `RoomMembership.TryGetParticipant`, `GetPlayerSnapshot` and `GetSnapshot` return cloned participant objects/collections so callers cannot mutate the canonical membership by editing a returned object. The deterministic tests cover this copy boundary.

Room role is not Match identity. A Lobby Player receives a MatchPlayerId only when the Match roster is created. A Room Spectator is not included in that roster. A Spectator who joins after Match start remains a Room participant but does not gain a MatchPlayerId or Player Avatar merely by joining the Room.

### RoomMembership

`RoomMembership` is engine-independent and owns:
- participants indexed by current PeerId;
- ResumeToken → PeerId and PeerId → ResumeToken indexes;
- disconnected reservation expiry timestamps;
- whether the Lobby lineup is locked.

Its operations cover adding/removing Player or Spectator participants, balancing new Players into the currently less-populated Team, validating/moving Team/Slot assignments, changing role, locking a valid lineup, issuing/claiming ResumeTokens, reserving disconnected Players, expiring reservations and returning copied snapshots.

When a Player successfully resumes with a valid unexpired token, RoomMembership moves the same RoomParticipant record from its old PeerId key to the new PeerId key. It preserves Role, Team and Slot, marks the participant connected and rekeys the token index. That operation changes Room routing identity; Main separately asks MatchRoster and MatchAvatarManager to rebind the Match identity and Avatar.

### RoomConfiguration

`RoomConfiguration` is plain C# and returns cloned `RoomConfigurationData` values. Its current supported values are constrained to one map (`test_arena`) and one mode (`bomb`), round time 30–300 seconds, RoundCount 1–30, team slots 1–6 and spectator slots 0–6. It also checks that configured Team slots do not exceed authored map spawn counts, that a capacity reduction does not remove an occupied Player slot, and that spectator capacity does not fall below current Spectator membership.

Current defaults are `test_arena`, `bomb`, 120 seconds per Round, `RoundCount = 13`, two Player slots per Team and six Spectator slots.

There is an important as-built configuration gap:
- `RoundTimeSeconds` is consumed by Main when it builds the MatchRuleset timing and configures RoundController.
- `SlotsPerTeam` and `SpectatorSlots` constrain membership, lineup validation and admission.
- `MapId` and `GameModeId` are validated against the single supported values, but Main currently creates the Bomb ruleset with the literal `test_arena` and Bomb mode rather than selecting content from a dynamic Room catalog.
- `RoundCount` is validated, serialized, restored and displayed in Lobby, but no runtime consumer was found that copies it into MatchRuleset, MatchRuntime or RoundController. Current Match completion is first Team to seven points, not the Lobby RoundCount field. The displayed `13 rounds` value must not be treated as an active Match-end rule.

### RoomLifecycle

`RoomLifecycle` is a plain C# transition state holder. It owns session active/inactive, `Lobby`/`Match` phase and pending start/end transition guards. Start is valid only from an active Lobby with no pending transition; end is valid only from an active Match with no pending transition. `CompleteStart/CompleteEnd` move phase only when the prior transition was pending and the matching operation succeeds. Failed completion releases the pending guard without falsely advancing the phase.

It does not own the Match rules, Round phase/timer, Player nodes or network peer. It coordinates the Room’s own transition status while Main and the relevant feature owners perform the cross-system work.

## 3. RoomLobby composition: current responsibilities and UI

```text
RoomLobby : CanvasLayer
├── RoomMembership       (plain C# state)
├── RoomConfiguration   (plain C# config)
├── RoomLifecycle       (plain C# transitions)
├── RoomReplication     (plain C# JSON adapter)
├── pending resume handoff map / presentation flags
├── LobbyPanel : Control
│   ├── configuration summary/editor
│   ├── Team A / Team B LobbySlot Controls
│   ├── Spectator list
│   ├── role and Host action buttons
│   └── status text
└── Room RPC request/response handlers
```

The helper objects reduce the amount of raw membership/configuration/lifecycle logic held directly in RoomLobby, but they are ordinary fields constructed by RoomLobby, not independent scene Nodes with their own lifecycle. RoomLobby still combines:
- binding UI controls and responding to user input;
- RPC endpoints and Host sender validation;
- Room join, role change, slot move, config/lineup lock and start/end request handling;
- ResumeToken distribution and the pending-resume handoff while an old peer has not disconnected;
- RoomSnapshot construction/serialization/broadcast;
- Room status and Lobby control rendering;
- events that ask Main to perform Match/Avatar/Round/Vision work.

This is a verified responsibility concentration in a 1,465-line `RoomLobby.cs`. It is a maintainability concern, not evidence that the current Lobby workflow is malfunctioning. Do not interpret it as permission to split it into a generic RoomManager, UI event bus or a large collection of tiny Nodes.

## 4. Join and admission flow

### New Player admission

1. The Client submits `RequestJoinRoom(role, resumeToken)` to Host; the Host path handles its local request directly.
2. The RoomLobby RPC reads `Multiplayer.GetRemoteSenderId()` rather than trusting a client-supplied PeerId.
3. Host validates active Room, requested role, participant capacity and current Room phase/locks.
4. For a Player request, admission is allowed only in Lobby and while lineup is unlocked. RoomMembership assigns a free Team/Slot and creates a unique ResumeToken.
5. The Host broadcasts the public RoomSnapshot and privately returns the ResumeToken to that Player.

### Spectator admission

Room admits Spectators within configured capacity, including after Match start when a late peer joins. Spectators have no Team/Slot assignment and are not inserted into MatchRoster. During Match, a peer that presents a non-empty but invalid/expired Player ResumeToken may be admitted as Spectator if a Spectator slot remains; Room clears the token on that fallback.

New Player admission after Match starts is explicitly rejected. A valid disconnected Player reservation may still be reclaimed during Match.

### Role and lineup changes

- A participant may request their own role change; Host may also change a participant role. Role change is allowed only in Lobby while lineup is unlocked.
- Changing Player to Spectator releases the Player ResumeToken/reservation and clears Team/Slot.
- Changing Spectator to Player allocates a free Team/Slot and creates a new ResumeToken. A failed token creation rolls the role change back.
- A Player can request moving their own slot; Host can move any Player. Moves are allowed only in Lobby before lineup lock and cannot occupy another Player’s slot.
- Host may lock a lineup only if it contains at least one Player, every Player has a valid unique Team/Slot, and configured slots fit both teams’ authored spawn points.
- Configuration changes are Host-only and Lobby-only. Configuration lock and lineup lock are separate Room controls.

## 5. Reconnect reservation and token flow

ResumeToken and PeerId solve different problems:
- PeerId is a transport route that can change when a Client reconnects.
- ResumeToken is a private Room-issued credential that proves the caller may reclaim one disconnected Player reservation.
- MatchPlayerId is created separately by MatchRoster and survives a successful Room rebind; it is never placed in RoomSnapshot.

The current flow has two distinct 30-second windows:

1. **Pending old-connection handoff:** if a reconnect request presents a valid token while the previous PeerId is still connected in RoomMembership, RoomLobby stores a pending request keyed by that previous PeerId. It waits for that old connection to close. This pending request expires after 30 seconds; it is not yet the disconnected Player reservation.
2. **Disconnected Player reservation:** when Host receives the old peer disconnect, RoomLobby calls `TryReserveDisconnectedPlayer`. The Player remains in RoomMembership with `IsConnected = false` and its original role/team/slot; the reservation expires 30 seconds after this disconnect.
3. **Successful claim:** `TryResumePlayer` checks token, Player role, disconnected state, expiry and that the new PeerId is not already occupied. It moves the same participant record to the new PeerId and returns the old PeerId. RoomLobby emits `PlayerResumed(oldPeerId,newPeerId)`; Main uses this to rebind MatchRoster and MatchAvatarManager.
4. **Expiry:** RoomMembership removes the reserved participant and token at or after the expiry boundary. RoomLobby emits `PlayerReservationExpired(oldPeerId)`; Main then applies terminal Match Forfeit, releases the same Avatar via MatchAvatarManager and informs Round.

The current automated Room tests cover successful resume at 5 and 29 seconds, rejection after the 30-second expiry, same-PeerId reclaim, duplicate claim rejection, preservation of Team/Slot, repeated disconnect not extending an existing reservation, and cleanup of disconnected reservations at Match end.

Room does not directly create, suspend, move or free the Player Avatar. It reports membership/resume facts; Main coordinates MatchRoster and MatchAvatarManager.

## 6. RoomSnapshot: public projection vs private credential

`RoomSnapshot` contains:
- Room phase;
- cloned Room configuration;
- lineup and config lock states;
- participant snapshots with PeerId, Role, Team, Slot, IsConnected and IsEliminated.

It deliberately does **not** contain ResumeToken or MatchPlayerId. ResumeToken is sent separately to the owning peer through an Authority RPC. MatchPlayerId remains internal to MatchRoster. Automated tests assert that serialized RoomSnapshot contains neither value and that a reservation snapshot retains `IsConnected = false` without exposing the token.

`IsEliminated` on `RoomParticipantSnapshot` is not canonical Room state. The type comment states it is presentation data from Round. On Host, RoomLobby queries a Main-supplied elimination resolver when it composes snapshots; on Client, RoomLobby stores the latest value by PeerId for Spectator target/UI eligibility. This is a deliberate cross-subsystem presentation projection, not Room taking ownership of elimination.

`RoomReplication` is a JSON serializer/deserializer. It does not own membership, issue tokens, validate a join request or decide whether a snapshot is authoritative. RPC authority and the Host-side request handlers provide the transport and permission boundary.

On a Client, `ReceiveRoomSnapshot` applies the received participant projection through `RoomMembership.Replace`. That method rebuilds the visible participant map and lineup-lock value; it does not restore ResumeToken indexes or reservation expiry state. The Client-side `RoomMembership` is therefore a read model for Lobby/UI queries, not an independently authoritative membership or reconnect-reservation owner. Do not call Host membership commands against that Client copy and assume they can authorize a Room change.

## 7. Dependencies and communication contracts

| Consumer / caller | Room capability consumed | How it communicates | What Room does not provide |
|---|---|---|---|
| Main | Player snapshot for candidate MatchRoster, match lifecycle events, old/new PeerId on resume, expired reservation PeerId, MatchActive state | Explicit events and query methods | MatchPlayerId, Avatar Node, score, wallet or Round phase |
| NetworkConnection / Main | Peer connected/disconnected notification | Main calls `RoomLobby.RemovePeer(peerId)` after transport event | ENet peer lifecycle or reconnect transport retry |
| Lobby UI | Participant/configuration/lock state, own role, slot arrangement, join and Host actions | Direct RoomLobby facade methods and button/drag events | Canonical Match/Round state |
| Other clients | Room participant/config/lock/elimination presentation | Reliable RoomSnapshot RPC | ResumeToken, MatchPlayerId or private wallet |
| MatchRoster | Frozen Player seed values at Match start | Main converts Room Player snapshot into `MatchPlayerSeed[]` | Stable Match identity; MatchRoster allocates it |
| MatchAvatarManager | Participant connection status and initial PeerId/Team/Slot information | Main coordinates Avatar creation, suspend/rebind/reset/release | Direct Avatar ownership or physical spawn behavior |
| RoundController / Match | Reservation expiry consequences and participant facts | Main maps Room expiry/rebind to Forfeit/elimination | Round elimination rules or Match Forfeit state |
| Bomb/Vision/Spectating | Room roles, current connected Player set and elimination presentation projection | Main/feature consumers query Room facade | Objective state, Vision geometry or camera actor lifecycle |

The principal dependency direction is one-way: Room admits and describes participants; Match snapshots the Player lineup when a Match begins. After that point MatchRoster is authoritative for frozen Team/Slot/MatchPlayerId while Room continues to own current connection membership and the reconnect reservation. Neither Room nor Match should replace the other’s canonical state.

## 8. Logic, presentation, world and network split

| Layer | Current implementation | Notes |
|---|---|---|
| Room rules/state | `RoomMembership`, `RoomConfiguration`, `RoomLifecycle` | Plain C#; no Node, transform, sprite, physics or transport dependency |
| Snapshot contract | `RoomParticipant`, `RoomParticipantSnapshot`, `RoomConfigurationData`, `RoomSnapshot` | Data-transfer/projection objects; Snapshot adds Round elimination presentation data |
| Serialization | `RoomReplication` | JSON encode/decode only |
| Screen presentation | `RoomLobby : CanvasLayer`, `LobbySlot`, `room_lobby.tscn` | Lobby UI, summary, settings editor, team slots, spectator list and status messages |
| Request/authority adapter | `RoomLobby` RPC methods | AnyPeer requests are accepted only on Host and handled using remote sender identity; snapshots/tokens use Authority RPCs |
| World actor | None | Room has no world-space object or collision representation |
| Cross-system workflow | `Main` | Bridges Room events to Match, MatchAvatarManager, Round, Bomb/Vision and Network-related behavior |

The Room UI is not a World object. The `LobbySlot` Control is a visual/editing representation of a Room participant’s slot; drag/drop does not itself become the source of truth. Host-side `RoomMembership.TryMovePlayer` validates the move and the resulting RoomSnapshot updates every peer’s view.

## 9. Findings and risks

| Finding | Evidence | Consequence | Direction to consider |
|---|---|---|---|
| RoomLobby combines multiple boundaries | One 1,465-line CanvasLayer handles UI, RPCs, sender checks, request workflows, token handoff, snapshot building and events | UI or RPC changes can touch Room coordination code; unit testing the facade is harder than testing the plain C# helpers | Later assess a narrow Room application/coordinator boundary and a Lobby view adapter, preserving RoomLobby’s public scene contract and Host validation. This is a proposal, not a new implementation target yet |
| RoundCount is a displayed but unused runtime setting | It is serialized, validated and shown in Lobby; no consumer was found in MatchRuleset/MatchRuntime/RoundController construction. MatchRuntime currently ends first-to-seven | Host may believe changing the value alters Match length even though it does not affect Match completion | Decide whether this control should be removed, renamed/documented as non-binding, or wired into an approved Match scoring rule. Do not implement an interpretation without owner decision |
| MapId/GameModeId are not yet a dynamic selection contract | RoomConfiguration accepts only `test_arena` and `bomb`; Main currently constructs the Bomb preset with those literal values | The fields look extensible but currently represent one supported setup rather than a selectable content pipeline | Keep single-option validation until map/mode selection is an approved feature; then route through explicit catalog/definition data |
| RoomSnapshot includes non-Room elimination data | Snapshot composes `IsEliminated` through a resolver supplied by Main | Room replication mixes canonical Room facts with a read-only Round presentation projection | Keep provenance explicit; if more cross-feature presentation fields accumulate, consider a dedicated view projection rather than expanding RoomParticipant |
| Client RoomMembership is a snapshot read model, not a reservation authority | `ReceiveRoomSnapshot` calls `RoomMembership.Replace`; that rebuilds participants/lineup lock but not ResumeToken indexes or expiry timestamps | The same helper type exists on Host and Client, but only Host owns valid membership/token/reservation mutations | Keep Host-only command paths explicit; if client-side behavior grows, use a distinct read-only projection rather than pretending both instances have equal authority |
| RoomLobby owns pending reconnect handoff in addition to membership reservations | `_pendingResumeRequests` lives in RoomLobby while the actual disconnected reservation/token indexes live in RoomMembership | Two related but distinct timers/state owners can be confused and are harder to reason about in one large facade | Preserve the distinction in docs/tests; if extracted later, keep pending old-peer handoff separate from the canonical Room reservation |
| Room helper objects are not independent lifecycle Nodes | `RoomLobby` constructs them as private fields and owns all call sequencing | Unit boundaries exist for deterministic state rules, but facade still owns start/stop/transport/presentation sequence | Prefer keeping plain C# helpers; do not turn every helper into a Node just to make the tree look modular |

These are structural concerns and an as-built configuration gap, not claims that current admission, role changes or token validation are failing.

## 10. Verification evidence and limits

`NetworkSessionLifecycleTest` currently covers:
- Player/Spectator admission, spectator capacity, copied participant query results, valid lineup and duplicate slot rejection;
- Player/Spectator role changes and config validation, including rejection of reducing a capacity below occupied slots;
- RoomLifecycle Host creation, start/end transition guards and state change;
- RoomSnapshot JSON round-trip and rejection of payloads that expose ResumeToken or MatchPlayerId;
- reconnect at 5/29 seconds, expiry at the 30-second boundary, duplicate token claim, same-PeerId recovery, repeated-disconnect behavior and cleanup of reservations;
- MatchRoster consuming only the Room Player snapshot and preserving Team/Slot when Room participants are copied/rebound.

`NetworkPeerIntegrationTest` adds a two-process loopback Host/Client Match journey with disconnect/reconnect against the same Match identity/Avatar. It does not prove Radmin/separate-machine behavior, all 18 participant capacity, four-human play or packet-loss/race behavior.

Automated helper assertions do not prove that every Lobby button/drag path is usable, that capacity/performance is verified at the configured maximum, or that Room’s RoundCount field changes Match runtime. Manual Room/role/lineup/reconnect acceptance remains subject to the evidence recorded in [NETWORKING.md](NETWORKING.md) and [GODOT-TESTING.md](GODOT-TESTING.md).

## 11. Non-goals

- No Room membership, capacity, Team/Slot assignment, role, token or 30-second reservation rule changes.
- No Room `WorldObject`, Player Avatar registry or Match identity introduced.
- No new matchmaking, account identity, persistence, server browser or multiple-room hosting.
- No interpretation or implementation of `RoundCount` without an owner decision.
- No dynamic map/mode catalog, universal Room framework, global event bus or generic network request bus.
- No movement of Round elimination or Match Forfeit ownership into Room.

Changes to Room admission, ResumeToken shape, RoomSnapshot fields, authority validation, Room/Match handoff or Lobby scene contract require the approval and verification process in [WORKFLOW.md](WORKFLOW.md).