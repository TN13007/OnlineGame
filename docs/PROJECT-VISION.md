# Project Vision — OnlineGame

- **Status:** Draft — core economy/equipment rules owner-approved; implementation and remaining balance tuning are in progress
- **Owner:** Project owner
- **Last updated:** 2026-12-29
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

Every Player starts a Match with two default items in the same four-slot Inventory:

1. **Pistol:** a free-issued semi-automatic firearm and the ranged fallback.
2. **Dagger:** a free-issued close-range melee fallback. It is permanent, cannot be dropped or lost on death, and occupies one Inventory slot.

The Pistol and Dagger each consume one shared Inventory slot. A Player who survives a Round keeps their carried firearms; a Player eliminated during a Round drops every carried firearm, including a previously looted firearm. At the next Prepare, an eliminated Player is issued a free Pistol and retains their Dagger. A surviving Player is not forced to replace their existing firearm with a Pistol.

The intended firearm roster is Pistol, Dagger, Light Rifle, Heavy Rifle and Sniper. Dagger requires a genuine Host-authoritative melee path; it must not be represented as a long hitscan shot. Light Rifle is automatic while Fire is held. Pistol and Sniper fire once per press. The approved v1 damage/firing intervals are: Pistol 20 / 0.24 s; Light Rifle 20 / 0.16 s; Heavy Rifle 30 / 0.20 s; Sniper 50 / 1.00 s. Remaining handling, range, spread and recoil behavior still require implementation and playtesting.

Inventory owns item membership and selected-item identity; weapon scenes own their runtime firing behavior. The carried Bomb is another Inventory entry, added and removed only from the Host-authoritative Bomb objective snapshot. It is not a separate equipment slot or a second Bomb ownership authority.

- Keys 1–4 select the corresponding current Inventory entry; the mouse wheel cycles through carried entries.
- Fire uses the selected usable firearm. Dagger uses its melee interaction when selected.
- G drops the Bomb only when its Inventory entry is selected.
- E plant/defuse behavior is independent of selected Inventory entry. Changing items does not interrupt planting.
- Ammunition, magazine, reserve ammo and reload are not implemented; the HUD must not invent ammo values.

**Integrated-code boundary:** at the `main` baseline recorded in this document, the existing Player scene still starts with Pistol, Light Rifle and Sniper. The Pistol + Dagger starting loadout, death-drop/retention loop and melee Dagger are approved product rules, but are not yet implemented. Do not treat this Vision update as evidence that runtime behavior has changed.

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

The Bomb Site is map-authored. Planting requires the living, connected Attacker carrier to hold E while stationary inside a valid site; the selected equipment slot does not matter. Configurable defaults are 3 seconds to plant, 5 seconds to defuse and 40 seconds for the fuse. Defuse requires a living, connected Defender inside the planted Bomb's defuse area; release, leaving range, death or disconnect resets progress. Bomb is an entry in the shared Player Inventory, and G drops it only while that entry is selected. Core economy and death-drop/looting rules are recorded in the approved section below; maximum wallet balance and Armor/utility tuning remain open, as do voluntary firearm drop/throw controls.

## Approved economy and between-Round equipment rules (2026-12-27)

The owner approved the following core rules. Their implementation is tracked by Epic #74 and Issues #85–#93. Values explicitly marked TBD are not approved for implementation tuning and must not be guessed.

### Match wallet and rewards

- Each MatchPlayer has an independent wallet keyed by stable MatchPlayerId, not PeerId or Avatar instance.
- Starting cash is **$800**.
- Cash persists through Rounds, death, Avatar reset and valid reconnect within the same Match. A new Match starts a new wallet; there is no account/save persistence.
- Death and losing a Round do not remove existing cash. The maximum wallet balance is **TBD**.
- Team result rewards are credited individually to participating MatchPlayers using the following table:

| Team Round result | Cash reward per Player |
|---|---:|
| Win | $3,000 |
| First consecutive loss | $1,900 |
| Second consecutive loss | $2,400 |
| Third and later consecutive loss | $2,900 |
| Draw | $2,000 |

- Consecutive losses are tracked per Team. A Team win resets its loss streak. A draw neither increments nor resets the streak.
- Individual rewards are credited to the responsible MatchPlayer:

| Action | Cash reward |
|---|---:|
| Kill with Pistol | $300 |
| Kill with Dagger | $600 |
| Kill with Light Rifle | $300 |
| Kill with Heavy Rifle | $300 |
| Kill with Sniper | $100 |
| Successful Bomb plant | $300 |
| Successful Bomb defuse | $300 |

- Weapon-dependent kill reward uses the Host-resolved weapon definition, including a firearm looted from the opposing Team. Plant/defuse rewards belong to the Player who completed that action.
- Each committed Round is settled at most once. Client claims, duplicate events and late events cannot create rewards or alter the authoritative RoundResult.
- Whether forfeited/disconnected non-participants receive the Team payout remains to be explicitly defined. No assist, survival or MVP reward is included in this ruleset.

### Prepare shop and accepted prices

- The existing Prepare phase is the buy window (20 seconds by default). Do not add a separate global Buy phase for the shop.
- Purchases close when Combat begins. The first version is buy-only: no selling or refunds.
- The Host validates Match/Player eligibility, active phase, item definition, authoritative price, wallet balance and Inventory capacity. A rejected purchase changes neither cash nor Inventory.
- Accepted initial prices:

| Item | Price |
|---|---:|
| Light Rifle | $2,700 |
| Heavy Rifle | $3,300 |
| Sniper | $4,500 |
| HE grenade | $300 |
| Flashbang | $200 |
| Smoke grenade | $300 |
| Pistol fallback | Free issue |
| Dagger fallback | Free issue |
| Directional Armor | TBD |

