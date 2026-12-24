# Feature Catalog — OnlineGame

- **Status:** Active catalog — confirmed product direction with draft, ready and implemented features
- **Last updated:** 2026-12-24
- **Product source:** docs/PROJECT-VISION.md
- **Implementation truth:** current default-branch code, scenes, resources and recorded verification

This is the canonical inventory of product capabilities. GitHub Issues track work; this catalog tracks what the game may contain and the verified lifecycle of each feature.

## Status definitions

| Status | Meaning |
|---|---|
| Draft | Idea or candidate capability; scope and behavior are not approved |
| Ready | Owner-approved outcome and acceptance criteria are clear enough to implement |
| In Progress | Active implementation exists on a working branch |
| Implemented | Code/content has been merged into the default branch |
| Verified | Acceptance criteria have been exercised and evidence recorded |
| Deferred | Intentionally postponed |
| Rejected | Explicitly decided not to include |

**Implemented is not Verified.** A feature does not become Verified merely because it compiles or its Issue is closed. Record the relevant Issue/PR and test evidence when a feature changes state.

## Candidate feature catalog

Priority is provisional and must not be interpreted as a committed delivery roadmap. PR #6, #8, #9, #11, #13, #15, #23, #25, #26, #27, #30 and #33 are merged. Feature status below reflects implementation integrated on `main`; manual acceptance remains separate and is not implied by a merge.

