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
| PLAYER-01 | Player | 2D movement | Allows deliberate positioning and dodging | Must candidate | Draft | Perspective, movement speed and collision feel |
| PLAYER-02 | Player | Aim direction and facing | Makes threat direction and firing intent readable | Must candidate | Draft | Mouse aim or another control model? |
| PLAYER-03 | Player | Circular player representation | Keeps prototype visuals simple while making player position and identity readable | Must candidate | Draft | Color/outline/team readability; avoid investing in character art early |
| COMBAT-01 | Combat | Weapon firing | Creates the primary combat interaction | Must candidate | Draft | Hitscan, projectile or hybrid? |
| COMBAT-02 | Combat | Hit detection and damage | Makes attacks produce consistent outcomes | Must candidate | Draft | Damage model and hit feedback |
| COMBAT-03 | Combat | Death and elimination feedback | Makes encounter state immediately understandable | Must candidate | Draft | Respawn or round elimination? |
| COMBAT-04 | Combat | Weapon identity and handling | Gives equipment tactical roles | Should candidate | Draft | Recoil, spread, reload, fire modes and time-to-kill |
| WORLD-01 | Arena | Compact tactical arena | Creates cover, sightlines and positioning decisions | Must candidate | Draft | Camera/perspective and map scale |
| WORLD-02 | Arena | Cover and obstruction rules | Allows players to use space tactically | Should candidate | Draft | Solid cover, destructible cover or both? |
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
1. Confirm perspective, first game mode, controls and how four players are assigned within that mode.
2. Build one compact arena with readable circular players, movement and aim.
3. Add one weapon and a complete fire → hit → damage → elimination feedback loop.
4. Connect up to four real players to one online session and verify that each can see the others move and shoot.
5. Add the minimum mode-specific start, end and victory conditions.
6. Export a test build suitable for sharing on itch.io, then playtest and decide what most limits fun or readability.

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

See docs/PROJECT-VISION.md. The four-player online target and circle-player representation are confirmed. The first milestone still needs a first mode, perspective, team/free-for-all arrangement, connection flow and itch.io build target (browser or desktop).
