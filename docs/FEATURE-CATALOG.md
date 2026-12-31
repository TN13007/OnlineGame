# Feature Catalog — OnlineGame

- **Last updated:** 2026-12-30
- **Baseline:** `main` at `3a371db7c20b1b6ff0b4c103cb728dd3d1c05acc`
- **Product source:** [PROJECT-VISION.md](PROJECT-VISION.md)
- **Implementation truth:** code, scenes and resources on `main`; acceptance is recorded separately.

This is the canonical capability inventory. GitHub Issues track work and evidence; this file tracks stable capability IDs and lifecycle status. Keep implementation detail in source, technical docs and Issues.

## Lifecycle status

| Status | Meaning |
|---|---|
| Draft | Candidate idea or behavior not yet approved/implemented |
| Ready | Owner-approved scope and acceptance criteria are clear |
| In Progress | Active implementation exists on a working branch |
| Implemented | Integrated into `main`, but acceptance is incomplete or not recorded |
| Verified | Acceptance evidence exists for the stated scope |
| Deferred | Intentionally postponed |
| Rejected | Explicitly excluded |

**Implemented is not Verified.** Issue closure or CI success alone does not establish manual acceptance.

## Capability catalog

Priority is provisional and is not a delivery commitment.

| ID | Area | Capability | Player value | Priority | Status | Evidence / boundary |
|---|---|---|---|---|---|---|
| CORE-01 | Core loop | Complete Match/Round flow | Clear beginning, stakes and conclusion | Must | Verified | PR #33/#36; owner accepted 1v1 Host/Client phase, score, shooting, side-switch and first-to-7 scope on 2026-12-22. Not 2v2 or physical-network acceptance. |
| PLAYER-01 | Player | Top-down movement | Positioning and dodging | Must | Implemented | Local WASD movement is integrated; online replication is NET-02. |
| PLAYER-02 | Player | Aim direction and facing | Readable threat and firing direction | Must | Implemented | Horizontal mouse-driven facing is integrated; vertical aim/final controls remain open. |
| PLAYER-03 | Player | Circular Player representation | Readable minimal prototype identity | Must | Implemented | Circular Player bodies are integrated. |
| PLAYER-04 | Player | Fast/slow movement with audible movement noise | Trade speed for stealth/information | Must | Draft | Speeds, sound levels and hearing ranges remain open. |
| PICKUP-01 | Interaction | Pick up a weapon | Acquire firearms in the arena | Could | Ready | Owner-approved: any eligible Player may loot a dropped firearm from either Team; a surviving looter retains the exact InstanceId across Rounds. Runtime implementation is tracked by #89. |
| ECON-01 | Economy | Match wallet and round rewards | Make equipment choices using earned money | Must | Verified | PR #100 is integrated in main: MatchPlayerId wallets, Host-confirmed action rewards, Team loss streaks, exactly-once settlement and owner-only balance projection. Automated ENet coverage is 1v1; owner reported a successful manual 2v2 test on 2026-12-29, but exact SHA/environment/logs were not transcribed. Wallet cap remains TBD; Forfeit receives no later Team payout. |
| COMBAT-01 | Combat | Weapon firing | Primary combat interaction | Must | Implemented | Host-authoritative hitscan is integrated; current authored firearms are Pistol, Light Rifle and Sniper. |
| COMBAT-02 | Combat | Hit detection and damage | Consistent attack outcomes | Must | Implemented | Host resolves hitscan and damage. |
| COMBAT-03 | Combat | Death and elimination feedback | Understand combat outcomes | Must | Implemented | Host-owned HP/elimination and replication are integrated. |
| COMBAT-04 | Combat | Distinct firearm handling | Give firearms different tactical roles | Should | In Progress | WeaponDefinition/runtime separation and Pistol, Light Rifle, Sniper are integrated. Dagger is owner-approved as the permanent default melee item; Heavy Rifle and distinct handling are tracked by #88. |
| ARMOR-01 | Equipment | Light Armor | Add a purchasable damage-absorption pool | Should | Draft | Owner-approved as a separate value outside shared Inventory; death destroys it. Price, Armor points and damage conversion remain TBD; tracked by #85/#87. |
| ITEM-02 | Inventory | Shared carried-item Inventory | Select weapons and objective items consistently | Must | Implemented | Four shared slots, stacks, duplicate item types and InstanceId selection are integrated by #67/#76/#79/#81; Bomb membership remains Bomb-owned. Light Armor is approved as a separate non-slot Armor pool. |
| COMBAT-05 | Combat | Reload | Replenish ammunition during combat | Must | Draft | Ammo, magazine and reload rules are outside the current increment. |
| COMBAT-06 | Combat | Aimed fire (ADS) | Improve accuracy at movement cost | Must | Draft | Accuracy, movement penalty and input remain undecided. |
| COMBAT-07 | Combat | Unaimed fire (hip-fire) | Allow mobile fire with wider spread | Must | Draft | Spread and handling remain undecided. |
| PLAYER-05 | Player | Left/right lean | Peek around cover | Should | Draft | Weapon/camera offset and interaction with visibility/hit detection remain undecided. |
| PLAYER-06 | Player | Spectate living teammates after elimination | Keep eliminated Players engaged with their Team | Must | In Progress | PeerId registry refresh fix and six-process Host + five Client regression merged in PR #97; push/PR CI passed on exact head `305ae0a7e3904af8453e0748e9bb0b87fa063426`. Manual Previous/Next camera usability and physical two-machine/Radmin acceptance remain open. |
| WORLD-01 | Arena | Compact tactical arena | Create cover and sightline choices | Must | Implemented | Five-zone arena is integrated by PR #15; visual/pathing acceptance is separate. |
| WORLD-02 | Arena | Physical cover and projectile obstruction | Let geometry block shots | Must | Implemented | Existing solid arena geometry blocks hitscan; keep projectile obstruction distinct from Vision. |
| VISION-01 | Visibility | Forward FOV and obstacle occlusion | Limit what each Player can see | Must | Verified | Modular map-configured Vision and Host-authoritative visibility integrated by PR #56/#63/#64/#65; owner manually tested and accepted the relevant PR scope. |
| VISION-02 | Visibility | Day/night FOV profile | Make dark maps more restrictive | Should | Draft | Different profile values are supported as direction; exact day/night tuning and visual lighting remain open. |
| TEAM-01 | Teams | Team assignment and side rotation | Establish two teams and change physical sides | Must | Implemented | Team A/B assignment and side rotation are integrated. Team A/B to Attacker/Defender role mapping remains an owner decision. |
| MODE-01 | Game mode | Bomb objective and Round outcomes | Add objective pressure beyond elimination | Must | Verified | PR #54 and deterministic result tests; owner manually accepted the Bomb gameplay PR scope. Exact per-case manual matrix was not transcribed. |
| BOMB-01 | Objective | Bomb spawn, pickup, carry, drop and plant | Let Attackers activate the objective | Must | Verified | Host-authoritative implementation in PR #54; owner manually accepted its gameplay scope. |
| BOMB-02 | Objective | Bomb defuse | Let Defenders prevent detonation | Must | Verified | Host-authoritative defuse, cancellation and handoff in PR #54; owner manually accepted its gameplay scope. |
| BOMB-03 | Objective | Bomb fuse, detonation and ordered result | Create a timed objective outcome | Must | Verified | PR #54 plus deterministic Round-boundary tests; owner manually accepted the delivered gameplay scope. |
| ITEM-01 | Interaction | Drop or throw carried items | Relinquish or toss carried equipment | Should | Draft | Death-drop of firearms, cross-Team pickup and surviving-player retention are approved. Voluntary/manual drop controls and throwing behavior remain undecided; Bomb drop remains separate. |
| ROUND-01 | Match flow | Prepare and Combat phases | Structure repeated Rounds | Must | Verified | PR #33/#36; owner accepted 1v1 Host/Client repeated-round and first-to-7 scope. |
| NET-01 | Networking | Online session and room capacity | Let Players/Spectators join one Host | Must | Implemented | Host-authoritative ENet and 12-Player/6-Spectator room; PR #77 profiled real multi-process loopback, not physical networking. |
| NET-02 | Networking | Character movement synchronization | Keep remote movement/facing consistent | Must | Implemented | Server-owned movement and MultiplayerSynchronizer replication are integrated. |
| NET-03 | Networking | Server-authoritative combat | Keep hit/damage outcomes authoritative | Must | Implemented | Host validates shot intent and resolves cooldown, spread, raycast and damage; 1v1 real shooting was manually exercised. |
| NET-04 | Networking | Configurable lobby and Player/Spectator roles | Configure rooms and team lineups | Must | Implemented | Authoritative room configuration, role, lineup and late-join Spectator behavior are integrated. |
| NET-05 | Networking | Reservation and reconnect | Preserve Player identity through brief disconnects | Must | Implemented | PR #27 plus Match/Character lifecycle work; owner retested same Character/position on reconnect. Boundary/race and physical-network checks remain separate. |
| AI-01 | Opponents | Bot or practice opponent | Practice without a full human lobby | Could | Draft | Need and behavior remain undecided. |
| UI-01 | Interface | Connection/lobby and in-match status UI | Understand session and Match state | Should | Verified | Contextual UI, Match HUD and Escape flow integrated by PR #61; owner manually tested and accepted the PR scope. |
| UI-02 | Interface | Post-death damage recap | Review damage dealt before elimination | Could | Draft | Presentation and aggregation rules remain open. |
| AUDIO-01 | Audio | Combat/spatial feedback | Hear shots, hits and threats | Could | Draft | Playback wiring, direction and accessibility remain open. |
| MAP-01 | Content | Additional maps | Add layout variety | Could | Draft | Current focus remains the integrated test arena. |
| MATCH-01 | Online services | Session creation and joining flow | Enter a multiplayer session | Should | Draft | Direct IP/UDP exists; room code/browser/invite discovery is not decided. |
| META-01 | Meta | Accounts, progression and cosmetics | Support long-term retention | Won't | Draft | Outside the current prototype scope; no account/save system implied. |
| DIST-01 | Distribution | itch.io prototype build | Enable external playtesting | Should | Draft | Browser vs downloadable desktop build and export process remain open. |

## Current delivery focus

- The next gameplay track is [Epic #74](https://github.com/TN13007/OnlineGame/issues/74), not a broad architecture rewrite.
- [Decision #85](https://github.com/TN13007/OnlineGame/issues/85) has approved the core loadout/economy/equipment rules. Remaining tunables (wallet cap, Armor price/points/mitigation and utility stack/effect values) stay open and must not be guessed.
- #86 is integrated by [PR #100](https://github.com/TN13007/OnlineGame/pull/100). #87–#93 remain open and follow the dependencies in Epic #74. #88 weapon handling can proceed independently of Shop/Economy on its approved scope.
- [Epic #68](https://github.com/TN13007/OnlineGame/issues/68) remains later maintainability work.

## Catalog maintenance rules

- Keep one stable ID per capability; do not renumber IDs when titles change.
- Split capabilities when outcomes or dependencies can be accepted independently.
- Update status only from integrated code and recorded acceptance evidence.
- Link Issues/PRs where work starts; keep detailed requirements in those Issues.
- Keep product rules in PROJECT-VISION/decision records and technical ownership in the relevant architecture documents.
