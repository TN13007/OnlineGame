# Exploratory 2v2 Balance Simulation

**Status:** exploratory design evidence, not playtest validation.  
**Baseline source of truth:** [Issue #85](https://github.com/TN13007/OnlineGame/issues/85).  
**Runner:** `tools/simulate_match_balance.py`.

## Purpose

Compare simple purchase policies under the owner-approved v1 economy, HP, weapon damage/cadence and directional Armor rules. The model is intended to reveal obvious economic dominance and snowball risks before gameplay implementation. It does not predict human win rates or prove that a particular balance is fun.

## Approved combat values used

- Player HP: 100.
- Armor: 40 durability per equipped direction; absorbs 50% of damage assigned to that direction, limited by remaining durability.
- Pistol: 20 damage / 0.24 s firing interval.
- Light Rifle: 20 / 0.16 s.
- Heavy Rifle: 30 / 0.20 s.
- Sniper: 50 / 1.00 s.
- Armor is separate from the four shared Inventory slots. Survivors retain remaining Armor across Rounds; eliminated Players lose Armor and firearms, then receive a free Pistol in the next Prepare.
- Starting wallet: $800. Team payouts and kill rewards match Issue #85.

## Reproduction

Run from the repository root with Python 3.12+ or another compatible Python 3 version. No third-party package is required.

```bash
python -m unittest discover -s tests -v

python tools/simulate_match_balance.py \
  --matches-per-pair 100 \
  --armor-prices 300,500,700 \
  --seed 20261229 \
  --output /tmp/balance-300-700.json

python tools/simulate_match_balance.py \
  --matches-per-pair 100 \
  --armor-prices 500,1000,1500 \
  --seed 20261230 \
  --output /tmp/balance-500-1500.json
```

Each run evaluates 7 purchase policies against all 7 opposing policies, with 100 matches for every ordered matchup and each hypothetical Armor price: 7 × 7 × 100 × 3 = **14,700 matches per run**. The two runs therefore covered **29,400 simulated matches**; the $500 scenario was repeated with a second seed. The script emits a JSON matrix and a 95% Wilson interval for each ordered matchup. Each simulated Round has a 35-second elimination timeout and each Match has a 40-Round safety cap; both are simulator-only guards, not approved game rules. No match hit the 40-Round safety cap in these runs.

## Policies compared

| Policy | Purchase behavior |
|---|---|
| Pistol save | Never buys; keeps cash |
| Light Rifle | Buys one Light Rifle when affordable |
| Heavy Rifle | Buys one Heavy Rifle when affordable |
| Save Sniper | Saves until Sniper is affordable |
| Front guard | Buys front Armor first, then Light Rifle |
| Armor first | Buys all affordable Armor directions first, then Light Rifle |
| Hybrid | Buys Light Rifle first, then all affordable Armor directions |

Both Players on a Team use the same policy. The model allows buying several Armor directions in one Prepare phase. Armor price is a hypothetical price **per direction**, not an approved shop price.

### Explicit hit-model assumptions

These values are synthetic calibration inputs, not measured accuracy:

| Encounter band | Probability | Pistol hit chance | Light Rifle | Heavy Rifle | Sniper |
|---|---:|---:|---:|---:|---:|
| Close | 35% | 62% | 52% | 55% | 20% |
| Mid | 45% | 45% | 52% | 50% | 38% |
| Long | 20% | 25% | 40% | 48% | 62% |

Hit direction is sampled as front 55%, left 20%, right 20%, back 5%. These assumptions strongly affect the value of front-only versus multi-direction Armor.

## Results

The table shows each policy's average Team A win rate against the seven-policy pool, weighting each opposing policy equally. It is a relative policy-pool score, not a prediction of real player win rate. The $500 column averages two independent 100-match-per-matchup runs.

| Hypothetical Armor price per direction | Pistol save | Light Rifle | Heavy Rifle | Save Sniper | Front guard | Armor first | Hybrid |
|---:|---:|---:|---:|---:|---:|---:|---:|
| $300 | 28.9% | 36.4% | 36.7% | 28.6% | 59.7% | 75.6% | **81.0%** |
| $500 | 26.4% | 38.1% | 37.2% | 29.4% | 64.5% | 75.2% | **76.2%** |
| $700 | 26.0% | 36.9% | 37.1% | 29.7% | 62.0% | 73.7% | **76.7%** |
| $1,000 | 31.1% | 40.7% | 43.9% | 30.0% | 61.9% | 69.4% | **74.6%** |
| $1,500 | 30.9% | 41.3% | 41.1% | 30.7% | 63.0% | 71.0% | **71.4%** |

### Main observations

1. **Armor-heavy buying dominates this model.** Hybrid and Armor-first rank above firearm-only policies at every tested price. Raising the hypothetical price from $300 to $1,500 reduces the gap, but does not remove it.
2. **Durability persistence creates a compounding investment.** Survivors retain Armor, so a piece bought once can protect across later Rounds until its durability is consumed. A winning Team also receives more cash than a losing Team, allowing it to buy more protection and potentially extend its lead.
3. **The model shows a snowball warning.** In mirror matchups, Armor-first/Hybrid had high blowout rates (roughly 80–88% in the tested seeds) and low comeback rates after the sixth Round (roughly 13–21%). Pistol-save/Sniper-save had much lower blowout rates and higher comeback rates. These figures are sensitive to the model's assumptions and are not evidence of actual human match outcomes.
4. **The Sniper result is not conclusive.** Its policy saves for a $4,500 weapon, and the model does not represent real map sightlines, movement, cover or range control. Do not rebalance Sniper from this model alone.
5. Mirror matchups were broadly near 50/50; their 100-match Wilson intervals are wide. The policy-pool averages are useful for identifying large gaps, not fine-tuning small differences.

## Directional Armor sensitivity

A separate damage-soak experiment ran 100,000 trials per combination (three hit-direction distributions × three Armor loadouts), using 20-damage hits, 100 HP, 40 durability per equipped direction and 50% absorption. It measured average incoming damage required to eliminate a Player under three assumed hit-direction distributions:

| Hit-direction assumption | No Armor | Front only | All four directions |
|---|---:|---:|---:|
| Mostly frontal (85% front) | 100 | 139.9 | 155.8 |
| Current model (55% front, 20% each side, 5% back) | 100 | 134.6 | 182.0 |
| Frequently flanked (35% front, 27.5% each side, 10% back) | 100 | 124.7 | 192.9 |

This demonstrates why the unresolved hit-sector distribution matters: extra side/back pieces provide much more value when Players are frequently flanked. These values are synthetic damage-soak outcomes, not effective-HP guarantees in the real game.

## Theoretical consecutive-hit TTK

Using `(shots to kill - 1) × firing interval`, with no misses, reloads, movement or latency:

| Weapon | No Armor | Same-direction Armor |
|---|---:|---:|
| Pistol | 5 shots / 0.96 s | 7 shots / 1.44 s |
| Light Rifle | 5 / 0.64 s | 7 / 0.96 s |
| Heavy Rifle | 4 / 0.60 s | 5 / 0.80 s |
| Sniper | 2 / 1.00 s | 3 / 2.00 s |

Heavy Rifle's armored count is five: the first two hits absorb 15 Armor each; the third absorbs the remaining 10 and applies 20 to HP; the fourth and fifth hits apply full damage. These are deterministic calculations, not measured combat times. Actual time-to-death will depend on misses, movement, hit direction, visibility, server timing and feedback.

## Player-experience research

The Battlefield 6 design team describes TTK as a core pacing variable and notes that damage feedback, visibility and networking affect how fast death feels. It warns that broad TTK increases can create a bullet-sponge experience and weaken weapon satisfaction. Its published 200–300 ms close-quarters automatic-weapon benchmark belongs to Battlefield 6's scale and should not be copied directly into this 2D tactical prototype.

- [Battlefield 6 – Community Update: TTK, damage feedback and combat clarity](https://www.ea.com/games/battlefield/battlefield-6/news/battlefield-6-community-update-ongoing-quality-of-life-improvements)
- [Battlefield Combat – Gunplay: TTK benchmark and weapon trade-offs](https://www.ea.com/games/battlefield/battlefield-6/news/bf-combat-gunplay)

The practical lesson is to preserve clear hit confirmation, incoming-damage direction, Armor-hit/break feedback and responsive audio/visual cues. Do not increase HP or Armor just to make fights longer.

## Model limitations

This is not a full Bomb-mode simulation. It currently excludes:

- Bomb plant, defuse, fuse/explosion, objective wins and Attacker/Defender roles.
- Map geometry, line of sight, movement, cover, flanking and real aim/facing vectors.
- Human aim skill, communication, decision-making and subjective enjoyment.
- Hit probability and hit-sector weights are assumptions, not derived from the current spread code or match telemetry.
- Recoil, ammunition/reload, utility, Dagger melee, latency and Host/Client timing.
- Forfeit/disconnect, wallet caps, Armor replacement/repair and side switching every three Rounds.

The strategy agents are intentionally simple and deterministic apart from combat randomness. The model assumes no free starting Armor because that choice is not approved. It assumes a living Player can automatically loot one better dropped firearm when a shared slot is free; this is only a simplification of the pickup rules.

## Current recommendation

Do not change the approved HP, weapon damage or firing intervals from these results. The first issue to investigate is Armor's economic strength: four-direction coverage, price per piece, how many directions can be purchased in one Prepare, and how hit directions are distributed in actual encounters. Keep the price unapproved until the model includes Bomb objectives and a defensible hit-direction model, then compare the result with human playtests.

No runtime gameplay code or weapon Resources are changed by this simulation task.
