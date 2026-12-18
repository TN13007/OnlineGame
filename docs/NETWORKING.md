# Multiplayer test setup

This document describes the host-authoritative networking prototype. Issue #10 / PR #11 adds server-authoritative combat and is merged. Issue #12 / PR #13 adds the configurable room lobby and Spectator roles and is also merged. This is not a production deployment or public matchmaking guide.

## Requirements

- Godot 4.7.2 .NET and the repository's .NET SDK.
- Radmin VPN installed on each test machine.
- All test machines joined to the same Radmin VPN network.
- UDP port 7000 allowed through the host machine's firewall.

## Start a session

### Host

1. Start the project and press **Host (UDP 7000)**.
2. Find the host's Radmin VPN IPv4 address in Radmin VPN.
3. Share that address with the other players.
4. Keep the host game running while clients connect.

The host is also player one. The session accepts at most three remote clients, for four players total.

### Client

1. Start the same project build.
2. Enter the host's Radmin VPN IPv4 address in the address field.
3. Press **Join**.
4. Wait for the session status to show a successful connection and for the Player instances to appear.

For two instances on one computer, use `127.0.0.1` as the address. For separate computers, use the host's Radmin VPN IPv4 address, not its ordinary LAN or public address.

### Disconnect

Press **Esc** to release the mouse, then click **Disconnect**.

Disconnect behavior has two separate scopes:

- If one remote Player disconnects during Match, RoomLobby reserves their Team/Slot for 30 seconds using a server-issued, session-scoped resume token. Main leaves the existing server-owned character in the world; the existing 300 ms input timeout stops its movement, but it remains vulnerable. A valid reconnect rebinds that character to the new PeerId. At expiry, the reservation is released and the old PeerId is detached without despawning the character. Lobby disconnects and Spectator disconnects remove room membership normally.
- If the local client loses the host connection, it clears its own replicated room/round/combat state, closes its local ENet peer and retries. This does not reset the host's room.
- If the host cancels or exits, it tears down the authoritative room and ends the session for everyone.

## Current network behavior

- ENet transports high-level multiplayer packets over UDP.
- The host owns and simulates every Player.
- Each client sends movement direction and desired facing rotation to the server.
- The server validates the input and calls `CharacterBody2D.MoveAndSlide()` during physics processing.
- `MultiplayerSpawner` replicates Player creation and removal.
- `MultiplayerSynchronizer` replicates authoritative position and rotation.
- Input packets use unreliable-ordered delivery because each new physics-frame input supersedes the previous one. The server stops movement if a peer's input becomes stale.
- The first movement version has no client prediction or custom interpolation.

## Combat architecture — Issue #10 (merged)

The combat branch keeps Godot High-level Multiplayer and the existing listen server. It separates presentation from gameplay simulation because they have different authority:

- `PlayerController` reads local fire input, allocates a per-Player shot ID and sends the requested facing angle.
- `PistolPresentation` predicts only local muzzle flash, sound and a provisional tracer. It does not raycast or apply damage.
- `CombatNetwork` owns the combat RPC boundary. It resolves the sender through Main's existing Player registry; it does not maintain a second registry.
- `Pistol` owns authoritative cooldown, spread, raycast and hit resolution. The server derives the ray origin from its own Player scene and derives direction from the validated requested angle.
- `PlayerHealth` owns HP. Only the server can apply damage; `MultiplayerSynchronizer` replicates `Health:CurrentHealth`, including the spawn value for late joiners.
- The server removes a depleted Player. `MultiplayerSpawner` propagates the despawn.
- The server broadcasts accepted shot results. The firing client reconciles its predicted tracer and other peers render the authoritative shot/impact.

### Combat message budget

| Message | Direction | Contents | Delivery |
|---|---|---|---|
| Shot request | Client → server | Shot ID, aim angle | Reliable, once per shot |
| Shot result | Server → clients | Shooter peer ID, shot ID, origin, hit flag, impact position/normal, resolved direction | Reliable, once per accepted shot |
| Shot rejection | Server → requesting client | Shot ID | Reliable, only when a valid request is rejected |
| Health | Server → clients | Current HP | On change through MultiplayerSynchronizer |

