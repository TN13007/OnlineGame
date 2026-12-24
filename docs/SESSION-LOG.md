# Current Findings and Session Log

This file is the short index of unresolved findings and owner decisions. Read it when a task touches one of these areas. Historical session entries are preserved in [history/2026-12.md](history/2026-12.md); search that archive by Issue, error, commit or subsystem only when earlier evidence is needed.

## Recording rules

- Add a dated entry for meaningful repository work that produces an error, failed check, runtime/playtest finding, owner decision or unresolved action.
- Preserve exact error text when available. Separate observation from hypothesis; never present an unverified cause as fact.
- Record branch/commit/build, reproduction, expected vs actual result, checks, attempted fixes and outcomes when known.
- Keep unresolved findings here. When resolved, retain the original record in history and add the resolving commit plus verification evidence; do not erase failed attempts.
- Do not add ordinary chat or read the full archive for every task.

## Current unresolved findings

### PLAYER-REGISTRY-01 — Replicated Player may remain indexed by its previous PeerId

- **Recorded:** 2026-12-22
- **Tracking:** [Issue #39](https://github.com/TN13007/OnlineGame/issues/39).
- **Status:** [PR #40](https://github.com/TN13007/OnlineGame/pull/40) merged on 2026-12-22 as `5c6b6e980fbde33f6ce6f3c1911afc058c40eb97`. Push CI [#51069690085](https://github.com/TN13007/OnlineGame/actions/runs/51069690085) and PR CI [#51069700109](https://github.com/TN13007/OnlineGame/actions/runs/51069700109) **Passed** on exact head `27a8f6bc88e4776c5d232fe560f5e38d938389a0`. This fixes the per-process Player registry reindex on OwnerPeerId changes. PR #38's six-process eliminated-spectator reconnect scenario still needs to be rerun with the fix integrated; manual two-machine reconnect remains outstanding.
- **Confirmed source facts:**
  - `PlayerController.OwnerPeerId` emits `OwnerPeerIdChanged` whenever the property changes.
  - Before this fix, `Main.RegisterPlayer` subscribed to that event for PeerId 0, but removed the subscription after registering a positive PeerId.
  - The host handles `RoomLobby.PlayerResumed(previousPeerId, newPeerId)` and manually reindexes its server Player. A remote client does not receive that host-local event.
  - PR #38's failing helper `GetPlayer(newPeerId)` reads `Main._playersByPeer`; it does not independently enumerate `SpawnedPlayers` or the SceneTree. Therefore its timeout proves a registry lookup failure, not by itself that the replica node is absent.
- **Observed external failure:** PR #38 head `b56d0025bf4b7990c7cce6e3a11672c52d478e6b`, CI run [#51053206841](https://github.com/TN13007/OnlineGame/actions/runs/51053206841), failed the six-process eliminated-Player spectating step while waiting to resolve the reconnected teammate through the Player lookup.
- **Resolution:** PR #40 keeps OwnerPeerIdChanged subscribed for the registered Player lifetime, removes stale keys for the exact replica and registers its current positive PeerId. The old hypothesis is no longer the current implementation direction; PR #38's separate SceneTree-node and registry assertions remain useful when its six-process scenario is rerun.
- **Integrated fix:** PR #40 keeps OwnerPeerIdChanged subscribed until UnregisterPlayer; on each change it removes all registry keys that point to that exact Player instance, forgets old combat lookup state and indexes the current positive PeerId. PeerId 0 has no peer lookup entry.
- **Identity decision:** RoomMembership currently reuses the same server-side RoomParticipant object during valid resume while moving its PeerId key. ParticipantId is not required for this defect and is not added here. ResumeToken remains the reconnect authorization credential, not an identifier.
- **Acceptance still required:** the lifecycle regression and two-process Match/Round checks passed on the code commit above. PR #38's six-process E2E still needs to be rerun with this fix integrated; it must assert SceneTree replica existence separately from registry resolution. Manual two-machine reconnect remains outside CI evidence.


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

### MATCH-ROUND-01 — Owner manual acceptance of the elimination-based 1v1 Match/Round loop

- **Accepted:** 2026-12-22, for a one-Host / one-Client 1v1 session.
- **Evidence:** owner-supplied Host/Client runtime log. Exact build/commit SHA and physical network topology were not included; do not infer a Radmin or separate-machine test.
- **Observed phase flow:** Host and Client logged Inactive → Prepare → Combat → Result and repeated the next-round cycle. Host countdowns in the supplied log were Prepare 20.0s, Combat 120.0s and Result 2.0s.
- **Observed scoring:** Team score advanced through 0–1, 1–1, 2–1, 2–2, 3–2, 4–2, 5–2, 6–2 and final 7–2. The Match ended when Team A reached seven points; the log then showed Result → Inactive locally.
- **Additional owner confirmation:** real shooting and physical side switching were exercised and considered acceptable for this 1v1 test.
- **Acceptance boundary:** this is manual acceptance of the elimination-based 1v1 Match/Round loop. It does not verify four-player/2v2 play, Radmin/separate-machine networking, full room capacity, packet-loss behavior, reconnect edge/race cases, Bomb Objective rules or the Team A/B to Attacker/Defender mapping.
- **Feature tracking:** CORE-01 and ROUND-01 are marked Verified at this 1v1 acceptance scope. Networking capacity and Bomb-mode features remain separate and unverified.
 
### MATCH-RULE-01 — Bomb timeout and Team-to-side mapping need owner confirmation

- **Current integrated behavior:** the elimination-based slice resolves a Combat timeout with both teams alive as a draw.
- **Existing product decision:** Issue #22 records that a live Bomb-mode timeout awards Defenders.
- **Unresolved dependency:** Team A/B identity and physical spawn-side rotation do not establish which team is Attack or Defend. Do not infer that mapping or silently replace the current draw rule.
- **Next check:** owner confirms the Attack/Defend mapping and timeout policy before Bomb Objective integration.


### MATCH-ROUND-02 — Two-process Match/Round CI acceptance

- **Recorded:** 2026-12-22
- **Branch / tested head:** `test/16-match-round-two-peer-e2e` / `62c633f77446e4ab43585b99f7935c6abf564d16`
- **CI evidence:** [Push run #50880158646](https://github.com/TN13007/OnlineGame/actions/runs/50880158646) — Passed on the exact head SHA.
- **Automated scenario:** two independent Godot 4.7.2 .NET processes connect over loopback ENet. The test verifies host Team A / client Team B assignment; replicated Prepare, Combat and Result phases; barrier collision/visibility; server-side scripted elimination through PlayerHealth; score updates; Player reset/respawn; physical side rotation after rounds 3 and 6; disconnect/reconnect during first Result; preservation of the same server-side Player node, Team and Slot with updated PeerId; first-to-7 Match completion; Player cleanup and client host-loss detection.
- **Important limitation:** elimination is injected by the host test harness through the production Player-health/membership/round-resolution path. It does not exercise weapon input, aiming, hit detection from a real shot, movement feel, rendered camera readability, sound or human game feel. Both processes run on one CI machine; this is not Radmin/two-machine or packet-loss acceptance.
- **Test-harness failures and corrections:**
  - Run #50878946047 timed out because the client wrote a readiness marker under a different filename than the runner expected. Fixed by writing the shared readiness file in commit `5c5c791f0a399034e51983ffa230331a4977b1dd`.
  - Run #50879240679 failed an overly strict exact spawn-marker coordinate assertion; the Player was on the correct side but its position had moved about 2.7 units. Changed to wait for replication and assert the expected physical side region (within a bounded distance and closer than the opposite side) in commit `1f1c24e8132dea5a43074122f89cb817e4bb6823`.
  - Run #50879581073 observed all seven wins and the final score `0-7`, but the host test waited for a transient Result phase after reaching the winning score. The real flow immediately ended the Match and reset the phase to Inactive. The test now waits for the committed Match-end state and cleanup instead.
  - The same run logged Godot `Camera2D.MakeCurrent` error `Condition "!enabled || !is_inside_tree()" is true` during replicated Player despawn. `PlayerController.SetSpectatorCameraActive` now disables/returns when its node or Camera2D is already outside the SceneTree; the E2E runner explicitly fails if that error reappears. Final run #50880158646 passed without that Camera2D error.
- **Remaining CI warnings:** the known `assets/audio/pistol_shot.wav` import size/seek warning (5146 bytes versus expected 7541), MultiplayerAPI detach `NullReferenceException` cleanup warning, deliberately injected cleanup callback failure in the existing lifecycle test, and Node.js `punycode` deprecation. They do not fail the run; the network detach warning still needs separate investigation rather than being called fixed.
- **Still outstanding for owner acceptance:** real two-instance combat/elimination through player input; rendered camera, visual/UI readability, controls, timing, sound and game feel; Radmin/two-machine play; four independent Players; full 12 Player + 6 Spectator capacity and overflow; reconnect 5s/29s/30s boundaries and pending-claim races. Keep MATCH-ROUND-01 and the related Feature Catalog items Implemented, not Verified, until human acceptance is recorded.


### VISUAL-SMOKE-01 — Rendered UI smoke screenshots in CI

- **Recorded:** 2026-12-22
- **Branch / PR:** `test/16-match-round-two-peer-e2e` / PR #36; based on `14c3aea253da95fe9f55b602ca34ca3174cc5c21` before this addition.
- **Purpose:** provide rendered evidence from GitHub Actions so routine code changes can be reviewed without manually opening the project for every basic startup/UI regression.
- **Scenario:** run the real main scene in an Xvfb virtual display with Mesa software OpenGL; capture the disconnected entry screen; emit the existing Host button signal; assert the hosted Lobby becomes visible; capture the Lobby; disconnect and assert the network connection returns to Disconnected.
- **Artifacts:** `01-main-disconnected.png` and `02-host-room-lobby.png`, uploaded by the CI workflow with 14-day retention.
- **Boundary:** these are inspection snapshots, not golden-image diffs. They do not validate game feel, controls, real combat, animation/audio quality, visual acceptance across target GPUs/resolutions or physical-machine multiplayer. Do not mark visual/manual acceptance complete from these artifacts alone.
- **Initial CI failure:** push run #50882890016 reached C# build and failed because `Environment` was ambiguous between `Godot.Environment` and `System.Environment` in the new harness. The environment lookup is now explicitly qualified as `System.Environment`; the initial run did not reach screenshot capture and uploaded no artifact.
- **Verification on exact harness commit:** `9ad58f1652aca58173cf70d8fc64274f04cedcca` — push CI [#50883085919](https://github.com/TN13007/OnlineGame/actions/runs/50883085919) and PR CI [#50883095648](https://github.com/TN13007/OnlineGame/actions/runs/50883095648) both **Passed**. Both runs captured `01-main-disconnected.png` and `02-host-room-lobby.png` at 1280×720, logged `VISUAL_SMOKE_PASS`, and uploaded the artifact successfully. Push artifact [#17472408384](https://github.com/TN13007/OnlineGame/actions/runs/50883085919) expires 2027-01-04. The ZIP was downloaded and both PNG files were verified as valid 1280×720 images. Initial compile failure on intermediate commit `6ce6c99` (run #50882890016) was corrected by qualifying `System.Environment`; the corrected commit is the one tested above.



### MATCH-IDENTITY-01 — Match-scoped identity and PeerId rebind

- **Recorded:** 2026-12-22
- **Tracking:** [Issue #42](https://github.com/TN13007/OnlineGame/issues/42); branch `refactor/42-matchplayerid-roster`.
- **Approved contract:** [PR #41](https://github.com/TN13007/OnlineGame/pull/41), owner-approved 2026-12-22.
- **Implementation:** MatchController owns a frozen MatchRoster with one positive match-local MatchPlayerId per Player. Team/Slot are immutable copies. Current PeerId is stored in two one-to-one indexes and changes only after RoomLobby reports a successful ResumeToken/reservation claim.
- **Transaction boundary:** candidate roster is created before spawn but remains uncommitted. Main resets Match score/side rotation before spawn, rolls back all created Player nodes on failure, and commits the roster only after every Player has spawned.
- **Compatibility:** RoomMembership and RoomSnapshot remain unchanged; ResumeToken is not read by MatchController or exposed to snapshots. Room-owned IsEliminated and all current Round rules remain unchanged in Issue #42.
- **Verification:** push CI [#51084032816](https://github.com/TN13007/OnlineGame/actions/runs/51084032816) **Passed** on initial implementation commit `e9bda33586b06943dd6d0ffc9f94d240c34f3204`, including the separate-process Host/Client reconnect scenario. Follow-up invalid/expired-claim regression coverage is being checked on the latest branch head. CI does not prove physical-machine/manual reconnect acceptance.


## Historical records

- [December 2026 session entries and preserved evidence](history/2026-12.md)


### MATCH-AVATAR-LIFECYCLE-01 — MatchPlayer-owned Avatar lifetime

- **Recorded:** 2026-12-22
- **Tracking:** Issue #43 / Issue #44 / PR #46.
- **Owner decision:** one valid MatchPlayer owns one stable Avatar instance for the duration of its Match participation. Room owns the 30-second reconnect reservation; Match owns identity/Forfeit; Round owns elimination/reset/outcome; MatchAvatarManager owns Avatar creation, indexes, reset and release.
- **Lifecycle contract:** disconnect revokes control and clears motion but keeps the Avatar stationary and vulnerable; elimination hides/disables the same node but never self-frees; Prepare restores that exact instance; reconnect rebinds PeerId only; expiry marks Forfeit and immediately frees that Avatar; Match end/session reset releases all remaining Avatars.
- **Implementation direction:** Main is composition-only for Avatar operations. PlayerController owns actor behavior, not node lifetime. RoundController no longer invokes a Player reset adapter. MatchAvatarManager uses MatchPlayerId as the Host owner key and PeerId as a derived per-process routing index; clients do not receive MatchPlayerId.
- **Regression coverage added:** existing offline elimination/reset/reconnect journey plus the previous connected-death → Result disconnect → offline Prepare reset → reconnect-during-Prepare P1 journey as a separate warm-up scenario.
- **Implementation head verified:** `908e1e2413e0113050cca36ae9dd10832e811eb8` (PR #46 remains unmerged).
- **CI:** Push run [#564](https://github.com/TN13007/OnlineGame/actions/runs/51108116977) and PR run [#565](https://github.com/TN13007/OnlineGame/actions/runs/51108134079) both **Passed** on that exact SHA. Both completed repository validation, validator tests, Godot import, C# Release build, solution generation, main-scene smoke, Host shutdown/port-reuse test, separate-process Host/Client E2E, rendered UI smoke and artifact upload.
- **E2E evidence:** `E2E_HOST_AVATAR_LIFECYCLE_PASS offline_and_connected_death_same_instance=true`; both Host and Client integration processes reported PASS; the Match completed at 2–7 after the two lifecycle warm-up rounds.
- **Warnings retained:** ENet MultiplayerAPI detach `NullReferenceException`, one ObjectDB instance leak, and the existing `pistol_shot.wav` import size/seek warning remain visible in successful CI. The RoomLobby cleanup callback failure is deliberately injected by the lifecycle test.
- **Still outstanding:** Radmin/two-machine networking, real 30-second wall-clock reservation expiry playtest and owner manual acceptance. The expiry handler's Forfeit/release/idempotency is covered by deterministic lifecycle test; the two-process E2E does not wait 30 real seconds.


## BOMB-01 — map-authored Bomb object, automatic pickup and manual drop (2026-12-23)

- Owner-approved gameplay revision: remove random Attacker carrier selection. Every Bomb Mode map authors one `Marker2D` named `BombSpawnPoint`; each Combat Round spawns the unclaimed Bomb there in Dropped state.
- The Host Bomb world object's PickupArea detects overlaps and emits a pickup candidate. The Bomb domain accepts only a living, connected, non-forfeited Attacker. Defender, Spectator and unavailable identities are rejected.
- Owner direction update (2026-12-24): replace the two-special-slot model with one ordered Player Inventory. The initial loadout is Pistol, Light Rifle and Sniper; the carried Bomb is an additional Inventory entry. Keys 1–4 select an entry; the mouse wheel cycles. G drops only when Bomb is selected; E planting remains independent of selection.
- The previous carrier is blocked from immediate re-pick until leaving the pickup Area2D. Carrier death/disconnect continues to drop at last Host-authoritative position.
- Revised owner rule (2026-12-23): the current Attacker carrier plants by holding E while stationary in a valid Bomb Site, regardless of whether Primary or Bomb slot is selected. Changing slots does not cancel progress; movement, leaving the site, releasing E, death or disconnect does. G drop remains restricted to selecting the Bomb Inventory entry. Existing defuse/fuse and asymmetric post-plant outcome ordering is unchanged.
- Ownership: BombObjectiveRuntime owns canonical gameplay state and emits typed domain events; BombWorldObject owns Area2D overlap detection and visual/shader feedback; BombModeController handles validation and event coordination; BombNetwork validates sender/epoch/Round for Interact/drop and replicates Bomb snapshots; PlayerInventoryNetwork validates selection; PlayerInventory owns item membership/selection while BombObjectiveRuntime owns carrier identity. Client Bomb scenes are presentation-only.
- Defuse completion (2026-12-24): Host DefuseArea now monitors only after plant and stops after Defused/Detonated. A living, connected Defender must remain inside its authored radius and hold E for 5 seconds; the active defuser is retained while eligible. Releasing E, leaving range, death or disconnect cancels and resets progress; another Defender may take over from zero. The bomb status label shows the E prompt and active defuse/fuse progress.
- Regression coverage added for Attacker rejection, one active defuser with clean handoff, release/disconnect cancellation, real Host DefuseArea overlap/radius/authority and Defender Round victory on completed defuse.
- Implementation branch: `feat/21-bomb-world-object-pickup-drop`; CI and owner two-instance gameplay acceptance must be checked on the new head. Do not mark BOMB-01 Verified from CI alone.


### BOMB-REFACTOR-01 — Body adapters, test ownership and lifecycle documentation

- **Recorded:** 2026-12-24
- **Branch / candidate:** `feat/21-bomb-world-object-pickup-drop`; PR #54.
- **Refactor:** `BombWorldObject` now reports generic `Node2D` overlap candidates and defuse-area membership; it no longer depends on `PlayerController`. `BombSiteArea` reports physics-body overlap only. `BombModeController` is the adapter that resolves a body to the registered Match Player and validates current Match/Round and eligibility before asking the Bomb domain to accept pickup.
- **Ownership clarified:** Bomb Objective domain/application own objective state and ordered Bomb rules; Bomb World adapters own Area2D facts/presentation; Bomb Mode is the Match/Round/Avatar integration boundary; Bomb Network validates sender/epoch/Round and transports intents/snapshots; Main remains composition root. No new generic manager, service locator or interface layer was introduced.
- **Test organization:** Bomb domain, scene and Round assertions moved to `tests/bomb/BombGameplayAssertions.cs`; the existing lifecycle scene remains the single Godot C# script entry point and invokes the helper. The first partial-class layout failed Godot script association; it was corrected to a distinct static helper before final verification.
- **Dead/stale code removed:** deleted `BombObjectivePresentation.cs` and its UID after verifying no scene/runtime reference remained. Rewrote Map Authoring and Bomb lifecycle docs to remove stale exported-radius/API claims and describe the actual scene resources and ownership. Updated Project Vision's Bomb rules/defaults while keeping Feature Catalog untouched to avoid colliding with the active Vision PR #56.
- **Vision boundary:** PR #56 remains separate. Its Visibility Polygon raycasts physics bodies only; Bomb Site/Pickup/Defuse Areas have collision layer 0 and do not become visibility occluders. Bomb gameplay contains no dependency on the polygon algorithm.
- **Verification:** candidate `4abfddd88671cf6505754c20c9ea931440e159e4`; PR CI [#811](https://github.com/TN13007/OnlineGame/actions/runs/51540900237) and push CI [#810](https://github.com/TN13007/OnlineGame/actions/runs/51540894159) both **Passed** on that exact SHA. Checks include repository validation, validator tests, Godot import, C# Release build, solution generation, main scene smoke, Host shutdown/port reuse, separate-process Host/Client integration, rendered UI smoke and artifact upload.
- **Limitations:** the separate-process test covers Match/session lifecycle, not a dedicated Bomb input/Defuse E2E. Owner reports Bomb gameplay broadly successful on 2026-12-24; detailed two-peer case-by-case Bomb acceptance was not captured here. Audio files still have no playback wiring. PR #54 remains Draft/open and unmerged.
