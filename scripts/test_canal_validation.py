import csv
import unittest
from pathlib import Path
from tempfile import TemporaryDirectory

import canal_validation as canal


class CanalComparisonTests(unittest.TestCase):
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