Clients do not submit position, origin, target, collision result, damage or HP. The server does not stream muzzle particles or tracer animation. Movement remains on its existing unreliable-ordered input path; combat is a discrete event and uses reliable delivery.

This is a prototype authority boundary, not anti-cheat hardening for public clients. Server raycasts use the server's current world state; lag compensation/server rewind is intentionally deferred until playtests show it is needed.

## Current limitations

- Network combat is merged through Issue #10 / PR #11. The server resolves cooldown, raycast, damage, HP and elimination; separate-peer and owner multiplayer acceptance are still pending.
- `GameState` stores the current round phase and each peer's local phase-start time as read-only data. Other systems can read `CurrentPhase` and `PhaseElapsedSeconds`; `RoundController` owns host-authoritative Inactive → Prepare (20 seconds) → Combat transitions. `CompleteRound()` is the explicit hook for starting the next Prepare, but no gameplay win condition calls it yet. Bomb objectives, round resolution and economy remain out of scope.
- There is no lobby browser, matchmaking, authentication or dedicated server.
- This friend-playtest setup is not hardened for untrusted public clients.

## Manual acceptance checklist

Evidence below reflects owner reports from local two-instance testing. Do not generalize it to Radmin or four-player acceptance.

- [x] Host can create a session.
- [x] One client can join using a local address on the same machine.
- [ ] A client on another machine can join using the host's Radmin VPN IPv4 address.
- [x] Each connected peer receives one Player in the tested host-plus-one-client scenario.
- [ ] Each peer controls only its own Player — not explicitly rechecked in the latest acceptance pass.
- [ ] The host simulates movement and facing for all Players — not explicitly rechecked in the latest acceptance pass.
- [x] A disconnected client can leave and rejoin; the owner previously confirmed repeated client disconnect/rejoin.
- [ ] A fifth peer is rejected by the four-player session.

Record the exact build/commit, machines, Radmin network, steps, observed result and evidence in the verification handoff. NET-01 and NET-02 remain Implemented until the complete acceptance criteria are exercised; do not mark them Verified from the partial local test.

### Combat acceptance — Issue #10

- [ ] Host can fire and resolve hits on the server.
- [ ] A remote client can fire; the server validates sender ownership and aim.
- [ ] Client prediction shows muzzle/audio/tracer immediately without client-side raycast or damage.
- [ ] Other peers see one authoritative shot effect; the shooter does not replay muzzle/audio on confirmation.
- [ ] Walls stop shots; a target hit changes HP on every peer.
- [ ] Cooldown and request rate limits reject spam.
- [ ] Invalid aim, replayed shot IDs, dead shooters and forged sender ownership cannot change gameplay state.
- [ ] Server elimination despawns the Player on every peer.
- [ ] A late joiner receives the current HP of already-spawned Players.
- [ ] Reconnect does not retain stale shot IDs or duplicate Players.

Automated CI can verify import, compilation, the local authoritative raycast/cooldown/health/elimination integration path and existing session lifecycle regression. Separate-peer replication, rejection and late-join behavior still require a host/client playtest.


## Baseline lifecycle audit — before automatic reconnect implementation (2026-12-18)

This section records what the current branch actually does. It is an audit of the existing implementation, not a claim that the lifecycle is complete or a target architecture.

### Ownership and responsibilities

| System / object | Current responsibility and owned state | Lifecycle observations |
|---|---|---|
| `Main` | Owns the `ENetMultiplayerPeer` reference, assigns `Multiplayer.MultiplayerPeer`, subscribes to multiplayer/spawner/UI signals, owns the peer-to-player registry and spawn-slot registry, and updates session UI. | It currently combines session coordination, player registry/spawn orchestration and UI coordination. `_networkPeer != null` is the main active-session guard; there is no explicit session phase/state. |
| `MultiplayerSpawner` | Configured by `Main._Ready` with the Player scene and a spawn limit of four; replicates server-created Player nodes under `SpawnedPlayers`. | Scene composition owns the spawner node; Main configures it and subscribes to its Spawned/Despawned signals. |
| `PlayerController` | Coordinates input, server movement, local camera/mouse ownership and Player child components. | Resolves required child nodes and initializes Movement/Equipment in `_Ready`; unsubscribes Health signals and releases mouse capture in `_ExitTree`. |
| `PlayerMovement` | Applies movement to a supplied CharacterBody2D. | Receives a borrowed body reference from PlayerController. It does not own or free the body. Calls before Initialize silently do nothing. |
| `PlayerEquipment` / usable item | Resolves the equipped item and passes the Player owner to it. | Equipment logs and returns if the child is absent or does not implement IUsableItem; this failure is not propagated to PlayerController as a failed Player initialization. |
| `PlayerHealth` / `PlayerVfx` | Health owns health state and emits changes; VFX owns visual feedback. | PlayerController subscribes to health events and unsubscribes on exit. VFX resolves its Body child in `_Ready`. |
| `Pistol` | Owns raycast configuration, shot effects, audio and active tweens. | Supports owner initialization before or after its own `_Ready` using a pending owner; kills active tweens in `_ExitTree`. Network firing is disabled in this slice. |

