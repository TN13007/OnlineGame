# Project Vision — OnlineGame

- **Status:** Draft — product direction confirmed; detailed rules and tuning remain exploratory
- **Owner:** Project owner
- **Last updated:** 2026-12-24
- **Genre direction:** 2D online multiplayer tactical shooter, inspired by Counter-Strike
- **Engine:** Godot 4.7.2 .NET / C#

## One-line vision

Create a small 2D online tactical shooter prototype with room capacity for up to 12 Players and 6 Spectators. Players control simple circular characters and fight in compact arenas. The first mode remains a 2v2 bomb-plant-and-defuse mode inspired by Counter-Strike.

This is a direction to explore, not a claim that the prototype already has these systems.

## Intended player experience

The intended experience is built around:
- Reading the arena and anticipating opponents.
- Positioning, movement, aim and timing mattering more than button-mashing.
- Buying weapons before the round and making equipment choices.
- Team coordination and objective pressure creating decisions beyond simply eliminating opponents.
- Short, understandable rounds where mistakes and successful plays have clear consequences.

The camera is top-down and follows the local Player; Spectators follow a selected active Player and can cycle targets. The player representation is intentionally minimal: circles stand in for players so movement, aiming, shooting and multiplayer behavior can be tested before investing in character art. Team A and Team B use distinct colors.


## Room and lobby direction

A room supports up to 12 Player slots across two teams and up to 6 separate Spectator slots (18 connections total). The host configures the supported map/mode, round time, round count and slots per team. Players arrange their own team slots by drag-and-drop; the host can move any Player, lock the lineup, lock room configuration and start the match. Spectators have no Player character or gameplay authority and may join an active match when a Spectator slot is available. The first playable mode remains 2v2; the 6v6 room capacity is a ceiling, not a claim that the current bomb mode supports 6v6.

## Core combat controls and handling

The intended combat behavior takes inspiration from Counter-Strike and Delta Force:

- **Movement pace and sound:** fast movement produces louder movement noise that can be heard from farther away; slow movement produces quieter noise with a shorter hearing range. Exact speeds, sound levels, and detection radii remain open.
- **Aimed fire (ADS):** aiming improves shot accuracy but reduces movement speed while aiming.
- **Unaimed fire (hip-fire):** firing without ADS produces a wider bullet spread, but does not apply the ADS movement-speed penalty.
- **Left/right lean:** because players are represented as circles, leaning is expressed by shifting the weapon/gun position toward the selected side rather than tilting the player body. The camera also shifts slightly in that direction. This is intended to let the player peek and shoot around cover; the exact offset, camera response, and interaction with visibility, projectile origin and hit detection remain open.
- **Drop/throw equipment:** players can drop or throw carried items such as weapons and the bomb. Exact eligible items, input, throw physics/range, and pickup rules remain open.

These are intended player-facing behaviors, not finalized numeric balance or implementation decisions.

## Player Inventory and initial weapon behaviors

Every Player starts a Match with one shared Inventory containing three firearms in this order:

1. **Pistol:** semi-automatic balanced baseline.
2. **Light Rifle:** automatic while Fire is held; faster follow-up shots with wider spread.
3. **Sniper:** semi-automatic, long range, higher damage and a slower cadence.

The initial numeric values are prototype tuning, not final balance. Inventory owns item membership and selected-item identity; weapon scenes own their firing behavior. The carried Bomb is another Inventory entry, added and removed only from the Host-authoritative Bomb objective snapshot. It is not a separate equipment slot or a second Bomb ownership authority.

- Keys 1–4 select the corresponding current Inventory entry; the mouse wheel cycles through carried entries.
- Fire uses the selected item only when it is a firearm. Holding Fire repeats for Light Rifle; Pistol and Sniper fire once per press.
- G drops the Bomb only when its Inventory entry is selected.
- E plant/defuse behavior is independent of selected Inventory entry. Changing items does not interrupt planting.
- Ammunition, magazine, reserve ammo and reload are not implemented in this increment; the HUD must not invent ammo values.

The first fixed loadout proves weapon identity and common item selection. Purchasing, economy, item pickup/drop for firearms and the remaining weapon families are separate increments.

## Visibility and map lighting

- A player can only see within a forward-facing area centered on that player.
- On bright/outdoor maps, the visible area is a wide forward-facing semicircle (a 180-degree field of view).
- On dark/night maps, both the field-of-view angle and the vision radius are reduced.
- Map obstacles block line of sight: a target behind an obstacle is not visible even when it would otherwise fall inside the player's visible area.
- The exact bright/day and dark/night field-of-view angles and vision radii, and the visual presentation of unseen areas, remain open.

These are visibility rules, separate from projectile obstruction and the visual lighting of the map.

## First mode: 2v2 bomb objective

