import contextlib
import io
import json
import os
from pathlib import Path
import re
import tempfile
import unittest
from unittest.mock import patch

import ai_checks as checks
import ai_probe
import ai_trial


class TrialTest(unittest.TestCase):
    def setUp(self):
        directory = tempfile.TemporaryDirectory()
        self.addCleanup(directory.cleanup)
        self.root = Path(directory.name)

    def test_exact_filter_including_parentheses(self):
        cases = checks.EARLY
        pattern = checks.select(cases)
        name = "RtsDemo.Tests." + cases[1]
        self.assertTrue(re.fullmatch(pattern, name))
        self.assertFalse(re.fullmatch(pattern, name.replace("(2,0)", "(2,1)")))
        self.assertFalse(re.fullmatch(pattern, name + "Extra"))

    def test_filtered_pass_is_not_full_or_another_selection(self):
        xml = self.root / "sample.xml"
        xml.write_text("""<test-run result="Passed" passed="1" total="1" duration="1">
          <test-suite testcasecount="2"><properties><property name="platform" value="EditMode"/></properties>
          <test-case fullname="RtsDemo.Tests.A" result="Passed"/></test-suite></test-run>""")
        self.assertEqual(checks.read_report(xml, ["A"])["tests"], 1)
        for names, mode in (([], "EditMode"), (["A", "B"], "EditMode"), (["A"], "PlayMode")):
            with self.assertRaises(ValueError):
                checks.read_report(xml, names, mode)
        xml.write_text(xml.read_text().replace('passed="1"', 'passed="1" skipped="1"'))
        with self.assertRaises(ValueError):
            checks.read_report(xml, ["A"])

    def test_failed_priority_stops_before_other_maps(self):
        args = type("Args", (), dict(profile="key", out=self.root / "key", dry_run=False, editor=None,
                                     case=None, seed=None, ticks=None, baseline=None, candidate=None))
        with (patch.object(checks, "ROOT", self.root), patch.object(checks, "git", return_value="test"),
              patch.object(checks, "subprocess") as process):
            process.run.return_value.returncode = 8
            with self.assertRaises(FileNotFoundError):
                checks.run(args)
            self.assertEqual(process.run.call_count, 1)
            run = json.loads((args.out / "run.json").read_text())
            self.assertFalse(run["passed"])
            self.assertEqual(run["stages"][0]["exit"], 8)
            with self.assertRaises(FileExistsError):
                checks.run(args)

    def test_full_keeps_historical_modes_separate(self):
        with patch.dict(os.environ, {"RTS_ATLAS_PROBE": "stale", "RTS_C0_MATCH": "1"}):
            edit = checks.environment("full", "EditMode", self.root)
            play = checks.environment("full", "PlayMode", self.root)
            self.assertNotIn("RTS_ATLAS_PROBE", edit)
            self.assertNotIn("RTS_C0_MATCH", edit)
            self.assertIn("RTS_ATLAS_REPLAY_DIR", edit)
            self.assertNotIn("RTS_ATLAS_REPLAY_DIR", play)
            self.assertEqual((play["RTS_C0_MATCH"], play["RTS_B1_MATCH"]), ("1", "1"))
            for step, mode, names in checks.stages("full"):
                cmd = checks.command(mode, names, self.root / step, None)
                self.assertNotIn("--filter", cmd)
                self.assertEqual("-rts03aConfig" in cmd, mode == "PlayMode")

    def test_invalid_trial_log_never_disables_tests(self):
        with (patch.dict(os.environ, {"RTS_AI_TRIAL_LOG": str(self.root / "missing")}),
              contextlib.redirect_stderr(io.StringIO()) as err):
            checks.checkpoint()
            self.assertIn("无法读取计时记录", err.getvalue())

    def test_three_misses_are_per_fault_and_reset_after_review(self):
        log = self.root / "test.jsonl"
        with patch.object(ai_trial.subprocess, "check_output", return_value="test"):
            def write(event, time, issue="A"):
                return ai_trial.record(log, event, "说明", issue, time)
            write("start", 0)
            with self.assertRaises(FileExistsError):
                write("start", 2)
            with self.assertRaises(ValueError):
                write("finish", 3)
            write("miss", 10)
            write("miss", 20, "B")
            self.assertEqual(write("miss", 30)["pending"], [])
            self.assertEqual(write("miss", 40)["pending"], ["A"])
            self.assertEqual(write("recheck", 50)["pending"], [])
            write("integrated", 3600)
            self.assertEqual(write("status", 7200)["checkpoint"], 2)
            write("tested", 8400)
            result = write("finish", 9000)
            self.assertEqual(result["stages"], [60, 80, 10])
            self.assertEqual(result["alerts"], ["A"])
            self.assertEqual(write("status", 20000)["minutes"], 150)

    EVENTS = """config,SplitBasin,42,300,4,Encounters
seat,0,0,Atlas
seat,4,1,Atlas
born,0,4,2,building,108
born,10,0,1,mobile,111
delivery,10,1
order,15,0,1,Advance,Ready,1,2,2,2,0
order,30,0,1,Advance,Ready,1,10,2,2,0
order,45,0,1,Advance,Ready,1,10,2,2,0
shot,50,0,1,Launch,8,2,0
order,60,0,1,Regroup,LostContact,1,10,2,0,0
order,75,0,1,Regroup,LostContact,1,6,2,0,0
shot,80,0,1,Hit,8,2,70
shot,90,0,1,Launch,9,2,0
shot,91,0,1,Hit,9,2,30
total,300,0,100
total,300,4,0
end,300,False,-1
"""

    def test_shot_attributed_at_launch_and_static_unit_not_progressing(self):
        path = self.root / "game.csv"
        path.write_text(self.EVENTS)
        result = ai_probe.analyze(path)
        self.assertFalse(result["finished"])
        self.assertIsNone(result["winner"])
        self.assertEqual(len(result["waves"]), 1)
        wave = result["waves"][0]
        self.assertEqual((wave["arrived"], wave["moved"], wave["fired"], wave["damage"]), (1, 1, 1, 70))
        first, other = result["seats"]
        self.assertEqual(first["last_progress"], 30)
        self.assertEqual(first["last_building_hit"], 91)
        self.assertEqual(first["lost_contact"], 1)
        self.assertIsNone(other["waves"])
        self.assertEqual(first["mean_to_fire_seconds"], 1.33)

    def test_truncation_or_mismatched_seed_invalidates_comparison(self):
        base, new = (self.root / name for name in ("baseline.csv", "candidate.csv"))
        base.write_text(self.EVENTS)
        for text in (self.EVENTS.replace(",42,", ",43,"), self.EVENTS.split("end,")[0],
                     self.EVENTS.replace("end,300", "end,299"), self.EVENTS + "loss,300,0,1\n"):
            new.write_text(text)
            with self.assertRaises(ValueError):
                ai_probe.compare(self.root)
        self.assertFalse((self.root / "comparison.json").exists())
        new.write_text(self.EVENTS)
        with contextlib.redirect_stdout(io.StringIO()):
            self.assertIsNone(ai_probe.compare(self.root)["first_sample_difference"])

    def test_missing_telemetry_is_distinct_from_zero_and_elimination_clears_survivors(self):
        path = self.root / "elimination.csv"
        path.write_text(self.EVENTS.replace("total,300,0,100", "loss,99,4,2\neliminated,100,0,0\ntotal,300,0,100")
                        .replace("end,300,False,-1", "end,300,True,1"))
        report = ai_probe.analyze(path)
        self.assertEqual(report["winner"], 1)
        self.assertEqual(report["seats"][0]["live"], 0)
        self.assertEqual(report["seats"][1]["first_loss"], {"108": 99})
        self.assertIsNone(report["seats"][1]["waves"])
        self.assertEqual(report["seats"][1]["damage"], 0)
