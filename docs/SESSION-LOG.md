# Current Findings and Session Log

This file is the short index of unresolved findings and owner decisions. Read it when a task touches one of these areas. Historical session entries are preserved in [history/2026-12.md](history/2026-12.md); search that archive by Issue, error, commit or subsystem only when earlier evidence is needed.

## Recording rules

- Add a dated entry for meaningful repository work that produces an error, failed check, runtime/playtest finding, owner decision or unresolved action.
- Preserve exact error text when available. Separate observation from hypothesis; never present an unverified cause as fact.
- Record branch/commit/build, reproduction, expected vs actual result, checks, attempted fixes and outcomes when known.
- Keep unresolved findings here. When resolved, retain the original record in history and add the resolving commit plus verification evidence; do not erase failed attempts.
- Do not add ordinary chat or read the full archive for every task.

## Current unresolved findings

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

### MATCH-ROUND-01 — Manual acceptance of integrated Match/Round remains outstanding

- **Integrated code:** PR #33 merged into `main` at `a73f4723baf5613d30cb0c0d7a4ca7df1bcc35b2`.
- **Automated evidence:** deterministic tests cover round outcome, score, side rotation, first-to-7 completion and connected-versus-disconnected reset. The single-process lifecycle test exercises Prepare → Combat → Result → Prepare, Player reset and barrier state.
- **Not established:** a complete two-instance Match/Round playtest, elimination/respawn between live peers, side swap after round 3, first-to-7 Match end, reconnect across Prepare and physical-network acceptance. The separate-process test only covers join, Match start/Prepare replication and host-loss detection.
- **Next check:** owner plays the integrated loop in two game instances and records the exact build, steps and outcome. Do not mark CORE-01/ROUND-01 Verified before that evidence exists.

### MATCH-RULE-01 — Bomb timeout and Team-to-side mapping need owner confirmation

- **Current integrated behavior:** the elimination-based slice resolves a Combat timeout with both teams alive as a draw.
- **Existing product decision:** Issue #22 records that a live Bomb-mode timeout awards Defenders.
- **Unresolved dependency:** Team A/B identity and physical spawn-side rotation do not establish which team is Attack or Defend. Do not infer that mapping or silently replace the current draw rule.
- **Next check:** owner confirms the Attack/Defend mapping and timeout policy before Bomb Objective integration.


## Historical records

- [December 2026 session entries and preserved evidence](history/2026-12.md)