### Current startup order

1. `Main._Ready` loads the Player PackedScene.
2. It resolves required scene nodes, configures MultiplayerSpawner and subscribes to multiplayer, spawner and UI signals.
3. It initializes the disconnected UI.
4. Host path: create ENet server → assign it to `Multiplayer.MultiplayerPeer` → disable Host/Join and enable Disconnect → create the host Player.
5. Client path: create ENet client → assign it to `Multiplayer.MultiplayerPeer` → disable Host/Join and enable Disconnect → wait for ConnectedToServer or ConnectionFailed.
6. Player path: server sets peer ID, color and spawn position before adding the Player to SpawnedPlayers; PlayerController resolves and initializes its child components in `_Ready`.

The dependencies are prepared before the Host/Join button handlers can run in the normal successful initialization path. However, there is no explicit `IsReady`/session phase invariant that prevents use after partial initialization.

### Current active event flow

- Server PeerConnected → Main.SpawnPlayer → add Player under the configured spawn path → MultiplayerSpawner replicates it.
- MultiplayerSpawner Spawned → Main.RegisterPlayer; the server also calls RegisterPlayer after AddChild. RegisterPlayer is idempotent for the same Player instance.
- Client input → PlayerController.InputUpdated → Main RPC to peer 1 → server checks sender peer ID against the registered Player → QueueAuthoritativeInput.
- Server PeerDisconnected → Main.RemovePlayer → QueueFree the registered Player.
- Client ConnectionFailed or ServerDisconnected → Main.CloseSession.

### Current shutdown order

`Main.CloseSession` currently performs:

1. Set `Multiplayer.MultiplayerPeer = null`.
2. Set `_networkPeer = null`.
3. QueueFree each child under SpawnedPlayers.
4. Clear player and spawn-slot dictionaries.
5. Re-enable Host/Join and address input; disable Disconnect; update status.

`Main._ExitTree` unsubscribes multiplayer, spawner and UI signals, then detaches the peer if Main still owns one. PlayerController and Pistol release their own subscriptions/tweens in their respective `_ExitTree` callbacks.

This order is what the code currently does; it has not been proven to be the correct Godot multiplayer teardown order. In particular, peer detachment before queued Player deletion remains a conditional risk to investigate, not a confirmed root cause of the reported client freeze. There is no explicit Stopping phase or callback-generation/session token. The null peer check prevents SpawnPlayer from accepting a late peer-connected event after CloseSession starts, but not every callback is gated by a lifecycle state.

### Assumptions and failure handling

| Assumption | Current guard / behavior | Remaining gap |
|---|---|---|
| Player scene can be loaded | Main checks the PackedScene load result and emits PushError if it is null. | It returns from `_Ready` without setting an unavailable status or disabling Host/Join. The scene-authored buttons remain visually enabled but their handlers were never connected. This is a confirmed failure-path defect if the Player scene cannot load. |
| Required Main and Player child nodes exist | Required children are resolved with GetNode. | Missing/renamed nodes are not validated as a complete set and have no controlled rollback/fallback path. |
| ENet can create the requested peer | CreateServer/CreateClient return Error and the UI displays an immediate error. | No structured startup result or common rollback routine exists for failures after peer creation/assignment. |
| A client connection eventually succeeds or fails | ConnectedToServer, ConnectionFailed and ServerDisconnected callbacks are subscribed. | There is no application-level connection deadline or explicit timeout state. The no-host test's wait duration and callback result are unknown; do not assume the callback is broken or that the built-in timeout is adequate without measuring it. |
| A free Player spawn slot exists | Four slots and a four-player spawn limit are configured; SpawnPlayer warns and returns if no slot is available. | A connected peer is not rejected or otherwise recovered if Player creation cannot proceed. The host session is not rolled back if its own Player fails to spawn. |
| Player child components initialize correctly | PlayerController resolves required nodes; PlayerMovement and Equipment expose Initialize methods. | Equipment initialization failure is logged locally but does not fail Player readiness or notify Main. Movement calls before initialization silently no-op. |
| Network sender owns the submitted Player | Server maps remote sender ID to a registered Player and checks OwnerPeerId. Numeric input is checked for finite values and movement magnitude is clamped. | This is prototype validation only; no authentication/public-client security is claimed. |

