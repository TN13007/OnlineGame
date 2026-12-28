#!/usr/bin/env python3
"""Exploratory 2v2 economy/combat Monte Carlo. Standard library only.

Not a Godot gameplay test: hit chances, hit sectors, target selection and
auto-looting are explicit assumptions, not measured player telemetry.
"""
import argparse, json, random, statistics
from dataclasses import dataclass, field
from pathlib import Path

WEAPONS = {
    "pistol": (20, .24, 0, 300),
    "light_rifle": (20, .16, 2700, 300),
    "heavy_rifle": (30, .20, 3300, 300),
    "sniper": (50, 1.00, 4500, 100),
}
HIT = {
    "close": {"pistol": .62, "light_rifle": .52, "heavy_rifle": .55, "sniper": .20},
    "mid": {"pistol": .45, "light_rifle": .52, "heavy_rifle": .50, "sniper": .38},
    "long": {"pistol": .25, "light_rifle": .40, "heavy_rifle": .48, "sniper": .62},
}
RANGES = {"close": .35, "mid": .45, "long": .20}
SECTORS = (("front", .55), ("left", .20), ("right", .20), ("back", .05))
PAYOUT = {"win": 3000, "loss_1": 1900, "loss_2": 2400, "loss_3_plus": 2900, "draw": 2000}
STRATEGIES = ("pistol_save", "light_rifle", "heavy_rifle", "save_sniper", "front_guard", "armor_first", "hybrid")

@dataclass
class Player:
    team: int
    strategy: str
    cash: int = 800
    guns: list = field(default_factory=lambda: ["pistol"])
    armor: dict = field(default_factory=dict)
    hp: float = 100
    alive: bool = True
    kills: int = 0
    shots: int = 0
    hits: int = 0
    purchases: int = 0
    @property
    def slots(self):
        return 1 + len(self.guns)  # Dagger plus firearms; Armor is separate.

@dataclass
class Result:
    winner: object
    score: tuple
    rounds: int
    comeback: bool
    eligible: bool
    capped: bool
    blowout: bool
    kills: int
    shots: int
    hits: int
    absorbed: float
    cash: float
    purchases: int

def value(gun, band):
    damage, interval, _, _ = WEAPONS[gun]
    return damage * HIT[band][gun] / interval

def buy(player, armor_price):
    def gun(name):
        price = WEAPONS[name][2]
        if len(player.guns) < 3 and name not in player.guns and player.cash >= price:
            player.cash -= price
            player.guns.append(name)
            player.purchases += 1
    def plate(direction):
        if direction in player.armor or player.cash < armor_price:
            return False
        player.cash -= armor_price
        player.armor[direction] = 40.0
        player.purchases += 1
        return True
    s = player.strategy
    if s == "pistol_save": return
    if s in ("light_rifle", "heavy_rifle", "save_sniper"):
        gun({"light_rifle":"light_rifle", "heavy_rifle":"heavy_rifle", "save_sniper":"sniper"}[s]); return
    if s == "front_guard":
        plate("front")
        if len(player.guns) == 1: gun("light_rifle")
        return
    if s in ("armor_first", "hybrid"):
        if s == "hybrid" and len(player.guns) == 1: gun("light_rifle")
        for d in ("front", "left", "right", "back"):
            if d not in player.armor and not plate(d): break
        if s == "armor_first" and len(player.guns) == 1: gun("light_rifle")
        return
    raise ValueError(s)


def shots_to_kill(damage, armor_durability=0.0):
    hp = 100.0
    hits = 0
    while hp > 0:
        hits += 1
        absorbed = min(damage * 0.5, armor_durability) if armor_durability > 0 else 0.0
        armor_durability = max(0.0, armor_durability - absorbed)
        hp -= damage - absorbed
    return hits

def theoretical_ttk(damage, interval, armor_durability=0.0):
    return (shots_to_kill(damage, armor_durability) - 1) * interval

def damage(target, amount, rng):
    direction = rng.choices([x[0] for x in SECTORS], weights=[x[1] for x in SECTORS], k=1)[0]
    durability = target.armor.get(direction, 0)
    absorbed = min(amount * .5, durability) if durability > 0 else 0
    if durability > 0: target.armor[direction] = max(0, durability - absorbed)
    hp_damage = amount - absorbed
    target.hp -= hp_damage
    return hp_damage, absorbed

