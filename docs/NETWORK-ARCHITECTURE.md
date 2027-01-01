# Network Architecture

**Integrated baseline reviewed:** `main` at `3e6c617dd4fb64a68f3bd4d82c5303bc37ee177a` (2026-12-30, PR #110 merged).
**Implementation:** PR #110 separates RoomLobby outgoing Network work into RoomLobbyNetwork and Room-to-feature workflows into explicit Integration controllers; inbound RPC endpoints remain on RoomLobby to preserve their existing NodePath and RPC contract.
**PR #111 candidate (not integrated):** adds a separate Host-authoritative melee request/result path through CombatNetwork and the selected Player melee-action capability.
**Status:** as-built analysis of transport, feature RPCs, replication and authority. This document does not propose a unified Network manager or gameplay/protocol changes.
**Related:** [NETWORKING.md](NETWORKING.md) (setup and behavior), [ROOM-ARCHITECTURE.md](ROOM-ARCHITECTURE.md), [MATCH-ARCHITECTURE.md](MATCH-ARCHITECTURE.md), [MODE-ARCHITECTURE.md](MODE-ARCHITECTURE.md), [CHARACTER-ARCHITECTURE.md](CHARACTER-ARCHITECTURE.md), [SUBSYSTEM-ARCHITECTURE-REVIEW.md](SUBSYSTEM-ARCHITECTURE-REVIEW.md).

## 1. Network is a set of boundaries, not the owner of gameplay state

The Network layer transports peer connections, requests and projections. It does not become the canonical owner of Room membership, Match identity, Player state, Inventory contents, Bomb objective state, Round results or wallet balances.

The integrated code is feature-oriented: each owner has a nearby adapter for the traffic it needs. There is no single NetworkManager, generic request bus or universal RPC router.

| Concern | Current owner | Network responsibility | State owner remains |
|---|---|---|---|
| ENet peer, connect/disconnect, reconnect timer and MultiplayerAPI attachment | `NetworkConnection` | Own local transport resource and connection/retry lifecycle | Room/Match/Player owners remain external |
| Room join, role/slot/config/lineup requests, resume token and RoomSnapshot | `RoomLobby` endpoints + `RoomLobbyNetwork` adapter | Request RPCs, sender identity, private token and public Room projection | `RoomMembership`, `RoomConfiguration`, `RoomLifecycle` |
| Player movement intent | `CharacterMovementNetwork` | Submit intent and resolve authenticated sender to current Player Character | `CharacterRuntime` / `CharacterState` + movement motor |
| Shot request and shot-result effects | `CombatNetwork` | Validate request cadence/sequence/sender and return accepted/rejected effects | `HitscanWeapon`, Player damage contract and target Player |
| Melee request and melee-result effects (PR #111 candidate) | `CombatNetwork` | Validate session, sender ownership, monotonic attack ID and request cadence; send attack ID/aim and return Host result | Player facade resolves selected InstanceId/origin atomically; `MeleeWeaponRuntime` owns sweep, reach, blocking and damage resolution |
| Inventory selection request | `CharacterInventoryNetwork` | Validate sender/Match epoch and submit InstanceId selection | `CharacterInventory` |
| Bomb interaction/drop request and Bomb snapshot | `BombNetwork` | Validate input sender/epoch/Round and replicate Mode snapshot | `BombObjectiveRuntime` / `BombRoundRuntime` |
| Private wallet balance | `MatchEconomyNetwork` | Send a reliable balance only to its current owner PeerId | `MatchEconomyRuntime` |
| Shop purchase intent/result and purchased firearm membership | `ShopNetwork` + `ShopPurchaseCoordinator` | Derive sender PeerId from RPC context; send result only to buyer; send each Character's firearm membership only to recipients whose authoritative MultiplayerSynchronizer visibility includes that Character | `MatchEconomyRuntime` owns the debit; `CharacterInventory` owns each local Character's Inventory entry |
| Round phase | `RoundController` | Authority RPC of the phase projection | `GameState` / `RoundController` |
| Player spawn, selected replicated fields and recipient visibility | `MatchCharacterManager`, Player `MultiplayerSynchronizer`, `HostPlayerVisibilityCoordinator` | Spawn/despawn, replicate selected fields and filter visibility by recipient | MatchCharacterManager owns Character lifetime; Player/Match/Round own underlying facts |

Several of these adapters are not physically under `scripts/network/`: CombatNetwork is under `scripts/combat`, BombNetwork under `scripts/modes/bomb`, and Room RPC endpoints remain on `RoomLobby` while outgoing dispatch/session identity/serialization are handled by `RoomLobbyNetwork`. That is a feature-colocated implementation, not evidence that a central network module is missing.

## 2. Transport connection lifecycle

`NetworkConnection : Node` owns the local ENet transport and its Godot MultiplayerAPI attachment. It owns:
- one `ENetMultiplayerPeer` and cached `ENetConnection` wrapper;
- connection state: Disconnected, Connecting, Connected, Reconnecting or Stopping;
- a 10-second connection-attempt timeout;
- a reconnect timer, attempt counter and jitter RNG;
- subscriptions to `Multiplayer.PeerConnected`, `PeerDisconnected`, `ConnectedToServer`, `ConnectionFailed` and `ServerDisconnected`.

The current client retry behavior is:
- connects to the same remembered address and UDP port;
- each attempt times out after 10 seconds;
- retry base delay grows approximately 1, 2, 4, 8, then 15 seconds, with ±20% jitter and a 15-second cap;
- retries continue until success or explicit Disconnect/Cancel.

On connection loss, NetworkConnection enters Reconnecting, emits `ConnectionLost`, then defers transport destruction and retry scheduling. Main handles that event by clearing this process’s replicated Room/Match/Character state while preserving the local ResumeToken. The transport component does not decide whether the server-side participant should be reserved, Forfeited or removed.

On Host, `PeerConnected` and `PeerDisconnected` are forwarded to Main. Main asks RoomLobby to admit a new peer and forwards disconnected peers to `RoomPlayerIntegrationController`, which clears peer-scoped feature state, asks RoomLobby to remove/reserve the participant and suspends or releases the corresponding Character. One remote peer disconnect does not tear down the Host’s session.

`StartHost` only creates the ENet server peer. Main separately calls `RoomLobby.CreateHostRoom`. `ConnectedToServer` only confirms the Client transport; Main then calls `RoomLobby.JoinRoom` with the selected Room role. These are deliberate separate lifetimes.

## 3. Identity and authority validation

The trusted identity chain is:

```text
NetworkConnection event / ENet remote sender
        PeerId
          |
          v
MatchCharacterManager resolves PeerId -> current CharacterController Character
          |
          v
MatchCharacterManager / MatchController resolves Character or PeerId -> MatchPlayerId
          |
          v
Feature owner validates role, life, connection, Match/Round phase and local state
          |
          v
Authoritative domain/runtime operation
```

PeerId is a transport route and can change on reconnect. MatchPlayerId is the stable identity within one Match. CharacterController is the current per-process world Character. A Network request must not trust a Client-supplied Player Node, MatchPlayerId, victim, role, weapon damage, Bomb position or RoundResult as proof of identity/authority.

For inbound `AnyPeer` requests, the Host uses `Multiplayer.GetRemoteSenderId()` and resolves that sender through the authoritative owner. The request then checks the current PeerId binding and the feature-specific conditions before mutating state. Reliable or Unreliable delivery does not replace these checks.

The server is the authoritative owner of Player/Match/Round/Bomb/Economy gameplay. Client-side predicted firing effects are presentation only; accepted damage, health and objective transitions are resolved by Host state.

## Shop purchase boundary

Shop is a feature-local network boundary rather than a new global Network manager.

- `ShopNetwork` accepts only `MatchEpoch`, request ID and ItemId from a Client. It derives the sender PeerId from RPC context and asks `ShopPurchaseCoordinator` to resolve the current MatchPlayer.
- Successful request IDs are cached by Match epoch, stable MatchPlayerId and request ID for the Match. Replaying the same ID and item returns the original result; reusing a successful ID for a different item is rejected. Rejected attempts are not cached, so retrying the same ID can succeed after funds/capacity/eligibility changes. A Host-clock token bucket allows ten immediate requests and refills five requests per second per MatchPlayerId; it is applied before cache lookup, so replays are rate-limited too, and reconnect does not reset it.
- After a successful transaction, the Host sends the private wallet update via `MatchEconomyNetwork` and sends the result only to the buyer. `CharacterInventory.ContentChanged` is separate from selection-only `InventoryChanged`, so changing the selected weapon does not trigger a Shop loadout update.
- Host loadout projections are per recipient and per Character. A recipient receives a loadout only while `CharacterController.IsReplicationVisibleTo(peerId)` is true (the owner's own peer is always included). Losing visibility sends a reliable invalidation; becoming visible, connecting/reconnecting, or registering a new Character sends the current loadout. Each projection has a revision inside the Match epoch, so stale loadout/invalidation messages are ignored. Client keeps a projection pending if it arrives before its Character node and retries when that node registers.
- Combat shot and melee result RPCs use the same per-recipient visibility rule; a hidden shooter no longer sends its weapon InstanceId/effect payload to peers that cannot see it.
- Client MatchController does not own the authoritative MatchRoster. The Shop UI therefore resolves only its local Character by local PeerId and reads its private wallet projection. It does not infer MatchPlayerId locally.
- The Host's MatchPlayerId remains the transaction identity; the owner PeerId in a snapshot is only the current route used by Clients to locate the replicated Character.

The current loadout projection remains deliberately limited to Shop-priced firearms. It is not a generic Inventory snapshot or utility-stack replication protocol. Firearm death-drop/looting state remains owned by Issue #89.

Known limitation: Prepare countdown is currently calculated from the Client's local phase-start timestamp. A peer joining mid-Prepare can display too much remaining time even though the Host still rejects late purchases correctly. Authoritative phase-time synchronization remains separate from this Shop patch.

## 4. Feature request contracts

| Adapter | Client sends | Host validates | Delivery / response |
|---|---|---|---|
| `RoomLobby` endpoints / `RoomLobbyNetwork` | Join role/token, role change, slot move, config/lineup locks, config apply, Match start/end | Host peer, Room phase, role permissions, capacity, token/reservation, lock state and authored spawn capacity | Reliable request/snapshot RPCs; token sent privately to owning peer |
| `CharacterMovementNetwork` | Direction and target facing only | Current sender-to-Character binding, connected state, alive state; CharacterRuntime then rejects non-finite input, clamps direction length and wraps angle | UnreliableOrdered request; Host simulation and MultiplayerSynchronizer return transform |
| `CombatNetwork` | Shot ID and aim angle only | Current sender/character, Match identity, monotonic shot ID per PeerId, 50 ms request interval, finite/ranged aim, alive/connected state and weapon cooldown | Reliable request and accepted/rejected shot effect RPC; target HP arrives via Player replication |
| `CharacterInventoryNetwork` | Selected Item InstanceId plus Match epoch | Current sender/character, exact Match epoch, alive/connected state and membership validation through `CharacterInventory.TrySelectItem` | Reliable request; selected InstanceId replicates through Player MultiplayerSynchronizer |
| `BombNetwork` | Interact held/released or drop request, Match epoch and Round index | Current sender-to-MatchPlayerId, Match epoch, current Round, alive/connected state and objective-specific validation in BombModeController | UnreliableOrdered held-state updates; release bypasses packet-rate rejection; reliable drop and reliable authoritative Bomb snapshots |
| `MatchEconomyNetwork` | No wallet mutation request in this adapter | Host reads MatchEconomyRuntime and current MatchPlayerId → PeerId mapping | Reliable Authority RPC sent only to the owning current PeerId |
| `RoundController` | No Client-submitted RoundResult | Host-only result commit and valid sequential Round index | Reliable Authority phase RPC |

Movement receives network-supplied numbers, but the Network adapter is not the movement rules owner. CharacterRuntime rejects non-finite commands, clamps vectors whose length exceeds one, wraps facing angle and clears movement after 300 ms without fresh input. This is a useful example of sender/authority checks at the transport boundary followed by domain/application validation at the Player boundary.

Combat separately validates finite aim and range within ±π, positive and increasing shot IDs per PeerId, a 50 ms request interval and firearm cooldown. `HitscanWeapon` performs Host raycast and calls the target damage contract. The network adapter transports shot presentation results; it does not calculate weapon damage or HP.

## 5. Replication is several explicit projections

There is no one global snapshot containing the entire game. The integrated project uses different replication mechanisms for different data:

| Projection | Mechanism | Included information | Excluded / limitation |
|---|---|---|---|
| Player world existence | `MultiplayerSpawner` | Host-created/despawned Player Characters | Room participants who are not Match Characters |
| Player live actor fields | `MultiplayerSynchronizer` in `scenes/character/character.tscn` | Position, rotation, OwnerPeerId, BodyColor, CurrentHealth, TeamId, IsOwnerConnected and SelectedItemInstanceId | Does not send generic Inventory entries/quantities, wallet, full Match identity or Bomb domain state |
| Per-recipient Player visibility | HostPlayerVisibilityCoordinator + synchronizer visibility | Owner’s own Character, teammates, and opponents permitted by map Vision/occlusion policy | Filters Player spawn/transform replication only; not every RPC/snapshot/data channel |
| Room view | Reliable RoomSnapshot RPC | Room phase, config, lock flags and participant PeerId/role/team/slot/connected plus Round-sourced IsEliminated projection | No ResumeToken, MatchPlayerId, wallet or authoritative Round state |
| Round phase | Reliable Authority RPC | Inactive/Prepare/Combat/Result | No Match score or full Round participant snapshot |
| Bomb Mode view | Reliable BombModeSnapshot RPC | Round index, objective phase, world position, carrier/interactor PeerIds, progress and clocks | No MatchPlayerId, objective rule object or client authority |
| Shot feedback | CombatNetwork RPC | Accepted/rejected shot presentation information, hit position/normal/direction and weapon instance identity, sent only to shooter and recipients currently allowed to see the shooter | Not the canonical target HP state; target HP is replicated separately |
| Wallet | Reliable private owner RPC | The recipient’s own current balance with Match epoch | No broadcast wallet table, other players’ balances, Team loss streak or settlement breakdown |

The Player `MultiplayerSynchronizer` starts with `public_visibility = false`. The Host visibility coordinator decides per-recipient visibility from the observer role/target and map Vision polygon/occlusion. When visibility returns, MultiplayerSpawner sends the current Character state again.

Important limitations:
- The Host visibility policy filters Player spawn/transform replication. Shop loadout and Combat shot/melee result RPCs now separately apply the same per-recipient visibility decision. Other data streams still require their own information-disclosure review.
- There is no Match score/scoreboard replication projection at this baseline. MatchRuntime holds the score on the Host; the Client HUD path currently receives HP, Inventory selection and its own wallet, not Team score.
- There is no generic dynamic Inventory membership/quantity snapshot. Current Player scene composition creates the same initial firearm child nodes per process; Bomb uses its own objective projection. Future Shop/pickup/utility work must define authoritative membership/quantity replication.
- Owner-only wallet data is intentionally separate from RoomSnapshot and Player MultiplayerSynchronizer.

## 6. Epochs, ordering and stale-message handling

Versioning is feature-specific rather than global:
- `CharacterInventoryNetwork` increments a Match epoch on each Host-side Match activation and includes it in selection requests. The epoch is monotonic within one transport session and resets with `ResetSession`; a Client must receive the current epoch before it can submit selection.
- `BombNetwork` increments a Match epoch and includes both epoch and current Round index in interaction/drop requests. Clients reject older epochs/Rounds in received snapshots.
- `MatchEconomyNetwork` tags private balance updates with a Match epoch and clears cached local balance when a newer epoch arrives.
- `CombatNetwork` does not include a Match epoch or Round index in its shot request. It uses current sender-to-Character binding, alive/connected state, a monotonic per-PeerId shot ID, request cadence and weapon cooldown; its sequence tables are cleared by ResetSession/ForgetPlayer.
- `CharacterMovementNetwork` does not include a Match epoch or Round index. It relies on current sender-to-Character resolution, owner/connection/life checks and CharacterRuntime’s 300 ms stale-input timeout. Delivery is UnreliableOrdered.
- `RoomLobby` uses the ResumeToken and current participant indexes for reconnect rather than a generic Network session epoch.

These are different contracts, not proof that one feature is broken. Do not introduce a universal epoch or packet envelope mechanically. If a future change allows requests to remain meaningful across a reset or a delayed message could cross Match boundaries, review the affected adapter and add the smallest explicit invalidation contract with a regression test.

## 7. Main is currently the network composition/routing boundary

`Main` resolves the scene-level adapters, supplies Player/Match resolvers, subscribes to NetworkConnection peer events and routes Player events to the matching feature adapter:
- Player movement → CharacterMovementNetwork;
- Player shot → CombatNetwork;
- Interact/drop Bomb → BombNetwork;
- Inventory selection → CharacterInventoryNetwork;
- Room events → Match start/end, Resume/Forfeit and Character lifecycle;
- Bomb successful action → MatchEconomyRuntime reward recording;
- Room/Match/Round phase changes → the associated replication/visibility/presentation refresh.

The feature adapters do not need to know about unrelated adapters. Main currently knows and connects them all. This is the same application-composition concentration described by the Player, Match, Room and Mode documents; it is a maintainability concern, not a reason to merge the feature Network adapters into one class.

## 8. Verified coverage and limits

Current automated evidence:
- `NetworkPeerIntegrationTest` runs two separate Godot processes over loopback ENet. It covers Room/Match admission, Client-originated Inventory selection RPC and invalid InstanceId rejection, owner-only wallet forgery rejection, reconnect/Character/MatchPlayer identity preservation, Round/Match phase progression and Match completion.
- The same integration path performs a real Host-side `CombatNetwork`/`HitscanWeapon` Pistol shot and verifies Host-side damage/reward attribution. It does **not** drive a Client-originated Combat shot RPC through PlayerInputAdapter.
- `SpectatingE2ETest` runs one Host plus five separate Clients and checks spectator eligibility, target reassignment/reconnect, per-Client registry visibility and movement-input gating. It does not establish remote firing authorization or rendered camera usability.
- The host capacity profile sends real zero-direction movement/facing inputs through CharacterMovementNetwork for one Host plus remote processes at the documented configured workload; it is loopback-only.
- Bomb pure-runtime and local world-scene tests are covered by `BombGameplayAssertions`, but a dedicated two-process Client→Host Bomb pickup/drop/plant/defuse interaction journey is not yet recorded.
- The current separate-process tests run on one machine over loopback ENet. They do not prove physical two-machine/Radmin/NAT behavior, packet loss, Internet latency, four-player human play or all 12 Player + 6 Spectator capacity.

Current manual acceptance limits are documented in [NETWORKING.md](NETWORKING.md), [GODOT-TESTING.md](GODOT-TESTING.md) and [QUALITY-GATES.md](QUALITY-GATES.md).

## 9. Findings and risks

| Finding | Evidence | Consequence | Direction to consider |
|---|---|---|---|
| Transport and gameplay-session lifecycle are correctly separate | NetworkConnection owns ENet/retry; Main handles local cleanup; Room owns server-side reservation/admission | A transport disconnect cannot be treated as proof that the Room/Match participant should be deleted | Preserve this split; keep reservation and Forfeit policy outside NetworkConnection |
| Network adapters are distributed by feature | RoomLobby RPC endpoints + RoomLobbyNetwork, CombatNetwork, Movement/Inventory/Economy adapters, BombNetwork and RoundController own distinct RPC/projection boundaries | There is no single file to inspect for every RPC, but state/validation remain near the relevant feature | Keep feature ownership and maintain this index; do not centralize RPCs solely for folder symmetry |
| Main routes many feature events and network adapters | Main initialization and event handlers wire all network boundaries and lifecycle workflows | Main changes are needed when adding a networked feature even when that feature has its own adapter | Evaluate a narrower application composition boundary after the other subsystem contracts are stable and owner-approved |
| Replication is intentionally partial | Player synchronizer omits generic Inventory contents and wallet; Match score has no projection; Bomb has its own snapshot | UI or new systems must not assume that a replicated Character contains all relevant gameplay state | Define each projection from its canonical owner with explicit recipient rules and test it |
| Recipient visibility is not a universal privacy filter | Host visibility coordinator controls Player spawner/synchronizer; separate RPCs have independent scopes | New RPC/snapshots could disclose facts that the local Vision layer hides | Review every new projection’s recipients and information content independently |
| Request invalidation/versioning differs by feature | Bomb/Inventory/Economy use Match epochs in their own contracts; Movement/Combat use current bindings/sequences and no explicit epoch | Reset/stale request behavior must be reviewed at the relevant feature seam | Add explicit versioning only where an identified stale-message scenario requires it |
| Bomb snapshot epoch watermark lifecycle | `BombNetwork.SetMatchActive` now ignores duplicate Match-active notifications and clears the received epoch/Round watermark only on a real transition; regression coverage checks duplicate activation and deactivation | Duplicate Room snapshots no longer reopen the stale-snapshot acceptance window | Resolved by the idempotent transition guard and lifecycle regression assertion |
| CharacterInventoryNetwork epoch lifetime | `ResetSession` now clears `_matchEpoch`; `ReceiveMatchEpoch` accepts a lower positive epoch after the session boundary, while the epoch remains monotonic across Matches in one session | A Client can accept the first Match epoch from a restarted Host instead of retaining a stale high watermark | Resolved by session-scoped epoch reset and a lower-epoch regression assertion |
| Combat per-PeerId anti-replay state | `Main.OnPeerDisconnected` forwards to `RoomPlayerIntegrationController.HandlePeerDisconnected`, which calls the existing `CombatNetwork.ForgetPlayer` cleanup seam; lifecycle regression coverage seeds both caches and exercises the Main-to-controller disconnect path | A later connection cannot inherit stale shot sequence or request-cadence state for a reused PeerId | Resolved by disconnect cleanup and a deterministic Main callback regression assertion |
| Client-originated Combat RPC and Bomb RPC have incomplete process-level evidence | Test docs explicitly exclude Client shot RPC and full Bomb interaction E2E | Host-side direct calls do not prove the remote request path, transport order or feedback on the originating Client | Add targeted E2E with the actual Client input/RPC path when those feature issues are worked on |

These findings describe architectural evidence/coverage limits, not a demonstrated exploit or a reproduced multiplayer bug.

## 10. Non-goals

- No global `NetworkManager`, generic RPC router, message bus or generic packet envelope.
- No movement prediction/interpolation, transport replacement or UDP port/protocol change.
- No new identity/account/authentication system or Internet/public matchmaking.
- No automatic replication of all Player, Match, Inventory, Bomb or Economy state.
- No change to Host authority, reconnect reservation, MatchPlayerId, Room tokens or feature request validation.
- No claim that configured room capacity or two-machine/Radmin behavior is fully accepted.

Changes to RPC arguments/reliability, identity mapping, replication properties, recipient visibility, reconnect compatibility or authority boundaries require explicit scope, owner approval and the network regression coverage required by [WORKFLOW.md](WORKFLOW.md).
