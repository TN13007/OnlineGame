# Feature Catalog — OnlineGame

- **Status:** Active catalog — confirmed product direction with draft, ready and in-progress features
- **Last updated:** 2026-12-18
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

Priority is provisional and must not be interpreted as a committed delivery roadmap. PR #6 is merged; In Progress entries below refer to active unmerged work.

| ID | Area | Candidate feature | Intended player value | Priority | Status | Dependencies / open questions |
|---|---|---|---|---|---|---|
| CORE-01 | Core loop | Complete match and round flow | Gives competitive play a clear beginning, stakes and conclusion | Must candidate | Draft | Round count, side switching and match victory condition |
| PLAYER-01 | Player | Top-down 2D movement | Allows deliberate positioning and dodging in the arena | Must candidate | Implemented | PR #6 is merged; local WASD movement relative to facing is implemented. Online server-authoritative movement is tracked separately in NET-02. |
| PLAYER-02 | Player | Aim direction and facing | Makes threat direction and firing intent readable | Must candidate | Implemented | PR #6 is merged; horizontal mouse-driven facing is implemented. Vertical aiming and final controls remain open. |
| PLAYER-03 | Player | Circular player representation | Keeps prototype visuals simple while making player position and identity readable | Must candidate | Implemented | PR #6 is merged; circular player bodies and temporary test colors are implemented. Team assignment is not implemented. |
| PLAYER-04 | Player | Fast/slow movement with audible movement noise | Lets players trade movement speed for stealth and information control | Must candidate | Draft | Fast movement is audible at longer range; slow movement at shorter range; exact speeds, sound levels and hearing ranges open |
| PICKUP-01 | Interaction | Pick up a weapon | Lets players acquire weapons from the arena | Could candidate | Draft | Whether pickups remain necessary alongside the buy phase |
| ECON-01 | Economy | Pre-round buy phase and match economy | Lets players make equipment choices using money earned across rounds | Must candidate | Draft | CS:GO-style categories confirmed: round win/loss payouts, escalating loss-streak bonus, weapon-dependent kill rewards, plant/defuse rewards; exact values, prices, money cap/reset and buy duration open |
| COMBAT-01 | Combat | Weapon firing | Creates the primary combat interaction | Must candidate | Implemented | PR #6 is merged; one local hitscan pistol is implemented. Network-authoritative firing and final weapon behavior remain open. |
| COMBAT-02 | Combat | Hit detection and damage | Makes attacks produce consistent outcomes | Must candidate | Implemented | PR #6 is merged; local ray hit detection and temporary 1 damage per shot are implemented. Network authority and final values remain open. |
| COMBAT-03 | Combat | Death and elimination feedback | Makes round state immediately understandable | Must candidate | Implemented | PR #6 is merged; the local 3 HP test target, HP label and removal at zero are implemented. Round scoring and spectator rules remain open. |
| COMBAT-04 | Combat | Weapon identity and handling | Gives equipment tactical roles | Should candidate | Draft | Initial groups confirmed: pistol, dagger, light rifle, heavy rifle and sniper. Detailed stats, recoil, spread, fire modes, prices and time-to-kill are deferred for later balancing |
| COMBAT-05 | Combat | Reload weapon | Allows players to replenish ammunition during combat | Must candidate | Draft | Reload input, duration, magazine and reserve ammunition rules |
| COMBAT-06 | Combat | Aimed fire (ADS) | Improves accuracy at the cost of movement speed | Must candidate | Draft | ADS accuracy benefit, movement-speed penalty and control input open |
| COMBAT-07 | Combat | Unaimed fire (hip-fire) | Allows mobile firing with reduced accuracy penalty | Must candidate | Draft | Wider spread than ADS; no ADS movement-speed penalty; exact spread open |
| PLAYER-05 | Player | Left/right lean | Lets players peek and engage around cover by shifting the weapon toward the selected side, with a slight camera shift | Should candidate | Draft | Player remains represented as a circle; exact weapon offset, camera response, projectile origin, visibility and hit-detection behavior open |
| WORLD-01 | Arena | Compact tactical arena | Creates cover, sightlines and positioning decisions | Must candidate | Implemented | PR #6 is merged; the editor-authored test-arena blockout is implemented. |
| WORLD-02 | Arena | Physical cover and projectile obstruction | Allows players to use space tactically and blocks shots where intended | Must candidate | Implemented | PR #6 is merged; existing solid arena geometry blocks the local hitscan ray. Keep projectile obstruction separate from vision occlusion. |
| VISION-01 | Visibility | Forward field of view with obstacle-based occlusion | Limits information to the area in front of each player and hides targets behind obstacles | Must candidate | Draft | Bright maps use a 180-degree forward semicircle; dark maps reduce both the angle and vision radius (VISION-02); exact day/night values and unseen-area presentation open |
| VISION-02 | Visibility | Day/night field-of-view profile | Makes dark maps more restrictive by narrowing each player's forward field of view | Should candidate | Draft | Bright/outdoor maps use a 180-degree forward semicircle; dark/night maps use both a narrower angle and shorter vision radius; exact day/night values are open; visual lighting is separate |
| TEAM-01 | Teams | 2v2 team assignment and sides | Defines two attackers and two defenders for the first mode | Must candidate | Ready | Two attackers and two defenders confirmed; assignment and side-switching implementation remain open |
| MODE-01 | Game mode | Bomb objective and round victory rules | Gives teams opposing goals and a clear way to win a round | Must candidate | Ready | Core outcomes confirmed: elimination before plant; detonation or successful defuse after plant; timers/interactions remain open |
| BOMB-01 | Objective | Plant the bomb | Lets attackers activate the round objective | Must candidate | Draft | Attacking team chooses the carrier; selection procedure/timing, valid plant area, interaction and plant duration remain open |
| BOMB-02 | Objective | Defuse the bomb | Lets defenders prevent detonation and win the round | Must candidate | Draft | Defuse interaction, duration and whether progress can be interrupted |
| BOMB-03 | Objective | Bomb countdown and detonation | Creates a timed objective attackers can defend | Must candidate | Draft | Countdown duration and exact round-end handling |
| ITEM-01 | Interaction | Drop or throw carried items | Lets players relinquish or toss weapons and the bomb during a round | Should candidate | Draft | Eligible items, controls, throw behavior/range and pickup rules open |
| ROUND-01 | Match flow | Buy, combat and objective phases | Structures each round and its state transitions | Must candidate | Draft | Buy-phase duration, phase transition rules and round reset |
| NET-01 | Networking | Online session for four players | Enables four human players to join the same match | Must candidate | In Progress | Issue #7 implements a host-authoritative listen server with direct ENet IP/UDP joining; Radmin VPN is the friend-test path. |
| NET-02 | Networking | Player state synchronization | Keeps remote player movement and combat state consistent | Must candidate | In Progress | Issue #7 uses MultiplayerSpawner and MultiplayerSynchronizer for server-owned Player spawn, movement and facing. Combat replication, prediction and interpolation remain deferred. |
| AI-01 | Opponents | Bot or practice opponent | Enables testing without four human players | Could candidate | Draft | Needed for first slice or use test dummies? |
| UI-01 | Interface | Combat HUD and status feedback | Communicates essential round and equipment state without exposing exact HP during live combat | Should candidate | Draft | Decide which non-health information is essential to the first mode |
| UI-02 | Interface | Post-death damage recap | Shows the damage a player dealt after being eliminated | Could candidate | Draft | Presentation, aggregation scope and display duration remain open |
| AUDIO-01 | Audio | Combat and spatial feedback | Communicates shots, hits, reloads and threats | Could candidate | Draft | 2D audio direction and accessibility |
| MAP-01 | Content | Additional maps and layouts | Adds variety and replayability | Could candidate | Draft | One strong test arena first |
| MATCH-01 | Online services | Session creation and joining | Lets four players enter the same match | Should candidate | Draft | Room code, lobby browser or invite flow not decided |
| META-01 | Meta | Accounts, progression and cosmetics | Supports long-term retention | Won't candidate | Draft | Explicitly outside initial prototype unless re-scoped |
| DIST-01 | Distribution | itch.io prototype build | Makes the prototype available for external playtesting | Should candidate | Draft | Browser vs downloadable desktop build; export and upload process not decided |

