# Room Architecture

**Integrated baseline reviewed:** main at `3e6c617dd4fb64a68f3bd4d82c5303bc37ee177a` (2026-12-30, PR #110 merged).
**Implementation:** PR #110 (`refactor/68-room-lobby-layers-and-integration`) is integrated.
**Status:** records the integrated Room state owners, UI/Network adapters and three explicit Integration controllers; remaining facade responsibilities and non-goals are described below.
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
| Inbound RPC endpoints, sender validation and Host-validated Room workflows | `RoomLobby` | Godot scene facade / workflow coordinator |
| Outgoing RPC dispatch and multiplayer peer/sender queries | `RoomLobbyNetwork` | Plain C# Network adapter |
| RoomSnapshot/config JSON serialization | `RoomReplication` (through `RoomLobbyNetwork`) | Plain C# serialization adapter |
| Lobby controls, slot widgets, spectator list and status text | `RoomLobbyView` + `LobbySlot` Controls | Presentation adapter / existing scene Controls |
| Peer disconnect, reconnect, reservation expiry and Forfeit integration | `RoomPlayerIntegrationController` | Explicit cross-system integration coordinator |
| Room-driven Match lifecycle and resync integration | `RoomMatchIntegrationController` | Explicit cross-system integration coordinator |
| Spectator targeting, camera and visibility integration | `RoomSpectatorIntegrationController` | Explicit cross-system integration coordinator |
| MatchPlayerId, frozen Match identity, score and wallet | `MatchController` / `MatchRoster` / Match runtimes | Separate Match subsystem; Room does not own these |
| Player Character creation and lifecycle | `MatchCharacterManager` | Separate world-spawn/registry owner |
| Round elimination and phase | `RoundController` | Separate Round subsystem; Room receives only a presentation projection where needed |

## 2. Room state model

### RoomParticipant

`RoomParticipant` records:
- `PeerId`: the current connection route for this Room participant;
- `Role`: `Player` or `Spectator`;
- `Team` and `Slot`: valid for Players, `-1` for Spectators;
- `IsConnected`: whether the current Room participant is connected.

RoomParticipant is a mutable data object internally. `RoomMembership.TryGetParticipant`, `GetPlayerSnapshot` and `GetSnapshot` return cloned participant objects/collections so callers cannot mutate the canonical membership by editing a returned object. The deterministic tests cover this copy boundary.

Room role is not Match identity. A Lobby Player receives a MatchPlayerId only when the Match roster is created. A Room Spectator is not included in that roster. A Spectator who joins after Match start remains a Room participant but does not gain a MatchPlayerId or Player Character merely by joining the Room.

### RoomMembership

`RoomMembership` is engine-independent and owns:
- participants indexed by current PeerId;
- ResumeToken → PeerId and PeerId → ResumeToken indexes;
- disconnected reservation expiry timestamps;
- whether the Lobby lineup is locked.

Its operations cover adding/removing Player or Spectator participants, balancing new Players into the currently less-populated Team, validating/moving Team/Slot assignments, changing role, locking a valid lineup, issuing/claiming ResumeTokens, reserving disconnected Players, expiring reservations and returning copied snapshots.

When a Player successfully resumes with a valid unexpired token, RoomMembership moves the same RoomParticipant record from its old PeerId key to the new PeerId key. It preserves Role, Team and Slot, marks the participant connected and rekeys the token index. That operation changes Room routing identity; RoomPlayerIntegrationController then asks MatchController and MatchCharacterManager to rebind the existing Match identity and Character.

### RoomConfiguration

`RoomConfiguration` is plain C# and returns cloned `RoomConfigurationData` values. Its current supported values are constrained to one map (`test_arena`) and one mode (`bomb`), round time 30–300 seconds, RoundCount 1–30, team slots 1–6 and spectator slots 0–6. It also checks that configured Team slots do not exceed authored map spawn counts, that a capacity reduction does not remove an occupied Player slot, and that spectator capacity does not fall below current Spectator membership.

Current defaults are `test_arena`, `bomb`, 120 seconds per Round, `RoundCount = 13`, two Player slots per Team and six Spectator slots.

There is an important as-built configuration gap:
- `RoundTimeSeconds` is consumed by `RoomMatchIntegrationController` when it builds the MatchRuleset timing and configures RoundController.
- `SlotsPerTeam` and `SpectatorSlots` constrain membership, lineup validation and admission.
- `MapId` and `GameModeId` are validated against the single supported values, but `RoomMatchIntegrationController` currently creates the Bomb ruleset with the literal `test_arena` and Bomb mode rather than selecting content from a dynamic Room catalog.
- `RoundCount` is validated, serialized, restored and displayed in Lobby, but no runtime consumer was found that copies it into MatchRuleset, MatchRuntime or RoundController. Current Match completion is first Team to seven points, not the Lobby RoundCount field. The displayed `13 rounds` value must not be treated as an active Match-end rule.

### RoomLifecycle

`RoomLifecycle` is a plain C# transition state holder. It owns session active/inactive, `Lobby`/`Match` phase and pending start/end transition guards. Start is valid only from an active Lobby with no pending transition; end is valid only from an active Match with no pending transition. `CompleteStart/CompleteEnd` move phase only when the prior transition was pending and the matching operation succeeds. Failed completion releases the pending guard without falsely advancing the phase.

It does not own the Match rules, Round phase/timer, Player nodes or network peer. It coordinates the Room’s own transition status while the Room integration controllers and relevant feature owners perform the cross-system work.

## 3. RoomLobby composition and the four responsibility groups

The implementation keeps `RoomLobby : CanvasLayer` as the scene-facing facade. The four agreed responsibility groups are implemented only where Room needs them; they are not a requirement for four Godot Nodes or a traditional framework stack.

```text
RoomLobby : CanvasLayer (scene facade / workflow coordinator)
├── RoomLobbyView (plain C# presentation adapter)
│   ├── binds existing LobbyPanel controls and LobbySlot widgets
│   ├── renders RoomLobbyViewState
│   └── emits typed user intents
├── RoomLobbyNetwork (plain C# network adapter)
│   ├── outgoing RPC dispatch
│   ├── local/server/sender identity queries
│   └── RoomReplication serialization
├── RoomMembership       (plain C# membership / reservation state)
├── RoomConfiguration    (plain C# configuration rules)
├── RoomLifecycle        (plain C# session / Lobby / Match transitions)
├── pending old-connection handoff state
└── existing [Rpc] endpoint methods
    └── remain on RoomLobby to preserve the current scene path and RPC names

Main (composition root)
├── RoomPlayerIntegrationController
├── RoomMatchIntegrationController
└── RoomSpectatorIntegrationController
```

**UI / Presentation:** `RoomLobbyView` owns Control references, button/drag subscriptions, slot rendering, local configuration-edit presentation and the `RoomLobbyViewState` projection. It raises typed intents; it does not change canonical RoomMembership state or send RPCs.

**Network:** `RoomLobbyNetwork` owns outgoing RPC dispatch, local/server/remote-sender identity queries and serialization through `RoomReplication`. Inbound `[Rpc]` endpoint methods remain on the existing RoomLobby Node because moving them to another Node would change the peer-visible RPC target path. Those endpoints delegate sender lookup and outgoing transport work to the adapter.

**Logic:** `RoomMembership`, `RoomConfiguration` and `RoomLifecycle` remain the canonical state/rule owners. `RoomLobby` coordinates Host-validated workflows, including admission, role/slot changes, locks, pending old-connection handoff and Room snapshot composition. Client membership remains a snapshot read model.

**Integration:** Main constructs and disposes three explicit controllers. `RoomPlayerIntegrationController` receives the peer-disconnected callback from Main and bridges disconnect, reconnect and reservation-expiry events to Match identity, Character, Combat/Bomb network state, Host visibility and Round owners. `RoomMatchIntegrationController` handles Match start/end/active transitions and resynchronizes active Match projections after Room changes. `RoomSpectatorIntegrationController` handles spectator target selection, eligibility and camera/visibility integration. Main retains the existing `RequestSpectatorTarget` RPC endpoint wrapper to keep its node path unchanged.

The existing `room_lobby.tscn` hierarchy, public RoomLobby methods/events, RPC method names/payloads, sender authority checks and Room/Match lifecycle rules are preserved. Helpers are plain C# objects owned by their parent/composition root; they do not need additional SceneTree Nodes. The extraction intentionally stops short of adding a generic Room manager, EventBus, persistence layer or a framework of tiny handlers.

## 4. Join and admission flow

### New Player admission

1. The Client submits `RequestJoinRoom(role, resumeToken)` to Host; the Host path handles its local request directly.
2. The RoomLobby RPC endpoint obtains the sender through `RoomLobbyNetwork.GetRemoteSenderPeerId()` rather than trusting a client-supplied PeerId.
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
3. **Successful claim:** `TryResumePlayer` checks token, Player role, disconnected state, expiry and that the new PeerId is not already occupied. It moves the same participant record to the new PeerId and returns the old PeerId. RoomLobby emits `PlayerResumed(oldPeerId,newPeerId)`; `RoomPlayerIntegrationController` rebinds MatchController and the same Character through MatchCharacterManager.
4. **Expiry:** RoomMembership removes the reserved participant and token at or after the expiry boundary. RoomLobby emits `PlayerReservationExpired(oldPeerId)`; `RoomPlayerIntegrationController` applies terminal Match Forfeit, clears dependent Bomb/visibility peer state, releases the same Character through MatchCharacterManager and informs Round.

The current automated Room tests cover successful resume at 5 and 29 seconds, rejection after the 30-second expiry, same-PeerId reclaim, duplicate claim rejection, preservation of Team/Slot, repeated disconnect not extending an existing reservation, and cleanup of disconnected reservations at Match end.

Room does not directly create, suspend, move or free the Player Character. It reports membership/resume facts; `RoomPlayerIntegrationController` coordinates disconnect suspension/release, reconnect, Forfeit, Combat/Bomb peer cleanup, Host visibility, MatchController, MatchCharacterManager and Round. Main only forwards the transport callback and owns the controller lifecycle.

## 6. RoomSnapshot: public projection vs private credential

`RoomSnapshot` contains:
- Room phase;
- cloned Room configuration;
- lineup and config lock states;
- participant snapshots with PeerId, Role, Team, Slot, IsConnected and IsEliminated.

It deliberately does **not** contain ResumeToken or MatchPlayerId. ResumeToken is sent separately to the owning peer through an Authority RPC. MatchPlayerId remains internal to MatchRoster. Automated tests assert that serialized RoomSnapshot contains neither value and that a reservation snapshot retains `IsConnected = false` without exposing the token.

`IsEliminated` on `RoomParticipantSnapshot` is not canonical Room state. The type comment states it is presentation data from Round. On Host, RoomLobby queries the elimination resolver supplied by `RoomPlayerIntegrationController` when it composes snapshots; on Client, RoomLobby stores the latest value by PeerId for Spectator target/UI eligibility. This is a deliberate cross-subsystem presentation projection, not Room taking ownership of elimination.

`RoomReplication` is a JSON serializer/deserializer used by `RoomLobbyNetwork`. It does not own membership, issue tokens, validate a join request or decide whether a snapshot is authoritative. The existing RoomLobby RPC endpoints and Host-side request handlers provide the authority and permission boundary; the network adapter handles sending and encoding.

On a Client, `ReceiveRoomSnapshot` applies the received participant projection through `RoomMembership.Replace`. That method rebuilds the visible participant map and lineup-lock value; it does not restore ResumeToken indexes or reservation expiry state. The Client-side `RoomMembership` is therefore a read model for Lobby/UI queries, not an independently authoritative membership or reconnect-reservation owner. Do not call Host membership commands against that Client copy and assume they can authorize a Room change.

## 7. Dependencies and communication contracts

| Consumer / caller | Room capability consumed | How it communicates | What Room does not provide |
|---|---|---|---|
| Main | Composition/lifecycle of Room integration controllers; RoomChanged and MatchActive presentation notifications | Constructs, attaches and disposes controllers; retains the stable `RequestSpectatorTarget` RPC wrapper | MatchPlayerId, Character Node, score, wallet or Round phase |
| NetworkConnection / Main / RoomPlayerIntegrationController | Peer connected/disconnected notification | Main forwards NetworkConnection's peer-disconnected event to RoomPlayerIntegrationController, which clears peer-scoped state and calls `RoomLobby.RemovePeer(peerId)` | ENet peer lifecycle or reconnect transport retry |
| RoomLobbyView | Participant/configuration/lock state, local role, slot arrangement and UI actions | Receives `RoomLobbyViewState`; emits typed user-intent events to RoomLobby | Canonical Room state or authority |
| RoomLobbyNetwork | Local/server/sender identity, outgoing Room requests and snapshots/messages/tokens | Calls the existing RPC endpoints on RoomLobby and serializes through RoomReplication | Membership rules or permission decisions |
| RoomPlayerIntegrationController | Peer disconnect, Player resume and reservation-expiry workflows; elimination query used for presentation | Main forwards NetworkConnection peer-disconnected events; controller subscribes to RoomLobby resume/expiry events and calls MatchController, MatchCharacterManager, Combat/Bomb network, Host visibility and Round | Room membership, Match identity or Character state ownership |
| RoomMatchIntegrationController | Player snapshot and Match start/end/active events; Room resync notification | Subscribes to Room events and is called by Main on RoomChanged | Match/Round/Character canonical state |
| RoomSpectatorIntegrationController | Role/elimination eligibility, living targets and target-change intents | Subscribes to Room target intent; calls Host visibility and Player camera APIs; Main forwards the unchanged RPC endpoint | Camera actor lifetime or spectator eligibility state ownership |
| Other clients | Room participant/config/lock/elimination presentation | Reliable RoomSnapshot RPC | ResumeToken, MatchPlayerId or private wallet |
| MatchRoster | Frozen Player seed values at Match start | RoomMatchIntegrationController builds candidate seeds from the validated Room Player snapshot; MatchRoster allocates stable MatchPlayerIds | Current Room membership or reservation state |
| MatchCharacterManager | Candidate roster and Player connection/rebind facts | RoomMatchIntegrationController starts/releases Match Characters; RoomPlayerIntegrationController handles disconnect suspension/release and resume/expiry rebind/Forfeit | Direct ownership of Room membership |
| RoundController / Match | Match activation/timing and reservation-expiry consequences | RoomMatchIntegrationController activates Match/Round; RoomPlayerIntegrationController maps expiry to Forfeit/elimination | Round elimination rules or Match Forfeit state |
| Bomb/Vision/Spectating | Room roles, connected Player set and elimination presentation projection | Explicit Room integration controllers consume Room queries/events and call feature owners | Objective state, Vision geometry or camera actor lifecycle |

The principal dependency direction is one-way: Room admits and describes participants; Match snapshots the Player lineup when a Match begins. After that point MatchRoster is authoritative for frozen Team/Slot/MatchPlayerId while Room continues to own current connection membership and the reconnect reservation. The integration controllers translate between those independent owners without taking over either one’s canonical state.

## 8. Logic, presentation, world and network split

| Responsibility group | Current implementation | Notes |
|---|---|---|
| UI / Presentation | `RoomLobbyView`, `LobbySlot`, `room_lobby.tscn` | Owns controls, interaction subscriptions and rendering from a RoomLobbyViewState projection |
| Network | `RoomLobbyNetwork`, `RoomReplication`, existing `[Rpc]` endpoint wrappers on `RoomLobby` | Owns outgoing RPCs, sender/session identity queries and serialization; endpoint Node path and RPC names remain unchanged |
| Logic | `RoomMembership`, `RoomConfiguration`, `RoomLifecycle` plus validated workflows in `RoomLobby` | Canonical Room state and invariant checks remain here; no separate persistence or generic application framework is introduced |
| Integration | `RoomPlayerIntegrationController`, `RoomMatchIntegrationController`, `RoomSpectatorIntegrationController` | Bridges Room events/queries to Match, Character, Round, Bomb, Vision, camera and feature-network owners; constructed and disposed by Main |
| World actor | None | Room has no world-space object or collision representation |

The four groups are responsibility boundaries, not a requirement for four Godot Nodes or four files. The view and network adapters are plain C# objects; existing `[Rpc]` methods stay on RoomLobby to preserve their peer-visible path. Main remains the composition root, but it no longer implements the Room-to-Match, reconnect/Forfeit or spectator-target workflows itself.

The Room UI is not a World object. The `LobbySlot` Control is a visual/editing representation of a Room participant’s slot; drag/drop does not itself become the source of truth. Host-side `RoomMembership.TryMovePlayer` validates the move and the resulting RoomSnapshot updates every peer’s view.

## 9. Findings and risks

| Finding | Evidence | Consequence | Direction to consider |
|---|---|---|---|
| RoomLobby still coordinates more than one responsibility group | The integrated implementation extracts UI rendering/input into RoomLobbyView and outbound transport/serialization into RoomLobbyNetwork; state helpers and Host workflow validation remain behind RoomLobby | UI and outbound RPC changes no longer need to edit the large RoomLobby facade, but inbound RPC wrappers and Room workflows still converge there | Keep this bounded split; only extract another Logic controller if a separate lifecycle/change reason is demonstrated. Preserve RPC path and Host validation |
| Main previously owned Room-to-Match/Character/Round and spectator workflows | The three integration controllers own Match start/end/active, Player reconnect/reservation-expiry and spectator target integration; Main constructs/disposes them | Main remains the composition root but has fewer cross-system event handlers and less workflow detail | Keep Main for composition and unrelated Player/HUD flow; do not split every event handler |
| RoundCount is a displayed but unused runtime setting | It is serialized, validated and shown in Lobby; no consumer was found in MatchRuleset/MatchRuntime/RoundController construction. MatchRuntime currently ends first-to-seven | Host may believe changing the value alters Match length even though it does not affect Match completion | Decide whether this control should be removed, renamed/documented as non-binding, or wired into an approved Match scoring rule. Do not implement an interpretation without owner decision |
| MapId/GameModeId are not yet a dynamic selection contract | RoomConfiguration accepts only `test_arena` and `bomb`; RoomMatchIntegrationController currently constructs the Bomb preset with those literal values | The fields look extensible but currently represent one supported setup rather than a selectable content pipeline | Keep single-option validation until map/mode selection is an approved feature; then route through explicit catalog/definition data |
| RoomSnapshot includes non-Room elimination data | Snapshot composes `IsEliminated` through a resolver supplied by RoomPlayerIntegrationController | Room replication mixes canonical Room facts with a read-only Round presentation projection | Keep provenance explicit; if more cross-feature presentation fields accumulate, consider a dedicated view projection rather than expanding RoomParticipant |
| Client RoomMembership is a snapshot read model, not a reservation authority | `ReceiveRoomSnapshot` calls `RoomMembership.Replace`; that rebuilds participants/lineup lock but not ResumeToken indexes or expiry timestamps | The same helper type exists on Host and Client, but only Host owns valid membership/token/reservation mutations | Keep Host-only command paths explicit; if client-side behavior grows, use a distinct read-only projection rather than pretending both instances have equal authority |
| RoomLobby owns pending reconnect handoff in addition to membership reservations | `_pendingResumeRequests` lives in RoomLobby while the actual disconnected reservation/token indexes live in RoomMembership | Two related but distinct timers/state owners can be confused and are harder to reason about in one large facade | Preserve the distinction; if extracted later, keep pending old-peer handoff separate from the canonical Room reservation |
| Room helper objects are not independent lifecycle Nodes | RoomLobby constructs its state helpers and RoomLobbyView/Network adapters as plain C# objects; Main constructs integration controllers | Lifecycle ownership is explicit without adding scene-tree nodes solely for modularity | Keep plain C# helpers and dispose controller subscriptions from Main; do not turn every helper into a Node |

These are structural concerns and an as-built configuration gap, not claims that current admission, role changes or token validation are failing.

## 10. Verification evidence and limits

`NetworkSessionLifecycleTest` currently covers:
- Player/Spectator admission, spectator capacity, copied participant query results, valid lineup and duplicate slot rejection;
- Player/Spectator role changes and config validation, including rejection of reducing a capacity below occupied slots;
- RoomLifecycle Host creation, start/end transition guards and state change;
- RoomSnapshot JSON round-trip and rejection of payloads that expose ResumeToken or MatchPlayerId;
- reconnect at 5/29 seconds, expiry at the 30-second boundary, duplicate token claim, same-PeerId recovery, repeated-disconnect behavior and cleanup of reservations;
- MatchRoster consuming only the Room Player snapshot and preserving Team/Slot when Room participants are copied/rebound.

`NetworkPeerIntegrationTest` adds a two-process loopback Host/Client Match journey with disconnect/reconnect against the same Match identity/Character. It does not prove Radmin/separate-machine behavior, all 18 participant capacity, four-human play or packet-loss/race behavior.

Automated helper assertions do not prove that every Lobby button/drag path is usable, that capacity/performance is verified at the configured maximum, or that Room’s RoundCount field changes Match runtime. Manual Room/role/lineup/reconnect acceptance remains subject to the evidence recorded in [NETWORKING.md](NETWORKING.md) and [GODOT-TESTING.md](GODOT-TESTING.md).

## 11. Non-goals

- No Room membership, capacity, Team/Slot assignment, role, token or 30-second reservation rule changes.
- No Room `WorldObject`, Player Character registry or Match identity introduced.
- No new matchmaking, account identity, persistence, server browser or multiple-room hosting.
- No interpretation or implementation of `RoundCount` without an owner decision.
- No dynamic map/mode catalog, universal Room framework, global event bus or generic network request bus.
- No movement of Round elimination or Match Forfeit ownership into Room.

Changes to Room admission, ResumeToken shape, RoomSnapshot fields, authority validation, Room/Match handoff or Lobby scene contract require the approval and verification process in [WORKFLOW.md](WORKFLOW.md).