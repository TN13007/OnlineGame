# Feature Catalog — OnlineGame

- **Status:** Active catalog — confirmed product direction with draft and in-progress features
- **Last updated:** 2026-12-17
- **Product source:** docs/PROJECT-VISION.md
- **Implementation truth:** merged default-branch code is implemented; unmerged PR work remains In Progress

This is the canonical inventory of product capabilities. GitHub Issues track work; this catalog tracks product scope and feature lifecycle.

## Status definitions

| Status | Meaning |
|---|---|
| Draft | Idea or candidate capability; behavior or scope is not ready |
| Ready | Owner-approved outcome and acceptance criteria are clear enough to implement |
| In Progress | Active implementation exists on a working branch |
| Implemented | Code/content has been merged into the default branch |
| Verified | Acceptance criteria have been exercised and evidence recorded |
| Deferred | Intentionally postponed |
| Rejected | Explicitly decided not to include |

**Implemented is not Verified.** An open PR does not count as merged implementation. A successful build alone does not make a feature Verified.

## Feature catalog

Priorities are provisional and describe the intended first playable journey, not a delivery promise.

| ID | Area | Feature | Player value | Priority | Status | Dependencies / notes |
|---|---|---|---|---|---|---|
| CORE-01 | Core loop | Complete encounter and round flow | Gives combat a beginning, stakes and conclusion | Must | Draft | Depends on team, bomb objective and round rules |
| PLAYER-01 | Player | WASD movement relative to facing | Enables positioning and strafing | Must | In Progress | PR #6; local prototype only, unmerged |
| PLAYER-02 | Player | Mouse-driven facing and camera | Makes facing and movement direction readable | Must | In Progress | PR #6; user-reported manual playtest passed, unmerged |
| COMBAT-01 | Combat | Basic pistol firing | Creates the first direct combat interaction | Must | In Progress | PR #6; one hitscan shot per click, temporary test values |
| COMBAT-02 | Combat | Hit detection and damage | Makes attacks change target state | Must | In Progress | PR #6; 1 damage per hit, 3 HP test target; local only |
| COMBAT-03 | Combat | Health and elimination feedback | Makes successful hits and elimination readable | Must | In Progress | PR #6; HP label and target removal at zero; no round scoring |
| COMBAT-04 | Combat | Weapon identity and handling | Gives equipment tactical roles | Should | Draft | Intended roster: pistol, dagger, light rifle, heavy rifle, sniper; handling/tuning open |
| WORLD-01 | Arena | Compact tactical test arena | Creates space for movement and combat tests | Must | In Progress | PR #6; editor-authored blockout |
| WORLD-02 | Arena | Static cover and shot obstruction | Makes positioning and line of sight matter | Should | In Progress | PR #6; existing solid geometry blocks the pistol ray |
| TEAM-01 | Teams | Two opposing teams, two players each | Establishes 2v2 team play | Must | Ready | Maximum four players confirmed; assignment/spawning not implemented |
| MODE-01 | Game mode | Bomb plant and defuse victory conditions | Gives teams an objective beyond elimination | Must | Ready | Round outcomes confirmed in Project Vision; interaction/timers remain to be specified |
| ROUND-01 | Match flow | Round start, active play and end | Structures tension and resets state | Should | Draft | Timers, transitions and reset rules remain open |
| ECON-01 | Economy | Buy phase and equipment budget | Adds strategic trade-offs | Could | Draft | Counter-Strike-inspired; values and rules not set |
| NET-01 | Networking | Online player sessions for up to four players | Enables real 2v2 play | Must | Draft | Product intent confirmed; transport and authority architecture undecided |
| NET-02 | Networking | State synchronization and latency handling | Keeps online combat consistent | Must | Draft | Depends on NET-01 and an explicit network design |
| AI-01 | Opponents | Bots or practice opponents | Enables testing without another human | Could | Draft | Current test target is not AI |
| UI-01 | Interface | Combat and round HUD | Communicates health, ammo, team and objective state | Should | Draft | Final information layout not designed |
| AUDIO-01 | Audio | Combat and spatial feedback | Communicates shots, hits and threats | Could | Draft | Not part of the current slice |
| MAP-01 | Content | Additional arena layouts | Adds tactical variety | Could | Draft | One test arena first |
| MATCH-01 | Online services | Lobby and room joining | Lets players form matches | Must | Draft | Depends on online session design |
| META-01 | Meta | Accounts, progression and cosmetics | Supports long-term retention | Won't | Draft | Outside the current prototype |

## Candidate first playable journey

1. **Movement and facing:** navigate the test arena and control the direction of travel.
2. **Basic combat:** fire the pistol, hit a target, reduce its health and eliminate it.
3. **Two-player setup:** assign two teams and spawn two players per team.
4. **Objective round:** implement bomb pickup, planting, defusing, detonation and the agreed round outcomes.
5. **Online play:** support up to four players after network topology and authority decisions are made.

Steps 1–2 are being prototyped in PR #6. The remaining steps are not implemented.

## Lifecycle rules

- Keep one stable ID per capability; do not renumber IDs when titles change.
- Split a feature when it has independently testable player outcomes or separate dependencies.
- Link Issues/PRs when work begins.
- Update status from repository evidence and owner decisions, not from plans.
- Keep implementation detail in Issues and technical documents, not in this catalog.
- Record difficult-to-reverse product or technical choices in docs/decisions.
- Mark a feature Implemented only after merge; mark it Verified only after its acceptance criteria are exercised and evidence is recorded.

## Remaining product and technical decisions

See docs/PROJECT-VISION.md. Confirmed decisions include top-down 2D, 2v2 bomb defusal, four players maximum and the intended weapon roster. Network architecture, round timings, weapon tuning, movement tuning and visibility values remain open.
