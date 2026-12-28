import importlib.util
import random
import sys
import unittest
from pathlib import Path

SCRIPT = Path(__file__).resolve().parents[1] / "tools" / "simulate_match_balance.py"
SPEC = importlib.util.spec_from_file_location("simulate_match_balance", SCRIPT)
SIM = importlib.util.module_from_spec(SPEC)
assert SPEC and SPEC.loader
sys.modules[SPEC.name] = SIM
SPEC.loader.exec_module(SIM)

class SimulationTests(unittest.TestCase):
    def test_armor_absorbs_half(self):
        p = SIM.Player(0, "hybrid", armor={"front":40.0})
        old = SIM.SECTORS
        try:
            SIM.SECTORS = (("front",1.0),)
            hp, blocked = SIM.damage(p,30,random.Random(1))
        finally:
            SIM.SECTORS = old
        self.assertEqual((hp,blocked,p.armor["front"]),(15.0,15.0,25.0))

    def test_armor_overflow_reaches_hp(self):
        p = SIM.Player(0,"hybrid",armor={"front":10.0})
        old = SIM.SECTORS
        try:
            SIM.SECTORS = (("front",1.0),)
            hp, blocked = SIM.damage(p,30,random.Random(2))
        finally:
            SIM.SECTORS = old
        self.assertEqual((hp,blocked,p.armor["front"]),(20.0,10.0,0.0))

    def test_directions_are_independent(self):
        p = SIM.Player(0,"hybrid",armor={"front":0.0,"left":40.0})
        old = SIM.SECTORS
        try:
            SIM.SECTORS = (("front",1.0),)
            hp, blocked = SIM.damage(p,20,random.Random(3))
        finally:
            SIM.SECTORS = old
        self.assertEqual((hp,blocked,p.armor["left"]),(20.0,0.0,40.0))

    def test_death_reset_and_survivor_retention(self):
        ps=[SIM.Player(0,"hybrid",guns=[],armor={}),
            SIM.Player(0,"hybrid",guns=["pistol","light_rifle"],armor={"front":10}),
            SIM.Player(1,"hybrid"),SIM.Player(1,"hybrid")]
        ps[0].alive=False
        SIM.prepare(ps)
        self.assertEqual(ps[0].guns,["pistol"])
        self.assertEqual(ps[0].armor,{})
        self.assertEqual(ps[1].guns,["pistol","light_rifle"])
        self.assertEqual(ps[1].armor,{"front":10})

    def test_inventory_capacity(self):
        p=SIM.Player(0,"hybrid",cash=20000)
        for _ in range(4): SIM.buy(p,300)
        self.assertLessEqual(p.slots,4)

    def test_derived_ttk_values(self):
        self.assertEqual(SIM.shots_to_kill(20, 40), 7)
        self.assertEqual(SIM.shots_to_kill(30, 40), 5)
        self.assertEqual(SIM.shots_to_kill(50, 40), 3)
        self.assertAlmostEqual(SIM.theoretical_ttk(30, .20, 40), .80)

    def test_sniper_long_range_assumption(self):
        self.assertEqual(max(SIM.HIT["long"],key=SIM.HIT["long"].get),"sniper")

    def test_seed_and_first_to_seven(self):
        a=SIM.match("light_rifle","armor_first",500,random.Random(42))
        b=SIM.match("light_rifle","armor_first",500,random.Random(42))
        self.assertEqual(a,b)
        self.assertLessEqual(a.rounds,40)
        self.assertIn(7,a.score)

if __name__=="__main__": unittest.main()