| ID | Area | Candidate feature | Intended player value | Priority | Status | Dependencies / open questions |
|---|---|---|---|---|---|---|
| CORE-01 | Core loop | Complete match and round flow | Gives competitive play a clear beginning, stakes and conclusion | Must candidate | Verified | PR #33 implements the host-authoritative elimination loop; PR #36 adds two-process E2E coverage. Owner manually accepted 1v1 Host/Client play on 2026-12-22: synchronized phases, real shooting, side switching and first-to-7 Match end at 7–2. Verified scope is 1v1 only; 2v2, Radmin/full capacity and Bomb Objective are excluded. Exact build SHA was not included in the supplied log. |
| PLAYER-01 | Player | Top-down 2D movement | Allows deliberate positioning and dodging in the arena | Must candidate | Implemented | PR #6 is merged; local WASD movement relative to facing is implemented. Online server-authoritative movement is tracked separately in NET-02. |
| PLAYER-02 | Player | Aim direction and facing | Makes threat direction and firing intent readable | Must candidate | Implemented | PR #6 is merged; horizontal mouse-driven facing is implemented. Vertical aiming and final controls remain open. |
| PLAYER-03 | Player | Circular player representation | Keeps prototype visuals simple while making player position and identity readable | Must candidate | Implemented | PR #6 is merged; circular player bodies and temporary test colors are implemented. Team assignment is not implemented. |
| PLAYER-04 | Player | Fast/slow movement with audible movement noise | Lets players trade movement speed for stealth and information control | Must candidate | Draft | Fast movement is audible at longer range; slow movement at shorter range; exact speeds, sound levels and hearing ranges open |
| PICKUP-01 | Interaction | Pick up a weapon | Lets players acquire weapons from the arena | Could candidate | Draft | Whether pickups remain necessary alongside the buy phase |
| ECON-01 | Economy | Pre-round buy phase and match economy | Lets players make equipment choices using money earned across rounds | Must candidate | Draft | CS:GO-style categories confirmed: round win/loss payouts, escalating loss-streak bonus, weapon-dependent kill rewards, plant/defuse rewards; exact values, prices, money cap/reset and buy duration open |
| COMBAT-01 | Combat | Weapon firing | Creates the primary combat interaction | Must candidate | Implemented | PR #6 and PR #11 are merged; one server-authoritative hitscan pistol is implemented. Final weapon behavior remains open. |
| COMBAT-02 | Combat | Hit detection and damage | Makes attacks produce consistent outcomes | Must candidate | Implemented | PR #6 and PR #11 are merged; server-authoritative raycast and damage are implemented. Final values remain open. |
| COMBAT-03 | Combat | Death and elimination feedback | Makes round state immediately understandable | Must candidate | Implemented | PR #6 and PR #11 are merged; server-owned elimination and HP replication are implemented. Round scoring and spectator rules remain open. |
| COMBAT-04 | Combat | Weapon identity and handling | Gives firearms distinct tactical roles | Should candidate | In Progress | Issue #66 implements Pistol, automatic Light Rifle and Sniper inside the shared Player Inventory; dagger/heavy rifle and numeric balance remain deferred until playtest |
| ITEM-02 | Inventory | Shared carried-item inventory | Lets Players select weapons and objective items through one consistent list | Must candidate | In Progress | Issue #66 establishes ordered entries and Bomb projection; Issue #78 / PR #79 adds four shared slots, per-definition MaxStack, duplicate type instances and Host-validated InstanceId selection. General firearm pickup/drop and purchasing remain out of scope |
| COMBAT-05 | Combat | Reload weapon | Allows players to replenish ammunition during combat | Must candidate | Draft | Reload input, duration, magazine and reserve ammunition rules |
| COMBAT-06 | Combat | Aimed fire (ADS) | Improves accuracy at the cost of movement speed | Must candidate | Draft | ADS accuracy benefit, movement-speed penalty and control input open |
| COMBAT-07 | Combat | Unaimed fire (hip-fire) | Allows mobile firing with reduced accuracy penalty | Must candidate | Draft | Wider spread than ADS; no ADS movement-speed penalty; exact spread open |
| PLAYER-05 | Player | Left/right lean | Lets players peek and engage around cover by shifting the weapon toward the selected side, with a slight camera shift | Should candidate | Draft | Player remains represented as a circle; exact weapon offset, camera response, projectile origin, visibility and hit-detection behavior open |
| PLAYER-06 | Player | Spectate living teammates after elimination | Lets an eliminated Player remain engaged with their Team until the next round | Must candidate | Implemented | PR #30 is merged: retains Player role, Team and Slot; target eligibility uses authoritative same-Team, connected and not-eliminated participant state; deterministic PeerId ordering. Two-instance camera/switching acceptance remains pending. |
| WORLD-01 | Arena | Compact tactical arena | Creates cover, sightlines and positioning decisions | Must candidate | Implemented | Issue #14 / PR #15 integrated the five-zone map: two waiting rooms, Mid, A/B sites and connecting corridors. Owner visual/pathing acceptance remains pending |
| WORLD-02 | Arena | Physical cover and projectile obstruction | Allows players to use space tactically and blocks shots where intended | Must candidate | Implemented | PR #6 is merged; existing solid arena geometry blocks the local hitscan ray. Keep projectile obstruction separate from vision occlusion. |
| VISION-01 | Visibility | Forward field of view with obstacle-based occlusion | Limits information to the area in front of each player and hides targets behind obstacles | Must candidate | In Progress | Issue #55 / PR #56 separates observer input, map occluder reading, profile data, calculation, result publication and rendering. Dedicated VisionOccluder physics layer; host/network visibility authority and manual acceptance remain open |
| VISION-02 | Visibility | Day/night field-of-view profile | Makes dark maps more restrictive by narrowing each player's forward field of view | Should candidate | Draft | Bright/outdoor maps use a 180-degree forward semicircle; dark/night maps use both a narrower angle and shorter vision radius; exact day/night values are open; visual lighting is separate |
| TEAM-01 | Teams | Team assignment and sides | Gives Players clear team membership and supports the first mode's two sides | Must candidate | Implemented | Issue #12 / PR #13 implements Team A/B slot assignment. Owner confirmed physical spawn-side switching in the 1v1 Match/Round playtest; Team A/B to Attacker/Defender mapping and Bomb-mode rules remain open. |
| MODE-01 | Game mode | Bomb objective and round victory rules | Gives teams opposing goals and a clear way to win a round | Must candidate | Ready | Core outcomes confirmed: elimination before plant; detonation or successful defuse after plant; timers/interactions remain open. No objective logic is part of Issue #14 |
| BOMB-01 | Objective | Plant the bomb | Lets attackers activate the round objective | Must candidate | Draft | Attacking team chooses the carrier; selection procedure/timing, valid plant area, interaction and plant duration remain open |
| BOMB-02 | Objective | Defuse the bomb | Lets defenders prevent detonation and win the round | Must candidate | Draft | Defuse interaction, duration and whether progress can be interrupted |
| BOMB-03 | Objective | Bomb countdown and detonation | Creates a timed objective attackers can defend | Must candidate | Draft | Countdown duration and exact round-end handling |
| ITEM-01 | Interaction | Drop or throw carried items | Lets players relinquish or toss weapons and the bomb during a round | Should candidate | Draft | Eligible items, controls, throw behavior/range and pickup rules open |
| ROUND-01 | Match flow | Prepare and combat phases | Gives each match a timed preparation period before combat | Must candidate | Verified | PR #33 implements Prepare → Combat → Result → Prepare, elimination/timeout resolution, score/side rotation and connected-Player reset. Owner manual 1v1 Host/Client acceptance on 2026-12-22 confirms phase replication, repeated rounds and first-to-7 completion. Bomb Objective and 2v2/four-player acceptance are separate and remain outstanding. Exact build SHA was not included in the supplied log. |
| NET-01 | Networking | Online session for four players | Enables four human players to join the same match | Must candidate | Implemented | PR #8 is merged: host-authoritative ENet listen server, direct IP/UDP joining and automatic client retry with Cancel. Host-loss recovery was manually retested successfully. Radmin two-machine testing and four-player/fifth-peer acceptance remain deferred. |
| NET-02 | Networking | Player movement synchronization | Keeps remote player movement and facing consistent | Must candidate | Implemented | PR #8 is merged: MultiplayerSpawner and MultiplayerSynchronizer replicate server-owned Player spawn, movement and facing. Full four-peer acceptance and movement/facing verification after reconnect remain outstanding. |
| NET-03 | Networking | Server-authoritative combat | Makes firing, hit detection, health and elimination consistent across peers | Must candidate | Implemented | Issue #10 / PR #11 is merged: client sends shot intent, server resolves cooldown/spread/raycast/damage, client predicts presentation, HP uses MultiplayerSynchronizer and server despawns depleted Players. Separate-peer and late-join manual acceptance remains pending. |
| NET-04 | Networking | Configurable room lobby and spectator roles | Lets a host configure a room and lets players arrange teams before a match | Must candidate | Implemented | Issue #12 / PR #13 is merged: 12 Player slots, 6 Spectator slots, authoritative roles/lineup/config/phase, late-join Spectators and follow-target camera. Separate-peer capacity and UI acceptance remains pending. |
| NET-05 | Networking | Player disconnect reservation and reconnect | Preserves a Player's Team/Slot and surviving character through a short connection interruption | Must candidate | Implemented | Issue #18 / PR #27 is merged. Owner retested two-instance in-Match Disconnect/reconnect: same character and exact position restored; disconnected character remained stationary/vulnerable; death while disconnected remained eliminated on reconnect. Exact 5s/29s boundaries, expiry fallback/capacity, pending-claim race and repeated cycles remain manual checks. |
| AI-01 | Opponents | Bot or practice opponent | Enables testing without four human players | Could candidate | Draft | Needed for first slice or use test dummies? |
| UI-01 | Interface | Combat HUD and status feedback | Communicates essential round and equipment state without exposing exact HP during live combat | Should candidate | Draft | Decide which non-health information is essential to the first mode |
| UI-02 | Interface | Post-death damage recap | Shows the damage a player dealt after being eliminated | Could candidate | Draft | Presentation, aggregation scope and display duration remain open |
| AUDIO-01 | Audio | Combat and spatial feedback | Communicates shots, hits, reloads and threats | Could candidate | Draft | 2D audio direction and accessibility |
| MAP-01 | Content | Additional maps and layouts | Adds variety and replayability | Could candidate | Draft | One strong test arena first |
| MATCH-01 | Online services | Session creation and joining | Lets four players enter the same match | Should candidate | Draft | Room code, lobby browser or invite flow not decided |
| META-01 | Meta | Accounts, progression and cosmetics | Supports long-term retention | Won't candidate | Draft | Explicitly outside initial prototype unless re-scoped |
| DIST-01 | Distribution | itch.io prototype build | Makes the prototype available for external playtesting | Should candidate | Draft | Browser vs downloadable desktop build; export and upload process not decided |

