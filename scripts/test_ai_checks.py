import contextlib
import io
import json
import os
from pathlib import Path
import re
import tempfile
import time
import unittest
from unittest.mock import patch

import ai_checks as checks
import ai_diversity_report
import ai_probe
import ai_trial


class TrialTest(unittest.TestCase):
    def test_allied_seat_report_requires_every_seat_and_the_actual_batch_result(self):
        plan = dict(map="IsisCaldera", scale=2, seed=17, limit=216000)
        final = dict(finished=True, winner=0, tick=12000)
        summary = self.root / "summary.csv"
        header = "map,seed,seat,team,limit,tick,finished,winner,eliminated\n"
        seats = {0: 0, 1: 9500, 4: 10900, 5: 12000}
        rows = [f"IsisCaldera,17,{s},{s // 4},216000,12000,True,0,{at}\n" for s, at in seats.items()]
        summary.write_text(header + "".join(rows))
        (self.root / "watch.csv").write_text("tick,seat,built,lost,aliveCoreHp\n" +
            "".join(f"12000,{s},35,23,{0 if at else 1100}\n" for s, at in seats.items()))
        batch = dict(LaunchSeed=17, DurationTicks=12000, WinningTeam=0, SeatsPerTeam=2, Seats=[
            dict(SeatIndex=s, TeamIndex=s // 4, Faction=0, Won=s < 4, Eliminated=bool(at), EliminationTick=at,
                 LiveCoresRemaining=int(not at), UnitsBuilt=35, UnitsLost=23) for s, at in seats.items()])
        ledger = self.root / "batch.json"
        with self.assertRaises(FileNotFoundError):
            checks.allied_seats(self.root, plan, final)
        ledger.write_text(json.dumps({"Records": [batch]}))
        checks.allied_seats(self.root, plan, final)
        for wrong in (rows[1:], rows[:3] + rows[2:3], rows[:3] + [rows[3].replace(",12000\n", ",11999\n")]):
            with self.subTest(wrong=wrong), self.assertRaises(ValueError):
                summary.write_text(header + "".join(wrong))
                checks.allied_seats(self.root, plan, final)
        summary.write_text(header + "".join(rows))
        batch["Seats"][3]["UnitsLost"] += 1
        ledger.write_text(json.dumps({"Records": [batch]}))
        with self.assertRaisesRegex(ValueError, "席位 5"):
            checks.allied_seats(self.root, plan, final)

    def test_allied_short_game_and_unresolved_result_cannot_count_as_victory(self):
        plan = dict(map="CrossfireCanal", scale=3, seed=73, limit=216000)
        with self.assertRaises(FileNotFoundError):
            checks.allied_result(self.root, plan)
        header = "map,seed,scale,opening,version,limit,tick,finished,winner,compared,status\n"
        result = self.root / "result.csv"
        row = "CrossfireCanal,73,3,Encounters,1,216000,216000,False,-1,216001,unresolved\n"
        result.write_text(header + row)
        self.assertEqual(checks.allied_result(self.root, plan)["status"], "unresolved")
        for wrong in (row.replace("False,-1", "False,1"), row.replace("216001", "216000"),
                      row.replace("unresolved", "official"), row.replace("73,", "42,"), row + row, ""):
            with self.subTest(wrong=wrong), self.assertRaises(ValueError):
                result.write_text(header + wrong)
                checks.allied_result(self.root, plan)
        result.write_text(header + "CrossfireCanal,73,3,Encounters,1,2,2,False,-1,3,diagnostic\n")
        with self.assertRaises(ValueError):
            checks.allied_result(self.root, plan)
        self.assertEqual(checks.allied_result(self.root, {**plan, "limit": 2})["status"], "diagnostic")

    def test_allied_digest_stream_reports_first_changed_or_missing_tick(self):
        header = "Tick,Match,Space,Seats,Units,Movement,Intel,Economy,Orders,Faction,Combat,Events\n"
        def row(tick):
            return str(tick) + ",123456789ABCDEF0" * 11 + "\n"
        normal, batch = self.root / "ordinary.csv", self.root / "batch.csv"
        sample = header + row(0) + row(1) + row(2)
        normal.write_text(sample)
        batch.write_text(sample)
        checks.allied_digests(self.root, 2)
        for wrong in (row(2), "", row(1).replace("DEF0", "DEF1"), row(1).replace("DEF0", "DEF")):
            with self.subTest(wrong=wrong), self.assertRaisesRegex(ValueError, "第 1 刻"):
                batch.write_text(header + row(0) + wrong)
                checks.allied_digests(self.root, 2)
        normal.write_text(header + row(1))
        batch.write_text(header + row(1))
        with self.assertRaisesRegex(ValueError, "第 0 刻"):
            checks.allied_digests(self.root, 2)

    def test_allied_replay_never_reconfigures_the_existing_regressions(self):
        names = ("AtlasAlliedReplayTests.CompareBothEntries",)
        self.assertEqual(checks.stages("allies"), [("allies", "EditMode", names)])
        env = dict(RTS_ALLIES_OUT="other", RTS_ALLIES_SCALE="3", RTS_ALLIES_SEED="42", RTS_ALLIES_LIMIT="7")
        with patch.dict(os.environ, env):
            for profile in ("probe", "quick", "key", "EditMode", "PlayMode", "full"):
                self.assertFalse(set(env) & checks.environment(profile, "EditMode", self.root).keys())
        args = type("Args", (), dict(profile="allies", out=self.root / "match", dry_run=True,
                                     case=None, seed=17, scale=2, ticks=None, editor=None))
        with contextlib.redirect_stdout(io.StringIO()) as log:
            checks.run(args)
        self.assertIn("IsisCaldera", log.getvalue())
        self.assertIn("216000", log.getvalue())
        with contextlib.redirect_stdout(io.StringIO()) as log:
            checks.run(type("Args", (args,), {"scale": 4}))
        self.assertIn("SetonsIsthmus", log.getvalue())
        self.assertIn("4v4", log.getvalue())
        self.assertFalse(args.out.exists())
        for key, value in (("scale", 1), ("scale", 5), ("seed", 43), ("ticks", 216001),
                           ("candidate", "LegacyC0"), ("baseline", "Encounters"), ("case", "basin")):
            with self.subTest(key=key), self.assertRaises(ValueError):
                checks.run(type("Args", (args,), {key: value}))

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
              patch.object(checks.spec_budget, "require", return_value=time.time() + 300),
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

    def test_missing_budget_cannot_launch_unity_or_create_evidence(self):
        args = type("Args", (), dict(profile="quick", out=self.root / "quick", dry_run=False, editor=None,
                                     case=None, seed=None, ticks=None, baseline=None, candidate=None))
        with (patch.dict(os.environ, {}, clear=True), patch.object(checks, "subprocess") as process,
              self.assertRaisesRegex(ValueError, "spec_budget")):
            checks.run(args)
        process.run.assert_not_called()
        self.assertFalse(args.out.exists())

    def test_focus_is_exact_and_does_not_collect_history(self):
        args = type("Args", (), dict(profile="focus", out=self.root / "focused", dry_run=True, editor=None,
                                     case=None, seed=None, ticks=None, baseline=None, candidate=None, play=True))
        with self.assertRaisesRegex(ValueError, "确切"):
            checks.run(args)
        args.test = ["Example.A(1)"]
        with contextlib.redirect_stdout(io.StringIO()) as log:
            checks.run(args)
        self.assertIn(checks.select(args.test), log.getvalue())
        self.assertNotIn("-rts03aConfig", log.getvalue())
        self.assertNotIn("RTS_C0_MATCH", checks.environment("focus", "PlayMode", self.root))
        self.assertFalse(args.out.exists())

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


