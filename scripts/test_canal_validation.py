import csv
import json
import unittest
from pathlib import Path
from tempfile import TemporaryDirectory

import canal_validation as canal


class CanalComparisonTests(unittest.TestCase):
    def test_exception_before_the_full_command_window_preserves_the_recorded_difference(self):
        with TemporaryDirectory() as directory:
            out = Path(directory)
            root = out / "records/reference"
            for name in ("ordinary", "batch"):
                folder = root / name
                folder.mkdir(parents=True)
                (folder / "actions.csv").write_text("tick,seat,team,event\n30,1,0,RepairOrdered\n")
                (folder / "states.csv").write_text("Tick,Match\n0,x\n")
            # 状态流未完全写盘时，已落盘的分歧标记仍能定位命令。
            (root / "batch/difference.txt").write_text("31")
            (out / "records/error.txt").write_text("early victory")
            with self.assertRaisesRegex(ValueError, "31.*early victory"):
                canal.inspect(out, {"exit": 1}, True)
            for side in ("left", "right"):
                self.assertIn("RepairOrdered", (out / f"{side}Commands.csv").read_text())

    def test_aborted_battle_keeps_the_earliest_shared_evidence_and_both_command_windows(self):
        with TemporaryDirectory() as directory:
            out = Path(directory)
            root = out / "records"
            a, b, c = (root / name for name in ("reference/ordinary", "optimized/ordinary", "optimized/batch"))
            for folder in (a, b, c):
                folder.mkdir(parents=True)
                (folder / "actions.csv").write_text(
                    "tick,seat,team,event\n90,0,0,ObjectiveAssigned\n300,1,0,ProductionOrdered\n")
                (folder / "account.csv").write_text("tick,seat,storedMass\n50,1,12\n")
                if folder != c:
                    (folder / "payments.csv").write_text("tick,seat,order,mass,energy\n3,0,1,3,1\n")
                    (folder / "summary.csv").write_text("seat,tick\n0,1200\n")
                    (folder / "losses.csv").write_text("tick,seat,id,x,y,mass\n700,1,3,2,8,7\n")
            (a / "states.csv").write_text("Tick,Match\n0,x\n100,x\n400,x\n1200,x\n")
            (b / "states.csv").write_text("Tick,Match\n0,x\n100,y\n400,x\n1200,x\n")
            (c / "states.csv").write_text("Tick,Match\n0,x\n100,y\n400,z\n")
            (c / "payments.csv").write_text("tick,seat,order,mass,energy\n")
            (c / "difference.txt").write_text("400")
            (root / "error.txt").write_text("original failure")
            with self.assertRaisesRegex(ValueError, "100.*states.csv"):
                canal.inspect(out, {"exit": 1}, True)
            diff = json.loads((out / "firstDifference.json").read_text(encoding="utf-8"))
            self.assertEqual((Path(diff["left"]), Path(diff["right"])), (a.relative_to(out), b.relative_to(out)))
            for side in ("left", "right"):
                with (out / f"{side}Commands.csv").open() as stream:
                    self.assertEqual([row["tick"] for row in csv.DictReader(stream)], ["90"])
            (c / "account.csv").write_text("tick,seat,storedMass\n50,1,11\n")
            with self.assertRaisesRegex(ValueError, "50.*account.csv"):
                canal.inspect(out, {"exit": 1}, True)
            self.assertEqual((root / "error.txt").read_text(), "original failure")

    def test_missing_event_table_and_shifted_seat_groups_keep_the_actual_first_tick(self):
        with TemporaryDirectory() as directory:
            left, right = Path(directory) / "left", Path(directory) / "right"
            left.mkdir()
            right.mkdir()
            (right / "losses.csv").write_text("tick,seat,id,x,y,mass\n810,1,3,2,8,7\n")
            diff = canal.compare_tables(left, right)
            self.assertEqual((diff.tick, diff.expected, diff.actual), (810, "", "810,1,3,2,8,7"))
            header = "tick,seat,order,mass,energy\n"
            common = "20,1,11,2,1\n20,1,12,1,1\n"
            (left / "payments.csv").write_text(header + "700,0,8,1,2\n" + common)
            (right / "payments.csv").write_text(header + common)
            self.assertEqual(canal.compare_tables(left, right).tick, 700)
            (right / "payments.csv").write_text(header + "700,0,8,1,2\n20,1,12,1,1\n20,1,11,2,1\n")
            self.assertEqual(canal.compare_tables(left, right).tick, 20)

    def test_plain_actions_are_checked_against_observed_commands_through_warmup(self):
        with TemporaryDirectory() as directory:
            root = Path(directory)
            header = "tick,seat,team,event,actor,unit,order,x,y,task,reason,wave,route,gx,gy\n"
            command = ",0,0,ObjectiveAssigned,5,111,0,94,18,ScoutRoute,Search,0,0,23,4\n"
            for impl in ("reference", "optimized"):
                for entry in ("plain", "ordinary", "batch"):
                    folder = root / impl / entry
                    folder.mkdir(parents=True)
                    (folder / "states.csv").write_text("Tick,Match\n0,x\n")
                    (folder / "actions.csv").write_text(header + ("600" + command if entry == "plain"
                                                                  else "601" + command))
                (root / impl / "ordinary/observed.csv").write_text("Tick,Match\n0,x\n")
            diff = canal.first_difference(root)
            self.assertEqual((diff.tick, diff.table), (600, "actions.csv"))
            self.assertEqual(diff.actual, "")
            for impl in ("reference", "optimized"):
                (root / impl / "plain/actions.csv").write_text(header)
            self.assertIsNone(canal.first_difference(root))
            for impl in ("reference", "optimized"):
                for entry in ("ordinary", "batch"):
                    (root / impl / entry / "actions.csv").write_text(header + "30" + command)
            self.assertEqual(canal.first_difference(root).tick, 30)

    def test_plain_runs_must_keep_a_complete_action_table_even_if_no_commands_were_issued(self):
        with TemporaryDirectory() as directory:
            folders = [Path(directory) / impl / "plain" for impl in ("reference", "optimized")]
            for folder in folders:
                folder.mkdir(parents=True)
            header = "tick,seat,team,event,actor,unit,order,x,y,task,reason,wave,route,gx,gy\n"
            for content in (None, "", "tick,seat,team,event\n", header + "10,1,0,ObjectiveAssigned\n"):
                if content is not None:
                    for folder in folders:
                        (folder / "actions.csv").write_text(content)
                with self.subTest(content=content), self.assertRaisesRegex(ValueError, "actions.csv"):
                    canal.compare_tables(*folders)
            for folder in folders:
                (folder / "actions.csv").write_text(header)
            self.assertIsNone(canal.compare_tables(*folders))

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
