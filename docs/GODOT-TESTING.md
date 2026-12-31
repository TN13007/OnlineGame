# Godot Testing and Playtest Guide

Choose checks based on the changed boundary. Exact baseline commands and CI order are maintained in docs/VALIDATION.md.

## Fast local test selection

The common entry point is `python tools/run_tests.py <mode>`; see [VALIDATION.md](VALIDATION.md) for the mode matrix and exact commands.

- `quick`: repository validators and their Python regression tests only.
- `logic`: quick checks, import/build/main-scene smoke, Vision contract/integration scenes and the existing lifecycle scene. The lifecycle scene also contains deterministic domain assertions, so this is not a pure engine-free unit-test run.
- `network`: all `logic` checks plus lifecycle, two-process Host/Client Match E2E and six-process spectating E2E.
- `full`: the complete CI suite, including Host visibility profiling and rendered smoke screenshots.

Use the narrowest mode that covers the changed boundary. The network tier includes logic coverage so tiers are cumulative. GitHub Actions selects a PR tier from changed paths: docs/validator-only → `quick`; known Vision → `logic`; known networking/session/room/match/bomb → `network`; unknown or broad changes → `full`. Mixed changes choose the strongest tier. Default-branch pushes and manual runs always execute `full`. Run `full` before handoff when changes cross unclassified boundaries or when the selected tier is insufficient. The runner calls the existing scenes and scripts; it does not replace real multi-process tests with mocks or change their acceptance scope. On Linux, the full mode needs `xvfb-run` and Mesa software OpenGL. Windows/macOS launch the rendered Godot smoke scenes directly.


## Current automated test harness

- `scenes/tests/network_session_lifecycle_test.tscn` runs `tests/NetworkSessionLifecycleTest.cs` as a Godot scene. CI executes it with `godot --headless`; it exercises real Godot nodes, scenes, signals and local session lifecycle.
- `scenes/tests/network_peer_integration_test.tscn` runs `tests/NetworkPeerIntegrationTest.cs` in two independent Godot processes. The Python standard-library runner `tools/run_multiplayer_e2e.py` starts the host and client, coordinates readiness, enforces timeouts, captures logs and cleans up both processes.
- `scenes/tests/visual_smoke_test.tscn` runs `tests/VisualSmokeTest.cs` in a virtual X11 display with Mesa software OpenGL. It captures the actual main scene before hosting and after the Host button opens the Lobby; GitHub Actions uploads both PNGs as a 14-day artifact.
- The lifecycle scene also runs `BombHostWorkflowAssertions` against the real `main.tscn` Host and real Character/Area2D nodes. It covers Host pickup/drop/re-pick, the shared Inventory Bomb projection and selection fallback, Plant/Defuse, active-Defuser retention and MatchPlayerId fallback after disconnect/missing Character, dead/forfeited/missing actor handling, successful-action and snapshot notifications, RoundResult commit and teardown. Synthetic PeerIds are used only inside this process; this is not Bomb RPC or multi-process coverage.
- The C# test scenes also check deterministic `RoomMembership`, `RoundOutcome`, `MatchScore`, `SideRotation` and `MatchResult` rules directly. `MatchForfeitPhaseAssertions` includes a Passive test Mode implementing `IRoundMode`; it verifies Match activation, Round start context, per-step delta/Team-continuation context, rejection of stale/duplicate results and acceptance of one sequential result. Bomb gameplay assertions cover BombEntity state transitions, pickup/drop, plant/defuse/fuse clocks, cancellation, unavailable participants, actor-attributed transition events and the BombRoundOutcomeEvaluator policy. The Host workflow verifies the BombMode-to-RoundResult handoff through the same shared interface. The lifecycle harness also checks Character Domain/Runtime and MatchEconomy rules (independent $800 wallets, every approved payout tier, Draw/loss-streak behavior, Forfeit eligibility, personal reward mapping and duplicate/late events, Bomb action actor attribution, and `BombInteractionInputBuffer` refresh/release/timeout/reset); these are pure assertions executed by the existing Godot scene, not a separate .NET test project. Python tests under `tests/validators/` continue to cover repository validation tools only; they are not gameplay tests.

- `scenes/tests/spectating_e2e_test.tscn` runs `tests/SpectatingE2ETest.cs` with one Host and five independent Clients. Run it with `python tools/run_multiplayer_e2e.py --scenario spectating`. It checks eliminated-Player identity/Team/Slot retention, deterministic teammate target selection, target-death reassignment, the no-target state on disconnect, reconnect to the same Character with a new PeerId, per-Client registry visibility and movement-input gating for living versus eliminated Players.