## Current prototype increment

PR #6 was merged into main. It provides a local movement/combat test: one hitscan pistol, a 3 HP target, 1 damage per hit, a temporary debug HP label and static-geometry shot obstruction. The HP label is not intended for live matches; the future direction is to hide exact HP during combat and show damage dealt after elimination. These local features are Implemented, not automatically Verified. The online movement slice is tracked separately under Issue #7.

## Initial weapon groups

The owner has confirmed five initial weapon groups:
- Pistol
- Dagger (melee)
- Light rifle
- Heavy rifle
- Sniper

This is a broad roster definition only. Do not infer exact weapon models, statistics, prices, firing behavior, or balance values yet; those will be decided during later combat tuning.

## Economy reward conditions

The owner has confirmed a CS:GO-style economy model. The conditions that can grant money are:
- Winning a round; the payout may differ by win condition.
- Losing a round; receive a loss payout that increases with consecutive losses to reduce runaway snowballing.
- Eliminating an opponent; the individual reward may depend on the weapon used.
- Planting or defusing the bomb; grant an objective reward to the player performing the action.
- Losing after successfully planting the bomb; the attacking team may receive an objective consolation payout even though it lost the round.

Purchasing equipment spends the player's money. Death itself does not directly confiscate existing money. Exact amounts, caps, reset rules, and whether to include additional team-based kill bonuses remain undecided; do not copy CS:GO/CS2 numeric values without an explicit decision.

