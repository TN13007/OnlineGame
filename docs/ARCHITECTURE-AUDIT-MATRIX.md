# Architecture Audit Matrix

**Audited baseline:** `main` at `3a371db7c20b1b6ff0b4c103cb728dd3d1c05acc` (2026-12-30).
**Baseline update:** the original subsystem audit was performed against the pre-fix integrated code. PR #106 then corrected the six-process spectating teardown and added ordered peer shutdown; the fix is included in this baseline. The AA-01/AA-02 findings are unaffected.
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
| Main composition | Composes Network, Room, Match, Round, Avatar, Bomb and Vision systems; also owns substantial UI/HUD and cross-system workflow code | Many Player/Avatar events route through Main; Main coordinates Room → Match → Round | Delegates Avatar lifetime to MatchAvatarManager; cleanup is split across explicit owner resets | No demonstrated runtime defect from size alone | Main lifecycle and several multi-process journeys exist | **P2 maintainability concern** — retain composition role; extract only cohesive workflows with independent contracts |
| RoomLobby | RoomMembership, RoomConfiguration, RoomLifecycle and RoomReplication hold focused state; RoomLobby still combines UI, RPC, validation and coordination | RoomLobby is the Room boundary and emits workflow events to Main | Owns membership, reservation and Room snapshot lifetime | No specific security bypass established in this audit | Join/reconnect/expiry tests exist; complete physical-network acceptance is not established | **P2 maintainability concern** — already tracked by Epic #68; avoid duplicate cleanup Issues |
| Player | PlayerState, PlayerHealthService, PlayerDamageService and movement-only PlayerRuntime are separated from Godot adapters; PlayerController composes the actor | External systems can access ControlBinding, Inventory and Aim through PlayerController | Player Domain life and connection state are distinct; Avatar lifetime belongs to MatchAvatarManager | Host validates input before authoritative mutation | Unit/integration coverage exists; not every cross-system contract has isolated tests | **Good foundation; P2 contract refinement** — use narrow capabilities where an actual consumer needs them |
| Match | MatchRoster, MatchRuntime and MatchEconomyRuntime have distinct responsibilities under MatchController | Main coordinates accepted Round results and Match end | Match identity survives PeerId rebinding; result is committed before Economy settlement | Host-only mutation; private wallet projection | Economy deterministic tests and loopback E2E exist | **Good foundation; P1 failure-contract review** — current failure path aborts Match if settlement fails after score commit |
| Round | RoundController composes phase, timer, arena and outcome responsibilities | Bomb mode can own ordered objective outcome and commits a RoundResult through RoundController | Sequential result and MatchPlayer-keyed participation are explicit | Host-authoritative | Deterministic outcome and lifecycle tests exist | **Good foundation** — preserve single result authority and ordered outcome contract |
| MatchAvatarManager | Sole gameplay Avatar lifecycle owner; maintains MatchPlayerId and PeerId indexes | Relays multiple Player events to Main and resolves Player for feature adapters | Create/reset/rebind/release boundaries are explicit | PeerId is derived routing identity, not persistent Match identity | Lifecycle integration and multi-process spectating tests exist | **P2 coupling concern** — event relay is broad; do not split without a demonstrated consumer/lifecycle boundary |
| NetworkConnection | Owns ENet peer, MultiplayerAPI attachment, retry and connection lifecycle | Reports transport events; Room/Match decide membership and gameplay consequences | Session cleanup is owner-oriented and intended to be idempotent | Transport state is not gameplay authority | Session lifecycle and retry paths are tested; manual cancel during retry remains unverified | **Good foundation; coverage gap** |
| CombatNetwork | Owns shot RPC validation and per-PeerId anti-replay/rate-limit caches; Player/weapon own damage and firing rules | Resolves authenticated sender to the current Player and delegates shot processing | `ForgetPlayer(peerId)` exists, but repository code search finds no caller; only full ResetSession clears these caches | A reused PeerId can inherit stale sequence/rate-limit state until reset; impact depends on reuse timing | No targeted disconnect/reconnect regression for this cache | **P1 confirmed cleanup omission / conditional runtime impact** |
| PlayerInventoryNetwork | Owns selection RPC and Match epoch; PlayerInventory owns membership and selection invariant | Client sends InstanceId + epoch; Host validates sender and current membership | ResetSession disables Match but leaves local `_matchEpoch`; receiver accepts only strictly greater epochs | A client retaining a high epoch can reject a lower epoch from a newly started Host/session | No targeted new-Host/lower-epoch reconnect test | **P1 conditional epoch-lifetime risk** |
| Bomb objective/network | Objective runtime owns carrier/phase/progress; BombModeController adapts trusted world facts; BombNetwork transports intent/snapshots | Inventory mirrors Bomb membership; it cannot grant objective ownership | Match/Round epochs and round index guard stale snapshots; reset clears per-peer interaction cache | Host validates sender and objective conditions; visibility policy is not a universal data-security boundary | Bomb deterministic rules exist; complete client RPC E2E matrix is not established | **Good ownership; P2 coverage gap** |
| Item / Inventory | Definitions, instances, carried entries, stack quantities and selection are distinct | Inventory does not own Bomb objective or weapon firing state | Four shared slots are implemented; generic world transfer/drop/pickup lifecycle is still being delivered through feature work | No generic replication contract for all dynamic membership/quantity changes is established | Existing selection tests; transfer/loot tests depend on open feature scope | **P3 capability gap, not a current defect** — align with Issues #89–#93 and approved #85 rules |
| Economy | MatchEconomyRuntime owns balances, rewards, loss streaks and exactly-once settlement | Consumes trusted Match/Round identity and outcomes | Settlement calculates next balances before applying them; Main commits Match result first and aborts Match if settlement fails | Host-only; wallet projection is private to owning PeerId | Deterministic settlement and 1v1 loopback coverage exist | **Good local atomicity; P1 cross-owner failure policy** — current fail-closed abort avoids continuing with divergent active state; no rollback transaction is implemented |
| Vision | Map owns collision/profile configuration; local renderer and Host visibility coordinator have separate responsibilities | Host coordinator reads Room/Avatar facts; does not own their state | Recipient visibility is evaluated independently | Filters Player spawn/transform visibility only; other RPC/snapshot channels require separate review | Profiling and loopback capacity evidence exist; physical-network behavior is not established | **Good boundary; security/coverage limitation documented** |
| UI / presentation | UI is intended as projection and local intent surface | Some Room UI remains inside RoomLobby; Main owns several session/match HUD elements | UI lifetime follows scene/composition owners | UI must not authorize or mutate gameplay state | Rendered UI smoke exists; manual UX acceptance remains separate | **P2 separation concern**, not a reason to create a generic UI framework |