The six-process scenario runs on loopback ENet in one machine. It verifies movement input gating, not firing RPC authorization, shot requests or server-side damage resolution. It does not replace manual camera/UI and physical two-machine/Radmin acceptance.

Keep extending these focused harnesses before introducing another test framework. A separate .NET test project is justified only if a meaningful engine-independent code boundary appears and the maintenance cost is lower than testing through the existing Godot project.

## Host visibility pipeline performance profile

Run `godot --headless --path . res://scenes/tests/host_visibility_pipeline_profile_test.tscn` to measure the complete Host visibility coordinator pass at 1v1 and 12 Players + 6 Spectators. The harness starts the real Main scene and a local ENet Host, creates real Room snapshots and Player Characters through RoomMembership/MatchCharacterManager, and invokes the same private production stages used by `HostPlayerVisibilityCoordinator.UpdateVisibility`.

Each scenario warms up for 10 refreshes and measures 100. The report separates Character filtering/snapshot, RoomParticipant snapshot, synthetic connected-recipient set construction, occluder corner projection, DirectSpaceState acquisition, remote-recipient visibility and Host-local visibility. A separate 30-refresh diagnostic replay measures observer resolution, polygon calculation, Character visibility/intersection and visibility setters; those diagnostic timings are not additive to the full refresh.

The maximum case has the real Host plus 17 synthetic remote PeerIds (11 remote Players and 6 Spectators). Those IDs exercise the recipient filter and `MultiplayerSynchronizer` visibility state but are not connected ENet clients. Therefore this profile measures coordinator CPU and managed allocations, not network serialization, bytes/packets, actual network throughput or full Host frame/physics time. The benchmark does not alter production visibility policy or instrument production source. CI uploads the JSON artifact for each commit.

Host visibility now evaluates each opposing Character against a target-specific sector of the original sampled polygon. The clear-center-ray shortcut is used only when the target direction exactly matches an original base sample; otherwise the sector preserves the original polygon's neighboring boundary samples and clips them before applying `IntersectsWorldCircle`. Owner and teammate visibility bypass FOV as before. The full coordinator profile exercises this production path. The older `GetOrCalculateFrame` helper remains only for the reference diagnostic replay; production no longer creates a per-observer polygon cache.

The diagnostic replay retains the original full-polygon path as a reference baseline. It measures observer resolution, full polygon calculation, circle intersection and visibility setters; these legacy diagnostic timings are not the optimized production path. The full coordinator profile above measures the production target-sector query (a safe center-ray shortcut only on an original base sample, otherwise a clipped sector polygon) inside the remote-recipient and Host-local visibility stages. The older frame-cache A/B experiment remains a reference-path diagnostic only; it must not be used to estimate target-sector performance.

## Real ENet Host capacity performance profile

Run `python tools/run_host_capacity_profile.py --scenario all --output /tmp/host-capacity-profile.json` after Godot import and the C# Release build. The dedicated GitHub Actions workflow **Host capacity profile** has a `workflow_dispatch` checkbox `run_profile` that defaults to false. Before the workflow is merged into the default branch, the PR branch can be profiled only by an explicit commit message containing `[run-host-capacity-profile]`; ordinary commits and PR updates skip the heavy job. After the workflow is integrated into the default branch, use Actions → Host capacity profile → Run workflow, select the profile branch and set `run_profile=true`.

The runner starts a real Host Godot process and one separate Godot process for every remote participant. It runs two independent loopback ENet sessions:
- 1v1: Host Player + one remote Player.
- Maximum room: Host Player + 11 remote Players + 6 remote Spectators (18 participants and 17 actual connected remote ENet peers).

The Host applies the room's 6 Player slots/team and 6 Spectator capacity through the existing Lobby UI, admits every client through the normal Join/role flow, locks the lineup and starts a production Match. During warm-up and sampling, each Player process targets zero-direction rotation input at 20 Hz through the existing `CharacterMovementNetwork.SubmitInput` path. The report records the actual Host and per-Client input rates too; under runner saturation, a process may deliver fewer than 20 inputs/second. This exercises the real RPC validation, Host Player simulation, MultiplayerSynchronizer replication, Spectator targets and Host visibility coordinator without walking Players out of the authored arena. Client processes are capped at 60 rendered FPS; the Host is not frame-capped.