### Recovery and retry currently available

- Immediate CreateServer/CreateClient errors leave the peer unassigned and show an error; the user can press Host/Join again.
- ConnectionFailed calls CloseSession, which restores the UI. If the callback arrives and cleanup completes, the user can manually press Join again.
- A normal client Disconnect followed by a manual rejoin has passed the owner's local playtest.
- ServerDisconnected also calls CloseSession, but the owner observed the client window becoming unresponsive when the host closes the room. This recovery path is therefore currently failing in that tested scenario.
- There is no automatic reconnect, retry/backoff policy, retry limit, or spawn retry/rejection protocol. A manual rejoin is not automatic recovery.
- No multiplayer lifecycle unit or integration tests currently exercise initialization failure, late callbacks, teardown ordering, host loss, connection timeout or retry. Existing CI checks repository validators, import/build/solution generation and a main-scene headless smoke test; those do not prove these network lifecycle paths.

### Audit result

| Question | Assessment |
|---|---|
| Does each system have create/operate/destroy responsibilities? | Partially. Player components have some clear ownership and cleanup; Main owns most session work but combines several responsibilities. |
| Is everything prepared before use? | In the normal path, mostly. Partial scene/component initialization is not consistently rejected or surfaced to the coordinator. |
| Is orchestration order explicit? | The normal path is visible in code, but lifecycle phases, invariants and shutdown ordering are not formally enforced. |
| Are assumptions validated? | Some network input and peer ownership assumptions are checked; scene/resource and spawn-readiness assumptions are incomplete. |
| Is failure handled? | Immediate peer creation errors and network callbacks have handlers; partial startup and spawn failure recovery are incomplete. |
| Can the system recover? | Manual reconnect is possible after successful cleanup; host-loss currently freezes the client in the owner's test. |
| Does it retry? | No automatic retry or backoff exists. |
| Is lifecycle behavior tested? | No automated multiplayer lifecycle integration tests; only limited manual host/client and rejoin evidence exists. |

This audit records the baseline before the reconnect implementation below. Its observations about the old shutdown and retry paths must not be read as claims about the current branch. The reported host-loss freeze remains unverified after the implementation; manual retesting is required before its cause or resolution can be claimed.


## Automatic reconnect — merged implementation

The client now retains the entered host address and retries after either `ConnectionFailed` or `ServerDisconnected`. This is a client recovery policy; it does not change the host-authoritative movement protocol.

