# Feature Catalog — OnlineGame

- **Status:** Draft catalog — candidate features, not approved scope
- **Last updated:** 2026-12-17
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

All entries below are **Draft**. Priority is provisional and must not be interpreted as a committed roadmap.

| ID | Area | Candidate feature | Intended player value | Priority | Status | Dependencies / open questions |
|---|---|---|---|---|---|---|
| CORE-01 | Core loop | Complete encounter or round flow | Gives combat a clear beginning, stakes and conclusion | Must candidate | Draft | What is the game mode and win condition? |
| PLAYER-01 | Player | Top-down 2D movement | Allows deliberate positioning and dodging in the arena | Must candidate | Draft | Movement speed, acceleration and collision feel |
| PLAYER-02 | Player | Aim direction and facing | Makes threat direction and firing intent readable | Must candidate | Draft | Exact aim input and whether facing follows aim continuously |
| PLAYER-03 | Player | Circular player representation | Keeps prototype visuals simple while making player position and identity readable | Must candidate | Draft | Two readable color roles: friendly vs opponent; define exact colors later |
| PICKUP-01 | Interaction | Pick up a weapon | Lets players acquire weapons from the arena | Must candidate | Draft | Pickup range, interaction input and whether players can carry more than one weapon |
| COMBAT-01 | Combat | Weapon firing | Creates the primary combat interaction | Must candidate | Draft | Hitscan or projectile; fire input and rate of fire |
| COMBAT-02 | Combat | Hit detection and damage | Makes attacks produce consistent outcomes | Must candidate | Draft | Damage model and hit feedback |
| COMBAT-03 | Combat | Death and elimination feedback | Makes encounter state immediately understandable | Must candidate | Draft | Respawn or round elimination? |
| COMBAT-04 | Combat | Weapon identity and handling | Gives equipment tactical roles | Should candidate | Draft | Recoil, spread, fire modes and time-to-kill |
| COMBAT-05 | Combat | Reload weapon | Allows players to replenish ammunition during combat | Must candidate | Draft | Reload input, duration, magazine and reserve ammunition rules |
| WORLD-01 | Arena | Compact tactical arena | Creates cover, sightlines and positioning decisions | Must candidate | Draft | Camera/perspective and map scale |
| WORLD-02 | Arena | Physical cover and projectile obstruction | Allows players to use space tactically and blocks shots where intended | Must candidate | Draft | Which obstacle types block bullets; keep separate from visibility rules |
| VISION-01 | Visibility | Obstacle-based line-of-sight occlusion | Prevents players from seeing opponents hidden behind map obstacles | Must candidate | Draft | Define visibility calculation and reveal behavior; exact implementation deferred |
| VISION-02 | Visibility | Map visibility profile | Makes dark maps more restrictive than outdoor maps | Should candidate | Draft | First pass can use simpler visibility limits; detailed lighting and effects deferred |
| TEAM-01 | Teams | Team or free-for-all assignment | Defines how up to four players compete in a selected mode | Must candidate | Draft | Four-player capacity confirmed; team split/mode structure still open |
| MODE-01 | Game mode | Objective and victory conditions | Gives teams a reason to coordinate | Must candidate | Draft | Objective mode not selected |
| ROUND-01 | Match flow | Round start, active play and end | Structures tension and resets state | Should candidate | Draft | Is a round-based format required? |
| ECON-01 | Economy | Buy phase and equipment budget | Adds strategic trade-offs between rounds | Could candidate | Draft | Include in prototype or later? |
| NET-01 | Networking | Online session for up to four players | Enables up to four human players to join the same match | Must candidate | Draft | Online first playable slice confirmed; connection flow and authority model undecided |
| NET-02 | Networking | Player state synchronization | Keeps remote player movement and combat state consistent | Must candidate | Draft | Choose networking model only after testing the simplest viable online slice |
| AI-01 | Opponents | Bot or practice opponent | Enables testing without a second human player | Could candidate | Draft | Needed for first slice or use test dummies? |
| UI-01 | Interface | Combat HUD and status feedback | Communicates health, ammo, team and round state | Should candidate | Draft | Which information is essential to the chosen mode? |
| AUDIO-01 | Audio | Combat and spatial feedback | Communicates shots, hits, reloads and threats | Could candidate | Draft | 2D audio direction and accessibility |
| MAP-01 | Content | Additional maps and layouts | Adds variety and replayability | Could candidate | Draft | One strong test arena first |
| MATCH-01 | Online services | Session creation and joining | Lets up to four players enter the same match | Should candidate | Draft | Room code, lobby browser or invite flow not decided |
| META-01 | Meta | Accounts, progression and cosmetics | Supports long-term retention | Won't candidate | Draft | Explicitly outside initial prototype unless re-scoped |
| DIST-01 | Distribution | itch.io prototype build | Makes the prototype available for external playtesting | Should candidate | Draft | Browser vs downloadable desktop build; export and upload process not decided |

## Candidate first playable slice

The smallest useful slice should prove the core tactical encounter, not the entire Counter-Strike feature set.

Candidate sequence:
1. Confirm whether Free-for-all or 2v2 is the first mode; keep the other as a later mode.
2. Build one compact top-down arena with circular players, two friendly/opponent color roles and basic movement.
3. Add aiming and one weapon pickup.
4. Add firing, ammunition, reloading, hit detection and elimination feedback.
5. Add basic obstacle-based visibility occlusion; keep bullet obstruction as a separate rule.
6. Connect up to four real players to one online session and verify that movement, aiming and combat are synchronized.
7. Add the first mode's start, end and victory conditions.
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

See docs/PROJECT-VISION.md. The four-player online target, top-down perspective, circular player representation, friendly/opponent color roles, basic movement/aim/shoot/reload/pickup loop, and obstacle-based visibility direction are confirmed. The first mode, exact controls, visibility rule details, connection flow and itch.io build target (browser or desktop) remain open.
