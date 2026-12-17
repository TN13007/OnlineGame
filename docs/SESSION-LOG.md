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

## Open findings

### NET-LIFE-01 — Client freezes when host closes the room

- **First reported:** 2026-12-18
- **Branch / build:** `feat/7-host-authoritative-multiplayer` / `72cbaac709186e51dd3eac4c3bc17fcef3669642`
- **Status:** Reconnection recovery is implemented on the PR branch; the original freeze's root cause remains unconfirmed and manual retest is pending.
- **Observation:** During a two-instance test, the host closes the room. The client game window remains open but becomes unresponsive/frozen. The user reports no error in Godot Output or Debugger.
- **Expected:** Client remains responsive after server loss, enters Reconnecting, and either reconnects or can be canceled back to a usable Disconnected state.
- **Evidence available:** User's manual test report. No captured engine log, crash dump, stack trace or exact freeze duration yet.
- **Hypotheses (unconfirmed):** Shutdown ordering, scene-tree/multiplayer callbacks during peer teardown, or another main-thread stall. None is established as the cause.
- **Current code path:** `Main.OnServerDisconnected → QueueConnectionRecovery → deferred ProcessConnectionRecovery → ReleaseSessionResources → ScheduleReconnect`.
- **Implementation added:** Recovery work is deferred out of the multiplayer signal callback; spawned Players are queued for deletion before the peer is detached; diagnostic messages mark cleanup and detach boundaries. The client then retries using a fresh ENet peer.
- **Evidence limitation:** These changes have not yet been manually retested. They do not establish the original freeze's root cause or prove it is fixed.
- **Next verification:** Close the host while the client is connected. If the client freezes again, capture the last `Network session lost`, `Releasing multiplayer session players`, `Detaching multiplayer peer` and `Multiplayer peer detached` messages, plus the exact build and elapsed time.

### NET-LIFE-02 — Join attempt with no host does not reach a usable failure state

- **First reported:** 2026-12-18
- **Branch / build:** `feat/7-host-authoritative-multiplayer` / `72cbaac709186e51dd3eac4c3bc17fcef3669642`
- **Status:** Automatic retry and a 10-second per-attempt timeout are implemented on the PR branch; manual confirmation is pending.
- **Observation:** User tried joining when nobody was hosting. No player appeared and movement was unavailable; the Disconnect control remained usable. The user did not report a Godot error.
- **Expected:** A failed attempt times out after 10 seconds or earlier via `ConnectionFailed`, then the client retries indefinitely with backoff. Cancel must stop retries and restore the disconnected UI.
- **Evidence available:** User's manual test report. Wait duration and whether the failure callback fired are unknown.
- **Hypotheses (unconfirmed):** ENet may still be waiting for its connection timeout, or the failure callback/UI reset path may not complete. Not yet established.
- **Implementation added:** Each attempt has a 10-second application timeout. Retry delay starts near 1 second, doubles to a 15-second cap with ±20% jitter, and has no attempt limit. The Cancel button is available while connecting and while waiting for the next attempt.
- **Next verification:** Join with no host, wait through at least two retries, then Cancel during both an active attempt and a backoff delay. Confirm no stale timer/callback starts another attempt afterward.

## Session entries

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
