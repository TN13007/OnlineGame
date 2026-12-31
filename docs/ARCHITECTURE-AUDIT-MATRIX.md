# Architecture Audit Matrix

**Original audit baseline:** `main` at `3a371db7c20b1b6ff0b4c103cb728dd3d1c05acc` (2026-12-30).
**Current integrated baseline:** `main` at `3e6c617dd4fb64a68f3bd4d82c5303bc37ee177a` (PRs #109 and #110 merged).
**Baseline update:** the original subsystem audit was performed against pre-fix integrated code. PR #106 corrected the six-process spectating teardown and added ordered peer shutdown; PR #109 subsequently resolved AA-01, AA-02 and AA-09 with regression assertions. PR #110 now integrates the RoomLobbyView and RoomLobbyNetwork adapters plus explicit Player, Match and Spectator integration controllers. Room-driven Match start/end/active, disconnect/reconnect/Forfeit and spectator targeting now live in explicit integration controllers. Main remains the composition root and still owns separate session/UI and Match/Round/Economy coordination.
**Scope:** cross-system architecture, contracts, state ownership, lifecycle, correctness, reliability, security, performance, maintainability and verification.
**Status:** evidence-based audit. This document does not authorize a refactor or change gameplay rules.
**Detailed references:** [Architecture Map](ARCHITECTURE-MAP.md), [Dependency Matrix](DEPENDENCY-MATRIX.md), [Network Architecture](NETWORK-ARCHITECTURE.md), [Subsystem Review](SUBSYSTEM-ARCHITECTURE-REVIEW.md), [System Lifecycle](SYSTEM-LIFECYCLE.md), [Quality Gates](QUALITY-GATES.md).

## 1. Assessment rules

Use these labels consistently:

- **Confirmed:** directly supported by integrated source, test or recorded acceptance.
- **Conditional risk:** a failure is plausible under a stated condition, but is not demonstrated.
- **Maintainability concern:** a structural cost is visible, but current behavior is not shown to be incorrect.
- **Coverage gap:** the available tests/evidence do not establish the behavior.
- **Open decision:** the owner must choose behavior or a trade-off.
- **Not assessed:** insufficient evidence; do not infer a result.

Priority is about action order, not severity:

- **P0:** demonstrated correctness/security blocker.
- **P1:** correctness, lifecycle or contract risk that should be resolved before dependent expansion.
- **P2:** maintainability or coverage improvement with a bounded follow-up.
- **P3:** future capability or evidence not required by current scope.

Do not turn a maintainability concern or coverage gap into a bug without reproduction or stronger source evidence. Do not score every lens equally: a Critical invariant failure cannot be averaged away by good performance or code organization.

## 2. Cross-system audit

| Boundary / subsystem | Ownership and decomposition | Communication / dependency | Lifecycle and correctness | Security / performance | Verification | Assessment |
|---|---|---|---|---|---|---|
| Main composition | Composes Network, Room, Match, Round, Character, Bomb and Vision systems; retains Player routing, HUD/menu and unrelated session workflows | Room→Match start/end, Player reconnect/Forfeit and Spectator targeting now live in the three integrated Room integration controllers | Delegates Character lifetime to MatchCharacterManager; controller event subscriptions are attached/disposed with Main | No demonstrated runtime defect from size alone | PR #110 exact-head CI passed lifecycle, Match/Round integration and six-process Spectating E2E; physical-network acceptance remains separate | **P2 partially addressed** — retain Main as composition root; avoid splitting unrelated handlers without a distinct owner |
| RoomLobby | RoomMembership, RoomConfiguration and RoomLifecycle own Room state; RoomLobbyView owns UI rendering/input and RoomLobbyNetwork owns outgoing RPC dispatch, peer identity queries and serialization | Existing inbound RPC wrappers and Host-validated workflows remain on RoomLobby; Integration controllers bridge to external owners | Owns membership, reservation, pending old-peer handoff and Room snapshot composition | No specific security bypass established in this audit | Existing Room lifecycle/E2E tests remain the regression gates; physical-network acceptance is still separate | **P2 partially addressed** — preserve public facade/RPC paths; extract no more unless a distinct workflow boundary is justified |
| Player | CharacterState, CharacterHealthService, CharacterDamageService and movement-only CharacterRuntime are separated from Godot adapters; CharacterController composes the actor | External systems can access ControlBinding, Inventory and Aim through CharacterController | Character Domain life and connection state are distinct; Character lifetime belongs to MatchCharacterManager | Host validates input before authoritative mutation | Unit/integration coverage exists; not every cross-system contract has isolated tests | **Good foundation; P2 contract refinement** — use narrow capabilities where an actual consumer needs them |
| Match | MatchRoster, MatchRuntime and MatchEconomyRuntime have distinct responsibilities under MatchController | Main coordinates accepted Round results and Match end | Match identity survives PeerId rebinding; result is committed before Economy settlement | Host-only mutation; private wallet projection | Economy deterministic tests and loopback E2E exist | **Good foundation; P1 failure-contract review** — current failure path aborts Match if settlement fails after score commit |
| Round | RoundController owns phase, participant elimination, Mode lifecycle and the single sequential RoundResult commit; concrete Mode implements IRoundMode | Round calls only lifecycle/tick methods and consumes RoundResultReady; it has no dependency on Bomb or another concrete Mode | IRoundMode carries shared Round context; Mode-specific API/Entities/Network stay in the feature boundary | Host-authoritative | Passive Mode contract test, Bomb Entity tests and Host workflow are included; separate-process Bomb RPC acceptance remains open | **Mode-agnostic Round boundary established** — keep concrete rules out of Round |
| MatchCharacterManager | Sole gameplay Character lifecycle owner; maintains MatchPlayerId and PeerId indexes | Relays multiple Player events to Main and resolves Player for feature adapters | Create/reset/rebind/release boundaries are explicit | PeerId is derived routing identity, not persistent Match identity | Lifecycle integration and multi-process spectating tests exist | **P2 coupling concern** — event relay is broad; do not split without a demonstrated consumer/lifecycle boundary |
| NetworkConnection | Owns ENet peer, MultiplayerAPI attachment, retry and connection lifecycle | Reports transport events; Room/Match decide membership and gameplay consequences | Session cleanup is owner-oriented and intended to be idempotent | Transport state is not gameplay authority | Session lifecycle and retry paths are tested; manual cancel during retry remains unverified | **Good foundation; coverage gap** |
| CombatNetwork | Owns shot RPC validation and per-PeerId anti-replay/rate-limit caches; Player/weapon own damage and firing rules | Resolves authenticated sender to the current Player and delegates shot processing | `RoomPlayerIntegrationController` clears peer-scoped caches on disconnect; `ResetSession` also clears all entries | Host validates sender, cadence and weapon cooldown | Existing lifecycle harness seeds and verifies both caches through Main→controller disconnect path; remote Client shot RPC E2E remains open | **Good lifecycle cleanup; P2 remote RPC coverage gap** |
| CharacterInventoryNetwork | Owns selection RPC and Match epoch; CharacterInventory owns membership and selection invariant | Client sends InstanceId + epoch; Host validates sender and current membership | `ResetSession` clears the epoch at transport-session boundary; epoch remains monotonic across Matches in one session | Host validates selection against current sender and inventory membership | Lower positive epoch after session reset has a deterministic lifecycle regression assertion | **Good session-scoped lifecycle contract** |
| Bomb objective/network | BombMode implements IRoundMode, owns Bomb outcome/timing and coordinates BombEntity; Entity owns carrier/phase/progress/timers; BombNetwork routes intent/snapshots directly to BombMode | BombMode validates trusted Host facts and projects Inventory membership; Inventory cannot grant objective ownership | Round lifecycle invokes the generic Mode contract; BombMode owns Entity start/end; Match epoch and Bomb Round index guard stale snapshots | Host validates sender in Network and objective-specific eligibility in BombMode; visibility is not a universal data-security boundary | Passive Mode contract test plus Entity lifecycle/timer and Host workflow are included; full two-process Bomb RPC E2E remains open | **Clear Mode boundary; P2 process-level coverage gap** |
| Item / Inventory | Definitions, instances, carried entries, stack quantities and selection are distinct | Inventory does not own Bomb objective or weapon firing state | Four shared slots are implemented; generic world transfer/drop/pickup lifecycle is still being delivered through feature work | No generic replication contract for all dynamic membership/quantity changes is established | Existing selection tests; transfer/loot tests depend on open feature scope | **P3 capability gap, not a current defect** — align with Issues #89–#93 and approved #85 rules |
| Economy | MatchEconomyRuntime owns balances, rewards, loss streaks and exactly-once settlement | Consumes trusted Match/Round identity and outcomes | Settlement calculates next balances before applying them; Main commits Match result first and aborts Match if settlement fails | Host-only; wallet projection is private to owning PeerId | Deterministic settlement and 1v1 loopback coverage exist | **Good local atomicity; P1 cross-owner failure policy** — current fail-closed abort avoids continuing with divergent active state; no rollback transaction is implemented |
| Vision | Map owns collision/profile configuration; local renderer and Host visibility coordinator have separate responsibilities | Host coordinator reads Room/Character facts; does not own their state | Recipient visibility is evaluated independently | Filters Player spawn/transform visibility only; other RPC/snapshot channels require separate review | Profiling and loopback capacity evidence exist; physical-network behavior is not established | **Good boundary; security/coverage limitation documented** |
| UI / presentation | UI is intended as projection and local intent surface | RoomLobbyView owns Room controls and intent events; Main still owns other session/match HUD elements | UI lifetime follows scene/composition owners | UI must not authorize or mutate gameplay state | Existing rendered UI smoke still uses the unchanged scene; manual UX acceptance remains separate | **P2 remaining presentation concern**, not a reason to create a generic UI framework |

## 3. Findings register

| ID | Priority | Classification | Finding | Evidence / condition | Next action |
|---|---|---|---|---|---|
| AA-01 | P1 | Resolved | CombatNetwork per-peer shot state had no disconnect cleanup caller | `RoomPlayerIntegrationController.HandlePeerDisconnected`, reached through Main's `NetworkConnection.PeerDisconnected` callback, calls `CombatNetwork.ForgetPlayer`; the lifecycle test seeds both caches and exercises the Main-to-controller disconnect path. | Resolved by disconnect cleanup and regression assertion. |
| AA-02 | P1 | Resolved | CharacterInventoryNetwork epoch survived ResetSession | The epoch is now scoped to one transport session and cleared by `ResetSession`; a deterministic regression confirms that a lower positive epoch is accepted after reset. | Resolved by session-scoped epoch reset; no RPC payload or authority change. |
| AA-03 | P2 | Documented fail-closed policy / open product guarantee | Match result commits before Economy settlement; a settlement failure aborts the Match rather than rolling back the committed result | Main explicitly aborts the Match to prevent continuing with score/wallet divergence; Economy settlement itself computes next balances before applying them. | Preserve current policy unless the owner requires a stronger payout guarantee. Record the terminal-state expectation and test injected settlement failure; no transaction/rollback framework by default. |
| AA-04 | P2 | Maintainability concern / Room-specific workflows extracted | Main combines composition, Player routing, HUD/menu and cross-system workflow routing | The integrated controllers own Room-driven Match start/end/active, Player reconnect/Forfeit and Spectator target workflows; Main still owns the other composition/session/UI paths. | Preserve Main as composition root. Consider further extraction only when a remaining workflow has its own lifecycle and independently testable contract. |
| AA-05 | P2 | Maintainability concern / bounded split integrated | RoomLobby combines Host request workflows, RPC endpoints and membership/reservation coordination | The integrated split moves rendering/interaction into RoomLobbyView and outgoing RPC/serialization into RoomLobbyNetwork; inbound RPC wrappers and validated workflows remain on the facade. | Keep the current bounded split. Do not add a generic RoomManager/EventBus or extract another layer without a distinct lifecycle/change reason. |
| AA-06 | P2 | Coverage gap | Some network feature RPCs lack full multi-process acceptance evidence | Networking docs distinguish existing loopback tests from Bomb RPC and physical-network/manual coverage. | Add targeted QA coverage only when the feature is ready; do not claim untested paths pass. |
| AA-07 | P2 | Documentation drift (resolved by this PR) | Several subsystem references retained the pre-PR #106/#107 baseline SHA after the integrated source changed | The original subsystem metadata used the pre-PR #106/#107 baseline; this documentation update synchronizes the remaining architecture references to the PR #110 integrated baseline `3e6c617dd4fb64a68f3bd4d82c5303bc37ee177a`. | Keep baseline metadata synchronized whenever source changes alter the documented subsystem contract. |
| AA-08 | P3 | Future capability gap | Generic dynamic Item world-transfer and replication contracts are incomplete | Approved firearm drop/loot and utility work is tracked in the existing #74 child Issues. | Do not build a generic item framework now; implement each approved lifecycle through the smallest shared contract justified by actual items. |
| AA-09 | P1 | Resolved | BombNetwork snapshot watermark was cleared on duplicate Match-active notifications | Room resync can emit duplicate `MatchActiveChanged`; `SetMatchActive` previously reset the received epoch/Round watermark even when the state was unchanged. | `SetMatchActive` is now idempotent; lifecycle regression checks duplicate activation and real deactivation. |

## 4. Quality-attribute summary

| Lens | Current result | Main evidence / limitation |
|---|---|---|
| Functional requirements | **Mostly established** | Core Room/Match/Round/Bomb/Inventory behavior exists; some approved Shop/Item work remains open |
| Structure and decomposition | **Good with smaller but remaining hotspots** | The integrated Room changes give UI/Network and Room-to-feature integration explicit owners; Main and RoomLobby still coordinate their remaining scopes |
| Responsibility and ownership | **Good** | Canonical owners are documented; Player facade and Character event relay deserve narrow-contract review |
| Dependency management | **Good direction** | Feature adapters and composition boundaries exist; avoid growing upward dependencies through Main |
| Data architecture | **Good core model; evolving transfer lifecycle** | Stable IDs, definitions, instances and runtime state are distinct |
| Behavior and lifecycle | **Needs targeted fixes** | Combat per-peer cleanup and Inventory epoch lifetime need explicit treatment |
| Correctness and consistency | **Mostly good; one failure-policy boundary** | Domain settlement is internally atomic; Match/Economy are not one transaction |
| Performance and scalability | **Evidence-bounded** | Loopback profiling exists; configured capacity is not physical-network proof |
| Reliability and resilience | **Good baseline, not complete** | Reconnect and teardown are tested; peer-specific stale state and retry manual paths remain |
| Security | **Good authority model, incomplete channel proof** | Host authenticates gameplay intent; visibility filtering does not cover every future data channel |
| Maintainability and evolvability | **Good foundation, incrementally reduced hotspots** | Epic #68 remains open for the remaining Main/Room responsibilities; Bomb Mode's Round/Entity ownership is now explicitly decomposed |
| Testability and operability | **Structured but incomplete** | Tiered CI, deterministic/integration/multi-process tests; missing feature-specific E2E and manual evidence remain visible |

## 5. Recommended order

1. **AA-01, AA-02 and AA-09:** resolved by the network lifecycle cleanup; retain their regression assertions in the existing Godot lifecycle harness.
2. **AA-03:** preserve the documented fail-closed Match/Economy settlement behavior unless the owner requires a stronger payout guarantee. Do not add rollback or a transaction abstraction by default.
3. Continue only the remaining cohesive work under Epic #68: Main's non-Room UI/HUD concentration. The Bomb ownership refactor now has one Round owner, one Mode runtime and one Entity state owner; do not reintroduce a sibling coordinator or split by line count.
4. Add Bomb RPC, Item transfer and physical-network acceptance as focused QA work when the corresponding gameplay increment is ready.

## 6. Boundaries and non-goals

- This audit is not an approval to refactor Main, RoomLobby, Player or Network.
- Do not create a global EventBus, universal manager, generic message router or broad service locator.
- Do not replace the current Modular Monolith or migrate to ECS without workload evidence.
- Do not treat planned Item/Shop work as a defect in already integrated behavior.
- Do not change gameplay, public contracts, network protocol or epoch semantics without owner approval.
- Re-audit against the latest `main` before implementing any finding; this matrix is tied to the baseline SHA above.