- Connection phases are tracked inside `NetworkConnection`: Disconnected, Connecting, Connected, Reconnecting and Stopping. Main reads this state for UI and gameplay guards.
- A failed initial Join and a lost established connection both enter Reconnecting inside NetworkConnection. Main receives ConnectionLost only for the local client connection and clears that process's replicated gameplay state.
- Each retry creates a fresh `ENetMultiplayerPeer`; the previous peer is detached before another attempt begins.
- Each connection attempt has a 10-second application-level timeout. A timeout and Godot's `ConnectionFailed` signal both enter the same recovery path, so a silent attempt cannot leave the UI stuck indefinitely.
- Retry delay starts at approximately 1 second and doubles to a 15-second cap. Each delay receives up to ±20% jitter, capped at 15 seconds.
- Retries continue without a fixed attempt limit until a connection succeeds or the player presses **Cancel**.
- While Connecting or Reconnecting, Host/Join and address editing are disabled; the Disconnect button becomes **Cancel**.
- Cancel stops the retry timer, invalidates the pending recovery state, releases session resources and returns to Disconnected.
- A successful connection resets the retry counter and returns the button label to **Disconnect**.
- On connection loss, NetworkConnection changes state and stops timers synchronously, then emits ConnectionLost. Main synchronously stops local replicated Players, resets local Room/Round/Combat state and clears its Player registry. RoomLobby preserves the client resume token across this transport-loss reset; an explicit Disconnect or session teardown clears it. Only after that callback returns does NetworkConnection defer transport teardown, detach the peer, dispose the cached C# `Host` wrapper and close the ENet peer.
- In Godot 4.7.2, `ENetMultiplayerPeer.Close()` itself destroys its owned `ENetConnection`. The code therefore does not call `Host.Destroy()` before `Close()`, which would request a second destroy. It disposes the C# wrapper returned by `peer.Host` before closing the peer, addressing the wrapper-reference issue documented in Godot issue #98365.
- Failed `CreateServer` and `CreateClient` attempts close their candidate peer. If session attachment is rejected because a peer is already active, the candidate is also closed immediately.
- `NetworkConnection` owns peer creation/transport teardown, Multiplayer signal subscriptions and connection Timer nodes. Main owns its UI, spawner and gameplay-feature subscriptions and disconnects them in Main._ExitTree. Player event subscriptions are paired through `UnregisterPlayer` on normal despawn, peer removal and local gameplay reset.
- Player local ownership is cached when ownership is initialized/changed. Notifications and input processing no longer call `Multiplayer.GetUniqueId()` repeatedly while the session is being torn down.
- A reconnect creates a fresh transport session. If the same host session is still active, Issue #18 can rebind a surviving Player through its 30-second room reservation. This is not host migration or persistence across a host/session restart.

The backoff policy is intentionally simple and bounded. It is suitable for this private friend-playtest prototype; it is not a matchmaking or production-grade session-resumption protocol.

### Reconnect and session-lifecycle acceptance