Each workload warms for 10 seconds and measures for 30 seconds. Host samples include per-frame wall-clock spans around normal Node `_Process` and `_PhysicsProcess` callbacks, the physics-frame counter/tick rate, Godot's built-in process/physics monitor peak values, Host process CPU time from `.NET Process.TotalProcessorTime`, managed allocations/Gen0 and ENet bytes/UDP packets sent and received. The timing markers are Nodes attached to the production Main scene: one runs at the lowest process/physics priority and starts a stopwatch; the other runs at the highest priority and closes it. This captures the elapsed span of user Node callbacks in the scene once per frame/tick. It does **not** include PhysicsServer stepping, internal Node callbacks, callbacks assigned to other process thread groups, or rendering; the metric is explicitly a script callback window, not a total physics-step duration. ENet counters are drained after warm-up and read at the end through `ENetConnection.PopStatistic`, which returns and resets the Host-wide counters. The runner attempts to pin the Host to one available logical CPU and distribute Client processes over the remaining CPUs; actual affinity is recorded in the JSON artifact.

The report records exact commit, OS/runner characteristics, CPU affinity, actual peer/Player/Spectator counts, warm-up/sample durations, callback sample counts/coverage, total physics frames and actual tick rate. ENet totals are aggregated across all peers; they are not per-peer traffic or complete Ethernet/IP wire bytes. Important: Godot 4.7's built-in `TIME_PROCESS` and `TIME_PHYSICS_PROCESS` monitors are **not per-frame samples**. In `main/main.cpp`, Godot tracks the maximum process/physics step over roughly a one-second reporting interval, publishes that maximum and resets the accumulator. Therefore this harness polls those monitors at low frequency and reports only the largest observed monitor peak; it does not calculate per-frame percentiles from them. See [Godot 4.7 Main::iteration](https://github.com/godotengine/godot/blob/4.7-stable/main/main.cpp#L4910-L5137). Managed allocations include the small measurement harness and exclude native Godot allocations.

This is a genuine multi-process ENet load test, but all processes run on one CI machine over loopback. It does not establish Radmin/two-machine performance, NAT behavior, physical-network latency, packet loss or the full public Internet experience. Manual physical-network acceptance remains separate.

## Separate-process multiplayer integration

The loopback scenario uses two actual Godot processes and verifies that:

1. A Host starts an ENet room and a separate Client joins as a Player; both peers receive the correct Team assignment.
2. The Host starts a Match and MatchCharacterManager creates exactly one authoritative Character for each frozen MatchPlayerId. Both processes observe replicated Prepare.
3. The existing offline-reservation path runs: the Client disconnects during Combat, the Host eliminates that reserved Player while offline, and the same hidden Character remains allocated. Prepare restores health, spawn, visibility and collision on that same instance while the owner remains offline; the Client then reconnects and rebinds the same MatchPlayerId / Character to its new PeerId.
4. The previous P1 path runs separately: the connected Client Player is eliminated, both peers observe the hidden/non-collidable actor, the Client disconnects during Result, Prepare restores the same Character while the Client is offline, then the Client reconnects during that same Prepare and regains control before Combat.
5. The test verifies both peers' starting wallet and rejects a Client-originated attempt to call the owner-only wallet RPC.
6. The Host uses a real CombatNetwork/HitscanWeapon Pistol shot for the connected-Player lethal elimination. The offline-reservation lifecycle case keeps deterministic DamageInfo attribution so that reconnect coverage is independent of hitbox/visibility behavior. MatchEconomy receives the Host-resolved MatchPlayerId and WeaponDefinition.ItemId on the real shot path; the test verifies Team payout, Pistol kill reward and wallet preservation after each reconnect.
7. The test continues the normal first-to-7 Match, verifies score changes, side rotation, phase/barrier replication, Match-end cleanup and host-loss detection. It also asserts no duplicate Character or stale PeerId index remains after teardown.

This is a real two-process ENet test on one CI machine, not a simulation inside one MultiplayerAPI. It exercises the Host-authoritative hitscan damage/reward path, but does not drive PlayerInputAdapter or a Client-originated combat shot RPC. It remains a 1v1 scenario and does not prove 2v2, four independent human Players, physical machines, NAT/Radmin VPN, packet loss, full capacity, rendered camera output, visual/UI readability, controls, audio or human game feel. Those remain targeted human acceptance cases.

The in-process `BombHostWorkflowAssertions` scenario exercises Host pickup/drop/plant/defuse through production Character and Area2D nodes, but uses synthetic PeerIds. It does not send `BombNetwork` pickup/drop/interact RPCs from a separate Client, validate remote Bomb snapshot replication or prove peer authentication on those requests. A separate-process Bomb Client/Host journey and physical two-machine/Radmin acceptance remain open.

## Rendered UI smoke screenshots