The first mode uses two teams of two:
- **Attackers** try to eliminate the defenders or plant the bomb and let it detonate before the defenders defuse it.
- **Defenders** try to eliminate the attackers before the bomb is planted, or successfully defuse a planted bomb.
- At the start of each Combat Round, the Bomb appears at the map-authored BombSpawnPoint. No Player is preselected as carrier.
- Any living, connected Attacker can automatically pick up the Bomb by entering its pickup area. Defenders cannot carry it.
- The carried Bomb appears as an entry in the same Player Inventory as firearms; G drops it only while the Bomb entry is selected. Planting needs no slot switch: the current Attacker carrier holds E inside a valid Bomb Site while either slot is selected. Throw physics and weapon dropping remain outside the first Bomb slice.
- Players buy weapons before the round begins using money earned across the match.
- The initial weapon groups are pistol, dagger, light rifle, heavy rifle, and sniper. Their detailed handling and balance are intentionally deferred. The economy follows a CS:GO-style reward model: round-result rewards, a loss-streak bonus, individual kill rewards that may vary by weapon, and objective rewards for planting/defusing.
- Losing a round does not directly remove a player's existing money; the losing side receives a smaller round payout, with the loss bonus increasing across consecutive losses.
- A round has a buy phase, active combat, and—if the bomb is planted—a bomb-resolution phase.

Round resolution:
- If all attackers are eliminated before the bomb is planted, defenders win.
- If all defenders are eliminated before the bomb is planted, attackers win.
- If both teams are eliminated before the bomb is planted, the Round is a draw.
- Once planted, if no Defender can continue, Attackers win immediately. If at least one Defender can continue, eliminating all Attackers alone does not end the Round; the objective remains active.
- Attackers win if the bomb detonates before a successful defuse.
- Defenders win if they successfully defuse the bomb.

The Bomb Site is map-authored. Planting requires the living, connected Attacker carrier to hold E while stationary inside a valid site; the selected equipment slot does not matter. Configurable defaults are 3 seconds to plant, 5 seconds to defuse and 40 seconds for the fuse. Defuse requires a living, connected Defender inside the planted Bomb's defuse area; release, leaving range, death or disconnect resets progress. Bomb is an entry in the shared Player Inventory, and G drops it only while that entry is selected. Buy-economy tuning and weapon drop/throw rules remain open.

## Inspiration and boundaries

Counter-Strike is a reference for tactical structure and combat tension, not a requirement to reproduce every system or asset.

Potential reference areas:
- Team-based competitive encounters.
- Round-based match flow.
- Weapon identity and tactical shooting.
- Map control, sightlines, cover and positioning.
- Economy and equipment decisions.
- Objective-driven victory conditions.

Do not assume full Counter-Strike feature parity. Select features by whether they help prove the core 2D combat experience.

## Prototype objective

The prototype should answer one central question:

**Can a small 2D arena produce readable, tense and skill-driven tactical encounters that are fun to play repeatedly?**

A first playable slice should be small enough to build and test quickly, but complete enough to evaluate the intended player experience. It should not become a collection of disconnected movement, weapon or networking demos.

Candidate ingredients for that slice:
- A compact top-down arena with obstacles that block visibility.
- Four circular players with clear friendly/opponent colors.
- Player movement and aiming.
- A pre-round buy phase with a small weapon selection.
- Firing, ammunition, reloading, hit/damage and elimination feedback.
- A bomb plant, countdown, defuse and round-resolution loop.
- Online play for four human players.
- A clear round start and end condition.

These are candidate ingredients, not yet an approved implementation scope. The first playable slice is expected to exercise online multiplayer, not only local combat.

A small local prototype increment can still validate movement and basic combat before networking. It is an intermediate test step only and does not replace the intended online first playable slice.

## Candidate implementation sequence

The smallest useful first playable slice should prove a complete 2v2 bomb-objective encounter:

1. Build one compact top-down arena with four circular players, two friendly/opponent color roles and basic movement.
2. Add aiming and a small pre-round buy phase with a limited weapon selection.
3. Add firing, ammunition, reloading, hit detection and elimination feedback.
4. Add bomb carry/plant, countdown, defuse and the agreed round-resolution rules.
5. Add basic obstacle-based visibility occlusion; keep bullet obstruction as a separate rule.
6. Connect four real players to one online session and verify movement, aiming and combat/objective state synchronization.
7. Add match/round start, side assignment, reset and victory conditions.
8. Export a test build suitable for itch.io and playtest it. A darker map visibility profile can follow.

This sequence is a proposal, not approved implementation scope. Do not move features to Ready until the owner accepts their outcomes and acceptance criteria.


## Current local prototype increment

PR #6 was merged into main. Its local movement/combat increment is part of the implemented baseline, not unmerged work:
- WASD moves relative to player facing.
- Horizontal mouse movement rotates the player and attached camera.
- Escape releases the mouse; clicking captures it again.
- Left mouse fires a basic hitscan pistol while the mouse is captured.
- The test target has 3 HP, takes 1 damage per hit and is removed at zero.
- The visible HP label is temporary debug feedback, not the intended in-match HUD.
- Existing solid arena geometry blocks the shot ray.

This is an intermediate local test increment. It does not implement the intended 2v2 online first playable slice. Implemented does not automatically mean Verified; see docs/FEATURE-CATALOG.md for feature lifecycle.

## Health and post-death information

