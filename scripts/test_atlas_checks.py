"""继承计时工具自测的临时父表、模拟 Git 和时钟，不启动 Unity。"""
import json
import os
from pathlib import Path
import subprocess
import sys
from unittest.mock import patch

import ai_checks
import atlas_checks as atlas
import spec_budget as budget


DIAG = dict(ticket="capture", kind=atlas.DIAGNOSTIC, example="原位观察", args=[], attempts=1, minutes=10)
GAME = dict(scale=2, seed=42, seconds=240, ticks=600)
PLAN = dict(DIAG, kind=atlas.SEGMENTS, games=[GAME, dict(GAME, seed=73)], minutes=5)


def sample():
    seats = [dict({name: [] for name in atlas.LISTS}, population={}, resources={}, seat=n, team=n // 4)
             for n in (0, 1, 4, 5)]
    return dict(version=1, map="IsisCaldera2v2", seed=17, position="original", profile="Standard",
                tick=30000, finished=False, winner=-1, stop="time_limit", seats=seats)


class AtlasCases:
    def begin_atlas(self, job):
        self.setup_demo_urp()
        self.scope["jobs"] = [job]
        self.start()
        self.candidate("capture", 1, [])
        with self.assertRaises(ValueError):
            self.run_job("capture", [], job["kind"])
        self.call("freeze")

    def test_new_checks_require_exact_approval(self):
        for job in (DIAG, PLAN):
            for change in (dict(attempts=2), dict(args=["--editor", "elsewhere"])):
                self.scope["jobs"] = [dict(job, **change)]
                with self.assertRaises(ValueError):
                    self.start()
            with self.assertRaises(ValueError):
                budget.command("focus", ["--test", atlas.TESTS[job["kind"]]])
            with self.assertRaises(ValueError):
                budget.reserve(dict(start=self.now, frozen=self.now, limits={}, runs=[]), job["kind"], self.now)
        for job in (dict(DIAG, minutes=11), dict(PLAN, games=[]), dict(PLAN, games=[GAME, GAME]),
                    dict(PLAN, games=[dict(GAME, ticks=216001)]), dict(PLAN, games=[dict(GAME, seconds=301)]),
                    dict(PLAN, games=[dict(GAME, command="other")])):
            self.scope["jobs"] = [job]
            with self.assertRaises(ValueError):
                self.start()
        self.launch.assert_not_called()

    def test_diagnostic_frozen_version_and_capture(self):
        changed = "Assets/RtsDemo/AI/StrategicAiSystem.cs"
        tracked_meta = True

        def git(*args):
            if args[0] == "ls-files":
                return args[-1] if tracked_meta or not args[-1].endswith(".meta") else ""
            if args[0] == "diff":
                return changed
            return self.git(*args)

        self.replace(budget, "git", git)
        with self.assertRaises(ValueError):
            self.begin_atlas(DIAG)
        self.assertIsNone(budget.load(self.folder)["frozen"])
        changed = ""
        tracked_meta = False
        with self.assertRaisesRegex(ValueError, "meta"):
            self.call("freeze")
        tracked_meta = True
        self.call("freeze")
        self.replace(ai_checks, "ROOT", budget.ROOT)
        self.replace(ai_checks, "git", git)
        deadline = self.now + 600
        expected = "AtlasIsisDiagnosticTests.CaptureOriginal"

        def unity(cmd, *, env, **kwargs):
            self.assertEqual(cmd[cmd.index("--filter") + 1], ai_checks.select([expected]))
            self.assertEqual(env["RTS_ATLAS_DIAGNOSTIC_CHECK"], "1")
            self.assertEqual(int(env["RTS_ATLAS_DIAGNOSTIC_UNTIL"]), (deadline - 45) * 1000)
            root = Path(env["RTS_ATLAS_DIAGNOSTIC_OUT"])
            self.assertTrue(root.is_absolute() and root.is_dir())
            self.urp.write_bytes(b"unity-generated")
            self.now = deadline - 40
            frame = sample()
            (root / "final.json").write_text(json.dumps(frame))
            (root / "events.log").touch()
            for tick in (28000, 30000):
                (root / f"tick-{tick}.json").write_text(json.dumps(dict(frame, tick=tick, stop="checkpoint")))
            report = Path(cmd[cmd.index("--output") + 1])
            report.write_text('<test-run total="1" passed="1" result="Passed" duration="1">'
                              '<test-suite><properties><property name="platform" value="EditMode"/></properties>'
                              f'<test-case fullname="RtsDemo.Tests.{expected}" result="Passed"/></test-suite></test-run>')
            return subprocess.CompletedProcess(cmd, 0)

        def inside(cmd, stop, closed, cwd, env, *, confirm_exit):
            self.assertTrue(confirm_exit)
            self.assertEqual(stop, deadline)
            self.assertEqual(cmd[4:], ["scripts/ai_checks.py", atlas.DIAGNOSTIC])
            with patch.dict(os.environ, env), patch.object(sys, "argv", [str(cwd / cmd[4]), *cmd[5:]]), \
                    patch.object(subprocess, "run", side_effect=unity):
                ai_checks.main()
            return 0

        self.launch.side_effect = inside
        with patch.dict(os.environ, RTS_ATLAS_DIAGNOSTIC_CHECK="1"):
            self.assertNotIn("RTS_ATLAS_DIAGNOSTIC_CHECK", ai_checks.environment("focus", "EditMode", self.root))
            self.assertEqual(self.run_job("capture", [], atlas.DIAGNOSTIC), 0)
        run = budget.load(self.folder)["runs"][0]
        self.assertEqual(run["final"]["stop"], "time_limit")
        self.assertEqual(self.urp.read_bytes(), b"original")
        self.assertEqual((Path(run["records"]).parent / "urp-generated.asset").read_bytes(), b"unity-generated")
        self.candidate("capture", 2, [])
        with self.assertRaises(ValueError):
            self.run_job("capture", [], atlas.DIAGNOSTIC)
        self.launch.assert_called_once()

    def test_missing_checkpoint_bad_seats_and_limit(self):
        frame = sample()
        path = self.root / "final.json"
        path.write_text(json.dumps(frame))
        (self.root / "events.log").touch()
        with self.assertRaises(FileNotFoundError):
            atlas.evidence(DIAG, self.root)
        for bad in (dict(tick=60001), dict(seats=frame["seats"][:3]), dict(winner=1), dict(stop="finished")):
            path.write_text(json.dumps(dict(frame, **bad)))
            with self.assertRaises(ValueError):
                atlas.diagnostic(path)
        for bad in (None, dict(team=1), dict(resources=[]), dict(population=None),
                    dict(paths={}), dict(orders=["unknown"])):
            seats = frame["seats"].copy()
            seats[0] = None if bad is None else dict(seats[0], **bad)
            path.write_text(json.dumps(dict(frame, seats=seats)))
            with self.assertRaises(ValueError):
                atlas.diagnostic(path)
        del frame["seats"][0]["paths"]
        path.write_text(json.dumps(frame))
        with self.assertRaises(ValueError):
            atlas.diagnostic(path)

    def segment(self):
        return self.run_job("capture", [], atlas.SEGMENTS)

    def test_diagnostic_final_matches_last_checkpoint(self):
        frame = dict(sample(), tick=60000, stop="tick_limit")
        (self.root / "events.log").touch()
        (self.root / "final.json").write_text(json.dumps(frame))
        for tick in atlas.CHECKPOINTS:
            point = dict(frame, tick=tick, stop="checkpoint")
            (self.root / f"tick-{tick}.json").write_text(json.dumps(point))
        self.assertEqual(atlas.evidence(DIAG, self.root)["tick"], 60000)
        point["seats"][1]["resources"] = {"stock": 20}
        (self.root / "tick-60000.json").write_text(json.dumps(point))
        with self.assertRaisesRegex(ValueError, "不一致"):
            atlas.evidence(DIAG, self.root)

    def test_segments_release_lock_and_share_attempt_and_time(self):
        self.begin_atlas(PLAN)
        lock = self.folder.parent / "validation.busy"
        start = self.now
        def git(*args):
            if args[0] == "status" and self.urp.read_bytes() != b"original":
                return " M URP"
            return self.git(*args)
        self.replace(budget, "git", git)

        def inside(cmd, deadline, closed, cwd, env, *, confirm_exit):
            self.assertTrue(confirm_exit)
            self.assertTrue(lock.exists())
            with self.assertRaises(FileExistsError):
                self.segment()
            with patch.dict(os.environ, env), patch.object(sys, "argv", [str(cwd / cmd[4]), *cmd[5:]]):
                run = budget.require_run(atlas.SEGMENTS)
            index = run["segment"]
            self.assertEqual(run["attempt"], 1)
            self.assertEqual(run["game"], PLAN["games"][index - 1])
            self.assertEqual(deadline - self.now, 240 if index == 1 else 100)
            root = cwd / "Builds" / "AI-checks" / run["token"] / "records"
            root.mkdir(parents=True)
            atlas.configure(env, run, root)
            self.assertEqual(env["RTS_ATLAS_SEGMENT_CHECK"], "1")
            self.assertEqual(env["RTS_ATLAS_SEGMENT_TICKS"], "600")
            frame = dict(run["game"], tick=600, finished=False, winner=-1, stop="tick_limit",
                         digest="600" + ("," + "A" * 16) * 11)
            (root / "final.json").write_text(json.dumps(frame))
            (root.parent / "run.json").write_text(json.dumps(
                dict(profile=atlas.SEGMENTS, commit=self.head, passed=False)))
            self.urp.write_bytes(b"unity-generated")
            self.now += 200 if index == 1 else 80
            return 0

        self.launch.side_effect = inside
        self.assertEqual(self.segment(), 0)
        self.assertFalse(lock.exists())
        with budget.exclusive(self.folder.parent, "validation.busy"):
            self.now += 30
        with self.assertRaises(ValueError):
            self.run_job("capture", ["--seed", "73"], atlas.SEGMENTS)
        self.path.write_text(json.dumps(dict(self.scope, jobs=[dict(PLAN, minutes=6)])))
        with self.assertRaises(ValueError):
            self.segment()
        self.path.write_text(json.dumps(self.scope))
        self.assertEqual(self.segment(), 0)
        self.assertEqual(self.now - start, 310)
        for run in budget.load(self.folder)["runs"]:
            folder = Path(run["records"]).parent
            self.assertEqual((folder / "urp-generated.asset").read_bytes(), b"unity-generated")
            self.assertTrue(json.loads((folder / "run.json").read_bytes())["passed"])
        self.assertEqual(self.urp.read_bytes(), b"original")
        with self.assertRaises(ValueError):
            self.segment()
        self.assertEqual(self.launch.call_count, 2)
        self.assertFalse(lock.exists())

    def test_segments_stop_after_failure(self):
        self.begin_atlas(PLAN)
        self.launch.side_effect = None
        self.launch.return_value = 1
        self.assertEqual(self.segment(), 1)
        with self.assertRaises(ValueError):
            self.segment()
        self.launch.assert_called_once()

    def test_segments_require_empty_absolute_output_and_strip_switch(self):
        run = dict(kind=atlas.SEGMENTS, game=GAME, deadline=self.now + 240)
        (self.root / "final.json").touch()
        for path in (Path("records"), self.root, self.root / "absent"):
            with self.assertRaises(ValueError):
                atlas.configure({}, run, path)
        with patch.dict(os.environ, RTS_ATLAS_SEGMENT_CHECK="1", RTS_ATLAS_SEGMENT_OUT=str(self.root)):
            env = ai_checks.environment("focus", "EditMode", self.root)
            self.assertFalse(any(key.startswith("RTS_ATLAS_SEGMENT_") for key in env))

    def test_segments_keep_unknown_urp_and_block_next(self):
        self.begin_atlas(PLAN)

        def inside(*args, **kwargs):
            self.urp.write_bytes(b"unknown")
            return 0

        self.launch.side_effect = inside
        with self.assertRaisesRegex(ValueError, "URP 设置变化"):
            self.segment()
        self.assertEqual(self.urp.read_bytes(), b"unknown")
        with self.assertRaises(ValueError):
            self.segment()
        self.launch.assert_called_once()

    def test_segments_recheck_credentials_before_final(self):
        self.begin_atlas(PLAN)

        def inside(*args, **kwargs):
            self.candidate("capture", 1, ["--seed", "73"])
            return 0

        self.launch.side_effect = inside
        with self.assertRaisesRegex(ValueError, "批准的参数不符"):
            self.segment()
        self.assertTrue(budget.halted(budget.load(self.folder)))

    def test_segments_restore_then_reject_other_changes(self):
        self.begin_atlas(PLAN)

        def inside(*args, **kwargs):
            run = budget.load(self.folder)["runs"][-1]
            atlas.output_folder(budget.ROOT, run).mkdir(parents=True)
            self.urp.write_bytes(b"unity-generated")
            self.dirty = " M Assets/Other.asset"
            return 0

        self.launch.side_effect = inside
        with self.assertRaisesRegex(ValueError, "工作树不符"):
            self.segment()
        self.assertEqual(self.urp.read_bytes(), b"original")
        self.assertTrue(budget.halted(budget.load(self.folder)))

    def test_segments_wrong_order_overrun_and_exhausted_time(self):
        game = dict(GAME, seconds=300)
        job = dict(PLAN, games=[game, PLAN["games"][1]])
        prior = dict(segment=1, game=game, start=self.now, end=self.now + 260, exit=0,
                     interrupted=False, final=dict(tick=600, stop="tick_limit"))
        for run in (prior, dict(prior, segment=2, end=self.now + 10), dict(prior, end=self.now - 1)):
            with self.assertRaises(ValueError):
                atlas.next_game(job, [run])
        frame = dict(game, tick=601, finished=True, winner=0, stop="finished",
                     digest="601" + ("," + "A" * 16) * 11)
        for bad in (frame, dict(frame, tick=600), dict(frame, tick=600, seed=73)):
            (self.root / "final.json").write_text(json.dumps(bad))
            with self.assertRaises(ValueError):
                atlas.evidence(dict(kind=atlas.SEGMENTS, game=game), self.root)

    def test_segments_missing_final_cannot_restart(self):
        self.begin_atlas(PLAN)
        self.launch.side_effect = None
        self.launch.return_value = 0
        with self.assertRaises(FileNotFoundError):
            self.segment()
        with self.assertRaises(ValueError):
            self.segment()
        self.launch.assert_called_once()