The visual smoke scene mounts the real `scenes/main.tscn`, waits for rendered frames, captures the disconnected entry screen, emits the same Host button signal used by the UI, waits for the actual hosted Lobby, captures it, then disconnects and asserts the connection returns to Disconnected. The test writes PNGs to `ONLINEGAME_SCREENSHOT_DIR`; the CI workflow runs it under Xvfb with Mesa software OpenGL and uploads the screenshots.

These are rendered snapshots for inspection, not golden-image comparisons. They catch startup/render-surface failures and exercise one real UI-to-host-to-Lobby-to-disconnect path. They do not prove visual quality, responsive layout across resolutions, input feel, actual combat, animations/audio, platform GPU behavior or multiplayer across physical machines. The screenshots must not be used to mark manual acceptance complete.

## Unit tests

Test deterministic rules in isolation where that can be done through their existing public API. Prefer meaningful input/output assertions; do not create placeholder tests that assert nothing.

## Integration tests

Use real Godot nodes/resources when correctness depends on scene composition, signals, resource loading, node paths, lifecycle or persistence integration. Keep a test close to the actual boundary it claims to verify; a test of a membership query does not prove the Main camera orchestration works.

## Manual playtest

Manual acceptance is required when a change affects input/focus, movement/collision/physics/camera, animation/timing/visual readability, UI/dialogue, audio, scene transitions, pause/resume or multiplayer behavior.

Record the exact build/commit, platform, preconditions, steps, expected result, observed result and evidence. State what was not tested. A headless startup test is not manual acceptance.

## Playtest feedback capture and triage

For a playtest that is intended to guide development, record:
- Build/commit, platform, session date and relevant player/setup context.
- The player journey or situation being tested and the question the test should answer.
- Direct observations: what the player did, what happened, where they hesitated or failed, and any exact feedback worth preserving.
- Interpretation separately from observation. Do not present a guess about the cause as an observed fact.
- Evidence where practical: short recording, screenshot, log, reproduction steps or measured result.

Then classify each finding:
- **Bug:** actual behavior contradicts an existing requirement or acceptance criterion. Record version/commit, platform, reproduction steps, expected/actual behavior, evidence and affected journey; create or update a Bug Issue.
- **Usability/readability problem:** the player cannot reliably understand or operate an intended behavior. Record the observed confusion and context; link it to the affected feature.
- **Game-feel/balance feedback:** the behavior works but its timing, responsiveness, difficulty or impact is not satisfactory. Keep the feedback distinct from a correctness bug; create a Feature/Task only after the owner accepts a change.
- **New idea:** a possible capability outside the current agreed behavior. Put it in the Vision/backlog for triage; do not silently expand the active Issue.

Prioritize findings by player impact and urgency, not by how emphatically they were reported. If the cause or reproduction is uncertain, create a time-boxed Spike or gather more evidence instead of assigning a speculative fix. After a change, replay the affected journey and record whether the original observation improved, stayed the same or regressed. Update the Feature Catalog only when its lifecycle criteria are met.

## Regression selection

Re-test the changed journey and nearby systems that share its input, scene, resource, state or lifecycle boundaries. Avoid unrelated content unless a broad integration boundary changed.

## Export validation

For release candidates, install matching export templates, export the configured target platform and launch the exported build. Editor startup and headless smoke tests do not prove exported builds work.


## Economy manual acceptance — 2v2

The automated economy integration currently uses one Host and one Client. Before marking the feature manually accepted, run one Match with four independent Players (two per Team) and record the exact build SHA, machines/network and logs.

- [ ] All four Players receive exactly $800 at Match start; each sees only their own balance.
- [ ] A Host-confirmed Pistol kill credits the actual shooter by $300, not the victim or another Player.
- [ ] A Client-originated shot request is resolved by Host against authoritative positions and credits the authenticated sender, not a Client-supplied identity.
- [ ] Successful Plant and Defuse each credit the responsible MatchPlayer by $300.
- [ ] Round settlement pays every eligible participating Player on both Teams once; repeat callbacks or reconnects do not duplicate it.
- [ ] Win, first/second/third-plus consecutive loss and Draw payout/loss-streak behavior match the approved table.
- [ ] A temporary disconnect preserves the same MatchPlayer wallet after a valid reconnect; a Forfeit receives no later Team payout and cannot rejoin.
- [ ] Match end clears the runtime; a new Match starts all four wallets at $800.

The 2v2 manual gate is separate from the two-process CI result. Do not mark it passed based on pure 2v2 rules assertions or 1v1 ENet coverage.