def prepare(players):
    for p in players:
        dead = not p.alive
        p.hp, p.alive = 100, True
        p.kills = p.shots = p.hits = 0
        if dead:
            p.guns = ["pistol"]
            p.armor.clear()

def round_sim(players, rng):
    prepare(players)
    band = rng.choices(list(RANGES), weights=list(RANGES.values()), k=1)[0]
    order = list(range(4)); rng.shuffle(order)
    next_shot = {i: 0.0 for i in order}
    dropped, kills, shots, hits, absorbed = [], 0, 0, 0, 0.0
    now = 0.0
    while now <= 35:
        living = [i for i,p in enumerate(players) if p.alive]
        teams = {players[i].team for i in living}
        if len(teams) <= 1:
            winner = next(iter(teams)) if teams else None
            break
        sid = min(living, key=lambda i: (next_shot[i], order.index(i)))
        now = next_shot[sid]
        if now > 35: break
        shooter = players[sid]
        target = min((players[i] for i in living if players[i].team != shooter.team), key=lambda p: (p.hp, rng.random()))
        weapon = max(shooter.guns, key=lambda g: value(g, band))
        shooter.shots += 1; shots += 1
        if rng.random() < HIT[band][weapon] * rng.uniform(.9, 1.1):
            shooter.hits += 1; hits += 1
            hp_damage, blocked = damage(target, WEAPONS[weapon][0], rng)
            absorbed += blocked
            if target.hp <= 0:
                target.alive = False; shooter.kills += 1; kills += 1
                shooter.cash += WEAPONS[weapon][3]
                dropped.extend(target.guns); target.guns = []; target.armor.clear()
                living_now = [p for p in players if p.alive]; rng.shuffle(living_now)
                for looter in living_now:
                    if dropped and looter.slots < 4:
                        best = max(dropped, key=lambda g: value(g, band))
                        if value(best, band) > max(value(g, band) for g in looter.guns):
                            looter.guns.append(best); dropped.remove(best)
        next_shot[sid] = now + WEAPONS[weapon][1]
    else:
        winner = None
    if now > 35: winner = None
    return winner, kills, shots, hits, absorbed

def match(a, b, armor_price, rng):
    players = [Player(0,a), Player(0,a), Player(1,b), Player(1,b)]
    score, streak = [0,0], [0,0]
    kills = shots = hits = purchases = 0
    absorbed = 0.0
    trailing = None; comeback = eligible = False
    rounds = 0
    while max(score) < 7 and rounds < 40:  # Safety guard; not a game rule.
        rounds += 1
        for p in players: buy(p, armor_price)
        winner, k, sh, hi, ab = round_sim(players, rng)
        kills += k; shots += sh; hits += hi; absorbed += ab
        if rounds == 6 and score[0] != score[1]:
            trailing = 0 if score[0] < score[1] else 1; eligible = True
        if winner is None:
            for p in players: p.cash += PAYOUT["draw"]
            continue
        score[winner] += 1; loser = 1-winner
        streak[winner] = 0; streak[loser] += 1
        loss = "loss_1" if streak[loser] == 1 else "loss_2" if streak[loser] == 2 else "loss_3_plus"
        for p in players: p.cash += PAYOUT["win"] if p.team == winner else PAYOUT[loss]
        if trailing is not None and winner == trailing: comeback = True
    winner = None if max(score) < 7 else (0 if score[0] > score[1] else 1 if score[1] > score[0] else None)
    return Result(winner, tuple(score), rounds, comeback, eligible, max(score)<7,
                  max(score)-min(score)>=5, kills, shots, hits, absorbed,
                  statistics.mean(p.cash for p in players), sum(p.purchases for p in players))

def wilson(wins, n):
    if not n: return [0,0]
    z=1.96; p=wins/n; den=1+z*z/n
    center=(p+z*z/(2*n))/den
    margin=z*(p*(1-p)/n+z*z/(4*n*n))**.5/den
    return [max(0,center-margin), min(1,center+margin)]