**Automated on merged main (CI run #50155064697):**
- [x] Cancel an active Join attempt and verify the session peer is detached.
- [x] Exercise failed-connection recovery after the ENet peer becomes inactive.
- [x] Run three Host → Disconnect cycles and reuse UDP port 7000.
- [x] Repeat Disconnect after cleanup and verify no ENet peer or spawned Player remains.
- [x] Cancel Host immediately and verify Player processing stops before queued deletion.

**Manually confirmed by the owner:**
- [x] Close the host while a client is connected; the client leaves the old room and begins retrying (a brief pause was observed).
- [x] Restart the host at the same address; the client reconnects successfully and the owner reports no error.
- [x] Join while no host is running; the 10-second timeout and retry loop were observed.

**Still deferred / not explicitly confirmed:**
- [ ] Cancel during the backoff delay and confirm no later attempt starts.
- [ ] Cancel during an in-progress retry and confirm a late callback cannot restart retries.
- [ ] Verify exactly one fresh Player after remote reconnect, plus movement/facing replication after reconnect.
- [ ] Verify repeated remote host-loss/recovery does not duplicate Players.
- [ ] Test a separate machine over Radmin VPN.
- [ ] Test four-player capacity and fifth-peer rejection.

The automated same-process lifecycle test does not create two isolated MultiplayerAPI instances and does not replace Radmin or four-player manual acceptance. The original client-freeze root cause was not isolated; the owner confirmed successful reconnect after the fix, with a brief pause still observed.

## Configurable room lobby — Issue #12 (merged)

The room/lobby implementation is merged on `main` through PR #13.

- `NetworkConnection` owns the ENet peer and transport lifecycle. `Main` composes the Player scene lifecycle and injects Player spawn/despawn and lookup callbacks into `RoomLobby`. `RoomLobby` owns room participants, roles, Team A/B slot assignments, configuration, locks, match phase, room RPCs and lobby presentation.
- `ENetMultiplayerPeer.CreateServer` is configured for 17 remote clients; the host is an additional connection. The application room limit is 18 participants: up to 12 Players and 6 Spectators.
- The host starts as a Player in Team A slot 1. Joining clients explicitly request Player or Spectator. The server assigns an available Player slot or validates Spectator capacity; rejected requests do not create participants.
- Room snapshots are serialized as JSON strings and sent by an authority-only RPC. Client requests contain only role, target peer, slot or configuration intent; the server derives the sender from `GetRemoteSenderId` and validates host/self permissions, phase, locks, capacity and slot occupancy.
- Player scenes are spawned only after the host locks a valid lineup and starts the match. Ending the match despawns those Player scenes and returns all participants to Lobby. This prevents movement and combat during the lobby phase; bomb/round gameplay itself remains out of scope.
- Player slots are two separate editor-authored spawn groups with six markers each. Spectators have no Player scene and follow a selected active Player camera, with previous/next target controls. Free camera and voice/chat are not included.
- New Player joins during Match are rejected; new Spectator joins are accepted if capacity allows. A Player presenting a valid resume token within the 30-second reservation reclaims the same Team/Slot and eliminated state. An expired or invalid token during Match falls back to Spectator if capacity allows, otherwise the join is rejected. Tokens are delivered through a targeted authority RPC and never included in room snapshots.
- The only available map/mode entries are Test Arena and the draft Bomb objective. Numeric settings are validated (round time 30–300 seconds, 1–30 rounds, 1–6 slots/team, 0–6 Spectators). The 2v2 bomb-mode design remains distinct from the room's 6v6 capacity ceiling.

Automated lifecycle coverage checks Host/Lobby/Match start and teardown, Player spawn/despawn, and the Prepare-to-Combat timer transition. Separate-peer role/capacity, late-join Spectator phase synchronization, drag/drop, spectator camera and Radmin tests remain manual acceptance requirements.


## Network component ownership

- `NetworkConnection` owns ENet creation/closure, connection state, Multiplayer connection callbacks, timeout and reconnect backoff. It emits peer-level and local-connection lifecycle events.
- `Main` coordinates local Room/Round/Combat/Player cleanup after its own client loses the host. For a remote Player disconnect during Match, Main keeps the existing Player node and responds to RoomLobby's resume/expiry events by rebinding or detaching its PeerId. RoomLobby never accesses PlayerController.
- `PlayerMovementNetwork` owns the unreliable-ordered movement-input RPC and validates that the RPC sender owns the resolved Player. Main forwards local Player input to it.
- `CombatNetwork` continues to own the reliable combat request/result RPCs independently.
- Movement RPC routing uses the matching scene path `Main/PlayerMovementNetwork` on host and clients. All peers must run the same build.


### Player reconnect reservation — Issue #18

- A Player receives a cryptographically random 256-bit resume token from the server when admitted. The token is scoped to the active room session, sent by targeted authority RPC and never included in participant snapshots.
- The client preserves this token only across automatic transport-loss reset. Explicit Disconnect, Lobby/session reset and host teardown clear it.
- During Match, disconnect reserves the existing Team/Slot for 30 seconds. Main sets the replicated PlayerController.IsControllable flag false immediately; movement and combat RPCs reject input, but the character remains vulnerable. A valid token rebinds the same participant to the new PeerId; the existing living character is reused, not respawned. The token remains stable across repeated reconnects, while the server's IsConnected flag prevents simultaneous duplicate claims. If the new Join arrives before the old peer's disconnect callback, one pending resume request waits up to 30 seconds and is completed automatically when the old peer is released.
- At the exact deadline, the reservation is removed. Main detaches the old PeerId from any surviving character but leaves that character stationary and vulnerable. A later Join during Match becomes Spectator only if capacity is available.
- A Player killed while disconnected is recorded as eliminated before the character is despawned. Issue #19 owns eliminated-Player spectating; Issue #20 owns next-round reset.
- All peers must run the same build because the Join RPC now carries a resume-token argument and participant snapshots add IsConnected/IsEliminated fields.
- This token is a bearer credential, not account authentication. ENet is not encrypted; do not treat this prototype as secure for public clients.


Issue #18 automated verification: push run [#391](https://github.com/TN13007/OnlineGame/actions/runs/50381702794) and PR run [#392](https://github.com/TN13007/OnlineGame/actions/runs/50381712949) passed on exact head SHA `60c9f5244507ebffb40133cc097c1765fcf88162`. These runs cover the repository validators, Godot import, C# build, main-scene smoke and the multiplayer lifecycle test. Separate host/client reconnect, kill-while-disconnected, expiry fallback and repeated-cycle tests remain manual acceptance.