## Current prototype increment

The integrated baseline includes local movement/combat (PR #6), host-authoritative multiplayer/lobby (PR #8/#13), server-authoritative combat (PR #11), reconnect reservation (PR #27), eliminated-Player teammate spectating (PR #30), and the elimination-based Match/Round loop (PR #33, merged at `a73f4723`). CORE-01 and ROUND-01 are Verified for the owner-accepted 1v1 Host/Client scope, supported by the PR #36 two-process E2E and the 2026-12-22 manual playtest. This does not establish 2v2/four-player networking, full room capacity, Radmin behavior or Bomb Objective acceptance. Exact HP display is a prototype/debug element, not the intended live-match HUD.

## Product detail

Detailed weapon groups, economy reward conditions, product decisions and the candidate first-slice sequence are maintained in docs/PROJECT-VISION.md. This catalog stays focused on stable capability IDs, player value, priority, dependencies and lifecycle.

## Candidate first playable slice

The proposed first-slice sequence is maintained in docs/PROJECT-VISION.md so product intent and sequencing have one source.

## Feature lifecycle rules

- Keep one stable ID per capability. Do not renumber IDs when titles change.
- Split a feature when it contains independently testable player outcomes or separate dependencies.
- Merge duplicate entries rather than creating parallel names for the same behavior.
- Link Issues/PRs in the row or in a short detail section when work begins.
- Update status only from repository evidence and recorded owner decisions.
- Keep implementation detail in technical documents or Issues, not in this catalog.
- Record important, difficult-to-reverse product/technical choices in docs/decisions using the decision template.

## Open decisions

The current open product decisions are maintained in docs/PROJECT-VISION.md. Do not duplicate that list here; link relevant decisions from feature rows and Issues when work begins.