## Candidate first playable slice

The smallest useful slice should prove the 2v2 bomb-objective encounter, not the entire Counter-Strike feature set.

Candidate sequence:
1. Build one compact top-down arena with four circular players, two friendly/opponent color roles and basic movement.
2. Add aiming and a small pre-round buy phase with a limited weapon selection.
3. Add firing, ammunition, reloading, hit detection and elimination feedback.
4. Add bomb carry/plant, countdown, defuse and the agreed round-resolution rules.
5. Add basic obstacle-based visibility occlusion; keep bullet obstruction as a separate rule.
6. Connect four real players to one online session and verify that movement, aiming and combat/objective state are synchronized.
7. Add match/round start, side assignment, reset and victory conditions.
8. Export a test build suitable for itch.io and playtest it. Later, add a darker map visibility profile with more restrictive sight.

This sequence is a proposal. Do not move entries to Ready until the owner accepts the intended behavior and acceptance criteria.

## Feature lifecycle rules

- Keep one stable ID per capability. Do not renumber IDs when titles change.
- Split a feature when it contains independently testable player outcomes or separate dependencies.
- Merge duplicate entries rather than creating parallel names for the same behavior.
- Link Issues/PRs in the row or in a short detail section when work begins.
- Update status only from repository evidence and recorded owner decisions.
- Keep implementation detail in technical documents or Issues, not in this catalog.
- Record important, difficult-to-reverse product/technical choices in docs/decisions using the decision template.

## Open decisions blocking scope

See docs/PROJECT-VISION.md. Confirmed: four-player online target, top-down player-follow camera, circular player representation, friendly/opponent color roles, first mode is 2v2 bomb plant/defuse, pre-round weapon buying, elimination victory before bomb plant, bomb detonation/defuse resolution after plant, attacker-selected bomb carrier, fast/slow movement with different audible ranges, ADS accuracy vs movement-speed trade-off, hip-fire spread vs mobility, left/right lean, and drop/throw interactions for weapons and bomb. Still open: exact controls and numeric tuning, movement-noise/hearing ranges, detailed weapon stats and balance for the five confirmed weapon groups, weapon offset and slight camera shift for lean, plus visibility and hit-detection rules, eligible droppable/throwable items and throw behavior, carrier selection procedure/timing, buy economy, plant site/timers, match structure, visibility rule details, browser-vs-desktop itch.io build.