## 3. Findings register

| ID | Priority | Classification | Finding | Evidence / condition | Next action |
|---|---|---|---|---|---|
| AA-01 | P1 | Resolved | CombatNetwork per-peer shot state had no disconnect cleanup caller | `Main.OnPeerDisconnected` now calls `CombatNetwork.ForgetPlayer`; the lifecycle test seeds both caches and exercises the Main disconnect callback. | Resolved by the disconnect cleanup and regression assertion. |
| AA-02 | P1 | Resolved | PlayerInventoryNetwork epoch survived ResetSession | The epoch is now scoped to one transport session and cleared by `ResetSession`; a deterministic regression confirms that a lower positive epoch is accepted after reset. | Resolved by session-scoped epoch reset; no RPC payload or authority change. |
| AA-03 | P2 | Documented fail-closed policy / open product guarantee | Match result commits before Economy settlement; a settlement failure aborts the Match rather than rolling back the committed result | Main explicitly aborts the Match to prevent continuing with score/wallet divergence; Economy settlement itself computes next balances before applying them. | Preserve current policy unless the owner requires a stronger payout guarantee. Record the terminal-state expectation and test injected settlement failure; no transaction/rollback framework by default. |
| AA-04 | P2 | Maintainability concern | Main combines application composition with broad UI/HUD and cross-system workflow routing | Main wires most systems and handles several Room/Match/Round/Player flows. | Continue under existing Epic #68; identify one cohesive workflow at a time, preserve Main as composition root. |
| AA-05 | P2 | Maintainability concern | RoomLobby combines UI, RPC, validation, membership and snapshot coordination | Room helper objects isolate state, but the facade still spans multiple change reasons. | Continue under existing Epic #68; do not create duplicate Epic/Issue. |
| AA-06 | P2 | Coverage gap | Some network feature RPCs lack full multi-process acceptance evidence | Networking docs distinguish existing loopback tests from Bomb RPC and physical-network/manual coverage. | Add targeted QA coverage only when the feature is ready; do not claim untested paths pass. |
| AA-07 | P2 | Documentation drift (resolved by this PR) | Several subsystem references retained the pre-PR #106/#107 baseline SHA after the integrated source changed | The audit and Project Status point to `3a371db7c20b1b6ff0b4c103cb728dd3d1c05acc`; this PR synchronizes the remaining subsystem metadata and updates the Player damage flow. | Keep baseline metadata synchronized whenever source changes alter the documented subsystem contract. |
| AA-08 | P3 | Future capability gap | Generic dynamic Item world-transfer and replication contracts are incomplete | Approved firearm drop/loot and utility work is tracked in the existing #74 child Issues. | Do not build a generic item framework now; implement each approved lifecycle through the smallest shared contract justified by actual items. |