def run(n, prices, seed):
    data={"seed":seed,"matches_per_ordered_pair_per_price":n,"strategies":STRATEGIES,
      "assumptions":{"HP":100,"cash":800,"round_timeout_seconds":35,"match_safety_cap_rounds":40,"starting_items":"Pistol + Dagger","Armor": "40 durability/direction, 50% absorption",
        "sector_probabilities":dict(SECTORS),"range_weights":RANGES,"synthetic_hit_probabilities":HIT,
        "payouts":PAYOUT,"Armor prices":prices,"Armor price is hypothetical per direction":True,
        "team policies":"both Players use the same policy","dead Player":"loses guns/Armor, receives free Pistol next Prepare",
        "survivor":"keeps guns and remaining Armor","Inventory":"Dagger + guns share four slots; Armor is separate",
        "looting":"simplified auto-pickup of a better dropped gun if a slot is free"},
      "limitations":["No Bomb plant/defuse/fuse or Attacker/Defender roles","No map geometry, LOS, movement, cover, flanking or real aim/facing",
        "Hit probabilities and sector weights are assumptions, not telemetry","No utility, Dagger melee, recoil, ammo/reload, latency or network timing",
        "No Forfeit, wallet cap, Armor replacement/repair or human game-feel data","No side/role rotation simulation"],
      "results":[]}
    for price in prices:
        matrix=[]
        for a in STRATEGIES:
            row=[]
            for b in STRATEGIES:
                rng=random.Random(seed+price*1009+STRATEGIES.index(a)*97+STRATEGIES.index(b)*7919)
                samples=[match(a,b,price,rng) for _ in range(n)]
                wa=sum(x.winner==0 for x in samples); wb=sum(x.winner==1 for x in samples)
                row.append({"opponent":b,"team_a_win_rate":wa/n,"team_a_win_rate_95pct_wilson":wilson(wa,n),
                  "team_b_win_rate":wb/n,"unresolved_rate":sum(x.winner is None for x in samples)/n,
                  "average_rounds":statistics.mean(x.rounds for x in samples),
                  "comeback_rate_when_eligible":sum(x.comeback for x in samples)/max(1,sum(x.eligible for x in samples)),
                  "blowout_rate":statistics.mean(x.blowout for x in samples),
                  "safety_cap_rate":statistics.mean(x.capped for x in samples),
                  "average_kills":statistics.mean(x.kills for x in samples),
                  "hit_rate":sum(x.hits for x in samples)/max(1,sum(x.shots for x in samples)),
                  "average_armor_absorbed":statistics.mean(x.absorbed for x in samples),
                  "average_ending_cash":statistics.mean(x.cash for x in samples),
                  "average_purchases":statistics.mean(x.purchases for x in samples)})
            matrix.append({"strategy":a,"matchups":row})
        data["results"].append({"hypothetical_armor_price_per_direction":price,"matrix":matrix})
    return data

def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument("--matches-per-pair",type=int,default=100)
    p.add_argument("--armor-prices",default="300,500,700",help="hypothetical; not approved")
    p.add_argument("--seed",type=int,default=20261229)
    p.add_argument("--output",type=Path,default=Path("match-balance-simulation.json"))
    a=p.parse_args()
    if a.matches_per_pair<1: p.error("--matches-per-pair must be positive")
    try: prices=sorted({int(x.strip()) for x in a.armor_prices.split(",") if x.strip()})
    except ValueError: p.error("--armor-prices must be positive comma-separated integers")
    if not prices or any(x<=0 for x in prices): p.error("--armor-prices must be positive")
    result=run(a.matches_per_pair,prices,a.seed)
    a.output.parent.mkdir(parents=True,exist_ok=True)
    a.output.write_text(json.dumps(result,indent=2),encoding="utf-8")
    print(f"Wrote {a.output} ({a.matches_per_pair*len(STRATEGIES)**2*len(prices):,} matches)")
    for block in result["results"]:
        print(f"\nArmor price sensitivity: USD {block['hypothetical_armor_price_per_direction']} per direction (hypothetical)")
        for row in block["matrix"]:
            for m in row["matchups"]:
                print(f"{row['strategy']:<14} vs {m['opponent']:<14} A win {m['team_a_win_rate']:.1%} | "
                      f"rounds {m['average_rounds']:.2f} | hit {m['hit_rate']:.1%} | blowout {m['blowout_rate']:.1%}")
    return 0

if __name__=="__main__": raise SystemExit(main())
