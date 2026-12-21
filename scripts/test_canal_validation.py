import csv
import unittest
from pathlib import Path
from tempfile import TemporaryDirectory

import canal_validation as canal


class CanalComparisonTests(unittest.TestCase):
    def test_load_checks_mobile_fire_by_seat_and_damage_at_impact_against_the_replay(self):
        with TemporaryDirectory() as directory:
            path = Path(directory)
            (path / "candidate.csv").write_text(
                "born,0,0,10,other,101\nborn,0,1,11,mobile,111\nborn,0,2,12,mobile,113\n"
                "born,0,4,14,building,107\nloss,600,1,11\nborn,601,6,16,mobile,102\n")
            (path / "shots.csv").write_text(
                "tick,seat,kind,shot,id,damage,fired,team\n"
                "600,1,Launch,1,11,0,600,0\n"
                "601,1,Hit,1,11,70.1,600,0\n"
                "601,1,Hit,1,11,0.2,600,0\n"
                "601,6,Launch,2,16,0,601,1\n"
                "602,6,Intercepted,2,16,40,601,1\n"
                "700,0,Launch,3,10,0,700,0\n"
                "702,0,Hit,3,10,20,700,0\n"
                "750,4,Launch,4,14,0,750,1\n"
                "752,4,Hit,4,14,30,750,1\n"
                "950,2,Launch,5,12,0,950,0\n"
                "951,2,Hit,5,12,0,950,0\n"
                "1200,2,Launch,6,12,0,1200,0\n")
            load = dict(InitialMobile=2250, InitialCombatMobile=2244, Samples=600,
                        MinMobile=2100, MeanMobile=2150, MaxMobile=2200, Qualified=False,
                        ShootersBySeat=[0, 0, 1, 0, 0, 0, 1, 0],
                        Alpha=dict(DistinctShooters=1, Shots=2, Hits=2, Damage=70.29999847710133,
                                   ShieldDamage=0, MaxSilentTicks=349, MaxNoDamageTicks=599, Sustained=False),
                        Bravo=dict(DistinctShooters=1, Shots=1, Hits=0, Damage=0,
                                   ShieldDamage=40, MaxSilentTicks=599, MaxNoDamageTicks=600, Sustained=False))
            self.assertFalse(canal.audit_load(load, path))
            # 席位互换仍能对上全队总数，把护盾拦截错算为扣血也不改变此次负载判定。
            with self.assertRaises(ValueError):
                canal.audit_load(dict(load, ShootersBySeat=[0, 1, 0, 0, 0, 0, 1, 0]), path)
            for field, wrong in dict(Shots=2, Hits=1, Damage=40, ShieldDamage=0,
                                     MaxSilentTicks=598, MaxNoDamageTicks=598).items():
                with self.subTest(field=field), self.assertRaisesRegex(ValueError, field):
                    canal.audit_load(dict(load, Bravo={**load["Bravo"], field: wrong}), path)

    def test_a_gap_of_150_ticks_breaks_sustained_fire_even_across_sampling_boundaries(self):
        with TemporaryDirectory() as directory:
            path = Path(directory)
            with (path / "candidate.csv").open("w") as roster, (path / "shots.csv").open("w") as events:
                events.write("tick,seat,kind,shot,id,damage,fired,team\n")
                for seat, team in ((0, 0), (4, 1)):
                    for n in range(1, 51):
                        source = 100 * team + n
                        roster.write(f"born,0,{seat},{source},mobile,111\n")
                        events.write(f"601,{seat},Launch,{source},{source},0,601,{team}\n")
                    events.write(f"601,{seat},Hit,{source},{source},10,601,{team}\n")
                for tick in (751, 901, 1051):
                    for seat, team, source in ((0, 0, 50), (4, 1, 150)):
                        shot = tick + team
                        events.write(f"{tick},{seat},Launch,{shot},{source},0,{tick},{team}\n")
                        events.write(f"{tick},{seat},Hit,{shot},{source},10,{tick},{team}\n")
            detail = dict(DistinctShooters=50, Shots=53, Hits=4, Damage=40, ShieldDamage=0,
                          MaxSilentTicks=149, MaxNoDamageTicks=149, Sustained=True)
            load = dict(InitialMobile=2250, InitialCombatMobile=2244, Samples=600,
                        MinMobile=1900, MeanMobile=2000, MaxMobile=2200, Qualified=True,
                        ShootersBySeat=[50, 0, 0, 0, 50, 0, 0, 0], Alpha=detail, Bravo=detail)
            self.assertTrue(canal.audit_load(load, path))
            events = path / "shots.csv"
            events.write_text(events.read_text().replace("751,4,", "752,4,").replace(",751,1\n", ",752,1\n"))
            with self.assertRaisesRegex(ValueError, "MaxSilentTicks"):
                canal.audit_load(load, path)
            bravo = dict(detail, MaxSilentTicks=150, MaxNoDamageTicks=150, Sustained=False)
            self.assertFalse(canal.audit_load(dict(load, Bravo=bravo, Qualified=False), path))

    def test_only_elapsed_is_exempt_and_first_difference_keeps_both_command_windows(self):
        with TemporaryDirectory() as directory:
            out = Path(directory)
            a, b = out / "reference", out / "optimized"
            for folder, elapsed in ((a, "0.1"), (b, "0.4")):
                folder.mkdir()
                (folder / "watch.csv").write_text("tick,seat,shooters,elapsed\n300,2,5," + elapsed + "\n")
                (folder / "actions.csv").write_text("tick,seat,team,event\n" + "".join(
                    f"{t},1,0,ObjectiveAssigned\n" for t in (9, 10, 100, 190, 191)) +
                    "200,1,0,DepositDiscovered\n")
                (folder / "account.csv").write_text("tick,seat,storedMass\n100,1,12\n101,1,13\n")
            self.assertIsNone(canal.compare_tables(a, b))
            (b / "watch.csv").write_text("tick,seat,shooters,elapsed\n300,2,4,0.2\n")
            self.assertEqual(canal.compare_tables(a, b).tick, 300)
            (b / "account.csv").write_text("tick,seat,storedMass\n100,1,11\n101,1,14\n")
            difference = canal.compare_tables(a, b)
            self.assertEqual((difference.table, difference.tick), ("account.csv", 100))
            canal.save_difference(out, difference)
            for name in ("left", "right"):
                with (out / f"{name}Commands.csv").open() as f:
                    self.assertEqual([int(row["tick"]) for row in csv.DictReader(f)], [10, 100, 190])

    def test_missing_table_or_truncated_tick_stream_is_not_equal(self):
        with TemporaryDirectory() as directory:
            root = Path(directory)
            a, b = root / "a", root / "b"
            a.mkdir()
            b.mkdir()
            (a / "states.csv").write_text("Tick,Match\n0,x\n1,y\n")
            self.assertIsNotNone(canal.compare_tables(a, b))
            (b / "states.csv").write_text("Tick,Match\n0,x\n")
            self.assertEqual(canal.compare_tables(a, b).tick, 1)
