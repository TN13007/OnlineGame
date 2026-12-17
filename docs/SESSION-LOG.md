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
- **Status:** Open — not yet reproduced or diagnosed independently.
- **Observation:** During a two-instance test, the host closes the room. The client game window remains open but becomes unresponsive/frozen. The user reports no error in Godot Output or Debugger.
- **Expected:** Client detects server loss, stops session activity, releases session-owned resources and returns to a usable disconnected state without freezing.
- **Evidence available:** User's manual test report. No captured engine log, crash dump, stack trace or exact freeze duration yet.
- **Hypotheses (unconfirmed):** Shutdown ordering, scene-tree/multiplayer callbacks during peer teardown, or another main-thread stall. None is established as the cause.
- **Relevant code path to inspect:** `Main.OnServerDisconnected → CloseSession → MultiplayerPeer detach → spawned Player cleanup`, plus Player lifecycle callbacks and MultiplayerSpawner/MultiplayerSynchronizer behavior.
- **Attempts:** No code fix attempted for this report.
- **Next investigation:** Trace current ownership and callbacks; determine whether the main thread is blocked and inspect engine logs/process behavior before changing teardown order.

### NET-LIFE-02 — Join attempt with no host does not reach a usable failure state

- **First reported:** 2026-12-18
- **Branch / build:** `feat/7-host-authoritative-multiplayer` / `72cbaac709186e51dd3eac4c3bc17fcef3669642`
- **Status:** Open — connection-failure timing and UI state need confirmation.
- **Observation:** User tried joining when nobody was hosting. No player appeared and movement was unavailable; the Disconnect control remained usable. The user did not report a Godot error.
- **Expected:** A failed connection attempt eventually produces clear feedback and restores a usable disconnected UI state.
- **Evidence available:** User's manual test report. Wait duration and whether the failure callback fired are unknown.
- **Hypotheses (unconfirmed):** ENet may still be waiting for its connection timeout, or the failure callback/UI reset path may not complete. Not yet established.
- **Attempts:** No code fix attempted for this report.
- **Next investigation:** Record elapsed time, status text and button states from Join until failure; trace `ConnectionFailed → CloseSession` and verify the documented Godot ENet timeout behavior.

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