- Exact player HP should not be displayed during live combat.
- After a player is eliminated, show the damage that player dealt before death.
- The current HP label exists only to debug the local combat prototype and must not be treated as the final HUD.
- The presentation, aggregation scope and display duration of the post-death damage recap remain to be designed.

## Shared equipment capacity

- Every Player has four Inventory slots shared by firearms, the carried Bomb and equipment.
- Each occupied entry consumes one slot. Non-stackable firearms use one slot per runtime instance; duplicate firearm types are allowed.
- Stackable equipment uses one slot per stack, with the per-item maximum authored in its item definition.
- Carrying the Bomb consumes one of the same four slots. Players therefore trade weapon capacity for utility equipment.
- Item type identity and individual carried-instance identity are separate.

## Product principles

1. **Gameplay before infrastructure:** prove the combat and decision loop before investing in production-scale systems.
2. **Readable over realistic:** a 2D player must understand aim direction, threats, cover, hits and outcomes quickly.
3. **Skill expression:** positioning, timing, aim and information should create meaningful decisions.
4. **Small vertical slices:** each increment should be playable and answer a concrete question.
5. **Evidence over assumptions:** use playtests and observable criteria to decide whether a feature works.
6. **Simple until complexity is earned:** avoid speculative architecture, networking layers and content pipelines.

## Scope boundaries

### In exploration
- Exact arena dimensions, movement speed and collision feel.
- Aim model: mouse-directed, movement-relative or another scheme.
- Exact control mapping.
- Buy economy values: starting funds, weapon prices, exact round/kill/objective rewards, loss-bonus progression, money cap and halftime reset behavior. The CS:GO-style reward categories are confirmed; numeric tuning is open.
- Weapon handling, recoil, spread, reload, ADS tuning, hip-fire spread, and equipment depth. Initial weapon groups are confirmed as pistol, dagger, light rifle, heavy rifle, and sniper; detailed stats and balance are deferred.
- Movement speeds, movement-noise levels and hearing ranges.
- Lean controls, weapon offset, slight camera shift, and interaction with cover, visibility, projectile origin and hit detection.
- Weapon drop/throw rules, including eligible weapons, throw behavior and pickup rules. Bomb drop is already defined: G while the Bomb Inventory entry is selected; it has no throw velocity.
- BombSpawnPoint and Bomb Sites are map-authored. The current Bomb defaults are configurable: plant 3 seconds, defuse 5 seconds, fuse 40 seconds and an unplanted Round clock of 100 seconds (Room may override the Round clock).
- Match progression is defined: first to 7 Round wins, side switch after every 3 played Rounds, and continue beyond 12 Rounds if neither Team has reached 7.
- Exact day/night field-of-view angles and vision radii, fog-of-war presentation, and detailed visibility/lighting implementation.
- Online session flow, connection method and networking authority model.
- Browser build vs downloadable desktop build for itch.io.
- Use of Radmin VPN as a temporary virtual-LAN environment for friend playtests. It is not the game's transport layer and does not decide network architecture.

### Not assumed for the first prototype
- Ranked matchmaking, skill rating or competitive seasons.
- Dedicated servers or production-scale matchmaking unless later required.
- Accounts, progression, cosmetics or monetization.
- Dedicated server operations, anti-cheat or production-scale backend.
- Large weapon roster or many maps.
- Full Counter-Strike feature parity.

## Success signals

The prototype should eventually be evaluated through play, not feature count:
- Players can understand where they are aiming and what hit them.
- Positioning and timing can change the outcome of an encounter.
- The buy phase creates meaningful but understandable equipment choices.
- The bomb objective creates tension beyond simply eliminating opponents.
- A complete round has a clear beginning, stakes and conclusion.
- Players want to replay and improve rather than merely inspect the mechanics.

Specific metrics and acceptance thresholds will be defined after the first playable scope is agreed.

## Open product decisions

These decisions materially affect the first slice and must not be silently assumed:

1. **Combat controls:** movement, Fire, Inventory selection and Bomb interactions are set for the first increment: 1–4 selects the Inventory entry, mouse wheel cycles, E plants/defuses regardless of selection, and G drops only the selected Bomb entry. ADS, leaning, weapon drop/throw, purchase and reload controls remain open.
2. **Combat feel:** what movement speeds and sound/hearing ranges should apply to fast/slow movement; how much should ADS slow movement and improve accuracy; what hip-fire spread, weapon behavior and time-to-kill should the first weapon use?
3. **Buy economy values:** what starting budget, weapon prices, round rewards, kill rewards, objective rewards and loss-bonus progression should be used?
4. **Weapon drops:** should non-Bomb weapons be droppable or throwable, and how should those items be picked up?
5. **Visibility tuning and presentation:** what field-of-view angles and vision radii should apply by map lighting profile, and how should unseen areas be displayed?
6. **Connection flow:** how should players join a session (for example, room code, lobby browser or direct invite)?
7. **itch.io delivery:** browser build or downloadable desktop build first?

Record accepted answers in this document or a decision record, then update the feature catalog and relevant Issues.