### Directional Armor and combat baseline

- Maximum Player HP is **100**.
- Armor is a separate defensive system, not an Inventory item; it does not consume one of the four shared Inventory slots.
- A Player may equip independent Armor pieces in front, back, left and right directions relative to the Player's local facing axes. Each equipped direction has **40 durability**.
- Armor absorbs **50%** of incoming damage assigned to that direction, limited by that direction's remaining durability. Only the hit direction loses durability; any damage not absorbed is applied to HP. An empty/broken direction provides no absorption.
- No headshot multiplier or armor penetration is included in v1.
- Armor follows the Player root transform and inherits its existing aim-driven rotation; it must not own or replicate a separate aim rotation.
- A Player who survives keeps remaining Armor into the next Round. An eliminated Player loses all Armor; it is destroyed and cannot be looted.
- Armor price, exact directional hit-sector boundaries, initial equipped directions and replacement behavior remain **TBD**. It is not purchasable until the required purchase/equip decisions are approved.

### Firearm death drops and looting

- On elimination, every firearm carried by that Player drops into the world. This includes the default Pistol, purchased firearms and firearms previously looted from the opposing Team.
- The Dagger is the permanent melee fallback and never drops.
- Any eligible living Player may pick up a dropped firearm, regardless of which Team originally owned it. Pickup adds the exact firearm instance; it never silently replaces another Inventory entry.
- If the looter survives the Round, that same firearm instance (same InstanceId) remains in their Inventory across the Round boundary. If the looter is later eliminated, the firearm drops again.
- Firearms still on the ground are removed at Round end. The next Prepare does not recreate ground weapons.
- An eliminated Player receives a free Pistol at the next Prepare; a surviving Player keeps their existing firearm loadout.
- Voluntary/manual firearm drop controls, throwing physics and range are not included in this approval.

### Utility retention and shared capacity

- HE, Flashbang and Smoke are the initial utility set. Utility is stackable; a successful use consumes exactly one unit.
- Unused utility remains in Inventory when its owner is eliminated and persists into later Rounds. Death does not remove stored utility.
- Each Inventory entry consumes one of four shared slots. A utility stack consumes one slot up to its authored MaxStack. Exact MaxStack and grenade fuse, throw, range, radius, duration and effect tuning remain **TBD**.
- The objective Bomb consumes one of the same four slots. If a Player's Inventory is full, Bomb pickup is rejected using the existing Bomb contract; the Player must intentionally free capacity. The system must not silently discard or replace another carried item.
- Pistol and Dagger each occupy one slot. Firearms occupy one slot per instance. Light Armor occupies no Inventory slot.
- BombEntity remains the only owner of objective Bomb carrier and state transitions; RoundController owns its child BombMode, Combat clock and Round outcome. These economy/equipment rules do not change Bomb plant, defuse, fuse, Round outcome ordering or Match scoring.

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

- Every Player has four Inventory slots shared by firearms, the carried Bomb and utility equipment.
- Starting Pistol and Dagger each consume one slot. Every non-stackable firearm instance consumes one slot; duplicate firearm types are allowed.
- Each stackable utility stack consumes one slot up to its authored MaxStack.
- The carried objective Bomb consumes one of the same four slots. If there is no free slot, pickup is rejected; the game does not silently remove another item.
- Light Armor is a separate Armor pool and consumes no Inventory slot.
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
- Remaining economy tuning: maximum wallet balance and eligibility/payout behavior for forfeited Players. Starting cash ($800), team result rewards, loss-streak progression and individual kill/plant/defuse rewards are approved.
- Weapon handling, recoil, spread, reload, ADS tuning, hip-fire spread, and equipment depth. Initial weapon groups are confirmed as pistol, dagger, light rifle, heavy rifle, and sniper; detailed stats and balance are deferred.
- Movement speeds, movement-noise levels and hearing ranges.
- Lean controls, weapon offset, slight camera shift, and interaction with cover, visibility, projectile origin and hit detection.
- Voluntary/manual firearm drop controls and throwing physics/range remain open. Death-drop of every firearm, cross-Team firearm pickup, survival retention by the same InstanceId and Round-end cleanup are approved. Bomb drop is already defined: G while the Bomb Inventory entry is selected; it has no throw velocity.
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

1. **Combat controls:** 1–4 selects an Inventory entry, the mouse wheel cycles, E plants/defuses regardless of selection, and G drops only the selected Bomb entry. ADS, leaning, voluntary firearm drop/throw and reload controls remain open.
2. **Combat feel:** movement speeds and sound/hearing ranges; ADS movement/accuracy trade-off; hip-fire spread, detailed weapon handling and time-to-kill.
3. **Remaining economy/equipment tuning:** maximum wallet balance; directional Armor price, hit-sector boundaries and replacement behavior; utility MaxStack and grenade fuse/throw/range/radius/duration/effect values. Forfeited Players receive no subsequent Team payout.
4. **Weapon handling:** remaining range/spread/recoil/handling, Dagger melee reach/cooldown and each weapon's drawback. Damage and firing intervals are already approved in the v1 baseline.
5. **Team roles:** which Match Team A/B receives Attacker/Defender roles. Physical spawn-side rotation does not define this mapping.
6. **Visibility tuning and presentation:** field-of-view angles and vision radii per map lighting profile and unseen-area presentation.
7. **Connection flow:** room code, lobby browser or direct invite.
8. **itch.io delivery:** browser build or downloadable desktop build first.

Record accepted answers in this document or a decision record, then update the feature catalog and relevant Issues.
