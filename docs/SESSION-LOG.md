# Work Session and Error Log

This is the durable handoff log for work sessions on OnlineGame. Read it during every Context Check so unresolved failures, previous attempts and owner decisions are not lost between conversations.

## Recording rules

- Add one dated entry for each meaningful repository work session. Do not add an entry for ordinary chat that does not inspect, change, test or decide repository work.
- Record new CI failures, build/test errors, runtime bugs and playtest findings in the session where they occur. Do not rely on conversation history as the only record.
- Preserve the exact error text when available. If no error text exists, record the observed behavior and explicitly say that no log/error was captured.
- Separate **Observation** (what happened) from **Hypothesis** (possible cause). Never promote a hypothesis to a confirmed cause without evidence.
- Record branch and exact commit SHA/build when known, reproduction steps, expected vs actual result, checks performed, attempted fixes and their outcomes.
- Keep unresolved items open across sessions. When resolved, link the fixing commit and verification evidence; do not erase the original failure.
- Record owner decisions and constraints that materially affect implementation. Do not store secrets, credentials, private addresses or unrelated personal information.
- Keep entries concise. This is an engineering memory and handoff record, not a transcript.

## Current findings and follow-up

### NET-LIFE-01 — Client pauses briefly when host closes the room

- **First reported:** 2026-12-18
- **Branch / build:** `feat/7-host-authoritative-multiplayer` / `72cbaac709186e51dd3eac4c3bc17fcef3669642` (original failure)
- **Status:** Recovery manually retested successfully after PR #8 was merged. The client still pauses briefly before leaving the old room and retrying; the original pause/root cause has not been measured or isolated.
- **Observation:** During a two-instance test, the host closes the room. The client game window remains open but becomes unresponsive/frozen. The user reports no error in Godot Output or Debugger.
- **Expected:** Client remains responsive after server loss, enters Reconnecting, and either reconnects or can be canceled back to a usable Disconnected state.
- **Evidence available:** User's manual test report. No captured engine log, crash dump, stack trace or exact freeze duration yet.
- **Hypotheses (unconfirmed):** Shutdown ordering, scene-tree/multiplayer callbacks during peer teardown, or another main-thread stall. None is established as the cause.
- **Current code path:** `Main.OnServerDisconnected → QueueConnectionRecovery → deferred ProcessConnectionRecovery → ReleaseSessionResources → ScheduleReconnect`.
- **Implementation added:** Recovery work is deferred out of the multiplayer signal callback; spawned Players are queued for deletion before the peer is detached; diagnostic messages mark cleanup and detach boundaries. The client then retries using a fresh ENet peer.
- **Latest owner retest:** After the host was restarted at the same address, the client reconnected successfully and the owner reported no error. This confirms recovery, not elimination of the brief pause or the root cause of that pause.
- **Remaining follow-up:** Only investigate the brief pause if it becomes a player-facing problem. If the client becomes permanently unresponsive again, capture the last `Network session lost`, `Releasing multiplayer session players`, `Detaching multiplayer peer` and `Multiplayer peer detached` messages, plus the exact build and elapsed time.

### NET-LIFE-02 — Cancel behavior during reconnect has not been manually confirmed

- **First reported:** 2026-12-18
- **Branch / build:** `feat/7-host-authoritative-multiplayer` / `72cbaac709186e51dd3eac4c3bc17fcef3669642`
- **Status:** The 10-second timeout/retry loop was observed in the owner's test, and successful reconnection after host restart was later confirmed. Manual Cancel during backoff and during an in-progress retry remains unverified; active-Join cancellation is covered by CI.
- **Observation:** User tried joining when nobody was hosting. No player appeared and movement was unavailable; the client later displayed the timeout/retry status. The screenshot confirms retry attempt 3, but not Cancel behavior or successful reconnection.
- **Expected:** A failed attempt times out after 10 seconds or earlier via `ConnectionFailed`, then the client retries indefinitely with backoff. Cancel must stop retries and restore the disconnected UI.
- **Evidence available:** User's manual test report. Wait duration and whether the failure callback fired are unknown.
- **Hypotheses (unconfirmed):** ENet may still be waiting for its connection timeout, or the failure callback/UI reset path may not complete. Not yet established.
- **Implementation added:** Each attempt has a 10-second application timeout. Retry delay starts near 1 second, doubles to a 15-second cap with ±20% jitter, and has no attempt limit. The Cancel button is available while connecting and while waiting for the next attempt.
- **Remaining verification:** If this control path is needed before the next playtest, press Cancel during backoff and during an in-progress retry. Confirm no stale timer/callback starts another attempt afterward.

## Session entries

### 2026-12-19 — Eliminated-Player teammate spectating (Issue #19 / PR #30)