class SymmetryReportTest(unittest.TestCase):
    @staticmethod
    def game(seed, winner, profiles, reverse=False):
        return dict(LaunchSeed=seed, WinningTeam=winner, DurationSeconds=511.83,
                    TimedOut=winner == -1, Seats=[
                        dict(TeamIndex=i, SeatIndex=4 * (1-i if reverse else i), SpawnSide=i,
                             Macro=dict(Archetype=profiles[i], FirstMineTick=120 + i,
                                        FirstFactoryTick=1035, FirstDamageTick=0 if i else 3500))
                        for i in (1, 0)])

    def report(self, archive):
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            (root / "symmetry.json").write_text(json.dumps(archive), encoding="utf-8")
            summary = ai_diversity_report.generate_report(root)
            return summary["symmetry"], (root / "diversity-report.md").read_text(encoding="utf-8")

    def test_legacy_pair(self):
        result, text = self.report(dict(Version=2, Records=[
            self.game(17, 0, (2, 4)), self.game(17, 0, (4, 2))]))
        self.assertEqual(result["pair"][0]["winner_profile"], "Aggro")
        self.assertEqual(result["pairs"]["跨风格"]["seat"], 1)
        self.assertIn("无法区分席位序与出生点", text)
        self.assertIn("| 511.8 | -1 | 0 | — |", text)

    def test_matrix_keeps_profiles_seats_and_spawns_separate(self):
        cases, records = [], []
        for case, profiles, winners in (
                ("TechAggro", (4, 2), (1, -1)), ("AggroTech", (2, 4), (0, 0)),
                ("Standard", (1, 1), (0, 0)), ("Aggro", (2, 2), (1, 1)),
                ("Seeded", (1, 1), (0, 1)), ("SeededSwap", (1, 1), (1, 1)),
                ("ReverseSpawn", (1, 1), (1, 1))):
            for seed, winner in zip((17, 19), winners):
                cases.append(case)
                records.append(self.game(seed, winner, profiles, case == "ReverseSpawn"))
        result, text = self.report(dict(Version=3, Cases=cases, Records=records))
        self.assertEqual(result["totals"]["全部"], dict(matches=14, finished=13, seat0=7, alpha=5))
        self.assertEqual(result["pairs"]["标准档交换出生点"]["seat0"], 2)
        self.assertEqual(result["pairs"]["五轴配置"]["style"], 1)
        self.assertEqual(result["pairs"]["五轴配置"]["seat4"], 1)
        self.assertEqual(result["pairs"]["跨风格"]["excluded"], 1)
        self.assertIn("结果混合", text)
        self.assertIn("原席位4（Standard）", text)
        self.assertIn("超时", text)
        self.assertIn("1/2（50.0%）", text)

    def test_spawn_and_style_follow_different_factors(self):
        result, text = self.report(dict(Cases=["Standard", "ReverseSpawn", "AggroTech", "TechAggro"],
            Records=[self.game(17, 1, (1, 1)), self.game(17, 1, (1, 1), True),
                     self.game(17, 0, (2, 4)), self.game(17, 1, (4, 2))]))
        self.assertEqual(result["pairs"]["标准档交换出生点"]["spawn"], 1)
        self.assertIn("风格主导。", text)
        self.assertIn("跟随同一出生点", text)

    def test_unresolved_and_incomplete_pairs(self):
        result, text = self.report(dict(Records=[
            self.game(17, -1, (2, 4)), self.game(17, -1, (4, 2)), self.game(19, 0, (2, 4))]))
        self.assertEqual(result["pairs"]["跨风格"]["excluded"], 2)
        self.assertIn("无法归因", text)

    def test_mislabeled_or_duplicated_legs_are_rejected(self):
        game = self.game(17, 0, (2, 4))
        for cases in (["AggroTech", "TechAggro"], ["AggroTech", "AggroTech"], ["AggroTech"]):
            with self.subTest(cases=cases), self.assertRaises(ValueError):
                self.report(dict(Cases=cases, Records=[game, game]))

    def test_diversity_environment(self):
        keys = dict(RTS_DIVERSITY_SEEDS="0", RTS_DIVERSITY_BASELINE_SEEDS="0", RTS_DIVERSITY_SWAP_SEEDS="17..22")
        with patch.dict(os.environ, keys):
            env = checks.environment("diversity", "EditMode", Path("out"))
            self.assertEqual({key: env[key] for key in keys}, keys)
            self.assertFalse(keys.keys() & checks.environment("focus", "EditMode", Path("out")).keys())