| AA-09 | P1 | Resolved | BombNetwork snapshot watermark was cleared on duplicate Match-active notifications | Room resync can emit duplicate `MatchActiveChanged`; `SetMatchActive` previously reset the received epoch/Round watermark even when the state was unchanged. | `SetMatchActive` is now idempotent; lifecycle regression checks duplicate activation and real deactivation. |

## 4. Quality-attribute summary

| Lens | Current result | Main evidence / limitation |
|---|---|---|
| Functional requirements | **Mostly established** | Core Room/Match/Round/Bomb/Inventory behavior exists; some approved Shop/Item work remains open |
| Structure and decomposition | **Good with concentration hotspots** | Clear subsystem owners; Main and RoomLobby remain broad coordinators |
| Responsibility and ownership | **Good** | Canonical owners are documented; Player facade and Avatar event relay deserve narrow-contract review |
| Dependency management | **Good direction** | Feature adapters and composition boundaries exist; avoid growing upward dependencies through Main |
| Data architecture | **Good core model; evolving transfer lifecycle** | Stable IDs, definitions, instances and runtime state are distinct |
| Behavior and lifecycle | **Needs targeted fixes** | Combat per-peer cleanup and Inventory epoch lifetime need explicit treatment |
| Correctness and consistency | **Mostly good; one failure-policy boundary** | Domain settlement is internally atomic; Match/Economy are not one transaction |
| Performance and scalability | **Evidence-bounded** | Loopback profiling exists; configured capacity is not physical-network proof |
| Reliability and resilience | **Good baseline, not complete** | Reconnect and teardown are tested; peer-specific stale state and retry manual paths remain |
| Security | **Good authority model, incomplete channel proof** | Host authenticates gameplay intent; visibility filtering does not cover every future data channel |
| Maintainability and evolvability | **Good foundation, moderate hotspots** | Existing Epic #68 covers incremental Main/Room work |
| Testability and operability | **Structured but incomplete** | Tiered CI, deterministic/integration/multi-process tests; missing feature-specific E2E and manual evidence remain visible |

## 5. Recommended order

1. **AA-01:** fix and test CombatNetwork peer-cache cleanup. It is a narrow lifecycle omission with a concrete API already present.
2. **AA-02:** decide and test Inventory epoch lifetime across disconnect, reconnect and Host restart. Do not change epoch semantics without confirming the session contract.
3. **AA-03:** retain the documented fail-closed Match/Economy settlement behavior and verify its terminal state. Do not add rollback or a transaction abstraction unless the owner requires a different payout guarantee.
4. Continue Main/RoomLobby maintainability work under existing Epic #68; do not duplicate its backlog.
5. Add Bomb/Item/physical-network acceptance as focused QA work when the corresponding gameplay increment is ready.

## 6. Boundaries and non-goals

- This audit is not an approval to refactor Main, RoomLobby, Player or Network.
- Do not create a global EventBus, universal manager, generic message router or broad service locator.
- Do not replace the current Modular Monolith or migrate to ECS without workload evidence.
- Do not treat planned Item/Shop work as a defect in already integrated behavior.
- Do not change gameplay, public contracts, network protocol or epoch semantics without owner approval.
- Re-audit against the latest `main` before implementing any finding; this matrix is tied to the baseline SHA above.