- **Branch / latest code before docs sync:** `feat/19-eliminated-player-spectating` / `811daca615d6a5ffa9b7b2b2b24c5eb86a5cd56d`.
- **Current behavior gap:** Room Spectators already use Player cameras and Previous/Next controls, but a Player eliminated while disconnected has no camera target path after reconnect. Converting them to RoomRoles.Spectator would discard their Player identity and Team/Slot.
- **Implementation:** RoomMembership returns same-Team participants who are connected and not eliminated, sorted by PeerId. RoomLobby exposes the authoritative local eliminated-Player state and shows existing spectator controls to that Player without changing their role. Main reuses existing Player cameras, selects a living teammate, cycles targets and refreshes/clears the target when room snapshots or Player spawn/despawn events change eligibility.
- **Scope boundary:** No changes to round reset (#20), bomb objective (#21), round resolution (#22), resume token protocol or room snapshot schema. A teammate becoming eligible again is handled when authoritative membership data is refreshed; actual Prepare restoration remains #20.
- **Automated coverage added:** one, multiple and zero eligible teammates; deterministic order; excludes enemies, eliminated teammates and disconnected teammates; verifies the Player role/Team/Slot remains unchanged; verifies eligibility recovers when a teammate becomes active again. A follow-up assertion instantiates the real Player scene and verifies the spectator camera can be enabled/disabled while `IsControllable` remains false.
- **Test-infrastructure audit:** Reused the existing `scenes/tests/network_session_lifecycle_test.tscn` / `tests/NetworkSessionLifecycleTest.cs` harness. The current harness is a single-process headless Godot integration test plus direct deterministic assertions; Python `unittest` only covers repository validators. There is no separate .NET unit-test project and no multi-process client/server replication test yet. This scope and the rule to extend the existing harness first are documented in `docs/GODOT-TESTING.md`. No new framework or dependency was added.
- **Verification:** Push CI [#50471495693](https://github.com/TN13007/OnlineGame/actions/runs/50471495693) and PR CI [#50471499093](https://github.com/TN13007/OnlineGame/actions/runs/50471499093) passed on exact code SHA `3f3d3bea4429fa10b1ce389192cdd41b70515965`, including the full headless lifecycle test. The documentation follow-up is being revalidated on its latest PR head. Two-instance camera/switching acceptance remains owner manual verification; do not mark Issue #19 Verified until that is recorded.

### 2026-12-19 — Shared round state and repeatable Prepare transition

- **Branch:** `feat/14-five-zone-round-prepare`; PR #15 remains open.
- **Owner decision:** Add a small shared GameState for round phase/time. Other systems read it; RoundController owns phase transitions and the Prepare timer. Completing a round should return to Prepare.
- **Implementation:** GameState exposes the current phase, the local monotonic phase-start tick and elapsed seconds as read-only data. RoundController applies host-authoritative phase changes into GameState, starts its timer from the recorded transition time, and exposes CompleteRound() to begin another Prepare from Combat. Each peer records its own local timestamp when it receives a phase; remote monotonic clocks are not compared.
- **Scope boundary:** No round-resolution or victory condition exists yet, so CompleteRound() is an explicit hook and is not called automatically by gameplay.
- **CI feedback:** Run #235 caught two stale `RoundController.Phase` references in the lifecycle test; both were changed to `GameState.RoundPhase` in commit `98cadc7141df33c01b15d2479bd9bc1dc6030a01`. Run #237 compiled and completed its listed jobs, but its log had no lifecycle-test `PASS` line because `--quit-after 10` could terminate the async test early. Run #238 removed that frame limit and exposed a test issue: it waited 900 frames although Main's application timeout is 10 seconds; CI failed with `Unreachable Join did not enter reconnect recovery`. The wait now uses a 15-second monotonic deadline and accepts either valid recovery status (`Connection attempt failed.` or `Connection attempt timed out.`), with CI retaining a 60-second watchdog. Run #243 then passed the full lifecycle integration test and confirmed the repeated Prepare cycle, but exposed `No multiplayer peer is assigned. Unable to get unique ID.` in `RoundController.SetMatchActive(false)` during session reset. The stack trace showed `RoomLobby.ResetSession → Main.OnMatchActiveChanged → RoundController.SetMatchActive` after the peer had been detached. RoundController now checks for an assigned peer before querying server authority; its phase-change logging also handles the local no-peer teardown path. Main's late-phase broadcast guard now follows the same check order. Run #245 confirmed that guard but exposed a second path: a disconnected client fell through to `SetInactive()`, which attempted an RPC because a peer object still existed even though it was not connected. The fallback now applies Inactive locally, and `PublishPhase()` only sends an RPC when the peer has server authority; otherwise it applies the local state. **Final verification:** PR CI #247 passed on exact code head SHA `9b9bff765bd70a236465c9ff46955fd060094897`: repository validation, 13 validator tests, Godot import, .NET Release build, solution generation, main-scene smoke and the complete multiplayer lifecycle integration test. The log contains the `PASS` line for the repeated Prepare cycle and three Host/Disconnect cycles; neither the unassigned-peer error nor disconnected-RPC error remains. The pre-existing `pistol_shot.wav` import warning remains unchanged. Manual two-instance phase synchronization is still owner acceptance.


### 2026-12-18 — Five-zone map and round phase review / runtime diagnostics

- **Branch:** `feat/14-five-zone-round-prepare`; PR #15.
- **Code review:** `RoundController` owns only Inactive/Prepare/Combat and the host-side Prepare timer. `Main` composes it with `RoomLobby.MatchActiveChanged`; RoomLobby continues to own Lobby/Match. Host sends reliable phase RPCs; room changes while Match is active trigger a phase broadcast so late-joining Spectators receive the current phase.
- **Map review:** five named floor zones and six corridor polygons are present; static-body walls leave openings at the intended connections. Team A/B spawn markers are positioned in their respective waiting rooms. Spawn selection remains the existing team/slot marker lookup in Main.
- **Review findings:** no blocking defect identified in the inspected phase transition/lifecycle path. Late-join phase replication and visual/pathing remain manual acceptance items; phase broadcasts are sent to all peers on room changes, not only the joining peer.
- **Owner request:** add readable Godot Output logs for Prepare countdown start and every actual phase transition. Logs are emitted on host and clients; duplicate phase snapshots do not print duplicate transition lines.
- **Verification:** [PR CI #231](https://github.com/TN13007/OnlineGame/actions/runs/50342343086) passed on exact code/logging commit `457b88eba21827872d576be74220eaa4a1a97bf2`: repository validation, 13 validator tests, Godot import, .NET Release build, solution generation, main-scene smoke and multiplayer lifecycle integration test. No local Godot execution is claimed.


### NET-LIFE-03 — Host could not recreate the ENet server after Disconnect (resolved)

- **First reported:** 2026-12-18
- **Branch / build:** PR #8 branch; exact tested SHA was not captured with the screenshot.
- **Status:** Resolved in merged PR #8. Main-branch CI verifies repeated same-process Host/Disconnect cycles and UDP 7000 reuse; the owner later confirmed successful host restart and client reconnect without an error.
- **Observation:** After the host session is stopped, pressing Host again in the same game instance fails. The UI reports `Could not host: CantCreate`; Godot Output reports `Couldn't create an ENet host.` The client pauses briefly, leaves the old room and displays automatic reconnect retries.
- **Hypothesis (supported, not yet confirmed by owner retest):** Detaching the peer from MultiplayerAPI and dropping the C# reference did not explicitly destroy the underlying ENet host/socket. Godot issue #89891 documents a same-port recreation case where destroying `ENetMultiplayerPeer.Host` before closing the peer releases the port. This is evidence for the hypothesis, not proof that it was the only cause in this project.
- **Additional observed error:** Output also reports `No multiplayer peer is assigned. Unable to get unique ID.` twice during teardown. The prior PlayerController property queried `Multiplayer.GetUniqueId()` whenever ownership was checked. The implementation now caches local ownership during initialization/ownership changes so teardown notifications do not repeatedly query MultiplayerAPI.
- **Previous implementation note:** The earlier cleanup explicitly called `Host.Destroy()` and then `peer.Close()`. The exact Godot 4.7.2 source shows `ENetMultiplayerPeer.close()` already flushes and destroys every owned host; the explicit preceding Destroy therefore requested a second destroy. This is corrected in the current lifecycle refactor.
- **Verification:** Push CI run #104 and pull-request CI run #105 both passed on implementation commit `26697f403144e012758f3bcd7e35f1586fe2215f`. The new host/Disconnect/Host regression test passed on UDP 7000, in addition to repository validation, 13 Python tests, Godot import, .NET Release build, solution generation and main-scene smoke. The test does not prove remote client reconnection or absence of a transient frame pause.
- **Verification note:** The owner subsequently restarted the host at the same address and confirmed that the client reconnected successfully. The CI regression remains the evidence for repeated same-process port reuse.


### 2026-12-18 — Multiplayer lifecycle playtest feedback

- **Branch / commit:** `feat/7-host-authoritative-multiplayer` / `72cbaac709186e51dd3eac4c3bc17fcef3669642`
- **Scope:** Host/client connection, player spawn/despawn, reconnect and disconnect behavior.
- **Passed according to user:** Host plus one client connects; each join creates exactly one Player with a distinct color; repeated client disconnect/rejoin works.
- **New findings:** NET-LIFE-01 and NET-LIFE-02 above.
- **Not tested / not established:** Four-player capacity, fifth-peer rejection, Radmin two-machine connection, exact connection timeout duration, cause of client freeze.
- **Decision:** Design and document system lifecycle/ownership/dependency order before making further multiplayer teardown fixes.
- **Documentation completed in this work session:** Added `docs/SYSTEM-LIFECYCLE.md` and its template; added this persistent session/error log; updated `docs/WORKFLOW.md`, `AGENTS.md`, `docs/ai/README.md` and `docs/PROJECT-STATUS.md` so the lifecycle design and session-log review are part of the normal workflow.
- **Automated verification:** PR CI run #60 passed on documentation commit `cb817932c6767faff45b24e49726f0bb33b2bcc0`: repository validator, 13 validator tests, Godot import, .NET Release build, solution generation and main-scene headless smoke. The session-log update itself will be checked by the subsequent CI run on its new commit.
- **Next step:** Complete the lifecycle inventory and trace the affected network/session/player lifecycle before editing runtime code.


### 2026-12-18 — Multiplayer lifecycle code audit

- **Branch / commit reviewed:** `feat/7-host-authoritative-multiplayer` / `c7cb4c1335c1d4659544ef83d279945ec575de88`
- **Scope:** Inspect actual creation, readiness, active event flow, shutdown, cleanup, assumptions, failure handling, recovery and retry for Main/ENet/MultiplayerSpawner/Player.
- **Code changed:** None. This was an inspection and documentation update only.
- **Audit document:** Added the as-implemented lifecycle audit to `docs/NETWORKING.md`. It records current owners, startup/event/shutdown order, assumptions, recovery paths and test gaps. It is explicitly not a proposed refactor.
- **Confirmed gap:** If `GD.Load<PackedScene>(PlayerScenePath)` returns null, `Main._Ready` logs an error and returns before disabling the scene-authored Host/Join buttons or wiring their handlers. The UI therefore remains visually enabled but inert in this failure case.
- **Confirmed design gap:** No application-level session phase/state or automatic retry/backoff exists. `_networkPeer != null` is the primary active-session guard. Immediate peer creation errors can be retried manually; connection retry is manual only after the failure callback completes cleanup.
- **Conditional gaps:** Required child node paths are assumed to exist; PlayerEquipment initialization failure is logged but not propagated as Player initialization failure; a spawn-slot failure leaves the peer connected without a Player; partial startup has no common rollback path.
- **Shutdown risk, not proven cause:** `CloseSession` detaches `Multiplayer.MultiplayerPeer` before QueueFree of spawned Players. No evidence yet proves this ordering causes the observed freeze.
- **Existing manual evidence:** Host + one client, unique Player per join, and repeated client disconnect/rejoin passed according to the owner. Host shutdown freezes the client. No-host join behavior remains inconclusive because wait duration and ConnectionFailed callback were not recorded.
- **Test gap:** Existing CI does not exercise multiplayer session lifecycle integration. No automated coverage was found for partial initialization, host loss, failed connection timeout, late callbacks, spawn failure or retry.
- **Next step:** Reproduce and trace the host-loss freeze and measure no-host connection failure timing. Agree the required lifecycle/recovery behavior, then preview code and focused integration tests before implementation.


### 2026-12-18 — Automatic reconnect implementation

- **Branch:** `feat/7-host-authoritative-multiplayer`
- **Owner decision:** Automatically retry indefinitely after failed Join or host/network loss. The player can Cancel at any time or wait for recovery.
- **Code commits:** `49f6b42e53fefc0e586fbafbf3198c999c9b905a`, `d6b8a0d0f28d1edafc9136d36b7afc20c5f8c24e`, `336adbc8ac7a05ce617e576b36052b1433051855`.
- **Implementation:** Added explicit session phases in Main, fresh ENet peer creation per attempt, deferred disconnect recovery, an application-level 10-second connection-attempt timeout, and retry backoff starting near 1 second with exponential growth to 15 seconds and ±20% jitter. Retry count is unlimited; Cancel stops both timers and returns to Disconnected.
- **Player/session behavior:** Spawned Player nodes and peer/player registries are cleared when a connection is lost. A successful reconnect receives a fresh Player from the host; this prototype does not preserve match state across host restart.
- **Diagnostics:** Added Output markers around recovery, player cleanup and peer detachment to help identify where a repeated freeze occurs.
- **Documentation:** Updated NETWORKING.md with the retry policy and manual acceptance cases. NET-LIFE-01 and NET-LIFE-02 remain open until the owner tests the new build.
- **Verification:** Initial push CI run #80 failed during .NET compilation because `Timer` was ambiguous between `Godot.Timer` and `System.Threading.Timer`. Added the explicit `using Timer = Godot.Timer;` alias in commit `57e7ea5110ff7a6e38c3d19374879b77cf28cf2a`. Push CI run #84 passed on exact implementation commit `c17d2266070d6d2d53ee7c44b14b7bc90b68f229`: repository validation, 13 Python tests, Godot import, .NET Release build, solution generation and main-scene smoke all succeeded. Manual multiplayer acceptance has not been run on the new implementation.
- **Next step:** Verify CI on the exact latest PR head, then run the reconnect checklist in NETWORKING.md. Do not mark the two findings Verified based on CI alone.

### 2026-12-18 — Host re-creation failure and teardown hardening

- **Branch:** `feat/7-host-authoritative-multiplayer`; user did not capture the exact SHA of the build shown in the screenshot.
- **Observation:** After host shutdown, the client pauses briefly, leaves the room and begins automatic retry. The host cannot create a new room in the same application instance: `Could not host: CantCreate`; Output shows `Couldn't create an ENet host.` Two `No multiplayer peer is assigned. Unable to get unique ID.` errors were also captured during teardown.
- **Confirmed from code:** Main detached the peer and cleared its reference without explicitly destroying `ENetMultiplayerPeer.Host`. PlayerController also queried `Multiplayer.GetUniqueId()` as part of its repeatedly evaluated local-ownership property.
- **Hypothesis:** The native ENet host retained the UDP socket. Upstream Godot issue #89891 reports the same-port recreation failure and a workaround that destroys `peer.Host` before `peer.Close()`; this remains a hypothesis until this project's regression test and owner retest pass.
- **Changes:** Centralized ENet cleanup for normal shutdown, reconnect, application exit and failed peer creation; cache PlayerController local ownership; add a headless Main-scene integration test for Host → Disconnect → Host on UDP 7000; run it in CI.
- **Automated evidence:** Push CI #104 and PR CI #105 passed on `26697f403144e012758f3bcd7e35f1586fe2215f`.
- **Manual verification still required:** Two-instance host loss, client retry/reconnect, repeated host creation and Cancel behavior.


### 2026-12-18 — Pair Main session creation and teardown

- **Branch:** `feat/7-host-authoritative-multiplayer`; implementation is part of PR #8 and remains unmerged.
- **Owner request:** Make session creation and resource cleanup symmetrical: every session-owned allocation/registration must have a corresponding release/unregistration, in reverse dependency order.
- **Code audit:** Main-lifetime resources are the two Timer nodes, MultiplayerAPI/MultiplayerSpawner/UI subscriptions and scene references. Session-lifetime resources are the configured ENet peer, MultiplayerAPI assignment, Player instances, Player event subscriptions and peer/spawn registries. The timers are application-owned; only their running work is stopped per session.
- **Changes:** Added a guarded `CreateSession(peer)` ownership transfer and a single idempotent `DestroySession()` path for Cancel, reconnect recovery and Main exit. Teardown stops both timers, unregisters Player events before QueueFree, clears registries, detaches the MultiplayerAPI peer, disposes the C# Host wrapper and calls peer.Close. Failed peer attachment closes the candidate peer. Normal Player despawn/removal now shares `UnregisterPlayer`.
- **Engine source verification:** Inspected Godot tag `4.7.2-stable`. `ENetMultiplayerPeer::close()` already flushes and destroys its owned `ENetConnection`. Calling `Host.Destroy()` before `peer.Close()` requests a second destroy in this version. The C# wrapper issue is handled by disposing the wrapper returned from `peer.Host` before calling `peer.Close()`, consistent with Godot issue #98365. References: https://github.com/godotengine/godot/blob/4.7.2-stable/modules/enet/enet_multiplayer_peer.cpp and https://github.com/godotengine/godot/issues/98365.
- **Regression test:** Expanded the headless lifecycle test to cancel an active local Join attempt, then run three Host → Disconnect cycles, invoke Disconnect twice, and assert no ENet peer remains assigned to MultiplayerAPI and no spawned Player remains after teardown.
- **First CI result:** Push CI #121 failed in the new test because `Multiplayer.HasMultiplayerPeer()` is true for Godot's engine-managed offline peer in the disconnected state. The code incorrectly treated that baseline as an active session. Updated the guard to use Main's owned `_networkPeer` and the test to assert the API has returned to `OfflineMultiplayerPeer`.
- **Second CI result:** The client-cancel path completed and the peer was detached, but the test's exact `OfflineMultiplayerPeer` type assertion failed. Godot 4.7.2 leaves the MultiplayerAPI peer null after explicit `MultiplayerPeer = null`; the test now checks that no `ENetMultiplayerPeer` remains instead of requiring a specific offline wrapper.
- **Verification:** Push CI #134 and PR CI #135 both passed on `f4bde3802a7cde8dcffafda1612a5d138ce219d8`. All checks passed, including the expanded session lifecycle integration test. Manual two-instance reconnect, client responsiveness and Radmin tests remain separate.


### 2026-12-18 — Player processing after immediate Host cancellation

- **Branch:** `feat/7-host-authoritative-multiplayer`; owner-reported manual build SHA not captured.
- **Observation:** Creating a Host and pressing Cancel immediately produces `No multiplayer peer is assigned. Unable to get unique ID.` The stack trace identifies `PlayerController._PhysicsProcess → MultiplayerApi.IsServer()` at `PlayerController.cs:177`.
- **Cause established by trace and code:** `DestroySession` queued the spawned Player for deletion, then detached the MultiplayerAPI peer. `QueueFree()` is deferred, so the Player could receive another physics callback before it left the scene tree and query `Multiplayer.IsServer()` with no peer assigned.
- **Change:** Added idempotent `PlayerController.StopSessionProcessing()`. Main calls it before unregistering and queueing each Player. It marks the Player as stopping, disables physics and unhandled-input processing, disables its camera and releases mouse capture. Both processing callbacks also guard the stopping state.
- **Test correction:** The lifecycle integration test now explicitly covers Host → immediate Cancel while the Player is still present, asserts processing is disabled before yielding, then waits across physics/process frames. Repeated Disconnect is tested after the first cleanup completes rather than invoking both signals in the same synchronous stack.
- **Verification:** Pending CI on the resulting branch head. Owner manual retest is still required.
- **Next manual test:** Start Host and immediately Cancel; confirm no MultiplayerAPI error appears. Repeat with a client connected, then test host recreation and reconnect separately.


### 2026-12-18 — ENet Host getter called after peer became inactive

- **Branch:** `feat/7-host-authoritative-multiplayer`; owner reproduced host-loss recovery with a client retrying, then reported an error at `Main.CloseEnetPeer → peer.Host`.
- **Observation:** Godot reports `Condition "!_is_active()" is true` from `ENetMultiplayerPeer::get_host()`. The stack reaches `DestroySession` through deferred `ProcessConnectionRecovery`.
- **Cause established by stack and engine contract:** Recovery is allowed to run after the remote disconnect has already made the ENet peer inactive. `CloseEnetPeer` queried `peer.Host` during teardown, but Godot's getter requires an active peer. Teardown must not obtain a resource through a state-dependent getter after the connection is lost.
- **Change:** Capture the `ENetConnection` wrapper immediately after successful `CreateServer`/`CreateClient`, while the peer is active, and retain it alongside the owned peer. `DestroySession` transfers both references to local variables and clears Main's ownership fields before detaching. `CloseEnetPeer` now accepts the cached wrapper and never calls `peer.Host`. Failed CreateServer/CreateClient candidates are closed without querying Host because they have no successfully-created Host wrapper.
- **Regression coverage:** Added an integration path that joins an address with no server, waits for the connection-failure callback to enter retry recovery, then cancels and asserts the session peer is detached. This exercises cleanup after a failed connection rather than cancelling before the callback.
- **Verification:** Pending CI on the resulting branch head. Remote Host → Client server-disconnect remains a manual acceptance test because the current headless test harness does not yet create two isolated MultiplayerAPI instances.
- **Next manual test:** Keep Client connected, close Host, wait for retry, restart Host on the same address, and confirm Client reconnects without ENet getter errors or duplicate Player instances.


### 2026-12-18 — PR #8 merged and reconnect retested

- **Default-branch commit:** `e502219ba1d0ed0766cb9889e1918eea72db8ce3`.
- **Integration:** PR #8 was merged. The only branch reported by GitHub is now `main`; there are no open PRs.
- **CI:** Push CI run [#50155064697](https://github.com/TN13007/OnlineGame/actions/runs/50155064697) passed on the exact merge commit. Repository validation, 13 validator tests, Godot import, .NET Release build, solution generation, main-scene smoke and multiplayer lifecycle integration all passed.
- **Owner manual result:** The client left the old room, retried, and successfully reconnected after the host restarted at the same address. The owner reported no error. A brief pause during host loss was observed.
- **Still deferred:** Radmin two-machine testing, four-player capacity/fifth-peer rejection, explicit Cancel during backoff/retry, and post-reconnect movement/facing plus duplicate-Player verification.
- **Decision:** Do not expand networking work before the next gameplay feature. Preserve the remaining acceptance checks as deferred follow-up; do not describe them as passed.
- **Known unrelated warning:** Earlier Godot import reported a size/seek warning for `assets/audio/pistol_shot.wav`; its integrity remains unverified.


### 2026-12-18 — Repository folder cleanup

- **PR:** #9, retitled as a chore for repository cleanup and documentation synchronization.
- **Scope:** Group existing C# scripts by responsibility under `scripts/arena/`, `scripts/combat/` and `scripts/player/`; keep `scripts/Main.cs` at the root as the scene composition entry point.
- **Resource safety:** Move matching `.uid` sidecars with their scripts and update the affected `res://` script paths in the arena, pistol and player scenes. No scene hierarchy, gameplay code, resource contents, dependencies or project settings are intentionally changed.
- **Other cleanup:** Clarify the resulting layout in README and the Godot development guide; correct the project-status statement about open pull requests.
- **Verification:** Pending CI on the resulting PR head SHA. Godot import, static validation, validator tests, C# build, solution generation and main-scene smoke must pass before handoff.


### 2026-12-18 — Server-authoritative combat implementation (Issue #10)

- **Branch / PR:** `feat/10-server-authoritative-combat` / PR #11, based on main commit `5715e0ffcae9810a02eb2c2577fdd3a0091006d7`.
- **Owner decision:** Apply the established server-authoritative simulation + client-side presentation prediction model. Keep Godot High-level Multiplayer; split only responsibilities with different authority or reasons to change.
- **Implementation:** Split `Pistol` simulation from `PistolPresentation`; clients predict muzzle/audio/tracer and send only shot ID + aim angle. `CombatNetwork` validates sender/player/shot sequence/rate and routes reliable shot RPCs. Server owns cooldown, spread, raycast, damage, HP mutation and elimination.
- **Replication:** Add `Health:CurrentHealth` to the existing Player `MultiplayerSynchronizer` spawn/on-change configuration. Server queues depleted Player deletion; MultiplayerSpawner propagates despawn.
- **Ownership:** Main keeps its existing Player registry and injects its resolver into CombatNetwork. No second registry or general-purpose combat framework was added.
- **Tests added:** Extend the existing headless session lifecycle integration test with authoritative wall raycast, cooldown, server HP mutation and MultiplayerSpawner elimination checks. Separate-peer replication and late join still require manual multiplayer acceptance.
- **Non-goals preserved:** Ammo/reload, lag compensation, server rewind, client hit prediction, rollback, custom interpolation, teams/rounds/economy and dedicated server.
- **First CI result:** PR CI #200 failed during .NET compilation with `CS0067`: `PlayerController.ShotResolved` was no longer raised after firing moved to the request/result flow. The event had no subscribers in the repository and was removed rather than kept as a dead API.
- **Verification:** PR CI #203 passed on exact implementation SHA `16029f77c10c49182df58d46dfde823267a2fd66`. Passed repository validation, 13 validator tests, Godot 4.7.2 import, .NET Release build, Godot solution generation, main-scene smoke and the multiplayer lifecycle integration test (including the new local authoritative wall-shot, cooldown, HP and despawn assertions). This run does not simulate separate peers. Owner host/client, late-join and reconnect combat acceptance remains outstanding.



### 2026-12-18 — Configurable room lobby and spectator roles (Issue #12)

- **Branch / base:** `feat/12-configurable-room-lobby`, created from PR #11 head `d71cc5bcab062acfc2e7feb11b6da9ff02c05e44`. PR #11 remains unchanged and unmerged.
- **Owner-approved scope:** Up to 12 Player slots across Team A/B, up to 6 Spectator slots, 18 total connections, editable room settings, separate lineup/config locks, host start/end, late-join Spectators and selected-Player spectator camera.
- **Implementation direction:** Main retains ENet and Player lifecycle ownership. RoomLobby owns room state, role/slot/config validation, RPC requests/snapshots and lobby UI. The server derives the sender peer ID and validates every mutation.
- **Player lifecycle assumption:** No Player character is spawned during Lobby. The server spawns Player scenes when a valid lineup is locked and the host starts Match; ending Match despawns them and returns participants to Lobby. This prevents movement and combat before match start.
- **Available content:** Test Arena is the only map and the draft Bomb objective is the only mode entry. The room exposes numeric configuration; this does not implement bomb or round gameplay and does not claim the current mode supports 6v6.
- **Changes prepared:** 12 remote ENet clients plus host capacity; two six-marker team spawn groups; Player/Spectator role and slot UI; drag/drop Player slots; host-validated configuration and lock/start/end requests; Spectator follow/cycle camera; lifecycle test updated for Lobby-before-Match behavior; vision/catalog/status/networking docs updated.
- **Commits:** Implementation `c0ac255f67203ba90bec742dcd8c63af6fd9499d`; compile fix `f8120a53e9a98799db16ffd6e676ca693cc6ddb5` corrected a misplaced `using` directive reported by CI #210.
- **PR:** #13 is open against `feat/10-server-authoritative-combat`; merge PR #11 first, then retarget PR #13 to `main`.
- **Verification:** CI run #211 passed on exact head SHA `f8120a53e9a98799db16ffd6e676ca693cc6ddb5`: repository validation, 13 validator tests, Godot import, .NET Release build, solution generation, main-scene smoke and multiplayer host shutdown/port reuse. No local Godot/.NET run is claimed in this session.
- **Manual acceptance still required:** Separate-peer role requests and authority, 12+6 capacity and 19th-peer rejection, late-join Spectator snapshot/camera, drag/drop, Radmin networking, reconnect behavior and visual usability.


### 2026-12-18 — Room lobby playtest: disposed Player on client disconnect

- **Reported branch/build:** PR #13 / `feat/12-configurable-room-lobby`; the exact executable commit was not supplied. PR head at investigation time: `84595686f335f2e328934ffb6c8a5bbed3278fa6`.
- **Owner observation:** Room configuration, lineup lock and map/config editing worked in manual playtest. When a client closed the game, the host logged:
  `System.ObjectDisposedException: Cannot access a disposed object. Object name: 'PlayerController'.`
  Stack: `PlayerController.StopSessionProcessing → Main.RemovePlayer → RoomLobby.RemovePeer → Main.OnPeerDisconnected`.
- **Code path confirmed:** `Main.OnPeerDisconnected` calls `RoomLobby.RemovePeer`; when the disconnected participant is a Player during Match, RoomLobby invokes Main's `RemovePlayer` callback. `RemovePlayer` previously called native Node methods without checking whether the Player's Godot instance was still valid.
- **Hypothesis (not yet proven):** MultiplayerSpawner or an earlier death/despawn path may have invalidated the Player before the peer-disconnect callback reached Main. The stack proves the invalid native call, not which earlier event disposed the node.
- **Focused fix:** Make `Main.RemovePlayer` skip native calls for an invalid Godot object, and make `PlayerController.StopSessionProcessing` safe when invoked on a disposed wrapper. Extend the lifecycle test to invoke StopSessionProcessing on a Player after its despawn frame.
- **Round-flow observation:** RoomConfiguration stores `RoundTimeSeconds` and `RoundCount`, but runtime state currently only has Lobby/Match phases. There is no round index/score/timer, no round-end condition, and no respawn/reset between rounds. PlayerHealth depletion currently queues the Player node for deletion. This is a missing feature, not a failure of the room-config UI.
- **Round design remains open:** The first mode's vision describes bomb-objective win conditions, but bomb plant/defuse is not implemented; side switching and round-count victory semantics are also undecided. Do not invent these rules while fixing the disconnect bug.
- **Verification:** Fix and regression test pending CI on the resulting exact branch head. Manual client-exit retest pending.


### 2026-12-18 — Five-zone arena and timed Prepare phase (Issue #14)

- **Owner decision:** Build the test map as two waiting rooms at opposite ends, Mid between them, and A/B sites near Team B's waiting room. Move each team's six spawn markers into its waiting room. Prepare lasts 20 seconds.
- **Research:** Godot 4.7 High-level Multiplayer documents authority-only RPCs, `CallLocal` for host execution and reliable delivery for discrete state changes. The implementation uses the existing ENet listen server and a reliable authority RPC rather than adding a second replication system.
- **Current code evidence:** `RoomLobby` owns Lobby/Match and emits `MatchActiveChanged`; `Main` already composes Player and CombatNetwork lifecycles. The existing spawn callback resolves Team+Slot to editor-authored Marker2D nodes, so moving markers requires no spawn algorithm change.
- **Implementation boundary:** New `RoundController` owns only `Inactive → Prepare → Combat` and the Prepare timer. Main wires Match lifecycle and late-join phase synchronization. RoomLobby remains responsible for Lobby/Match and broadcasts RoomChanged after server snapshots.
- **Non-goals:** No bomb, scoring, round result, side switch, respawn, next round, economy or Prepare action restrictions.
- **Verification target:** Extend the existing headless lifecycle integration test to assert immediate Prepare, timed Combat and Inactive after session teardown. Owner manual acceptance is required for visual map readability/pathing and two-instance phase sync.
- **Branch:** `feat/14-five-zone-round-prepare`, based on main `19c2a6f2edc4b2db5361c4c93b0a5f7b94d72ffc`.
- **CI feedback:** The first CI head failed repository validation because wall node names contained underscores; these were renamed to PascalCase. The next build exposed an ambiguous `Timer` reference between `Godot.Timer` and `System.Threading.Timer`; the Godot type is now explicitly aliased. CI run #224 passed all configured steps, but its Godot logs exposed a teardown `NullReferenceException`: `ResetSession` called `RefreshSpectatorCamera` after marking the room inactive, and that method still accessed Multiplayer during `Main._ExitTree`. A session-active guard was added so camera refresh does not query Multiplayer after reset.
- **Verification:** CI run #226 passed on exact head SHA `d02df989edd4a7b78010f1f99ed9f16eed02b56b`: repository validation, 13 validator tests, Godot import, .NET Release build, solution generation, main-scene smoke and multiplayer lifecycle integration test. The teardown `NullReferenceException` no longer appears in the final CI logs. The pre-existing `pistol_shot.wav` size/seek warning remains unchanged.
- **Manual acceptance pending:** owner visual/pathing review and host-client phase synchronization, including late-joining Spectator.


### 2026-12-19 — Safe multiplayer teardown (Issue #17)

- **Context:** PR #15 `feat/14-five-zone-round-prepare` is still open. This fix is developed as a stacked PR based on its exact head `e676c362631a3138d3de3d57a0f502c6fb876848`; PR #15 itself is not modified or merged.
- **Confirmed failure path:** an inactive ENet peer can still be assigned to MultiplayerAPI when `ServerDisconnected` arrives. A late callback querying `Multiplayer.IsServer()` can fail; if that happens inside `RoomLobby.ResetSession()` event dispatch, the exception previously aborted `Main.DestroySession()` before timers, Players and the peer were all released.
- **Implementation:** enter `Reconnecting` synchronously before deferring recovery; stop Player processing and reset local session systems before later callbacks; cache host/client role in `RoundController` for the active Match and reset phase locally without Multiplayer queries; guard room UI/RPC and combat RPC callbacks before authority queries; isolate each cleanup operation, log failures and continue releasing remaining resources; always attempt `peer.Close()` even if disposing the cached Host wrapper fails.
- **Regression coverage:** the multiplayer lifecycle integration test injects a one-shot throwing `MatchActiveChanged` subscriber during teardown, asserts cleanup continuation, then frees Main during an active Match and verifies a replacement Main can bind UDP 7000.
- **Branch:** `fix/17-safe-session-teardown`, stacked on PR #15.
- **Verification:** CI run [#50359327617](https://github.com/TN13007/OnlineGame/actions/runs/50359327617) passed on exact code/test head SHA `b1eab4a270583fc070e2c11e681d7e770e7d9c7b`: repository validation, 13 validator tests, Godot import, .NET Release build (0 warnings / 0 errors), solution generation, main-scene smoke and multiplayer lifecycle integration test. The test confirmed cleanup continues after the injected callback failure and that freeing Main during an active Match releases UDP 7000 for a replacement Main. The expected cleanup warning was logged. The pre-existing `pistol_shot.wav` import-size/seek error remains unchanged. No local Godot/.NET run is claimed. Manual two-instance host-loss/reconnect acceptance remains outstanding.


### 2026-12-19 — Separate remote-peer disconnect from local connection recovery

- **Context:** While reviewing the session lifecycle split on `feat/14-five-zone-round-prepare`, the cleanup flow was ambiguous because QueueConnectionRecovery sounded like a generic response to every disconnect.
- **Code clarification:** Rename the client-local recovery path to QueueLocalConnectionRecovery / ProcessLocalConnectionRecovery. Its callers are local connection failure, server loss and connection timeout. It clears only the current process's replicated room/round/combat state before reconnecting.
- **Host behavior:** Main.OnPeerDisconnected remains a separate server-side path and calls only RoomLobby.RemovePeer(peerId). It does not reset the host's RoomLobby, RoundController, CombatNetwork or ENet session. The current membership policy removes that participant and despawns their Player during Match; reconnect reservation remains a separate follow-up.
- **Host shutdown:** Full DestroySession remains reserved for the local process ending its own session (host Cancel/exit, or a client cleaning up its own lost connection).
- **Verification boundary:** Existing headless lifecycle tests cover local teardown/recovery, not a real remote-peer disconnect. Manual two-instance acceptance must confirm that closing one client leaves the host and a second client in the room.

### 2026-12-19 — Extract connection transport and movement RPC ownership

- NetworkConnection owns ENet peer creation and closure, cached host wrapper, connection state, Multiplayer connection signal subscriptions, timeout and reconnect backoff. It reports local connection loss synchronously so Main can clear only its own replicated gameplay state before deferred transport teardown.
- PlayerMovementNetwork owns the unreliable-ordered movement RPC and sender-to-Player validation. Main forwards PlayerController input to this feature adapter. The RPC node path changes to Main/PlayerMovementNetwork; host and clients must use matching scene/script versions.
- Main remains the scene composition root and coordinates local gameplay cleanup. Remote peer disconnect only calls RoomLobby.RemovePeer. CombatNetwork remains unchanged.
- The headless lifecycle test asserts NetworkConnection state transitions and ownership while retaining host teardown, retry and UDP port-reuse coverage. Separate-peer movement and disconnect behavior still require manual acceptance.


### 2026-12-19 — Split RoomLobby ownership and remove Player dependencies (Issue #24 / PR #25)

- **Owner decision:** A parent system knows only its direct child systems. Cross-branch coordination belongs to the common parent, not to sibling systems calling each other.
- **Before:** RoomLobby received `SpawnPlayer`, `RemovePlayer` and `ResolvePlayer` callbacks from Main. It also spawned/despawned Players during Start/End and controlled Player spectator cameras. These callbacks hid direct Player dependencies rather than removing them.
- **After:** RoomLobby owns and coordinates RoomMembership, RoomConfiguration, RoomLifecycle and RoomReplication. These are plain C# objects with no independent scene lifetime. RoomLobby contains no PlayerController reference or Player lifecycle callback.
- **Main coordination:** RoomLobby emits MatchStartRequested with a copied Player lineup. Main performs transactional spawning and reports success/failure through CompleteMatchStart. For Match end, Main despawns its registered Players and reports completion. Main also owns spectator target selection and Player camera activation.
- **Membership/disconnect:** Main handles the remote peer event by updating RoomLobby membership and then removing the corresponding Player from its own registry. RoomLobby never calls Player cleanup.
- **Protocol:** Keep RPC methods on the existing RoomLobby node and preserve the serialized snapshot field names. RoomReplication owns serialization/deserialization and payload validation, avoiding a node-path change for RPCs.
- **Regression coverage:** the lifecycle integration test now asserts RoomMembership capacity, role/slot rules, RoomConfiguration validation, RoomLifecycle transition gating and RoomReplication snapshot round-trip. Existing Match start/end and teardown integration checks remain in place.
- **Branch / PR:** `refactor/24-split-room-lobby-systems` / [PR #25](https://github.com/TN13007/OnlineGame/pull/25).
- **Verification:** CI run [#50372721206](https://github.com/TN13007/OnlineGame/actions/runs/50372721206) passed on exact head SHA `7d134c0cfd2b4fc90e27a3a5c92d7d669d937e3e`: repository validation, validator tests, Godot import, .NET Release build, solution generation, main-scene smoke and multiplayer lifecycle integration test. Manual separate-peer/Radmin and visual Spectator-camera acceptance have not been run for this refactor.


### 2026-12-19 — Split RoundController phase and timer responsibilities (Issue #16)

- **Base:** `main` commit `5cfff355111b335451d9bdd53de21750bdd876e2`; CI push run #322 passed on that exact SHA.
- **Owner-approved boundary:** RoundController is the parent coordinator. It owns the phase and timer components; Main remains the composition root. GameState stays a Main-level shared snapshot so other systems can read phase/time without depending on RoundController internals.
- **Implementation:** Extract `RoundPhase` to apply phase changes to GameState and forward transition notifications. Extract `RoundTimer` to own the timed-phase countdown. RoundController retains host authority, RPC replication, Match activation and composition of these components. The existing Inactive → Prepare → Combat flow and public CompleteRound() hook are preserved.
- **Deliberate deferral:** Do not create an empty RoundResult component yet. Combat elimination and Bomb Objective do not currently produce round-outcome inputs. Add result commitment/resolution when those sources are implemented under Issues #21–#22. Match scoring and side rotation remain a separate MatchController responsibility.
- **Verification:** CI run [#326](https://github.com/TN13007/OnlineGame/actions/runs/50376311898) passed on exact PR head SHA `f3c00aea3081e6da95c3fa5d1d6d9597c54b8cdb`: repository validation, validator tests, Godot import, .NET Release build, solution generation, main-scene smoke and multiplayer lifecycle integration test. The integration test PASS line confirms immediate Prepare, timed Combat, repeated Prepare → Combat, Match-end reset and session teardown. The existing `pistol_shot.wav` import error and NetworkConnection detach cleanup warnings also appear on baseline main CI run #322, so they are not introduced by this PR. Two-instance phase replication remains manual acceptance.


### 2026-12-19 — Player reconnect reservation (Issue #18)

- **Base:** main commit `6c0ed245bd33c70a62db9a412015bf766fea23ad`; PR #26 is merged. Its failed push workflow was a transient Checkout network error; rerun attempt 2 (#329), PR workflow #330 and main push run #331 all passed.
- **Owner-approved behavior:** a Player disconnecting during Match retains Team/Slot for exactly 30 seconds. Their existing character remains at its current position, becomes stationary after the existing input timeout and remains vulnerable. Disconnect alone is not elimination. A character killed while disconnected remains eliminated for that round. No replacement controllable character is spawned for a disconnected owner.
- **Identity:** the server generates a cryptographically random 256-bit session-scoped resume token for each Player. The token is delivered by targeted RoomLobby authority RPC, kept by the client across transport-loss reset, included in Join requests and excluded from room snapshots. The same token remains valid across repeated reconnects; the participant's IsConnected state prevents a second simultaneous claim. If Join arrives before the old PeerDisconnected callback, one pending request waits up to 30 seconds and is completed automatically when the old peer is released. The token is cleared on role change to Spectator, reservation expiry, Match-end reservation cleanup, Lobby reset or session teardown.
- **Ownership:** RoomMembership owns participant flags, token mapping and monotonic reservation deadlines. RoomLobby owns RPC validation, reservation expiry and membership snapshots. Main remains the composition root and owns Player node rebinding/detachment through RoomLobby events. RoomLobby never references PlayerController.
- **Expiry:** when the 30-second deadline is reached, RoomMembership removes the reservation and token. Main sets the surviving character's OwnerPeerId to 0 and unregisters it from movement/combat routing without despawning it. This prevents a reused ENet PeerId from controlling an orphaned character. A later Match join falls back to Spectator if capacity allows, otherwise it is rejected. If a new Join request arrives before the old peer's disconnect callback, RoomLobby holds one pending resume request for up to 30 seconds and completes it automatically when the old peer is released; a competing claim is rejected.
- **Control and elimination:** Main replicates PlayerController.IsControllable=false as soon as a reservation starts. PlayerMovementNetwork and CombatNetwork reject input while false; incoming damage is unchanged. PlayerController emits an authoritative elimination event before freeing the depleted character; Main records the eliminated flag in RoomMembership. Reconnect restores the same logical participant and status; eliminated spectating is deferred to Issue #19 and next-round reset to Issue #20.
- **Automated coverage added:** reconnect at 5 and 29 seconds, Team/Slot preservation, eliminated-state preservation, duplicate claim rejection, exact expiry at 30 seconds, non-extended deadline on duplicate disconnect notification, snapshot state replication without token leakage, and Match-end reservation cleanup.
- **Manual acceptance required:** separate host/client instances; disconnect/reconnect at 5 and 29 seconds; kill while disconnected; verify stationary but vulnerable character; reconnect after expiry and test Spectator capacity; repeated reconnect cycles; ensure no duplicate Player nodes or stale PeerId control. CI is not a substitute for these checks.
- **Branch / PR:** `feat/18-player-reconnect-reservation` / [PR #27](https://github.com/TN13007/OnlineGame/pull/27), open. Initial CI build exposed an ambiguous `RandomNumberGenerator` reference between Godot and .NET; the code now explicitly uses `System.Security.Cryptography.RandomNumberGenerator`. Final push run [#391](https://github.com/TN13007/OnlineGame/actions/runs/50381702794) and PR run [#392](https://github.com/TN13007/OnlineGame/actions/runs/50381712949) both passed on exact head SHA `60c9f5244507ebffb40133cc097c1765fcf88162`.


### NET-RECONNECT-02 — Manual Disconnect clears Player resume token

- **First reported:** 2026-12-19
- **Branch / PR:** `feat/18-player-reconnect-reservation` / [PR #27](https://github.com/TN13007/OnlineGame/pull/27)
- **Observation:** During a Match, using the in-game Disconnect button then reconnecting caused the server to reject the client with the normal "Players cannot join after the match has started" message.
- **Confirmed cause:** `Main.CloseSession` called `ResetLocalSession()` with its default `preserveResumeToken = false`, clearing the client token before `NetworkConnection.Disconnect()` raised the server-side disconnect event. The server therefore received a normal Player join without a resume token.
- **Fix:** Preserve the resume token when closing a session while the local RoomLobby snapshot says the Match is active. Lobby disconnects continue to clear the token so a stale reservation token is not carried into a later Match.
- **Verification at time of initial report:** Pending CI and separate host/client retest. This was later resolved by the fix and owner retest recorded in the 2026-12-19 merge-confirmation entry below.


### 2026-12-19 — Player reconnect manual retest and merge confirmation

- **Merge:** PR #27 merged into `main` at `9d832cd9f42cdeca854c6288f1f80d8efae27236`. Exact implementation head: `ef19cc1a2ffa7201a86b5a934b1253e2bba9dbc2`.
- **CI:** Godot C# CI passed on the exact PR head for both push and pull_request events: [push run](https://github.com/TN13007/OnlineGame/actions/runs/50383653048), [PR run](https://github.com/TN13007/OnlineGame/actions/runs/50383657537).
- **Owner manual test:** used two separate game instances. During Match, the client used the in-game Disconnect button, moved around, then reconnected. It resumed the same character at the exact position where it disconnected. The disconnected character remained stationary and could still take damage. When killed while disconnected, it remained dead/eliminated after reconnect.
- **Result:** primary in-Match reconnect path and the previously reported manual-Disconnect token-clearing regression are resolved. This manual test does not cover all timing/expiry/race cases.
- **Still not manually verified:** exact reconnect at 5s and 29s, post-expiry Spectator fallback with/without capacity, pending resume claim racing the old PeerDisconnected callback, repeated reconnect cycles and duplicate/stale ownership checks. Automated deterministic tests cover several of these cases; manual network acceptance remains separate.
- **Issue state:** #18 implementation merged; #17 and #24 implementation PRs are also merged. Remaining round work stays under #19–#22 and parent #16.


### 2026-12-19 — Separate-process multiplayer integration test (Issue #31)

- **Base:** `main` at `19cd5996c802f18ec1ff005eebd8d136d10deb3e`; branch `test/31-multiplayer-process-integration`.
- **Gap:** the existing `NetworkSessionLifecycleTest` runs one Godot process. It verifies local lifecycle and deterministic membership rules, but cannot prove actual ENet communication between independent host/client processes.
- **Implementation:** add `NetworkPeerIntegrationTest` with host/client roles, plus a Python standard-library runner that launches both Godot processes, waits for host readiness, coordinates client verification through a temporary file, enforces timeouts, prints both logs and cleans up remaining processes.
- **Scenario:** client joins as Player; both peers observe two Player participants; host locks lineup and starts Match; both peers observe two spawned Player nodes and Prepare; host disconnects; client must enter Reconnecting.
- **Non-goals:** no gameplay/network protocol changes, new dependencies, cross-machine/VPN testing, reconnect-reservation timing/race coverage or visual/game-feel acceptance.
- **Verification:** push run [#50472361893](https://github.com/TN13007/OnlineGame/actions/runs/50472361893) and PR run [#50472398956](https://github.com/TN13007/OnlineGame/actions/runs/50472398956) both passed on test head SHA `67bfd5ff3f4ee02b62d27cb6757e727a5f52691b`. The exact two-process logs show host readiness, client match readiness, host disconnect, client host-loss detection and PASS from both processes. Repository validation, Python validator tests, Godot import, C# build, solution generation, main-scene smoke and the existing single-process lifecycle test also passed. The known NetworkConnection detach warning still appears during cleanup, consistent with prior baseline CI logs; it does not fail this scenario. The two-process loopback scenario is now automated; physical-network/VPN, visual camera, input and reconnect timing/race acceptance remain manual.

 
### 2026-12-19 — Elimination-based Match/Round vertical slice (Issue #16 / Draft PR #33)

- **Branch / base:** `feat/16-match-round-vertical-slice`, based on main `eb070769e27c8c07f90749f30a7a9d7cca5b5466`.
- **Owner-approved scope:** one vertical slice using elimination and round timeout; defer bomb plant/defuse, shop, economy and skill purchases. Keep the repository's layered system architecture: Main composes peer systems; RoundController and MatchController coordinate focused low-level systems.
- **Implementation:** RoundController now composes RoundPhase, RoundTimer, RoundOutcome, RoundReset and ArenaState. MatchController composes MatchScore, SideRotation and MatchResult. Main coordinates RoomLobby snapshots, Player reset/spawn and Match/Round results.
- **Round rules:** Prepare 20s, Combat uses configured round time, Result 2s. A Team wins by eliminating the opposing Team; timeout with both Teams alive is currently a draw. First Team to 7 points wins. Physical spawn sides rotate every 3 played rounds; draws count toward rotation.
- **Reset correction:** the first implementation reset every reserved Player on Prepare. Review against the already-approved reconnect behavior showed this was wrong: disconnected characters must keep their existing state and position, and an eliminated disconnected Player must not be respawned before reconnect. Main now skips disconnected participants; RoomMembership clears elimination only for connected Players. Regression assertions cover both disconnected preservation and reset after reconnect.
- **Verification:** Initial PR head `f7aeba951b317098ee904ecb4227c737551a34d2` passed CI run #462. After the disconnected-state correction, push run #463 and PR run #464 both passed on `42b8c7e9894365cb332ecdbd0a25a5eba9e4293f`. The documentation follow-up is on `f488699021cf61c11e6d833d1511fde26e343543`; its exact-head CI is checked before handoff.
- **Not yet verified:** full two-instance round cycle, actual team elimination and respawn, side swap at round 3, first-to-7 Match end, reconnect across Prepare, score/result visibility to clients and physical-network/VPN behavior. The current headless round test uses the single-host test harness and does not establish these multiplayer outcomes.
- **Open rule dependency:** Issue #22 says a live round timeout awards Defenders, while this simple slice currently treats both teams alive at timeout as a draw. The initial Attack/Defend mapping must be confirmed before bomb-mode integration; do not silently treat Team A as Defender or Attacker.

